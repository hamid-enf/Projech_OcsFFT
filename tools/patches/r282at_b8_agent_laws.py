#!/usr/bin/env python3
# R282at-B8 — THE THREE AGENTS' LAWS (the 463-line lean bench's verdicts):
# (1) AGENT 2's 270 ms — THE MEDIAN SORT DIES: the stats panel's read at
#     the big rungs was ~90% Array.Sort on a freshly copied n-double
#     segment (110-140 ms per channel at n=1M, twice per refresh; the
#     n·log n model reproduces 270 ms -> 47.7 vs the observed 49.5 at
#     n=200k, and the B3 bench's exact 2x) — and the median it computed
#     was NEVER DISPLAYED (the panel's cells are n/mean/min/max/sigma/
#     RMS). The sort moves to its own on-demand method; the field
#     retires with it.
# (2) AGENT 2's third copy — the DMM's MeterWindow call bypassed the B3
#     memo (a 3rd 8 MB ring copy per refresh); it rides the memo now.
# (3) AGENTS 1+2's span identity — the slide field's exact == broke
#     spanFresh on every pull-interval flutter (17..31 ms) and every
#     stalled drain swing at the big rungs, so every pass walked the
#     whole span (the 1 s rung's second owner, pmax 86-106 ms x rwr).
#     The slide rides a 12.5% relative epsilon — the span's own
#     coverage margin; a genuine law change still rebuilds.
# (4) AGENT 1's canonicalization — the offset was normalized/capped
#     AFTER the span identity stored it, so the next pass compared
#     against a stale identity. One canonical form, one identity: the
#     snap + the cap move ABOVE the span law, the post-identity
#     mutations die.
# (5) AGENT 1's dam — a single-flight guard at OnCompositionFrame: a
#     re-entrant Rendering callback coalesces into the running pass.
#     (The storm's feed edge stayed unproven by the counters — agent 1
#     showed upd=544 was a 5.749 s read-and-reset interval, 47.3
#     passes/s average, not a 272/s burst; the freezes are real, the
#     dam is the fence the class deserves.)
# (6) AGENT 1's instrument — census cint=: the counters (upd/rnd/pin/
#     rwr) are read-and-reset totals over the census's OWN interval; a
#     stretched second must never read as a burst again.
# (7) AGENT 3's F-2 — adv= prints at F1 (the 0.75 ms question needs
#     the decimal).
# (8) AGENT 3's wire — a WARN per second that gains dseq gaps (the
#     28-gap run clustered in two stalled seconds; the census's wire=Ng
#     row is the count, the WARN is the prominence).
import io

# ======================================================================
# (1) the median sort — Core
# ======================================================================
p1 = "OcsFFT_Solution/src/OcsFFT.Core/Signals/MeasurementMath.cs"
s1 = io.open(p1, encoding="utf-8-sig").read()

def rep1(old, new, count=1):
    global s1
    assert s1.count(old) == count, "M1: expected %d, got %d for: %r" % (count, s1.count(old), old[:80])
    s1 = s1.replace(old, new)

rep1("""        public double StdDev;
        public double Median;
        public double Rms;""",
"""        public double StdDev;
        public double Rms;""")

rep1("""            result.AcRms = Math.Sqrt(Math.Max(0.0, result.Rms * result.Rms - result.Mean * result.Mean));

            var segment = new double[result.Count];
            Array.Copy(x, i0, segment, 0, result.Count);
            Array.Sort(segment);
            result.Median = (result.Count % 2 == 1)
                ? segment[result.Count / 2]
                : (segment[result.Count / 2 - 1] + segment[result.Count / 2]) / 2.0;
            return result;
        }""",
"""            result.AcRms = Math.Sqrt(Math.Max(0.0, result.Rms * result.Rms - result.Mean * result.Mean));
            // R282at-B8 (agent 2's 270 ms): the median's sort is GONE from
            // the live path — the stats panel never displayed it (the cells
            // are n/mean/min/max/sigma/RMS) and the sort was ~90% of the
            // big-rung read: a fresh n-double copy + Array.Sort, 110-140 ms
            // per channel at n=1M, twice per refresh (the n·log n model
            // reproduces both independent benches). The median moved to its
            // own on-demand method; the field retired with it.
            return result;
        }

        /// <summary>R282at-B8: the median on demand — a fresh copy plus a
        /// sort is O(n log n), so it never rides the live read path again
        /// (the panel never showed it; SelfTest keeps the arithmetic
        /// honest here).</summary>
        public static double Median(double[] x, int i0, int i1)
        {
            if (x == null) throw new ArgumentNullException("x");
            CheckGate(i0, i1, x.Length);
            var segment = new double[i1 - i0 + 1];
            Array.Copy(x, i0, segment, 0, segment.Length);
            Array.Sort(segment);
            return (segment.Length % 2 == 1)
                ? segment[segment.Length / 2]
                : (segment[segment.Length / 2 - 1] + segment[segment.Length / 2]) / 2.0;
        }""")

io.open(p1, "w", encoding="utf-8-sig", newline="").write(s1)
print("MeasurementMath OK: the sort died, the median moved on demand")

# SelfTest's two asserts ride the new method (same numbers)
p2 = "OcsFFT_Solution/src/OcsFFT.Core/SelfTest/SelfTestCases.cs"
s2 = io.open(p2, encoding="utf-8-sig").read()

def rep2(old, new, count=1):
    global s2
    assert s2.count(old) == count, "M2: expected %d, got %d for: %r" % (count, s2.count(old), old[:80])
    s2 = s2.replace(old, new)

rep2("""                && Near(s.Mean, 3.875) && s.Mean == 3.875
                && s.Median == 3.5""",
"""                && Near(s.Mean, 3.875) && s.Mean == 3.875
                && MeasurementMath.Median(new double[] { 3, 1, 4, 1, 5, 9, 2, 6 }, 0, 7) == 3.5   // R282at-B8: the median's own method (the sort left the live path)""")

rep2("""                && Math.Abs(ss.Mean) < 1e-12 && Math.Abs(ss.Median) < 1e-12,""",
"""                && Math.Abs(ss.Mean) < 1e-12 && Math.Abs(MeasurementMath.Median(sine, 0, 999)) < 1e-12,""")

io.open(p2, "w", encoding="utf-8-sig", newline="").write(s2)
print("SelfTest OK: the median asserts ride the on-demand method")

# ======================================================================
# the window laws — OscilloscopeWindow
# ======================================================================
path = "OcsFFT_Solution/src/OcsFFT.App/Views/OscilloscopeWindow.xaml.cs"
src = io.open(path, encoding="utf-8-sig").read()

def rep(old, new, count=1):
    global src
    assert src.count(old) == count, "OW: expected %d, got %d for: %r" % (count, src.count(old), old[:80])
    src = src.replace(old, new)

# --- (4) the offset canonicalizes BEFORE the span law -------------------
rep("""            if (1000.0 * subTickAdvance > _viewAdvMaxMs) _viewAdvMaxMs = 1000.0 * subTickAdvance;   // B4 census: adv=
            double liveOffset = _liveViewOffsetSeconds - subTickAdvance;""",
"""            if (1000.0 * subTickAdvance > _viewAdvMaxMs) _viewAdvMaxMs = 1000.0 * subTickAdvance;   // B4 census: adv=
            // R282at-B8 (agent 1's canonicalization): the offset is
            // normalized and capped BEFORE the span law reads it — the
            // old order wrote the span identity FIRST and mutated the
            // offset AFTER it (the sub-sample snap + the history cap), so
            // the next pass compared against a stale identity and rewrote
            // for nothing. One canonical form, one identity.
            if (_liveViewOffsetSeconds > 0 && _activeSampleRate > 0
                && _liveViewOffsetSeconds < 1.0 / _activeSampleRate)
            {
                _liveViewOffsetSeconds = 0;   // a sub-sample lag is noise, not history
            }
            // R282ae (the offset cap, self-healing): the retained span
            // moves with the rate — the cap rides every frame, so the
            // window always intersects what the mirror still holds
            double historyCap = LiveHistorySpanSeconds();
            if (_liveViewOffsetSeconds > historyCap)
            {
                _liveViewOffsetSeconds = historyCap;
            }
            double liveOffset = _liveViewOffsetSeconds - subTickAdvance;""")

rep("""                double followWidth = redrawWidth;
                if (_liveViewOffsetSeconds > 0
                    && _liveViewOffsetSeconds < 1.0 / _activeSampleRate)
                {
                    _liveViewOffsetSeconds = 0;   // a sub-sample lag is noise, not history
                    liveOffset = -subTickAdvance;
                }
                // R282ae (the offset cap, self-healing): the retained span
                // moves with the rate — the cap rides every frame now, so
                // the window always intersects what the mirror still holds
                double historyCap = LiveHistorySpanSeconds();
                if (_liveViewOffsetSeconds > historyCap)
                {
                    _liveViewOffsetSeconds = historyCap;
                    liveOffset = _liveViewOffsetSeconds - subTickAdvance;
                }
                UpdateViewBadge();""",
"""                double followWidth = redrawWidth;
                // R282at-B8: the offset's canonicalization (the sub-sample
                // snap + the history cap) moved ABOVE the span law — the
                // span identity and the axis now read the same canonical
                // form (the old post-identity mutations broke spanFresh
                // for nothing, agent 1).
                UpdateViewBadge();""")

# --- (3) the span identity's slide rides an epsilon ----------------------
rep("""                && _activeSampleRate == _pullSpanRate
                && slideMax == _pullSpanSlideSeconds);   // R282at-B7: the measured interval rides the identity""",
"""                && _activeSampleRate == _pullSpanRate
                // R282at-B8 (agents 1+2): the slide rides an EPSILON — the
                // measured pull interval flutters 17..31 ms and a stalled
                // drain swings it past the clamp at the big rungs; the
                // exact == broke spanFresh for nothing and every pass
                // walked the whole span (the 1 s rung's second owner:
                // pmax 86-106 ms x rwr). The 12.5% tolerance is the span's
                // own coverage margin; a genuine law change (width, rate,
                // sinc, offset) still rebuilds.
                && (double.IsNaN(_pullSpanSlideSeconds)
                    || Math.Abs(slideMax - _pullSpanSlideSeconds) <= 0.125 * _pullSpanSlideSeconds));""")

# --- (2) the DMM rides the B3 memo ---------------------------------------
rep("""            double[] window = MeterWindow(ch, out winT0, out winSpan);""",
"""            double[] window = MeterWindowCached(ch, out winT0, out winSpan);   // R282at-B8 (agent 2): the B3 memo's own law — this call was the third 8 MB ring copy per refresh""")

# --- (5) the single-flight dam --------------------------------------------
rep("""        private void OnCompositionFrame(object sender, EventArgs e)
        {
            _fps.Frame();""",
"""        private void OnCompositionFrame(object sender, EventArgs e)
        {
            if (_inCompositionPass) return;   // R282at-B8 (agent 1's dam): single-flight — a re-entrant Rendering callback coalesces into the pass already running
            _inCompositionPass = true;
            try
            {
            _fps.Frame();""")

rep("""            if (pinMs > _pinPathMaxMs) _pinPathMaxMs = pinMs;
        }

        // ==================================================================
        // .enfcap replay""",
"""            if (pinMs > _pinPathMaxMs) _pinPathMaxMs = pinMs;
            }
            finally
            {
                _inCompositionPass = false;   // R282at-B8: the dam clears only on the way out
            }
        }

        // ==================================================================
        // .enfcap replay""")

# the dam's own field
rep("""        private long _uiTickFires;
        private long _secDoneUiTickFires;""",
"""        private long _uiTickFires;
        private long _secDoneUiTickFires;
        // R282at-B8 (agent 1's dam): the composition hook's single-flight
        // flag — a re-entrant Rendering callback returns instead of
        // stacking a second pass inside the first.
        private bool _inCompositionPass;""")

# --- (6) census cint= — the counters' true interval ------------------------
rep("""                        + " t=" + ((now - _runStartTickMs) / 1000.0).ToString("0", CultureInfo.InvariantCulture)
                        + "s cfg=" + _enabledCount.ToString(CultureInfo.InvariantCulture) + "ch/\"""",
"""                        + " t=" + ((now - _runStartTickMs) / 1000.0).ToString("0", CultureInfo.InvariantCulture)
                        + "s cint=" + seconds.ToString("0.00", CultureInfo.InvariantCulture)   // R282at-B8 (agent 1): the census's own TRUE interval — upd/rnd/pin/rwr are read-and-reset totals; a stretched second must never read as a burst (his B7 log: upd=544 over cint=5.75 = 47.3/s, not a storm)
                        + "s cfg=" + _enabledCount.ToString(CultureInfo.InvariantCulture) + "ch/\"""")

# --- (7) adv at F1 ----------------------------------------------------------
rep("""                            ? " adv=" + _secDoneAdvMaxMs.ToString("F0", CultureInfo.InvariantCulture) + "ms"   // R282at-B4: the blank's honest measure (<= W/8 by the cap)""",
"""                            ? " adv=" + _secDoneAdvMaxMs.ToString("F1", CultureInfo.InvariantCulture) + "ms"   // R282at-B4: the blank's honest measure (<= W/8 by the cap; B8: F1 — agent 3's 0.75 ms question needs the decimal)""")

# --- (8) the wire gap burst WARN ---------------------------------------------
rep("""                        + " wire=" + wireGaps.ToString(CultureInfo.InvariantCulture) + "g\"""",
"""                        + " wire=" + wireGaps.ToString(CultureInfo.InvariantCulture) + "g\"""")
# the WARN rides the second's gap delta, right where the census resets its bases
rep("""                    // R282: the rx= bases advance with the second (the
                    // drop-base law — the next line's delta is this second's)""",
"""                    // R282at-B8 (agent 3's wire): a second that GAINED dseq
                    // gaps says so at WARN — the census row counts, the WARN
                    // is the prominence (his B7 run: 28 gaps clustered in
                    // two stalled seconds, ~12,045 samples/ch each)
                    if (wireGaps > _censusWireGapBase)
                    {
                        Log.Warn("wire gap burst — " + (wireGaps - _censusWireGapBase).ToString(CultureInfo.InvariantCulture)
                            + " new dseq gap(s) this second (the host receive path under a stall, or the link; the census row carries the second's own fmax)");
                    }
                    _censusWireGapBase = wireGaps;
                    // R282: the rx= bases advance with the second (the
                    // drop-base law — the next line's delta is this second's)""")

# the base field
rep("""        private bool _inCompositionPass;""",
"""        private bool _inCompositionPass;
        // R282at-B8: the wire burst WARN's own base (the second's gap delta)
        private int _censusWireGapBase;""")

io.open(path, "w", encoding="utf-8-sig", newline="").write(src)
print("OscilloscopeWindow OK: canonicalization + epsilon + memo + dam + cint + adv F1 + wire WARN")
