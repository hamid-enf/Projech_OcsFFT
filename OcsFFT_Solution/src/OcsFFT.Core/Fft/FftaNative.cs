// =====================================================================
// ENF OcsFFT — Core / Fft / FftaNative.cs
// ---------------------------------------------------------------------------
// Stage 5.3: the native FFTA bridge. P/Invoke surface over Enf.Ffta.dll
// (built by libs/FFT_lib/build-ffta-dll.bat from the FFTA
// portable-reference sources + glue/ffta_csharp_glue.c). The glue exposes
// a flat, fully-blittable API (handles + primitives + flat arrays) so no
// FFTA struct is ever marshaled by value.
//
// Honest-availability rule: when the DLL is absent the C# mirror engine
// keeps working unchanged and the self-test reports the native section
// as SKIPPED — native results are never faked. Bit-exactness tolerances
// in FftaNativeTests were MEASURED against the reference backend (golden
// vectors, sandbox-built): spectrum agreement at the float32 rounding
// level (~1e-5 relative to the peak bin).
//
// Window mapping: FFTA's family WAS Rect/Hann/Hamming/Blackman(3-term)/
// FlatTop/Kaiser/Gaussian, and the C# engine's 4-term Blackman-Harris
// had no counterpart — requesting it threw. The v3 parity round
// (2026-11-04) took the FFTA catalogue to 44 windows, Blackman-Harris
// included at index 18, so that divergence is CLOSED: every WindowKind
// the C# engine offers now maps to a real FFTA window.
//
// The BH mapping is not a substitution-by-name. Both sides evaluate the
// same periodic cosine sum over the same signed coefficients
// {0.35875, -0.48829, 0.14128, -0.01168}; generated side by side at
// N=4096 the two windows agree to 3.1e-07 (float32 rounding), and FFTA
// measures ENBW 2.0044 against Heinzel's published 2.0044.
// =====================================================================

using System;
using System.Runtime.InteropServices;
using System.Threading;   // R682 (F11): Interlocked.Exchange — the exactly-once dispose

namespace Enf.OcsFFT.Core.Fft
{
    /// <summary>FFT engine backend inside Enf.Ffta.dll (stage 5.6).</summary>
    public enum FftaBackendKind
    {
        /// <summary>The portable reference backend (always available).</summary>
        Reference = 0,
        /// <summary>The CMSIS-DSP native-fast backend (arm_rfft_fast_f32; needs the CMSIS DLL build and fftSize >= 32).</summary>
        NativeFast = 1
    }

    /// <summary>Native FFTA bridge (P/Invoke). Check <see cref="IsAvailable"/> first.</summary>
    public static class FftaNative
    {
        private const string Dll = "Enf.Ffta.dll";
        private const int ProbeMagic = 0x41465446; // "AFFT"

        private static bool? _available;
        private static string _unavailableReason = "";
        // R61 (S13-07): the failure-retry window. A failed probe used to
        // re-probe (and throw a first-chance exception) on EVERY access;
        // the failure is now remembered for two seconds -- the storm dies
        // and a DLL built moments later is still picked up without an app
        // restart (the feature the old comment promised, kept).
        private static DateTime _lastFailedProbeUtc = DateTime.MinValue;
        private static readonly TimeSpan _failureRetryWindow = TimeSpan.FromSeconds(2);

        /// <summary>
        /// WHY the DLL is not available (stage 5.6a diagnostics): the probe
        /// exception's type + message — "" when the DLL is fine. This turns
        /// "the checkbox is grey" into an on-screen answer:
        ///   DllNotFoundException    -> no Enf.Ffta.dll next to THIS exe
        ///                               (running a different clone's build?)
        ///   BadImageFormatException -> 32/64-bit mismatch between the app
        ///                               process and the DLL build
        ///   EntryPointNotFoundException -> stale DLL (old exports).
        /// </summary>
        public static string UnavailableReason
        {
            get
            {
                if (_available != true) { bool unused = IsAvailable; }
                return _unavailableReason;
            }
        }

        /// <summary>
        /// True when Enf.Ffta.dll is loadable and answers the probe. SUCCESS
        /// is cached forever; a FAILURE is remembered for two seconds (R61:
        /// the retry window) — building the DLL and reopening the window
        /// still picks it up without an app restart, and a missing DLL no
        /// longer throws a first-chance exception on every access.
        /// </summary>
        public static bool IsAvailable
        {
            get
            {
                if (_available == true)
                {
                    return true;
                }
                // R61: inside the failure window the last answer stands --
                // no probe, no throw. The window keeps the old promise (a
                // newly built DLL is picked up on the next access past the
                // window) while the per-access DllNotFound storm dies.
                if (_available == false
                    && _lastFailedProbeUtc != DateTime.MinValue
                    && DateTime.UtcNow - _lastFailedProbeUtc < _failureRetryWindow)
                {
                    return false;
                }
                try
                {
                    if (FftaCs_Probe() == ProbeMagic)
                    {
                        _available = true;
                        _unavailableReason = "";
                    }
                    else
                    {
                        _unavailableReason = "probe answered wrong magic (stale DLL?)";
                        _available = false;
                        _lastFailedProbeUtc = DateTime.UtcNow;
                        return false;
                    }
                }
                catch (Exception ex)
                {
                    // DllNotFound (not built / different output folder),
                    // BadImageFormat (wrong bitness), EntryPointNotFound
                    // (stale DLL) — all mean: not available. Remember WHY
                    // and when; the window above decides the next retry.
                    _unavailableReason = ex.GetType().Name + ": " + ex.Message;
                    _available = false;
                    _lastFailedProbeUtc = DateTime.UtcNow;
                    return false;
                }
                return _available.Value;
            }
        }

        [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)]
        private static extern int FftaCs_Probe();

        // Stage 5.6 additions (all degrade honestly on the reference DLL).
        /// <summary>True when this DLL was built with the CMSIS-DSP backend (build-ffta-dll-cmsis.bat).</summary>
        public static bool HasCmsisBackend
        {
            get { return IsAvailable && FftaCs_HasCmsisBackend() != 0; }
        }

        /// <summary>True when this DLL was built with stage profiling on.</summary>
        public static bool HasProfiling
        {
            get { return IsAvailable && FftaCs_HasProfiling() != 0; }
        }

        /// <summary>
        /// Short build identity, e.g. "FFTA 3.0.0 | CMSIS:ON | PROFILING:ON" —
        /// the honest answer to "is the expected code really in this DLL?"
        /// (the stale-build trap). Empty when the DLL is absent.
        /// </summary>
        public static string BuildInfo
        {
            get
            {
                if (!IsAvailable) return "";
                var buffer = new byte[128];
                int n = FftaCs_BuildInfo(buffer, buffer.Length);
                if (n <= 0) return "";
                if (n >= buffer.Length) n = buffer.Length - 1;
                return System.Text.Encoding.ASCII.GetString(buffer, 0, n);
            }
        }

        /// <summary>Q15 fixed-point FFT of a real block (no window; values clamped to ±1 by the quantizer). Returns the UNSCALED one-sided spectrum (block-scaled 1/N bins × N, de-quantized).</summary>
        public static void Q15Spectrum(float[] input, float[] outRe, float[] outIm)
        {
            FixedSpectrum(FftaCs_Q15Spectrum, input, outRe, outIm, "Q15");
        }

        /// <summary>Q31 fixed-point FFT — same contract as <see cref="Q15Spectrum"/>, ~20 dB tighter quantization.</summary>
        public static void Q31Spectrum(float[] input, float[] outRe, float[] outIm)
        {
            FixedSpectrum(FftaCs_Q31Spectrum, input, outRe, outIm, "Q31");
        }

        private static void FixedSpectrum(FixedFftDelegate fft, float[] input,
            float[] outRe, float[] outIm, string name)
        {
            if (input == null || outRe == null || outIm == null) throw new ArgumentNullException();
            if (outRe.Length != outIm.Length) throw new ArgumentException("re/im must have equal length.");
            if (!FftEngine.IsPowerOfTwo(input.Length) || input.Length < 2)
            {
                throw new ArgumentException(name + " FFT length must be a power of two >= 2.");
            }
            int bins = input.Length / 2 + 1;
            if (outRe.Length < bins)
            {
                throw new ArgumentException("Output arrays must hold N/2+1 = " + bins + " bins.");
            }
            int rc = fft(input, (uint)input.Length, outRe, outIm, outRe.Length);
            if (rc < 0)
            {
                throw new InvalidOperationException(name + " fixed-point FFT failed: " + rc);
            }
        }

        private delegate int FixedFftDelegate(float[] input, uint length,
            float[] outRe, float[] outIm, int capacity);

        [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)]
        private static extern int FftaCs_HasCmsisBackend();
        [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)]
        private static extern int FftaCs_HasProfiling();
        [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)]
        private static extern int FftaCs_BuildInfo(byte[] buffer, int capacity);
        [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)]
        private static extern int FftaCs_SetBackend(IntPtr handle, int backend);
        [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)]
        private static extern int FftaCs_Q15Spectrum(float[] input, uint length,
            float[] outRe, float[] outIm, int capacity);
        [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)]
        private static extern int FftaCs_Q31Spectrum(float[] input, uint length,
            float[] outRe, float[] outIm, int capacity);
        [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)]
        private static extern int FftaCs_GetStageProfile(IntPtr handle,
            [MarshalAs(UnmanagedType.LPArray)] ulong[] slots, int capacity);

        [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)]
        private static extern IntPtr FftaCs_Create(uint fftSize, float samplingFrequency, int windowType);

        [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)]
        private static extern void FftaCs_Destroy(IntPtr handle);

        [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)]
        private static extern int FftaCs_Process(IntPtr handle, float[] input, uint length);

        [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)]
        private static extern int FftaCs_Bins(IntPtr handle);

        [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)]
        private static extern int FftaCs_GetSpectrum(IntPtr handle, float[] re, float[] im, int capacity);

        [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)]
        private static extern int FftaCs_GetMagnitude(IntPtr handle, float[] magnitude, int capacity);

        [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)]
        private static extern float FftaCs_FundamentalHz(IntPtr handle);

        [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)]
        private static extern float FftaCs_FundamentalAmplitude(IntPtr handle);

        [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)]
        private static extern float FftaCs_ThdPercent(IntPtr handle);

        [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)]
        private static extern float FftaCs_CoherentGain(IntPtr handle);

        [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)]
        private static extern int FftaCs_Inverse(IntPtr handle, float[] re, float[] im, int bins,
                                                  float[] timeOutput, int outputLength);

        [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)]
        private static extern int FftaCs_ApplyMask(float[] re, float[] im, float[] mask, int bins);

        /// <summary>Map a C# window kind to the FFTA window enum value.
        /// Every WindowKind now has a real FFTA twin — the v3 parity
        /// round closed the Blackman-Harris gap (verified identical to
        /// 3.1e-07 at N=4096, not mapped by name).</summary>
        public static int WindowToFFTA(WindowKind kind)
        {
            switch (kind)
            {
                case WindowKind.Rect: return 0;            // FFTA_WINDOW_RECTANGULAR
                case WindowKind.Hann: return 1;            // FFTA_WINDOW_HANN
                case WindowKind.Hamming: return 2;         // FFTA_WINDOW_HAMMING
                case WindowKind.Blackman: return 3;        // FFTA_WINDOW_BLACKMAN (3-term)
                case WindowKind.FlatTop: return 4;         // FFTA_WINDOW_FLATTOP (== SR785 FTSRS)
                case WindowKind.Kaiser: return 5;          // FFTA_WINDOW_KAISER
                case WindowKind.Gaussian: return 6;        // FFTA_WINDOW_GAUSSIAN
                case WindowKind.BlackmanHarris: return 18; // FFTA_WINDOW_BLACKMAN_HARRIS (BH92)
                default:
                    throw new NotSupportedException(
                        "No FFTA window counterpart for WindowKind." + kind + ".");
            }
        }

        /// <summary>FFTA window-catalogue size — the bound every window
        /// index must respect (FFTA_WINDOW__COUNT). The firmware mirrors
        /// it as ENF_FFT_WINDOW_COUNT and pins the pair with a
        /// compile-time assert.</summary>
        public const int FftaWindowCount = 44;

        /// <summary>
        /// Apply a real gain mask to a one-sided spectrum IN PLACE (float32).
        /// FFTA_ApplyMaskF32 semantics — the native twin of SpectrumEditor.ApplyMask.
        /// </summary>
        public static void ApplyMask(float[] re, float[] im, float[] mask)
        {
            if (re == null || im == null || mask == null) throw new ArgumentNullException();
            if (re.Length != im.Length || re.Length != mask.Length)
            {
                throw new ArgumentException("re/im/mask must have equal length.");
            }
            int rc = FftaCs_ApplyMask(re, im, mask, re.Length);
            if (rc != 0) throw new InvalidOperationException("FFTA_ApplyMaskF32 failed: " + rc);
        }

        internal static IntPtr Create(uint fftSize, float fs, int windowType)
        {
            return FftaCs_Create(fftSize, fs, windowType);
        }

        internal static int SetBackend(IntPtr handle, int backend)
        {
            return FftaCs_SetBackend(handle, backend);
        }

        internal static int GetStageProfile(IntPtr handle, ulong[] slots, int capacity)
        {
            return FftaCs_GetStageProfile(handle, slots, capacity);
        }

        internal static void Destroy(IntPtr handle)
        {
            FftaCs_Destroy(handle);
        }

        internal static int Process(IntPtr handle, float[] input, uint length)
        {
            return FftaCs_Process(handle, input, length);
        }

        internal static int Bins(IntPtr handle)
        {
            return FftaCs_Bins(handle);
        }

        internal static int GetSpectrum(IntPtr handle, float[] re, float[] im, int capacity)
        {
            return FftaCs_GetSpectrum(handle, re, im, capacity);
        }

        internal static int GetMagnitude(IntPtr handle, float[] magnitude, int capacity)
        {
            return FftaCs_GetMagnitude(handle, magnitude, capacity);
        }

        internal static float FundamentalHz(IntPtr handle)
        {
            return FftaCs_FundamentalHz(handle);
        }

        internal static float FundamentalAmplitude(IntPtr handle)
        {
            return FftaCs_FundamentalAmplitude(handle);
        }

        internal static float ThdPercent(IntPtr handle)
        {
            return FftaCs_ThdPercent(handle);
        }

        internal static float CoherentGain(IntPtr handle)
        {
            return FftaCs_CoherentGain(handle);
        }

        internal static int Inverse(IntPtr handle, float[] re, float[] im, int bins,
                                    float[] timeOutput, int outputLength)
        {
            return FftaCs_Inverse(handle, re, im, bins, timeOutput, outputLength);
        }
    }

    /// <summary>
    /// One native analysis session over a fixed FFT size / window. Dispose
    /// when done (the handle owns native memory). Not thread-safe.
    /// </summary>
    public sealed class FftaSession : IDisposable
    {
        private IntPtr _handle;
        private readonly int _fftSize;

        /// <summary>
        /// R672 (X1): every native call goes through here.
        ///
        /// Dispose() zeroes _handle, and the glue answers -1 for a NULL
        /// handle, so a use-after-dispose used to travel a long way before
        /// it meant anything: Bins returned -1, GetMagnitude did
        /// `new float[-1]`, and the caller saw an OverflowException from
        /// an array constructor with no hint that a disposed session was
        /// the cause. Worse, the value is only -1 when the pointer is
        /// NULL; a reader that captured _handle BEFORE the Dispose holds
        /// a live-looking pointer into freed memory, and the glue
        /// (measured, R672) answered 513 bins from the dead block and
        /// 757,935,406 once the allocator reused it -- a bin count the
        /// line below would turn into a 3 GB allocation.
        ///
        /// The native side now refuses a stale handle, and this is the
        /// managed half of the same fence: a disposed session says so, in
        /// the language of the platform, at the first call.
        /// </summary>
        private IntPtr Live()
        {
            IntPtr h = _handle;
            if (h == IntPtr.Zero)
            {
                throw new ObjectDisposedException("FftaSession",
                    "The FFTA session was disposed; a Stop that races a reader " +
                    "must not reach the native DLL (R672/X1).");
            }
            return h;
        }

        /// <summary>FFT size N (power of two).</summary>
        public int FftSize { get { return _fftSize; } }
        /// <summary>One-sided bin count (N/2 + 1).</summary>
        public int Bins { get { return FftaNative.Bins(Live()); } }
        /// <summary>Measured coherent gain of the configured window.</summary>
        public double CoherentGain { get { return FftaNative.CoherentGain(Live()); } }

        /// <summary>Create a session; throws when the DLL is missing or the config is invalid.</summary>
        public FftaSession(int fftSize, double sampleRateHz, WindowKind window)
        {
            if (!FftaNative.IsAvailable)
            {
                throw new InvalidOperationException(
                    "Enf.Ffta.dll is not available — build it with libs/FFT_lib/build-ffta-dll.bat.");
            }
            if (!FftEngine.IsPowerOfTwo(fftSize)) throw new ArgumentException("FFT size must be a power of two.");
            NumericGuard.PositiveFinite(sampleRateHz, "sampleRateHz");
            _fftSize = fftSize;
            _handle = FftaNative.Create((uint)fftSize, (float)sampleRateHz,
                FftaNative.WindowToFFTA(window));
            if (_handle == IntPtr.Zero)
            {
                throw new InvalidOperationException("FFTA session creation failed (invalid config or out of memory).");
            }
        }

        /// <summary>Run the pipeline on one block (length must equal the FFT size).</summary>
        public void Process(float[] input)
        {
            if (input == null) throw new ArgumentNullException("input");
            if (input.Length != _fftSize) throw new ArgumentException("Input length must equal the FFT size.");
            int rc = FftaNative.Process(Live(), input, (uint)_fftSize);
            if (rc != 0) throw new InvalidOperationException("FFTA_ProcessF32 failed: " + rc);
        }

        /// <summary>One-sided spectrum, real part (Bins entries).</summary>
        public float[] GetSpectrumRe()
        {
            var re = new float[Bins];
            var im = new float[Bins];
            int n = FftaNative.GetSpectrum(Live(), re, im, re.Length);
            if (n < 0) throw new InvalidOperationException("GetSpectrum failed: " + n);
            return re;
        }

        /// <summary>One-sided spectrum, imaginary part (Bins entries).</summary>
        public float[] GetSpectrumIm()
        {
            var re = new float[Bins];
            var im = new float[Bins];
            int n = FftaNative.GetSpectrum(Live(), re, im, re.Length);
            if (n < 0) throw new InvalidOperationException("GetSpectrum failed: " + n);
            return im;
        }

        /// <summary>R61 (S13-07): BOTH spectrum arrays with ONE native
        /// call. GetSpectrumRe/GetSpectrumIm each ran the full
        /// FftaCs_GetSpectrum and returned half the answer — every
        /// both-parts consumer paid the call (and the allocation) twice.
        /// The pair is the honest shape; the singles stay as the
        /// documented one-array conveniences.</summary>
        public void GetSpectrum(out float[] re, out float[] im)
        {
            re = new float[Bins];
            im = new float[Bins];
            int n = FftaNative.GetSpectrum(Live(), re, im, re.Length);
            if (n < 0) throw new InvalidOperationException("GetSpectrum failed: " + n);
        }

        /// <summary>Single-sided CG-compensated PEAK amplitudes (Bins entries) — the C# engine's convention.</summary>
        public float[] GetMagnitude()
        {
            var mag = new float[Bins];
            int n = FftaNative.GetMagnitude(Live(), mag, mag.Length);
            if (n < 0) throw new InvalidOperationException("GetMagnitude failed: " + n);
            return mag;
        }

        /// <summary>Fundamental frequency in Hz (max-bin peak detection, like the C# engine).</summary>
        public double FundamentalHz { get { return FftaNative.FundamentalHz(Live()); } }

        /// <summary>Fundamental PEAK amplitude (CG-compensated).</summary>
        public double FundamentalAmplitude { get { return FftaNative.FundamentalAmplitude(Live()); } }

        /// <summary>THD in percent (harmonics 2..8, exact bins — like the C# engine).</summary>
        public double ThdPercent { get { return FftaNative.ThdPercent(Live()); } }

        /// <summary>
        /// Switch the FFT backend of this session. Returns false (and keeps the
        /// previous engine) when the DLL has no CMSIS backend, when the FFT size
        /// is below the arm_rfft_fast minimum (32), or when the re-init fails —
        /// the caller always knows which engine really ran.
        /// </summary>
        public bool SetBackend(FftaBackendKind backend)
        {
            int rc = FftaNative.SetBackend(Live(), (int)backend);
            return rc == 0;
        }

        /// <summary>
        /// The last Process run's per-stage timings in MICROSECONDS, 14 slots in
        /// pipeline order (copy, dcRemoval, detrend, window, fft, magnitude,
        /// phase, normalize, noiseFloor, peakDetect, peakInterp, harmonic,
        /// metrics, total). Null when this DLL was built without profiling —
        /// honest, not an error.
        /// </summary>
        public double[] GetStageProfileMicros()
        {
            var slots = new ulong[14];
            int n = FftaNative.GetStageProfile(Live(), slots, slots.Length);
            if (n == 0) return null;
            if (n < 0) throw new InvalidOperationException("GetStageProfile failed: " + n);
            var micros = new double[14];
            for (int i = 0; i < 14; i++)
            {
                micros[i] = slots[i] / 1000.0;   // host profiler counts nanoseconds
            }
            return micros;
        }

        /// <summary>One-sided-real IFFT round-trip with enforcement (FFTA_InverseF32 semantics).</summary>
        public float[] Inverse(float[] re, float[] im)
        {
            if (re == null || im == null) throw new ArgumentNullException();
            if (re.Length != im.Length || re.Length != Bins)
            {
                throw new ArgumentException("re/im must hold N/2+1 bins.");
            }
            var output = new float[_fftSize];
            int rc = FftaNative.Inverse(Live(), re, im, re.Length, output, output.Length);
            if (rc != 0) throw new InvalidOperationException("FFTA_InverseF32 failed: " + rc);
            return output;
        }

        /// <summary>R682 (F11) — the race AFTER the check.
        ///
        /// <para>The F11 row names "race بعد از بررسی" as still open, and
        /// this method was it. The old body did:</para>
        /// <code>
        ///   if (_handle != IntPtr.Zero) { Destroy(_handle); _handle = Zero; }
        /// </code>
        /// <para>which has two defects that the <see cref="Live"/> fence
        /// above cannot see, because that fence tests the very field this
        /// code leaves stale.</para>
        ///
        /// <para>ONE — FREE BEFORE PUBLISH. Between <c>Destroy</c> and the
        /// assignment, <c>_handle</c> is still NON-NULL and now points at
        /// freed memory. A reader passing the fence in that window hands
        /// the DLL a dangling pointer, which is exactly the measured
        /// failure the fence's own comment describes: 513 bins from the
        /// dead block, then 757,935,406 once the allocator reused it. The
        /// fence was added to stop that and could not, because the
        /// disposer published the death only after causing it. The field
        /// is now cleared FIRST and the native object destroyed after, so
        /// every reader that observes a non-null handle observes one that
        /// had not yet been freed when it was read.</para>
        ///
        /// <para>TWO — DOUBLE FREE. Test-and-clear was not atomic, so two
        /// threads disposing the same session could both see non-null and
        /// both call <c>Destroy</c>. <c>Interlocked.Exchange</c> makes the
        /// clear and the read one operation: exactly one caller receives
        /// the old pointer, and exactly one destroy happens, for any
        /// number of concurrent or repeated Disposes.</para>
        ///
        /// <para>WHAT IS STILL OPEN, STATED PLAINLY. A reader that has
        /// already returned from <see cref="Live"/> holds the raw pointer
        /// in a local. If a dispose completes while that native call is
        /// in flight, the pointer is freed underneath it. Closing that
        /// window needs the call itself inside the fence — a reader count
        /// or a lock spanning each P/Invoke — which is a change to all
        /// thirteen call sites and wants the bench this row also asks
        /// for. What this fix removes is the window where the FENCE
        /// ITSELF waves a freed pointer through, and the double free.
        /// The row stays open for the rest.</para>
        /// </summary>
        public void Dispose()
        {
            IntPtr h = Interlocked.Exchange(ref _handle, IntPtr.Zero);
            if (h != IntPtr.Zero)
            {
                FftaNative.Destroy(h);
            }
            GC.SuppressFinalize(this);
        }
    }
}
