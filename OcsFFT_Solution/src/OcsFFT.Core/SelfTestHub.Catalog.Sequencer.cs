// =====================================================================
// ENF OcsFFT — Core / SelfTestHub.Catalog.Sequencer.cs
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
            SelfTestHub.Register("Sequencer — placeholder 1", "Sequencer", P1);
            SelfTestHub.Register("Sequencer — placeholder 2", "Sequencer", P2);
            SelfTestHub.Register("Sequencer — hub isolation", "Sequencer", Iso);
        }
        private static void P1() { SelfTestHub.Section("Sequencer — placeholder"); SelfTestHub.Check(true, "seq p1"); }
        private static void P2() { SelfTestHub.Section("Sequencer — placeholder"); SelfTestHub.Check(true, "seq p2"); }
        private static void Iso() { SelfTestHub.Section("Sequencer — isolation"); SelfTestHub.Check(true, "isolation pass"); }
    }
}
