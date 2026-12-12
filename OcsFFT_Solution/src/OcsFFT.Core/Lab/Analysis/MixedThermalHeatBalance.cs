using System;
using System.Collections.Generic;
using Enf.OcsFFT.Core.Lab.Domain;
namespace Enf.OcsFFT.Core.Lab.Solver
{
    public sealed class MixedThermalHeatBalance
    {
        public ComponentInstanceId Component { get; internal set; }
        public string Kind { get; internal set; }
        public double DissipatedWatts { get; internal set; }
        public double SurfaceOutWatts { get; internal set; }
        public double ConductedOutWatts { get; internal set; }
        public double HeatToAmbientWatts { get; internal set; }
        public double UnbalancedWatts { get; internal set; }
        public double? RelativeImbalance { get; internal set; }
        public bool IdealIsothermalSink { get; internal set; }
    }
    public sealed partial class MixedElectrothermalReport
    {
        public IReadOnlyList<MixedThermalHeatBalance> FinalHeatBalances()
        {
            if (FinalRows == null || Nodes == null || FinalRows.Count != Nodes.Count)
                throw new InvalidOperationException("Complete final mixed thermal rows are required for heat accounting.");
            var models = new Dictionary<ComponentInstanceId, MixedThermalNode>();
            foreach (var node in Nodes)
                models.Add(node.Component, node);
            var balances = new List<MixedThermalHeatBalance>();
            var seen = new HashSet<ComponentInstanceId>();
            foreach (var row in FinalRows)
            {
                MixedThermalNode node;
                if (!seen.Add(row.Component) || !models.TryGetValue(row.Component, out node))
                    throw new InvalidOperationException("Duplicate/unmapped final heat accounting identity.");
                bool ideal = node.ThetaKelvinPerWatt == 0;
                double heat = ideal ? row.PowerWatts - row.ConductedOutWatts : (row.SolvedKelvin - node.AmbientKelvin) / node.ThetaKelvinPerWatt + row.SurfaceOutWatts;
                double difference = row.PowerWatts - heat - row.ConductedOutWatts;
                double scale = Math.Max(Math.Abs(row.PowerWatts), Math.Max(Math.Abs(heat), Math.Abs(row.ConductedOutWatts)));
                if (!double.IsFinite(heat) || !double.IsFinite(difference))
                    throw new InvalidOperationException("Mixed final heat accounting exceeds finite support.");
                balances.Add(new MixedThermalHeatBalance
                {
                    Component = row.Component,
                    Kind = row.Kind,
                    DissipatedWatts = row.PowerWatts,
                    HeatToAmbientWatts = heat,
                    ConductedOutWatts = row.ConductedOutWatts,
                    SurfaceOutWatts = row.SurfaceOutWatts,
                    UnbalancedWatts = difference,
                    RelativeImbalance = scale > 0 ? difference / scale : (double?)null,
                    IdealIsothermalSink = ideal
                });
            }
            return balances.AsReadOnly();
        }
    }
}
