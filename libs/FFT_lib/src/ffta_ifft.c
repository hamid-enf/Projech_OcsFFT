#include "ffta_ifft.h"
#include "ffta_spectrum.h"

FFTA_Status FFTA_IFFTRealF32(FFTA_FftBackendF32* backend,
                             FFTA_Complex32* oneSidedSpectrum,
                             uint32_t spectrumLength,
                             uint32_t fftSize,
                             float* timeOutput,
                             uint32_t outputLength,
                             bool enforceRealOutputConstraints)
{
    if (!backend || !oneSidedSpectrum || !timeOutput) return FFTA_ERR_NULL;
    if (!backend->inverseReal) return FFTA_ERR_UNSUPPORTED;
    if (outputLength < fftSize || spectrumLength < FFTA_OneSidedLength(fftSize)) return FFTA_ERR_SIZE;
    if (enforceRealOutputConstraints) {
        FFTA_Status st = FFTA_EnforceOneSidedRealIfftF32(oneSidedSpectrum, spectrumLength, fftSize);
        if (st != FFTA_OK) return st;
    }
    return backend->inverseReal(backend, oneSidedSpectrum, spectrumLength, timeOutput, fftSize);
}
