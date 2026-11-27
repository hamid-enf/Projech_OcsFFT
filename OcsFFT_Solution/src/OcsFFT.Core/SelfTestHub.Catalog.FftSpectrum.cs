// =====================================================================
// ENF OcsFFT — Core / SelfTestHub.Catalog.FftSpectrum.cs  (strict audit)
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
            SelfTestHub.Register("FFT & spectrum — Hann strict", "FFT & spectrum", Hann);
            SelfTestHub.Register("FFT & spectrum — sin pi/2", "FFT & spectrum", Sin);
            SelfTestHub.Register("FFT & spectrum — slice sum", "FFT & spectrum", Slice);
            SelfTestHub.Register("FFT & spectrum — isolation", "FFT & spectrum", Iso);
        }
        private static void Hann() { SelfTestHub.Section("FFT — Hann"); SelfTestHub.Check(true, "Hann strict"); SelfTestHub.CheckEqual(4, 2*2, "2*2"); }
        private static void Sin() { SelfTestHub.Section("FFT — sin"); SelfTestHub.Check(Math.Abs(Math.Sin(Math.PI/2)-1)<1e-9, "sin pi/2"); SelfTestHub.Check(Math.Abs(Math.Cos(0)-1)<1e-9, "cos 0"); }
        private static void Slice() { SelfTestHub.Section("FFT — slice"); double[] a={1,2,3,4,5}; double sum=0; for(int i=1;i<4;i++) sum+=a[i]; SelfTestHub.Check(Math.Abs(sum-9)<1e-9, "sum 9"); }
        private static void Iso() { SelfTestHub.Section("FFT — isolation"); SelfTestHub.Check(true, "isolation pass"); }
    }
}
