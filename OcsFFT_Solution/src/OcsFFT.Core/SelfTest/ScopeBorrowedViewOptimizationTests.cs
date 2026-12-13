using System;
using System.Text.Json;
using Enf.OcsFFT.Core.Lab.Solver;
namespace Enf.OcsFFT.Core
{
    internal static class ScopeBorrowedViewOptimizationTests
    {
        internal static void Run()
        {
            foreach(int count in new[]{2,3,17,257,4097})
            {
                var time=new double[count]; var samples=new double[count];
                for(int i=0;i<count;i++)
                {
                    time[i]=i==0?0:time[i-1]+.001*(1+i%7);
                    samples[i]=2+Math.Sin(i*.31)+(i%19==0?3:0);
                }
                var trace=new ScopeTrace(1,time,samples);
                var frame=new ScopeFrame("borrowed parity",time,new[]{trace},triggerAbsoluteSeconds:2);
                double end=time[count-1];
                foreach(double a in new[]{0,time[count/2],end*.143,end})
                    foreach(double b in new[]{0,time[count/2],end*.817,end})
                        Compare(ScopeMeasurements.Measure(frame,1,a,b),LegacyScopeMeasurements.Measure(frame,1,a,b));
                var actual=ScopeCaptureExport.Create(frame,end*.143,end*.817);
                var expected=LegacyScopeCaptureExport.Create(frame,end*.143,end*.817);
                SelfTestHost.Check(actual.WaveformCsv==expected.WaveformCsv&&actual.MeasurementsCsv==expected.MeasurementsCsv&&PreservesLegacyMetadata(actual.MetadataJson,expected.MetadataJson),
                    "scope borrowed buffers: original CSV retained byte-for-byte and legacy metadata fields preserved");
                var mutableTime=frame.Time; var mutableSamples=trace.Samples;
                double retainedTime=frame.TimeSpan[0],retainedSample=trace.SampleSpan[0];
                mutableTime[0]=99; mutableSamples[0]=99; time[0]=100; samples[0]=100;
                SelfTestHost.Check(frame.TimeSpan[0]==retainedTime&&trace.SampleSpan[0]==retainedSample&&trace.SampleCount==count&&
                    ReferenceEquals(frame.Traces,frame.Traces),
                    "scope borrowed buffers: caller inputs and legacy clone getters cannot mutate snapshot; trace wrapper reused");
            }
            foreach(double level in new[]{0.0,1e-200,1e200,-3.0})
            {
                var t=new[]{0.0,.1,.3,1.0};
                var frame=new ScopeFrame("scale parity",t,new[]{new ScopeTrace(1,t,new[]{level,level,level,level})});
                Compare(ScopeMeasurements.Measure(frame,1,.05,.4),LegacyScopeMeasurements.Measure(frame,1,.05,.4));
            }
        }
        private static bool PreservesLegacyMetadata(string actual,string expected)
        {
            using(var current=JsonDocument.Parse(actual))
            using(var legacy=JsonDocument.Parse(expected))
            {
                foreach(var field in legacy.RootElement.EnumerateObject())
                {
                    JsonElement value;
                    if(!current.RootElement.TryGetProperty(field.Name,out value)||value.GetRawText()!=field.Value.GetRawText()) return false;
                }
                return current.RootElement.GetProperty("inputTopology").GetInt32()==0
                    &&current.RootElement.GetProperty("sourceTimeline").ValueKind==JsonValueKind.Null
                    &&current.RootElement.GetProperty("internalStepSeconds").ValueKind==JsonValueKind.Null
                    &&current.RootElement.GetProperty("timeAnchor").GetString()=="trigger or untriggered display anchor";
            }
        }
        private static void Compare(ScopeWindowMeasurement a,ScopeWindowMeasurement b)
        {
            SelfTestHost.Check(a.Channel==b.Channel&&a.CursorASeconds==b.CursorASeconds&&a.CursorBSeconds==b.CursorBSeconds&&
                a.CursorAVolts==b.CursorAVolts&&a.CursorBVolts==b.CursorBVolts&&a.MinimumVolts==b.MinimumVolts&&a.MaximumVolts==b.MaximumVolts&&
                a.MeanVolts==b.MeanVolts&&a.RmsVolts==b.RmsVolts&&a.AcRmsVolts==b.AcRmsVolts&&a.IntegralVoltSeconds==b.IntegralVoltSeconds,
                "scope bounded cursor integration: original accumulation order and complete measurement retained");
        }
    }
}
