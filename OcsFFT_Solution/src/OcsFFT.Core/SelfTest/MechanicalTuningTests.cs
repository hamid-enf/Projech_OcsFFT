using System;
using System.Collections.Generic;
using System.Linq;
using Enf.OcsFFT.Core.Lab.Analysis;
using Enf.OcsFFT.Core.Lab.Domain;
using Enf.OcsFFT.Core.Lab.Solver;

namespace Enf.OcsFFT.Core
{
    internal static class MechanicalTuningTests
    {
        private static readonly Provenance Fixture=new Provenance(SourceKind.UserDefined,"Synthetic mechanical source fixture; not manufacturer data");
        public static void Run()
        {
            foreach(string id in new[] {"capacitor.variable.air.educational","capacitor.trimmer.ceramic.educational","inductor.variable.slug.educational"}) InspectDefinition(id);
            var template=PartLibrary.Find(new ComponentDefinitionId("inductor.variable.slug.educational"));
            var value=template.NewValue(); var model=value.Passive.Tuning;
            double rho=model["conductorResistivity"].Typ,area=Math.PI*Math.Pow(model["conductorDiameter"].Typ/2,2);
            Close(model.WindingResistance().Typ,rho*model.TotalConductorLengthMetres()/area,1e-12,"derived DCR uses bare-metal area, not enamel outside diameter");
            SelfTestHost.Check(value.Passive["seriesR"].Typ==model.WindingResistance().Typ,"new inserted-core part stamps geometry-owned physical winding DCR");
            var moved=model.AtPosition(.9,Fixture);
            Close(moved.WindingResistance().Typ,model.WindingResistance().Typ,1e-12,"core insertion changes field reluctance but not wire length/DCR");
            double h=1e-8;
            var thinner=Replace(model,"conductorDiameter",model["conductorDiameter"].Typ-h);
            var thicker=Replace(model,"conductorDiameter",model["conductorDiameter"].Typ+h);
            double numerical=(thicker.WindingResistance().Typ-thinner.WindingResistance().Typ)/(2*h);
            Close(numerical,model.LocalResistanceDerivatives()["conductorDiameter"],1e-5,"bare diameter DCR derivative agrees with centered geometry difference");
            Reject(()=>Replace(model,"conductorDiameter",model["wireDiameter"].Typ*2),"bare metal cannot exceed insulated outside diameter");
            Reject(()=>Replace(model,"effectivePath",.0035),"one-path model cannot use a flux path shorter than its axial winding span");
            Reject(()=>Replace(model,"turns",60.5),"fractional physical turn inventory refused");
            Reject(()=>Replace(model,"wireDiameter",.001).ValidatePackage(template.Footprint),"wire packing collision refused without downscaling geometry");
            Reject(()=>Replace(model,"additionalLeadLength",1e-5).ValidatePackage(template.Footprint),"conductor lead allowance cannot be shorter than winding-to-package exit paths");
            Reject(()=>Replace(model,"stroke",.01).ValidatePackage(template.Footprint),"core overtravel outside body/coil refused");
            Reject(()=>model.ValidateDefinition("capacitor.variable.air.educational"),"magnetic law cannot be attached to capacitor physical definition");
            var air=PartLibrary.Find(new ComponentDefinitionId("capacitor.variable.air.educational"));
            var cap=air.NewValue(); var sector=cap.Passive.Tuning;
            Reject(()=>Replace(sector,"relativePermittivity",2).ValidatePackage(air.Footprint),"air package cannot silently become a filled-dielectric capacitor");
            Reject(()=>Replace(sector,"hubRadius",sector["outerRadius"].Typ),"zero annular area geometry refused");
            Reject(()=>Replace(sector,"activeGaps",24.5),"fractional electrode gap inventory refused");
            Reject(()=>Replace(sector,"plateGap",.01).ValidatePackage(air.Footprint),"overfull plate stack refused without changing package dimensions");
            Reject(()=>sector.AtPosition(1.01,Fixture),"rotor overtravel not clamped");
            var badPrimary=ParameterSpec.Exact("C","F",cap.Primary.Typ*2,Fixture);
            Reject(()=>new PartValue(badPrimary,passive:cap.Passive),"unrelated nominal value cannot coexist with current mechanical geometry");
            var project=Project(air,cap);
            var loaded=LabProject.FromJson(project.ToJson()); PartValue restored=null;
            SelfTestHost.Check(loaded.Project!=null&&loaded.Project.Values.TryGet(new ComponentInstanceId("x1"),out restored),"mechanical project schema round trip loads explicit value");
            if(restored!=null)
            {
                SelfTestHost.Check(restored.Passive.Tuning!=null&&restored.Passive.Tuning.Position==sector.Position,"static mechanical position survives project save/load");
                foreach(string key in sector.Keys) SelfTestHost.Check(restored.Passive.Tuning[key].Typ==sector[key].Typ,"attributed mechanical coefficient survives project persistence: "+key);
            }
            var coefficients=cap.Passive.Parameters.ToDictionary(p=>p.Name,p=>p,StringComparer.Ordinal);
            var fixedLegacy=new PartValue(ParameterSpec.Exact("C","F",100e-12,Fixture),passive:new PassiveModel(ElementKind.Capacitor,"Synthetic legacy fixed nominal",false,coefficients));
            var legacy=Project(air,fixedLegacy);
            var migrated=LabProject.FromJson(legacy.ToJson().Replace("\"schemaVersion\": "+LabProject.CurrentSchemaVersion,"\"schemaVersion\": 34")); PartValue old=null;
            SelfTestHost.Check(migrated.Project!=null&&migrated.Project.Values.TryGet(new ComponentInstanceId("x1"),out old)&&old.Passive.Tuning==null&&old.Primary.Typ==100e-12,"legacy fixed nominal does not silently acquire an invented rotor calibration");
        }
        private static void InspectDefinition(string id)
        {
            var template=PartLibrary.Find(new ComponentDefinitionId(id)); var value=template.NewValue(); var model=value.Passive.Tuning;
            SelfTestHost.Check(model!=null&&template.Pins.Count==2,"mechanical part retains two electrical pins and explicit static tuning");
            model.ValidatePrimary(value.Primary); model.ValidatePackage(template.Footprint);
            var card=DiscretePartCard.Create(template,value);
            SelfTestHost.Check(card.Sections.Any(section=>section.Rows.Any(row=>row.Name=="موقعیت ثابت")),"family card exposes saved mechanical setting rather than implying a manufacturer calibration");
            Close(value.Primary.Typ,template.Default.Typ,1e-12,"family browser and placed part use the same computed default primary");
            var geometry=MechanicalTuningGeometry.Create(model,template.Footprint);
            if(model.Kind==ElementKind.Capacitor)
            {
                SelfTestHost.Check(model.ValueAt(0)>model.ValueAt(1)&&model.ValueAt(1)==model["strayCapacitance"].Typ,"sector travel reduces overlap to exact explicit stray capacitance");
                SelfTestHost.Check(geometry.Plates.Count==(int)model["activeGaps"].Typ+1,"renderer geometry has exact active electrode gap inventory");
                for(int i=0;i<geometry.Plates.Count-1;i++) Close(geometry.AdjacentPlateSurfaceGap(i),model["plateGap"].Typ,1e-10,"physical adjacent plate surface gap agrees with electrical geometry");
                foreach(var plate in geometry.Plates) SelfTestHost.Check(plate.AngleRadians==(plate.Rotor?model.RotorAngleRadians:0),"only rotor electrodes rotate; stator remains fixed");
                var edge=geometry.PlateBoundary(geometry.Plates[0],32);
                SelfTestHost.Check(edge.Count==66,"bounded annular semicircle geometry contains both radius arcs");
            }
            else
            {
                SelfTestHost.Check(model.ValueAt(1)>model.ValueAt(0),"positive-permeability insertion reduces reluctance and raises inductance");
                SelfTestHost.Check(geometry.WindingCentreline.Count==geometry.PhysicalTurns*24+1,"visible helix uses actual configured physical turn inventory");
                SelfTestHost.Check(geometry.CoreTopMetres-geometry.CoreBottomMetres==model["stroke"].Typ,"core length stays fixed while insertion changes");
                SelfTestHost.Check(geometry.StartTermination.Count==2&&geometry.EndTermination.Count==4,"winding terminations reach both physical body lead exits with a return outside the winding");
                SelfTestHost.Check(model["additionalLeadLength"].Typ>=model.MinimumInternalLeadLength(template.Footprint),"derived DCR includes at least the actual drawn internal termination path length");
                SelfTestHost.Check(geometry.ShaftTopMetres<=template.Footprint.BodyHeightM*.5,"withdrawn core/shaft fits declared body envelope");
            }
            const double dh=1e-5; double p=model.Position;
            double derivative=(model.ValueAt(p+dh)-model.ValueAt(p-dh))/(2*dh);
            double travel=model.Kind==ElementKind.Capacitor?Math.PI:model["stroke"].Typ;
            Close(derivative,model.DerivativePerPhysicalTravel(p)*travel,1e-7,"analytic geometry derivative agrees with prescribed-travel difference");
            double state=model.Kind==ElementKind.Capacitor?2:.01;
            var sweep=MechanicalTuningSweep.Create(template,value,state,25,9);
            SelfTestHost.Check(sweep.Points.Count==9&&sweep.Points[0].Position==0&&sweep.Points[8].Position==1,"conditional static sweep preserves exact travel endpoints");
            Close(sweep.Current.FieldEnergyJoules+sweep.Current.CoenergyJoules,state*sweep.Current.StoredChargeOrFlux,1e-10,"integrated field energy and coenergy satisfy Legendre identity");
            SelfTestHost.Check(model.Kind==ElementKind.Capacitor?sweep.Current.StaticTorqueNmOrForceN<0:sweep.Current.StaticTorqueNmOrForceN>0,"conditional effort points toward greater overlap/insertion");
            SelfTestHost.Check(MechanicalTuningSensitivity.Inspect(model,template.Footprint).Rows.Count==model.Keys.Count,"all declared geometry inputs have explicit design-sensitivity interpretation");
            var owner=new ComponentInstanceId("x1"); var a=new NetId("a"); var b=new NetId("b");
            var graph=new CircuitGraph(); graph.AddNet(a,false); graph.AddNet(b,true); var values=new ValueMap(); values.Set(owner,value);
            var compiled=PassiveNetwork.Compile(graph,new[] {new LabElement(owner,model.Kind,a,b,value.Primary)},values,25);
            var main=compiled.Elements.Single(e=>e.Owner.Value=="$passive.x1.main");
            Close(main.Primary.Typ,model.ValueAt(model.Position),1e-12,"compiler stamps static geometry value once, before separate electrical storage/ambient laws");
            var law=value.Passive.NonlinearStorage;
            double voltage=model.Kind==ElementKind.Capacitor?state:0,current=model.Kind==ElementKind.Inductor?state:0;
            double energy=law==null?.5*value.Primary.Typ*state*state:law.Energy(value.Primary.Typ,state);
            var accepted=new TransientBranchState(main.Owner,main.NetA,main.NetB,1,voltage,current,energy,true,kind:model.Kind);
            var publication=new TransientResult {Ok=true,Time=new[] {1.0},BranchStates=new[] {accepted}};
            if(law!=null) publication.NonlinearStorageByComponent.Add(owner,new NonlinearStorageReadback(compiled.StorageBindings.Single(),state));
            var endpoint=MechanicalTuningEndpoint.Inspect(owner,template,value,25,compiled.Elements,compiled.StorageBindings,publication);
            SelfTestHost.Check(endpoint.AcceptedFieldEnergyJoules==energy&&endpoint.PhysicalSeconds==1,"mechanical endpoint inspector retains accepted electrical field energy and time");
            publication.Time=new[] {2.0};
            Reject(()=>MechanicalTuningEndpoint.Inspect(owner,template,value,25,compiled.Elements,compiled.StorageBindings,publication),"endpoint inspector refuses publication timestamp mismatch");
        }
        private static MechanicalTuningModel Replace(MechanicalTuningModel model,string key,double value)
        {
            var inputs=model.Parameters.ToDictionary(p=>p.Name,p=>p,StringComparer.Ordinal);
            inputs[key]=ParameterSpec.Exact(key,MechanicalTuningModel.Unit(key),value,Fixture);
            return new MechanicalTuningModel(model.Law,inputs);
        }
        private static LabProject Project(PartTemplate template,PartValue value)
        {
            var project=new LabProject(); var id=new ComponentInstanceId("x1");
            project.Graph.AddComponent(id,template.Definition,"X1"); project.Graph.SetPins(id,template.Pins); project.Values.Set(id,value);
            return project;
        }
        private static void Close(double actual,double expected,double relative,string detail)
        { SelfTestHost.Check(Math.Abs(actual-expected)<=1e-25+relative*Math.Max(Math.Abs(actual),Math.Abs(expected)),detail); }
        private static void Reject(Action action,string detail)
        {
            bool rejected=false;
            try { action(); }
            catch(Exception ex) when(ex is ArgumentException||ex is InvalidOperationException) { rejected=true; }
            SelfTestHost.Check(rejected,detail);
        }
    }
}
