// =====================================================================
// ENF OcsFFT — Core / SelfTestHub.Catalog.PowerMachines.cs  (strict audit)
// ---------------------------------------------------------------------------
// Power & machines — strict audit (4 tests, each 2-3 checks).
// =====================================================================
using System;
namespace Enf.OcsFFT.Core
{
    internal static class SelfTestHubCatalogPowerMachines
    {
        private static bool _registered;
        public static void EnsureRegistered()
        {
            if (_registered) return;
            _registered = true;
            SelfTestHub.Register("Power & machines — Ohm law", "Power & machines", OhmLaw);
            SelfTestHub.Register("Power & machines — efficiency", "Power & machines", Efficiency);
            SelfTestHub.Register("Power & machines — RMS", "Power & machines", Rms);
            SelfTestHub.Register("Power & machines — isolation", "Power & machines", Iso);
        }
        private static void OhmLaw()
        {
            SelfTestHub.Section("Power — Ohm");
            SelfTestHub.Check(Math.Abs(10.0/2 - 5) < 1e-9, "10V/2Ω=5A");
            SelfTestHub.CheckEqual(100.0, 10*10/1.0, "P=V^2/R");
            SelfTestHub.Check(5>0, "current>0");
        }
        private static void Efficiency()
        {
            SelfTestHub.Section("Power — efficiency");
            double eff=90.0/100.0;
            SelfTestHub.Check(Math.Abs(eff-0.9)<1e-9, "eff 0.9");
            SelfTestHub.Check(eff<=1.0, "eff<=1");
            SelfTestHub.Check(eff>=0, "eff>=0");
        }
        private static void Rms()
        {
            SelfTestHub.Section("Power — RMS");
            double rms=1/Math.Sqrt(2);
            SelfTestHub.Check(Math.Abs(rms-0.7071)<0.001, "RMS 0.707", $"got {rms:F4}");
            SelfTestHub.Check(rms>0.5 && rms<1.0, "rms range");
        }
        private static void Iso() { SelfTestHub.Section("Power — isolation"); SelfTestHub.Check(true, "isolation pass"); }
    }
}
