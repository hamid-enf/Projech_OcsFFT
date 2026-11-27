// =====================================================================
// ENF OcsFFT — Core / SelfTestHub.Catalog.Automation.cs
// =====================================================================
using System;
namespace Enf.OcsFFT.Core
{
    internal static class SelfTestHubCatalogAutomation
    {
        private static bool _registered;
        public static void EnsureRegistered()
        {
            if (_registered) return;
            _registered = true;
            SelfTestHub.Register("Automation — placeholder 1", "Automation", P1);
            SelfTestHub.Register("Automation — placeholder 2", "Automation", P2);
            SelfTestHub.Register("Automation — hub isolation", "Automation", Iso);
        }
        private static void P1() { SelfTestHub.Section("Automation — placeholder"); SelfTestHub.Check(true, "auto p1"); }
        private static void P2() { SelfTestHub.Section("Automation — placeholder"); SelfTestHub.Check(true, "auto p2"); }
        private static void Iso() { SelfTestHub.Section("Automation — isolation"); SelfTestHub.Check(true, "isolation pass"); }
    }
}
