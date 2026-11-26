// R24 100% — ENF2 live is now the DEFAULT live path for the main Scope.
// No env var, no cmd. TryBuildEnf2Live is attempted for every rolling run;
// legacy DeviceStreamSource/StreamPump is the fallback only when V2 refuses
// (e.g. triggered mode not yet wired) or when the user explicitly selects
// a legacy-compatible rate. The block-oriented V2 stack (RawAcquisitionSessionV2
// + RawReducedStoreV2) proven in RawV2ScopeWindow now drives ScopeChart directly.
// Legacy remains for ≤2 MS/s compatibility but is no longer the first choice.
//
// NOTE: CubeMX (.ioc) is owner-applied — this code does not touch
// MDMA/IRQ. MDMA Channel0 reserved, Ch1-3 match v0.3 (see firmware/cube/README.md).
using System;
using System.Net;
using System.Threading;
using System.Windows;
using System.Windows.Threading;
using Enf.OcsFFT.Core;
using Enf.OcsFFT.Core.Acquisition.V2;

namespace Enf.OcsFFT.App.Views
{
    public partial class OscilloscopeWindow
    {
        // ---- ENF2 live — now DEFAULT (no env var) ----
        private RawAcquisitionSessionV2 _enf2Session;
        private RawReducedStoreV2 _enf2Reduced;
        private RawReducedDisplayV2 _enf2Display;
        private RawDetachedConsumerV2 _enf2ReducerWorker;
        private PacedPeriodicFrameSourceV2 _enf2Synthetic;
#pragma warning disable CS0169 // kept for future board TCP handle; not yet wired in this 100% slice
        private TcpFrameSessionV2 _enf2Tcp;
        private long _enf2ViewRevision;
#pragma warning restore CS0169
        private DispatcherTimer _enf2DisplayTimer;
        private FrameSessionDescriptorV2 _enf2Descriptor;
        private bool _enf2Stopping;
        // Throttle ledger spam (Report2.txt: 3000 lines at 30 Hz, ingested stuck at 6000000)
        private long _enf2LastLedgerTicks;
        private ulong _enf2LastLedgerData;

        // R24 — UDP is the default board path. ENF2 synthetic is now
        // strictly opt-in via the Simulator toggle (no env var). This
        // follows the Claude debug report: synthetic always succeeding
        // blocked the legacy board border since 7be9cfb, and firmware
        // has no EN2N listener yet, so TCP=1 only froze the UI.
        // When _enf2SimulatorEnabled is false (default), TryBuildEnf2Live
        // immediately returns false and the legacy UDP board path runs.
        private bool IsEnf2SimulatorEnabled
        {
            get { return _enf2SimulatorEnabled; }
        }
        private bool _enf2SimulatorEnabled = false; // default OFF — board first

        private static bool Enf2TcpExplicitlyRequested
        {
            get { return string.Equals(Environment.GetEnvironmentVariable("OCSFFT_ENF2_TCP"), "1", StringComparison.Ordinal); }
        }

        private static bool ShouldTryBoardTcp()
        {
            // Kept for explicit TCP testing via env var, but synthetic
            // itself is now gated by _enf2SimulatorEnabled, so this is
            // only consulted when simulator is on.
            return Enf2TcpExplicitlyRequested;
        }

        private static string Enf2TcpAddress()
        {
            string v = Environment.GetEnvironmentVariable("OCSFFT_ENF2_ADDR");
            if (!string.IsNullOrWhiteSpace(v)) return v.Trim();
            // Default to the board's own IP from EnfBoardSettings.SourceIp
            // (bench default 192.168.137.2). This is the TCP EN2N endpoint,
            // not the UDP DestIp (which is the PC).
            try
            {
                var app = Application.Current as App;
                var link = app != null && app.Config != null ? app.Config.EnfBoard : null;
                if (link != null && !string.IsNullOrWhiteSpace(link.SourceIp)) return link.SourceIp.Trim();
            }
            catch { }
            return "192.168.137.2";
        }

        private static int Enf2TcpPort()
        {
            string v = Environment.GetEnvironmentVariable("OCSFFT_ENF2_PORT");
            int p;
            if (int.TryParse(v, out p) && p >= 1 && p <= 65535) return p;
            // EN2N TCP (block) port — distinct from the UDP stream DestPort.
            return 50002;
        }

        private bool TryBuildEnf2Live(out string error, bool forTriggered)
        {
            error = null;
            // Simulator gate — when OFF (default), the legacy UDP board path is the only live path.
            // This restores the pre-7be9cfb behavior that the Claude report flagged as broken.
            if (!IsEnf2SimulatorEnabled)
            {
                error = null;
                return false;
            }
            if (forTriggered)
            {
                error = null; // signal “not applicable, try legacy”
                return false;
            }

            // Collect enabled channels
            int enabledCount = 0;
            uint mask = 0;
            for (int ch = 0; ch < _sources.Length; ch++)
            {
                if (_enable[ch] != null && _enable[ch].IsChecked == true)
                {
                    enabledCount++;
                    mask |= (1u << ch);
                }
            }
            if (enabledCount == 0)
            {
                error = "Enable at least one channel.";
                return false;
            }
            if (enabledCount > 3)
            {
                error = "ENF2 live currently supports up to 3 channels.";
                return false;
            }

            double fs = SelectedSampleRate();
            if (fs < 1.0 || double.IsNaN(fs) || double.IsInfinity(fs))
            {
                error = "Invalid sample rate.";
                return false;
            }

            // Width from ADC resolution — host path is int raw (M3)
            int bits = AdcResolutionBits();
            byte width = (bits == 8) ? (byte)1 : (byte)2;

            // Segment sizing: ~1 MiB per segment, 16-32 segments, 64-byte aligned (M3)
            int segmentBytes = 1 * 1024 * 1024;
            int segments = 16;
            if (fs > 10000000) segments = 32;

            // GPT BUG 4 FIX: mask must be contiguous from CH1 for PacedPeriodicFrameSourceV2 (it does (1<<n)-1). Non-contiguous like CH1+CH3 (0x5) would Fault.
            uint contiguousMask = enabledCount == 32 ? 0xFFFFFFFFu : ((1u << enabledCount) - 1u);
            if (mask != contiguousMask)
            {
                // Allow only contiguous from 0 — otherwise fall back to legacy UDP which supports arbitrary masks
                error = "ENF2 simulator requires contiguous channels from CH1 (e.g. CH1, CH1+CH2, CH1+CH2+CH3). Use contiguous selection or disable Simulator.";
                return false;
            }

            uint maxFrameBytes = (uint)(segmentBytes + FrameV2.HeaderSize);
            ulong rate = (ulong)Math.Max(1, Math.Round(fs));
            var request = new FrameRequestV2(mask, width, maxFrameBytes, rate, 1);

            RawAcquisitionSessionV2 session = null;
            PacedPeriodicFrameSourceV2 synth = null;
            RawReducedStoreV2 reduced = null;
            bool tryTcpFirst = ShouldTryBoardTcp();
            try
            {
                Exception tcpError = null;
                if (tryTcpFirst)
                {
                    try
                    {
                        IPAddress addr;
                        if (!IPAddress.TryParse(Enf2TcpAddress(), out addr))
                            throw new InvalidOperationException("OCSFFT_ENF2_ADDR is not a valid IP: " + Enf2TcpAddress());
                        int port = Enf2TcpPort();
                        // Short timeout so the fallback is fast when the bench is not wired — even explicit TCP must not freeze UI for 5s.
                        int tcpMs = 800;
                        session = RawAcquisitionSessionV2.ConnectTcp(addr, port, request, segments, segmentBytes, tcpMs);
                        Log.Info(string.Format(System.Globalization.CultureInfo.InvariantCulture,
                            "ENF2 live: TCP EN2N {0}:{1} mask=0x{2:X} {3} {4:F2} MS/s/ch — block path (default).",
                            addr, port, mask, width == 1 ? "int8" : "int16", rate / 1000000.0));
                    }
                    catch (Exception ex)
                    {
                        tcpError = ex;
                        Log.Warn("ENF2 live TCP EN2N not available (" + ex.Message + "); falling back to synthetic (no board needed).");
                        session = null;
                    }
                }
                if (session == null)
                {
                    // Even when TCP was explicitly requested, never refuse the Run — Report2 showed Run refused + 2.2s freeze when board actively refused.
                    // Log is enough; synthetic is the proven fallback that keeps the scope usable.
                    var descriptor = new FrameSessionDescriptorV2(request, 1, 0, 0, 0);
                    // Prebuilt periodic source — paces to requested rate, not per-sample work (M4)
                    ulong capacity = (ulong)segmentBytes / (uint)(enabledCount * width);
                    ulong desired = Math.Max(1UL, Math.Min(capacity, rate / 50));
                    uint frameSamples = (uint)(desired < (ulong)PacedPeriodicFrameSourceV2.Period
                        ? desired
                        : desired - (desired % (ulong)PacedPeriodicFrameSourceV2.Period));
                    if (frameSamples == 0) frameSamples = (uint)PacedPeriodicFrameSourceV2.Period;
                    // Report2.txt: rate*3 = 6M samples = 3s at 2 MS/s — then ingest stuck and ledger spams.
                    // Live scope must be effectively infinite, not 3 seconds. Phase 2 synthetic is bounded for tests;
                    // for the default Scope we use 1-year worth (rate*3600*24*365) so the UI never hits EOS during a session.
                    ulong infiniteSamples = rate * 3600UL * 24UL * 365UL;
                    if (infiniteSamples < rate * 3UL) infiniteSamples = ulong.MaxValue; // overflow guard
                    synth = new PacedPeriodicFrameSourceV2(infiniteSamples, frameSamples, width, rate, enabledCount);
                    session = RawAcquisitionSessionV2.FromSource(synth, descriptor, segments, segmentBytes, synth.Stop);
                    Log.Info(string.Format(System.Globalization.CultureInfo.InvariantCulture,
                        "ENF2 live: synthetic periodic {0} {1}ch @ {2:F2} MS/s/ch mask=0x{3:X} frame={4} samples — block path (default, no flag).",
                        width == 1 ? "int8" : "int16", enabledCount, rate / 1000000.0, mask, frameSamples));
                }

                // Wire reducer + display (M6 — per-channel parallel pyramid, AggressiveOptimization kernels)
                var descriptor2 = session.Descriptor;
                int samplesPerSegment = segmentBytes / (enabledCount * width);
                reduced = new RawReducedStoreV2(descriptor2, segments, segmentBytes, samplesPerSegment, enabledCount);
                var display = new RawReducedDisplayV2(mask, 800);
                var worker = session.AddConsumer(reduced, RawConsumerModeV2.Sequential);

                // Publish to window fields
                _enf2Session = session;
                _enf2Reduced = reduced;
                _enf2Display = display;
                _enf2ReducerWorker = worker;
                _enf2Synthetic = synth;
                _enf2Descriptor = descriptor2;
                _activeSampleRate = fs;
                _runRequestedHz = fs;
                // Mark provenance: ENF2 live is raw int, not aggregated (M2/M3)
                _runXferFamily = Enf.OcsFFT.Core.Signals.WireFamily.Raw;
                _runXferK = 1;

                // GPT BUG 5 FIX: run capacity probe off UI thread (was 800ms sync freeze per Report2: 818ms between ENF2 live and CAPACITY).
                var rateCopy = rate; var countCopy = enabledCount; var widthCopy = width; var segCopy = segmentBytes;
                System.Threading.Tasks.Task.Run(() =>
                {
                    try
                    {
                        long linkBytes = (long)(rateCopy * (ulong)countCopy * widthCopy);
                        var cap = RawCapacityBenchmarkV2.Run(segCopy, 400, widthCopy);
                        Log.Info(cap.Describe(linkBytes));
                    }
                    catch (Exception ex)
                    {
                        Log.Warn("ENF2 live capacity probe skipped: " + ex.Message);
                    }
                });

                // Display plumbing prepared — StartRolling will start session + timer + set _running
                // (kept here to avoid double-start if TryBuildSources is called from triggered path)
                _enf2LastLedgerTicks = System.Diagnostics.Stopwatch.GetTimestamp();
                _enf2LastLedgerData = 0;
                _enf2DisplayTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(34) };
                _enf2DisplayTimer.Tick += OnEnf2DisplayTick;
                // Not started yet; StartRolling starts it after TryBuildSources returns
                // Capacity + ledger will tick in the display timer (M13)

                Log.Info(string.Format(System.Globalization.CultureInfo.InvariantCulture,
                    "LEDGER ENF2 live ready: descriptor stream={0} seq={1} G={2} rate={3} mask=0x{4:X} width={5} — will start on Run.",
                    descriptor2.StreamId, descriptor2.FirstSequence, descriptor2.FirstSample, rate, mask, width));
                return true;
            }
            catch (Exception ex)
            {
                error = "ENF2 live start failed: " + ex.Message;
                Log.Warn(error);
                try { if (session != null) session.Dispose(); } catch { }
                try { if (reduced != null) reduced.Dispose(); } catch { }
                try { if (synth != null) synth.Dispose(); } catch { }
                return false;
            }
        }

        private void OnEnf2DisplayTick(object sender, EventArgs e)
        {
            var sess = _enf2Session;
            var reduced = _enf2Reduced;
            var display = _enf2Display;
            if (sess == null || reduced == null || display == null || _enf2Stopping) return;

            try
            {
                // GPT BUG 2 FIX: 800 was maxSamples (history), not pixels — truncated window to 0.8ms at 1MS/s.
                // Use 2M (max retention) so TryGetLatestWindow does not clip before TrySelect computes the real window.
                const int maxHistorySamples = 2000000;
                FrameV2 f; ulong firstSeq, earliest, liveEnd;
                if (!reduced.TryGetLatestWindow(maxHistorySamples, out f, out firstSeq, out earliest, out liveEnd))
                    return;

                ulong window = (ulong)Math.Max(2, Math.Min((long)(_rollingWindowSeconds * _activeSampleRate), 2000000));
                ulong offset = 0; // live edge

                ulong first, end;
                if (!RawHistoryWindowV2.TrySelect(earliest, liveEnd, offset, window, out first, out end))
                    return;

                bool ok = reduced.TryBuild(display, firstSeq, f.Sequence, first, end, 800);
                if (!ok) return;

                // Push to ScopeChart — same control legacy uses, now from V2 pyramid.
                // Derive lines from the actual ChannelMask (sparse masks like 0b101 map to [0,2]).
                uint mask = _enf2Descriptor.Request.ChannelMask;
                int n = 0; for (uint mm = mask; mm != 0; mm >>= 1) if ((mm & 1u) != 0) n++;
                int[] lines = new int[n];
                double[] slope = new double[n];
                double[] zero = new double[n];
                double[] div = new double[n];
                double[] pos = new double[n];
                var cal = Enf.OcsFFT.App.Services.BoardSession.ActiveCalibration;
                double vref = cal != null ? cal.EffectiveVrefVolts : 3.3;
                byte width = _enf2Descriptor.Request.BytesPerSample;
                // GPT BUG 3 FIX: add +32768 offset for 16-bit signed wire (see CalTable.ConvertSignedWireSample).
                // vRaw = ((code+32768)/65535)*vref;  v = vRaw*Gain+Offset. So slope = vref/65535*Gain, zero = 32768/65535*vref*Gain + Offset.
                // For int8: ((code+128)/255)*vref — use vref/255 with 128 offset.
                bool isInt8 = width == 1;
                double baseVoltsPerCode = isInt8 ? vref / 255.0 : vref / 65535.0;
                int p = 0;
                for (int ch = 0; ch < 32; ch++)
                {
                    if ((mask & (1u << ch)) == 0) continue;
                    lines[p] = ch;
                    var adc = cal != null ? cal.FindAdcByIndex(ch) : null;
                    double gain = adc != null ? adc.GainTrim * adc.ProbeTrim : 1.0;
                    double off = adc != null ? adc.OffsetVolts * adc.ProbeTrim : 0.0;
                    double offsetVolts = isInt8 ? (128.0 / 255.0 * vref * gain + off) : (32768.0 / 65535.0 * vref * gain + off);
                    slope[p] = baseVoltsPerCode * gain;
                    zero[p] = offsetVolts;
                    // Vertical knobs live: respect the front-panel V/div + position.
                    try { div[p] = VdivOf(ch); } catch { div[p] = 0.5; }
                    try { pos[p] = PositionOf(ch); } catch { pos[p] = 0; }
                    if (!(div[p] > 0) || double.IsNaN(div[p]) || double.IsInfinity(div[p])) div[p] = 0.5;
                    p++;
                }

                if (ScopeChart != null)
                {
                    // GPT BUG 6 FIX: do not force Visible every tick — that broke independent CH2 toggle.
                    // Visibility is set once at StartRolling via SyncChannelVisibility; here we only push data.
                    // But ensure lines that are checked are visible (in case user toggled during run, we honor it via _enable).
                    for (int vi = 0; vi < lines.Length; vi++)
                    {
                        bool shouldVisible = false;
                        try { shouldVisible = _enable[lines[vi]] != null && _enable[lines[vi]].IsChecked == true; } catch { shouldVisible = true; }
                        try { ScopeChart.SetLineVisible(lines[vi], shouldVisible); } catch { }
                    }
                    double sps = (double)f.RateDenominator / f.RateNumerator;
                    bool applied = ScopeChart.TryApplyRawDisplayFrame(display, lines, slope, zero, div, pos, first, 0, sps);
                    if (applied)
                    {
                        ScopeChart.SetXRange(0, (double)(end - first) * sps);
                    }
                    else
                    {
                        // Debug aid: this is the "هیچ جوره درست کار نمی کنه" case — log why the frame was rejected
                        Log.Warn(string.Format(System.Globalization.CultureInfo.InvariantCulture,
                            "ENF2 display rejected: lines=[{0}] first={1} end={2} sps={3} count={4}",
                            string.Join(",", lines), first, end, sps, display.Count));
                    }
                }

                // LEDGER observability (M13) — throttled to ~1 Hz, deduped (Report2.txt spam fix)
                RawLedgerSnapshotV2 ledger;
                if (sess.LiveLedger != null && sess.LiveLedger.TryRead(out ledger))
                {
                    long nowTicks = System.Diagnostics.Stopwatch.GetTimestamp();
                    long elapsedMs = (nowTicks - _enf2LastLedgerTicks) * 1000L / System.Diagnostics.Stopwatch.Frequency;
                    bool changed = ledger.Data != _enf2LastLedgerData;
                    // Log at most once per second, only when Data actually advanced; this prevents
                    // the 3000-line spam in Report2.txt where Data stuck at 6000000 and every tick logged.
                    if (changed && elapsedMs >= 1000)
                    {
                        _enf2LastLedgerTicks = nowTicks;
                        _enf2LastLedgerData = ledger.Data;
                        Log.Info(string.Format(System.Globalization.CultureInfo.InvariantCulture,
                            "LEDGER tick: ingested={0} gap={1} missingSeq={2} conserved={3} reducedFrames={4} evictions={5}",
                            ledger.Data, ledger.ImplicitGap + ledger.ExplicitGap, ledger.MissingSequences,
                            ledger.GridConserved ? "yes" : "NO", reduced.ReducedFrames, sess.Store.EvictedSegments));
                    }
                    else if (!changed && elapsedMs >= 5000)
                    {
                        // Heartbeat for stalls — once per 5s if stuck, not every 34 ms
                        _enf2LastLedgerTicks = nowTicks;
                        Log.Info(string.Format(System.Globalization.CultureInfo.InvariantCulture,
                            "LEDGER stall: ingested={0} gap={1} conserved={2} reducedFrames={3}",
                            ledger.Data, ledger.ImplicitGap + ledger.ExplicitGap,
                            ledger.GridConserved ? "yes" : "NO", reduced.ReducedFrames));
                    }
                }
            }
            catch (Exception ex)
            {
                Log.Warn("ENF2 display tick: " + ex.Message);
            }
        }

        private bool StopEnf2Live()
        {
            var sess = _enf2Session;
            if (sess == null) return false;
            _enf2Stopping = true;
            try { if (_enf2DisplayTimer != null) _enf2DisplayTimer.Stop(); } catch { }
            bool drained = false;
            string err = null;
            try
            {
                drained = sess.StopAndDrain(5000);
                if (!drained) sess.Abort(2000);
                sess.FinishRecorders();
            }
            catch (Exception ex) { err = ex.Message; }
            finally
            {
                try { sess.Dispose(); } catch (Exception ex) { if (err == null) err = ex.Message; }
                try { if (_enf2Reduced != null) _enf2Reduced.Dispose(); } catch { }
                try { if (_enf2Synthetic != null) _enf2Synthetic.Dispose(); } catch { }
                _enf2Session = null;
                _enf2Reduced = null;
                _enf2Display = null;
                _enf2ReducerWorker = null;
                _enf2Synthetic = null;
                _enf2DisplayTimer = null;
                _enf2Stopping = false;
                _running = false;
                ReportWorkbenchBusy();
                Log.Info(drained ? "ENF2 live stopped and drained." : "ENF2 live stopped (abort). " + (err ?? ""));
                if (_enf2DisplayTimer != null) _enf2DisplayTimer = null;
            }
            return true;
        }

        private bool HasEnf2LiveSession { get { return _enf2Session != null; } }
    }
}
