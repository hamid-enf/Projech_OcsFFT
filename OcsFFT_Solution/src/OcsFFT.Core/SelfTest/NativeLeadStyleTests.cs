using System;
using System.Linq;
using Enf.OcsFFT.Core.Lab.Domain;
using Enf.OcsFFT.Core.Lab.Editing;
using static Enf.OcsFFT.Core.CarrierBoundaryFixture;
using static Enf.OcsFFT.Core.WorkbenchCommandFixture;
using static Enf.OcsFFT.Core.NativeReviewFixture;

namespace Enf.OcsFFT.Core
{
    internal static class NativeLeadStyleTests
    {
        public static void Run()
        {
            DeclaredStyleMatrix();
            ReflectionSymmetry();
            DiameterRadius();
            MinimumFreeLeg();
            LargeLeadFreeLeg();
            ThreeTerminalMiddle();
            MultiTerminalInventory();
            RigidTransform();
            WholeTurnGeometry();
            VisualStateIndependence();
        }
        private static NativeLeadGeometry Create(PartFootprint footprint, Placement pose, int index = 0)
        {
            return NativeLeadGeometry.Create(Native().Graph.Component(Owner), footprint, pose, index);
        }
        private static void DeclaredStyleMatrix()
        {
            foreach(FootprintStyle style in Enum.GetValues(typeof(FootprintStyle)))
            {
                var f = ExteriorMeshFixture.Footprint(style);
                var pose = new Placement(.2, .1, .04, .7);
                var lead = Create(f, pose);
                Check(lead.Path.Count >= 2 && lead.Path.Count <= 3, "every declared exterior style has bounded native lead path: " + style);
                Check(lead.Contact == NativeLeadContactDisplay.Free, "style-only free metal path cannot claim actual seat: " + style);
                Check(lead.Length > 0 && double.IsFinite(lead.Length), "every declared style has finite metal length: " + style);
                Check(lead.Path.All(p => double.IsFinite(p.X) && double.IsFinite(p.Y) && double.IsFinite(p.Z)), "declared style has finite exterior points: " + style);
                Near(lead.Radius, f.LeadDiameterM / 2, "declared style metal radius retained: " + style);
                Check(lead.Tip.Z < lead.BodyExit.Z, "free exterior terminal extends below exit: " + style);
            }
        }
        private static void ReflectionSymmetry()
        {
            var f = ExteriorMeshFixture.Footprint(FootprintStyle.Axial);
            var pose = new Placement(.2, .1, .04, 0);
            var a = Create(f, pose, 0);
            var b = Create(f, pose, 1);
            Near(a.BodyExit.X + b.BodyExit.X, 2 * pose.X, "axial body exits reflect around package centre");
            Near(a.Tip.X + b.Tip.X, 2 * pose.X, "axial tips reflect around package centre");
            Near(a.Length, b.Length, "symmetric axial free leads have equal metal length");
            Near(a.Tip.Z, b.Tip.Z, "symmetric free tips terminate at same relative height");
        }
        private static void DiameterRadius()
        {
            var f = new PartFootprint("diameter.fixture", FootprintStyle.RadialBox, .008, .004, .01, .01, .0008);
            var lead = Create(f, new Placement(.2, .1, .04, 0));
            Near(lead.Radius, .0004, "lead radius is half declared diameter, not full diameter");
            Check(lead.Radius > 0 && lead.Radius < f.PinPitchM / 2, "metal radius never consumes terminal span");
        }
        private static void MinimumFreeLeg()
        {
            var f = new PartFootprint("thin.lead.fixture", FootprintStyle.RadialBox, .008, .004, .01, .01, .0001);
            var lead = Create(f, new Placement(.2, .1, .04, 0));
            Near(lead.Path[lead.Path.Count - 2].Z - lead.Tip.Z, NativeLeadGeometry.MinimumFreeLeg, "thin free leg obeys visual minimum not package altitude");
            var high = Create(f, new Placement(.2, .1, .14, 0));
            Near(high.Length, lead.Length, "thin lead minimum does not grow with package height above bench");
        }
        private static void LargeLeadFreeLeg()
        {
            var f = new PartFootprint("thick.lead.fixture", FootprintStyle.RadialBox, .008, .004, .01, .01, .001);
            var lead = Create(f, new Placement(.2, .1, .04, 0));
            Near(lead.Path[lead.Path.Count - 2].Z - lead.Tip.Z, .004, "thicker native terminal has four-diameter free insertion leg");
            Check(lead.Length < .03, "thick free terminal remains local package geometry");
        }
        private static void ThreeTerminalMiddle()
        {
            var source = Native("potentiometer.rotary.educational");
            var lead = Lead(source, index: 1);
            var pose = Pose(source);
            Near(lead.BodyExit.X, pose.X, "middle pot lead exits body centre x");
            Near(lead.BodyExit.Y, pose.Y, "middle pot lead exits body centre y");
            Near(lead.Tip.X, pose.X, "middle pot lead terminal axis x");
            Near(lead.Tip.Y, pose.Y, "middle pot lead terminal axis y");
            Check(lead.Path.Count == 2, "collinear pot middle lead has no duplicate zero-length bend");
        }
        private static void MultiTerminalInventory()
        {
            var source = Native();
            var pins = Enumerable.Range(0, 64).Select(i => new PinDefinition("terminal" + i, PinElectricalType.Passive, i + 1)).ToArray();
            source.Graph.SetPins(Owner, pins);
            var component = source.Graph.Component(Owner);
            var f = ExteriorMeshFixture.Footprint();
            double previous = double.NegativeInfinity;
            for(int index = 0; index < pins.Length; index++)
            {
                var lead = NativeLeadGeometry.Create(component, f, new Placement(.2, .1, .04, 0), index);
                Check(lead.Tip.X > previous, "bounded native lead inventory preserves strictly ordered terminal axes");
                Check(lead.Pin == PinId.Of(Owner, pins[index].Name), "large native display inventory never reuses a terminal pick id");
                previous = lead.Tip.X;
            }
        }
        private static void RigidTransform()
        {
            var f = ExteriorMeshFixture.Footprint();
            var origin = Create(f, new Placement(0, 0, .04, 0));
            var pose = new Placement(.2, -.1, .04, .7);
            var moved = Create(f, pose);
            Near(moved.Tip.X, pose.X + origin.Tip.X * Math.Cos(.7), "free tip follows rigid package rotation x");
            Near(moved.Tip.Y, pose.Y + origin.Tip.X * Math.Sin(.7), "free tip follows rigid package rotation y");
            Near(moved.Length, origin.Length, "rigid package rotation preserves exterior metal length");
        }
        private static void WholeTurnGeometry()
        {
            var f = ExteriorMeshFixture.Footprint();
            var a = Create(f, new Placement(.2, .1, .04, .3));
            var b = Create(f, new Placement(.2, .1, .04, .3 + 2 * Math.PI));
            Near(a.Tip.X, b.Tip.X, "whole turn preserves free lead tip x");
            Near(a.Tip.Y, b.Tip.Y, "whole turn preserves free lead tip y");
            Near(a.BodyExit.X, b.BodyExit.X, "whole turn preserves body exit x");
            Near(a.Length, b.Length, "whole turn preserves metal path length");
        }
        private static void VisualStateIndependence()
        {
            var source = Native();
            var before = Lead(source);
            source.Scope.SetHold(true);
            var after = Lead(source);
            Near(before.Tip.Z, after.Tip.Z, "live acquisition hold cannot change package metal geometry");
            Near(before.Length, after.Length, "live acquisition hold cannot stretch a free lead");
            Check(source.Scope.Hold, "geometry extraction cannot mutate live hold state");
        }
    }
}
