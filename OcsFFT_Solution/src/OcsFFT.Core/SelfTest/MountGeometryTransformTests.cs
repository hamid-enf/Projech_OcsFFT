using System;
using Enf.OcsFFT.Core.Lab.Domain;
using Enf.OcsFFT.Core.Lab.Editing;
using static Enf.OcsFFT.Core.CarrierBoundaryFixture;

namespace Enf.OcsFFT.Core
{
    internal static class MountGeometryTransformTests
    {
        public static void Run()
        {
            Identity();
            Translation();
            QuarterTurn();
            HalfTurn();
            InverseQuarter();
            RoundTrip();
            WorldOrigin();
            NegativePose();
            RotationDoesNotScale();
            AngleWrap();
            NegativeWrap();
            AngleRefusals();
            PlanarOnly();
            PlanarSymmetry();
            SmallDistance();
            DistanceOverflow();
            MutatedNanPose();
            MutatedInfinitePose();
            ConstructorBoundary();
            FullTurn();
            LargeAngleConsistency();
        }
        private static void Point(IsolatedPackagePoint actual,double x,double y,double z,string detail)
        {
            Near(actual.X,x,detail+" x");
            Near(actual.Y,y,detail+" y");
            Near(actual.Z,z,detail+" z");
        }
        private static void Identity()
        {
            var point=new IsolatedPackagePoint(.001,-.002,.003);
            Point(PhysicalMountGeometry.ToWorld(new Placement(),point),.001,-.002,.003,"identity transform");
            Point(PhysicalMountGeometry.ToLocal(new Placement(),point),.001,-.002,.003,"identity inverse");
        }
        private static void Translation()
        {
            var pose=new Placement(.1,.2,.03,0);
            var point=new IsolatedPackagePoint(.001,.002,-.006);
            Point(PhysicalMountGeometry.ToWorld(pose,point),.101,.202,.024,"translated header");
            Point(PhysicalMountGeometry.ToLocal(pose,new IsolatedPackagePoint(.101,.202,.024)),.001,.002,-.006,"inverse translation");
        }
        private static void QuarterTurn()
        {
            var pose=new Placement(.1,.2,.03,Math.PI*.5);
            Point(PhysicalMountGeometry.ToWorld(pose,new IsolatedPackagePoint(.002,.004,-.006)),.096,.202,.024,"positive quarter-turn");
            Point(PhysicalMountGeometry.ToWorld(pose,new IsolatedPackagePoint(-.002,-.004,.006)),.104,.198,.036,"opposite header quarter-turn");
        }
        private static void HalfTurn()
        {
            var pose=new Placement(0,0,.01,Math.PI);
            Point(PhysicalMountGeometry.ToWorld(pose,new IsolatedPackagePoint(.002,.004,-.006)),-.002,-.004,.004,"half-turn maps both rows");
        }
        private static void InverseQuarter()
        {
            var pose=new Placement(.1,.2,.03,-Math.PI*.5);
            Point(PhysicalMountGeometry.ToLocal(pose,new IsolatedPackagePoint(.104,.198,.024)),.002,.004,-.006,"negative quarter inverse");
        }
        private static void RoundTrip()
        {
            var pose=new Placement(.12,-.07,.025,.413);
            var point=new IsolatedPackagePoint(-.017,.003,-.006);
            var world=PhysicalMountGeometry.ToWorld(pose,point);
            Point(PhysicalMountGeometry.ToLocal(pose,world),point.X,point.Y,point.Z,"arbitrary rigid roundtrip");
        }
        private static void WorldOrigin()
        {
            var pose=new Placement(.1,-.2,.03,0);
            Point(PhysicalMountGeometry.ToLocal(pose,new IsolatedPackagePoint(0,0,0)),-.1,.2,-.03,"world origin is not device local origin");
            Point(PhysicalMountGeometry.ToWorld(pose,new IsolatedPackagePoint(0,0,0)),.1,-.2,.03,"device origin follows pose");
        }
        private static void NegativePose()
        {
            var pose=new Placement(-.12,-.08,-.01,0);
            Point(PhysicalMountGeometry.ToWorld(pose,new IsolatedPackagePoint(.02,-.01,.004)),-.1,-.09,-.006,"negative world placement");
        }
        private static void RotationDoesNotScale()
        {
            var pose=new Placement(.1,.1,.02,.74);
            var first=PhysicalMountGeometry.ToWorld(pose,new IsolatedPackagePoint(.003,0,0));
            var second=PhysicalMountGeometry.ToWorld(pose,new IsolatedPackagePoint(-.003,0,0));
            double dx=first.X-second.X;
            double dy=first.Y-second.Y;
            Near(Math.Sqrt(dx*dx+dy*dy),.006,"rigid transform preserves actual lead separation");
            Near(first.Z,second.Z,"planar rotation preserves insertion plane");
        }
        private static void AngleWrap()
        {
            Near(PhysicalMountGeometry.AngleDifference(2*Math.PI+.1,.1),0,"positive full turn normalized");
            Near(PhysicalMountGeometry.AngleDifference(Math.PI+.2,-Math.PI+.2),0,"branch crossing normalized");
        }
        private static void NegativeWrap()
        {
            Near(PhysicalMountGeometry.AngleDifference(-2*Math.PI-.1,-.1),0,"negative full turn normalized");
            Near(PhysicalMountGeometry.AngleDifference(-.2,.1),-.3,"signed shortest rotation retained");
        }
        private static void AngleRefusals()
        {
            Reject(()=>PhysicalMountGeometry.AngleDifference(double.NaN,0),"NaN orientation difference");
            Reject(()=>PhysicalMountGeometry.AngleDifference(0,double.PositiveInfinity),"infinite reference orientation");
            Reject(()=>PhysicalMountGeometry.AngleDifference(double.NegativeInfinity,0),"negative infinite proposed orientation");
        }
        private static void PlanarOnly()
        {
            Near(PhysicalMountGeometry.PlanarDistance(new Placement(0,0,.01,0),new Placement(.003,.004,.08,1)),.005,"planar snap excludes insertion-height and angle adjustment");
        }
        private static void PlanarSymmetry()
        {
            var first=new Placement(.1,.2,.03,0);
            var second=new Placement(.13,.24,.04,1);
            Near(PhysicalMountGeometry.PlanarDistance(first,second),PhysicalMountGeometry.PlanarDistance(second,first),"planar distance symmetric");
            Near(PhysicalMountGeometry.PlanarDistance(first,first),0,"same pose has zero snap distance");
        }
        private static void SmallDistance()
        {
            var first=new Placement(0,0,0,0);
            var second=new Placement(1e-160,1e-160,0,0);
            double value=PhysicalMountGeometry.PlanarDistance(first,second);
            Check(value>0&&double.IsFinite(value),"scaled distance does not underflow tiny finite separation to zero");
        }
        private static void DistanceOverflow()
        {
            var first=new Placement(double.MaxValue,0,0,0);
            var second=new Placement(-double.MaxValue,0,0,0);
            Reject(()=>PhysicalMountGeometry.PlanarDistance(first,second),"unrepresentable separation refused");
        }
        private static void MutatedNanPose()
        {
            var pose=new Placement();
            pose.X=double.NaN;
            Reject(()=>PhysicalMountGeometry.RequirePose(pose),"public mutable pose cannot bypass finite validation");
            Reject(()=>PhysicalMountGeometry.ToWorld(pose,new IsolatedPackagePoint(0,0,0)),"mutated NaN x refused before endpoint transform");
        }
        private static void MutatedInfinitePose()
        {
            var pose=new Placement();
            pose.RotationRadians=double.PositiveInfinity;
            Reject(()=>PhysicalMountGeometry.ToLocal(pose,new IsolatedPackagePoint(0,0,0)),"mutated infinite angle refused before inverse transform");
        }
        private static void ConstructorBoundary()
        {
            Reject(()=>new Placement(0,double.NaN,0,0),"pose constructor rejects NaN y");
            Reject(()=>new Placement(0,0,double.PositiveInfinity,0),"pose constructor rejects infinite z");
        }
        private static void LargeAngleConsistency()
        {
            double angle=double.MaxValue;
            var pose=new Placement(.1,.2,.03,angle);
            var local=new IsolatedPackagePoint(.003,.004,-.006);
            var world=PhysicalMountGeometry.ToWorld(pose,local);
            Near(world.X,.1+.003*Math.Cos(angle)-.004*Math.Sin(angle),"large finite angle uses the same represented trigonometry as endpoint renderer");
            Near(world.Y,.2+.003*Math.Sin(angle)+.004*Math.Cos(angle),"large finite angle cannot acquire a different quotient-reduced orientation");
            Near(PhysicalMountGeometry.AngleDifference(angle,angle),0,"equal large finite orientations have zero difference");
            Check(double.IsFinite(PhysicalMountGeometry.AngleDifference(angle,-angle)),"opposite large finite orientations cannot overflow angle subtraction");
        }
        private static void FullTurn()
        {
            var point=new IsolatedPackagePoint(.01,-.02,.003);
            var pose=new Placement(.1,.2,.03,2*Math.PI);
            Point(PhysicalMountGeometry.ToWorld(pose,point),.11,.18,.033,"full turn preserves header identity");
        }
    }
}
