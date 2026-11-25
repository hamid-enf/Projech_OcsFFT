/* =====================================================================
 * ffta_tone.c - single-frequency detection and high-resolution zoom.
 * See ffta_tone.h for what zooming does and does not buy you.
 * ===================================================================== */

#include "ffta_tone.h"
#include "ffta_fft.h"
#include "ffta_ifft.h"
#include "ffta_math.h"
#include <math.h>
#include <string.h>

/* ---- 1. Goertzel -------------------------------------------------- */

/* One pass of the second-order recursion. Kept separate so the
 * multi-target entry point cannot drift from the single one. */
static void goertzel_core(const float* samples, uint32_t n,
                          double k, double* outRe, double* outIm)
{
    const double w = 2.0 * (double)FFTA_PI_F * k / (double)n;
    const double cw = cos(w);
    const double sw = sin(w);
    const double coeff = 2.0 * cw;

    double s1 = 0.0, s2 = 0.0;
    for (uint32_t i = 0; i < n; ++i) {
        const double s0 = (double)samples[i] + coeff * s1 - s2;
        s2 = s1;
        s1 = s0;
    }
    /* The standard closing step. This is the whole trick: after N
     * iterations the two state variables carry the full DFT sum for
     * this k, and no other. */
    *outRe = s1 - s2 * cw;
    *outIm = s2 * sw;
}

FFTA_Status FFTA_GoertzelF32(const float* samples, uint32_t blockLength,
                             float sampleRate, float targetHz,
                             FFTA_GoertzelResult* out)
{
    if (!samples || !out) return FFTA_ERR_NULL;
    if (blockLength < 2u) return FFTA_ERR_SIZE;
    if (!(sampleRate > 0.0f)) return FFTA_ERR_BAD_CONFIG;
    if (!(targetHz > 0.0f) || targetHz >= 0.5f * sampleRate)
        return FFTA_ERR_BAD_CONFIG;

    memset(out, 0, sizeof(*out));

    /* Fractional bin index - the generalised Goertzel. The classic
     * integer-k form is the special case, and rounding to it here
     * would silently retune the filter by up to half a bin. */
    const double k = (double)targetHz * (double)blockLength /
                     (double)sampleRate;

    double re = 0.0, im = 0.0;
    goertzel_core(samples, blockLength, k, &re, &im);

    /* Same amplitude convention as the rest of the library:
     * FFTA_AMPLITUDE_PEAK, so a unit-amplitude sine reads 1.0. */
    const double scale = 2.0 / (double)blockLength;
    const double mag = sqrt(re * re + im * im) * scale;

    out->frequencyHz = targetHz;
    out->binOffset = (float)k;
    out->magnitude = (float)mag;
    out->phaseRad = (float)atan2(im, re);
    out->power = (float)(0.5 * mag * mag);
    return FFTA_OK;
}

uint32_t FFTA_GoertzelIdealLength(float sampleRate, float targetHz,
                                  uint32_t minLength, uint32_t maxLength)
{
    if (!(sampleRate > 0.0f) || !(targetHz > 0.0f)) return 0u;
    if (minLength < 2u) minLength = 2u;
    if (maxLength < minLength) return 0u;

    /* Want N such that N*f/fs is (near enough) an integer. Walk
     * upward from minLength and take the first that lands within a
     * thousandth of a bin - exact rational arithmetic is not
     * available for arbitrary float ratios. */
    for (uint32_t n = minLength; n <= maxLength; ++n) {
        const double k = (double)targetHz * (double)n / (double)sampleRate;
        const double err = fabs(k - floor(k + 0.5));
        if (err < 1.0e-3) return n;
    }
    return 0u;
}

FFTA_Status FFTA_GoertzelMultiF32(const float* samples,
                                  uint32_t blockLength, float sampleRate,
                                  const float* targetsHz, uint32_t count,
                                  FFTA_GoertzelResult* out)
{
    if (!samples || !targetsHz || !out) return FFTA_ERR_NULL;
    if (count == 0u) return FFTA_ERR_SIZE;
    for (uint32_t i = 0; i < count; ++i) {
        const FFTA_Status st = FFTA_GoertzelF32(samples, blockLength,
                                                sampleRate, targetsHz[i],
                                                &out[i]);
        if (st != FFTA_OK) return st;
    }
    return FFTA_OK;
}

/* ---- 1b. DTMF ----------------------------------------------------- */

static const float k_dtmfRows[FFTA_DTMF_ROWS] = { 697.0f, 770.0f,
                                                  852.0f, 941.0f };
static const float k_dtmfCols[FFTA_DTMF_COLS] = { 1209.0f, 1336.0f,
                                                  1477.0f, 1633.0f };
static const char k_dtmfKeys[FFTA_DTMF_ROWS][FFTA_DTMF_COLS] = {
    { '1', '2', '3', 'A' },
    { '4', '5', '6', 'B' },
    { '7', '8', '9', 'C' },
    { '*', '0', '#', 'D' }
};

FFTA_Status FFTA_DtmfDetectF32(const float* samples, uint32_t blockLength,
                               float sampleRate, float minSnrDb,
                               FFTA_DtmfResult* out)
{
    if (!samples || !out) return FFTA_ERR_NULL;
    if (blockLength < 2u) return FFTA_ERR_SIZE;
    if (!(sampleRate > 0.0f)) return FFTA_ERR_BAD_CONFIG;
    /* The highest DTMF tone is 1633 Hz, so anything under about
     * 3.3 kHz cannot represent the keypad at all. */
    if (sampleRate < 2.0f * 1633.0f) return FFTA_ERR_BAD_CONFIG;

    memset(out, 0, sizeof(*out));

    FFTA_GoertzelResult r[FFTA_DTMF_ROWS], c[FFTA_DTMF_COLS];
    FFTA_Status st = FFTA_GoertzelMultiF32(samples, blockLength,
                                           sampleRate, k_dtmfRows,
                                           FFTA_DTMF_ROWS, r);
    if (st != FFTA_OK) return st;
    st = FFTA_GoertzelMultiF32(samples, blockLength, sampleRate,
                               k_dtmfCols, FFTA_DTMF_COLS, c);
    if (st != FFTA_OK) return st;

    uint32_t ri = 0u, ci = 0u;
    for (uint32_t i = 0; i < FFTA_DTMF_ROWS; ++i) {
        out->rowPower[i] = r[i].power;
        if (r[i].power > r[ri].power) ri = i;
    }
    for (uint32_t i = 0; i < FFTA_DTMF_COLS; ++i) {
        out->colPower[i] = c[i].power;
        if (c[i].power > c[ci].power) ci = i;
    }

    out->rowHz = k_dtmfRows[ri];
    out->colHz = k_dtmfCols[ci];
    out->rowMagnitude = r[ri].magnitude;
    out->colMagnitude = c[ci].magnitude;

    const double pr = (double)r[ri].power;
    const double pc = (double)c[ci].power;
    if (!(pr > 0.0) || !(pc > 0.0)) return FFTA_OK;   /* silence */

    /* Twist: the level difference between the column and row tones.
     * Networks allow more reverse than forward twist because the
     * high group attenuates more over a line. */
    out->twistDb = (float)(10.0 * log10(pc / pr));

    /* The pair against everything else in the keypad. A voice can
     * make two strong tones; what it cannot easily do is make two
     * strong tones and nothing else. */
    double others = 0.0;
    for (uint32_t i = 0; i < FFTA_DTMF_ROWS; ++i)
        if (i != ri) others += (double)r[i].power;
    for (uint32_t i = 0; i < FFTA_DTMF_COLS; ++i)
        if (i != ci) others += (double)c[i].power;

    const double pair = pr + pc;
    out->signalToNoiseDb = (others > 0.0)
        ? (float)(10.0 * log10(pair / others))
        : 200.0f;

    const bool twistOk = (out->twistDb <= 4.0f) &&
                         (out->twistDb >= -8.0f);
    const bool snrOk = (out->signalToNoiseDb >= minSnrDb);

    if (twistOk && snrOk) {
        out->detected = true;
        out->digit = k_dtmfKeys[ri][ci];
    }
    return FFTA_OK;
}

/* ---- 2. chirp-z zoom ---------------------------------------------- */

/* Smallest power of two >= v, or 0 on overflow. */
static uint32_t next_pow2(uint32_t v)
{
    if (v == 0u) return 1u;
    uint32_t p = 1u;
    while (p < v) {
        if (p > (0x80000000u >> 1)) return 0u;
        p <<= 1;
    }
    return p;
}

uint32_t FFTA_ZoomWorkComplex(uint32_t length, uint32_t points)
{
    if (length < 2u || points < 2u) return 0u;
    const uint64_t need = (uint64_t)length + (uint64_t)points - 1u;
    if (need > 0x20000000ull) return 0u;
    const uint32_t m = next_pow2((uint32_t)need);
    if (m == 0u) return 0u;
    if (m > 0x15555555u) return 0u;          /* 3*m would overflow */
    return 3u * m;
}

FFTA_Status FFTA_ZoomSpectrumF32(const float* samples, uint32_t length,
                                 float sampleRate,
                                 float startHz, float stopHz,
                                 uint32_t points,
                                 FFTA_Complex32* work,
                                 FFTA_Complex32* out,
                                 FFTA_ZoomResult* summary)
{
    if (!samples || !work || !summary) return FFTA_ERR_NULL;
    if (length < 2u || points < 2u) return FFTA_ERR_SIZE;
    if (!(sampleRate > 0.0f)) return FFTA_ERR_BAD_CONFIG;
    if (!(stopHz > startHz)) return FFTA_ERR_BAD_CONFIG;
    if (startHz < 0.0f || stopHz > 0.5f * sampleRate)
        return FFTA_ERR_BAD_CONFIG;

    const uint32_t needed = FFTA_ZoomWorkComplex(length, points);
    if (needed == 0u) return FFTA_ERR_SIZE;
    const uint32_t m = needed / 3u;

    memset(summary, 0, sizeof(*summary));
    summary->startHz = startHz;
    summary->stopHz = stopHz;
    summary->points = points;

    const double binHz = (double)sampleRate / (double)length;
    const double spacing = ((double)stopHz - (double)startHz) /
                           (double)(points - 1u);
    summary->spacingHz = (float)spacing;
    /* The honest limit. A rectangular window over `length` samples
     * cannot resolve two tones closer than about one fs/N regardless
     * of how finely the band is sampled. Reporting both numbers is
     * the only way to stop a 100x zoom being read as 100x the
     * resolving power. */
    summary->trueResolutionHz = (float)binHz;
    summary->zoomFactor = (spacing > 0.0) ? (float)(binHz / spacing) : 0.0f;
    summary->oversampled = (spacing < binHz);

    /* Bluestein: X[k] = sum_n x[n] W^(nk) with W = exp(-j*2*pi*df/fs),
     * rewritten with nk = (n^2 + k^2 - (k-n)^2)/2 so the sum becomes
     * a convolution of two chirps, done with FFTs. */
    const double w0 = 2.0 * (double)FFTA_PI_F * (double)startHz /
                      (double)sampleRate;
    const double dw = 2.0 * (double)FFTA_PI_F * spacing /
                      (double)sampleRate;

    FFTA_Complex32* fa = work;             /* signal * chirp      */
    FFTA_Complex32* fb = work + m;         /* chirp filter        */
    FFTA_Complex32* ch = work + 2u * m;    /* saved chirp, for the
                                            * closing multiply   */

    for (uint32_t i = 0; i < m; ++i) {
        fa[i].re = 0.0f; fa[i].im = 0.0f;
        fb[i].re = 0.0f; fb[i].im = 0.0f;
    }

    /* Pre-multiply by exp(-j*(w0*n + dw*n^2/2)). The n^2 term is
     * reduced modulo 2*pi as it is built, because for n in the
     * thousands a raw n^2*dw/2 loses most of its significant digits
     * before the cosine ever sees it. */
    for (uint32_t n = 0; n < length; ++n) {
        const double nn = (double)n;
        double ang = -(w0 * nn + 0.5 * dw * nn * nn);
        ang = fmod(ang, 2.0 * (double)FFTA_PI_F);
        const double cr = cos(ang), ci = sin(ang);
        const double s = (double)samples[n];
        fa[n].re = (float)(s * cr);
        fa[n].im = (float)(s * ci);
    }

    /* The chirp filter exp(+j*dw*i^2/2), laid out so that the
     * circular convolution produces the right lags: indices
     * 0..points-1 forward and the last length-1 entries mirrored. */
    for (uint32_t i = 0; i < points; ++i) {
        const double ii = (double)i;
        double ang = 0.5 * dw * ii * ii;
        ang = fmod(ang, 2.0 * (double)FFTA_PI_F);
        fb[i].re = (float)cos(ang);
        fb[i].im = (float)sin(ang);
        ch[i].re = fb[i].re;
        ch[i].im = fb[i].im;
    }
    for (uint32_t i = 1; i < length; ++i) {
        const double ii = (double)i;
        double ang = 0.5 * dw * ii * ii;
        ang = fmod(ang, 2.0 * (double)FFTA_PI_F);
        fb[m - i].re = (float)cos(ang);
        fb[m - i].im = (float)sin(ang);
    }

    FFTA_Status st = FFTA_FftComplexF32(fa, m);
    if (st != FFTA_OK) return st;
    st = FFTA_FftComplexF32(fb, m);
    if (st != FFTA_OK) return st;

    for (uint32_t i = 0; i < m; ++i) {
        const float ar = fa[i].re, ai = fa[i].im;
        const float br = fb[i].re, bi = fb[i].im;
        fa[i].re = ar * br - ai * bi;
        fa[i].im = ar * bi + ai * br;
    }

    st = FFTA_InverseComplexF32(fa, m);
    if (st != FFTA_OK) return st;

    /* Closing multiply by the same chirp, and the library's peak
     * amplitude convention. */
    const double scale = 2.0 / (double)length;
    float bestMag = -1.0f;
    uint32_t bestIdx = 0u;

    for (uint32_t k = 0; k < points; ++k) {
        const double ar = (double)fa[k].re, ai = (double)fa[k].im;
        const double br = (double)ch[k].re, bi = (double)ch[k].im;
        const double re = (ar * br - ai * bi) * scale;
        const double im = (ar * bi + ai * br) * scale;
        if (out) { out[k].re = (float)re; out[k].im = (float)im; }
        const float mag = (float)sqrt(re * re + im * im);
        if (mag > bestMag) { bestMag = mag; bestIdx = k; }
    }

    summary->peakIndex = bestIdx;
    summary->peakMagnitude = bestMag;
    summary->peakHz = (float)((double)startHz + (double)bestIdx * spacing);
    return FFTA_OK;
}
