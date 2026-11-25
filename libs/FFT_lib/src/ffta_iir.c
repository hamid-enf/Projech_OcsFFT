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
    float y;
    uint32_t i;

    /* A NULL probe over all 256 public functions found exactly one
     * crash in the library, and it was here: this is the only
     * per-sample entry point with no status to return, so it used to
     * dereference `c` immediately. Returning 0 costs one predictable
     * branch per sample -- the loop below already reloads c->stages
     * every iteration -- and it means a mis-wired filter produces
     * silence instead of taking the process down. */
    if (!c) return 0.0f;

    y = x * c->gain;
    for (i = 0; i < c->stages; ++i) {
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
/*
 * R690 (FFT audit M-1, M-2, M-3): a real zero-pole-gain designer.
 *
 * WHAT WAS HERE BEFORE, AND WHY IT COULD NOT WORK.
 *
 * The old path built each biquad straight from one analog POLE PAIR
 * and chose the numerator by looking at the requested response: c0*K^2
 * for a low-pass, a double zero at DC for a high-pass. That is exactly
 * right for an all-pole family and exactly wrong for everything else,
 * and it produced three separate defects:
 *
 *   M-1  A Chebyshev-II filter is NOT all-pole. Its defining feature
 *        is a set of finite transmission zeros on the imaginary axis
 *        at s = j/cos((2k-1)pi/2n). Dropping them removes the entire
 *        stopband structure. Measured at fs=48k, fc=1k, stopDb=40:
 *        the cutoff read -33.98 dB at order 2, -9.90 at order 6 and
 *        +2.14 dB at order 8, where the definition requires exactly
 *        -40 dB at every order. Each missing zero pair cost 6.02 dB.
 *
 *   M-2  The low-pass -> high-pass transformation is s -> W/s, which
 *        maps each pole p to W/p. The old code kept the low-pass
 *        denominator untouched and only swapped the numerator. For
 *        Butterworth that is invisible, because its poles lie on the
 *        unit circle and the set is invariant under reciprocal
 *        conjugation -- which is precisely why the bug survived: the
 *        one family anybody spot-checks is the one family it cannot
 *        affect. Chebyshev-I high-pass order 8 was 32.5 dB out at the
 *        cutoff; Bessel order 8 was 45.8 dB out.
 *
 *   M-3  Band-pass was a low-pass at one edge cascaded with a
 *        high-pass at the other, so each edge also ate the skirt of
 *        the opposite section and neither landed on -3 dB. Band-stop
 *        was order/2 IDENTICAL RBJ notches at sqrt(f1*f2) -- a loop
 *        that never reads `family`, `rippleDb` or `stopDb` at all, so
 *        Butterworth, Chebyshev-I, Chebyshev-II, Bessel and an
 *        out-of-range family value all returned bit-identical
 *        coefficients. Repeating one notch deepens that notch; it does
 *        not synthesise a family band-stop.
 *
 * WHAT IS HERE NOW. The textbook pipeline, the same one SciPy and
 * MATLAB use, carried out in zero-pole-gain form throughout:
 *
 *   1. build the normalised analog low-pass prototype (cutoff 1 rad/s)
 *      as zeros, poles and a gain -- zeros included, which is the
 *      whole of M-1;
 *   2. pre-warp the requested edge(s): w = 2 fs tan(pi f / fs);
 *   3. apply the analog frequency transformation for the requested
 *      response -- lp2lp, lp2hp (s -> W/s), lp2bp or lp2bs
 *      (s -> (s^2 + w0^2)/(B s)) -- which is M-2 and M-3;
 *   4. bilinear-transform zeros, poles and gain together;
 *   5. group the resulting roots into biquads, pairing each pole with
 *      its nearest zero.
 *
 * Doing it in this order is what makes the families actually mean
 * something: the prototype knows the family, and every later step is
 * a pure transformation that preserves it.
 *
 * Everything stays in double until the final cast, and no step
 * allocates: the working set is a fixed array sized by the maximum
 * order the header already promises.
 */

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

/* The largest root count any legal design reaches.
 *
 * LP/HP take the order straight: 16 poles, and for Chebyshev-II 16
 * finite zeros too. Band types halve the order into the prototype and
 * the transformation doubles it back, so they land on 16 as well.
 * Sixteen is therefore exact, not generous -- and the size matters:
 * this struct lives on the stack of a library whose documented rule
 * is 1 KB per call path, so 32 would have cost a kilobyte for roots
 * that can never exist. */
#define IIR_MAXROOT 16u

typedef struct {
    /* This struct is the single biggest stack object in the library
     * and it is live for the whole of FFTA_IirDesign. The documented
     * budget is 1 KB per call path, so it is pinned here: a future
     * IIR_MAXROOT bump that would blow that budget fails the build
     * instead of overflowing a task stack on the target. */
    double   zr[IIR_MAXROOT], zi[IIR_MAXROOT];
    double   pr[IIR_MAXROOT], pi[IIR_MAXROOT];
    uint32_t nz, np;
    double   k;
} iir_zpk;

typedef char ffta_iir_zpk_fits_the_stack_budget[
    (sizeof(iir_zpk) <= 576u) ? 1 : -1];

static void c_mul(double ar, double ai, double br, double bi,
                  double* cr, double* ci)
{
    *cr = ar * br - ai * bi;
    *ci = ar * bi + ai * br;
}

static void c_div(double ar, double ai, double br, double bi,
                  double* cr, double* ci)
{
    const double d = br * br + bi * bi;
    *cr = (ar * br + ai * bi) / d;
    *ci = (ai * br - ar * bi) / d;
}

/* Principal square root of a complex number. */
static void c_sqrt(double ar, double ai, double* cr, double* ci)
{
    const double m = sqrt(ar * ar + ai * ai);
    double re = sqrt(0.5 * (m + ar));
    double im = sqrt(0.5 * (m - ar));
    if (re < 0.0) re = 0.0;
    if (im < 0.0) im = 0.0;
    if (ai < 0.0) im = -im;
    *cr = re;
    *ci = im;
}

/* product of (-root) over a list, returned as a complex pair */
static void c_prod_neg(const double* re, const double* im, uint32_t n,
                       double* pr, double* pi)
{
    double ar = 1.0, ai = 0.0, tr, ti;
    uint32_t i;
    for (i = 0u; i < n; ++i) {
        c_mul(ar, ai, -re[i], -im[i], &tr, &ti);
        ar = tr; ai = ti;
    }
    *pr = ar; *pi = ai;
}

/* ------------------------------------------------------------------ *
 * Step 1 - the normalised analog low-pass prototype, cutoff 1 rad/s.
 * ------------------------------------------------------------------ */
static FFTA_Status proto_lowpass(FFTA_IirFamily family, uint32_t n,
                                 double rippleDb, double stopDb,
                                 iir_zpk* zpk)
{
    uint32_t k;
    double pr, pi, zr, zi;

    if (n == 0u || n > 16u) return FFTA_ERR_BAD_CONFIG;
    zpk->nz = 0u;
    zpk->np = 0u;
    zpk->k = 1.0;

    switch (family) {
    case FFTA_IIR_BUTTERWORTH: {
        for (k = 0u; k < n; ++k) {
            const double th = FFTA_PI_D * (2.0 * (double)k + 1.0) / (2.0 * (double)n);
            zpk->pr[zpk->np] = -sin(th);
            zpk->pi[zpk->np] =  cos(th);
            zpk->np++;
        }
        break;
    }
    case FFTA_IIR_CHEBYSHEV1: {
        const double rip = (rippleDb > 0.0) ? rippleDb : 0.5;
        const double eps = sqrt(pow(10.0, rip / 10.0) - 1.0);
        const double v = asinh(1.0 / eps) / (double)n;
        for (k = 0u; k < n; ++k) {
            const double th = FFTA_PI_D * (2.0 * (double)k + 1.0) / (2.0 * (double)n);
            zpk->pr[zpk->np] = -sinh(v) * sin(th);
            zpk->pi[zpk->np] =  cosh(v) * cos(th);
            zpk->np++;
        }
        /* H(0) = 1 for odd n; for EVEN n the family legitimately sits
         * at -rippleDb at DC, and renormalising that away would break
         * the one guarantee the family makes. */
        c_prod_neg(zpk->pr, zpk->pi, zpk->np, &pr, &pi);
        zpk->k = pr;
        if ((n & 1u) == 0u) zpk->k /= sqrt(1.0 + eps * eps);
        break;
    }
    case FFTA_IIR_CHEBYSHEV2: {
        const double stop = (stopDb > 0.0) ? stopDb : 40.0;
        const double eps = 1.0 / sqrt(pow(10.0, stop / 10.0) - 1.0);
        const double v = asinh(1.0 / eps) / (double)n;
        for (k = 0u; k < n; ++k) {
            const double th = FFTA_PI_D * (2.0 * (double)k + 1.0) / (2.0 * (double)n);
            const double qr = -sinh(v) * sin(th);
            const double qi =  cosh(v) * cos(th);
            /* type-2 pole is the reciprocal of the type-1 pole */
            c_div(1.0, 0.0, qr, qi, &pr, &pi);
            zpk->pr[zpk->np] = pr;
            zpk->pi[zpk->np] = pi;
            zpk->np++;
            /* THE ZEROS M-1 DROPPED. For odd n the middle theta has
             * cos(theta) == 0, i.e. a zero at infinity, and it is
             * simply absent from the finite list. */
            {
                const double ct = cos(th);
                if (fabs(ct) > 1.0e-12) {
                    zpk->zr[zpk->nz] = 0.0;
                    zpk->zi[zpk->nz] = 1.0 / ct;
                    zpk->nz++;
                }
            }
        }
        {
            double zpr, zpi, qr2, qi2;
            c_prod_neg(zpk->pr, zpk->pi, zpk->np, &pr, &pi);
            c_prod_neg(zpk->zr, zpk->zi, zpk->nz, &zpr, &zpi);
            c_div(pr, pi, zpr, zpi, &qr2, &qi2);
            zpk->k = qr2;          /* imaginary part is zero by symmetry */
        }
        break;
    }
    case FFTA_IIR_BESSEL: {
        uint32_t i, pairs;
        if (n > 8u) return FFTA_ERR_UNSUPPORTED;
        pairs = BESSEL_PAIRS[n - 1u];
        for (i = 0u; i < pairs; ++i) {
            const double re = BESSEL_POLES[n - 1u][i][0];
            const double im = BESSEL_POLES[n - 1u][i][1];
            zpk->pr[zpk->np] = re;
            zpk->pi[zpk->np] = im;
            zpk->np++;
            if (im != 0.0) {
                zpk->pr[zpk->np] = re;
                zpk->pi[zpk->np] = -im;
                zpk->np++;
            }
        }
        if (zpk->np != n) return FFTA_ERR_NUMERIC;
        c_prod_neg(zpk->pr, zpk->pi, zpk->np, &pr, &pi);
        zpk->k = pr;
        break;
    }
    default:
        /* M-3: an unrecognised family used to fall through to
         * Butterworth without a word. */
        return FFTA_ERR_BAD_CONFIG;
    }

    if (family == FFTA_IIR_BUTTERWORTH) {
        c_prod_neg(zpk->pr, zpk->pi, zpk->np, &pr, &pi);
        zpk->k = pr;
    }
    (void)zr; (void)zi;
    return FFTA_OK;
}

/* ------------------------------------------------------------------ *
 * Step 3 - the analog frequency transformations.
 * ------------------------------------------------------------------ */
static FFTA_Status lp2lp(iir_zpk* z, double wo)
{
    uint32_t i;
    const uint32_t degree = z->np - z->nz;
    for (i = 0u; i < z->nz; ++i) { z->zr[i] *= wo; z->zi[i] *= wo; }
    for (i = 0u; i < z->np; ++i) { z->pr[i] *= wo; z->pi[i] *= wo; }
    z->k *= pow(wo, (double)degree);
    return FFTA_OK;
}

/* H_hp(s) = H_lp(wo/s): every root becomes wo/root, and the `degree`
 * zeros the prototype had at infinity come back to the origin. */
static FFTA_Status lp2hp(iir_zpk* z, double wo)
{
    uint32_t i;
    const uint32_t degree = z->np - z->nz;
    double npr, npi, nzr, nzi, gr, gi, tr, ti;

    c_prod_neg(z->zr, z->zi, z->nz, &nzr, &nzi);
    c_prod_neg(z->pr, z->pi, z->np, &npr, &npi);
    c_div(nzr, nzi, npr, npi, &gr, &gi);
    z->k *= gr;

    for (i = 0u; i < z->nz; ++i) {
        c_div(wo, 0.0, z->zr[i], z->zi[i], &tr, &ti);
        z->zr[i] = tr; z->zi[i] = ti;
    }
    for (i = 0u; i < z->np; ++i) {
        c_div(wo, 0.0, z->pr[i], z->pi[i], &tr, &ti);
        z->pr[i] = tr; z->pi[i] = ti;
    }
    for (i = 0u; i < degree; ++i) {
        if (z->nz >= IIR_MAXROOT) return FFTA_ERR_SIZE;
        z->zr[z->nz] = 0.0;
        z->zi[z->nz] = 0.0;
        z->nz++;
    }
    return FFTA_OK;
}

/* s -> (s^2 + wo^2) / (B s): each root splits into two. */
/* Expand a root list in place: root i becomes the pair (2i, 2i+1).
 *
 * In place, and backwards, on purpose. A scratch copy would be four
 * more arrays of IIR_MAXROOT doubles on a stack that has a 1 KB
 * budget for the whole call path. Walking i downwards is what makes
 * it safe: the destinations 2i and 2i+1 are never below i, and every
 * index above i has already been read.
 *
 * `recip` picks the transformation: false for band-pass, where the
 * prototype root is scaled (s*bw/2), true for band-stop, where it is
 * inverted ((bw/2)/s). */
static void split_roots(double* re, double* im, uint32_t n,
                        double wo, double bw, bool recip)
{
    uint32_t i;
    for (i = n; i-- > 0u; ) {
        double sr, si, rr, ri;
        if (recip) {
            c_div(bw * 0.5, 0.0, re[i], im[i], &sr, &si);
        } else {
            sr = re[i] * bw * 0.5;
            si = im[i] * bw * 0.5;
        }
        c_sqrt(sr * sr - si * si - wo * wo, 2.0 * sr * si, &rr, &ri);
        re[2u * i]      = sr + rr;  im[2u * i]      = si + ri;
        re[2u * i + 1u] = sr - rr;  im[2u * i + 1u] = si - ri;
    }
}

static FFTA_Status lp2bp(iir_zpk* z, double wo, double bw)
{
    const uint32_t degree = z->np - z->nz;
    uint32_t i;

    if (z->np * 2u > IIR_MAXROOT) return FFTA_ERR_SIZE;
    if (z->nz * 2u + degree > IIR_MAXROOT) return FFTA_ERR_SIZE;

    split_roots(z->zr, z->zi, z->nz, wo, bw, false);
    z->nz *= 2u;
    split_roots(z->pr, z->pi, z->np, wo, bw, false);
    z->np *= 2u;

    for (i = 0u; i < degree; ++i) {
        z->zr[z->nz] = 0.0;
        z->zi[z->nz] = 0.0;
        z->nz++;
    }
    z->k *= pow(bw, (double)degree);
    return FFTA_OK;
}

/* s -> B s / (s^2 + wo^2): the band-stop twin. The zeros the
 * prototype had at infinity land on +-j*wo, which is what actually
 * cuts the band -- and is exactly what the old repeated-notch
 * construction had no way to express. */
static FFTA_Status lp2bs(iir_zpk* z, double wo, double bw)
{
    const uint32_t degree = z->np - z->nz;
    uint32_t i;
    double pz_r, pz_i, pp_r, pp_i, gr, gi;

    if (z->np * 2u > IIR_MAXROOT) return FFTA_ERR_SIZE;
    if (z->nz * 2u + degree * 2u > IIR_MAXROOT) return FFTA_ERR_SIZE;

    /* the gain term needs the roots BEFORE they are transformed */
    c_prod_neg(z->zr, z->zi, z->nz, &pz_r, &pz_i);
    c_prod_neg(z->pr, z->pi, z->np, &pp_r, &pp_i);
    c_div(pz_r, pz_i, pp_r, pp_i, &gr, &gi);
    z->k *= gr;

    split_roots(z->zr, z->zi, z->nz, wo, bw, true);
    z->nz *= 2u;
    split_roots(z->pr, z->pi, z->np, wo, bw, true);
    z->np *= 2u;

    /* the prototype's zeros at infinity land on +-j*wo -- these are
     * what actually cut the band, and are exactly what a repeated
     * RBJ notch had no way to express. */
    for (i = 0u; i < degree; ++i) {
        z->zr[z->nz] = 0.0; z->zi[z->nz] =  wo; z->nz++;
        z->zr[z->nz] = 0.0; z->zi[z->nz] = -wo; z->nz++;
    }
    return FFTA_OK;
}

/* ------------------------------------------------------------------ *
 * Step 4 - bilinear transform of zeros, poles AND gain together.
 * ------------------------------------------------------------------ */
static FFTA_Status bilinear_zpk(iir_zpk* z, double fs)
{
    const double fs2 = 2.0 * fs;
    const uint32_t degree = z->np - z->nz;
    uint32_t i;
    double nzr, nzi, npr, npi, gr, gi, tr, ti;

    /* gain first: it needs the ANALOG roots */
    {
        double ar = 1.0, ai = 0.0;
        for (i = 0u; i < z->nz; ++i) {
            c_mul(ar, ai, fs2 - z->zr[i], -z->zi[i], &tr, &ti);
            ar = tr; ai = ti;
        }
        nzr = ar; nzi = ai;
        ar = 1.0; ai = 0.0;
        for (i = 0u; i < z->np; ++i) {
            c_mul(ar, ai, fs2 - z->pr[i], -z->pi[i], &tr, &ti);
            ar = tr; ai = ti;
        }
        npr = ar; npi = ai;
        c_div(nzr, nzi, npr, npi, &gr, &gi);
        z->k *= gr;
    }

    for (i = 0u; i < z->nz; ++i) {
        c_div(fs2 + z->zr[i], z->zi[i], fs2 - z->zr[i], -z->zi[i], &tr, &ti);
        z->zr[i] = tr; z->zi[i] = ti;
    }
    for (i = 0u; i < z->np; ++i) {
        c_div(fs2 + z->pr[i], z->pi[i], fs2 - z->pr[i], -z->pi[i], &tr, &ti);
        z->pr[i] = tr; z->pi[i] = ti;
    }
    /* the analog zeros at infinity map to z = -1 */
    for (i = 0u; i < degree; ++i) {
        if (z->nz >= IIR_MAXROOT) return FFTA_ERR_SIZE;
        z->zr[z->nz] = -1.0;
        z->zi[z->nz] = 0.0;
        z->nz++;
    }
    return FFTA_OK;
}

/* ------------------------------------------------------------------ *
 * Step 5 - group the digital roots into biquads.
 *
 * Pairing is not cosmetic. A section whose poles sit near the unit
 * circle has a tall peak, and putting a far-away zero with it makes
 * that peak the section's own gain -- in float32 that is where a
 * cascade clips or loses its signal in the noise. So each pole pair
 * takes the zero pair NEAREST to it, which is the standard heuristic
 * and the one SciPy's zpk2sos uses.
 * ------------------------------------------------------------------ */
static double root_dist2(double ar, double ai, double br, double bi)
{
    const double dr = ar - br, di = ai - bi;
    return dr * dr + di * di;
}

static FFTA_Status zpk_to_cascade(iir_zpk* z, FFTA_BiquadCascade* c)
{
    uint8_t zused[IIR_MAXROOT], pused[IIR_MAXROOT];
    uint32_t emitted = 0u;
    uint32_t i;

    if (z->np != z->nz) return FFTA_ERR_NUMERIC;
    if (z->np == 0u) return FFTA_ERR_BAD_CONFIG;
    for (i = 0u; i < IIR_MAXROOT; ++i) { zused[i] = 0u; pused[i] = 0u; }

    while (emitted < z->np) {
        uint32_t pi0 = IIR_MAXROOT, pi1 = IIR_MAXROOT;
        uint32_t zi0 = IIR_MAXROOT, zi1 = IIR_MAXROOT;
        double best = -1.0;
        double b0, b1, b2, a0, a1, a2;

        /* the unused pole closest to the unit circle leads */
        for (i = 0u; i < z->np; ++i) {
            if (pused[i]) continue;
            {
                const double m = z->pr[i] * z->pr[i] + z->pi[i] * z->pi[i];
                if (m > best) { best = m; pi0 = i; }
            }
        }
        if (pi0 == IIR_MAXROOT) return FFTA_ERR_NUMERIC;
        pused[pi0] = 1u;

        if (fabs(z->pi[pi0]) > 1.0e-14) {
            /* find its conjugate */
            double bd = 1.0e300;
            for (i = 0u; i < z->np; ++i) {
                if (pused[i]) continue;
                {
                    const double d = root_dist2(z->pr[i], z->pi[i],
                                                z->pr[pi0], -z->pi[pi0]);
                    if (d < bd) { bd = d; pi1 = i; }
                }
            }
            if (pi1 == IIR_MAXROOT) return FFTA_ERR_NUMERIC;
            pused[pi1] = 1u;
        } else {
            /* pair it with another real pole when one is left */
            double bd = 1.0e300;
            for (i = 0u; i < z->np; ++i) {
                if (pused[i] || fabs(z->pi[i]) > 1.0e-14) continue;
                {
                    const double d = root_dist2(z->pr[i], 0.0, z->pr[pi0], 0.0);
                    if (d < bd) { bd = d; pi1 = i; }
                }
            }
            if (pi1 != IIR_MAXROOT) pused[pi1] = 1u;
        }

        /* nearest unused zero to the leading pole */
        {
            double bd = 1.0e300;
            for (i = 0u; i < z->nz; ++i) {
                if (zused[i]) continue;
                {
                    const double d = root_dist2(z->zr[i], z->zi[i],
                                                z->pr[pi0], z->pi[pi0]);
                    if (d < bd) { bd = d; zi0 = i; }
                }
            }
            if (zi0 == IIR_MAXROOT) return FFTA_ERR_NUMERIC;
            zused[zi0] = 1u;
        }
        if (pi1 != IIR_MAXROOT) {
            double bd = 1.0e300;
            if (fabs(z->zi[zi0]) > 1.0e-14) {
                for (i = 0u; i < z->nz; ++i) {
                    if (zused[i]) continue;
                    {
                        const double d = root_dist2(z->zr[i], z->zi[i],
                                                    z->zr[zi0], -z->zi[zi0]);
                        if (d < bd) { bd = d; zi1 = i; }
                    }
                }
            } else {
                for (i = 0u; i < z->nz; ++i) {
                    if (zused[i] || fabs(z->zi[i]) > 1.0e-14) continue;
                    {
                        const double d = root_dist2(z->zr[i], 0.0,
                                                    z->pr[pi1], 0.0);
                        if (d < bd) { bd = d; zi1 = i; }
                    }
                }
            }
            if (zi1 == IIR_MAXROOT) return FFTA_ERR_NUMERIC;
            zused[zi1] = 1u;
        }

        /* (1 - z0 z^-1)(1 - z1 z^-1) with the conjugate parts cancelling */
        if (zi1 != IIR_MAXROOT) {
            b0 = 1.0;
            b1 = -(z->zr[zi0] + z->zr[zi1]);
            b2 = z->zr[zi0] * z->zr[zi1] - z->zi[zi0] * z->zi[zi1];
        } else {
            b0 = 1.0; b1 = -z->zr[zi0]; b2 = 0.0;
        }
        if (pi1 != IIR_MAXROOT) {
            a0 = 1.0;
            a1 = -(z->pr[pi0] + z->pr[pi1]);
            a2 = z->pr[pi0] * z->pr[pi1] - z->pi[pi0] * z->pi[pi1];
        } else {
            a0 = 1.0; a1 = -z->pr[pi0]; a2 = 0.0;
        }

        {
            const FFTA_Status st = cascade_push(c, b0, b1, b2, a0, a1, a2);
            if (st != FFTA_OK) return st;
        }
        emitted += (pi1 != IIR_MAXROOT) ? 2u : 1u;
    }
    return FFTA_OK;
}

FFTA_Status FFTA_IirDesign(const FFTA_IirSpec* d, FFTA_BiquadCascade* c)
{
    iir_zpk zpk;
    FFTA_Status st;
    double fs, nyq, warpLo, warpHi, wo, bw;
    uint32_t protoOrder;
    bool isBand;

    if (!d || !c) return FFTA_ERR_NULL;
    if (!(d->sampleRate > 0.0f)) return FFTA_ERR_BAD_CONFIG;
    if (d->order == 0u || d->order > 16u) return FFTA_ERR_BAD_CONFIG;
    if ((uint32_t)d->family > (uint32_t)FFTA_IIR_BESSEL) return FFTA_ERR_BAD_CONFIG;
    if ((uint32_t)d->response > (uint32_t)FFTA_IIR_BANDSTOP) return FFTA_ERR_BAD_CONFIG;

    fs = (double)d->sampleRate;
    nyq = fs * 0.5;
    if (!(d->cutoffHz > 0.0f) || (double)d->cutoffHz >= nyq) return FFTA_ERR_BAD_CONFIG;

    isBand = (d->response == FFTA_IIR_BANDPASS || d->response == FFTA_IIR_BANDSTOP);
    if (isBand) {
        if (!(d->cutoff2Hz > d->cutoffHz)) return FFTA_ERR_BAD_CONFIG;
        if ((double)d->cutoff2Hz >= nyq) return FFTA_ERR_BAD_CONFIG;
    }

    /* The header's contract for band types is "order/2 per side", i.e.
     * `order` is the TOTAL. The band transformation doubles the
     * prototype, so the prototype order is half -- and the echoed
     * order below reports what was actually built rather than what was
     * asked for, which for an odd request is not the same number. */
    protoOrder = isBand ? (d->order / 2u) : d->order;
    if (protoOrder == 0u) protoOrder = 1u;
    if (d->family == FFTA_IIR_BESSEL && protoOrder > 8u) return FFTA_ERR_UNSUPPORTED;

    st = proto_lowpass(d->family, protoOrder,
                       (double)d->rippleDb, (double)d->stopDb, &zpk);
    if (st != FFTA_OK) return st;

    /* Pre-warp so the bilinear transform puts the edge where it was
     * asked for rather than where the arctangent compression leaves it. */
    warpLo = 2.0 * fs * tan(FFTA_PI_D * (double)d->cutoffHz / fs);
    warpHi = isBand ? (2.0 * fs * tan(FFTA_PI_D * (double)d->cutoff2Hz / fs)) : 0.0;

    switch (d->response) {
    case FFTA_IIR_LOWPASS:
        st = lp2lp(&zpk, warpLo);
        break;
    case FFTA_IIR_HIGHPASS:
        st = lp2hp(&zpk, warpLo);
        break;
    case FFTA_IIR_BANDPASS:
        wo = sqrt(warpLo * warpHi);
        bw = warpHi - warpLo;
        st = lp2bp(&zpk, wo, bw);
        break;
    case FFTA_IIR_BANDSTOP:
        wo = sqrt(warpLo * warpHi);
        bw = warpHi - warpLo;
        st = lp2bs(&zpk, wo, bw);
        break;
    default:
        return FFTA_ERR_UNSUPPORTED;
    }
    if (st != FFTA_OK) return st;

    st = bilinear_zpk(&zpk, fs);
    if (st != FFTA_OK) return st;

    if ((zpk.np + 1u) / 2u > FFTA_MAX_BIQUAD_STAGES) return FFTA_ERR_SIZE;

    cascade_init(c, d->sampleRate);
    c->cutoffHz = d->cutoffHz;
    c->cutoff2Hz = isBand ? d->cutoff2Hz : 0.0f;
    c->order = isBand ? (protoOrder * 2u) : protoOrder;

    st = zpk_to_cascade(&zpk, c);
    if (st != FFTA_OK) return st;

    c->gain = (float)zpk.k;
    if (!isfinite(c->gain) || c->gain == 0.0f) return FFTA_ERR_NUMERIC;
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
