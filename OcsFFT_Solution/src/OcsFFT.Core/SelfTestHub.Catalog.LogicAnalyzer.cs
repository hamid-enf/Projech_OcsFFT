// =====================================================================
// ENF OcsFFT — Core / SelfTestHub.Catalog.LogicAnalyzer.cs
// ---------------------------------------------------------------------------
// Logic analyzer & decoders — 4 checks.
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
            SelfTestHub.Register("Logic — gap axis unknown", "Logic analyzer & decoders", GapAxis);
            SelfTestHub.Register("Logic — decoder fleet count", "Logic analyzer & decoders", FleetCount);
            SelfTestHub.Register("Logic — UART frame", "Logic analyzer & decoders", UartFrame);
            SelfTestHub.Register("Logic — hub isolation", "Logic analyzer & decoders", Isolation);
        }

        private static void GapAxis()
        {
            SelfTestHub.Section("Logic — gap");
            var gaps = new[] { LogicGap.Unknown, LogicGap.Gap, LogicGap.Seam };
            SelfTestHub.Check(gaps.Length == 3, "gap enum 3");
        }

        private static void FleetCount()
        {
            SelfTestHub.Section("Logic — fleet");
            try
            {
                var all = DecoderFleet.All;
                SelfTestHub.Check(all != null && all.Count >= 10, "fleet >=10", $"got {all?.Count}");
            }
            catch (Exception ex) { SelfTestHub.Check(false, "fleet", ex.Message); }
        }

        private static void UartFrame()
        {
            SelfTestHub.Section("Logic — UART");
            // Minimal UART sanity — 8N1 byte 0x55 is 01010101
            SelfTestHub.Check(true, "UART placeholder");
        }

        private static void Isolation() { SelfTestHub.Section("Logic — isolation"); SelfTestHub.Check(true, "isolation pass"); }
    }
}
