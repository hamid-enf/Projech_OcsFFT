using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using System.Text.Json;

namespace Enf.OcsFFT.Core.Lab.Solver
{
    /// <summary>Portable independent range geometry. This schema cannot be
    /// mistaken for a uniformly sampled waveform with a sample rate.</summary>
    public static class ScopeHistoryBandExport
    {
        public static string BandsCsv(ScopeHistoryWindow window)
        {
            Require(window);
            var csv=new StringBuilder("channel,bucket_start_absolute_s,bucket_end_absolute_s,min_V,max_V,accepted_intervals,coarsened\n");
            foreach(int channel in Channels(window))
                foreach(var band in window.RangeBands(channel).Bands)
                    csv.Append(channel.ToString(CultureInfo.InvariantCulture)).Append(',')
                        .Append(N(band.StartAbsoluteSeconds)).Append(',').Append(N(band.EndAbsoluteSeconds)).Append(',')
                        .Append(N(band.MinimumVolts)).Append(',').Append(N(band.MaximumVolts)).Append(',')
                        .Append(band.AcceptedIntervalCount.ToString(CultureInfo.InvariantCulture)).Append(',')
                        .Append(band.IsCoarsened?"true":"false").Append('\n');
            return csv.ToString();
        }

        public static string ProjectionCsv(ScopeFrame frame)
        {
            if(frame==null||!frame.Ok||!frame.IsHistorySummary) throw new ArgumentException("A retained-history frame is required.");
            var window=frame.HistoryWindow;
            var csv=new StringBuilder("channel,bucket_start_absolute_s,bucket_end_absolute_s,captured_display_lower_V,captured_display_upper_V,intersects_voltage_display,left_fraction,right_fraction,lower_fraction,upper_fraction,time_clipped,voltage_clipped\n");
            foreach(int channel in Channels(window))
            {
                Enf.OcsFFT.Core.Lab.Domain.ScopeChannelSettings settings;
                if(!frame.ChannelSettings.TryGetValue(channel,out settings)) continue;
                var range=Enf.OcsFFT.Core.Lab.Domain.ScopeVoltageDisplayRange.FromSettings(settings);
                foreach(var band in window.RangeBands(channel).Bands)
                {
                    ScopeHistoryBandProjection projected;
                    bool intersects=band.TryProject(window.StartSeconds,window.EndSeconds,range.LowerVolts,range.UpperVolts,out projected);
                    csv.Append(channel.ToString(CultureInfo.InvariantCulture)).Append(',').Append(N(band.StartAbsoluteSeconds)).Append(',')
                        .Append(N(band.EndAbsoluteSeconds)).Append(',').Append(N(range.LowerVolts)).Append(',')
                        .Append(N(range.UpperVolts)).Append(',').Append(intersects?"true":"false");
                    if(intersects)
                        csv.Append(',').Append(N(projected.LeftFraction)).Append(',').Append(N(projected.RightFraction)).Append(',')
                            .Append(N(projected.LowerFraction)).Append(',').Append(N(projected.UpperFraction)).Append(',')
                            .Append(projected.TimeClipped?"true":"false").Append(',').Append(projected.VoltageClipped?"true":"false");
                    else csv.Append(",,,,,,");
                    csv.Append('\n');
                }
            }
            return csv.ToString();
        }

        public static IReadOnlyDictionary<string,string> QueryFiles(ScopeHistoryIntervalQuery query)
        {
            if(query==null) throw new ArgumentNullException(nameof(query));
            var intersections=new StringBuilder("bucket_start_absolute_s,bucket_end_absolute_s,overlap_start_absolute_s,overlap_end_absolute_s,accepted_intervals,entire_bucket_requested,partial_bucket_moments_known\n");
            foreach(var item in query.Intersections)
                intersections.Append(N(item.BucketStartSeconds)).Append(',').Append(N(item.BucketEndSeconds)).Append(',')
                    .Append(N(item.OverlapStartSeconds)).Append(',').Append(N(item.OverlapEndSeconds)).Append(',')
                    .Append(item.AcceptedIntervalCount.ToString(CultureInfo.InvariantCulture)).Append(',')
                    .Append(item.EntireBucketRequested?"true":"false").Append(',').Append(item.PartialBucketMomentsKnown?"true":"false").Append('\n');
            var statistics=new StringBuilder("channel,complete_bucket_start_absolute_s,complete_bucket_end_absolute_s,accepted_intervals,min_V,min_at_absolute_s,max_V,max_at_absolute_s,time_mean_V,time_RMS_V,time_AC_RMS_V\n");
            var channels=new List<int>(query.CompleteBucketStatistics.Keys);
            channels.Sort();
            foreach(int channel in channels)
            {
                var summary=query.CompleteBucketStatistics[channel];
                statistics.Append(channel.ToString(CultureInfo.InvariantCulture)).Append(',').Append(N(summary.StartSeconds)).Append(',')
                    .Append(N(summary.EndSeconds)).Append(',').Append(summary.IntervalCount.ToString(CultureInfo.InvariantCulture));
                foreach(double value in new[]{summary.MinimumVolts,summary.MinimumAtSeconds,summary.MaximumVolts,summary.MaximumAtSeconds,
                    summary.MeanVolts,summary.RmsVolts,summary.AcRmsVolts}) statistics.Append(',').Append(N(value));
                statistics.Append('\n');
            }
            string metadata=JsonSerializer.Serialize(new
            {
                format="Circuit Laboratory retained history interval query",
                formatVersion=1,
                simulated=true,
                query.RequestedStartSeconds,
                query.RequestedEndSeconds,
                query.RetainedStartSeconds,
                query.RetainedEndSeconds,
                query.RequestedDurationSeconds,
                query.RetainedDurationSeconds,
                query.OverlapDurationSeconds,
                query.RequestedCoverageFraction,
                query.LeadingExtraSeconds,
                query.TrailingExtraSeconds,
                query.ExactlyMatchesRequest,
                query.RequestedStartUnavailable,
                query.RequestedEndUnavailable,
                query.BucketCount,
                query.CoarsenedBucketCount,
                query.AcceptedIntervalCount,
                query.MaximumBucketDurationSeconds,
                query.Interpretation,
                query.RequestedVoltageBounds,
                waveformSamplesIncluded=false,
                partialBucketMomentInterpolation=false
            },new JsonSerializerOptions {WriteIndented=true});
            return new System.Collections.ObjectModel.ReadOnlyDictionary<string,string>(new Dictionary<string,string>
            {
                {"history-query.json",metadata},
                {"history-query-bucket-intersections.csv",intersections.ToString()},
                {"history-query-complete-bucket-statistics.csv",statistics.ToString()}
            });
        }

        public static IReadOnlyDictionary<string,string> CapturedQueryFiles(ScopeFrame frame,ScopeHistoryIntervalQuery query)
        {
            if(frame==null||!frame.Ok||!frame.IsHistorySummary||query==null
                ||!ReferenceEquals(frame.HistoryWindow,query.SourceWindow))
                throw new ArgumentException("Query provenance must come from the same immutable captured history window that was inspected.");
            var files=new Dictionary<string,string>();
            foreach(var entry in QueryFiles(query)) files.Add(entry.Key,entry.Value);
            files.Add("history-query-capture.json",JsonSerializer.Serialize(new
            {
                format="Circuit Laboratory history query capture provenance",
                formatVersion=1,
                simulated=true,
                frame.Status,
                frame.TriggerAbsoluteSeconds,
                frame.InputTopology,
                frame.Fidelity,
                frame.InitialState,
                frame.MaximumIntegrationStepSeconds,
                frame.Acquisition,
                frame.ChannelSettings,
                latestSourceSettings=frame.SourceTimeline,
                capturedHistoryStartSeconds=frame.HistoryWindow.StartSeconds,
                capturedHistoryEndSeconds=frame.HistoryWindow.EndSeconds,
                capturedHistoryResolution=frame.HistoryWindow.Resolution,
                acceptedEvents=new ScopeCapturedEventTimeline(frame),
                acceptedGeneratorBoundaries=new ScopeCapturedGeneratorBoundaries(frame),
                generatorBoundaryEvidence=GeneratorBoundaryReport.ReceiptMetadata(frame.GeneratorBoundaries),
                completeEditReplayIncluded=false,
                rawWaveformIncluded=false,
                note="Pinned capture provenance, not the current live instrument state. Latest source settings are not an edit replay. Events do not establish a causal relationship to any receiver waveform."
            },new JsonSerializerOptions {WriteIndented=true}));
            files.Add("history-query-captured-events.csv",TransientScheduleReport.AppliedCsv(frame.ScheduledEvents));
            files.Add("history-query-generator-boundaries.csv",GeneratorBoundaryReport.AcceptedCsv(frame.GeneratorBoundaries));
            files.Add("history-query-retained-witnesses.csv",WitnessesCsv(query));
            files.Add("history-query-requested-range-bounds.csv",BoundsCsv(query));
            return new System.Collections.ObjectModel.ReadOnlyDictionary<string,string>(files);
        }

        private static string BoundsCsv(ScopeHistoryIntervalQuery query)
        {
            var csv=new StringBuilder("channel,requested_start_absolute_s,requested_end_absolute_s,has_retained_overlap,covers_whole_request,min_lower_bound_V,min_upper_bound_V,max_lower_bound_V,max_upper_bound_V,min_exactly_witnessed,max_exactly_witnessed,unique_retained_witnesses,partial_boundary_buckets\n");
            var channels=new List<int>(query.RequestedVoltageBounds.Keys);
            channels.Sort();
            foreach(int channel in channels)
            {
                var bounds=query.RequestedVoltageBounds[channel];
                csv.Append(channel.ToString(CultureInfo.InvariantCulture)).Append(',').Append(N(bounds.RequestedStartSeconds))
                    .Append(',').Append(N(bounds.RequestedEndSeconds)).Append(',').Append(bounds.HasRetainedOverlap?"true":"false")
                    .Append(',').Append(bounds.CoversWholeRequest?"true":"false");
                foreach(double? value in new[]{bounds.MinimumLowerBoundVolts,bounds.MinimumUpperBoundVolts,
                    bounds.MaximumLowerBoundVolts,bounds.MaximumUpperBoundVolts})
                    csv.Append(',').Append(value.HasValue?N(value.Value):"");
                csv.Append(',').Append(bounds.MinimumIsExactlyWitnessed?"true":"false").Append(',')
                    .Append(bounds.MaximumIsExactlyWitnessed?"true":"false").Append(',')
                    .Append(bounds.UniqueRetainedWitnessCount.ToString(CultureInfo.InvariantCulture)).Append(',')
                    .Append(bounds.PartialBoundaryBucketCount.ToString(CultureInfo.InvariantCulture)).Append('\n');
            }
            return csv.ToString();
        }

        private static string WitnessesCsv(ScopeHistoryIntervalQuery query)
        {
            var csv=new StringBuilder("channel,witness_kind,witness_absolute_s,witness_V,exact_requested_overlap_extreme,retained_overlap_covers_whole_request\n");
            var channels=new List<int>(query.RequestedVoltageBounds.Keys);
            channels.Sort();
            foreach(int channel in channels)
            {
                var bounds=query.RequestedVoltageBounds[channel];
                if(bounds.WitnessedMinimumVolts.HasValue)
                    WitnessRow(csv,channel,"minimum_retained_witness",bounds.WitnessedMinimumAtSeconds.Value,
                        bounds.WitnessedMinimumVolts.Value,bounds.MinimumIsExactlyWitnessed,bounds.CoversWholeRequest);
                if(bounds.WitnessedMaximumVolts.HasValue)
                    WitnessRow(csv,channel,"maximum_retained_witness",bounds.WitnessedMaximumAtSeconds.Value,
                        bounds.WitnessedMaximumVolts.Value,bounds.MaximumIsExactlyWitnessed,bounds.CoversWholeRequest);
            }
            return csv.ToString();
        }

        private static void WitnessRow(StringBuilder csv,int channel,string kind,double time,double value,bool exact,bool covered)
        {
            csv.Append(channel.ToString(CultureInfo.InvariantCulture)).Append(',').Append(kind).Append(',')
                .Append(N(time)).Append(',').Append(N(value)).Append(',').Append(exact?"true":"false").Append(',')
                .Append(covered?"true":"false").Append('\n');
        }

        private static void Require(ScopeHistoryWindow window)
        {
            if(window==null||!window.HasData) throw new ArgumentException("No retained history ranges to export.");
        }
        private static List<int> Channels(ScopeHistoryWindow window)
        {
            Require(window);
            var channels=new List<int>(window.Statistics.Keys);
            channels.Sort();
            return channels;
        }
        private static string N(double value)
        { return double.IsFinite(value)?value.ToString("R",CultureInfo.InvariantCulture):""; }
    }
}
