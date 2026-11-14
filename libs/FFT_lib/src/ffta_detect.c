/* =====================================================================
 * ffta_detect.c - CFAR detection and FMCW radar geometry.
 * See ffta_detect.h for why guard cells matter and how CA and OS
 * fail differently.
 * ===================================================================== */

#include "ffta_detect.h"
#include "ffta_math.h"
#include <math.h>
#include <string.h>

#define SPEED_OF_LIGHT 299792458.0

FFTA_CfarConfig FFTA_CfarDefaults(void)
{
    FFTA_CfarConfig c;
    c.kind = FFTA_CFAR_CA;
    c.guardCells = 2u;
    c.trainingCells = 16u;
    c.falseAlarmRate = 1.0e-4f;
    c.osRank = 0.75f;
    return c;
}

float FFTA_CfarAlpha(uint32_t referenceCells, float falseAlarmRate)
{
    if (referenceCells == 0u) return -1.0f;
    if (!(falseAlarmRate > 0.0f) || !(falseAlarmRate < 1.0f))
        return -1.0f;
    const double n = (double)referenceCells;
    /* alpha = N * (Pfa^(-1/N) - 1). With large N and a small Pfa the
     * bracket approaches ln(1/Pfa)/N, so alpha tends to a constant -
     * which is the sense in which more training cells buy accuracy
     * rather than sensitivity. */
    const double a = n * (pow((double)falseAlarmRate, -1.0 / n) - 1.0);
    if (!(a > 0.0) || !(a < 1.0e12)) return -1.0f;
    return (float)a;
}

/* The k-th smallest of a set, by VALUE bisection. No scratch buffer,
 * no mutation of the caller's data - the same approach the machine
 * module uses for its median, and the reason this module needs no
 * workspace at all. */
static float kth_smallest_1d(const float* cells, uint32_t count,
                             uint32_t centre, uint32_t guard,
                             uint32_t training, uint32_t k)
{
    float lo = INFINITY, hi = -INFINITY;
    const uint32_t inner = guard;
    const uint32_t outer = guard + training;

    for (uint32_t d = inner + 1u; d <= outer; ++d) {
        const uint32_t a = centre - d;
        const uint32_t b = centre + d;
        if (a < count) { if (cells[a] < lo) lo = cells[a];
                         if (cells[a] > hi) hi = cells[a]; }
        if (b < count) { if (cells[b] < lo) lo = cells[b];
                         if (cells[b] > hi) hi = cells[b]; }
    }
    if (!(lo <= hi)) return 0.0f;

    /* 40 halvings takes a float interval below its own resolution. */
    for (int it = 0; it < 40; ++it) {
        const float mid = lo + 0.5f * (hi - lo);
        if (!(mid > lo) || !(mid < hi)) break;
        uint32_t below = 0u;
        for (uint32_t d = inner + 1u; d <= outer; ++d) {
            const uint32_t a = centre - d;
            const uint32_t b = centre + d;
            if (a < count && cells[a] <= mid) ++below;
            if (b < count && cells[b] <= mid) ++below;
        }
        if (below >= k) hi = mid; else lo = mid;
    }
    return hi;
}

FFTA_Status FFTA_CfarDetect1dF32(const float* cells, uint32_t count,
                                 const FFTA_CfarConfig* cfg,
                                 FFTA_Detection* out,
                                 uint32_t maxDetections,
                                 FFTA_DetectionReport* report)
{
    if (!cells || !cfg || !report) return FFTA_ERR_NULL;
    if (maxDetections > 0u && !out) return FFTA_ERR_NULL;
    if (cfg->trainingCells == 0u) return FFTA_ERR_BAD_CONFIG;
    if (cfg->kind != FFTA_CFAR_CA && cfg->kind != FFTA_CFAR_OS)
        return FFTA_ERR_BAD_CONFIG;

    const uint32_t half = cfg->guardCells + cfg->trainingCells;
    if (count < 2u * half + 1u) return FFTA_ERR_SIZE;

    const uint32_t refCells = 2u * cfg->trainingCells;
    const float alpha = FFTA_CfarAlpha(refCells, cfg->falseAlarmRate);
    if (!(alpha > 0.0f)) return FFTA_ERR_BAD_CONFIG;

    memset(report, 0, sizeof(*report));
    report->alpha = alpha;
    /* Cells nearer than half a window to either end have no
     * reference region. Reporting the number keeps the blind zone
     * visible instead of looking like "no targets there". */
    report->edgeCellsSkipped = 2u * half;

    uint32_t osK = 0u;
    if (cfg->kind == FFTA_CFAR_OS) {
        double r = (double)cfg->osRank;
        if (!(r > 0.0) || !(r < 1.0)) r = 0.75;
        osK = (uint32_t)(r * (double)refCells + 0.5);
        if (osK == 0u) osK = 1u;
        if (osK > refCells) osK = refCells;
    }

    double floorSum = 0.0;
    uint32_t tested = 0u;

    for (uint32_t i = half; i + half < count; ++i) {
        float noise;

        if (cfg->kind == FFTA_CFAR_CA) {
            double sum = 0.0;
            for (uint32_t d = cfg->guardCells + 1u; d <= half; ++d) {
                sum += (double)cells[i - d];
                sum += (double)cells[i + d];
            }
            noise = (float)(sum / (double)refCells);
        } else {
            noise = kth_smallest_1d(cells, count, i, cfg->guardCells,
                                    cfg->trainingCells, osK);
        }

        floorSum += (double)noise;
        ++tested;

        const float threshold = alpha * noise;
        if (cells[i] > threshold && threshold > 0.0f) {
            report->totalDetections += 1u;
            if (report->count < maxDetections) {
                FFTA_Detection* d = &out[report->count];
                d->index = i;
                d->value = cells[i];
                d->threshold = threshold;
                d->snrDb = (noise > 0.0f)
                    ? (float)(10.0 * log10((double)cells[i] /
                                           (double)noise))
                    : INFINITY;
                report->count += 1u;
            }
        }
    }

    report->cellsTested = tested;
    report->meanNoiseFloor = (tested > 0u)
        ? (float)(floorSum / (double)tested) : 0.0f;
    return FFTA_OK;
}

/* 2-D reference annulus: the (2*(g+t)+1)^2 block minus its
 * (2*g+1)^2 guard core. */
static double annulus_sum(const float* map, uint32_t cols,
                          uint32_t r, uint32_t c,
                          uint32_t guard, uint32_t half,
                          uint32_t* countOut)
{
    double sum = 0.0;
    uint32_t n = 0u;
    for (uint32_t dr = 0; dr <= 2u * half; ++dr) {
        const uint32_t rr = r - half + dr;
        for (uint32_t dc = 0; dc <= 2u * half; ++dc) {
            const uint32_t cc = c - half + dc;
            const uint32_t ar = (dr > half) ? (dr - half) : (half - dr);
            const uint32_t ac = (dc > half) ? (dc - half) : (half - dc);
            if (ar <= guard && ac <= guard) continue;  /* guard core */
            sum += (double)map[(size_t)rr * cols + cc];
            ++n;
        }
    }
    if (countOut) *countOut = n;
    return sum;
}

FFTA_Status FFTA_CfarDetect2dF32(const float* map,
                                 uint32_t rows, uint32_t cols,
                                 const FFTA_CfarConfig* cfg,
                                 FFTA_Detection2d* out,
                                 uint32_t maxDetections,
                                 FFTA_DetectionReport* report)
{
    if (!map || !cfg || !report) return FFTA_ERR_NULL;
    if (maxDetections > 0u && !out) return FFTA_ERR_NULL;
    if (cfg->trainingCells == 0u) return FFTA_ERR_BAD_CONFIG;

    const uint32_t half = cfg->guardCells + cfg->trainingCells;
    if (rows < 2u * half + 1u || cols < 2u * half + 1u)
        return FFTA_ERR_SIZE;

    /* Reference population of the annulus, needed for alpha. */
    const uint32_t block = (2u * half + 1u) * (2u * half + 1u);
    const uint32_t core = (2u * cfg->guardCells + 1u) *
                          (2u * cfg->guardCells + 1u);
    const uint32_t refCells = block - core;
    if (refCells == 0u) return FFTA_ERR_BAD_CONFIG;

    const float alpha = FFTA_CfarAlpha(refCells, cfg->falseAlarmRate);
    if (!(alpha > 0.0f)) return FFTA_ERR_BAD_CONFIG;

    memset(report, 0, sizeof(*report));
    report->alpha = alpha;
    report->edgeCellsSkipped = rows * cols -
        (rows - 2u * half) * (cols - 2u * half);

    double floorSum = 0.0;
    uint32_t tested = 0u;

    for (uint32_t r = half; r + half < rows; ++r) {
        for (uint32_t c = half; c + half < cols; ++c) {
            uint32_t n = 0u;
            const double sum = annulus_sum(map, cols, r, c,
                                           cfg->guardCells, half, &n);
            if (n == 0u) continue;
            const float noise = (float)(sum / (double)n);
            floorSum += (double)noise;
            ++tested;

            const float threshold = alpha * noise;
            const float v = map[(size_t)r * cols + c];
            if (v > threshold && threshold > 0.0f) {
                report->totalDetections += 1u;
                if (report->count < maxDetections) {
                    FFTA_Detection2d* d = &out[report->count];
                    d->row = r;
                    d->col = c;
                    d->value = v;
                    d->threshold = threshold;
                    d->snrDb = (noise > 0.0f)
                        ? (float)(10.0 * log10((double)v / (double)noise))
                        : INFINITY;
                    report->count += 1u;
                }
            }
        }
    }

    report->cellsTested = tested;
    report->meanNoiseFloor = (tested > 0u)
        ? (float)(floorSum / (double)tested) : 0.0f;
    return FFTA_OK;
}

/* ---- 2. FMCW geometry --------------------------------------------- */

FFTA_Status FFTA_FmcwGeometryOf(const FFTA_FmcwConfig* cfg,
                                FFTA_FmcwGeometry* out)
{
    if (!cfg || !out) return FFTA_ERR_NULL;
    if (!(cfg->sweepBandwidthHz > 0.0f)) return FFTA_ERR_BAD_CONFIG;
    if (!(cfg->sweepTimeSeconds > 0.0f)) return FFTA_ERR_BAD_CONFIG;
    if (!(cfg->centerFrequencyHz > 0.0f)) return FFTA_ERR_BAD_CONFIG;
    if (!(cfg->sampleRate > 0.0f)) return FFTA_ERR_BAD_CONFIG;
    if (cfg->samplesPerChirp < 2u || cfg->chirpsPerFrame < 2u)
        return FFTA_ERR_SIZE;

    memset(out, 0, sizeof(*out));

    const double c = SPEED_OF_LIGHT;
    const double slope = (double)cfg->sweepBandwidthHz /
                         (double)cfg->sweepTimeSeconds;
    const double lambda = c / (double)cfg->centerFrequencyHz;

    out->chirpSlopeHzPerS = (float)slope;
    out->wavelengthM = (float)lambda;

    /* Range resolution is c/(2B) and depends on BANDWIDTH ALONE.
     * Not on sweep time, sample rate or FFT length. Zero-padding the
     * range FFT produces more bins at the same resolution. */
    out->rangeResolutionM = (float)(c / (2.0 * (double)cfg->sweepBandwidthHz));

    /* The furthest range whose beat frequency still fits under
     * Nyquist. */
    out->maxRangeM = (float)((double)cfg->sampleRate * c /
                             (4.0 * slope));

    /* Doppler: one chirp period is the slow-time sample interval. */
    const double tCri = (double)cfg->sweepTimeSeconds;
    out->maxVelocityMs = (float)(lambda / (4.0 * tCri));
    out->velocityResolutionMs =
        (float)(lambda / (2.0 * (double)cfg->chirpsPerFrame * tCri));
    return FFTA_OK;
}

float FFTA_FmcwRangeOfBin(const FFTA_FmcwConfig* cfg, uint32_t rangeBin)
{
    if (!cfg) return -1.0f;
    if (!(cfg->sweepBandwidthHz > 0.0f) ||
        !(cfg->sweepTimeSeconds > 0.0f) ||
        !(cfg->sampleRate > 0.0f) || cfg->samplesPerChirp < 2u)
        return -1.0f;
    if (rangeBin >= cfg->samplesPerChirp) return -1.0f;

    const double slope = (double)cfg->sweepBandwidthHz /
                         (double)cfg->sweepTimeSeconds;
    const double fBeat = (double)rangeBin * (double)cfg->sampleRate /
                         (double)cfg->samplesPerChirp;
    return (float)(SPEED_OF_LIGHT * fBeat / (2.0 * slope));
}

float FFTA_FmcwVelocityOfBin(const FFTA_FmcwConfig* cfg,
                             uint32_t dopplerBin)
{
    if (!cfg) return 0.0f;
    if (!(cfg->centerFrequencyHz > 0.0f) ||
        !(cfg->sweepTimeSeconds > 0.0f) || cfg->chirpsPerFrame < 2u)
        return 0.0f;
    if (dopplerBin >= cfg->chirpsPerFrame) return 0.0f;

    const uint32_t n = cfg->chirpsPerFrame;
    /* Bins above the halfway point are NEGATIVE Doppler. Reading
     * them as high positive speeds turns an approaching target into
     * one fleeing at the maximum unambiguous velocity. */
    const double k = (dopplerBin < n / 2u)
        ? (double)dopplerBin
        : (double)dopplerBin - (double)n;

    const double lambda = SPEED_OF_LIGHT / (double)cfg->centerFrequencyHz;
    const double fd = k / ((double)n * (double)cfg->sweepTimeSeconds);
    return (float)(fd * lambda / 2.0);
}
