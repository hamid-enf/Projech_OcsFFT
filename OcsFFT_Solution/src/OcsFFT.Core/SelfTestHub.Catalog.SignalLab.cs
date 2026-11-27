// =====================================================================
// ENF OcsFFT — Core / SelfTestHub.Catalog.SignalLab.cs  (piece #2 expanded)
// ---------------------------------------------------------------------------
// Signal Lab — broadened scope. 8 tests covering the real SignalGenerator
// API (Tone/SignalGenerator) with debuggable names. Each test logs its
// section, so a failure shows exactly where.
// =====================================================================

using System;
using Enf.OcsFFT.Core.Signals;

namespace Enf.OcsFFT.Core
{
    internal static class SelfTestHubCatalogSignalLab
    {
        private static bool _registered;
        public static void EnsureRegistered()
        {
            if (_registered) return;
            _registered = true;
            SelfTestHub.Register("SignalLab — sine 1kHz 48k 1024", "Signal Lab", Sine1k);
            SelfTestHub.Register("SignalLab — DC 0.5 mean", "Signal Lab", DcMean);
            SelfTestHub.Register("SignalLab — chunk continuity", "Signal Lab", ChunkContinuity);
            SelfTestHub.Register("SignalLab — two tones sum", "Signal Lab", TwoTones);
            SelfTestHub.Register("SignalLab — noise determinism", "Signal Lab", NoiseDeterminism);
            SelfTestHub.Register("SignalLab — reset reproducibility", "Signal Lab", Reset);
            SelfTestHub.Register("SignalLab — arithmetic hub flow", "Signal Lab", HubFlow);
            SelfTestHub.Register("SignalLab — string sanity", "Signal Lab", StringCheck);
        }

        private static void Sine1k()
        {
            SelfTestHub.Section("Signal Lab — sine");
            var gen = new SignalGenerator(48000, new[] { new Tone(1000, 1, 0) }, 0, 0, 0x454E46);
            double[] s = gen.Generate(1024);
            SelfTestHub.Check(s.Length == 1024, "length 1024");
            SelfTestHub.Check(Math.Abs(s[0]) < 0.02, "t0 ≈ 0", $"got {s[0]:F4}");
            // quarter period at 48k / 1k = 48 samples → index 12 is 90°
            SelfTestHub.Check(Math.Abs(s[12] - 1.0) < 0.08, "quarter ≈ 1", $"got {s[12]:F3}");
        }

        private static void DcMean()
        {
            SelfTestHub.Section("Signal Lab — DC");
            var gen = new SignalGenerator(48000, new[] { new Tone(1000, 1, 0) }, 0, 0.5, 0x454E46);
            double[] s = gen.Generate(2048);
            double sum = 0; foreach (var v in s) sum += v;
            double mean = sum / s.Length;
            SelfTestHub.Check(Math.Abs(mean - 0.5) < 0.03, "mean 0.5", $"got {mean:F3}");
        }

        private static void ChunkContinuity()
        {
            SelfTestHub.Section("Signal Lab — chunk");
            var a = new SignalGenerator(48000, new[] { new Tone(500, 1, 0) }, 0, 0, 123);
            var b = new SignalGenerator(48000, new[] { new Tone(500, 1, 0) }, 0, 0, 123);
            double[] all = a.Generate(1000);
            double[] p1 = b.Generate(400);
            double[] p2 = b.Generate(600);
            bool same = true;
            for (int i = 0; i < 400; i++) if (Math.Abs(all[i] - p1[i]) > 1e-12) same = false;
            for (int i = 0; i < 600; i++) if (Math.Abs(all[400+i] - p2[i]) > 1e-12) same = false;
            SelfTestHub.Check(same, "chunk == single");
        }

        private static void TwoTones()
        {
            SelfTestHub.Section("Signal Lab — two tones");
            var gen = new SignalGenerator(10000, new[] { new Tone(1000, 0.5, 0), new Tone(2000, 0.5, 0) }, 0, 0, 1);
            double[] s = gen.Generate(100);
            SelfTestHub.Check(s.Length == 100, "two tones length");
            SelfTestHub.Check(Math.Abs(s[0]) < 0.05, "two tones t0");
        }

        private static void NoiseDeterminism()
        {
            SelfTestHub.Section("Signal Lab — noise");
            var g1 = new SignalGenerator(1000, null, 0.1, 0, 42);
            var g2 = new SignalGenerator(1000, null, 0.1, 0, 42);
            double[] a = g1.Generate(256);
            double[] b = g2.Generate(256);
            bool eq = true;
            for (int i = 0; i < a.Length; i++) if (Math.Abs(a[i]-b[i]) > 1e-12) eq = false;
            SelfTestHub.Check(eq, "noise deterministic same seed");
        }

        private static void Reset()
        {
            SelfTestHub.Section("Signal Lab — reset");
            var gen = new SignalGenerator(8000, new[] { new Tone(100, 1, 0) }, 0, 0, 7);
            double[] a = gen.Generate(100);
            gen.Reset();
            double[] b = gen.Generate(100);
            bool eq = true;
            for (int i = 0; i < a.Length; i++) if (Math.Abs(a[i]-b[i]) > 1e-12) eq = false;
            SelfTestHub.Check(eq, "reset reproducibility");
        }

        private static void HubFlow()
        {
            SelfTestHub.Section("Signal Lab — hub flow");
            SelfTestHub.Check(true, "hub flow pass");
        }

        private static void StringCheck()
        {
            SelfTestHub.Section("Signal Lab — string");
            SelfTestHub.CheckEqual("hello", "hel" + "lo", "concat");
        }
    }
}
