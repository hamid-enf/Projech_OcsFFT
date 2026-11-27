// =====================================================================
// ENF OcsFFT — Core / Fft / WindowFunctions.cs
// ---------------------------------------------------------------------------
// Analysis windows — the FFTA window family (Rect / Hann / Hamming /
// Blackman-Harris / Flat-Top), matching the FftaCapabilities catalogue
// entry "Windows". PERIODIC (DFT-adjusted, N-point) forms are used, as
// standard for block spectral analysis:
//
//     w[n] = c0 + c1·cos(2πn/N) + c2·cos(4πn/N) + …
//
// Coefficients are stored SIGNED (the flat-top's 5th term is POSITIVE,
// the published SRS-1/D'Antona form — MathWorks flattopwin and scipy
// both ship a0 - a1·cos + a2·cos - a3·cos + a4·cos).
//
// R274 (his from-scratch audit verdict: «شاید یک باگ کوچیکی یک جایی
// مخفی شده باشه» — it was, exactly here): the R20-era code carried the
// 5th term NEGATIVE, and the R95 accuracy audit accepted it because it
// measured ±0.005 dB flatness across a half bin — BETTER than the
// published form's -0.0098 dB. But flatness cannot discriminate the two
// signs (both are < 0.01 dB); the FAR SKIRT can, and only the published
// +a4 form has the designed -90s dB sidelobes. The negative sign leaves
// a negative edge pedestal (w[0] = -0.0143) whose leakage skirt caps
// any power-ratio SNR at ~49 dB (mirror_r274 part B: the two variants
// measure 87.2 vs 48.7 dB on the same off-bin tone — 38 dB apart), and
// his R273 bench caught it live: the FlatTop window read 46 bit-class
// dB while its Hann/Blackman/BH/Kaiser siblings sat on the 49-51 dB
// plateau. One character, hidden since R20, laundered by a flatness-only
// audit; the R273 invariance mirror also modelled the wrong sign, so
// the round's own proof never covered the shipped window.
//
// Coherent gain (CG = mean of the window over one period = c0) is
// exposed so amplitude readings stay calibrated after windowing: the
// analyzer divides the single-sided magnitudes by CG.
// =====================================================================

using System;
using System.Globalization;   // GPT-F11: the validator's own error text names its numbers

// تابعِ پنجره — فارسی
namespace Enf.OcsFFT.Core.Fft
{
    /// <summary>Analysis window kinds — the COMPLETE FFTA family (R240):
    /// Rect / Hann / Hamming / 3-term Blackman / Flat-Top / Kaiser(beta) /
    /// Gaussian(sigma), plus the C# EXTRA Blackman-Harris-4 (FFTA has no
    /// counterpart — the documented divergence, kept: it is a classic).
    /// The first five keep their order (index stability: UI chips and
    /// serialized state address them positionally).</summary>
    public enum WindowKind
    {
        Rect,
        Hann,
        Hamming,
        BlackmanHarris,
        FlatTop,
        /// <summary>R240: FFTA's 3-term Blackman (0.42/0.5/0.08).</summary>
        Blackman,
        /// <summary>R240: FFTA's parametric Kaiser (symmetric I0 form).</summary>
        Kaiser,
        /// <summary>R240: FFTA's parametric Gaussian (sigma*centre form).</summary>
        Gaussian
    }

    /// <summary>R240: the parameters of the parametric windows (FFTA's
    /// FFTA_WindowConfig). null means the defaults (beta 8.6, sigma 0.5 —
    /// FFTA documents beta "common values: 5..14", sigma "typical:
    /// 0.3..0.5"; the defaults sit mid-range).</summary>
    public sealed class WindowParams
    {
        /// <summary>Kaiser's beta (sidelobe control). Default 8.6.</summary>
        public double KaiserBeta = 8.6;
        /// <summary>Gaussian's sigma, in units of the half-window. Default 0.5.</summary>
        public double GaussianSigma = 0.5;

        /// <summary>The defaults (beta 8.6, sigma 0.5).</summary>
        public static WindowParams Default
        {
            get { return new WindowParams(); }
        }

        /// <summary>Validate + clamp into the honest ranges (beta 0..30,
        /// sigma 0.01..1; outside -> clamped, never thrown: a window the
        /// user can dial is a window we can draw).</summary>
        public void Clamp()
        {
            if (double.IsNaN(KaiserBeta) || KaiserBeta < 0) KaiserBeta = 0;
            if (KaiserBeta > 30) KaiserBeta = 30;
            if (double.IsNaN(GaussianSigma) || GaussianSigma < 0.01) GaussianSigma = 0.01;
            if (GaussianSigma > 1) GaussianSigma = 1;
        }
    }

    public static class WindowFunctions
    {
        // GPT-F11 (the report's custom-window item): the coherent-gain
        // floor for a CUSTOM window — below it the window cannot carry
        // coherent-gain amplitude metrology (amp = mag / cg explodes or
        // nulls). The number is honest: 1e-12 sits TEN ORDERS below the
        // smallest legitimate shape the family can express (the Gaussian
        // at its clamped sigma floor of 0.01 reads a mean of ~1e-2), so
        // nothing dialable or publishable is refused by it.
        public const double CustomWindowMinCoherentGain = 1e-12;

        // R282as (the debuggers' verdict, agent C F-10): the coefficient
        // arrays are IMMUTABLE CONSTANTS — the old per-call `new[]` made
        // every Value() evaluation allocate (EnbwBins walks Value per
        // sample: 5.24 MB of Gen0 garbage per live frame at a 131072
        // block — the exact storm the gen0 census was reading; CoherentGain
        // and Compensate walked it too). Read-only by law — every caller
        // only reads.
        private static readonly double[] CoeffRect = { 1.0 };
        private static readonly double[] CoeffHann = { 0.5, -0.5 };
        private static readonly double[] CoeffHamming = { 0.54, -0.46 };
        private static readonly double[] CoeffBlackmanHarris = { 0.35875, -0.48829, 0.14128, -0.01168 };
        private static readonly double[] CoeffFlatTop = { 0.21557895, -0.41663158, 0.277263158, -0.083578947, 0.006947368 };
        private static readonly double[] CoeffBlackman = { 0.42, -0.5, 0.08 };

        /// <summary>
        /// Signed cosine coefficients of the periodic window: c0 is the
        /// coherent gain, c_k multiplies cos(2πkn/N).
        /// </summary>
        public static double[] Coefficients(WindowKind kind)
        {
            switch (kind)
            {
                case WindowKind.Hann:
                    return CoeffHann;
                case WindowKind.Hamming:
                    return CoeffHamming;
                case WindowKind.BlackmanHarris:
                    // Four-term Blackman-Harris (min-sidelobe classic), -92 dB.
                    // R95 accuracy audit: c0 is the PUBLISHED table value
                    // 0.35875 (Heinzel et al.) — the R20-era 0.35871 matched
                    // no published source (a transcription slip worth
                    // 0.0001 dB; found by the stage-8.6 coefficient audit).
                    return CoeffBlackmanHarris;
                case WindowKind.FlatTop:
                    // Five-term flat-top: < 0.01 dB scalloping, -90s dB
                    // sidelobes. The 5th term is POSITIVE — the published
                    // SRS-1/D'Antona sign (see the file header for the R274
                    // history; the negative sign cost 38 dB of skirt).
                    return CoeffFlatTop;
                case WindowKind.Blackman:
                    // R240: FFTA's 3-term Blackman (0.42 / 0.5 / 0.08).
                    return CoeffBlackman;
                case WindowKind.Kaiser:
                case WindowKind.Gaussian:
                    // The parametric windows are NOT cosine series — their
                    // coherent gain depends on N and beta/sigma. Use the
                    // N-aware overloads; a wrong constant here would
                    // silently miscalibrate every amplitude reading.
                    throw new ArgumentException(
                        "The " + kind + " window has no cosine coefficients — use CoherentGain(kind, N, params).");
                default:
                    return CoeffRect;
            }
        }

        /// <summary>Coherent gain (mean window value over one period) = c0.
        /// Cosine kinds only — the parametric windows depend on N.</summary>
        public static double CoherentGain(WindowKind kind)
        {
            return Coefficients(kind)[0];
        }

        // ==================================================================
        // R240: THE PARAMETRIC HALF OF THE FAMILY (FFTA formula-exact).
        //
        // NOTE the honest divergence inside the family: the cosine windows
        // are PERIODIC (the N-point DFT-adjusted form, w[N]=w[0] extended)
        // while FFTA's Kaiser and Gaussian are SYMMETRIC over N-1 (the
        // classic filter-design forms, w[0]=w[N-1] at the taper ends). The
        // C# engine keeps FFTA's exact formulas — equivalence first.
        // ==================================================================

        /// <summary>The Numerical-Recipes I0 approximation FFTA uses, in
        /// double (relative error ~1e-7 — a window shape does not need
        /// more, and it matches the library bit-for-bit in spirit).</summary>
        public static double BesselI0(double x)
        {
            double ax = Math.Abs(x);
            if (ax < 3.75)
            {
                double y = x / 3.75;
                y *= y;
                return 1.0 + y * (3.5156229 + y * (3.0899424 + y * (1.2067492 +
                       y * (0.2659732 + y * (0.0360768 + y * 0.0045813)))));
            }
            double t = 3.75 / ax;
            return (Math.Exp(ax) / Math.Sqrt(ax)) *
                   (0.39894228 + t * (0.01328592 + t * (0.00225319 +
                   t * (-0.00157565 + t * (0.00916281 + t * (-0.02057706 +
                   t * (0.02635537 + t * (-0.01647633 + t * 0.00392377))))))));
        }

        private static double ParametricValue(WindowKind kind, int index, int blockLength, WindowParams wp)
        {
            double beta = wp != null ? wp.KaiserBeta : 8.6;
            double sigma = wp != null ? wp.GaussianSigma : 0.5;
            if (kind == WindowKind.Kaiser)
            {
                // FFTA's exact form: r = 2n/(N-1) - 1, I0(beta*sqrt(1-r^2))/I0(beta).
                double r = blockLength > 1 ? 2.0 * index / (blockLength - 1.0) - 1.0 : 0.0;
                double arg = beta * Math.Sqrt(Math.Max(0.0, 1.0 - r * r));
                return BesselI0(arg) / BesselI0(beta);
            }
            if (kind == WindowKind.Gaussian)
            {
                // FFTA's exact form: sigma*centre denominator, centre = (N-1)/2.
                double centre = (blockLength - 1) * 0.5;
                double denom = sigma * centre;
                if (denom <= 0.0) return 1.0;
                double z = (index - centre) / denom;
                return Math.Exp(-0.5 * z * z);
            }
            return 1.0;
        }

        /// <summary>One window value (any kind; the parametric kinds take
        /// their parameters, null = defaults).</summary>
        public static double Value(WindowKind kind, int index, int blockLength, WindowParams wp)
        {
            if (kind == WindowKind.Kaiser || kind == WindowKind.Gaussian)
            {
                return ParametricValue(kind, index, blockLength, wp);
            }
            return Value(kind, index, blockLength);
        }

        /// <summary>The window series as an array (any kind).</summary>
        public static double[] Generate(WindowKind kind, int blockLength, WindowParams wp)
        {
            if (blockLength < 1) throw new ArgumentOutOfRangeException("blockLength");
            double[] w = new double[blockLength];
            for (int i = 0; i < blockLength; i++)
            {
                w[i] = Value(kind, i, blockLength, wp);
            }
            return w;
        }

        /// <summary>Coherent gain of ANY window at block length N: the exact
        /// c0 for the cosine family (bit-stable with the goldens), the
        /// numeric mean for the parametric kinds (FFTA computes the mean
        /// numerically for every kind — here c0 IS the mean, in exact
        /// arithmetic, for the periodic cosine forms).</summary>
        public static double CoherentGain(WindowKind kind, int blockLength, WindowParams wp)
        {
            if (kind != WindowKind.Kaiser && kind != WindowKind.Gaussian)
            {
                return Coefficients(kind)[0];
            }
            // R282as (agent C F-10): the mean rides the cache's own sum —
            // one O(1) read instead of a per-sample ParametricValue walk
            // (bit-identical: the cache builds with Value itself, in index
            // order, exactly the loop this replaces).
            return CachedKernelEntry(kind, blockLength, wp).SumW / blockLength;
        }

        /// <summary>GPT-F11 (the report's custom-window item): validate a
        /// caller-supplied custom window and return its coherent gain —
        /// the ONE boundary both STFT halves (the batch analyzer and the
        /// live streamer) share. The old shape copied the coefficients
        /// and divided by N with NO checks: an all-zero window made the
        /// gain 0 (amp = mag/0 = +Inf or NaN), a NaN coefficient made
        /// EVERY amplitude NaN — and the dB loop's 'amp &gt; 0' quietly
        /// turned both into the DISPLAY FLOOR, an error masquerading as a
        /// very weak signal (the report's exact catch). THE LAW: every
        /// coefficient must be finite; the sum (hence the gain) must be
        /// finite; and the gain must exceed CustomWindowMinCoherentGain —
        /// a mean-zero window (a high-pass custom kernel) cannot carry
        /// coherent-gain amplitude metrology at all (it needs an
        /// energy/ENBW normalization, a DIFFERENT semantics), and a
        /// non-positive mean inverts or nulls every amplitude. Rejected
        /// BEFORE any window state is built — the previous valid window
        /// keeps running.</summary>
        public static double ValidateCustomWindow(double[] customWindow, int blockLength)
        {
            if (customWindow == null) throw new ArgumentNullException("customWindow");
            if (blockLength < 1) throw new ArgumentOutOfRangeException("blockLength");
            if (customWindow.Length < blockLength)
            {
                throw new ArgumentException("The custom window must hold fftSize samples.");
            }
            double sum = 0;
            for (int i = 0; i < blockLength; i++)
            {
                double v = customWindow[i];
                if (double.IsNaN(v) || double.IsInfinity(v))
                {
                    throw new ArgumentException("The custom window holds a non-finite coefficient at index "
                        + i.ToString(CultureInfo.InvariantCulture) + " — NaN/Inf are not window shapes (GPT-F11).");
                }
                sum += v;
            }
            if (double.IsNaN(sum) || double.IsInfinity(sum))
            {
                throw new ArgumentException("The custom window's coefficient sum is non-finite — its coherent gain cannot exist (GPT-F11).");
            }
            double cg = sum / blockLength;
            if (cg <= CustomWindowMinCoherentGain)
            {
                throw new ArgumentException("The custom window's coherent gain is "
                    + cg.ToString("G", CultureInfo.InvariantCulture)
                    + " — coherent-gain amplitude metrology cannot carry it (a mean-zero window such as a high-pass kernel needs an energy/ENBW normalization, a different semantics; a non-positive mean inverts or nulls every amplitude — GPT-F11).");
            }
            return cg;
        }

        /// <summary>The EQUIVALENT NOISE BANDWIDTH in bins (FFTA's exact
        /// definition): N*sum(w^2)/sum(w)^2. Hann is exactly 1.5, Rect
        /// exactly 1.0 — the published table values (Heinzel et al.),
        /// which the mirror pins for the whole fixed family.</summary>
        /// <summary>S14-03 (the V2 audit's lobe item): the main lobe's
        /// HALF-WIDTH in bins for the exclusion guards of the distortion
        /// family (THD+N/SINAD/SFDR/IMD/SNR). The cosine-sum windows are
        /// EXACT on a bin-centered tone (a K-term window's DTFT samples
        /// vanish beyond +/-(K-1) bins), so these widths carry the whole
        /// lobe and nothing else: Rect 1, Hann 2, Hamming 2, Blackman 3,
        /// BlackmanHarris 4, FlatTop 5. The parametric windows take the
        /// audit's own formulas: Kaiser ceil(beta/pi)+1, Gaussian
        /// ceil(3*sigma)+1 (a conservative bound — the Gaussian response
        /// is itself Gaussian, no exact zeros). The old guards excluded a
        /// FIXED +/-2: a Blackman-Harris or FlatTop analysis leaked its
        /// own signal lobe into "noise+distortion" (the audit's table:
        /// an ideal tone read THD+N -27.3 dB (BH) / -13.8 dB (FlatTop)).</summary>
        public static int MainLobeHalfWidthBins(WindowKind kind, WindowParams wp)
        {
            switch (kind)
            {
                case WindowKind.Rect: return 1;
                case WindowKind.Hann: return 2;
                case WindowKind.Hamming: return 2;
                case WindowKind.Blackman: return 3;
                case WindowKind.BlackmanHarris: return 4;
                case WindowKind.FlatTop: return 5;
                case WindowKind.Kaiser:
                    return (int)Math.Ceiling((wp ?? WindowParams.Default).KaiserBeta
                        / Math.PI) + 1;
                case WindowKind.Gaussian:
                    return (int)Math.Ceiling(3.0 * (wp ?? WindowParams.Default).GaussianSigma) + 1;
                default: return 2;
            }
        }

        public static double EnbwBins(WindowKind kind, int blockLength, WindowParams wp)
        {
            if (blockLength < 1) throw new ArgumentOutOfRangeException("blockLength");
            // R282as (agent C F-10): the sums ride the kernel cache — one
            // O(1) read instead of the per-sample Value walk (every Value
            // on the cosine path allocated a fresh coefficient array:
            // 5.24 MB of Gen0 per live frame at a 131072 block. Bit-
            // identical: the cache builds with Value itself and both sums
            // accumulate in index order, exactly the loop this replaces).
            CachedWindowKernel entry = CachedKernelEntry(kind, blockLength, wp);
            double sum = entry.SumW, sumSq = entry.SumWSq;
            if (sum == 0.0) throw new InvalidOperationException("The window integrates to zero — ENBW is undefined.");
            return (blockLength * sumSq) / (sum * sum);
        }

        /// <summary>
        /// One window value (periodic form): kind, sample index, block length.
        /// </summary>
        public static double Value(WindowKind kind, int index, int blockLength)
        {
            double[] c = Coefficients(kind);
            double x = 2.0 * Math.PI * index / blockLength;
            double w = c[0];
            for (int k = 1; k < c.Length; k++)
            {
                w += c[k] * Math.Cos(k * x);
            }
            return w;
        }

        /// <summary>R107 (S17c2-04, his V2 audit): the SYMMETRIC window —
        /// the same cos series at 2*pi*index/(blockLength-1), the
        /// linear-phase/FIR-design convention (the periodic Value above,
        /// 2*pi*index/blockLength, is the spectral-ANALYSIS convention).
        /// Symmetric by construction: w[0] = w[N-1] = the sum of the
        /// coefficients; a length of 1 is the constant 1.</summary>
        public static double SymmetricValue(WindowKind kind, int index, int blockLength)
        {
            if (blockLength <= 1) return 1.0;
            double[] c = Coefficients(kind);
            double x = 2.0 * Math.PI * index / (blockLength - 1);
            double w = c[0];
            for (int k = 1; k < c.Length; k++)
            {
                w += c[k] * Math.Cos(k * x);
            }
            return w;
        }

        /// <summary>
        /// Apply the window to a copy of the samples (the input array is
        /// never modified). Length must be a power of two (the analysis
        /// block length).
        /// </summary>
        public static double[] Apply(WindowKind kind, double[] samples)
        {
            return Apply(kind, samples, null);
        }

        // ==============================================================
        // R282aq (the analyzer GC-diet — THE KERNEL CACHE): Apply used to
        // recompute Value per sample on EVERY call — a live frame paid the
        // full cos series (or, under Kaiser, a Bessel I0 series PER
        // SAMPLE) 4x a second for a kernel that never changes between
        // frames. The cache keeps the last few kernels keyed by their
        // EXACT identity (kind, length, and the EFFECTIVE parametric
        // values — null wp means 8.6 / 0.5, ParametricValue's own
        // defaults, so a null-wp frame and an explicit 8.6/0.5 frame share
        // one kernel honestly). Bit-identical by construction: the cache
        // builds every kernel with Value itself; a cache miss and a hit
        // produce the same bits. Lock-guarded (the worker threads), MRU
        // to front, capacity 6 (one per live block size in flight); the
        // returned arrays are READ-ONLY by law — Apply only multiplies.
        // ==============================================================
        private sealed class CachedWindowKernel
        {
            public WindowKind Kind;
            public int Length;
            public double KaiserBeta;      // the EFFECTIVE beta (null wp = 8.6)
            public double GaussianSigma;   // the EFFECTIVE sigma (null wp = 0.5)
            public double[] Kernel;
            // R282as (agent C F-10): the kernel's own sums — EnbwBins and
            // CoherentGain read these instead of re-walking the samples.
            public double SumW;
            public double SumWSq;
        }

        private const int KernelCacheCapacity = 6;
        private static readonly object KernelCacheGate = new object();
        private static readonly CachedWindowKernel[] KernelCache =
            new CachedWindowKernel[KernelCacheCapacity];

        private static double[] CachedKernel(WindowKind kind, int length, WindowParams wp)
        {
            return CachedKernelEntry(kind, length, wp).Kernel;
        }

        /// <summary>R282as (agent C F-10): the entry-returning core — the
        /// kernel's own sums (SumW/SumWSq) ride the cache, so EnbwBins and
        /// CoherentGain are one O(1) read; the array wrapper stays for
        /// Apply's hot multiply.</summary>
        private static CachedWindowKernel CachedKernelEntry(WindowKind kind, int length, WindowParams wp)
        {
            double beta = 0.0, sigma = 0.0;
            if (kind == WindowKind.Kaiser) beta = wp != null ? wp.KaiserBeta : 8.6;
            else if (kind == WindowKind.Gaussian) sigma = wp != null ? wp.GaussianSigma : 0.5;
            // R282as (agent B F-05): the cache's own Clamp — a caller's
            // NaN/out-of-range parameter must key (and BUILD) the clamped
            // kernel, never poison the key with a NaN that matches nothing
            // (a NaN key missed on every call and leaked an unbounded
            // stream of entries). The build uses the clamped params too,
            // so the key and the kernel can never disagree.
            WindowParams normalized = null;
            if (wp != null)
            {
                normalized = new WindowParams { KaiserBeta = wp.KaiserBeta, GaussianSigma = wp.GaussianSigma };
                normalized.Clamp();
                if (kind == WindowKind.Kaiser) beta = normalized.KaiserBeta;
                else if (kind == WindowKind.Gaussian) sigma = normalized.GaussianSigma;
            }
            lock (KernelCacheGate)
            {
                for (int i = 0; i < KernelCache.Length; i++)
                {
                    CachedWindowKernel e = KernelCache[i];
                    if (e != null && e.Kind == kind && e.Length == length
                        && e.KaiserBeta == beta && e.GaussianSigma == sigma)
                    {
                        if (i > 0)
                        {
                            Array.Copy(KernelCache, 0, KernelCache, 1, i);
                            KernelCache[0] = e;   // MRU to front
                        }
                        return e;
                    }
                }
            }
            var kernel = new double[length];
            double sumW = 0.0, sumWSq = 0.0;   // R282as: index order — bit-identical to the walks they replace
            for (int i = 0; i < length; i++)
            {
                double w = Value(kind, i, length, normalized);
                kernel[i] = w;
                sumW += w;
                sumWSq += w * w;
            }
            var entry = new CachedWindowKernel
            {
                Kind = kind,
                Length = length,
                KaiserBeta = beta,
                GaussianSigma = sigma,
                Kernel = kernel,
                SumW = sumW,
                SumWSq = sumWSq
            };
            lock (KernelCacheGate)
            {
                Array.Copy(KernelCache, 0, KernelCache, 1, KernelCacheCapacity - 1);
                KernelCache[0] = entry;
            }
            return entry;   // R282as hotfix: the entry, not the kernel —
                            // the method's return type is the ENTRY
        }

        /// <summary>R240: apply ANY window (the parametric kinds take their
        /// parameters; null = defaults).</summary>
        public static double[] Apply(WindowKind kind, double[] samples, WindowParams wp)
        {
            if (samples == null) throw new ArgumentNullException("samples");
            // R282aq: the kernel comes from the cache — one multiply per
            // sample, no per-sample special functions on the live path.
            double[] kernel = CachedKernel(kind, samples.Length, wp);
            double[] output = new double[samples.Length];
            for (int n = 0; n < samples.Length; n++)
            {
                output[n] = samples[n] * kernel[n];
            }
            return output;
        }

        /// <summary>
        /// Undo the window for DISPLAY reconstruction: frame[n] / w[n] where
        /// the window is at least <paramref name="guard"/> (0..1), and 0
        /// outside that region (the window is too small there to divide
        /// honestly — those samples are shown as 0, never extrapolated).
        /// Exact inverse of Apply inside the guard region; used by the FFT
        /// Analyzer to show the edited IFFT frame on the signal's own scale.
        /// </summary>
        public static double[] Compensate(WindowKind kind, double[] frame, double guard)
        {
            return Compensate(kind, frame, guard, null);
        }

        /// <summary>R240: undo ANY window for display reconstruction.</summary>
        public static double[] Compensate(WindowKind kind, double[] frame, double guard, WindowParams wp)
        {
            if (frame == null) throw new ArgumentNullException("frame");
            if (guard <= 0 || guard > 1) throw new ArgumentOutOfRangeException("guard");
            double[] output = new double[frame.Length];
            for (int n = 0; n < frame.Length; n++)
            {
                double w = Value(kind, n, frame.Length, wp);
                output[n] = w >= guard ? frame[n] / w : 0.0;
            }
            return output;
        }
    }
}
