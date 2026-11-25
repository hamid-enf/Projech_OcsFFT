using System;
using System.Globalization;

namespace Enf.OcsFFT.Core.Signals
{
    /// <summary>
    /// Select physical Scope Tap channels for the current MSO container.
    /// The caller supplies one slot per physical channel, with null or an
    /// empty array for a slot without samples. This does not establish a
    /// common generation, physical synchronization or capture continuity.
    /// </summary>
    public static class MsoTapSnapshotGuard
    {
        /// <summary>
        /// Return a contiguous CH1-first prefix of equally sized rows, or
        /// refuse a sparse/unequal selection without inventing data. Empty
        /// input has no refusal reason. Selected rows remain owned by the
        /// caller; this method does not copy their samples.
        /// </summary>
        public static bool TrySelect(double[][] slots, out double[][] selected, out string reason)
        {
            selected = null;
            reason = null;
            if (slots == null || slots.Length == 0) return false;
            if (slots.Length > MixedCapture.MaxAnalogChannels)
            {
                reason = "Scope Tap has more than 4 analog channel slots; the MSO view cannot represent them.";
                return false;
            }

            int last = -1;
            for (int c = 0; c < slots.Length; c++)
                if (slots[c] != null && slots[c].Length > 0) last = c;
            if (last < 0) return false;

            for (int c = 0; c <= last; c++)
            {
                if (slots[c] == null || slots[c].Length == 0)
                {
                    reason = "Scope Tap channel CH" + (c + 1).ToString(CultureInfo.InvariantCulture)
                        + " is empty while a later channel has samples; the MSO view cannot represent sparse channels.";
                    return false;
                }
            }
            int length = slots[0].Length;
            for (int c = 1; c <= last; c++)
            {
                if (slots[c].Length != length)
                {
                    reason = "Scope Tap channel snapshot lengths differ; the MSO view cannot establish a shared window.";
                    return false;
                }
            }

            selected = new double[last + 1][];
            Array.Copy(slots, selected, selected.Length);
            return true;
        }
    }
}
