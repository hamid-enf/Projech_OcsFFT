using System;
using System.Globalization;
using System.Text;
namespace Enf.OcsFFT.Core.Lab.Solver
{
    public sealed partial class DiodeThermalEquilibriumReport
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
        public string ToText()
        {
            var text = new StringBuilder("DIODE-ONLY LUMPED ELECTROTHERMAL DC\n");
            text.AppendLine(EquilibriumResidualMet ? "THERMAL RESIDUAL MET" : "NOT ACCEPTED AS EQUILIBRIUM");
            text.AppendLine(StopReason);
            text.Append("Ambient ").Append(Number(AmbientKelvin)).Append(" K; common electrical solves ")
                .Append(ElectricalSolves).AppendLine();
            text.Append("Requested maximum solves ").Append(Settings.MaximumIterations).Append("; whole-schedule work estimate ")
                .Append(Number(PlannedDenseWork)).AppendLine(" (not measured execution time)");
            text.Append("Thermal tolerance ").Append(Number(Settings.ResidualToleranceKelvin)).Append(" K; relaxation ")
                .Append(Number(Settings.Relaxation)).Append("; maximum update ").Append(Number(Settings.MaximumStepKelvin)).AppendLine(" K");
            text.AppendLine("\nEXPLICIT THERMAL ASSUMPTIONS");
            foreach (var spec in Specifications)
                text.Append(spec.Component).Append(": theta ").Append(Number(spec.KelvinPerWatt)).Append(" K/W; valid T ")
                    .Append(Number(spec.MinimumKelvin)).Append(" .. ").Append(Number(spec.MaximumKelvin))
                    .Append(" K; basis: ").AppendLine(spec.Basis);
            text.AppendLine("\nLAST ELECTRICALLY SOLVED ROWS");
            text.AppendLine(EquilibriumResidualMet
                ? "Rows satisfy requested thermal residual at their actual solved temperatures."
                : "Diagnostic iterates only: DO NOT use these rows as an equilibrium solution.");
            foreach (var row in FinalRows)
            {
                text.Append(row.Component).Append(": solved T ").Append(Number(row.SolvedKelvin)).Append(" K; target ")
                    .Append(Number(row.TargetKelvin)).Append(" K; residual ").Append(Number(row.TemperatureResidualKelvin)).AppendLine(" K");
                text.Append("  Terminal V ").Append(Number(row.TerminalVoltage)).Append(" V; I ").Append(Number(row.TerminalCurrent))
                    .Append(" A; conductance ").Append(Number(row.TerminalConductance)).Append(" S; total diode dissipation ")
                    .Append(Number(row.DissipatedWatts)).AppendLine(" W");
                text.Append("  Accepted electrical residual ").Append(Number(row.ElectricalResidual)).AppendLine();
            }
            text.AppendLine("\nITERATION SUMMARY (full diode rows retained in CSV)");
            for (int iteration = 0; iteration < ElectricalSolves; iteration++)
            {
                double maximum = 0;
                double totalPower = 0;
                foreach (var row in History)
                    if (row.Iteration == iteration)
                    {
                        maximum = Math.Max(maximum, Math.Abs(row.TemperatureResidualKelvin));
                        totalPower += row.DissipatedWatts;
                    }
                text.Append(iteration).Append(": max |Ttarget-Tsolved| ").Append(Number(maximum)).Append(" K; sum diode power ")
                    .Append(Number(totalPower)).AppendLine(" W");
            }
            text.AppendLine("\nOBSERVED ITERATION PATH (numerical diagnostics, NOT thermal stability)");
            foreach (var diagnostic in SummarizeIterationPath())
                text.Append(diagnostic.Component).Append(": peak sampled T ").Append(Number(diagnostic.MaximumObservedKelvin))
                    .Append(" K; maximum actual step ").Append(Number(diagnostic.MaximumActualTemperatureStepKelvin))
                    .Append(" K; residual sign changes ").Append(diagnostic.ResidualSignChanges)
                    .Append("; residual growth steps ").Append(diagnostic.ResidualGrowthSteps)
                    .Append("; ambient-to-last delta I ").Append(Number(diagnostic.CurrentChangeAmperes))
                    .Append(" A; delta V ").Append(Number(diagnostic.VoltageChangeVolts)).AppendLine(" V");
            text.AppendLine("\nPHYSICS AND NUMERICAL LIMITS");
            text.AppendLine("Each diode is one uniform thermal lump to fixed ambient: Ttarget=Tambient+theta*(Vterminal*Iterminal).");
            text.AppendLine("Terminal V*I includes internal series-R heating in that SAME lump. Junction/package separation and mutual thermal coupling are not modeled.");
            text.AppendLine("All diodes share the electrical circuit, so their bias interactions are re-solved together at every thermal iterate.");
            text.AppendLine("Initial diode temperature is ambient, not the previous configured model temperature. Is reference temperature and all original electrical coefficients are retained.");
            text.AppendLine("Temperature scaling uses existing GENERIC law XTI=3 and bandgap=1.11 eV; no manufacturer calibration is implied. Idealities and Rs are held at configured values.");
            text.AppendLine("Temperature limits and theta provenance are user-supplied assumptions, not automatically validated datasheet evidence.");
            text.AppendLine("External resistors stay at ambient electrical settings; configured resistor thermal feedback refuses instead of being silently ignored.");
            text.AppendLine("Step limiting and relaxation are numerical iteration devices, NOT a thermal time constant, heat capacity or elapsed simulation time.");
            text.AppendLine("Stopping uses the actual unrelaxed thermal residual, NOT the small relaxed update. The final reported bias corresponds to the final solved temperature, never an unsolved target.");
            text.AppendLine("A small residual alone proves neither uniqueness nor dynamic thermal stability. Nonconvergence/validity refusal is NOT proof of physical runaway.");
            text.AppendLine("No transient heating, radiative/convection model, spatial gradient, package coupling, resistor self-heating, charge recovery, breakdown, quantum/noise or calibrated accuracy claim.");
            text.AppendLine("Diode reverse validity and numerical vcrit continuation refuse. Original circuit source/probe/model restrictions remain in force.");
            text.AppendLine("No scene, original diode instance, part values or configured temperature is changed; analysis results are not committed back to the project.");
            return text.ToString();
        }
        public string ToCsv()
        {
            var csv = new StringBuilder("# Diode-only lumped electrothermal DC; generic XTI=3, Eg=1.11eV; NO manufacturer calibration\n");
            csv.AppendLine("equilibrium_residual_met,stop_reason,ambient_K,electrical_solves,maximum_solves,relaxation,maximum_step_K,residual_tolerance_K,planned_dense_work");
            csv.Append(EquilibriumResidualMet ? "true" : "false").Append(',').Append(Cell(StopReason)).Append(',')
                .Append(Number(AmbientKelvin)).Append(',').Append(ElectricalSolves).Append(',').Append(Settings.MaximumIterations)
                .Append(',').Append(Number(Settings.Relaxation)).Append(',').Append(Number(Settings.MaximumStepKelvin))
                .Append(',').Append(Number(Settings.ResidualToleranceKelvin)).Append(',').Append(Number(PlannedDenseWork)).AppendLine();
            csv.AppendLine("diode,theta_K_per_W,minimum_K,maximum_K,explicit_thermal_basis");
            foreach (var spec in Specifications)
                csv.Append(Cell(spec.Component.Value)).Append(',').Append(Number(spec.KelvinPerWatt)).Append(',')
                    .Append(Number(spec.MinimumKelvin)).Append(',').Append(Number(spec.MaximumKelvin)).Append(',').Append(Cell(spec.Basis)).AppendLine();
            csv.AppendLine("# Every history row is an actual common electrical solve, not an interpolated temperature target");
            csv.AppendLine("iteration,diode,solved_K,target_K,target_minus_solved_K,terminal_V,terminal_A,terminal_g_S,dissipation_W,electrical_residual");
            foreach (var row in History)
                csv.Append(row.Iteration).Append(',').Append(Cell(row.Component.Value)).Append(',')
                    .Append(Number(row.SolvedKelvin)).Append(',').Append(Number(row.TargetKelvin)).Append(',')
                    .Append(Number(row.TemperatureResidualKelvin)).Append(',').Append(Number(row.TerminalVoltage)).Append(',')
                    .Append(Number(row.TerminalCurrent)).Append(',').Append(Number(row.TerminalConductance)).Append(',')
                    .Append(Number(row.DissipatedWatts)).Append(',').Append(Number(row.ElectricalResidual)).AppendLine();
            csv.AppendLine("diode,observations,max_observed_K,max_abs_residual_K,max_actual_step_K,residual_sign_changes,residual_growth_steps,initial_W,final_W,delta_I_A,delta_V");
            foreach (var diagnostic in SummarizeIterationPath())
                csv.Append(Cell(diagnostic.Component.Value)).Append(',').Append(diagnostic.Observations).Append(',')
                    .Append(Number(diagnostic.MaximumObservedKelvin)).Append(',').Append(Number(diagnostic.MaximumAbsoluteResidualKelvin)).Append(',')
                    .Append(Number(diagnostic.MaximumActualTemperatureStepKelvin)).Append(',').Append(diagnostic.ResidualSignChanges).Append(',')
                    .Append(diagnostic.ResidualGrowthSteps).Append(',').Append(Number(diagnostic.InitialWatts)).Append(',')
                    .Append(Number(diagnostic.FinalWatts)).Append(',').Append(Number(diagnostic.CurrentChangeAmperes)).Append(',')
                    .Append(Number(diagnostic.VoltageChangeVolts)).AppendLine();
            csv.AppendLine("# Not accepted as equilibrium unless equilibrium_residual_met=true; residual does not establish dynamic stability");
            csv.AppendLine("# Theta may be a user assumption; no thermal coupling, transient heat capacity, resistor feedback or calibrated accuracy claim");
            return csv.ToString();
        }
    }
}
