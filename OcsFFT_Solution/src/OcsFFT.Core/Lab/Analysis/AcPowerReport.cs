using System;
using System.Globalization;
using System.Numerics;
using System.Text;
namespace Enf.OcsFFT.Core.Lab.Solver
{
    public sealed partial class AcPowerReport
    {
        private static string F(double value)=>value.ToString("G17",CultureInfo.InvariantCulture);
        private static string N(double? value)=>value.HasValue?F(value.Value):"undefined";
        private static string C(Complex value)=>F(value.Real)+" + j("+F(value.Imaginary)+")";
        private static string Q(string value)
        {
            value=value??"";
            var trimmed=value.TrimStart();
            if(trimmed.Length>0&&"=+-@".IndexOf(trimmed[0])>=0)
                value="'"+value;
            return "\""+value.Replace("\"","\"\"")+"\"";
        }
        public string ToText()
        {
            var text=new StringBuilder("LOCAL AC BRANCH CURRENTS AND COMPLEX POWER — NOT TOTAL HEAT\n");
            text.Append("Frequency ").Append(F(FrequencyHz)).Append(" Hz; ambient ").Append(F(AmbientCelsius)).AppendLine(" C");
            text.Append("Excitation: ").AppendLine(ExcitationDescription);
            text.AppendLine(BiasQualification);
            text.AppendLine("All phasors are PEAK. RMS = peak magnitude / sqrt(2). Absorbed S = 0.5 * Vpeak * conjugate(Ipeak); real W, imaginary var. Positive P is absorbed; negative P is supplied. Current is NetA to NetB.");
            text.Append("Sum terminal absorbed powers = ").Append(C(TotalAbsorbedPower)).AppendLine(" W + j var");
            text.Append("Sum |S| = ").Append(F(SumApparentPowers)).Append(" VA; relative complex-power imbalance = ").Append(N(RelativePowerImbalance)).AppendLine();
            text.Append("Maximum normalized matrix row backward error = ").Append(F(MaximumRelativeBackwardError)).AppendLine();
            text.AppendLine("Power/KCL residuals diagnose this assembled numerical solution; small residuals do NOT establish conditioning, physical/model accuracy or calibration.");
            text.AppendLine("\nEXPANDED PRIMITIVE TERMINALS (not automatic aggregation by authored part)");
            foreach(var row in Branches)
            {
                text.Append(row.Owner).Append(" / ").Append(row.Kind).Append(" : ").Append(row.A).Append(" -> ").Append(row.B).AppendLine();
                text.Append("  Vpeak ").Append(C(row.VoltagePeak)).Append(" V; Ipeak ").Append(C(row.CurrentPeak)).AppendLine(" A");
                text.Append("  Vrms ").Append(F(row.VoltagePeak.Magnitude/Math.Sqrt(2))).Append(" V; Irms ")
                    .Append(F(row.CurrentPeak.Magnitude/Math.Sqrt(2))).AppendLine(" A");
                text.Append("  absorbed P = ").Append(F(row.AbsorbedPower.Real)).Append(" W; Q = ").Append(F(row.AbsorbedPower.Imaginary))
                    .Append(" var; |S| = ").Append(F(row.ApparentVoltAmperes)).Append(" VA; signed PF = ").Append(N(row.SignedPowerFactor)).AppendLine();
                text.Append("  terminal V/I = ").Append(row.TerminalImpedance.HasValue?C(row.TerminalImpedance.Value):"undefined (zero current or numeric range)").AppendLine(" ohm");
                if(row.SingleDriveLoadImpedance.HasValue)
                    text.Append("  single-driven-source external load -V/I = ").Append(C(row.SingleDriveLoadImpedance.Value)).AppendLine(" ohm (other independent drives suppressed)");
                if(row.IdealSourceAbsorbedPower.HasValue)
                    text.Append("  source internal Rs loss ").Append(F(row.SourceSeriesLossWatts)).Append(" W; ideal source absorbed S ")
                        .Append(C(row.IdealSourceAbsorbedPower.Value)).AppendLine(" W + j var; decomposition NOT added again to terminal sum");
                text.Append("  constitutive residual ").Append(C(row.ConstitutiveResidual)).Append(' ').Append(row.ConstitutiveResidualUnit)
                    .Append("; normalized ").Append(N(row.RelativeConstitutiveResidual)).AppendLine();
                text.Append("  ").AppendLine(row.Interpretation);
            }
            text.AppendLine("\nNET KCL: sum of reconstructed leaving currents, including ground");
            foreach(var node in Nodes)
                text.Append(node.Net).Append(" : Vpeak ").Append(node.VoltageDefined?C(node.VoltagePeak):"undefined (unused net)").Append(" V; leaving residual ")
                    .Append(C(node.LeavingCurrentResidual)).Append(" A; normalized = ").Append(N(node.RelativeKclResidual)).AppendLine();
            text.AppendLine("\nMATRIX ROW RESIDUALS: (A*x - b), divided by |b| + sum |Aij| |xj| when nonzero");
            foreach(var row in Residuals)
                text.Append(row.Row).Append(" : ").Append(C(row.Residual)).Append(' ').Append(row.Unit)
                    .Append("; normalized = ").Append(N(row.RelativeBackwardError)).AppendLine();
            text.AppendLine("\nQUALIFICATIONS");
            text.AppendLine("- Inductive Q is positive and capacitive Q negative under exp(j omega t). Q here is reactive power in var, NOT resonator quality factor.");
            text.AppendLine("- Terminal V/I for a current-driven/source branch is not automatically the passive input impedance of the rest of the circuit. External -V/I is reported only for the one active independent source, with nonzero current.");
            text.AppendLine("- With multiple active sources, an apparent source impedance would depend on excitation phases; no driving-point interpretation is supplied. Zero-current impedance and zero-apparent-power PF are undefined, not infinity/zero guesses.");
            text.AppendLine("- Source Rs loss and ideal-source power are an internal decomposition of terminal power. Adding them to the terminal sum would double count.");
            text.AppendLine("- Generated passive parasitics and diode derivative resistors are shown by actual solver primitive identity. Diode incremental equivalent dissipation is NOT junction DC heat or total nonlinear conversion power.");
            text.AppendLine("- Constitutive checks reuse the reconstruction relation for R/C/current sources; they are consistency diagnostics, not independent validation of those models.");
            text.AppendLine("- Ideal-short finite-conductance conventions can produce numerical loss. No total energy-efficiency, real heating, source rating, electrothermal stability or physical accuracy certificate.");
            return text.ToString();
        }
        private static void ComplexCsv(StringBuilder csv,Complex value)
        {
            csv.Append(F(value.Real)).Append(',').Append(F(value.Imaginary));
        }
        private static void OptionalComplexCsv(StringBuilder csv,Complex? value)
        {
            if(value.HasValue)
                ComplexCsv(csv,value.Value);
            else
                csv.Append("undefined,undefined");
        }
        public string ToCsv()
        {
            var csv=new StringBuilder("# Local AC currents/power; PEAK phasors, passive sign convention, not DC/total physical heat\n");
            csv.Append("# frequency_Hz=").Append(F(FrequencyHz)).Append(",ambient_C=").Append(F(AmbientCelsius)).AppendLine();
            csv.Append("# excitation=").Append(Q(ExcitationDescription)).AppendLine();
            csv.Append("# bias=").Append(Q(BiasQualification)).AppendLine();
            csv.Append("# terminal_sum_W=").Append(F(TotalAbsorbedPower.Real)).Append(",terminal_sum_var=").Append(F(TotalAbsorbedPower.Imaginary))
                .Append(",sum_apparent_VA=").Append(F(SumApparentPowers)).Append(",relative_imbalance=").Append(N(RelativePowerImbalance)).AppendLine();
            csv.AppendLine("primitive,kind,net_A,net_B,Vpeak_real,Vpeak_imag,Ipeak_real,Ipeak_imag,Vrms,Irms,P_absorbed_W,Q_absorbed_var,apparent_VA,signed_PF,terminal_Z_real,terminal_Z_imag,single_drive_external_Z_real,single_drive_external_Z_imag,source_Rs_loss_W,ideal_source_P_absorbed_W,ideal_source_Q_absorbed_var,interpretation");
            foreach(var row in Branches)
            {
                csv.Append(Q(row.Owner.Value)).Append(',').Append(row.Kind).Append(',').Append(Q(row.A.Value)).Append(',').Append(Q(row.B.Value)).Append(',');
                ComplexCsv(csv,row.VoltagePeak);
                csv.Append(',');
                ComplexCsv(csv,row.CurrentPeak);
                csv.Append(',').Append(F(row.VoltagePeak.Magnitude/Math.Sqrt(2))).Append(',').Append(F(row.CurrentPeak.Magnitude/Math.Sqrt(2)))
                    .Append(',').Append(F(row.AbsorbedPower.Real)).Append(',').Append(F(row.AbsorbedPower.Imaginary)).Append(',')
                    .Append(F(row.ApparentVoltAmperes)).Append(',').Append(N(row.SignedPowerFactor)).Append(',');
                OptionalComplexCsv(csv,row.TerminalImpedance);
                csv.Append(',');
                OptionalComplexCsv(csv,row.SingleDriveLoadImpedance);
                csv.Append(',').Append(F(row.SourceSeriesLossWatts)).Append(',');
                OptionalComplexCsv(csv,row.IdealSourceAbsorbedPower);
                csv.Append(',').Append(Q(row.Interpretation)).AppendLine();
            }
            csv.AppendLine("# Node KCL and voltages including reference; relative residual undefined if all reconstructed currents are zero");
            csv.AppendLine("net,Vpeak_real,Vpeak_imag,leaving_residual_real_A,leaving_residual_imag_A,sum_current_magnitudes_A,relative_KCL");
            foreach(var node in Nodes)
            {
                csv.Append(Q(node.Net.Value)).Append(',');
                OptionalComplexCsv(csv,node.VoltageDefined?(Complex?)node.VoltagePeak:null);
                csv.Append(',');
                ComplexCsv(csv,node.LeavingCurrentResidual);
                csv.Append(',').Append(F(node.SumCurrentMagnitudes)).Append(',').Append(N(node.RelativeKclResidual)).AppendLine();
            }
            csv.AppendLine("# Assembled complex matrix residuals; rowwise normalization, not a condition-number/error certificate");
            csv.AppendLine("matrix_row,unit,residual_real,residual_imag,relative_backward_error");
            foreach(var row in Residuals)
            {
                csv.Append(Q(row.Row)).Append(',').Append(row.Unit).Append(',');
                ComplexCsv(csv,row.Residual);
                csv.Append(',').Append(N(row.RelativeBackwardError)).AppendLine();
            }
            csv.AppendLine("# Constitutive checks: R/C/current-source currents are reconstructed from these relations; not an independent solver/model validation");
            csv.AppendLine("primitive,residual_real,residual_imag,unit,relative_constitutive_residual");
            foreach(var row in Branches)
            {
                csv.Append(Q(row.Owner.Value)).Append(',');
                ComplexCsv(csv,row.ConstitutiveResidual);
                csv.Append(',').Append(row.ConstitutiveResidualUnit).Append(',').Append(N(row.RelativeConstitutiveResidual)).AppendLine();
            }
            csv.AppendLine("# Internal source decompositions are NOT additional terminal loads; do not sum twice. Negative P supplies power. No DC, finite-signal nonlinear or thermal/noise contributions.");
            return csv.ToString();
        }
    }
}
