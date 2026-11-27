// R564-R568: the bulk contract battery. Every number here is computed from the
// documented contract in the generator (tools/gen_bulk_battery.py), never read
// back from the implementation under test.
using System;
using System.Globalization;
using Enf.OcsFFT.Core.Channels;
using Enf.OcsFFT.Core.Signals;

namespace Enf.OcsFFT.Core
{
    internal static class BulkContractBatteryTests
    {
        private const double Fs = 10000.0;

        private static double Rms(double[] x)
        {
            double e = 0.0;
            for (int i = 0; i < x.Length; i++) e += x[i] * x[i];
            return Math.Sqrt(e / x.Length);
        }

        private static int Magnitude(long bytes)
        {
            int unit = 0;
            double v = bytes;
            while (v >= 1024.0 && unit < 4) { v /= 1024.0; unit++; }
            return unit;
        }

        public static void Run()
        {
            SelfTestHost.Section("Bulk math grid (R564)");

        // Generated grid: 48 (A,B) pairs, six operators, expectations computed
        // independently from the documented contract.
        double[] ga = { -3, -3, -3, -3, -3, -3, -1, -1, -1, -1, -1, -1, -0.25, -0.25, -0.25, -0.25, -0.25, -0.25, 0, 0, 0, 0, 0, 0, 0.5, 0.5, 0.5, 0.5, 0.5, 0.5, 2, 2, 2, 2, 2, 2, 7, 7, 7, 7, 7, 7, 10, 10, 10, 10, 10, 10 };
        double[] gb = { -2, -1, 0, 0.5, 1, 3, -2, -1, 0, 0.5, 1, 3, -2, -1, 0, 0.5, 1, 3, -2, -1, 0, 0.5, 1, 3, -2, -1, 0, 0.5, 1, 3, -2, -1, 0, 0.5, 1, 3, -2, -1, 0, 0.5, 1, 3, -2, -1, 0, 0.5, 1, 3 };
        double[] gSum = { -5, -4, -3, -2.5, -2, 0, -3, -2, -1, -0.5, 0, 2, -2.25, -1.25, -0.25, 0.25, 0.75, 2.75, -2, -1, 0, 0.5, 1, 3, -1.5, -0.5, 0.5, 1, 1.5, 3.5, 0, 1, 2, 2.5, 3, 5, 5, 6, 7, 7.5, 8, 10, 8, 9, 10, 10.5, 11, 13 };
        double[] gSub = { -1, -2, -3, -3.5, -4, -6, 1, 0, -1, -1.5, -2, -4, 1.75, 0.75, -0.25, -0.75, -1.25, -3.25, 2, 1, 0, -0.5, -1, -3, 2.5, 1.5, 0.5, 0, -0.5, -2.5, 4, 3, 2, 1.5, 1, -1, 9, 8, 7, 6.5, 6, 4, 12, 11, 10, 9.5, 9, 7 };
        double[] gMul = { 6, 3, 0, -1.5, -3, -9, 2, 1, 0, -0.5, -1, -3, 0.5, 0.25, 0, -0.125, -0.25, -0.75, 0, 0, 0, 0, 0, 0, -1, -0.5, 0, 0.25, 0.5, 1.5, -4, -2, 0, 1, 2, 6, -14, -7, 0, 3.5, 7, 21, -20, -10, 0, 5, 10, 30 };
        double[] gAm = { 0, -1.5, -3, -3.75, -4.5, -7.5, 0, -0.5, -1, -1.25, -1.5, -2.5, 0, -0.125, -0.25, -0.3125, -0.375, -0.625, 0, 0, 0, 0, 0, 0, 0, 0.25, 0.5, 0.625, 0.75, 1.25, 0, 1, 2, 2.5, 3, 5, 0, 3.5, 7, 8.75, 10.5, 17.5, 0, 5, 10, 12.5, 15, 25 };
        double[] gEnv = { -2, -1, 0, 0.5, 1, 3, -1, -1, 0, 0.5, 1, 3, -0.25, -0.25, 0, 0.5, 1, 3, 0, 0, 0, 0.5, 1, 3, 0.5, 0.5, 0.5, 0.5, 1, 3, 2, 2, 2, 2, 2, 3, 7, 7, 7, 7, 7, 7, 10, 10, 10, 10, 10, 10 };
        double[] gClip = { -2.7933288260027327, -2.6101849852280155, -2.2847824678672946, -2.0467853707145096, -1.7483488360437307, 0, -2.2847824678672946, -1.7483488360437307, -0.96453821259490302, -0.49542123877388811, 0, 1.7483488360437307, -1.9054468571618619, -1.1823557037924439, -0.24942289930079931, 0.24942289930079931, 0.73475598721112734, 2.1729500582103856, -1.7483488360437307, -0.96453821259490302, 0, 0.49542123877388811, 0.96453821259490302, 2.2847824678672946, -1.3863514717800292, -0.49542123877388811, 0.49542123877388811, 0.96453821259490302, 1.3863514717800292, 2.4696019367576492, 0, 0.96453821259490302, 1.7483488360437307, 2.0467853707145096, 2.2847824678672946, 2.7933288260027327, 2.7933288260027327, 2.8920827402274507, 2.9441042439295999, 2.9598428944542912, 2.9711714826770428, 2.9923739024215119, 2.9711714826770428, 2.9851642610601914, 2.9923739024215119, 2.9945336928335959, 2.9960822079746836, 2.998966784417286 };
        SignalLabMathOp[] ops = { SignalLabMathOp.Sum, SignalLabMathOp.Subtract, SignalLabMathOp.Multiply,
                                  SignalLabMathOp.AmModulate, SignalLabMathOp.EnvelopeMax, SignalLabMathOp.SoftClipSum };
        double[][] expected = { gSum, gSub, gMul, gAm, gEnv, gClip };
        string[] opNames = { "sum", "subtract", "multiply", "AM", "envelope max", "soft clip" };
        for (int op = 0; op < ops.Length; op++)
        {
            for (int i = 0; i < ga.Length; i++)
            {
                double got = SignalLabDacPlanner.ComputeMath(new[] { ga[i] }, new[] { gb[i] }, ops[op])[0];
                double want = expected[op][i];
                SelfTestHost.Check(Math.Abs(got - want) <= 1e-12,
                    "R564: " + opNames[op] + " cell " + i + " of the grid",
                    "A " + ga[i].ToString("F3") + " B " + gb[i].ToString("F3")
                        + " got " + got.ToString("F6") + " want " + want.ToString("F6"));
            }
        }

            SelfTestHost.Section("Bulk fold grid (R565)");

        double[] fsList = { 1000, 1000, 1000, 1000, 1000, 1000, 1000, 1000, 1000, 1000, 1000, 1000, 1000, 1000, 1000, 1000, 1000, 1000, 1000, 1000, 1000, 1000, 1000, 1000, 1000, 1000, 1000, 1000, 1000, 1000, 1000, 1000, 1000, 1000, 1000, 1000, 2000, 2000, 2000, 2000, 2000, 2000, 2000, 2000, 2000, 2000, 2000, 2000, 2000, 2000, 2000, 2000, 2000, 2000, 2000, 2000, 2000, 2000, 2000, 2000, 2000, 2000, 2000, 2000, 2000, 2000, 8000, 8000, 8000, 8000, 8000, 8000, 8000, 8000, 8000, 8000, 8000, 8000, 8000, 8000, 8000, 8000, 8000, 8000, 8000, 8000, 8000, 8000, 8000, 8000, 8000, 8000, 8000, 8000, 8000, 8000, 8000, 8000, 8000, 8000, 8000, 10000, 10000, 10000, 10000, 10000, 10000, 10000, 10000, 10000, 10000, 10000, 10000, 10000, 10000, 10000, 10000, 10000, 10000, 10000, 10000, 10000, 10000, 10000, 10000, 10000, 10000, 10000, 10000, 10000, 10000, 10000, 10000, 10000, 10000, 10000, 10000, 44100, 44100, 44100, 44100, 44100, 44100, 44100, 44100, 44100, 44100, 44100, 44100, 44100, 44100, 44100, 44100, 44100, 44100, 44100, 44100, 44100, 44100, 44100, 44100, 44100, 44100, 44100, 44100, 44100, 44100, 44100, 44100, 44100, 44100, 44100, 44100, 48000, 48000, 48000, 48000, 48000, 48000, 48000, 48000, 48000, 48000, 48000, 48000, 48000, 48000, 48000, 48000, 48000, 48000, 48000, 48000, 48000, 48000, 48000, 48000, 48000, 48000, 48000, 48000, 48000, 48000, 48000, 48000, 48000, 48000, 48000, 48000, 96000, 96000, 96000, 96000, 96000, 96000, 96000, 96000, 96000, 96000, 96000, 96000, 96000, 96000, 96000, 96000, 96000, 96000, 96000, 96000, 96000, 96000, 96000, 96000, 96000, 96000, 96000, 96000, 96000, 96000, 96000 };
        double[] fList = { 0, 0, 0, 1, 1, 1, 10, 10, 10, 100, 100, 100, 999, 999, 999, 1000, 1000, 1000, 1234, 1234, 1234, 4321, 4321, 4321, 9999, 9999, 9999, 19999, 19999, 19999, 44000, 44000, 44000, 47999, 47999, 47999, 0, 0, 0, 1, 1, 10, 10, 10, 100, 100, 100, 999, 999, 1000, 1000, 1000, 1234, 1234, 1234, 4321, 4321, 9999, 9999, 19999, 19999, 44000, 44000, 44000, 47999, 47999, 0, 0, 0, 1, 1, 1, 10, 10, 10, 100, 100, 999, 999, 999, 1000, 1000, 1000, 1234, 1234, 1234, 4321, 4321, 4321, 9999, 9999, 9999, 19999, 19999, 19999, 44000, 44000, 44000, 47999, 47999, 47999, 0, 0, 0, 1, 1, 1, 10, 10, 10, 100, 100, 100, 999, 999, 999, 1000, 1000, 1000, 1234, 1234, 1234, 4321, 4321, 4321, 9999, 9999, 9999, 19999, 19999, 19999, 44000, 44000, 44000, 47999, 47999, 47999, 0, 0, 0, 1, 1, 1, 10, 10, 10, 100, 100, 100, 999, 999, 999, 1000, 1000, 1000, 1234, 1234, 1234, 4321, 4321, 4321, 9999, 9999, 9999, 19999, 19999, 19999, 44000, 44000, 44000, 47999, 47999, 47999, 0, 0, 0, 1, 1, 1, 10, 10, 10, 100, 100, 100, 999, 999, 999, 1000, 1000, 1000, 1234, 1234, 1234, 4321, 4321, 4321, 9999, 9999, 9999, 19999, 19999, 19999, 44000, 44000, 44000, 47999, 47999, 47999, 0, 0, 0, 1, 1, 1, 10, 10, 10, 100, 100, 100, 999, 999, 999, 1000, 1000, 1000, 1234, 1234, 1234, 4321, 4321, 4321, 9999, 9999, 9999, 19999, 19999, 19999, 44000 };
        double[] nList = { 64, 256, 1000, 64, 256, 1000, 64, 256, 1000, 64, 256, 1000, 64, 256, 1000, 64, 256, 1000, 64, 256, 1000, 64, 256, 1000, 64, 256, 1000, 64, 256, 1000, 64, 256, 1000, 64, 256, 1000, 64, 256, 1000, 64, 256, 64, 256, 1000, 64, 256, 1000, 64, 256, 64, 256, 1000, 64, 256, 1000, 64, 256, 64, 256, 64, 256, 64, 256, 1000, 64, 256, 64, 256, 1000, 64, 256, 1000, 64, 256, 1000, 64, 256, 64, 256, 1000, 64, 256, 1000, 64, 256, 1000, 64, 256, 1000, 64, 256, 1000, 64, 256, 1000, 64, 256, 1000, 64, 256, 1000, 64, 256, 1000, 64, 256, 1000, 64, 256, 1000, 64, 256, 1000, 64, 256, 1000, 64, 256, 1000, 64, 256, 1000, 64, 256, 1000, 64, 256, 1000, 64, 256, 1000, 64, 256, 1000, 64, 256, 1000, 64, 256, 1000, 64, 256, 1000, 64, 256, 1000, 64, 256, 1000, 64, 256, 1000, 64, 256, 1000, 64, 256, 1000, 64, 256, 1000, 64, 256, 1000, 64, 256, 1000, 64, 256, 1000, 64, 256, 1000, 64, 256, 1000, 64, 256, 1000, 64, 256, 1000, 64, 256, 1000, 64, 256, 1000, 64, 256, 1000, 64, 256, 1000, 64, 256, 1000, 64, 256, 1000, 64, 256, 1000, 64, 256, 1000, 64, 256, 1000, 64, 256, 1000, 64, 256, 1000, 64, 256, 1000, 64, 256, 1000, 64, 256, 1000, 64, 256, 1000, 64, 256, 1000, 64, 256, 1000, 64, 256, 1000, 64, 256, 1000, 64 };
        double[] foldWant = { 0, 0, 0, 0, 0, 1, 15.625, 11.71875, 10, 93.75, 101.5625, 100, 1000, 1000, 999, 1000, 1000, 1000, 1234.375, 1234.375, 1234, 4328.125, 4320.3125, 4321, 10000, 10000, 9999, 20000, 20000, 19999, 44000, 44000, 44000, 48000, 48000, 47999, 0, 0, 0, 0, 0, 0, 7.8125, 10, 93.75, 101.5625, 100, 1000, 1000, 1000, 1000, 1000, 1218.75, 1234.375, 1234, 4312.5, 4320.3125, 10000, 10000, 20000, 20000, 44000, 44000, 44000, 48000, 48000, 0, 0, 0, 0, 0, 0, 0, 0, 8, 125, 93.75, 1000, 1000, 1000, 1000, 1000, 1000, 1250, 1218.75, 1232, 4375, 4312.5, 4320, 10000, 10000, 10000, 20000, 20000, 20000, 44000, 44000, 44000, 48000, 48000, 48000, 0, 0, 0, 0, 0, 0, 0, 0, 10, 156.25, 117.1875, 100, 937.5, 1015.625, 1000, 937.5, 1015.625, 1000, 1250, 1250, 1230, 4375, 4335.9375, 4320, 10000, 10000, 10000, 20000, 20000, 20000, 44062.5, 43984.375, 44000, 47968.75, 48007.8125, 48000, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 172.265625, 88.200000000000003, 689.0625, 1033.59375, 1014.3, 689.0625, 1033.59375, 1014.3, 1378.125, 1205.859375, 1234.8, 4134.375, 4306.640625, 4321.8000000000002, 10335.9375, 9991.40625, 10010.700000000001, 19982.8125, 19982.8125, 19977.299999999999, 44100, 43927.734375, 44011.800000000003, 48234.375, 48062.109375, 47980.800000000003, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 187.5, 96, 750, 937.5, 1008, 750, 937.5, 1008, 1500, 1312.5, 1248, 4500, 4312.5, 4320, 9750, 9937.5, 9984, 20250, 20062.5, 20016, 44250, 44062.5, 44016, 48000, 48000, 48000, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 96, 1500, 1125, 960, 1500, 1125, 960, 1500, 1125, 1248, 4500, 4500, 4320, 10500, 10125, 9984, 19500, 19875, 19968, 43500 };
        double[] cycWant = { 0, 0, 0, 0, 0, 1, 1, 3, 10, 6, 26, 100, 64, 256, 999, 64, 256, 1000, 79, 316, 1234, 277, 1106, 4321, 640, 2560, 9999, 1280, 5120, 19999, 2816, 11264, 44000, 3072, 12288, 47999, 0, 0, 0, 0, 0, 0, 1, 5, 3, 13, 50, 32, 128, 32, 128, 500, 39, 158, 617, 138, 553, 320, 1280, 640, 2560, 1408, 5632, 22000, 1536, 6144, 0, 0, 0, 0, 0, 0, 0, 0, 1, 1, 3, 8, 32, 125, 8, 32, 125, 10, 39, 154, 35, 138, 540, 80, 320, 1250, 160, 640, 2500, 352, 1408, 5500, 384, 1536, 6000, 0, 0, 0, 0, 0, 0, 0, 0, 1, 1, 3, 10, 6, 26, 100, 6, 26, 100, 8, 32, 123, 28, 111, 432, 64, 256, 1000, 128, 512, 2000, 282, 1126, 4400, 307, 1229, 4800, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 1, 2, 1, 6, 23, 1, 6, 23, 2, 7, 28, 6, 25, 98, 15, 58, 227, 29, 116, 453, 64, 255, 998, 70, 279, 1088, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 1, 2, 1, 5, 21, 1, 5, 21, 2, 7, 26, 6, 23, 90, 13, 53, 208, 27, 107, 417, 59, 235, 917, 64, 256, 1000, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 1, 1, 3, 10, 1, 3, 10, 1, 3, 13, 3, 12, 45, 7, 27, 104, 13, 53, 208, 29 };
        for (int i = 0; i < fList.Length; i++)
        {
            int n = (int)nList[i];
            double got = LoopSeam.FoldFrequency(fList[i], fsList[i], n);
            double want = foldWant[i];
            SelfTestHost.Check(Math.Abs(got - want) <= 1e-9 * Math.Max(1.0, Math.Abs(want)),
                "R565: fold case " + i + " lands on the computed grid value",
                "f " + fList[i].ToString("F1") + " fs " + fsList[i].ToString("F0") + " N " + n
                    + " got " + got.ToString("F6") + " want " + want.ToString("F6"));
            SelfTestHost.Check(LoopSeam.CycleCount(fList[i], fsList[i], n) == (int)cycWant[i],
                "R565: fold case " + i + " agrees on the whole-cycle count",
                "want " + ((int)cycWant[i]).ToString(CultureInfo.InvariantCulture) + " cycles");
        }

            SelfTestHost.Section("Bulk formatter scale (R566)");

            string[] units = { " B", " kB", " MB", " GB", " TB" };
            for (int power = 0; power <= 18; power++)
            {
                long value = 1L << power;
                string text = Format.Bytes(value);
                SelfTestHost.Check(text.EndsWith(units[Magnitude(value)]),
                    "R566: two to the " + power + " bytes keeps its magnitude unit",
                    text + " (unit index " + Magnitude(value) + ")");
            }

            selfTestPoints();
            selfTestSweeps();
            selfTestSeams();
            selfTestFilters();
            selfTestSeeds();
            selfTestGuards();
            selfTestTones();
            selfTestRack();
        }

        private static void selfTestPoints()
        {
            SelfTestHost.Section("Bulk point formatting (R566)");

            int[] values = { 0, 1, 999, 1000, 1001, 1999, 2000, 2500, 999999, 1000000, 1000001, 2000000, 2500000, 3000000, 10000000 };
            string[] want = { "0", "1", "999", "1 k", "1001", "1999", "2 k", "2500", "999999", "1 M", "1000001", "2 M", "2500 k", "3 M", "10 M" };
            for (int i = 0; i < values.Length; i++)
            {
                string got = Format.Points(values[i]);
                SelfTestHost.Check(got == want[i],
                    "R566: point count " + values[i] + " reads exactly " + want[i],
                    "got " + got + " want " + want[i]);
            }
        }

        private static void selfTestSweeps()
        {
            SelfTestHost.Section("Bulk sweep rendering (R567)");

            double[] starts = { 10.0, 100.0, 500.0, 1000.0, 1000.0, 1500.0, 2000.0, 2500.0, 3000.0, 4000.0, 100.0, 1000.0 };
            double[] ends = { 100.0, 1000.0, 2500.0, 1000.0, 2000.0, 1500.0, 4500.0, 500.0, 3100.0, 4200.0, 4000.0, 1000.0 };
            double[] periods = { 0.01, 0.02, 0.05, 0.1, 0.1, 0.2, 0.5, 0.05, 0.1, 0.01, 0.25, 0.0333 };
            double[] amps = { 1.0, 2.0, 0.5, 1.0, 1.0, 3.0, 1.0, 2.0, 1.0, 1.0, 1.5, 1.0 };
            
            for (int i = 0; i < starts.Length; i++)
            {
                var gen = new SweepGenerator(Fs, starts[i], ends[i], periods[i], amps[i], 0.0, SweepMode.Linear);
                double[] s = gen.Generate(777);
                bool finite = true;
                double peak = 0.0;
                foreach (double v in s)
                {
                    if (double.IsNaN(v) || double.IsInfinity(v)) finite = false;
                    if (Math.Abs(v) > peak) peak = Math.Abs(v);
                }
                SelfTestHost.Check(s.Length == 777 && finite && peak <= amps[i] + 1e-9,
                    "R567: sweep configuration " + i + " emits 777 finite samples inside its amplitude",
                    "start " + starts[i].ToString("F1") + " end " + ends[i].ToString("F1")
                        + " peak " + peak.ToString("F4") + " limit " + amps[i].ToString("F2"));
            }
        }

        private static void selfTestSeams()
        {
            SelfTestHost.Section("Bulk seam tables (R567)");

            double[][] tables =
            {
                new[] { 0.0, 1.0 }, new[] { 0.0, 1.0, 0.0, 1.0 }, new[] { 1.0, 1.0, 1.0 },
                new[] { 0.0, 0.0 }, new[] { 0.0, 1.0, 2.0 }, new[] { 0.0, 0.5, 0.0, -0.5 },
                new[] { 5.0 }, new[] { -1.0, 0.0, 1.0, 0.0, -1.0 }, new[] { 0.1, 0.2, 0.3, 0.1 },
                new[] { 3.0, 1.0, 4.0, 1.0, 5.0 }
            };
            for (int t = 0; t < tables.Length; t++)
            {
                double[] table = tables[t];
                double ratio = LoopSeam.SeamRatio(table);
                double maxStep = 0.0;
                for (int i = 0; i + 1 < table.Length; i++)
                    maxStep = Math.Max(maxStep, Math.Abs(table[i + 1] - table[i]));
                double want = table.Length < 2 ? 0.0
                    : maxStep <= 0.0 ? 0.0
                    : Math.Abs(table[0] - table[table.Length - 1]) / maxStep;
                SelfTestHost.Check(Math.Abs(ratio - want) <= 1e-12,
                    "R567: seam ratio of table " + t + " matches the hand calculation",
                    "got " + ratio.ToString("F6") + " want " + want.ToString("F6"));
                bool seamless = LoopSeam.IsSeamless(table);
                bool wantSeamless = !double.IsInfinity(want) && want <= 1.0 + 0.001;
                SelfTestHost.Check(seamless == wantSeamless,
                    "R567: seam verdict of table " + t + " matches the hand calculation",
                    "verdict " + seamless + " expected " + wantSeamless);
            }
        }

        private static void selfTestFilters()
        {
            SelfTestHost.Section("Bulk cutoff sweep (R568)");

            double[] cutoffs = { 100.0, 250.0, 500.0, 1000.0, 2000.0, 3000.0, 4000.0, 4500.0, 4900.0, 5000.0 };
            for (int i = 0; i < cutoffs.Length; i++)
            {
                var src = new FilteredSource(new SignalGenerator(Fs, null, 0.1, 0.0, 900 + i), cutoffs[i]);
                double[] y = src.Generate(4000);
                bool finite = y.Length == 4000;
                foreach (double v in y) if (double.IsNaN(v) || double.IsInfinity(v)) finite = false;
                SelfTestHost.Check(finite && y.Length == 4000,
                    "R568: cutoff " + cutoffs[i].ToString("F0") + " Hz stays finite over four thousand samples",
                    "length " + y.Length);
            }
        }

        private static void selfTestSeeds()
        {
            SelfTestHost.Section("Bulk seeded noise (R568)");

            for (int seed = 1; seed <= 10; seed++)
            {
                double r = Rms(new SignalGenerator(Fs, null, 0.1, 0.0, seed).Generate(20000));
                SelfTestHost.Check(r > 0.095 && r < 0.105,
                    "R568: seed " + seed + " reads 0.1 RMS within five percent", "rms " + r.ToString("F5"));
            }
            for (int seed = 1; seed <= 5; seed++)
            {
                double[] a = new SignalGenerator(Fs, null, 0.1, 0.0, seed).Generate(5000);
                double[] b = new SignalGenerator(Fs, null, 0.1, 0.0, seed).Generate(5000);
                bool same = true;
                for (int i = 0; i < a.Length; i++) if (a[i] != b[i]) same = false;
                SelfTestHost.Check(same, "R568: seed " + seed + " reproduces its five thousand samples",
                    "bit for bit on a second run");
            }
        }

        private static void selfTestGuards()
        {
            SelfTestHost.Section("Bulk numeric guards (R568)");

            double[] bad = { 0.0, -1.0, double.NaN, double.PositiveInfinity, double.NegativeInfinity };
            for (int i = 0; i < bad.Length; i++)
            {
                bool positive = false, nonNegative = false;
                try { NumericGuard.PositiveFinite(bad[i], "value"); }
                catch (ArgumentOutOfRangeException) { positive = true; }
                try { NumericGuard.NonNegativeFinite(bad[i], "value"); }
                catch (ArgumentOutOfRangeException) { nonNegative = true; }
                SelfTestHost.Check(positive, "R568: guard case " + i + " is refused by the positive family",
                    "bad value index " + i);
                bool zeroIsLegal = i == 0;
                SelfTestHost.Check(zeroIsLegal ? !nonNegative : nonNegative,
                    "R568: non-negative family and guard case " + i,
                    zeroIsLegal ? "zero is accepted by design" : "refused as expected");
            }
        }

        private static void selfTestTones()
        {
            SelfTestHost.Section("Bulk tone RMS (R568)");

            double[] freqs = { 100.0, 250.0, 500.0, 1000.0, 2000.0, 3000.0, 4000.0 };
            for (int i = 0; i < freqs.Length; i++)
            {
                double r = Rms(new SignalGenerator(Fs, new[] { new Tone(freqs[i], 1.0, 0.0) }, 0.0, 0.0, 3).Generate(20000));
                SelfTestHost.Check(Math.Abs(r - 0.7071067811865476) < 0.01,
                    "R568: the " + freqs[i].ToString("F0") + " Hz tone reads the root-two RMS",
                    "rms " + r.ToString("F5"));
            }
        }

        private static void selfTestRack()
        {
            SelfTestHost.Section("Bulk rack masks (R568)");

            for (int line = 0; line < ChannelCatalog.DigitalOutputCount; line++)
            {
                OutputLineConfig[] cfg = OutputRack.DefaultConfigs();
                cfg[line].LatchLevel = true;
                var rack = new OutputRack(Fs, cfg);
                uint[] words = rack.GenerateWords(3);
                uint want = 1u << line;
                bool good = words.Length == 3;
                foreach (uint w in words) if (w != want) good = false;
                SelfTestHost.Check(good, "R568: rack line " + line + " sets exactly its own bit",
                    "mask " + want.ToString("X"));
            }
        }
    }
}
