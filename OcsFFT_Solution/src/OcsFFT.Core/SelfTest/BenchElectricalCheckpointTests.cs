using System;
using System.Collections.Generic;
using System.Text.Json;
using Enf.OcsFFT.Core.Lab.Analysis;
using Enf.OcsFFT.Core.Lab.Domain;
using Enf.OcsFFT.Core.Lab.Solver;

namespace Enf.OcsFFT.Core
{
    // Source-authored fixtures only; execution belongs to the owner batch.
    internal static class BenchElectricalCheckpointTests
    {
        private static readonly ComponentInstanceId R=new ComponentInstanceId("r");
        private static readonly NetId A=new NetId("a"),B=new NetId("b");
        private static BenchElectricalPresentationPolicy Policy(bool current=true,bool voltage=true,bool enabled=true,int mapped=1,int markers=4)
        {
            return new BenchElectricalPresentationPolicy(enabled,current,voltage,true,true,true,mapped,markers,0);
        }
        private static BenchElectricalVisualFrame Static(double? voltage=2,double? current=.002,double voltageReference=5)
        {
            return BenchElectricalVisualFrame.StaticOperatingPoint(new List<BenchElectricalVisualItem>
            {
                new BenchElectricalVisualItem("r",BenchVisualTargetKind.Component,"1 → 2",voltage,current,voltageReference,.02,"fixture")
            },0,0,voltageReference,.02);
        }
        private static BenchElectricalVisualCheckpoint Pin(BenchElectricalVisualFrame frame,string epoch="one",BenchElectricalPresentationPolicy policy=null)
        {
            return new BenchElectricalVisualCheckpoint(epoch,"fixture pin",frame,policy??Policy());
        }
        public static void Run()
        {
            StaticProvenance();
            ExactComparisons();
            PresentationBounds();
            DetachedDcCapture();
        }
        private static void StaticProvenance()
        {
            var frame=Static();
            SelfTestHost.Check(frame.IsStaticOperatingPoint&&!frame.AcceptedPhysicalSeconds.HasValue,"DC frame has no physical timestamp");
            var files=BenchElectricalVisualExport.Create(frame);
            using(var json=JsonDocument.Parse(files["electrical-graphics.json"]))
            {
                var root=json.RootElement;
                SelfTestHost.Check(root.GetProperty("physicalSeconds").ValueKind==JsonValueKind.Null,"DC JSON does not invent t=0");
                SelfTestHost.Check(root.GetProperty("phase").ValueKind==JsonValueKind.Null,"DC JSON does not invent moving phase");
                SelfTestHost.Check(root.GetProperty("symbolicPeriodSeconds").ValueKind==JsonValueKind.Null,"DC JSON has no transient period");
            }
            string reason;
            SelfTestHost.Check(!new BenchElectricalVisualLedger().Observe(frame,out reason),"DC point cannot become a time-zero transient receipt");
            var selection=BenchElectricalVisualSelection.Find(frame,BenchVisualTargetKind.Component,"r");
            SelfTestHost.Check(selection.CompactText().Contains("no physical timestamp"),"DC selected readout names static provenance");
            var audit=new BenchElectricalVisualAudit(Static(0,null));
            SelfTestHost.Check(audit.DeterminedCurrents==0&&audit.AvailableVoltages==1,"unknown current and exact-zero voltage remain distinct in audit");
            SelfTestHost.Check(audit.Coverage[0].ZeroVoltage==1&&audit.Coverage[0].CurrentUndetermined==1,"coverage does not zero-fill unknown current");
        }
        private static void ExactComparisons()
        {
            var before=Pin(Static());
            var remap=new BenchElectricalCheckpointComparison(before,Pin(Static(voltageReference:10)));
            SelfTestHost.Check(remap.SameElectricalValues&&!remap.SameVisualMapping,"magnitude remap changes no electrical values");
            SelfTestHost.Check(!remap.CanComparePhysicalTime&&!remap.PhysicalSecondsDifference.HasValue&&!remap.SameSymbolicPhase.HasValue,"DC pins have no time difference or phase equality");
            var changed=new BenchElectricalCheckpointComparison(before,Pin(Static(current:-.002)));
            SelfTestHost.Check(changed.UnexpectedSameEndpointMutation&&changed.ChangedCurrents==1,"same static identity changing current is explicitly suspicious");
            var reset=new BenchElectricalCheckpointComparison(before,Pin(Static(current:-.002),"two"));
            SelfTestHost.Check(reset.Relation==BenchElectricalCheckpointRelation.DifferentTrajectory&&!reset.UnexpectedSameEndpointMutation,"new epoch is not a same-endpoint mutation");
            var absent=new BenchElectricalCheckpointComparison(before,null);
            SelfTestHost.Check(absent.RemovedTargets==1&&!absent.SameElectricalValues,"reset absence is a removed target, not a zero frame");
            var unknown=new BenchElectricalCheckpointComparison(Pin(Static(current:null)),Pin(Static(current:0)));
            SelfTestHost.Check(unknown.ChangedCurrents==1,"nullable current transition to exact zero is a change");
            var policy=new BenchElectricalCheckpointComparison(before,Pin(Static(),policy:Policy(current:false,markers:1)));
            SelfTestHost.Check(policy.SameElectricalValues&&!policy.SamePresentationPolicy&&!policy.SameGeometryCounts,"current preference and marker counts remain separate from values");
            using(var json=JsonDocument.Parse(BenchElectricalCheckpointExport.Json(absent)))
                SelfTestHost.Check(json.RootElement.GetProperty("after").ValueKind==JsonValueKind.Null,"machine comparison retains absent current pin");
            SelfTestHost.Check(BenchElectricalCheckpointExport.Csv(unknown).Contains(",true,true,2,,2,0,"),"CSV preserves blank unknown then numeric zero");
        }
        private static void PresentationBounds()
        {
            var valid=new BenchElectricalPresentationAudit(Static(),Policy());
            SelfTestHost.Check(valid.MaximumPossibleMarkers==4&&valid.MinimumExpectedVoltageMarkers==1&&valid.Inconsistencies.Count==0,"one mapped nonzero V/I target supports three arrows and one bar");
            SelfTestHost.Check(!valid.EffectiveMotion,"static DC disallows travelling motion even under requested motion policy");
            var excess=new BenchElectricalPresentationAudit(Static(),Policy(markers:5));
            SelfTestHost.Check(excess.Inconsistencies.Count>0,"excess renderer markers are not silently accepted");
            var voltageOnly=new BenchElectricalPresentationAudit(Static(),Policy(current:false,markers:1));
            SelfTestHost.Check(voltageOnly.MaximumPossibleMarkers==1&&voltageOnly.Inconsistencies.Count==0,"disabled current geometry does not require arrows");
            var zero=new BenchElectricalPresentationAudit(Static(0,0),Policy(markers:0));
            SelfTestHost.Check(zero.MaximumPossibleMarkers==0&&zero.Inconsistencies.Count==0,"mapped exact-zero quantities can have no markers");
            var off=new BenchElectricalPresentationAudit(Static(),Policy(enabled:false,markers:0,mapped:0));
            SelfTestHost.Check(off.MaximumPossibleMarkers==0,"global OFF does not imply physical zero");
        }
        private static void DetachedDcCapture()
        {
            var graph=new CircuitGraph();
            graph.AddNet(A,false);
            graph.AddNet(B,true);
            graph.AddComponent(R,new ComponentDefinitionId("resistor.metal-film"),"R");
            graph.SetPins(R,new[]{new PinDefinition("1",PinElectricalType.Passive,1),new PinDefinition("2",PinElectricalType.Passive,2)});
            graph.Connect(PinId.Of(R,"1"),A);
            graph.Connect(PinId.Of(R,"2"),B);
            var parameter=ParameterSpec.Exact("R","ohm",1000,new Provenance(SourceKind.UserDefined,"detached capture fixture"));
            var elements=new List<LabElement> {new LabElement(R,ElementKind.Resistor,A,B,parameter)};
            // Deliberately supplied original accepted record, no solver invoked.
            var op=new OperatingPointResult
            {
                Ok=true,X=new[]{2.0},Residual=0,Iterations=1,
                System=new MnaSystem
                {
                    A=new double[1,1],B=new double[1],ReferenceNet=B,NodeRows=1,BranchRows=0,
                    RowNet=new[]{A},RowLabels=new[]{"a"}
                }
            };
            var snapshot=BenchDcElectricalVisualSnapshot.Capture(op,elements,new List<DiodeElement>(),graph,new ValueMap(),
                new BreadboardWorkspace(),Array.Empty<PassiveTerminalBinding>(),null,null,null);
            op.X[0]=99;
            var first=snapshot.Frame(5,.02);
            var second=snapshot.Frame(10,.04);
            SelfTestHost.Check(first.Items.Count==1&&first.Items[0].VoltageVolts==2&&first.Items[0].CurrentAmps==.002,"DC capture detaches original values from mutable solution");
            SelfTestHost.Check(second.Items[0].VoltageVolts==2&&second.Items[0].CurrentAmps==.002&&first.Items[0].VoltageLevel!=second.Items[0].VoltageLevel,"DC preference remap cannot re-solve or mutate original electrical values");
            SelfTestHost.Check(snapshot.OriginalPointDiagnostics.Contains("not a new operating point"),"DC diagnostics explicitly distinguish evaluation from solve");
            op.Ok=false;
            bool refused=false;
            try { BenchDcElectricalVisualSnapshot.Capture(op,elements,new List<DiodeElement>(),graph,new ValueMap(),new BreadboardWorkspace(),null,null,null,null); }
            catch(ArgumentException) { refused=true; }
            SelfTestHost.Check(refused,"failed DC point cannot publish static graphics");
        }
    }
}
