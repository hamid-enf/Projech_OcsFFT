using System;
using System.Globalization;
using System.Text;
using System.Threading;
namespace Enf.OcsFFT.Core.Lab.Solver
{
    public sealed partial class DiodeThermalNoiseReport
    {
        private static string Number(double value)
        {
            return value.ToString("G17", CultureInfo.InvariantCulture);
        }
        private static string Optional(double? value)
        {
            return value.HasValue ? Number(value.Value) : "undefined";
        }
        private static string Cell(string value)
        {
            value = value ?? "";
            string trimmed = value.TrimStart();
            if (trimmed.Length > 0 && "=+-@".IndexOf(trimmed[0]) >= 0)
                value = "'" + value;
            return "\"" + value.Replace("\"", "\"\"") + "\"";
        }
        public string ToText(CancellationToken cancellation = default(CancellationToken))
        {
            var text = new StringBuilder("ACCEPTED DIODE THERMAL BIAS / FROZEN-TEMPERATURE NOISE COMPARISON\n");
            text.AppendLine("Both spectra use the same included n=1 diffusion/internal-Rs/physical-resistor noise mechanisms and identical band/grid/receiver settings.");
            text.Append("Ambient-isothermal variance ").Append(Number(AmbientSpectrum.Variance)).Append(" V^2; RMS ")
                .Append(Number(AmbientSpectrum.RmsVolts)).AppendLine(" V");
            text.Append("Accepted-heated variance ").Append(Number(HeatedSpectrum.Variance)).Append(" V^2; RMS ")
                .Append(Number(HeatedSpectrum.RmsVolts)).AppendLine(" V");
            text.Append("Signed variance change ").Append(Number(VarianceChange)).Append(" V^2; signed RMS change ")
                .Append(Number(RmsChangeVolts)).AppendLine(" V");
            text.Append("Heated / ambient variance ratio ").Append(Optional(HeatedToAmbientVarianceRatio))
                .Append("; signed source-change closure residual ").Append(Number(SourceChangeClosureResidual)).AppendLine(" V^2");
            text.Append("Signed spectral-change integral closure residual ").Append(Number(FrequencyChangeClosureResidual)).AppendLine(" V^2");
            text.Append("Planned whole thermal / dual-spectrum work estimate ").Append(Number(PlannedDenseWork)).AppendLine();
            text.AppendLine("\nSOURCE-ATTRIBUTED VARIANCE CHANGES");
            foreach (var source in Sources)
            {
                cancellation.ThrowIfCancellationRequested();
                text.Append(source.Primitive).Append(" / ").Append(source.Mechanism).Append(": ambient ")
                    .Append(Number(source.AmbientVariance)).Append("; heated ").Append(Number(source.HeatedVariance))
                    .Append("; signed change ").Append(Number(source.VarianceChange)).Append(" V^2; ratio ")
                    .Append(Optional(source.HeatedToAmbientRatio)).AppendLine();
            }
            text.AppendLine("\nBAND-ATTRIBUTED VARIANCE CHANGES");
            for (int i = 0; i < AmbientBands.Bands.Count; i++)
            {
                cancellation.ThrowIfCancellationRequested();
                var a = AmbientBands.Bands[i];
                var b = HeatedBands.Bands[i];
                text.Append(i + 1).Append(": ").Append(Number(a.StartHz)).Append(" .. ").Append(Number(a.StopHz))
                    .Append(" Hz; ambient ").Append(Number(a.Variance)).Append("; heated ").Append(Number(b.Variance))
                    .Append("; change ").Append(Number(b.Variance - a.Variance)).AppendLine(" V^2");
            }
            text.AppendLine("\nCAUSAL / PHYSICAL INTERPRETATION");
            text.AppendLine("Ambient baseline means ALL diode temperatures reset to ambient while retaining original Is reference temperatures and electrical coefficients.");
            text.AppendLine("Heated spectrum freezes each diode at the final ACTUALLY SOLVED accepted thermal temperature, not its next target or original configured temperature.");
            text.AppendLine("The noise solve must reproduce final diode voltage/current/conductance to relative 1e-8 and exact configured temperature; inconsistent handoffs refuse.");
            text.AppendLine("Physical external resistors/source-Rs remain at ambient in BOTH spectra. Their output contribution may change because diode bias and circuit transfer change.");
            text.AppendLine("Signed source changes partition total included variance change; they are not additional independent noise generators. They may be negative.");
            text.AppendLine("Neither RMS changes nor signed changes can be summed as independent RMS sources. Zero baseline gives undefined ratios, not invented infinities.");
            text.AppendLine("This is a frozen-temperature comparison, NOT electrothermal fluctuation noise or a dynamic thermal feedback transfer calculation.");
            text.AppendLine("Temperature-dependent noise strength AND electrical transfer/bias change together; differences do NOT isolate either mechanism as a separate causal effect.");
            text.AppendLine("Generic XTI=3/Eg=1.11eV and user-supplied lumped theta restrictions remain; no manufacturer calibration, resistor self-heating or mutual thermal coupling.");
            text.AppendLine("Only n=1 exponential-region low-frequency diffusion noise is supported. No flicker, avalanche, recovery, charge, quantum or omitted-noise accuracy claim.");
            text.AppendLine("Finite sampled band only. Band diagnostics are not convergence or hidden-resonance guarantees. Thermal residual acceptance is not dynamic stability proof.");
            text.AppendLine("No scene/project/configured temperature changes. Combined result is atomic: failed thermal acceptance or either spectrum produces no partial comparison.");
            cancellation.ThrowIfCancellationRequested();
            text.AppendLine("\nTHERMAL ASSUMPTIONS AND ACCEPTED ITERATION HISTORY");
            text.Append(Thermal.ToText());
            text.AppendLine("\nAMBIENT SPECTRUM / MODEL QUALIFICATIONS");
            text.Append(AmbientSpectrum.ToText());
            cancellation.ThrowIfCancellationRequested();
            text.AppendLine("\nHEATED SPECTRUM / MODEL QUALIFICATIONS");
            text.Append(HeatedSpectrum.ToText());
            cancellation.ThrowIfCancellationRequested();
            return text.ToString();
        }
        public string ToCsv(CancellationToken cancellation = default(CancellationToken))
        {
            var csv = new StringBuilder("# Frozen-temperature noise comparison following accepted diode-only common electrothermal DC\n");
            csv.AppendLine("# NOT thermal fluctuation noise; generic XTI3/Eg1.11eV; no manufacturer calibration or dynamic stability claim");
            csv.AppendLine("ambient_variance_V2,heated_variance_V2,signed_variance_change_V2,signed_RMS_change_V,heated_to_ambient_variance_ratio,source_change_closure_residual_V2,spectral_change_closure_residual_V2,planned_dense_work");
            csv.Append(Number(AmbientSpectrum.Variance)).Append(',').Append(Number(HeatedSpectrum.Variance))
                .Append(',').Append(Number(VarianceChange)).Append(',').Append(Number(RmsChangeVolts))
                .Append(',').Append(Optional(HeatedToAmbientVarianceRatio)).Append(',').Append(Number(SourceChangeClosureResidual))
                .Append(',').Append(Number(FrequencyChangeClosureResidual)).Append(',').Append(Number(PlannedDenseWork)).AppendLine();
            csv.AppendLine("primitive,mechanism,ambient_variance_V2,heated_variance_V2,signed_change_V2,heated_to_ambient_ratio");
            foreach (var source in Sources)
            {
                cancellation.ThrowIfCancellationRequested();
                csv.Append(Cell(source.Primitive.Value)).Append(',').Append(Cell(source.Mechanism)).Append(',')
                    .Append(Number(source.AmbientVariance)).Append(',').Append(Number(source.HeatedVariance)).Append(',')
                    .Append(Number(source.VarianceChange)).Append(',').Append(Optional(source.HeatedToAmbientRatio)).AppendLine();
            }
            csv.AppendLine("frequency_Hz,ambient_PSD_V2_per_Hz,heated_PSD_V2_per_Hz,signed_PSD_change_V2_per_Hz,heated_to_ambient_ratio");
            foreach (var point in Frequencies)
            {
                cancellation.ThrowIfCancellationRequested();
                csv.Append(Number(point.FrequencyHz)).Append(',').Append(Number(point.AmbientDensity)).Append(',')
                    .Append(Number(point.HeatedDensity)).Append(',').Append(Number(point.DensityChange)).Append(',')
                    .Append(Optional(point.HeatedToAmbientRatio)).AppendLine();
            }
            csv.AppendLine("band,start_Hz,stop_Hz,ambient_variance_V2,heated_variance_V2,signed_change_V2");
            for (int i = 0; i < AmbientBands.Bands.Count; i++)
            {
                var a = AmbientBands.Bands[i];
                var b = HeatedBands.Bands[i];
                csv.Append(i + 1).Append(',').Append(Number(a.StartHz)).Append(',').Append(Number(a.StopHz)).Append(',')
                    .Append(Number(a.Variance)).Append(',').Append(Number(b.Variance)).Append(',').Append(Number(b.Variance - a.Variance)).AppendLine();
            }
            cancellation.ThrowIfCancellationRequested();
            csv.AppendLine("# THERMAL ASSUMPTIONS / ITERATIONS").Append(Thermal.ToCsv());
            csv.AppendLine("# AMBIENT ISOTHERMAL FULL SPECTRUM").Append(AmbientSpectrum.ToCsv());
            cancellation.ThrowIfCancellationRequested();
            csv.AppendLine("# ACCEPTED HEATED FULL SPECTRUM").Append(HeatedSpectrum.ToCsv());
            csv.AppendLine("# AMBIENT BANDS / SOURCE LEDGER").Append(AmbientBands.ToCsv());
            cancellation.ThrowIfCancellationRequested();
            csv.AppendLine("# HEATED BANDS / SOURCE LEDGER").Append(HeatedBands.ToCsv());
            cancellation.ThrowIfCancellationRequested();
            return csv.ToString();
        }
    }
}
