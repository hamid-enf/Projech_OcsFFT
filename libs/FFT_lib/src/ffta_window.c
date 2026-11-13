/* =====================================================================
 * ffta_window.c - the FFTA window catalogue.
 *
 * v2 shipped 7 windows. v3 ships 44, because the measurements this
 * library is used for each need a DIFFERENT window and getting it wrong
 * is a measurement error, not a cosmetic one:
 *
 *   - amplitude accuracy (calibration, ripple height, harmonic levels)
 *     needs a FLAT-TOP: scalloping loss drops from -1.42 dB (Hann) to
 *     under 0.01 dB. That is the difference between a correct ripple
 *     figure and one that is 15% low.
 *   - dynamic range (a switching spur 90 dB below the fundamental, a
 *     bearing sideband next to a huge 1x line) needs a high-sidelobe-
 *     rejection window: BH92/Nuttall4c (-92/-98 dB) or the HFT family
 *     (up to -248 dB).
 *   - transient/impulse work (switching edges, bearing impacts) needs
 *     an asymmetric or tapered shape: exponential, Tukey, Planck.
 *
 * Coefficients and the figures of merit are traceable to
 *   G. Heinzel, A. Ruediger, R. Schilling, "Spectrum and spectral
 *   density estimation by the Discrete Fourier transform (DFT),
 *   including a comprehensive list of window functions and some new
 *   flat-top windows", MPI fuer Gravitationsphysik, 2002
 * and A. H. Nuttall, "Some windows with very good sidelobe behavior",
 * IEEE Trans. ASSP-29(1), 1981.
 *
 * Every window is generated PERIODICALLY (w[n] for n=0..N-1 with period
 * N), which is the correct convention for spectral analysis - the v2
 * windows already did this and the convention is unchanged.
 * ===================================================================== */

#include "ffta_window.h"
#include "ffta_math.h"
#include "ffta_opt.h"
#include <math.h>
#include <stddef.h>

/* ---------------------------------------------------------------------
 * cosine-sum helper: w[n] = sum_k (-1)^k? no - c[k] carried signed.
 * w[n] = c0 - c1 cos(z) + c2 cos(2z) - c3 cos(3z) + ... with the signs
 * already folded into the table so the loop is a plain dot product.
 * ------------------------------------------------------------------ */
static float ffta_cosine_sum(const float* c, uint32_t terms, float z)
{
    float acc = 0.0f;
    for (uint32_t k = 0; k < terms; ++k) {
        acc += c[k] * cosf((float)k * z);
    }
    return acc;
}

/* Cosine-sum coefficient tables (signs folded in). */
static const float FFTA_C_BLACKMAN_HARRIS[4] =
    { 0.35875f, -0.48829f, 0.14128f, -0.01168f };
static const float FFTA_C_BLACKMAN_NUTTALL[4] =
    { 0.3635819f, -0.4891775f, 0.1365995f, -0.0106411f };
static const float FFTA_C_NUTTALL3[3]  = { 0.375f, -0.5f, 0.125f };
static const float FFTA_C_NUTTALL3A[3] = { 0.40897f, -0.5f, 0.09103f };
static const float FFTA_C_NUTTALL3B[3] = { 0.4243801f, -0.4973406f, 0.0782793f };
static const float FFTA_C_NUTTALL4[4]  = { 0.3125f, -0.46875f, 0.1875f, -0.03125f };
static const float FFTA_C_NUTTALL4A[4] = { 0.338946f, -0.481973f, 0.161054f, -0.018027f };
static const float FFTA_C_NUTTALL4B[4] = { 0.355768f, -0.487396f, 0.144232f, -0.012604f };
static const float FFTA_C_NUTTALL4C[4] = { 0.3635819f, -0.4891775f, 0.1365995f, -0.0106411f };

/* Flat-top family. Heinzel's tables are written with a leading 1.0 and
 * the window is NOT normalised to unit peak - the coherent gain that
 * FFTA_CreateWindowF32 computes handles the scaling, exactly as the v2
 * FLATTOP entry already did. */
static const float FFTA_C_SFT3F[3] = { 0.26526f, -0.5f, 0.23474f };
static const float FFTA_C_SFT3M[3] = { 0.28235f, -0.52105f, 0.19659f };
static const float FFTA_C_SFT4F[4] = { 0.21706f, -0.42103f, 0.28294f, -0.07897f };
static const float FFTA_C_SFT4M[4] = { 0.241906f, -0.460841f, 0.255381f, -0.041872f };
static const float FFTA_C_SFT5F[5] =
    { 0.1881f, -0.36923f, 0.28702f, -0.13077f, 0.02488f };
static const float FFTA_C_SFT5M[5] =
    { 0.209671f, -0.407331f, 0.281225f, -0.092669f, 0.0091036f };
static const float FFTA_C_FTNI[3]  = { 0.2810639f, -0.5208972f, 0.1980399f };
static const float FFTA_C_FTHP[4]  = { 1.0f, -1.912510941f, 1.079173272f, -0.1832630879f };
/* FTSRS - the Stanford SR785 flat-top, i.e. the v2 FFTA_WINDOW_FLATTOP. */
static const float FFTA_C_FTSRS[5] =
    { 1.0f, -1.93f, 1.29f, -0.388f, 0.0322f };

static const float FFTA_C_HFT70[4] =
    { 1.0f, -1.90796f, 1.07349f, -0.18199f };
static const float FFTA_C_HFT90D[5] =
    { 1.0f, -1.942604f, 1.340318f, -0.440811f, 0.043097f };
static const float FFTA_C_HFT95[5] =
    { 1.0f, -1.9383379f, 1.3045202f, -0.4028270f, 0.0350665f };
static const float FFTA_C_HFT116D[6] =
    { 1.0f, -1.9575375f, 1.4780705f, -0.6367431f, 0.1228389f, -0.0066288f };
static const float FFTA_C_HFT144D[7] =
    { 1.0f, -1.96760033f, 1.57983607f, -0.81123644f, 0.22583558f,
      -0.02773848f, 0.00090360f };
static const float FFTA_C_HFT169D[8] =
    { 1.0f, -1.97441842f, 1.65409888f, -0.95788186f, 0.33673420f,
      -0.06364621f, 0.00521942f, -0.00010599f };
static const float FFTA_C_HFT196D[9] =
    { 1.0f, -1.979280420f, 1.710288951f, -1.081629853f, 0.448734314f,
      -0.112376628f, 0.015122992f, -0.000871252f, 0.000011896f };
static const float FFTA_C_HFT223D[10] =
    { 1.0f, -1.98298997309f, 1.75556083063f, -1.19037717712f,
      0.56155440797f, -0.17296769663f, 0.03233247087f, -0.00324954578f,
      0.00013801040f, -0.00000132725f };
static const float FFTA_C_HFT248D[11] =
    { 1.0f, -1.985844164102f, 1.791176438506f, -1.282075284005f,
      0.667777530266f, -0.240160796576f, 0.056656381764f,
      -0.008134974479f, 0.000624544650f, -0.000019808998f,
      0.000000132974f };

/* ---------------------------------------------------------------------
 * Figures of merit. Index = FFTA_WindowType. Kept in enum order so the
 * lookup is O(1) and a missing row is a compile-time-visible hole.
 * ------------------------------------------------------------------ */
/* NOTE on the parametric rows (Kaiser, Gaussian, Tukey, Planck,
 * Exponential, HannPoisson): their figures are the MEASURED values at
 * this library's DEFAULT parameter (beta 8.6, sigma 0.5, alpha 0.5,
 * eps 0.1, tau = N/(2*8.69), poisson alpha 2.0). Change the parameter
 * and the figures move - FFTA_CreateWindowF32 always returns the true
 * ENBW for the config actually used, which is what the PSD and EMC
 * paths consume. A sidelobeDb of 0 means "no distinct sidelobe
 * structure": the exponential and Hann-Poisson windows roll off
 * monotonically, which is exactly why they suit transient work. */
static const FFTA_WindowInfo FFTA_WINDOW_INFO[FFTA_WINDOW__COUNT] = {
    /* name,            nenbw,  bw3dB, sidelobe, flatness, overlap, flat, param */
    { "Rectangular",   1.0000f, 0.8845f,  13.3f, -3.9224f,  0.0f, false, false },
    { "Hann",          1.5000f, 1.4382f,  31.5f, -1.4236f, 50.0f, false, false },
    { "Hamming",       1.3628f, 1.3008f,  42.7f, -1.7514f, 50.0f, false, false },
    { "Blackman",      1.7269f, 1.6402f,  58.1f, -1.1023f, 66.0f, false, false },
    { "FlatTop-FTSRS", 3.7702f, 3.7274f,  76.6f, -0.0156f, 75.4f, true,  false },
    { "Kaiser",        1.7230f, 1.6385f,  63.2f, -1.1071f, 61.0f, false, true  },
    { "Gaussian",      1.2334f, 1.1835f,  31.9f, -2.1255f, 50.0f, false, true  },

    { "Bartlett",      1.3333f, 1.2736f,  26.5f, -1.8242f, 50.0f, false, false },
    { "Triangular",    1.3333f, 1.2736f,  26.5f, -1.8242f, 50.0f, false, false },
    { "Welch",         1.2000f, 1.1535f,  21.3f, -2.2248f, 29.3f, false, false },
    { "Cosine",        1.2337f, 1.1858f,  23.0f, -2.1000f, 50.0f, false, false },
    { "Lanczos",       1.3000f, 1.2400f,  26.4f, -1.9000f, 50.0f, false, false },
    { "Bohman",        1.7981f, 1.7120f,  46.0f, -1.0200f, 60.0f, false, false },
    { "Parzen",        1.9200f, 1.8180f,  53.1f, -0.9200f, 65.0f, false, false },
    { "Tukey",         1.2222f, 1.1501f,  15.1f, -2.2384f, 50.0f, false, true  },
    { "PlanckTaper",   1.0878f, 0.9826f,  13.4f, -3.1264f, 50.0f, false, true  },
    { "Exponential",   4.3467f, 3.5604f,   0.0f, -0.2775f, 50.0f, false, true  },
    { "HannPoisson",   2.0222f, 1.8620f,   0.0f, -0.8713f, 55.0f, false, true  },

    { "BlackmanHarris",2.0044f, 1.8962f,  92.0f, -0.8256f, 66.1f, false, false },
    { "BlackmanNuttall",1.9761f,1.8687f,  98.1f, -0.8506f, 65.6f, false, false },
    { "Nuttall3",      1.9444f, 1.8496f,  46.7f, -0.8630f, 64.7f, false, false },
    { "Nuttall3a",     1.7721f, 1.6828f,  64.2f, -1.0453f, 61.2f, false, false },
    { "Nuttall3b",     1.7037f, 1.6162f,  71.5f, -1.1352f, 59.8f, false, false },
    { "Nuttall4",      2.3100f, 2.1884f,  60.9f, -0.6184f, 70.5f, false, false },
    { "Nuttall4a",     2.1253f, 2.0123f,  82.6f, -0.7321f, 68.0f, false, false },
    { "Nuttall4b",     2.0212f, 1.9122f,  93.3f, -0.8118f, 66.3f, false, false },
    { "Nuttall4c",     1.9761f, 1.8687f,  98.1f, -0.8506f, 65.6f, false, false },

    { "SFT3F",         3.1681f, 3.1502f,  31.7f, +0.0082f, 66.7f, true,  false },
    { "SFT3M",         2.9452f, 2.9183f,  44.2f, -0.0115f, 65.5f, true,  false },
    { "SFT4F",         3.7970f, 3.7618f,  44.7f, +0.0041f, 75.0f, true,  false },
    { "SFT4M",         3.3868f, 3.3451f,  66.5f, -0.0067f, 72.1f, true,  false },
    { "SFT5F",         4.3412f, 4.2910f,  57.3f, -0.0025f, 78.5f, true,  false },
    { "SFT5M",         3.8852f, 3.8340f,  89.9f, +0.0039f, 76.0f, true,  false },
    { "FTNI",          2.9656f, 2.9355f,  44.4f, +0.0169f, 65.6f, true,  false },
    { "FTHP",          3.4279f, 3.3846f,  70.4f, +0.0096f, 72.3f, true,  false },
    { "HFT70",         3.4129f, 3.3720f,  70.4f, -0.0065f, 72.2f, true,  false },
    { "HFT90D",        3.8832f, 3.8320f,  90.2f, -0.0039f, 76.0f, true,  false },
    { "HFT95",         3.8112f, 3.7590f,  95.0f, +0.0044f, 75.6f, true,  false },
    { "HFT116D",       4.2186f, 4.1579f, 116.8f, -0.0028f, 78.2f, true,  false },
    { "HFT144D",       4.5386f, 4.4697f, 144.1f, +0.0021f, 79.9f, true,  false },
    { "HFT169D",       4.8347f, 4.7588f, 169.5f, +0.0017f, 81.2f, true,  false },
    { "HFT196D",       5.1134f, 5.0308f, 196.2f, +0.0013f, 82.3f, true,  false },
    { "HFT223D",       5.3888f, 5.3000f, 223.0f, -0.0011f, 83.3f, true,  false },
    { "HFT248D",       5.6512f, 5.5567f, 248.4f, +0.0009f, 84.1f, true,  false }
};

const FFTA_WindowInfo* FFTA_WindowInfoOf(FFTA_WindowType type)
{
    if ((uint32_t)type >= (uint32_t)FFTA_WINDOW__COUNT) return NULL;
    return &FFTA_WINDOW_INFO[(uint32_t)type];
}

const char* FFTA_WindowName(FFTA_WindowType type)
{
    const FFTA_WindowInfo* info = FFTA_WindowInfoOf(type);
    return info ? info->name : "Unknown";
}

float FFTA_WindowEnbwBins(FFTA_WindowType type)
{
    const FFTA_WindowInfo* info = FFTA_WindowInfoOf(type);
    return info ? info->nenbw : 1.0f;
}

FFTA_WindowType FFTA_RecommendWindow(FFTA_WindowGoal goal)
{
    switch (goal) {
    case FFTA_WINDOW_GOAL_AMPLITUDE_ACCURACY: return FFTA_WINDOW_HFT95;
    case FFTA_WINDOW_GOAL_DYNAMIC_RANGE:      return FFTA_WINDOW_BLACKMAN_HARRIS;
    case FFTA_WINDOW_GOAL_EXTREME_DYNAMIC:    return FFTA_WINDOW_HFT248D;
    case FFTA_WINDOW_GOAL_FREQ_RESOLUTION:    return FFTA_WINDOW_HANN;
    case FFTA_WINDOW_GOAL_NOISE_PSD:          return FFTA_WINDOW_HANN;
    case FFTA_WINDOW_GOAL_TRANSIENT:          return FFTA_WINDOW_RECTANGULAR;
    case FFTA_WINDOW_GOAL_GENERAL:
    default:                                  return FFTA_WINDOW_HANN;
    }
}

/* ------------------------------------------------------------------ */
static float ffta_window_value_f32(const FFTA_WindowConfig* cfg, uint32_t n, uint32_t N)
{
    const float theta = 2.0f * FFTA_PI_F * (float)n / (float)N; /* periodic FFT window */

    switch (cfg->type) {
    case FFTA_WINDOW_RECTANGULAR:
        return 1.0f;
    case FFTA_WINDOW_HANN:
        return 0.5f - 0.5f * cosf(theta);
    case FFTA_WINDOW_HAMMING:
        return 0.54f - 0.46f * cosf(theta);
    case FFTA_WINDOW_BLACKMAN:
        return 0.42f - 0.5f * cosf(theta) + 0.08f * cosf(2.0f * theta);
    case FFTA_WINDOW_FLATTOP:
        return ffta_cosine_sum(FFTA_C_FTSRS, 5u, theta);
    case FFTA_WINDOW_KAISER: {
        const float r = (N > 1u) ? ((2.0f * (float)n) / ((float)N - 1.0f) - 1.0f) : 0.0f;
        const float beta = (cfg->kaiserBeta > 0.0f) ? cfg->kaiserBeta : 8.6f;
        const float arg = beta * sqrtf(fmaxf(0.0f, 1.0f - r * r));
        return FFTA_BesselI0F32(arg) / FFTA_BesselI0F32(beta);
    }
    case FFTA_WINDOW_GAUSSIAN: {
        const float sigma = (cfg->gaussianSigma > 0.0f) ? cfg->gaussianSigma : 0.5f;
        const float center = ((float)N - 1.0f) * 0.5f;
        const float denom = sigma * center;
        if (denom <= 0.0f) return 1.0f;
        const float z = ((float)n - center) / denom;
        return expf(-0.5f * z * z);
    }

    /* ---- classic non-cosine shapes ---- */
    case FFTA_WINDOW_BARTLETT: {
        /* zero at both ends */
        const float half = (float)N * 0.5f;
        return 1.0f - fabsf(((float)n - half) / half);
    }
    case FFTA_WINDOW_TRIANGULAR: {
        /* non-zero endpoints (Bartlett's sibling) */
        const float half = (float)N * 0.5f;
        return 1.0f - fabsf(((float)n - half) / ((float)N * 0.5f + 0.5f));
    }
    case FFTA_WINDOW_WELCH: {
        const float half = (float)N * 0.5f;
        const float r = ((float)n - half) / half;
        return 1.0f - r * r;
    }
    case FFTA_WINDOW_COSINE:
        return sinf(FFTA_PI_F * (float)n / (float)N);
    case FFTA_WINDOW_LANCZOS: {
        const float x = 2.0f * (float)n / (float)N - 1.0f;
        if (x == 0.0f) return 1.0f;
        const float a = FFTA_PI_F * x;
        return sinf(a) / a;
    }
    case FFTA_WINDOW_BOHMAN: {
        const float x = fabsf(2.0f * (float)n / (float)N - 1.0f);
        if (x >= 1.0f) return 0.0f;
        return (1.0f - x) * cosf(FFTA_PI_F * x)
             + sinf(FFTA_PI_F * x) / FFTA_PI_F;
    }
    case FFTA_WINDOW_PARZEN: {
        const float x = fabsf(2.0f * (float)n / (float)N - 1.0f);
        if (x <= 0.5f) {
            const float x2 = x * x;
            return 1.0f - 6.0f * x2 + 6.0f * x2 * x;
        }
        const float u = 1.0f - x;
        return 2.0f * u * u * u;
    }
    case FFTA_WINDOW_TUKEY: {
        float alpha = cfg->tukeyAlpha;
        if (alpha <= 0.0f) alpha = 0.5f;
        if (alpha > 1.0f) alpha = 1.0f;
        const float x = (float)n / (float)N;          /* 0..1 */
        const float a2 = alpha * 0.5f;
        if (x < a2) {
            return 0.5f * (1.0f - cosf(FFTA_PI_F * x / a2));
        }
        if (x > 1.0f - a2) {
            return 0.5f * (1.0f - cosf(FFTA_PI_F * (1.0f - x) / a2));
        }
        return 1.0f;
    }
    case FFTA_WINDOW_PLANCK_TAPER: {
        float eps = cfg->planckEpsilon;
        if (eps <= 0.0f) eps = 0.1f;
        if (eps > 0.5f) eps = 0.5f;
        const float x = (float)n / (float)N;          /* 0..1 */
        if (x <= 0.0f || x >= 1.0f) return 0.0f;
        if (x < eps) {
            const float z = eps * (1.0f / x + 1.0f / (x - eps));
            return 1.0f / (expf(z) + 1.0f);
        }
        if (x > 1.0f - eps) {
            const float y = 1.0f - x;
            const float z = eps * (1.0f / y + 1.0f / (y - eps));
            return 1.0f / (expf(z) + 1.0f);
        }
        return 1.0f;
    }
    case FFTA_WINDOW_EXPONENTIAL: {
        /* symmetric decay; default tau gives -60 dB at the edges */
        float tau = cfg->exponentialTau;
        if (tau <= 0.0f) tau = ((float)N * 0.5f) / 8.69f;
        const float center = (float)N * 0.5f;
        return expf(-fabsf((float)n - center) / tau);
    }
    case FFTA_WINDOW_HANN_POISSON: {
        float alpha = cfg->poissonAlpha;
        if (alpha <= 0.0f) alpha = 2.0f;
        const float center = (float)N * 0.5f;
        const float r = fabsf((float)n - center) / center;
        return (0.5f - 0.5f * cosf(theta)) * expf(-alpha * r);
    }

    /* ---- cosine-sum, high dynamic range ---- */
    case FFTA_WINDOW_BLACKMAN_HARRIS:
        return ffta_cosine_sum(FFTA_C_BLACKMAN_HARRIS, 4u, theta);
    case FFTA_WINDOW_BLACKMAN_NUTTALL:
        return ffta_cosine_sum(FFTA_C_BLACKMAN_NUTTALL, 4u, theta);
    case FFTA_WINDOW_NUTTALL3:
        return ffta_cosine_sum(FFTA_C_NUTTALL3, 3u, theta);
    case FFTA_WINDOW_NUTTALL3A:
        return ffta_cosine_sum(FFTA_C_NUTTALL3A, 3u, theta);
    case FFTA_WINDOW_NUTTALL3B:
        return ffta_cosine_sum(FFTA_C_NUTTALL3B, 3u, theta);
    case FFTA_WINDOW_NUTTALL4:
        return ffta_cosine_sum(FFTA_C_NUTTALL4, 4u, theta);
    case FFTA_WINDOW_NUTTALL4A:
        return ffta_cosine_sum(FFTA_C_NUTTALL4A, 4u, theta);
    case FFTA_WINDOW_NUTTALL4B:
        return ffta_cosine_sum(FFTA_C_NUTTALL4B, 4u, theta);
    case FFTA_WINDOW_NUTTALL4C:
        return ffta_cosine_sum(FFTA_C_NUTTALL4C, 4u, theta);

    /* ---- flat-top family ---- */
    case FFTA_WINDOW_SFT3F:   return ffta_cosine_sum(FFTA_C_SFT3F, 3u, theta);
    case FFTA_WINDOW_SFT3M:   return ffta_cosine_sum(FFTA_C_SFT3M, 3u, theta);
    case FFTA_WINDOW_SFT4F:   return ffta_cosine_sum(FFTA_C_SFT4F, 4u, theta);
    case FFTA_WINDOW_SFT4M:   return ffta_cosine_sum(FFTA_C_SFT4M, 4u, theta);
    case FFTA_WINDOW_SFT5F:   return ffta_cosine_sum(FFTA_C_SFT5F, 5u, theta);
    case FFTA_WINDOW_SFT5M:   return ffta_cosine_sum(FFTA_C_SFT5M, 5u, theta);
    case FFTA_WINDOW_FTNI:    return ffta_cosine_sum(FFTA_C_FTNI,  3u, theta);
    case FFTA_WINDOW_FTHP:    return ffta_cosine_sum(FFTA_C_FTHP,  4u, theta);
    case FFTA_WINDOW_HFT70:   return ffta_cosine_sum(FFTA_C_HFT70, 4u, theta);
    case FFTA_WINDOW_HFT90D:  return ffta_cosine_sum(FFTA_C_HFT90D, 5u, theta);
    case FFTA_WINDOW_HFT95:   return ffta_cosine_sum(FFTA_C_HFT95, 5u, theta);
    case FFTA_WINDOW_HFT116D: return ffta_cosine_sum(FFTA_C_HFT116D, 6u, theta);
    case FFTA_WINDOW_HFT144D: return ffta_cosine_sum(FFTA_C_HFT144D, 7u, theta);
    case FFTA_WINDOW_HFT169D: return ffta_cosine_sum(FFTA_C_HFT169D, 8u, theta);
    case FFTA_WINDOW_HFT196D: return ffta_cosine_sum(FFTA_C_HFT196D, 9u, theta);
    case FFTA_WINDOW_HFT223D: return ffta_cosine_sum(FFTA_C_HFT223D, 10u, theta);
    case FFTA_WINDOW_HFT248D: return ffta_cosine_sum(FFTA_C_HFT248D, 11u, theta);

    default:
        return 1.0f;
    }
}

FFTA_Status FFTA_CreateWindowF32(const FFTA_WindowConfig* cfg,
                                 float* window,
                                 uint32_t length,
                                 float* coherentGain,
                                 float* enbwBins)
{
    if (!cfg || !window) return FFTA_ERR_NULL;
    if (length == 0u) return FFTA_ERR_SIZE;
    if ((uint32_t)cfg->type >= (uint32_t)FFTA_WINDOW__COUNT) return FFTA_ERR_BAD_CONFIG;

    double sum = 0.0;
    double sumSq = 0.0;
    for (uint32_t n = 0; n < length; ++n) {
        const float value = ffta_window_value_f32(cfg, n, length);
        window[n] = value;
        sum += (double)value;
        sumSq += (double)value * (double)value;
    }

    if (coherentGain) *coherentGain = (float)(sum / (double)length);
    if (enbwBins) {
        if (sum == 0.0) return FFTA_ERR_NUMERIC;
        *enbwBins = (float)(((double)length * sumSq) / (sum * sum));
    }
    return FFTA_OK;
}

FFTA_Status FFTA_ApplyWindowF32(float* samples,
                                const float* window,
                                uint32_t length)
{
    if (!samples || !window) return FFTA_ERR_NULL;
#if FFTA_USE_CMSIS_VECTOR_OPS
    arm_mult_f32(samples, window, samples, length);
#else
    for (uint32_t n = 0; n < length; ++n) samples[n] *= window[n];
#endif
    return FFTA_OK;
}
