using System;
using System.Globalization;
using System.Text;
using System.Windows;
using Enf.OcsFFT.Core.Lab.Solver;

namespace Enf.OcsFFT.App.Views
{
    public partial class CircuitLabWindow
    {
        private ScopeStepResponseRequest ReadScopeStepRequest(ScopeFrame frame=null)
        {
            if(ScopeStepAnalysisCheck==null||ScopeStepAnalysisCheck.IsChecked!=true) return null;
            return new ScopeStepResponseRequest(RuntimeNumber(ScopeStepInitialBox.Text),RuntimeNumber(ScopeStepTargetBox.Text),
                ResolveScopeStepReference(frame??_scope.LastFrame),RuntimeNumber(ScopeStepToleranceBox.Text)/100,RuntimeNumber(ScopeStepTailBox.Text));
        }

        private ScopeCapturePackage CreateScopeExportPackage()
        {
            var frame=_scope.LastFrame;
            if(frame==null||!frame.Ok) throw new ArgumentException("Acquire a valid capture before exporting.");
            var request=ReadScopeStepRequest();
            if(frame.IsHistorySummary)
            {
                if(request!=null) throw new ArgumentException("Disable raw step analysis to export summary history, or zoom in for raw samples.");
                return ScopeCaptureExport.Create(frame,double.NaN,double.NaN);
            }
            double a,b;
            if(ScopeExportWholeSpanCheck.IsChecked==true)
            {
                a=frame.TimeSpan[0];
                b=frame.TimeSpan[frame.TimeSpan.Length-1];
            }
            else
            {
                a=RuntimeNumber(ScopeCursorABox.Text);
                b=RuntimeNumber(ScopeCursorBBox.Text);
            }
            return ScopeCaptureExport.Create(frame,a,b,request==null?0:ScopeChannelNumber,request);
        }

        private void OnAnalyzeScopeRaw(object sender,RoutedEventArgs e)
        {
            LabLogOperation();
            RenderScopeRawAnalysis(_scope.LastFrame);
        }

        private void OnUseScopeStepStart(object sender,RoutedEventArgs e)
        {
            LabLogOperation();
            var frame=_scope.LastFrame;
            if(frame==null||!frame.Ok||frame.IsHistorySummary||frame.IsStatic)
            {
                ScopeAnalysisReadout.Text="A raw transient capture is required. No step time was changed.";
                return;
            }
            _scopeStepReferenceEventId=null;
            _scopeStepReferenceSourceBoundaryId=null;
            ScopeStepReferenceBox.Text=frame.TimeSpan[0].ToString("R",CultureInfo.InvariantCulture);
            ScopeCapturedEventHint.Text="Manual reference set to this captured start; no absolute event binding. Hold the frame if the reference must remain fixed.";
            RenderScopeRawAnalysis(frame);
        }

        private void RenderScopeRawAnalysis(ScopeFrame frame)
        {
            if(ScopeAnalysisReadout==null) return;
            try
            {
                var analysis=ScopeSignalAnalysis.FromFrame(frame,ScopeChannelNumber);
                var statistics=analysis.Statistics;
                var periodic=analysis.Periodic;
                var text=new StringBuilder();
                text.Append("CH").Append(ScopeChannelNumber).Append(" · ").Append(statistics.SampleCount).Append(" RAW samples\n");
                text.Append("Time mean ").Append(G(statistics.MeanVolts)).Append(" V · time RMS ")
                    .Append(G(statistics.RmsVolts)).Append(" V · AC RMS ").Append(G(statistics.AcRmsVolts)).Append(" V\n");
                text.Append("Sample-count mean ").Append(G(statistics.SampleMeanVolts)).Append(" V (density-weighted, not the time mean)\n");
                text.Append("Accepted spacing ").Append(G(statistics.MinimumStepSeconds)).Append("…")
                    .Append(G(statistics.MaximumStepSeconds)).Append(" s · ")
                    .Append(statistics.HasUniformSpacing?"uniform within tolerance":"nonuniform; no single sample rate").Append('\n');
                if(frame.TriggerCrossing!=null)
                    text.Append("Trigger bracket ").Append(G(frame.TriggerCrossing.BracketDurationSeconds)).Append(" physical s; interpolation is not extra timing resolution.\n");
                if(frame.MaximumIntegrationStepSeconds.HasValue)
                    text.Append("Current integration ceiling ").Append(G(frame.MaximumIntegrationStepSeconds.Value)).Append(" s; older samples retain their actual spacing.\n");
                text.Append(analysis.LevelBasis).Append('\n');
                if(analysis.MiddleThresholdVolts.HasValue)
                    text.Append("Thresholds ").Append(G(analysis.LowerThresholdVolts.Value)).Append(" / ")
                        .Append(G(analysis.MiddleThresholdVolts.Value)).Append(" / ")
                        .Append(G(analysis.UpperThresholdVolts.Value)).Append(" V\n");
                else text.Append("No usable excursion: ").Append(analysis.ExcursionStatus).Append('\n');
                text.Append("Frequency: ").Append(periodic.FrequencyHz.HasValue?G(periodic.FrequencyHz.Value)+" Hz":"withheld")
                    .Append(" · ").Append(periodic.Status).Append('\n');
                text.Append(periodic.Detail).Append('\n');
                text.Append(periodic.Cycles.Count).Append(" complete cycles · ")
                    .Append(periodic.UnderresolvedCycleCount).Append(" underresolved · ")
                    .Append(periodic.UnderresolvedTransitionCount).Append(" transitions without resolved rise/fall duration\n");
                AppendScopeDistribution(text,"Period",periodic.PeriodsSeconds,"s");
                AppendScopeDistribution(text,"High width",periodic.HighWidthsSeconds,"s");
                AppendScopeDistribution(text,"Low width",periodic.LowWidthsSeconds,"s");
                AppendScopeDistribution(text,"High duty",periodic.HighDutyFractions,"fraction");
                AppendScopeDistribution(text,"Resolved 10–90 rise",periodic.RiseTimesSeconds,"s");
                AppendScopeDistribution(text,"Resolved 90–10 fall",periodic.FallTimesSeconds,"s");
                var request=ReadScopeStepRequest(frame);
                if(request!=null)
                {
                    var step=ScopeStepResponseAnalysis.FromFrame(frame,ScopeChannelNumber,request);
                    text.Append("\nEXPLICIT STEP · ").Append(step.Status).Append('\n');
                    text.Append("Reference voltage ").Append(G(step.VoltageAtReference)).Append(" V · final observed ")
                        .Append(G(step.FinalObservedVolts)).Append(" V\n");
                    text.Append("10–90 delay ").Append(ScopeOptional(step.TenToNinetySeconds)).Append(" s · ")
                        .Append(step.RiseTimeIsResolved?"resolved":"unresolved or absent").Append('\n');
                    text.Append("First 63.2% delay ").Append(ScopeOptional(step.SixtyThreePercentDelaySeconds)).Append(" s\n");
                    text.Append("Last observed band entry delay ").Append(ScopeOptional(step.ObservedSettlingDelaySeconds)).Append(" s · in-band tail ")
                        .Append(G(step.ObservedInBandTailSeconds)).Append(" s\n");
                    text.Append("Overshoot ").Append(step.OvershootFraction.HasValue?ScopeOptional(100*step.OvershootFraction.Value)+"%":"not representable").Append('\n');
                    text.Append(step.Limitation);
                }
                ScopeAnalysisReadout.Text=text.ToString();
            }
            catch(ArgumentException ex)
            {
                ScopeAnalysisReadout.Text="Analysis unavailable: "+ex.Message;
            }
        }

        private static void AppendScopeDistribution(StringBuilder text,string label,ScopeMeasurementDistribution distribution,string unit)
        {
            if(distribution.Count==0) return;
            text.Append(label).Append(" median ").Append(ScopeOptional(distribution.Median)).Append(' ').Append(unit)
                .Append(" · min ").Append(ScopeOptional(distribution.Minimum)).Append(" · max ")
                .Append(ScopeOptional(distribution.Maximum)).Append(" · observed σ ")
                .Append(ScopeOptional(distribution.PopulationStandardDeviation)).Append(" · n=").Append(distribution.Count).Append('\n');
        }

        private static string ScopeOptional(double? value)
        {
            return value.HasValue&&double.IsFinite(value.Value)?value.Value.ToString("G7",CultureInfo.InvariantCulture):"—";
        }
    }
}
