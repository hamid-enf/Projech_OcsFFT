using System;
using System.Linq;
using System.Text.Json.Nodes;
using Enf.OcsFFT.Core.Lab.Analysis;
using Enf.OcsFFT.Core.Lab.Domain;
using static Enf.OcsFFT.Core.PhysicalPersistenceFixture;

namespace Enf.OcsFFT.Core
{
    internal static class PhysicalComponentPersistenceTests
    {
        public static void Run()
        {
            PrimitiveRoundTrip();
            InfrastructureRoundTrip();
            AnalogRoundTrip();
            RequiredComponentFields();
            BodyCoordinates();
            PoseCoordinates();
            TerminalInventory();
            PrimitiveIdentity();
            CompetingLaw();
            MissingLaw();
            CoefficientIdentity();
            CoefficientBounds();
            ValidityInventory();
            DriveInventory();
            TimelineAmbiguity();
            BodyMetadata();
            EvidenceMetadata();
            EvidenceEnum();
            EvidenceUncertainty();
            UnknownAndDuplicateFields();
            InvalidRoot();
        }
        private static JsonObject Resistor()
        {
            return Component(FunctionalEditFixture.Passive(),"resistor");
        }
        private static void PrimitiveRoundTrip()
        {
            var graph=FunctionalEditFixture.Passive();
            foreach(var before in graph.Components)
            {
                string encoded=PhysicalAssemblyJson.WriteComponentConstruction(before);
                var restored=PhysicalAssemblyJson.ReadComponentConstruction(encoded);
                Check(PhysicalAssemblyJson.WriteComponentConstruction(restored)==encoded,"portable primitive deterministic roundtrip "+before.Id);
                Check(restored.Id==before.Id,"portable component retains stable identity "+before.Id);
                Check(restored.Primitive==before.Primitive,"portable component retains actual primitive law "+before.Id);
                Check(restored.Terminals.SequenceEqual(before.Terminals),"portable component retains external named node bindings "+before.Id);
                Check(restored.Pose.X==before.Pose.X&&restored.Pose.Y==before.Pose.Y,"portable component retains SI placement "+before.Id);
                Check(restored.SeriesOhms==before.SeriesOhms,"portable component retains finite source/winding resistance "+before.Id);
            }
        }
        private static void InfrastructureRoundTrip()
        {
            var graph=FunctionalEditFixture.Infrastructure();
            var before=graph.Components.Single(part=>part.Infrastructure!=null);
            string encoded=PhysicalAssemblyJson.WriteComponentConstruction(before);
            var restored=PhysicalAssemblyJson.ReadComponentConstruction(encoded);
            Check(restored.Infrastructure!=null,"portable construction retains actual infrastructure law choice");
            Check(AssemblyInfrastructureJson.Write(restored.Infrastructure)==AssemblyInfrastructureJson.Write(before.Infrastructure),
                "portable infrastructure retains every internal node, contact and storage branch");
            Check(restored.Primitive==null&&restored.Analog==null,"infrastructure cannot silently become primitive or unrelated analog package");
            Check(PhysicalAssemblyJson.WriteComponentConstruction(restored)==encoded,"portable infrastructure deterministically roundtrips");
        }
        private static void AnalogRoundTrip()
        {
            var graph=AssemblyAnalogRecipes.Amplifier();
            var before=graph.Components.Single(part=>part.Analog!=null);
            string encoded=PhysicalAssemblyJson.WriteComponentConstruction(before);
            var restored=PhysicalAssemblyJson.ReadComponentConstruction(encoded);
            Check(restored.Analog?.Amplifier!=null,"portable component retains actual independent amplifier model");
            Check(AssemblyAnalogJson.Write(restored.Analog)==AssemblyAnalogJson.Write(before.Analog),"portable analog retains package geometry and full coefficient record");
            Check(restored.Terminals.SequenceEqual(before.Terminals),"portable analog mapping preserves feedback and reference terminals");
            Check(PhysicalAssemblyJson.WriteComponentConstruction(restored)==encoded,"portable analog deterministically roundtrips");
        }
        private static void RequiredComponentFields()
        {
            foreach(string field in new[] {"id","primitive","value","seriesOhms","primitiveBodyMetres","primitiveBodyMaterial",
                "primitiveLeadMaterial","primitiveBodySource","instrumentedJson","coupledJson","drive","environment","poseMetresDegrees","terminals"})
            {
                var record=Resistor();
                record.Remove(field);
                RefuseComponent(record,"required portable component field missing: "+field);
            }
        }
        private static void BodyCoordinates()
        {
            var record=Resistor();
            record["primitiveBodyMetres"]=null;
            RefuseComponent(record,"missing primitive dimensions");
            record=Resistor();
            record["primitiveBodyMetres"]=new JsonArray(.01,.01);
            RefuseComponent(record,"incomplete primitive dimension tuple");
            record=Resistor();
            record["primitiveBodyMetres"]=new JsonArray(.01,.01,.01,.01);
            RefuseComponent(record,"overspecified primitive dimension tuple");
            record=Resistor();
            record["primitiveBodyMetres"][0]=0;
            RefuseComponent(record,"zero retained body length");
            record=Resistor();
            record["primitiveBodyMetres"][2]=.3;
            RefuseComponent(record,"primitive body height outside supported construction");
        }
        private static void PoseCoordinates()
        {
            var record=Resistor();
            record["poseMetresDegrees"]=null;
            RefuseComponent(record,"missing explicit pose");
            record=Resistor();
            record["poseMetresDegrees"]=new JsonArray(0,0,0);
            RefuseComponent(record,"pose requires rotation as well as translation");
            record=Resistor();
            record["poseMetresDegrees"][3]=361;
            RefuseComponent(record,"rotation outside declared pose domain");
            record=Resistor();
            record["poseMetresDegrees"][0]=2;
            RefuseComponent(record,"translation outside retained SI pose support");
        }
        private static void TerminalInventory()
        {
            var record=Resistor();
            record["terminals"]=null;
            RefuseComponent(record,"null complete terminal inventory");
            record=Resistor();
            record["terminals"].AsObject().Remove("P");
            RefuseComponent(record,"missing actual positive terminal mapping");
            record=Resistor();
            record["terminals"]["EXTRA"]="0";
            RefuseComponent(record,"extra terminal cannot extend primitive electrical inventory");
            record=Resistor();
            record["terminals"]["P"]="bad node";
            RefuseComponent(record,"terminal target must remain bounded explicit identifier");
            record=Resistor();
            record["terminals"]["P"]=null;
            RefuseComponent(record,"terminal cannot map to null reference");
        }
        private static void PrimitiveIdentity()
        {
            foreach(string name in new[] {"0","resistor","RESISTOR","Unknown"})
            {
                var record=Resistor();
                record["primitive"]=name;
                RefuseComponent(record,"primitive is exact named law, not numeric/case alias: "+name);
            }
        }
        private static void CompetingLaw()
        {
            var record=Resistor();
            var analog=AssemblyAnalogRecipes.Amplifier().Components.Single(part=>part.Analog!=null).Analog;
            record["analogJson"]=AssemblyAnalogJson.Write(analog);
            RefuseComponent(record,"component cannot carry competing primitive and analog laws");
            record=Resistor();
            var infrastructure=FunctionalEditFixture.Infrastructure().Components.Single(part=>part.Infrastructure!=null).Infrastructure;
            record["infrastructureJson"]=AssemblyInfrastructureJson.Write(infrastructure);
            RefuseComponent(record,"component cannot carry competing primitive and infrastructure equations");
        }
        private static void MissingLaw()
        {
            var record=Resistor();
            record["primitive"]=null;
            record["value"]=null;
            RefuseComponent(record,"portable component requires exactly one retained construction law");
            record=Resistor();
            record["value"]=null;
            RefuseComponent(record,"primitive cannot omit independently attributed coefficient");
        }
        private static void CoefficientIdentity()
        {
            var record=Resistor();
            record["value"]["unit"]="F";
            RefuseComponent(record,"resistance cannot accept capacitance units");
            record=Resistor();
            record["value"]["source"]=null;
            RefuseComponent(record,"coefficient cannot lose provenance");
            record=Resistor();
            record["value"]["value"]="1000";
            RefuseComponent(record,"coefficient cannot coerce number from text");
            record=Resistor();
            record["value"]["value"]=null;
            RefuseComponent(record,"coefficient cannot default null value");
        }
        private static void CoefficientBounds()
        {
            foreach(double value in new[] {0.0,-1,1e-7,1e12+1})
            {
                var record=Resistor();
                record["value"]["value"]=value;
                RefuseComponent(record,"resistance outside actual dimensional support: "+value);
            }
            foreach(double value in new[] {0.0,-1,1e-7,1e9+1})
            {
                var record=Resistor();
                record["seriesOhms"]=value;
                RefuseComponent(record,"independent series coefficient outside support: "+value);
            }
        }
        private static void ValidityInventory()
        {
            var record=Resistor();
            record["value"]["validityMinimum"]=1;
            RefuseComponent(record,"partial primitive validity minimum");
            record=Resistor();
            record["value"]["validityMaximum"]=2000;
            RefuseComponent(record,"partial primitive validity maximum");
            record=Resistor();
            record["value"]["validityMinimum"]=2000;
            record["value"]["validityMaximum"]=3000;
            RefuseComponent(record,"primitive exact value must lie inside explicitly retained validity interval");
        }
        private static void DriveInventory()
        {
            var record=Resistor();
            record["drive"]=null;
            RefuseComponent(record,"component requires explicit source/mechanical drive record");
            record=Resistor();
            record["environment"]=null;
            RefuseComponent(record,"component requires explicit prescribed environment record");
            record=Resistor();
            record["drive"]["source"]=null;
            RefuseComponent(record,"drive requires independent attribution");
            record=Resistor();
            record["environment"]["before"]=null;
            RefuseComponent(record,"environment cannot infer missing numeric boundary");
        }
        private static void TimelineAmbiguity()
        {
            var record=Resistor();
            record["drive"]["timeline"]=new JsonArray(new JsonArray(.0005,2));
            record["drive"]["during"]=1;
            RefuseComponent(record,"timeline cannot also carry competing pulse amplitude");
            record=Resistor();
            record["drive"]["timeline"]=new JsonArray(new JsonArray(.0005,2));
            record["drive"]["off"]=1;
            RefuseComponent(record,"timeline cannot also carry competing pulse time bounds");
            record=Resistor();
            record["drive"]["timeline"]=new JsonArray(new JsonArray(.0005,2,3));
            RefuseComponent(record,"source timeline edge tuple has exactly time and value");
            record=Resistor();
            record["drive"]["timeline"]=new JsonArray();
            RefuseComponent(record,"explicit empty timeline cannot silently mean constant pulse law");
        }
        private static void BodyMetadata()
        {
            var record=Resistor();
            record["primitiveBodyMaterial"]=" ";
            RefuseComponent(record,"body material cannot be whitespace");
            record=Resistor();
            record["primitiveLeadMaterial"]=new string('a',301);
            RefuseComponent(record,"lead material description is bounded");
            record=Resistor();
            record["primitiveBodySource"]=null;
            RefuseComponent(record,"independent body evidence cannot be inferred from electrical value");
        }
        private static void EvidenceMetadata()
        {
            foreach(string field in new[] {"reference","page","revision"})
            {
                var record=Resistor();
                record["primitiveBodySource"][field]=new string('a',field=="reference"?4001:1001);
                RefuseComponent(record,"bounded physical body evidence metadata: "+field);
            }
            var missing=Resistor();
            missing["primitiveBodySource"]["reference"]=" ";
            RefuseComponent(missing,"body provenance requires explicit nonblank attribution");
        }
        private static void EvidenceEnum()
        {
            foreach(string kind in new[] {"5","userdefined","Unknown",null})
            {
                var record=Resistor();
                record["primitiveBodySource"]["kind"]=kind;
                RefuseComponent(record,"body evidence source kind must be exact named source: "+kind);
            }
        }
        private static void EvidenceUncertainty()
        {
            foreach(double uncertainty in new[] {-1.0,100.01})
            {
                var record=Resistor();
                record["primitiveBodySource"]["uncertaintyPercent"]=uncertainty;
                RefuseComponent(record,"uncertainty outside explicit percentage support");
            }
            var estimated=Resistor();
            estimated["primitiveBodySource"]["kind"]="Estimated";
            estimated["primitiveBodySource"]["uncertaintyPercent"]=null;
            RefuseComponent(estimated,"estimated package evidence cannot omit quantified uncertainty");
        }
        private static void UnknownAndDuplicateFields()
        {
            var record=Resistor();
            record["unknownLaw"]="ignored";
            RefuseComponent(record,"portable component cannot silently ignore unknown fields");
            record=Resistor();
            record["drive"]["unknown"]="ignored";
            RefuseComponent(record,"nested drive cannot silently ignore unknown fields");
            string text=Resistor().ToJsonString();
            string duplicate="{\"id\":\"other\","+text.Substring(1);
            SelfTestHost.CheckThrows<ArgumentException>(()=>PhysicalAssemblyJson.ReadComponentConstruction(duplicate),"duplicate portable component identity refused");
            duplicate=text.Replace("\"seriesOhms\":","\"seriesOhms\":1,\"seriesOhms\":");
            SelfTestHost.CheckThrows<ArgumentException>(()=>PhysicalAssemblyJson.ReadComponentConstruction(duplicate),"duplicate portable component scalar refused");
        }
        private static void InvalidRoot()
        {
            foreach(string text in new[] {null,""," ","null","[]","1","{} trailing","{"})
                SelfTestHost.CheckThrows<ArgumentException>(()=>PhysicalAssemblyJson.ReadComponentConstruction(text),"portable component requires complete strict object JSON");
            SelfTestHost.CheckThrows<ArgumentException>(()=>PhysicalAssemblyJson.ReadComponentConstruction(new string(' ',1048577)),"portable component import size bounded");
            SelfTestHost.CheckThrows<ArgumentNullException>(()=>PhysicalAssemblyJson.WriteComponentConstruction(null),"portable component export requires actual construction");
        }
    }
}
