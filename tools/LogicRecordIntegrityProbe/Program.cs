// Finite LA record, real transport and synthetic fake board; not physical data.
using System;
using System.Reflection;
using Enf.OcsFFT.Transport;

internal static class LogicRecordIntegrityProbe
{
    private static int pass, fail;
    private static void Check(bool ok, string name)
    {
        Console.WriteLine("[" + (ok ? "PASS" : "FAIL") + "] " + name);
        if (ok) pass++; else fail++;
    }
    private static object Board(int count, int chunk, int faultFrom, int firstDelta, uint faultRate)
    {
        Type type = typeof(EnfDevice).Assembly.GetType("Enf.OcsFFT.Transport.FakeEnfBoard", true);
        object board = Activator.CreateInstance(type, true); ushort[] words = new ushort[count];
        for (int i = 0; i < count; i++) words[i] = (ushort)(i * 7 + 1);
        type.GetField("LogicFiniteWords").SetValue(board, words);
        type.GetField("LogicFiniteChunkLimit").SetValue(board, chunk);
        type.GetField("LogicFiniteFaultFrom").SetValue(board, faultFrom);
        type.GetField("LogicFiniteFirstDelta").SetValue(board, firstDelta);
        type.GetField("LogicFiniteFaultRate").SetValue(board, faultRate);
        return board;
    }
    private static EnfDevice Open(object board)
    {
        var source = (IEnfDatagramSource)board.GetType().GetField("Source").GetValue(board);
        var dev = new EnfDevice((ITransport)board, source, new EnfDeviceOptions { CommandTimeoutMs = 50 });
        dev.Open(); return dev;
    }
    private static EnfDevice.EnfLogicCapture Pull(EnfDevice dev, int depth)
    {
        var session = new EnfDevice.EnfLogicCapture { Depth = depth, RequestedDepth = depth,
            ActualRateHz = 1000000, Groups = 1 };
        return dev.PullLogicLiveFrame(session, 0);
    }
    private static bool Refused(int count, int chunk, int faultFrom, int firstDelta, uint rate, string keyword)
    {
        object board = Board(count, chunk, faultFrom, firstDelta, rate);
        using (var dev = Open(board))
        {
            try { Pull(dev, 16); return false; }
            catch (InvalidOperationException ex) { return ex.Message.IndexOf(keyword, StringComparison.OrdinalIgnoreCase) >= 0; }
        }
    }
    private static void Run()
    {
        object board = Board(16, 5, -1, 0, 0);
        using (var dev = Open(board))
        {
            EnfDevice.EnfLogicCapture capture = Pull(dev, 16);
            bool exact = capture.Words.Length == 16;
            for (int i = 0; exact && i < 16; i++) exact &= capture.Words[i] == i * 7 + 1;
            Check(exact && capture.ActualRateHz == 1000000, "contiguous finite blocks retain all 16 words in order");
        }
        Check(Refused(16, 5, 5, 1, 0, "index"), "forward gap in a later record block is refused instead of stitched");
        Check(Refused(16, 5, 5, -1, 0, "index"), "overlap in a later record block is refused instead of replayed");
        Check(Refused(16, 5, 0, 1, 0, "index"), "a first record block at the wrong index is refused");
        Check(Refused(16, 5, 5, 0, 2000000, "rate"), "a rate transition within one finite record is refused");
        Check(Refused(17, 0, -1, 0, 0, "depth"), "block beyond requested record depth is refused rather than cropped");
        board = Board(5, 5, -1, 0, 0);
        using (var dev = Open(board))
        {
            EnfDevice.EnfLogicCapture partial = Pull(dev, 16);
            bool values = partial.Words.Length == 5;
            for (int i = 0; values && i < 5; i++) values &= partial.Words[i] == i * 7 + 1;
            Check(values && partial.Note != null && partial.Note.IndexOf("incomplete", StringComparison.OrdinalIgnoreCase) >= 0,
                "a short record preserves its actual words and explicitly reports incompleteness");
        }
        board = Board(0, 0, -1, 0, 0);
        using (var dev = Open(board))
        {
            EnfDevice.EnfLogicCapture capture = Pull(dev, 16);
            Check(capture.Words.Length == 0, "empty record stays empty without fabricated samples");
        }
    }
    public static int Main()
    {
        try { Run(); }
        catch (Exception ex) { fail++; Console.WriteLine("[ERROR] " + ex); }
        Console.WriteLine("LOGIC RECORD INTEGRITY: " + pass + " passed / " + fail + " failed (fake board only)");
        return fail == 0 ? 0 : 1;
    }
}
