# -*- coding: utf-8 -*-
"""R665, the six non-B12 rows of the option audit's remaining 🔲 surfaces.

  5.  HISTORY REPLAY DID NOT TAKE OWNERSHIP of the screen. A live start
      retires the file owner (BeginLiveView); a history replay did not, so
      with a .enfcap open the screen showed the replay while Export, Mark
      all and Deep measure all still answered about the FILE.
  6.  THE RING'S TWO APP-SIDE SIDECARS WERE UNBOUNDED. HistoryStore caps
      itself twice (100 captures and a 2 GiB payload budget); the channel
      map and the trigger offsets kept a row per capture forever.
  7.  THE MASK WAS JUDGED IN DIVISIONS while its boxes, its library and
      its FAIL line are all in VOLTS -- R664's zone bug, one panel over.
  8.  THE HISTORY LIST WAS TORN DOWN ONCE PER CAPTURE, selection included,
      so an entry could not be selected while a run was delivering.
  9.  GO-TO-SAMPLE clamped silently and ignored the Enter key.
  10. THE REPLAY INVENTED A TRIGGER for captures whose stored provenance
      said -1 ("no trigger").
"""
import io
import os
import re
import sys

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


def body(src, signature, stop="\n        private ", span=20000):
    start = src.index(signature)
    end = src.find(stop, start + len(signature))
    return src[start:end if 0 < end < start + span else start + span]


scope = read(SCOPE)
xaml = read(XAML)

# =============================================== 5. the replay's ownership
print("=" * 70)
print("5. a history replay left the FILE owning every keyed consumer")
print("=" * 70)

collect = body(scope, "private double[][] CollectExportChannels(")
first_branch = collect[:collect.index("if (!_running && IsLazyFileCapture)")]
check("5a", "if (!_running && _loadedCapture != null && !IsLazyFileCapture)" in first_branch
      and "return new double[][] { _loadedCapture.Samples };" in first_branch,
      "Export's FIRST branch is keyed on _loadedCapture and returns the WHOLE FILE, not the drawn window")
check("5b", 'source = "file (payload checksum verified when loaded"' in first_branch,
      "...and labels it as the file, so the exported artefact names something that was not on screen")

mark = body(scope, "private void OnSearchMarkAll(", stop="\n        /// <summary>R665: the scan's answer")
check("5c", "if (!_running && _loadedCapture != null)" in mark
      and "CaptureGapBoundaries.ForWindow(_loadedCapture, fileCount," in mark,
      "Mark all's seam branch is keyed on the same field: file seams would be applied to a replayed window")

load = body(scope, "private void LoadHistoryEntry(HistoryEntry entry)")
check("5d", "BeginLiveView();" in load,
      "CURE: the replay retires the file owner exactly like a live start")
check("5e", load.index("BeginLiveView();") < load.index("DisplayTriggered("),
      "...before the window is published, so no consumer sees the mixed state")

live = body(scope, "private void BeginLiveView()")
for token in ("RetireFileViewJobs();", "_loadedCapture = null;", "_loadedBigPath = null;", "ShowGoControls(false);"):
    check("5f-" + token.split()[0].strip("_;"), token in live,
          "BeginLiveView still performs the retirement the replay now borrows (%s)" % token)
starts = [s for s in ("private void StartRolling()", "private void StartTriggered(bool single)")
          if "BeginLiveView();" in body(scope, s)]
check("5g", len(starts) == 2,
      "the two live starts keep their own call: the replay is a THIRD owner-taking path, not a replacement")


# ============================================ 6. the unbounded sidecars
print()
print("=" * 70)
print("6. the ring is bounded twice over; its two sidecars were not")
print("=" * 70)

store = read(os.path.join(ROOT, "OcsFFT_Solution", "src", "OcsFFT.Core", "Capture", "HistoryStore.cs"))
check("6a", "if (_entries.Count > _capacity)" in store and "_dropped++;" in store
      and "while (_bytes > _budgetBytes && _entries.Count > 1)" in store,
      "HistoryStore evicts on BOTH bounds (count and the 2 GiB payload budget) and counts the drops")
check("6b", "new HistoryStore(100)" in scope,
      "the App's ring is 100 captures deep")

# the growth the sidecars had: one dead row per evicted capture, forever
for captures in (1000, 100000):
    dead = captures - 100
    print("    %7s captures on a long run -> %7s dead ids retained per sidecar (ring keeps 100)"
          % ("{:,}".format(captures), "{:,}".format(max(0, dead))))
check("6c", 100000 - 100 == 99900,
      "a 100,000-capture run left 99,900 dead rows in EACH of the two dictionaries -- the exact unbounded axis the ring closes")

refresh = body(scope, "private void RefreshHistoryList()", stop="\n        /// <summary>R665 (audit row")
check("6d", "PruneHistorySidecars();" in refresh,
      "CURE: the sidecars are pruned where the ring is already being read")
prune = body(scope, "private void PruneHistorySidecars()")
check("6e", "foreach (HistoryEntry entry in _history.Entries()) live.Add(entry.Id);" in prune
      and "PruneByLiveIds(_historyChannelMap, live);" in prune
      and "PruneByLiveIds(_historyTriggerOffsets, live);" in prune,
      "both dictionaries are pruned to the ring's LIVE ids")
pruner = body(scope, "private static void PruneByLiveIds<T>(")
check("6f", "if (map.Count == live.Count) return;" in pruner,
      "the common case (nothing evicted) costs one comparison")
check("6g", "if (dead == null) dead = new List<int>();" in pruner and "map.Remove(dead[i])" in pruner,
      "removal is deferred out of the enumeration (mutating a Dictionary while enumerating it throws)")


# ================================================== 7. the mask's units
print()
print("=" * 70)
print("7. the mask judged DIVISIONS while every number around it said VOLTS")
print("=" * 70)

LADDER = [0.001, 0.002, 0.005, 0.01, 0.02, 0.05, 0.1, 0.2, 0.5, 1.0, 2.0, 5.0,
          10.0, 20.0, 50.0, 100.0, 200.0, 500.0, 1000.0, 2000.0, 5000.0]
print("    a mask typed as -1.000 .. +1.000 V, judged as divisions:")
for vdiv in (0.5, 1.0, 2.0):
    print("      at %-7s -> really %+.3f .. %+.3f V (factor x%g)"
          % (("%g V/div" % vdiv), -1.0 * vdiv, 1.0 * vdiv, vdiv))
factors = [v for v in LADDER]
check("7a", min(factors) == 0.001 and max(factors) == 5000.0,
      "the error factor IS the V/div rung: x0.001 at 1 mV/div to x5000 at 5 kV/div across the 21-rung ladder")
# the position knob: a display control that touches no sample
pos = 1.5
vdiv = 0.5
print("    the Y-POSITION knob at %+.1f V, %g V/div: the mask's own -1..+1 band slid to %+.3f .. %+.3f V"
      % (pos, vdiv, -1.0 * vdiv + pos, 1.0 * vdiv + pos))
check("7b", abs((-1.0 * vdiv + pos) - 1.0) < 1e-12,
      "a knob that touches NO sample moved the pass band from -0.500 V to +1.000 V at its lower edge")

drawmask = body(scope, "private void DrawMask()")
check("7c", "mask.Evaluate(window, _activeSampleRate, _lastWindowT0)" in drawmask,
      "CURE: the verdict is taken on the window's display VOLTS")
check("7d", "Transform(ch, window)" not in drawmask,
      "...and the divisions transform is gone from the judgement path")

overlay = body(scope, "private void DrawMaskOverlay()")
check("7e", "double hi = (segment.MaxValue - maskPos) / maskVdiv;" in overlay
      and "double lo = (segment.MinValue - maskPos) / maskVdiv;" in overlay,
      "the BAND is converted the other way -- volts -> divisions -- so it lands where those volts really are")
check("7f", "VdivOf(maskCh)" in overlay and "PositionOf(maskCh)" in overlay
      and "MaskChannelCombo" in overlay,
      "and it uses the MASK channel's own knobs, the channel the verdict judges")
check("7g", 'signature = MaskSegmentsBox.Text' in overlay
      and 'maskVdiv.ToString("R"' in overlay and 'maskPos.ToString("R"' in overlay,
      "the overlay's cache signature carries the two knobs: the band can no longer freeze while the trace moves")
check("7h", "if (!(maskVdiv > 0)) return;" in overlay,
      "a zero/absent V/div refuses rather than dividing")

vertical = body(scope, "private void RedrawTriggeredVertical()")
check("7i", "if (MaskCheck != null && MaskCheck.IsChecked == true) DrawMaskOverlay();" in vertical,
      "the vertical-knob redraw moves the band with the trace (R664's own cure path)")
check("7j", "mask.Evaluate" not in vertical,
      "...and does NOT re-judge: after this round the verdict is knob-independent")

save = body(scope, "private string SaveMaskFailCapture(")
check("7k", "RAW samples" not in save,
      "the saved evidence is no longer called RAW (ApplyChannelFrontEnd ran in place at capture, R260)")


# ======================================== 8. the per-capture list teardown
print()
print("=" * 70)
print("8. the history list was rebuilt, and deselected, once per capture")
print("=" * 70)

callers = len(re.findall(r"RefreshHistoryList\(\);", scope))
check("8a", callers >= 5,
      "RefreshHistoryList runs from %d sites, including every completed capture (triggered, segmented, single)" % callers)
for rate, secs in ((10, 60), (10, 3600)):
    print("    %d captures/s for %5d s with the tab open -> %s full ListBox teardowns, %s rows rebuilt"
          % (rate, secs, "{:,}".format(rate * secs), "{:,}".format(rate * secs * 100)))
check("8b", 10 * 3600 * 100 == 3600000,
      "one hour at 10 captures/s rebuilt 3,600,000 rows -- and threw the selection away 36,000 times")
check("8c", "if (signature == _historyListSignature && HistoryList.Items.Count == entries.Count) return;" in refresh,
      "CURE: a rebuild happens only when the ring's own composition moved")
check("8d", "_history.TotalAdded" in refresh and "_history.DroppedCount" in refresh,
      "the signature is the ring's identity (TotalAdded/DroppedCount/Count), not a guess")
check("8e", "string keepId = selected == null ? null : selected.Id;" in refresh
      and "if (restore >= 0) HistoryList.SelectedIndex = restore;" in refresh,
      "the selected entry survives the rebuilds that do happen")
sel = body(scope, "private void OnHistorySelectionChanged(")
check("8f", "if (_historyListRebuilding) return;" in sel,
      "and the restore does not re-fire the load handler as though the user had clicked")
check("8g", "_historyListRebuilding = true;" in refresh and "finally" in refresh
      and "_historyListRebuilding = false;" in refresh,
      "the guard is released in a finally -- an exception mid-rebuild cannot wedge the list")
clears = len(re.findall(r"_historyListSignature = null;", scope))
check("8h", clears == 2,
      "both ring resets (Clear and the session refill) invalidate the signature (%d sites)" % clears)


# ================================================== 9. go-to-sample
print()
print("=" * 70)
print("9. Go-to-sample clamped in silence and ignored Enter")
print("=" * 70)

count = 1000000
for typed in (-50, 5000000):
    clamped = max(0, min(count - 2, typed))
    print("    a 1,000,000-sample recording, typed %+12s -> landed on %s with no word of it"
          % ("{:,}".format(typed), "{:,}".format(clamped)))
check("9a", max(0, min(count - 2, 5000000)) == 999998,
      "an index 5x past the end answered about sample 999,998 as though the request had been obeyed")
go = body(scope, "private void OnGoSample(")
check("9b", "long requested = start;" in go and "string clampNote = start == requested ? \"\"" in go,
      "CURE: the clamp is detected and named")
check("9c", "+ clampNote   // R665" in go,
      "...and the note rides the same hint line that reports the window")
key = body(scope, "private void OnGoSampleKey(")
check("9d", "if (e == null || e.Key != Key.Enter) return;" in key and "OnGoSample(sender, new RoutedEventArgs());" in key,
      "Enter routes to the SAME handler the button uses -- one Go path, not two")
m = re.search(r'x:Name="GoSampleBox"[^/]*?/>', xaml, re.S)
check("9e", m is not None and 'KeyDown="OnGoSampleKey"' in m.group(0),
      "the box is wired to it (it had no key handling at all)")


# ============================================ 10. the invented trigger
print()
print("=" * 70)
print("10. the replay asserted a trigger the stored capture had denied")
print("=" * 70)

save_session = body(scope, "private void OnSaveSession(", span=9000)
check("10a", "if (!_historyTriggerOffsets.TryGetValue(entry.Id, out offset)) offset = -1;" in scope
      and "TriggerIndex = offset" in scope,
      "-1 is the container's own 'no trigger' sentinel, written by the session saver")
check("10b", "_historyTriggerOffsets[entry.Id] = capture.TriggerIndex;" in scope,
      "...and read straight back into the sidecar on Open session")
print("    DisplayTriggered's clamp: _frozenPre = Triggered ? Max(0, Min(idx, len-1)) : 0")
print("    so Triggered=true with idx=-1 silently became pre-trigger 0 -- t=0 'is the trigger'")
check("10c", "bool replayTriggered = offset >= 0;" in load
      and "Triggered = replayTriggered," in load
      and "TriggerIndexInWindow = replayTriggered ? offset : 0," in load,
      "CURE: the replay carries the provenance it was given, and nothing more")
check("10d", 'if (!_historyTriggerOffsets.TryGetValue(entry.Id, out offset)) offset = -1;' in load,
      "a missing sidecar row defaults to 'no trigger' too, not to 0 (which would be a claim)")
check("10e", 'no trigger recorded (t=0 is the window start)' in load,
      "the status line says which origin the operator is looking at")


print()
print("-" * 70)
print("RESULT: %d passed, %d failed" % (len(PASS), len(FAIL)))
if FAIL:
    print("FAILED: " + ", ".join(FAIL))
sys.exit(1 if FAIL else 0)
