#!/usr/bin/env python3
# -*- coding: utf-8 -*-
"""R620 — audit defects #6 (the unused block sequence) and #11 (the 32 MB
LOH allocation inside the live lock).

Both are shape laws that no other lint can see: one is a check that must
EXIST, the other is an allocation that must NOT be in a particular block.
"""
import io, os, re, sys

ROOT = os.path.dirname(os.path.dirname(os.path.dirname(os.path.abspath(__file__))))
SRC  = os.path.join(ROOT, "OcsFFT_Solution", "src")
LA   = os.path.join(SRC, "OcsFFT.App", "Views", "LogicAnalyzerWindow.xaml.cs")
TR   = os.path.join(SRC, "OcsFFT.Transport", "EnfDevice.Logic.cs")
REC  = os.path.join(SRC, "OcsFFT.Core", "Capture", "LiveRecord.cs")

def strip(src):
    out, i, n = [], 0, len(src)
    while i < n:
        c = src[i]
        if c == '/' and i + 1 < n and src[i+1] == '/':
            j = src.find('\n', i); j = n if j < 0 else j
            out.append(' ' * (j - i)); i = j
        elif c == '/' and i + 1 < n and src[i+1] == '*':
            j = src.find('*/', i + 2); j = n if j < 0 else j + 2
            out.append(re.sub(r'[^\n]', ' ', src[i:j])); i = j
        elif c == '"':
            j = i + 1
            while j < n and src[j] != '"':
                if src[j] == '\\': j += 1
                j += 1
            j = min(j + 1, n)
            out.append(re.sub(r'[^\n]', ' ', src[i:j])); i = j
        else:
            out.append(c); i += 1
    return ''.join(out)

def block_after(code, start):
    """The brace-balanced { ... } that begins at/after `start`."""
    i = code.index('{', start); depth = 0
    for j in range(i, len(code)):
        if code[j] == '{': depth += 1
        elif code[j] == '}':
            depth -= 1
            if depth == 0: return code[i:j+1]
    return code[i:]

def main():
    for p in (LA, TR, REC):
        if not os.path.isfile(p):
            print("mirror_r620: missing " + os.path.basename(p)); return 1
    la = strip(io.open(LA, encoding="utf-8-sig", newline="").read())
    tr = strip(io.open(TR, encoding="utf-8-sig", newline="").read())
    rec = strip(io.open(REC, encoding="utf-8-sig", newline="").read())
    laws, bad = [], []
    def law(name, ok, detail=""):
        laws.append(name)
        if not ok: bad.append(name + ((" -- " + detail) if detail else ""))

    # ---------------- defect #6 : the poll leg's continuity check ----------
    # The three-out overload is now a compatibility wrapper; the four-out
    # overload carries the real poll and its observed packed/RLE flag.
    i = tr.find("public ushort[] ReadLogicStreamSlice(int maxPairs, out uint droppedSamples,\n"
                "            out uint actualRateHz, out bool packed)")
    law("r620: ReadLogicStreamSlice implementation still exists", i >= 0)
    if i >= 0:
        body = block_after(tr, i)
        law("r620: the poll leg reads Header.Seq", "Header.Seq" in body,
            "defect #6 is that this signal was parsed and never used")
        law("r620: it compares with unchecked 16-bit serial arithmetic",
            re.search(r'unchecked\(\(ushort\)\(blk\.Header\.Seq\s*-\s*_logicPollLastBlockSeq\)\)', body)
            is not None,
            "plain subtraction makes the 65535->0 wrap a false 65535-block hole")
        law("r620: only a delta above 1 is a hole",
            re.search(r'if \(seqDelta > 1\)', body) is not None)
        law("r620: the gap is counted, not merely noticed",
            "Interlocked.Add(ref _logicPollBlockGaps" in body
            and "Interlocked.Increment(ref _logicPollBlockGapEvents)" in body)
        law("r620: the watermark advances on every block",
            re.search(r'_logicPollLastBlockSeq = blk\.Header\.Seq;', body) is not None,
            "not advancing it is exactly how R613's deafness bug worked")

    law("r620: the poll watermark and counters reset per stream",
        all(s in tr for s in ("_logicPollLastBlockSeq = -1;",
                              "Interlocked.Exchange(ref _logicPollBlockGaps, 0)",
                              "Interlocked.Exchange(ref _logicPollBlockGapEvents, 0)")))
    law("r620: the counts are public and read atomically",
        "public long LogicPollBlockGaps" in tr
        and "Interlocked.Read(ref _logicPollBlockGaps)" in tr
        and "public long LogicPollBlockGapEvents" in tr)
    law("r620: the window reports poll-leg block loss to the user",
        "LogicPollBlockGaps" in la and "never arrived on the poll leg" in
        io.open(LA, encoding="utf-8-sig", newline="").read())

    # ---------------- defect #11 : nothing big allocated under _liveGate ---
    k = la.find("private string RunDecodersCore()")
    law("r620: RunDecodersCore still exists", k >= 0)
    if k >= 0:
        core = block_after(la, k)
        locks = [m.start() for m in re.finditer(r'lock \(_liveGate\)', core)]
        law("r620: RunDecodersCore still takes _liveGate", len(locks) >= 1)
        for pos in locks:
            inner = block_after(core, pos)
            law("r620: no sample array is allocated while holding _liveGate",
                "new uint[" not in inner,
                "an LOH allocation under this lock is what stalls the live drain")
            # ".LatestContiguous..." with a DOT in front is the allocating
            # overload; Plan/Copy merely contain the same substring.
            law("r620: the allocating slice overload is not called under the lock",
                re.search(r'\.LatestContiguousWithGapContext\(', inner) is None,
                "that overload's first act is new uint[want] -- up to 32 MB of LOH")
            law("r620: the lock covers the copy into the caller's buffer",
                "CopyLatestContiguousWithGapContext(" in inner)
        law("r620: the decode buffer is reused across passes",
            "_liveDecodeScratch" in core and "private uint[] _liveDecodeScratch;" in la)
        law("r620: the scratch is grown outside the lock",
            re.search(r'\}\s*//[^\n]*\n(\s*//[^\n]*\n)*\s*_liveDecodeScratch = new uint\[need\];',
                      io.open(LA, encoding="utf-8-sig", newline="").read()) is not None
            or "_liveDecodeScratch = new uint[need];" in core)
        law("r620: the consumer honours the count, never the buffer's capacity",
            "wordCount != words.Length" in core and "windowWords" in core,
            "passing the whole scratch would decode stale words from an earlier pass")
        law("r620: the time offset uses the count too",
            "heldCount - wordCount" in core)

    # ---------------- LiveRecord's half ------------------------------------
    law("r620: LiveRecord can size the slice without allocating",
        "public int PlanLatestContiguousWithGapContext(int maxSamples)" in rec)
    law("r620: LiveRecord can fill a caller-owned buffer",
        "public int CopyLatestContiguousWithGapContext(uint[] destination" in rec)
    j = rec.find("public int CopyLatestContiguousWithGapContext")
    if j >= 0:
        cb = block_after(rec, j)
        law("r620: a short destination is refused, never silently truncated",
            "throw new ArgumentException" in cb,
            "a quietly short decode window is the bug class this file keeps fixing")
        law("r620: the copy allocates no sample array of its own",
            "new uint[" not in cb)

    for b in bad: print("  [FAIL] " + b)
    print("mirror_r620_seq_and_loh: %d/%d" % (len(laws) - len(bad), len(laws)))
    return 1 if bad else 0

if __name__ == "__main__":
    sys.exit(main())
