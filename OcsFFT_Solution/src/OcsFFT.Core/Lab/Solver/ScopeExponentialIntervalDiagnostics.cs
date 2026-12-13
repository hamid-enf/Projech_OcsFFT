using System;
using System.Collections.Generic;

namespace Enf.OcsFFT.Core.Lab.Solver
{
    public enum ScopeExponentialIntervalStatus
    {
        DecreasingSameSideError,
        IncreasingSameSideError,
        EqualSameSideError,
        TargetCrossingOrTouch,
        DeclaredFloorReached,
        UnrepresentableError,
        UnrepresentableLocalRate
    }

    public sealed class ScopeExponentialIntervalRow
    {
        public double StartSeconds { get; }
        public double EndSeconds { get; }
        public double DurationSeconds { get; }
        public double StartReceiverVolts { get; }
        public double EndReceiverVolts { get; }
        public ScopeExponentialIntervalStatus Status { get; }
        public double? LogErrorChange { get; }
        public double? LocalConditionalTimeConstantSeconds { get; }
        public double? RatioToPrimaryTimeConstant { get; }
        internal ScopeExponentialIntervalRow(ScopeExponentialSample before,ScopeExponentialSample after,ScopeExponentialFit fit)
        {
            StartSeconds=before.CapturedRelativeSeconds;
            EndSeconds=after.CapturedRelativeSeconds;
            DurationSeconds=EndSeconds-StartSeconds;
            StartReceiverVolts=before.ReceiverVolts;
            EndReceiverVolts=after.ReceiverVolts;
            double a=before.ErrorFromTargetVolts,b=after.ErrorFromTargetVolts;
            if(!double.IsFinite(a)||!double.IsFinite(b)) { Status=ScopeExponentialIntervalStatus.UnrepresentableError; return; }
            if(a==0||b==0||Math.Sign(a)!=Math.Sign(b)) { Status=ScopeExponentialIntervalStatus.TargetCrossingOrTouch; return; }
            if(Math.Abs(a)<=fit.Request.MinimumAbsoluteErrorVolts||Math.Abs(b)<=fit.Request.MinimumAbsoluteErrorVolts)
            { Status=ScopeExponentialIntervalStatus.DeclaredFloorReached; return; }
            double change=StableLogRatio(Math.Abs(a),Math.Abs(b));
            if(!double.IsFinite(change)) { Status=ScopeExponentialIntervalStatus.UnrepresentableLocalRate; return; }
            LogErrorChange=change;
            if(change==0) { Status=ScopeExponentialIntervalStatus.EqualSameSideError; return; }
            if(change>0) { Status=ScopeExponentialIntervalStatus.IncreasingSameSideError; return; }
            double tau=DurationSeconds/(-change);
            if(!double.IsFinite(tau)||tau<=0) { Status=ScopeExponentialIntervalStatus.UnrepresentableLocalRate; return; }
            Status=ScopeExponentialIntervalStatus.DecreasingSameSideError;
            LocalConditionalTimeConstantSeconds=tau;
            if(fit.Available)
            {
                double ratio=tau/fit.TimeConstantSeconds.Value;
                if(double.IsFinite(ratio)) RatioToPrimaryTimeConstant=ratio;
            }
        }

        private static double StableLogRatio(double before,double after)
        {
            // When adjacent errors are almost equal, subtracting their large
            // logs would erase a representable local change. The symmetric
            // atanh series avoids that cancellation without a time epsilon.
            double scale=Math.Max(before,after);
            double a=before/scale,b=after/scale;
            double z=(b-a)/(b+a);
            if(Math.Abs(z)>.125) return Math.Log(after)-Math.Log(before);
            double z2=z*z;
            double term=z,sum=z;
            for(int denominator=3;denominator<=31;denominator+=2)
            {
                term*=z2;
                double next=sum+term/denominator;
                if(next==sum) break;
                sum=next;
            }
            return 2*sum;
        }
    }

    /// <summary>Adjacent original-sample log ratios are separate observations,
    /// not automatically a better estimate than a full-window regression.</summary>
    public sealed class ScopeExponentialIntervalDiagnostics
    {
        public IReadOnlyList<ScopeExponentialIntervalRow> Rows { get; }
        public int DecreasingIntervalCount { get; }
        public int IncreasingIntervalCount { get; }
        public int EqualIntervalCount { get; }
        public int CrossingOrTouchIntervalCount { get; }
        public int FloorReachedIntervalCount { get; }
        public int UnrepresentableIntervalCount { get; }
        public double? MinimumAvailableLocalTimeConstantSeconds { get; }
        public double? MaximumAvailableLocalTimeConstantSeconds { get; }
        public double? LocalTimeConstantRangeRatio { get; }
        public string Interpretation { get; }="Local two-point decay constants use adjacent original receiver samples and the same explicit final target/floor. They are highly sensitive to numerical/noise/target errors and are not independent estimates, confidence limits or fitted component parameters. Increasing, equal, crossing, floor-limited and unrepresentable intervals remain visible. Their range is descriptive; no universal tolerance or model-validity decision is imposed. The stable close-ratio logarithm uses a convergent mathematical series, not a physical fitting coefficient.";

        public ScopeExponentialIntervalDiagnostics(ScopeExponentialFit fit)
        {
            if(fit==null) throw new ArgumentNullException(nameof(fit));
            var samples=fit.Samples();
            var rows=new List<ScopeExponentialIntervalRow>(Math.Max(0,samples.Count-1));
            for(int i=1;i<samples.Count;i++)
            {
                var row=new ScopeExponentialIntervalRow(samples[i-1],samples[i],fit);
                rows.Add(row);
                switch(row.Status)
                {
                    case ScopeExponentialIntervalStatus.DecreasingSameSideError: DecreasingIntervalCount++; break;
                    case ScopeExponentialIntervalStatus.IncreasingSameSideError: IncreasingIntervalCount++; break;
                    case ScopeExponentialIntervalStatus.EqualSameSideError: EqualIntervalCount++; break;
                    case ScopeExponentialIntervalStatus.TargetCrossingOrTouch: CrossingOrTouchIntervalCount++; break;
                    case ScopeExponentialIntervalStatus.DeclaredFloorReached: FloorReachedIntervalCount++; break;
                    default: UnrepresentableIntervalCount++; break;
                }
                if(row.LocalConditionalTimeConstantSeconds.HasValue)
                {
                    double tau=row.LocalConditionalTimeConstantSeconds.Value;
                    MinimumAvailableLocalTimeConstantSeconds=MinimumAvailableLocalTimeConstantSeconds.HasValue?Math.Min(MinimumAvailableLocalTimeConstantSeconds.Value,tau):tau;
                    MaximumAvailableLocalTimeConstantSeconds=MaximumAvailableLocalTimeConstantSeconds.HasValue?Math.Max(MaximumAvailableLocalTimeConstantSeconds.Value,tau):tau;
                }
            }
            if(MinimumAvailableLocalTimeConstantSeconds.HasValue)
            {
                double ratio=MaximumAvailableLocalTimeConstantSeconds.Value/MinimumAvailableLocalTimeConstantSeconds.Value;
                if(double.IsFinite(ratio)) LocalTimeConstantRangeRatio=ratio;
            }
            Rows=rows.AsReadOnly();
        }
    }
}
