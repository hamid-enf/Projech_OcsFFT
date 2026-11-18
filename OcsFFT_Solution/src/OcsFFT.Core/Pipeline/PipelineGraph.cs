// =====================================================================
// ENF OcsFFT — Core / Pipeline / PipelineGraph.cs
// ---------------------------------------------------------------------
// LX-06.1: Directed acyclic signal-processing pipeline model with DFS
// topological sort, cycle detection, JSON round-trip, and cancellable
// async execution reusing FilterDesign / FeatureExtractor / Health.
// =====================================================================

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Threading;
using System.Threading.Tasks;
using Enf.OcsFFT.Core.Features;
using Enf.OcsFFT.Core.Signals;

namespace Enf.OcsFFT.Core.Pipeline
{
    public sealed class PipelineEdge
    {
        public string SourceId = "";
        public string SourcePort = "out";
        public string TargetId = "";
        public string TargetPort = "in";
    }

    public sealed class NodeData
    {
        public double[] Samples = new double[0];
        public double SampleRateHz = 10000.0;
        public FeatureSet Features;
        public Dictionary<string, object> Metadata = new Dictionary<string, object>(StringComparer.Ordinal);
    }

    public abstract class PipelineNode
    {
        public string Id = "";
        public string Label = "";
        public double X;
        public double Y;
        public abstract string NodeKind { get; }
        public virtual string[] InputPorts { get { return new[] { "in" }; } }
        public virtual string[] OutputPorts { get { return new[] { "out" }; } }
        public virtual Dictionary<string, object> SerializeConfig()
        {
            return new Dictionary<string, object>(StringComparer.Ordinal);
        }
        public abstract Task<NodeData> ExecuteAsync(NodeData input, CancellationToken ct);
    }

    public sealed class SignalSourceNode : PipelineNode
    {
        public override string NodeKind { get { return "Source"; } }
        public override string[] InputPorts { get { return new string[0]; } }
        public double[] SignalSamples = new double[0];
        public double SampleRateHz = 10000.0;

        public override Dictionary<string, object> SerializeConfig()
        {
            return new Dictionary<string, object>
            {
                { "sampleRateHz", SampleRateHz },
                { "samples", SignalSamples ?? new double[0] }
            };
        }

        public override Task<NodeData> ExecuteAsync(NodeData input, CancellationToken ct)
        {
            ct.ThrowIfCancellationRequested();
            return Task.FromResult(new NodeData
            {
                Samples = SignalSamples != null ? (double[])SignalSamples.Clone() : new double[0],
                SampleRateHz = SampleRateHz
            });
        }
    }

    public sealed class LowPassFilterNode : PipelineNode
    {
        public override string NodeKind { get { return "LowPassFilter"; } }
        public double CutoffHz = 1000.0;
        public int Order = 4;

        public override Dictionary<string, object> SerializeConfig()
        {
            return new Dictionary<string, object>
            {
                { "cutoffHz", CutoffHz },
                { "order", Order }
            };
        }

        public override Task<NodeData> ExecuteAsync(NodeData input, CancellationToken ct)
        {
            ct.ThrowIfCancellationRequested();
            NodeData src = input ?? new NodeData();
            double fs = src.SampleRateHz > 0.0 ? src.SampleRateHz : 10000.0;
            if (src.Samples == null || src.Samples.Length == 0)
                return Task.FromResult(new NodeData { SampleRateHz = fs });

            double fc = Math.Min(CutoffHz, fs * 0.45);
            SosFilter sos = ClassicFilterDesign.Butterworth(Order, fc, fs, FilterPassType.LowPass);
            double[] y = sos.Apply(src.Samples);
            return Task.FromResult(new NodeData { Samples = y, SampleRateHz = fs });
        }
    }

    public sealed class FeatureExtractNode : PipelineNode
    {
        public override string NodeKind { get { return "FeatureExtractor"; } }

        public override Task<NodeData> ExecuteAsync(NodeData input, CancellationToken ct)
        {
            ct.ThrowIfCancellationRequested();
            NodeData src = input ?? new NodeData();
            FeatureSet fs = (src.Samples != null && src.Samples.Length > 0)
                ? FeatureExtractor.Compute(src.Samples, src.SampleRateHz > 0.0 ? src.SampleRateHz : 10000.0)
                : new FeatureSet();
            return Task.FromResult(new NodeData
            {
                Samples = src.Samples ?? new double[0],
                SampleRateHz = src.SampleRateHz,
                Features = fs
            });
        }
    }

    public sealed class ChartSinkNode : PipelineNode
    {
        public override string NodeKind { get { return "ChartSink"; } }
        public override string[] OutputPorts { get { return new string[0]; } }
        public NodeData CapturedResult { get; private set; }

        public override Task<NodeData> ExecuteAsync(NodeData input, CancellationToken ct)
        {
            ct.ThrowIfCancellationRequested();
            CapturedResult = input ?? new NodeData();
            return Task.FromResult(CapturedResult);
        }
    }

    public sealed class CircuitAfePipelineNode : PipelineNode
    {
        public override string NodeKind { get { return "CircuitAfe"; } }
        public double Gain = 5.0;
        public override Task<NodeData> ExecuteAsync(NodeData input, CancellationToken ct)
        {
            ct.ThrowIfCancellationRequested();
            NodeData src = input ?? new NodeData();
            double[] arr = src.Samples ?? new double[0];
            var outS = new double[arr.Length];
            for (int i = 0; i < arr.Length; i++) outS[i] = Math.Max(-5.0, Math.Min(5.0, arr[i] * Gain));
            var nd = new NodeData { Samples = outS, SampleRateHz = src.SampleRateHz };
            nd.Metadata["afeGain"] = Gain;
            return Task.FromResult(nd);
        }
    }

    public sealed class RfChainPipelineNode : PipelineNode
    {
        public override string NodeKind { get { return "RfChain"; } }
        public double PaBackoffDb = 6.0;
        public override Task<NodeData> ExecuteAsync(NodeData input, CancellationToken ct)
        {
            ct.ThrowIfCancellationRequested();
            NodeData src = input ?? new NodeData();
            Enf.OcsFFT.Core.Rf.EndToEndRfChainResult rf = Enf.OcsFFT.Core.Rf.RfAnalogEquivalentsEngine.RunEndToEndRfChain(PaBackoffDb, 2.0, 1.8);
            var nd = new NodeData { Samples = rf.StageSnrDb, SampleRateHz = src.SampleRateHz };
            nd.Metadata["rfEvmPct"] = rf.EndToEndEvmPct;
            nd.Metadata["rfNfDb"] = rf.CascadeNfDb;
            return Task.FromResult(nd);
        }
    }

    public sealed class RoboticsPidPipelineNode : PipelineNode
    {
        public override string NodeKind { get { return "RoboticsPid"; } }
        public double TargetForceN = 20.0;
        public override Task<NodeData> ExecuteAsync(NodeData input, CancellationToken ct)
        {
            ct.ThrowIfCancellationRequested();
            NodeData src = input ?? new NodeData();
            Enf.OcsFFT.Core.Robotics.HybridForcePositionResult rob = Enf.OcsFFT.Core.Robotics.RoboticsStandardClosureEngine.SimulateHybridForcePositionControl(TargetForceN);
            var nd = new NodeData { Samples = rob.NormalForceN, SampleRateHz = 50.0 };
            nd.Metadata["forceRmseN"] = rob.ForceRmseN;
            return Task.FromResult(nd);
        }
    }

    public sealed class PipelineGraph
    {
        public List<PipelineNode> Nodes = new List<PipelineNode>();
        public List<PipelineEdge> Edges = new List<PipelineEdge>();

        public List<PipelineNode> TopologicalSort()
        {
            var byId = new Dictionary<string, PipelineNode>(StringComparer.Ordinal);
            var adj = new Dictionary<string, List<string>>(StringComparer.Ordinal);
            for (int i = 0; i < Nodes.Count; i++)
            {
                PipelineNode n = Nodes[i];
                if (n == null || string.IsNullOrEmpty(n.Id))
                    throw new InvalidOperationException("Pipeline node must have a non-empty Id.");
                if (byId.ContainsKey(n.Id))
                    throw new InvalidOperationException("Duplicate node Id: " + n.Id);
                byId[n.Id] = n;
                adj[n.Id] = new List<string>();
            }

            for (int i = 0; i < Edges.Count; i++)
            {
                PipelineEdge e = Edges[i];
                if (e == null) continue;
                if (!byId.ContainsKey(e.SourceId) || !byId.ContainsKey(e.TargetId))
                    throw new InvalidOperationException("Edge references missing node.");
                adj[e.SourceId].Add(e.TargetId);
            }

            // 0 = unvisited, 1 = visiting (on stack), 2 = visited
            var state = new Dictionary<string, int>(StringComparer.Ordinal);
            var postOrder = new List<PipelineNode>(Nodes.Count);

            for (int i = 0; i < Nodes.Count; i++)
            {
                string id = Nodes[i].Id;
                int st;
                state.TryGetValue(id, out st);
                if (st == 0) DfsVisit(id, adj, byId, state, postOrder);
            }

            postOrder.Reverse();
            return postOrder;
        }

        private static void DfsVisit(
            string id,
            Dictionary<string, List<string>> adj,
            Dictionary<string, PipelineNode> byId,
            Dictionary<string, int> state,
            List<PipelineNode> postOrder)
        {
            state[id] = 1;
            List<string> nexts = adj[id];
            for (int i = 0; i < nexts.Count; i++)
            {
                string to = nexts[i];
                int st;
                state.TryGetValue(to, out st);
                if (st == 1)
                    throw new InvalidOperationException("Cycle detected in pipeline at edge " + id + " -> " + to + ".");
                if (st == 0) DfsVisit(to, adj, byId, state, postOrder);
            }
            state[id] = 2;
            postOrder.Add(byId[id]);
        }

        public async Task<Dictionary<string, NodeData>> ExecuteAsync(CancellationToken ct)
        {
            List<PipelineNode> order = TopologicalSort();
            var outputs = new Dictionary<string, NodeData>(StringComparer.Ordinal);

            for (int i = 0; i < order.Count; i++)
            {
                ct.ThrowIfCancellationRequested();
                PipelineNode node = order[i];
                var incoming = new List<PipelineEdge>();
                for (int e = 0; e < Edges.Count; e++)
                {
                    if (Edges[e] != null && string.Equals(Edges[e].TargetId, node.Id, StringComparison.Ordinal))
                        incoming.Add(Edges[e]);
                }
                int maxIn = node.InputPorts != null ? node.InputPorts.Length : 0;
                if (maxIn == 0 && incoming.Count > 0)
                {
                    throw new InvalidOperationException("Source node '" + node.Id + "' cannot accept incoming edges.");
                }
                if (maxIn <= 1 && incoming.Count > 1)
                {
                    throw new InvalidOperationException("Node '" + node.Id + "' accepts 1 input but has "
                        + incoming.Count + " incoming edges (converging wires require an explicit merge node).");
                }
                NodeData input = null;
                if (incoming.Count == 1)
                {
                    outputs.TryGetValue(incoming[0].SourceId, out input);
                }
                else if (incoming.Count > 1)
                {
                    // Multi-port nodes receive the first resolved edge data with all port inputs in Metadata
                    var multi = new Dictionary<string, NodeData>(StringComparer.Ordinal);
                    for (int k = 0; k < incoming.Count; k++)
                    {
                        NodeData part;
                        if (outputs.TryGetValue(incoming[k].SourceId, out part))
                        {
                            string port = string.IsNullOrEmpty(incoming[k].TargetPort) ? ("in" + k) : incoming[k].TargetPort;
                            multi[port] = part;
                            if (input == null) input = part;
                        }
                    }
                    if (input != null) input.Metadata["__portInputs"] = multi;
                }
                outputs[node.Id] = await node.ExecuteAsync(input, ct).ConfigureAwait(false);
            }
            return outputs;
        }

        public string ToJson()
        {
            var nodeObjs = new List<object>(Nodes.Count);
            for (int i = 0; i < Nodes.Count; i++)
            {
                PipelineNode n = Nodes[i];
                nodeObjs.Add(new Dictionary<string, object>
                {
                    { "id", n.Id },
                    { "label", n.Label },
                    { "kind", n.NodeKind },
                    { "x", n.X },
                    { "y", n.Y },
                    { "config", n.SerializeConfig() }
                });
            }

            var edgeObjs = new List<object>(Edges.Count);
            for (int i = 0; i < Edges.Count; i++)
            {
                PipelineEdge e = Edges[i];
                edgeObjs.Add(new Dictionary<string, object>
                {
                    { "sourceId", e.SourceId },
                    { "sourcePort", e.SourcePort },
                    { "targetId", e.TargetId },
                    { "targetPort", e.TargetPort }
                });
            }

            return Json.Write(new Dictionary<string, object>
            {
                { "nodes", nodeObjs },
                { "edges", edgeObjs }
            });
        }

        public static PipelineGraph FromJson(string jsonText)
        {
            var g = new PipelineGraph();
            if (string.IsNullOrWhiteSpace(jsonText)) return g;
            var root = Json.Read(jsonText) as Dictionary<string, object>;
            if (root == null) return g;

            var nodesRaw = ReadList(root, "nodes");
            for (int i = 0; i < nodesRaw.Count; i++)
            {
                var d = nodesRaw[i] as Dictionary<string, object>;
                if (d == null) continue;
                string kind = ReadStr(d, "kind", "");
                string id = ReadStr(d, "id", "");
                string label = ReadStr(d, "label", "");
                double x = ReadDbl(d, "x", 0.0);
                double y = ReadDbl(d, "y", 0.0);
                object cfgObj;
                var cfg = (d.TryGetValue("config", out cfgObj) ? cfgObj as Dictionary<string, object> : null)
                    ?? new Dictionary<string, object>();

                PipelineNode node = null;
                if (kind == "Source")
                {
                    var s = new SignalSourceNode { SampleRateHz = ReadDbl(cfg, "sampleRateHz", 10000.0) };
                    var arr = ReadList(cfg, "samples");
                    var smp = new double[arr.Count];
                    for (int k = 0; k < arr.Count; k++) smp[k] = Convert.ToDouble(arr[k], CultureInfo.InvariantCulture);
                    s.SignalSamples = smp;
                    node = s;
                }
                else if (kind == "LowPassFilter")
                {
                    node = new LowPassFilterNode
                    {
                        CutoffHz = ReadDbl(cfg, "cutoffHz", 1000.0),
                        Order = ReadInt(cfg, "order", 4)
                    };
                }
                else if (kind == "FeatureExtractor") node = new FeatureExtractNode();
                else if (kind == "ChartSink") node = new ChartSinkNode();
                else if (kind == "CircuitAfe") node = new CircuitAfePipelineNode { Gain = ReadDbl(cfg, "gain", 5.0) };
                else if (kind == "RfChain") node = new RfChainPipelineNode { PaBackoffDb = ReadDbl(cfg, "backoffDb", 6.0) };
                else if (kind == "RoboticsPid") node = new RoboticsPidPipelineNode { TargetForceN = ReadDbl(cfg, "targetForceN", 20.0) };
                else throw new InvalidOperationException("Unsupported pipeline node kind '" + kind + "'.");

                if (node != null)
                {
                    node.Id = id;
                    node.Label = label;
                    node.X = x;
                    node.Y = y;
                    g.Nodes.Add(node);
                }
            }

            var edgesRaw = ReadList(root, "edges");
            for (int i = 0; i < edgesRaw.Count; i++)
            {
                var d = edgesRaw[i] as Dictionary<string, object>;
                if (d == null) continue;
                g.Edges.Add(new PipelineEdge
                {
                    SourceId = ReadStr(d, "sourceId", ""),
                    SourcePort = ReadStr(d, "sourcePort", "out"),
                    TargetId = ReadStr(d, "targetId", ""),
                    TargetPort = ReadStr(d, "targetPort", "in")
                });
            }
            return g;
        }

        private static string ReadStr(Dictionary<string, object> d, string key, string def)
        {
            object o;
            return (d != null && d.TryGetValue(key, out o) && o != null) ? Convert.ToString(o, CultureInfo.InvariantCulture) : def;
        }

        private static double ReadDbl(Dictionary<string, object> d, string key, double def)
        {
            object o;
            if (d != null && d.TryGetValue(key, out o) && o != null)
            {
                try { return Convert.ToDouble(o, CultureInfo.InvariantCulture); } catch { }
            }
            return def;
        }

        private static int ReadInt(Dictionary<string, object> d, string key, int def)
        {
            object o;
            if (d != null && d.TryGetValue(key, out o) && o != null)
            {
                try { return Convert.ToInt32(o, CultureInfo.InvariantCulture); } catch { }
            }
            return def;
        }

        private static System.Collections.IList ReadList(Dictionary<string, object> d, string key)
        {
            object o;
            if (d != null && d.TryGetValue(key, out o) && o is System.Collections.IList)
                return (System.Collections.IList)o;
            return new object[0];
        }
    }
}
