using System;
using System.Globalization;
using System.Text;
namespace Enf.OcsFFT.Core.Lab.Solver
{
    public sealed partial class AcBandUncertaintyReport
    {
        private static string F(double value)
        {
            return value.ToString("G17",CultureInfo.InvariantCulture);
        }
        private static string N(double? value)
        {
            return value.HasValue?F(value.Value):"undefined";
        }
        private static string Id(int? value)
        {
            return value.HasValue?value.Value.ToString(CultureInfo.InvariantCulture):"undefined";
        }
        private static string Q(string value)
        {
            value=value??"";
            string trimmed=value.TrimStart();
            if(trimmed.Length>0&&"=+-@".IndexOf(trimmed[0])>=0)
                value="'"+value;
            return "\""+value.Replace("\"","\"\"")+"\"";
        }
        public string ToText()
        {
            var text=new StringBuilder("BANDED AC UNCERTAINTY — SAMPLED RESPONSE ENVELOPES ONLY\n");
            text.Append("Mode ").Append(Design.Mode).Append("; seed ").Append(Design.Seed.ToString(CultureInfo.InvariantCulture))
                .Append("; samples ").Append(Runs.Count).Append("; groups ").Append(Design.GroupCount).AppendLine();
            text.Append("Band ").Append(F(Frequencies[0])).Append(" .. ").Append(F(Frequencies[Frequencies.Count-1])).Append(" Hz; ")
                .Append(Frequencies.Count).Append(" actual grid points including mask knots; ambient ").Append(F(AmbientCelsius)).AppendLine(" C");
            text.Append("Output v(").Append(Measured).Append(")-v(").Append(Reference).AppendLine(") in volts, NOT normalized gain");
            text.Append("Excitation: ").AppendLine(ExcitationDescription);
            text.Append("Mask: ").AppendLine(Mask==null?"not requested":Mask.Description+"; limits interpolated linearly in Hz and volts; no extrapolation");
            if(Mask!=null)
                foreach(var knot in Mask.Knots)
                    text.Append("  mask knot ").Append(F(knot.FrequencyHz)).Append(" Hz: ").Append(F(knot.MinimumVolts))
                        .Append(" .. ").Append(F(knot.MaximumVolts)).AppendLine(" V");
            if(Parameters.Count==0)
                text.AppendLine("No varying supported intervals declared: one typical curve, NOT proof of zero physical uncertainty.");
            int complete=0,violated=0,within=0,indeterminate=0;
            foreach(var run in Runs)
            {
                if(run.Complete)
                    complete++;
                if(run.ViolatingPoints>0)
                    violated++;
                else if(Mask!=null&&run.Complete)
                    within++;
                else if(Mask!=null)
                    indeterminate++;
            }
            text.Append("Complete sampled curves ").Append(complete).Append('/').Append(Runs.Count).AppendLine();
            if(Mask!=null)
                text.Append("Observed violation / within at sampled points / indeterminate counts: ").Append(violated).Append(" / ")
                    .Append(within).Append(" / ").Append(indeterminate).AppendLine(" (NOT physical yield estimates)");
            text.AppendLine("Baseline typical curve:");
            AppendRun(text,Baseline);
            text.AppendLine("\nPOINTWISE ENVELOPES: successful samples at each frequency; baseline excluded");
            foreach(var envelope in Envelopes)
            {
                var s=envelope.Statistics;
                text.Append(F(envelope.FrequencyHz)).Append(" Hz: min / P05 / median / P95 / max = ")
                    .Append(N(s.MinimumMagnitude)).Append(" / ").Append(N(s.MagnitudeP05)).Append(" / ").Append(N(s.MagnitudeMedian))
                    .Append(" / ").Append(N(s.MagnitudeP95)).Append(" / ").Append(N(s.MaximumMagnitude)).Append(" V; accepted/refused ")
                    .Append(s.Successful).Append('/').Append(s.Refused).Append("; min/max sample ").Append(Id(envelope.MinimumSample))
                    .Append('/').Append(Id(envelope.MaximumSample)).AppendLine();
            }
            text.AppendLine("\nSAMPLE SUMMARIES: peaks only among accepted grid points; partial curves explicitly identified");
            foreach(var run in Runs)
                AppendRun(text,run);
            text.AppendLine("\nDECLARED VARYING INTERVALS");
            foreach(var p in Parameters)
            {
                var s=p.Specification;
                text.Append(p.Key).Append(" / ").Append(p.Path).Append(" : ").Append(F(s.Min)).Append(" / ").Append(F(s.Typ))
                    .Append(" / ").Append(F(s.Max)).Append(' ').Append(s.Unit).Append("; ").Append(Design.ParameterGroups[p.Key])
                    .Append("; ").Append(s.Provenance).AppendLine();
            }
            text.AppendLine("\nHELD FIXED / QUALIFICATIONS");
            foreach(string line in HeldFixed)
                text.Append("- ").AppendLine(line);
            text.AppendLine("- Every curve uses ONE joint assignment across ALL frequencies. Supported DC bias is recomputed once per variant, then frozen while local AC frequency changes.");
            text.AppendLine("- Pointwise envelopes and percentiles can come from different samples. They are NOT a realizable curve or simultaneous confidence band. Refused samples can change the conditioning set with frequency.");
            text.AppendLine("- No interpolation of response, adaptive peak search, continuous-band pass/fail, guaranteed extrema or resonance bandwidth estimate. Narrow resonances and crossings between grid points can be missed; refine the grid.");
            text.AppendLine("- Uniform sampling is an assumed synthetic law, not manufacturer statistics. Joint endpoints are deterministic corners, not a nonlinear worst-case guarantee. Shared quantile groups are not arbitrary covariance models.");
            text.AppendLine("- Refused points and assignments remain in CSV; no replacement draws, zero substitution or silent complete-case filtering. A violation observed on a partial curve remains an observed violation, not an indeterminate pass.");
            text.AppendLine("- Mask comparisons are exact floating-point voltage comparisons with inclusive boundaries. No automatic numerical acceptance tolerance or manufacturer accuracy allowance.");
            text.AppendLine("- No electrothermal equilibrium/feedback, total noise, calibrated material losses/hysteresis, semiconductor charge/recovery or full equipment uncertainty. No physical yield, safety, accuracy or 99.99% certificate.");
            return text.ToString();
        }
        private static void AppendRun(StringBuilder text,AcBandRun run)
        {
            text.Append("sample ").Append(run.Index).Append(run.Complete?" complete":" PARTIAL/REFUSED").Append("; refused points ")
                .Append(run.RefusedPoints).Append("; ").Append(run.MaskStatus).Append("; minimum sampled mask margin ")
                .Append(N(run.MinimumMaskMarginVolts)).Append(" V; observed peak ");
            if(run.ObservedPeak.HasValue)
                text.Append(F(run.ObservedPeak.Value.Magnitude)).Append(" V at ").Append(F(run.ObservedPeak.Value.FrequencyHz)).Append(" Hz");
            else
                text.Append("undefined");
            text.AppendLine();
            foreach(var cell in run.Cells)
                if(cell.Failure!=null)
                    text.Append("  ").Append(F(cell.FrequencyHz)).Append(" Hz refused: ").AppendLine(cell.Failure);
        }
        public string ToCsv()
        {
            var csv=new StringBuilder("# Banded AC uncertainty; sampled envelopes only, no continuous-band or probability guarantee\n");
            csv.Append("# mode=").Append(Design.Mode).Append(",seed=").Append(Design.Seed.ToString(CultureInfo.InvariantCulture))
                .Append(",ambient_C=").Append(F(AmbientCelsius)).AppendLine();
            csv.Append("# measured=").Append(Q(Measured.Value)).Append(",reference=").Append(Q(Reference.Value)).AppendLine();
            csv.Append("# excitation=").Append(Q(ExcitationDescription)).AppendLine();
            foreach(string held in HeldFixed)
                csv.Append("# held_fixed=").Append(Q(held)).AppendLine();
            csv.AppendLine("# Mask: linear Hz/volts interpolation; inclusive boundaries; no response interpolation or off-grid guarantee");
            csv.Append("# mask_description=").Append(Q(Mask?.Description??"not requested")).AppendLine();
            csv.AppendLine("mask_frequency_Hz,minimum_V,maximum_V");
            if(Mask!=null)
                foreach(var knot in Mask.Knots)
                    csv.Append(F(knot.FrequencyHz)).Append(',').Append(F(knot.MinimumVolts)).Append(',').Append(F(knot.MaximumVolts)).AppendLine();
            csv.AppendLine("parameter_key,owner,path,unit,min,typ,max,group,provenance");
            foreach(var p in Parameters)
            {
                var s=p.Specification;
                csv.Append(Q(p.Key)).Append(',').Append(Q(p.Owner.Value)).Append(',').Append(Q(p.Path)).Append(',').Append(Q(s.Unit))
                    .Append(',').Append(F(s.Min)).Append(',').Append(F(s.Typ)).Append(',').Append(F(s.Max)).Append(',')
                    .Append(Q(Design.ParameterGroups[p.Key])).Append(',').Append(Q(s.Provenance.ToString())).AppendLine();
            }
            csv.AppendLine("# Full assignments: sample 0 is typical baseline, never included in envelope statistics");
            csv.Append("sample");
            foreach(var p in Parameters)
                csv.Append(',').Append(Q(p.Key));
            csv.AppendLine();
            AssignmentsCsv(csv,Baseline);
            foreach(var run in Runs)
                AssignmentsCsv(csv,run);
            csv.AppendLine("sample,complete,refused_points,violating_points,mask_status,min_sampled_margin_V,observed_peak_Hz,observed_peak_V");
            SummaryCsv(csv,Baseline);
            foreach(var run in Runs)
                SummaryCsv(csv,run);
            csv.AppendLine("# Pointwise statistics conditional on successful samples at that frequency; NOT a simultaneous band");
            csv.AppendLine("frequency_Hz,accepted,refused,min_V,P05_V,median_V,P95_V,max_V,mean_V,sample_stddev_V,min_sample,max_sample,violating_samples");
            foreach(var envelope in Envelopes)
            {
                var s=envelope.Statistics;
                csv.Append(F(envelope.FrequencyHz)).Append(',').Append(s.Successful).Append(',').Append(s.Refused).Append(',')
                    .Append(N(s.MinimumMagnitude)).Append(',').Append(N(s.MagnitudeP05)).Append(',').Append(N(s.MagnitudeMedian)).Append(',')
                    .Append(N(s.MagnitudeP95)).Append(',').Append(N(s.MaximumMagnitude)).Append(',').Append(N(s.MeanMagnitude)).Append(',')
                    .Append(N(s.SampleStandardDeviationMagnitude)).Append(',').Append(Id(envelope.MinimumSample)).Append(',')
                    .Append(Id(envelope.MaximumSample)).Append(',').Append(envelope.ViolatingSamples).AppendLine();
            }
            csv.AppendLine("# All attempted responses including refusals; one joint assignment per curve");
            csv.AppendLine("sample,frequency_Hz,status,failure,real_V,imaginary_V,magnitude_V,phase_deg,signed_mask_margin_V");
            CellsCsv(csv,Baseline);
            foreach(var run in Runs)
                CellsCsv(csv,run);
            csv.AppendLine("# No continuous-band pass, physical yield, manufacturer distribution, total accuracy or worst-case certification.");
            return csv.ToString();
        }
        private void AssignmentsCsv(StringBuilder csv,AcBandRun run)
        {
            csv.Append(run.Index);
            foreach(var p in Parameters)
                csv.Append(',').Append(F(run.Assignments[p.Key]));
            csv.AppendLine();
        }
        private static void SummaryCsv(StringBuilder csv,AcBandRun run)
        {
            csv.Append(run.Index).Append(',').Append(run.Complete?"true":"false").Append(',').Append(run.RefusedPoints).Append(',')
                .Append(run.ViolatingPoints).Append(',').Append(Q(run.MaskStatus)).Append(',').Append(N(run.MinimumMaskMarginVolts)).Append(',')
                .Append(run.ObservedPeak.HasValue?F(run.ObservedPeak.Value.FrequencyHz):"undefined").Append(',')
                .Append(run.ObservedPeak.HasValue?F(run.ObservedPeak.Value.Magnitude):"undefined").AppendLine();
        }
        private static void CellsCsv(StringBuilder csv,AcBandRun run)
        {
            foreach(var cell in run.Cells)
            {
                csv.Append(run.Index).Append(',').Append(F(cell.FrequencyHz)).Append(',').Append(cell.Response.HasValue?"ok":"refused")
                    .Append(',').Append(Q(cell.Failure));
                if(cell.Response.HasValue)
                {
                    var p=cell.Response.Value;
                    csv.Append(',').Append(F(p.Real)).Append(',').Append(F(p.Imaginary)).Append(',').Append(F(p.Magnitude)).Append(',').Append(F(p.PhaseDegrees));
                }
                else
                    csv.Append(",,,,");
                csv.Append(',').Append(N(cell.SignedMaskMarginVolts)).AppendLine();
            }
        }
    }
}
