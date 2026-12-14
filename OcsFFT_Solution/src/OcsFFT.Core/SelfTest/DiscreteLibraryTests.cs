using System;
using System.Collections.Generic;
using System.Text;
using Enf.OcsFFT.Core.Lab.Analysis;
using Enf.OcsFFT.Core.Lab.Domain;
using Enf.OcsFFT.Core.Lab.Parts;
using Enf.OcsFFT.Core.Lab.Solver;

namespace Enf.OcsFFT.Core
{
    // Source fixtures registered for owner execution, not executed by agent.
    internal static class DiscreteLibraryTests
    {
        public static void Run()
        {
            var ids=new HashSet<string>(StringComparer.Ordinal);
            foreach(var template in PartLibrary.All)
            {
                SelfTestHost.Check(ids.Add(template.Definition.Value),"discrete catalog stable definitions are unique");
                if(template.IsSource) continue;
                var family=DiscretePartSelection.FamilyOf(template);
                SelfTestHost.Check(DiscretePartSelection.Models(family).Count>0,"each supported discrete belongs to its selectable family");
                var value=template.NewValue();
                SelfTestHost.Check(value.Primary!=null,"every placeable discrete has an explicit default primary");
                var profile=DiscreteLibraryProfiles.Find(template.Definition.Value);
                if(profile==null) continue;
                SelfTestHost.Check(!profile.HasManufacturerOrderingCode&&profile.PartNumber==null,"generic physical technology is never relabeled as a manufacturer ordering code");
                if(value.Magnetic!=null)
                {
                    SelfTestHost.Check(template.Pins.Count==value.Magnetic.WindingCount*2,"magnetic catalog keeps all independently connected winding ends");
                    continue;
                }
                if(!template.IsDiode)
                {
                    SelfTestHost.Check(value.Passive!=null&&value.Passive.Technology.Contains(profile.Technology),"new physical subtype carries its own explicit equivalent into placement");
                    if(value.Passive.NonlinearStorage==null&&value.Passive.Temperature==null)
                    {
                        var z=DiscreteImpedancePreview.AtFrequency(value,Math.Min(1000,value.Passive.Construction?["maximumFrequency"].Typ??value.Passive.DoubleLayer?["maximumFrequency"].Typ??value.Passive.Oxide?["maximumFrequency"].Typ??value.Passive.FilmRoll?["maximumFrequency"].Typ??1000));
                        SelfTestHost.Check(z.OpenCircuit||z.MagnitudeOhms.HasValue,"nominal equivalent has explicit finite/open impedance representation");
                    }
                    else SelfTestHost.CheckThrows<ArgumentException>(()=>DiscreteImpedancePreview.AtFrequency(value,1000),"nonlinear/temperature models are not silently linearized in nominal preview");
                    var ideal=profile.CreatePassive(true);
                    foreach(var coefficient in ideal.Parameters) SelfTestHost.Check(coefficient.Typ==0,"explicit ideal subtype disables every parasitic coefficient");
                }
                else
                {
                    SelfTestHost.Check(value.Source.Typ>0&&value.SeriesResistance.Typ>=0&&(value.Junction?.SymmetricBreakdown==true?template.Pins[1].Name=="2":(value.Junction?.Rgb!=null?template.Pins[1].Name=="common":template.Pins[1].Name=="cathode")),"each diode/LED subtype retains forward model and pin-2 cathode identity");
                }
            }
            SelfTestHost.Check(DiscretePartSelection.Models(DiscreteFamily.Capacitor).Count>=5,"capacitor family includes ceramic, film, bead and can choices");
            SelfTestHost.Check(DiscretePartSelection.Models(DiscreteFamily.Inductor).Count>=3,"inductor family includes axial, drum and toroid choices");
            SourceTopology();
            Cues();
        }
        private const string Source="* Synthetic source, not manufacturer data\n.subckt FIXTURE_22uF 1 2\nRser 1 3 4\nLser 2 4 2e-9\nC1 3 4 22e-6\nRpar 3 4 100\n.ends FIXTURE_22uF\n";
        private static PartValue Extract(string source=Source)
        {
            return LocalCapacitorModel.Parse(Encoding.UTF8.GetBytes(source)).Extract("FIXTURE_22uF","Synthetic fixture","https://example.org/source","fixture-1","Synthetic source only");
        }
        private static void SourceTopology()
        {
            var value=Extract();
            SelfTestHost.Check(value.Primary.Typ==22e-6&&value.Passive.LeakageAcrossPrimary,"native literal capacitance and inner-leakage topology are retained");
            SelfTestHost.Check(value.Primary.Provenance.Source==SourceKind.UserDefined&&value.Primary.Provenance.Reference.Contains("SHA-256"),"owner-supplied source extraction keeps byte receipt without automatic verification");
            var dc=DiscreteImpedancePreview.AtFrequency(value,0);
            SelfTestHost.Check(dc.Ohms.HasValue&&dc.Ohms.Value.Real==104&&dc.Ohms.Value.Imaginary==0,"inner leakage DC impedance includes the series resistance, not external-terminal leakage");
            var id=new ComponentInstanceId("c");
            var a=new NetId("a"); var b=new NetId("b");
            var graph=new CircuitGraph(); graph.AddNet(a,false); graph.AddNet(b,true);
            var values=new ValueMap(); values.Set(id,value);
            var network=PassiveNetwork.Compile(graph,new[] {new LabElement(id,ElementKind.Capacitor,a,b,value.Primary)},values,25);
            LabElement primary=null,leakage=null;
            foreach(var element in network.Elements)
            {
                if(element.Owner.Value=="$passive.c.main") primary=element;
                if(element.Owner.Value=="$passive.c.rp") leakage=element;
            }
            SelfTestHost.Check(primary!=null&&leakage!=null&&primary.NetA==leakage.NetA&&primary.NetB==leakage.NetB&&leakage.NetA!=a,"actual compiler keeps imported Rpar across primary capacitor, behind series parasitics");
            var project=new LabProject(); project.Values.Set(id,value);
            string json=project.ToJson(); var loaded=LabProject.FromJson(json); PartValue restored=null;
            bool present=loaded.Ok&&loaded.Project.Values.TryGet(id,out restored);
            SelfTestHost.Check(present&&restored.Passive.LeakageAcrossPrimary&&loaded.Project.ToJson()==json,"inner-leakage topology and source provenance roundtrip without source reimport");
            string old=new LabProject().ToJson().Replace("\"schemaVersion\": "+LabProject.CurrentSchemaVersion,"\"schemaVersion\": 25");
            SelfTestHost.Check(LabProject.FromJson(old).Ok,"schema-25 migration retains legacy external-leakage semantics");
            Reject(Source.Replace("Rpar 3 4","Rpar 1 2"),"different shunt topology is refused rather than approximated");
            Reject(Source.Replace("22e-6","22u"),"unsupported numeric suffix is refused rather than guessed");
            Reject(Source.Replace("Rser 1 3 4","Rser 1 3 {R}"),"source expressions are never executed");
            Reject(Source.Replace(".ends FIXTURE_22uF","B1 1 2 V=1\n.ends FIXTURE_22uF"),"extra behavioral element cannot disappear from source extraction");
        }
        private static void Reject(string text,string reason)
        {
            bool refused=false;
            try { Extract(text); }
            catch(ArgumentException) { refused=true; }
            SelfTestHost.Check(refused,reason);
        }
        private static void Cues()
        {
            var template=PartLibrary.Find(new ComponentDefinitionId("capacitor.tantalum.generic"));
            var item=new BenchElectricalVisualItem("c",BenchVisualTargetKind.Component,"positive → negative",-.1,null,5,.02,"Synthetic endpoint");
            var cue=new DiscreteElectricalCue(template,item);
            SelfTestHost.Check(cue.ReversePolarizedVoltage==true&&cue.CurrentState.Contains("undetermined"),"tantalum reverse polarity is explicit and unknown current never becomes zero");
            var led=PartLibrary.Find(new ComponentDefinitionId("led.green.generic"));
            item=new BenchElectricalVisualItem("d",BenchVisualTargetKind.Component,"anode → cathode",2,0,5,.02,"Synthetic endpoint");
            cue=new DiscreteElectricalCue(led,item);
            SelfTestHost.Check(cue.ForwardLedCurrent==false&&cue.CurrentState.Contains("exact zero"),"green LED family uses original numeric zero rather than voltage-based light inference");
        }
    }
}
