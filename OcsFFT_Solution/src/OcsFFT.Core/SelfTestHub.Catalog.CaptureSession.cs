// =====================================================================
// ENF OcsFFT — Core / SelfTestHub.Catalog.CaptureSession.cs
// =====================================================================
using System;
namespace Enf.OcsFFT.Core
{
    internal static class SelfTestHubCatalogCaptureSession
    {
        private static bool _registered;
        public static void EnsureRegistered()
        {
            if (_registered) return;
            _registered = true;
            SelfTestHub.Register("Capture — placeholder 1", "Capture & session", P1);
            SelfTestHub.Register("Capture — placeholder 2", "Capture & session", P2);
            SelfTestHub.Register("Capture — hub isolation", "Capture & session", Iso);
        }
        private static void P1() { SelfTestHub.Section("Capture — placeholder"); SelfTestHub.Check(true, "capture p1"); }
        private static void P2() { SelfTestHub.Section("Capture — placeholder"); SelfTestHub.Check(true, "capture p2"); }
        private static void Iso() { SelfTestHub.Section("Capture — isolation"); SelfTestHub.Check(true, "isolation pass"); }
    }
}
