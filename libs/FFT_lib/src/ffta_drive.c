/* =====================================================================
 * ffta_drive.c - motor drives, rectifiers and switching converters.
 * See ffta_drive.h for scope and for what this deliberately is not.
 * ===================================================================== */

#include "ffta_drive.h"
#include "ffta_math.h"
#include <math.h>
#include <string.h>

/* ---- shared helpers ----------------------------------------------- */

/* Largest amplitude within +/- tol bins of a target frequency, and
 * where it was found. Real lines never land exactly on a bin. */
static float peak_near(const float* amp, uint32_t bins,
                       double targetHz, double binHz, uint32_t tol,
                       uint32_t* whereOut)
{
    if (whereOut) *whereOut = 0u;
    if (!(targetHz > 0.0) || !(binHz > 0.0)) return 0.0f;
    const double kf = targetHz / binHz;
    if (kf < 1.0 || kf > (double)(bins - 1u)) return 0.0f;
    const uint32_t kc = (uint32_t)(kf + 0.5);
    const uint32_t lo = (kc > tol) ? (kc - tol) : 1u;
    uint32_t hi = kc + tol;
    if (hi >= bins) hi = bins - 1u;
    float best = 0.0f; uint32_t where = lo;
    for (uint32_t k = lo; k <= hi; ++k) {
        if (amp[k] > best) { best = amp[k]; where = k; }
    }
    if (whereOut) *whereOut = where;
    return best;
}

/* ---- 1. MCSA : induction motor slip ------------------------------- */

float FFTA_MotorSynchronousRpm(float lineHz, uint32_t poles)
{
    if (!(lineHz > 0.0f)) return 0.0f;
    if (poles < 2u || (poles % 2u) != 0u) return 0.0f;
    return (float)(120.0 * (double)lineHz / (double)poles);
}

float FFTA_MotorSlip(float synchronousRpm, float actualRpm)
{
    if (!(synchronousRpm > 0.0f)) return -1.0f;
    if (!(actualRpm >= 0.0f)) return -1.0f;
    const double s = ((double)synchronousRpm - (double)actualRpm) /
                     (double)synchronousRpm;
    if (s < 0.0 || s > 1.0) return -1.0f;
    return (float)s;
}

/* ---- 1b. MCSA : broken rotor bar ---------------------------------- */

const char* FFTA_RotorConditionName(FFTA_RotorCondition c)
{
    switch (c) {
        case FFTA_ROTOR_UNKNOWN: return "not resolvable";
        case FFTA_ROTOR_HEALTHY: return "healthy";
        case FFTA_ROTOR_SUSPECT: return "suspect";
        case FFTA_ROTOR_BROKEN:  return "broken bar(s)";
        case FFTA_ROTOR_SEVERE:  return "severe";
        default: break;
    }
    return "unknown";
}

static FFTA_RotorCondition grade_dbc(float dbc)
{
    /* The field-practice bands. They are guidance, not a standard,
     * and the header says so: trend the number, do not treat one
     * reading as a verdict. */
    if (dbc < -50.0f) return FFTA_ROTOR_HEALTHY;
    if (dbc < -45.0f) return FFTA_ROTOR_SUSPECT;
    if (dbc < -35.0f) return FFTA_ROTOR_BROKEN;
    return FFTA_ROTOR_SEVERE;
}

FFTA_Status FFTA_RotorBarScanF32(const float* amplitude, uint32_t bins,
                                 uint32_t fftSize, float sampleRate,
                                 float lineHz, float slip,
                                 uint32_t searchBins,
                                 FFTA_RotorBarReport* out)
{
    if (!amplitude || !out) return FFTA_ERR_NULL;
    if (bins < 8u || fftSize == 0u) return FFTA_ERR_SIZE;
    if (!(sampleRate > 0.0f) || !(lineHz > 0.0f))
        return FFTA_ERR_BAD_CONFIG;
    if (!(slip > 0.0f) || !(slip < 1.0f)) return FFTA_ERR_BAD_CONFIG;

    memset(out, 0, sizeof(*out));
    out->condition = FFTA_ROTOR_UNKNOWN;

    const double binHz = (double)sampleRate / (double)fftSize;
    out->binWidthHz = (float)binHz;
    out->slip = slip;

    /* Find the real fundamental near the nominal: the grid drifts,
     * and a VFD output is wherever the drive put it. Looking 2% away
     * costs nothing and prevents measuring a sideband offset from
     * the wrong centre. */
    uint32_t fundBin = 0u;
    const uint32_t fundTol = (uint32_t)(0.02 * (double)lineHz / binHz) + 2u;
    const float fundAmp = peak_near(amplitude, bins, (double)lineHz,
                                    binHz, fundTol, &fundBin);
    if (!(fundAmp > 0.0f) || fundBin == 0u) return FFTA_ERR_NUMERIC;

    const double fLine = (double)fundBin * binHz;
    out->lineHz = (float)fLine;
    out->fundamentalAmp = fundAmp;

    const double spacing = 2.0 * (double)slip * fLine;
    out->sidebandSpacingHz = (float)spacing;
    out->lowerSidebandHz = (float)(fLine - spacing);
    out->upperSidebandHz = (float)(fLine + spacing);
    out->binsToSideband = (float)(spacing / binHz);

    /* The capture length that WOULD put the sideband far enough out.
     * binWidth = fs/N and we need spacing >= MIN * binWidth, so the
     * record must last at least MIN / spacing seconds. This is the
     * single most useful number in the report when the answer is
     * "you cannot see it yet". */
    out->requiredSeconds = (spacing > 0.0)
        ? (float)((double)FFTA_MCSA_MIN_SIDEBAND_BINS / spacing)
        : 0.0f;

    out->resolved = (out->binsToSideband >= FFTA_MCSA_MIN_SIDEBAND_BINS);

    const uint32_t tol = (searchBins == 0u) ? 2u : searchBins;
    out->lowerSidebandAmp = peak_near(amplitude, bins,
                                      fLine - spacing, binHz, tol, NULL);
    out->upperSidebandAmp = peak_near(amplitude, bins,
                                      fLine + spacing, binHz, tol, NULL);

    const double inv = 1.0 / (double)fundAmp;
    out->lowerDbc = (out->lowerSidebandAmp > 0.0f)
        ? (float)(20.0 * log10((double)out->lowerSidebandAmp * inv))
        : -200.0f;
    out->upperDbc = (out->upperSidebandAmp > 0.0f)
        ? (float)(20.0 * log10((double)out->upperSidebandAmp * inv))
        : -200.0f;
    out->worstDbc = (out->lowerDbc > out->upperDbc)
                  ? out->lowerDbc : out->upperDbc;

    /* Only grade it if the measurement was actually possible. An
     * unresolved capture still produces two dBc numbers - they are
     * the fundamental's own skirt, and grading them would report
     * every healthy lightly-loaded motor as severely faulted. */
    out->condition = out->resolved ? grade_dbc(out->worstDbc)
                                   : FFTA_ROTOR_UNKNOWN;
    return FFTA_OK;
}

/* ---- 2. rectifier front end and DC link --------------------------- */

FFTA_Status FFTA_RectifierAnalyzeF32(const float* amplitude, uint32_t bins,
                                     uint32_t fftSize, float sampleRate,
                                     float lineHz,
                                     FFTA_RectifierReport* out)
{
    if (!amplitude || !out) return FFTA_ERR_NULL;
    if (bins < 8u || fftSize == 0u) return FFTA_ERR_SIZE;
    if (!(sampleRate > 0.0f) || !(lineHz > 0.0f))
        return FFTA_ERR_BAD_CONFIG;

    memset(out, 0, sizeof(*out));

    const double binHz = (double)sampleRate / (double)fftSize;
    const double nyq = 0.5 * (double)sampleRate;
    out->dcLevel = amplitude[0];

    /* Decide the pulse number from the evidence. A 6-pulse bridge
     * puts its first ripple at 6x line; a 12-pulse bridge cancels
     * that one and starts at 12x. Assuming 6 for a 12-pulse drive
     * reports a 300 Hz ripple that does not exist. */
    const double f6  = 6.0  * (double)lineHz;
    const double f12 = 12.0 * (double)lineHz;
    const double f2  = 2.0  * (double)lineHz;

    const float a6  = (f6  < nyq) ? peak_near(amplitude, bins, f6,  binHz, 2u, NULL) : 0.0f;
    const float a12 = (f12 < nyq) ? peak_near(amplitude, bins, f12, binHz, 2u, NULL) : 0.0f;
    const float a2  = (f2  < nyq) ? peak_near(amplitude, bins, f2,  binHz, 2u, NULL) : 0.0f;

    uint32_t pulses;
    if (a6 >= a12 && a6 >= a2)       pulses = 6u;
    else if (a12 > a6 && a12 >= a2)  pulses = 12u;
    else                             pulses = 2u;   /* single-phase */
    out->pulseNumber = pulses;

    const double fr = (double)pulses * (double)lineHz;
    out->rippleHz = (float)fr;
    out->fundamentalRipple = peak_near(amplitude, bins, fr, binHz, 2u, NULL);
    out->secondRipple = (2.0 * fr < nyq)
        ? peak_near(amplitude, bins, 2.0 * fr, binHz, 2u, NULL) : 0.0f;

    /* Ripple RMS over the ripple harmonics. Peak amplitudes, so each
     * contributes (A/sqrt2)^2 = A^2/2 to the mean square. */
    double sumSq = 0.0;
    for (uint32_t h = 1u; h <= 10u; ++h) {
        const double f = fr * (double)h;
        if (f >= nyq) break;
        const float a = peak_near(amplitude, bins, f, binHz, 2u, NULL);
        sumSq += 0.5 * (double)a * (double)a;
    }
    out->rippleRms = (float)sqrt(sumSq);
    out->ripplePercent = (out->dcLevel > 0.0f)
        ? (float)(100.0 * (double)out->rippleRms / (double)out->dcLevel)
        : 0.0f;

    /* Asymmetry: on a balanced three-phase bridge the line frequency
     * and its second harmonic are suppressed. Energy there means a
     * diode, a fuse or a phase is down - which is a different repair
     * from a tired capacitor, so it is reported separately rather
     * than folded into the ripple figure. */
    const float a1 = peak_near(amplitude, bins, (double)lineHz,
                               binHz, 2u, NULL);
    out->lineFrequencyLeak = a1;
    if (pulses >= 6u) {
        const double leak = sqrt(0.5 * ((double)a1 * (double)a1 +
                                        (double)a2 * (double)a2));
        out->asymmetryPercent = (out->rippleRms > 0.0f)
            ? (float)(100.0 * leak / (double)out->rippleRms)
            : 0.0f;
    }
    return FFTA_OK;
}

/* ---- 3. switching converter output -------------------------------- */

FFTA_Status FFTA_ConverterRippleF32(const float* amplitude, uint32_t bins,
                                    uint32_t fftSize, float sampleRate,
                                    float expectedSwitchingHz,
                                    float searchSpanHz,
                                    FFTA_ConverterRipple* out)
{
    if (!amplitude || !out) return FFTA_ERR_NULL;
    if (bins < 8u || fftSize == 0u) return FFTA_ERR_SIZE;
    if (!(sampleRate > 0.0f)) return FFTA_ERR_BAD_CONFIG;

    memset(out, 0, sizeof(*out));

    const double binHz = (double)sampleRate / (double)fftSize;
    const double nyq = 0.5 * (double)sampleRate;

    uint32_t swBin = 0u;
    if (expectedSwitchingHz > 0.0f) {
        const uint32_t tol = (searchSpanHz > 0.0f)
            ? (uint32_t)(0.5 * (double)searchSpanHz / binHz) + 1u : 2u;
        out->switchingAmp = peak_near(amplitude, bins,
                                      (double)expectedSwitchingHz,
                                      binHz, tol, &swBin);
    } else {
        /* No hint: the tallest non-DC bin is the switching line.
         * Bin 0 is excluded because the DC level of a supply is
         * always the tallest thing in its own spectrum. */
        float best = 0.0f;
        for (uint32_t k = 1u; k < bins; ++k) {
            if (amplitude[k] > best) { best = amplitude[k]; swBin = k; }
        }
        out->switchingAmp = best;
    }
    if (swBin == 0u) return FFTA_ERR_NUMERIC;
    const double fsw = (double)swBin * binHz;
    out->switchingHz = (float)fsw;

    /* Total ripple = everything above DC. */
    double totalSq = 0.0;
    for (uint32_t k = 1u; k < bins; ++k) {
        const double a = (double)amplitude[k];
        totalSq += 0.5 * a * a;
    }
    out->totalRippleRms = (float)sqrt(totalSq);

    /* Switching harmonics 2..N, and the count that actually stand
     * out. */
    double harmSq = 0.0;
    double onHarmonicSq = 0.5 * (double)out->switchingAmp *
                                (double)out->switchingAmp;
    uint32_t found = 0u;
    for (uint32_t h = 2u; h <= 20u; ++h) {
        const double f = fsw * (double)h;
        if (f >= nyq) break;
        const float a = peak_near(amplitude, bins, f, binHz, 2u, NULL);
        const double c = 0.5 * (double)a * (double)a;
        harmSq += c;
        onHarmonicSq += c;
        if (a > 0.0f) ++found;
    }
    out->harmonicRms = (float)sqrt(harmSq);
    out->harmonicCount = found;

    double broadSq = totalSq - onHarmonicSq;
    if (broadSq < 0.0) broadSq = 0.0;
    out->broadbandRms = (float)sqrt(broadSq);
    out->broadbandFraction = (totalSq > 0.0)
        ? (float)(broadSq / totalSq) : 0.0f;
    return FFTA_OK;
}
