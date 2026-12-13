using System;
using System.Collections.Generic;

namespace Enf.OcsFFT.Core.Lab.Domain
{
    /// <summary>One thermal mass coupled to ambient by thermal resistance.
    /// No radiation, shared-board heating, damage or universal aging law.</summary>
    public sealed class ResistorThermalModel
    {
        public ParameterSpec Resistance { get; }
        public ParameterSpec Capacity { get; }
        public ParameterSpec MaximumCelsius { get; }
        public IEnumerable<ParameterSpec> Parameters { get { return new[]{Resistance,Capacity,MaximumCelsius}; } }
        public double TimeConstant { get { return Resistance.Typ*Capacity.Typ; } }
        public ResistorThermalModel(ParameterSpec resistance,ParameterSpec capacity,ParameterSpec maximumCelsius)
        {
            Validate(resistance,"K/W",true); Validate(capacity,"J/K",true); Validate(maximumCelsius,"degC",false);
            if(maximumCelsius.Typ<=-273.15||maximumCelsius.Typ>2000) throw new ArgumentException("Thermal model ceiling must be above absolute zero and at most 2000 C.");
            Resistance=resistance; Capacity=capacity; MaximumCelsius=maximumCelsius;
            if(!double.IsFinite(TimeConstant)||TimeConstant<=0) throw new ArgumentException("Thermal time constant must be finite and positive.");
        }
        private static void Validate(ParameterSpec p,string unit,bool positive)
        {
            if(p==null||p.Unit!=unit||!double.IsFinite(p.Min)||!double.IsFinite(p.Typ)||!double.IsFinite(p.Max)||p.Min>p.Typ||p.Typ>p.Max||(positive&&p.Min<=0))
                throw new ArgumentException("Invalid attributed thermal parameter ("+unit+").");
        }
        public static ResistorThermalModel Estimate()
        {
            var provenance=new Provenance(SourceKind.Estimated,"Circuit Laboratory single-pole resistor thermal example; mounting-dependent, not manufacturer-calibrated",uncertaintyPct:100);
            return new ResistorThermalModel(ParameterSpec.Exact("Rtheta","K/W",200,provenance),
                ParameterSpec.Exact("Ctheta","J/K",.02,provenance),ParameterSpec.Exact("TmodelMax","degC",155,provenance));
        }
        public double Advance(double temperature,double ambient,double watts,double seconds)
        {
            if(!double.IsFinite(temperature)||!double.IsFinite(ambient)||!double.IsFinite(watts)||!double.IsFinite(seconds)
                ||temperature<=-273.15||ambient<=-273.15||watts<0||seconds<0) throw new ArgumentException("Invalid thermal state/input.");
            double x=seconds/TimeConstant;
            double heating=ThermalRelaxationMath.HeatingRise(watts,seconds,Resistance.Typ,Capacity.Typ,x);
            double cooling=ThermalRelaxationMath.ProductQuotient(ambient-temperature,seconds,ThermalRelaxationMath.MeanDecay(x),TimeConstant);
            // Combine the small cooling/heating increments before adding the
            // large absolute temperature; neither term should round away first.
            double next=x<=1?temperature+(cooling+heating):ambient+(temperature-ambient)*Math.Exp(-x)+heating;
            double equilibriumRise=watts*Resistance.Typ;
            if(double.IsFinite(equilibriumRise)&&equilibriumRise==temperature-ambient) next=temperature;
            if(!double.IsFinite(next)||next>MaximumCelsius.Typ||next<=-273.15)
                throw new InvalidOperationException("Resistor thermal model temperature range exceeded; no damage/failure law is implemented.");
            return next;
        }
    }
}
