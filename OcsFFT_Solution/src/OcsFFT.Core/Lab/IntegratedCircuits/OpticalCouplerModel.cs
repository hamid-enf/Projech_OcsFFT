using System;
using System.Collections.Generic;
using System.Linq;
using Enf.OcsFFT.Core.Lab.Domain;
using static Enf.OcsFFT.Core.Lab.Domain.InstrumentedInputs;

namespace Enf.OcsFFT.Core.Lab.IntegratedCircuits
{
    public sealed class OpticalCouplerModel
    {
        public const string Law="two-die-finite-optical-energy-photoconductor-v1";
        public const string Current="optical-led-conduction";
        public const string PhotonEnergy="optical-reservoir";
        public const string LedKelvin="optical-led-temperature";
        public const string DetectorKelvin="optical-detector-temperature";
        public string Id => Inputs.Id;
        public InstrumentedInputs Inputs { get; }
        public static IReadOnlyList<string> Pins { get; }=Array.AsReadOnly(new[] {"A","K","C","E"});
        public static IReadOnlyList<InstrumentedRule> Rules { get; }=Array.AsReadOnly(new[] {
            Rule("saturationAmps","A",1e-25,1e-6,1e-18,"Independent LED saturation current at reference temperature; not a measured commercial LED fit"),
            Rule("ideality","1",1,5,2,"Independent effective LED exponential ideality"),
            Rule("referenceKelvin","K",100,1000,298.15,"Reference origin for temperature-dependent LED saturation current and output dark path"),
            Rule("activationKelvin","K",0,50000,6000,"Effective activation-temperature coefficient in saturation-current law"),
            Rule("ledSeriesOhms","ohm",.001,1e5,12,"Actual internal finite LED series resistance; terminal voltage is not diode junction voltage"),
            Rule("ledShuntOhms","ohm",1,1e15,1e10,"Actual LED junction parallel leakage; no reverse breakdown or ESD clamp inferred"),
            Rule("ledFarads","F",0,1e-3,20e-12,"Independent LED terminal pair field storage; not calibrated diffusion/recombination charge"),
            Rule("radiantFraction","1",0,1,.2,"Fraction of positive forward diode junction work emitted into explicit optical reservoir"),
            Rule("opticalSeconds","s",1e-10,1,2e-6,"Optical reservoir residence time; explicit first-order energy transport, not literal photon flight distance"),
            Rule("absorbedFraction","1",0,1,.65,"Fraction of reservoir drain absorbed in detector; remaining drain escapes as optical energy"),
            Rule("photoMaximumSiemens","S",0,10,.02,"Maximum added photoconductance; bounded smooth conductance law, not current limiting"),
            Rule("photoScaleWatts","W",1e-12,10,2e-4,"Absorbed optical power scale in smooth saturating photoconductance law"),
            Rule("darkOhms","ohm",1,1e15,1e9,"Actual detector dark resistance at reference temperature"),
            Rule("darkAlpha","1/K",-.001,.01,.002,"Independent positive-resistance dark-path temperature slope"),
            Rule("outputFarads","F",0,1e-3,10e-12,"Actual detector C-to-E terminal field storage"),
            Rule("isolationOhms","ohm",1e6,1e16,1e14,"Each of four A/K-to-C/E finite insulation leakage paths; not ideal galvanic isolation"),
            Rule("isolationFarads","F",0,1e-6,.15e-12,"Each of four actual cross-barrier field capacitances; no barrier withstand rating"),
            Rule("ledThermalCapacity","J/K",1e-7,100,.015,"Independent LED die sensible heat capacity"),
            Rule("detectorThermalCapacity","J/K",1e-7,100,.02,"Independent detector die sensible heat capacity"),
            Rule("ledAmbientConductance","W/K",0,100,.008,"LED die to prescribed shared chamber ambient path"),
            Rule("detectorAmbientConductance","W/K",0,100,.01,"Detector die to prescribed shared chamber ambient path"),
            Rule("interdieConductance","W/K",0,100,.002,"Actual bidirectional die-to-die thermal path; no electrical connection implied"),
            Rule("initialCurrent","A",-.1,1,0,"Explicit algebraic LED-current initial guess, not magnetic state or stored energy"),
            Rule("initialOpticalJoules","J",0,1,0,"Explicit initial optical reservoir energy; not silently attributed to source work"),
            Rule("initialLedKelvin","K",100,1000,298.15,"Independent explicit LED temperature initial condition"),
            Rule("initialDetectorKelvin","K",100,1000,298.15,"Independent detector temperature initial condition"),
            Rule("minimumKelvin","K",100,999,200,"Lower support for both independent die temperatures"),
            Rule("maximumKelvin","K",101,1000,500,"Upper support; no damage or thermal shutdown invented"),
            Rule("maximumCurrent","A",1e-5,10,.2,"Magnitude support for actual LED conduction/current equation, not a clamp"),
            Rule("maximumOpticalJoules","J",1e-12,10,.001,"Explicit optical reservoir support"),
            Rule("maximumJunctionVolts","V",.1,10,3,"Forward LED junction support; large exponential continuation is numerical only"),
            Rule("minimumJunctionVolts","V",-100,-.01,-3,"Reverse LED support without avalanche or destructive behavior"),
            Rule("maximumLedVolts","V",.1,100,10,"Magnitude support of actual A-to-K terminal voltage"),
            Rule("maximumOutputVolts","V",.1,1000,60,"Signed C-to-E photoconductor support; detector is bilateral, not a phototransistor"),
            Rule("maximumBarrierVolts","V",1,10000,200,"Magnitude support for each actual cross-barrier terminal pair; not insulation qualification"),
            Rule("maximumPinAmps","A",1e-4,100,2,"Actual total terminal conduction/displacement current support; no short-circuit protection"),
            Rule("maximumStep","s",1e-10,.01,2e-7,"Common integration interval cap for optical and thermal state support")
        });
        public OpticalCouplerModel(string id,IEnumerable<ParameterSpec> values)
        {
            Inputs=new InstrumentedInputs(id,Rules,values);
            foreach(var value in Inputs.Export()) DifferentialLinkModel.RequireExact(value);
            if(V("minimumKelvin")>=V("maximumKelvin")) throw new ArgumentException("Ordered optical-coupler temperature support required.");
            if(V("initialOpticalJoules")>V("maximumOpticalJoules")) throw new ArgumentException("Explicit initial optical energy exceeds support.");
            if(Math.Abs(V("initialCurrent"))>V("maximumCurrent")) throw new ArgumentException("Explicit algebraic current initial guess outside support.");
            if(V("maximumStep")>V("opticalSeconds")) throw new ArgumentException("Shared step cap must resolve the explicit optical reservoir time constant.");
            RequireKelvin(V("initialLedKelvin"));
            RequireKelvin(V("initialDetectorKelvin"));
            foreach(double kelvin in new[] {V("minimumKelvin"),V("maximumKelvin")})
            {
                if(DarkResistance(kelvin)<=0) throw new ArgumentException("Detector dark resistance must remain positive throughout support.");
                if(!double.IsFinite(SaturationCurrent(kelvin))) throw new ArgumentException("Finite saturation-current thermal law required throughout support.");
            }
        }
        public double V(string key) => Inputs[key];
        public double ThermalVolts(double kelvin) => 8.617333262145e-5*kelvin*V("ideality");
        public double SaturationCurrent(double kelvin)
            => V("saturationAmps")*Math.Pow(kelvin/V("referenceKelvin"),3)*Math.Exp(V("activationKelvin")*(1/V("referenceKelvin")-1/kelvin));
        public static double ContinuedExp(double x)
        {
            if(x<=40) return Math.Exp(x);
            double d=x-40;
            return Math.Exp(40)*(1+d+.5*d*d);
        }
        public double SemiconductorCurrent(double junctionVolts,double kelvin)
            => SaturationCurrent(kelvin)*(ContinuedExp(junctionVolts/ThermalVolts(kelvin))-1);
        public double JunctionCurrent(double junctionVolts,double kelvin)
            => SemiconductorCurrent(junctionVolts,kelvin)+junctionVolts/V("ledShuntOhms");
        public double EmittedWatts(double junctionVolts,double kelvin)
            => junctionVolts>0?V("radiantFraction")*junctionVolts*Math.Max(0,SemiconductorCurrent(junctionVolts,kelvin)):0;
        public double AbsorbedWatts(double joules) => V("absorbedFraction")*joules/V("opticalSeconds");
        public double EscapedWatts(double joules) => (1-V("absorbedFraction"))*joules/V("opticalSeconds");
        public double DarkResistance(double kelvin) => V("darkOhms")*(1+V("darkAlpha")*(kelvin-V("referenceKelvin")));
        public double PhotoSiemens(double absorbedWatts) => V("photoMaximumSiemens")*Math.Tanh(absorbedWatts/V("photoScaleWatts"));
        public double OutputSiemens(double joules,double kelvin) => 1/DarkResistance(kelvin)+PhotoSiemens(AbsorbedWatts(joules));
        public void RequireKelvin(double kelvin) => Range(kelvin,V("minimumKelvin"),V("maximumKelvin"),"Actual optical-coupler die/chamber temperature");
        public void RequireVoltages(Func<string,string,double> voltage)
        {
            Range(voltage("A","K"),-V("maximumLedVolts"),V("maximumLedVolts"),"Actual LED terminal voltage support");
            Range(voltage("C","E"),-V("maximumOutputVolts"),V("maximumOutputVolts"),"Actual bilateral photoconductor voltage support");
            foreach(string left in new[] {"A","K"})
                foreach(string right in new[] {"C","E"})
                    Range(voltage(left,right),-V("maximumBarrierVolts"),V("maximumBarrierVolts"),"Actual barrier terminal voltage; no rating inferred");
        }
        public OpticalCouplerModel With(string key,double selected,Provenance evidence)
        {
            DifferentialLinkModel.RequireUser(evidence);
            var rule=Rules.SingleOrDefault(r=>r.Key==key)??throw new ArgumentException("Existing independent optical-coupler coefficient required.");
            return new OpticalCouplerModel(Id,Inputs.Export().Select(p=>p.Name==key?ParameterSpec.Exact(key,rule.Unit,selected,evidence):p));
        }
        public static OpticalCouplerModel Educational()
        {
            var evidence=new Provenance(SourceKind.UserDefined,"Independent educational LED-optical-reservoir-photoconductor model, not a commercial phototransistor optocoupler, certified isolator or measured CTR profile");
            return new OpticalCouplerModel("educational.two-die.optical-coupler",Rules.Select(r=>ParameterSpec.Exact(r.Key,r.Unit,r.EducationalValue,evidence)));
        }
        public string Describe()
        {
            return "Independent A/K LED junction with actual series R and terminal C emits a bounded fraction of positive forward junction work into an explicit joule-valued optical reservoir. Reservoir drain splits into absorbed detector power and escaped light. Absorbed power controls a bilateral finite C/E photoconductor and enters detector heat; output power comes from its actual external circuit. LED and detector have independent thermal storage, ambient export and bidirectional interdie heat transfer. Four explicit cross-barrier leakage/C paths retain displacement/current work and split leakage heat between dies. No hidden output source, arbitrary bit, CTR gain, reverse avalanche, phototransistor saturation, quantum efficiency/noise, spectral response, ESD/backpower, thermal shutdown, insulation rating, propagation-distance calibration or manufacturer qualification is claimed. Initial optical energy is explicit inventory, not generated supply energy. Exponential continuation above normalized junction voltage 40 aids numerical trials only; accepted points outside it are refused.";
        }
    }
}
