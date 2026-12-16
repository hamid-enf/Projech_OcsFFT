using System;
using Enf.OcsFFT.Core.Lab.Domain;
using Enf.OcsFFT.Core.Lab.Editing;
using static Enf.OcsFFT.Core.CarrierBoundaryFixture;
using static Enf.OcsFFT.Core.PublicationFixture;
using static Enf.OcsFFT.Core.DropFixture;

namespace Enf.OcsFFT.Core
{
    internal static class GlyphDragBoundaryTests
    {
        public static void Run()
        {
            UnsupportedNative();
            MissingOwner();
            MissingDatumContact();
            StalePose();
            StaleGraph();
            MalformedSource();
            InvalidOffset();
            InvalidLift();
            ClosedPrepared();
            ClosedCancelled();
            InvalidDatumDestination();
            NullAuthoritative();
        }
        private static void UnsupportedNative()
        {
            Reject(() => new GlyphDragSession(Free(), Owner), "native component cannot use measurement glyph drag fallback");
            Reject(() => new GlyphDragSession(CarrierBoundaryFixture.Project(), Owner), "retained component cannot use glyph drag fallback");
        }
        private static void MissingOwner()
        {
            Reject(() => new GlyphDragSession(Overlay(), Other), "missing glyph selection");
            Reject(() => new GlyphDragSession(null, Probe), "null glyph source");
        }
        private static void MissingDatumContact()
        {
            var source = Datum();
            source.BreadboardSeats.RemoveComponent(DatumOwner);
            Reject(() => new GlyphDragSession(source, DatumOwner), "datum drag requires original actual contact rather than a free-floating reference guess");
            Check(!source.BreadboardSeats.ContainsOwner(DatumOwner), "missing-contact refusal does not repair datum source implicitly");
        }
        private static void StalePose()
        {
            var source = Overlay();
            var session = new GlyphDragSession(source, Probe);
            session.ProposeOffset(.01, .02);
            source.Placements.Set(Probe, new Placement(.1, .1, .003, 0));
            Reject(() => session.Prepare(source), "newer overlay pose invalidates pointer-origin snapshot");
            Check(session.State == GlyphDragState.Refused, "stale glyph commit closes refused state");
            Near(Pose(source, Probe).X, .1, "stale glyph commit cannot overwrite newer authoritative pose");
        }
        private static void StaleGraph()
        {
            var source = Overlay();
            var session = new GlyphDragSession(source, Probe);
            source.Graph.Disconnect(PinId.Of(Probe, "tip"));
            Check(!session.Matches(source), "probe logical rewiring invalidates entire glyph before-state");
            Reject(() => session.Prepare(source), "stale overlay drag cannot restore old measured net");
            Check(source.Graph.NetOf(PinId.Of(Probe, "tip")).IsEmpty, "stale refusal preserves explicit newer disconnect");
        }
        private static void MalformedSource()
        {
            var source = Datum();
            var session = new GlyphDragSession(source, DatumOwner);
            source.Placements.Remove(DatumOwner);
            Check(!session.Matches(source), "malformed newer datum document is not frozen valid baseline");
            Reject(() => session.Prepare(source, Board(source).Id), "invalid newer datum document cannot be overwritten by old pointer preview");
            Check(!source.Placements.TryGet(DatumOwner, out _), "stale invalid-document refusal leaves explicit repair to owner");
        }
        private static void InvalidOffset()
        {
            var session = new GlyphDragSession(Overlay(), Probe);
            session.ProposeOffset(.01, 0);
            var last = session.Proposed;
            Reject(() => session.ProposeOffset(double.NaN, 0), "NaN glyph pointer sample");
            Reject(() => session.ProposeOffset(0, double.PositiveInfinity), "infinite glyph pointer sample");
            Check(NativePoseGeometry.Same(session.Proposed, last), "invalid pointer samples retain last valid glyph proposal");
            Check(session.State == GlyphDragState.Active, "invalid pointer samples do not consume gesture");
        }
        private static void InvalidLift()
        {
            var session = new GlyphDragSession(Overlay(), Probe);
            Reject(() => session.PreviewPlacements(-.001), "negative glyph hover lift");
            Reject(() => session.PreviewPlacements(.021), "glyph hover lift exceeds supported preview range");
            Reject(() => session.PreviewPlacements(double.NaN), "NaN glyph hover lift");
            Near(session.PreviewPlacements(0)[Probe].Z, session.Original.Z, "zero glyph hover is supported");
        }
        private static void Closed(GlyphDragSession session, LabProject source)
        {
            Invalid(() => session.ProposeOffset(.01, 0), "completed glyph gesture cannot change pointer pose");
            Invalid(() => session.PreviewPlacements(), "completed glyph gesture cannot render later document");
            Invalid(() => session.PreviewSeats(), "completed glyph gesture cannot detach later contacts");
            Invalid(() => session.Prepare(source), "completed glyph gesture cannot prepare twice");
            Invalid(() => session.Cancel(), "completed glyph gesture cannot transition twice");
        }
        private static void ClosedPrepared()
        {
            var source = Overlay();
            var session = new GlyphDragSession(source, Probe);
            session.Prepare(source);
            Closed(session, source);
        }
        private static void ClosedCancelled()
        {
            var source = Overlay();
            var session = new GlyphDragSession(source, Probe);
            session.Cancel();
            Closed(session, source);
        }
        private static void InvalidDatumDestination()
        {
            var source = Datum();
            var session = new GlyphDragSession(source, DatumOwner);
            session.ProposeOffset(.3, .2);
            Reject(() => session.Prepare(source, Board(source).Id), "datum cannot be dropped onto unsupported free bench as measurement overlay");
            Check(session.State == GlyphDragState.Refused, "invalid datum destination closes refused gesture");
            Check(session.Failure.Length > 0, "invalid datum destination retains explanatory failure");
            Closed(session, source);
        }
        private static void NullAuthoritative()
        {
            var session = new GlyphDragSession(Overlay(), Probe);
            Reject(() => session.Matches(null), "null glyph readback");
            Reject(() => session.Prepare(null), "null authoritative glyph commit");
            Check(session.State == GlyphDragState.Refused, "null authoritative commit consumes failed gesture without publishing");
        }
    }
}
