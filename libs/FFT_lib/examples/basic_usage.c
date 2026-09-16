#include "fft_analyzer.h"
#include "ffta_spectrum.h"
#include <math.h>
#include <stdio.h>

#define N 256u
#define FS 48000.0f

static float input[N];
static float workTime[N];
static float workWindow[N];
static FFTA_Complex32 workSpectrum[N / 2u + 1u];
static float workMagnitude[N / 2u + 1u];
static float workPhase[N / 2u + 1u];

int main(void)
{
    for (uint32_t n = 0; n < N; ++n) {
        input[n] = 0.8f * sinf(2.0f * 3.14159265358979323846f * 1000.0f * (float)n / FS);
    }

    FFTA_Config cfg = FFTA_DefaultConfig(N, FS);
    cfg.window.type = FFTA_WINDOW_HANN;
    cfg.enableDcRemoval = true;
    cfg.enableWindow = true;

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

    printf("Fundamental: %.3f Hz, amplitude %.6f, phase %.6f rad\n",
           result.FundamentalFrequency, result.FundamentalAmplitude, result.FundamentalPhase);
    return 0;
}
