using System;
using Enf.OcsFFT.Core.Lab.Domain;
using static Enf.OcsFFT.Core.SwitchReviewFixture;

namespace Enf.OcsFFT.Core
{
    internal static class SwitchPoseValueReviewTests
    {
        public static void Run()
        {
            ExactActuator();
            PoleBounds();
            AngleBounds();
            NonfiniteAngles();
            NormalizedBounds();
            NonfinitePositions();
            CentreRetention();
            ContactIdentity();
            ContactCoordinates();
            OpenContact();
            ClosedContact();
            SnapshotPush();
            SnapshotSlide();
            SnapshotToggle();
            SnapshotRotary();
            SnapshotBank();
            SnapshotReed();
        }
        private static SwitchActuatorPose Pose(int pole = 0, double angle = 0, double normalized = 0)
        {
            return new SwitchActuatorPose(pole, new SwitchPoint(.001, .002, .003), angle, normalized);
        }
        private static void ExactActuator()
        {
            var p = Pose(2, .75, .5);
            Check(p.Pole == 2, "actuator pose retains explicit pole");
            Check(p.AngleRadians == .75, "actuator pose retains explicit angle");
            Check(p.NormalizedPosition == .5, "actuator pose retains explicit normalized position");
        }
        private static void PoleBounds()
        {
            Reject(() => Pose(-1), "negative actuator pole refused");
            Reject(() => Pose(8), "ninth actuator pole refused");
            Check(Pose(0).Pole == 0, "first supported actuator pole retained");
            Check(Pose(7).Pole == 7, "last supported actuator pole retained");
        }
        private static void AngleBounds()
        {
            Check(Pose(angle: -2 * Math.PI).AngleRadians == -2 * Math.PI, "negative full turn endpoint retained");
            Check(Pose(angle: 2 * Math.PI).AngleRadians == 2 * Math.PI, "positive full turn endpoint retained");
            Reject(() => Pose(angle: -2 * Math.PI - .001), "angle below retained full-turn support refused");
            Reject(() => Pose(angle: 2 * Math.PI + .001), "angle above retained full-turn support refused");
        }
        private static void NonfiniteAngles()
        {
            Reject(() => Pose(angle: double.NaN), "NaN actuator angle refused");
            Reject(() => Pose(angle: double.PositiveInfinity), "positive infinite actuator angle refused");
            Reject(() => Pose(angle: double.NegativeInfinity), "negative infinite actuator angle refused");
        }
        private static void NormalizedBounds()
        {
            Check(Pose(normalized: 0).NormalizedPosition == 0, "normalized lower endpoint retained");
            Check(Pose(normalized: 1).NormalizedPosition == 1, "normalized upper endpoint retained");
            Reject(() => Pose(normalized: -double.Epsilon), "negative normalized subnormal refused");
            Reject(() => Pose(normalized: 1.000001), "normalized pose cannot exceed declared travel");
        }
        private static void NonfinitePositions()
        {
            Reject(() => Pose(normalized: double.NaN), "NaN normalized position refused");
            Reject(() => Pose(normalized: double.PositiveInfinity), "infinite normalized position refused");
            Reject(() => Pose(normalized: double.NegativeInfinity), "negative infinite normalized position refused");
        }
        private static void CentreRetention()
        {
            var p = Pose();
            Check(p.Centre.X == .001, "pose centre x retained in metres");
            Check(p.Centre.Y == .002, "pose centre y retained in metres");
            Check(p.Centre.Z == .003, "pose centre z retained in metres");
        }
        private static void ContactIdentity()
        {
            var p = new SwitchPoint(0, 0, 0);
            Reject(() => new SwitchContactPose(null, p, p, p, true), "null contact pose route refused");
            Reject(() => new SwitchContactPose("bad route", p, p, p, true), "whitespace contact pose route refused");
            Reject(() => new SwitchContactPose(new string('r', 121), p, p, p, true), "oversized contact pose route refused");
            Check(new SwitchContactPose(new string('r', 120), p, p, p, true).RouteId.Length == 120, "maximum route id accepted by pose");
        }
        private static void ContactCoordinates()
        {
            var common = new SwitchPoint(.001, 0, 0);
            var fixedPoint = new SwitchPoint(.002, 0, 0);
            var moving = new SwitchPoint(.002, 0, .001);
            var p = new SwitchContactPose("route", common, fixedPoint, moving, false);
            Check(p.Common.X == .001, "contact pose retains independent common anchor");
            Check(p.FixedContact.X == .002, "contact pose retains independent fixed anchor");
            Check(p.MovingContact.Z == .001, "contact pose retains explicit raised moving anchor");
        }
        private static void OpenContact()
        {
            var p = new SwitchPoint(0, 0, 0);
            var q = new SwitchPoint(0, 0, .001);
            var c = new SwitchContactPose("route", p, p, q, false);
            Check(!c.Closed, "explicit open contact state retained");
            Check(c.MovingContact.Distance(c.FixedContact) == .001, "open contact geometry distinct from fixed contact");
        }
        private static void ClosedContact()
        {
            var p = new SwitchPoint(.001, .002, .003);
            var c = new SwitchContactPose("route", p, p, p, true);
            Check(c.Closed, "explicit closed contact state retained");
            Check(c.MovingContact.Distance(c.FixedContact) == 0, "closed moving and fixed endpoint can coincide");
        }
        private static SwitchGeometrySnapshot Snapshot(SwitchPackageStyle style, int poles = 1, int positions = 2)
        {
            var a = SwitchEducationalFactory.Create(style, poles, positions);
            var p = new SwitchActuationPlan(a.Electrical, a.Bounce, SwitchEducationalFactory.ExampleCommands(a.Electrical));
            return new SwitchGeometrySnapshot(a.Physical, p, p.EndSeconds, true);
        }
        private static void SnapshotPush()
        {
            var g = Snapshot(SwitchPackageStyle.PushButton);
            Check(g.Actuators.Count == 1, "push package has one gang actuator");
            Check(g.Actuators[0].NormalizedPosition == 0, "released push snapshot at normalized rest");
            Check(g.Actuators[0].AngleRadians == 0, "push travel does not invent rotation");
        }
        private static void SnapshotSlide()
        {
            var g = Snapshot(SwitchPackageStyle.Slide);
            Check(g.Actuators[0].AngleRadians == 0, "slide snapshot does not invent angular motion");
            Check(g.Actuators[0].Centre.Y == 0, "slide actuator stays in retained centre plane");
            Check(g.Actuators[0].Centre.X < 0, "slide rest occupies declared negative x endpoint");
        }
        private static void SnapshotToggle()
        {
            var g = Snapshot(SwitchPackageStyle.Toggle);
            Check(g.Actuators[0].AngleRadians < 0, "toggle rest uses negative half-angle");
            Check(g.Actuators[0].Centre.X == 0, "gang toggle centred on retained package");
            Check(g.Actuators[0].NormalizedPosition == 0, "toggle example complete cycle ends rest");
        }
        private static void SnapshotRotary()
        {
            var g = Snapshot(SwitchPackageStyle.Rotary, positions: 8);
            Check(g.Actuators[0].AngleRadians == 0, "rotary final rest at zero angle");
            Check(g.Contacts.Count == 8, "rotary snapshot retains eight explicit contact routes");
            Check(g.Actuators[0].NormalizedPosition == 0, "eight-way example returns actual rest");
        }
        private static void SnapshotBank()
        {
            var g = Snapshot(SwitchPackageStyle.DipBank, poles: 8);
            Check(g.Actuators.Count == 8, "bank snapshot retains one actuator per pole");
            Check(g.Actuators[7].Pole == 7, "last bank pose keeps actual pole identity");
            Check(g.Actuators[7].NormalizedPosition == 1, "last commanded bank pole remains selected");
        }
        private static void SnapshotReed()
        {
            var g = Snapshot(SwitchPackageStyle.GlassReed);
            Check(g.Actuators[0].Centre.Z == 0, "reed visualization remains within envelope centre");
            Check(g.Actuators[0].AngleRadians == 0, "field action cannot create push-lever rotation");
            Check(g.Actuators[0].NormalizedPosition == 0, "reed final zero field releases normalized state");
        }
    }
}
