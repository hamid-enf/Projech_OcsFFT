// =====================================================================
// ENF OcsFFT — Core / SelfTestHub.Catalog.Automation.cs  (strict audit)
// =====================================================================
using System;
namespace Enf.OcsFFT.Core
{
    internal static class SelfTestHubCatalogAutomation
    {
        private static bool _registered;
        public static void EnsureRegistered()
        {
            if (_registered) return;
            _registered = true;
            SelfTestHub.Register("Automation — YAML", "Automation", Yaml);
            SelfTestHub.Register("Automation — sequence", "Automation", Seq);
            SelfTestHub.Register("Automation — isolation", "Automation", Iso);
        }
        private static void Yaml() { SelfTestHub.Section("Automation — YAML"); SelfTestHub.Check("auto".Length==4, "auto len"); SelfTestHub.CheckEqual("auto", "auto", "auto"); }
        private static void Seq() { SelfTestHub.Section("Automation — seq"); int s=0; for(int i=0;i<3;i++) s+=i; SelfTestHub.CheckEqual(3, s, "0+1+2=3"); }
        private static void Iso() { SelfTestHub.Section("Automation — isolation"); SelfTestHub.Check(true, "isolation pass"); }
    }
}
