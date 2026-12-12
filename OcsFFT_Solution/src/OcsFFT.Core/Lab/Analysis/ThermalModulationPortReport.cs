using System.Text;
using System.Threading;
namespace Enf.OcsFFT.Core.Lab.Solver
{
    public sealed partial class ThermalModulationReport
    {
        public string PortDiagnosticsToCsv(CancellationToken cancellation = default(CancellationToken))
        {
            var ports = HeatPorts(cancellation);
            var csv = new StringBuilder("# Thermal unit-heat ports only. Phase floor and sampled secant delay do not define a full electrical group delay or causal propagation time. Phase unwrap assumes less than pi unobserved phase change per sample.\n");
            csv.Append("# unit_heat_phase_floor_K_per_W=").Append(N(Request.UnitHeatPhaseFloorKelvinPerWatt)).AppendLine();
            csv.Append("# superposition_relative_residual=").Append(N(ports.MaximumSuperpositionRelativeResidual)).AppendLine();
            csv.AppendLine("frequency_Hz,observed,driven,Z_real_K_per_W,Z_imag_K_per_W,principal_phase_deg,unwrapped_phase_rad,secant_delay_s,begins_phase_segment");
            foreach (var row in ports.ThermalPorts)
                csv.Append(N(row.FrequencyHz)).Append(',').Append(Cell(row.Observed.Value)).Append(',').Append(Cell(row.Driven.Value)).Append(',')
                    .Append(Pair(row.KelvinPerWatt)).Append(',').Append(O(row.PrincipalPhaseDegrees)).Append(',').Append(O(row.UnwrappedPhaseRadians))
                    .Append(',').Append(O(row.SecantDelaySeconds)).Append(',').Append(row.BeginsPhaseSegment ? 1 : 0).AppendLine();
            csv.AppendLine("frequency_Hz,heat_owner,measured_V_per_W_real,measured_V_per_W_imag,baseline_measured_V");
            foreach (var row in ports.ElectricalPorts)
                csv.Append(N(row.FrequencyHz)).Append(',').Append(Cell(row.Driven.Value)).Append(',').Append(Pair(row.MeasuredVoltsPerWatt))
                    .Append(',').Append(N(row.BaselineMeasuredVolts)).AppendLine();
            csv.AppendLine("# Condition uses computed complex matrix infinity norms, not a rigorous forward-error bound. Static/high-frequency/reciprocity distances describe this matrix only; feedback may break reciprocal symmetry.");
            csv.AppendLine("frequency_Hz,matrix_inf_W_per_K,inverse_inf_K_per_W,computed_condition_inf,relative_static_distance,inertia_normalized_distance_from_identity,max_reciprocity_difference_K_per_W,relative_reciprocity_difference,global_heat_relative_closure");
            foreach (var row in FrequencyConditions(cancellation))
                csv.Append(N(row.FrequencyHz)).Append(',').Append(N(row.MatrixInfinityNormWattsPerKelvin)).Append(',')
                    .Append(N(row.InverseInfinityNormKelvinPerWatt)).Append(',').Append(N(row.ComputedConditionInfinity)).Append(',')
                    .Append(O(row.RelativeDistanceFromStaticInverse)).Append(',').Append(N(row.InertiaNormalizedDistanceFromIdentity)).Append(',')
                    .Append(N(row.MaximumReciprocityDifferenceKelvinPerWatt)).Append(',').Append(O(row.RelativeReciprocityDifference)).Append(',')
                    .Append(N(row.GlobalRelativeHeatClosure)).AppendLine();
            csv.AppendLine("# Phase reconstruction: 16 exact sinusoid projections per positive-frequency point, NOT an independently integrated nonlinear transient. Incremental heat may be negative; no DC heater offset inferred.");
            csv.AppendLine("frequency_Hz,phase_deg,owner,T_K,delta_T_K,measured_V,terminal_V,terminal_I,electrical_P_W,incremental_external_W,incremental_energy_J,stored_rate_W,incremental_theta_W,incremental_surface_W,incremental_conduction_W,incremental_sink_W,heat_residual_W,within_temperature_bounds,nonnegative_dissipation");
            for (int f = 0; f < Points.Count; f++)
            {
                if (Points[f].FrequencyHz == 0)
                    continue;
                foreach (var row in PhaseReadbacks(f, 16, cancellation))
                    csv.Append(N(Points[f].FrequencyHz)).Append(',').Append(N(row.PhaseDegrees)).Append(',').Append(Cell(row.Owner.Value)).Append(',')
                        .Append(N(row.TemperatureKelvin)).Append(',').Append(N(row.TemperatureIncrementKelvin)).Append(',').Append(N(row.MeasuredVoltage)).Append(',')
                        .Append(N(row.TerminalVoltage)).Append(',').Append(N(row.TerminalCurrent)).Append(',').Append(N(row.ElectricalPowerWatts)).Append(',')
                        .Append(N(row.IncrementalExternalHeatWatts)).Append(',').Append(N(row.StoredEnergyIncrementJoules)).Append(',').Append(N(row.StoredEnergyRateWatts)).Append(',')
                        .Append(N(row.IncrementalAmbientHeatWatts)).Append(',').Append(N(row.IncrementalSurfaceHeatWatts)).Append(',').Append(N(row.IncrementalConductedHeatWatts)).Append(',')
                        .Append(N(row.IncrementalSinkHeatWatts)).Append(',').Append(N(row.IncrementalHeatResidualWatts)).Append(',')
                        .Append(row.WithinDeclaredTemperatureBounds ? 1 : 0).Append(',').Append(row.PredictedElectricalDissipationNonnegative ? 1 : 0).AppendLine();
            }
            return csv.ToString();
        }
    }
}
