using System;
using System.Collections.Generic;
using Enf.OcsFFT.Core.Lab.Domain;
using Enf.OcsFFT.Core.Lab.Solver;

namespace Enf.OcsFFT.Core
{
    internal static class BenchScopeHistoryTests
    {
        internal static void Run()
        {
            LinearMoments();
            UnequalIntervalMerge();
            StableLargeVoltage();
            BoundedRetention();
            RejectedAppendIsAtomic();
            SnapshotIsolation();
            CompleteBoundaryBuckets();
            ReceiverResolution();
            OccupancyBounds();
            SummaryExport();
            LegalDisplayFitting();
            RollFallbackAndTriggerIsolation();
        }

        private static Dictionary<int,double> V(double value)
        { return new Dictionary<int,double> {{1,value},{3,-value}}; }

        private static bool Near(double actual,double expected,double tolerance=1e-12)
        { return double.IsFinite(actual)&&Math.Abs(actual-expected)<=tolerance*Math.Max(1,Math.Abs(expected)); }

        private static bool Refuses(Action action)
        {
            try { action(); return false; }
            catch(ArgumentException) { return true; }
        }

        private static void LinearMoments()
        {
            var statistics=ScopeHistoryStatistics.Segment(0,2,-3,3);
            SelfTestHost.Check(statistics.IntervalCount==1&&Near(statistics.MeanVolts,0)
                &&Near(statistics.RmsVolts,Math.Sqrt(3))&&Near(statistics.AcRmsVolts,Math.Sqrt(3))
                &&statistics.MinimumAtSeconds==0&&statistics.MaximumAtSeconds==2,
                "scope history: exact linear-interval time moments and real extrema");
        }

        private static void UnequalIntervalMerge()
        {
            var a=ScopeHistoryStatistics.Segment(0,1,0,2);
            var b=ScopeHistoryStatistics.Segment(1,4,2,2);
            var merged=ScopeHistoryStatistics.Merge(a,b);
            SelfTestHost.Check(Near(merged.MeanVolts,1.75)&&Near(merged.RmsVolts,Math.Sqrt(10.0/3))
                &&Near(merged.IntegralVoltSeconds,7)&&merged.IntervalCount==2
                &&merged.MinimumAcceptedStepSeconds==1&&merged.MaximumAcceptedStepSeconds==3,
                "scope history: unequal durations preserve weighted moments and accepted-step extrema");
            SelfTestHost.Check(Refuses(()=>ScopeHistoryStatistics.Merge(a,ScopeHistoryStatistics.Segment(2,3,2,3)))
                &&Refuses(()=>ScopeHistoryStatistics.Merge(a,ScopeHistoryStatistics.Segment(1,3,5,6))),
                "scope history: neither gaps nor discontinuous shared boundary samples merge");
        }

        private static void StableLargeVoltage()
        {
            var constant=ScopeHistoryStatistics.Segment(0,1,1e300,1e300);
            var bipolar=ScopeHistoryStatistics.Segment(0,1,-1e300,1e300);
            SelfTestHost.Check(Near(constant.RmsVolts/1e300,1)&&constant.AcRmsVolts==0
                &&Near(bipolar.RmsVolts/1e300,1/Math.Sqrt(3))&&bipolar.MeanVolts==0,
                "scope history: scaled central moments avoid voltage-squared overflow");
        }

        private static void BoundedRetention()
        {
            var store=new ScopeHistoryStore(4,3);
            for(int i=0;i<=1000;i++) store.Append(i,V(i==998?20:1));
            var snapshot=store.Snapshot();
            long intervals=0;
            double previous=snapshot.StartSeconds;
            bool contiguous=true;
            foreach(var bucket in snapshot.Buckets)
            {
                contiguous&=bucket.StartSeconds==previous;
                previous=bucket.EndSeconds;
                intervals+=bucket.IntervalCount;
            }
            SelfTestHost.Check(snapshot.Buckets.Count<=12&&snapshot.DiscardedIntervals>0
                &&snapshot.AcceptedPoints==1001&&intervals+snapshot.DiscardedIntervals==1000
                &&contiguous&&snapshot.EndSeconds==1000,
                "scope history: bounded multilevel retention accounts for every retained or evicted interval");
            var window=snapshot.Select(snapshot.StartSeconds,1000,2);
            SelfTestHost.Check(window.Buckets.Count<=2&&window.Statistics[1].MaximumVolts==20
                &&window.Statistics[3].MinimumVolts==-20,
                "scope history: display-budget compaction retains narrow accepted peaks on both channels");
        }

        private static void RejectedAppendIsAtomic()
        {
            var store=new ScopeHistoryStore(4,2);
            store.Append(0,V(0));
            store.Append(1,V(1));
            bool repeated=Refuses(()=>store.Append(1,V(7)));
            bool changed=Refuses(()=>store.Append(2,new Dictionary<int,double>{{1,2}}));
            bool nonfinite=Refuses(()=>store.Append(2,V(double.NaN)));
            store.Append(2,V(2));
            var snapshot=store.Snapshot();
            SelfTestHost.Check(repeated&&changed&&nonfinite&&snapshot.AcceptedPoints==3
                &&snapshot.Select(0,2).Statistics[1].LastVolts==2,
                "scope history: invalid timestamp, channel mutation and nonfinite samples do not advance retention state");
        }

        private static void SnapshotIsolation()
        {
            var store=new ScopeHistoryStore(4,2);
            for(int i=0;i<=10;i++) store.Append(i,V(i));
            var snapshot=store.Snapshot();
            var window=snapshot.Select(0,10);
            var series=window.DisplaySeries(1,10);
            double first=series.Voltage[0];
            var copy=series.Voltage;
            copy[0]=999;
            for(int i=11;i<100;i++) store.Append(i,V(i));
            SelfTestHost.Check(snapshot.EndSeconds==10&&window.Statistics[1].MaximumVolts==10
                &&series.Voltage[0]==first,
                "scope history: published snapshots, windows and display arrays do not mutate with later acquisition");
        }

        private static void CompleteBoundaryBuckets()
        {
            var store=new ScopeHistoryStore(4,3);
            for(int i=0;i<=20;i++) store.Append(i,V(i));
            var snapshot=store.Snapshot();
            var bucket=snapshot.Buckets[0];
            double left=bucket.StartSeconds+.25*(bucket.EndSeconds-bucket.StartSeconds);
            double right=bucket.StartSeconds+.75*(bucket.EndSeconds-bucket.StartSeconds);
            var window=snapshot.Select(left,right);
            SelfTestHost.Check(window.StartsBeforeRequestedWindow&&window.EndsAfterRequestedWindow
                &&window.StartSeconds==bucket.StartSeconds&&window.EndSeconds==bucket.EndSeconds
                &&window.Resolution.RequestedCoverageFraction==1&&!window.Resolution.ExactlyMatchesRequestedWindow,
                "scope history: selection reports whole boundary buckets rather than inventing clipped statistics");
        }

        private static void ReceiverResolution()
        {
            var store=new ScopeHistoryStore();
            store.Append(0,V(0)); store.Append(.1,V(1)); store.Append(.100001,V(2));
            var window=store.Snapshot().Select(0,.100001);
            var settings=new ScopeChannelSettings(true,ScopeCoupling.DC,1,1,0,receiverBandwidthHz:1000);
            var result=ScopeHistoryResolution.CheckReceiver(window,1,settings);
            SelfTestHost.Check(result.Validity==ScopeHistoryReceiverValidity.BandwidthUndersampled
                &&result.MaximumAcceptedStepSeconds==.1,
                "scope history: a fine recent interval cannot hide undersampled earlier receiver history");
        }

        private static void OccupancyBounds()
        {
            var store=new ScopeHistoryStore();
            store.Append(0,V(-2)); store.Append(4,V(2));
            var occupancy=new ScopeHistoryRangeOccupancy(store.Snapshot().Select(0,4),1,-1,1);
            SelfTestHost.Check(Near(occupancy.MinimumInsideSeconds,2)&&Near(occupancy.MaximumInsideSeconds,2)
                &&Near(occupancy.MinimumClippedSeconds,2)&&!occupancy.HasUnknownDwellTime,
                "scope history: a single linear interval gives exact receiver time inside a voltage band");
            var compressed=new ScopeHistoryStore(4,2);
            for(int i=0;i<=30;i++) compressed.Append(i,V(i%2==0?-2:2));
            var window=compressed.Snapshot().Select(0,30,2);
            occupancy=new ScopeHistoryRangeOccupancy(window,1,-1,1);
            SelfTestHost.Check(occupancy.HasClippedSamples&&occupancy.HasUnknownDwellTime
                &&occupancy.MinimumInsideSeconds<=occupancy.MaximumInsideSeconds
                &&occupancy.MinimumClippedSeconds<=occupancy.MaximumClippedSeconds,
                "scope history: compressed limit crossings report conservative dwell bounds, never invented exact durations");
        }

        private static void RollFallbackAndTriggerIsolation()
        {
            var scope=new BenchOscilloscope();
            var tip=new BreadboardContactLocation(new NetId("bb.tl.00"),0,BreadboardContactKind.TerminalStrip);
            var ground=new BreadboardContactLocation(new NetId("bb.tl.01"),0,BreadboardContactKind.TerminalStrip);
            scope.Channel(1).Attach(true,tip);
            scope.Channel(1).Attach(false,ground);
            scope.Channel(1).Configure(new ScopeChannelSettings(true,ScopeCoupling.DC,1,1,0));
            var store=new ScopeHistoryStore(4,4);
            for(int i=0;i<=100;i++) store.Append(i*1e-5,new Dictionary<int,double>{{1,i*.01}});
            var run=new TransientResult {Ok=true,Time=new[]{.00098,.00099,.001},ScopeHistory=store.Snapshot(),
                ReceiverInputTopology=scope.InputTopology,StepSeconds=1e-5};
            run.ReceiverSettingsByChannel.Add(1,scope.Channel(1).Settings);
            run.ReceiverVoltageByChannel.Add(1,new[]{.98,.99,1.0});
            scope.Configure(new ScopeAcquisitionSettings(.0001,1e-5,1,0,ScopeTriggerSlope.Rising,ScopeTriggerMode.Roll,.2,false));
            var rolling=BenchScopeAcquisition.FromTransient(scope,run,true,true);
            SelfTestHost.Check(rolling.Ok&&rolling.IsHistorySummary&&!rolling.Triggered&&rolling.Time.Length==0,
                "scope history: Roll uses retained evidence when the raw ring cannot span the display window",rolling.Status);
            scope.Configure(new ScopeAcquisitionSettings(.0001,1e-5,1,.5,ScopeTriggerSlope.Rising,ScopeTriggerMode.Normal,.2,false));
            var normal=BenchScopeAcquisition.FromTransient(scope,run,true,true);
            SelfTestHost.Check(!normal.IsHistorySummary,
                "scope history: Normal trigger never substitutes a compressed history frame for raw trigger evidence",normal.Status);
            scope.Configure(new ScopeAcquisitionSettings(.0001,1e-5,1,.5,ScopeTriggerSlope.Rising,ScopeTriggerMode.Single,.2,false));
            var single=BenchScopeAcquisition.FromTransient(scope,run,true,true);
            SelfTestHost.Check(!single.IsHistorySummary,
                "scope history: Single trigger remains raw-only",single.Status);
        }

        private static void LegalDisplayFitting()
        {
            var ordinary=ScopeVoltageDisplayRange.Fit(5,5);
            var huge=ScopeVoltageDisplayRange.Fit(-1e300,1e300);
            var settings=new ScopeChannelSettings(true,ScopeCoupling.DC,10,1,0);
            var fitted=huge.Apply(settings);
            SelfTestHost.Check(ordinary.IncludesZero&&ordinary.ContainsRequestedExtrema
                &&huge.IncludesZero&&!huge.ContainsRequestedExtrema&&huge.ReachedDivisionLimit
                &&fitted.VoltsPerDivision==100&&fitted.InputResistanceOhms==settings.InputResistanceOhms
                &&double.IsFinite(huge.NormalizedDivision(double.MaxValue)),
                "scope display: bounded automatic fitting never changes receiver loading or throws for finite extreme voltages");
        }

        private static void SummaryExport()
        {
            var store=new ScopeHistoryStore();
            store.Append(0,V(0)); store.Append(1,V(1));
            var window=store.Snapshot().Select(0,1);
            var frame=new ScopeFrame("history fixture",historyWindow:window);
            var package=ScopeCaptureExport.Create(frame,double.NaN,double.NaN);
            SelfTestHost.Check(frame.Ok&&frame.Time.Length==0&&frame.Traces.Count==0
                &&package.IsHistorySummary&&package.WaveformFileName=="history-buckets.csv"
                &&package.MeasurementsFileName=="history-statistics.csv"
                &&package.WaveformCsv.Contains("min_accepted_step_s")
                &&package.MetadataJson.Contains("cursorMeasurementsAvailable")
                &&Refuses(()=>ScopeMeasurements.Measure(frame,1,0,1)),
                "scope history: summary export is distinct from raw waveform and refuses raw cursor interpolation");
        }
    }
}
