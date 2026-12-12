using System;
using System.Collections.Generic;
using System.Text;
using System.Threading;
using Enf.OcsFFT.Core.Lab.Domain;
namespace Enf.OcsFFT.Core.Lab.Solver
{
    public sealed class ThermalTrajectorySurfaceSample
    {
        public double TimeSeconds { get; internal set; }
        public ComponentInstanceId Component { get; internal set; }
        public double Kelvin { get; internal set; }
        public double RadiationWatts { get; internal set; }
        public double ConvectionWatts { get; internal set; }
        public double DerivativeWattsPerKelvin { get; internal set; }
    }
    public sealed class ThermalTrajectorySurfaceAudit
    {
        public IReadOnlyList<ThermalTrajectorySurfaceSample> Samples { get; internal set; }
        public double RadiationJoules { get; internal set; }
        public double ConvectionJoules { get; internal set; }
        public double OtherAmbientSinkJoules { get; internal set; }
        public double AmbientPartitionClosureJoules { get; internal set; }
    }
    public sealed partial class ThermalPulseEvolutionReport
    {
        private static double SurfaceFinite(double value)
        {
            if (!double.IsFinite(value))
                throw new InvalidOperationException("Thermal trajectory surface audit exceeds finite support.");
            return value;
        }
        public ThermalTrajectorySurfaceAudit AuditTrajectorySurfaces(CancellationToken cancellation = default(CancellationToken))
        {
            var boundaries = InitialEquilibrium.SurfaceBoundaries;
            var plan = new ThermalSurfacePlan(InitialEquilibrium.Nodes, boundaries);
            int count = InitialEquilibrium.Nodes.Count;
            if (Rows.Count != (Steps.Count + 1) * count)
                throw new InvalidOperationException("Trajectory surface audit requires complete accepted node history.");
            var active = new HashSet<ComponentInstanceId>();
            foreach (var boundary in boundaries)
                active.Add(boundary.Component);
            var samples = new List<ThermalTrajectorySurfaceSample>();
            double radiation = 0;
            double convection = 0;
            double other = 0;
            for (int sampleIndex = 0; sampleIndex <= Steps.Count; sampleIndex++)
            {
                cancellation.ThrowIfCancellationRequested();
                var temperatures = new double[count];
                for (int node = 0; node < count; node++)
                {
                    var row = Rows[sampleIndex * count + node];
                    if (row.Component != InitialEquilibrium.Nodes[node].Component)
                        throw new InvalidOperationException("Trajectory surface audit owner order changed.");
                    temperatures[node] = row.Kelvin;
                }
                var exchange = plan.AtTemperatures(temperatures);
                for (int node = 0; node < count; node++)
                {
                    var row = Rows[sampleIndex * count + node];
                    var surface = exchange[node];
                    if (row.SurfaceHeatWatts != surface.OutwardWatts)
                        throw new InvalidOperationException("Trajectory surface heat does not reproduce explicit boundary at actual solved temperature.");
                    if (sampleIndex > 0)
                    {
                        double h = Steps[sampleIndex - 1].StepSeconds;
                        radiation = SurfaceFinite(radiation + h * surface.RadiationWatts);
                        convection = SurfaceFinite(convection + h * surface.ConvectionWatts);
                        other = SurfaceFinite(other + h * (row.AmbientHeatWatts - surface.OutwardWatts));
                    }
                    if (!active.Contains(row.Component))
                        continue;
                    samples.Add(new ThermalTrajectorySurfaceSample
                    {
                        TimeSeconds = row.TimeSeconds, Component = row.Component, Kelvin = row.Kelvin,
                        RadiationWatts = surface.RadiationWatts, ConvectionWatts = surface.ConvectionWatts,
                        DerivativeWattsPerKelvin = surface.DerivativeWattsPerKelvin
                    });
                }
            }
            double reported = Steps[Steps.Count - 1].CumulativeAmbientHeatJoules;
            double recomputed = SurfaceFinite(radiation + convection + other);
            double closure = SurfaceFinite(Math.Abs(reported - recomputed));
            double scale = SurfaceFinite(Math.Abs(radiation) + Math.Abs(convection) + Math.Abs(other) + Math.Abs(reported));
            if (scale == 0 ? closure != 0 : closure / scale > 1e-10)
                throw new InvalidOperationException("Radiative/convective/other ambient energies do not partition trajectory ambient heat.");
            return new ThermalTrajectorySurfaceAudit
            {
                Samples = samples.AsReadOnly(), RadiationJoules = radiation, ConvectionJoules = convection,
                OtherAmbientSinkJoules = other, AmbientPartitionClosureJoules = closure
            };
        }
        public string TrajectorySurfaceToText(CancellationToken cancellation = default(CancellationToken))
        {
            var audit = AuditTrajectorySurfaces(cancellation);
            var text = new StringBuilder("\nTRAJECTORY SURFACE HEAT PARTITION\n");
            text.Append("Radiation ").Append(Number(audit.RadiationJoules)).Append(" J; convection ")
                .Append(Number(audit.ConvectionJoules)).Append(" J; other ambient sinks ")
                .Append(Number(audit.OtherAmbientSinkJoules)).Append(" J; partition residual ")
                .Append(Number(audit.AmbientPartitionClosureJoules)).AppendLine(" J");
            text.AppendLine("These use the SAME accepted-step backward-Euler endpoint quadrature as the main energy ledger, not an independent truncation-error estimate.");
            text.AppendLine("Other sinks include configured theta paths and ideal fixed-temperature sinks. Surface energies may be signed for colder-than-ambient bodies.");
            text.AppendLine("Explicit surface parameters and assumptions are in the initial-equilibrium section; full per-time mechanism split is retained in CSV.");
            return text.ToString();
        }
        public string TrajectorySurfaceToCsv(CancellationToken cancellation = default(CancellationToken))
        {
            var audit = AuditTrajectorySurfaces(cancellation);
            var csv = new StringBuilder("# Actual trajectory radiative/convective surface partition; BE endpoint quadrature, not independent accuracy validation\n");
            csv.AppendLine("radiative_J,convective_J,other_ambient_sink_J,ambient_partition_residual_J");
            csv.Append(Number(audit.RadiationJoules)).Append(',').Append(Number(audit.ConvectionJoules)).Append(',')
                .Append(Number(audit.OtherAmbientSinkJoules)).Append(',').Append(Number(audit.AmbientPartitionClosureJoules)).AppendLine();
            csv.AppendLine("time_s,component,actual_K,radiation_W,convection_W,surface_derivative_W_per_K");
            foreach (var sample in audit.Samples)
            {
                cancellation.ThrowIfCancellationRequested();
                csv.Append(Number(sample.TimeSeconds)).Append(',').Append(Cell(sample.Component.Value)).Append(',').Append(Number(sample.Kelvin))
                    .Append(',').Append(Number(sample.RadiationWatts)).Append(',').Append(Number(sample.ConvectionWatts))
                    .Append(',').Append(Number(sample.DerivativeWattsPerKelvin)).AppendLine();
            }
            csv.AppendLine("# No gray-surface parameter inferred from geometry; additional parallel boundary, avoid double-counting effective theta");
            return csv.ToString();
        }
    }
}
