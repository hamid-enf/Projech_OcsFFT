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

/* ---------------------------------------------------------------------
 * Direct complex transform (v3). In-place iterative radix-2, no heap,
 * no static state, re-entrant. `n` must be a power of two.
 *
 * These are backend-independent: they are the portable engine the
 * analytic-signal, cepstrum and spectrum-edit round-trip paths use.
 * ------------------------------------------------------------------ */
FFTA_Status FFTA_FftComplexF32(FFTA_Complex32* data, uint32_t n);

/* Full TWO-SIDED spectrum of a real block: spectrumOut must hold `length`
 * complex entries (not length/2+1). `scratch` is unused today and may be
 * NULL. */
FFTA_Status FFTA_ForwardRealF32(const float* timeInput,
                                FFTA_Complex32* spectrumOut,
                                uint32_t length,
                                float* scratch);

/* Real cepstrum - IFFT(log|FFT(x)|). Collapses a family of evenly
 * spaced sidebands into one peak at the quefrency 1/spacing; the
 * standard gear-mesh / modulated-carrier diagnostic. `work` holds
 * `length` complex entries. */
FFTA_Status FFTA_RealCepstrumF32(const float* timeInput,
                                 float* cepstrum,
                                 uint32_t length,
                                 FFTA_Complex32* work);

#ifdef __cplusplus
}
#endif

#endif /* FFTA_FFT_H */
