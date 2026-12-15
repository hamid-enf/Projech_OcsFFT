using System;
using System.Linq;
using Enf.OcsFFT.Core.Lab.Domain;
using static Enf.OcsFFT.Core.SwitchReviewFixture;

namespace Enf.OcsFFT.Core
{
    internal static class SwitchGeometryAuthorityReviewTests
    {
        public static void Run()
        {
            ActualPackage();
            ActualPlan();
            NullPackage();
            NullPlan();
            TerminalBinding();
            PushTravel();
            PushCentre();
            SlideEndpoints();
            ToggleEndpoints();
            RotaryEndpoints();
            BankCentres();
            BankIndependence();
            ContactAnchor();
            ClosedMovingPoint();
            OpenMovingPoint();
            RightSidedContact();
            LeftSidedContact();
            SnapshotReadOnly();
        }
        private static SwitchActuationPlan ToOne(SwitchEducationalAssembly a)
        {
            SwitchActuationCommand command;
            if (a.Electrical.Action == ContactSwitchAction.Momentary)
                command = Act("press", .02, SwitchCommandKind.Press);
            else
                command = Select("select", .02, 1);
            return new SwitchActuationPlan(a.Electrical, a.Bounce, new[] { command });
        }
        private static void ActualPackage()
        {
            var a = SwitchEducationalFactory.Create(SwitchPackageStyle.Toggle);
            var p = ToOne(a);
            var g = new SwitchGeometrySnapshot(a.Physical, p, 0);
            Check(ReferenceEquals(g.Package, a.Physical), "geometry bound to actual independent package instance");
            Check(g.Seconds == 0, "geometry retains actual requested physical clock");
        }
        private static void ActualPlan()
        {
            var a = SwitchEducationalFactory.Create(SwitchPackageStyle.Toggle);
            var p = ToOne(a);
            var g = new SwitchGeometrySnapshot(a.Physical, p, p.EndSeconds);
            Check(ReferenceEquals(g.Plan, p), "geometry bound to actual retained plan not reconstructed lookalike");
            Check(g.Plan.Model.PositionCount == 2, "geometry cannot alter electrical position inventory");
        }
        private static void NullPackage()
        {
            Reject(() => new SwitchGeometrySnapshot(null, Plan(), 0), "missing package cannot infer dimensions from contact topology");
        }
        private static void NullPlan()
        {
            var a = SwitchEducationalFactory.Create(SwitchPackageStyle.Toggle);
            Reject(() => new SwitchGeometrySnapshot(a.Physical, null, 0), "missing plan cannot infer educational actuation");
        }
        private static void TerminalBinding()
        {
            var a = SwitchEducationalFactory.Create(SwitchPackageStyle.Toggle);
            var other = SwitchEducationalFactory.Create(SwitchPackageStyle.PushButton);
            Reject(() => new SwitchGeometrySnapshot(other.Physical, ToOne(a), 0), "geometry cannot bind two-terminal body to three-terminal selector");
        }
        private static void PushTravel()
        {
            var a = SwitchEducationalFactory.Create(SwitchPackageStyle.PushButton);
            var p = ToOne(a);
            var rest = new SwitchGeometrySnapshot(a.Physical, p, 0);
            var down = new SwitchGeometrySnapshot(a.Physical, p, p.EndSeconds);
            Near(rest.Actuators[0].Centre.Z - down.Actuators[0].Centre.Z, a.Electrical["travelMetres"].Typ, "push displacement exactly retained electrical travel");
            Check(down.Actuators[0].NormalizedPosition == 1, "pressed push geometry reaches normalized endpoint");
        }
        private static void PushCentre()
        {
            var a = SwitchEducationalFactory.Create(SwitchPackageStyle.PushButton);
            var p = ToOne(a);
            var g = new SwitchGeometrySnapshot(a.Physical, p, 0);
            Check(g.Actuators[0].Centre.X == 0, "gang push actuator centred in x");
            Check(g.Actuators[0].Centre.Y == 0, "gang push actuator centred in y");
            Near(g.Actuators[0].Centre.Z, (a.Physical.Height + a.Physical.ActuatorHeight) / 2, "push rest centre derived from actual independent body dimensions");
        }
        private static void SlideEndpoints()
        {
            var a = SwitchEducationalFactory.Create(SwitchPackageStyle.Slide);
            var p = ToOne(a);
            var first = new SwitchGeometrySnapshot(a.Physical, p, 0);
            var last = new SwitchGeometrySnapshot(a.Physical, p, p.EndSeconds);
            Near(last.Actuators[0].Centre.X - first.Actuators[0].Centre.X, (a.Physical.Length - a.Physical.ActuatorLength) * .6, "slide range derives from independent retained body and actuator lengths");
            Check(last.Actuators[0].AngleRadians == 0, "slide displacement never invents angular travel");
        }
        private static void ToggleEndpoints()
        {
            var a = SwitchEducationalFactory.Create(SwitchPackageStyle.Toggle);
            var p = ToOne(a);
            var first = new SwitchGeometrySnapshot(a.Physical, p, 0);
            var last = new SwitchGeometrySnapshot(a.Physical, p, p.EndSeconds);
            Check(first.Actuators[0].AngleRadians == -a.Physical.ActuatorAngleRadians / 2, "toggle rest at retained negative half angle");
            Check(last.Actuators[0].AngleRadians == a.Physical.ActuatorAngleRadians / 2, "toggle selection at retained positive half angle");
        }
        private static void RotaryEndpoints()
        {
            var a = SwitchEducationalFactory.Create(SwitchPackageStyle.Rotary, positions: 8);
            var p = new SwitchActuationPlan(a.Electrical, a.Bounce, new[] { Select("last", .02, 7) });
            var g = new SwitchGeometrySnapshot(a.Physical, p, p.EndSeconds);
            Check(g.Actuators[0].NormalizedPosition == 1, "last rotary index normalizes by actual position count minus one");
            Check(g.Actuators[0].AngleRadians == a.Physical.ActuatorAngleRadians, "last rotary index reaches complete retained angular travel");
        }
        private static void BankCentres()
        {
            var a = SwitchEducationalFactory.Create(SwitchPackageStyle.DipBank, poles: 4);
            var p = new SwitchActuationPlan(a.Electrical, a.Bounce, Array.Empty<SwitchActuationCommand>());
            var g = new SwitchGeometrySnapshot(a.Physical, p, 0);
            Check(g.Actuators.Count == 4, "bank geometry declares independent actuator for each pole");
            Check(Math.Abs(g.Actuators.Sum(x => x.Centre.X)) < 1e-14, "evenly spaced bank actuators centred as a group within coordinate roundoff");
            Check(g.Actuators.Select(x => x.Centre.X).Distinct().Count() == 4, "bank actuator centres not visually collapsed");
        }
        private static void BankIndependence()
        {
            var a = SwitchEducationalFactory.Create(SwitchPackageStyle.DipBank, poles: 2);
            var p = new SwitchActuationPlan(a.Electrical, a.Bounce, new[] { Select("second", .02, 1, 1) });
            var g = new SwitchGeometrySnapshot(a.Physical, p, p.EndSeconds);
            Check(g.Actuators[0].NormalizedPosition == 0, "unselected bank actuator remains at rest");
            Check(g.Actuators[1].NormalizedPosition == 1, "selected bank actuator reaches commanded endpoint");
            Check(g.Actuators[0].Centre.Y < g.Actuators[1].Centre.Y, "independent bank y offsets reflect actual separate positions");
        }
        private static void ContactAnchor()
        {
            var a = SwitchEducationalFactory.Create(SwitchPackageStyle.Toggle);
            var g = new SwitchGeometrySnapshot(a.Physical, ToOne(a), 0);
            foreach (var c in g.Contacts)
            {
                var route = a.Electrical.Routes.Single(r => r.Id == c.RouteId);
                Check(c.Common.Distance(a.Physical.Pin(route.CommonPin).BodyAnchor) == 0, "contact common anchor binds by terminal identity");
                Check(c.FixedContact.Distance(a.Physical.Pin(route.ThrowPin).BodyAnchor) == 0, "fixed contact anchor binds by actual throw identity");
            }
        }
        private static void ClosedMovingPoint()
        {
            var a = SwitchEducationalFactory.Create(SwitchPackageStyle.Toggle);
            var p = ToOne(a);
            var g = new SwitchGeometrySnapshot(a.Physical, p, p.EndSeconds, true);
            var c = g.Contacts.Single(x => x.Closed);
            Check(c.MovingContact.Distance(c.FixedContact) == 0, "closed illustrative moving contact coincides with actual fixed anchor");
            Check(c.RouteId == Route(a.Electrical, 1), "closed geometry attributed to actual selected throw");
        }
        private static void OpenMovingPoint()
        {
            var a = SwitchEducationalFactory.Create(SwitchPackageStyle.Toggle);
            var g = new SwitchGeometrySnapshot(a.Physical, ToOne(a), 0);
            var c = g.Contacts.Single(x => !x.Closed);
            Near(c.MovingContact.Z - c.FixedContact.Z, a.Physical.Height * .22, "open illustrative contact raised by retained body-height fraction");
            Check(c.MovingContact.X == c.FixedContact.X, "open illustration cannot remap x contact anchor");
        }
        private static void RightSidedContact()
        {
            var a = SwitchEducationalFactory.Create(SwitchPackageStyle.Toggle);
            var p = ToOne(a);
            var e = p.Edges.First();
            var g = new SwitchGeometrySnapshot(a.Physical, p, e.Seconds, true);
            Check(g.Contacts.Single(c => c.RouteId == e.RouteId).Closed == e.ClosedAfter, "explicit right-sided geometry includes boundary edge");
        }
        private static void LeftSidedContact()
        {
            var a = SwitchEducationalFactory.Create(SwitchPackageStyle.Toggle);
            var p = ToOne(a);
            var e = p.Edges.First();
            var g = new SwitchGeometrySnapshot(a.Physical, p, e.Seconds);
            Check(g.Contacts.Single(c => c.RouteId == e.RouteId).Closed != e.ClosedAfter, "default geometry matches left-sided solver boundary convention");
        }
        private static void SnapshotReadOnly()
        {
            var source = Document();
            string before = source.ToJson();
            new SwitchGeometrySnapshot(source.Assembly.Physical, source.Plan, .03, true);
            Check(source.ToJson() == before, "snapshot creation cannot mutate retained portable experiment");
        }
    }
}
