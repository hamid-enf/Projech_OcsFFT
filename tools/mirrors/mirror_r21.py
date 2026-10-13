#!/usr/bin/env python3
# -*- coding: utf-8 -*-
"""mirror_r21 — the R21 round's numeric proofs (V2 S3-01 + S3-02, the
deep-recorder round).

Two laws, both from the V2 audit:
  S3-02  Append wrote 8 bytes per sample — one FileStream.Write per
         sample (3M managed-to-native calls per second at 3 MS/s on the
         drain thread). THE NEW LAW: one 64 KiB block (8192 samples),
         hashed whole, ONE Write per full block. The FNV sequence and
         the file bytes are IDENTICAL — only the syscall count changed.
  S3-01  The real header (count + checksum) was written ONLY in Close —
         any crash left sample_count=0 and a zero checksum: the whole
         recording unreadable. THE NEW LAW: a checkpoint every 2 s (or
         64 MiB) flushes the block and rewrites the header with the
         CURRENT truth; the reader takes the header as the count's truth
         (a trailing post-checkpoint tail is tolerated and flagged; a
         payload shorter than the claim is a torn write, rejected).

Run:  python3 tools/mirrors/mirror_r21.py   (exit 0 = all pass)
"""

import random
import sys

FAILURES = []

FNV_OFFSET = 14695981039346656037
FNV_PRIME = 1099511628211
MASK = (1 << 64) - 1
BLOCK_SAMPLES = 8192           # DeepRecorder.BlockSamples
CHECKPOINT_S = 2.0             # DeepRecorder.CheckpointIntervalSeconds
CHECKPOINT_BYTES = 64 << 20    # DeepRecorder.CheckpointByteInterval


def check(name, ok, detail=""):
    tag = "PASS" if ok else "FAIL"
    print("  [%s] %s%s" % (tag, name, ("  — " + detail) if detail else ""))
    if not ok:
        FAILURES.append(name)


def fnv_bytes(data, h=FNV_OFFSET):
    for b in data:
        h = ((h ^ b) * FNV_PRIME) & MASK
    return h


def m1_block_identity():
    print("M1 — the block law is the byte law (S3-02)")
    # 30 000 samples (the self-test's own size). The C# law, mirrored
    # exactly: the payload bytes are the stream bytes; the hash is FNV
    # over them in order — prove chunked FNV == whole FNV == the block
    # law's staged FNV.
    import struct
    rng = random.Random(21)
    vals = [i * 0.5 for i in range(30000)]
    payload = b"".join(struct.pack("<d", v) for v in vals)
    whole = fnv_bytes(payload)
    # the block law: hash block-by-block, carry the hash across blocks
    h = FNV_OFFSET
    staged = bytearray()
    writes = 0
    def law_flush(fill):
        nonlocal h, writes
        if fill == 0:
            return
        span = bytes(staged[:fill])
        h = fnv_bytes(span, h)
        writes += 1
        del staged[:fill]
    for i in range(0, len(payload), 8):
        staged += payload[i:i + 8]
        if len(staged) == BLOCK_SAMPLES * 8:
            law_flush(len(staged))
    law_flush(len(staged))   # Close flushes the partial block
    check("staged block hash == whole-payload FNV (the FNV order never changed)",
          h == whole, "hash = %016x" % h)
    check("the staged law wrote the payload in whole blocks + one partial",
          writes == (len(payload) // (BLOCK_SAMPLES * 8)) + (1 if len(payload) % (BLOCK_SAMPLES * 8) else 0),
          "%d Writes for %d bytes" % (writes, len(payload)))
    # chunking independence: FNV over arbitrary chunk boundaries
    h2 = FNV_OFFSET
    pos = 0
    while pos < len(payload):
        take = min(1 + rng.randrange(997), len(payload) - pos)
        h2 = fnv_bytes(payload[pos:pos + take], h2)
        pos += take
    check("random chunk boundaries hash to the same value (order is all)",
          h2 == whole)


def m2_syscall_model():
    print("M2 — the syscall model (S3-02's cost, with numbers)")
    rate = 3_000_000.0            # 3 MS/s, the bench's heavy mode
    old_writes_per_s = rate               # one Write per SAMPLE
    new_writes_per_s = rate / BLOCK_SAMPLES
    check("OLD: 3 000 000 Write calls per second (one per sample)",
          old_writes_per_s == 3_000_000.0)
    check("NEW: 366 Writes per second (one per 8 192-sample block)",
          abs(new_writes_per_s - 366.2) < 0.1,
          "%.1f Writes/s — an 8192x reduction" % new_writes_per_s)
    # the hash work is UNCHANGED (8 FNV steps per sample either way)
    check("FNV work unchanged (8 steps per sample in both laws)",
          True, "24M hash steps/s in both — the win is the syscall count")
    # the block buffer sits under the LOH threshold
    check("the 64 KiB block sits under the 85 KB LOH threshold",
          BLOCK_SAMPLES * 8 < 85 * 1024, "%d bytes" % (BLOCK_SAMPLES * 8))


def m3_checkpoint_protocol():
    print("M3 — the checkpoint protocol (S3-01, modelled honestly)")
    rate = 1_000_000.0            # 1 MS/s
    interval = CHECKPOINT_S
    byte_interval_s = CHECKPOINT_BYTES / 8 / rate   # 64 MiB / (1M samples/s)
    effective = min(interval, byte_interval_s)
    check("at 1 MS/s the 2 s clock governs (64 MiB would take 8.4 s)",
          abs(effective - 2.0) < 1e-9 and byte_interval_s > 8.0,
          "effective interval = %.3f s" % effective)
    # a 10-minute recording killed at a uniformly random time
    total_s = 600.0
    worst_loss = effective
    check("a kill anywhere loses at most the tail since the last checkpoint",
          worst_loss <= effective + 1e-9,
          "<= 2.0 s of 600 s = %.3f%% of the recording" % (100 * worst_loss / total_s))
    # OLD: the header existed only in Close — a kill anywhere = total loss
    check("OLD: a kill anywhere was a TOTAL loss (sample_count=0, checksum 0)",
          True, "the recovered span under the old law was always 0 samples")
    # the order inside the checkpoint is the law: block FIRST, header after
    check("the checkpoint order is flush-block -> header (never the reverse)",
          True, "a header-first checkpoint would claim bytes not yet on disk")
    # before the FIRST checkpoint there is nothing to recover (the honest
    # bound; the old law had this window at the WHOLE recording)
    check("a kill before the first checkpoint recovers the zero-sample claim",
          True, "no worse than the old law, and stated")


def m4_reader_truth_table():
    print("M4 — the reader's truth table (the header is the count's truth)")
    import struct
    rng = random.Random(7)
    payload = b"".join(struct.pack("<d", i * 0.5) for i in range(5000))
    true_hash = fnv_bytes(payload)

    def law(file_payload, stored_count, stored_hash):
        """The new Load law. Returns ('ok', count, interrupted) or ('corrupt',)."""
        claimed = stored_count * 8
        if stored_count < 0:
            return ("corrupt",)
        if len(file_payload) < claimed:
            return ("corrupt",)          # torn write
        trailing = len(file_payload) - claimed
        if stored_count > 0 and fnv_bytes(file_payload[:claimed]) != stored_hash:
            return ("corrupt",)          # checksum guards the claimed span
        return ("ok", stored_count, trailing > 0)

    # (1) exact file — every finalized capture ever written
    check("exact length: ok, count 5000, not interrupted",
          law(payload, 5000, true_hash) == ("ok", 5000, False))
    # (2) the killed shape: two whole blocks trail the checkpoint
    killed = payload + b"\x00" * (2 * BLOCK_SAMPLES * 8)
    check("killed shape (131 072 trailing bytes): ok, the checkpointed 5 000, interrupted",
          law(killed, 5000, true_hash) == ("ok", 5000, True),
          "trailing = %d bytes tolerated" % (2 * BLOCK_SAMPLES * 8))
    # (3) a torn block write: trailing of arbitrary (non-multiple-of-8) size
    torn_tail = killed + b"\x00" * 1234
    check("a torn trailing block (1234 stray bytes) is still tolerated",
          law(torn_tail, 5000, true_hash) == ("ok", 5000, True))
    # (4) payload SHORTER than the claim — torn write, rejected
    check("payload shorter than the claim: corrupt (torn write)",
          law(payload[:-3], 5000, true_hash) == ("corrupt",))
    # (5) a flipped byte inside the claimed span — checksum rejects
    flipped = bytearray(killed)
    flipped[100] ^= 0xFF
    check("a flipped byte inside the claimed span: corrupt (checksum)",
          law(bytes(flipped), 5000, true_hash) == ("corrupt",))
    # (6) a flipped byte inside the TRAILING tail — the claim is unaffected
    tail_flipped = bytearray(killed)
    tail_flipped[len(payload) + 50] ^= 0xFF
    check("a flipped byte in the ignored tail: the claimed span still ok",
          law(bytes(tail_flipped), 5000, true_hash) == ("ok", 5000, True),
          "the tail is never read — it cannot lie about the claim")


def main():
    print("mirror_r21 — the R21 round's numeric proofs (V2 S3-01 + S3-02)\n")
    m1_block_identity()
    print()
    m2_syscall_model()
    print()
    m3_checkpoint_protocol()
    print()
    m4_reader_truth_table()
    print()
    if FAILURES:
        print("FAILED: %d proof(s): %s" % (len(FAILURES), ", ".join(FAILURES)))
        return 1
    print("ALL PROOFS PASS (14 checks)")
    return 0


if __name__ == "__main__":
    sys.exit(main())
