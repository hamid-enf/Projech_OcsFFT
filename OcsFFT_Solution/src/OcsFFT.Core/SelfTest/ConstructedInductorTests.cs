using System;
using System.Collections.Generic;
using System.Linq;
using Enf.OcsFFT.Core.Lab.Domain;
using Enf.OcsFFT.Core.Lab.Analysis;
using Enf.OcsFFT.Core.Lab.Solver;

namespace Enf.OcsFFT.Core
{
    internal static class ConstructedInductorTests
    {
        private static readonly Provenance Fixture=new Provenance(SourceKind.UserDefined,"Synthetic constructed-inductor fixture, not manufacturer qualification");
        public static void Run()
        {
            foreach(var template in PartLibrary.All.Where(t=>ConstructedInductorModel.Supports(t.Definition.Value))) Inspect(template.Definition.Value);
            var core=ConstructedInductorModel.Educational("inductor.ferrite.bobbin.educational");
            var moreTurns=core.With("turns",core.Turns+1,Fixture);
            Close(moreTurns.InductanceHenries()/core.InductanceHenries(),Math.Pow((core.Turns+1.0)/core.Turns,2),1e-12,"complete turns determine actual reference L squared scaling");
            var gap=core.With("totalGap",core["totalGap"].Typ*2,Fixture);
            SelfTestHost.Check(gap.InductanceHenries()<core.InductanceHenries(),"larger actual centre gap increases reluctance and reduces L");
            Close(gap.ResistanceOhms(),core.ResistanceOhms(),0,"magnetic gap cannot silently alter retained conductor path");
            var hot=core.ResistanceAtAmbient(50);
            Close(hot.Typ,core.ResistanceOhms()*(1+25*core["resistivityAlpha"].Typ),1e-13,"explicit alpha acts on actual metal resistance");
            var frame=ConstructedInductorModel.Educational("inductor.laminated.choke.educational");
            var lessIron=frame.With("stackingFraction",frame["stackingFraction"].Typ*.9,Fixture);
            SelfTestHost.Check(lessIron.InductanceHenries()<frame.InductanceHenries(),"lamination iron fraction participates in actual reference magnetic path");
            var printed=ConstructedInductorModel.Educational("inductor.multilayer.rf.carrier.educational");
            Close(printed.WindingLengthMetres(),ConstructedInductorGeometry.PrintedLength(printed),0,"printed planar arcs, bridges and vias all contribute conductor length");
            Reject(()=>printed.With("conductorThickness",.00004,Fixture),"mid-layer bridges need clearance from both adjacent metal planes");
            Reject(()=>printed.With("relativePermeability",2,Fixture),"printed nonmagnetic stack cannot acquire a hidden magnetic material");
            Reject(()=>core.With("turns",24.5,Fixture),"fractional inventory refused");
            Reject(()=>core.With("totalGap",.001,Fixture),"large fringing-dominated centre gap refused");
            Reject(()=>core.With("maximumFrequency",1e9,Fixture),"uniform-current conductor guard cannot be bypassed by frequency label");
            Reject(()=>core.With("internalLeadLength",0,Fixture).ValidatePackage(Template(core.Definition).Footprint),"internal conductor allowance cannot be shorter than actual terminal routes");
            Reject(()=>core.ValidatePrimary(ParameterSpec.Exact("L","H",core.InductanceHenries(),Fixture)),"matching reference L cannot discard retained frequency interval");
            var original=Template(core.Definition).NewValue().Passive;
            var coefficients=original.Parameters.ToDictionary(p=>p.Name,p=>p,StringComparer.Ordinal);
            var linear=new PassiveModel(ElementKind.Inductor,original.Technology,false,coefficients,construction:core);
            var budget=ConstructedMagneticPathBudget.Create(core,linear,.02);
            SelfTestHost.Check(budget.Available&&budget.Rows.Count==4,"linear common-flux path budget retains four explicit contributions");
            Close(budget.SummedMagnetomotiveDrop.Value,core.Turns*.02,1e-12,"series path MMF drops close to imposed ampere turns");
            Close(budget.SummedFieldEnergyJoules.Value,.5*core.InductanceHenries()*.02*.02,1e-12,"linear path energies close to aggregate field energy");
            SelfTestHost.Check(!ConstructedMagneticPathBudget.Create(original.Construction,original,.02).Available,"aggregate empirical saturation does not fabricate local gap/yoke energy partition");
        }
        private static PartTemplate Template(string definition)
        {
            return PartLibrary.Find(new ComponentDefinitionId(definition));
        }
        private static void Inspect(string definition)
        {
            var template=Template(definition);
            var value=template.NewValue();
            var model=value.Passive.Construction;
            SelfTestHost.Check(model!=null,"supported new inductor carries explicit physical winding inputs");
            model.ValidatePrimary(value.Primary);
            model.RequireResistance(value.Passive["seriesR"]);
            var geometry=ConstructedInductorGeometry.Create(model,template.Footprint);
            SelfTestHost.Check(geometry.Winding.Count>model.Turns*32&&geometry.InternalReserveLength>=0,"physical coil renders the complete winding inventory and bounded internal terminations");
            double wireLength=model.WindingLengthMetres();
            Close(model.ResistanceOhms(),model["resistivity"].Typ*(wireLength+model["internalLeadLength"].Typ)/model.BareConductorArea(),1e-13,
                "DCR uses reference resistivity and retained smooth conductor length with explicit internal lead allowance");
            SelfTestHost.Check(Math.Abs(geometry.DrawnWindingLength-wireLength)/wireLength<.02,"polyline winding is a bounded visual approximation to its smooth centerline");
            var curve=ConstructedInductorCharacteristic.Create(template,value,25,.04,41);
            var warm=ConstructedInductorCharacteristic.Create(template,value,50,.04,3);
            Close(warm.Points[0].AmbientCopperLossWatts,warm.Points[0].CurrentAmps*warm.Points[0].CurrentAmps*model.ResistanceOhmsAtAmbient(50),1e-13,
                "conditional copper loss follows imposed ambient rather than always displaying R25 power");
            foreach(var row in curve.Points)
            {
                Close(row.CoenergyJoules+row.FieldEnergyJoules,row.CurrentAmps*row.FluxLinkageWeberTurns,1e-10,"winding integrated field/coenergy close to Legendre identity");
                Close(row.ReferenceCopperLossWatts,row.CurrentAmps*row.CurrentAmps*model.ResistanceOhms(),1e-13,"reference copper loss is I squared times actual geometry-owned DCR");
            }
            SelfTestHost.Check(curve.TurnDesigns.Count==11&&curve.TurnDesigns.Any(p=>p.Fits&&p.Turns==model.Turns),"bounded neighboring integer turn designs include current physical winding");
            Persistence(template,value);
            Endpoint(template,value);
            Endpoint(template,value,50);
        }
        private static void Persistence(PartTemplate template,PartValue value)
        {
            var project=new LabProject();
            var owner=new ComponentInstanceId("l1");
            project.Graph.AddComponent(owner,template.Definition,"L1");
            project.Graph.SetPins(owner,template.Pins);
            project.Values.Set(owner,value);
            var loaded=LabProject.FromJson(project.ToJson());
            PartValue restored=null;
            SelfTestHost.Check(loaded.Ok&&loaded.Project.Values.TryGet(owner,out restored),"constructed winding schema round trip loads explicit owner");
            if(restored!=null)
            {
                SelfTestHost.Check(restored.Passive.Construction.Definition==template.Definition.Value,"constructed winding identity survives nested persistence");
                foreach(string key in ConstructedInductorModel.Keys)
                    SelfTestHost.Check(restored.Passive.Construction[key].Typ==value.Passive.Construction[key].Typ,"attributed winding setting survives save/load: "+key);
                Close(restored.Primary.Typ,value.Primary.Typ,0,"geometry-derived L survives exact save/load");
                Close(restored.Passive["seriesR"].Typ,value.Passive["seriesR"].Typ,0,"geometry-derived DCR survives exact save/load");
            }
            string duplicate=project.ToJson().Replace("\"settings\":{","\"settings\":{},\"settings\":{");
            SelfTestHost.Check(!LabProject.FromJson(duplicate).Ok,"duplicate physical winding nested fields refused");
            var parameters=value.Passive.Parameters.ToDictionary(p=>p.Name,p=>p,StringComparer.Ordinal);
            var legacy=new PartValue(ParameterSpec.Exact("L","H",.123,Fixture),passive:new PassiveModel(ElementKind.Inductor,"Synthetic legacy fixed equivalent",false,parameters));
            project.Values.Set(owner,legacy);
            var migrated=LabProject.FromJson(project.ToJson().Replace("\"schemaVersion\": "+LabProject.CurrentSchemaVersion,"\"schemaVersion\": 36"));
            PartValue old=null;
            SelfTestHost.Check(migrated.Ok&&migrated.Project.Values.TryGet(owner,out old)&&old.Passive.Construction==null&&old.Primary.Typ==.123,
                "legacy fixed winding is not refitted into invented geometry during schema migration");
        }
        private static void Endpoint(PartTemplate template,PartValue value,double ambient=25)
        {
            var owner=new ComponentInstanceId("l1");
            var a=new NetId("a");
            var b=new NetId("b");
            var graph=new CircuitGraph();
            graph.AddNet(a,false);
            graph.AddNet(b,true);
            var values=new ValueMap();
            values.Set(owner,value);
            var network=PassiveNetwork.Compile(graph,new[] {new LabElement(owner,ElementKind.Inductor,a,b,value.Primary)},values,ambient);
            var main=network.Elements.Single(e=>e.Owner.Value=="$passive.l1.main");
            var copper=network.Elements.Single(e=>e.Owner.Value=="$passive.l1.rs");
            Close(copper.Primary.Typ,value.Passive.Construction.ResistanceOhmsAtAmbient(ambient),0,"actual compiled copper branch stamps explicit ambient-adjusted DCR");
            const double current=.02;
            var law=value.Passive.NonlinearStorage;
            double energy=law==null?.5*main.Primary.Typ*current*current:law.Energy(main.Primary.Typ,current);
            var field=new TransientBranchState(main.Owner,main.NetA,main.NetB,1,0,current,energy,true,kind:ElementKind.Inductor);
            var resistance=new TransientBranchState(copper.Owner,copper.NetA,copper.NetB,1,current*copper.Primary.Typ,current,0,false,kind:ElementKind.Resistor);
            var run=new TransientResult {Ok=true,Time=new[] {1.0},BranchStates=new[] {field,resistance}};
            if(law!=null) run.NonlinearStorageByComponent.Add(owner,new NonlinearStorageReadback(network.StorageBindings.Single(),current));
            var endpoint=ConstructedInductorEndpoint.Inspect(owner,template,value,ambient,network.Elements,network.StorageBindings,run);
            Close(endpoint.AcceptedFieldEnergy,energy,0,"winding endpoint retains accepted field energy");
            Close(endpoint.AcceptedCopperPower,current*current*copper.Primary.Typ,1e-13,"winding endpoint retains actual accepted copper branch power");
            var missingTerminal=network.Elements.Where(e=>e.Owner!=owner).ToList();
            Reject(()=>ConstructedInductorEndpoint.Inspect(owner,template,value,ambient,missingTerminal,network.StorageBindings,run),"accepted constructed endpoint must retain actual owning terminal readout");
            var disconnected=network.Elements.Select(e=>e.Owner==copper.Owner?new LabElement(e.Owner,e.Kind,new NetId("unrelated"),e.NetB,e.Primary):e).ToList();
            Reject(()=>ConstructedInductorEndpoint.Inspect(owner,template,value,ambient,disconnected,network.StorageBindings,run),"same IDs/values cannot substitute an unrelated copper-to-owner topology");
            run.Time=new[] {2.0};
            Reject(()=>ConstructedInductorEndpoint.Inspect(owner,template,value,ambient,network.Elements,network.StorageBindings,run),"stale winding accepted-branch timestamp refused");
        }
        private static void Close(double actual,double expected,double tolerance,string detail)
        {
            SelfTestHost.Check(Math.Abs(actual-expected)<=1e-24+tolerance*Math.Max(Math.Abs(actual),Math.Abs(expected)),detail);
        }
        private static void Reject(Action action,string detail)
        {
            bool rejected=false;
            try { action(); }
            catch(Exception ex) when(ex is ArgumentException||ex is InvalidOperationException) { rejected=true; }
            SelfTestHost.Check(rejected,detail);
        }
    }
}
