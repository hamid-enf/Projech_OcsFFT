# -*- coding: utf-8 -*-
"""R705k mirror -- LA storage M9: the LA session loader streams, and the
streaming is proved byte-identical to the whole-file read it replaces.

M9: "LaSessionFile.Load: File.ReadAllBytes materialises the whole file
(about 400 MB at the 50 M-word ceiling), then copies the payload into a
second byte[] (+400 MB), then allocates new uint[wordsCount] (+200 MB).
Peak about 1 GB ... with three full passes and NO CancellationToken.
Contrast CaptureFile.LoadCore, which DOES stream in 64 KiB chunks with a
token and hashes on the fly -- the same discipline was never applied to
the LA session or the unified loader."

R701b already removed the duplicate payload buffer (400 + 400 + 200 ->
400 + 200). R705k removes the remaining 400: the header is read on its
own, then the payload streams in 64 KiB chunks straight into the uint[]
that is returned anyway, hashing as it goes, under a CancellationToken.
Peak becomes the words plus one chunk.

The risk in a change like this is not the memory, it is that a streaming
reader quietly differs from the buffered one it replaces -- a chunk that
straddles the boundary between the words and the seam tail, or a hash
that forgets to carry. There is no .NET here, so BOTH loaders are
transliterated and executed against each other over random payloads at
four chunk sizes, with the boundary deliberately placed before, on and
after a chunk edge. Section E then proves the comparison can FAIL, by
running two plausible wrong implementations through it.

Also recorded: M9's companion worry about (int)wordsCount * 4 is already
guarded -- wordsCount is refused above MaxLaWords = 50 000 000, and
200 000 000 fits an int with room to spare.

Run:  /tmp/venv/bin/python tools/mirrors/mirror_r705k_session_streaming.py
"""

import io
import os
import random
import re
import struct
import sys

ROOT = os.path.dirname(os.path.dirname(os.path.dirname(os.path.abspath(__file__))))
SESSION = os.path.join(ROOT, "OcsFFT_Solution", "src", "OcsFFT.Core",
                       "Capture", "LaSessionFile.cs")

SEED = 14695981039346656037
PRIME = 1099511628211
M64 = (1 << 64) - 1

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
    """Structural greps must run on CODE. This file DOCUMENTS the very
    constructs it removed -- it quotes M9's "File.ReadAllBytes" sentence
    and points at CaptureFile.Unified.cs by name -- so a raw grep for
    their absence finds the comment explaining the absence and reports a
    fault that is not there. That is a mirror bug, caught here twice."""
    text = re.sub(r"/\*.*?\*/", "", text, flags=re.S)
    return re.sub(r"//[^\n]*", "", text)


def fnv_window(buf, off, cnt):
    h = SEED
    for i in range(off, off + cnt):
        h = ((h ^ buf[i]) * PRIME) & M64
    return "%016X" % h


def fnv_step(h, buf, off, cnt):
    for i in range(off, off + cnt):
        h = ((h ^ buf[i]) * PRIME) & M64
    return h


def buffered_loader(payload, words_count, seg_count):
    """The shape R701b shipped: whole payload resident, hash a window,
    BlockCopy the words, read the seams from the same array."""
    wb = words_count * 4
    checksum = fnv_window(payload, 0, len(payload))
    words = list(struct.unpack("<%dI" % words_count, bytes(payload[:wb])))
    segs = (list(struct.unpack("<%di" % seg_count,
                               bytes(payload[wb:wb + seg_count * 4])))
            if seg_count else None)
    return checksum, words, segs


def streaming_loader(payload, words_count, seg_count, chunk):
    """R705k, transliterated from the shipped C#."""
    wb = words_count * 4
    words = bytearray(wb)
    tail = bytearray(seg_count * 4)
    running = SEED
    done = 0
    total = len(payload)
    while done < total:
        want = min(chunk, total - done)
        block = payload[done:done + want]
        running = fnv_step(running, block, 0, want)
        into = 0
        if done < wb:
            into = min(wb - done, want)
            words[done:done + into] = block[:into]
        if into < want:
            at = done + into - wb
            tail[at:at + (want - into)] = block[into:want]
        done += want
    checksum = "%016X" % running
    w = list(struct.unpack("<%dI" % words_count, bytes(words)))
    s = (list(struct.unpack("<%di" % seg_count, bytes(tail)))
         if seg_count else None)
    return checksum, w, s


print("=" * 70)
print("R705k -- M9: the session loader streams, proved against the old one")
print("=" * 70)

src = read(SESSION)
code = strip_comments(src)

# ---------------------------------------------------------------- A
print("\n--- A. the shape M9 asked for ---")

check("public static LaSessionDocument Load(string path, CancellationToken token)"
      in src,
      "Load now has a CancellationToken overload, the thing M9 says it "
      "lacks")
check("return Load(path, CancellationToken.None);" in src,
      "...and the old one-argument Load still exists, forwarding -- no "
      "caller had to change")
check("token.ThrowIfCancellationRequested();" in src,
      "the token is actually honoured")

body = code[code.find("public static LaSessionDocument Load(string path, CancellationToken"):]
body = body[:body.find("\n        }\n") + 12] if "\n        }\n" in body else body
check(body.count("token.ThrowIfCancellationRequested()") >= 2,
      "...at entry AND inside the read loop, so a cancel during a long "
      "payload is noticed rather than waited out")

check("File.ReadAllBytes" not in code,
      "File.ReadAllBytes is gone from the CODE of this file entirely "
      "(the comment quoting M9 still names it, which is why this reads "
      "the stripped source)")
check("FileOptions.SequentialScan" in src,
      "the reads declare sequential access")

m = re.search(r"private const int PayloadChunkBytes = (\d+) \* 1024;", src)
check(m is not None and int(m.group(1)) == 64,
      "the chunk is 64 KiB, matching CaptureFile.LoadCore's -- one "
      "number governs both loaders")

# ---------------------------------------------------------------- B
print("\n--- B. the hash is carried, not restarted ---")

check("private static ulong Fnv1a64Step(" in src,
      "an incremental FNV-1a step exists")
check("private const ulong Fnv1a64Seed = 14695981039346656037UL;" in src,
      "...seeded with the same constant as the buffered overloads")
check("hash *= 1099511628211UL;" in src,
      "...and the same prime")
check("running = Fnv1a64Step(running, chunk, 0, want);" in src,
      "the running value is threaded through the loop")
check("private static void ReadExactly(" in src,
      "a short read is refused rather than treated as end-of-file, "
      "which is how a streaming loader silently truncates")
check('throw Corrupt("file ended inside the payload")' in src,
      "...by name")

# ---------------------------------------------------------------- C
print("\n--- C. EXECUTED: streaming == buffered, over 4 chunk sizes ---")

random.seed(705)
cases = 0
mismatches = 0
for chunk in (16, 64, 256, 64 * 1024):
    for words_count in (1, 2, 3, 15, 16, 17, 63, 64, 65, 255, 1000):
        for seg_count in sorted(set([0, 1, 2, 7,
                                     words_count - 1 if words_count > 1 else 0])):
            payload = bytearray(random.getrandbits(8)
                                for _ in range((words_count + seg_count) * 4))
            cases += 1
            if (buffered_loader(payload, words_count, seg_count)
                    != streaming_loader(payload, words_count, seg_count, chunk)):
                mismatches += 1

check(mismatches == 0,
      "checksum, words and seams identical over %d cases" % cases,
      "%d mismatches" % mismatches)
check(cases >= 200,
      "the corpus is %d cases, not a token few" % cases)

# ---------------------------------------------------------------- D
print("\n--- D. the boundary placed before, on and after a chunk edge ---")

straddle = 0
for word_bytes in range(56, 76, 4):
    wc = word_bytes // 4
    for sc in (0, 1, 3):
        payload = bytearray(random.getrandbits(8) for _ in range((wc + sc) * 4))
        same = (buffered_loader(payload, wc, sc)
                == streaming_loader(payload, wc, sc, 64))
        if not same:
            straddle += 1
check(straddle == 0,
      "with a 64-byte chunk and the word/seam boundary walked across it "
      "(56, 60, 64, 68, 72 bytes), the two agree every time")

# ---------------------------------------------------------------- E
print("\n--- E. POSITIVE CONTROL: the comparison can fail ---")


def straddle_bug(payload, words_count, seg_count, chunk):
    """Assumes a chunk never crosses the word/seam line."""
    wb = words_count * 4
    words = bytearray(wb)
    tail = bytearray(seg_count * 4)
    running = SEED
    done = 0
    while done < len(payload):
        want = min(chunk, len(payload) - done)
        block = payload[done:done + want]
        running = fnv_step(running, block, 0, want)
        if done < wb:
            take = min(want, wb - done)
            words[done:done + take] = block[:take]
        else:
            tail[done - wb:done - wb + want] = block[:want]
        done += want
    return ("%016X" % running,
            list(struct.unpack("<%dI" % words_count, bytes(words))),
            list(struct.unpack("<%di" % seg_count, bytes(tail)))
            if seg_count else None)


caught = 0
for wc, sc in ((15, 3), (17, 1), (14, 3), (18, 3)):
    payload = bytearray(random.getrandbits(8) for _ in range((wc + sc) * 4))
    if buffered_loader(payload, wc, sc) != straddle_bug(payload, wc, sc, 64):
        caught += 1
check(caught == 4,
      "a loader that ignores the straddle is caught in 4 of 4 cases -- "
      "so section C's green is a result, not a tautology")

payload = bytearray(random.getrandbits(8) for _ in range(300 * 4))
forgot_carry = (fnv_window(payload, 0, 64),) + streaming_loader(payload, 300, 0, 64)[1:]
check(buffered_loader(payload, 300, 0) != forgot_carry,
      "a loader that hashes only the first chunk is caught too")

# ---------------------------------------------------------------- F
print("\n--- F. what M9 also worried about, and what is left ---")

ceiling_check_at = code.find("if (wordsCount <= 0 || wordsCount > MaxLaWords)")
words_alloc_at = code.find("var words = new uint[wordsCount];")
check(ceiling_check_at > 0 and words_alloc_at > 0
      and ceiling_check_at < words_alloc_at,
      "wordsCount is refused outside the ceiling BEFORE the uint[] is "
      "allocated -- asserted by position, because §8.1 names the reorder "
      "as the way this turns Critical: 'reordering :205 after them turns "
      "both into silent negative-length BlockCopy arguments with no "
      "other guard in the path'",
      "ceiling at %d, allocation at %d" % (ceiling_check_at, words_alloc_at))
m = re.search(r"public const long MaxLaWords = (\d+) \* (\d+) \* (\d+);", src)
ceiling = (int(m.group(1)) * int(m.group(2)) * int(m.group(3))) if m else 0
check(ceiling == 50000000, "MaxLaWords is 50 000 000", repr(ceiling))
check(ceiling * 4 < 2147483647,
      "so (int)wordsCount * 4 is %d, comfortably inside an int -- the "
      "overflow one might suspect here cannot happen" % (ceiling * 4))

check("CaptureFile.Unified" not in code,
      "the unified loader is a SEPARATE file and is NOT changed here: "
      "M9 names it too, and it deserves the same treatment, but a "
      "second format's load path is its own round with its own proof")

print("\n" + "=" * 70)
print("PASSED: %d   FAILED: %d" % (PASS, FAIL))
print("=" * 70)
sys.exit(1 if FAIL else 0)
