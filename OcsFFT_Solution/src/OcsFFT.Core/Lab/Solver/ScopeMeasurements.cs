using System;

namespace Enf.OcsFFT.Core.Lab.Solver
{
    public sealed class ScopeWindowMeasurement
    {
        public int Channel { get; internal set; }
        public double CursorASeconds { get; internal set; }
        public double CursorBSeconds { get; internal set; }
        public double CursorAVolts { get; internal set; }
        public double CursorBVolts { get; internal set; }
        public double DeltaSeconds { get { return CursorBSeconds-CursorASeconds; } }
        public double DeltaVolts { get { return CursorBVolts-CursorAVolts; } }
        public double ReciprocalIntervalHz { get { return DeltaSeconds==0?double.NaN:1/Math.Abs(DeltaSeconds); } }
        public double SecantVoltsPerSecond { get { return DeltaSeconds==0?double.NaN:DeltaVolts/DeltaSeconds; } }
        public double MinimumVolts { get; internal set; }
        public double MaximumVolts { get; internal set; }
        public double PeakToPeakVolts { get { return MaximumVolts-MinimumVolts; } }
        public double MeanVolts { get; internal set; }
        public double RmsVolts { get; internal set; }
        public double AcRmsVolts { get; internal set; }
        public double IntegralVoltSeconds { get; internal set; }
    }
    /// <summary>Input-referred measurements of the captured receiver samples.
    /// Integrates their piecewise-linear interpolation, not an invented analogue
    /// waveform. Mean/RMS are time weighted even for irregular timestamps.</summary>
    public static class ScopeMeasurements
    {
        public static ScopeWindowMeasurement Measure(ScopeFrame frame,int channel,double cursorA,double cursorB)
        {
            if(frame==null||!frame.Ok) throw new ArgumentException("Acquire a valid frame before measuring.");
            if(frame.IsHistorySummary) throw new ArgumentException("Peak history is not a raw waveform: cursor interpolation and frequency measurements require a raw capture. Zoom in until raw samples cover the window.");
            var time=frame.TimeSpan;
            if(!double.IsFinite(cursorA)||!double.IsFinite(cursorB)||Math.Min(cursorA,cursorB)<time[0]||Math.Max(cursorA,cursorB)>time[time.Length-1])
                throw new ArgumentException("Cursor times must lie within the captured sample span (seconds relative to trigger).");
            ScopeTrace trace=null; foreach(var t in frame.Traces) if(t.Channel==channel) trace=t;
            if(trace==null) throw new ArgumentException("Selected channel has no captured trace.");
            var samples=trace.SampleSpan;
            var result=new ScopeWindowMeasurement {Channel=channel,CursorASeconds=cursorA,CursorBSeconds=cursorB,
                CursorAVolts=At(time,samples,cursorA),CursorBVolts=At(time,samples,cursorB)};
            double left=Math.Min(cursorA,cursorB),right=Math.Max(cursorA,cursorB);
            double lo=Math.Min(result.CursorAVolts,result.CursorBVolts),hi=Math.Max(result.CursorAVolts,result.CursorBVolts);
            int firstInside=ScopeSampleKernels.UpperBound(time,left);
            int afterInside=ScopeSampleKernels.LowerBound(time,right);
            for(int i=firstInside;i<afterInside;i++) { lo=Math.Min(lo,samples[i]); hi=Math.Max(hi,samples[i]); }
            result.MinimumVolts=lo; result.MaximumVolts=hi;
            if(left==right) { result.MeanVolts=result.CursorAVolts; result.RmsVolts=Math.Abs(result.CursorAVolts); return result; }
            double scale=Math.Max(Math.Abs(lo),Math.Abs(hi));
            if(scale==0) return result;
            double mean=0,square=0,span=right-left;
            for(int i=Math.Max(1,firstInside);i<=Math.Min(time.Length-1,afterInside);i++)
            {
                double a=Math.Max(left,time[i-1]),b=Math.Min(right,time[i]); if(b<=a) continue;
                double va=Interpolate(time[i-1],time[i],samples[i-1],samples[i],a)/scale;
                double vb=Interpolate(time[i-1],time[i],samples[i-1],samples[i],b)/scale;
                double weight=(b-a)/span;
                mean+=(va+vb)*.5*weight; square+=(va*va+va*vb+vb*vb)/3*weight;
            }
            result.MeanVolts=mean*scale; result.RmsVolts=Math.Sqrt(Math.Max(0,square))*scale;
            result.IntegralVoltSeconds=result.MeanVolts*span;
            // Integrate squared deviations directly rather than subtracting
            // nearly equal DC-dominated second moments.
            double variance=0;
            for(int i=Math.Max(1,firstInside);i<=Math.Min(time.Length-1,afterInside);i++)
            {
                double a=Math.Max(left,time[i-1]),b=Math.Min(right,time[i]); if(b<=a) continue;
                double va=Interpolate(time[i-1],time[i],samples[i-1],samples[i],a)/scale-mean;
                double vb=Interpolate(time[i-1],time[i],samples[i-1],samples[i],b)/scale-mean;
                variance+=(va*va+va*vb+vb*vb)/3*((b-a)/span);
            }
            result.AcRmsVolts=Math.Sqrt(Math.Max(0,variance))*scale;
            return result;
        }
        private static double Interpolate(double t0,double t1,double a,double b,double t)
        { double f=(t-t0)/(t1-t0); return a*(1-f)+b*f; }
        private static double At(ReadOnlySpan<double> time,ReadOnlySpan<double> values,double t)
        {
            int index=ScopeSampleKernels.LowerBound(time,t);
            if(index<time.Length&&time[index]==t) return values[index];
            return Interpolate(time[index-1],time[index],values[index-1],values[index],t);
        }
    }
}
