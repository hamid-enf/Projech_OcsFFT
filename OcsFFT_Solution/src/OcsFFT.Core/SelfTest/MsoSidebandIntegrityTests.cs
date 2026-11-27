// Synthetic full-rate tones only. A passing result does not establish analog
// bandwidth, ADC accuracy, physical sampling rate, or captured signal origin.
using System;
using Enf.OcsFFT.Core.Signals;

namespace Enf.OcsFFT.Core
{
    internal static class MsoSidebandIntegrityTests
    {
        private static double[] Signal(int n, double fs, params double[] tones)
        {
            var data = new double[n];
            for (int i = 0; i < n; i++)
                for (int j = 0; j < tones.Length; j += 2)
                    data[i] += tones[j + 1] * Math.Sin(2.0 * Math.PI * tones[j] * i / fs + 0.17 * j);
            return data;
        }

        // Independent full-record projection on the original input grid.
        private static double Amplitude(double[] x, double fs, double hz)
        {
            double re = 0.0, im = 0.0, weight = 0.0;
            for (int i = 0; i < x.Length; i++)
            {
                double w = 0.5 * (1.0 - Math.Cos(2.0 * Math.PI * i / (x.Length - 1)));
                double a = 2.0 * Math.PI * hz * i / fs;
                re += w * x[i] * Math.Cos(a); im -= w * x[i] * Math.Sin(a); weight += w;
            }
            return 2.0 * Math.Sqrt(re * re + im * im) / weight;
        }

        public static void Run()
        {
            SelfTestHost.Section("Synthetic full-rate MSO sideband integrity");
            const int n = 65536; const double fs = 200000.0, fc = 3500.0;
            var mixed = Signal(n, fs, fc, 1.0, fc - 600, 0.3, fc + 600, 0.3,
                25000 + fc - 1200, 2.0, 25000 + fc + 1200, 2.0);
            var before = (double[])mixed.Clone();
            double actual = Math.Min(Amplitude(mixed, fs, fc - 600), Amplitude(mixed, fs, fc + 600));
            double phantom = Math.Max(Amplitude(mixed, fs, fc - 1200), Amplitude(mixed, fs, fc + 1200));
            SelfTestHost.Check(actual > 0.29 && phantom < 0.01,
                "MSO sideband: independent full-rate projection sees real tones, not the folded pair");
            double fm;
            double score = MsoSignalPeeler.ScanSymmetricSidebandPeakHz(mixed, fs, fc, 300, 1500, out fm);
            SelfTestHost.Check(score > 0.0 && Math.Abs(fm - 600.0) < 5.0,
                "MSO sideband: out-of-band tones do not create a 1200 Hz AM peak", "fm=" + fm);
            bool same = mixed.Length == before.Length;
            for (int i = 0; same && i < mixed.Length; i++) same = mixed[i] == before[i];
            SelfTestHost.Check(same, "MSO sideband: scanner does not modify the supplied input");
            var outOfBand = Signal(n, fs, fc, 1.0, fs / 15.0 + fc - 1200, 1.0);
            double guard = MsoSignalPeeler.DetectInterfererSafeAmBw(outOfBand, fs, fc, 1500);
            SelfTestHost.Check(Math.Abs(guard - 2100) < 20,
                "MSO sideband: an out-of-band tone does not invent a one-sided interferer", "bw=" + guard);
            var inBand = Signal(n, fs, fc, 1.0, fc - 1100, 0.8);
            guard = MsoSignalPeeler.DetectInterfererSafeAmBw(inBand, fs, fc, 1500);
            SelfTestHost.Check(guard > 500 && guard < 720,
                "MSO sideband: a real synthetic one-sided interferer still narrows the guard", "bw=" + guard);
            var close = Signal(262144, fs, fc, 1, fc - 3, .3, fc + 3, .3,
                12500 - (fc - 5), 1, 12500 - (fc + 5), 1);
            score = MsoSignalPeeler.ScanSymmetricSidebandPeakHz(close, fs, fc, 1, 6, out fm);
            SelfTestHost.Check(score > 0 && Math.Abs(fm - 3) < 1,
                "MSO sideband: the long record resolves a close synthetic pair below Welch resolution", "fm=" + fm);
            var closeInterferer = Signal(524288, 5000000, 100000, 1, 99900, .8);
            guard = MsoSignalPeeler.DetectInterfererSafeAmBw(closeInterferer, 5000000, 100000, 1000);
            SelfTestHost.Check(guard > 35 && guard < 80,
                "MSO sideband: the long record retains a near one-sided interferer", "bw=" + guard);
        }
    }
}
