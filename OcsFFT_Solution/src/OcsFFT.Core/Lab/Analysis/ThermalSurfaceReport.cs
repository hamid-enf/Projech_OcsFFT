using System;
using System.Collections.Generic;
using System.Text;
using Enf.OcsFFT.Core.Lab.Domain;
namespace Enf.OcsFFT.Core.Lab.Solver
{
    public sealed class ThermalSurfaceAudit
    {
        public ComponentInstanceId Component { get; internal set; }
        public int Observations { get; internal set; }
        public double FinalRadiationWatts { get; internal set; }
        public double FinalConvectionWatts { get; internal set; }
        public double FinalSurfaceWatts { get; internal set; }
        public double FinalDerivativeWattsPerKelvin { get; internal set; }
        public double MaximumAbsoluteSurfaceWatts { get; internal set; }
        public double MaximumEntropyProductionWattsPerKelvin { get; internal set; }
    }
    public sealed partial class MixedElectrothermalReport
    {
        public IReadOnlyList<ThermalSurfaceAudit> AuditSurfaces()
        {
            var plan = new ThermalSurfacePlan(Nodes, SurfaceBoundaries);
            var samples = plan.EvaluateHistory(History, ElectricalSolves);
            var result = new List<ThermalSurfaceAudit>();
            var index = new Dictionary<ComponentInstanceId, int>();
            for (int i = 0; i < Nodes.Count; i++)
                index.Add(Nodes[i].Component, i);
            foreach (var boundary in SurfaceBoundaries)
            {
                int node = index[boundary.Component];
                var audit = new ThermalSurfaceAudit { Component = boundary.Component };
                for (int iteration = 0; iteration < samples.Count; iteration++)
                {
                    var sample = samples[iteration][node];
                    var row = History[iteration * Nodes.Count + node];
                    if (row.SurfaceOutWatts != sample.OutwardWatts)
                        throw new InvalidOperationException("Surface history does not reproduce explicit radiative/convective boundary.");
                    double entropy = sample.OutwardWatts * ((sample.Kelvin - sample.AmbientKelvin) / sample.Kelvin / sample.AmbientKelvin);
                    if (!double.IsFinite(entropy) || entropy < 0)
                        throw new InvalidOperationException("Passive surface heat exchange has invalid entropy production.");
                    audit.MaximumAbsoluteSurfaceWatts = Math.Max(audit.MaximumAbsoluteSurfaceWatts, Math.Abs(sample.OutwardWatts));
                    audit.MaximumEntropyProductionWattsPerKelvin = Math.Max(audit.MaximumEntropyProductionWattsPerKelvin, entropy);
                    audit.FinalRadiationWatts = sample.RadiationWatts;
                    audit.FinalConvectionWatts = sample.ConvectionWatts;
                    audit.FinalSurfaceWatts = sample.OutwardWatts;
                    audit.FinalDerivativeWattsPerKelvin = sample.DerivativeWattsPerKelvin;
                    audit.Observations++;
                }
                result.Add(audit);
            }
            for (int iteration = 0; iteration < ElectricalSolves; iteration++)
                for (int node = 0; node < Nodes.Count; node++)
                    if (samples[iteration][node].OutwardWatts != History[iteration * Nodes.Count + node].SurfaceOutWatts)
                        throw new InvalidOperationException("Unmodeled surface heat must be exactly zero; no hidden boundary.");
            return result.AsReadOnly();
        }
        public string SurfaceToText()
        {
            var text = new StringBuilder("\nEXPLICIT SURFACE RADIATION / CONVECTION\n");
            text.Append("Explicit surface owners: ").Append(SurfaceBoundaries.Count).AppendLine();
            foreach (var boundary in SurfaceBoundaries)
            {
                text.Append(boundary.Component).Append(": area ").Append(Number(boundary.AreaSquareMetres)).Append(" m^2; emissivity ")
                    .Append(Number(boundary.Emissivity)).Append("; constant convection h ")
                    .Append(Number(boundary.ConvectionWattsPerSquareMetreKelvin)).AppendLine(" W/(m^2 K)");
                text.Append("  Basis: ").AppendLine(boundary.Basis);
            }
            foreach (var audit in AuditSurfaces())
            {
                text.Append(audit.Component).Append(": final radiative/convective ").Append(Number(audit.FinalRadiationWatts))
                    .Append(" / ").Append(Number(audit.FinalConvectionWatts)).Append(" W; total ")
                    .Append(Number(audit.FinalSurfaceWatts)).Append(" W; local outward derivative ")
                    .Append(Number(audit.FinalDerivativeWattsPerKelvin)).AppendLine(" W/K");
                text.Append("  Observations ").Append(audit.Observations).Append("; max |surface heat| ")
                    .Append(Number(audit.MaximumAbsoluteSurfaceWatts)).Append(" W; max exchange entropy production ")
                    .Append(Number(audit.MaximumEntropyProductionWattsPerKelvin)).AppendLine(" W/K");
            }
            text.AppendLine("Qrad=epsilon*sigma*A*(T^4-Tambient^4), evaluated in factored cancellation-safe form; Qconv=h*A*(T-Tambient).");
            text.Append("sigma=").Append(Number(ThermalSurfaceBoundary.StefanBoltzmannWattsPerSquareMetreKelvin4)).AppendLine(" W/(m^2 K^4).");
            text.AppendLine("Each surface sees the node's fixed ambient as a large isothermal diffuse enclosure with unit view factor; constant gray emissivity. Not mutual surface radiosity.");
            text.AppendLine("Convection h is user-specified constant, NOT derived from airflow, orientation, fluid properties or package dimensions.");
            text.AppendLine("Surface losses are ADDITIONAL parallel paths to configured theta. If theta already represents radiation/convection, adding them double-counts heat loss; user must justify separation.");
            text.AppendLine("No surface area, emissivity or convection coefficient is inferred from rendered geometry. Unknown coefficients must remain explicit assumptions.");
            text.AppendLine("Signed negative heat denotes heat entering a colder-than-ambient body. Passive derivative is nonnegative; empty boundary list contributes exactly zero.");
            text.AppendLine("Actual surface heat enters mixed residual/energy accounting. Analytic dQsurface/dT enters local dynamic cooling and numerical iteration diagonals.");
            text.AppendLine("Ambient heat ledgers include BOTH theta and surface paths. Inter-part conduction remains separate and conservative.");
            text.AppendLine("Surface entropy sign and algebraic closure are model consistency checks, NOT calibrated heat-transfer accuracy or stability proofs.");
            text.AppendLine("No spectral emissivity, temperature-dependent emissivity/h, near-field radiation, view-factor geometry, forced/natural convection correlation or fluid dynamics.");
            return text.ToString();
        }
        public string SurfaceToCsv()
        {
            var csv = new StringBuilder("# Explicit added parallel surface losses; large fixed-ambient enclosure, unit view factor, constant gray emissivity and h\n");
            csv.AppendLine("component,area_m2,emissivity,h_W_per_m2K,basis");
            foreach (var boundary in SurfaceBoundaries)
                csv.Append(Cell(boundary.Component.Value)).Append(',').Append(Number(boundary.AreaSquareMetres)).Append(',')
                    .Append(Number(boundary.Emissivity)).Append(',').Append(Number(boundary.ConvectionWattsPerSquareMetreKelvin)).Append(',')
                    .Append(Cell(boundary.Basis)).AppendLine();
            var plan = new ThermalSurfacePlan(Nodes, SurfaceBoundaries);
            var samples = plan.EvaluateHistory(History, ElectricalSolves);
            var active = new HashSet<ComponentInstanceId>();
            foreach (var boundary in SurfaceBoundaries)
                active.Add(boundary.Component);
            csv.AppendLine("iteration,component,actual_K,ambient_K,radiation_W,convection_W,surface_total_W,surface_derivative_W_per_K");
            for (int iteration = 0; iteration < samples.Count; iteration++)
                foreach (var sample in samples[iteration])
                    if (active.Contains(sample.Component))
                        csv.Append(iteration).Append(',').Append(Cell(sample.Component.Value)).Append(',').Append(Number(sample.Kelvin))
                            .Append(',').Append(Number(sample.AmbientKelvin)).Append(',').Append(Number(sample.RadiationWatts))
                            .Append(',').Append(Number(sample.ConvectionWatts)).Append(',').Append(Number(sample.OutwardWatts))
                            .Append(',').Append(Number(sample.DerivativeWattsPerKelvin)).AppendLine();
            csv.AppendLine("component,observations,final_radiation_W,final_convection_W,final_surface_W,final_surface_derivative_W_per_K,max_abs_surface_W,max_entropy_production_W_per_K");
            foreach (var audit in AuditSurfaces())
                csv.Append(Cell(audit.Component.Value)).Append(',').Append(audit.Observations).Append(',')
                    .Append(Number(audit.FinalRadiationWatts)).Append(',').Append(Number(audit.FinalConvectionWatts)).Append(',')
                    .Append(Number(audit.FinalSurfaceWatts)).Append(',').Append(Number(audit.FinalDerivativeWattsPerKelvin)).Append(',')
                    .Append(Number(audit.MaximumAbsoluteSurfaceWatts)).Append(',').Append(Number(audit.MaximumEntropyProductionWattsPerKelvin)).AppendLine();
            csv.AppendLine("# Explicit added paths only; prevent double-counting effective theta; no inferred geometry/calibration or fluid-dynamic model");
            return csv.ToString();
        }
    }
}
