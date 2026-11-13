/* =====================================================================
 * ffta_distortion.h - THD+N, SFDR and two-tone intermodulation.
 *
 * FFTA_Result already carries THD, SNR, SINAD, SNDR, ENOB, SFDR and
 * crest factor as part of the standard analysis. What it does NOT
 * carry is the pair of measurements you reach for when a single
 * number stops being enough:
 *
 *  1. THD+N AS ITS OWN MEASUREMENT. THD sums the harmonics you
 *     decided to look for. THD+N notches the fundamental's whole main
 *     lobe and weighs EVERYTHING left - harmonics, hum, hiss,
 *     spurious lines, quantisation, the lot - against the signal. It
 *     is the honest number because it cannot be improved by looking
 *     for fewer harmonics, which is why audio and converter data
 *     sheets quote it.
 *
 *  2. TWO-TONE INTERMODULATION. Harmonic distortion tells you nothing
 *     about what a nonlinearity does to two signals at once, and that
 *     is the case that matters in a receiver, an amplifier or a mixer:
 *     third-order products at 2*f1-f2 and 2*f2-f1 land right NEXT to
 *     the wanted tones, where no filter can remove them. A stage can
 *     look clean on a single-tone THD sweep and fail completely on
 *     two tones.
 *
 * THE MAIN-LOBE GUARD. Both measurements stand or fall on one
 * decision: how many bins around a tone belong to that tone. A
 * window spreads a pure tone over several bins, so counting those
 * skirt bins as "noise" inflates THD+N, and counting a product's
 * neighbour as "product" inflates IMD. The guard here is the
 * window's own main-lobe half-width, which is why it is an explicit
 * argument rather than a magic 3.
 *
 * Both functions read an EXISTING complex spectrum. They never
 * transform anything themselves, so the caller keeps control of the
 * window and the length.
 * ===================================================================== */
#ifndef FFTA_DISTORTION_H
#define FFTA_DISTORTION_H

#include "ffta_types.h"
#include "ffta_status.h"

#ifdef __cplusplus
extern "C" {
#endif

typedef struct {
    float fundamentalHz;
    float fundamentalAmplitude;
    float thdPlusNPercent;
    float thdPlusNDb;
    float sinadDb;          /* = -thdPlusNDb, the same ratio inverted */
    float enobBits;         /* (SINAD - 1.76) / 6.02                  */
} FFTA_ThdPlusNResult;

typedef struct {
    float    f1Hz;
    float    f2Hz;
    float    f1Amplitude;
    float    f2Amplitude;
    float    imdPercent;
    float    imdDb;
    uint32_t productCount;
    /* The third-order products are reported separately because they
     * are the dangerous ones: 2*f1-f2 and 2*f2-f1 fall just outside
     * the tone pair, inside any filter that passes the signal. */
    float    imd3Db;        /* third-order products vs the tones      */
    float    worstProductHz;
    float    worstProductDbc;
} FFTA_ImdResult;

/* THD+N from a one-sided complex spectrum.
 *
 * `guardBins` is the window's main-lobe half-width: bins within
 * guardBins of the peak are the SIGNAL, everything else from bin 1 up
 * is noise+distortion. DC (bin 0) is excluded from both - a DC offset
 * is not distortion, and including it would make a perfectly good
 * amplifier with an offset look broken. */
FFTA_Status FFTA_ThdPlusNF32(const FFTA_Complex32* spectrum, uint32_t bins,
                             uint32_t fftSize, float sampleRate,
                             uint32_t guardBins, FFTA_ThdPlusNResult* out);

/* Two-tone IMD. The two strongest bins at least `minSeparationBins`
 * apart are taken as the tones; products at f2-f1, f2+f1, 2f1-f2 and
 * 2f2-f1 are measured and weighed against the tone pair.
 *
 * A product's power is read as the MAX over its +/-2 bin
 * neighbourhood: for non-coherent tones the exact integer bin sits up
 * to a bin off and the product is under-reported - the same
 * correction the rest of the library applies to every peak.
 *
 * FFTA_ERR_BAD_CONFIG when there is no clear second tone (its peak
 * must stand more than 10 dB above the median bin power) - better to
 * refuse than to report an IMD figure computed from noise. */
FFTA_Status FFTA_ImdTwoToneF32(const FFTA_Complex32* spectrum, uint32_t bins,
                               uint32_t fftSize, float sampleRate,
                               uint32_t guardBins, uint32_t minSeparationBins,
                               FFTA_ImdResult* out);

#ifdef __cplusplus
}
#endif

#endif /* FFTA_DISTORTION_H */
