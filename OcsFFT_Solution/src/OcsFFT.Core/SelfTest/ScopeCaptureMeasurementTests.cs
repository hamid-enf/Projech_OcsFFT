using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text.Json;
using Enf.OcsFFT.Core.Lab.Domain;
using Enf.OcsFFT.Core.Lab.Solver;
namespace Enf.OcsFFT.Core
{
    internal static class ScopeCaptureMeasurementTests
    {
        public static void Run()
        {
            ScopeBorrowedViewOptimizationTests.Run();
            var time=new[]{0.0,1.0,3.0}; var samples=new[]{1.0,3.0,3.0};
            var settings=new Dictionary<int,ScopeChannelSettings>{{1,new ScopeChannelSettings(true,ScopeCoupling.DC,10,1,0,receiverBandwidthHz:1000)}};
            var frame=new ScopeFrame("SIMULATED",time,new[]{new ScopeTrace(3,time,samples),new ScopeTrace(1,time,samples)},true,settings:settings,triggerAbsoluteSeconds:10);
            var m=ScopeMeasurements.Measure(frame,1,0,3);
            SelfTestHost.Check(Math.Abs(m.MeanVolts-8.0/3)<1e-12&&Math.Abs(m.RmsVolts-Math.Sqrt(67)/3)<1e-12
                &&Math.Abs(m.AcRmsVolts-1/Math.Sqrt(3))<1e-12&&Math.Abs(m.IntegralVoltSeconds-8)<1e-12,
                "scope window: exact time-weighted ramp/flat mean, RMS, AC RMS and integral on irregular samples");
            m=ScopeMeasurements.Measure(frame,1,2,.5);
            SelfTestHost.Check(m.CursorAVolts==3&&m.CursorBVolts==2&&m.DeltaSeconds== -1.5&&m.DeltaVolts== -1
                &&Math.Abs(m.MeanVolts-17.0/6)<1e-12&&Math.Abs(m.RmsVolts-Math.Sqrt(73)/3)<1e-12&&Math.Abs(m.IntegralVoltSeconds-4.25)<1e-12,
                "scope window: clipped endpoints interpolate, reversed cursors retain signed delta and ascending window integral");
            m=ScopeMeasurements.Measure(frame,1,1,1);
            SelfTestHost.Check(m.MeanVolts==3&&m.RmsVolts==3&&m.AcRmsVolts==0&&double.IsNaN(m.ReciprocalIntervalHz),
                "scope window: coincident cursors give point value without fake infinite signal frequency");
            bool refused=false; try { ScopeMeasurements.Measure(frame,1,-.01,2); } catch(ArgumentException) { refused=true; }
            SelfTestHost.Check(refused,"scope window: no silent extrapolation outside captured record");
            refused=false; try { ScopeMeasurements.Measure(frame,2,0,1); } catch(ArgumentException) { refused=true; }
            SelfTestHost.Check(refused,"scope window: absent channel is not replaced by zero volts");
            time[0]=100; samples[0]=100; settings[1]=settings[1].WithDisplay(10,0);
            SelfTestHost.Check(frame.Time[0]==0&&frame.Traces[0].Samples[0]==1&&frame.ChannelSettings[1].VoltsPerDivision==1,
                "scope capture: waveform/time/settings metadata are immutable snapshots, not current front-panel fields");
            CultureInfo original=CultureInfo.CurrentCulture;
            try
            {
                CultureInfo.CurrentCulture=CultureInfo.GetCultureInfo("de-DE");
                var package=ScopeCaptureExport.Create(frame,.5,2);
                SelfTestHost.Check(package.WaveformCsv.StartsWith("time_relative_to_trigger_s,time_absolute_simulation_s,CH1_V,CH3_V\n0,10,1,1\n")
                    &&package.MeasurementsCsv.Contains("1,0.5,2,2,3,1.5,1,"),
                    "scope capture export: invariant numeric CSV, stable channel order, paired physical time and receiver values");
                using(var metadata=JsonDocument.Parse(package.MetadataJson))
                {
                    SelfTestHost.Check(metadata.RootElement.GetProperty("simulated").GetBoolean()
                        &&metadata.RootElement.GetProperty("channelSettings").GetProperty("1").GetProperty("ReceiverBandwidthHz").GetDouble()==1000,
                        "scope capture export: machine-readable simulated flag and acquisition-time receiver metadata");
                }
                SelfTestHost.Check(package.WaveformCsv==ScopeCaptureExport.Create(frame,.5,2).WaveformCsv,
                    "scope capture export: same immutable frame produces deterministic waveform content");
                var staticFrame=new ScopeFrame("DC SNAPSHOT",new[]{0.0,1.0},new[]{new ScopeTrace(1,new[]{0.0,1.0},new[]{2.0,2.0})},isStatic:true);
                var dc=ScopeCaptureExport.Create(staticFrame,0,1);
                SelfTestHost.Check(dc.WaveformCsv.Contains("\n0,,2\n")&&dc.MetadataJson.Contains("DC SNAPSHOT"),
                    "scope capture export: static snapshot cannot invent an absolute transient time axis");
            }
            finally { CultureInfo.CurrentCulture=original; }
            refused=false; try { new ScopeFrame("bad",new[]{1.0,0.0}); } catch(ArgumentException) { refused=true; }
            SelfTestHost.Check(refused,"scope capture: invalid frame chronology refused before measurement/export");
        }
    }
}
