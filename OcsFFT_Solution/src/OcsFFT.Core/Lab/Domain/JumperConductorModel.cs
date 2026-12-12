using System;
using System.Collections.Generic;

namespace Enf.OcsFFT.Core.Lab.Domain
{
    /// <summary>Uniform round conductor, explicit cut length (not rendered route
    /// length), ambient-only bulk resistivity and user-specified lumped series L.</summary>
    public sealed class JumperConductorModel
    {
        public string Material { get; }
        public ParameterSpec Length { get; }
        public ParameterSpec Diameter { get; }
        public ParameterSpec Resistivity25 { get; }
        public ParameterSpec TemperatureCoefficient { get; }
        public ParameterSpec Inductance { get; }
        public IEnumerable<ParameterSpec> Parameters { get { return new[]{Length,Diameter,Resistivity25,TemperatureCoefficient,Inductance}; } }
        public JumperConductorModel(string material,ParameterSpec length,ParameterSpec diameter,ParameterSpec resistivity25,
            ParameterSpec temperatureCoefficient,ParameterSpec inductance)
        {
            if(string.IsNullOrWhiteSpace(material)||material.Length>160) throw new ArgumentException("Conductor material label required (<=160 characters).");
            Check(length,"m",true); Check(diameter,"m",true); Check(resistivity25,"ohm*m",true);
            Check(temperatureCoefficient,"1/K",false); Check(inductance,"H",false);
            if(length.Max>100||diameter.Max>.02||diameter.Min<1e-6||inductance.Min<0||inductance.Max>1)
                throw new ArgumentException("Conductor supports length <=100 m, diameter 1 um..20 mm and series inductance 0..1 H; this is not a transmission-line model.");
            foreach(double a in new[]{temperatureCoefficient.Min,temperatureCoefficient.Max})
                foreach(double t in new[]{-50.0,150.0})
                    if(1+a*(t-25)<=0||!double.IsFinite(1+a*(t-25))) throw new ArgumentException("Conductor temperature law must remain positive over -50..150 C.");
            Material=material; Length=length; Diameter=diameter; Resistivity25=resistivity25;
            TemperatureCoefficient=temperatureCoefficient; Inductance=inductance;
        }
        private static void Check(ParameterSpec p,string unit,bool positive)
        {
            if(p==null||p.Unit!=unit||!double.IsFinite(p.Min)||!double.IsFinite(p.Typ)||!double.IsFinite(p.Max)
                ||p.Min>p.Typ||p.Typ>p.Max||(positive&&p.Min<=0)) throw new ArgumentException("Invalid conductor parameter ("+unit+").");
        }
        public ParameterSpec ResistanceAt(double ambientCelsius,ParameterSpec additionalResistance)
        {
            Check(additionalResistance,"ohm",false);
            if(additionalResistance.Min<0||!double.IsFinite(ambientCelsius)||ambientCelsius< -50||ambientCelsius>150)
                throw new ArgumentException("Conductor ambient law is supported only over -50..150 C, with nonnegative additional resistance.");
            double delta=ambientCelsius-25;
            double lowFactor=Math.Min(1+TemperatureCoefficient.Min*delta,1+TemperatureCoefficient.Max*delta);
            double highFactor=Math.Max(1+TemperatureCoefficient.Min*delta,1+TemperatureCoefficient.Max*delta);
            double lo=additionalResistance.Min+4*Resistivity25.Min*Length.Min*lowFactor/(Math.PI*Diameter.Max*Diameter.Max);
            double typ=additionalResistance.Typ+4*Resistivity25.Typ*Length.Typ*(1+TemperatureCoefficient.Typ*delta)/(Math.PI*Diameter.Typ*Diameter.Typ);
            double hi=additionalResistance.Max+4*Resistivity25.Max*Length.Max*highFactor/(Math.PI*Diameter.Min*Diameter.Min);
            if(!double.IsFinite(lo)||!double.IsFinite(typ)||!double.IsFinite(hi)||lo<=0) throw new ArgumentException("Conductor resistance exceeds supported positive finite range.");
            bool estimated=additionalResistance.Provenance.Source==SourceKind.Estimated;
            foreach(var p in Parameters) estimated|=p.Provenance.Source==SourceKind.Estimated;
            return new ParameterSpec("Rjumper","ohm",lo,typ,hi,new Provenance(estimated?SourceKind.Estimated:SourceKind.UserDefined,
                "Derived round-wire bulk resistance: "+Material,"Radditional + rho25 * (1 + alpha*(T-25)) * length / area; no skin/proximity effects; input provenance retained in document",estimated?100:0));
        }
        public static JumperConductorModel Estimate(bool aluminium,double lengthMetres=.1,double diameterMetres=.0005,double inductanceHenries=0)
        {
            var source=new Provenance(SourceKind.Estimated,"Generic bulk "+(aluminium?"aluminium":"copper")+" engineering estimate at 25 C; purity/alloy/stranding not calibrated",uncertaintyPct:100);
            var geometry=new Provenance(SourceKind.UserDefined,"Explicit cut wire dimensions; independent of insulation and rendered routing");
            return new JumperConductorModel(aluminium?"Aluminium — estimated bulk":"Copper — estimated bulk",
                ParameterSpec.Exact("length","m",lengthMetres,geometry),ParameterSpec.Exact("diameter","m",diameterMetres,geometry),
                ParameterSpec.Exact("rho25","ohm*m",aluminium?2.88e-8:1.76e-8,source),
                ParameterSpec.Exact("alpha","1/K",aluminium?.00403:.00393,source),
                ParameterSpec.Exact("Lwire","H",inductanceHenries,geometry));
        }
    }
}
