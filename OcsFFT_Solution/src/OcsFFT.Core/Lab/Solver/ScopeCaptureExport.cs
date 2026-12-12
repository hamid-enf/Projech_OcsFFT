using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using System.Text.Json;

namespace Enf.OcsFFT.Core.Lab.Solver
{
    public sealed class ScopeCapturePackage
    {
        public string WaveformCsv { get; internal set; }
        public string MeasurementsCsv { get; internal set; }
        public string MetadataJson { get; internal set; }
    }
    /// <summary>Deterministic export of an immutable captured frame, not the
    /// current front-panel settings. Filesystem/archive I/O belongs to the UI.</summary>
    public static class ScopeCaptureExport
    {
        private static string N(double x) { return double.IsFinite(x)?x.ToString("R",CultureInfo.InvariantCulture):""; }
        public static ScopeCapturePackage Create(ScopeFrame frame,double cursorA,double cursorB)
        {
            if(frame==null||!frame.Ok) throw new ArgumentException("A valid captured scope frame is required for export.");
            var traces=new List<ScopeTrace>(frame.Traces); traces.Sort((a,b)=>a.Channel.CompareTo(b.Channel));
            var time=frame.Time; var data=new List<double[]>();
            var csv=new StringBuilder("time_relative_to_trigger_s,time_absolute_simulation_s");
            var measurements=new StringBuilder("channel,cursor_A_s,cursor_B_s,cursor_A_V,cursor_B_V,delta_s,delta_V,reciprocal_interval_Hz,secant_V_per_s,window_min_V,window_max_V,window_Vpp,window_mean_V,window_RMS_V,window_AC_RMS_V,window_integral_V_s\n");
            foreach(var trace in traces)
            {
                csv.Append(",CH").Append(trace.Channel).Append("_V"); data.Add(trace.Samples);
                var m=ScopeMeasurements.Measure(frame,trace.Channel,cursorA,cursorB);
                measurements.Append(trace.Channel.ToString(CultureInfo.InvariantCulture));
                foreach(double v in new[]{m.CursorASeconds,m.CursorBSeconds,m.CursorAVolts,m.CursorBVolts,m.DeltaSeconds,m.DeltaVolts,m.ReciprocalIntervalHz,m.SecantVoltsPerSecond,
                    m.MinimumVolts,m.MaximumVolts,m.PeakToPeakVolts,m.MeanVolts,m.RmsVolts,m.AcRmsVolts,m.IntegralVoltSeconds}) measurements.Append(',').Append(N(v));
                measurements.Append('\n');
            }
            csv.Append('\n');
            for(int i=0;i<time.Length;i++)
            {
                csv.Append(N(time[i])).Append(',');
                if(frame.TriggerAbsoluteSeconds.HasValue&&!frame.IsStatic) csv.Append(N(frame.TriggerAbsoluteSeconds.Value+time[i]));
                foreach(var values in data) csv.Append(',').Append(N(values[i]));
                csv.Append('\n');
            }
            string metadata=JsonSerializer.Serialize(new {format="Circuit Laboratory scope capture",formatVersion=1,simulated=true,
                frame.Status,frame.Triggered,frame.IsStatic,frame.TriggerAbsoluteSeconds,sampleCount=time.Length,
                acquisition=frame.Acquisition,channelSettings=frame.ChannelSettings,cursors=new {aSeconds=cursorA,bSeconds=cursorB},
                measurementMethod="Time-weighted exact integrals of piecewise-linear captured receiver samples; reciprocal cursor interval is NOT a measured signal frequency. Window integral uses ascending time even if cursors are reversed.",
                limitations="Simulated, not a calibrated hardware measurement. Export contains receiver samples, not raw solver signals. Static snapshots have no absolute simulation time. Settings metadata may be absent for externally constructed frames. No circuit/netlist is embedded; this archive alone cannot reproduce the circuit."},new JsonSerializerOptions {WriteIndented=true});
            return new ScopeCapturePackage {WaveformCsv=csv.ToString(),MeasurementsCsv=measurements.ToString(),MetadataJson=metadata};
        }
    }
}
