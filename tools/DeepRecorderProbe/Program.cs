// Byte-for-byte recorder oracle against the previous per-sample packing law.
// Runs product DeepRecorder with synthetic data; no real acquisition or WPF.
using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Text.Json;
using Enf.OcsFFT.Core.Capture;

internal static class DeepRecorderProbe
{
    private static int passed, failed;
    private static void Check(string text, bool ok, string detail = "")
    {
        Console.WriteLine("[" + (ok ? "PASS" : "FAIL") + "] " + text + " " + detail);
        if (ok) passed++; else failed++;
    }
    private static byte[] OldPacking(double[] values)
    {
        var bytes = new byte[values.Length * 8];
        var one = new long[1];
        for (int i = 0; i < values.Length; i++)
        {
            one[0] = BitConverter.DoubleToInt64Bits(values[i]);
            Buffer.BlockCopy(one, 0, bytes, i * 8, 8);
        }
        return bytes;
    }
    private static string Hash(byte[] data, int count)
    {
        ulong hash = 14695981039346656037UL;
        unchecked { for (int i = 0; i < count; i++) { hash ^= data[i]; hash *= 1099511628211UL; } }
        return hash.ToString("X16", System.Globalization.CultureInfo.InvariantCulture);
    }
    private static bool Validate(string path, byte[] expected, int samples, bool interrupted, long gapIndex, long missing)
    {
        byte[] file = File.ReadAllBytes(path);
        int offset = CaptureFile.Magic.Length + 4 + DeepRecorder.ReservedHeaderBytes;
        if (file.Length != offset + samples * 8) return false;
        for (int i = 0; i < samples * 8; i++) if (file[offset + i] != expected[i]) return false;
        int hlen = BitConverter.ToInt32(file, CaptureFile.Magic.Length);
        if (hlen != DeepRecorder.ReservedHeaderBytes) return false;
        using (JsonDocument json = JsonDocument.Parse(Encoding.UTF8.GetString(file, CaptureFile.Magic.Length + 4, hlen)))
        {
            JsonElement h = json.RootElement;
            if (h.GetProperty("sample_count").GetInt64() != samples
                || h.GetProperty("payload_checksum").GetString() != Hash(expected, samples * 8)
                || h.GetProperty("interrupted").GetString() != (interrupted ? "true" : "false")) return false;
            JsonElement sp = h.GetProperty("source_params");
            if (missing > 0)
            {
                JsonElement gaps = sp.GetProperty("gaps");
                if (gaps.GetArrayLength() != 1 || gaps[0][0].GetInt64() != gapIndex
                    || gaps[0][1].GetInt64() != missing || sp.GetProperty("gaps_total_missing").GetInt64() != missing) return false;
            }
            else if (sp.TryGetProperty("gaps", out _)) return false;
        }
        return true;
    }
    private static double[] Values(int n)
    {
        long[] special = { 0, long.MinValue, 1, -1, 0x7ff0000000000000L,
            unchecked((long)0xfff0000000000000UL), 0x7ff8000000000001L, 0x7ff0000000000001L,
            0x7fefffffffffffffL, 0x0010000000000000L };
        var rng = new Random(434); var data = new double[n]; var bytes = new byte[8];
        for (int i = 0; i < n; i++)
        {
            long bits;
            if (i < special.Length) bits = special[i];
            else { rng.NextBytes(bytes); bits = BitConverter.ToInt64(bytes, 0); }
            data[i] = BitConverter.Int64BitsToDouble(bits);
        }
        return data;
    }
    private static void OneCase(string dir, double[] all, byte[] bytes, int chunk, bool gap)
    {
        string path = Path.Combine(dir, "case-" + chunk + "-" + gap + ".enfcap");
        int checkpoint = Math.Min(all.Length, 8191 + 17); int at = 0;
        using (var rec = new DeepRecorder(path, 48000, "synthetic/probe"))
        {
            while (at < checkpoint)
            {
                int take = Math.Min(chunk, checkpoint - at); var piece = new double[take];
                Array.Copy(all, at, piece, 0, take); rec.Append(piece); at += take;
            }
            rec.Append(new double[0]);
            if (gap) rec.NoteGap(13);
            rec.FlushCheckpoint();
            Check("checkpoint bytes, FNV, count and gap ledger: chunk " + chunk,
                rec.SamplesWritten == checkpoint && Validate(path, bytes, checkpoint, true, checkpoint, gap ? 13 : 0));
            while (at < all.Length)
            {
                int take = Math.Min(chunk, all.Length - at); var piece = new double[take];
                Array.Copy(all, at, piece, 0, take); rec.Append(piece); at += take;
            }
            rec.Close();
            Check("closed bytes, FNV, count and gap ledger: chunk " + chunk,
                rec.SamplesWritten == all.Length && Validate(path, bytes, all.Length, false, checkpoint, gap ? 13 : 0));
            bool refused = false; try { rec.Append(new double[] { 1 }); } catch (ObjectDisposedException) { refused = true; }
            Check("append after close is refused: chunk " + chunk, refused);
        }
    }
    public static int Main(string[] args)
    {
        if (args.Length != 1) throw new ArgumentException("Pass a new scratch directory.");
        string dir = Path.GetFullPath(args[0]);
        if (Directory.Exists(dir) || File.Exists(dir)) throw new IOException("Output must not already exist.");
        Directory.CreateDirectory(dir);
        double[] all = Values(32793); byte[] expected = OldPacking(all);
        foreach (int chunk in new[] { 1, 17, 8191, 8192, 8193, 32793 }) OneCase(dir, all, expected, chunk, chunk == 17);
        Console.WriteLine("DEEP RECORDER BYTE ORACLE: " + passed + " passed / " + failed + " failed (synthetic)");
        return failed == 0 ? 0 : 1;
    }
}
