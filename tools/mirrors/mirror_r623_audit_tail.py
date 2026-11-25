#!/usr/bin/env python3
# -*- coding: utf-8 -*-
"""R623 — the last four entries of the audit's ranked table (#7 #8 #9 #13).

All four are the same species: a sample, or a name, that goes missing
without anyone being told. None of them crashes. That is exactly why
they survived twenty rounds.
"""
import io, os, re, sys

ROOT = os.path.dirname(os.path.dirname(os.path.dirname(os.path.abspath(__file__))))
SRC  = os.path.join(ROOT, "OcsFFT_Solution", "src")
BUF  = os.path.join(SRC, "OcsFFT.Core", "Capture", "LiveIngestBuffer.cs")
REC  = os.path.join(SRC, "OcsFFT.Core", "Capture", "LiveRecord.cs")
LA   = os.path.join(SRC, "OcsFFT.App", "Views", "LogicAnalyzerWindow.xaml.cs")
CASES= os.path.join(SRC, "OcsFFT.Core", "SelfTest", "SelfTestCases.cs")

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

def main():
    for p in (BUF, REC, LA, CASES):
        if not os.path.isfile(p):
            print("mirror_r623: missing " + os.path.basename(p)); return 1
    buf_raw = io.open(BUF, encoding="utf-8-sig", newline="").read()
    la_raw  = io.open(LA,  encoding="utf-8-sig", newline="").read()
    buf, rec, la = strip(buf_raw), strip(io.open(REC, encoding="utf-8-sig", newline="").read()), strip(la_raw)
    cases = io.open(CASES, encoding="utf-8-sig", newline="").read()
    laws, bad = [], []
    def law(name, ok, detail=""):
        laws.append(name)
        if not ok: bad.append(name + ((" -- " + detail) if detail else ""))

    # ---- #7: a received sample is never discarded by the stop flag --------
    law("r623 #7: no write is gated on the stop flag",
        not re.search(r'if \(!_liveStop && _liveIngest != null\)', la),
        "the samples are already in hand; stopping is a reason to stop "
        "ASKING, not to discard an answer already received")
    law("r623 #7: all three legs still guard the buffer itself",
        len(re.findall(r'if \(_liveIngest != null\)\s*\{\s*long refusedNow', la)) == 3,
        "found %d of 3" % len(re.findall(r'if \(_liveIngest != null\)\s*\{\s*long refusedNow', la)))
    law("r623 #7: the loop still ends on the stop flag",
        len(re.findall(r'while \(!_liveStop\)', la)) >= 3,
        "removing the write gate must not remove the exit condition")
    law("r623 #7: a refusal is still counted when it happens",
        la.count("Interlocked.Add(ref _liveIngestRefused, refusedNow)") == 3)

    # ---- #8: Flush's false is accounted for at stop -----------------------
    law("r623 #8: the buffer can be asked what is at stake",
        "public long PendingFillSamples" in buf)
    law("r623 #8: and the stop path asks before it flushes",
        re.search(r'long stranded = _liveIngest\.PendingFillSamples;', la) is not None,
        "asking afterwards reads a buffer that may already have been reset")
    law("r623 #8: a refused final Flush is added to the loss total",
        re.search(r'if \(!_liveIngest\.Flush\(\) && stranded > 0\)', la) is not None
        and re.search(r'Interlocked\.Add\(ref _liveIngestRefused, stranded\)', la) is not None,
        "the `false` used to be dropped on the floor")
    law("r623 #8: that total is the one the integrity line already uses",
        "_liveIngestRefused" in la and "missing" in la_raw,
        "a second private counter would be a second truth")

    # ---- #9: Reset reports what it throws away ---------------------------
    law("r623 #9: Reset returns its losses",
        re.search(r'public long Reset\(\)', buf) is not None,
        "void gave the caller no way to learn it had discarded a backlog")
    law("r623 #9: undrained ready blocks are counted",
        re.search(r'discarded \+= b\.Count;', buf) is not None)
    law("r623 #9: and the fill block with them",
        re.search(r'if \(_fill != null\) discarded \+= _fill\.Count;', buf) is not None,
        "the fill block is discarded too and was the easier half to forget")
    law("r623 #9: the value actually reaches the caller",
        re.search(r'return discarded;', buf) is not None)

    # ---- #13: one name, one meaning --------------------------------------
    law("r623 #13: the ingest buffer no longer says DroppedSamples",
        "DroppedSamples" not in buf,
        "it meant REFUSED AND GONE while LiveRecord's identical name means "
        "the window moved and nothing was lost")
    law("r623 #13: it says RefusedSamples instead",
        "public long RefusedSamples" in buf)
    law("r623 #13: LiveRecord keeps the name it had",
        "public long DroppedSamples" in rec,
        "renaming the one with real callers would be churn, not clarity")
    law("r623 #13: nothing reads the old ingest name",
        not re.search(r'_liveIngest\.DroppedSamples', la))

    # ---- the self-test carries all four ----------------------------------
    for tag, text in (("#7", "R623: a slice already received is written even after the stop flag"),
                      ("#8", "R623: a final Flush that cannot publish reports the stranded samples"),
                      ("#9", "R623: Reset reports the backlog it discards"),
                      ("#13", "R623: refused and evicted are different numbers with different names")):
        law("r623 " + tag + ": proven by a self-test case", text in cases,
            "a fix with no witness is a claim")

    for b in bad: print("  [FAIL] " + b)
    print("mirror_r623_audit_tail: %d/%d" % (len(laws) - len(bad), len(laws)))
    return 1 if bad else 0

if __name__ == "__main__":
    sys.exit(main())
