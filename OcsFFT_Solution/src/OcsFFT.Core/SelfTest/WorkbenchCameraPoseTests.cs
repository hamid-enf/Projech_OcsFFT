using System;
using Enf.OcsFFT.Core.Lab.Domain;
using static Enf.OcsFFT.Core.CarrierBoundaryFixture;

namespace Enf.OcsFFT.Core
{
    internal static class WorkbenchCameraPoseTests
    {
        public static void Run()
        {
            FrameGeometry();
            Translation();
            DistanceBounds();
            PitchBounds();
            YawPeriodicity();
            TopUpVector();
            ZoomPreservesTarget();
            ZoomSaturates();
            OrbitPreservesDistance();
            OrbitSaturates();
            RetargetPreservesAngles();
            IndependentBookmarks();
            InvalidInput();
            ExtremeFiniteAngles();
            RepeatedRoundTrip();
            CardinalYawDirections();
            OppositeOrbitRestoresBookmark();
        }

        private static WorkbenchCameraPose Pose()
        {
            return new WorkbenchCameraPose(new WorkbenchCameraPoint(.1, -.2, .03), .7, -55, 34);
        }

        private static void FrameGeometry()
        {
            foreach(double yaw in new[] {-180.0, -90, -12, 0, 45, 90, 179})
                foreach(double pitch in new[] {5.0, 34, 84, 88.5})
                {
                    var pose = new WorkbenchCameraPose(new WorkbenchCameraPoint(0, 0, 0), .7, yaw, pitch);
                    double length = Math.Sqrt(pose.Look.X * pose.Look.X + pose.Look.Y * pose.Look.Y + pose.Look.Z * pose.Look.Z);
                    Near(length, .7, "camera look vector length is viewing distance");
                    Near(pose.Eye.X + pose.Look.X, pose.Target.X, "camera eye plus look reaches target x");
                    Near(pose.Eye.Y + pose.Look.Y, pose.Target.Y, "camera eye plus look reaches target y");
                    Near(pose.Eye.Z + pose.Look.Z, pose.Target.Z, "camera eye plus look reaches target z");
                    Check(pose.Eye.Z > pose.Target.Z, "camera pitch constraints keep camera above workbench target");
                }
        }

        private static void Translation()
        {
            var zero = new WorkbenchCameraPose(new WorkbenchCameraPoint(0, 0, 0), .7, -55, 34);
            var moved = Pose();
            Near(moved.Eye.X - zero.Eye.X, .1, "camera pan translates eye x");
            Near(moved.Eye.Y - zero.Eye.Y, -.2, "camera pan translates eye y");
            Near(moved.Eye.Z - zero.Eye.Z, .03, "camera pan translates eye z");
            Near(moved.Look.X, zero.Look.X, "camera pan retains viewing x direction");
            Near(moved.Look.Y, zero.Look.Y, "camera pan retains viewing y direction");
            Near(moved.Look.Z, zero.Look.Z, "camera pan retains viewing z direction");
        }

        private static void DistanceBounds()
        {
            var target = new WorkbenchCameraPoint(0, 0, 0);
            foreach(double value in new[] {-1e100, -1.0, 0, .001})
                Check(new WorkbenchCameraPose(target, value, 0, 30).Distance == WorkbenchCameraPose.MinimumDistance, "camera minimum distance protects near-plane interaction");
            foreach(double value in new[] {WorkbenchCameraPose.MaximumDistance + .1, 1e100, double.MaxValue})
                Check(new WorkbenchCameraPose(target, value, 0, 30).Distance == WorkbenchCameraPose.MaximumDistance, "camera maximum distance remains bounded");
            Near(new WorkbenchCameraPose(target, .8, 0, 30).Distance, .8, "camera interior distance unchanged");
        }

        private static void PitchBounds()
        {
            var target = new WorkbenchCameraPoint(0, 0, 0);
            Check(new WorkbenchCameraPose(target, .5, 0, -100).PitchDegrees == 5, "camera lower pitch bound");
            Check(new WorkbenchCameraPose(target, .5, 0, 100).PitchDegrees == 88.5, "camera upper pitch bound");
            Check(new WorkbenchCameraPose(target, .5, 0, 34).PitchDegrees == 34, "camera interior pitch unchanged");
        }

        private static void YawPeriodicity()
        {
            var target = new WorkbenchCameraPoint(0, 0, 0);
            var a = new WorkbenchCameraPose(target, .6, 17, 34);
            foreach(double yaw in new[] {17.0, 377, -343, 737})
            {
                var b = new WorkbenchCameraPose(target, .6, yaw, 34);
                Near(a.Eye.X, b.Eye.X, "camera full yaw turns preserve eye x");
                Near(a.Eye.Y, b.Eye.Y, "camera full yaw turns preserve eye y");
                Near(a.Eye.Z, b.Eye.Z, "camera full yaw turns preserve eye z");
            }
        }

        private static void TopUpVector()
        {
            var ordinary = Pose();
            var before = new WorkbenchCameraPose(ordinary.Target, ordinary.Distance,
                ordinary.YawDegrees, 83.9);
            var at = new WorkbenchCameraPose(ordinary.Target, ordinary.Distance,
                ordinary.YawDegrees, 84.0);
            var after = new WorkbenchCameraPose(ordinary.Target, ordinary.Distance,
                ordinary.YawDegrees, 84.1);
            var top = new WorkbenchCameraPose(ordinary.Target, ordinary.Distance,
                ordinary.YawDegrees, 88.5);

            foreach (var pose in new[] { ordinary, before, at, after, top })
            {
                double lookLength = Math.Sqrt(pose.Look.X * pose.Look.X
                    + pose.Look.Y * pose.Look.Y + pose.Look.Z * pose.Look.Z);
                double upLength = Math.Sqrt(pose.Up.X * pose.Up.X
                    + pose.Up.Y * pose.Up.Y + pose.Up.Z * pose.Up.Z);
                double dot = pose.Look.X * pose.Up.X
                    + pose.Look.Y * pose.Up.Y + pose.Look.Z * pose.Up.Z;
                double crossX = pose.Look.Y * pose.Up.Z - pose.Look.Z * pose.Up.Y;
                double crossY = pose.Look.Z * pose.Up.X - pose.Look.X * pose.Up.Z;
                double crossZ = pose.Look.X * pose.Up.Y - pose.Look.Y * pose.Up.X;

                Near(upLength, 1.0, "camera up direction remains unit length");
                Near(dot, 0.0, "camera up direction remains perpendicular to look");
                Near(Math.Sqrt(crossX * crossX + crossY * crossY + crossZ * crossZ),
                    lookLength, "camera orientation basis remains non-degenerate");
            }

            double thresholdDelta = Math.Sqrt(
                (before.Up.X - after.Up.X) * (before.Up.X - after.Up.X)
                + (before.Up.Y - after.Up.Y) * (before.Up.Y - after.Up.Y)
                + (before.Up.Z - after.Up.Z) * (before.Up.Z - after.Up.Z));
            Check(thresholdDelta < 0.01,
                "camera up direction changes continuously through the former 84-degree switch");
            Check(top.Up.Z > 0 && top.Up.Z < 0.1,
                "near-top camera approaches horizontal up without a discrete roll switch");
        }

        private static void ZoomPreservesTarget()
        {
            var before = Pose();
            var after = before.Zoom(.5);
            Near(after.Distance, before.Distance * .5, "camera proportional zoom changes radius");
            Near(after.Target.X, before.Target.X, "camera zoom keeps target x");
            Near(after.Target.Y, before.Target.Y, "camera zoom keeps target y");
            Near(after.Target.Z, before.Target.Z, "camera zoom keeps target z");
            Near(after.YawDegrees, before.YawDegrees, "camera zoom keeps yaw");
            Near(after.PitchDegrees, before.PitchDegrees, "camera zoom keeps pitch");
        }

        private static void ZoomSaturates()
        {
            var before = Pose();
            Near(before.Zoom(double.MaxValue).Distance, WorkbenchCameraPose.MaximumDistance, "camera huge zoom-out saturates without overflow");
            Near(before.Zoom(double.Epsilon).Distance, .055, "camera tiny zoom-in saturates without zero distance");
            Near(before.Zoom(1).Distance, before.Distance, "camera unit zoom is identity");
        }

        private static void OrbitPreservesDistance()
        {
            var before = Pose();
            var after = before.Orbit(12, -3);
            Near(after.YawDegrees, before.YawDegrees + 12, "camera orbit applies yaw delta");
            Near(after.PitchDegrees, before.PitchDegrees - 3, "camera orbit applies pitch delta");
            Near(after.Distance, before.Distance, "camera orbit does not zoom");
            Near(after.Target.X, before.Target.X, "camera orbit does not pan x");
            Near(after.Target.Y, before.Target.Y, "camera orbit does not pan y");
            Near(after.Target.Z, before.Target.Z, "camera orbit does not pan z");
        }

        private static void OrbitSaturates()
        {
            var before = Pose();
            Near(before.Orbit(0, double.MaxValue).PitchDegrees, 88.5, "camera enormous upward orbit saturates");
            Near(before.Orbit(0, -double.MaxValue).PitchDegrees, 5, "camera enormous downward orbit saturates");
            Check(double.IsFinite(before.Orbit(double.MaxValue, 0).Eye.X), "camera enormous finite yaw orbit remains represented");
        }

        private static void RetargetPreservesAngles()
        {
            var before = Pose();
            var after = before.Retarget(new WorkbenchCameraPoint(.3, .4, .1));
            Near(after.Target.X, .3, "camera retarget adopts explicit x");
            Near(after.Target.Y, .4, "camera retarget adopts explicit y");
            Near(after.Target.Z, .1, "camera retarget adopts explicit z");
            Near(after.Distance, before.Distance, "camera retarget preserves zoom");
            Near(after.YawDegrees, before.YawDegrees, "camera retarget preserves orbit yaw");
            Near(after.PitchDegrees, before.PitchDegrees, "camera retarget preserves orbit pitch");
        }

        private static void IndependentBookmarks()
        {
            var before = Pose();
            var after = before.Zoom(.5).Orbit(12, 5);
            Near(before.Distance, .7, "camera bookmark is immutable across zoom");
            Near(before.YawDegrees, -55, "camera bookmark is immutable across orbit");
            Check(after.Distance != before.Distance, "camera edited bookmark is independent");
        }

        private static void InvalidInput()
        {
            var target = new WorkbenchCameraPoint(0, 0, 0);
            foreach(double invalid in new[] {double.NaN, double.PositiveInfinity, double.NegativeInfinity})
            {
                SelfTestHost.CheckThrows<ArgumentOutOfRangeException>(() => new WorkbenchCameraPoint(invalid, 0, 0), "camera nonfinite target x rejected");
                SelfTestHost.CheckThrows<ArgumentOutOfRangeException>(() => new WorkbenchCameraPoint(0, invalid, 0), "camera nonfinite target y rejected");
                SelfTestHost.CheckThrows<ArgumentOutOfRangeException>(() => new WorkbenchCameraPoint(0, 0, invalid), "camera nonfinite target z rejected");
                SelfTestHost.CheckThrows<ArgumentOutOfRangeException>(() => new WorkbenchCameraPose(target, invalid, 0, 30), "camera nonfinite distance rejected");
                SelfTestHost.CheckThrows<ArgumentOutOfRangeException>(() => new WorkbenchCameraPose(target, .5, invalid, 30), "camera nonfinite yaw rejected");
                SelfTestHost.CheckThrows<ArgumentOutOfRangeException>(() => new WorkbenchCameraPose(target, .5, 0, invalid), "camera nonfinite pitch rejected");
                SelfTestHost.CheckThrows<ArgumentOutOfRangeException>(() => Pose().Zoom(invalid), "camera nonfinite zoom rejected");
                SelfTestHost.CheckThrows<ArgumentOutOfRangeException>(() => Pose().Orbit(invalid, 0), "camera nonfinite yaw increment rejected");
                SelfTestHost.CheckThrows<ArgumentOutOfRangeException>(() => Pose().Orbit(0, invalid), "camera nonfinite pitch increment rejected");
            }
            SelfTestHost.CheckThrows<ArgumentOutOfRangeException>(() => Pose().Zoom(0), "camera zero zoom factor rejected");
            SelfTestHost.CheckThrows<ArgumentOutOfRangeException>(() => Pose().Zoom(-1), "camera negative zoom factor rejected");
        }

        private static void ExtremeFiniteAngles()
        {
            var pose = new WorkbenchCameraPose(new WorkbenchCameraPoint(0, 0, 0), .7, double.MaxValue, 34);
            Check(double.IsFinite(pose.Eye.X) && double.IsFinite(pose.Eye.Y), "camera reduces huge yaw before radian conversion");
            Check(Math.Abs(pose.YawDegrees) < 360, "camera normalized yaw is bounded");
            Near(Math.Sqrt(pose.Look.X * pose.Look.X + pose.Look.Y * pose.Look.Y + pose.Look.Z * pose.Look.Z), .7, "huge finite yaw preserves camera radius");
        }

        private static void RepeatedRoundTrip()
        {
            var original = Pose();
            var current = original;
            for(int i = 0; i < 100; i++)
                current = new WorkbenchCameraPose(current.Target, current.Distance, current.YawDegrees, current.PitchDegrees);
            Near(current.Target.X, original.Target.X, "camera bookmark replay retains target x");
            Near(current.Target.Y, original.Target.Y, "camera bookmark replay retains target y");
            Near(current.Target.Z, original.Target.Z, "camera bookmark replay retains target z");
            Near(current.Distance, original.Distance, "camera bookmark replay does not accumulate zoom drift");
            Near(current.Eye.X, original.Eye.X, "camera bookmark replay retains eye x");
            Near(current.Eye.Y, original.Eye.Y, "camera bookmark replay retains eye y");
            Near(current.Eye.Z, original.Eye.Z, "camera bookmark replay retains eye z");
        }
        private static void CardinalYawDirections()
        {
            var target = new WorkbenchCameraPoint(0, 0, 0);
            var east = new WorkbenchCameraPose(target, .7, 0, 30);
            var north = new WorkbenchCameraPose(target, .7, 90, 30);
            var west = new WorkbenchCameraPose(target, .7, 180, 30);
            var south = new WorkbenchCameraPose(target, .7, -90, 30);
            Check(east.Eye.X > 0 && east.Look.X < 0, "east camera looks back toward origin");
            Check(north.Eye.Y > 0 && north.Look.Y < 0, "north camera looks back toward origin");
            Check(west.Eye.X < 0 && west.Look.X > 0, "west camera looks back toward origin");
            Check(south.Eye.Y < 0 && south.Look.Y > 0, "south camera looks back toward origin");
            Near(east.Eye.Y, 0, "east cardinal camera has no lateral y drift");
            Near(north.Eye.X, 0, "north cardinal camera has no lateral x drift");
            Near(west.Eye.Y, 0, "west cardinal camera has no lateral y drift");
            Near(south.Eye.X, 0, "south cardinal camera has no lateral x drift");
            Near(east.Eye.Z, .35, "cardinal camera respects explicit pitch");
            Near(north.Eye.Z, east.Eye.Z, "yaw quarter turn does not raise camera");
            Near(west.Eye.Z, east.Eye.Z, "yaw half turn does not raise camera");
            Near(south.Eye.Z, east.Eye.Z, "yaw reverse quarter turn does not raise camera");
        }

        private static void OppositeOrbitRestoresBookmark()
        {
            var original = Pose();
            var restored = original.Orbit(12, 5).Orbit(-12, -5);
            Near(restored.Target.X, original.Target.X, "inverse orbit restores target x");
            Near(restored.Target.Y, original.Target.Y, "inverse orbit restores target y");
            Near(restored.Target.Z, original.Target.Z, "inverse orbit restores target z");
            Near(restored.Distance, original.Distance, "inverse orbit restores radius");
            Near(restored.YawDegrees, original.YawDegrees, "inverse orbit restores yaw");
            Near(restored.PitchDegrees, original.PitchDegrees, "inverse orbit restores pitch");
            Near(restored.Eye.X, original.Eye.X, "inverse orbit restores eye x");
            Near(restored.Eye.Y, original.Eye.Y, "inverse orbit restores eye y");
            Near(restored.Eye.Z, original.Eye.Z, "inverse orbit restores eye z");
            Near(restored.Look.X, original.Look.X, "inverse orbit restores look direction x");
            Near(restored.Look.Y, original.Look.Y, "inverse orbit restores look direction y");
            Near(restored.Look.Z, original.Look.Z, "inverse orbit restores look direction z");
            Near(restored.Up.Y, original.Up.Y, "inverse orbit restores up-vector y");
            Near(restored.Up.Z, original.Up.Z, "inverse orbit restores up-vector z");
            var retargeted = original.Retarget(new WorkbenchCameraPoint(.2, .3, .1));
            var returned = retargeted.Retarget(original.Target);
            Near(returned.Eye.X, original.Eye.X, "retarget round trip restores eye x without fit");
            Near(returned.Eye.Y, original.Eye.Y, "retarget round trip restores eye y without fit");
            Near(returned.Eye.Z, original.Eye.Z, "retarget round trip restores eye z without fit");
            Near(returned.Distance, original.Distance, "retarget round trip preserves original zoom");
            Near(returned.YawDegrees, original.YawDegrees, "retarget round trip preserves original yaw");
            Near(returned.PitchDegrees, original.PitchDegrees, "retarget round trip preserves original pitch");
        }
    }
}
