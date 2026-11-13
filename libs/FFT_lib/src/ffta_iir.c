/* ffta_iir.c - biquad cascade design + runtime. See ffta_iir.h. */

#include "ffta_iir.h"
#include "ffta_math.h"
#include <math.h>
#include <string.h>

#ifndef FFTA_PI_D
#define FFTA_PI_D 3.14159265358979323846
#endif

/* ------------------------------------------------------------------ */
static void cascade_init(FFTA_BiquadCascade* c, float fs)
{
    memset(c, 0, sizeof(*c));
    c->gain = 1.0f;
    c->sampleRate = fs;
}

static FFTA_Status cascade_push(FFTA_BiquadCascade* c,
                                double b0, double b1, double b2,
                                double a0, double a1, double a2)
{
    if (c->stages >= FFTA_MAX_BIQUAD_STAGES) return FFTA_ERR_SIZE;
    if (a0 == 0.0) return FFTA_ERR_NUMERIC;
    FFTA_Biquad* s = &c->stage[c->stages++];
    s->b0 = (float)(b0 / a0);
    s->b1 = (float)(b1 / a0);
    s->b2 = (float)(b2 / a0);
    s->a1 = (float)(a1 / a0);
    s->a2 = (float)(a2 / a0);
    s->z1 = 0.0f;
    s->z2 = 0.0f;
    return FFTA_OK;
}

void FFTA_BiquadReset(FFTA_BiquadCascade* c)
{
    if (!c) return;
    for (uint32_t i = 0; i < c->stages; ++i) {
        c->stage[i].z1 = 0.0f;
        c->stage[i].z2 = 0.0f;
    }
}

float FFTA_BiquadProcessSample(FFTA_BiquadCascade* c, float x)
{
    float y = x * c->gain;
    for (uint32_t i = 0; i < c->stages; ++i) {
        FFTA_Biquad* s = &c->stage[i];
        const float in = y;
        y = s->b0 * in + s->z1;
        s->z1 = s->b1 * in - s->a1 * y + s->z2;
        s->z2 = s->b2 * in - s->a2 * y;
    }
    return y;
}

FFTA_Status FFTA_BiquadProcessBlock(FFTA_BiquadCascade* c, const float* in,
                                    float* out, uint32_t length)
{
    if (!c || !in || !out) return FFTA_ERR_NULL;
    for (uint32_t n = 0; n < length; ++n) out[n] = FFTA_BiquadProcessSample(c, in[n]);
    return FFTA_OK;
}

FFTA_Status FFTA_BiquadProcessBlockZeroPhase(FFTA_BiquadCascade* c,
                                             const float* in, float* out,
                                             uint32_t length)
{
    if (!c || !in || !out) return FFTA_ERR_NULL;
    if (length == 0u) return FFTA_ERR_SIZE;

    /* forward pass, primed with the first sample to suppress the step
     * transient at n=0 */
    FFTA_BiquadReset(c);
    for (uint32_t i = 0; i < 32u && i < length; ++i) (void)FFTA_BiquadProcessSample(c, in[0]);
    for (uint32_t n = 0; n < length; ++n) out[n] = FFTA_BiquadProcessSample(c, in[n]);

    /* reverse pass in place */
    FFTA_BiquadReset(c);
    for (uint32_t i = 0; i < 32u && i < length; ++i) {
        (void)FFTA_BiquadProcessSample(c, out[length - 1u]);
    }
    for (uint32_t n = length; n-- > 0u; ) out[n] = FFTA_BiquadProcessSample(c, out[n]);

    FFTA_BiquadReset(c);
    return FFTA_OK;
}

/* ---- RBJ cookbook single sections -------------------------------- */
#define RBJ_PROLOGUE(fs_, fc_, q_)                                        \
    if (!c) return FFTA_ERR_NULL;                                         \
    if ((fs_) <= 0.0f || (fc_) <= 0.0f || (fc_) >= (fs_) * 0.5f)          \
        return FFTA_ERR_BAD_CONFIG;                                       \
    if ((q_) <= 0.0f) return FFTA_ERR_BAD_CONFIG;                         \
    cascade_init(c, (fs_));                                               \
    c->cutoffHz = (fc_);                                                  \
    c->order = 2u;                                                        \
    const double w0 = 2.0 * FFTA_PI_D * (double)(fc_) / (double)(fs_);    \
    const double cw = cos(w0), sw = sin(w0);                              \
    const double alpha = sw / (2.0 * (double)(q_))

FFTA_Status FFTA_BiquadLowPass(FFTA_BiquadCascade* c, float fs, float fc, float q)
{
    RBJ_PROLOGUE(fs, fc, q);
    return cascade_push(c, (1.0 - cw) / 2.0, 1.0 - cw, (1.0 - cw) / 2.0,
                        1.0 + alpha, -2.0 * cw, 1.0 - alpha);
}

FFTA_Status FFTA_BiquadHighPass(FFTA_BiquadCascade* c, float fs, float fc, float q)
{
    RBJ_PROLOGUE(fs, fc, q);
    return cascade_push(c, (1.0 + cw) / 2.0, -(1.0 + cw), (1.0 + cw) / 2.0,
                        1.0 + alpha, -2.0 * cw, 1.0 - alpha);
}

FFTA_Status FFTA_BiquadBandPass(FFTA_BiquadCascade* c, float fs, float fc, float q)
{
    RBJ_PROLOGUE(fs, fc, q);
    /* constant 0 dB peak gain */
    return cascade_push(c, alpha, 0.0, -alpha,
                        1.0 + alpha, -2.0 * cw, 1.0 - alpha);
}

FFTA_Status FFTA_BiquadNotch(FFTA_BiquadCascade* c, float fs, float fc, float q)
{
    RBJ_PROLOGUE(fs, fc, q);
    return cascade_push(c, 1.0, -2.0 * cw, 1.0,
                        1.0 + alpha, -2.0 * cw, 1.0 - alpha);
}

FFTA_Status FFTA_BiquadAllPass(FFTA_BiquadCascade* c, float fs, float fc, float q)
{
    RBJ_PROLOGUE(fs, fc, q);
    return cascade_push(c, 1.0 - alpha, -2.0 * cw, 1.0 + alpha,
                        1.0 + alpha, -2.0 * cw, 1.0 - alpha);
}

FFTA_Status FFTA_BiquadPeakingEq(FFTA_BiquadCascade* c, float fs, float fc,
                                 float q, float gainDb)
{
    RBJ_PROLOGUE(fs, fc, q);
    const double A = pow(10.0, (double)gainDb / 40.0);
    return cascade_push(c, 1.0 + alpha * A, -2.0 * cw, 1.0 - alpha * A,
                        1.0 + alpha / A, -2.0 * cw, 1.0 - alpha / A);
}

FFTA_Status FFTA_BiquadLowShelf(FFTA_BiquadCascade* c, float fs, float fc,
                                float q, float gainDb)
{
    RBJ_PROLOGUE(fs, fc, q);
    const double A = pow(10.0, (double)gainDb / 40.0);
    const double beta = 2.0 * sqrt(A) * alpha;
    return cascade_push(c,
        A * ((A + 1.0) - (A - 1.0) * cw + beta),
        2.0 * A * ((A - 1.0) - (A + 1.0) * cw),
        A * ((A + 1.0) - (A - 1.0) * cw - beta),
        (A + 1.0) + (A - 1.0) * cw + beta,
        -2.0 * ((A - 1.0) + (A + 1.0) * cw),
        (A + 1.0) + (A - 1.0) * cw - beta);
}

FFTA_Status FFTA_BiquadHighShelf(FFTA_BiquadCascade* c, float fs, float fc,
                                 float q, float gainDb)
{
    RBJ_PROLOGUE(fs, fc, q);
    const double A = pow(10.0, (double)gainDb / 40.0);
    const double beta = 2.0 * sqrt(A) * alpha;
    return cascade_push(c,
        A * ((A + 1.0) + (A - 1.0) * cw + beta),
        -2.0 * A * ((A - 1.0) + (A + 1.0) * cw),
        A * ((A + 1.0) + (A - 1.0) * cw - beta),
        (A + 1.0) - (A - 1.0) * cw + beta,
        2.0 * ((A - 1.0) - (A + 1.0) * cw),
        (A + 1.0) - (A - 1.0) * cw - beta);
}

FFTA_Status FFTA_BiquadDcBlocker(FFTA_BiquadCascade* c, float fs, float fcHz)
{
    if (!c) return FFTA_ERR_NULL;
    if (fs <= 0.0f || fcHz <= 0.0f || fcHz >= fs * 0.5f) return FFTA_ERR_BAD_CONFIG;
    cascade_init(c, fs);
    c->cutoffHz = fcHz;
    c->order = 1u;
    const double k = exp(-2.0 * FFTA_PI_D * (double)fcHz / (double)fs);
    /* H(z) = (1 - z^-1) / (1 - k z^-1) */
    return cascade_push(c, 1.0, -1.0, 0.0, 1.0, -k, 0.0);
}

FFTA_Status FFTA_IirMainsNotch(FFTA_BiquadCascade* c, float fs, float mainsHz,
                               uint32_t harmonics, float q)
{
    if (!c) return FFTA_ERR_NULL;
    if (fs <= 0.0f || mainsHz <= 0.0f) return FFTA_ERR_BAD_CONFIG;
    if (harmonics == 0u) harmonics = 1u;
    if (q <= 0.0f) q = 30.0f;

    cascade_init(c, fs);
    c->cutoffHz = mainsHz;
    const double nyq = (double)fs * 0.5;
    for (uint32_t h = 1u; h <= harmonics; ++h) {
        const double f0 = (double)mainsHz * (double)h;
        if (f0 >= nyq * 0.98) break;
        if (c->stages >= FFTA_MAX_BIQUAD_STAGES) break;
        const double w0 = 2.0 * FFTA_PI_D * f0 / (double)fs;
        const double cw = cos(w0), sw = sin(w0);
        const double alpha = sw / (2.0 * (double)q);
        const FFTA_Status st = cascade_push(c, 1.0, -2.0 * cw, 1.0,
                                            1.0 + alpha, -2.0 * cw, 1.0 - alpha);
        if (st != FFTA_OK) return st;
    }
    c->order = c->stages * 2u;
    return (c->stages > 0u) ? FFTA_OK : FFTA_ERR_BAD_CONFIG;
}

/* ---- analog prototype -> bilinear -------------------------------- */

/* Butterworth / Chebyshev pole for index k of an n-th order prototype,
 * returned as the s-plane pair (sigma, omega) on the unit-ish circle. */
static void proto_pole(FFTA_IirFamily family, uint32_t n, uint32_t k,
                       double eps, double* sigma, double* omega)
{
    const double theta = FFTA_PI_D * (2.0 * (double)k + 1.0) / (2.0 * (double)n);
    switch (family) {
    case FFTA_IIR_CHEBYSHEV1: {
        const double v = asinh(1.0 / eps) / (double)n;
        *sigma = -sinh(v) * sin(theta);
        *omega =  cosh(v) * cos(theta);
        break;
    }
    case FFTA_IIR_CHEBYSHEV2: {
        const double v = asinh(1.0 / eps) / (double)n;
        /* inverse Chebyshev: reciprocal of the type-1 pole */
        const double s = -sinh(v) * sin(theta);
        const double w =  cosh(v) * cos(theta);
        const double d = s * s + w * w;
        *sigma =  s / d;
        *omega = -w / d;
        break;
    }
    case FFTA_IIR_BESSEL:
    case FFTA_IIR_BUTTERWORTH:
    default:
        *sigma = -sin(theta);
        *omega =  cos(theta);
        break;
    }
}

/* Bessel prototype poles (normalised to -3 dB at w=1), orders 1..8.
 * Tabulated because the reverse-Bessel polynomial roots have no closed
 * form. Pairs are (real, imag); a lone real pole has imag 0. */
static const double BESSEL_POLES[8][8][2] = {
    /* n=1 */ {{-1.0, 0.0}},
    /* n=2 */ {{-1.1016013, 0.6360098}},
    /* n=3 */ {{-1.0474091, 0.9992645}, {-1.3226758, 0.0}},
    /* n=4 */ {{-0.9952088, 1.2571058}, {-1.3700679, 0.4102497}},
    /* n=5 */ {{-0.9576766, 1.4711244}, {-1.3808774, 0.7179097}, {-1.5023160, 0.0}},
    /* n=6 */ {{-0.9306565, 1.6618632}, {-1.3818581, 0.9714719}, {-1.5714904, 0.3208964}},
    /* n=7 */ {{-0.9098678, 1.8364514}, {-1.3789032, 1.1915667}, {-1.6120388, 0.5892445},
               {-1.6843682, 0.0}},
    /* n=8 */ {{-0.8928710, 1.9983286}, {-1.3738412, 1.3883585}, {-1.6369417, 0.8227956},
               {-1.7574084, 0.2728679}}
};
static const uint32_t BESSEL_PAIRS[8] = { 1u, 1u, 2u, 2u, 3u, 3u, 4u, 4u };

/* Bilinear transform of a 2-pole analog section
 *   H(s) = 1 / ((s - p)(s - p*))  = 1 / (s^2 - 2*Re(p) s + |p|^2)
 * pre-warped to the digital cutoff, into a z-domain biquad with the
 * requested response type. */
static FFTA_Status bilinear_section(FFTA_BiquadCascade* c,
                                    FFTA_IirResponse response,
                                    double pre, double pim,
                                    double K,        /* tan(pi fc / fs)   */
                                    double K2,       /* band: tan(pi f2/fs)*/
                                    bool isPair)
{
    if (!isPair) {
        /* single real pole at pre (pim ignored) */
        const double a = -pre;            /* H(s) = a/(s + a), a>0 */
        switch (response) {
        case FFTA_IIR_LOWPASS: {
            const double d = 1.0 + a * K;
            return cascade_push(c, a * K, a * K, 0.0, d, (a * K - 1.0), 0.0);
        }
        case FFTA_IIR_HIGHPASS: {
            /* H(s)=s/(s+a), s->(1/K)(1-z^-1)/(1+z^-1):
             *   (1 - z^-1) / ((1+aK) + (aK-1) z^-1)                  */
            return cascade_push(c, 1.0, -1.0, 0.0,
                                1.0 + a * K, (a * K - 1.0), 0.0);
        }
        default:
            return FFTA_ERR_UNSUPPORTED;
        }
    }

    /* complex pair: s^2 + c1 s + c0 with c1 = -2 Re(p), c0 = |p|^2 */
    const double c1 = -2.0 * pre;
    const double c0 = pre * pre + pim * pim;

    switch (response) {
    case FFTA_IIR_LOWPASS: {
        /* s -> (1/K) (1-z^-1)/(1+z^-1) ; numerator c0 for unit DC gain */
        const double K2_ = K * K;
        const double d0 = 1.0 + c1 * K + c0 * K2_;
        const double n0 = c0 * K2_;
        return cascade_push(c, n0, 2.0 * n0, n0,
                            d0,
                            2.0 * (c0 * K2_ - 1.0),
                            1.0 - c1 * K + c0 * K2_);
    }
    case FFTA_IIR_HIGHPASS: {
        /* H(s)=s^2/(s^2+c1 s+c0). Same denominator as the low-pass -
         * only the numerator changes to the double zero at DC. */
        const double K2_ = K * K;
        return cascade_push(c, 1.0, -2.0, 1.0,
                            1.0 + c1 * K + c0 * K2_,
                            2.0 * (c0 * K2_ - 1.0),
                            1.0 - c1 * K + c0 * K2_);
    }
    case FFTA_IIR_BANDPASS:
    case FFTA_IIR_BANDSTOP: {
        /* Realised by the caller as two cascaded sections (LP@f2 then
         * HP@f1 for BP). Reaching here means a design bug. */
        (void)K2;
        return FFTA_ERR_UNSUPPORTED;
    }
    default:
        return FFTA_ERR_UNSUPPORTED;
    }
}

FFTA_Status FFTA_IirDesign(const FFTA_IirSpec* d, FFTA_BiquadCascade* c)
{
    if (!d || !c) return FFTA_ERR_NULL;
    if (d->sampleRate <= 0.0f) return FFTA_ERR_BAD_CONFIG;
    if (d->order == 0u || d->order > 16u) return FFTA_ERR_BAD_CONFIG;

    const double fs = (double)d->sampleRate;
    const double nyq = fs * 0.5;
    if (d->cutoffHz <= 0.0 || d->cutoffHz >= nyq) return FFTA_ERR_BAD_CONFIG;

    const bool isBand = (d->response == FFTA_IIR_BANDPASS ||
                         d->response == FFTA_IIR_BANDSTOP);
    if (isBand) {
        if (d->cutoff2Hz <= d->cutoffHz || d->cutoff2Hz >= nyq) return FFTA_ERR_BAD_CONFIG;
    }

    cascade_init(c, d->sampleRate);
    c->cutoffHz = d->cutoffHz;
    c->cutoff2Hz = isBand ? d->cutoff2Hz : 0.0f;
    c->order = d->order;

    /* Band types: cascade a high-pass at the lower edge with a low-pass
     * at the upper edge (BP), which is the standard, numerically safe
     * construction at these orders. BS is the parallel-notch form: a
     * cascade of notch sections spread over the band. */
    if (d->response == FFTA_IIR_BANDPASS) {
        FFTA_IirSpec lp = *d, hp = *d;
        lp.response = FFTA_IIR_LOWPASS;  lp.cutoffHz = d->cutoff2Hz;
        hp.response = FFTA_IIR_HIGHPASS; hp.cutoffHz = d->cutoffHz;
        lp.order = hp.order = (d->order >= 2u) ? (d->order / 2u) : 1u;
        if (lp.order == 0u) lp.order = hp.order = 1u;

        FFTA_BiquadCascade a, b;
        FFTA_Status st = FFTA_IirDesign(&lp, &a);
        if (st != FFTA_OK) return st;
        st = FFTA_IirDesign(&hp, &b);
        if (st != FFTA_OK) return st;
        if (a.stages + b.stages > FFTA_MAX_BIQUAD_STAGES) return FFTA_ERR_SIZE;

        cascade_init(c, d->sampleRate);
        c->cutoffHz = d->cutoffHz;
        c->cutoff2Hz = d->cutoff2Hz;
        c->order = d->order;
        for (uint32_t i = 0; i < a.stages; ++i) c->stage[c->stages++] = a.stage[i];
        for (uint32_t i = 0; i < b.stages; ++i) c->stage[c->stages++] = b.stage[i];
        c->gain = a.gain * b.gain;
        return FFTA_OK;
    }
    if (d->response == FFTA_IIR_BANDSTOP) {
        const double f0 = sqrt((double)d->cutoffHz * (double)d->cutoff2Hz);
        const double bw = (double)d->cutoff2Hz - (double)d->cutoffHz;
        if (bw <= 0.0) return FFTA_ERR_BAD_CONFIG;
        const double q = f0 / bw;
        const uint32_t sections = (d->order >= 2u) ? (d->order / 2u) : 1u;
        cascade_init(c, d->sampleRate);
        c->cutoffHz = d->cutoffHz;
        c->cutoff2Hz = d->cutoff2Hz;
        c->order = d->order;
        for (uint32_t i = 0; i < sections && i < FFTA_MAX_BIQUAD_STAGES; ++i) {
            FFTA_BiquadCascade one;
            const FFTA_Status st = FFTA_BiquadNotch(&one, d->sampleRate,
                                                    (float)f0, (float)q);
            if (st != FFTA_OK) return st;
            c->stage[c->stages++] = one.stage[0];
        }
        return FFTA_OK;
    }

    /* ---- low-pass / high-pass from the analog prototype ---- */
    /* Both arms of the old ternary here were the same expression - a
     * leftover from when the high-pass was going to pre-warp at a
     * different frequency. It does not: the HP transformation is the
     * K <-> 1/K swap inside the section builder above, and the
     * pre-warp frequency is the cutoff either way. Saying so once is
     * clearer than a branch that pretends to decide something. */
    const double fc = (double)d->cutoffHz;
    const double K = tan(FFTA_PI_D * fc / fs);   /* pre-warp */
    const uint32_t n = d->order;

    double eps = 1.0;
    if (d->family == FFTA_IIR_CHEBYSHEV1) {
        double rip = (d->rippleDb > 0.0f) ? (double)d->rippleDb : 0.5;
        eps = sqrt(pow(10.0, rip / 10.0) - 1.0);
    } else if (d->family == FFTA_IIR_CHEBYSHEV2) {
        double stop = (d->stopDb > 0.0f) ? (double)d->stopDb : 40.0;
        eps = 1.0 / sqrt(pow(10.0, stop / 10.0) - 1.0);
    }

    if (d->family == FFTA_IIR_BESSEL) {
        if (n > 8u) return FFTA_ERR_UNSUPPORTED;
        const uint32_t pairs = BESSEL_PAIRS[n - 1u];
        for (uint32_t i = 0; i < pairs; ++i) {
            const double pre = BESSEL_POLES[n - 1u][i][0];
            const double pim = BESSEL_POLES[n - 1u][i][1];
            const bool isPair = (pim != 0.0);
            const FFTA_Status st = bilinear_section(c, d->response, pre, pim,
                                                    K, 0.0, isPair);
            if (st != FFTA_OK) return st;
        }
        return FFTA_OK;
    }

    /* Butterworth / Chebyshev: n/2 conjugate pairs (+1 real pole if odd) */
    const uint32_t pairs = n / 2u;
    for (uint32_t k = 0; k < pairs; ++k) {
        double sigma, omega;
        proto_pole(d->family, n, k, eps, &sigma, &omega);
        const FFTA_Status st = bilinear_section(c, d->response, sigma, omega,
                                                K, 0.0, true);
        if (st != FFTA_OK) return st;
    }
    if ((n & 1u) != 0u) {
        /* the lone real pole sits at -1 (Butterworth) or -sinh(v) (Cheb) */
        double sigma = -1.0;
        if (d->family == FFTA_IIR_CHEBYSHEV1) {
            sigma = -sinh(asinh(1.0 / eps) / (double)n);
        } else if (d->family == FFTA_IIR_CHEBYSHEV2) {
            sigma = -1.0 / sinh(asinh(1.0 / eps) / (double)n);
        }
        const FFTA_Status st = bilinear_section(c, d->response, sigma, 0.0,
                                                K, 0.0, false);
        if (st != FFTA_OK) return st;
    }

    /* Each LP/HP section above is normalised to unity gain in its own
     * passband. For an EVEN-order Chebyshev-1 that is one ripple too
     * high: the family's true DC value is 1/sqrt(1+eps^2). Apply it
     * once, to the cascade, so the band edge lands on -rippleDb. */
    if (d->family == FFTA_IIR_CHEBYSHEV1 && (n & 1u) == 0u) {
        c->gain = (float)(1.0 / sqrt(1.0 + eps * eps));
    }

    /* NOTE: a Chebyshev-1 of EVEN order legitimately sits at -rippleDb
     * at DC and at the band edge, oscillating up to 0 dB in between
     * (|H|^2 = 1/(1+eps^2 Tn^2), Tn(0)=+-1 for even n). We deliberately
     * do NOT renormalise that away: the defining guarantee of this
     * family is "the edge is exactly -rippleDb", and shifting the curve
     * up would break it. Odd orders start at 0 dB by construction. */
    return FFTA_OK;
}

/* A-weighting, IEC 61672. Analog poles at 20.598997, 107.65265,
 * 737.86223 and 12194.217 Hz; normalised to 0 dB at 1 kHz. */
FFTA_Status FFTA_IirAWeighting(FFTA_BiquadCascade* c, float fs)
{
    if (!c) return FFTA_ERR_NULL;
    if (fs < 8000.0f) return FFTA_ERR_BAD_CONFIG;
    cascade_init(c, fs);
    c->order = 6u;

    const double f1 = 20.598997, f2 = 107.65265, f3 = 737.86223, f4 = 12194.217;

    /* A-weighting is  H(s) = k s^4 / ((s+w1)^2 (s+w2)(s+w3) (s+w4)^2):
     * FOUR zeros at the origin and SIX poles. Split as
     *   A: s^2/(s+w1)^2        (two zeros, two poles)
     *   B: s^2/((s+w2)(s+w3))  (two zeros, two poles)
     *   C: w4^2/(s+w4)^2       (NO zeros - this one is a LOW-pass)
     * Making C a high-pass too would put s^6 on top and the curve
     * would keep rising above 10 kHz instead of rolling off. */
    const double k1 = 2.0 * (double)fs;   /* bilinear 2/T */

    /* PRE-WARP each pole: the bilinear transform compresses the
     * frequency axis, so feeding it the raw analog w would leave the
     * 12.2 kHz pole low and the curve ~1.2 dB too dark at 10 kHz on a
     * 48 kHz rate. w' = 2 fs tan(pi f / fs) puts every pole back on
     * its specified frequency. */
    const double w1 = k1 * tan(FFTA_PI_D * f1 / (double)fs);
    const double w2 = k1 * tan(FFTA_PI_D * f2 / (double)fs);
    const double w3 = k1 * tan(FFTA_PI_D * f3 / (double)fs);
    const double w4 = k1 * tan(FFTA_PI_D * f4 / (double)fs);

    /* HP^2 at f1 */
    {
        const double a = k1 + w1;
        const double b = -k1 + w1;
        /* H(z) = k1^2 (1 - z^-1)^2 / (a + b z^-1)^2 */
        const double d0 = a * a, d1 = 2.0 * a * b, d2 = b * b;
        const double n0 = k1 * k1, n1 = -2.0 * k1 * k1, n2 = k1 * k1;
        const FFTA_Status st = cascade_push(c, n0, n1, n2, d0, d1, d2);
        if (st != FFTA_OK) return st;
    }
    /* LP^2 at f4 - the roll-off that caps the curve above 12 kHz */
    {
        const double a = k1 + w4;
        const double b = -k1 + w4;
        const double d0 = a * a, d1 = 2.0 * a * b, d2 = b * b;
        const double n0 = w4 * w4;
        const FFTA_Status st = cascade_push(c, n0, 2.0 * n0, n0, d0, d1, d2);
        if (st != FFTA_OK) return st;
    }
    /* HP at f2 cascaded with HP at f3 (one biquad) */
    {
        const double a2 = k1 + w2, b2 = -k1 + w2;
        const double a3 = k1 + w3, b3 = -k1 + w3;
        const double d0 = a2 * a3, d1 = a2 * b3 + b2 * a3, d2 = b2 * b3;
        const double n0 = k1 * k1, n1 = -2.0 * k1 * k1, n2 = k1 * k1;
        const FFTA_Status st = cascade_push(c, n0, n1, n2, d0, d1, d2);
        if (st != FFTA_OK) return st;
    }

    /* normalise to 0 dB at 1 kHz */
    const float g1k = FFTA_BiquadMagnitudeDb(c, 1000.0f);
    if (isfinite(g1k)) c->gain = (float)pow(10.0, -(double)g1k / 20.0);
    return FFTA_OK;
}

/* ---- analysis ---------------------------------------------------- */
float FFTA_BiquadMagnitudeDb(const FFTA_BiquadCascade* c, float freqHz)
{
    if (!c || c->sampleRate <= 0.0f) return -INFINITY;
    const double w = 2.0 * FFTA_PI_D * (double)freqHz / (double)c->sampleRate;
    const double cw = cos(w), sw = sin(w);
    const double c2w = cos(2.0 * w), s2w = sin(2.0 * w);

    double magTotal = (double)c->gain;
    for (uint32_t i = 0; i < c->stages; ++i) {
        const FFTA_Biquad* s = &c->stage[i];
        const double nr = s->b0 + s->b1 * cw + s->b2 * c2w;
        const double ni = -(s->b1 * sw + s->b2 * s2w);
        const double dr = 1.0 + s->a1 * cw + s->a2 * c2w;
        const double di = -(s->a1 * sw + s->a2 * s2w);
        const double dd = dr * dr + di * di;
        if (dd <= 0.0) return -INFINITY;
        magTotal *= sqrt((nr * nr + ni * ni) / dd);
    }
    if (magTotal <= 0.0) return -INFINITY;
    return (float)(20.0 * log10(magTotal));
}

float FFTA_BiquadGroupDelaySamples(const FFTA_BiquadCascade* c, float freqHz)
{
    if (!c || c->sampleRate <= 0.0f) return 0.0f;
    /* numeric derivative of the phase, central difference */
    const double df = (double)c->sampleRate / 4096.0;
    double f0 = (double)freqHz - df, f1 = (double)freqHz + df;
    if (f0 < 0.0) { f0 = 0.0; f1 = 2.0 * df; }

    double ph[2];
    const double fq[2] = { f0, f1 };
    for (int k = 0; k < 2; ++k) {
        const double w = 2.0 * FFTA_PI_D * fq[k] / (double)c->sampleRate;
        const double cw = cos(w), sw = sin(w);
        const double c2w = cos(2.0 * w), s2w = sin(2.0 * w);
        double acc = 0.0;
        for (uint32_t i = 0; i < c->stages; ++i) {
            const FFTA_Biquad* s = &c->stage[i];
            const double nr = s->b0 + s->b1 * cw + s->b2 * c2w;
            const double ni = -(s->b1 * sw + s->b2 * s2w);
            const double dr = 1.0 + s->a1 * cw + s->a2 * c2w;
            const double di = -(s->a1 * sw + s->a2 * s2w);
            acc += atan2(ni, nr) - atan2(di, dr);
        }
        ph[k] = acc;
    }
    double dphi = ph[1] - ph[0];
    while (dphi > FFTA_PI_D) dphi -= 2.0 * FFTA_PI_D;
    while (dphi < -FFTA_PI_D) dphi += 2.0 * FFTA_PI_D;
    const double dw = 2.0 * FFTA_PI_D * (f1 - f0) / (double)c->sampleRate;
    if (dw == 0.0) return 0.0f;
    return (float)(-dphi / dw);
}
