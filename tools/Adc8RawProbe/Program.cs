// Synthetic host regression against the REAL EnfDevice and EnfStreamParser.
// Fake board/wire only: this is not a Windows, firmware or physical ADC test.
using System;
using System.Collections.Generic;
using System.Reflection;
using System.Threading;
using Enf.OcsFFT.Core.Calibration;
using Enf.OcsFFT.Core.Devices;
using Enf.OcsFFT.Transport;

internal static class Adc8RawProbe
{
    private static int passed, failed;
    private static void Check(string name, bool ok)
    {
        Console.WriteLine("[" + (ok ? "PASS" : "FAIL") + "] " + name);
        if (ok) passed++; else failed++;
    }

    private static byte[] Packet(byte format, uint sequence, short[][] channels)
    {
        var result = new List<byte>(EnfProtocol.StreamHeader(1, (ushort)(format << 1), sequence));
        for (int ch = 0; ch < channels.Length; ch++)
        {
            int bytes = channels[ch].Length * (format == EnfProtocol.FmtI8 ? 1 : 2);
            result.Add((byte)ch); result.Add((byte)bytes); result.Add((byte)(bytes >> 8));
            foreach (short value in channels[ch])
            {
                result.Add(unchecked((byte)value));
                if (format != EnfProtocol.FmtI8) result.Add(unchecked((byte)(value >> 8)));
            }
        }
        return result.ToArray();
    }

    private static void Inject(object board, byte[] packet)
    {
        board.GetType().GetMethod("PushData").Invoke(board, new object[] { packet });
    }

    private static object Fake()
    {
        var type = typeof(EnfDevice).Assembly.GetType("Enf.OcsFFT.Transport.FakeEnfBoard", true);
        return Activator.CreateInstance(type, true);
    }

    private static IEnfDatagramSource Source(object board)
    {
        return (IEnfDatagramSource)board.GetType().GetField("Source").GetValue(board);
    }

    private static AcquisitionRequest Request(int bits, int channels)
    {
        var request = new AcquisitionRequest { SampleRateHz = 1000000, ResolutionBits = bits };
        for (int i = 1; i <= channels; i++)
            request.Channels.Add(new ChannelRequest { ChannelId = "CH" + i });
        return request;
    }

    private static double Volts(double code, double reference)
    {
        // Independent expected law: the existing offset-binary i16 range.
        return (code + 32768.0) * reference / 65535.0;
    }

    private static bool Near(double actual, double expected)
    {
        return !double.IsNaN(actual) && Math.Abs(actual - expected) < 1e-11;
    }

    private static void ExhaustiveRawAndParser()
    {
        short[] ascending = new short[256], descending = new short[256];
        for (int i = 0; i < 256; i++) { ascending[i] = (short)(i - 128); descending[i] = (short)(127 - i); }
        var wire = Packet(EnfProtocol.FmtI8, 0, new[] { ascending, descending });
        var parser = new EnfStreamParser();
        bool decoded = parser.Feed(wire) && parser.Samples.ContainsKey(1)
            && parser.Samples[1][0].Count == 256 && parser.Samples[1][1].Count == 256;
        for (int i = 0; decoded && i < 256; i++)
            decoded = parser.Samples[1][0][i] == ascending[i] && parser.Samples[1][1][i] == descending[i];
        Check("parser still exposes signed I8 wire codes (all 256, two channels)", decoded);

        object board = Fake(); var frames = new List<DeviceFrame>();
        using (var device = new EnfDevice((ITransport)board, Source(board), new EnfDeviceOptions { CommandTimeoutMs = 50 }))
        {
            device.Open();
            device.Capabilities.Channels[1].Profile = SensorProfile.CurrentShunt(2.0, 0.25);
            var req = Request(8, 2);
            device.Configure(req);
            // The caller may reuse/mutate its request. The wire format is the
            // authority; this mutation must not change the staged frame.
            req.ResolutionBits = 16;
            device.DataAvailable += delegate(object _, DeviceDataEventArgs e) { frames.Add(e.Frame); };
            device.Start();
            Inject(board, wire);
            // A different explicit wire format immediately afterwards must not
            // inherit the previous packet's scale, even within one session.
            short[] i16 = { short.MinValue, -256, 0, 256, short.MaxValue };
            Inject(board, Packet(EnfProtocol.FmtI16, 1, new[] { i16, i16 }));
            bool shape = frames.Count == 2 && frames[0].FirstSampleIndex == 0 && frames[1].FirstSampleIndex == 256
                && frames[0].Channels.Count == 2 && frames[1].Channels.Count == 2
                && frames[0].Channels[0].Analog.Length == 256 && frames[0].Channels[1].Analog.Length == 256;
            Check("two-channel frames and indices retained across format change", shape);
            bool raw = shape, profile = shape;
            for (int i = 0; shape && i < 256; i++)
            {
                raw &= Near(frames[0].Channels[0].Analog[i], Volts(ascending[i] * 256.0, 3.3));
                profile &= Near(frames[0].Channels[1].Analog[i], 2.0 * Volts(descending[i] * 256.0, 3.3) + 0.25);
            }
            Check("all signed I8 codes expanded before volts conversion", raw);
            Check("all I8 codes use their channel's sensor profile", profile);
            bool unchanged = shape && frames[1].Channels[0].Analog.Length == i16.Length;
            for (int i = 0; unchanged && i < i16.Length; i++)
                unchanged = Near(frames[1].Channels[0].Analog[i], Volts(i16[i], 3.3));
            Check("following I16 packet is not accidentally scaled", unchanged);
            device.Stop();
        }
    }

    private static void DelayedFrameSnapshot()
    {
        object board = Fake(); var frames = new List<DeviceFrame>();
        using (var device = new EnfDevice((ITransport)board, Source(board), new EnfDeviceOptions { CommandTimeoutMs = 50 }))
        {
            device.Open(); device.Configure(Request(8, 1));
            device.DataAvailable += delegate(object _, DeviceDataEventArgs e) { lock (frames) frames.Add(e.Frame); };
            device.Start();
            byte[] first = Packet(EnfProtocol.FmtI8, 0, new[] { new short[] { -128, 127 } });
            byte[] response = EnfProtocol.CtlResponseChunk((byte)(EnfProtocol.CmdPing | 0x80), 211,
                EnfProtocol.StOk, new byte[0]);
            var mixed = new byte[first.Length + response.Length];
            Buffer.BlockCopy(first, 0, mixed, 0, first.Length);
            Buffer.BlockCopy(response, 0, mixed, first.Length, response.Length);
            object responseGate = typeof(EnfDevice).GetField("_respGate", BindingFlags.NonPublic | BindingFlags.Instance).GetValue(device);
            int before = device.DatagramsReceived; Exception failure = null;
            Thread delayed = new Thread(delegate() { try { Inject(board, mixed); } catch (Exception ex) { failure = ex; } });
            delayed.IsBackground = true;
            bool staged = false;
            // A valid control response forces the first packet to wait on
            // _respGate AFTER its frame has left _gate, before EmitFrame.
            // Feed another format while it waits, then release it. No sleeps
            // or production test hook are needed to force this interleaving.
            Monitor.Enter(responseGate);
            try
            {
                delayed.Start();
                staged = SpinWait.SpinUntil(delegate { return device.DatagramsReceived > before; }, 2000);
                if (staged) Inject(board, Packet(EnfProtocol.FmtI16, 1, new[] { new short[] { -32768, 32767 } }));
            }
            finally { Monitor.Exit(responseGate); }
            bool joined = delayed.Join(2000);
            bool ok = staged && joined && failure == null;
            lock (frames)
            {
                DeviceFrame a = null, b = null;
                foreach (DeviceFrame frame in frames)
                {
                    if (frame.FirstSampleIndex == 0) a = frame;
                    else if (frame.FirstSampleIndex == 2) b = frame;
                }
                ok &= frames.Count == 2 && a != null && b != null
                    && Near(a.Channels[0].Analog[0], Volts(-32768, 3.3))
                    && Near(a.Channels[0].Analog[1], Volts(32512, 3.3))
                    && Near(b.Channels[0].Analog[0], Volts(-32768, 3.3))
                    && Near(b.Channels[0].Analog[1], Volts(32767, 3.3));
            }
            Check("delayed I8 frame keeps its own format after a later I16 packet", ok);
            device.Stop();
        }
    }

    private static void Calibration()
    {
        object board = Fake(); var frames = new List<DeviceFrame>();
        using (var device = new EnfDevice((ITransport)board, Source(board), new EnfDeviceOptions { CommandTimeoutMs = 50 }))
        {
            device.Open(); device.Configure(Request(8, 1));
            device.DataAvailable += delegate(object _, DeviceDataEventArgs e) { frames.Add(e.Frame); };
            device.Start();
            var cal = CalTable.CreateFromSiliconVref(3.18, "fake", "test");
            var ch = cal.FindAdc("CH1"); ch.GainTrim = 1.25; ch.OffsetVolts = -0.1; ch.ProbeTrim = 2.0;
            device.ApplyCalibration(cal);
            // ApplyCalibration clones the table; caller mutation must not alter it.
            ch.GainTrim = 2.0;
            short[] values = { -128, -1, 0, 1, 127 };
            Inject(board, Packet(EnfProtocol.FmtI8, 0, new[] { values }));
            bool ok = frames.Count == 1 && frames[0].Channels[0].Analog.Length == values.Length;
            for (int i = 0; ok && i < values.Length; i++)
                ok = Near(frames[0].Channels[0].Analog[i], (Volts(values[i] * 256.0, 3.18) * 1.25 - 0.1) * 2.0);
            Check("I8 expansion precedes cloned Vref/gain/offset/probe calibration", ok);
            device.Stop();
        }
    }

    private static void OtherResolutions()
    {
        foreach (int bits in new[] { 10, 12, 14, 16 })
        {
            object board = Fake(); var frames = new List<DeviceFrame>();
            using (var device = new EnfDevice((ITransport)board, Source(board), new EnfDeviceOptions { CommandTimeoutMs = 50 }))
            {
                device.Open(); device.Configure(Request(bits, 1));
                device.DataAvailable += delegate(object _, DeviceDataEventArgs e) { frames.Add(e.Frame); };
                device.Start();
                int max = (1 << bits) - 1;
                int[] adc = { 0, 1, max / 2, max / 2 + 1, max - 1, max };
                short[] values = new short[adc.Length];
                for (int i = 0; i < adc.Length; i++)
                    values[i] = unchecked((short)((adc[i] << (16 - bits)) ^ 0x8000));
                Inject(board, Packet(EnfProtocol.FmtI16, 0, new[] { values }));
                bool ok = frames.Count == 1 && frames[0].Channels[0].Analog.Length == values.Length;
                for (int i = 0; ok && i < values.Length; i++)
                    ok = Near(frames[0].Channels[0].Analog[i], Volts(values[i], 3.3));
                Check(bits + "-bit I16 encoded control is unchanged", ok);
                device.Stop();
            }
        }
    }

    private static int Main()
    {
        try { ExhaustiveRawAndParser(); DelayedFrameSnapshot(); Calibration(); OtherResolutions(); }
        catch (Exception ex) { Console.WriteLine("[ERROR] " + ex); failed++; }
        Console.WriteLine("ADC8 RAW PROBE: " + passed + " passed / " + failed + " failed (fake board, no Windows/hardware)");
        return failed == 0 ? 0 : 1;
    }
}
