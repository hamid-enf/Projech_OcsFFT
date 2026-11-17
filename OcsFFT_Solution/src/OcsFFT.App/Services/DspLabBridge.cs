// =====================================================================
// ENF OcsFFT — App / Services / DspLabBridge.cs
// ---------------------------------------------------------------------
// Lightweight in-process bridge between Signal Lab, Oscilloscope, and
// DSP Lab so authored Signal Lab waveforms transfer in one click as
// Vivado/DSP stimulus (including dual I/Q), and DSP Lab can ask the
// workbench shell to open/focus Oscilloscope for real-time capture.
// =====================================================================

using System;

namespace Enf.OcsFFT.App.Services
{
    public sealed class DspLabStimulusPayload
    {
        public double[] Primary = new double[0];
        public double[] Secondary = new double[0];
        public double SampleRateHz = 48000.0;
        public string Label = "Signal Lab";
        public DateTime CreatedUtc = DateTime.UtcNow;
    }

    public static class DspLabBridge
    {
        private static readonly object Gate = new object();
        private static DspLabStimulusPayload _latest;

        public static event EventHandler<DspLabStimulusPayload> StimulusPublished;

        /// <summary>Registered by MainWindow so child instruments can focus/open another workbench instrument cleanly.</summary>
        public static Action<string> OpenInstrumentHandler;

        public static DspLabStimulusPayload LatestStimulus
        {
            get { lock (Gate) { return _latest; } }
        }

        public static void PublishStimulus(double[] primary, double[] secondary, double sampleRateHz, string label)
        {
            if (primary == null || primary.Length == 0) return;
            var payload = new DspLabStimulusPayload
            {
                Primary = (double[])primary.Clone(),
                Secondary = secondary != null && secondary.Length > 0 ? (double[])secondary.Clone() : new double[0],
                SampleRateHz = sampleRateHz > 0.0 ? sampleRateHz : 48000.0,
                Label = string.IsNullOrWhiteSpace(label) ? "Signal Lab" : label,
                CreatedUtc = DateTime.UtcNow
            };
            lock (Gate) { _latest = payload; }
            EventHandler<DspLabStimulusPayload> handler = StimulusPublished;
            if (handler != null) handler(null, payload);
        }

        public static void RequestOpenInstrument(string instrumentId)
        {
            Action<string> h = OpenInstrumentHandler;
            if (h != null && !string.IsNullOrEmpty(instrumentId)) h(instrumentId);
        }
    }
}
