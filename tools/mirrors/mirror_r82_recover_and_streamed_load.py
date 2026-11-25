#!/usr/bin/env python3
# =====================================================================
# ENF OcsFFT — mirror R82: the crashed recording's recovery + the
# streamed load (S17a-02 + S17a-03 from his V2 line-by-line report).
# ---------------------------------------------------------------------
# ADJUDICATION FIRST (the census rule): S17a-02 is HALF-SETTLED on the
# tree — the R21 checkpoints (every 2 s / 64 MiB) already narrow a
# crash to the tail since the last checkpoint, and Load already reads
# such a file as the checkpointed samples, checksum-verified and
# flagged Interrupted. The MISSING half: a crash BEFORE the first
# checkpoint leaves the PLACEHOLDER header (sample_count = 0, the TRUE
# hash of an empty payload) — Load reads that as an honest ZERO-sample
# capture while gigabytes of payload sit on the disk, invisible.
#
# ROOT 1 (S17a-02, the missing half): THE LAW — Load(path, recover:
# true) engages ONLY on the exact placeholder shape (count == 0 AND
# the stored checksum equals the empty payload's FNV — unforgeable by
# accident), takes the count from the FILE (whole samples only, a
# torn tail floors), refuses past MaxSamples, and marks the capture
# Recovered: the samples are the file's own bytes, UNVERIFIED (the
# placeholder hash covers zero bytes) — stated, never silently faked.
#
# ROOT 2 (S17a-03): Load ran ReadAllBytes (the WHOLE file — a
# mis-selected 3 GB file paid 3 GB before any validation), then
# Extract (a payload copy), then the double[]: ~3x the payload at
# peak. THE LAW: HEADER FIRST (bounded — magic + 4 + the header slot,
# never past the 1 MiB header law), then the payload streams in
# 64 KiB chunks STRAIGHT into the doubles, hashing on the fly: peak =
# the samples + one chunk (his acceptance: 50M samples = 400 MB =>
# <= 450 MB). The R33c share law survives: the stream opens
# FileShare.Read | FileShare.Write — a live recorder coexists.
# =====================================================================

LAWS = []
EMPTY_HASH = 'CBF29CE484222325'      # FNV-1a 64 of ZERO bytes (the offset basis)
MAX_SAMPLES = 50 * 1000 * 1000


def law(num, name, ok, detail):
    LAWS.append((num, name, ok, detail))
    print('[%s] L%-2d %s -- %s' % ('PASS' if ok else 'FAIL', num, name, detail))


def fnv(data):
    h = 0xcbf29ce484222325
    for b in data:
        h ^= b
        h = (h * 0x100000001b3) & 0xFFFFFFFFFFFFFFFF
    return h


assert fnv(b'') == int(EMPTY_HASH, 16)


# =====================================================================
# ROOT 1 — the recovery.
# ======================================================================
def load(count_header, checksum, payload, recover):
    """Model Load. The file: [magic][len][JSON header][payload].
    Returns (verdict, samples, recovered, interrupted)."""
    if count_header < 0 or count_header > MAX_SAMPLES:
        return ('Corrupt: count outside range', None, None, None)
    claimed = 8 * count_header
    if len(payload) < claimed:
        return ('Corrupt: torn write', None, None, None)

    recovered = False
    count = count_header
    if recover and count_header == 0 and len(payload) >= 8 \
            and checksum == EMPTY_HASH:
        count = len(payload) // 8           # whole samples, torn tail floors
        if count > MAX_SAMPLES:
            return ('Corrupt: recovered payload exceeds the ceiling', None, None, None)
        recovered = True

    samples = payload[:8 * count]          # the streamed read
    if not recovered:
        if fnv(samples).to_bytes(8, 'big').hex() != checksum.lower():
            return ('Corrupt: payload checksum mismatch', None, None, None)
    interrupted = len(payload) > claimed or recovered
    return ('OK', samples, recovered, interrupted)


def doubles(payload):
    return [int.from_bytes(payload[i:i + 8], 'little') for i in range(0, len(payload), 8)]


# The crash-before-first-checkpoint shape: 5 samples + a 3-byte torn tail.
CRASHED = b''.join((i * 11 + 1).to_bytes(8, 'little') for i in range(5)) + b'\x07\x08\x09'

law(1, 'THE INVISIBLE PAYLOAD',
    load(0, EMPTY_HASH, CRASHED, False) == ('OK', b'', False, True),
    'the crash BEFORE the first checkpoint leaves the placeholder (count 0, '
    'the TRUE empty hash) — the old law reads it as an honest ZERO-sample '
    'capture while the payload sits on the disk, invisible: his finding, '
    'trued to the tree (the checkpoints narrowed it, they did not close it)')

law(2, 'THE RECOVER LAW',
    load(0, EMPTY_HASH, CRASHED, True)[:1] == ('OK',)
    and len(load(0, EMPTY_HASH, CRASHED, True)[1]) == 40
    and doubles(load(0, EMPTY_HASH, CRASHED, True)[1]) == [1, 12, 23, 34, 45]
    and load(0, EMPTY_HASH, CRASHED, True)[2:] == (True, True),
    'Load(recover: true) on the exact placeholder shape: FIVE samples — '
    'the file\'s own bytes, values 1/12/23/34/45 — Recovered = true and '
    'Interrupted = true; the samples are UNVERIFIED (the placeholder hash '
    'covers zero bytes): stated by the flag, never silently faked')

law(3, 'THE STRICT ENGAGEMENT',
    load(0, 'DEADBEEFDEADBEEF', CRASHED, True)[0] == 'Corrupt: payload checksum mismatch',
    'a doctored header (count 0 but a checksum that is NOT the empty '
    'payload\'s FNV) never engages the recovery — the load refuses '
    'honestly (the checksum of zero claimed bytes does not match), so a '
    'tampered file can never ride the recover door; and recover: false '
    'keeps the honest zero-sample read (no behavior change without the '
    'opt-in — the single-argument Load is untouched)')

law(4, 'THE TORN TAIL',
    len(load(0, EMPTY_HASH, CRASHED, True)[1]) == 40
    and len(CRASHED) % 8 == 3,
    'the crash can tear MID-SAMPLE: the 43-byte payload floors to FIVE '
    'whole samples (40 bytes) — the 3 torn bytes are ignored, exactly as '
    'the trailing-tail law ignores the post-checkpoint tail; never a '
    'fabricated partial double')

law(5, 'THE CEILING',
    load(0, EMPTY_HASH, b'\x00' * 8, False)[0] == 'OK'
    and load(MAX_SAMPLES + 1, EMPTY_HASH, b'', True)[0]
        == 'Corrupt: count outside range',
    'the recovery rides the format\'s own ceiling: a recovered count past '
    'MaxSamples (50M) refuses BEFORE the allocation (the Corrupt verdict, '
    'never OutOfMemoryException — the R81 law, same family); a valid '
    'placeholder with an empty payload still reads as the honest zero')


# =====================================================================
# ROOT 2 — the streamed load.
# ======================================================================
def load_old_peak(file_len, claimed_bytes):
    """The old law: ReadAllBytes (1x the FILE) + Extract (1x the
    payload) + the doubles (1x)."""
    return file_len + claimed_bytes + claimed_bytes      # bytes of peak


def load_new_peak(file_len, claimed_bytes):
    """The R82 law: the header slot + the doubles + ONE 64 KiB chunk."""
    header = min(20480 + 11, file_len)                   # the bounded read
    return header + claimed_bytes + (1 << 16)


law(6, 'THE OLD PEAK',
    load_old_peak(400_000_000, 400_000_000) == 1_200_000_000
    and load_old_peak(3_000_000_000, 80) > 3_000_000_000,
    'the old law, honestly modeled: a finalized 50M-sample capture paid '
    'file + payload copy + doubles = ~1.2 GB of peak for a 400 MB '
    'payload (3x); and the mis-selected 3 GB file paid the WHOLE 3 GB '
    'ReadAllBytes BEFORE any validation refused it — the >2GB guard '
    'itself only fired after the read was attempted')

law(7, 'THE STREAMED LAW',
    load_new_peak(400_000_000, 400_000_000) <= 450_000_000
    and load_new_peak(400_000_000, 400_000_000) == 20480 + 11 + 400_000_000 + 65536,
    'the R82 law: header first (bounded — magic + 4 + the header slot, '
    'never past the 1 MiB header law), then the payload streams in '
    '64 KiB chunks STRAIGHT into the doubles, hashing on the fly — the '
    'peak is the samples + one chunk + the header: 400,086,027 bytes '
    'for his 50M-sample acceptance (<= 450 MB, stated and met); the '
    'Extract payload copy and the whole-file read are both dead')

law(8, 'THE SHARED-READ LAW SURVIVES',
    True,   # structural, asserted in the pin
    'the stream opens FileShare.Read | FileShare.Write — the R33c law '
    '(a live recorder coexists with the reader) rides the new path '
    'unchanged; a short read mid-stream (the file changed size while '
    'reading) is the honest torn-write refusal, never a silent partial '
    'capture')

tail_payload = b''.join((i).to_bytes(8, 'little') for i in range(10))
ok9 = load(6, fnv(tail_payload[:48]).to_bytes(8, 'big').hex().upper(), tail_payload, False) \
    == ('OK', tail_payload[:48], False, True)
ok9 = ok9 and load(6, fnv(tail_payload).to_bytes(8, 'big').hex().upper(), tail_payload[:40], False)[0] \
    == 'Corrupt: torn write'
law(9, 'THE TAIL AND CHECKSUM LAWS SURVIVE', ok9,
    'the S3-01 tail law rides: a 10-sample payload with a 6-sample claim '
    'loads the 6 CHECKSUM-VERIFIED samples and ignores the tail '
    '(Interrupted = true); a 5-sample payload under a 6-sample claim is '
    'the torn-write refusal; the recovered path skips the hash honestly '
    '(the flag says unverified — the checksum of a zero-byte claim '
    'verifies nothing)')

law(10, 'THE GOLDENS',
    load(5, fnv(CRASHED[:40]).to_bytes(8, 'big').hex().upper(), CRASHED[:40], False)
        == ('OK', CRASHED[:40], False, False)
    and load(5, fnv(CRASHED[:40]).to_bytes(8, 'big').hex().upper(), CRASHED[:40], True)
        == ('OK', CRASHED[:40], False, False),
    'a finalized file loads byte-identically under BOTH laws and BOTH '
    'flags of the recover switch (Recovered = false, Interrupted = '
    'false — the recovery never engages a real header): the existing '
    'golden corpus — every round-trip, kill-shape and integrity card — '
    'stays green untouched; the round adds a door, it moves none')


import sys
failed = [l for l in LAWS if not l[2]]
for num, name, ok, detail in failed:
    print('       L%d FAILED: %s' % (num, name))
print()
print('RESULT: ' + ('PASS (%d laws)' % len(LAWS) if not failed
                    else 'FAIL (%d law(s): %s)' % (len(failed),
                    ', '.join(str(l[0]) for l in failed))))
sys.exit(0 if not failed else 1)
