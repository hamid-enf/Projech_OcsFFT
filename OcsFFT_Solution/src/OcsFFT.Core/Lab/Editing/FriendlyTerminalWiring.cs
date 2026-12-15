using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using Enf.OcsFFT.Core.Lab.Domain;

namespace Enf.OcsFFT.Core.Lab.Editing
{
    public sealed class FriendlyNetChoice
    {
        public NetId Id { get; }
        public string Name { get; }
        public bool IsDatum { get; }
        public int TerminalCount { get; }
        public string Label { get; }

        internal FriendlyNetChoice(Net net)
        {
            Id = net.Id;
            Name = net.Name;
            IsDatum = net.IsGround;
            TerminalCount = net.Pins.Count;
            string name = string.IsNullOrWhiteSpace(net.Name) ? net.Id.Value : net.Name;
            Label = name + (net.IsGround ? " · datum" : "") + " · " + TerminalCount + " terminal(s)"
                + " [" + net.Id.Value + "]";
        }

        public override string ToString() => Label;
    }

    public sealed class FriendlyTerminal
    {
        public PinId Pin { get; }
        public ComponentInstanceId Owner => Pin.Owner;
        public string PinName => Pin.PinName;
        public string Reference { get; }
        public string PartName { get; }
        public string Family { get; }
        public NetId CurrentNet { get; }
        public bool IsSeated { get; }
        public string Label { get; }
        public string SearchText { get; }

        internal FriendlyTerminal(LabProject project, ComponentInstance component, ProjectPhysicalPart part, string pin)
        {
            Pin = PinId.Of(component.Id, pin);
            Reference = string.IsNullOrWhiteSpace(component.Reference) ? component.Id.Value : component.Reference;
            PartName = part.Name;
            Family = part.Family;
            CurrentNet = project.Graph.NetOf(Pin);
            IsSeated = project.BreadboardSeats.Seats.Any(seat => seat.Pin == Pin);
            Label = Reference + " · " + pin + " · " + PartName + " [" + component.Id.Value + "]";
            SearchText = Label + " " + Family + " " + CurrentNet.Value;
        }

        public override string ToString() => Label;
    }

    public sealed class FriendlyWiringChange
    {
        public FriendlyTerminal Terminal { get; }
        public FriendlyNetChoice Before { get; }
        public FriendlyNetChoice After { get; }
        public bool ChangesConnectivity => Terminal.CurrentNet != After.Id;
        public int RemovedRoutes { get; }

        internal FriendlyWiringChange(LabProject source, FriendlyTerminal terminal, FriendlyNetChoice before, FriendlyNetChoice after)
        {
            Terminal = terminal;
            Before = before;
            After = after;
            RemovedRoutes = ChangesConnectivity
                ? source.WireRoutes.Routes.Count(route => route.StartPin == terminal.Pin || route.EndPin == terminal.Pin)
                : 0;
        }

        public override string ToString()
        {
            return Terminal.Reference + " / " + Terminal.PinName + ": "
                + (Before?.Label ?? "unconnected") + " → " + After.Label
                + (RemovedRoutes == 0 ? "" : " (touches " + RemovedRoutes + " authored route(s))");
        }
    }

    /// <summary>
    /// Immutable-source wiring draft. All choices are real retained terminal and
    /// net objects. Display strings are never parsed back into identities.
    /// </summary>
    public sealed class FriendlyTerminalWiring
    {
        private readonly LabProject _source;
        private readonly string _fingerprint;
        private readonly Dictionary<PinId, FriendlyTerminal> _terminals;
        private readonly Dictionary<NetId, FriendlyNetChoice> _nets;
        private readonly Dictionary<PinId, NetId> _assignments = new Dictionary<PinId, NetId>();
        public IReadOnlyList<FriendlyTerminal> Terminals { get; }
        public IReadOnlyList<FriendlyNetChoice> Nets { get; }
        public int PendingCount => _assignments.Count;

        public FriendlyTerminalWiring(LabProject source)
        {
            if (source == null)
                throw new ArgumentNullException(nameof(source));
            _source = ProjectPhysicalEdits.Copy(source);
            _fingerprint = _source.ToJson();
            var terminals = new List<FriendlyTerminal>();
            foreach (var component in _source.Graph.Components)
            {
                if (!_source.PhysicalParts.TryGet(component.Id, out var part))
                    continue;
                part.Validate(component);
                foreach (var pin in part.Pins)
                    terminals.Add(new FriendlyTerminal(_source, component, part, pin));
            }
            Terminals = Array.AsReadOnly(terminals.OrderBy(terminal => terminal.Reference, StringComparer.OrdinalIgnoreCase)
                .ThenBy(terminal => terminal.Owner.Value, StringComparer.Ordinal)
                .ThenBy(terminal => terminal.PinName, StringComparer.Ordinal).ToArray());
            Nets = Array.AsReadOnly(_source.Graph.Nets.Select(net => new FriendlyNetChoice(net))
                .OrderByDescending(net => net.IsDatum).ThenBy(net => net.Name, StringComparer.OrdinalIgnoreCase)
                .ThenBy(net => net.Id.Value, StringComparer.Ordinal).ToArray());
            _terminals = Terminals.ToDictionary(terminal => terminal.Pin);
            _nets = Nets.ToDictionary(net => net.Id);
        }

        public IReadOnlyList<FriendlyTerminal> Search(string query, bool unconnectedOnly = false, bool editableOnly = false)
        {
            if (query != null && query.Length > 400)
                throw new ArgumentException("Search is limited to 400 characters.");
            var words = (query ?? "").Split((char[])null, StringSplitOptions.RemoveEmptyEntries);
            return Array.AsReadOnly(Terminals.Where(terminal =>
                (!unconnectedOnly || terminal.CurrentNet.IsEmpty)
                && (!editableOnly || !terminal.IsSeated)
                && words.All(word => terminal.SearchText.IndexOf(word, StringComparison.OrdinalIgnoreCase) >= 0)).ToArray());
        }

        public FriendlyNetChoice Destination(PinId pin)
        {
            var terminal = RequireTerminal(pin);
            var net = _assignments.TryGetValue(pin, out var pending) ? pending : terminal.CurrentNet;
            return net.IsEmpty ? null : _nets[net];
        }

        public bool IsPending(PinId pin)
        {
            RequireTerminal(pin);
            return _assignments.ContainsKey(pin);
        }

        public void Assign(PinId pin, NetId destination)
        {
            var terminal = RequireTerminal(pin);
            if (!_nets.ContainsKey(destination))
                throw new ArgumentException("Choose an existing destination net; a typed label cannot create electrical connectivity.");
            if (terminal.CurrentNet == destination)
            {
                _assignments.Remove(pin);
                return;
            }
            if (terminal.IsSeated)
                throw new ArgumentException("Detach this terminal's actual breadboard seat before free-wire reassignment.");
            if (!_assignments.ContainsKey(pin) && _assignments.Count >= 256)
                throw new ArgumentException("At most 256 terminal assignments may be staged in one transaction.");
            _assignments[pin] = destination;
        }

        public void Reset(PinId pin)
        {
            RequireTerminal(pin);
            _assignments.Remove(pin);
        }

        public void ResetAll()
        {
            _assignments.Clear();
        }

        public IReadOnlyList<FriendlyWiringChange> Changes()
        {
            var list = new List<FriendlyWiringChange>();
            foreach (var terminal in Terminals)
            {
                if (!_assignments.TryGetValue(terminal.Pin, out var destination))
                    continue;
                var before = terminal.CurrentNet.IsEmpty ? null : _nets[terminal.CurrentNet];
                list.Add(new FriendlyWiringChange(_source, terminal, before, _nets[destination]));
            }
            return list.AsReadOnly();
        }

        public string Describe()
        {
            var changes = Changes();
            if (changes.Count == 0)
                return "No terminal assignment changes. The actual main graph is unchanged.";
            var text = new StringBuilder("Review explicit terminal assignments\n");
            foreach (var change in changes)
                text.AppendLine(change.ToString());
            int affected = _source.WireRoutes.Routes.Count(route =>
                _assignments.ContainsKey(route.StartPin) || _assignments.ContainsKey(route.EndPin));
            text.AppendLine(affected + " distinct authored route(s) will be removed because a terminal changes net.");
            text.AppendLine("All other routes remain. No wire geometry, datum, source, solver result or package pin equivalence is inferred.");
            text.AppendLine("Choosing the same destination for two pins intentionally joins them electrically. Review polarity and rail identities before adopting.");
            return text.ToString();
        }

        public ProjectPhysicalHarnessPlan Plan()
        {
            if (_assignments.Count == 0)
                throw new ArgumentException("Choose at least one changed terminal destination first.");
            return new ProjectPhysicalHarnessPlan(Terminals.Where(terminal => _assignments.ContainsKey(terminal.Pin))
                .Select(terminal => new ProjectPhysicalConnection(terminal.Pin, _assignments[terminal.Pin])));
        }

        public LabProject ApplyTo(LabProject current)
        {
            if (current == null)
                throw new ArgumentNullException(nameof(current));
            if (current.ToJson() != _fingerprint)
                throw new ArgumentException("The staged project changed after these terminal choices were loaded. Reload the terminal list before applying.");
            return ProjectPhysicalHarness.Apply(current, Plan());
        }

        private FriendlyTerminal RequireTerminal(PinId pin)
        {
            if (!_terminals.TryGetValue(pin, out var terminal))
                throw new ArgumentException("Choose an actual retained physical terminal from this document.");
            return terminal;
        }
    }
}
