using System;
using System.Globalization;
using System.Text;
namespace Enf.OcsFFT.Core.Lab.Solver
{
    public sealed partial class ResistorCrossNoiseReport
    {
        public double Rms1Volts=>Math.Sqrt(Variance1);
        public double Rms2Volts=>Math.Sqrt(Variance2);
        public double DifferentialRmsVolts=>Math.Sqrt(DifferentialVariance);
        private static string F(double value)=>value.ToString("G17",CultureInfo.InvariantCulture);
        private static string N(double? value)=>value.HasValue?F(value.Value):"undefined";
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
            var text=new StringBuilder("TWO-OUTPUT RESISTOR JOHNSON CROSS SPECTRUM — NOT TOTAL NOISE\n");
            text.Append("Output 1: v(").Append(Output1.Positive).Append(")-v(").Append(Output1.Negative).AppendLine(")");
            text.Append("Output 2: v(").Append(Output2.Positive).Append(")-v(").Append(Output2.Negative).AppendLine(")");
            text.Append("Band ").Append(F(Points[0].FrequencyHz)).Append(" .. ").Append(F(Points[Points.Count-1].FrequencyHz))
                .Append(" Hz; ").Append(Points.Count).Append(" logarithmic samples; ambient ").Append(F(AmbientCelsius)).AppendLine(" C");
            text.Append("Ideal receiver poles 1/2: ").Append(F(Pole1Hz)).Append(" / ").Append(F(Pole2Hz)).AppendLine(" Hz (zero = disabled)");
            text.Append("Output RMS 1/2: ").Append(F(Rms1Volts)).Append(" / ").Append(F(Rms2Volts)).AppendLine(" V");
            text.Append("Output 1 minus output 2 RMS: ").Append(F(DifferentialRmsVolts)).Append(" V; variance ").Append(F(DifferentialVariance)).AppendLine(" V^2");
            text.Append("Integrated cross spectrum 12: ").Append(F(CrossIntegral12.Real)).Append(" + j(").Append(F(CrossIntegral12.Imaginary)).AppendLine(") V^2");
            text.Append("Zero-lag real correlation: ").Append(N(IntegratedRealCorrelation)).AppendLine();
            text.Append("Differential fine/coarse variance difference: ").Append(F(DifferentialQuadratureDifference)).AppendLine(" V^2 (diagnostic, NOT a guaranteed error bound)");
            text.AppendLine(IntegratedCovarianceDiagnostics.ToText());
            text.Append("Maximum spectral differential-identity residual: ").Append(F(MaximumSpectralIdentityResidual)).AppendLine();
            if(ThermalEquilibrium!=null)
            {
                text.AppendLine(ThermalEquilibrium.Stability);
                foreach(var t in ThermalEquilibrium.Resistors)
                    text.Append(t.Component).Append(" frozen DC equilibrium ").Append(F(t.Celsius)).Append(" C; ").Append(F(t.PowerWatts)).AppendLine(" W");
            }
            text.AppendLine("\nINTEGRATED INDEPENDENT PRIMITIVE CONTRIBUTIONS (sorted by differential variance)");
            foreach(var row in Contributions)
                text.Append(row.Primitive).Append(" / ").Append(row.Model).Append(": RMS1 ").Append(F(Math.Sqrt(row.Variance1)))
                    .Append(" V; RMS2 ").Append(F(Math.Sqrt(row.Variance2))).Append(" V; difference RMS ")
                    .Append(F(Math.Sqrt(row.DifferentialVariance))).Append(" V; cross integral ").Append(F(row.CrossIntegral12.Real))
                    .Append(" + j(").Append(F(row.CrossIntegral12.Imaginary)).AppendLine(") V^2");
            text.AppendLine("\nCONVENTIONS / LIMITATIONS");
            text.AppendLine("- One-sided spectra. S12 = sum Sn H1 conjugate(H2), so S21 = conjugate(S12). Cross phase is phase(output 1) minus phase(output 2) under this convention.");
            text.AppendLine("- Each primitive noise source is independent of other primitive sources, but its two output responses are NOT independent. Differential PSD is accumulated directly as sum Sn |H1-H2|^2 to avoid subtracting nearly equal auto/cross powers.");
            text.AppendLine("- Magnitude-squared coherence = |S12|^2/(S11 S22). It is undefined if either autospectrum is zero, not a fabricated zero. Tiny numerical excursions above one (<=1e-8 in normalized amplitude) are clipped; larger violations refuse.");
            text.AppendLine("- Real covariance at zero lag is Re(integral S12 df). The imaginary integral is retained as quadrature cross-spectrum information, NOT an imaginary real-process covariance.");
            text.AppendLine("- Correlation coefficient uses real covariance divided by RMS1 RMS2. It is not integrated coherence, causal coupling, source correlation or a time-lag estimator.");
            text.AppendLine("- Receiver Hk=1/(1+j f/fck) is complex weighting, not magnitude-only filtering. Separate pole phases can affect differential noise and cross phase. These poles are not a calibrated two-channel scope receiver.");
            text.AppendLine("- Integration is trapezoidal in linear Hz on a finite log-spaced grid. Coarse/fine difference is not a physical/model accuracy estimate. Narrow spectral features may be missed; no DC-to-infinity extrapolation.");
            text.AppendLine("- Original independent AC signal drives are zero; configured DC values retain local diode/material bias. Optional resistor DC equilibrium is frozen during the spectrum; no dynamic thermal fluctuation feedback.");
            text.AppendLine("- Diode derivative resistors are not physical Johnson resistors. No diode shot/flicker/excess/correlated-source/quantum noise, semiconductor charge/recovery, ADC quantization, channel crosstalk calibration or total accuracy guarantee.");
            text.AppendLine("- Identical outputs with identical receivers cancel exactly within the model; reversing one output changes cross sign and increases the difference. This is not proof a real instrument has zero residual common-mode noise.");
            return text.ToString();
        }
        public string ToCsv()
        {
            var csv=new StringBuilder("# Two-output one-sided classical resistor Johnson cross spectrum, NOT total physical noise\n");
            csv.Append("# S12=sum Sn H1 conj(H2); differential=sum Sn |H1-H2|^2; imaginary integral is NOT imaginary zero-lag real covariance\n");
            csv.Append("# output1_positive=").Append(Q(Output1.Positive.Value)).Append(",output1_negative=").Append(Q(Output1.Negative.Value)).AppendLine();
            csv.Append("# output2_positive=").Append(Q(Output2.Positive.Value)).Append(",output2_negative=").Append(Q(Output2.Negative.Value)).AppendLine();
            csv.Append("# ambient_C=").Append(F(AmbientCelsius)).Append(",receiver1_Hz=").Append(F(Pole1Hz)).Append(",receiver2_Hz=").Append(F(Pole2Hz)).AppendLine();
            csv.Append("# rms1_V=").Append(F(Rms1Volts)).Append(",rms2_V=").Append(F(Rms2Volts)).Append(",difference_rms_V=").Append(F(DifferentialRmsVolts)).AppendLine();
            csv.Append("# integrated_real_correlation=").Append(N(IntegratedRealCorrelation)).Append(",difference_quadrature_diagnostic_V2=").Append(F(DifferentialQuadratureDifference)).AppendLine();
            if(ThermalEquilibrium!=null)
            {
                csv.Append("# equilibrium=").Append(Q(ThermalEquilibrium.Stability)).AppendLine();
                foreach(var t in ThermalEquilibrium.Resistors)
                    csv.Append("# thermal,").Append(Q(t.Component.Value)).Append(',').Append(F(t.Celsius)).Append(",C,").Append(F(t.PowerWatts)).AppendLine(",W");
            }
            csv.Append("# integrated_covariance_check=").Append(Q(IntegratedCovarianceDiagnostics.ToText())).AppendLine();
            csv.Append("# maximum_spectral_identity_residual=").Append(F(MaximumSpectralIdentityResidual)).AppendLine();
            csv.AppendLine("frequency_Hz,S11_V2_per_Hz,S22_V2_per_Hz,S12_real_V2_per_Hz,S12_imag_V2_per_Hz,difference_PSD_V2_per_Hz,magnitude_squared_coherence,cross_phase_deg,ASD1_V_per_sqrtHz,ASD2_V_per_sqrtHz,difference_ASD_V_per_sqrtHz,cumulative_variance1_V2,cumulative_variance2_V2,cumulative_cross_real_V2,cumulative_cross_imag_V2,cumulative_difference_variance_V2");
            foreach(var point in Points)
                csv.Append(F(point.FrequencyHz)).Append(',').Append(F(point.Density1)).Append(',').Append(F(point.Density2)).Append(',')
                    .Append(F(point.CrossDensity12.Real)).Append(',').Append(F(point.CrossDensity12.Imaginary)).Append(',')
                    .Append(F(point.DifferentialDensity)).Append(',').Append(N(point.MagnitudeSquaredCoherence)).Append(',')
                    .Append(N(point.CrossPhaseDegrees)).Append(',').Append(F(point.AmplitudeDensity1)).Append(',')
                    .Append(F(point.AmplitudeDensity2)).Append(',').Append(F(point.DifferentialAmplitudeDensity)).Append(',')
                    .Append(F(point.CumulativeVariance1)).Append(',').Append(F(point.CumulativeVariance2)).Append(',')
                    .Append(F(point.CumulativeCrossCovariance.Real)).Append(',').Append(F(point.CumulativeCrossCovariance.Imaginary)).Append(',')
                    .Append(F(point.CumulativeDifferentialVariance)).AppendLine();
            csv.AppendLine("# Per-source integrals: independent source variances add; RMS values do not");
            csv.AppendLine("primitive,model,variance1_V2,variance2_V2,cross_real_V2,cross_imag_V2,difference_variance_V2");
            foreach(var row in Contributions)
                csv.Append(Q(row.Primitive.Value)).Append(',').Append(Q(row.Model)).Append(',').Append(F(row.Variance1)).Append(',')
                    .Append(F(row.Variance2)).Append(',').Append(F(row.CrossIntegral12.Real)).Append(',').Append(F(row.CrossIntegral12.Imaginary))
                    .Append(',').Append(F(row.DifferentialVariance)).AppendLine();
            csv.AppendLine("# Finite-band trapezoidal estimate only; no total noise, physical calibration or scope common-mode rejection certificate.");
            return csv.ToString();
        }
    }
}
