// Structural RLE fixtures and synthetic ENF events, not a real board or firmware test.
using System;
using System.Collections.Generic;
using System.Reflection;
using Enf.OcsFFT.Core.Signals;
using Enf.OcsFFT.Transport;

internal static class LogicBlockIntegrityProbe
{
    private static int pass, fail;
    private static void Check(bool ok, string name)
    {
        Console.WriteLine("[" + (ok ? "PASS" : "FAIL") + "] " + name);
        if (ok) pass++; else fail++;
    }
    private static byte[] Block(byte flags, uint first, uint samples, params ushort[] offsetWordPairs)
    {
        if ((offsetWordPairs.Length & 1) != 0) throw new ArgumentException("pairs");
        int count = offsetWordPairs.Length / 2;
        byte[] result = new byte[17 + 4 * count];
        result[2] = flags;
        for (int i = 0; i < 4; i++) { result[3 + i] = (byte)(first >> (8 * i)); result[7 + i] = (byte)(samples >> (8 * i)); }
        const uint rate = 2000000;
        for (int i = 0; i < 4; i++) result[11 + i] = (byte)(rate >> (8 * i));
        result[15] = (byte)count; result[16] = (byte)(count >> 8);
        for (int i = 0; i < offsetWordPairs.Length; i++)
        { result[17 + 2 * i] = (byte)offsetWordPairs[i]; result[18 + 2 * i] = (byte)(offsetWordPairs[i] >> 8); }
        return result;
    }
    private static bool Refused(byte[] block)
    {
        try { LogicBlock.Parse(block); return false; }
        catch (ArgumentException) { return true; }
    }
    private static void GoodShapes()
    {
        byte[] legal = Block(1, 123, 8, 0, 3, 3, 7, 7, 0x80);
        LogicBlock block = LogicBlock.Parse(legal); ushort[] words = block.Expand();
        Check(words.Length == 8 && words[0] == 3 && words[2] == 3 && words[3] == 7
            && words[6] == 7 && words[7] == 0x80 && block.Header.First == 123,
            "legal RLE keeps every word and explicit transition offset");
        ushort[] quiet = LogicBlock.Parse(Block(1, 0, 65535, 0, 0x55)).Expand();
        Check(quiet.Length == 65535 && quiet[0] == 0x55 && quiet[65534] == 0x55,
            "a long single-run block at current firmware push boundary is preserved");
        Check(LogicBlock.Parse(Block(1, 0, 0)).Expand().Length == 0,
            "empty block remains empty and does not fabricate words");
        var many = new ushort[600]; for (int i = 0; i < 300; i++) { many[2 * i] = (ushort)i; many[2 * i + 1] = (ushort)(i & 1); }
        byte[] wide = Block(1, 0, 300, many); bool uartRefused = Refused(wide);
        ushort[] stream = LogicBlock.Parse(wide, LogicBlock.MaxStreamPairs).Expand();
        bool exact = uartRefused && stream.Length == 300;
        for (int i = 0; exact && i < stream.Length; i++) exact &= stream[i] == (i & 1);
        Check(exact, "300 explicit UDP pairs work while the 240-pair UART ceiling remains enforced");
        var boundary = new ushort[682]; for (int i = 0; i < 341; i++) { boundary[2 * i] = (ushort)i; boundary[2 * i + 1] = (ushort)i; }
        ushort[] upTo340 = new ushort[680]; Array.Copy(boundary, upTo340, 680);
        bool accepts340 = LogicBlock.Parse(Block(1, 0, 340, upTo340), LogicBlock.MaxStreamPairs).Expand().Length == 340;
        bool rejects341 = false;
        try { LogicBlock.Parse(Block(1, 0, 341, boundary), LogicBlock.MaxStreamPairs); } catch (ArgumentException) { rejects341 = true; }
        Check(accepts340 && rejects341, "UDP pair count accepts exactly 340 and refuses 341 without clipping");
    }
    private static void Malformed()
    {
        Check(Refused(Block(3, 0, 1, 0, 4)) && Refused(Block(0, 0, 1, 0, 4)),
            "unsupported flag combinations are rejected rather than interpreted as RLE");
        Check(Refused(Block(1, 0, 3)), "a nonempty block without a first value cannot fabricate zeros");
        Check(Refused(Block(1, 0, 0, 0, 4)), "an empty block with pairs is contradictory");
        Check(Refused(Block(1, 0, 5, 1, 4)), "a first transition offset other than zero is rejected");
        Check(Refused(Block(1, 0, 5, 0, 1, 2, 2, 2, 3)), "duplicate transition offsets are rejected");
        Check(Refused(Block(1, 0, 5, 0, 1, 3, 2, 2, 3)), "descending transition offsets are rejected");
        Check(Refused(Block(1, 0, 5, 0, 1, 5, 2)) && Refused(Block(1, 0, 5, 0, 1, 6, 2)),
            "transitions at or beyond the exclusive end are rejected");
        byte[] cut = Block(1, 0, 2, 0, 1); Array.Resize(ref cut, cut.Length - 1);
        Check(Refused(cut), "truncated pair data remains rejected");
        Check(Refused(Block(1, 0, uint.MaxValue, 0, 1)),
            "an unrepresentable expansion length is rejected before transport can commit");
    }
    private static void MutationAfterParse()
    {
        LogicBlock b = LogicBlock.Parse(Block(1, 0, 2, 0, 1));
        b.Header.Flags = 3; bool badFlag = false;
        try { b.Expand(); } catch (ArgumentException) { badFlag = true; }
        b = LogicBlock.Parse(Block(1, 0, 2, 0, 1)); b.Pairs.Clear(); bool missing = false;
        try { b.Expand(); } catch (ArgumentException) { missing = true; }
        b = LogicBlock.Parse(Block(1, 0, 2, 0, 1)); b.Header.Samples = uint.MaxValue; bool huge = false;
        try { b.Expand(); } catch (ArgumentException) { huge = true; } catch (OverflowException) { }
        Check(badFlag && missing && huge,
            "mutable parsed headers/pairs are revalidated before expansion and oversized count is explicit");
    }
    private static void RandomRoundtrip()
    {
        var random = new Random(9913); bool exact = true; int samples = 0;
        for (int trial = 0; trial < 1000 && exact; trial++)
        {
            int count = random.Next(1, 257); ushort[] words = new ushort[count];
            for (int i = 0; i < count; i++) words[i] = (ushort)(i > 0 && random.Next(3) != 0 ? words[i - 1] : random.Next(0, 65536));
            var pairs = LogicBlock.Compact(words);
            // The UART builder has a 240-pair limit; retry only the rare
            // denser samples as a separate 340-pair UDP payload.
            byte[] bytes;
            if (pairs.Count <= LogicBlock.MaxPairs) bytes = LogicBlock.BuildBlock(trial, 1, 0, (uint)count, 1000000, pairs);
            else
            {
                ushort[] flat = new ushort[pairs.Count * 2];
                for (int i = 0; i < pairs.Count; i++) { flat[2 * i] = pairs[i].Key; flat[2 * i + 1] = pairs[i].Value; }
                bytes = Block(1, 0, (uint)count, flat);
            }
            ushort[] output = LogicBlock.Parse(bytes, LogicBlock.MaxStreamPairs).Expand();
            exact &= output.Length == count;
            for (int i = 0; exact && i < count; i++) exact &= words[i] == output[i];
            samples += count;
        }
        Check(exact && samples > 100000, "1000 deterministic legal RLE blocks round-trip without changed samples");
    }
    private static object Board()
    {
        var type = typeof(EnfDevice).Assembly.GetType("Enf.OcsFFT.Transport.FakeEnfBoard", true);
        return Activator.CreateInstance(type, true);
    }
    private static void Push(object board, ushort seq, byte[] block)
    {
        byte[] ev = new byte[7 + block.Length]; ev[0] = EnfProtocol.EvLogicStream;
        ev[1] = (byte)seq; ev[2] = (byte)(seq >> 8); Buffer.BlockCopy(block, 0, ev, 7, block.Length);
        var packet = new List<byte>(EnfProtocol.StreamHeader(0, 0, seq)); packet.AddRange(EnfProtocol.Chunk(EnfProtocol.ChEvent, ev));
        board.GetType().GetMethod("PushData").Invoke(board, new object[] { packet.ToArray() });
    }
    private static void TransportState()
    {
        object board = Board(); var source = (IEnfDatagramSource)board.GetType().GetField("Source").GetValue(board);
        using (var dev = new EnfDevice((ITransport)board, source, new EnfDeviceOptions { CommandTimeoutMs = 50 }))
        {
            dev.Open(); uint loss, rate;
            Push(board, 0, Block(1, 0, 1, 0, 1)); dev.WaitDequeueLogicStreamPush(0, out loss, out rate);
            Push(board, 1, Block(1, 1, 3)); bool refused = false;
            try { dev.WaitDequeueLogicStreamPush(0, out loss, out rate); } catch (ArgumentException) { refused = true; }
            Check(refused, "malformed push block is rejected by the real transport before claiming data");
            Push(board, 1, Block(1, 1, 1, 0, 7));
            ushort[] data = dev.WaitDequeueLogicStreamPush(0, out loss, out rate);
            Check(data.Length == 1 && data[0] == 7 && loss == 0,
                "synthetic corrected same-sequence event proves rejection did not commit index state");
        }
    }
    public static int Main()
    {
        try { GoodShapes(); Malformed(); MutationAfterParse(); RandomRoundtrip(); TransportState(); }
        catch (Exception ex) { fail++; Console.WriteLine("[ERROR] " + ex); }
        Console.WriteLine("LOGIC BLOCK INTEGRITY: " + pass + " passed / " + fail + " failed (synthetic/fake only)");
        return fail == 0 ? 0 : 1;
    }
}
