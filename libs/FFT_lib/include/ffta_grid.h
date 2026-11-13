/* =====================================================================
 * ffta_grid.h - power quality, revenue metering and three-phase.
 *
 * This is the grid side of the library: what a power analyser, a
 * revenue meter, a UPS controller or a generator-set controller
 * actually computes from an FFT. The library already had THD against
 * a couple of emission limits; that is a long way short of what the
 * standards define, and short of what a meter sells.
 *
 * Three things live here, each from a specific standard:
 *
 *   1. IEC 61000-4-7 harmonic GROUPING. Real grids do not put their
 *      energy exactly on a harmonic bin, and the standard does not
 *      pretend they do. It defines a 10-cycle (50 Hz) or 12-cycle
 *      (60 Hz) window - 200 ms, 5 Hz resolution - and then AGGREGATES
 *      the bins around each harmonic into groups and subgroups.
 *      Reading a single bin, which is what naive code does, throws
 *      away the sidebands that carry the interharmonic energy and
 *      under-reports distortion on any fluctuating load.
 *
 *   2. IEEE 1459-2010 power quantities. Under distortion, "reactive
 *      power" stops having one meaning, and the familiar
 *      S^2 = P^2 + Q^2 stops holding. IEEE 1459 is the decomposition
 *      meters are built to, separating fundamental from
 *      non-fundamental so that what is billed, what is compensable
 *      with capacitors, and what needs an active filter are three
 *      different numbers.
 *
 *   3. Symmetrical components and unbalance. A 2% negative-sequence
 *      unbalance can add 8% or more winding temperature rise in an
 *      induction motor, so this is a protection quantity, not a
 *      curiosity. Both definitions in use are provided, and they do
 *      NOT agree: IEC uses the negative/positive sequence ratio,
 *      NEMA uses maximum deviation from the average. A limit written
 *      against one must not be judged with the other.
 *
 * Same laws as the rest of the analysis layer: reads a spectrum the
 * caller already owns, no heap, no state, no transform.
 *
 * WHAT THIS IS NOT: it does not make a meter legal for trade, it does
 * not implement the IEC 61000-4-30 Class A aggregation chain (3 s /
 * 10 min / 2 h) or flagging, and it is not a flickermeter.
 * ===================================================================== */
#ifndef FFTA_GRID_H
#define FFTA_GRID_H

#include <stdint.h>
#include <stdbool.h>
#include <stddef.h>
#include "ffta_types.h"
#include "ffta_status.h"

#ifdef __cplusplus
extern "C" {
#endif

/* ---- 1. IEC 61000-4-7 grouping ------------------------------------ */

/* How many fundamental cycles the analysis window must span. The
 * standard fixes this: 10 at 50 Hz, 12 at 60 Hz. Both give a 200 ms
 * window and therefore a 5 Hz bin spacing, and that 5 Hz is what
 * makes interharmonics resolvable at all. */
#define FFTA_IEC_CYCLES_50HZ  10u
#define FFTA_IEC_CYCLES_60HZ  12u

/* The standard's reach: harmonic orders up to 50, components up to
 * 9 kHz. */
#define FFTA_IEC_MAX_ORDER    50u

/* Returns 10 for a nominal 50 Hz system and 12 for 60 Hz. Anything
 * else returns 0 - the standard does not define a window for it, and
 * guessing would silently change every number downstream. */
uint32_t FFTA_IecCyclesForLine(float nominalLineHz);

/* The sample count a compliant window needs, given a sample rate and
 * the nominal line frequency: round(sampleRate * cycles / lineHz).
 * Returns 0 if the arguments cannot produce one.
 *
 * Note this will almost never be a power of two. That is the
 * standard's problem, not a mistake: it requires a RECTANGULAR window
 * synchronised to the line, not a power-of-two block with a Hann on
 * it. Resample or interpolate to hit it; do not window it, because
 * the whole grouping scheme assumes rectangular weighting. */
uint32_t FFTA_IecWindowSamples(float sampleRate, float nominalLineHz);

/* One harmonic order's aggregated content.
 *
 * All four values are RMS in the input's own unit, so volts in gives
 * volts out and amps in gives amps out. */
typedef struct {
    uint32_t order;            /* h                                   */
    float    frequencyHz;      /* h * measured fundamental            */
    float    harmonicBin;      /* the single bin, for comparison      */
    float    subgroup;         /* Y_sg,h : the bin +/- 1 neighbour    */
    float    group;            /* Y_g,h  : the full inter-harmonic span */
    float    interharmGroup;   /* C_ig,h : between h and h+1          */
    float    interharmSubgroup;/* C_isg,h: the same, less the edges   */
} FFTA_IecHarmonic;

typedef struct {
    float    fundamentalRms;   /* the subgroup at h = 1               */
    uint32_t cycles;           /* 10 or 12, as used                   */
    uint32_t count;            /* how many orders were filled         */
    float    thdSubgroupPct;   /* THD-S: the standard's THD           */
    float    thdGroupPct;      /* THD-G                               */
    float    thdBinPct;        /* single-bin THD, for contrast        */
    float    totalInterharmRms;/* all interharmonic groups, RSS       */
} FFTA_IecSummary;

/* Aggregate a spectrum into IEC 61000-4-7 groups.
 *
 * `rmsMagnitude` is `bins` RMS magnitudes from a rectangular-windowed,
 * line-synchronised DFT of exactly `cycles` fundamental periods, so
 * harmonic h sits on bin h*cycles. Pass `cycles` from
 * FFTA_IecCyclesForLine.
 *
 * `out` receives up to `maxOrders` entries starting at h = 1. Pass
 * NULL for `out` with maxOrders 0 to get the summary alone.
 *
 * FFTA_ERR_SIZE if the spectrum is too short to hold even the first
 * group - a silently truncated harmonic sweep is worse than a
 * refusal, because the THD it produces looks plausible. */
FFTA_Status FFTA_IecHarmonicGroupsF32(const float* rmsMagnitude,
                                      uint32_t bins, uint32_t cycles,
                                      float binWidthHz,
                                      FFTA_IecHarmonic* out,
                                      uint32_t maxOrders,
                                      FFTA_IecSummary* summary);

/* ---- 2. IEEE 1459-2010 power quantities --------------------------- */

/* The decomposition a meter reports. Every field is in the natural
 * unit: W for active, var for reactive, VA for apparent.
 *
 * The identity worth remembering, because it is the reason the
 * standard exists: under distortion S^2 = P^2 + Q1^2 is FALSE. What
 * holds is S^2 = S1^2 + SN^2 and SN^2 = DI^2 + DV^2 + SH^2. */
typedef struct {
    float vRms;            /* total RMS voltage, all orders          */
    float iRms;            /* total RMS current                      */
    float v1Rms;           /* fundamental only                       */
    float i1Rms;

    float activeP;         /* P   : total active power, W            */
    float activeP1;        /* P1  : fundamental active power, W      */
    float activePh;        /* PH  : harmonic active power, W         */
    float reactiveQ1;      /* Q1  : fundamental reactive power, var  */

    float apparentS;       /* S   : V * I, VA                        */
    float apparentS1;      /* S1  : V1 * I1, VA                      */
    float apparentSn;      /* SN  : non-fundamental apparent, VA     */
    float apparentSh;      /* SH  : harmonic apparent, VA            */

    float distortionDi;    /* DI = V1 * IH - usually the largest     */
    float distortionDv;    /* DV = VH * I1                           */
    float nonactiveN;      /* N  = sqrt(S^2 - P^2), var              */

    float powerFactor;     /* PF  = P / S                            */
    float displacementPf;  /* PF1 = P1 / S1 - what a cap bank fixes  */
    float thdVoltagePct;
    float thdCurrentPct;
    bool  importing;       /* false when P < 0, i.e. exporting       */
} FFTA_PowerQuantities;

/* Compute the IEEE 1459 set from one-sided complex voltage and
 * current spectra.
 *
 * `v` and `i` hold `bins` entries each, in the library's
 * FFTA_AMPLITUDE_PEAK convention - magnitude is the PEAK amplitude of
 * that component. RMS per bin is derived internally (|X|/sqrt2, and
 * |X| for DC). Getting this wrong scales every power by two, so it is
 * stated rather than assumed.
 *
 * `fundamentalBin` is the bin carrying the fundamental: with an IEC
 * window that is exactly `cycles`. Must be >= 1 and < bins.
 *
 * Phase matters here and amplitude alone will not do: P needs
 * cos(theta_v - theta_i) per order, which is why this takes complex
 * spectra and the grouping above takes magnitudes. */
FFTA_Status FFTA_PowerQuantitiesF32(const FFTA_Complex32* v,
                                    const FFTA_Complex32* i,
                                    uint32_t bins,
                                    uint32_t fundamentalBin,
                                    FFTA_PowerQuantities* out);

/* ---- 3. symmetrical components and unbalance ---------------------- */

typedef struct {
    FFTA_Complex32 zero;        /* V0                                 */
    FFTA_Complex32 positive;    /* V1 - the component that does work  */
    FFTA_Complex32 negative;    /* V2 - the component that heats      */
    float zeroMag;
    float positiveMag;
    float negativeMag;
    float unbalanceIecPct;      /* 100 * |V2| / |V1|                  */
    float unbalanceZeroPct;     /* 100 * |V0| / |V1|                  */
} FFTA_SequenceComponents;

/* Fortescue decomposition of three phasors.
 *
 * Feed it the FUNDAMENTAL phasor of each phase - bin `fundamentalBin`
 * of each phase's spectrum - not an RMS scalar. The sequence split is
 * a phase operation; magnitudes alone cannot produce it, which is
 * exactly why the two approximations below exist.
 *
 * Do NOT synthesise the phasors by pairing measured magnitudes with
 * nominal 0/-120/+120 angles. For line-to-line voltages that set
 * does not close, and the function will faithfully report a
 * zero-sequence component that cannot physically exist on any
 * three-wire system - along with the wrong unbalance. With real
 * measured phasors this agrees with the magnitude-only formula below
 * to seven digits; with invented angles it does not agree with
 * anything.
 *
 * Phase ORDER matters: a set built in reverse rotation returns the
 * positive and negative sequences swapped, which reads as 6879%
 * unbalance rather than 1.45%.
 *
 * FFTA_ERR_NUMERIC if the positive sequence is zero (a dead or
 * fully-reversed supply): the ratio is undefined and returning a
 * large number would read as "very unbalanced" rather than "no
 * supply". */
FFTA_Status FFTA_SequenceComponentsF32(FFTA_Complex32 a,
                                       FFTA_Complex32 b,
                                       FFTA_Complex32 c,
                                       FFTA_SequenceComponents* out);

/* The NEMA field approximation: max deviation from the average, as a
 * percent of the average, from three magnitudes alone.
 *
 * This is NOT the same number as the IEC ratio and the two are not
 * interchangeable - 400/404/394 V reads 1.336% by NEMA and 1.454% by
 * IEC. Judge a limit with the definition it was written in.
 *
 * Returns a negative value if the inputs cannot produce one. */
float FFTA_UnbalanceNemaPct(float va, float vb, float vc);

/* The IEC negative-sequence ratio from three LINE-TO-LINE magnitudes
 * alone, with no phase information:
 *
 *   u2 = sqrt((1 - sqrt(3 - 6*beta)) / (1 + sqrt(3 - 6*beta))) * 100
 *   beta = (Vab^4 + Vbc^4 + Vca^4) / (Vab^2 + Vbc^2 + Vca^2)^2
 *
 * This exists because most field instruments give you three
 * magnitudes and nothing else, and because for LINE-TO-LINE voltages
 * the phases are not free: the three phasors must close
 * (Vab + Vbc + Vca = 0), so there is no zero sequence and the
 * magnitudes alone determine the answer.
 *
 * That constraint is also the trap. Feeding three line-to-line
 * MAGNITUDES into FFTA_SequenceComponentsF32 with nominal 0/-120/+120
 * angles invents a zero-sequence component that cannot physically
 * exist, and returns a different - wrong - unbalance. Use this
 * function for magnitudes, and the Fortescue one only when you have
 * real measured phasors.
 *
 * Returns a negative value if the inputs cannot produce one. */
float FFTA_UnbalanceIecFromMagnitudesPct(float vab, float vbc, float vca);

#ifdef __cplusplus
}
#endif

#endif /* FFTA_GRID_H */
