using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Globalization;
using System.Text;
using System.Text.Json;

namespace Enf.OcsFFT.Core.Lab.Solver
{
    public static class ScopeExponentialExport
    {
        private static string N(double value) { return double.IsFinite(value)?value.ToString("R",CultureInfo.InvariantCulture):""; }
        private static string N(double? value) { return value.HasValue?N(value.Value):""; }
        private static string TextNumber(double? value) { return value.HasValue?N(value.Value):"unavailable"; }
        private static string Cell(string value) { return "\""+(value??"").Replace("\"","\"\"")+"\""; }

        public static string Describe(ScopeExponentialCapture capture)
        {
            if(capture==null) throw new ArgumentNullException(nameof(capture));
            var fit=capture.Fit;
            var text=new StringBuilder("SIMULATED · PINNED CONDITIONAL RECEIVER DECAY\n");
            text.AppendLine("CH"+fit.Request.Channel+"; status="+fit.Status);
            text.AppendLine(fit.Reason);
            text.AppendLine("Explicit final receiver target="+N(fit.Request.TargetVolts)+" V; declared absolute error floor="+N(fit.Request.MinimumAbsoluteErrorVolts)+" V");
            text.AppendLine("Requested captured-relative window ["+N(fit.Request.StartSeconds)+", "+N(fit.Request.EndSeconds)+"] s");
            text.AppendLine("Selected original samples="+fit.SampleCount+"; actual span ["+TextNumber(fit.ActualStartSeconds)+", "+TextNumber(fit.ActualEndSeconds)+"] rel s");
            text.AppendLine("Actual physical span ["+TextNumber(capture.ActualFitStartAbsoluteSeconds)+", "+TextNumber(capture.ActualFitEndAbsoluteSeconds)+"] absolute s");
            text.AppendLine("Whole requested time retained="+fit.WholeRequestedTimeRetained+"; no interpolated request endpoints");
            text.AppendLine("Selected raw spacing min="+TextNumber(fit.MinimumOriginalIntervalSeconds)+" s; max="+TextNumber(fit.MaximumOriginalIntervalSeconds)+" s");
            text.AppendLine("Requested time missing leading/trailing="+N(capture.WindowCoverage.MissingRequestedLeadingSeconds)+" / "+N(capture.WindowCoverage.MissingRequestedTrailingSeconds)+" s");
            text.AppendLine("First/last selected sample gaps to request edges="+TextNumber(capture.WindowCoverage.FirstSelectedSampleAfterRequestedStartSeconds)+" / "+TextNumber(capture.WindowCoverage.RequestedEndAfterLastSelectedSampleSeconds)+" s");
            text.AppendLine("Original samples excluded before/after request="+capture.WindowCoverage.OriginalSamplesBeforeRequest+" / "+capture.WindowCoverage.OriginalSamplesAfterRequest);
            text.AppendLine("Original samples exactly at requested start/end="+capture.WindowCoverage.HasOriginalSampleAtRequestedStart+" / "+capture.WindowCoverage.HasOriginalSampleAtRequestedEnd);
            text.AppendLine(capture.WindowCoverage.Interpretation);
            text.AppendLine("Error signs +/−/zero="+fit.PositiveErrorSampleCount+" / "+fit.NegativeErrorSampleCount+" / "+fit.ZeroErrorSampleCount
                +"; at/below declared floor="+fit.AtOrBelowFloorSampleCount+"; unrepresentable errors="+fit.UnrepresentableErrorSampleCount);
            text.AppendLine("Absolute error min="+TextNumber(fit.MinimumAbsoluteErrorVolts)+" V; max="+TextNumber(fit.MaximumAbsoluteErrorVolts)+" V; observed log-error span="+TextNumber(fit.ObservedLogErrorSpan));
            if(fit.Available)
            {
                text.AppendLine("CONDITIONAL tau="+TextNumber(fit.TimeConstantSeconds)+" s; NOT automatic RC/RL identification");
                text.AppendLine("Stable fitted log-error ratio at actual start to first original error="+TextNumber(fit.LogErrorRatioAtActualStartToFirstSample));
                text.AppendLine("log |error| at actual start="+TextNumber(fit.LogAbsoluteErrorAtActualStart)+"; change over actual span="+TextNumber(fit.LogChangeOverActualSpan));
                text.AppendLine("log slope="+TextNumber(fit.LogSlopePerSecond)+" /s; selected span/tau="+TextNumber(fit.ActualSpanInFittedTimeConstants));
                text.AppendLine("Largest original interval/tau="+TextNumber(fit.LargestOriginalStepOverFittedTimeConstant)+"; no universal resolution verdict");
                text.AppendLine("Time-support-weighted log residual RMS="+TextNumber(fit.WeightedLogResidualRms)+"; maximum absolute log residual="+TextNumber(fit.MaximumAbsoluteLogResidual));
                text.AppendLine("Weighted log R²="+TextNumber(fit.WeightedLogRSquared)+"; descriptive only, not a model acceptance test");
                text.AppendLine("Time-support-weighted receiver residual RMS="+TextNumber(fit.WeightedReceiverResidualRmsVolts)+" V; maximum absolute receiver residual="+TextNumber(fit.MaximumAbsoluteReceiverResidualVolts)+" V");
                text.AppendLine("Fitted receiver endpoints="+TextNumber(fit.FittedReceiverAtActualStartVolts)+" → "+TextNumber(fit.FittedReceiverAtActualEndVolts)+" V");
            }
            text.AppendLine("Adjacent original error magnitude intervals decreasing/increasing/equal="+fit.DecreasingAbsoluteErrorIntervalCount+" / "+fit.IncreasingAbsoluteErrorIntervalCount+" / "+fit.EqualAbsoluteErrorIntervalCount);
            text.AppendLine("Stored law boundaries/acknowledgements within actual selected span="+capture.BoundariesInsideActualFitSpan+" / "+capture.LaterAcknowledgementsInsideActualFitSpan);
            text.AppendLine(fit.Interpretation);
            text.AppendLine(capture.CaptureLimitation);
            text.AppendLine(capture.ReceiverEvidence.Describe());
            text.AppendLine(capture.LawContextLimitation);
            AppendSensitivity(text,capture.Sensitivity);
            AppendIntervals(text,capture.Intervals);
            text.AppendLine(capture.ResidualStructure.Describe());
            if(capture.PassiveReference!=null) text.AppendLine(capture.PassiveReference.Describe());
            return text.ToString();
        }

        private static void AppendSensitivity(StringBuilder text,ScopeExponentialSensitivity sensitivity)
        {
            text.AppendLine("EXPLICIT SENSITIVITY PROBES · not confidence intervals");
            text.AppendLine("Declared final-target perturbation="+N(sensitivity.ExplicitTargetPerturbationVolts)+" V; target probes requested="+sensitivity.TargetPerturbationRequested);
            if(sensitivity.TargetPerturbationRequested)
                text.AppendLine("Lower/upper perturbed targets representable="+sensitivity.LowerPerturbedTargetRepresentable+" / "+sensitivity.UpperPerturbedTargetRepresentable);
            text.AppendLine("Available/unavailable probes="+sensitivity.AvailableProbeCount+" / "+sensitivity.UnavailableProbeCount);
            foreach(var row in sensitivity.Rows)
            {
                text.AppendLine(row.Name+": "+row.Status+"; original samples="+row.SampleCount+"; target="+N(row.TargetVolts)+" V");
                text.AppendLine("  actual span="+TextNumber(row.ActualStartSeconds)+" … "+TextNumber(row.ActualEndSeconds)+" rel s; tau="+TextNumber(row.ConditionalTimeConstantSeconds)+" s; tau/primary="+TextNumber(row.TimeConstantRatioToPrimary));
                text.AppendLine("  "+row.Reason);
            }
            text.AppendLine("Available probe tau range="+TextNumber(sensitivity.MinimumAvailableTimeConstantSeconds)+" … "+TextNumber(sensitivity.MaximumAvailableTimeConstantSeconds)+" s; not uncertainty bounds");
            text.AppendLine(sensitivity.Interpretation);
        }

        private static void AppendIntervals(StringBuilder text,ScopeExponentialIntervalDiagnostics intervals)
        {
            text.AppendLine("ADJACENT ORIGINAL-SAMPLE DIAGNOSTICS");
            text.AppendLine("Decreasing/increasing/equal="+intervals.DecreasingIntervalCount+" / "+intervals.IncreasingIntervalCount+" / "+intervals.EqualIntervalCount);
            text.AppendLine("Crossing-or-touch/floor-reached/unrepresentable="+intervals.CrossingOrTouchIntervalCount+" / "+intervals.FloorReachedIntervalCount+" / "+intervals.UnrepresentableIntervalCount);
            text.AppendLine("Available local tau range="+TextNumber(intervals.MinimumAvailableLocalTimeConstantSeconds)+" … "+TextNumber(intervals.MaximumAvailableLocalTimeConstantSeconds)+" s; max/min="+TextNumber(intervals.LocalTimeConstantRangeRatio));
            text.AppendLine(intervals.Interpretation);
        }

        public static IReadOnlyDictionary<string,string> Create(ScopeExponentialCapture capture)
        {
            if(capture==null) throw new ArgumentNullException(nameof(capture));
            var fit=capture.Fit;
            var metadata=new
            {
                format="Circuit Laboratory conditional original receiver exponential decay",
                formatVersion=1,
                simulated=capture.IsSimulated,
                capture.CapturedStatus,
                capture.CapturedAbsoluteAnchorSeconds,
                capture.ActualFitStartAbsoluteSeconds,
                capture.ActualFitEndAbsoluteSeconds,
                capture.CapturedReceiverSettings,
                capture.CapturedAcquisitionSettings,
                maximumIntegrationStepSeconds=capture.Frame.MaximumIntegrationStepSeconds,
                sourceTimeline=capture.Frame.SourceTimeline,
                initialState=capture.Frame.InitialState,
                modelFidelity=capture.Frame.Fidelity,
                fit=FitMetadata(fit),
                fitStatus=fit.Status.ToString(),
                capture.Sensitivity,
                PassiveReference=PassiveReferenceMetadata(capture.PassiveReference),
                ResidualStructure=ResidualStructureMetadata(capture.ResidualStructure),
                capture.WindowCoverage,
                capture.ReceiverEvidence,
                intervalSummary=new
                {
                    capture.Intervals.DecreasingIntervalCount,
                    capture.Intervals.IncreasingIntervalCount,
                    capture.Intervals.EqualIntervalCount,
                    capture.Intervals.CrossingOrTouchIntervalCount,
                    capture.Intervals.FloorReachedIntervalCount,
                    capture.Intervals.UnrepresentableIntervalCount,
                    capture.Intervals.MinimumAvailableLocalTimeConstantSeconds,
                    capture.Intervals.MaximumAvailableLocalTimeConstantSeconds,
                    capture.Intervals.LocalTimeConstantRangeRatio,
                    capture.Intervals.Interpretation
                },
                capture.StoredOrdinaryReceiptCount,
                capture.StoredGeneratorReceiptCount,
                capture.BoundariesInsideActualFitSpan,
                capture.LaterAcknowledgementsInsideActualFitSpan,
                capture.StoredLawContext,
                capture.LawContextLimitation,
                capture.CaptureLimitation,
                fittedTargetEstimated=false,
                fittedTargetSource="Explicit user-supplied receiver voltage; never last sample or source open-circuit level",
                excludedSamplesInsidePrimaryWindow=0,
                hasInterpolatedRequestEndpoints=false,
                hasCircuitIdentification=false,
                hasExtrapolatedResponse=false,
                hasConfidenceInterval=false,
                containsCircuitReplay=false,
                originalSampleSidecar="original-receiver-fit-residuals.csv",
                nonfiniteCsvValues="Unavailable numeric cells are empty; explicit status/count/reason fields disclose refusal."
            };
            var files=new Dictionary<string,string>
            {
                {"conditional-decay.json",JsonSerializer.Serialize(metadata,new JsonSerializerOptions {WriteIndented=true})},
                {"conditional-decay.txt",Describe(capture)},
                {"captured-receiver-limitations.txt",capture.ReceiverEvidence.Describe()},
                {"original-receiver-fit-residuals.csv",SamplesCsv(fit)},
                {"conditional-decay-sensitivity.csv",SensitivityCsv(capture.Sensitivity)},
                {"adjacent-original-error-intervals.csv",IntervalsCsv(capture.Intervals)},
                {"stored-law-context.csv",ContextCsv(capture.StoredLawContext)},
                {"log-residual-display-blocks.csv",capture.ResidualStructure.BlocksCsv()},
                {"accepted-ordinary-laws.csv",TransientScheduleReport.AppliedCsv(capture.Frame.ScheduledEvents)},
                {"accepted-generator-boundaries.csv",GeneratorBoundaryReport.AcceptedCsv(capture.Frame.GeneratorBoundaries)}
            };
            return new ReadOnlyDictionary<string,string>(files);
        }

        // Export value contracts, not solver objects. System.Text.Json can
        // inspect public constructor parameters even during serialization;
        // span-based numerical constructors must not enter the archive graph.
        private static object FitMetadata(ScopeExponentialFit value)
        {
            if(value==null) return null;
            return new
            {
                value.Request,
                value.Status,
                value.Available,
                value.Reason,
                value.SampleCount,
                value.ActualStartSeconds,
                value.ActualEndSeconds,
                value.ActualDurationSeconds,
                value.WholeRequestedTimeRetained,
                value.RetainedRecordStartSeconds,
                value.RetainedRecordEndSeconds,
                value.MinimumOriginalIntervalSeconds,
                value.MaximumOriginalIntervalSeconds,
                value.AtOrBelowFloorSampleCount,
                value.PositiveErrorSampleCount,
                value.NegativeErrorSampleCount,
                value.ZeroErrorSampleCount,
                value.UnrepresentableErrorSampleCount,
                value.MinimumAbsoluteErrorVolts,
                value.MaximumAbsoluteErrorVolts,
                value.ObservedLogErrorSpan,
                value.LogAbsoluteErrorAtActualStart,
                value.LogErrorRatioAtActualStartToFirstSample,
                value.LogChangeOverActualSpan,
                value.LogSlopePerSecond,
                value.TimeConstantSeconds,
                value.ActualSpanInFittedTimeConstants,
                value.LargestOriginalStepOverFittedTimeConstant,
                value.WeightedLogResidualRms,
                value.MaximumAbsoluteLogResidual,
                value.WeightedLogRSquared,
                value.WeightedReceiverResidualRmsVolts,
                value.MaximumAbsoluteReceiverResidualVolts,
                value.FittedReceiverAtActualStartVolts,
                value.FittedReceiverAtActualEndVolts,
                value.IncreasingAbsoluteErrorIntervalCount,
                value.DecreasingAbsoluteErrorIntervalCount,
                value.EqualAbsoluteErrorIntervalCount,
                value.Interpretation
            };
        }

        private static object PassiveReferenceMetadata(ScopePassiveRelaxationReference value)
        {
            if(value==null) return null;
            return new
            {
                value.Request,
                value.TheoreticalTimeConstantAvailable,
                value.EffectiveResistanceOhms,
                value.TheoreticalTimeConstantSeconds,
                value.FittedToTheoreticalTimeConstantRatio,
                value.RelativeFittedTimeConstantDifference,
                value.ActualSelectedSpanInTheoreticalTimeConstants,
                value.LargestOriginalStepOverTheoreticalTimeConstant,
                value.TheoreticalLogChangeOverActualSpan,
                value.FittedMinusTheoreticalLogChange,
                value.Availability,
                value.Interpretation
            };
        }

        private static object ResidualStructureMetadata(ScopeExponentialResidualStructure value)
        {
            if(value==null) return null;
            return new
            {
                value.Available,
                value.RequestedEqualTimeDisplayBlocks,
                value.PositiveLogResidualSampleCount,
                value.NegativeLogResidualSampleCount,
                value.ExactZeroLogResidualSampleCount,
                value.NonzeroResidualSignChangeCount,
                value.LongestConsecutivePositiveSampleRun,
                value.LongestConsecutiveNegativeSampleRun,
                value.LargestAbsoluteLogResidualAtSeconds,
                value.LargestAbsoluteLogResidual,
                value.MinimumCumulativeWeightedLogResidual,
                value.MaximumCumulativeWeightedLogResidual,
                value.FinalCumulativeWeightedLogResidual,
                value.Blocks,
                value.Interpretation
            };
        }

        private static string SamplesCsv(ScopeExponentialFit fit)
        {
            var csv=new StringBuilder("captured_relative_s,receiver_V,receiver_minus_explicit_target_V,log_absolute_error,fitted_log_absolute_error,fitted_receiver_V,log_residual,receiver_residual_V,normalized_original_time_support,log_error_relative_to_first_original_sample,fitted_log_error_relative_to_first_original_sample\n");
            foreach(var sample in fit.Samples())
            {
                csv.Append(N(sample.CapturedRelativeSeconds)).Append(',').Append(N(sample.ReceiverVolts)).Append(',')
                    .Append(N(sample.ErrorFromTargetVolts)).Append(',').Append(N(sample.LogAbsoluteError)).Append(',')
                    .Append(N(sample.FittedLogAbsoluteError)).Append(',').Append(N(sample.FittedReceiverVolts)).Append(',')
                    .Append(N(sample.LogResidual)).Append(',').Append(N(sample.ReceiverResidualVolts)).Append(',')
                    .Append(N(sample.NormalizedTimeSupportWeight)).Append(',').Append(N(sample.LogErrorRelativeToFirstSelectedSample)).Append(',')
                    .AppendLine(N(sample.FittedLogErrorRelativeToFirstSelectedSample));
            }
            return csv.ToString();
        }

        private static string SensitivityCsv(ScopeExponentialSensitivity sensitivity)
        {
            var csv=new StringBuilder("probe,meaning,status,sample_count,actual_start_rel_s,actual_end_rel_s,explicit_target_V,conditional_tau_s,tau_ratio_to_primary,weighted_log_residual_RMS,reason\n");
            foreach(var row in sensitivity.Rows)
            {
                csv.Append(Cell(row.Name)).Append(',').Append(Cell(row.Meaning)).Append(',').Append(row.Status).Append(',')
                    .Append(row.SampleCount.ToString(CultureInfo.InvariantCulture)).Append(',').Append(N(row.ActualStartSeconds)).Append(',')
                    .Append(N(row.ActualEndSeconds)).Append(',').Append(N(row.TargetVolts)).Append(',')
                    .Append(N(row.ConditionalTimeConstantSeconds)).Append(',').Append(N(row.TimeConstantRatioToPrimary)).Append(',')
                    .Append(N(row.LogResidualRms)).Append(',').AppendLine(Cell(row.Reason));
            }
            return csv.ToString();
        }

        private static string IntervalsCsv(ScopeExponentialIntervalDiagnostics intervals)
        {
            var csv=new StringBuilder("start_rel_s,end_rel_s,duration_s,start_receiver_V,end_receiver_V,status,log_error_change,local_conditional_tau_s,ratio_to_primary_tau\n");
            foreach(var row in intervals.Rows)
            {
                csv.Append(N(row.StartSeconds)).Append(',').Append(N(row.EndSeconds)).Append(',').Append(N(row.DurationSeconds)).Append(',')
                    .Append(N(row.StartReceiverVolts)).Append(',').Append(N(row.EndReceiverVolts)).Append(',').Append(row.Status).Append(',')
                    .Append(N(row.LogErrorChange)).Append(',').Append(N(row.LocalConditionalTimeConstantSeconds)).Append(',')
                    .AppendLine(N(row.RatioToPrimaryTimeConstant));
            }
            return csv.ToString();
        }

        private static string ContextCsv(IReadOnlyList<ScopeExponentialLawContext> context)
        {
            var csv=new StringBuilder("receipt_id,owner_or_channel,kind,boundary_absolute_s,boundary_relative_s,later_accepted_absolute_s,later_accepted_relative_s,boundary_inside_actual_fit_span,later_acknowledgement_inside_actual_fit_span,state\n");
            foreach(var row in context)
            {
                csv.Append(Cell(row.ReceiptId)).Append(',').Append(Cell(row.OwnerOrChannel)).Append(',').Append(Cell(row.Kind)).Append(',')
                    .Append(N(row.BoundaryAbsoluteSeconds)).Append(',').Append(N(row.BoundaryRelativeSeconds)).Append(',')
                    .Append(N(row.LaterAcceptedAbsoluteSeconds)).Append(',').Append(N(row.LaterAcceptedRelativeSeconds)).Append(',')
                    .Append(row.BoundaryInActualFitSpan?"true":"false").Append(',').Append(row.LaterAcknowledgementInActualFitSpan?"true":"false")
                    .Append(',').AppendLine(Cell(row.State));
            }
            return csv.ToString();
        }
    }
}
