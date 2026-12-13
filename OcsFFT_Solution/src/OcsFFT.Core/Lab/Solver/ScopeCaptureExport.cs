using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using System.Text.Json;
using Enf.OcsFFT.Core.Lab.Domain;

namespace Enf.OcsFFT.Core.Lab.Solver
{
    public sealed class ScopeCapturePackage
    {
        public string WaveformFileName { get; internal set; }="waveform.csv";
        public string MeasurementsFileName { get; internal set; }="measurements.csv";
        public bool IsHistorySummary { get; internal set; }
        public string WaveformCsv { get; internal set; }
        public string MeasurementsCsv { get; internal set; }
        public string MetadataJson { get; internal set; }
        public IReadOnlyDictionary<string,string> AnalysisFiles { get; internal set; }
            =new System.Collections.ObjectModel.ReadOnlyDictionary<string,string>(new Dictionary<string,string>());
    }
    /// <summary>Deterministic export of an immutable captured frame, not the
    /// current front-panel settings. Filesystem/archive I/O belongs to the UI.</summary>
    public static class ScopeCaptureExport
    {
        private static string N(double x) { return double.IsFinite(x)?x.ToString("R",CultureInfo.InvariantCulture):""; }
        public static ScopeCapturePackage Create(ScopeFrame frame,double cursorA,double cursorB,int stepChannel=0,ScopeStepResponseRequest stepRequest=null)
        {
            if(frame==null||!frame.Ok) throw new ArgumentException("A valid captured scope frame is required for export.");
            if((stepChannel==0)!=(stepRequest==null))
                throw new ArgumentException("Step channel and explicit references must be supplied together.");
            if(frame.IsHistorySummary)
            {
                if(stepRequest!=null) throw new ArgumentException("Step response export requires raw samples, not compressed history.");
                return ScopeHistoryExport.Create(frame);
            }
            var traces=new List<ScopeTrace>(frame.Traces); traces.Sort((a,b)=>a.Channel.CompareTo(b.Channel));
            var time=frame.TimeSpan;
            bool rolling=frame.Acquisition!=null&&frame.Acquisition.Mode==ScopeTriggerMode.Roll&&!frame.IsStatic;
            var csv=new StringBuilder(rolling?"time_before_newest_sample_s,time_absolute_simulation_s":"time_relative_to_trigger_s,time_absolute_simulation_s");
            var measurements=new StringBuilder("channel,cursor_A_s,cursor_B_s,cursor_A_V,cursor_B_V,delta_s,delta_V,reciprocal_interval_Hz,secant_V_per_s,window_min_V,window_max_V,window_Vpp,window_mean_V,window_RMS_V,window_AC_RMS_V,window_integral_V_s\n");
            foreach(var trace in traces)
            {
                csv.Append(",CH").Append(trace.Channel).Append("_V");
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
                foreach(var trace in traces) csv.Append(',').Append(N(trace.SampleSpan[i]));
                csv.Append('\n');
            }
            string metadata=JsonSerializer.Serialize(new {format="Circuit Laboratory scope capture",formatVersion=1,simulated=true,
                frame.Status,frame.Triggered,frame.IsStatic,frame.TriggerAbsoluteSeconds,triggerCrossing=frame.TriggerCrossing,sampleCount=time.Length,
                timeAnchor=rolling?"newest accepted physical sample":"trigger or untriggered display anchor",sourceTimeline=frame.SourceTimeline,internalStepSeconds=frame.IntegrationStepSeconds,currentMaximumIntegrationStepSeconds=frame.MaximumIntegrationStepSeconds,
                generatorBoundaryEvidence=GeneratorBoundaryReport.ReceiptMetadata(frame.GeneratorBoundaries),
                sourceTimelineMeaning="Latest accepted source law only. Live source edits may occur inside this record; timestamps are physical seconds and the sample time vector is authoritative when the integration step changes.",
                initialState=frame.InitialState,scheduledEvents=frame.ScheduledEvents,modelFidelity=frame.Fidelity,inputTopology=frame.InputTopology,acquisition=frame.Acquisition,channelSettings=frame.ChannelSettings,cursors=new {aSeconds=cursorA,bSeconds=cursorB},
                measurementMethod="Time-weighted exact integrals of piecewise-linear captured receiver samples; reciprocal cursor interval is NOT a measured signal frequency. Window integral uses ascending time even if cursors are reversed.",
                limitations="Simulated, not a calibrated hardware measurement. Export contains receiver samples, not raw solver signals. Static snapshots have no absolute simulation time. Settings metadata may be absent for externally constructed frames. No circuit/netlist is embedded; this archive alone cannot reproduce the circuit."},new JsonSerializerOptions {WriteIndented=true});
            return new ScopeCapturePackage {WaveformCsv=csv.ToString(),MeasurementsCsv=measurements.ToString(),MetadataJson=metadata,
                AnalysisFiles=ScopeSignalAnalysisExport.Create(frame,stepChannel,stepRequest)};
        }
    }
}
