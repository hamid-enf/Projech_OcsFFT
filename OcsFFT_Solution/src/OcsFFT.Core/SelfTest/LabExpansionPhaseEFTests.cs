// =====================================================================
// ENF OcsFFT — Core / SelfTest / LabExpansionPhaseEFTests.cs
// ---------------------------------------------------------------------
// Self-tests for Phase E (LX-30 Robotics MVP: 2-link & n-link FK/IK,
// Trapezoidal/S-curve/Cartesian trajectories, velocity-form PID + ZN,
// StepMetrics, RobotSafetyProfile E-stop, Telemetry JSON/CSV, renderer)
// and Phase F (LX-06 PipelineGraph + LX-14 CrossWindowEventBus/BusHealth).
// =====================================================================

using System;
using System.Collections.Generic;
using System.Threading;
using Enf.OcsFFT.Core.Features;
using Enf.OcsFFT.Core.Health;
using Enf.OcsFFT.Core.Pipeline;
using Enf.OcsFFT.Core.Robotics;

namespace Enf.OcsFFT.Core
{
    internal static class LabExpansionPhaseEFTests
    {
        public static void Run()
        {
            SelfTest.Section("Lab Expansion / Phase E & F (LX-30, LX-06, LX-14)");
            TestKinematics2LinkAndNLink();
            TestTrajectories();
            TestPidAndZieglerNichols();
            TestSafetyTelemetryAndRenderer();
            TestPipelineGraph();
            TestBusHealthAndEventBus();
        }

        private static void TestKinematics2LinkAndNLink()
        {
            double l1 = 0.30, l2 = 0.25;
            Point2D fk = KinematicsEngine2Link.Fk(l1, l2, Math.PI / 4.0, -Math.PI / 4.0);
            double expX = l1 * Math.Cos(Math.PI / 4.0) + l2;
            double expY = l1 * Math.Sin(Math.PI / 4.0);
            SelfTest.Check(Math.Abs(fk.X - expX) < 1e-12 && Math.Abs(fk.Y - expY) < 1e-12,
                "LX-30: 2-link FK matches analytical formula");

            // Grid round-trip FK(IK(p)) == p within 1e-9
            double maxErr = 0.0;
            int tested = 0;
            for (int ix = -10; ix <= 10; ix++)
            {
                for (int iy = -10; iy <= 10; iy++)
                {
                    double tx = ix * 0.045;
                    double ty = iy * 0.045;
                    if (!KinematicsEngine2Link.IsReachable(l1, l2, tx, ty)) continue;
                    IkResult2Link ik = KinematicsEngine2Link.TryIk(l1, l2, tx, ty, elbowUp: true);
                    if (!ik.Reachable) continue;
                    Point2D back = KinematicsEngine2Link.Fk(l1, l2, ik.Solution.Theta1, ik.Solution.Theta2);
                    double err = Math.Sqrt((back.X - tx) * (back.X - tx) + (back.Y - ty) * (back.Y - ty));
                    if (err > maxErr) maxErr = err;
                    tested++;
                }
            }
            SelfTest.Check(tested > 100 && maxErr < 1e-9, "LX-30: FK(IK(p)) round-trip <= 1e-9 across reachable grid");

            IkResult2Link outOfReach = KinematicsEngine2Link.TryIk(l1, l2, 0.70, 0.0);
            SelfTest.Check(!outOfReach.Reachable && outOfReach.Reason.Length > 0, "LX-30: Out-of-reach IK returns Reachable=false");

            double[,] jSing = KinematicsEngine2Link.Jacobian(l1, l2, 0.5, 0.0);
            SelfTest.Check(KinematicsEngine2Link.IsSingular(jSing), "LX-30: theta2=0 Jacobian singularity detected");

            // 3-link planar DH numerical IK
            var links = new[]
            {
                new DhLink { A = 0.25, Alpha = 0.0, D = 0.0, Theta = 0.4 },
                new DhLink { A = 0.20, Alpha = 0.0, D = 0.0, Theta = 0.5 },
                new DhLink { A = 0.15, Alpha = 0.0, D = 0.0, Theta = -0.3 }
            };
            double[] qSol = NLinkKinematics.NumericalIk(links, new[] { 0.42, 0.22, 0.0 }, 0.01, 200, 1e-5);
            SelfTest.Check(qSol != null, "LX-30: NLinkKinematics DLS IK converges");
            if (qSol != null)
            {
                for (int i = 0; i < 3; i++) links[i].Theta = qSol[i];
                double[] pSol = NLinkKinematics.EndEffectorPosition(links);
                double err3 = Math.Sqrt((pSol[0] - 0.42) * (pSol[0] - 0.42) + (pSol[1] - 0.22) * (pSol[1] - 0.22));
                SelfTest.Check(err3 < 1e-4, "LX-30: NLinkKinematics FK(IK) accuracy < 1e-4");
            }
        }

        private static void TestTrajectories()
        {
            JointTrajectory trap = TrapezoidalProfile.Generate(0.0, 2.0, 1.5, 3.0, 0.005);
            SelfTest.Check(!trap.ViolatesLimits(-0.01, 2.01, 1.5, 3.0),
                "LX-30: Trapezoidal trajectory respects pos/vel/acc limits");
            SelfTest.Check(Math.Abs(trap.Position[trap.Position.Length - 1] - 2.0) < 1e-9,
                "LX-30: Trapezoidal ends at target");

            JointTrajectory scurve = SCurveProfile.Generate(0.0, 1.5, 1.2, 4.0, 20.0, 0.005);
            SelfTest.Check(!scurve.ViolatesLimits(-0.01, 1.51, 1.2, 4.0),
                "LX-30: S-curve trajectory respects pos/vel/acc limits");
            SelfTest.Check(Math.Abs(scurve.Position[scurve.Position.Length - 1] - 1.5) < 1e-9,
                "LX-30: S-curve ends at target");

            JointTrajectory[] cart = CartesianTrajectory.Generate2Link(
                0.30, 0.25, new[] { new Point2D(0.35, 0.10), new Point2D(0.25, 0.25) }, 0.20, 0.01);
            SelfTest.Check(cart.Length == 2 && cart[0].Time.Length > 5,
                "LX-30: Cartesian straight-line trajectory generated");
        }

        private static void TestPidAndZieglerNichols()
        {
            // Reaction curve on PT1+delay synthetic step response: y(t) = 1 - exp(-(t-L)/T)
            double dt = 0.005;
            double lTrue = 0.05, tTrue = 0.40;
            var openLoop = new double[400];
            for (int i = 0; i < openLoop.Length; i++)
            {
                double t = i * dt;
                openLoop[i] = t > lTrue ? (1.0 - Math.Exp(-(t - lTrue) / tTrue)) : 0.0;
            }
            ZnParams zn = ZieglerNichols.FitReactionCurve(openLoop, dt, 1.0);
            SelfTest.Check(Math.Abs(zn.L - lTrue) < 0.03 && Math.Abs(zn.T - tTrue) < 0.08,
                "LX-30: Ziegler-Nichols reaction curve recovers (L, T)");

            PidGains gains = ZieglerNichols.PidTuning(zn.L, zn.T, zn.StaticGainK);
            SelfTest.Check(gains.Kp > 0.0 && gains.Ki > 0.0 && gains.Kd > 0.0, "LX-30: ZN PID gains positive");

            // Closed-loop 2nd-order plant with well-damped PID -> overshoot < 15%
            var plant = new SecondOrderPlant { NaturalFreqRadS = 12.0, DampingRatio = 0.7 };
            var pid = new PidController { Kp = 1.6, Ki = 8.0, Kd = 0.25, DerivativeFilterN = 20.0, UMin = -5.0, UMax = 5.0 };
            var yTrace = new double[600];
            for (int i = 0; i < yTrace.Length; i++)
            {
                double u = pid.Update(1.0, plant.Y, dt);
                yTrace[i] = plant.Step(u, dt);
            }
            StepResponse sr = StepMetrics.Analyze(yTrace, dt, 1.0);
            SelfTest.Check(sr.OvershootPct < 15.0 && Math.Abs(sr.SteadyStateError) < 0.02,
                "LX-30: Closed-loop 2nd-order PID overshoot < 15% and steady-state error < 2%");
        }

        private static void TestSafetyTelemetryAndRenderer()
        {
            var safety = new RobotSafetyProfile
            {
                JointMinDeg = new[] { -90.0, -90.0 },
                JointMaxDeg = new[] { 90.0, 90.0 },
                MaxVelocityDegPerSec = new[] { 100.0, 100.0 },
                LastSafeOutput = new[] { 2.5, -1.5 }
            };
            SafetyCheckResult limFail = safety.CheckJointCommand(new[] { 120.0, 0.0 }, new[] { 85.0, 0.0 }, 0.5);
            SelfTest.Check(!limFail.Allowed && limFail.StatusFlags == RobotStatusFlags.JointLimit,
                "LX-30: Soft joint limit blocks > 90 deg");

            SafetyCheckResult velFail = safety.CheckJointCommand(new[] { 80.0, 0.0 }, new[] { 0.0, 0.0 }, 0.1);
            SelfTest.Check(!velFail.Allowed && velFail.StatusFlags == RobotStatusFlags.VelocityLimit,
                "LX-30: Velocity limit blocks > 180 deg/s");

            safety.TriggerEStop();
            SafetyCheckResult estopRes = safety.CheckJointCommand(new[] { 10.0, 10.0 }, new[] { 9.0, 9.0 }, 0.1);
            SelfTest.Check(!estopRes.Allowed && estopRes.StatusFlags == RobotStatusFlags.EStop
                && safety.LastSafeOutput[0] == 0.0 && safety.LastSafeOutput[1] == 0.0,
                "LX-30: E-Stop immediately zeros outputs and blocks motion");

            var log = new RobotTelemetryLog();
            log.Frames.Add(new RobotFrame
            {
                Timestamp = 0.01,
                JointAngles = new[] { 0.5, -0.25 },
                CartesianPos = new[] { 0.4, 0.15 },
                PidError = new[] { 0.02 },
                PidOutput = new[] { 0.8 },
                StatusFlags = RobotStatusFlags.None
            });
            string json = log.ToJson();
            RobotTelemetryLog back = RobotTelemetryLog.FromJson(json);
            SelfTest.Check(back.Frames.Count == 1 && Math.Abs(back.Frames[0].JointAngles[0] - 0.5) < 1e-9,
                "LX-30: Telemetry JSON round-trip");
            SelfTest.Check(log.ToCsv().Contains("0.01,0.5,-0.25"), "LX-30: Telemetry CSV export");

            var r = new NullRobotSceneRenderer();
            r.SetLinkLengths(new[] { 0.3, 0.25 });
            r.UpdateJoints(new[] { 0.2, -0.3 });
            r.Invalidate();
            SelfTest.Check(r.InvalidateCount == 1 && r.LastAngles.Length == 2, "LX-30: IRobotSceneRenderer contract");
        }

        private static void TestPipelineGraph()
        {
            var g = new PipelineGraph();
            var src = new SignalSourceNode { Id = "n1", Label = "Src", SampleRateHz = 10000.0 };
            var sig = new double[512];
            for (int i = 0; i < sig.Length; i++)
                sig[i] = Math.Sin(2.0 * Math.PI * 100.0 * i / 10000.0) + 0.5 * Math.Sin(2.0 * Math.PI * 3500.0 * i / 10000.0);
            src.SignalSamples = sig;

            var lpf = new LowPassFilterNode { Id = "n2", Label = "LPF", CutoffHz = 500.0, Order = 4 };
            var sink = new ChartSinkNode { Id = "n3", Label = "Chart" };
            g.Nodes.Add(src); g.Nodes.Add(lpf); g.Nodes.Add(sink);
            g.Edges.Add(new PipelineEdge { SourceId = "n1", TargetId = "n2" });
            g.Edges.Add(new PipelineEdge { SourceId = "n2", TargetId = "n3" });

            Dictionary<string, NodeData> outs = g.ExecuteAsync(CancellationToken.None).GetAwaiter().GetResult();
            SelfTest.Check(outs.ContainsKey("n3") && sink.CapturedResult.Samples.Length == 512,
                "LX-06: Pipeline Source -> LowPassFilter -> ChartSink executes");

            // JSON round-trip
            string json = g.ToJson();
            PipelineGraph g2 = PipelineGraph.FromJson(json);
            SelfTest.Check(g2.Nodes.Count == 3 && g2.Edges.Count == 2, "LX-06: Pipeline JSON round-trip");

            // Cycle detection
            g.Edges.Add(new PipelineEdge { SourceId = "n3", TargetId = "n1" });
            bool caughtCycle = false;
            try { g.TopologicalSort(); }
            catch (InvalidOperationException) { caughtCycle = true; }
            SelfTest.Check(caughtCycle, "LX-06: Cycle A->B->C->A rejected");

            // CancellationToken
            var cts = new CancellationTokenSource();
            cts.Cancel();
            bool caughtCancel = false;
            try { g2.ExecuteAsync(cts.Token).GetAwaiter().GetResult(); }
            catch (OperationCanceledException) { caughtCancel = true; }
            SelfTest.Check(caughtCancel, "LX-06: Pipeline respects CancellationToken");
        }

        private static void TestBusHealthAndEventBus()
        {
            NavigationRequest received = null;
            Action<NavigationRequest> handler = req => { received = req; };
            CrossWindowEventBus.NavigationRequested += handler;
            try
            {
                CrossWindowEventBus.NavigateTo(4200, "CAN", 0.042, "CRC error");
                SelfTest.Check(received != null && received.SampleIndex == 4200 && received.SourceWindow == "CAN",
                    "LX-14: CrossWindowEventBus delivers navigation event");
            }
            finally
            {
                CrossWindowEventBus.NavigationRequested -= handler;
            }

            Verdict bad = BusHealthMetrics.EvaluateBusHealth(new CanSessionStats { TotalFrames = 100, ErrorFrames = 100 }, null);
            Verdict good = BusHealthMetrics.EvaluateBusHealth(new CanSessionStats { TotalFrames = 1000, ErrorFrames = 0, BusLoadPct = 20.0 }, null);
            SelfTest.Check(bad.Status == VerdictStatus.Fail && good.Status == VerdictStatus.Pass,
                "LX-14: BusHealthMetrics Fail at 100% errors, Pass at 0% errors");

            // Regression (Round-2): Phase 4 & Phase 5 fixes
            IkResult2Link smallIk = KinematicsEngine2Link.TryIk(0.01, 0.01, 0.01, 0.01, elbowUp: true);
            IkResult2Link nanIk = KinematicsEngine2Link.TryIk(0.3, 0.2, double.NaN, 0.1, elbowUp: true);
            SelfTest.Check(smallIk.Reachable && !smallIk.IsSingular && !nanIk.Reachable,
                "LX-30b: Scale-invariant IK singularity & NaN input rejection");

            var safety2 = new RobotSafetyProfile
            {
                JointMinDeg = new[] { -180.0, -180.0 },
                JointMaxDeg = new[] { 180.0, 180.0 },
                MaxVelocityDegPerSec = new[] { 100.0, 100.0 }
            };
            SafetyCheckResult nanSafe = safety2.CheckJointCommand(new[] { double.NaN, 0.0 }, new[] { 10.0, 0.0 }, 0.1);
            SafetyCheckResult wrapBypass = safety2.CheckJointCommand(new[] { 179.0, 0.0 }, new[] { -179.0, 0.0 }, 0.1);
            SelfTest.Check(!nanSafe.Allowed && !double.IsNaN(nanSafe.ClampedCommandDeg[0])
                && !wrapBypass.Allowed && wrapBypass.StatusFlags == RobotStatusFlags.VelocityLimit,
                "LX-30c: Safety gate rejects NaN and rejects -179->+179 linear travel without %360 shortcut");

            var pOnly = new PidController { Kp = 2.0, Ki = 0.0, Kd = 0.0, UMin = -10.0, UMax = 10.0 };
            double uFirst = pOnly.Update(1.0, 0.0, 0.01);
            StepResponse negStep = StepMetrics.Analyze(new[] { 0.0, -0.5, -1.2, -1.0, -1.0 }, 0.01, -1.0);
            SelfTest.Check(Math.Abs(uFirst - 2.0) < 1e-12 && Math.Abs(negStep.OvershootPct - 20.0) < 1e-6,
                "LX-30d: PID first step is non-zero Kp*e and StepMetrics measures negative step overshoot");

            var multiIn = new PipelineGraph();
            var sA = new SignalSourceNode { Id = "sA", SignalSamples = new[] { 1.0, 2.0 } };
            var sB = new SignalSourceNode { Id = "sB", SignalSamples = new[] { 3.0, 4.0 } };
            var f1 = new LowPassFilterNode { Id = "f1", CutoffHz = 1000.0 };
            multiIn.Nodes.Add(sA); multiIn.Nodes.Add(sB); multiIn.Nodes.Add(f1);
            multiIn.Edges.Add(new PipelineEdge { SourceId = "sA", TargetId = "f1" });
            multiIn.Edges.Add(new PipelineEdge { SourceId = "sB", TargetId = "f1" });
            bool caughtFanIn = false;
            try { multiIn.ExecuteAsync(CancellationToken.None).GetAwaiter().GetResult(); }
            catch (InvalidOperationException) { caughtFanIn = true; }
            SelfTest.Check(caughtFanIn, "LX-06b: PipelineGraph rejects multiple incoming edges into a single-input node");
        }
    }
}
