using System;
using System.Linq;
using Enf.OcsFFT.Core.Lab.Domain;
using static Enf.OcsFFT.Core.SwitchReviewFixture;

namespace Enf.OcsFFT.Core
{
    internal static class SwitchPinGeometryReviewTests
    {
        public static void Run()
        {
            Identity();
            DiameterLower();
            DiameterUpper();
            NonfiniteDiameter();
            ExposedZero();
            ExposedTooShort();
            ExposedExactDiameter();
            AnchorOutsideX();
            AnchorOutsideY();
            AnchorOutsideZ();
            DuplicatePinIdentity();
            MissingPinBinding();
            ExtraPinBinding();
            ForeignPinBinding();
            EndpointCollision();
            RetainedPinOrder();
            DefensiveInventory();
            PhysicalLookup();
            IndependentEndpoints();
            ImmutableCoordinates();
        }
        private static SwitchPackagePin Pin(string id = "pin", double diameter = .0006, double length = .006)
        {
            return new SwitchPackagePin(id, new SwitchPoint(0, 0, 0), new SwitchPoint(0, 0, -length), diameter);
        }
        private static void Identity()
        {
            Reject(() => Pin(null), "physical pin id cannot be missing");
            Reject(() => Pin("pin 1"), "physical pin id cannot carry whitespace");
            Check(Pin(new string('p', 120)).Id.Length == 120, "maximum explicit physical terminal identity retained");
        }
        private static void DiameterLower()
        {
            Reject(() => Pin(diameter: 0), "zero terminal diameter refused");
            Reject(() => Pin(diameter: 1e-6), "diameter below geometric support refused");
            Check(Pin(diameter: 1e-5).Diameter == 1e-5, "minimum supported terminal diameter retained");
        }
        private static void DiameterUpper()
        {
            Reject(() => Pin(diameter: .020001, length: .1), "diameter above geometric support refused");
            Check(Pin(diameter: .02, length: .1).Diameter == .02, "maximum supported terminal diameter retained with sufficient exposed length");
        }
        private static void NonfiniteDiameter()
        {
            Reject(() => Pin(diameter: double.NaN), "NaN terminal diameter refused");
            Reject(() => Pin(diameter: double.PositiveInfinity), "infinite terminal diameter refused");
            Reject(() => Pin(diameter: double.NegativeInfinity), "negative infinite diameter refused");
        }
        private static void ExposedZero()
        {
            Reject(() => Pin(length: 0), "coincident physical terminal endpoints refused");
            Reject(() => Pin(length: double.Epsilon), "subnormal terminal length cannot satisfy finite exposed diameter");
        }
        private static void ExposedTooShort()
        {
            Reject(() => Pin(length: .00059), "exposed terminal length shorter than diameter refused");
            Check(Pin(length: .00061).BodyAnchor.Distance(Pin(length: .00061).TerminalEnd) > .0006, "slightly longer exposed terminal supported");
        }
        private static void ExposedExactDiameter()
        {
            var pin = Pin(length: .0006);
            Check(pin.BodyAnchor.Distance(pin.TerminalEnd) == pin.Diameter, "exposed length exactly equal to diameter accepted");
            Check(pin.TerminalEnd.Z == -.0006, "accepted endpoint not extended by constructor");
        }
        private static void AnchorOutsideX()
        {
            var a = SwitchEducationalFactory.Create(SwitchPackageStyle.Toggle);
            var pins = a.Physical.Pins.ToArray();
            pins[0] = new SwitchPackagePin(pins[0].Id, new SwitchPoint(1, 0, 0), new SwitchPoint(1, 0, -.006), .0006);
            Reject(() => Body(a.Physical, pins), "anchor outside independent body x support refused");
        }
        private static void AnchorOutsideY()
        {
            var a = SwitchEducationalFactory.Create(SwitchPackageStyle.Toggle);
            var pins = a.Physical.Pins.ToArray();
            pins[0] = new SwitchPackagePin(pins[0].Id, new SwitchPoint(0, 1, 0), new SwitchPoint(0, 1, -.006), .0006);
            Reject(() => Body(a.Physical, pins), "anchor outside independent body y support refused");
        }
        private static void AnchorOutsideZ()
        {
            var a = SwitchEducationalFactory.Create(SwitchPackageStyle.Toggle);
            var pins = a.Physical.Pins.ToArray();
            pins[0] = new SwitchPackagePin(pins[0].Id, new SwitchPoint(0, 0, 1), new SwitchPoint(0, 0, 1.006), .0006);
            Reject(() => Body(a.Physical, pins), "anchor outside independent body z support refused");
        }
        private static void DuplicatePinIdentity()
        {
            var a = SwitchEducationalFactory.Create(SwitchPackageStyle.Toggle);
            var pins = a.Physical.Pins.ToArray();
            pins[1] = new SwitchPackagePin(pins[0].Id, pins[1].BodyAnchor, pins[1].TerminalEnd, pins[1].Diameter);
            Reject(() => Body(a.Physical, pins), "duplicate physical identity refused even for distinct retained geometry");
        }
        private static void MissingPinBinding()
        {
            var a = SwitchEducationalFactory.Create(SwitchPackageStyle.Toggle);
            var body = Body(a.Physical, a.Physical.Pins.Take(2));
            Reject(() => body.RequireBinding(a.Electrical), "missing physical throw cannot fall back to first two terminals");
        }
        private static void ExtraPinBinding()
        {
            var a = SwitchEducationalFactory.Create(SwitchPackageStyle.Toggle);
            var extra = new SwitchPackagePin("extra", new SwitchPoint(0, 0, 0), new SwitchPoint(0, 0, -.02), .0006);
            var body = Body(a.Physical, a.Physical.Pins.Concat(new[] { extra }));
            Reject(() => body.RequireBinding(a.Electrical), "extra physical terminal cannot be silently ignored");
        }
        private static void ForeignPinBinding()
        {
            var a = SwitchEducationalFactory.Create(SwitchPackageStyle.Toggle);
            var pins = a.Physical.Pins.ToArray();
            pins[0] = new SwitchPackagePin("foreign", pins[0].BodyAnchor, pins[0].TerminalEnd, pins[0].Diameter);
            var body = Body(a.Physical, pins);
            Reject(() => body.RequireBinding(a.Electrical), "same-size physical inventory with foreign identity cannot bind positionally");
        }
        private static void EndpointCollision()
        {
            var a = SwitchEducationalFactory.Create(SwitchPackageStyle.Toggle);
            var pins = a.Physical.Pins.ToArray();
            pins[1] = new SwitchPackagePin(pins[1].Id, pins[1].BodyAnchor, pins[0].TerminalEnd, pins[1].Diameter);
            Reject(() => Body(a.Physical, pins), "different terminal identities cannot occupy same exposed endpoint");
        }
        private static void RetainedPinOrder()
        {
            var a = SwitchEducationalFactory.Create(SwitchPackageStyle.Toggle);
            var body = Body(a.Physical, a.Physical.Pins.Reverse());
            body.RequireBinding(a.Electrical);
            Check(body.Pins.Select(p => p.Id).SequenceEqual(a.Physical.Pins.Select(p => p.Id).Reverse()), "explicit terminal identity binding does not reorder independent body inventory");
        }
        private static void DefensiveInventory()
        {
            var a = SwitchEducationalFactory.Create(SwitchPackageStyle.Toggle);
            var inputs = a.Physical.Pins.ToList();
            var body = Body(a.Physical, inputs);
            inputs.Clear();
            Check(body.Pins.Count == 3, "package owns physical inventory independently of caller list");
            body.RequireBinding(a.Electrical);
        }
        private static void PhysicalLookup()
        {
            var a = SwitchEducationalFactory.Create(SwitchPackageStyle.Toggle);
            Reject(() => a.Physical.Pin(null), "null physical lookup refused");
            Reject(() => a.Physical.Pin("missing"), "missing physical lookup cannot fall back to first pin");
            Check(ReferenceEquals(a.Physical.Pin(a.Physical.Pins[0].Id), a.Physical.Pins[0]), "physical lookup returns actual retained immutable terminal");
        }
        private static void IndependentEndpoints()
        {
            var a = SwitchEducationalFactory.Create(SwitchPackageStyle.Toggle);
            var pin = a.Physical.Pins[0];
            Check(pin.TerminalEnd.Z < pin.BodyAnchor.Z, "retained exposed end independent of body anchor");
            Check(pin.TerminalEnd.X == pin.BodyAnchor.X, "factory straight terminal retains x coordinate");
            Check(pin.TerminalEnd.Y == pin.BodyAnchor.Y, "factory straight terminal retains y coordinate");
        }
        private static void ImmutableCoordinates()
        {
            var pin = Pin();
            var end = pin.TerminalEnd;
            SwitchPoint.Interpolate(pin.BodyAnchor, end, .5);
            Check(pin.TerminalEnd.Z == -.006, "intermediate point cannot overwrite pin endpoint");
            Check(pin.BodyAnchor.Z == 0, "intermediate point cannot overwrite body anchor");
        }
    }
}
