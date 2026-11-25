// Deterministic S11 vectors and actual S1P files for independent oracles.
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

    private static double Signed(ref ulong state) { return 2.0 * Next(ref state) - 1.0; }
    private static double Decade(ref ulong state) { return Math.Pow(10, -150.0 + 300.0 * Next(ref state)); }
    private static string Number(double x) { return x.ToString("R", CultureInfo.InvariantCulture); }
    private static Impedance Z(double re, double im) { return new Impedance { ReOhms = re, ImOhms = im }; }

    private static void WriteNew(string path, string content)
    {
        using (var stream = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.None))
        using (var writer = new StreamWriter(stream, Encoding.ASCII))
            writer.Write(content);
    }

    private static int Main(string[] args)
    {
        if (args.Length != 1 || !Directory.Exists(args[0]))
        {
            Console.Error.WriteLine("Usage: TouchstoneProbe <existing-output-directory>");
            return 2;
        }
        try
        {
            double[] f = { 0, 1, 1000, 100000, 200000, 1000000 };
            Impedance[] z = { Z(50, 0), Z(0, 0), Z(100, 0), Z(50, 50), Z(25, -20), Z(-100, 0) };
            WriteNew(Path.Combine(args[0], "model.s1p"),
                TouchstoneOnePort.Format(f, z, 50, ImpedanceSweepOrigin.Model));
            WriteNew(Path.Combine(args[0], "hardware.s1p"),
                TouchstoneOnePort.Format(f, z, 75, ImpedanceSweepOrigin.HardwareDividerEstimate));

            const int count = 100000;
            ulong state = 0x51A11C0FFEE123UL;
            using (var stream = new FileStream(Path.Combine(args[0], "vectors.csv"),
                FileMode.CreateNew, FileAccess.Write, FileShare.None))
            using (var writer = new StreamWriter(stream, new UTF8Encoding(false)))
            {
                writer.WriteLine("re_ohm,im_ohm,z0_ohm,s11_re,s11_im");
                for (int i = 0; i < count; i++)
                {
                    double reference = Decade(ref state), re, im;
                    switch (i % 5)
                    {
                        case 0: // typical complex impedance, including active values
                            re = reference * Signed(ref state) * 5.0;
                            im = reference * Signed(ref state) * 5.0;
                            break;
                        case 1: // near a match, with small but nonzero reactance
                            re = reference * (1.0 + Signed(ref state) * 1e-12);
                            im = reference * Math.Pow(10, -1.0 - 14.0 * Next(ref state))
                                * (Next(ref state) < 0.5 ? -1 : 1);
                            break;
                        case 2: // near but never exactly at the Z=-Z0 pole
                            re = -reference * (1.0 + Signed(ref state) * 1e-8);
                            im = reference * Math.Pow(10, -3.0 - 9.0 * Next(ref state))
                                * (Next(ref state) < 0.5 ? -1 : 1);
                            break;
                        case 3: // independently distributed wide dynamic range
                            re = Decade(ref state) * (Next(ref state) < 0.5 ? -1 : 1);
                            im = Decade(ref state) * (Next(ref state) < 0.5 ? -1 : 1);
                            break;
                        default:
                            re = reference * Signed(ref state) * 5.0;
                            im = 0;
                            break;
                    }
                    OnePortReflection s = TouchstoneOnePort.FromImpedance(Z(re, im), reference);
                    writer.Write(Number(re)); writer.Write(',');
                    writer.Write(Number(im)); writer.Write(',');
                    writer.Write(Number(reference)); writer.Write(',');
                    writer.Write(Number(s.Real)); writer.Write(',');
                    writer.WriteLine(Number(s.Imaginary));
                }
            }
            Console.WriteLine("Wrote two S1P files and {0} deterministic S11 vectors; no existing file was overwritten.", count);
            return 0;
        }
        catch (IOException ex) { Console.Error.WriteLine("Cannot create probe output: " + ex.Message); return 1; }
        catch (UnauthorizedAccessException ex) { Console.Error.WriteLine("Cannot create probe output: " + ex.Message); return 1; }
    }
}
