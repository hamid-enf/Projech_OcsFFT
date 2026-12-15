using System;
using System.Linq;
using System.Text.Json.Nodes;
using Enf.OcsFFT.Core.Lab.Domain;
using static Enf.OcsFFT.Core.PackageBoundaryFixture;

namespace Enf.OcsFFT.Core
{
    internal static class PhysicalSettingsPortableBoundaryTests
    {
        public static void Run()
        {
            EmptyRoundtrip();
            SignedRoundtrip();
            ZeroRoundtrip();
            PolicyRoundtrip();
            TimingRoundtrip();
            OrdinalRoundtrip();
            MaximumRoundtrip();
            InvalidIdentityImport();
            ControlIdentityImport();
            EmptyIdentityImport();
            OversizedIdentityImport();
            MissingInitials();
            NullInitials();
            MissingSettings();
            NullSettings();
            WrongInitialShape();
            WrongValueType();
            OverrangeValue();
            UnderrangeValue();
            UnknownSetting();
            InvalidStep();
            InvalidDuration();
            RecordIsolation();
            EmptyParts();
            InvalidVersion();
            InvalidLaw();
            RequiredField();
        }
        private static string Encode(ProjectPhysicalSettings settings) => ProjectPhysicalJson.Write(new ProjectPhysicalPartMap(),settings);
        private static JsonObject Record() => JsonNode.Parse(Encode(Settings(new[] {Initial("node",2)}))).AsObject();
        private static JsonObject Setting(JsonObject record) => record["Settings"].AsObject();
        private static JsonObject Initials(JsonObject record) => Setting(record)["InitialVolts"].AsObject();
        private static void Refuse(JsonObject record,string reason)
        {
            string text=record.ToJsonString();
            Reject(()=>ProjectPhysicalJson.Read(text),reason);
            Check(record.ToJsonString()==text,"reader refusal cannot rewrite caller JSON");
        }
        private static void EmptyRoundtrip()
        {
            string text=Encode(Settings());
            var loaded=ProjectPhysicalJson.Read(text);
            Check(loaded.parts.Count==0,"empty physical record retains empty parts");
            Check(loaded.settings.InitialVolts.Count==0,"empty physical record retains empty initials");
            Check(Encode(loaded.settings)==text,"empty physical settings canonical roundtrip");
        }
        private static void SignedRoundtrip()
        {
            var source=Settings(new[] {Initial("positive",2),Initial("negative",-2)});
            var loaded=ProjectPhysicalJson.Read(Encode(source));
            Check(loaded.settings.Initial(new NetId("positive"))==2,"positive initial survives portable record");
            Check(loaded.settings.Initial(new NetId("negative"))== -2,"negative initial survives portable record");
            Check(loaded.settings.InitialVolts.Count==2,"portable record retains both distinct initial identities");
        }
        private static void ZeroRoundtrip()
        {
            var loaded=ProjectPhysicalJson.Read(Encode(Settings(new[] {Initial("node",0)})));
            Check(loaded.settings.InitialVolts.ContainsKey("node"),"explicit zero initial not omitted on wire");
            Check(loaded.settings.Initial(new NetId("node"))==0,"explicit zero value retained");
            Check(loaded.settings.InitialVolts.Count==1,"explicit zero remains distinct from absence");
        }
        private static void PolicyRoundtrip()
        {
            var source=Settings(nominal:true);
            var loaded=ProjectPhysicalJson.Read(Encode(source));
            Check(loaded.settings.UseNominalInfrastructure,"explicit infrastructure selection survives persistence");
            Check(!ProjectPhysicalJson.Read(Encode(Settings())).settings.UseNominalInfrastructure,"default policy not promoted during read");
            Check(source.UseNominalInfrastructure,"read cannot clear source selection");
        }
        private static void TimingRoundtrip()
        {
            var source=new ProjectPhysicalSettings(.00002,.002,new[] {Initial("node",2)},true);
            var loaded=ProjectPhysicalJson.Read(Encode(source));
            Check(loaded.settings.Step==.00002,"portable step retained exactly");
            Check(loaded.settings.Duration==.002,"portable duration retained exactly");
            Check(loaded.settings.Initial(new NetId("node"))==2,"timing persistence retains initial potential");
        }
        private static void OrdinalRoundtrip()
        {
            var source=Settings(new[] {Initial("z",1),Initial("a",2),Initial("A",3)});
            var loaded=ProjectPhysicalJson.Read(Encode(source));
            Check(loaded.settings.InitialVolts.Keys.SequenceEqual(new[] {"A","a","z"}),"portable initials retain ordinal sorting");
            Check(loaded.settings.Initial(new NetId("A"))==3,"upper-case value retained separately");
            Check(loaded.settings.Initial(new NetId("a"))==2,"lower-case value retained separately");
        }
        private static void MaximumRoundtrip()
        {
            var source=Settings(Enumerable.Range(0,64).Select(i=>Initial("net."+i,i)));
            string text=Encode(source);
            var loaded=ProjectPhysicalJson.Read(text);
            Check(loaded.settings.InitialVolts.Count==64,"portable maximum nodal inventory accepted");
            Check(loaded.settings.Initial(new NetId("net.63"))==63,"portable last supported initial retained");
            Check(Encode(loaded.settings)==text,"maximum nodal inventory canonical roundtrip");
        }
        private static void InvalidIdentityImport()
        {
            var record=Record();
            Initials(record)["bad id"]=1;
            Refuse(record,"portable initials reject identities outside actual NetId alphabet");
            Check(Initials(record).ContainsKey("bad id"),"reader cannot silently sanitize imported identity");
        }
        private static void ControlIdentityImport()
        {
            var record=Record();
            Initials(record)["bad\nid"]=1;
            Refuse(record,"escaped control character cannot enter stable initial identity");
            Check(Initials(record).Count==2,"control identity refusal cannot drop malformed row silently");
        }
        private static void EmptyIdentityImport()
        {
            var record=Record();
            Initials(record)[""]=1;
            Refuse(record,"empty imported initial identity refused");
        }
        private static void OversizedIdentityImport()
        {
            var record=Record();
            Initials(record)[new string('x',301)]=1;
            Refuse(record,"oversized imported initial identity refused");
        }
        private static void MissingInitials()
        {
            var record=Record();
            Check(Setting(record).Remove("InitialVolts"),"fixture removes required initial inventory");
            Refuse(record,"missing explicit initial inventory cannot mean empty");
        }
        private static void NullInitials()
        {
            var record=Record();
            Setting(record)["InitialVolts"]=null;
            Refuse(record,"null initial inventory cannot mean empty");
        }
        private static void MissingSettings()
        {
            var record=Record();
            Check(record.Remove("Settings"),"fixture removes required settings");
            Refuse(record,"missing settings cannot infer simulation setup");
        }
        private static void NullSettings()
        {
            var record=Record();
            record["Settings"]=null;
            Refuse(record,"null settings cannot infer integration timing");
        }
        private static void WrongInitialShape()
        {
            var record=Record();
            Setting(record)["InitialVolts"]=new JsonArray();
            Refuse(record,"initial dictionary cannot be an array");
            Setting(record)["InitialVolts"]="node";
            Refuse(record,"initial dictionary cannot be a string");
        }
        private static void WrongValueType()
        {
            var record=Record();
            Initials(record)["node"]="2";
            Refuse(record,"quoted initial potential cannot be silently coerced");
            Initials(record)["node"]=true;
            Refuse(record,"boolean initial potential refused");
        }
        private static void OverrangeValue()
        {
            var record=Record();
            Initials(record)["node"]=1000.001;
            Refuse(record,"imported potential beyond supported upper bound refused");
            Check(Initials(record)["node"].GetValue<double>()==1000.001,"reader cannot clamp overrange initial");
        }
        private static void UnderrangeValue()
        {
            var record=Record();
            Initials(record)["node"]=-1000.001;
            Refuse(record,"imported potential below supported lower bound refused");
            Check(Initials(record)["node"].GetValue<double>()== -1000.001,"reader cannot clamp signed initial");
        }
        private static void UnknownSetting()
        {
            var record=Record();
            Setting(record)["InventedPhysics"]=true;
            Refuse(record,"unknown simulation setting refused by strict reader");
        }
        private static void InvalidStep()
        {
            var record=Record();
            Setting(record)["Step"]=0;
            Refuse(record,"zero imported integration step refused");
            Setting(record)["Step"]=-.00001;
            Refuse(record,"negative imported integration step refused");
        }
        private static void InvalidDuration()
        {
            var record=Record();
            Setting(record)["Duration"]=-1;
            Refuse(record,"negative imported duration refused");
            Setting(record)["Duration"]=100;
            Refuse(record,"unsupported imported duration refused");
        }
        private static void RecordIsolation()
        {
            var source=Settings(new[] {Initial("node",2)});
            var record=JsonNode.Parse(Encode(source)).AsObject();
            Initials(record)["node"]=3;
            var loaded=ProjectPhysicalJson.Read(record.ToJsonString());
            Check(source.Initial(new NetId("node"))==2,"mutable serialized record cannot alter source settings");
            Check(loaded.settings.Initial(new NetId("node"))==3,"explicit changed record adopts changed initial only in loaded value");
            Check(loaded.parts.Count==0,"initial state cannot create retained components");
        }
        private static void EmptyParts()
        {
            var record=Record();
            Check(record["Parts"].AsArray().Count==0,"settings-only record contains explicit empty parts");
            var loaded=ProjectPhysicalJson.Read(record.ToJsonString());
            Check(loaded.parts.Count==0,"reading settings cannot infer any component");
            Check(loaded.settings.InitialVolts.Count==1,"parts absence cannot erase explicit settings");
        }
        private static void InvalidVersion()
        {
            var record=Record();
            record["Version"]=999;
            Refuse(record,"unknown retained physical schema refused");
        }
        private static void InvalidLaw()
        {
            var record=Record();
            record["Law"]="unknown-law";
            Refuse(record,"unknown retained physical law refused");
        }
        private static void RequiredField()
        {
            var record=Record();
            Check(Setting(record).Remove("Step"),"fixture removes explicit timing");
            Refuse(record,"missing step cannot silently use CLR numeric default");
            Reject(()=>ProjectPhysicalJson.Write(null,Settings()),"writer requires explicit part map");
            Reject(()=>ProjectPhysicalJson.Write(new ProjectPhysicalPartMap(),null),"writer requires explicit settings authority");
        }
    }
}
