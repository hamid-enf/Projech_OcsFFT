using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Globalization;
using System.Text;
using System.Text.Json;

namespace Enf.OcsFFT.Core.Lab.Solver
{
    public static class TransientThermalHistoryExport
    {
        private static string N(double value) { return double.IsFinite(value)?value.ToString("R",CultureInfo.InvariantCulture):""; }
        private static string N(double? value) { return value.HasValue?N(value.Value):""; }
        private static string T(double? value) { return value.HasValue?N(value.Value):"unavailable"; }
        private static string Cell(string value) { return "\""+(value??"").Replace("\"","\"\"")+"\""; }

        public static string Describe(TransientThermalHistoryQuery query)
        {
            if(query==null) throw new ArgumentNullException(nameof(query));
            var text=new StringBuilder("PINNED ORIGINAL THERMAL ENDPOINT QUERY\n");
            text.AppendLine("Requested absolute ["+N(query.RequestedStartSeconds)+", "+N(query.RequestedEndSeconds)+"] s");
            text.AppendLine("Retained original span ["+N(query.Snapshot.StartSeconds)+", "+N(query.Snapshot.EndSeconds)+"] s; dropped oldest records="+query.Snapshot.DroppedOldestRecordCount);
            text.AppendLine("Original records selected="+query.SelectedOriginalRecordCount+"; actual selected endpoints ["+T(query.FirstSelectedEndpointSeconds)+", "+T(query.LastSelectedEndpointSeconds)+"] s");
            text.AppendLine("Whole requested time retained="+query.WholeRequestedTimeRetained+"; leading/trailing gaps to selected endpoints="+T(query.LeadingGapToFirstOriginalEndpointSeconds)+" / "+T(query.TrailingGapFromLastOriginalEndpointSeconds)+" s");
            text.AppendLine("Complete included held-input intervals="+query.CompleteIncludedIntervalCount+"; complete included duration="+N(query.CompleteIncludedIntervalDurationSeconds)+" s; partial/unretained-start overlaps excluded="+query.OverlappingButNotWhollyIncludedIntervalCount);
            foreach(var mass in query.Masses)
            {
                text.AppendLine(mass.Owner+": "+mass.OriginalEndpointCount+" endpoints; actual min="+N(mass.MinimumAcceptedCelsius)+" °C at "+N(mass.FirstMinimumWitnessSeconds)+" s; max="+N(mass.MaximumAcceptedCelsius)+" °C at "+N(mass.FirstMaximumWitnessSeconds)+" s");
                text.AppendLine("  complete-interval known input="+T(mass.KnownHeldInputEnergyJoules)+" J; analytic storage change="+T(mass.KnownAnalyticStorageChangeJoules)+" J; signed ambient transfer="+T(mass.KnownSignedAmbientHeatJoules)+" J; rounded storage change="+T(mass.KnownRoundedEndpointStorageChangeJoules)+" J");
                text.AppendLine("  unavailable input/storage/ambient terms="+mass.UnavailableInputTermCount+" / "+mass.UnavailableStorageTermCount+" / "+mass.UnavailableAmbientTermCount);
            }
            text.AppendLine(query.Interpretation);
            text.AppendLine(query.Snapshot.Interpretation);
            return text.ToString();
        }

        public static IReadOnlyDictionary<string,string> Create(TransientThermalHistoryQuery query)
        {
            if(query==null) throw new ArgumentNullException(nameof(query));
            string metadata=JsonSerializer.Serialize(new
            {
                format="Circuit Laboratory original accepted thermal history query",
                formatVersion=1,
                simulated=true,
                query.RequestedStartSeconds,
                query.RequestedEndSeconds,
                query.FirstSelectedEndpointSeconds,
                query.LastSelectedEndpointSeconds,
                query.SelectedOriginalRecordCount,
                query.CompleteIncludedIntervalCount,
                query.OverlappingButNotWhollyIncludedIntervalCount,
                query.CompleteIncludedIntervalDurationSeconds,
                query.WholeRequestedTimeRetained,
                query.LeadingGapToFirstOriginalEndpointSeconds,
                query.TrailingGapFromLastOriginalEndpointSeconds,
                query.Masses,
                retainedRecord=new
                {
                    query.Snapshot.StartSeconds,
                    query.Snapshot.EndSeconds,
                    query.Snapshot.RecordCapacity,
                    query.Snapshot.RetainedRecordCount,
                    query.Snapshot.MassCount,
                    query.Snapshot.TotalAcceptedRecordCount,
                    query.Snapshot.DroppedOldestRecordCount,
                    query.Snapshot.IncludesInitialState,
                    query.Snapshot.Interpretation
                },
                query.Interpretation,
                includesInterpolatedTemperatures=false,
                includesProratedBoundaryHeat=false,
                includesDroppedTrajectory=false,
                includesWholeSessionHeatLedger=false,
                includesCircuitReplay=false,
                nullMeaning="No included interval or an unrepresentable known sum; per-mass unavailable counters and included interval counts qualify the evidence."
            },new JsonSerializerOptions {WriteIndented=true});
            return new ReadOnlyDictionary<string,string>(new Dictionary<string,string>
            {
                {"thermal-history-query.json",metadata},
                {"thermal-history-query.txt",Describe(query)},
                {"selected-original-thermal-endpoints.csv",EndpointsCsv(query)},
                {"complete-included-thermal-intervals.csv",IntervalsCsv(query)},
                {"thermal-history-mass-summary.csv",SummaryCsv(query)}
            });
        }

        private static string EndpointsCsv(TransientThermalHistoryQuery query)
        {
            var csv=new StringBuilder("absolute_s,owner,primitive,accepted_temperature_degC,ambient_degC,solved_endpoint_R_ohm,R_at_accepted_temperature_ohm,solved_endpoint_power_W,thermal_energy_relative_to_ambient_J,endpoint_signed_mass_to_ambient_W\n");
            foreach(var record in query.Snapshot.Records)
            {
                if(record.PhysicalSeconds<query.RequestedStartSeconds||record.PhysicalSeconds>query.RequestedEndSeconds) continue;
                foreach(var state in record.States)
                {
                    csv.Append(N(record.PhysicalSeconds)).Append(',').Append(Cell(state.Owner.Value)).Append(',').Append(Cell(state.Primitive.Value));
                    foreach(double? value in new double?[]{state.TemperatureCelsius,state.AmbientCelsius,state.ElectricalResistanceUsedAtThisEndpointOhms,
                        state.ResistanceAtAcceptedTemperatureOhms,state.ElectricalEndpointPowerWatts,state.ThermalEnergyRelativeToAmbientJoules,state.InstantaneousMassToAmbientWatts}) csv.Append(',').Append(N(value));
                    csv.AppendLine();
                }
            }
            return csv.ToString();
        }

        private static string IntervalsCsv(TransientThermalHistoryQuery query)
        {
            var csv=new StringBuilder("owner,primitive,start_absolute_s,end_absolute_s,start_degC,end_degC,held_endpoint_power_W,held_input_J,analytic_storage_change_J,signed_ambient_heat_J,rounded_storage_change_J,complete_heat_terms\n");
            foreach(var record in query.Snapshot.Records)
            {
                var step=record.PrecedingAcceptedInterval;
                if(step==null||step.StartSeconds<query.RequestedStartSeconds||step.EndSeconds>query.RequestedEndSeconds||step.StartSeconds<query.Snapshot.StartSeconds) continue;
                foreach(var mass in step.Masses)
                {
                    csv.Append(Cell(mass.Owner.Value)).Append(',').Append(Cell(mass.Primitive.Value));
                    foreach(double? value in new double?[]{mass.StartSeconds,mass.EndSeconds,mass.StartCelsius,mass.EndCelsius,mass.HeldEndpointElectricalPowerWatts,
                        mass.HeldInputEnergyJoules,mass.AnalyticHeldInputStorageChangeJoules,mass.AnalyticAmbientHeatJoules,mass.RoundedEndpointStorageChangeJoules}) csv.Append(',').Append(N(value));
                    csv.Append(',').AppendLine(mass.CompleteHeatTerms?"true":"false");
                }
            }
            return csv.ToString();
        }

        private static string SummaryCsv(TransientThermalHistoryQuery query)
        {
            var csv=new StringBuilder("owner,primitive,original_endpoints,complete_included_intervals,first_absolute_s,last_absolute_s,first_degC,last_degC,min_accepted_degC,max_accepted_degC,first_min_witness_absolute_s,first_max_witness_absolute_s,included_complete_interval_duration_s,known_held_input_J,known_analytic_storage_change_J,known_signed_ambient_heat_J,known_rounded_storage_change_J,unavailable_input_terms,unavailable_storage_terms,unavailable_ambient_terms\n");
            foreach(var mass in query.Masses)
            {
                csv.Append(Cell(mass.Owner.Value)).Append(',').Append(Cell(mass.Primitive.Value)).Append(',')
                    .Append(mass.OriginalEndpointCount.ToString(CultureInfo.InvariantCulture)).Append(',').Append(mass.CompleteIncludedIntervalCount.ToString(CultureInfo.InvariantCulture));
                foreach(double? value in new double?[]{mass.FirstEndpointSeconds,mass.LastEndpointSeconds,mass.FirstCelsius,mass.LastCelsius,mass.MinimumAcceptedCelsius,
                    mass.MaximumAcceptedCelsius,mass.FirstMinimumWitnessSeconds,mass.FirstMaximumWitnessSeconds,mass.IncludedHeldInputIntervalDurationSeconds,
                    mass.KnownHeldInputEnergyJoules,mass.KnownAnalyticStorageChangeJoules,mass.KnownSignedAmbientHeatJoules,mass.KnownRoundedEndpointStorageChangeJoules}) csv.Append(',').Append(N(value));
                csv.Append(',').Append(mass.UnavailableInputTermCount.ToString(CultureInfo.InvariantCulture)).Append(',')
                    .Append(mass.UnavailableStorageTermCount.ToString(CultureInfo.InvariantCulture)).Append(',').AppendLine(mass.UnavailableAmbientTermCount.ToString(CultureInfo.InvariantCulture));
            }
            return csv.ToString();
        }
    }
}
