// Pure synthetic forward-kinematic checks. No robot hardware or safety claim.
using System;
using System.Globalization;
using Enf.OcsFFT.Charting.Native;

internal static partial class Program
{
    private static double Distance(NativeRobotPoint a, NativeRobotPoint b)
    {
        double x = a.X - b.X, y = a.Y - b.Y, z = a.Z - b.Z;
        return Math.Sqrt(x * x + y * y + z * z);
    }
    private static bool RejectDegrees(string yaw, string shoulder, string elbow, string wrist)
    {
        try { NativeRobotPose pose; return !NativeRobotPose.TryParseDegrees(yaw, shoulder, elbow, wrist, out pose) && pose == null; }
        catch (Exception) { return false; }
    }
    private static void RobotModelTests()
    {
        var flat = new NativeRobotScene(new NativeRobotPose(0, 0, 0, 0));
        Check(flat.PointCount == 5 && Near(flat.PointAt(1).Z, .26) && Near(flat.Tcp.X, 1.22)
            && Near(flat.Tcp.Y, 0) && Near(flat.Tcp.Z, .26), "zero-angle schematic has explicit base, lengths and TCP");
        var turned = new NativeRobotScene(new NativeRobotPose(Math.PI / 2, 0, 0, 0));
        Check(Near(turned.Tcp.X, 0) && Near(turned.Tcp.Y, 1.22) && Near(turned.Tcp.Z, .26),
            "positive base yaw rotates +X toward +Y in the right-handed frame");
        var raised = new NativeRobotScene(new NativeRobotPose(0, Math.PI / 2, 0, 0));
        Check(Near(raised.Tcp.X, 0) && Near(raised.Tcp.Y, 0) && Near(raised.Tcp.Z, 1.48),
            "positive pitch raises a radial link toward +Z");
        var folded = new NativeRobotScene(new NativeRobotPose(0, Math.PI / 2, -Math.PI / 2, 0));
        Check(Near(folded.Tcp.X, .64) && Near(folded.Tcp.Z, .84), "elbow angle is relative to shoulder, tool follows forearm");
        bool random = true; var rng = new Random(409);
        for (int i = 0; i < 10000; i++)
        {
            double yaw = (rng.NextDouble() * 2 - 1) * Math.PI, shoulder = (rng.NextDouble() * 2 - 1) * Math.PI;
            double elbow = (rng.NextDouble() * 2 - 1) * Math.PI, wrist = (rng.NextDouble() * 2 - 1) * Math.PI;
            var scene = new NativeRobotScene(new NativeRobotPose(yaw, shoulder, elbow, wrist));
            double radial = .58 * Math.Cos(shoulder) + .44 * Math.Cos(shoulder + elbow) + .20 * Math.Cos(shoulder + elbow + wrist);
            double z = .26 + .58 * Math.Sin(shoulder) + .44 * Math.Sin(shoulder + elbow) + .20 * Math.Sin(shoulder + elbow + wrist);
            random &= Math.Abs(scene.Tcp.X - radial * Math.Cos(yaw)) < 1e-12
                && Math.Abs(scene.Tcp.Y - radial * Math.Sin(yaw)) < 1e-12 && Math.Abs(scene.Tcp.Z - z) < 1e-12
                && Math.Abs(Distance(scene.PointAt(0), scene.PointAt(1)) - .26) < 1e-12
                && Math.Abs(Distance(scene.PointAt(1), scene.PointAt(2)) - .58) < 1e-12
                && Math.Abs(Distance(scene.PointAt(2), scene.PointAt(3)) - .44) < 1e-12
                && Math.Abs(Distance(scene.PointAt(3), scene.PointAt(4)) - .20) < 1e-12;
        }
        Check(random, "10000 independent trigonometric TCP and link-length cases match");
        Check(Throws(delegate { new NativeRobotPose(double.NaN, 0, 0, 0); })
            && Throws(delegate { new NativeRobotPose(0, double.PositiveInfinity, 0, 0); })
            && Throws(delegate { new NativeRobotPose(0, 0, Math.PI + .01, 0); })
            && Throws(delegate { new NativeRobotScene(null); }), "nonfinite, out-of-demo-range or missing poses are refused");
        Check(new NativeRobotScene(NativeRobotPose.DemoA).Tcp.X != new NativeRobotScene(NativeRobotPose.DemoB).Tcp.X,
            "two offline demo poses produce distinct simulated TCP points");
        var pose = NativeRobotPose.DemoA; NativeRobotPose stepped; bool joints = true;
        for (int joint = 0; joint < 4; joint++)
        {
            joints &= pose.TryStep(joint, 1, out stepped);
            double[] before = { pose.Yaw, pose.Shoulder, pose.Elbow, pose.Wrist };
            double[] after = { stepped.Yaw, stepped.Shoulder, stepped.Elbow, stepped.Wrist };
            for (int k = 0; k < 4; k++) joints &= Math.Abs(after[k] - before[k] - (k == joint ? Math.PI / 12 : 0)) < 1e-12;
        }
        Check(joints, "each offline step changes exactly one original joint by 15 degrees in radians");
        var limit = new NativeRobotPose(Math.PI, 0, 0, 0);
        Check(!limit.TryStep(0, 1, out stepped) && ReferenceEquals(limit, stepped)
            && !pose.TryStep(4, 1, out stepped) && ReferenceEquals(pose, stepped)
            && !pose.TryStep(1, 0, out stepped) && ReferenceEquals(pose, stepped),
            "demo bound and invalid indices refuse without wrapping, clamping or changing pose");
        Check(pose.TryStep(2, -1, out stepped) && stepped.TryStep(2, 1, out stepped)
            && Math.Abs(stepped.Elbow - pose.Elbow) < 1e-12, "opposite local steps return the original angle within floating precision");
        NativeRobotPose parsed;
        Check(NativeRobotPose.TryParseDegrees("-180", " 90 ", "-45.5", "1.2e1", out parsed)
            && parsed.Yaw == -Math.PI && Near(parsed.Shoulder, Math.PI / 2)
            && Near(parsed.Elbow, (-45.5 / 180.0) * Math.PI) && Near(parsed.Wrist, (12.0 / 180.0) * Math.PI),
            "four synthetic degree inputs map independently to radians in order");
        Check(NativeRobotPose.TryParseDegrees("180", "-180", "0", "180", out parsed)
            && parsed.Yaw == Math.PI && parsed.Shoulder == -Math.PI && parsed.Elbow == 0 && parsed.Wrist == Math.PI,
            "both inclusive numeric demo endpoints are accepted without angle wrapping");
        Check(RejectDegrees(null, "0", "0", "0") && RejectDegrees("0", "", "0", "0")
            && RejectDegrees("0", "0", "  ", "0") && RejectDegrees("0", "0", "0", "oops")
            && RejectDegrees("1,2", "0", "0", "0") && RejectDegrees("0", "0", "0", new string('0', 65)),
            "degree input refuses missing, ambiguous comma, malformed and overlong drafts atomically");
        Check(RejectDegrees("NaN", "0", "0", "0") && RejectDegrees("0", "Infinity", "0", "0")
            && RejectDegrees("0", "0", "1e309", "0") && RejectDegrees("-180.001", "0", "0", "0")
            && RejectDegrees("0", "0", "0", "180.001"),
            "degree input refuses nonfinite, overflow and out-of-demo-range values without a partial pose");
        bool degreesOk = true; var degreeRng = new Random(423);
        for (int i = 0; i < 10000; i++)
        {
            double a = degreeRng.NextDouble() * 360 - 180, b = degreeRng.NextDouble() * 360 - 180;
            double c = degreeRng.NextDouble() * 360 - 180, d = degreeRng.NextDouble() * 360 - 180;
            degreesOk &= NativeRobotPose.TryParseDegrees(a.ToString("R", CultureInfo.InvariantCulture), b.ToString("R", CultureInfo.InvariantCulture),
                c.ToString("R", CultureInfo.InvariantCulture), d.ToString("R", CultureInfo.InvariantCulture), out parsed);
            if (parsed == null) { degreesOk = false; continue; }
            degreesOk &= Math.Abs(parsed.Yaw - a * Math.PI / 180.0) < 1e-14
                && Math.Abs(parsed.Shoulder - b * Math.PI / 180.0) < 1e-14
                && Math.Abs(parsed.Elbow - c * Math.PI / 180.0) < 1e-14
                && Math.Abs(parsed.Wrist - d * Math.PI / 180.0) < 1e-14;
        }
        Check(degreesOk, "10000 degree poses match independent radian conversions for each joint");
    }
}
