# -*- coding: utf-8 -*-
"""R701b mirror -- LA audit M9: the .enfla loader's duplicate payload.

THE FINDING (report section M9, confirmed against HEAD). LaSessionFile
.Load read the whole file with File.ReadAllBytes, then copied the payload
out of that buffer into a SECOND byte[] of the same size, then allocated
the uint[] on top. At the shipped ceiling -- MaxLaWords = 50 000 000
words -- that is roughly 400 + 400 + 200 MB live at once for one load,
with three full passes over the bytes.

The second buffer bought nothing but a zero base index. Every consumer
of it takes an offset:

  * the checksum, which has an (offset, count) form,
  * Buffer.BlockCopy, which takes a source offset,
  * CaptureSegments.Read, which already threads `ref int offset`.

The loader next door proves the point: CaptureFile.Unified.cs has hashed
in place since it was written. The LA session loader never inherited the
discipline.

WHAT THIS MIRROR CHECKS. A memory fix that changes a loaded byte is not a
fix, so sections C and D build real .enfla-shaped files and run BOTH
loader shapes over them -- the copying one and the in-place one --
asserting the words, the segment starts and the checksum come out
identical, including at the boundaries where an offset bug hides (zero
segments, many segments, a one-word record, a header whose length shifts
the payload off a 4-byte multiple). Section E proves the checksum
overload is the same function as the whole-array one, which is the single
most dangerous thing to get wrong: a hash that silently differs would
reject every previously written file.

Run:  /tmp/venv/bin/python tools/mirrors/mirror_r701b_session_inplace.py
"""

import hashlib
import io
import json
import os
import random
import re
import struct
import sys

ROOT = os.path.dirname(os.path.dirname(os.path.dirname(os.path.abspath(__file__))))
LA_SRC = os.path.join(ROOT, "OcsFFT_Solution", "src", "OcsFFT.Core",
                      "Capture", "LaSessionFile.cs")
UNI_SRC = os.path.join(ROOT, "OcsFFT_Solution", "src", "OcsFFT.Core",
                       "Capture", "CaptureFile.Unified.cs")
SEG_SRC = os.path.join(ROOT, "OcsFFT_Solution", "src", "OcsFFT.Core",
                       "Capture", "CaptureSegments.cs")

PASS = 0
FAIL = 0


def check(ok, label, detail=""):
    global PASS, FAIL
    if ok:
        PASS += 1
        print("PASS  " + label)
    else:
        FAIL += 1
        print("FAIL  " + label + ("   [" + detail + "]" if detail else ""))


def read(path):
    with io.open(path, encoding="utf-8") as handle:
        return handle.read()


def strip_comments(text):
    text = re.sub(r"/\*.*?\*/", "", text, flags=re.S)
    return re.sub(r"//[^\n]*", "", text)


def body_of(text, signature):
    at = text.find(signature)
    if at < 0:
        return ""
    start = text.find("{", at)
    if start < 0:
        return ""
    depth = 0
    for i in range(start, len(text)):
        if text[i] == "{":
            depth += 1
        elif text[i] == "}":
            depth -= 1
            if depth == 0:
                return text[start:i + 1]
    return ""


def statements(body):
    return [re.sub(r"\s+", " ", p).strip()
            for p in re.split(r"[;{}]", body) if p.strip()]


def fingerprint(body):
    return hashlib.sha256("|".join(statements(body)).encode("utf-8")).hexdigest()[:16]


# =====================================================================
# The model
# =====================================================================

MAGIC = b"ENFLA\0"          # shape only; the real constant is checked below
FNV_BASIS = 14695981039346656037
FNV_PRIME = 1099511628211


def fnv1a64_hex(data, offset=0, count=None):
    """Transliteration of LaSessionFile.Fnv1a64Hex(data, offset, count)."""
    if count is None:
        count = len(data) - offset
    h = FNV_BASIS
    end = offset + count
    for i in range(offset, end):
        h ^= data[i]
        h = (h * FNV_PRIME) & 0xFFFFFFFFFFFFFFFF
    return "%016X" % h


def build_file(words, segment_starts, header_pad=0, magic=MAGIC):
    """An .enfla-shaped file: magic, int32 header length, header, payload."""
    words_bytes = struct.pack("<%dI" % len(words), *words)
    seg_bytes = struct.pack("<%dI" % len(segment_starts), *segment_starts)
    payload = words_bytes + seg_bytes
    header = {
        "schema_version": 2,
        "words_count": len(words),
        "segment_count": len(segment_starts),
        "words_kind": "displayed",
        "lane_count": 8,
        "sample_rate": 1000000.0,
        "checksum_fn": "fnv1a64",
        "payload_checksum": fnv1a64_hex(payload),
        "pad": "x" * header_pad,
    }
    header_bytes = json.dumps(header).encode("utf-8")
    blob = magic + struct.pack("<i", len(header_bytes)) + header_bytes + payload
    return bytearray(blob), header, len(header_bytes)


def load_copying(blob, header, header_length):
    """HEAD: copy the payload into its own buffer first."""
    header_offset = len(MAGIC) + 4
    payload_length = len(blob) - header_offset - header_length
    payload = bytearray(payload_length)
    payload[0:payload_length] = blob[header_offset + header_length:
                                     header_offset + header_length + payload_length]
    digest = fnv1a64_hex(payload)
    words_count = header["words_count"]
    seg_count = header["segment_count"]
    words = list(struct.unpack_from("<%dI" % words_count, bytes(payload), 0))
    seg_offset = words_count * 4
    segs = list(struct.unpack_from("<%dI" % seg_count, bytes(payload), seg_offset))
    return digest, words, segs, payload_length


def load_in_place(blob, header, header_length):
    """R701b: hash and read where the bytes already are."""
    header_offset = len(MAGIC) + 4
    payload_length = len(blob) - header_offset - header_length
    payload_offset = header_offset + header_length
    digest = fnv1a64_hex(blob, payload_offset, payload_length)
    words_count = header["words_count"]
    seg_count = header["segment_count"]
    words = list(struct.unpack_from("<%dI" % words_count, bytes(blob), payload_offset))
    seg_offset = payload_offset + words_count * 4
    segs = list(struct.unpack_from("<%dI" % seg_count, bytes(blob), seg_offset))
    return digest, words, segs, payload_length


# =====================================================================
print("=" * 70)
print("R701b -- LA audit M9: the .enfla loader's duplicate payload")
print("=" * 70)

la = strip_comments(read(LA_SRC))
uni = strip_comments(read(UNI_SRC))
seg = strip_comments(read(SEG_SRC))

# ---------------------------------------------------------------- A
print("\n--- A. the finding, re-derived from the shipped constants ---")

m = re.search(r"MaxLaWords\s*=\s*50\s*\*\s*1000\s*\*\s*1000", la)
check(m is not None, "MaxLaWords is still 50 000 000 words")
MAX_WORDS = 50 * 1000 * 1000
words_mb = MAX_WORDS * 4 / 1e6
check(abs(words_mb - 200.0) < 0.5,
      "...which is %.0f MB of words; with at most one boundary between each "
      "pair, the payload ceiling is about %.0f MB" % (words_mb, words_mb * 2))
check(round(words_mb * 2 + words_mb * 2 + words_mb) == 1000,
      "HEAD's peak at the ceiling: %.0f MB whole-file + %.0f MB payload copy "
      "+ %.0f MB words = about 1 GB for one load"
      % (words_mb * 2, words_mb * 2, words_mb))

# R705k SUPERSEDED the shape this section used to grep. R701b removed
# the duplicate payload BUFFER and said, in section F below, that the
# whole-file READ remained and was deliberately left for a later round.
# That round happened, so the loader is now the streaming one and the
# work lives in the token overload. The checks are rewritten to the new
# reality rather than deleted: what R701b proved -- that the offset
# arithmetic and the windowed hash are right -- is exactly what the
# streaming version inherited, and sections C, D and E still execute it.
load_body = body_of(la, "public static LaSessionDocument Load(string path, CancellationToken token)")
check(bool(load_body), "LaSessionFile.Load(path, token) located")
forward = body_of(la, "public static LaSessionDocument Load(string path)")
check("return Load(path, CancellationToken.None);" in forward,
      "the one-argument Load survives as a forwarder, so R701b's callers "
      "still compile unchanged")
check("File.ReadAllBytes" not in load_body,
      "the whole-file read is GONE -- R705k closed what section F recorded "
      "as open")

# ---------------------------------------------------------------- B
print("\n--- B. the copy is gone and every consumer took an offset ---")

check("var payload = new byte[payloadLength];" not in load_body,
      "the second payload buffer R701b removed has not come back")
check("Buffer.BlockCopy(all, headerOffset + headerLength, payload" not in load_body,
      "...and neither has the 400 MB copy that filled it")
check("int payloadOffset = headerOffset + headerLength;" in load_body,
      "a single payloadOffset still names where the payload starts -- now "
      "it is where the stream SEEKS to")
check("stream.Seek(payloadOffset, SeekOrigin.Begin);" in load_body,
      "...and that is exactly what it is used for")
check("running = Fnv1a64Step(running, chunk, 0, want);" in load_body,
      "the checksum is still computed over the payload where it lies, now "
      "carried across chunks instead of taken over one window")
check("Buffer.BlockCopy(chunk, 0, words, (int)done, intoWords)" in load_body,
      "the words are filled straight from the chunk, so they are never "
      "held twice")
check("CaptureSegments.Read(segmentTail, ref segmentOffset, segmentCount, (int)wordsCount)" in load_body,
      "the segment reader is pointed at the small seam tail")
check("int tailAt = (int)(done + intoWords - wordBytes);" in load_body,
      "...with the tail index rebased past the words. This is the SAME "
      "class of bug R701b guarded against -- getting the rebase wrong "
      "reads words as segment starts and usually still parses -- only now "
      "the offset is into the chunk, which is why mirror_r705k walks the "
      "boundary across a chunk edge")

seg_read = body_of(seg, "public static int[] Read(byte[] payload, ref int offset, int count, int sampleCount)")
check("payload[offset]" in seg_read and "offset += 4;" in seg_read,
      "CaptureSegments.Read was already offset-based -- it needed no change")

check("Fnv1a64HexStreamed(path, headerOffset + headerLength" in uni,
      "the unified loader next door is where this discipline came from, and "
      "R705l has since carried it further than R701b did: it hashes the "
      "payload where it lies ON DISK. Both loaders now stream")

# ---------------------------------------------------------------- C
print("\n--- C. EXECUTED: the two loaders agree, byte for byte ---")

cases = []
cases.append(("one word, no segments", [0xDEADBEEF], [], 0))
cases.append(("empty-ish record", [1], [], 0))
cases.append(("no segments", [i * 2654435761 & 0xFFFFFFFF for i in range(1000)], [], 0))
cases.append(("one segment", [i & 0xFFFFFFFF for i in range(500)], [250], 0))
cases.append(("many segments", [i & 0xFFFFFFFF for i in range(4096)],
              list(range(64, 4096, 64)), 0))
cases.append(("header padded odd", [i & 0xFFFFFFFF for i in range(300)], [150], 1))
cases.append(("header padded 2", [i & 0xFFFFFFFF for i in range(300)], [150], 2))
cases.append(("header padded 3", [i & 0xFFFFFFFF for i in range(300)], [150], 3))
cases.append(("header padded 7", [i & 0xFFFFFFFF for i in range(300)], [150], 7))
cases.append(("max-ish words", [0xFFFFFFFF] * 2048, [1024], 0))
rng = random.Random(0x701B)
for t in range(10):
    n = rng.randint(1, 900)
    segs = sorted(rng.sample(range(1, n), min(rng.randint(0, 6), max(0, n - 1))))
    cases.append(("random %d" % t, [rng.getrandbits(32) for _ in range(n)],
                  segs, rng.randint(0, 9)))

bad = []
for name, words, segs, pad in cases:
    blob, header, hlen = build_file(words, segs, pad)
    a = load_copying(blob, header, hlen)
    b = load_in_place(blob, header, hlen)
    if a != b:
        bad.append("%s: %r vs %r" % (name, a[0:1] + (a[1][:3], a[2]), b[0:1] + (b[1][:3], b[2])))
    elif a[1] != words or a[2] != segs:
        bad.append("%s: the model itself does not round-trip" % name)

check(not bad,
      "checksum, words and segment starts identical over %d files "
      "(header padding 0..9, 0..63 segments, 1..4096 words)" % len(cases),
      "; ".join(bad[:3]))

# the checksum must match what Save wrote -- a drifted hash rejects every file
digest_bad = []
for name, words, segs, pad in cases:
    blob, header, hlen = build_file(words, segs, pad)
    stored = header["payload_checksum"]
    if load_in_place(blob, header, hlen)[0] != stored:
        digest_bad.append(name)
check(not digest_bad,
      "the in-place checksum equals the one Save stored, on every file -- a "
      "hash that drifted would reject every .enfla ever written",
      "; ".join(digest_bad[:3]))

# ---------------------------------------------------------------- D
print("\n--- D. POSITIVE CONTROL: the offset bugs this change could hide ---")


def load_forgot_rebase(blob, header, header_length):
    """Ablation: pass `all` but keep the payload-relative segment offset."""
    header_offset = len(MAGIC) + 4
    payload_offset = header_offset + header_length
    words_count = header["words_count"]
    seg_count = header["segment_count"]
    words = list(struct.unpack_from("<%dI" % words_count, bytes(blob), payload_offset))
    seg_offset = words_count * 4          # <-- not rebased
    segs = list(struct.unpack_from("<%dI" % seg_count, bytes(blob), seg_offset))
    return words, segs


def load_hash_whole_file(blob, header, header_length):
    """Ablation: hash the entire buffer instead of the payload window."""
    return fnv1a64_hex(blob)


caught_rebase = 0
caught_hash = 0
for name, words, segs, pad in cases:
    if not segs:
        continue
    blob, header, hlen = build_file(words, segs, pad)
    _, bad_segs = load_forgot_rebase(blob, header, hlen)
    if bad_segs != segs:
        caught_rebase += 1
    if load_hash_whole_file(blob, header, hlen) != header["payload_checksum"]:
        caught_hash += 1

check(caught_rebase > 0,
      "forgetting to rebase the segment offset is CAUGHT on %d of the "
      "segmented files -- section C's agreement is load-bearing" % caught_rebase,
      "the corpus cannot see a missing rebase")
check(caught_hash > 0,
      "hashing the whole buffer instead of the payload window is CAUGHT on "
      "%d files" % caught_hash)

# a one-byte flip anywhere in the payload must still be caught by the checksum
flip_missed = 0
for name, words, segs, pad in cases[:8]:
    blob, header, hlen = build_file(words, segs, pad)
    header_offset = len(MAGIC) + 4
    at = header_offset + hlen
    if at >= len(blob):
        continue
    blob[at] ^= 0x01
    if load_in_place(blob, header, hlen)[0] == header["payload_checksum"]:
        flip_missed += 1
check(flip_missed == 0,
      "a one-byte flip at the very first payload byte is still caught by the "
      "in-place checksum (the window starts where it should, not one byte late)")

# ---------------------------------------------------------------- E
print("\n--- E. the two checksum overloads are ONE function ---")

whole = body_of(la, "private static string Fnv1a64Hex(byte[] data)\n")
check("return Fnv1a64Hex(data, 0, data.Length);" in whole,
      "the whole-array overload FORWARDS to the windowed one, so there is a "
      "single implementation and the two cannot drift apart")
window = body_of(la, "private static string Fnv1a64Hex(byte[] data, int offset, int count)")
check("int end = offset + count;" in window and "for (int i = offset; i < end; i++)" in window,
      "the windowed form walks exactly [offset, offset + count)")
check("14695981039346656037UL" in window and "1099511628211UL" in window,
      "...with the same FNV-1a basis and prime Save uses")

model_vs_shipped = []
for name, words, segs, pad in cases[:6]:
    blob, header, hlen = build_file(words, segs, pad)
    header_offset = len(MAGIC) + 4
    po = header_offset + hlen
    pl = len(blob) - po
    if fnv1a64_hex(blob, po, pl) != fnv1a64_hex(bytearray(blob[po:po + pl])):
        model_vs_shipped.append(name)
check(not model_vs_shipped,
      "hashing a window equals hashing the copied slice, on every file -- the "
      "equality the whole change rests on",
      "; ".join(model_vs_shipped))

# ---------------------------------------------------------------- F
print("\n--- F. what is NOT fixed, stated rather than implied ---")

# What this section used to assert, kept verbatim so the record reads
# straight: "the whole-file read REMAINS: peak is now about 600 MB at
# the ceiling, not 200 MB ... a larger rewrite of a strict validator,
# deliberately not attempted in the same round as the copy removal",
# and "the load still takes no CancellationToken, so M9's uncancellable
# half is open. Recorded, not quietly dropped."
#
# R705k did that rewrite. The point of leaving these two checks here,
# inverted, is that a recorded gap should be visibly CLOSED by the round
# that closes it rather than silently disappearing from the mirror that
# admitted it.
check("File.ReadAllBytes" not in load_body,
      "the whole-file read is gone: the header is read alone, the payload "
      "streams in 64 KiB chunks, and peak at the ceiling is the words plus "
      "one chunk -- about 200 MB, down from the 600 MB this section "
      "recorded and the 1 GB before R701b")
check("CancellationToken token" in load_body
      or "token.ThrowIfCancellationRequested();" in load_body,
      "...and the load takes a CancellationToken, so M9's uncancellable "
      "half is closed too. The equivalence is proved in "
      "mirror_r705k_session_streaming, section C")

drift = {}
for name, sig in (("Load",
                   "public static LaSessionDocument Load(string path, CancellationToken token)"),
                  ("Fnv1a64HexWindow",
                   "private static string Fnv1a64Hex(byte[] data, int offset, int count)")):
    body = body_of(la, sig)
    drift[name] = (fingerprint(body), len(statements(body)))

EXPECTED = {
    # R706 re-pin. The statement COUNT is unchanged at 108: exactly one
    # statement differs, `new byte[headerOffset + 4]` becoming
    # `new byte[headerOffset]`. That read consumed four bytes it never
    # copied back, so the cursor the header read continued from had
    # already passed the opening `{`, newline and two indent spaces of
    # every header Json.Write emits, and no .enfla would open.
    # Section C above -- the two loaders agreeing byte for byte over
    # 20 files -- was re-run before this line was touched, and still
    # passes: this mirror models the PAYLOAD read, which the repair
    # does not reach. The pin moves; the law it guards does not.
    "Load": ("3ffab92933abf786", 108),   # R705k streaming, R706 prefix repair
    "Fnv1a64HexWindow": ("2ab19614dd5f0f62", 9),
}
for name in ("Load", "Fnv1a64HexWindow"):
    want_fp, want_n = EXPECTED[name]
    got_fp, got_n = drift[name]
    check(got_fp == want_fp and got_n == want_n,
          "%s is the logic this mirror models (%d statements, fingerprint %s)"
          % (name, want_n, want_fp),
          "C# CHANGED: %d statements / %s -- re-derive the model, confirm "
          "section C still passes, and only then re-pin" % (got_n, got_fp))

print("\n" + "=" * 70)
print("PASSED: %d   FAILED: %d" % (PASS, FAIL))
print("=" * 70)
sys.exit(1 if FAIL else 0)
