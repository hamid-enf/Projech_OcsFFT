/* =====================================================================
 * ffta_emc.h - the EMC pack: CISPR detectors, limit lines, dBuV units.
 *
 * WHY THIS IS NOT JUST "take the FFT and look at it". A compliance
 * receiver does not report the FFT. It reports what a specified
 * DETECTOR makes of the signal over a specified dwell, and the limit
 * tables are written against those detectors. The same emission reads
 * three different numbers under peak, quasi-peak and average, and the
 * gap between them is the whole point: it is how the standard
 * distinguishes a continuous carrier from an occasional click.
 *
 *   PEAK      - the envelope maximum. Fastest to sweep, always the
 *               harshest, so it is the pre-scan: whatever passes under
 *               the peak detector passes, full stop, and needs no
 *               further measurement.
 *   QUASI-PEAK- charges fast and decays slowly, so its reading rises
 *               with the REPETITION RATE of a disturbance. A one-shot
 *               click barely moves it; a 10 kHz switching comb drives
 *               it nearly to the peak. This is the detector most
 *               conducted/radiated limits are written against, because
 *               it approximates the annoyance of interference.
 *   AVERAGE   - a one-pole mean of the envelope. A continuous carrier
 *               reads the same as under peak; a pulsed emission reads
 *               far lower. Running QP and average together is how you
 *               tell "a steady carrier" from "a burst": they agree on
 *               the former and diverge on the latter.
 *
 * THE MODEL, STATED HONESTLY. This is the switched charge/discharge
 * ENGINEERING MODEL of the CISPR 16-1-1 detector, not a certified
 * receiver. The charge/discharge constants are the standard's
 * (band B/C/D 1 ms / 160 ms, band A 45 ms / 500 ms) and the dynamics
 * they produce are the right ones, but a formal measurement also
 * specifies the IF bandwidth (9 kHz above 150 kHz, 200 Hz below),
 * the dwell per step and the detector's own pre/post filters. Use
 * this to FIND problems and to track fixes; use an accredited lab to
 * certify. Nothing here will tell you a product is compliant.
 *
 * The limit lines are piecewise LOG-LINEAR in frequency - the EMC
 * convention, because the tables are drawn on log paper and a
 * linear-in-Hz interpolation between 0.5 and 5 MHz is simply a
 * different line. Outside a line's span there is NO verdict: a band
 * the standard does not cover must never report a pass.
 *
 * NO HEAP: the detector's two state arrays are caller-owned.
 * ===================================================================== */
#ifndef FFTA_EMC_H
#define FFTA_EMC_H

#include "ffta_types.h"
#include "ffta_status.h"

#ifdef __cplusplus
extern "C" {
#endif

/* ---- units -------------------------------------------------------- */

/* 20*log10(sqrt(2)) = 10*log10(2): the peak-to-RMS penalty of a pure
 * tone. A receiver is an RMS meter; an FFT bin is a peak amplitude.
 * Comparing one against the other without this term is a 3.01 dB
 * error in the harsh direction - a false FAIL on everything sitting
 * in the last 3 dB under the line. */
#define FFTA_PEAK_TO_RMS_DB 3.0102999566398121f

/* One spectrum bin, dBV peak -> dBuV RMS, plus the user's correction
 * (LISN insertion loss, cable loss, attenuator, antenna factor). */
float FFTA_DbuVRmsFromDbVPeak(float dbVPeak, float correctionDb);

/* Linear amplitude (volts peak) -> dBuV RMS, same bridge. */
float FFTA_DbuVRmsFromAmplitude(float amplitudePeak, float correctionDb);

/* ---- CISPR detectors ---------------------------------------------- */

typedef enum {
    FFTA_CISPR_BAND_A = 0,   /* 9 kHz .. 150 kHz : 45 ms / 500 ms  */
    FFTA_CISPR_BAND_BCD      /* 150 kHz .. 1 GHz: 1 ms / 160 ms    */
} FFTA_CisprBand;

/* Band A (9-150 kHz) charge/discharge, milliseconds. */
#define FFTA_CISPR_A_CHARGE_MS      45.0f
#define FFTA_CISPR_A_DISCHARGE_MS  500.0f
/* Band B/C/D (150 kHz-1 GHz). */
#define FFTA_CISPR_BCD_CHARGE_MS     1.0f
#define FFTA_CISPR_BCD_DISCHARGE_MS 160.0f
/* The average detector's default one-pole constant. */
#define FFTA_CISPR_AVERAGE_MS      100.0f

/* The per-bin detector state. qp/avg/peak point at caller-owned
 * storage of `bins` floats each; the struct never allocates. */
typedef struct {
    float*   qp;            /* quasi-peak state, linear    */
    float*   avg;           /* average state, linear       */
    float*   peak;          /* running max, linear         */
    uint32_t bins;
    uint32_t frames;        /* how many feeds have landed  */
    float    chargeMs;
    float    dischargeMs;
    float    averageMs;
} FFTA_CisprDetector;

/* Bind the caller's storage and load the band's constants. */
FFTA_Status FFTA_CisprInit(FFTA_CisprDetector* d, FFTA_CisprBand band,
                           float* qpStorage, float* avgStorage,
                           float* peakStorage, uint32_t bins);

/* Override the time constants (all in ms, all must be > 0). */
FFTA_Status FFTA_CisprSetTimes(FFTA_CisprDetector* d, float chargeMs,
                               float dischargeMs, float averageMs);

/* Feed one analysis of LINEAR envelope amplitudes.
 *
 * `dtSeconds` is the time that actually elapsed since the previous
 * feed - the wall clock, NOT the block's own N/fs. This matters more
 * than it looks: in a live view the analyses arrive on a 250 ms timer
 * while each block may cover 65 ms. Charging the detector by the
 * block duration instead of the real cadence makes an intermittent
 * burst read tens of dB high, because the state never gets the
 * decay time it actually had.
 *
 * The FIRST feed precharges the state to the envelope rather than
 * ramping up from zero, so a trace is live immediately. */
FFTA_Status FFTA_CisprFeedLinear(FFTA_CisprDetector* d, const float* envelope,
                                 uint32_t bins, float dtSeconds);

/* Same, from a dB trace (10^(db/20) per bin). */
FFTA_Status FFTA_CisprFeedDb(FFTA_CisprDetector* d, const float* db,
                             uint32_t bins, float dtSeconds);

/* Cold start - the next feed precharges again. */
void FFTA_CisprReset(FFTA_CisprDetector* d);

/* Read a detector trace out in dB. `kind`: 0 = quasi-peak,
 * 1 = average, 2 = peak. A dead bin floors at `floorDb` rather than
 * returning -inf (charts need a number). */
FFTA_Status FFTA_CisprTraceDb(const FFTA_CisprDetector* d, int kind,
                              float* outDb, uint32_t bins, float floorDb);

/* ---- limit lines --------------------------------------------------- */

#define FFTA_LIMIT_MAX_POINTS 16u

/* Piecewise log-linear (MHz, dBuV). */
typedef struct {
    float    mhz[FFTA_LIMIT_MAX_POINTS];
    float    dbuv[FFTA_LIMIT_MAX_POINTS];
    uint32_t count;
} FFTA_LimitLine;

/* Points must be strictly increasing in frequency. */
FFTA_Status FFTA_LimitLineSet(FFTA_LimitLine* line, const float* mhz,
                              const float* dbuv, uint32_t count);

/* CISPR 32 Class B conducted, quasi-peak:
 * 66 dBuV at 150 kHz falling log-linearly to 56 at 500 kHz, flat to
 * 5 MHz, 60 from 5 to 30 MHz. */
FFTA_Status FFTA_LimitLineCispr32ClassBQp(FFTA_LimitLine* line);
/* The same shape 10 dB lower - the average limit. */
FFTA_Status FFTA_LimitLineCispr32ClassBAverage(FFTA_LimitLine* line);
/* Class A conducted (industrial): 79 dBuV to 500 kHz, then 73. */
FFTA_Status FFTA_LimitLineCispr32ClassAQp(FFTA_LimitLine* line);

/* The limit at a frequency. Returns false when `mhz` is outside the
 * line's span - the caller must NOT treat that as a pass. */
bool FFTA_LimitLineValueAtMhz(const FFTA_LimitLine* line, float mhz,
                              float* limitDbuv);

typedef struct {
    bool     judged;            /* false when no bin fell in the span */
    bool     pass;
    float    worstMarginDb;     /* limit - value; negative = over     */
    float    worstFrequencyHz;
    float    firstViolationHz;  /* -1 when none                       */
    uint32_t binsJudged;
    uint32_t binsViolating;
} FFTA_LimitVerdict;

/* Judge a trace (frequencies in Hz, values in dBuV). Bins outside the
 * line's span are skipped, not passed.
 *
 * FAIL-OPEN IS A BUG, so a non-finite reading counts as a VIOLATION.
 * An imported trace can carry NaN or -inf, and every naive margin
 * comparison against NaN is false - such a bin would otherwise slip
 * through unjudged, and -inf would read an infinite margin, i.e. the
 * cleanest pass in the sweep. A non-finite bin also must not poison
 * the worst-margin race: the finite worst still wins, and the margin
 * is only reported non-finite when NO finite in-span bin exists. */
FFTA_Status FFTA_LimitLineEvaluate(const FFTA_LimitLine* line,
                                   const float* frequenciesHz,
                                   const float* dbuv, uint32_t bins,
                                   FFTA_LimitVerdict* verdict);

#ifdef __cplusplus
}
#endif

#endif /* FFTA_EMC_H */
