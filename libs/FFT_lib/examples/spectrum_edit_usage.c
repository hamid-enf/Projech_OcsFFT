#include "fft_analyzer.h"
#include "ffta_spectrum_edit.h"
#include <math.h>
#include <stdio.h>

#define N 256u
#define FS 48000.0f

static float input[N];
static float reconstructed[N];
static float workTime[N];
static float workWindow[N];
static FFTA_Complex32 workSpectrum[N / 2u + 1u];
static FFTA_Complex32 editedSpectrum[N / 2u + 1u];
static float workMagnitude[N / 2u + 1u];
static float workPhase[N / 2u + 1u];

int main(void)
{
    const uint32_t k1 = 8u;
    const uint32_t k2 = 32u;
    for (uint32_t n = 0; n < N; ++n) {
        input[n] = sinf(2.0f * 3.14159265358979323846f * (float)k1 * (float)n / (float)N)
                 + 0.25f * sinf(2.0f * 3.14159265358979323846f * (float)k2 * (float)n / (float)N);
    }

    FFTA_Config cfg = FFTA_DefaultConfig(N, FS);
    cfg.window.type = FFTA_WINDOW_RECTANGULAR;
    cfg.enableDcRemoval = false;
    cfg.enableWindow = false;
    cfg.enablePeakInterpolation = false;

    FFTA_WorkBuffersF32 work = {
        .time = workTime,
        .window = workWindow,
        .spectrum = workSpectrum,
        .magnitude = workMagnitude,
        .phase = workPhase,
        .timeLength = N,
        .windowLength = N,
        .spectrumLength = N / 2u + 1u,
        .magnitudeLength = N / 2u + 1u,
        .phaseLength = N / 2u + 1u
    };

    FFTA_Context ctx;
    FFTA_Result result;
    if (FFTA_InitF32(&ctx, &cfg, &work) != FFTA_OK) return 1;
    if (FFTA_ProcessF32(&ctx, input, N, &result) != FFTA_OK) return 2;

    for (uint32_t k = 0; k < N / 2u + 1u; ++k) editedSpectrum[k] = workSpectrum[k];
    const uint32_t deleteBins[] = { k2 };
    FFTA_DeleteBinsF32(editedSpectrum, N / 2u + 1u, deleteBins, 1u, 0u);
    FFTA_InverseF32(&ctx, editedSpectrum, N / 2u + 1u, reconstructed, N, true);

    printf("Deleted bin %lu and reconstructed real signal. First sample: %.6f\n",
           (unsigned long)k2, reconstructed[0]);
    return 0;
}
