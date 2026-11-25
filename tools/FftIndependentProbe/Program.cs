// Emit actual product FFT/STFT results for an independent NumPy oracle.
using System;
using System.Collections.Generic;
using System.IO;
using Enf.OcsFFT.Core.Fft;
internal static class Program
{
    private static void WriteArray(BinaryWriter w, double[] a)
    { for (int i = 0; i < a.Length; i++) w.Write(a[i]); }
    public static int Main(string[] args)
    {
        if (args.Length != 2) throw new ArgumentException("input and output files required");
        byte[] raw = File.ReadAllBytes(args[0]);
        if (raw.Length % 8 != 0) throw new InvalidDataException("input length");
        var data = new double[raw.Length / 8]; Buffer.BlockCopy(raw, 0, data, 0, raw.Length);
        if (!BitConverter.IsLittleEndian) throw new InvalidOperationException("fixture encoding requires little endian");
        using (var w = new BinaryWriter(File.Create(args[1])))
        {
            w.Write(0x43464654); w.Write(72);
            foreach (int n in new[] { 64, 128, 256 })
            foreach (WindowKind win in new[] { WindowKind.Rect, WindowKind.Hann, WindowKind.Hamming, WindowKind.BlackmanHarris })
            foreach (int hop in new[] { n / 4, n / 2, n })
            foreach (bool remove in new[] { false, true })
            {
                var batch = StftAnalyzer.Analyze(data, 48000, win, n, hop, null, remove, true, null);
                var stream = new StftStreamer(n, hop, win, 48000, null, remove, true, null);
                var rows = new List<double[]>(); int at = 0, ci = 0; int[] chunks = { 1, 3, 61, 7, 127, 19 };
                while (at < data.Length)
                {
                    int take = Math.Min(chunks[ci++ % chunks.Length], data.Length - at);
                    rows.AddRange(stream.Feed(data, at, take)); at += take;
                }
                bool same = rows.Count == batch.FrameCount;
                for (int f = 0; same && f < rows.Count; f++)
                    for (int k = 0; same && k < batch.Bins; k++)
                        same = BitConverter.DoubleToInt64Bits(rows[f][k]) == BitConverter.DoubleToInt64Bits(batch.Db[f][k]);
                var first = new double[n]; Array.Copy(data, first, n);
                SpectrumResult spectrum = SpectrumAnalyzer.Analyze(first, 48000, win, 8);
                w.Write(n); w.Write((int)win); w.Write(hop); w.Write(remove ? 1 : 0);
                w.Write(batch.FrameCount); w.Write(batch.Bins); w.Write(same ? 1 : 0);
                WriteArray(w, spectrum.Re); WriteArray(w, spectrum.Im); WriteArray(w, spectrum.Frequencies);
                WriteArray(w, spectrum.Amplitudes); WriteArray(w, spectrum.Db);
                for (int f = 0; f < batch.FrameCount; f++)
                { w.Write(batch.FrameStartSeconds[f]); WriteArray(w, batch.Db[f]); WriteArray(w, batch.Phase[f]); }
            }
            // Non-finite samples must mark every overlapping frame as a hole.
            var broken = (double[])data.Clone(); broken[200] = double.NaN;
            StftResult hole = StftAnalyzer.Analyze(broken, 48000, WindowKind.Hann, 128, 32, null, false, true, null);
            w.Write(hole.FrameCount); w.Write(hole.NonFiniteFrames);
            for (int f = 0; f < hole.FrameCount; f++)
            {
                bool allHole = true;
                for (int k = 0; k < hole.Bins; k++) allHole &= double.IsNaN(hole.Db[f][k]) && double.IsNaN(hole.Phase[f][k]);
                w.Write(allHole ? 1 : 0);
            }
        }
        return 0;
    }
}
