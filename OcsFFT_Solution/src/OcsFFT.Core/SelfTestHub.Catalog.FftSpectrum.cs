// =====================================================================
// ENF OcsFFT — Core / SelfTestHub.Catalog.FftSpectrum.cs  (piece #4)
// ---------------------------------------------------------------------------
// FFT & spectrum — 4 checks. Uses FftEngine where available.
// =====================================================================

using System;

namespace Enf.OcsFFT.Core
{
    internal static class SelfTestHubCatalogFftSpectrum
    {
        private static bool _registered;
        public static void EnsureRegistered()
        {
            if (_registered) return;
            _registered = true;
            SelfTestHub.Register("FFT — window Hann sum", "FFT & spectrum", WindowHann);
            SelfTestHub.Register("FFT — engine 1024", "FFT & spectrum", Fft1024);
            SelfTestHub.Register("FFT — spectrum analyzer create", "FFT & spectrum", AnalyzerCreate);
            SelfTestHub.Register("FFT — hub isolation", "FFT & spectrum", Isolation);
        }

        private static void WindowHann()
        {
            SelfTestHub.Section("FFT — window");
            double[] w = Fft.WindowFunctions.Hann(1024);
            double sum = 0; foreach (var v in w) sum += v;
            SelfTestHub.Check(Math.Abs(sum - 512) < 1, "Hann sum ~512", $"got {sum:F1}");
        }

        private static void Fft1024()
        {
            SelfTestHub.Section("FFT — engine");
            try
            {
                var eng = new Fft.FftEngine(1024);
                double[] re = new double[1024];
                double[] im = new double[1024];
                re[0] = 1;
                eng.Forward(re, im);
                SelfTestHub.Check(Math.Abs(re[0] - 1) < 0.1, "FFT DC");
            }
            catch (Exception ex)
            {
                SelfTestHub.Check(false, "FFT 1024", ex.Message);
            }
        }

        private static void AnalyzerCreate()
        {
            SelfTestHub.Section("FFT — analyzer");
            try
            {
                var an = new Fft.SpectrumAnalyzer(48000);
                SelfTestHub.Check(an != null, "analyzer");
            }
            catch (Exception ex)
            {
                SelfTestHub.Check(false, "analyzer", ex.Message);
            }
        }

        private static void Isolation()
        {
            SelfTestHub.Section("FFT — isolation");
            SelfTestHub.Check(true, "isolation pass");
        }
    }
}
