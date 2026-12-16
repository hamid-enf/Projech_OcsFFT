using System;
using Enf.OcsFFT.Core.Lab.Domain;
using Enf.OcsFFT.Core.Lab.Editing;

namespace Enf.OcsFFT.Core
{
    internal static class DragInputFixture
    {
        internal static readonly Placement Original = new Placement(.12, -.08, .03, .7);
        internal static readonly ExteriorPoint Anchor = new ExteriorPoint(.02, -.01, 0);
        internal static WorkbenchDragInput Input(double threshold = 3.5)
        {
            return new WorkbenchDragInput(Original, 200, 150, 800, 600, Anchor, threshold);
        }
        internal static ExteriorPoint World(double dx, double dy, double z = 0)
        {
            return new ExteriorPoint(Anchor.X + dx, Anchor.Y + dy, z);
        }
        internal static WorkbenchDragSampleOutcome Move(WorkbenchDragInput input,
            double dx = .01, double dy = .02, double x = 210, double y = 160)
        {
            return input.Sample(x, y, input.Width, input.Height, true, World(dx, dy));
        }
        internal static void Check(bool condition, string detail)
        {
            SelfTestHost.Check(condition, "drag input: " + detail);
        }
        internal static void Near(double value, double expected, string detail)
        {
            Check(double.IsFinite(value) && Math.Abs(value - expected) <= 1e-10, detail);
        }
        internal static void Pose(Placement actual, Placement expected, string detail)
        {
            Near(actual.X, expected.X, detail + " X");
            Near(actual.Y, expected.Y, detail + " Y");
            Near(actual.Z, expected.Z, detail + " Z");
            Near(actual.RotationRadians, expected.RotationRadians, detail + " heading");
        }
        internal static void Bad(Action action, string detail)
        {
            SelfTestHost.CheckThrows<ArgumentException>(action, "drag input: " + detail);
        }
        internal static void Closed(Action action, string detail)
        {
            SelfTestHost.CheckThrows<InvalidOperationException>(action, "drag input: " + detail);
        }
        internal static WorkbenchProjectionFrame Top(double width = 800, double height = 600,
            double fov = 90, double elevation = 1)
        {
            Check(WorkbenchProjectionFrame.TryCreate(new ExteriorPoint(0, 0, elevation),
                new ExteriorPoint(0, 0, -1), new ExteriorPoint(0, 1, 0),
                fov, width, height, out var frame), "top-down camera frame exists");
            return frame;
        }
        internal static ExteriorPoint Project(WorkbenchProjectionFrame frame, double x, double y, double z = 0)
        {
            Check(frame.TryProject(x, y, z, out var world), "camera ray intersects front-facing plane");
            return world;
        }
    }
}
