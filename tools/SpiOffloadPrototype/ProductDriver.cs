// Actual Core SPI decoder on synthetic input; no hardware or WPF.
using System;
using System.Globalization;
using System.IO;
using Enf.OcsFFT.Core.Signals;
using Enf.OcsFFT.Core.Signals.Decoders;

internal static class ProductDriver
{
    public static int Main(string[] args)
    {
        if (args.Length != 10) return 2;
        byte[] bytes = File.ReadAllBytes(args[0]);
        var words = new uint[bytes.Length];
        for (int i = 0; i < words.Length; i++) words[i] = bytes[i];
        const double fs = 1000000;
        var capture = new LogicCapture(words, fs, 4);
        int seam = int.Parse(args[9], CultureInfo.InvariantCulture);
        if (seam > 0) capture.SegmentStarts = new[] { seam };
        var cfg = new DecoderConfig();
        cfg.MapPin("sclk", 0);
        if (args[7] == "1") cfg.MapPin("mosi", 1);
        if (args[8] == "1") cfg.MapPin("miso", 2);
        if (args[6] == "1") cfg.MapPin("cs", 3);
        cfg.SetOption("cpol", args[1]); cfg.SetOption("cpha", args[2]);
        cfg.SetOption("bit-order", args[3] == "1" ? "lsb" : "msb");
        cfg.SetOption("bits", args[4]); cfg.SetOption("cs-polarity", args[5] == "1" ? "high" : "low");
        DecoderResult result = new SpiDecoder().Decode(capture, cfg);
        if (!string.IsNullOrEmpty(result.Error)) { Console.Error.WriteLine(result.Error); return 3; }
        foreach (DecoderRow row in result.Rows)
        {
            int hexEnd = row.Text.IndexOf(' ');
            string hex = hexEnd < 0 ? row.Text : row.Text.Substring(0, hexEnd);
            uint value = uint.Parse(hex.Substring(2), NumberStyles.HexNumber, CultureInfo.InvariantCulture);
            int flags = row.Text.Contains(SpiDecoder.SamplingUncertaintyTag) ? 1 : 0;
            if (row.Text.Contains(SpiDecoder.AlignmentUncertaintyTag)) flags |= 2;
            if (row.Text.Contains(SpiDecoder.NonByteWordPrefix)) flags |= 4;
            long first = (long)Math.Round(row.StartSeconds * fs);
            long last = (long)Math.Round(row.EndSeconds * fs);
            long frame = row.TransactionStartSeconds.HasValue ? (long)Math.Round(row.TransactionStartSeconds.Value * fs) : -1;
            Console.WriteLine("{0} {1} {2} {3} {4} {5}", row.Lane, first, last, frame, value, flags);
        }
        return 0;
    }
}
