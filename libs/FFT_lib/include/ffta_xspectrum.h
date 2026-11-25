/* =====================================================================
 * ffta_xspectrum.h - two-channel analysis: FRF, coherence, correlation.
 *
 * Everything in this library until now looked at ONE signal. This
 * module looks at the RELATIONSHIP between two, which is a different
 * and much larger class of measurement:
 *
 *   - Experimental modal analysis and structural health: hammer or
 *     shaker in, accelerometer out, and the frequency response
 *     function between them carries the resonances, the damping and
 *     the mode shapes.
 *   - Acoustics: loudspeaker in, microphone out - room response.
 *   - Control systems: the measured plant transfer function.
 *   - Sonar, radar, ultrasound, fault location: the delay between
 *     two receptions of the same signal, from cross-correlation.
 *   - Any noise hunt where you need to know whether channel A is
 *     actually CAUSING what you see on channel B.
 *
 * Three things live here:
 *
 *   1. Cross- and auto-spectra, accumulated across frames.
 *   2. The frequency response function, in its three standard
 *      estimators, with coherence as the quality metric.
 *   3. Correlation via FFT, and time-delay estimation from it.
 *
 * ---------------------------------------------------------------------
 * THE ONE THING TO UNDERSTAND BEFORE USING THIS
 *
 * A frequency response function computed from a SINGLE frame is not
 * a measurement. With one average the coherence is EXACTLY 1.0 at
 * every frequency - not because the measurement is perfect, but
 * because with one sample of each spectrum the Cauchy-Schwarz
 * inequality is met with equality and the arithmetic cannot produce
 * anything else. It is the most common mistake in two-channel
 * measurement, and it looks like a flawless result.
 *
 * This module therefore refuses to report coherence until at least
 * two frames have been accumulated, and the FRF carries the frame
 * count so a caller cannot silently publish a one-frame answer.
 * ---------------------------------------------------------------------
 *
 * No heap, no state of its own: the accumulators are caller-owned
 * arrays, following the same rule as the CISPR detectors.
 *
 * WHAT THIS IS NOT: it is not a modal curve-fitter. It produces the
 * FRF and the coherence; extracting poles, residues and mode shapes
 * from a set of FRFs is a separate (and much bigger) problem.
 * ===================================================================== */
#ifndef FFTA_XSPECTRUM_H
#define FFTA_XSPECTRUM_H

#include <stdint.h>
#include <stdbool.h>
#include <stddef.h>
#include "ffta_types.h"
#include "ffta_status.h"

#ifdef __cplusplus
extern "C" {
#endif

/* ---- 1. accumulated cross- and auto-spectra ----------------------- */

/* Caller-owned accumulator. The three arrays must each hold `bins`
 * entries and must outlive the accumulator; this struct only borrows
 * them. Nothing here allocates.
 *
 * Conventions, stated because libraries disagree and a wrong one
 * silently flips the sign of every phase:
 *   gxy[k] accumulates conj(X[k]) * Y[k], with X the INPUT (force,
 *   drive, reference) and Y the OUTPUT (response, measurement).
 * With that convention H1 = Gxy/Gxx comes out as Y/X, which is the
 * direction everyone means by "the transfer function". */
typedef struct {
    float*          gxx;    /* input auto-spectrum,  `bins` floats     */
    float*          gyy;    /* output auto-spectrum, `bins` floats     */
    FFTA_Complex32* gxy;    /* cross-spectrum, `bins` complex          */
    uint32_t        bins;
    uint32_t        frames; /* how many have been accumulated          */
} FFTA_XSpectrum;

/* Bind the caller's arrays and zero them. */
FFTA_Status FFTA_XSpectrumInit(FFTA_XSpectrum* acc,
                               float* gxxStorage, float* gyyStorage,
                               FFTA_Complex32* gxyStorage, uint32_t bins);

/* Zero the sums without rebinding. */
FFTA_Status FFTA_XSpectrumReset(FFTA_XSpectrum* acc);

/* Fold one frame in. `x` and `y` are one-sided spectra of the same
 * length as the accumulator, from the same windowed block of the two
 * channels. They must be time-aligned: a one-sample skew between the
 * channels is a linear phase ramp across the whole FRF, which reads
 * as a delay that is not there. */
FFTA_Status FFTA_XSpectrumAccumulate(FFTA_XSpectrum* acc,
                                     const FFTA_Complex32* x,
                                     const FFTA_Complex32* y);

/* ---- 2. the frequency response function --------------------------- */

typedef enum {
    FFTA_FRF_H1 = 0,  /* Gxy/Gxx  - assumes noise on the OUTPUT        */
    FFTA_FRF_H2,      /* Gyy/Gyx  - assumes noise on the INPUT         */
    FFTA_FRF_HV       /* geometric mean of the two                     */
} FFTA_FrfEstimator;

/* Which to use, in one paragraph, because picking wrong biases the
 * answer rather than breaking it:
 *
 * H1 is the default for impact testing. Its blind spot is at the
 * RESONANCES: there the structure's impedance collapses, so very
 * little force is needed, the force channel works closest to its own
 * noise, and that noise inflates Gxx - the denominator. H1 therefore
 * sits BELOW the true curve exactly at the peaks, and since peak
 * height is what damping is read from, H1 systematically
 * OVER-estimates damping.
 *
 * H2 fails in the opposite place. At the ANTIRESONANCES the response
 * is tiny, output noise inflates Gyy - now the numerator - and H2
 * props the valleys UP above the truth.
 *
 * The two bracket the truth, and the gap between them is not an
 * independent piece of evidence: |H1|/|H2| IS the coherence. Where
 * they disagree you are choosing between two educated guesses. */

typedef struct {
    FFTA_Complex32 h;          /* the estimate                         */
    float          magnitude;
    float          phaseRad;
    float          coherence;  /* 0..1, or -1 when not yet meaningful  */
} FFTA_FrfBin;

/* Evaluate the FRF at one bin. */
FFTA_Status FFTA_FrfBinF32(const FFTA_XSpectrum* acc, uint32_t bin,
                           FFTA_FrfEstimator est, FFTA_FrfBin* out);

/* Evaluate the whole FRF into caller arrays. Any of `h`, `magnitude`,
 * `phaseRad` and `coherence` may be NULL if not wanted; each that is
 * supplied must hold `acc->bins` entries. */
FFTA_Status FFTA_FrfF32(const FFTA_XSpectrum* acc, FFTA_FrfEstimator est,
                        FFTA_Complex32* h, float* magnitude,
                        float* phaseRad, float* coherence);

/* Magnitude-squared coherence at one bin.
 *
 * Returns FFTA_ERR_NOT_INITIALIZED when fewer than two frames have
 * been accumulated. This is deliberate and is the single most
 * important guard in this module: with one frame the answer is
 * arithmetically forced to 1.0 and means nothing. */
FFTA_Status FFTA_CoherenceBinF32(const FFTA_XSpectrum* acc, uint32_t bin,
                                 float* out);

/* A whole-band quality summary, so a caller can accept or reject a
 * measurement without eyeballing a curve. */
typedef struct {
    uint32_t frames;
    uint32_t binsConsidered;
    uint32_t binsBelowThreshold;
    float    meanCoherence;
    float    minCoherence;
    uint32_t worstBin;
    bool     trustworthy;   /* frames >= 2 and mean above threshold    */
} FFTA_CoherenceReport;

/* Summarise coherence over a bin range (inclusive). Pass
 * `threshold` as the acceptance level - 0.9 is a common default for
 * modal work. Bin 0 is skipped: DC coherence is meaningless and
 * routinely drags a mean down for no reason. */
FFTA_Status FFTA_CoherenceReportF32(const FFTA_XSpectrum* acc,
                                    uint32_t firstBin, uint32_t lastBin,
                                    float threshold,
                                    FFTA_CoherenceReport* out);

/* ---- 3. correlation and time-delay estimation --------------------- */

/* Cross-correlation of two real signals, via FFT.
 *
 * r[lag] estimates sum_n a[n] * b[n + lag - maxLag], so the output
 * index `maxLag` is zero lag and the array runs from -maxLag to
 * +maxLag: `out` must hold 2*maxLag+1 floats.
 *
 * `fftSize` must be a power of two and AT LEAST 2*length, because the
 * FFT gives CIRCULAR correlation: without that headroom, energy that
 * runs off one end wraps around and reappears at the other as a
 * phantom peak at a plausible-looking lag. The size check is enforced
 * rather than documented.
 *
 * `work` is caller-owned scratch of 2*fftSize complex entries.
 *
 * `normalize` divides by sqrt(Raa(0)*Rbb(0)), giving the correlation
 * COEFFICIENT: +1 identical, 0 unrelated, -1 inverted. Leave it off
 * to keep raw energy units. */
FFTA_Status FFTA_CrossCorrelateF32(const float* a, const float* b,
                                   uint32_t length, uint32_t fftSize,
                                   FFTA_Complex32* work,
                                   float* out, uint32_t maxLag,
                                   bool normalize);

/* Auto-correlation: the same call with b = a. Useful for periodicity
 * hunting where the period is buried in noise. */
FFTA_Status FFTA_AutoCorrelateF32(const float* a, uint32_t length,
                                  uint32_t fftSize, FFTA_Complex32* work,
                                  float* out, uint32_t maxLag,
                                  bool normalize);

typedef struct {
    int32_t lagSamples;      /* integer peak                           */
    float   lagSubSample;    /* parabolic-interpolated peak            */
    float   delaySeconds;
    float   peakValue;
    float   confidence;      /* peak over the next-highest peak        */
    bool    bReferenceLeads; /* true when b arrives FIRST              */
} FFTA_DelayEstimate;

/* Estimate the delay between two signals from their cross-correlation.
 *
 * `r` is the output of FFTA_CrossCorrelateF32 with 2*maxLag+1 entries.
 * The integer peak is refined by parabolic interpolation, which buys
 * roughly a tenth of a sample on a clean broadband signal - the
 * difference between 3.4 mm and 34 mm of ultrasonic path at 1 MHz.
 *
 * `confidence` is the ratio of the main peak to the highest peak
 * outside its immediate neighbourhood. It is a SEPARATION MARGIN, not
 * a probability: 1.0 means a second lag is just as good an answer. */
FFTA_Status FFTA_DelayEstimateF32(const float* r, uint32_t maxLag,
                                  float sampleRate,
                                  FFTA_DelayEstimate* out);

#ifdef __cplusplus
}
#endif

#endif /* FFTA_XSPECTRUM_H */
