#include "fft_analyzer.h"
#include "ffta_export.h"
#include "ffta_spectrum.h"
#include <math.h>
#include <stdio.h>

#define N 128u
#define FS 8000.0f

static float input[N];
static float freq[N / 2u + 1u];
static float workTime[N];
static float workWindow[N];
static FFTA_Complex32 workSpectrum[N / 2u + 1u];
static float workMagnitude[N / 2u + 1u];
static float workPhase[N / 2u + 1u];

static FFTA_Status stdout_write(const char* data, uint32_t length, void* user)
{
    (void)user;
    return (fwrite(data, 1u, length, stdout) == length) ? FFTA_OK : FFTA_ERR_NUMERIC;
}

int main(void)
{
    for (uint32_t n = 0; n < N; ++n) {
        input[n] = 0.5f * sinf(2.0f * 3.14159265358979323846f * 1000.0f * (float)n / FS);
    }

    FFTA_Config cfg = FFTA_DefaultConfig(N, FS);
    cfg.window.type = FFTA_WINDOW_RECTANGULAR;
    cfg.enableDcRemoval = false;
    cfg.enableWindow = false;
    cfg.harmonic.enableAliasing = false;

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

    for (uint32_t k = 0; k < N / 2u + 1u; ++k) freq[k] = FFTA_BinToFrequency(k, N, FS);
    FFTA_ExportResultJson(&result, stdout_write, NULL);
    return 0;
}
