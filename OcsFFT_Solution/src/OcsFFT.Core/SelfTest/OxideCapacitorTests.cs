using System;
using System.Linq;
using Enf.OcsFFT.Core.Lab.Analysis;
using Enf.OcsFFT.Core.Lab.Domain;
using Enf.OcsFFT.Core.Lab.Solver;

namespace Enf.OcsFFT.Core
{
    internal static class OxideCapacitorTests
    {
        private static readonly Provenance Fixture=new Provenance(SourceKind.UserDefined,"Synthetic oxide fixture, not manufacturer qualification");
        public static void Run()
        {
            foreach(var template in PartLibrary.All.Where(t=>OxideCapacitorModel.Supports(t.Definition.Value))) Inspect(template);
            var pellet=OxideCapacitorModel.Educational("capacitor.tantalum.generic");
            var thicker=pellet.With("oxideThickness",pellet["oxideThickness"].Typ*2,Fixture);
            Close(thicker.CapacitanceFarads,pellet.CapacitanceFarads*.5,1e-20,"thicker oxide reduces storage through epsilon A/d");
            Close(thicker.LeakageOhms,pellet.LeakageOhms*2,1e-8,"thicker oxide changes the actual internal leakage branch");
            Close(thicker.ResistanceOhms,pellet.ResistanceOhms,0,"oxide thickness alone does not invent conducting-phase resistivity changes");
            var polymer=OxideCapacitorModel.Educational("capacitor.tantalum.polymer.carrier.educational");
            SelfTestHost.Check(polymer.TransportResistance<pellet.TransportResistance,"explicit polymer conducting-phase input, not just finish color, changes transport ESR");
            Reject(()=>pellet.With("maximumFrequency",1e7,Fixture),"porous transport ceiling cannot be extended by a declared bandwidth label");
            Reject(()=>pellet.With("surfaceDensity",1e8,Fixture),"thin effective oxide-volume approximation refuses excessive surface coating");
            Reject(()=>pellet.ValidatePrimary(ParameterSpec.Exact("C","F",pellet.CapacitanceFarads,Fixture)),"matching C cannot discard retained material frequency interval");
            var roll=OxideCapacitorModel.Educational("capacitor.electrolytic.axial.educational");
            Close(roll.CollectorResistance,roll["metalResistivity"].Typ*(roll.FoilLength+roll.ReturnFoilLength)/(3*roll["activeWidth"].Typ*roll["foilThickness"].Typ),1e-18,"actual separate anode and return foil lengths both contribute collector ESR");
            Reject(()=>roll.With("turns",12.5,Fixture),"foil roll requires complete integer turns");
            var inputs=pellet.Parameters.ToDictionary(p=>p.Name,p=>p,StringComparer.Ordinal);
            inputs["transportResistivity"].ValidWithinFrequency(.1,.5);
            var bounded=new OxideCapacitorModel(pellet.Definition,inputs);
            SelfTestHost.Check(bounded.Primary().FrequencyValidity.Min==.1&&bounded.Leakage().FrequencyValidity.Max==.5,"C, ESR and leakage retain the intersection of supplied material intervals");
            Reject(()=>bounded.CheckFrequency(.6),"frequency beyond material interval refused");
        }
        private static void Inspect(PartTemplate template)
        {
            var value=template.NewValue(); var model=value.Passive.Oxide;
            SelfTestHost.Check(model!=null&&value.Passive.LeakageAcrossPrimary,"supported new oxide capacitor owns explicit internal storage/leakage construction");
            model.ValidatePrimary(value.Primary); model.RequireResistance(value.Passive["seriesR"]); model.RequireLeakage(value.Passive["parallelR"]);
            var geometry=OxideCapacitorGeometry.Create(model,template.Footprint);
            if(!model.IsPellet) SelfTestHost.Check(geometry.AnodeSpiral.Count==model.Turns*64+1&&geometry.ReturnSpiral.Count==geometry.AnodeSpiral.Count,"both foil paths retain all complete physical turns");
            foreach(bool positive in new[] {true,false})
            {
                var path=geometry.TerminalPath(positive);
                for(int i=1;i<path.Count;i++) SelfTestHost.Check(path[i].Distance(path[i-1])>1e-15,"physical contact routing has no zero-length tube segments");
            }
            var curve=OxideCapacitorCharacteristic.Create(template,value,1,.1,9);
            foreach(var row in curve.VoltagePoints)
            {
                Close(row.ChargeCoulombs,model.CapacitanceFarads*row.ImposedInternalVolts,1e-20,"imposed main oxide charge");
                Close(row.LeakageWatts,row.ImposedInternalVolts*row.LeakageAmps,1e-20,"imposed internal leakage dissipation closes to VI");
                SelfTestHost.Check(row.ReversePolarity==(row.ImposedInternalVolts<0),"negative mathematical rows remain explicitly reverse-polarity observations");
            }
            foreach(var row in curve.FrequencyPoints)
            {
                double squared=row.MainCapacitiveRmsAmps*row.MainCapacitiveRmsAmps+row.InternalLeakageRmsAmps*row.InternalLeakageRmsAmps;
                Close(row.ConditionalSeriesRmsAmps*row.ConditionalSeriesRmsAmps,squared,1e-18,"capacitive and leakage RMS components add in quadrature, not arithmetically");
                Close(row.TransportLossWatts+row.CollectorLossWatts+row.ContactLossWatts,squared*model.ResistanceOhms,1e-18,"separate reference losses close to conditional series I squared R");
            }
            foreach(var row in curve.RelaxationPoints)
                Close(row.StoredEnergyJoules+row.IntegratedLeakageEnergyJoules,.5*model.CapacitanceFarads,1e-18,"conditional isolated leakage integral closes field-energy decrease without claiming a connected-network balance");
            Close(model.IsolatedOxideTimeConstantSeconds,model.CapacitanceFarads*model.LeakageOhms,1e-8,"effective homogeneous oxide relaxation time is geometry independent");
            var owner=new ComponentInstanceId("coxide"); var project=new LabProject();
            project.Graph.AddComponent(owner,template.Definition,"C oxide"); project.Graph.SetPins(owner,template.Pins); project.Values.Set(owner,value);
            string json=project.ToJson(); var loaded=LabProject.FromJson(json); PartValue restored=null;
            SelfTestHost.Check(loaded.Ok&&loaded.Project.Values.TryGet(owner,out restored),"schema40 oxide record round trip");
            if(restored!=null)
            {
                foreach(string key in model.Keys) Close(restored.Passive.Oxide[key].Typ,model[key].Typ,0,"oxide SI setting survives round trip: "+key);
                SelfTestHost.Check(restored.Passive.LeakageAcrossPrimary,"restored oxide leakage stays behind series branches");
            }
            SelfTestHost.Check(!LabProject.FromJson(json.Replace("effective-oxide-transport-v1","unknown-oxide-law")).Ok,"unknown oxide law refused");
            SelfTestHost.Check(!LabProject.FromJson(json.Replace("\"settings\":{","\"settings\":{},\"settings\":{")).Ok,"duplicate nested oxide settings refused");
            Endpoint(template,value,1); Endpoint(template,value,-1);
        }
        private static void Endpoint(PartTemplate template,PartValue value,double voltage)
        {
            var owner=new ComponentInstanceId("coxide"); var a=new NetId("a"); var b=new NetId("b");
            var graph=new CircuitGraph(); graph.AddNet(a,false); graph.AddNet(b,true);
            var values=new ValueMap(); values.Set(owner,value);
            var network=PassiveNetwork.Compile(graph,new[] {new LabElement(owner,ElementKind.Capacitor,a,b,value.Primary)},values,25);
            var main=network.Elements.Single(e=>e.Owner.Value=="$passive.coxide.main");
            var series=network.Elements.Single(e=>e.Owner.Value=="$passive.coxide.rs");
            var leak=network.Elements.Single(e=>e.Owner.Value=="$passive.coxide.rp");
            SelfTestHost.Check(leak.NetA==main.NetA&&leak.NetB==main.NetB,"actual oxide leakage compiles across internal main field");
            double energy=.5*main.Primary.Typ*voltage*voltage,current=.003;
            var field=new TransientBranchState(main.Owner,main.NetA,main.NetB,1,voltage,.001,energy,true,kind:ElementKind.Capacitor);
            var loss=new TransientBranchState(series.Owner,series.NetA,series.NetB,1,current*series.Primary.Typ,current,0,false,kind:ElementKind.Resistor);
            var leakage=new TransientBranchState(leak.Owner,leak.NetA,leak.NetB,1,voltage,voltage/leak.Primary.Typ,0,false,kind:ElementKind.Resistor);
            var run=new TransientResult {Ok=true,Time=new[] {1.0},BranchStates=new[] {field,loss,leakage}};
            var endpoint=OxideCapacitorEndpoint.Inspect(owner,template,value,network.Elements,run);
            Close(endpoint.AcceptedFieldEnergy,energy,0,"accepted field energy retained");
            Close(endpoint.AcceptedLeakagePower,voltage*voltage/leak.Primary.Typ,1e-20,"actual accepted internal leakage power retained");
            SelfTestHost.Check(endpoint.ReversePolarityObserved==(voltage<0),"accepted reverse voltage is flagged, not claimed safe or converted to damage");
            run.Time=new[] {2.0};
            Reject(()=>OxideCapacitorEndpoint.Inspect(owner,template,value,network.Elements,run),"stale accepted oxide state refused");
        }
        private static void Close(double actual,double expected,double tolerance,string detail)
        {
            SelfTestHost.Check(double.IsFinite(actual)&&Math.Abs(actual-expected)<=tolerance,detail);
        }
        private static void Reject(Action action,string detail)
        {
            bool refused=false;
            try { action(); } catch(Exception ex) when(ex is ArgumentException||ex is InvalidOperationException) { refused=true; }
            SelfTestHost.Check(refused,detail);
        }
    }
}
