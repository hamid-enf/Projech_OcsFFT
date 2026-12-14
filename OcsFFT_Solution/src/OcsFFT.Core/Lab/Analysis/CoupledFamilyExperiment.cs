using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using Enf.OcsFFT.Core.Lab.Domain;

namespace Enf.OcsFFT.Core.Lab.Analysis
{
    public sealed class CoupledFixtureInput
    {
        public string Key { get; }
        public string Unit { get; }
        public double Default { get; }
        public string Meaning { get; }
        public CoupledFixtureInput(string key,string unit,double value,string meaning)
        {
            Key=key;
            Unit=unit;
            Default=value;
            Meaning=meaning;
        }
    }
    public sealed class CoupledFamilyExperiment
    {
        public string Id { get; }
        public CoupledDeviceFamily Family { get; }
        public IsolatedFamilyPackage Package { get; }
        public DielectricPackageNetwork Dielectrics { get; }
        public RelayConstruction Relay { get; }
        public RelayContactPhysics RelayContacts { get; }
        public ThyristorModel Thyristor { get; }
        public PhototransistorOptocouplerModel Optocoupler { get; }
        public ProtectiveFuseModel Fuse { get; }
        public RelayFixtureSettings RelayFixture { get; }
        public ThyristorFixtureSettings ThyristorFixture { get; }
        public OptocouplerFixtureSettings OptocouplerFixture { get; }
        public FuseFixtureSettings FuseFixture { get; }
        private readonly Dictionary<string,ParameterSpec> _fixture;
        public double StepSeconds => FixtureValue("step");
        public double DurationSeconds => FixtureValue("duration");
        public IEnumerable<ParameterSpec> ModelInputs => Relay!=null?Relay.Parameters:Thyristor!=null?Thyristor.Parameters:Optocoupler!=null?Optocoupler.Parameters:Fuse.Parameters;
        public IEnumerable<ParameterSpec> FixtureInputs => FixtureRules(Family).Select(r=>Copy(_fixture[r.Key]));
        public CoupledFamilyExperiment(string id,CoupledDeviceFamily family,IEnumerable<ParameterSpec> modelInputs,IEnumerable<ParameterSpec> fixtureInputs,IsolatedFamilyPackage package,DielectricPackageNetwork dielectrics=null,RelayContactPhysics relayContacts=null)
        {
            if(string.IsNullOrWhiteSpace(id)||id.Length>100||id.Any(c=>!char.IsAsciiLetterOrDigit(c)&&c!='.'&&c!='-'&&c!='_')||!Enum.IsDefined(typeof(CoupledDeviceFamily),family)||package?.Family!=family)
                throw new ArgumentException("Explicit bounded experiment identity, legal family and independent matching physical package required.");
            var fixture=fixtureInputs?.ToList()??throw new ArgumentNullException(nameof(fixtureInputs));
            var rules=FixtureRules(family);
            if(fixture.Count!=rules.Count||fixture.Any(p=>p==null)||fixture.Select(p=>p.Name).Distinct(StringComparer.Ordinal).Count()!=fixture.Count) throw new ArgumentException("Complete distinct attributed connected fixture inputs required.");
            _fixture=new Dictionary<string,ParameterSpec>(StringComparer.Ordinal);
            foreach(var rule in rules)
            {
                var p=fixture.SingleOrDefault(q=>q.Name==rule.Key);
                if(p==null||p.Unit!=rule.Unit||!p.IsExact||!double.IsFinite(p.Typ)||p.Validity!=null&&!p.Validity.Contains(p.Typ)||p.FrequencyValidity!=null||string.IsNullOrWhiteSpace(p.Provenance?.Reference))
                    throw new ArgumentException("Exact finite attributed fixture coefficient required: "+rule.Key);
                _fixture.Add(rule.Key,Copy(p));
            }
            Id=id;
            Family=family;
            Package=package;
            dielectrics?.RequirePackage(package);
            Dielectrics=dielectrics;
            if(relayContacts!=null&&family!=CoupledDeviceFamily.Relay) throw new ArgumentException("Compliant relay contact physics cannot be attached to an unrelated package family.");
            RelayContacts=relayContacts;
            if(StepSeconds<=0||DurationSeconds<=0||DurationSeconds>10||Math.Ceiling(DurationSeconds/StepSeconds)>20000)
                throw new ArgumentException("Positive bounded duration and at most 20000 nominal intervals required before any worker starts.");
            if(family==CoupledDeviceFamily.PhototransistorOptocoupler&&DurationSeconds>1) throw new ArgumentException("This optocoupler charge fixture is bounded to one second.");
            CoupledTimeGrid.RequireRun(StepSeconds,DurationSeconds,family==CoupledDeviceFamily.PhototransistorOptocoupler?20000:16000);
            switch(family)
            {
                case CoupledDeviceFamily.Relay:
                    Relay=new RelayConstruction(id+".relay",modelInputs);
                    package.RequireRelayFit(Relay);
                    relayContacts?.RequireRelay(Relay,package);
                    RelayFixture=new RelayFixtureSettings(FixtureValue("coilV"),FixtureValue("coilRs"),FixtureValue("contactV"),FixtureValue("contactRs"),FixtureValue("noLoad"),FixtureValue("ncLoad"),FixtureValue("on"),FixtureValue("off"));
                    break;
                case CoupledDeviceFamily.Scr:
                case CoupledDeviceFamily.Triac:
                case CoupledDeviceFamily.Diac:
                    var thyristorFamily=family==CoupledDeviceFamily.Scr?ThyristorFamily.Scr:family==CoupledDeviceFamily.Triac?ThyristorFamily.Triac:ThyristorFamily.Diac;
                    Thyristor=new ThyristorModel(id+".thyristor",thyristorFamily,modelInputs);
                    ThyristorFixture=new ThyristorFixtureSettings(FixtureValue("peakV"),FixtureValue("frequency"),FixtureValue("sourceR"),FixtureValue("loadR"),FixtureValue("snubberC"),family==CoupledDeviceFamily.Diac?0:FixtureValue("gateV"),family==CoupledDeviceFamily.Diac?1:FixtureValue("gateR"),family==CoupledDeviceFamily.Diac?0:FixtureValue("gateDelay"),family==CoupledDeviceFamily.Diac?.1/FixtureValue("frequency"):FixtureValue("gateWidth"),FixtureValue("snubberR"));
                    break;
                case CoupledDeviceFamily.PhototransistorOptocoupler:
                    Optocoupler=new PhototransistorOptocouplerModel(id+".opto",modelInputs);
                    OptocouplerFixture=new OptocouplerFixtureSettings(FixtureValue("ledV"),FixtureValue("ledR"),FixtureValue("collectorV"),FixtureValue("pullupR"),FixtureValue("loadR"),FixtureValue("collectorC"),FixtureValue("on"),FixtureValue("off"));
                    break;
                case CoupledDeviceFamily.Fuse:
                    Fuse=new ProtectiveFuseModel(id+".fuse",modelInputs);
                    FuseFixture=new FuseFixtureSettings(FixtureValue("sourceV"),FixtureValue("sourceR"),FixtureValue("loadR"),FixtureValue("on"),FixtureValue("off"));
                    break;
            }
        }
        private static ParameterSpec Copy(ParameterSpec p)
        {
            var copy=ParameterSpec.Exact(p.Name,p.Unit,p.Typ,p.Provenance);
            if(p.Validity!=null) copy.ValidWithin(p.Validity.Min,p.Validity.Max);
            return copy;
        }
        public double FixtureValue(string key) => _fixture.TryGetValue(key,out var p)?p.Typ:throw new ArgumentException("Unknown fixture input: "+key);
        public CoupledFamilyResult Solve(CancellationToken cancellation=default(CancellationToken),double? smallerStep=null)
        {
            if(RelayContacts!=null) throw new ArgumentException("Compliant pressure-contact and solved relay thermal states require the common editable physical assembly; the older standalone relay fixture cannot silently omit them.");
            if(Dielectrics!=null) throw new ArgumentException("Retained dielectric paths require the common editable node/state assembly. The older independent family fixture cannot silently omit displacement/leakage/thermal paths; open this construction in the physical assembly workbench.");
            double step=smallerStep??StepSeconds;
            if(!double.IsFinite(step)||step<=0||step>StepSeconds) throw new ArgumentException("Explicit positive maximum step may only be reduced from the retained experiment.");
            cancellation.ThrowIfCancellationRequested();
            if(Relay!=null) return new CoupledFamilyResult(this,ElectromechanicalRelayRun.Solve(Relay,RelayFixture,step,DurationSeconds,cancellation));
            if(Thyristor!=null) return new CoupledFamilyResult(this,ThyristorSwitchingRun.Solve(Thyristor,ThyristorFixture,step,DurationSeconds,cancellation));
            if(Optocoupler!=null) return new CoupledFamilyResult(this,OptocouplerChargeRun.Solve(Optocoupler,OptocouplerFixture,step,DurationSeconds,cancellation));
            return new CoupledFamilyResult(this,ProtectiveFuseRun.Solve(Fuse,FuseFixture,step,DurationSeconds,cancellation));
        }
        public static IReadOnlyList<RelayCoefficient> ModelRules(CoupledDeviceFamily family)
        {
            if(family==CoupledDeviceFamily.Relay) return RelayConstruction.Rules;
            if(family==CoupledDeviceFamily.PhototransistorOptocoupler) return PhototransistorOptocouplerModel.Rules;
            if(family==CoupledDeviceFamily.Fuse) return ProtectiveFuseModel.Rules;
            if(family==CoupledDeviceFamily.Scr||family==CoupledDeviceFamily.Triac||family==CoupledDeviceFamily.Diac) return ThyristorModel.RulesFor(family==CoupledDeviceFamily.Scr?ThyristorFamily.Scr:family==CoupledDeviceFamily.Triac?ThyristorFamily.Triac:ThyristorFamily.Diac);
            throw new ArgumentException("Unknown connected experiment family.");
        }
        public static IReadOnlyList<CoupledFixtureInput> FixtureRules(CoupledDeviceFamily family)
        {
            var inputs=new List<CoupledFixtureInput>();
            void Add(string key,string unit,double value,string meaning) => inputs.Add(new CoupledFixtureInput(key,unit,value,meaning));
            if(family==CoupledDeviceFamily.Relay)
            {
                Add("coilV","V",12,"Coil pulse EMF; off=0 V, not open circuit");
                Add("coilRs","ohm",10,"Actual coil source resistance");
                Add("contactV","V",5,"Independent contact-circuit source EMF");
                Add("contactRs","ohm",1,"Contact source R");
                Add("noLoad","ohm",100,"Normally-open throw load to contact reference");
                Add("ncLoad","ohm",100,"Normally-closed throw load to contact reference");
                Add("on","s",.005,"Coil pulse on edge");
                Add("off","s",.06,"Coil pulse off edge");
                Add("step","s",2e-5,"Maximum coupled implicit integration interval");
                Add("duration","s",.1,"Accepted run duration");
            }
            else if(family==CoupledDeviceFamily.PhototransistorOptocoupler)
            {
                Add("ledV","V",3.3,"LED pulse source EMF");
                Add("ledR","ohm",470,"External LED current-limiting R");
                Add("collectorV","V",5,"Independent collector pull-up source");
                Add("pullupR","ohm",4700,"Actual collector pull-up R");
                Add("loadR","ohm",1e6,"Collector-to-emitter load R");
                Add("collectorC","F",1e-8,"Collector-to-emitter C");
                Add("on","s",.0002,"LED pulse on edge");
                Add("off","s",.001,"LED pulse off edge");
                Add("step","s",2e-7,"Maximum charge/collector implicit integration interval");
                Add("duration","s",.002,"Accepted run duration");
            }
            else if(family==CoupledDeviceFamily.Fuse)
            {
                Add("sourceV","V",5,"Resistive fuse-circuit pulse EMF");
                Add("sourceR","ohm",.1,"Actual source R");
                Add("loadR","ohm",1,"Resistive load; inductive interruption is unsupported");
                Add("on","s",.001,"Source on edge");
                Add("off","s",.1,"Source off edge");
                Add("step","s",1e-4,"Maximum enthalpy integration interval");
                Add("duration","s",.2,"Accepted run duration");
            }
            else if(family==CoupledDeviceFamily.Scr||family==CoupledDeviceFamily.Triac||family==CoupledDeviceFamily.Diac)
            {
                Add("peakV","V",40,"Main sinusoidal source peak EMF");
                Add("frequency","Hz",50,"Actual main source frequency");
                Add("sourceR","ohm",10,"Main source R");
                Add("loadR","ohm",100,"Series resistive load");
                Add("snubberC","F",1e-7,"Actual series-snubber capacitor state");
                Add("snubberR","ohm",1000,"Actual series snubber R limits capacitor discharge current");
                if(family!=CoupledDeviceFamily.Diac)
                {
                Add("gateV","V",3,"Gate pulse EMF; no gate on physical DIAC");
                Add("gateR","ohm",330,"External gate R; separate from junction R");
                Add("gateDelay","s",.003,"Gate phase delay inside each half-cycle");
                Add("gateWidth","s",.001,"Gate pulse width inside each half-cycle");
                }
                Add("step","s",1e-5,"Maximum hybrid implicit RC interval");
                Add("duration","s",.04,"Accepted run duration");
            }
            else throw new ArgumentException("Unknown coupled fixture family.");
            return inputs.AsReadOnly();
        }
        public static CoupledFamilyExperiment Educational(CoupledDeviceFamily family)
        {
            IEnumerable<ParameterSpec> inputs=family==CoupledDeviceFamily.Relay?RelayConstruction.Educational().Parameters:family==CoupledDeviceFamily.PhototransistorOptocoupler?PhototransistorOptocouplerModel.Educational().Parameters:
                family==CoupledDeviceFamily.Fuse?ProtectiveFuseModel.Educational().Parameters:ThyristorModel.Educational(family==CoupledDeviceFamily.Scr?ThyristorFamily.Scr:family==CoupledDeviceFamily.Triac?ThyristorFamily.Triac:ThyristorFamily.Diac).Parameters;
            var source=new Provenance(SourceKind.UserDefined,"Explicit connected educational fixture inputs, independent of the physical package and electrical component coefficients");
            return new CoupledFamilyExperiment("connected."+family.ToString().ToLowerInvariant()+".educational",family,inputs,
                FixtureRules(family).Select(r=>ParameterSpec.Exact(r.Key,r.Unit,r.Default,source)),IsolatedFamilyPackage.Educational(family));
        }
    }
    public sealed class CoupledFamilyResult
    {
        public CoupledFamilyExperiment Experiment { get; }
        public ElectromechanicalRelayRun Relay { get; }
        public ThyristorSwitchingRun Thyristor { get; }
        public OptocouplerChargeRun Optocoupler { get; }
        public ProtectiveFuseRun Fuse { get; }
        public IEnumerable Rows => Relay!=null?Relay.Samples:Thyristor!=null?Thyristor.Samples:Optocoupler!=null?Optocoupler.Samples:Fuse.Samples;
        public double Step => Relay?.MaximumStep??Thyristor?.MaximumStep??Optocoupler?.MaximumStep??Fuse.MaximumStep;
        internal CoupledFamilyResult(CoupledFamilyExperiment experiment,ElectromechanicalRelayRun run) {Experiment=experiment;Relay=run;}
        internal CoupledFamilyResult(CoupledFamilyExperiment experiment,ThyristorSwitchingRun run) {Experiment=experiment;Thyristor=run;}
        internal CoupledFamilyResult(CoupledFamilyExperiment experiment,OptocouplerChargeRun run) {Experiment=experiment;Optocoupler=run;}
        internal CoupledFamilyResult(CoupledFamilyExperiment experiment,ProtectiveFuseRun run) {Experiment=experiment;Fuse=run;}
        public string Csv() => Relay?.Csv()??Thyristor?.Csv()??Optocoupler?.Csv()??Fuse.Csv();
        public string Describe() => Experiment.Package.Describe()+"\n"+(Relay?.Describe()??Thyristor?.Describe()??Optocoupler?.Describe()??Fuse.Describe());
    }
}
