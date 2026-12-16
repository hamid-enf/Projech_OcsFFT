using System;
using Enf.OcsFFT.Core.Lab.Domain;

namespace Enf.OcsFFT.Core.Lab.Editing
{
    /// <summary>Validate gesture ownership before dispatching by the current part kind.</summary>
    public static class DropGestureGuard
    {
        public static void Require(LabProject current, ComponentInstanceId owner, Placement proposed,
            PhysicalDragSession retained = null, NativeDragSession native = null, GlyphDragSession glyph = null)
        {
            if(current == null) throw new ArgumentNullException(nameof(current));
            PhysicalMountGeometry.RequirePose(proposed);
            int sessions = (retained == null ? 0 : 1) + (native == null ? 0 : 1) + (glyph == null ? 0 : 1);
            if(sessions > 1)
                throw new ArgumentException("One mouse-up cannot combine multiple package or glyph gesture baselines.");
            var component = current.Graph.Component(owner)
                ?? throw new ArgumentException("Original drag owner was removed; no replacement owner is guessed.");
            if(retained != null)
            {
                if(retained.Owner != owner || retained.State != PhysicalDragState.Active
                    || !current.PhysicalParts.TryGet(owner, out _) || !retained.Matches(current))
                    throw new ArgumentException("Retained drag owner, state or original document no longer matches mouse-up.");
                NativePoseGeometry.RequireSame(retained.Proposed, proposed, "Retained drag mouse-up");
            }
            if(native != null)
            {
                if(native.Owner != owner || native.State != NativeDragState.Active
                    || current.PhysicalParts.TryGet(owner, out _)
                    || ReferenceMarkerPlacement.IsMarker(component)
                    || MeasurementOverlayMotion.Supports(component) || !native.Matches(current))
                    throw new ArgumentException("Native drag owner, kind, state or original document no longer matches mouse-up.");
                NativePoseGeometry.RequireSame(native.Proposed, proposed, "Native drag mouse-up");
            }
            if(glyph != null)
            {
                bool kind = glyph.Kind == GlyphDragKind.VoltageDatum
                    ? ReferenceMarkerPlacement.IsMarker(component) : MeasurementOverlayMotion.Supports(component);
                if(glyph.Owner != owner || glyph.State != GlyphDragState.Active || !kind
                    || current.PhysicalParts.TryGet(owner, out _) || !glyph.Matches(current))
                    throw new ArgumentException("Glyph drag owner, kind, state or original document no longer matches mouse-up.");
                NativePoseGeometry.RequireSame(glyph.Proposed, proposed, "Glyph drag mouse-up");
            }
        }
    }
}
