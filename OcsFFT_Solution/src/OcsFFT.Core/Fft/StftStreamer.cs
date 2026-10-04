// =====================================================================
// ENF OcsFFT — Core / Fft / StftStreamer.cs
// ---------------------------------------------------------------------------
// Stage 5.7: the STREAMING variant of the STFT engine — the live waterfall's
// core. Same FFTA scheduler semantics as StftAnalyzer.Analyze (frame k
// covers [k·hop, k·hop+N)), same per-frame numerics (window -> real FFT ->
// single-sided CG-compensated PEAK amplitudes -> dB, −240 floor), so a
// streamed spectrogram is BIT-IDENTICAL to the batch one — the self-test
// asserts exact equality, chunking however the samples arrive.
//
// Buffering: a fixed N-sample staging buffer. Feed() fills it, computes a
// frame whenever it holds >= N samples, then drops exactly `hop` samples
// from the front. Invariant after every Feed: fewer than N samples staged
// (nothing is fabricated, nothing dropped). Verified against the batch
// scheduler by an independent Python mirror over 200 randomized
// (N, hop, length, chunking) trials before this file was written.
// =====================================================================

using System;
using System.Collections.Generic;

namespace Enf.OcsFFT.Core.Fft
{
    /// <summary>
    /// Stateful STFT engine for live streams. Create with the analysis
    /// parameters, then Feed() sample chunks; each call returns the dB rows
    /// that became ready (possibly none — an honest pause, like every
    /// ISampleSource in this app). Rows use the app-wide amplitude
    /// convention; row i of a Feed result is GLOBAL frame
    /// (FramesEmitted − rows.Count + i), i.e. its window starts at that
    /// frame index × hop samples.
    /// </summary>
    public sealed class StftStreamer
    {
        private readonly int _n;
        private readonly int _hop;
        private readonly double _cg;
        // R282h: no longer readonly — the tick turns LIVE (his verdict:
        // the remove-DC state had to survive a whole stop/start cycle to
        // change anything). Volatile: the Feed runs on a worker while the
        // toggle lands on the UI thread.
        private volatile bool _removeDc;   // R240: FFTA cfg.removeDc
        private readonly bool _computePhase;   // R241: FFTA cfg.computePhase
        private double[] _lastPhase;            // R241: the newest frame's phase
        private readonly double[] _window;
        private readonly double[] _buf;
        private int _bufCount;
        private readonly double[] _re;
        private readonly double[] _im;

        /// <summary>FFT size N (power of two, >= 8).</summary>
        public int FftSize { get { return _n; } }
        /// <summary>Hop in samples (1..N).</summary>
        public int Hop { get { return _hop; } }
        /// <summary>One-sided bins per frame (N/2 + 1).</summary>
        public int Bins { get { return _n / 2 + 1; } }
        /// <summary>Total frames emitted since construction/Reset.</summary>
        public long FramesEmitted { get; private set; }

        /// <summary>R282h (his live verdict): the per-frame remove-DC,
        /// LIVE — settable any moment; the very next frame obeys it. (The
        /// frame GRID — N, hop, window — still owns its shape and needs a
        /// restart; this flag is per-frame data prep, safe to turn.)</summary>
        public bool RemoveDcPerFrame
        {
            get { return _removeDc; }
            set { _removeDc = value; }
        }

        /// <summary>R241: the newest frame's PHASE (rad; null when
        /// computePhase is off) — FFTA's STFT_GetSpectrum phase half.</summary>
        public double[] LastPhase
        {
            get { return _computePhase ? _lastPhase : null; }
        }
        /// <summary>Total samples consumed since construction/Reset.</summary>
        public long SamplesConsumed { get; private set; }

        /// <summary>
        /// Create a streamer. Throws the same ArgumentExceptions as
        /// StftAnalyzer.Analyze for an invalid window/hop.
        /// </summary>
        public StftStreamer(int fftSize, int hop, WindowKind window, double sampleRateHz)
            : this(fftSize, hop, window, sampleRateHz, null, false)
        {
        }

        /// <summary>R240: the full streamer — parametric windows + the
        /// per-frame removeDc option (FFTA cfg.removeDc).</summary>
        public StftStreamer(int fftSize, int hop, WindowKind window, double sampleRateHz,
                            WindowParams windowParams, bool removeDcPerFrame)
            : this(fftSize, hop, window, sampleRateHz, windowParams, removeDcPerFrame, false, null)
        {
        }

        /// <summary>R241: the COMPLETE streamer — FFTA's cfg.computePhase
        /// (the last frame's phase rides LastPhase) and cfg.customWindow
        /// (a caller-supplied window that overrides the named one).</summary>
        public StftStreamer(int fftSize, int hop, WindowKind window, double sampleRateHz,
                            WindowParams windowParams, bool removeDcPerFrame,
                            bool computePhase, double[] customWindow)
        {
            if (sampleRateHz <= 0) throw new ArgumentOutOfRangeException("sampleRateHz");
            if (fftSize < 8 || !FftEngine.IsPowerOfTwo(fftSize))
            {
                throw new ArgumentException("STFT window length must be a power of two >= 8, got " + fftSize + ".");
            }
            if (hop < 1 || hop > fftSize)
            {
                throw new ArgumentException("STFT hop must be in 1.." + fftSize + " samples, got " + hop + ".");
            }
            _n = fftSize;
            _hop = hop;
            _removeDc = removeDcPerFrame;
            _computePhase = computePhase;
            if (customWindow != null)
            {
                if (customWindow.Length < fftSize)
                    throw new ArgumentException("The custom window must hold fftSize samples.");
                _window = new double[fftSize];
                for (int i = 0; i < fftSize; i++) _window[i] = customWindow[i];
                // The custom window's coherent gain is its numeric mean
                // (the calibrated-amplitude law must survive the override).
                double sum = 0;
                for (int i = 0; i < fftSize; i++) sum += _window[i];
                _cg = sum / fftSize;
            }
            else
            {
                _cg = WindowFunctions.CoherentGain(window, fftSize, windowParams);
                _window = new double[fftSize];
                for (int i = 0; i < fftSize; i++) _window[i] = WindowFunctions.Value(window, i, fftSize, windowParams);
            }
            _buf = new double[fftSize];
            _re = new double[fftSize];
            _im = new double[fftSize];
        }

        /// <summary>
        /// Feed samples (any chunk size). Returns the dB rows that became
        /// ready, oldest first. Row i of the returned list is global frame
        /// (FramesEmitted − Count + i) — its window starts at that frame
        /// index × hop samples into the stream.
        /// </summary>
        public List<double[]> Feed(double[] samples, int offset, int count)
        {
            if (samples == null) throw new ArgumentNullException("samples");
            if (offset < 0 || count < 0 || offset + count > samples.Length)
            {
                throw new ArgumentOutOfRangeException("count");
            }
            var rows = new List<double[]>();
            int taken = 0;
            SamplesConsumed += count;
            while (true)
            {
                int need = _n - _bufCount;
                if (need > 0 && taken < count)
                {
                    int take = Math.Min(need, count - taken);
                    Array.Copy(samples, offset + taken, _buf, _bufCount, take);
                    _bufCount += take;
                    taken += take;
                }
                if (_bufCount < _n) break;   // honest pause: not enough for a frame

                // One frame — the exact batch numerics (bit-identical rows).
                // R240: the per-frame DC removal happens BEFORE the window,
                // exactly like the block analyzer (the mean is computed ONCE
                // per frame, never inside the multiply loop).
                double frameMean = 0;
                if (_removeDc)
                {
                    for (int q = 0; q < _n; q++) frameMean += _buf[q];
                    frameMean /= _n;
                }
                for (int i = 0; i < _n; i++)
                {
                    _re[i] = (_buf[i] - frameMean) * _window[i];
                    _im[i] = 0;
                }
                FftEngine.Forward(_re, _im);

                int bins = Bins;
                var row = new double[bins];
                if (_computePhase)
                {
                    if (_lastPhase == null || _lastPhase.Length != bins) _lastPhase = new double[bins];
                    for (int k = 0; k < bins; k++) _lastPhase[k] = Math.Atan2(_im[k], _re[k]);
                }
                for (int k = 0; k < bins; k++)
                {
                    double mag = Math.Sqrt(_re[k] * _re[k] + _im[k] * _im[k]);
                    double scale = (k == 0 || k == bins - 1) ? 1.0 / _n : 2.0 / _n;
                    double amp = mag * scale / _cg;
                    double db = amp > 0 ? 20.0 * Math.Log10(amp) : SpectrumAnalyzer.DbFloor;
                    if (db < SpectrumAnalyzer.DbFloor) db = SpectrumAnalyzer.DbFloor;
                    row[k] = db;
                }
                rows.Add(row);
                FramesEmitted++;

                // Drop exactly hop samples (the scheduler's overlap rule).
                int keep = _bufCount - _hop;
                if (keep > 0) Array.Copy(_buf, _hop, _buf, 0, keep);
                _bufCount = keep;
            }
            return rows;
        }

        /// <summary>Forget the staged samples and counters (a fresh stream).</summary>
        public void Reset()
        {
            _bufCount = 0;
            FramesEmitted = 0;
            SamplesConsumed = 0;
        }
    }
}
