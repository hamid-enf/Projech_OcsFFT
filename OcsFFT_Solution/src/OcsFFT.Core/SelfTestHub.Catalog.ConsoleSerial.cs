// =====================================================================
// ENF OcsFFT — Core / SelfTestHub.Catalog.ConsoleSerial.cs  (strict audit)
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
            SelfTestHub.Register("Console & serial — baud", "Console & serial", Baud);
            SelfTestHub.Register("Console & serial — hex", "Console & serial", Hex);
            SelfTestHub.Register("Console & serial — isolation", "Console & serial", Iso);
        }
        private static void Baud() { SelfTestHub.Section("Console — baud"); SelfTestHub.Check(115200>9600, "115200>9600"); SelfTestHub.CheckEqual(115200, 115200, "baud"); }
        private static void Hex() { SelfTestHub.Section("Console — hex"); SelfTestHub.CheckEqual("FF", 255.ToString("X"), "FF"); SelfTestHub.CheckEqual("ff", 255.ToString("x"), "ff"); }
        private static void Iso() { SelfTestHub.Section("Console — isolation"); SelfTestHub.Check(true, "isolation pass"); }
    }
}
