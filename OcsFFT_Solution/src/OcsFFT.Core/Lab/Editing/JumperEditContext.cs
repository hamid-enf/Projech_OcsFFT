using System;
using System.Collections.Generic;
using Enf.OcsFFT.Core.Lab.Domain;
namespace Enf.OcsFFT.Core.Lab.Editing
{
    public sealed class JumperEditContext
    {
        public BreadboardWorkspace Workspace { get; }
        public BreadboardSeatMap Seats { get; }
        private readonly Func<BreadboardContactLocation, bool> _externalOccupied;
        public JumperEditContext(BreadboardWorkspace workspace, BreadboardSeatMap seats,
            Func<BreadboardContactLocation, bool> externalOccupied = null)
        {
            Workspace = workspace ?? throw new ArgumentNullException(nameof(workspace));
            Seats = seats ?? throw new ArgumentNullException(nameof(seats));
            _externalOccupied = externalOccupied;
        }
        public void ValidateHole(BreadboardContactLocation location)
        {
            BreadboardInstance board;
            double x, y;
            if (!Workspace.TryGet(location.BoardId, out board) || !board.Definition.TryGetHolePosition(location, out x, out y))
                throw new ArgumentException("Jumper edit refers to a nonexistent physical hole: " + location);
        }
        public bool IsOccupied(BreadboardContactLocation location, string exceptJumper = null)
        {
            if (Seats.IsOccupied(location) || _externalOccupied != null && _externalOccupied(location))
                return true;
            foreach (var wire in Workspace.Jumpers)
                if (wire.Id != exceptJumper && (wire.Start.Equals(location) || wire.End.Equals(location)))
                    return true;
            return false;
        }
        public void ValidateCandidate(BreadboardJumper candidate, string replacingId)
        {
            if (candidate == null || candidate.Id != replacingId)
                throw new ArgumentException("Jumper edit cannot rename or replace another jumper.");
            ValidateHole(candidate.Start);
            ValidateHole(candidate.End);
            if (candidate.Start.Equals(candidate.End))
                throw new ArgumentException("A jumper cannot occupy the same physical hole twice.");
            if (IsOccupied(candidate.Start, replacingId) || IsOccupied(candidate.End, replacingId))
                throw new InvalidOperationException("Destination hole is occupied by a component, another jumper or an instrument terminal.");
            if (candidate.Bends.Count > 256)
                throw new ArgumentException("Jumper edit exceeds 256 intermediate bends.");
            foreach (var bend in candidate.Bends)
            {
                if (!double.IsFinite(bend.X) || !double.IsFinite(bend.Y) || !double.IsFinite(bend.Z) ||
                    Math.Abs(bend.X) > 10 || Math.Abs(bend.Y) > 10 || Math.Abs(bend.Z) > 10)
                    throw new ArgumentException("Jumper bend outside supported finite 10 m local-coordinate envelope.");
            }
            ValidateFinalContacts(new[] { candidate });
        }
        public void ValidateBatchCandidates(IReadOnlyList<BreadboardJumper> candidates)
        {
            if (candidates == null || candidates.Count < 1 || candidates.Count > 64)
                throw new ArgumentException("Validate 1..64 jumper replacements as one final-state contact assignment.");
            var ids = new HashSet<string>(StringComparer.Ordinal);
            foreach (var candidate in candidates)
                if (candidate == null || !ids.Add(candidate.Id) || JumperEditValue.Find(Workspace, candidate.Id) == null)
                    throw new ArgumentException("Jumper batch contains a null, duplicate or nonexistent replacement id.");
            var holes = new HashSet<BreadboardContactLocation>();
            foreach (var wire in Workspace.Jumpers)
                if (!ids.Contains(wire.Id))
                {
                    holes.Add(wire.Start);
                    holes.Add(wire.End);
                }
            foreach (var candidate in candidates)
            {
                ValidateHole(candidate.Start);
                ValidateHole(candidate.End);
                foreach (var hole in new[] { candidate.Start, candidate.End })
                    if (!holes.Add(hole) || Seats.IsOccupied(hole) || _externalOccupied != null && _externalOccupied(hole))
                        throw new InvalidOperationException("Jumper batch final contact assignment conflicts with a peer, part or instrument.");
                if (candidate.Bends.Count > 256)
                    throw new ArgumentException("Batch jumper exceeds 256 intermediate controls.");
                foreach (var bend in candidate.Bends)
                    if (!double.IsFinite(bend.X) || !double.IsFinite(bend.Y) || !double.IsFinite(bend.Z) ||
                        Math.Abs(bend.X) > 10 || Math.Abs(bend.Y) > 10 || Math.Abs(bend.Z) > 10)
                        throw new ArgumentException("Batch jumper control outside finite 10 m support envelope.");
            }
            ValidateFinalContacts(candidates);
        }
        // Callback-free final pass: a provider may seat a part in an endpoint
        // that was already queried, or add a peer after the initial inventory pass.
        internal void ValidateFinalContacts(IReadOnlyList<BreadboardJumper> candidates)
        {
            var ids = new HashSet<string>(StringComparer.Ordinal);
            foreach (var candidate in candidates)
                ids.Add(candidate.Id);
            var occupied = new HashSet<BreadboardContactLocation>();
            foreach (var wire in Workspace.Jumpers)
                if (!ids.Contains(wire.Id))
                {
                    occupied.Add(wire.Start);
                    occupied.Add(wire.End);
                }
            foreach (var candidate in candidates)
            {
                ValidateHole(candidate.Start);
                ValidateHole(candidate.End);
                foreach (var hole in new[] { candidate.Start, candidate.End })
                    if (!occupied.Add(hole) || Seats.IsOccupied(hole))
                        throw new InvalidOperationException("Final jumper contacts changed during occupancy validation.");
            }
        }
        public WireRoutePoint Resolve(BreadboardContactLocation location)
        {
            ValidateHole(location);
            BreadboardInstance board;
            Workspace.TryGet(location.BoardId, out board);
            double x, y, wx, wy, wz;
            board.Definition.TryGetHolePosition(location, out x, out y);
            board.LocalToWorld(x, y, 0, out wx, out wy, out wz);
            return new WireRoutePoint(wx, wy, wz);
        }
    }
    internal sealed class JumperBoardGuard
    {
        private readonly BoardId _id;
        private readonly BreadboardDefinition _definition;
        private readonly Placement _placement;
        internal JumperBoardGuard(BreadboardInstance board)
        {
            _id = board.Id;
            _definition = board.Definition;
            _placement = board.Placement;
        }
        internal void Validate(BreadboardWorkspace workspace)
        {
            BreadboardInstance board;
            if (!workspace.TryGet(_id, out board) || !ReferenceEquals(board.Definition, _definition) ||
                board.Placement.X != _placement.X || board.Placement.Y != _placement.Y ||
                board.Placement.Z != _placement.Z || board.Placement.RotationRadians != _placement.RotationRadians)
                throw new InvalidOperationException("A supporting board moved, rotated, was replaced or resized since jumper preparation. Reprepare instead of replaying stale local geometry.");
        }
        internal static IReadOnlyList<JumperBoardGuard> Capture(BreadboardWorkspace workspace, BreadboardJumper before, BreadboardJumper after)
        {
            var ids = new HashSet<BoardId> { before.Start.BoardId, before.End.BoardId, after.Start.BoardId, after.End.BoardId };
            var guards = new List<JumperBoardGuard>();
            foreach (var id in ids)
            {
                BreadboardInstance board;
                if (!workspace.TryGet(id, out board))
                    throw new ArgumentException("Supporting board does not exist.");
                guards.Add(new JumperBoardGuard(board));
            }
            return guards.AsReadOnly();
        }
    }
}
