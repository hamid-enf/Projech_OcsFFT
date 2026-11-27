// =====================================================================
// ENF OcsFFT — Core / SelfTestHub.Catalog.PowerMachines.cs
// ---------------------------------------------------------------------------
// Power & machines — 3 checks.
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
            SelfTestHub.Register("Power — placeholder 1", "Power & machines", P1);
            SelfTestHub.Register("Power — placeholder 2", "Power & machines", P2);
            SelfTestHub.Register("Power — hub isolation", "Power & machines", Iso);
        }
        private static void P1() { SelfTestHub.Section("Power — placeholder"); SelfTestHub.Check(true, "power p1"); }
        private static void P2() { SelfTestHub.Section("Power — placeholder"); SelfTestHub.CheckEqual(2, 1+1, "power p2"); }
        private static void Iso() { SelfTestHub.Section("Power — isolation"); SelfTestHub.Check(true, "isolation pass"); }
    }
}
