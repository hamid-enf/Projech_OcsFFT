// =====================================================================
// ENF OcsFFT — App / Dialogs / RfMeasurementInputDialog
// ---------------------------------------------------------------------
// Collects the facts that surround a measurement: what was measured,
// with which instrument, against which calibration, in what room, and
// with what uncertainty. It then builds a Core RfMeasurementRecord.
//
// Deliberate restriction: the dialog cannot conjure an uncertainty
// term. Type A comes from the data itself (residual scatter of |S11|
// about its sweep mean, s/sqrt(n)); Type B comes from a number the
// user reads off a datasheet. If neither is available the record is
// built with an empty budget and prints "NOT DECLARED".
// =====================================================================

using System;
using System.Globalization;
using System.Windows;
using Enf.OcsFFT.Core.Rf;

namespace Enf.OcsFFT.App.Dialogs
{
    public partial class RfMeasurementInputDialog : Window
    {
        private readonly SParameterSet _set;

        public RfMeasurementInputDialog(Window owner, SParameterSet set)
        {
            InitializeComponent();
            _set = set;
            if (owner != null) Owner = owner;

            MeasurandBox.Text = "|S" + (set != null && set.Ports >= 2 ? "21" : "11") + "| of the loaded network";
            PreviewText.Text = set == null
                ? "No S-parameter set is loaded."
                : string.Format(CultureInfo.InvariantCulture,
                    "Data: {0} port(s), {1} frequency point(s).", set.Ports, set.FreqHz == null ? 0 : set.FreqHz.Length);
        }

        /// <summary>The record described by the dialog fields. Type A scatter is
        /// computed from the data; nothing else is assumed.</summary>
        public RfMeasurementRecord BuildRecord(SParameterSet set)
        {
            var rec = new RfMeasurementRecord
            {
                Measurand = MeasurandBox.Text ?? "",
                Unit = "dB",
                Value = double.NaN,
                Conditions = new MeasurementConditions
                {
                    Instrument = (InstrumentBox.Text ?? "").Trim(),
                    InstrumentSerial = (SerialBox.Text ?? "").Trim(),
                    CalibrationOf = (CalibrationBox.Text ?? "").Trim(),
                    CalibrationDueUtc = (CalDueBox.Text ?? "").Trim(),
                    Operator = (OperatorBox.Text ?? "").Trim(),
                    Laboratory = (LabBox.Text ?? "").Trim(),
                    Notes = (NotesBox.Text ?? "").Trim(),
                    AcquiredUtc = DateTime.UtcNow
                }
            };

            double temp;
            if (TryParseDouble(TempBox.Text, out temp)) rec.Conditions.TemperatureC = temp;
            double rh;
            if (TryParseDouble(HumidityBox.Text, out rh)) rec.Conditions.HumidityPct = rh;

            // The value is the mean |S11| in dB across the sweep, which is what the
            // measurand line claims. If there is no data, the value stays NaN.
            double[] magDb = RfSweepStatistics.ReflectionMagnitudeDb(set);
            double mean = RfSweepStatistics.Mean(magDb);
            if (!double.IsNaN(mean)) rec.Value = mean;

            // Type A: scatter of the data about its own mean. A perfectly flat sweep
            // yields almost no scatter, which is honest — a single sweep does not
            // repeat itself, so it cannot show measurement noise.
            if (ScatterCheck.IsChecked == true)
            {
                UncertaintyTerm typeA = RfSweepStatistics.TypeATerm(
                    "sweep scatter of " + rec.Measurand, magDb, "dB");
                if (typeA != null) rec.Terms.Add(typeA);
            }

            // Type B: the user's datasheet number, converted a/sqrt(3). Blank means
            // the term does not exist, not that it is zero.
            double levelAcc;
            if (TryParseDouble(LevelAccuracyBox.Text, out levelAcc) && levelAcc > 0.0)
            {
                rec.Terms.Add(UncertaintyTerm.FromRectangular(
                    "source level accuracy", levelAcc, "dB", "user-supplied datasheet figure"));
            }

            double k;
            if (TryParseDouble(CoverageBox.Text, out k) && k > 0.0) rec.CoverageFactor = k;
            return rec;
        }

        /// <summary>Invariant first, then the user's own culture: a lab in Tehran and a
        /// lab in Berlin both type numbers the way their keyboard does.</summary>
        private static bool TryParseDouble(string text, out double value)
        {
            string t = (text ?? "").Trim();
            if (t.Length == 0) { value = double.NaN; return false; }
            if (double.TryParse(t, NumberStyles.Float, CultureInfo.InvariantCulture, out value)) return true;
            return double.TryParse(t, NumberStyles.Float, CultureInfo.CurrentCulture, out value);
        }

        private void OnOk(object sender, RoutedEventArgs e)
        {
            DialogResult = true;
            Close();
        }

        private void OnCancel(object sender, RoutedEventArgs e)
        {
            DialogResult = false;
            Close();
        }
    }
}
