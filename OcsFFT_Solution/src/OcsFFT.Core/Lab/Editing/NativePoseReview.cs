using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Globalization;
using System.Linq;
using System.Text;
using Enf.OcsFFT.Core.Lab.Domain;

namespace Enf.OcsFFT.Core.Lab.Editing
{
    public enum NativePoseProblem
    {
        MissingOwner,
        RetainedOwner,
        UnsupportedPackage,
        MissingBoard,
        UnsupportedTerminalInventory,
        LegacyIdealNet,
        OffAperture,
        DuplicateAperture,
        OccupiedByComponent,
        OccupiedByJumper,
        OccupiedBySupply,
        OccupiedByGenerator,
        OccupiedByScope,
        SharedCopper,
        WrongHeight,
        PlannerRefusal,
        DifferentBoard,
        DifferentPose,
        BodyConflict,
        IncompleteBodyCoverage
    }
    public sealed class NativePoseFinding
    {
        public NativePoseProblem Problem { get; }
        public PinId Pin { get; }
        public ComponentInstanceId Obstacle { get; }
        public string Detail { get; }
        public bool Blocks { get; }
        internal NativePoseFinding(NativePoseProblem problem, PinId pin,
            ComponentInstanceId obstacle, string detail, bool blocks)
        {
            Problem = problem;
            Pin = pin;
            Obstacle = obstacle;
            Detail = detail.Length <= 512 ? detail : detail.Substring(0, 512);
            Blocks = blocks;
        }
    }
    public sealed class NativeTerminalReview
    {
        public PinId Pin { get; }
        public int Index { get; }
        public ExteriorPoint Requested { get; }
        public BreadboardContactLocation? Hole { get; }
        public NetId EffectiveCopper { get; }
        public bool Occupied { get; }
        internal NativeTerminalReview(PinId pin, int index, ExteriorPoint requested,
            BreadboardContactLocation? hole, NetId copper, bool occupied)
        {
            Pin = pin;
            Index = index;
            Requested = requested;
            Hole = hole;
            EffectiveCopper = copper;
            Occupied = occupied;
        }
    }
    /// <summary>
    /// Bounded, detached explanation of an exact native pose. It is not a seat
    /// map or a publication permission. Existing insertion preparation remains
    /// authoritative and must still be called immediately before adoption.
    /// </summary>
    public sealed class NativePoseReview
    {
        public const int MaximumFindings = 64;
        public ComponentInstanceId Owner { get; }
        public BoardId Board { get; }
        public Placement Requested { get; }
        public Placement? PlannerPose { get; }
        public IReadOnlyList<NativePoseFinding> Findings { get; }
        public IReadOnlyList<NativeTerminalReview> Terminals { get; }
        public bool FindingsTruncated { get; private set; }
        public bool PlannerReviewed { get; }
        public bool PlannerReady { get; }
        public bool ExactPose { get; }
        public bool HasBlockingFindings => Findings.Any(f => f.Blocks);
        public bool ReadyForPreparation => PlannerReady && ExactPose && !HasBlockingFindings;
        public string PackageId { get; }
        public double ExpectedHeight { get; }
        public double PinSpan { get; }
        public double BoardPitch { get; }
        public bool ShuntApproved { get; }
        private NativePoseReview(LabProject source, ComponentInstanceId owner, BoardId boardId,
            Placement requested, bool allowShunt)
        {
            if(source == null) throw new ArgumentNullException(nameof(source));
            PhysicalMountGeometry.RequirePose(requested);
            Owner = owner;
            Board = boardId;
            Requested = requested;
            ShuntApproved = allowShunt;
            var findings = new List<NativePoseFinding>();
            var terminals = new List<NativeTerminalReview>();
            Findings = new ReadOnlyCollection<NativePoseFinding>(findings);
            Terminals = new ReadOnlyCollection<NativeTerminalReview>(terminals);
            void Add(NativePoseProblem kind, string detail, PinId pin = default(PinId),
                ComponentInstanceId obstacle = default(ComponentInstanceId), bool blocks = true)
            {
                if(findings.Count >= MaximumFindings)
                {
                    FindingsTruncated = true;
                    return;
                }
                findings.Add(new NativePoseFinding(kind, pin, obstacle, detail, blocks));
            }
            var component = source.Graph.Component(owner);
            if(component == null)
            {
                Add(NativePoseProblem.MissingOwner, "The selected component no longer exists.");
                return;
            }
            if(source.PhysicalParts.TryGet(owner, out _))
            {
                Add(NativePoseProblem.RetainedOwner, "Use retained original-package movement; do not replace its terminal inventory with a native footprint.");
                return;
            }
            var template = PartLibrary.Resolve(component, source.Values);
            if(template?.Footprint == null)
            {
                Add(NativePoseProblem.UnsupportedPackage, "No declared native footprint. An adapter is not fabricated by this diagnostic.");
                return;
            }
            var footprint = template.Footprint;
            PackageId = footprint.PackageId;
            PinSpan = footprint.PinPitchM;
            if(!source.Breadboards.TryGet(boardId, out var board))
            {
                Add(NativePoseProblem.MissingBoard, "The requested original board no longer exists.");
                return;
            }
            BoardPitch = board.Definition.PitchM;
            int count = component.Pins.Count;
            bool supported = count == 2
                || count == 3 && PotentiometerModel.Supports(component.Definition.Value)
                || count == 4 && RgbLedModel.IsDefinition(component.Definition.Value)
                || count >= 2 && count <= 64 && MagneticAssemblyModel.IsDefinition(component.Definition.Value);
            if(!supported || count > 64)
            {
                Add(NativePoseProblem.UnsupportedTerminalInventory, "No supported complete native inline terminal inventory. No two-terminal substitution is permitted.");
                return;
            }
            ExpectedHeight = board.Placement.Z + NativeSeatGeometry.BodyHeight(footprint, count);
            if(Math.Abs(requested.Z - ExpectedHeight) > NativePoseGeometry.PositionTolerance)
                Add(NativePoseProblem.WrongHeight, "Requested body height differs from the supported insertion height. A lifted preview is not an inserted package.");
            var holes = new HashSet<BreadboardContactLocation>();
            var copper = new HashSet<NetId>();
            for(int i = 0; i < count; i++)
            {
                var pin = PinId.Of(owner, component.Pins[i].Name);
                var net = source.Graph.NetOf(pin);
                if(!net.IsEmpty && net.Value.StartsWith("bb.", StringComparison.Ordinal))
                    Add(NativePoseProblem.LegacyIdealNet, "Disconnect legacy ideal bb.* wiring before adding actual physical contacts.", pin);
                var point = NativePoseGeometry.Terminal(requested, footprint, i, count);
                BreadboardContactLocation? location = null;
                NetId strip = default(NetId);
                bool occupied = false;
                if(!NativeSeatGeometry.TryExactHole(board, point, out var actual))
                    Add(NativePoseProblem.OffAperture, "Requested terminal axis is not an actual hole centre. Midpoint rotation can have a half-pitch parity mismatch; try an explicitly selected terminal pivot or lift to the bench.", pin);
                else
                {
                    location = actual;
                    if(!holes.Add(actual))
                        Add(NativePoseProblem.DuplicateAperture, "Two named terminals would claim the same physical aperture.", pin);
                    strip = board.ElectricalProfile.EffectiveStripId(actual);
                    if(!copper.Add(strip))
                        Add(NativePoseProblem.SharedCopper, "Two terminals would share continuous copper. Intentional shunting requires explicit confirmation.", pin, blocks: !allowShunt);
                    foreach(var seat in source.BreadboardSeats.Seats)
                    {
                        if(seat.Pin.Owner == owner || !seat.Location.Equals(actual)) continue;
                        occupied = true;
                        Add(NativePoseProblem.OccupiedByComponent, "Destination aperture is occupied by " + seat.Pin + ".", pin, seat.Pin.Owner);
                    }
                    if(source.Breadboards.IsJumperHoleOccupied(actual))
                    {
                        occupied = true;
                        Add(NativePoseProblem.OccupiedByJumper, "Destination aperture holds a breadboard jumper.", pin);
                    }
                    if(source.DcSupply.IsOccupied(actual))
                    {
                        occupied = true;
                        Add(NativePoseProblem.OccupiedBySupply, "Destination aperture holds a power-supply tip.", pin);
                    }
                    if(source.Generator.IsOccupied(actual))
                    {
                        occupied = true;
                        Add(NativePoseProblem.OccupiedByGenerator, "Destination aperture holds a generator tip.", pin);
                    }
                    if(source.Scope.IsOccupied(actual))
                    {
                        occupied = true;
                        Add(NativePoseProblem.OccupiedByScope, "Destination aperture holds a scope probe.", pin);
                    }
                }
                terminals.Add(new NativeTerminalReview(pin, i, point, location, strip, occupied));
            }
            NativeProjectInsertion insertion;
            try
            {
                insertion = NativeProjectInsertion.Prepare(source, owner, requested, allowShunt);
            }
            catch(ArgumentException error)
            {
                Add(NativePoseProblem.PlannerRefusal, "Strict native preparation refused the source or destination: " + error.Message);
                return;
            }
            PlannerReviewed = true;
            PlannerReady = insertion.Ready;
            var plan = insertion.Plan;
            if(plan != null)
            {
                PlannerPose = plan.Placement;
                ExactPose = plan.Board == boardId && NativePoseGeometry.Same(requested, plan.Placement);
                if(plan.Board != boardId)
                    Add(NativePoseProblem.DifferentBoard, "Nearest-fit planner selected a different board; exact movement cannot transfer board ownership.");
                if(!NativePoseGeometry.Same(requested, plan.Placement))
                    Add(NativePoseProblem.DifferentPose, "Nearest-fit planner proposed a different centre, height or heading. That proposal has not been adopted.");
            }
            if(!insertion.Ready)
                Add(NativePoseProblem.PlannerRefusal, insertion.Result.Detail + " " + insertion.Result.Remedy);
            if(insertion.BodyReview != null)
            {
                foreach(var conflict in insertion.BodyReview.Conflicts)
                    Add(NativePoseProblem.BodyConflict, "Declared package body overlaps " + conflict.Owner + ".", obstacle: conflict.Owner);
                foreach(var unresolved in insertion.BodyReview.Unresolved)
                    Add(NativePoseProblem.IncompleteBodyCoverage, "Body coverage unresolved: " + unresolved.Reason,
                        obstacle: unresolved.Owner, blocks: false);
            }
        }
        public static NativePoseReview Inspect(LabProject source, ComponentInstanceId owner,
            BoardId board, Placement requested, bool allowShunt = false)
        {
            return new NativePoseReview(source, owner, board, requested, allowShunt);
        }
        public bool Has(NativePoseProblem problem) => Findings.Any(f => f.Problem == problem);
        public string Describe(int maximumFindings = 6)
        {
            if(maximumFindings < 1 || maximumFindings > MaximumFindings)
                throw new ArgumentOutOfRangeException(nameof(maximumFindings));
            var text = new StringBuilder();
            text.Append("Exact native pose review: ").Append(Owner).Append(" on ").Append(Board)
                .Append("; ").Append(PackageId ?? "no declared package").Append('.');
            text.Append(" Span ").Append((PinSpan * 1000).ToString("G6", CultureInfo.InvariantCulture))
                .Append(" mm; board pitch ").Append((BoardPitch * 1000).ToString("G6", CultureInfo.InvariantCulture)).Append(" mm.");
            foreach(var finding in Findings.Take(maximumFindings))
            {
                text.Append('\n').Append(finding.Blocks ? "Refused: " : "Notice: ")
                    .Append(finding.Problem).Append(' ');
                if(!finding.Pin.IsEmpty) text.Append(finding.Pin).Append(": ");
                text.Append(finding.Detail);
            }
            if(Findings.Count > maximumFindings || FindingsTruncated)
                text.Append("\nAdditional findings omitted; no partial contact map was applied.");
            text.Append("\nExplanation only; existing insertion preparation and verified publication are still required.");
            return text.ToString();
        }
    }
}
