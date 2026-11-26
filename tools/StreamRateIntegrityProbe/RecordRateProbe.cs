// Exercises the real extracted Scope rate method and real DeepRecordStream.
// No WPF, device, host decimator or physical throughput is exercised.
using System;
using System.IO;
using System.Text;
using Enf.OcsFFT.Core.Storage;

internal static class RecordRateProbe
{
    // The runner inserts the product method verbatim at this marker.
    // PRODUCT_METHOD

    private static int failures;
    private static void Check(bool condition, string name)
    {
        Console.WriteLine((condition ? "PASS " : "FAIL ") + name);
        if (!condition) failures++;
    }
    private static bool Refused(double rate, int decimation)
    {
        try { DeepRecordIngressRate(rate, decimation); return false; }
        catch (ArgumentOutOfRangeException) { return true; }
    }
    private static int Main()
    {
        Check(DeepRecordIngressRate(3000000, 1) == 3000000, "unchanged high-rate ingress grid");
        Check(DeepRecordIngressRate(925, 4) == 3700, "pre-decimation rate, not display rate");
        Check(DeepRecordIngressRate(1, 3700) == 3700, "low-rate decimation");
        Check(Refused(0, 1) && Refused(-1, 1) && Refused(double.NaN, 1)
            && Refused(double.PositiveInfinity, 1) && Refused(1, 0)
            && Refused(double.MaxValue, 2), "invalid or overflowing rate refused");
        string path = Path.Combine(Path.GetTempPath(), "enf-ingress-rate-" + Guid.NewGuid().ToString("N") + ".enfdeep");
        try
        {
            double rate = DeepRecordIngressRate(925, 4);
            var rec = new DeepRecordStream(path, 1, rate, 1024, true, true);
            bool appended = rec.Append(0, 0, new double[] { 1, 2, 3, 4 }, 4);
            bool closed = rec.Close();
            byte[] bytes = File.ReadAllBytes(path);
            string header = Encoding.ASCII.GetString(bytes, 0, DeepRecordStream.HeaderBytes);
            long read = DeepRecordStream.ReadApproximateChunks(path, null);
            Check(appended && closed && read == 4 && header.Contains("\nrate 3700\n")
                && Math.Abs(rec.RecordedSeconds - 4.0 / 3700.0) < 1e-12,
                "real ENFDEEP2 header, readback and duration use ingress rate");
            rec.Dispose();
        }
        finally { if (File.Exists(path)) File.Delete(path); }
        Console.WriteLine("RESULT " + (5 - failures) + "/5");
        return failures == 0 ? 0 : 1;
    }
}
