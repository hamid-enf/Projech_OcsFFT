using System;
using Enf.OcsFFT.Core.Lab.Domain;
using Enf.OcsFFT.Core.Lab.Editing;
using static Enf.OcsFFT.Core.CarrierBoundaryFixture;
using static Enf.OcsFFT.Core.DropFixture;

namespace Enf.OcsFFT.Core
{
    internal static class DropGestureGuardTests
    {
        public static void Run()
        {
            NativeValid();
            GlyphValid();
            DatumValid();
            RetainedValid();
            NoSessionCommand();
            MultipleSessions();
            ReplacedNative();
            ReplacedGlyph();
            WrongOwner();
            WrongPointer();
            ClosedGesture();
            MissingOwner();
        }
        private static void NativeValid()
        {
            var source = Free();
            var native = new NativeDragSession(source, Owner);
            var pose = native.ProposeOffset(.01, 0);
            Unchanged(source, () => DropGestureGuard.Require(source, Owner, pose, native: native), "native mouse-up guard is read-only for valid frozen origin");
            Check(native.State == NativeDragState.Active, "successful guard does not consume native gesture before confirmation");
        }
        private static void GlyphValid()
        {
            var source = Overlay();
            var glyph = new GlyphDragSession(source, Probe);
            var pose = glyph.ProposeOffset(.01, 0);
            DropGestureGuard.Require(source, Probe, pose, glyph: glyph);
            Check(glyph.State == GlyphDragState.Active, "valid overlay guard leaves explicit preparation available");
        }
        private static void DatumValid()
        {
            var source = Datum();
            var glyph = new GlyphDragSession(source, DatumOwner);
            DropGestureGuard.Require(source, DatumOwner, glyph.Proposed, glyph: glyph);
            Check(source.BreadboardSeats.ContainsOwner(DatumOwner), "datum guard retains original actual contact");
        }
        private static void RetainedValid()
        {
            var source = CarrierBoundaryFixture.Project();
            var retained = new PhysicalDragSession(source, Owner);
            var pose = retained.ProposeOffset(.01, 0);
            DropGestureGuard.Require(source, Owner, pose, retained: retained);
            Check(retained.State == PhysicalDragState.Active, "retained guard does not switch to native motion");
        }
        private static void NoSessionCommand()
        {
            var source = Free();
            DropGestureGuard.Require(source, Owner, Bench(source));
            Check(source.Placements.TryGet(Owner, out _), "explicit non-gesture command can still dispatch using current source");
        }
        private static void MultipleSessions()
        {
            var source = Free();
            var a = new NativeDragSession(source, Owner);
            var overlay = Overlay();
            var glyph = new GlyphDragSession(overlay, Probe);
            Reject(() => DropGestureGuard.Require(source, Owner, a.Proposed, native: a, glyph: glyph), "mouse-up cannot combine native and glyph baselines");
            Check(a.State == NativeDragState.Active && glyph.State == GlyphDragState.Active, "mixed-session refusal never consumes unrelated gesture objects");
        }
        private static void ReplacedNative()
        {
            var source = Free();
            var native = new NativeDragSession(source, Owner);
            source.Graph.Component(Owner).Definition = new ComponentDefinitionId(MeasurementOverlayMotion.Definition);
            Reject(() => DropGestureGuard.Require(source, Owner, native.Proposed, native: native), "native gesture cannot move a replacement overlay after kind dispatch changed");
            Check(source.Graph.Component(Owner).Definition.Value == MeasurementOverlayMotion.Definition, "kind-mismatch guard preserves explicit replacement");
        }
        private static void ReplacedGlyph()
        {
            var source = Overlay();
            var glyph = new GlyphDragSession(source, Probe);
            source.Graph.Component(Probe).Definition = new ComponentDefinitionId("resistor.metal-film");
            Reject(() => DropGestureGuard.Require(source, Probe, glyph.Proposed, glyph: glyph), "overlay gesture cannot insert replacement native component via new kind branch");
        }
        private static void WrongOwner()
        {
            var source = Free();
            var native = new NativeDragSession(source, Owner);
            source = MixedBodyFixture.AddNative(source, Other, new Placement(.3, .2, .03, 0));
            Reject(() => DropGestureGuard.Require(source, Other, native.Proposed, native: native), "same mouse-up cannot retarget gesture to new selection");
        }
        private static void WrongPointer()
        {
            var source = Free();
            var native = new NativeDragSession(source, Owner);
            var proposed = native.Proposed;
            proposed.X += .01;
            Reject(() => DropGestureGuard.Require(source, Owner, proposed, native: native), "caller cannot substitute different pointer pose at dispatch");
            var overlay = Overlay();
            var glyph = new GlyphDragSession(overlay, Probe);
            proposed = glyph.Proposed;
            proposed.Z += .003;
            Reject(() => DropGestureGuard.Require(overlay, Probe, proposed, glyph: glyph), "render-only hover pose cannot become authoritative glyph mouse-up");
        }
        private static void ClosedGesture()
        {
            var source = Free();
            var native = new NativeDragSession(source, Owner);
            native.Cancel();
            Reject(() => DropGestureGuard.Require(source, Owner, native.Proposed, native: native), "cancelled native gesture cannot be reused at mouse-up");
            var overlay = Overlay();
            var glyph = new GlyphDragSession(overlay, Probe);
            glyph.Cancel();
            Reject(() => DropGestureGuard.Require(overlay, Probe, glyph.Proposed, glyph: glyph), "cancelled glyph gesture cannot be reused at mouse-up");
        }
        private static void MissingOwner()
        {
            var source = Free();
            Reject(() => DropGestureGuard.Require(source, Other, default(Placement)), "no-session command cannot guess absent owner");
            Reject(() => DropGestureGuard.Require(null, Owner, default(Placement)), "null dispatch source");
        }
    }
}
