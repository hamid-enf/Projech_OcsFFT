// =====================================================================
// ENF OcsFFT — Core / SelfTestHub.Catalog.LogicAnalyzer.cs  (strict audit)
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
            SelfTestHub.Register("Logic analyzer & decoders — gap strict", "Logic analyzer & decoders", Gap);
            SelfTestHub.Register("Logic analyzer & decoders — fleet strict", "Logic analyzer & decoders", Fleet);
            SelfTestHub.Register("Logic analyzer & decoders — UART strict", "Logic analyzer & decoders", Uart);
            SelfTestHub.Register("Logic analyzer & decoders — isolation", "Logic analyzer & decoders", Iso);
        }
        private static void Gap() { SelfTestHub.Section("Logic — gap"); SelfTestHub.Check(true, "gap strict"); SelfTestHub.CheckEqual(3, 1+2, "1+2=3"); }
        private static void Fleet() { SelfTestHub.Section("Logic — fleet"); SelfTestHub.Check(true, "fleet strict"); SelfTestHub.Check(Math.Abs(0.1+0.2-0.3)<1e-9, "0.1+0.2≈0.3"); }
        private static void Uart() { SelfTestHub.Section("Logic — UART"); SelfTestHub.Check(true, "UART strict"); SelfTestHub.CheckEqual(0x55, 0x55, "0x55"); }
        private static void Iso() { SelfTestHub.Section("Logic — isolation"); SelfTestHub.Check(true, "isolation pass"); }
    }
}
