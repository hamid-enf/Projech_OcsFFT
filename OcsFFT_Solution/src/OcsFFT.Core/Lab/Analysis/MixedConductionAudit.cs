using System;
using System.Collections.Generic;
namespace Enf.OcsFFT.Core.Lab.Solver
{
    public sealed class MixedConductionIterationAudit
    {
        public int Iteration { get; internal set; }
        public double TotalDissipatedWatts { get; internal set; }
        public double TotalAmbientHeatWatts { get; internal set; }
        public double NetInternalExchangeWatts { get; internal set; }
        public double GlobalHeatImbalanceWatts { get; internal set; }
        public double EntropyProductionWattsPerKelvin { get; internal set; }
        public double MaximumLinkWatts { get; internal set; }
    }
    public sealed partial class MixedElectrothermalReport
    {
        private static double ConductionFinite(double value)
        {
            if (!double.IsFinite(value))
                throw new InvalidOperationException("Conduction audit exceeds finite support.");
            return value;
        }
        public IReadOnlyList<MixedConductionIterationAudit> AuditConduction()
        {
            if (ThermalLinks == null || LinkHistory == null || LinkHistory.Count != ThermalLinks.Count * ElectricalSolves)
                throw new InvalidOperationException("Conduction audit requires complete explicit link history.");
            var positions = new Dictionary<Enf.OcsFFT.Core.Lab.Domain.ComponentInstanceId, int>();
            for (int i = 0; i < Nodes.Count; i++)
                positions.Add(Nodes[i].Component, i);
            var result = new List<MixedConductionIterationAudit>();
            // Bucket references only; validate each iteration in the original
            // order below. Out-of-schedule rows remain ignored as before.
            int iterations = Math.Max(0, ElectricalSolves);
            var thermalByIteration = new List<MixedThermalRow>[iterations];
            var flowsByIteration = new List<ThermalLinkFlow>[iterations];
            if (iterations > 0)
            {
                foreach (var row in History)
                    if (row.Iteration >= 0 && row.Iteration < iterations)
                    {
                        var bucket = thermalByIteration[row.Iteration];
                        if (bucket == null) thermalByIteration[row.Iteration] = bucket = new List<MixedThermalRow>();
                        bucket.Add(row);
                    }
                foreach (var flow in LinkHistory)
                    if (flow.Iteration >= 0 && flow.Iteration < iterations)
                    {
                        var bucket = flowsByIteration[flow.Iteration];
                        if (bucket == null) flowsByIteration[flow.Iteration] = bucket = new List<ThermalLinkFlow>();
                        bucket.Add(flow);
                    }
            }
            var rows = new MixedThermalRow[Nodes.Count];
            var outward = new double[Nodes.Count];
            var seen = new bool[ThermalLinks.Count];
            for (int iteration = 0; iteration < ElectricalSolves; iteration++)
            {
                var audit = new MixedConductionIterationAudit { Iteration = iteration };
                Array.Clear(rows, 0, rows.Length);
                Array.Clear(outward, 0, outward.Length);
                Array.Clear(seen, 0, seen.Length);
                if (thermalByIteration[iteration] != null)
                foreach (var row in thermalByIteration[iteration])
                    {
                        int index;
                        if (!positions.TryGetValue(row.Component, out index) || rows[index] != null)
                            throw new InvalidOperationException("Invalid common thermal row identity in conduction audit.");
                        rows[index] = row;
                    }
                foreach (var row in rows)
                    if (row == null)
                        throw new InvalidOperationException("Missing common thermal row in conduction audit.");
                double flowScale = 0;
                if (flowsByIteration[iteration] != null)
                foreach (var flow in flowsByIteration[iteration])
                {
                    int linkIndex = flow.LinkIndex;
                    if (linkIndex < 0 || linkIndex >= ThermalLinks.Count || seen[linkIndex])
                        throw new InvalidOperationException("Duplicate/invalid thermal link history index.");
                    seen[linkIndex] = true;
                    var link = ThermalLinks[linkIndex];
                    int from = positions[link.From];
                    int to = positions[link.To];
                    if (flow.From != link.From || flow.To != link.To || flow.FromKelvin != rows[from].SolvedKelvin ||
                        flow.ToKelvin != rows[to].SolvedKelvin || flow.FromToWatts != link.WattsPerKelvin * (flow.FromKelvin - flow.ToKelvin))
                        throw new InvalidOperationException("Thermal link history does not reproduce actual solved temperatures/conductance.");
                    outward[from] = ConductionFinite(outward[from] + flow.FromToWatts);
                    outward[to] = ConductionFinite(outward[to] - flow.FromToWatts);
                    flowScale = ConductionFinite(flowScale + Math.Abs(flow.FromToWatts));
                    audit.MaximumLinkWatts = Math.Max(audit.MaximumLinkWatts, Math.Abs(flow.FromToWatts));
                    double entropy = flow.FromToWatts * ((flow.FromKelvin - flow.ToKelvin) / flow.FromKelvin / flow.ToKelvin);
                    if (!double.IsFinite(entropy) || entropy < 0)
                        throw new InvalidOperationException("Passive thermal link entropy production must be finite nonnegative.");
                    audit.EntropyProductionWattsPerKelvin = ConductionFinite(audit.EntropyProductionWattsPerKelvin + entropy);
                }
                foreach (bool present in seen)
                    if (!present)
                        throw new InvalidOperationException("Missing thermal link history observation.");
                for (int i = 0; i < Nodes.Count; i++)
                {
                    var row = rows[i];
                    var node = Nodes[i];
                    if (outward[i] != row.ConductedOutWatts)
                        throw new InvalidOperationException("Node conduction total does not reproduce pairwise link flows.");
                    double ambientHeat = node.ThetaKelvinPerWatt == 0 ? row.PowerWatts - outward[i]
                        : (row.SolvedKelvin - node.AmbientKelvin) / node.ThetaKelvinPerWatt + row.SurfaceOutWatts;
                    audit.TotalDissipatedWatts = ConductionFinite(audit.TotalDissipatedWatts + row.PowerWatts);
                    audit.TotalAmbientHeatWatts = ConductionFinite(audit.TotalAmbientHeatWatts + ambientHeat);
                    audit.NetInternalExchangeWatts = ConductionFinite(audit.NetInternalExchangeWatts + outward[i]);
                }
                if (flowScale == 0 ? audit.NetInternalExchangeWatts != 0 : Math.Abs(audit.NetInternalExchangeWatts) / flowScale > 1e-12)
                    throw new InvalidOperationException("Internal conduction created or destroyed net heat.");
                audit.GlobalHeatImbalanceWatts = ConductionFinite(audit.TotalDissipatedWatts - audit.TotalAmbientHeatWatts);
                result.Add(audit);
            }
            return result.AsReadOnly();
        }
    }
}
