using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using Enf.OcsFFT.Core.Lab.IntegratedCircuits;

namespace Enf.OcsFFT.Core.Lab.Analysis
{
    public sealed class ElectrochemicalCellConstitutive
    {
        public double Step { get; }
        public double Volts { get; }
        public double Fraction { get; }
        public double FastVolts { get; }
        public double SlowVolts { get; }
        public double Kelvin { get; }
        public double Ambient { get; }
        public double OpenCircuitVolts { get; }
        public double DeliveredAmps { get; }
        public double TerminalAmps { get; }
        public double PinChargeAmps { get; }
        public double InsulationAmps { get; }
        public double SeriesHeat { get; }
        public double FastHeat { get; }
        public double SlowHeat { get; }
        public double InsulationHeat { get; }
        public double Heat => SeriesHeat+FastHeat+SlowHeat+InsulationHeat;
        public double ChemicalEnergy { get; }
        public double ChemicalIncrement { get; }
        public double PolarizationEnergy { get; }
        public double PolarizationIncrement { get; }
        public double PinEnergy { get; }
        public double PinIncrement { get; }
        public double ThermalIncrement { get; }
        public double AmbientWork { get; }
        public double ChemicalDefect { get; }
        public double PolarizationDefect { get; }
        public double PinDefect { get; }
        public double MethodDefect => ChemicalDefect+PolarizationDefect+PinDefect;
        public double ChargeResidual { get; }
        public double FastResidual { get; }
        public double SlowResidual { get; }
        public double ThermalResidual { get; }
        public double TerminalWork => Step*Volts*TerminalAmps;
        public double Closure => TerminalWork-ChemicalIncrement-PolarizationIncrement-PinIncrement-ThermalIncrement-AmbientWork-MethodDefect;
        public double ResidualWork => -OpenCircuitVolts*ChargeResidual-FastVolts*FastResidual-SlowVolts*SlowResidual-ThermalResidual;
        public IReadOnlyDictionary<string,AssemblyQuantity> Observations { get; }
        public ElectrochemicalCellConstitutive(ElectrochemicalCellModel m,double dt,double volts,double oldVolts,double fraction,double oldFraction,double fast,double oldFast,double slow,double oldSlow,double kelvin,double oldKelvin,double ambient)
        {
            if(m==null) throw new ArgumentNullException(nameof(m));
            foreach(double value in new[] {dt,volts,oldVolts,fraction,oldFraction,fast,oldFast,slow,oldSlow,kelvin,oldKelvin,ambient})
                if(!double.IsFinite(value)) throw new ArgumentException("Complete finite actual cell interval required.");
            if(dt<=0||kelvin<=0||oldKelvin<=0||ambient<=0) throw new ArgumentException("Positive physical interval and absolute temperatures required.");
            Step=dt;
            Volts=volts;
            Fraction=fraction;
            FastVolts=fast;
            SlowVolts=slow;
            Kelvin=kelvin;
            Ambient=ambient;
            OpenCircuitVolts=m.OpenCircuitVolts(fraction);
            DeliveredAmps=m.DeliveredAmps(volts,fraction,fast,slow,kelvin);
            PinChargeAmps=m.V("pinFarads")*(volts-oldVolts)/dt;
            InsulationAmps=volts/m.V("pinLeakOhms");
            TerminalAmps=-DeliveredAmps+PinChargeAmps+InsulationAmps;
            SeriesHeat=m.SeriesResistance(kelvin)*DeliveredAmps*DeliveredAmps;
            FastHeat=fast*fast/m.V("fastOhms");
            SlowHeat=slow*slow/m.V("slowOhms");
            InsulationHeat=volts*InsulationAmps;
            ChemicalEnergy=m.ChemicalEnergy(fraction);
            ChemicalIncrement=ChemicalEnergy-m.ChemicalEnergy(oldFraction);
            PolarizationEnergy=m.PolarizationEnergy(fast,slow);
            PolarizationIncrement=PolarizationEnergy-m.PolarizationEnergy(oldFast,oldSlow);
            PinEnergy=.5*m.V("pinFarads")*volts*volts;
            PinIncrement=PinEnergy-.5*m.V("pinFarads")*oldVolts*oldVolts;
            ThermalIncrement=m.V("thermalCapacity")*(kelvin-oldKelvin);
            AmbientWork=dt*m.V("ambientConductance")*(kelvin-ambient);
            ChemicalDefect=m.V("capacityCoulombs")*OpenCircuitVolts*(fraction-oldFraction)-ChemicalIncrement;
            PolarizationDefect=.5*m.V("fastFarads")*(fast-oldFast)*(fast-oldFast)+.5*m.V("slowFarads")*(slow-oldSlow)*(slow-oldSlow);
            PinDefect=.5*m.V("pinFarads")*(volts-oldVolts)*(volts-oldVolts);
            ChargeResidual=m.V("capacityCoulombs")*(fraction-oldFraction)+dt*DeliveredAmps;
            FastResidual=m.V("fastFarads")*(fast-oldFast)-dt*(DeliveredAmps-fast/m.V("fastOhms"));
            SlowResidual=m.V("slowFarads")*(slow-oldSlow)-dt*(DeliveredAmps-slow/m.V("slowOhms"));
            ThermalResidual=ThermalIncrement-dt*Heat+AmbientWork;
            var observations=new Dictionary<string,AssemblyQuantity>(StringComparer.Ordinal);
            void O(string key,string unit,double value) => observations.Add(key,new AssemblyQuantity(unit,value));
            O("volts","V",volts);
            O("fraction","1",fraction);
            O("fast-volts","V",fast);
            O("slow-volts","V",slow);
            O("kelvin","K",kelvin);
            O("ambient","K",ambient);
            O("open-circuit","V",OpenCircuitVolts);
            O("series-resistance","ohm",m.SeriesResistance(kelvin));
            O("delivered-amps","A",DeliveredAmps);
            O("terminal-amps","A",TerminalAmps);
            O("pin-charge-amps","A",PinChargeAmps);
            O("insulation-amps","A",InsulationAmps);
            O("series-heat","W",SeriesHeat);
            O("fast-heat","W",FastHeat);
            O("slow-heat","W",SlowHeat);
            O("insulation-heat","W",InsulationHeat);
            O("heat","W",Heat);
            O("chemical-energy","J",ChemicalEnergy);
            O("chemical-increment","J",ChemicalIncrement);
            O("polarization-energy","J",PolarizationEnergy);
            O("polarization-increment","J",PolarizationIncrement);
            O("pin-energy","J",PinEnergy);
            O("pin-increment","J",PinIncrement);
            O("thermal-increment","J",ThermalIncrement);
            O("ambient-work","J",AmbientWork);
            O("chemical-defect","J",ChemicalDefect);
            O("polarization-defect","J",PolarizationDefect);
            O("pin-defect","J",PinDefect);
            O("method-defect","J",MethodDefect);
            O("charge-residual","C",ChargeResidual);
            O("fast-residual","C",FastResidual);
            O("slow-residual","C",SlowResidual);
            O("thermal-residual","J",ThermalResidual);
            O("residual-work","J",ResidualWork);
            O("closure","J",Closure);
            Observations=new ReadOnlyDictionary<string,AssemblyQuantity>(observations);
        }
    }
}
