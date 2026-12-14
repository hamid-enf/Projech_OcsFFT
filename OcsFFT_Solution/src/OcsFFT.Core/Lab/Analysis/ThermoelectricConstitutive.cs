using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using Enf.OcsFFT.Core.Lab.IntegratedCircuits;

namespace Enf.OcsFFT.Core.Lab.Analysis
{
    public sealed class ThermoelectricConstitutive
    {
        public double Step { get; }
        public double Volts { get; }
        public double BranchAmps { get; }
        public double TerminalAmps { get; }
        public double HotKelvin { get; }
        public double ColdKelvin { get; }
        public double HotReservoir { get; }
        public double ColdReservoir { get; }
        public double SeebeckVolts { get; }
        public double Resistance { get; }
        public double JouleHeat { get; }
        public double LeakHeat { get; }
        public double HotPeltier { get; }
        public double ColdPeltier { get; }
        public double Conduction { get; }
        public double HotAmbient { get; }
        public double ColdAmbient { get; }
        public double ElectricalResidual { get; }
        public double HotResidual { get; }
        public double ColdResidual { get; }
        public double MagneticEnergy { get; }
        public double ElectricEnergy { get; }
        public double FieldIncrement { get; }
        public double FieldDefect { get; }
        public double HotIncrement { get; }
        public double ColdIncrement { get; }
        public double ThermalIncrement => HotIncrement+ColdIncrement;
        public double AmbientWork => Step*(HotAmbient+ColdAmbient);
        public double TerminalWork => Step*Volts*TerminalAmps;
        public double Closure => TerminalWork-FieldIncrement-FieldDefect-ThermalIncrement-AmbientWork;
        public double ResidualIdentity => Closure-Step*(BranchAmps*ElectricalResidual-HotResidual-ColdResidual);
        public double EntropyGeneration { get; }
        public double EntropyIncrement { get; }
        public double EntropyExport { get; }
        public double EntropyMethodDefect { get; }
        public double EntropyClosure => EntropyIncrement+EntropyExport-Step*EntropyGeneration-EntropyMethodDefect;
        public IReadOnlyDictionary<string,AssemblyQuantity> Observations { get; }
        public ThermoelectricConstitutive(ThermoelectricModel m,double step,double volts,double oldVolts,double amps,double oldAmps,double hot,double oldHot,double cold,double oldCold,double chamber)
        {
            if(m==null) throw new ArgumentNullException(nameof(m));
            foreach(double value in new[] {step,volts,oldVolts,amps,oldAmps,hot,oldHot,cold,oldCold,chamber})
                if(!double.IsFinite(value)) throw new ArgumentException("Finite actual thermoelectric interval required.");
            if(step<=0||hot<=0||cold<=0||oldHot<=0||oldCold<=0) throw new ArgumentException("Positive actual step and absolute temperatures required.");
            Step=step;
            Volts=volts;
            BranchAmps=amps;
            HotKelvin=hot;
            ColdKelvin=cold;
            HotReservoir=chamber+m.V("hotAmbientOffset");
            ColdReservoir=chamber+m.V("coldAmbientOffset");
            if(HotReservoir<=0||ColdReservoir<=0) throw new ArgumentException("Positive absolute reservoir temperatures required.");
            Resistance=m.Resistance(hot,cold);
            SeebeckVolts=m.Emf(hot,cold);
            double displacement=m.V("pinFarads")*(volts-oldVolts)/step;
            double leak=volts/m.V("leakOhms");
            TerminalAmps=amps+displacement+leak;
            JouleHeat=Resistance*amps*amps;
            LeakHeat=volts*leak;
            HotPeltier=m.V("seebeck")*hot*amps;
            ColdPeltier=m.V("seebeck")*cold*amps;
            Conduction=m.V("conductance")*(hot-cold);
            HotAmbient=m.V("hotAmbientConductance")*(hot-HotReservoir);
            ColdAmbient=m.V("coldAmbientConductance")*(cold-ColdReservoir);
            HotIncrement=m.V("hotCapacity")*(hot-oldHot);
            ColdIncrement=m.V("coldCapacity")*(cold-oldCold);
            ElectricalResidual=volts-SeebeckVolts-Resistance*amps-m.V("inductance")*(amps-oldAmps)/step;
            HotResidual=HotIncrement/step-HotPeltier-.5*(JouleHeat+LeakHeat)+Conduction+HotAmbient;
            ColdResidual=ColdIncrement/step+ColdPeltier-.5*(JouleHeat+LeakHeat)-Conduction+ColdAmbient;
            MagneticEnergy=.5*m.V("inductance")*amps*amps;
            ElectricEnergy=.5*m.V("pinFarads")*volts*volts;
            FieldIncrement=MagneticEnergy+ElectricEnergy-.5*m.V("inductance")*oldAmps*oldAmps-.5*m.V("pinFarads")*oldVolts*oldVolts;
            FieldDefect=.5*m.V("inductance")*(amps-oldAmps)*(amps-oldAmps)+.5*m.V("pinFarads")*(volts-oldVolts)*(volts-oldVolts);
            double internalEntropy=.5*(JouleHeat+LeakHeat)*(1/hot+1/cold)+Conduction*(1/cold-1/hot);
            double contactEntropy=HotAmbient*(1/HotReservoir-1/hot)+ColdAmbient*(1/ColdReservoir-1/cold);
            EntropyGeneration=internalEntropy+contactEntropy;
            EntropyIncrement=m.V("hotCapacity")*Math.Log(hot/oldHot)+m.V("coldCapacity")*Math.Log(cold/oldCold);
            EntropyExport=step*(HotAmbient/HotReservoir+ColdAmbient/ColdReservoir);
            EntropyMethodDefect=EntropyIncrement-HotIncrement/hot-ColdIncrement/cold;
            var observations=new Dictionary<string,AssemblyQuantity>(StringComparer.Ordinal);
            void O(string key,string unit,double value) => observations.Add(key,new AssemblyQuantity(unit,value));
            O("volts","V",volts);
            O("branch-amps","A",amps);
            O("terminal-amps","A",TerminalAmps);
            O("displacement-amps","A",displacement);
            O("leak-amps","A",leak);
            O("hot-kelvin","K",hot);
            O("cold-kelvin","K",cold);
            O("hot-reservoir","K",HotReservoir);
            O("cold-reservoir","K",ColdReservoir);
            O("seebeck-volts","V",SeebeckVolts);
            O("resistance","ohm",Resistance);
            O("joule-heat","W",JouleHeat);
            O("leak-heat","W",LeakHeat);
            O("hot-peltier","W",HotPeltier);
            O("cold-peltier","W",ColdPeltier);
            O("conduction","W",Conduction);
            O("hot-ambient","W",HotAmbient);
            O("cold-ambient","W",ColdAmbient);
            O("electrical-residual","V",ElectricalResidual);
            O("hot-residual","W",HotResidual);
            O("cold-residual","W",ColdResidual);
            O("field-energy","J",MagneticEnergy+ElectricEnergy);
            O("field-increment","J",FieldIncrement);
            O("field-defect","J",FieldDefect);
            O("hot-increment","J",HotIncrement);
            O("cold-increment","J",ColdIncrement);
            O("ambient-work","J",AmbientWork);
            O("closure","J",Closure);
            O("entropy-generation","W/K",EntropyGeneration);
            O("entropy-increment","J/K",EntropyIncrement);
            O("entropy-export","J/K",EntropyExport);
            O("entropy-method-defect","J/K",EntropyMethodDefect);
            O("entropy-closure","J/K",EntropyClosure);
            Observations=new ReadOnlyDictionary<string,AssemblyQuantity>(observations);
        }
    }
}
