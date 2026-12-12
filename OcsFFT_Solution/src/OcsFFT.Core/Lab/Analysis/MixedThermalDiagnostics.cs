using System;
using System.Collections.Generic;
using Enf.OcsFFT.Core.Lab.Domain;
namespace Enf.OcsFFT.Core.Lab.Solver
{
    public sealed class MixedThermalIterationSummary
    {
        public int Iteration { get; internal set; }
        public double ResistorWatts { get; internal set; }
        public double DiodeWatts { get; internal set; }
        public double TotalWatts { get; internal set; }
        public double MaximumResidualKelvin { get; internal set; }
        public ComponentInstanceId WorstResidualComponent { get; internal set; }
        public double MaximumSolvedKelvin { get; internal set; }
        public double MaximumActualStepKelvin { get; internal set; }
        public int ResidualSignChanges { get; internal set; }
        public int NodeCount { get; internal set; }
    }
    public sealed partial class MixedElectrothermalReport
    {
        public IReadOnlyList<MixedThermalIterationSummary> SummarizeIterations()
        {
            var result = new List<MixedThermalIterationSummary>();
            var previous = new Dictionary<ComponentInstanceId, MixedThermalRow>();
            var models = new Dictionary<ComponentInstanceId, MixedThermalNode>();
            foreach (var node in Nodes)
                models.Add(node.Component, node);
            for (int iteration = 0; iteration < ElectricalSolves; iteration++)
            {
                var summary = new MixedThermalIterationSummary { Iteration = iteration };
                var seen = new HashSet<ComponentInstanceId>();
                foreach (var row in History)
                {
                    if (row.Iteration != iteration)
                        continue;
                    MixedThermalNode node;
                    if (!seen.Add(row.Component) || !models.TryGetValue(row.Component, out node) ||
                        node.Kind != row.Kind || node.Primitive != row.Primitive)
                        throw new InvalidOperationException("Mixed thermal history identity does not match explicit node model.");
                    double target = node.AmbientKelvin + node.ThetaKelvinPerWatt * (row.PowerWatts - row.ConductedOutWatts - row.SurfaceOutWatts);
                    if (!double.IsFinite(target) || target != row.TargetKelvin ||
                        row.TargetKelvin - row.SolvedKelvin != row.ResidualKelvin)
                        throw new InvalidOperationException("Mixed thermal history does not close to its actual solved residual.");
                    if (row.Kind == "resistor")
                        summary.ResistorWatts += row.PowerWatts;
                    else
                        summary.DiodeWatts += row.PowerWatts;
                    if (summary.NodeCount == 0 || Math.Abs(row.ResidualKelvin) > summary.MaximumResidualKelvin)
                    {
                        summary.MaximumResidualKelvin = Math.Abs(row.ResidualKelvin);
                        summary.WorstResidualComponent = row.Component;
                    }
                    summary.MaximumSolvedKelvin = Math.Max(summary.MaximumSolvedKelvin, row.SolvedKelvin);
                    MixedThermalRow old;
                    if (previous.TryGetValue(row.Component, out old))
                    {
                        summary.MaximumActualStepKelvin = Math.Max(summary.MaximumActualStepKelvin, Math.Abs(row.SolvedKelvin - old.SolvedKelvin));
                        if (Math.Sign(row.ResidualKelvin) * Math.Sign(old.ResidualKelvin) < 0)
                            summary.ResidualSignChanges++;
                    }
                    previous[row.Component] = row;
                    summary.NodeCount++;
                }
                summary.TotalWatts = summary.ResistorWatts + summary.DiodeWatts;
                if (summary.NodeCount != Nodes.Count || !double.IsFinite(summary.TotalWatts))
                    throw new InvalidOperationException("Mixed thermal summary requires complete finite per-node history.");
                result.Add(summary);
            }
            return result.AsReadOnly();
        }
    }
}
