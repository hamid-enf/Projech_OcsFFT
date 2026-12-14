using System;
using System.Collections.Generic;
using System.Linq;
using Enf.OcsFFT.Core.Lab.Domain;
using static Enf.OcsFFT.Core.Lab.Domain.InstrumentedInputs;

namespace Enf.OcsFFT.Core.Lab.IntegratedCircuits
{
    public enum FunctionalCircuitKind
    {
        TimerAstable,
        TimerTriggered,
        ComparatorSchmitt,
        ComparatorWindow,
        ComparatorRelaxation,
        LogicRing,
        MultiplexerHold,
        AdcDacLoop,
        AudioAcCoupled,
        AdjustableReference
    }
    public sealed class FunctionalCircuitDesign
    {
        public const string Law="independent-external-functional-circuits-v1";
        public string Id => Inputs.Id;
        public FunctionalCircuitKind Kind { get; }
        public InstrumentedInputs Inputs { get; }
        public static IReadOnlyList<InstrumentedRule> Rules { get; }=Array.AsReadOnly(new[] {
            Rule("supplyVolts","V",5,12,5,"Actual finite positive common supply setpoint, not a forced IC pin potential"),
            Rule("supplyOhms","ohm",.01,100,1,"Actual source internal resistance, including load-dependent supply droop"),
            Rule("maximumStep","s",1e-8,2e-6,2e-7,"Maximum shared accepted interval; events also split the common grid"),
            Rule("duration","s",1e-4,.02,.001,"Actual finite experiment duration; not a settling guarantee"),
            Rule("signalLowFraction","1",.05,.45,.2,"Finite source low level relative to nominal supply"),
            Rule("signalHighFraction","1",.55,.95,.8,"Finite source high level relative to nominal supply"),
            Rule("sourceOhms","ohm",1,1e6,100,"Actual input signal source resistance"),
            Rule("signalCycles","1",1,16,4,"Integral actual input cycles over the retained experiment"),
            Rule("sweepSteps","1",8,64,16,"Integral explicit triangle staircase levels per period for actual window-comparator sweep"),
            Rule("signalDuty","1",.1,.9,.5,"Actual source pulse duty; not requested output duty"),
            Rule("loadOhms","ohm",100,1e8,10000,"Independent output resistive load"),
            Rule("outputFarads","F",1e-12,1e-5,100e-12,"Independent output-to-return capacitive load"),
            Rule("pullupOhms","ohm",100,1e7,4700,"Actual external pullup for open-drain comparator outputs"),
            Rule("timingTopOhms","ohm",100,1e7,4700,"External supply-to-discharge timer resistor"),
            Rule("timingBottomOhms","ohm",100,1e7,10000,"External discharge-to-timing resistor or relaxation feedback resistor"),
            Rule("timingFarads","F",1e-12,1e-3,1e-9,"Actual timing capacitor; no hidden ideal oscillator"),
            Rule("controlFarads","F",1e-12,1e-4,1e-9,"Timer control-pin bypass capacitor"),
            Rule("thresholdLowFraction","1",.1,.45,.3,"Actual lower reference source fraction of nominal supply"),
            Rule("thresholdHighFraction","1",.55,.9,.7,"Actual upper reference source fraction"),
            Rule("thresholdOhms","ohm",1,1e7,10000,"Finite reference source impedance; feedback and input leakage can shift reference node"),
            Rule("positiveFeedbackOhms","ohm",100,1e9,100000,"Actual comparator output-to-noninverting input resistor"),
            Rule("filterOhms","ohm",100,1e7,10000,"Actual low-pass or sample path external resistor"),
            Rule("holdFarads","F",1e-12,1e-3,1e-9,"External mux hold/filter capacitor, distinct from internal pin capacitance"),
            Rule("holdLeakOhms","ohm",1000,1e12,1e7,"Actual external hold leakage resistance; no ideal infinite retention"),
            Rule("feedbackOhms","ohm",100,1e7,47000,"Audio feedback resistor or adjustable reference lower resistor"),
            Rule("gainOhms","ohm",100,1e7,10000,"Audio gain-to-bias resistor or adjustable reference upper resistor"),
            Rule("couplingFarads","F",1e-12,.01,1e-7,"Actual AC input coupling capacitor"),
            Rule("biasOhms","ohm",100,1e8,47000,"Actual two-resistor midrail bias divider, not ideal virtual ground"),
            Rule("biasFarads","F",1e-12,.01,1e-6,"Actual bypass reservoir on audio midrail divider"),
            Rule("audioAmplitudeFraction","1",.001,.2,.03,"Signal source amplitude fraction about supply midpoint"),
            Rule("audioSteps","1",8,64,16,"Explicit staircase levels per sinusoidal input period; not a continuous generator"),
            Rule("resetFraction","1",.6,.98,.9,"Actual active-low reset assertion fraction near end of experiment"),
            Rule("initialKelvin","K",250,375,298.15,"Explicit junction/ambient initial assumption; not a solved thermal equilibrium"),
            Rule("bodyLength","m",.008,.04,.018,"Independent explanatory body length, not manufacturer geometry"),
            Rule("bodyWidth","m",.004,.025,.009,"Independent explanatory body width"),
            Rule("bodyHeight","m",.001,.01,.0035,"Independent explanatory body height"),
            Rule("leadReach","m",.001,.015,.004,"Actual exposed lateral lead reach on both sides"),
            Rule("leadRadius","m",.00005,.0005,.0002,"Independent lead cross-section radius used in the physical package"),
            Rule("unitPitch","m",.035,.15,.065,"Centre-to-centre placement pitch for independent IC bodies"),
            Rule("gateDelay","s",1e-8,1e-4,1e-6,"Explicit educational inertial rise/fall delay for newly constructed general ICs"),
            Rule("pinFarads","F",0,1e-8,3e-12,"Independent internal nonsupply pin capacitance; external capacitors remain separate")
        });
        public FunctionalCircuitDesign(string id,FunctionalCircuitKind kind,IEnumerable<ParameterSpec> values)
        {
            if(!Enum.IsDefined(kind)) throw new ArgumentException("Known independently wired functional circuit required.");
            if(string.IsNullOrWhiteSpace(id)||id.Length>50)
                throw new ArgumentException("Functional design identity must leave room for stable independent unit/package suffixes (maximum 50 characters).");
            Kind=kind;
            Inputs=new InstrumentedInputs(id,Rules,values);
            foreach(var scalar in Inputs.Export())
            {
                RetainedPhysicalScalar.Exact(scalar);
                if(scalar.Validity!=null||scalar.FrequencyValidity!=null)
                    throw new ArgumentException("Optional scalar validity must not be silently lost by exact design interchange.");
            }
            Integral("signalCycles");
            Integral("audioSteps");
            Integral("sweepSteps");
            if(Duration/Step>16000) throw new ArgumentException("Explicit common-grid interval budget exceeded.");
            if(Period*Math.Min(V("signalDuty"),1-V("signalDuty"))<4*Step)
                throw new ArgumentException("Programmed source windows need at least four maximum intervals, not hidden subgrid pulses.");
            if(V("gateDelay")<1e-10||V("gateDelay")>Duration*.1)
                throw new ArgumentException("Explicit gate delay must fit the selected finite observation duration.");
            if(Kind==FunctionalCircuitKind.AudioAcCoupled&&Period/V("audioSteps")<Step*2)
                throw new ArgumentException("Retained audio staircase plateaus require two maximum intervals.");
            if(Kind==FunctionalCircuitKind.ComparatorWindow&&Period/V("sweepSteps")<2*Step)
                throw new ArgumentException("Actual triangle staircase plateaus require two maximum intervals.");
            if(V("signalCycles")*Math.Max(V("audioSteps"),V("sweepSteps"))>1024)
                throw new ArgumentException("Explicit audio edge budget exceeded.");
            if(V("bodyLength")<6*V("leadRadius")||V("bodyWidth")<6*V("leadRadius"))
                throw new ArgumentException("Independent body must resolve the declared physical lead thickness.");
            if(V("bodyWidth")+2*V("leadReach")>=V("unitPitch"))
                throw new ArgumentException("Default neighbouring package leads must not overlap before graph placement edits.");
        }
        private void Integral(string key)
        {
            if(V(key)!=Math.Truncate(V(key))) throw new ArgumentException("Explicit integral coefficient required: "+key);
        }
        public double V(string key) => Inputs[key];
        public double Step => V("maximumStep");
        public double Duration => V("duration");
        public double Period => Duration/V("signalCycles");
        public double Supply => V("supplyVolts");
        public static FunctionalCircuitDesign Educational(FunctionalCircuitKind kind)
        {
            var evidence=new Provenance(SourceKind.UserDefined,"Explicit educational external "+kind+" circuit assumptions; no NE555, LM393/339, HC/HCT/LS/CD4000, reference or audio manufacturer profile");
            return new FunctionalCircuitDesign("functional-circuit."+kind.ToString().ToLowerInvariant(),kind,
                Rules.Select(r=>ParameterSpec.Exact(r.Key,r.Unit,r.Key=="supplyVolts"&&kind==FunctionalCircuitKind.AudioAcCoupled?8:r.Key=="supplyVolts"&&kind==FunctionalCircuitKind.AdjustableReference?12:r.EducationalValue,evidence)));
        }
        public FunctionalCircuitDesign With(string key,double value,Provenance evidence)
        {
            var rule=Rules.SingleOrDefault(r=>r.Key==key)??throw new ArgumentException("Known functional construction coefficient required.");
            if(evidence?.Source!=SourceKind.UserDefined||string.IsNullOrWhiteSpace(evidence.Reference))
                throw new ArgumentException("Changed educational construction assumptions require explicit user attribution.");
            return new FunctionalCircuitDesign(Id,Kind,Inputs.Export().Select(p=>p.Name==key?ParameterSpec.Exact(key,rule.Unit,value,evidence):p));
        }
        public ParameterSpec Scalar(string source,string target,string unit)
        {
            var p=Inputs.Export().Single(v=>v.Name==source);
            if(p.Unit!=unit) throw new ArgumentException("No implicit coefficient unit conversion.");
            return ParameterSpec.Exact(target,unit,p.Typ,p.Provenance);
        }
        public string Describe()
        {
            string construction=Kind switch {
                FunctionalCircuitKind.TimerAstable=>"Actual timer CTRL divider, discharge transistor and two external charge/discharge resistors drive a separate timing capacitor.",
                FunctionalCircuitKind.TimerTriggered=>"Finite active-low trigger pulses set the timer; external R/C threshold and physical discharge branch end the pulse. RESET is an actual source.",
                FunctionalCircuitKind.ComparatorSchmitt=>"Output pullup and output-to-positive-input resistor provide actual positive feedback against a separately driven inverting signal.",
                FunctionalCircuitKind.ComparatorWindow=>"Two independently constructed open-drain comparator bodies share one pulled-up output node; either outside-window sink can pull it low. A finite triangle staircase source supplies explicit inside-window dwell, rather than jumping only between two outside-window levels.",
                FunctionalCircuitKind.ComparatorRelaxation=>"The actual output charges an external capacitor at the inverting pin, while resistive positive feedback moves the opposite threshold.",
                FunctionalCircuitKind.LogicRing=>"Three independently powered finite-delay Schmitt inverters form a closed loop with explicit interstage resistor/capacitor branches.",
                FunctionalCircuitKind.MultiplexerHold=>"Four finite signal drivers and two actual address-source programs feed a mux followed by an external hold capacitor/leak resistor. Disable exposes finite off-path leakage.",
                FunctionalCircuitKind.AdcDacLoop=>"Eight actual loaded ADC outputs directly wire to DAC D inputs; a delayed physical LOAD source captures the bus and a finite reference drives both converters.",
                FunctionalCircuitKind.AudioAcCoupled=>"An actual input coupling capacitor and finite bias divider feed a noninverting single-pole amplifier with external R/R feedback and resistive/capacitive load. Initial bias, input and output are explicitly prebiased to half nominal supply because this macro does not model recovery of its command state from below rail headroom; this is not a power-on startup model.",
                FunctionalCircuitKind.AdjustableReference=>"An adjustable signed pass macro sees actual external OUT-to-ADJ and ADJ-to-return resistors, input startup and independent output reservoir/load.",
                _=>throw new ArgumentException("No undocumented circuit identity.")
            };
            return construction+" All are educational actual shared-node graphs, not commercial PN implementations. Body geometry, lead assignment and electrical law are independent. Complete graph JSON remains editable after installation. Initial values are explicit assumptions, not a DC solution. No runtime validation, manufacturer calibration, isolation, EMC, noise, ESD or damage/protection qualification is asserted.";
        }
    }
}
