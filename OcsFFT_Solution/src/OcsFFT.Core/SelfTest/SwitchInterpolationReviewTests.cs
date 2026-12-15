using System;
using Enf.OcsFFT.Core.Lab.Domain;
using static Enf.OcsFFT.Core.SwitchReviewFixture;

namespace Enf.OcsFFT.Core
{
    internal static class SwitchInterpolationReviewTests
    {
        public static void Run()
        {
            FirstEndpoint();
            LastEndpoint();
            OrdinaryMidpoint();
            OppositeHugeMidpoint();
            OppositeHugeQuarter();
            SamePositiveHuge();
            SameNegativeHuge();
            EqualHuge();
            MixedCoordinateSigns();
            TinyCoordinates();
            InvalidFraction();
            NonfiniteFraction();
            EndpointIsolation();
            ZeroCrossing();
            EndpointWithHugeDelta();
            QuarterAndThreeQuarter();
            DegenerateSegment();
            RepresentableConvexBounds();
        }
        private static void FirstEndpoint()
        {
            var a = new SwitchPoint(.001, -.002, .003);
            var b = new SwitchPoint(.004, .005, -.006);
            var p = SwitchPoint.Interpolate(a, b, 0);
            Check(p.X == a.X, "zero fraction preserves exact first x");
            Check(p.Y == a.Y, "zero fraction preserves exact first y");
            Check(p.Z == a.Z, "zero fraction preserves exact first z");
        }
        private static void LastEndpoint()
        {
            var a = new SwitchPoint(.001, -.002, .003);
            var b = new SwitchPoint(.004, .005, -.006);
            var p = SwitchPoint.Interpolate(a, b, 1);
            Check(p.X == b.X, "unit fraction preserves exact last x");
            Check(p.Y == b.Y, "unit fraction preserves exact last y");
            Check(p.Z == b.Z, "unit fraction preserves exact last z");
        }
        private static void OrdinaryMidpoint()
        {
            var a = new SwitchPoint(0, 2, 4);
            var b = new SwitchPoint(2, 4, 8);
            var p = SwitchPoint.Interpolate(a, b, .5);
            Check(p.X == 1, "ordinary midpoint x");
            Check(p.Y == 3, "ordinary midpoint y");
            Check(p.Z == 6, "ordinary midpoint z");
        }
        private static void OppositeHugeMidpoint()
        {
            var a = new SwitchPoint(-double.MaxValue, 0, 0);
            var b = new SwitchPoint(double.MaxValue, 0, 0);
            var p = SwitchPoint.Interpolate(a, b, .5);
            Check(p.X == 0, "opposite huge midpoint avoids overflowing b minus a");
            Check(p.Y == 0 && p.Z == 0, "huge x interpolation cannot contaminate other axes");
        }
        private static void OppositeHugeQuarter()
        {
            var a = new SwitchPoint(-1e308, 0, 0);
            var b = new SwitchPoint(1e308, 0, 0);
            var p = SwitchPoint.Interpolate(a, b, .25);
            Near(p.X, -5e307, "huge opposite-sign quarter remains representable");
            Check(double.IsFinite(p.X), "huge quarter cannot leak infinity");
        }
        private static void SamePositiveHuge()
        {
            var a = new SwitchPoint(1e308, 0, 0);
            var b = new SwitchPoint(1.6e308, 0, 0);
            var p = SwitchPoint.Interpolate(a, b, .5);
            Near(p.X, 1.3e308, "same-sign huge interpolation uses finite difference");
            Check(p.X >= a.X && p.X <= b.X, "huge positive blend stays in convex segment");
        }
        private static void SameNegativeHuge()
        {
            var a = new SwitchPoint(-1e308, 0, 0);
            var b = new SwitchPoint(-1.6e308, 0, 0);
            var p = SwitchPoint.Interpolate(a, b, .5);
            Near(p.X, -1.3e308, "same-sign negative huge interpolation");
            Check(p.X <= a.X && p.X >= b.X, "huge negative blend stays in convex segment");
        }
        private static void EqualHuge()
        {
            var a = new SwitchPoint(double.MaxValue, double.MaxValue, -double.MaxValue);
            var p = SwitchPoint.Interpolate(a, a, .3);
            Check(p.X == double.MaxValue, "equal huge x exact across interior fraction");
            Check(p.Y == double.MaxValue, "equal huge y exact across interior fraction");
            Check(p.Z == -double.MaxValue, "equal negative huge z exact across interior fraction");
        }
        private static void MixedCoordinateSigns()
        {
            var a = new SwitchPoint(-10, 20, -30);
            var b = new SwitchPoint(30, 40, -10);
            var p = SwitchPoint.Interpolate(a, b, .25);
            Check(p.X == 0, "opposite-sign x branch");
            Check(p.Y == 25, "positive y branch");
            Check(p.Z == -25, "negative z branch");
        }
        private static void TinyCoordinates()
        {
            var a = new SwitchPoint(2e-200, -2e-200, 0);
            var b = new SwitchPoint(4e-200, 2e-200, 0);
            var p = SwitchPoint.Interpolate(a, b, .5);
            Check(Math.Abs(p.X / 3e-200 - 1) < 1e-14, "tiny same-sign blend retains scale");
            Check(p.Y == 0, "tiny opposite-sign midpoint zero");
        }
        private static void InvalidFraction()
        {
            var a = new SwitchPoint(0, 0, 0);
            var b = new SwitchPoint(1, 1, 1);
            Reject(() => SwitchPoint.Interpolate(a, b, -double.Epsilon), "negative subnormal fraction refused");
            Reject(() => SwitchPoint.Interpolate(a, b, 1.000000000000001), "fraction above one refused");
        }
        private static void NonfiniteFraction()
        {
            var a = new SwitchPoint(0, 0, 0);
            Reject(() => SwitchPoint.Interpolate(a, a, double.NaN), "NaN fraction refused even on degenerate segment");
            Reject(() => SwitchPoint.Interpolate(a, a, double.PositiveInfinity), "infinite fraction refused");
            Reject(() => SwitchPoint.Interpolate(a, a, double.NegativeInfinity), "negative infinite fraction refused");
        }
        private static void EndpointIsolation()
        {
            var a = new SwitchPoint(1, 2, 3);
            var b = new SwitchPoint(4, 5, 6);
            SwitchPoint.Interpolate(a, b, .3);
            Check(a.X == 1 && a.Y == 2 && a.Z == 3, "interpolation cannot rewrite first endpoint");
            Check(b.X == 4 && b.Y == 5 && b.Z == 6, "interpolation cannot rewrite last endpoint");
        }
        private static void ZeroCrossing()
        {
            var a = new SwitchPoint(-2, 0, 0);
            var b = new SwitchPoint(6, 0, 0);
            Check(SwitchPoint.Interpolate(a, b, .25).X == 0, "asymmetric segment crosses zero at declared fraction");
            Check(SwitchPoint.Interpolate(b, a, .75).X == 0, "reversed asymmetric segment same physical crossing");
        }
        private static void EndpointWithHugeDelta()
        {
            var a = new SwitchPoint(-double.MaxValue, 0, 0);
            var b = new SwitchPoint(double.MaxValue, 0, 0);
            Check(SwitchPoint.Interpolate(a, b, 0).X == a.X, "zero fraction never multiplies infinity by zero");
            Check(SwitchPoint.Interpolate(a, b, 1).X == b.X, "unit fraction never constructs overflowing difference");
        }
        private static void QuarterAndThreeQuarter()
        {
            var a = new SwitchPoint(-8, 8, 4);
            var b = new SwitchPoint(8, -8, 12);
            var early = SwitchPoint.Interpolate(a, b, .25);
            var late = SwitchPoint.Interpolate(a, b, .75);
            Check(early.X == -4 && late.X == 4, "quarter coordinates ordered along x");
            Check(early.Y == 4 && late.Y == -4, "quarter coordinates ordered along reverse y");
            Check(early.Z == 6 && late.Z == 10, "quarter coordinates ordered along positive z");
        }
        private static void DegenerateSegment()
        {
            var a = new SwitchPoint(.01, -.02, .03);
            var p = SwitchPoint.Interpolate(a, a, .731);
            Check(p.Distance(a) == 0, "degenerate ordinary segment exact");
            Check(p.X == a.X && p.Y == a.Y && p.Z == a.Z, "degenerate interpolation preserves all coordinates");
        }
        private static void RepresentableConvexBounds()
        {
            var a = new SwitchPoint(-1e308, 1e308, -1e308);
            var b = new SwitchPoint(1e308, 1.5e308, -1.5e308);
            var p = SwitchPoint.Interpolate(a, b, .9);
            Check(p.X >= a.X && p.X <= b.X, "opposite huge x remains convex near endpoint");
            Check(p.Y >= a.Y && p.Y <= b.Y, "same positive huge y remains convex near endpoint");
            Check(p.Z <= a.Z && p.Z >= b.Z, "same negative huge z remains convex near endpoint");
        }
    }
}
