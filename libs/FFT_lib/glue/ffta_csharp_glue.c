/* =====================================================================
 * ENF OcsFFT — FFTA C# glue (P/Invoke surface)
 * ---------------------------------------------------------------------
 * A thin flat API over the FFTA pipeline so the C# side never marshals
 * FFTA's large structs by value. Everything is blittable: handles,
 * primitives, and flat float arrays. Compiled together with the FFTA
 * sources into Enf.Ffta.dll by build/windows/build-ffta-dll.bat.
 *
 * Semantics match the C# mirror engine (stage 5.1/5.2):
 *   - no DC removal, no detrend (DC is measured, never removed);
 *   - no sub-bin interpolation; harmonics at exact bins (width 0);
 *   - PEAK amplitude unit, coherent-gain corrected, single sided.
 * ===================================================================== */

#include <stdlib.h>
#include <string.h>
#include <stdint.h>
#include "fft_analyzer.h"
#include "ffta_memory.h"

typedef struct {
    FFTA_Context ctx;
    FFTA_Result result;
    FFTA_WorkBuffersF32 work;
    uint32_t fftSize;
} FftaCsHandle;

int FftaCs_Probe(void)
{
    return 0x41465446; /* "AFFT" */
}

void* FftaCs_Create(uint32_t fftSize, float samplingFrequency, int windowType)
{
    if (fftSize < 2u || (fftSize & (fftSize - 1u)) != 0u) return NULL;

    FftaCsHandle* h = (FftaCsHandle*)calloc(1, sizeof(FftaCsHandle));
    if (!h) return NULL;

    FFTA_MemoryPlanF32 plan;
    if (FFTA_GetMemoryPlanF32(fftSize, 1, &plan) != FFTA_OK) { free(h); return NULL; }

    h->work.time = (float*)malloc(plan.timeBytes);
    h->work.window = (float*)malloc(plan.windowBytes);
    h->work.spectrum = (FFTA_Complex32*)malloc(plan.spectrumBytes);
    h->work.magnitude = (float*)malloc(plan.magnitudeBytes);
    h->work.phase = (float*)malloc(plan.phaseBytes);
    if (!h->work.time || !h->work.window || !h->work.spectrum ||
        !h->work.magnitude || !h->work.phase) {
        free(h->work.time); free(h->work.window); free(h->work.spectrum);
        free(h->work.magnitude); free(h->work.phase); free(h);
        return NULL;
    }
    h->work.timeLength = fftSize;
    h->work.windowLength = fftSize;
    h->work.spectrumLength = fftSize / 2u + 1u;
    h->work.magnitudeLength = fftSize / 2u + 1u;
    h->work.phaseLength = fftSize / 2u + 1u;

    FFTA_Config cfg = FFTA_DefaultConfig(fftSize, samplingFrequency);
    cfg.window.type = (FFTA_WindowType)windowType;
    cfg.enableDcRemoval = 0;
    cfg.enableDetrend = 0;
    cfg.enablePhase = 0;
    cfg.enablePeakInterpolation = 0;
    cfg.interpolation.method = FFTA_INTERP_NONE;
    cfg.harmonic.searchWidthBins = 0;
    cfg.harmonic.maxHarmonics = 8;
    cfg.peak.method = FFTA_PEAK_MAX;

    if (FFTA_InitF32(&h->ctx, &cfg, &h->work) != FFTA_OK) {
        free(h->work.time); free(h->work.window); free(h->work.spectrum);
        free(h->work.magnitude); free(h->work.phase); free(h);
        return NULL;
    }
    h->fftSize = fftSize;
    return h;
}

void FftaCs_Destroy(void* handle)
{
    FftaCsHandle* h = (FftaCsHandle*)handle;
    if (!h) return;
    free(h->work.time); free(h->work.window); free(h->work.spectrum);
    free(h->work.magnitude); free(h->work.phase);
    free(h);
}

int FftaCs_Process(void* handle, const float* input, uint32_t length)
{
    FftaCsHandle* h = (FftaCsHandle*)handle;
    if (!h || !input) return -1;
    if (length != h->fftSize) return -2;
    return (int)FFTA_ProcessF32(&h->ctx, input, length, &h->result);
}

int FftaCs_Bins(void* handle)
{
    FftaCsHandle* h = (FftaCsHandle*)handle;
    if (!h) return -1;
    return (int)(h->fftSize / 2u + 1u);
}

int FftaCs_GetSpectrum(void* handle, float* re, float* im, int capacity)
{
    FftaCsHandle* h = (FftaCsHandle*)handle;
    if (!h || !re || !im) return -1;
    const uint32_t bins = h->fftSize / 2u + 1u;
    if ((uint32_t)capacity < bins) return -2;
    const FFTA_Complex32* s = FFTA_GetSpectrumF32(&h->ctx);
    for (uint32_t k = 0; k < bins; ++k) {
        re[k] = s[k].re;
        im[k] = s[k].im;
    }
    return (int)bins;
}

int FftaCs_GetMagnitude(void* handle, float* magnitude, int capacity)
{
    FftaCsHandle* h = (FftaCsHandle*)handle;
    if (!h || !magnitude) return -1;
    const uint32_t bins = h->fftSize / 2u + 1u;
    if ((uint32_t)capacity < bins) return -2;
    const float* m = FFTA_GetMagnitudeF32(&h->ctx);
    memcpy(magnitude, m, bins * sizeof(float));
    return (int)bins;
}

float FftaCs_FundamentalHz(void* handle)
{
    FftaCsHandle* h = (FftaCsHandle*)handle;
    return h ? h->result.FundamentalFrequency : 0.0f;
}

float FftaCs_FundamentalAmplitude(void* handle)
{
    FftaCsHandle* h = (FftaCsHandle*)handle;
    return h ? h->result.FundamentalAmplitude : 0.0f;
}

float FftaCs_ThdPercent(void* handle)
{
    FftaCsHandle* h = (FftaCsHandle*)handle;
    return h ? h->result.THDPercent : 0.0f;
}

float FftaCs_CoherentGain(void* handle)
{
    FftaCsHandle* h = (FftaCsHandle*)handle;
    return h ? h->ctx.coherentGain : 0.0f;
}

int FftaCs_Inverse(void* handle, const float* re, const float* im, int bins,
                   float* timeOutput, int outputLength)
{
    FftaCsHandle* h = (FftaCsHandle*)handle;
    if (!h || !re || !im || !timeOutput) return -1;
    const uint32_t need = h->fftSize / 2u + 1u;
    if ((uint32_t)bins < need || (uint32_t)outputLength < h->fftSize) return -2;

    FFTA_Complex32* tmp = (FFTA_Complex32*)malloc(need * sizeof(FFTA_Complex32));
    if (!tmp) return -3;
    for (uint32_t k = 0; k < need; ++k) {
        tmp[k].re = re[k];
        tmp[k].im = im[k];
    }
    FFTA_Status st = FFTA_InverseF32(&h->ctx, tmp, need, timeOutput,
                                     h->fftSize, 1);
    free(tmp);
    return (int)st;
}

int FftaCs_ApplyMask(float* re, float* im, const float* mask, int bins)
{
    if (!re || !im || !mask || bins < 1) return -1;
    FFTA_Complex32* tmp = (FFTA_Complex32*)malloc((size_t)bins * sizeof(FFTA_Complex32));
    if (!tmp) return -3;
    for (int k = 0; k < bins; ++k) {
        tmp[k].re = re[k];
        tmp[k].im = im[k];
    }
    FFTA_Status st = FFTA_ApplyMaskF32(tmp, mask, (uint32_t)bins);
    if (st == FFTA_OK) {
        for (int k = 0; k < bins; ++k) {
            re[k] = tmp[k].re;
            im[k] = tmp[k].im;
        }
    }
    free(tmp);
    return (int)st;
}
