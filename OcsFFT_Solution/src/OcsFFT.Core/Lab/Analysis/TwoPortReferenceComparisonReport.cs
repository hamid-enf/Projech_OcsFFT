using System;
using System.Globalization;
using System.Text;
namespace Enf.OcsFFT.Core.Lab.Solver
{
    public sealed partial class TwoPortReferenceComparisonReport
    {
        public string ReferenceSha256 { get; set; }
        private static string F(double value)=>value.ToString("G17",CultureInfo.InvariantCulture);
        private static string D(double? value)=>value.HasValue?F(value.Value):"undefined";
        private static string Q(string value)
        {
            value=value??"";
            string trimmed=value.TrimStart();
            if(trimmed.Length>0&&"=+-@".IndexOf(trimmed[0])>=0)
                value="'"+value;
            return "\""+value.Replace("\"","\"\"")+"\"";
        }
        public string OverallStatus=>Outside>0?"observed tolerance exceedance":Indeterminate>0?"indeterminate (missing comparisons)":"within declared tolerances at compared points only";
        public string ToText()
        {
            var text=new StringBuilder("SAMPLED TWO-PORT REFERENCE COMPARISON — NOT CALIBRATION\n");
            text.Append("Reference label: ").AppendLine(ReferenceLabel);
            text.Append("Reference byte SHA-256: ").AppendLine(ReferenceSha256??"not supplied by caller");
            text.Append("Model port 1 (+/-): ").Append(Port1.Positive).Append(" / ").Append(Port1.Negative).Append("; Rref ").Append(F(Port1.ReferenceOhms)).AppendLine(" ohm");
            text.Append("Model port 2 (+/-): ").Append(Port2.Positive).Append(" / ").Append(Port2.Negative).Append("; Rref ").Append(F(Port2.ReferenceOhms)).AppendLine(" ohm");
            text.AppendLine("External file port numbering is assumed to match this order and polarity. File comments do not establish circuit-net identity.");
            text.Append("Overall: ").AppendLine(OverallStatus);
            text.Append("Within / outside / indeterminate frequencies: ").Append(Within).Append(" / ").Append(Outside).Append(" / ")
                .Append(Indeterminate).Append("; interpolated ").Append(Interpolated).AppendLine();
            text.Append("Complex tolerance: |Smodel-Sreference| <= ").Append(F(Options.AbsoluteTolerance)).Append(" + ")
                .Append(F(Options.RelativeTolerance)).AppendLine(" * |Sreference| (dimensionless, inclusive)");
            text.Append("Relative frequency matching tolerance: ").Append(F(Options.RelativeFrequencyTolerance)).AppendLine();
            text.Append("Interpolation: ").Append(Options.AllowInterpolation?"explicitly enabled":"disabled").Append("; maximum reference bracket frequency ratio ")
                .Append(F(Options.MaximumBracketRatio)).Append("; phase/dB floor ").Append(F(Options.PhaseFloor)).AppendLine();
            text.Append("Largest observed absolute complex error: ").Append(D(MaximumComplexError)).Append(" in ").Append(MaximumErrorEntry??"undefined")
                .Append(" at ").Append(D(MaximumErrorFrequencyHz)).AppendLine(" Hz");
            text.AppendLine("\nPER-ENTRY SUMMARIES: equally weighted compared frequencies, not bandwidth-weighted or independent statistical trials");
            foreach(var summary in TwoPortComparisonStatistics.Summarize(this))
                text.Append(summary.Entry).Append(": count ").Append(summary.Compared).Append("; outside ").Append(summary.Outside)
                    .Append("; interpolated ").Append(summary.Interpolated).Append("; mean absolute error ").Append(D(summary.MeanAbsoluteError))
                    .Append("; complex RMS error ").Append(D(summary.RootMeanSquaredComplexError)).Append("; maximum error/tolerance ratio ")
                    .Append(D(summary.MaximumToleranceRatio)).Append(" at ").Append(D(summary.WorstFrequencyHz)).Append(" Hz; undefined ratios ")
                    .Append(summary.UndefinedNormalizedErrors).AppendLine();
            foreach(var point in Points)
            {
                text.Append('\n').Append(F(point.FrequencyHz)).Append(" Hz: ").AppendLine(point.Status);
                if(point.Failure!=null)
                {
                    text.Append("  ").AppendLine(point.Failure);
                    continue;
                }
                text.Append("  Reference ").Append(point.Match.Interpolated?"INTERPOLATED bracket ":"matched frequency ")
                    .Append(F(point.Match.LowerHz)).Append(" .. ").Append(F(point.Match.UpperHz)).AppendLine(" Hz");
                foreach(var row in point.Entries)
                    text.Append("  ").Append(row.Entry).Append(": complex error ").Append(F(row.AbsoluteComplexError)).Append(" / allowed ")
                        .Append(F(row.AllowedComplexError)).Append("; relative error ").Append(D(row.RelativeComplexError))
                        .Append("; magnitude difference ").Append(D(row.MagnitudeDifferenceDb)).Append(" dB; wrapped phase difference ")
                        .Append(D(row.WrappedPhaseDifferenceDegrees)).Append(" deg; ").AppendLine(row.WithinTolerance?"within":"OUTSIDE");
            }
            text.AppendLine("\nINTERPRETATION LIMITS");
            text.AppendLine("- These are user-declared numeric tolerances, NOT automatically inferred instrument error bars, manufacturer calibration, metrology uncertainty or statistical confidence bounds.");
            text.AppendLine("- All four complex S entries must satisfy the tolerance for a frequency to be within. dB and phase differences are descriptive only, not additional acceptance tests. Near-zero phase/dB is undefined below the floor.");
            text.AppendLine("- Missing/failed model or reference points remain indeterminate, never counted within or silently removed. An observed exceedance remains an exceedance even if other frequencies are indeterminate.");
            text.AppendLine("- Frequency matching uses |fref-fmodel| / max(fref,fmodel). Nearest eligible frequency wins, lower frequency breaks exact-distance ties. No reference resistance renormalization or automatic port swapping.");
            text.AppendLine("- Optional interpolation is linear in complex RI versus log frequency between adjacent reference points only. It can alter resonances, phase and passivity; it is not a reference measurement at the requested frequency. Sparse gaps and extrapolation refuse.");
            text.AppendLine("- The reference file may have different fixtures, bias, temperature, calibration, loading and model validity. SHA-256 identifies bytes, not truth, provenance or authorization. No such conditions are guessed from numeric agreement.");
            text.AppendLine("- Comparison does not change topology, equipment settings, model coefficients or authored parameters. No automated fitting or claim of full-scope/99.99% physical equivalence.");
            return text.ToString();
        }
        public string ToCsv()
        {
            var csv=new StringBuilder("# Two-port sampled reference comparison; NOT calibration or global accuracy certificate\n");
            csv.Append("# reference_label=").Append(Q(ReferenceLabel)).Append(",sha256=").Append(Q(ReferenceSha256??"not supplied")).AppendLine();
            csv.Append("# overall=").Append(Q(OverallStatus)).AppendLine();
            csv.Append("# abs_tolerance=").Append(F(Options.AbsoluteTolerance)).Append(",relative_tolerance=").Append(F(Options.RelativeTolerance))
                .Append(",frequency_relative_tolerance=").Append(F(Options.RelativeFrequencyTolerance)).Append(",phase_floor=").Append(F(Options.PhaseFloor)).AppendLine();
            csv.Append("# interpolation=").Append(Options.AllowInterpolation?"enabled":"disabled").Append(",max_bracket_ratio=").Append(F(Options.MaximumBracketRatio)).AppendLine();
            csv.Append("# port1_positive=").Append(Q(Port1.Positive.Value)).Append(",port1_negative=").Append(Q(Port1.Negative.Value)).Append(",reference1_ohm=").Append(F(Port1.ReferenceOhms)).AppendLine();
            csv.Append("# port2_positive=").Append(Q(Port2.Positive.Value)).Append(",port2_negative=").Append(Q(Port2.Negative.Value)).Append(",reference2_ohm=").Append(F(Port2.ReferenceOhms)).AppendLine();
            csv.AppendLine("model_frequency_Hz,status,failure,reference_lower_Hz,reference_upper_Hz,interpolated");
            foreach(var point in Points)
                csv.Append(F(point.FrequencyHz)).Append(',').Append(Q(point.Status)).Append(',').Append(Q(point.Failure)).Append(',')
                    .Append(point.Match==null?"undefined":F(point.Match.LowerHz)).Append(',')
                    .Append(point.Match==null?"undefined":F(point.Match.UpperHz)).Append(',').Append(point.Match?.Interpolated==true?"true":"false").AppendLine();
            csv.AppendLine("# Complex RI values and exact comparison threshold; dB/phase are descriptive, not separate acceptance tests");
            csv.AppendLine("model_frequency_Hz,entry,model_real,model_imag,reference_real,reference_imag,absolute_complex_error,allowed_error,relative_complex_error,magnitude_difference_dB,wrapped_phase_difference_deg,within_tolerance");
            foreach(var point in Points)
                if(point.Entries!=null)
                    foreach(var row in point.Entries)
                        csv.Append(F(point.FrequencyHz)).Append(',').Append(row.Entry).Append(',').Append(F(row.Model.Real)).Append(',')
                            .Append(F(row.Model.Imaginary)).Append(',').Append(F(row.Reference.Real)).Append(',').Append(F(row.Reference.Imaginary))
                            .Append(',').Append(F(row.AbsoluteComplexError)).Append(',').Append(F(row.AllowedComplexError)).Append(',')
                            .Append(D(row.RelativeComplexError)).Append(',').Append(D(row.MagnitudeDifferenceDb)).Append(',')
                            .Append(D(row.WrappedPhaseDifferenceDegrees)).Append(',').Append(row.WithinTolerance?"true":"false").AppendLine();
            csv.AppendLine("# Per-entry summaries use equal frequency weights, NOT independent statistical evidence or bandwidth-integrated model error");
            csv.AppendLine("entry,compared,outside,interpolated,mean_absolute_error,RMS_complex_error,mean_difference_real,mean_difference_imag,max_tolerance_ratio,worst_ratio_frequency_Hz,undefined_ratios");
            foreach(var summary in TwoPortComparisonStatistics.Summarize(this))
                csv.Append(summary.Entry).Append(',').Append(summary.Compared).Append(',').Append(summary.Outside).Append(',')
                    .Append(summary.Interpolated).Append(',').Append(D(summary.MeanAbsoluteError)).Append(',').Append(D(summary.RootMeanSquaredComplexError)).Append(',')
                    .Append(D(summary.MeanComplexDifference?.Real)).Append(',').Append(D(summary.MeanComplexDifference?.Imaginary)).Append(',')
                    .Append(D(summary.MaximumToleranceRatio)).Append(',').Append(D(summary.WorstFrequencyHz)).Append(',').Append(summary.UndefinedNormalizedErrors).AppendLine();
            csv.AppendLine("# No hidden reference renormalization, port swaps, extrapolation, model fitting or manufacturer-accuracy inference.");
            return csv.ToString();
        }
    }
}
