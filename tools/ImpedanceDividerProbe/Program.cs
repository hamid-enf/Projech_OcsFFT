// Deterministic voltage-divider vectors for the independent Python oracle.
using System;
using System.Globalization;
using System.IO;
using System.Text;
using Enf.OcsFFT.Core.Signals;

internal static class Program
{
    private static double Next(ref ulong state)
    {
        state = unchecked(state * 6364136223846793005UL + 1442695040888963407UL);
        return (state >> 11) / 9007199254740992.0;
    }

    private static string Number(double x) { return x.ToString("R", CultureInfo.InvariantCulture); }

    private static int WriteMagnitudeVectors(string path)
    {
        const int count = 100000;
        ulong state = 0xD10DE1234567UL;
        using (var stream = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.None))
        using (var writer = new StreamWriter(stream, new UTF8Encoding(false)))
        {
            writer.WriteLine("re_ohm,im_ohm,magnitude_ohm");
            for (int i = 0; i < count; i++)
            {
                double exponent = -300.0 + 600.0 * Next(ref state);
                double otherExponent = (i % 2 == 0)
                    ? Math.Max(-300.0, Math.Min(300.0, exponent - 3.0 + 6.0 * Next(ref state)))
                    : -300.0 + 600.0 * Next(ref state);
                double re = Math.Pow(10.0, exponent) * (0.1 + 0.9 * Next(ref state));
                double im = Math.Pow(10.0, otherExponent) * (0.1 + 0.9 * Next(ref state));
                if (Next(ref state) < 0.5) re = -re;
                if (Next(ref state) < 0.5) im = -im;
                var z = new Impedance { ReOhms = re, ImOhms = im };
                writer.Write(Number(re)); writer.Write(',');
                writer.Write(Number(im)); writer.Write(',');
                writer.WriteLine(Number(z.MagnitudeOhms));
            }
        }
        Console.WriteLine("Wrote {0} deterministic impedance-magnitude vectors to {1}", count, path);
        return 0;
    }

    private static int Main(string[] args)
    {
        try { return Generate(args); }
        catch (IOException ex) { Console.Error.WriteLine("Cannot create vector file: " + ex.Message); return 1; }
        catch (UnauthorizedAccessException ex) { Console.Error.WriteLine("Cannot create vector file: " + ex.Message); return 1; }
    }

    private static int Generate(string[] args)
    {
        if (args.Length == 2 && args[0] == "--magnitude")
            return WriteMagnitudeVectors(args[1]);
        if (args.Length != 1 || args[0] == "--magnitude")
        {
            Console.Error.WriteLine("Usage: ImpedanceDividerProbe [--magnitude] <new-output.csv>");
            return 2;
        }
        const int count = 100000;
        ulong state = 0x51B1C0DDA710UL;
        using (var stream = new FileStream(args[0], FileMode.CreateNew, FileAccess.Write, FileShare.None))
        using (var writer = new StreamWriter(stream, new UTF8Encoding(false)))
        {
            writer.WriteLine("gain_db,phase_deg,r_ref_ohm,z_re_ohm,z_im_ohm");
            for (int i = 0; i < count; i++)
            {
                double gainDb = -90.0 + 120.0 * Next(ref state);
                double phaseDeg = -180.0 + 360.0 * Next(ref state);
                double reference = Math.Pow(10.0, -1.0 + 8.0 * Next(ref state));
                Impedance z = ImpedanceDivider.FromTransfer(gainDb, phaseDeg, reference);
                writer.Write(Number(gainDb)); writer.Write(',');
                writer.Write(Number(phaseDeg)); writer.Write(',');
                writer.Write(Number(reference)); writer.Write(',');
                writer.Write(Number(z.ReOhms)); writer.Write(',');
                writer.WriteLine(Number(z.ImOhms));
            }
        }
        Console.WriteLine("Wrote {0} deterministic divider vectors to {1}", count, args[0]);
        return 0;
    }
}
