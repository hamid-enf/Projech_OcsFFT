// Real transport and parser, existing fake board; no physical capture.
using System;
using System.Collections.Generic;
using System.Reflection;
using Enf.OcsFFT.Core.Signals;
using Enf.OcsFFT.Transport;
internal static class LogicPushQueueProbe
{
    private static int pass, fail;
    private const int Capacity = 16384;
    private static void Check(bool ok, string name)
    { Console.WriteLine("[" + (ok ? "PASS" : "FAIL") + "] " + name); if (ok) pass++; else fail++; }
    private static void Set(EnfDevice target, string name, object value)
    { typeof(EnfDevice).GetField(name, BindingFlags.NonPublic | BindingFlags.Instance).SetValue(target, value); }
    private static long Rejected(EnfDevice target)
    {
        var p = typeof(EnfDevice).GetProperty("LogicPushQueueRejectedEvents");
        return p == null ? -1 : (long)p.GetValue(target, null);
    }
    private static void Push(object board, int ordinal)
    {
        ushort seq = (ushort)ordinal, value = (ushort)ordinal;
        byte[] block = LogicBlock.BuildBlock(seq, LogicBlock.FlagRunLength, (uint)ordinal, 1, 2000000,
            new [] { new KeyValuePair<ushort,ushort>(0, value) });
        byte[] body = new byte[7 + block.Length];
        body[0] = EnfProtocol.EvLogicStream; body[1] = (byte)seq; body[2] = (byte)(seq >> 8);
        Buffer.BlockCopy(block, 0, body, 7, block.Length);
        var wire = new List<byte>(EnfProtocol.StreamHeader(0, 0, (uint)ordinal));
        wire.AddRange(EnfProtocol.Chunk(EnfProtocol.ChEvent, body));
        board.GetType().GetMethod("PushData").Invoke(board, new object[] { wire.ToArray() });
    }
    private static bool Take(EnfDevice dev, int expected)
    {
        uint dropped, rate;
        ushort[] sample = dev.WaitDequeueLogicStreamPush(0, out dropped, out rate);
        return dropped == 0 && rate == 2000000 && sample.Length == 1 && sample[0] == (ushort)expected;
    }
    public static int Main()
    {
        try
        {
            var type = typeof(EnfDevice).Assembly.GetType("Enf.OcsFFT.Transport.FakeEnfBoard", true);
            object board = Activator.CreateInstance(type, true);
            var source = (IEnfDatagramSource)type.GetField("Source").GetValue(board);
            using (var dev = new EnfDevice((ITransport)board, source, new EnfDeviceOptions { CommandTimeoutMs = 50 }))
            {
                dev.Open(); Set(dev, "_logicPushActive", true);
                for (int i = 0; i < Capacity; i++) Push(board, i);
                bool atCapacity = Take(dev, 0);
                Check(atCapacity, "exactly full queue yields its first original event");
                Push(board, Capacity); Push(board, Capacity + 1);
                bool firstAfter = false, gotException = false;
                try { firstAfter = Take(dev, 1); }
                catch (InvalidOperationException) { gotException = true; }
                Check(firstAfter && !gotException, "overflow keeps the oldest queued event available before the error");
                Push(board, Capacity + 2); // even after room opens, no suffix may cross the unknown gap
                long rejected = Rejected(dev);
                Check(rejected == 2, "every rejected event is counted, not treated as a sample-loss count");
                bool prefix = firstAfter;
                if (firstAfter)
                {
                    for (int i = 2; i <= Capacity; i++)
                    {
                        try { if (!Take(dev, i)) { prefix = false; break; } }
                        catch (InvalidOperationException) { prefix = false; break; }
                    }
                }
                Check(prefix, "all previously queued events drain in exact sequence and sample order");
                bool fatal = false;
                try { uint loss, rate; dev.WaitDequeueLogicStreamPush(0, out loss, out rate); }
                catch (InvalidOperationException ex)
                { fatal = ex.Message.IndexOf("overflow", StringComparison.OrdinalIgnoreCase) >= 0; }
                Check(fatal, "overflow is reported after the prefix; unknown suffix is never silently replayed");
                if (Rejected(dev) >= 0)
                {
                    Set(dev, "_logicPushQueueRejectedEvents", long.MaxValue);
                    Push(board, Capacity + 3);
                    Check(Rejected(dev) == long.MaxValue, "rejected-event diagnostic saturates rather than wrapping");
                }
                else Check(false, "rejected-event diagnostic saturates rather than wrapping");
                typeof(EnfDevice).GetMethod("ResetLogicPushQueue", BindingFlags.NonPublic | BindingFlags.Instance).Invoke(dev, null);
                Push(board, 0);
                bool fresh = Take(dev, 0);
                Check(fresh && Rejected(dev) == 0, "new arm reset admits a new sequence and clears per-run overflow diagnostics");
            }
        }
        catch (Exception ex) { fail++; Console.WriteLine("[ERROR] " + ex); }
        Console.WriteLine("LOGIC PUSH QUEUE: " + pass + " passed / " + fail + " failed (fake board, not physical capture)");
        return fail == 0 ? 0 : 1;
    }
}
