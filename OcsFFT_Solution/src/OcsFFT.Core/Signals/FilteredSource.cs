// =====================================================================
// Enf.OcsFFT — Core / Signals / FilteredSource.cs
// ---------------------------------------------------------------------------
// R163 (Epoch 4.7, gap G8): the BANDWIDTH KNOB — a one-pole low-pass
// WRAPPER over any ISampleSource. "Noise with adjustable bandwidth"
// is this wrapper around the EXISTING seeded white Gaussian engine
// (SignalGenerator with noiseRms — no second noise engine), and the
// creative angle vs the competitors: it filters ANY source — noise,
// the PRBS from the same round, a tone.
//
// Semantics (pinned by mirror_r163.py, 19/19, written BEFORE this
// file):
//   - cutoff >= fs/2 is the FULL BAND: exact passthrough (the wrapper
//     returns the inner stream untouched — no alpha rounding);
//   - cutoff in (0, fs/2): alpha = 1 − exp(−2*pi*fc/fs),
//     y[0] = x[0]; the original two-argument filter uses
//     y[i] = y[i-1] + alpha*(x[i] − y[i-1]);
//   - optional white-noise output-RMS mode assumes independent zero-mean
//     samples and uses y[i] = (1-alpha)*y[i-1] + sqrt(alpha*(2-alpha))*x[i].
//     Its RMS is an ensemble expectation, not an exact finite-window value;
//   - NaN and nonpositive cutoffs are refused (NaN slips past every
//     comparison — guarded explicitly; the mirror caught this);
//   - stateful across Generate calls (chunk-continuous at any cut);
//     Reset resets the inner source and the filter state.
// The mirror also pinned the honest physics: the init transient's
// SQUARED energy integrates to ~1/(2*alpha*N) of the window, so a
// short window over a freshly started low-cutoff filter measures the
// transient, not the band.
// =====================================================================

using System;

namespace Enf.OcsFFT.Core.Signals
{
    /// <summary>A one-pole low-pass wrapper over any sample source —
    /// the adjustable-bandwidth knob (R163, G8).</summary>
    public sealed class FilteredSource : ISampleSource
    {
        private readonly ISampleSource _inner;
        private readonly double _alpha;   // 1 = passthrough marker
        // R719 (F-51): the class used to hold `_cutoffHz` and never read it,
        // while its XML comment ("The configured cutoff in Hz") hung over the
        // NEXT member. The value is worth keeping -- a caller reading back a
        // source it built needs it -- so it becomes a real, read property.
        private readonly double _cutoffHz;
        private readonly bool _normalizeWhiteRms;
        private readonly double _whiteRmsFactor;
        private double _last;
        private bool _started;

        public FilteredSource(ISampleSource inner, double cutoffHz)
            : this(inner, cutoffHz, false)
        {
        }

        /// <summary>When normalizeWhiteRms is true, the input must be
        /// independent zero-mean white noise. Its RMS is then the stationary
        /// output RMS in expectation, not a guarantee for a finite window.
        /// The first sample initializes the stationary process. The two-arg
        /// overload preserves the original filter for all other sources.</summary>
        public FilteredSource(ISampleSource inner, double cutoffHz, bool normalizeWhiteRms)
        {
            if (inner == null) throw new ArgumentNullException("inner");
            if (normalizeWhiteRms && (!(inner.SampleRateHz > 0.0) || double.IsInfinity(inner.SampleRateHz)))
                throw new ArgumentOutOfRangeException("inner", "Normalized noise requires a finite positive sample rate.");
            if (double.IsNaN(cutoffHz))
                throw new ArgumentOutOfRangeException("cutoffHz", "The cutoff is NaN.");
            if (cutoffHz <= 0)
                throw new ArgumentOutOfRangeException("cutoffHz", "The cutoff must be positive.");
            if (cutoffHz >= inner.SampleRateHz / 2)
            {
                _alpha = 1.0;   // the full band: passthrough, EXACT
            }
            else
            {
                // Preserve legacy arithmetic for ordinary filters. The new
                // normalized mode divides first to avoid overflowing 2*pi*fc.
                _alpha = normalizeWhiteRms
                    ? 1.0 - Math.Exp(-2.0 * Math.PI * (cutoffHz / inner.SampleRateHz))
                    : 1.0 - Math.Exp(-2.0 * Math.PI * cutoffHz / inner.SampleRateHz);
            }
            if (normalizeWhiteRms && !(_alpha > 0.0))
                throw new ArgumentOutOfRangeException("cutoffHz", "The normalized cutoff is too small to represent.");
            _normalizeWhiteRms = normalizeWhiteRms;
            // For y[n] = (1-alpha)y[n-1] + g*x[n], g² = 1-(1-alpha)².
            _whiteRmsFactor = normalizeWhiteRms ? Math.Sqrt(_alpha * (2.0 - _alpha)) : 0.0;
            _cutoffHz = cutoffHz;
            _inner = inner;
        }

        /// <summary>The configured cutoff in Hz (the value the caller
        /// passed, not the clamped alpha) — R719/F-51 gave this comment the
        /// member it always described.</summary>
        public double CutoffHz { get { return _cutoffHz; } }

        /// <summary>True when the cutoff covers the full band (exact
        /// passthrough — no filtering).</summary>
        public bool IsPassthrough { get { return _alpha == 1.0; } }

        public double SampleRateHz { get { return _inner.SampleRateHz; } }

        /// <summary>Total samples emitted so far (the ISampleSource
        /// contract — R163a: the member the first build forgot).</summary>
        public long SamplesEmitted { get; private set; }

        public void Reset()
        {
            _inner.Reset();
            _started = false;
            _last = 0;
            SamplesEmitted = 0;
        }

        public double[] Generate(int count)
        {
            if (count < 0) throw new ArgumentOutOfRangeException("count");
            double[] x = _inner.Generate(count);
            SamplesEmitted += x.Length;
            if (IsPassthrough)
            {
                return x;   // the full band: the inner stream, untouched
            }
            var y = new double[x.Length];
            for (int i = 0; i < x.Length; i++)
            {
                if (!_started)
                {
                    _last = x[i];     // y[0] = x[0]: no cold-start transient
                    _started = true;
                }
                else if (_normalizeWhiteRms)
                {
                    _last = (1.0 - _alpha) * _last + _whiteRmsFactor * x[i];
                }
                else
                {
                    _last = _last + _alpha * (x[i] - _last);
                }
                y[i] = _last;
            }
            return y;
        }
    }
}
