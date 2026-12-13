using System;
using System.Collections.Generic;

namespace Enf.OcsFFT.Core.Lab.Solver
{
    /// <summary>Conditional one-pole receiver description at original retained
    /// sample times. Weighted least squares is applied to log absolute error,
    /// not voltage. Irregular sampling uses trapezoidal nodal time support, not
    /// a sample-count weighting. No circuit parameter identification is implied.</summary>
    public sealed class ScopeExponentialFit
    {
        private readonly double[] _time;
        private readonly double[] _voltage;
        private readonly double[] _error;
        private readonly double[] _logError;
        private readonly double[] _weights;
        private readonly double[] _relativeLogError;
        private double _relativeLogIntercept;
        public ScopeExponentialRequest Request { get; }
        public ScopeExponentialFitStatus Status { get; private set; }
        public bool Available { get { return Status==ScopeExponentialFitStatus.AvailableConditionalDecay; } }
        public string Reason { get; private set; }
        public int SampleCount { get { return _time.Length; } }
        public double? ActualStartSeconds { get; }
        public double? ActualEndSeconds { get; }
        public double ActualDurationSeconds { get; }
        public bool WholeRequestedTimeRetained { get; }
        public double RetainedRecordStartSeconds { get; }
        public double RetainedRecordEndSeconds { get; }
        public double? MinimumOriginalIntervalSeconds { get; }
        public double? MaximumOriginalIntervalSeconds { get; }
        public int AtOrBelowFloorSampleCount { get; private set; }
        public int PositiveErrorSampleCount { get; private set; }
        public int NegativeErrorSampleCount { get; private set; }
        public int ZeroErrorSampleCount { get; private set; }
        public int UnrepresentableErrorSampleCount { get; private set; }
        public double? MinimumAbsoluteErrorVolts { get; private set; }
        public double? MaximumAbsoluteErrorVolts { get; private set; }
        public double? ObservedLogErrorSpan { get; private set; }
        public double? LogAbsoluteErrorAtActualStart { get; private set; }
        public double? LogErrorRatioAtActualStartToFirstSample { get; private set; }
        public double? LogChangeOverActualSpan { get; private set; }
        public double? LogSlopePerSecond { get; private set; }
        public double? TimeConstantSeconds { get; private set; }
        public double? ActualSpanInFittedTimeConstants { get; private set; }
        public double? LargestOriginalStepOverFittedTimeConstant { get; private set; }
        public double? WeightedLogResidualRms { get; private set; }
        public double? MaximumAbsoluteLogResidual { get; private set; }
        public double? WeightedLogRSquared { get; private set; }
        public double? WeightedReceiverResidualRmsVolts { get; private set; }
        public double? MaximumAbsoluteReceiverResidualVolts { get; private set; }
        public double? FittedReceiverAtActualStartVolts { get; private set; }
        public double? FittedReceiverAtActualEndVolts { get; private set; }
        public int IncreasingAbsoluteErrorIntervalCount { get; private set; }
        public int DecreasingAbsoluteErrorIntervalCount { get; private set; }
        public int EqualAbsoluteErrorIntervalCount { get; private set; }
        public string Interpretation { get; }="Conditional fit: V(t) = explicit target + signed exp(a + b*x), x=(t-actual first selected time)/actual selected duration, with b<0. Least squares minimizes time-support-weighted LOG-error residuals, not voltage residuals. Weights are half-neighbor interval support on the selected original sample span, normalized by its duration. This is not a continuous-time fit between samples, noise model, confidence interval, calibration, proof of settling, circuit identification or automatic RC/RL time constant. No source-to-receiver connectivity is inferred. R-squared and residuals are descriptive, not an acceptance gate. There is no extrapolation beyond selected sample times and no automatic final-level estimate. Regression and log residuals use stable log ratios to the first original error magnitude; displayed absolute logarithms can round to the same double while a small relative log change remains representable. This preserves floating-point information, not physical signal resolution or accuracy.";

        public ScopeExponentialFit(ReadOnlySpan<double> time,ReadOnlySpan<double> voltage,ScopeExponentialRequest request)
        {
            ScopeRawRecordStatistics.Validate(time,voltage);
            Request=request??throw new ArgumentNullException(nameof(request));
            RetainedRecordStartSeconds=time[0];
            RetainedRecordEndSeconds=time[time.Length-1];
            WholeRequestedTimeRetained=request.StartSeconds>=time[0]&&request.EndSeconds<=time[time.Length-1];
            int first=ScopeSampleKernels.LowerBound(time,request.StartSeconds);
            int last=ScopeSampleKernels.UpperBound(time,request.EndSeconds);
            int count=Math.Max(0,last-first);
            _time=time.Slice(first,count).ToArray();
            _voltage=voltage.Slice(first,count).ToArray();
            _error=new double[count];
            _logError=new double[count];
            _weights=new double[count];
            _relativeLogError=new double[count];
            Status=ScopeExponentialFitStatus.TooFewOriginalSamples;
            Reason="At least three original samples inside the explicit window are required; request edges are not interpolated.";
            if(count>0) { ActualStartSeconds=_time[0]; ActualEndSeconds=_time[count-1]; }
            if(count==0) return;
            double duration=count>1?_time[count-1]-_time[0]:0;
            if(count>=3&&(!double.IsFinite(duration)||duration<=0))
            { Refuse(ScopeExponentialFitStatus.DegenerateTimeGeometry,"Selected original sample duration is not finite positive physical time."); return; }
            ActualDurationSeconds=duration;
            double minimumStep=double.PositiveInfinity,maximumStep=0;
            for(int i=1;i<count;i++)
            {
                double step=_time[i]-_time[i-1];
                minimumStep=Math.Min(minimumStep,step);
                maximumStep=Math.Max(maximumStep,step);
            }
            if(count>1)
            {
                MinimumOriginalIntervalSeconds=minimumStep;
                MaximumOriginalIntervalSeconds=maximumStep;
            }
            double minimumError=double.PositiveInfinity,maximumError=0;
            for(int i=0;i<count;i++)
            {
                _weights[i]=duration>0?TimeSupport(i,duration):0;
                double error=_voltage[i]-request.TargetVolts;
                _error[i]=error;
                if(!double.IsFinite(error)) { UnrepresentableErrorSampleCount++; continue; }
                if(error>0) PositiveErrorSampleCount++;
                else if(error<0) NegativeErrorSampleCount++;
                else ZeroErrorSampleCount++;
                double absolute=Math.Abs(error);
                minimumError=Math.Min(minimumError,absolute);
                maximumError=Math.Max(maximumError,absolute);
                if(absolute<=request.MinimumAbsoluteErrorVolts) AtOrBelowFloorSampleCount++;
                _logError[i]=absolute>0?Math.Log(absolute):double.NaN;
                if(i>0&&double.IsFinite(_error[i-1]))
                {
                    double previous=Math.Abs(_error[i-1]);
                    if(absolute>previous) IncreasingAbsoluteErrorIntervalCount++;
                    else if(absolute<previous) DecreasingAbsoluteErrorIntervalCount++;
                    else EqualAbsoluteErrorIntervalCount++;
                }
            }
            if(double.IsFinite(minimumError)) MinimumAbsoluteErrorVolts=minimumError;
            if(PositiveErrorSampleCount+NegativeErrorSampleCount+ZeroErrorSampleCount>0)
                MaximumAbsoluteErrorVolts=maximumError;
            if(count<3) return;
            if(UnrepresentableErrorSampleCount>0)
            { Refuse(ScopeExponentialFitStatus.UnrepresentableError,"Receiver minus explicit target overflows; no subtraction, logarithm or residual is silently clipped."); return; }
            if(PositiveErrorSampleCount>0&&NegativeErrorSampleCount>0)
            { Refuse(ScopeExponentialFitStatus.TargetCrossed,"Selected original samples lie on both sides of the explicit target. A single signed exponential cannot describe that window; no samples were discarded."); return; }
            if(AtOrBelowFloorSampleCount>0)
            { Refuse(ScopeExponentialFitStatus.ErrorAtOrBelowDeclaredFloor,"At least one selected sample reaches the declared error floor or target. Move the window or explicitly revise the floor; no tail samples were silently removed."); return; }
            ObservedLogErrorSpan=-ScopeDecayLogMath.LogRatio(maximumError,minimumError);
            for(int i=0;i<count;i++) _relativeLogError[i]=ScopeDecayLogMath.LogRatio(Math.Abs(_error[0]),Math.Abs(_error[i]));
            Fit(duration);
        }

        private double TimeSupport(int index,double duration)
        {
            // Divide each half interval separately to avoid adding two huge
            // finite durations before normalizing. Endpoints get half support.
            double left=index>0?(_time[index]-_time[index-1])/duration*.5:0;
            double right=index+1<_time.Length?(_time[index+1]-_time[index])/duration*.5:0;
            return left+right;
        }

        private void Fit(double duration)
        {
            var total=new StableSum();
            var meanX=new StableSum();
            var meanY=new StableSum();
            double baseLog=_logError[0];
            for(int i=0;i<_time.Length;i++)
            {
                double x=(_time[i]-_time[0])/duration;
                double y=_relativeLogError[i];
                total.Add(_weights[i]);
                meanX.Add(_weights[i]*x);
                meanY.Add(_weights[i]*y);
            }
            double weight=total.Value;
            if(!double.IsFinite(weight)||weight<=0)
            { Refuse(ScopeExponentialFitStatus.DegenerateTimeGeometry,"Selected normalized physical-time support is unrepresentable."); return; }
            double mx=meanX.Value/weight,my=meanY.Value/weight;
            var xx=new StableSum();
            var xy=new StableSum();
            var yy=new StableSum();
            for(int i=0;i<_time.Length;i++)
            {
                double dx=(_time[i]-_time[0])/duration-mx;
                double dy=_relativeLogError[i]-my;
                xx.Add(_weights[i]*dx*dx);
                xy.Add(_weights[i]*dx*dy);
                yy.Add(_weights[i]*dy*dy);
            }
            if(!double.IsFinite(xx.Value)||xx.Value<=0)
            { Refuse(ScopeExponentialFitStatus.DegenerateTimeGeometry,"Weighted original time geometry cannot determine a log slope."); return; }
            double change=xy.Value/xx.Value;
            double relativeIntercept=my-change*mx;
            double intercept=baseLog+relativeIntercept;
            if(!double.IsFinite(change)||!double.IsFinite(intercept))
            { Refuse(ScopeExponentialFitStatus.UnrepresentableModel,"Conditional regression coefficients are unrepresentable."); return; }
            _relativeLogIntercept=relativeIntercept;
            LogErrorRatioAtActualStartToFirstSample=relativeIntercept;
            LogChangeOverActualSpan=change;
            LogAbsoluteErrorAtActualStart=intercept;
            double slope=change/duration;
            if(double.IsFinite(slope)) LogSlopePerSecond=slope;
            if(change>=0)
            { Refuse(ScopeExponentialFitStatus.NonDecayingLogSlope,"Fitted log error is flat or increasing; no positive decay time constant is asserted."); return; }
            double tau=duration/(-change);
            if(!double.IsFinite(tau)||tau<=0)
            { Refuse(ScopeExponentialFitStatus.UnrepresentableModel,"A positive finite conditional decay time constant cannot be represented."); return; }
            for(int i=0;i<_time.Length;i++)
            {
                double fittedMagnitude=ScopeDecayLogMath.MagnitudeFromRelativeLog(Math.Abs(_error[0]),relativeIntercept+change*((_time[i]-_time[0])/duration));
                if(!double.IsFinite(fittedMagnitude)||fittedMagnitude<=0)
                { Refuse(ScopeExponentialFitStatus.UnrepresentableModel,"Fitted exponential magnitude underflows or overflows at an original sample time."); return; }
                double prediction=PredictAtIndex(i,change);
                if(prediction==Request.TargetVolts)
                { Refuse(ScopeExponentialFitStatus.UnrepresentableModel,"Fitted nonzero error is lost when added to the explicit target at original sample precision."); return; }
                if(!double.IsFinite(prediction)||!double.IsFinite(_voltage[i]-prediction))
                { Refuse(ScopeExponentialFitStatus.UnrepresentableModel,"Fitted receiver voltage or its residual is unrepresentable at an original sample time."); return; }
            }
            TimeConstantSeconds=tau;
            ActualSpanInFittedTimeConstants=-change;
            double stepRatio=MaximumOriginalIntervalSeconds.Value/tau;
            if(double.IsFinite(stepRatio)) LargestOriginalStepOverFittedTimeConstant=stepRatio;
            Status=ScopeExponentialFitStatus.AvailableConditionalDecay;
            Reason="Available conditional decreasing log-error fit. No residual threshold, accuracy verdict or RC/RL component identification has been applied.";
            FittedReceiverAtActualStartVolts=PredictAtIndex(0,change);
            FittedReceiverAtActualEndVolts=PredictAtIndex(_time.Length-1,change);
            MeasureResiduals(weight,yy.Value);
        }

        private void MeasureResiduals(double weight,double logVarianceSum)
        {
            var squaredLog=new StableSum();
            double maximumLog=0,voltageScale=0;
            for(int i=0;i<_time.Length;i++)
            {
                double residual=_relativeLogError[i]-FittedRelativeLogAt(i);
                squaredLog.Add(_weights[i]*residual*residual);
                maximumLog=Math.Max(maximumLog,Math.Abs(residual));
                voltageScale=Math.Max(voltageScale,Math.Abs(_voltage[i]-PredictAtIndex(i,LogChangeOverActualSpan.Value)));
            }
            double logRms=Math.Sqrt(Math.Max(0,squaredLog.Value/weight));
            if(double.IsFinite(logRms)) WeightedLogResidualRms=logRms;
            MaximumAbsoluteLogResidual=maximumLog;
            if(logVarianceSum>0)
            {
                double rSquared=1-squaredLog.Value/logVarianceSum;
                if(double.IsFinite(rSquared)) WeightedLogRSquared=rSquared;
            }
            MaximumAbsoluteReceiverResidualVolts=voltageScale;
            if(voltageScale==0) { WeightedReceiverResidualRmsVolts=0; return; }
            var squaredVoltage=new StableSum();
            for(int i=0;i<_time.Length;i++)
            {
                double prediction=PredictAtIndex(i,LogChangeOverActualSpan.Value);
                double normalized=(_voltage[i]-prediction)/voltageScale;
                squaredVoltage.Add(_weights[i]*normalized*normalized);
            }
            double rms=voltageScale*Math.Sqrt(Math.Max(0,squaredVoltage.Value/weight));
            if(double.IsFinite(rms)) WeightedReceiverResidualRmsVolts=rms;
        }

        private double PredictAtIndex(int index,double change)
        {
            double x=(_time[index]-_time[0])/ActualDurationSeconds;
            double magnitude=ScopeDecayLogMath.MagnitudeFromRelativeLog(Math.Abs(_error[0]),_relativeLogIntercept+change*x);
            return Request.TargetVolts+(_error[0]>0?magnitude:-magnitude);
        }
        private double FittedRelativeLogAt(int index)
        {
            return _relativeLogIntercept+LogChangeOverActualSpan.Value*((_time[index]-_time[0])/ActualDurationSeconds);
        }
        private double FittedLogAt(int index)
        {
            return _logError[0]+FittedRelativeLogAt(index);
        }
        private void Refuse(ScopeExponentialFitStatus status,string reason) { Status=status; Reason=reason; }

        public IReadOnlyList<ScopeExponentialSample> Samples()
        {
            var samples=new List<ScopeExponentialSample>(_time.Length);
            for(int i=0;i<_time.Length;i++)
            {
                double error=_voltage[i]-Request.TargetVolts;
                double? log=double.IsFinite(error)&&error!=0?Math.Log(Math.Abs(error)):(double?)null;
                samples.Add(new ScopeExponentialSample(_time[i],_voltage[i],error,log,
                    Available?FittedLogAt(i):(double?)null,
                    Available?PredictAtIndex(i,LogChangeOverActualSpan.Value):(double?)null,_weights[i],
                    Available?_relativeLogError[i]:(double?)null,Available?FittedRelativeLogAt(i):(double?)null));
            }
            return samples.AsReadOnly();
        }

        private struct StableSum
        {
            private double _sum;
            private double _correction;
            public double Value { get { return _sum+_correction; } }
            public void Add(double value)
            {
                double next=_sum+value;
                _correction+=Math.Abs(_sum)>=Math.Abs(value)?(_sum-next)+value:(value-next)+_sum;
                _sum=next;
            }
        }
    }
}
