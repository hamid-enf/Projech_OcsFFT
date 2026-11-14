/* =====================================================================
 * ffta_xspectrum.c - two-channel analysis: FRF, coherence, correlation.
 * See ffta_xspectrum.h, especially the note on single-frame coherence.
 * ===================================================================== */

#include "ffta_xspectrum.h"
#include "ffta_fft.h"
#include "ffta_ifft.h"
#include "ffta_math.h"
#include <math.h>
#include <string.h>

/* ---- 1. accumulation ---------------------------------------------- */

FFTA_Status FFTA_XSpectrumInit(FFTA_XSpectrum* acc,
                               float* gxxStorage, float* gyyStorage,
                               FFTA_Complex32* gxyStorage, uint32_t bins)
{
    if (!acc || !gxxStorage || !gyyStorage || !gxyStorage)
        return FFTA_ERR_NULL;
    if (bins == 0u) return FFTA_ERR_SIZE;
    acc->gxx = gxxStorage;
    acc->gyy = gyyStorage;
    acc->gxy = gxyStorage;
    acc->bins = bins;
    acc->frames = 0u;
    return FFTA_XSpectrumReset(acc);
}

FFTA_Status FFTA_XSpectrumReset(FFTA_XSpectrum* acc)
{
    if (!acc || !acc->gxx || !acc->gyy || !acc->gxy) return FFTA_ERR_NULL;
    for (uint32_t k = 0; k < acc->bins; ++k) {
        acc->gxx[k] = 0.0f;
        acc->gyy[k] = 0.0f;
        acc->gxy[k].re = 0.0f;
        acc->gxy[k].im = 0.0f;
    }
    acc->frames = 0u;
    return FFTA_OK;
}

FFTA_Status FFTA_XSpectrumAccumulate(FFTA_XSpectrum* acc,
                                     const FFTA_Complex32* x,
                                     const FFTA_Complex32* y)
{
    if (!acc || !x || !y) return FFTA_ERR_NULL;
    if (!acc->gxx || !acc->gyy || !acc->gxy) return FFTA_ERR_NOT_INITIALIZED;

    for (uint32_t k = 0; k < acc->bins; ++k) {
        const float xr = x[k].re, xi = x[k].im;
        const float yr = y[k].re, yi = y[k].im;

        acc->gxx[k] += xr * xr + xi * xi;
        acc->gyy[k] += yr * yr + yi * yi;

        /* conj(X) * Y. Getting this conjugation backwards negates
         * every phase in the FRF, which still looks like a plausible
         * curve - it just says the response leads the force. */
        acc->gxy[k].re += xr * yr + xi * yi;
        acc->gxy[k].im += xr * yi - xi * yr;
    }
    acc->frames += 1u;
    return FFTA_OK;
}

/* ---- 2. FRF and coherence ----------------------------------------- */

FFTA_Status FFTA_CoherenceBinF32(const FFTA_XSpectrum* acc, uint32_t bin,
                                 float* out)
{
    if (!acc || !out) return FFTA_ERR_NULL;
    if (!acc->gxx || !acc->gyy || !acc->gxy) return FFTA_ERR_NOT_INITIALIZED;
    if (bin >= acc->bins) return FFTA_ERR_SIZE;

    /* The guard that matters. One frame forces gamma^2 to exactly 1
     * by the Cauchy-Schwarz equality, not by the measurement being
     * good. Reporting it would be reporting an artefact of the
     * arithmetic as a quality metric. */
    if (acc->frames < 2u) return FFTA_ERR_NOT_INITIALIZED;

    const double gxx = (double)acc->gxx[bin];
    const double gyy = (double)acc->gyy[bin];
    const double den = gxx * gyy;
    if (!(den > 0.0)) { *out = 0.0f; return FFTA_OK; }

    const double cr = (double)acc->gxy[bin].re;
    const double ci = (double)acc->gxy[bin].im;
    double g2 = (cr * cr + ci * ci) / den;

    /* Coherence is bounded by 1 in exact arithmetic; float round-off
     * can edge past it, and a 1.0000001 would fail a caller's
     * range assertion for no real reason. */
    if (g2 > 1.0) g2 = 1.0;
    if (g2 < 0.0) g2 = 0.0;
    *out = (float)g2;
    return FFTA_OK;
}

FFTA_Status FFTA_FrfBinF32(const FFTA_XSpectrum* acc, uint32_t bin,
                           FFTA_FrfEstimator est, FFTA_FrfBin* out)
{
    if (!acc || !out) return FFTA_ERR_NULL;
    if (!acc->gxx || !acc->gyy || !acc->gxy) return FFTA_ERR_NOT_INITIALIZED;
    if (bin >= acc->bins) return FFTA_ERR_SIZE;
    if (est != FFTA_FRF_H1 && est != FFTA_FRF_H2 && est != FFTA_FRF_HV)
        return FFTA_ERR_BAD_CONFIG;
    if (acc->frames == 0u) return FFTA_ERR_NOT_INITIALIZED;

    memset(out, 0, sizeof(*out));
    out->coherence = -1.0f;      /* "not meaningful yet" */

    const double gxx = (double)acc->gxx[bin];
    const double gyy = (double)acc->gyy[bin];
    const double cr  = (double)acc->gxy[bin].re;
    const double ci  = (double)acc->gxy[bin].im;
    const double cmag2 = cr * cr + ci * ci;

    double hr = 0.0, hi = 0.0;

    switch (est) {
    case FFTA_FRF_H1:
        /* H1 = Gxy / Gxx. Gxx is real, so this is a plain scale. */
        if (!(gxx > 0.0)) return FFTA_ERR_NUMERIC;
        hr = cr / gxx;
        hi = ci / gxx;
        break;

    case FFTA_FRF_H2:
        /* H2 = Gyy / Gyx, and Gyx = conj(Gxy). Dividing a real by a
         * complex: Gyy * Gxy / |Gxy|^2, since 1/conj(z) = z/|z|^2. */
        if (!(cmag2 > 0.0)) return FFTA_ERR_NUMERIC;
        hr = gyy * cr / cmag2;
        hi = gyy * ci / cmag2;
        break;

    case FFTA_FRF_HV:
    default: {
        /* The geometric mean. |Hv| = sqrt(|H1|*|H2|) = sqrt(Gyy/Gxx)
         * exactly, and the phase is that of H1 and H2 alike (they
         * differ only in magnitude), so take it from Gxy directly
         * rather than averaging two angles across a branch cut. */
        if (!(gxx > 0.0) || !(cmag2 > 0.0)) return FFTA_ERR_NUMERIC;
        const double mag = sqrt(gyy / gxx);
        const double cm = sqrt(cmag2);
        hr = mag * cr / cm;
        hi = mag * ci / cm;
        break;
    }
    }

    out->h.re = (float)hr;
    out->h.im = (float)hi;
    out->magnitude = (float)sqrt(hr * hr + hi * hi);
    out->phaseRad = (float)atan2(hi, hr);

    if (acc->frames >= 2u) {
        float g2 = 0.0f;
        if (FFTA_CoherenceBinF32(acc, bin, &g2) == FFTA_OK)
            out->coherence = g2;
    }
    return FFTA_OK;
}

FFTA_Status FFTA_FrfF32(const FFTA_XSpectrum* acc, FFTA_FrfEstimator est,
                        FFTA_Complex32* h, float* magnitude,
                        float* phaseRad, float* coherence)
{
    if (!acc) return FFTA_ERR_NULL;
    if (!acc->gxx || !acc->gyy || !acc->gxy) return FFTA_ERR_NOT_INITIALIZED;
    if (acc->frames == 0u) return FFTA_ERR_NOT_INITIALIZED;

    for (uint32_t k = 0; k < acc->bins; ++k) {
        FFTA_FrfBin b;
        const FFTA_Status st = FFTA_FrfBinF32(acc, k, est, &b);
        if (st != FFTA_OK) {
            /* An empty bin (no excitation there) is not a reason to
             * abandon the sweep: report zero and carry on, so one
             * dead bin cannot discard a whole measurement. */
            if (h)         { h[k].re = 0.0f; h[k].im = 0.0f; }
            if (magnitude) magnitude[k] = 0.0f;
            if (phaseRad)  phaseRad[k] = 0.0f;
            if (coherence) coherence[k] = 0.0f;
            continue;
        }
        if (h)         h[k] = b.h;
        if (magnitude) magnitude[k] = b.magnitude;
        if (phaseRad)  phaseRad[k] = b.phaseRad;
        if (coherence) coherence[k] = (b.coherence < 0.0f) ? 0.0f
                                                           : b.coherence;
    }
    return FFTA_OK;
}

FFTA_Status FFTA_CoherenceReportF32(const FFTA_XSpectrum* acc,
                                    uint32_t firstBin, uint32_t lastBin,
                                    float threshold,
                                    FFTA_CoherenceReport* out)
{
    if (!acc || !out) return FFTA_ERR_NULL;
    if (!acc->gxx || !acc->gyy || !acc->gxy) return FFTA_ERR_NOT_INITIALIZED;

    memset(out, 0, sizeof(*out));
    out->frames = acc->frames;
    out->minCoherence = 1.0f;

    if (acc->frames < 2u) {
        /* Report the shortfall rather than a perfect score. */
        out->trustworthy = false;
        out->minCoherence = 0.0f;
        return FFTA_ERR_NOT_INITIALIZED;
    }
    if (lastBin >= acc->bins) lastBin = acc->bins - 1u;
    /* Skip DC: coherence at bin 0 is meaningless and only drags the
     * mean down. */
    if (firstBin == 0u) firstBin = 1u;
    if (firstBin > lastBin) return FFTA_ERR_SIZE;

    double sum = 0.0;
    uint32_t n = 0u;
    for (uint32_t k = firstBin; k <= lastBin; ++k) {
        float g2 = 0.0f;
        if (FFTA_CoherenceBinF32(acc, k, &g2) != FFTA_OK) continue;
        sum += (double)g2;
        ++n;
        if (g2 < out->minCoherence) {
            out->minCoherence = g2;
            out->worstBin = k;
        }
        if (g2 < threshold) out->binsBelowThreshold += 1u;
    }
    out->binsConsidered = n;
    out->meanCoherence = (n > 0u) ? (float)(sum / (double)n) : 0.0f;
    out->trustworthy = (n > 0u) && (out->meanCoherence >= threshold);
    return FFTA_OK;
}

/* ---- 3. correlation ------------------------------------------------ */

static FFTA_Status correlate_core(const float* a, const float* b,
                                  uint32_t length, uint32_t fftSize,
                                  FFTA_Complex32* work,
                                  float* out, uint32_t maxLag,
                                  bool normalize)
{
    if (!a || !b || !work || !out) return FFTA_ERR_NULL;
    if (length == 0u) return FFTA_ERR_SIZE;
    if (!FFTA_IsPowerOfTwo(fftSize)) return FFTA_ERR_BAD_CONFIG;

    /* The headroom rule. An FFT produces CIRCULAR correlation; with
     * fftSize < 2*length the tail wraps and lands back at a short
     * lag, where it is indistinguishable from a real echo. Refusing
     * is the only safe answer - a wrapped peak is a plausible wrong
     * number, which is worse than no number. */
    if (fftSize < 2u * length) return FFTA_ERR_SIZE;
    if (maxLag >= length) return FFTA_ERR_SIZE;
    if (maxLag == 0u) return FFTA_ERR_SIZE;

    FFTA_Complex32* A = work;
    FFTA_Complex32* B = work + fftSize;

    for (uint32_t n = 0; n < fftSize; ++n) {
        A[n].re = (n < length) ? a[n] : 0.0f;
        A[n].im = 0.0f;
        B[n].re = (n < length) ? b[n] : 0.0f;
        B[n].im = 0.0f;
    }

    FFTA_Status st = FFTA_FftComplexF32(A, fftSize);
    if (st != FFTA_OK) return st;
    st = FFTA_FftComplexF32(B, fftSize);
    if (st != FFTA_OK) return st;

    /* conj(A) * B, matching the Gxy convention above so that a
     * positive lag means b is DELAYED relative to a. */
    for (uint32_t k = 0; k < fftSize; ++k) {
        const float ar = A[k].re, ai = A[k].im;
        const float br = B[k].re, bi = B[k].im;
        A[k].re = ar * br + ai * bi;
        A[k].im = ar * bi - ai * br;
    }

    st = FFTA_InverseComplexF32(A, fftSize);
    if (st != FFTA_OK) return st;

    /* Unwrap: lag m lives at index m for m >= 0 and at fftSize+m for
     * m < 0. */
    for (uint32_t i = 0; i <= 2u * maxLag; ++i) {
        const int32_t lag = (int32_t)i - (int32_t)maxLag;
        const uint32_t idx = (lag >= 0)
            ? (uint32_t)lag
            : (uint32_t)((int32_t)fftSize + lag);
        out[i] = A[idx].re;
    }

    if (normalize) {
        /* Divide by sqrt(Raa(0) * Rbb(0)) so the result is a
         * correlation coefficient. Computed from the time series
         * directly: it is exact, and cheaper than two more
         * transforms. */
        double ea = 0.0, eb = 0.0;
        for (uint32_t n = 0; n < length; ++n) {
            ea += (double)a[n] * (double)a[n];
            eb += (double)b[n] * (double)b[n];
        }
        const double den = sqrt(ea * eb);
        if (!(den > 0.0)) return FFTA_ERR_NUMERIC;
        const float inv = (float)(1.0 / den);
        for (uint32_t i = 0; i <= 2u * maxLag; ++i) out[i] *= inv;
    }
    return FFTA_OK;
}

FFTA_Status FFTA_CrossCorrelateF32(const float* a, const float* b,
                                   uint32_t length, uint32_t fftSize,
                                   FFTA_Complex32* work,
                                   float* out, uint32_t maxLag,
                                   bool normalize)
{
    return correlate_core(a, b, length, fftSize, work, out, maxLag,
                          normalize);
}

FFTA_Status FFTA_AutoCorrelateF32(const float* a, uint32_t length,
                                  uint32_t fftSize, FFTA_Complex32* work,
                                  float* out, uint32_t maxLag,
                                  bool normalize)
{
    return correlate_core(a, a, length, fftSize, work, out, maxLag,
                          normalize);
}

FFTA_Status FFTA_DelayEstimateF32(const float* r, uint32_t maxLag,
                                  float sampleRate,
                                  FFTA_DelayEstimate* out)
{
    if (!r || !out) return FFTA_ERR_NULL;
    if (maxLag == 0u) return FFTA_ERR_SIZE;
    if (!(sampleRate > 0.0f)) return FFTA_ERR_BAD_CONFIG;

    memset(out, 0, sizeof(*out));
    const uint32_t n = 2u * maxLag + 1u;

    /* Peak of the MAGNITUDE: an inverted copy of a signal is still a
     * detection, and for a reflection off a lower-impedance boundary
     * it is the physically expected one. */
    uint32_t pk = 0u;
    float best = fabsf(r[0]);
    for (uint32_t i = 1; i < n; ++i) {
        const float v = fabsf(r[i]);
        if (v > best) { best = v; pk = i; }
    }
    if (!(best > 0.0f)) return FFTA_ERR_NUMERIC;

    out->lagSamples = (int32_t)pk - (int32_t)maxLag;
    out->peakValue = r[pk];

    /* Parabolic interpolation through the three points around the
     * peak. Worth roughly a tenth of a sample on clean broadband
     * data, which at 1 MHz is the difference between 3.4 mm and
     * 34 mm of ultrasonic path. */
    double frac = 0.0;
    if (pk > 0u && pk + 1u < n) {
        const double ym = fabs((double)r[pk - 1u]);
        const double y0 = fabs((double)r[pk]);
        const double yp = fabs((double)r[pk + 1u]);
        const double den = ym - 2.0 * y0 + yp;
        if (fabs(den) > 1e-20) {
            frac = 0.5 * (ym - yp) / den;
            /* A parabola fitted to three samples can only place the
             * vertex within half a bin of the centre; anything
             * outside that means the fit, not the peak, moved. */
            if (frac > 0.5) frac = 0.5;
            if (frac < -0.5) frac = -0.5;
        }
    }
    out->lagSubSample = (float)((double)out->lagSamples + frac);
    out->delaySeconds = (float)((double)out->lagSubSample /
                                (double)sampleRate);
    out->bReferenceLeads = (out->lagSubSample < 0.0f);

    /* Separation margin: the main peak against the best competitor
     * outside its own skirt. Not a probability - 1.0 simply means a
     * second lag explains the data just as well. */
    float runnerUp = 0.0f;
    const uint32_t guard = 2u;
    for (uint32_t i = 0; i < n; ++i) {
        const uint32_t d = (i > pk) ? (i - pk) : (pk - i);
        if (d <= guard) continue;
        const float v = fabsf(r[i]);
        if (v > runnerUp) runnerUp = v;
    }
    out->confidence = (runnerUp > 0.0f) ? (best / runnerUp) : INFINITY;
    return FFTA_OK;
}
