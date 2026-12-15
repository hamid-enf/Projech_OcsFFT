using System;
using Enf.OcsFFT.Core.Lab.Domain;
using static Enf.OcsFFT.Core.SwitchReviewFixture;

namespace Enf.OcsFFT.Core
{
    internal static class SwitchPointArithmeticReviewTests
    {
        public static void Run()
        {
            Origin();
            AxisX();
            AxisY();
            AxisZ();
            Diagonal();
            Symmetry();
            Translation();
            HugeRepresentable();
            TinyRepresentable();
            MixedScales();
            OppositeUnrepresentable();
            NormUnrepresentable();
            CoordinatesFinite();
            IdenticalHuge();
            SingleSubnormal();
            PinTinyLength();
            PinHugeLength();
            PinUnrepresentableLength();
            DistanceDoesNotMutate();
        }
        private static void Origin()
        {
            var p = new SwitchPoint(0, 0, 0);
            Check(p.Distance(p) == 0, "origin self distance exactly zero");
            Check(p.X == 0 && p.Y == 0 && p.Z == 0, "origin coordinates retained");
        }
        private static void AxisX()
        {
            var p = new SwitchPoint(.003, 0, 0);
            var q = new SwitchPoint(0, 0, 0);
            Near(p.Distance(q), .003, "physical x separation");
            Near(q.Distance(p), .003, "reverse physical x separation");
        }
        private static void AxisY()
        {
            var p = new SwitchPoint(0, -.004, 0);
            var q = new SwitchPoint(0, 0, 0);
            Near(p.Distance(q), .004, "negative y separation remains nonnegative");
            Check(p.Y == -.004, "distance cannot reflect retained y coordinate");
        }
        private static void AxisZ()
        {
            var p = new SwitchPoint(0, 0, -.006);
            Near(p.Distance(new SwitchPoint(0, 0, 0)), .006, "exposed terminal vertical length");
            Check(p.Z == -.006, "physical coordinate is not absolute-valued in storage");
        }
        private static void Diagonal()
        {
            var p = new SwitchPoint(.003, .004, .012);
            Near(p.Distance(new SwitchPoint(0, 0, 0)), .013, "three dimensional 3-4-12 norm");
            Check(p.Distance(p) == 0, "diagonal point self distance");
        }
        private static void Symmetry()
        {
            var a = new SwitchPoint(-.01, .02, -.03);
            var b = new SwitchPoint(.04, -.05, .06);
            Check(a.Distance(b) == b.Distance(a), "distance symmetric for mixed signs");
            Check(a.Distance(b) > 0, "distinct points have positive distance");
        }
        private static void Translation()
        {
            var a = new SwitchPoint(1, 2, 3);
            var b = new SwitchPoint(4, 6, 15);
            var shiftedA = new SwitchPoint(0, 0, 0);
            var shiftedB = new SwitchPoint(3, 4, 12);
            Near(a.Distance(b), shiftedA.Distance(shiftedB), "representable translation leaves distance invariant");
        }
        private static void HugeRepresentable()
        {
            var a = new SwitchPoint(3e200, 4e200, 0);
            double distance = a.Distance(new SwitchPoint(0, 0, 0));
            Near(distance, 5e200, "scaled norm avoids square overflow");
            Check(double.IsFinite(distance), "representable huge distance never silently infinity");
        }
        private static void TinyRepresentable()
        {
            var a = new SwitchPoint(3e-200, 4e-200, 0);
            double distance = a.Distance(new SwitchPoint(0, 0, 0));
            Check(distance > 0, "tiny distinct points never collapse through squared underflow");
            Check(Math.Abs(distance / 5e-200 - 1) < 1e-14, "scaled tiny norm retains relative length");
        }
        private static void MixedScales()
        {
            var a = new SwitchPoint(1e200, 1e-200, 0);
            double distance = a.Distance(new SwitchPoint(0, 0, 0));
            Check(distance == 1e200, "dominant representable coordinate controls mixed-scale norm");
            Check(a.Y == 1e-200, "norm scaling cannot erase retained small coordinate");
        }
        private static void OppositeUnrepresentable()
        {
            var a = new SwitchPoint(double.MaxValue, 0, 0);
            var b = new SwitchPoint(-double.MaxValue, 0, 0);
            Reject(() => a.Distance(b), "unrepresentable coordinate separation explicitly refused");
            Check(a.X == double.MaxValue, "failed distance cannot clamp source coordinate");
        }
        private static void NormUnrepresentable()
        {
            var a = new SwitchPoint(double.MaxValue, double.MaxValue, 0);
            Reject(() => a.Distance(new SwitchPoint(0, 0, 0)), "finite deltas with unrepresentable norm refused");
            Check(double.IsFinite(a.Y), "point itself may retain independently finite coordinates");
        }
        private static void CoordinatesFinite()
        {
            Reject(() => new SwitchPoint(double.NaN, 0, 0), "NaN x refused");
            Reject(() => new SwitchPoint(0, double.PositiveInfinity, 0), "infinite y refused");
            Reject(() => new SwitchPoint(0, 0, double.NegativeInfinity), "negative infinite z refused");
        }
        private static void IdenticalHuge()
        {
            var a = new SwitchPoint(double.MaxValue, -double.MaxValue, double.MaxValue);
            Check(a.Distance(a) == 0, "huge identical coordinates do not overflow subtraction");
            Check(a.X == double.MaxValue, "identical-point distance does not normalize stored point");
        }
        private static void SingleSubnormal()
        {
            var a = new SwitchPoint(double.Epsilon, 0, 0);
            Check(a.Distance(new SwitchPoint(0, 0, 0)) == double.Epsilon, "single subnormal coordinate remains exact distance");
            Check(a.Distance(a) == 0, "subnormal point still has exact zero self distance");
        }
        private static void PinTinyLength()
        {
            var a = new SwitchPoint(0, 0, 0);
            var b = new SwitchPoint(0, 0, 1e-200);
            Reject(() => new SwitchPackagePin("p", a, b, .0001), "tiny exposed terminal shorter than diameter refused");
            Check(b.Z > 0, "refusal is physical length check not coordinate collapse");
        }
        private static void PinHugeLength()
        {
            var a = new SwitchPoint(0, 0, 0);
            var b = new SwitchPoint(0, 0, 1e200);
            var pin = new SwitchPackagePin("p", a, b, .0001);
            Check(pin.TerminalEnd.Z == 1e200, "representable standalone pin length not arbitrarily capped");
            Check(double.IsFinite(pin.BodyAnchor.Distance(pin.TerminalEnd)), "retained huge standalone length finite");
        }
        private static void PinUnrepresentableLength()
        {
            var a = new SwitchPoint(double.MaxValue, 0, 0);
            var b = new SwitchPoint(-double.MaxValue, 0, 0);
            Reject(() => new SwitchPackagePin("p", a, b, .0001), "pin cannot accept infinity as proof of exposed length");
        }
        private static void DistanceDoesNotMutate()
        {
            var a = new SwitchPoint(.003, -.004, .012);
            var b = new SwitchPoint(0, 0, 0);
            a.Distance(b);
            Check(a.X == .003 && a.Y == -.004 && a.Z == .012, "scaled arithmetic leaves source point immutable");
            Check(b.X == 0 && b.Y == 0 && b.Z == 0, "scaled arithmetic leaves target point immutable");
        }
    }
}
