using System;
using System.Globalization;
using System.Text;
namespace Enf.OcsFFT.Core.Lab.Solver
{
    public static class AcSensitivityReport
    {
        private static string F(double value)
        {
            return value.ToString("G17",CultureInfo.InvariantCulture);
        }
        private static string N(double? value)
        {
            return value.HasValue?F(value.Value):"undefined";
        }
        private static string Q(string value)
        {
            value=value??"";
            string trimmed=value.TrimStart();
            if(trimmed.Length>0&&"=+-@".IndexOf(trimmed[0])>=0)
                value="'"+value;
            return "\""+value.Replace("\"","\"\"")+"\"";
        }
        public static string RankText(AcUncertaintyReport campaign,AcRankDiagnostics diagnostics)
        {
            if(campaign==null||diagnostics==null)
                throw new ArgumentNullException();
            var text=new StringBuilder("\nDESCRIPTIVE RANK ASSOCIATIONS — NOT CAUSAL ATTRIBUTION\n");
            text.AppendLine(diagnostics.SamplingQualification);
            text.Append("Successful/refused: ").Append(diagnostics.Successful).Append('/').Append(diagnostics.Refused).AppendLine();
            text.Append("Distinct observed magnitudes: ").Append(diagnostics.DistinctMagnitudes).AppendLine();
            text.Append("Magnitude MAD (unscaled): ").Append(N(diagnostics.MagnitudeMedianAbsoluteDeviation))
                .Append(" V; interquartile range: ").Append(N(diagnostics.MagnitudeInterquartileRange)).AppendLine(" V");
            text.AppendLine("Sorted by absolute magnitude Spearman rho. Exact ties use average ranks. Undefined is NOT zero influence.");
            foreach(var row in diagnostics.Associations)
            {
                text.Append(row.ParameterKey).Append(" [").Append(row.Group).Append("] : magnitude rho=").Append(N(row.MagnitudeSpearman))
                    .Append("; real rho=").Append(N(row.RealSpearman)).Append("; imaginary rho=").Append(N(row.ImaginarySpearman))
                    .Append("; refusal rho=").Append(N(row.FailureSpearman)).AppendLine();
                text.Append("  ").AppendLine(row.Qualification);
            }
            text.AppendLine("A near-zero rank association can hide symmetric/nonmonotone dependence, interactions or insufficient input spread. Constant output has undefined rho, not proven independence.");
            text.AppendLine("Refusal rho ranks input against a 0/1 failed-solve indicator across all draws; it diagnoses possible selection bias, not a physical failure probability or safety assessment.");
            text.AppendLine("No percentage contributions are computed: squared marginal correlations do not partition joint variance, especially with linked inputs or nonlinear interactions.");
            return text.ToString();
        }
        public static string RankCsv(AcRankDiagnostics diagnostics)
        {
            if(diagnostics==null)
                throw new ArgumentNullException(nameof(diagnostics));
            var csv=new StringBuilder("\n# Descriptive rank associations; not causal or variance attribution\n");
            csv.Append("# qualification=").Append(Q(diagnostics.SamplingQualification)).AppendLine();
            csv.AppendLine("parameter_key,group,successful,refused,rho_magnitude,rho_real,rho_imaginary,rho_refusal,qualification");
            foreach(var row in diagnostics.Associations)
            {
                csv.Append(Q(row.ParameterKey)).Append(',').Append(Q(row.Group)).Append(',').Append(row.Used).Append(',').Append(row.Refused)
                    .Append(',').Append(N(row.MagnitudeSpearman)).Append(',').Append(N(row.RealSpearman)).Append(',').Append(N(row.ImaginarySpearman))
                    .Append(',').Append(N(row.FailureSpearman)).Append(',').Append(Q(row.Qualification)).AppendLine();
            }
            return csv.ToString();
        }
        public static string ToText(AcLocalSensitivityResult report)
        {
            if(report==null)
                throw new ArgumentNullException(nameof(report));
            var text=new StringBuilder("LOCAL AC SENSITIVITY — REBIASED SECANTS AT TYPICAL VALUES\n");
            text.Append("Frequency ").Append(F(report.Baseline.FrequencyHz)).Append(" Hz; ambient ").Append(F(report.AmbientCelsius))
                .Append(" C; v(").Append(report.Measured).Append(")-v(").Append(report.Reference).AppendLine(")");
            text.Append("Baseline magnitude ").Append(F(report.Baseline.Magnitude)).Append(" V; phase ").Append(F(report.Baseline.PhaseDegrees)).AppendLine(" deg");
            text.Append("Step fraction ").Append(F(report.StepFraction)).Append(" of declared interval width; solve attempts including baseline: ").Append(report.SolveAttempts).AppendLine();
            text.Append("Excitation: ").AppendLine(report.ExcitationDescription);
            text.AppendLine("Rows sorted by |fine-step magnitude slope * declared interval width|. This signed linear extrapolation score is NOT a full-interval output change, uncertainty variance share or guaranteed bound.");
            foreach(var row in report.Rows)
            {
                var p=row.Parameter;
                var spec=p.Specification;
                text.Append('\n').Append(p.Key).Append(" / ").Append(p.Owner).Append(" / ").Append(p.Path).AppendLine();
                text.Append("  interval ").Append(F(spec.Min)).Append(" / ").Append(F(spec.Typ)).Append(" / ").Append(F(spec.Max)).Append(' ').Append(spec.Unit)
                    .Append("; ").Append(spec.Provenance).AppendLine();
                text.Append("  ").Append(row.Stencil).Append("; magnitude slope ").Append(N(row.MagnitudeSlope)).Append(" V/(").Append(spec.Unit)
                    .Append("); real/imag slope ").Append(N(row.RealSlope)).Append(" / ").Append(N(row.ImaginarySlope)).AppendLine();
                text.Append("  signed interval-scaled slope ").Append(N(row.IntervalScaledMagnitudeSlope)).Append(" V; relative elasticity ")
                    .Append(N(row.RelativeMagnitudeElasticity)).AppendLine();
                text.Append("  coarse/fine relative slope disagreement ").Append(N(row.StepDisagreement)).Append("; normalized center/chord deviation ")
                    .Append(N(row.NormalizedCurvature)).AppendLine();
                AppendPoint(text,"coarse lower",row.Lower);
                AppendPoint(text,"fine lower",row.HalfLower);
                AppendPoint(text,"fine upper",row.HalfUpper);
                AppendPoint(text,"coarse upper",row.Upper);
                text.Append("  ").AppendLine(row.Qualification);
            }
            if(report.Rows.Count==0)
                text.AppendLine("No supported varying intervals declared: no sensitivity rows; this is NOT proof of zero physical uncertainty.");
            text.AppendLine("\nHELD FIXED");
            foreach(string line in report.HeldFixed)
                text.Append("- ").AppendLine(line);
            text.AppendLine("- All other parameters at typical. No group coupling is applied to this one-at-a-time local diagnostic, even if a separate campaign used linked groups.");
            text.AppendLine("- Every perturbation recompiles parasitics and re-solves supported diode/material DC bias. DC source perturbations leave the captured independent AC drive map unchanged.");
            text.AppendLine("- Fine/coarse differences are numerical diagnostics, not rigorous truncation/roundoff error estimates. Near a magnitude null, |V| can be nondifferentiable; complex slopes are also supplied.");
            text.AppendLine("- Normalized chord deviation is only defined for two-sided accepted stencils. One-sided/boundary and clipped secants may have first-order error.");
            text.AppendLine("- A zero local slope does not exclude higher-order or joint effects. No global extrema, calibration, causal attribution or physical accuracy certificate.");
            return text.ToString();
        }
        private static void AppendPoint(StringBuilder text,string label,AcSensitivityPoint point)
        {
            text.Append("    ").Append(label).Append(" x=").Append(F(point.ParameterValue)).Append(": ");
            if(point.Response.HasValue)
                text.Append(F(point.Response.Value.Real)).Append(" + j(").Append(F(point.Response.Value.Imaginary)).Append(") V; magnitude ")
                    .Append(F(point.Response.Value.Magnitude)).AppendLine(" V");
            else
                text.Append("REFUSED: ").AppendLine(point.Failure);
        }
        public static string ToCsv(AcLocalSensitivityResult report)
        {
            if(report==null)
                throw new ArgumentNullException(nameof(report));
            var csv=new StringBuilder("# Local AC sensitivity; not variance attribution, global bounds or calibration\n");
            csv.Append("# frequency_Hz=").Append(F(report.Baseline.FrequencyHz)).Append(",ambient_C=").Append(F(report.AmbientCelsius))
                .Append(",step_fraction=").Append(F(report.StepFraction)).Append(",solve_attempts=").Append(report.SolveAttempts).AppendLine();
            csv.Append("# measured=").Append(Q(report.Measured.Value)).Append(",reference=").Append(Q(report.Reference.Value)).AppendLine();
            csv.Append("# baseline_real_V=").Append(F(report.Baseline.Real)).Append(",baseline_imaginary_V=").Append(F(report.Baseline.Imaginary)).AppendLine();
            csv.Append("# excitation=").Append(Q(report.ExcitationDescription)).AppendLine();
            foreach(string held in report.HeldFixed)
                csv.Append("# held_fixed=").Append(Q(held)).AppendLine();
            csv.AppendLine("parameter_key,owner,path,unit,min,typ,max,stencil,slope_magnitude,slope_real,slope_imaginary,interval_scaled_slope_V,relative_elasticity,step_disagreement,normalized_chord_deviation,provenance,qualification");
            foreach(var row in report.Rows)
            {
                var p=row.Parameter;
                var s=p.Specification;
                csv.Append(Q(p.Key)).Append(',').Append(Q(p.Owner.Value)).Append(',').Append(Q(p.Path)).Append(',').Append(Q(s.Unit))
                    .Append(',').Append(F(s.Min)).Append(',').Append(F(s.Typ)).Append(',').Append(F(s.Max)).Append(',').Append(Q(row.Stencil))
                    .Append(',').Append(N(row.MagnitudeSlope)).Append(',').Append(N(row.RealSlope)).Append(',').Append(N(row.ImaginarySlope))
                    .Append(',').Append(N(row.IntervalScaledMagnitudeSlope)).Append(',').Append(N(row.RelativeMagnitudeElasticity))
                    .Append(',').Append(N(row.StepDisagreement)).Append(',').Append(N(row.NormalizedCurvature)).Append(',').Append(Q(s.Provenance.ToString()))
                    .Append(',').Append(Q(row.Qualification)).AppendLine();
            }
            csv.AppendLine("# Exact attempted perturbations; refused rows retained; baseline reused when a side equals typical");
            csv.AppendLine("parameter_key,point,parameter_value,status,failure,real_V,imaginary_V,magnitude_V");
            foreach(var row in report.Rows)
            {
                PointCsv(csv,row.Parameter.Key,"coarse_lower",row.Lower);
                PointCsv(csv,row.Parameter.Key,"fine_lower",row.HalfLower);
                PointCsv(csv,row.Parameter.Key,"fine_upper",row.HalfUpper);
                PointCsv(csv,row.Parameter.Key,"coarse_upper",row.Upper);
            }
            return csv.ToString();
        }
        private static void PointCsv(StringBuilder csv,string key,string label,AcSensitivityPoint point)
        {
            csv.Append(Q(key)).Append(',').Append(label).Append(',').Append(F(point.ParameterValue)).Append(',')
                .Append(point.Response.HasValue?"ok":"refused").Append(',').Append(Q(point.Failure));
            if(point.Response.HasValue)
            {
                var p=point.Response.Value;
                csv.Append(',').Append(F(p.Real)).Append(',').Append(F(p.Imaginary)).Append(',').Append(F(p.Magnitude));
            }
            else
                csv.Append(",,,");
            csv.AppendLine();
        }
    }
}
