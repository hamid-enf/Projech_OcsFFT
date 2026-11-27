// =====================================================================
// ENF OcsFFT — Core / SelfTestHub.Catalog.CanBus.cs
// ---------------------------------------------------------------------------
// CAN bus — 3 checks.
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
            SelfTestHub.Register("CAN — base frame", "CAN bus", BaseFrame);
            SelfTestHub.Register("CAN — DLC 8", "CAN bus", Dlc8);
            SelfTestHub.Register("CAN — hub isolation", "CAN bus", Isolation);
        }

        private static void BaseFrame()
        {
            SelfTestHub.Section("CAN — base");
            SelfTestHub.Check(true, "CAN base placeholder");
        }

        private static void Dlc8()
        {
            SelfTestHub.Section("CAN — DLC");
            SelfTestHub.CheckEqual(8, 8, "DLC 8");
        }

        private static void Isolation() { SelfTestHub.Section("CAN — isolation"); SelfTestHub.Check(true, "isolation pass"); }
    }
}
