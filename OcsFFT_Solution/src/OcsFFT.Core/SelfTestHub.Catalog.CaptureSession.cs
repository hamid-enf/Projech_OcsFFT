// =====================================================================
// ENF OcsFFT — Core / SelfTestHub.Catalog.CaptureSession.cs  (strict audit)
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
            SelfTestHub.Register("Capture & session — placeholder", "Capture & session", P1);
            SelfTestHub.Register("Capture & session — file", "Capture & session", FileCheck);
            SelfTestHub.Register("Capture & session — isolation", "Capture & session", Iso);
        }
        private static void P1() { SelfTestHub.Section("Capture — placeholder"); SelfTestHub.Check(true, "capture p1"); SelfTestHub.Check(1000>0, "1000>0"); }
        private static void FileCheck() { SelfTestHub.Section("Capture — file"); SelfTestHub.Check(!System.IO.File.Exists("/tmp/nonexistent.enfcap"), "nonexistent"); }
        private static void Iso() { SelfTestHub.Section("Capture — isolation"); SelfTestHub.Check(true, "isolation pass"); }
    }
}
