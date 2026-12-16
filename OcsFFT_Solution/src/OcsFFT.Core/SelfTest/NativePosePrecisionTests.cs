using System;
using Enf.OcsFFT.Core.Lab.Domain;
using Enf.OcsFFT.Core.Lab.Editing;
using static Enf.OcsFFT.Core.CarrierBoundaryFixture;
using static Enf.OcsFFT.Core.WorkbenchCommandFixture;
using static Enf.OcsFFT.Core.NativeReviewFixture;

namespace Enf.OcsFFT.Core
{
    internal static class NativePosePrecisionTests
    {
        public static void Run()
        {
            PositionTolerance();
            HeadingTolerance();
            HalfTurnNotIdentity();
            NegativeWrap();
            FullTurnBoundaries();
            RigidDistance();
            PivotAltitudeIgnored();
            ManyAbsolutePreviews();
            TerminalOffsetsDoNotDrift();
            NonfiniteOriginal();
        }
        private static void PositionTolerance()
        {
            var a = new Placement(.2, .1, .03, .4);
            var b = a;
            b.X += NativePoseGeometry.PositionTolerance / 2;
            Check(NativePoseGeometry.Same(a, b), "sub-tolerance centre error is numerical equivalence, not a lattice step");
            b = a;
            b.X += NativePoseGeometry.PositionTolerance * 2;
            Check(!NativePoseGeometry.Same(a, b), "above-tolerance centre x mismatch is not accepted");
            b = a;
            b.Y += NativePoseGeometry.PositionTolerance * 2;
            Check(!NativePoseGeometry.Same(a, b), "above-tolerance centre y mismatch is not accepted");
            b = a;
            b.Z += NativePoseGeometry.PositionTolerance * 2;
            Check(!NativePoseGeometry.Same(a, b), "above-tolerance insertion height mismatch is not accepted");
        }
        private static void HeadingTolerance()
        {
            var a = new Placement(.2, .1, .03, .4);
            var b = a;
            b.RotationRadians += NativePoseGeometry.AngleTolerance / 2;
            Check(NativePoseGeometry.Same(a, b), "sub-tolerance angular roundoff is equivalent");
            b.RotationRadians = a.RotationRadians + NativePoseGeometry.AngleTolerance * 2;
            Check(!NativePoseGeometry.Same(a, b), "above-tolerance heading change is a different pose");
        }
        private static void HalfTurnNotIdentity()
        {
            var a = new Placement(.2, .1, .03, .4);
            var b = a;
            b.RotationRadians += Math.PI;
            Check(!NativePoseGeometry.Same(a, b), "sine-zero half turn is not zero; named terminal order matters");
            Check(!NativePoseGeometry.IsWholeTurn(Math.PI), "half-turn does not disappear as no-op");
            Check(!NativePoseGeometry.IsWholeTurn(-Math.PI), "negative half-turn does not disappear as no-op");
        }
        private static void NegativeWrap()
        {
            var a = new Placement(.2, .1, .03, -.8);
            var b = a;
            b.RotationRadians -= 2 * Math.PI;
            Check(NativePoseGeometry.Same(a, b), "negative full heading wrap preserves exact physical orientation");
            Near(NativePoseGeometry.Normalize(-5 * Math.PI / 2), -Math.PI / 2, "negative wrap normalizes to equivalent cardinal heading");
        }
        private static void FullTurnBoundaries()
        {
            Check(NativePoseGeometry.IsWholeTurn(0), "zero request is accepted no-op");
            Check(NativePoseGeometry.IsWholeTurn(2 * Math.PI), "positive one-turn bound is supported");
            Check(NativePoseGeometry.IsWholeTurn(-2 * Math.PI), "negative one-turn bound is supported");
            Reject(() => NativePoseGeometry.IsWholeTurn(2 * Math.PI + 1e-6), "positive angle above full-turn budget");
            Reject(() => NativePoseGeometry.IsWholeTurn(-2 * Math.PI - 1e-6), "negative angle above full-turn budget");
        }
        private static void RigidDistance()
        {
            var original = new Placement(.12, -.08, .04, -.2);
            var pivot = new ExteriorPoint(.11, -.1, 0);
            double oldSquared = Math.Pow(original.X - pivot.X, 2) + Math.Pow(original.Y - pivot.Y, 2);
            foreach(double angle in new[] {-.9, -.1, 0, .4, 1.8, Math.PI})
            {
                var next = NativePoseGeometry.RotateAt(original, angle, pivot);
                double newSquared = Math.Pow(next.X - pivot.X, 2) + Math.Pow(next.Y - pivot.Y, 2);
                Near(newSquared, oldSquared, "rigid rotation preserves distance from selected world pivot");
                Near(next.Z, original.Z, "planar rigid rotation preserves body altitude");
            }
        }
        private static void PivotAltitudeIgnored()
        {
            var original = new Placement(.12, -.08, .04, -.2);
            var low = NativePoseGeometry.RotateAt(original, .6, new ExteriorPoint(.1, -.1, 0));
            var high = NativePoseGeometry.RotateAt(original, .6, new ExteriorPoint(.1, -.1, .4));
            Check(NativePoseGeometry.Same(low, high), "planar pivot uses XY only and cannot accidentally add vertical lift");
        }
        private static void ManyAbsolutePreviews()
        {
            var source = Native();
            var session = new NativeRotationSession(source, Owner);
            var expected = session.Propose(.713);
            for(int sample = 0; sample < 100; sample++)
            {
                session.Propose(-.1);
                session.Propose(.713);
            }
            Check(NativePoseGeometry.Same(expected, session.Proposed), "many repeated absolute pointer updates cannot accumulate centre or heading drift");
            Check(session.Matches(source), "many previews leave authoritative before-document unchanged");
        }
        private static void TerminalOffsetsDoNotDrift()
        {
            var f = Footprint(Native("potentiometer.rotary.educational"));
            var pose = new Placement(.2, .1, .03, .713);
            var first = NativePoseGeometry.Terminal(pose, f, 0, 3);
            var last = NativePoseGeometry.Terminal(pose, f, 2, 3);
            double x = first.X - last.X, y = first.Y - last.Y;
            Near(Math.Sqrt(x * x + y * y), f.PinPitchM, "rotated multi-terminal endpoint distance is exact declared full span");
            var middle = NativePoseGeometry.Terminal(pose, f, 1, 3);
            Near(middle.X, (first.X + last.X) / 2, "wiper axis remains endpoint midpoint x");
            Near(middle.Y, (first.Y + last.Y) / 2, "wiper axis remains endpoint midpoint y");
        }
        private static void NonfiniteOriginal()
        {
            var invalid = new Placement(.2, .1, .03, 0);
            invalid.Z = double.NaN;
            Reject(() => NativePoseGeometry.Same(invalid, default(Placement)), "nonfinite original pose cannot compare exact");
            Reject(() => NativePoseGeometry.RotateAt(invalid, 0, default(ExteriorPoint)), "zero rotation does not bypass invalid original altitude");
            Reject(() => NativePoseGeometry.Terminal(invalid, Footprint(Native()), 0, 2), "nonfinite original terminal geometry");
        }
    }
}
