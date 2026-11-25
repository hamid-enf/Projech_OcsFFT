#include "ffta_peak.h"
#include "ffta_spectrum.h"
#include <math.h>
#include <stdbool.h>

static bool is_local_max(const float* mag, uint32_t length, uint32_t k)
{
    if (k == 0u || k + 1u >= length) return false;
    return (mag[k] >= mag[k - 1u]) && (mag[k] > mag[k + 1u]);
}

static FFTA_Peak make_peak(const float* mag,
                           const float* phase,
                           uint32_t k)
{
    FFTA_Peak p;
    p.frequency = 0.0f; /* filled in after selection: avoids a float division
                           (FFTA_BinToFrequency) for every candidate bin */
    p.amplitudePeak = mag[k];
    p.amplitudeRms = (k == 0u) ? mag[k] : mag[k] * 0.7071067811865475f;
    p.phaseRad = phase ? phase[k] : 0.0f;
    p.binIndex = k;
    p.interpolatedBin = (float)k;
    return p;
}

static void fill_frequencies(FFTA_Peak* peaks, uint32_t count,
                             uint32_t fftSize, float fs)
{
    for (uint32_t i = 0u; i < count; ++i) {
        peaks[i].frequency = FFTA_BinToFrequency(peaks[i].binIndex, fftSize, fs);
    }
}

static bool too_close_to_selected(const FFTA_Peak* peaks, uint32_t count, uint32_t k, uint32_t minDistance)
{
    for (uint32_t i = 0; i < count; ++i) {
        uint32_t a = peaks[i].binIndex;
        uint32_t d = (a > k) ? (a - k) : (k - a);
        if (d < minDistance) return true;
    }
    return false;
}

static void insert_peak_sorted(FFTA_Peak* peaks, uint32_t* count, uint32_t capacity, FFTA_Peak p)
{
    if (capacity == 0u) return;
    uint32_t n = *count;

    if (n >= capacity && p.amplitudePeak <= peaks[n - 1u].amplitudePeak) return;
    if (n < capacity) {
        ++n;
    }

    uint32_t pos = n - 1u;
    while (pos > 0u && peaks[pos - 1u].amplitudePeak < p.amplitudePeak) {
        peaks[pos] = peaks[pos - 1u];
        --pos;
    }
    peaks[pos] = p;
    *count = n;
}

FFTA_Status FFTA_PeakDetectF32(const float* magnitude,
                               const float* phase,
                               uint32_t spectrumLength,
                               uint32_t fftSize,
                               float samplingFrequency,
                               const FFTA_PeakConfig* cfg,
                               float noiseFloor,
                               FFTA_Peak* peaks,
                               uint32_t* peakCountInOut)
{
    if (!magnitude || !cfg || !peaks || !peakCountInOut) return FFTA_ERR_NULL;
    if (spectrumLength == 0u) return FFTA_ERR_SIZE;

    uint32_t capacity = *peakCountInOut;
    if (capacity > cfg->maxPeaks) capacity = cfg->maxPeaks;
    if (capacity > FFTA_MAX_PEAKS) capacity = FFTA_MAX_PEAKS;
    *peakCountInOut = 0u;
    if (capacity == 0u) return FFTA_OK;

    const uint32_t start = (cfg->excludeDc && spectrumLength > 1u) ? 1u : 0u;
    const uint32_t minDistance = (cfg->minDistanceBins == 0u) ? 1u : cfg->minDistanceBins;

    if (cfg->method == FFTA_PEAK_MAX) {
        uint32_t maxBin = start;
        float maxAmp = magnitude[start];
        for (uint32_t k = start + 1u; k < spectrumLength; ++k) {
            if (magnitude[k] > maxAmp) {
                maxAmp = magnitude[k];
                maxBin = k;
            }
        }
        peaks[0] = make_peak(magnitude, phase, maxBin);
        *peakCountInOut = 1u;
        fill_frequencies(peaks, 1u, fftSize, samplingFrequency);
        return FFTA_OK;
    }

    float threshold = cfg->threshold;
    if (cfg->method == FFTA_PEAK_ADAPTIVE) {
        const float adaptive = noiseFloor * cfg->adaptiveMultiplier;
        if (adaptive > threshold) threshold = adaptive;
    }
    if (cfg->thresholdRelativeToMax > 0.0f) {
        /* One cheap pass to find the max, then a relative floor. Removes
         * hundreds of window-sidelobe candidates (the dominant cost of peak
         * detection on Cortex-M) while keeping peaks above the floor. */
        float maxMag = magnitude[start];
        for (uint32_t k = start + 1u; k < spectrumLength; ++k) {
            if (magnitude[k] > maxMag) maxMag = magnitude[k];
        }
        const float rel = cfg->thresholdRelativeToMax * maxMag;
        if (rel > threshold) threshold = rel;
    }

    for (uint32_t k = start; k < spectrumLength; ++k) {
        if (magnitude[k] <= threshold) continue;   /* < -> <= also skips exact
                                                      zeros cheaply */ 
        if (magnitude[k] == 0.0f) continue;

        if (cfg->method == FFTA_PEAK_LOCAL_MAXIMUM ||
            cfg->method == FFTA_PEAK_THRESHOLD ||
            cfg->method == FFTA_PEAK_ADAPTIVE) {
            if (!is_local_max(magnitude, spectrumLength, k)) continue;
        }

        if (too_close_to_selected(peaks, *peakCountInOut, k, minDistance)) continue;
        FFTA_Peak p = make_peak(magnitude, phase, k);
        insert_peak_sorted(peaks, peakCountInOut, capacity, p);
    }

    fill_frequencies(peaks, *peakCountInOut, fftSize, samplingFrequency);
    return FFTA_OK;
}
