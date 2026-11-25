#include "ffta_harmonic.h"
#include "ffta_spectrum.h"
#include <math.h>

float FFTA_AliasFrequencyF32(float frequency, float samplingFrequency)
{
    if (samplingFrequency <= 0.0f) return 0.0f;
    float f = fmodf(frequency, samplingFrequency);
    if (f < 0.0f) f += samplingFrequency;
    if (f > samplingFrequency * 0.5f) f = samplingFrequency - f;
    return fabsf(f);
}

FFTA_Status FFTA_HarmonicExtractF32(const float* magnitude,
                                    const float* phase,
                                    uint32_t spectrumLength,
                                    uint32_t fftSize,
                                    float samplingFrequency,
                                    float fundamentalFrequency,
                                    const FFTA_HarmonicConfig* cfg,
                                    FFTA_Harmonic* harmonics,
                                    uint32_t* harmonicCountInOut)
{
    if (!magnitude || !cfg || !harmonics || !harmonicCountInOut) return FFTA_ERR_NULL;
    if (spectrumLength == 0u) return FFTA_ERR_SIZE;

    uint32_t capacity = *harmonicCountInOut;
    if (capacity > cfg->maxHarmonics) capacity = cfg->maxHarmonics;
    if (capacity > FFTA_MAX_HARMONICS) capacity = FFTA_MAX_HARMONICS;
    *harmonicCountInOut = 0u;

    if (fundamentalFrequency <= 0.0f || capacity == 0u) return FFTA_OK;

    const float nyquist = samplingFrequency * 0.5f;
    const float df = samplingFrequency / (float)fftSize;

    for (uint32_t order = 1u; order <= capacity; ++order) {
        float target = fundamentalFrequency * (float)order;
        bool found = true;
        float searchFreq = target;

        if (target > nyquist) {
            if (cfg->enableAliasing) searchFreq = FFTA_AliasFrequencyF32(target, samplingFrequency);
            else found = false;
        }

        FFTA_Harmonic h;
        h.order = order;
        h.frequency = searchFreq;
        h.amplitudePeak = 0.0f;
        h.amplitudeRms = 0.0f;
        h.phaseRad = 0.0f;
        h.found = false;

        if (found) {
            int32_t center = (int32_t)lroundf(searchFreq / df);
            int32_t lo = center - (int32_t)cfg->searchWidthBins;
            int32_t hi = center + (int32_t)cfg->searchWidthBins;
            if (lo < 0) lo = 0;
            if (hi >= (int32_t)spectrumLength) hi = (int32_t)spectrumLength - 1;

            if (lo <= hi) {
                uint32_t best = (uint32_t)lo;
                float bestAmp = magnitude[best];
                for (int32_t b = lo + 1; b <= hi; ++b) {
                    if (magnitude[(uint32_t)b] > bestAmp) {
                        bestAmp = magnitude[(uint32_t)b];
                        best = (uint32_t)b;
                    }
                }
                h.frequency = FFTA_BinToFrequency(best, fftSize, samplingFrequency);
                h.amplitudePeak = bestAmp;
                h.amplitudeRms = (best == 0u) ? bestAmp : bestAmp * 0.7071067811865475f;
                h.phaseRad = phase ? phase[best] : 0.0f;
                h.found = true;
            }
        }

        harmonics[*harmonicCountInOut] = h;
        (*harmonicCountInOut)++;
    }

    return FFTA_OK;
}
