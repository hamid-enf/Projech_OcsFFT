using System;
using System.Collections.Generic;
using System.Linq;
using Enf.OcsFFT.Core.Lab.Domain;

namespace Enf.OcsFFT.Core.Lab.Editing
{
    public enum NativeRotationState { Active, Cancelled, Prepared, Refused }

    /// <summary>
    /// Absolute-angle, visual-only rotation preview. A session never publishes;
    /// callers must adopt the returned draft through verified document history.
    /// </summary>
    public sealed class NativeRotationSession
    {
        private readonly LabProject _baseline;
        private readonly string _encoded;
        private readonly PartFootprint _footprint;
        private readonly int _count;
        private readonly ExteriorPoint _pivot;
        private readonly BoardId _board;
        public ComponentInstanceId Owner { get; }
        public Placement Original { get; }
        public Placement Proposed { get; private set; }
        public NativeRotationPivot PivotKind { get; }
        public PinId PivotPin { get; }
        public NativeRotationState State { get; private set; }
        public double Radians { get; private set; }
        public string Failure { get; private set; }
        public bool WasSeated => !_board.IsEmpty;
        public NativeRotationSession(LabProject source, ComponentInstanceId owner,
            NativeRotationPivot pivotKind = NativeRotationPivot.BodyCentre, PinId pivotPin = default(PinId))
        {
            if(source == null) throw new ArgumentNullException(nameof(source));
            // Zero-turn preparation validates owner, complete original contacts,
            // pivot identity and supported package before a preview can exist.
            var initial = NativeRotationDraft.Prepare(source, owner, 0, pivotKind, pivotPin);
            _baseline = initial.Original();
            _encoded = ProjectPublicationPlan.Encode(_baseline);
            _baseline.Placements.TryGet(owner, out var pose);
            Original = pose;
            Proposed = pose;
            Owner = owner;
            PivotKind = pivotKind;
            PivotPin = pivotPin;
            _pivot = initial.Pivot;
            _board = initial.Board;
            var component = _baseline.Graph.Component(owner);
            _footprint = PartLibrary.Resolve(component, _baseline.Values).Footprint;
            _count = component.Pins.Count;
            State = NativeRotationState.Active;
        }
        private void RequireActive()
        {
            if(State != NativeRotationState.Active)
                throw new InvalidOperationException("Completed native rotation preview cannot edit another document.");
        }
        public Placement Propose(double radians)
        {
            RequireActive();
            bool unchanged = NativePoseGeometry.IsWholeTurn(radians);
            var pose = unchanged ? Original : NativePoseGeometry.RotateAt(Original, radians, _pivot);
            // Each angle is relative to the frozen original, not the previous
            // pointer event, so repeated previews cannot accumulate drift.
            Proposed = pose;
            Radians = radians;
            return pose;
        }
        public bool Matches(LabProject authoritative)
        {
            if(authoritative == null) throw new ArgumentNullException(nameof(authoritative));
            try
            {
                return string.Equals(_encoded, ProjectPublicationPlan.Encode(authoritative), StringComparison.Ordinal);
            }
            catch(ArgumentException)
            {
                // A newer incomplete edit is not the frozen valid baseline.
                // Do not repair or overwrite it with this older preview.
                return false;
            }
        }
        public NativePoseReview Review()
        {
            RequireActive();
            if(!WasSeated)
                throw new InvalidOperationException("A free rotation has no original board to review. Use Prepare for bench bounds and body checks.");
            return NativePoseReview.Inspect(_baseline, Owner, _board, Proposed);
        }
        public IDictionary<ComponentInstanceId, Placement> PreviewPlacements(double lift = .002)
        {
            RequireActive();
            if(!double.IsFinite(lift) || lift < 0 || lift > .02)
                throw new ArgumentException("Rotation preview lift must be finite 0..20 mm.");
            var placements = new Dictionary<ComponentInstanceId, Placement>();
            foreach(var id in _baseline.Placements.Ids)
                if(_baseline.Placements.TryGet(id, out var pose)) placements.Add(id, pose);
            placements[Owner] = new Placement(Proposed.X, Proposed.Y, Proposed.Z + lift, Proposed.RotationRadians);
            return placements;
        }
        public BreadboardSeatMap PreviewSeats()
        {
            RequireActive();
            var seats = _baseline.BreadboardSeats.Clone();
            seats.RemoveComponent(Owner);
            return seats;
        }
        public IReadOnlyList<ExteriorPoint> TerminalAxes()
        {
            RequireActive();
            return Array.AsReadOnly(Enumerable.Range(0, _count)
                .Select(index => NativePoseGeometry.Terminal(Proposed, _footprint, index, _count)).ToArray());
        }
        public NativeRotationDraft Prepare(LabProject authoritative)
        {
            RequireActive();
            try
            {
                if(!Matches(authoritative))
                    throw new ArgumentException("Document changed during rotation preview; restart from the authoritative pose.");
                var draft = NativeRotationDraft.Prepare(_baseline, Owner, Radians, PivotKind, PivotPin);
                NativePoseGeometry.RequireSame(Proposed, draft.Requested, "Rotation preview commit");
                State = NativeRotationState.Prepared;
                return draft;
            }
            catch(Exception error) when(error is ArgumentException || error is InvalidOperationException)
            {
                State = NativeRotationState.Refused;
                Failure = error.Message;
                throw;
            }
        }
        public void Cancel()
        {
            RequireActive();
            State = NativeRotationState.Cancelled;
        }
        public LabProject OriginalDocument() => ProjectPhysicalEdits.Copy(_baseline);
    }
}
