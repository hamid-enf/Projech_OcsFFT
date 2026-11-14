#include "fft_analyzer.h"
#include "ffta_preprocess.h"
#include "ffta_window.h"
#include "ffta_spectrum.h"
#include "ffta_noise.h"
#include "ffta_peak.h"
#include "ffta_interpolation.h"
#include "ffta_harmonic.h"
#include "ffta_metrics.h"
#include "ffta_ifft.h"
#include "ffta_mask.h"
#include "ffta_math.h"
#include "ffta_opt.h"
#ifdef FFTA_USE_CMSIS_DSP
#include "ffta_backend_cmsis.h"
#endif
#include <string.h>
#include <math.h>
#include <stdio.h>

static void ffta_zero_result(FFTA_Result* result)
{
    if (result) {
        memset(result, 0, sizeof(*result));
    }
}

static FFTA_Status ffta_validate_work(const FFTA_Config* cfg, const FFTA_WorkBuffersF32* work)
{
    if (!cfg || !work) return FFTA_ERR_NULL;
    const uint32_t N = cfg->fftSize;
    const uint32_t bins = FFTA_OneSidedLength(N);

    if (!work->time || !work->window || !work->spectrum || !work->magnitude) return FFTA_ERR_NULL;
    if (cfg->enablePhase && !work->phase) return FFTA_ERR_NULL;
    if (work->timeLength < N || work->windowLength < N) return FFTA_ERR_SIZE;
    if (work->spectrumLength < bins || work->magnitudeLength < bins) return FFTA_ERR_SIZE;
    if (cfg->enablePhase && work->phaseLength < bins) return FFTA_ERR_SIZE;
    return FFTA_OK;
}

void FFTA_PrintBuildInfo(void)
{
    printf("FFTA lib version  : %s\n", FFTA_LIB_VERSION);
#if defined(FFTA_USE_CMSIS_DSP) && (FFTA_USE_CMSIS_DSP == 1)
    printf("CMSIS-DSP         : ON\n");
#else
    printf("CMSIS-DSP         : OFF\n");
#endif
#if FFTA_USE_CMSIS_FAST_ATAN2
    printf("FAST_ATAN2        : ON\n");
#else
    printf("FAST_ATAN2        : OFF\n");
#endif
#if FFTA_ENABLE_STAGE_PROFILING
    printf("STAGE_PROFILING   : ON\n");
#else
    printf("STAGE_PROFILING   : OFF\n");
#endif
#if FFTA_USE_CMSIS_VECTOR_OPS
    printf("VECTOR_OPS        : ON\n");
#else
    printf("VECTOR_OPS        : OFF\n");
#endif
#if FFTA_USE_FAST_F32_ACCUM
    printf("FAST_F32_ACCUM    : ON\n");
#else
    printf("FAST_F32_ACCUM    : OFF\n");
#endif
}

FFTA_Status FFTA_InitF32(FFTA_Context* ctx,
                         const FFTA_Config* cfg,
                         const FFTA_WorkBuffersF32* work)
{
    if (!ctx || !cfg || !work) return FFTA_ERR_NULL;

    FFTA_Status st = FFTA_ValidateConfig(cfg);
    if (st != FFTA_OK) return st;

    st = ffta_validate_work(cfg, work);
    if (st != FFTA_OK) return st;

    memset(ctx, 0, sizeof(*ctx));
    ctx->config = *cfg;
    ctx->work = *work;

    if (ctx->config.enableWindow) {
        st = FFTA_CreateWindowF32(&ctx->config.window, ctx->work.window, ctx->config.fftSize,
                                  &ctx->coherentGain, &ctx->enbwBins);
    } else {
        FFTA_WindowConfig rectangular = ctx->config.window;
        rectangular.type = FFTA_WINDOW_RECTANGULAR;
        st = FFTA_CreateWindowF32(&rectangular, ctx->work.window, ctx->config.fftSize,
                                  &ctx->coherentGain, &ctx->enbwBins);
    }
    if (st != FFTA_OK) return st;

    if (ctx->config.backend == FFTA_BACKEND_NATIVE_FAST) {
#ifdef FFTA_USE_CMSIS_DSP
        if (!ctx->work.backendScratch || !ctx->work.backendState) return FFTA_ERR_NO_MEMORY;
        if (ctx->work.backendScratchLength < 2u * ctx->config.fftSize) return FFTA_ERR_SIZE;   /* stage 5.6: CMSIS fwd needs 2N (in-place + non-aliasing) */
        if (ctx->work.backendStateBytes < FFTA_CMSIS_RFFT_F32_STATE_BYTES) return FFTA_ERR_SIZE;
        st = FFTA_BackendCmsisRfftF32_InitWithState(&ctx->backend,
                                                    &ctx->config,
                                                    (FFTA_CmsisRfftF32State*)ctx->work.backendState,
                                                    ctx->work.backendScratch,
                                                    ctx->work.backendScratchLength);
        if (st != FFTA_OK) return st;
#else
        /* Host/development fallback when CMSIS-DSP is not compiled in.
         * Production STM32 builds should define FFTA_USE_CMSIS_DSP and provide
         * backendScratch/backendState in work buffers.
         */
        st = FFTA_BackendReferenceF32_Init(&ctx->backend, &ctx->config);
        if (st != FFTA_OK) return st;
#endif
    } else {
        st = FFTA_BackendReferenceF32_Init(&ctx->backend, &ctx->config);
        if (st != FFTA_OK) return st;
    }

    if (ctx->backend.init) {
        st = ctx->backend.init(&ctx->backend, &ctx->config);
        if (st != FFTA_OK) return st;
    }

    ctx->initialized = true;
    return FFTA_OK;
}

FFTA_Status FFTA_ResetF32(FFTA_Context* ctx)
{
    if (!ctx) return FFTA_ERR_NULL;
    if (!ctx->initialized) return FFTA_ERR_NOT_INITIALIZED;

    const uint32_t N = ctx->config.fftSize;
    const uint32_t bins = FFTA_OneSidedLength(N);
    for (uint32_t i = 0; i < N; ++i) ctx->work.time[i] = 0.0f;
    for (uint32_t k = 0; k < bins; ++k) {
        ctx->work.spectrum[k].re = 0.0f;
        ctx->work.spectrum[k].im = 0.0f;
        ctx->work.magnitude[k] = 0.0f;
        if (ctx->work.phase) ctx->work.phase[k] = 0.0f;
    }
    return FFTA_OK;
}

FFTA_Status FFTA_ProcessF32(FFTA_Context* ctx,
                            const float* input,
                            uint32_t length,
                            FFTA_Result* result)
{
    if (!ctx || !input || !result) return FFTA_ERR_NULL;
    if (!ctx->initialized) return FFTA_ERR_NOT_INITIALIZED;
    if (length != ctx->config.fftSize) return FFTA_ERR_SIZE;

#if FFTA_ENABLE_STAGE_PROFILING
    const uint64_t profT0 = FFTA_ProfilerTicks64();
    uint64_t profLast = profT0;
/* R691 m-3: FFTA_ProfilerDelta64, never `-`. On ARM these ticks are a
 * zero-extended 32-bit DWT counter and a bare subtraction across the
 * wrap reports ~2^64 for a sub-microsecond stage. */
#define FFTA_PROF_MARK(field) \
    do { uint64_t _now = FFTA_ProfilerTicks64(); ctx->stageProfile.field = FFTA_ProfilerDelta64(profLast, _now); profLast = _now; } while (0)
#else
#define FFTA_PROF_MARK(field) do { } while (0)
#endif

    ffta_zero_result(result);
    const uint32_t N = ctx->config.fftSize;
    const uint32_t bins = FFTA_OneSidedLength(N);

    FFTA_Status st = FFTA_CopyF32(input, ctx->work.time, N);
    if (st != FFTA_OK) return st;
    FFTA_PROF_MARK(copyTicks);

    if (ctx->config.enableDcRemoval) {
        st = FFTA_RemoveDcF32(ctx->work.time, N, NULL);
        if (st != FFTA_OK) return st;
        FFTA_PROF_MARK(dcRemovalTicks);
    }

    if (ctx->config.enableDetrend) {
        st = FFTA_DetrendLinearF32(ctx->work.time, N, NULL, NULL);
        if (st != FFTA_OK) return st;
        FFTA_PROF_MARK(detrendTicks);
    }

    if (ctx->config.enableWindow) {
        st = FFTA_ApplyWindowF32(ctx->work.time, ctx->work.window, N);
        if (st != FFTA_OK) return st;
        FFTA_PROF_MARK(windowTicks);
    }

    st = ctx->backend.forwardReal(&ctx->backend, ctx->work.time, N, ctx->work.spectrum, ctx->work.spectrumLength);
    if (st != FFTA_OK) return st;
    FFTA_PROF_MARK(fftTicks);

    st = FFTA_ComputeMagnitudeF32(ctx->work.spectrum, ctx->work.magnitude, bins);
    if (st != FFTA_OK) return st;
    FFTA_PROF_MARK(magnitudeTicks);

    const bool fullPhase = ctx->config.enablePhase && !ctx->config.phaseOnlyOnPeaks;
    if (fullPhase) {
        st = FFTA_ComputePhaseF32(ctx->work.spectrum, ctx->work.phase, bins);
        if (st != FFTA_OK) return st;
        FFTA_PROF_MARK(phaseTicks);
    } else if (ctx->work.phase) {
        for (uint32_t k = 0; k < bins; ++k) ctx->work.phase[k] = 0.0f;
        FFTA_PROF_MARK(phaseTicks);
    }

    const float* phaseForAnalysis = fullPhase ? ctx->work.phase : NULL;

    if (ctx->config.amplitudeUnit != FFTA_AMPLITUDE_RAW) {
        const float cg = ctx->config.enableCoherentGainCorrection ? ctx->coherentGain : 1.0f;
        st = FFTA_NormalizeOneSidedAmplitudeF32(ctx->work.magnitude, N, cg, ctx->config.amplitudeUnit);
        if (st != FFTA_OK) return st;
        FFTA_PROF_MARK(normalizeTicks);
    }

    result->WindowType = ctx->config.window.type;
    result->SamplingFrequency = ctx->config.samplingFrequency;
    result->FFTSize = N;

    float noiseFloor = 0.0f;
    if (ctx->config.enableNoiseFloor) {
        st = FFTA_EstimateNoiseFloorMeanF32(ctx->work.magnitude, bins, NULL, &noiseFloor);
        if (st != FFTA_OK) return st;
        result->NoiseFloor = noiseFloor;
        FFTA_PROF_MARK(noiseFloorTicks);
    }

    if (ctx->config.enablePeakDetection) {
        uint32_t capacity = FFTA_MAX_PEAKS;
        st = FFTA_PeakDetectF32(ctx->work.magnitude, phaseForAnalysis, bins, N,
                                ctx->config.samplingFrequency, &ctx->config.peak,
                                noiseFloor, result->Peaks, &capacity);
        if (st != FFTA_OK) return st;
        result->PeakCount = capacity;
    } else {
        uint32_t maxBin = 0u;
        float maxAmp = ctx->work.magnitude[0];
        for (uint32_t k = 1u; k < bins; ++k) {
            if (ctx->work.magnitude[k] > maxAmp) {
                maxAmp = ctx->work.magnitude[k];
                maxBin = k;
            }
        }
        result->Peaks[0].frequency = FFTA_BinToFrequency(maxBin, N, ctx->config.samplingFrequency);
        result->Peaks[0].amplitudePeak = maxAmp;
        result->Peaks[0].amplitudeRms = (maxBin == 0u) ? maxAmp : maxAmp * 0.7071067811865475f;
        result->Peaks[0].phaseRad = phaseForAnalysis ? phaseForAnalysis[maxBin] : 0.0f;
        result->Peaks[0].binIndex = maxBin;
        result->Peaks[0].interpolatedBin = (float)maxBin;
        result->PeakCount = 1u;
    }
    FFTA_PROF_MARK(peakDetectTicks);

    if (ctx->config.enablePeakInterpolation && result->PeakCount > 0u) {
        st = FFTA_InterpolatePeaksF32(ctx->work.spectrum, ctx->work.magnitude, bins, N,
                                      ctx->config.samplingFrequency, &ctx->config.interpolation,
                                      result->Peaks, result->PeakCount);
        if (st != FFTA_OK) return st;
        FFTA_PROF_MARK(peakInterpTicks);
    }

    if (result->PeakCount > 0u) {
        result->FundamentalFrequency = result->Peaks[0].frequency;
        result->FundamentalAmplitude = result->Peaks[0].amplitudePeak;
        result->FundamentalPhase = result->Peaks[0].phaseRad;
    }

    if (ctx->config.enableHarmonicExtraction && result->FundamentalFrequency > 0.0f) {
        uint32_t hcap = ctx->config.harmonic.maxHarmonics;
        if (hcap > FFTA_MAX_HARMONICS) hcap = FFTA_MAX_HARMONICS;
        st = FFTA_HarmonicExtractF32(ctx->work.magnitude, phaseForAnalysis, bins, N,
                                     ctx->config.samplingFrequency, result->FundamentalFrequency,
                                     &ctx->config.harmonic, result->Harmonics, &hcap);
        if (st != FFTA_OK) return st;
        result->HarmonicCount = hcap;
        FFTA_PROF_MARK(harmonicTicks);
    }

    /* phaseOnlyOnPeaks: compute phase lazily only at detected peak bins and
     * found harmonic bins instead of the whole array (~2048 atan2 saved).
     * Numerically identical to the full-array result at those bins. */
    if (ctx->config.enablePhase && ctx->config.phaseOnlyOnPeaks && !fullPhase) {
        float* phaseOut = ctx->work.phase;
        for (uint32_t i = 0u; i < result->PeakCount; ++i) {
            const uint32_t k = result->Peaks[i].binIndex;
            if (k < bins) {
                const float ph = FFTA_ComplexPhaseF32(ctx->work.spectrum[k]);
                result->Peaks[i].phaseRad = ph;
                if (phaseOut) phaseOut[k] = ph;
            }
        }
        /* FundamentalPhase was copied from Peaks[0] before the lazy fill. */
        if (result->PeakCount > 0u) result->FundamentalPhase = result->Peaks[0].phaseRad;
        if (ctx->config.enableHarmonicExtraction) {
            const float df = ctx->config.samplingFrequency / (float)N;
            for (uint32_t i = 0u; i < result->HarmonicCount; ++i) {
                FFTA_Harmonic* h = &result->Harmonics[i];
                if (!h->found) continue;
                const uint32_t k = (uint32_t)lroundf(h->frequency / df);
                if (k < bins) {
                    const float ph = FFTA_ComplexPhaseF32(ctx->work.spectrum[k]);
                    h->phaseRad = ph;
                    if (phaseOut) phaseOut[k] = ph;
                }
            }
        }
        FFTA_PROF_MARK(phaseTicks);
    }

    if (ctx->config.enableMetrics && result->FundamentalAmplitude > 0.0f) {
        st = FFTA_ComputeMetricsF32(input, length, ctx->work.magnitude, bins,
                                    &ctx->config.metrics, result);
        if (st != FFTA_OK) return st;
        FFTA_PROF_MARK(metricsTicks);
    }

#if FFTA_ENABLE_STAGE_PROFILING
    ctx->stageProfile.totalTicks =
        FFTA_ProfilerDelta64(profT0, FFTA_ProfilerTicks64());
#undef FFTA_PROF_MARK
#endif

    return FFTA_OK;
}

FFTA_Status FFTA_InverseF32(FFTA_Context* ctx,
                            FFTA_Complex32* spectrumInput,
                            uint32_t spectrumLength,
                            float* timeOutput,
                            uint32_t outputLength,
                            bool enforceRealOutputConstraints)
{
    if (!ctx || !spectrumInput || !timeOutput) return FFTA_ERR_NULL;
    if (!ctx->initialized) return FFTA_ERR_NOT_INITIALIZED;
    return FFTA_IFFTRealF32(&ctx->backend, spectrumInput, spectrumLength,
                            ctx->config.fftSize, timeOutput, outputLength,
                            enforceRealOutputConstraints);
}

FFTA_Status FFTA_ApplyMaskF32(FFTA_Complex32* spectrum,
                              const float* mask,
                              uint32_t length)
{
    return FFTA_ApplyRealMaskF32(spectrum, mask, length);
}

const float* FFTA_GetMagnitudeF32(const FFTA_Context* ctx)
{
    return (ctx && ctx->initialized) ? ctx->work.magnitude : NULL;
}

const float* FFTA_GetPhaseF32(const FFTA_Context* ctx)
{
    return (ctx && ctx->initialized) ? ctx->work.phase : NULL;
}

const FFTA_Complex32* FFTA_GetSpectrumF32(const FFTA_Context* ctx)
{
    return (ctx && ctx->initialized) ? ctx->work.spectrum : NULL;
}

uint32_t FFTA_GetSpectrumLengthF32(const FFTA_Context* ctx)
{
    return (ctx && ctx->initialized) ? FFTA_OneSidedLength(ctx->config.fftSize) : 0u;
}
