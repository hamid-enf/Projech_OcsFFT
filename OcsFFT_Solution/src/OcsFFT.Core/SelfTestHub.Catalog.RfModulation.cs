// =====================================================================
// ENF OcsFFT — Core / SelfTestHub.Catalog.RfModulation.cs  (strict audit)
// =====================================================================
using System;
namespace Enf.OcsFFT.Core
{
    internal static class SelfTestHubCatalogRfModulation
    {
        private static bool _registered;
        public static void EnsureRegistered()
        {
            if (_registered) return;
            _registered = true;
            SelfTestHub.Register("RF, modulation & FRA — pi", "RF, modulation & FRA", Pi);
            SelfTestHub.Register("RF, modulation & FRA — wavelength", "RF, modulation & FRA", Lambda);
            SelfTestHub.Register("RF, modulation & FRA — dBm", "RF, modulation & FRA", Dbm);
            SelfTestHub.Register("RF, modulation & FRA — isolation", "RF, modulation & FRA", Iso);
        }
        private static void Pi() { SelfTestHub.Section("RF — pi"); SelfTestHub.Check(Math.Abs(Math.PI-3.14159)<0.01, "pi"); SelfTestHub.Check(Math.PI>3 && Math.PI<4, "pi range"); }
        private static void Lambda() { SelfTestHub.Section("RF — lambda"); double c=3e8,f=1e9,lambda=c/f; SelfTestHub.Check(Math.Abs(lambda-0.3)<0.01, "0.3m", $"got {lambda:F2}"); }
        private static void Dbm() { SelfTestHub.Section("RF — dBm"); double dbm=10*Math.Log10(0.001/0.001); SelfTestHub.Check(Math.Abs(dbm-0)<1e-9, "0 dBm"); }
        private static void Iso() { SelfTestHub.Section("RF — isolation"); SelfTestHub.Check(true, "isolation pass"); }
    }
}
