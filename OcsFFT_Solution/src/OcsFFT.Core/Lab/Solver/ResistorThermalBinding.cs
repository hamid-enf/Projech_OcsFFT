using System;
using Enf.OcsFFT.Core.Lab.Domain;

namespace Enf.OcsFFT.Core.Lab.Solver
{
    /// <summary>Immutable domain binding from one physical resistor to its
    /// primary dissipating primitive. A session owns the mutable temperature.</summary>
    public sealed class ResistorThermalBinding
    {
        public ComponentInstanceId Owner { get; }
        public ComponentInstanceId Primitive { get; }
        public ParameterSpec Nominal { get; }
        public ParameterSpec Tcr { get; }
        public ResistorThermalModel Model { get; }
        public double AmbientCelsius { get; }
        public ResistorThermalBinding(ComponentInstanceId owner,ComponentInstanceId primitive,ParameterSpec nominal,
            ParameterSpec tcr,ResistorThermalModel model,double ambientCelsius)
        {
            if(owner.IsEmpty||primitive.IsEmpty||nominal==null||nominal.Unit!="ohm"||nominal.Min<=0||tcr==null||tcr.Unit!="1/K"||model==null
                ||!double.IsFinite(ambientCelsius)||ambientCelsius<=-273.15||ambientCelsius>model.MaximumCelsius.Typ)
                throw new ArgumentException("Invalid resistor thermal binding, zero-ohm links have no thermal model.");
            Owner=owner; Primitive=primitive; Nominal=nominal; Tcr=tcr; Model=model; AmbientCelsius=ambientCelsius;
        }
        public ParameterSpec AtTemperature(double celsius)
        {
            double factor=1+Tcr.Typ*(celsius-25);
            if(!double.IsFinite(factor)||factor<=0) throw new InvalidOperationException("TCR extrapolation produced nonpositive resistance: "+Owner);
            var result=new ParameterSpec(Nominal.Name,Nominal.Unit,Nominal.Min*factor,Nominal.Typ*factor,Nominal.Max*factor,Nominal.Provenance);
            if(Nominal.FrequencyValidity!=null) result.ValidWithinFrequency(Nominal.FrequencyValidity.Min??0,Nominal.FrequencyValidity.Max??double.MaxValue);
            return result;
        }
    }
}
