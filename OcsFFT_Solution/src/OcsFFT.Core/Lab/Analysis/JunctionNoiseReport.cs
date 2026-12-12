using System;
using System.Globalization;
using System.Numerics;
using System.Text;
using System.Threading;
namespace Enf.OcsFFT.Core.Lab.Solver
{
    public sealed partial class JunctionNoiseReport
    {
        private static string N(double value)
        {
            return value.ToString("G17", CultureInfo.InvariantCulture);
        }
        private static string O(double? value)
        {
            return value.HasValue ? N(value.Value) : "undefined";
        }
        private static string Q(string value)
        {
            value = value ?? "";
            string trimmed = value.TrimStart();
            if (trimmed.Length > 0 && "=+-@".IndexOf(trimmed[0]) >= 0)
                value = "'" + value;
            return "\"" + value.Replace("\"", "\"\"") + "\"";
        }
        private static string Pair(Complex value)
        {
            return N(value.Real) + "," + N(value.Imaginary);
        }
        private static string PowerFields(JunctionNoisePower value)
        {
            return N(value.A) + "," + N(value.B) + "," + Pair(value.Cross) + "," + N(value.Difference) + "," +
                O(value.Coherence) + "," + O(value.CrossPhaseDegrees);
        }
        private static void Describe(StringBuilder text, string title, JunctionNoisePower value)
        {
            text.Append(title).Append(": A RMS ").Append(N(Math.Sqrt(value.A))).Append(" V; B RMS ").Append(N(Math.Sqrt(value.B)))
                .Append(" V; A-B RMS ").Append(N(Math.Sqrt(value.Difference))).Append(" V; integrated cross covariance real/imag ")
                .Append(Pair(value.Cross)).Append(" V2; covariance coherence ").Append(O(value.Coherence)).AppendLine();
        }
        public string ToText(CancellationToken cancellation = default(CancellationToken))
        {
            Validate(cancellation);
            var text = new StringBuilder("JUNCTION CHARGE / TWO-CHANNEL WHITE DIFFUSION + JOHNSON NOISE\n");
            text.Append("Outputs ").Append(Request.OutputA).Append(" and ").Append(Request.OutputB).Append(" relative to ").Append(Request.Reference).AppendLine();
            text.Append("Finite positive band ").Append(N(Request.Band.StartHz)).Append(" .. ").Append(N(Request.Band.StopHz)).Append(" Hz; ")
                .Append(Points.Count).Append(" log samples, trapezoid on LINEAR frequency. White-source assumption ceiling ").Append(N(Request.WhiteNoiseCeilingHz)).AppendLine(" Hz");
            text.Append("Explicit assumption basis: ").AppendLine(Request.Basis);
            text.Append("Passive ambient ").Append(N(AmbientCelsius)).Append(" degC; common DC residual ").Append(N(BiasResidual))
                .Append("; complete bias/paired-source work estimate ").Append(N(PlannedDenseWork)).AppendLine();
            text.Append("Thermal policy: ").AppendLine(Request.AcceptFrozenThermalModels ? "configured material feedback explicitly FROZEN, not equilibrium" : "configured feedback refused");
            text.Append("Receiver first-order poles A/B ").Append(N(Request.ReceiverAPoleHz)).Append(" / ").Append(N(Request.ReceiverBPoleHz))
                .AppendLine(" Hz; zero means unity. Complex receiver phase retained in cross spectrum.");
            Describe(text, "Charge enabled", Charged);
            Describe(text, "Same bias without junction charge", Memoryless);
            text.Append("Absolute nested fine/coarse difference A/B/differential (charge enabled): ")
                .Append(N(Math.Abs(Charged.A - CoarseCharged.A))).Append(" / ").Append(N(Math.Abs(Charged.B - CoarseCharged.B)))
                .Append(" / ").Append(N(Math.Abs(Charged.Difference - CoarseCharged.Difference))).AppendLine(" V2; NOT an error bound");
            text.AppendLine("\nACCEPTED JUNCTION BIAS / USER CHARGE MODEL");
            for (int i = 0; i < Biases.Count; i++)
            {
                var bias = Biases[i];
                var spec = Request.Specifications[i];
                text.Append(bias.Owner).Append(": junction ").Append(N(bias.JunctionVolts)).Append(" V; fixed ").Append(N(bias.TemperatureKelvin))
                    .Append(" K; gj ").Append(N(bias.JunctionConductanceSiemens)).Append(" S; Rs ").Append(N(bias.SeriesOhms))
                    .Append(" ohm; Cdep/Cdiff ").Append(N(bias.Charge.DepletionFarads)).Append(" / ").Append(N(bias.Charge.DiffusionFarads)).AppendLine(" F");
                text.Append("  Cj0/Vj/M/FC/TT: ").Append(N(spec.ZeroBiasFarads)).Append(" / ").Append(N(spec.JunctionPotentialVolts)).Append(" / ")
                    .Append(N(spec.GradingCoefficient)).Append(" / ").Append(N(spec.ForwardContinuationFraction)).Append(" / ").Append(N(spec.TransitSeconds)).AppendLine();
                text.Append("  Model basis: ").AppendLine(spec.Basis);
                text.Append("  dQ/dV h/h2 max relative disagreement ").Append(N(bias.DerivativeAudit.MaximumRelativeDisagreement))
                    .Append("; ").AppendLine(bias.DerivativeAudit.Scheme);
            }
            text.AppendLine("\nINDEPENDENT SOURCE ATTRIBUTION (variances/covariances add, RMS values do not)");
            foreach (var row in Contributions)
            {
                cancellation.ThrowIfCancellationRequested();
                var source = Sources[row.SourceIndex];
                text.Append(source.Owner).Append(" / ").Append(source.Kind).Append(": source ").Append(N(source.InputDensity)).Append(' ')
                    .Append(source.InputUnit).Append(" at ").Append(N(source.TemperatureKelvin)).AppendLine(" K");
                Describe(text, "  charged", row.Charged);
                Describe(text, "  memoryless", row.Memoryless);
            }
            text.AppendLine("\nQUALIFICATIONS");
            text.AppendLine("One-sided PSD. No phasor 1/2 factor is applied to a noise PSD; transfer normalization is algebraic 1 A or 1 V, not a physical large signal.");
            text.AppendLine("Junction shot density=2q*(If+Ir), not 2q*abs(Inet). Every diode requires n exactly 1 and accepted exponential-region bias. Independent carrier streams assumed WHITE only below the explicit user ceiling.");
            text.AppendLine("Junction shot source is injected across internal gj||C. Internal Rs Johnson source is injected across Rs at the configured diode temperature. Do not use memoryless terminal attenuation with this network.");
            text.AppendLine("Only physical resistors and explicitly configured source series resistances add other Johnson sources. Diode/storage derivative resistors are NOT given Johnson noise. No double-counting internal Rs.");
            text.AppendLine("Sab=Ha*conj(Hb)*S. A-B density computed directly from |Ha-Hb|^2*S, not a cancellation-prone subtraction. Cross sign depends on the explicit output polarity/reference.");
            text.AppendLine("Coherence is undefined when either auto density/variance is zero. Tiny roundoff above unity is capped after PSD consistency check, never used to hide an inconsistent cross spectrum.");
            text.AppendLine("Integrated complex covariance is a positive-frequency band diagnostic. Its phase/coherence is not a time delay or an unbiased estimator of sample statistics.");
            text.AppendLine("Noise is stochastic/unbounded: no deterministic AC peak-excursion budget certifies noise linearity. RMS-to-bias margins are heuristics, not a probability guarantee.");
            text.AppendLine("Finite-band local linear model only; no DC-to-infinity extrapolation, calibrated acquisition chain, recombination/Fano/flicker/excess/trap/avalanche/quantum noise, frequency-dependent carrier correlations, electrothermal fluctuations or reverse-recovery transient.");
            text.AppendLine("Charge parameters and white-source ceiling are user assertions, not manufacturer RF qualification. Same-bias response differences do not measure physical calibration error.");
            return text.ToString();
        }
        public string ToCsv(CancellationToken cancellation = default(CancellationToken))
        {
            Validate(cancellation);
            var csv = new StringBuilder("# One-sided white independent-carrier/classical Johnson noise through explicit junction charge; finite band only\n");
            csv.AppendLine("output_A,output_B,reference,ambient_C,bias_residual,white_ceiling_Hz,pole_A_Hz,pole_B_Hz,frozen_thermal,basis,dense_work");
            csv.Append(Q(Request.OutputA.Value)).Append(',').Append(Q(Request.OutputB.Value)).Append(',').Append(Q(Request.Reference.Value)).Append(',')
                .Append(N(AmbientCelsius)).Append(',').Append(N(BiasResidual)).Append(',').Append(N(Request.WhiteNoiseCeilingHz)).Append(',')
                .Append(N(Request.ReceiverAPoleHz)).Append(',').Append(N(Request.ReceiverBPoleHz)).Append(',').Append(Request.AcceptFrozenThermalModels ? 1 : 0)
                .Append(',').Append(Q(Request.Basis)).Append(',').Append(N(PlannedDenseWork)).AppendLine();
            csv.AppendLine("source_index,owner,kind,positive_net,negative_net,input_density,input_unit,temperature_K,basis");
            for (int i = 0; i < Sources.Count; i++)
            {
                var source = Sources[i];
                csv.Append(i).Append(',').Append(Q(source.Owner.Value)).Append(',').Append(source.Kind).Append(',').Append(Q(source.Positive.Value)).Append(',')
                    .Append(Q(source.Negative.Value)).Append(',').Append(N(source.InputDensity)).Append(',').Append(Q(source.InputUnit)).Append(',')
                    .Append(N(source.TemperatureKelvin)).Append(',').Append(Q(source.Basis)).AppendLine();
            }
            csv.AppendLine("owner,junction_V,temperature_K,gj_S,Rs_ohm,Cdep_F,Cdiff_F,Ctotal_F,Cj0_F,Vj_V,M,FC,TT_s,min_V,max_V,max_Hz,basis,derivative_relative_disagreement");
            for (int i = 0; i < Biases.Count; i++)
            {
                var bias = Biases[i];
                var spec = Request.Specifications[i];
                csv.Append(Q(bias.Owner.Value)).Append(',').Append(N(bias.JunctionVolts)).Append(',').Append(N(bias.TemperatureKelvin)).Append(',')
                    .Append(N(bias.JunctionConductanceSiemens)).Append(',').Append(N(bias.SeriesOhms)).Append(',').Append(N(bias.Charge.DepletionFarads)).Append(',')
                    .Append(N(bias.Charge.DiffusionFarads)).Append(',').Append(N(bias.Charge.TotalFarads)).Append(',').Append(N(spec.ZeroBiasFarads)).Append(',')
                    .Append(N(spec.JunctionPotentialVolts)).Append(',').Append(N(spec.GradingCoefficient)).Append(',').Append(N(spec.ForwardContinuationFraction)).Append(',')
                    .Append(N(spec.TransitSeconds)).Append(',').Append(N(spec.MinimumJunctionVolts)).Append(',').Append(N(spec.MaximumJunctionVolts)).Append(',')
                    .Append(N(spec.MaximumFrequencyHz)).Append(',').Append(Q(spec.Basis)).Append(',').Append(N(bias.DerivativeAudit.MaximumRelativeDisagreement)).AppendLine();
            }
            csv.AppendLine("owner,trial_index,offset_V,charge_C,capacitance_F");
            foreach (var bias in Biases)
                for (int trial = 0; trial < bias.DerivativeAudit.Trials.Count; trial++)
                {
                    var row = bias.DerivativeAudit.Trials[trial];
                    csv.Append(Q(bias.Owner.Value)).Append(',').Append(trial).Append(',').Append(N(row.OffsetVolts)).Append(',')
                        .Append(N(row.Coulombs)).Append(',').Append(N(row.Farads)).AppendLine();
                }
            csv.AppendLine("frequency_Hz,model,A_V2_per_Hz,B_V2_per_Hz,cross_real_V2_per_Hz,cross_imag_V2_per_Hz,difference_V2_per_Hz,coherence,cross_phase_deg,cumulative_A_V2,cumulative_B_V2,cumulative_cross_real_V2,cumulative_cross_imag_V2,cumulative_difference_V2,covariance_coherence,covariance_phase_deg");
            foreach (var point in Points)
            {
                csv.Append(N(point.FrequencyHz)).Append(",charged,").Append(PowerFields(point.Charged)).Append(',').Append(PowerFields(point.CumulativeCharged)).AppendLine();
                csv.Append(N(point.FrequencyHz)).Append(",memoryless,").Append(PowerFields(point.Memoryless)).Append(',').Append(PowerFields(point.CumulativeMemoryless)).AppendLine();
            }
            csv.AppendLine("frequency_Hz,source_index,charged_A_real,charged_A_imag,charged_B_real,charged_B_imag,memoryless_A_real,memoryless_A_imag,memoryless_B_real,memoryless_B_imag,max_original_MNA_relative_residual");
            foreach (var point in Points)
                for (int i = 0; i < point.Transfers.Count; i++)
                {
                    cancellation.ThrowIfCancellationRequested();
                    var row = point.Transfers[i];
                    csv.Append(N(point.FrequencyHz)).Append(',').Append(i).Append(',').Append(Pair(row.ChargedA)).Append(',').Append(Pair(row.ChargedB)).Append(',')
                        .Append(Pair(row.MemorylessA)).Append(',').Append(Pair(row.MemorylessB)).Append(',').Append(N(row.MaximumRelativeResidual)).AppendLine();
                }
            csv.AppendLine("source_index,model,A_variance_V2,B_variance_V2,cross_real_V2,cross_imag_V2,difference_variance_V2,covariance_coherence,covariance_phase_deg");
            foreach (var row in Contributions)
            {
                csv.Append(row.SourceIndex).Append(",charged,").Append(PowerFields(row.Charged)).AppendLine();
                csv.Append(row.SourceIndex).Append(",memoryless,").Append(PowerFields(row.Memoryless)).AppendLine();
            }
            csv.AppendLine("total_model,A_variance_V2,B_variance_V2,cross_real_V2,cross_imag_V2,difference_variance_V2,covariance_coherence,covariance_phase_deg");
            csv.Append("charged_fine,").AppendLine(PowerFields(Charged));
            csv.Append("charged_coarse,").AppendLine(PowerFields(CoarseCharged));
            csv.Append("memoryless_fine,").AppendLine(PowerFields(Memoryless));
            csv.Append("memoryless_coarse,").AppendLine(PowerFields(CoarseMemoryless));
            csv.AppendLine("# Fine/coarse discrepancy is a diagnostic, not guaranteed quadrature error. Independent source variance/covariance sums validated.");
            return csv.ToString();
        }
    }
}
