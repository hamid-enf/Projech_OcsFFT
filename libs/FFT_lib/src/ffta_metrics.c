#include "ffta_metrics.h"
#include "ffta_spectrum.h"
#include "ffta_opt.h"
#include <math.h>
#include <stdbool.h>

static float db10(float x) { return (x > 0.0f) ? 10.0f * log10f(x) : -INFINITY; }
static float db20(float x) { return (x > 0.0f) ? 20.0f * log10f(x) : -INFINITY; }
static float ac_power(float peakAmp) { return 0.5f * peakAmp * peakAmp; }

float FFTA_CrestFactorF32(const float* samples, uint32_t length)
{
    if (!samples || length == 0u) return 0.0f;
#if FFTA_USE_FAST_F32_ACCUM
    /* Fast path: F32 accumulation (~2x faster on Cortex-M4/M7), slightly
     * less accurate for long buffers. Opt-in via FFTA_USE_FAST_F32_ACCUM. */
    float sumSq = 0.0f;
    float peak = 0.0f;
    for (uint32_t i = 0; i < length; ++i) {
        const float a = fabsf(samples[i]);
        if (a > peak) peak = a;
        sumSq += a * a;
    }
    const float rms = sqrtf(sumSq / (float)length);
    return (rms > 0.0f) ? (peak / rms) : 0.0f;
#else
    double sumSq = 0.0;
    float peak = 0.0f;
    for (uint32_t i = 0; i < length; ++i) {
        const float a = fabsf(samples[i]);
        if (a > peak) peak = a;
        sumSq += (double)samples[i] * (double)samples[i];
    }
    const float rms = sqrtf((float)(sumSq / (double)length));
    return (rms > 0.0f) ? (peak / rms) : 0.0f;
#endif
}

FFTA_Status FFTA_ComputeMetricsF32(const float* timeSamples,
                                   uint32_t timeLength,
                                   const float* magnitude,
                                   uint32_t spectrumLength,
                                   const FFTA_MetricsConfig* cfg,
                                   FFTA_Result* result)
{
    if (!magnitude || !cfg || !result) return FFTA_ERR_NULL;
    if (spectrumLength == 0u || result->FFTSize == 0u || result->SamplingFrequency <= 0.0f) return FFTA_ERR_BAD_CONFIG;

    const float fundAmp = result->FundamentalAmplitude;
    const float df = result->SamplingFrequency / (float)result->FFTSize;
    uint32_t fundamentalBin = (uint32_t)lroundf(result->FundamentalFrequency / df);
    if (fundamentalBin >= spectrumLength) fundamentalBin = spectrumLength - 1u;

    /* Performance: harmonic bins are converted to integer indices ONCE here.
     * The previous implementation recomputed lroundf(freq/df) inside the
     * per-bin exclusion test (~20k lroundf calls for N=4096, which dominated
     * FFTA_ComputeMetricsF32 on Cortex-M). Output is identical. */
    uint32_t exclBins[FFTA_MAX_HARMONICS + 2u];
    uint32_t exclCount = 0u;
    exclBins[exclCount++] = 0u;                 /* DC always excluded */
    exclBins[exclCount++] = fundamentalBin;
    for (uint32_t i = 0u; i < result->HarmonicCount; ++i) {
        const FFTA_Harmonic* h = &result->Harmonics[i];
        if (h->found && exclCount < (FFTA_MAX_HARMONICS + 2u)) {
            exclBins[exclCount++] = (uint32_t)lroundf(h->frequency / df);
        }
    }

    double distortionSq = 0.0;
    double distortionPower = 0.0;
    for (uint32_t i = 0; i < result->HarmonicCount; ++i) {
        const FFTA_Harmonic* h = &result->Harmonics[i];
        if (h->order >= 2u && h->found) {
            distortionSq += (double)h->amplitudePeak * (double)h->amplitudePeak;
            distortionPower += (double)ac_power(h->amplitudePeak);
        }
    }

    if (fundAmp > 0.0f) {
        result->THD = (float)(sqrt(distortionSq) / (double)fundAmp);
        result->THDPercent = 100.0f * result->THD;
        result->THDdB = db20(result->THD);
    } else {
        result->THD = 0.0f;
        result->THDPercent = 0.0f;
        result->THDdB = -INFINITY;
    }

    /* Single pass over the spectrum: noise power/floor + largest spur (SFDR).
     * Exclusion check is a pre-built bitmap (O(1) per bin) instead of a
     * per-bin loop over excluded centers — the data-dependent inner loop was
     * ~485k cycles on Cortex-M7 (branch mispredicts) and is now ~8k cycles.
     * Fast path uses F32 accumulation (opt-in), accuracy path uses double. */
    const uint32_t exclWidth = cfg->exclusionBins;

    /* C-1 FIX. This was a bitmap of 66 uint32_t words, commented "covers up
     * to 2048+2 bins". 66 words cover 2112 bins, but only the ZEROING loop
     * was bounded by 66; the marking and query loops indexed
     * exclBits[k >> 5] for every k < spectrumLength. At N=8192 the spectrum
     * is 4097 bins and needs 129 words, so bin 2112 wrote and read one word
     * past the frame -- a stack buffer overflow on the ordinary
     * FFTA_ProcessF32 path whenever metrics were enabled. Reproduced with
     * ASan/UBSan: "index 66 out of bounds for type 'uint32_t [66]'" at the
     * query, clean at N=4096.
     *
     * Sizing the bitmap from the spectrum instead would have put ceil(L/32)
     * words on the stack -- 4100 bytes at N=65536 -- which this library may
     * not spend: no heap in src/, and a documented stack budget that the
     * largest measured path (FFTA_IirDesign, 768 B) already nearly fills.
     *
     * So the bitmap is gone. The exclusions are at most FFTA_MAX_HARMONICS+2
     * = 18 RANGES, the bin loop below already walks k in increasing order,
     * and merged sorted ranges answer "is k excluded" with a cursor that
     * only moves forward. The cost is O(bins + E^2) with E <= 18 instead of
     * O(bins + totalExcludedBins), the stack falls from 264 bytes to 144,
     * and no spectrum length can overflow anything: the arrays are sized by
     * the harmonic count, which is a compile-time bound, not by N.
     *
     * The two per-bin loops below keep their shape -- one test, then
     * continue -- so the fast and accurate accumulation paths are untouched.
     */
    uint32_t exLo[FFTA_MAX_HARMONICS + 2u];
    uint32_t exHi[FFTA_MAX_HARMONICS + 2u];
    uint32_t exN = 0u;
    for (uint32_t e = 0u; e < exclCount; ++e) {
        const uint32_t c = exclBins[e];
        const uint32_t lo = (c > exclWidth) ? (c - exclWidth) : 0u;
        /* The original wrote (c + exclWidth < spectrumLength). c comes from
         * lroundf(frequency/df) and is not clamped, so that sum could wrap
         * and turn a harmonic above Nyquist into a low exclusion. Compare
         * by subtraction instead; the result is identical whenever the sum
         * did not wrap. */
        uint32_t hi;
        if (c < spectrumLength && exclWidth < spectrumLength - c) {
            hi = c + exclWidth;
        } else {
            hi = spectrumLength - 1u;
        }
        if (lo > hi) continue;              /* entirely above the spectrum */
        /* insertion sort by lo, E <= 18 */
        uint32_t p = exN;
        while (p > 0u && exLo[p - 1u] > lo) {
            exLo[p] = exLo[p - 1u];
            exHi[p] = exHi[p - 1u];
            --p;
        }
        exLo[p] = lo;
        exHi[p] = hi;
        ++exN;
    }
    /* merge overlapping and touching ranges so the cursor never backtracks */
    uint32_t exM = 0u;
    for (uint32_t e = 0u; e < exN; ++e) {
        if (exM > 0u && exLo[e] <= exHi[exM - 1u] + 1u) {
            if (exHi[e] > exHi[exM - 1u]) exHi[exM - 1u] = exHi[e];
        } else {
            exLo[exM] = exLo[e];
            exHi[exM] = exHi[e];
            ++exM;
        }
    }

    float largestSpur = 0.0f;
    uint32_t noiseCount = 0u;
#if FFTA_USE_FAST_F32_ACCUM
    float noisePowerF = 0.0f;
    float noiseAmpSumF = 0.0f;
    uint32_t exI = 0u;
    for (uint32_t k = 1u; k < spectrumLength; ++k) {
        while (exI < exM && k > exHi[exI]) ++exI;
        if (exI < exM && k >= exLo[exI]) continue;
        const float amp = magnitude[k];
        noisePowerF += 0.5f * amp * amp;
        noiseAmpSumF += amp;
        ++noiseCount;
        if (amp > largestSpur) largestSpur = amp;
    }
    const double noisePower = (double)noisePowerF;
    result->NoiseFloor = (noiseCount > 0u) ? (noiseAmpSumF / (float)noiseCount) : 0.0f;
#else
    double noisePower = 0.0;
    double noiseAmpSum = 0.0;
    uint32_t exI = 0u;
    for (uint32_t k = 1u; k < spectrumLength; ++k) {
        while (exI < exM && k > exHi[exI]) ++exI;
        if (exI < exM && k >= exLo[exI]) continue;
        const double amp = (double)magnitude[k];
        noisePower += 0.5 * amp * amp;
        noiseAmpSum += amp;
        ++noiseCount;
        if (magnitude[k] > largestSpur) largestSpur = magnitude[k];
    }
    result->NoiseFloor = (noiseCount > 0u) ? (float)(noiseAmpSum / (double)noiseCount) : 0.0f;
#endif

    const double signalPower = (double)ac_power(fundAmp);
    if (signalPower > 0.0) {
        result->SNR = (noisePower > 0.0) ? db10((float)(signalPower / noisePower)) : INFINITY;
        const double nd = noisePower + distortionPower;
        result->SINAD = (nd > 0.0) ? db10((float)(signalPower / nd)) : INFINITY;
        result->SNDR = result->SINAD;
        result->ENOB = isfinite(result->SINAD) ? ((result->SINAD - 1.76f) / 6.02f) : INFINITY;
    }

    result->SFDR = (largestSpur > 0.0f && fundAmp > 0.0f) ? db20(fundAmp / largestSpur) : INFINITY;
    result->CrestFactor = FFTA_CrestFactorF32(timeSamples, timeLength);
    return FFTA_OK;
}
