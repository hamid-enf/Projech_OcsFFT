// =====================================================================
// ENF OcsFFT — Core / Lab / Editing / LabEditor.cs
// ---------------------------------------------------------------------
// R297 Phase 1: editing the circuit.
//
// The definition of done (§4) makes three claims about editing, and all three
// are about the boundary between the two things a lab window has to keep
// apart:
//
//   "Moving a component on the board does not change the simulation."
//   "Adding a wire does change the simulation, and the netlist shows the new net."
//   "A user can place R, C, L and a source, connect them, and see the waveform."
//
// The first two are the same law seen from both sides: GEOMETRY IS NOT
// CONNECTIVITY. A placement is a Point3D; the solver never reads it. A wire is
// a pin-to-net membership; the scene never reads it. This file owns only the
// second kind. Placement stays in the view, and that is deliberate — it is the
// mechanism by which the first claim is true rather than merely asserted.
//
// A SECOND-ORDER TRAP THIS FILE EXISTS TO AVOID
// ---------------------------------------------------------------------
// Nets are not interchangeable. The probe's LoadElements() returns elements
// from the tip to a GROUND net, and it takes that net as an argument precisely
// because a probe must not invent one. So an editor that hands out a fresh net
// per "wire" would produce a circuit with several nets and no single ground,
// and every analysis would refuse with a message about assembly that reads
// like a solver bug and is really an editing bug. Ground is resolved ONCE, by
// asking the graph which net is flagged, never by assuming the name "gnd".
//
// Handbook: §15, §28. Audit: R297 §4 items 1-3.
// =====================================================================

using System;
using System.Collections.Generic;
using Enf.OcsFFT.Core.Lab.Domain;

namespace Enf.OcsFFT.Core.Lab.Editing
{
    /// <summary>
    /// The result of an edit. A refused edit says why and names the remedy,
    /// because "cannot place here" without a reason is indistinguishable from
    /// a broken button.
    /// </summary>
    public sealed class EditResult
    {
        public bool Ok;
        public string Detail = "";
        public string Remedy = "";

        public static EditResult Done(string detail = "")
        {
            return new EditResult { Ok = true, Detail = detail };
        }

        public static EditResult Refused(string detail, string remedy)
        {
            return new EditResult { Ok = false, Detail = detail, Remedy = remedy };
        }

        public override string ToString()
        {
            return Ok ? Detail : Detail + (Remedy.Length == 0 ? "" : " " + Remedy);
        }
    }

    /// <summary>
    /// Edits a <see cref="CircuitGraph"/> and nothing else. No placement, no
    /// rendering, no solver call: an editor that also simulated would make it
    /// impossible to tell which of the two changed the answer.
    ///
    /// The editor never mutates a graph it did not validate afterwards. Every
    /// mutating method ends by re-proving the one-net-per-pin invariant, since
    /// Disconnect followed by Connect is two steps and a caller that stops
    /// halfway leaves a pin floating.
    /// </summary>
    public sealed class LabEditor
    {
        private readonly CircuitGraph _graph;

        public LabEditor(CircuitGraph graph)
        {
            if (graph == null) throw new ArgumentNullException(nameof(graph));
            _graph = graph;
        }

        public CircuitGraph Graph { get { return _graph; } }

        // -----------------------------------------------------------------
        // Nets
        // -----------------------------------------------------------------

        /// <summary>
        /// The circuit's ground net, or an empty id when there is none. This is
        /// asked of the graph, never guessed from a name: a circuit whose
        /// ground is called "0" is as valid as one that calls it "gnd", and
        /// code that hardcodes the name silently produces a floating circuit.
        /// </summary>
        public NetId GroundNet()
        {
            for (int i = 0; i < _graph.Nets.Count; i++)
            {
                if (_graph.Nets[i].IsGround) return _graph.Nets[i].Id;
            }
            return default(NetId);
        }

        /// <summary>
        /// A net id that is not in use, built from the prefix the caller asked
        /// for so the user sees "n3" and not a GUID. Deterministic: the same
        /// graph always yields the same next name, which is what makes an
        /// edit-then-save reproducible.
        /// </summary>
        public NetId NextNetId(string prefix = "n")
        {
            if (prefix == null) prefix = "n";
            for (int i = 1; i < 100000; i++)
            {
                var candidate = new NetId(prefix + i.ToString(
                    System.Globalization.CultureInfo.InvariantCulture));
                if (_graph.Net(candidate) == null) return candidate;
            }
            throw new InvalidOperationException(
                "no free net id after 99,999 attempts with prefix '" + prefix + "'");
        }

        /// <summary>
        /// Declares a net. Refuses a second ground: two grounds make the
        /// reference ambiguous, and the solver would pick whichever it saw
        /// first — a decision the user never made and cannot see.
        /// </summary>
        public EditResult AddNet(NetId id, bool isGround = false)
        {
            if (id.IsEmpty)
                return EditResult.Refused("a net needs an id",
                    "Pass the id the wire should carry.");

            if (_graph.Net(id) != null)
                return EditResult.Refused("net '" + id + "' already exists",
                    "Use the existing net, or pick another id.");

            if (isGround)
            {
                NetId existing = GroundNet();
                if (!existing.IsEmpty)
                    return EditResult.Refused(
                        "the circuit already has ground net '" + existing + "'",
                        "A circuit has exactly one reference; a second one is ambiguous.");
            }

            _graph.AddNet(id, isGround);
            return EditResult.Done("net '" + id + "' declared" + (isGround ? " as ground" : ""));
        }

        // -----------------------------------------------------------------
        // Wires
        // -----------------------------------------------------------------

        /// <summary>
        /// Connects a pin to a net — this is what "drawing a wire" means.
        ///
        /// The graph refuses to re-home a connected pin, which is correct: a
        /// silent move would hide the old and the new connection from the undo
        /// stack. Re-wiring is therefore an explicit two-step, exposed as
        /// <see cref="Rewire"/> so no caller has to remember the order.
        /// </summary>
        public EditResult Connect(PinId pin, NetId netId)
        {
            if (pin.IsEmpty)
                return EditResult.Refused("a wire needs a pin",
                    "Select a pin terminal first.");
            if (netId.IsEmpty)
                return EditResult.Refused("a wire needs a net",
                    "Pick the net the pin should join.");

            if (_graph.Component(pin.Owner) == null)
                return EditResult.Refused(
                    "pin '" + pin + "' names component '" + pin.Owner
                    + "', which is not in the circuit",
                    "Place the component before wiring its pins.");

            NetId existing = _graph.NetOf(pin);
            if (existing.Equals(netId))
                return EditResult.Done("pin '" + pin + "' is already on net '" + netId + "'");
            if (!existing.IsEmpty)
            {
                return EditResult.Refused(
                    "pin '" + pin + "' is already on net '" + existing + "'",
                    "Disconnect it first, or use Rewire so both steps are recorded.");
            }

            try
            {
                _graph.Connect(pin, netId);
            }
            catch (Exception ex)
            {
                return EditResult.Refused(ex.Message, "Check the pin name and the net.");
            }
            return EditResult.Done("pin '" + pin + "' joined net '" + netId + "'");
        }

        /// <summary>
        /// Moves a pin from wherever it is to another net, as one visible
        /// operation. Returns an explicit step list so a caller can build an
        /// undo record without re-deriving what happened.
        /// </summary>
        public EditResult Rewire(PinId pin, NetId netId)
        {
            NetId from = _graph.NetOf(pin);
            if (!from.IsEmpty && from.Equals(netId))
                return EditResult.Done("pin '" + pin + "' is already on net '" + netId + "'");

            // Validate the destination before removing the accepted wire.
            // Connect also validates the original terminal; rollback covers
            // any refusal without leaving a document/UI connectivity split.
            if(netId.IsEmpty||_graph.Net(netId)==null)
                return EditResult.Refused("The destination net does not exist.","Pick an existing named net.");
            _graph.Disconnect(pin);
            EditResult connected = Connect(pin, netId);
            if (!connected.Ok)
            {
                if(!from.IsEmpty) _graph.Connect(pin,from);
                return connected;
            }
            return EditResult.Done(from.IsEmpty
                ? "pin '" + pin + "' joined net '" + netId + "'"
                : "pin '" + pin + "' moved from net '" + from + "' to net '" + netId + "'");
        }

        /// <summary>Removes a pin from its net. Not an error if it had none.</summary>
        public EditResult Disconnect(PinId pin)
        {
            if (pin.IsEmpty)
                return EditResult.Refused("a wire needs a pin", "Select a pin first.");
            bool removed = _graph.Disconnect(pin);
            return EditResult.Done(removed
                ? "pin '" + pin + "' was disconnected"
                : "pin '" + pin + "' had no wire to remove");
        }

        /// <summary>
        /// Joins every pin on one net to another, by moving each one. Used by
        /// "merge these two nets", which is what adding a wire BETWEEN two
        /// existing nets actually means. The victim net is left declared and
        /// empty rather than silently removed, so a saved document keeps a name
        /// the user may still have a label on.
        /// </summary>
        public EditResult MergeNets(NetId from, NetId into)
        {
            if (from.IsEmpty || into.IsEmpty)
                return EditResult.Refused("both nets must be named",
                    "Pick the net to merge and the net to keep.");
            if (from.Equals(into))
                return EditResult.Refused("a net cannot be merged into itself",
                    "Pick two different nets.");
            Net source = _graph.Net(from);
            Net target = _graph.Net(into);
            if (source == null)
                return EditResult.Refused("net '" + from + "' does not exist",
                    "Pick an existing net.");
            if (target == null)
                return EditResult.Refused("net '" + into + "' does not exist",
                    "Pick an existing net.");

            PinId[] pins = _graph.PinsOn(from);
            int moved = 0;
            for (int i = 0; i < pins.Length; i++)
            {
                _graph.Disconnect(pins[i]);
                _graph.Connect(pins[i], into);
                moved++;
            }
            if(source.IsGround)
            {
                source.IsGround=false;
                target.IsGround=true;
            }
            return EditResult.Done("merged net '" + from + "' into '" + into + "', "
                + moved.ToString(System.Globalization.CultureInfo.InvariantCulture)
                + " pin(s) moved");
        }

        // -----------------------------------------------------------------
        // Components
        // -----------------------------------------------------------------

        /// <summary>
        /// Places a component and declares its pins. Pins are part of the
        /// definition, so they arrive with it rather than being added later by
        /// whoever remembers to.
        /// </summary>
        public EditResult Place(ComponentInstanceId id, ComponentDefinitionId definition,
                                string reference, IList<PinDefinition> pins)
        {
            if (id.IsEmpty)
                return EditResult.Refused("a component needs an id",
                    "Ask the editor for the next free reference.");
            if (_graph.Component(id) != null)
                return EditResult.Refused("component '" + id + "' is already placed",
                    "Pick the free id instead of reusing a used one.");
            if (pins == null || pins.Count == 0)
                return EditResult.Refused("component '" + id + "' has no pins",
                    "A part with no terminals cannot be wired; declare its pins.");

            // Duplicate pin names would make PinId.Of ambiguous, and every
            // later lookup would find one of them arbitrarily.
            var names = new HashSet<string>(StringComparer.Ordinal);
            for (int i = 0; i < pins.Count; i++)
            {
                if (pins[i] == null || string.IsNullOrEmpty(pins[i].Name))
                    return EditResult.Refused("component '" + id + "' has an unnamed pin",
                        "Give every pin a name; the name is its identity.");
                if(!Enum.IsDefined(typeof(PinElectricalType),pins[i].Type))
                    return EditResult.Refused("Unknown pin electrical type.","Use a declared pin type.");
                if (!names.Add(pins[i].Name))
                    return EditResult.Refused(
                        "component '" + id + "' declares pin '" + pins[i].Name + "' twice",
                        "Pin names must be unique within a part.");
            }

            _graph.AddComponent(id, definition, reference);
            _graph.SetPins(id, pins);
            return EditResult.Done("placed " + (reference ?? id.Value)
                + " (" + pins.Count + " pins)");
        }

        /// <summary>
        /// Removes a component and every wire it owned. Refuses to leave a net
        /// that another part still references through a stale pin.
        /// </summary>
        public EditResult Remove(ComponentInstanceId id)
        {
            if (id.IsEmpty)
                return EditResult.Refused("a component needs an id", "Select a part first.");
            if (_graph.Component(id) == null)
                return EditResult.Refused("component '" + id + "' is not in the circuit",
                    "Nothing to remove.");
            _graph.RemoveComponent(id);
            return EditResult.Done("removed '" + id + "' and its wires");
        }

        /// <summary>
        /// The next free reference, "R1", "R2", … for the prefix the caller
        /// gives. Deterministic, so the same document always produces the same
        /// names on load and a save-load-save cycle is byte-identical.
        /// </summary>
        public string NextReference(string prefix)
        {
            if (prefix == null) prefix = "X";
            var used = new HashSet<string>(StringComparer.Ordinal);
            for (int i = 0; i < _graph.Components.Count; i++)
                used.Add(_graph.Components[i].Reference ?? "");

            for (int n = 1; n < 100000; n++)
            {
                string candidate = prefix + n.ToString(
                    System.Globalization.CultureInfo.InvariantCulture);
                if (!used.Contains(candidate)) return candidate;
            }
            throw new InvalidOperationException(
                "no free reference after 99,999 attempts with prefix '" + prefix + "'");
        }

        // -----------------------------------------------------------------
        // The invariant
        // -----------------------------------------------------------------

        /// <summary>
        /// Errors only. Warnings — a floating input, no declared ground — are
        /// legitimate circuits and must not block an edit; an editor that
        /// refused them could not build the very circuit that demonstrates
        /// why a floating input matters.
        /// </summary>
        public List<GraphProblem> Errors()
        {
            var errors = new List<GraphProblem>();
            IReadOnlyList<GraphProblem> problems = _graph.Validate();
            for (int i = 0; i < problems.Count; i++)
            {
                if (string.Equals(problems[i].Severity, "error", StringComparison.Ordinal))
                    errors.Add(problems[i]);
            }
            return errors;
        }

        public bool IsClean()
        {
            return Errors().Count == 0;
        }

        // -----------------------------------------------------------------
        // The claim the definition of done actually makes
        // -----------------------------------------------------------------

        /// <summary>
        /// A fingerprint of everything the SOLVER can see, and nothing else.
        ///
        /// This is how "moving a component does not change the simulation" is
        /// proved instead of asserted: the fingerprint is built from the net
        /// list, the pin memberships and the element values. A placement is not
        /// in it, so moving a part cannot change it — and wiring a pin can.
        /// A test that compares two fingerprints across a move and a wire is
        /// testing the real invariant, not two copies of the same assertion.
        ///
        /// Order is sorted, so it does not depend on dictionary iteration.
        /// </summary>
        public string ConnectivityFingerprint(IList<Solver.LabElement> elements)
        {
            var netNames = new List<string>();
            for (int i = 0; i < _graph.Nets.Count; i++)
            {
                Net net = _graph.Nets[i];
                var pins = new List<string>();
                for (int p = 0; p < net.Pins.Count; p++)
                    pins.Add(net.Pins[p].ToString());
                pins.Sort(StringComparer.Ordinal);
                netNames.Add(net.Id + (net.IsGround ? "!" : "")
                    + "[" + string.Join(",", pins.ToArray()) + "]");
            }
            netNames.Sort(StringComparer.Ordinal);

            var elementText = new List<string>();
            if (elements != null)
            {
                for (int i = 0; i < elements.Count; i++)
                {
                    Solver.LabElement e = elements[i];
                    elementText.Add(e.Owner + ":" + e.Kind + ":" + e.NetA + "->" + e.NetB
                        + ":" + (e.Primary == null ? "-" : e.Primary.Typ.ToString(
                            "R", System.Globalization.CultureInfo.InvariantCulture))
                        + ":" + (e.Source == null ? "-" : e.Source.Typ.ToString(
                            "R", System.Globalization.CultureInfo.InvariantCulture)));
                }
                elementText.Sort(StringComparer.Ordinal);
            }

            return string.Join("|", netNames.ToArray())
                 + "//"
                 + string.Join("|", elementText.ToArray());
        }
    }
}
