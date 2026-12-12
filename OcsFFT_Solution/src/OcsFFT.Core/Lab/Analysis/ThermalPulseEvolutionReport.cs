using System;
using System.Globalization;
using System.Text;
using System.Threading;
namespace Enf.OcsFFT.Core.Lab.Solver
{
    public sealed partial class ThermalPulseEvolutionReport
    {
        private static string Number(double value)
        {
            return value.ToString("G17", CultureInfo.InvariantCulture);
        }
        private static string Cell(string value)
        {
            value = value ?? "";
            string trimmed = value.TrimStart();
            if (trimmed.Length > 0 && "=+-@".IndexOf(trimmed[0]) >= 0)
                value = "'" + value;
            return "\"" + value.Replace("\"", "\"\"") + "\"";
        }
        public string ToText(CancellationToken cancellation = default(CancellationToken))
        {
            var audit = AuditEnergyLedger();
            var text = new StringBuilder("QUASI-STATIC ELECTRICAL / NONLINEAR THERMAL PULSE EVOLUTION\n");
            text.Append("External HEAT pulse at ").Append(Pulse.Component).Append(": ").Append(Number(Pulse.Watts))
                .Append(" W on [").Append(Number(Pulse.StartSeconds)).Append(", ").Append(Number(Pulse.StopSeconds))
                .Append(") s; basis ").AppendLine(Pulse.Basis);
            text.Append("Duration ").Append(Number(Evolution.DurationSeconds)).Append(" s; accepted steps ").Append(Steps.Count)
                .Append("; rejected attempts ").Append(RejectedAttempts).Append("; evolution electrical solves ")
                .Append(EvolutionElectricalSolves).AppendLine();
            text.Append("Nominal max/min retry step ").Append(Number(Evolution.MaximumStepSeconds)).Append(" / ")
                .Append(Number(Evolution.MinimumStepSeconds)).Append(" s; per-step residual tolerance ")
                .Append(Number(IterationSettings.ResidualToleranceKelvin)).AppendLine(" K");
            text.Append("Planned whole equilibrium/evolution work estimate ").Append(Number(PlannedDenseWork)).AppendLine();
            text.Append("Analytic rectangular-pulse energy ").Append(Number(audit.ExpectedExternalJoules))
                .Append(" J; integrated external heat ").Append(Number(audit.IntegratedExternalJoules))
                .Append(" J; discrepancy ").Append(Number(audit.ExternalEnergyClosureJoules)).AppendLine(" J");
            text.Append("Maximum sampled T ").Append(Number(audit.MaximumObservedKelvin)).Append(" K; final stored energy change ")
                .Append(Number(audit.FinalStoredJoules)).Append(" J; global energy residual ")
                .Append(Number(audit.FinalGlobalResidualJoules)).AppendLine(" J");
            text.AppendLine("\nEXPLICIT HEAT CAPACITIES");
            for (int i = 0; i < InitialEquilibrium.Nodes.Count; i++)
                text.Append(InitialEquilibrium.Nodes[i].Component).Append(": ").Append(Number(CapacitiesJoulesPerKelvin[i]))
                    .AppendLine(" J/K (unused for fixed zero-theta sinks)");
            foreach (var capacity in DiodeCapacities)
                text.Append("Diode ").Append(capacity.Component).Append(" capacity basis: ").AppendLine(capacity.Basis);
            text.AppendLine("\nFINAL ACTUAL SOLVED TEMPERATURES");
            int count = InitialEquilibrium.Nodes.Count;
            for (int i = Rows.Count - count; i < Rows.Count; i++)
            {
                var row = Rows[i];
                text.Append(row.Component).Append(": ").Append(Number(row.Kelvin)).Append(" K; electrical heat ")
                    .Append(Number(row.ElectricalPowerWatts)).Append(" W; external heat ").Append(Number(row.ExternalHeatWatts))
                    .Append(" W; ambient heat ").Append(Number(row.AmbientHeatWatts)).AppendLine(" W");
            }
            text.AppendLine("\nTIMESTEP SUMMARY (all node histories are retained in CSV)");
            for (int i = 0; i < Steps.Count; i++)
            {
                cancellation.ThrowIfCancellationRequested();
                if (i >= 32 && i != Steps.Count - 1)
                    continue;
                var step = Steps[i];
                text.Append(Number(step.TimeSeconds)).Append(" s; dt ").Append(Number(step.StepSeconds)).Append(" s; DC solves ")
                    .Append(step.ElectricalSolves).Append("; actual BE residual ").Append(Number(step.MaximumTemperatureResidualKelvin))
                    .Append(" K; global energy residual ").Append(Number(step.GlobalEnergyResidualJoules)).AppendLine(" J");
            }
            if (Steps.Count > 33)
                text.AppendLine("Text lists first 32 and final step only; CSV retains all accepted steps.");
            text.AppendLine("\nPHYSICAL / NUMERICAL SCOPE");
            text.AppendLine("External pulse is heat injection in W, NOT an electrical source waveform, scene heater or diode large-signal voltage pulse.");
            text.AppendLine("Thermal backward Euler: C*(Tnew-Told)=dt*(Pelectrical(Tnew)+Pexternal-Qambient(Tnew)-Qconduction(Tnew)).");
            text.AppendLine("Every iterate solves fresh common electrical DC with all resistor TCR/diode temperature states. Electrical capacitor/inductor histories are NOT evolved.");
            text.AppendLine("This requires electrical settling much faster than thermal evolution. It is NOT the full coupled electrical/thermal transient simulator.");
            text.AppendLine("Initial state is residual-accepted mixed equilibrium with original DC drives and explicit thermal links; no diagnostic-only initial iterate is used.");
            text.AppendLine("Pulse edges are exact step boundaries. The constant heat over each interval is integrated exactly; reported endpoint heat belongs to that accepted interval.");
            text.AppendLine("Zero-theta sinks remain at ambient and remove received heat plus own/external dissipation without storing energy.");
            text.AppendLine("Step rejection/halving handles thermal iteration nonconvergence or invalid proposed temperature; physical electrical/model refusals stop the campaign.");
            text.AppendLine("Step-size changes control iteration acceptance only, NOT local truncation error. Backward-Euler numerical damping and timestep error remain.");
            text.AppendLine("Small per-step heat-equation residual is not trajectory accuracy or stability evidence. Refine maximum timestep independently before interpreting time constants.");
            text.AppendLine("Exact pulse boundaries may produce steps shorter than minimum retry step. Failed halving below that minimum refuses; no silent clipping.");
            text.AppendLine("All-or-nothing publication: budgets, cancellation, range or solve failure return no partial trajectory; rejected attempts commit neither time nor temperature.");
            text.AppendLine("Generic XTI3/Eg1.11eV, user C/theta/G and explicit surface restrictions remain; no inferred thermal geometry, calibrated response or thermal fluctuation noise.");
            cancellation.ThrowIfCancellationRequested();
            text.Append(TrajectorySurfaceToText(cancellation));
            text.AppendLine("\nINITIAL EQUILIBRIUM / ORIGINAL MODEL ASSUMPTIONS").Append(InitialEquilibrium.ToText());
            return text.ToString();
        }
        public string ToCsv(CancellationToken cancellation = default(CancellationToken))
        {
            var audit = AuditEnergyLedger();
            var csv = new StringBuilder("# Thermal backward Euler with repeated quasi-static electrical DC; NOT full electrical transient\n");
            csv.AppendLine("pulse_owner,pulse_W,start_s,stop_s,basis,duration_s,max_step_s,min_retry_step_s,solve_budget,actual_evolution_solves,rejected_attempts");
            csv.Append(Cell(Pulse.Component.Value)).Append(',').Append(Number(Pulse.Watts)).Append(',').Append(Number(Pulse.StartSeconds))
                .Append(',').Append(Number(Pulse.StopSeconds)).Append(',').Append(Cell(Pulse.Basis)).Append(',').Append(Number(Evolution.DurationSeconds))
                .Append(',').Append(Number(Evolution.MaximumStepSeconds)).Append(',').Append(Number(Evolution.MinimumStepSeconds))
                .Append(',').Append(Evolution.MaximumElectricalSolves).Append(',').Append(EvolutionElectricalSolves).Append(',').Append(RejectedAttempts).AppendLine();
            csv.AppendLine("component,C_J_per_K");
            for (int i = 0; i < InitialEquilibrium.Nodes.Count; i++)
                csv.Append(Cell(InitialEquilibrium.Nodes[i].Component.Value)).Append(',').Append(Number(CapacitiesJoulesPerKelvin[i])).AppendLine();
            csv.AppendLine("diode,C_J_per_K,capacity_basis");
            foreach (var cap in DiodeCapacities)
                csv.Append(Cell(cap.Component.Value)).Append(',').Append(Number(cap.JoulesPerKelvin)).Append(',').Append(Cell(cap.Basis)).AppendLine();
            csv.AppendLine("time_s,component,T_K,electrical_W,external_W,conducted_out_W,surface_W,ambient_total_W,step_stored_change_J,step_energy_residual_J");
            foreach (var row in Rows)
            {
                cancellation.ThrowIfCancellationRequested();
                csv.Append(Number(row.TimeSeconds)).Append(',').Append(Cell(row.Component.Value)).Append(',').Append(Number(row.Kelvin))
                    .Append(',').Append(Number(row.ElectricalPowerWatts)).Append(',').Append(Number(row.ExternalHeatWatts))
                    .Append(',').Append(Number(row.ConductedOutWatts)).Append(',').Append(Number(row.SurfaceHeatWatts)).Append(',').Append(Number(row.AmbientHeatWatts))
                    .Append(',').Append(Number(row.StoredEnergyChangeJoules)).Append(',').Append(Number(row.EnergyResidualJoules)).AppendLine();
            }
            csv.AppendLine("time_s,dt_s,DC_solves,max_BE_residual_K,max_DC_residual,cumulative_electrical_J,cumulative_external_J,cumulative_ambient_J,stored_from_initial_J,global_energy_residual_J");
            foreach (var step in Steps)
                csv.Append(Number(step.TimeSeconds)).Append(',').Append(Number(step.StepSeconds)).Append(',').Append(step.ElectricalSolves)
                    .Append(',').Append(Number(step.MaximumTemperatureResidualKelvin)).Append(',').Append(Number(step.MaximumElectricalResidual))
                    .Append(',').Append(Number(step.CumulativeElectricalHeatJoules)).Append(',').Append(Number(step.CumulativeExternalHeatJoules))
                    .Append(',').Append(Number(step.CumulativeAmbientHeatJoules)).Append(',').Append(Number(step.StoredEnergyFromInitialJoules))
                    .Append(',').Append(Number(step.GlobalEnergyResidualJoules)).AppendLine();
            csv.AppendLine("analytic_pulse_J,integrated_pulse_J,pulse_closure_J,final_stored_J,final_global_residual_J,summed_node_residual_J");
            csv.Append(Number(audit.ExpectedExternalJoules)).Append(',').Append(Number(audit.IntegratedExternalJoules)).Append(',')
                .Append(Number(audit.ExternalEnergyClosureJoules)).Append(',').Append(Number(audit.FinalStoredJoules)).Append(',')
                .Append(Number(audit.FinalGlobalResidualJoules)).Append(',').Append(Number(audit.SummedNodeResidualJoules)).AppendLine();
            csv.Append(TrajectorySurfaceToCsv(cancellation));
            csv.AppendLine("# INITIAL EQUILIBRIUM / ATTRIBUTED MODELS").Append(InitialEquilibrium.ToCsv());
            csv.AppendLine("# Step halving is NOT truncation-error control; small residual is NOT thermal trajectory accuracy certification");
            cancellation.ThrowIfCancellationRequested();
            return csv.ToString();
        }
    }
}
