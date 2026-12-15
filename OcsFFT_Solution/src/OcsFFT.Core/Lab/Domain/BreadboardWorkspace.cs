// =====================================================================
// ENF OcsFFT — Core / Lab / Domain / BreadboardWorkspace.cs
// ---------------------------------------------------------------------
// A project may contain any practical number of independently placed
// breadboards. Board identity is part of every physical contact identity;
// local hole coordinates are transformed only for placement/rendering.
//
// This type contains no WPF or renderer dependency. The physical solver
// consumes BoardId + local contact identity + that board's electrical
// profile. The App layer is responsible for drawing each board instance.
// =====================================================================

using System;
using System.Collections.Generic;
using System.Globalization;

namespace Enf.OcsFFT.Core.Lab.Domain
{
    /// <summary>
    /// One placed board instance. The existing full-size 830-contact board is
    /// the first supported definition; DefinitionId makes the saved workspace
    /// extensible without making a particular board mesh the domain identity.
    /// </summary>
    public sealed class BreadboardInstance
    {
        public const string FullSize830DefinitionId = "breadboard.solderless.830";

        public BoardId Id { get; private set; }
        public string Name { get; private set; }
        public string DefinitionId { get; private set; }
        public BreadboardDefinition Definition { get; private set; }
        public Placement Placement { get; private set; }
        public BreadboardElectricalProfile ElectricalProfile { get; private set; }

        public BreadboardInstance(BoardId id, string name, string definitionId,
            Placement placement, BreadboardElectricalProfile electricalProfile)
            : this(id, name, ResolveDefinition(definitionId), placement, electricalProfile)
        {
        }

        public BreadboardInstance(BoardId id, string name, BreadboardDefinition definition,
            Placement placement, BreadboardElectricalProfile electricalProfile)
        {
            if (id.IsEmpty)
                throw new ArgumentException("a breadboard instance needs a stable board id.", nameof(id));
            if (string.IsNullOrWhiteSpace(name))
                throw new ArgumentException("a breadboard instance needs a display name.", nameof(name));
            if (definition == null)
                throw new ArgumentNullException(nameof(definition));

            Id = id;
            Name = name.Trim();
            Definition = definition;
            DefinitionId = definition.Id;
            Placement = new Placement(placement.X,placement.Y,placement.Z,placement.RotationRadians);
            ElectricalProfile = electricalProfile
                ?? BreadboardElectricalProfile.CreateGenericEstimate();
        }

        private static BreadboardDefinition ResolveDefinition(string definitionId)
        {
            if (string.Equals(definitionId, FullSize830DefinitionId, StringComparison.Ordinal))
                return BreadboardDefinition.CreateStandard830();
            throw new ArgumentException("no registered breadboard definition exists for id '"
                + (definitionId ?? "") + "'. A custom definition must be loaded with its geometry.", nameof(definitionId));
        }

        public void SetDefinition(BreadboardDefinition definition)
        {
            if (definition == null) throw new ArgumentNullException(nameof(definition));
            Definition = definition;
            DefinitionId = definition.Id;
        }

        public void SetPlacement(Placement placement)
        {
            Placement = new Placement(placement.X,placement.Y,placement.Z,placement.RotationRadians);
        }

        public void Rename(string name)
        {
            if (string.IsNullOrWhiteSpace(name))
                throw new ArgumentException("a breadboard display name cannot be empty.", nameof(name));
            Name = name.Trim();
        }

        public void SetElectricalProfile(BreadboardElectricalProfile profile)
        {
            if (profile == null) throw new ArgumentNullException(nameof(profile));
            ElectricalProfile = profile;
        }

        /// <summary>Transforms board-local metres into workspace/world metres.</summary>
        public void LocalToWorld(double localX, double localY, double localZ,
            out double worldX, out double worldY, out double worldZ)
        {
            RequireFinite(localX, nameof(localX));
            RequireFinite(localY, nameof(localY));
            RequireFinite(localZ, nameof(localZ));

            double c = Math.Cos(Placement.RotationRadians);
            double s = Math.Sin(Placement.RotationRadians);
            worldX = Placement.X + localX * c - localY * s;
            worldY = Placement.Y + localX * s + localY * c;
            worldZ = Placement.Z + localZ;
        }

        /// <summary>Transforms workspace/world metres into this board's local frame.</summary>
        public void WorldToLocal(double worldX, double worldY, double worldZ,
            out double localX, out double localY, out double localZ)
        {
            RequireFinite(worldX, nameof(worldX));
            RequireFinite(worldY, nameof(worldY));
            RequireFinite(worldZ, nameof(worldZ));

            double dx = worldX - Placement.X;
            double dy = worldY - Placement.Y;
            double c = Math.Cos(Placement.RotationRadians);
            double s = Math.Sin(Placement.RotationRadians);
            localX = dx * c + dy * s;
            localY = -dx * s + dy * c;
            localZ = worldZ - Placement.Z;
        }

        /// <summary>
        /// Resolves a world-space point to a physical hole on this board.
        /// The returned contact keeps this instance's BoardId; two boards at
        /// identical local coordinates can therefore never share copper nodes.
        /// </summary>
        public bool TryGetContactLocationFromWorld(double worldX, double worldY,
            out BreadboardContactLocation location)
        {
            double localX, localY, localZ;
            WorldToLocal(worldX, worldY, Placement.Z, out localX, out localY, out localZ);
            return BreadboardLayout.TryGetContactLocation(localX, localY, Id,
                Definition, out location);
        }

        public BreadboardInstance Clone()
        {
            return new BreadboardInstance(Id, Name, Definition, Placement, ElectricalProfile.Clone());
        }

        private static void RequireFinite(double value, string name)
        {
            if (double.IsNaN(value) || double.IsInfinity(value))
                throw new ArgumentException(name + " must be finite.", name);
        }
    }

    /// <summary>
    /// Stable, ordinal map of physical boards in a laboratory workspace.
    /// The map is independent of CircuitGraph: placing or moving a board
    /// changes neither electrical connectivity nor solver state.
    /// </summary>
    public sealed class BreadboardWorkspace
    {
        public static readonly BoardId MainBoardId = new BoardId("board.main");

        private readonly SortedDictionary<string, BreadboardInstance> _byId =
            new SortedDictionary<string, BreadboardInstance>(StringComparer.Ordinal);

        private readonly SortedDictionary<ComponentInstanceId,BoardId> _mounts =
            new SortedDictionary<ComponentInstanceId,BoardId>(Comparer<ComponentInstanceId>.Create(
                (a,b) => StringComparer.Ordinal.Compare(a.Value,b.Value)));
        public IReadOnlyDictionary<ComponentInstanceId,BoardId> Mounts { get { return _mounts; } }
        public void Mount(ComponentInstanceId component, BoardId board)
        {
            if (component.IsEmpty || !Contains(board)) throw new ArgumentException("Mount requires a component and an existing board.");
            _mounts[component] = board;
        }
        public bool TryGetMount(ComponentInstanceId component,out BoardId board)
        { return _mounts.TryGetValue(component,out board); }
        public bool Unmount(ComponentInstanceId component) { return _mounts.Remove(component); }

        private readonly List<BreadboardJumper> _jumpers = new List<BreadboardJumper>();
        public IReadOnlyList<BreadboardJumper> Jumpers { get { return _jumpers.AsReadOnly(); } }

        public bool IsJumperHoleOccupied(BreadboardContactLocation location)
        {
            foreach (BreadboardJumper wire in _jumpers)
                if (wire.Start.Equals(location) || wire.End.Equals(location)) return true;
            return false;
        }

        public void ValidateJumperLocations()
        {
            foreach (BreadboardJumper wire in _jumpers)
            {
                ValidateJumperEnd(wire.Start);
                ValidateJumperEnd(wire.End);
            }
        }

        private void ValidateJumperEnd(BreadboardContactLocation location)
        {
            BreadboardInstance board;
            double x, y;
            if (!TryGet(location.BoardId, out board)
                || !board.Definition.TryGetHolePosition(location, out x, out y))
                throw new ArgumentException("jumper endpoint does not identify a physical hole: " + location);
        }

        public void AddJumper(BreadboardJumper wire)
        {
            if (wire == null) throw new ArgumentNullException(nameof(wire));
            ValidateJumperEnd(wire.Start); ValidateJumperEnd(wire.End);
            foreach (BreadboardJumper existing in _jumpers)
                if (existing.Id == wire.Id) throw new ArgumentException("duplicate jumper id: " + wire.Id);
            if (IsJumperHoleOccupied(wire.Start) || IsJumperHoleOccupied(wire.End))
                throw new ArgumentException("a jumper endpoint hole is already occupied");
            _jumpers.Add(wire);
            _jumpers.Sort((a,b) => StringComparer.Ordinal.Compare(a.Id,b.Id));
        }

        public void ReplaceJumper(BreadboardJumper replacement)
        {
            if(replacement==null) throw new ArgumentNullException(nameof(replacement));
            int index = _jumpers.FindIndex(wire => wire.Id == replacement.Id);
            if (index < 0) throw new ArgumentException("jumper does not exist");
            BreadboardJumper old = _jumpers[index];
            _jumpers.RemoveAt(index);
            try { AddJumper(replacement); }
            catch { _jumpers.Insert(index, old); throw; }
        }

        public void ReplaceJumpersAtomically(IReadOnlyList<BreadboardJumper> replacements)
        {
            if (replacements == null || replacements.Count < 1 || replacements.Count > 64)
                throw new ArgumentException("Atomic jumper replacement supports 1..64 existing identities.");
            var byId = new Dictionary<string, BreadboardJumper>(StringComparer.Ordinal);
            var existingIds = new HashSet<string>(StringComparer.Ordinal);
            foreach (var wire in _jumpers)
                existingIds.Add(wire.Id);
            foreach (var replacement in replacements)
            {
                if (replacement == null || !existingIds.Contains(replacement.Id) || !byId.TryAdd(replacement.Id, replacement))
                    throw new ArgumentException("Atomic jumper batch has a null, absent or duplicate identity.");
                ValidateJumperEnd(replacement.Start);
                ValidateJumperEnd(replacement.End);
            }
            var final = new List<BreadboardJumper>(_jumpers.Count);
            var occupied = new HashSet<BreadboardContactLocation>();
            foreach (var wire in _jumpers)
            {
                BreadboardJumper replacement;
                var retained = byId.TryGetValue(wire.Id, out replacement) ? replacement : wire;
                if (!occupied.Add(retained.Start) || !occupied.Add(retained.End))
                    throw new ArgumentException("Final jumper batch assigns more than one lead to a physical hole.");
                final.Add(retained);
            }
            final.Sort((a, b) => StringComparer.Ordinal.Compare(a.Id, b.Id));
            // All geometry/identity validation and allocation precedes mutation.
            // This is a synchronous model transaction, not concurrent collection access.
            if (_jumpers.Capacity < final.Count)
                _jumpers.Capacity = final.Count;
            _jumpers.Clear();
            _jumpers.AddRange(final);
        }

        public bool RemoveJumper(string id)
        {
            return _jumpers.RemoveAll(wire => wire.Id == id) > 0;
        }

        public BreadboardWorkspace()
        {
            Add(CreateMainBoard(BreadboardElectricalProfile.CreateGenericEstimate()));
        }

        private BreadboardWorkspace(bool createMainBoard)
        {
            if (createMainBoard)
                Add(CreateMainBoard(BreadboardElectricalProfile.CreateGenericEstimate()));
        }

        public static BreadboardWorkspace CreateEmpty()
        {
            return new BreadboardWorkspace(false);
        }

        public static BreadboardWorkspace CreateDefault(BreadboardElectricalProfile profile)
        {
            var workspace = CreateEmpty();
            workspace.Add(CreateMainBoard(profile
                ?? BreadboardElectricalProfile.CreateGenericEstimate()));
            return workspace;
        }

        private static BreadboardInstance CreateMainBoard(BreadboardElectricalProfile profile)
        {
            return new BreadboardInstance(MainBoardId, "Main breadboard",
                BreadboardInstance.FullSize830DefinitionId,
                new Placement(0.0, 0.0, 0.0, 0.0), profile);
        }

        public int Count { get { return _byId.Count; } }

        public IReadOnlyList<BreadboardInstance> Boards
        {
            get { return new List<BreadboardInstance>(_byId.Values); }
        }

        public void Add(BreadboardInstance board)
        {
            if (board == null) throw new ArgumentNullException(nameof(board));
            if (_byId.ContainsKey(board.Id.Value))
                throw new ArgumentException("breadboard id '" + board.Id
                    + "' already exists in this workspace.", nameof(board));
            _byId.Add(board.Id.Value, board);
        }

        /// <summary>Replaces an instance with the same id, or adds it if new.</summary>
        public void Set(BreadboardInstance board)
        {
            if (board == null) throw new ArgumentNullException(nameof(board));
            _byId[board.Id.Value] = board;
        }

        public bool TryGet(BoardId id, out BreadboardInstance board)
        {
            if (id.IsEmpty)
            {
                board = null;
                return false;
            }
            return _byId.TryGetValue(id.Value, out board);
        }

        public bool Remove(BoardId id)
        {
            foreach (BoardId mounted in _mounts.Values)
                if (mounted == id) throw new InvalidOperationException("Unmount components before removing this board.");
            foreach (BreadboardJumper wire in _jumpers)
                if (wire.Start.BoardId == id || wire.End.BoardId == id)
                    throw new InvalidOperationException("Remove attached jumpers before removing this board.");
            return !id.IsEmpty && _byId.Remove(id.Value);
        }

        public bool Contains(BoardId id)
        {
            return !id.IsEmpty && _byId.ContainsKey(id.Value);
        }

        public BreadboardWorkspace Clone()
        {
            BreadboardWorkspace copy = CreateEmpty();
            foreach (BreadboardInstance board in _byId.Values)
                copy.Add(board.Clone());
            foreach (BreadboardJumper wire in _jumpers) copy.AddJumper(wire.Clone());
            foreach (KeyValuePair<ComponentInstanceId,BoardId> mount in _mounts) copy.Mount(mount.Key,mount.Value);
            return copy;
        }

        /// <summary>
        /// The old single-board property is retained as a compatibility seam.
        /// New code should obtain a profile through its BoardId.
        /// </summary>
        public BreadboardElectricalProfile MainBoardProfile
        {
            get
            {
                BreadboardInstance board;
                return TryGet(MainBoardId, out board)
                    ? board.ElectricalProfile
                    : BreadboardElectricalProfile.CreateGenericEstimate();
            }
            set
            {
                if (value == null) throw new ArgumentNullException(nameof(value));
                BreadboardInstance board;
                if (TryGet(MainBoardId, out board))
                    board.SetElectricalProfile(value);
                else
                    Add(CreateMainBoard(value));
            }
        }
    }
}
