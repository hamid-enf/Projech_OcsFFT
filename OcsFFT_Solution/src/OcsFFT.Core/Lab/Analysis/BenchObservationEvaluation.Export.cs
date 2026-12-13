using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace Enf.OcsFFT.Core.Lab.Analysis
{
    public sealed partial class BenchObservationEvaluation
    {
        public string ToText()
        {
            var text=new StringBuilder();
            text.AppendLine(Summary);
            text.Append("Pinned local trajectory label: ").AppendLine(TrajectoryLabel);
            text.AppendLine("A trajectory label identifies this local review only, not a reproducible circuit/source/probe configuration fingerprint.");
            text.AppendLine();
            text.AppendLine(Rule.Describe());
            text.AppendLine("COVERAGE");
            text.Append("Retained publications outside interval (excluded): ").AppendLine(I(OutsideInterval));
            text.Append("Interval publications: ").AppendLine(I(Points.Count));
            text.Append("Comparable known points: ").AppendLine(I(KnownPoints));
            text.Append("Within inclusive signed limits: ").AppendLine(I(WithinPoints));
            text.Append("Observed violations: ").AppendLine(I(ViolatingPoints));
            text.Append("Absent targets: ").AppendLine(I(AbsentPoints));
            text.Append("Unknown requested quantities: ").AppendLine(I(UnknownPoints));
            text.Append("Orientation mismatches: ").AppendLine(I(OrientationMismatches));
            text.Append("Fault-marked endpoints: ").AppendLine(I(FaultMarkedPoints));
            text.Append("Display segment changes: ").AppendLine(I(DisplaySegmentChanges));
            text.Append("Excessive adjacent publication gaps: ").AppendLine(I(ExcessivePublicationGaps));
            text.Append("Largest adjacent publication separation: ").Append(N(LargestPublicationGapSeconds)).AppendLine(" s");
            text.Append("Exact start retained: ").AppendLine(StartObservedExactly.ToString());
            text.Append("Exact end retained: ").AppendLine(EndObservedExactly.ToString());
            text.Append("Evicted history publications: ").AppendLine(History.EvictedPublications.ToString(CultureInfo.InvariantCulture));
            text.Append("Awaiting new publication: ").AppendLine(History.AwaitingPublication.ToString());
            if(History.LastInterruption!=null)
                text.Append("Last interruption: ").AppendLine(History.LastInterruption);
            foreach(string issue in CoverageIssues)
                text.Append("COVERAGE ISSUE: ").AppendLine(issue);
            text.AppendLine();
            AppendPoint(text,"Earliest observed violation",FirstViolation);
            AppendPoint(text,"Earliest comparable retained minimum",MinimumPoint);
            AppendPoint(text,"Earliest comparable retained maximum",MaximumPoint);
            text.AppendLine();
            text.AppendLine("INTERPRETATION BOUNDARIES");
            text.AppendLine("ObservedViolation means at least one original comparable endpoint lies outside the explicit user limits; it does not locate a crossing, determine duration outside limits, or prove the overall run failed numerically. Coverage issues remain visible even when a violating point exists.");
            text.AppendLine("RetainedPointsWithinLimits means only that these original retained display publications met the user limits and explicit coverage policy. It is not a continuous-signal pass, all-solver-step check, scope acquisition check, manufacturer compliance, hardware result, thermal qualification or whole-laboratory acceptance.");
            text.AppendLine("Inconclusive is not pass and not zero. Missing targets, quantities, changed orientation, interrupted/evicted history, insufficient points, missing exact endpoints and fault-marked endpoints cannot silently disappear into a successful result.");
            text.AppendLine("Even adequate adjacent publication separation under the user policy proves no bandwidth, anti-aliasing, continuous peak/RMS, integrated energy, dwell time or crossing count. Display publication cadence is not an integration clock or an acquisition sample rate.");
            text.AppendLine("Limits are inclusive, signed and expressed in V or A. No implicit rounding tolerance, nominal-value estimate, absolute-value transform, manufacturer calibration or automatically extracted datasheet limit is applied. Numeric margin overflow is unavailable, not a rounded or saturated value.");
            text.AppendLine("Pinning, inspecting, charting and exporting never advance simulation time, mutate the circuit, toggle graphics, change source/probe settings, alter a reference library or overwrite a solver result.");
            return text.ToString();
        }

        private static void AppendPoint(StringBuilder text,string label,BenchObservationPoint point)
        {
            text.Append(label).Append(": ");
            if(point==null)
            {
                text.AppendLine("unavailable / no comparable point");
                return;
            }
            text.Append("publication #").Append(point.Publication).Append("; accepted t=").Append(N(point.AcceptedSeconds));
            text.Append(" s; value ").Append(N(point.Value)).Append("; state ").AppendLine(point.State.ToString());
            text.Append("Original orientation: ").AppendLine(point.Sample.Item?.Orientation??"target absent");
            text.Append("Original qualification: ").AppendLine(point.Sample.Item?.Qualification??"target absent");
        }

        public string PointsCsv()
        {
            var text=new StringBuilder("publication,segment,accepted_s,state,value,unit,lower_margin,upper_margin,comparable,orientation,last_accepted_before_fault,boundary_reason,qualification\n");
            foreach(var point in Points)
            {
                text.Append(point.Publication.ToString(CultureInfo.InvariantCulture)).Append(',');
                text.Append(point.Sample.Segment.ToString(CultureInfo.InvariantCulture)).Append(',');
                text.Append(Numeric(point.AcceptedSeconds)).Append(',');
                text.Append(Cell(point.State.ToString())).Append(',');
                text.Append(Numeric(point.Value)).Append(',').Append(Cell(Rule.Unit)).Append(',');
                text.Append(Numeric(point.LowerMargin)).Append(',').Append(Numeric(point.UpperMargin)).Append(',');
                text.Append(point.Comparable?"true":"false").Append(',');
                text.Append(Cell(point.Sample.Item?.Orientation)).Append(',');
                text.Append(point.Sample.LastAcceptedBeforeFault?"true":"false").Append(',');
                text.Append(Cell(point.Sample.BoundaryReason)).Append(',');
                text.Append(Cell(point.Sample.Item?.Qualification)).Append('\n');
            }
            return text.ToString();
        }

        public string ResultJson()
        {
            var rows=new List<object>();
            foreach(var point in Points)
            {
                rows.Add(new
                {
                    publication=point.Publication,
                    segment=point.Sample.Segment,
                    acceptedSeconds=point.AcceptedSeconds,
                    state=point.State.ToString(),
                    value=point.Value,
                    lowerMargin=point.LowerMargin,
                    upperMargin=point.UpperMargin,
                    comparable=point.Comparable,
                    orientation=point.Sample.Item?.Orientation,
                    lastAcceptedBeforeFault=point.Sample.LastAcceptedBeforeFault,
                    boundaryReason=point.Sample.BoundaryReason,
                    qualification=point.Sample.Item?.Qualification
                });
            }
            return JsonSerializer.Serialize(new
            {
                schemaVersion=1,
                evidenceKind="original_display_publications_only",
                trajectoryLabel=TrajectoryLabel,
                ruleSha256=Rule.Sha256,
                outcome=Outcome.ToString(),
                summary=Summary,
                outsideInterval=OutsideInterval,
                knownPoints=KnownPoints,
                withinPoints=WithinPoints,
                violatingPoints=ViolatingPoints,
                coverageIssues=CoverageIssues,
                largestPublicationGapSeconds=LargestPublicationGapSeconds,
                startObservedExactly=StartObservedExactly,
                endObservedExactly=EndObservedExactly,
                evictedPublications=History.EvictedPublications,
                awaitingPublication=History.AwaitingPublication,
                lastInterruption=History.LastInterruption,
                continuousSignalPass=false,
                hardwarePass=false,
                manufacturerVerified=false,
                solverOrCircuitModified=false,
                points=rows
            },new JsonSerializerOptions {WriteIndented=true});
        }

        public IReadOnlyDictionary<string,string> Export()
        {
            var files=new SortedDictionary<string,string>(StringComparer.Ordinal);
            files.Add("observation-rule.json",Rule.Json);
            files.Add("observation-result.txt",ToText());
            files.Add("observation-result.json",ResultJson());
            files.Add("observation-points.csv",PointsCsv());
            files.Add("observation-points.svg",new BenchObservationPlot(this).Svg());
            foreach(var file in BenchElectricalHistoryExport.Create(History))
                files.Add("pinned-history/"+file.Key,file.Value);
            files.Add("README.txt","USER-DEFINED DISPLAY-PUBLICATION OBSERVATION CHECK\n"
                +"This export pins one selected target from a bounded original UI publication history, not the complete solver trajectory or scope acquisition.\n"
                +"See observation-result.txt for coverage issues even when there is an observed violation. Retained points within limits are not whole-run, continuous-signal, manufacturer or hardware acceptance.\n"
                +"No external files/URLs are fetched. Rule identity is normalized JSON; the full pinned original history is included separately.\n"
                +"CSV text cells in observation-points.csv have a leading apostrophe to inhibit spreadsheet formulas. JSON is the literal-string record. Missing numbers remain null or empty CSV cells.\n"
                +"No interpolated lines or generated test waveforms are included; dots are original publication endpoints and crosses are unavailable/noncomparable observations.\n");
            var hashes=new StringBuilder("sha256_utf8_text  archive_entry\n");
            foreach(var file in files)
            {
                string hash=Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(file.Value))).ToLowerInvariant();
                hashes.Append(hash).Append("  ").AppendLine(file.Key);
            }
            files.Add("text-entry-digests.txt",hashes.ToString());
            return new ReadOnlyDictionary<string,string>(files);
        }

        private static string I(int value)
        {
            return value.ToString(CultureInfo.InvariantCulture);
        }
        private static string N(double? value)
        {
            return value?.ToString("G17",CultureInfo.InvariantCulture)??"unavailable";
        }
        private static string Numeric(double? value)
        {
            return value?.ToString("G17",CultureInfo.InvariantCulture)??"";
        }
        private static string Cell(string value)
        {
            return "\"'"+(value??"").Replace("\"","\"\"")+"\"";
        }
    }
}
