using System;
using Enf.OcsFFT.Core.Lab.Domain;
using Enf.OcsFFT.Core.Lab.Editing;
using static Enf.OcsFFT.Core.CarrierBoundaryFixture;
using static Enf.OcsFFT.Core.WorkbenchCommandFixture;
using static Enf.OcsFFT.Core.DropFixture;

namespace Enf.OcsFFT.Core
{
    internal static class GlyphDragSessionTests
    {
        public static void Run()
        {
            OverlayInitial();
            DatumInitial();
            AbsoluteOffsets();
            OverlayPrepare();
            DatumPrepare();
            OverlayPreview();
            DatumPreviewSeats();
            PreviewIsolation();
            OriginalIsolation();
            NoTravelDatum();
            Cancel();
            NoImplicitContact();
        }
        private static void OverlayInitial()
        {
            var source = Overlay();
            var session = new GlyphDragSession(source, Probe);
            Check(session.Kind == GlyphDragKind.MeasurementOverlay, "explicit measurement glyph session kind");
            Check(session.State == GlyphDragState.Active && session.Owner == Probe, "measurement glyph begins active with exact owner");
            Check(NativePoseGeometry.Same(session.Original, Pose(source, Probe)), "glyph session freezes original authoritative pose");
            Check(NativePoseGeometry.Same(session.Proposed, session.Original), "glyph preview begins with no displacement");
        }
        private static void DatumInitial()
        {
            var source = Datum();
            var session = new GlyphDragSession(source, DatumOwner);
            Check(session.Kind == GlyphDragKind.VoltageDatum, "single-contact datum has its own glyph session kind");
            Check(session.Matches(source), "datum session freezes complete original document");
            Check(source.BreadboardSeats.ContainsOwner(DatumOwner), "datum drag construction does not detach original copper contact");
        }
        private static void AbsoluteOffsets()
        {
            var source = Overlay();
            var session = new GlyphDragSession(source, Probe);
            var first = session.ProposeOffset(.01, -.02);
            session.ProposeOffset(.03, -.04);
            var repeated = session.ProposeOffset(.01, -.02);
            Check(NativePoseGeometry.Same(first, repeated), "glyph offsets are absolute from original, not accumulated per pointer event");
            Near(repeated.X, session.Original.X + .01, "glyph exact proposal x");
            Near(repeated.Z, session.Original.Z, "glyph physical proposal excludes hover lift");
        }
        private static void OverlayPrepare()
        {
            var source = Overlay();
            var session = new GlyphDragSession(source, Probe);
            var proposed = session.ProposeOffset(.01, .02);
            var plan = session.Prepare(source);
            Check(session.State == GlyphDragState.Prepared, "successful measurement glyph preparation closes gesture");
            Check(NativePoseGeometry.Same(Pose(plan.After(), Probe), proposed), "measurement glyph completion adopts exact pointer pose without snapping");
            plan.InspectChanges().RequireOnlySections(new[] {"placements"});
            SameNets(source, plan.After(), Probe);
        }
        private static void DatumPrepare()
        {
            var source = Datum();
            var session = new GlyphDragSession(source, DatumOwner);
            var target = DatumTarget(source);
            var original = Pose(source, DatumOwner);
            session.ProposeOffset(target.X - original.X, target.Y - original.Y);
            var plan = session.Prepare(source, Board(source).Id);
            Check(session.State == GlyphDragState.Prepared, "successful datum rehome closes gesture");
            Check(NativePoseGeometry.Same(Pose(plan.After(), DatumOwner), target), "datum completion uses actual target aperture and canonical marker altitude");
            Check(Contact(plan.After(), DatumOwner).Equals(Hole(source, 22, 2)), "datum completion preserves chosen board and exact target aperture");
            SameNets(source, plan.After(), DatumOwner);
        }
        private static void OverlayPreview()
        {
            var source = Overlay();
            var session = new GlyphDragSession(source, Probe);
            var proposed = session.ProposeOffset(.01, .02);
            var preview = session.PreviewPlacements(.006)[Probe];
            Near(preview.X, proposed.X, "overlay preview keeps pointer x");
            Near(preview.Y, proposed.Y, "overlay preview keeps pointer y");
            Near(preview.Z, proposed.Z + .006, "overlay preview has explicit render-only lift");
            Near(session.Proposed.Z, Pose(source, Probe).Z, "render-only lift does not update physical glyph proposal");
        }
        private static void DatumPreviewSeats()
        {
            var source = Datum();
            var session = new GlyphDragSession(source, DatumOwner);
            Check(!session.PreviewSeats().ContainsOwner(DatumOwner), "moving datum preview does not claim a physical contact at pointer location");
            Check(source.BreadboardSeats.ContainsOwner(DatumOwner), "datum preview retains authoritative original contact until publication");
            Check(session.OriginalSnapshot().BreadboardSeats.ContainsOwner(DatumOwner), "datum private baseline preserves original actual seat");
        }
        private static void PreviewIsolation()
        {
            var source = Datum();
            var session = new GlyphDragSession(source, DatumOwner);
            var map = session.PreviewPlacements();
            map.Remove(DatumOwner);
            Check(session.PreviewPlacements().ContainsKey(DatumOwner), "glyph preview map is detached per call");
            var seats = session.PreviewSeats();
            seats.Seat(PinId.Of(DatumOwner, "ref"), Contact(source, DatumOwner));
            Check(!session.PreviewSeats().ContainsOwner(DatumOwner), "glyph preview contacts are detached per call");
        }
        private static void OriginalIsolation()
        {
            var source = Overlay();
            var session = new GlyphDragSession(source, Probe);
            var copy = session.OriginalSnapshot();
            copy.Placements.Remove(Probe);
            PublicationFixture.Equal(session.OriginalSnapshot(), source, "glyph source snapshot accessor cannot corrupt frozen baseline");
            Check(session.Matches(source), "baseline accessor mutation does not affect original identity guard");
        }
        private static void NoTravelDatum()
        {
            var source = Datum();
            var session = new GlyphDragSession(source, DatumOwner);
            var plan = session.Prepare(source);
            Check(!plan.ChangesDocument, "no-travel datum release does not require arbitrary active-board selection or recreate contact");
            SameSeats(source, plan.After(), DatumOwner);
            Check(session.State == GlyphDragState.Prepared, "no-travel glyph release closes exactly one gesture");
        }
        private static void Cancel()
        {
            var source = Datum();
            var session = new GlyphDragSession(source, DatumOwner);
            session.ProposeOffset(.01, .02);
            session.Cancel();
            Check(session.State == GlyphDragState.Cancelled, "cancelled glyph gesture closes explicitly");
            Check(NativePoseGeometry.Same(session.Proposed, session.Original), "cancel restores preview proposal to original glyph pose");
            PublicationFixture.Equal(session.OriginalSnapshot(), source, "cancel never publishes a candidate document");
        }
        private static void NoImplicitContact()
        {
            var source = Overlay();
            var session = new GlyphDragSession(source, Probe);
            session.ProposeOffset(-.03, -.02);
            var plan = session.Prepare(source, Board(source).Id);
            Check(!plan.After().BreadboardSeats.ContainsOwner(Probe), "overlay release over board never enters native contact planner");
            Check(!plan.After().Breadboards.TryGetMount(Probe, out _), "explicit board argument cannot fabricate overlay mechanical mount");
        }
    }
}
