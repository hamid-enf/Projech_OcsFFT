#!/usr/bin/env python3
# R282at-B11 — THE REJOIN ROUND (his channel-off/on verdict, caught twice).
# The B10b bench caught the freeze: CH2's drawn window sat FROZEN for
# 14-20 s at exactly +1000 ms/s (xdrift 618->14139, xe=0/N) while its
# data was off — and the heal NEVER fired, because the heal gate read
# `if (PulledTotal[ch] <= base) continue;` — a STALLED channel is
# skipped outright, so the stale trace walked off the live edge until
# the user re-enabled it (the heal fired at t=136 = the re-enable
# second, the log's own proof). The debug session then caught the
# crash's module: FatalExecutionEngineError 0xc0000005 INSIDE
# SciChart.Charting.dll (0xf63b1b5e, the same region as the first
# death's 0xf63af2d9), detonating in a VerticalLineAnnotation layout
# pass — with Enf.Ffta.dll ABSENT (the user's own check) and the
# process x64 at stable memory, the corruption is the render engine's
# own (VisualXccelerator on the 128 MB Intel HD 530, SciChart's own
# VRAM warning) under the churn. The renderer A/B (the crash
# conviction experiment) rides the user; THIS round owns the product
# law the bench proved:
#   (1) THE STALL LAW: a channel whose pull plateaued while the run is
#       live must not keep a frozen series on screen — past the sick
#       threshold (0.75 x width, the heal's own bound) the line LEAVES
#       the live view (the eye's own law restores it; SyncChannelVisibility
#       re-syncs at every run start).
#   (2) THE INSTANT REJOIN: the first live pull after the plateau
#       rebuilds the channel in ONE census (the heal request rides the
#       stall flag) and the visibility returns with the eye's law —
#       not one 0.75-width drift later.
#   (3) THE NUMBER: stall=H/R rides the census (lines hidden / rejoins
#       healed this second) — the rejoin's own record.
import io

path = "OcsFFT_Solution/src/OcsFFT.App/Views/OscilloscopeWindow.xaml.cs"
src = io.open(path, encoding="utf-8-sig").read()

def rep(old, new, count=1):
    global src
    assert src.count(old) == count, "OW: %r -> %d" % (old[:70], src.count(old))
    src = src.replace(old, new)

# (A) the stall flags field
rep('''        // R282at A5 (the heal as a queued request): the census DETECTS the
        // sickness and queues; the RENDER tick performs the rebuild — the
        // ~2 MB/event heal never runs inside the census's own second
        private bool[] _healRequests;''',
'''        // R282at A5 (the heal as a queued request): the census DETECTS the
        // sickness and queues; the RENDER tick performs the rebuild — the
        // ~2 MB/event heal never runs inside the census's own second
        private bool[] _healRequests;
        // R282at-B11 (the rejoin round): the per-channel STALL flags — a
        // channel whose pull plateaued while the run is live (his channel
        // off/on verdict: the frozen trace walked off the live edge for
        // 14-20 s at exactly +1000 ms/s and the heal never fired, because
        // the old gate skipped stalled channels outright). The stall now
        // hides the frozen series past the sick threshold (nothing stale
        // on a live screen) and ARMS the instant heal: the first live
        // pull after the plateau rebuilds the channel in ONE census.
        private bool[] _stalledLines;''')

# (B) the census's own counters
rep('''                    int renderHeals = 0;''',
'''                    int renderHeals = 0;
                    int stallHides = 0, stallRejoins = 0;   // R282at-B11: the stall's own numbers (frozen lines hidden / rejoins healed this second)''')

# (C) the gate: the stall law + the instant rejoin
rep('''                            if (stats.PulledTotal[ch] <= _healPulledBase[ch]) continue;   // R282at A5: the block's totals''',
'''                            if (stats.PulledTotal[ch] <= _healPulledBase[ch])
                            {
                                // R282at-B11 (the stall law): this channel's pull is
                                // plateaued while the run is live. The old gate's bare
                                // `continue` left its series FROZEN on screen — the
                                // B10b bench's +1000 ms/s xdrift for 14-20 s, his
                                // «رقابت کانال‌ها، محور از لبه فاصله می‌گیره» eyes.
                                // The law: past the sick threshold the frozen line
                                // LEAVES the live view (the eye's own law and the
                                // run-start sync restore it), and the stall ARMS the
                                // instant heal for the rejoin.
                                if (_stalledLines == null || _stalledLines.Length != _sources.Length)
                                {
                                    _stalledLines = new bool[_sources.Length];
                                }
                                _stalledLines[ch] = true;
                                double staleLatest, staleSpan;
                                if (haveLive && followWidth > 0
                                    && ScopeChart.TryGetDrawnWindow(ch, out staleLatest, out staleSpan)
                                    && liveEdgeX - staleLatest > 0.75 * followWidth)
                                {
                                    ScopeChart.SetLineVisible(ch, false);   // nothing stale on a live screen — the frozen series leaves until it pulls again
                                    stallHides++;
                                }
                                continue;
                            }
                            if (_stalledLines != null && ch < _stalledLines.Length && _stalledLines[ch])
                            {
                                // R282at-B11 (the instant rejoin): the first live pull
                                // after the plateau — the rebuild lands NOW (one
                                // census, aligned to the run's own live edge — not
                                // one 0.75-width drift later), and the eye's own law
                                // owns the visibility again.
                                _stalledLines[ch] = false;
                                if (_healRequests == null || _healRequests.Length != _sources.Length)
                                {
                                    _healRequests = new bool[_sources.Length];
                                }
                                _healRequests[ch] = true;
                                renderHeals++;
                                ScopeChart.SetLineVisible(ch,
                                    _chanVisible == null || ch >= _chanVisible.Length || _chanVisible[ch]);
                                stallRejoins++;
                            }
                            // R282at A5: the block's totals gate the sick check below (live pulls only)''')

# (D) the census print: stall=H/R
rep('''                        + " heal=" + renderHeals.ToString(CultureInfo.InvariantCulture)''',
'''                        + " heal=" + renderHeals.ToString(CultureInfo.InvariantCulture)
                        + (stallHides > 0 || stallRejoins > 0
                            ? " stall=" + stallHides.ToString(CultureInfo.InvariantCulture)
                              + "/" + stallRejoins.ToString(CultureInfo.InvariantCulture)   // R282at-B11: the stall's own record (frozen lines hidden / rejoins healed this second)
                            : "")''')

# (E) the run-start re-arm
rep('''            _censusWireGapBase = 0;   // R282at-B8: the wire burst WARN's base re-arms with the run''',
'''            _censusWireGapBase = 0;   // R282at-B8: the wire burst WARN's base re-arms with the run
            _stalledLines = null;   // R282at-B11: the stall flags re-arm with the run (SyncChannelVisibility restores the lines at every run start)''')

io.open(path, "w", encoding="utf-8-sig", newline="").write(src)
print("OscilloscopeWindow OK: the stall law + the instant rejoin + stall=H/R + the re-arm")
