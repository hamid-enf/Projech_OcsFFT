/* =====================================================================
 * ffta_emc.c - CISPR detectors, limit lines, dBuV units.
 * See ffta_emc.h for the contract and the honest-scope statement.
 *
 * The twin of the C# EmcAnalysis, same arithmetic so the two stacks
 * answer the same number.
 * ===================================================================== */

#include <math.h>
#include <string.h>

#include "ffta_emc.h"

/* ln(10)/20 - the dB->linear exponent. Using exp(db*k) instead of
 * powf(10, db/20) is the same value by identity and one multiply plus
 * a hardware exp rather than a generic pow; on a long trace fed every
 * frame that is the difference between free and not. */
#define FFTA_LN10_OVER_20 0.11512925464970229f

/* ---- units -------------------------------------------------------- */

float FFTA_DbuVRmsFromDbVPeak(float dbVPeak, float correctionDb)
{
    /* +120 converts V to uV; -3.01 converts a peak bin to the rms a
     * receiver would report. */
    return dbVPeak + 120.0f - FFTA_PEAK_TO_RMS_DB + correctionDb;
}

float FFTA_DbuVRmsFromAmplitude(float amplitudePeak, float correctionDb)
{
    if (!(amplitudePeak > 0.0f)) return -240.0f;   /* the house floor */
    return FFTA_DbuVRmsFromDbVPeak(20.0f * log10f(amplitudePeak), correctionDb);
}

/* ---- CISPR detectors ---------------------------------------------- */

FFTA_Status FFTA_CisprInit(FFTA_CisprDetector* d, FFTA_CisprBand band,
                           float* qpStorage, float* avgStorage,
                           float* peakStorage, uint32_t bins)
{
    if (d == NULL || qpStorage == NULL || avgStorage == NULL
        || peakStorage == NULL) {
        return FFTA_ERR_NULL;
    }
    if (bins == 0u) return FFTA_ERR_SIZE;

    d->qp = qpStorage;
    d->avg = avgStorage;
    d->peak = peakStorage;
    d->bins = bins;
    d->frames = 0u;
    if (band == FFTA_CISPR_BAND_A) {
        d->chargeMs = FFTA_CISPR_A_CHARGE_MS;
        d->dischargeMs = FFTA_CISPR_A_DISCHARGE_MS;
    } else {
        d->chargeMs = FFTA_CISPR_BCD_CHARGE_MS;
        d->dischargeMs = FFTA_CISPR_BCD_DISCHARGE_MS;
    }
    d->averageMs = FFTA_CISPR_AVERAGE_MS;
    memset(d->qp, 0, (size_t)bins * sizeof(float));
    memset(d->avg, 0, (size_t)bins * sizeof(float));
    memset(d->peak, 0, (size_t)bins * sizeof(float));
    return FFTA_OK;
}

FFTA_Status FFTA_CisprSetTimes(FFTA_CisprDetector* d, float chargeMs,
                               float dischargeMs, float averageMs)
{
    if (d == NULL) return FFTA_ERR_NULL;
    if (!(chargeMs > 0.0f) || !(dischargeMs > 0.0f) || !(averageMs > 0.0f)) {
        return FFTA_ERR_BAD_CONFIG;
    }
    d->chargeMs = chargeMs;
    d->dischargeMs = dischargeMs;
    d->averageMs = averageMs;
    return FFTA_OK;
}

void FFTA_CisprReset(FFTA_CisprDetector* d)
{
    if (d == NULL) return;
    d->frames = 0u;
    if (d->qp != NULL && d->bins > 0u) {
        memset(d->qp, 0, (size_t)d->bins * sizeof(float));
        memset(d->avg, 0, (size_t)d->bins * sizeof(float));
        memset(d->peak, 0, (size_t)d->bins * sizeof(float));
    }
}

FFTA_Status FFTA_CisprFeedLinear(FFTA_CisprDetector* d, const float* envelope,
                                 uint32_t bins, float dtSeconds)
{
    if (d == NULL || envelope == NULL) return FFTA_ERR_NULL;
    if (d->qp == NULL || d->avg == NULL || d->peak == NULL) {
        return FFTA_ERR_NOT_INITIALIZED;
    }
    if (bins != d->bins) return FFTA_ERR_SIZE;
    /* A non-positive or non-finite step is a caller bug, and silently
     * substituting one would corrupt every subsequent reading. */
    if (!(dtSeconds > 0.0f) || !(dtSeconds < 1.0e30f)) {
        return FFTA_ERR_BAD_CONFIG;
    }

    if (d->frames == 0u) {
        /* PRECHARGE: the first frame sets the state rather than ramping
         * from zero, so the trace is live on frame one instead of
         * creeping up for the first few hundred ms. */
        for (uint32_t i = 0u; i < bins; ++i) {
            const float e = envelope[i];
            d->qp[i] = e;
            d->avg[i] = e;
            d->peak[i] = e;
        }
        d->frames = 1u;
        return FFTA_OK;
    }

    {
        const float ac = 1.0f - expf(-dtSeconds / (d->chargeMs * 0.001f));
        const float ad = 1.0f - expf(-dtSeconds / (d->dischargeMs * 0.001f));
        const float aa = 1.0f - expf(-dtSeconds / (d->averageMs * 0.001f));

        for (uint32_t i = 0u; i < bins; ++i) {
            const float e = envelope[i];
            const float q = d->qp[i];
            /* the switched constant IS the quasi-peak detector: fast up,
             * slow down, so the reading rides the repetition rate */
            d->qp[i] = q + (e - q) * ((e > q) ? ac : ad);
            d->avg[i] = d->avg[i] + (e - d->avg[i]) * aa;
            if (e > d->peak[i]) d->peak[i] = e;
        }
        ++d->frames;
    }
    return FFTA_OK;
}

FFTA_Status FFTA_CisprFeedDb(FFTA_CisprDetector* d, const float* db,
                             uint32_t bins, float dtSeconds)
{
    if (d == NULL || db == NULL) return FFTA_ERR_NULL;
    if (d->qp == NULL) return FFTA_ERR_NOT_INITIALIZED;
    if (bins != d->bins) return FFTA_ERR_SIZE;
    if (!(dtSeconds > 0.0f) || !(dtSeconds < 1.0e30f)) {
        return FFTA_ERR_BAD_CONFIG;
    }

    /* Converted in place against the state, one bin at a time, so no
     * scratch buffer is needed (this is a no-heap library and the
     * trace can be a million bins). */
    if (d->frames == 0u) {
        for (uint32_t i = 0u; i < bins; ++i) {
            const float e = expf(db[i] * FFTA_LN10_OVER_20);
            d->qp[i] = e;
            d->avg[i] = e;
            d->peak[i] = e;
        }
        d->frames = 1u;
        return FFTA_OK;
    }
    {
        const float ac = 1.0f - expf(-dtSeconds / (d->chargeMs * 0.001f));
        const float ad = 1.0f - expf(-dtSeconds / (d->dischargeMs * 0.001f));
        const float aa = 1.0f - expf(-dtSeconds / (d->averageMs * 0.001f));

        for (uint32_t i = 0u; i < bins; ++i) {
            const float e = expf(db[i] * FFTA_LN10_OVER_20);
            const float q = d->qp[i];
            d->qp[i] = q + (e - q) * ((e > q) ? ac : ad);
            d->avg[i] = d->avg[i] + (e - d->avg[i]) * aa;
            if (e > d->peak[i]) d->peak[i] = e;
        }
        ++d->frames;
    }
    return FFTA_OK;
}

FFTA_Status FFTA_CisprTraceDb(const FFTA_CisprDetector* d, int kind,
                              float* outDb, uint32_t bins, float floorDb)
{
    if (d == NULL || outDb == NULL) return FFTA_ERR_NULL;
    if (d->qp == NULL) return FFTA_ERR_NOT_INITIALIZED;
    if (bins != d->bins) return FFTA_ERR_SIZE;

    const float* src;
    switch (kind) {
    case 0:  src = d->qp;   break;
    case 1:  src = d->avg;  break;
    case 2:  src = d->peak; break;
    default: return FFTA_ERR_BAD_CONFIG;
    }
    for (uint32_t i = 0u; i < bins; ++i) {
        /* A dead bin is a TRUE zero here, not a phantom floor: it gets
         * the caller's display floor on the way out rather than -inf,
         * and the stored state stays honest. */
        outDb[i] = (src[i] > 0.0f) ? (20.0f * log10f(src[i])) : floorDb;
    }
    return FFTA_OK;
}

/* ---- limit lines --------------------------------------------------- */

FFTA_Status FFTA_LimitLineSet(FFTA_LimitLine* line, const float* mhz,
                              const float* dbuv, uint32_t count)
{
    if (line == NULL || mhz == NULL || dbuv == NULL) return FFTA_ERR_NULL;
    if (count < 2u || count > FFTA_LIMIT_MAX_POINTS) return FFTA_ERR_SIZE;

    for (uint32_t i = 0u; i < count; ++i) {
        if (!(mhz[i] > 0.0f)) return FFTA_ERR_BAD_CONFIG;  /* log axis */
        if (i > 0u && !(mhz[i] > mhz[i - 1u])) return FFTA_ERR_BAD_CONFIG;
        line->mhz[i] = mhz[i];
        line->dbuv[i] = dbuv[i];
    }
    line->count = count;
    return FFTA_OK;
}

FFTA_Status FFTA_LimitLineCispr32ClassBQp(FFTA_LimitLine* line)
{
    static const float f[4] = { 0.15f, 0.5f, 5.0f, 30.0f };
    static const float v[4] = { 66.0f, 56.0f, 56.0f, 60.0f };
    return FFTA_LimitLineSet(line, f, v, 4u);
}

FFTA_Status FFTA_LimitLineCispr32ClassBAverage(FFTA_LimitLine* line)
{
    static const float f[4] = { 0.15f, 0.5f, 5.0f, 30.0f };
    static const float v[4] = { 56.0f, 46.0f, 46.0f, 50.0f };
    return FFTA_LimitLineSet(line, f, v, 4u);
}

FFTA_Status FFTA_LimitLineCispr32ClassAQp(FFTA_LimitLine* line)
{
    static const float f[3] = { 0.15f, 0.5f, 30.0f };
    static const float v[3] = { 79.0f, 73.0f, 73.0f };
    return FFTA_LimitLineSet(line, f, v, 3u);
}

bool FFTA_LimitLineValueAtMhz(const FFTA_LimitLine* line, float mhz,
                              float* limitDbuv)
{
    if (line == NULL || limitDbuv == NULL || line->count < 2u) return false;
    if (mhz < line->mhz[0] || mhz > line->mhz[line->count - 1u]) {
        return false;   /* outside the span: NO verdict, never a pass */
    }
    for (uint32_t i = 1u; i < line->count; ++i) {
        if (mhz <= line->mhz[i]) {
            const float f0 = line->mhz[i - 1u], v0 = line->dbuv[i - 1u];
            const float f1 = line->mhz[i],      v1 = line->dbuv[i];
            if (f1 == f0) { *limitDbuv = v0; return true; }
            {
                /* LOG-linear: the tables are drawn on log paper, so a
                 * linear-in-Hz interpolation between 0.5 and 5 MHz is
                 * a different line entirely. */
                const float l0 = log10f(f0), l1 = log10f(f1);
                const float frac = (log10f(mhz) - l0) / (l1 - l0);
                *limitDbuv = v0 + (v1 - v0) * frac;
            }
            return true;
        }
    }
    *limitDbuv = line->dbuv[line->count - 1u];
    return true;
}

FFTA_Status FFTA_LimitLineEvaluate(const FFTA_LimitLine* line,
                                   const float* frequenciesHz,
                                   const float* dbuv, uint32_t bins,
                                   FFTA_LimitVerdict* verdict)
{
    if (line == NULL || frequenciesHz == NULL || dbuv == NULL
        || verdict == NULL) {
        return FFTA_ERR_NULL;
    }

    verdict->judged = false;
    verdict->pass = true;
    verdict->worstMarginDb = 0.0f;
    verdict->worstFrequencyHz = 0.0f;
    verdict->firstViolationHz = -1.0f;
    verdict->binsJudged = 0u;
    verdict->binsViolating = 0u;

    bool haveFinite = false;
    bool sawNonFinite = false;

    for (uint32_t i = 0u; i < bins; ++i) {
        float limit;
        if (!FFTA_LimitLineValueAtMhz(line, frequenciesHz[i] / 1.0e6f, &limit)) {
            continue;    /* outside the line's span - not judged */
        }
        verdict->judged = true;
        ++verdict->binsJudged;

        {
            const float v = dbuv[i];
            if (!(v >= -1.0e30f && v <= 1.0e30f)) {
                /* NaN / +-inf: a VIOLATION, never a silent pass. Every
                 * margin comparison against NaN is false, so without
                 * this branch the bin would slip through unjudged -
                 * and -inf would read an infinite margin, the cleanest
                 * pass in the sweep. */
                verdict->pass = false;
                ++verdict->binsViolating;
                sawNonFinite = true;
                if (verdict->firstViolationHz < 0.0f) {
                    verdict->firstViolationHz = frequenciesHz[i];
                }
                if (!haveFinite) {
                    verdict->worstFrequencyHz = frequenciesHz[i];
                }
                continue;
            }

            {
                const float margin = limit - v;
                /* The non-finite bins must not poison this race: the
                 * first FINITE in-span bin owns the margin, and a
                 * later finite bin can take it. */
                if (!haveFinite || margin < verdict->worstMarginDb) {
                    verdict->worstMarginDb = margin;
                    verdict->worstFrequencyHz = frequenciesHz[i];
                }
                haveFinite = true;
                if (margin < 0.0f) {
                    verdict->pass = false;
                    ++verdict->binsViolating;
                    if (verdict->firstViolationHz < 0.0f) {
                        verdict->firstViolationHz = frequenciesHz[i];
                    }
                }
            }
        }
    }

    if (verdict->judged && !haveFinite && sawNonFinite) {
        /* Only non-finite bins were in span - report the margin as
         * non-finite rather than inventing a number. */
        verdict->worstMarginDb = (float)NAN;
    }
    return FFTA_OK;
}
