using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using Enf.OcsFFT.Core.Lab.Domain;
using Enf.OcsFFT.Core.Lab.Editing;

namespace Enf.OcsFFT.Core.Lab.Analysis
{
    public sealed partial class CircuitReviewSnapshot
    {
        private void AddComponents(List<CircuitReviewRow> rows)
        {
            foreach (var component in _source.Graph.Components)
            {
                var target = ComponentTarget(component);
                var tags = new List<string>();
                string name = component.Definition.Value;
                string family = "Native main-graph definition";
                string state = "Native";
                var detail = new StringBuilder();
                detail.AppendLine("Actual definition: " + component.Definition.Value);
                detail.AppendLine("External terminals: " + string.Join(", ", component.Pins.Select(pin => pin.Name)));
                if (_source.PhysicalParts.TryGet(component.Id, out var retained))
                {
                    tags.Add("retained");
                    name = retained.Name;
                    family = retained.Family;
                    state = "Retained construction";
                    var construction = retained.Construction();
                    detail.AppendLine("Retained catalog identity: " + retained.CatalogId);
                    detail.AppendLine("Physical span: " + Number(retained.Span) + " m");
                    bool included = CircuitLabScope.Includes(construction.Analog);
                    tags.Add(included ? "analog" : "deferred");
                    if (!included)
                        state = "Deferred by current analog scope";
                    if (included)
                    {
                        var fields = RetainedParameterEditor.Fields(construction);
                        detail.AppendLine("Optional simple-editor inputs: " + fields.Count);
                        detail.AppendLine("Inputs with retained validity restrictions: " + fields.Count(field => field.HasRestrictedValidity));
                        foreach (var field in fields)
                            detail.AppendLine(field.Group + " / " + field.Key + " = " + field.ValueText + " " + field.Unit
                                + " · " + field.Evidence);
                    }
                    if (construction.Analog == null && construction.Instrumented == null && construction.Primitive == null)
                        detail.AppendLine("Retained coupled construction; absence from the simple scalar editor does not remove its model.");
                }
                else
                {
                    tags.Add("native");
                    detail.AppendLine("This inspection does not substitute a retained physical model for the native definition.");
                }
                if (_source.Placements.TryGet(component.Id, out var pose))
                {
                    detail.AppendLine("Placement m: " + Number(pose.X) + ", " + Number(pose.Y) + ", " + Number(pose.Z));
                    detail.AppendLine("Rotation radians: " + Number(pose.RotationRadians));
                }
                else
                {
                    tags.Add("unplaced");
                    detail.AppendLine("No saved main-workspace placement record.");
                }
                var terminals = component.Pins.Select(pin => TerminalTarget(PinId.Of(component.Id, pin.Name))).ToArray();
                detail.AppendLine(Disclaimer);
                var row = new CircuitReviewRow(Key("component", component.Id.Value), CircuitReviewKind.Component,
                    name, Reference(component), family, state, "", detail.ToString(), target, terminals, tags);
                rows.Add(row);
                _componentRows.Add(component.Id, row);
            }
        }

        private void AddTerminals(List<CircuitReviewRow> rows)
        {
            var seated = new HashSet<PinId>(_source.BreadboardSeats.Seats.Select(seat => seat.Pin));
            var touching = _source.WireRoutes.Routes.SelectMany(route => new[]
            {
                (Pin: route.StartPin, Route: route),
                (Pin: route.EndPin, Route: route)
            }).ToLookup(item => item.Pin, item => item.Route);
            foreach (var component in _source.Graph.Components)
            {
                var componentRow = _componentRows[component.Id];
                foreach (var pin in component.Pins)
                {
                    var id = PinId.Of(component.Id, pin.Name);
                    var netId = _source.Graph.NetOf(id);
                    var net = netId.IsEmpty ? null : _source.Graph.Net(netId);
                    bool isSeated = seated.Contains(id);
                    var tags = new List<string> { netId.IsEmpty ? "disconnected" : "connected" };
                    if (isSeated)
                        tags.Add("seated");
                    var routes = touching[id].ToArray();
                    var related = new List<CircuitReviewTarget> { componentRow.Target };
                    if (net != null)
                        related.Add(NetTarget(net));
                    related.AddRange(routes.Select(route => new CircuitReviewTarget(route.Id.Value, route: route.Id)));
                    var detail = new StringBuilder();
                    detail.AppendLine(componentRow.Name + " · actual terminal " + pin.Name);
                    detail.AppendLine("Graph identity: " + id.Value);
                    detail.AppendLine("Actual main net: " + (netId.IsEmpty ? "unconnected" : netId.Value));
                    detail.AppendLine("Authored route endpoints here: " + routes.Length);
                    detail.AppendLine(isSeated
                        ? "Breadboard seated. Detach the actual seat before a free-wire reassignment."
                        : "No actual breadboard seat is recorded for this terminal.");
                    if (net != null)
                    {
                        detail.AppendLine("Other terminals on this net:");
                        foreach (var other in net.Pins.Where(other => other != id))
                            detail.AppendLine("  " + TerminalTarget(other).Label);
                    }
                    detail.AppendLine("A named net is graph connectivity. A wire drawn nearby or crossing this terminal is not an inferred connection.");
                    var row = new CircuitReviewRow(Key("terminal", id.Value), CircuitReviewKind.Terminal, pin.Name,
                        Reference(component), componentRow.Family,
                        netId.IsEmpty ? "Unconnected" : isSeated ? "Connected · seated" : "Connected",
                        NetLabel(net), detail.ToString(), TerminalTarget(id), related, tags);
                    rows.Add(row);
                    _terminalRows.Add(id, row);
                }
            }
        }

        private void AddNets(List<CircuitReviewRow> rows, ProjectPhysicalTopology topology)
        {
            foreach (var reviewed in topology.Nets)
            {
                var net = _source.Graph.Net(reviewed.Id);
                var related = net.Pins.Select(TerminalTarget).ToArray();
                var tags = new List<string>();
                if (net.IsGround)
                    tags.Add("datum");
                if (net.Pins.Count == 0)
                    tags.Add("empty");
                if (net.Pins.Count == 1)
                    tags.Add("singleton");
                if (reviewed.VisibleGroups > 1)
                    tags.Add("presentation-gap");
                var detail = new StringBuilder();
                detail.AppendLine("Actual net identity: " + net.Id.Value);
                detail.AppendLine("Terminal members: " + net.Pins.Count);
                detail.AppendLine("Distinct component owners: " + reviewed.Owners.Count);
                detail.AppendLine("Saved authored routes on net: " + reviewed.RouteCount);
                detail.AppendLine("Saved visible-route groups: " + reviewed.VisibleGroups);
                detail.AppendLine("Initial potential: " + Number(reviewed.InitialVolts) + " V (prescribed initial value, not a solved result)");
                detail.AppendLine(net.IsGround ? "Explicit graph datum." : "Not the graph datum; a human label such as Return does not ground it.");
                foreach (var terminal in related)
                    detail.AppendLine(terminal.Label);
                detail.AppendLine("Visible groups describe saved route presentation, not galvanic isolation or electrical disconnection of this main net.");
                var row = new CircuitReviewRow(Key("net", net.Id.Value), CircuitReviewKind.Net, NetLabel(net), "", "Main graph net",
                    net.Pins.Count + " terminal(s) · " + reviewed.VisibleGroups + " visible group(s)", NetLabel(net),
                    detail.ToString(), NetTarget(net), related, tags);
                rows.Add(row);
                _netRows.Add(net.Id, row);
            }
        }

        private void AddRoutes(List<CircuitReviewRow> rows, ProjectPhysicalTopology topology)
        {
            var byId = _source.WireRoutes.Routes.ToDictionary(route => route.Id);
            foreach (var reviewed in topology.Routes)
            {
                var route = byId[reviewed.Id];
                var start = TerminalTarget(route.StartPin);
                var end = TerminalTarget(route.EndPin);
                var net = reviewed.Net.IsEmpty ? null : _source.Graph.Net(reviewed.Net);
                var tags = new List<string> { reviewed.ElectricalConnection ? "backed" : "unbacked" };
                if (!reviewed.EndpointDistance.HasValue)
                    tags.Add("endpoint-unavailable");
                var detail = new StringBuilder();
                detail.AppendLine("From: " + start.Label);
                detail.AppendLine("To: " + end.Label);
                detail.AppendLine("Saved routing mode: " + route.Mode);
                detail.AppendLine("Authored control points: " + route.ControlPoints.Count);
                detail.AppendLine("Appearance radius: " + Number(route.RadiusMetres) + " m; not a verified conductor gauge");
                detail.AppendLine("Endpoint distance: " + (reviewed.EndpointDistance.HasValue ? Number(reviewed.EndpointDistance.Value) + " m" : "unavailable"));
                detail.AppendLine("Authored-control polyline: " + (reviewed.AuthoredPolylineLength.HasValue ? Number(reviewed.AuthoredPolylineLength.Value) + " m" : "unavailable"));
                detail.AppendLine(reviewed.Detail);
                detail.AppendLine(Disclaimer);
                var related = new List<CircuitReviewTarget> { start, end };
                if (net != null)
                    related.Add(NetTarget(net));
                var row = new CircuitReviewRow(Key("route", route.Id.Value), CircuitReviewKind.Route,
                    route.Id.Value, "", "Saved route presentation",
                    reviewed.ElectricalConnection ? "Backed by common net" : "Not backed by common net",
                    NetLabel(net), detail.ToString(), new CircuitReviewTarget(route.Id.Value, route: route.Id), related, tags);
                rows.Add(row);
                _routeRows.Add(route.Id, row);
            }
        }
    }
}
