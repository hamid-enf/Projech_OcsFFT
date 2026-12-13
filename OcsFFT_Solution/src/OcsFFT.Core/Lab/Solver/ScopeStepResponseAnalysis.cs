using System;

namespace Enf.OcsFFT.Core.Lab.Solver
{
    public enum ScopeStepResponseStatus
    {
        ObservedInBandTail,
        TargetNotReachedAtRecordEnd,
        ObservedTailTooShort,
        InitialReferenceMismatch
    }

    /// <summary>Explicit-reference step observations of a raw linear record.
    /// This is not a component identification or a proof of future settling.</summary>
    public sealed class ScopeStepResponseAnalysis
    {
        public ScopeStepResponseRequest Request { get; }
        public ScopeStepResponseStatus Status { get; }
        public double RecordEndSeconds { get; }
        public double VoltageAtReference { get; }
        public double FinalObservedVolts { get; }
        public double? FirstTenPercentSeconds { get; }
        public double? FirstNinetyPercentSeconds { get; }
        public double? TenToNinetySeconds { get; }
        public double? FirstSixtyThreePercentSeconds { get; }
        public double? SixtyThreePercentDelaySeconds { get; }
        public double? LastBandEntrySeconds { get; }
        public double? ObservedSettlingDelaySeconds { get; }
        public double ObservedInBandTailSeconds { get; }
        public double MaximumVoltageAfterReference { get; }
        public double MinimumVoltageAfterReference { get; }
        public double PeakSeconds { get; }
        public double? OvershootFraction { get; }
        public double MaximumAcceptedStepSeconds { get; }
        public bool RiseTimeIsResolved { get; }
        public string Limitation { get; }="Linear raw receiver interpolation only. The 63.2% delay is not automatically an RC/RL time constant. An in-band tail ends at this record boundary and does not establish future settling. User references must match the receiver coupling and physical source event.";

        public ScopeStepResponseAnalysis(ReadOnlySpan<double> time,ReadOnlySpan<double> voltage,ScopeStepResponseRequest request)
        {
            ScopeRawRecordStatistics.Validate(time,voltage);
            Request=request??throw new ArgumentNullException(nameof(request));
            if(request.ReferenceSeconds<time[0]||request.ReferenceSeconds>=time[time.Length-1])
                throw new ArgumentException("Step reference time must be inside the raw record, before its end.");
            RecordEndSeconds=time[time.Length-1];
            FinalObservedVolts=voltage[voltage.Length-1];
            int start=ScopeSampleKernels.LowerBound(time,request.ReferenceSeconds);
            VoltageAtReference=time[start]==request.ReferenceSeconds?voltage[start]
                :At(time[start-1],time[start],voltage[start-1],voltage[start],request.ReferenceSeconds);
            double minimum=VoltageAtReference;
            double maximum=VoltageAtReference;
            double peakTime=request.ReferenceSeconds;
            double extreme=VoltageAtReference;
            double maximumStep=0;
            for(int i=start;i<time.Length;i++)
            {
                minimum=Math.Min(minimum,voltage[i]);
                maximum=Math.Max(maximum,voltage[i]);
                if(request.IsRising?voltage[i]>extreme:voltage[i]<extreme)
                {
                    extreme=voltage[i];
                    peakTime=time[i];
                }
                if(i>0&&time[i]>request.ReferenceSeconds) maximumStep=Math.Max(maximumStep,time[i]-time[i-1]);
            }
            MinimumVoltageAfterReference=minimum;
            MaximumVoltageAfterReference=maximum;
            PeakSeconds=peakTime;
            MaximumAcceptedStepSeconds=maximumStep;
            double amplitudeScale=Math.Max(Math.Abs(request.InitialVolts),Math.Abs(request.TargetVolts));
            double normalizedAmplitude=Math.Abs(request.TargetVolts/amplitudeScale-request.InitialVolts/amplitudeScale);
            double normalizedExcess=request.IsRising?maximum/amplitudeScale-request.TargetVolts/amplitudeScale
                :request.TargetVolts/amplitudeScale-minimum/amplitudeScale;
            double overshoot=Math.Max(0,normalizedExcess/normalizedAmplitude);
            OvershootFraction=double.IsFinite(overshoot)?overshoot:(double?)null;
            FirstTenPercentSeconds=FirstCrossing(time,voltage,request,request.Level(.1));
            FirstNinetyPercentSeconds=FirstCrossing(time,voltage,request,request.Level(.9));
            FirstSixtyThreePercentSeconds=FirstCrossing(time,voltage,request,request.Level(1-Math.Exp(-1)));
            if(FirstTenPercentSeconds.HasValue&&FirstNinetyPercentSeconds.HasValue
                &&FirstNinetyPercentSeconds.Value>=FirstTenPercentSeconds.Value)
            {
                TenToNinetySeconds=FirstNinetyPercentSeconds.Value-FirstTenPercentSeconds.Value;
                RiseTimeIsResolved=TenToNinetySeconds.Value>=2*maximumStep;
            }
            if(FirstSixtyThreePercentSeconds.HasValue)
                SixtyThreePercentDelaySeconds=FirstSixtyThreePercentSeconds.Value-request.ReferenceSeconds;
            double normalizedInitialError=Math.Abs(VoltageAtReference/amplitudeScale-request.InitialVolts/amplitudeScale);
            if(normalizedInitialError>request.ToleranceFraction*normalizedAmplitude)
            {
                Status=ScopeStepResponseStatus.InitialReferenceMismatch;
                return;
            }
            if(!InBand(FinalObservedVolts,request))
            {
                Status=ScopeStepResponseStatus.TargetNotReachedAtRecordEnd;
                return;
            }
            double entry=request.ReferenceSeconds;
            // Scan backwards for the last out-of-band endpoint. With linear
            // intervals, two in-band endpoints imply the whole interval is in
            // band, so the final crossing gives an exact observed tail boundary.
            for(int i=time.Length-2;i>=0;i--)
            {
                if(time[i]<request.ReferenceSeconds) break;
                if(InBand(voltage[i],request)) continue;
                double boundary=voltage[i]<request.LowerBandVolts?request.LowerBandVolts:request.UpperBandVolts;
                entry=CrossingTime(time[i],time[i+1],voltage[i],voltage[i+1],boundary);
                break;
            }
            if(!InBand(VoltageAtReference,request)&&entry==request.ReferenceSeconds)
            {
                int right=ScopeSampleKernels.UpperBound(time,request.ReferenceSeconds);
                double boundary=VoltageAtReference<request.LowerBandVolts?request.LowerBandVolts:request.UpperBandVolts;
                entry=CrossingTime(request.ReferenceSeconds,time[right],VoltageAtReference,voltage[right],boundary);
            }
            LastBandEntrySeconds=entry;
            ObservedSettlingDelaySeconds=entry-request.ReferenceSeconds;
            ObservedInBandTailSeconds=Math.Max(0,RecordEndSeconds-entry);
            Status=ObservedInBandTailSeconds>=request.MinimumTailSeconds
                ?ScopeStepResponseStatus.ObservedInBandTail:ScopeStepResponseStatus.ObservedTailTooShort;
        }

        public static ScopeStepResponseAnalysis FromFrame(ScopeFrame frame,int channel,ScopeStepResponseRequest request)
        {
            if(frame==null||!frame.Ok||frame.IsHistorySummary||frame.IsStatic)
                throw new ArgumentException("Step response needs a raw transient capture, not a DC snapshot or compressed history.");
            foreach(var trace in frame.Traces)
                if(trace.Channel==channel) return new ScopeStepResponseAnalysis(frame.TimeSpan,trace.SampleSpan,request);
            throw new ArgumentException("The requested step-response channel is absent from this capture.");
        }

        private static bool InBand(double volts,ScopeStepResponseRequest request)
        { return volts>=request.LowerBandVolts&&volts<=request.UpperBandVolts; }

        private static double? FirstCrossing(ReadOnlySpan<double> time,ReadOnlySpan<double> voltage,ScopeStepResponseRequest request,double level)
        {
            int first=Math.Max(1,ScopeSampleKernels.UpperBound(time,request.ReferenceSeconds));
            for(int i=first;i<time.Length;i++)
            {
                double left=Math.Max(request.ReferenceSeconds,time[i-1]);
                double a=left==time[i-1]?voltage[i-1]:At(time[i-1],time[i],voltage[i-1],voltage[i],left);
                double b=voltage[i];
                bool crossed=request.IsRising?a<=level&&b>=level&&b>a:a>=level&&b<=level&&b<a;
                if(crossed) return CrossingTime(left,time[i],a,b,level);
            }
            return null;
        }

        private static double CrossingTime(double t0,double t1,double a,double b,double level)
        {
            double scale=Math.Max(Math.Abs(a),Math.Max(Math.Abs(b),Math.Abs(level)));
            double fraction=(level/scale-a/scale)/(b/scale-a/scale);
            return t0+(t1-t0)*Math.Clamp(fraction,0,1);
        }

        private static double At(double t0,double t1,double a,double b,double at)
        {
            double fraction=(at-t0)/(t1-t0);
            return a*(1-fraction)+b*fraction;
        }
    }
}
