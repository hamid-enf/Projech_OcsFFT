// =====================================================================
// ENF OcsFFT — Core / Signals / PatternSignature.cs
// ---------------------------------------------------------------------------
// R173 — the preview's signature must see EVERY sample of a pattern table.
//
// His bench (third report, after R171.1): "the calculations are fine, the
// DISPLAY is wrong" — with the same points, `n = 1` and `n = 2` painted the
// SAME picture, and 4 / 8 / 16 each showed the picture of the value before
// it until he resized the window or forced a refresh.
//
// The cause was the repaint gate, not the drawing: Digital Output's preview
// is skipped when its signature has not changed, and the signature carried
// the table's LENGTH and its FIRST and LAST duty only —
//
//     len : duties[0] : duties[len - 1]
//
// Every PulseTrain table of a given length starts at 1 and ends at 0
// whatever `n` is, so changing `n` changed nothing the gate could see: the
// design was recomputed, the wire was re-baked, and the chart kept the old
// picture. One hash over the WHOLE table fixes the class, not the symptom:
// any single sample changing is a different signature.
//
// FNV-1a over the table's length and every duty's IEEE-754 bits — the exact
// same arithmetic the mirror re-implements in Python, so the law is proved
// on both sides of the language line.
// =====================================================================

using System;

namespace Enf.OcsFFT.Core.Signals
{
    /// <summary>R173: one number that identifies a whole pattern table.</summary>
    public static class PatternSignature
    {
        /// <summary>FNV-1a's 32-bit offset basis.</summary>
        public const uint OffsetBasis = 2166136261u;

        /// <summary>FNV-1a's 32-bit prime.</summary>
        public const uint Prime = 16777619u;

        /// <summary>The signature of a row that has NO table (0 is reserved
        /// for 'no design', so a real hash is never confused with it).</summary>
        public const uint Empty = 0u;

        /// <summary>The signature of a table: its length, then every duty's
        /// bits, in order. Null/empty is <see cref="Empty"/>; a hash that
        /// lands on 0 (1 in 4 billion) is folded to 1 so it can never read
        /// as "no table".</summary>
        public static uint Of(double[] duties)
        {
            if (duties == null || duties.Length == 0)
            {
                return Empty;
            }
            uint h = OffsetBasis;
            h = Mix(h, (uint)duties.Length);
            for (int i = 0; i < duties.Length; i++)
            {
                long bits = BitConverter.DoubleToInt64Bits(duties[i]);
                h = Mix(h, (uint)(bits & 0xFFFFFFFFL));
                h = Mix(h, (uint)((bits >> 32) & 0xFFFFFFFFL));
            }
            return h == Empty ? 1u : h;
        }

        /// <summary>The signature as the signature string carries it: eight
        /// upper-case hex digits, or "-" when the row has no table (the old
        /// spelling for 'no design', kept so a log reads the same).</summary>
        public static string Text(double[] duties)
        {
            uint h = Of(duties);
            if (h == Empty)
            {
                return "-";
            }
            return h.ToString("X8", System.Globalization.CultureInfo.InvariantCulture);
        }

        private static uint Mix(uint h, uint value)
        {
            h ^= value;
            return h * Prime;
        }
    }
}
