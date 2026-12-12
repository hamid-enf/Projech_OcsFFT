using System;
using System.Collections.Generic;
using Enf.OcsFFT.Core.Lab.Domain;
using Enf.OcsFFT.Core.Lab.Editing;
namespace Enf.OcsFFT.Core
{
    internal static class AuthoredWireClearanceGateTests
    {
        private static BenchCablePoint P(double x,double y)=>new BenchCablePoint(x,y,.02);
        private static CableGeometryWorkspace Workspace(IReadOnlyList<BenchCableObstacle> bodies=null)
        {
            var workspace=new CableGeometryWorkspace(bodies??new List<BenchCableObstacle>());
            workspace.Add("capture-source",new[]{P(0,0),P(.04,0)},.00036,0,"wire");
            return workspace;
        }
        public static void Run()
        {
            IdentityAndSnapshot(); PeerAndBody(); MandatoryApplyAndBudget();
        }
        private static void IdentityAndSnapshot()
        {
            var original=new[]{P(0,0),P(.04,0)}; var workspace=Workspace(); var snapshot=workspace.CandidateSnapshot();
            workspace.Add("later-peer",new[]{P(.02,-.02),P(.02,.02)},.00036,0);
            var clear=snapshot.Check("wire",original,original,.00036);
            SelfTestHost.Check(clear.Passed&&clear.ExcludedCaptureId=="capture-source"&&clear.Peers==0,
                "authored candidate gate: explicit unique original is excluded and immutable snapshot does not acquire later live captures");
            var unmapped=new CableGeometryWorkspace(new List<BenchCableObstacle>()); unmapped.Add("looks-identical",original,.00036,0);
            bool refused=false; try { unmapped.CandidateSnapshot().Check("wire",original,original,.00036); } catch(ArgumentException) { refused=true; }
            SelfTestHost.Check(refused,"authored candidate gate: coordinate similarity never substitutes for authored route identity");
            workspace=Workspace(); workspace.Add("duplicate-owner",original,.00036,0,"wire"); refused=false;
            try { workspace.CandidateSnapshot().Check("wire",original,original,.00036); } catch(ArgumentException) { refused=true; }
            SelfTestHost.Check(refused&&workspace.CandidateSnapshot().Inventory().AmbiguousParts==2,
                "authored candidate gate: multiple captures for one authored ID refuse ambiguous exclusion and remain visible in inventory");
            refused=false;
            try { snapshot.Check("wire",new[]{P(0,0),P(.041,0)},original,.00036); } catch(ArgumentException) { refused=true; }
            SelfTestHost.Check(refused,"authored candidate gate: source geometry must match captured original before exclusion");
        }
        private static void PeerAndBody()
        {
            var original=new[]{P(0,0),P(.04,0)}; var workspace=Workspace();
            workspace.Add("crossing-peer",new[]{P(.02,-.02),P(.02,.02)},.00036,0);
            var check=workspace.CandidateSnapshot().Check("wire",original,original,.00036);
            SelfTestHost.Check(!check.Passed&&check.Complete&&check.Findings.Count>0&&check.PeerChecks.Count==1,
                "authored candidate gate: actual crossing peer is not removed with source and blocks a complete audit");
            workspace=Workspace(new[]{new BenchCableObstacle {Left=.015,Right=.025,Bottom=-.005,Top=.005,Height=.03}});
            check=workspace.CandidateSnapshot().Check("wire",original,original,.00036);
            SelfTestHost.Check(!check.Passed&&check.Findings.Count>0&&check.Bodies==1,
                "authored candidate gate: conservative supplied body envelope intrusion blocks application");
            workspace=Workspace(); workspace.MarkIncomplete("fixture capture failure");
            check=workspace.CandidateSnapshot().Check("wire",original,original,.00036);
            SelfTestHost.Check(!check.Passed&&!check.CaptureComplete&&check.CaptureFailure.Contains("fixture"),
                "authored candidate gate: incomplete scene capture never becomes permission despite zero geometric witnesses");
            SelfTestHost.Check(check.ToCsv().Contains("excluded_capture")&&workspace.CandidateSnapshot().Inventory().ToCsv().Contains("capture-source"),
                "authored candidate reports retain exact exclusion identity, source capture data and incomplete qualification");
        }
        private static void MandatoryApplyAndBudget()
        {
            var source=new WireRoute(new WireRouteId("wire"),new PinId("a.1"),new PinId("b.1"),
                new[]{new WireRoutePoint(.02,0,.02)},WireRoutingMode.Polyline,0xff00ff00,.00036);
            var workspace=new CableGeometryWorkspace(new List<BenchCableObstacle>());
            workspace.Add("source",new[]{P(0,0),P(.02,0),P(.02,.02)},.00036,0,"wire");
            workspace.Add("peer",new[]{P(.01,-.01),P(.01,.01)},.00036,0);
            var plan=CheckedAuthoredWirePlan.Create(source,P(0,0),P(.02,.02),.004,.00005,workspace.CandidateSnapshot());
            var routes=new WireRouteMap(); routes.Add(source); var history=new WireRouteGeometryHistory(); bool refused=false;
            try { plan.Apply(history,routes,P(0,0),P(.02,.02)); } catch(InvalidOperationException) { refused=true; }
            WireRoute current; routes.TryGet(source.Id,out current);
            SelfTestHost.Check(refused&&history.UndoCount==0&&WireRouteGeometryChange.Same(current,source),
                "authored checked plan: candidate with peer witness cannot write route or consume undo history");
            var original=new[]{P(0,0),P(.04,0)};
            var bounded=Workspace().CandidateSnapshot().Check("wire",original,original,.00036,budget:1);
            SelfTestHost.Check(!bounded.Complete&&!bounded.Passed&&bounded.Comparisons<=1,
                "authored candidate gate: global comparison exhaustion is incomplete, not an empty-witness pass");
        }
    }
}
