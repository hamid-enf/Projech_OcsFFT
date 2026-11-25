/* =====================================================================
 * ffta_grid.c - power quality, revenue metering and three-phase.
 * See ffta_grid.h for scope and for what this deliberately is not.
 * ===================================================================== */

#include "ffta_grid.h"
#include "ffta_math.h"
#include <math.h>
#include <string.h>

#ifndef FFTA_PI_D
#define FFTA_PI_D 3.14159265358979323846
#endif

/* ---- 1. IEC 61000-4-7 grouping ------------------------------------ */

uint32_t FFTA_IecCyclesForLine(float nominalLineHz)
{
    /* A 2 Hz window around each nominal: a grid is allowed to drift,
     * but 50 and 60 are the only two the standard defines a window
     * for, and a 400 Hz aircraft bus is not covered by it. */
    if (nominalLineHz >= 48.0f && nominalLineHz <= 52.0f)
        return FFTA_IEC_CYCLES_50HZ;
    if (nominalLineHz >= 58.0f && nominalLineHz <= 62.0f)
        return FFTA_IEC_CYCLES_60HZ;
    return 0u;
}

uint32_t FFTA_IecWindowSamples(float sampleRate, float nominalLineHz)
{
    const uint32_t cycles = FFTA_IecCyclesForLine(nominalLineHz);
    if (cycles == 0u) return 0u;
    if (!(sampleRate > 0.0f) || !(nominalLineHz > 0.0f)) return 0u;
    const double n = (double)sampleRate * (double)cycles /
                     (double)nominalLineHz;
    if (!(n >= 2.0) || n > 4.0e9) return 0u;
    return (uint32_t)(n + 0.5);
}

/* Sum of squares over an inclusive bin range, clipped to the array. */
static double sum_sq(const float* m, uint32_t bins,
                     int64_t lo, int64_t hi)
{
    if (lo < 0) lo = 0;
    if (hi > (int64_t)bins - 1) hi = (int64_t)bins - 1;
    double s = 0.0;
    for (int64_t k = lo; k <= hi; ++k) {
        const double v = (double)m[k];
        s += v * v;
    }
    return s;
}

FFTA_Status FFTA_IecHarmonicGroupsF32(const float* rmsMagnitude,
                                      uint32_t bins, uint32_t cycles,
                                      float binWidthHz,
                                      FFTA_IecHarmonic* out,
                                      uint32_t maxOrders,
                                      FFTA_IecSummary* summary)
{
    if (!rmsMagnitude || !summary) return FFTA_ERR_NULL;
    if (maxOrders > 0u && !out) return FFTA_ERR_NULL;
    if (cycles != FFTA_IEC_CYCLES_50HZ && cycles != FFTA_IEC_CYCLES_60HZ)
        return FFTA_ERR_BAD_CONFIG;
    if (!(binWidthHz > 0.0f)) return FFTA_ERR_BAD_CONFIG;
    /* The first harmonic group needs bins up to 1*cycles + cycles/2. */
    if (bins < (cycles + cycles / 2u + 1u)) return FFTA_ERR_SIZE;

    memset(summary, 0, sizeof(*summary));
    summary->cycles = cycles;

    const int64_t N = (int64_t)cycles;
    const int64_t half = N / 2;

    /* The fundamental's own subgroup is the reference everything else
     * is divided by - including the fundamental's single bin, which
     * is NOT the same thing on a fluctuating load. */
    const double fundSubSq = sum_sq(rmsMagnitude, bins, N - 1, N + 1);
    const double fundSub = sqrt(fundSubSq);
    const double fundBin = (double)rmsMagnitude[N];
    summary->fundamentalRms = (float)fundSub;

    if (!(fundSub > 0.0)) {
        /* No fundamental: every ratio below would be 0/0. Report the
         * nothing we found rather than a NaN THD. */
        return FFTA_OK;
    }

    double sumSubSq = 0.0, sumGroupSq = 0.0, sumBinSq = 0.0;
    double sumInterSq = 0.0;
    uint32_t filled = 0u;

    for (uint32_t h = 1u; h <= FFTA_IEC_MAX_ORDER; ++h) {
        const int64_t centre = (int64_t)h * N;
        /* Stop when the group would run off the end of the spectrum
         * rather than quietly summing a partial group. */
        if (centre + half > (int64_t)bins - 1) break;

        /* Harmonic subgroup: the bin and its two immediate
         * neighbours. This is what the standard's THD is built on -
         * the neighbours carry the energy that voltage fluctuation
         * smears off the exact harmonic. */
        const double subSq = sum_sq(rmsMagnitude, bins,
                                    centre - 1, centre + 1);

        /* Harmonic group: the whole span between the midpoints to the
         * neighbouring harmonics, with the two outermost bins counted
         * at HALF weight because each is shared with the adjacent
         * group. Dropping that half-weight double-counts the edges
         * and inflates every group. */
        double grpSq = sum_sq(rmsMagnitude, bins,
                              centre - (half - 1), centre + (half - 1));
        if (centre - half >= 0) {
            const double e = (double)rmsMagnitude[centre - half];
            grpSq += 0.5 * e * e;
        }
        if (centre + half <= (int64_t)bins - 1) {
            const double e = (double)rmsMagnitude[centre + half];
            grpSq += 0.5 * e * e;
        }

        /* Interharmonic group between h and h+1: every bin strictly
         * between the two harmonics. The centred subgroup drops the
         * bin adjacent to each harmonic, because those belong to the
         * harmonic subgroups and would otherwise be counted twice. */
        const double igSq  = sum_sq(rmsMagnitude, bins,
                                    centre + 1, centre + N - 1);
        const double isgSq = sum_sq(rmsMagnitude, bins,
                                    centre + 2, centre + N - 2);

        const double binV = (double)rmsMagnitude[centre];

        if (h >= 2u) {
            sumSubSq   += subSq;
            sumGroupSq += grpSq;
            sumBinSq   += binV * binV;
        }
        sumInterSq += igSq;

        if (filled < maxOrders) {
            FFTA_IecHarmonic* e = &out[filled];
            e->order             = h;
            e->frequencyHz       = (float)((double)centre * (double)binWidthHz);
            e->harmonicBin       = (float)binV;
            e->subgroup          = (float)sqrt(subSq);
            e->group             = (float)sqrt(grpSq);
            e->interharmGroup    = (float)sqrt(igSq);
            e->interharmSubgroup = (float)sqrt(isgSq);
            ++filled;
        }
    }

    summary->count = filled;
    summary->thdSubgroupPct = (float)(100.0 * sqrt(sumSubSq) / fundSub);
    summary->thdGroupPct    = (float)(100.0 * sqrt(sumGroupSq) / fundSub);
    summary->thdBinPct      = (fundBin > 0.0)
                            ? (float)(100.0 * sqrt(sumBinSq) / fundBin)
                            : 0.0f;
    summary->totalInterharmRms = (float)sqrt(sumInterSq);
    return FFTA_OK;
}

/* ---- 2. IEEE 1459-2010 power quantities --------------------------- */

FFTA_Status FFTA_PowerQuantitiesF32(const FFTA_Complex32* v,
                                    const FFTA_Complex32* i,
                                    uint32_t bins,
                                    uint32_t fundamentalBin,
                                    FFTA_PowerQuantities* out)
{
    if (!v || !i || !out) return FFTA_ERR_NULL;
    if (bins < 2u) return FFTA_ERR_SIZE;
    if (fundamentalBin == 0u || fundamentalBin >= bins)
        return FFTA_ERR_BAD_CONFIG;

    memset(out, 0, sizeof(*out));

    /* Peak amplitude -> RMS. DC is already an RMS quantity; every
     * other bin is a sinusoid whose RMS is peak/sqrt(2). Treating DC
     * like the rest understates it by 1.414, which on a rectifier
     * output is not a rounding error. */
    const double invSqrt2 = 0.70710678118654752440;

    double vSq = 0.0, iSq = 0.0;
    double p = 0.0, ph = 0.0;

    for (uint32_t k = 0; k < bins; ++k) {
        const double sc = (k == 0u) ? 1.0 : invSqrt2;
        const double vr = (double)v[k].re * sc;
        const double vi = (double)v[k].im * sc;
        const double ir = (double)i[k].re * sc;
        const double ii = (double)i[k].im * sc;

        const double vm2 = vr * vr + vi * vi;
        const double im2 = ir * ir + ii * ii;
        vSq += vm2;
        iSq += im2;

        /* P_h = V_h I_h cos(theta_v - theta_i) = Re{V_h * conj(I_h)}
         * once both are RMS. Doing it as a dot product avoids two
         * atan2 calls and the branch cut that comes with them. */
        const double ph_k = vr * ir + vi * ii;
        p += ph_k;
        if (k != fundamentalBin) ph += ph_k;
    }

    const double vRms = sqrt(vSq);
    const double iRms = sqrt(iSq);

    const double v1r = (double)v[fundamentalBin].re * invSqrt2;
    const double v1i = (double)v[fundamentalBin].im * invSqrt2;
    const double i1r = (double)i[fundamentalBin].re * invSqrt2;
    const double i1i = (double)i[fundamentalBin].im * invSqrt2;

    const double v1 = sqrt(v1r * v1r + v1i * v1i);
    const double i1 = sqrt(i1r * i1r + i1i * i1i);

    const double p1 = v1r * i1r + v1i * i1i;              /* Re{V1 I1*} */
    const double q1 = v1i * i1r - v1r * i1i;              /* Im{V1* I1} */

    /* The harmonic residues. Clamped at zero: float round-off on a
     * pure sine can make v1 a hair larger than vRms and
     * sqrt(negative) would be a NaN that poisons every field after
     * it. */
    double vhSq = vSq - v1 * v1; if (vhSq < 0.0) vhSq = 0.0;
    double ihSq = iSq - i1 * i1; if (ihSq < 0.0) ihSq = 0.0;
    const double vh = sqrt(vhSq);
    const double ih = sqrt(ihSq);

    const double s  = vRms * iRms;
    const double s1 = v1 * i1;
    double snSq = s * s - s1 * s1; if (snSq < 0.0) snSq = 0.0;
    double nSq  = s * s - p * p;   if (nSq  < 0.0) nSq  = 0.0;

    out->vRms  = (float)vRms;
    out->iRms  = (float)iRms;
    out->v1Rms = (float)v1;
    out->i1Rms = (float)i1;

    out->activeP   = (float)p;
    out->activeP1  = (float)p1;
    out->activePh  = (float)ph;
    out->reactiveQ1 = (float)q1;

    out->apparentS  = (float)s;
    out->apparentS1 = (float)s1;
    out->apparentSn = (float)sqrt(snSq);
    out->apparentSh = (float)(vh * ih);

    out->distortionDi = (float)(v1 * ih);
    out->distortionDv = (float)(vh * i1);
    out->nonactiveN   = (float)sqrt(nSq);

    out->powerFactor   = (s  > 0.0) ? (float)(p  / s)  : 0.0f;
    out->displacementPf = (s1 > 0.0) ? (float)(p1 / s1) : 0.0f;
    out->thdVoltagePct = (v1 > 0.0) ? (float)(100.0 * vh / v1) : 0.0f;
    out->thdCurrentPct = (i1 > 0.0) ? (float)(100.0 * ih / i1) : 0.0f;
    out->importing = (p >= 0.0f);
    return FFTA_OK;
}

/* ---- 3. symmetrical components and unbalance ---------------------- */

FFTA_Status FFTA_SequenceComponentsF32(FFTA_Complex32 a,
                                       FFTA_Complex32 b,
                                       FFTA_Complex32 c,
                                       FFTA_SequenceComponents* out)
{
    if (!out) return FFTA_ERR_NULL;
    memset(out, 0, sizeof(*out));

    /* a = 1 angle 120 degrees. Written out rather than computed so
     * the constants are exact and visible. */
    const double ar = -0.5;
    const double ai =  0.86602540378443864676;   /* sqrt(3)/2 */

    const double Ar = (double)a.re, Ai = (double)a.im;
    const double Br = (double)b.re, Bi = (double)b.im;
    const double Cr = (double)c.re, Ci = (double)c.im;

    /* a*B and a^2*C for the positive sequence.  a^2 = conj(a). */
    const double aBr = ar * Br - ai * Bi;
    const double aBi = ar * Bi + ai * Br;
    const double a2Cr = ar * Cr + ai * Ci;       /* conj(a) * C */
    const double a2Ci = ar * Ci - ai * Cr;

    /* a^2*B and a*C for the negative sequence. */
    const double a2Br = ar * Br + ai * Bi;
    const double a2Bi = ar * Bi - ai * Br;
    const double aCr = ar * Cr - ai * Ci;
    const double aCi = ar * Ci + ai * Cr;

    const double third = 1.0 / 3.0;

    const double z_r = (Ar + Br + Cr) * third;
    const double z_i = (Ai + Bi + Ci) * third;
    const double p_r = (Ar + aBr + a2Cr) * third;
    const double p_i = (Ai + aBi + a2Ci) * third;
    const double n_r = (Ar + a2Br + aCr) * third;
    const double n_i = (Ai + a2Bi + aCi) * third;

    out->zero.re = (float)z_r;     out->zero.im = (float)z_i;
    out->positive.re = (float)p_r; out->positive.im = (float)p_i;
    out->negative.re = (float)n_r; out->negative.im = (float)n_i;

    const double zm = sqrt(z_r * z_r + z_i * z_i);
    const double pm = sqrt(p_r * p_r + p_i * p_i);
    const double nm = sqrt(n_r * n_r + n_i * n_i);
    out->zeroMag = (float)zm;
    out->positiveMag = (float)pm;
    out->negativeMag = (float)nm;

    if (!(pm > 0.0)) {
        /* No positive sequence at all: the ratio is undefined. A big
         * number here would read as "extremely unbalanced" when the
         * truth is "there is no supply". */
        return FFTA_ERR_NUMERIC;
    }
    out->unbalanceIecPct  = (float)(100.0 * nm / pm);
    out->unbalanceZeroPct = (float)(100.0 * zm / pm);
    return FFTA_OK;
}

float FFTA_UnbalanceIecFromMagnitudesPct(float vab, float vbc, float vca)
{
    if (!(vab > 0.0f) || !(vbc > 0.0f) || !(vca > 0.0f)) return -1.0f;
    const double a2 = (double)vab * (double)vab;
    const double b2 = (double)vbc * (double)vbc;
    const double c2 = (double)vca * (double)vca;
    const double den = a2 + b2 + c2;
    if (!(den > 0.0)) return -1.0f;
    const double beta = (a2 * a2 + b2 * b2 + c2 * c2) / (den * den);

    /* 3 - 6*beta is exactly 1 for a balanced set and falls toward 0
     * as the set degenerates. Round-off can push it a hair below
     * zero on a perfectly balanced input; sqrt of that is a NaN that
     * would propagate into a protection decision. */
    double disc = 3.0 - 6.0 * beta;
    if (disc < 0.0) disc = 0.0;
    const double r = sqrt(disc);
    const double num = 1.0 - r;
    const double dnm = 1.0 + r;
    if (!(dnm > 0.0)) return -1.0f;
    double q = num / dnm;
    if (q < 0.0) q = 0.0;
    return (float)(100.0 * sqrt(q));
}

float FFTA_UnbalanceNemaPct(float va, float vb, float vc)
{
    if (!(va >= 0.0f) || !(vb >= 0.0f) || !(vc >= 0.0f)) return -1.0f;
    const double avg = ((double)va + (double)vb + (double)vc) / 3.0;
    if (!(avg > 0.0)) return -1.0f;
    double worst = fabs((double)va - avg);
    const double db = fabs((double)vb - avg);
    const double dc = fabs((double)vc - avg);
    if (db > worst) worst = db;
    if (dc > worst) worst = dc;
    return (float)(100.0 * worst / avg);
}
