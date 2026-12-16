using System;
using System.Linq;
using System.Windows.Media;
using System.Windows.Media.Media3D;
using Enf.OcsFFT.App.Lab;
using Enf.OcsFFT.Core;
using Enf.OcsFFT.Core.Lab.Domain;

namespace Enf.OcsFFT.App
{
    /// <summary>Adversarial fixtures for the evidence comparator itself.</summary>
    internal static class PackageHeadingComparisonTests
    {
        private static readonly ComponentInstanceId Owner=new ComponentInstanceId("heading.fixture");
        internal static void Run()
        {
            AllHeadings();
            StationaryDetail();
            SymmetricBoundsAreInsufficient();
            ReorderedVertices();
            MissingMesh();
            LostSelection();
            SwappedPins();
            MissingMaterial();
            NonfiniteGeometry();
            InvalidIndices();
            ChangedTopology();
            ShrunkDetail();
            EmptyEvidence();
            ToleranceGuards();
            NegativeCoordinates();
            InvalidAuthoritativePose();
        }
        private static Point3D[] Triangle()=>new[]{new Point3D(-.003,-.002,.001),
            new Point3D(.004,-.002,.001),new Point3D(.001,.005,.003)};
        private static Placement Pose(double heading)=>new Placement(.08,-.06,.02,heading);
        private static PackageMeshAudit Mesh(Point3D[] local,Placement pose,string pin=null,
            bool selectable=true,bool material=true,int[] indices=null)
        {
            var geometry=new MeshGeometry3D();
            double c=Math.Cos(pose.RotationRadians),s=Math.Sin(pose.RotationRadians);
            foreach(var point in local)
                geometry.Positions.Add(new Point3D(pose.X+point.X*c-point.Y*s,
                    pose.Y+point.X*s+point.Y*c,pose.Z+point.Z));
            foreach(int index in indices??new[]{0,1,2}) geometry.TriangleIndices.Add(index);
            var shape=new GeometryModel3D {Geometry=geometry};
            if(material) shape.Material=new DiffuseMaterial(Brushes.Silver);
            return new PackageMeshAudit(shape,Matrix3D.Identity,Owner,
                pin==null?default(PinId):PinId.Of(Owner,pin),selectable);
        }
        private static PackageSceneAudit Scene(Placement pose,params PackageMeshAudit[] meshes)
            =>new PackageSceneAudit(new Model3DGroup(),meshes,Owner,pose);
        private static PackageHeadingComparison.Result Compare(PackageSceneAudit a,PackageSceneAudit b,double tolerance=1e-8)
            =>PackageHeadingComparison.Compare(a,b,tolerance);
        private static void AllHeadings()
        {
            var points=Triangle();
            var first=Pose(0);
            var baseline=Scene(first,Mesh(points,first));
            for(int step=-8;step<=8;step++)
            {
                var pose=Pose(step*Math.PI/4);
                var result=Compare(baseline,Scene(pose,Mesh(points,pose)));
                Check(result.Passed,"rigid asymmetric triangle at heading "+step+": "+result);
                Check(result.ComparedMeshes==1&&result.ComparedVertices==3,"comparison reports actual workload");
                Check(result.MaximumPointError<1e-10,"rigid transform has negligible local point error");
            }
        }
        private static void StationaryDetail()
        {
            var first=Pose(0);var next=Pose(Math.PI/4);
            var baseline=Scene(first,Mesh(Triangle(),first));
            Check(!Compare(baseline,Scene(next,Mesh(Triangle(),first))).Passed,
                "stationary stripe inside rotating package is detected");
        }
        private static void SymmetricBoundsAreInsufficient()
        {
            var pose=Pose(0);
            var square=new[]{new Point3D(-.01,-.01,0),new Point3D(.01,-.01,0),
                new Point3D(.01,.01,.002),new Point3D(-.01,.01,.002)};
            var detail=Triangle();
            var moved=detail.Select(p=>new Point3D(p.X+.001,p.Y,p.Z)).ToArray();
            var a=Scene(pose,Mesh(square,pose,indices:new[]{0,1,2,0,2,3}),Mesh(detail,pose));
            var b=Scene(pose,Mesh(square,pose,indices:new[]{0,1,2,0,2,3}),Mesh(moved,pose));
            Check(a.Bounds==b.Bounds,"fixture keeps aggregate package bounds exactly equal");
            Check(!Compare(a,b).Passed,"equal total bounds cannot conceal moved exterior detail");
        }
        private static void ReorderedVertices()
        {
            var pose=Pose(0);var points=Triangle();
            var reverse=points.Reverse().ToArray();
            Check(Compare(Scene(pose,Mesh(points,pose)),Scene(pose,Mesh(reverse,pose))).Passed,
                "geometric fallback tolerates reordered identical local vertices");
        }
        private static void MissingMesh()
        {
            var p=Pose(0);var mesh=Mesh(Triangle(),p);
            Check(!Compare(Scene(p,mesh,mesh),Scene(p,mesh)).Passed,"dropped exterior mesh cannot pass");
        }
        private static void LostSelection()
        {
            var p=Pose(0);
            Check(!Compare(Scene(p,Mesh(Triangle(),p)),Scene(p,Mesh(Triangle(),p,selectable:false))).Passed,
                "same visible mesh without production selection binding fails");
        }
        private static void SwappedPins()
        {
            var p=Pose(0);
            Check(!Compare(Scene(p,Mesh(Triangle(),p,"anode")),Scene(p,Mesh(Triangle(),p,"cathode"))).Passed,
                "identical terminal geometry cannot conceal polarity identity swap");
        }
        private static void MissingMaterial()
        {
            var p=Pose(0);
            Check(!Compare(Scene(p,Mesh(Triangle(),p)),Scene(p,Mesh(Triangle(),p,material:false))).Passed,
                "finish missing at candidate heading fails");
        }
        private static void NonfiniteGeometry()
        {
            var p=Pose(0);var points=Triangle();
            points[1]=new Point3D(double.NaN,0,0);
            Check(!Compare(Scene(p,Mesh(Triangle(),p)),Scene(p,Mesh(points,p))).Passed,
                "nonfinite actual vertex is rejected before spatial hashing");
        }
        private static void InvalidIndices()
        {
            var p=Pose(0);
            Check(!Compare(Scene(p,Mesh(Triangle(),p)),Scene(p,Mesh(Triangle(),p,indices:new[]{0,1,8}))).Passed,
                "out-of-range triangle index is rejected");
            Check(!Compare(Scene(p,Mesh(Triangle(),p)),Scene(p,Mesh(Triangle(),p,indices:new[]{0,1}))).Passed,
                "incomplete triangle cannot be silently ignored");
        }
        private static void ChangedTopology()
        {
            var p=Pose(0);
            Check(!Compare(Scene(p,Mesh(Triangle(),p)),Scene(p,Mesh(Triangle(),p,indices:new[]{0,2,1}))).Passed,
                "reversed face winding is not a harmless pose change");
        }
        private static void ShrunkDetail()
        {
            var p=Pose(0);var points=Triangle();
            var shrunk=points.Select(point=>new Point3D(point.X*.5,point.Y*.5,point.Z*.5)).ToArray();
            Check(!Compare(Scene(p,Mesh(points,p)),Scene(p,Mesh(shrunk,p))).Passed,
                "bidirectional distance refuses shrunken detail");
        }
        private static void EmptyEvidence()
        {
            var p=Pose(0);
            Check(!Compare(Scene(p),Scene(p)).Passed,"two empty inventories are not heading evidence");
        }
        private static void ToleranceGuards()
        {
            var p=Pose(0);var scene=Scene(p,Mesh(Triangle(),p));
            foreach(double tolerance in new[]{-1.0,double.NaN,double.PositiveInfinity,.01})
            {
                bool rejected=false;
                try { Compare(scene,scene,tolerance); }
                catch(ArgumentOutOfRangeException) { rejected=true; }
                Check(rejected,"invalid or overpermissive comparator tolerance rejected");
            }
            Check(Compare(scene,scene,0).Passed,"zero tolerance accepts truly identical geometry");
        }
        private static void InvalidAuthoritativePose()
        {
            var pose=Pose(0);var mesh=Mesh(Triangle(),pose);
            var valid=Scene(pose,mesh);
            foreach(var broken in new[]{new Placement {X=double.NaN},
                new Placement {Y=double.PositiveInfinity},new Placement {RotationRadians=double.NaN},
                new Placement(100,0,0,0)})
                Check(!Compare(valid,Scene(broken,mesh)).Passed,
                    "valid world vertices cannot conceal a nonfinite or unbounded authoritative pose");
        }
        private static void NegativeCoordinates()
        {
            var p=Pose(0);var points=Triangle();
            var shifted=points.Select(point=>new Point3D(point.X-2e-7,point.Y-2e-7,point.Z)).Reverse().ToArray();
            Check(Compare(Scene(p,Mesh(points,p)),Scene(p,Mesh(shifted,p)),1e-6).Passed,
                "surface search remains accurate in negative local coordinates");
        }
        private static void Check(bool condition,string text)
            =>SelfTestHost.Check(condition,"heading comparator: "+text);
    }
}
