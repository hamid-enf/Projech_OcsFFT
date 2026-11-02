// Real EnfDevice/EnfStreamParser, fake board/datagrams only; no physical capture.
using System;
using System.Collections.Generic;
using System.Reflection;
using Enf.OcsFFT.Core.Signals;
using Enf.OcsFFT.Transport;

internal static class LogicPushLossProbe
{
    private static int pass, fail;
    private static void Check(bool ok, string name)
    {
        Console.WriteLine("[" + (ok ? "PASS" : "FAIL") + "] " + name);
        if (ok) pass++; else fail++;
    }
    private static object NewBoard()
    {
        var type = typeof(EnfDevice).Assembly.GetType("Enf.OcsFFT.Transport.FakeEnfBoard", true);
        return Activator.CreateInstance(type, true);
    }
    private static EnfDevice Open(object board)
    {
        var source = (IEnfDatagramSource)board.GetType().GetField("Source").GetValue(board);
        var dev = new EnfDevice((ITransport)board, source, new EnfDeviceOptions { CommandTimeoutMs = 50 });
        dev.Open(); return dev;
    }
    private static void Set(object target, string name, object value)
    {
        typeof(EnfDevice).GetField(name, BindingFlags.Instance | BindingFlags.NonPublic).SetValue(target, value);
    }
    private static void Push(object board, ushort sequence, uint dropped, uint first, ushort[] words)
    {
        var pairs = LogicBlock.Compact(words);
        byte[] block = LogicBlock.BuildBlock(sequence, LogicBlock.FlagRunLength, first,
            (uint)words.Length, 2000000, pairs);
        byte[] body = new byte[7 + block.Length];
        body[0] = EnfProtocol.EvLogicStream;
        body[1] = (byte)sequence; body[2] = (byte)(sequence >> 8);
        for (int i = 0; i < 4; i++) body[3 + i] = (byte)(dropped >> (8 * i));
        Buffer.BlockCopy(block, 0, body, 7, block.Length);
        var wire = new List<byte>(EnfProtocol.StreamHeader(0, 0, sequence));
        wire.AddRange(EnfProtocol.Chunk(EnfProtocol.ChEvent, body));
        board.GetType().GetMethod("PushData").Invoke(board, new object[] { wire.ToArray() });
    }
    private static void PushLossOnly(object board, ushort sequence, uint dropped)
    {
        byte[] body = new byte[7]; body[0] = EnfProtocol.EvLogicStream;
        body[1] = (byte)sequence; body[2] = (byte)(sequence >> 8);
        for (int i = 0; i < 4; i++) body[3 + i] = (byte)(dropped >> (8 * i));
        var wire = new List<byte>(EnfProtocol.StreamHeader(0, 0, sequence));
        wire.AddRange(EnfProtocol.Chunk(EnfProtocol.ChEvent, body));
        board.GetType().GetMethod("PushData").Invoke(board, new object[] { wire.ToArray() });
    }
    private static ushort[] Read(EnfDevice d, out uint loss, out uint rate)
    {
        return d.WaitDequeueLogicStreamPush(0, out loss, out rate);
    }
    private static void ExactLimit()
    {
        object board = NewBoard();
        using (var dev = Open(board))
        {
            uint loss, rate; Push(board, 0, 0, 1, new ushort[] { 5 }); Read(dev, out loss, out rate);
            // Expected index 2 + reported (max-3) wraps to max-1;
            // first=1 adds three network positions, exactly uint.MaxValue.
            Push(board, 1, uint.MaxValue - 3, 1, new ushort[] { 6 });
            bool exact = false;
            try
            {
                ushort[] data = Read(dev, out loss, out rate);
                exact = loss == uint.MaxValue && rate == 2000000 && data.Length == 1 && data[0] == 6;
            }
            catch (InvalidOperationException) { }
            Check(exact, "exactly uint.MaxValue loss is representable and not rejected");
        }
    }
    private static void TooLargeAndRetry()
    {
        object board = NewBoard();
        using (var dev = Open(board))
        {
            uint loss, rate; Push(board, 0, 0, 1, new ushort[] { 5 }); Read(dev, out loss, out rate);
            Push(board, 1, uint.MaxValue - 3, 2, new ushort[] { 6 }); // max-3 + 4 = max+1
            bool rejected = false;
            try { Read(dev, out loss, out rate); }
            catch (InvalidOperationException ex)
            {
                rejected = ex.Message.IndexOf("represent", StringComparison.OrdinalIgnoreCase) >= 0
                    || ex.Message.IndexOf("uint", StringComparison.OrdinalIgnoreCase) >= 0;
            }
            Check(rejected, "loss beyond uint.MaxValue is explicitly refused instead of clipped");
            // Synthetic retransmission tests state atomicity only. UDP does not
            // promise this event will actually be resent by the board.
            Push(board, 1, 0, 2, new ushort[] { 7 });
            ushort[] data = Read(dev, out loss, out rate);
            Check(loss == 0 && data.Length == 1 && data[0] == 7,
                "a corrected same-sequence event is accepted after refusal (state not committed)");
        }
    }
    private static void NormalGapAndDuplicate()
    {
        object board = NewBoard();
        using (var dev = Open(board))
        {
            uint loss, rate; Push(board, 0, 0, 10, new ushort[] { 1, 1 }); Read(dev, out loss, out rate);
            Push(board, 1, 2, 17, new ushort[] { 2, 3 });
            ushort[] data = Read(dev, out loss, out rate);
            Check(loss == 5 && rate == 2000000 && data.Length == 2 && data[0] == 2 && data[1] == 3,
                "normal board drop plus network gap is counted exactly");
            Push(board, 1, 2, 17, new ushort[] { 2, 3 });
            Check(Read(dev, out loss, out rate).Length == 0 && loss == 0,
                "duplicate push event still cannot replay data");
        }
    }
    private static void UnretriedRejectionAndLossOnly()
    {
        object board = NewBoard();
        using (var dev = Open(board))
        {
            uint loss, rate; Push(board, 0, 0, 1, new ushort[] { 5 }); Read(dev, out loss, out rate);
            Push(board, 1, uint.MaxValue - 3, 2, new ushort[] { 6 });
            try { Read(dev, out loss, out rate); } catch (InvalidOperationException) { }
            Push(board, 2, 0, 3, new ushort[] { 8 });
            bool discontinuous = false;
            try { Read(dev, out loss, out rate); }
            catch (InvalidOperationException ex) { discontinuous = ex.Message.Contains("sequence is discontinuous"); }
            Check(discontinuous, "without synthetic retry the next sequence cannot silently conceal the rejected event");
        }
        board = NewBoard();
        using (var dev = Open(board))
        {
            uint loss, rate; Push(board, 0, 0, 10, new ushort[] { 1, 1 }); Read(dev, out loss, out rate);
            PushLossOnly(board, 1, 3); ushort[] empty = Read(dev, out loss, out rate);
            bool exact = empty.Length == 0 && loss == 3;
            Push(board, 2, 0, 15, new ushort[] { 2 }); ushort[] data = Read(dev, out loss, out rate);
            Check(exact && loss == 0 && data.Length == 1 && data[0] == 2,
                "loss-only event advances expected sample once before the next contiguous block");
        }
    }
    private static void SequenceAndIndexWrap()
    {
        object board = NewBoard();
        using (var dev = Open(board))
        {
            Set(dev, "_logicPushHasSequence", true); Set(dev, "_logicPushLastSequence", (ushort)65535);
            Set(dev, "_logicPushHasSample", true); Set(dev, "_logicPushExpectedSample", uint.MaxValue - 1);
            Push(board, 0, 2, 0, new ushort[] { 9 });
            uint loss, rate; ushort[] data = Read(dev, out loss, out rate);
            Check(loss == 2 && rate == 2000000 && data.Length == 1 && data[0] == 9,
                "u16 sequence and u32 sample-index wrap retain existing wire semantics");
        }
    }
    public static int Main()
    {
        try { ExactLimit(); TooLargeAndRetry(); NormalGapAndDuplicate(); UnretriedRejectionAndLossOnly(); SequenceAndIndexWrap(); }
        catch (Exception ex) { fail++; Console.WriteLine("[ERROR] " + ex); }
        Console.WriteLine("LOGIC PUSH LOSS: " + pass + " passed / " + fail + " failed (fake board, not physical capture)");
        return fail == 0 ? 0 : 1;
    }
}
