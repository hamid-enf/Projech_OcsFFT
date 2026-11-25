// =====================================================================
// ENF OcsFFT — Core / Signals / FaultInjection.cs
// ---------------------------------------------------------------------------
// R282at-B24 (his order «هر کدوم که بدرد میخوره پیاده‌اش کن»): the V4
// report's HAL idea, reduced to its useful 20% — the IMPERFECTIONS. The
// simulator already exists (SignalRecipe → ISampleSource); what was
// missing is the ability to POISON a channel on purpose:
//
//   * NOISE — extra Gaussian σ (volts, per sample), ON TOP of any kind
//     (the recipe's own NoiseRms only rides the tone-mix kinds);
//   * DROOP — a linear amplitude decay in %/s (the sagging supply);
//   * RUNT — every N-th high pulse comes out at a fraction of its own
//     excursion (the pulse that never fully crosses).
//
// A bench can now manufacture the exact fault a guard is supposed to eat
// — and watch it eat it. DETERMINISTIC (a seeded LCG, Reset restores the
// seed): the same recipe replays byte-identically, the bench is
// reproducible. Honest limits, documented: runt detection is an
// adaptive-midpoint hysteresis state machine — meant for two-level
// signals (square / PWM / digital); a slowly drifting waveform will
// misfire it (the tool says so in its own header).
//
// The chain order per sample is FIXED and documented: droop → runt →
// noise (the structure decays, the pulse shrinks, the sensor hisses —
// the physical order).
// =====================================================================

using System;

namespace Enf.OcsFFT.Core.Signals
{
    /// <summary>Wraps any ISampleSource with injectable imperfections:
    /// Gaussian noise, linear amplitude droop, and every-N-th-pulse
    /// runts. Chunking-invariant (all state lives between Generate
    /// calls); deterministic (seeded LCG, Reset replays).</summary>
    public sealed class FaultInjectionSource : ISampleSource
    {
        private readonly ISampleSource _inner;
        private readonly double _noiseSigma;
        private readonly double _droopPerSec;      // fraction per second (0.01 = 1 %/s)
        private readonly int _runtEvery;           // 0 = off
        private readonly double _runtFraction;     // 0..1 of the pulse's own excursion
        private readonly int _seed;

        private uint _rng;
        private long _emitted;                     // the droop clock
        private double _spareGaussian;             // Box-Muller's second value
        private bool _hasSpare;

        // the runt state machine (adaptive two-level detector)
        private bool _calibrated;
        private int _calibrateCount;
        private double _seenMin, _seenMax;
        private bool _inHigh;
        private int _pulseIndex;
        private bool _suppressThisPulse;

        public double SampleRateHz { get { return _inner.SampleRateHz; } }
        public long SamplesEmitted { get { return _inner.SamplesEmitted; } }

        public FaultInjectionSource(ISampleSource inner, double noiseSigma,
            double droopPercentPerSecond, int runtEveryNPulses,
            double runtAmplitudeFraction, int seed)
        {
            if (inner == null) throw new ArgumentNullException("inner");
            NumericGuard.NonNegativeFinite(noiseSigma, "noiseSigma");
            NumericGuard.NonNegativeFinite(droopPercentPerSecond, "droopPercentPerSecond");
            if (runtEveryNPulses < 0) throw new ArgumentOutOfRangeException("runtEveryNPulses");
            if (double.IsNaN(runtAmplitudeFraction) || double.IsInfinity(runtAmplitudeFraction)
                || runtAmplitudeFraction < 0 || runtAmplitudeFraction > 1)
                throw new ArgumentOutOfRangeException("runtAmplitudeFraction", "The runt fraction is 0..1.");
            _inner = inner;
            _noiseSigma = noiseSigma;
            _droopPerSec = droopPercentPerSecond / 100.0;
            _runtEvery = runtEveryNPulses;
            _runtFraction = runtAmplitudeFraction;
            _seed = seed;
            Reseed();
        }

        private void Reseed()
        {
            // Preserve the documented default seed and existing odd-seed mapping.
            _rng = (uint)(_seed == 0 ? 0x5EED1234 : _seed) | 1u;
            _spareGaussian = 0.0;
            _hasSpare = false;
            _emitted = 0;
            _calibrated = false;
            _calibrateCount = 0;
            _seenMin = double.MaxValue;
            _seenMax = double.MinValue;
            _inHigh = false;
            _pulseIndex = 0;
            _suppressThisPulse = false;
        }

        /// <summary>Pre-seed the adaptive runt detector bounds so sample 0 is already
        /// calibrated (used by periodic circular DAC table synthesis so a short table
        /// does not lose its first 64 samples to calibration).</summary>
        public void SeedRuntLevels(double minVolts, double maxVolts, int startPulseIndex = 0)
        {
            if (double.IsNaN(minVolts) || double.IsInfinity(minVolts)
                || double.IsNaN(maxVolts) || double.IsInfinity(maxVolts)
                || !(maxVolts > minVolts))
            {
                return;
            }
            _seenMin = minVolts;
            _seenMax = maxVolts;
            _calibrateCount = 64;
            _calibrated = true;
            _inHigh = false;
            _pulseIndex = startPulseIndex;
            _suppressThisPulse = false;
        }

        public double[] Generate(int count)
        {
            double[] block = _inner.Generate(count);
            if (block == null || block.Length == 0) return block;
            // R719 (F-50): DualChannelSource's own contract says an inner
            // source MAY reuse the array it returned on the next call ("Output
            // arrays may be reused by a custom source on the next call"), and
            // this method wrote the impairments IN PLACE. With such a producer
            // the pending chunk a consumer already holds would be mutated
            // underneath it -- a data race whose symptom is a channel that
            // changes after it was captured. No in-tree producer does it
            // today (hence F-50's "latent"), so the copy is taken only when
            // this wrapper will actually write: a passthrough must stay
            // allocation-free.
            bool willWrite = _droopPerSec > 0 || _runtEvery > 0 || _noiseSigma > 0;
            if (willWrite)
            {
                double[] copy = new double[block.Length];
                Array.Copy(block, copy, block.Length);
                block = copy;
            }
            double fs = _inner.SampleRateHz;
            for (int i = 0; i < block.Length; i++)
            {
                double v = block[i];

                // 1) droop — the linear decay on the elapsed time
                if (_droopPerSec > 0 && fs > 0)
                {
                    double seconds = (_emitted + i) / fs;
                    double scale = 1.0 - _droopPerSec * seconds;
                    if (scale < 0) scale = 0;
                    v *= scale;
                }

                // 2) runt — the pulse detector (only when asked for)
                if (_runtEvery > 0)
                {
                    v = ApplyRunt(v);
                }

                // 3) noise — Gaussian σ on top of everything
                if (_noiseSigma > 0)
                {
                    v += NextGaussian() * _noiseSigma;
                }
                block[i] = v;
            }
            _emitted += block.Length;
            return block;
        }

        private double ApplyRunt(double v)
        {
            // calibration: the first 64 samples teach the detector its
            // two levels (min/max); until then the signal passes through.
            if (!_calibrated)
            {
                if (v < _seenMin) _seenMin = v;
                if (v > _seenMax) _seenMax = v;
                _calibrateCount++;
                if (_calibrateCount >= 64 && _seenMax > _seenMin)
                {
                    _calibrated = true;
                }
                else
                {
                    return v;
                }
            }
            double mid = 0.5 * (_seenMin + _seenMax);
            double band = 0.1 * (_seenMax - _seenMin);
            if (!_inHigh)
            {
                if (v > mid + band)
                {
                    // a high pulse begins — is THIS the runt?
                    _pulseIndex++;
                    _suppressThisPulse = _runtEvery > 0 && (_pulseIndex % _runtEvery) == 0;
                    _inHigh = true;
                }
            }
            else if (v < mid - band)
            {
                _inHigh = false;
                _suppressThisPulse = false;
            }
            if (_inHigh && _suppressThisPulse)
            {
                // the pulse keeps its SHAPE but rides at the fraction of
                // its own excursion above the midpoint
                return mid + (v - mid) * _runtFraction;
            }
            return v;
        }

        private double NextGaussian()
        {
            if (_hasSpare)
            {
                _hasSpare = false;
                return _spareGaussian;
            }
            // Box-Muller on two LCG uniforms (the guard keeps log() finite)
            double u1 = NextUniform();
            // Only the radius uniform enters log(); keep all ordinary seeded
            // sequences byte-identical and map the exact-zero bin to its midpoint.
            if (u1 == 0.0) u1 = 0.5 / 16777216.0;
            double u2 = NextUniform();
            double r = Math.Sqrt(-2.0 * Math.Log(u1));
            double theta = 2.0 * Math.PI * u2;
            _spareGaussian = r * Math.Sin(theta);
            _hasSpare = true;
            return r * Math.Cos(theta);
        }

        private double NextUniform()
        {
            // the Numerical Recipes LCG — small, deterministic, enough
            _rng = _rng * 1664525u + 1013904223u;
            return (_rng >> 8) * (1.0 / 16777216.0);
        }

        public void Reset()
        {
            _inner.Reset();
            Reseed();
        }
    }
}
