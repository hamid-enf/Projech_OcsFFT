using System;
using System.Collections.Generic;
using System.Globalization;
using System.Numerics;
using System.Text;
using System.Threading;
using Enf.OcsFFT.Core.Lab.Domain;
namespace Enf.OcsFFT.Core.Lab.Solver
{
    public sealed class DiodeChargeFrequencyDiagnostic
    {
        public ComponentInstanceId Owner { get; internal set; }
        public double FrequencyHz { get; internal set; }
        public double JunctionConductanceSiemens { get; internal set; }
        public double SusceptanceSiemens { get; internal set; }
        public double ChargeToConductionRatio { get; internal set; }
        public double JunctionAttenuation { get; internal set; }
        public double TerminalRealSiemens { get; internal set; }
        public double TerminalImaginarySiemens { get; internal set; }
        public double EffectiveTerminalFarads { get; internal set; }
        public double TerminalImpedanceRealOhms { get; internal set; }
        public double TerminalImpedanceImaginaryOhms { get; internal set; }
        public double SeriesLossFraction { get; internal set; }
        public double JunctionLossFraction { get; internal set; }
        public double? JunctionEqualCurrentFrequencyHz { get; internal set; }
        public double? SeriesShieldingCornerHz { get; internal set; }
    }
    public sealed class DiodeChargeBandDiagnostic
    {
        public double FirstHz { get; internal set; }
        public double LastHz { get; internal set; }
        public int Samples { get; internal set; }
        public double MaximumComplexChangeVolts { get; internal set; }
        public double MaximumChangeAtHz { get; internal set; }
        public double? MaximumRelativeChangePercent { get; internal set; }
        public double? MaximumRelativeChangeAtHz { get; internal set; }
        public double? MaximumAbsolutePhaseDegrees { get; internal set; }
        public double? MaximumPhaseAtHz { get; internal set; }
        public int RelativeQualifiedSamples { get; internal set; }
        public int PhaseQualifiedSamples { get; internal set; }
        public int ExcursionViolations { get; internal set; }
        public double MaximumRelativeMnaResidual { get; internal set; }
    }
    public static class DiodeChargeDiagnostics
    {
        private static double F(double value)
        {
            return ElectrothermalMapCircuit.Finite(value, "diode charge diagnostic");
        }
        public static DiodeChargeFrequencyDiagnostic At(DiodeChargeBias bias, double frequency)
        {
            if (bias == null || bias.Charge == null || !double.IsFinite(frequency) || frequency <= 0 ||
                !double.IsFinite(bias.JunctionConductanceSiemens) || bias.JunctionConductanceSiemens <= 0 ||
                !double.IsFinite(bias.SeriesOhms) || bias.SeriesOhms < 0 ||
                !double.IsFinite(bias.Charge.TotalFarads) || bias.Charge.TotalFarads < 0)
                throw new ArgumentException("Charge frequency diagnostic requires positive junction g and passive finite coefficients.");
            double g = bias.JunctionConductanceSiemens;
            double c = bias.Charge.TotalFarads;
            double rs = bias.SeriesOhms;
            double omega = F(2 * Math.PI * frequency);
            double b = F(omega * c);
            Complex yj = new Complex(g, b);
            Complex divider = ThermalComplexSystem.Finite(1 / (1 + rs * yj));
            Complex y = ThermalComplexSystem.Finite(yj * divider);
            Complex z = ThermalComplexSystem.Finite(rs + 1 / yj);
            double seriesLoss = F(rs * yj.Magnitude * yj.Magnitude);
            double total = F(seriesLoss + g);
            return new DiodeChargeFrequencyDiagnostic
            {
                Owner = bias.Owner,
                FrequencyHz = frequency,
                JunctionConductanceSiemens = g,
                SusceptanceSiemens = b,
                ChargeToConductionRatio = F(b / g),
                JunctionAttenuation = F(divider.Magnitude),
                TerminalRealSiemens = y.Real,
                TerminalImaginarySiemens = y.Imaginary,
                EffectiveTerminalFarads = F(y.Imaginary / omega),
                TerminalImpedanceRealOhms = z.Real,
                TerminalImpedanceImaginaryOhms = z.Imaginary,
                SeriesLossFraction = F(seriesLoss / total),
                JunctionLossFraction = F(g / total),
                JunctionEqualCurrentFrequencyHz = c > 0 ? (double?)F(g / (2 * Math.PI * c)) : null,
                SeriesShieldingCornerHz = c > 0 && rs > 0 ? (double?)F((1 + rs * g) / (2 * Math.PI * rs * c)) : null
            };
        }
        public static IReadOnlyList<DiodeChargeBandDiagnostic> Bands(DiodeChargeAcReport report, int count,
            CancellationToken cancellation = default(CancellationToken))
        {
            if (report == null || count < 1 || count > 128)
                throw new ArgumentException("Charge diagnostics use 1..128 disjoint sampled frequency groups.");
            report.Validate(cancellation);
            if (count > report.Points.Count)
                throw new ArgumentException("Do not request more sampled groups than retained frequencies.");
            var rows = new List<DiodeChargeBandDiagnostic>();
            for (int group = 0; group < count; group++)
            {
                cancellation.ThrowIfCancellationRequested();
                int first = group * report.Points.Count / count;
                int stop = (group + 1) * report.Points.Count / count;
                var row = new DiodeChargeBandDiagnostic
                {
                    FirstHz = report.Points[first].FrequencyHz,
                    LastHz = report.Points[stop - 1].FrequencyHz,
                    Samples = stop - first,
                    MaximumChangeAtHz = report.Points[first].FrequencyHz
                };
                for (int i = first; i < stop; i++)
                {
                    var point = report.Points[i];
                    if (point.ComplexChangeVolts > row.MaximumComplexChangeVolts)
                    {
                        row.MaximumComplexChangeVolts = point.ComplexChangeVolts;
                        row.MaximumChangeAtHz = point.FrequencyHz;
                    }
                    if (point.RelativeComplexChangePercent.HasValue)
                    {
                        row.RelativeQualifiedSamples++;
                        if (!row.MaximumRelativeChangePercent.HasValue || point.RelativeComplexChangePercent > row.MaximumRelativeChangePercent)
                        {
                            row.MaximumRelativeChangePercent = point.RelativeComplexChangePercent;
                            row.MaximumRelativeChangeAtHz = point.FrequencyHz;
                        }
                    }
                    if (point.PrincipalPhaseChangeDegrees.HasValue)
                    {
                        row.PhaseQualifiedSamples++;
                        double absolute = Math.Abs(point.PrincipalPhaseChangeDegrees.Value);
                        if (!row.MaximumAbsolutePhaseDegrees.HasValue || absolute > row.MaximumAbsolutePhaseDegrees)
                        {
                            row.MaximumAbsolutePhaseDegrees = absolute;
                            row.MaximumPhaseAtHz = point.FrequencyHz;
                        }
                    }
                    if (!point.AllExcursionChecksMet)
                        row.ExcursionViolations++;
                    row.MaximumRelativeMnaResidual = Math.Max(row.MaximumRelativeMnaResidual, point.MaximumRelativeMnaResidual);
                }
                rows.Add(row);
            }
            return rows.AsReadOnly();
        }
        private static string N(double value)
        {
            return value.ToString("G17", CultureInfo.InvariantCulture);
        }
        private static string O(double? value)
        {
            return value.HasValue ? N(value.Value) : "undefined";
        }
        private static string Id(ComponentInstanceId owner)
        {
            string value = owner.Value;
            if (value.Length > 0 && "=+-@".IndexOf(value[0]) >= 0)
                value = "'" + value;
            return "\"" + value.Replace("\"", "\"\"") + "\"";
        }
        public static string ToCsv(DiodeChargeAcReport report, int groups,
            CancellationToken cancellation = default(CancellationToken))
        {
            var bands = Bands(report, groups, cancellation);
            var csv = new StringBuilder("# Sampled diagnostic groups; not integrated noise, not continuous maxima or calibrated device bandwidth\n");
            csv.AppendLine("first_Hz,last_Hz,samples,max_complex_delta_V,delta_at_Hz,max_relative_percent,relative_at_Hz,max_abs_phase_deg,phase_at_Hz,relative_qualified,phase_qualified,excursion_violations,max_MNA_residual");
            foreach (var row in bands)
                csv.Append(N(row.FirstHz)).Append(',').Append(N(row.LastHz)).Append(',').Append(row.Samples).Append(',')
                    .Append(N(row.MaximumComplexChangeVolts)).Append(',').Append(N(row.MaximumChangeAtHz)).Append(',')
                    .Append(O(row.MaximumRelativeChangePercent)).Append(',').Append(O(row.MaximumRelativeChangeAtHz)).Append(',')
                    .Append(O(row.MaximumAbsolutePhaseDegrees)).Append(',').Append(O(row.MaximumPhaseAtHz)).Append(',')
                    .Append(row.RelativeQualifiedSamples).Append(',').Append(row.PhaseQualifiedSamples).Append(',')
                    .Append(row.ExcursionViolations).Append(',').Append(N(row.MaximumRelativeMnaResidual)).AppendLine();
            csv.AppendLine("owner,frequency_Hz,gj_S,wC_S,charge_to_conduction,junction_attenuation,Y_real_S,Y_imag_S,effective_terminal_F,Z_real_ohm,Z_imag_ohm,Rs_loss_fraction,junction_loss_fraction,junction_equal_current_Hz,internal_series_corner_Hz");
            foreach (var point in report.Points)
                foreach (var bias in report.Biases)
                {
                    cancellation.ThrowIfCancellationRequested();
                    var row = At(bias, point.FrequencyHz);
                    csv.Append(Id(row.Owner)).Append(',').Append(N(row.FrequencyHz)).Append(',').Append(N(row.JunctionConductanceSiemens)).Append(',')
                        .Append(N(row.SusceptanceSiemens)).Append(',').Append(N(row.ChargeToConductionRatio)).Append(',')
                        .Append(N(row.JunctionAttenuation)).Append(',').Append(N(row.TerminalRealSiemens)).Append(',')
                        .Append(N(row.TerminalImaginarySiemens)).Append(',').Append(N(row.EffectiveTerminalFarads)).Append(',')
                        .Append(N(row.TerminalImpedanceRealOhms)).Append(',').Append(N(row.TerminalImpedanceImaginaryOhms)).Append(',')
                        .Append(N(row.SeriesLossFraction)).Append(',').Append(N(row.JunctionLossFraction)).Append(',')
                        .Append(O(row.JunctionEqualCurrentFrequencyHz)).Append(',').Append(O(row.SeriesShieldingCornerHz)).AppendLine();
                }
            return csv.ToString();
        }
    }
}
