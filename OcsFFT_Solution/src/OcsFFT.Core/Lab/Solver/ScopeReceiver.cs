using System;
using Enf.OcsFFT.Core.Lab.Domain;

namespace Enf.OcsFFT.Core.Lab.Solver
{
    /// <summary>Record-local input-referred one-pole signal path, followed by
    /// receiver noise and ADC. It does not change the physical probe load.
    /// First sample initializes equilibrium; no hidden prehistory is invented.</summary>
    public static class ScopeReceiver
    {
        public static double[] Process(ScopeChannelSettings settings,double[] time,double[] input)
        {
            if(settings==null||time==null||input==null) throw new ArgumentNullException();
            if(time.Length!=input.Length) throw new ArgumentException("Receiver time and signal lengths differ.");
            var output=new double[input.Length];
            double state=0;
            for(int i=0;i<input.Length;i++)
            {
                if(!double.IsFinite(time[i])||!double.IsFinite(input[i])||(i>0&&time[i]<=time[i-1]))
                    throw new ArgumentException("Receiver needs finite signal samples and strictly increasing finite times.");
                if(i==0||settings.ReceiverBandwidthHz==0) state=input[i];
                else
                {
                    double dt=time[i]-time[i-1],x=2*Math.PI*settings.ReceiverBandwidthHz*dt;
                    if(dt>(1+1e-9)/(20*settings.ReceiverBandwidthHz))
                        throw new ArgumentException("Receiver bandwidth needs timestep <= 1/(20 * bandwidth Hz).");
                    // Exact solution for linearly interpolated input over this
                    // interval: y1=y0+(u0-y0)*(1-exp(-x))+(u1-u0)*rampWeight.
                    // Series expansion avoids cancellation when x is tiny.
                    double decayWeight,rampWeight;
                    if(x<1e-4)
                    {
                        decayWeight=x*(1-x/2+x*x/6-x*x*x/24);
                        rampWeight=x/2-x*x/6+x*x*x/24-x*x*x*x/120;
                    }
                    else { decayWeight=1-Math.Exp(-x); rampWeight=1-decayWeight/x; }
                    state+=(input[i-1]-state)*decayWeight+(input[i]-input[i-1])*rampWeight;
                }
                output[i]=settings.AcquireVolts(state,time[i]);
            }
            return output;
        }
    }
}
