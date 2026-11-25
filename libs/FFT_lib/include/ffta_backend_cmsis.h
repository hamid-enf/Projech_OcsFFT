#ifndef FFTA_BACKEND_CMSIS_H
#define FFTA_BACKEND_CMSIS_H

#include "ffta_status.h"
#include "ffta_fft.h"

#ifdef __cplusplus
extern "C" {
#endif

#ifdef FFTA_USE_CMSIS_DSP
#include "arm_math.h"

typedef struct {
    arm_rfft_fast_instance_f32 instance;
    /* Scratch supplied by the application/workMemory. The forward path
     * needs 2*fftSize floats: [ input copy ][ packed output ] (the CMSIS
     * CFFT is in-place AND its in/out pointers must not alias). The
     * inverse path uses the first fftSize floats as the packed input. */
    float* packed;
    uint32_t packedLength;
    uint32_t fftSize;
} FFTA_CmsisRfftF32State;

#define FFTA_CMSIS_RFFT_F32_STATE_BYTES ((uint32_t)sizeof(FFTA_CmsisRfftF32State))

FFTA_Status FFTA_BackendCmsisRfftF32_InitWithState(FFTA_FftBackendF32* backend,
                                                   const FFTA_Config* cfg,
                                                   FFTA_CmsisRfftF32State* state,
                                                   float* packedBuffer,
                                                   uint32_t packedLength);
#else
/* Placeholder type so application structs can be declared without CMSIS. */
typedef struct {
    uint32_t unavailable;
} FFTA_CmsisRfftF32State;

#define FFTA_CMSIS_RFFT_F32_STATE_BYTES ((uint32_t)sizeof(FFTA_CmsisRfftF32State))
#endif

#ifdef __cplusplus
}
#endif

#endif /* FFTA_BACKEND_CMSIS_H */
