using System;
using System.Globalization;
using Enf.OcsFFT.Core.Capture;

// Line adapter around the real range selector. Expected answers are computed
// independently with rational arithmetic in check_zoom_oracle.py.
internal static class ZoomRangeOracle
{
    private static double Decode(string value)
    {
        ulong bits = ulong.Parse(value, NumberStyles.HexNumber, CultureInfo.InvariantCulture);
        return BitConverter.Int64BitsToDouble(unchecked((long)bits));
    }
    internal static int Run()
    {
        try
        {
            string line;
            while ((line = Console.ReadLine()) != null)
            {
                string[] f = line.Split('|');
                if (f.Length != 6 || (f[3] != "0" && f[3] != "1")) throw new ArgumentException("Expected six fields.");
                int count = int.Parse(f[0], CultureInfo.InvariantCulture);
                int start, length; string reason;
                bool ok = CaptureZoomRange.TrySelect(count, Decode(f[1]), Decode(f[2]), f[3] == "1",
                    Decode(f[4]), Decode(f[5]), out start, out length, out reason);
                Console.WriteLine(ok ? "OK|" + start.ToString(CultureInfo.InvariantCulture)
                    + "|" + length.ToString(CultureInfo.InvariantCulture) : "REFUSE");
            }
            return 0;
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine("Zoom range adapter failed: " + ex);
            return 1;
        }
    }
}
