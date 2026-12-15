using System;
using System.Linq;
using Enf.OcsFFT.Core.Lab.Domain;
using static Enf.OcsFFT.Core.CoupledBoundaryFixture;

namespace Enf.OcsFFT.Core
{
    internal static class RelayConstructionSnapshotBoundaryTests
    {
        public static void Run()
        {
            ExactInventory();
            OnePass();
            OverBudget();
            Infinite();
            Throwing();
            Missing();
            Extra();
            Duplicate();
            Unknown();
            Null();
            NullRow();
            WrongUnit();
            Uncertain();
            Unsupported();
            FrequencyDependent();
            InputIsolation();
            ExportIsolation();
            SupportDimensions();
            OpenSupport();
            UnboundedSupport();
            ProvenancePreserved();
            OrderIndependent();
            Recovery();
        }
        private static void ExactInventory()
        {
            var p=Relay();
            Check(p.Parameters.Count()==RelayConstruction.Rules.Count,"relay retains complete exact coefficient inventory");
            Check(p.Value("turns")==700,"relay retains actual winding turns");
            Check(p.Parameter("turns").Unit=="1","relay turn unit retained");
            Check(p.Id=="fixture.relay","relay construction identity retained");
        }
        private static void OnePass()
        {
            var values=RelayConstruction.Educational().Parameters.ToArray();
            var input=new PackageBoundaryFixture.Producer<ParameterSpec>(i=>values[i],values.Length);
            var p=Relay(input);
            Check(p.Parameters.Count()==values.Length,"one-pass relay parameters accepted");
            Check(input.Reads==values.Length,"one-pass relay exact reads");
            Check(input.Enumerations==1,"relay parameter input not reopened");
            Check(input.Disposed,"relay parameter producer disposed");
        }
        private static void OverBudget()
        {
            var values=RelayConstruction.Educational().Parameters.ToArray();
            var input=new PackageBoundaryFixture.Producer<ParameterSpec>(i=>values[i%values.Length],100);
            Reject(()=>Relay(input),"relay oversized coefficients bounded before complete materialization");
            Check(input.Reads==values.Length+1,"relay parameter producer stops at first excess");
            Check(input.Disposed,"oversized relay coefficient producer disposed");
        }
        private static void Infinite()
        {
            var values=RelayConstruction.Educational().Parameters.ToArray();
            var input=new PackageBoundaryFixture.Producer<ParameterSpec>(i=>values[i%values.Length]);
            Reject(()=>Relay(input),"infinite relay coefficients bounded");
            Check(input.Reads==values.Length+1,"infinite relay source stops at exact family budget plus one");
            Check(input.Disposed,"infinite relay source disposed");
        }
        private static void Throwing()
        {
            var values=RelayConstruction.Educational().Parameters.ToArray();
            var input=new PackageBoundaryFixture.Producer<ParameterSpec>(i=>values[i],values.Length) {ThrowAt=1};
            SelfTestHost.CheckThrows<InvalidOperationException>(()=>Relay(input),"relay coefficient producer failure cannot yield partial construction");
            Check(input.Reads==2,"relay producer stops at failure");
            Check(input.Disposed,"failed relay coefficient producer disposed");
        }
        private static void Missing()
        {
            var values=RelayConstruction.Educational().Parameters.ToArray();
            Reject(()=>Relay(values.Skip(1)),"missing relay coefficient refused");
            Check(Relay().Value("turns")==700,"missing refusal cannot corrupt later relay");
        }
        private static void Extra()
        {
            var values=RelayConstruction.Educational().Parameters.ToArray();
            Reject(()=>Relay(values.Concat(values.Take(1))),"extra relay coefficient refused");
            Check(values.Length==RelayConstruction.Rules.Count,"extra refusal cannot edit caller array");
        }
        private static void Duplicate()
        {
            var values=RelayConstruction.Educational().Parameters.ToArray();
            values[1]=values[0];
            Reject(()=>Relay(values),"duplicate relay key cannot conceal missing coefficient");
            Check(values[1].Name==values[0].Name,"constructor does not sanitize caller duplicate inventory");
        }
        private static void Unknown()
        {
            var values=RelayConstruction.Educational().Parameters.ToArray();
            values[0]=ParameterSpec.Exact("invented","1",700,Evidence);
            Reject(()=>Relay(values),"unknown relay coefficient cannot replace turns");
        }
        private static void Null()
        {
            Reject(()=>new RelayConstruction("fixture.relay",null),"null relay coefficient producer refused");
            Check(Relay().Parameters.Count()==RelayConstruction.Rules.Count,"null producer refusal cannot leave shared partial state");
        }
        private static void NullRow()
        {
            var values=RelayConstruction.Educational().Parameters.ToArray();
            values[0]=null;
            Reject(()=>Relay(values),"null relay coefficient refused");
        }
        private static void WrongUnit()
        {
            var values=RelayConstruction.Educational().Parameters.ToArray();
            values[0]=ParameterSpec.Exact("turns","V",700,Evidence);
            Reject(()=>Relay(values),"relay coefficient dimensional contract cannot be relabeled");
        }
        private static void Uncertain()
        {
            var values=RelayConstruction.Educational().Parameters.ToArray();
            values[0]=new ParameterSpec("turns","1",699,700,701,Evidence);
            Reject(()=>Relay(values),"relay exact law refuses interval coefficient rather than silently using nominal");
        }
        private static void Unsupported()
        {
            var values=RelayConstruction.Educational().Parameters.ToArray();
            values[0].Validity=new ValidityRange("turn support","1",701,800);
            Reject(()=>Relay(values),"relay scalar must lie within retained support");
        }
        private static void FrequencyDependent()
        {
            var values=RelayConstruction.Educational().Parameters.ToArray();
            values[0].ValidWithinFrequency(1,1000);
            Reject(()=>Relay(values),"relay exact coefficients cannot silently drop frequency dependence");
        }
        private static void InputIsolation()
        {
            var values=RelayConstruction.Educational().Parameters.ToArray();
            var p=Relay(values);
            values[0]=ParameterSpec.Exact("turns","1",800,Evidence);
            Check(p.Value("turns")==700,"caller mutable nominal cannot rewrite retained relay turns");
            values[0].Validity=new ValidityRange("other","other",0,1000);
            Check(p.Parameter("turns").Validity==null,"caller support assignment cannot attach metadata to retained relay");
        }
        private static void ExportIsolation()
        {
            var p=Relay();
            var exported=p.Parameter("turns");
            exported.ValidWithinFrequency(1,1000);
            exported.Validity=new ValidityRange("other","other",0,1000);
            Check(p.Parameter("turns").FrequencyValidity==null,"exported relay frequency annotation independently owned");
            Check(p.Parameter("turns").Validity==null,"exported relay metadata independently owned");
            Check(!ReferenceEquals(exported,p.Parameter("turns")),"each relay parameter read returns independent scalar");
        }
        private static void SupportDimensions()
        {
            var values=RelayConstruction.Educational().Parameters.ToArray();
            values[0]=Support(values[0],600,800);
            var p=Relay(values);
            CheckSupport(p.Parameter("turns"),600,800,"relay construction snapshot");
            CheckSupport(p.Parameters.First(x=>x.Name=="turns"),600,800,"relay ordered export");
            Check(p.Value("turns")==700,"foreign support labels cannot change coefficient value");
        }
        private static void OpenSupport()
        {
            var values=RelayConstruction.Educational().Parameters.ToArray();
            values[0]=Support(values[0],600,null);
            var lower=Relay(values);
            CheckSupport(lower.Parameter("turns"),600,null,"relay lower-only support");
            values[0]=Support(values[0],null,800);
            CheckSupport(Relay(values).Parameter("turns"),null,800,"relay upper-only support");
            CheckSupport(lower.Parameter("turns"),600,null,"earlier relay support independent of caller replacement");
        }
        private static void UnboundedSupport()
        {
            var values=RelayConstruction.Educational().Parameters.ToArray();
            values[0]=Support(values[0]);
            var p=Relay(values);
            CheckSupport(p.Parameter("turns"),null,null,"relay explicit unbounded annotation");
            Check(p.Parameter("turns").Validity!=null,"explicit unbounded support not conflated with absent support");
        }
        private static void ProvenancePreserved()
        {
            var values=RelayConstruction.Educational().Parameters.ToArray();
            var source=new Provenance(SourceKind.UserDefined,"relay attribution","page",4,"revision");
            values[0]=ParameterSpec.Exact("turns","1",700,source);
            var p=Relay(values).Parameter("turns");
            Check(ReferenceEquals(p.Provenance,source),"immutable relay attribution retained exactly");
            Check(p.Provenance.PageOrFigure=="page","relay attribution page retained");
            Check(p.Provenance.UncertaintyPct==4,"source evidence uncertainty not confused with exact coefficient interval");
            Check(p.IsExact,"attribution uncertainty does not invent parameter min/max");
        }
        private static void OrderIndependent()
        {
            var p=Relay(RelayConstruction.Educational().Parameters.Reverse());
            Check(p.Value("turns")==700,"relay coefficient order does not become hidden positional remap");
            Check(p.Parameters.Select(x=>x.Name).SequenceEqual(RelayConstruction.Rules.Select(x=>x.Key)),"relay export follows canonical rule order");
        }
        private static void Recovery()
        {
            Reject(()=>Relay(Array.Empty<ParameterSpec>()),"invalid relay inventory refused before recovery");
            var p=Relay();
            Check(p.Value("travel")<p.Value("restGap"),"recovery retains positive hard-stop air gap");
            Check(p.Value("releaseFraction")<p.Value("pickupFraction"),"recovery retains contact hysteresis");
            Reject(()=>p.Parameter("missing"),"missing relay key cannot become arbitrary first coefficient");
        }
    }
}
