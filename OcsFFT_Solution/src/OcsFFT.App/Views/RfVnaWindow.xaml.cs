// =====================================================================
// ENF OcsFFT — App / Views / RfVnaWindow.xaml.cs
// ---------------------------------------------------------------------
// The window that drives a real measurement on the DAC/ADC board and
// shows what it got.
//
// EVERY BUTTON HERE CAN FAIL IN A WAY THE USER MUST SEE:
//   - the board is not connected;
//   - the series resistor was typed as 100 when it is 98.4;
//   - the standards were measured at different frequencies;
//   - the calibration cannot be certified because no check standard was
//     measured.
// Each of those is printed with its reason. Nothing is filled in.
//
// The window does NOT compute S-parameters itself: the capture goes to
// Core (RfVnaMeasurement) and the calibration to Core
// (RfVnaCalibrationSession). What lives here is wiring and wording,
// which is exactly the part that cannot be unit tested — so it is kept
// as thin as possible on purpose.
// =====================================================================
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;
using Enf.OcsFFT.App.Services;
using Enf.OcsFFT.App.Controls;
using Enf.OcsFFT.Core;
using Enf.OcsFFT.Core.Rf;
using Microsoft.Win32;
using IOPath = System.IO.Path;

namespace Enf.OcsFFT.App.Views
{
    public partial class RfVnaWindow : Window
    {
        private RfVnaCalibrationSession _cal = new RfVnaCalibrationSession();
        private RfVnaTransmissionCalibration _txCal = new RfVnaTransmissionCalibration();
        private VnaMeasurementResult _lastMeasurement;
        private VnaMeasurementResult _lastTransmission;
        private VnaMeasurementResult _lastReverseReflection;
        private VnaMeasurementResult _lastReverseTransmission;
        private SParameterSet _lastSet;
        private bool _boardSweepInProgress;

        // The 12-term two-port path. Separate from _cal (one-port reflection)
        // and _txCal (transmission only) because a 12-term calibration answers
        // a different question: all four S-parameters, both directions.
        private readonly System.Collections.Generic.List<VnaTwoPortCalPoint> _twoPortData
            = new System.Collections.Generic.List<VnaTwoPortCalPoint>();
        private RfVnaTwoPortCalibration _twoPortCal = new RfVnaTwoPortCalibration();
        // Removed (compiler CS0169 x2): _twoPortStep and _twoPortLast were declared
        // as "which standard the operator is on" and "the last capture" and were
        // never written or read. A field that promises state the window does not
        // keep is worse than no field: the README of this file says the two-port
        // step is tracked, and it was not.

        // Design versus measurement: the model a student exported, and the
        // comparison of it against what this board actually measured.
        private SParameterSet _modelSet;
        private VnaComparisonReport _comparison;

        public RfVnaWindow()
        {
            InitializeComponent();
            UpdateState();
            Append("Ready. This window measures with the board's DAC and both ADCs; "
                + "S11 comes from the series-resistor divider, S21 from an insertion path. "
                + "A travelling-wave S11 needs a coupler or bridge, which this board does not have.");
        }

        // ---------------------------------------------------------------
        // setup helpers
        // ---------------------------------------------------------------

        /// <summary>
        /// The sweep's frequency list, from the three boxes the user can set.
        ///
        /// <para>R690: this used to build a LINEAR axis inline, which is the
        /// same assumption the SCPI runner was making -- and on this bench it
        /// matters even more, because the board's usable span runs from tens of
        /// kilohertz to a few megahertz. A linear 1001-point sweep over four
        /// decades puts almost every point in the top decade. The list now comes
        /// from RfVnaSweepAxis, the one place that knows how a span is spaced,
        /// so the chart and the SCPI path cannot disagree about what was asked
        /// for.</para>
        /// </summary>
        private double[] ReadFrequencies()
        {
            double start = Parse("start frequency", StartBox.Text, 0.0);
            double stop = Parse("stop frequency", StopBox.Text, 0.0);
            int points = (int)Math.Round(Parse("point count", PointsBox.Text, 0.0));
            if (!(start > 0.0) || !(stop > 0.0))
                throw new InvalidOperationException("The start and stop frequencies must both be positive.");
            if (stop < start)
                throw new InvalidOperationException("The stop frequency is below the start frequency.");
            if (points < 1 || points > 10001)
                throw new InvalidOperationException("The point count must be between 1 and 10001.");

            VnaSweepAxis axis = RfVnaSweepAxis.Build(start, stop, points, ReadSpacing());
            return axis.FrequenciesHz;
        }

        /// <summary>
        /// Which spacing the user asked for. The 3-way selector carries a tag per
        /// item rather than a display string, so the mapping does not depend on
        /// how a label is worded -- a label is for reading, a tag is for code.
        /// </summary>
        private VnaSweepSpacing ReadSpacing()
        {
            if (SpacingCombo == null || SpacingCombo.SelectedItem == null) return VnaSweepSpacing.Linear;
            var item = SpacingCombo.SelectedItem as System.Windows.Controls.ComboBoxItem;
            string tag = item != null && item.Tag != null ? item.Tag.ToString() : "";
            if (string.Equals(tag, "log", StringComparison.OrdinalIgnoreCase)) return VnaSweepSpacing.Logarithmic;
            if (string.Equals(tag, "delay", StringComparison.OrdinalIgnoreCase)) return VnaSweepSpacing.ElectricalDelay;
            return VnaSweepSpacing.Linear;
        }

        private VnaSweepPlan BuildPlan(double[] freqs)
        {
            // The sample rates the board can actually run are the device's business;
            // this list mirrors the acquisition rates EnfDevice accepts and is the
            // only place this window states them.
            var limits = new VnaDeviceLimits
            {
                MaxFrequencyHz = double.PositiveInfinity,
                SampleRatesHz = new double[] { 48000.0, 96000.0, 192000.0, 480000.0, 1e6, 2e6, 3e6 },
                MaxSamplesPerCapture = 262144
            };
            // 16 averages is a starting point, not a physical law; the planner takes
            // the noise the caller states and the caller's cap.
            return RfVnaSweepPlanner.Plan(freqs, limits, 0.01, 0.001, 16);
        }

        private void UpdateState()
        {
            string state;
            switch (_cal.State)
            {
                case VnaCalState.Empty: state = "Calibration: empty"; break;
                case VnaCalState.Incomplete: state = "Calibration: incomplete (" + _cal.Count(VnaCalStandard.Open) + "/"
                    + _cal.Count(VnaCalStandard.Short) + "/" + _cal.Count(VnaCalStandard.Load) + " O/S/L, check: "
                    + _cal.CheckStandardCount + ")"; break;
                case VnaCalState.Solved: state = "Calibration: SOLVED, not certified (no check standard)"; break;
                case VnaCalState.Verified: state = "Calibration: VERIFIED against a check standard"; break;
                default: state = "Calibration: solved but NOT verified"; break;
            }
            if (_comparison != null)
                state += "   |   design: " + _comparison.OverlappingPoints + " point(s) compared"
                    + (_comparison.Comparable ? "" : " (NOT comparable)");
            if (_twoPortCal.IsSolved)
                state += "   |   12-term: " + _twoPortCal.Count + " point(s) solved, "
                    + (_twoPortCal.IsCertified ? "certified" : "NOT certified");
            else if (_twoPortData.Count > 0)
                state += "   |   12-term: " + _twoPortData.Count + " point(s) of standards, not solved";
            StateText.Text = state;
        }

        private void Append(string line)
        {
            LogBox.AppendText(line + Environment.NewLine);
            LogBox.ScrollToEnd();
        }

        /// <summary>Run blocking board I/O away from WPF's dispatcher. All inputs
        /// are captured before this call; callers resume on the UI thread after await.</summary>
        private async Task<VnaBoardRunResult> RunBoardSweepAsync(
            object sender, string label, Func<VnaBoardRunResult> capture)
        {
            if (_boardSweepInProgress)
            {
                Append("A board sweep is already running; " + label + " was not started.");
                return null;
            }

            _boardSweepInProgress = true;
            Button source = sender as Button;
            if (source != null) source.IsEnabled = false;
            if (StateText != null) StateText.Text = label + " — running; the window remains responsive.";
            try
            {
                VnaBoardRunResult result = await Task.Run(capture);
                return IsLoaded ? result : null;
            }
            finally
            {
                _boardSweepInProgress = false;
                if (source != null) source.IsEnabled = true;
                if (IsLoaded && StateText != null) UpdateState();
            }
        }

        // ---------------------------------------------------------------
        // plan
        // ---------------------------------------------------------------

        private void OnPlanSweep(object sender, RoutedEventArgs e)
        {
            try
            {
                double[] freqs = ReadFrequencies();
                VnaSweepPlan plan = BuildPlan(freqs);
                Append("--- plan ---");
                Append(plan.Summary);
                for (int i = 0; i < plan.Points.Count && i < 40; i++)
                {
                    VnaSweepPoint p = plan.Points[i];
                    if (!p.IsMeasurable)
                    {
                        Append("  " + Hz(p.FreqHz) + " : REFUSED — " + p.Refusal);
                        continue;
                    }
                    Append(string.Format(CultureInfo.InvariantCulture,
                        "  {0,12} : fs {1,9} S/s, {2} samples, x{3} avg{4}",
                        Hz(p.FreqHz), Hz(p.SampleRateHz), p.SamplesPerCapture, p.Averages,
                        p.IsCoherent ? ", coherent" : ", NOT coherent (" + Hz(p.CoherenceErrorHz) + " off)"));
                }
                if (plan.Points.Count > 40) Append("  ... " + (plan.Points.Count - 40) + " more point(s)");
            }
            catch (Exception ex) { Append("Plan failed: " + ex.Message); }
        }

        // ---------------------------------------------------------------
        // measurement
        // ---------------------------------------------------------------

        private async void OnMeasureDut(object sender, RoutedEventArgs e)
        {
            await TryMeasureDutAsync(sender, _cal.IsSolved);
        }

        private async Task<bool> TryMeasureDutAsync(object sender, bool applyCalibration)
        {
            try
            {
                double[] freqs = ReadFrequencies();
                double rref = Parse("R_ref", RrefBox.Text, 0.0);
                double z0 = Parse("Z0", Z0Box.Text, 0.0);
                if (!(rref > 0.0)) throw new InvalidOperationException("R_ref must be positive.");
                if (!(z0 > 0.0)) throw new InvalidOperationException("Z0 must be positive.");
                VnaSweepPlan plan = BuildPlan(freqs);
                if (plan.MeasurableCount == 0)
                {
                    Append("--- measure ---");
                    Append("Nothing is measurable: " + plan.Summary);
                    for (int i = 0; i < plan.Refusals.Count; i++) Append("  " + plan.Refusals[i]);
                    return false;
                }

                Append("--- measure --- starting " + plan.MeasurableCount + " point(s), R_ref = "
                    + rref.ToString("G4", CultureInfo.InvariantCulture) + " ohm, Z0 = "
                    + z0.ToString("G4", CultureInfo.InvariantCulture) + " ohm");
                VnaBoardRunResult run = await RunBoardSweepAsync(sender, "S11 sweep",
                    delegate { return VnaBoardRunner.RunReflectionSweep(plan, rref, z0, 0.8,
                        delegate(int i, int n, double hz) { }); });
                if (run == null) return false;
                _lastMeasurement = run.Measurement;
                _lastTransmission = null;
                _lastReverseReflection = null;
                _lastReverseTransmission = null;
                Append(run.Notes);
                for (int i = 0; i < run.Measurement.Refusals.Count; i++)
                    Append("  refused: " + run.Measurement.Refusals[i]);

                // One line per point, with the uncertainty it actually carries.
                for (int i = 0; i < run.Measurement.S11.Length; i++)
                {
                    VnaMeasuredPoint p = run.Measurement.S11[i];
                    if (p == null || p.Absent)
                    {
                        if (p != null) Append("  " + Hz(p.FreqHz) + " : absent — " + p.AbsentReason);
                        continue;
                    }
                    Complex99 c = new Complex99(p.Value);
                    double rl = p.Value.Magnitude <= 1e-12 ? 240.0 : -20.0 * Math.Log10(p.Value.Magnitude);
                    Append(string.Format(CultureInfo.InvariantCulture,
                        "  {0,12} : S11 = {1,7:F4} / {2,8:F2} deg   RL {3,6:F2} dB   resid {4:G3}   {5}",
                        Hz(p.FreqHz), c.Magnitude, c.PhaseDeg, rl, p.FitResidual, p.Path));
                }

                if (applyCalibration && _cal.IsSolved) ApplyCalibrationToLast(run);
                else Append("These values are UNCALIBRATED: they include the board's directivity, "
                    + "source match and tracking. Measure OPEN, SHORT, LOAD and solve before quoting them.");

                _lastSet = run.Measurement.ToSParameterSet();
                RedrawCharts();
                return true;
            }
            catch (Exception ex)
            {
                Append("Measurement failed: " + ex.Message);
                return false;
            }
        }


        // RFA-01/RFA-04 (RF audit): how far a measured point may sit from the nearest
        // solved calibration box may not be a fraction of the frequency itself — at
        // 3 GHz that is +/-750 MHz of slack, and a 25%-of-f_start ceiling is worse the
        // higher the band. The bound comes from the calibration grid: half the median
        // spacing between solved points. With fewer than two solved points the bound is
        // 1 Hz (a single-point box certifies only its own frequency).
        private static double CalibrationGridLimitHz(List<double> solvedFreqs)
        {
            double m = MedianSpacingHz(solvedFreqs);
            return double.IsNaN(m) ? 1.0 : Math.Max(1.0, 0.5 * m);
        }

        // Median gap of an ascending grid (NaN when fewer than two distinct points).
        private static double MedianSpacingHz(List<double> freqs)
        {
            if (freqs == null) return double.NaN;
            var sorted = new List<double>(freqs);
            sorted.Sort();
            var gaps = new List<double>();
            for (int i = 1; i < sorted.Count; i++)
            {
                double d = sorted[i] - sorted[i - 1];
                if (d > 0.0) gaps.Add(d);
            }
            if (gaps.Count == 0) return double.NaN;
            gaps.Sort();
            return gaps[gaps.Count / 2];
        }

        // RFA-04 (RF audit): the interpolation ceiling for the model comes from the
        // model's own grid (1.5x the median gap, floored at 1 Hz): a gap inside the
        // model larger than that is a hole, and TryInterpolate refuses to bridge it.
        private static double ModelGapLimitHz(SParameterSet model)
        {
            var modelFreqs = new List<double>(model != null && model.FreqHz != null ? model.FreqHz : new double[0]);
            double m = MedianSpacingHz(modelFreqs);
            return double.IsNaN(m) ? 1.0 : Math.Max(1.0, 1.5 * m);
        }

        private void ApplyCalibrationToLast(VnaBoardRunResult run)
        {
            if (!_cal.IsSolved)
            {
                Append("Not calibrated: no solve has run. The values above stay uncalibrated.");
                return;
            }
            var calFreqs = new List<double>();
            for (int gi = 0; gi < _cal.Points.Count; gi++) calFreqs.Add(_cal.Points[gi].FreqHz);
            double calLimitHz = CalibrationGridLimitHz(calFreqs);
            Append("--- calibrated ---");
            int applied = 0;
            for (int i = 0; i < run.Measurement.S11.Length; i++)
            {
                VnaMeasuredPoint p = run.Measurement.S11[i];
                if (p == null || p.Absent) continue;
                try
                {
                    System.Numerics.Complex cal;
                    VnaCalPoint pt = _cal.ApplyAt(p.FreqHz, p.Value, calLimitHz, out cal);
                    double rl = cal.Magnitude <= 1e-12 ? 240.0 : -20.0 * Math.Log10(cal.Magnitude);
                    Append(string.Format(CultureInfo.InvariantCulture,
                        "  {0,12} : S11 = {1,7:F4} / {2,8:F2} deg   RL {3,6:F2} dB   {4}",
                        Hz(p.FreqHz), cal.Magnitude, 180.0 / Math.PI * System.Math.Atan2(cal.Imaginary, cal.Real), rl,
                        pt.HasCheckStandard
                            ? (pt.IsAcceptable ? "certified by the check standard" : "FAILED its check — do not quote")
                            : "no check standard: not certified")
                        + "   (box solved at " + Hz(pt.FreqHz) + ")");
                    applied++;
                }
                catch (Exception ex) { Append("  " + Hz(p.FreqHz) + " : calibration refused — " + ex.Message); }
            }
            Append(applied + " point(s) corrected. A point without a check standard is corrected but not certified.");
            RedrawCharts();
        }

        private async void OnMeasureStandard(object sender, RoutedEventArgs e)
        {
            try
            {
                VnaCalStandard kind;
                switch (CalStepCombo.SelectedIndex)
                {
                    case 0: kind = VnaCalStandard.Open; break;
                    case 1: kind = VnaCalStandard.Short; break;
                    case 2: kind = VnaCalStandard.Load; break;
                    default: kind = VnaCalStandard.None; break;
                }
                bool isCheck = kind == VnaCalStandard.None;
                double[] freqs = ReadFrequencies();
                double rref = Parse("R_ref", RrefBox.Text, 0.0);
                double z0 = Parse("Z0", Z0Box.Text, 0.0);
                if (!(rref > 0.0) || !(z0 > 0.0))
                    throw new InvalidOperationException("R_ref and Z0 must be positive.");

                VnaSweepPlan plan = BuildPlan(freqs);
                if (plan.MeasurableCount == 0)
                {
                    Append("Nothing is measurable: " + plan.Summary);
                    return;
                }

                // The check standard has one known impedance for the whole sweep.
                // Ask once, before touching the board; asking inside the point loop
                // made a 21-point check require 21 independent answers.
                System.Numerics.Complex checkGamma = isCheck ? AskCheckGamma(z0) : System.Numerics.Complex.Zero;
                Append("--- standard: " + (isCheck ? "CHECK" : kind.ToString().ToUpperInvariant()) + " ---");
                VnaBoardRunResult run = await RunBoardSweepAsync(sender, "OSL standard",
                    delegate { return VnaBoardRunner.RunReflectionSweep(plan, rref, z0, 0.8,
                        delegate(int i, int n, double hz) { }); });
                if (run == null) return;

                // The Gamma each standard is believed to present. Ideal values are
                // stated as an assumption, and the window says so out loud.
                double measured = 0;
                for (int i = 0; i < run.Measurement.S11.Length; i++)
                {
                    VnaMeasuredPoint p = run.Measurement.S11[i];
                    if (p == null || p.Absent) continue;
                    System.Numerics.Complex assumed = IdealGamma(kind);
                    if (isCheck)
                        _cal.AddCheckStandard(p.FreqHz, checkGamma, p.Value);
                    else
                        _cal.AddStandard(kind, p.FreqHz, assumed, p.Value, true);
                    measured++;
                }
                Append(measured + " point(s) recorded for " + (isCheck ? "the check standard" : kind.ToString().ToUpperInvariant()) + ".");
                if (!isCheck)
                    Append("The assumed reflection is the ideal value (+1 open, -1 short, 0 load). "
                        + "A real open has fringing capacitance and a real short has lead inductance; "
                        + "at high frequency those are not small, and the calibration inherits the error.");
                UpdateState();
            }
            catch (Exception ex) { Append("Standard measurement failed: " + ex.Message); }
        }

        private System.Numerics.Complex IdealGamma(VnaCalStandard kind)
        {
            switch (kind)
            {
                case VnaCalStandard.Open: return System.Numerics.Complex.One;
                case VnaCalStandard.Short: return new System.Numerics.Complex(-1.0, 0.0);
                default: return System.Numerics.Complex.Zero;
            }
        }

        /// <summary>
        /// The check standard's Gamma. Asked instead of assumed because the entire
        /// value of a check standard is that its true value is known independently
        /// of the calibration being checked.
        /// </summary>
        private System.Numerics.Complex AskCheckGamma(double z0)
        {
            var dlg = new Enf.OcsFFT.App.Dialogs.InputDialog("Check standard",
                "What impedance does your check standard present, in ohms? "
                + "A 100 ohm resistor gives Gamma = 0.333 at Z0 = 50. "
                + "This value is what certifies the calibration, so it has to be known independently.",
                "100");
            if (dlg.ShowDialog() != true)
                throw new InvalidOperationException(
                    "The check standard's impedance is required: without it there is nothing to check the calibration against.");
            double ohms = Parse("check-standard impedance", dlg.Value, 0.0);
            if (!(ohms > 0.0))
                throw new InvalidOperationException("The check standard's impedance must be positive.");
            return new System.Numerics.Complex((ohms - z0) / (ohms + z0), 0.0);
        }

        private void OnSolveCal(object sender, RoutedEventArgs e)
        {
            try
            {
                VnaSolveReport report = _cal.Solve();
                Append("--- solve ---");
                Append(report.Summary);
                for (int i = 0; i < report.Skipped.Count; i++) Append("  skipped: " + report.Skipped[i]);
                for (int i = 0; i < report.Points.Count; i++)
                {
                    VnaCalPoint p = report.Points[i];
                    Append(string.Format(CultureInfo.InvariantCulture,
                        "  {0,12} : e00 {1:G4}  e11 {2:G4}  T {3:G4}   directivity {4,6:F1} dB   {5}",
                        Hz(p.FreqHz), p.Terms.Directivity, p.Terms.SourceMatch, p.Terms.Tracking,
                        p.DirectivityDb,
                        p.HasCheckStandard
                            ? (p.IsAcceptable ? "check passed" : "CHECK FAILED")
                            : "no check standard"));
                    if (p.Warning.Length > 0) Append("      " + p.Warning);
                }
                UpdateState();
            }
            catch (Exception ex) { Append("Solve failed: " + ex.Message); }
        }

        /// <summary>
        /// Save the solved terms. This exists because an OSL calibration is
        /// 10-20 minutes of hand work, and a calibration people repeat is a
        /// calibration people skip.
        /// </summary>
        private void OnSaveCalProfile(object sender, RoutedEventArgs e)
        {
            try
            {
                if (!_cal.IsSolved || _cal.Points.Count == 0)
                {
                    Append("Nothing to save: solve OPEN/SHORT/LOAD first.");
                    return;
                }
                var dlg = new SaveFileDialog
                {
                    Title = "Save VNA calibration profile",
                    Filter = "VNA calibration (*.vnacal)|*.vnacal|All files (*.*)|*.*",
                    FileName = "vna_calibration.vnacal"
                };
                if (dlg.ShowDialog(this) != true) return;

                VnaCalibrationProfile profile = VnaCalibrationProfileFile.FromSession(
                    _cal, "DAC/ADC two-channel board", "", "saved from the RF VNA window",
                    Parse("Z0", Z0Box.Text, 50.0), Parse("R_ref", RrefBox.Text, 0.0));
                VnaCalibrationProfileFile.Save(dlg.FileName, profile);
                Append("Saved " + IOPath.GetFileName(dlg.FileName) + ": " + profile.Describe());
                if (!profile.HasCheckStandard)
                    Append("This profile was saved WITHOUT a check standard, so whoever loads it "
                        + "inherits an uncertified calibration.");
            }
            catch (Exception ex) { Append("Save calibration failed: " + ex.Message); }
        }

        /// <summary>
        /// Load saved terms. The window prints the profile's age and certification
        /// before anything is measured with it — a calibration silently going stale
        /// is how a good bench produces a bad number.
        /// </summary>
        private void OnLoadCalProfile(object sender, RoutedEventArgs e)
        {
            try
            {
                var dlg = new OpenFileDialog
                {
                    Title = "Load VNA calibration profile",
                    Filter = "VNA calibration (*.vnacal)|*.vnacal|All files (*.*)|*.*"
                };
                if (dlg.ShowDialog(this) != true) return;
                VnaCalibrationProfile profile = VnaCalibrationProfileFile.Load(dlg.FileName);
                VnaCalibrationProfileFile.LoadInto(profile, _cal);
                Append("--- loaded calibration: " + IOPath.GetFileName(dlg.FileName) + " ---");
                Append(profile.Describe());
                TimeSpan? age = profile.Age;
                if (age.HasValue && age.Value.TotalDays > 30)
                    Append("WARNING: this calibration is more than 30 days old. Connector wear and "
                        + "temperature drift are not visible in the file; re-measure if the number matters.");
                int flagged = 0;
                for (int i = 0; i < _cal.Points.Count; i++) if (!_cal.Points[i].IsAcceptable) flagged++;
                if (flagged > 0)
                    Append("WARNING: " + flagged + " loaded point(s) failed their plausibility check and are "
                        + "not usable — see the solve output.");
                // The profile's own Z0 must match the window's, or every impedance is off.
                double windowZ0 = Parse("Z0", Z0Box.Text, 50.0);
                if (Math.Abs(profile.PortImpedanceOhms - windowZ0) > 1e-9)
                    Append("WARNING: the profile was taken at Z0 = "
                        + profile.PortImpedanceOhms.ToString("G4", CultureInfo.InvariantCulture)
                        + " ohm but this window is set to " + windowZ0.ToString("G4", CultureInfo.InvariantCulture)
                        + " ohm. Set Z0 to match before measuring.");
                else if (!double.IsNaN(profile.ReferenceResistorOhms))
                    Append("Note: the profile used R_ref = "
                        + profile.ReferenceResistorOhms.ToString("G4", CultureInfo.InvariantCulture)
                        + " ohm; the error terms already contain that, so R_ref only matters for new measurements.");
                UpdateState();
            }
            catch (Exception ex) { Append("Load calibration failed: " + ex.Message); }
        }

        private void OnResetCal(object sender, RoutedEventArgs e)
        {
            _cal = new RfVnaCalibrationSession();
            _txCal = new RfVnaTransmissionCalibration();
            Append("Calibration reset (reflection and transmission).");
            UpdateState();
        }

        /// <summary>
        /// Measure insertion: the DUT sits between the DAC and CH2. The printed
        /// S21 is the raw ratio; when an isolation+thru calibration has been
        /// solved it is corrected and the correction is labelled certified or not.
        /// </summary>
        private async void OnMeasureS21(object sender, RoutedEventArgs e)
        {
            try
            {
                double[] freqs = ReadFrequencies();
                double z0 = Parse("Z0", Z0Box.Text, 0.0);
                if (!(z0 > 0.0)) throw new InvalidOperationException("Z0 must be positive.");
                VnaSweepPlan plan = BuildPlan(freqs);
                if (plan.MeasurableCount == 0)
                {
                    Append("Nothing is measurable: " + plan.Summary);
                    return;
                }
                Append("--- measure S21 --- connect the DUT between the DAC output and CH2. "
                    + "For a calibrated S21 also measure the THRU and ISOLATION first.");
                VnaBoardRunResult run = await RunBoardSweepAsync(sender, "S21 sweep",
                    delegate { return VnaBoardRunner.RunTransmissionSweep(plan, z0, 0.8,
                        delegate(int i, int n, double hz) { }); });
                if (run == null) return;
                _lastTransmission = run.Measurement;
                _lastReverseReflection = null;
                _lastReverseTransmission = null;
                Append(run.Notes);
                for (int i = 0; i < run.Measurement.Refusals.Count; i++)
                    Append("  refused: " + run.Measurement.Refusals[i]);

                for (int i = 0; i < run.Measurement.S21.Length; i++)
                {
                    VnaMeasuredPoint p = run.Measurement.S21[i];
                    if (p == null || p.Absent)
                    {
                        if (p != null) Append("  " + Hz(p.FreqHz) + " : absent — " + p.AbsentReason);
                        continue;
                    }
                    double db = p.Value.Magnitude <= 1e-12 ? -240.0 : 20.0 * Math.Log10(p.Value.Magnitude);
                    string extra = "";
                    if (_txCal.IsSolved)
                    {
                        try
                        {
                            List<double> txFreqs = _txCal.SolvedFrequencies;
                            VnaTwoPortErrorTerms txTerms = _txCal.TermsAt(p.FreqHz, CalibrationGridLimitHz(txFreqs));
                            if (txTerms == null)
                            {
                                extra = "   correction refused: no calibrated terms within half the calibration-grid spacing of this frequency";
                            }
                            else
                            {
                                System.Numerics.Complex corrected =
                                    VnaErrorModel.ApplyTransmissionForward(txTerms, p.Value);
                                double cdb = corrected.Magnitude <= 1e-12 ? -240.0 : 20.0 * Math.Log10(corrected.Magnitude);
                                string padText = _txCal.LastCheckCertified == true
                                    ? "checked against a known pad"
                                    : (_txCal.LastCheckCertified == false
                                        ? "pad check FAILED — do not quote"
                                        : "NOT certified: no pad check");
                                extra = string.Format(CultureInfo.InvariantCulture,
                                    "   corrected {0,7:F2} dB ({1})", cdb, padText);
                            }
                        }
                        catch (Exception ex) { extra = "   correction refused: " + ex.Message; }
                    }
                    Append(string.Format(CultureInfo.InvariantCulture,
                        "  {0,12} : S21 = {1,7:F2} dB / {2,8:F2} deg   resid {3:G3}{4}",
                        Hz(p.FreqHz), db, 180.0 / Math.PI * Math.Atan2(p.Value.Imaginary, p.Value.Real),
                        p.FitResidual, extra));
                }
                if (!_txCal.IsSolved)
                    Append("These S21 values are RAW: isolation and the thru's tracking are still in them.");
                RedrawCharts();
            }
            catch (Exception ex) { Append("S21 measurement failed: " + ex.Message); }
        }

        private async void OnMeasureS22(object sender, RoutedEventArgs e)
        {
            await MeasureReverseParameterAsync(sender, false);
        }

        private async void OnMeasureS12(object sender, RoutedEventArgs e)
        {
            await MeasureReverseParameterAsync(sender, true);
        }

        private async Task MeasureReverseParameterAsync(object sender, bool transmission)
        {
            string name = transmission ? "S12" : "S22";
            try
            {
                double[] freqs = ReadFrequencies();
                double z0 = Parse("Z0", Z0Box.Text, 0.0);
                if (!(z0 > 0.0)) throw new InvalidOperationException("Z0 must be positive.");
                double rref = 0.0;
                if (!transmission)
                {
                    rref = Parse("R_ref", RrefBox.Text, 0.0);
                    if (!(rref > 0.0)) throw new InvalidOperationException("R_ref must be positive for the reflection-divider path.");
                }
                VnaSweepPlan plan = BuildPlan(freqs);
                if (plan.MeasurableCount == 0) { Append("Nothing is measurable: " + plan.Summary); return; }

                Append("--- measure " + name + " --- physically reverse the DUT. "
                    + (transmission
                        ? "Place it in the insertion path between source and receiver; this independently acquires S12, not inferred from S21."
                        : "Place it in the reflection-divider path and terminate the far, original port 1 in Z0; this independently acquires S22, not inferred from S11."));
                VnaBoardRunResult run = await RunBoardSweepAsync(sender, name + " reverse sweep",
                    delegate
                    {
                        return transmission
                            ? VnaBoardRunner.RunTransmissionSweep(plan, z0, 0.8, delegate(int i, int n, double hz) { })
                            : VnaBoardRunner.RunReflectionSweep(plan, rref, z0, 0.8, delegate(int i, int n, double hz) { });
                    });
                if (run == null) return;

                if (transmission) _lastReverseTransmission = run.Measurement;
                else _lastReverseReflection = run.Measurement;
                VnaMeasuredPoint[] points = transmission ? run.Measurement.S21 : run.Measurement.S11;
                Append(run.Notes);
                for (int i = 0; i < run.Measurement.Refusals.Count; i++)
                    Append("  refused: " + run.Measurement.Refusals[i]);
                int measured = 0;
                for (int i = 0; i < points.Length; i++)
                {
                    VnaMeasuredPoint p = points[i];
                    if (p == null || p.Absent)
                    {
                        if (p != null) Append("  " + Hz(p.FreqHz) + " : absent — " + p.AbsentReason);
                        continue;
                    }
                    Complex99 c = new Complex99(p.Value);
                    double db = p.Value.Magnitude <= 1e-12 ? -240.0 : 20.0 * Math.Log10(p.Value.Magnitude);
                    Append(string.Format(CultureInfo.InvariantCulture,
                        "  {0,12} : {1} = {2,7:F2} dB / {3,8:F2} deg   resid {4:G3} (raw)",
                        Hz(p.FreqHz), name, db, c.PhaseDeg, p.FitResidual));
                    measured++;
                }
                Append(measured + " reverse-direction point(s) retained for the four-parameter assembly.");
                RedrawCharts();
            }
            catch (Exception ex) { Append(name + " measurement failed: " + ex.Message); }
        }

        /// <summary>
        /// Measure one transmission standard: THRU, ISOLATION, or a known PAD.
        ///
        /// The thru case asks what the thru really is. A short piece of coax is
        /// not a perfect thru, and treating it as one folds its loss into the
        /// correction and makes every DUT look better than it is.
        /// </summary>
        private async void OnMeasureTxStandard(object sender, RoutedEventArgs e)
        {
            try
            {
                double[] freqs = ReadFrequencies();
                double z0 = Parse("Z0", Z0Box.Text, 0.0);
                if (!(z0 > 0.0)) throw new InvalidOperationException("Z0 must be positive.");
                int step = TxStepCombo.SelectedIndex;
                if (step < 0 || step > 2) throw new InvalidOperationException("Select THRU, ISOLATION or PAD CHECK first.");
                VnaSweepPlan plan = BuildPlan(freqs);
                if (plan.MeasurableCount == 0) { Append("Nothing is measurable: " + plan.Summary); return; }

                double knownLossDb = 0.0;
                double knownDelayNs = 0.0;
                if (step != 1)
                {
                    string lossText = AskNumber(
                        step == 0 ? "Known THRU insertion loss (dB). The model assumes flat loss across this sweep; cancel aborts."
                            : "Known PAD insertion loss (dB). The model assumes flat loss across this sweep; cancel aborts.",
                        step == 0 ? "0.2" : "10");
                    if (lossText == null) return;
                    knownLossDb = ParseRequiredFinite(step == 0 ? "thru insertion loss" : "pad attenuation", lossText);
                    if (knownLossDb < 0.0 || knownLossDb > 120.0)
                        throw new InvalidOperationException("Insertion loss must be between 0 and 120 dB; no absolute-value coercion is applied.");

                    string delayText = AskNumber(
                        "Known electrical delay (ns). Phase is modeled as -360°·f·delay; loss is flat and the path is assumed nondispersive. Cancel aborts.",
                        "0");
                    if (delayText == null) return;
                    knownDelayNs = ParseRequiredFinite("electrical delay", delayText);
                    if (Math.Abs(knownDelayNs) > 1000000.0)
                        throw new InvalidOperationException("Electrical delay must be within ±1,000,000 ns for this sweep model.");
                }

                if (step == 1)
                {
                    Append("--- S21 ISOLATION --- terminate both ends of the path (no DUT, no thru) "
                        + "and leave the DAC driving. This measures the leakage the correction removes.");
                }
                else
                {
                    Append("--- S21 " + (step == 0 ? "THRU" : "PAD CHECK") + " --- connect the standard between the DAC and CH2. "
                        + "Known transmission uses flat loss plus the stated nondispersive electrical delay.");
                }

                VnaBoardRunResult run = await RunBoardSweepAsync(sender, "S21 standard",
                    delegate { return VnaBoardRunner.RunTransmissionSweep(plan, z0, 0.8,
                        delegate(int i, int n, double hz) { }); });
                if (run == null) return;

                int recorded = 0;
                for (int i = 0; i < run.Measurement.S21.Length; i++)
                {
                    VnaMeasuredPoint p = run.Measurement.S21[i];
                    if (p == null || p.Absent) continue;
                    if (step == 1) _txCal.AddIsolation(p.FreqHz, p.Value);
                    else
                    {
                        System.Numerics.Complex known = TransmissionFromLossAndDelay(
                            p.FreqHz, knownLossDb, knownDelayNs);
                        if (step == 0) _txCal.AddThru(p.FreqHz, p.Value, known);
                        else _txCal.AddCheck(p.FreqHz, known, p.Value);
                    }
                    recorded++;
                }
                Append(recorded + " point(s) recorded.");
                if (step == 0)
                    Append("The THRU standard is modeled as flat insertion loss plus pure delay across the sweep; dispersion, ripple and mismatch are not covered.");
            }
            catch (Exception ex) { Append("Transmission standard failed: " + ex.Message); }
        }

        // ==================================================================
        // TWO-PORT 12-TERM CALIBRATION
        //
        // The window used to offer only OSL (reflection) and a tracking-only
        // S21 correction. Neither can correct all four S-parameters of a
        // measured DUT, which is what a real two-port file needs. This walks
        // the operator through the standards a 12-term solve requires and
        // then corrects the last measurement with it.
        //
        // The order is fixed and each step is named, because measuring the
        // wrong standard into the wrong slot is the most common way a
        // calibration goes wrong and the result looks perfectly reasonable.
        // ==================================================================

        private static readonly string[] TwoPortStepNames =
        {
            "1/12  OPEN at port 1", "2/12  SHORT at port 1", "3/12  LOAD at port 1",
            "4/12  OPEN at port 2", "5/12  SHORT at port 2", "6/12  LOAD at port 2",
            "7/12  THRU reflection at port 1", "8/12  THRU reflection at port 2",
            "9/12  THRU S21 (port 1 to 2)", "10/12 THRU S12 (port 2 to 1)",
            "11/12 ISOLATION S21", "12/12 ISOLATION S12"
        };

        private async void OnTwoPortStandard(object sender, RoutedEventArgs e)
        {
            try
            {
                int step = TwoPortStepCombo.SelectedIndex;
                if (step < 0 || step >= TwoPortStepNames.Length)
                    throw new InvalidOperationException("Select one of the 12 named two-port standards first.");

                double[] freqs = ReadFrequencies();
                double z0 = Parse("Z0", Z0Box.Text, 0.0);
                if (!(z0 > 0.0)) throw new InvalidOperationException("Z0 must be positive.");
                double rref = 0.0;
                bool isTransmission = step >= 8;
                if (!isTransmission)
                {
                    rref = Parse("R_ref", RrefBox.Text, 0.0);
                    if (!(rref > 0.0)) throw new InvalidOperationException("R_ref must be positive for reflection standards.");
                }
                VnaSweepPlan plan = BuildPlan(freqs);
                if (plan.MeasurableCount == 0) { Append("Nothing is measurable: " + plan.Summary); return; }

                Append("--- 12-term step " + TwoPortStepNames[step] + " ---");
                if (step <= 5)
                    Append("OSL true values are currently ideal (+1 OPEN, -1 SHORT, 0 LOAD). Real-standard fringing/inductance models are not entered by this UI, so their error remains in the calibration.");
                if (step >= 3 && step <= 5)
                    Append("Reverse the DUT/standard so the board's single reflection path sees physical port 2.");
                else if (step == 6)
                    Append("Install the known THRU from port 1 to port 2; terminate port 2 in Z0. This reads the thru reflection at port 1.");
                else if (step == 7)
                    Append("Reverse the known THRU and setup; terminate physical port 1 in Z0. This reads the thru reflection at port 2.");
                else if (step == 8)
                    Append("Connect the known THRU in the forward port-1-to-port-2 orientation.");
                else if (step == 9)
                    Append("Reverse the known THRU physically; this acquisition is stored as S12, not copied from S21.");
                else if (step == 10)
                    Append("Remove the DUT, terminate both ports, and measure forward leakage S21.");
                else if (step == 11)
                    Append("Reverse the source/receiver setup with both ports terminated; this is the independent reverse leakage S12.");

                VnaBoardRunResult run = await RunBoardSweepAsync(sender, "12-term standard",
                    delegate
                    {
                        return isTransmission
                            ? VnaBoardRunner.RunTransmissionSweep(plan, z0, 0.8, delegate(int i, int n, double hz) { })
                            : VnaBoardRunner.RunReflectionSweep(plan, rref, z0, 0.8, delegate(int i, int n, double hz) { });
                    });
                if (run == null) return;
                Append(run.Notes);
                for (int i = 0; i < run.Measurement.Refusals.Count; i++)
                    Append("  refused: " + run.Measurement.Refusals[i]);

                // Reflection sweeps carry S11; reversed DUT/fixture orientation
                // defines the physical-port-2 observation. Transmission sweeps
                // likewise store separately measured forward and reverse values.
                VnaMeasuredPoint[] capturedPoints = isTransmission
                    ? run.Measurement.S21 : run.Measurement.S11;
                int recorded = 0;
                for (int i = 0; i < capturedPoints.Length; i++)
                {
                    VnaMeasuredPoint point = capturedPoints[i];
                    if (point == null || point.Absent) continue;
                    VnaTwoPortCalPoint pt = FindOrAddTwoPortPoint(point.FreqHz);
                    switch (step)
                    {
                        case 0: pt.MeasuredOpen = point.Value; pt.HasOpen = true; break;
                        case 1: pt.MeasuredShort = point.Value; pt.HasShort = true; break;
                        case 2: pt.MeasuredLoad = point.Value; pt.HasLoad = true; break;
                        case 3: pt.MeasuredOpen2 = point.Value; pt.HasOpen2 = true; break;
                        case 4: pt.MeasuredShort2 = point.Value; pt.HasShort2 = true; break;
                        case 5: pt.MeasuredLoad2 = point.Value; pt.HasLoad2 = true; break;
                        case 6: pt.ThruMeasured11 = point.Value; pt.HasThruReflection11 = true; break;
                        case 7: pt.ThruMeasured22 = point.Value; pt.HasThruReflection22 = true; break;
                        case 8: pt.ThruMeasured21 = point.Value; pt.HasThru21 = true; break;
                        case 9: pt.ThruMeasured12 = point.Value; pt.HasThru12 = true; break;
                        case 10: pt.Isolation21 = point.Value; pt.HasIsolation21 = true; break;
                        case 11: pt.Isolation12 = point.Value; pt.HasIsolation12 = true; break;
                    }
                    recorded++;
                }
                Append(recorded + " point(s) recorded for " + TwoPortStepNames[step] + ".");
                if (recorded > 0) InvalidateTwoPortSolve();
                UpdateState();
            }
            catch (Exception ex) { Append("Two-port standard failed: " + ex.Message); }
        }

        /// <summary>RF-04 (the RF audit): ANY new standard data invalidates
        /// the solved two-port calibration. The solved box describes the data
        /// it was built from; applying it to a mutated set prints numbers that
        /// look calibrated and are not. The save path refuses until a re-solve
        /// — the badge in the status line downgrades too, because IsSolved is
        /// false on the fresh calibration.</summary>
        private void InvalidateTwoPortSolve()
        {
            bool hadSolved = _twoPortCal != null && _twoPortCal.IsSolved;
            _twoPortCal = new RfVnaTwoPortCalibration();
            if (hadSolved)
            {
                Append("12-term calibration invalidated by new standard data — re-solve before correcting or saving.");
                RedrawCharts();
            }
        }

        private VnaTwoPortCalPoint FindOrAddTwoPortPoint(double freqHz)
        {
            for (int i = 0; i < _twoPortData.Count; i++)
                if (Math.Abs(_twoPortData[i].FreqHz - freqHz) <= 1e-6 * freqHz)
                    return _twoPortData[i];
            var pt = new VnaTwoPortCalPoint { FreqHz = freqHz };
            _twoPortData.Add(pt);
            return pt;
        }

        /// <summary>
        /// Ask what the thru really transmits, then solve.
        ///
        /// The question is not optional. An ideal-thru assumption is 0.32 dB
        /// optimistic at 6 dB — measured on this project — because a real thru
        /// is a short cable with loss, and that loss must not be folded into
        /// the correction.
        /// </summary>
        private void OnSolveTwoPort(object sender, RoutedEventArgs e)
        {
            try
            {
                if (_twoPortData.Count == 0)
                {
                    Append("Nothing to solve: measure the six OSL standards, both thru directions and reflections, "
                        + "and isolation in both directions first.");
                    return;
                }
                string lossText = AskNumber(
                    "Known THRU insertion loss (dB). The model assumes a reciprocal, matched THRU "
                    + "(S11=S22=0) with flat loss across the sweep. Enter 0 only for a truly ideal, "
                    + "zero-length thru; cancel aborts the solve.",
                    "0.2");
                if (lossText == null) return;
                double thruLossDb = ParseRequiredFinite("thru insertion loss", lossText);
                if (thruLossDb < 0.0 || thruLossDb > 120.0)
                    throw new InvalidOperationException("Thru insertion loss must be between 0 and 120 dB.");

                string delayText = AskNumber(
                    "Known THRU electrical delay (ns). Phase is modeled as -360°·f·delay; "
                    + "the model assumes a nondispersive thru. Cancel aborts the solve.",
                    "0");
                if (delayText == null) return;
                double thruDelayNs = ParseRequiredFinite("thru electrical delay", delayText);
                if (Math.Abs(thruDelayNs) > 1000000.0)
                    throw new InvalidOperationException("Thru electrical delay must be within ±1,000,000 ns.");

                for (int i = 0; i < _twoPortData.Count; i++)
                {
                    System.Numerics.Complex thru = TransmissionFromLossAndDelay(
                        _twoPortData[i].FreqHz, thruLossDb, thruDelayNs);
                    _twoPortData[i].ThruTrue21 = thru;
                    _twoPortData[i].ThruTrue12 = thru;
                }
                Append("THRU model: reciprocal, matched (true S11=S22=0), flat insertion loss and nondispersive pure delay; mismatch, ripple and dispersion are not modeled.");

                _twoPortCal = new RfVnaTwoPortCalibration();
                VnaTwoPortSolveReport report = _twoPortCal.Solve(_twoPortData);
                Append("--- solve 12-term ---");
                Append(report.Summary);
                for (int i = 0; i < report.Warnings.Count; i++) Append("  WARNING: " + report.Warnings[i]);
                for (int i = 0; i < report.Skipped.Count; i++) Append("  skipped: " + report.Skipped[i]);
                if (_twoPortCal.IsSolved)
                    Append("Certification: this calibration is NOT certified yet. A 12-term box cannot "
                        + "test itself; measure a known standard it did not use to certify it.");
                UpdateState();
                RedrawCharts();
            }
            catch (Exception ex) { Append("12-term solve failed: " + ex.Message); }
        }

        /// <summary>RF-06 (the RF audit): the missing 12-term CHECK workflow.
        /// A 12-term box cannot test itself — the only evidence a correction is
        /// right is a reflector/attenuator it never saw. The operator installs
        /// the KNOWN PAD in place of the DUT; this runs the four DUT legs
        /// against the pad model and records a check per frequency. The stored
        /// DUT runs are NOT touched. Every grid point must carry a passing
        /// check before the box may be called certified.</summary>
        private async void OnCertifyTwoPort(object sender, RoutedEventArgs e)
        {
            try
            {
                if (_twoPortCal == null || !_twoPortCal.IsSolved)
                {
                    Append("Solve the 12-term calibration first — the check certifies a solved box; it cannot rescue an unsolved one.");
                    return;
                }
                double[] freqs = ReadFrequencies();
                double z0 = Parse("Z0", Z0Box.Text, 0.0);
                if (!(z0 > 0.0)) throw new InvalidOperationException("Z0 must be positive.");
                double rref = Parse("R_ref", RrefBox.Text, 0.0);
                if (!(rref > 0.0)) throw new InvalidOperationException("R_ref must be positive for reflection standards.");
                VnaSweepPlan plan = BuildPlan(freqs);
                if (plan.MeasurableCount == 0) { Append("Nothing is measurable: " + plan.Summary); return; }

                string lossText = AskNumber(
                    "Known PAD insertion loss (dB) for the check standard. The model assumes a matched, reciprocal pad with flat loss across the sweep; cancel aborts.",
                    "10");
                if (lossText == null) return;
                double padLossDb = ParseRequiredFinite("pad attenuation", lossText);
                if (padLossDb < 0.0 || padLossDb > 120.0)
                    throw new InvalidOperationException("Pad attenuation must be between 0 and 120 dB; no absolute-value coercion is applied.");
                string delayText = AskNumber(
                    "Known PAD electrical delay (ns). Phase is modeled as -360°·f·delay; loss is flat and the path nondispersive. Cancel aborts.",
                    "0");
                if (delayText == null) return;
                double padDelayNs = ParseRequiredFinite("pad electrical delay", delayText);
                if (Math.Abs(padDelayNs) > 1000000.0)
                    throw new InvalidOperationException("Pad electrical delay must be within ±1,000,000 ns.");

                Append("--- 12-term PAD CHECK --- install the KNOWN PAD in place of the DUT and leave it connected; "
                    + "the four DUT runs already stored are not touched.");
                Append("--- leg 1/4: S11 (port 1, forward) ---");
                VnaBoardRunResult legS11 = await RunBoardSweepAsync(sender, "certify S11",
                    delegate { return VnaBoardRunner.RunReflectionSweep(plan, rref, z0, 0.8,
                        delegate(int i, int n, double hz) { }); });
                Append("--- leg 2/4: S21 (port 1 to 2, forward) ---");
                VnaBoardRunResult legS21 = await RunBoardSweepAsync(sender, "certify S21",
                    delegate { return VnaBoardRunner.RunTransmissionSweep(plan, z0, 0.8,
                        delegate(int i, int n, double hz) { }); });
                Append("--- legs 3-4/4: physically REVERSE the pad; the board cannot switch port direction electronically ---");
                Append("--- leg 3/4: S12 (port 2 to 1, reverse) ---");
                VnaBoardRunResult legS12 = await RunBoardSweepAsync(sender, "certify S12",
                    delegate { return VnaBoardRunner.RunTransmissionSweep(plan, z0, 0.8,
                        delegate(int i, int n, double hz) { }); });
                Append("--- leg 4/4: S22 (port 2, reverse) ---");
                VnaBoardRunResult legS22 = await RunBoardSweepAsync(sender, "certify S22",
                    delegate { return VnaBoardRunner.RunReflectionSweep(plan, rref, z0, 0.8,
                        delegate(int i, int n, double hz) { }); });
                if (legS11 == null || legS21 == null || legS12 == null || legS22 == null) return;

                int passed = 0, failed = 0, incomplete = 0;
                for (int i = 0; i < legS11.Measurement.S11.Length; i++)
                {
                    VnaMeasuredPoint p11 = legS11.Measurement.S11[i];
                    if (p11 == null || p11.Absent) continue;
                    double f = p11.FreqHz;
                    VnaMeasuredPoint p21 = FindMeasuredPoint(legS21.Measurement.S21, f);
                    VnaMeasuredPoint p12 = FindMeasuredPoint(legS12.Measurement.S21, f);
                    VnaMeasuredPoint p22 = FindMeasuredPoint(legS22.Measurement.S11, f);
                    if (p21 == null || p12 == null || p22 == null) { incomplete++; continue; }
                    System.Numerics.Complex pad = TransmissionFromLossAndDelay(f, padLossDb, padDelayNs);
                    System.Numerics.Complex zero = System.Numerics.Complex.Zero;
                    try
                    {
                        _twoPortCal.AddCheck(f, zero, pad, pad, zero,
                            p11.Value, p21.Value, p12.Value, p22.Value);
                        VnaTwoPortSolvedPoint pt = _twoPortCal.SolvedPointAt(f);
                        if (pt != null && pt.HasCheckStandard && pt.IsAcceptable)
                        {
                            passed++;
                        }
                        else
                        {
                            failed++;
                            Append(string.Format(CultureInfo.InvariantCulture,
                                "  FAILED {0,12}: check missed by {1:G3} (limit {2:G3})",
                                Hz(f), pt != null ? pt.CheckResidual : double.NaN,
                                _twoPortCal.AcceptableCheckResidual));
                        }
                    }
                    catch (Exception ex)
                    {
                        failed++;
                        Append("  " + Hz(f) + ": check refused: " + ex.Message);
                    }
                }
                if (incomplete > 0) Append(incomplete + " frequency point(s) skipped: one of the four legs was absent or off-grid.");
                Append(string.Format(CultureInfo.InvariantCulture,
                    "12-term check: {0} point(s) passed, {1} failed.", passed, failed));
                Append(_twoPortCal.IsCertified
                    ? "12-term calibration CERTIFIED — every grid point carries a passing check standard."
                    : "12-term calibration NOT certified — a check is missing or failed; do not quote the corrected numbers as certified.");
                UpdateState();
            }
            catch (Exception ex) { Append("12-term certify failed: " + ex.Message); }
        }

        /// <summary>
        /// Correct the last two-port measurement with the solved box and save it.
        /// The saved file carries the calibration's provenance in its comment,
        /// so a reader can tell a corrected file from a raw one.
        /// </summary>
        /// <summary>
        /// Publish the uncertainty of the corrected result, from the calibration's
        /// own check standard.
        ///
        /// The refusal path is the important one: a solve with no check standard
        /// prints WHY it has no number, rather than a confident zero.
        /// </summary>
        private void ReportUncertainty(SParameterSet corrected)
        {
            try
            {
                if (_twoPortCal == null || !_twoPortCal.IsSolved) return;
                if (corrected == null || corrected.FreqHz.Length == 0) return;

                // The DUT magnitude at mid-sweep, which is what a datasheet quotes.
                int mid = corrected.FreqHz.Length / 2;
                double mag = corrected.S[mid, 1, 0].Magnitude;

                VnaCalibrationBudget budget = RfCalibrationUncertainty.FromCalibration(_twoPortCal, mag, 4, 2.0);
                if (!budget.Available)
                {
                    Append("uncertainty: NOT AVAILABLE - " + budget.RefusalReason);
                    Append("  add a check standard (Measure standard, then Certify) and re-solve to obtain one.");
                    return;
                }
                Append("uncertainty: " + budget.Statement);
                if (!budget.Record.UncertaintyUndeclared)
                {
                    Append("  " + budget.Record.ResultWithUncertainty());
                }
            }
            catch (Exception ex) { Append("uncertainty report failed: " + ex.Message); }
        }

        // ==================================================================
        // DESIGN VERSUS MEASUREMENT
        //
        // A student exports .s2p from ADS/HFSS, brings it here, and asks
        // whether the board did what the model said. The comparison itself
        // is in Core (RfVnaDesignComparison); this is the wiring, and the
        // two decisions that matter are both about honesty:
        //   - the model is loaded from a FILE, never typed in;
        //   - a comparison that Core refuses is shown as a refusal, not as
        //     an empty table that looks like a perfect match.
        // ==================================================================

        private void OnLoadModel(object sender, RoutedEventArgs e)
        {
            try
            {
                var dlg = new OpenFileDialog
                {
                    Title = "Load the simulated design",
                    Filter = "Touchstone (*.s1p;*.s2p)|*.s1p;*.s2p|All files (*.*)|*.*"
                };
                if (dlg.ShowDialog(this) != true) return;
                string text = System.IO.File.ReadAllText(dlg.FileName);
                _modelSet = TouchstoneParser.Parse(text, null);
                Append("--- loaded model: " + IOPath.GetFileName(dlg.FileName) + " ---");
                Append(_modelSet.Ports + " port(s), " + _modelSet.FreqHz.Length + " points, "
                    + _modelSet.FreqHz[0].ToString("G4", CultureInfo.InvariantCulture) + " .. "
                    + _modelSet.FreqHz[_modelSet.FreqHz.Length - 1].ToString("G4", CultureInfo.InvariantCulture) + " Hz");
                if (_modelSet.Ports != 2)
                    Append("This model is " + _modelSet.Ports + "-port. A 2-port measurement cannot be "
                        + "compared against it — the S11s would not mean the same thing.");
                UpdateState();
            }
            catch (Exception ex) { Append("Model load failed: " + ex.Message); }
        }

        private void OnCompareDesign(object sender, RoutedEventArgs e)
        {
            try
            {
                if (_modelSet == null) { Append("Load a simulated design first."); return; }
                SParameterSet measured = BuildForwardComparisonSet();
                if (measured == null) return;

                // Design comparison uses only the actually measured forward S11/S21.
                // The comparison-only set leaves reverse parameters empty and is
                // never passed to export or calibration correction.
                // RFA-04 (RF audit): the ceiling is the model's own median gap, not the
                // measurement spacing and never a fraction of the start frequency.
                _comparison = RfVnaDesignComparison.Compare(measured, _modelSet, ModelGapLimitHz(_modelSet));

                Append("--- design vs measurement ---");
                Append(_comparison.Summary);
                for (int i = 0; i < _comparison.OutsideModel.Count; i++)
                    Append("  " + _comparison.OutsideModel[i]);
                if (!_comparison.Comparable)
                    Append("NOT COMPARED: " + _comparison.RefusalReason);
                Append(_comparison.SamplingNote);

                if (_comparison.Comparable)
                {
                    // The bands are what an engineer acts on, so they are printed
                    // as bands rather than as a second table of numbers.
                    var bands = RfVnaDesignComparison.Compliance(measured, VnaComparisonMetric.S11Db, -10.0, "measured");
                    Append("Return-loss bands below -10 dB (measured):");
                    for (int i = 0; i < bands.Count; i++)
                    {
                        if (!bands[i].Passes) continue;
                        Append("  " + Hz(bands[i].StartHz) + " .. " + Hz(bands[i].StopHz)
                            + "  (worst " + bands[i].WorstValue.ToString("F2", CultureInfo.InvariantCulture) + " dB at " + Hz(bands[i].WorstFreqHz) + ")");
                    }
                }
                RedrawCharts();
            }
            catch (Exception ex) { Append("Comparison failed: " + ex.Message); }
        }

        /// <summary>
        /// Draw the comparison: model and measurement on the same axes.
        ///
        /// A single line would not answer the question. The point of the
        /// picture is the DISTANCE between the two, so both are drawn and
        /// the legend says which is which in words.
        /// </summary>
        private void DrawComparison()
        {
            if (SparamPlot == null || _comparison == null || !_comparison.Comparable) return;
            SparamPlot.ClearAll();
            SparamPlot.SetAxisStyle("Frequency (Hz)", "Loss (-dB)", AxisTickStyle.Si, AxisTickStyle.Plain);

            int n = _comparison.Points.Count;
            var f = new double[n];
            var measS21 = new double[n];
            var modelS21 = new double[n];
            var measS11 = new double[n];
            var modelS11 = new double[n];
            for (int i = 0; i < n; i++)
            {
                VnaComparisonPoint p = _comparison.Points[i];
                f[i] = p.FreqHz;
                measS21[i] = p.Measured21.Magnitude <= 1e-12 ? 240.0 : -20.0 * Math.Log10(p.Measured21.Magnitude);
                modelS21[i] = p.Model21.Magnitude <= 1e-12 ? 240.0 : -20.0 * Math.Log10(p.Model21.Magnitude);
                measS11[i] = p.Measured11.Magnitude <= 1e-12 ? 240.0 : -20.0 * Math.Log10(p.Measured11.Magnitude);
                modelS11[i] = p.Model11.Magnitude <= 1e-12 ? 240.0 : -20.0 * Math.Log10(p.Model11.Magnitude);
            }
            SparamPlot.SetParametricData(0, f, measS21);
            SparamPlot.SetSeriesLabel(0, "S21 measured");
            SparamPlot.SetParametricData(1, f, modelS21);
            SparamPlot.SetSeriesLabel(1, "S21 model");
            SparamPlot.SetParametricData(2, f, measS11);
            SparamPlot.SetSeriesLabel(2, "S11 measured");
            SparamPlot.SetParametricData(3, f, modelS11);
            SparamPlot.SetSeriesLabel(3, "S11 model");
            SparamPlot.ZoomExtents();
        }

        private void OnResetTwoPortCal(object sender, RoutedEventArgs e)
        {
            _twoPortData.Clear();
            _twoPortCal = new RfVnaTwoPortCalibration();
            Append("12-term calibration cleared: every standard has to be measured again.");
            UpdateState();
            RedrawCharts();
        }

        private void OnCorrectAndSaveTwoPort(object sender, RoutedEventArgs e)
        {
            try
            {
                if (!_twoPortCal.IsSolved)
                {
                    Append("No 12-term calibration is solved, so nothing is corrected. "
                        + "Saving now would write raw data that looks calibrated.");
                    return;
                }
                if (_lastTransmission == null)
                {
                    Append("Measure a two-port DUT first.");
                    return;
                }
                // Build only from the four independently acquired DUT parameters;
                // missing reverse measurements are refused instead of zero-filled.
                SParameterSet measured = BuildMeasuredTwoPort();
                if (measured == null) return;

                // RFA-01/RFA-04 (RF audit): the correction-distance ceiling is half the
                // median spacing of the solved 12-term grid — never 25% of the frequency.
                var tpFreqs = new List<double>(_twoPortCal.Count);
                for (int gi = 0; gi < _twoPortCal.Points.Count; gi++) tpFreqs.Add(_twoPortCal.Points[gi].FreqHz);
                VnaTwoPortCorrectionReport rep;
                SParameterSet corrected = RfVnaTwoPortCorrection.Correct(
                    measured, _twoPortCal, CalibrationGridLimitHz(tpFreqs), out rep);

                Append("--- correct with 12-term ---");
                Append(rep.Summary);
                for (int i = 0; i < rep.LeftRaw.Count; i++) Append("  " + rep.LeftRaw[i]);

                // The error bar comes BEFORE the save prompt, because it is the
                // thing that decides whether this file is worth keeping.
                ReportUncertainty(corrected);

                var dlg = new SaveFileDialog
                {
                    Title = "Save corrected two-port",
                    Filter = "Touchstone 2-port (*.s2p)|*.s2p",
                    FileName = "dut_corrected.s2p"
                };
                if (dlg.ShowDialog(this) != true) return;
                // TouchstoneWriter does not exist: Write lives on TouchstoneParser,
                // and the options type is nested inside it. (The compiler said so;
                // the phantom name had survived every static guard because a static
                // guard cannot know which of two plausible names is real.)
                string text = TouchstoneParser.Write(corrected,
                    TouchstoneParser.TouchstoneFileOptions.ForVnaInterchange());
                System.IO.File.WriteAllText(dlg.FileName, text);
                Append("Saved " + IOPath.GetFileName(dlg.FileName) + " with the calibration provenance in its comment.");
            }
            catch (Exception ex) { Append("Correct-and-save failed: " + ex.Message); }
        }

        /// <summary>
        /// Make a comparison-only set from forward S11/S21. The comparison uses
        /// only those two fields; reverse fields remain defaulted and this object
        /// must never be exported as a measured four-parameter Touchstone file.
        /// </summary>
        private SParameterSet BuildForwardComparisonSet()
        {
            if (_lastMeasurement == null || _lastTransmission == null)
            {
                Append("Design comparison needs forward S11 and S21 runs. Measure both first.");
                return null;
            }

            var freqs = new List<double>();
            var s11 = new List<System.Numerics.Complex>();
            var s21 = new List<System.Numerics.Complex>();
            int incomplete = 0;
            for (int i = 0; i < _lastMeasurement.S11.Length; i++)
            {
                VnaMeasuredPoint p11 = _lastMeasurement.S11[i];
                if (p11 == null || p11.Absent) continue;
                VnaMeasuredPoint p21 = FindMeasuredPoint(_lastTransmission.S21, p11.FreqHz);
                if (p21 == null)
                {
                    incomplete++;
                    continue;
                }
                freqs.Add(p11.FreqHz);
                s11.Add(p11.Value);
                s21.Add(p21.Value);
            }
            if (freqs.Count == 0)
            {
                Append("No frequency has both a usable forward S11 and S21 point on a matching grid.");
                return null;
            }

            double z0 = Parse("Z0", Z0Box.Text, 50.0);
            var set = new SParameterSet
            {
                Ports = 2,
                RefZ = new[] { z0, z0 },
                FreqHz = freqs.ToArray(),
                S = new System.Numerics.Complex[freqs.Count, 2, 2],
                Comment = "Comparison-only forward measurement: S11 and S21 are measured; "
                    + "S12/S22 are absent and must not be exported."
            };
            for (int i = 0; i < freqs.Count; i++)
            {
                set.S[i, 0, 0] = s11[i];
                set.S[i, 1, 0] = s21[i];
            }
            if (incomplete > 0)
                Append(incomplete + " frequency point(s) omitted because forward S11 and S21 did not share a usable point.");
            return set;
        }

        /// <summary>
        /// Combine four independent DUT measurements into a complete two-port
        /// set. Missing parameters or frequency points are excluded, never filled
        /// with zero (which is a valid matched-port measurement).
        /// </summary>
        private SParameterSet BuildMeasuredTwoPort()
        {
            if (_lastMeasurement == null || _lastTransmission == null
                || _lastReverseReflection == null || _lastReverseTransmission == null)
            {
                Append("A calibrated .s2p needs separate S11, S21, reverse S12 and reverse S22 runs. "
                    + "Capture all four; no unmeasured parameter will be replaced with zero.");
                return null;
            }

            var freqs = new List<double>();
            var complete = new List<System.Numerics.Complex[]>();
            int incomplete = 0;
            for (int i = 0; i < _lastMeasurement.S11.Length; i++)
            {
                VnaMeasuredPoint p11 = _lastMeasurement.S11[i];
                if (p11 == null || p11.Absent) continue;
                double f = p11.FreqHz;
                VnaMeasuredPoint p21 = FindMeasuredPoint(_lastTransmission.S21, f);
                VnaMeasuredPoint p12 = FindMeasuredPoint(_lastReverseTransmission.S21, f);
                VnaMeasuredPoint p22 = FindMeasuredPoint(_lastReverseReflection.S11, f);
                if (p21 == null || p12 == null || p22 == null)
                {
                    incomplete++;
                    continue;
                }
                freqs.Add(f);
                complete.Add(new[] { p11.Value, p12.Value, p21.Value, p22.Value });
            }
            if (freqs.Count == 0)
            {
                Append(incomplete == 0
                    ? "The forward S11 run has no usable points."
                    : "No frequency has all four measured S-parameters on a matching grid; nothing was exported.");
                return null;
            }

            double z0 = Parse("Z0", Z0Box.Text, 50.0);
            var set = new SParameterSet
            {
                Ports = 2,
                RefZ = new[] { z0, z0 },
                FreqHz = freqs.ToArray(),
                S = new System.Numerics.Complex[freqs.Count, 2, 2]
            };
            for (int i = 0; i < freqs.Count; i++)
            {
                set.S[i, 0, 0] = complete[i][0]; // S11
                set.S[i, 0, 1] = complete[i][1]; // S12, measured with DUT reversed
                set.S[i, 1, 0] = complete[i][2]; // S21
                set.S[i, 1, 1] = complete[i][3]; // S22, measured with DUT reversed
            }
            set.Comment = "Measured by ENF OcsFFT. S11/S21 and physically reversed S12/S22 "
                + "were acquired separately; only complete frequency points are included.";
            if (incomplete > 0)
                Append(incomplete + " frequency point(s) omitted because one or more of S11/S21/S12/S22 were absent or off-grid.");
            return set;
        }

        private static VnaMeasuredPoint FindMeasuredPoint(VnaMeasuredPoint[] points, double freqHz)
        {
            if (points == null) return null;
            for (int i = 0; i < points.Length; i++)
            {
                VnaMeasuredPoint point = points[i];
                if (point != null && !point.Absent
                    && Math.Abs(point.FreqHz - freqHz) <= 1e-6 * Math.Max(1.0, freqHz))
                    return point;
            }
            return null;
        }

        private string AskNumber(string prompt, string initial)
        {
            var dlg = new Enf.OcsFFT.App.Dialogs.InputDialog("Value", prompt, initial);
            return dlg.ShowDialog() == true ? dlg.Value : null;
        }

        private void OnSolveTxCal(object sender, RoutedEventArgs e)
        {
            try
            {
                VnaTransmissionSolveReport report = _txCal.Solve();
                Append("--- solve S21 ---");
                Append(report.Summary);
                for (int i = 0; i < report.Skipped.Count; i++) Append("  skipped: " + report.Skipped[i]);
                for (int i = 0; i < report.CheckPoints.Count; i++) Append("  check: " + report.CheckPoints[i]);
                // The solve just changed what the stored S21 measurement means.
                RedrawCharts();
            }
            catch (Exception ex) { Append("S21 solve failed: " + ex.Message); }
        }

        // ---------------------------------------------------------------
        // output
        // ---------------------------------------------------------------

        // ==================================================================
        // CHARTS
        //
        // Two drawings of the same run: the reflection seen on a Smith
        // chart, and S11/S21 against frequency. Both are drawn from
        // whatever is actually in _lastSet/_lastMeasurement, and each
        // series says in its label whether a calibration touched it and
        // whether a check standard certified it — a green line that means
        // "corrected" and another green line that means "corrected and
        // proven" must not look the same.
        // ==================================================================

        private readonly List<RfTrace> _traces = new List<RfTrace>();

        /// <summary>
        /// Build the plotted series from the last measurements. The rules
        /// (what counts as certified, what happens to a frequency with no
        /// terms) live in RfChartGeometry so they can be tested; this only
        /// supplies the data and the checkbox state.
        /// </summary>
        private void RebuildTraces()
        {
            _traces.Clear();
            _tracesZ0 = Parse("Z0", Z0Box.Text, 50.0);
            if (!(_tracesZ0 > 0.0)) _tracesZ0 = 50.0;
            bool wantCal = ShowCalibratedChk == null || ShowCalibratedChk.IsChecked == true;
            bool wantRaw = ShowRawChk != null && ShowRawChk.IsChecked == true;

            int gap11 = 0, gap21 = 0;
            if (_lastMeasurement != null)
                _traces.AddRange(RfChartGeometry.BuildReflectionTraces(
                    _lastMeasurement.S11, _cal, wantRaw, wantCal, out gap11));
            if (_lastTransmission != null)
                _traces.AddRange(RfChartGeometry.BuildTransmissionTraces(
                    _lastTransmission.S21, _txCal, wantRaw, wantCal, out gap21));
            _uncalibratedGaps = gap11 + gap21;
        }

        private int _uncalibratedGaps;

        // ==================================================================
        // R690: TIME-DOMAIN GATING
        //
        // A TDR trace shows three discontinuities added together. A gate
        // removes all but one by DELAY, and that is the difference between a
        // picture and a measurement. The gate is run on the last measured set,
        // and every number it has to assume -- the gate's centre and width, the
        // resolution the sweep can actually support -- is reported rather than
        // implied, because a gated trace is a DIFFERENT device and the user has
        // to be told so.
        // ==================================================================
        private void OnGateTimeDomain(object sender, System.Windows.RoutedEventArgs e)
        {
            if (_lastSet == null)
            {
                Append("Gate: there is no measured S11 yet. Run a sweep first.");
                return;
            }
            if (_lastSet.FreqHz == null || _lastSet.FreqHz.Length < 8)
            {
                Append("Gate: the sweep has " + (_lastSet.FreqHz == null ? 0 : _lastSet.FreqHz.Length)
                    + " point(s). Gating needs at least 8, because delay resolution is 1/bandwidth.");
                return;
            }

            // The gate is placed on the STRONGEST reflection to begin with: that
            // is the one a user is almost always isolating, and guessing anywhere
            // else would hide the only discontinuity that is easy to see.
            double strongest = 0.0;
            for (int i = 0; i < _lastSet.FreqHz.Length; i++)
                if (_lastSet.S[i, 0, 0].Magnitude > strongest) strongest = _lastSet.S[i, 0, 0].Magnitude;
            if (!(strongest > 0.0))
            {
                Append("Gate: S11 is identically zero -- there is nothing to isolate.");
                return;
            }

            double df = _lastSet.FreqHz[1] - _lastSet.FreqHz[0];
            double recordSeconds = 1.0 / df;

            // Where to put the gate: on the STRONGEST reflection. A first gate
            // centred on 0 would isolate the connector at the reference plane and
            // miss the fault the user is looking at, which is the one thing a
            // one-click gate must not do. The ENGINE reports the peak delay of
            // the impulse response it already computed, so this is not a second
            // argmax over a circular axis written here by hand.
            double span = recordSeconds * 0.02;
            double taper = recordSeconds * 0.02;
            double centreGuess = 0.0;

            VnaGateResult gate;
            try
            {
                // First pass: a gate wide enough to keep almost the whole record,
                // and clearly INSIDE it -- flat 0.40 + taper 0.02 = 0.42 of a
                // period, against 0.50 available. Sitting at 0.495 to dodge the
                // edge flag would be luck rather than design, and the flag would
                // start firing the day someone decimated the sweep.
                VnaGateResult whole = RfVnaTimeGating.Gate(_lastSet, new VnaGateRequest
                {
                    CenterSeconds = 0.0,
                    SpanSeconds = recordSeconds * 0.40,
                    TransitionSeconds = recordSeconds * 0.02,
                    Shape = VnaGateShape.Hann,
                    BandPass = true
                });
                centreGuess = whole.PeakDelaySeconds;

                gate = RfVnaTimeGating.Gate(_lastSet, new VnaGateRequest
                {
                    CenterSeconds = centreGuess,
                    SpanSeconds = span,
                    TransitionSeconds = taper,
                    Shape = VnaGateShape.Hann,
                    BandPass = true
                });
            }
            catch (VnaGatingException ex)
            {
                Append("Gate refused: " + ex.Message);
                return;
            }

            Append(gate.Summary);
            Append("  gate centred on the largest reflection, at "
                + (centreGuess * 1e9).ToString("G4") + " ns");
            Append("  gate kept " + (gate.EnergyRetained * 100.0).ToString("F1") + "% of the impulse energy");
            Append("  the delay resolution of THIS sweep is "
                + (gate.DelayResolutionSeconds * 1e9).ToString("G4") + " ns"
                + (gate.GateTouchesRecordEdge
                    ? "  -- and the gate reaches the end of the record, so widen the sweep"
                    : ""));
        }

        private double _tracesZ0 = 50.0;

        private void RedrawCharts()
        {
            if (SmithCanvas == null) return;
            RebuildTraces();
            DrawSmith();
            DrawSparamVsFrequency();

            if (ChartTitle != null)
                ChartTitle.Text = _traces.Count == 0
                    ? "Charts — nothing measured yet"
                    : "Charts — drag to zoom is not enabled; Clear charts resets";
            int absent11 = 0, absent21 = 0;
            if (_lastMeasurement != null && _lastMeasurement.S11 != null)
                for (int i = 0; i < _lastMeasurement.S11.Length; i++)
                    if (_lastMeasurement.S11[i] == null || _lastMeasurement.S11[i].Absent) absent11++;
            if (_lastTransmission != null && _lastTransmission.S21 != null)
                for (int i = 0; i < _lastTransmission.S21.Length; i++)
                    if (_lastTransmission.S21[i] == null || _lastTransmission.S21[i].Absent) absent21++;
            if (ChartNote != null)
            {
                var parts = new List<string>();
                if (absent11 + absent21 > 0)
                    parts.Add((absent11 + absent21) + " point(s) absent (not drawn; the log says why)");
                if (_uncalibratedGaps > 0)
                    parts.Add(_uncalibratedGaps + " point(s) left out of the calibrated curve (no terms there — not interpolated)");
                ChartNote.Text = string.Join("; ", parts.ToArray());
            }
        }

        /// <summary>
        /// The Smith chart. Unlike the simulated tab's drawing, real loads
        /// sit far from the centre, so the grid is scaled out until the
        /// whole track fits: an antenna at |Γ| = 0.98 must be visible, not
        /// clipped into looking like a matched load.
        /// </summary>
        private void DrawSmith()
        {
            Canvas cv = SmithCanvas;
            cv.Children.Clear();
            double w = cv.ActualWidth > 60 ? cv.ActualWidth : 420.0;
            double h = cv.ActualHeight > 60 ? cv.ActualHeight : 220.0;

            // The scaling rule lives in RfChartGeometry.Fit: fit the whole
            // locus, and never zoom past |Γ| = 1.02.
            SmithMap map = SmithMap.Fit(w, h, RfChartGeometry.NeededMagnitude(_traces));
            double scale = map.Scale;
            double cx = map.CenterX, cy = map.CenterY;
            // The half-extent the map fitted itself into. SmithMap keeps the
            // scale and the centre; the grid lines need the box they span.
            double half = scale * map.Needed;

            var grid = new SolidColorBrush(Color.FromArgb(70, 120, 150, 185));
            var unit = new SolidColorBrush(Color.FromArgb(210, 130, 175, 215));
            var axis = new SolidColorBrush(Color.FromArgb(110, 120, 150, 185));

            // Real-axis line and the r = const circles that fit on screen.
            cv.Children.Add(Line(cx - half, cy, cx + half, cy, axis, 1));
            double[] rVals = { 0.0, 0.2, 0.5, 1.0, 2.0, 5.0 };
            foreach (double r in rVals)
            {
                double cr = scale / (1.0 + r);
                double ccx = cx + scale * r / (1.0 + r);
                if (cr > half * 1.5) continue;
                Ellipse e = new Ellipse
                {
                    Width = 2 * cr, Height = 2 * cr,
                    Stroke = grid, StrokeThickness = 1
                };
                Canvas.SetLeft(e, ccx - cr); Canvas.SetTop(e, cy - cr);
                cv.Children.Add(e);
            }
            double[] xVals = { 0.2, 0.5, 1.0, 2.0 };
            foreach (double x in xVals)
            {
                double cr = scale / x;
                Ellipse e = new Ellipse
                {
                    Width = 2 * cr, Height = 2 * cr,
                    Stroke = grid, StrokeThickness = 1
                };
                Canvas.SetLeft(e, cx + scale - cr); Canvas.SetTop(e, cy - cr);
                cv.Children.Add(e);
            }
            // The unit circle, drawn thicker: |Γ| = 1 is the only absolute
            // reference on this chart, so it stays put while the grid scales.
            Ellipse uc = new Ellipse { Width = 2 * scale, Height = 2 * scale, Stroke = unit, StrokeThickness = 1.6 };
            Canvas.SetLeft(uc, cx - scale); Canvas.SetTop(uc, cy - scale);
            cv.Children.Add(uc);

            // Traces: the first one drawn is the widest, so raw sits under
            // the calibrated line instead of hiding it.
            for (int t = 0; t < _traces.Count; t++)
            {
                RfTrace tr = _traces[t];
                if (tr.Kind != RfTraceKind.RawReflection && tr.Kind != RfTraceKind.CalReflection) continue;
                bool isCal = tr.Kind == RfTraceKind.CalReflection;
                Brush pen = isCal
                    ? (tr.Label.IndexOf("FAILED", StringComparison.Ordinal) >= 0
                        ? new SolidColorBrush(Color.FromRgb(240, 80, 80))
                        : tr.Label.IndexOf("no check", StringComparison.Ordinal) >= 0
                            ? new SolidColorBrush(Color.FromRgb(240, 190, 70))
                            : new SolidColorBrush(Color.FromRgb(0, 210, 225)))
                    : new SolidColorBrush(Color.FromArgb(160, 190, 190, 195));

                Point prev = new Point(double.NaN, double.NaN);
                for (int i = 0; i < tr.Values.Length; i++)
                {
                    System.Numerics.Complex g = tr.Values[i];
                    if (double.IsNaN(g.Real) || double.IsNaN(g.Imaginary)) { prev = new Point(double.NaN, double.NaN); continue; }
                    double px = cx + g.Real * scale, py = cy - g.Imaginary * scale;
                    // Points beyond the drawn grid are still worth showing at
                    // the edge with the honest note that they are clipped.
                    if (!double.IsNaN(prev.X))
                        cv.Children.Add(Line(prev.X, prev.Y, px, py, pen, isCal ? 2.2 : 1.2));
                    prev = new Point(px, py);
                }
                // Frequency direction markers: start = filled, end = ring.
                if (tr.Values.Length > 0)
                {
                    System.Numerics.Complex g0 = tr.Values[0], g1 = tr.Values[tr.Values.Length - 1];
                    cv.Children.Add(Dot(cx + g0.Real * scale, cy - g0.Imaginary * scale, 4.0, pen, true));
                    cv.Children.Add(Dot(cx + g1.Real * scale, cy - g1.Imaginary * scale, 4.5, pen, false));
                }
            }

            // Legend, top-left, in words rather than colours alone.
            double ly = 6;
            var tb = new TextBlock
            {
                Text = "SMITH  |Γ| = 1 outer, r circles 0, 0.2, 0.5, 1, 2, 5",
                FontSize = 10.5, Opacity = 0.8, Margin = new Thickness(6, ly, 0, 0)
            };
            Canvas.SetLeft(tb, 0); Canvas.SetTop(tb, 0);
            cv.Children.Add(tb);
            ly += 15;
            foreach (RfTrace tr in _traces)
            {
                if (tr.Kind != RfTraceKind.RawReflection && tr.Kind != RfTraceKind.CalReflection) continue;
                Brush col = tr.Kind == RfTraceKind.CalReflection
                    ? (tr.Label.IndexOf("FAILED", StringComparison.Ordinal) >= 0
                        ? new SolidColorBrush(Color.FromRgb(240, 80, 80))
                        : tr.Label.IndexOf("no check", StringComparison.Ordinal) >= 0
                            ? new SolidColorBrush(Color.FromRgb(240, 190, 70))
                            : new SolidColorBrush(Color.FromRgb(0, 210, 225)))
                    : new SolidColorBrush(Color.FromArgb(160, 190, 190, 195));
                var row = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(6, 0, 0, 0) };
                row.Children.Add(new Rectangle { Width = 14, Height = 3, Fill = col, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 5, 0) });
                row.Children.Add(new TextBlock { Text = tr.Label, FontSize = 10.5, Opacity = 0.85 });
                Canvas.SetLeft(row, 0); Canvas.SetTop(row, ly);
                cv.Children.Add(row);
                ly += 15;
            }
        }

        private static Line Line(double x1, double y1, double x2, double y2, Brush b, double th)
        {
            return new Line { X1 = x1, Y1 = y1, X2 = x2, Y2 = y2, Stroke = b, StrokeThickness = th };
        }

        private static Ellipse Dot(double x, double y, double r, Brush b, bool filled)
        {
            var e = new Ellipse
            {
                Width = 2 * r, Height = 2 * r,
                Stroke = b, StrokeThickness = 1.6,
                Fill = filled ? b : null
            };
            Canvas.SetLeft(e, x - r); Canvas.SetTop(e, y - r);
            return e;
        }

        /// <summary>
        /// S11 return loss and S21 insertion loss against frequency — the
        /// two curves someone actually tunes an antenna against. Both are
        /// drawn as -dB, so "higher is better" on both.
        /// </summary>
        private void DrawSparamVsFrequency()
        {
            if (SparamPlot == null) return;
            // When a design comparison is on screen it answers the question the
            // user just asked; the raw sweep would overwrite it.
            if (_comparison != null && _comparison.Comparable)
            {
                DrawComparison();
                return;
            }
            SparamPlot.ClearAll();
            SparamPlot.SetAxisStyle("Frequency (Hz)", "Return / insertion loss (-dB)", AxisTickStyle.Si, AxisTickStyle.Plain);

            int slot = 0;
            foreach (RfTrace tr in _traces)
            {
                // Mag above 1 stays negative dB: it is a real result, not
                // something to clamp away (see RfChartGeometry.LossDb).
                double[] ys = RfChartGeometry.LossDbSeries(tr.Values);
                SparamPlot.SetParametricData(slot, tr.FreqHz, ys);
                SparamPlot.SetSeriesLabel(slot, RfChartGeometry.ShortLabel(tr));
                // Raw series get gaps drawn so a measured point is never
                // implied between two frequencies that were not measured.
                SparamPlot.SetGapMode(slot, true);
                slot++;
            }
            if (slot == 0)
                SparamPlot.SetAxisStyle("Frequency (Hz)", "nothing measured", AxisTickStyle.Si, AxisTickStyle.Plain);
            SparamPlot.ZoomExtents();
        }

        private void OnChartOptionChanged(object sender, RoutedEventArgs e)
        {
            RedrawCharts();
        }

        private void OnSmithCanvasResize(object sender, SizeChangedEventArgs e)
        {
            DrawSmith();
        }

        private void OnClearCharts(object sender, RoutedEventArgs e)
        {
            _traces.Clear();
            if (SmithCanvas != null) SmithCanvas.Children.Clear();
            if (SparamPlot != null) SparamPlot.ClearAll();
            if (ChartTitle != null) ChartTitle.Text = "Charts — cleared (the measurements are still in the log)";
            if (ChartNote != null) ChartNote.Text = "";
        }

        private void OnSaveS1p(object sender, RoutedEventArgs e)
        {
            if (_lastSet == null)
            {
                Append("Nothing to save yet: measure the DUT first.");
                return;
            }
            try
            {
                var dlg = new SaveFileDialog
                {
                    Filter = "Touchstone 1-port (*.s1p)|*.s1p",
                    FileName = "vna_measured.s1p"
                };
                if (dlg.ShowDialog(this) != true) return;
                string text = TouchstoneParser.Write(_lastSet,
                    new TouchstoneParser.TouchstoneFileOptions
                    {
                        Version = TouchstoneParser.TouchstoneVersion.V1_1,
                        FreqUnit = TouchstoneParser.TouchstoneFreqUnit.HZ,
                        Format = TouchstoneParser.TouchstoneDataFormat.MA
                    });
                File.WriteAllText(dlg.FileName, text, new UTF8Encoding(false));
                Append("Saved " + IOPath.GetFileName(dlg.FileName) + " (" + _lastSet.FreqHz.Length + " point(s)). "
                    + "The file's comment block carries what this measurement was and was not.");
            }
            catch (Exception ex) { Append("Save failed: " + ex.Message); }
        }

        private void OnSaveS2p(object sender, RoutedEventArgs e)
        {
            if (_lastMeasurement == null || _lastTransmission == null)
            {
                Append("A 2-port file needs both an S11 run and an S21 run. Measure both first.");
                return;
            }
            try
            {
                string statement;
                SParameterSet twoPort;
                if (_lastReverseReflection != null || _lastReverseTransmission != null)
                {
                    twoPort = BuildMeasuredTwoPort();
                    if (twoPort == null) return;
                    statement = "Complete four-parameter assembly: S11, S21, reverse S12 and reverse S22 were measured separately. "
                        + "Only frequency points present in all four runs are written.";
                }
                else
                {
                    twoPort = RfVnaMeasurement.AssembleTwoPort(
                        _lastMeasurement, _lastTransmission,
                        Parse("Z0", Z0Box.Text, 50.0), true, out statement);
                }
                var dlg = new SaveFileDialog
                {
                    Filter = "Touchstone 2-port (*.s2p)|*.s2p",
                    FileName = "vna_measured.s2p"
                };
                if (dlg.ShowDialog(this) != true) return;
                string text = TouchstoneParser.Write(twoPort,
                    new TouchstoneParser.TouchstoneFileOptions
                    {
                        Version = TouchstoneParser.TouchstoneVersion.V2_0,
                        FreqUnit = TouchstoneParser.TouchstoneFreqUnit.HZ,
                        Format = TouchstoneParser.TouchstoneDataFormat.MA
                    });
                File.WriteAllText(dlg.FileName, text, new UTF8Encoding(false));
                Append("Saved " + IOPath.GetFileName(dlg.FileName) + " (" + twoPort.FreqHz.Length + " point(s)).");
                Append(statement);
            }
            catch (Exception ex) { Append("Save failed: " + ex.Message); }
        }

        private void OnSaveRecord(object sender, RoutedEventArgs e)
        {
            if (_lastMeasurement == null || _lastMeasurement.S11.Length == 0)
            {
                Append("Nothing to record yet: measure the DUT first.");
                return;
            }
            try
            {
                var dlg = new SaveFileDialog
                {
                    Filter = "Text record (*.txt)|*.txt",
                    FileName = "vna_measurement_record.txt"
                };
                if (dlg.ShowDialog(this) != true) return;
                var sb = new StringBuilder();
                sb.AppendLine("VNA MEASUREMENT RECORD");
                sb.AppendLine("======================");
                sb.AppendLine("Source: DAC/ADC two-channel capture (series-resistor reflection path)");
                sb.AppendLine("Calibration state: " + _cal.State);
                sb.AppendLine("S11 note: measured through a series reference resistor, converted to a");
                sb.AppendLine("          reflection coefficient by definition. This is not a travelling-wave");
                sb.AppendLine("          measurement; no directional coupler is present.");
                sb.AppendLine();
                for (int i = 0; i < _lastMeasurement.S11.Length; i++)
                {
                    if (_lastMeasurement.S11[i] == null || _lastMeasurement.S11[i].Absent) continue;
                    RfMeasurementRecord rec = _lastMeasurement.ToRecord(i, "S11 magnitude");
                    sb.AppendLine(rec.ToReportText());
                }
                File.WriteAllText(dlg.FileName, sb.ToString(), new UTF8Encoding(false));
                Append("Saved " + IOPath.GetFileName(dlg.FileName));
            }
            catch (Exception ex) { Append("Save failed: " + ex.Message); }
        }

        // ---- R692: write a SEALED evidence file for a lab answer ----------
        //
        // The report-quality record above is for a human to read. This one is
        // for the Lab Player to CONSUME, and it exists so that a student answer
        // can be Measured in the evidence sense without the student asserting
        // anything. Written from the same RfMeasurementRecord the report prints,
        // so the two documents cannot disagree about what was measured.
        private void OnSaveEvidence(object sender, RoutedEventArgs e)
        {
            if (_lastMeasurement == null || _lastMeasurement.S11 == null
                || _lastMeasurement.S11.Length == 0)
            {
                Append("Evidence: measure S11 first -- there is nothing to seal.");
                return;
            }
            // Find the first frequency that actually produced a point. Sealing a
            // file for an ABSENT measurement would be the exact opposite of this
            // button's purpose.
            int index = -1;
            for (int i = 0; i < _lastMeasurement.S11.Length; i++)
                if (_lastMeasurement.S11[i] != null && !_lastMeasurement.S11[i].Absent)
                { index = i; break; }
            if (index < 0)
            {
                Append("Evidence: every point in the sweep is absent; "
                    + "there is no measurement to seal.");
                return;
            }

            RfMeasurementRecord rec;
            try { rec = _lastMeasurement.ToRecord(index, "S11 magnitude"); }
            catch (Exception ex)
            {
                Append("Evidence: the record could not be built - " + ex.Message);
                return;
            }

            var file = new Enf.OcsFFT.Core.Education.LabEvidenceFile
            {
                Measurand = rec.Measurand,
                Value = rec.Value,
                Unit = rec.Unit,
                Instrument = "ENF board, series-resistor reflection path",
                InstrumentSerial = "",
                CalibrationState = _cal.State.ToString(),
                TakenAt = System.DateTime.UtcNow.ToString("yyyy-MM-dd HH:mm:ss",
                    CultureInfo.InvariantCulture),
                Caveat = "Measured through a series reference resistor and converted "
                    + "to a reflection coefficient by definition. This is NOT a "
                    + "travelling-wave measurement; no directional coupler is present.",
                CoverageFactor = rec.CoverageFactor
            };
            for (int i = 0; i < rec.Terms.Count; i++) file.Terms.Add(rec.Terms[i]);

            // A budget that is empty is recorded as EMPTY, not filled with a
            // plausible zero: the lab report must be able to show that no
            // uncertainty was declared for this number.
            file.Seal();
            string text = file.ToText();

            var dialog = new Microsoft.Win32.SaveFileDialog
            {
                Title = "Save the sealed evidence file (for the Lab Player)",
                Filter = "Evidence file (*.evidence)|*.evidence|Text file (*.txt)|*.txt|All files (*.*)|*.*",
                FileName = "s11-evidence.evidence"
            };
            if (dialog.ShowDialog(this) != true) return;
            try
            {
                System.IO.File.WriteAllText(dialog.FileName, text,
                    new System.Text.UTF8Encoding(false));
            }
            catch (Exception ex)
            {
                Append("Evidence: cannot write the file - " + ex.Message);
                return;
            }
            Append("Sealed evidence written: " + System.IO.Path.GetFileName(dialog.FileName));
            Append("  checksum " + file.Checksum
                + (file.Terms.Count == 0
                    ? "  -- with NO uncertainty terms: the file says so"
                    : "  -- with " + file.Terms.Count + " uncertainty term(s)"));
        }

        private void OnClose(object sender, RoutedEventArgs e)
        {
            Close();
        }

        // ---------------------------------------------------------------

        private static double Parse(string what, string text, double fallback)
        {
            string t = (text ?? "").Trim();
            if (t.Length == 0) return fallback;
            double v;
            if (double.TryParse(t, NumberStyles.Float, CultureInfo.InvariantCulture, out v)) return v;
            if (double.TryParse(t, NumberStyles.Float, CultureInfo.CurrentCulture, out v)) return v;
            throw new InvalidOperationException("The " + what + " value '" + t + "' is not a number.");
        }

        private static double ParseRequiredFinite(string what, string text)
        {
            if (string.IsNullOrWhiteSpace(text))
                throw new InvalidOperationException("The " + what + " value is required; cancel the dialog to abort instead.");
            double value = Parse(what, text, double.NaN);
            if (double.IsNaN(value) || double.IsInfinity(value))
                throw new InvalidOperationException("The " + what + " value must be finite.");
            return value;
        }

        /// <summary>Flat insertion loss plus a nondispersive electrical delay model.</summary>
        private static System.Numerics.Complex TransmissionFromLossAndDelay(
            double freqHz, double insertionLossDb, double delayNs)
        {
            if (!(freqHz > 0.0) || double.IsNaN(freqHz) || double.IsInfinity(freqHz))
                throw new InvalidOperationException("A known thru transmission needs a finite positive frequency.");
            double magnitude = Math.Pow(10.0, -insertionLossDb / 20.0);
            double phase = -2.0 * Math.PI * freqHz * delayNs * 1e-9;
            phase = Math.IEEERemainder(phase, 2.0 * Math.PI);
            if (!(magnitude > 0.0) || double.IsNaN(magnitude) || double.IsInfinity(magnitude)
                || double.IsNaN(phase) || double.IsInfinity(phase))
                throw new InvalidOperationException("The thru loss/delay does not produce a finite complex transmission.");
            return System.Numerics.Complex.FromPolarCoordinates(magnitude, phase);
        }

        private static string Hz(double hz)
        {
            if (hz >= 1e9) return (hz / 1e9).ToString("G6", CultureInfo.InvariantCulture) + " GHz";
            if (hz >= 1e6) return (hz / 1e6).ToString("G6", CultureInfo.InvariantCulture) + " MHz";
            if (hz >= 1e3) return (hz / 1e3).ToString("G6", CultureInfo.InvariantCulture) + " kHz";
            return hz.ToString("G6", CultureInfo.InvariantCulture) + " Hz";
        }

        /// <summary>A tiny view of a complex number for the log lines.</summary>
        private struct Complex99
        {
            public double Magnitude;
            public double PhaseDeg;
            public Complex99(System.Numerics.Complex c)
            {
                Magnitude = c.Magnitude;
                PhaseDeg = 180.0 / Math.PI * Math.Atan2(c.Imaginary, c.Real);
            }
        }
    }
}
