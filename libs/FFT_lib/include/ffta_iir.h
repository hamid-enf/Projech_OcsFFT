/* =====================================================================
 * ffta_iir.h - TIME-DOMAIN IIR filtering (biquad cascades).
 *
 * Why this exists: until v3 the library could only filter by zeroing
 * FFT bins. That is fine for display, but it cannot do the jobs the
 * instrument actually needs:
 *
 *   - filter a CONTINUOUS sample stream (bin-zeroing works on one
 *     4096-point block and leaves block-edge discontinuities);
 *   - run a filter AHEAD of the FFT (anti-alias/decimation, DC block,
 *     mains-hum removal before you measure a 90 dB spur);
 *   - envelope demodulation, which needs a real band-pass around a
 *     resonance and a real low-pass on the rectified signal;
 *   - weighting curves (A-weighting) that are defined as analog poles.
 *
 * Design: every response is realised as a cascade of BIQUADS in
 * transposed direct-form II, which is the numerically well-behaved
 * choice in single precision. Coefficients come from the analog
 * prototype -- poles AND zeros -- carried through the low-pass to
 * LP/HP/BP/BS transformation, the bilinear map and frequency
 * pre-warping, so the band edge lands where the caller asked.
 * Sections are then paired pole-nearest-zero before being emitted,
 * which keeps each section's own gain near unity instead of letting
 * one section peak and clip in float32.
 *
 * NO HEAP: the caller owns the FFTA_BiquadCascade and its stage array,
 * exactly like FFTA_WorkBuffersF32.
 * ===================================================================== */
#ifndef FFTA_IIR_H
#define FFTA_IIR_H

#include <stdint.h>
#include <stdbool.h>
#include "ffta_status.h"

#ifdef __cplusplus
extern "C" {
#endif

/* Max biquad stages in one cascade. 8 stages = 16th order, far beyond
 * what a 4096-point measurement chain needs. */
#ifndef FFTA_MAX_BIQUAD_STAGES
#define FFTA_MAX_BIQUAD_STAGES 8u
#endif

/* One section: y = b0 x + b1 x1 + b2 x2 - a1 y1 - a2 y2  (a0 normalised) */
typedef struct {
    float b0, b1, b2;
    float a1, a2;
    float z1, z2;        /* transposed DF-II state */
} FFTA_Biquad;

typedef struct {
    FFTA_Biquad stage[FFTA_MAX_BIQUAD_STAGES];
    uint32_t    stages;
    float       gain;        /* overall scalar applied at the input */
    float       sampleRate;
    /* design echo - what the cascade actually realises */
    float       cutoffHz;
    float       cutoff2Hz;
    uint32_t    order;
} FFTA_BiquadCascade;

typedef enum {
    FFTA_IIR_BUTTERWORTH = 0,  /* maximally flat passband           */
    FFTA_IIR_CHEBYSHEV1,       /* ripple in passband, steeper skirt */
    FFTA_IIR_CHEBYSHEV2,       /* flat passband, ripple in stopband */
    FFTA_IIR_BESSEL            /* maximally flat GROUP DELAY - the
                                * one to use when the waveform SHAPE
                                * matters (ripple, switching edges)  */
} FFTA_IirFamily;

typedef enum {
    FFTA_IIR_LOWPASS = 0,
    FFTA_IIR_HIGHPASS,
    FFTA_IIR_BANDPASS,
    FFTA_IIR_BANDSTOP
} FFTA_IirResponse;

typedef struct {
    FFTA_IirFamily   family;
    FFTA_IirResponse response;
    uint32_t order;        /* 1..16; band types use order/2 per side  */
    float    sampleRate;
    float    cutoffHz;     /* LP/HP: -3 dB. BP/BS: lower edge         */
    float    cutoff2Hz;    /* BP/BS: upper edge                       */
    float    rippleDb;     /* Chebyshev-1 passband ripple (def 0.5)   */
    float    stopDb;       /* Chebyshev-2 stopband attenuation (40)   */
} FFTA_IirSpec;

/* ---- design ------------------------------------------------------ *
 * WHAT `cutoffHz` MEANS depends on the family, because each family
 * defines its own edge. At cutoffHz (and at cutoff2Hz for band
 * types) the response is:
 *
 *   Butterworth  -3.0103 dB
 *   Chebyshev-1  -rippleDb      (the edge IS the end of the ripple)
 *   Chebyshev-2  -stopDb        (the edge IS the start of the stop
 *                                band -- ask for 40 dB and 40 dB is
 *                                what you get, at every order)
 *   Bessel       -3.0103 dB     (magnitude-normalised)
 *
 * `order` is the TOTAL order. For band types the prototype is
 * order/2 and the band transformation doubles it, so an odd request
 * is rounded DOWN to the even order actually realisable; `out->order`
 * reports what was built, which for an odd request is not the number
 * that was asked for. Check it if it matters.
 *
 * LIMITS: order 1..16, and Bessel only to 8 (prototype order 8, so
 * Bessel band types reach 16) -- beyond that FFTA_ERR_UNSUPPORTED.
 * An unknown family or response is FFTA_ERR_BAD_CONFIG, never a
 * silent substitution.
 *
 * ACCURACY: sections are stored in float32, which sets a floor on how
 * low a cutoff can go before the poles crowd z = 1 and quantisation
 * moves the edge. Measured on Butterworth low-pass at 48 kHz, the
 * cutoff error stays under 0.1 dB while
 *
 *   cutoffHz / sampleRate  >  1.5e-4   for order <= 12   (7 Hz)
 *   cutoffHz / sampleRate  >  6.0e-4   for order 16      (28 Hz)
 *
 * and degrades fast below that: order 8 at 1 Hz / 48 kHz reads
 * -27 dB at its own cutoff. Decimate first if you need a lower
 * corner; that is cheaper and better conditioned than a 16th-order
 * section at fc/fs = 2e-5. */
FFTA_Status FFTA_IirDesign(const FFTA_IirSpec* spec, FFTA_BiquadCascade* out);

/* Single-section helpers (RBJ audio-EQ cookbook forms). */
FFTA_Status FFTA_BiquadLowPass(FFTA_BiquadCascade* c, float fs, float fc, float q);
FFTA_Status FFTA_BiquadHighPass(FFTA_BiquadCascade* c, float fs, float fc, float q);
FFTA_Status FFTA_BiquadBandPass(FFTA_BiquadCascade* c, float fs, float fc, float q);
FFTA_Status FFTA_BiquadNotch(FFTA_BiquadCascade* c, float fs, float fc, float q);
FFTA_Status FFTA_BiquadAllPass(FFTA_BiquadCascade* c, float fs, float fc, float q);
FFTA_Status FFTA_BiquadPeakingEq(FFTA_BiquadCascade* c, float fs, float fc,
                                 float q, float gainDb);
FFTA_Status FFTA_BiquadLowShelf(FFTA_BiquadCascade* c, float fs, float fc,
                                float q, float gainDb);
FFTA_Status FFTA_BiquadHighShelf(FFTA_BiquadCascade* c, float fs, float fc,
                                 float q, float gainDb);

/* DC blocker: one-pole high-pass at fcHz. The cheapest way to kill the
 * offset that otherwise smears bin 0 across a ripple measurement. */
FFTA_Status FFTA_BiquadDcBlocker(FFTA_BiquadCascade* c, float fs, float fcHz);

/* Mains hum killer: a notch at f0 plus notches at its harmonics.
 * harmonics=3 at f0=50 removes 50/100/150 Hz. This is the single most
 * requested filter in field instruments.
 *
 * PRECISION NOTE: notch depth is limited by float32 coefficient
 * resolution when f0/fs is very small. Measured at q=35: a 50 Hz notch
 * reaches about -30 dB at fs=48 kHz (f0/fs = 1e-3) but over -55 dB by
 * the second harmonic. If you need a deeper null on a low f0, either
 * decimate first (FFTA_Decimate) or remove the line spectrally with
 * FFTA_CreateMultiNotchMaskF32, which has no such limit. */
FFTA_Status FFTA_IirMainsNotch(FFTA_BiquadCascade* c, float fs, float mainsHz,
                               uint32_t harmonics, float q);

/* A-weighting (IEC 61672) - acoustic loudness weighting.
 * H(s) = k s^4 / ((s+w1)^2 (s+w2)(s+w3)(s+w4)^2), poles at 20.598997,
 * 107.65265, 737.86223 and 12194.217 Hz, normalised to 0 dB at 1 kHz.
 * Every pole is PRE-WARPED so it lands on its specified frequency.
 *
 * Accuracy vs the exact analog curve (measured, worst |error|):
 *      fs = 48 kHz : 0.04 dB to 1 kHz, 0.70 dB at 8 kHz, 3.0 dB at 16 kHz
 *      fs = 96 kHz : 0.48 dB worst over the whole audio band
 *      fs = 192 kHz: 0.11 dB worst
 * The residue is the bilinear transform's own frequency compression
 * near Nyquist, not a coefficient error - it shrinks with the rate.
 * Up to 10 kHz at 48 kHz the curve is inside IEC 61672 class 1. */
FFTA_Status FFTA_IirAWeighting(FFTA_BiquadCascade* c, float fs);

/* ---- run --------------------------------------------------------- */
void FFTA_BiquadReset(FFTA_BiquadCascade* c);

/* Returns 0 for a NULL cascade. This is the library's only per-sample
 * entry point with no status to return, so the refusal has to be in
 * the value: a mis-wired filter goes silent rather than taking the
 * process down. Every other NULL argument in the public surface
 * already comes back as FFTA_ERR_NULL. */
float FFTA_BiquadProcessSample(FFTA_BiquadCascade* c, float x);
FFTA_Status FFTA_BiquadProcessBlock(FFTA_BiquadCascade* c, const float* in,
                                    float* out, uint32_t length);

/* Zero-phase forward-reverse pass (the "filtfilt" of the embedded
 * world): doubles the order and removes ALL phase distortion, so a
 * filtered transient keeps its true timing. Needs the whole block in
 * memory, which is the normal case here (N<=4096). */
FFTA_Status FFTA_BiquadProcessBlockZeroPhase(FFTA_BiquadCascade* c,
                                             const float* in, float* out,
                                             uint32_t length);

/* Steady-state magnitude response at one frequency, in dB. Lets a
 * caller PLOT or verify the filter it just designed. */
float FFTA_BiquadMagnitudeDb(const FFTA_BiquadCascade* c, float freqHz);
float FFTA_BiquadGroupDelaySamples(const FFTA_BiquadCascade* c, float freqHz);

#ifdef __cplusplus
}
#endif

#endif /* FFTA_IIR_H */
