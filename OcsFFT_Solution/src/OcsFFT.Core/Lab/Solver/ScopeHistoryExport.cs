using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using System.Text.Json;

namespace Enf.OcsFFT.Core.Lab.Solver
{
    /// <summary>
    /// Export complete summary buckets with their own schema and filenames.
    /// There is deliberately no uniformly sampled waveform.csv or fake cursor
    /// result. Whole-window statistics cover actual complete bucket extents.
    /// </summary>
    public static class ScopeHistoryExport
    {
        private static string N(double value)
        { return double.IsFinite(value)?value.ToString("R",CultureInfo.InvariantCulture):""; }

        public static ScopeCapturePackage Create(ScopeFrame frame)
        {
            if(frame==null||!frame.Ok||!frame.IsHistorySummary)
                throw new ArgumentException("A valid retained-history frame is required.");
            var history=frame.HistoryWindow;
            var channels=new List<int>();
            foreach(var entry in history.Statistics) channels.Add(entry.Key);
            channels.Sort();
            var buckets=new StringBuilder("channel,start_absolute_s,end_absolute_s,accepted_intervals,first_V,last_V,min_V,min_at_absolute_s,max_V,max_at_absolute_s,time_mean_V,time_RMS_V,time_AC_RMS_V,integral_V_s,min_accepted_step_s,max_accepted_step_s\n");
            foreach(var bucket in history.Buckets)
                foreach(int channel in channels)
                    Append(buckets,channel,bucket.Channels[channel]);
            var statistics=new StringBuilder("channel,start_absolute_s,end_absolute_s,accepted_intervals,first_V,last_V,min_V,min_at_absolute_s,max_V,max_at_absolute_s,time_mean_V,time_RMS_V,time_AC_RMS_V,integral_V_s,min_accepted_step_s,max_accepted_step_s\n");
            foreach(int channel in channels) Append(statistics,channel,history.Statistics[channel]);
            var displayOccupancy=new List<ScopeHistoryRangeOccupancy>();
            foreach(int channel in channels)
            {
                Enf.OcsFFT.Core.Lab.Domain.ScopeChannelSettings settings;
                if(frame.ChannelSettings.TryGetValue(channel,out settings))
                {
                    double lower=-4*settings.VoltsPerDivision-settings.PositionVolts;
                    double upper=4*settings.VoltsPerDivision-settings.PositionVolts;
                    displayOccupancy.Add(new ScopeHistoryRangeOccupancy(history,channel,lower,upper));
                }
            }
            string metadata=JsonSerializer.Serialize(new
            {
                format="Circuit Laboratory retained scope history",
                formatVersion=1,
                simulated=true,
                dataKind="complete-bucket receiver summaries, NOT raw acquired waveform",
                history.RequestedStartSeconds,
                history.RequestedEndSeconds,
                actualStartSeconds=history.StartSeconds,
                actualEndSeconds=history.EndSeconds,
                history.StartsBeforeRequestedWindow,
                history.EndsAfterRequestedWindow,
                history.MissingRequestedStart,
                history.DiscardedIntervals,
                bucketCount=history.Buckets.Count,
                resolution=history.Resolution,
                capturedDisplayRangeOccupancy=displayOccupancy,
                displayRangeOccupancyMeaning="Time bounds outside captured front-panel voltage limits. Compression can leave dwell time unknown. These are not ADC saturation durations or physical intersample guarantees.",
                frame.Status,
                frame.InputTopology,
                modelFidelity=frame.Fidelity,
                frame.InitialState,
                frame.MaximumIntegrationStepSeconds,
                latestSourceTimeline=frame.SourceTimeline,
                scheduledEvents=frame.ScheduledEvents,
                positionedOrdinaryEvents=new ScopeCapturedEventTimeline(frame),
                positionedGeneratorBoundaries=new ScopeCapturedGeneratorBoundaries(frame),
                generatorBoundaryEvidence=GeneratorBoundaryReport.ReceiptMetadata(frame.GeneratorBoundaries),
                acquisition=frame.Acquisition,
                channelSettings=frame.ChannelSettings,
                cursorMeasurementsAvailable=false,
                frequencyEstimateAvailable=false,
                triggerReconstructionAvailable=false,
                rangeDisplayMeaning="Independent complete-bucket min/max rectangles, not connected waveform samples. Constant buckets are zero-height range markers. Projection fractions use the channel settings captured with the frame and their explicit voltage limits; they are not acquired data or a claim about a later auto-fit/current UI viewport.",
                sampleRateHz=(double?)null,
                statisticsMethod="Time-weighted piecewise-linear receiver moments merged over complete contiguous intervals. Extrema are real retained sample values/times. No re-filtering or re-sampling of compressed history.",
                limitations="Not a calibrated instrument. Coarsening preserves moments and extrema but not intermediate sample order, edge timing, spectrum, or waveform shape. Requested window edges may fall inside buckets; actual coverage is exported explicitly. A source timeline describes latest settings, not a full source-edit replay. Nonfinite/unrepresentable scalar integrals export as empty CSV cells."
            },new JsonSerializerOptions {WriteIndented=true});
            return new ScopeCapturePackage
            {
                IsHistorySummary=true,
                WaveformFileName="history-buckets.csv",
                MeasurementsFileName="history-statistics.csv",
                WaveformCsv=buckets.ToString(),
                MeasurementsCsv=statistics.ToString(),
                MetadataJson=metadata,
                AnalysisFiles=new System.Collections.ObjectModel.ReadOnlyDictionary<string,string>(new Dictionary<string,string>
                {
                    {"accepted-physical-events.csv",TransientScheduleReport.AppliedCsv(frame.ScheduledEvents)},
                    {"accepted-generator-boundaries.csv",GeneratorBoundaryReport.AcceptedCsv(frame.GeneratorBoundaries)},
                    {"history-range-bands.csv",ScopeHistoryBandExport.BandsCsv(history)},
                    {"history-display-projection.csv",ScopeHistoryBandExport.ProjectionCsv(frame)}
                })
            };
        }

        private static void Append(StringBuilder csv,int channel,ScopeHistoryStatistics summary)
        {
            csv.Append(channel.ToString(CultureInfo.InvariantCulture)).Append(',');
            csv.Append(N(summary.StartSeconds)).Append(',').Append(N(summary.EndSeconds)).Append(',');
            csv.Append(summary.IntervalCount.ToString(CultureInfo.InvariantCulture));
            foreach(double value in new[]{summary.FirstVolts,summary.LastVolts,summary.MinimumVolts,summary.MinimumAtSeconds,
                summary.MaximumVolts,summary.MaximumAtSeconds,summary.MeanVolts,summary.RmsVolts,summary.AcRmsVolts,summary.IntegralVoltSeconds,
                summary.MinimumAcceptedStepSeconds,summary.MaximumAcceptedStepSeconds})
                csv.Append(',').Append(N(value));
            csv.Append('\n');
        }
    }
}
