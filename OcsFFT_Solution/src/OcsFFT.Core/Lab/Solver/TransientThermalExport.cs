using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Globalization;
using System.Text;
using System.Text.Json;

namespace Enf.OcsFFT.Core.Lab.Solver
{
    /// <summary>One accepted electrothermal report, not a full temperature
    /// trajectory, calibration certificate or fully coupled solver proof.</summary>
    public static class TransientThermalExport
    {
        private static string N(double value) { return double.IsFinite(value)?value.ToString("R",CultureInfo.InvariantCulture):""; }
        private static string N(double? value) { return value.HasValue?N(value.Value):""; }
        private static string T(double? value) { return value.HasValue?N(value.Value):"unavailable"; }
        private static string B(bool value) { return value?"true":"false"; }
        private static string Cell(string value) { return "\""+(value??"").Replace("\"","\"\"")+"\""; }

        public static void ValidateSnapshot(TransientResult run)
        {
            if(run==null||run.Time==null||run.Time.Length==0||run.ThermalStates==null)
                throw new ArgumentException("An accepted physical snapshot is required for thermal evidence.");
            double time=run.Time[run.Time.Length-1];
            if(!double.IsFinite(time)) throw new ArgumentException("Thermal snapshot clock must be finite.");
            var owners=new HashSet<string>(StringComparer.Ordinal);
            foreach(var state in run.ThermalStates)
            {
                if(state==null||state.PhysicalSeconds!=time||!owners.Add(state.Owner.Value))
                    throw new ArgumentException("Thermal states must be unique and belong to the same accepted physical endpoint.");
                if(!run.TemperatureCelsiusByComponent.TryGetValue(state.Owner,out double temperature)||temperature!=state.TemperatureCelsius)
                    throw new ArgumentException("Thermal evidence and snapshot temperature readback disagree.");
            }
            if(run.TemperatureCelsiusByComponent.Count!=run.ThermalStates.Count)
                throw new ArgumentException("Thermal mass inventory and snapshot readbacks disagree.");
            if(run.LastThermalStep!=null&&(run.LastThermalStep.EndSeconds!=time||run.LastThermalStep.Masses.Count!=run.ThermalStates.Count))
                throw new ArgumentException("Thermal interval evidence is not paired with this accepted snapshot.");
            if(run.ThermalLedger!=null&&(run.ThermalLedger.EndSeconds!=time||run.LastThermalStep==null
                ||run.ThermalLedger.Masses.Count!=run.ThermalStates.Count))
                throw new ArgumentException("Thermal cumulative ledger is not paired with the accepted interval.");
            if(run.ThermalHistory!=null)
            {
                var history=run.ThermalHistory;
                if(history.EndSeconds!=time||history.MassCount!=run.ThermalStates.Count)
                    throw new ArgumentException("Retained thermal history is not paired with this accepted endpoint/inventory.");
                if(run.ThermalLedger!=null&&history.TotalAcceptedRecordCount-1!=run.ThermalLedger.AcceptedIntervalCount)
                    throw new ArgumentException("Thermal history record counter and complete accepted ledger disagree.");
                var latest=history.Records[history.Records.Count-1];
                foreach(var state in latest.States)
                {
                    bool matched=false;
                    foreach(var accepted in run.ThermalStates)
                        if(state.Owner==accepted.Owner&&state.Primitive==accepted.Primitive&&state.TemperatureCelsius==accepted.TemperatureCelsius) { matched=true; break; }
                    if(!matched) throw new ArgumentException("Latest retained thermal record disagrees with accepted mass state.");
                }
            }
            if(run.LastThermalStep!=null)
                foreach(var interval in run.LastThermalStep.Masses)
                {
                    bool matched=false;
                    foreach(var state in run.ThermalStates)
                        if(interval.Owner==state.Owner&&interval.Primitive==state.Primitive&&interval.EndCelsius==state.TemperatureCelsius) { matched=true; break; }
                    if(!matched) throw new ArgumentException("Thermal interval has an unknown or mismatched endpoint mass.");
                }
        }

        public static string Describe(TransientResult run,int maximumMassRows=8)
        {
            ValidateSnapshot(run);
            if(maximumMassRows<1||maximumMassRows>256) throw new ArgumentOutOfRangeException(nameof(maximumMassRows));
            var text=new StringBuilder("SIMULATED · ACCEPTED SPLIT ELECTROTHERMAL EVIDENCE\n");
            if(!run.Ok) text.AppendLine("FAULTED TRAJECTORY · last accepted state only, not the failed candidate temperature");
            text.AppendLine("Physical t="+N(run.Time[run.Time.Length-1])+" s; bound thermal masses="+run.ThermalStates.Count);
            if(run.ThermalStates.Count==0)
            {
                text.AppendLine("No single-mass resistor thermal bindings in this accepted run. Unmodeled diode/source/wire heating is not reported as zero heat.");
                return text.ToString();
            }
            for(int i=0;i<Math.Min(run.ThermalStates.Count,maximumMassRows);i++)
            {
                var state=run.ThermalStates[i];
                text.AppendLine(state.Owner+" · "+N(state.TemperatureCelsius)+" °C; ambient="+N(state.AmbientCelsius)+" °C; model margin="+N(state.RemainingModelTemperatureMarginKelvin)+" K (not a safety rating)");
                text.AppendLine("  solved endpoint R="+T(state.ElectricalResistanceUsedAtThisEndpointOhms)+" ohm; R at accepted new T="+N(state.ResistanceAtAcceptedTemperatureOhms)+" ohm; solved endpoint P="+T(state.ElectricalEndpointPowerWatts)+" W");
                text.AppendLine("  thermal energy relative to ambient="+T(state.ThermalEnergyRelativeToAmbientJoules)+" J; endpoint mass-to-ambient transfer="+T(state.InstantaneousMassToAmbientWatts)+" W; thermal tau="+N(state.ThermalTimeConstantSeconds)+" s");
            }
            if(run.ThermalStates.Count>maximumMassRows) text.AppendLine((run.ThermalStates.Count-maximumMassRows)+" mass rows omitted from readout; export includes all masses.");
            text.AppendLine(TransientThermalParameterReport.DescribeSources(run.ThermalStates));
            var step=run.LastThermalStep;
            if(step==null) text.AppendLine("No accepted thermal interval yet. Initial electrical operating point does not preheat the mass or include its preparation work.");
            else
            {
                text.AppendLine("Latest accepted interval ["+N(step.StartSeconds)+", "+N(step.EndSeconds)+"] s");
                text.AppendLine("  known held electrical input="+T(step.HeldInputEnergyJoules)+" J; analytic held-law ΔU="+T(step.AnalyticStorageChangeJoules)+" J; signed ambient transfer="+T(step.AnalyticAmbientHeatJoules)+" J");
                text.AppendLine("  rounded-endpoint ΔU="+T(step.RoundedEndpointStorageChangeJoules)+" J; held-law balance residual="+T(step.HeldInputBalanceResidualJoules)+" J");
                text.AppendLine("  incomplete mass heat rows="+step.IncompleteHeatMassCount+"; analytic increments lost in accepted temperature rounding="+step.RoundedAwayTemperatureIncrementMassCount);
            }
            var ledger=run.ThermalLedger;
            if(ledger!=null)
            {
                text.AppendLine("Cumulative accepted thermal intervals="+ledger.AcceptedIntervalCount+"; input="+T(ledger.KnownHeldInputEnergyJoules)+" J; analytic ΔU="+T(ledger.KnownAnalyticStorageChangeJoules)+" J; ambient="+T(ledger.KnownAmbientHeatJoules)+" J");
                text.AppendLine("  incomplete mass intervals="+ledger.IncompleteMassIntervalCount+"; unavailable cumulative mass input/storage/ambient sums="+ledger.UnavailableCumulativeMassInputSumCount+" / "+ledger.UnavailableCumulativeMassStorageSumCount+" / "+ledger.UnavailableCumulativeMassAmbientSumCount);
                text.AppendLine("  rounded-away temperature increment mass intervals="+ledger.RoundedAwayTemperatureIncrementMassIntervalCount);
            }
            text.AppendLine("Endpoint electrical power is held for each thermal update. Resistance in that electrical solve uses previous accepted temperature, not new endpoint temperature. This is split coupling, not a coupled electrothermal accuracy certificate. Ambient transfer is signed and thermal storage is not an additional electrical loss. Material/mounting estimates are not manufacturer calibration; no damage/radiation/shared-board heating is modeled.");
            return text.ToString();
        }

        public static IReadOnlyDictionary<string,string> Create(TransientResult run)
        {
            ValidateSnapshot(run);
            string metadata=JsonSerializer.Serialize(new
            {
                format="Circuit Laboratory accepted split resistor thermal evidence",
                formatVersion=1,
                simulated=true,
                run.Ok,
                run.FailureDetail,
                physicalSeconds=run.Time[run.Time.Length-1],
                run.InitialState,
                run.Fidelity,
                electricalIntegrationMethod=run.Method.ToString(),
                run.ThermalStates,
                parameterProvenance=TransientThermalParameterReport.Rows(run.ThermalStates),
                parameterProvenanceLimitation=TransientThermalParameterReport.Interpretation,
                latestAcceptedThermalInterval=run.LastThermalStep,
                acceptedThermalLedger=run.ThermalLedger,
                includesAllCircuitHeat=false,
                includesInitialThermalPreparationWork=false,
                includesFullTemperatureTrajectory=false,
                includesFullyCoupledErrorEstimate=false,
                includesManufacturerCalibration=false,
                includesDamageOrBurnoutLaw=false,
                nullMeaning="Unrepresentable/unavailable energy terms remain null and CSV cells are empty; per-term/per-mass counters qualify known-only cumulative sums.",
                splitLaw="Single-mass exponential update holds the latest solved resistor endpoint power constant over the accepted interval. Resistance was frozen at previous accepted temperature. Comparing to electrical endpoint quadrature discloses, but does not correct, different within-step power assumptions."
            },new JsonSerializerOptions {WriteIndented=true});
            return new ReadOnlyDictionary<string,string>(new Dictionary<string,string>
            {
                {"accepted-thermal.json",metadata},
                {"accepted-thermal.txt",Describe(run,Math.Min(256,Math.Max(1,run.ThermalStates.Count)))},
                {"accepted-thermal-states.csv",StatesCsv(run.ThermalStates)},
                {"thermal-parameter-provenance.csv",TransientThermalParameterReport.ToCsv(run.ThermalStates)},
                {"last-accepted-thermal-interval.csv",IntervalsCsv(run.LastThermalStep)},
                {"accepted-thermal-ledger.csv",LedgerCsv(run.ThermalLedger)}
            });
        }

        private static string StatesCsv(IReadOnlyList<TransientThermalState> states)
        {
            var csv=new StringBuilder("owner,primitive,absolute_s,ambient_degC,accepted_degC,solved_endpoint_R_ohm,R_at_new_accepted_T_ohm,solved_endpoint_P_W,thermal_relative_ambient_J,endpoint_mass_to_ambient_W,thermal_tau_s,model_ceiling_degC,model_margin_K,resistance_parameter_source,thermal_R_parameter_source,thermal_C_parameter_source\n");
            foreach(var state in states)
            {
                csv.Append(Cell(state.Owner.Value)).Append(',').Append(Cell(state.Primitive.Value));
                foreach(double? value in new double?[]{state.PhysicalSeconds,state.AmbientCelsius,state.TemperatureCelsius,
                    state.ElectricalResistanceUsedAtThisEndpointOhms,state.ResistanceAtAcceptedTemperatureOhms,state.ElectricalEndpointPowerWatts,
                    state.ThermalEnergyRelativeToAmbientJoules,state.InstantaneousMassToAmbientWatts,state.ThermalTimeConstantSeconds,
                    state.TemperatureCeilingCelsius,state.RemainingModelTemperatureMarginKelvin}) csv.Append(',').Append(N(value));
                csv.Append(',').Append(Cell(state.NominalResistance.Provenance.ToString())).Append(',')
                    .Append(Cell(state.ThermalResistance.Provenance.ToString())).Append(',').AppendLine(Cell(state.ThermalCapacity.Provenance.ToString()));
            }
            return csv.ToString();
        }

        private static string IntervalsCsv(TransientThermalStep step)
        {
            var csv=new StringBuilder("owner,primitive,start_absolute_s,end_absolute_s,start_degC,end_degC,held_endpoint_P_W,solved_R_ohm,R_at_new_T_ohm,held_input_J,analytic_storage_change_J,signed_ambient_heat_J,rounded_endpoint_storage_change_J,endpoint_minus_analytic_storage_J,held_input_balance_residual_J,electrical_endpoint_quadrature_J,held_input_minus_electrical_quadrature_J,complete_heat_terms,rounded_away_temperature_increment\n");
            if(step==null) return csv.ToString();
            foreach(var mass in step.Masses)
            {
                csv.Append(Cell(mass.Owner.Value)).Append(',').Append(Cell(mass.Primitive.Value));
                foreach(double? value in new double?[]{mass.StartSeconds,mass.EndSeconds,mass.StartCelsius,mass.EndCelsius,
                    mass.HeldEndpointElectricalPowerWatts,mass.ElectricalResistanceUsedOhms,mass.ResistanceAtAcceptedEndTemperatureOhms,
                    mass.HeldInputEnergyJoules,mass.AnalyticHeldInputStorageChangeJoules,mass.AnalyticAmbientHeatJoules,
                    mass.RoundedEndpointStorageChangeJoules,mass.EndpointMinusAnalyticStorageChangeJoules,mass.HeldInputBalanceResidualJoules,
                    mass.ElectricalEndpointQuadratureWorkJoules,mass.HeldInputMinusElectricalQuadratureJoules}) csv.Append(',').Append(N(value));
                csv.Append(',').Append(B(mass.CompleteHeatTerms)).Append(',').AppendLine(B(mass.AnalyticIncrementSurvivesButTemperatureUnchanged));
            }
            return csv.ToString();
        }

        private static string LedgerCsv(TransientThermalLedger ledger)
        {
            var csv=new StringBuilder("owner,primitive,start_absolute_s,end_absolute_s,accepted_intervals,initial_degC,latest_degC,min_degC,max_degC,first_max_at_absolute_s,max_held_P_W,first_max_P_interval_end_absolute_s,known_held_input_J,known_analytic_storage_change_J,known_signed_ambient_heat_J,known_rounded_storage_change_J,known_endpoint_minus_analytic_storage_J,known_held_input_minus_electrical_quadrature_J,known_held_input_balance_residual_J,unavailable_input_terms,unavailable_storage_terms,unavailable_ambient_terms,unavailable_rounded_storage_terms,unavailable_electrical_comparisons,rounded_away_temperature_intervals\n");
            if(ledger==null) return csv.ToString();
            foreach(var mass in ledger.Masses)
            {
                csv.Append(Cell(mass.Owner.Value)).Append(',').Append(Cell(mass.Primitive.Value)).Append(',')
                    .Append(N(mass.StartSeconds)).Append(',').Append(N(mass.EndSeconds)).Append(',').Append(mass.AcceptedIntervalCount.ToString(CultureInfo.InvariantCulture));
                foreach(double? value in new double?[]{mass.InitialCelsius,mass.LatestCelsius,mass.MinimumCelsius,mass.MaximumCelsius,
                    mass.FirstMaximumAtSeconds,mass.MaximumHeldEndpointPowerWatts,mass.FirstMaximumPowerIntervalEndSeconds,
                    mass.KnownHeldInputEnergyJoules,mass.KnownAnalyticStorageChangeJoules,mass.KnownAmbientHeatJoules,mass.KnownRoundedStorageChangeJoules,
                    mass.KnownEndpointMinusAnalyticStorageChangeJoules,mass.KnownHeldInputMinusElectricalQuadratureJoules,mass.KnownHeldInputBalanceResidualJoules}) csv.Append(',').Append(N(value));
                foreach(long count in new[]{mass.UnavailableInputTermCount,mass.UnavailableAnalyticStorageTermCount,mass.UnavailableAmbientTermCount,
                    mass.UnavailableRoundedStorageTermCount,mass.UnavailableElectricalComparisonCount,mass.RoundedAwayTemperatureIncrementIntervalCount})
                    csv.Append(',').Append(count.ToString(CultureInfo.InvariantCulture));
                csv.AppendLine();
            }
            return csv.ToString();
        }
    }
}
