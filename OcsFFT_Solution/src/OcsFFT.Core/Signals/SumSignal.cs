// =====================================================================
// ENF OcsFFT — Core / Signals / SumSignal.cs
// ---------------------------------------------------------------------------
// R157 (G1): the SUM channel shape — a sine carrier plus a weighted
// second signal, the "Sum" feature every competitor siggen has (the
// 33600A calls it exactly that) — except ours adds ANY sub-recipe (tone
// stack, sweep, arbitrary table, even another modulated signal), not a
// shape from a fixed list. The roadmap's creative angle, again.
//
//   out(t) = A · sin(2π f t) + weight · m(t)
//
// The carrier phase is carried across Generate calls (chunk-continuous)
// and wrapped to keep double precision stable on long streams — the
// house rules of every source in this family. The second source's
// shorter returns are honored: we emit exactly what both sides produced
// (min length), never fabricating samples.
// =====================================================================

using System;

namespace Enf.OcsFFT.Core.Signals
{
    /// <summary>A sine carrier plus a weighted second source.</summary>
    public sealed class SumSignal : ISampleSource
    {
        private readonly double _carrierHz;
        private readonly double _amplitude;
        private readonly ISampleSource _second;
        private readonly double _weight;
        private double _phase;

        public double SampleRateHz { get; private set; }
        public long SamplesEmitted { get; private set; }

        public SumSignal(double sampleRateHz, double carrierHz, double amplitude,
                         ISampleSource second, double weight)
        {
            NumericGuard.PositiveFinite(sampleRateHz, "sampleRateHz");
            NumericGuard.PositiveFinite(carrierHz, "carrierHz");   // GPT-F10: NaN slipped past BOTH clauses of the compound range check
            if (carrierHz <= 0 || carrierHz >= sampleRateHz / 2)
                throw new ArgumentOutOfRangeException("carrierHz", "Carrier must be > 0 and < SampleRate/2.");
            if (second == null) throw new ArgumentNullException("second");
            if (second.SampleRateHz != sampleRateHz)
                throw new ArgumentException("The second signal's sample rate must match the carrier sample rate.");

            SampleRateHz = sampleRateHz;
            _carrierHz = carrierHz;
            _amplitude = amplitude;
            _second = second;
            _weight = weight;
            Reset();
        }

        public void Reset()
        {
            _phase = 0;
            SamplesEmitted = 0;
            _second.Reset();
        }

        public double[] Generate(int count)
        {
            if (count < 0) throw new ArgumentOutOfRangeException("count");

            double[] m = _second.Generate(count);
            // Honor the second source's shorter return: emit what BOTH
            // sides produced — never fabricate samples for missing data.
            double[] chunk = new double[m.Length];
            double twoPi = 2.0 * Math.PI;
            for (int i = 0; i < m.Length; i++)
            {
                // R719 (F-22): emit BEFORE advancing, so sample 0 is
                // sin(0) — the same phase origin SignalGenerator (the Tones
                // engine) uses for the same declared carrier. The old order
                // put the first sample one carrier step late: 0.13 rad at
                // 1 kHz/48 kS/s, 2.5 rad (144 deg) at 0.4*fs.
                chunk[i] = _amplitude * Math.Sin(_phase) + _weight * m[i];
                _phase += twoPi * _carrierHz / SampleRateHz;
                if (_phase >= twoPi) _phase -= twoPi * Math.Floor(_phase / twoPi);
                if (_phase < 0) _phase += twoPi;
            }
            SamplesEmitted += m.Length;
            return chunk;
        }
    }
}
