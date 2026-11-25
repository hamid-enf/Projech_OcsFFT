/* ffta_power.c - switching/ripple/line-harmonic analysis.
 * See ffta_power.h. */

#include "ffta_power.h"
#include "ffta_spectrum.h"
#include "ffta_math.h"
#include <math.h>
#include <string.h>

/* Beyond this harmonic number an attribution stops being meaningful:
 * every frequency is "close to" some very high multiple of 50 Hz. */
#define FFTA_NOISE_MAX_ORDER 50u

static uint32_t hz_to_bin(float hz, uint32_t fftSize, float fs)
{
    if (fs <= 0.0f) return 0u;
    const float b = hz * (float)fftSize / fs;
    return (b < 0.0f) ? 0u : (uint32_t)(b + 0.5f);
}

static float bin_to_hz(uint32_t bin, uint32_t fftSize, float fs)
{
    return (float)bin * fs / (float)fftSize;
}

/* largest magnitude in [b0,b1], with its index */
static float peak_in(const float* mag, uint32_t len, uint32_t b0, uint32_t b1,
                     uint32_t* idxOut)
{
    if (b1 >= len) b1 = (len > 0u) ? (len - 1u) : 0u;
    float best = -1.0f;
    uint32_t bi = b0;
    for (uint32_t k = b0; k <= b1 && k < len; ++k) {
        if (mag[k] > best) { best = mag[k]; bi = k; }
    }
    if (idxOut) *idxOut = bi;
    return (best < 0.0f) ? 0.0f : best;
}

/* Scalloping-corrected peak amplitude.
 *
 * A line almost never lands exactly on a bin. Reading the tallest bin
 * therefore UNDER-reads the amplitude by up to 1.42 dB with a Hann
 * window (36%) - which would be a measurement error on every ripple
 * figure and every harmonic-limit verdict in this file. Three-point
 * parabolic interpolation on the log magnitudes recovers the true peak
 * to about 0.03 dB for the usual windows:
 *     d  = 0.5 (a - g) / (a - 2b + g)
 *     pk = b - 0.25 (a - g) d                       [log domain]
 * Falls back to the raw bin when the three points are not a maximum. */
static float peak_interp(const float* mag, uint32_t len, uint32_t k,
                         float* fracOut)
{
    if (fracOut) *fracOut = 0.0f;
    if (k == 0u || k + 1u >= len) return mag[k];
    const float a = mag[k - 1u], b = mag[k], g = mag[k + 1u];
    if (!(b > 0.0f) || !(a > 0.0f) || !(g > 0.0f)) return b;
    if (b < a || b < g) return b;
    const double la = log((double)a), lb = log((double)b), lg = log((double)g);
    const double den = la - 2.0 * lb + lg;
    if (fabs(den) < 1e-20) return b;
    const double d = 0.5 * (la - lg) / den;
    if (d < -0.5 || d > 0.5) return b;
    if (fracOut) *fracOut = (float)d;
    const double lp = lb - 0.25 * (la - lg) * d;
    const double pk = exp(lp);
    return (pk > 0.0 && isfinite(pk)) ? (float)pk : b;
}

/* peak_in + scalloping correction, and the interpolated frequency */
static float peak_amp(const float* mag, uint32_t len, uint32_t b0, uint32_t b1,
                      uint32_t* idxOut, float* fracOut)
{
    uint32_t bi = b0;
    (void)peak_in(mag, len, b0, b1, &bi);
    if (idxOut) *idxOut = bi;
    return peak_interp(mag, len, bi, fracOut);
}

/* ===================== ripple ===================================== */
FFTA_Status FFTA_AnalyzeRipple(const float* timeSamples, uint32_t timeLength,
                               const float* magnitude, uint32_t spectrumLength,
                               uint32_t fftSize, float sampleRate,
                               float minRippleHz,
                               FFTA_RippleResult* out)
{
    if (!out) return FFTA_ERR_NULL;
    if (!timeSamples && !magnitude) return FFTA_ERR_NULL;
    if (sampleRate <= 0.0f) return FFTA_ERR_BAD_CONFIG;
    memset(out, 0, sizeof(*out));

    /* --- time domain: DC, peak-to-peak, rms of the AC part --------- */
    if (timeSamples && timeLength > 0u) {
        double mean = 0.0;
        for (uint32_t i = 0; i < timeLength; ++i) mean += (double)timeSamples[i];
        mean /= (double)timeLength;

        double lo = (double)timeSamples[0], hi = lo, sq = 0.0;
        for (uint32_t i = 0; i < timeLength; ++i) {
            const double v = (double)timeSamples[i];
            if (v < lo) lo = v;
            if (v > hi) hi = v;
            const double ac = v - mean;
            sq += ac * ac;
        }
        out->dcLevel = (float)mean;
        out->ripplePkPk = (float)(hi - lo);
        out->rippleRms = (float)sqrt(sq / (double)timeLength);
        if (fabs(mean) > 1e-12) {
            out->ripplePercent = (float)(100.0 * (double)out->rippleRms / fabs(mean));
        }
    }

    /* --- spectrum: who owns the ripple ----------------------------- */
    if (magnitude && spectrumLength > 1u && fftSize > 0u) {
        const uint32_t kMin = (minRippleHz > 0.0f)
                            ? hz_to_bin(minRippleHz, fftSize, sampleRate) : 1u;
        const uint32_t start = (kMin < 1u) ? 1u : kMin;

        uint32_t kDom = start;
        float dFrac = 0.0f;
        const float domAmp = peak_amp(magnitude, spectrumLength, start,
                                      spectrumLength - 1u, &kDom, &dFrac);
        out->dominantHz = ((float)kDom + dFrac) * sampleRate / (float)fftSize;
        out->dominantAmplitude = domAmp;

        /* total AC power from bin `start` up */
        double totalAc = 0.0;
        for (uint32_t k = start; k < spectrumLength; ++k) {
            totalAc += (double)magnitude[k] * (double)magnitude[k];
        }

        /* fundamental + harmonic power, each gathered over a small
         * window so a slightly off-bin line is not missed */
        const uint32_t guard = 2u;
        double fundP = 0.0, harmP = 0.0;
        if (kDom > 0u) {
            for (uint32_t k = (kDom > guard ? kDom - guard : 1u);
                 k <= kDom + guard && k < spectrumLength; ++k) {
                fundP += (double)magnitude[k] * (double)magnitude[k];
            }
            for (uint32_t h = 2u; ; ++h) {
                const uint32_t kh = kDom * h;
                if (kh >= spectrumLength) break;
                for (uint32_t k = (kh > guard ? kh - guard : 1u);
                     k <= kh + guard && k < spectrumLength; ++k) {
                    harmP += (double)magnitude[k] * (double)magnitude[k];
                }
            }
        }
        /* amplitude spectrum -> rms is amplitude/sqrt(2) */
        out->fundamentalRms = (float)(sqrt(fundP) * 0.70710678118654752);
        out->harmonicRms = (float)(sqrt(harmP) * 0.70710678118654752);
        const double other = totalAc - fundP - harmP;
        out->broadbandRms = (float)(sqrt((other > 0.0) ? other : 0.0)
                                    * 0.70710678118654752);
        if (totalAc > 0.0) {
            out->switchingRatio = (float)((fundP + harmP) / totalAc);
        }
        /* if no time data was given, synthesise rms from the spectrum */
        if (!timeSamples || timeLength == 0u) {
            out->rippleRms = (float)(sqrt(totalAc) * 0.70710678118654752);
        }
    }
    return FFTA_OK;
}

/* ===================== switching frequency ======================== */
FFTA_Status FFTA_FindSwitching(const float* magnitude, uint32_t spectrumLength,
                               uint32_t fftSize, float sampleRate,
                               float minHz, float maxHz,
                               FFTA_SwitchingResult* out)
{
    if (!magnitude || !out) return FFTA_ERR_NULL;
    if (spectrumLength < 4u || fftSize == 0u || sampleRate <= 0.0f)
        return FFTA_ERR_BAD_CONFIG;
    memset(out, 0, sizeof(*out));

    uint32_t kLo = hz_to_bin(minHz, fftSize, sampleRate);
    uint32_t kHi = hz_to_bin(maxHz, fftSize, sampleRate);
    if (kLo < 1u) kLo = 1u;
    if (kHi >= spectrumLength) kHi = spectrumLength - 1u;
    if (kHi <= kLo) return FFTA_ERR_BAD_CONFIG;

    double totalP = 0.0;
    for (uint32_t k = 1u; k < spectrumLength; ++k) {
        totalP += (double)magnitude[k] * (double)magnitude[k];
    }
    if (totalP <= 0.0) return FFTA_ERR_NUMERIC;

    /* A "present" line must stand clear of the background, otherwise
     * every candidate scores the same and the search happily returns a
     * sub-multiple whose own fundamental does not exist. Threshold =
     * 40 dB below the biggest line, but never below a few times the
     * mean bin level. */
    uint32_t kMax = 1u;
    const float maxAmp = peak_in(magnitude, spectrumLength, 1u,
                                 spectrumLength - 1u, &kMax);
    double meanAmp = 0.0;
    for (uint32_t k = 1u; k < spectrumLength; ++k) meanAmp += (double)magnitude[k];
    meanAmp /= (double)(spectrumLength - 1u);
    const float presentThr = fmaxf(maxAmp * 0.01f, (float)(meanAmp * 4.0));

    /* Score each candidate by the energy sitting on its comb. A true
     * fundamental explains its own line AND the harmonics; a harmonic
     * mistaken for the fundamental explains only every n-th line, so
     * it scores lower. */
    const uint32_t guard = 2u;
    double bestScore = -1.0;
    uint32_t bestK = kLo;
    uint32_t bestCount = 0u;

    for (uint32_t k0 = kLo; k0 <= kHi; ++k0) {
        /* THE FUNDAMENTAL ITSELF must be a real line. Without this a
         * candidate at fsw/2 inherits the whole comb of fsw and wins
         * on a tie, reporting half the true switching frequency. */
        {
            uint32_t kf = k0;
            if (peak_in(magnitude, spectrumLength, (k0 > 1u ? k0 - 1u : 1u),
                        k0 + 1u, &kf) < presentThr) continue;
        }
        double combP = 0.0;
        uint32_t found = 0u;
        for (uint32_t h = 1u; ; ++h) {
            const uint32_t kh = k0 * h;
            if (kh >= spectrumLength) break;
            uint32_t pk = kh;
            const float amp = peak_in(magnitude, spectrumLength,
                                      (kh > guard ? kh - guard : 1u),
                                      kh + guard, &pk);
            if (amp >= presentThr) {
                /* Integrate the whole main lobe, because totalP below
                 * does too. Counting only the peak bin would divide a
                 * windowed line's energy by the window's power gain
                 * (1.5 for Hann) and cap every score at 0.67. */
                for (uint32_t kk = (kh > guard ? kh - guard : 1u);
                     kk <= kh + guard && kk < spectrumLength; ++kk) {
                    combP += (double)magnitude[kk] * (double)magnitude[kk];
                }
                found++;
            }
        }
        if (found < 2u) continue;
        /* reward comb share, mildly penalise very high candidates so a
         * sub-harmonic ghost cannot win by covering more bins */
        const double score = combP / totalP;
        if (score > bestScore) {
            bestScore = score;
            bestK = k0;
            bestCount = found;
        }
    }
    if (bestScore < 0.0) return FFTA_ERR_NUMERIC;

    /* refine: if an exact sub-multiple explains the comb nearly as
     * well, prefer the LOWER one - that is the real fundamental. */
    for (uint32_t div = 2u; div <= 8u; ++div) {
        if (bestK % div != 0u) continue;
        const uint32_t kc = bestK / div;
        if (kc < kLo || kc < 1u) break;
        {
            uint32_t kf = kc;
            if (peak_in(magnitude, spectrumLength, (kc > 1u ? kc - 1u : 1u),
                        kc + 1u, &kf) < presentThr) continue;
        }
        double combP = 0.0; uint32_t found = 0u;
        for (uint32_t h = 1u; ; ++h) {
            const uint32_t kh = kc * h;
            if (kh >= spectrumLength) break;
            uint32_t pk = kh;
            const float amp = peak_in(magnitude, spectrumLength,
                                      (kh > guard ? kh - guard : 1u),
                                      kh + guard, &pk);
            if (amp >= presentThr) {
                for (uint32_t kk = (kh > guard ? kh - guard : 1u);
                     kk <= kh + guard && kk < spectrumLength; ++kk) {
                    combP += (double)magnitude[kk] * (double)magnitude[kk];
                }
                found++;
            }
        }
        if (found >= 2u && combP / totalP >= bestScore * 0.95) {
            bestK = kc; bestScore = combP / totalP; bestCount = found;
            break;
        }
    }

    {
        float frac = 0.0f;
        out->fundamentalAmplitude = peak_interp(magnitude, spectrumLength,
                                                bestK, &frac);
        out->fundamentalHz = ((float)bestK + frac) * sampleRate / (float)fftSize;
    }
    out->harmonicsFound = bestCount;
    out->combScore = (float)((bestScore > 1.0) ? 1.0 : bestScore);

    /* THD over the comb */
    double harmP = 0.0;
    for (uint32_t h = 2u; ; ++h) {
        const uint32_t kh = bestK * h;
        if (kh >= spectrumLength) break;
        uint32_t pk = kh;
        const float amp = peak_in(magnitude, spectrumLength,
                                  (kh > guard ? kh - guard : 1u), kh + guard, &pk);
        harmP += (double)amp * (double)amp;
    }
    const double fundP = (double)magnitude[bestK] * (double)magnitude[bestK];
    if (fundP > 0.0) out->thdPercent = (float)(100.0 * sqrt(harmP / fundP));

    /* spread-spectrum detection: measure the -6 dB width of the
     * fundamental. A clean fixed-frequency converter sits in 1-3 bins
     * (the window's main lobe); a dithered one is much wider. */
    {
        const float peak = magnitude[bestK];
        const float thr = peak * 0.5f;      /* -6 dB */
        uint32_t lo = bestK, hi = bestK;
        while (lo > 1u && magnitude[lo - 1u] >= thr) lo--;
        while (hi + 1u < spectrumLength && magnitude[hi + 1u] >= thr) hi++;
        const uint32_t width = hi - lo + 1u;
        out->spreadWidthHz = (float)width * sampleRate / (float)fftSize;
        out->spreadSpectrum = (width > 6u);
    }
    return FFTA_OK;
}

/* ===================== sidebands ================================== */
FFTA_Status FFTA_AnalyzeSidebands(const float* magnitude, uint32_t spectrumLength,
                                  uint32_t fftSize, float sampleRate,
                                  float carrierHz, float searchSpanHz,
                                  FFTA_SidebandResult* out)
{
    if (!magnitude || !out) return FFTA_ERR_NULL;
    if (spectrumLength < 8u || fftSize == 0u || sampleRate <= 0.0f)
        return FFTA_ERR_BAD_CONFIG;
    memset(out, 0, sizeof(*out));

    const uint32_t kc = hz_to_bin(carrierHz, fftSize, sampleRate);
    if (kc == 0u || kc >= spectrumLength) return FFTA_ERR_BAD_CONFIG;
    uint32_t span = hz_to_bin(searchSpanHz, fftSize, sampleRate);
    if (span < 2u) span = 2u;

    out->carrierHz = bin_to_hz(kc, fftSize, sampleRate);
    const float carrier = magnitude[kc];
    if (carrier <= 0.0f) return FFTA_ERR_NUMERIC;

    /* Find the offset d that maximises the SYMMETRIC pair energy
     * |X[kc-d]| * |X[kc+d]| - genuine modulation puts matched energy
     * on BOTH sides, random noise does not. */
    double bestPair = 0.0;
    uint32_t bestD = 0u;
    const uint32_t minD = 2u;      /* skip the carrier's own main lobe */
    for (uint32_t d = minD; d <= span; ++d) {
        if (kc < d || kc + d >= spectrumLength) break;
        const double l = (double)magnitude[kc - d];
        const double r = (double)magnitude[kc + d];
        const double pair = l * r;
        if (pair > bestPair) { bestPair = pair; bestD = d; }
    }
    if (bestD == 0u) return FFTA_OK;   /* nothing symmetric found */

    out->spacingHz = bin_to_hz(bestD, fftSize, sampleRate);

    /* count how many multiples of the spacing carry a matched pair */
    uint32_t pairs = 0u;
    double worst = 0.0;
    for (uint32_t m = 1u; ; ++m) {
        const uint32_t d = bestD * m;
        if (kc < d || kc + d >= spectrumLength) break;
        const double l = (double)magnitude[kc - d];
        const double r = (double)magnitude[kc + d];
        const double avg = 0.5 * (l + r);
        if (avg > (double)carrier * 0.001) {     /* -60 dBc floor */
            pairs++;
            if (avg > worst) worst = avg;
        } else if (m > 1u) {
            break;
        }
    }
    out->pairsFound = pairs;
    out->modulationDepth = (float)(worst / (double)carrier);
    out->worstSidebandDbc = (worst > 0.0)
        ? (float)(20.0 * log10(worst / (double)carrier)) : -INFINITY;
    return FFTA_OK;
}

/* ===================== line-harmonic limits ======================= */

/* IEC 61000-3-2 class A absolute limits, amperes rms.
 * Odd harmonics 3..39 and even 2..40. Table 1 of the standard. */
static float iec_class_a_limit(uint32_t n)
{
    if (n < 2u || n > 40u) return 0.0f;
    if ((n & 1u) != 0u) {      /* odd */
        switch (n) {
        case 3:  return 2.30f;
        case 5:  return 1.14f;
        case 7:  return 0.77f;
        case 9:  return 0.40f;
        case 11: return 0.33f;
        case 13: return 0.21f;
        default: break;
        }
        if (n >= 15u && n <= 39u) return 0.15f * 15.0f / (float)n;
        return 0.0f;
    }
    switch (n) {               /* even */
    case 2: return 1.08f;
    case 4: return 0.43f;
    case 6: return 0.30f;
    default: break;
    }
    if (n >= 8u && n <= 40u) return 0.23f * 8.0f / (float)n;
    return 0.0f;
}

/* IEEE 519-2014, Table 2, Isc/IL < 20 (the strictest row), as a
 * percentage of the fundamental. */
static float ieee519_limit_percent(uint32_t n)
{
    if (n < 2u) return 0.0f;
    if (n < 11u) return 4.0f;
    if (n < 17u) return 2.0f;
    if (n < 23u) return 1.5f;
    if (n < 35u) return 0.6f;
    return 0.3f;
}

FFTA_Status FFTA_CheckHarmonicLimits(const float* magnitude,
                                     uint32_t spectrumLength,
                                     uint32_t fftSize, float sampleRate,
                                     float lineHz, uint32_t maxOrder,
                                     FFTA_HarmonicStandard standard,
                                     FFTA_HarmonicCompliance* out)
{
    if (!magnitude || !out) return FFTA_ERR_NULL;
    if (spectrumLength < 4u || fftSize == 0u || sampleRate <= 0.0f ||
        lineHz <= 0.0f) return FFTA_ERR_BAD_CONFIG;
    memset(out, 0, sizeof(*out));
    if (maxOrder < 2u) maxOrder = 2u;
    if (maxOrder > FFTA_MAX_LINE_HARMONICS) maxOrder = FFTA_MAX_LINE_HARMONICS;

    const uint32_t guard = 2u;
    const uint32_t k1 = hz_to_bin(lineHz, fftSize, sampleRate);
    if (k1 == 0u || k1 >= spectrumLength) return FFTA_ERR_BAD_CONFIG;

    uint32_t pk = k1;
    float fFrac = 0.0f;
    const float fund = peak_amp(magnitude, spectrumLength,
                                (k1 > guard ? k1 - guard : 1u), k1 + guard,
                                &pk, &fFrac);
    out->fundamentalHz = ((float)pk + fFrac) * sampleRate / (float)fftSize;
    out->fundamentalAmplitude = fund;
    if (fund <= 0.0f) return FFTA_ERR_NUMERIC;

    out->overallPass = true;
    out->worstMarginDb = INFINITY;

    double harmSq = 0.0;
    uint32_t count = 0u;

    for (uint32_t n = 2u; n <= maxOrder; ++n) {
        const uint32_t kn = hz_to_bin(lineHz * (float)n, fftSize, sampleRate);
        if (kn >= spectrumLength) break;
        uint32_t pn = kn;
        float hFrac = 0.0f;
        const float amp = peak_amp(magnitude, spectrumLength,
                                   (kn > guard ? kn - guard : 1u), kn + guard,
                                   &pn, &hFrac);

        FFTA_HarmonicVerdict* v = &out->harmonic[count];
        v->order = n;
        v->frequencyHz = ((float)pn + hFrac) * sampleRate / (float)fftSize;
        v->amplitude = amp;
        v->percentOfFund = 100.0f * amp / fund;
        harmSq += (double)amp * (double)amp;

        switch (standard) {
        case FFTA_HARMONIC_LIMIT_IEC61000_3_2_A:
            v->limit = iec_class_a_limit(n);
            break;
        case FFTA_HARMONIC_LIMIT_IEC61000_3_2_B:
            v->limit = 1.5f * iec_class_a_limit(n);
            break;
        case FFTA_HARMONIC_LIMIT_IEEE519_69KV:
            v->limit = ieee519_limit_percent(n) * fund / 100.0f;
            break;
        case FFTA_HARMONIC_LIMIT_NONE:
        default:
            v->limit = 0.0f;
            break;
        }

        if (v->limit > 0.0f) {
            v->pass = (amp <= v->limit);
            v->marginDb = (amp > 0.0f)
                ? (float)(20.0 * log10((double)v->limit / (double)amp))
                : INFINITY;
            if (!v->pass) out->overallPass = false;
            if (v->marginDb < out->worstMarginDb) {
                out->worstMarginDb = v->marginDb;
                out->worstOrder = n;
            }
        } else {
            v->pass = true;
            v->marginDb = INFINITY;
        }
        count++;
    }

    out->count = count;
    out->thdPercent = (float)(100.0 * sqrt(harmSq) / (double)fund);
    if (!isfinite(out->worstMarginDb)) out->worstMarginDb = INFINITY;
    return FFTA_OK;
}

/* ===================== noise classification ======================= */
FFTA_Status FFTA_ClassifyNoise(const float* magnitude, uint32_t spectrumLength,
                               uint32_t fftSize, float sampleRate,
                               float mainsHz, float switchingHz,
                               float thresholdDbc,
                               FFTA_NoiseSource* sources,
                               uint32_t* countInOut)
{
    if (!magnitude || !sources || !countInOut) return FFTA_ERR_NULL;
    if (spectrumLength < 4u || fftSize == 0u || sampleRate <= 0.0f)
        return FFTA_ERR_BAD_CONFIG;

    const uint32_t capacity = *countInOut;
    *countInOut = 0u;
    if (capacity == 0u) return FFTA_OK;

    /* reference = the biggest line above DC */
    uint32_t kRef = 1u;
    const float ref = peak_in(magnitude, spectrumLength, 1u,
                              spectrumLength - 1u, &kRef);
    if (ref <= 0.0f) return FFTA_ERR_NUMERIC;
    const float floorAmp = ref * powf(10.0f, thresholdDbc / 20.0f);

    const float binHz = sampleRate / (float)fftSize;
    const float tolHz = binHz * 2.5f;

    uint32_t written = 0u;
    for (uint32_t k = 2u; k + 1u < spectrumLength; ++k) {
        /* local maximum above the threshold */
        if (magnitude[k] < floorAmp) continue;
        if (magnitude[k] < magnitude[k - 1u] || magnitude[k] < magnitude[k + 1u])
            continue;

        /* When the list is full, keep the LARGEST peaks rather than
         * the first ones found. Scanning in frequency order would
         * otherwise fill the list with small low-frequency grass and
         * drop the switching line entirely - the opposite of useful.
         * Find the current weakest entry and displace it. */
        uint32_t slot = written;
        if (written >= capacity) {
            uint32_t weakest = 0u;
            for (uint32_t i = 1u; i < capacity; ++i) {
                if (sources[i].amplitude < sources[weakest].amplitude) weakest = i;
            }
            if (magnitude[k] <= sources[weakest].amplitude) continue;
            slot = weakest;
        }

        const float f = bin_to_hz(k, fftSize, sampleRate);
        FFTA_NoiseSource* s = &sources[slot];
        s->frequencyHz = f;
        s->amplitude = magnitude[k];
        s->dbc = (float)(20.0 * log10((double)magnitude[k] / (double)ref));
        s->kind = FFTA_NOISE_UNKNOWN;
        s->relatedOrder = 0u;

        /* Both families can explain the same line - a 2 kHz switcher
         * IS the 40th harmonic of 50 Hz mains. The LOWEST harmonic
         * order is the honest explanation: a 1st-order switching line
         * beats a 40th-order mains line, while 150 Hz stays the mains
         * 3rd. Orders above FFTA_NOISE_MAX_ORDER explain nothing. */
        bool done = false;
        uint32_t mainsOrder = 0u, switchOrder = 0u;
        if (mainsHz > 0.0f) {
            const uint32_t n = (uint32_t)(f / mainsHz + 0.5f);
            if (n >= 1u && n <= FFTA_NOISE_MAX_ORDER &&
                fabsf(f - (float)n * mainsHz) <= tolHz) mainsOrder = n;
        }
        if (switchingHz > 0.0f) {
            const uint32_t n = (uint32_t)(f / switchingHz + 0.5f);
            if (n >= 1u && n <= FFTA_NOISE_MAX_ORDER &&
                fabsf(f - (float)n * switchingHz) <= tolHz) switchOrder = n;
        }
        /* Intermodulation competes on the SAME scale: its order is
         * m+n. So 2050 Hz on a 2 kHz switcher over a 50 Hz line is
         * fsw+fline (order 2), not the 41st mains harmonic - while
         * 150 Hz stays the mains 3rd, because the cheapest IMD
         * explanation for it would be order 38. */
        uint32_t imdOrder = 0u, imdM = 0u;
        if (mainsHz > 0.0f && switchingHz > 0.0f) {
            for (uint32_t m = 1u; m <= 3u; ++m) {
                for (uint32_t n = 1u; n <= 6u; ++n) {
                    const float a = (float)m * switchingHz + (float)n * mainsHz;
                    const float b = (float)m * switchingHz - (float)n * mainsHz;
                    if (fabsf(f - a) <= tolHz || fabsf(f - b) <= tolHz) {
                        const uint32_t ord = m + n;
                        if (imdOrder == 0u || ord < imdOrder) {
                            imdOrder = ord; imdM = m;
                        }
                    }
                }
            }
        }

        uint32_t bestOrder = 0u;
        if (mainsOrder  != 0u) bestOrder = mainsOrder;
        if (switchOrder != 0u && (bestOrder == 0u || switchOrder < bestOrder))
            bestOrder = switchOrder;
        if (imdOrder    != 0u && (bestOrder == 0u || imdOrder    < bestOrder))
            bestOrder = imdOrder;

        if (bestOrder != 0u) {
            if (switchOrder == bestOrder) {
                s->kind = (switchOrder == 1u) ? FFTA_NOISE_SWITCHING
                                              : FFTA_NOISE_SWITCHING_HARMONIC;
                s->relatedOrder = switchOrder;
            } else if (mainsOrder == bestOrder) {
                s->kind = (mainsOrder == 1u) ? FFTA_NOISE_MAINS_FUNDAMENTAL
                                             : FFTA_NOISE_MAINS_HARMONIC;
                s->relatedOrder = mainsOrder;
            } else {
                s->kind = FFTA_NOISE_INTERMODULATION;
                s->relatedOrder = imdM;
            }
            done = true;
        }
        if (!done) s->kind = FFTA_NOISE_BROADBAND;

        if (slot == written) written++;
    }
    *countInOut = written;

    /* strongest first - the order an engineer wants to read */
    for (uint32_t i = 1u; i < written; ++i) {
        const FFTA_NoiseSource key = sources[i];
        uint32_t j = i;
        while (j > 0u && sources[j - 1u].amplitude < key.amplitude) {
            sources[j] = sources[j - 1u];
            --j;
        }
        sources[j] = key;
    }
    return FFTA_OK;
}
