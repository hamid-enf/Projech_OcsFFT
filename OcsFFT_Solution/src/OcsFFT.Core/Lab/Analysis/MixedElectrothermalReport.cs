using System;
using System.Globalization;
using System.Text;
namespace Enf.OcsFFT.Core.Lab.Solver
{
    public sealed partial class MixedElectrothermalReport
    {
        private static string Number(double value)
        {
            return value.ToString("G17", CultureInfo.InvariantCulture);
        }
        private static string Optional(double? value)
        {
            return value.HasValue ? Number(value.Value) : "not applicable";
        }
        private static string Cell(string value)
        {
            value = value ?? "";
            string trimmed = value.TrimStart();
            if (trimmed.Length > 0 && "=+-@".IndexOf(trimmed[0]) >= 0)
                value = "'" + value;
            return "\"" + value.Replace("\"", "\"\"") + "\"";
        }
        public string ToText()
        {
            var text = new StringBuilder("COMMON RESISTOR / DIODE ELECTROTHERMAL DC\n");
            text.AppendLine(EquilibriumResidualMet ? "ALL THERMAL RESIDUALS MET" : "NOT ACCEPTED AS MIXED EQUILIBRIUM");
            text.AppendLine(StopReason);
            text.Append("Electrical solves ").Append(ElectricalSolves).Append(" / ").Append(Settings.MaximumIterations)
                .Append("; maximum actual residual ").Append(Number(MaximumResidualKelvin)).AppendLine(" K");
            text.Append("Tolerance ").Append(Number(Settings.ResidualToleranceKelvin)).Append(" K; relaxation ")
                .Append(Number(Settings.Relaxation)).Append("; maximum numerical step ")
                .Append(Number(Settings.MaximumStepKelvin)).AppendLine(" K");
            text.Append("Whole-schedule dense/bias work estimate ").Append(Number(PlannedDenseWork))
                .AppendLine("; not measured wall time or a runtime performance guarantee.");
            text.AppendLine("\nEXPLICIT NODE ASSUMPTIONS");
            foreach (var node in Nodes)
            {
                text.Append(node.Kind).Append(" / ").Append(node.Component).Append(" / primitive ").Append(node.Primitive)
                    .Append(": theta ").Append(Number(node.ThetaKelvinPerWatt)).Append(" K/W; ambient ")
                    .Append(Number(node.AmbientKelvin)).Append(" K; interval ").Append(Number(node.MinimumKelvin))
                    .Append(" .. ").Append(Number(node.MaximumKelvin)).AppendLine(" K");
                text.Append("  Thermal basis: ").AppendLine(node.Basis);
                if (node.Kind == "resistor")
                    text.Append("  Original nominal R ").Append(Optional(node.NominalResistanceOhms)).Append(" ohm; TCR ")
                        .Append(Optional(node.TcrPerKelvin)).Append(" 1/K; configured capacity ")
                        .Append(Optional(node.CapacityJoulesPerKelvin)).AppendLine(" J/K (not used in static equilibrium)");
            }
            text.AppendLine("\nFINAL ELECTRICALLY SOLVED ROWS");
            if (!EquilibriumResidualMet)
                text.AppendLine("DIAGNOSTIC ONLY: these rows do not represent an accepted thermal equilibrium.");
            foreach (var row in FinalRows)
            {
                text.Append(row.Kind).Append(" / ").Append(row.Component).Append(": actual T ")
                    .Append(Number(row.SolvedKelvin)).Append(" K; target ").Append(Number(row.TargetKelvin))
                    .Append(" K; residual ").Append(Number(row.ResidualKelvin)).AppendLine(" K");
                text.Append("  V ").Append(Number(row.Voltage)).Append(" V; I ").Append(Number(row.Current))
                    .Append(" A; P ").Append(Number(row.PowerWatts)).Append(" W; actual resistor R ")
                    .Append(Optional(row.ResistanceOhms)).AppendLine(" ohm");
                text.Append("  Common electrical residual ").Append(Number(row.ElectricalResidual)).AppendLine();
            }
            text.AppendLine("\nCOMMON ITERATION SUMMARY");
            foreach (var summary in SummarizeIterations())
            {
                text.Append(summary.Iteration).Append(": total bound-node power ").Append(Number(summary.TotalWatts))
                    .Append(" W (resistors ").Append(Number(summary.ResistorWatts)).Append("; diodes ")
                    .Append(Number(summary.DiodeWatts)).Append("); max residual ").Append(Number(summary.MaximumResidualKelvin))
                    .Append(" K at ").Append(summary.WorstResidualComponent).AppendLine();
                text.Append("  Peak actual T ").Append(Number(summary.MaximumSolvedKelvin)).Append(" K; largest actual step ")
                    .Append(Number(summary.MaximumActualStepKelvin)).Append(" K; residual sign changes ")
                    .Append(summary.ResidualSignChanges).AppendLine();
            }
            text.AppendLine("\nFINAL HEAT FLOW ACCOUNTING (derived from the same static residual, NOT an independent validation)");
            foreach (var balance in FinalHeatBalances())
                text.Append(balance.Component).Append(": dissipated ").Append(Number(balance.DissipatedWatts))
                    .Append(" W; to ambient ").Append(Number(balance.HeatToAmbientWatts)).Append(" W; imbalance ")
                    .Append(Number(balance.UnbalancedWatts)).Append(" W; conducted outward ").Append(Number(balance.ConductedOutWatts)).Append(" W; signed relative imbalance ")
                    .Append(Optional(balance.RelativeImbalance)).Append(balance.IdealIsothermalSink ? "; ideal zero-theta heat sink" : "").AppendLine();
            text.AppendLine("\nPHYSICAL AND NUMERICAL QUALIFICATIONS");
            text.AppendLine("Every iteration applies ALL resistor temperatures/TCRs and ALL diode temperatures before ONE common electrical bias solve.");
            text.AppendLine("Electrical coupling and explicitly specified thermal links are included. Unspecified heat paths are absent; each lump also sinks heat to its fixed ambient.");
            text.AppendLine("Resistor power is actual V*I at its temperature-adjusted primary resistance. Other unbound resistor primitives remain at ambient.");
            text.AppendLine("Diode power is full terminal V*I including internal Rs in the SAME uniform package/junction lump. Rs itself is held fixed.");
            text.AppendLine("Diode Is temperature law is GENERIC XTI=3 and Eg=1.11 eV, retaining original reference temperature. No manufacturer calibration or temperature-dependent bandgap claim.");
            text.AppendLine("Resistor theta/limits/TCR come from configured attributed models; diode theta/limits/basis are explicit user inputs. Estimated coefficients remain estimates.");
            text.AppendLine("Resistance is updated from the original nominal/TCR reference, never multiplied cumulatively at successive temperatures.");
            text.AppendLine("Nonlinear material storage derivatives use the same common accepted DC operating point. This is not nonlinear transient analysis.");
            text.AppendLine("Thermal residual is target minus ACTUALLY SOLVED temperature. Small relaxed updates do not establish convergence, and unsolved targets are never reported as solved bias.");
            text.AppendLine("Iteration exhaustion retains diagnostics only. Out-of-range, nonfinite, invalid diode region and indistinct updates refuse without partial publication.");
            text.AppendLine("Residual acceptance proves neither uniqueness nor dynamic stability. Failure/refusal does not prove physical runaway. No spectral eigenvalue or stability certificate is issued.");
            text.AppendLine("Relaxation and step limiting are numerical devices, not thermal time constants. Configured resistor heat capacity is not used in static equilibrium.");
            text.AppendLine("No inferred package coupling, spatial heat transport, transient thermal capacity, thermal fluctuation noise, avalanche or charge-recovery model; surfaces are explicit only.");
            text.AppendLine("No scene/project temperature or component model mutation. Result is not automatically substituted into AC/noise/transient analyses.");
            text.Append(ConductionToText());
            text.Append(SurfaceToText());
            return text.ToString();
        }
        public string ToCsv()
        {
            var csv = new StringBuilder("# Common resistor/diode electrothermal DC; thermal lumps coupled electrically and by explicit constant-G links\n");
            csv.AppendLine("residual_met,stop_reason,electrical_solves,maximum_solves,maximum_actual_residual_K,tolerance_K,relaxation,maximum_step_K,planned_dense_work");
            csv.Append(EquilibriumResidualMet ? "true" : "false").Append(',').Append(Cell(StopReason)).Append(',')
                .Append(ElectricalSolves).Append(',').Append(Settings.MaximumIterations).Append(',').Append(Number(MaximumResidualKelvin))
                .Append(',').Append(Number(Settings.ResidualToleranceKelvin)).Append(',').Append(Number(Settings.Relaxation))
                .Append(',').Append(Number(Settings.MaximumStepKelvin)).Append(',').Append(Number(PlannedDenseWork)).AppendLine();
            csv.AppendLine("kind,component,primitive,theta_K_per_W,ambient_K,minimum_K,maximum_K,thermal_basis,nominal_R_ohm,TCR_per_K,capacity_J_per_K_static_unused");
            foreach (var node in Nodes)
                csv.Append(Cell(node.Kind)).Append(',').Append(Cell(node.Component.Value)).Append(',').Append(Cell(node.Primitive.Value))
                    .Append(',').Append(Number(node.ThetaKelvinPerWatt)).Append(',').Append(Number(node.AmbientKelvin))
                    .Append(',').Append(Number(node.MinimumKelvin)).Append(',').Append(Number(node.MaximumKelvin)).Append(',').Append(Cell(node.Basis)).Append(',').Append(Optional(node.NominalResistanceOhms))
                    .Append(',').Append(Optional(node.TcrPerKelvin)).Append(',').Append(Optional(node.CapacityJoulesPerKelvin)).AppendLine();
            csv.AppendLine("iteration,kind,component,primitive,solved_K,target_K,target_minus_solved_K,V,A,W,conducted_out_W,surface_out_W,actual_R_ohm,electrical_residual");
            foreach (var row in History)
                csv.Append(row.Iteration).Append(',').Append(Cell(row.Kind)).Append(',').Append(Cell(row.Component.Value)).Append(',')
                    .Append(Cell(row.Primitive.Value)).Append(',').Append(Number(row.SolvedKelvin)).Append(',').Append(Number(row.TargetKelvin))
                    .Append(',').Append(Number(row.ResidualKelvin)).Append(',').Append(Number(row.Voltage)).Append(',').Append(Number(row.Current))
                    .Append(',').Append(Number(row.PowerWatts)).Append(',').Append(Number(row.ConductedOutWatts)).Append(',').Append(Number(row.SurfaceOutWatts)).Append(',').Append(Optional(row.ResistanceOhms)).Append(',').Append(Number(row.ElectricalResidual)).AppendLine();
            csv.AppendLine("iteration,nodes,resistor_W,diode_W,total_bound_node_W,max_residual_K,worst_component,max_solved_K,max_actual_step_K,residual_sign_changes");
            foreach (var summary in SummarizeIterations())
                csv.Append(summary.Iteration).Append(',').Append(summary.NodeCount).Append(',').Append(Number(summary.ResistorWatts))
                    .Append(',').Append(Number(summary.DiodeWatts)).Append(',').Append(Number(summary.TotalWatts))
                    .Append(',').Append(Number(summary.MaximumResidualKelvin)).Append(',').Append(Cell(summary.WorstResidualComponent.Value))
                    .Append(',').Append(Number(summary.MaximumSolvedKelvin)).Append(',').Append(Number(summary.MaximumActualStepKelvin))
                    .Append(',').Append(summary.ResidualSignChanges).AppendLine();
            csv.AppendLine("kind,component,dissipated_W,heat_to_ambient_W,unbalanced_W,conducted_out_W,surface_out_W,signed_relative_imbalance,ideal_isothermal_sink");
            foreach (var balance in FinalHeatBalances())
                csv.Append(Cell(balance.Kind)).Append(',').Append(Cell(balance.Component.Value)).Append(',')
                    .Append(Number(balance.DissipatedWatts)).Append(',').Append(Number(balance.HeatToAmbientWatts)).Append(',')
                    .Append(Number(balance.UnbalancedWatts)).Append(',').Append(Number(balance.ConductedOutWatts)).Append(',').Append(Number(balance.SurfaceOutWatts)).Append(',').Append(Optional(balance.RelativeImbalance))
                    .Append(',').Append(balance.IdealIsothermalSink ? "true" : "false").AppendLine();
            csv.AppendLine("# Final rows are last actual solved iterate; if residual_met=false they are NOT accepted equilibrium");
            csv.AppendLine("# No dynamic stability proof; thermal links are explicit, generic diode temperature law, attributed resistor models");
            csv.Append(ConductionToCsv());
            csv.Append(SurfaceToCsv());
            return csv.ToString();
        }
    }
}
