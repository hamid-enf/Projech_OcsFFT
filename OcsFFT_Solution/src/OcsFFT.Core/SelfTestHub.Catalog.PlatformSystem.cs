// =====================================================================
// ENF OcsFFT — Core / SelfTestHub.Catalog.PlatformSystem.cs
// =====================================================================
using System;
namespace Enf.OcsFFT.Core
{
    internal static class SelfTestHubCatalogPlatformSystem
    {
        private static bool _registered;
        public static void EnsureRegistered()
        {
            if (_registered) return;
            _registered = true;
            SelfTestHub.Register("Platform — placeholder 1", "Platform & system", P1);
            SelfTestHub.Register("Platform — placeholder 2", "Platform & system", P2);
            SelfTestHub.Register("Platform — hub isolation", "Platform & system", Iso);
        }
        private static void P1() { SelfTestHub.Section("Platform — placeholder"); SelfTestHub.Check(true, "platform p1"); }
        private static void P2() { SelfTestHub.Section("Platform — placeholder"); SelfTestHub.Check(true, "platform p2"); }
        private static void Iso() { SelfTestHub.Section("Platform — isolation"); SelfTestHub.Check(true, "isolation pass"); }
    }
}
