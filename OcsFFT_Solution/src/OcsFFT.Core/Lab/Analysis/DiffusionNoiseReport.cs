using System;
using System.Text;
using Enf.OcsFFT.Core.Lab.Domain;
namespace Enf.OcsFFT.Core.Lab.Solver
{
    public sealed partial class DiffusionNoiseReport
    {
        private static string F(double value)=>value.ToString("G17",System.Globalization.CultureInfo.InvariantCulture);
        private static string Q(string value)
        {
            value=value??""; var trimmed=value.TrimStart();
            if(trimmed.Length>0&&"=+-@".IndexOf(trimmed[0])>=0) value="'"+value;
            return "\""+value.Replace("\"","\"\"")+"\"";
        }
        public string ToText()
        {
            var text=new StringBuilder("LOW-FREQUENCY DIFFUSION + JOHNSON NOISE — RESTRICTED n=1 MODEL\n");
            text.Append("Output v(").Append(Measured).Append(")-v(").Append(Reference).Append("); ambient ").Append(F(AmbientCelsius)).AppendLine(" C");
            text.Append("Band ").Append(F(Points[0].FrequencyHz)).Append(" .. ").Append(F(Points[Points.Count-1].FrequencyHz))
                .Append(" Hz; ").Append(Points.Count).Append(" points; ideal receiver pole ").Append(F(ReceiverPoleHz)).AppendLine(" Hz (zero disabled)");
            text.Append("Output RMS ").Append(F(RmsVolts)).Append(" V; variance ").Append(F(Variance)).AppendLine(" V^2");
            text.Append("Fine/coarse variance difference ").Append(F(QuadratureDifference)).AppendLine(" V^2; numerical diagnostic, not a rigorous error/physical accuracy bound");
            text.AppendLine("\nSOLVED DIODE NOISE PARAMETERS (one-sided current densities in A^2/Hz)");
            foreach(var d in Diodes)
            {
                text.Append(d.Component).Append(": terminal V ").Append(F(d.TerminalVoltage)).Append("; internal junction V ").Append(F(d.JunctionVoltage))
                    .Append("; net I ").Append(F(d.CurrentAmperes)).Append(" A; configured junction T ").Append(F(d.JunctionKelvin)).AppendLine(" K");
                text.Append("  forward/reverse carrier currents ").Append(F(d.ForwardCarrierCurrent)).Append(" / ").Append(F(d.ReverseCarrierCurrent))
                    .Append(" A; gd terminal ").Append(F(d.TerminalConductance)).AppendLine(" S");
                text.Append("  junction shot PSD ").Append(F(d.JunctionShotDensity)).Append("; junction-to-terminal factor ").Append(F(d.JunctionToTerminalFactor))
                    .Append("; terminal shot PSD ").Append(F(d.TerminalShotDensity)).Append("; terminal internal-Rs PSD ")
                    .Append(F(d.SeriesResistorTerminalDensity)).AppendLine();
            }
            text.AppendLine("\nINDEPENDENT SOURCE CONTRIBUTIONS: variances add; RMS values do not");
            foreach(var row in Contributions)
                text.Append(row.Primitive).Append(" / ").Append(row.Model).Append(": ").Append(F(row.Variance)).Append(" V^2; ")
                    .Append(F(row.RmsVolts)).AppendLine(" V RMS");
            text.AppendLine("\nATTRIBUTED SPECTRAL SUMMARY: receiver-weighted output contributions only");
            foreach(var source in SourceSpectra)
                text.Append(source.Primitive).Append(" / ").Append(source.Mechanism).Append(": variance fraction ")
                    .Append(source.FractionOfTotalVariance.HasValue?F(source.FractionOfTotalVariance.Value):"undefined").Append("; dominant at ")
                    .Append(source.DominantGridPoints).Append(" sampled frequencies; maximum density ").Append(F(source.ObservedMaximumDensity))
                    .Append(" V^2/Hz at ").Append(F(source.ObservedMaximumFrequency)).AppendLine(" Hz");
            text.AppendLine("Source fractions partition ONLY the included independent modeled noise variance, not uncertainty/model accuracy or all physical noise. Dominance ties retain first stable source; all-zero samples have no dominant source.");
            text.AppendLine("\nPHYSICAL ASSUMPTIONS / REFUSALS");
            text.AppendLine("- Classical one-sided diffusion noise: forward If=Is(T) exp(Vj/Vt), reverse Ir=Is(T), junction PSD 2q(If+Ir). Net current is If-Ir. The common 2q|Inet| approximation is NOT used near equilibrium.");
            text.AppendLine("- Only ideality n exactly 1 in the exponential region is supported. Recombination/ideality !=1, reverse model invalidity and numerical vcrit continuation refuse instead of receiving invented noise factors.");
            text.AppendLine("- Terminal current attenuation a=1/(1+Rs*gj). Shot terminal PSD is junction PSD*a^2. Internal series-R thermal noise becomes 4kT*Rs*gd_terminal^2 in parallel at terminals.");
            text.AppendLine("- At zero bias n=1, shot plus internal-Rs contribution satisfies the local 4kT*gd_terminal equilibrium identity. This is an analytic consistency condition, NOT manufacturer calibration.");
            text.AppendLine("- Internal diode Rs is NOT also added as an ordinary external Johnson resistor. Existing physical resistor/source-Rs noise is included separately. Tangent diode resistances are NEVER assigned Johnson noise again.");
            text.AppendLine("- Original independent AC signal phasors are zero. Configured source DC values determine supported diode/material bias. Linearized transfer is infinitesimal; 1 A injected basis is normalization, not physical drive.");
            text.AppendLine("- Junction/internal-Rs temperature uses the diode model's configured Kelvin value. Other physical resistors and source-Rs use ambient. No inferred diode self-heating or thermal-equilibrium coupling.");
            text.AppendLine("- Requested band is an explicit assumed low-frequency memoryless window. No automatic charge-lifetime cutoff is fabricated; the user must justify it. No shot-noise rolloff is modeled.");
            text.AppendLine("- No 1/f, generation-recombination, avalanche multiplication, tunnelling, correlated microscopic sources, quantum noise, junction/diffusion charge or reverse recovery. Not total physical noise or a 99.99% certificate.");
            text.AppendLine("- Finite-band log samples with trapezoids over linear Hz; narrow resonances may be missed. Ideal receiver weighting is not calibrated scope acquisition. No DC-to-infinity extrapolation.");
            return text.ToString();
        }
        public string ToCsv()
        {
            var csv=new StringBuilder("# Restricted low-frequency n=1 diffusion shot + physical resistor Johnson noise; NOT total physical noise\n");
            csv.Append("# measured=").Append(Q(Measured.Value)).Append(",reference=").Append(Q(Reference.Value)).Append(",ambient_C=").Append(F(AmbientCelsius))
                .Append(",receiver_pole_Hz=").Append(F(ReceiverPoleHz)).AppendLine();
            csv.Append("# band_rms_V=").Append(F(RmsVolts)).Append(",variance_V2=").Append(F(Variance)).Append(",quadrature_difference_V2=").Append(F(QuadratureDifference)).AppendLine();
            csv.AppendLine("# User-assumed memoryless low-frequency band; no charge-lifetime cutoff, flicker, breakdown, thermal feedback or manufacturer calibration");
            csv.AppendLine("diode,terminal_V,junction_V,net_I_A,configured_T_K,forward_I_A,reverse_I_A,terminal_gd_S,junction_to_terminal_factor,junction_shot_A2_per_Hz,terminal_shot_A2_per_Hz,internal_Rs_terminal_A2_per_Hz");
            foreach(var d in Diodes)
                csv.Append(Q(d.Component.Value)).Append(',').Append(F(d.TerminalVoltage)).Append(',').Append(F(d.JunctionVoltage)).Append(',')
                    .Append(F(d.CurrentAmperes)).Append(',').Append(F(d.JunctionKelvin)).Append(',').Append(F(d.ForwardCarrierCurrent)).Append(',')
                    .Append(F(d.ReverseCarrierCurrent)).Append(',').Append(F(d.TerminalConductance)).Append(',').Append(F(d.JunctionToTerminalFactor))
                    .Append(',').Append(F(d.JunctionShotDensity)).Append(',').Append(F(d.TerminalShotDensity)).Append(',').Append(F(d.SeriesResistorTerminalDensity)).AppendLine();
            csv.AppendLine("frequency_Hz,total_PSD_V2_per_Hz,total_ASD_V_per_sqrtHz,cumulative_variance_V2");
            foreach(var p in Points)
                csv.Append(F(p.FrequencyHz)).Append(',').Append(F(p.OutputPowerDensity)).Append(',').Append(F(p.VoltsPerRootHz)).Append(',')
                    .Append(F(p.CumulativeVariance)).AppendLine();
            csv.AppendLine("primitive,noise_mechanism,integrated_variance_V2,RMS_V");
            foreach(var c in Contributions)
                csv.Append(Q(c.Primitive.Value)).Append(',').Append(Q(c.Model)).Append(',').Append(F(c.Variance)).Append(',').Append(F(c.RmsVolts)).AppendLine();
            csv.AppendLine("# Exact receiver-weighted per-source spectra; all included independent mechanisms retained");
            csv.AppendLine("primitive,mechanism,frequency_Hz,output_PSD_V2_per_Hz");
            foreach(var source in SourceSpectra)
                for(int i=0;i<Points.Count;i++)
                    csv.Append(Q(source.Primitive.Value)).Append(',').Append(Q(source.Mechanism)).Append(',')
                        .Append(F(Points[i].FrequencyHz)).Append(',').Append(F(source.OutputDensities[i])).AppendLine();
            csv.AppendLine("# No double counting of diode differential resistance or internal Rs; independent source variances add, RMS values do not.");
            return csv.ToString();
        }
    }
}
