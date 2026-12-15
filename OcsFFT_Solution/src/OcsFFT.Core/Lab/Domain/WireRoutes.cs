// =====================================================================
// ENF OcsFFT — Core / Lab / Domain / WireRoutes.cs
// ---------------------------------------------------------------------
// A wire route is saved presentation geometry for an electrical connection.
// CircuitGraph remains the sole authority for topology. Route crossings,
// bendpoints, colour and gauge never create or remove a graph connection.
// =====================================================================

using System;
using System.Collections.Generic;
using System.Globalization;

namespace Enf.OcsFFT.Core.Lab.Domain
{
    /// <summary>Stable identity for one visible jumper/wire route.</summary>
    public readonly struct WireRouteId : IEquatable<WireRouteId>
    {
        public readonly string Value;

        public WireRouteId(string value)
        {
            IdText.RequireText(value, "wireRouteId");
            Value = value;
        }

        public bool IsEmpty { get { return string.IsNullOrEmpty(Value); } }
        public bool Equals(WireRouteId other) { return IdText.Same(Value, other.Value); }
        public override bool Equals(object obj) { return obj is WireRouteId && Equals((WireRouteId)obj); }
        public override int GetHashCode() { return IdText.Hash(Value); }
        public override string ToString() { return Value ?? ""; }
        public static bool operator ==(WireRouteId a, WireRouteId b) { return a.Equals(b); }
        public static bool operator !=(WireRouteId a, WireRouteId b) { return !a.Equals(b); }
    }

    /// <summary>Workspace-space 3D bend/control point, in metres.</summary>
    public struct WireRoutePoint : IEquatable<WireRoutePoint>
    {
        public double X { get; private set; }
        public double Y { get; private set; }
        public double Z { get; private set; }

        public WireRoutePoint(double x, double y, double z)
        {
            RequireFinite(x, nameof(x));
            RequireFinite(y, nameof(y));
            RequireFinite(z, nameof(z));
            X = x;
            Y = y;
            Z = z;
        }

        public bool Equals(WireRoutePoint other)
        {
            return X.Equals(other.X) && Y.Equals(other.Y) && Z.Equals(other.Z);
        }

        public override bool Equals(object obj)
        {
            return obj is WireRoutePoint && Equals((WireRoutePoint)obj);
        }

        public override int GetHashCode()
        {
            unchecked
            {
                int hash = X.GetHashCode();
                hash = (hash * 397) ^ Y.GetHashCode();
                return (hash * 397) ^ Z.GetHashCode();
            }
        }

        public override string ToString()
        {
            return "(" + X.ToString("R", CultureInfo.InvariantCulture) + ", "
                + Y.ToString("R", CultureInfo.InvariantCulture) + ", "
                + Z.ToString("R", CultureInfo.InvariantCulture) + ")";
        }

        private static void RequireFinite(double value, string name)
        {
            if (double.IsNaN(value) || double.IsInfinity(value))
                throw new ArgumentOutOfRangeException(name, "wire route coordinates must be finite.");
        }
    }

    /// <summary>
    /// Polyline preserves deliberate hand-placed bends. SmoothCurve interpolates
    /// the same saved control points into a rounded jumper path at render time.
    /// </summary>
    public enum WireRoutingMode
    {
        Polyline = 0,
        SmoothCurve = 1,
        Pcb45 = 2,
        Orthogonal = 3
    }

    /// <summary>
    /// Editable visual route between two real circuit pins. Endpoints resolve
    /// through CircuitGraph every time the scene is rendered; geometry is not
    /// an electrical connection and is never used by the solver.
    /// </summary>
    public sealed class WireRoute
    {
        public const int MaximumControlPoints = 64;
        public const double MinimumRadiusMetres = 0.00010;
        public const double MaximumRadiusMetres = 0.00250;

        private readonly List<WireRoutePoint> _controlPoints;

        public WireRouteId Id { get; private set; }
        public PinId StartPin { get; private set; }
        public PinId EndPin { get; private set; }
        public WireRoutingMode Mode { get; private set; }
        /// <summary>ARGB colour, independent of WPF and renderer types.</summary>
        public uint ColorArgb { get; private set; }
        /// <summary>Insulation radius in metres; geometry only, not conductor gauge.</summary>
        public double RadiusMetres { get; private set; }
        public IReadOnlyList<WireRoutePoint> ControlPoints
        {
            get { return _controlPoints.AsReadOnly(); }
        }

        public WireRoute(WireRouteId id, PinId startPin, PinId endPin,
            IEnumerable<WireRoutePoint> controlPoints, WireRoutingMode mode,
            uint colorArgb, double radiusMetres)
        {
            if (id.IsEmpty) throw new ArgumentException("a wire route needs an id.", nameof(id));
            if (startPin.IsEmpty) throw new ArgumentException("a wire route needs a start pin.", nameof(startPin));
            if (endPin.IsEmpty) throw new ArgumentException("a wire route needs an end pin.", nameof(endPin));
            if (startPin.Equals(endPin))
                throw new ArgumentException("a wire route must connect two different pins.", nameof(endPin));
            RequireAppearance(mode,colorArgb,radiusMetres);

            _controlPoints = new List<WireRoutePoint>();
            if(controlPoints!=null)
                foreach(var point in controlPoints)
                {
                    if(_controlPoints.Count==MaximumControlPoints)
                        throw new ArgumentOutOfRangeException(nameof(controlPoints),
                            "a route cannot contain more than " + MaximumControlPoints + " control points.");
                    _controlPoints.Add(point);
                }

            Id = id;
            StartPin = startPin;
            EndPin = endPin;
            Mode = mode;
            ColorArgb = colorArgb;
            RadiusMetres = radiusMetres;
        }

        internal static void RequireAppearance(WireRoutingMode mode,uint colorArgb,double radiusMetres)
        {
            if (!Enum.IsDefined(typeof(WireRoutingMode),mode))
                throw new ArgumentOutOfRangeException(nameof(mode));
            if ((colorArgb >> 24) == 0)
                throw new ArgumentOutOfRangeException(nameof(colorArgb),
                    "a wire route cannot have a fully transparent colour.");
            if (double.IsNaN(radiusMetres) || double.IsInfinity(radiusMetres)
                || radiusMetres < MinimumRadiusMetres || radiusMetres > MaximumRadiusMetres)
                throw new ArgumentOutOfRangeException(nameof(radiusMetres),
                    "wire radius must be between 0.10 mm and 2.50 mm.");
        }

        public WireRoute WithControlPoints(IEnumerable<WireRoutePoint> points)
        {
            return new WireRoute(Id, StartPin, EndPin, points,
                Mode, ColorArgb, RadiusMetres);
        }

        public WireRoute WithAppearance(uint colorArgb, double radiusMetres)
        {
            return new WireRoute(Id, StartPin, EndPin, _controlPoints,
                Mode, colorArgb, radiusMetres);
        }

        public WireRoute WithMode(WireRoutingMode mode)
        {
            return new WireRoute(Id, StartPin, EndPin, _controlPoints,
                mode, ColorArgb, RadiusMetres);
        }
    }

    /// <summary>
    /// Persistent route collection, sorted by stable route id for deterministic
    /// project files. It deliberately has no method that changes CircuitGraph.
    /// </summary>
    public sealed class WireRouteMap
    {
        private readonly SortedDictionary<string, WireRoute> _routes =
            new SortedDictionary<string, WireRoute>(StringComparer.Ordinal);

        public int Count { get { return _routes.Count; } }

        public IReadOnlyList<WireRoute> Routes
        {
            get { return new List<WireRoute>(_routes.Values); }
        }

        public void Add(WireRoute route)
        {
            if (route == null) throw new ArgumentNullException(nameof(route));
            if (_routes.ContainsKey(route.Id.Value))
                throw new ArgumentException("wire route id '" + route.Id + "' already exists.");
            _routes.Add(route.Id.Value, route);
        }

        public void Set(WireRoute route)
        {
            if (route == null) throw new ArgumentNullException(nameof(route));
            _routes[route.Id.Value] = route;
        }

        public bool TryGet(WireRouteId id, out WireRoute route)
        {
            if (id.IsEmpty)
            {
                route = null;
                return false;
            }
            return _routes.TryGetValue(id.Value, out route);
        }

        public bool Remove(WireRouteId id)
        {
            return !id.IsEmpty && _routes.Remove(id.Value);
        }

        public WireRouteMap Clone()
        {
            var copy = new WireRouteMap();
            foreach (WireRoute route in _routes.Values)
                copy.Add(route);
            return copy;
        }

        /// <summary>
        /// Reports orphaned or electrically stale routes. These are warnings:
        /// the route is retained in the document so a temporarily disconnected
        /// wire can be repaired rather than silently deleted.
        /// </summary>
        public IReadOnlyList<GraphProblem> Validate(CircuitGraph graph)
        {
            var problems = new List<GraphProblem>();
            if (graph == null) return problems;

            foreach (WireRoute route in _routes.Values)
            {
                ComponentInstance startOwner = graph.Component(route.StartPin.Owner);
                ComponentInstance endOwner = graph.Component(route.EndPin.Owner);
                if (startOwner == null || !startOwner.HasPin(route.StartPin.PinName)
                    || endOwner == null || !endOwner.HasPin(route.EndPin.PinName))
                {
                    problems.Add(new GraphProblem
                    {
                        Severity = "warning",
                        Object = route.Id.Value,
                        Detail = "has an endpoint that no longer exists in the circuit graph.",
                        Remedy = "Reconnect the route to valid component pins or delete this visual route."
                    });
                    continue;
                }

                NetId startNet = graph.NetOf(route.StartPin);
                NetId endNet = graph.NetOf(route.EndPin);
                if (startNet.IsEmpty || !startNet.Equals(endNet) || graph.Net(startNet) == null)
                {
                    problems.Add(new GraphProblem
                    {
                        Severity = "warning",
                        Object = route.Id.Value,
                        Detail = "is not backed by a current CircuitGraph connection between its endpoint pins.",
                        Remedy = "Reconnect the endpoints in the Wire tool; route geometry alone never creates connectivity."
                    });
                }
            }

            return problems;
        }
    }
}
