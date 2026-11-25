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
//
// v3 (2026-11-04): the parity round closed the recorded gaps. The
// capabilities that the C# stack had and FFTA did not — the full window
// catalogue (Blackman-Harris and the Nuttall/HFT families), Welch PSD,
// complex IFFT, real time-domain filters, envelope demodulation,
// EMC/CISPR detection, harmonic-limit verdicts and the power-quality
// set — are now implemented in libs/FFT_lib and exported through
// glue/ffta_csharp_glue.c. The two stacks are back in step.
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
        UartExporter,         // UART streaming exporter (device side)

        // ---- v3 (2026-11-04): the hardware/software parity round. ----
        // Each entry below was previously a RECORDED GAP in this file:
        // the C# side implemented it in managed code because FFTA could
        // not. The library now implements all of them, so the catalogue
        // declares them and FftaNative can bind them.
        WindowCatalogue,      // 44 windows incl. Blackman-Harris, Nuttall, HFT flat-tops
        WindowFiguresOfMerit, // ENBW / sidelobe / flatness / overlap per window
        ComplexFft,           // full two-sided complex FFT
        ComplexIfft,          // complex inverse transform (edited spectra, analytic signal)
        Cepstrum,             // real cepstrum - sideband/quefrency analysis
        IirFilters,           // Butterworth/Chebyshev-1/Chebyshev-2/Bessel biquad cascades
        BiquadSections,       // RBJ LP/HP/BP/notch/allpass/peaking/shelf
        ZeroPhaseFilter,      // forward-reverse filtering (no phase distortion)
        FirFilters,           // windowed-sinc FIR design (LP/HP/BP/BS/Hilbert/differentiator)
        OverlapAdd,           // seamless block filtering / fast convolution
        Decimation,           // anti-aliased integer-factor rate reduction
        MainsNotch,           // 50/60 Hz hum removal with harmonics
        AWeighting,           // IEC 61672 A-weighting curve
        EnvelopeDemodulation, // analytic envelope - bearing/gear/modulated carriers
        WelchPsd,             // Welch power spectral density with ENBW
        BandPower,            // band power / band RMS / occupied bandwidth / ACPR
        RippleAnalysis,       // DC rail ripple: pk-pk, rms, %, switching vs broadband
        SwitchingAnalysis,    // switching-frequency comb detection, spread-spectrum
        SidebandAnalysis,     // modulation sidebands and depth around a carrier
        HarmonicLimits,       // IEC 61000-3-2 class A/B and IEEE-519 verdicts
        NoiseClassification,  // attribute spurs to mains/switching/intermodulation
        EasyApi,              // one-call top-level layer (ffta_easy.h)
        MorletCwt,            // continuous wavelet transform (scalogram)
        CwtRidge,             // instantaneous-frequency ridge + scale energy
        CisprDetectors,       // peak / quasi-peak / average envelope detectors
        EmcLimitLines,        // piecewise-log-linear limits + verdicts
        EmcUnits,             // dBuV RMS bridge from dBV peak
        ThdPlusN,             // notch-the-fundamental THD+N / SINAD / ENOB
        TwoToneImd            // two-tone intermodulation, 2nd and 3rd order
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
            FftaFeature.UartExporter,

            // ---- v3 parity round ----
            FftaFeature.WindowCatalogue,
            FftaFeature.WindowFiguresOfMerit,
            FftaFeature.ComplexFft,
            FftaFeature.ComplexIfft,
            FftaFeature.Cepstrum,
            FftaFeature.IirFilters,
            FftaFeature.BiquadSections,
            FftaFeature.ZeroPhaseFilter,
            FftaFeature.FirFilters,
            FftaFeature.OverlapAdd,
            FftaFeature.Decimation,
            FftaFeature.MainsNotch,
            FftaFeature.AWeighting,
            FftaFeature.EnvelopeDemodulation,
            FftaFeature.WelchPsd,
            FftaFeature.BandPower,
            FftaFeature.RippleAnalysis,
            FftaFeature.SwitchingAnalysis,
            FftaFeature.SidebandAnalysis,
            FftaFeature.HarmonicLimits,
            FftaFeature.NoiseClassification,
            FftaFeature.EasyApi,
            FftaFeature.MorletCwt,
            FftaFeature.CwtRidge,
            FftaFeature.CisprDetectors,
            FftaFeature.EmcLimitLines,
            FftaFeature.EmcUnits,
            FftaFeature.ThdPlusN,
            FftaFeature.TwoToneImd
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

                // ---- v3 parity round ----
                case FftaFeature.WindowCatalogue: return "44-window catalogue (Nuttall, Blackman-Harris, HFT flat-tops, Tukey, Planck)";
                case FftaFeature.WindowFiguresOfMerit: return "Per-window ENBW, sidelobe level, flatness and recommended overlap";
                case FftaFeature.ComplexFft: return "Complex (two-sided) FFT";
                case FftaFeature.ComplexIfft: return "Complex inverse FFT";
                case FftaFeature.Cepstrum: return "Real cepstrum (sideband spacing / quefrency)";
                case FftaFeature.IirFilters: return "IIR filters: Butterworth, Chebyshev I/II, Bessel";
                case FftaFeature.BiquadSections: return "Biquad sections: LP/HP/BP/notch/all-pass/peaking/shelf";
                case FftaFeature.ZeroPhaseFilter: return "Zero-phase (forward-reverse) filtering";
                case FftaFeature.FirFilters: return "FIR design: windowed sinc, Hilbert, differentiator";
                case FftaFeature.OverlapAdd: return "Overlap-add block filtering (seamless joins)";
                case FftaFeature.Decimation: return "Anti-aliased decimation";
                case FftaFeature.MainsNotch: return "50/60 Hz mains notch with harmonics";
                case FftaFeature.AWeighting: return "IEC 61672 A-weighting";
                case FftaFeature.EnvelopeDemodulation: return "Envelope demodulation (bearing/gear/modulated carrier)";
                case FftaFeature.WelchPsd: return "Welch power spectral density";
                case FftaFeature.BandPower: return "Band power, band RMS, occupied bandwidth, ACPR";
                case FftaFeature.RippleAnalysis: return "DC rail ripple analysis";
                case FftaFeature.SwitchingAnalysis: return "Switching-frequency and spread-spectrum detection";
                case FftaFeature.SidebandAnalysis: return "Modulation sideband spacing and depth";
                case FftaFeature.HarmonicLimits: return "IEC 61000-3-2 / IEEE-519 harmonic limit verdicts";
                case FftaFeature.NoiseClassification: return "Noise source attribution (mains/switching/intermodulation)";
                case FftaFeature.EasyApi: return "One-call top-level API (FFTA_Easy*)";
                case FftaFeature.MorletCwt: return "Morlet continuous wavelet transform (scalogram, omega0=6)";
                case FftaFeature.CwtRidge: return "Scalogram ridge (instantaneous frequency) and per-scale energy";
                case FftaFeature.CisprDetectors: return "CISPR peak / quasi-peak / average detectors (engineering model)";
                case FftaFeature.EmcLimitLines: return "EMC limit lines (CISPR 32 presets) and pass/fail verdicts";
                case FftaFeature.EmcUnits: return "dBuV RMS from dBV peak, with correction";
                case FftaFeature.ThdPlusN: return "THD+N (fundamental notched), SINAD and ENOB";
                case FftaFeature.TwoToneImd: return "Two-tone intermodulation (2nd and 3rd order products)";

                default: return feature.ToString();
            }
        }

    }
}
