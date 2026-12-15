using System;
using System.Linq;
using System.Text.Json.Nodes;
using Enf.OcsFFT.Core.Lab.Domain;
using static Enf.OcsFFT.Core.PhysicalPersistenceFixture;

namespace Enf.OcsFFT.Core
{
    internal static class InfrastructurePersistenceBoundaryTests
    {
        private static string Original()
        {
            var graph=FunctionalEditFixture.Infrastructure();
            return AssemblyInfrastructureJson.Write(graph.Components.Single(part=>part.Infrastructure!=null).Infrastructure);
        }
        private static JsonObject Record()
        {
            return Object(Original());
        }
        private static void Refuse(JsonObject record,string message)
        {
            SelfTestHost.CheckThrows<ArgumentException>(()=>AssemblyInfrastructureJson.Read(record.ToJsonString()),
                "infrastructure persistence refusal: "+message);
        }
        public static void Run()
        {
            RoundTrip();
            NullInventories();
            NullRecords();
            EmptyInventories();
            MissingRequiredFields();
            DuplicateIdentities();
            InvalidIncidence();
            DuplicateJson();
            NamedLaw();
            InvalidJson();
            LegacyBasicLaw();
        }
        private static void RoundTrip()
        {
            string original=Original();
            var restored=AssemblyInfrastructureJson.Read(original);
            Check(AssemblyInfrastructureJson.Write(restored)==original,"infrastructure deterministic nested roundtrip");
            Check(restored.Nodes.Count==3,"internal node inventory retained independently of external terminals");
            Check(restored.Pins.Count==2,"external interface remains distinct from internal conductor node");
            Check(restored.Branches.Count==2,"independent contact and capacitive branch inventory retained");
            Check(restored.Nodes.Single(node=>node.Id=="internal").Pin==null,"internal node does not acquire fabricated external terminal");
            Check(restored.Branches.Any(branch=>branch.Kind==InfrastructureBranchKind.Capacitance),"field storage law cannot disappear during persistence");
        }
        private static void NullInventories()
        {
            var record=Record();
            record["nodes"]=null;
            Refuse(record,"explicit null node inventory must be a supported refusal, not null dereference");
            record=Record();
            record["branches"]=null;
            Refuse(record,"explicit null branch inventory must be checked before version compatibility queries");
            record=Record();
            record["version"]=1;
            record["branches"]=null;
            Refuse(record,"legacy version with null branches cannot crash compatibility inspection");
        }
        private static void NullRecords()
        {
            var record=Record();
            record["nodes"][0]=null;
            Refuse(record,"null node entry cannot be retained");
            record=Record();
            record["branches"][0]=null;
            Refuse(record,"null branch entry checked before querying extension laws");
            record=Record();
            record["version"]=1;
            record["branches"][0]=null;
            Refuse(record,"legacy null branch checked before dereferencing branch law");
        }
        private static void EmptyInventories()
        {
            var record=Record();
            record["nodes"]=new JsonArray();
            Refuse(record,"empty infrastructure cannot assert an actual retained node interface");
            record=Record();
            record["branches"]=new JsonArray();
            Refuse(record,"empty branch inventory cannot silently represent existing copper and storage");
        }
        private static void MissingRequiredFields()
        {
            foreach(string field in new[] {"version","law","description","nodes","branches"})
            {
                var record=Record();
                record.Remove(field);
                Refuse(record,"required construction field missing: "+field);
            }
        }
        private static void DuplicateIdentities()
        {
            var record=Record();
            record["nodes"][1]["id"]=record["nodes"][0]["id"].GetValue<string>();
            Refuse(record,"duplicate internal node aliases");
            record=Record();
            record["branches"][1]["id"]=record["branches"][0]["id"].GetValue<string>();
            Refuse(record,"duplicate independent branch aliases");
            record=Record();
            record["nodes"][2]["pin"]="P";
            Refuse(record,"duplicate exported interface terminal aliases");
        }
        private static void InvalidIncidence()
        {
            var record=Record();
            record["branches"][0]["positive"]="missing";
            Refuse(record,"branch cannot reference undeclared positive node");
            record=Record();
            record["branches"][0]["negative"]="missing";
            Refuse(record,"branch cannot reference undeclared negative node");
            record=Record();
            record["nodes"].AsArray().Add(new JsonObject { ["id"]="unused",["origin"]="unused fixture copper",["pin"]=null,["initial"]=0 });
            Refuse(record,"unused internal node cannot be silently grounded");
        }
        private static void DuplicateJson()
        {
            string original=Original();
            string duplicate="{\"version\":2,"+original.Substring(1);
            SelfTestHost.CheckThrows<ArgumentException>(()=>AssemblyInfrastructureJson.Read(duplicate),
                "duplicate top-level infrastructure version rejected");
            duplicate=original.Replace("\"description\":","\"description\":\"hidden\",\"description\":");
            SelfTestHost.CheckThrows<ArgumentException>(()=>AssemblyInfrastructureJson.Read(duplicate),
                "duplicate infrastructure description cannot override independent evidence context");
        }
        private static void NamedLaw()
        {
            var record=Record();
            record["law"]="unknown-law";
            Refuse(record,"unknown infrastructure constitutive adapter law");
            record=Record();
            record["version"]=5;
            Refuse(record,"future infrastructure schema cannot be interpreted as old equations");
            record=Record();
            record["ignored"]=true;
            Refuse(record,"unknown infrastructure field cannot silently drop state");
        }
        private static void InvalidJson()
        {
            foreach(string text in new[] {null,""," ","null","[]","{}","{","{} trailing"})
                SelfTestHost.CheckThrows<ArgumentException>(()=>AssemblyInfrastructureJson.Read(text),"complete strict infrastructure JSON object required");
            SelfTestHost.CheckThrows<ArgumentException>(()=>AssemblyInfrastructureJson.Read(new string(' ',1048577)),"infrastructure input budget remains bounded");
            SelfTestHost.CheckThrows<ArgumentNullException>(()=>AssemblyInfrastructureJson.Write(null),"infrastructure export needs retained construction");
        }
        private static void LegacyBasicLaw()
        {
            var record=Record();
            record["version"]=1;
            var restored=AssemblyInfrastructureJson.Read(record.ToJsonString());
            Check(restored.Branches.Count==2,"basic legacy infrastructure preserves independent scalar branches");
            Check(restored.Nodes.Count==3,"basic legacy infrastructure preserves internal node identity");
            Check(restored.MutualFields.Count==0,"legacy record cannot invent shared magnetic field state");
            Check(restored.Branches.All(branch=>branch.JunctionLaw==null&&branch.StorageLaw==null&&branch.ThermalLaw==null),
                "scalar legacy record does not claim later nonlinear extension laws");
        }
    }
}
