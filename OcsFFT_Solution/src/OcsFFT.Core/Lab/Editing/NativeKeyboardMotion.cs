using System;
using System.Linq;
using Enf.OcsFFT.Core.Lab.Domain;

namespace Enf.OcsFFT.Core.Lab.Editing
{
    /// <summary>
    /// One keyboard operation on a fully seated native body. A planner must
    /// return the requested lattice pose, not silently snap to a nearby one.
    /// </summary>
    public sealed class NativeKeyboardMotion
    {
        private readonly ProjectPublicationPlan _publication;
        public ComponentInstanceId Owner { get; }
        public BoardId Board { get; }
        public Placement Requested { get; }
        public Placement Accepted { get; }
        public int Columns { get; }
        public int Rows { get; }
        public bool ChangesDocument => _publication.ChangesDocument;
        public string Label => _publication.Label;
        private NativeKeyboardMotion(LabProject source, ComponentInstanceId owner, double dx, double dy)
        {
            if(source == null) throw new ArgumentNullException(nameof(source));
            if(!double.IsFinite(dx) || !double.IsFinite(dy))
                throw new ArgumentException("Finite native keyboard displacement required.");
            var original = ProjectPhysicalEdits.Copy(source);
            var component = original.Graph.Component(owner)
                ?? throw new ArgumentException("Native keyboard selection no longer exists.");
            if(original.PhysicalParts.TryGet(owner, out _))
                throw new ArgumentException("Retained packages require retained rigid movement.");
            if(ReferenceMarkerPlacement.IsMarker(component))
                throw new ArgumentException("Datum markers do not have native two-lead package motion.");
            var contacts = original.BreadboardSeats.Seats.Where(s => s.Pin.Owner == owner).ToArray();
            if(contacts.Length == 0 || contacts.Length != component.Pins.Count)
                throw new ArgumentException("Exact keyboard lattice motion requires a fully seated native package.");
            var boards = contacts.Select(s => s.Location.BoardId).Distinct().ToArray();
            if(boards.Length != 1 || !original.Breadboards.TryGet(boards[0], out var board))
                throw new ArgumentException("Exact native keyboard motion requires one actual board frame.");
            if(!original.Placements.TryGet(owner, out var pose))
                throw new ArgumentException("Native keyboard motion requires saved original placement.");
            var step = WorkbenchLatticeStep.FromWorld(dx, dy, board.Definition.PitchM, board.Placement.RotationRadians);
            Owner = owner;
            Board = board.Id;
            Columns = step.Columns;
            Rows = step.Rows;
            Requested = new Placement(pose.X + step.WorldX, pose.Y + step.WorldY, pose.Z, pose.RotationRadians);
            if(step.IsZero)
            {
                Accepted = pose;
                _publication = new ProjectPublicationPlan("Native keyboard move", original, original);
                return;
            }
            var insertion = NativeProjectInsertion.Prepare(original, owner, Requested);
            if(!insertion.Ready)
                throw new ArgumentException("Exact keyboard destination refused: " + insertion.Result.Detail
                    + " " + insertion.Result.Remedy);
            var plan = insertion.Plan;
            if(plan.Board != Board)
                throw new ArgumentException("Keyboard movement cannot jump to another overlapping board.");
            Accepted = plan.Placement;
            RequireExact(Requested, Accepted);
            var candidate = insertion.Candidate();
            foreach(var contact in candidate.BreadboardSeats.Seats.Where(s => s.Pin.Owner == owner))
                if(contact.Location.BoardId != Board)
                    throw new ArgumentException("Keyboard candidate changed actual board ownership.");
            foreach(var pin in component.Pins)
            {
                var id = PinId.Of(owner, pin.Name);
                if(original.Graph.NetOf(id) != candidate.Graph.NetOf(id))
                    throw new ArgumentException("Keyboard movement changed explicit logical wiring.");
            }
            _publication = new ProjectPublicationPlan("Native keyboard move", original, candidate);
        }
        private static void RequireExact(Placement requested, Placement accepted)
        {
            const double tolerance = 1e-8;
            if(Math.Abs(requested.X - accepted.X) > tolerance
                || Math.Abs(requested.Y - accepted.Y) > tolerance
                || Math.Abs(requested.Z - accepted.Z) > tolerance
                || Math.Abs(Math.Sin(requested.RotationRadians - accepted.RotationRadians)) > tolerance
                || Math.Cos(requested.RotationRadians - accepted.RotationRadians) < 0)
                throw new ArgumentException("Planner proposed a different pose. Keyboard move refused instead of snapping back or shifting terminal order. "
                    +"Requested XYZ/angle: "+requested.X+", "+requested.Y+", "+requested.Z+" / "+requested.RotationRadians
                    +"; accepted: "+accepted.X+", "+accepted.Y+", "+accepted.Z+" / "+accepted.RotationRadians);
        }
        public static NativeKeyboardMotion Prepare(LabProject source, ComponentInstanceId owner, double dx, double dy)
        {
            return new NativeKeyboardMotion(source, owner, dx, dy);
        }
        public LabProject Original() => _publication.Before();
        public LabProject Candidate() => _publication.After();
        public bool Matches(LabProject authoritative) => _publication.MatchesBefore(authoritative);
        public ProjectPublicationPlan Publication() => new ProjectPublicationPlan(Label, Original(), Candidate());
        public string Describe()
        {
            return "Native keyboard move " + Owner + " on " + Board + ": " + Columns + " columns, " + Rows
                + " rows. Exact actual destination holes reviewed; no different snapped pose adopted."
                + " This is document preparation, not solver or visual acceptance.";
        }
    }
}
