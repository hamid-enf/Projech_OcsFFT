using System;

namespace Enf.OcsFFT.Core.Lab.Solver
{
    /// <summary>Explicit conditional receiver model, never a source-target
    /// inference. Times use the captured relative axis. No samples are silently
    /// removed to improve a fit; the floor is a user-declared rejection guard.</summary>
    public sealed class ScopeExponentialRequest
    {
        public int Channel { get; }
        public double StartSeconds { get; }
        public double EndSeconds { get; }
        public double TargetVolts { get; }
        public double MinimumAbsoluteErrorVolts { get; }
        public double DurationSeconds { get { return EndSeconds-StartSeconds; } }
        public ScopeExponentialRequest(int channel,double startSeconds,double endSeconds,double targetVolts,double minimumAbsoluteErrorVolts)
        {
            if(channel<1||channel>4) throw new ArgumentException("Select receiver channel 1 through 4.");
            if(!double.IsFinite(startSeconds)||!double.IsFinite(endSeconds)||endSeconds<=startSeconds
                ||!double.IsFinite(endSeconds-startSeconds))
                throw new ArgumentException("Conditional decay fit requires a finite increasing captured-relative time window.");
            if(!double.IsFinite(targetVolts)||!double.IsFinite(minimumAbsoluteErrorVolts)||minimumAbsoluteErrorVolts<=0)
                throw new ArgumentException("Enter an explicit finite final receiver voltage and a positive finite absolute error floor.");
            Channel=channel;
            StartSeconds=startSeconds;
            EndSeconds=endSeconds;
            TargetVolts=targetVolts;
            MinimumAbsoluteErrorVolts=minimumAbsoluteErrorVolts;
        }
    }

    public enum ScopeExponentialFitStatus
    {
        AvailableConditionalDecay,
        TooFewOriginalSamples,
        ErrorAtOrBelowDeclaredFloor,
        TargetCrossed,
        UnrepresentableError,
        DegenerateTimeGeometry,
        NonDecayingLogSlope,
        UnrepresentableModel
    }

    public sealed class ScopeExponentialSample
    {
        public double CapturedRelativeSeconds { get; }
        public double ReceiverVolts { get; }
        public double ErrorFromTargetVolts { get; }
        public double? LogAbsoluteError { get; }
        public double? FittedLogAbsoluteError { get; }
        public double? FittedReceiverVolts { get; }
        public double? LogResidual { get; }
        public double? LogErrorRelativeToFirstSelectedSample { get; }
        public double? FittedLogErrorRelativeToFirstSelectedSample { get; }
        public double? ReceiverResidualVolts { get; }
        public double NormalizedTimeSupportWeight { get; }
        internal ScopeExponentialSample(double time,double voltage,double error,double? logError,double? fittedLog,double? fittedVoltage,double weight,double? relativeLogError,double? fittedRelativeLogError)
        {
            CapturedRelativeSeconds=time;
            ReceiverVolts=voltage;
            ErrorFromTargetVolts=error;
            LogAbsoluteError=logError;
            FittedLogAbsoluteError=fittedLog;
            FittedReceiverVolts=fittedVoltage;
            NormalizedTimeSupportWeight=weight;
            LogErrorRelativeToFirstSelectedSample=relativeLogError;
            FittedLogErrorRelativeToFirstSelectedSample=fittedRelativeLogError;
            if(relativeLogError.HasValue&&fittedRelativeLogError.HasValue)
                LogResidual=Finite(relativeLogError.Value-fittedRelativeLogError.Value);
            if(fittedVoltage.HasValue) ReceiverResidualVolts=Finite(voltage-fittedVoltage.Value);
        }
        private static double? Finite(double value) { return double.IsFinite(value)?value:(double?)null; }
    }
}
