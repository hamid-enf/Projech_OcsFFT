using System;
using System.Collections.Generic;
using System.Text;
using System.Text.Json;
using Enf.OcsFFT.Core.Lab.Domain;
using Enf.OcsFFT.Core.Lab.Parts;

namespace Enf.OcsFFT.Core
{
    internal static class DiscreteSourceTests
    {
        public static void Run()
        {
            var definition=DiscreteSourceDefinition.Parse(Fixture());
            SelfTestHost.Check(!definition.ManufacturerAuthenticated,"owner source assertion never becomes manufacturer authentication");
            var original=definition.CreateValue();
            SelfTestHost.Check(definition.HasOriginalElectricalValues(original),"source definition creates its declared coefficients");
            SelfTestHost.Check(DiscreteSourceComparison.Inspect(original).Matches,"detailed comparison agrees with initial numeric identity");
            var changed=new PartValue(ParameterSpec.Exact("R","ohm",1200,new Provenance(SourceKind.UserDefined,"fixture edit")),passive:original.Passive,sourceDefinition:definition);
            SelfTestHost.Check(!definition.HasOriginalElectricalValues(changed),"editing nominal keeps binding but removes original numeric claim");
            SelfTestHost.Check(!DiscreteSourceComparison.Inspect(changed).Matches,"changed primary appears in parameter comparison");
            SelfTestHost.Check(DiscreteSourceComparison.Inspect(changed).ChangedParameterCount==1,"one primary record changed");
            var shelf=new DiscreteSourceShelf();
            SelfTestHost.Check(shelf.Import(Fixture())==1,"single source import adds one identity");
            SelfTestHost.Check(shelf.Import(Fixture())==0,"identical import is idempotent");
            SelfTestHost.Check(shelf.Search(DiscreteFamily.Resistor,"fixture-r-01").Count==1,"exact ordering number is searchable within family");
            var copy=new DiscreteSourceShelf();
            copy.Import(shelf.Export());
            SelfTestHost.Check(copy.Count==1&&copy.Find(definition.Identity).Definition.Sha256==definition.Sha256,"shelf export retains canonical source definition");
            Reject(()=>shelf.Import(Fixture(1200)),"conflicting source revision is not silently overwritten");
            SelfTestHost.Check(shelf.Count==1,"conflict leaves shelf unchanged");
            string duplicate="{\"shelfVersion\":1,\"definitions\":["+Fixture()+","+Fixture()+"]}";
            Reject(()=>new DiscreteSourceShelf().Import(duplicate),"duplicate exact ordering identity rejected in batch");
            Reject(()=>DiscreteSourceDefinition.Parse(Fixture().Replace("\"schemaVersion\":1","\"schemaVersion\":2")),"source definition future version rejected");
            Reject(()=>DiscreteSourceDefinition.Parse(Fixture().Replace("\"manufacturer\":","\"unexpected\":0,\"manufacturer\":")),"unknown extraction fields are not silently ignored");
            Reject(()=>definition.RequireBase(new ComponentDefinitionId("capacitor.ceramic.x7r")),"source base substitution refused");
            byte[] lfs=Encoding.ASCII.GetBytes("version https://git-lfs.github.com/spec/v1\noid sha256:123\nsize 1000\n");
            string hash=Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(lfs)).ToLowerInvariant();
            var check=DiscreteDocumentCheck.FromBytes(lfs,hash);
            SelfTestHost.Check(check.Matches&&check.LooksLikeLfsPointer&&check.Status.StartsWith("REJECTED",StringComparison.Ordinal),"matching digest does not promote LFS pointer to document evidence");
            var preview=DiscreteSourcePreview.Sweep(original,1,1000000,9);
            SelfTestHost.Check(preview.Points.Count==9&&preview.Points[0].FrequencyHz==1&&preview.Points[8].FrequencyHz==1000000,"source preview preserves exact requested endpoints");
            SelfTestHost.Check(!preview.Modified&&DiscreteSourcePreview.Sweep(changed,1,1000,3).Modified,"source preview labels modified electrical model");
            Reject(()=>DiscreteSourcePreview.Sweep(original,0,1000,3),"log preview refuses nonpositive lower bound");
            var project=Project(definition,original);
            var component=project.Graph.Component(new ComponentInstanceId("r1"));
            var resolved=PartLibrary.Resolve(component,project.Values);
            SelfTestHost.Check(resolved.Footprint.PinPitchM==definition.Footprint.PinPitchM&&resolved.Footprint.BodyLengthM==definition.Footprint.BodyLengthM,"instance resolver uses declared source geometry rather than generic fallback");
            SelfTestHost.Check(resolved.Label.Contains("FIXTURE-R-01")&&resolved.TechnologyName.Contains("declared coefficients"),"resolved placed template identifies exact ordering assertion and unchanged model state");
            project.Values.Set(component.Id,changed);
            SelfTestHost.Check(PartLibrary.Resolve(component,project.Values).TechnologyName.Contains("MODIFIED"),"resolved placed template labels edited electrical coefficients");
            project.Values.Set(component.Id,original);
            var originalDefinition=component.Definition;
            component.Definition=new ComponentDefinitionId("resistor.carbon-film");
            Reject(()=>project.ToJson(),"unseated source-bound component cannot save under a substituted definition");
            component.Definition=originalDefinition;
            var originalPins=new List<PinDefinition>(component.Pins);
            project.Graph.SetPins(component.Id,new[] {originalPins[1],originalPins[0]});
            Reject(()=>project.ToJson(),"ordered pin substitution cannot change source orientation on save");
            project.Graph.SetPins(component.Id,originalPins);
            string json=project.ToJson();
            var loaded=LabProject.FromJson(json);
            SelfTestHost.Check(loaded.Project!=null,"source-bound project loads");
            if(loaded.Project!=null)
            {
                PartValue restored;
                SelfTestHost.Check(loaded.Project.Values.TryGet(new ComponentInstanceId("r1"),out restored)&&restored.SourceDefinition!=null,"source record survives project save/load");
                if(restored?.SourceDefinition!=null)
                    SelfTestHost.Check(restored.SourceDefinition.Sha256==definition.Sha256,"source record canonical digest survives save/load");
                var audit=DiscreteSourceAudit.Inspect(loaded.Project);
                SelfTestHost.Check(audit.Items.Count==1&&audit.ModifiedCount==0&&audit.UnplacedCount==1,"audit distinguishes source binding from physical placement");
            }
            project.Values.Set(new ComponentInstanceId("r1"),changed);
            SelfTestHost.Check(DiscreteSourceAudit.Inspect(project).ModifiedCount==1,"source audit counts modified electrical models");
        }
        private static LabProject Project(DiscreteSourceDefinition definition,PartValue value)
        {
            var project=new LabProject();
            var template=PartLibrary.Find(new ComponentDefinitionId(definition.BaseDefinition));
            var component=project.Graph.AddComponent(new ComponentInstanceId("r1"),template.Definition,"R1");
            project.Graph.SetPins(component.Id,template.Pins);
            project.Values.Set(component.Id,value);
            return project;
        }
        private static void Reject(Action action,string message)
        {
            bool rejected=false;
            try { action(); }
            catch(ArgumentException) { rejected=true; }
            SelfTestHost.Check(rejected,message);
        }
        internal static string Fixture(double nominal=1000)
        {
            var coefficients=new Dictionary<string,double>();
            foreach(string key in PassiveModel.Keys) coefficients[key]=0;
            return JsonSerializer.Serialize(new
            {
                schemaVersion=1,manufacturer="SYNTHETIC TEST ONLY",partNumber="FIXTURE-R-01",baseDefinition="resistor.metal-film",
                technology="Synthetic axial resistor extraction",conditions="Test fixture only; not commercial data",
                limitations="Not a real device, never ship as a qualified catalog record",revision="fixture-1",permission="Synthetic fixture owned by test author",
                electricalSource=new {url="https://example.invalid/electrical",sha256=new string('a',64),locator="Synthetic fixture"},
                mechanicalSource=new {url="https://example.invalid/mechanical",sha256=new string('b',64),locator="Synthetic fixture"},
                geometry=new {package="FIXTURE-AXIAL",style="Axial",bodyLengthMm=6.0,bodyWidthMm=2.0,bodyHeightMm=2.0,placementPitchMm=10.0,leadDiameterMm=0.5},
                electrical=new {minimum=nominal,nominal,maximum=nominal,unit="ohm",emission=0.0,seriesResistance=0.0,passiveCoefficients=coefficients,leakageAcrossPrimary=false}
            });
        }
    }
}
