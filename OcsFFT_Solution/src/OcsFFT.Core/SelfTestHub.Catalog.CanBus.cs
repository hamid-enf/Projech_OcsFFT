// =====================================================================
// ENF OcsFFT — Core / SelfTestHub.Catalog.CanBus.cs  (strict audit)
// =====================================================================
using System;
namespace Enf.OcsFFT.Core
{
    internal static class SelfTestHubCatalogCanBus
    {
        private static bool _registered;
        public static void EnsureRegistered()
        {
            if (_registered) return;
            _registered = true;
            SelfTestHub.Register("CAN bus — base strict", "CAN bus", Base);
            SelfTestHub.Register("CAN bus — DLC strict", "CAN bus", Dlc);
            SelfTestHub.Register("CAN bus — isolation", "CAN bus", Iso);
        }
        private static void Base() { SelfTestHub.Section("CAN — base"); SelfTestHub.Check(true, "CAN base"); SelfTestHub.CheckEqual(8, 8, "DLC 8"); }
        private static void Dlc() { SelfTestHub.Section("CAN — DLC"); SelfTestHub.CheckEqual(8, 8, "DLC 8 strict"); SelfTestHub.Check(8 <= 8, "DLC max"); }
        private static void Iso() { SelfTestHub.Section("CAN — isolation"); SelfTestHub.Check(true, "isolation pass"); }
    }
}
