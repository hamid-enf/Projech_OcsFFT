/* =====================================================================
 * ffta_features.h - spectral descriptors and MFCC.
 *
 * The features that turn a spectrum into a SMALL FIXED-LENGTH vector
 * a classifier can consume. This is the bridge between this library
 * and anything that learns:
 *
 *   - audio: instrument and genre recognition, speech vs music,
 *     keyword spotting, acoustic scene classification
 *   - machine condition monitoring: a trendable health index that is
 *     not tied to one fault frequency, which matters because most
 *     real faults do not announce themselves on a known line
 *   - leak detection, bearing wear, valve and pump diagnostics
 *   - quality control on production lines, where "does this sound
 *     like the good ones?" is the actual question
 *   - any anomaly detector, where the spectrum itself is too big and
 *     too variable to feed a model directly
 *
 * Two layers:
 *
 *   1. Spectral MOMENTS and shape descriptors. Centroid, spread,
 *      skewness, kurtosis, flatness, rolloff, entropy, slope, crest.
 *      Cheap, interpretable, and sufficient on their own for a
 *      surprising number of monitoring jobs.
 *
 *   2. MEL-frequency cepstral coefficients. The standard front end
 *      for speech and most audio ML: a mel-spaced filter bank,
 *      logarithm, and a DCT to decorrelate. The DCT is exposed
 *      separately because it is useful in its own right.
 *
 * No heap: the mel filter bank is computed on the fly from its
 * parameters rather than stored, which costs a little arithmetic and
 * saves the caller a large table they would otherwise have to own.
 *
 * WHAT THIS IS NOT: these are features, not decisions. A spectral
 * flatness of 0.8 does not mean "broken" in any absolute sense - it
 * means this spectrum is noise-like, and whether that is normal is
 * a question about THIS machine, answered by a baseline.
 * ===================================================================== */
#ifndef FFTA_FEATURES_H
#define FFTA_FEATURES_H

#include <stdint.h>
#include <stdbool.h>
#include <stddef.h>
#include "ffta_types.h"
#include "ffta_status.h"

#ifdef __cplusplus
extern "C" {
#endif

/* ---- 1. spectral shape -------------------------------------------- */

typedef struct {
    float centroidHz;   /* the spectrum's centre of mass - "brightness" */
    float spreadHz;     /* std deviation about the centroid            */
    float skewness;     /* asymmetry; 0 is symmetric                   */
    float kurtosis;     /* peakedness; 3 is Gaussian                   */
    float flatness;     /* geometric/arithmetic mean, 0..1             */
    float flatnessDb;   /* the same in dB, which is how it is read     */
    float rolloffHz;    /* frequency below which `rolloffPercent` sits */
    float entropy;      /* 0..1, normalised Shannon entropy            */
    float slopeDbPerKhz;/* linear regression of level against frequency*/
    float crest;        /* peak bin over RMS across bins               */
    float peakHz;
    float totalPower;
} FFTA_SpectralFeatures;

/* Compute the shape descriptors from an amplitude spectrum.
 *
 * `amplitude` holds `bins` peak amplitudes. The moments are taken
 * over the MAGNITUDE distribution, which is the convention the audio
 * literature and MATLAB's spectralCentroid use; feeding power
 * instead shifts every moment and is a common source of
 * irreproducible feature values.
 *
 * Bin 0 is EXCLUDED from every statistic. A DC offset is not a
 * frequency, and leaving it in drags the centroid toward zero by an
 * amount that depends on the coupling of the front end rather than
 * on the signal.
 *
 * `rolloffPercent` is typically 85 or 95. */
FFTA_Status FFTA_SpectralFeaturesF32(const float* amplitude, uint32_t bins,
                                     uint32_t fftSize, float sampleRate,
                                     float rolloffPercent,
                                     FFTA_SpectralFeatures* out);

/* Spectral flux: how much the spectrum CHANGED since the last frame.
 * The standard onset detector, and a good novelty signal for
 * condition monitoring.
 *
 * `previous` is the caller-owned amplitude spectrum of the preceding
 * frame and is UPDATED in place to the current one, so a caller can
 * run this in a loop with one buffer. Pass `rectify` true to count
 * only increases, which is what onset detection wants - a note
 * ending is not an onset. */
FFTA_Status FFTA_SpectralFluxF32(const float* amplitude, float* previous,
                                 uint32_t bins, bool rectify,
                                 float* out);

/* ---- 2. mel scale and MFCC ---------------------------------------- */

/* mel = 2595 * log10(1 + hz/700), and its inverse. */
float FFTA_HzToMel(float hz);
float FFTA_MelToHz(float mel);

/* Maximum filters this module will build in one call. 40 is the
 * usual choice for speech at 16 kHz; 26 is also common. */
#define FFTA_MEL_MAX_FILTERS 64u

/* Mel filter-bank energies.
 *
 * `energies` receives `filterCount` values: the triangular-weighted
 * sum of spectral POWER in each mel band. Triangles are spaced
 * equally in mel, each spanning from the previous centre to the
 * next, so adjacent filters overlap by half - that overlap is what
 * makes the representation smooth under small pitch changes.
 *
 * FFTA_ERR_SIZE if the FFT resolution cannot support the requested
 * filter count: at the bottom of the mel scale the triangles get
 * very narrow, and with too few bins per filter some come out empty.
 * An empty filter becomes log(0) downstream, so this is caught here
 * rather than producing a vector full of -infinity. */
FFTA_Status FFTA_MelFilterBankF32(const float* amplitude, uint32_t bins,
                                  uint32_t fftSize, float sampleRate,
                                  float lowHz, float highHz,
                                  uint32_t filterCount, float* energies);

/* DCT-II, orthonormal scaling, the transform MFCC uses to
 * decorrelate the log filter energies.
 *
 * O(N*M) direct evaluation. That is deliberate: MFCC asks for about
 * 13 coefficients from about 40 inputs, so a fast DCT would add
 * machinery and complexity to save a few hundred multiplies. */
FFTA_Status FFTA_Dct2F32(const float* input, uint32_t inputLength,
                         float* output, uint32_t outputLength);

/* Mel-frequency cepstral coefficients, end to end.
 *
 * `coefficients` receives `coeffCount` values. Coefficient 0 is the
 * overall log energy and is usually dropped or replaced, because it
 * tracks how loud the signal was rather than what it was.
 *
 * `lifter` applies the usual sinusoidal liftering when > 0 (22 is
 * the common value), which evens out the magnitudes of the higher
 * coefficients so a distance metric is not dominated by the first
 * few. Pass 0 to skip it. */
FFTA_Status FFTA_MfccF32(const float* amplitude, uint32_t bins,
                         uint32_t fftSize, float sampleRate,
                         float lowHz, float highHz,
                         uint32_t filterCount, float* coefficients,
                         uint32_t coeffCount, float lifter);

#ifdef __cplusplus
}
#endif

#endif /* FFTA_FEATURES_H */
