// =====================================================================
// ENF OcsFFT — Core / Signals / SweepGenerator.cs
// ---------------------------------------------------------------------------
// Frequency sweep (chirp) source: linear or exponential, periodic and
// phase-continuous. The sweep restarts seamlessly every sweep period, so
// the stream never glitches — the phase integral never jumps.
//
// Determinism + chunk continuity follow the house rules (see
// SignalGenerator.cs header). The sample position is kept modulo the
// sweep period so double precision cannot drift on long streams.
// =====================================================================

using System;

namespace Enf.OcsFFT.Core.Signals
{
    public enum SweepMode
    {
        /// <summary>f(t) = f0 + (f1 - f0) · (t / T)</summary>
        Linear,
        /// <summary>f(t) = f0 · (f1 / f0)^(t / T)</summary>
        Exponential,
        /// <summary>R220 (SL-4, the Siglent canon): start→end in N linear
        /// steps, one dwell per step — the factory builds the step table
        /// and runs it on the ListSweepGenerator (phase-continuous).</summary>
        Step,
        /// <summary>A table of frequencies, one dwell per point (R157;
        /// ListSweepGenerator — phase-continuous across the steps).</summary>
        List
    }

    /// <summary>R220 (SL-4, the Siglent canon): WHAT the sweep sweeps —
    /// the frequency (the classic), the amplitude (a fixed carrier whose
    /// level glides), or both at once (Freq &amp; Ampl). The amplitude
    /// glide is LINEAR IN VOLTS (the log-in-dB variant is a future row,
    /// not hidden).</summary>
    public enum SweepTarget
    {
        Frequency,
        Amplitude,
        FrequencyAndAmplitude
    }

    public sealed class SweepGenerator : ISampleSource
    {
        private readonly double _startHz;
        private readonly double _endHz;
        private readonly double _amplitude;
        private readonly double _amplitudeEnd;   // R220: NaN = constant (the classic sweep)
        private readonly double _dcOffset;
        private readonly SweepMode _mode;
        private readonly bool _bidirectional;   // R179: true = seamless Up-Down triangle sweep
        private readonly double _periodSamples; // sweep length in samples (fractional)
        private double _phase;                  // carried carrier phase (radians, wrapped)
        private long _position;                 // sample index inside the current sweep

        public double SampleRateHz { get; private set; }
        public long SamplesEmitted { get; private set; }

        public SweepGenerator(double sampleRateHz,
                              double startHz,
                              double endHz,
                              double sweepPeriodSec,
                              double amplitude,
                              double dcOffset,
                              SweepMode mode)
            : this(sampleRateHz, startHz, endHz, sweepPeriodSec, amplitude, dcOffset,
                   mode, double.NaN)
        {
        }

        /// <summary>R220 (SL-4): the amplitude-sweep ctor — the level glides
        /// linearly (in volts) from amplitude to amplitudeEnd across the
        /// sweep period; amplitudeEnd = NaN keeps the constant-amplitude
        /// classic (byte-identical output, the old tests stay golden).</summary>
        public SweepGenerator(double sampleRateHz,
                              double startHz,
                              double endHz,
                              double sweepPeriodSec,
                              double amplitude,
                              double dcOffset,
                              SweepMode mode,
                              double amplitudeEnd)
            : this(sampleRateHz, startHz, endHz, sweepPeriodSec, amplitude, dcOffset,
                   mode, amplitudeEnd, false)
        {
        }

        /// <summary>R179: seamless bidirectional (Up-Down triangle) sweep overload —
        /// when bidirectional is true, [0..T/2] sweeps start->end and [T/2..T] sweeps
        /// end->start so both instantaneous frequency and instantaneous amplitude
        /// return smoothly to their initial value with zero wrap-around cliff.</summary>
        public SweepGenerator(double sampleRateHz,
                              double startHz,
                              double endHz,
                              double sweepPeriodSec,
                              double amplitude,
                              double dcOffset,
                              SweepMode mode,
                              double amplitudeEnd,
                              bool bidirectional)
        {
            NumericGuard.PositiveFinite(sampleRateHz, "sampleRateHz");
            if (sweepPeriodSec <= 0) throw new ArgumentOutOfRangeException("sweepPeriodSec");
            NumericGuard.PositiveFinite(startHz, "startHz");   // GPT-F10: NaN slipped past BOTH clauses of the compound range check
            if (startHz <= 0 || startHz >= sampleRateHz / 2)
                throw new ArgumentOutOfRangeException("startHz", "Sweep start must be > 0 and < SampleRate/2.");
            NumericGuard.PositiveFinite(endHz, "endHz");   // GPT-F10: NaN slipped past BOTH clauses of the compound range check
            if (endHz <= 0 || endHz >= sampleRateHz / 2)
                throw new ArgumentOutOfRangeException("endHz", "Sweep end must be > 0 and < SampleRate/2.");

            SampleRateHz = sampleRateHz;
            _startHz = startHz;
            _endHz = endHz;
            _amplitude = amplitude;
            _amplitudeEnd = amplitudeEnd;
            _dcOffset = dcOffset;
            _mode = mode;
            _bidirectional = bidirectional;
            _periodSamples = sweepPeriodSec * sampleRateHz;
            Reset();
        }

        public void Reset()
        {
            _phase = 0;
            _position = 0;
            SamplesEmitted = 0;
        }

        public double[] Generate(int count)
        {
            if (count < 0) throw new ArgumentOutOfRangeException("count");
            double[] chunk = new double[count];
            double twoPi = 2.0 * Math.PI;
            for (int i = 0; i < count; i++)
            {
                double rawFrac = _position / _periodSamples;   // 0..1 inside the sweep
                double frac = _bidirectional
                    ? (rawFrac <= 0.5 ? 2.0 * rawFrac : 2.0 * (1.0 - rawFrac))
                    : rawFrac;
                double f = _mode == SweepMode.Linear
                    ? _startHz + (_endHz - _startHz) * frac
                    : _startHz * Math.Pow(_endHz / _startHz, frac);

                _phase += twoPi * f / SampleRateHz;
                if (_phase >= twoPi) _phase -= twoPi * Math.Floor(_phase / twoPi);
                if (_phase < 0) _phase += twoPi;

                // R220: the amplitude glide — linear in volts; NaN = constant.
                double a = double.IsNaN(_amplitudeEnd)
                    ? _amplitude
                    : _amplitude + (_amplitudeEnd - _amplitude) * frac;
                chunk[i] = _dcOffset + a * Math.Sin(_phase);

                _position += 1;
                if (_position >= _periodSamples) _position = 0; // periodic restart
            }
            SamplesEmitted += count;
            return chunk;
        }


        /// <summary>R220: the instantaneous amplitude at a time inside the
        /// sweep (test helper) — linear in volts; a NaN end = the constant.
        /// R179c: unidirectional keeps the exact R220 linear ramp (so u = 1.0
        /// at timeSec = T evaluates to _amplitudeEnd, never wrapping 1.0 % 1.0
        /// to 0.0); bidirectional folds [0..0.5..1.0] smoothly as 0->1->0.</summary>
        public double AmplitudeAt(double timeSec)
        {
            double rawFrac = timeSec * SampleRateHz / _periodSamples;
            if (!_bidirectional)
            {
                return double.IsNaN(_amplitudeEnd)
                    ? _amplitude
                    : _amplitude + (_amplitudeEnd - _amplitude) * rawFrac;
            }
            if (rawFrac < 0.0 || rawFrac > 1.0)
            {
                rawFrac = rawFrac % 1.0;
                if (rawFrac < 0.0) rawFrac += 1.0;
            }
            double frac = rawFrac <= 0.5 ? 2.0 * rawFrac : 2.0 * (1.0 - rawFrac);
            return double.IsNaN(_amplitudeEnd)
                ? _amplitude
                : _amplitude + (_amplitudeEnd - _amplitude) * frac;
        }
    }
}
