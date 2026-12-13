using System;
using System.Linq;
using Enf.OcsFFT.Core.Lab.Analysis;
using Enf.OcsFFT.Core.Lab.Domain;
using Enf.OcsFFT.Core.Lab.Solver;

namespace Enf.OcsFFT.Core
{
    internal static class LayeredCapacitorTests
    {
        private static readonly Provenance Fixture=new Provenance(SourceKind.UserDefined,"Synthetic layered-capacitor fixture, not manufacturer evidence");
        public static void Run()
        {
            ParameterMetadata();
            foreach(var template in PartLibrary.All.Where(t=>LayeredCapacitorModel.Supports(t.Definition.Value))) Inspect(template);
            var disc=LayeredCapacitorModel.Educational("capacitor.ceramic.c0g.generic");
            Reject(()=>disc.With("gaps",2,Fixture),"coated disc cannot fabricate a multilayer inventory");
            Reject(()=>disc.With("dielectricThickness",.001,Fixture),"parallel-field aspect boundary enforced");
            Reject(()=>LayeredCapacitorModel.Educational("capacitor.mlcc.x7r.carrier.educational").With("maximumFrequency",1e8,Fixture),"uniform sheet-current bandwidth cannot be extended by a declared label");
            Reject(()=>disc.ValidatePrimary(ParameterSpec.Exact("C","F",disc.CapacitanceFarads,Fixture)),"numeric C match does not discard material frequency limits");
            Reject(()=>disc.CheckAmbient(71),"zero ambient coefficient does not erase the explicit material interval");
            var mica=LayeredCapacitorModel.Educational("capacitor.mica.educational");
            var twice=mica.With("gaps",mica.Gaps*2,Fixture);
            Close(twice.CapacitanceFarads,2*mica.CapacitanceFarads,1e-24,"parallel dielectric count scales C linearly");
            SelfTestHost.Check(twice.ResistanceOhms<mica.ResistanceOhms,"more parallel gaps change sheet current weighting instead of retaining unrelated ESR");
            var inputs=mica.Parameters.ToDictionary(p=>p.Name,p=>p,StringComparer.Ordinal);
            inputs["relativePermittivity"].ValidWithinFrequency(100,1000);
            var bounded=new LayeredCapacitorModel(mica.Definition,inputs);
            SelfTestHost.Check(bounded.Primary().FrequencyValidity.Min==100&&bounded.Resistance().FrequencyValidity.Max==1000,"derived C/ESR intersect attributed input frequency limits");
            Reject(()=>bounded.CheckFrequency(99),"retained positive-frequency lower boundary enforced");
            Reject(()=>bounded.CheckFrequency(1001),"retained upper frequency boundary enforced");
            var carrier=LayeredCapacitorModel.Educational("capacitor.mlcc.x7r.carrier.educational");
            var templateCarrier=Template(carrier.Definition);
            Reject(()=>carrier.With("gaps",256,Fixture).With("dielectricThickness",20e-6,Fixture).ValidatePackage(templateCarrier.Footprint),"flat carrier stack thickness must fit vertical chip allowance, not carrier board width");
            var thinner=carrier.With("dielectricThickness",carrier["dielectricThickness"].Typ*.5,Fixture);
            Close(thinner.CapacitanceFarads,carrier.CapacitanceFarads*2,1e-22,"half gap doubles zero-field C at fixed inventory and overlap");
            Close(thinner.MakeStorage().Knee.Typ,carrier.MakeStorage().Knee.Typ*.5,1e-14,"fixed material knee FIELD follows changed thickness, not a stale voltage-knee label");
            var passive=templateCarrier.NewValue().Passive;
            var foreignStorage=new NonlinearStorageModel(ElementKind.Capacitor,ParameterSpec.Exact("knee","V",1,Fixture),
                ParameterSpec.Exact("residualFraction","1",.5,Fixture),ParameterSpec.Exact("maximumAbsoluteState","V",5,Fixture));
            Reject(()=>new PassiveModel(ElementKind.Capacitor,"Synthetic mismatch",false,passive.Parameters.ToDictionary(p=>p.Name,p=>p,StringComparer.Ordinal),
                temperature:passive.Temperature,nonlinearStorage:foreignStorage,layered:carrier),"independent dielectric curve cannot silently override geometry-owned field scaling");
        }
        private static void ParameterMetadata()
        {
            var owner=new ComponentInstanceId("metadata");
            var provenance=new Provenance(SourceKind.UserDefined,"Synthetic dimension/receipt fixture","p.2 fig.3",null,"fixture-revision-1");
            var parameter=ParameterSpec.Exact("R","ohm",10,provenance).ValidWithin(0,100).ValidWithinFrequency(10,20);
            var project=new LabProject();
            project.Values.Set(owner,new PartValue(parameter));
            string json=project.ToJson();
            var loaded=LabProject.FromJson(json);
            PartValue value=null;
            SelfTestHost.Check(loaded.Ok&&loaded.Project.Values.TryGet(owner,out value),"parameter dimension metadata round trip loads");
            if(value==null) return;
            SelfTestHost.Check(value.Primary.Validity.Min==0&&value.Primary.Validity.Max==100&&value.Primary.Validity.Unit=="ohm","value validity remains in the parameter dimension");
            SelfTestHost.Check(value.Primary.FrequencyValidity.Min==10&&value.Primary.FrequencyValidity.Max==20&&value.Primary.FrequencyValidity.Unit=="Hz","frequency validity survives separately from value validity");
            SelfTestHost.Check(value.Primary.Provenance.PageOrFigure=="p.2 fig.3"&&value.Primary.Provenance.Revision=="fixture-revision-1","precise attribution page/revision is not discarded on save/load");
            SelfTestHost.Check(loaded.Project.ToJson()==json,"parameter interval/receipt save-load-save is stable");
            SelfTestHost.Check(!LabProject.FromJson(json.Replace("\"quantity\":\"frequency\"","\"quantity\":\"resistance\"")).Ok,"wrong-dimensional frequency range refused");
            SelfTestHost.Check(!LabProject.FromJson(json.Replace("\"min\":10,\"max\":20","\"min\":0,\"max\":20")).Ok,"frequency range cannot silently acquire a DC lower bound");
            SelfTestHost.Check(!LabProject.FromJson(json.Replace("\"quantity\":\"frequency\"","\"quantity\":\"frequency\",\"quantity\":\"frequency\"")).Ok,"duplicate validity dimension field refused");
        }
        private static PartTemplate Template(string id) => PartLibrary.Find(new ComponentDefinitionId(id));
        private static void Inspect(PartTemplate template)
        {
            var value=template.NewValue();
            var model=value.Passive.Layered;
            SelfTestHost.Check(model!=null,"supported capacitor owns explicit layer/material inventory");
            model.ValidatePrimary(value.Primary);
            model.RequireResistance(value.Passive["seriesR"]);
            model.RequireMaterial(value.Passive.Temperature,value.Passive.NonlinearStorage);
            var geometry=LayeredCapacitorGeometry.Create(model,template.Footprint);
            SelfTestHost.Check(geometry.Layers.Count==2*model.Gaps+1,"N gaps have exactly N+1 alternating electrodes");
            double first=0,second=0,weights=0;
            foreach(var layer in geometry.Layers.Where(l=>l.IsElectrode))
            {
                double current=geometry.CollectorCurrentFraction(layer);
                if(layer.FirstTerminal) first+=current; else second+=current;
                weights+=current*current;
            }
            Close(first,1,1e-14,"first collector carries total normalized current");
            Close(second,1,1e-14,"second collector carries total normalized current");
            Close(weights,(4.0*model.Gaps-2)/(model.Gaps*(double)model.Gaps),1e-14,"outer/interior collector weights close sheet dissipation");
            Close(geometry.Layers.Last().High,model.StackThickness*.5,1e-15,"actual cumulative inventory closes retained stack envelope");
            if(model.IsCarrier)
            {
                var bottom=geometry.ToPackage(0,-model.StackThickness*.5,0);
                Close(bottom.Z,-template.Footprint.BodyHeightM*.3+geometry.CarrierStandOff,1e-18,"flat MLCC inventory is seated above the actual carrier top, not floating at an arbitrary package center");
                var edge=geometry.ToPackage(0,0,geometry.HalfWidth);
                Close(edge.Y,geometry.HalfWidth,0,"carrier rigid orientation maps active width to board width");
            }
            var curve=LayeredCapacitorCharacteristic.Create(template,value,25,1,.1,.001,17);
            var law=value.Passive.NonlinearStorage;
            foreach(var row in curve.VoltagePoints)
            {
                double expectedCharge=law?.Storage(model.CapacitanceFarads,row.ImposedInternalVolts)??model.CapacitanceFarads*row.ImposedInternalVolts;
                double expectedEnergy=law?.Energy(model.CapacitanceFarads,row.ImposedInternalVolts)??.5*model.CapacitanceFarads*row.ImposedInternalVolts*row.ImposedInternalVolts;
                Close(row.ChargeCoulombs,expectedCharge,1e-20,"imposed charge follows integrated material law");
                Close(row.FieldEnergyJoules,expectedEnergy,1e-20,"imposed energy follows integrated differential law");
            }
            foreach(var row in curve.AcPoints)
                Close(row.SheetLossWatts+row.ContactLossWatts,row.TangentCurrentRmsAmps*row.TangentCurrentRmsAmps*model.ResistanceOhms,1e-20,"conditional main-tangent sheet/contact loss closes to ESR power");
            if(law!=null)
            {
                double v=law.Knee.Typ,h=v*1e-5,c=model.CapacitanceFarads;
                Close((law.Storage(c,v+h)-law.Storage(c,v-h))/(2*h),law.Differential(c,v),c*1e-8,"stored Q derivative is the stamped differential capacitance");
                Close((law.Energy(c,v+h)-law.Energy(c,v-h))/(2*h),v*law.Differential(c,v),c*v*1e-8,"stored field energy derivative is V*dQ/dV");
                SelfTestHost.Check(law.Storage(c,v)/v>law.Differential(c,v),"nonlinear Q/V is not mislabeled as differential capacitance");
            }
            Persistence(template,value);
            Endpoint(template,value,25);
            Endpoint(template,value,50);
        }
        private static void Persistence(PartTemplate template,PartValue value)
        {
            var owner=new ComponentInstanceId("clayer");
            var project=new LabProject();
            project.Graph.AddComponent(owner,template.Definition,"C layer");
            project.Graph.SetPins(owner,template.Pins);
            project.Values.Set(owner,value);
            string json=project.ToJson();
            var loaded=LabProject.FromJson(json);
            PartValue restored=null;
            SelfTestHost.Check(loaded.Ok&&loaded.Project.Values.TryGet(owner,out restored),"schema39 explicit layered construction round trip");
            if(restored!=null)
            {
                foreach(string key in value.Passive.Layered.Keys) Close(restored.Passive.Layered[key].Typ,value.Passive.Layered[key].Typ,0,"attributed layer/material input survives round trip: "+key);
                restored.Passive.Layered.RequireMaterial(restored.Passive.Temperature,restored.Passive.NonlinearStorage);
            }
            SelfTestHost.Check(!LabProject.FromJson(json.Replace("parallel-gap-sheet-current-v1","unknown-layer-law")).Ok,"unknown layer law refused");
            SelfTestHost.Check(!LabProject.FromJson(json.Replace("\"settings\":{","\"settings\":{},\"settings\":{")).Ok,"duplicate nested physical record refused");
            var parameters=value.Passive.Parameters.ToDictionary(p=>p.Name,p=>p,StringComparer.Ordinal);
            project.Values.Set(owner,new PartValue(ParameterSpec.Exact("C","F",.000123,Fixture),passive:new PassiveModel(ElementKind.Capacitor,"Synthetic legacy",false,parameters)));
            var migrated=LabProject.FromJson(project.ToJson().Replace("\"schemaVersion\": "+LabProject.CurrentSchemaVersion,"\"schemaVersion\": 38"));
            PartValue old=null;
            SelfTestHost.Check(migrated.Ok&&migrated.Project.Values.TryGet(owner,out old)&&old.Passive.Layered==null&&old.Primary.Typ==.000123,"legacy equivalent migrates without an invented layer fit");
        }
        private static void Endpoint(PartTemplate template,PartValue value,double ambient)
        {
            var owner=new ComponentInstanceId("clayer");
            var a=new NetId("a"); var b=new NetId("b");
            var graph=new CircuitGraph(); graph.AddNet(a,false); graph.AddNet(b,true);
            var values=new ValueMap(); values.Set(owner,value);
            var network=PassiveNetwork.Compile(graph,new[] {new LabElement(owner,ElementKind.Capacitor,a,b,value.Primary)},values,ambient);
            var main=network.Elements.Single(e=>e.Owner.Value=="$passive.clayer.main");
            var series=network.Elements.Single(e=>e.Owner.Value=="$passive.clayer.rs");
            double voltage=.25,current=.003;
            var law=value.Passive.NonlinearStorage;
            double energy=law?.Energy(main.Primary.Typ,voltage)??.5*main.Primary.Typ*voltage*voltage;
            var field=new TransientBranchState(main.Owner,main.NetA,main.NetB,1,voltage,.001,energy,true,kind:ElementKind.Capacitor);
            var loss=new TransientBranchState(series.Owner,series.NetA,series.NetB,1,current*series.Primary.Typ,current,0,false,kind:ElementKind.Resistor);
            var run=new TransientResult {Ok=true,Time=new[] {1.0},BranchStates=new[] {field,loss}};
            if(law!=null) run.NonlinearStorageByComponent.Add(owner,new NonlinearStorageReadback(network.StorageBindings.Single(),voltage));
            var endpoint=LayeredCapacitorEndpoint.Inspect(owner,template,value,ambient,network.Elements,network.StorageBindings,run);
            Close(endpoint.AcceptedEnergy,energy,0,"accepted layer field energy retained");
            Close(endpoint.AcceptedMainCurrent.Value,.001,0,"main current is not replaced by series current");
            Close(endpoint.AcceptedSeriesPower,current*current*series.Primary.Typ,1e-18,"accepted sheet/contact loss closes independently");
            run.Time=new[] {2.0};
            Reject(()=>LayeredCapacitorEndpoint.Inspect(owner,template,value,ambient,network.Elements,network.StorageBindings,run),"stale accepted layer state refused");
            run.Time=new[] {1.0};
            if(law!=null)
            {
                run.NonlinearStorageByComponent.Clear();
                Reject(()=>LayeredCapacitorEndpoint.Inspect(owner,template,value,ambient,network.Elements,network.StorageBindings,run),"missing accepted material state cannot be replaced with a current nominal curve");
            }
        }
        private static void Close(double actual,double expected,double tolerance,string detail)
        {
            SelfTestHost.Check(double.IsFinite(actual)&&Math.Abs(actual-expected)<=tolerance,detail);
        }
        private static void Reject(Action action,string detail)
        {
            bool refused=false;
            try { action(); }
            catch(Exception ex) when(ex is ArgumentException||ex is InvalidOperationException) { refused=true; }
            SelfTestHost.Check(refused,detail);
        }
    }
}
