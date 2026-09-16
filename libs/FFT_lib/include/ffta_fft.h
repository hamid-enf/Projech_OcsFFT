#ifndef FFTA_FFT_H
#define FFTA_FFT_H

#include <stdint.h>
#include "ffta_types.h"
#include "ffta_config.h"
#include "ffta_status.h"

#ifdef __cplusplus
extern "C" {
#endif

typedef struct FFTA_FftBackendF32 {
    FFTA_Status (*init)(struct FFTA_FftBackendF32* backend, const FFTA_Config* cfg);
    FFTA_Status (*forwardReal)(struct FFTA_FftBackendF32* backend,
                               const float* timeInput,
                               uint32_t length,
                               FFTA_Complex32* spectrumOut,
                               uint32_t spectrumLength);
    FFTA_Status (*inverseReal)(struct FFTA_FftBackendF32* backend,
                               const FFTA_Complex32* spectrumInput,
                               uint32_t spectrumLength,
                               float* timeOutput,
                               uint32_t length);
    void* state;
} FFTA_FftBackendF32;

FFTA_Status FFTA_BackendReferenceF32_Init(FFTA_FftBackendF32* backend,
                                          const FFTA_Config* cfg);

#ifdef __cplusplus
}
#endif

#endif /* FFTA_FFT_H */
