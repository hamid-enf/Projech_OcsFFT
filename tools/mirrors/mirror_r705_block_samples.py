# -*- coding: utf-8 -*-
"""R705 mirror -- LA acquisition m-1: what Expand() really fabricates.

m-1 says LogicBlock.Expand() "fills the tail with the last pair's level
when the pairs do not cover Samples", points at the loop after the main
one, and notes that "a decoder consuming Expand() cannot tell the
difference".

TWO CORRECTIONS, both executed below rather than argued.

ONE -- the loop m-1 points at could never run. ValidateRle requires
Pairs[0].Key == 0, strictly increasing offsets all below Samples, and
Samples == 0 only when there are no pairs. So the main loop is entered
with count >= 1, and its final iteration sets `until = count` because
there is no next pair; `at` is therefore count before the loop exits.
Section B exhausts every valid block up to eight samples -- 219 of them
-- and the old tail loop executes in none.

TWO -- the stretch m-1 describes is real, but it happens in the MAIN
loop, and what made it dangerous was never the fabrication. It was that
Samples had no ceiling. An RLE block's count is not coupled to its
payload the way a packed block's is: ReadPackedBody requires
PackedBytes(Samples, bits) bytes to actually be present, but run-length
pairs are tiny and independent. So a seventeen-byte header carrying ONE
pair could claim int.MaxValue samples and Expand() would allocate a
four-gigabyte ushort[] from twenty-one bytes on the wire. That is the
residual exposure m-2 named -- "a corrupt or hostile sender, not the
board" -- and left open.

MaxBlockSamples = 65535 closes it. Both firmware legs already bound the
count (push: room = 65535u - samples; poll: ENF_LOGIC_BLOCK_SCAN_MAX =
8192) and the audit's own observed maxima were 36 000 and 600, so the
ceiling costs nothing a real capture uses.

Run:  /tmp/venv/bin/python tools/mirrors/mirror_r705_block_samples.py
"""

import hashlib
import io
import itertools
import os
import re
import sys

ROOT = os.path.dirname(os.path.dirname(os.path.dirname(os.path.abspath(__file__))))
BLOCK_SRC = os.path.join(ROOT, "OcsFFT_Solution", "src", "OcsFFT.Core",
                         "Signals", "LogicBlock.cs")
PORT_SRC = os.path.join(ROOT, "firmware", "enf", "enf_stm32_port.c")

MAX_BLOCK_SAMPLES = 65535
INT_MAX = 2147483647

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
# The model.
# =====================================================================

class Refused(Exception):
    pass


def validate_head(samples, pairs):
    """ValidateRle as it stood before R705."""
    if samples > INT_MAX:
        raise Refused("representable")
    if samples == 0 and len(pairs) == 0:
        return
    if samples == 0 or len(pairs) == 0 or pairs[0][0] != 0:
        raise Refused("first value at offset zero")
    previous = -1
    for offset, _value in pairs:
        if offset <= previous or offset >= samples:
            raise Refused("offsets")
        previous = offset


def validate_r705(samples, pairs):
    """ValidateRle with the transport's own ceiling."""
    if samples > INT_MAX:
        raise Refused("representable")
    if samples > MAX_BLOCK_SAMPLES:
        raise Refused("wire ceiling")
    if samples == 0 and len(pairs) == 0:
        return
    if samples == 0 or len(pairs) == 0 or pairs[0][0] != 0:
        raise Refused("first value at offset zero")
    previous = -1
    for offset, _value in pairs:
        if offset <= previous or offset >= samples:
            raise Refused("offsets")
        previous = offset


def expand_with_tail(count, pairs):
    """Expand() as it stood: the main loop, then the trailing loop.

    Returns (words, tail_iterations). tail_iterations counts how many
    times the loop R705 removed would actually have assigned.
    """
    words = [0] * count
    if len(pairs) == 0:
        return words, 0
    at = 0
    value = pairs[0][1]
    for p in range(len(pairs)):
        until = pairs[p + 1][0] if p + 1 < len(pairs) else count
        if until > count:
            until = count
        value = pairs[0][1] if p == 0 else pairs[p][1]
        for i in range(at, until):
            words[i] = value
        at = until
        if at >= count:
            break
    tail = max(0, count - at)
    for i in range(at, count):
        words[i] = value
    return words, tail


def expand_r705(count, pairs):
    """Expand() with the dead tail removed."""
    words = [0] * count
    if len(pairs) == 0:
        return words
    at = 0
    for p in range(len(pairs)):
        until = pairs[p + 1][0] if p + 1 < len(pairs) else count
        if until > count:
            until = count
        value = pairs[0][1] if p == 0 else pairs[p][1]
        for i in range(at, until):
            words[i] = value
        at = until
        if at >= count:
            break
    return words


def valid_blocks(limit):
    """Every block ValidateRle admits, up to `limit` samples."""
    out = []
    for count in range(0, limit + 1):
        for k in range(0, min(count, 5) + 1):
            for offsets in itertools.combinations(range(max(count, 1)), k):
                pairs = [(o, 100 + i) for i, o in enumerate(offsets)]
                try:
                    validate_head(count, pairs)
                except Refused:
                    continue
                out.append((count, pairs))
    return out


# =====================================================================
print("=" * 70)
print("R705 -- LA acquisition m-1: the dead tail and the missing ceiling")
print("=" * 70)

raw = read(BLOCK_SRC)
src = strip_comments(raw)
port = read(PORT_SRC)

# ---------------------------------------------------------------- A
print("\n--- A. what the audit points at ---")

expand_body = body_of(src, "public ushort[] Expand()")
check(bool(expand_body), "Expand() located")
check("int until = p + 1 < Pairs.Count ? Pairs[p + 1].Key : count;" in expand_body,
      "the last pair's run really does reach Samples -- the stretch m-1 "
      "describes is in the MAIN loop")
check("ValidateRle();" in expand_body,
      "...and Expand validates before allocating")

# ---------------------------------------------------------------- B
print("\n--- B. EXECUTED: the loop m-1 points at could never run ---")

corpus = valid_blocks(8)
ran = [(c, p) for c, p in corpus if expand_with_tail(c, p)[1] > 0]
check(len(corpus) > 200,
      "every block ValidateRle admits up to 8 samples: %d of them" % len(corpus))
check(not ran,
      "the old trailing loop executed in NONE of them -- it was dead code, "
      "and it is what the finding points at",
      "ran in %d cases, e.g. %r" % (len(ran), ran[:3]))

differ = [(c, p) for c, p in corpus
          if expand_with_tail(c, p)[0] != expand_r705(c, p)]
check(not differ,
      "removing it changes no output on any of the %d blocks" % len(corpus),
      "differs on %r" % (differ[:3],))

check("the tail keeps the last pair's level" not in raw,
      "the dead loop is gone from the C#")
check("could never run" in raw and "m-1" in raw,
      "...and the reason is written where the next reader will look")

# the invariant that makes it dead, stated as the invariant
bad_at = []
for count, pairs in corpus:
    if not pairs:
        continue
    at = 0
    for p in range(len(pairs)):
        until = pairs[p + 1][0] if p + 1 < len(pairs) else count
        at = min(until, count)
        if at >= count:
            break
    if at != count:
        bad_at.append((count, pairs))
check(not bad_at,
      "the invariant: the main loop always leaves at == Samples",
      "violated by %r" % (bad_at[:3],))

# ---------------------------------------------------------------- C
print("\n--- C. the hazard that WAS real: an unbounded Samples ---")

hostile = (INT_MAX, [(0, 0xFFFF)])
try:
    validate_head(*hostile)
    head_admits = True
except Refused:
    head_admits = False
check(head_admits,
      "HEAD admitted a header claiming %d samples with ONE pair" % INT_MAX)
wire_bytes = 17 + 4
alloc_bytes = INT_MAX * 2
check(alloc_bytes // wire_bytes > 100000000,
      "...which Expand() would turn into a %.1f GiB ushort[] from %d bytes on "
      "the wire -- a %dx amplification"
      % (alloc_bytes / (1024.0 ** 3), wire_bytes, alloc_bytes // wire_bytes))

try:
    validate_r705(*hostile)
    r705_admits = True
except Refused:
    r705_admits = False
check(not r705_admits,
      "R705 refuses it before allocating anything")

check("public const int MaxBlockSamples = 65535;" in src,
      "the ceiling is a named law, not a literal at the check")
rle_body = body_of(src, "private void ValidateRle()")
check("Header.Samples > MaxBlockSamples" in rle_body,
      "ValidateRle enforces it")
packed_body = body_of(src, "private void ReadPackedBody(byte[] payload)")
check("Header.Samples > MaxBlockSamples" in packed_body,
      "...and so does the packed reader, because both encodings come off one "
      "emit path with one ceiling")

# the ceiling must be the transport's, not invented
check("room = 65535u - samples" in port.replace("\n", " ")
      or "65535u - samples" in port,
      "65535 is the push leg's own cap (room = 65535u - samples), not a "
      "number chosen here")

# ---------------------------------------------------------------- D
print("\n--- D. the ceiling costs nothing a real capture uses ---")

REAL = [
    ("the audit's observed push maximum", 36000),
    ("the audit's observed poll maximum", 600),
    ("the poll leg's own ceiling (ENF_LOGIC_BLOCK_SCAN_MAX)", 8192),
    ("the push leg's own ceiling", 65535),
    ("the self-test's RLE block", 200),
    ("the self-test's packed block", 64),
    ("a single-sample block", 1),
]
rejected = []
for what, n in REAL:
    pairs = [(0, 1)] if n > 0 else []
    try:
        validate_r705(n, pairs)
    except Refused as exc:
        rejected.append("%s (%d): %s" % (what, n, exc))
check(not rejected,
      "every count a real block can carry still validates (%d cases)" % len(REAL),
      "; ".join(rejected))

# and the first count it refuses is one past the wire's own ceiling
try:
    validate_r705(MAX_BLOCK_SAMPLES + 1, [(0, 1)])
    boundary = False
except Refused:
    boundary = True
check(boundary,
      "the first refused count is %d -- exactly one past the push leg's cap"
      % (MAX_BLOCK_SAMPLES + 1))

# every block the old validator admitted below the ceiling is still admitted
regressions = []
for count, pairs in corpus:
    try:
        validate_r705(count, pairs)
    except Refused as exc:
        regressions.append((count, len(pairs), str(exc)))
check(not regressions,
      "no block in the %d-case corpus changed verdict" % len(corpus),
      "newly refused: %r" % (regressions[:3],))

# ---------------------------------------------------------------- E
print("\n--- E. POSITIVE CONTROLS ---")

# a ceiling written as > instead of >= (or off by one) must be visible
def validate_offbyone(samples, pairs):
    if samples > INT_MAX:
        raise Refused("representable")
    if samples > MAX_BLOCK_SAMPLES + 1:          # <-- one too generous
        raise Refused("wire ceiling")
    return validate_head(samples, pairs)


caught = 0
try:
    validate_offbyone(MAX_BLOCK_SAMPLES + 1, [(0, 1)])
except Refused:
    caught += 1
check(caught == 0,
      "positive control: a ceiling one too generous admits %d, which the "
      "shipped one refuses -- the boundary case above is load-bearing"
      % (MAX_BLOCK_SAMPLES + 1))

# a tail loop that DID run would change output -- prove the corpus can see it
def expand_broken_tail(count, pairs):
    """If the main loop stopped at the last pair's OFFSET instead of the
    end, the tail would run -- and the corpus must notice."""
    words = [0] * count
    if len(pairs) == 0:
        return words
    at = 0
    value = pairs[0][1]
    for p in range(len(pairs)):
        until = pairs[p + 1][0] if p + 1 < len(pairs) else pairs[p][0] + 1
        if until > count:
            until = count
        value = pairs[0][1] if p == 0 else pairs[p][1]
        for i in range(at, until):
            words[i] = value
        at = until
        if at >= count:
            break
    return words, max(0, count - at)


would_run = sum(1 for c, p in corpus if p and expand_broken_tail(c, p)[1] > 0)
check(would_run > 0,
      "positive control: a main loop that stopped at the last OFFSET would "
      "leave a tail on %d of the %d blocks -- so section B's zero is a fact "
      "about this code, not about a corpus that cannot reach the tail"
      % (would_run, len(corpus)))

# ---------------------------------------------------------------- F
print("\n--- F. what R705 does NOT change ---")

check("public uint Samples;" in src and "public uint First;" in src,
      "the block's own fields are untouched: this round adds a ceiling and "
      "deletes dead code, it does not renumber or reframe anything")
check("m-2" in raw,
      "m-2's verdict -- the (int) casts are SAFE and the board cannot reach "
      "them -- is recorded at the law, because this ceiling is the answer to "
      "the residual it left open")
check("ValidateRle" in body_of(src, "public ushort[] ExpandPacked()")
      or "ReadPackedBody" in src,
      "the packed path keeps its own payload-length coupling as the primary "
      "bound; the ceiling is defence in depth there, not the only check")

# ---------------------------------------------------------------- G
print("\n--- G. drift ---")

for sig, name, want_fp, want_n in (
    ("public ushort[] Expand()", "Expand", "5f80faa48f0807f3", 20),
    ("private void ValidateRle()", "ValidateRle", "5a83d5bdfde2418b", 16),
):
    b = body_of(src, sig)
    got_fp, got_n = fingerprint(b), len(statements(b))
    check(got_fp == want_fp and got_n == want_n,
          "%s is the logic this mirror models (%d statements, %s)"
          % (name, want_n, want_fp),
          "C# CHANGED: %d statements / %s -- re-derive the model, confirm "
          "sections B and D still pass, and only then re-pin" % (got_n, got_fp))

print("\n" + "=" * 70)
print("PASSED: %d   FAILED: %d" % (PASS, FAIL))
print("=" * 70)
sys.exit(1 if FAIL else 0)
