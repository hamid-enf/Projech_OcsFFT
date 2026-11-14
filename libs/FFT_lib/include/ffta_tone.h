/* =====================================================================
 * ffta_tone.h - single-frequency detection and high-resolution zoom.
 *
 * The FFT answers "what is in this signal?" across the whole band at
 * a fixed resolution. Two very common jobs are not that question,
 * and using an FFT for them is either wasteful or impossible:
 *
 *   1. "Is THIS ONE frequency present?" - DTMF digits, pilot tones,
 *      call-progress tones, a 50 Hz mains component, the carrier of
 *      an ultrasonic flow meter, an AC-coupled reference. You want
 *      one bin, not a thousand. The GOERTZEL algorithm computes that
 *      one bin as a second-order recursive filter, in O(N) with two
 *      state variables - cheap enough to run inside the same
 *      interrupt that is collecting the samples, and it works for
 *      any block length, not just powers of two.
 *
 *   2. "What EXACTLY is the frequency in this narrow band?" - the
 *      MCSA rotor-bar sidebands two hertz from a towering
 *      fundamental, two spectral lines inside one FFT bin, the
 *      precise carrier of a narrowband emitter, a structural
 *      resonance whose damping you want. Here the FFT's resolution
 *      fs/N is the binding constraint, and the usual answer - a much
 *      longer record - may be unavailable or physically meaningless.
 *      The CHIRP-Z TRANSFORM puts all its output points inside a
 *      band you choose, so resolution becomes (f2-f1)/M and is
 *      decoupled from the record length.
 *
 * Both are classical, both are exact, and neither is an
 * approximation of the FFT: Goertzel evaluates the DFT sum for one
 * k, and the CZT evaluates the z-transform along an arbitrary arc of
 * the unit circle.
 *
 * No heap; the CZT's scratch is caller-owned.
 *
 * WHAT THIS IS NOT: zooming does not create information that the
 * record length did not capture. A CZT over a 1 Hz band of a 0.1 s
 * record gives you finely spaced samples of a 10 Hz-wide smear - the
 * points get closer together, the underlying resolution does not
 * improve. The functions below report the honest limit alongside the
 * requested spacing so the two cannot be confused.
 * ===================================================================== */
#ifndef FFTA_TONE_H
#define FFTA_TONE_H

#include <stdint.h>
#include <stdbool.h>
#include <stddef.h>
#include "ffta_types.h"
#include "ffta_status.h"

#ifdef __cplusplus
extern "C" {
#endif

/* ---- 1. Goertzel -------------------------------------------------- */

typedef struct {
    float    frequencyHz;   /* the frequency actually evaluated        */
    float    magnitude;     /* peak amplitude, same units as input     */
    float    phaseRad;
    float    power;         /* magnitude^2 / 2, i.e. mean-square       */
    float    binOffset;     /* requested bin index, fractional         */
} FFTA_GoertzelResult;

/* Evaluate one frequency of the DFT of `samples`.
 *
 * `targetHz` need not land on an FFT bin; the generalised form used
 * here accepts a fractional bin index. Be aware of what that means:
 * off-bin, the result still carries the leakage of a rectangular
 * window unless the caller windowed the block first. For detection
 * (is the tone there?) that is fine. For measurement (how big is
 * it?) window the block and divide by the window's coherent gain.
 *
 * `blockLength` is free - no power-of-two constraint. For a clean
 * on-bin answer choose it so that blockLength * targetHz / sampleRate
 * is an integer; FFTA_GoertzelIdealLength does that for you. */
FFTA_Status FFTA_GoertzelF32(const float* samples, uint32_t blockLength,
                             float sampleRate, float targetHz,
                             FFTA_GoertzelResult* out);

/* The shortest block at least `minLength` long that puts `targetHz`
 * exactly on a bin, so the tone does not leak. Returns 0 if no such
 * length exists at or below `maxLength`. */
uint32_t FFTA_GoertzelIdealLength(float sampleRate, float targetHz,
                                  uint32_t minLength, uint32_t maxLength);

/* Evaluate several frequencies over the same block in one pass.
 * `targetsHz` and `out` each hold `count` entries. This is the shape
 * every real tone-detection job takes: you are nearly always looking
 * for a SET of frequencies, and the break-even against a full FFT
 * sits at roughly log2(N) targets. */
FFTA_Status FFTA_GoertzelMultiF32(const float* samples,
                                  uint32_t blockLength, float sampleRate,
                                  const float* targetsHz, uint32_t count,
                                  FFTA_GoertzelResult* out);

/* ---- 1b. DTMF ----------------------------------------------------- */

/* The canonical Goertzel application, and still a live one: lifts,
 * industrial remote control, legacy telemetry, test equipment. */
#define FFTA_DTMF_ROWS 4u
#define FFTA_DTMF_COLS 4u

typedef struct {
    char  digit;          /* '0'-'9', 'A'-'D', '*', '#', or 0 if none  */
    bool  detected;
    float rowHz, colHz;
    float rowMagnitude, colMagnitude;
    float twistDb;        /* col/row level difference                  */
    float signalToNoiseDb;/* the pair against the other six tones      */
    float rowPower[FFTA_DTMF_ROWS];
    float colPower[FFTA_DTMF_COLS];
} FFTA_DtmfResult;

/* Decode one block. The acceptance rules implement the usual
 * telephony limits, which exist because a human voice can easily
 * produce two strong tones at once:
 *   - exactly one row tone and one column tone must dominate;
 *   - forward twist is limited to 4 dB, reverse twist to 8 dB;
 *   - the pair must stand at least `minSnrDb` above the rest.
 * 8000 Hz with a 205-sample block is the classic configuration. */
FFTA_Status FFTA_DtmfDetectF32(const float* samples, uint32_t blockLength,
                               float sampleRate, float minSnrDb,
                               FFTA_DtmfResult* out);

/* ---- 2. chirp-z zoom ---------------------------------------------- */

/* Scratch required by FFTA_ZoomSpectrumF32, in COMPLEX entries.
 * The CZT works by fast convolution, so it needs a power-of-two
 * length at least `length + points - 1`; this returns 3x that, for
 * the signal, the chirp filter and the output. Returns 0 if the
 * request cannot be served. */
uint32_t FFTA_ZoomWorkComplex(uint32_t length, uint32_t points);

typedef struct {
    float startHz;
    float stopHz;
    uint32_t points;
    float spacingHz;        /* (stop-start)/(points-1) - what you ASKED */
    float trueResolutionHz; /* ~ ENBW of the record - what you GET      */
    float zoomFactor;       /* fft bin width / spacing                  */
    /* True when spacingHz is finer than trueResolutionHz, i.e. the
     * output is oversampled relative to what the record can actually
     * resolve. Not an error - interpolated points are useful for peak
     * location - but it must not be read as resolving power. */
    bool  oversampled;
    float peakHz;
    float peakMagnitude;
    uint32_t peakIndex;
} FFTA_ZoomResult;

/* Chirp-z transform over [startHz, stopHz] with `points` outputs.
 *
 * `samples` holds `length` real samples. `out` receives `points`
 * complex values; pass NULL if only the summary is wanted.
 * `work` is caller-owned scratch of FFTA_ZoomWorkComplex() entries.
 *
 * Remove DC first if the band includes or approaches 0 Hz - the DC
 * skirt will otherwise dominate the zoom, which is exactly the trap
 * the distortion module already learned the hard way.
 *
 * The honest-limit fields in FFTA_ZoomResult are the point of this
 * API: a 100x zoom on a short record returns 100x more points, not
 * 100x more information. */
FFTA_Status FFTA_ZoomSpectrumF32(const float* samples, uint32_t length,
                                 float sampleRate,
                                 float startHz, float stopHz,
                                 uint32_t points,
                                 FFTA_Complex32* work,
                                 FFTA_Complex32* out,
                                 FFTA_ZoomResult* summary);

#ifdef __cplusplus
}
#endif

#endif /* FFTA_TONE_H */
