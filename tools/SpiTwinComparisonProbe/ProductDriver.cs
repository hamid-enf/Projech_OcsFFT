// Test driver for the actual Core SPI decoder. Input is a synthetic byte per
// sample; times below are sample indices, not measured hardware timestamps.
using System;
using System.Globalization;
using System.IO;
using Enf.OcsFFT.Core.Signals;
using Enf.OcsFFT.Core.Signals.Decoders;

internal static class ProductDriver
{
    public static int Main(string[] args)
    {
        if (args.Length != 6) return 2;
        byte[] raw = File.ReadAllBytes(args[0]);
        var words = new uint[raw.Length];
        for (int i = 0; i < words.Length; ++i) words[i] = raw[i];
        const double fs = 1000000.0;
        var capture = new LogicCapture(words, fs, 4);
        int seam = int.Parse(args[5], CultureInfo.InvariantCulture);
        if (seam > 0) capture.SegmentStarts = new[] { seam };
        var config = new DecoderConfig();
        config.MapPin(SpiDecoder.SclkPin, 0);
        config.MapPin(SpiDecoder.MosiPin, 1);
        config.MapPin(SpiDecoder.MisoPin, 2);
        if (args[4] != "255") config.MapPin(SpiDecoder.CsPin, 3);
        config.SetOption("cpol", args[1]); config.SetOption("cpha", args[2]);
        config.SetOption("bit-order", args[3]);
        DecoderResult result = new SpiDecoder().Decode(capture, config);
        if (!string.IsNullOrEmpty(result.Error))
        { Console.Error.WriteLine(result.Error); return 3; }
        foreach (DecoderRow row in result.Rows)
        {
            if (row.Kind != "spi-mosi" && row.Kind != "spi-miso") continue;
            int value = int.Parse(row.Text.Substring(2, 2), NumberStyles.HexNumber, CultureInfo.InvariantCulture);
            bool uncertain = row.Text.IndexOf(SpiDecoder.UncertaintyPrefix, StringComparison.Ordinal) >= 0;
            Console.WriteLine("ROW {0} {1} {2} {3} {4}", row.Lane,
                (long)Math.Round(row.StartSeconds * fs), (long)Math.Round(row.EndSeconds * fs),
                value, uncertain ? 1 : 0);
        }
        return 0;
    }
}
