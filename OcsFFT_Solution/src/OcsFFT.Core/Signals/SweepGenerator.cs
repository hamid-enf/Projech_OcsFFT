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
        /// <summary>A table of frequencies, one dwell per point (R157;
        /// ListSweepGenerator — phase-continuous across the steps).</summary>
        List
    }

    public sealed class SweepGenerator : ISampleSource
    {
        private readonly double _startHz;
        private readonly double _endHz;
        private readonly double _amplitude;
        private readonly double _dcOffset;
        private readonly SweepMode _mode;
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
        {
            if (sampleRateHz <= 0) throw new ArgumentOutOfRangeException("sampleRateHz");
            if (sweepPeriodSec <= 0) throw new ArgumentOutOfRangeException("sweepPeriodSec");
            if (startHz <= 0 || startHz >= sampleRateHz / 2)
                throw new ArgumentOutOfRangeException("startHz", "Sweep start must be > 0 and < SampleRate/2.");
            if (endHz <= 0 || endHz >= sampleRateHz / 2)
                throw new ArgumentOutOfRangeException("endHz", "Sweep end must be > 0 and < SampleRate/2.");

            SampleRateHz = sampleRateHz;
            _startHz = startHz;
            _endHz = endHz;
            _amplitude = amplitude;
            _dcOffset = dcOffset;
            _mode = mode;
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
                double t = _position / SampleRateHz; // time inside the current sweep
                double f = _mode == SweepMode.Linear
                    ? _startHz + (_endHz - _startHz) * (t * SampleRateHz / _periodSamples)
                    : _startHz * Math.Pow(_endHz / _startHz, t * SampleRateHz / _periodSamples);

                _phase += twoPi * f / SampleRateHz;
                if (_phase >= twoPi) _phase -= twoPi * Math.Floor(_phase / twoPi);
                if (_phase < 0) _phase += twoPi;

                chunk[i] = _dcOffset + _amplitude * Math.Sin(_phase);

                _position += 1;
                if (_position >= _periodSamples) _position = 0; // periodic restart
            }
            SamplesEmitted += count;
            return chunk;
        }

        /// <summary>Instantaneous frequency at a time inside the sweep (test helper).</summary>
        public double FrequencyAt(double timeSec)
        {
            double frac = timeSec * SampleRateHz / _periodSamples;
            return _mode == SweepMode.Linear
                ? _startHz + (_endHz - _startHz) * frac
                : _startHz * Math.Pow(_endHz / _startHz, frac);
        }
    }
}
