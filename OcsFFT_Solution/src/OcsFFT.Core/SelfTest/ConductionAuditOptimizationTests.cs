using System;
using System.Collections.Generic;
using Enf.OcsFFT.Core.Lab.Solver;
namespace Enf.OcsFFT.Core
{
    internal static class ConductionAuditOptimizationTests
    {
        internal static void Compare(MixedElectrothermalReport report)
        {
            CompareValues(report);
            var originalRows = report.History; var originalFlows = report.LinkHistory;
            try
            {
                var rows = new List<MixedThermalRow>(originalRows); rows.Reverse();
                var flows = new List<ThermalLinkFlow>(originalFlows); flows.Reverse();
                report.History = rows.AsReadOnly(); report.LinkHistory = flows.AsReadOnly();
                CompareValues(report);
                rows = new List<MixedThermalRow>(originalRows);
                rows.RemoveAt(0); report.History = rows.AsReadOnly(); report.LinkHistory = originalFlows;
                bool actual = false, expected = false;
                try { report.AuditConduction(); } catch (InvalidOperationException) { actual = true; }
                try { Legacy(report); } catch (InvalidOperationException) { expected = true; }
                SelfTestHost.Check(actual && expected, "bucketed conduction: incomplete node history still refused");
                rows = new List<MixedThermalRow>(originalRows);
                if (rows.Count > 1 && rows[0].Iteration == rows[1].Iteration)
                {
                    rows[1] = rows[0]; report.History = rows.AsReadOnly();
                    actual = false; expected = false;
                    try { report.AuditConduction(); } catch (InvalidOperationException) { actual = true; }
                    try { Legacy(report); } catch (InvalidOperationException) { expected = true; }
                    SelfTestHost.Check(actual && expected, "bucketed conduction: duplicated node identity still refused");
                }
            }
            finally { report.History = originalRows; report.LinkHistory = originalFlows; }
        }
        private static void CompareValues(MixedElectrothermalReport report)
        {
            var a = report.AuditConduction(); var b = Legacy(report);
            bool same = a.Count == b.Count;
            for (int i = 0; same && i < a.Count; i++)
                same &= a[i].Iteration == b[i].Iteration && a[i].TotalDissipatedWatts == b[i].TotalDissipatedWatts &&
                    a[i].TotalAmbientHeatWatts == b[i].TotalAmbientHeatWatts && a[i].NetInternalExchangeWatts == b[i].NetInternalExchangeWatts &&
                    a[i].GlobalHeatImbalanceWatts == b[i].GlobalHeatImbalanceWatts &&
                    a[i].EntropyProductionWattsPerKelvin == b[i].EntropyProductionWattsPerKelvin && a[i].MaximumLinkWatts == b[i].MaximumLinkWatts;
            SelfTestHost.Check(same, "bucketed conduction: all per-iteration heat/entropy diagnostics match original, including reordered history");
        }
        // Pre-bucketing implementation retained only as a test oracle.
        private static double ConductionFinite(double value)
        {
            if (!double.IsFinite(value))
                throw new InvalidOperationException("Conduction audit exceeds finite support.");
            return value;
        }
        private static IReadOnlyList<MixedConductionIterationAudit> Legacy(MixedElectrothermalReport report)
        {
            if (report.ThermalLinks == null || report.LinkHistory == null || report.LinkHistory.Count != report.ThermalLinks.Count * report.ElectricalSolves)
                throw new InvalidOperationException("Conduction audit requires complete explicit link history.");
            var positions = new Dictionary<Enf.OcsFFT.Core.Lab.Domain.ComponentInstanceId, int>();
            for (int i = 0; i < report.Nodes.Count; i++)
                positions.Add(report.Nodes[i].Component, i);
            var result = new List<MixedConductionIterationAudit>();
            for (int iteration = 0; iteration < report.ElectricalSolves; iteration++)
            {
                var audit = new MixedConductionIterationAudit { Iteration = iteration };
                var rows = new MixedThermalRow[report.Nodes.Count];
                foreach (var row in report.History)
                    if (row.Iteration == iteration)
                    {
                        int index;
                        if (!positions.TryGetValue(row.Component, out index) || rows[index] != null)
                            throw new InvalidOperationException("Invalid common thermal row identity in conduction audit.");
                        rows[index] = row;
                    }
                foreach (var row in rows)
                    if (row == null)
                        throw new InvalidOperationException("Missing common thermal row in conduction audit.");
                var outward = new double[report.Nodes.Count];
                var seen = new bool[report.ThermalLinks.Count];
                double flowScale = 0;
                foreach (var flow in report.LinkHistory)
                {
                    if (flow.Iteration != iteration)
                        continue;
                    int linkIndex = flow.LinkIndex;
                    if (linkIndex < 0 || linkIndex >= report.ThermalLinks.Count || seen[linkIndex])
                        throw new InvalidOperationException("Duplicate/invalid thermal link history index.");
                    seen[linkIndex] = true;
                    var link = report.ThermalLinks[linkIndex];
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
                for (int i = 0; i < report.Nodes.Count; i++)
                {
                    var row = rows[i];
                    var node = report.Nodes[i];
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
