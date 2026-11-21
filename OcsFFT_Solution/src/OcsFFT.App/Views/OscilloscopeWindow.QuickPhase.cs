using System;
using System.Globalization;
using System.Threading.Tasks;
using System.Windows;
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
        private const int QuickPhaseMaxSamples = 65536;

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
            if (_running && HasDeviceIndexIntegrityAnomaly())
            {
                _quickPhaseEpoch++;
                _quickPhaseHasValue = false;
                QuickPhaseText.Text = "Δφ — (sample index uncertain)";
                return;
            }
            if (_quickPhaseBusy) return;
            if (!_running && (_deepWindow == null || _deepWindow.Length < 2
                || _deepWindow[0] == null || _deepWindow[1] == null))
            { QuickPhaseText.Text = "Δφ — (no paired record)"; return; }
            bool staticPair = _deepWindow != null && _deepWindow.Length >= 2
                && _deepWindow[0] != null && _deepWindow[1] != null
                && _deepWindow[0].Length == _deepWindow[1].Length;
            if (!staticPair && (_sources[0] == null || _sources[1] == null))
            { QuickPhaseText.Text = "Δφ — (two acquired channels required)"; return; }
            double fs = MeasurementRateHz();
            if (!(fs > 0) || double.IsNaN(fs) || double.IsInfinity(fs)) return;
            double f1 = _measurements[0].FrequencyHz(fs);
            double f2 = _measurements[1].FrequencyHz(fs);
            if (!(f1 > 0) && !(f2 > 0))
            { QuickPhaseText.Text = "Δφ — (waiting for frequency)"; _quickPhaseHasValue = false; return; }
            // These are edge-counter HINTS, not independent proof that the
            // paired waveforms have unequal fundamentals. One counter can
            // double-count noise or harmonics. Try each hint against the
            // same real paired samples and require a coherent common fit.
            double[] ch1, ch2;
            // The mirror's two locks give ONE common wire grid, not two
            // independently tail-aligned channel windows. Full-rate within
            // the cap: never alias a decimated phase measurement. NaN seams
            // are rejected by the fitter (no fabricated cross-gap samples).
            if (staticPair && (_triggerMode || !_running))
            {
                // Triggered/static windows were cut on the same capture
                // indices. Static chart lines may not expose a streaming
                // mirror; take only a bounded, equal-index tail instead.
                int n = Math.Min(QuickPhaseMaxSamples, _deepWindow[0].Length);
                ch1 = new double[n]; ch2 = new double[n];
                Array.Copy(_deepWindow[0], _deepWindow[0].Length - n, ch1, 0, n);
                Array.Copy(_deepWindow[1], _deepWindow[1].Length - n, ch2, 0, n);
            }
            else if (!ScopeChart.TrySnapshotXyPair(0, 1, QuickPhaseMaxSamples,
                QuickPhaseMaxSamples, out ch1, out ch2))
            {
                QuickPhaseText.Text = "Δφ — (no aligned sample grid)";
                _quickPhaseHasValue = false;
                return;
            }
            int epoch = _quickPhaseEpoch;
            int order = QuickPhaseOrder == null ? 0 : QuickPhaseOrder.SelectedIndex;
            _quickPhaseBusy = true;
            Task.Run(() =>
            {
                ScopePhaseDifference.Result result;
                try { result = ScopePhaseDifference.Estimate(ch1, ch2, fs, f1, f2); }
                catch (Exception ex) { result = new ScopePhaseDifference.Result { Reason = ex.GetType().Name }; }
                Dispatcher.BeginInvoke(new Action(() =>
                {
                    _quickPhaseBusy = false;
                    if (epoch != _quickPhaseEpoch || QuickPhaseCheck.IsChecked != true
                        || Ch1Enable.IsChecked != true || Ch2Enable.IsChecked != true) return;
                    if (!result.Valid)
                    {
                        _quickPhaseHasValue = false; // never display a stale plausible angle
                        QuickPhaseText.Text = "Δφ — (" + result.Reason + ")";
                        QuickPhaseText.ToolTip = null;
                        return;
                    }
                    double angle = (order == 1 ? -1 : 1) * result.Degrees * Math.PI / 180.0;
                    if (!_quickPhaseHasValue)
                    { _quickPhaseX = Math.Cos(angle); _quickPhaseY = Math.Sin(angle); _quickPhaseHasValue = true; }
                    else
                    {
                        // Smooth on the unit circle: +179° and -179° are
                        // neighbors, not a 358° jump. No stale hold on loss.
                        _quickPhaseX = 0.65 * _quickPhaseX + 0.35 * Math.Cos(angle);
                        _quickPhaseY = 0.65 * _quickPhaseY + 0.35 * Math.Sin(angle);
                    }
                    double radians = Math.Atan2(_quickPhaseY, _quickPhaseX);
                    QuickPhaseText.Text = "Δφ CH" + (order == 1 ? "2−CH1" : "1−CH2")
                        + "  " + (radians * 180.0 / Math.PI).ToString("+0.0;-0.0;0.0", CultureInfo.InvariantCulture)
                        + "°  ·  " + radians.ToString("+0.000;-0.000;0.000", CultureInfo.InvariantCulture) + " rad";
                    QuickPhaseText.ToolTip = "Common-frequency sine fit on aligned raw sample-grid points; "
                        + "phase(A) − phase(B), wrapped ±180°. Tone "
                        + result.FrequencyHz.ToString("0.##", CultureInfo.InvariantCulture)
                        + " Hz. Positive: first channel leads. Deskew and visual X-position are not applied. "
                        + "Not a phase reading for DC, broadband or unequal-frequency waveforms.";
                }));
            });
        }
    }
}
