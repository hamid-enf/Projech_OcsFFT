#include "ffta_fft.h"
#include "ffta_math.h"
#include "ffta_spectrum.h"
#include <math.h>
#include <stddef.h>

static FFTA_Status ref_init(FFTA_FftBackendF32* backend, const FFTA_Config* cfg)
{
    (void)backend;
    return FFTA_ValidateConfig(cfg);
}

static FFTA_Status ref_forward_real(FFTA_FftBackendF32* backend,
                                    const float* timeInput,
                                    uint32_t length,
                                    FFTA_Complex32* spectrumOut,
                                    uint32_t spectrumLength)
{
    (void)backend;
    if (!timeInput || !spectrumOut) return FFTA_ERR_NULL;
    if (spectrumLength < FFTA_OneSidedLength(length)) return FFTA_ERR_SIZE;

    const uint32_t bins = FFTA_OneSidedLength(length);
    for (uint32_t k = 0; k < bins; ++k) {
        double re = 0.0;
        double im = 0.0;
        for (uint32_t n = 0; n < length; ++n) {
            const double angle = -2.0 * (double)FFTA_PI_F * (double)k * (double)n / (double)length;
            re += (double)timeInput[n] * cos(angle);
            im += (double)timeInput[n] * sin(angle);
        }
        spectrumOut[k].re = (float)re;
        spectrumOut[k].im = (float)im;
    }

    return FFTA_OK;
}

static FFTA_Status ref_inverse_real(FFTA_FftBackendF32* backend,
                                    const FFTA_Complex32* spectrumInput,
                                    uint32_t spectrumLength,
                                    float* timeOutput,
                                    uint32_t length)
{
    (void)backend;
    if (!spectrumInput || !timeOutput) return FFTA_ERR_NULL;
    if (spectrumLength < FFTA_OneSidedLength(length)) return FFTA_ERR_SIZE;

    /* One-sided real IFFT. Reconstructs conjugate bins implicitly. */
    const uint32_t half = length / 2u;
    for (uint32_t n = 0; n < length; ++n) {
        double x = (double)spectrumInput[0].re;

        for (uint32_t k = 1u; k < half; ++k) {
            const double angle = 2.0 * (double)FFTA_PI_F * (double)k * (double)n / (double)length;
            const double re = (double)spectrumInput[k].re;
            const double im = (double)spectrumInput[k].im;
            x += 2.0 * ((re * cos(angle)) - (im * sin(angle)));
        }

        if ((length % 2u) == 0u) {
            const double angle = (double)FFTA_PI_F * (double)n;
            x += (double)spectrumInput[half].re * cos(angle);
        } else {
            const uint32_t k = half;
            const double angle = 2.0 * (double)FFTA_PI_F * (double)k * (double)n / (double)length;
            const double re = (double)spectrumInput[k].re;
            const double im = (double)spectrumInput[k].im;
            x += 2.0 * ((re * cos(angle)) - (im * sin(angle)));
        }

        timeOutput[n] = (float)(x / (double)length);
    }

    return FFTA_OK;
}

FFTA_Status FFTA_BackendReferenceF32_Init(FFTA_FftBackendF32* backend,
                                          const FFTA_Config* cfg)
{
    if (!backend) return FFTA_ERR_NULL;
    FFTA_Status st = FFTA_ValidateConfig(cfg);
    if (st != FFTA_OK) return st;

    backend->init = ref_init;
    backend->forwardReal = ref_forward_real;
    backend->inverseReal = ref_inverse_real;
    backend->state = NULL;
    return FFTA_OK;
}
