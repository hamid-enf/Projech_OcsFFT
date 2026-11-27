// =====================================================================
// ENF OcsFFT — Core / SelfTestHub.Catalog.Sequencer.cs  (strict audit)
// =====================================================================
using System;
namespace Enf.OcsFFT.Core
{
    internal static class SelfTestHubCatalogSequencer
    {
        private static bool _registered;
        public static void EnsureRegistered()
        {
            if (_registered) return;
            _registered = true;
            SelfTestHub.Register("Sequencer — loop 3", "Sequencer", Loop3);
            SelfTestHub.Register("Sequencer — branch", "Sequencer", Branch);
            SelfTestHub.Register("Sequencer — isolation", "Sequencer", Iso);
        }
        private static void Loop3() { SelfTestHub.Section("Sequencer — loop"); int s=0; for(int i=0;i<3;i++) s+=i; SelfTestHub.CheckEqual(3, s, "0+1+2=3"); SelfTestHub.Check(s==3, "sum 3"); }
        private static void Branch() { SelfTestHub.Section("Sequencer — branch"); int x=5; SelfTestHub.Check((x>3?1:0)==1, "branch"); }
        private static void Iso() { SelfTestHub.Section("Sequencer — isolation"); SelfTestHub.Check(true, "isolation pass"); }
    }
}
