using System;
using System.Diagnostics;
using Enf.OcsFFT.Core.Acquisition;
using Enf.OcsFFT.Core.Devices;
using Enf.OcsFFT.Core.Signals;

// In-memory, non-paced read of an already-filled store. See README: this is
// deliberately not an end-to-end or sustained real-time acquisition test.
internal static class Program
{
    private const int SamplesPerChannel = 1200128;
    private const int BlockSize = 4096;
    private const double MetadataRateHz = 3000000;

    private static int Main()
    {
        var device = new InMemoryDevice();
        var session = new PlanarLiveSession(device, SampleCodeFormat.Int16,
            new[] { 0, 1, 2 }, 2097152, null, new[] { "CH1", "CH2", "CH3" });
        try
        {
            var samples = new short[3][];
            for (int ch = 0; ch < samples.Length; ch++)
            {
                samples[ch] = new short[SamplesPerChannel];
                for (int i = 0; i < samples[ch].Length; i++) samples[ch][i] = -1;
            }
            device.Emit(new PlanarFrameGroup
            {
                FirstSampleIndex = 0, SampleCount = SamplesPerChannel, SampleRateHz = MetadataRateHz,
                Format = SampleCodeFormat.Int16, ChannelIds = new[] { "CH1", "CH2", "CH3" },
                LinearMaps = new[] { ChannelLinearMap.Identity(16), ChannelLinearMap.Identity(16), ChannelLinearMap.Identity(16) },
                Int16Planes = samples
            });
            Console.WriteLine("3 channels, int16, preloaded {0} samples/ch, no firing, no concurrent ingest", SamplesPerChannel);
            // Alternate paths to reduce order bias. First two runs warm the JIT.
            for (int run = 0; run < 10; run++)
            {
                bool diagnostic = (run & 1) != 0;
                var sources = new[] {
                    new PlanarChannelStreamSource(session, device, 0, "CH1", MetadataRateHz),
                    new PlanarChannelStreamSource(session, device, 1, "CH2", MetadataRateHz),
                    new PlanarChannelStreamSource(session, device, 2, "CH3", MetadataRateHz) };
                int checks = 0;
                int steps = (SamplesPerChannel + BlockSize - 1) / BlockSize;
                var diag = diagnostic ? new PlanarAdvancedTriggerDiagnostics() : null;
                var watch = Stopwatch.StartNew();
                var capture = PlanarAdvancedTriggerRunner.Capture(session, sources,
                    new EdgeStreamTrigger(0, TriggerEdge.Rising), 0, -1, 32, 32,
                    MetadataRateHz, BlockSize, delegate { return ++checks >= 2 * steps; }, diag);
                watch.Stop();
                if (capture != null || sources[0].EmitWireIndex != SamplesPerChannel
                    || sources[1].EmitWireIndex != SamplesPerChannel || sources[2].EmitWireIndex != SamplesPerChannel
                    || (diag != null && (diag.Examined != SamplesPerChannel || diag.Outcome != "cancelled")))
                    throw new InvalidOperationException("Unexpected result: the timed scan is incomplete.");
                Console.WriteLine("run {0} {1}{2}: {3:F3} ms; {4:F2} Msample/s/ch",
                    run + 1, diagnostic ? "diagnostics on" : "diagnostics off", run < 2 ? " (warmup)" : "",
                    watch.Elapsed.TotalMilliseconds, SamplesPerChannel / watch.Elapsed.TotalSeconds / 1e6);
            }
            return 0;
        }
        finally { session.Dispose(); device.Dispose(); }
    }

    private sealed class InMemoryDevice : IPlanarAcquisitionDevice, IDeviceChannelClockDomains
    {
        private readonly object _clock = new object();
        public object ClockIdentityForChannel(string channelId) { return _clock; }
        public bool SupportsPlanarFrames { get { return true; } }
        public DeviceCapabilities Capabilities { get { return null; } }
        public DeviceState State { get { return DeviceState.Streaming; } }
        public event EventHandler<PlanarFrameEventArgs> PlanarDataAvailable;
        public event EventHandler<DeviceDataEventArgs> DataAvailable { add { } remove { } }
        public event EventHandler<DeviceErrorEventArgs> Error { add { } remove { } }
        public event EventHandler Completed { add { } remove { } }
        public void Open() { }
        public void Close() { }
        public void Configure(AcquisitionRequest request) { }
        public void Start() { }
        public void Stop() { }
        public void Dispose() { }
        public void Emit(PlanarFrameGroup frame)
        {
            EventHandler<PlanarFrameEventArgs> handler = PlanarDataAvailable;
            if (handler != null) handler(this, new PlanarFrameEventArgs(frame));
        }
    }
}
