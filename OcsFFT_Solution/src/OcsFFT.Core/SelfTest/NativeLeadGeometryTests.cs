using System;
using System.Linq;
using Enf.OcsFFT.Core.Lab.Domain;
using static Enf.OcsFFT.Core.CarrierBoundaryFixture;
using static Enf.OcsFFT.Core.WorkbenchCommandFixture;

namespace Enf.OcsFFT.Core
{
    internal static class NativeLeadGeometryTests
    {
        public static void Run()
        {
            FreeLegFollowsHeight();
            FreeLegFollowsTranslation();
            QuarterTurn();
            AxialBodyExit();
            RadialBodyExit();
            RoundDiscExit();
            LeadIdentity();
            DisplayDoesNotEdit();
            ActualSeat();
            DetachedPreview();
            RaisedSavedSeat();
            PathInventory();
            InvalidInventory();
        }
        private static NativeLeadGeometry Lead(LabProject project, Placement pose, int index = 0)
        {
            var component = project.Graph.Component(Owner);
            var footprint = PartLibrary.Resolve(component, project.Values).Footprint;
            return NativeLeadGeometry.Create(component, footprint, pose, index,
                project.BreadboardSeats, project.Breadboards);
        }
        private static void FreeLegFollowsHeight()
        {
            var source = Native();
            source.Placements.TryGet(Owner, out var pose);
            var a = Lead(source, pose);
            pose.Z += .08;
            var b = Lead(source, pose);
            Near(b.Tip.Z - a.Tip.Z, .08, "raising free package raises tip equally instead of stretching to global floor");
            Near(b.Length, a.Length, "free lead length independent of package altitude");
            Check(a.Contact == NativeLeadContactDisplay.Free && b.Contact == NativeLeadContactDisplay.Free, "free lead never claims copper contact");
            Check(!a.Seat.HasValue, "free lead has no fabricated aperture identity");
        }
        private static void FreeLegFollowsTranslation()
        {
            var source = Native();
            source.Placements.TryGet(Owner, out var pose);
            var a = Lead(source, pose);
            pose.X += .03;
            pose.Y -= .04;
            var b = Lead(source, pose);
            Near(b.Tip.X - a.Tip.X, .03, "horizontal free lead translation x");
            Near(b.Tip.Y - a.Tip.Y, -.04, "horizontal free lead translation y");
            Near(b.Length, a.Length, "horizontal translation preserves bent lead length");
        }
        private static void QuarterTurn()
        {
            var source = Native();
            var component = source.Graph.Component(Owner);
            var footprint = PartLibrary.Resolve(component, source.Values).Footprint;
            var pose = new Placement(.2, .1, .03, Math.PI / 2);
            var a = Lead(source, pose);
            Near(a.Tip.X, .2, "rotated inline lead follows body x");
            Near(a.Tip.Y, .1 - footprint.PinPitchM / 2, "rotated first terminal follows negative local end");
        }
        private static void AxialBodyExit()
        {
            var source = Native();
            var component = source.Graph.Component(Owner);
            var footprint = PartLibrary.Resolve(component, source.Values).Footprint;
            var pose = new Placement(.2, .1, .03, 0);
            var a = Lead(source, pose);
            var b = Lead(source, pose, 1);
            Near(a.BodyExit.X, .2 - footprint.BodyLengthM / 2, "axial lead starts at actual left body end not distant terminal axis");
            Near(b.BodyExit.X, .2 + footprint.BodyLengthM / 2, "axial lead starts at actual right body end");
            Near(a.BodyExit.Z, pose.Z, "axial lead starts at body centre height");
            Check(a.Path.Count == 3, "axial exterior has horizontal stub and vertical insertion leg");
            Near(a.Path[1].Z, a.BodyExit.Z, "axial stub remains horizontal");
            Near(a.Path[1].X, a.Tip.X, "axial bend aligns with terminal aperture axis");
        }
        private static void RadialBodyExit()
        {
            var source = Native();
            var component = source.Graph.Component(Owner);
            var footprint = ExteriorMeshFixture.Footprint();
            var pose = new Placement(.2, .1, .03, 0);
            var a = NativeLeadGeometry.Create(component, footprint, pose, 0);
            Near(a.BodyExit.Z, pose.Z - footprint.BodyHeightM / 2, "radial exterior exits closed body underside");
            Check(a.BodyExit.X > pose.X - footprint.BodyLengthM / 2, "radial bent lead attaches within body width");
            Check(a.Tip.Z < a.BodyExit.Z, "free radial leg terminates below underside");
            Check(a.Length >= NativeLeadGeometry.MinimumFreeLeg,
                "free radial lead preserves the declared minimum visible leg length");
        }
        private static void RoundDiscExit()
        {
            var source = Native();
            var component = source.Graph.Component(Owner);
            var footprint = ExteriorMeshFixture.Footprint(FootprintStyle.RadialDisc);
            var pose = new Placement(.2, .1, .03, 0);
            var a = NativeLeadGeometry.Create(component, footprint, pose, 0);
            double x = (a.BodyExit.X - pose.X) / (footprint.BodyLengthM / 2);
            double z = (a.BodyExit.Z - pose.Z) / (footprint.BodyHeightM / 2);
            Near(x * x + z * z, 1, "disc exit follows exterior ellipse, not a severed floating lead");
            Check(z < 0, "disc leads exit lower exterior half");
        }
        private static void LeadIdentity()
        {
            var source = Native();
            source.Placements.TryGet(Owner, out var pose);
            var component = source.Graph.Component(Owner);
            for(int i = 0; i < component.Pins.Count; i++)
            {
                var lead = Lead(source, pose, i);
                Check(lead.Pin == PinId.Of(Owner, component.Pins[i].Name), "lead pick identity retains exact component terminal name");
                Check(lead.Index == i, "display terminal index is explicit");
                Check(lead.Radius > 0 && double.IsFinite(lead.Radius), "lead radius is declared finite physical metal geometry");
                Check(lead.VisualRadius>=lead.Radius
                    &&lead.VisualRadius<=Math.Max(lead.Radius*1.21,.00030),
                    "visible shaft receives a restrained display-only thickness increase without changing physical lead diameter");
            }
        }
        private static void DisplayDoesNotEdit()
        {
            var source = NativeKeyboardMotionTests.Centre();
            string saved = source.ToJson();
            source.Placements.TryGet(Owner, out var pose);
            var a = Lead(source, pose);
            Check(source.ToJson() == saved, "lead geometry construction cannot edit placement, graph, actual seats or values");
            Check(a.Notice.Length > 0, "lead mode has an explicit contact-evidence notice");
        }
        private static void ActualSeat()
        {
            var source = NativeKeyboardMotionTests.Centre();
            source.Placements.TryGet(Owner, out var pose);
            var a = Lead(source, pose);
            Check(a.Contact == NativeLeadContactDisplay.ActualSeat, "aligned saved seat is the only actual-seat visual claim");
            Check(source.BreadboardSeats.TryGet(a.Pin, out var location), "fixture stores actual selected terminal aperture");
            Check(a.Seat.HasValue && a.Seat.Value.Equals(location), "display retains exact board and aperture identity");
            Near(a.Tip.Z, Board(source).Placement.Z + NativeLeadGeometry.SeatedTipHeight, "actual seated pin tip reaches into the owning aperture well");
            Check(a.Tip.Z < Board(source).Placement.Z, "actual seated pin does not stop above the breadboard aperture");
            Check(a.TipRadius > 0 && a.TipRadius < Board(source).Definition.HoleRadiusM,
                "visible pin tip is dimensioned to fit inside the actual breadboard hole");
            Check(a.VisualRadius<=Board(source).Definition.HoleRadiusM*.52,
                "visible seated shaft remains inside the mechanical hole-fit budget");
        }
        private static void DetachedPreview()
        {
            var source = NativeKeyboardMotionTests.Centre();
            source.Placements.TryGet(Owner, out var pose);
            pose.Z += .003;
            pose.X += .0001;
            var a = Lead(source, pose);
            Check(a.Contact == NativeLeadContactDisplay.InvalidSavedSeat, "misaligned saved seat never draws a certified actual-seat lead");
            Check(!a.Seat.HasValue, "misaligned preview cannot borrow saved aperture identity");
            source.BreadboardSeats.RemoveComponent(Owner);
            var b = Lead(source, pose);
            Check(b.Contact == NativeLeadContactDisplay.Free, "detached drag preview uses ordinary local free leg");
            Near(a.Tip.Z, b.Tip.Z, "invalid seat and detached preview have same package-relative free tip height");
        }
        private static void RaisedSavedSeat()
        {
            var source = NativeKeyboardMotionTests.Centre();
            source.Placements.TryGet(Owner, out var pose);
            pose.Z += .003;
            var raised = Lead(source, pose);
            Check(raised.Contact == NativeLeadContactDisplay.InvalidSavedSeat,
                "matching xy is insufficient to certify a raised preview as inserted");
            Check(!raised.Seat.HasValue, "raised body cannot claim saved aperture contact");
        }
        private static void PathInventory()
        {
            var source = Native();
            source.Placements.TryGet(Owner, out var pose);
            var a = Lead(source, pose);
            Check(a.Path.Count >= 2 && a.Path.Count <= 3, "native exterior has bounded simple bent metal path");
            Check(a.Length > 0 && double.IsFinite(a.Length), "metal path length is finite positive");
            Near(a.Path.First().X, a.BodyExit.X, "path begins at body exit");
            Near(a.Path.Last().Z, a.Tip.Z, "path ends at selectable terminal tip");
            Check(!(a.Path is ExteriorPoint[]), "callers cannot cast public path to mutable backing array");
        }
        private static void InvalidInventory()
        {
            var source = Native();
            source.Placements.TryGet(Owner, out var pose);
            Reject(() => Lead(source, pose, -1), "negative lead index");
            Reject(() => Lead(source, pose, 64), "lead beyond actual terminal inventory");
            pose.Z = double.NaN;
            Reject(() => Lead(source, pose), "nonfinite free lead package height");
        }
    }
}
