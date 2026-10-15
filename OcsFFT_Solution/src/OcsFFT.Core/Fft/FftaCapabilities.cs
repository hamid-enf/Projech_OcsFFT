// =====================================================================
// ENF OcsFFT — Core / Fft / FftaCapabilities.cs
// ---------------------------------------------------------------------------
// The capability catalogue of the ENF FFTA C library (libs/FFT_lib),
// surveyed from its sources. The FFT Analyzer UI (Phase 5) is BOUNDED by
// this catalogue: every option we expose must map to a real library
// capability — nothing advertised that the engine cannot do (everything
// must be real). Host-side bindings (P/Invoke) arrive in Phase 5; if a
// needed capability is missing from FFTA, the gap is recorded here first
// and then implemented in the library — not faked in the UI.
// =====================================================================

using System;

namespace Enf.OcsFFT.Core.Fft
{
    public enum FftaFeature
    {
        FftF32,               // forward FFT, float32
        InverseFftF32,        // inverse FFT, float32
        OneSidedRealInverse,  // one-sided real-spectrum IFFT enforcement
        Windows,              // window functions (Rect/Hann/Hamming/Blackman-Harris/Flat-Top family)
        MaskFilters,          // low/high/band-pass + notch spectrum masks
        BinEditing,           // direct spectrum bin amplitude/phase editing
        PeakDetection,        // peak finding
        PeakInterpolation,    // sub-bin peak interpolation
        Harmonics,            // harmonic series analysis (THD-style)
        NoiseFloor,           // noise floor estimation
        Rms,                  // RMS metrics
        Stft,                 // short-time Fourier transform (spectrogram)
        Averaging,            // spectrum averaging modes
        DcRemoval,            // DC offset removal
        Detrend,              // linear detrend
        Normalize,            // normalization
        Q15,                  // fixed-point Q15 paths
        Q31,                  // fixed-point Q31 paths
        CmsisDsp,             // CMSIS-DSP accelerated kernels
        CsvExport,            // CSV export helpers
        JsonExport,           // JSON export helpers
        MemoryPlanning,       // static memory plan (embedded-friendly)
        StageProfiler,        // per-stage profiling/timing
        UdpExporter,          // lwIP-UDP streaming exporter (device side)
        UartExporter          // UART streaming exporter (device side)
    }

    public static class FftaCapabilities
    {
        /// <summary>The complete surveyed capability set of the FFTA
        /// library. S14-10 (the V2 audit's capabilities item, R47) — THE
        /// HONEST SCOPE: this is the SPEC the library implements (the
        /// surveyed enum), NOT a runtime probe. Supports(feature) answers
        /// membership in the spec; whether the native DLL (and its
        /// CMSIS-DSP kernels) is actually PRESENT on this machine rides
        /// FftaNative's own load verdict — the self-test reports the
        /// native section as SKIPPED when the DLL is absent, never
        /// faked.</summary>
        public static readonly FftaFeature[] All =
        {
            FftaFeature.FftF32,
            FftaFeature.InverseFftF32,
            FftaFeature.OneSidedRealInverse,
            FftaFeature.Windows,
            FftaFeature.MaskFilters,
            FftaFeature.BinEditing,
            FftaFeature.PeakDetection,
            FftaFeature.PeakInterpolation,
            FftaFeature.Harmonics,
            FftaFeature.NoiseFloor,
            FftaFeature.Rms,
            FftaFeature.Stft,
            FftaFeature.Averaging,
            FftaFeature.DcRemoval,
            FftaFeature.Detrend,
            FftaFeature.Normalize,
            FftaFeature.Q15,
            FftaFeature.Q31,
            FftaFeature.CmsisDsp,
            FftaFeature.CsvExport,
            FftaFeature.JsonExport,
            FftaFeature.MemoryPlanning,
            FftaFeature.StageProfiler,
            FftaFeature.UdpExporter,
            FftaFeature.UartExporter
        };

        /// <summary>True when the capability exists in the surveyed library.</summary>
        public static bool Supports(FftaFeature feature)
        {
            return Array.IndexOf(All, feature) >= 0;
        }

        /// <summary>One-line human description of a capability.</summary>
        public static string Describe(FftaFeature feature)
        {
            switch (feature)
            {
                case FftaFeature.FftF32: return "Forward FFT (float32)";
                case FftaFeature.InverseFftF32: return "Inverse FFT (float32)";
                case FftaFeature.OneSidedRealInverse: return "One-sided real-spectrum IFFT enforcement";
                case FftaFeature.Windows: return "Analysis windows (Rect/Hann/Hamming/Blackman-Harris/Flat-Top)";
                case FftaFeature.MaskFilters: return "Spectrum masks: low/high/band-pass, notch";
                case FftaFeature.BinEditing: return "Direct bin amplitude/phase editing";
                case FftaFeature.PeakDetection: return "Peak detection";
                case FftaFeature.PeakInterpolation: return "Sub-bin peak interpolation";
                case FftaFeature.Harmonics: return "Harmonic series / THD-style analysis";
                case FftaFeature.NoiseFloor: return "Noise floor estimation";
                case FftaFeature.Rms: return "RMS metrics";
                case FftaFeature.Stft: return "STFT / spectrogram";
                case FftaFeature.Averaging: return "Spectrum averaging";
                case FftaFeature.DcRemoval: return "DC removal";
                case FftaFeature.Detrend: return "Linear detrend";
                case FftaFeature.Normalize: return "Normalization";
                case FftaFeature.Q15: return "Q15 fixed-point path";
                case FftaFeature.Q31: return "Q31 fixed-point path";
                case FftaFeature.CmsisDsp: return "CMSIS-DSP accelerated kernels";
                case FftaFeature.CsvExport: return "CSV export";
                case FftaFeature.JsonExport: return "JSON export";
                case FftaFeature.MemoryPlanning: return "Static memory planning";
                case FftaFeature.StageProfiler: return "Per-stage profiler";
                case FftaFeature.UdpExporter: return "Device-side UDP streaming exporter";
                case FftaFeature.UartExporter: return "Device-side UART streaming exporter";
                default: return feature.ToString();
            }
        }

    }
}
