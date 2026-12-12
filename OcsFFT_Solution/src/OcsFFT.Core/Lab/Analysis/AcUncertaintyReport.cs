using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using Enf.OcsFFT.Core.Lab.Domain;
namespace Enf.OcsFFT.Core.Lab.Solver
{
    public sealed class AcUncertaintyReport
    {
        public AcPoint Baseline { get; internal set; }
        public NetId Measured { get; internal set; }
        public NetId Reference { get; internal set; }
        public double AmbientCelsius { get; internal set; }
        public AcUncertaintyDesign Design { get; internal set; }
        public IReadOnlyList<AcUncertaintyParameter> Parameters { get; internal set; }
        public IReadOnlyList<string> HeldFixed { get; internal set; }
        public IReadOnlyList<AcUncertaintyRun> Runs { get; internal set; }
        public AcUncertaintyStatistics Statistics { get; internal set; }
        public string ExcitationDescription { get; internal set; }
        private static string F(double value)
        {
            return value.ToString("G17",CultureInfo.InvariantCulture);
        }
        private static string Optional(double? value)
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
        public string ToText()
        {
            var text=new StringBuilder("JOINT AC UNCERTAINTY CAMPAIGN · ASSUMPTION-DEPENDENT SAMPLES, NOT CALIBRATION\n");
            text.Append("Mode ").Append(Design.Mode).Append(" · seed ").Append(Design.Seed.ToString(CultureInfo.InvariantCulture)).Append(" · groups ").Append(Design.GroupCount).AppendLine();
            text.Append("Frequency ").Append(F(Baseline.FrequencyHz)).Append(" Hz · ambient ").Append(F(AmbientCelsius)).Append(" C · v(").Append(Measured).Append(")-v(").Append(Reference).AppendLine(")");
            text.Append("Typical baseline ").Append(F(Baseline.Magnitude)).Append(" V · ").Append(F(Baseline.PhaseDegrees)).AppendLine(" deg");
            text.Append("Successful ").Append(Statistics.Successful).Append(" · refused ").Append(Statistics.Refused).Append(" · requested ").Append(Runs.Count).AppendLine();
            text.Append("Mean complex output ").Append(Optional(Statistics.MeanReal)).Append(" + j ").Append(Optional(Statistics.MeanImaginary)).AppendLine(" V");
            text.Append("Magnitude mean ").Append(Optional(Statistics.MeanMagnitude)).Append(" V · sample standard deviation ").Append(Optional(Statistics.SampleStandardDeviationMagnitude)).AppendLine(" V");
            text.Append("Observed magnitude min/max ").Append(Optional(Statistics.MinimumMagnitude)).Append(" / ").Append(Optional(Statistics.MaximumMagnitude)).AppendLine(" V");
            text.Append("Empirical magnitude P05/median/P95 ").Append(Optional(Statistics.MagnitudeP05)).Append(" / ").Append(Optional(Statistics.MagnitudeMedian)).Append(" / ").Append(Optional(Statistics.MagnitudeP95)).AppendLine(" V");
            if(Statistics.Refused>0)
                text.AppendLine("WARNING: statistics are conditional on successful samples. Refused draws were NOT resampled or discarded from the log; selection bias may invalidate distributional interpretation.");
            if(Parameters.Count==0)
                text.AppendLine("No varying supported intervals declared: one typical sample only. This does NOT mean the physical circuit has no uncertainty.");
            text.AppendLine("\nVARYING PARAMETERS: exact declared intervals, no uncertainty inferred from provenance percentages");
            foreach(var p in Parameters)
            {
                var s=p.Specification;
                text.Append(p.Key).Append(" / ").Append(p.Owner).Append(" / ").Append(p.Path).Append(" : ")
                    .Append(F(s.Min)).Append(" / ").Append(F(s.Typ)).Append(" / ").Append(F(s.Max)).Append(' ').Append(s.Unit)
                    .Append(" · ").Append(Design.ParameterGroups[p.Key]).Append(" · ").Append(s.Provenance).AppendLine();
            }
            text.AppendLine("\nREFUSED SAMPLES");
            foreach(var run in Runs)
            {
                if(run.Failure!=null)
                    text.Append(run.Index).Append(": ").AppendLine(run.Failure);
            }
            text.AppendLine("\nHELD FIXED / LIMITATIONS");
            foreach(string line in HeldFixed)
                text.Append("- ").AppendLine(line);
            text.AppendLine("- Uniform mode is an explicit assumed uniform law over each declared interval, NOT a distribution supplied by a manufacturer. Typical need not equal uniform mean.");
            text.AppendLine("- Shared groups use identical normalized quantiles (perfect rank linkage), not an arbitrary covariance matrix or validated correlation model. UI currently uses independent groups.");
            text.AppendLine("- Endpoint mode enumerates group endpoints, not guaranteed interior extrema; its empirical quantiles are a summary of deterministic corners, not probability confidence intervals.");
            text.AppendLine("- Magnitude statistics do not average wrapped phase. Per-run real/imaginary/phase are retained. Baseline is solved separately at typical values.");
            text.AppendLine("- Each sample recompiles parasitics and re-solves diode/material DC bias before local AC. Source interval sampling changes configured DC bias, not the independent AC excitation map.");
            text.AppendLine("- Ambient, scope/generator settings, topology, material validity limits, model temperature window, thermal coefficients and unsupplied intervals are held fixed. Explicit supplied physical R/C/L primitive intervals may vary.");
            text.AppendLine("- No electrothermal equilibrium, hysteresis, semiconductor charge dynamics, full correlated uncertainty, noise propagation, distributed EM or manufacturer calibration. No global accuracy/yield/99.99% assertion.");
            if(!string.IsNullOrEmpty(ExcitationDescription))
                text.Append("Excitation: ").AppendLine(ExcitationDescription);
            return text.ToString();
        }
        public string ToCsv()
        {
            var csv=new StringBuilder("# Joint AC uncertainty; assumed sampling law, not guaranteed bounds or manufacturer statistics\n");
            csv.Append("# mode=").Append(Design.Mode).Append(",seed=").Append(Design.Seed.ToString(CultureInfo.InvariantCulture))
                .Append(",frequency_Hz=").Append(F(Baseline.FrequencyHz)).Append(",ambient_C=").Append(F(AmbientCelsius)).AppendLine();
            csv.Append("# measured=").Append(Q(Measured.Value)).Append(",reference=").Append(Q(Reference.Value)).AppendLine();
            csv.Append("# successful=").Append(Statistics.Successful).Append(",refused=").Append(Statistics.Refused).AppendLine();
            csv.Append("# excitation=").Append(Q(ExcitationDescription??"See source/excitation snapshot supplied by caller.")).AppendLine();
            csv.AppendLine("parameter_key,owner,path,unit,min,typ,max,group,provenance");
            foreach(var p in Parameters)
            {
                var s=p.Specification;
                csv.Append(Q(p.Key)).Append(',').Append(Q(p.Owner.Value)).Append(',').Append(Q(p.Path)).Append(',').Append(Q(s.Unit)).Append(',')
                    .Append(F(s.Min)).Append(',').Append(F(s.Typ)).Append(',').Append(F(s.Max)).Append(',').Append(Q(Design.ParameterGroups[p.Key])).Append(',').Append(Q(s.Provenance.ToString())).AppendLine();
            }
            csv.AppendLine("# responses and ALL sampled parameter assignments (including refused rows)");
            csv.Append("sample,status,failure,real_V,imaginary_V,magnitude_V,phase_deg");
            foreach(var p in Parameters)
                csv.Append(',').Append(Q(p.Key));
            csv.AppendLine();
            foreach(var run in Runs)
            {
                csv.Append(run.Index).Append(',').Append(run.Response.HasValue?"ok":"refused").Append(',').Append(Q(run.Failure));
                if(run.Response.HasValue)
                {
                    var value=run.Response.Value;
                    csv.Append(',').Append(F(value.Real)).Append(',').Append(F(value.Imaginary)).Append(',').Append(F(value.Magnitude)).Append(',').Append(F(value.PhaseDegrees));
                }
                else
                    csv.Append(",,,,");
                foreach(var p in Parameters)
                    csv.Append(',').Append(F(run.Assignments[p.Key]));
                csv.AppendLine();
            }
            csv.AppendLine("# Failed samples are not retried. Statistics on successes may be biased. Endpoint samples do not bound nonlinear interior extrema.");
            return csv.ToString();
        }
    }
}
