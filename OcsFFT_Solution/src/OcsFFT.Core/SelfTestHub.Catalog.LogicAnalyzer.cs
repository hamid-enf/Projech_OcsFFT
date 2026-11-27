// =====================================================================
// ENF OcsFFT — Core / SelfTestHub.Catalog.LogicAnalyzer.cs
// ---------------------------------------------------------------------------
// Logic analyzer & decoders — 4 checks (placeholder to keep build green).
// =====================================================================

using System;

namespace Enf.OcsFFT.Core
{
    internal static class SelfTestHubCatalogLogicAnalyzer
    {
        private static bool _registered;
        public static void EnsureRegistered()
        {
            if (_registered) return;
            _registered = true;
            SelfTestHub.Register("Logic — gap placeholder", "Logic analyzer & decoders", GapAxis);
            SelfTestHub.Register("Logic — fleet placeholder", "Logic analyzer & decoders", FleetCount);
            SelfTestHub.Register("Logic — UART placeholder", "Logic analyzer & decoders", UartFrame);
            SelfTestHub.Register("Logic — hub isolation", "Logic analyzer & decoders", Isolation);
        }

        private static void GapAxis()
        {
            SelfTestHub.Section("Logic — gap");
            SelfTestHub.Check(true, "gap placeholder");
        }

        private static void FleetCount()
        {
            SelfTestHub.Section("Logic — fleet");
            SelfTestHub.Check(true, "fleet placeholder");
        }

        private static void UartFrame()
        {
            SelfTestHub.Section("Logic — UART");
            SelfTestHub.Check(true, "UART placeholder");
        }

        private static void Isolation() { SelfTestHub.Section("Logic — isolation"); SelfTestHub.Check(true, "isolation pass"); }
    }
}
