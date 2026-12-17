// =====================================================================
// ENF OcsFFT — Core / Lab / Domain / CircuitGraph.cs
// ---------------------------------------------------------------------
// THE single source of connectivity for the Circuit Laboratory.
//
// Architecture Law 1, restated as code: this class is the only place in
// the laboratory that may say two pins are connected. The 3D workbench
// draws where copper looks like it is; the breadboard draws tie-strips;
// the solver asks this class what is joined. There is no second copy.
//
// The invariant that makes it trustworthy: a PinId appears in at most ONE
// net. This is enforced on every mutation and proven by
// Validate(), not assumed. A pin in two nets is the classic schematic bug
// that silently produces a plausible wrong answer, so it is a hard error
// here rather than a warning somewhere downstream.
//
// Handbook: §3.3 (one source of truth), §15 (schematic and 3D are
// complementary), §28 (3D and schematic must not be two sources).
// =====================================================================

using System;
using System.Collections.Generic;

namespace Enf.OcsFFT.Core.Lab.Domain
{
    /// <summary>What is wrong with a graph. Every entry names the object at
    /// fault, because "circuit invalid" helps nobody (handbook §20.4).</summary>
    public sealed class GraphProblem
    {
        public string Severity;   // "error" | "warning"
        public string Object;     // id of the thing at fault
        public string Detail;
        public string Remedy;     // what the user should do about it

        public override string ToString()
        {
            return Severity + ": " + Object + " — " + Detail
                 + (string.IsNullOrEmpty(Remedy) ? "" : " (" + Remedy + ")");
        }
    }

    /// <summary>One component placed in a project.</summary>
    public sealed class ComponentInstance
    {
        public ComponentInstanceId Id;
        public ComponentDefinitionId Definition;

        /// <summary>Pin names this instance exposes, in the definition's
        /// order. Kept here so the graph can validate a net reference
        /// without reaching into a library that may not be loaded.</summary>
        public readonly List<PinDefinition> Pins = new List<PinDefinition>();

        /// <summary>Free-form user reference ("R3"). Never an identity.</summary>
        public string Reference = "";

        public bool HasPin(string name)
        {
            for (int i = 0; i < Pins.Count; i++)
                if (string.Equals(Pins[i].Name, name, StringComparison.Ordinal)) return true;
            return false;
        }

        public PinElectricalType TypeOf(string name)
        {
            for (int i = 0; i < Pins.Count; i++)
                if (string.Equals(Pins[i].Name, name, StringComparison.Ordinal))
                    return Pins[i].Type;
            return PinElectricalType.Passive;
        }
    }

    /// <summary>An electrical node. Membership of a pin in this list IS the
    /// connection; there is no other representation anywhere.</summary>
    public sealed class Net
    {
        public NetId Id;
        /// <summary>Human name for the netlist ("n$div_mid"). Never an identity.</summary>
        public string Name = "";

        /// <summary>True for the reference node (ground). Exactly one net may
        /// be ground, and the solver maps it to node 0.</summary>
        public bool IsGround;

        /// <summary>Every pin electrically joined here, in insertion order so a
        /// netlist is reproducible. Uniqueness is maintained by CircuitGraph.</summary>
        public readonly List<PinId> Pins = new List<PinId>();

        public bool Contains(PinId pin)
        {
            for (int i = 0; i < Pins.Count; i++) if (Pins[i].Equals(pin)) return true;
            return false;
        }
    }

    /// <summary>
    /// The circuit. Mutable through explicit methods, and every mutation keeps
    /// the "one net per pin" invariant; Validate() re-proves it for callers
    /// that loaded from a file.
    /// </summary>
    public sealed class CircuitGraph
    {
        // Compilation-only policy. Persisted reference markers are ordinary
        // one-pin document components; these derived hints are never earth bonds.
        internal bool IndependentIslandDatums;
        internal readonly List<NetId> ExplicitSolverDatums=new List<NetId>();
        internal readonly List<NetId> PreferredSolverDatums=new List<NetId>();
        internal void CopySolverReferencePolicy(CircuitGraph source)
        {
            IndependentIslandDatums=source.IndependentIslandDatums;
            ExplicitSolverDatums.Clear(); ExplicitSolverDatums.AddRange(source.ExplicitSolverDatums);
            PreferredSolverDatums.Clear(); PreferredSolverDatums.AddRange(source.PreferredSolverDatums);
        }
        private readonly List<ComponentInstance> _components = new List<ComponentInstance>();
        private readonly List<Net> _nets = new List<Net>();

        private readonly Dictionary<ComponentInstanceId, ComponentInstance> _byInstance
            = new Dictionary<ComponentInstanceId, ComponentInstance>(InstanceIdComparer.Instance);
        private readonly Dictionary<NetId, Net> _byNet
            = new Dictionary<NetId, Net>(NetIdComparer.Instance);
        // The invariant: one net per pin. This map IS the invariant, kept
        // incrementally so a violation is caught at the moment of the bug
        // rather than at the next validate.
        private readonly Dictionary<PinId, NetId> _netOfPin
            = new Dictionary<PinId, NetId>(PinIdComparer.Instance);

        public IReadOnlyList<ComponentInstance> Components { get { return _components; } }
        public IReadOnlyList<Net> Nets { get { return _nets; } }
        public int NetCount { get { return _nets.Count; } }
        public int ComponentCount { get { return _components.Count; } }
        public int PinConnectionCount { get { return _netOfPin.Count; } }

        // -----------------------------------------------------------------
        // Components
        // -----------------------------------------------------------------

        public ComponentInstance AddComponent(ComponentInstanceId id,
            ComponentDefinitionId definition, string reference)
        {
            if (id.IsEmpty) throw new ArgumentException("id is empty.", "id");
            if (_byInstance.ContainsKey(id))
                throw new InvalidOperationException("Component '" + id + "' already exists.");

            var instance = new ComponentInstance
            {
                Id = id,
                Definition = definition,
                Reference = reference ?? ""
            };
            _components.Add(instance);
            _byInstance.Add(id, instance);
            return instance;
        }

        public ComponentInstance Component(ComponentInstanceId id)
        {
            ComponentInstance instance;
            return _byInstance.TryGetValue(id, out instance) ? instance : null;
        }

        /// <summary>Declares the pins of an instance. Called by the loader once
        /// the definition's pin list is known.</summary>
        public void SetPins(ComponentInstanceId id, IEnumerable<PinDefinition> pins)
        {
            ComponentInstance instance = Component(id);
            if (instance == null)
                throw new InvalidOperationException("No component '" + id + "'.");

            // Materialise and validate before touching the live instance. A
            // caller may pass a lazy sequence that throws halfway through, and
            // a duplicate/null pin name would make PinId identity ambiguous.
            var replacement = new List<PinDefinition>();
            var names = new HashSet<string>(StringComparer.Ordinal);
            if (pins != null)
            {
                foreach (PinDefinition pin in pins)
                {
                    if (pin == null)
                        throw new ArgumentException("A component pin definition cannot be null.", nameof(pins));
                    if (string.IsNullOrEmpty(pin.Name))
                        throw new ArgumentException("A component pin must have a non-empty name.", nameof(pins));
                    if (!Enum.IsDefined(typeof(PinElectricalType), pin.Type))
                        throw new ArgumentException("Pin '" + pin.Name + "' has an unknown electrical type.", nameof(pins));
                    if (!names.Add(pin.Name))
                        throw new ArgumentException("Component '" + id + "' declares pin '" + pin.Name + "' more than once.", nameof(pins));

                    // Do not retain mutable objects owned by the caller.
                    replacement.Add(new PinDefinition(pin.Name, pin.Type, pin.Number));
                }
            }

            // A connected PinId is an electrical identity. Removing it,
            // renaming it, or changing its electrical type would leave Net.Pins
            // and _netOfPin describing a connection to a pin the component no
            // longer exposes. Refuse the entire change atomically; callers must
            // explicitly disconnect/rebuild the graph before changing identity.
            for (int i = 0; i < instance.Pins.Count; i++)
            {
                PinDefinition current = instance.Pins[i];
                NetId existingNet;
                if (!_netOfPin.TryGetValue(PinId.Of(id, current.Name), out existingNet))
                    continue;

                PinDefinition next = null;
                for (int p = 0; p < replacement.Count; p++)
                {
                    if (string.Equals(replacement[p].Name, current.Name, StringComparison.Ordinal))
                    {
                        next = replacement[p];
                        break;
                    }
                }

                if (next == null || next.Type != current.Type)
                    throw new InvalidOperationException(
                        "Cannot redefine connected pin '" + current.Name + "' on component '" + id
                        + "' (net '" + existingNet + "'). Disconnect the pin before removing, renaming,"
                        + " or changing its electrical type.");
            }

            instance.Pins.Clear();
            instance.Pins.AddRange(replacement);
        }

        /// <summary>Removes a component and every net membership it owned, so a
        /// delete can never leave a dangling pin reference behind.</summary>
        public void RemoveComponent(ComponentInstanceId id)
        {
            ComponentInstance instance = Component(id);
            if (instance == null) return;

            for (int i = 0; i < instance.Pins.Count; i++)
            {
                PinId pin = PinId.Of(id, instance.Pins[i].Name);
                NetId netId;
                if (_netOfPin.TryGetValue(pin, out netId))
                {
                    _netOfPin.Remove(pin);
                    Net net = _byNet[netId];
                    net.Pins.RemoveAll(p => p.Equals(pin));
                }
            }
            _components.Remove(instance);
            _byInstance.Remove(id);
        }

        // -----------------------------------------------------------------
        // Nets and connectivity
        // -----------------------------------------------------------------

        public Net AddNet(NetId id, bool isGround)
        {
            if (id.IsEmpty) throw new ArgumentException("id is empty.", "id");
            if (_byNet.ContainsKey(id))
                throw new InvalidOperationException("Net '" + id + "' already exists.");
            if (isGround)
            {
                for (int i = 0; i < _nets.Count; i++)
                    if (_nets[i].IsGround)
                        throw new InvalidOperationException(
                            "A ground net already exists ('" + _nets[i].Id
                            + "'). Exactly one net may be ground.");
            }
            var net = new Net { Id = id, IsGround = isGround };
            _nets.Add(net);
            _byNet.Add(id, net);
            return net;
        }

        public Net Net(NetId id)
        {
            Net net;
            return _byNet.TryGetValue(id, out net) ? net : null;
        }

        /// <summary>The reference (ground) net, or null when none is declared.</summary>
        public Net Ground
        {
            get
            {
                for (int i = 0; i < _nets.Count; i++) if (_nets[i].IsGround) return _nets[i];
                return null;
            }
        }

        public NetId NetOf(PinId pin)
        {
            NetId netId;
            return _netOfPin.TryGetValue(pin, out netId) ? netId : default(NetId);
        }

        /// <summary>
        /// Joins a pin to a net. Moving a pin that already belongs elsewhere is
        /// refused rather than silently re-homed: a wire that changes a
        /// connection must be a visible disconnect followed by a connect, so
        /// the user sees it in the undo stack. (Handbook §15.)
        /// </summary>
        public void Connect(PinId pin, NetId netId)
        {
            if (pin.IsEmpty) throw new ArgumentException("pin is empty.", "pin");
            Net net = Net(netId);
            if (net == null) throw new InvalidOperationException("No net '" + netId + "'.");

            // The pin must exist on a known instance. This is the check that
            // catches the commonest loader bug: a net naming "r9.1" when only
            // eight resistors were loaded.
            ComponentInstance owner = Component(pin.Owner);
            if (owner == null)
                throw new InvalidOperationException(
                    "Pin '" + pin + "' refers to unknown component '" + pin.Owner + "'.");
            if (!owner.HasPin(pin.PinName))
            {
                // Name the object AND show what it does have: "no pin '2'" is
                // only actionable once the user can see that R7 offers '1'.
                var available = new System.Text.StringBuilder();
                for (int i = 0; i < owner.Pins.Count; i++)
                {
                    if (i > 0) available.Append(", ");
                    available.Append('\'').Append(owner.Pins[i].Name).Append('\'');
                }
                throw new InvalidOperationException(
                    "Component '" + pin.Owner + "' has no pin '" + pin.PinName
                    + "'; it has " + (owner.Pins.Count == 0 ? "none" : available.ToString())
                    + ". Use one of its pin names.");
            }

            NetId existing;
            if (_netOfPin.TryGetValue(pin, out existing))
            {
                if (existing.Equals(netId)) return;   // idempotent
                throw new InvalidOperationException(
                    "Pin '" + pin + "' is already on net '" + existing
                    + "'. Disconnect it first — a connection change must be visible.");
            }

            net.Pins.Add(pin);
            _netOfPin.Add(pin, netId);
        }

        /// <summary>Removes one pin from whatever net it is on. Returns false
        /// when it was not connected, which is not an error.</summary>
        public bool Disconnect(PinId pin)
        {
            NetId netId;
            if (!_netOfPin.TryGetValue(pin, out netId)) return false;
            _netOfPin.Remove(pin);
            Net net = _byNet[netId];
            net.Pins.RemoveAll(p => p.Equals(pin));
            return true;
        }

        /// <summary>
        /// Removes a net only when it is empty and is not the reference node.
        /// Physical simulation nodes use this during topology rebuilds; user
        /// nets with pins, or a ground net, cannot be removed through this path.
        /// </summary>
        public bool RemoveEmptyNet(NetId id)
        {
            Net net = Net(id);
            if (net == null || net.IsGround || net.Pins.Count != 0)
                return false;
            _byNet.Remove(id);
            _nets.Remove(net);
            return true;
        }

        /// <summary>Every pin on the given net, or an empty array.</summary>
        public PinId[] PinsOn(NetId netId)
        {
            Net net = Net(netId);
            return net == null ? new PinId[0] : net.Pins.ToArray();
        }

        /// <summary>All pins of an instance that are connected to something.
        /// Used to find floating inputs.</summary>
        public int ConnectedPinCount(ComponentInstanceId id)
        {
            ComponentInstance instance = Component(id);
            if (instance == null) return 0;
            int connected = 0;
            for (int i = 0; i < instance.Pins.Count; i++)
                if (!NetOf(PinId.Of(id, instance.Pins[i].Name)).IsEmpty) connected++;
            return connected;
        }

        // -----------------------------------------------------------------
        // Validation
        // -----------------------------------------------------------------

        /// <summary>
        /// Proves the invariant and reports everything wrong at once, because a
        /// user fixing a circuit wants the whole list and not the first item.
        /// A loaded project is validated before the solver is ever allowed to
        /// see it (handbook §24: a corrupt file must not poison the project).
        /// </summary>
        public IReadOnlyList<GraphProblem> Validate()
        {
            var problems = new List<GraphProblem>();

            // 1. The one-net-per-pin invariant, proved independently of the
            //    incremental map so a loader that bypassed Connect() is caught.
            var seen = new Dictionary<PinId, NetId>(PinIdComparer.Instance);
            for (int n = 0; n < _nets.Count; n++)
            {
                Net net = _nets[n];
                for (int p = 0; p < net.Pins.Count; p++)
                {
                    PinId pin = net.Pins[p];
                    NetId prior;
                    if (seen.TryGetValue(pin, out prior))
                    {
                        problems.Add(new GraphProblem
                        {
                            Severity = "error",
                            Object = net.Id.ToString(),
                            Detail = "pin '" + pin + "' is in two nets ('" + prior
                                   + "' and '" + net.Id + "').",
                            Remedy = "Remove it from one net; a pin joins exactly one."
                        });
                    }
                    else seen.Add(pin, net.Id);

                    // 2. Every pin must name a real component and pin.
                    ComponentInstance owner = Component(pin.Owner);
                    if (owner == null)
                    {
                        problems.Add(new GraphProblem
                        {
                            Severity = "error",
                            Object = net.Id.ToString(),
                            Detail = "net '" + net.Id + "' names pin '" + pin
                                   + "', whose component '" + pin.Owner
                                   + "' is not in the graph.",
                            Remedy = "Delete the net entry or restore the component."
                        });
                    }
                    else if (!owner.HasPin(pin.PinName))
                    {
                        problems.Add(new GraphProblem
                        {
                            Severity = "error",
                            Object = net.Id.ToString(),
                            Detail = "names pin '" + pin + "', which '"
                                   + pin.Owner + "' does not have.",
                            Remedy = "Correct the pin name against the definition."
                        });
                    }
                }
            }

            // 3. Exactly one ground, or none. None is legal for a floating
            //    circuit, but the solver needs a reference, so it is a warning
            //    with a remedy rather than a silent 0 V guess.
            int grounds = 0;
            for (int i = 0; i < _nets.Count; i++) if (_nets[i].IsGround) grounds++;
            if (grounds == 0 && _components.Count > 0)
            {
                problems.Add(new GraphProblem
                {
                    Severity = "warning",
                    Object = "(circuit)",
                    Detail = "no ground net is declared; the solver has no 0 V reference.",
                    Remedy = "Mark one net as ground."
                });
            }

            // 4. Floating pins: any Input or PowerInput with nothing on it is a
            //    circuit that will not behave, and the reason is worth saying.
            for (int c = 0; c < _components.Count; c++)
            {
                ComponentInstance instance = _components[c];
                for (int p = 0; p < instance.Pins.Count; p++)
                {
                    PinDefinition pin = instance.Pins[p];
                    bool needsConnection = pin.Type == PinElectricalType.Input
                        || pin.Type == PinElectricalType.PowerInput
                        || pin.Type == PinElectricalType.Bidirectional;
                    if (!needsConnection) continue;

                    PinId id = PinId.Of(instance.Id, pin.Name);
                    if (NetOf(id).IsEmpty)
                    {
                        problems.Add(new GraphProblem
                        {
                            Severity = "warning",
                            Object = id.ToString(),
                            Detail = "is a " + pin.Type + " with no net: it will float.",
                            Remedy = "Connect it, or tie it to a defined level."
                        });
                    }
                }
            }

            return problems;
        }

        /// <summary>True when Validate() found no errors. Warnings are allowed —
        /// a floating input is a legitimate circuit (and a common one).</summary>
        public bool IsValid()
        {
            IReadOnlyList<GraphProblem> problems = Validate();
            for (int i = 0; i < problems.Count; i++)
                if (!string.Equals(problems[i].Severity, "warning", StringComparison.Ordinal))
                    return false;
            return true;
        }

        /// <summary>
        /// Creates an independent graph copy preserving authored net/component
        /// order, pin identities, net labels and solver datum policy. Derived
        /// compilers (for example breadboard copper expansion) may safely add
        /// temporary nodes to the copy without contaminating the document graph.
        /// </summary>
        public CircuitGraph Clone()
        {
            var copy=new CircuitGraph();
            foreach(Net net in _nets)
            {
                Net cloned=copy.AddNet(net.Id,net.IsGround);
                cloned.Name=net.Name;
            }
            foreach(ComponentInstance component in _components)
            {
                copy.AddComponent(component.Id,component.Definition,component.Reference);
                copy.SetPins(component.Id,component.Pins);
            }
            foreach(Net net in _nets)
                foreach(PinId pin in net.Pins)
                    copy.Connect(pin,net.Id);
            copy.CopySolverReferencePolicy(this);
            return copy;
        }

        // -----------------------------------------------------------------
        // Netlist view
        // -----------------------------------------------------------------

        /// <summary>
        /// A stable textual netlist, sorted by net then pin, for tests and for
        /// the user's diagnostics pane. Two graphs that are electrically equal
        /// produce identical text regardless of insertion order, which is what
        /// makes a save/load round-trip test possible.
        /// </summary>
        public string ToNetlistText()
        {
            var nets = new List<Net>(_nets);
            nets.Sort((a, b) => string.CompareOrdinal(a.Id.Value, b.Id.Value));
            var sb = new System.Text.StringBuilder();
            for (int i = 0; i < nets.Count; i++)
            {
                Net net = nets[i];
                sb.Append(net.IsGround ? "* " : "  ").Append(net.Id.Value);
                if (!string.IsNullOrEmpty(net.Name)) sb.Append(" (").Append(net.Name).Append(')');
                sb.Append(" : ");
                var pins = new List<PinId>(net.Pins);
                pins.Sort((a, b) => string.CompareOrdinal(a.Value, b.Value));
                for (int p = 0; p < pins.Count; p++)
                {
                    if (p > 0) sb.Append(", ");
                    sb.Append(pins[p].Value);
                }
                sb.Append('\n');
            }
            return sb.ToString();
        }
    }
}
