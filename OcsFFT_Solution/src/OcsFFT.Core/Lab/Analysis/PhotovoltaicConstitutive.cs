using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using Enf.OcsFFT.Core.Lab.IntegratedCircuits;

namespace Enf.OcsFFT.Core.Lab.Analysis
{
    public sealed class PhotovoltaicConstitutive
    {
        public double Step { get; }
        public double Volts { get; }
        public double JunctionVolts { get; }
        public double Kelvin { get; }
        public double Ambient { get; }
        public double CarrierCharge { get; }
        public double Irradiance { get; }
        public double IncidentWatts { get; }
        public double AbsorbedWatts { get; }
        public double UnabsorbedWatts => IncidentWatts-AbsorbedWatts;
        public double GeneratedAmps { get; }
        public double CollectedAmps { get; }
        public double RecombinedAmps { get; }
        public double RadiationWatts { get; }
        public double LeadAmps { get; }
        public double DarkAmps { get; }
        public double JunctionAmps => DarkAmps+CollectedAmps;
        public double TerminalAmps { get; }
        public double ChargeAmps { get; }
        public double AvalancheAmps { get; }
        public double ForwardAmps { get; }
        public double LeadHeat { get; }
        public double JunctionHeat { get; }
        public double InsulationHeat { get; }
        public double GenerationHeat { get; }
        public double CollectionHeat { get; }
        public double RecombinationHeat { get; }
        public double Heat => LeadHeat+JunctionHeat+InsulationHeat+GenerationHeat+CollectionHeat+RecombinationHeat;
        public double FieldEnergy { get; }
        public double FieldIncrement { get; }
        public double FieldDefect { get; }
        public double CarrierEnergy { get; }
        public double CarrierIncrement { get; }
        public double ThermalIncrement { get; }
        public double AmbientWork { get; }
        public double JunctionResidual { get; }
        public double CarrierResidual { get; }
        public double ThermalResidual { get; }
        public double TerminalWork => Step*Volts*TerminalAmps;
        public double OpticalWork => Step*AbsorbedWatts;
        public double RadiationWork => Step*RadiationWatts;
        public double Closure => TerminalWork+OpticalWork-RadiationWork-FieldIncrement-FieldDefect-CarrierIncrement-ThermalIncrement-AmbientWork;
        public double ResidualWork { get; }
        public IReadOnlyDictionary<string,AssemblyQuantity> Observations { get; }
        public PhotovoltaicConstitutive(PhotovoltaicModel m,double dt,double volts,double oldVolts,double junction,double oldJunction,double carrier,double oldCarrier,double kelvin,double oldKelvin,double ambient,double irradiance)
        {
            if(m==null) throw new ArgumentNullException(nameof(m));
            foreach(double value in new[] {dt,volts,oldVolts,junction,oldJunction,carrier,oldCarrier,kelvin,oldKelvin,ambient,irradiance})
                if(!double.IsFinite(value)) throw new ArgumentException("Complete finite illuminated-junction interval required.");
            if(dt<=0||kelvin<=0||oldKelvin<=0||ambient<=0) throw new ArgumentException("Positive interval and absolute temperatures required.");
            Step=dt;
            Volts=volts;
            JunctionVolts=junction;
            Kelvin=kelvin;
            Ambient=ambient;
            CarrierCharge=carrier;
            Irradiance=irradiance;
            IncidentWatts=m.IncidentWatts(irradiance);
            AbsorbedWatts=m.AbsorbedWatts(irradiance);
            GeneratedAmps=m.GenerationAmps(irradiance);
            CollectedAmps=m.CollectedAmps(carrier);
            RecombinedAmps=m.RecombinedAmps(carrier);
            RadiationWatts=m.V("gapEv")*m.V("radiativeFraction")*RecombinedAmps;
            LeadAmps=(volts-junction)/m.LeadResistance(kelvin);
            AvalancheAmps=m.Avalanche(junction,kelvin);
            ForwardAmps=m.Forward(junction,kelvin);
            DarkAmps=m.ConductiveCurrent(junction,kelvin);
            double dq=m.Charge(junction)-m.Charge(oldJunction);
            ChargeAmps=dq/dt;
            double pinDisplacement=m.V("pinFarads")*(volts-oldVolts)/dt;
            double pinLeak=volts/m.V("pinLeakOhms");
            TerminalAmps=LeadAmps+pinDisplacement+pinLeak;
            LeadHeat=(volts-junction)*LeadAmps;
            JunctionHeat=junction*DarkAmps;
            InsulationHeat=volts*pinLeak;
            GenerationHeat=AbsorbedWatts-m.V("gapEv")*GeneratedAmps;
            CollectionHeat=(m.V("gapEv")+junction)*CollectedAmps;
            RecombinationHeat=m.V("gapEv")*(1-m.V("radiativeFraction"))*RecombinedAmps;
            double junctionIncrement=m.Energy(junction)-m.Energy(oldJunction);
            double pinIncrement=.5*m.V("pinFarads")*(volts*volts-oldVolts*oldVolts);
            FieldEnergy=m.Energy(junction)+.5*m.V("pinFarads")*volts*volts;
            FieldIncrement=junctionIncrement+pinIncrement;
            FieldDefect=junction*dq-junctionIncrement+.5*m.V("pinFarads")*(volts-oldVolts)*(volts-oldVolts);
            CarrierEnergy=m.CarrierEnergy(carrier);
            CarrierIncrement=m.CarrierEnergy(carrier)-m.CarrierEnergy(oldCarrier);
            ThermalIncrement=m.V("thermalCapacity")*(kelvin-oldKelvin);
            AmbientWork=dt*m.V("ambientConductance")*(kelvin-ambient);
            JunctionResidual=LeadAmps-JunctionAmps-ChargeAmps;
            CarrierResidual=carrier-oldCarrier-dt*(GeneratedAmps-CollectedAmps-RecombinedAmps);
            ThermalResidual=ThermalIncrement-dt*Heat+AmbientWork;
            ResidualWork=dt*junction*JunctionResidual-m.V("gapEv")*CarrierResidual-ThermalResidual;
            var observations=new Dictionary<string,AssemblyQuantity>(StringComparer.Ordinal);
            void O(string key,string unit,double value) => observations.Add(key,new AssemblyQuantity(unit,value));
            O("volts","V",volts);
            O("junction-volts","V",junction);
            O("kelvin","K",kelvin);
            O("ambient","K",ambient);
            O("carrier-charge","C",carrier);
            O("irradiance","W/m2",irradiance);
            O("incident","W",IncidentWatts);
            O("absorbed","W",AbsorbedWatts);
            O("unabsorbed","W",UnabsorbedWatts);
            O("generation-amps","A",GeneratedAmps);
            O("collected-amps","A",CollectedAmps);
            O("recombined-amps","A",RecombinedAmps);
            O("radiation","W",RadiationWatts);
            O("knee","V",m.Knee(kelvin));
            O("lead-resistance","ohm",m.LeadResistance(kelvin));
            O("lead-amps","A",LeadAmps);
            O("dark-amps","A",DarkAmps);
            O("junction-amps","A",JunctionAmps);
            O("terminal-amps","A",TerminalAmps);
            O("avalanche-amps","A",AvalancheAmps);
            O("forward-amps","A",ForwardAmps);
            O("junction-leak-amps","A",junction/m.V("junctionLeakOhms"));
            O("charge-amps","A",ChargeAmps);
            O("pin-displacement-amps","A",pinDisplacement);
            O("pin-leak-amps","A",pinLeak);
            O("charge","C",m.Charge(junction));
            O("differential-farads","F",m.Capacitance(junction));
            O("lead-heat","W",LeadHeat);
            O("junction-heat","W",JunctionHeat);
            O("insulation-heat","W",InsulationHeat);
            O("generation-heat","W",GenerationHeat);
            O("collection-heat","W",CollectionHeat);
            O("recombination-heat","W",RecombinationHeat);
            O("heat","W",Heat);
            O("field-energy","J",FieldEnergy);
            O("field-increment","J",FieldIncrement);
            O("field-defect","J",FieldDefect);
            O("carrier-energy","J",CarrierEnergy);
            O("carrier-increment","J",CarrierIncrement);
            O("thermal-increment","J",ThermalIncrement);
            O("ambient-work","J",AmbientWork);
            O("junction-residual","A",JunctionResidual);
            O("carrier-residual","C",CarrierResidual);
            O("thermal-residual","J",ThermalResidual);
            O("residual-work","J",ResidualWork);
            O("closure","J",Closure);
            Observations=new ReadOnlyDictionary<string,AssemblyQuantity>(observations);
        }
    }
}
