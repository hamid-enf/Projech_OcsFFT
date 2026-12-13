using System;

namespace Enf.OcsFFT.Core.Lab.Solver
{
    /// <summary>Time-weighted observation of solved diode voltages. The optical
    /// number is a display mapping, not lumens, thermal damage or a rated device.
    /// Reverse breakdown and junction capacitance are absent from this model.</summary>
    public sealed class LedOperatingObservation
    {
        public double MeanForwardAmps { get; }
        public double PeakForwardAmps { get; }
        public double MinimumTerminalVolts { get; }
        public double DisplayLevel { get; }
        public bool ReverseBiasObserved { get { return MinimumTerminalVolts<-.01; } }
        public bool AboveDisplayReference { get { return PeakForwardAmps>.02; } }
        private LedOperatingObservation(double mean,double peak,double minimum)
        {
            MeanForwardAmps=mean; PeakForwardAmps=peak; MinimumTerminalVolts=minimum;
            DisplayLevel=Math.Sqrt(Math.Max(0,Math.Min(1,mean/.02)));
        }
        public static LedOperatingObservation AtVoltage(DiodeModel model,double voltage)
        {
            if(model==null||!double.IsFinite(voltage)) throw new ArgumentException("A finite solved LED voltage is required.");
            double g,current=model.Current(voltage,out g);
            if(!double.IsFinite(current)) throw new ArgumentException("Nonfinite LED current.");
            double forward=Math.Max(0,current); return new LedOperatingObservation(forward,forward,voltage);
        }
        public static LedOperatingObservation FromSamples(DiodeModel model,ReadOnlySpan<double> time,ReadOnlySpan<double> voltage)
        {
            if(model==null||time.Length!=voltage.Length||time.Length==0) throw new ArgumentException("Matching solved LED samples required.");
            double integral=0,peak=0,minimum=double.PositiveInfinity,previous=0;
            for(int i=0;i<time.Length;i++)
            {
                if(!double.IsFinite(time[i])||!double.IsFinite(voltage[i])||(i>0&&time[i]<=time[i-1])) throw new ArgumentException("Invalid LED sample times/voltage.");
                var point=AtVoltage(model,voltage[i]); double current=point.MeanForwardAmps;
                peak=Math.Max(peak,current); minimum=Math.Min(minimum,voltage[i]);
                if(i>0) integral+=(previous+current)*.5*(time[i]-time[i-1]);
                previous=current;
            }
            double mean=time.Length==1?previous:integral/(time[time.Length-1]-time[0]);
            if(!double.IsFinite(mean)) throw new ArgumentException("LED observation interval overflow.");
            return new LedOperatingObservation(mean,peak,minimum);
        }
    }
}
