// Pre-packing Transport (4965fd1) against a synthetic newer descriptor and
// ordinary zero-payload START; no Windows, MCU or network execution.
using System;
using Enf.OcsFFT.Core.Devices;
using Enf.OcsFFT.Transport;
internal static class LegacyHostProgram
{
    private static int passed, failed;
    private static void Check(string name, bool ok)
    { Console.WriteLine((ok ? "PASS " : "FAIL ") + name); if (ok) passed++; else failed++; }
    private static void Main()
    {
        var board = new HandshakeBoard();
        using (var dev = new EnfDevice(board, board, new EnfDeviceOptions { CommandTimeoutMs = 40 }))
        {
            dev.Open();
            Check("legacy host ignores newer GET_INFO capability", dev.Capabilities != null && dev.Capabilities.Channels.Count == 3);
            var request = new AcquisitionRequest { SampleRateHz = 1000000, ResolutionBits = 10 };
            request.Channels.Add(new ChannelRequest { ChannelId = "CH1" });
            dev.Configure(request); DeviceFrame got = null;
            dev.DataAvailable += delegate(object sender, DeviceDataEventArgs e) { got = e.Frame; };
            dev.Start(); board.EmitLegacy();
            Check("legacy host sends empty START to new firmware", board.Requests.Count == 1 && board.Requests[0].Length == 0);
            Check("legacy host receives identical signed I16 samples", got != null && got.FirstSampleIndex == 0
                && got.Channels.Count == 1 && got.Channels[0].Analog.Length == 3
                && got.Channels[0].Analog[0] == 0 && Math.Abs(got.Channels[0].Analog[1] - 32768.0 / 65535.0 * 3.3) < 1e-12
                && Math.Abs(got.Channels[0].Analog[2] - 3.3) < 1e-12);
            dev.Stop();
            Check("legacy host STOP completes", dev.State == DeviceState.Idle);
        }
        Console.WriteLine("Legacy host/new descriptor: " + passed + " passed, " + failed + " failed (synthetic)");
        Environment.ExitCode = failed == 0 ? 0 : 1;
    }
}
