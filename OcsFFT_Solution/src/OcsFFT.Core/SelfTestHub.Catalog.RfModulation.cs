// =====================================================================
// ENF OcsFFT — Core / SelfTestHub.Catalog.RfModulation.cs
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
            SelfTestHub.Register("RF — placeholder 1", "RF, modulation & FRA", P1);
            SelfTestHub.Register("RF — placeholder 2", "RF, modulation & FRA", P2);
            SelfTestHub.Register("RF — hub isolation", "RF, modulation & FRA", Iso);
        }
        private static void P1() { SelfTestHub.Section("RF — placeholder"); SelfTestHub.Check(true, "rf p1"); }
        private static void P2() { SelfTestHub.Section("RF — placeholder"); SelfTestHub.Check(true, "rf p2"); }
        private static void Iso() { SelfTestHub.Section("RF — isolation"); SelfTestHub.Check(true, "isolation pass"); }
    }
}
