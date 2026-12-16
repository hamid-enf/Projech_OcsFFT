using System;
using System.Linq;
using Enf.OcsFFT.Core.Lab.Domain;

namespace Enf.OcsFFT.Core.Lab.Editing
{
    public enum NativeRotationPivot { BodyCentre, SelectedTerminal }

    /// <summary>A complete exact rotation, not nearest-fit discovery.</summary>
    public sealed class NativeRotationDraft
    {
        private readonly ProjectPublicationPlan _plan;
        public ComponentInstanceId Owner { get; }
        public NativeRotationPivot PivotKind { get; }
        public PinId PivotPin { get; }
        public ExteriorPoint Pivot { get; }
        public Placement Requested { get; }
        public Placement Accepted { get; }
        public bool WasSeated { get; }
        public BoardId Board { get; }
        public bool ChangesDocument => _plan.ChangesDocument;
        public string Label => _plan.Label;
        private NativeRotationDraft(LabProject source, ComponentInstanceId owner, double radians,
            NativeRotationPivot pivotKind, PinId pivotPin)
        {
            if(source == null) throw new ArgumentNullException(nameof(source));
            if(!Enum.IsDefined(typeof(NativeRotationPivot), pivotKind))
                throw new ArgumentException("Explicit rotation pivot policy required.");
            bool noTurn = NativePoseGeometry.IsWholeTurn(radians);
            var original = ProjectPhysicalEdits.Copy(source);
            var component = original.Graph.Component(owner)
                ?? throw new ArgumentException("Rotation owner no longer exists.");
            if(original.PhysicalParts.TryGet(owner, out _))
                throw new ArgumentException("Retained construction requires original-package rigid rotation.");
            var template = PartLibrary.Resolve(component, original.Values)
                ?? throw new ArgumentException("Native rotation requires an explicit supported package.");
            if(!original.Placements.TryGet(owner, out var pose))
                throw new ArgumentException("Native rotation requires authoritative original placement.");
            Owner = owner;
            PivotKind = pivotKind;
            if(pivotKind == NativeRotationPivot.SelectedTerminal)
            {
                if(pivotPin.IsEmpty || pivotPin.Owner != owner)
                    throw new ArgumentException("Terminal-pivot rotation requires a selected terminal of this owner.");
                int index = component.Pins.FindIndex(p => PinId.Of(owner, p.Name) == pivotPin);
                if(index < 0) throw new ArgumentException("Selected pivot terminal no longer exists.");
                PivotPin = pivotPin;
                Pivot = NativePoseGeometry.Terminal(pose, template.Footprint, index, component.Pins.Count);
            }
            else
            {
                if(!pivotPin.IsEmpty) throw new ArgumentException("A body-centre rotation does not accept an unrelated terminal pivot.");
                Pivot = new ExteriorPoint(pose.X, pose.Y, pose.Z);
            }
            var contacts = original.BreadboardSeats.Seats.Where(s => s.Pin.Owner == owner).ToArray();
            WasSeated = contacts.Length != 0;
            if(WasSeated)
            {
                if(contacts.Length != component.Pins.Count)
                    throw new ArgumentException("Rotating a seated package requires all actual terminal contacts.");
                var boards = contacts.Select(s => s.Location.BoardId).Distinct().ToArray();
                if(boards.Length != 1 || !original.Breadboards.TryGet(boards[0], out _))
                    throw new ArgumentException("Native rotation cannot bridge independent boards.");
                Board = boards[0];
            }
            Requested = noTurn ? pose : NativePoseGeometry.RotateAt(pose, radians, Pivot);
            if(noTurn)
            {
                Accepted = pose;
                _plan = new ProjectPublicationPlan("Rotate native package", original, original);
                return;
            }
            LabProject candidate;
            if(WasSeated)
            {
                var insertion = NativeProjectInsertion.Prepare(original, owner, Requested);
                if(!insertion.Ready)
                    throw ExplainRefusal(original, owner, Board, Requested, "Exact seated rotation refused.");
                if(insertion.Plan.Board != Board)
                    throw new ArgumentException("A seated rotation cannot switch boards.");
                Accepted = insertion.Plan.Placement;
                if(!NativePoseGeometry.Same(Requested, Accepted))
                    throw ExplainRefusal(original, owner, Board, Requested, "Planner proposed a different rotation pose.");
                candidate = insertion.Candidate();
                if(pivotKind == NativeRotationPivot.SelectedTerminal)
                {
                    if(!original.BreadboardSeats.TryGet(pivotPin, out var before)
                        || !candidate.BreadboardSeats.TryGet(pivotPin, out var after) || !before.Equals(after))
                        throw new ArgumentException("Selected pivot terminal did not retain its actual aperture.");
                }
            }
            else
            {
                if(NativeBenchMotion.IsOverBoard(original, Requested))
                    throw new ArgumentException("Unseated rotation over a board requires explicit insertion first; no seating is fabricated by rotation.");
                candidate = NativeBenchMotion.Prepare(original, owner, Requested);
                candidate.Placements.TryGet(owner, out var actual);
                Accepted = actual;
                NativePoseGeometry.RequireSame(Requested, Accepted, "Free native rotation");
            }
            foreach(var pin in component.Pins)
            {
                var id = PinId.Of(owner, pin.Name);
                if(original.Graph.NetOf(id) != candidate.Graph.NetOf(id))
                    throw new ArgumentException("Native rotation must preserve named logical wiring.");
            }
            _plan = new ProjectPublicationPlan("Rotate native package", original, candidate);
        }
        private static ArgumentException ExplainRefusal(LabProject source, ComponentInstanceId owner,
            BoardId board, Placement requested, string headline)
        {
            var review = NativePoseReview.Inspect(source, owner, board, requested);
            return new ArgumentException(headline + "\n" + review.Describe(4));
        }
        public static NativeRotationDraft Prepare(LabProject source, ComponentInstanceId owner, double radians,
            NativeRotationPivot pivotKind = NativeRotationPivot.BodyCentre, PinId pivotPin = default(PinId))
        {
            return new NativeRotationDraft(source, owner, radians, pivotKind, pivotPin);
        }
        public LabProject Original() => _plan.Before();
        public LabProject Candidate() => _plan.After();
        public bool Matches(LabProject project) => _plan.MatchesBefore(project);
        public ProjectPublicationPlan Publication() => new ProjectPublicationPlan(Label, Original(), Candidate());
        public string Describe()
        {
            return "Native rotation " + Owner + "; pivot " + (PivotKind == NativeRotationPivot.BodyCentre ? "body centre" : PivotPin.Value)
                + ". " + (WasSeated ? "Actual destination holes checked on original board." : "Unseated bench pose; no copper contacts invented.")
                + " No nearest-centre shift or terminal reorder was silently substituted. Document preparation only.";
        }
    }
}
