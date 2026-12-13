using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Enf.OcsFFT.Core.Lab.Solver
{
    /// <summary>Additive archive sidecars. The original waveform/cursor CSV
    /// formats remain intact. Every diagnostic is derived from raw samples;
    /// history summaries must never reach this export path.</summary>
    public static class ScopeSignalAnalysisExport
    {
        private static string N(double value)
        { return double.IsFinite(value)?value.ToString("R",CultureInfo.InvariantCulture):""; }
        private static string N(double? value)
        { return value.HasValue?N(value.Value):""; }

        public static IReadOnlyDictionary<string,string> Create(ScopeFrame frame,int stepChannel=0,ScopeStepResponseRequest stepRequest=null)
        {
            if(frame==null||!frame.Ok||frame.IsHistorySummary)
                throw new ArgumentException("Signal analysis export requires a valid raw capture.");
            if((stepChannel==0)!=(stepRequest==null))
                throw new ArgumentException("A step channel and explicit step references must be provided together.");
            var traces=new List<ScopeTrace>(frame.Traces);
            traces.Sort((a,b)=>a.Channel.CompareTo(b.Channel));
            var statistics=new StringBuilder("channel,start_s,end_s,samples,time_mean_V,sample_mean_V,time_RMS_V,time_AC_RMS_V,min_V,max_V,min_at_s,max_at_s,min_step_s,max_step_s,uniform_sample_rate_Hz,accepted_frequency_Hz,period_status\n");
            var transitions=new StringBuilder("channel,direction,departure_s,middle_s,arrival_s,transition_s,middle_bracket_start_s,middle_bracket_end_s,max_crossing_bracket_s,duration_resolved\n");
            var cycles=new StringBuilder("channel,start_rising_s,falling_s,end_rising_s,period_s,high_s,low_s,high_duty_fraction,max_accepted_step_s,max_crossing_bracket_s,temporal_resolution_supported\n");
            var reports=new List<object>();
            foreach(var trace in traces)
            {
                var analysis=trace.Analysis;
                var s=analysis.Statistics;
                var periodic=analysis.Periodic;
                statistics.Append(trace.Channel);
                foreach(double value in new[]{s.StartSeconds,s.EndSeconds,(double)s.SampleCount,s.MeanVolts,s.SampleMeanVolts,
                    s.RmsVolts,s.AcRmsVolts,s.MinimumVolts,s.MaximumVolts,s.MinimumAtSeconds,s.MaximumAtSeconds,s.MinimumStepSeconds,s.MaximumStepSeconds})
                    statistics.Append(',').Append(N(value));
                statistics.Append(',').Append(N(s.UniformSampleRateHz)).Append(',').Append(N(periodic.FrequencyHz))
                    .Append(',').Append(periodic.Status).Append('\n');
                foreach(var edge in analysis.Transitions)
                {
                    transitions.Append(trace.Channel).Append(',').Append(edge.Direction);
                    foreach(double value in new[]{edge.DepartureSeconds,edge.MiddleSeconds,edge.ArrivalSeconds,edge.DurationSeconds,
                        edge.MiddleBracketStartSeconds,edge.MiddleBracketEndSeconds,edge.MaximumCrossingBracketSeconds})
                        transitions.Append(',').Append(N(value));
                    transitions.Append(',').Append(edge.HasResolvedDuration?"true":"false").Append('\n');
                }
                foreach(var cycle in periodic.Cycles)
                {
                    cycles.Append(trace.Channel);
                    foreach(double value in new[]{cycle.StartSeconds,cycle.FallingMiddleSeconds,cycle.EndSeconds,cycle.PeriodSeconds,
                        cycle.HighSeconds,cycle.LowSeconds,cycle.HighDutyFraction,cycle.MaximumAcceptedStepSeconds,cycle.MaximumCrossingBracketSeconds})
                        cycles.Append(',').Append(N(value));
                    cycles.Append(',').Append(cycle.MeetsTemporalResolution?"true":"false").Append('\n');
                }
                reports.Add(new
                {
                    channel=trace.Channel,
                    analysis.Settings,
                    analysis.LevelBasis,
                    analysis.ExcursionStatus,
                    analysis.LowerThresholdVolts,
                    analysis.MiddleThresholdVolts,
                    analysis.UpperThresholdVolts,
                    periodic.Status,
                    periodic.Detail,
                    periodic.UnderresolvedCycleCount,
                    periodic.UnderresolvedTransitionCount,
                    periodic.MaximumRelativePeriodDeviation,
                    periodic.PeriodsSeconds,
                    periodic.HighWidthsSeconds,
                    periodic.LowWidthsSeconds,
                    periodic.HighDutyFractions,
                    periodic.RiseTimesSeconds,
                    periodic.FallTimesSeconds
                });
            }
            var files=new Dictionary<string,string>(StringComparer.Ordinal)
            {
                {"raw-statistics.csv",statistics.ToString()},
                {"raw-transitions.csv",transitions.ToString()},
                {"raw-cycles.csv",cycles.ToString()},
                {"accepted-physical-events.csv",TransientScheduleReport.AppliedCsv(frame.ScheduledEvents)},
                    {"accepted-generator-boundaries.csv",GeneratorBoundaryReport.AcceptedCsv(frame.GeneratorBoundaries)},
                {"raw-analysis.json",Serialize(new
                    {
                        format="Circuit Laboratory raw receiver analysis",
                        formatVersion=1,
                        simulated=true,
                        frame.IsStatic,
                        positionedOrdinaryEvents=new ScopeCapturedEventTimeline(frame),
                positionedGeneratorBoundaries=new ScopeCapturedGeneratorBoundaries(frame),
                generatorBoundaryEvidence=GeneratorBoundaryReport.ReceiptMetadata(frame.GeneratorBoundaries),
                        timeBasis="Same relative physical seconds as waveform.csv, not wall time.",
                        interpolation="Piecewise-linear raw receiver samples. Complete hysteretic excursions only. Incomplete boundary cycles are excluded.",
                        limits="Record-relative thresholds are observed extrema, not inferred logic rails. Frequency is withheld for too few, coarse or nonstationary complete cycles. This cannot prove absence of aliasing or analogue accuracy. Standard deviation is observed population spread, not calibrated uncertainty. Nonrepresentable numeric results are null/empty.",
                        channels=reports
                    })}
            };
            if(stepRequest!=null)
            {
                var response=ScopeStepResponseAnalysis.FromFrame(frame,stepChannel,stepRequest);
                files.Add("step-response.json",Serialize(new {channel=stepChannel,analysis=new
                {
                    response.Request,
                    response.Status,
                    response.RecordEndSeconds,
                    response.VoltageAtReference,
                    response.FinalObservedVolts,
                    response.FirstTenPercentSeconds,
                    response.FirstNinetyPercentSeconds,
                    response.TenToNinetySeconds,
                    response.FirstSixtyThreePercentSeconds,
                    response.SixtyThreePercentDelaySeconds,
                    response.LastBandEntrySeconds,
                    response.ObservedSettlingDelaySeconds,
                    response.ObservedInBandTailSeconds,
                    response.MaximumVoltageAfterReference,
                    response.MinimumVoltageAfterReference,
                    response.PeakSeconds,
                    response.OvershootFraction,
                    response.MaximumAcceptedStepSeconds,
                    response.RiseTimeIsResolved,
                    response.Limitation
                }}));
            }
            return new ReadOnlyDictionary<string,string>(files);
        }

        private static string Serialize<T>(T value)
        {
            var options=new JsonSerializerOptions {WriteIndented=true};
            options.Converters.Add(new FiniteNumberConverter());
            options.Converters.Add(new JsonStringEnumConverter());
            return JsonSerializer.Serialize(value,options);
        }

        private sealed class FiniteNumberConverter : JsonConverter<double>
        {
            public override double Read(ref Utf8JsonReader reader,Type typeToConvert,JsonSerializerOptions options)
            {
                if(reader.TokenType!=JsonTokenType.Number||!reader.TryGetDouble(out double value)||!double.IsFinite(value))
                    throw new JsonException("A finite analysis number is required.");
                return value;
            }
            public override void Write(Utf8JsonWriter writer,double value,JsonSerializerOptions options)
            {
                if(double.IsFinite(value)) writer.WriteNumberValue(value);
                else writer.WriteNullValue();
            }
        }
    }
}
