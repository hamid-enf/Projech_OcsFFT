using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Globalization;
using System.Text;
using System.Text.Json;

namespace Enf.OcsFFT.Core.Lab.Solver
{
    public static class ScopeBoundaryNeighborhoodExport
    {
        private static string N(double value) { return value.ToString("R",CultureInfo.InvariantCulture); }
        private static string N(double? value) { return value.HasValue?N(value.Value):"unavailable"; }

        public static string Describe(ScopeBoundaryNeighborhood report)
        {
            if(report==null) throw new ArgumentNullException(nameof(report));
            var text=new StringBuilder();
            text.AppendLine("RAW RECEIVER BOUNDARY NEIGHBORHOOD · not a fitted step response");
            text.AppendLine("Captured receipt: "+report.Request.EventId+" · "+report.Request.Kind+" · receiver CH"+report.Request.Channel);
            text.AppendLine("Boundary absolute t="+N(report.BoundaryAbsoluteSeconds)+" s; captured relative t="+N(report.BoundaryRelativeSeconds)+" s");
            text.AppendLine("Acknowledgement: "+report.AcknowledgementState+"; first later accepted sample absolute="+N(report.AcknowledgedLaterSampleAbsoluteSeconds)+" s");
            text.AppendLine("Requested relative interval ["+N(report.RequestedLeftRelativeSeconds)+", "+N(report.RequestedRightRelativeSeconds)+"] s");
            text.AppendLine("Original samples: "+report.WindowSampleCount+"; left-inclusive="+report.LeftInclusiveWindowSampleCount+"; strictly later="+report.StrictlyLaterWindowSampleCount+"; "+report.Status);
            text.AppendLine("Actual selected raw span: "+N(report.ActualFirstRelativeSeconds)+" to "+N(report.ActualLastRelativeSeconds)+" s");
            text.AppendLine("Requested pre-time wholly retained: "+report.WholeRequestedPreTimeRetained+"; post-time wholly retained: "+report.WholeRequestedPostTimeRetained);
            AppendWitness(text,"Nearest strictly before in full record",report.NearestStrictBeforeInRecord);
            AppendWitness(text,"Exact stored boundary sample",report.ExactBoundarySample);
            AppendWitness(text,"Nearest strictly after in full record",report.NearestStrictAfterInRecord);
            text.AppendLine("Nearest pre lead="+N(report.NearestPreSampleLeadSeconds)+" s; post delay="+N(report.NearestPostSampleDelaySeconds)+" s; strict straddling gap="+N(report.StraddlingSampleGapSeconds)+" s");
            AppendStatistics(text,"Left-inclusive selected samples",report.LeftInclusiveStatistics);
            AppendStatistics(text,"Strictly later selected samples",report.StrictlyLaterStatistics);
            text.AppendLine(report.Interpretation);
            text.AppendLine(new ScopeBoundaryNeighborhoodContext(report).Describe());
            text.AppendLine(new ScopeBoundarySamplingCoverage(report).Describe());
            return text.ToString();
        }

        private static void AppendWitness(StringBuilder text,string label,ScopeBoundaryRawWitness witness)
        {
            if(witness==null) { text.AppendLine(label+": unavailable"); return; }
            text.AppendLine(label+": "+N(witness.CapturedRelativeSeconds)+" rel s, "+N(witness.ReceiverVolts)+" V; inside requested window="+witness.InsideRequestedWindow);
        }

        private static void AppendStatistics(StringBuilder text,string label,ScopeRawRecordStatistics statistics)
        {
            if(statistics==null) { text.AppendLine(label+": fewer than two original samples; moments unavailable"); return; }
            text.AppendLine(label+": "+statistics.SampleCount+" samples; actual integrated duration="+N(statistics.DurationSeconds)+" s");
            text.AppendLine("  min="+N(statistics.MinimumVolts)+" V at "+N(statistics.MinimumAtSeconds)+" rel s; max="+N(statistics.MaximumVolts)+" V at "+N(statistics.MaximumAtSeconds)+" rel s");
            text.AppendLine("  physical-time mean="+N(statistics.MeanVolts)+" V; RMS="+N(statistics.RmsVolts)+" V; AC RMS="+N(statistics.AcRmsVolts)+" V");
            text.AppendLine("  accepted raw spacing min="+N(statistics.MinimumStepSeconds)+" s; max="+N(statistics.MaximumStepSeconds)+" s");
        }

        public static IReadOnlyDictionary<string,string> Create(ScopeBoundaryNeighborhood report)
        {
            if(report==null) throw new ArgumentNullException(nameof(report));
            var metadata=new
            {
                format="Circuit Laboratory captured raw receiver boundary neighborhood",
                formatVersion=1,
                report.Request,
                status=report.Status.ToString(),
                report.BoundaryAbsoluteSeconds,
                report.BoundaryRelativeSeconds,
                report.AcknowledgedLaterSampleAbsoluteSeconds,
                report.AcknowledgedLaterSampleRelativeSeconds,
                report.AcknowledgementState,
                report.RequestedLeftRelativeSeconds,
                report.RequestedRightRelativeSeconds,
                report.ActualFirstRelativeSeconds,
                report.ActualLastRelativeSeconds,
                report.WholeRequestedPreTimeRetained,
                report.WholeRequestedPostTimeRetained,
                report.WindowSampleCount,
                report.LeftInclusiveWindowSampleCount,
                report.StrictlyLaterWindowSampleCount,
                report.NearestStrictBeforeInRecord,
                report.ExactBoundarySample,
                report.NearestStrictAfterInRecord,
                report.NearestPreSampleLeadSeconds,
                report.NearestPostSampleDelaySeconds,
                report.StraddlingSampleGapSeconds,
                leftInclusive=StatisticsMetadata(report.LeftInclusiveStatistics),
                strictlyLater=StatisticsMetadata(report.StrictlyLaterStatistics),
                report.Interpretation,
                storedLawContext=new ScopeBoundaryNeighborhoodContext(report),
                originalSamplingCoverage=new ScopeBoundarySamplingCoverage(report),
                actualSamplesOnly=true,
                includesInterpolatedEndpoints=false,
                includesCircuitReplay=false,
                includesOtherChannels=false,
                capturedTitle=report.CapturedFrame.Status,
                capturedTriggerAbsoluteSeconds=report.CapturedFrame.TriggerAbsoluteSeconds
            };
            var files=new Dictionary<string,string>
            {
                {"boundary-neighborhood.json",JsonSerializer.Serialize(metadata,new JsonSerializerOptions {WriteIndented=true})},
                {"boundary-neighborhood.txt",Describe(report)},
                {"selected-original-receiver-samples.csv",SamplesCsv(report)},
                {"nearest-original-witnesses.csv",WitnessesCsv(report)},
                {"stored-law-context.csv",new ScopeBoundaryNeighborhoodContext(report).ToCsv()},
                {"original-sampling-coverage.txt",new ScopeBoundarySamplingCoverage(report).Describe()},
                {"accepted-event-receipts.csv",TransientScheduleReport.AppliedCsv(report.CapturedFrame.ScheduledEvents)},
                {"accepted-generator-boundaries.csv",GeneratorBoundaryReport.AcceptedCsv(report.CapturedFrame.GeneratorBoundaries)}
            };
            return new ReadOnlyDictionary<string,string>(files);
        }

        private static object StatisticsMetadata(ScopeRawRecordStatistics statistics)
        {
            if(statistics==null) return null;
            return new
            {
                statistics.SampleCount,
                statistics.StartSeconds,
                statistics.EndSeconds,
                statistics.DurationSeconds,
                statistics.MinimumVolts,
                statistics.MaximumVolts,
                statistics.MinimumAtSeconds,
                statistics.MaximumAtSeconds,
                statistics.FirstVolts,
                statistics.LastVolts,
                statistics.MeanVolts,
                statistics.RmsVolts,
                statistics.AcRmsVolts,
                integralVoltSeconds=FiniteOrNull(statistics.IntegralVoltSeconds),
                statistics.MinimumStepSeconds,
                statistics.MaximumStepSeconds,
                statistics.HasUniformSpacing,
                statistics.UniformSampleRateHz,
                interpretation="Time-weighted piecewise-linear moments only between actual selected sample times; not padded to request edges or across the boundary gap."
            };
        }

        private static double? FiniteOrNull(double value) { return double.IsFinite(value)?value:(double?)null; }
        private static string SamplesCsv(ScopeBoundaryNeighborhood report)
        {
            var csv=new StringBuilder("captured_relative_s,offset_from_boundary_s,receiver_volts,side\n");
            var time=report.WindowTime;
            var volts=report.WindowVolts;
            for(int i=0;i<time.Length;i++)
            {
                double offset=time[i]-report.BoundaryRelativeSeconds;
                csv.Append(N(time[i])).Append(',').Append(N(offset)).Append(',').Append(N(volts[i])).Append(',');
                csv.AppendLine(offset<0?"strictly_before":offset==0?"exact_boundary":"strictly_after");
            }
            return csv.ToString();
        }

        private static string WitnessesCsv(ScopeBoundaryNeighborhood report)
        {
            var csv=new StringBuilder("witness,available,captured_relative_s,receiver_volts,inside_requested_window\n");
            AppendWitnessCsv(csv,"nearest_strict_before_in_full_record",report.NearestStrictBeforeInRecord);
            AppendWitnessCsv(csv,"exact_stored_boundary_sample",report.ExactBoundarySample);
            AppendWitnessCsv(csv,"nearest_strict_after_in_full_record",report.NearestStrictAfterInRecord);
            return csv.ToString();
        }

        private static void AppendWitnessCsv(StringBuilder csv,string name,ScopeBoundaryRawWitness witness)
        {
            csv.Append(name).Append(',');
            if(witness==null) { csv.AppendLine("false,,,"); return; }
            csv.Append("true,").Append(N(witness.CapturedRelativeSeconds)).Append(',').Append(N(witness.ReceiverVolts))
                .Append(',').AppendLine(witness.InsideRequestedWindow?"true":"false");
        }
    }
}
