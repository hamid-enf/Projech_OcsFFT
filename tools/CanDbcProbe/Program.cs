// Seeded independent BigInteger oracle for the actual classic DBC code.
using System;
using System.Numerics;
using System.Globalization;
using System.IO;
using System.Linq;
using Enf.OcsFFT.Core.Can;
internal static class CanBitOracle
{
    static int Main(string[] args)
    {
        if (args.Length == 2 && args[0] == "--mux-stdin") return MuxStdin(args[1]);
        if (args.Length != 0)
        {
            Console.Error.WriteLine("Usage: CanDbcProbe [--mux-stdin <dbc-file>]");
            return 2;
        }
        CheckBitOracle();
        return 0;
    }

    // Small line-oriented adapter for the optional independent cantools oracle.
    private static int MuxStdin(string path)
    {
        try
        {
            CanDatabase db = CanDatabase.Parse(File.ReadAllText(path));
            string line;
            while ((line = Console.ReadLine()) != null)
            {
                if ((line.Length & 1) != 0) throw new ArgumentException("hex input has odd length");
                var data = new byte[line.Length / 2];
                for (int i = 0; i < data.Length; i++)
                    data[i] = byte.Parse(line.Substring(2 * i, 2), NumberStyles.HexNumber, CultureInfo.InvariantCulture);
                var rows = CanDecoder.DecodeFrame(db, 16, data);
                if (rows == null) throw new ArgumentException("oracle fixture lacks message 16");
                Console.WriteLine(string.Join(",", rows.OrderBy(x => x.SignalName, StringComparer.Ordinal)
                    .Select(x => x.SignalName + "=" + x.RawValue.ToString(CultureInfo.InvariantCulture))));
            }
            return 0;
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine(ex.Message);
            return 1;
        }
    }

    private static void CheckBitOracle()
    {
        var random = new Random(125912);
        int total = 0, refused = 0;
        for (int endian = 0; endian <= 1; endian++)
        for (int width = 1; width <= 64; width++)
        for (int t = 0; t < 100; t++)
        {
            int linearStart = random.Next(65 - width);
            int start = endian == 1 ? linearStart :
                (linearStart / 8) * 8 + (7 - linearStart % 8);
            bool signed = random.Next(2) == 0;
            byte[] data = new byte[8]; random.NextBytes(data);
            string dbc = "BO_ 1 Msg: 8 Sender\n SG_ S : " + start + "|" + width
                + "@" + endian + (signed ? "-" : "+") + " (1,0) [0|1] \"\" S\n";
            CanMessage message;
            CanDatabase.Parse(dbc).TryGetMessage(1, out message);
            BigInteger expected = BigInteger.Zero;
            if (endian == 1)
            {
                for (int i = 0; i < width; i++)
                {
                    int b = start + i;
                    if (((data[b / 8] >> (b % 8)) & 1) != 0)
                        expected += BigInteger.One << i;
                }
            }
            else
            {
                int b = start;
                for (int i = 0; i < width; i++)
                {
                    expected *= 2;
                    expected += (data[b / 8] >> (b % 8)) & 1;
                    b = b % 8 == 0 ? b + 15 : b - 1;
                }
            }
            if (signed && (expected & (BigInteger.One << (width - 1))) != 0)
                expected -= BigInteger.One << width;
            try
            {
                long got = CanDecoder.Decode(message, data)[0].RawValue;
                if (expected > long.MaxValue || got != (long)expected)
                    throw new Exception("mismatch " + endian + "@" + start + "/" + width
                        + " signed=" + signed + " expected=" + expected + " got=" + got);
            }
            catch (ArgumentException ex)
            {
                if (expected <= long.MaxValue || signed || !ex.Message.Contains("beyond Int64.MaxValue")) throw;
                refused++;
            }
            total++;
        }
        // A wide raw value must not alias int-sized VAL_ entry 1.
        var m = new CanMessage { Name = "Labels", Length = 8 };
        var s = new CanSignal { Name = "S", StartBit = 0, BitLength = 40, IsIntel = true };
        s.Choices.Add(1, "ONE"); m.Signals.Add(s);
        var rows = CanDecoder.Decode(m, new byte[] { 1, 0, 0, 0, 1, 0, 0, 0 });
        if (rows[0].RawValue != 4294967297 || rows[0].Label != null)
            throw new Exception("truncated VAL_ label alias");
        Console.WriteLine("DBC_ORACLE total=" + total + " overflow_refused=" + refused + " label_alias=absent PASSED");
    }
}
