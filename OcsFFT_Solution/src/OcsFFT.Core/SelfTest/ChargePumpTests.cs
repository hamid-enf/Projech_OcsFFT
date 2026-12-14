using System;
using System.Collections.Generic;
using System.Linq;
using Enf.OcsFFT.Core.Lab.Analysis;
using Enf.OcsFFT.Core.Lab.Domain;
using Enf.OcsFFT.Core.Lab.IntegratedCircuits;

namespace Enf.OcsFFT.Core
{
    internal static class ChargePumpTests
    {
        public static void Construction()
        {
            var evidence=new Provenance(SourceKind.UserDefined,"Explicit pump test assumption, not manufacturer qualification");
            foreach(var mode in Enum.GetValues<ChargePumpMode>())
            {
                var model=ChargePumpModel.Educational(mode);
                var encoded=ChargePumpJson.Write(model);
                Check(ChargePumpJson.Write(ChargePumpJson.Read(encoded))==encoded,"complete attributed independent autonomous pump law interchange");
                Check(model.Paths.Count==4&&model.Paths.Count(p=>p.ChargePath)==2,"four independent finite charge/transfer paths");
                Check(model.Phase(0,1)==ChargePumpPhase.Starting,"explicit startup phase before autonomous origin");
                Check(model.Phase(1,1)==ChargePumpPhase.Charge,"autonomous origin begins charge phase");
                Check(model.Phase(model.ChargeEnd+1e-10,0)==ChargePumpPhase.FirstGap,"explicit first nonoverlap phase");
                Check(model.Phase(model.TransferStart+1e-10,0)==ChargePumpPhase.Transfer,"explicit transfer phase");
                Check(model.Phase(model.TransferEnd+1e-10,0)==ChargePumpPhase.SecondGap,"explicit second nonoverlap phase");
                Check(model.Paths.All(p=>!model.Active(p,ChargePumpPhase.Starting)),"startup leaves finite off paths, no active output force");
                Check(model.Paths.All(p=>model.Resistance(p,ChargePumpPhase.Disabled,298.15)==model.V("offOhms")),"disabled state retains declared finite leakage");
                foreach(var experiment in Enum.GetValues<ChargePumpExperiment>())
                {
                    var design=ChargePumpDesign.Educational(mode,experiment);
                    string complete=ChargePumpDesignJson.Write(design);
                    Check(ChargePumpDesignJson.Write(ChargePumpDesignJson.Read(complete))==complete,"complete independent pump model/circuit/body recipe interchange");
                    if(experiment==ChargePumpExperiment.SupplyRamp)
                    {
                        Check(design.V("initialInputVolts")==0,"finite source ramp experiment explicitly starts actual input field at zero");
                        Check(ChargePumpRecipes.Supply(design).RampSeconds==design.V("supplyRampSeconds"),"actual source EMF ramp retained independently from input capacitor voltage");
                    }
                    if(experiment==ChargePumpExperiment.AmbientPulse)
                        Check(ChargePumpRecipes.Environment(design).Timeline!=null,"actual thermal chamber pulse retained as independent ambient energy program");
                    var graph=ChargePumpRecipes.Create(design);
                    string actual=PhysicalAssemblyJson.Write(graph);
                    Check(PhysicalAssemblyJson.Write(PhysicalAssemblyJson.Read(actual))==actual,"actual autonomous pump external graph round trip");
                    Check(graph.Components.Count(p=>p.Analog?.ChargePump!=null)==1,"exactly one autonomous pump submodel in standalone recipe");
                    Check(!graph.Components.Any(p=>p.Primitive==AssemblyPrimitive.VoltageDriver&&p.Node("P")=="output"),"actual OUT is never a forced voltage driver");
                    var part=graph.Components.Single(p=>p.Analog?.ChargePump!=null);
                    Check(part.Analog.Package.Pins.Count==6,"independent fixed six-terminal package inventory");
                    Check(new ChargePumpPackageReview(graph,part.Id).NonpositiveEndpointGapCount==0,"educational fixed lead endpoints distinct");
                    var changed=ChargePumpEdits.Coefficient(graph,part.Id,"onOhms",3,evidence);
                    Check(changed.Components.Single(p=>p.Id==part.Id).Analog.ChargePump.V("onOhms")==3,"actual pump law replaced atomically");
                    Check(part.Analog.ChargePump.V("onOhms")==2,"prior pump model immutable");
                    Check(changed.Components.Single(p=>p.Id==part.Id).Terminals.OrderBy(p=>p.Key).SequenceEqual(part.Terminals.OrderBy(p=>p.Key)),"actual model edit preserves real terminal topology");
                    var session=new FunctionalGraphSession(graph);
                    session.Adopt(changed);
                    session.Undo();
                    Check(PhysicalAssemblyJson.Write(session.Current)==actual,"actual pump edit undo retains exact graph");
                    session.Redo();
                    Check(PhysicalAssemblyJson.Write(session.Current)==PhysicalAssemblyJson.Write(changed),"actual pump edit redo retains exact changed graph");
                }
                foreach(int count in new[] {2,3})
                {
                    var design=ChargePumpCascadeDesign.Educational(mode,count);
                    string json=ChargePumpCascadeJson.Write(design);
                    Check(ChargePumpCascadeJson.Write(ChargePumpCascadeJson.Read(json))==json,"complete independent cascade-stage interchange");
                    var graph=ChargePumpCascade.Create(design);
                    Check(graph.Components.Count(p=>p.Analog?.ChargePump!=null)==count,"cascade has actual independent IC states, not hidden multiplied rail");
                    Check(graph.Components.Count(p=>p.Primitive==AssemblyPrimitive.VoltageDriver)==1,"cascade has one actual supply source; no hidden interstage energy source");
                    Check(graph.Components.Count(p=>p.Primitive==AssemblyPrimitive.Capacitor)==count*3,"independent input/flying/output actual fields per cascade stage");
                    var first=graph.Components.Single(p=>p.Id=="stage-1.pump");
                    var second=graph.Components.Single(p=>p.Id=="stage-2.pump");
                    Check(mode==ChargePumpMode.Doubling?second.Node("VDD")==first.Node("OUT"):second.Node("VSS")==first.Node("OUT"),"actual shared-energy cascade node connection follows declared topology");
                    string actual=PhysicalAssemblyJson.Write(graph);
                    Check(PhysicalAssemblyJson.Write(PhysicalAssemblyJson.Read(actual))==actual,"actual shared-energy cascade preserves exact topology");
                }
                Reject(()=>model.With("gapSeconds",model.Period,evidence));
                Reject(()=>model.With("maximumStep",model.Period,evidence));
                Reject(()=>ChargePumpJson.Read(encoded.Replace("\"Version\": 1","\"Version\": 1, \"Version\": 1")));
                Reject(()=>ChargePumpJson.Read(encoded.Replace("\"Mode\": \""+mode+"\"","\"Mode\": \"0\"")));
            }
            var m=ChargePumpModel.Educational();
            var memory=new Dictionary<string,double>();
            ChargePumpHybrid.Commit(m,"pump",0,5,5,298.15,memory);
            var enabled=new AssemblyMemory(memory);
            Check(ChargePumpHybrid.Enabled(enabled,"pump"),"actual supply/EN accepted startup enable");
            Check(ChargePumpHybrid.Phase(m,"pump",enabled,0)==ChargePumpPhase.Starting,"actual startup delay all-off");
            double origin=ChargePumpHybrid.Origin(enabled,"pump");
            Check(origin==m.V("startupSeconds"),"startup origin tied to actual enable commit time");
            ChargePumpHybrid.Commit(m,"pump",origin,1,5,298.15,memory);
            Check(!ChargePumpHybrid.Enabled(new AssemblyMemory(memory),"pump"),"actual supply UVLO disables autonomous paths");
            ChargePumpHybrid.Commit(m,"pump",origin*2,5,5,430,memory);
            Check(ChargePumpHybrid.Shutdown(new AssemblyMemory(memory),"pump"),"actual thermal trip prevents startup");
            ChargePumpHybrid.Commit(m,"pump",origin*3,5,5,380,memory);
            Check(ChargePumpHybrid.Enabled(new AssemblyMemory(memory),"pump"),"actual thermal recovery restarts explicit delay");
        }
        public static void RetainedTrajectory()
        {
            var evidence=new Provenance(SourceKind.UserDefined,"Explicit short autonomous pump regression experiment");
            foreach(var mode in Enum.GetValues<ChargePumpMode>())
            {
                var design=ChargePumpDesign.Educational(mode).With("cycles",2,evidence);
                var graph=ChargePumpRecipes.Create(design);
                var run=PhysicalAssemblyRun.Solve(graph);
                Check(run.IsComplete,"actual autonomous pump short accepted trajectory complete");
                Check(new ChargePumpSnapshot(run,"pump",0).DeviceTerminalPower==null,"initial autonomous pump snapshot has no fabricated power receipt");
                foreach(int index in Enumerable.Range(1,run.Samples.Count-1))
                {
                    var receipt=new ChargePumpInterval(run,"pump",index);
                    Check(receipt.MaximumPinResidual<1e-7,"independent actual pump pin current reconstruction");
                    Check(Math.Abs(receipt.ElectricalClosure)<1e-7,"independent pump actual internal field/heat work identity");
                    Check(Math.Abs(receipt.ThermalClosure)<1e-7,"independent pump actual thermal work identity");
                    Check(Math.Abs(receipt.CombinedClosure)<1e-7,"independent pump combined accepted work identity");
                    Check(receipt.Heat>=0,"actual internal resistance/bias heat nonnegative on supported positive supply");
                }
                var threshold=new ChargePumpStartupReview(run,"pump",mode==ChargePumpMode.Inverting?-.1:.1);
                Check(!threshold.InitialAlreadyBeyond,"zero explicit initial output is not promoted to pre-existing threshold arrival");
                if(threshold.HasArrivalBracket)
                    Check(threshold.ArrivalEnd>threshold.ArrivalStart,"startup measurement preserves actual nonzero endpoint bracket rather than inventing exact crossing");
                var events=new ChargePumpEventReview(run,"pump");
                Check(events.FlagMismatchCount==0&&events.OriginMismatchCount==0,"independent actual UVLO/EN/thermal/origin reconstruction");
                var clock=new ChargePumpClockReview(run,"pump");
                Check(clock.PhaseMismatchCount==0&&clock.OverlapCount==0&&clock.HiddenBoundaryCount==0,"actual autonomous declared boundaries represented without hidden active overlap");
                var transfer=new ChargePumpTransferReview(run,ChargePumpSelection.RecipeDefaults(run));
                Check(transfer.MaximumChargeResidual<1e-9,"actual independent external flying/output charge conservation");
                Check(transfer.MaximumFlyingWorkResidual<1e-7&&transfer.MaximumOutputWorkResidual<1e-7,"external actual ESR/field/method-defect identities");
                Check(new ChargePumpSupportReview(run,"pump").OutsideCount==0,"actual pump accepted support witnesses");
                var fine=PhysicalAssemblyRun.Solve(graph,maximumStep:graph.Step*.5);
                Check(new ChargePumpRefinementReview(run,fine,"pump").BothComplete,"actual same-graph retained pump refinement");
            }
        }
        private static void Check(bool condition,string message) => SelfTestHost.Check(condition,message);
        private static void Reject(Action action)
        {
            bool rejected=false;
            try {action();}
            catch(ArgumentException) {rejected=true;}
            Check(rejected,"unsupported or malformed independent pump law refused without clipping/default substitution");
        }
    }
}
