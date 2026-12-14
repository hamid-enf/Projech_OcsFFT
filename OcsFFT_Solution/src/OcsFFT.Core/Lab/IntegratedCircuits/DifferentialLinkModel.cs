using System;
using System.Collections.Generic;
using System.Linq;
using Enf.OcsFFT.Core.Lab.Domain;
using static Enf.OcsFFT.Core.Lab.Domain.InstrumentedInputs;

namespace Enf.OcsFFT.Core.Lab.IntegratedCircuits
{
    public sealed class DifferentialLinkModel
    {
        public const string Law="finite-differential-shared-bus-driver-receiver-thermal-v1";
        public const string Drive="differential-link-drive";
        public const string Temperature="differential-link-junction";
        public string Id => Inputs.Id;
        public InstrumentedInputs Inputs { get; }
        public static IReadOnlyList<string> Pins { get; }=Array.AsReadOnly(new[] {"VDD","VSS","D","DE","REN","A","B","RO"});
        public static IReadOnlyList<InstrumentedRule> Rules { get; }=Array.AsReadOnly(new[] {
            Rule("maximumSupply","V",1,100,12,"Actual positive supply support; no reverse supply or hardware rating implied"),
            Rule("powerOn","V",.2,50,2.7,"Accepted endpoint rising supply enable threshold"),
            Rule("powerOff","V",.1,49,2.4,"Accepted endpoint lower brownout threshold"),
            Rule("logicHigh","1",.1,.99,.7,"D/DE/REN rising threshold relative to actual VDD"),
            Rule("logicLow","1",.01,.9,.3,"D/DE/REN falling threshold; gray region holds prior sampled state"),
            Rule("driverOhms","ohm",.01,1e5,12,"Active differential rail-path resistance at reference temperature"),
            Rule("offOhms","ohm",1e3,1e15,1e10,"Every disabled driver/receiver rail path remains finite"),
            Rule("driverAlpha","1/K",-.001,.01,.003,"Independent effective active driver resistance temperature slope"),
            Rule("receiverHighOhms","ohm",.01,1e6,50,"Actual RO-to-VDD enabled high resistance"),
            Rule("receiverLowOhms","ohm",.01,1e6,35,"Actual RO-to-VSS enabled low resistance"),
            Rule("driverTau","s",1e-10,.1,1e-6,"First-order differential conduction-weight state time constant"),
            Rule("driverSlew","1/s",1,1e11,2e6,"Maximum magnitude rate of differential conduction weight, not forced bus dV/dt"),
            Rule("initialDrive","1",-1,1,0,"Explicit initial internal conduction weight; no initial terminal power receipt"),
            Rule("receiverOffset","V",-5,5,0,"Actual differential receiver input offset; not external bus bias"),
            Rule("receiverHysteresis","V",1e-6,5,.08,"Full differential receiver Schmitt band; indeterminate band holds prior receiver state"),
            Rule("receiverRise","s",1e-10,.1,1e-6,"Inertial accepted receiver rising decision delay"),
            Rule("receiverFall","s",1e-10,.1,.7e-6,"Inertial accepted receiver falling decision delay"),
            Rule("initialReceiver","1",0,1,0,"Explicit volatile receiver output initialization bit, not hardware power-up guarantee"),
            Rule("busInputOhms","ohm",1,1e15,96000,"Each actual A/B receiver input resistance to local VSS"),
            Rule("differentialOhms","ohm",1,1e15,1e6,"Actual A-to-B receiver differential resistance"),
            Rule("logicInputOhms","ohm",1e3,1e15,1e9,"Actual D/DE/REN leakage to VSS"),
            Rule("pinFarads","F",0,1e-6,4e-12,"Each nonsupply terminal storage C to actual VSS"),
            Rule("busDifferentialFarads","F",0,1e-6,3e-12,"Additional actual A-to-B differential input storage C"),
            Rule("idleAmps","A",0,1,.001,"Powered non-shutdown bias current supplied by actual VDD"),
            Rule("supplyLeakOhms","ohm",1e3,1e15,1e9,"Always present finite VDD-to-VSS leakage resistance"),
            Rule("thermalCapacity","J/K",1e-6,100,.04,"Independent effective junction heat capacity"),
            Rule("ambientConductance","W/K",0,100,.015,"Independent junction to prescribed ambient conductance"),
            Rule("referenceKelvin","K",100,1000,298.15,"Driver resistance temperature origin"),
            Rule("initialKelvin","K",100,1000,298.15,"Explicit junction initial state; not solved thermal equilibrium"),
            Rule("minimumKelvin","K",100,999,200,"Lower constitutive temperature support"),
            Rule("maximumKelvin","K",101,1000,500,"Upper constitutive support; no irreversible damage law"),
            Rule("shutdownKelvin","K",102,999,420,"Accepted endpoint thermal disable threshold"),
            Rule("restartKelvin","K",101,998,390,"Accepted endpoint lower thermal restart threshold"),
            Rule("commonModeLow","V",-100,0,-7,"Enabled receiver actual (A+B)/2 minimum relative to local VSS; not a standard compliance guarantee"),
            Rule("commonModeHigh","V",.1,200,12,"Enabled receiver common-mode upper support"),
            Rule("terminalMagnitude","V",1,500,40,"Signed nonsupply terminal support relative to actual VSS; no clamps inferred"),
            Rule("maximumPinAmps","A",.001,100,3,"Actual pin-current support; NOT current limiting or short-circuit protection"),
            Rule("maximumStep","s",1e-10,.01,2e-7,"Maximum accepted shared observation/constitutive interval")
        });
        public DifferentialLinkModel(string id,IEnumerable<ParameterSpec> values)
        {
            Inputs=new InstrumentedInputs(id,Rules,values);
            foreach(var value in Inputs.Export()) RequireExact(value);
            if(V("powerOff")>=V("powerOn")||V("powerOn")>=V("maximumSupply")) throw new ArgumentException("Ordered actual link power hysteresis required.");
            if(V("logicLow")>=V("logicHigh")) throw new ArgumentException("Ordered actual digital input thresholds required.");
            if(V("offOhms")<=Math.Max(V("driverOhms"),Math.Max(V("receiverHighOhms"),V("receiverLowOhms")))) throw new ArgumentException("Disabled paths must exceed active link path resistance.");
            if(V("minimumKelvin")>=V("restartKelvin")||V("restartKelvin")>=V("shutdownKelvin")||V("shutdownKelvin")>=V("maximumKelvin")) throw new ArgumentException("Ordered independent thermal hysteresis strictly inside support required.");
            if(V("initialReceiver")!=Math.Truncate(V("initialReceiver"))) throw new ArgumentException("Explicit receiver initialization is a bit, not an analog output code.");
            if(V("commonModeHigh")<=V("commonModeLow")) throw new ArgumentException("Ordered receiver common-mode support required.");
            if(V("maximumStep")>V("driverTau")) throw new ArgumentException("Link step cap must resolve its declared driver weight time constant.");
            RequireKelvin(V("initialKelvin"));
            foreach(double kelvin in new[] {V("minimumKelvin"),V("maximumKelvin")})
                if(DriverResistance(kelvin)<=0) throw new ArgumentException("Active link resistance must remain positive throughout thermal support.");
        }
        public double V(string key) => Inputs[key];
        public double DriverResistance(double kelvin) => V("driverOhms")*(1+V("driverAlpha")*(kelvin-V("referenceKelvin")));
        public double WeightRate(double target,double state) => Math.Clamp((target-state)/V("driverTau"),-V("driverSlew"),V("driverSlew"));
        public bool ReceiverDecision(double differential,bool previous)
        {
            double actual=differential+V("receiverOffset"),half=V("receiverHysteresis")*.5;
            if(actual>=half) return true;
            if(actual<=-half) return false;
            return previous;
        }
        public bool Logic(double voltage,double supply,bool previous,out bool gray)
        {
            gray=false;
            if(supply<=0) return false;
            if(voltage<=V("logicLow")*supply) return false;
            if(voltage>=V("logicHigh")*supply) return true;
            gray=true;
            return previous;
        }
        public void RequireKelvin(double kelvin) => Range(kelvin,V("minimumKelvin"),V("maximumKelvin"),"Actual differential link thermal support");
        public void RequirePins(Func<string,double> relative)
        {
            Range(relative("VDD"),0,V("maximumSupply"),"Actual positive differential link supply");
            foreach(string pin in Pins.Where(p=>p!="VDD"&&p!="VSS"))
                Range(relative(pin),-V("terminalMagnitude"),V("terminalMagnitude"),"Actual link "+pin+" voltage, no input protection invented");
        }
        public DifferentialLinkModel With(string key,double selected,Provenance evidence)
        {
            RequireUser(evidence);
            var rule=Rules.SingleOrDefault(r=>r.Key==key)??throw new ArgumentException("Existing independent differential link coefficient required.");
            return new DifferentialLinkModel(Id,Inputs.Export().Select(p=>p.Name==key?ParameterSpec.Exact(key,rule.Unit,selected,evidence):p));
        }
        public static void RequireExact(ParameterSpec value)
        {
            RetainedPhysicalScalar.Exact(value);
            if(value.Validity!=null||value.FrequencyValidity!=null) throw new ArgumentException("Link law-level support cannot silently discard scalar validity domains.");
        }
        public static void RequireUser(Provenance evidence)
        {
            if(evidence?.Source!=SourceKind.UserDefined||string.IsNullOrWhiteSpace(evidence.Reference))
                throw new ArgumentException("Explicit user attribution required for independent educational differential link assumptions.");
        }
        public static DifferentialLinkModel Educational()
        {
            var evidence=new Provenance(SourceKind.UserDefined,"Independent educational half-duplex differential link with finite rail paths; not a commercial transceiver PN, certified RS485/CAN interface or manufacturer timing/ESD profile");
            return new DifferentialLinkModel("educational.differential.shared-bus-link",Rules.Select(r=>ParameterSpec.Exact(r.Key,r.Unit,r.EducationalValue,evidence)));
        }
        public string Describe()
        {
            return "Actual eight-pin differential transceiver. D/DE/active-low REN are sampled from real finite sources. Internal slew-limited conduction weight changes complementary finite A/B rail conductances; it does NOT force bus voltage or bus slew. Both rail paths can conduct during crossover, so crossover and contention heat are explicit positive resistor work from actual rails. External termination/bias/cable R/L/C stay independent graph components. Receiver senses actual A-B with offset/hysteresis, inertial delay and enabled common-mode support; no open-wire/failsafe decision is inferred from a small differential voltage. RO is a finite actual rail output and high impedance means finite leakage, not an ideal disconnection. Positive supply hysteresis and junction shutdown are sampled endpoint decisions. No transistor/ESD/body-diode/backpower/short-circuit protection, protocol framing/arbitration, distributed transmission line, isolation or manufacturer qualification is claimed.";
        }
    }
}
