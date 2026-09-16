#ifndef FFTA_IFFT_H
#define FFTA_IFFT_H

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

#ifdef __cplusplus
}
#endif

#endif /* FFTA_IFFT_H */
