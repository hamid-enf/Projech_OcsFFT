/* =====================================================================
 * ffta_drive.h - motor drives, rectifiers and switching converters.
 *
 * The converter side of the library. Where ffta_machine.h diagnoses a
 * machine from its VIBRATION, this diagnoses it from its CURRENT -
 * and diagnoses the power electronics feeding it.
 *
 * Why current: a clamp-on CT at the motor control centre needs no
 * shutdown, no access to the shaft, and no sensor on the machine at
 * all. The rotor's mechanical state modulates the supply current, so
 * the current becomes the transducer. For a broken rotor bar this
 * beats vibration by 6 to 18 months, because vibration only sees the
 * fault once it has progressed far enough to unbalance the rotor.
 *
 * Three families:
 *
 *   1. MCSA - motor current signature analysis. The classic target is
 *      the broken rotor bar, which prints sidebands at f(1 +/- 2ks).
 *      These sit within a couple of Hz of a fundamental that is 40 dB
 *      taller, so this is first and foremost a RESOLUTION problem;
 *      the helpers below exist to tell the caller whether their
 *      capture can resolve the fault at all, instead of letting them
 *      measure the fundamental's own skirt and call it a cracked bar.
 *
 *   2. Rectifier / DC-link. A diode front end puts its ripple at
 *      pulse-number times the line frequency - 300 Hz for a 6-pulse
 *      bridge on 50 Hz, 600 Hz for 12-pulse. DC-link electrolytics
 *      are the single largest cause of drive failure (~30%), and they
 *      fail by losing capacitance and gaining ESR, both of which show
 *      up as a rising ripple at exactly that frequency.
 *
 *   3. Switching converters. Output ripple separates into the
 *      switching fundamental and its harmonics, and the two have
 *      different cures - more capacitance, or a different capacitor.
 *
 * Same laws as the rest of the analysis layer: reads a spectrum the
 * caller already owns, no heap, no state, no transform.
 *
 * WHAT THIS IS NOT: none of these numbers are a verdict on their own.
 * MCSA severity in particular is a TREND measurement - a single
 * reading at a single load tells you much less than the same reading
 * taken monthly, and a lightly loaded motor has so little slip that
 * the sidebands hide inside the fundamental no matter how good the
 * instrument is.
 * ===================================================================== */
#ifndef FFTA_DRIVE_H
#define FFTA_DRIVE_H

#include <stdint.h>
#include <stdbool.h>
#include <stddef.h>
#include "ffta_types.h"
#include "ffta_status.h"

#ifdef __cplusplus
extern "C" {
#endif

/* ---- 1. MCSA : induction motor slip ------------------------------- */

/* Synchronous speed in rpm: 120 * f / poles. `poles` is the pole
 * COUNT (2, 4, 6, 8...), not pole pairs - the most common way to get
 * this wrong by a factor of two. Returns 0 on bad arguments. */
float FFTA_MotorSynchronousRpm(float lineHz, uint32_t poles);

/* Per-unit slip from synchronous and actual speed. Returns a
 * negative value if the arguments cannot produce one. Typical
 * loaded slip is 0.01 to 0.05. */
float FFTA_MotorSlip(float synchronousRpm, float actualRpm);

/* ---- 1b. MCSA : broken rotor bar ---------------------------------- */

typedef enum {
    FFTA_ROTOR_UNKNOWN = 0,   /* could not be judged - see `resolved` */
    FFTA_ROTOR_HEALTHY,       /* sidebands below about -50 dBc        */
    FFTA_ROTOR_SUSPECT,       /* -50 .. -45 dBc : watch it            */
    FFTA_ROTOR_BROKEN,        /* -45 .. -35 dBc : bars are broken     */
    FFTA_ROTOR_SEVERE         /* above -35 dBc : multiple / end ring  */
} FFTA_RotorCondition;

typedef struct {
    float lineHz;             /* fundamental actually found           */
    float slip;               /* as supplied                          */
    float sidebandSpacingHz;  /* 2*s*f - how far out to look          */
    float lowerSidebandHz;
    float upperSidebandHz;
    float fundamentalAmp;
    float lowerSidebandAmp;
    float upperSidebandAmp;
    float lowerDbc;           /* dB relative to the fundamental       */
    float upperDbc;
    float worstDbc;           /* the louder of the two                */
    FFTA_RotorCondition condition;

    /* Whether the capture could resolve the sidebands at all. When
     * this is false, `condition` is FFTA_ROTOR_UNKNOWN and the dBc
     * figures are the fundamental's own skirt - NOT a fault. */
    bool     resolved;
    float    binWidthHz;
    float    binsToSideband;  /* spacing / binWidth                   */
    float    requiredSeconds; /* capture length that WOULD resolve it */
} FFTA_RotorBarReport;

/* How many bins separate the sideband from the fundamental, and
 * therefore whether the measurement is possible. The rule used is
 * that the sideband must be at least `minBins` bins out; below about
 * 4 bins a rectangular-ish main lobe simply swallows it. */
#define FFTA_MCSA_MIN_SIDEBAND_BINS 4.0f

/* Search an amplitude spectrum for the twice-slip-frequency
 * sidebands.
 *
 * `amplitude` is `bins` peak amplitudes. `slip` is per-unit.
 * `searchBins` widens the hunt around each predicted sideband, since
 * slip is rarely known exactly; 2 or 3 is sensible.
 *
 * Returns FFTA_OK even when unresolved - the report says so via
 * `resolved`, and `requiredSeconds` tells the caller what capture
 * length would have worked. Refusing outright would hide the one
 * piece of advice they need. */
FFTA_Status FFTA_RotorBarScanF32(const float* amplitude, uint32_t bins,
                                 uint32_t fftSize, float sampleRate,
                                 float lineHz, float slip,
                                 uint32_t searchBins,
                                 FFTA_RotorBarReport* out);

const char* FFTA_RotorConditionName(FFTA_RotorCondition c);

/* ---- 2. rectifier front end and DC link --------------------------- */

typedef struct {
    uint32_t pulseNumber;     /* 2, 6 or 12 - whichever fits best     */
    float    rippleHz;        /* pulseNumber * lineHz                 */
    float    rippleRms;       /* RSS of the ripple harmonics          */
    float    dcLevel;         /* bin 0                                */
    float    ripplePercent;   /* 100 * rippleRms / dcLevel            */
    float    fundamentalRipple;  /* amplitude at pulseNumber * line   */
    float    secondRipple;       /* at 2 * pulseNumber * line         */
    /* Rectifier asymmetry: energy at the LINE frequency and at twice
     * it on a 6-pulse DC bus means one or more diodes or one phase is
     * not pulling its weight. A healthy 6-pulse bus has almost
     * nothing there. */
    float    lineFrequencyLeak;
    float    asymmetryPercent;
} FFTA_RectifierReport;

/* Characterise a DC-bus voltage spectrum.
 *
 * `amplitude` is `bins` peak amplitudes of the DC-BUS voltage, bin 0
 * carrying the DC level. The pulse number is chosen by comparing the
 * energy sitting at 6x and 12x the line frequency rather than being
 * assumed, because a 12-pulse drive measured as 6-pulse reports a
 * huge phantom ripple at 300 Hz that is simply not there. */
FFTA_Status FFTA_RectifierAnalyzeF32(const float* amplitude, uint32_t bins,
                                     uint32_t fftSize, float sampleRate,
                                     float lineHz,
                                     FFTA_RectifierReport* out);

/* ---- 3. switching converter output -------------------------------- */

typedef struct {
    float switchingHz;        /* the fundamental found                */
    float switchingAmp;
    float harmonicRms;        /* harmonics 2..N, RSS                  */
    float totalRippleRms;     /* everything above the DC bin          */
    float broadbandRms;       /* what is NOT on a switching harmonic  */
    uint32_t harmonicCount;
    /* The ratio that tells you which fix to reach for. Ripple
     * dominated by the switching fundamental and its harmonics is a
     * filter problem - more capacitance, a bigger inductor. Ripple
     * dominated by broadband content is a layout, ESR or
     * measurement-technique problem, and more capacitance will not
     * touch it. */
    float broadbandFraction;  /* 0..1                                 */
} FFTA_ConverterRipple;

/* Decompose a converter output-ripple spectrum.
 *
 * `amplitude` is `bins` peak amplitudes. `expectedSwitchingHz` may be
 * 0 to search, or the datasheet value to lock on to; `searchSpanHz`
 * widens the hunt when it is supplied. */
FFTA_Status FFTA_ConverterRippleF32(const float* amplitude, uint32_t bins,
                                    uint32_t fftSize, float sampleRate,
                                    float expectedSwitchingHz,
                                    float searchSpanHz,
                                    FFTA_ConverterRipple* out);

#ifdef __cplusplus
}
#endif

#endif /* FFTA_DRIVE_H */
