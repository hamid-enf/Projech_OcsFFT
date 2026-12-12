using System;
using System.Globalization;
using System.Numerics;
using System.Text;
namespace Enf.OcsFFT.Core.Lab.Solver
{
    public sealed partial class RebiasedTerminationReport
    {
        private static string Number(double value)
        {
            return value.ToString("G17", CultureInfo.InvariantCulture);
        }
        private static string Pair(Complex value)
        {
            return Number(value.Real) + " + j(" + Number(value.Imaginary) + ")";
        }
        private static string Cell(string value)
        {
            value = value ?? "";
            string trimmed = value.TrimStart();
            if (trimmed.Length > 0 && "=+-@".IndexOf(trimmed[0]) >= 0)
                value = "'" + value;
            return "\"" + value.Replace("\"", "\"\"") + "\"";
        }
        private static void ModelText(StringBuilder text, string name, TwoPortTermination model)
        {
            text.Append(name).Append(" R ").Append(Number(model.ResistanceOhms)).Append(" ohm; L ")
                .Append(Number(model.SeriesInductanceHenries)).Append(" H; C ")
                .Append(Number(model.SeriesCapacitanceFarads)).AppendLine(" F, zero C omitted.");
        }
        public string ToText()
        {
            var text = new StringBuilder("TERMINATED CIRCUIT WITH RECOMPUTED DC BIAS\n");
            text.Append("Input: ").Append(Input.Positive).Append(" - ").Append(Input.Negative)
                .Append("; output: ").Append(Output.Positive).Append(" - ").Append(Output.Negative).AppendLine();
            ModelText(text, "Source", Source);
            ModelText(text, "Load", Load);
            text.Append("Source DC ").Append(Number(SourceDcVolts)).Append(" V; ambient ")
                .Append(Number(AmbientCelsius)).AppendLine(" C");
            text.Append("Recomputed DC input/output ").Append(Number(InputDcVolts)).Append(" / ")
                .Append(Number(OutputDcVolts)).AppendLine(" V");
            text.Append("Recomputed source/load branch DC currents ").Append(Number(InputDcAmperes))
                .Append(" / ").Append(Number(LoadDcAmperes)).AppendLine(" A");
            text.Append("Accepted DC residual ").Append(Number(BiasResidual)).AppendLine();
            foreach (var diode in Diodes)
                text.Append("Diode ").Append(diode.Component).Append(": V ").Append(Number(diode.Voltage))
                    .Append(" V; I ").Append(Number(diode.Current)).Append(" A; tangent ")
                    .Append(Number(diode.Conductance)).AppendLine(" S");
            text.Append("Frequency rows ").Append(Points.Count).Append("; refused ").Append(Refused).AppendLine();
            foreach (var point in Points)
            {
                text.Append("\n").Append(Number(point.FrequencyHz)).AppendLine(" Hz");
                if (point.Failure != null)
                {
                    text.Append("REFUSED: ").AppendLine(point.Failure);
                    continue;
                }
                text.Append("Vinput ").Append(Pair(point.InputVoltage)).Append("; Vload ")
                    .Append(Pair(point.LoadVoltage)).AppendLine(" V RMS basis");
                text.Append("Iinput entering network ").Append(Pair(point.InputCurrent)).Append("; Iload leaving network ")
                    .Append(Pair(point.LoadCurrent)).AppendLine(" A RMS basis");
                text.Append("Pinput ").Append(Number(point.InputWatts)).Append("; Pload ")
                    .Append(Number(point.LoadWatts)).Append("; Pnetwork ").Append(Number(point.NetworkAbsorbedWatts))
                    .Append("; Psource_R ").Append(Number(point.SourceResistanceWatts)).AppendLine(" W basis");
                text.Append("Transducer gain ").Append(Number(point.TransducerGain)).Append("; dB ")
                    .Append(point.TransducerGainDb.HasValue ? Number(point.TransducerGainDb.Value) : "undefined").AppendLine();
                text.Append("Source/load equation residual ").Append(Number(point.MaximumTerminationResidual))
                    .Append("; power closure ").Append(Number(point.RelativePowerClosure)).AppendLine();
            }
            text.AppendLine("\nQUALIFICATIONS");
            text.AppendLine("Source/load ideal series RLC branches exist only in an analysis copy; authoritative graph, saved values and scene are unchanged.");
            text.AppendLine("A fresh common DC solve includes both terminations and the requested added Thevenin source DC. Original independent source DC values remain active.");
            text.AppendLine("DC capacitors are open and inductors short. Floating/contradictory DC topologies refuse; no gmin, leakage or hidden bias path is invented.");
            text.AppendLine("AC uses diode and nonlinear material derivatives at THIS terminated operating point, not the prior unloaded Z matrix.");
            text.AppendLine("Only the added Thevenin source has a unit AC phasor; ALL original independent AC drives are suppressed explicitly.");
            text.AppendLine("Unit AC means 1 V RMS infinitesimal normalization; it is NOT an applied large-signal waveform. Phasors scale with amplitude, power with its square.");
            text.AppendLine("Pavailable=1/(4 Rsource); GT=Pload/Pavailable. Zero gain has undefined finite dB. Port reference resistances do not change the actual termination stamps.");
            text.AppendLine("Reported DC currents are actual branch currents, not the infinitesimal AC normalization. Input and output port orientations are explicit above.");
            text.AppendLine("Original supplies/generators must satisfy existing analysis policies. No new source regulation, self-heating, thermal iteration, noise or nonlinear large-signal power model.");
            text.AppendLine("Bias and per-frequency numerical closure are consistency checks only, not physical calibration, continuous-band certification or runtime acceptance.");
            text.AppendLine("Negative absorbed network power is retained. Missing or failed frequency solves remain refusals, not zero response.");
            return text.ToString();
        }
        public string ToCsv()
        {
            var csv = new StringBuilder("# Analysis-only physical termination stamps with fresh common DC bias; NOT prior unloaded Z postprocessing\n");
            csv.AppendLine("input_positive,input_negative,output_positive,output_negative,source_DC_V,ambient_C,input_DC_V,output_DC_V,input_DC_A,load_DC_A,bias_residual");
            csv.Append(Cell(Input.Positive.Value)).Append(',').Append(Cell(Input.Negative.Value)).Append(',')
                .Append(Cell(Output.Positive.Value)).Append(',').Append(Cell(Output.Negative.Value)).Append(',')
                .Append(Number(SourceDcVolts)).Append(',').Append(Number(AmbientCelsius)).Append(',')
                .Append(Number(InputDcVolts)).Append(',').Append(Number(OutputDcVolts)).Append(',')
                .Append(Number(InputDcAmperes)).Append(',').Append(Number(LoadDcAmperes)).Append(',').Append(Number(BiasResidual)).AppendLine();
            csv.AppendLine("termination,R_ohm,L_H,C_F_zero_omitted");
            foreach (string name in new[] { "source", "load" })
            {
                var model = name == "source" ? Source : Load;
                csv.Append(name).Append(',').Append(Number(model.ResistanceOhms)).Append(',')
                    .Append(Number(model.SeriesInductanceHenries)).Append(',').Append(Number(model.SeriesCapacitanceFarads)).AppendLine();
            }
            csv.AppendLine("diode,bias_V,bias_A,differential_conductance_S");
            foreach (var diode in Diodes)
                csv.Append(Cell(diode.Component.Value)).Append(',').Append(Number(diode.Voltage)).Append(',')
                    .Append(Number(diode.Current)).Append(',').Append(Number(diode.Conductance)).AppendLine();
            csv.AppendLine("frequency_Hz,status,failure,Vinput_re,Vinput_im,Vload_re,Vload_im,Iinput_re,Iinput_im,Iload_re,Iload_im,Pin_W,Pload_W,Pnetwork_W,Psource_R_W,GT,GT_dB,termination_residual,power_closure");
            foreach (var point in Points)
            {
                csv.Append(Number(point.FrequencyHz)).Append(',').Append(point.Failure == null ? "solved" : "refused")
                    .Append(',').Append(Cell(point.Failure));
                if (point.Failure != null)
                {
                    csv.Append(',', 16).AppendLine();
                    continue;
                }
                foreach (var phasor in new[] { point.InputVoltage, point.LoadVoltage, point.InputCurrent, point.LoadCurrent })
                    csv.Append(',').Append(Number(phasor.Real)).Append(',').Append(Number(phasor.Imaginary));
                foreach (double value in new[] { point.InputWatts, point.LoadWatts, point.NetworkAbsorbedWatts, point.SourceResistanceWatts, point.TransducerGain })
                    csv.Append(',').Append(Number(value));
                csv.Append(',').Append(point.TransducerGainDb.HasValue ? Number(point.TransducerGainDb.Value) : "undefined")
                    .Append(',').Append(Number(point.MaximumTerminationResidual)).Append(',').Append(Number(point.RelativePowerClosure)).AppendLine();
            }
            csv.AppendLine("# RMS infinitesimal 1 V AC basis, not a large-signal drive; only added source AC active; original DC drives retained");
            csv.AppendLine("# No invented DC leakage; no scene mutation; no thermal/noise/calibration/stability certification");
            return csv.ToString();
        }
    }
}
