using System;

namespace Enf.OcsFFT.Core.Lab.Domain
{
    /// <summary>Explicit ambient-only linear C/L coefficient about 25 C.
    /// No self-heating, voltage bias, saturation, hysteresis or aging law.</summary>
    public sealed class PassiveTemperatureModel
    {
        public ParameterSpec Coefficient { get; }
        public double MinimumCelsius { get; }
        public double MaximumCelsius { get; }
        public PassiveTemperatureModel(ParameterSpec coefficient,double minimumCelsius,double maximumCelsius)
        {
            if(coefficient==null||coefficient.Unit!="1/K"||!double.IsFinite(coefficient.Min)||!double.IsFinite(coefficient.Typ)
                ||!double.IsFinite(coefficient.Max)||coefficient.Min>coefficient.Typ||coefficient.Typ>coefficient.Max)
                throw new ArgumentException("Invalid attributed passive temperature coefficient (1/K).");
            if(!double.IsFinite(minimumCelsius)||!double.IsFinite(maximumCelsius)||minimumCelsius<=-273.15
                ||maximumCelsius>2000||minimumCelsius>25||maximumCelsius<25||minimumCelsius>=maximumCelsius)
                throw new ArgumentException("Temperature validity must contain the 25 C reference, lie above absolute zero and end at or below 2000 C.");
            foreach(double alpha in new[]{coefficient.Min,coefficient.Max})
                foreach(double t in new[]{minimumCelsius,maximumCelsius})
                    if(!double.IsFinite(1+alpha*(t-25))||1+alpha*(t-25)<=0)
                        throw new ArgumentException("Temperature coefficient would give nonpositive or nonfinite C/L within its declared interval.");
            Coefficient=coefficient; MinimumCelsius=minimumCelsius; MaximumCelsius=maximumCelsius;
        }
        public ParameterSpec AtAmbient(ParameterSpec nominal,double ambientCelsius)
        {
            if(nominal==null||(nominal.Unit!="F"&&nominal.Unit!="H")) throw new ArgumentException("Temperature law needs nominal C or L.");
            if(!double.IsFinite(ambientCelsius)||ambientCelsius<MinimumCelsius||ambientCelsius>MaximumCelsius)
                throw new ArgumentException("Ambient is outside the declared C/L temperature interval; extrapolation is refused.");
            if(!double.IsFinite(nominal.Min)||!double.IsFinite(nominal.Typ)||!double.IsFinite(nominal.Max)||nominal.Min<=0||nominal.Min>nominal.Typ||nominal.Typ>nominal.Max)
                throw new ArgumentException("Temperature law needs positive finite nominal C/L bounds.");
            double delta=ambientCelsius-25,factor=1+Coefficient.Typ*delta;
            double lower=Math.Min(1+Coefficient.Min*delta,1+Coefficient.Max*delta),upper=Math.Max(1+Coefficient.Min*delta,1+Coefficient.Max*delta);
            if(!double.IsFinite(nominal.Max*upper)||nominal.Min*lower<=0) throw new ArgumentException("Temperature-adjusted C/L is outside supported positive finite values.");
            var adjusted=new ParameterSpec(nominal.Name,nominal.Unit,nominal.Min*lower,nominal.Typ*factor,nominal.Max*upper,nominal.Provenance);
            if(nominal.Validity!=null) adjusted.Validity=nominal.Validity;
            if(nominal.FrequencyValidity!=null) adjusted.ValidWithinFrequency(nominal.FrequencyValidity.Min??0,nominal.FrequencyValidity.Max??double.MaxValue);
            return adjusted;
        }
    }
}
