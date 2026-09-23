// =====================================================================
// Enf.OcsFFT — PulseSource (R160, Epoch 4.7, gap G5)
// ---------------------------------------------------------------------------
// PULSE as a first-class shape: independent rise / fall / width / delay
// (the feature all 50 scanned devices ship — the "EasyPulse" class).
//
// The semantics are the instrument standard, pinned by the mirror
// (mirror_r160.py, written BEFORE this file):
//   - WIDTH is the 50%-crossing distance, so
//         plateau = width - (rise + fall) / 2
//     (a width exactly equal to the edge budget is ACCEPTED — the pulse
//     degenerates to a clean triangle; a width below it is refused).
//   - DELAY shifts the pulse inside the period (>= 0).
//   - Edges are LINEAR ramps between the low and high levels; a zero
//     edge is a vertical step.
//   - HIGH and LOW levels are arbitrary (not just 0/1).
//   - The period must fit delay + width + (rise+fall)/2.
//
// The creative angle vs the competitors: their pulse is a terminal
// shape on the front panel; ours is an ISampleSource like any other,
// so it COMPOSES — burst a pulse, sequence it, modulate with it
// (the R157/R159 engine family).
// =====================================================================

using System;

namespace Enf.OcsFFT.Core.Signals
{
    /// <summary>A first-class pulse train with independent edge times,
    /// width (the 50% distance), delay, and high/low levels.</summary>
    public sealed class PulseSource : ISampleSource
    {
        private readonly double _periodSamples;
        private readonly double _delaySamples;
        private readonly double _riseSamples;
        private readonly double _fallSamples;
        private readonly double _plateauSamples;
        private readonly double _high;
        private readonly double _low;
        private long _position;

        /// <summary>The configured pulse period in seconds.</summary>
        public double PeriodSec { get; private set; }

        /// <summary>The configured width (the 50% distance) in seconds.</summary>
        public double WidthSec { get; private set; }

        public double SampleRateHz { get; private set; }
        public long SamplesEmitted { get; private set; }

        public PulseSource(double sampleRateHz, double periodSec, double widthSec,
            double delaySec, double riseSec, double fallSec, double highLevel, double lowLevel)
        {
            if (sampleRateHz <= 0)
                throw new ArgumentOutOfRangeException("sampleRateHz", "The sample rate must be positive.");
            if (periodSec <= 0)
                throw new ArgumentOutOfRangeException("periodSec", "The pulse period must be positive.");
            if (widthSec <= 0)
                throw new ArgumentOutOfRangeException("widthSec", "The pulse width must be positive.");
            if (delaySec < 0)
                throw new ArgumentOutOfRangeException("delaySec", "The pulse delay must be >= 0.");
            if (riseSec < 0)
                throw new ArgumentOutOfRangeException("riseSec", "The leading edge must be >= 0 (0 = a vertical step).");
            if (fallSec < 0)
                throw new ArgumentOutOfRangeException("fallSec", "The trailing edge must be >= 0 (0 = a vertical step).");
            if (widthSec < (riseSec + fallSec) / 2)
                throw new ArgumentOutOfRangeException("widthSec",
                    "The width (the 50% distance) cannot be below the edge budget (rise+fall)/2.");
            if (periodSec < delaySec + widthSec + (riseSec + fallSec) / 2)
                throw new ArgumentOutOfRangeException("periodSec",
                    "The period cannot fit delay + width + the edge budget.");

            SampleRateHz = sampleRateHz;
            PeriodSec = periodSec;
            WidthSec = widthSec;
            _high = highLevel;
            _low = lowLevel;
            _periodSamples = periodSec * sampleRateHz;
            _delaySamples = delaySec * sampleRateHz;
            _riseSamples = riseSec * sampleRateHz;
            _fallSamples = fallSec * sampleRateHz;
            _plateauSamples = widthSec * sampleRateHz - (_riseSamples + _fallSamples) / 2;
            _position = 0;
            SamplesEmitted = 0;
        }

        public void Reset()
        {
            _position = 0;
            SamplesEmitted = 0;
        }

        public double[] Generate(int count)
        {
            if (count < 0) throw new ArgumentOutOfRangeException("count");
            var chunk = new double[count];
            for (int i = 0; i < count; i++)
            {
                chunk[i] = SampleAt(_position + i);
            }
            _position += count;
            SamplesEmitted += count;
            return chunk;
        }

        private double SampleAt(long index)
        {
            // u = samples since the most recent pulse START (the pulse
            // starts at delay + k*period); always in [0, period).
            double u = index - _delaySamples;
            u = u - Math.Floor(u / _periodSamples) * _periodSamples;
            if (u < _riseSamples)
            {
                return _low + (_high - _low) * (u / _riseSamples);
            }
            if (u < _riseSamples + _plateauSamples)
            {
                return _high;
            }
            if (u < _riseSamples + _plateauSamples + _fallSamples)
            {
                return _high - (_high - _low)
                    * ((u - _riseSamples - _plateauSamples) / _fallSamples);
            }
            return _low;
        }
    }
}
