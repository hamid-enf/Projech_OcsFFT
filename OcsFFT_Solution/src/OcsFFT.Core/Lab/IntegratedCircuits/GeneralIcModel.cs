using System;
using System.Collections.Generic;
using System.Linq;
using Enf.OcsFFT.Core.Lab.Domain;
using static Enf.OcsFFT.Core.Lab.Domain.InstrumentedInputs;

namespace Enf.OcsFFT.Core.Lab.IntegratedCircuits
{
    public enum GeneralIcFunction
    {
        TimerLatch,
        OpenDrainComparator,
        Nand,
        Nor,
        And,
        Or,
        Xor,
        SchmittInverter,
        DFlipFlop,
        ShiftRegister8,
        BilateralSwitch,
        AnalogMux4,
        ParallelAdc8,
        ParallelDac8,
        SpiSram256,
        ExternalRampPwm,
        HBridgeDriver,
        FloatingPowerSwitch,
        PiecewisePowerRectifier
    }
    public sealed class GeneralIcModel
    {
        public const string Law="general-ic-finite-pin-hybrid-thermal-v1";
        public const string Junction="general-ic-junction";
        public string Id => Inputs.Id;
        public GeneralIcFunction Function { get; }
        public InstrumentedInputs Inputs { get; }
        public IReadOnlyList<string> Pins { get; }
        public IReadOnlyList<string> DigitalInputs { get; }
        public IReadOnlyList<string> OutputPins { get; }
        public IReadOnlyList<string> AnalogPins { get; }
        public bool HasPushPull => Function!=GeneralIcFunction.OpenDrainComparator&&!IsAnalog;
        public bool IsAnalog => Function==GeneralIcFunction.BilateralSwitch||Function==GeneralIcFunction.AnalogMux4;
        public static IReadOnlyList<InstrumentedRule> Rules { get; }=Array.AsReadOnly(new[] {
            Rule("minimumSupply","V",.1,100,2,"Lower powered supply support; below this the IC powers off and resets explicit volatile state"),
            Rule("maximumSupply","V",.2,200,15,"Upper actual supply support, not a manufacturer absolute maximum"),
            Rule("inputLowFraction","1",.01,.8,.3,"Relative low logic threshold, independently retained for this macro"),
            Rule("inputHighFraction","1",.02,.99,.7,"Relative high logic threshold; middle band holds last sampled state with an ambiguity witness"),
            Rule("outputHighOhms","ohm",.01,1e8,35,"Finite output source path to actual VDD; not a hidden voltage source"),
            Rule("outputLowOhms","ohm",.01,1e8,25,"Finite output sink path to actual VSS"),
            Rule("offOhms","ohm",1e3,1e15,1e10,"Each disabled output rail path and bilateral off-path resistance"),
            Rule("inputOhms","ohm",1e3,1e15,1e10,"Explicit input-to-VSS leakage resistance"),
            Rule("pinCapacitance","F",0,1e-5,3e-12,"Independent per-nonsupply-pin capacitance to actual VSS"),
            Rule("idleAmps","A",0,1,.001,"Powered idle supply current; power-off input leakage remains explicit"),
            Rule("delayRise","s",1e-10,.1,2e-6,"Inertial requested rising output delay measured from accepted sampled input decision"),
            Rule("delayFall","s",1e-10,.1,1e-6,"Inertial requested falling output delay from accepted sampled decision"),
            Rule("maximumStep","s",1e-10,.01,1e-6,"Explicit maximum accepted sampling interval; not an event-localization or hardware-accuracy certificate"),
            Rule("setupTime","s",0,.1,2e-7,"Setup support for D/serial-data before accepted active clock edge; violation is refused"),
            Rule("holdTime","s",0,.1,2e-7,"Hold support after accepted active edge; represented violations are refused"),
            Rule("minimumClockPeriod","s",1e-10,1,4e-6,"Minimum represented rising-edge separation; not an inferred manufacturer clock rating"),
            Rule("comparatorOffset","V",-1,1,0,"Independent comparator input offset"),
            Rule("comparatorHysteresis","V",0,10,.01,"Independent comparator full hysteresis width"),
            Rule("commonModeLow","V",0,20,0,"Comparator input common-mode lower headroom above VSS"),
            Rule("commonModeHigh","V",0,20,.2,"Comparator upper input headroom below VDD"),
            Rule("controlTopOhms","ohm",1,1e9,5000,"Timer VDD-to-CTRL divider resistor, actual CTRL loading included"),
            Rule("controlBottomOhms","ohm",1,1e9,10000,"Timer CTRL-to-VSS divider equivalent; trigger comparator uses half actual CTRL"),
            Rule("resetFraction","1",.01,.9,.2,"Timer active-low reset threshold relative to actual supply"),
            Rule("dischargeOhms","ohm",.01,1e8,20,"Timer discharge transistor finite on resistance"),
            Rule("switchOhms","ohm",.01,1e8,90,"Independent bilateral analog path on resistance"),
            Rule("switchAlpha","1/K",-.01,.01,.002,"Analog on-resistance temperature slope about explicit reference"),
            Rule("referenceKelvin","K",1,1500,298.15,"Thermal coefficient origin"),
            Rule("thermalCapacity","J/K",1e-9,1e4,.025,"Effective junction thermal capacity, not package-derived"),
            Rule("ambientConductance","W/K",1e-9,1e4,.01,"Explicit junction-to-prescribed-ambient heat path"),
            Rule("minimumKelvin","K",1,1499,200,"Retained thermal support lower bound"),
            Rule("maximumKelvin","K",2,1500,500,"Retained upper support; no damage model"),
            Rule("shutdownKelvin","K",2,1500,430,"Accepted endpoint thermal disable threshold"),
            Rule("restartKelvin","K",1,1499,400,"Accepted endpoint thermal restart threshold"),
            Rule("initialKelvin","K",1,1500,298.15,"Explicit initial effective junction temperature"),
            Rule("maximumPinAmps","A",1e-6,100,.2,"Actual accepted pin-current magnitude support, including displacement"),
            Rule("initialOutputWord","1",0,255,0,"Explicit initial volatile logical output word; not a manufacturer power-up guarantee"),
            Rule("initialShiftWord","1",0,255,0,"Explicit initial shift-bank contents, independent of output latch")
        });
        public GeneralIcModel(string id,GeneralIcFunction function,IEnumerable<ParameterSpec> values)
        {
            IcGuard.Enum(function);
            Inputs=new InstrumentedInputs(id,RulesFor(function),values);
            Function=function;
            PeripheralIcDefinition.Validate(this);
            foreach(var p in Inputs.Export())
            {
                RetainedPhysicalScalar.Exact(p);
                if(p.Provenance.Reference.Length>3000||p.Provenance.PageOrFigure.Length>500||p.Provenance.Revision.Length>500) throw new ArgumentException("Bounded original general IC coefficient attribution required.");
            }
            if(V("minimumSupply")>=V("maximumSupply")||V("inputLowFraction")>=V("inputHighFraction")) throw new ArgumentException("Ordered actual supply and independent logic thresholds required.");
            if(V("minimumKelvin")>=V("restartKelvin")||V("restartKelvin")>=V("shutdownKelvin")||V("shutdownKelvin")>=V("maximumKelvin")) throw new ArgumentException("Thermal hysteresis must lie strictly inside temperature support.");
            RequireKelvin(V("initialKelvin"));
            if(function==GeneralIcFunction.OpenDrainComparator&&V("commonModeLow")+V("commonModeHigh")>V("minimumSupply")) throw new ArgumentException("Comparator common-mode headroom must leave a nonempty input interval at every supported powered supply.");
            foreach(double value in new[] {V("initialOutputWord"),V("initialShiftWord")}) if(value!=Math.Truncate(value)) throw new ArgumentException("Explicit integral initial digital words required.");
            if(function!=GeneralIcFunction.ShiftRegister8&&!PeripheralIcDefinition.IsPeripheral(function)&&V("initialOutputWord")>1) throw new ArgumentException("Only the explicitly eight-bit register has a multi-bit output state.");
            foreach(double kelvin in new[] {V("minimumKelvin"),V("maximumKelvin")})
                if(1+V("switchAlpha")*(kelvin-V("referenceKelvin"))<=0) throw new ArgumentException("Analog channel R(T) must stay strictly positive throughout thermal support.");
            var inputs=new List<string>();
            var outputs=new List<string>();
            var analog=new List<string>();
            switch(function)
            {
                case GeneralIcFunction.FloatingPowerSwitch:
                case GeneralIcFunction.PiecewisePowerRectifier:
                case GeneralIcFunction.ParallelAdc8:
                case GeneralIcFunction.ParallelDac8:
                case GeneralIcFunction.SpiSram256:
                case GeneralIcFunction.ExternalRampPwm:
                case GeneralIcFunction.HBridgeDriver:
                    PeripheralIcDefinition.Pins(function,inputs,outputs,analog);
                    break;
                case GeneralIcFunction.TimerLatch:
                    analog.AddRange(new[] {"TRIG","THRESH","RESET","CTRL","DISCH"});
                    outputs.Add("OUT");
                    break;
                case GeneralIcFunction.OpenDrainComparator:
                    analog.AddRange(new[] {"INP","INN"});
                    outputs.Add("OUT");
                    break;
                case GeneralIcFunction.DFlipFlop:
                    inputs.AddRange(new[] {"D","CLK","RESETN","SETN"});
                    outputs.AddRange(new[] {"Q","QN"});
                    break;
                case GeneralIcFunction.ShiftRegister8:
                    inputs.AddRange(new[] {"SER","SCLK","RCLK","CLEARN","OEN"});
                    outputs.AddRange(Enumerable.Range(0,8).Select(i=>"Q"+i));
                    outputs.Add("SEROUT");
                    break;
                case GeneralIcFunction.BilateralSwitch:
                    inputs.Add("EN");
                    analog.AddRange(new[] {"A","B"});
                    break;
                case GeneralIcFunction.AnalogMux4:
                    inputs.AddRange(new[] {"A0","A1","EN"});
                    analog.Add("COM");
                    analog.AddRange(Enumerable.Range(0,4).Select(i=>"X"+i));
                    break;
                case GeneralIcFunction.SchmittInverter:
                    inputs.Add("A");
                    outputs.Add("OUT");
                    break;
                default:
                    inputs.AddRange(new[] {"A","B"});
                    outputs.Add("OUT");
                    break;
            }
            DigitalInputs=Array.AsReadOnly(inputs.ToArray());
            OutputPins=Array.AsReadOnly(outputs.ToArray());
            AnalogPins=Array.AsReadOnly(analog.ToArray());
            Pins=Array.AsReadOnly(new[] {"VDD","VSS"}.Concat(inputs).Concat(analog).Concat(outputs).ToArray());
        }
        public IReadOnlyList<InstrumentedRule> EffectiveRules => Inputs.Rules;
        public static IReadOnlyList<InstrumentedRule> RulesFor(GeneralIcFunction function)
            => PeripheralIcDefinition.IsPeripheral(function)?Array.AsReadOnly(Rules.Concat(PeripheralIcDefinition.Rules(function)).ToArray()):Rules;
        public double V(string key) => Inputs[key];
        public double SwitchResistance(double kelvin) => V("switchOhms")*(1+V("switchAlpha")*(kelvin-V("referenceKelvin")));
        public void RequireKelvin(double value) => Range(value,V("minimumKelvin"),V("maximumKelvin"),"Actual general IC junction/ambient support");
        public void RequirePin(string pin,double relative,double supply)
        {
            if(PowerTransferDefinition.IsPowerTerminal(Function,pin))
            {
                Range(relative,-V("powerTerminalVolts"),V("powerTerminalVolts"),"Explicit power terminal relative-to-control-reference support; not an insulation rating");
                return;
            }
            RequirePin(relative,supply);
        }
        public void RequirePin(double relative,double supply)
        {
            Range(relative,0,Math.Max(supply,0),"Actual general IC pin envelope; no ESD diode, below-ground or above-supply protection is fabricated");
        }
        public bool Gate(bool a,bool b)
        {
            return Function switch {
                GeneralIcFunction.Nand=>!(a&&b),
                GeneralIcFunction.Nor=>!(a||b),
                GeneralIcFunction.And=>a&&b,
                GeneralIcFunction.Or=>a||b,
                GeneralIcFunction.Xor=>a^b,
                GeneralIcFunction.SchmittInverter=>!a,
                _=>throw new ArgumentException("An explicit combinational gate function is required.")
            };
        }
        public GeneralIcModel With(string key,double value,Provenance evidence)
        {
            var rule=EffectiveRules.SingleOrDefault(r=>r.Key==key)??throw new ArgumentException("Existing general IC coefficient required.");
            if(evidence?.Source!=SourceKind.UserDefined||string.IsNullOrWhiteSpace(evidence.Reference)) throw new ArgumentException("A changed educational coefficient needs new explicit UserDefined evidence.");
            return new GeneralIcModel(Id,Function,Inputs.Export().Select(p=>p.Name==key?ParameterSpec.Exact(key,rule.Unit,value,evidence):p));
        }
        public static GeneralIcModel Educational(GeneralIcFunction function)
        {
            var evidence=new Provenance(SourceKind.UserDefined,"Explicit educational "+function+" finite-pin hybrid/thermal model; NOT NE555/LM393/74HC/CD4000 or any manufacturer-numbered pinout/profile");
            return new GeneralIcModel("general-ic."+function.ToString().ToLowerInvariant(),function,RulesFor(function).Select(r=>ParameterSpec.Exact(r.Key,r.Unit,r.EducationalValue,evidence)));
        }
        public string Describe()
        {
            return (PeripheralIcDefinition.IsPeripheral(Function)?PeripheralIcDefinition.Scope(Function)+" ":"")+"Independent "+Function+" educational pin model. All supply, input/output leakage, pin C and output rail-path currents are actual common-network branches. Timing decisions use only accepted endpoints and declared inertial delays; future scheduled events are included in the common time grid. Digital gray-band inputs retain prior sampled state and carry an ambiguity witness; no analog metastability/noise resolution is fabricated. Setup/hold/clock support checks concern represented endpoints, not hidden crossings. Thermal state receives branch resistor/idle heat; pin-capacitor storage and BE defects are separate. No manufacturer PN, ESD/back-power protection, calibrated propagation/noise, package pinout, hidden RC timer oscillator or manufacturer power-up guarantee is asserted.";
        }
    }
}
