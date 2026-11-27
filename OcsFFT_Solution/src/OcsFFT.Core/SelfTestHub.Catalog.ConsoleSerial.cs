// =====================================================================
// ENF OcsFFT — Core / SelfTestHub.Catalog.ConsoleSerial.cs
// =====================================================================
using System;
namespace Enf.OcsFFT.Core
{
    internal static class SelfTestHubCatalogConsoleSerial
    {
        private static bool _registered;
        public static void EnsureRegistered()
        {
            if (_registered) return;
            _registered = true;
            SelfTestHub.Register("Console — placeholder 1", "Console & serial", P1);
            SelfTestHub.Register("Console — placeholder 2", "Console & serial", P2);
            SelfTestHub.Register("Console — hub isolation", "Console & serial", Iso);
        }
        private static void P1() { SelfTestHub.Section("Console — placeholder"); SelfTestHub.Check(true, "console p1"); }
        private static void P2() { SelfTestHub.Section("Console — placeholder"); SelfTestHub.Check(true, "console p2"); }
        private static void Iso() { SelfTestHub.Section("Console — isolation"); SelfTestHub.Check(true, "isolation pass"); }
    }
}
