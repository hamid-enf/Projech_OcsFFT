using System;
using Enf.OcsFFT.Core.Lab.Domain;
using Enf.OcsFFT.Core.Lab.Solver;
namespace Enf.OcsFFT.Core
{
    internal static class JumperConductorTests
    {
        private static ParameterSpec P(string n,string u,double v) { return ParameterSpec.Exact(n,u,v,new Provenance(SourceKind.UserDefined,"conductor analytic regression")); }
        public static void Run()
        {
            var copper=JumperConductorModel.Estimate(false,.1,.0005,1e-7);
            double expected=1.76e-8*.1/(Math.PI*.0005*.0005/4);
            var resistance=copper.ResistanceAt(25,P("additional","ohm",.02));
            SelfTestHost.Check(Math.Abs(resistance.Typ-(.02+expected))<1e-14&&resistance.Provenance.Source==SourceKind.Estimated,
                "conductor: bulk rho*length/area adds explicit additional R without promoting estimated quality");
            double hot=copper.ResistanceAt(75,P("additional","ohm",0)).Typ;
            SelfTestHost.Check(Math.Abs(hot-expected*(1+.00393*50))<1e-14,"conductor: ambient temperature adjusts bulk wire resistance");
            SelfTestHost.Check(JumperConductorModel.Estimate(true).ResistanceAt(25,P("R","ohm",0)).Typ>expected,
                "conductor: explicit aluminium bulk estimate differs from copper at equal dimensions");
            var board=BreadboardWorkspace.CreateDefault(null); var seats=new BreadboardSeatMap(); var graph=new CircuitGraph();
            var start=new BreadboardContactLocation(new NetId("bb.tl.00"),0,BreadboardContactKind.TerminalStrip);
            var end=new BreadboardContactLocation(new NetId("bb.tl.01"),0,BreadboardContactKind.TerminalStrip);
            var jumper=new BreadboardJumper("w",start,end,JumperRole.Ground,"#112233",P("R","ohm",.02),null,copper);
            board.AddJumper(jumper); BreadboardPhysicalNetworkReport report;
            var elements=BreadboardPhysicalNetworkBuilder.Build(graph,seats,board,out report,ambientCelsius:75);
            int inductors=0; double actual=0;
            foreach(var e in elements) { if(e.Kind==ElementKind.Inductor&&e.Primary.Typ==1e-7) inductors++; if(e.Owner.Value=="$pbb.jumper.w") actual=e.Primary.Typ; }
            SelfTestHost.Check(inductors==1&&Math.Abs(actual-(.02+hot))<1e-14&&graph.Ground==null,
                "conductor: actual R(T) and series L are compiled; ground colour/role never invent a reference");
            // Exercise the actual physical contact + material R + series L
            // network, not just the presence of an inductor in a list.
            var ground=new NetId("reference"); graph.AddNet(ground,true);
            // Resolve by the standard board id's length rather than assuming a label.
            string prefix="$pbb.copper."+BreadboardWorkspace.MainBoardId.Value.Length+"."+BreadboardWorkspace.MainBoardId.Value+".";
            var left=new NetId(prefix+"bb.tl.00.00"); var right=new NetId(prefix+"bb.tl.01.00");
            var source=new ComponentInstanceId("drive"); var load=new ComponentInstanceId("load");
            var driven=new System.Collections.Generic.List<LabElement>(elements) {
                new LabElement(source,ElementKind.VoltageSource,left,ground,null,P("V","V",1)),
                new LabElement(load,ElementKind.Resistor,right,ground,P("R","ohm",100))};
            AssemblyFailure failure; string detail;
            var ac=AcAnalysis.AtFrequency(driven,graph,1000,right,ground,out failure,out detail);
            double totalResistance=100+actual+2*board.MainBoardProfile.ContactResistance.Typ;
            double expectedAc=100/Math.Sqrt(totalResistance*totalResistance+Math.Pow(2*Math.PI*1000*1e-7,2));
            SelfTestHost.Check(ac.HasValue&&Math.Abs(ac.Value.Magnitude-expectedAc)<1e-10,
                "conductor: material resistance, both real contacts and L participate in solved AC transfer",detail);
            var drives=new System.Collections.Generic.Dictionary<ComponentInstanceId,Func<double,double>>{{source,t=>t==0?0:1}};
            var session=new TransientSession(driven,graph,drives,1e-11,1e-9); session.Play(); session.Advance(100);
            var run=session.Snapshot(); double expectedStep=100/totalResistance*(1-Math.Pow(1+1e-11*totalResistance/1e-7,-100));
            SelfTestHost.Check(run.Ok&&Math.Abs(run.ValueAt(load,session.Time)-expectedStep)<1e-8,
                "conductor: physical jumper RL step preserves actual inductive companion history",run.FailureDetail);
            int netCount=graph.NetCount;
            BreadboardPhysicalNetworkBuilder.Build(graph,seats,board,out report,ambientCelsius:75);
            SelfTestHost.Check(graph.NetCount==netCount,"conductor: rebuild does not leak private series nodes");
            board.ReplaceJumper(new BreadboardJumper("w",start,end,JumperRole.Signal,"#FFFFFF",jumper.Resistance));
            BreadboardPhysicalNetworkBuilder.Build(graph,seats,board,out report);
            SelfTestHost.Check(graph.NetCount==netCount-1&&report.InductiveSegments==0,"conductor: disabling model removes L node, not either physical endpoint");
            var project=new LabProject(); project.Breadboards.AddJumper(jumper);
            string json=project.ToJson(); var loaded=LabProject.FromJson(json);
            SelfTestHost.Check(loaded.Ok&&loaded.Project.Breadboards.Jumpers[0].Conductor.Material==copper.Material
                &&loaded.Project.Breadboards.Jumpers[0].Conductor.Inductance.Typ==1e-7&&loaded.Project.ToJson()==json,
                "conductor: material, explicit geometry, provenance, L and contacts round-trip",loaded.Detail);
            SelfTestHost.Check(board.Clone().Jumpers[0].Conductor==null&&project.Breadboards.Clone().Jumpers[0].Conductor!=null,
                "conductor: workspace snapshots preserve the selected model without sharing mutable jumper collections");
            bool refused=false; try { copper.ResistanceAt(151,P("R","ohm",0)); } catch(ArgumentException) { refused=true; }
            SelfTestHost.Check(refused,"conductor: unsupported ambient is refused, not extrapolated silently");
            refused=false; try { JumperConductorModel.Estimate(false,.1,0); } catch(ArgumentException) { refused=true; }
            SelfTestHost.Check(refused,"conductor: zero conductor diameter cannot produce infinite resistance");
            var legacy=new LabProject(); legacy.Breadboards.AddJumper(board.Jumpers[0]);
            var old=LabProject.FromJson(legacy.ToJson().Replace("\"schemaVersion\": "+LabProject.CurrentSchemaVersion,"\"schemaVersion\": 22"));
            SelfTestHost.Check(old.Ok&&old.Project.Breadboards.Jumpers[0].Conductor==null,"conductor: legacy jumper remains a fixed resistor",old.Detail);
        }
    }
}
