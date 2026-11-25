/* =====================================================================
 * ffta_octave.h - IEC 61260-1 fractional-octave band analysis.
 *
 * Acoustics almost never reports a narrowband FFT. It reports octave
 * or one-third-octave bands, because that is what the standards are
 * written in and what correlates with hearing:
 *
 *   - building acoustics, sound insulation, room treatment
 *   - environmental and workplace noise surveys
 *   - machinery noise, NVH, product sound quality
 *   - loudspeaker and room equalisation
 *   - DIN 4150-3 style building-vibration work
 *
 * The constant-percentage-bandwidth idea is the point: each band is
 * a fixed RATIO wide, so the bands are narrow where the ear is
 * sensitive to small frequency changes and wide where it is not. A
 * constant-bandwidth FFT gives 1000 lines at 20 kHz and three lines
 * at 60 Hz, which is exactly backwards for hearing.
 *
 * ---------------------------------------------------------------------
 * BASE-10, NOT BASE-2
 *
 * IEC 61260-1 defines the octave ratio as G = 10^(3/10) = 1.995262,
 * NOT 2. The difference looks negligible and is not: it compounds
 * over the band index, so by the top of the audio range the base-2
 * and base-10 centre frequencies differ by several percent - more
 * than a band edge. The payoff of base-10 is that ten one-third
 * octave steps make exactly one decade, so 1 kHz, 10 kHz and 100 Hz
 * are exact band centres by construction.
 *
 * Nominal frequencies (31.5, 63, 125, 1000, 1250...) are LABELS for
 * display. The exact mid-band frequencies are what the arithmetic
 * uses. This module keeps them separate and never substitutes one
 * for the other.
 * ---------------------------------------------------------------------
 *
 * WHAT THIS IS NOT - read before using it for compliance work.
 *
 * This module sums FFT bin power into bands. That is the standard
 * engineering practice and it is NOT the same thing as the
 * filter bank IEC 61260-1 specifies. The standard's tolerance
 * classes constrain a FILTER's skirts; summing rectangular bins
 * gives brick-wall edges that no analogue or IIR filter has, and
 * the result does not inherit the standard's class 0/1/2 conformance.
 *
 * The honest failure mode is at the bottom end: a one-third-octave
 * band at 25 Hz is 5.8 Hz wide, so with a 1 Hz FFT resolution it
 * holds six bins and with a 10 Hz resolution it holds none. Every
 * result below therefore carries the bin count that produced it,
 * and bands too thinly populated to mean anything are flagged
 * rather than quietly returned.
 * ===================================================================== */
#ifndef FFTA_OCTAVE_H
#define FFTA_OCTAVE_H

#include <stdint.h>
#include <stdbool.h>
#include <stddef.h>
#include "ffta_types.h"
#include "ffta_status.h"

#ifdef __cplusplus
extern "C" {
#endif

/* The octave frequency ratio of IEC 61260-1, to the six significant
 * digits the standard quotes. */
#define FFTA_OCTAVE_RATIO_G   1.995262f

/* The reference frequency all band centres are built from. */
#define FFTA_OCTAVE_REF_HZ    1000.0f

/* Supported bandwidth designators 1/b. */
typedef enum {
    FFTA_OCTAVE_1_1  = 1,
    FFTA_OCTAVE_1_3  = 3,
    FFTA_OCTAVE_1_6  = 6,
    FFTA_OCTAVE_1_12 = 12,
    FFTA_OCTAVE_1_24 = 24
} FFTA_OctaveFraction;

/* Exact mid-band frequency of band index x (x = 0 is 1 kHz).
 *
 * The standard uses two formulas, chosen by the parity of b: for odd
 * b the centres sit ON the reference, for even b they straddle it.
 * Using the odd formula for 1/6 or 1/12 octave puts every band half
 * a step off, which is a silent and consistent error - the worst
 * kind. Returns 0 on bad arguments. */
float FFTA_OctaveCenterHz(FFTA_OctaveFraction fraction, int32_t index);

/* Band edges of that band: f1 = fm * G^(-1/(2b)), f2 = fm * G^(1/(2b)). */
FFTA_Status FFTA_OctaveBandEdges(FFTA_OctaveFraction fraction,
                                 int32_t index,
                                 float* lowerHz, float* upperHz);

/* The nominal LABEL for a band - 31.5, 63, 125, 1250 and so on - or
 * 0.0f when no standard label exists for that fraction. Use it for
 * display only; never feed it back into a calculation. */
float FFTA_OctaveNominalHz(FFTA_OctaveFraction fraction, int32_t index);

/* Band index whose exact centre is nearest `hz`, for seeding a sweep. */
int32_t FFTA_OctaveIndexForHz(FFTA_OctaveFraction fraction, float hz);

/* Quality factor of the band: fm / (f2 - f1). About 1.41 for octave
 * bands and 4.32 for one-third octave. */
float FFTA_OctaveQ(FFTA_OctaveFraction fraction);

/* ---- band analysis ------------------------------------------------ */

typedef struct {
    int32_t  index;
    float    centerHz;       /* exact                                  */
    float    nominalHz;      /* the label, or 0                        */
    float    lowerHz, upperHz;
    float    rms;            /* band RMS, input units                  */
    float    powerDb;        /* 20*log10(rms/reference)                */
    float    aWeightedDb;    /* the same, plus the IEC 61672 A curve   */
    uint32_t binCount;       /* FFT bins that landed in this band      */
    /* False when the band holds too few FFT bins for the number to
     * mean anything. Three is the floor used here: with one or two
     * bins the "band level" is really a single line's amplitude and
     * moves by several dB when the source drifts by a fraction of a
     * bin. */
    bool     reliable;
} FFTA_OctaveBand;

typedef struct {
    uint32_t count;
    float    totalRms;
    float    totalDb;
    float    totalAWeightedDb;  /* the overall A-weighted level        */
    uint32_t unreliableBands;
    float    binWidthHz;
    float    peakBandHz;        /* exact centre of the loudest band    */
} FFTA_OctaveSummary;

/* Sum an amplitude spectrum into fractional-octave bands.
 *
 * `amplitude` holds `bins` PEAK amplitudes (the library's
 * FFTA_AMPLITUDE_PEAK convention); each contributes A^2/2 to band
 * power, and DC contributes A^2. `referenceLevel` is the 0 dB
 * reference - 20e-6 for sound pressure in pascals, 1.0 for a raw
 * ratio.
 *
 * Bands are filled from `firstIndex` upward and stop at Nyquist or
 * when `maxBands` is reached. Pass NULL for `out` with maxBands 0 to
 * get only the summary. */
FFTA_Status FFTA_OctaveAnalyzeF32(const float* amplitude, uint32_t bins,
                                  uint32_t fftSize, float sampleRate,
                                  FFTA_OctaveFraction fraction,
                                  int32_t firstIndex,
                                  float referenceLevel,
                                  FFTA_OctaveBand* out, uint32_t maxBands,
                                  FFTA_OctaveSummary* summary);

/* ---- weighting curves --------------------------------------------- */

/* The IEC 61672 A-weighting, in dB, evaluated analytically rather
 * than read from a table so it is exact at any frequency.
 *
 *   A(f) = 20*log10(Ra(f)) + 2.00 dB,
 *   Ra(f) = 12194^2 f^4 /
 *           ((f^2+20.6^2) sqrt((f^2+107.7^2)(f^2+737.9^2)) (f^2+12194^2))
 *
 * A(1000) is 0 dB by construction. */
float FFTA_AWeightingDb(float hz);

/* C-weighting, which is flat across the middle and rolls off only at
 * the extremes - the curve used for peak sound pressure. */
float FFTA_CWeightingDb(float hz);

/* Z-weighting is flat by definition and is not provided as a
 * function: it is 0 dB everywhere. */

#ifdef __cplusplus
}
#endif

#endif /* FFTA_OCTAVE_H */
