using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows.Media.Media3D;
using Enf.OcsFFT.Core.Lab.Domain;

namespace Enf.OcsFFT.App.Lab
{
    /// <summary>
    /// Compares each actual production mesh in its package-local coordinate
    /// system. Aggregate bounds cannot detect a reversed polarity stripe, a
    /// stationary knob inside a rotating case, or two terminals swapped within
    /// a symmetric envelope. This comparison is independent of screenshot
    /// approval and does not claim electrical or interaction acceptance.
    /// </summary>
    internal static class PackageHeadingComparison
    {
        internal sealed class Result
        {
            private readonly List<string> _issues=new List<string>();
            internal IReadOnlyList<string> Issues=>_issues.AsReadOnly();
            internal bool Passed=>_issues.Count==0;
            internal int ComparedMeshes { get; set; }
            internal int ComparedVertices { get; set; }
            internal double MaximumPointError { get; set; }
            internal void Fail(string message)
            {
                // Preserve bounded diagnostics even if every vertex is bad.
                if(_issues.Count<64) _issues.Add(message);
            }
            public override string ToString()=>Passed
                ?"Mesh-local rigid heading comparison passed"
                :string.Join("; ",_issues);
        }

        internal static Result Compare(PackageSceneAudit reference,PackageSceneAudit candidate,
            double tolerance)
        {
            if(reference==null) throw new ArgumentNullException(nameof(reference));
            if(candidate==null) throw new ArgumentNullException(nameof(candidate));
            if(!double.IsFinite(tolerance)||tolerance<0||tolerance>.001)
                throw new ArgumentOutOfRangeException(nameof(tolerance));
            var result=new Result();
            if(!FinitePose(reference.Pose)||!FinitePose(candidate.Pose))
            {
                result.Fail("A heading has no finite bounded authoritative package pose");
                return result;
            }
            if(reference.Meshes.Count==0||candidate.Meshes.Count==0)
                result.Fail("A heading has no actual meshes");
            if(reference.Meshes.Count!=candidate.Meshes.Count)
                result.Fail("Actual mesh inventory changed");
            if(reference.Owner!=candidate.Owner)
                result.Fail("Package owner changed");
            int count=Math.Min(reference.Meshes.Count,candidate.Meshes.Count);
            for(int index=0;index<count;index++)
                CompareMesh(reference.Meshes[index],reference.Pose,candidate.Meshes[index],candidate.Pose,
                    tolerance,index,result);
            if(reference.TerminalCentres.Count!=candidate.TerminalCentres.Count)
                result.Fail("Named terminal inventory changed");
            foreach(var terminal in reference.TerminalCentres)
            {
                if(!candidate.TerminalCentres.TryGetValue(terminal.Key,out var point))
                {
                    result.Fail("Missing original terminal "+terminal.Key);
                    continue;
                }
                double distance=(Local(terminal.Value,reference.Pose)-Local(point,candidate.Pose)).Length;
                if(!double.IsFinite(distance)||distance>1e-8)
                    result.Fail("Named terminal moved in package coordinates: "+terminal.Key);
            }
            return result;
        }

        private static void CompareMesh(PackageMeshAudit a,Placement poseA,PackageMeshAudit b,Placement poseB,
            double tolerance,int index,Result result)
        {
            string prefix="Mesh "+index+": ";
            result.ComparedMeshes++;
            if(a.Owner!=b.Owner||a.Pin!=b.Pin||a.SelectionToken!=b.SelectionToken)
                result.Fail(prefix+"selection ownership or original pin identity changed");
            if(a.Pickable!=b.Pickable||!b.Pickable)
                result.Fail(prefix+"selection binding lost");
            if(a.FrontFinish!=b.FrontFinish||a.BackFinish!=b.BackFinish)
                result.Fail(prefix+"front/back exterior finish changed");
            if(!a.TextureCoordinates.SequenceEqual(b.TextureCoordinates))
                result.Fail(prefix+"label or artwork texture mapping changed");
            if(!a.HasMaterial||!b.HasMaterial)
                result.Fail(prefix+"visible finish missing");
            if(a.WorldPositions.Count!=b.WorldPositions.Count)
                result.Fail(prefix+"vertex inventory changed");
            if(!a.TriangleIndices.SequenceEqual(b.TriangleIndices))
                result.Fail(prefix+"triangle topology changed");
            if(!Valid(a)||!Valid(b))
            {
                result.Fail(prefix+"invalid, nonfinite or empty indexed geometry");
                return;
            }
            var pointsA=a.WorldPositions.Select(p=>Local(p,poseA)).ToArray();
            var pointsB=b.WorldPositions.Select(p=>Local(p,poseB)).ToArray();
            result.ComparedVertices+=Math.Min(pointsA.Length,pointsB.Length);
            // Fast correspondence catches all exactly pose-transformed CAD
            // meshes. Some native spheres/tubes tessellate rings in world
            // axes, so a changed vertex order needs a bounded geometric check.
            bool corresponding=pointsA.Length==pointsB.Length;
            double pairedMaximum=0;
            for(int vertex=0;corresponding&&vertex<pointsA.Length;vertex++)
            {
                double error=(pointsA[vertex]-pointsB[vertex]).Length;
                pairedMaximum=Math.Max(pairedMaximum,error);
                if(error>tolerance) corresponding=false;
            }
            if(corresponding)
            {
                result.MaximumPointError=Math.Max(result.MaximumPointError,pairedMaximum);
                return;
            }
            // Both directions are necessary: one-way containment would pass
            // a shrunken feature, duplicate vertices or missing polarity detail.
            double forward=MaximumNearestDistance(pointsA,pointsB,b.TriangleIndices,tolerance);
            double reverse=MaximumNearestDistance(pointsB,pointsA,a.TriangleIndices,tolerance);
            double maximum=Math.Max(forward,reverse);
            result.MaximumPointError=Math.Max(result.MaximumPointError,maximum);
            if(maximum>tolerance)
                result.Fail(prefix+"exterior feature did not follow package heading; local error "+
                    maximum.ToString("G6",System.Globalization.CultureInfo.InvariantCulture)+" m");
        }

        private static bool FinitePose(Placement pose)
            =>double.IsFinite(pose.X)&&double.IsFinite(pose.Y)&&double.IsFinite(pose.Z)
                &&double.IsFinite(pose.RotationRadians)&&Math.Abs(pose.X)<=1
                &&Math.Abs(pose.Y)<=1&&Math.Abs(pose.Z)<=1;

        private static bool Valid(PackageMeshAudit mesh)
        {
            if(mesh.WorldPositions.Count<3||mesh.TriangleIndices.Count<3||mesh.TriangleIndices.Count%3!=0)
                return false;
            foreach(var p in mesh.WorldPositions)
                if(!double.IsFinite(p.X)||!double.IsFinite(p.Y)||!double.IsFinite(p.Z)
                    ||Math.Abs(p.X)>2||Math.Abs(p.Y)>2||Math.Abs(p.Z)>2) return false;
            foreach(int index in mesh.TriangleIndices)
                if(index<0||index>=mesh.WorldPositions.Count) return false;
            return true;
        }

        private static double MaximumNearestDistance(Point3D[] from,Point3D[] to,
            IReadOnlyList<int> triangles,double tolerance)
        {
            var surface=new PackageTriangleSurface(to,triangles);
            double maximum=0;
            foreach(var point in from)
            {
                double distance=surface.Distance(point,tolerance);
                maximum=Math.Max(maximum,distance);
                if(maximum>tolerance) return maximum;
            }
            return maximum;
        }

        private static Point3D Local(Point3D point,Placement pose)
        {
            double x=point.X-pose.X,y=point.Y-pose.Y;
            double c=Math.Cos(pose.RotationRadians),s=Math.Sin(pose.RotationRadians);
            return new Point3D(x*c+y*s,-x*s+y*c,point.Z-pose.Z);
        }
    }
}
