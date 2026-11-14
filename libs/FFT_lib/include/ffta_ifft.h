#ifndef FFTA_IFFT_H
#define FFTA_IFFT_H

#include "ffta_status.h"
#include "ffta_fft.h"
#include "ffta_mask.h"

#ifdef __cplusplus
extern "C" {
#endif

FFTA_Status FFTA_IFFTRealF32(FFTA_FftBackendF32* backend,
                             FFTA_Complex32* oneSidedSpectrum,
                             uint32_t spectrumLength,
                             uint32_t fftSize,
                             float* timeOutput,
                             uint32_t outputLength,
                             bool enforceRealOutputConstraints);

/* ---------------------------------------------------------------------
 * COMPLEX inverse transform (v3) - the gap that made it impossible to
 * round-trip an edited spectrum or build an analytic signal.
 * In place over `n` complex bins, scaled by 1/n. No backend needed.
 * ------------------------------------------------------------------ */
FFTA_Status FFTA_InverseComplexF32(FFTA_Complex32* data, uint32_t n);

/* Inverse a FULL two-sided complex spectrum and keep the real part.
 * Destroys `spectrum`. Pairs with FFTA_ForwardRealF32. */
FFTA_Status FFTA_InverseRealFromComplexF32(FFTA_Complex32* spectrum,
                                           float* timeOutput,
                                           uint32_t length);

#ifdef __cplusplus
}
#endif

#endif /* FFTA_IFFT_H */
