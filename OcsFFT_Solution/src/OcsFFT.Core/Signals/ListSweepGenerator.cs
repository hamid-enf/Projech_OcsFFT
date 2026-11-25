// =====================================================================
// ENF OcsFFT — Core / Signals / ListSweepGenerator.cs
// ---------------------------------------------------------------------------
// R157 (G4): the LIST sweep — a table of frequencies stepped through,
// one dwell per point, looping forever. The instrument "list sweep"
// mode; our angle is the phase: the carrier phase integrates ACROSS the
// steps (the phase integral never jumps at a step boundary — the same
// seamlessness rule as the chirp SweepGenerator), so stepping a list
// sounds like one continuous voice, not a series of re-triggered tones.
//
// Determinism + chunk continuity follow the house rules (see
// SignalGenerator.cs header). The frequency table is defensively copied
// (the ArbitrarySignal precedent: mutation cannot reach the source).
// =====================================================================

using System;
using System.Globalization;

namespace Enf.OcsFFT.Core.Signals
{
    /// <summary>Frequency-list sweep: N points × one dwell, phase-continuous,
    /// looping.</summary>
    public sealed class ListSweepGenerator : ISampleSource
    {
        private readonly double[] _frequenciesHz;
        private readonly double _amplitude;
        private readonly double[] _amplitudes;   // R220: per-point levels (null = constant)
        private readonly double _dcOffset;
        private readonly double _dwellSamples;   // dwell per point (fractional samples)
        private double _phase;                   // carried carrier phase (radians, wrapped)
        private double _position;                // fractional sample position inside loop
        private readonly double _loopSamples;
        private readonly bool _zeroPhase;        // false preserves advance-first legacy origin

        public double SampleRateHz { get; private set; }
        public long SamplesEmitted { get; private set; }

        public ListSweepGenerator(double sampleRateHz, double[] frequenciesHz,
                                  double dwellSec, double amplitude, double dcOffset)
            : this(sampleRateHz, frequenciesHz, null, dwellSec, amplitude, dcOffset)
        {
        }

        /// <summary>R220 (SL-4): the step-sweep ctor — one amplitude per
        /// point (the Siglent Freq&amp;Ampl step sweep); a null amplitudes
        /// table keeps the constant-level classic.</summary>
        public ListSweepGenerator(double sampleRateHz, double[] frequenciesHz,
                                  double[] amplitudes, double dwellSec,
                                  double amplitude, double dcOffset)
            : this(sampleRateHz, frequenciesHz, amplitudes, dwellSec, amplitude, dcOffset, false)
        {
        }

        /// <summary>Explicit phase-zero origin; older constructors keep
        /// the historical advance-first first sample.</summary>
        public ListSweepGenerator(double sampleRateHz, double[] frequenciesHz,
                                  double[] amplitudes, double dwellSec,
                                  double amplitude, double dcOffset, bool zeroPhase)
        {
            NumericGuard.PositiveFinite(sampleRateHz, "sampleRateHz");
            NumericGuard.PositiveFinite(dwellSec, "dwellSec");
            if (frequenciesHz == null) throw new ArgumentNullException("frequenciesHz");
            if (frequenciesHz.Length == 0)
                throw new ArgumentException("The frequency list needs at least one point.");
            double nyquist = sampleRateHz / 2;
            for (int i = 0; i < frequenciesHz.Length; i++)
            {
                if (!(frequenciesHz[i] > 0) || frequenciesHz[i] >= nyquist)
                {
                    throw new ArgumentOutOfRangeException("frequenciesHz",
                        "List frequency must be > 0 and < SampleRate/2 (point "
                        + i + ": " + frequenciesHz[i].ToString("0.###", CultureInfo.InvariantCulture) + ").");
                }
            }

            if (amplitudes != null && amplitudes.Length != frequenciesHz.Length)
            {
                throw new ArgumentException(
                    "The amplitudes table must match the frequency table (" +
                    frequenciesHz.Length + " points).");
            }
            SampleRateHz = sampleRateHz;
            _frequenciesHz = (double[])frequenciesHz.Clone();   // defensive copy
            _amplitudes = amplitudes == null ? null : (double[])amplitudes.Clone();
            _amplitude = amplitude;
            _dcOffset = dcOffset;
            _dwellSamples = dwellSec * sampleRateHz;
            _loopSamples = _dwellSamples * _frequenciesHz.Length;
            if (!(_dwellSamples > 0) || !(_loopSamples > 0) || _loopSamples > 9007199254740992.0)
                throw new ArgumentOutOfRangeException("dwellSec", "List dwell must have a finite, representable sample grid.");
            _zeroPhase = zeroPhase;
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
                long point = (long)(_position / _dwellSamples);
                if (point >= _frequenciesHz.Length) point = _frequenciesHz.Length - 1;
                double f = _frequenciesHz[point];

                double a = _amplitudes == null ? _amplitude : _amplitudes[point];
                if (_zeroPhase) chunk[i] = _dcOffset + a * Math.Sin(_phase);
                double step = twoPi * f / SampleRateHz;
                if (double.IsInfinity(step)) step = twoPi * (f / SampleRateHz);
                _phase += step;
                if (_phase >= twoPi) _phase -= twoPi * Math.Floor(_phase / twoPi);
                if (_phase < 0) _phase += twoPi;
                if (!_zeroPhase) chunk[i] = _dcOffset + a * Math.Sin(_phase);

                _position += 1;
                if (_position >= _loopSamples) _position %= _loopSamples;
            }
            SamplesEmitted += count;
            return chunk;
        }
    }
}
