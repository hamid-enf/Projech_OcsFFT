using System;
using System.Collections.Generic;
using Enf.OcsFFT.Core.Lab.Domain;
namespace Enf.OcsFFT.Core.Lab.Solver
{
    public sealed class ThermalConductanceLink
    {
        public ComponentInstanceId From { get; }
        public ComponentInstanceId To { get; }
        public double WattsPerKelvin { get; }
        public string Basis { get; }
        public ThermalConductanceLink(ComponentInstanceId from, ComponentInstanceId to, double wattsPerKelvin, string basis)
        {
            if (from.IsEmpty || to.IsEmpty || from == to || !double.IsFinite(wattsPerKelvin) || wattsPerKelvin <= 0 ||
                wattsPerKelvin > 1e6 || string.IsNullOrWhiteSpace(basis) || basis.Length > 1024)
                throw new ArgumentException("Thermal link needs distinct owners, G in (0,1e6] W/K and explicit basis.");
            From = from;
            To = to;
            WattsPerKelvin = wattsPerKelvin;
            Basis = basis.Trim();
        }
    }
    public sealed class ThermalLinkFlow
    {
        public int Iteration { get; internal set; }
        public int LinkIndex { get; internal set; }
        public ComponentInstanceId From { get; internal set; }
        public ComponentInstanceId To { get; internal set; }
        public double FromKelvin { get; internal set; }
        public double ToKelvin { get; internal set; }
        public double FromToWatts { get; internal set; }
    }
    public sealed class ThermalConductionSample
    {
        public IReadOnlyList<double> NetOutwardWatts { get; internal set; }
        public IReadOnlyList<ThermalLinkFlow> Flows { get; internal set; }
        public double InternalExchangeClosureWatts { get; internal set; }
    }
    public sealed class ThermalConductanceNetwork
    {
        private readonly List<ThermalConductanceLink> _links = new List<ThermalConductanceLink>();
        private readonly List<int> _from = new List<int>();
        private readonly List<int> _to = new List<int>();
        private readonly int _nodeCount;
        private readonly List<ComponentInstanceId> _owners = new List<ComponentInstanceId>();
        public IReadOnlyList<ThermalConductanceLink> Links => _links.AsReadOnly();
        public ThermalConductanceNetwork(IReadOnlyList<MixedThermalNode> nodes, IReadOnlyList<ThermalConductanceLink> links)
        {
            if (nodes == null || nodes.Count < 1 || nodes.Count > 64 || links == null || links.Count > 256)
                throw new ArgumentException("Thermal conduction needs 1..64 nodes and zero to 256 explicit links.");
            _nodeCount = nodes.Count;
            var owners = new Dictionary<ComponentInstanceId, int>();
            for (int i = 0; i < nodes.Count; i++)
            {
                var node = nodes[i];
                if (node == null || node.Component.IsEmpty || owners.ContainsKey(node.Component))
                    throw new ArgumentException("Thermal conduction node identities must be unique and explicit.");
                owners.Add(node.Component, i);
                _owners.Add(node.Component);
            }
            var pairs = new HashSet<string>(StringComparer.Ordinal);
            foreach (var link in links)
            {
                int from;
                int to;
                if (link == null || !owners.TryGetValue(link.From, out from) || !owners.TryGetValue(link.To, out to))
                    throw new ArgumentException("Thermal link endpoint is not a configured mixed thermal owner.");
                string pair = Math.Min(from, to) + ":" + Math.Max(from, to);
                if (!pairs.Add(pair))
                    throw new ArgumentException("Duplicate undirected thermal link; combine measured parallel paths explicitly instead of double counting.");
                _links.Add(link);
                _from.Add(from);
                _to.Add(to);
            }
        }
        public double[,] ConductanceLaplacian()
        {
            var matrix = new double[_nodeCount, _nodeCount];
            for (int i = 0; i < _links.Count; i++)
            {
                int from = _from[i];
                int to = _to[i];
                double conductance = _links[i].WattsPerKelvin;
                matrix[from, from] += conductance;
                matrix[to, to] += conductance;
                matrix[from, to] -= conductance;
                matrix[to, from] -= conductance;
            }
            for (int row = 0; row < _nodeCount; row++)
            {
                double sum = 0;
                double scale = 0;
                for (int col = 0; col < _nodeCount; col++)
                {
                    double value = matrix[row, col];
                    if (!double.IsFinite(value) || value != matrix[col, row])
                        throw new InvalidOperationException("Thermal link Laplacian must be finite and symmetric.");
                    sum += value;
                    scale += Math.Abs(value);
                }
                if (scale == 0 ? sum != 0 : Math.Abs(sum) / scale > 1e-12)
                    throw new InvalidOperationException("Thermal link Laplacian row must conserve exchange power.");
            }
            return matrix;
        }
        public IReadOnlyList<double> IterationDiagonalFactors(IReadOnlyList<MixedThermalNode> nodes)
        {
            if (nodes == null || nodes.Count != _nodeCount)
                throw new ArgumentException("Thermal iteration diagonal requires complete node ordering.");
            var sums = new double[_nodeCount];
            for (int i = 0; i < _links.Count; i++)
            {
                if (nodes[_from[i]].Component != _links[i].From || nodes[_to[i]].Component != _links[i].To)
                    throw new ArgumentException("Thermal conduction node ordering changed.");
                sums[_from[i]] += _links[i].WattsPerKelvin;
                sums[_to[i]] += _links[i].WattsPerKelvin;
            }
            var factors = new List<double>();
            for (int i = 0; i < _nodeCount; i++)
            {
                double factor = 1 + nodes[i].ThetaKelvinPerWatt * sums[i];
                if (!double.IsFinite(factor) || factor < 1)
                    throw new ArgumentException("Thermal iteration diagonal exceeds finite positive support.");
                factors.Add(factor);
            }
            return factors.AsReadOnly();
        }
        public ThermalConductionSample AtTemperatures(IReadOnlyList<double> temperatures, int iteration)
        {
            if (temperatures == null || temperatures.Count != _nodeCount || iteration < 0 || iteration > 63)
                throw new ArgumentException("Conduction sample needs complete temperatures and an iteration index 0..63.");
            foreach (double temperature in temperatures)
                if (!double.IsFinite(temperature) || temperature <= 0)
                    throw new ArgumentException("Conduction temperatures must be positive finite Kelvin.");
            var outward = new double[_nodeCount];
            var flows = new List<ThermalLinkFlow>();
            double absoluteExchange = 0;
            for (int i = 0; i < _links.Count; i++)
            {
                var link = _links[i];
                double from = temperatures[_from[i]];
                double to = temperatures[_to[i]];
                double watts = link.WattsPerKelvin * (from - to);
                outward[_from[i]] += watts;
                outward[_to[i]] -= watts;
                absoluteExchange += Math.Abs(watts);
                if (!double.IsFinite(watts) || !double.IsFinite(outward[_from[i]]) ||
                    !double.IsFinite(outward[_to[i]]) || !double.IsFinite(absoluteExchange))
                    throw new ArgumentException("Thermal conduction flow accumulation exceeds finite support.");
                flows.Add(new ThermalLinkFlow
                {
                    Iteration = iteration, LinkIndex = i, From = link.From, To = link.To,
                    FromKelvin = from, ToKelvin = to, FromToWatts = watts
                });
            }
            double closure = 0;
            foreach (double watts in outward)
                closure += watts;
            if (!double.IsFinite(closure) || (absoluteExchange == 0 ? closure != 0 : Math.Abs(closure) / absoluteExchange > 1e-12))
                throw new ArgumentException("Internal thermal conduction does not conserve net exchanged power.");
            return new ThermalConductionSample
            {
                NetOutwardWatts = new List<double>(outward).AsReadOnly(), Flows = flows.AsReadOnly(),
                InternalExchangeClosureWatts = Math.Abs(closure)
            };
        }
        public IReadOnlyList<IReadOnlyList<ComponentInstanceId>> ConnectedGroups(IReadOnlyList<MixedThermalNode> nodes)
        {
            if (nodes == null || nodes.Count != _nodeCount)
                throw new ArgumentException("Conduction connectivity needs original node ordering.");
            for (int i = 0; i < _nodeCount; i++)
                if (nodes[i] == null || nodes[i].Component != _owners[i])
                    throw new ArgumentException("Conduction connectivity node ordering changed.");
            var visited = new bool[_nodeCount];
            var result = new List<IReadOnlyList<ComponentInstanceId>>();
            for (int seed = 0; seed < _nodeCount; seed++)
            {
                if (visited[seed])
                    continue;
                var group = new List<ComponentInstanceId>();
                var queue = new Queue<int>();
                queue.Enqueue(seed);
                visited[seed] = true;
                while (queue.Count > 0)
                {
                    int node = queue.Dequeue();
                    group.Add(nodes[node].Component);
                    for (int i = 0; i < _links.Count; i++)
                    {
                        int peer = _from[i] == node ? _to[i] : _to[i] == node ? _from[i] : -1;
                        if (peer < 0 || visited[peer])
                            continue;
                        visited[peer] = true;
                        queue.Enqueue(peer);
                    }
                }
                result.Add(group.AsReadOnly());
            }
            return result.AsReadOnly();
        }
    }
}
