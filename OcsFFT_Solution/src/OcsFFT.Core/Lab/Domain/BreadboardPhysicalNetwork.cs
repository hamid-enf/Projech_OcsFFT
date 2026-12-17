// =====================================================================
// ENF OcsFFT — Core / Lab / Domain / BreadboardPhysicalNetwork.cs
// ---------------------------------------------------------------------
// Physical breadboard contacts are NOT ideal graph merges.
//
// A seated component pin remains on its logical CircuitGraph net. A
// contact-resistance element connects that logical net to a per-hole copper
// node. Adjacent copper nodes are connected by distributed strip resistance.
// This preserves the identity of both sides of every physical interface and
// lets the existing MNA kernel solve the resulting network without a second
// electrical graph.
//
// The generic profile is explicitly ESTIMATED. It is an engineering starting
// point, not a manufacturer specification or a claim about a measured board.
// Replace it with measured values for quantitative work.
//
// Handbook: §10.2, §12.1, §20.4.
// =====================================================================

using System;
using System.Collections.Generic;
using System.Globalization;
using Enf.OcsFFT.Core.Lab.Solver;

namespace Enf.OcsFFT.Core.Lab.Domain
{
    public enum BreadboardContactKind
    {
        TerminalStrip = 0,
        PowerRail = 1
    }

    /// <summary>A physical hole identified by its conductive strip and
    /// position along that strip. Position is zero-based.</summary>
    public struct BreadboardContactLocation : IEquatable<BreadboardContactLocation>
    {
        public BoardId BoardId { get; private set; }
        public NetId StripId { get; private set; }
        public int Position { get; private set; }
        public BreadboardContactKind Kind { get; private set; }

        /// <summary>
        /// Compatibility constructor for the original single-board document.
        /// New multi-board code must pass the owning BoardId explicitly.
        /// </summary>
        public BreadboardContactLocation(NetId stripId, int position, BreadboardContactKind kind)
            : this(BreadboardWorkspace.MainBoardId, stripId, position, kind)
        {
        }

        public BreadboardContactLocation(BoardId boardId, NetId stripId,
            int position, BreadboardContactKind kind)
        {
            if (boardId.IsEmpty) throw new ArgumentException("a contact location needs a board id", nameof(boardId));
            if (stripId.IsEmpty) throw new ArgumentException("a contact location needs a strip id", nameof(stripId));
            if (position < 0) throw new ArgumentOutOfRangeException(nameof(position));
            if (kind != BreadboardContactKind.TerminalStrip && kind != BreadboardContactKind.PowerRail)
                throw new ArgumentOutOfRangeException(nameof(kind));

            // Strip identity and position are validated against the owning
            // board's immutable BreadboardDefinition. Keeping this value type
            // layout-agnostic allows custom column counts, tie-group sizes,
            // rail counts and rail lengths without weakening document checks.
            BoardId = boardId;
            StripId = stripId;
            Position = position;
            Kind = kind;
        }

        public bool Equals(BreadboardContactLocation other)
        {
            return BoardId.Equals(other.BoardId) && StripId.Equals(other.StripId)
                && Position == other.Position && Kind == other.Kind;
        }

        public override bool Equals(object obj)
        {
            return obj is BreadboardContactLocation
                && Equals((BreadboardContactLocation)obj);
        }

        public override int GetHashCode()
        {
            unchecked
            {
                int hash = BoardId.GetHashCode();
                hash = (hash * 397) ^ StripId.GetHashCode();
                hash = (hash * 397) ^ Position;
                return (hash * 397) ^ (int)Kind;
            }
        }

        public override string ToString()
        {
            return BoardId + "/" + StripId + "[" + Position.ToString(CultureInfo.InvariantCulture) + "]";
        }
    }

    /// <summary>One persisted terminal-to-hole seating operation.</summary>
    public sealed class BreadboardSeat
    {
        public PinId Pin { get; private set; }
        public BreadboardContactLocation Location { get; private set; }

        public BreadboardSeat(PinId pin, BreadboardContactLocation location)
        {
            if (pin.IsEmpty) throw new ArgumentException("a breadboard seat needs a pin id", nameof(pin));
            Pin = pin;
            Location = location;
        }
    }

    /// <summary>
    /// Persisted physical seating state. It records only the mechanical
    /// insertion; electrical resistance is supplied by the selected profile.
    /// </summary>
    public sealed class BreadboardSeatMap
    {
        private readonly SortedDictionary<string, BreadboardSeat> _byPin =
            new SortedDictionary<string, BreadboardSeat>(StringComparer.Ordinal);

        public int Count { get { return _byPin.Count; } }

        public void Seat(PinId pin, BreadboardContactLocation location)
        {
            if (pin.IsEmpty) throw new ArgumentException("a breadboard seat needs a pin id", nameof(pin));
            _byPin[pin.Value] = new BreadboardSeat(pin, location);
        }

        public bool TryGet(PinId pin, out BreadboardContactLocation location)
        {
            BreadboardSeat seat;
            if (!pin.IsEmpty && _byPin.TryGetValue(pin.Value, out seat))
            {
                location = seat.Location;
                return true;
            }
            location = default(BreadboardContactLocation);
            return false;
        }

        public bool Contains(PinId pin)
        {
            return !pin.IsEmpty && _byPin.ContainsKey(pin.Value);
        }

        public bool IsOccupied(BreadboardContactLocation location)
        {
            foreach (BreadboardSeat seat in _byPin.Values)
                if (seat.Location.Equals(location)) return true;
            return false;
        }

        public bool ContainsOwner(ComponentInstanceId owner)
        {
            if (owner.IsEmpty) return false;
            foreach (BreadboardSeat seat in _byPin.Values)
                if (seat.Pin.Owner == owner) return true;
            return false;
        }

        public bool Unseat(PinId pin)
        {
            return !pin.IsEmpty && _byPin.Remove(pin.Value);
        }

        public int RemoveComponent(ComponentInstanceId owner)
        {
            if (owner.IsEmpty) return 0;
            var remove = new List<string>();
            foreach (KeyValuePair<string,BreadboardSeat> pair in _byPin)
                if (pair.Value.Pin.Owner == owner) remove.Add(pair.Key);
            for (int i = 0; i < remove.Count; i++) _byPin.Remove(remove[i]);
            return remove.Count;
        }

        /// <summary>Seats in stable pin-id order, suitable for deterministic
        /// serialization and solver element generation.</summary>
        public IReadOnlyList<BreadboardSeat> Seats
        {
            get { return new List<BreadboardSeat>(_byPin.Values); }
        }

        public void CopyTo(BreadboardSeatMap destination)
        {
            if (destination == null) throw new ArgumentNullException(nameof(destination));
            destination._byPin.Clear();
            foreach (KeyValuePair<string, BreadboardSeat> item in _byPin)
                destination._byPin.Add(item.Key,
                    new BreadboardSeat(item.Value.Pin, item.Value.Location));
        }

        public BreadboardSeatMap Clone()
        {
            var copy = new BreadboardSeatMap();
            CopyTo(copy);
            return copy;
        }

        public IReadOnlyList<GraphProblem> Validate(CircuitGraph graph)
        {
            var problems = new List<GraphProblem>();
            var occupied = new HashSet<BreadboardContactLocation>();
            foreach (BreadboardSeat seat in _byPin.Values)
            {
                ComponentInstance component = graph == null ? null : graph.Component(seat.Pin.Owner);
                if (component == null || !component.HasPin(seat.Pin.PinName))
                {
                    problems.Add(new GraphProblem
                    {
                        Severity = "error",
                        Object = seat.Pin.ToString(),
                        Detail = "has a physical breadboard seat but the circuit graph has no matching pin.",
                        Remedy = "Restore the component pin or remove the stale physical seat."
                    });
                    continue;
                }

                NetId logicalNet = graph.NetOf(seat.Pin);
                if (logicalNet.IsEmpty || graph.Net(logicalNet) == null)
                {
                    problems.Add(new GraphProblem
                    {
                        Severity = "error",
                        Object = seat.Pin.ToString(),
                        Detail = "is mechanically seated but has no valid logical terminal-side net.",
                        Remedy = "Connect the pin to an existing logical net before seating it."
                    });
                }

                if (!occupied.Add(seat.Location))
                {
                    problems.Add(new GraphProblem
                    {
                        Severity = "error",
                        Object = seat.Location.ToString(),
                        Detail = "is assigned to more than one component pin.",
                        Remedy = "Move one lead to a different physical hole."
                    });
                }
            }
            return problems;
        }

        /// <summary>
        /// Full document validation: in addition to graph identity, each saved
        /// seat must agree with the package footprint and persisted placement.
        /// This prevents a malformed project from simulating one hole while
        /// drawing a pin over another.
        /// </summary>
        public IReadOnlyList<GraphProblem> Validate(CircuitGraph graph, PlacementMap placements)
        {
            return Validate(graph, placements,
                BreadboardWorkspace.CreateDefault(BreadboardElectricalProfile.CreateGenericEstimate()));
        }

        /// <summary>
        /// Full workspace validation. Component placements are in workspace
        /// coordinates; a board-aware inverse transform resolves the expected
        /// board-local hole without deriving connectivity from geometry.
        /// </summary>
        public IReadOnlyList<GraphProblem> Validate(CircuitGraph graph,
            PlacementMap placements, BreadboardWorkspace workspace,ValueMap values=null,ProjectPhysicalPartMap physicalParts=null)
        {
            var problems = new List<GraphProblem>(Validate(graph));
            if (graph == null || placements == null || workspace == null) return problems;

            foreach (BreadboardSeat seat in _byPin.Values)
            {
                ComponentInstance component = graph.Component(seat.Pin.Owner);
                if (component == null || !component.HasPin(seat.Pin.PinName))
                    continue;

                BreadboardInstance board;
                if (!workspace.TryGet(seat.Location.BoardId, out board))
                {
                    problems.Add(new GraphProblem
                    {
                        Severity = "error",
                        Object = seat.Pin.ToString(),
                        Detail = "is seated on missing board '" + seat.Location.BoardId + "'.",
                        Remedy = "Restore that board instance or move the terminal to an existing board."
                    });
                    continue;
                }

                if(Enf.OcsFFT.Core.Lab.Editing.ReferenceMarkerPlacement.IsMarker(component))
                {
                    string failure = Enf.OcsFFT.Core.Lab.Editing.ReferenceMarkerPlacement.Failure(component, placements, workspace, seat);
                    if(failure != null)
                        problems.Add(new GraphProblem {Severity="error", Object=seat.Pin.ToString(), Detail=failure,
                            Remedy="Restore the single datum terminal and its actual aperture placement; do not substitute a two-lead footprint."});
                    continue;
                }
                if(physicalParts!=null&&physicalParts.TryGet(component.Id,out _))
                {
                    string failure=Enf.OcsFFT.Core.Lab.Editing.ProjectPhysicalSeating.Failure(graph,placements,workspace,physicalParts,seat);
                    if(failure!=null) problems.Add(new GraphProblem {Severity="error",Object=seat.Pin.ToString(),Detail=failure,Remedy="Re-seat the actual retained lead pattern or detach the part; do not substitute a generic footprint."});
                    continue;
                }
                PartTemplate template = PartLibrary.Resolve(component,values);
                if (template == null || template.Footprint == null || (component.Pins.Count != 2&&!(component.Pins.Count==4&&RgbLedModel.IsDefinition(component.Definition.Value))&&!MagneticAssemblyModel.IsDefinition(component.Definition.Value)&&!(component.Pins.Count==3&&PotentiometerModel.Supports(component.Definition.Value))))
                {
                    problems.Add(new GraphProblem
                    {
                        Severity = "error",
                        Object = seat.Pin.ToString(),
                        Detail = "has a physical breadboard seat but no supported complete physical-terminal package footprint.",
                        Remedy = "Use an explicitly modeled two-terminal or four-pin RGB package before seating this pin."
                    });
                    continue;
                }

                Placement placement;
                if (!placements.TryGet(component.Id, out placement))
                {
                    problems.Add(new GraphProblem
                    {
                        Severity = "error",
                        Object = seat.Pin.ToString(),
                        Detail = "has a physical breadboard seat but its component has no saved placement.",
                        Remedy = "Restore the component placement or remove the physical seat."
                    });
                    continue;
                }

                int pinIndex = -1;
                for (int i = 0; i < component.Pins.Count; i++)
                    if (string.Equals(component.Pins[i].Name, seat.Pin.PinName,
                        StringComparison.Ordinal))
                    { pinIndex = i; break; }
                if (pinIndex < 0) continue;

                double t = (pinIndex / (double)(component.Pins.Count - 1)) - 0.5;
                double along = t * template.Footprint.PinPitchM;
                double c = Math.Cos(placement.RotationRadians);
                double sn = Math.Sin(placement.RotationRadians);
                double worldX = placement.X + along * c;
                double worldY = placement.Y + along * sn;
                BreadboardContactLocation actual;
                if (!board.TryGetContactLocationFromWorld(worldX, worldY, out actual)
                    || !actual.Equals(seat.Location))
                {
                    problems.Add(new GraphProblem
                    {
                        Severity = "error",
                        Object = seat.Pin.ToString(),
                        Detail = "is saved in " + seat.Location
                            + " but its package placement does not put the lead over that board's hole.",
                        Remedy = "Correct the workspace placement or re-seat the pin on its actual board."
                    });
                }
            }

            return problems;
        }
    }

    /// <summary>Electrical profile for one solderless breadboard.</summary>
    public sealed class BreadboardElectricalProfile
    {
        public ParameterSpec ContactResistance { get; private set; }
        public ParameterSpec CopperResistancePerPitch { get; private set; }
        public ParameterSpec CopperInductancePerPitch { get; }
        public ParameterSpec AdjacentContactCapacitance { get; }

        /// <summary>Zero means continuous rails. Otherwise this is the
        /// zero-based column at which the second rail segment begins.</summary>
        public int RailSecondSegmentStartsAtColumn { get; private set; }

        public BreadboardElectricalProfile(ParameterSpec contactResistance,
            ParameterSpec copperResistancePerPitch, int railSecondSegmentStartsAtColumn = 0,ParameterSpec copperInductancePerPitch=null,ParameterSpec adjacentContactCapacitance=null)
        {
            ValidateResistance(contactResistance, "contact resistance");
            ValidateResistance(copperResistancePerPitch, "copper resistance per pitch");
            if (!string.Equals(contactResistance.Unit, "ohm", StringComparison.Ordinal))
                throw new ArgumentException("contact resistance must use ohm units", nameof(contactResistance));
            if (!string.Equals(copperResistancePerPitch.Unit, "ohm/pitch", StringComparison.Ordinal))
                throw new ArgumentException("copper resistance per pitch must use ohm/pitch units", nameof(copperResistancePerPitch));
            if (railSecondSegmentStartsAtColumn < 0
                || railSecondSegmentStartsAtColumn > 200)
                throw new ArgumentOutOfRangeException(nameof(railSecondSegmentStartsAtColumn),
                    "rail split must be zero (continuous) or a valid position within a supported custom rail.");
            if(copperInductancePerPitch!=null) { ValidateResistance(copperInductancePerPitch,"strip inductance"); if(copperInductancePerPitch.Unit!="H/pitch") throw new ArgumentException("Strip inductance unit must be H/pitch."); }
            if(adjacentContactCapacitance!=null) { ValidateResistance(adjacentContactCapacitance,"contact coupling capacitance"); if(adjacentContactCapacitance.Unit!="F") throw new ArgumentException("Coupling capacitance unit must be F."); }
            CopperInductancePerPitch=copperInductancePerPitch; AdjacentContactCapacitance=adjacentContactCapacitance;
            ContactResistance = contactResistance;
            CopperResistancePerPitch = copperResistancePerPitch;
            RailSecondSegmentStartsAtColumn = railSecondSegmentStartsAtColumn;
        }

        public BreadboardElectricalProfile Clone()
        {
            return new BreadboardElectricalProfile(
                ContactResistance?.Clone(),
                CopperResistancePerPitch?.Clone(),
                RailSecondSegmentStartsAtColumn,
                CopperInductancePerPitch?.Clone(),
                AdjacentContactCapacitance?.Clone());
        }

        private static void ValidateResistance(ParameterSpec value, string name)
        {
            if (value == null) throw new ArgumentNullException(nameof(value), name + " is required");
            if (double.IsNaN(value.Min) || double.IsInfinity(value.Min)
                || double.IsNaN(value.Typ) || double.IsInfinity(value.Typ)
                || double.IsNaN(value.Max) || double.IsInfinity(value.Max))
                throw new ArgumentException(name + " must be finite");
            if (value.Min < 0.0 || value.Typ < 0.0 || value.Max < 0.0)
                throw new ArgumentException(name + " must be non-negative");
        }

        /// <summary>
        /// Explicitly estimated generic starting point. The uncertainty is
        /// intentionally broad; this profile must not be presented as a
        /// datasheet-calibrated breadboard model.
        /// </summary>
        public static BreadboardElectricalProfile CreateGenericEstimate()
        {
            var contact = ParameterSpec.Symmetric("Rcontact", "ohm", 0.05, 100.0,
                new Provenance(SourceKind.Estimated,
                    "generic solderless breadboard engineering estimate",
                    "replace with measurement of the actual board", 100.0));
            var copper = ParameterSpec.Symmetric("Rstrip", "ohm/pitch", 0.001, 100.0,
                new Provenance(SourceKind.Estimated,
                    "generic solderless breadboard engineering estimate",
                    "replace with measured strip resistance", 100.0));
            return new BreadboardElectricalProfile(contact, copper);
        }

        public bool UsesEstimatedParameters
        {
            get
            {
                return ContactResistance.Provenance.Source == SourceKind.Estimated
                    || CopperResistancePerPitch.Provenance.Source == SourceKind.Estimated
                    || (CopperInductancePerPitch!=null&&CopperInductancePerPitch.Provenance.Source==SourceKind.Estimated)
                    || (AdjacentContactCapacitance!=null&&AdjacentContactCapacitance.Provenance.Source==SourceKind.Estimated);
            }
        }

        internal NetId EffectiveStripId(BreadboardContactLocation location)
        {
            if (location.Kind != BreadboardContactKind.PowerRail
                || RailSecondSegmentStartsAtColumn == 0)
                return location.StripId;
            string segment = location.Position < RailSecondSegmentStartsAtColumn
                ? ".segmentA" : ".segmentB";
            return new NetId(location.StripId.Value + segment);
        }
    }

    public sealed class BreadboardPhysicalNetworkReport
    {
        public int SeatedPins;
        public int ContactElements;
        public int CopperSegments;
        public int InductiveSegments;
        public int CouplingCapacitors;
        public int JumperCount;
        public int RejectedSeats;
        public bool UsesEstimatedParameters;

        public string Summary()
        {
            return SeatedPins.ToString(CultureInfo.InvariantCulture) + " seated pin(s), "
                + ContactElements.ToString(CultureInfo.InvariantCulture) + " contact interface(s), "
                + CopperSegments.ToString(CultureInfo.InvariantCulture) + " copper segment(s), "
                + JumperCount.ToString(CultureInfo.InvariantCulture) + " jumper(s), "+InductiveSegments+" L segments, "+CouplingCapacitors+" contact coupling capacitors"
                + (UsesEstimatedParameters ? "; estimated profile — calibrate against the real board." : ".");
        }
    }

    /// <summary>
    /// Compiles physical seating into ordinary resistor elements and copper
    /// node identities in the graph supplied for this solve. This builder
    /// mutates that graph by adding reserved "$pbb." implementation nets and
    /// pruning obsolete ones. Callers must pass a disposable compilation copy,
    /// never the serialized/user-authored document graph.
    /// </summary>
    public static class BreadboardPhysicalNetworkBuilder
    {
        internal const string CopperNetPrefix = "$pbb.copper.";
        private const string ContactOwnerPrefix = "$pbb.contact.";
        private const string StripOwnerPrefix = "$pbb.strip.";
        public static ComponentInstanceId InstrumentLeadOwner(NetId terminal)
        {
            if(terminal.IsEmpty) throw new ArgumentException("An instrument lead needs its compiled terminal identity.");
            return new ComponentInstanceId("$pbb.instrument.contact."+terminal.Value+".lead");
        }

        public static List<LabElement> Build(CircuitGraph graph, BreadboardSeatMap seats,
            BreadboardElectricalProfile profile, out BreadboardPhysicalNetworkReport report)
        {
            if (profile == null) throw new ArgumentNullException(nameof(profile));
            return Build(graph, seats, BreadboardWorkspace.CreateDefault(profile), out report);
        }

        /// <summary>
        /// Compiles every board's seated contacts into one electrical model.
        /// Physical copper ids include BoardId, so identical local holes on
        /// different boards remain independent until an explicit circuit wire
        /// joins their logical nets.
        /// </summary>
        public static List<LabElement> Build(CircuitGraph graph, BreadboardSeatMap seats,
            BreadboardWorkspace workspace, out BreadboardPhysicalNetworkReport report,
            DcPowerSupply supply = null, SignalGenerator generator = null, BenchOscilloscope scope = null,double ambientCelsius=25)
        {
            if (graph == null) throw new ArgumentNullException(nameof(graph));
            if (seats == null) throw new ArgumentNullException(nameof(seats));
            if (workspace == null) throw new ArgumentNullException(nameof(workspace));

            if(supply!=null) supply.ValidateLocations(workspace,seats);
            if(generator!=null) generator.ValidateLocations(workspace,seats,supply);
            if(scope!=null) scope.ValidateLocations(workspace,seats,supply,generator);
            report = new BreadboardPhysicalNetworkReport();
            var elements = new List<LabElement>();
            var byStrip = new SortedDictionary<string, StripNetworkGroup>(StringComparer.Ordinal);
            var usedCopperNets = new HashSet<NetId>(NetIdComparer.Instance);
            var occupiedLocations = new HashSet<BreadboardContactLocation>();
            var couplingContacts=new Dictionary<BoardId,List<CouplingContact>>();

            IReadOnlyList<BreadboardSeat> assignments = seats.Seats;
            for (int i = 0; i < assignments.Count; i++)
            {
                BreadboardSeat seat = assignments[i];
                if (!occupiedLocations.Add(seat.Location))
                {
                    report.RejectedSeats++;
                    continue;
                }

                BreadboardInstance board;
                if (!workspace.TryGet(seat.Location.BoardId, out board))
                {
                    report.RejectedSeats++;
                    continue;
                }
                BreadboardElectricalProfile profile = board.ElectricalProfile;
                BreadboardContactStripDefinition stripDefinition =
                    board.Definition.FindStrip(seat.Location.StripId.Value);
                if (stripDefinition == null
                    || stripDefinition.Kind != seat.Location.Kind
                    || seat.Location.Position < 0
                    || seat.Location.Position >= stripDefinition.Count
                    || (seat.Location.Kind == BreadboardContactKind.PowerRail
                        && profile.RailSecondSegmentStartsAtColumn > board.Definition.RailColumns))
                {
                    report.RejectedSeats++;
                    continue;
                }
                report.UsesEstimatedParameters |= profile.UsesEstimatedParameters;

                ComponentInstance component = graph.Component(seat.Pin.Owner);
                if (component == null || !component.HasPin(seat.Pin.PinName))
                {
                    report.RejectedSeats++;
                    continue;
                }

                NetId logicalNet = graph.NetOf(seat.Pin);
                if (logicalNet.IsEmpty || graph.Net(logicalNet) == null)
                {
                    report.RejectedSeats++;
                    continue;
                }

                NetId effectiveStrip = profile.EffectiveStripId(seat.Location);
                NetId copperNode = CopperNodeId(seat.Location.BoardId,
                    effectiveStrip, seat.Location.Position);
                EnsureCopperNet(graph, copperNode);
                usedCopperNets.Add(copperNode);

                string stripKey = seat.Location.BoardId.Value.Length.ToString(
                    CultureInfo.InvariantCulture) + "."
                    + seat.Location.BoardId.Value + "." + effectiveStrip.Value;
                StripNetworkGroup stripGroup;
                if (!byStrip.TryGetValue(stripKey, out stripGroup))
                {
                    stripGroup = new StripNetworkGroup(seat.Location.BoardId,
                        effectiveStrip, profile);
                    byStrip.Add(stripKey, stripGroup);
                }
                stripGroup.Positions.Add(seat.Location.Position);
                RegisterCoupling(couplingContacts,seat.Location,copperNode);

                ComponentInstanceId contactOwner = ContactOwner(seat.Pin);
                EnsureSyntheticOwnerAvailable(graph, contactOwner);
                elements.Add(new LabElement(contactOwner, ElementKind.Resistor,
                    logicalNet, copperNode, ParameterFrom(profile.ContactResistance, "Rcontact")));
                report.ContactElements++;
                report.SeatedPins++;
            }

            workspace.ValidateJumperLocations();
            foreach (BreadboardJumper wire in workspace.Jumpers)
            {
                if (occupiedLocations.Contains(wire.Start) || occupiedLocations.Contains(wire.End))
                    throw new InvalidOperationException("jumper '" + wire.Id + "' shares an occupied hole");
                occupiedLocations.Add(wire.Start); occupiedLocations.Add(wire.End);
                var ends = new[] { wire.Start, wire.End };
                var terminals = new NetId[2];
                for (int end = 0; end < 2; end++)
                {
                    BreadboardContactLocation location = ends[end];
                    BreadboardInstance board;
                    workspace.TryGet(location.BoardId, out board);
                    BreadboardElectricalProfile profile = board.ElectricalProfile;
                    if (location.Kind == BreadboardContactKind.PowerRail
                        && profile.RailSecondSegmentStartsAtColumn > board.Definition.RailColumns)
                        throw new InvalidOperationException("jumper uses a rail with an invalid split");
                    NetId strip = profile.EffectiveStripId(location);
                    NetId node = CopperNodeId(location.BoardId, strip, location.Position);
                    EnsureCopperNet(graph, node); usedCopperNets.Add(node);
                    string key = location.BoardId.Value.Length.ToString(CultureInfo.InvariantCulture)
                        + "." + location.BoardId.Value + "." + strip.Value;
                    StripNetworkGroup group;
                    if (!byStrip.TryGetValue(key, out group))
                    {
                        group = new StripNetworkGroup(location.BoardId, strip, profile);
                        byStrip.Add(key, group);
                    }
                    group.Positions.Add(location.Position);
                    RegisterCoupling(couplingContacts,location,node);
                    NetId terminal = new NetId(CopperNetPrefix + "jumper." + wire.Id + "." + end);
                    EnsureCopperNet(graph, terminal); usedCopperNets.Add(terminal);
                    terminals[end] = terminal;
                    var contactOwner = new ComponentInstanceId("$pbb.jumper." + wire.Id + ".contact." + end);
                    EnsureSyntheticOwnerAvailable(graph, contactOwner);
                    elements.Add(new LabElement(contactOwner, ElementKind.Resistor,
                        terminal, node, ParameterFrom(profile.ContactResistance, "Rcontact")));
                    report.ContactElements++;
                    report.UsesEstimatedParameters |= profile.UsesEstimatedParameters;
                }
                var owner = new ComponentInstanceId("$pbb.jumper." + wire.Id);
                EnsureSyntheticOwnerAvailable(graph, owner);
                NetId wireEnd=terminals[1];
                ParameterSpec resistance=wire.Conductor==null?wire.Resistance:wire.Conductor.ResistanceAt(ambientCelsius,wire.Resistance);
                if(wire.Conductor!=null&&wire.Conductor.Inductance.Typ>0)
                {
                    wireEnd=new NetId(CopperNetPrefix+"jumper."+wire.Id+".seriesL");
                    EnsureCopperNet(graph,wireEnd); usedCopperNets.Add(wireEnd);
                    var lOwner=new ComponentInstanceId(owner.Value+".L"); EnsureSyntheticOwnerAvailable(graph,lOwner);
                    elements.Add(new LabElement(lOwner,ElementKind.Inductor,wireEnd,terminals[1],wire.Conductor.Inductance));
                    report.InductiveSegments++;
                }
                elements.Add(new LabElement(owner, ElementKind.Resistor,
                    terminals[0], wireEnd, resistance));
                report.JumperCount++;
                report.UsesEstimatedParameters |= resistance.Provenance.Source == SourceKind.Estimated;
            }

            // Instrument contacts participate in the SAME strip network as parts
            // and jumpers, including rail splits and finite contact resistance.
            var instrumentTips=new List<KeyValuePair<NetId,BreadboardContactLocation>>();
            if(supply!=null) foreach(var channel in supply.Channels)
            {
                if(channel.Positive.HasValue) instrumentTips.Add(new KeyValuePair<NetId,BreadboardContactLocation>(DcSupplyNetwork.Terminal(channel.Number,true),channel.Positive.Value));
                if(channel.Negative.HasValue) instrumentTips.Add(new KeyValuePair<NetId,BreadboardContactLocation>(DcSupplyNetwork.Terminal(channel.Number,false),channel.Negative.Value));
            }
            if(generator!=null) foreach(var channel in generator.Channels)
            {
                if(channel.Positive.HasValue) instrumentTips.Add(new KeyValuePair<NetId,BreadboardContactLocation>(GeneratorNetwork.Terminal(channel.Number,true),channel.Positive.Value));
                if(channel.Negative.HasValue) instrumentTips.Add(new KeyValuePair<NetId,BreadboardContactLocation>(GeneratorNetwork.Terminal(channel.Number,false),channel.Negative.Value));
            }
            if(scope!=null&&scope.HasTips)
            {
                if(scope.InputTopology==ScopeInputTopology.SharedCommon)
                { EnsureCopperNet(graph,BenchScopeNetwork.Common); usedCopperNets.Add(BenchScopeNetwork.Common); }
                foreach(var channel in scope.Channels)
                {
                    if(channel.Tip.HasValue||channel.Ground.HasValue)
                    { var common=BenchScopeNetwork.Return(scope,channel); EnsureCopperNet(graph,common); usedCopperNets.Add(common); }
                    if(channel.Tip.HasValue)
                    {
                        instrumentTips.Add(new KeyValuePair<NetId,BreadboardContactLocation>(BenchScopeNetwork.Terminal(channel.Number,true),channel.Tip.Value));
                        if(channel.Settings.Coupling==ScopeCoupling.AC)
                        { var input=BenchScopeNetwork.Input(channel); EnsureCopperNet(graph,input); usedCopperNets.Add(input); }
                    }
                    if(channel.Ground.HasValue) instrumentTips.Add(new KeyValuePair<NetId,BreadboardContactLocation>(BenchScopeNetwork.Terminal(channel.Number,false),channel.Ground.Value));
                }
            }
            foreach(var instrumentTip in instrumentTips)
                    {
                        BreadboardContactLocation location=instrumentTip.Value;
                        BreadboardInstance board; double hx,hy;
                        if (!workspace.TryGet(location.BoardId,out board)
                            || !board.Definition.TryGetHolePosition(location,out hx,out hy)
                            || !occupiedLocations.Add(location)
                            || workspace.IsJumperHoleOccupied(location))
                            throw new InvalidOperationException("Invalid or occupied instrument tip: "+location);
                        BreadboardElectricalProfile profile=board.ElectricalProfile;
                        NetId strip=profile.EffectiveStripId(location);
                        NetId node=CopperNodeId(location.BoardId,strip,location.Position);
                        EnsureCopperNet(graph,node); usedCopperNets.Add(node);
                        string key=location.BoardId.Value.Length.ToString(CultureInfo.InvariantCulture)
                            +"."+location.BoardId.Value+"."+strip.Value;
                        StripNetworkGroup group;
                        if(!byStrip.TryGetValue(key,out group))
                        { group=new StripNetworkGroup(location.BoardId,strip,profile); byStrip.Add(key,group); }
                        group.Positions.Add(location.Position);
                    RegisterCoupling(couplingContacts,location,node);
                        NetId terminal=instrumentTip.Key;
                        EnsureCopperNet(graph,terminal); usedCopperNets.Add(terminal);
                        var owner=new ComponentInstanceId("$pbb.instrument.contact."+terminal.Value);
                        EnsureSyntheticOwnerAvailable(graph,owner);
                        NetId contact=new NetId(terminal.Value+".lead");
                        EnsureCopperNet(graph,contact); usedCopperNets.Add(contact);
                        elements.Add(new LabElement(InstrumentLeadOwner(terminal),ElementKind.Resistor,terminal,contact,
                            ParameterSpec.Symmetric("Rlead","ohm",0.02,100,new Provenance(SourceKind.Estimated,
                                "virtual bench test lead","generic 0.02 ohm per lead estimate, not hardware calibration",100))));
                        elements.Add(new LabElement(owner,ElementKind.Resistor,contact,node,
                            ParameterFrom(profile.ContactResistance,"Rcontact")));
                        report.ContactElements++;
                        report.UsesEstimatedParameters|=profile.UsesEstimatedParameters;
                    }

            foreach (KeyValuePair<string, StripNetworkGroup> item in byStrip)
            {
                StripNetworkGroup stripGroup = item.Value;
                List<int> positions = stripGroup.Positions;
                if (positions.Count < 2) continue;
                int minimum = positions[0];
                int maximum = positions[0];
                for (int i = 1; i < positions.Count; i++)
                {
                    minimum = Math.Min(minimum, positions[i]);
                    maximum = Math.Max(maximum, positions[i]);
                }

                NetId previous = CopperNodeId(stripGroup.BoardId,
                    stripGroup.StripId, minimum);
                for (int position = minimum + 1; position <= maximum; position++)
                {
                    NetId current = CopperNodeId(stripGroup.BoardId,
                        stripGroup.StripId, position);
                    EnsureCopperNet(graph, current);
                    usedCopperNets.Add(current);
                    ComponentInstanceId stripOwner = StripOwner(stripGroup.BoardId,
                        stripGroup.StripId, position - 1);
                    EnsureSyntheticOwnerAvailable(graph, stripOwner);
                    NetId resistorEnd=current;
                    var inductance=stripGroup.Profile.CopperInductancePerPitch;
                    if(inductance!=null&&inductance.Typ>0)
                    {
                        resistorEnd=new NetId(CopperNetPrefix+"seriesL."+stripOwner.Value);
                        EnsureCopperNet(graph,resistorEnd); usedCopperNets.Add(resistorEnd);
                        var owner=new ComponentInstanceId(stripOwner.Value+".L"); EnsureSyntheticOwnerAvailable(graph,owner);
                        elements.Add(new LabElement(owner,ElementKind.Inductor,resistorEnd,current,ParameterFrom(inductance,"Lstrip","H")));
                        report.InductiveSegments++;
                    }
                    elements.Add(new LabElement(stripOwner,
                        ElementKind.Resistor, previous, resistorEnd,
                        ParameterFrom(stripGroup.Profile.CopperResistancePerPitch, "Rstrip")));
                    report.CopperSegments++;
                    previous = current;
                }
            }

            int couplingSerial=0;
            foreach(var pair in couplingContacts)
            {
                BreadboardInstance board; if(!workspace.TryGet(pair.Key,out board)) throw new InvalidOperationException("Coupling board disappeared.");
                var cap=board.ElectricalProfile.AdjacentContactCapacitance;
                if(cap==null||cap.Typ<=0) continue;
                var contacts=pair.Value;
                var neighborhood=new CouplingNeighborhood(board,contacts);
                var candidates=new List<int>();
                for(int i=0;i<contacts.Count;i++)
                {
                    neighborhood.Candidates(i,candidates);
                    foreach(int j in candidates)
                    {
                        var a=contacts[i]; var b=contacts[j];
                        if(neighborhood.Strip(i)==neighborhood.Strip(j)) continue;
                        double ax,ay,bx,by;
                        if(!neighborhood.Position(i,out ax,out ay)||!neighborhood.Position(j,out bx,out by))
                            throw new InvalidOperationException("Invalid contact geometry for capacitive coupling.");
                        double distance=(ax-bx)*(ax-bx)+(ay-by)*(ay-by),pitch=board.Definition.PitchM;
                        if(distance<1e-16||distance>pitch*pitch*1.01) continue;
                        var owner=new ComponentInstanceId("$pbb.coupling."+(couplingSerial++).ToString(CultureInfo.InvariantCulture));
                        EnsureSyntheticOwnerAvailable(graph,owner);
                        elements.Add(new LabElement(owner,ElementKind.Capacitor,a.Node,b.Node,ParameterFrom(cap,"Ccontact","F")));
                        report.CouplingCapacitors++;
                    }
                }
            }

            var syntheticOwners=new HashSet<ComponentInstanceId>();
            foreach(var element in elements) if(!syntheticOwners.Add(element.Owner))
                throw new InvalidOperationException("Physical element identity collision: "+element.Owner);

            // Remove copper nodes from a previously larger seating layout.
            // This also prunes pre-v5 single-board ids on the first rebuild.
            for (int i = graph.Nets.Count - 1; i >= 0; i--)
            {
                Net net = graph.Nets[i];
                if (net.Id.Value.StartsWith(CopperNetPrefix, StringComparison.Ordinal)
                    && string.Equals(net.Name, "Physical breadboard copper node", StringComparison.Ordinal)
                    && !usedCopperNets.Contains(net.Id)
                    && net.Pins.Count == 0 && !net.IsGround)
                    graph.RemoveEmptyNet(net.Id);
            }

            return elements;
        }

        private static void EnsureCopperNet(CircuitGraph graph, NetId id)
        {
            Net net = graph.Net(id);
            if (net == null)
            {
                net = graph.AddNet(id, false);
                net.Name = "Physical breadboard copper node";
                return;
            }
            if (net.IsGround || net.Pins.Count != 0
                || !string.Equals(net.Name, "Physical breadboard copper node", StringComparison.Ordinal))
                throw new InvalidOperationException(
                    "reserved physical copper node '" + id + "' collides with a user circuit net");
        }

        private static void EnsureSyntheticOwnerAvailable(CircuitGraph graph, ComponentInstanceId owner)
        {
            if (graph.Component(owner) != null)
                throw new InvalidOperationException(
                    "reserved physical breadboard element id '" + owner
                    + "' collides with a real component instance");
        }

        private static NetId CopperNodeId(BoardId board, NetId strip, int position)
        {
            // Length-prefix the board id so ids containing periods cannot
            // alias another board/strip tuple. All characters remain valid
            // in the strongly typed NetId alphabet.
            return new NetId(CopperNetPrefix
                + board.Value.Length.ToString(CultureInfo.InvariantCulture) + "."
                + board.Value + "." + strip.Value + "."
                + position.ToString("D2", CultureInfo.InvariantCulture));
        }

        private static ComponentInstanceId ContactOwner(PinId pin)
        {
            return new ComponentInstanceId(ContactOwnerPrefix + pin.Value);
        }

        private static ComponentInstanceId StripOwner(BoardId board, NetId strip,
            int leftPosition)
        {
            return new ComponentInstanceId(StripOwnerPrefix
                + board.Value.Length.ToString(CultureInfo.InvariantCulture) + "."
                + board.Value + "." + strip.Value + "."
                + leftPosition.ToString("D2", CultureInfo.InvariantCulture));
        }

        private static ParameterSpec ParameterFrom(ParameterSpec source, string name,string unit="ohm")
        {
            var parameter = new ParameterSpec(name, unit, source.Min, source.Typ, source.Max,
                source.Provenance);
            if (source.Validity != null)
                parameter.Validity = source.Validity;
            if (source.FrequencyValidity != null)
                parameter.ValidWithinFrequency(
                    source.FrequencyValidity.Min.Value,
                    source.FrequencyValidity.Max.Value);
            return parameter;
        }

        // Broad phase only. The original squared-distance predicate below
        // remains authoritative, with candidates restored to original j order.
        // No grid quantization, coordinate epsilon or coupling-order change.
        private sealed class CouplingNeighborhood
        {
            private readonly BreadboardInstance _board;
            private readonly List<CouplingContact> _contacts;
            private readonly NetId[] _strips;
            private readonly double[] _x,_y;
            private readonly int[] _byX;
            private readonly bool _valid;
            private readonly double _limit;
            internal CouplingNeighborhood(BreadboardInstance board,List<CouplingContact> contacts)
            {
                _board=board; _contacts=contacts;
                int count=contacts.Count;
                _strips=new NetId[count]; _x=new double[count]; _y=new double[count]; _byX=new int[count];
                bool valid=true;
                for(int i=0;i<count;i++)
                {
                    _strips[i]=board.ElectricalProfile.EffectiveStripId(contacts[i].Location);
                    bool found=board.Definition.TryGetHolePosition(contacts[i].Location,out _x[i],out _y[i]);
                    valid&=found&&double.IsFinite(_x[i])&&double.IsFinite(_y[i]);
                    _byX[i]=i;
                }
                _limit=board.Definition.PitchM*board.Definition.PitchM*1.01;
                _valid=valid&&double.IsFinite(_limit);
                if(_valid) Array.Sort(_byX,(a,b)=>
                { int order=_x[a].CompareTo(_x[b]); return order!=0?order:a.CompareTo(b); });
            }
            internal NetId Strip(int index) { return _strips[index]; }
            internal bool Position(int index,out double x,out double y)
            {
                if(_valid) { x=_x[index]; y=_y[index]; return true; }
                // Preserve the old lazy geometry check for malformed contacts,
                // including same-strip pairs that never inspect coordinates.
                return _board.Definition.TryGetHolePosition(_contacts[index].Location,out x,out y);
            }
            internal void Candidates(int index,List<int> result)
            {
                result.Clear();
                if(!_valid)
                {
                    for(int j=index+1;j<_contacts.Count;j++) result.Add(j);
                    return;
                }
                double origin=_x[index];
                int lo=0,hi=_byX.Length;
                // Compare squared differences directly; x +/- sqrt(limit)
                // bounds could round inward and lose a boundary pair.
                while(lo<hi)
                {
                    int mid=lo+(hi-lo)/2;
                    double coordinate=_x[_byX[mid]],dx=origin-coordinate;
                    if(coordinate<origin&&dx*dx>_limit) lo=mid+1;
                    else hi=mid;
                }
                for(int p=lo;p<_byX.Length;p++)
                {
                    int j=_byX[p]; double coordinate=_x[j],dx=origin-coordinate;
                    if(coordinate>origin&&dx*dx>_limit) break;
                    if(j>index) result.Add(j);
                }
                result.Sort();
            }
        }
        private sealed class CouplingContact
        {
            public BreadboardContactLocation Location; public NetId Node;
        }
        private static void RegisterCoupling(Dictionary<BoardId,List<CouplingContact>> map,BreadboardContactLocation location,NetId node)
        {
            List<CouplingContact> contacts;
            if(!map.TryGetValue(location.BoardId,out contacts)) { contacts=new List<CouplingContact>(); map.Add(location.BoardId,contacts); }
            contacts.Add(new CouplingContact {Location=location,Node=node});
        }
        private sealed class StripNetworkGroup
        {
            public readonly BoardId BoardId;
            public readonly NetId StripId;
            public readonly BreadboardElectricalProfile Profile;
            public readonly List<int> Positions = new List<int>();

            public StripNetworkGroup(BoardId boardId, NetId stripId,
                BreadboardElectricalProfile profile)
            {
                BoardId = boardId;
                StripId = stripId;
                Profile = profile;
            }
        }
    }
}