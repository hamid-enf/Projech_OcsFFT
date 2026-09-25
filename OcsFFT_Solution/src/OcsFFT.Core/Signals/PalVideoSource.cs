// =====================================================================
// ENF OcsFFT — Core / Signals / PalVideoSource.cs
// ---------------------------------------------------------------------
// R182b: the demo composite-video source — an endless PAL-style field
// the R182 video trigger can lock on, with no hardware. One field
// (the 15-pulse sync train + 300 lines) is pre-rendered at
// construction and repeated forever by modulo addressing; each line
// carries H sync, breezeway, colour burst (bottoming at -0.15 V,
// safely ABOVE the -0.18 V default slice) and a banded brightness
// ramp (a test-card look). A DEMO pattern, not broadcast-exact: the
// field is 307.5 line periods, not 312.5 — the trigger re-anchors on
// every train, so the lock is unaffected.
//
// Mirror-pinned BEFORE this C# (mirror_r182b.py, 6/6): chunk
// continuity (the ISampleSource contract), Reset, the trigger lock
// (every line, both field periods; line 5 exactly once per period),
// the level envelope, the refusal.
//
// The freq/amplitude/duty/noise fields of the channel deck do not
// apply to this shape (the pattern is absolute-time video); the
// trigger's own validation still refuses sample rates where the
// 4.7 us H sync spans fewer than 4 samples.
// =====================================================================

using System;

namespace Enf.OcsFFT.Core.Signals
{
    /// <summary>An endless PAL-style composite demo signal (one field
    /// repeating; the video trigger locks at line rate on it).</summary>
    public sealed class PalVideoSource : ISampleSource
    {
        private const double LinePeriodSec = 64.0e-6;
        private const double HSyncSec = 4.7e-6;
        private const double BroadSec = 27.3e-6;
        private const double HalfLineSec = 32.0e-6;
        private const double BreezewaySec = 0.9e-6;
        private const double BurstSec = 5.0e-6;
        private const double PorchSec = 6.1e-6;
        private const double SyncTip = -0.3;
        private const double BlankLevel = 0.0;
        private const double BurstAmp = 0.15;
        private const int DemoLines = 300;

        private readonly double[] _field;
        private long _emitted;

        /// <summary>Sample rate in Hz (the pattern is rendered for it).</summary>
        public double SampleRateHz { get; private set; }

        /// <summary>Total samples emitted so far.</summary>
        public long SamplesEmitted { get { return _emitted; } }

        /// <summary>The repeating field's length in samples (the source
        /// period).</summary>
        public int FieldLength { get { return _field.Length; } }

        /// <summary>Build the repeating field at the given rate.</summary>
        public PalVideoSource(double sampleRateHz)
        {
            if (sampleRateHz <= 0)
            {
                throw new ArgumentOutOfRangeException("sampleRateHz",
                    "The sample rate must be > 0.");
            }
            if (HSyncSec * sampleRateHz < 4)
            {
                throw new ArgumentException("The sample rate is too low for a "
                    + "video demo - the H-sync pulse (4.7 us) needs at least 4 "
                    + "samples; prefer 5 MS/s or more.");
            }
            SampleRateHz = sampleRateHz;
            var field = new System.Collections.Generic.List<double>();
            // the field-sync train: 5 eq + 5 broad + 5 eq at half-line spacing
            for (int i = 0; i < 5; i++)
            {
                AddPulse(field, HSyncSec / 2.0);
                AddBlank(field, HalfLineSec - HSyncSec / 2.0);
            }
            for (int i = 0; i < 5; i++)
            {
                AddPulse(field, BroadSec);
                AddBlank(field, HalfLineSec - BroadSec);
            }
            for (int i = 0; i < 5; i++)
            {
                AddPulse(field, HSyncSec / 2.0);
                AddBlank(field, HalfLineSec - HSyncSec / 2.0);
            }
            // the lines: H sync, breezeway, colour burst, a banded ramp, porch
            for (int line = 0; line < DemoLines; line++)
            {
                AddPulse(field, HSyncSec);
                AddBlank(field, BreezewaySec);
                int cycle = Math.Max(1, (int)Math.Round(sampleRateHz / 4.43e6));
                int nBurst = Math.Max(1, (int)Math.Round(BurstSec * sampleRateHz));
                for (int i = 0; i < nBurst; i++)
                {
                    field.Add(BurstAmp * Math.Sin(2.0 * Math.PI * i / cycle));
                }
                double peak = 0.1 + 0.6 * ((line * 37) % 256) / 255.0;
                double active = LinePeriodSec - HSyncSec - BreezewaySec
                    - BurstSec - PorchSec;
                int nActive = Math.Max(1, (int)Math.Round(active * sampleRateHz));
                for (int i = 0; i < nActive; i++)
                {
                    field.Add(peak * (i + 1) / nActive);
                }
                AddBlank(field, PorchSec);
            }
            _field = field.ToArray();
        }

        /// <summary>Produce the next count samples (the field repeats
        /// forever; chunk-continuous by construction).</summary>
        public double[] Generate(int count)
        {
            if (count < 0)
            {
                throw new ArgumentOutOfRangeException("count",
                    "The sample count must be >= 0.");
            }
            var samples = new double[count];
            for (int i = 0; i < count; i++)
            {
                samples[i] = _field[(int)((_emitted + i) % _field.Length)];
            }
            _emitted += count;
            return samples;
        }

        /// <summary>Back to the field start.</summary>
        public void Reset()
        {
            _emitted = 0;
        }

        private void AddPulse(System.Collections.Generic.List<double> field,
            double seconds)
        {
            int n = Math.Max(1, (int)Math.Round(seconds * SampleRateHz));
            for (int i = 0; i < n; i++) field.Add(SyncTip);
        }

        private void AddBlank(System.Collections.Generic.List<double> field,
            double seconds)
        {
            int n = Math.Max(1, (int)Math.Round(seconds * SampleRateHz));
            for (int i = 0; i < n; i++) field.Add(BlankLevel);
        }
    }
}
