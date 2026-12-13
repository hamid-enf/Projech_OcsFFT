using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using System.Text.Json;

namespace Enf.OcsFFT.Core.Lab.Analysis
{
    public static class BenchElectricalHistoryExport
    {
        public static IReadOnlyDictionary<string,string> Create(BenchElectricalTargetHistory history)
        {
            if(history==null) throw new ArgumentNullException(nameof(history));
            var cadence=new BenchElectricalMotionCadence(history);
            var plot=new BenchElectricalHistoryPlot(history);
            var files=new SortedDictionary<string,string>(StringComparer.Ordinal)
            {
                ["selected-publications.csv"]=Csv(history),
                ["selected-publications.txt"]=history.ToText(),
                ["selected-publications.json"]=Json(history,cadence),
                ["symbolic-motion-cadence.txt"]=cadence.ToText(),
                ["observed-voltage-range.txt"]=new BenchElectricalObservedRange(history,true).ToText(),
                ["observed-current-range.txt"]=new BenchElectricalObservedRange(history,false).ToText(),
                ["symbolic-motion-cadence.csv"]=CadenceCsv(cadence),
                ["accepted-publication-dots.svg"]=plot.Svg(),
                ["README.txt"]=Readme(history,plot)
            };
            return new System.Collections.ObjectModel.ReadOnlyDictionary<string,string>(files);
        }
        private static string Csv(BenchElectricalTargetHistory history)
        {
            var text=new StringBuilder("publication,segment,accepted_s,target_present,V_A_minus_B_V,I_A_to_B_A,voltage_available,current_determined,orientation,symbolic_period_s,symbolic_phase,last_accepted_before_fault,boundary_reason,qualification\n");
            foreach(var sample in history.Samples)
            {
                text.Append(sample.Publication.ToString(CultureInfo.InvariantCulture)).Append(',');
                text.Append(sample.Segment.ToString(CultureInfo.InvariantCulture)).Append(',');
                text.Append(N(sample.PhysicalSeconds)).Append(',').Append(B(sample.Present)).Append(',');
                text.Append(N(sample.Item?.VoltageVolts)).Append(',').Append(N(sample.Item?.CurrentAmps)).Append(',');
                text.Append(B(sample.Item?.VoltageVolts.HasValue==true)).Append(',').Append(B(sample.Item?.CurrentAmps.HasValue==true)).Append(',');
                text.Append(Cell(sample.Item?.Orientation)).Append(',').Append(N(sample.SymbolicPeriodSeconds)).Append(',');
                text.Append(N(sample.Phase)).Append(',').Append(B(sample.LastAcceptedBeforeFault)).Append(',');
                text.Append(Cell(sample.BoundaryReason)).Append(',').Append(Cell(sample.Item?.Qualification)).Append('\n');
            }
            return text.ToString();
        }
        private static string Json(BenchElectricalTargetHistory history,BenchElectricalMotionCadence cadence)
        {
            var rows=new List<object>();
            foreach(var sample in history.Samples)
            {
                rows.Add(new
                {
                    publication=sample.Publication,
                    segment=sample.Segment,
                    acceptedPhysicalSeconds=sample.PhysicalSeconds,
                    targetPresent=sample.Present,
                    voltageVolts=sample.Item?.VoltageVolts,
                    currentAmps=sample.Item?.CurrentAmps,
                    orientation=sample.Item?.Orientation,
                    symbolicPeriodSeconds=sample.SymbolicPeriodSeconds,
                    symbolicPhase=sample.Phase,
                    sample.LastAcceptedBeforeFault,
                    sample.BoundaryReason,
                    qualification=sample.Item?.Qualification
                });
            }
            return JsonSerializer.Serialize(new
            {
                format="Circuit Laboratory selected target original display publications",
                version=1,
                simulated=true,
                sourceKind="accepted transient publications, not every solver step",
                targetKind=history.Kind.ToString(),
                targetId=history.Id,
                history.EvictedPublications,
                history.AwaitingPublication,
                history.LastInterruption,
                history.MissingTargets,
                history.UnknownCurrents,
                history.UnavailableVoltages,
                capacity=BenchElectricalVisualHistory.Capacity,
                observedVoltageRange=new BenchElectricalObservedRange(history,true).Metadata(),
                observedCurrentRange=new BenchElectricalObservedRange(history,false).Metadata(),
                cadence=new
                {
                    arrowsPerRoute=BenchElectricalMotionCadence.ArrowsPerTarget,
                    scope="Symbolic accepted-time mapping only. Actual visibility/reduced-motion preference is captured separately, not inferred from cadence.",
                    cadence.ComparableIntervals,
                    cadence.AmbiguousIntervals,
                    cadence.StationaryMarkerSets,
                    cadence.DirectionChanges,
                    cadence.BoundaryIntervals,
                    cadence.MinimumPositiveIntervalSeconds,
                    cadence.MaximumPositiveIntervalSeconds,
                    cadence.Summary
                },
                interpolation=false,
                resampling=false,
                extrapolation=false,
                rawWaveform=false,
                frequencyEstimate=false,
                currentIntegration=false,
                toleranceAcceptance=false,
                renderGeometryIncluded=false,
                scopeBandwidthClaim=false,
                rows
            },new JsonSerializerOptions {WriteIndented=true});
        }
        private static string CadenceCsv(BenchElectricalMotionCadence cadence)
        {
            var text=new StringBuilder("publication,segment,accepted_s,delta_s,symbolic_cycles,identical_marker_spacings,apparent_signed_path_fraction,relation,explanation\n");
            foreach(var pair in cadence.Intervals)
            {
                text.Append(pair.Publication.ToString(CultureInfo.InvariantCulture)).Append(',');
                text.Append(pair.Segment.ToString(CultureInfo.InvariantCulture)).Append(',');
                text.Append(N(pair.PhysicalSeconds)).Append(',').Append(N(pair.DeltaSeconds)).Append(',');
                text.Append(N(pair.SymbolicCycles)).Append(',').Append(N(pair.MarkerSpacings)).Append(',');
                text.Append(N(pair.ApparentSignedPathFraction)).Append(',').Append(Cell(pair.Relation.ToString())).Append(',');
                text.Append(Cell(pair.Explanation)).Append('\n');
            }
            return text.ToString();
        }
        private static string Readme(BenchElectricalTargetHistory history,BenchElectricalHistoryPlot plot)
        {
            var text=new StringBuilder();
            text.AppendLine("ORIGINAL ELECTRICAL DISPLAY PUBLICATIONS — not a waveform or pass certificate");
            text.AppendLine(history.Summary());
            text.AppendLine("The export pins one selected component/jumper/lead's retained accepted display observations. The history is bounded, may start after prior records were evicted, and is not the raw scope channel record, a saved solver restart or a record of every accepted integration step. Nothing in this export runs or advances a solver.");
            text.AppendLine("Dots are placed at actual accepted physical timestamps with separate linear V and I axes. Each dot stands alone. No connecting line, interpolation, hold-last-value, synthetic initial sample, averaging or decimation envelope was generated. Exact-zero known observations lie on the zero axis; unavailable/absent observations are crosses below the axis. A single retained publication is centered horizontally, not assigned a fabricated time span.");
            text.AppendLine(plot.VoltageAxisLabel);
            text.AppendLine(plot.CurrentAxisLabel);
            text.AppendLine("Autoscale describes this retained publication subset only. It does not estimate true circuit peaks between publications, device ratings, measurement uncertainty or the reference scale used by 3D glyphs. Null/blank values mean unknown/unavailable; target_present=false means that target had no item at that publication. Neither means zero.");
            text.AppendLine("Global graphics OFF and publication refusals mark a segment interruption. On re-enable, an equal-time remap replaces the existing sample rather than adding a time observation; the pending gap remains until a later accepted timestamp arrives. Segment boundaries are drawn as separators, not physical source edges. Even uninterrupted segments can skip many physical solver steps.");
            text.AppendLine("Cadence compares symbolic marker sets, not electrical frequency. Three identical arrows repeat after one-third of a symbolic cycle. Large publication intervals can make them seem stationary or backwards even as accepted physical time increases. Always use signed current/arrowhead orientation, not apparent particle velocity. Stationary reduced-motion and static DC modes are intentional.");
            text.AppendLine("A DC point has no timed history row, timestamp or moving phase in this export. Use the separate original DC frame report. History resets on trajectory invalidation/edit, so comparisons never bridge circuit topologies as if they were one physical evolution.");
            text.AppendLine("CSV string fields are literal quoted text; import them as text in spreadsheet software. SVG/XML labels are escaped. Files are pinned before the save dialog and do not update while being written. No owner observation, Windows rendering check, frequency/bandwidth validation or readiness verdict is implied.");
            return text.ToString();
        }
        private static string N(double? value)
        {
            return value?.ToString("G17",CultureInfo.InvariantCulture)??"";
        }
        private static string B(bool value)
        {
            return value?"true":"false";
        }
        private static string Cell(string value)
        {
            return "\""+(value??"").Replace("\"","\"\"")+"\"";
        }
    }
}
