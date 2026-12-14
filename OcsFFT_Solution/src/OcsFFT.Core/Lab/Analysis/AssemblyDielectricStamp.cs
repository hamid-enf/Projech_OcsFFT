using System;
using Enf.OcsFFT.Core.Lab.Domain;

namespace Enf.OcsFFT.Core.Lab.Analysis
{
    internal static class AssemblyDielectricStamp
    {
        public static void Register(AssemblyComponent part,Action<string,string,double,double,double,double,double> add,Func<string,double> initialPin)
        {
            var network=part.Coupled?.Dielectrics;
            if(network==null) return;
            network.RequirePackage(part.Coupled.Package);
            foreach(var path in network.Paths)
            {
                path.RequireVoltage(initialPin(path.PositivePin)-initialPin(path.NegativePin));
                path.RequireTemperature(part.Environment.Before);
                path.RequireTemperature(part.Environment.During);
                if(part.Environment.Timeline!=null)
                    foreach(var edge in part.Environment.Timeline.Edges) path.RequireTemperature(edge.ValueAfter);
                double maximum=path.Value("maximumVolts");
                add(path.PolarizationKey,"V",path.Value("initialPolarizationVolts"),-maximum,maximum,Math.Max(1,maximum*.01),1e-8);
                add(path.TemperatureKey,"K",path.Value("initialKelvin"),path.Value("minimumKelvin"),path.Value("maximumKelvin"),300,1e-7);
            }
        }
        public static void Apply(AssemblyEvaluation evaluation,AssemblyUnknownLayout layout,AssemblyComponent component,AssemblyInterval interval)
        {
            var network=component.Coupled?.Dielectrics;
            if(network==null) return;
            double ambient=component.Environment.At(interval.Midpoint);
            foreach(var path in network.Paths)
            {
                double voltage=evaluation.Voltage(component,path.PositivePin,path.NegativePin);
                double previousVoltage=layout.Pin(interval.Previous,component,path.PositivePin)-layout.Pin(interval.Previous,component,path.NegativePin);
                double polarization=evaluation.State(component,path.PolarizationKey);
                double previousPolarization=layout.State(interval.Previous,component,path.PolarizationKey);
                double kelvin=evaluation.State(component,path.TemperatureKey);
                double previousKelvin=layout.State(interval.Previous,component,path.TemperatureKey);
                if(evaluation.Strict)
                {
                    path.RequireVoltage(voltage);
                    path.RequireVoltage(polarization);
                    path.RequireTemperature(kelvin);
                    path.RequireTemperature(ambient);
                }
                double fast=path.Value("fastCapacitance"),slow=path.Value("relaxationCapacitance");
                double relaxationOhms=path.RelaxationOhms(kelvin);
                double? leakageOhms=path.LeakageOhms(kelvin);
                double relaxationCurrent=(voltage-polarization)/relaxationOhms;
                double leakageCurrent=leakageOhms.HasValue?voltage/leakageOhms.Value:0;
                double fastCurrent=fast*(voltage-previousVoltage)/interval.Step;
                double totalCurrent=fastCurrent+relaxationCurrent+leakageCurrent;
                double relaxationHeat=relaxationCurrent*relaxationCurrent*relaxationOhms;
                double leakageHeat=voltage*leakageCurrent;
                double capacity=path.Value("thermalCapacity");
                double cooling=path.Value("ambientConductance")*(kelvin-ambient);
                double thermalIncrement=capacity*(kelvin-previousKelvin);
                evaluation.Pair(component,path.PositivePin,path.NegativePin,totalCurrent);
                evaluation.Equation(component,path.PolarizationKey,polarization-previousPolarization-interval.Step*relaxationCurrent/slow);
                evaluation.Equation(component,path.TemperatureKey,kelvin-previousKelvin-interval.Step*(relaxationHeat+leakageHeat-cooling)/capacity);
                double fastStored=.5*fast*voltage*voltage;
                double slowStored=.5*slow*polarization*polarization;
                double fastPrevious=.5*fast*previousVoltage*previousVoltage;
                double slowPrevious=.5*slow*previousPolarization*previousPolarization;
                double fastDefect=.5*fast*(voltage-previousVoltage)*(voltage-previousVoltage);
                double slowDefect=.5*slow*(polarization-previousPolarization)*(polarization-previousPolarization);
                double terminalWork=voltage*totalCurrent*interval.Step;
                double resistorWork=(relaxationHeat+leakageHeat)*interval.Step;
                double electricalClosure=terminalWork-(fastStored+slowStored-fastPrevious-slowPrevious)-fastDefect-slowDefect-resistorWork;
                double thermalClosure=resistorWork-thermalIncrement-cooling*interval.Step;
                void O(string key,string unit,double value) => evaluation.Observe(component,"dielectric."+path.Id+"."+key,unit,value);
                O("voltage","V",voltage);
                O("previous-voltage","V",previousVoltage);
                O("polarization","V",polarization);
                O("previous-polarization","V",previousPolarization);
                O("temperature","K",kelvin);
                O("previous-temperature","K",previousKelvin);
                O("ambient","K",ambient);
                O("terminal-current","A",totalCurrent);
                O("fast-current","A",fastCurrent);
                O("relaxation-current","A",relaxationCurrent);
                O("leakage-current","A",leakageCurrent);
                O("leakage-retained","1",leakageOhms.HasValue?1:0);
                O("relaxation-resistance","ohm",relaxationOhms);
                if(leakageOhms.HasValue) O("leakage-resistance","ohm",leakageOhms.Value);
                O("fast-charge","C",fast*voltage);
                O("polarization-charge","C",slow*polarization);
                O("terminal-charge-memory","C",fast*voltage+slow*polarization);
                O("fast-stored","J",fastStored);
                O("polarization-stored","J",slowStored);
                O("stored-before","J",fastPrevious+slowPrevious);
                O("stored-after","J",fastStored+slowStored);
                O("fast-defect","J",fastDefect);
                O("polarization-defect","J",slowDefect);
                O("terminal-work","J",terminalWork);
                O("resistor-work","J",resistorWork);
                O("relaxation-heat","W",relaxationHeat);
                O("leakage-heat","W",leakageHeat);
                O("ambient-heat","W",cooling);
                O("thermal-increment","J",thermalIncrement);
                O("electrical-closure","J",electricalClosure);
                O("thermal-closure","J",thermalClosure);
                O("combined-closure","J",electricalClosure+thermalClosure);
                O("polarization-residual","A",slow*(polarization-previousPolarization)/interval.Step-relaxationCurrent);
                O("thermal-residual","W",thermalIncrement/interval.Step-relaxationHeat-leakageHeat+cooling);
                O("representative-field","V/m",voltage/path.Geometry.Separation);
            }
        }
    }
}
