// =====================================================================
// ENF OcsFFT — Core / Motor / OrderWaterfall.cs
// ---------------------------------------------------------------------------
// R139 (E4.2, the Motor pack): the ORDER WATERFALL over an RPM sweep
// (run-up / run-down) — the Campbell diagram's data core.
//
// The vibration capture is cut into fixed blocks (blockSamples, advanced
// by hopSamples — overlap allowed). Per block:
//   · the LOCAL rotation comes from the tach edges inside the block
//     (same clock as the vibration — this analysis requires one capture
//     rate, unlike the steady-state analyzer; documented, refused
//     otherwise by the caller passing tach-edge indices at the
//     vibration rate);
//   · the orders are measured by OrderAnalysis on the block slice
//     (reused verbatim — no duplicated math).
// A block with fewer than ppr+1 edges has NO measurable revolution:
// Rpm = NaN, OrderPeaks = null, counted in SkippedBlocks — orders are
// never measured without a rotation reference (never a guess).
//
// Goldens mirrored in Python BEFORE this code: the 10->20 Hz linear
// sweep fixture (4096 Hz, 4 s, 4 PPR, blocks of 1024) — 16 blocks,
// RPM 619.91 -> 1180.28 strictly increasing, order-2 smeared
// 0.487..0.512 by the sweep itself (the resolution physics).
// =====================================================================

using System;
using System.Collections.Generic;

namespace Enf.OcsFFT.Core.Motor
{
    /// <summary>One waterfall block.</summary>
    public sealed class WaterfallBlock
    {
        public int StartIndex;
        public int SampleCount;
        /// <summary>The block's start time (s).</summary>
        public double TimeSec;
        /// <summary>The block's local mean RPM; NaN when the block holds
        /// no measurable revolution.</summary>
        public double Rpm;
        /// <summary>Peak amplitude per order (aligned with the orders
        /// array); null when Rpm is NaN — never measured without a
        /// rotation reference.</summary>
        public double[] OrderPeaks;
    }

    /// <summary>The waterfall result.</summary>
    public sealed class OrderWaterfallResult
    {
        public int[] Orders;
        public int BlockSamples;
        public int HopSamples;
        public double SampleRateHz;
        public List<WaterfallBlock> Blocks = new List<WaterfallBlock>();
        /// <summary>Blocks without a measurable revolution (Rpm NaN).</summary>
        public int SkippedBlocks;
    }

    /// <summary>Block-wise order analysis over an RPM sweep.</summary>
    public static class OrderWaterfall
    {
        /// <summary>Analyze the sweep. tachEdgeIndices are rising-edge
        /// sample indices on the TACH captured at the SAME rate as the
        /// vibration (one clock — the steady-state analyzer is the
        /// cross-rate tool; this one needs aligned blocks).</summary>
        public static OrderWaterfallResult Analyze(double[] vibration,
            double sampleRateHz, int[] tachEdgeIndices, int pulsesPerRevolution,
            int[] orders, int blockSamples, int hopSamples)
        {
            if (vibration == null || vibration.Length < 2)
            {
                throw new ArgumentException("The vibration capture is empty.");
            }
            if (!(sampleRateHz > 0) || double.IsInfinity(sampleRateHz))
            {
                throw new ArgumentOutOfRangeException("sampleRateHz",
                    "The sample rate must be > 0.");
            }
            if (tachEdgeIndices == null || tachEdgeIndices.Length == 0)
            {
                throw new ArgumentException("No tach edges — nothing to "
                    + "reference the rotation to.");
            }
            if (pulsesPerRevolution < 1)
            {
                throw new ArgumentOutOfRangeException("pulsesPerRevolution",
                    "Pulses per revolution must be >= 1.");
            }
            if (orders == null || orders.Length == 0)
            {
                throw new ArgumentException("Specify at least one order.");
            }
            foreach (int order in orders)
            {
                if (order < 1)
                {
                    throw new ArgumentOutOfRangeException("orders",
                        "Orders are integers >= 1 (got " + order + ").");
                }
            }
            if (blockSamples < 2 || blockSamples > vibration.Length)
            {
                throw new ArgumentOutOfRangeException("blockSamples",
                    "The block size must be between 2 and the capture length ("
                    + vibration.Length + ").");
            }
            if (hopSamples < 1)
            {
                throw new ArgumentOutOfRangeException("hopSamples",
                    "The hop must be >= 1 sample.");
            }
            for (int i = 0; i < tachEdgeIndices.Length; i++)
            {
                int edge = tachEdgeIndices[i];
                if (i > 0 && edge <= tachEdgeIndices[i - 1])
                {
                    throw new ArgumentException("Tach edge indices must be "
                        + "strictly increasing (position " + i + ").");
                }
                if (edge < 0 || edge >= vibration.Length)
                {
                    throw new ArgumentOutOfRangeException("tachEdgeIndices",
                        "Tach edge " + edge + " lies outside the vibration "
                        + "capture (0.." + (vibration.Length - 1) + ") — both "
                        + "channels must share one clock.");
                }
            }

            var result = new OrderWaterfallResult
            {
                Orders = (int[])orders.Clone(),
                BlockSamples = blockSamples,
                HopSamples = hopSamples,
                SampleRateHz = sampleRateHz
            };

            int start = 0;
            while (start + blockSamples <= vibration.Length)
            {
                int end = start + blockSamples;
                int first = -1, last = -1, count = 0;
                foreach (int edge in tachEdgeIndices)
                {
                    if (edge < start) continue;
                    if (edge >= end) break;
                    if (first < 0) first = edge;
                    last = edge;
                    count++;
                }

                var block = new WaterfallBlock
                {
                    StartIndex = start,
                    SampleCount = blockSamples,
                    TimeSec = start / sampleRateHz
                };

                if (count >= pulsesPerRevolution + 1)
                {
                    double rotationHz = ((count - 1.0) / pulsesPerRevolution)
                        / ((last - first) / sampleRateHz);
                    block.Rpm = 60.0 * rotationHz;

                    var slice = new double[blockSamples];
                    Array.Copy(vibration, start, slice, 0, blockSamples);
                    OrderRow[] rows = OrderAnalysis.AmplitudesAtOrders(slice,
                        sampleRateHz, rotationHz, orders);
                    block.OrderPeaks = new double[rows.Length];
                    for (int i = 0; i < rows.Length; i++)
                    {
                        block.OrderPeaks[i] = rows[i].PeakAmplitude;
                    }
                }
                else
                {
                    block.Rpm = double.NaN;   // no reference — no verdict
                    block.OrderPeaks = null;
                    result.SkippedBlocks++;
                }
                result.Blocks.Add(block);
                start += hopSamples;
            }
            return result;
        }
    }
}
