using System;
using System.Collections.Generic;

namespace Enf.OcsFFT.Core.Lab.Solver
{
    public sealed class ScopeExponentialSensitivityRow
    {
        public string Name { get; }
        public string Meaning { get; }
        public ScopeExponentialFitStatus Status { get; }
        public int SampleCount { get; }
        public double? ActualStartSeconds { get; }
        public double? ActualEndSeconds { get; }
        public double TargetVolts { get; }
        public double? ConditionalTimeConstantSeconds { get; }
        public double? TimeConstantRatioToPrimary { get; }
        public double? LogResidualRms { get; }
        public string Reason { get; }
        internal ScopeExponentialSensitivityRow(string name,string meaning,ScopeExponentialFit fit,ScopeExponentialFit primary)
        {
            Name=name;
            Meaning=meaning;
            Status=fit.Status;
            SampleCount=fit.SampleCount;
            ActualStartSeconds=fit.ActualStartSeconds;
            ActualEndSeconds=fit.ActualEndSeconds;
            TargetVolts=fit.Request.TargetVolts;
            ConditionalTimeConstantSeconds=fit.TimeConstantSeconds;
            LogResidualRms=fit.WeightedLogResidualRms;
            Reason=fit.Reason;
            if(fit.Available&&primary.Available)
            {
                double ratio=fit.TimeConstantSeconds.Value/primary.TimeConstantSeconds.Value;
                if(double.IsFinite(ratio)) TimeConstantRatioToPrimary=ratio;
            }
        }
    }

    /// <summary>Explicit sensitivity probes, not uncertainty propagation or a
    /// confidence interval. Primary data and target remain unchanged. Failed
    /// probes are retained, never removed from a favorable summary.</summary>
    public sealed class ScopeExponentialSensitivity
    {
        public double ExplicitTargetPerturbationVolts { get; }
        public bool TargetPerturbationRequested { get { return ExplicitTargetPerturbationVolts>0; } }
        public bool LowerPerturbedTargetRepresentable { get; }
        public bool UpperPerturbedTargetRepresentable { get; }
        public double? SplitRelativeSeconds { get; }
        public IReadOnlyList<ScopeExponentialSensitivityRow> Rows { get; }
        public int AvailableProbeCount { get; }
        public int UnavailableProbeCount { get; }
        public double? MinimumAvailableTimeConstantSeconds { get; }
        public double? MaximumAvailableTimeConstantSeconds { get; }
        public string Interpretation { get; }="Diagnostic re-fits only: early and late halves use the actual selected time midpoint, not equal sample counts; the midpoint sample may belong to both halves. Drop-first and drop-last probes remove exactly one original sample and explicitly change the fitted span. Optional target probes use the user's declared symmetric target perturbation without estimating it from the record. The reported probe range is not a confidence interval, error bar, calibration tolerance or model selection verdict. Probe failures are part of the evidence; the primary window/target are not automatically revised.";

        internal ScopeExponentialSensitivity(ReadOnlySpan<double> time,ReadOnlySpan<double> voltage,ScopeExponentialFit primary,double targetPerturbation)
        {
            if(!double.IsFinite(targetPerturbation)||targetPerturbation<0)
                throw new ArgumentException("Target sensitivity perturbation must be explicit finite nonnegative volts; zero disables target probes.");
            ExplicitTargetPerturbationVolts=targetPerturbation;
            var rows=new List<ScopeExponentialSensitivityRow>();
            if(primary.SampleCount>=3)
            {
                double first=primary.ActualStartSeconds.Value,last=primary.ActualEndSeconds.Value;
                double middle=first+(last-first)*.5;
                if(double.IsFinite(middle)&&middle>first&&middle<last)
                {
                    SplitRelativeSeconds=middle;
                    Add(rows,"early_time_half","Original samples in the first physical-time half of the actual selected span.",time,voltage,primary,first,middle,primary.Request.TargetVolts);
                    Add(rows,"late_time_half","Original samples in the second physical-time half of the actual selected span.",time,voltage,primary,middle,last,primary.Request.TargetVolts);
                }
                int begin=ScopeSampleKernels.LowerBound(time,first);
                int end=ScopeSampleKernels.UpperBound(time,last);
                if(end-begin>=3)
                {
                    Add(rows,"drop_first_sample","Exclude exactly the first selected original sample; no interpolation or automatic outlier rule.",time,voltage,primary,time[begin+1],last,primary.Request.TargetVolts);
                    Add(rows,"drop_last_sample","Exclude exactly the last selected original sample; no interpolation or automatic outlier rule.",time,voltage,primary,first,time[end-2],primary.Request.TargetVolts);
                }
            }
            if(targetPerturbation>0)
            {
                double lower=primary.Request.TargetVolts-targetPerturbation;
                double upper=primary.Request.TargetVolts+targetPerturbation;
                LowerPerturbedTargetRepresentable=double.IsFinite(lower)&&lower<primary.Request.TargetVolts;
                UpperPerturbedTargetRepresentable=double.IsFinite(upper)&&upper>primary.Request.TargetVolts;
                if(LowerPerturbedTargetRepresentable)
                    Add(rows,"lower_explicit_target","Original primary time window; explicit final receiver target minus declared perturbation.",time,voltage,primary,
                        primary.Request.StartSeconds,primary.Request.EndSeconds,lower);
                if(UpperPerturbedTargetRepresentable)
                    Add(rows,"upper_explicit_target","Original primary time window; explicit final receiver target plus declared perturbation.",time,voltage,primary,
                        primary.Request.StartSeconds,primary.Request.EndSeconds,upper);
            }
            foreach(var row in rows)
            {
                if(row.ConditionalTimeConstantSeconds.HasValue)
                {
                    AvailableProbeCount++;
                    double tau=row.ConditionalTimeConstantSeconds.Value;
                    MinimumAvailableTimeConstantSeconds=MinimumAvailableTimeConstantSeconds.HasValue?Math.Min(MinimumAvailableTimeConstantSeconds.Value,tau):tau;
                    MaximumAvailableTimeConstantSeconds=MaximumAvailableTimeConstantSeconds.HasValue?Math.Max(MaximumAvailableTimeConstantSeconds.Value,tau):tau;
                }
                else UnavailableProbeCount++;
            }
            Rows=rows.AsReadOnly();
        }

        private static void Add(List<ScopeExponentialSensitivityRow> rows,string name,string meaning,ReadOnlySpan<double> time,
            ReadOnlySpan<double> voltage,ScopeExponentialFit primary,double left,double right,double target)
        {
            var request=new ScopeExponentialRequest(primary.Request.Channel,left,right,target,primary.Request.MinimumAbsoluteErrorVolts);
            var fit=new ScopeExponentialFit(time,voltage,request);
            rows.Add(new ScopeExponentialSensitivityRow(name,meaning,fit,primary));
        }
    }
}
