# -*- coding: utf-8 -*-
"""R705l mirror -- LA storage M9, second half: the UNIFIED loader streams.

M9 named two files. R705k did LaSessionFile; this is the other:
"CaptureFile.LoadUnifiedCore: File.ReadAllBytes at :239 loads up to
MaxUnifiedPayloadBytes = 1 GiB plus the header in one shot, then
per-channel/per-group Extract allocations on top."

Now the header is read alone, the checksum streams in 64 KiB chunks, and
each channel block is read from the file at the point it is needed and
released once that channel is built.

Two passes over the payload, not one, and that is the interesting
decision. Hashing while extracting would save a pass but would move the
checksum comparison AFTER the descriptor validation -- so a file that is
both damaged and mis-declared would start reporting a different error
than it reports today. Order of validation is law here, so the pass was
paid for instead.

It also makes an older comment true. R81 wrote that a file past the load
ceiling "refuses BEFORE the checksum walk, never in the allocator" --
but File.ReadAllBytes had already allocated the whole file by then. Only
the header is read before that check now, so the claim finally holds.

Section C executes both loaders against each other over 11 capture
shapes at 4 chunk sizes; section E proves the comparison can fail.

Run:  /tmp/venv/bin/python tools/mirrors/mirror_r705l_unified_streaming.py
"""

import io
import os
import random
import re
import struct
import sys

ROOT = os.path.dirname(os.path.dirname(os.path.dirname(os.path.abspath(__file__))))
UNIFIED = os.path.join(ROOT, "OcsFFT_Solution", "src", "OcsFFT.Core",
                       "Capture", "CaptureFile.Unified.cs")
BASE = os.path.join(ROOT, "OcsFFT_Solution", "src", "OcsFFT.Core",
                    "Capture", "CaptureFile.cs")

SEED = 14695981039346656037
PRIME = 1099511628211
M64 = (1 << 64) - 1
MAGIC = b"ENFCAP\x00\x00"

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
    with io.open(path, encoding="utf-8-sig") as handle:
        return handle.read()


def strip_comments(text):
    """Structural greps run on CODE. This loader quotes M9's
    "File.ReadAllBytes" sentence in its own documentation, so a raw grep
    for that string's absence finds the comment explaining the absence.
    That exact mirror bug cost two false FAILs in R705k."""
    text = re.sub(r"/\*.*?\*/", "", text, flags=re.S)
    return re.sub(r"//[^\n]*", "", text)


def fnv(buf, off, cnt):
    h = SEED
    for i in range(off, off + cnt):
        h = ((h ^ buf[i]) * PRIME) & M64
    return "%016X" % h


def fnv_chunked(buf, off, cnt, chunk):
    h = SEED
    done = 0
    while done < cnt:
        want = min(chunk, cnt - done)
        for i in range(off + done, off + done + want):
            h = ((h ^ buf[i]) * PRIME) & M64
        done += want
    return "%016X" % h


def build(analog, digital, segs):
    payload = bytearray()
    for n in analog:
        payload += struct.pack("<%dd" % n,
                               *[random.uniform(-5, 5) for _ in range(n)])
    for n in digital:
        payload += struct.pack("<%dI" % n,
                               *[random.getrandbits(32) for _ in range(n)])
    if segs is not None:
        for k, n in enumerate(segs):
            starts = sorted(random.sample(range(digital[k]),
                                          min(n, digital[k]))) if n else []
            while len(starts) < n:
                starts.append(0)
            payload += struct.pack("<%di" % n, *starts)
    header = b'{"schema_version":3}'
    blob = bytearray(MAGIC) + struct.pack("<i", len(header)) + header + payload
    return blob, len(MAGIC) + 4, len(header)


def buffered(blob, hoff, hlen, analog, digital, segs):
    """HEAD: the whole file resident, every block a window into it."""
    base = hoff + hlen
    plen = len(blob) - base
    checksum = fnv(blob, base, plen)
    off = 0
    a, d, s = [], [], []
    for n in analog:
        a.append(list(struct.unpack("<%dd" % n,
                                    bytes(blob[base + off:base + off + 8 * n]))))
        off += 8 * n
    for n in digital:
        d.append(list(struct.unpack("<%dI" % n,
                                    bytes(blob[base + off:base + off + 4 * n]))))
        off += 4 * n
    if segs is not None:
        for n in segs:
            s.append(list(struct.unpack("<%di" % n,
                                        bytes(blob[base + off:base + off + 4 * n]))))
            off += 4 * n
    return checksum, a, d, (s if segs is not None else None), off, plen


def streamed(blob, hoff, hlen, analog, digital, segs, chunk):
    """R705l: header alone, then a streaming hash and a sequential walk."""
    base = hoff + hlen
    plen = len(blob) - base
    checksum = fnv_chunked(blob, base, plen, chunk)
    state = {"pos": base}
    off = 0
    a, d, s = [], [], []

    def block(nbytes):
        got = bytes(blob[state["pos"]:state["pos"] + nbytes])
        if len(got) != nbytes:
            raise ValueError("file ended inside the payload")
        state["pos"] += nbytes
        return got

    for n in analog:
        a.append(list(struct.unpack("<%dd" % n, block(8 * n))))
        off += 8 * n
    for n in digital:
        d.append(list(struct.unpack("<%dI" % n, block(4 * n))))
        off += 4 * n
    if segs is not None:
        for n in segs:
            s.append(list(struct.unpack("<%di" % n, block(4 * n))))
            off += 4 * n
    if off != plen or state["pos"] != base + plen:
        raise ValueError("payload walk ended at %d of %d bytes" % (off, plen))
    return checksum, a, d, (s if segs is not None else None), off, plen


print("=" * 70)
print("R705l -- M9 second half: the unified loader streams")
print("=" * 70)

src = read(UNIFIED)
code = strip_comments(src)
base_src = read(BASE)
base_code = strip_comments(base_src)

# ---------------------------------------------------------------- A
print("\n--- A. the shape M9 asked for ---")

check("File.ReadAllBytes" not in code,
      "File.ReadAllBytes is gone from the unified loader's code")
check("private static UnifiedCapture LoadUnifiedCore(string path, "
      "bool strictMsoAnalogDescriptors,\n            CancellationToken token)" in src,
      "LoadUnifiedCore gained a CancellationToken overload")
check("return LoadUnifiedCore(path, strictMsoAnalogDescriptors, "
      "CancellationToken.None);" in code,
      "...and the old signature survives as a forwarder, so LoadUnified "
      "and LoadUnifiedForMixedCapture did not have to change")
check("token.ThrowIfCancellationRequested();" in code,
      "the token is honoured at entry")
check("ReadFill(stream, chunk, 0, want, token)" in code,
      "...and threaded into the hashing pass, which is the long one")
m = re.search(r"private const int UnifiedChunkBytes = (\d+) \* 1024;", code)
check(m is not None and int(m.group(1)) == 64,
      "the chunk is 64 KiB, the same number the other two loaders use")

# ---------------------------------------------------------------- B
print("\n--- B. two passes, and the order of validation preserved ---")

check("Fnv1a64HexStreamed(path, headerOffset + headerLength, payloadLength, token)" in code,
      "pass 1 hashes the payload where it lies on disk")
check(code.find("Fnv1a64HexStreamed(path")
      < code.find("int payloadBase = headerOffset + headerLength;"),
      "the checksum still runs BEFORE the extraction, so a damaged file "
      "reports damage rather than a descriptor mismatch")
ceiling_at = code.find("payload exceeds the load ceiling")
checksum_at = code.find("Fnv1a64HexStreamed(path")
check(0 < ceiling_at < checksum_at,
      "the load ceiling still refuses before the checksum walk -- and now "
      "there is no allocator call in front of it, which is what R81's "
      "comment always claimed")
check("using (FileStream payload = OpenSharedRead(path))" in code,
      "pass 2 is a single sequential stream over the payload")
check("payload.Seek(payloadBase, SeekOrigin.Begin);" in code,
      "...seeked once to the payload base, not re-seeked per channel")
check("ReadPayloadBlock(payload, 8 * count, token)" in code
      and "ReadPayloadBlock(payload, 4 * count, token)" in code,
      "analog and digital blocks are read at the point they are needed")
check("CaptureSegments.Read(block, ref absolute, count, group.Words.Length)" in code
      and "int absolute = 0;" in code,
      "the seam block is rebased to its own start -- the mirror image of "
      "the rebase bug R701b guarded")

# ---------------------------------------------------------------- C
print("\n--- C. EXECUTED: streamed == buffered, 11 shapes x 4 chunks ---")

random.seed(705)
shapes = [([100], [], None), ([], [256], None), ([64, 64], [128], None),
          ([1], [1], None), ([0], [1], None), ([333], [777], None),
          ([10, 20, 30], [40, 50], None), ([128], [64], [7]),
          ([64, 64], [32, 32], [3, 5]), ([], [1000], [1]),
          ([2048], [2048], [16])]
cases = 0
bad = []
for analog, digital, segs in shapes:
    for chunk in (16, 64, 4096, 65536):
        blob, hoff, hlen = build(analog, digital, segs)
        cases += 1
        if (buffered(blob, hoff, hlen, analog, digital, segs)
                != streamed(blob, hoff, hlen, analog, digital, segs, chunk)):
            bad.append((analog, digital, segs, chunk))
check(not bad,
      "checksum, analog samples, digital words and seam starts identical "
      "over %d shape/chunk cases" % cases,
      repr(bad[:2]))
check(cases == 44, "the corpus is %d cases" % cases)

# ---------------------------------------------------------------- D
print("\n--- D. the walk invariant binds ---")

blob, hoff, hlen = build([100], [50], [4])
under = False
try:
    streamed(blob, hoff, hlen, [100], [50], [3], 65536)
except ValueError:
    under = True
check(under,
      "a payload the descriptors under-declare is refused rather than "
      "silently leaving bytes unread")
over = False
try:
    streamed(blob, hoff, hlen, [101], [50], [4], 65536)
except ValueError:
    over = True
check(over,
      "...and one they over-declare is refused rather than reading past "
      "the end")
check("the descriptors and the stream disagree" in src,
      "the shipped code carries that invariant, so `offset` is read and "
      "not merely written -- it would otherwise be dead surface once the "
      "stream position took over its job")

# ---------------------------------------------------------------- E
print("\n--- E. POSITIVE CONTROL: the comparison can fail ---")


def seam_rebase_bug(blob, hoff, hlen, analog, digital, segs, chunk):
    base = hoff + hlen
    plen = len(blob) - base
    checksum = fnv_chunked(blob, base, plen, chunk)
    state = {"pos": base}
    a, d, s = [], [], []

    def block(nbytes):
        got = bytes(blob[state["pos"]:state["pos"] + nbytes])
        state["pos"] += nbytes
        return got

    for n in analog:
        a.append(list(struct.unpack("<%dd" % n, block(8 * n))))
    for n in digital:
        d.append(list(struct.unpack("<%dI" % n, block(4 * n))))
    state["pos"] = base          # the bug: seams re-read from the start
    if segs is not None:
        for n in segs:
            s.append(list(struct.unpack("<%di" % n, block(4 * n))))
    return checksum, a, d, (s if segs is not None else None), 0, plen


caught = 0
for analog, digital, segs in (([128], [64], [7]), ([64, 64], [32, 32], [3, 5]),
                              ([2048], [2048], [16])):
    blob, hoff, hlen = build(analog, digital, segs)
    if (buffered(blob, hoff, hlen, analog, digital, segs)
            != seam_rebase_bug(blob, hoff, hlen, analog, digital, segs, 65536)):
        caught += 1
check(caught == 3,
      "a loader that forgets to advance past the digital groups before "
      "the seams is caught in 3 of 3 -- section C's green is a result")

blob, hoff, hlen = build([333], [777], None)
truth = buffered(blob, hoff, hlen, [333], [777], None)
first_chunk_only = (fnv(blob, hoff + hlen, 64),) + truth[1:]
check(truth != first_chunk_only,
      "...and a hash that stops after the first chunk is caught too")

# ---------------------------------------------------------------- F
print("\n--- F. the surface this round retired ---")

check("private static byte[] Extract(byte[] source, int offset, int length)"
      not in base_code,
      "CaptureFile.Extract is gone: the unified loader was its only "
      "caller, and copying a window out of a resident file buffer is a "
      "thing this type no longer does")
check("Extract(all," not in code,
      "...and nothing in the unified loader still calls it")

print("\n" + "=" * 70)
print("PASSED: %d   FAILED: %d" % (PASS, FAIL))
print("=" * 70)
sys.exit(1 if FAIL else 0)
