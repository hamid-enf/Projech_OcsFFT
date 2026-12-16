using System;
using Enf.OcsFFT.Core.Lab.Domain;
using Enf.OcsFFT.Core.Lab.Editing;
using static Enf.OcsFFT.Core.CarrierBoundaryFixture;

namespace Enf.OcsFFT.Core
{
    internal static class NativePoseGeometryTests
    {
        public static void Run()
        {
            Normalization();
            CentrePivot();
            TerminalPivot();
            InverseTurn();
            WrappedEquality();
            PoseMismatch();
            InlineInventory();
            TerminalWorldTransform();
            InvalidInputs();
        }
        private static void Normalization()
        {
            Near(NativePoseGeometry.Normalize(0), 0, "zero heading stays zero");
            Near(NativePoseGeometry.Normalize(2 * Math.PI), 0, "whole positive turn normalizes");
            Near(NativePoseGeometry.Normalize(-2 * Math.PI), 0, "whole negative turn normalizes");
            Near(NativePoseGeometry.Normalize(3 * Math.PI / 2), -Math.PI / 2, "normalization preserves heading rather than unbounded turn count");
            Check(NativePoseGeometry.IsWholeTurn(2 * Math.PI), "whole rotation is a document no-op");
            Check(!NativePoseGeometry.IsWholeTurn(Math.PI), "half turn cannot be mistaken for zero");
        }
        private static void CentrePivot()
        {
            var source = new Placement(.12, -.03, .04, .2);
            var next = NativePoseGeometry.RotateAt(source, Math.PI / 2, new ExteriorPoint(source.X, source.Y, source.Z));
            Near(next.X, source.X, "body-centre turn preserves x");
            Near(next.Y, source.Y, "body-centre turn preserves y");
            Near(next.Z, source.Z, "body-centre turn preserves z");
            Near(next.RotationRadians, .2 + Math.PI / 2, "body-centre turn adds requested heading");
        }
        private static void TerminalPivot()
        {
            var source = new Placement(.1, .2, .03, 0);
            var pivot = new ExteriorPoint(.09, .2, .03);
            var next = NativePoseGeometry.RotateAt(source, Math.PI / 2, pivot);
            Near(next.X, .09, "terminal pivot translates body x by rigid rotation");
            Near(next.Y, .21, "terminal pivot translates body y by rigid rotation");
            Near(next.Z, .03, "terminal pivot does not lift body");
            var fixedPoint = new ExteriorPoint(-.01, 0, 0).World(next);
            Near(fixedPoint.X, pivot.X, "selected terminal remains fixed world x");
            Near(fixedPoint.Y, pivot.Y, "selected terminal remains fixed world y");
        }
        private static void InverseTurn()
        {
            var original = new Placement(-.13, .17, .003, -.8);
            var pivot = new ExteriorPoint(.01, -.01, 0);
            var next = NativePoseGeometry.RotateAt(original, .71, pivot);
            var restored = NativePoseGeometry.RotateAt(next, -.71, pivot);
            Check(NativePoseGeometry.Same(original, restored), "inverse rigid rotations preserve full pose within explicit tolerance");
        }
        private static void WrappedEquality()
        {
            var a = new Placement(.1, .2, .03, .4);
            var b = new Placement(.1, .2, .03, .4 + 2 * Math.PI);
            Check(NativePoseGeometry.Same(a, b), "equivalent wrapped headings compare equal");
            b.RotationRadians = a.RotationRadians + Math.PI;
            Check(!NativePoseGeometry.Same(a, b), "opposite terminal order cannot compare equal");
        }
        private static void PoseMismatch()
        {
            var a = new Placement(.1, .2, .03, 0);
            var b = a;
            b.X += .00254;
            Reject(() => NativePoseGeometry.RequireSame(a, b, "test"), "nearby lattice centre is not exact requested centre");
            b = a;
            b.Z += .001;
            Check(!NativePoseGeometry.Same(a, b), "snapped height cannot silently replace exact pose");
            b = a;
            b.Y += .00254;
            Check(!NativePoseGeometry.Same(a, b), "snapped row cannot silently replace exact pose");
        }
        private static void InlineInventory()
        {
            var footprint = ExteriorMeshFixture.Footprint();
            Near(NativePoseGeometry.TerminalOffset(footprint, 0, 2), -footprint.PinPitchM / 2, "first terminal is negative local end");
            Near(NativePoseGeometry.TerminalOffset(footprint, 1, 2), footprint.PinPitchM / 2, "second terminal is positive local end");
            Near(NativePoseGeometry.TerminalOffset(footprint, 1, 3), 0, "three-terminal middle remains body centre");
            for(int count = 2; count <= 64; count++)
            {
                double previous = double.NegativeInfinity;
                for(int index = 0; index < count; index++)
                {
                    double offset = NativePoseGeometry.TerminalOffset(footprint, index, count);
                    Check(offset > previous, "terminal display order remains strictly increasing");
                    Near(offset, -NativePoseGeometry.TerminalOffset(footprint, count - 1 - index, count), "inline terminal inventory stays symmetric");
                    previous = offset;
                }
            }
        }
        private static void TerminalWorldTransform()
        {
            var footprint = ExteriorMeshFixture.Footprint();
            var pose = new Placement(.2, -.1, .05, Math.PI / 2);
            var a = NativePoseGeometry.Terminal(pose, footprint, 0, 2);
            Near(a.X, pose.X, "quarter-turn first terminal x follows package");
            Near(a.Y, pose.Y - footprint.PinPitchM / 2, "quarter-turn first terminal y follows package");
            Near(a.Z, pose.Z, "terminal plane is package-relative");
        }
        private static void InvalidInputs()
        {
            var footprint = ExteriorMeshFixture.Footprint();
            Reject(() => NativePoseGeometry.Normalize(double.NaN), "nonfinite heading");
            Reject(() => NativePoseGeometry.IsWholeTurn(double.PositiveInfinity), "infinite turn");
            Reject(() => NativePoseGeometry.IsWholeTurn(3 * Math.PI), "unbounded turn request");
            Reject(() => NativePoseGeometry.TerminalOffset(footprint, -1, 2), "negative terminal index");
            Reject(() => NativePoseGeometry.TerminalOffset(footprint, 2, 2), "missing terminal index");
            Reject(() => NativePoseGeometry.TerminalOffset(footprint, 0, 1), "single-terminal marker is not native inline package");
            Reject(() => NativePoseGeometry.TerminalOffset(footprint, 0, 65), "unbounded terminal inventory");
            Reject(() => NativePoseGeometry.Terminal(default(Placement), footprint, 0, 0), "empty inventory");
            Reject(() => NativePoseGeometry.RotateAt(default(Placement), double.NaN, default(ExteriorPoint)), "invalid rotation delta");
        }
    }
}
