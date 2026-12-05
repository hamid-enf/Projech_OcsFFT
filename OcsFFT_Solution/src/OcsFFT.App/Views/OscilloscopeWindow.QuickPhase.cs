using System;
using System.Globalization;
using System.Threading.Tasks;
using System.Windows;
using Enf.OcsFFT.Core.Acquisition;
using Enf.OcsFFT.Core.Signals;

namespace Enf.OcsFFT.App.Views
{
    public partial class OscilloscopeWindow
    {
        // Presentation-only: never run the fit in the acquisition drain or
        // inside the UI's rendering/status formatting path.
        private bool _quickPhaseBusy;
        private int _quickPhaseEpoch;
        private double _quickPhaseX, _quickPhaseY;
        private bool _quickPhaseHasValue;
        // Only a completed device-indexed capture may turn two static
        // chart arrays into a physical phase pair. History, segmented
        // queues, AUTO and independently re-zeroed static mirrors do not.
        private bool _quickPhaseVerifiedWirePair;
        private bool _quickPhaseWasDynamic;
        private double[] _quickPhaseBuf1;
        private double[] _quickPhaseBuf2;
        private double[] _quickPhaseAltBuf1;
        private double[] _quickPhaseAltBuf2;
        private const int QuickPhaseMaxSamples = 65536;
        private const int QuickPhaseLowFreqMaxBlocks = 16384;

        internal static bool QuickPhaseCanPublish(int workerEpoch, int currentEpoch, bool held)
        {
            return workerEpoch == currentEpoch && !held;
        }

        /// <summary>A static triggered pair is measured on its retained
        /// OUTPUT grid (HighRes/Average can deliver fewer samples per
        /// second than the dial says). Only a rolling pair may use the
        /// live drain rate, which the mirror snapshot then re-checks
        /// against its own epoch.</summary>
        internal static double QuickPhaseFitRate(bool staticPair,
            double frozenRecordRate, double activeRate, double liveRate)
        {
            return staticPair
                ? RetainedTriggeredGridRate(frozenRecordRate, activeRate)
                : liveRate;
        }

        internal static bool QuickPhaseStaticGridAligned(int length1, int length2,
            int pre1, int pre2, int drawnStart1, int drawnStart2)
        {
            // A stopped zoom can cut two equally long slices at different
            // offsets. Equal length alone is not a common physical grid.
            return length1 >= 2 && length1 == length2
                && pre1 - (long)drawnStart1 == pre2 - (long)drawnStart2;
        }

        internal static void ResolveQuickPhasePair(int order, out int chA, out int chB, out string pairLabel)
        {
            // 3ch 2026-11-27: order 0:CH1-CH2 1:CH2-CH1 2:CH3-CH1 3:CH1-CH3 4:CH2-CH3 5:CH3-CH2
            switch (order)
            {
                case 1: chA = 1; chB = 0; pairLabel = "CH2\u2212CH1"; break;
                case 2: chA = 2; chB = 0; pairLabel = "CH3\u2212CH1"; break;
                case 3: chA = 0; chB = 2; pairLabel = "CH1\u2212CH3"; break;
                case 4: chA = 1; chB = 2; pairLabel = "CH2\u2212CH3"; break;
                case 5: chA = 2; chB = 1; pairLabel = "CH3\u2212CH2"; break;
                default: chA = 0; chB = 1; pairLabel = "CH1\u2212CH2"; break;
            }
        }

        private bool IsQuickPhaseChannelEnabled(int ch)
        {
            if (_enable != null && ch >= 0 && ch < _enable.Length && _enable[ch] != null)
                return _enable[ch].IsChecked == true;
            if (ch == 0) return Ch1Enable != null && Ch1Enable.IsChecked == true;
            if (ch == 1) return Ch2Enable != null && Ch2Enable.IsChecked == true;
            if (ch == 2) return Ch3Enable != null && Ch3Enable.IsChecked == true;
            return false;
        }

        private double QuickPhaseFrequencyHint(int ch, double fs)
        {
            // When planar owns the row, a missing/refused snapshot must not
            // fall back to a stale legacy frequency hint.
            if (IsFastMetricsReadoutOwned())
            {
                PlanarMeasurementSnapshot snap;
                return TryGetFastMetricSnapshot(ch, out snap) && !snap.ConditionedWindowUnavailable
                    && snap.FrequencyHz > 0.0 ? snap.FrequencyHz : double.NaN;
            }
            return _measurements != null && ch >= 0 && ch < _measurements.Length && _measurements[ch] != null
                ? _measurements[ch].FrequencyHz(fs) : double.NaN;
        }

        private bool TrySnapshotDirectPlanarPhasePair(int chA, int chB, int requestedSamples,
            double f1Hint, double f2Hint,
            ref double[] bufA, ref double[] bufB, out int count, out double sampleRateHz,
            out bool usedLowFreqBoxcar)
        {
            count = 0;
            sampleRateHz = 0.0;
            usedLowFreqBoxcar = false;
            var session = _runPlanarShadow;
            if (!_runPlanarLive || _triggerMode || session == null || _runDevice == null
                || !session.IsForDevice(_runDevice)
                || _acquireMode != AcquireMode.Sample || _decimFactor != 1 || _sincFactor > 1
                || _runXferFamily != WireFamily.Raw
                || session.RejectedFrames != 0 || session.FaultCount != 0 || session.Store.IsFaulted
                || (_chanSkew != null && (chA >= _chanSkew.Length || chB >= _chanSkew.Length
                    || _chanSkew[chA] != 0.0 || _chanSkew[chB] != 0.0)))
                return false;
            int pA = session.GetPlaneForScopeChannel(chA);
            int pB = session.GetPlaneForScopeChannel(chB);
            if (pA < 0 || pB < 0 || _chanCfg == null
                || chA >= _chanCfg.Length || chB >= _chanCfg.Length
                || _chanCfg[chA] == null || _chanCfg[chB] == null)
                return false;
            var mapA = session.UpdateConditioningMap(pA, _chanCfg[chA]);
            var mapB = session.UpdateConditioningMap(pB, _chanCfg[chB]);
            if (!mapA.IsValid || !mapB.IsValid) return false;

            for (int attempt = 0; attempt < PlanarDisplayFrameBuilder.MaxSnapshotRetries; attempt++)
            {
                var snap = session.Store.CaptureSnapshot();
                if (!snap.IsSeeded || snap.TimeAxis == null || !snap.TimeAxis.IsSeeded)
                    return false;
                long avail = snap.PublishedG - snap.FirstValidG;
                if (avail < 32) return false;
                TimeAxisBreak seg;
                if (!snap.TimeAxis.TryGetSegmentAt(snap.PublishedG - 1, out seg))
                    return false;
                long segAvail = snap.PublishedG - Math.Max(snap.FirstValidG, seg.StartIndex);
                if (segAvail < 32) return false;
                double rawRate = 1.0 / seg.SecondsPerSample;
                if (!(rawRate > 0.0) || double.IsInfinity(rawRate) || double.IsNaN(rawRate))
                    return false;

                // Low-frequency signals (e.g. 50/60 Hz mains) at multi-MS/s rates
                // fit fewer than ~2.5 cycles inside 65,536 raw samples. Coherently
                // block-average both channels over identical contiguous blocks
                // (zero differential phase shift, natural sinc anti-aliasing).
                double minHint = (f1Hint > 0.0 && f2Hint > 0.0) ? Math.Min(f1Hint, f2Hint)
                    : (f1Hint > 0.0 ? f1Hint : f2Hint);
                double maxHint = Math.Max(f1Hint > 0.0 ? f1Hint : 0.0, f2Hint > 0.0 ? f2Hint : 0.0);
                if (minHint > 0.0 && QuickPhaseMaxSamples / rawRate * minHint < 4.0)
                {
                    double minEffRate = Math.Max(4000.0, 64.0 * Math.Max(1.0, maxHint));
                    int decim = (int)Math.Floor(rawRate / minEffRate);
                    int maxFeasibleDecim = (int)Math.Min(256L, segAvail / 64L);
                    if (decim > maxFeasibleDecim) decim = maxFeasibleDecim;
                    if (decim >= 2)
                    {
                        int blocks = (int)Math.Min((long)QuickPhaseLowFreqMaxBlocks, segAvail / decim);
                        if (blocks >= 64)
                        {
                            if (bufA == null || bufA.Length < blocks) bufA = new double[blocks];
                            if (bufB == null || bufB.Length < blocks) bufB = new double[blocks];
                            int outBlocks;
                            double effRate;
                            if (session.Store.TrySnapshotSynchronizedBoxcarPairThrough(snap, pA, pB,
                                snap.PublishedG, decim, blocks, mapA, mapB, bufA, bufB,
                                out outBlocks, out effRate, true))
                            {
                                count = outBlocks;
                                sampleRateHz = effRate;
                                usedLowFreqBoxcar = true;
                                return true;
                            }
                            continue;
                        }
                    }
                }

                int cap = (int)Math.Min((long)requestedSamples, segAvail);
                if (cap < 32) return false;
                if (bufA == null || bufA.Length < cap) bufA = new double[cap];
                if (bufB == null || bufB.Length < cap) bufB = new double[cap];
                int outCount;
                double outRate;
                if (session.Store.TrySnapshotSynchronizedPairThrough(snap, pA, pB,
                    snap.PublishedG, cap, cap, mapA, mapB, bufA, bufB,
                    out outCount, out outRate, true))
                {
                    count = outCount;
                    sampleRateHz = outRate;
                    usedLowFreqBoxcar = false;
                    return true;
                }
            }
            return false;
        }

        private void OnQuickPhaseSettingChanged(object sender, RoutedEventArgs e)
        {
            _quickPhaseEpoch++;
            _quickPhaseHasValue = false;
            int order = QuickPhaseOrder == null ? 0 : QuickPhaseOrder.SelectedIndex;
            int chA, chB;
            string pairLabel;
            ResolveQuickPhasePair(order, out chA, out chB, out pairLabel);
            if (QuickPhaseChip != null)
                QuickPhaseChip.Visibility = QuickPhaseCheck != null && QuickPhaseCheck.IsChecked == true
                    && IsQuickPhaseChannelEnabled(chA)
                    && IsQuickPhaseChannelEnabled(chB)
                    ? Visibility.Visible : Visibility.Collapsed;
            if (QuickPhaseText != null)
            {
                QuickPhaseText.Text = "\u0394\u03c6 " + pairLabel + " \u2014 (waiting for clean tone)";
                QuickPhaseText.ToolTip = null;
            }
            if (_uiReady) TickQuickPhase();
        }

        private void TickQuickPhase()
        {
            if (!_uiReady || QuickPhaseCheck == null || QuickPhaseText == null) return;
            int order = QuickPhaseOrder == null ? 0 : QuickPhaseOrder.SelectedIndex;
            int chA, chB;
            string pairLabel;
            ResolveQuickPhasePair(order, out chA, out chB, out pairLabel);
            if (QuickPhaseCheck.IsChecked != true
                || !IsQuickPhaseChannelEnabled(chA)
                || !IsQuickPhaseChannelEnabled(chB))
            {
                QuickPhaseChip.Visibility = Visibility.Collapsed;
                _quickPhaseEpoch++;
                _quickPhaseHasValue = false;
                return;
            }
            QuickPhaseChip.Visibility = Visibility.Visible;
            if (IsPlanarIngressReadoutStalled())
            {
                _quickPhaseEpoch++;
                _quickPhaseHasValue = false;
                QuickPhaseText.Text = "\u0394\u03c6 " + pairLabel + " \u2014 (acquisition stalled; last trace is stale)";
                QuickPhaseText.ToolTip = null;
                return;
            }
            if (_acquireMode == AcquireMode.PeakDetect || _acquireMode == AcquireMode.Envelope)
            {
                _quickPhaseEpoch++;
                _quickPhaseHasValue = false;
                QuickPhaseText.Text = "\u0394\u03c6 " + pairLabel + " \u2014 (extrema representation; use Sample/HighRes)";
                QuickPhaseText.ToolTip = null;
                return;
            }
            // Expert per-ADC timers use independent TIM6/TIM8/TIM3 even
            // though both channels carry a numeric sample counter. The
            // rolling mirror must not turn coincident integers into a
            // shared physical phase (triggered capture refuses them too).
            var board = _runDevice as Enf.OcsFFT.Transport.EnfDevice;
            if (_running && board != null && board.IndependentAdcTimers)
            {
                _quickPhaseEpoch++;
                _quickPhaseHasValue = false;
                QuickPhaseText.Text = "\u0394\u03c6 " + pairLabel + " \u2014 (Expert per-ADC timers have independent clocks)";
                QuickPhaseText.ToolTip = null;
                return;
            }
            if (IsFastMetricsReadoutOwned())
            {
                PlanarMeasurementSnapshot phaseA, phaseB;
                if (!TryGetFastMetricSnapshot(chA, out phaseA) || phaseA.ConditionedWindowUnavailable
                    || !TryGetFastMetricSnapshot(chB, out phaseB) || phaseB.ConditionedWindowUnavailable)
                {
                    _quickPhaseEpoch++;
                    _quickPhaseHasValue = false;
                    QuickPhaseText.Text = "\u0394\u03c6 " + pairLabel + " \u2014 (planar measurement unavailable or discontinuous)";
                    QuickPhaseText.ToolTip = null;
                    return;
                }
            }
            // HOLD freezes the glass while new captures continue arriving.
            // Preserve its last displayed reading rather than fitting the
            // latest unseen _deepWindow behind the frozen trace.
            if (_displayHold) return;
            // An old, run-sticky absolute-index warning must not disable
            // relative phase forever. Both ADC channels in an ENF packet
            // share ONE grid index; the direct store / mirror pairs only
            // their actual common indices and the fitter refuses NaN seams.
            // Preserve the warning explicitly: this is local RELATIVE phase,
            // not a claim that the physical run had no missing samples.
            var planarSession = _runPlanarShadow;
            if (_runPlanarLive && planarSession != null
                && (planarSession.RejectedFrames != 0 || planarSession.FaultCount != 0 || planarSession.Store.IsFaulted))
            {
                _quickPhaseEpoch++;
                _quickPhaseHasValue = false;
                QuickPhaseText.Text = "\u0394\u03c6 " + pairLabel + " \u2014 (planar stream fault or incomplete ingress)";
                QuickPhaseText.ToolTip = null;
                return;
            }
            bool indexUncertain = _running && HasDeviceIndexIntegrityAnomaly();
            // AUTO free-run pulls its two source tails independently. Equal
            // array lengths cannot certify equal device indices; reporting
            // an angle here would disguise a queue delay as physical phase.
            if (_triggerMode && string.Equals(_lastTriggerStatus,
                "AUTO (free-run)", StringComparison.Ordinal))
            {
                _quickPhaseEpoch++; // invalidate an in-flight pre-AUTO fit
                _quickPhaseHasValue = false;
                QuickPhaseText.Text = "\u0394\u03c6 " + pairLabel + " \u2014 (AUTO sweep has no verified paired index)";
                QuickPhaseText.ToolTip = null;
                return;
            }
            // An untriggered tail has the same independent-tail ambiguity
            // as AUTO, even if both arrays happened to have equal lengths.
            if (_triggerMode && _lastTriggerStatus.StartsWith("NO TRIGGER", StringComparison.Ordinal))
            {
                _quickPhaseEpoch++;
                _quickPhaseHasValue = false;
                QuickPhaseText.Text = "\u0394\u03c6 " + pairLabel + " \u2014 (untriggered tails have no verified paired index)";
                QuickPhaseText.ToolTip = null;
                return;
            }
            // Stop/hold can redraw each rolling tail with SetLineData,
            // replacing the original indexed mirror with two independently
            // re-zeroed static mirrors. Do not mistake that for wire sync.
            if (!_running && !_triggerMode)
            {
                _quickPhaseEpoch++;
                _quickPhaseHasValue = false;
                QuickPhaseText.Text = "\u0394\u03c6 " + pairLabel + " \u2014 (frozen rolling tails have no verified paired index)";
                QuickPhaseText.ToolTip = null;
                return;
            }
            if (_triggerMode && !_quickPhaseVerifiedWirePair)
            {
                _quickPhaseEpoch++;
                _quickPhaseHasValue = false;
                QuickPhaseText.Text = "\u0394\u03c6 " + pairLabel + " \u2014 (no verified paired device index for this window)";
                QuickPhaseText.ToolTip = null;
                return;
            }
            if (_quickPhaseBusy) return;
            bool staticPair = _triggerMode && _deepWindow != null
                && chA < _deepWindow.Length && chB < _deepWindow.Length
                && _deepWindow[chA] != null && _deepWindow[chB] != null
                && _frozenPre != null && chA < _frozenPre.Length && chB < _frozenPre.Length
                && _frozenDrawnStart != null && chA < _frozenDrawnStart.Length && chB < _frozenDrawnStart.Length
                && QuickPhaseStaticGridAligned(_deepWindow[chA].Length, _deepWindow[chB].Length,
                    _frozenPre[chA], _frozenPre[chB], _frozenDrawnStart[chA], _frozenDrawnStart[chB]);
            if (_triggerMode && !staticPair)
            {
                _quickPhaseHasValue = false;
                QuickPhaseText.Text = "\u0394\u03c6 " + pairLabel + " \u2014 (triggered channel slices have different sample grids)";
                QuickPhaseText.ToolTip = null;
                return;
            }
            // Only an actual triggered record is a static-pair candidate;
            // rolling tails never acquire pairing by having equal lengths.
            if (_running && !staticPair && (_sources == null || chA >= _sources.Length || chB >= _sources.Length
                || _sources[chA] == null || _sources[chB] == null))
            { QuickPhaseText.Text = "\u0394\u03c6 " + pairLabel + " \u2014 (two acquired channels required)"; return; }

            double fs = QuickPhaseFitRate(staticPair, _frozenRecordRateHz,
                _activeSampleRate, MeasurementRateHz());
            if (!(fs > 0) || double.IsNaN(fs) || double.IsInfinity(fs)) return;
            double f1 = QuickPhaseFrequencyHint(chA, fs);
            double f2 = QuickPhaseFrequencyHint(chB, fs);
            int phaseSamples = ScopePhaseDifference.SnapshotSamples(fs, f1, f2, QuickPhaseMaxSamples);

            double[] firstBuf, secondBuf;
            int pairCount = 0;
            bool usedBoxcar = false;
            if (staticPair)
            {
                int n = Math.Min(phaseSamples, Math.Min(_deepWindow[chA].Length, _deepWindow[chB].Length));
                if (_quickPhaseBuf1 == null || _quickPhaseBuf1.Length < n) _quickPhaseBuf1 = new double[n];
                if (_quickPhaseBuf2 == null || _quickPhaseBuf2.Length < n) _quickPhaseBuf2 = new double[n];
                Array.Copy(_deepWindow[chA], _deepWindow[chA].Length - n, _quickPhaseBuf1, 0, n);
                Array.Copy(_deepWindow[chB], _deepWindow[chB].Length - n, _quickPhaseBuf2, 0, n);
                firstBuf = _quickPhaseBuf1;
                secondBuf = _quickPhaseBuf2;
                pairCount = n;
            }
            else
            {
                double pairRate = 0.0;
                bool directOk = TrySnapshotDirectPlanarPhasePair(chA, chB, phaseSamples, f1, f2,
                    ref _quickPhaseBuf1, ref _quickPhaseBuf2, out pairCount, out pairRate, out usedBoxcar);
                if (directOk)
                {
                    firstBuf = _quickPhaseBuf1;
                    secondBuf = _quickPhaseBuf2;
                    if (Math.Abs(pairRate - fs) > fs * 1e-6 && !usedBoxcar)
                    {
                        int olderCount;
                        double olderRate;
                        bool olderBoxcar;
                        if (TrySnapshotDirectPlanarPhasePair(chA, chB, QuickPhaseMaxSamples,
                            double.NaN, double.NaN, ref _quickPhaseAltBuf1, ref _quickPhaseAltBuf2,
                            out olderCount, out olderRate, out olderBoxcar))
                        {
                            firstBuf = _quickPhaseAltBuf1;
                            secondBuf = _quickPhaseAltBuf2;
                            pairCount = olderCount;
                            pairRate = olderRate;
                        }
                        f1 = f2 = double.NaN;
                    }
                    fs = pairRate;
                }
                else
                {
                    if (IsFastMetricsReadoutActive() && _acquireMode == AcquireMode.Sample
                        && _decimFactor == 1 && _sincFactor <= 1)
                    {
                        _quickPhaseEpoch++;
                        _quickPhaseHasValue = false;
                        QuickPhaseText.Text = "\u0394\u03c6 " + pairLabel + " \u2014 (no verified planar pair)";
                        return;
                    }
                    if (!ScopeChart.TrySnapshotPhasePair(chA, chB, phaseSamples,
                        phaseSamples, ref _quickPhaseBuf1, ref _quickPhaseBuf2, out pairCount, out pairRate))
                    {
                        QuickPhaseText.Text = "\u0394\u03c6 " + pairLabel + " \u2014 (no aligned sample grid/rate epoch)";
                        _quickPhaseHasValue = false;
                        return;
                    }
                    firstBuf = _quickPhaseBuf1;
                    secondBuf = _quickPhaseBuf2;
                    if (Math.Abs(pairRate - fs) > fs * 1e-6)
                    {
                        int olderCount;
                        double olderRate;
                        if (ScopeChart.TrySnapshotPhasePair(chA, chB, QuickPhaseMaxSamples,
                            QuickPhaseMaxSamples, ref _quickPhaseAltBuf1, ref _quickPhaseAltBuf2,
                            out olderCount, out olderRate))
                        {
                            firstBuf = _quickPhaseAltBuf1;
                            secondBuf = _quickPhaseAltBuf2;
                            pairCount = olderCount;
                            pairRate = olderRate;
                        }
                        f1 = f2 = double.NaN;
                    }
                    fs = pairRate;
                }
            }

            int epoch = _quickPhaseEpoch;
            int fitChA = chA;
            int fitChB = chB;
            string fitPairLabel = pairLabel;
            _quickPhaseBusy = true;
            Task.Run(() =>
            {
                ScopePhaseDifference.Result result;
                try { result = ScopePhaseDifference.EstimateAuto(firstBuf, secondBuf, pairCount, fs, f1, f2); }
                catch (Exception ex) { result = new ScopePhaseDifference.Result { Reason = ex.GetType().Name }; }
                Dispatcher.BeginInvoke(new Action(() =>
                {
                    _quickPhaseBusy = false;
                    var postSession = _runPlanarShadow;
                    if (_runPlanarLive && postSession != null
                        && (postSession.RejectedFrames != 0 || postSession.FaultCount != 0 || postSession.Store.IsFaulted))
                    {
                        _quickPhaseHasValue = false;
                        QuickPhaseText.Text = "\u0394\u03c6 " + fitPairLabel + " \u2014 (planar stream fault or incomplete ingress)";
                        QuickPhaseText.ToolTip = null;
                        return;
                    }
                    if (!QuickPhaseCanPublish(epoch, _quickPhaseEpoch, _displayHold)
                        || QuickPhaseCheck.IsChecked != true
                        || !IsQuickPhaseChannelEnabled(fitChA)
                        || !IsQuickPhaseChannelEnabled(fitChB)) return;
                    if (!result.Valid)
                    {
                        _quickPhaseHasValue = false; // never display a stale plausible angle
                        // R697: a REFUSED reading that is nonetheless MOVING is
                        // not the same fact as "no phase available". The engine
                        // now says which (IsDynamic + PhaseDriftDegrees), so the
                        // badge stops presenting a rotating pair as a steady
                        // number and stops smoothing the previous angle through
                        // it -- and the reader is told the angle is moving, in
                        // degrees across the window, rather than being shown a
                        // bare refusal that hides the measurement.
                        if (result.IsDynamic)
                        {
                            _quickPhaseWasDynamic = true;
                            QuickPhaseText.Text = "\u0394\u03c6 " + fitPairLabel + " \u2014 moving"
                                + "  (\u0394=" + result.PhaseDriftDegrees.ToString("0.0", CultureInfo.InvariantCulture)
                                + "\u00b0 across the window)"
                                + "\n" + result.Reason;
                            QuickPhaseText.ToolTip = "The relative phase ROTATED across this window by the "
                                + "amount shown, so no single standing angle describes it. Nothing is smoothed "
                                + "and no previous angle is carried over. A frequency difference below about "
                                + "3 Hz is NOT resolvable in one window: a slow beat is never sold here as a "
                                + "constant phase, nor as a measured \u0394f.";
                            return;
                        }
                        QuickPhaseText.Text = "\u0394\u03c6 " + fitPairLabel + " \u2014 (" + result.Reason + ")";
                        QuickPhaseText.ToolTip = null;
                        return;
                    }
                    double angle = result.Degrees * Math.PI / 180.0;
                    string chNameA = "CH" + (fitChA + 1);
                    string chNameB = "CH" + (fitChB + 1);
                    string sourceTag = usedBoxcar ? " · decimated" : "";
                    if (result.IsDynamic)
                    {
                        // Different tones: a moving angle is a property of
                        // a TIME, not an EMA over old windows. No smoothing
                        // that would shift its stated midpoint or disguise
                        // the physical ±180° wraps of the beat frequency.
                        _quickPhaseHasValue = false;
                        _quickPhaseWasDynamic = true;
                        double df = result.FirstFrequencyHz - result.SecondFrequencyHz;
                        QuickPhaseText.Text = "\u0394\u03c6 " + fitPairLabel + " @ window mid  "
                            + angle.ToString("+0.000;-0.000;0.000", CultureInfo.InvariantCulture) + " rad \u00b7 "
                            + (angle * 180.0 / Math.PI).ToString("+0.0;-0.0;0.0", CultureInfo.InvariantCulture) + "\u00b0"
                            + "\n\u0394f " + df.ToString("+0.###;-0.###;0", CultureInfo.InvariantCulture)
                            + " Hz \u00b7 phase moves " + (360.0 * df).ToString("+0.##;-0.##;0", CultureInfo.InvariantCulture) + " \u00b0/s"
                            + sourceTag
                            + (indexUncertain ? " \u00b7 index uncertain" : "");
                        QuickPhaseText.ToolTip = "TWO different periodic tones fitted on one aligned sample grid. "
                            + "The displayed phase is at the CENTER of the newest clean paired window ("
                            + (1000.0 * result.WindowSeconds).ToString("0.###", CultureInfo.InvariantCulture)
                            + " ms wide), not at wall-clock 'now'. " + chNameA + " "
                            + result.FirstFrequencyHz.ToString("0.###", CultureInfo.InvariantCulture)
                            + " Hz; " + chNameB + " " + result.SecondFrequencyHz.ToString("0.###", CultureInfo.InvariantCulture)
                            + " Hz. Principal phase wraps at \u00b1180\u00b0 as the beat evolves; no static phase exists. "
                            + "Positive \u0394f means " + chNameA + " advances. Visual X-position/deskew not applied. "
                            + (usedBoxcar ? "Coherent symmetric boxcar average applied for low-frequency resolution without differential phase shift. " : "")
                            + (indexUncertain ? "Absolute sample index uncertain in this run; only the local paired relative phase is measured." : "");
                        return;
                    }
                    if (!_quickPhaseHasValue || _quickPhaseWasDynamic)
                    { _quickPhaseX = Math.Cos(angle); _quickPhaseY = Math.Sin(angle); _quickPhaseHasValue = true; }
                    else
                    {
                        // Smooth only a window-stationary phase, on the
                        // unit circle: +179° and -179° are neighbors.
                        _quickPhaseX = 0.65 * _quickPhaseX + 0.35 * Math.Cos(angle);
                        _quickPhaseY = 0.65 * _quickPhaseY + 0.35 * Math.Sin(angle);
                    }
                    _quickPhaseWasDynamic = false;
                    double radians = Math.Atan2(_quickPhaseY, _quickPhaseX);
                    QuickPhaseText.Text = "\u0394\u03c6 " + fitPairLabel + " (steady in window)  "
                        + (radians * 180.0 / Math.PI).ToString("+0.0;-0.0;0.0", CultureInfo.InvariantCulture)
                        + "\u00b0  \u00b7  " + radians.ToString("+0.000;-0.000;0.000", CultureInfo.InvariantCulture) + " rad"
                        + sourceTag
                        + (indexUncertain ? " \u00b7 index uncertain" : "");
                    QuickPhaseText.ToolTip = "Shared-frequency fundamental fit (" + chNameA + " \u2212 " + chNameB + ") on aligned sample-grid points, "
                        + "wrapped \u00b1180\u00b0. Tone "
                        + result.FrequencyHz.ToString("0.##", CultureInfo.InvariantCulture)
                        + " Hz. Steady within the measured window, not a proof of indefinite frequency lock. "
                        + "Positive: " + chNameA + " leads " + chNameB + ". Visual X-position/deskew not applied. "
                        + (usedBoxcar ? "Coherent symmetric boxcar average applied for low-frequency resolution without differential phase shift. " : "")
                        + (indexUncertain ? "Absolute sample index uncertain in this run; only the local paired relative phase is measured." : "");
                }));
            });
        }
    }
}
