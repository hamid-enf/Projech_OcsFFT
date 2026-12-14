using System;
using System.Collections.Generic;

namespace Enf.OcsFFT.Core.Lab.Analysis
{
    public static class CoupledTimeGrid
    {
        private const double MachineEpsilon=2.2204460492503131e-16;
        public static void RequireRun(double step,double duration,int nominalBudget)
        {
            if(!double.IsFinite(step)||!double.IsFinite(duration)||step<1e-10||duration<step||duration>10||nominalBudget<1||Math.Ceiling(duration/step-32*MachineEpsilon*Math.Max(1,duration/step))>nominalBudget)
                throw new ArgumentException("Connected macro requires step >= 1e-10 s, duration >= step and a bounded nominal interval count.");
        }
        public static void RequirePulse(double on,double off)
        {
            if(!double.IsFinite(on)||!double.IsFinite(off)||on<0||on>0&&on<1e-10||off-on<1e-10)
                throw new ArgumentException("Explicit pulse edges must be representably separated by at least 1e-10 s; on=0 is supported.");
        }
        public static double Resolution(double time,double duration)
        {
            if(!double.IsFinite(time)||!double.IsFinite(duration)||time<0||duration<time) throw new ArgumentException("Finite ordered solver-clock bounds required.");
            return 64*MachineEpsilon*Math.Max(1,Math.Max(Math.Abs(time),Math.Abs(duration)));
        }
        public static double Next(double time,double duration,double step,params double[] boundaries)
        {
            if(!double.IsFinite(step)||step<1e-10||time>=duration) throw new ArgumentException("A finite positive supported next macro interval is required.");
            double resolution=Resolution(time,duration),next=Math.Min(duration,time+step);
            if(boundaries!=null)
                foreach(double edge in boundaries)
                {
                    if(!double.IsFinite(edge)||edge<0) throw new ArgumentException("Finite nonnegative source boundary required.");
                    if(edge>time+resolution&&edge<next) next=edge;
                }
            if(duration-next<=resolution) next=duration;
            if(next<=time||!double.IsFinite(next)) throw new InvalidOperationException("No representable accepted physical-time advance.");
            return next;
        }
        public static string Describe()
        {
            return "Clock policy: configured steps and pulse-edge separations have a 1e-10 s lower support bound. Values within 64 floating-point machine epsilons of the run clock are treated as the same already-processed boundary; a rounding-sized final sliver is merged into the preceding nominal interval. This avoids inventing near-zero derivative intervals from accumulated binary rounding. It is not event localization or adaptive truncation-error control.";
        }
    }
}
