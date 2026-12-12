using System;
using System.Globalization;
using System.Numerics;
using System.Text;
namespace Enf.OcsFFT.Core.Lab.Solver
{
    public sealed partial class LoadedTwoPortReport
    {
        private static string Number(double value)
        {
            return value.ToString("G17", CultureInfo.InvariantCulture);
        }
        private static string Optional(double? value)
        {
            return value.HasValue ? Number(value.Value) : "undefined";
        }
        private static string Pair(Complex value)
        {
            return Number(value.Real) + " + j(" + Number(value.Imaginary) + ")";
        }
        private static string Cell(string value)
        {
            value = value ?? "";
            var trimmed = value.TrimStart();
            if (trimmed.Length > 0 && "=+-@".IndexOf(trimmed[0]) >= 0)
                value = "'" + value;
            return "\"" + value.Replace("\"", "\"\"") + "\"";
        }
        private static void TerminationText(StringBuilder text, string name, TwoPortTermination model)
        {
            text.Append(name).Append(": series R ").Append(Number(model.ResistanceOhms)).Append(" ohm; L ")
                .Append(Number(model.SeriesInductanceHenries)).Append(" H; C ").Append(Number(model.SeriesCapacitanceFarads))
                .AppendLine(" F (C=0 means omitted, not a shorted physical capacitor).");
        }
        public string ToText()
        {
            var text = new StringBuilder("LOADED TWO-PORT: EXPLICIT SOURCE / LOAD SERIES RLC\n");
            text.AppendLine("Normalization: 1 V RMS open-circuit Thevenin source at port 1; both network port currents enter their positive terminals.");
            TerminationText(text, "Source impedance", Source);
            TerminationText(text, "Load impedance", Load);
            text.Append("Port references: ").Append(Number(Original.Port1.ReferenceOhms)).Append(" / ")
                .Append(Number(Original.Port2.ReferenceOhms)).AppendLine(" ohm, real power-wave references only.");
            text.Append("Frequencies: ").Append(Points.Count).Append("; refused ").Append(Refused).AppendLine();
            text.Append("Maximum observed transducer gain: ").Append(Optional(MaximumTransducerGain))
                .Append(" at ").Append(Optional(MaximumGainFrequencyHz)).AppendLine(" Hz (successful sampled points only).");
            text.Append("Maximum equation / power closure residuals: ").Append(Number(MaximumEquationResidual))
                .Append(" / ").Append(Number(MaximumPowerClosureResidual)).AppendLine();
            foreach (var point in Points)
            {
                text.Append("\n").Append(Number(point.FrequencyHz)).AppendLine(" Hz");
                if (point.Failure != null)
                {
                    text.Append("  REFUSED: ").AppendLine(point.Failure);
                    continue;
                }
                text.Append("  Zsource ").Append(Pair(point.SourceImpedance)).Append("; Zload ").Append(Pair(point.LoadImpedance)).AppendLine(" ohm");
                text.Append("  V1 ").Append(Pair(point.InputVoltage)).Append("; Vload ").Append(Pair(point.LoadVoltage)).AppendLine(" V RMS");
                text.Append("  I1 into network ").Append(Pair(point.InputCurrent)).Append("; I2 into network ")
                    .Append(Pair(point.OutputCurrentIntoNetwork)).AppendLine(" A RMS");
                text.Append("  Loaded Zin ").Append(point.LoadedInputImpedance.HasValue ? Pair(point.LoadedInputImpedance.Value) : "undefined")
                    .Append("; input reflection ").Append(point.InputReflection.HasValue ? Pair(point.InputReflection.Value) : "undefined").AppendLine();
                text.Append("  Source available ").Append(Number(point.AvailableSourceWatts)).Append(" W; load ")
                    .Append(Number(point.LoadWatts)).Append(" W; source-R loss ").Append(Number(point.SourceResistanceWatts)).AppendLine(" W");
                text.Append("  Ideal-source delivered ").Append(Number(point.IdealSourceDeliveredWatts)).Append(" W; input delivered ")
                    .Append(Number(point.InputDeliveredWatts)).Append(" W; network absorbed ").Append(Number(point.NetworkAbsorbedWatts)).AppendLine(" W");
                text.Append("  Reactive power: ideal source ").Append(Number(point.IdealSourceDeliveredVars))
                    .Append("; source X ").Append(Number(point.SourceReactanceVars)).Append("; network ")
                    .Append(Number(point.NetworkAbsorbedVars)).Append("; load ").Append(Number(point.LoadVars)).AppendLine(" var");
                text.Append("  Reactive closure residual ").Append(Number(point.RelativeReactiveClosureResidual))
                    .Append("; normalized matrix infinity-norm condition estimate ").Append(Number(point.NormalizedInfinityConditionEstimate)).AppendLine();
                text.Append("  Transducer gain ").Append(Number(point.TransducerGain)).Append("; dB ")
                    .Append(Optional(point.TransducerGainDb)).Append("; operating power gain ").Append(Optional(point.OperatingPowerGain)).AppendLine();
                text.Append("  Normalized determinant ").Append(Number(point.NormalizedDeterminantMagnitude))
                    .Append("; equation residual ").Append(Number(point.MaximumRelativeEquationResidual))
                    .Append("; real-power closure residual ").Append(Number(point.RelativePowerClosureResidual)).AppendLine();
            }
            text.AppendLine("\nQUALIFICATIONS");
            text.AppendLine("Uses the original infinitesimal Z matrix; no new nonlinear operating point is solved for either termination.");
            text.AppendLine("Source/load RLC models are external small-signal terminations, not physically inserted scene parts and not DC-bias fixtures.");
            text.AppendLine("If a real termination changes DC bias, the original linearization is not applicable without a separate consistent bias solve.");
            text.AppendLine("The 1 V RMS basis is normalization, NOT permission to drive a nonlinear diode at large signal. Powers scale with squared infinitesimal amplitude.");
            text.AppendLine("GT=Pload/Pavailable_source; Pavailable=1/(4 Re(Zsource)). Operating gain is Pload/Pin only if Pin>0.");
            text.AppendLine("All phasors are RMS; real power is Re(V*conj(I)), without a factor of one half. Iload=-I2.");
            text.AppendLine("Power closure: Pideal_source = Psource_R + Pnetwork_absorbed + Pload. Negative network power is retained, not clamped or called passive.");
            text.AppendLine("Source and load reflection coefficients use the original real port references. Input reflection is undefined for a near-zero denominator.");
            text.AppendLine("Zero transducer gain has undefined finite dB. Near-singular matrices refuse at normalized |det|<=1e-12; this is a numerical guard, not a condition-number bound.");
            text.AppendLine("No stability, causality, broadband passivity, available-gain optimization, matching-network synthesis, thermal/noise, cable-delay or calibrated RF claim.");
            text.AppendLine("Original material validity, diode bias, probe loading and per-frequency refusal qualifications remain in force; raw original data accompany CSV export.");
            return text.ToString();
        }
        public string ToCsv()
        {
            var csv = new StringBuilder("# Loaded infinitesimal two-port, 1 V RMS open-circuit source; NO termination-induced DC rebias\n");
            csv.AppendLine("termination,R_ohm,L_H,C_F_zero_omitted");
            foreach (var name in new[] { "source", "load" })
            {
                var model = name == "source" ? Source : Load;
                csv.Append(name).Append(',').Append(Number(model.ResistanceOhms)).Append(',')
                    .Append(Number(model.SeriesInductanceHenries)).Append(',').Append(Number(model.SeriesCapacitanceFarads)).AppendLine();
            }
            csv.AppendLine("frequency_Hz,status,failure,Zs_re,Zs_im,Zl_re,Zl_im,I1_re,I1_im,I2_entering_re,I2_entering_im,V1_re,V1_im,Vload_re,Vload_im,Zin_re,Zin_im,Gamma_in_re,Gamma_in_im,Gamma_source_re,Gamma_source_im,Gamma_load_re,Gamma_load_im,Pavailable_W,Psource_R_W,Pideal_source_W,Pin_W,Pload_W,Pnetwork_W,GT,GT_dB,operating_gain,normalized_det,equation_residual,power_closure_residual,Qideal_var,Qsource_X_var,Qnetwork_var,Qload_var,reactive_closure_residual,infinity_condition_estimate");
            foreach (var point in Points)
            {
                csv.Append(Number(point.FrequencyHz)).Append(',').Append(point.Failure == null ? "solved" : "refused").Append(',').Append(Cell(point.Failure));
                if (point.Failure != null)
                {
                    csv.Append(',', 38).AppendLine();
                    continue;
                }
                foreach (var value in new[] { point.SourceImpedance, point.LoadImpedance, point.InputCurrent,
                    point.OutputCurrentIntoNetwork, point.InputVoltage, point.LoadVoltage })
                    csv.Append(',').Append(Number(value.Real)).Append(',').Append(Number(value.Imaginary));
                foreach (var value in new[] { point.LoadedInputImpedance, point.InputReflection,
                    (Complex?)point.SourceReflection, (Complex?)point.LoadReflection })
                    csv.Append(',').Append(value.HasValue ? Number(value.Value.Real) : "undefined")
                        .Append(',').Append(value.HasValue ? Number(value.Value.Imaginary) : "undefined");
                foreach (double value in new[] { point.AvailableSourceWatts, point.SourceResistanceWatts, point.IdealSourceDeliveredWatts,
                    point.InputDeliveredWatts, point.LoadWatts, point.NetworkAbsorbedWatts, point.TransducerGain })
                    csv.Append(',').Append(Number(value));
                csv.Append(',').Append(Optional(point.TransducerGainDb)).Append(',').Append(Optional(point.OperatingPowerGain))
                    .Append(',').Append(Number(point.NormalizedDeterminantMagnitude)).Append(',')
                    .Append(Number(point.MaximumRelativeEquationResidual)).Append(',').Append(Number(point.RelativePowerClosureResidual))
                    .Append(',').Append(Number(point.IdealSourceDeliveredVars)).Append(',').Append(Number(point.SourceReactanceVars))
                    .Append(',').Append(Number(point.NetworkAbsorbedVars)).Append(',').Append(Number(point.LoadVars))
                    .Append(',').Append(Number(point.RelativeReactiveClosureResidual)).Append(',').Append(Number(point.NormalizedInfinityConditionEstimate)).AppendLine();
            }
            csv.AppendLine("# No DC rebias; RMS phasors, entering-port currents; variance/noise and large-signal power not modeled here");
            csv.AppendLine("# Equation/power closure are numerical consistency checks, NOT calibration or physical accuracy evidence");
            return csv.ToString();
        }
    }
}
