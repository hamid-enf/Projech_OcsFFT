using System;
using System.Collections.Generic;
using System.Linq;
using Enf.OcsFFT.Core.Lab.Domain;
using static Enf.OcsFFT.Core.Lab.Domain.InstrumentedInputs;

namespace Enf.OcsFFT.Core.Lab.IntegratedCircuits
{
    public enum LinearPassPolarity { Positive,Negative }
    public sealed class LinearPassIcModel
    {
        public const string Law="independent-signed-linear-pass-feedback-thermal-v1";
        public const string CommandState="linear-pass-command";
        public const string TemperatureState="linear-pass-junction";
        public const string StartupState="linear-pass-startup";
        public string Id => Inputs.Id;
        public InstrumentedInputs Inputs { get; }
        public LinearPassPolarity Polarity { get; }
        public bool Adjustable { get; }
        public double Sign => Polarity==LinearPassPolarity.Positive?1:-1;
        public IReadOnlyList<string> Pins => Adjustable?AdjustablePins:FixedPins;
        private static readonly IReadOnlyList<string> FixedPins=Array.AsReadOnly(new[] {"IN","OUT","RETURN"});
        private static readonly IReadOnlyList<string> AdjustablePins=Array.AsReadOnly(new[] {"IN","OUT","ADJ","RETURN"});
        public static IReadOnlyList<InstrumentedRule> Rules { get; }=Array.AsReadOnly(new[] {
            Rule("reference","V",.1,100,1.25,"Fixed output or OUT-to-ADJ regulated reference; magnitude in the declared polarity"),
            Rule("maximumInput","V",.1,500,40,"Maximum signed input magnitude; not an absolute maximum manufacturer rating"),
            Rule("maximumOutput","V",.1,500,38,"Maximum signed output magnitude"),
            Rule("dropout","V",0,20,2,"Zero-current pass headroom before available drive vanishes"),
            Rule("passOhms","ohm",.001,1e5,.5,"Additional finite pass-path resistance in dropout"),
            Rule("transconductance","S",1e-6,1e5,2,"Error-to-command current gain; finite load regulation"),
            Rule("responseTau","s",1e-9,10,.00005,"Explicit first-order pass-command response, not a manufacturer transient curve"),
            Rule("slewAmpsPerSecond","A/s",1e-6,1e10,10000,"Maximum command-current slew magnitude"),
            Rule("currentLimit","A",1e-6,1000,1,"Finite source-current limit, not an ideal voltage source"),
            Rule("foldbackFraction","1",.001,1,.25,"Short-circuit current fraction; one disables foldback"),
            Rule("foldbackRecovery","V",.001,100,2,"Output magnitude over which limit recovers from short circuit"),
            Rule("idleAmps","A",0,1,.003,"Input-to-return current while the input is present"),
            Rule("adjustAmps","A",0,.01,.00005,"OUT-to-ADJ reference branch current at full reference headroom; linear compliance below reference, zero at nonpositive headroom"),
            Rule("outputLeakOhms","ohm",1,1e14,1e8,"Finite output-to-return leakage, not a discharge transistor"),
            Rule("startupTau","s",1e-9,10,.0003,"Explicit startup reference ramp time constant"),
            Rule("uvloOn","V",.1,500,3,"Input threshold to permit reference startup"),
            Rule("uvloOff","V",0,499,2.5,"Lower input threshold to reset startup and control enable"),
            Rule("referenceKelvin","K",1,1500,298.15,"Independent reference-temperature origin"),
            Rule("referenceTempco","V/K",-.1,.1,0,"Signed reference-magnitude temperature slope"),
            Rule("heatCapacity","J/K",1e-6,1000,.08,"Explicit effective junction thermal capacity"),
            Rule("thermalResistance","K/W",.001,1e6,80,"Explicit junction-to-prescribed-ambient thermal path"),
            Rule("shutdownKelvin","K",1,1500,423.15,"Accepted endpoint thermal shutdown threshold"),
            Rule("restartKelvin","K",1,1500,393.15,"Accepted endpoint restart threshold"),
            Rule("minimumKelvin","K",1,1499,200,"Lower retained junction/ambient support"),
            Rule("maximumKelvin","K",2,1500,500,"Upper retained thermal support; no damage law"),
            Rule("initialKelvin","K",1,1500,298.15,"Explicit initial junction state, independent of ambient"),
            Rule("initialStartup","1",0,1,0,"Explicit initial startup state; not solved operating equilibrium"),
            Rule("initialCommand","A",0,1000,0,"Explicit initial pass-command state")
        });
        public LinearPassIcModel(string id,LinearPassPolarity polarity,bool adjustable,IEnumerable<ParameterSpec> inputs)
        {
            IcGuard.Enum(polarity);
            Inputs=new InstrumentedInputs(id,Rules,inputs);
            foreach(var coefficient in Inputs.Export())
            {
                RetainedPhysicalScalar.Exact(coefficient);
                if(coefficient.Provenance.Reference.Length>3000||coefficient.Provenance.PageOrFigure.Length>500||coefficient.Provenance.Revision.Length>500) throw new ArgumentException("Bounded original independent linear regulator coefficient evidence required.");
            }
            Polarity=polarity;
            Adjustable=adjustable;
            if(V("minimumKelvin")>=V("restartKelvin")||V("restartKelvin")>=V("shutdownKelvin")||V("shutdownKelvin")>=V("maximumKelvin")) throw new ArgumentException("Ordered thermal hysteresis strictly inside support required.");
            RequireKelvin(V("initialKelvin"));
            if(V("initialCommand")>V("currentLimit")||V("uvloOff")>=V("uvloOn")||V("uvloOn")>V("maximumInput")||V("reference")>V("maximumOutput")) throw new ArgumentException("Initial state, UVLO hysteresis and reference must fit actual retained pass-stage support.");
            foreach(double t in new[] {V("minimumKelvin"),V("maximumKelvin")})
                if(Reference(t)<=0||Reference(t)>V("maximumOutput")) throw new ArgumentException("Reference thermal law leaves supported positive magnitude.");
        }
        public double V(string key) => Inputs[key];
        public void RequireKelvin(double kelvin) => Range(kelvin,V("minimumKelvin"),V("maximumKelvin"),"Linear-pass actual junction/ambient support");
        public double Reference(double kelvin) => V("reference")+V("referenceTempco")*(kelvin-V("referenceKelvin"));
        public double Limit(double output) => V("currentLimit")*(V("foldbackFraction")+(1-V("foldbackFraction"))*Math.Clamp(output/V("foldbackRecovery"),0,1));
        public double Pass(double input,double output,double command,bool shutdown)
        {
            if(shutdown) return 0;
            return Math.Max(0,Math.Min(Math.Min(command,Limit(output)),(input-output-V("dropout"))/V("passOhms")));
        }
        public double CommandTarget(double output,double adjust,double startup,double kelvin)
        {
            double sensed=Adjustable?output-adjust:output;
            return Math.Clamp(V("transconductance")*(startup*Reference(kelvin)-sensed),0,V("currentLimit"));
        }
        /// <summary>Finite-compliance OUT-to-ADJ current; cannot pump ADJ above OUT at startup.</summary>
        public double AdjustCurrent(double pass,double output,double adjust)
        {
            if(!Adjustable) return 0;
            double compliance=Math.Clamp((output-adjust)/V("reference"),0,1);
            return Math.Min(pass,V("adjustAmps")*compliance);
        }
        public bool NextShutdown(bool previous,double kelvin)
            => previous?kelvin>V("restartKelvin"):kelvin>=V("shutdownKelvin");
        public bool NextEnabled(bool previous,double input) => previous?input>V("uvloOff"):input>=V("uvloOn");
        public void RequireTerminals(double input,double output,double adjust)
        {
            Range(input,0,V("maximumInput"),"Signed regulator input; reverse input is unsupported");
            Range(output,0,V("maximumOutput"),"Signed regulator output");
            if(Adjustable) Range(adjust,-V("reference"),V("maximumOutput"),"Signed adjustable feedback pin");
            if(output>input+1e-8) throw new ArgumentException("Externally back-powered linear regulator is unsupported; reverse protection is not fabricated.");
            if(Adjustable&&adjust>output+1e-8) throw new ArgumentException("Reverse-driven ADJ path is outside this retained behavioral construction.");
        }
        public static LinearPassIcModel Educational(LinearPassPolarity polarity,bool adjustable)
        {
            var evidence=new Provenance(SourceKind.UserDefined,"Explicit educational signed finite-pass regulator with external feedback and output capacitor; NOT a manufacturer-numbered LM317/LM337/78xx/LDO profile");
            var coefficients=Rules.Select(r=>ParameterSpec.Exact(r.Key,r.Unit,r.Key=="reference"&&!adjustable?5:r.EducationalValue,evidence));
            return new LinearPassIcModel("linear-pass."+polarity.ToString().ToLowerInvariant()+"."+(adjustable?"adjustable":"fixed"),polarity,adjustable,coefficients);
        }
        public LinearPassIcModel With(string key,double value,Provenance evidence)
        {
            var rule=Rules.SingleOrDefault(r=>r.Key==key)??throw new ArgumentException("Existing independent linear-pass coefficient required.");
            if(evidence?.Source!=SourceKind.UserDefined||string.IsNullOrWhiteSpace(evidence.Reference)) throw new ArgumentException("Changing an assumed regulator coefficient requires new explicit UserDefined attribution, not a copied manufacturer claim.");
            var values=Inputs.Export().Select(p=>p.Name==key?ParameterSpec.Exact(key,rule.Unit,value,evidence):p);
            return new LinearPassIcModel(Id,Polarity,Adjustable,values);
        }
        public string Describe()
        {
            return "Independent "+Polarity+" "+(Adjustable?"OUT-to-ADJ referenced":"fixed referenced")+" finite pass-stage behavioral construction. Actual input supplies all pass/idle/output/adjust currents; external capacitor, ESR and divider are independent main-node components. Startup, finite transconductance/response/slew, dropout, current limit/foldback and junction heating are explicit. Accepted-state thermal/UVLO hysteresis is committed after a successful step only. No output capacitor or divider is inserted into the IC. Output-capacitor/ESR manufacturer stability, PSRR/noise spectrum, reverse protection, internal loop topology, manufacturer transient fit and safety ratings are UNKNOWN, not inferred from these coefficients. RETURN is an explicit behavioral thermal/control current return, including for adjustable construction; this educational four-terminal macro is not the three-pin LM317/LM337 package.";
        }
    }
}
