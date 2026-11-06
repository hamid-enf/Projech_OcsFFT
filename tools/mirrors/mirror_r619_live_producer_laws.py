#!/usr/bin/env python3
# -*- coding: utf-8 -*-
"""R619 — the two live-path laws from the audit's ranked defect table.

Both defects are invisible to every lint we own, because both are about
what a DISCARDED value or a MISSING guard permits at runtime. So they get
a text mirror that asserts the shape of the fix in the one file that
carries it, and fails loudly if a later round reverts it.

  defect #2  (critical) — StopLive must honour Thread.Join's result, and
              StartLive must refuse while the old worker is alive.
  defect #10 (medium)   — the five rate handlers must release the live
              record through the _liveRunning-guarded helper, never by
              nulling the field themselves.
"""
import io, os, re, sys

ROOT = os.path.dirname(os.path.dirname(os.path.dirname(os.path.abspath(__file__))))
LA = os.path.join(ROOT, "OcsFFT_Solution", "src", "OcsFFT.App",
                  "Views", "LogicAnalyzerWindow.xaml.cs")

def strip_comments(src):
    """Blank out // and /* */ and string literals, preserving line count."""
    out, i, n = [], 0, len(src)
    while i < n:
        c = src[i]
        if c == '/' and i + 1 < n and src[i+1] == '/':
            j = src.find('\n', i)
            j = n if j < 0 else j
            out.append(' ' * (j - i)); i = j
        elif c == '/' and i + 1 < n and src[i+1] == '*':
            j = src.find('*/', i + 2)
            j = n if j < 0 else j + 2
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
    if not os.path.isfile(LA):
        print("mirror_r619: LogicAnalyzerWindow.xaml.cs is missing"); return 1
    raw = io.open(LA, encoding="utf-8-sig", newline="").read()
    code = strip_comments(raw)
    lines = code.split("\n")
    laws, bad = [], []

    def law(name, ok, detail=""):
        laws.append(name)
        if not ok: bad.append("%s%s" % (name, (" -- " + detail) if detail else ""))

    # ---- defect #2, the stop end -----------------------------------------
    joins = [(i + 1, l) for i, l in enumerate(lines) if "_liveWorker.Join(" in l]
    law("r619: StopLive still joins the worker", len(joins) >= 1)
    law("r619: no Join result is discarded",
        all(re.search(r'=\s*_liveWorker\.Join\(', l) for _, l in joins),
        "a bare _liveWorker.Join(...) throws its answer away: " +
        ", ".join("line %d" % n for n, l in joins
                  if not re.search(r'=\s*_liveWorker\.Join\(', l)))

    law("r619: StopLive records whether the worker exited",
        "bool workerExited" in code)

    # the Flush/Drain pair must sit UNDER that answer, not beside it
    m = re.search(r'if \(workerExited\)\s*\{[^}]*?_liveIngest\.Flush\(\)[^}]*?'
                  r'DrainLiveIngest\(true\)[^}]*?\}', code, re.S)
    law("r619: Flush + blocking drain happen only when the worker really exited",
        m is not None,
        "a Flush racing a live producer is exactly defect #2")

    # the reference must survive a failed join, or StartLive cannot see it
    m2 = re.search(r'if \(workerExited\)\s*_liveWorker = null;', code)
    law("r619: the worker reference is kept when the join fails",
        m2 is not None,
        "dropping it unconditionally is what let a second producer start")

    # ---- defect #2, the start end ----------------------------------------
    m3 = re.search(r'if \(_liveWorker != null && _liveWorker\.IsAlive\)\s*\{'
                   r'[^}]*?return;\s*\}', code, re.S)
    law("r619: StartLive refuses while the previous worker is alive",
        m3 is not None,
        "this is UdpDatagramSource.Start's law, which Transport already carries")
    if m3 is not None:
        law("r619: the refusal happens before a new ingest buffer is built",
            code.index("_liveWorker.IsAlive") < code.index("_liveIngest = new LiveIngestBuffer()"))

    # ---- defect #10 -------------------------------------------------------
    helper = re.search(r'private void ReleaseLiveRecordOnRateChange\(\)\s*\{(.*?)\n        \}',
                       code, re.S)
    law("r619: the guarded release helper exists", helper is not None)
    if helper is not None:
        body = helper.group(1)
        law("r619: the helper is gated on _liveRunning", "_liveRunning" in body)
        law("r619: the helper returns before nulling when a run owns the record",
            body.index("return;") < body.index("_liveRecord = null"))

    # every rate handler must go through it: no bare null outside the helper
    bare = [i + 1 for i, l in enumerate(lines)
            if re.search(r'^\s*if \(_liveRecord != null\) _liveRecord = null;\s*$', l)]
    inside = []
    if helper is not None:
        h0 = code[:helper.start()].count("\n") + 1
        h1 = code[:helper.end()].count("\n") + 1
        inside = [n for n in bare if h0 <= n <= h1]
    law("r619: no rate handler nulls the live record directly",
        len(bare) == len(inside),
        "unguarded at " + ", ".join("line %d" % n for n in bare if n not in inside))

    calls = code.count("ReleaseLiveRecordOnRateChange();")
    law("r619: all five rate handlers call the guarded helper", calls == 5,
        "found %d call sites, expected 5" % calls)
    law("r619: each call site reports the deferral to the user",
        code.count("HintText.Text += _liveRateChangeNote;") == 5)

    for b in bad: print("  [FAIL] " + b)
    print("mirror_r619_live_producer_laws: %d/%d" % (len(laws) - len(bad), len(laws)))
    return 1 if bad else 0

if __name__ == "__main__":
    sys.exit(main())
