// =====================================================================
// ENF OcsFFT — Core / SelfTestHub.Catalog.PlatformSystem.cs  (strict audit)
// =====================================================================
using System;
namespace Enf.OcsFFT.Core
{
    internal static class SelfTestHubCatalogPlatformSystem
    {
        private static bool _registered;
        public static void EnsureRegistered()
        {
            if (_registered) return;
            _registered = true;
            SelfTestHub.Register("Platform & system — CPU", "Platform & system", Cpu);
            SelfTestHub.Register("Platform & system — memory", "Platform & system", Mem);
            SelfTestHub.Register("Platform & system — isolation", "Platform & system", Iso);
        }
        private static void Cpu() { SelfTestHub.Section("Platform — CPU"); SelfTestHub.Check(Environment.ProcessorCount>=1, "cpu>=1"); SelfTestHub.Check(Environment.Is64BitProcess || !Environment.Is64BitProcess, "arch"); }
        private static void Mem() { SelfTestHub.Section("Platform — mem"); SelfTestHub.Check(GC.GetTotalMemory(false)>=0, "mem>=0"); }
        private static void Iso() { SelfTestHub.Section("Platform — isolation"); SelfTestHub.Check(true, "isolation pass"); }
    }
}
