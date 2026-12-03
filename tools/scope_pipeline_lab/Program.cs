// Headless diagnostic exercise, not a physical board or WPF rendering test.
// Uses the existing FakeEnfBoard through reflection so the lab does not ship
// fake hardware in production APIs. It sends actual ENF datagrams to EnfDevice.
using System;
using System.Diagnostics;
using System.IO;
using System.Globalization;
using System.Text.RegularExpressions;
using System.Reflection;
using System.Threading;
using Enf.OcsFFT.Core;
using Enf.OcsFFT.Core.Acquisition;
using Enf.OcsFFT.Core.Devices;
using Enf.OcsFFT.Core.Signals;
using Enf.OcsFFT.Transport;

static class Program
{
    const int Rate = 3000000, PerPacket = 192, Packets = 160;
    static short Code(int ch, long g)
    {
        return (short)(((g % 512) < 256 ? -8000 : 8000) + ch * 1500 + (g % 13));
    }
    static byte[] Packet(uint seq)
    {
        byte[][] parts = new byte[5][];
        parts[0] = EnfProtocol.StreamHeader(1, 1, seq);
        parts[1] = BitConverter.GetBytes(1000000UL + (ulong)(seq * PerPacket / 3));
        for (int ch = 0; ch < 3; ch++)
        {
            var bytes = new byte[2 * PerPacket];
            for (int i = 0; i < PerPacket; i++)
            {
                ushort v = unchecked((ushort)Code(ch, (long)seq * PerPacket + i));
                bytes[2*i] = (byte)v; bytes[2*i+1] = (byte)(v >> 8);
            }
            parts[ch + 2] = EnfProtocol.Chunk((byte)ch, bytes);
        }
        using (var m = new MemoryStream()) { foreach (var p in parts) m.Write(p, 0, p.Length); return m.ToArray(); }
    }
    static void Require(bool condition, string detail)
    {
        if (!condition) throw new Exception(detail);
    }
    static PlanarChannelStreamSource[] Sources(PlanarLiveSession s, EnfDevice d)
    {
        return new[] { new PlanarChannelStreamSource(s, d, 0, "CH1", Rate),
            new PlanarChannelStreamSource(s, d, 1, "CH2", Rate),
            new PlanarChannelStreamSource(s, d, 2, "CH3", Rate) };
    }
    static void ByteCase()
    {
        var t = typeof(EnfDevice).Assembly.GetType("Enf.OcsFFT.Transport.FakeEnfBoard", true);
        object fake = Activator.CreateInstance(t, true);
        t.GetField("LinkBudgetBps").SetValue(fake, 100000000u);
        t.GetField("BoardId").SetValue(fake, "FAKE-LAB");
        using (var dev = new EnfDevice((ITransport)fake, (IEnfDatagramSource)t.GetField("Source").GetValue(fake), null))
        {
            dev.Open();
            var req = new AcquisitionRequest {SampleRateHz = Rate, ResolutionBits = 8};
            for (int ch = 1; ch <= 3; ch++) req.Channels.Add(new ChannelRequest {ChannelId = "CH" + ch});
            dev.Configure(req, EnfProtocol.TmRaw, 1);
            using (var session = new PlanarLiveSession(dev, SampleCodeFormat.Int8, new[] {0,1,2}, 65536, null, new[] {"CH1","CH2","CH3"}))
            {
                dev.Start();
                var parts = new byte[5][];
                parts[0] = EnfProtocol.StreamHeader(1, (ushort)(1 | (EnfProtocol.FmtI8 << 1)), 0);
                parts[1] = BitConverter.GetBytes(1000000UL);
                for (int ch = 0; ch < 3; ch++)
                {
                    var bytes = new byte[PerPacket];
                    for (int i = 0; i < PerPacket; i++) bytes[i] = unchecked((byte)(sbyte)(i - 96 + ch * 11));
                    parts[ch+2] = EnfProtocol.Chunk((byte)ch, bytes);
                }
                using (var stream = new MemoryStream())
                {
                    foreach (var part in parts) stream.Write(part, 0, part.Length);
                    t.GetMethod("PushData").Invoke(fake, new object[] {stream.ToArray()});
                }
                Require(SpinWait.SpinUntil(() => session.IngestedFrames >= 1, 5000), "8-bit frame timeout");
                var maps = new ChannelLinearMap[3];
                for (int ch = 0; ch < 3; ch++) maps[ch] = session.UpdateConditioningMap(ch, new ScopeChannel());
                var builder = new PlanarDisplayFrameBuilder(session.Store, 512, 32);
                Require(builder.TryBuildWithProcessing(0, (PerPacket + 0.25) / Rate, maps, new[] {false,false,false}, null, AcquireMode.Sample, 1, 4, 1), "8-bit builder refused");
                for (int ch = 0; ch < 3; ch++)
                    for (int i = 0; i < PerPacket; i++)
                    {
                        double raw;
                        var expected = unchecked((sbyte)(i - 96 + ch * 11));
                        Require(session.Store.TryReadRawSample(ch, i, out raw) && raw == expected, "8-bit code mismatch ch="+ch+" i="+i);
                        Require(Math.Abs(builder.Values[ch][i] - maps[ch].MapValue(expected)) < 1e-10, "8-bit display mismatch ch="+ch+" i="+i);
                    }
                Console.WriteLine("PASS 3ch 8-bit fake UDP -> store -> display, every sample independently checked");
                dev.Stop();
            }
        }
    }

    static void FractionalRateCase(double rate)
    {
        var t = typeof(EnfDevice).Assembly.GetType("Enf.OcsFFT.Transport.FakeEnfBoard", true);
        object fake = Activator.CreateInstance(t, true);
        t.GetField("LinkBudgetBps").SetValue(fake, 100000000u);
        t.GetField("BoardId").SetValue(fake, "FAKE-LAB");
        using (var dev = new EnfDevice((ITransport)fake, (IEnfDatagramSource)t.GetField("Source").GetValue(fake), null))
        {
            dev.Open();
            var req = new AcquisitionRequest {SampleRateHz = rate, ResolutionBits = 8};
            for (int ch = 1; ch <= 3; ch++) req.Channels.Add(new ChannelRequest {ChannelId = "CH" + ch});
            dev.Configure(req, EnfProtocol.TmRaw, 1);
            double grid = dev.EffectiveSampleRateHz;
            using (var session = new PlanarLiveSession(dev, SampleCodeFormat.Int8, new[] {0,1,2}, 65536, null, new[] {"CH1","CH2","CH3"}))
            {
                dev.Start();
                var parts = new byte[5][];
                parts[0] = EnfProtocol.StreamHeader(1, (ushort)(1 | (EnfProtocol.FmtI8 << 1)), 0);
                parts[1] = BitConverter.GetBytes(1000000UL);
                for (int ch = 0; ch < 3; ch++)
                {
                    var bytes = new byte[PerPacket];
                    for (int i = 0; i < PerPacket; i++) bytes[i] = unchecked((byte)(sbyte)(i - 96 + ch * 11));
                    parts[ch+2] = EnfProtocol.Chunk((byte)ch, bytes);
                }
                using (var stream = new MemoryStream())
                {
                    foreach (var part in parts) stream.Write(part, 0, part.Length);
                    t.GetMethod("PushData").Invoke(fake, new object[] {stream.ToArray()});
                }
                Require(SpinWait.SpinUntil(() => session.IngestedFrames >= 1, 5000), "fractional frame timeout");
                var maps = new ChannelLinearMap[3];
                for (int ch = 0; ch < 3; ch++) maps[ch] = session.UpdateConditioningMap(ch, new ScopeChannel());
                var builder = new PlanarDisplayFrameBuilder(session.Store, 512, 32);
                Require(builder.TryBuildWithProcessing(0, (PerPacket + 0.25) / grid, maps,
                    new[] {false,false,false}, null, AcquireMode.Sample, 1, 4, 1) && builder.Count == PerPacket,
                    "fractional display builder refused " + rate);
                Require(Math.Abs(builder.Times[PerPacket - 1] - (PerPacket - 1) / grid) < 1e-12,
                    "fractional display time coordinates differ from echoed grid " + rate);
                Require(Enf.OcsFFT.App.Views.PlanarFrameExchange<object>.ClockMatches(builder.Snapshot.SampleRateHz, grid),
                    "fractional store clock differs from configured grid " + rate);
                Require(!Enf.OcsFFT.App.Views.PlanarFrameExchange<object>.ClockMatches(builder.Snapshot.SampleRateHz, grid * 1.001),
                    "fractional clock guard accepted mismatch " + rate);
                for (int ch = 0; ch < 3; ch++) for (int i = 0; i < PerPacket; i++)
                {
                    var expected = unchecked((sbyte)(i - 96 + ch * 11));
                    Require(Math.Abs(builder.Values[ch][i] - maps[ch].MapValue(expected)) < 1e-10,
                        "fractional display mismatch " + rate + " ch=" + ch + " i=" + i);
                }
                dev.Stop();
            }
        }
        Console.WriteLine("PASS fractional fake ENF grid -> store -> builder clock: " + rate.ToString("R", CultureInfo.InvariantCulture));
    }

    static void ReplayCase(bool recoverable)
    {
        var t = typeof(EnfDevice).Assembly.GetType("Enf.OcsFFT.Transport.FakeEnfBoard", true);
        object fake = Activator.CreateInstance(t, true);
        t.GetField("LinkBudgetBps").SetValue(fake, 100000000u);
        t.GetField("BoardId").SetValue(fake, "FAKE-LAB");
        t.GetField("BoardModel").SetValue(fake, "Synthetic pipeline lab");
        using (var dev = new EnfDevice((ITransport)fake, (IEnfDatagramSource)t.GetField("Source").GetValue(fake), null))
        {
            dev.Open();
            var req = new AcquisitionRequest {SampleRateHz = Rate, ResolutionBits = 16};
            for (int ch = 1; ch <= 3; ch++) req.Channels.Add(new ChannelRequest {ChannelId = "CH" + ch});
            dev.Configure(req, EnfProtocol.TmRaw, 1);
            using (var session = new PlanarLiveSession(dev, SampleCodeFormat.Int16, new[] {0,1,2}, 65536, null, new[] {"CH1","CH2","CH3"}))
            {
                dev.Start();
                var push = t.GetMethod("PushData");
                push.Invoke(fake, new object[] {Packet(0)});
                Require(SpinWait.SpinUntil(() => session.IngestedFrames >= 1, 5000), "replay first frame timeout");
                if (recoverable) t.GetMethod("RetainForReplay").Invoke(fake, new object[] {Packet(1)});
                push.Invoke(fake, new object[] {Packet(2)});
                Require(SpinWait.SpinUntil(() => recoverable ? session.IngestedFrames >= 3 : dev.ReplayFailures > 0 && session.IngestedFrames >= 2, 10000), "replay completion timeout");
                if (recoverable)
                {
                    Require(session.Store.PublishedG == PerPacket * 3, "recovered frontier mismatch");
                    Require(session.Store.Gaps.TotalMissingSamples == 0 && dev.ReplayFailures == 0, "recovered gap incorrectly recorded");
                    for (int ch = 0; ch < 3; ch++)
                        for (int g = 0; g < PerPacket * 3; g++)
                        {
                            double raw;
                            Require(session.Store.TryReadRawSample(ch, g, out raw) && raw == Code(ch, g), "replay data mismatch ch="+ch+" g="+g);
                        }
                }
                else
                {
                    long gap = session.Store.Gaps.TotalMissingSamples;
                    Require(dev.ReplayFailureDetail.Contains("hole_age_ms=")
                        && dev.ReplayFailureDetail.Contains("first_request_delay_ms=")
                        && dev.ReplayFailureDetail.Contains("first_request_pending=")
                        && dev.ReplayFailureDetail.Contains("last_command_ms="), "missing replay latency evidence");
                    Require(gap > 0 && gap <= PerPacket && session.SampleIndexEstimated
                        && session.Store.PublishedG == 2 * PerPacket + gap, "unrecoverable gap not marked / frontier mismatch");
                    var builder = new PlanarDisplayFrameBuilder(session.Store, 1024, 64);
                    var maps = new[] {ChannelLinearMap.Identity(16), ChannelLinearMap.Identity(16), ChannelLinearMap.Identity(16)};
                    Require(builder.TryBuildWithProcessing(0, (PerPacket * 3 + 0.25) / Rate, maps, new[] {false,false,false}, null, AcquireMode.Sample, 1, 4, 1), "gap builder refused");
                    for (int ch = 0; ch < 3; ch++)
                    {
                        for (int i = PerPacket; i < PerPacket + gap; i++)
                            Require(double.IsNaN(builder.Values[ch][i]), "gap not NaN ch=" + ch + " i=" + i);
                        for (int i = 0; i < PerPacket; i++)
                            Require(builder.Values[ch][PerPacket + gap + i] == Code(ch, 2 * PerPacket + i), "post-gap suffix mismatch ch=" + ch + " i=" + i);
                    }
                    Console.WriteLine("INFO unrecoverable timestamp-estimated missing grid=" + gap + ", actual omitted datagram=" + PerPacket + "; index is explicitly estimated");
                }
                Console.WriteLine("PASS 3ch replay=" + (recoverable ? "recovered exact bytes" : "failed, estimated gap reaches builder as NaNs"));
                dev.Stop();
            }
        }
    }
    static long MeasureIngest(bool traceEnabled)
    {
        Environment.SetEnvironmentVariable("OCSFFT_SCOPE_TRACE", traceEnabled ? "1" : "0");
        var dev = new SyntheticCounterDevice(SampleCodeFormat.Int16, SyntheticWaveformKind.MonotonicCounter, false);
        dev.Open();
        var req = new AcquisitionRequest { SampleRateHz = Rate };
        for (int ch = 1; ch <= 3; ch++) req.Channels.Add(new ChannelRequest {ChannelId = "CH" + ch});
        dev.Configure(req);
        using (var session = new PlanarLiveSession(dev, SampleCodeFormat.Int16, new[] {0, 1, 2}, 65536, null))
        {
            dev.Start();
            dev.PushBurst(1024); // allocation and initial map warmup outside measurement
            var timer = Stopwatch.StartNew();
            for (int i = 0; i < 32768; i++) dev.PushBurst(1024);
            timer.Stop();
            Require(session.FaultCount == 0 && session.RejectedFrames == 0, "benchmark ingress fault");
            dev.Stop();
            return timer.ElapsedMilliseconds;
        }
    }
    static int Main(string[] args)
    {
        string root = args.Length > 0 ? Path.GetFullPath(args[0]) : Path.Combine(Path.GetTempPath(), "ocsfft-pipeline-lab");
        string logDir = Path.Combine(root, "run-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(logDir);
        Environment.SetEnvironmentVariable("OCSFFT_SCOPE_TRACE", null);
        ScopeDataTrace.EnabledByDefault = false;
        Require(!ScopeDataTrace.IsEnabled, "library unexpectedly default-on");
        ScopeDataTrace.EnabledByDefault = true;
        Require(ScopeDataTrace.IsEnabled, "desktop default-on setting not enabled");
        Environment.SetEnvironmentVariable("OCSFFT_SCOPE_TRACE", "0");
        Require(!ScopeDataTrace.IsEnabled, "explicit trace opt-out failed");
        ScopeDataTrace.EnabledByDefault = false;
        Environment.SetEnvironmentVariable("OCSFFT_SCOPE_TRACE", "1");
        Log.Init(logDir);
        try
        {
            var fakeType = typeof(EnfDevice).Assembly.GetType("Enf.OcsFFT.Transport.FakeEnfBoard", true);
            object fake = Activator.CreateInstance(fakeType, true);
            // An artificial budget lets this functional test exercise 16-bit
            // 3 MS/s x 3; it is not a 100-Mbit Ethernet throughput claim.
            fakeType.GetField("LinkBudgetBps").SetValue(fake, 100000000u);
            fakeType.GetField("BoardId").SetValue(fake, "FAKE-LAB");
            fakeType.GetField("BoardModel").SetValue(fake, "Synthetic pipeline lab");
            var source = (IEnfDatagramSource)fakeType.GetField("Source").GetValue(fake);
            MethodInfo push = fakeType.GetMethod("PushData");
            using (var dev = new EnfDevice((ITransport)fake, source, null))
            {
                dev.Open();
                var req = new AcquisitionRequest { SampleRateHz = Rate, ResolutionBits = 16 };
                for (int ch = 1; ch <= 3; ch++) req.Channels.Add(new ChannelRequest { ChannelId = "CH" + ch });
                dev.Configure(req, EnfProtocol.TmRaw, 1);
                using (var session = new PlanarLiveSession(dev, SampleCodeFormat.Int16,
                    new[] {0, 1, 2}, 65536, null, new[] {"CH1", "CH2", "CH3"}))
                {
                    dev.Start();
                    var timer = Stopwatch.StartNew();
                    for (uint seq = 0; seq < Packets; seq++)
                    {
                        push.Invoke(fake, new object[] { Packet(seq) });
                        long n = seq + 1;
                        Require(SpinWait.SpinUntil(() => session.IngestedFrames >= n || session.FaultCount != 0, 5000), "ingest timeout at " + seq);
                    }
                    timer.Stop();
                    Require(session.FaultCount == 0 && session.RejectedFrames == 0 && session.Store.PublishedG == Packets * PerPacket,
                        "unexpected ingress health/frontier");
                    for (int ch = 0; ch < 3; ch++)
                        foreach (long g in new long[] { 0, 191, 192, 4095, Packets * PerPacket - 1 })
                        {
                            double raw;
                            Require(session.Store.TryReadRawSample(ch, g, out raw) && raw == Code(ch, g), "wire/store mismatch ch=" + ch + " g=" + g);
                        }
                    Console.WriteLine("PASS 3-channel fake UDP -> decoder -> store, 30720 samples/channel, 3 MS/s configured; elapsed_ms=" + timer.ElapsedMilliseconds);

                    var channels = new[] {new ScopeChannel(), new ScopeChannel(), new ScopeChannel()};
                    var maps = new ChannelLinearMap[3];
                    for (int ch = 0; ch < 3; ch++) maps[ch] = session.UpdateConditioningMap(ch, channels[ch]);
                    var builder = new PlanarDisplayFrameBuilder(session.Store, 4096, 512);
                    Require(builder.TryBuildWithProcessing(0, 768.0 / Rate, maps, new[] {false,false,false}, null, AcquireMode.Sample, 1, 4, 1), "sample builder refused");
                    Require(builder.Mode == PlanarDisplayFrameBuilder.FrameMode.Points && builder.Count == 768, "sample geometry");
                    for (int ch = 0; ch < 3; ch++)
                        for (int i = 0; i < builder.Count; i++)
                            Require(Math.Abs(builder.Values[ch][i] - maps[ch].MapValue(Code(ch, i))) < 1e-10, "display sample mismatch ch="+ch+" i="+i);
                    Console.WriteLine("PASS independent code oracle for all 2304 direct-display values, 3 channels");
#if SCOPE_LAB_RASTER
                    RasterProbe.Verify(builder, Rate);
#endif
                    foreach (AcquireMode mode in new[] {AcquireMode.Sample, AcquireMode.PeakDetect, AcquireMode.HighRes, AcquireMode.Average, AcquireMode.Envelope, AcquireMode.Sample})
                        foreach (int decim in new[] {1, 2})
                            foreach (int sinc in new[] {1, 2})
                            {
                                bool ok = builder.TryBuildWithProcessing(0.002, 0.002256, maps, new[] {false,false,false}, null, mode, decim, 4, sinc);
                                Require(ok && builder.Count > 0 && builder.LastBuildRoute != PlanarDisplayFrameBuilder.BuildRoute.None, "builder mode=" + mode + " decim=" + decim + " sinc=" + sinc);
                                for (int ch = 0; ch < 3; ch++)
                                {
                                    int n = builder.Mode == PlanarDisplayFrameBuilder.FrameMode.Points ? (builder.HasPerChannelPoints ? builder.ChannelPointCounts[ch] : builder.Count) : builder.Count;
                                    Require(n > 0, "empty channel in " + mode);
                                }
                                Console.WriteLine("PASS display mode="+mode+" decim="+decim+" sinc="+sinc+" route="+builder.LastBuildRoute+" count="+builder.Count);
                            }
                    var dense = new PlanarDisplayFrameBuilder(session.Store, 64, 32);
                    foreach (AcquireMode mode in new[] {AcquireMode.Sample, AcquireMode.PeakDetect, AcquireMode.HighRes, AcquireMode.Average, AcquireMode.Envelope})
                    {
                        Require(dense.TryBuildWithProcessing(0, 8192.0 / Rate, maps, new[] {false,false,false}, null, mode, 1, 4, 1) && dense.Count > 0,
                            "dense display " + mode);
                        Console.WriteLine("PASS dense display mode="+mode+" route="+dense.LastBuildRoute+" count="+dense.Count);
                    }
                    Require(builder.TryBuildWithProcessing(0.002, 0.002256, maps, new[] {true,true,true},
                        new[] {0.0, 1.0 / Rate, -1.0 / Rate}, AcquireMode.Sample, 1, 4, 1), "bandwidth/skew display refused");
                    Console.WriteLine("PASS display BW-enabled and per-channel skew builds; numerical filter oracle not established");
                    var reader = new PlanarSynchronizedReader(session, Sources(session, dev), Rate);
                    var proc = new PlanarRollingProcessor(channels);
                    foreach (AcquireMode mode in new[] {AcquireMode.Sample, AcquireMode.PeakDetect, AcquireMode.HighRes, AcquireMode.Average, AcquireMode.Envelope, AcquireMode.Sample})
                        foreach (int decim in new[] {1,2})
                        {
                            var block = reader.Read(768);
                            Require(block.Count == 768 && !block.Overflowed && !block.GapAfter, "rolling read " + mode);
                            // The source values entering the processor are compared to independent wire-code expectations.
                            for (int ch = 0; ch < 3; ch++)
                                foreach (int i in new[] {0, 383, 767})
                                    Require(Math.Abs(block.Planes[ch][i] - maps[ch].MapValue(Code(ch, block.StartG + i))) < 1e-10, "rolling input " + mode + " ch=" + ch);
                            var output = proc.Process(block, mode, decim, 4, Rate / (double)decim, false);
                            for (int ch = 0; ch < 3; ch++)
                                Require(output.AcquiredPlanes[ch].Length > 0 && !double.IsNaN(output.AcquiredPlanes[ch][0]), "rolling output " + mode + " ch=" + ch);
                            Console.WriteLine("PASS rolling mode="+mode+" decim="+decim+" start="+block.StartG+" out="+output.AcquiredPlanes[0].Length);
                        }
                    var triggers = Sources(session, dev);
                    var capture = TriggeredAcquisition.CaptureMulti(triggers, 0, 1.65, TriggerEdge.Rising, 32, 64, 256, () => false, true);
                    Require(capture != null && capture.Triggered && capture.TriggerAbsoluteIndex >= 0, "edge trigger did not capture");
                    long start = capture.TriggerAbsoluteIndex - capture.TriggerIndexInWindow;
                    for (int ch = 0; ch < 3; ch++)
                        for (int i = 0; i < capture.Windows[ch].Length; i++)
                            Require(Math.Abs(capture.Windows[ch][i] - maps[ch].MapValue(Code(ch, start + i))) < 1e-10, "trigger window mismatch ch="+ch+" i="+i);
                    Console.WriteLine("PASS triggered edge capture: all three windows match independent wire-code oracle; trigger="+capture.TriggerAbsoluteIndex);
                    foreach (IStreamTrigger trigger in new IStreamTrigger[] {
                        new EdgeStreamTrigger(1.65, TriggerEdge.Rising),
                        new WindowTrigger(1.2, 1.5, WindowEvent.Enter) })
                    {
                        var scanner = new PlanarAdvancedTriggerScanner(session, trigger, 0, -1, 32, 64, Rate, 0, 256);
                        for (int steps = 0; scanner.Capture == null && steps < 100; steps++) scanner.Step();
                        var captured = scanner.Capture;
                        Require(captured != null, "advanced trigger did not capture: " + trigger.GetType().Name);
                        long first = captured.TriggerG - captured.TriggerIndexInWindow;
                        for (int ch = 0; ch < 3; ch++)
                            for (int i = 0; i < captured.WindowsByPlane[ch].Length; i++)
                                Require(Math.Abs(captured.WindowsByPlane[ch][i] - maps[ch].MapValue(Code(ch, first + i))) < 1e-10,
                                    "advanced window mismatch trigger="+trigger.GetType().Name+" ch="+ch+" i="+i);
                        Console.WriteLine("PASS advanced " + trigger.GetType().Name + " three-channel windows, trigger=" + captured.TriggerG);
                    }
                    dev.Stop();
                }
            }
            string log = File.ReadAllText(Path.Combine(logDir, "ocsfft-" + DateTime.Now.ToString("yyyy-MM-dd") + ".log"));
            foreach (string stage in new[] {"IngressCode,0,", "IngressCode,1,", "IngressCode,2,", "StoredCode,0,", "StoredCode,1,", "StoredCode,2,", "HardwareVolts,0,", "DatagramAccepted,", "DatagramFrameSeq,", "DatagramFrameCount,"})
                Require(log.Contains(stage), "log missing stage " + stage);
            foreach (int ch in new[] {0, 1, 2})
                foreach (int g in new[] {0, 95, 191})
                    foreach (string stage in new[] {"DecodedCode", "IngressCode", "StoredCode"})
                    {
                        var match = Regex.Match(log, @"probe=\d+,\d+,\d+," + stage + "," + ch + "," + g + @",([^\s]+)");
                        Require(match.Success && double.Parse(match.Groups[1].Value, CultureInfo.InvariantCulture) == Code(ch, g),
                            "file trace wrong/missing " + stage + " ch="+ch+" g="+g);
                    }
            for (int ch = 0; ch < 3; ch++)
                for (int g = 0; g < 48; g++)
                    foreach (string stage in new[] {"WireCodeSeries", "IngressSeries"})
                    {
                        var match = Regex.Match(log, @"probe=\d+,\d+,\d+," + stage + "," + ch + "," + g + @",([^\s]+)");
                        Require(match.Success && double.Parse(match.Groups[1].Value, CultureInfo.InvariantCulture) == Code(ch, g),
                            "16-bit prefix trace mismatch " + stage + " ch="+ch+" g="+g);
                    }
            foreach (int ch in new[] {0,1,2})
            {
                Require(Regex.IsMatch(log, @"probe=\d+,\d+,\d+,WireCompared," + ch + @",0,48(?:\s|$)"), "wire count missing");
                Require(Regex.IsMatch(log, @"probe=\d+,\d+,\d+,WireMismatches," + ch + @",0,0(?:\s|$)"), "wire mismatch or missing");
            }
            Console.WriteLine("PASS real file trace: 16-bit wire and ingress 48-sample prefix for each channel; parser, store and mismatch count: " + logDir);
            ByteCase();
            // The fake board echoes these exact solved grids; it does not emulate
            // the physical timer and this does not exercise WPF slot acceptance.
            foreach (double rate in new[] {2162162.0, 2181818.0, 2608696.0, 2696629.0, 2790698.0, 2891566.0, 2500000.0, 3000000.0})
                FractionalRateCase(rate);
            log = File.ReadAllText(Path.Combine(logDir, "ocsfft-" + DateTime.Now.ToString("yyyy-MM-dd") + ".log"));
            for (int ch = 0; ch < 3; ch++)
                for (int g = 0; g < 48; g++)
                    foreach (string stage in new[] {"WireCodeSeries", "IngressSeries"})
                    {
                        string expected = unchecked((sbyte)(g - 96 + ch * 11)).ToString(CultureInfo.InvariantCulture);
                        Require(Regex.IsMatch(log, @"probe=\d+,\d+,\d+," + stage + "," + ch + "," + g + "," + expected + @"(?:\s|$)"),
                            "8-bit prefix trace mismatch " + stage + " ch="+ch+" g="+g);
                    }
            Console.WriteLine("PASS real file trace: 8-bit signed wire and ingress prefix for all 3 channels");
            ReplayCase(true);
            ReplayCase(false);
            // This measures CPU/memory-speed synthetic ingress+store only, not
            // network, display, WPF, real-time scheduling or hardware limits.
            MeasureIngest(false); // JIT/cache warmup outside reported runs
            long off1 = MeasureIngest(false), on1 = MeasureIngest(true);
            long on2 = MeasureIngest(true), off2 = MeasureIngest(false);
            Console.WriteLine("BENCH synthetic 3ch ingress+store 33554432 samples/channel per run; trace_off_ms="+off1+","+off2+" trace_on_ms="+on1+","+on2+"; not a full-pipeline or board throughput guarantee");
            return 0;
        }
        catch (Exception ex) { Console.Error.WriteLine("FAIL " + ex); return 1; }
    }
}
