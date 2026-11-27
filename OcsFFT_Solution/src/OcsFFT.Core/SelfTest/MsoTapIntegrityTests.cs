// CAP-M5: synthetic physical-slot and channel-length checks for MSO Scope Tap.
// No board, WPF, physical synchronization or lossless capture is established.
using System;
using Enf.OcsFFT.Core.Signals;

namespace Enf.OcsFFT.Core
{
    internal static class MsoTapIntegrityTests
    {
        private static double[] Samples(int channel, int count)
        {
            var values = new double[count];
            for (int i = 0; i < count; i++) values[i] = 1000 * (channel + 1) + i;
            return values;
        }

        private static void SlotMask(int mask)
        {
            var slots = new double[4][];
            var saved = new double[4][];
            for (int c = 0; c < 4; c++)
            {
                if ((mask & (1 << c)) != 0) slots[c] = Samples(c, 32);
                saved[c] = slots[c];
            }
            double[][] selected;
            string reason;
            bool ok = MsoTapSnapshotGuard.TrySelect(slots, out selected, out reason);
            // Exactly the low-bit prefixes (including empty) can retain
            // their physical CH number in the current contiguous container.
            bool prefix = (mask & (mask + 1)) == 0;
            bool good;
            if (mask == 0) good = !ok && selected == null && reason == null;
            else if (!prefix) good = !ok && selected == null && reason != null
                && reason.IndexOf("channel", StringComparison.OrdinalIgnoreCase) >= 0;
            else
            {
                int count = 0;
                for (int c = 0; c < 4; c++) if ((mask & (1 << c)) != 0) count++;
                good = ok && reason == null && selected != null && selected.Length == count;
                for (int c = 0; good && c < count; c++)
                    good = object.ReferenceEquals(selected[c], saved[c]) && selected[c][0] == 1000 * (c + 1);
            }
            for (int c = 0; good && c < 4; c++)
                good = object.ReferenceEquals(saved[c], slots[c]) && (saved[c] == null || saved[c][31] == 1000 * (c + 1) + 31);
            SelfTestHost.Check(good, "CAP-M5: physical channel identity is never compacted mask " + mask,
                "accepted=" + ok + " rows=" + (selected == null ? -1 : selected.Length) + " reason=" + reason);
        }

        private static void Uneven(int[] lengths)
        {
            var slots = new double[lengths.Length][];
            for (int c = 0; c < lengths.Length; c++) slots[c] = Samples(c, lengths[c]);
            double[][] selected; string reason;
            bool ok = MsoTapSnapshotGuard.TrySelect(slots, out selected, out reason);
            SelfTestHost.Check(!ok && selected == null && reason != null
                && reason.IndexOf("length", StringComparison.OrdinalIgnoreCase) >= 0,
                "CAP-M5: unequal tap snapshot lengths are refused " + string.Join(",", Array.ConvertAll(lengths, delegate(int n) { return n.ToString(); })),
                "accepted=" + ok + " reason=" + reason);
        }

        private static void EmptyAndLimit()
        {
            double[][] selected; string reason;
            bool ok = MsoTapSnapshotGuard.TrySelect(null, out selected, out reason);
            SelfTestHost.Check(!ok && selected == null && reason == null, "CAP-M5: null channel list is empty, not a refusal");
            ok = MsoTapSnapshotGuard.TrySelect(new double[0][], out selected, out reason);
            SelfTestHost.Check(!ok && selected == null && reason == null, "CAP-M5: zero channel list is empty, not a refusal");
            ok = MsoTapSnapshotGuard.TrySelect(new[] { new double[0], (double[])null }, out selected, out reason);
            SelfTestHost.Check(!ok && selected == null && reason == null, "CAP-M5: zero-length slots with no data are empty");
            ok = MsoTapSnapshotGuard.TrySelect(new[] { new double[0], Samples(1, 16) }, out selected, out reason);
            SelfTestHost.Check(!ok && selected == null && reason != null && reason.IndexOf("CH1", StringComparison.OrdinalIgnoreCase) >= 0,
                "CAP-M5: CH2 cannot silently become CH1", "reason=" + reason);
            var tooMany = new double[5][];
            tooMany[0] = Samples(0, 16); tooMany[4] = Samples(4, 16);
            ok = MsoTapSnapshotGuard.TrySelect(tooMany, out selected, out reason);
            SelfTestHost.Check(!ok && selected == null && reason != null && reason.IndexOf("4", StringComparison.Ordinal) >= 0,
                "CAP-M5: more than four slot descriptors are refused", "reason=" + reason);
            var trailingEmpty = new[] { Samples(0, 16), new double[0], (double[])null, (double[])null };
            ok = MsoTapSnapshotGuard.TrySelect(trailingEmpty, out selected, out reason);
            SelfTestHost.Check(ok && reason == null && selected != null && selected.Length == 1
                && object.ReferenceEquals(selected[0], trailingEmpty[0]),
                "CAP-M5: absent trailing channels do not block a valid CH1");
        }

        public static void Run()
        {
            SelfTestHost.Section("CAP-M5 MSO Scope Tap channel identity");
            for (int mask = 0; mask < 16; mask++) SlotMask(mask);
            Uneven(new[] { 16, 17 }); Uneven(new[] { 17, 16 });
            Uneven(new[] { 16, 16, 18 }); Uneven(new[] { 16, 16, 16, 15 });
            EmptyAndLimit();
        }
    }
}
