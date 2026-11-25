/* =====================================================================
 * ffta_octave.c - IEC 61260-1 fractional-octave band analysis.
 * See ffta_octave.h, especially the note on FFT binning vs a filter
 * bank and on what happens at the bottom of the range.
 * ===================================================================== */

#include "ffta_octave.h"
#include "ffta_math.h"
#include <math.h>
#include <string.h>

/* G to full double precision: 10^(3/10). Computed as a literal power
 * rather than the six-digit value the standard prints, because the
 * exponent gets multiplied by the band index and the truncation
 * would accumulate. */
#define G_EXACT (1.9952623149688795)

static bool fraction_valid(FFTA_OctaveFraction f)
{
    return (f == FFTA_OCTAVE_1_1) || (f == FFTA_OCTAVE_1_3) ||
           (f == FFTA_OCTAVE_1_6) || (f == FFTA_OCTAVE_1_12) ||
           (f == FFTA_OCTAVE_1_24);
}

static double center_exact(FFTA_OctaveFraction fraction, int32_t index)
{
    const double b = (double)(int32_t)fraction;
    const double x = (double)index;
    double exponent;

    /* The standard's two cases. For an ODD bandwidth designator the
     * centres fall on the reference frequency; for an EVEN one they
     * straddle it. Applying the odd form to 1/6 or 1/12 octave
     * offsets every single band by half a step - consistent, silent,
     * and wrong. */
    if (((int32_t)fraction % 2) != 0)
        exponent = x / b;
    else
        exponent = (2.0 * x + 1.0) / (2.0 * b);

    return (double)FFTA_OCTAVE_REF_HZ * pow(G_EXACT, exponent);
}

float FFTA_OctaveCenterHz(FFTA_OctaveFraction fraction, int32_t index)
{
    if (!fraction_valid(fraction)) return 0.0f;
    if (index < -200 || index > 200) return 0.0f;
    return (float)center_exact(fraction, index);
}

FFTA_Status FFTA_OctaveBandEdges(FFTA_OctaveFraction fraction,
                                 int32_t index,
                                 float* lowerHz, float* upperHz)
{
    if (!lowerHz || !upperHz) return FFTA_ERR_NULL;
    if (!fraction_valid(fraction)) return FFTA_ERR_BAD_CONFIG;
    if (index < -200 || index > 200) return FFTA_ERR_BAD_CONFIG;

    const double fm = center_exact(fraction, index);
    const double half = pow(G_EXACT, 0.5 / (double)(int32_t)fraction);
    *lowerHz = (float)(fm / half);
    *upperHz = (float)(fm * half);
    return FFTA_OK;
}

float FFTA_OctaveQ(FFTA_OctaveFraction fraction)
{
    if (!fraction_valid(fraction)) return 0.0f;
    const double b = (double)(int32_t)fraction;
    const double half = pow(G_EXACT, 0.5 / b);
    /* Q = fm/(f2-f1) = 1/(G^(1/2b) - G^(-1/2b)) */
    return (float)(1.0 / (half - 1.0 / half));
}

int32_t FFTA_OctaveIndexForHz(FFTA_OctaveFraction fraction, float hz)
{
    if (!fraction_valid(fraction) || !(hz > 0.0f)) return 0;
    const double b = (double)(int32_t)fraction;
    const double t = log((double)hz / (double)FFTA_OCTAVE_REF_HZ) /
                     log(G_EXACT);
    double x;
    if (((int32_t)fraction % 2) != 0)
        x = t * b;
    else
        x = (2.0 * t * b - 1.0) / 2.0;
    return (int32_t)floor(x + 0.5);
}

/* Nominal labels. The standard tabulates these; they are the
 * preferred numbers a human expects to see, and they are NOT the
 * frequencies the maths uses. */
static const float k_nominal13[30] = {
    25.0f, 31.5f, 40.0f, 50.0f, 63.0f, 80.0f, 100.0f, 125.0f, 160.0f,
    200.0f, 250.0f, 315.0f, 400.0f, 500.0f, 630.0f, 800.0f, 1000.0f,
    1250.0f, 1600.0f, 2000.0f, 2500.0f, 3150.0f, 4000.0f, 5000.0f,
    6300.0f, 8000.0f, 10000.0f, 12500.0f, 16000.0f, 20000.0f
};

float FFTA_OctaveNominalHz(FFTA_OctaveFraction fraction, int32_t index)
{
    if (!fraction_valid(fraction)) return 0.0f;

    if (fraction == FFTA_OCTAVE_1_3) {
        /* index 0 is 1000 Hz, which sits at table position 16. */
        const int32_t pos = index + 16;
        if (pos < 0 || pos >= 30) return 0.0f;
        return k_nominal13[pos];
    }
    if (fraction == FFTA_OCTAVE_1_1) {
        /* Octave labels are every third one-third-octave label. */
        const int32_t pos = index * 3 + 16;
        if (pos < 0 || pos >= 30) return 0.0f;
        return k_nominal13[pos];
    }
    /* Sixth-octave and finer have no universally used label set; the
     * exact centre is the honest answer and 0 says "no label". */
    return 0.0f;
}

/* ---- weighting curves --------------------------------------------- */

float FFTA_AWeightingDb(float hz)
{
    if (!(hz > 0.0f)) return -INFINITY;
    const double f = (double)hz;
    const double f2 = f * f;
    const double c1 = 20.598997 * 20.598997;
    const double c2 = 107.65265 * 107.65265;
    const double c3 = 737.86223 * 737.86223;
    const double c4 = 12194.217 * 12194.217;

    const double num = c4 * f2 * f2;
    const double den = (f2 + c1) * sqrt((f2 + c2) * (f2 + c3)) * (f2 + c4);
    if (!(den > 0.0)) return -INFINITY;
    /* The +2.00 dB normalises the curve to 0 dB at 1 kHz. Using the
     * exact offset instead of the rounded 2.0 keeps A(1000) at zero
     * to better than a thousandth of a decibel. */
    return (float)(20.0 * log10(num / den) + 2.0);
}

float FFTA_CWeightingDb(float hz)
{
    if (!(hz > 0.0f)) return -INFINITY;
    const double f = (double)hz;
    const double f2 = f * f;
    const double c1 = 20.598997 * 20.598997;
    const double c4 = 12194.217 * 12194.217;

    const double num = c4 * f2;
    const double den = (f2 + c1) * (f2 + c4);
    if (!(den > 0.0)) return -INFINITY;
    return (float)(20.0 * log10(num / den) + 0.0619);
}

/* ---- band analysis ------------------------------------------------ */

FFTA_Status FFTA_OctaveAnalyzeF32(const float* amplitude, uint32_t bins,
                                  uint32_t fftSize, float sampleRate,
                                  FFTA_OctaveFraction fraction,
                                  int32_t firstIndex,
                                  float referenceLevel,
                                  FFTA_OctaveBand* out, uint32_t maxBands,
                                  FFTA_OctaveSummary* summary)
{
    if (!amplitude || !summary) return FFTA_ERR_NULL;
    if (maxBands > 0u && !out) return FFTA_ERR_NULL;
    if (bins < 2u || fftSize == 0u) return FFTA_ERR_SIZE;
    if (!(sampleRate > 0.0f)) return FFTA_ERR_BAD_CONFIG;
    if (!fraction_valid(fraction)) return FFTA_ERR_BAD_CONFIG;
    if (!(referenceLevel > 0.0f)) return FFTA_ERR_BAD_CONFIG;

    memset(summary, 0, sizeof(*summary));

    const double binHz = (double)sampleRate / (double)fftSize;
    const double nyq = 0.5 * (double)sampleRate;
    summary->binWidthHz = (float)binHz;

    double totalPower = 0.0;
    double totalAPower = 0.0;
    double bestPower = -1.0;
    uint32_t filled = 0u;

    for (int32_t idx = firstIndex; idx <= 200; ++idx) {
        float lo = 0.0f, hi = 0.0f;
        if (FFTA_OctaveBandEdges(fraction, idx, &lo, &hi) != FFTA_OK)
            break;
        if ((double)lo >= nyq) break;
        if (filled >= maxBands && maxBands > 0u) break;
        if (maxBands == 0u && filled > 0u) {
            /* summary-only mode still walks every band */
        }

        /* Bins whose centre falls in [lo, hi). Half-open so that a
         * bin on a shared edge is counted once, not twice - with
         * closed intervals the summed band powers exceed the total. */
        uint32_t k0 = (uint32_t)ceil((double)lo / binHz);
        if (k0 == 0u) k0 = 0u;
        double bandPower = 0.0;
        uint32_t count = 0u;

        for (uint32_t k = k0; k < bins; ++k) {
            const double f = (double)k * binHz;
            if (f < (double)lo) continue;
            if (f >= (double)hi) break;
            const double a = (double)amplitude[k];
            /* Peak amplitude to mean square: A^2/2 for a sinusoid,
             * A^2 for DC, which is already an RMS quantity. */
            bandPower += (k == 0u) ? (a * a) : (0.5 * a * a);
            ++count;
        }

        const double rms = sqrt(bandPower);
        const double centre = center_exact(fraction, idx);
        const double aw = (double)FFTA_AWeightingDb((float)centre);

        totalPower += bandPower;
        /* A-weighted total: apply the curve at the band centre, then
         * sum POWER. Summing the weighted decibels directly would be
         * adding logarithms, which is a different and wrong answer. */
        totalAPower += bandPower * pow(10.0, aw / 10.0);

        if (bandPower > bestPower) {
            bestPower = bandPower;
            summary->peakBandHz = (float)centre;
        }

        /* Three bins is the floor. Below it the "band level" is one
         * or two spectral lines wearing a band's name, and it swings
         * by several dB when the source moves a fraction of a bin. */
        const bool reliable = (count >= 3u);
        if (!reliable) summary->unreliableBands += 1u;

        if (filled < maxBands) {
            FFTA_OctaveBand* e = &out[filled];
            e->index = idx;
            e->centerHz = (float)centre;
            e->nominalHz = FFTA_OctaveNominalHz(fraction, idx);
            e->lowerHz = lo;
            e->upperHz = hi;
            e->rms = (float)rms;
            e->binCount = count;
            e->reliable = reliable;
            e->powerDb = (rms > 0.0)
                ? (float)(20.0 * log10(rms / (double)referenceLevel))
                : -INFINITY;
            e->aWeightedDb = (rms > 0.0) ? (float)(e->powerDb + aw)
                                         : -INFINITY;
        }
        ++filled;
        if (maxBands > 0u && filled >= maxBands) break;
    }

    summary->count = (maxBands > 0u && filled > maxBands) ? maxBands
                                                          : filled;
    summary->totalRms = (float)sqrt(totalPower);
    summary->totalDb = (totalPower > 0.0)
        ? (float)(10.0 * log10(totalPower /
                  ((double)referenceLevel * (double)referenceLevel)))
        : -INFINITY;
    summary->totalAWeightedDb = (totalAPower > 0.0)
        ? (float)(10.0 * log10(totalAPower /
                  ((double)referenceLevel * (double)referenceLevel)))
        : -INFINITY;
    return FFTA_OK;
}
