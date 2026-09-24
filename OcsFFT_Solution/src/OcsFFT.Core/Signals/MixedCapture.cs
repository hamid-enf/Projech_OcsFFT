// =====================================================================
// Enf.OcsFFT — Core / Signals / MixedCapture.cs
// ---------------------------------------------------------------------------
// R167 (Epoch 4.7, gap L6): the MIXED SIGNAL VIEW's data contract —
// analog scope channels + LA lanes on ONE timebase (what every MSO
// ships). Pinned by mirror_r167.py (19/19, written BEFORE this file).
//
// The architecture: MixedCapture is the ONE-CLOCK container — every
// analog row has EXACTLY the sample count of the words array (sample
// i of the analog channels and bit i of the lanes are the same
// instant; that length equality IS the single-timebase contract,
// enforced in the constructor, never truncated). The view renders
// both charts from the SAME window slice, so they can never drift.
//
//   * MixedCapture — fs > 0; words non-empty; at least ONE analog
//     channel and ONE lane (the MIXED capture — scope-only and
//     LA-only captures are not this class); analog <= 4, lanes 1..16
//     (the ChannelCatalog bench standard); every analog row length ==
//     words length (THE TIMEBASE CONTRACT).
//   * MixedDemo — the coherent demo: CH1 = 0.8*sin(2*pi*777*i/fs)
//     (777 Hz: the period never lands on a sample, so no engine-ulp
//     ambiguity at zero crossings), CH2 = 0.3*sin(2*pi*1554*i/fs)
//     (the second harmonic), D0/D1 = the comparators (>= 0 -> 1),
//     D2/D3 = a 2-bit CYCLE COUNTER derived from the SIGNAL (it
//     increments on every D0 rising edge — an event counter, the MSO
//     classic). The demo SHOWS the single timebase: the CH1 sign flip
//     and the D0 edge are the same sample index.
//   * MixedViewMath.Window(total, zoom, offset) — the shared view
//     window: zoom = the visible fraction (0,1], offset = the left
//     edge as a fraction of total CLAMPED to 1 - zoom; FLOOR
//     semantics everywhere (count = max(1, floor(zoom*total)) — a
//     tiny capture never yields count 0).
// =====================================================================

using System;

namespace Enf.OcsFFT.Core.Signals
{
    /// <summary>Analog channels + digital lanes on one sample clock —
    /// the mixed-signal capture.</summary>
    public sealed class MixedCapture
    {
        /// <summary>The bench standard (ChannelCatalog): 4 analog inputs.</summary>
        public const int MaxAnalogChannels = 4;
        /// <summary>The bench standard (ChannelCatalog): 16 digital lanes.</summary>
        public const int MaxLanes = 16;

        /// <summary>Analog channel rows (CH1..CHn). Never null; every
        /// row has exactly SampleCount samples.</summary>
        public readonly double[][] Analog;
        /// <summary>Bus words, one per sample step (bit k = lane k).</summary>
        public readonly uint[] Words;
        /// <summary>Sample rate in Hz (the ONE clock).</summary>
        public readonly double SampleRateHz;
        /// <summary>Active lane count (bit 0..LaneCount-1).</summary>
        public readonly int LaneCount;

        public MixedCapture(double[][] analog, uint[] words, double sampleRateHz, int laneCount)
        {
            if (analog == null || analog.Length == 0)
                throw new ArgumentException("A mixed capture needs at least one analog channel.");
            if (analog.Length > MaxAnalogChannels)
                throw new ArgumentException("A mixed capture holds at most " + MaxAnalogChannels + " analog channels (got " + analog.Length + ").");
            if (words == null || words.Length == 0)
                throw new ArgumentException("A mixed capture needs at least one sample.");
            if (sampleRateHz <= 0)
                throw new ArgumentOutOfRangeException("sampleRateHz");
            if (laneCount < 1 || laneCount > MaxLanes)
                throw new ArgumentOutOfRangeException("laneCount", "Lane count must be 1.." + MaxLanes + ".");
            for (int ch = 0; ch < analog.Length; ch++)
            {
                if (analog[ch] == null || analog[ch].Length != words.Length)
                {
                    throw new ArgumentException("Channel " + (ch + 1) + " has "
                        + (analog[ch] == null ? "no" : analog[ch].Length.ToString()) + " samples but the capture holds "
                        + words.Length + " - the analog and digital domains share ONE clock (the timebase contract).");
                }
            }
            Analog = analog;
            Words = words;
            SampleRateHz = sampleRateHz;
            LaneCount = laneCount;
        }

        public int SampleCount { get { return Words.Length; } }
        public int AnalogChannelCount { get { return Analog.Length; } }

        /// <summary>Level (0/1) of a lane at a sample.</summary>
        public int Level(int lane, int sample)
        {
            if (lane < 0 || lane >= LaneCount) throw new ArgumentOutOfRangeException("lane");
            if (sample < 0 || sample >= Words.Length) throw new ArgumentOutOfRangeException("sample");
            return (int)((Words[sample] >> lane) & 1u);
        }
    }

    /// <summary>The coherent mixed-signal demo — the analog channels and
    /// their derived lanes on one clock.</summary>
    public static class MixedDemo
    {
        /// <summary>777 Hz: the period never lands on a sample — no
        /// engine-ulp ambiguity at the zero crossings.</summary>
        public const double FundamentalHz = 777.0;
        public const double SecondHarmonicHz = 1554.0;
        public const double Amplitude1 = 0.8;
        public const double Amplitude2 = 0.3;

        /// <summary>Generate a depth-sample coherent demo @ fs: CH1/CH2
        /// sines, D0/D1 their comparators, D2/D3 the 2-bit cycle
        /// counter (every D0 rising edge increments it).</summary>
        public static MixedCapture Generate(double sampleRateHz, int depth)
        {
            if (sampleRateHz <= 0)
                throw new ArgumentOutOfRangeException("sampleRateHz");
            if (depth < 1)
                throw new ArgumentOutOfRangeException("depth");
            var ch1 = new double[depth];
            var ch2 = new double[depth];
            var words = new uint[depth];
            int cycle = 0;
            int previousD0 = -1;
            for (int i = 0; i < depth; i++)
            {
                ch1[i] = Amplitude1 * Math.Sin(2.0 * Math.PI * FundamentalHz * i / sampleRateHz);
                ch2[i] = Amplitude2 * Math.Sin(2.0 * Math.PI * SecondHarmonicHz * i / sampleRateHz);
                int d0 = ch1[i] >= 0 ? 1 : 0;
                int d1 = ch2[i] >= 0 ? 1 : 0;
                if (previousD0 >= 0 && d0 == 1 && previousD0 == 0)
                {
                    cycle++;   // the event counter: every D0 rising edge
                }
                previousD0 = d0;
                words[i] = (uint)(d0 | (d1 << 1) | ((cycle & 1) << 2) | (((cycle >> 1) & 1) << 3));
            }
            return new MixedCapture(new double[][] { ch1, ch2 }, words, sampleRateHz, 4);
        }
    }

    /// <summary>The shared-view window math (both charts render the SAME
    /// slice, so they can never drift apart).</summary>
    public static class MixedViewMath
    {
        /// <summary>The visible window. zoom = the visible fraction
        /// (0,1]; offset = the left edge as a fraction of total,
        /// CLAMPED to 1 - zoom; floor semantics; count never 0.
        /// Returns i0 (the first sample) and count.</summary>
        public static void Window(int total, double zoom, double offset, out int i0, out int count)
        {
            if (total < 1) throw new ArgumentOutOfRangeException("total");
            if (double.IsNaN(zoom) || zoom <= 0 || zoom > 1)
                throw new ArgumentOutOfRangeException("zoom", "Zoom must be in (0, 1].");
            if (double.IsNaN(offset) || offset < 0)
                throw new ArgumentOutOfRangeException("offset", "Offset must be >= 0.");
            count = Math.Max(1, (int)(zoom * total));
            i0 = (int)(Math.Min(offset, 1.0 - zoom) * total);
        }
    }
}
