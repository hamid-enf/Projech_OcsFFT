using System;
using System.Collections.Generic;
using System.Globalization;
using System.Threading;
using Enf.OcsFFT.Core.Lab.Domain;
namespace Enf.OcsFFT.Core
{
    internal static class CableBendProfileTests
    {
        private static BenchCablePoint P(double x,double y,double z=.01)=>new BenchCablePoint(x,y,z);
        public static void Run()
        {
            RightAngle(); ArbitraryPlaneAndTightCorners(); ProfilesAndExports(); WorkspaceChecks();
        }
        private static void RightAngle()
        {
            var points=new[]{P(0,0),P(.1,0),P(.1,.1)};
            var plan=CableCircularBends.Create(points,.01,.00001);
            double expected=.2-.02+.01*Math.PI/2;
            SelfTestHost.Check(plan.AllCornersRounded&&plan.Bends.Count==1&&Math.Abs(plan.AnalyticLength-expected)<1e-12
                &&plan.ChordLength<=plan.AnalyticLength&&plan.AnalyticLength-plan.ChordLength<1e-5,
                "circular cable bend: right-angle tangent cuts and analytic arc length match independent quarter-circle geometry");
            var arc=plan.Bends[0];
            SelfTestHost.Check(Math.Abs(arc.Entry.X-.09)<1e-12&&arc.Entry.Y==0&&Math.Abs(arc.Exit.Y-.01)<1e-12
                &&Math.Abs(arc.Centre.X-.09)<1e-12&&Math.Abs(arc.Centre.Y-.01)<1e-12&&arc.MaximumSagitta<=.00001*(1+1e-10),
                "circular cable bend: exact tangent endpoints/centre and sagitta tolerance, not an unconstrained spline");
            bool circle=true;
            for(int i=1;i<=arc.Chords+1;i++) circle&=Math.Abs(CableGeometry.Distance(plan.Points[i],arc.Centre)-.01)<1e-12;
            SelfTestHost.Check(circle&&plan.Points[0].X==0&&plan.Points[plan.Points.Count-1].Y==.1&&points[1].X==.1,
                "circular cable bend: all emitted arc vertices lie on the target circle and original endpoints/control path remain unchanged");
            var repeat=CableCircularBends.Create(points,.01,.00001); bool same=repeat.Points.Count==plan.Points.Count;
            for(int i=0;same&&i<plan.Points.Count;i++) same=plan.Points[i].X==repeat.Points[i].X&&plan.Points[i].Y==repeat.Points[i].Y;
            SelfTestHost.Check(same,"circular cable bend: repeatable geometry without random smoothing or endpoint snapping");
        }
        private static void ArbitraryPlaneAndTightCorners()
        {
            var vertical=CableCircularBends.Create(new[]{P(0,0,0),P(.1,0,0),P(.1,0,.1)},.01,.00001);
            bool planar=true; foreach(var p in vertical.Points) planar&=Math.Abs(p.Y)<1e-12;
            SelfTestHost.Check(vertical.AllCornersRounded&&planar&&Math.Abs(vertical.Bends[0].Centre.Z-.01)<1e-12,
                "circular cable bend: 3D tangent frame handles a vertical bend plane, not only desk XY");
            var tight=CableCircularBends.Create(new[]{P(0,0),P(.001,0),P(.001,.001)},.01,.00001);
            SelfTestHost.Check(!tight.AllCornersRounded&&tight.Bends.Count==0&&tight.Points.Count==3&&tight.Issues[0].RequiredTangentCut>tight.Issues[0].AvailableTangentCut,
                "circular cable bend: impossible requested radius is reported and corner retained, never silently tightened");
            var reverse=CableCircularBends.Create(new[]{P(0,0),P(.1,0),P(0,0)},.01,.00001);
            SelfTestHost.Check(!reverse.AllCornersRounded&&reverse.Bends.Count==0,"circular cable bend: reversal/closed endpoint cusp cannot claim a valid finite tangent fillet");
            bool refused=false; try { CableCircularBends.Create(new[]{P(0,0),P(.1,0),P(.1,.1)},.01,1e-8,4); } catch(ArgumentException) { refused=true; }
            SelfTestHost.Check(refused,"circular cable bend: chord vertex budget refusal publishes no partial candidate");
            var token=new CancellationTokenSource(); token.Cancel(); refused=false;
            try { CableCircularBends.Create(new[]{P(0,0),P(.1,0)},.01,.00001,cancellation:token.Token); } catch(OperationCanceledException) { refused=true; }
            token.Dispose(); SelfTestHost.Check(refused,"circular cable bend: pre-cancelled work cannot publish a successful partial candidate");
        }
        private static void ProfilesAndExports()
        {
            var path=new[]{P(0,0,0),P(0,0,0),P(.03,0,0),P(.03,0,.04)};
            var p=CablePathProfile.Analyze("=untrusted",path,.1);
            SelfTestHost.Check(Math.Abs(p.LengthMetres-.07)<1e-12&&Math.Abs(p.ChordMetres-.05)<1e-12&&Math.Abs(p.PlanarLengthMetres-.03)<1e-12
                &&p.DuplicateVertices==1&&p.Corners.Count==1&&p.RadiusWarnings==1,
                "cable profile: 3D/XY/chord lengths, duplicate normalization and sample-radius warnings remain separate quantities");
            var closed=CablePathProfile.Analyze("closed",new[]{P(0,0),P(.1,0),P(0,0)},0);
            SelfTestHost.Check(!closed.LengthToChordRatio.HasValue&&closed.SampleMinimumRadius==0,
                "cable profile: zero endpoint chord is undefined ratio, and a folded collinear triple has zero diagnostic radius");
            string csv; var culture=CultureInfo.CurrentCulture;
            try { CultureInfo.CurrentCulture=new CultureInfo("sv-SE"); csv=p.PointsCsv(); }
            finally { CultureInfo.CurrentCulture=culture; }
            SelfTestHost.Check(csv.Contains("\"'=untrusted\"")&&csv.Contains("vertex,x_m,y_m,z_m,arclength_m")&&csv.Contains("not electrical conductor length"),
                "cable profile export: invariant coordinates, explicit units and spreadsheet-safe formula-like identities");
        }
        private static void WorkspaceChecks()
        {
            var path=new[]{P(0,0),P(.1,0),P(.1,.1)};
            var body=new BenchCableObstacle {Left=.0965,Right=.0975,Bottom=.0024,Top=.0034,Height=.02};
            var workspace=new CableGeometryWorkspace(new[]{body});
            workspace.Add("selected",path,.0001,0);
            body.Left=-1;
            var candidate=workspace.Preview(1,.01,.00001);
            SelfTestHost.Check(candidate.Plan.AllCornersRounded&&candidate.ClearanceComplete&&candidate.ClearanceFindings.Count>0&&!candidate.CandidatePassesSuppliedChecks,
                "cable preview: circular cut can enter a body absent from original corner; independent captured-envelope validation reports it instead of silently applying geometry");
            var clear=new CableGeometryWorkspace(new List<BenchCableObstacle>()); clear.Add("selected",path,.0001,0);
            var clean=clear.Preview(1,.01,.00001);
            SelfTestHost.Check(clean.CandidatePassesSuppliedChecks&&clear.Entry(1).Points.Count==3&&clear.Entry(1).Points[1].X==.1,
                "cable preview: successful supplied checks never overwrite authored source path");
            clear.MarkIncomplete("missing path");
            var incomplete=clear.Preview(1,.01,.00001);
            SelfTestHost.Check(!incomplete.CandidatePassesSuppliedChecks&&!incomplete.CaptureComplete&&incomplete.ToCsv().Contains("capture_complete=False"),
                "cable preview export: incomplete scene capture cannot become an approved-looking candidate");
            bool refused=false; try { clear.Entry(2); } catch(ArgumentOutOfRangeException) { refused=true; }
            SelfTestHost.Check(refused,"cable preview: rebuild-local part selection outside the captured list is refused");
        }
    }
}
