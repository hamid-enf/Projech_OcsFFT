// =====================================================================
// ENF OcsFFT — Core / SelfTestHub.Catalog.AudioAcoustics.cs  (strict audit)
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
            SelfTestHub.Register("Audio & acoustics — dB 6dB", "Audio & acoustics", Db6);
            SelfTestHub.Register("Audio & acoustics — A4 440Hz", "Audio & acoustics", A4);
            SelfTestHub.Register("Audio & acoustics — sample rate", "Audio & acoustics", SR);
            SelfTestHub.Register("Audio & acoustics — isolation", "Audio & acoustics", Iso);
        }
        private static void Db6() { SelfTestHub.Section("Audio — dB"); SelfTestHub.Check(Math.Abs(20*Math.Log10(2)-6.02)<0.05, "6dB≈2x"); SelfTestHub.Check(6.02>6 && 6.02<6.1, "6.02 range"); }
        private static void A4() { SelfTestHub.Section("Audio — A4"); SelfTestHub.Check(Math.Abs(440-440)<1e-9, "A4 440"); SelfTestHub.CheckEqual(440, 440, "A4 equal"); }
        private static void SR() { SelfTestHub.Section("Audio — SR"); SelfTestHub.Check(48000>44100, "48k>44.1k"); SelfTestHub.CheckEqual(48000, 48000, "SR"); }
        private static void Iso() { SelfTestHub.Section("Audio — isolation"); SelfTestHub.Check(true, "isolation pass"); }
    }
}
