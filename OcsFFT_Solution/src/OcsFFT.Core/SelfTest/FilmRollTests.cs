using System;
using System.Linq;
using Enf.OcsFFT.Core.Lab.Analysis;
using Enf.OcsFFT.Core.Lab.Domain;
using Enf.OcsFFT.Core.Lab.Solver;

namespace Enf.OcsFFT.Core
{
    internal static class FilmRollTests
    {
        private static readonly Provenance Fixture=new Provenance(SourceKind.UserDefined,"Synthetic film-roll fixture, not manufacturer evidence");
        public static void Run()
        {
            foreach(var template in PartLibrary.All.Where(t=>FilmRollModel.Supports(t.Definition.Value))) Inspect(template);
            var pet=FilmRollModel.Educational("capacitor.film.polyester.generic");
            var pp=FilmRollModel.Educational("capacitor.film.polypropylene.generic");
            Close(pet.CapacitanceFarads()/pp.CapacitanceFarads(),3.2/2.2,1e-12,"dielectric ratio follows explicit permittivity, not family magic");
            Close(pet.ResistanceOhms(),pp.ResistanceOhms(),0,"changing dielectric identity alone does not invent conductor loss differences");
            Reject(()=>pet.With("turns",72.5,Fixture),"fractional turns refused");
            Reject(()=>pet.With("maximumFrequency",1e8,Fixture),"uniform-current RC ceiling cannot be overridden by a high declared bandwidth");
            Reject(()=>pet.With("filmThickness",1e-4,Fixture),"local-field curvature boundary enforced");
            Reject(()=>pet.ValidatePrimary(ParameterSpec.Exact("C","F",pet.CapacitanceFarads(),Fixture)),"equal C without retained frequency interval is not an equivalent physical owner");
            Reject(()=>pet.CheckFrequency(501),"preview cannot extrapolate above explicit ceiling");
            var thicker=pet.With("foilThickness",1.1e-6,Fixture);
            SelfTestHost.Check(thicker.ResistanceOhms()<pet.ResistanceOhms(),"foil cross section changes ESR through actual spiral resistance");
        }
        private static void Inspect(PartTemplate template)
        {
            var value=template.NewValue();
            var model=value.Passive.FilmRoll;
            SelfTestHost.Check(model!=null,"supported film definition owns explicit physical roll settings");
            model.ValidatePrimary(value.Primary);
            model.RequireResistance(value.Passive["seriesR"]);
            var geometry=FilmRollGeometry.Create(model,template.Footprint);
            SelfTestHost.Check(geometry.FirstFoil.Count==model.Turns*48+1&&geometry.SecondFoil.Count==geometry.FirstFoil.Count,"two independent complete foil spirals share bounded sampling");
            SelfTestHost.Check(geometry.SecondDielectric.Count==(model.Turns-1)*48+1,"neighboring dielectric counts no fictional last-turn opposing electrode");
            Close(model.ResistanceOhms(),model.FoilResistanceSum()/3+model["terminationResistance"].Typ,1e-15,"uniform charging foil ESR and explicit total tab resistance remain distinct");
            var curve=FilmRollCharacteristic.Create(template,value,10,1,9);
            foreach(var row in curve.VoltagePoints)
            {
                Close(row.ChargeCoulombs,model.CapacitanceFarads()*row.ImposedInternalVolts,1e-18,"imposed linear roll charge");
                Close(row.FieldEnergyJoules,.5*model.CapacitanceFarads()*row.ImposedInternalVolts*row.ImposedInternalVolts,1e-18,"imposed field energy");
                Close(row.LocalFieldProxyVoltsPerMetre,row.ImposedInternalVolts/model["filmThickness"].Typ,1e-9,"conditional thin-film field, not breakdown margin");
            }
            foreach(var row in curve.FrequencyPoints)
            {
                model.CheckFrequency(row.FrequencyHz);
                Close(row.FoilLossWatts+row.TerminationLossWatts,row.IdealMainRmsCurrentAmps*row.IdealMainRmsCurrentAmps*model.ResistanceOhms(),1e-18,"separate imposed foil/contact loss closes to ESR power");
            }
            var sensitivity=FilmRollSensitivity.Inspect(model,template.Footprint);
            var epsilon=sensitivity.Rows.Single(r=>r.Parameter=="relativePermittivity");
            Close(epsilon.CapacitanceElasticity.Value,1,1e-7,"local C elasticity to permittivity is one");
            Close(epsilon.ResistanceElasticity.Value,0,1e-7,"permittivity does not masquerade as foil resistivity");
            Endpoint(template,value);
            var owner=new ComponentInstanceId("cfilm");
            var project=new LabProject();
            project.Graph.AddComponent(owner,template.Definition,"Cfilm");
            project.Graph.SetPins(owner,template.Pins);
            project.Values.Set(owner,value);
            string json=project.ToJson();
            var loaded=LabProject.FromJson(json);
            PartValue restored=null;
            SelfTestHost.Check(loaded.Ok&&loaded.Project.Values.TryGet(owner,out restored),"schema38 physical film round trip");
            if(restored!=null)
                foreach(string key in FilmRollModel.Keys)
                    Close(restored.Passive.FilmRoll[key].Typ,model[key].Typ,0,"attributed film setting survives save/load: "+key);
            SelfTestHost.Check(!LabProject.FromJson(json.Replace("two-foil-local-field-v1","unknown-film-law")).Ok,"unknown physical film law refused");
            SelfTestHost.Check(!LabProject.FromJson(json.Replace("\"settings\":{","\"settings\":{},\"settings\":{")).Ok,"duplicate nested film field refused");
            var parameters=value.Passive.Parameters.ToDictionary(p=>p.Name,p=>p,StringComparer.Ordinal);
            var legacy=new PartValue(ParameterSpec.Exact("C","F",1e-7,Fixture),passive:new PassiveModel(ElementKind.Capacitor,"Synthetic legacy fixed C",false,parameters));
            project.Values.Set(owner,legacy);
            var migrated=LabProject.FromJson(project.ToJson().Replace("\"schemaVersion\": "+LabProject.CurrentSchemaVersion,"\"schemaVersion\": 37"));
            PartValue old=null;
            SelfTestHost.Check(migrated.Ok&&migrated.Project.Values.TryGet(owner,out old)&&old.Passive.FilmRoll==null&&old.Primary.Typ==1e-7,"legacy equivalent is not refitted to invented foil geometry on migration");
        }
        private static void Endpoint(PartTemplate template,PartValue value)
        {
            var owner=new ComponentInstanceId("cfilm");
            var a=new NetId("a");
            var b=new NetId("b");
            var graph=new CircuitGraph();
            graph.AddNet(a,false);
            graph.AddNet(b,true);
            var values=new ValueMap();
            values.Set(owner,value);
            var network=PassiveNetwork.Compile(graph,new[] {new LabElement(owner,ElementKind.Capacitor,a,b,value.Primary)},values,25);
            var main=network.Elements.Single(e=>e.Owner.Value=="$passive.cfilm.main");
            var series=network.Elements.Single(e=>e.Owner.Value=="$passive.cfilm.rs");
            const double voltage=2,current=.003;
            double energy=.5*main.Primary.Typ*voltage*voltage;
            var field=new TransientBranchState(main.Owner,main.NetA,main.NetB,1,voltage,.001,energy,true,kind:ElementKind.Capacitor);
            var loss=new TransientBranchState(series.Owner,series.NetA,series.NetB,1,current*series.Primary.Typ,current,0,false,kind:ElementKind.Resistor);
            var run=new TransientResult {Ok=true,Time=new[] {1.0},BranchStates=new[] {field,loss}};
            var endpoint=FilmRollEndpoint.Inspect(owner,template,value,network.Elements,run);
            Close(endpoint.AcceptedFieldEnergy,energy,0,"accepted energy retained without an invented voltage curve");
            Close(endpoint.MainCurrent.Value,.001,0,"accepted main current remains independent of ESR branch current");
            Close(endpoint.SeriesLossPower,current*current*series.Primary.Typ,1e-18,"actual accepted ESR branch I squared R closes");
            var unavailable=new TransientBranchState(main.Owner,main.NetA,main.NetB,1,voltage,0,energy,true,currentDetermined:false,kind:ElementKind.Capacitor);
            run.BranchStates=new[] {unavailable,loss};
            var initial=FilmRollEndpoint.Inspect(owner,template,value,network.Elements,run);
            SelfTestHost.Check(!initial.MainCurrent.HasValue&&!initial.MainAbsorbedPower.HasValue,"undetermined initial storage current/power remain unavailable, not zero");
            run.Time=new[] {2.0};
            Reject(()=>FilmRollEndpoint.Inspect(owner,template,value,network.Elements,run),"stale accepted film timestamp refused");
            run.Time=new[] {1.0};
            var wrongEnergy=new TransientBranchState(main.Owner,main.NetA,main.NetB,1,voltage,.001,energy*2,true,kind:ElementKind.Capacitor);
            run.BranchStates=new[] {wrongEnergy,loss};
            Reject(()=>FilmRollEndpoint.Inspect(owner,template,value,network.Elements,run),"different accepted storage law cannot be relabeled as this film geometry");
        }
        private static void Reject(Action action,string message)
        {
            bool refused=false;
            try { action(); }
            catch(Exception ex) when(ex is ArgumentException||ex is InvalidOperationException) { refused=true; }
            SelfTestHost.Check(refused,message);
        }
        private static void Close(double actual,double expected,double absolute,string message)
        {
            SelfTestHost.Check(double.IsFinite(actual)&&Math.Abs(actual-expected)<=absolute,message);
        }
    }
}
