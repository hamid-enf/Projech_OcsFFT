using System;
using System.Collections.Generic;
using System.Linq;
using Enf.OcsFFT.Core.Lab.Domain;

namespace Enf.OcsFFT.Core.Lab.Analysis
{
    public sealed partial class CircuitReviewSnapshot
    {
        private void AddFindings(List<CircuitReviewRow> rows, ProjectPhysicalTopology topology)
        {
            foreach (var terminal in _terminalRows.Values.Where(row => row.Tags.Contains("disconnected")))
            {
                Finding(rows, "unconnected-terminal", terminal.Key, CircuitReviewSeverity.Attention,
                    "Terminal has no main-net connection", terminal,
                    "This actual terminal belongs to no graph net. Nearby or crossing geometry is not an electrical connection.",
                    "If this terminal is intended to connect, choose its real destination in the terminal wiring tab. "
                        + "Unused terminals may be deliberate; this review does not invent a connection.");
            }
            foreach (var reviewed in topology.Nets)
            {
                var net = _netRows[reviewed.Id];
                if (reviewed.Pins.Count == 0)
                {
                    Finding(rows, "empty-net", net.Key, CircuitReviewSeverity.Information,
                        "Declared net has no terminal members", net,
                        "This is an empty graph net, not a physical terminal or an assumed ground contact.",
                        "Keep it if intentional. Use the explicit existing net operations if it should be removed or populated.");
                }
                if (reviewed.Pins.Count == 1)
                {
                    Finding(rows, "singleton-net", net.Key, CircuitReviewSeverity.Attention,
                        "Net contains only one terminal", net,
                        "A one-terminal net does not by itself connect this branch to a source, load or datum.",
                        "Review the intended partner terminal. This can be intentional; no automatic wiring correction is proposed.");
                }
                if (reviewed.VisibleGroups > 1)
                {
                    Finding(rows, "presentation-gap", net.Key, CircuitReviewSeverity.Information,
                        "Connected net has incomplete saved route presentation", net,
                        "The actual main net already connects its members, but authored routes leave " + reviewed.VisibleGroups
                            + " visible groups. This is a drawing distinction, not missing graph connectivity.",
                        "Use the existing explicit net-tree routing operation only if a visible connection tree is desired.");
                }
            }
            foreach (var reviewed in topology.Routes)
            {
                var route = _routeRows[reviewed.Id];
                if (!reviewed.ElectricalConnection)
                {
                    Finding(rows, "unbacked-route", route.Key, CircuitReviewSeverity.Error,
                        "Saved route is not backed by one common main net", route,
                        "The route endpoints do not currently share an actual graph net. This line cannot establish connectivity by itself.",
                        "Review its real endpoint assignments. Deliberately connect the correct graph terminals or remove the misleading saved route.");
                }
                if (!reviewed.EndpointDistance.HasValue)
                {
                    Finding(rows, "endpoint-unavailable", route.Key, CircuitReviewSeverity.Information,
                        "Physical route endpoint is unavailable to retained review", route,
                        reviewed.Detail,
                        "Check retained construction and actual placement. Native/instrument terminals may not provide retained physical endpoints; "
                            + "absence here is not a claim that their electrical model is missing.");
                }
            }
            foreach (var component in _componentRows.Values)
            {
                if (component.Tags.Contains("deferred"))
                {
                    Finding(rows, "deferred-component", component.Key, CircuitReviewSeverity.Attention,
                        "Saved component is outside current analog-only scope", component,
                        CircuitLabScope.DeferredReason,
                        "The saved record is retained, not deleted. Do not treat this review as enabling its execution in the main analog workflow.");
                }
                if (component.Tags.Contains("unplaced") && component.Tags.Contains("retained"))
                {
                    Finding(rows, "missing-placement", component.Key, CircuitReviewSeverity.Attention,
                        "Retained component has no saved main placement", component,
                        "The graph component exists but this snapshot has no corresponding main-workspace pose.",
                        "Review its actual placement through the existing main editor. No guessed pose is written by this inspection.");
                }
            }
            AddSharedTerminalFindings(rows);
            AddDuplicateLabelFindings(rows);
            int problemIndex = 0;
            foreach (var problem in _source.Graph.Validate())
            {
                var severity = problem.Severity == "error" ? CircuitReviewSeverity.Error : CircuitReviewSeverity.Attention;
                rows.Add(new CircuitReviewRow("finding:graph:" + problemIndex++, CircuitReviewKind.Finding,
                    "Graph validation · " + problem.Object, "", "Existing graph validator", problem.Severity, "",
                    problem.Detail, new CircuitReviewTarget(problem.Object), severity: severity,
                    code: "graph-validation", remedy: problem.Remedy, tags: new[] { "graph-validator" }));
            }
        }

        private void AddSharedTerminalFindings(List<CircuitReviewRow> rows)
        {
            foreach (var component in _source.Graph.Components)
            {
                var owner = _componentRows[component.Id];
                foreach (var group in component.Pins.Select(pin => PinId.Of(component.Id, pin.Name))
                    .GroupBy(pin => _source.Graph.NetOf(pin)))
                {
                    if (group.Key.IsEmpty || group.Count() < 2)
                        continue;
                    var net = _source.Graph.Net(group.Key);
                    string labels = string.Join(", ", group.Select(pin => pin.PinName));
                    string identity = owner.Key.Length + ":" + owner.Key + ":" + group.Key.Value;
                    rows.Add(new CircuitReviewRow("finding:shared-terminals:" + identity, CircuitReviewKind.Finding,
                        "Multiple terminals of one component share a net", owner.Reference, owner.Family,
                        "Review intentional short", NetLabel(net),
                        owner.Reference + " terminals " + labels + " share actual net " + net.Id.Value
                            + ". This is explicit graph connectivity, not a pin-number correction. It can be intentional.",
                        owner.Target, group.Select(TerminalTarget).Append(NetTarget(net)),
                        new[] { "shared-terminals" }, CircuitReviewSeverity.Attention, "shared-terminals",
                        "Verify the intended terminal identities and polarity. This generic inspection does not infer constitutive behavior or remove a short."));
                }
            }
        }

        private void AddDuplicateLabelFindings(List<CircuitReviewRow> rows)
        {
            foreach (var group in _source.Graph.Components.Where(component => !string.IsNullOrWhiteSpace(component.Reference))
                .GroupBy(component => component.Reference, StringComparer.OrdinalIgnoreCase).Where(group => group.Count() > 1))
            {
                foreach (var component in group)
                {
                    var row = _componentRows[component.Id];
                    Finding(rows, "duplicate-reference", row.Key, CircuitReviewSeverity.Information,
                        "Human component reference is duplicated", row,
                        "Reference " + component.Reference + " is used by " + group.Count() + " graph components. Their actual identities remain distinct.",
                        "Use the displayed identity suffix to distinguish them. Rename references explicitly if clearer labels are desired.");
                }
            }
            foreach (var group in _source.Graph.Nets.Where(net => !string.IsNullOrWhiteSpace(net.Name))
                .GroupBy(net => net.Name, StringComparer.OrdinalIgnoreCase).Where(group => group.Count() > 1))
            {
                foreach (var net in group)
                {
                    Finding(rows, "duplicate-net-name", _netRows[net.Id].Key, CircuitReviewSeverity.Information,
                        "Human net name is duplicated", _netRows[net.Id],
                        "Name " + net.Name + " is used by " + group.Count() + " distinct main nets. Equal names alone do not merge these identities.",
                        "Select the actual intended net identity; do not assume matching display names mean the same node.");
                }
            }
        }

        private static void Finding(List<CircuitReviewRow> rows, string code, string identity,
            CircuitReviewSeverity severity, string name, CircuitReviewRow subject, string detail, string remedy)
        {
            rows.Add(new CircuitReviewRow("finding:" + code + ":" + identity, CircuitReviewKind.Finding,
                name, subject.Reference, subject.Family, severity.ToString(), subject.NetName, detail,
                subject.Target, subject.Related, subject.Tags.Append(code), severity, code, remedy));
        }
    }
}
