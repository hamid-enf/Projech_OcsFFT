// Frozen pre-coupling-index implementation; test-only.
using System;
using Enf.OcsFFT.Core.Lab.Domain;
using System.Collections.Generic;
using System.Globalization;
using Enf.OcsFFT.Core.Lab.Solver;

namespace Enf.OcsFFT.Core
{
    internal static class LegacyBreadboardPhysicalNetworkBuilder
    {
        internal const string CopperNetPrefix = "$pbb.copper.";
        private const string ContactOwnerPrefix = "$pbb.contact.";
        private const string StripOwnerPrefix = "$pbb.strip.";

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
                EnsureCopperNet(graph,BenchScopeNetwork.Common); usedCopperNets.Add(BenchScopeNetwork.Common);
                foreach(var channel in scope.Channels)
                {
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
                        elements.Add(new LabElement(new ComponentInstanceId(owner.Value+".lead"),ElementKind.Resistor,terminal,contact,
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
                for(int i=0;i<contacts.Count;i++) for(int j=i+1;j<contacts.Count;j++)
                {
                    var a=contacts[i]; var b=contacts[j];
                    if(board.ElectricalProfile.EffectiveStripId(a.Location)==board.ElectricalProfile.EffectiveStripId(b.Location)) continue;
                    double ax,ay,bx,by;
                    if(!board.Definition.TryGetHolePosition(a.Location,out ax,out ay)||!board.Definition.TryGetHolePosition(b.Location,out bx,out by))
                        throw new InvalidOperationException("Invalid contact geometry for capacitive coupling.");
                    double distance=(ax-bx)*(ax-bx)+(ay-by)*(ay-by),pitch=board.Definition.PitchM;
                    if(distance<1e-16||distance>pitch*pitch*1.01) continue;
                    var owner=new ComponentInstanceId("$pbb.coupling."+(couplingSerial++).ToString(CultureInfo.InvariantCulture));
                    EnsureSyntheticOwnerAvailable(graph,owner);
                    elements.Add(new LabElement(owner,ElementKind.Capacitor,a.Node,b.Node,ParameterFrom(cap,"Ccontact","F")));
                    report.CouplingCapacitors++;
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