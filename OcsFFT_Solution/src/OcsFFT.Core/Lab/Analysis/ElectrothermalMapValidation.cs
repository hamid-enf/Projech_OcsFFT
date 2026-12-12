using System;
using System.Collections.Generic;
using System.Threading;
namespace Enf.OcsFFT.Core.Lab.Solver
{
    public sealed partial class ElectrothermalMapReport
    {
        private static void EqualFinite(double actual, double expected, string field)
        {
            if (!double.IsFinite(actual) || !double.IsFinite(expected) || actual != expected)
                throw new InvalidOperationException("Operating-map retained " + field + " does not reproduce accepted observations.");
        }
        private static void EqualOptional(double? actual, double? expected, string field)
        {
            if (actual.HasValue != expected.HasValue)
                throw new InvalidOperationException("Operating-map retained optional " + field + " changed definedness.");
            if (actual.HasValue)
                EqualFinite(actual.Value, expected.Value, field);
        }
        public void Validate(CancellationToken cancellation = default(CancellationToken))
        {
            cancellation.ThrowIfCancellationRequested();
            if (Request == null || Scenarios == null || Scenarios.Count != Request.ScenarioCount ||
                Extrema == null || Edges == null || Measured.IsEmpty || Reference.IsEmpty || Measured == Reference)
                throw new InvalidOperationException("Operating map lacks complete request, topology or accepted scenarios.");
            int passed = 0;
            int failed = 0;
            int undefined = 0;
            int thermalSolves = 0;
            int nodeCount = Scenarios[0].Thermal.Count;
            if (nodeCount < 2 || nodeCount > 64)
                throw new InvalidOperationException("Mixed operating map requires 2..64 retained thermal nodes.");
            var frequencies = Request.Band.Frequencies();
            for (int index = 0; index < Scenarios.Count; index++)
            {
                cancellation.ThrowIfCancellationRequested();
                var scenario = Scenarios[index];
                int ai = index / Request.Bias.Values.Count;
                int bi = index % Request.Bias.Values.Count;
                if (scenario.Index != index || scenario.AmbientIndex != ai || scenario.BiasIndex != bi)
                    throw new InvalidOperationException("Operating-map Cartesian scenario order changed.");
                EqualFinite(scenario.AmbientCelsius, Request.Ambient.Values[ai], "ambient coordinate");
                EqualFinite(scenario.BiasValue, Request.Bias.Values[bi], "bias coordinate");
                if (scenario.Equilibrium == null || !scenario.Equilibrium.EquilibriumResidualMet ||
                    scenario.Equilibrium.Nodes.Count != nodeCount || scenario.Thermal.Count != nodeCount ||
                    scenario.Responses.Count != frequencies.Count || scenario.LimitResults.Count != Request.Limits.Count)
                    throw new InvalidOperationException("Operating-map scenario has incomplete/unaccepted state.");
                if (!double.IsFinite(scenario.MaximumBiasReproductionError) || scenario.MaximumBiasReproductionError < 0 ||
                    scenario.MaximumBiasReproductionError > 1e-8)
                    throw new InvalidOperationException("Operating-map hot AC bias failed equilibrium reproduction.");
                if (!double.IsFinite(scenario.AmbientBiasResidual) || scenario.AmbientBiasResidual < 0 ||
                    !double.IsFinite(scenario.HeatedBiasResidual) || scenario.HeatedBiasResidual < 0)
                    throw new InvalidOperationException("Operating-map retained electrical residual is not finite/nonnegative.");
                for (int i = 0; i < nodeCount; i++)
                {
                    var row = scenario.Thermal[i];
                    var accepted = scenario.Equilibrium.FinalRows[i];
                    var node = scenario.Equilibrium.Nodes[i];
                    if (row.Component != accepted.Component || row.Component != Scenarios[0].Thermal[i].Component || row.Kind != node.Kind)
                        throw new InvalidOperationException("Operating-map thermal owner identity changed.");
                    EqualFinite(row.TemperatureKelvin, accepted.SolvedKelvin, "temperature");
                    EqualFinite(row.RiseKelvin, accepted.SolvedKelvin - node.AmbientKelvin, "temperature rise");
                    EqualFinite(row.PowerWatts, accepted.PowerWatts, "accepted power");
                    EqualFinite(row.PowerChangeWatts, row.PowerWatts - row.AmbientPowerWatts, "power change");
                    EqualFinite(row.ConductedOutWatts, accepted.ConductedOutWatts, "conductive heat");
                    EqualFinite(row.SurfaceOutWatts, accepted.SurfaceOutWatts, "surface heat");
                    EqualFinite(row.TerminalVoltage, accepted.Voltage, "terminal voltage");
                    EqualFinite(row.TerminalCurrent, accepted.Current, "terminal current");
                    if (row.TemperatureKelvin < node.MinimumKelvin || row.TemperatureKelvin > node.MaximumKelvin ||
                        row.PowerWatts < 0 || row.AmbientPowerWatts < 0)
                        throw new InvalidOperationException("Operating-map state is outside accepted passive/temperature domain.");
                    if (row.Kind == "resistor")
                    {
                        if (!row.ResistanceOhms.HasValue || !row.AmbientResistanceOhms.HasValue ||
                            row.ResistanceOhms.Value <= 0 || row.AmbientResistanceOhms.Value <= 0 ||
                            row.ConductanceSiemens.HasValue || row.AmbientConductanceSiemens.HasValue)
                            throw new InvalidOperationException("Operating-map resistor readback is incomplete or mislabeled.");
                        EqualOptional(row.ResistanceOhms, accepted.ResistanceOhms, "accepted resistance");
                    }
                    else if (row.Kind == "diode")
                    {
                        if (!row.ConductanceSiemens.HasValue || !row.AmbientConductanceSiemens.HasValue ||
                            row.ConductanceSiemens.Value < 0 || row.AmbientConductanceSiemens.Value < 0 ||
                            row.ResistanceOhms.HasValue || row.AmbientResistanceOhms.HasValue)
                            throw new InvalidOperationException("Operating-map diode tangent readback is incomplete or mislabeled.");
                    }
                    else
                    {
                        throw new InvalidOperationException("Unknown mixed thermal owner kind.");
                    }
                }
                for (int i = 0; i < frequencies.Count; i++)
                {
                    var row = scenario.Responses[i];
                    EqualFinite(row.FrequencyHz, frequencies[i], "frequency coordinate");
                    EqualFinite(row.AmbientMagnitude, ElectrothermalMapCircuit.Magnitude(row.AmbientReal, row.AmbientImaginary), "ambient response magnitude");
                    EqualFinite(row.HeatedMagnitude, ElectrothermalMapCircuit.Magnitude(row.HeatedReal, row.HeatedImaginary), "heated response magnitude");
                    EqualFinite(row.ComplexChangeVolts, ElectrothermalMapCircuit.Magnitude(row.HeatedReal - row.AmbientReal,
                        row.HeatedImaginary - row.AmbientImaginary), "complex response change");
                    double? relative = row.AmbientMagnitude > Request.Band.PhaseFloorVolts ?
                        (double?)(100 * (row.ComplexChangeVolts / row.AmbientMagnitude)) : null;
                    EqualOptional(row.RelativeComplexChangePercent, relative, "relative response change");
                    bool phaseDefined = row.AmbientMagnitude > Request.Band.PhaseFloorVolts && row.HeatedMagnitude > Request.Band.PhaseFloorVolts;
                    if (row.PhaseChangeDegrees.HasValue != phaseDefined || row.MagnitudeChangeDecibels.HasValue != phaseDefined)
                        throw new InvalidOperationException("Operating-map phase/dB floor semantics changed.");
                    if (row.PhaseChangeDegrees.HasValue && (row.PhaseChangeDegrees <= -180 || row.PhaseChangeDegrees > 180))
                        throw new InvalidOperationException("Operating-map phase change is not principal wrapped phase.");
                }
                var limits = ElectrothermalMapLimits.Evaluate(scenario, Request.Limits);
                int missing = 0;
                bool met = true;
                for (int i = 0; i < limits.Count; i++)
                {
                    var old = scenario.LimitResults[i];
                    var recomputed = limits[i];
                    if (old.Name != recomputed.Name || old.Defined != recomputed.Defined || old.Passed != recomputed.Passed ||
                        old.EvaluatedSamples != recomputed.EvaluatedSamples || old.UndefinedSamples != recomputed.UndefinedSamples)
                        throw new InvalidOperationException("Operating-map limit classification does not reproduce.");
                    EqualOptional(old.MinimumObserved, recomputed.MinimumObserved, "limit observed minimum");
                    EqualOptional(old.MaximumObserved, recomputed.MaximumObserved, "limit observed maximum");
                    EqualOptional(old.WorstMargin, recomputed.WorstMargin, "limit signed margin");
                    EqualOptional(old.WorstFrequencyHz, recomputed.WorstFrequencyHz, "limit worst frequency");
                    if (!old.Defined)
                        missing++;
                    if (!old.Defined || !old.Passed)
                        met = false;
                }
                if (missing != scenario.UndefinedLimitCount || met != scenario.SampledLimitsMet)
                    throw new InvalidOperationException("Operating-map scenario pass aggregation changed.");
                if (missing > 0)
                    undefined++;
                else if (met)
                    passed++;
                else
                    failed++;
                thermalSolves += scenario.Equilibrium.ElectricalSolves;
            }
            if (passed != PassedScenarioCount || failed != FailedScenarioCount || undefined != UndefinedScenarioCount ||
                thermalSolves != ThermalElectricalSolves || AcSolves != 2 * Request.ScenarioCount * frequencies.Count ||
                !double.IsFinite(PlannedDenseWork) || PlannedDenseWork <= 0 || PlannedDenseWork > 2e8)
                throw new InvalidOperationException("Operating-map summary counts/work do not match accepted scenario ledger.");
            var extrema = ElectrothermalMapDiagnostics.Extrema(this, cancellation);
            if (extrema.Count != Extrema.Count)
                throw new InvalidOperationException("Operating-map extrema count changed.");
            for (int i = 0; i < extrema.Count; i++)
            {
                var a = extrema[i];
                var b = Extrema[i];
                if (a.Metric != b.Metric || a.Owner != b.Owner || a.DefinedSamples != b.DefinedSamples ||
                    a.UndefinedSamples != b.UndefinedSamples || a.MinimumScenario != b.MinimumScenario || a.MaximumScenario != b.MaximumScenario)
                    throw new InvalidOperationException("Operating-map extremum attribution changed.");
                if (a.DefinedSamples > 0)
                {
                    EqualFinite(b.Minimum, a.Minimum, "sampled minimum");
                    EqualFinite(b.Maximum, a.Maximum, "sampled maximum");
                    EqualOptional(b.MinimumFrequencyHz, a.MinimumFrequencyHz, "sampled minimum frequency");
                    EqualOptional(b.MaximumFrequencyHz, a.MaximumFrequencyHz, "sampled maximum frequency");
                }
            }
            var edges = ElectrothermalMapDiagnostics.Edges(this, cancellation);
            if (edges.Count != Edges.Count)
                throw new InvalidOperationException("Operating-map adjacency count changed.");
            for (int i = 0; i < edges.Count; i++)
            {
                var a = edges[i];
                var b = Edges[i];
                if (a.Axis != b.Axis || a.LimitName != b.LimitName || a.LeftScenario != b.LeftScenario ||
                    a.RightScenario != b.RightScenario || a.SignTransition != b.SignTransition || a.EndpointOnLimit != b.EndpointOnLimit)
                    throw new InvalidOperationException("Operating-map adjacent limit attribution changed.");
                EqualFinite(b.LeftCoordinate, a.LeftCoordinate, "edge left coordinate");
                EqualFinite(b.RightCoordinate, a.RightCoordinate, "edge right coordinate");
                EqualOptional(b.LeftMargin, a.LeftMargin, "edge left margin");
                EqualOptional(b.RightMargin, a.RightMargin, "edge right margin");
                EqualOptional(b.SecantMarginDerivative, a.SecantMarginDerivative, "margin secant");
                EqualOptional(b.LinearCrossingEstimate, a.LinearCrossingEstimate, "linear crossing estimate");
            }
        }
    }
}
