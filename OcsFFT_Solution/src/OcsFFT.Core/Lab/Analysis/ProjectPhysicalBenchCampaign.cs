using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using Enf.OcsFFT.Core.Lab.Domain;

namespace Enf.OcsFFT.Core.Lab.Analysis
{
    public sealed class PhysicalBenchSamplingConstraint
    {
        public string Owner { get; }
        public string Reason { get; }
        public double MaximumStep { get; }
        internal PhysicalBenchSamplingConstraint(string owner,string reason,double maximumStep)
        {
            if(string.IsNullOrWhiteSpace(owner)||string.IsNullOrWhiteSpace(reason)||!double.IsFinite(maximumStep)||maximumStep<=0)
                throw new ArgumentException("Attributed finite positive bench sampling constraint required.");
            Owner=owner;
            Reason=reason;
            MaximumStep=maximumStep;
        }
    }
    public sealed class ProjectPhysicalBenchCampaign
    {
        public IReadOnlyList<PhysicalBenchSamplingConstraint> Constraints { get; }
        public double RequestedStep { get; }
        public double EffectiveStep { get; }
        public double Duration { get; }
        public double MinimumUniformIntervals { get; }
        public bool FitsIntervalBudget => MinimumUniformIntervals<=32000;
        private ProjectPhysicalBenchCampaign(LabProject project)
        {
            if(project==null) throw new ArgumentNullException(nameof(project));
            RequestedStep=project.PhysicalSettings.Step;
            Duration=project.PhysicalSettings.Duration;
            var constraints=new List<PhysicalBenchSamplingConstraint>();
            foreach(var channel in project.Generator.Channels.Where(c=>c.Connected&&c.Settings.Enabled))
                constraints.Add(new PhysicalBenchSamplingConstraint("generator."+channel.Number,"Retained finite-bandwidth waveform and seeded-noise sampling requirement",channel.Settings.MaximumStepSeconds()));
            foreach(var channel in project.DcSupply.Channels.Where(c=>c.Connected&&c.Settings.Enabled&&c.Settings.NoiseRmsVolts>0))
                constraints.Add(new PhysicalBenchSamplingConstraint("supply."+channel.Number,"Twenty intervals per declared supply noise knot period",1/(20*channel.Settings.NoiseKnotRateHz)));
            foreach(var channel in project.Scope.Channels.Where(c=>c.Tip.HasValue&&c.Settings.Enabled))
            {
                var settings=channel.Settings;
                if(settings.ReceiverBandwidthHz>0)
                    constraints.Add(new PhysicalBenchSamplingConstraint("scope."+channel.Number,"Existing first-order retained receiver requires twenty intervals per bandwidth period",1/(20*settings.ReceiverBandwidthHz)));
                if(settings.ReceiverNoiseRmsVolts>0)
                    constraints.Add(new PhysicalBenchSamplingConstraint("scope."+channel.Number,"Captured receiver noise must retain its declared knot sequence sampling",1/(20*settings.NoiseKnotRateHz)));
            }
            Constraints=constraints.AsReadOnly();
            EffectiveStep=constraints.Aggregate(RequestedStep,(step,c)=>Math.Min(step,c.MaximumStep));
            MinimumUniformIntervals=Math.Ceiling(Duration/EffectiveStep);
            if(!double.IsFinite(MinimumUniformIntervals)) throw new ArgumentException("Requested bench campaign exceeds finite sample-budget arithmetic.");
        }
        public static ProjectPhysicalBenchCampaign Review(LabProject project)
        {
            return new ProjectPhysicalBenchCampaign(project);
        }
        public double RequireStep()
        {
            if(!FitsIntervalBudget)
                throw new ArgumentException("Actual retained bench settings need at least "+N(MinimumUniformIntervals)+" intervals, exceeding the 32000 accepted-interval budget before hybrid/recovery subdivisions. Reduce the explicit duration/bandwidth/noise rate; no source, scope loading or receiver law was silently disabled.");
            return EffectiveStep;
        }
        public string Describe()
        {
            var text=new StringBuilder("Actual retained bench sampling campaign\n");
            text.Append("Requested maximum interval: ").Append(N(RequestedStep)).AppendLine(" s");
            text.Append("Derived bench maximum interval: ").Append(N(EffectiveStep)).AppendLine(" s");
            text.Append("Duration: ").Append(N(Duration)).Append(" s; minimum uniform intervals: ").AppendLine(N(MinimumUniformIntervals));
            text.AppendLine(FitsIntervalBudget?"Fits nominal interval-count budget before hybrid/recovery subdivisions":"REFUSED: exceeds retained accepted-interval budget");
            foreach(var constraint in Constraints)
                text.Append(constraint.Owner).Append(" | <= ").Append(N(constraint.MaximumStep)).Append(" s | ").AppendLine(constraint.Reason);
            text.AppendLine("This ceiling resolves declared mathematical waveform/receiver sampling requirements only. It is not local truncation error control, analog bandwidth qualification, convergence certification, asynchronous event localization or manufacturer calibration. Internal RLC time constants and nonlinear states still require same-document refinement review.");
            return text.ToString();
        }
        public string Csv()
        {
            var text=new StringBuilder("owner,maximum_interval_s,reason\n");
            text.Append("main-request,").Append(N(RequestedStep)).AppendLine(",explicit retained physical timing");
            foreach(var constraint in Constraints)
                text.Append(Q(constraint.Owner)).Append(',').Append(N(constraint.MaximumStep)).Append(',').Append(Q(constraint.Reason)).AppendLine();
            text.Append("effective-bench-ceiling,").Append(N(EffectiveStep)).AppendLine(",minimum of actual retained constraints; no LTE claim");
            return text.ToString();
        }
        private static string N(double value) => value.ToString("G17",CultureInfo.InvariantCulture);
        private static string Q(string value) => "\""+value.Replace("\"","\"\"")+"\"";
    }
}
