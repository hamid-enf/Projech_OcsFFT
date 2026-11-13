/* =====================================================================
 * ffta_power.h - POWER-ELECTRONICS analysis: switching converters,
 *                ripple, line harmonics, and interference hunting.
 *
 * This is the part of the library aimed at the bench question "what is
 * this noise and where does it come from". It answers it in the terms
 * a power engineer actually uses.
 *
 *  RIPPLE. On a DC rail the interesting number is not the spectrum, it
 *  is: how many millivolts peak-to-peak, at what frequency, and how
 *  much of it is the switcher's fundamental versus its harmonics
 *  versus broadband noise. FFTA_AnalyzeRipple returns all of that from
 *  one block, including the DC level it had to remove first.
 *
 *  SWITCHING FREQUENCY. A converter's spectrum is a picket fence: a
 *  fundamental at fsw and a long harmonic series. Finding fsw by
 *  "largest peak" fails as soon as a harmonic is bigger, or when
 *  spread-spectrum dithering smears the fundamental. FFTA_FindSwitching
 *  scores candidates by how much of the whole comb they explain, which
 *  survives both.
 *
 *  SIDEBANDS. Spread-spectrum modulation, control-loop instability and
 *  mains leakage all show up as sidebands AROUND the switching line.
 *  Their spacing names the cause: the dither rate, the loop crossover,
 *  or the line frequency. FFTA_AnalyzeSidebands measures the spacing
 *  and the modulation depth.
 *
 *  LINE HARMONICS. IEC 61000-3-2 (class A/B absolute current limits)
 *  and IEEE-519 (THD as a percentage) decide whether a product ships.
 *  Both verdicts are computed here, per harmonic, with the margin.
 *
 * Everything takes an existing magnitude spectrum - no transform is
 * repeated, and N stays 4096.
 * ===================================================================== */
#ifndef FFTA_POWER_H
#define FFTA_POWER_H

#include <stdint.h>
#include <stdbool.h>
#include "ffta_types.h"
#include "ffta_status.h"

#ifdef __cplusplus
extern "C" {
#endif

#ifndef FFTA_MAX_LINE_HARMONICS
#define FFTA_MAX_LINE_HARMONICS 40u
#endif

/* ---------------- ripple ------------------------------------------ */
typedef struct {
    float dcLevel;            /* mean of the block - the rail voltage   */
    float ripplePkPk;         /* peak-to-peak of the AC part            */
    float rippleRms;          /* rms of the AC part                     */
    float ripplePercent;      /* 100 * rippleRms / |dcLevel|            */
    float dominantHz;         /* biggest AC line                        */
    float dominantAmplitude;  /* its amplitude, same units as input     */
    float fundamentalRms;     /* rms at dominantHz alone                */
    float harmonicRms;        /* rms of its harmonics 2..n              */
    float broadbandRms;       /* everything else - the noise part       */
    float switchingRatio;     /* fundamental+harmonics over total AC    */
} FFTA_RippleResult;

/* `magnitude` is a one-sided AMPLITUDE spectrum (already normalised by
 * FFTA_NormalizeOneSidedAmplitudeF32). `timeSamples` supplies the true
 * peak-to-peak, which a spectrum cannot give. Either may be NULL, and
 * the fields that need it are then left at 0. */
FFTA_Status FFTA_AnalyzeRipple(const float* timeSamples, uint32_t timeLength,
                               const float* magnitude, uint32_t spectrumLength,
                               uint32_t fftSize, float sampleRate,
                               float minRippleHz,
                               FFTA_RippleResult* out);

/* ---------------- switching frequency ----------------------------- */
typedef struct {
    float    fundamentalHz;
    float    fundamentalAmplitude;
    uint32_t harmonicsFound;    /* how many of the comb were present    */
    float    combScore;         /* 0..1, share of energy on the comb    */
    float    thdPercent;        /* harmonics vs fundamental             */
    bool     spreadSpectrum;    /* fundamental looks smeared/dithered   */
    float    spreadWidthHz;     /* -6 dB width of the fundamental       */
} FFTA_SwitchingResult;

/* Scores every plausible fundamental in [minHz, maxHz] by how much of
 * its harmonic comb is actually present, so a dominant 2nd or 3rd
 * harmonic cannot steal the answer. */
FFTA_Status FFTA_FindSwitching(const float* magnitude, uint32_t spectrumLength,
                               uint32_t fftSize, float sampleRate,
                               float minHz, float maxHz,
                               FFTA_SwitchingResult* out);

/* ---------------- sidebands --------------------------------------- */
typedef struct {
    float    carrierHz;
    float    spacingHz;        /* modulation rate                       */
    uint32_t pairsFound;
    float    modulationDepth;  /* sideband/carrier amplitude ratio      */
    float    worstSidebandDbc; /* dB relative to carrier                */
} FFTA_SidebandResult;

FFTA_Status FFTA_AnalyzeSidebands(const float* magnitude, uint32_t spectrumLength,
                                  uint32_t fftSize, float sampleRate,
                                  float carrierHz, float searchSpanHz,
                                  FFTA_SidebandResult* out);

/* ---------------- line-harmonic compliance ------------------------ */
typedef enum {
    FFTA_HARMONIC_LIMIT_NONE = 0,
    FFTA_HARMONIC_LIMIT_IEC61000_3_2_A,  /* absolute amps, class A      */
    FFTA_HARMONIC_LIMIT_IEC61000_3_2_B,  /* class B = 1.5 x class A     */
    FFTA_HARMONIC_LIMIT_IEEE519_69KV     /* percent of fundamental      */
} FFTA_HarmonicStandard;

typedef struct {
    uint32_t order;
    float    frequencyHz;
    float    amplitude;        /* measured, input units (A for IEC)     */
    float    percentOfFund;
    float    limit;            /* the standard's limit, same units      */
    float    marginDb;         /* +ve = passing, -ve = over             */
    bool     pass;
} FFTA_HarmonicVerdict;

typedef struct {
    float                 fundamentalHz;
    float                 fundamentalAmplitude;
    float                 thdPercent;       /* IEEE-519 THD            */
    uint32_t              count;
    bool                  overallPass;
    uint32_t              worstOrder;
    float                 worstMarginDb;
    FFTA_HarmonicVerdict  harmonic[FFTA_MAX_LINE_HARMONICS];
} FFTA_HarmonicCompliance;

/* Measures harmonics 2..maxOrder of `lineHz` and judges them.
 * For the IEC standards `magnitude` must be in AMPERES (the limits are
 * absolute); for IEEE-519 any consistent unit works. */
FFTA_Status FFTA_CheckHarmonicLimits(const float* magnitude,
                                     uint32_t spectrumLength,
                                     uint32_t fftSize, float sampleRate,
                                     float lineHz, uint32_t maxOrder,
                                     FFTA_HarmonicStandard standard,
                                     FFTA_HarmonicCompliance* out);

/* ---------------- interference hunting ---------------------------- */
typedef enum {
    FFTA_NOISE_UNKNOWN = 0,
    FFTA_NOISE_MAINS_FUNDAMENTAL,
    FFTA_NOISE_MAINS_HARMONIC,
    FFTA_NOISE_SWITCHING,
    FFTA_NOISE_SWITCHING_HARMONIC,
    FFTA_NOISE_BROADBAND,
    FFTA_NOISE_INTERMODULATION
} FFTA_NoiseKind;

typedef struct {
    float          frequencyHz;
    float          amplitude;
    float          dbc;            /* relative to the largest line      */
    FFTA_NoiseKind kind;
    uint32_t       relatedOrder;   /* harmonic number, when applicable  */
} FFTA_NoiseSource;

/* Walks the spectrum's peaks and ATTRIBUTES each one: mains or its
 * harmonic, the switcher or its harmonic, an intermodulation product
 * of the two, or unexplained. Turning "there is a spur at 847 Hz" into
 * "that is the 7th harmonic of your 121 Hz loop" is the whole job.
 * Pass mainsHz = 0 or switchingHz = 0 to skip that family. */
FFTA_Status FFTA_ClassifyNoise(const float* magnitude, uint32_t spectrumLength,
                               uint32_t fftSize, float sampleRate,
                               float mainsHz, float switchingHz,
                               float thresholdDbc,
                               FFTA_NoiseSource* sources,
                               uint32_t* countInOut);

#ifdef __cplusplus
}
#endif

#endif /* FFTA_POWER_H */
