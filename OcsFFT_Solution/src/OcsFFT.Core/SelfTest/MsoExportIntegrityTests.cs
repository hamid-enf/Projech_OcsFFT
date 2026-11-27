// CAP-M2: conservative export policy for a stable aligned MSO view.
// The fake-window harness checks handler wiring; these checks are Core only.
using System;
using Enf.OcsFFT.Core.Signals;

namespace Enf.OcsFFT.Core
{
    internal static class MsoExportIntegrityTests
    {
        private static bool Has(string value, string word)
        {
            return value != null && value.IndexOf(word, StringComparison.OrdinalIgnoreCase) >= 0;
        }

        public static void Run()
        {
            SelfTestHost.Section("CAP-M2 MSO export integrity");
            var samples = new[] { new[] { 0.0, 1.0, -1.0 } };
            var words = new uint[] { 0, 0x8001, 0xffff };
            var a = new MixedCapture(samples, words, 1000, 16);
            var b = new MixedCapture(samples, words, 1000, 16);
            SelfTestHost.Check(MsoExportGuard.RefusalReason(a, a, 0, false, false) == null,
                "CAP-M2: an idle, stable, single-view marker can proceed");
            SelfTestHost.Check(Has(MsoExportGuard.RefusalReason(a, a, 0, true, false), "Stop Live"),
                "CAP-M2: active Live is explicitly refused");
            SelfTestHost.Check(Has(MsoExportGuard.RefusalReason(a, a, 0, false, true), "current capture"),
                "CAP-M2: an in-flight capture is explicitly refused");
            SelfTestHost.Check(Has(MsoExportGuard.RefusalReason(null, a, 0, false, false), "changed"),
                "CAP-M2: a missing expected view is refused");
            SelfTestHost.Check(Has(MsoExportGuard.RefusalReason(a, null, 0, false, false), "changed"),
                "CAP-M2: a missing current view is refused");
            SelfTestHost.Check(Has(MsoExportGuard.RefusalReason(a, b, 0, false, false), "changed"),
                "CAP-M2: a different view is refused even if it shares sample arrays");
            SelfTestHost.Check(Has(MsoExportGuard.RefusalReason(a, a, 1, false, false), "multi-burst"),
                "CAP-M2: a one-sample segment marker is not flattened");
            SelfTestHost.Check(Has(MsoExportGuard.RefusalReason(a, a, -1, false, false), "multi-burst"),
                "CAP-M2: an invalid negative marker also fails closed");
            SelfTestHost.Check(Has(MsoExportGuard.RefusalReason(a, b, 17, true, true), "Stop Live"),
                "CAP-M2: busy state takes precedence over other refusal reasons");
            SelfTestHost.Check(a.LaneCount == 16 && a.Words[1] == 0x8001 && a.Words[2] == 0xffff,
                "CAP-M2: checking policy does not modify 16-lane sample words");
            int[] markers = { 0, 1, 2, 17, -1, int.MinValue, int.MaxValue };
            for (int i = 0; i < markers.Length; i++)
            {
                for (int flags = 0; flags < 4; flags++)
                {
                    bool live = (flags & 1) != 0;
                    bool busy = (flags & 2) != 0;
                    for (int same = 0; same < 2; same++)
                    {
                        bool expectedAllow = markers[i] == 0 && !live && !busy && same == 1;
                        string reason = MsoExportGuard.RefusalReason(a, same == 1 ? a : b,
                            markers[i], live, busy);
                        SelfTestHost.Check((reason == null) == expectedAllow,
                            "CAP-M2: marker/Live/capture/identity matrix " + i + "/" + flags + "/" + same);
                    }
                }
            }
        }
    }
}
