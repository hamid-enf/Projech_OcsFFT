using System;
using System.IO;

internal static class Program
{
    private static bool Reject(int bits, int count, byte[] bytes)
    {
        try { PackedDecoder.Decode(bits, count, bytes); return false; }
        catch (ArgumentException) { return true; }
        catch (FormatException) { return true; }
    }
    private static int Main(string[] args)
    {
        int cases = 0, badCases = 0;
        try
        {
            using (var f = File.OpenRead(args[0]))
            using (var r = new BinaryReader(f))
            {
                if (r.ReadUInt32() != 0x31565041u) throw new Exception("fixture magic"); // APV1
                int n = r.ReadInt32();
                for (int c = 0; c < n; c++)
                {
                    int bits = r.ReadByte(), count = r.ReadUInt16(), len = r.ReadUInt16();
                    byte[] payload = r.ReadBytes(len);
                    if (payload.Length != len) throw new Exception("short fixture");
                    short[] want = new short[count];
                    for (int i = 0; i < count; i++) want[i] = r.ReadInt16();
                    short[] actual = PackedDecoder.Decode(bits, count, payload);
                    if (actual.Length != want.Length) throw new Exception("wrong sample count");
                    for (int i = 0; i < count; i++)
                        if (actual[i] != want[i]) throw new Exception("value mismatch " + bits + "/" + count + "/" + i);
                    cases++;
                    if (!Reject(bits, count + 1, payload)) throw new Exception("accepted wrong count");
                    badCases++;
                    if (len > 0)
                    {
                        byte[] truncated = new byte[len - 1]; Array.Copy(payload, truncated, len - 1);
                        if (!Reject(bits, count, truncated)) throw new Exception("accepted truncated payload");
                        badCases++;
                    }
                    byte[] extra = new byte[len + 1]; Array.Copy(payload, extra, len);
                    if (!Reject(bits, count, extra)) throw new Exception("accepted excess byte");
                    badCases++;
                    int used = count * bits % 8;
                    if (used != 0)
                    {
                        byte[] badPad = (byte[])payload.Clone(); badPad[len - 1] |= (byte)(1 << used);
                        if (!Reject(bits, count, badPad)) throw new Exception("accepted nonzero padding");
                        badCases++;
                    }
                }
                if (f.Position != f.Length) throw new Exception("trailing fixture bytes");
            }
            if (!Reject(9, 0, new byte[0]) || !Reject(8, -1, new byte[0]) ||
                !Reject(16, int.MaxValue, new byte[0]) || !Reject(8, 1, null))
                throw new Exception("invalid argument accepted");
            Console.WriteLine("C→C# packing prototype: " + cases + " vectors, " + badCases
                + " malformed cases rejected (synthetic, not product wire)");
            return 0;
        }
        catch (Exception e)
        {
            Console.Error.WriteLine("[FAIL] " + e);
            return 1;
        }
    }
}
