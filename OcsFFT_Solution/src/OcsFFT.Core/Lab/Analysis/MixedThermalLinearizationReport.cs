using System;
using System.Globalization;
using System.Text;
using System.Threading;
namespace Enf.OcsFFT.Core.Lab.Solver
{
    public sealed partial class MixedThermalLinearizationReport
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
            var text = new StringBuilder("LOCAL ELECTROTHERMAL DYNAMIC LINEARIZATION\n");
            text.AppendLine(Classification);
            text.AppendLine("Classification describes the COMPUTED local matrix only; finite differences and assumed model coefficients do not prove real-device stability.");
            text.Append("Dynamic states ").Append(States.Count).Append("; fixed-temperature sinks ").Append(FixedTemperatureOwners.Count)
                .Append("; actual additional electrical solves ").Append(Trials.Count).AppendLine();
            text.Append("h/h2 derivative agreement met: ").Append(DerivativeAgreementMet ? "yes" : "NO")
                .Append("; max absolute disagreement ").Append(Number(MaximumDerivativeDisagreement)).AppendLine(" W/K");
            text.AppendLine("Agreement rule per matrix entry: |dP_h-dP_h2| <=1e-9 W/K +0.01*max(|dP_h|,|dP_h2|). This is an audit heuristic, not an error bound.");
            text.Append("Matrix trace ").Append(Number(TracePerSecond)).Append(" 1/s; whole-schedule work estimate ")
                .Append(Number(PlannedDenseWork)).AppendLine();
            text.AppendLine("\nSTATE / CAPACITY / PERTURBATION LEDGER");
            foreach (var state in States)
            {
                cancellation.ThrowIfCancellationRequested();
                text.Append(state.Component).Append(": equilibrium T ").Append(Number(state.TemperatureKelvin))
                    .Append(" K; C ").Append(Number(state.CapacityJoulesPerKelvin)).Append(" J/K; basis ")
                    .AppendLine(state.CapacityBasis);
                text.Append("  Difference scheme ").Append(state.DifferenceScheme).Append("; h ")
                    .Append(Number(state.PerturbationKelvin)).Append(" K; Gershgorin real interval [")
                    .Append(Number(state.GershgorinLowerPerSecond)).Append(", ")
                    .Append(Number(state.GershgorinUpperPerSecond)).AppendLine("] 1/s");
            }
            foreach (var owner in FixedTemperatureOwners)
                text.Append("Fixed ambient sink, no dynamic state: ").Append(owner).AppendLine();
            text.AppendLine("\nPOWER FEEDBACK / DYNAMIC MATRIX");
            for (int row = 0; row < States.Count; row++)
                for (int col = 0; col < States.Count; col++)
                {
                    cancellation.ThrowIfCancellationRequested();
                    text.Append(States[row].Component).Append(" <- ").Append(States[col].Component)
                        .Append(": dP/dT ").Append(Number(PowerJacobianWattsPerKelvin[row, col]))
                        .Append(" W/K; A ").Append(Number(DynamicMatrixPerSecond[row, col])).AppendLine(" 1/s");
                }
            text.AppendLine("\nINCREMENTAL STATIC HEAT SUSCEPTIBILITY");
            text.AppendLine(StaticSusceptibility.Qualification);
            text.Append("Inverse equation residual ").Append(Number(StaticSusceptibility.MaximumRelativeResidual)).AppendLine();
            if (StaticSusceptibility.KelvinPerWatt != null)
                for (int row = 0; row < States.Count; row++)
                    for (int col = 0; col < States.Count; col++)
                        text.Append(States[row].Component).Append(" <- external watts at ").Append(States[col].Component)
                            .Append(": ").Append(Number(StaticSusceptibility.KelvinPerWatt[row, col])).AppendLine(" K/W");
            text.AppendLine("\nINTERPRETATION");
            text.AppendLine("For finite-theta nodes: C*d(deltaT)/dt=[dP/dT-diag(1/theta)-Lconduction-diag(dQsurface/dT)]*deltaT. Capacity divides each matrix ROW.");
            text.AppendLine("Zero-theta sinks are held at fixed ambient and removed as dynamic coordinates; their incident conduction remains on the active node diagonals.");
            text.AppendLine("All electrical bias interactions are recomputed for every temperature perturbation, including TCR and generic diode Is(T), while all other temperatures stay fixed.");
            text.AppendLine("This is a quasi-static electrical approximation: electrical modes are assumed fast relative to thermal modes. No coupled electrical/thermal transient eigenproblem is solved.");
            text.AppendLine("Central differences are used where both declared temperature margins allow h; otherwise an explicitly reported one-sided in-range difference is used.");
            text.AppendLine("Near validity boundaries, a one-sided derivative is not a two-sided physical neighborhood. No conclusion outside declared validity follows.");
            text.AppendLine("Strictly negative Gershgorin upper bounds below -1e-9 1/s are a SUFFICIENT decay condition for the computed matrix; failure of that test alone is NOT instability.");
            text.AppendLine("Positive trace above 1e-9 1/s implies at least one positive-real-part eigenvalue of that computed matrix. Otherwise the result is inconclusive, not silently stable.");
            text.AppendLine("Any h/h2 disagreement suppresses classification. Even agreement is not a derivative-accuracy certificate or an eigenvalue error bound.");
            text.AppendLine("No numerical eigenvalue solver, decay-time fitting, response waveform, global basin, nonlinear runaway or manufacturer-stability certificate is claimed.");
            text.AppendLine("Original generic XTI3/Eg1.11eV and attributed theta/TCR/G/C assumptions remain. Spatial heat transport and temperature-dependent links are absent; explicit gray-surface losses are included.");
            text.AppendLine("No project/model/scene state is changed. Failure, invalid perturbation or cancellation publishes no partial local-dynamics report.");
            cancellation.ThrowIfCancellationRequested();
            text.AppendLine("\nACCEPTED EQUILIBRIUM AND ORIGINAL THERMAL ASSUMPTIONS");
            text.Append(Equilibrium.ToText());
            cancellation.ThrowIfCancellationRequested();
            return text.ToString();
        }
        public string ToCsv(CancellationToken cancellation = default(CancellationToken))
        {
            var csv = new StringBuilder("# Local quasi-static electrothermal dynamic linearization; NOT a real-device stability certificate\n");
            csv.AppendLine("classification,derivative_agreement_met,max_derivative_disagreement_W_per_K,trace_per_s,additional_electrical_solves,planned_dense_work");
            csv.Append(Cell(Classification)).Append(',').Append(DerivativeAgreementMet ? "true" : "false").Append(',')
                .Append(Number(MaximumDerivativeDisagreement)).Append(',').Append(Number(TracePerSecond)).Append(',')
                .Append(Trials.Count).Append(',').Append(Number(PlannedDenseWork)).AppendLine();
            csv.AppendLine("component,equilibrium_K,C_J_per_K,capacity_basis,scheme,h_K,Gershgorin_lower_per_s,Gershgorin_upper_per_s");
            foreach (var state in States)
                csv.Append(Cell(state.Component.Value)).Append(',').Append(Number(state.TemperatureKelvin)).Append(',')
                    .Append(Number(state.CapacityJoulesPerKelvin)).Append(',').Append(Cell(state.CapacityBasis)).Append(',')
                    .Append(Cell(state.DifferenceScheme)).Append(',').Append(Number(state.PerturbationKelvin)).Append(',')
                    .Append(Number(state.GershgorinLowerPerSecond)).Append(',').Append(Number(state.GershgorinUpperPerSecond)).AppendLine();
            csv.AppendLine("fixed_temperature_sink");
            foreach (var owner in FixedTemperatureOwners)
                csv.Append(Cell(owner.Value)).AppendLine();
            csv.AppendLine("row_owner,column_owner,dP_dT_W_per_K,A_per_s");
            for (int row = 0; row < States.Count; row++)
                for (int col = 0; col < States.Count; col++)
                {
                    cancellation.ThrowIfCancellationRequested();
                    csv.Append(Cell(States[row].Component.Value)).Append(',').Append(Cell(States[col].Component.Value)).Append(',')
                        .Append(Number(PowerJacobianWattsPerKelvin[row, col])).Append(',').Append(Number(DynamicMatrixPerSecond[row, col])).AppendLine();
                }
            csv.AppendLine("trial,column_0based_minus1_baseline,offset_K,electrical_residual,observed_node_owner,power_W");
            for (int trial = 0; trial < Trials.Count; trial++)
            {
                cancellation.ThrowIfCancellationRequested();
                var entry = Trials[trial];
                for (int node = 0; node < Equilibrium.Nodes.Count; node++)
                    csv.Append(trial).Append(',').Append(entry.Column).Append(',').Append(Number(entry.OffsetKelvin)).Append(',')
                        .Append(Number(entry.ElectricalResidual)).Append(',').Append(Cell(Equilibrium.Nodes[node].Component.Value))
                        .Append(',').Append(Number(entry.PowersWatts[node])).AppendLine();
            }
            csv.AppendLine("diode,explicit_C_J_per_K,capacity_basis");
            foreach (var capacity in CapacitySpecifications)
                csv.Append(Cell(capacity.Component.Value)).Append(',').Append(Number(capacity.JoulesPerKelvin)).Append(',').Append(Cell(capacity.Basis)).AppendLine();
            csv.Append("# Static susceptibility: ").AppendLine(Cell(StaticSusceptibility.Qualification));
            csv.AppendLine("temperature_owner,external_heat_owner,incremental_K_per_W");
            if (StaticSusceptibility.KelvinPerWatt != null)
                for (int row = 0; row < States.Count; row++)
                    for (int col = 0; col < States.Count; col++)
                        csv.Append(Cell(States[row].Component.Value)).Append(',').Append(Cell(States[col].Component.Value))
                            .Append(',').Append(Number(StaticSusceptibility.KelvinPerWatt[row, col])).AppendLine();
            csv.AppendLine("# ACCEPTED ORIGINAL EQUILIBRIUM / THERMAL MODELS").Append(Equilibrium.ToCsv());
            csv.AppendLine("# Difference agreement and Gershgorin checks describe sampled computed local derivatives, not global stability or calibration");
            cancellation.ThrowIfCancellationRequested();
            return csv.ToString();
        }
    }
}
