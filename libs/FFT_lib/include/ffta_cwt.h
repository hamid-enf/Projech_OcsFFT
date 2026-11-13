/* =====================================================================
 * ffta_cwt.h - the Morlet continuous wavelet transform (scalogram).
 *
 * WHY A WAVELET WHEN THERE IS ALREADY AN STFT. The STFT picks ONE
 * window length and therefore one time/frequency trade for the whole
 * plot: wide enough to separate two close tones and it smears the
 * click that caused them; narrow enough to time the click and the
 * tones merge. The CWT scales the window WITH the frequency - many
 * cycles of a slow component, few cycles of a fast one - so a
 * transient and a steady tone can be read off the SAME picture.
 *
 * What that buys on real hardware:
 *   - a converter's start-up transient, timed to the sample, while the
 *     steady switching line stays resolved;
 *   - arc / partial-discharge events, which are broadband and short:
 *     an STFT row either misses them or blurs them;
 *   - a mechanical impact (bearing spall, gear chip) whose ringdown
 *     decays across scales;
 *   - any chirp - the ridge TRACKS the instantaneous frequency, which
 *     is exactly what a fixed-window spectrogram cannot do.
 *
 * THE CONTRACT. This is the C twin of the C# CwtAnalysis, and it is
 * deliberately the same arithmetic so the two stacks agree:
 *
 *   - Morlet, omega0 = 6 (the standard choice: ~6 oscillations under
 *     the Gaussian, the usual admissibility compromise);
 *   - scales a = 4 * 2^(m/voices), m = 0 .. octaves*voices-1, so the
 *     finest scale spans 4 samples;
 *   - the scale-frequency map f(a) = omega0*fs / (2*pi*a) - exact, a
 *     pure formula, not a fit;
 *   - L1 normalisation: the 1/a rides INSIDE the kernel. Without it a
 *     Morlet's response to an equal-amplitude tone grows with a and
 *     the scalogram brightens ~6 dB per octave toward the coarse rows
 *     - a flat spectrum reads as "bass heavy". With it, two
 *     equal-amplitude tones an octave apart read within 1 dB;
 *   - the cone of influence, sqrt(2)*a samples (Torrence-Compo
 *     e-folding): within that many samples of either edge the
 *     correlation is missing kernel mass and the value is NOT
 *     trustworthy. It is reported, never silently hidden;
 *   - the kernel is truncated where the Gaussian falls to 1e-4 of its
 *     peak, half = ceil(a * sqrt(2*ln(1e4))) ~= 4.292*a.
 *
 * COST. Direct correlation is O(scales * n * kernel) and dies on real
 * records (96 scales x 32768 samples is ~1.4e10 multiply-accumulates).
 * This runs the FFT correlation instead:
 *     W(a,b) = IFFT( FFT(x) . conj(FFT(psi_a)) )
 * at L = pow2 >= n + half(largest). The pad law is exact and load
 * bearing: at L == n the kernel's negative taps wrap onto real samples
 * at the far end and the first and last columns are quietly wrong.
 *
 * NO HEAP, as everywhere in FFTA: the caller owns the work buffer and
 * every output array. Size them with the helpers below.
 * ===================================================================== */
#ifndef FFTA_CWT_H
#define FFTA_CWT_H

#include "ffta_types.h"
#include "ffta_status.h"

#ifdef __cplusplus
extern "C" {
#endif

/* The Morlet central frequency. */
#define FFTA_CWT_OMEGA0 6.0f

/* Bounds - the same refusals the C# side makes. */
#define FFTA_CWT_MIN_SAMPLES 16u
#define FFTA_CWT_MAX_OCTAVES 8u
#define FFTA_CWT_MAX_VOICES  12u

typedef struct {
    float    sampleRateHz;
    uint32_t octaves;   /* 1..8  */
    uint32_t voices;    /* 1..12 - scales per octave */
} FFTA_CwtConfig;

/* The result. Every pointer is CALLER-OWNED; FFTA_CwtAnalyzeF32 fills
 * what they point at and never allocates. magnitudeSq is row-major,
 * scaleCount rows of `samples` columns: magnitudeSq[m*samples + b]. */
typedef struct {
    uint32_t scaleCount;
    uint32_t samples;
    float    sampleRateHz;
    float*   scaleSamples;   /* [scaleCount] a, in samples        */
    float*   frequencyHz;    /* [scaleCount] f(a)                 */
    float*   coiSamples;     /* [scaleCount] sqrt(2)*a            */
    float*   magnitudeSq;    /* [scaleCount * samples] |W(a,b)|^2 */
} FFTA_CwtResult;

/* ---- sizing helpers: call these BEFORE allocating ----------------- */

/* Number of scales = octaves * voices. 0 when the arguments are out of
 * range (so a caller that forgets to validate allocates nothing). */
uint32_t FFTA_CwtScaleCount(uint32_t octaves, uint32_t voices);

/* The largest scale's kernel half-width, in samples. */
uint32_t FFTA_CwtKernelHalf(float scaleSamples);

/* The FFT length the transform will use: pow2 >= n + half(largest).
 * Returns 0 if the configuration is impossible. */
uint32_t FFTA_CwtTransformLength(uint32_t samples, uint32_t octaves,
                                 uint32_t voices);

/* Work buffer size in FFTA_Complex32 units: 3 * transformLength
 * (the signal spectrum, the per-scale kernel, the product). */
uint32_t FFTA_CwtWorkComplex(uint32_t samples, uint32_t octaves,
                             uint32_t voices);

/* The shortest record this configuration can analyse: the largest
 * wavelet must fit, need = 2*half(largest) + 1. Asking for 8 octaves
 * of a 1 kHz record is refused, not silently truncated. */
uint32_t FFTA_CwtMinimumSamples(uint32_t octaves, uint32_t voices);

/* The scale-frequency map, exposed because callers label axes with it. */
float FFTA_CwtScaleFrequencyHz(float scaleSamples, float sampleRateHz);

/* ---- the transform ------------------------------------------------ */

/* Fills `out` (whose four arrays the caller has sized with the helpers
 * above). `work` needs FFTA_CwtWorkComplex entries.
 * FFTA_ERR_NULL for a missing pointer, FFTA_ERR_BAD_CONFIG for an
 * out-of-range config, FFTA_ERR_SIZE for a record too short to hold
 * the largest wavelet or a work buffer that is too small. */
FFTA_Status FFTA_CwtAnalyzeF32(const float* samples, uint32_t n,
                               const FFTA_CwtConfig* cfg,
                               FFTA_CwtResult* out,
                               FFTA_Complex32* work, uint32_t workLength);

/* ---- reading the picture ------------------------------------------ */

/* THE RIDGE: for every time b, the scale carrying the most energy and
 * the frequency that maps to. This is the instantaneous-frequency
 * track - the thing a fixed-window spectrogram cannot give you - and
 * it is what you plot over a chirp, a start-up ramp, or a PLL pulling
 * into lock. Both outputs hold `samples` entries; either may be NULL.
 *
 * With `excludeCoi` the columns within the WIDEST cone of either edge
 * are zeroed in ridgeHz. The widest, not each scale's own: if the
 * coarse scales are dropped individually the argmax runs over the
 * surviving fine ones and returns a confident, badly high answer
 * (measured ~24 voices of error at a chirp's start). A ridge means
 * nothing unless every scale was allowed to compete for it. */
FFTA_Status FFTA_CwtRidgeF32(const FFTA_CwtResult* r, bool excludeCoi,
                             float* ridgeHz, float* ridgeMagnitude);

/* Total energy per scale, summed over time and skipping the cone of
 * influence - the scalogram's answer to "which bands carry the signal"
 * (a time-marginal). `energy` holds scaleCount entries. */
FFTA_Status FFTA_CwtScaleEnergyF32(const FFTA_CwtResult* r, float* energy);

#ifdef __cplusplus
}
#endif

#endif /* FFTA_CWT_H */
