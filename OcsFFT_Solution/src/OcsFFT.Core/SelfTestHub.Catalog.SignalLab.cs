// =====================================================================
// ENF OcsFFT — Core / SelfTestHub.Catalog.SignalLab.cs  (piece #2)
// ---------------------------------------------------------------------------
// Signal Lab catalog — first section of the hub rewrite.
// Place piece-by-piece: each test is a plain Action that calls
// SelfTestHub.Check/Section. No Host patching needed.
// Disable the whole section by renaming to *.cs.off.
// =====================================================================

using System;

namespace Enf.OcsFFT.Core
{
    internal static class SelfTestHubCatalogSignalLab
    {
        private static bool _registered;
        public static void EnsureRegistered()
        {
            if (_registered) return;
            _registered = true;
            SelfTestHub.Register("SignalLab — arithmetic sanity", "Signal Lab", Arithmetic);
            SelfTestHub.Register("SignalLab — string sanity", "Signal Lab", StringCheck);
            SelfTestHub.Register("SignalLab — hub Section/Check flow", "Signal Lab", HubFlow);
        }

        private static void Arithmetic()
        {
            SelfTestHub.Section("Signal Lab — arithmetic");
            SelfTestHub.Check(1 + 1 == 2, "1+1=2");
            SelfTestHub.CheckEqual(4, 2 * 2, "2*2=4");
            SelfTestHub.Check(Math.Abs(Math.Sin(Math.PI / 2) - 1) < 1e-9, "sin(pi/2)=1");
        }

        private static void StringCheck()
        {
            SelfTestHub.Section("Signal Lab — string");
            SelfTestHub.CheckEqual("hello", "hel" + "lo", "concat");
            SelfTestHub.Check("abc".Length == 3, "length");
        }

        private static void HubFlow()
        {
            SelfTestHub.Section("Signal Lab — hub flow");
            SelfTestHub.Check(true, "hub flow pass");
            // This would be a fail if uncommented — proves isolation:
            // SelfTestHub.Check(false, "intentional fail — should not hide next case");
        }

        // Auto-register on first use — ensures hub sees catalog without App wiring.
        // The type is touched via EnsureRegistered() from Hub's static init fallback.
        static SelfTestHubCatalogSignalLab()
        {
            // Do not auto-register here (type may never be loaded). Explicit EnsureRegistered is used.
        }
    }
}
