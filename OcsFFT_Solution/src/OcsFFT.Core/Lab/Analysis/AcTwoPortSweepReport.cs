using System;
using System.Globalization;
using System.Numerics;
using System.Text;
namespace Enf.OcsFFT.Core.Lab.Solver
{
    public sealed partial class AcTwoPortSweepReport
    {
        private static string F(double value)=>value.ToString("G17",CultureInfo.InvariantCulture);
        private static string D(double? value)=>value.HasValue?F(value.Value):"undefined";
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
            var text=new StringBuilder("LOCAL TWO-PORT FREQUENCY SWEEP — NO CONTINUOUS-BAND CERTIFICATE\n");
            text.Append("Port 1: ").Append(Port1.Positive).Append(" / ").Append(Port1.Negative).Append("; reference ").Append(F(Port1.ReferenceOhms)).AppendLine(" ohm");
            text.Append("Port 2: ").Append(Port2.Positive).Append(" / ").Append(Port2.Negative).Append("; reference ").Append(F(Port2.ReferenceOhms)).AppendLine(" ohm");
            text.Append("Ambient ").Append(F(AmbientCelsius)).Append(" C; sampled frequencies ").Append(Points.Count)
                .Append("; refused ").Append(Refused).Append("; accepted Z but unavailable S ").Append(MissingScattering).AppendLine();
            text.Append("Touchstone 2 export: ").AppendLine(CanExportTouchstone?"eligible (complete finite S data checked again during export)":"REFUSED; incomplete network data, use diagnostic CSV");
            text.Append("Maximum sampled S singular value: ").Append(D(WorstScatteringSingularValue)).Append(" at ").Append(D(WorstScatteringFrequencyHz)).AppendLine(" Hz");
            text.Append("Minimum sampled Hermitian(Z) eigenvalue: ").Append(D(MinimumHermitianEigenvalueOhms)).AppendLine(" ohm");
            text.Append("Maximum sampled reciprocity mismatch: ").Append(D(MaximumReciprocityMismatch)).AppendLine();
            text.AppendLine("For real positive reference resistances, ||S||2 <= 1 is a single-frequency non-amplifying power-wave check. No automatic pass/fail tolerance is applied. Sampling cannot prove passivity between points, broadband causality or stability.");
            foreach(var point in Points)
            {
                text.Append('\n').Append(F(point.FrequencyHz)).Append(" Hz: ");
                if(point.Network==null)
                {
                    text.Append("REFUSED: ").AppendLine(point.Failure);
                    continue;
                }
                text.Append("S21 dB ").Append(D(point.Network.Transmission21Db)).Append("; return loss 1 dB ").Append(D(point.Network.ReturnLoss1Db))
                    .Append("; max singular value ").Append(D(point.MaximumScatteringSingularValue)).AppendLine();
                text.AppendLine(point.Qualification);
            }
            text.AppendLine("\nAll original independent AC drives are suppressed for test-current basis solves. Configured DC bias is retained. References normalize S, not extra Z-experiment loads. Two full basis solves are performed per frequency, including supported local bias preparation.");
            text.AppendLine("No complex-reference waves, fixture de-embedding, transmission-line propagation/radiation, calibrated RF parasitics, semiconductor charge/recovery or total physical accuracy claim. A standard file format does NOT extend the model's validity band.");
            text.AppendLine("Diagnostic CSV retains refused points and complete per-frequency matrix reports. Touchstone refuses the WHOLE export if any frequency failed or has undefined S; no dropped rows, zero filling or fabricated extrapolation.");
            return text.ToString();
        }
        public string ToCsv()
        {
            var csv=new StringBuilder("# Sampled two-port sweep; no continuous-band guarantee; ALL requested frequencies retained\n");
            csv.Append("# port1_positive=").Append(Q(Port1.Positive.Value)).Append(",port1_negative=").Append(Q(Port1.Negative.Value)).Append(",reference1_ohm=").Append(F(Port1.ReferenceOhms)).AppendLine();
            csv.Append("# port2_positive=").Append(Q(Port2.Positive.Value)).Append(",port2_negative=").Append(Q(Port2.Negative.Value)).Append(",reference2_ohm=").Append(F(Port2.ReferenceOhms)).AppendLine();
            csv.Append("# ambient_C=").Append(F(AmbientCelsius)).Append(",refused=").Append(Refused).Append(",missing_S=").Append(MissingScattering).AppendLine();
            csv.AppendLine("frequency_Hz,status,failure,max_S_singular_value,min_Hermitian_Z_eigenvalue_ohm,relative_reciprocity_mismatch,transmission21_dB,return_loss1_dB,qualification");
            foreach(var point in Points)
            {
                csv.Append(F(point.FrequencyHz)).Append(',').Append(point.Network==null?"refused":"accepted").Append(',').Append(Q(point.Failure)).Append(',')
                    .Append(D(point.MaximumScatteringSingularValue)).Append(',').Append(D(point.Network?.MinimumHermitianEigenvalueOhms)).Append(',')
                    .Append(D(point.Network?.RelativeReciprocityMismatch)).Append(',').Append(D(point.Network?.Transmission21Db)).Append(',')
                    .Append(D(point.Network?.ReturnLoss1Db)).Append(',').Append(Q(point.Qualification)).AppendLine();
            }
            foreach(var point in Points)
                if(point.Network!=null)
                {
                    csv.Append("\n# FULL NETWORK REPORT AT ").Append(F(point.FrequencyHz)).AppendLine(" Hz");
                    csv.Append(point.Network.ToCsv());
                }
            return csv.ToString();
        }
        private static string Comment(string value)
        {
            var clean=new StringBuilder();
            foreach(char c in value??"")
                clean.Append(c>=32&&c<=126&&c!='!'?c:'_');
            return clean.ToString();
        }
        private static void Pair(StringBuilder text,Complex? value)
        {
            if(!value.HasValue||!double.IsFinite(value.Value.Real)||!double.IsFinite(value.Value.Imaginary))
                throw new ArgumentException("Touchstone export requires finite real/imaginary S entries at every frequency.");
            text.Append(' ').Append(F(value.Value.Real)).Append(' ').Append(F(value.Value.Imaginary));
        }
        public string ToTouchstone2()
        {
            if(!CanExportTouchstone||Points.Count>513)
                throw new ArgumentException("Touchstone export requires 2..513 complete successful finite S frequency records; use diagnostic CSV for refusals.");
            var text=new StringBuilder("! Local lumped small-signal model, NOT a calibrated RF measurement\n");
            text.Append("! Port1 + ").Append(Comment(Port1.Positive.Value)).Append(" - ").Append(Comment(Port1.Negative.Value)).AppendLine();
            text.Append("! Port2 + ").Append(Comment(Port2.Positive.Value)).Append(" - ").Append(Comment(Port2.Negative.Value)).AppendLine();
            text.AppendLine("! Original AC drives suppressed; configured DC bias retained; no off-grid interpolation/validity guarantee");
            text.AppendLine("[Version] 2.0");
            text.Append("# Hz S RI R ").Append(F(Port1.ReferenceOhms)).AppendLine();
            text.AppendLine("[Number of Ports] 2");
            text.AppendLine("[Two-Port Data Order] 21_12");
            text.Append("[Number of Frequencies] ").Append(Points.Count.ToString(CultureInfo.InvariantCulture)).AppendLine();
            text.Append("[Reference] ").Append(F(Port1.ReferenceOhms)).Append(' ').Append(F(Port2.ReferenceOhms)).AppendLine();
            text.AppendLine("[Matrix Format] Full");
            text.AppendLine("[Network Data]");
            double previous=0;
            foreach(var point in Points)
            {
                if(point.Network==null||point.Failure!=null||!double.IsFinite(point.FrequencyHz)||point.FrequencyHz<=previous||point.Network.FrequencyHz!=point.FrequencyHz)
                    throw new ArgumentException("Touchstone frequency records are missing, inconsistent or not strictly increasing.");
                var network=point.Network;
                if(network.Port1.ReferenceOhms!=Port1.ReferenceOhms||network.Port2.ReferenceOhms!=Port2.ReferenceOhms||
                    network.Port1.Positive!=Port1.Positive||network.Port1.Negative!=Port1.Negative||
                    network.Port2.Positive!=Port2.Positive||network.Port2.Negative!=Port2.Negative)
                    throw new ArgumentException("Touchstone port identities/references cannot change between frequency records.");
                text.Append(F(point.FrequencyHz));
                Pair(text,network.S11);
                Pair(text,network.S21);
                Pair(text,network.S12);
                Pair(text,network.S22);
                text.AppendLine();
                previous=point.FrequencyHz;
            }
            text.AppendLine("[End]");
            return text.ToString();
        }
    }
}
