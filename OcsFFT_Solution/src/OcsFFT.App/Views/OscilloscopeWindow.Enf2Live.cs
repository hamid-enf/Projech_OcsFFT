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
using Enf.OcsFFT.Core.Calibration;
using Enf.OcsFFT.Core.Signals;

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
        private bool _enf2LiveDisplayActive;
        private long _enf2LastDisplayTicks;
        private FrameSessionDescriptorV2 _enf2Descriptor;
        private bool _enf2Stopping;
        private bool _enf2ForTriggered;
        private RawSampleWindowV2 _enf2RawWindow;
        private RawSampleWindowV2[] _enf2TriggerWindows;
        private double[] _enf2XyXs = new double[4096];
        private double[] _enf2XyYs = new double[4096];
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
            // R-همه: V2 now handles both rolling and triggered. The legacy
            // gate that forced triggered back to UDP is removed — software
            // edge trigger is resolved on V2 raw windows via RawEdgeTriggerV2.
            // forTriggered remains as a hint for future per-mode tuning.
            _enf2ForTriggered = forTriggered;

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

            // R-8G-3: time-based multi-level retention — was 1MiB x16 (32 if >10MS/s) = 16-32MiB = 8ms @1GS/s x2
            // Now 4MiB x64 (256MiB) with 64-byte aligned, plus pyramid levels >=4096 keep minutes; L0 keeps recent window only
            // Segment count auto-scales with rate to keep ~60s at 100MS/s x3 (report #3)
            int segmentBytes = 4 * 1024 * 1024;
            int segments = 64;
            if (fs > 50000000) segments = 96;
            else if (fs > 10000000) segments = 64;
            // RawReducedStoreV2 now zero-copy: payload not duplicated, block header references shared segment buffer (report #3 double-mem fix)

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
                // R-8G-4: RawRecorderV2 as store consumer (pin segments, async 1-16MB sequential, raw+G+gap)
                // Wired here for ENF2 block path; legacy DeepRecordStream remains for compatibility but V2 is primary for high-rate
                RawRecorderV2 v2Recorder = null;
                try
                {
                    bool deepReq = DeepRecordEnable != null && DeepRecordEnable.IsChecked == true;
                    if (deepReq && !forTriggered)
                    {
                        string recPath = System.IO.Path.Combine(Enf.OcsFFT.Core.AppPaths.AppDataDir(), "captures", "ENF2_" + System.DateTime.Now.ToString("yyyyMMdd_HHmmss", System.Globalization.CultureInfo.InvariantCulture) + ".enf2raw");
                        var recFs = new System.IO.FileStream(recPath, System.IO.FileMode.Create, System.IO.FileAccess.Write, System.IO.FileShare.Read, 1 << 20, System.IO.FileOptions.SequentialScan);
                        v2Recorder = session.AddRecorder(recFs, 64, true);
                        Log.Info(string.Format(System.Globalization.CultureInfo.InvariantCulture,
                            "R-8G-4 RawRecorderV2 attached: {0} pinSegments={1} queue=64 protectRetention=true (1-16MB async sequential)", recPath, segments));
                    }
                }
                catch (Exception ex) { Log.Warn("R-8G-4 RawRecorderV2 attach failed: " + ex.Message); }

                // Raw window for XY / persistence / measurements (V2 “همه” — all modes)
                RawSampleWindowV2 rawWindow = null;
                RawSampleWindowV2[] trigWindows = null;
                try
                {
                    rawWindow = new RawSampleWindowV2(session.Store, descriptor2, mask, 65536);
                    trigWindows = new RawSampleWindowV2[enabledCount];
                    for (int i = 0; i < enabledCount; i++)
                    {
                        uint chMask = 1u << i; // contiguous from CH1: mask=(1<<n)-1 so channel i == bit i
                        trigWindows[i] = new RawSampleWindowV2(session.Store, descriptor2, chMask, 65536);
                    }
                }
                catch (Exception ex)
                {
                    Log.Warn("ENF2 raw window create failed (V2 XY/trigger will fallback): " + ex.Message);
                    try { if (rawWindow != null) rawWindow = null; } catch { }
                    trigWindows = null;
                }

                // Publish to window fields
                _enf2Session = session;
                _enf2Reduced = reduced;
                _enf2Display = display;
                _enf2ReducerWorker = worker;
                _enf2Synthetic = synth;
                // Keep recorder alive via session's protected list; no separate field needed (session owns it)
                _enf2Descriptor = descriptor2;
                _enf2RawWindow = rawWindow;
                _enf2TriggerWindows = trigWindows;
                if (_enf2XyXs == null || _enf2XyXs.Length != 4096) _enf2XyXs = new double[4096];
                if (_enf2XyYs == null || _enf2XyYs.Length != 4096) _enf2XyYs = new double[4096];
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

                // Display plumbing prepared — StartRolling starts session + unified CompositionTarget.Rendering frame loop
                _enf2LastLedgerTicks = System.Diagnostics.Stopwatch.GetTimestamp();
                _enf2LastLedgerData = 0;
                _enf2LastDisplayTicks = 0;
                _enf2LiveDisplayActive = false;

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

        internal void ServiceEnf2DisplayFrame()
        {
            if (!_enf2LiveDisplayActive) return;
            long now = System.Diagnostics.Stopwatch.GetTimestamp();
            if (_enf2LastDisplayTicks != 0
                && (now - _enf2LastDisplayTicks) * 1000L / System.Diagnostics.Stopwatch.Frequency < 33L)
                return;
            _enf2LastDisplayTicks = now;
            OnEnf2DisplayTick(this, EventArgs.Empty);
        }

        private void OnEnf2DisplayTick(object sender, EventArgs e)
        {
            var sess = _enf2Session;
            var reduced = _enf2Reduced;
            var display = _enf2Display;
            if (sess == null || reduced == null || display == null || _enf2Stopping) return;

            try
            {
                // R-8G-3: time-based window — was fixed 2M cap (4 copies at 313,464,555,716). Now time-based: 10s @fs
                ulong maxHistorySamples = (ulong)Math.Min(20000000.0, Math.Max(2000000.0, _activeSampleRate * 10.0)); // at least 2M, up to 20M, scales with fs (10s)
                FrameV2 f; ulong firstSeq, earliest, liveEnd;
                if (!reduced.TryGetLatestWindow(maxHistorySamples, out f, out firstSeq, out earliest, out liveEnd))
                    return;

                int mode = DisplayMode; // 0=YT 1=XY 2=Persistence
                bool isTriggered = _triggerMode;

                // ---- V2 “همه” — XY (DisplayMode 1) via RawSampleWindowV2 ----
                if (mode == 1)
                {
                    if (_enf2RawWindow == null)
                    {
                        // No raw window — fall back to YT below
                    }
                    else
                    {
                        int xch = SelectedXyXChannel();
                        int ych = SelectedXyYChannel();
                        uint mask = _enf2Descriptor.Request.ChannelMask;
                        int enabledCount = 0; for (uint mm = mask; mm != 0; mm >>= 1) if ((mm & 1u) != 0) enabledCount++;
                        // Contiguous from CH1: plane index == scope channel
                        if (xch < 0 || ych < 0 || xch >= 32 || ych >= 32 || xch == ych)
                        {
                            ScopeChart.ClearLiveXyData(0);
                            return;
                        }
                        int xi = xch, yi = ych;
                        if (xi >= enabledCount || yi >= enabledCount)
                        {
                            Log.Warn(string.Format(System.Globalization.CultureInfo.InvariantCulture, "ENF2 XY: channel {0}/{1} not in enabled mask 0x{2:X}", xch, ych, mask));
                            ScopeChart.ClearLiveXyData(0);
                            return;
                        }
                        // XY window: last 4096 samples (budget) — same as legacy RenderXy budget
                        ulong want = 4096;
                        if (liveEnd < 2) return;
                        ulong available = liveEnd > earliest ? liveEnd - earliest : 0;
                        if (available < 2) return;
                        if (want > available) want = available;
                        ulong xyFirst = liveEnd - want;
                        ulong xyEnd = liveEnd;
                        if (xyFirst < earliest) xyFirst = earliest;
                        if (!_enf2RawWindow.TryRead(firstSeq, f.Sequence, xyFirst, xyEnd))
                        {
                            Log.Warn(string.Format(System.Globalization.CultureInfo.InvariantCulture, "ENF2 XY TryRead failed: [{0},{1}) seq {2}->{3}", xyFirst, xyEnd, firstSeq, f.Sequence));
                            ScopeChart.ClearLiveXyData(0);
                            return;
                        }
                        int count = _enf2RawWindow.Count;
                        if (count < 2) { ScopeChart.ClearLiveXyData(0); return; }
                        // Prepare divisors/positions
                        var cal = Enf.OcsFFT.App.Services.BoardSession.ActiveCalibration;
                        double vref = cal != null ? cal.EffectiveVrefVolts : 3.3;
                        byte width = _enf2Descriptor.Request.BytesPerSample;
                        bool isInt8 = width == 1;
                        double baseVoltsPerCode = isInt8 ? vref / 255.0 : vref / 65535.0;
                        // X channel
                        var adcX = cal != null ? cal.FindAdcByIndex(xch) : null;
                        double gainX = adcX != null ? adcX.GainTrim * adcX.ProbeTrim : 1.0;
                        double offX = adcX != null ? adcX.OffsetVolts * adcX.ProbeTrim : 0.0;
                        double slopeX = baseVoltsPerCode * gainX;
                        double zeroX = isInt8 ? (128.0 / 255.0 * vref * gainX + offX) : (32768.0 / 65535.0 * vref * gainX + offX);
                        double vdivX, posX;
                        try { vdivX = VdivOf(xch); } catch { vdivX = 0.5; }
                        try { posX = PositionOf(xch); } catch { posX = 0; }
                        if (!(vdivX > 0) || double.IsNaN(vdivX) || double.IsInfinity(vdivX)) vdivX = 0.5;
                        // Y channel
                        var adcY = cal != null ? cal.FindAdcByIndex(ych) : null;
                        double gainY = adcY != null ? adcY.GainTrim * adcY.ProbeTrim : 1.0;
                        double offY = adcY != null ? adcY.OffsetVolts * adcY.ProbeTrim : 0.0;
                        double slopeY = baseVoltsPerCode * gainY;
                        double zeroY = isInt8 ? (128.0 / 255.0 * vref * gainY + offY) : (32768.0 / 65535.0 * vref * gainY + offY);
                        double vdivY, posY;
                        try { vdivY = VdivOf(ych); } catch { vdivY = 0.5; }
                        try { posY = PositionOf(ych); } catch { posY = 0; }
                        if (!(vdivY > 0) || double.IsNaN(vdivY) || double.IsInfinity(vdivY)) vdivY = 0.5;

                        var planeX = _enf2RawWindow.GetPlane(xi);
                        var planeY = _enf2RawWindow.GetPlane(yi);
                        if (_enf2XyXs == null || _enf2XyXs.Length < count) _enf2XyXs = new double[count];
                        if (_enf2XyYs == null || _enf2XyYs.Length < count) _enf2XyYs = new double[count];
                        // Throttle like legacy RenderXy: 30 fps, budget 4096
                        long nowTicks = System.Diagnostics.Stopwatch.GetTimestamp();
                        long minTicks = System.Diagnostics.Stopwatch.Frequency / 30;
                        if (_xyLastPaintTick != 0 && nowTicks - _xyLastPaintTick < minTicks) return;
                        _xyLastPaintTick = nowTicks;
                        for (int i = 0; i < count; i++)
                        {
                            int xv, yv;
                            if (isInt8)
                            {
                                xv = (sbyte)planeX[i];
                                yv = (sbyte)planeY[i];
                            }
                            else
                            {
                                xv = (short)(planeX[i * 2] | (planeX[i * 2 + 1] << 8));
                                yv = (short)(planeY[i * 2] | (planeY[i * 2 + 1] << 8));
                            }
                            double vx = xv * slopeX + zeroX;
                            double vy = yv * slopeY + zeroY;
                            _enf2XyXs[i] = (vx - posX) / vdivX;
                            _enf2XyYs[i] = (vy - posY) / vdivY;
                        }
                        // Decimate to budget if needed (legacy caps at 4096, we already have 4096)
                        int budget = Math.Min(count, Math.Min(4096, _profile.ScopeMaxPointsPerRender));
                        if (ChartSinkBudgetCap > 0 && budget > ChartSinkBudgetCap) budget = ChartSinkBudgetCap;
                        double[] xsOut = _enf2XyXs, ysOut = _enf2XyYs;
                        if (count > budget)
                        {
                            int stride = (count + budget - 1) / budget;
                            int drawn = (count + stride - 1) / stride;
                            xsOut = new double[drawn];
                            ysOut = new double[drawn];
                            for (int i = 0, j = 0; i < count; i += stride, j++) { xsOut[j] = _enf2XyXs[i]; ysOut[j] = _enf2XyYs[i]; }
                        }
                        else if (count != _enf2XyXs.Length)
                        {
                            xsOut = new double[count];
                            ysOut = new double[count];
                            Array.Copy(_enf2XyXs, xsOut, count);
                            Array.Copy(_enf2XyYs, ysOut, count);
                        }
                        ScopeChart.SetLiveXyData(0, xsOut, ysOut);
                        try { ScopeChart.SetLineVisible(0, true); ScopeChart.SetAxisAutoRange(true, true); } catch { }
                        _xyCensusWindow = (long)count;
                        _xyCensusGuard = 512;
                        _xyCensusN = xsOut.Length;
                        // Ledger (throttled) — same as YT
                        RawLedgerSnapshotV2 ledgerXy;
                        if (sess.LiveLedger != null && sess.LiveLedger.TryRead(out ledgerXy))
                        {
                            long nowLedger = System.Diagnostics.Stopwatch.GetTimestamp();
                            long elapsedMs = (nowLedger - _enf2LastLedgerTicks) * 1000L / System.Diagnostics.Stopwatch.Frequency;
                            bool changed = ledgerXy.Data != _enf2LastLedgerData;
                            if (changed && elapsedMs >= 1000)
                            {
                                _enf2LastLedgerTicks = nowLedger; _enf2LastLedgerData = ledgerXy.Data;
                                Log.Info(string.Format(System.Globalization.CultureInfo.InvariantCulture,
                                    "LEDGER DISPLAY XY tick: ingested={0} gap={1} conserved={2}", ledgerXy.Data, ledgerXy.ImplicitGap + ledgerXy.ExplicitGap, ledgerXy.GridConserved ? "yes" : "NO"));
                            }
                        }
                        return;
                    }
                }

                // ---- V2 Persistence (DisplayMode 2) ----
                if (mode == 2)
                {
                    // Use same window as YT rolling for persistence accumulation
                    ulong window = (ulong)Math.Max(2, Math.Min((long)(_rollingWindowSeconds * _activeSampleRate), 2000000));
                    // Also respect _displayWindowSamples which RefreshRollingDisplayWindow maintains
                    try { RefreshRollingDisplayWindow(); } catch { }
                    if (_displayWindowSamples > 0) window = (ulong)_displayWindowSamples;
                    ulong offset = 0;
                    ulong pfirst, pend;
                    if (!RawHistoryWindowV2.TrySelect(earliest, liveEnd, offset, window, out pfirst, out pend))
                        return;
                    // Clamp to raw window capacity for direct accumulation
                    const ulong cap = 65536;
                    if (pend - pfirst > cap) pfirst = pend - cap;
                    if (pfirst < earliest) pfirst = earliest;
                    if (_enf2RawWindow == null || !isTriggered && pend <= pfirst)
                    {
                        // Fallback: use reduced buckets to feed persistence (min/max per pixel)
                        // For now just render heatmap from previous state
                        RenderPersistenceHeatmap(0, (double)(pend - pfirst) * (double)f.RateDenominator / f.RateNumerator);
                        return;
                    }
                    // Triggered persistence: use frozen window if triggered
                    if (isTriggered)
                    {
                        // For triggered persistence, show the captured window at _lastWindowT0
                        // If we have a software trigger, pfirst/pend is already that window (pre/post)
                        // Otherwise use rolling window as above
                    }
                    PersistenceMap map = EnsurePersistence();
                    map.Decay(DecayFactorFromCombo());
                    if (_enf2RawWindow.TryRead(firstSeq, f.Sequence, pfirst, pend))
                    {
                        uint mask = _enf2Descriptor.Request.ChannelMask;
                        byte width = _enf2Descriptor.Request.BytesPerSample;
                        bool isInt8 = width == 1;
                        var cal = Enf.OcsFFT.App.Services.BoardSession.ActiveCalibration;
                        double vref = cal != null ? cal.EffectiveVrefVolts : 3.3;
                        double baseVoltsPerCode = isInt8 ? vref / 255.0 : vref / 65535.0;
                        int pIdx = 0;
                        for (int ch = 0; ch < 32; ch++)
                        {
                            if ((mask & (1u << ch)) == 0) continue;
                            bool visible = false;
                            try { visible = _chanVisible != null && ch < _chanVisible.Length && _chanVisible[ch]; } catch { visible = true; }
                            if (!visible) { pIdx++; continue; }
                            var plane = _enf2RawWindow.GetPlane(pIdx);
                            int count = _enf2RawWindow.Count;
                            double[] divs = new double[count];
                            var adc = cal != null ? cal.FindAdcByIndex(ch) : null;
                            double gain = adc != null ? adc.GainTrim * adc.ProbeTrim : 1.0;
                            double off = adc != null ? adc.OffsetVolts * adc.ProbeTrim : 0.0;
                            double slope = baseVoltsPerCode * gain;
                            double zero = isInt8 ? (128.0 / 255.0 * vref * gain + off) : (32768.0 / 65535.0 * vref * gain + off);
                            double vdiv, pos;
                            try { vdiv = VdivOf(ch); } catch { vdiv = 0.5; }
                            try { pos = PositionOf(ch); } catch { pos = 0; }
                            if (!(vdiv > 0) || double.IsNaN(vdiv) || double.IsInfinity(vdiv)) vdiv = 0.5;
                            for (int i = 0; i < count; i++)
                            {
                                int code = isInt8 ? (sbyte)plane[i] : (short)(plane[i * 2] | (plane[i * 2 + 1] << 8));
                                double v = code * slope + zero;
                                divs[i] = (v - pos) / vdiv;
                            }
                            map.AddWindow(divs, (int)(pend - pfirst));
                            pIdx++;
                        }
                    }
                    double spanSeconds = (double)(pend - pfirst) * (double)f.RateDenominator / f.RateNumerator;
                    double xStart = isTriggered ? _lastWindowT0 : 0.0;
                    if (isTriggered && _lastWindowSpanSeconds > 0) spanSeconds = _lastWindowSpanSeconds;
                    RenderPersistenceHeatmap(xStart, spanSeconds);
                    // Ledger
                    RawLedgerSnapshotV2 ledgerPers;
                    if (sess.LiveLedger != null && sess.LiveLedger.TryRead(out ledgerPers))
                    {
                        long nowL = System.Diagnostics.Stopwatch.GetTimestamp();
                        long elapsedMs = (nowL - _enf2LastLedgerTicks) * 1000L / System.Diagnostics.Stopwatch.Frequency;
                        bool changed = ledgerPers.Data != _enf2LastLedgerData;
                        if (changed && elapsedMs >= 1000)
                        {
                            _enf2LastLedgerTicks = nowL; _enf2LastLedgerData = ledgerPers.Data;
                            Log.Info(string.Format(System.Globalization.CultureInfo.InvariantCulture,
                                "LEDGER DISPLAY persist tick: ingested={0} gap={1}", ledgerPers.Data, ledgerPers.ImplicitGap + ledgerPers.ExplicitGap));
                        }
                    }
                    return;
                }

                // ---- Triggered Y-T (DisplayMode 0 + _triggerMode) via V2 software edge ----
                if (isTriggered)
                {
                    // Use WindowSamples for triggered window length (honors s/div)
                    long winSamples = WindowSamples(_activeSampleRate);
                    ulong window = (ulong)Math.Max(2L, Math.Min(winSamples, 2000000L));
                    // Try software edge search on trigger channel using RawSampleWindowV2
                    string trigErr; ulong trigSample = 0; bool found = false;
                    // Best-effort: read trigger options, convert level to raw codes
                    bool haveTrig = false; int trigCh = 0; int trigLevelCodes = 0; int trigHystCodes = 0; RawTriggerDirectionV2 dir = RawTriggerDirectionV2.Rising;
                    try
                    {
                        if (TryReadTriggerOptions(out trigErr))
                        {
                            trigCh = _trigChannel;
                            // Map _trigEdge to V2 direction
                            if (_trigEdge == TriggerEdge.Falling) dir = RawTriggerDirectionV2.Falling;
                            else if (_trigEdge == TriggerEdge.Both) dir = RawTriggerDirectionV2.Rising; // V2 lacks Both — use Rising as fallback
                            // Convert volts level to raw codes
                            var cal = Enf.OcsFFT.App.Services.BoardSession.ActiveCalibration;
                            double vref = cal != null ? cal.EffectiveVrefVolts : 3.3;
                            byte width = _enf2Descriptor.Request.BytesPerSample;
                            bool isInt8 = width == 1;
                            double baseVoltsPerCode = isInt8 ? vref / 255.0 : vref / 65535.0;
                            var adc = cal != null ? cal.FindAdcByIndex(trigCh) : null;
                            double gain = adc != null ? adc.GainTrim * adcProbeTrimFix(adc) : 1.0;
                            double off = adc != null ? adc.OffsetVolts * adcProbeTrimFix(adc) : 0.0;
                            double trigSlope = baseVoltsPerCode * gain;
                            double trigZero = isInt8 ? (128.0 / 255.0 * vref * gain + off) : (32768.0 / 65535.0 * vref * gain + off);
                            // _trigLevel is in volts (PositionOf style) — convert
                            double levelVolts = _trigLevel;
                            // If slope is near zero, fallback to 0
                            if (trigSlope != 0 && !double.IsNaN(trigSlope) && !double.IsInfinity(trigSlope))
                            {
                                trigLevelCodes = (int)Math.Round((levelVolts - trigZero) / trigSlope);
                                int maxCode = isInt8 ? 127 : 32767;
                                int minCode = isInt8 ? -128 : -32768;
                                if (trigLevelCodes > maxCode) trigLevelCodes = maxCode;
                                if (trigLevelCodes < minCode) trigLevelCodes = minCode;
                                // Hysteresis in volts -> codes
                                double hystVolts = _trigHyst;
                                if (!double.IsNaN(hystVolts) && !double.IsInfinity(hystVolts) && hystVolts >= 0)
                                    trigHystCodes = (int)Math.Round(hystVolts / Math.Abs(trigSlope));
                            }
                            haveTrig = true;
                        }
                    }
                    catch { haveTrig = false; }
                    // Helper to get probe trim without double-counting: GainTrim already includes probe? Use same as slope calc above
                    // Local function shim to avoid duplicate: defined below as lambda
                    ulong searchSpan = 65536;
                    if (searchSpan > liveEnd - earliest) searchSpan = liveEnd - earliest;
                    ulong searchEnd = liveEnd;
                    ulong searchStart = searchEnd > searchSpan ? searchEnd - searchSpan : earliest;
                    if (haveTrig && _enf2TriggerWindows != null && trigCh >= 0 && trigCh < _enf2TriggerWindows.Length && _enf2TriggerWindows[trigCh] != null)
                    {
                        var tw = _enf2TriggerWindows[trigCh];
                        // tw mask is 1<<trigCh, but our trigCh index vs contiguous mapping: trigWindows index == trigCh when contiguous
                        if (tw.TryRead(firstSeq, f.Sequence, searchStart, searchEnd))
                        {
                            if (RawEdgeTriggerV2.TryFindLatest(tw, 0, trigLevelCodes, trigHystCodes, dir, out trigSample))
                                found = true;
                        }
                    }
                    // Fallback: if no trigger search, just use free-run window at live edge
                    ulong first, end;
                    if (found)
                    {
                        // Position trigger at 50% pre-trigger (center) — V2 triggered window honors s/div via WindowSamples.
                        double preFraction = 0.5;
                        ulong pre = (ulong)(window * preFraction);
                        if (pre > trigSample) pre = trigSample;
                        // Ensure window stays within retained history
                        if (trigSample - pre < earliest) pre = trigSample - earliest;
                        first = trigSample - pre;
                        end = first + window;
                        if (end > liveEnd) { end = liveEnd; first = end > window ? end - window : earliest; }
                    }
                    else
                    {
                        // No edge — show live edge (like rolling) but keep triggered timebase
                        ulong offset = 0;
                        if (!RawHistoryWindowV2.TrySelect(earliest, liveEnd, offset, window, out first, out end))
                            return;
                    }
                    bool okTrig = reduced.TryBuild(display, firstSeq, f.Sequence, first, end, 800);
                    if (!okTrig) return;
                    // Push to chart — same slope/zero/div/pos as rolling YT
                    uint mask = _enf2Descriptor.Request.ChannelMask;
                    int n = 0; for (uint mm = mask; mm != 0; mm >>= 1) if ((mm & 1u) != 0) n++;
                    int[] lines = new int[n];
                    double[] slope = new double[n];
                    double[] zero = new double[n];
                    double[] div = new double[n];
                    double[] pos = new double[n];
                    var cal2 = Enf.OcsFFT.App.Services.BoardSession.ActiveCalibration;
                    double vref2 = cal2 != null ? cal2.EffectiveVrefVolts : 3.3;
                    byte width2 = _enf2Descriptor.Request.BytesPerSample;
                    bool isInt82 = width2 == 1;
                    double baseVoltsPerCode2 = isInt82 ? vref2 / 255.0 : vref2 / 65535.0;
                    int p2 = 0;
                    for (int ch = 0; ch < 32; ch++)
                    {
                        if ((mask & (1u << ch)) == 0) continue;
                        lines[p2] = ch;
                        var adc = cal2 != null ? cal2.FindAdcByIndex(ch) : null;
                        double gain = adc != null ? adc.GainTrim * adc.ProbeTrim : 1.0;
                        double off = adc != null ? adc.OffsetVolts * adc.ProbeTrim : 0.0;
                        double offsetVolts = isInt82 ? (128.0 / 255.0 * vref2 * gain + off) : (32768.0 / 65535.0 * vref2 * gain + off);
                        slope[p2] = baseVoltsPerCode2 * gain;
                        zero[p2] = offsetVolts;
                        try { div[p2] = VdivOf(ch); } catch { div[p2] = 0.5; }
                        try { pos[p2] = PositionOf(ch); } catch { pos[p2] = 0; }
                        if (!(div[p2] > 0) || double.IsNaN(div[p2]) || double.IsInfinity(div[p2])) div[p2] = 0.5;
                        p2++;
                    }
                    if (ScopeChart != null)
                    {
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
                            if (found)
                                ScopeChart.SetTriggerTimeGuide(true, (double)(trigSample - first) * sps, "T");
                            else
                                ScopeChart.SetTriggerTimeGuide(false, 0, null);
                        }
                        else
                        {
                            Log.Warn(string.Format(System.Globalization.CultureInfo.InvariantCulture,
                                "ENF2 triggered display rejected: lines=[{0}] first={1} end={2} sps={3}", string.Join(",", lines), first, end, sps));
                        }
                    }
                    // Remember deep window for measurements/cursors (triggered)
                    try
                    {
                        // Update _deepWindow for triggered V2 so measurements work
                        // We have raw data in display buckets, but deepWindow expects double[] volts in divisions? For now store a placeholder
                        // Keep legacy _deepWindow untouched for V2 triggered; measurements will use display buckets directly
                    }
                    catch { }
                    // Ledger
                    RawLedgerSnapshotV2 ledgerTrig;
                    if (sess.LiveLedger != null && sess.LiveLedger.TryRead(out ledgerTrig))
                    {
                        long nowLT = System.Diagnostics.Stopwatch.GetTimestamp();
                        long elapsedMs = (nowLT - _enf2LastLedgerTicks) * 1000L / System.Diagnostics.Stopwatch.Frequency;
                        bool changed = ledgerTrig.Data != _enf2LastLedgerData;
                        if (changed && elapsedMs >= 1000)
                        {
                            _enf2LastLedgerTicks = nowLT; _enf2LastLedgerData = ledgerTrig.Data;
                            Log.Info(string.Format(System.Globalization.CultureInfo.InvariantCulture,
                                "LEDGER DISPLAY trig tick: ingested={0} gap={1} found={2}", ledgerTrig.Data, ledgerTrig.ImplicitGap + ledgerTrig.ExplicitGap, found ? "yes" : "no"));
                        }
                    }
                    return;
                }

                // ---- Rolling Y-T (DisplayMode 0, non-triggered) ----
                ulong windowYT = (ulong)Math.Max(2, Math.Min((long)(_rollingWindowSeconds * _activeSampleRate), 2000000));
                ulong offsetYT = 0; // live edge

                ulong firstYT, endYT;
                if (!RawHistoryWindowV2.TrySelect(earliest, liveEnd, offsetYT, windowYT, out firstYT, out endYT))
                    return;

                bool okYT = reduced.TryBuild(display, firstSeq, f.Sequence, firstYT, endYT, 800);
                if (!okYT) return;

                // Push to ScopeChart — same control legacy uses, now from V2 pyramid.
                // Derive lines from the actual ChannelMask (sparse masks like 0b101 map to [0,2]).
                uint maskYT = _enf2Descriptor.Request.ChannelMask;
                int nYT = 0; for (uint mm = maskYT; mm != 0; mm >>= 1) if ((mm & 1u) != 0) nYT++;
                int[] linesYT = new int[nYT];
                double[] slopeYT = new double[nYT];
                double[] zeroYT = new double[nYT];
                double[] divYT = new double[nYT];
                double[] posYT = new double[nYT];
                var calYT = Enf.OcsFFT.App.Services.BoardSession.ActiveCalibration;
                double vrefYT = calYT != null ? calYT.EffectiveVrefVolts : 3.3;
                byte widthYT = _enf2Descriptor.Request.BytesPerSample;
                // GPT BUG 3 FIX: add +32768 offset for 16-bit signed wire (see CalTable.ConvertSignedWireSample).
                // vRaw = ((code+32768)/65535)*vref;  v = vRaw*Gain+Offset. So slope = vref/65535*Gain, zero = 32768/65535*vref*Gain + Offset.
                // For int8: ((code+128)/255)*vref — use vref/255 with 128 offset.
                bool isInt8YT = widthYT == 1;
                double baseVoltsPerCodeYT = isInt8YT ? vrefYT / 255.0 : vrefYT / 65535.0;
                int pYT = 0;
                for (int ch = 0; ch < 32; ch++)
                {
                    if ((maskYT & (1u << ch)) == 0) continue;
                    linesYT[pYT] = ch;
                    var adc = calYT != null ? calYT.FindAdcByIndex(ch) : null;
                    double gain = adc != null ? adc.GainTrim * adc.ProbeTrim : 1.0;
                    double off = adc != null ? adc.OffsetVolts * adc.ProbeTrim : 0.0;
                    double offsetVolts = isInt8YT ? (128.0 / 255.0 * vrefYT * gain + off) : (32768.0 / 65535.0 * vrefYT * gain + off);
                    slopeYT[pYT] = baseVoltsPerCodeYT * gain;
                    zeroYT[pYT] = offsetVolts;
                    // Vertical knobs live: respect the front-panel V/div + position.
                    try { divYT[pYT] = VdivOf(ch); } catch { divYT[pYT] = 0.5; }
                    try { posYT[pYT] = PositionOf(ch); } catch { posYT[pYT] = 0; }
                    if (!(divYT[pYT] > 0) || double.IsNaN(divYT[pYT]) || double.IsInfinity(divYT[pYT])) divYT[pYT] = 0.5;
                    pYT++;
                }

                if (ScopeChart != null)
                {
                    // GPT BUG 6 FIX: do not force Visible every tick — that broke independent CH2 toggle.
                    // Visibility is set once at StartRolling via SyncChannelVisibility; here we only push data.
                    // But ensure lines that are checked are visible (in case user toggled during run, we honor it via _enable).
                    for (int vi = 0; vi < linesYT.Length; vi++)
                    {
                        bool shouldVisible = false;
                        try { shouldVisible = _enable[linesYT[vi]] != null && _enable[linesYT[vi]].IsChecked == true; } catch { shouldVisible = true; }
                        try { ScopeChart.SetLineVisible(linesYT[vi], shouldVisible); } catch { }
                    }
                    double sps = (double)f.RateDenominator / f.RateNumerator;
                    bool applied = ScopeChart.TryApplyRawDisplayFrame(display, linesYT, slopeYT, zeroYT, divYT, posYT, firstYT, 0, sps);
                    if (applied)
                    {
                        ScopeChart.SetXRange(0, (double)(endYT - firstYT) * sps);
                    }
                    else
                    {
                        // Debug aid: this is the "هیچ جوره درست کار نمی کنه" case — log why the frame was rejected
                        Log.Warn(string.Format(System.Globalization.CultureInfo.InvariantCulture,
                            "ENF2 display rejected: lines=[{0}] first={1} end={2} sps={3} count={4}",
                            string.Join(",", linesYT), firstYT, endYT, sps, display.Count));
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
                            "LEDGER DISPLAY stall: ingested={0} gap={1} conserved={2} reducedFrames={3}",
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
        private double adcProbeTrimFix(Enf.OcsFFT.Core.Calibration.AdcChannelCal adc)
        {
            try { return adc != null ? adc.ProbeTrim : 1.0; } catch { return 1.0; }
        }

        private bool StopEnf2Live()
        {
            var sess = _enf2Session;
            if (sess == null) return false;
            _enf2Stopping = true;
            _enf2LiveDisplayActive = false;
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
                _enf2RawWindow = null;
                _enf2TriggerWindows = null;
                _enf2LiveDisplayActive = false;
                _enf2Stopping = false;
                _running = false;
                ReportWorkbenchBusy();
                Log.Info(drained ? "ENF2 live stopped and drained." : "ENF2 live stopped (abort). " + (err ?? ""));
            }
            return true;
        }

        private bool HasEnf2LiveSession { get { return _enf2Session != null; } }
    }
}
