using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Enf.OcsFFT.Core.Lab.Domain;
using Enf.OcsFFT.Core.Lab.Editing;

namespace Enf.OcsFFT.Core.Lab.Analysis
{
    /// <summary>
    /// Searchable, read-only projection of an existing staged main document.
    /// It reuses the authoritative topology review and never runs the solver.
    /// </summary>
    public sealed partial class CircuitReviewSnapshot
    {
        public const string Disclaimer = "Saved-document inspection only. Not solver convergence, operating-point acceptance, "
            + "galvanic-isolation proof, cable qualification or manufacturer CAD verification.";
        private readonly LabProject _source;
        private readonly Dictionary<string, CircuitReviewRow> _rows;
        private readonly Dictionary<PinId, CircuitReviewRow> _terminalRows = new Dictionary<PinId, CircuitReviewRow>();
        private readonly Dictionary<ComponentInstanceId, CircuitReviewRow> _componentRows = new Dictionary<ComponentInstanceId, CircuitReviewRow>();
        private readonly Dictionary<NetId, CircuitReviewRow> _netRows = new Dictionary<NetId, CircuitReviewRow>();
        private readonly Dictionary<WireRouteId, CircuitReviewRow> _routeRows = new Dictionary<WireRouteId, CircuitReviewRow>();
        public IReadOnlyList<CircuitReviewRow> Rows { get; }
        public IReadOnlyList<CircuitReviewRow> Findings { get; }
        public IReadOnlyList<string> ExistingTopologyWarnings { get; }
        public CircuitReviewCounts Counts { get; }
        public string Fingerprint { get; }

        private CircuitReviewSnapshot(LabProject source)
        {
            _source = ProjectPhysicalEdits.Copy(source);
            Fingerprint = _source.ToJson();
            var topology = ProjectPhysicalTopology.Inspect(_source);
            ExistingTopologyWarnings = Array.AsReadOnly(topology.Warnings.ToArray());
            var rows = new List<CircuitReviewRow>();
            AddComponents(rows);
            AddTerminals(rows);
            AddNets(rows, topology);
            AddRoutes(rows, topology);
            AddFindings(rows, topology);
            Rows = Array.AsReadOnly(rows.OrderBy(row => row.Kind)
                .ThenByDescending(row => row.Severity)
                .ThenBy(row => row.Reference, StringComparer.OrdinalIgnoreCase)
                .ThenBy(row => row.Name, StringComparer.OrdinalIgnoreCase)
                .ThenBy(row => row.Key, StringComparer.Ordinal).ToArray());
            _rows = Rows.ToDictionary(row => row.Key, StringComparer.Ordinal);
            Findings = Array.AsReadOnly(Rows.Where(row => row.Kind == CircuitReviewKind.Finding).ToArray());
            Counts = new CircuitReviewCounts(Rows);
        }

        public static CircuitReviewSnapshot Inspect(LabProject source)
        {
            if (source == null)
                throw new ArgumentNullException(nameof(source));
            return new CircuitReviewSnapshot(source);
        }

        public CircuitReviewRow Require(string key)
        {
            if (key == null || !_rows.TryGetValue(key, out var row))
                throw new ArgumentException("Choose an existing row from this document review.");
            return row;
        }

        public CircuitReviewRow Component(ComponentInstanceId id)
        {
            return _componentRows.TryGetValue(id, out var row)
                ? row : throw new ArgumentException("No such component in this review.");
        }

        public CircuitReviewRow Terminal(PinId id)
        {
            return _terminalRows.TryGetValue(id, out var row)
                ? row : throw new ArgumentException("No such terminal in this review.");
        }

        public CircuitReviewRow Net(NetId id)
        {
            return _netRows.TryGetValue(id, out var row)
                ? row : throw new ArgumentException("No such net in this review.");
        }

        public CircuitReviewRow Route(WireRouteId id)
        {
            return _routeRows.TryGetValue(id, out var row)
                ? row : throw new ArgumentException("No such authored route in this review.");
        }

        public CircuitReviewRow Resolve(CircuitReviewTarget target)
        {
            if (target == null)
                throw new ArgumentNullException(nameof(target));
            if (target.Pin.HasValue && _terminalRows.TryGetValue(target.Pin.Value, out var terminal))
                return terminal;
            if (target.Route.HasValue && _routeRows.TryGetValue(target.Route.Value, out var route))
                return route;
            if (target.Net.HasValue && _netRows.TryGetValue(target.Net.Value, out var net))
                return net;
            if (target.Component.HasValue && _componentRows.TryGetValue(target.Component.Value, out var component))
                return component;
            throw new ArgumentException("This review target has no inventory row in the current snapshot.");
        }

        public bool Matches(LabProject current)
        {
            return current != null && current.ToJson() == Fingerprint;
        }

        public IReadOnlyList<CircuitReviewRow> RelatedTo(CircuitReviewTarget target)
        {
            if (target == null)
                throw new ArgumentNullException(nameof(target));
            return Array.AsReadOnly(Rows.Where(row => Shares(row.Target, target)
                || row.Related.Any(other => Shares(other, target))).ToArray());
        }

        private static bool Shares(CircuitReviewTarget a, CircuitReviewTarget b)
        {
            // The most specific requested identity defines the relationship.
            // A terminal target must not expand to every pin on its owner.
            if (b.Pin.HasValue)
                return a.Pin.HasValue && a.Pin.Value == b.Pin.Value;
            if (b.Route.HasValue)
                return a.Route.HasValue && a.Route.Value == b.Route.Value;
            if (b.Net.HasValue)
                return a.Net.HasValue && a.Net.Value == b.Net.Value;
            return b.Component.HasValue && a.Component.HasValue && a.Component.Value == b.Component.Value;
        }

        private CircuitReviewTarget ComponentTarget(ComponentInstance component)
        {
            return new CircuitReviewTarget(Reference(component) + " [" + component.Id.Value + "]", component: component.Id);
        }

        private CircuitReviewTarget TerminalTarget(PinId pin)
        {
            var owner = _source.Graph.Component(pin.Owner);
            string label = (owner == null ? pin.Owner.Value : Reference(owner)) + " / " + pin.PinName
                + " [" + pin.Owner.Value + "]";
            var net = _source.Graph.NetOf(pin);
            return new CircuitReviewTarget(label, component: pin.Owner, pin: pin, net: net.IsEmpty ? null : net);
        }

        private CircuitReviewTarget NetTarget(Net net)
        {
            return new CircuitReviewTarget(NetLabel(net) + " [" + net.Id.Value + "]", net: net.Id);
        }

        private static string Reference(ComponentInstance component)
        {
            return string.IsNullOrWhiteSpace(component.Reference) ? component.Id.Value : component.Reference;
        }

        private static string NetLabel(Net net)
        {
            if (net == null)
                return "Unconnected";
            return (string.IsNullOrWhiteSpace(net.Name) ? net.Id.Value : net.Name) + (net.IsGround ? " · datum" : "");
        }

        private static string Number(double value)
        {
            return value.ToString("G9", CultureInfo.InvariantCulture);
        }

        private static string Key(string prefix, string identity)
        {
            return prefix + ":" + identity;
        }
    }
}
