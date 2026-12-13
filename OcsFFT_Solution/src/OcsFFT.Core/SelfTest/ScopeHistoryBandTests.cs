using System;
using System.Collections.Generic;
using System.Text.Json;
using Enf.OcsFFT.Core.Lab.Solver;

namespace Enf.OcsFFT.Core
{
    internal static class ScopeHistoryBandTests
    {
        private static Dictionary<int,double> V(double value) { return new Dictionary<int,double>{{1,value}}; }
        private static bool Near(double a,double b) { return Math.Abs(a-b)<1e-12; }
        internal static void Run()
        {
            var a=ScopeHistoryBucket.Segment(0,1,V(0),V(10));
            var b=ScopeHistoryBucket.Segment(1,2,V(10),V(-5));
            var merged=ScopeHistoryBucket.Merge(a,b);
            var window=new ScopeHistoryWindow(0,2,new[]{merged},0);
            var bands=window.RangeBands(1);
            var band=bands.Bands[0];
            SelfTestHost.Check(bands.Bands.Count==1&&band.MinimumVolts==-5&&band.MaximumVolts==10
                &&band.AcceptedIntervalCount==2&&band.StartAbsoluteSeconds==0&&band.EndAbsoluteSeconds==2,
                "history range bands: one independent interval range, not a fabricated extrema polyline");
            ScopeHistoryBandProjection projection;
            bool visible=band.TryProject(.5,1.5,-2,6,out projection);
            SelfTestHost.Check(visible&&projection.LeftFraction==0&&projection.RightFraction==1
                &&projection.LowerFraction==0&&projection.UpperFraction==1&&projection.TimeClipped&&projection.VoltageClipped,
                "history range bands: clip physical intervals and voltage ranges before normalized projection");
            SelfTestHost.Check(!band.TryProject(3,4,-2,6,out projection)&&projection==null,
                "history range bands: offscreen time interval has no invented boundary sample");
            var query=new ScopeHistoryIntervalQuery(window,.25,.75);
            var bounds=query.RequestedVoltageBounds[1];
            SelfTestHost.Check(query.LeadingExtraSeconds==.25&&query.TrailingExtraSeconds==1.25
                &&query.RequestedCoverageFraction==1&&!query.ExactlyMatchesRequest
                &&query.Intersections.Count==1&&!query.Intersections[0].PartialBucketMomentsKnown,
                "history query: moments cover whole boundary buckets, not duration-scaled partial moments");
            SelfTestHost.Check(bounds.UniqueRetainedWitnessCount==0&&bounds.MinimumLowerBoundVolts==-5
                &&bounds.MinimumUpperBoundVolts==10&&bounds.MaximumLowerBoundVolts==-5&&bounds.MaximumUpperBoundVolts==10
                &&!bounds.MinimumIsExactlyWitnessed&&!bounds.MaximumIsExactlyWitnessed,
                "history requested bounds: extrema outside the request are not falsely asserted to occur inside it");
            var witnessed=new ScopeHistoryRequestedVoltageBounds(window,1,.5,1.5);
            SelfTestHost.Check(witnessed.WitnessedMaximumVolts==10&&witnessed.WitnessedMaximumAtSeconds==1
                &&witnessed.MaximumIsExactlyWitnessed&&!witnessed.MinimumIsExactlyWitnessed,
                "history requested bounds: only retained witnesses inside the requested interval tighten the range");
            var missing=new ScopeHistoryIntervalQuery(window,-1,1);
            SelfTestHost.Check(missing.RequestedStartUnavailable&&!missing.RequestedEndUnavailable
                &&Near(missing.RequestedCoverageFraction,.5)&&!missing.RequestedVoltageBounds[1].CoversWholeRequest,
                "history query: missing requested time is not silently covered by voltage bounds");
            var empty=new ScopeHistoryIntervalQuery(window,3,4);
            SelfTestHost.Check(!empty.HasData&&!empty.RetainedStartSeconds.HasValue&&empty.CompleteBucketStatistics.Count==0
                &&!empty.RequestedVoltageBounds[1].MinimumLowerBoundVolts.HasValue,
                "history query: absent overlap has no fabricated zero voltage statistics");
            var constantWindow=new ScopeHistoryWindow(0,1,new[]{ScopeHistoryBucket.Segment(0,1,V(4),V(4))},0);
            var constant=constantWindow.RangeBands(1).Bands[0];
            SelfTestHost.Check(constant.TryProject(0,1,-double.MaxValue,double.MaxValue,out projection)
                &&double.IsFinite(projection.LowerFraction)&&projection.LowerFraction==projection.UpperFraction,
                "history band projection: opposite finite limits and constant ranges do not produce infinite rectangle geometry");
            var files=ScopeHistoryBandExport.QueryFiles(query);
            using(var json=JsonDocument.Parse(files["history-query.json"]))
                SelfTestHost.Check(!json.RootElement.GetProperty("waveformSamplesIncluded").GetBoolean()
                    &&!json.RootElement.GetProperty("partialBucketMomentInterpolation").GetBoolean(),
                    "history query export: explicitly distinct from raw waveform and exact partial moments");
            var frame=new ScopeFrame("pinned history fixture",historyWindow:window,triggerAbsoluteSeconds:2,
                settings:new Dictionary<int,Enf.OcsFFT.Core.Lab.Domain.ScopeChannelSettings>
                {{1,new Enf.OcsFFT.Core.Lab.Domain.ScopeChannelSettings(true,Enf.OcsFFT.Core.Lab.Domain.ScopeCoupling.DC,10,1,0)}});
            var captured=ScopeHistoryBandExport.CapturedQueryFiles(frame,query);
            SelfTestHost.Check(ScopeHistoryBandExport.ProjectionCsv(frame).Contains("1,0,2,-4,4,true,0,1,0,1,false,true"),
                "history projection export: captured voltage bounds accompany geometry so it cannot be confused with a later live auto-fit viewport");
            bool refused=false;
            try { ScopeHistoryBandExport.CapturedQueryFiles(new ScopeFrame("different capture",historyWindow:constantWindow),query); }
            catch(ArgumentException) { refused=true; }
            SelfTestHost.Check(captured.ContainsKey("history-query-capture.json")
                &&captured.ContainsKey("history-query-requested-range-bounds.csv")&&refused,
                "history query provenance: a different live capture cannot silently replace the pinned window behind an export");
            SelfTestHost.Check(ScopeHistoryBandExport.BandsCsv(window).Contains("1,0,2,-5,10,2,true"),
                "history band export: physical whole-bucket range schema retains coarsening identity");
        }
    }
}
