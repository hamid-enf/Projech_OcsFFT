// =====================================================================
// ENF OcsFFT — Core / Fft / FftaNative.cs
// ---------------------------------------------------------------------------
// Stage 5.3: the native FFTA bridge. P/Invoke surface over Enf.Ffta.dll
// (built by libs/FFT_lib/build/windows/build-ffta-dll.bat from the FFTA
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
// Window mapping: FFTA's family is Rect/Hann/Hamming/Blackman(3-term)/
// FlatTop/Kaiser/Gaussian. The C# engine's 4-term Blackman-Harris has NO
// FFTA counterpart — requesting it here throws (documented divergence,
// never silently substituted).
// =====================================================================

using System;
using System.Runtime.InteropServices;

namespace Enf.OcsFFT.Core.Fft
{
    /// <summary>Native FFTA bridge (P/Invoke). Check <see cref="IsAvailable"/> first.</summary>
    public static class FftaNative
    {
        private const string Dll = "Enf.Ffta.dll";
        private const int ProbeMagic = 0x41465446; // "AFFT"

        private static bool? _available;

        /// <summary>True when Enf.Ffta.dll is loadable and answers the probe.</summary>
        public static bool IsAvailable
        {
            get
            {
                if (_available == null)
                {
                    try
                    {
                        _available = FftaCs_Probe() == ProbeMagic;
                    }
                    catch (Exception)
                    {
                        // DllNotFound (not built), BadImageFormat (wrong bitness),
                        // EntryPointNotFound (stale DLL) — all mean: not available.
                        _available = false;
                    }
                }
                return _available.Value;
            }
        }

        [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)]
        private static extern int FftaCs_Probe();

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

        /// <summary>Map a C# window kind to the FFTA window enum value; throws for the 4-term BH (no FFTA twin).</summary>
        public static int WindowToFFTA(WindowKind kind)
        {
            switch (kind)
            {
                case WindowKind.Rect: return 0;        // FFTA_WINDOW_RECTANGULAR
                case WindowKind.Hann: return 1;        // FFTA_WINDOW_HANN
                case WindowKind.Hamming: return 2;     // FFTA_WINDOW_HAMMING
                case WindowKind.FlatTop: return 4;     // FFTA_WINDOW_FLATTOP
                default:
                    throw new NotSupportedException(
                        "FFTA exposes a 3-term Blackman; the C# engine's 4-term Blackman-Harris has no FFTA counterpart. " +
                        "Use Rect/Hann/Hamming/FlatTop on the native path.");
            }
        }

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

        /// <summary>FFT size N (power of two).</summary>
        public int FftSize { get { return _fftSize; } }
        /// <summary>One-sided bin count (N/2 + 1).</summary>
        public int Bins { get { return FftaNative.Bins(_handle); } }
        /// <summary>Measured coherent gain of the configured window.</summary>
        public double CoherentGain { get { return FftaNative.CoherentGain(_handle); } }

        /// <summary>Create a session; throws when the DLL is missing or the config is invalid.</summary>
        public FftaSession(int fftSize, double sampleRateHz, WindowKind window)
        {
            if (!FftaNative.IsAvailable)
            {
                throw new InvalidOperationException(
                    "Enf.Ffta.dll is not available — build it with libs/FFT_lib/build/windows/build-ffta-dll.bat.");
            }
            if (!FftEngine.IsPowerOfTwo(fftSize)) throw new ArgumentException("FFT size must be a power of two.");
            if (sampleRateHz <= 0) throw new ArgumentOutOfRangeException("sampleRateHz");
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
            int rc = FftaNative.Process(_handle, input, (uint)_fftSize);
            if (rc != 0) throw new InvalidOperationException("FFTA_ProcessF32 failed: " + rc);
        }

        /// <summary>One-sided spectrum, real part (Bins entries).</summary>
        public float[] GetSpectrumRe()
        {
            var re = new float[Bins];
            var im = new float[Bins];
            int n = FftaNative.GetSpectrum(_handle, re, im, re.Length);
            if (n < 0) throw new InvalidOperationException("GetSpectrum failed: " + n);
            return re;
        }

        /// <summary>One-sided spectrum, imaginary part (Bins entries).</summary>
        public float[] GetSpectrumIm()
        {
            var re = new float[Bins];
            var im = new float[Bins];
            int n = FftaNative.GetSpectrum(_handle, re, im, re.Length);
            if (n < 0) throw new InvalidOperationException("GetSpectrum failed: " + n);
            return im;
        }

        /// <summary>Single-sided CG-compensated PEAK amplitudes (Bins entries) — the C# engine's convention.</summary>
        public float[] GetMagnitude()
        {
            var mag = new float[Bins];
            int n = FftaNative.GetMagnitude(_handle, mag, mag.Length);
            if (n < 0) throw new InvalidOperationException("GetMagnitude failed: " + n);
            return mag;
        }

        /// <summary>Fundamental frequency in Hz (max-bin peak detection, like the C# engine).</summary>
        public double FundamentalHz { get { return FftaNative.FundamentalHz(_handle); } }

        /// <summary>Fundamental PEAK amplitude (CG-compensated).</summary>
        public double FundamentalAmplitude { get { return FftaNative.FundamentalAmplitude(_handle); } }

        /// <summary>THD in percent (harmonics 2..8, exact bins — like the C# engine).</summary>
        public double ThdPercent { get { return FftaNative.ThdPercent(_handle); } }

        /// <summary>One-sided-real IFFT round-trip with enforcement (FFTA_InverseF32 semantics).</summary>
        public float[] Inverse(float[] re, float[] im)
        {
            if (re == null || im == null) throw new ArgumentNullException();
            if (re.Length != im.Length || re.Length != Bins)
            {
                throw new ArgumentException("re/im must hold N/2+1 bins.");
            }
            var output = new float[_fftSize];
            int rc = FftaNative.Inverse(_handle, re, im, re.Length, output, output.Length);
            if (rc != 0) throw new InvalidOperationException("FFTA_InverseF32 failed: " + rc);
            return output;
        }

        public void Dispose()
        {
            if (_handle != IntPtr.Zero)
            {
                FftaNative.Destroy(_handle);
                _handle = IntPtr.Zero;
            }
            GC.SuppressFinalize(this);
        }
    }
}
