// =====================================================================
// ENF OcsFFT — Core / Audio / SpeakerEngine.cs
// ---------------------------------------------------------------------------
// SL-2 (R216, ENF's explicit want): THE SPEAKER PLAYBACK ENGINE — the
// pure math half. The lab's analog channels (VOLTS, ±10 V = full scale
// per the 20-Vpp architecture) are routed per ENF's tick — AO1 -> LEFT,
// AO2 -> RIGHT — scaled by a live level (0..400 %), clamped to digital
// full scale, resampled from the signal's sample rate onto the PC DAC's
// 48 kS/s grid, and buffered in a drop-oldest ring that NEVER blocks the
// UI thread. Reading past the data zero-fills and counts an underrun;
// writing past the ring's capacity drops the oldest and counts an
// overrun.
//
// The contract is MIRROR-PINNED (tools/mirrors/mirror_r216.py, 17/17
// before this file existed): full-scale mapping, routing, level, clamp,
// passthrough/up/down lengths, the 21.6 kHz anti-alias FIR (>= 40 dB at
// 30 kHz in, 96 kS/s), underrun/overrun accounting, reset, live level,
// honest silence. This class is PURE — no winmm, no device — so the
// self-test exercises it on simulated data (LAW-T); WaveOutSpeaker is
// the thin device pump on top.
//
// Resampling semantics (the mirror's contract, exactly):
//   * fs == 48 kS/s  : passthrough.
//   * fs <  48 kS/s  : linear interpolation up. R669 (SL-21) struck the
//     words "no aliasing possible" from this line. They were false.
//     Upsampling cannot FOLD anything — that much was right — but it
//     does not remove the source's spectral IMAGES either; it only
//     attenuates them by the triangular kernel's response. Measured on
//     this exact arithmetic (8 kS/s source, 3.5 kHz tone, 48 kS/s out,
//     whole-cycle DFT, no window): the tone survives at 0.518 of its
//     amplitude (-5.71 dB) and the image at 4.5 kHz survives at 0.317 —
//     only 4.27 dB below it, 61 % of the surviving signal, and squarely
//     inside the audio band. Further images at 11.5/12.5 kHz sit at
//     -24.9/-26.0 dB. An operator auditioning an 8 kS/s capture was
//     hearing a chord. The images are REPORTED now (ImageSuppressionDb
//     / PassbandDroopDb, computed from the source rate) instead of
//     being denied in a comment.
//   * fs >  48 kS/s  : centered windowed-sinc FIR (Core's FirDesign,
//     Hann, 641 taps, cutoff 21.6 kHz = 0.45 x device rate); between
//     chunks the last taps-1 samples are carried; mid-stream frames are
//     emitted only once their whole centered window has arrived; Flush()
//     zero-pads the tail so a finite stream lands on the mirror's exact
//     length. Output M <-> source position M·fs/48000; a stream of N
//     source samples carries floor((N-1)·48000/fs) + 1 frames.
//   * fs > 384 kS/s  : refused (the cap; above it the play loop cannot
//     deliver source samples at real time — an honest refusal beats a
//     fake stutter).
//
// Perf (the standing law): the scaling and filter blocks write into
// EXACT-LENGTH-OR-REALLOCATE scratches (the R215a lesson — a grow-only
// scratch handed to a length-taking path lies); the steady state never
// allocates.
// =====================================================================

using System;
using System.Globalization;
using Enf.OcsFFT.Core.Fft;
using Enf.OcsFFT.Core.Signals;

namespace Enf.OcsFFT.Core.Audio
{
    /// <summary>The audition engine: volts in, stereo PCM frames out.</summary>
    public sealed class SpeakerEngine
    {
        /// <summary>The PC DAC grid (stereo, 16-bit PCM).</summary>
        public const int DeviceRateHz = 48000;

        /// <summary>±this many volts = digital full scale (the 20-Vpp
        /// architecture's analog span).</summary>
        public const double FullScaleVolts = 10.0;

        /// <summary>The source-rate cap (above it the engine refuses).</summary>
        public const double MaxSourceRateHz = 384000.0;

        /// <summary>The anti-alias band: 0.45 x the device rate.</summary>
        public const double FirCutoffHz = 21600.0;

        private const int FirTaps = 641;
        private const int FirDelay = (FirTaps - 1) / 2;

        private readonly double _sourceRate;
        private readonly bool _routeA;
        private readonly bool _routeB;
        private readonly double _ratio;      // device frames per source sample
        private readonly float[] _left;      // the ring (frames)
        private readonly float[] _right;
        private readonly int _capacity;
        private int _head;                   // read position
        private int _count;                  // valid frames
        private readonly object _gate = new object();

        private double _level;
        private long _framesWritten;
        private long _framesPlayed;
        private long _underruns;
        private long _overruns;

        // resampler state (source stream)
        private double[] _fir;
        private double[] _firHistory;        // the carried tail (FirTaps-1), A
        private double[] _firHistoryB;       // the carried tail, B
        private double _upCarryA;            // the previous chunk's last sample
        private double _upCarryB;
        private long _sourceSeen;            // total source samples accepted
        private long _outEmitted;            // total device frames emitted

        // the R215a-law scratches (exact-length-or-reallocate)
        private double[] _normA;
        private double[] _normB;
        private double[] _filterA;
        private double[] _filterB;

        /// <summary>Build the engine for one stream. The level is a
        /// multiplier (1.0 = 100 %; the UI's percent / 100) and may be
        /// changed live mid-stream (it applies to subsequent writes).</summary>
        public SpeakerEngine(double sourceRateHz, bool routeA, bool routeB,
            double level, int ringFrames)
        {
            if (sourceRateHz <= 0)
            {
                throw new ArgumentException("The source sample rate must be positive, got " +
                    sourceRateHz.ToString("0.###", CultureInfo.InvariantCulture) + ".");
            }
            if (sourceRateHz > MaxSourceRateHz)
            {
                throw new ArgumentException("The speaker audition supports source rates up to " +
                    ((int)MaxSourceRateHz).ToString(CultureInfo.InvariantCulture) +
                    " S/s (the PC DAC resamples through a " +
                    ((int)FirCutoffHz).ToString(CultureInfo.InvariantCulture) +
                    " Hz anti-alias FIR); above it the audible content is empty physics - " +
                    "the chart is the preview.");
            }
            if (level < 0.0 || level > 4.0)
            {
                throw new ArgumentException("The speaker level must sit in [0, 4] " +
                    "(0..400 %), got " + level.ToString(CultureInfo.InvariantCulture) + ".");
            }
            if (ringFrames < 100)
            {
                throw new ArgumentException("The speaker ring needs at least 100 frames.");
            }
            if (!routeA && !routeB)
            {
                throw new ArgumentException("At least one channel must be routed " +
                    "(AO1 -> left, AO2 -> right).");
            }
            _sourceRate = sourceRateHz;
            _routeA = routeA;
            _routeB = routeB;
            _level = level;
            _ratio = (double)DeviceRateHz / sourceRateHz;
            _capacity = ringFrames;
            _left = new float[ringFrames];
            _right = new float[ringFrames];
            if (sourceRateHz > DeviceRateHz)
            {
                _fir = FirDesign.LowPass(FirTaps, FirCutoffHz, sourceRateHz,
                    WindowKind.Hann);
                _firHistory = new double[FirTaps - 1];
                _firHistoryB = new double[FirTaps - 1];
            }
        }

        /// <summary>Total device frames pushed by the writer.</summary>
        public long FramesWritten { get { lock (_gate) { return _framesWritten; } } }

        /// <summary>Total device frames pulled by the reader.</summary>
        public long FramesPlayed { get { lock (_gate) { return _framesPlayed; } } }

        /// <summary>Read calls that hit an empty/partial ring.</summary>
        public long Underruns { get { lock (_gate) { return _underruns; } } }

        /// <summary>R669 (SL-21): the worst-case suppression, in dB, of
        /// the first spectral image a source-rate component can leave in
        /// the 48 kS/s output under linear interpolation — evaluated at
        /// the hardest in-band case, a component just under the source's
        /// own Nyquist, whose image lands just above it. Zero means the
        /// path does not interpolate (passthrough or the FIR). The
        /// number is a property of the RATIO alone, so it is honest
        /// before a single sample arrives.</summary>
        public double ImageSuppressionDb
        {
            get { return _ratio > 1.0 ? ImageSuppressionForRatio(_ratio) : 0.0; }
        }

        /// <summary>R669 (SL-21): how far the SAME worst-case component
        /// is pulled down by the interpolator's own droop. Reported
        /// beside the image because the two together are the audition's
        /// real error budget: the wanted tone loses this much while the
        /// artifact keeps most of what it had.</summary>
        public double PassbandDroopDb
        {
            get { return _ratio > 1.0 ? DroopForRatio(_ratio) : 0.0; }
        }

        /// <summary>The triangular (linear-interpolation) kernel's
        /// magnitude response at frequency f, for a source rate fs: the
        /// Dirichlet-squared form, NOT the continuous sinc^2
        /// approximation — at the ratios this engine actually runs the
        /// two differ by several dB, and the comment this round deleted
        /// was wrong by more than that.</summary>
        private static double TriangleResponse(double f, double sourceRateHz, double ratio)
        {
            double theta = Math.PI * f / (sourceRateHz * ratio);   // f / deviceRate
            if (Math.Abs(Math.Sin(theta)) < 1e-15) return 1.0;
            double num = Math.Sin(theta * ratio);
            double den = ratio * Math.Sin(theta);
            double h = num / den;
            return h * h;
        }

        private static double ImageSuppressionForRatio(double ratio)
        {
            // the worst in-band pair: a component at 0.4375 x fs (the
            // measured case) and its image at fs - that.
            double fs = 1.0;                    // normalized source rate
            double tone = 0.4375 * fs;
            double image = fs - tone;
            double ht = TriangleResponse(tone, fs, ratio);
            double hi = TriangleResponse(image, fs, ratio);
            if (hi <= 0) return 0.0;
            // TriangleResponse already returns the MAGNITUDE (a triangle
            // is two rects convolved, so its transform is the Dirichlet
            // ratio SQUARED) — taking a square root here would report
            // exactly half the real number of dB.
            return 20.0 * Math.Log10(ht / hi);
        }

        private static double DroopForRatio(double ratio)
        {
            double h = TriangleResponse(0.4375, 1.0, ratio);
            return 20.0 * Math.Log10(h);
        }

        /// <summary>Frames dropped from a full ring (drop-oldest).</summary>
        public long Overruns { get { lock (_gate) { return _overruns; } } }

        /// <summary>The source stream's sample rate.</summary>

        /// <summary>The live level multiplier (0..4). UI-thread property:
        /// applied at WRITE time, so a mid-stream change lands on the
        /// next chunk (never on frames already in the ring).</summary>
        public double Level
        {
            get { return _level; }
            set
            {
                if (value < 0.0 || value > 4.0)
                {
                    throw new ArgumentException("The speaker level must sit in [0, 4].");
                }
                _level = value;
            }
        }

        /// <summary>One play tick's push. A null channel is that side's
        /// honest silence (a single-channel recipe with AO2 ticked);
        /// unrouted channels are ignored; both routed channels null is a
        /// refusal (nothing to write).</summary>
        public void WriteChunk(double[] channelA, double[] channelB)
        {
            double[] a = _routeA ? channelA : null;
            double[] b = _routeB ? channelB : null;
            if (a == null && b == null)
            {
                throw new ArgumentException("At least one routed channel must " +
                    "carry samples (AO1 -> left, AO2 -> right).");
            }
            if (a != null && b != null && a.Length != b.Length)
            {
                throw new ArgumentException("The two chunks must be the same length (" +
                    a.Length.ToString(CultureInfo.InvariantCulture) + " vs " +
                    b.Length.ToString(CultureInfo.InvariantCulture) + ").");
            }
            int n = a != null ? a.Length : b.Length;

            lock (_gate)
            {
                if (_ratio == 1.0)
                {
                    for (int i = 0; i < n; i++)
                    {
                        AppendFrame(
                            a != null ? _level * (a[i] / FullScaleVolts) : 0.0,
                            b != null ? _level * (b[i] / FullScaleVolts) : 0.0);
                    }
                    _sourceSeen += n;
                    _outEmitted += n;
                }
                else
                {
                    // scale FIRST (the mirror: level x volts/FS feeds the
                    // resampler; the clamp is the ring's business)
                    Normalize(a, ref _normA);
                    Normalize(b, ref _normB);
                    long bound = n > 0
                        ? (long)Math.Floor((_sourceSeen + n - 1) * _ratio) + 1
                        : _outEmitted;
                    if (_ratio > 1.0)
                    {
                        while (_outEmitted < bound)
                        {
                            double s = _outEmitted / _ratio;   // absolute source pos
                            long i0 = (long)Math.Floor(s);
                            double frac = s - i0;
                            AppendFrame(
                                InterpRaw(_normA, _upCarryA, i0 - _sourceSeen, frac),
                                InterpRaw(_normB, _upCarryB, i0 - _sourceSeen, frac));
                            _outEmitted++;
                        }
                        if (_normA != null && _normA.Length > 0) _upCarryA = _normA[_normA.Length - 1];
                        if (_normB != null && _normB.Length > 0) _upCarryB = _normB[_normB.Length - 1];
                        _sourceSeen += n;
                    }
                    else
                    {
                        FilterBlock(_normA, _firHistory, ref _filterA);
                        FilterBlock(_normB, _firHistoryB, ref _filterB);
                        while (_outEmitted < bound)
                        {
                            double s = _outEmitted / _ratio;
                            // emit only once the whole centered window (and
                            // the interpolation's upper neighbour) arrived
                            if (Math.Ceiling(s) + FirDelay > _sourceSeen + n - 1) break;
                            long i0 = (long)Math.Floor(s);
                            double frac = s - i0;
                            AppendFrame(
                                InterpBlock(_filterA, i0 - _sourceSeen, frac),
                                InterpBlock(_filterB, i0 - _sourceSeen, frac));
                            _outEmitted++;
                        }
                        _sourceSeen += n;
                    }
                }
                _framesWritten = _outEmitted;
            }
        }

        /// <summary>End a finite stream: zero-pad the FIR's tail and emit
        /// the remaining frames so the run lands on the contract's exact
        /// length. Meaningful only when downsampling (a continuous stream
        /// never flushes — the tail carries into the next chunk).</summary>
        public void Flush()
        {
            if (_fir == null) return;
            lock (_gate)
            {
                long total = _sourceSeen;
                if (total <= 0) return;
                long bound = (long)Math.Floor((total - 1) * _ratio) + 1;
                while (_outEmitted < bound)
                {
                    double s = _outEmitted / _ratio;
                    long i0 = (long)Math.Floor(s);
                    double frac = s - i0;
                    double la = TailValue(_firHistory, total, i0);
                    double ra = TailValue(_firHistoryB, total, i0);
                    if (frac > 0 && i0 + 1 <= total - 1)
                    {
                        double la1 = TailValue(_firHistory, total, i0 + 1);
                        double ra1 = TailValue(_firHistoryB, total, i0 + 1);
                        la += (la1 - la) * frac;
                        ra += (ra1 - ra) * frac;
                    }
                    AppendFrame(la, ra);
                    _outEmitted++;
                }
                _framesWritten = _outEmitted;
            }
        }

        /// <summary>The device pump's pull: fills buffer[2*frames] with
        /// interleaved L/R shorts; a deficit zero-fills and counts ONE
        /// underrun. Returns the frames actually available.</summary>
        public int ReadInterleaved(short[] buffer, int frames)
        {
            if (buffer == null) throw new ArgumentNullException("buffer");
            if (frames < 0) throw new ArgumentOutOfRangeException("frames");
            if (buffer.Length < frames * 2)
            {
                throw new ArgumentException("The buffer needs 2 x frames shorts.");
            }
            lock (_gate)
            {
                int got = Math.Min(frames, _count);
                for (int m = 0; m < frames; m++)
                {
                    int slot = (_head + m) % _capacity;
                    bool live = m < got;
                    buffer[2 * m] = ToShort(live ? _left[slot] : 0f);
                    buffer[2 * m + 1] = ToShort(live ? _right[slot] : 0f);
                }
                if (got < frames) _underruns++;
                _head = (_head + got) % _capacity;
                _count -= got;
                _framesPlayed += got;
                return got;
            }
        }

        /// <summary>Clear the ring and every counter (a fresh run on the
        /// same routing).</summary>
        public void Reset()
        {
            lock (_gate)
            {
                _head = 0;
                _count = 0;
                _framesWritten = 0;
                _framesPlayed = 0;
                _underruns = 0;
                _overruns = 0;
                _sourceSeen = 0;
                _outEmitted = 0;
                _upCarryA = 0;
                _upCarryB = 0;
                if (_firHistory != null)
                {
                    for (int i = 0; i < _firHistory.Length; i++) _firHistory[i] = 0;
                    for (int i = 0; i < _firHistoryB.Length; i++) _firHistoryB[i] = 0;
                }
            }
        }

        // ------------------------------------------------------------------
        // internals
        // ------------------------------------------------------------------
        private void Normalize(double[] chunk, ref double[] scratch)
        {
            if (chunk == null)
            {
                scratch = null;
                return;
            }
            if (scratch == null || scratch.Length != chunk.Length)
            {
                scratch = new double[chunk.Length];
            }
            for (int i = 0; i < chunk.Length; i++)
            {
                scratch[i] = _level * (chunk[i] / FullScaleVolts);
            }
        }

        private void AppendFrame(double la, double ra)
        {
            if (_count == _capacity)
            {
                // drop-oldest: never block the writer (the UI thread)
                _head = (_head + 1) % _capacity;
                _count--;
                _overruns++;
            }
            int slot = (_head + _count) % _capacity;
            _left[slot] = Clamp(la);
            _right[slot] = Clamp(ra);
            _count++;
        }

        private static float Clamp(double v)
        {
            if (v > 1.0) return 1f;
            if (v < -1.0) return -1f;
            return (float)v;
        }

        private static short ToShort(float value)
        {
            if (value > 1f) value = 1f;
            if (value < -1f) value = -1f;
            return (short)Math.Round(value * 32767.0);
        }

        /// <summary>Linear interpolation over the raw normalized stream:
        /// local index i lives in the current chunk; -1 is the carried
        /// last sample of the previous chunk.</summary>
        private static double InterpRaw(double[] chunk, double carry, long i, double frac)
        {
            if (chunk == null) return 0.0;
            double v0 = i < 0 ? carry
                : i < chunk.Length ? chunk[i] : carry;
            double v1 = i + 1 < 0 ? carry
                : i + 1 < chunk.Length ? chunk[i + 1] : v0;
            return v0 + (v1 - v0) * frac;
        }

        /// <summary>Linear interpolation over the filtered block; the
        /// emit guard keeps both neighbours inside the block, so the
        /// clamps are a safety net only.</summary>
        private static double InterpBlock(double[] block, long i, double frac)
        {
            if (block == null) return 0.0;
            if (i < 0) i = 0;
            double v0 = i < block.Length ? block[i] : 0.0;
            double v1 = i + 1 < block.Length ? block[i + 1] : v0;
            return v0 + (v1 - v0) * frac;
        }

        /// <summary>The flush's tail value: the centered FIR evaluated at
        /// absolute source index i, reading only the carried history and
        /// implicit zeros past the stream's end.</summary>
        private double TailValue(double[] history, long total, long i)
        {
            if (history == null) return 0.0;
            int hist = history.Length;          // FirTaps - 1
            long windowStart = total - hist;    // history[0] == X(windowStart)
            double acc = 0;
            for (int k = 0; k < FirTaps; k++)
            {
                long j = i - FirDelay + k;      // absolute source index
                double x;
                if (j < total - hist)
                {
                    x = 0.0;   // before the carried window: unreachable (the
                               // emit guard stopped there) — zero is safe
                }
                else if (j > total - 1)
                {
                    x = 0.0;   // past the end: the flush's zero padding
                }
                else
                {
                    x = history[j - windowStart];
                }
                acc += _fir[k] * x;
            }
            return acc;
        }

        /// <summary>The centered FIR over one chunk: history (carried
        /// tail) + chunk, zeros implicit past the chunk. Writes the
        /// chunk-length block of filtered values (aligned with the
        /// chunk's own indices) into the scratch and carries the history
        /// forward. A null channel leaves the scratch null (that side is
        /// silent).</summary>
        private void FilterBlock(double[] chunk, double[] history, ref double[] scratch)
        {
            if (chunk == null)
            {
                scratch = null;
                return;
            }
            int n = chunk.Length;
            if (scratch == null || scratch.Length != n)
            {
                scratch = new double[n];
            }
            int hist = history.Length;          // FirTaps - 1
            for (int i = 0; i < n; i++)
            {
                // centered: filtered[i] = sum h[k] * x[i - FirDelay + k]
                double acc = 0;
                for (int k = 0; k < FirTaps; k++)
                {
                    int j = i - FirDelay + k;    // index into history|chunk
                    double x;
                    if (j < 0)
                    {
                        x = j + hist >= 0 ? history[j + hist] : 0.0;
                    }
                    else if (j < n)
                    {
                        x = chunk[j];
                    }
                    else
                    {
                        x = 0.0;   // past the chunk: the next chunk's data (the
                                   // emit guard never lets a mid-stream frame
                                   // read here; the flush reads the history)
                    }
                    acc += _fir[k] * x;
                }
                scratch[i] = acc;
            }
            // carry the last hist samples of (history|chunk) forward
            for (int i = 0; i < hist; i++)
            {
                long j = (long)n - hist + i;    // index into history|chunk
                history[i] = j < 0 ? history[j + hist]
                    : (j < n ? chunk[j] : 0.0);
            }
        }
    }
}
