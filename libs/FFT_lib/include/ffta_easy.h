/* =====================================================================
 * ffta_easy.h - THE ONE-CALL LAYER.
 *
 * The library's original promise was that you should not have to write
 * many commands to get a job done. v3 adds a lot of capability, and
 * capability is where that promise usually dies: forty new functions,
 * each needing its own config struct, scratch buffers and call order.
 *
 * This header is the antidote. Every entry point here is ONE call that
 * takes a signal and returns an answer, with the buffers carried in a
 * single session object that you declare once. Nothing here is a new
 * algorithm - it is the same code the rest of the library exposes in
 * detail, wired into the orders that are actually useful:
 *
 *      FFTA_Easy s;
 *      FFTA_EasyInit(&s, 4096, 100000.0f, memory, sizeof memory);
 *
 *      FFTA_EasySpectrum(&s, samples, 4096);        // windowed spectrum
 *      FFTA_EasyRipple(&s, samples, 4096, &r);      // rail quality
 *      FFTA_EasyPowerQuality(&s, samples, 4096, 50.0f, &q);
 *      FFTA_EasyBearing(&s, samples, 4096, 2000, 8000, &b);
 *      FFTA_EasyFilter(&s, samples, out, 4096, FFTA_EASY_LOWPASS, 1000, 0);
 *
 * The detailed APIs (ffta_psd.h, ffta_power.h, ffta_iir.h, ffta_fir.h,
 * ffta_emc.h) stay available and unchanged for anyone who needs to
 * drive the parts individually. This is the front door, not a wall.
 *
 * MEMORY: one caller-supplied block, sized by FFTA_EasyRequiredBytes().
 * Still no heap anywhere in the library.
 * ===================================================================== */
#ifndef FFTA_EASY_H
#define FFTA_EASY_H

#include <stdint.h>
#include <stdbool.h>
#include <stddef.h>
#include "ffta_types.h"
#include "ffta_status.h"
#include "ffta_config.h"
#include "ffta_window.h"
#include "ffta_iir.h"
#include "ffta_psd.h"
#include "ffta_power.h"
#include "ffta_iir.h"
#include "ffta_fir.h"
#include "ffta_distortion.h"

#ifdef __cplusplus
extern "C" {
#endif

/* ------------------------------------------------------------------ */
typedef struct {
    uint32_t fftSize;
    float    sampleRate;

    /* carved out of the caller's block */
    float*          time;
    float*          window;
    float*          magnitude;
    float*          phase;
    float*          aux;          /* fftSize floats, general scratch   */
    FFTA_Complex32* spectrum;     /* fftSize complex (two-sided)       */

    FFTA_WindowType windowType;
    FFTA_WindowConfig windowCfg;
    float    coherentGain;
    float    enbwBins;
    uint32_t bins;                /* fftSize/2 + 1                     */
    bool     initialized;

    /* Scratch for FFTA_EasyFilter's one-shot designs.
     *
     * It lives here rather than on FFTA_EasyFilter's stack for the
     * same reason every other working buffer in this library is
     * caller-owned: the stack is the one resource the caller cannot
     * size. A FFTA_BiquadCascade is 248 B, and stacking it directly
     * under FFTA_IirDesign took the measured path to 1216 B, past the
     * 1 KB rule that docs/MEMORY.md states -- see tools/
     * ffta_stack_budget.py, which now fails the build if that
     * happens again. FFTA_EasyFilterCausal still takes the caller's
     * own cascade, because a streaming filter's state belongs to the
     * stream, not to the analyzer. */
    FFTA_BiquadCascade filterScratch;
} FFTA_Easy;

/* Bytes needed for a given transform size. */
size_t FFTA_EasyRequiredBytes(uint32_t fftSize);

/* `memory` must be at least FFTA_EasyRequiredBytes(fftSize) and stay
 * alive for the session. Defaults to a Hann window. */
FFTA_Status FFTA_EasyInit(FFTA_Easy* s, uint32_t fftSize, float sampleRate,
                          void* memory, size_t memoryBytes);

/* Pick the window by NAME or by GOAL - either way, one line. */
FFTA_Status FFTA_EasySetWindow(FFTA_Easy* s, FFTA_WindowType type);
FFTA_Status FFTA_EasySetWindowForGoal(FFTA_Easy* s, FFTA_WindowGoal goal);

/* ---- the one-call analyses --------------------------------------- */

/* Windowed, amplitude-normalised one-sided spectrum.
 * Returns the magnitude array (s->bins entries); also fills `peakHz`
 * and `peakAmplitude` with the dominant line if they are not NULL. */
FFTA_Status FFTA_EasySpectrum(FFTA_Easy* s, const float* input, uint32_t length,
                              float* peakHz, float* peakAmplitude);

/* Noise density in V^2/Hz, averaged over as many segments as the input
 * allows (Welch, 50% overlap). `psdOut` needs s->bins floats. */
FFTA_Status FFTA_EasyNoiseDensity(FFTA_Easy* s, const float* input,
                                  uint32_t length, float* psdOut,
                                  FFTA_PsdResult* info);

/* Rail quality in one call: DC, ripple pk-pk and rms, the switching
 * line, and how much of the ripple is switching versus broadband. */
FFTA_Status FFTA_EasyRipple(FFTA_Easy* s, const float* input, uint32_t length,
                            FFTA_RippleResult* out);

/* Everything a power engineer asks of a captured waveform at once. */
typedef struct {
    FFTA_RippleResult       ripple;
    FFTA_SwitchingResult    switching;
    FFTA_SidebandResult     sidebands;
    FFTA_HarmonicCompliance harmonics;
    FFTA_NoiseSource        source[16];
    uint32_t                sourceCount;
} FFTA_PowerQuality;

/* lineHz = 50 or 60 (0 to skip the line-harmonic verdict). */
FFTA_Status FFTA_EasyPowerQuality(FFTA_Easy* s, const float* input,
                                  uint32_t length, float lineHz,
                                  FFTA_HarmonicStandard standard,
                                  FFTA_PowerQuality* out);

/* Envelope (demodulated) spectrum around a resonance band - the
 * bearing / gear / modulated-carrier diagnostic in one call.
 * `envelopeSpectrum` needs s->bins floats. */
typedef struct {
    float    dominantHz;        /* the modulation rate found           */
    float    dominantAmplitude;
    float    carrierBandRms;
    float    cepstrumPeakHz;    /* sideband spacing, 0 if none         */
} FFTA_EnvelopeReport;

FFTA_Status FFTA_EasyEnvelope(FFTA_Easy* s, const float* input, uint32_t length,
                              float bandLowHz, float bandHighHz,
                              float* envelopeSpectrum,
                              FFTA_EnvelopeReport* out);

/* ---- one-call distortion ----------------------------------------- */
/* THD+N, SINAD and ENOB from a single capture of a sine. The window is
 * whatever the handle is set to; a flat-top (or FFTA_WINDOW_HFT248D)
 * gives the most accurate amplitudes on a non-coherent tone.
 *
 * Why these two and not every v3 module: the top-level API only takes
 * a measurement that is genuinely ONE call on ONE buffer. The CWT
 * produces a 2D scalogram whose size the caller must own, and the
 * CISPR detectors are stateful across many frames - wrapping either
 * one here would mean hiding an allocation or a handle, and this
 * layer does neither. Those stay on their own headers. */
FFTA_Status FFTA_EasyDistortion(FFTA_Easy* s, const float* input,
                                uint32_t length, FFTA_ThdPlusNResult* out);

/* Two-tone intermodulation from a single capture. Feed it a buffer
 * containing two tones; it finds them itself. */
FFTA_Status FFTA_EasyImd(FFTA_Easy* s, const float* input,
                         uint32_t length, FFTA_ImdResult* out);

/* ---- one-call filtering ------------------------------------------ */
typedef enum {
    FFTA_EASY_LOWPASS = 0,
    FFTA_EASY_HIGHPASS,
    FFTA_EASY_BANDPASS,
    FFTA_EASY_BANDSTOP,
    FFTA_EASY_NOTCH,          /* f1 = centre, f2 = width (0 -> Q 30)   */
    FFTA_EASY_DCBLOCK,        /* f1 = corner                           */
    FFTA_EASY_MAINS50,        /* 50 Hz + 2 harmonics                   */
    FFTA_EASY_MAINS60,        /* 60 Hz + 2 harmonics                   */
    FFTA_EASY_AWEIGHT         /* IEC 61672 A-weighting                 */
} FFTA_EasyFilterKind;

/* Zero-phase by default: the output keeps the input's timing, so a
 * filtered transient is still where it was. Use
 * FFTA_EasyFilterCausal for streaming/real-time use. */
FFTA_Status FFTA_EasyFilter(FFTA_Easy* s, const float* in, float* out,
                            uint32_t length, FFTA_EasyFilterKind kind,
                            float f1Hz, float f2Hz);
FFTA_Status FFTA_EasyFilterCausal(FFTA_Easy* s, const float* in, float* out,
                                  uint32_t length, FFTA_EasyFilterKind kind,
                                  float f1Hz, float f2Hz,
                                  FFTA_BiquadCascade* state);

/* ---- one-call reporting ------------------------------------------ */

/* Human-readable one-line summary of the last FFTA_EasyPowerQuality,
 * e.g. "5.00 V rail, 38 mVpp ripple at 20.0 kHz (0.54%), switching
 * 20.0 kHz, THD 12.3%". Returns the number of characters written. */
int FFTA_EasyDescribePower(const FFTA_PowerQuality* q, char* buffer,
                           size_t bufferSize);

const char* FFTA_NoiseKindName(FFTA_NoiseKind kind);

#ifdef __cplusplus
}
#endif

#endif /* FFTA_EASY_H */
