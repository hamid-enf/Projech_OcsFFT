// Real EnfDevice GET_PROFILE parser/logger with a synthetic command board.
// No WPF, physical acquisition, MCU, or Windows behavior is tested.
using System;
using System.IO;
using Enf.OcsFFT.Core;
using Enf.OcsFFT.Core.Devices;
using Enf.OcsFFT.Transport;

internal static class MdmaProfileProbe
{
    private static int pass, fail;
    private static void Check(string label, bool ok)
    { Console.WriteLine((ok ? "PASS " : "FAIL ") + label); if (ok) pass++; else fail++; }
    private static void PutU32(byte[] b, int p, uint value)
    { for (int i = 0; i < 4; i++) b[p + i] = (byte)(value >> (8 * i)); }
    private static byte[] Profile()
    {
        // Count=1, min=max=mean=value. One real timing row, four code/event rows.
        byte[] b = new byte[6 + 5 * 18]; b[0] = 1; b[1] = 5; PutU32(b, 2, 480);
        byte[] ids = { 18, 21, 23, 27, 29 }; uint[] values = { 480000, 2, 0x2010, 0, 0 };
        for (int i = 0; i < ids.Length; i++)
        {
            int p = 6 + 18 * i; b[p] = ids[i]; PutU32(b, p + 2, 1);
            PutU32(b, p + 6, values[i]); PutU32(b, p + 10, values[i]); PutU32(b, p + 14, values[i]);
        }
        return b;
    }
    public static int Main(string[] args)
    {
        if (args.Length != 1) return 2;
        string directory = args[0]; Directory.CreateDirectory(directory); Log.Init(directory);
        var board = new HandshakeBoard { ProfileBody = Profile() };
        using (var dev = new EnfDevice(board, board, new EnfDeviceOptions { CommandTimeoutMs = 200, StopRetries = 1 }))
        {
            dev.Open();
            var req = new AcquisitionRequest { SampleRateHz = 1000000, ResolutionBits = 8 };
            req.Channels.Add(new ChannelRequest { ChannelId = "CH1" });
            dev.Configure(req, EnfProtocol.TmRaw, 1); dev.Start(); dev.Stop();
            Check("valid STOP finals remain valid", dev.LastFinals.Valid);
        }
        Log.Init(null);
        string[] files = Directory.GetFiles(directory, "ocsfft-*.log");
        Check("real logger wrote one log", files.Length == 1);
        string text = files.Length == 1 ? File.ReadAllText(files[0]) : "";
        Check("pending row remains a timing measurement", text.Contains("ENF DWT MDMA_PENDING_CH1; count=1; min_cycles=480000") && text.Contains("min_us=1000.000"));
        Check("mode is logged as a code, not time", text.Contains("ENF DWT MDMA_MODE; count=1; value=0x00000002; flags=0"));
        Check("channel bitmask is not labeled cycles", text.Contains("ENF DWT MDMA_CFG_CH2; count=1; value=0x00002010; flags=0"));
        Check("TC guard and rearm are event counts", text.Contains("ENF DWT MDMA_GUARD_TC; count=1; flags=0") && text.Contains("ENF DWT MDMA_GUARD_REARM; count=1; flags=0"));
        Check("profile command did not silently fail", !text.Contains("ENF GET_PROFILE unavailable"));
        Console.WriteLine("MDMA PROFILE: " + pass + " passed / " + fail + " failed (synthetic board)");
        return fail == 0 ? 0 : 1;
    }
}
