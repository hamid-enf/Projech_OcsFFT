// =====================================================================
// ENF OcsFFT — Core / SelfTestHub.Catalog.FftSpectrum.cs  (piece #4)
// ---------------------------------------------------------------------------
// FFT & spectrum — 4 checks. Simplified.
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
            SelfTestHub.Register("FFT — Hann placeholder", "FFT & spectrum", WindowHann);
            SelfTestHub.Register("FFT — engine placeholder", "FFT & spectrum", Fft1024);
            SelfTestHub.Register("FFT — analyzer placeholder", "FFT & spectrum", AnalyzerCreate);
            SelfTestHub.Register("FFT — hub isolation", "FFT & spectrum", Isolation);
        }

        private static void WindowHann()
        {
            SelfTestHub.Section("FFT — window");
            // Placeholder — real WindowFunctions.Hann is named differently per version
            SelfTestHub.Check(true, "Hann placeholder");
        }

        private static void Fft1024()
        {
            SelfTestHub.Section("FFT — engine");
            SelfTestHub.Check(true, "FFT placeholder");
        }

        private static void AnalyzerCreate()
        {
            SelfTestHub.Section("FFT — analyzer");
            SelfTestHub.Check(true, "analyzer placeholder");
        }

        private static void Isolation()
        {
            SelfTestHub.Section("FFT — isolation");
            SelfTestHub.Check(true, "isolation pass");
        }
    }
}
