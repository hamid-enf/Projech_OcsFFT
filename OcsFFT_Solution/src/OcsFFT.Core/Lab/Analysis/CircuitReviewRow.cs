using System;
using System.Collections.Generic;
using System.Linq;
using Enf.OcsFFT.Core.Lab.Domain;

namespace Enf.OcsFFT.Core.Lab.Analysis
{
    public enum CircuitReviewKind
    {
        Component,
        Terminal,
        Net,
        Route,
        Finding
    }

    public enum CircuitReviewSeverity
    {
        Information,
        Attention,
        Error
    }

    /// <summary>Typed navigation carried alongside text, never recovered by parsing a label.</summary>
    public sealed class CircuitReviewTarget
    {
        public ComponentInstanceId? Component { get; }
        public PinId? Pin { get; }
        public NetId? Net { get; }
        public WireRouteId? Route { get; }
        public string Label { get; }

        internal CircuitReviewTarget(string label, ComponentInstanceId? component = null,
            PinId? pin = null, NetId? net = null, WireRouteId? route = null)
        {
            if (component.HasValue && component.Value.IsEmpty
                || pin.HasValue && pin.Value.IsEmpty
                || net.HasValue && net.Value.IsEmpty
                || route.HasValue && route.Value.IsEmpty)
                throw new ArgumentException("A typed review target cannot carry an empty identity.");
            if (pin.HasValue && component.HasValue && pin.Value.Owner != component.Value)
                throw new ArgumentException("A review terminal and its component target must name the same actual owner.");
            Label = label ?? "";
            Component = component ?? pin?.Owner;
            Pin = pin;
            Net = net;
            Route = route;
        }

        public override string ToString() => Label;
    }

    /// <summary>
    /// One immutable inspection row. It is a statement about a saved document,
    /// not an accepted simulation sample, a safety rating or a proposed edit.
    /// </summary>
    public sealed class CircuitReviewRow
    {
        public string Key { get; }
        public CircuitReviewKind Kind { get; }
        public CircuitReviewSeverity Severity { get; }
        public string Code { get; }
        public string Name { get; }
        public string Reference { get; }
        public string Family { get; }
        public string State { get; }
        public string NetName { get; }
        public string Detail { get; }
        public string Remedy { get; }
        public CircuitReviewTarget Target { get; }
        public IReadOnlyList<CircuitReviewTarget> Related { get; }
        public IReadOnlyList<string> Tags { get; }
        public string SearchText { get; }
        public string KindText => Kind.ToString();
        public string SeverityText => Severity.ToString();

        internal CircuitReviewRow(string key, CircuitReviewKind kind, string name,
            string reference, string family, string state, string netName, string detail,
            CircuitReviewTarget target, IEnumerable<CircuitReviewTarget> related = null,
            IEnumerable<string> tags = null, CircuitReviewSeverity severity = CircuitReviewSeverity.Information,
            string code = "", string remedy = "")
        {
            if (string.IsNullOrWhiteSpace(key) || string.IsNullOrWhiteSpace(name) || target == null)
                throw new ArgumentException("A review row needs a stable key, human name and typed navigation target.");
            if (!Enum.IsDefined(kind) || !Enum.IsDefined(severity))
                throw new ArgumentException("Known review category and severity are required.");
            var relatedCopy = (related ?? Array.Empty<CircuitReviewTarget>()).ToArray();
            var tagCopy = (tags ?? Array.Empty<string>()).ToArray();
            if (relatedCopy.Any(item => item == null) || tagCopy.Any(string.IsNullOrWhiteSpace))
                throw new ArgumentException("Review relationships and classification tags must be explicit nonempty objects.");
            Key = key;
            Kind = kind;
            Name = name;
            Reference = reference ?? "";
            Family = family ?? "";
            State = state ?? "";
            NetName = netName ?? "";
            Detail = detail ?? "";
            Remedy = remedy ?? "";
            Target = target;
            Code = code ?? "";
            Severity = severity;
            Related = Array.AsReadOnly(relatedCopy);
            Tags = Array.AsReadOnly(tagCopy.Distinct(StringComparer.OrdinalIgnoreCase).ToArray());
            SearchText = string.Join(" ", new[]
            {
                KindText, SeverityText, Name, Reference, Family, State, NetName, Detail, Remedy, Code,
                target.Label, string.Join(" ", Tags), string.Join(" ", Related.Select(item => item.Label))
            });
        }

        public override string ToString() => Name + " · " + State;
    }

    public sealed class CircuitReviewCounts
    {
        public int Components { get; }
        public int Terminals { get; }
        public int Nets { get; }
        public int Routes { get; }
        public int Findings { get; }
        public int Errors { get; }
        public int Attention { get; }
        public int Disconnected { get; }
        public int Seated { get; }
        public int Retained { get; }
        public string Summary { get; }

        internal CircuitReviewCounts(IReadOnlyList<CircuitReviewRow> rows)
        {
            Components = rows.Count(row => row.Kind == CircuitReviewKind.Component);
            Terminals = rows.Count(row => row.Kind == CircuitReviewKind.Terminal);
            Nets = rows.Count(row => row.Kind == CircuitReviewKind.Net);
            Routes = rows.Count(row => row.Kind == CircuitReviewKind.Route);
            Findings = rows.Count(row => row.Kind == CircuitReviewKind.Finding);
            Errors = rows.Count(row => row.Kind == CircuitReviewKind.Finding && row.Severity == CircuitReviewSeverity.Error);
            Attention = rows.Count(row => row.Kind == CircuitReviewKind.Finding && row.Severity == CircuitReviewSeverity.Attention);
            Disconnected = rows.Count(row => row.Kind == CircuitReviewKind.Terminal && row.Tags.Contains("disconnected"));
            Seated = rows.Count(row => row.Kind == CircuitReviewKind.Terminal && row.Tags.Contains("seated"));
            Retained = rows.Count(row => row.Kind == CircuitReviewKind.Component && row.Tags.Contains("retained"));
            Summary = Components + " components · " + Terminals + " terminals · " + Nets + " nets · "
                + Routes + " authored routes · " + Findings + " review items";
        }
    }
}
