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
        public string ChannelLayout = "Real";
        public string Units = "FS";
        public DateTime CreatedUtc = DateTime.UtcNow;
    }

    public sealed class FftWaveHandoffPayload
    {
        public double[] Primary = new double[0];
        public double[] Secondary = new double[0];
        public double SampleRateHz = 48000.0;
        public string Label = "FFT Spectrum Editor";
        public string ChannelLayout = "Real";
        public string Units = "FS";
        public string TargetInstrumentId = "arb-editor";
        public DateTime CreatedUtc = DateTime.UtcNow;
    }

    public static class DspLabBridge
    {
        private static readonly object Gate = new object();
        private static DspLabStimulusPayload _latest;

        public static event EventHandler<DspLabStimulusPayload> StimulusPublished;

        /// <summary>Registered by MainWindow so child instruments can focus/open another workbench instrument cleanly.</summary>
        public static Action<string> OpenInstrumentHandler;

        /// <summary>Registered by MainWindow so FFT Analyzer Spectrum Editor can route reconstructed IFFT waveforms into ArbWaveEditor or SignalLab.</summary>
        public static Action<FftWaveHandoffPayload> FftHandoffHandler;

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
                ChannelLayout = (secondary != null && secondary.Length > 0) ? "IQ" : "Real",
                Units = "FS",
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

        public static bool PublishFftWaveform(double[] primary, double[] secondary, double sampleRateHz, string label, string targetInstrumentId)
        {
            if (primary == null || primary.Length == 0) return false;
            Action<FftWaveHandoffPayload> h = FftHandoffHandler;
            if (h == null) return false;
            var payload = new FftWaveHandoffPayload
            {
                Primary = (double[])primary.Clone(),
                Secondary = secondary != null && secondary.Length > 0 ? (double[])secondary.Clone() : new double[0],
                ChannelLayout = (secondary != null && secondary.Length > 0) ? "IQ" : "Real",
                SampleRateHz = sampleRateHz > 0.0 ? sampleRateHz : 48000.0,
                Label = string.IsNullOrWhiteSpace(label) ? "FFT Spectrum Editor" : label,
                TargetInstrumentId = string.IsNullOrWhiteSpace(targetInstrumentId) ? "arb-editor" : targetInstrumentId,
                CreatedUtc = DateTime.UtcNow
            };
            h(payload);
            return true;
        }
    }
}
