using System;
using System.Linq;
using Enf.OcsFFT.Core.Lab.Analysis;
using Enf.OcsFFT.Core.Lab.Domain;
using Enf.OcsFFT.Core.Lab.IntegratedCircuits;

namespace Enf.OcsFFT.Core
{
    internal static class BrushMotorTests
    {
        public static void Run()
        {
            var evidence=new Provenance(SourceKind.UserDefined,"Explicit motor test assumption; not manufacturer evidence");
            var construction=BrushMotorConstruction.Educational();
            var model=construction.Model;
            var body=construction.Body;
            Check(BrushMotorJson.Write(BrushMotorJson.Read(BrushMotorJson.Write(construction)))==BrushMotorJson.Write(construction),"complete motor law/load/body attributed JSON round trip");
            Check(model.Inertia==model.V("rotorInertia")+model.Load.V("inertia"),"independent rigid motor and load inertia sum");
            Check(model.Resistance(model.V("referenceKelvin"))==model.V("resistance"),"actual winding thermal origin independent from ambient");
            Check(model.BrushVoltage(-.7)==-model.BrushVoltage(.7),"odd brush voltage law");
            Check(model.MotorDrag(-4)==-model.MotorDrag(4),"odd motor drag law");
            Check(model.Load.Drag(-4)==-model.Load.Drag(4),"odd independent load drag law");
            Check(model.BrushVoltage(-.7)*-.7>=0,"brush dissipation nonnegative in reverse");
            var spring=model.Load.With("spring",.2,evidence).With("stopStiffness",.4,evidence);
            double angle=23,delta=1e-5;
            Check(Math.Abs((spring.Potential(angle+delta)-spring.Potential(angle-delta))/(2*delta)-spring.Restoring(angle))<1e-6,"independent compliant spring/stop potential derivative");
            Check(spring.TangentStiffness(23)==.6||Math.Abs(spring.TangentStiffness(23)-.6)<1e-12,"outer compliant stop adds tangent stiffness");
            var changed=body.With("shaftReach",body.V("shaftReach")*1.1,evidence);
            Check(changed.Envelope().Pins.Zip(body.Envelope().Pins,(a,b)=>a.End.X==b.End.X&&a.End.Y==b.End.Y&&a.End.Z==b.End.Z).All(x=>x),"independent shaft reach never moves fixed electrical terminal ends");
            Reject(()=>body.With("commutatorBars",3.5,evidence));
            Reject(()=>model.With("resistance",0,evidence));
            Reject(()=>model.RequireState(model.V("maximumCurrent")*2,0,0,298.15));
            Reject(()=>model.With("constant",.1,new Provenance(SourceKind.Estimated,"Unattributed as user edit")));
            foreach(var experiment in Enum.GetValues<MotorDriveExperiment>())
            {
                var design=MotorDriveDesign.Educational(experiment);
                var encoded=MotorDriveJson.Write(design);
                Check(MotorDriveJson.Write(MotorDriveJson.Read(encoded))==encoded,"complete motor drive design interchange "+experiment);
                var graph=MotorDriveRecipes.Create(design);
                var graphJson=PhysicalAssemblyJson.Write(graph);
                Check(PhysicalAssemblyJson.Write(PhysicalAssemblyJson.Read(graphJson))==graphJson,"actual motor graph interchange "+experiment);
                Check(graph.Components.Count(p=>p.Analog?.Motor!=null)==1,"exactly one actual motor in each independent experiment");
                Check(graph.Components.Any(p=>p.Id=="bus-source"&&p.Primitive==AssemblyPrimitive.VoltageDriver),"actual finite separate motor bus source");
                if(design.IsBridge)
                {
                    Check(graph.Components.Count(p=>p.Analog?.GeneralIc?.Function==GeneralIcFunction.FloatingPowerSwitch)==4,"four separate actual power paths");
                    Check(graph.Components.Count(p=>p.Analog?.GeneralIc?.Function==GeneralIcFunction.PiecewisePowerRectifier)==4,"four separate actual recirculation paths");
                    var driver=graph.Components.Single(p=>p.Analog?.GeneralIc?.Function==GeneralIcFunction.HBridgeDriver);
                    Check(driver.Node("CS")==driver.Node("VSS"),"grounded current sense does not invent a limiting loop");
                }
                var actual=graph.Components.Single(p=>p.Analog?.Motor!=null);
                var altered=BrushMotorEdits.MotorCoefficient(graph,actual.Id,"resistance",3,evidence);
                Check(altered.Components.Single(p=>p.Id==actual.Id).Analog.Motor.Model.V("resistance")==3,"actual motor law edit installed");
                Check(actual.Analog.Motor.Model.V("resistance")==2,"prior motor construction immutable after edit");
                Check(altered.Components.Single(p=>p.Id==actual.Id).Terminals.OrderBy(p=>p.Key).SequenceEqual(actual.Terminals.OrderBy(p=>p.Key)),"actual motor law edit preserves real connectivity");
                var session=new FunctionalGraphSession(graph);
                session.Adopt(altered);
                session.Undo();
                Check(PhysicalAssemblyJson.Write(session.Current)==graphJson,"motor edit undo restores exact actual graph");
                session.Redo();
                Check(PhysicalAssemblyJson.Write(session.Current)==PhysicalAssemblyJson.Write(altered),"motor edit redo restores exact edited actual graph");
                var fit=new BrushMotorClearance(graph,actual.Id);
                Check(fit.Metres["remaining-radial-construction-fit"]>0,"actual educational body radial construction fit");
                Check(new MotorConstructionReview(graph).MotorCount==1,"construction review reads actual graph motor inventory");
                var curve=new BrushMotorCharacteristic(design.Motor.Model,-10,10,5,298.15,0,0,.2,0);
                Check(curve.Points.Where(p=>p.WithinCurrentSupport).All(p=>Math.Abs(p.FrozenStatePowerClosure.Value)<1e-8),"separate hypothetical characteristic frozen-power identity");
                Reject(()=>BrushMotorEdits.ConstantTorque(graph,actual.Id,100,evidence));
            }
        }
        public static void RetainedTrajectory()
        {
            var evidence=new Provenance(SourceKind.UserDefined,"Explicit short retained motor regression experiment");
            var graph=MotorDriveRecipes.Create(MotorDriveDesign.Educational().With("duration",.0002,evidence));
            var run=PhysicalAssemblyRun.Solve(graph);
            Check(run.IsComplete,"actual short motor trajectory complete");
            Check(!run.Samples[0].HasIntervalReceipt,"initial motor field/state is not an interval power receipt");
            foreach(int index in Enumerable.Range(1,run.Samples.Count-1))
            {
                var interval=new BrushMotorInterval(run,"motor",index);
                Check(Math.Abs(interval.ElectricalClosure)<1e-7,"independent actual motor electrical work identity");
                Check(Math.Abs(interval.MechanicalClosure)<1e-7,"independent actual motor shaft work identity");
                Check(Math.Abs(interval.CombinedClosure)<1e-7,"independent actual motor field shaft thermal closure");
                Check(interval.MaximumPinResidual<1e-7,"actual reconstructed motor terminal current");
                Check(interval.MotorHeat>=0&&interval.LoadFrictionHeat>=0,"physical motor and external load heat nonnegative");
            }
            var trace=new BrushMotorTrace(run,"motor",BrushMotorQuantity.ShaftSpeed);
            Check(trace.Points.Count==run.Samples.Count,"state trace retains explicit initial speed");
            var power=new BrushMotorTrace(run,"motor",BrushMotorQuantity.ElectricalPower);
            Check(power.Points.Count==run.Samples.Count-1,"power trace omits fictitious initialization receipt");
            Check(trace.Nearest(run.Samples.Last().Seconds).SampleIndex==run.Samples.Count-1,"trace endpoint selection uses actual retained index");
            var fine=PhysicalAssemblyRun.Solve(graph,maximumStep:graph.Step*.5);
            Check(new BrushMotorRefinementReview(run,fine,"motor").BothComplete,"same-graph accepted refinement comparison");
            Check(new BrushMotorSnapshot(run,"motor",0).ActualIntoPlus==null,"initial snapshot never manufactures terminal current receipt");
            Check(new BrushMotorSupportReview(run,"motor").OutsideCount==0,"actual motor trajectory within declared educational support");
        }
        private static void Check(bool condition,string message) => SelfTestHost.Check(condition,message);
        private static void Reject(Action action)
        {
            bool rejected=false;
            try {action();}
            catch(ArgumentException) {rejected=true;}
            Check(rejected,"unsupported motor construction is refused instead of silently clipped");
        }
    }
}
