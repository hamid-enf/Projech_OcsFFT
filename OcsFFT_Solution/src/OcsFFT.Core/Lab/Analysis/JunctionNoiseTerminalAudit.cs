using System;
using System.Collections.Generic;
using System.Globalization;
using System.Numerics;
using System.Text;
using System.Threading;
using Enf.OcsFFT.Core.Lab.Domain;
namespace Enf.OcsFFT.Core.Lab.Solver
{
    public sealed class JunctionNoiseTerminalAuditPoint
    {
        public ComponentInstanceId Owner { get; internal set; }
        public double FrequencyHz { get; internal set; }
        public Complex AdmittanceSiemens { get; internal set; }
        public double JunctionShotInputDensity { get; internal set; }
        public double ShotTerminalDensity { get; internal set; }
        public double SeriesTerminalDensity { get; internal set; }
        public double TotalTerminalDensity { get; internal set; }
        public double ClassicalEquilibriumReference { get; internal set; }
        public double? EquilibriumRelativeDisagreement { get; internal set; }
        public bool ExactZeroBias { get; internal set; }
        public double JunctionCurrentAttenuation { get; internal set; }
    }
    public static class JunctionNoiseTerminalAudit
    {
        public static JunctionNoiseTerminalAuditPoint At(DiodeChargeBias bias, double frequency)
        {
            if (bias == null || bias.Charge == null || !double.IsFinite(frequency) || frequency <= 0 ||
                !double.IsFinite(bias.JunctionConductanceSiemens) || bias.JunctionConductanceSiemens <= 0 ||
                !double.IsFinite(bias.TemperatureKelvin) || bias.TemperatureKelvin <= 0 ||
                !double.IsFinite(bias.SeriesOhms) || bias.SeriesOhms < 0 ||
                !double.IsFinite(bias.SaturationAmperes) || bias.SaturationAmperes <= 0 ||
                !double.IsFinite(bias.Nvt) || bias.Nvt <= 0)
                throw new ArgumentException("Terminal audit requires accepted n=1 diffusion bias, positive g/T and positive frequency.");
            // This helper is invoked on report biases whose n=1 constraint was
            // enforced by network preparation. Reject inconsistent nVt explicitly.
            double vt = DiodeModel.Boltzmann * bias.TemperatureKelvin / DiodeModel.ElementaryCharge;
            if (Math.Abs(bias.Nvt / vt - 1) > 1e-12)
                throw new ArgumentException("Terminal diffusion-noise audit refuses non-unity emission.");
            var yj = JunctionNoiseAlgebra.C(new Complex(bias.JunctionConductanceSiemens, 2 * Math.PI * frequency * bias.Charge.TotalFarads));
            var factor = JunctionNoiseAlgebra.C(1 / (1 + bias.SeriesOhms * yj));
            var y = JunctionNoiseAlgebra.C(yj * factor);
            double forward = bias.SaturationAmperes * Math.Exp(bias.JunctionVolts / bias.Nvt);
            double shotInput = JunctionNoiseAlgebra.Positive(2 * DiodeModel.ElementaryCharge * (forward + bias.SaturationAmperes));
            double shot = JunctionNoiseAlgebra.Positive(shotInput * factor.Magnitude * factor.Magnitude);
            double series = JunctionNoiseAlgebra.Positive(4 * DiodeModel.Boltzmann * bias.TemperatureKelvin * bias.SeriesOhms * y.Magnitude * y.Magnitude);
            double total = JunctionNoiseAlgebra.Positive(shot + series);
            double reference = JunctionNoiseAlgebra.Positive(4 * DiodeModel.Boltzmann * bias.TemperatureKelvin * y.Real);
            bool zero = bias.JunctionVolts == 0;
            return new JunctionNoiseTerminalAuditPoint
            {
                Owner = bias.Owner,
                FrequencyHz = frequency,
                AdmittanceSiemens = y,
                JunctionShotInputDensity = shotInput,
                ShotTerminalDensity = shot,
                SeriesTerminalDensity = series,
                TotalTerminalDensity = total,
                ClassicalEquilibriumReference = reference,
                ExactZeroBias = zero,
                EquilibriumRelativeDisagreement = zero && reference > 0 ? (double?)(Math.Abs(total - reference) / reference) : null,
                JunctionCurrentAttenuation = factor.Magnitude
            };
        }
        public static IReadOnlyList<JunctionNoiseTerminalAuditPoint> Sample(JunctionNoiseReport report,
            CancellationToken cancellation = default(CancellationToken))
        {
            if (report == null)
                throw new ArgumentNullException(nameof(report));
            report.Validate(cancellation);
            var result = new List<JunctionNoiseTerminalAuditPoint>();
            foreach (var point in report.Points)
                foreach (var bias in report.Biases)
                {
                    cancellation.ThrowIfCancellationRequested();
                    var audit = At(bias, point.FrequencyHz);
                    if (audit.EquilibriumRelativeDisagreement.HasValue && audit.EquilibriumRelativeDisagreement.Value > 1e-8)
                        throw new InvalidOperationException("Zero-bias internal shot/Rs source pair violates classical 4kT Re(Y) identity.");
                    result.Add(audit);
                }
            return result.AsReadOnly();
        }
        private static string N(double value)
        {
            return value.ToString("G17", CultureInfo.InvariantCulture);
        }
        public static string ToCsv(JunctionNoiseReport report, CancellationToken cancellation = default(CancellationToken))
        {
            var rows = Sample(report, cancellation);
            var csv = new StringBuilder("# Local SHORT-CIRCUIT terminal Norton density: NOT an additional source to be added to the already expanded network\n");
            csv.AppendLine("# 4kT Re(Y) comparison applies only to exactly zero junction bias. Under bias it is a reference, not an expected noise identity.");
            csv.AppendLine("owner,frequency_Hz,Y_real_S,Y_imag_S,junction_shot_A2_per_Hz,shot_terminal_A2_per_Hz,Rs_terminal_A2_per_Hz,total_terminal_A2_per_Hz,4kT_ReY_A2_per_Hz,exact_zero_bias,equilibrium_relative_disagreement,junction_current_attenuation");
            foreach (var row in rows)
            {
                string id = row.Owner.Value;
                if (id.Length > 0 && "=+-@".IndexOf(id[0]) >= 0)
                    id = "'" + id;
                csv.Append('"').Append(id.Replace("\"", "\"\"")).Append("\",").Append(N(row.FrequencyHz)).Append(',')
                    .Append(N(row.AdmittanceSiemens.Real)).Append(',').Append(N(row.AdmittanceSiemens.Imaginary)).Append(',')
                    .Append(N(row.JunctionShotInputDensity)).Append(',').Append(N(row.ShotTerminalDensity)).Append(',')
                    .Append(N(row.SeriesTerminalDensity)).Append(',').Append(N(row.TotalTerminalDensity)).Append(',')
                    .Append(N(row.ClassicalEquilibriumReference)).Append(',').Append(row.ExactZeroBias ? 1 : 0).Append(',')
                    .Append(row.EquilibriumRelativeDisagreement.HasValue ? N(row.EquilibriumRelativeDisagreement.Value) : "undefined")
                    .Append(',').Append(N(row.JunctionCurrentAttenuation)).AppendLine();
            }
            return csv.ToString();
        }
    }
}
