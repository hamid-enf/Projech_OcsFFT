using System;
using System.Globalization;
using System.Text;
using System.Threading;
namespace Enf.OcsFFT.Core.Lab.Solver
{
    public sealed partial class MixedNoiseMapReport
    {
        private static string N(double value)
        {
            return value.ToString("G17", CultureInfo.InvariantCulture);
        }
        private static string O(double? value)
        {
            return value.HasValue ? N(value.Value) : "undefined";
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
            Validate(cancellation);
            var text = new StringBuilder("MIXED RESISTOR / DIODE THERMAL NOISE MAP\n");
            text.Append("Scenarios ").Append(Scenarios.Count).Append("; noise-transfer solves ").Append(TransferSolves)
                .Append("; shared planned dense work ").Append(N(PlannedDenseWork)).AppendLine();
            text.Append("Ideal receiver pole ").Append(N(Settings.ReceiverPoleHz)).Append(" Hz (0 = off); audit bands ")
                .Append(Settings.AuditBands).AppendLine();
            text.Append("Explicit RMS-limit sampled pass/fail ").Append(PassedScenarios).Append('/').Append(FailedScenarios).AppendLine();
            if (Settings.Limits.Count == 0)
                text.AppendLine("No noise RMS limits supplied: pass count is vacuous, not engineering acceptance.");
            foreach (var limit in Settings.Limits)
                text.Append("Limit ").Append(limit.Name).Append(": ").Append(N(limit.StartHz)).Append(" .. ").Append(N(limit.StopHz))
                    .Append(" Hz; max RMS ").Append(N(limit.MaximumRmsVolts)).Append(" V; basis: ").AppendLine(limit.Basis);
            text.AppendLine("CC=cold transfer/cold source law; CH=cold transfer/hot source law; HC=hot transfer/cold source law; HH=hot transfer/hot source law.");
            text.AppendLine("Source-law allocation=[(CH-CC)+(HH-HC)]/2; transfer allocation=[(HC-CC)+(HH-CH)]/2. Signed allocations sum to HH-CC.");
            foreach (var scenario in Scenarios)
            {
                cancellation.ThrowIfCancellationRequested();
                var point = OperatingMap.Scenarios[scenario.ScenarioIndex];
                text.Append("\nScenario ").Append(scenario.ScenarioIndex).Append(": ambient ").Append(N(point.AmbientCelsius))
                    .Append(" degC; DC bias ").Append(N(point.BiasValue)).Append(' ').AppendLine(OperatingMap.Request.Bias.Unit);
                text.Append("  Ambient/heated RMS ").Append(N(scenario.Ambient.RmsVolts)).Append(" / ").Append(N(scenario.Heated.RmsVolts))
                    .Append(" V; variance ratio ").Append(O(scenario.HeatedToAmbientVarianceRatio)).AppendLine();
                text.Append("  Variances CC/CH/HC/HH ").Append(N(scenario.Ambient.Variance)).Append(" / ").Append(N(scenario.SourceChanged.Variance))
                    .Append(" / ").Append(N(scenario.TransferChanged.Variance)).Append(" / ").Append(N(scenario.Heated.Variance)).AppendLine(" V^2");
                text.Append("  Signed change ").Append(N(scenario.VarianceChange)).Append("; source-law allocation ").Append(N(scenario.SourceLawAllocation))
                    .Append("; transfer allocation ").Append(N(scenario.TransferAllocation)).AppendLine(" V^2");
                text.Append("  Source/frequency/allocation closure residuals ").Append(N(scenario.SourceClosureResidual)).Append(" / ")
                    .Append(N(scenario.FrequencyClosureResidual)).Append(" / ").Append(N(scenario.AllocationClosureResidual)).AppendLine(" V^2");
                text.Append("  Cold/hot nested-grid quadrature differences ").Append(N(scenario.Ambient.QuadratureDifference)).Append(" / ")
                    .Append(N(scenario.Heated.QuadratureDifference)).AppendLine(" V^2; observed differences, NOT error bounds");
                foreach (var emitter in scenario.Emitters)
                    text.Append("  Emitter ").Append(emitter.Primitive).Append(" / ").Append(emitter.Mechanism).Append(": cold/hot T ")
                        .Append(N(emitter.AmbientKelvin)).Append(" / ").Append(N(emitter.HeatedKelvin)).Append(" K; density ")
                        .Append(N(emitter.AmbientInputDensity)).Append(" / ").Append(N(emitter.HeatedInputDensity)).Append(' ').AppendLine(emitter.InputUnit);
                foreach (var source in scenario.Sources)
                    text.Append("  Source ").Append(source.Primitive).Append(" / ").Append(source.Mechanism).Append(": cold/hot variance ")
                        .Append(N(source.AmbientVariance)).Append(" / ").Append(N(source.HeatedVariance)).Append("; signed source/transfer allocation ")
                        .Append(N(source.SourceLawAllocation)).Append(" / ").Append(N(source.TransferAllocation)).AppendLine(" V^2");
                foreach (var limit in scenario.Limits)
                    text.Append("  Limit ").Append(limit.Name).Append(": heated RMS ").Append(N(limit.HeatedRmsVolts)).Append(" V; margin ")
                        .Append(N(limit.MarginVolts)).Append(" V; ").AppendLine(limit.Passed ? "SAMPLED PASS" : "SAMPLED FAIL");
            }
            text.AppendLine("\nSAMPLED EXTREMA");
            foreach (var row in Extrema)
                text.Append(row.Quantity).Append(": ").Append(N(row.Minimum)).Append(" .. ").Append(N(row.Maximum))
                    .Append("; scenarios ").Append(row.MinimumScenario).Append(" / ").Append(row.MaximumScenario).AppendLine();
            text.AppendLine("\nPHYSICS / INTERPRETATION BOUNDARIES");
            text.AppendLine("Physical thermal resistors use accepted owner T and R; unbound physical/parasitic/source resistances stay at scenario ambient. No scene-derived temperature assignment.");
            text.AppendLine("Diode tangent resistors are electrical derivatives, NOT extra Johnson emitters. Internal diode Rs appears exactly once as its terminal-equivalent current noise.");
            text.AppendLine("n=1 bidirectional shot density is 2q*(If+Ir), not 2q*abs(net I). This retains equilibrium carrier noise at zero net diode current.");
            text.AppendLine("All mechanisms uncorrelated, classical one-sided PSD. Variances add, RMS amplitudes do not. No flicker/excess/avalanche/recombination/correlated/quantum noise or thermal-fluctuation coupling.");
            text.AppendLine("Mixed source-law/transfer combinations are numerical counterfactuals, NOT independently realizable physical equilibria. Symmetric allocation is descriptive accounting, not causal attribution.");
            text.AppendLine("Source law includes temperature, resistor value, diode carrier-bias changes and terminal Rs attenuation; it is NOT a temperature-only effect.");
            text.AppendLine("AC temperatures are frozen; no dynamic electrothermal poles. Explicit AC signal drive is suppressed for noise transfers and does not contribute heating.");
            text.AppendLine("Integration uses trapezoids over linear frequency on a logarithmic grid. Clipped sub-bands linearly interpolate PSD, not log-frequency PSD or amplitude.");
            text.AppendLine("Finite requested band only; no DC-to-infinity extrapolation, interval guarantee, continuous operating envelope or calibrated scope receiver.");
            text.AppendLine("Ideal first-order receiver weighting affects every factorial spectrum identically; not a full acquisition/aliasing/filter instrument model.");
            text.AppendLine("Any thermal/model/transfer/range/work/cancellation failure refuses the whole map. Source identities and signed integrals must close before publication.");
            text.AppendLine("\nCOMMON OPERATING MAP / COMPLETE THERMAL AND AC ASSUMPTIONS");
            text.Append(OperatingMap.ToText(cancellation));
            return text.ToString();
        }
        public string ToCsv(CancellationToken cancellation = default(CancellationToken))
        {
            Validate(cancellation);
            var csv = new StringBuilder("# Mixed thermal noise map; four source-law/transfer counterfactuals; not causal or calibrated accuracy\n");
            csv.AppendLine("receiver_pole_Hz,audit_bands,planned_dense_work,noise_transfer_solves,passed_scenarios,failed_scenarios");
            csv.Append(N(Settings.ReceiverPoleHz)).Append(',').Append(Settings.AuditBands).Append(',').Append(N(PlannedDenseWork)).Append(',')
                .Append(TransferSolves).Append(',').Append(PassedScenarios).Append(',').Append(FailedScenarios).AppendLine();
            csv.AppendLine("limit,start_Hz,stop_Hz,max_RMS_V,basis");
            foreach (var limit in Settings.Limits)
                csv.Append(Cell(limit.Name)).Append(',').Append(N(limit.StartHz)).Append(',').Append(N(limit.StopHz)).Append(',')
                    .Append(N(limit.MaximumRmsVolts)).Append(',').Append(Cell(limit.Basis)).AppendLine();
            csv.AppendLine("scenario,CC_variance,CH_variance,HC_variance,HH_variance,CC_RMS,HH_RMS,HH_CC_ratio,signed_variance_change,source_law_allocation,transfer_allocation,source_closure,frequency_closure,allocation_closure,CC_quadrature_difference,HH_quadrature_difference");
            foreach (var row in Scenarios)
                csv.Append(row.ScenarioIndex).Append(',').Append(N(row.Ambient.Variance)).Append(',').Append(N(row.SourceChanged.Variance)).Append(',')
                    .Append(N(row.TransferChanged.Variance)).Append(',').Append(N(row.Heated.Variance)).Append(',').Append(N(row.Ambient.RmsVolts)).Append(',')
                    .Append(N(row.Heated.RmsVolts)).Append(',').Append(O(row.HeatedToAmbientVarianceRatio)).Append(',').Append(N(row.VarianceChange)).Append(',')
                    .Append(N(row.SourceLawAllocation)).Append(',').Append(N(row.TransferAllocation)).Append(',').Append(N(row.SourceClosureResidual)).Append(',')
                    .Append(N(row.FrequencyClosureResidual)).Append(',').Append(N(row.AllocationClosureResidual)).Append(',')
                    .Append(N(row.Ambient.QuadratureDifference)).Append(',').Append(N(row.Heated.QuadratureDifference)).AppendLine();
            csv.AppendLine("# Diode source-law readbacks at common cold/hot bias; crossed transfers do not represent additional physical bias solutions");
            csv.AppendLine("scenario,source_law,diode,terminal_V,junction_V,current_A,T_K,forward_A,reverse_A,terminal_g_S,junction_terminal_factor,junction_shot_A2_per_Hz,terminal_shot_A2_per_Hz,internal_Rs_terminal_A2_per_Hz");
            foreach (var scenario in Scenarios)
                for (int state = 0; state < 2; state++)
                    foreach (var diode in (state == 0 ? scenario.Ambient : scenario.Heated).Diodes)
                        csv.Append(scenario.ScenarioIndex).Append(',').Append(state == 0 ? "cold" : "hot").Append(',')
                            .Append(Cell(diode.Component.Value)).Append(',').Append(N(diode.TerminalVoltage)).Append(',').Append(N(diode.JunctionVoltage)).Append(',')
                            .Append(N(diode.CurrentAmperes)).Append(',').Append(N(diode.JunctionKelvin)).Append(',').Append(N(diode.ForwardCarrierCurrent)).Append(',')
                            .Append(N(diode.ReverseCarrierCurrent)).Append(',').Append(N(diode.TerminalConductance)).Append(',').Append(N(diode.JunctionToTerminalFactor)).Append(',')
                            .Append(N(diode.JunctionShotDensity)).Append(',').Append(N(diode.TerminalShotDensity)).Append(',').Append(N(diode.SeriesResistorTerminalDensity)).AppendLine();
            csv.AppendLine("scenario,primitive,thermal_owner,mechanism,input_unit,cold_K,hot_K,cold_input_PSD,hot_input_PSD,cold_R_ohm,hot_R_ohm,temperature_basis");
            foreach (var scenario in Scenarios)
                foreach (var row in scenario.Emitters)
                    csv.Append(scenario.ScenarioIndex).Append(',').Append(Cell(row.Primitive.Value)).Append(',')
                        .Append(Cell(row.ThermalOwner.IsEmpty ? "" : row.ThermalOwner.Value)).Append(',').Append(Cell(row.Mechanism)).Append(',')
                        .Append(Cell(row.InputUnit)).Append(',').Append(N(row.AmbientKelvin)).Append(',').Append(N(row.HeatedKelvin)).Append(',')
                        .Append(N(row.AmbientInputDensity)).Append(',').Append(N(row.HeatedInputDensity)).Append(',').Append(O(row.AmbientResistanceOhms))
                        .Append(',').Append(O(row.HeatedResistanceOhms)).Append(',').Append(Cell(row.TemperatureBasis)).AppendLine();
            csv.AppendLine("scenario,primitive,mechanism,CC_variance,CH_variance,HC_variance,HH_variance,signed_change,source_law_allocation,transfer_allocation,allocation_closure,HH_CC_ratio");
            foreach (var scenario in Scenarios)
                foreach (var row in scenario.Sources)
                    csv.Append(scenario.ScenarioIndex).Append(',').Append(Cell(row.Primitive.Value)).Append(',').Append(Cell(row.Mechanism)).Append(',')
                        .Append(N(row.AmbientVariance)).Append(',').Append(N(row.SourceChangedVariance)).Append(',').Append(N(row.TransferChangedVariance)).Append(',')
                        .Append(N(row.HeatedVariance)).Append(',').Append(N(row.SignedChange)).Append(',').Append(N(row.SourceLawAllocation)).Append(',')
                        .Append(N(row.TransferAllocation)).Append(',').Append(N(row.AllocationClosure)).Append(',').Append(O(row.HeatedToAmbientRatio)).AppendLine();
            csv.AppendLine("scenario,frequency_Hz,CC_PSD,CH_PSD,HC_PSD,HH_PSD,signed_change_PSD,source_law_PSD_allocation,transfer_PSD_allocation");
            foreach (var scenario in Scenarios)
                foreach (var row in scenario.Frequencies)
                {
                    cancellation.ThrowIfCancellationRequested();
                    csv.Append(scenario.ScenarioIndex).Append(',').Append(N(row.FrequencyHz)).Append(',').Append(N(row.AmbientDensity)).Append(',')
                        .Append(N(row.SourceChangedDensity)).Append(',').Append(N(row.TransferChangedDensity)).Append(',').Append(N(row.HeatedDensity)).Append(',')
                        .Append(N(row.SignedChange)).Append(',').Append(N(row.SourceLawAllocation)).Append(',').Append(N(row.TransferAllocation)).AppendLine();
                }
            csv.AppendLine("scenario,start_Hz,stop_Hz,CC_variance,CH_variance,HC_variance,HH_variance,signed_change,source_law_allocation,transfer_allocation");
            foreach (var scenario in Scenarios)
                foreach (var row in scenario.Bands)
                    csv.Append(scenario.ScenarioIndex).Append(',').Append(N(row.StartHz)).Append(',').Append(N(row.StopHz)).Append(',')
                        .Append(N(row.AmbientVariance)).Append(',').Append(N(row.SourceChangedVariance)).Append(',').Append(N(row.TransferChangedVariance)).Append(',')
                        .Append(N(row.HeatedVariance)).Append(',').Append(N(row.SignedChange)).Append(',').Append(N(row.SourceLawAllocation)).Append(',')
                        .Append(N(row.TransferAllocation)).AppendLine();
            csv.AppendLine("scenario,limit,start_Hz,stop_Hz,cold_RMS_V,hot_RMS_V,max_RMS_V,margin_V,passed");
            foreach (var scenario in Scenarios)
                foreach (var row in scenario.Limits)
                    csv.Append(scenario.ScenarioIndex).Append(',').Append(Cell(row.Name)).Append(',').Append(N(row.StartHz)).Append(',')
                        .Append(N(row.StopHz)).Append(',').Append(N(row.AmbientRmsVolts)).Append(',').Append(N(row.HeatedRmsVolts)).Append(',')
                        .Append(N(row.MaximumRmsVolts)).Append(',').Append(N(row.MarginVolts)).Append(',').Append(row.Passed ? 1 : 0).AppendLine();
            csv.AppendLine("quantity,sampled_minimum,sampled_maximum,min_scenario,max_scenario");
            foreach (var row in Extrema)
                csv.Append(Cell(row.Quantity)).Append(',').Append(N(row.Minimum)).Append(',').Append(N(row.Maximum)).Append(',')
                    .Append(row.MinimumScenario).Append(',').Append(row.MaximumScenario).AppendLine();
            csv.AppendLine("# Full per-source factorial spectral cells: CC/CH/HC/HH use identical mechanism order and frequency grid");
            csv.AppendLine("scenario,primitive,mechanism,frequency_Hz,CC_PSD,CH_PSD,HC_PSD,HH_PSD");
            foreach (var scenario in Scenarios)
                for (int source = 0; source < scenario.Emitters.Count; source++)
                    for (int f = 0; f < scenario.Frequencies.Count; f++)
                    {
                        cancellation.ThrowIfCancellationRequested();
                        csv.Append(scenario.ScenarioIndex).Append(',').Append(Cell(scenario.Emitters[source].Primitive.Value)).Append(',')
                            .Append(Cell(scenario.Emitters[source].Mechanism)).Append(',').Append(N(scenario.Frequencies[f].FrequencyHz)).Append(',')
                            .Append(N(scenario.Ambient.SourceSpectra[source].OutputDensities[f])).Append(',')
                            .Append(N(scenario.SourceChanged.SourceSpectra[source].OutputDensities[f])).Append(',')
                            .Append(N(scenario.TransferChanged.SourceSpectra[source].OutputDensities[f])).Append(',')
                            .Append(N(scenario.Heated.SourceSpectra[source].OutputDensities[f])).AppendLine();
                    }
            csv.Append(ReadbackToCsv(cancellation));
            csv.AppendLine("# Full common operating map / thermal assumptions. Counterfactual allocations are signed descriptive accounting, not causal effects.");
            csv.Append(OperatingMap.ToCsv(cancellation));
            return csv.ToString();
        }
    }
}
