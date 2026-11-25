// Synthetic regression/diagnostic against the real EnfDevice + parser, using
// the product's fake board. Compares I8/8-bit acquisition with equivalent I16
// frames and checks the I16 control analytically. No real hardware, firmware,
// calibration or Windows/WPF is exercised. Exit 1 means a scale mismatch.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Reflection;
using Enf.OcsFFT.Core.Devices;
using Enf.OcsFFT.Transport;

internal static class Adc8BitDiagnostic
{
    private const int K = 4;

    private static void Add16(List<byte> bytes, int value)
    {
        bytes.Add(unchecked((byte)value));
        bytes.Add(unchecked((byte)(value >> 8)));
    }

    private static void Add32(List<byte> bytes, int value)
    {
        Add16(bytes, value);
        Add16(bytes, value >> 16);
    }

    // Synthetic bytes follow the current firmware's pack_window_src: I8 RAW;
    // signed 16-bit MINMAX/AVG/SKIP/RMS; signed 32-bit SUM. The 8-bit engine
    // provides -128..127, while the equivalent 16-bit grid is that value * 256.
    private static byte[] Frame(int bits, byte mode)
    {
        var payload = new List<byte>();
        int start = mode == EnfProtocol.TmRaw ? -128 : -127;
        int end = 127;
        int step = mode == EnfProtocol.TmRaw ? 1 : 127;
        for (int raw = start; raw <= end; raw += step)
        {
            int value = mode == EnfProtocol.TmRms ? Math.Abs(raw) : raw;
            if (bits == 16) value *= 256;
            if (mode == EnfProtocol.TmRaw && bits == 8)
                payload.Add(unchecked((byte)(sbyte)value));
            else if (mode == EnfProtocol.TmMinmax)
            {
                Add16(payload, value); Add16(payload, value);
            }
            else if (mode == EnfProtocol.TmSum) Add32(payload, value * K);
            else Add16(payload, value);
        }
        int format = mode == EnfProtocol.TmRaw && bits == 8 ? EnfProtocol.FmtI8
            : mode == EnfProtocol.TmMinmax ? EnfProtocol.FmtMinmax32
            : mode == EnfProtocol.TmAvg ? EnfProtocol.FmtAvg16
            : mode == EnfProtocol.TmRms ? EnfProtocol.FmtRms16
            : mode == EnfProtocol.TmSum ? EnfProtocol.FmtSum32
            : EnfProtocol.FmtI16;
        byte[] head = EnfProtocol.StreamHeader(1, (ushort)(format << 1), 0);
        byte[] chunk = EnfProtocol.Chunk(0, payload.ToArray());
        var result = new byte[head.Length + chunk.Length];
        Buffer.BlockCopy(head, 0, result, 0, head.Length);
        Buffer.BlockCopy(chunk, 0, result, head.Length, chunk.Length);
        return result;
    }

    private static double[] Observe(int bits, byte mode)
    {
        Type type = typeof(EnfDevice).Assembly.GetType("Enf.OcsFFT.Transport.FakeEnfBoard", true);
        object board = Activator.CreateInstance(type, true);
        var source = (IEnfDatagramSource)type.GetField("Source", BindingFlags.Public | BindingFlags.Instance).GetValue(board);
        var frames = new List<DeviceFrame>();
        using (var device = new EnfDevice((ITransport)board, source,
                                         new EnfDeviceOptions { VrefVolts = 3.3, CommandTimeoutMs = 150 }))
        {
            device.Open();
            var request = new AcquisitionRequest { SampleRateHz = 1000000, ResolutionBits = bits };
            request.Channels.Add(new ChannelRequest { ChannelId = "CH1" });
            device.Configure(request, mode, (ushort)(mode == EnfProtocol.TmRaw ? 1 : K));
            device.DataAvailable += delegate(object sender, DeviceDataEventArgs args) { frames.Add(args.Frame); };
            device.Start();
            type.GetMethod("PushData", BindingFlags.Public | BindingFlags.Instance)
                .Invoke(board, new object[] { Frame(bits, mode) });
            if (frames.Count != 1 || frames[0].Channels.Count != 1)
                throw new InvalidOperationException("Expected one fake DeviceFrame; received " + frames.Count);
            return frames[0].Channels[0].Analog;
        }
    }

    private static int ExpectedRaw(byte mode, int index)
    {
        if (mode == EnfProtocol.TmRaw) return index - 128;
        int raw = (mode == EnfProtocol.TmMinmax ? index / 2 : index) * 127 - 127;
        return mode == EnfProtocol.TmRms ? Math.Abs(raw) : raw;
    }

    public static int Main()
    {
        try
        {
            byte[] modes = { EnfProtocol.TmRaw, EnfProtocol.TmMinmax, EnfProtocol.TmAvg,
                             EnfProtocol.TmSkip, EnfProtocol.TmRms, EnfProtocol.TmSum };
            string[] names = { "RAW", "MINMAX", "AVG", "SKIP", "RMS", "SUM" };
            int failedModes = 0;
            for (int m = 0; m < modes.Length; m++)
            {
                byte mode = modes[m];
                double[] actual = Observe(8, mode), control = Observe(16, mode);
                int expectedCount = mode == EnfProtocol.TmRaw ? 256
                    : mode == EnfProtocol.TmMinmax ? 6 : 3;
                if (actual.Length != expectedCount || control.Length != expectedCount)
                    throw new InvalidOperationException(names[m] + ": unexpected sample count");
                int differences = 0, controlErrors = 0;
                double maxError = 0;
                for (int i = 0; i < expectedCount; i++)
                {
                    // Independent arithmetic oracle, not EnfVolts.ToVolts.
                    double expected = (ExpectedRaw(mode, i) * 256 + 32768.0) * 3.3 / 65535.0;
                    if (double.IsNaN(control[i]) || double.IsInfinity(control[i])
                        || Math.Abs(control[i] - expected) > 1e-12) controlErrors++;
                    double error = Math.Abs(actual[i] - expected);
                    if (double.IsNaN(actual[i]) || double.IsInfinity(actual[i]))
                        error = double.PositiveInfinity;
                    if (error > 1e-12) differences++;
                    if (error > maxError) maxError = error;
                }
                bool ok = controlErrors == 0 && differences == 0;
                if (!ok) failedModes++;
                Console.WriteLine(names[m] + " I16 control=" + (controlErrors == 0 ? "PASS" : "FAIL")
                    + "; 8-bit voltage=" + (differences == 0 ? "PASS" : "FAIL")
                    + "; mismatches=" + differences + "/" + expectedCount
                    + "; max error=" + maxError.ToString("F6", CultureInfo.InvariantCulture) + " V");
                if (mode == EnfProtocol.TmRaw)
                {
                    foreach (int i in new[] { 0, 128, 255 })
                        Console.WriteLine("  signed=" + (i - 128) + " actual="
                            + actual[i].ToString("F6", CultureInfo.InvariantCulture) + " V; reference="
                            + control[i].ToString("F6", CultureInfo.InvariantCulture) + " V");
                }
            }
            Console.WriteLine("Real EnfDevice + synthetic fake board/frames; no physical device or firmware run.");
            return failedModes == 0 ? 0 : 1;
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine("DIAGNOSTIC SETUP FAILED: " + ex);
            return 2;
        }
    }
}
