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

        private void OnQuickPhaseSettingChanged(object sender, RoutedEventArgs e)
        {
            _quickPhaseEpoch++;
            _quickPhaseHasValue = false;
            if (QuickPhaseChip != null)
                QuickPhaseChip.Visibility = QuickPhaseCheck != null && QuickPhaseCheck.IsChecked == true
                    && Ch1Enable != null && Ch1Enable.IsChecked == true
                    && Ch2Enable != null && Ch2Enable.IsChecked == true
                    ? Visibility.Visible : Visibility.Collapsed;
            if (QuickPhaseText != null)
            {
                QuickPhaseText.Text = "Δφ — (waiting for clean tone)";
                QuickPhaseText.ToolTip = null;
            }
        }

        private void TickQuickPhase()
        {
            if (!_uiReady || QuickPhaseCheck == null || QuickPhaseText == null) return;
            if (QuickPhaseCheck.IsChecked != true || Ch1Enable.IsChecked != true
                || Ch2Enable.IsChecked != true)
            {
                QuickPhaseChip.Visibility = Visibility.Collapsed;
                _quickPhaseEpoch++;
                _quickPhaseHasValue = false;
                return;
            }
            QuickPhaseChip.Visibility = Visibility.Visible;
            if (DisplayMode != 0)
            {
                _quickPhaseEpoch++;
                _quickPhaseHasValue = false;
                QuickPhaseText.Text = "Δφ — (Y-T sample grid required)";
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
                QuickPhaseText.Text = "Δφ — (Expert per-ADC timers have independent clocks)";
                QuickPhaseText.ToolTip = null;
                return;
            }
            // HOLD freezes the glass while new captures continue arriving.
            // Preserve its last displayed reading rather than fitting the
            // latest unseen _deepWindow behind the frozen trace.
            if (_displayHold) return;
            // An old, run-sticky absolute-index warning must not disable
            // relative phase forever. Both ADC channels in an ENF packet
            // share ONE grid index; the mirror snapshot below pairs only
            // their actual common indices and the fitter refuses NaN seams.
            // Preserve the warning explicitly: this is local RELATIVE phase,
            // not a claim that the physical run had no missing samples.
            bool indexUncertain = _running && HasDeviceIndexIntegrityAnomaly();
            // AUTO free-run pulls its two source tails independently. Equal
            // array lengths cannot certify equal device indices; reporting
            // an angle here would disguise a queue delay as physical phase.
            if (_triggerMode && string.Equals(_lastTriggerStatus,
                "AUTO (free-run)", StringComparison.Ordinal))
            {
                _quickPhaseEpoch++; // invalidate an in-flight pre-AUTO fit
                _quickPhaseHasValue = false;
                QuickPhaseText.Text = "Δφ — (AUTO sweep has no verified paired index)";
                QuickPhaseText.ToolTip = null;
                return;
            }
            // An untriggered tail has the same independent-tail ambiguity
            // as AUTO, even if both arrays happened to have equal lengths.
            if (_triggerMode && _lastTriggerStatus.StartsWith("NO TRIGGER", StringComparison.Ordinal))
            {
                _quickPhaseEpoch++;
                _quickPhaseHasValue = false;
                QuickPhaseText.Text = "Δφ — (untriggered tails have no verified paired index)";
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
                QuickPhaseText.Text = "Δφ — (frozen rolling tails have no verified paired index)";
                QuickPhaseText.ToolTip = null;
                return;
            }
            if (_runPlanarLive && HasDeviceIndexIntegrityAnomaly())
            {
                _quickPhaseEpoch++;
                _quickPhaseHasValue = false;
                QuickPhaseText.Text = "Δφ — (planar sample index estimated or ingress incomplete)";
                QuickPhaseText.ToolTip = null;
                return;
            }
            if (_triggerMode && !_quickPhaseVerifiedWirePair)
            {
                _quickPhaseEpoch++;
                _quickPhaseHasValue = false;
                QuickPhaseText.Text = "Δφ — (no verified paired device index for this window)";
                QuickPhaseText.ToolTip = null;
                return;
            }
            if (_quickPhaseBusy) return;
            bool staticPair = _triggerMode && _deepWindow != null && _deepWindow.Length >= 2
                && _deepWindow[0] != null && _deepWindow[1] != null
                && QuickPhaseStaticGridAligned(_deepWindow[0].Length, _deepWindow[1].Length,
                    _frozenPre[0], _frozenPre[1], _frozenDrawnStart[0], _frozenDrawnStart[1]);
            if (_triggerMode && !staticPair)
            {
                _quickPhaseHasValue = false;
                QuickPhaseText.Text = "Δφ — (triggered channel slices have different sample grids)";
                QuickPhaseText.ToolTip = null;
                return;
            }
            // Only an actual triggered record is a static-pair candidate;
            // rolling tails never acquire pairing by having equal lengths.
            if (_running && !staticPair && (_sources == null || _sources.Length < 2
                || _sources[0] == null || _sources[1] == null))
            { QuickPhaseText.Text = "Δφ — (two acquired channels required)"; return; }
            // A static triggered window lives on its OWN retained output
            // grid. MeasurementRateHz() deliberately follows the live drain
            // or the UI rate dial; after a HighRes/Average capture the dial
            // can say 6 MS/s while the retained pair really has half as many
            // samples per second, and feeding that to the sine fit would
            // mislabel the tone frequency and every phase derived from it.
            // The rolling branch below replaces this with the mirror's own
            // epoch rate, so only the static pair needs the record grid.
            double fs = QuickPhaseFitRate(staticPair, _frozenRecordRateHz,
                _activeSampleRate, MeasurementRateHz());
            if (!(fs > 0) || double.IsNaN(fs) || double.IsInfinity(fs)) return;
            double f1 = _measurements[0].FrequencyHz(fs);
            double f2 = _measurements[1].FrequencyHz(fs);
            if (_fastMetricsDrain && _fastMetricsFeed != null)
            {
                // Under OCSFFT_FAST_METRICS=1 the per-sample measurement
                // accumulators are bypassed; reuse the pyramid's frequency as a
                // search hint so QuickPhase sizes its snapshot to ~64 cycles
                // instead of falling back to 65536 samples + 2x 64k FFTs.
                // ScopePhaseDifference still verifies the tone on the exact
                // paired samples; the hint is never returned as a result.
                PlanarMeasurementSnapshot m0, m1;
                if (!(f1 > 0.0) && _fastMetricsFeed.TryGet(0, out m0) && m0.FrequencyHz > 0.0)
                    f1 = m0.FrequencyHz;
                if (!(f2 > 0.0) && _fastMetricsFeed.TryGet(1, out m1) && m1.FrequencyHz > 0.0)
                    f2 = m1.FrequencyHz;
            }
            int phaseSamples = ScopePhaseDifference.SnapshotSamples(fs, f1, f2, QuickPhaseMaxSamples);
            // These are edge-counter HINTS, not independent proof that the
            // paired waveforms have unequal fundamentals. When both are
            // absent the worker can seed each sine fit with a bounded Hann
            // FFT on the SAME paired samples; no FFT is run in the UI tick.
            // Neither a noisy counter nor a spectral peak alone is a phase.
            double[] ch1, ch2;
            int pairCount;
            // The mirror's two locks give ONE common wire grid, not two
            // independently tail-aligned channel windows. Full-rate within
            // the cap: never alias a decimated phase measurement. NaN seams
            // are rejected by the fitter (no fabricated cross-gap samples).
            if (staticPair)
            {
                // Triggered/static windows were cut on the same capture
                // indices. Static chart lines may not expose a streaming
                // mirror; take only a bounded, equal-index tail instead.
                int n = Math.Min(phaseSamples, _deepWindow[0].Length);
                if (_quickPhaseBuf1 == null || _quickPhaseBuf1.Length < n) _quickPhaseBuf1 = new double[n];
                if (_quickPhaseBuf2 == null || _quickPhaseBuf2.Length < n) _quickPhaseBuf2 = new double[n];
                Array.Copy(_deepWindow[0], _deepWindow[0].Length - n, _quickPhaseBuf1, 0, n);
                Array.Copy(_deepWindow[1], _deepWindow[1].Length - n, _quickPhaseBuf2, 0, n);
                ch1 = _quickPhaseBuf1;
                ch2 = _quickPhaseBuf2;
                pairCount = n;
            }
            else
            {
                double pairRate;
                if (!ScopeChart.TrySnapshotPhasePair(0, 1, phaseSamples,
                    phaseSamples, ref _quickPhaseBuf1, ref _quickPhaseBuf2, out pairCount, out pairRate))
                {
                    QuickPhaseText.Text = "Δφ — (no aligned sample grid/rate epoch)";
                    _quickPhaseHasValue = false;
                    return;
                }
                ch1 = _quickPhaseBuf1;
                ch2 = _quickPhaseBuf2;
                if (Math.Abs(pairRate - fs) > fs * 1e-6)
                {
                    // The counters describe NOW; if CH2 is behind a rate
                    // switch, those hints do not describe this older grid.
                    // Request enough old-rate samples for an FFT seed; a
                    // window shortened for the newer rate may hold fewer
                    // than 2.5 cycles at the older one.
                    int olderCount;
                    double olderRate;
                    if (ScopeChart.TrySnapshotPhasePair(0, 1, QuickPhaseMaxSamples,
                        QuickPhaseMaxSamples, ref _quickPhaseAltBuf1, ref _quickPhaseAltBuf2,
                        out olderCount, out olderRate))
                    {
                        ch1 = _quickPhaseAltBuf1;
                        ch2 = _quickPhaseAltBuf2;
                        pairCount = olderCount;
                        pairRate = olderRate;
                    }
                    f1 = f2 = double.NaN;
                }
                fs = pairRate;
            }
            int epoch = _quickPhaseEpoch;
            int order = QuickPhaseOrder == null ? 0 : QuickPhaseOrder.SelectedIndex;
            _quickPhaseBusy = true;
            Task.Run(() =>
            {
                ScopePhaseDifference.Result result;
                try { result = ScopePhaseDifference.EstimateAuto(ch1, ch2, pairCount, fs, f1, f2); }
                catch (Exception ex) { result = new ScopePhaseDifference.Result { Reason = ex.GetType().Name }; }
                Dispatcher.BeginInvoke(new Action(() =>
                {
                    _quickPhaseBusy = false;
                    if (_runPlanarLive && HasDeviceIndexIntegrityAnomaly())
                    {
                        _quickPhaseHasValue = false;
                        QuickPhaseText.Text = "Δφ — (planar sample index estimated or ingress incomplete)";
                        QuickPhaseText.ToolTip = null;
                        return;
                    }
                    if (!QuickPhaseCanPublish(epoch, _quickPhaseEpoch, _displayHold)
                        || QuickPhaseCheck.IsChecked != true
                        || Ch1Enable.IsChecked != true || Ch2Enable.IsChecked != true) return;
                    if (!result.Valid)
                    {
                        _quickPhaseHasValue = false; // never display a stale plausible angle
                        QuickPhaseText.Text = "Δφ — (" + result.Reason + ")";
                        QuickPhaseText.ToolTip = null;
                        return;
                    }
                    double angle = (order == 1 ? -1 : 1) * result.Degrees * Math.PI / 180.0;
                    // 3ch 2026-11-27: order 0:CH1-CH2 1:CH2-CH1 2:CH3-CH1 3:CH1-CH3 4:CH2-CH3 5:CH3-CH2
                    string pair = order==0?"1−CH2":order==1?"2−CH1":order==2?"3−CH1":order==3?"1−CH3":order==4?"2−CH3":"3−CH2";
                    if (result.IsDynamic)
                    {
                        // Different tones: a moving angle is a property of
                        // a TIME, not an EMA over old windows. No smoothing
                        // that would shift its stated midpoint or disguise
                        // the physical ±180° wraps of the beat frequency.
                        _quickPhaseHasValue = false;
                        _quickPhaseWasDynamic = true;
                        double df = (order == 1 ? -1 : 1)
                            * (result.FirstFrequencyHz - result.SecondFrequencyHz);
                        QuickPhaseText.Text = "Δφ " + pair + " @ window mid  "
                            + angle.ToString("+0.000;-0.000;0.000", CultureInfo.InvariantCulture) + " rad · "
                            + (angle * 180 / Math.PI).ToString("+0.0;-0.0;0.0", CultureInfo.InvariantCulture) + "°"
                            + "\nΔf " + df.ToString("+0.###;-0.###;0", CultureInfo.InvariantCulture)
                            + " Hz · phase moves " + (360 * df).ToString("+0.##;-0.##;0", CultureInfo.InvariantCulture) + " °/s"
                            + (indexUncertain ? " · index uncertain" : "");
                        QuickPhaseText.ToolTip = "TWO different narrowband tones fitted on one aligned sample grid. "
                            + "The displayed phase is at the CENTER of the newest clean paired window ("
                            + (1000 * result.WindowSeconds).ToString("0.###", CultureInfo.InvariantCulture)
                            + " ms wide), not at wall-clock 'now'. CH1 "
                            + result.FirstFrequencyHz.ToString("0.###", CultureInfo.InvariantCulture)
                            + " Hz; CH2 " + result.SecondFrequencyHz.ToString("0.###", CultureInfo.InvariantCulture)
                            + " Hz. Principal phase wraps at ±180° as the beat evolves; no static phase exists. "
                            + "Positive Δf means the selected first channel advances. Visual X-position/deskew not applied. "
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
                    QuickPhaseText.Text = "Δφ " + pair + " (steady in window)  "
                        + (radians * 180.0 / Math.PI).ToString("+0.0;-0.0;0.0", CultureInfo.InvariantCulture)
                        + "°  ·  " + radians.ToString("+0.000;-0.000;0.000", CultureInfo.InvariantCulture) + " rad"
                        + (indexUncertain ? " · index uncertain" : "");
                    QuickPhaseText.ToolTip = "Shared-frequency sine fit on aligned raw sample-grid points; "
                        + "phase(A) − phase(B), wrapped ±180°. Tone "
                        + result.FrequencyHz.ToString("0.##", CultureInfo.InvariantCulture)
                        + " Hz. Steady within the measured window, not a proof of indefinite frequency lock. "
                        + "Positive: first channel leads. Visual X-position/deskew not applied. "
                        + (indexUncertain ? "Absolute sample index uncertain in this run; only the local paired relative phase is measured." : "");
                }));
            });
        }
    }
}
