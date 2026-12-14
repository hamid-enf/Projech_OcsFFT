using System;
using System.Collections.Generic;
using System.Linq;
using Enf.OcsFFT.Core.Lab.Domain;
using Enf.OcsFFT.Core.Lab.Analysis;
using Enf.OcsFFT.Core.Lab.Solver;

namespace Enf.OcsFFT.Core
{
    internal static class WoundInductorTests
    {
        private static readonly Provenance Fixture=new Provenance(SourceKind.UserDefined,"Synthetic winding fixture; no manufacturer calibration");
        public static void Run()
        {
            foreach(string definition in new[] {"inductor.air.solenoid.educational","inductor.ferrite.rod.educational",
                "inductor.ferrite.toroid.educational","inductor.powder.toroid.educational",
                "inductor.wirewound","inductor.radial.drum.generic","inductor.toroid.generic"}) Inspect(definition);
            var air=WoundInductorModel.Educational("inductor.air.solenoid.educational");
            double radius=air["windingRadius"].Typ;
            double length=air["windingLength"].Typ;
            Close(air.InductanceHenries(),WoundInductorModel.Mu0*air.Turns*air.Turns*Math.PI*radius*radius/length,1e-14,
                "air reference L follows the explicit long-solenoid field approximation");
            var moreTurns=air.With("turns",air.Turns+1,Fixture);
            Close(moreTurns.InductanceHenries()/air.InductanceHenries(),Math.Pow((air.Turns+1.0)/air.Turns,2),1e-13,
                "integer winding design changes L with actual turns squared");
            Close(air.ResistanceOhmsAtAmbient(50),air.ResistanceOhms()*(1+air["resistivityAlpha"].Typ*25),1e-13,
                "conductor DCR changes with explicit imposed-ambient resistivity law");
            Reject(()=>air.ResistanceOhmsAtAmbient(air["copperMaximumCelsius"].Typ+1),"conductor temperature extrapolation refused");
            double diameter=air["conductorDiameter"].Typ;
            var thinner=air.With("conductorDiameter",diameter*.5,Fixture);
            Close(thinner.ResistanceOhms(),4*air.ResistanceOhms(),1e-13,"bare diameter determines copper cross section, not outside enamel diameter");
            Reject(()=>air.With("turns",40.5,Fixture),"fractional physical turns refused");
            Reject(()=>air.With("turns",129,Fixture),"unbounded winding mesh inventory refused");
            Reject(()=>air.With("windingLength",radius,Fixture),"long-solenoid approximation cannot be silently used for a pancake coil");
            Reject(()=>air.With("windingRadius",1e-5,Fixture),"axial wire tube cannot self-intersect across a negative helix bore");
            Reject(()=>air.With("effectivePermeability",2,Fixture),"air coil cannot hide a ferromagnetic core coefficient");
            Reject(()=>air.With("conductorDiameter",air["insulatedDiameter"].Typ,Fixture),"bare wire cannot consume all enamel thickness");
            Reject(()=>air.With("internalLeadLength",0,Fixture).ValidatePackage(Template(air.Definition).Footprint),"drawn internal winding terminations cannot have zero conductor allowance");
            Reject(()=>air.ValidateDefinition("inductor.ferrite.rod.educational"),"physical winding cannot be remapped across core identities");
            Reject(()=>air.RequireResistance(ParameterSpec.Exact("seriesR","ohm",0,Fixture)),"independent zero DCR override refused");
            var airValue=Template(air.Definition).NewValue();
            var airParameters=airValue.Passive.Parameters.ToDictionary(p=>p.Name,p=>p,StringComparer.Ordinal);
            var saturation=new NonlinearStorageModel(ElementKind.Inductor,ParameterSpec.Exact("knee","A",.1,Fixture),
                ParameterSpec.Exact("residualFraction","1",.2,Fixture),ParameterSpec.Exact("maximumAbsoluteState","A",1,Fixture));
            Reject(()=>new PassiveModel(ElementKind.Inductor,"Synthetic incompatible air saturation",false,airParameters,nonlinearStorage:saturation,winding:air),
                "physical air winding cannot inherit a ferromagnetic saturation law");
            var toroid=WoundInductorModel.Educational("inductor.ferrite.toroid.educational");
            Close(toroid.InductanceHenries(),WoundInductorModel.Mu0*toroid["effectivePermeability"].Typ*toroid.Turns*toroid.Turns*toroid["coreHeight"].Typ
                *Math.Log(toroid["coreOuterRadius"].Typ/toroid["coreInnerRadius"].Typ)/(2*Math.PI),1e-13,"rectangular toroid uses logarithmic radial field integral, not exterior circumference times an arbitrary coefficient");
            var core=WoundInductorGeometry.Create(toroid,Template(toroid.Definition).Footprint);
            double ri=toroid["coreInnerRadius"].Typ,ro=toroid["coreOuterRadius"].Typ,h=toroid["coreHeight"].Typ;
            foreach(var p in core.Winding)
            {
                double r=Math.Sqrt(p.X*p.X+p.Y*p.Y);
                SelfTestHost.Check(r<ri||r>ro||Math.Abs(p.Z)>h*.5,"toroidal winding centerline never passes through rectangular core corners");
            }
            for(int i=1;i<core.Winding.Count;i++)
                SelfTestHost.Check(core.Winding[i].Distance(core.Winding[i-1])>1e-12,"toroidal drawing has no duplicated zero-length tube segments at piece boundaries");
            var boundedInputs=WoundInductorModel.Educational(toroid.Definition).Parameters.ToDictionary(p=>p.Name,p=>p,StringComparer.Ordinal);
            boundedInputs["effectivePermeability"].ValidWithinFrequency(100,1000);
            var bounded=new WoundInductorModel(toroid.Definition,toroid.Law,boundedInputs);
            SelfTestHost.Check(bounded.Primary().FrequencyValidity.Min==100&&bounded.Resistance().FrequencyValidity.Max==1000,
                "derived L and DCR retain the explicit intersection of input frequency intervals");
            SelfTestHost.Check(bounded.With("turns",bounded.Turns+1,Fixture).Primary().FrequencyValidity.Max==1000,
                "integer design alternatives retain material frequency limits");
            Reject(()=>bounded.CheckFrequency(1001),"geometry material frequency ceiling cannot be silently extrapolated");
            Reject(()=>bounded.ValidatePrimary(ParameterSpec.Exact("L","H",bounded.InductanceHenries(),Fixture)),
                "numeric L equality cannot discard a declared winding material frequency band");
            var changed=toroid.With("coreOuterRadius",ro*1.05,Fixture);
            Close(changed["windingRadius"].Typ,(ro*1.05+ri)*.5,1e-14,"toroid major winding radius follows edited core radii");
        }
        private static PartTemplate Template(string definition)
        {
            return PartLibrary.Find(new ComponentDefinitionId(definition));
        }
        private static void Inspect(string definition)
        {
            var template=Template(definition);
            var value=template.NewValue();
            var model=value.Passive.Winding;
            SelfTestHost.Check(model!=null,"supported new inductor carries explicit physical winding inputs");
            model.ValidatePrimary(value.Primary);
            model.RequireResistance(value.Passive["seriesR"]);
            var geometry=WoundInductorGeometry.Create(model,template.Footprint);
            SelfTestHost.Check(geometry.Winding.Count>model.Turns*32&&geometry.InternalReserveLength>=0,"physical coil renders the complete winding inventory and bounded internal terminations");
            double wireLength=model.WindingLengthMetres();
            Close(model.ResistanceOhms(),model["resistivity"].Typ*(wireLength+model["internalLeadLength"].Typ)/model.BareConductorArea(),1e-13,
                "DCR uses reference resistivity and retained smooth conductor length with explicit internal lead allowance");
            SelfTestHost.Check(Math.Abs(geometry.DrawnWindingLength-wireLength)/wireLength<.02,"polyline winding is a bounded visual approximation to its smooth centerline");
            var curve=WoundInductorCharacteristic.Create(template,value,25,.04,41);
            var warm=WoundInductorCharacteristic.Create(template,value,50,.04,3);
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
            SelfTestHost.Check(loaded.Ok&&loaded.Project.Values.TryGet(owner,out restored),"physical winding schema round trip loads explicit owner");
            if(restored!=null)
            {
                SelfTestHost.Check(restored.Passive.Winding.Definition==template.Definition.Value,"physical winding identity survives nested persistence");
                foreach(string key in WoundInductorModel.Keys)
                    SelfTestHost.Check(restored.Passive.Winding[key].Typ==value.Passive.Winding[key].Typ,"attributed winding setting survives save/load: "+key);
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
            SelfTestHost.Check(migrated.Ok&&migrated.Project.Values.TryGet(owner,out old)&&old.Passive.Winding==null&&old.Primary.Typ==.123,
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
            Close(copper.Primary.Typ,value.Passive.Winding.ResistanceOhmsAtAmbient(ambient),0,"actual compiled copper branch stamps explicit ambient-adjusted DCR");
            const double current=.02;
            var law=value.Passive.NonlinearStorage;
            double energy=law==null?.5*main.Primary.Typ*current*current:law.Energy(main.Primary.Typ,current);
            var field=new TransientBranchState(main.Owner,main.NetA,main.NetB,1,0,current,energy,true,kind:ElementKind.Inductor);
            var resistance=new TransientBranchState(copper.Owner,copper.NetA,copper.NetB,1,current*copper.Primary.Typ,current,0,false,kind:ElementKind.Resistor);
            var run=new TransientResult {Ok=true,Time=new[] {1.0},BranchStates=new[] {field,resistance}};
            if(law!=null) run.NonlinearStorageByComponent.Add(owner,new NonlinearStorageReadback(network.StorageBindings.Single(),current));
            var endpoint=WoundInductorEndpoint.Inspect(owner,template,value,ambient,network.Elements,network.StorageBindings,run);
            Close(endpoint.AcceptedFieldEnergy,energy,0,"winding endpoint retains accepted field energy");
            Close(endpoint.AcceptedCopperPower,current*current*copper.Primary.Typ,1e-13,"winding endpoint retains actual accepted copper branch power");
            run.Time=new[] {2.0};
            Reject(()=>WoundInductorEndpoint.Inspect(owner,template,value,ambient,network.Elements,network.StorageBindings,run),"stale winding accepted-branch timestamp refused");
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
