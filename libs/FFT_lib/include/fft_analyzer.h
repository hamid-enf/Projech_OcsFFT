#ifndef FFT_ANALYZER_H
#define FFT_ANALYZER_H

#include "ffta_config.h"
#include "ffta_types.h"
#include "ffta_status.h"
#include "ffta_fft.h"
#include "ffta_profiler.h"

#ifdef __cplusplus
extern "C" {
#endif

typedef struct {
    FFTA_Config config;
    FFTA_WorkBuffersF32 work;
    FFTA_FftBackendF32 backend;
    float coherentGain;
    float enbwBins;
    bool initialized;
    /* Per-stage timing, filled only when FFTA_ENABLE_STAGE_PROFILING=1.
     * DWT cycles on Cortex-M, nanoseconds on host. */
    FFTA_StageProfile stageProfile;
} FFTA_Context;

FFTA_Status FFTA_InitF32(FFTA_Context* ctx,
                         const FFTA_Config* cfg,
                         const FFTA_WorkBuffersF32* work);

/* Prints library version + effective build options (CMSIS, FAST_ATAN2,
 * STAGE_PROFILING, VECTOR_OPS, FAST_F32_ACCUM). Use it to verify that the
 * expected code is really compiled in (stale-copy / stale-object check). */
void FFTA_PrintBuildInfo(void);

FFTA_Status FFTA_ResetF32(FFTA_Context* ctx);

FFTA_Status FFTA_ProcessF32(FFTA_Context* ctx,
                            const float* input,
                            uint32_t length,
                            FFTA_Result* result);

FFTA_Status FFTA_InverseF32(FFTA_Context* ctx,
                            FFTA_Complex32* spectrumInput,
                            uint32_t spectrumLength,
                            float* timeOutput,
                            uint32_t outputLength,
                            bool enforceRealOutputConstraints);

FFTA_Status FFTA_ApplyMaskF32(FFTA_Complex32* spectrum,
                              const float* mask,
                              uint32_t length);

const float* FFTA_GetMagnitudeF32(const FFTA_Context* ctx);
const float* FFTA_GetPhaseF32(const FFTA_Context* ctx);
const FFTA_Complex32* FFTA_GetSpectrumF32(const FFTA_Context* ctx);
uint32_t FFTA_GetSpectrumLengthF32(const FFTA_Context* ctx);

#ifdef __cplusplus
}
#endif

#endif /* FFT_ANALYZER_H */
