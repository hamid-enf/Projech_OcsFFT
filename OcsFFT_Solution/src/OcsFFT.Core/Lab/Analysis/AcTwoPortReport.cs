using System;
using System.Globalization;
using System.Numerics;
using System.Text;
namespace Enf.OcsFFT.Core.Lab.Solver
{
    public sealed partial class AcTwoPortReport
    {
        private static string F(double value)=>value.ToString("G17",CultureInfo.InvariantCulture);
        private static string C(Complex value)=>F(value.Real)+" + j("+F(value.Imaginary)+")";
        private static string N(Complex? value)=>value.HasValue?C(value.Value):"undefined";
        private static string Q(string value)
        {
            value=value??"";
            var trimmed=value.TrimStart();
            if(trimmed.Length>0&&"=+-@".IndexOf(trimmed[0])>=0)
                value="'"+value;
            return "\""+value.Replace("\"","\"\"")+"\"";
        }
        public double? ReturnLoss1Db => Loss(S11);
        public double? ReturnLoss2Db => Loss(S22);
        public double? Transmission21Db => Gain(S21);
        public double? Transmission12Db => Gain(S12);
        public double? Vswr1 => StandingWave(S11);
        public double? Vswr2 => StandingWave(S22);
        private static double? Loss(Complex? value)
        {
            var gain=Gain(value);
            return gain.HasValue?-gain.Value:(double?)null;
        }
        private static double? Gain(Complex? value)
        {
            if(!value.HasValue||value.Value.Magnitude==0)
                return null;
            double result=20*Math.Log10(value.Value.Magnitude);
            return double.IsFinite(result)?result:(double?)null;
        }
        private static double? StandingWave(Complex? reflection)
        {
            if(!reflection.HasValue||reflection.Value.Magnitude>=1)
                return null;
            return (1+reflection.Value.Magnitude)/(1-reflection.Value.Magnitude);
        }
        private static string D(double? value)=>value.HasValue?F(value.Value):"undefined";
        public string ToText()
        {
            var text=new StringBuilder("LOCAL TWO-PORT CHARACTERIZATION — OPEN-CIRCUIT Z EXPERIMENTS\n");
            text.Append("Frequency ").Append(F(FrequencyHz)).Append(" Hz; ambient ").Append(F(AmbientCelsius)).AppendLine(" C");
            AppendPort(text,1,Port1);
            AppendPort(text,2,Port2);
            text.AppendLine(BiasQualification);
            text.AppendLine("V_i = V(positive)-V(negative), I_i enters positive port into the network. Each column uses I_j=1 A peak normalization, other external port current zero. This is a linear basis solve, not a finite-amplitude operating condition.");
            text.AppendLine("\nZ MATRIX (ohm), Vi = sum Zij Ij");
            text.Append("Z11 ").Append(C(Z11)).Append("; Z12 ").Append(C(Z12)).AppendLine();
            text.Append("Z21 ").Append(C(Z21)).Append("; Z22 ").Append(C(Z22)).AppendLine();
            text.AppendLine("\nY MATRIX (siemens)");
            text.Append("Y11 ").Append(N(Y11)).Append("; Y12 ").Append(N(Y12)).AppendLine();
            text.Append("Y21 ").Append(N(Y21)).Append("; Y22 ").Append(N(Y22)).AppendLine();
            text.AppendLine(AdmittanceQualification);
            text.Append("Port 1 input with port 2 reference load: ").Append(N(Port1ImpedanceWithPort2ReferenceLoad)).AppendLine(" ohm");
            text.Append("Port 2 input with port 1 reference load: ").Append(N(Port2ImpedanceWithPort1ReferenceLoad)).AppendLine(" ohm");
            text.AppendLine("Loaded inputs use Zii - Zij Zji / (Zjj + Rload). Only the opposite port is reference-terminated; original zero-driven source loading remains. Near-cancelling denominator or numeric overflow leaves the ratio undefined.");
            text.AppendLine("\nS MATRIX (dimensionless, real positive reference resistances)");
            text.Append("S11 ").Append(N(S11)).Append("; S12 ").Append(N(S12)).AppendLine();
            text.Append("S21 ").Append(N(S21)).Append("; S22 ").Append(N(S22)).AppendLine();
            text.AppendLine(ScatteringQualification);
            text.Append("Return loss port 1/2: ").Append(D(ReturnLoss1Db)).Append(" / ").Append(D(ReturnLoss2Db)).AppendLine(" dB");
            text.Append("Transmission 21/12: ").Append(D(Transmission21Db)).Append(" / ").Append(D(Transmission12Db)).AppendLine(" dB");
            text.Append("VSWR port 1/2: ").Append(D(Vswr1)).Append(" / ").Append(D(Vswr2)).AppendLine();
            text.AppendLine("Exact zero S has undefined finite dB (not a fabricated finite floor). VSWR is only reported for |reflection| < 1; active/unity cases are not clipped.");
            text.Append("\nRelative Z reciprocity mismatch |Z12-Z21| / max|Zij|: ").Append(D(RelativeReciprocityMismatch)).AppendLine();
            text.Append("Minimum eigenvalue of Hermitian(Z) at this frequency: ").Append(F(MinimumHermitianEigenvalueOhms)).AppendLine(" ohm");
            text.AppendLine("A negative value suggests a locally non-passive incremental port model or numerical error. A nonnegative value is ONLY a single-frequency quadratic-form check; it is not a causal/broadband passivity or stability certificate. No fixed pass/fail tolerance is invented.");
            foreach(var experiment in Experiments)
                text.Append("Experiment ").Append(experiment.DrivenPort).Append(": V1 ").Append(C(experiment.Voltage1)).Append(" V; V2 ")
                    .Append(C(experiment.Voltage2)).Append(" V; maximum normalized matrix residual ").Append(F(experiment.MaximumRelativeResidual)).AppendLine();
            text.AppendLine("\nQUALIFICATIONS");
            text.AppendLine("- Existing independent sources remain part of the network at zero AC drive: ideal voltage sources short their terminals; current sources contribute zero AC. Disconnect a physical instrument explicitly if its loading is not wanted.");
            text.AppendLine("- Port reference resistances normalize S; they are not stamped as extra resistors into the Z experiments. S describes matched-reference incident/reflected waves, not open-circuit voltage gain Z21/Z11.");
            text.AppendLine("- No complex reference impedances, mixed-mode conversion, fixture de-embedding, cable propagation delay, radiation or distributed EM is added by this conversion.");
            text.AppendLine("- Supported nonlinear elements are local DC tangents. No junction charge/recovery, avalanche, calibrated large-signal harmonics, electrothermal feedback or noise-wave matrix.");
            text.AppendLine("- Open-circuit Z may not exist for a valid short/admittance network. Singular experiments refuse rather than invent gmin. A near-singular inverse can leave Y/S undefined even when Z was solved.");
            text.AppendLine("- Numerical residual and reciprocity checks are not manufacturer accuracy, conditioning or full physical validation. No RF bandwidth claim is inferred from this one frequency.");
            return text.ToString();
        }
        private static void AppendPort(StringBuilder text,int number,AcPort port)
        {
            text.Append("Port ").Append(number).Append(" ").Append(port.Name).Append(": ").Append(port.Positive).Append(" (+) / ")
                .Append(port.Negative).Append(" (-), reference ").Append(F(port.ReferenceOhms)).AppendLine(" ohm");
        }
        private static void Row(StringBuilder csv,string name,Complex? value,string unit)
        {
            csv.Append(name).Append(',').Append(value.HasValue?F(value.Value.Real):"undefined").Append(',')
                .Append(value.HasValue?F(value.Value.Imaginary):"undefined").Append(',').Append(unit).AppendLine();
        }
        public string ToCsv()
        {
            var csv=new StringBuilder("# Local two-port characterization; independent AC sources suppressed, DC bias retained\n");
            csv.Append("# frequency_Hz=").Append(F(FrequencyHz)).Append(",ambient_C=").Append(F(AmbientCelsius)).AppendLine();
            csv.Append("# bias=").Append(Q(BiasQualification)).AppendLine();
            csv.Append("# Y_qualification=").Append(Q(AdmittanceQualification)).AppendLine();
            csv.Append("# S_qualification=").Append(Q(ScatteringQualification)).AppendLine();
            csv.AppendLine("port,name,positive_net,negative_net,reference_ohm");
            int index=0;
            foreach(var port in new[]{Port1,Port2})
                csv.Append(++index).Append(',').Append(Q(port.Name)).Append(',').Append(Q(port.Positive.Value)).Append(',')
                    .Append(Q(port.Negative.Value)).Append(',').Append(F(port.ReferenceOhms)).AppendLine();
            csv.AppendLine("matrix_entry,real,imaginary,unit");
            Row(csv,"Z11",Z11,"ohm"); Row(csv,"Z12",Z12,"ohm"); Row(csv,"Z21",Z21,"ohm"); Row(csv,"Z22",Z22,"ohm");
            Row(csv,"Y11",Y11,"S"); Row(csv,"Y12",Y12,"S"); Row(csv,"Y21",Y21,"S"); Row(csv,"Y22",Y22,"S");
            Row(csv,"S11",S11,"1"); Row(csv,"S12",S12,"1"); Row(csv,"S21",S21,"1"); Row(csv,"S22",S22,"1");
            Row(csv,"port1_Zin_with_port2_reference_load",Port1ImpedanceWithPort2ReferenceLoad,"ohm");
            Row(csv,"port2_Zin_with_port1_reference_load",Port2ImpedanceWithPort1ReferenceLoad,"ohm");
            csv.AppendLine("diagnostic,value,unit");
            csv.Append("relative_reciprocity_mismatch,").Append(D(RelativeReciprocityMismatch)).AppendLine(",1");
            csv.Append("minimum_Hermitian_eigenvalue,").Append(F(MinimumHermitianEigenvalueOhms)).AppendLine(",ohm");
            csv.Append("return_loss_1,").Append(D(ReturnLoss1Db)).AppendLine(",dB");
            csv.Append("return_loss_2,").Append(D(ReturnLoss2Db)).AppendLine(",dB");
            csv.Append("transmission_21,").Append(D(Transmission21Db)).AppendLine(",dB");
            csv.Append("transmission_12,").Append(D(Transmission12Db)).AppendLine(",dB");
            csv.Append("VSWR_1,").Append(D(Vswr1)).AppendLine(",1");
            csv.Append("VSWR_2,").Append(D(Vswr2)).AppendLine(",1");
            csv.AppendLine("experiment,current_normalization_peak_A,V1_real,V1_imag,V2_real,V2_imag,max_relative_matrix_residual");
            foreach(var experiment in Experiments)
                csv.Append(experiment.DrivenPort).Append(",1,").Append(F(experiment.Voltage1.Real)).Append(',').Append(F(experiment.Voltage1.Imaginary))
                    .Append(',').Append(F(experiment.Voltage2.Real)).Append(',').Append(F(experiment.Voltage2.Imaginary)).Append(',')
                    .Append(F(experiment.MaximumRelativeResidual)).AppendLine();
            csv.AppendLine("# References are normalization, not extra stamped terminations. No complex-reference, de-embedding, distributed RF or broadband passivity certificate.");
            return csv.ToString();
        }
    }
}
