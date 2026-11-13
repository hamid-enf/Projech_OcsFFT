#ifndef FFTA_TYPES_H
#define FFTA_TYPES_H

#include <stdint.h>
#include <stdbool.h>

/*
 * Optional application-level override header.
 * Define APP_FFTA_USER_CONFIG_HEADER="app_fft_analyzer_user_config.h" in the
 * compiler for EVERY translation unit (-D in CubeIDE/Keil). The header must
 * contain only preprocessor #defines, e.g.:
 *     #define FFTA_USE_CMSIS_FAST_ATAN2 1
 *     #define FFTA_ENABLE_STAGE_PROFILING 1
 * This is the single control point for all FFTA build options.
 * NOTE: defines placed in main.c do NOT propagate to library .c files —
 * each translation unit compiles separately.
 */
#ifdef APP_FFTA_USER_CONFIG_HEADER
#include APP_FFTA_USER_CONFIG_HEADER
#endif

#ifdef __cplusplus
extern "C" {
#endif

#ifndef FFTA_MAX_PEAKS
#define FFTA_MAX_PEAKS 32u
#endif

#ifndef FFTA_MAX_HARMONICS
#define FFTA_MAX_HARMONICS 16u
#endif

/* Library version — print it (FFTA_PrintBuildInfo) to verify which copy of
 * the library is actually compiled into the binary. */
#ifndef FFTA_LIB_VERSION
#define FFTA_LIB_VERSION "3.0.0"   /* v3: the hardware/software parity round */
#endif

typedef enum {
    FFTA_PREC_F32 = 0,
    FFTA_PREC_F64,
    FFTA_PREC_Q31,
    FFTA_PREC_Q15
} FFTA_Precision;

typedef enum {
    FFTA_BACKEND_NATIVE_FAST = 0,
    FFTA_BACKEND_PORTABLE_REFERENCE
} FFTA_BackendKind;

typedef enum {
    FFTA_SPECTRUM_ONE_SIDED = 0,
    FFTA_SPECTRUM_TWO_SIDED
} FFTA_SpectrumKind;

typedef enum {
    FFTA_FFT_SOURCE_REAL = 0,
    FFTA_FFT_SOURCE_COMPLEX
} FFTA_FftSourceKind;

typedef enum {
    /* ---- v2 core set (indices 0..6 are FROZEN: the C# engine, saved
     * state and the wire all address them positionally) ------------- */
    FFTA_WINDOW_RECTANGULAR = 0,
    FFTA_WINDOW_HANN,
    FFTA_WINDOW_HAMMING,
    FFTA_WINDOW_BLACKMAN,
    FFTA_WINDOW_FLATTOP,        /* == FTSRS (Stanford SR785), see below */
    FFTA_WINDOW_KAISER,
    FFTA_WINDOW_GAUSSIAN,

    /* ---- v3 catalogue (APPEND-ONLY). Coefficients and the published
     * figures of merit are traceable to Heinzel/Ruediger/Schilling 2002
     * ("Spectrum and spectral density estimation by the DFT", MPI) and
     * Nuttall 1981. FFTA_WindowInfo() returns each one's NENBW, peak
     * sidelobe level, flatness and recommended overlap so a caller can
     * CHOOSE instead of guess. ------------------------------------- */

    /* classic non-cosine shapes */
    FFTA_WINDOW_BARTLETT,       /* triangular, zero endpoints      */
    FFTA_WINDOW_TRIANGULAR,     /* triangular, non-zero endpoints  */
    FFTA_WINDOW_WELCH,          /* parabolic                       */
    FFTA_WINDOW_COSINE,         /* sine lobe                       */
    FFTA_WINDOW_LANCZOS,        /* sinc lobe                       */
    FFTA_WINDOW_BOHMAN,
    FFTA_WINDOW_PARZEN,         /* de la Vallee Poussin            */
    FFTA_WINDOW_TUKEY,          /* parametric: tukeyAlpha          */
    FFTA_WINDOW_PLANCK_TAPER,   /* parametric: planckEpsilon       */
    FFTA_WINDOW_EXPONENTIAL,    /* parametric: exponentialTau      */
    FFTA_WINDOW_HANN_POISSON,   /* parametric: poissonAlpha        */

    /* cosine-sum, high dynamic range */
    FFTA_WINDOW_BLACKMAN_HARRIS,/* BH92, 4-term -92 dB             */
    FFTA_WINDOW_BLACKMAN_NUTTALL,
    FFTA_WINDOW_NUTTALL3,
    FFTA_WINDOW_NUTTALL3A,
    FFTA_WINDOW_NUTTALL3B,
    FFTA_WINDOW_NUTTALL4,
    FFTA_WINDOW_NUTTALL4A,
    FFTA_WINDOW_NUTTALL4B,
    FFTA_WINDOW_NUTTALL4C,

    /* flat-top family (amplitude accuracy) */
    FFTA_WINDOW_SFT3F,
    FFTA_WINDOW_SFT3M,
    FFTA_WINDOW_SFT4F,
    FFTA_WINDOW_SFT4M,
    FFTA_WINDOW_SFT5F,
    FFTA_WINDOW_SFT5M,
    FFTA_WINDOW_FTNI,           /* National Instruments flat-top   */
    FFTA_WINDOW_FTHP,           /* old HP flat-top                 */
    FFTA_WINDOW_HFT70,
    FFTA_WINDOW_HFT90D,
    FFTA_WINDOW_HFT95,
    FFTA_WINDOW_HFT116D,
    FFTA_WINDOW_HFT144D,
    FFTA_WINDOW_HFT169D,
    FFTA_WINDOW_HFT196D,
    FFTA_WINDOW_HFT223D,
    FFTA_WINDOW_HFT248D,

    FFTA_WINDOW__COUNT          /* not a window - the catalogue size */
} FFTA_WindowType;

typedef enum {
    FFTA_AMPLITUDE_RAW = 0,
    FFTA_AMPLITUDE_PEAK,
    FFTA_AMPLITUDE_RMS
} FFTA_AmplitudeUnit;

typedef struct {
    float re;
    float im;
} FFTA_Complex32;





typedef enum {
    FFTA_MASK_RECTANGULAR = 0,
    FFTA_MASK_HANN,
    FFTA_MASK_HAMMING,
    FFTA_MASK_BLACKMAN,
    FFTA_MASK_FLATTOP,
    FFTA_MASK_KAISER,
    FFTA_MASK_GAUSSIAN,
    FFTA_MASK_CUSTOM
} FFTA_MaskShape;

typedef enum {
    FFTA_PEAK_MAX = 0,
    FFTA_PEAK_THRESHOLD,
    FFTA_PEAK_ADAPTIVE,
    FFTA_PEAK_LOCAL_MAXIMUM
} FFTA_PeakMethod;

typedef enum {
    FFTA_INTERP_NONE = 0,
    FFTA_INTERP_PARABOLIC,
    FFTA_INTERP_JACOBSEN,
    FFTA_INTERP_QUINN_SECOND
} FFTA_InterpolationMethod;

typedef enum {
    FFTA_AVERAGING_NONE = 0,
    FFTA_AVERAGING_LINEAR,
    FFTA_AVERAGING_RMS,
    FFTA_AVERAGING_EXPONENTIAL,
    FFTA_AVERAGING_PEAK_HOLD
} FFTA_AveragingMethod;

typedef struct {
    FFTA_PeakMethod method;
    float threshold;
    /* Relative-to-max floor: effective threshold =
     *   max(threshold, thresholdRelativeToMax * maxMagnitude)
     * 0 = disabled (current behavior). Typical value 0.0005..0.005
     * (i.e. -66..-46 dB below the strongest peak). Removes hundreds of
     * window sidelobe candidates that otherwise dominate peak detection
     * cost on Cortex-M. Harmonic/peak bins above the floor are kept. */
    float thresholdRelativeToMax;
    float adaptiveMultiplier;
    uint32_t minDistanceBins;
    bool excludeDc;
    uint32_t maxPeaks;
} FFTA_PeakConfig;

typedef struct {
    FFTA_InterpolationMethod method;
    bool clampDelta;
} FFTA_InterpolationConfig;

typedef struct {
    uint32_t maxHarmonics;
    uint32_t searchWidthBins;
    bool enableAliasing;
} FFTA_HarmonicConfig;

typedef struct {
    uint32_t harmonicCount;
    uint32_t exclusionBins;
} FFTA_MetricsConfig;

typedef struct {
    FFTA_AveragingMethod method;
    uint32_t count;
    float alpha;
} FFTA_AveragingConfig;

typedef struct {
    float frequency;
    float amplitudePeak;
    float amplitudeRms;
    float phaseRad;
    uint32_t binIndex;
    float interpolatedBin;
} FFTA_Peak;

typedef struct {
    uint32_t order;
    float frequency;
    float amplitudePeak;
    float amplitudeRms;
    float phaseRad;
    bool found;
} FFTA_Harmonic;

typedef struct {
    float FundamentalFrequency;
    float FundamentalAmplitude;
    float FundamentalPhase;

    FFTA_Harmonic Harmonics[FFTA_MAX_HARMONICS];
    uint32_t HarmonicCount;

    float THD;
    float THDPercent;
    float THDdB;
    float SNR;
    float SINAD;
    float SNDR;
    float ENOB;
    float SFDR;
    float CrestFactor;
    float NoiseFloor;

    FFTA_Peak Peaks[FFTA_MAX_PEAKS];
    uint32_t PeakCount;

    FFTA_WindowType WindowType;
    float SamplingFrequency;
    uint32_t FFTSize;
} FFTA_Result;

typedef struct {
    float* time;                  /* length >= N */
    float* window;                /* length >= N */
    FFTA_Complex32* spectrum;     /* length >= N/2+1 for real FFT phase-2 */
    float* magnitude;             /* length >= N/2+1 */
    float* phase;                 /* length >= N/2+1 */

    uint32_t timeLength;
    uint32_t windowLength;
    uint32_t spectrumLength;
    uint32_t magnitudeLength;
    uint32_t phaseLength;

    /* Optional backend-specific memory.
     * For CMSIS RFFT F32 native backend:
     *   backendScratch       -> float packed buffer, length >= fftSize
     *   backendScratchLength -> number of float elements in backendScratch
     *   backendState         -> FFTA_CmsisRfftF32State*
     *   backendStateBytes    -> sizeof(FFTA_CmsisRfftF32State)
     * For portable reference backend these fields can be NULL/0.
     */
    float* backendScratch;
    uint32_t backendScratchLength;
    void* backendState;
    uint32_t backendStateBytes;
} FFTA_WorkBuffersF32;

#ifdef __cplusplus
}
#endif

#endif /* FFTA_TYPES_H */
