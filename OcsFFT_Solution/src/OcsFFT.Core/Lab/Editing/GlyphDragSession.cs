using System;
using System.Collections.Generic;
using Enf.OcsFFT.Core.Lab.Domain;

namespace Enf.OcsFFT.Core.Lab.Editing
{
    public enum GlyphDragKind { VoltageDatum, MeasurementOverlay }
    public enum GlyphDragState { Active, Cancelled, Prepared, Refused }

    /// <summary>Immutable gesture origin for explicit glyphs, never unknown packages.</summary>
    public sealed class GlyphDragSession
    {
        private readonly LabProject _baseline;
        private readonly string _encoded;
        public ComponentInstanceId Owner { get; }
        public GlyphDragKind Kind { get; }
        public GlyphDragState State { get; private set; }
        public Placement Original { get; }
        public Placement Proposed { get; private set; }
        public string Failure { get; private set; }
        public GlyphDragSession(LabProject source, ComponentInstanceId owner)
        {
            if(source == null) throw new ArgumentNullException(nameof(source));
            _baseline = ProjectPhysicalEdits.Copy(source);
            var component = _baseline.Graph.Component(owner);
            if(ReferenceMarkerPlacement.IsMarker(component))
            {
                if(!_baseline.BreadboardSeats.TryGet(PinId.Of(owner, ReferenceMarkerPlacement.Terminal), out _))
                    throw new ArgumentException("Datum preview requires original actual contact.");
                Kind = GlyphDragKind.VoltageDatum;
            }
            else
            {
                MeasurementOverlayMotion.Require(_baseline, owner);
                Kind = GlyphDragKind.MeasurementOverlay;
            }
            if(!_baseline.Placements.TryGet(owner, out var pose))
                throw new ArgumentException("Glyph preview requires authoritative pose.");
            Owner = owner;
            Original = pose;
            Proposed = pose;
            State = GlyphDragState.Active;
            _encoded = ProjectPublicationPlan.Encode(_baseline);
        }
        private void RequireActive()
        {
            if(State != GlyphDragState.Active)
                throw new InvalidOperationException("Completed glyph drag cannot edit another document.");
        }
        public Placement ProposeOffset(double dx, double dy)
        {
            RequireActive();
            if(!double.IsFinite(dx) || !double.IsFinite(dy))
                throw new ArgumentException("Finite glyph pointer offsets required.");
            Proposed = new Placement(Original.X + dx, Original.Y + dy, Original.Z, Original.RotationRadians);
            return Proposed;
        }
        public bool Matches(LabProject current)
        {
            if(current == null) throw new ArgumentNullException(nameof(current));
            try { return string.Equals(_encoded, ProjectPublicationPlan.Encode(current), StringComparison.Ordinal); }
            catch(ArgumentException) { return false; }
        }
        public IDictionary<ComponentInstanceId, Placement> PreviewPlacements(double lift = .002)
        {
            RequireActive();
            if(!double.IsFinite(lift) || lift < 0 || lift > .02)
                throw new ArgumentException("Glyph visual lift must be finite 0..20 mm.");
            var map = new Dictionary<ComponentInstanceId, Placement>();
            foreach(var id in _baseline.Placements.Ids)
                if(_baseline.Placements.TryGet(id, out var pose)) map.Add(id, pose);
            map[Owner] = new Placement(Proposed.X, Proposed.Y, Proposed.Z + lift, Proposed.RotationRadians);
            return map;
        }
        public BreadboardSeatMap PreviewSeats()
        {
            RequireActive();
            var seats = _baseline.BreadboardSeats.Clone();
            seats.RemoveComponent(Owner);
            return seats;
        }
        public ProjectPublicationPlan Prepare(LabProject authoritative, BoardId datumBoard = default(BoardId))
        {
            RequireActive();
            try
            {
                if(!Matches(authoritative))
                    throw new ArgumentException("Workspace changed during glyph drag; restart from the new document.");
                ProjectPublicationPlan plan;
                if(NativePoseGeometry.Same(Original, Proposed))
                    plan = new ProjectPublicationPlan("Glyph drag no change", _baseline, _baseline);
                else if(Kind == GlyphDragKind.VoltageDatum)
                    plan = ReferenceMarkerDrop.Prepare(_baseline, Owner, datumBoard, Proposed).Authorize(authoritative);
                else
                    plan = MeasurementOverlayMotion.MoveTo(_baseline, Owner, Proposed);
                State = GlyphDragState.Prepared;
                return plan;
            }
            catch(Exception error) when(error is ArgumentException || error is InvalidOperationException)
            {
                Failure = error.Message;
                State = GlyphDragState.Refused;
                throw;
            }
        }
        public void Cancel()
        {
            RequireActive();
            Proposed = Original;
            State = GlyphDragState.Cancelled;
        }
        public LabProject OriginalSnapshot() => ProjectPhysicalEdits.Copy(_baseline);
    }
}
