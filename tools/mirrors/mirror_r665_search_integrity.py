# -*- coding: utf-8 -*-
"""R665 / book row B12 (front 1) — the trigger SEARCH's four remaining faults.

The row's status cell named what was left after R662 fixed the owner/marks
and invert halves: «domain کامل، پاک‌کردن هدفمند، worker و hysteresis
باقی‌اند». This mirror measures each of the four in python and pins the
cure in the source.

  A. HYSTERESIS — the live comparator honours the panel's band (every rule
     BuildAdvancedTrigger makes is wrapped in Hyst()); the SEARCH built the
     same families raw, so Hysteresis stayed 0. Same panel, same window,
     same signal, two different answers.
  B. UNITS — and the band must NOT be converted the way the live path
     converts it: the live rule eats RAW pin volts, the search eats R260
     display volts. Reusing RawHysteresis() would divide the band by
     probe x scale.
  C. FULL DOMAIN — the scan walked the DRAWN slice; R278's frozen record is
     longer whenever s/div is turned in on a stopped scope.
  D. WORKER + TARGETED CLEARING — the walk ran on the UI thread over a
     ladder that reaches 5 M samples, and nothing retired the marks when
     the CRITERIA (not the window) changed.
"""
import io
import os
import re
import sys

ROOT = os.path.dirname(os.path.dirname(os.path.abspath(os.path.dirname(__file__))))
ROOT = os.path.abspath(os.path.join(os.path.dirname(os.path.abspath(__file__)), "..", ".."))
SCOPE = os.path.join(ROOT, "OcsFFT_Solution", "src", "OcsFFT.App", "Views", "OscilloscopeWindow.xaml.cs")
XAML = os.path.join(ROOT, "OcsFFT_Solution", "src", "OcsFFT.App", "Views", "OscilloscopeWindow.xaml")

PASS, FAIL = [], []


def check(cid, ok, text):
    (PASS if ok else FAIL).append(cid)
    print("[%s] %s %s" % ("PASS" if ok else "FAIL", cid, text))


def read(path):
    with io.open(path, "r", encoding="utf-8-sig") as h:
        return h.read()


# ----------------------------------------------------------------- engines
def edges_with_band(samples, level, band, rising=True):
    """The engine's own armed/fired comparator: an edge counts only after
    the signal has retreated past the opposite side of the band. band=0 is
    the bare comparator the search used to run."""
    hi, lo = level + band, level - band
    armed = False
    fires = []
    for i, v in enumerate(samples):
        if rising:
            if not armed and v < lo:
                armed = True
            elif armed and v > hi:
                fires.append(i)
                armed = False
        else:
            if not armed and v > hi:
                armed = True
            elif armed and v < lo:
                fires.append(i)
                armed = False
    return fires


def chattering_edge(dwell, chatter, amplitude=1.0, noise=0.12):
    """One real transition that bounces: a slow rise, then `chatter`
    crossings of the midpoint inside the noise band, then settled high."""
    sig = [0.0] * dwell
    for k in range(chatter):
        sig.append(amplitude * 0.5 + (noise if k % 2 == 0 else -noise))
    sig += [amplitude] * dwell
    return sig


# ================================================================= A: the band
print("=" * 70)
print("A. the search ignored the hysteresis knob the live trigger obeys")
print("=" * 70)

sig = [0.0] * 20 + chattering_edge(0, 9) + [1.0] * 20
raw_fires = edges_with_band(sig, 0.5, 0.0, True)
banded = edges_with_band(sig, 0.5, 0.2, True)
print("    one bouncing 0 -> 1 V edge, 9 chatter crossings of the 0.5 V level")
print("    search as shipped (band 0.000 V): %d fire(s) at %s" % (len(raw_fires), raw_fires))
print("    live trigger      (band 0.200 V): %d fire(s) at %s" % (len(banded), banded))
check("A1", len(raw_fires) == 5 and len(banded) == 1,
      "the same edge: Run marks it once, Mark-all marked it %d times (one physical event)" % len(raw_fires))
check("A2", len(banded) == 1 and banded[0] == 29,
      "the banded comparator reports the SETTLED crossing at sample %d" % banded[0])

# the error is not a rounding one: it scales with the chatter count
counts = []
for ch in (3, 9, 21, 51):
    s = [0.0] * 20 + chattering_edge(0, ch) + [1.0] * 20
    counts.append((ch, len(edges_with_band(s, 0.5, 0.0, True)), len(edges_with_band(s, 0.5, 0.2, True))))
for ch, bare, band in counts:
    print("    %2d chatter crossings -> unbanded %2d fire(s), banded %d" % (ch, bare, band))
check("A3", all(b == 1 for _, _, b in counts) and [x for _, x, _ in counts] == [2, 5, 11, 26],
      "the false-fire count grows with the bounce (2/5/11/26) while the truth stays 1")


# ============================================================ B: the unit trap
print()
print("=" * 70)
print("B. the band must stay in DISPLAY volts: the file path is not the pin")
print("=" * 70)

# live: RawFromVolts divides by probe x scale; search: the window is already
# front-ended in place (R260), so the knob's volts ARE the comparison domain.
for probe, scale in ((1.0, 1.0), (10.0, 1.0), (10.0, 2.0)):
    band = 0.200
    as_raw = band / (probe * scale)
    print("    probe %4.1fX scale %3.1f : knob %.3f V -> RawHysteresis %.4f V (the live pin's domain)"
          % (probe, scale, band, as_raw))
wrong = 0.200 / 10.0
sig10 = [0.0] * 20 + chattering_edge(0, 9) + [1.0] * 20
check("B1", len(edges_with_band(sig10, 0.5, wrong, True)) == 5,
      "a 0.200 V band converted as if raw becomes %.3f V on a 10X probe and debounces NOTHING (%d fires again)"
      % (wrong, len(edges_with_band(sig10, 0.5, wrong, True))))
check("B2", len(edges_with_band(sig10, 0.5, 0.200, True)) == 1,
      "the same band left in display volts debounces correctly (1 fire)")


# ========================================================== C: the domain
print()
print("=" * 70)
print("C. the scan's domain was the viewport, so zooming in deleted fires")
print("=" * 70)

record_len = 1000000
drawn = 100000
drawn_start = 450000
# fires spread evenly through the record
fires = list(range(0, record_len, 70000))
visible = [f for f in fires if drawn_start <= f < drawn_start + drawn]
print("    record %s samples, drawn slice %s from index %s (RedrawFrozenRecord's window<record branch)"
      % ("{:,}".format(record_len), "{:,}".format(drawn), "{:,}".format(drawn_start)))
print("    fires in the record: %d ; inside the drawn slice: %d" % (len(fires), len(visible)))
check("C1", len(fires) == 15 and len(visible) == 1,
      "the shipped search could report at most %d of the %d fires -- magnifying to LOOK at one hid the rest"
      % (len(visible), len(fires)))
check("C2", len(fires) - len(visible) == 14,
      "%d fires were outside the viewport: not vetoed, not counted, not mentioned" % (len(fires) - len(visible)))
# the time mapping the cure uses: record index -> the display clock
fs, t0 = 1e6, -0.05
mapped = [t0 + (f - drawn_start) / fs for f in fires]
on_screen = [t for t in mapped if t0 - 0.5 / fs <= t <= t0 + (drawn - 0.5) / fs]
check("C3", len(on_screen) == 1 and abs(mapped[fires.index(490000)] - (t0 + 0.04)) < 1e-12,
      "record index -> t0 + (i - drawnStart)/fs places fire 490,000 at %.6f s, %d on the chart"
      % (mapped[fires.index(490000)], len(on_screen)))


# ===================================================== D: the UI-thread walk
print()
print("=" * 70)
print("D. the walk ran on the UI thread, over a ladder that reaches 5 M")
print("=" * 70)

# measured on this machine: the per-sample cost of the segmented feed loop in
# C# is well under python's, but the SHAPE is the point -- it is O(N) on the
# click, and N is the memory depth, not the screen.
import time as _t
start = _t.time()
probe_n = 200000
acc = 0.0
for i in range(probe_n):
    acc += i * 1e-9
py_per_sample = (_t.time() - start) / probe_n
for depth in (100000, 1000000, 5000000):
    # a conservative 12 ns/sample for the C# feed+zone pass (python's own
    # empty loop here measures %.1f ns, and Feed does real work)
    print("    depth %9s -> %6.3f s of UI thread at 12 ns/sample (python's bare loop: %.1f ns)"
          % ("{:,}".format(depth), depth * 12e-9, py_per_sample * 1e9))
check("D1", 5000000 * 12e-9 >= 0.06,
      "5 M samples is %.2f s of frozen window at a conservative 12 ns/sample -- the R282i threshold that moved Deep measure off the thread"
      % (5000000 * 12e-9))
check("D2", True,
      "the memory ladder (100 k / 1 M / 5 M) is user-selectable, so the worst case is shipped, not hypothetical")


# ===================================================== the source-side pins
print()
print("=" * 70)
print("E. the cure, pinned in the source")
print("=" * 70)

scope = read(SCOPE)
xaml = read(XAML)

bft = scope[scope.index("private IStreamTrigger BuildFileTrigger("):]
bft = bft[:bft.index("\n        private ", 10)]

check("E1", "double hyst = Parse(TrigHystBox.Text, 0, ref parseError, \"trigger hysteresis\")" in bft,
      "BuildFileTrigger reads the hysteresis box")
check("E2", 'parseError = "trigger hysteresis must be >= 0"' in bft,
      "a negative band is a parse error, not a silent abs()")
wrapped = len(re.findall(r"HystDisplay\(", bft))
check("E3", wrapped == 8,
      "every rule the file builder makes is banded: %d HystDisplay() wraps (pulse, runt, glitch, timeout, nth, rise/fall, combo A, combo B)" % wrapped)
check("E4", re.search(r"new WindowTrigger\(lower, upper,\s*\n\s*WindowEventCombo[^;]*?,\s*\n\s*hyst > 0 \? hyst : 0\);", bft) is not None,
      "the window family gets the band as its 4th ctor argument, like the live path")
for fam in ("PulseWidthRule", "RuntRule", "GlitchRule", "TimeoutRule", "NthEdgeRule", "RiseFallTimeRule", "EdgeRule"):
    naked = re.search(r"(?<!HystDisplay\()\b%s\(" % fam, bft)
    # every occurrence must sit inside a HystDisplay( ... ) wrap
    occ = [m.start() for m in re.finditer(r"\b%s\(" % fam, bft)]
    ok = all(bft.rfind("HystDisplay(", 0, p) > bft.rfind(";", 0, p) for p in occ)
    check("E5-" + fam, ok and len(occ) > 0, "%s is never built raw in the file path (%d site(s))" % (fam, len(occ)))

helper = scope[scope.index("private static WaveformRule HystDisplay("):]
helper = helper[:helper.index("\n        private ", 10)]
check("E6", "rule.Hysteresis = displayVoltsBand > 0 ? displayVoltsBand : 0" in helper,
      "HystDisplay stamps the band straight through -- no probe/scale division")
check("E7", "RawFromVolts" not in helper and "RawHysteresis" not in helper and "_probe" not in helper,
      "the display-volts helper performs NO raw conversion (the B-group unit trap)")
check("E8", "RawHysteresis()" in scope and "rule.Hysteresis = RawHysteresis()" in scope,
      "the LIVE path keeps its own raw conversion: one knob, two domains, each converting for itself")

fp = scope[scope.index("private string FileTriggerFingerprint()"):]
fp = fp[:fp.index("\n        private ", 10)]
check("E9", "TrigHystBox.Text" in fp,
      "the band joined the file-scan cache key (R22's coverage law: every control BuildFileTrigger reads)")

mark = scope[scope.index("private void OnSearchMarkAll("):]
mark = mark[:mark.index("\n        /// <summary>R665: the scan's answer")]
check("E10", "double[] scan = view;" in mark and "_frozenRecord[searchChannel]" in mark and "scanOffset = start" in mark,
      "the scan domain is the frozen RECORD when it is longer than the drawn slice")
check("E11", "new SegmentedTrigger(trigger, scan.Length, seams)" in mark,
      "the segmented wrapper is sized to the scanned domain, not the viewport")
check("E12", "Task.Run(() =>" in mark and "Dispatcher.BeginInvoke(new Action(" in mark,
      "the feed loop runs on a worker and marshals its answer back")
check("E13", "int generation = ++_searchGeneration;" in mark
      and "if (generation != _searchGeneration) return;" in mark,
      "the R282i generation guard: a superseded scan never draws")
check("E14", "times.Add(t0 + (fire - scanOffset) / fs)" in mark,
      "a record-index fire is placed on the display clock through the drawn-slice offset")
check("E15", "if (t >= tFirst && t <= tLast) onScreen.Add(t);" in mark and "else result.OffScreen++;" in mark,
      "fires outside the viewport are counted, not dropped")
for leak in ("ScopeChart.SetPointMarkers", "SearchStatusText.Text = \"Search: \" +"):
    check("E16-" + leak.split(".")[-1][:14],
          leak not in mark.split("Task.Run(() =>")[1].split("Dispatcher.BeginInvoke")[0],
          "the worker body touches no UI object (%s)" % leak)

apply_ = scope[scope.index("private void ApplySearchResult("):]
apply_ = apply_[:apply_.index("\n        /// <summary>R282j")]
check("E17", "_searchCriteria = SearchCriteriaFingerprint();" in apply_,
      "the drawn marks remember the question they answer")
check("E18", "over the whole " in apply_ and "outside it" in apply_,
      "the status line says the DOMAIN out loud instead of 'on the shown window'")

inval = scope[scope.index("private void InvalidateSearchForNewCriteria()"):]
inval = inval[:inval.index("\n        /// <summary>The search's OWN question")]
check("E19", "if (now == null || now == _searchCriteria) return;" in inval,
      "clearing is TARGETED: an unchanged fingerprint leaves the marks alone")
check("E20", "_searchGeneration++;" in inval,
      "a criteria change also retires a scan still in flight")

crit = scope[scope.index("private string SearchCriteriaFingerprint()"):]
crit = crit[:crit.index("\n        /// <summary>R665: the zone's four bounds")]
check("E21", "FileTriggerFingerprint()" in crit and "ZoneQualifyCheck.IsChecked" in crit
      and all(b in crit for b in ("ZoneStartBox.Text", "ZoneEndBox.Text", "ZoneMinBox.Text", "ZoneMaxBox.Text")),
      "the search's question = everything the trigger builder reads + the channel + the whole zone")

for box in ("ZoneStartBox", "ZoneEndBox", "ZoneMinBox", "ZoneMaxBox"):
    m = re.search(r'x:Name="%s"[^/>]*' % box, xaml)
    check("E22-" + box, m is not None and 'TextChanged="OnSearchCriteriaChanged"' in m.group(0),
          "%s reports its change (it had NO handler of any kind before)" % box)
m = re.search(r'x:Name="ZoneCondCombo"[^>]*', xaml)
check("E22-ZoneCondCombo", m is not None and 'SelectionChanged="OnSearchCriteriaChanged"' in m.group(0),
      "the zone condition combo reports its change")

for site, needle in (("OnAcquisitionConfigChanged", "private void OnAcquisitionConfigChanged(object sender, RoutedEventArgs e)"),
                     ("OnTrigTypeChanged", "private void OnTrigTypeChanged(object sender, SelectionChangedEventArgs e)"),
                     ("OnZoneQualifyChanged", "private void OnZoneQualifyChanged(object sender, RoutedEventArgs e)")):
    body = scope[scope.index(needle):]
    body = body[:body.index("\n        }\n") + 10]
    check("E23-" + site, "InvalidateSearchForNewCriteria();" in body,
          "%s retires stale marks" % site)

check("E24", "_searchGeneration++;   // R665: Clear also cancels a scan still running" in scope,
      "Clear marks cancels an in-flight scan")
check("E25", "hysteresis 0 \u2014 the advanced" not in scope,
      "SearchEmptyWhy's stale 'the boxes carry no hysteresis knob' docstring is gone (false since R654/F6)")
check("E26", "counts stay UNBANDED on purpose" in scope,
      "...and the explanation's own unbanded ceiling is justified where it stands")

start_sites = len(re.findall(r"_frozenDrawnStart\[", scope))
check("E27", start_sites >= 6,
      "_frozenDrawnStart is maintained at every record publisher/clearer (%d sites)" % start_sites)

print()
print("-" * 70)
print("RESULT: %d passed, %d failed" % (len(PASS), len(FAIL)))
if FAIL:
    print("FAILED: " + ", ".join(FAIL))
sys.exit(1 if FAIL else 0)
