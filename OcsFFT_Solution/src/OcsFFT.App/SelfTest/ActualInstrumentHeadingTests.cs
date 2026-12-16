using System;
using System.Linq;
using System.Threading;
using System.Windows.Media.Media3D;
using Enf.OcsFFT.App.Lab;
using Enf.OcsFFT.Core;
using Enf.OcsFFT.Core.Lab.Domain;
using Enf.OcsFFT.Core.Lab.Editing;

namespace Enf.OcsFFT.App
{
    internal static class ActualInstrumentHeadingTests
    {
        internal static void Run()
        {
            if(Thread.CurrentThread.GetApartmentState()==ApartmentState.STA) { RunSta(); return; }
            Exception failure=null;
            var thread=new Thread(()=> { try { RunSta(); } catch(Exception error) { failure=error; } });
            thread.SetApartmentState(ApartmentState.STA);
            thread.Start(); thread.Join();
            if(failure!=null) throw new InvalidOperationException("Actual instrument heading contracts failed.",failure);
        }
        private static void RunSta()
        {
            foreach(string id in new[]{"$supply","$generator","$scope"})
            {
                try { Inspect(id); }
                catch(Exception error)
                {
                    PackageRenderEvidence.Failure("instrument / "+id,-1,error);
                    Check(false,id+" / "+error.GetType().Name+": "+error.Message);
                }
            }
        }
        private static void Inspect(string id)
        {
            var source=new LabProject();
            string saved=source.ToJson();
            var zero=LabScene3D.InspectActualInstrument(source,id);
            Check(zero.Meshes.Count>0,id+" / actual body mesh inventory is nonempty");
            Check(source.ToJson()==saved,id+" / baseline instrument rendering is read-only");
            for(int step=0;step<8;step++)
            {
                using var checks=PackagePoseChecks.Begin("instrument / "+id,step);
                try
                {
                    var plan=BenchInstrumentMotion.Rotate(source,id,step*45);
                    var candidate=plan.After();
                    plan.InspectChanges().RequireOnlySections(new[]{"instrumentLayout"});
                    var actual=LabScene3D.InspectActualInstrument(candidate,id);
                    Check(actual.Meshes.Count==zero.Meshes.Count,id+" / body/control mesh count at heading "+step);
                    Check(actual.Meshes.All(m=>m.Pickable&&!string.IsNullOrWhiteSpace(m.SelectionToken)
                        &&m.SelectionToken.StartsWith(id,StringComparison.Ordinal)),
                        id+" / actual body/knob/socket selection tokens remain owned by their instrument "+step);
                    var comparison=PackageHeadingComparison.Compare(zero,actual,1e-8);
                    Check(comparison.Passed,id+" / per-mesh control heading covariance "+step+": "+comparison);
                    var a=actual.Meshes.SelectMany(m=>m.WorldPositions).ToArray();
                    var b=zero.Meshes.SelectMany(m=>m.WorldPositions).ToArray();
                    bool same=a.Length==b.Length;
                    double angle=step*Math.PI/4,c=Math.Cos(angle),s=Math.Sin(angle);
                    for(int index=0;same&&index<a.Length;index++)
                    {
                        double x=b[index].X-zero.Pose.X,y=b[index].Y-zero.Pose.Y;
                        var expected=new Point3D(actual.Pose.X+x*c-y*s,actual.Pose.Y+x*s+y*c,b[index].Z);
                        same=(a[index]-expected).Length<1e-9;
                    }
                    Check(same,id+" / actual body displays knobs and sockets share the exact 45-degree transform "+step);
                    Check(candidate.ToJson()==plan.After().ToJson(),id+" / renderer does not mutate settings contacts or readbacks "+step);
                    Check(source.ToJson()==saved,id+" / heading/capture preparation leaves original instrument document unchanged "+step);
                    Check(BenchInstrumentPresentationUpdate.TryPrepare(source,candidate,out var presentation),
                        id+" / diagonal pose retains narrow runtime-preserving presentation permission "+step);
                    Check(presentation.MatchesAfter(candidate),id+" / actual diagonal presentation verifies whole document "+step);
                    InspectControlPicking(actual,id,step);
                    PackageRenderEvidence.Capture("instrument / "+id,step,actual);
                }
                catch(Exception error)
                {
                    PackageRenderEvidence.Failure("instrument / "+id,step,error);
                    Check(false,id+" / heading "+step+" / "+error.GetType().Name+": "+error.Message);
                }
            }
        }
        private static void InspectControlPicking(PackageSceneAudit audit,string id,int step)
        {
            foreach(string token in audit.Meshes.Select(m=>m.SelectionToken).Distinct(StringComparer.Ordinal))
            {
                bool selected=false;
                int attempts=0;
                foreach(var mesh in audit.Meshes.Where(m=>m.SelectionToken==token))
                {
                    for(int index=0;index+2<mesh.TriangleIndices.Count&&attempts<64;index+=3)
                    {
                        var a=mesh.WorldPositions[mesh.TriangleIndices[index]];
                        var b=mesh.WorldPositions[mesh.TriangleIndices[index+1]];
                        var c=mesh.WorldPositions[mesh.TriangleIndices[index+2]];
                        var normal=Vector3D.CrossProduct(b-a,c-a);
                        if(normal.LengthSquared<1e-22) continue;
                        normal.Normalize();
                        attempts++;
                        var centre=new Point3D((a.X+b.X+c.X)/3,(a.Y+b.Y+c.Y)/3,(a.Z+b.Z+c.Z)/3);
                        var hit=audit.PickRay(centre+normal*.00001,-normal);
                        if(hit.Hit&&hit.JumperId==token) { selected=true; break; }
                    }
                    if(selected||attempts>=64) break;
                }
                Check(selected,id+" / actual WPF ray selects the original body/control/socket token "+token+" / "+step);
            }
        }
        private static void Check(bool value,string text)
        {
            PackagePoseChecks.Record(value,text);
            SelfTestHost.Check(value,"actual instrument renderer heading: "+text);
        }
    }
}
