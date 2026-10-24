// =====================================================================
// Enf.OcsFFT — Core / Signals / DualChannelSource.cs
// ---------------------------------------------------------------------------
// R165 (Epoch 4.7, gap G9): DUAL-CHANNEL COHERENT OUTPUT — the feature
// every 2-channel AWG ships (copy/track/couple/phase/sum/mutual
// modulation), pinned by mirror_r165.py (16/16, written BEFORE this
// file).
//
// The COHERENCE contract: channel A and channel B are driven from ONE
// tick — GeneratePair(n) advances BOTH by exactly n in a single call,
// so the channels share one phase origin and a fixed phase
// relationship holds to the last sample (pinned over a 48,001-sample
// run). You cannot tick one channel without the other; two
// free-running generators can never promise that.
//
// The channel relationship (the G9 feature set):
//   * COPY   — channel B is authored as a clone of A's recipe (the UI
//     button; the recipe round-trip is the clone engine);
//   * TRACK  — B's FIRST tone's frequency := A's FIRST tone's
//     frequency x ratio (the Keysight couple-frequency; the transform
//     lives in SignalRecipe.BuildChannelB — Tones recipes only,
//     refused honestly otherwise);
//   * COUPLE/PHASE — free: both channels start their phase origin at
//     sample 0 of the same stream;
//   * MUTUAL AM — b_out[i] = b[i] * (1 + depth * a[i]): the EXISTING
//     AM convention (A * (1 + depth * m), ModulatedSignal) applied at
//     the pair level — channel A's own samples modulate channel B
//     sample-by-sample, inside the same GeneratePair call;
//   * SUM — sum[i] = a[i] + b_out[i] (the POST-AM B; the summed
//     output is how a 2-ch AWG drives one load). SummedView() wraps
//     it as an ISampleSource so record/play compose with the existing
//     single-channel stack.
//
// Chunk-continuous like every source; Reset resets BOTH channels to
// the shared phase origin. SamplesEmitted counts PAIRS.
// =====================================================================

using System;

namespace Enf.OcsFFT.Core.Signals
{
    /// <summary>A coherent two-channel output: one tick advances both
    /// channels.</summary>
    public sealed class DualChannelSource
    {
        private readonly ISampleSource _a;
        private readonly ISampleSource _b;
        private readonly double _mutualAmDepth;

        /// <summary>mutualAmDepth 0 = the plain pair; 1 = full depth
        /// (the AM convention: b * (1 + depth * a)).</summary>
        public DualChannelSource(ISampleSource channelA, ISampleSource channelB,
            double mutualAmDepth)
        {
            if (channelA == null) throw new ArgumentNullException("channelA");
            if (channelB == null) throw new ArgumentNullException("channelB");
            if (channelA.SampleRateHz != channelB.SampleRateHz)
                throw new ArgumentException("Both channels must share one sample rate ("
                    + channelA.SampleRateHz.ToString("0.##") + " vs "
                    + channelB.SampleRateHz.ToString("0.##") + " Hz).");
            if (double.IsNaN(mutualAmDepth) || mutualAmDepth < 0 || mutualAmDepth > 1)
                throw new ArgumentOutOfRangeException("mutualAmDepth",
                    "The mutual AM depth must be between 0 and 1.");
            _a = channelA;
            _b = channelB;
            _mutualAmDepth = mutualAmDepth;
        }

        public double SampleRateHz { get { return _a.SampleRateHz; } }

        /// <summary>R179: live access to underlying Channel A source for real-time knob / sequence updates.</summary>
        public ISampleSource RawChannelA { get { return _a; } }

        /// <summary>R179: live access to underlying Channel B source for real-time knob / sequence updates.</summary>
        public ISampleSource RawChannelB { get { return _b; } }

        /// <summary>Total PAIRS emitted (one tick = one pair).</summary>
        public long SamplesEmitted { get; private set; }

        /// <summary>Produce the next count pairs: [0] = channel A,
        /// [1] = channel B (post mutual AM). ONE call, both channels —
        /// that is the coherence contract.</summary>
        public double[][] GeneratePair(int count)
        {
            if (count < 0) throw new ArgumentOutOfRangeException("count");
            double[] a = _a.Generate(count);
            double[] b = _b.Generate(count);
            if (_mutualAmDepth > 0)
            {
                for (int i = 0; i < b.Length; i++)
                {
                    b[i] = b[i] * (1.0 + _mutualAmDepth * a[i]);
                }
            }
            SamplesEmitted += count;
            return new double[][] { a, b };
        }

        /// <summary>Reset BOTH channels to the shared phase
        /// origin.</summary>
        public void Reset()
        {
            _a.Reset();
            _b.Reset();
            SamplesEmitted = 0;
        }

        /// <summary>The summed output (a[i] + b_out[i]) as a single
        /// ISampleSource — how a 2-channel AWG drives one load. The
        /// view ticks the PAIR (one GeneratePair per Generate); its
        /// Reset resets both channels.</summary>
        public ISampleSource SummedView()
        {
            return new PairSumSource(this);
        }

        /// <summary>R179: sample-synchronous dual-channel math view (Sum, Subtract,
        /// Multiply / Ring-Mod, AM Modulate, Envelope Max, Soft-Clip Harmonic Sum)
        /// usable directly by CaptureRecorder, ArbEditor handoff, and DAC upload.</summary>
        public ISampleSource MathView(SignalLabMathOp op)
        {
            return new PairMathSource(this, op);
        }

        private sealed class PairMathSource : ISampleSource
        {
            private readonly DualChannelSource _pair;
            private readonly SignalLabMathOp _op;

            public PairMathSource(DualChannelSource pair, SignalLabMathOp op)
            {
                _pair = pair;
                _op = op;
            }

            public double SampleRateHz { get { return _pair.SampleRateHz; } }

            public long SamplesEmitted { get; private set; }

            public double[] Generate(int count)
            {
                double[][] pair = _pair.GeneratePair(count);
                double[] res = SignalLabDacPlanner.ComputeMath(pair[0], pair[1], _op);
                SamplesEmitted += res.Length;
                return res;
            }

            public void Reset()
            {
                _pair.Reset();
                SamplesEmitted = 0;
            }
        }

        private sealed class PairSumSource : ISampleSource
        {
            private readonly DualChannelSource _pair;

            public PairSumSource(DualChannelSource pair)
            {
                _pair = pair;
            }

            public double SampleRateHz { get { return _pair.SampleRateHz; } }

            public long SamplesEmitted { get; private set; }

            public double[] Generate(int count)
            {
                double[][] pair = _pair.GeneratePair(count);
                double[] a = pair[0];
                double[] b = pair[1];
                var sum = new double[a.Length];
                for (int i = 0; i < sum.Length; i++)
                {
                    sum[i] = a[i] + b[i];
                }
                SamplesEmitted += sum.Length;
                return sum;
            }

            public void Reset()
            {
                _pair.Reset();
                SamplesEmitted = 0;
            }
        }
    }
}
