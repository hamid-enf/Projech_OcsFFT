#!/usr/bin/env python3
# R282at-B13 — THE FIFO-ONCE ROUND (the three agents' verdicts, on the
# heap-corruption hunt's dossier). Agent 3's mitigation (adopted): the
# scope's live render series start at the FIXED 2.10 Mpts ceiling ONCE
# per run and never retarget mid-run — the R104c swap class is dead (a
# stateful native-backed resampler whose cached geometry outlives the
# arrays it describes) and so is the retarget's LOH storm (33.5 MB per
# line per growing rung, 128x over-allocated for the 16,384 points the
# budget law actually appends). Agent 1's F-12 (fix-today): the stream
# series declared ContainsNaN=false while RenderStreamWindow writes
# REAL NaN pairs for every empty bucket — the declaration lied to the
# engine's native kernel selection (separate NaN and non-NaN paths).
# Agent 3's secondary: redundant IsVisible writes suppressed (the B11
# re-sync and the run-start sync both land there). The dead methods
# (RollingRenderFifoTarget + RenderFifoCapacity) retire with the law
# that fed them — the repo's own dead-code discipline.
import io

def load(p): return io.open(p, encoding="utf-8-sig").read()
def save(p, s): io.open(p, "w", encoding="utf-8-sig", newline="").write(s)

# ======================================================================
# SimpleLineChart.xaml.cs
# ======================================================================
p = "OcsFFT_Solution/src/OcsFFT.Charting/Views/SimpleLineChart.xaml.cs"
s = load(p)
def rep(old, new, count=1):
    global s
    assert s.count(old) == count, "SLC: expected %d, got %d: %r" % (count, s.count(old), old[:70])
    s = s.replace(old, new)

# (1) the fixed flag
rep("""        private int _renderFifoSeed = 100000;   // R251f: the render series' capacity seed (the law cap after BeginStream)""",
"""        private int _renderFifoSeed = 100000;   // R251f: the render series' capacity seed (the law cap after BeginStream)
        // R282at-B13 (agent 3's FIFO-ONCE law): while true, RetargetRenderFifo
        // is a no-op — the scope's live runs start every render series at the
        // 2.10 Mpts ceiling ONCE and never swap a series mid-run. The other
        // hosts keep the adaptive law.
        private bool _renderFifoFixed;""")

# (2) BeginStream clears it (the adaptive default for every other host)
rep("""        public void BeginStream(int fifoCapacity, int renderFifoCapacity)
        {
            if (fifoCapacity < 100) fifoCapacity = 100;""",
"""        public void BeginStream(int fifoCapacity, int renderFifoCapacity)
        {
            _renderFifoFixed = false;   // R282at-B13: the adaptive law is the default (only BeginFixedFifoStream fixes the ceiling)
            if (fifoCapacity < 100) fifoCapacity = 100;""")

# (3) BeginFixedFifoStream — inserted before RetargetRenderFifo's doc block
i = s.find("        public void RetargetRenderFifo(int newCapacity)")
assert i > 0
j = s.rfind("        /// <summary>", 0, i)
assert j > 0
NEW_METHOD = """        /// <summary>R282at-B13 (the mitigation round, agent 3's verdict):
        /// FIFO-ONCE — the scope's live render series start at the fixed
        /// 2.10 Mpts ceiling and NEVER retarget mid-run. The R104c swap
        /// class (a fresh XyDataSeries per growing rung while the stateful
        /// native-backed resampler's cached geometry — FifoSize,
        /// LastFifoStartIndex, RenderableSeriesHash — outlives the arrays
        /// it describes) is dead, and so is the retarget's LOH storm: a
        /// 33.5 MB fresh allocation per line per growing rung, 128x
        /// over-allocated for the 16,384 points the budget law actually
        /// appends. The cost is constant and paid once per run: ~32 MB per
        /// line (67 MB at 2ch) against an observed 1.5 GB peak on the x64
        /// process. The other hosts keep the adaptive BeginStream law.</summary>
        public void BeginFixedFifoStream(int fifoCapacity)
        {
            _renderFifoFixed = true;
            BeginStream(fifoCapacity, RenderFifoMaxCapacity);
        }

"""
s = s[:j] + NEW_METHOD + s[j:]

# (4) the retarget guard — a fixed run ignores asks entirely
rep("""        public void RetargetRenderFifo(int newCapacity)
        {
            if (newCapacity < 8192) newCapacity = 8192;""",
"""        public void RetargetRenderFifo(int newCapacity)
        {
            if (_renderFifoFixed) return;   // R282at-B13 (agent 3): a fixed run ignores retarget asks entirely — the swap class is dead
            if (newCapacity < 8192) newCapacity = 8192;""")

# (5) SetLineVisible — redundant writes are lifecycle churn
rep("""        public void SetLineVisible(int line, bool visible)
        {
            CheckLine(line);
            _lines[line].IsVisible = visible;
        }""",
"""        public void SetLineVisible(int line, bool visible)
        {
            CheckLine(line);
            if (_lines[line].IsVisible == visible) return;   // R282at-B13 (agent 3): redundant IsVisible writes are lifecycle churn — the B11 re-sync and the run-start sync both land here
            _lines[line].IsVisible = visible;
        }""")

# (6) F-12 (agent 1's fix-today): the declaration must not lie
rep("""                ContainsNaN = false         // the stream appends real volts only""",
"""                ContainsNaN = true          // R282at-B13 (agent 1's F-12, fix-today): the empty buckets write REAL NaN pairs (the honest hole) — the declaration must not lie to the engine's kernel selection (the native side ships separate NaN and non-NaN paths)""")

save(p, s)
print("SimpleLineChart OK: the fixed flag, BeginFixedFifoStream, the guard, IsVisible, F-12")

# ======================================================================
# OscilloscopeWindow.xaml.cs
# ======================================================================
p = "OcsFFT_Solution/src/OcsFFT.App/Views/OscilloscopeWindow.xaml.cs"
s = load(p)

# (7) both run-start sites ride the fixed law (the indents differ per site)
rep("""ScopeChart.BeginStream(RollingMirrorTarget(), RollingRenderFifoTarget());   // R66 scrollback (mirror) + R251f/R282aj: both capacities ride the window's own law""",
"""ScopeChart.BeginFixedFifoStream(RollingMirrorTarget());   // R66 scrollback (mirror) + R282at-B13 (agent 3): FIFO-ONCE — the render series ride the fixed 2.10 Mpts ceiling, the retarget class is dead""",
    count=2)

# (8) the retarget call dies (the mirror's grow-in-place law stays)
rep("""            ScopeChart.RetargetRenderFifo(RollingRenderFifoTarget());
        }""",
"""            // R282at-B13 (agent 3's FIFO-ONCE): the render FIFO retarget is
            // GONE from the live path — every run starts at the fixed 2.10
            // Mpts ceiling (BeginFixedFifoStream) and never swaps a series
            // mid-run. The mirror's grow-in-place law stays (the retention
            // itself is untouched).
        }""")

# (9) the knob line prints the fixed ceiling
rep("""                            + " · render fifo=" + FormatRate(RollingRenderFifoTarget()) + "pts\"""",
"""                            + " · render fifo=" + FormatRate(SimpleLineChart.RenderFifoMaxCapacity) + "pts fixed"   // R282at-B13: the fixed ceiling (FIFO-ONCE)""")

# (10) the run-start line prints the fixed ceiling
rep("""                + " · fifo " + FormatRate(RollingRenderFifoTarget()) + "pts\"""",
"""                + " · fifo " + FormatRate(SimpleLineChart.RenderFifoMaxCapacity) + "pts fixed"   // R282at-B13: the fixed ceiling (FIFO-ONCE)""")

# (11) the dead methods retire with the law that fed them
def remove_method(src, signature):
    i = src.find(signature)
    assert i > 0, signature
    j = src.rfind("        /// <summary>", 0, i)
    assert j > 0 and src[j:i].count("private") == 0
    k = src.find("\n        {", i)
    depth = 0
    pos = k + 1
    while True:
        c = src[pos]
        if c == "{":
            depth += 1
        elif c == "}":
            depth -= 1
            if depth == 0:
                break
        pos += 1
    end = pos + 1
    while end < len(src) and src[end] in "\r\n":
        end += 1
    return src[:j] + src[end:]

before = len(s)
s = remove_method(s, "        private int RollingRenderFifoTarget()")
s = remove_method(s, "        private int RenderFifoCapacity()")
stale = [l for l in s.splitlines()
         if "RollingRenderFifoTarget" in l or "RenderFifoCapacity()" in l]
for l in stale:
    code = l.strip()
    assert code.startswith("//"), "a live code reference remains: " + l[:80]   # history comments may name the retired law
save(p, s)
print("OscilloscopeWindow OK: both sites fixed, the retarget call dead, the prints honest, %d chars of dead law removed" % (before - len(s)))
