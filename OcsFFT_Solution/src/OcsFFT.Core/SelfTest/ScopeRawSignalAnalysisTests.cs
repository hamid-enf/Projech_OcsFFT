using System;
using System.Text.Json;
using Enf.OcsFFT.Core.Lab.Solver;

namespace Enf.OcsFFT.Core
{
    internal static class ScopeRawSignalAnalysisTests
    {
        internal static void Run()
        {
            AdaptiveTimeMoments();
            ConstantAndExtremeMoments();
            PeriodicSine();
            IncompleteAndCoarseCycles();
            HysteresisRejectsPartialExcursions();
            ExactThresholdEndpoints();
            StepRiseAndFall();
            RingingLastBandEntry();
            StepReferenceValidation();
            AnalysisArchive();
            TimeAxisIdentity();
        }

        private static bool Near(double value,double expected,double tolerance=1e-10)
        { return double.IsFinite(value)&&Math.Abs(value-expected)<=tolerance*Math.Max(1,Math.Abs(expected)); }

        private static bool Refuses(Action action)
        {
            try { action(); return false; }
            catch(ArgumentException) { return true; }
        }

        private static void AdaptiveTimeMoments()
        {
            var time=new[]{0.0,1.0,3.0};
            var samples=new[]{1.0,3.0,3.0};
            var trace=new ScopeTrace(1,time,samples);
            var s=trace.Analysis.Statistics;
            SelfTestHost.Check(Near(trace.Mean,8.0/3)&&Near(trace.Rms,Math.Sqrt(67)/3)
                &&Near(trace.AcRms,1/Math.Sqrt(3))&&Near(trace.SampleMean,7.0/3)
                &&!s.HasUniformSpacing&&!s.UniformSampleRateHz.HasValue,
                "raw scope analysis: adaptive sample density does not bias time-weighted headline mean/RMS");
            SelfTestHost.Check(Near(s.IntegralVoltSeconds,8)&&s.MinimumStepSeconds==1&&s.MaximumStepSeconds==2,
                "raw scope analysis: physical integral and spacing extrema remain distinct from count-weighted statistics");
        }

        private static void ConstantAndExtremeMoments()
        {
            var time=new[]{0.0,.1,.3,1.0};
            foreach(double value in new[]{0.0,5.0,-5.0,1e300})
            {
                var trace=new ScopeTrace(1,time,new[]{value,value,value,value});
                SelfTestHost.Check(trace.Mean==value&&trace.Rms==Math.Abs(value)&&trace.AcRms==0&&double.IsNaN(trace.FrequencyHz),
                    "raw scope analysis: constant receiver voltage retains exact DC and no invented frequency");
            }
            var s=new ScopeRawRecordStatistics(new[]{0.0,1.0},new[]{-1e300,1e300});
            SelfTestHost.Check(s.MeanVolts==0&&Near(s.RmsVolts/1e300,1/Math.Sqrt(3)),
                "raw scope analysis: finite bipolar voltages do not overflow squared-moment calculations");
        }

        private static ScopeSignalAnalysis Sine(int count,double step,double frequency)
        {
            var time=new double[count];
            var values=new double[count];
            for(int i=0;i<count;i++)
            {
                time[i]=i*step;
                values[i]=2+3*Math.Sin(2*Math.PI*frequency*time[i]);
            }
            return new ScopeSignalAnalysis(time,values);
        }

        private static void PeriodicSine()
        {
            var analysis=Sine(2001,1e-5,1000);
            var p=analysis.Periodic;
            SelfTestHost.Check(p.HasAcceptedFrequency&&Near(p.FrequencyHz.Value,1000,1e-4)
                &&p.Cycles.Count>=15&&p.UnderresolvedCycleCount==0,
                "raw scope analysis: resolved repeated complete excursions yield a median physical frequency");
            SelfTestHost.Check(p.HighDutyFractions.Median.HasValue&&Near(p.HighDutyFractions.Median.Value,.5,1e-5)
                &&p.RiseTimesSeconds.Count>0&&p.FallTimesSeconds.Count>0,
                "raw scope analysis: middle-threshold duty and resolved excursion durations are separately available");
        }

        private static void IncompleteAndCoarseCycles()
        {
            var shortRecord=Sine(76,1e-5,1000);
            var coarse=Sine(101,.0002,1000);
            SelfTestHost.Check(!shortRecord.Periodic.FrequencyHz.HasValue
                &&shortRecord.Periodic.Status==ScopeSignalPeriodStatus.InsufficientCompleteCycles,
                "raw scope analysis: less than a complete cycle cannot manufacture frequency from a partial pulse");
            SelfTestHost.Check(!coarse.Periodic.FrequencyHz.HasValue
                &&coarse.Periodic.Status==ScopeSignalPeriodStatus.UnderresolvedCycles,
                "raw scope analysis: many coarse apparent cycles do not bypass maximum-gap resolution requirements");
        }

        private static void HysteresisRejectsPartialExcursions()
        {
            var time=new[]{0.0,1,2,3,4,5,6,7,8,9,10,11};
            var values=new[]{0.0,.2,.55,.4,.6,.3,0,.2,.6,1,.5,0};
            var edges=ScopeSignalTransitionDetector.Detect(time,values,.1,.5,.9);
            SelfTestHost.Check(edges.Count==2&&edges[0].Direction==ScopeSignalDirection.Rising
                &&edges[1].Direction==ScopeSignalDirection.Falling&&edges[0].DepartureSeconds>6,
                "raw scope analysis: incomplete midlevel chatter is discarded until a complete rail-to-rail excursion");
            var partial=ScopeSignalTransitionDetector.Detect(new[]{0.0,1.0,2.0},new[]{.5,.8,1.0},.1,.5,.9);
            SelfTestHost.Check(partial.Count==0,
                "raw scope analysis: a record starting inside an edge has no invented departure crossing");
        }

        private static void ExactThresholdEndpoints()
        {
            var edges=ScopeSignalTransitionDetector.Detect(new[]{0.0,1,2,3,4,5,6},new[]{0.0,.1,.5,.9,.5,.1,0},.1,.5,.9);
            SelfTestHost.Check(edges.Count==2&&edges[0].MiddleSeconds==2&&edges[1].MiddleSeconds==4,
                "raw scope analysis: threshold equality at retained endpoints neither drops nor duplicates complete transitions");
        }

        private static void StepRiseAndFall()
        {
            var time=new double[1001];
            var rising=new double[1001];
            var falling=new double[1001];
            for(int i=0;i<time.Length;i++)
            {
                time[i]=i*.00001;
                rising[i]=1-Math.Exp(-time[i]/.001);
                falling[i]=1-rising[i];
            }
            var up=new ScopeStepResponseAnalysis(time,rising,new ScopeStepResponseRequest(0,1,0,.02,.001));
            var down=new ScopeStepResponseAnalysis(time,falling,new ScopeStepResponseRequest(1,0,0,.02,.001));
            SelfTestHost.Check(up.Status==ScopeStepResponseStatus.ObservedInBandTail&&down.Status==up.Status
                &&Near(up.SixtyThreePercentDelaySeconds.Value,.001,1e-5)
                &&Near(up.TenToNinetySeconds.Value,.001*Math.Log(9),1e-5)
                &&Near(down.TenToNinetySeconds.Value,up.TenToNinetySeconds.Value,1e-10),
                "raw scope step: explicit rising/falling exponential references expose symmetric observed crossings");
            SelfTestHost.Check(Near(up.ObservedSettlingDelaySeconds.Value,-.001*Math.Log(.02),1e-5)
                &&up.ObservedInBandTailSeconds>.006&&up.RiseTimeIsResolved,
                "raw scope step: observed tail is measured after the final band entry, not the first target approach");
        }

        private static void RingingLastBandEntry()
        {
            var time=new[]{0.0,1,2,3,4,5,6};
            var values=new[]{0.0,.99,1.2,1.0,.8,1.0,1.0};
            var step=new ScopeStepResponseAnalysis(time,values,new ScopeStepResponseRequest(0,1,0,.02,.5));
            SelfTestHost.Check(step.LastBandEntrySeconds.HasValue&&Near(step.LastBandEntrySeconds.Value,4.9)
                &&Near(step.ObservedInBandTailSeconds,1.1)&&Near(step.OvershootFraction.Value,.2),
                "raw scope step: ringing re-entry uses the last outside-band excursion and reports observed overshoot");
            var insufficient=new ScopeStepResponseAnalysis(time,values,new ScopeStepResponseRequest(0,1,0,.02,2));
            SelfTestHost.Check(insufficient.Status==ScopeStepResponseStatus.ObservedTailTooShort,
                "raw scope step: a short quiet tail does not satisfy an explicitly longer observation requirement");
        }

        private static void StepReferenceValidation()
        {
            var time=new[]{0.0,1.0,2.0};
            var values=new[]{.5,.8,.9};
            var mismatch=new ScopeStepResponseAnalysis(time,values,new ScopeStepResponseRequest(0,1,0));
            SelfTestHost.Check(mismatch.Status==ScopeStepResponseStatus.InitialReferenceMismatch
                &&!mismatch.ObservedSettlingDelaySeconds.HasValue,
                "raw scope step: a reference that does not match the captured initial receiver state is disclosed");
            SelfTestHost.Check(Refuses(()=>new ScopeStepResponseAnalysis(time,values,new ScopeStepResponseRequest(0,1,2)))
                &&Refuses(()=>new ScopeStepResponseRequest(1,1,0)),
                "raw scope step: absent future data and zero reference amplitude are refused");
        }

        private static void AnalysisArchive()
        {
            var time=new[]{0.0,1.0,2.0,3.0};
            var trace=new ScopeTrace(1,time,new[]{0.0,.8,1.0,1.0});
            var frame=new ScopeFrame("raw fixture",time,new[]{trace});
            var package=ScopeCaptureExport.Create(frame,0,3,1,new ScopeStepResponseRequest(0,1,0));
            SelfTestHost.Check(package.AnalysisFiles.ContainsKey("raw-statistics.csv")
                &&package.AnalysisFiles.ContainsKey("raw-transitions.csv")&&package.AnalysisFiles.ContainsKey("raw-cycles.csv")
                &&package.AnalysisFiles.ContainsKey("step-response.json")&&package.WaveformFileName=="waveform.csv",
                "raw scope analysis export: additive sidecars preserve original raw waveform and cursor CSV schema");
            using(var step=JsonDocument.Parse(package.AnalysisFiles["step-response.json"]))
            {
                var analysis=step.RootElement.GetProperty("analysis");
                SelfTestHost.Check(analysis.GetProperty("Request").GetProperty("TargetVolts").GetDouble()==1
                    &&analysis.GetProperty("RecordEndSeconds").GetDouble()==3
                    &&analysis.GetProperty("FinalObservedVolts").GetDouble()==1
                    &&analysis.GetProperty("Status").ValueKind==JsonValueKind.String
                    &&analysis.GetProperty("Limitation").GetString().Length>0,
                    "raw scope step export: serializable value projection retains explicit references, observations, status and limits");
            }
            using(var document=JsonDocument.Parse(package.AnalysisFiles["raw-analysis.json"]))
                SelfTestHost.Check(document.RootElement.GetProperty("simulated").GetBoolean(),
                    "raw scope analysis export: analysis provenance remains explicitly simulated");
            var extreme=new ScopeFrame("extreme fixture",new[]{0.0,2.0},new[]{new ScopeTrace(1,new[]{0.0,2.0},new[]{1e308,1e308})});
            var files=ScopeSignalAnalysisExport.Create(extreme);
            SelfTestHost.Check(files["raw-statistics.csv"].Contains("1E+308"),
                "raw scope analysis export: extreme finite receiver statistics do not require JSON NaN tokens");
        }

        private static void TimeAxisIdentity()
        {
            var trace=new ScopeTrace(1,new[]{0.0,1.0,2.0},new[]{0.0,1.0,0.0});
            SelfTestHost.Check(Refuses(()=>new ScopeFrame("wrong axis",new[]{0.0,.5,2.0},new[]{trace})),
                "raw scope analysis: cached trace statistics cannot be attached to a different interior time axis");
        }
    }
}
