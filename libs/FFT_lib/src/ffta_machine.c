/* =====================================================================
 * ffta_machine.c - rotating machinery condition monitoring.
 * See ffta_machine.h for what this is and what it deliberately is not.
 * ===================================================================== */

#include "ffta_machine.h"
#include "ffta_math.h"
#include <math.h>
#include <string.h>

#ifndef FFTA_PI_D
#define FFTA_PI_D 3.14159265358979323846
#endif

/* ---- 1. bearing defect frequencies -------------------------------- */

FFTA_Status FFTA_BearingFrequenciesF32(const FFTA_BearingGeometry* geom,
                                       float shaftRpm,
                                       FFTA_BearingFrequencies* out)
{
    if (!geom || !out) return FFTA_ERR_NULL;
    if (geom->ballCount == 0u) return FFTA_ERR_BAD_CONFIG;
    if (!(geom->ballDiameter > 0.0f)) return FFTA_ERR_BAD_CONFIG;
    if (!(geom->pitchDiameter > 0.0f)) return FFTA_ERR_BAD_CONFIG;
    if (geom->ballDiameter >= geom->pitchDiameter) return FFTA_ERR_BAD_CONFIG;
    if (!(shaftRpm > 0.0f)) return FFTA_ERR_BAD_CONFIG;
    if (!(geom->contactAngleDeg > -90.0f) ||
        !(geom->contactAngleDeg < 90.0f)) return FFTA_ERR_BAD_CONFIG;

    memset(out, 0, sizeof(*out));

    const double n  = (double)geom->ballCount;
    const double bd = (double)geom->ballDiameter;
    const double pd = (double)geom->pitchDiameter;
    const double th = (double)geom->contactAngleDeg * FFTA_PI_D / 180.0;
    const double r  = (bd / pd) * cos(th);     /* the one ratio that matters */

    /* The classic kinematic set, assuming pure rolling and no slip.
     * Real bearings slip a little, so a measured line sits within
     * about 1-2% of these - which is why a tolerance band, not an
     * exact bin, is the right way to look for them. */
    const double ftf  = 0.5 * (1.0 - r);
    const double bpfo = n * ftf;
    const double bpfi = 0.5 * n * (1.0 + r);
    const double bsf  = 0.5 * (pd / bd) * (1.0 - r * r);

    const double fr = (double)shaftRpm / 60.0;

    out->shaftHz   = (float)fr;
    out->ftfOrder  = (float)ftf;
    out->bpfoOrder = (float)bpfo;
    out->bpfiOrder = (float)bpfi;
    out->bsfOrder  = (float)bsf;
    out->ftfHz     = (float)(ftf  * fr);
    out->bpfoHz    = (float)(bpfo * fr);
    out->bpfiHz    = (float)(bpfi * fr);
    out->bsfHz     = (float)(bsf  * fr);
    return FFTA_OK;
}

/* ---- 2. ISO 20816 severity ---------------------------------------- */

/* ISO 20816-3 evaluation zone boundaries, mm/s RMS, as
 * [group][mounting][A|B|C upper bound]. Zone D is "above C". */
static const float ISO_LIMITS[2][2][3] = {
    /* GROUP1 (300 kW .. 50 MW) */
    { { 2.3f, 4.5f,  7.1f },    /* rigid    */
      { 3.5f, 7.1f, 11.0f } },  /* flexible */
    /* GROUP2 (15 kW .. 300 kW) */
    { { 1.4f, 2.8f,  4.5f },    /* rigid    */
      { 2.3f, 4.5f,  7.1f } }   /* flexible */
};

static void iso_index(FFTA_IsoMachineGroup g, FFTA_IsoMounting m,
                      int* gi, int* mi)
{
    *gi = (g == FFTA_ISO_GROUP2) ? 1 : 0;
    *mi = (m == FFTA_ISO_FLEXIBLE) ? 1 : 0;
}

FFTA_Status FFTA_VelocityRmsMmPerSec(const float* accelAmplitude,
                                     uint32_t bins, uint32_t fftSize,
                                     float sampleRate,
                                     float bandLowHz, float bandHighHz,
                                     float* outMmPerSec)
{
    if (!accelAmplitude || !outMmPerSec) return FFTA_ERR_NULL;
    if (bins == 0u || fftSize == 0u) return FFTA_ERR_SIZE;
    if (!(sampleRate > 0.0f)) return FFTA_ERR_BAD_CONFIG;

    *outMmPerSec = 0.0f;

    /* The ISO band. A caller who passes 0 gets the standard's own
     * limits rather than an accidental 0 Hz edge - dividing the DC
     * bin by its frequency is a division by zero wearing a hat. */
    float lo = (bandLowHz  > 0.0f) ? bandLowHz  : 10.0f;
    float hi = (bandHighHz > 0.0f) ? bandHighHz : 1000.0f;
    if (hi <= lo) return FFTA_ERR_BAD_CONFIG;

    const double binHz = (double)sampleRate / (double)fftSize;
    const double nyq = 0.5 * (double)sampleRate;
    if ((double)hi > nyq) hi = (float)nyq;
    if ((double)lo >= (double)hi) return FFTA_ERR_BAD_CONFIG;

    double sumSq = 0.0;
    uint32_t used = 0u;
    for (uint32_t k = 1u; k < bins; ++k) {       /* k=0 is DC: skipped */
        const double f = (double)k * binHz;
        if (f < (double)lo) continue;
        if (f > (double)hi) break;
        /* a[m/s^2] peak -> v[m/s] peak = a / (2 pi f); RMS = peak/sqrt2 */
        const double vpeak = (double)accelAmplitude[k] / (2.0 * FFTA_PI_D * f);
        sumSq += 0.5 * vpeak * vpeak;
        ++used;
    }
    if (used == 0u) return FFTA_ERR_SIZE;

    *outMmPerSec = (float)(sqrt(sumSq) * 1000.0);  /* m/s -> mm/s */
    return FFTA_OK;
}

FFTA_IsoZone FFTA_Iso20816Zone(float velocityRmsMmPerSec,
                               FFTA_IsoMachineGroup group,
                               FFTA_IsoMounting mounting)
{
    int gi, mi;
    iso_index(group, mounting, &gi, &mi);
    const float* lim = ISO_LIMITS[gi][mi];
    if (velocityRmsMmPerSec <= lim[0]) return FFTA_ISO_ZONE_A;
    if (velocityRmsMmPerSec <= lim[1]) return FFTA_ISO_ZONE_B;
    if (velocityRmsMmPerSec <= lim[2]) return FFTA_ISO_ZONE_C;
    return FFTA_ISO_ZONE_D;
}

const char* FFTA_IsoZoneName(FFTA_IsoZone zone)
{
    switch (zone) {
        case FFTA_ISO_ZONE_A: return "A";
        case FFTA_ISO_ZONE_B: return "B";
        case FFTA_ISO_ZONE_C: return "C";
        case FFTA_ISO_ZONE_D: return "D";
        default: break;
    }
    return "?";
}

float FFTA_Iso20816ZoneLimit(FFTA_IsoZone zone,
                             FFTA_IsoMachineGroup group,
                             FFTA_IsoMounting mounting)
{
    int gi, mi;
    iso_index(group, mounting, &gi, &mi);
    switch (zone) {
        case FFTA_ISO_ZONE_A: return ISO_LIMITS[gi][mi][0];
        case FFTA_ISO_ZONE_B: return ISO_LIMITS[gi][mi][1];
        case FFTA_ISO_ZONE_C: return ISO_LIMITS[gi][mi][2];
        default: break;
    }
    return (float)INFINITY;      /* zone D is unbounded above */
}

/* ---- 3. impulsiveness indicators ---------------------------------- */

FFTA_Status FFTA_TimeIndicatorsF32(const float* samples, uint32_t n,
                                   FFTA_TimeIndicators* out)
{
    if (!samples || !out) return FFTA_ERR_NULL;
    if (n < 2u) return FFTA_ERR_SIZE;

    memset(out, 0, sizeof(*out));

    double mean = 0.0;
    for (uint32_t i = 0; i < n; ++i) mean += (double)samples[i];
    mean /= (double)n;

    /* Second, third and fourth central moments in one pass over the
     * deviations. Accumulating raw moments and subtracting would lose
     * most of the precision on a signal with a large DC offset - and
     * an accelerometer on a machine always has one. */
    double m2 = 0.0, m3 = 0.0, m4 = 0.0, peak = 0.0;
    for (uint32_t i = 0; i < n; ++i) {
        const double d = (double)samples[i] - mean;
        const double d2 = d * d;
        m2 += d2;
        m3 += d2 * d;
        m4 += d2 * d2;
        const double a = (d < 0.0) ? -d : d;
        if (a > peak) peak = a;
    }
    m2 /= (double)n; m3 /= (double)n; m4 /= (double)n;

    const double rms = sqrt(m2);
    out->mean = (float)mean;
    out->rms  = (float)rms;
    out->peak = (float)peak;

    if (rms > 0.0) {
        out->crestFactor = (float)(peak / rms);
        out->kurtosis    = (float)(m4 / (m2 * m2));
        out->skewness    = (float)(m3 / (m2 * rms));
    } else {
        /* A dead-flat signal. Crest factor is 0/0 and kurtosis is
         * undefined; reporting 3.0 ("Gaussian") would be a lie, so
         * they stay zero and the caller can see rms == 0. */
        out->crestFactor = 0.0f;
        out->kurtosis    = 0.0f;
        out->skewness    = 0.0f;
    }
    return FFTA_OK;
}

/* ---- 4. fault attribution ----------------------------------------- */

/* Peak amplitude within +/- tol bins of a target frequency. Real
 * lines are never exactly on a bin centre and the shaft speed itself
 * is only known to a fraction of a percent. */
static float peak_near(const float* amp, uint32_t bins,
                       double targetHz, double binHz, uint32_t tol)
{
    if (!(targetHz > 0.0) || !(binHz > 0.0)) return 0.0f;
    const double kf = targetHz / binHz;
    if (kf < 1.0) return 0.0f;
    const uint32_t kc = (uint32_t)(kf + 0.5);
    const uint32_t lo = (kc > tol) ? (kc - tol) : 1u;
    uint32_t hi = kc + tol;
    if (hi >= bins) hi = bins - 1u;
    if (lo > hi) return 0.0f;
    float best = 0.0f;
    for (uint32_t k = lo; k <= hi; ++k)
        if (amp[k] > best) best = amp[k];
    return best;
}

/* Median bin amplitude by bisection on the VALUE, so the caller's
 * spectrum stays const and no scratch array is needed. The same
 * trick the IMD code uses - a library that may not allocate cannot
 * sort a copy. */
static float median_amplitude(const float* amp, uint32_t bins)
{
    if (bins < 3u) return 0.0f;
    float lo = 0.0f, hi = 0.0f;
    for (uint32_t k = 1u; k < bins; ++k) if (amp[k] > hi) hi = amp[k];
    if (!(hi > 0.0f)) return 0.0f;
    const uint32_t count = bins - 1u;
    const uint32_t target = count / 2u;
    for (int it = 0; it < 60; ++it) {
        const float mid = 0.5f * (lo + hi);
        uint32_t below = 0u;
        for (uint32_t k = 1u; k < bins; ++k) if (amp[k] <= mid) ++below;
        if (below > target) hi = mid; else lo = mid;
    }
    return 0.5f * (lo + hi);
}

FFTA_Status FFTA_MachineDiagnoseF32(const float* amplitude, uint32_t bins,
                                    uint32_t fftSize, float sampleRate,
                                    float shaftRpm,
                                    FFTA_MachineReport* out)
{
    if (!amplitude || !out) return FFTA_ERR_NULL;
    if (bins < 8u || fftSize == 0u) return FFTA_ERR_SIZE;
    if (!(sampleRate > 0.0f) || !(shaftRpm > 0.0f))
        return FFTA_ERR_BAD_CONFIG;

    memset(out, 0, sizeof(*out));
    out->fault = FFTA_MACHINE_OK;

    const double binHz  = (double)sampleRate / (double)fftSize;
    const double shaftHz = (double)shaftRpm / 60.0;
    if (shaftHz < binHz) return FFTA_ERR_BAD_CONFIG;  /* 1x below bin 1 */

    const uint32_t tol = 2u;
    const float floorAmp = median_amplitude(amplitude, bins);
    out->noiseFloor = floorAmp;

    out->order1Amplitude = peak_near(amplitude, bins, shaftHz,       binHz, tol);
    out->order2Amplitude = peak_near(amplitude, bins, shaftHz * 2.0, binHz, tol);
    out->order3Amplitude = peak_near(amplitude, bins, shaftHz * 3.0, binHz, tol);

    /* How many running-speed harmonics stand clearly above the floor.
     * "Clearly" is 6 dB (x2) - below that a harmonic is not
     * distinguishable from the grass it sits on. */
    const float gate = floorAmp * 2.0f;
    uint32_t harmonics = 0u;
    double synchronousSq = 0.0;
    for (uint32_t h = 1u; h <= 10u; ++h) {
        const double f = shaftHz * (double)h;
        if (f / binHz >= (double)(bins - 1u)) break;
        const float a = peak_near(amplitude, bins, f, binHz, tol);
        if (a > gate) ++harmonics;
        synchronousSq += (double)a * (double)a;
    }
    out->harmonicCount = harmonics;

    /* Total energy above the floor, and the share of it that is NOT
     * on an integer order. Bearing lines are non-synchronous by
     * construction, so this ratio is the bearing's fingerprint. */
    double totalSq = 0.0;
    for (uint32_t k = 1u; k < bins; ++k) {
        const double a = (double)amplitude[k];
        if (a > (double)gate) totalSq += a * a;
    }
    if (totalSq > 0.0) {
        double nonSync = totalSq - synchronousSq;
        if (nonSync < 0.0) nonSync = 0.0;
        out->nonSynchronousRatio = (float)(nonSync / totalSq);
    }

    const float a1 = out->order1Amplitude;
    const float a2 = out->order2Amplitude;

    /* Nothing stands above the floor: say so rather than inventing
     * a diagnosis out of noise. */
    if (!(a1 > gate) && !(a2 > gate) && out->nonSynchronousRatio < 0.5f) {
        out->fault = FFTA_MACHINE_OK;
        out->confidence = 0.0f;
        return FFTA_OK;
    }

    /* Order of the tests matters. Looseness also shows 1x and 2x, so
     * the long harmonic series has to be checked before imbalance,
     * or every loose machine reads as imbalance. */
    if (harmonics >= 5u) {
        out->fault = FFTA_MACHINE_LOOSENESS;
        out->confidence = (float)(harmonics - 4u) / 6.0f;
    } else if (out->nonSynchronousRatio > 0.6f) {
        out->fault = FFTA_MACHINE_BEARING;
        out->confidence = (out->nonSynchronousRatio - 0.6f) / 0.4f;
    } else if (a2 > 0.5f * a1) {
        out->fault = FFTA_MACHINE_MISALIGNMENT;
        out->confidence = (a1 > 0.0f) ? (a2 / a1) : 1.0f;
        if (out->confidence > 1.0f) out->confidence = 1.0f;
    } else if (a1 > gate) {
        out->fault = FFTA_MACHINE_IMBALANCE;
        const float rest = (a2 > out->order3Amplitude)
                         ? a2 : out->order3Amplitude;
        out->confidence = (a1 > 0.0f) ? (1.0f - rest / a1) : 0.0f;
    }

    if (out->confidence < 0.0f) out->confidence = 0.0f;
    if (out->confidence > 1.0f) out->confidence = 1.0f;
    return FFTA_OK;
}

const char* FFTA_MachineFaultName(FFTA_MachineFault fault)
{
    switch (fault) {
        case FFTA_MACHINE_OK:           return "no clear fault";
        case FFTA_MACHINE_IMBALANCE:    return "imbalance";
        case FFTA_MACHINE_MISALIGNMENT: return "misalignment";
        case FFTA_MACHINE_LOOSENESS:    return "looseness";
        case FFTA_MACHINE_BEARING:      return "bearing";
        default: break;
    }
    return "unknown";
}
