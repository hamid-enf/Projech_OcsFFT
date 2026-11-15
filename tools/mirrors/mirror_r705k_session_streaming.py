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

R706 adds section G, and the reason it exists is worth stating plainly:
sections C and D are a proof about the payload LOOP, handed a payload
that was already sliced out of the file. They were green while the
loader was unable to open a single session, because the defect was in
the header read three lines earlier -- four bytes consumed past the
prefix, a cursor left standing past them, and every header arriving
without its opening brace. A streaming proof that never moves a cursor
is not a proof about streaming. Section G writes a file with Save and
reads it back with Load, and puts the defect back to show it binds.

Run:  /tmp/venv/bin/python tools/mirrors/mirror_r705k_session_streaming.py
"""

import io
import json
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

# ---------------------------------------------------------------- G
print("\n--- G. EXECUTED: Save -> bytes -> Load, with a real cursor ---")

# R706. Sections C and D above are a proof about the PAYLOAD loop, and
# they are a good one -- they caught every straddle a chunked copy can
# get wrong. What they never did was read a header, because they were
# handed `payload` already sliced out of the file. The defect they
# therefore could not see lived three lines earlier: the loader read
# `headerOffset + 4` bytes into `head`, copied only `headerOffset` of
# them into `all`, and let the next read continue from a cursor that had
# already passed the other four. Those four were '{', newline, and two
# spaces -- the start of Json.Write's indented object -- so EVERY .enfla
# arrived at Json.Read as `"schema_version": 2, ...` and threw
# "':' is invalid after a single JSON value ... BytePositionInLine: 16".
#
# Two things are asserted from here down. First the general law, read
# out of the shipped source: THE PREFIX READ MUST EQUAL THE PREFIX KEPT.
# Second the executable round trip, with a cursor, so that the law is
# not merely spelled correctly but behaves.

head_alloc = re.search(r"var head = new byte\[([^\]]+)\];", code)
head_copy = re.search(r"Buffer\.BlockCopy\(head, 0, all, 0, ([^)]+)\);", code)
check(head_alloc is not None and head_copy is not None,
      "the header prefix is read into `head` and copied into `all`")
if head_alloc and head_copy:
    read_expr = head_alloc.group(1).strip()
    kept_expr = head_copy.group(1).strip()
    check(read_expr == kept_expr,
          "WHAT YOU READ, YOU MUST KEEP: the byte count read into `head` "
          "(%r) is the same expression as the count copied out of it "
          "(%r). A stream read is not an index -- every byte the probe "
          "consumes past what it keeps is a byte the NEXT read will "
          "never see, and the header loses its front." % (read_expr, kept_expr),
          "read %r but kept %r" % (read_expr, kept_expr))

# --- the transliteration -------------------------------------------------
LA_MAGIC = b"ENFLAS01"


def json_write(root, depth=0):
    """Json.cs WriteDictionary: '{', then per pair newline + two-space
    indent per level, '": "', value; closing newline + indent + '}'.
    Json.Write appends one trailing newline at depth 0. The exact shape
    matters here: it is what puts four bytes in front of the first key."""
    if not root:
        return "{}"
    out = "{"
    first = True
    for key, value in root.items():
        if not first:
            out += ","
        first = False
        out += "\n" + "  " * (depth + 1) + '"' + key + '": '
        if isinstance(value, dict):
            out += json_write(value, depth + 1)
        elif isinstance(value, bool):
            out += "true" if value else "false"
        elif isinstance(value, str):
            out += '"' + value + '"'
        else:
            out += repr(value)
    out += "\n" + "  " * depth + "}"
    return out + ("\n" if depth == 0 else "")


def la_save(words, segs, lane_count, rate, unfiltered):
    """LaSessionFile.Save, in the shipped key order."""
    modern = unfiltered or len(segs) > 0
    payload = b"".join(struct.pack("<I", w) for w in words)
    payload += b"".join(struct.pack("<i", s) for s in segs)
    root = {
        "schema_version": 2 if modern else 1,
        "name": "",
        "created_utc": "2026-11-04T00:00:00.0000000Z",
        "app_tag": "",
        "sample_rate": rate,
        "lane_count": lane_count,
        "words_count": len(words),
        "config": {},
        "checksum_fn": "fnv1a64",
        "payload_checksum": fnv_window(payload, 0, len(payload)),
    }
    if modern:
        root["segment_count"] = len(segs)
        root["words_kind"] = "unfiltered" if unfiltered else "displayed"
    header = json_write(root).encode("utf-8")
    return LA_MAGIC + struct.pack("<i", len(header)) + header + payload


def la_load_header(blob, over_read):
    """LaSessionFile.Load's header prefix -- the part sections C and D
    never exercised. `over_read` is how many bytes beyond the prefix the
    first read asks for: 0 is the repair, 4 is what shipped in R705k."""
    length_offset = len(LA_MAGIC)
    header_offset = len(LA_MAGIC) + 4
    probe = io.BytesIO(blob)                        # a CURSOR, not an index
    if len(blob) < header_offset + 4:
        raise ValueError("file too small for header + payload")
    head = probe.read(header_offset + over_read)
    if head[:len(LA_MAGIC)] != LA_MAGIC:
        raise ValueError("bad magic")
    declared = struct.unpack_from("<i", head, length_offset)[0]
    if declared <= 0 or declared > 8 * 1024 * 1024:
        raise ValueError("implausible header length")
    buf = bytearray(header_offset + declared)
    buf[0:header_offset] = head[0:header_offset]    # only the prefix is kept
    buf[header_offset:] = probe.read(declared)      # ...from wherever we are
    # new UTF8Encoding(false) replaces undecodable bytes, it does not throw.
    return bytes(buf[header_offset:]).decode("utf-8", "replace")


def parses_as_object(text):
    try:
        return isinstance(json.loads(text), dict)
    except ValueError:
        return False


round_trips = 0
cases = []
for words, segs, unfiltered in (
        ([0x00008080, 0x0000FFFF, 0x00000040], [2], True),
        ([1], [], False),
        ([0xDEADBEEF] * 17, [3, 9], True),
        ([0] * 64, [1, 2, 3, 4, 5, 6, 7], True),
        (list(range(1000)), [], True)):
    blob = la_save(words, segs, 16, 1000000.0, unfiltered)
    text = la_load_header(blob, 0)
    cases.append(text)
    if parses_as_object(text):
        parsed = json.loads(text)
        if (parsed["words_count"] == len(words)
                and parsed["segment_count" if (unfiltered or segs) else "words_count"] is not None
                and parsed["checksum_fn"] == "fnv1a64"):
            round_trips += 1

check(round_trips == 5,
      "a session written by Save is read back by Load and its header "
      "parses as an object in all 5 shapes (v1, v2, seams, 1000 words)",
      "%d of 5 round-tripped" % round_trips)
check(all(t.startswith("{") for t in cases),
      "...and every header recovered still begins with its opening brace")

# --- POSITIVE CONTROL: put the defect back, byte for byte ----------------
blob = la_save([0x00008080, 0x0000FFFF, 0x00000040], [2], 16, 1000000.0, True)
broken = la_load_header(blob, 4)
check(not parses_as_object(broken),
      "the shipped-in-R705k over-read (headerOffset + 4) is CAUGHT: the "
      "recovered header does not parse")
check(broken.startswith('"schema_version"'),
      "...and it fails in exactly the observed way -- the brace, the "
      "newline and the two indent spaces are missing, so the text opens "
      "on the key itself", repr(broken[:24]))
colon_at = -1
try:
    json.loads(broken)
except ValueError as exc:
    colon_at = broken.find(":")
check(colon_at == 16,
      "...with the offending colon at byte 16, the number his self-test "
      "reported as BytePositionInLine", "colon at %d" % colon_at)
check(la_load_header(blob, 1) != la_load_header(blob, 0),
      "even a ONE-byte over-read changes the header, which is why the "
      "law above compares expressions and not magnitudes")

print("\n" + "=" * 70)
print("PASSED: %d   FAILED: %d" % (PASS, FAIL))
print("=" * 70)
sys.exit(1 if FAIL else 0)
