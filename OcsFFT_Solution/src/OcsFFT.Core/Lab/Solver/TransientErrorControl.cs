using System;
using System.Collections.Generic;
using Enf.OcsFFT.Core.Lab.Domain;

namespace Enf.OcsFFT.Core.Lab.Solver
{
    /// <summary>Backward-Euler step-doubling estimator for electrical storage states.
    /// The full step remains the accepted trajectory. The two half steps are
    /// isolated trials and cannot publish samples, commands or energy changes.</summary>
    public static class TransientErrorControl
    {
        public const double RelativeTolerance=1e-3;
        public const double VoltageTolerance=1e-6;
        public const double CurrentTolerance=1e-9;
        public static double Ratio(IList<LabElement> elements,OperatingPointResult full,OperatingPointResult refined)
        {
            if(full==null||refined==null||!full.Ok||!refined.Ok) return double.PositiveInfinity;
            double largest=0;
            foreach(var element in elements) if(element!=null&&(element.Kind==ElementKind.Capacitor||element.Kind==ElementKind.Inductor))
            {
                double a=State(full,element),b=State(refined,element);
                if(!double.IsFinite(a)||!double.IsFinite(b)) return double.PositiveInfinity;
                double absolute=element.Kind==ElementKind.Capacitor?VoltageTolerance:CurrentTolerance;
                if(element.PinCarrier!=null)
                {
                    var model=element.PinCarrier.Law.Model;
                    a*=model.ChargeScale.Typ; b*=model.ChargeScale.Typ;
                    absolute=PinCarrierSamplingPolicy.CarrierAbsoluteChargeTolerance(model);
                }
                double scale=absolute+RelativeTolerance*Math.Max(Math.Abs(a),Math.Abs(b));
                // Conservative full-step estimate: full versus doubled-half
                // difference estimates half the first-order local error.
                largest=Math.Max(largest,2*Math.Abs(a-b)/scale);
            }
            return largest;
        }
        private static double State(OperatingPointResult point,LabElement element)
        { return element.Kind==ElementKind.Capacitor?TransientSolver.ElementVoltage(point.System,point.X,element):TransientSolver.BranchCurrent(point.System,point.X,element); }
        public static double NextInterval(double interval,double ratio,double ceiling)
        {
            if(!double.IsFinite(interval)||interval<=0||!double.IsFinite(ceiling)||ceiling<=0||double.IsNaN(ratio)||ratio<0)
                throw new ArgumentException("Invalid adaptive interval/error ratio.");
            double factor=ratio==0?2:Math.Max(.2,Math.Min(2,.8/Math.Sqrt(ratio)));
            return Math.Min(ceiling,interval*factor);
        }
        internal static Dictionary<ComponentInstanceId,double> Currents(IList<LabElement> elements,OperatingPointResult point)
        {
            var currents=new Dictionary<ComponentInstanceId,double>();
            foreach(var element in elements) if(element!=null)
            {
                double voltage=TransientSolver.ElementVoltage(point.System,point.X,element);
                currents[element.Owner]=element.Kind==ElementKind.Capacitor?TransientSolver.CapacitorCurrent(point.System,element,voltage):TransientSolver.BranchCurrent(point.System,point.X,element);
            }
            return currents;
        }
    }
}
