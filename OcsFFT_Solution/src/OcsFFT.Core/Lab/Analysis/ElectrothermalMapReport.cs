using System;
using System.Globalization;
using System.Text;
using System.Threading;
namespace Enf.OcsFFT.Core.Lab.Solver
{
    public sealed partial class ElectrothermalMapReport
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
        private static string Status(ElectrothermalMapScenario scenario)
        {
            return scenario.UndefinedLimitCount > 0 ? "UNDEFINED" : scenario.SampledLimitsMet ? "SAMPLED PASS" : "SAMPLED FAIL";
        }
        public string ToText(CancellationToken cancellation = default(CancellationToken))
        {
            Validate(cancellation);
            var text = new StringBuilder("MIXED ELECTROTHERMAL OPERATING MAP / FROZEN-TEMPERATURE AC\n");
            text.Append("Scenarios: ").Append(Scenarios.Count).Append("; thermal DC solves: ").Append(ThermalElectricalSolves)
                .Append("; paired AC solves: ").Append(AcSolves).Append("; planned dense work: ").Append(N(PlannedDenseWork)).AppendLine();
            text.Append("Observation: ").Append(Measured).Append(" - ").Append(Reference).AppendLine(" (peak complex volts)");
            text.Append("Independent selected source: ").Append(Request.Source).Append("; DC bias unit: ").AppendLine(Request.Bias.Unit);
            text.Append("Explicit AC drive: ").Append(N(Request.Drive.Real)).Append(" + j*").Append(N(Request.Drive.Imaginary))
                .Append(" peak ").AppendLine(Request.Bias.Unit);
            text.Append("Drive basis: ").AppendLine(Request.DriveBasis);
            text.Append("Ambient-axis basis: ").AppendLine(Request.Ambient.Basis);
            text.Append("Bias-axis basis: ").AppendLine(Request.Bias.Basis);
            text.Append("Band: ").Append(N(Request.Band.StartHz)).Append(" .. ").Append(N(Request.Band.StopHz)).Append(" Hz; ")
                .Append(Request.Band.Points).Append(" logarithmic samples; response floor ").Append(N(Request.Band.PhaseFloorVolts)).AppendLine(" V");
            text.Append("Sampled limit classification pass/fail/undefined: ").Append(PassedScenarioCount).Append('/')
                .Append(FailedScenarioCount).Append('/').Append(UndefinedScenarioCount).AppendLine();
            if (Request.Limits.Count == 0)
                text.AppendLine("No user limits supplied: sampled-pass counts are vacuous and do NOT indicate engineering acceptance.");
            foreach (var limit in Request.Limits)
                text.Append("Limit ").Append(limit.Name).Append(": ").Append(limit.Metric).Append(" owner ")
                    .Append(limit.Owner.IsEmpty ? "response" : limit.Owner.Value).Append(" in [").Append(O(limit.Minimum))
                    .Append(", ").Append(O(limit.Maximum)).Append("] ").Append(ElectrothermalMapLimits.Unit(limit.Metric))
                    .Append("; basis: ").AppendLine(limit.Basis);
            foreach (var scenario in Scenarios)
            {
                cancellation.ThrowIfCancellationRequested();
                text.Append("\nScenario ").Append(scenario.Index).Append(": ").Append(N(scenario.AmbientCelsius)).Append(" degC; bias ")
                    .Append(N(scenario.BiasValue)).Append(' ').Append(Request.Bias.Unit).Append("; ").AppendLine(Status(scenario));
                text.Append("  Thermal residual ").Append(N(scenario.Equilibrium.MaximumResidualKelvin)).Append(" K; reproduction error ")
                    .Append(N(scenario.MaximumBiasReproductionError)).Append("; ambient/hot DC residual ")
                    .Append(N(scenario.AmbientBiasResidual)).Append(" / ").AppendLine(N(scenario.HeatedBiasResidual));
                foreach (var node in scenario.Thermal)
                {
                    text.Append("  ").Append(node.Component).Append(' ').Append(node.Kind).Append(": ")
                        .Append(N(node.TemperatureKelvin)).Append(" K; rise ").Append(N(node.RiseKelvin)).Append(" K; ambient/hot P ")
                        .Append(N(node.AmbientPowerWatts)).Append(" / ").Append(N(node.PowerWatts)).AppendLine(" W");
                    text.Append("    V/I ").Append(N(node.TerminalVoltage)).Append(" / ").Append(N(node.TerminalCurrent))
                        .Append("; ambient/hot R ").Append(O(node.AmbientResistanceOhms)).Append(" / ").Append(O(node.ResistanceOhms))
                        .Append(" ohm; ambient/hot diode g ").Append(O(node.AmbientConductanceSiemens)).Append(" / ")
                        .Append(O(node.ConductanceSiemens)).AppendLine(" S");
                }
                foreach (var limit in scenario.LimitResults)
                    text.Append("  ").Append(limit.Name).Append(": margin ").Append(O(limit.WorstMargin)).Append("; at ")
                        .Append(O(limit.WorstFrequencyHz)).Append(" Hz; ").AppendLine(limit.Qualification);
                int shown = Math.Min(3, scenario.Responses.Count);
                for (int i = 0; i < shown; i++)
                {
                    var response = scenario.Responses[i];
                    text.Append("  f=").Append(N(response.FrequencyHz)).Append(" Hz: ambient/hot |V| ")
                        .Append(N(response.AmbientMagnitude)).Append(" / ").Append(N(response.HeatedMagnitude))
                        .Append("; complex change ").Append(N(response.ComplexChangeVolts)).Append(" V; relative ")
                        .Append(O(response.RelativeComplexChangePercent)).Append(" %; phase change ").Append(O(response.PhaseChangeDegrees)).AppendLine(" deg");
                }
                if (shown < scenario.Responses.Count)
                    text.AppendLine("  Remaining response samples retained in full CSV; no truncated samples used for diagnostics.");
            }
            text.AppendLine("\nSAMPLED EXTREMA / NOT CONTINUOUS ENVELOPES");
            foreach (var extremum in Extrema)
            {
                text.Append(extremum.Metric).Append(' ').Append(extremum.Owner.IsEmpty ? "response" : extremum.Owner.Value).Append(": ");
                if (extremum.DefinedSamples == 0)
                    text.AppendLine("all observations undefined");
                else
                    text.Append(N(extremum.Minimum)).Append(" .. ").Append(N(extremum.Maximum)).Append(' ')
                        .Append(ElectrothermalMapLimits.Unit(extremum.Metric)).Append("; scenario ")
                        .Append(extremum.MinimumScenario).Append(" .. ").Append(extremum.MaximumScenario).Append("; undefined ")
                        .Append(extremum.UndefinedSamples).AppendLine();
            }
            text.AppendLine("\nADJACENT SAMPLED LIMIT TRANSITIONS");
            int transitions = 0;
            foreach (var edge in Edges)
                if (edge.SignTransition || edge.EndpointOnLimit)
                {
                    text.Append(edge.LimitName).Append(' ').Append(edge.Axis).Append(' ').Append(N(edge.LeftCoordinate)).Append(" .. ")
                        .Append(N(edge.RightCoordinate)).Append("; linear estimate ").Append(O(edge.LinearCrossingEstimate))
                        .Append("; ").AppendLine(edge.Qualification);
                    transitions++;
                }
            if (transitions == 0)
                text.AppendLine("No sampled sign transition; does not exclude interior violations or touching a bound.");
            text.AppendLine("\nQUALIFICATIONS");
            text.AppendLine("Each scenario starts independently from ambient; no warm start, branch tracking, hysteresis search or physical runaway inference.");
            text.AppendLine("Cold means all configured thermal owners clamped at that scenario's ambient; it is not the original diode model's arbitrary stored temperature.");
            text.AppendLine("Hot means accepted common resistor/diode thermal equilibrium; fresh common DC reproduces all accepted node powers and terminal currents/voltages.");
            text.AppendLine("AC uses frozen temperatures and the shared diode/nonlinear-storage tangents. It does NOT include electrothermal modulation poles or thermal fluctuation noise.");
            text.AppendLine("Only the selected source is AC-driven; all other independent source AC phasors are explicitly zero. Their DC biases remain configured.");
            text.AppendLine("AC phasor does NOT add heating power. User must keep perturbations small enough for small-signal validity; no amplitude-linearity guarantee is inferred.");
            text.AppendLine("Unconfigured parts retain scenario-ambient models; package-wide temperature spreading is NOT inferred from scene geometry.");
            text.AppendLine("Diodes retain generic XTI=3/Eg=1.11eV scaling and existing restricted constitutive models; no calibrated semiconductor transient claim.");
            text.AppendLine("Thermal links and explicit surfaces participate in equilibrium. Surface paths are additional to theta; avoid double-counting effective heat loss.");
            text.AppendLine("Relative change is complex delta/reference magnitude, not model accuracy. Below explicit floor, ratios/phase/dB remain undefined.");
            text.AppendLine("Principal wrapped phase change is NOT group delay, phase unwrapping or a stability certificate.");
            text.AppendLine("Limits apply only to sampled conditions/frequencies. Grid endpoints, extrema and sign transitions do NOT certify an interval or safe operating area.");
            text.AppendLine("Limits and axis provenance are user declarations, not manufacturer verification. No percentage-realism or physical calibration claim.");
            text.AppendLine("No partial map on any model/range/solve/work/cancellation failure. Original project, source parameters, values, scene and instrument state remain unchanged.");
            return text.ToString();
        }
        public string ToCsv(CancellationToken cancellation = default(CancellationToken))
        {
            Validate(cancellation);
            var csv = new StringBuilder("# Mixed electrothermal operating map; frozen-temperature AC; sampled-only limits\n");
            csv.AppendLine("selected_source,bias_unit,drive_real_peak,drive_imag_peak,drive_basis,ambient_basis,bias_basis,measured,reference,phase_floor_V,planned_dense_work");
            csv.Append(Cell(Request.Source.Value)).Append(',').Append(Cell(Request.Bias.Unit)).Append(',').Append(N(Request.Drive.Real)).Append(',')
                .Append(N(Request.Drive.Imaginary)).Append(',').Append(Cell(Request.DriveBasis)).Append(',').Append(Cell(Request.Ambient.Basis))
                .Append(',').Append(Cell(Request.Bias.Basis)).Append(',').Append(Cell(Measured.Value)).Append(',').Append(Cell(Reference.Value))
                .Append(',').Append(N(Request.Band.PhaseFloorVolts)).Append(',').Append(N(PlannedDenseWork)).AppendLine();
            csv.AppendLine("limit,metric,owner,minimum,maximum,unit,basis");
            foreach (var limit in Request.Limits)
                csv.Append(Cell(limit.Name)).Append(',').Append(limit.Metric).Append(',').Append(Cell(limit.Owner.IsEmpty ? "" : limit.Owner.Value))
                    .Append(',').Append(O(limit.Minimum)).Append(',').Append(O(limit.Maximum)).Append(',').Append(Cell(ElectrothermalMapLimits.Unit(limit.Metric)))
                    .Append(',').Append(Cell(limit.Basis)).AppendLine();
            csv.AppendLine("scenario,ambient_index,bias_index,ambient_degC,bias_value,status,thermal_solves,thermal_residual_K,ambient_DC_residual,hot_DC_residual,bias_reproduction_relative_error");
            foreach (var scenario in Scenarios)
            {
                cancellation.ThrowIfCancellationRequested();
                csv.Append(scenario.Index).Append(',').Append(scenario.AmbientIndex).Append(',').Append(scenario.BiasIndex).Append(',')
                    .Append(N(scenario.AmbientCelsius)).Append(',').Append(N(scenario.BiasValue)).Append(',').Append(Cell(Status(scenario))).Append(',')
                    .Append(scenario.Equilibrium.ElectricalSolves).Append(',').Append(N(scenario.Equilibrium.MaximumResidualKelvin)).Append(',')
                    .Append(N(scenario.AmbientBiasResidual)).Append(',').Append(N(scenario.HeatedBiasResidual)).Append(',')
                    .Append(N(scenario.MaximumBiasReproductionError)).AppendLine();
            }
            csv.AppendLine("scenario,owner,kind,temperature_K,rise_K,ambient_P_W,hot_P_W,delta_P_W,V,I,ambient_R_ohm,hot_R_ohm,ambient_g_S,hot_g_S,conducted_out_W,surface_out_W,theta_out_W,heat_residual_W");
            foreach (var scenario in Scenarios)
                foreach (var row in scenario.Thermal)
                {
                    cancellation.ThrowIfCancellationRequested();
                    csv.Append(scenario.Index).Append(',').Append(Cell(row.Component.Value)).Append(',').Append(Cell(row.Kind)).Append(',')
                        .Append(N(row.TemperatureKelvin)).Append(',').Append(N(row.RiseKelvin)).Append(',').Append(N(row.AmbientPowerWatts)).Append(',')
                        .Append(N(row.PowerWatts)).Append(',').Append(N(row.PowerChangeWatts)).Append(',').Append(N(row.TerminalVoltage)).Append(',')
                        .Append(N(row.TerminalCurrent)).Append(',').Append(O(row.AmbientResistanceOhms)).Append(',').Append(O(row.ResistanceOhms)).Append(',')
                        .Append(O(row.AmbientConductanceSiemens)).Append(',').Append(O(row.ConductanceSiemens)).Append(',').Append(N(row.ConductedOutWatts)).Append(',')
                        .Append(N(row.SurfaceOutWatts)).Append(',').Append(N(row.ThetaPathOutWatts)).Append(',').Append(N(row.HeatBalanceResidualWatts)).AppendLine();
                }
            csv.AppendLine("scenario,frequency_Hz,ambient_real_V,ambient_imag_V,hot_real_V,hot_imag_V,ambient_mag_V,hot_mag_V,complex_delta_V,relative_complex_change_percent,magnitude_change_dB,principal_phase_change_deg");
            foreach (var scenario in Scenarios)
                foreach (var row in scenario.Responses)
                {
                    cancellation.ThrowIfCancellationRequested();
                    csv.Append(scenario.Index).Append(',').Append(N(row.FrequencyHz)).Append(',').Append(N(row.AmbientReal)).Append(',')
                        .Append(N(row.AmbientImaginary)).Append(',').Append(N(row.HeatedReal)).Append(',').Append(N(row.HeatedImaginary)).Append(',')
                        .Append(N(row.AmbientMagnitude)).Append(',').Append(N(row.HeatedMagnitude)).Append(',').Append(N(row.ComplexChangeVolts)).Append(',')
                        .Append(O(row.RelativeComplexChangePercent)).Append(',').Append(O(row.MagnitudeChangeDecibels)).Append(',').Append(O(row.PhaseChangeDegrees)).AppendLine();
                }
            csv.AppendLine("scenario,limit,defined,passed,min_observed,max_observed,worst_margin,worst_frequency_Hz,evaluated,undefined,qualification");
            foreach (var scenario in Scenarios)
                foreach (var row in scenario.LimitResults)
                    csv.Append(scenario.Index).Append(',').Append(Cell(row.Name)).Append(',').Append(row.Defined ? 1 : 0).Append(',')
                        .Append(row.Passed ? 1 : 0).Append(',').Append(O(row.MinimumObserved)).Append(',').Append(O(row.MaximumObserved)).Append(',')
                        .Append(O(row.WorstMargin)).Append(',').Append(O(row.WorstFrequencyHz)).Append(',').Append(row.EvaluatedSamples).Append(',')
                        .Append(row.UndefinedSamples).Append(',').Append(Cell(row.Qualification)).AppendLine();
            csv.AppendLine("metric,owner,min,max,min_scenario,max_scenario,min_frequency_Hz,max_frequency_Hz,defined,undefined");
            foreach (var row in Extrema)
                csv.Append(row.Metric).Append(',').Append(Cell(row.Owner.IsEmpty ? "" : row.Owner.Value)).Append(',')
                    .Append(row.DefinedSamples == 0 ? "undefined" : N(row.Minimum)).Append(',').Append(row.DefinedSamples == 0 ? "undefined" : N(row.Maximum))
                    .Append(',').Append(row.DefinedSamples == 0 ? "undefined" : row.MinimumScenario.ToString(CultureInfo.InvariantCulture)).Append(',')
                    .Append(row.DefinedSamples == 0 ? "undefined" : row.MaximumScenario.ToString(CultureInfo.InvariantCulture)).Append(',')
                    .Append(O(row.MinimumFrequencyHz)).Append(',').Append(O(row.MaximumFrequencyHz)).Append(',').Append(row.DefinedSamples).Append(',')
                    .Append(row.UndefinedSamples).AppendLine();
            csv.AppendLine("axis,limit,left_scenario,right_scenario,left_coordinate,right_coordinate,left_margin,right_margin,margin_secant,sign_transition,endpoint_on_limit,linear_crossing_estimate,qualification");
            foreach (var row in Edges)
            {
                cancellation.ThrowIfCancellationRequested();
                csv.Append(Cell(row.Axis)).Append(',').Append(Cell(row.LimitName)).Append(',').Append(row.LeftScenario).Append(',').Append(row.RightScenario).Append(',')
                    .Append(N(row.LeftCoordinate)).Append(',').Append(N(row.RightCoordinate)).Append(',').Append(O(row.LeftMargin)).Append(',').Append(O(row.RightMargin)).Append(',')
                    .Append(O(row.SecantMarginDerivative)).Append(',').Append(row.SignTransition ? 1 : 0).Append(',').Append(row.EndpointOnLimit ? 1 : 0).Append(',')
                    .Append(O(row.LinearCrossingEstimate)).Append(',').Append(Cell(row.Qualification)).AppendLine();
            }
            csv.AppendLine("# Full accepted equilibrium histories and model bases follow per scenario; no continuous envelope/stability/calibration claim");
            foreach (var scenario in Scenarios)
            {
                cancellation.ThrowIfCancellationRequested();
                csv.Append("# EQUILIBRIUM SCENARIO ").Append(scenario.Index).AppendLine();
                csv.Append(scenario.Equilibrium.ToCsv());
            }
            return csv.ToString();
        }
    }
}
