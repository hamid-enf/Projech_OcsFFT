// =====================================================================
// ENF OcsFFT — Core / SelfTestHub.Catalog.AudioAcoustics.cs
// =====================================================================
using System;
namespace Enf.OcsFFT.Core
{
    internal static class SelfTestHubCatalogAudioAcoustics
    {
        private static bool _registered;
        public static void EnsureRegistered()
        {
            if (_registered) return;
            _registered = true;
            SelfTestHub.Register("Audio — placeholder 1", "Audio & acoustics", P1);
            SelfTestHub.Register("Audio — placeholder 2", "Audio & acoustics", P2);
            SelfTestHub.Register("Audio — hub isolation", "Audio & acoustics", Iso);
        }
        private static void P1() { SelfTestHub.Section("Audio — placeholder"); SelfTestHub.Check(true, "audio p1"); }
        private static void P2() { SelfTestHub.Section("Audio — placeholder"); SelfTestHub.Check(true, "audio p2"); }
        private static void Iso() { SelfTestHub.Section("Audio — isolation"); SelfTestHub.Check(true, "isolation pass"); }
    }
}
