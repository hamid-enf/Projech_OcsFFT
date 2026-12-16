using System;
using Enf.OcsFFT.Core.Lab.Domain;

namespace Enf.OcsFFT.Core.Lab.Editing
{
    /// <summary>Bounded datum aperture discovery on one explicitly chosen board.</summary>
    public sealed class ReferenceMarkerDrop
    {
        private readonly ProjectPublicationPlan _plan;
        public ComponentInstanceId Owner { get; }
        public BoardId Board { get; }
        public Placement Proposed { get; }
        public Placement Destination { get; }
        public BreadboardContactLocation Hole { get; }
        public double SnapDistance { get; }
        public double MaximumDistance { get; }
        public bool ChangesDocument => _plan.ChangesDocument;
        private ReferenceMarkerDrop(LabProject source, ComponentInstanceId owner, BoardId boardId,
            Placement proposed, double maximumPitchFraction)
        {
            if(source == null) throw new ArgumentNullException(nameof(source));
            PhysicalMountGeometry.RequirePose(proposed);
            if(!double.IsFinite(maximumPitchFraction) || maximumPitchFraction <= 0 || maximumPitchFraction > 1)
                throw new ArgumentException("Datum drop radius must be an explicit finite fraction in (0,1] of board pitch.");
            var original = ProjectPhysicalEdits.Copy(source);
            if(!ReferenceMarkerPlacement.IsMarker(original.Graph.Component(owner)))
                throw new ArgumentException("Selected owner is not an actual voltage datum marker.");
            if(!original.Breadboards.TryGet(boardId, out var board))
                throw new ArgumentException("Datum drop requires the explicitly chosen existing board; no fallback board is guessed.");
            if(!original.BreadboardSeats.TryGet(PinId.Of(owner, ReferenceMarkerPlacement.Terminal), out _))
                throw new ArgumentException("Datum drag requires its original actual reference contact.");
            Owner = owner;
            Board = boardId;
            Proposed = proposed;
            MaximumDistance = board.Definition.PitchM * maximumPitchFraction;
            board.WorldToLocal(proposed.X, proposed.Y, proposed.Z, out var x, out var y, out _);
            if(!board.Definition.TryFindNearestHole(x, y, board.Id, MaximumDistance,
                out var hole, out _, out _, out var distance))
                throw new ArgumentException("No actual datum aperture within the bounded drop radius on the chosen board. Original marker and named reference net retained.");
            Hole = hole;
            SnapDistance = distance;
            _plan = ReferenceMarkerMotion.MoveTo(original, owner, hole);
            if(!_plan.After().Placements.TryGet(owner,out var accepted))
                throw new ArgumentException("Accepted datum movement lost the authoritative glyph pose.");
            Destination = accepted;
        }
        public static ReferenceMarkerDrop Prepare(LabProject source, ComponentInstanceId owner,
            BoardId board, Placement proposed, double maximumPitchFraction = .75)
        {
            return new ReferenceMarkerDrop(source, owner, board, proposed, maximumPitchFraction);
        }
        public ProjectPublicationPlan Authorize(LabProject authoritative)
        {
            if(authoritative == null) throw new ArgumentNullException(nameof(authoritative));
            if(!_plan.MatchesBefore(authoritative))
                throw new ArgumentException("Datum workspace changed during drop review; restart the gesture.");
            return new ProjectPublicationPlan(_plan.Label, _plan.Before(), _plan.After());
        }
        public LabProject Original() => _plan.Before();
        public string Describe()
        {
            return "Move voltage datum " + Owner + " to " + Hole + " on " + Board
                + ". One bounded actual aperture; named reference net unchanged. Camera and unrelated wiring are not part of this edit.";
        }
    }
}
