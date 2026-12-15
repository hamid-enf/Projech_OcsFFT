using System;
using Enf.OcsFFT.Core.Lab.Domain;
using Enf.OcsFFT.Core.Lab.Editing;
using static Enf.OcsFFT.Core.CarrierBoundaryFixture;
using static Enf.OcsFFT.Core.MountMotionFixture;

namespace Enf.OcsFFT.Core
{
    internal static class MountSearchLimitTests
    {
        public static void Run()
        {
            DistanceZero();
            DistanceMaximum();
            DistanceRefusals();
            AngleZero();
            AngleMaximum();
            AngleRefusals();
            PlanarBoundary();
            OutsidePlanar();
            HeightIgnored();
            AngleBoundary();
            OutsideAngle();
            NoHalfTurn();
            WrappedEquivalent();
            PointerPitch();
            PointerNull();
            DiscoveryBounds();
            BodyPolicy();
            InvalidPrevious();
            InvalidCandidate();
            ImmutableSettings();
        }
        private static void DistanceZero()
        {
            var limits=new PhysicalMountSearchLimits(0,0);
            Check(limits.MaximumPlanarSnap==0,"zero planar snap is expressible for exact movement");
            Check(limits.Accepts(new Placement(),new Placement()),"zero-limit identical pose accepted");
        }
        private static void DistanceMaximum()
        {
            var limits=new PhysicalMountSearchLimits(1,0);
            Check(limits.MaximumPlanarSnap==1,"discovery can span full represented workspace diagonal axis");
            Check(limits.Accepts(new Placement(-.5,0,0,0),new Placement(.5,0,0,0)),"explicit maximum planar displacement accepted");
        }
        private static void DistanceRefusals()
        {
            Reject(()=>new PhysicalMountSearchLimits(-.001,0),"negative snap distance");
            Reject(()=>new PhysicalMountSearchLimits(1.0001,0),"snap distance beyond support");
            Reject(()=>new PhysicalMountSearchLimits(double.NaN,0),"NaN snap distance");
            Reject(()=>new PhysicalMountSearchLimits(double.PositiveInfinity,0),"infinite snap distance");
        }
        private static void AngleZero()
        {
            var limits=new PhysicalMountSearchLimits(.01,0);
            Check(limits.MaximumAngleChange==0,"exact orientation limit retained");
            Check(limits.Accepts(new Placement(),new Placement(.001,0,0,0)),"same orientation within planar bound accepted");
        }
        private static void AngleMaximum()
        {
            var limits=new PhysicalMountSearchLimits(.01,Math.PI);
            Check(limits.Accepts(new Placement(),new Placement(0,0,0,Math.PI)),"explicit discovery may inspect opposite orientation");
        }
        private static void AngleRefusals()
        {
            Reject(()=>new PhysicalMountSearchLimits(.01,-.001),"negative angle change");
            Reject(()=>new PhysicalMountSearchLimits(.01,Math.PI+.001),"angle bound beyond shortest-turn support");
            Reject(()=>new PhysicalMountSearchLimits(.01,double.NaN),"NaN angle bound");
            Reject(()=>new PhysicalMountSearchLimits(.01,double.NegativeInfinity),"infinite angle bound");
        }
        private static void PlanarBoundary()
        {
            var limits=new PhysicalMountSearchLimits(.005,0);
            Check(limits.Accepts(new Placement(),new Placement(.003,.004,0,0)),"3-4-5 planar boundary accepted");
            Check(limits.Accepts(new Placement(.003,.004,0,0),new Placement()),"planar acceptance symmetric");
        }
        private static void OutsidePlanar()
        {
            var limits=new PhysicalMountSearchLimits(.005,0);
            Check(!limits.Accepts(new Placement(),new Placement(.003,.0041,0,0)),"outside snap circle rejected before candidate cap");
        }
        private static void HeightIgnored()
        {
            var limits=new PhysicalMountSearchLimits(0,0);
            Check(limits.Accepts(new Placement(0,0,.1,0),new Placement(0,0,.005,0)),"deliberate header insertion-height adjustment not mistaken for lateral teleport");
        }
        private static void AngleBoundary()
        {
            var limits=new PhysicalMountSearchLimits(.01,.2);
            Check(limits.Accepts(new Placement(),new Placement(0,0,0,.2)),"positive orientation boundary accepted");
            Check(limits.Accepts(new Placement(),new Placement(0,0,0,-.2)),"negative orientation boundary accepted");
        }
        private static void OutsideAngle()
        {
            var limits=new PhysicalMountSearchLimits(.01,.2);
            Check(!limits.Accepts(new Placement(),new Placement(0,0,0,.201)),"candidate outside orientation bound rejected");
        }
        private static void NoHalfTurn()
        {
            var source=Free();
            var limits=PhysicalMountSearchLimits.Pointer(Board(source));
            Check(!limits.Accepts(new Placement(),new Placement(0,0,0,Math.PI)),"pointer snap cannot flip carrier pin numbering by a hidden half-turn");
            Check(!limits.Accepts(new Placement(),new Placement(0,0,0,Math.PI*.5)),"pointer snap cannot silently quarter-turn body");
        }
        private static void WrappedEquivalent()
        {
            var limits=new PhysicalMountSearchLimits(0,0);
            Check(limits.Accepts(new Placement(0,0,0,2*Math.PI),new Placement()),"equivalent wrapped orientation accepted");
            Check(limits.Accepts(new Placement(0,0,0,-2*Math.PI),new Placement()),"negative wrapped orientation accepted");
        }
        private static void PointerPitch()
        {
            var source=Free();
            var board=Board(source);
            var limits=PhysicalMountSearchLimits.Pointer(board);
            Near(limits.MaximumPlanarSnap,.8*board.Definition.PitchM,"pointer snap bound derived from actual board pitch");
            Check(limits.CheckRetainedBodies,"pointer candidates check retained bodies before truncation");
        }
        private static void PointerNull()
        {
            Reject(()=>PhysicalMountSearchLimits.Pointer(null),"pointer policy cannot infer board pitch");
        }
        private static void DiscoveryBounds()
        {
            var limits=PhysicalMountSearchLimits.Discovery;
            Check(limits.MaximumPlanarSnap==1,"explicit discovery has broad represented planar range");
            Check(limits.MaximumAngleChange==Math.PI,"explicit discovery permits all unique planar orientations");
            Check(limits.Scope.Contains("before result truncation"),"report states that filtering precedes cap");
        }
        private static void BodyPolicy()
        {
            var uncheckedLimits=new PhysicalMountSearchLimits(.01,.1,false);
            Check(!uncheckedLimits.CheckRetainedBodies,"explicit geometry-only search policy retained");
            Check(new PhysicalMountSearchLimits(.01,.1).CheckRetainedBodies,"body checking enabled by default");
        }
        private static void InvalidPrevious()
        {
            var pose=new Placement();
            pose.Z=double.NaN;
            Reject(()=>PhysicalMountSearchLimits.Discovery.Accepts(pose,new Placement()),"mutated previous pose rejected");
        }
        private static void InvalidCandidate()
        {
            var pose=new Placement();
            pose.X=double.PositiveInfinity;
            Reject(()=>PhysicalMountSearchLimits.Discovery.Accepts(new Placement(),pose),"mutated candidate pose rejected");
        }
        private static void ImmutableSettings()
        {
            var first=new PhysicalMountSearchLimits(.001,.01,false);
            var second=new PhysicalMountSearchLimits(.002,.02,true);
            Check(first.MaximumPlanarSnap==.001&&first.MaximumAngleChange==.01&&!first.CheckRetainedBodies,"another policy cannot mutate original limits");
            Check(second.MaximumPlanarSnap==.002&&second.MaximumAngleChange==.02&&second.CheckRetainedBodies,"independent policy retains its own limits");
        }
    }
}
