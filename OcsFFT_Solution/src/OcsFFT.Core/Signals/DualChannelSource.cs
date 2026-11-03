// =====================================================================
// Enf.OcsFFT — Core / Signals / DualChannelSource.cs
// ---------------------------------------------------------------------------
// R165 (Epoch 4.7, gap G9): DUAL-CHANNEL COHERENT OUTPUT — the feature
// every 2-channel AWG ships (copy/track/couple/phase/sum/mutual
// modulation), pinned by mirror_r165.py (16/16, written BEFORE this
// file).
//
// The PAIRING contract: GeneratePair(n) emits at most n pairs from
// the observed ordered samples of each channel. Short or dry reads leave
// unmatched samples buffered; source faults halt the pair. Equal sample
// counters and one caller do not establish a shared physical time origin.
// The caller must supply sources with a meaningful common provenance.
//
// The channel relationship (the G9 feature set):
//   * COPY   — channel B is authored as a clone of A's recipe (the UI
//     button; the recipe round-trip is the clone engine);
//   * TRACK  — B's FIRST tone's frequency := A's FIRST tone's
//     frequency x ratio (the Keysight couple-frequency; the transform
//     lives in SignalRecipe.BuildChannelB — Tones recipes only,
//     refused honestly otherwise);
//   * COUPLE/PHASE — if authored with a common origin, retain their
//     sample order; matching counters alone cannot establish that origin;
//   * MUTUAL AM — b_out[i] = b[i] * (1 + depth * a[i]): the EXISTING
//     AM convention (A * (1 + depth * m), ModulatedSignal) applied at
//     the pair level — channel A's own samples modulate channel B
//     sample-by-sample, inside the same GeneratePair call;
//   * SUM — sum[i] = a[i] + b_out[i] (the POST-AM B; the summed
//     output is how a 2-ch AWG drives one load). SummedView() wraps
//     it as an ISampleSource so record/play compose with the existing
//     single-channel stack.
//
// Reset resets BOTH sources to their own declared origins; the caller
// must know whether those origins correspond. SamplesEmitted counts PAIRS.
// =====================================================================

using System;
using System.Collections.Generic;

namespace Enf.OcsFFT.Core.Signals
{
    /// <summary>Ordered two-channel output with retained unmatched samples.
    /// One caller owns the pair; equal counters alone do not prove a shared
    /// physical origin.</summary>
    public sealed class DualChannelSource
    {
        private readonly ISampleSource _a;
        private readonly ISampleSource _b;
        private readonly double _mutualAmDepth;
        private readonly PendingBuffer _pendingA = new PendingBuffer();
        private readonly PendingBuffer _pendingB = new PendingBuffer();
        private long _expectedA;
        private long _expectedB;
        private bool _faulted;

        // Output arrays may be reused by a custom source on the next call.
        // Full matching chunks take the fast path without a copy; anything
        // retained across calls is copied once before the producer is ticked
        // again. Sources must not overwrite another channel's array while the
        // same GeneratePair call is in progress.
        private sealed class PendingBuffer
        {
            private sealed class Segment
            {
                public double[] Data;
                public int Offset;
                public bool Owned;
            }
            private readonly Queue<Segment> _chunks = new Queue<Segment>();
            public int Count { get; private set; }

            public void Append(double[] values)
            {
                if (values.Length == 0) return;
                if (values.Length > int.MaxValue - Count)
                    throw new InvalidOperationException("Pending sample count exceeds Int32 capacity.");
                _chunks.Enqueue(new Segment { Data = values });
                Count += values.Length;
            }

            public double[] Take(int n)
            {
                if (n == 0) return new double[0];
                Segment first = _chunks.Peek();
                if (first.Offset == 0 && first.Data.Length == n)
                {
                    _chunks.Dequeue();
                    Count -= n;
                    return first.Data;
                }
                var result = new double[n];
                int done = 0;
                while (done < n)
                {
                    Segment part = _chunks.Peek();
                    int copy = Math.Min(n - done, part.Data.Length - part.Offset);
                    Array.Copy(part.Data, part.Offset, result, done, copy);
                    done += copy;
                    part.Offset += copy;
                    Count -= copy;
                    if (part.Offset == part.Data.Length) _chunks.Dequeue();
                }
                return result;
            }

            public void Stabilize()
            {
                foreach (Segment part in _chunks)
                {
                    if (part.Owned) continue;
                    var copy = new double[part.Data.Length - part.Offset];
                    Array.Copy(part.Data, part.Offset, copy, 0, copy.Length);
                    part.Data = copy;
                    part.Offset = 0;
                    part.Owned = true;
                }
            }

            public double[] Snapshot()
            {
                var values = new double[Count];
                int position = 0;
                foreach (Segment part in _chunks)
                {
                    int n = part.Data.Length - part.Offset;
                    Array.Copy(part.Data, part.Offset, values, position, n);
                    position += n;
                }
                return values;
            }

            public void Clear() { _chunks.Clear(); Count = 0; }
        }

        /// <summary>mutualAmDepth 0 = the plain pair; 1 = full depth
        /// (the AM convention: b * (1 + depth * a)).</summary>
        public DualChannelSource(ISampleSource channelA, ISampleSource channelB,
            double mutualAmDepth)
        {
            if (channelA == null) throw new ArgumentNullException("channelA");
            if (channelB == null) throw new ArgumentNullException("channelB");
            if (!(channelA.SampleRateHz > 0.0) || double.IsInfinity(channelA.SampleRateHz)
                || channelA.SampleRateHz != channelB.SampleRateHz)
                throw new ArgumentException("Both channels must share one finite positive sample rate ("
                    + channelA.SampleRateHz.ToString("0.##") + " vs "
                    + channelB.SampleRateHz.ToString("0.##") + " Hz).");
            if (double.IsNaN(mutualAmDepth) || mutualAmDepth < 0 || mutualAmDepth > 1)
                throw new ArgumentOutOfRangeException("mutualAmDepth",
                    "The mutual AM depth must be between 0 and 1.");
            if (channelA.SamplesEmitted < 0 || channelA.SamplesEmitted != channelB.SamplesEmitted)
                throw new ArgumentException("Both channels must start at the same nonnegative sample count.");
            _a = channelA;
            _b = channelB;
            _mutualAmDepth = mutualAmDepth;
            _expectedA = channelA.SamplesEmitted;
            _expectedB = channelB.SamplesEmitted;
        }

        public double SampleRateHz { get { return _a.SampleRateHz; } }

        /// <summary>R179: live access to underlying Channel A source for real-time knob / sequence updates.</summary>
        public ISampleSource RawChannelA { get { return _a; } }

        /// <summary>R179: live access to underlying Channel B source for real-time knob / sequence updates.</summary>
        public ISampleSource RawChannelB { get { return _b; } }

        /// <summary>Total PAIRS emitted (one tick = one pair).</summary>
        public long SamplesEmitted { get; private set; }

        /// <summary>Unpaired samples already consumed from each channel.
        /// A dry live source is not treated as end-of-stream.</summary>
        public int PendingSamplesA { get { return _pendingA.Count; } }
        public int PendingSamplesB { get { return _pendingB.Count; } }
        public bool IsFaulted { get { return _faulted; } }
        /// <summary>Copy observed pending values, including after a fault.
        /// Reset deliberately discards them; it cannot recover unknown data.</summary>
        public double[] SnapshotPendingA() { return _pendingA.Snapshot(); }
        public double[] SnapshotPendingB() { return _pendingB.Snapshot(); }

        private InvalidOperationException PairFault(string detail, Exception inner = null)
        {
            _faulted = true;
            _pendingA.Stabilize();
            _pendingB.Stabilize();
            return new InvalidOperationException("Dual-channel pairing fault: " + detail
                + " Pending A=" + PendingSamplesA + ", B=" + PendingSamplesB
                + "; inspect pending snapshots before Reset discards them.", inner);
        }

        private void FillPending(ISampleSource source, PendingBuffer pending,
            ref long expected, int count, string channel)
        {
            if (source.SamplesEmitted != expected)
                throw PairFault("channel " + channel + " advanced or reset outside the pair.");
            int need = count - Math.Min(count, pending.Count);
            if (need == 0) return;
            double[] values;
            try { values = source.Generate(need); }
            catch (Exception ex) { throw PairFault("channel " + channel + " failed; its unseen tail is unknown.", ex); }
            if (values == null) throw PairFault("channel " + channel + " returned null.");
            try { pending.Append(values); }
            catch (InvalidOperationException ex) { throw PairFault("channel " + channel + " returned too much data.", ex); }
            if (values.Length > need) throw PairFault("channel " + channel + " returned more samples than requested.");
            if (expected > long.MaxValue - values.Length || source.SamplesEmitted != expected + values.Length)
                throw PairFault("channel " + channel + " reported an inconsistent sample counter.");
            expected += values.Length;
        }

        /// <summary>Produce up to count observed pairs, in source order.
        /// A short or dry source yields a short or empty result; unmatched
        /// samples remain buffered for a future call, never filled with zero.
        /// Initial equal counters do not prove a shared physical time origin.
        /// This stateful object requires one consumer at a time.</summary>
        public double[][] GeneratePair(int count)
        {
            if (count < 0) throw new ArgumentOutOfRangeException("count");
            if (_faulted) throw new InvalidOperationException("Pairing is faulted; inspect pending snapshots and Reset before retrying.");
            if (count == 0) return new double[][] { new double[0], new double[0] };
            FillPending(_a, _pendingA, ref _expectedA, count, "A");
            FillPending(_b, _pendingB, ref _expectedB, count, "B");
            int pairs = Math.Min(count, Math.Min(_pendingA.Count, _pendingB.Count));
            if (SamplesEmitted > long.MaxValue - pairs) throw PairFault("the emitted-pair counter is exhausted.");
            double[] a = _pendingA.Take(pairs);
            double[] b = _pendingB.Take(pairs);
            _pendingA.Stabilize();
            _pendingB.Stabilize();
            if (_mutualAmDepth > 0)
            {
                if (object.ReferenceEquals(a, b)) b = (double[])b.Clone();
                for (int i = 0; i < pairs; i++)
                {
                    b[i] = b[i] * (1.0 + _mutualAmDepth * a[i]);
                }
            }
            SamplesEmitted += pairs;
            return new double[][] { a, b };
        }

        /// <summary>Reset both sources and intentionally discard pending
        /// samples. Inspect snapshots first when retaining those values matters.</summary>
        public void Reset()
        {
            _faulted = true;
            _a.Reset();
            _b.Reset();
            if (_a.SamplesEmitted < 0 || _a.SamplesEmitted != _b.SamplesEmitted)
                throw PairFault("channels did not reset to the same sample count.");
            _expectedA = _a.SamplesEmitted;
            _expectedB = _b.SamplesEmitted;
            _pendingA.Clear();
            _pendingB.Clear();
            SamplesEmitted = 0;
            _faulted = false;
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
