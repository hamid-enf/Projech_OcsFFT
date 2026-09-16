/*
 * Host-side golden vector runner for the C/STM32 implementation.
 *
 * This is not intended for firmware. It uses malloc/file I/O so CI can compare
 * the C pipeline against the shared golden vector CSV files.
 */

#include "fft_analyzer.h"
#include <ctype.h>
#include <math.h>
#include <stdio.h>
#include <stdlib.h>
#include <string.h>

static int parse_bool(const char* s)
{
    if (!s) return 0;
    return strcmp(s, "1") == 0 || strcmp(s, "true") == 0 || strcmp(s, "True") == 0;
}

static FFTA_WindowType parse_window(const char* s)
{
    if (!s) return FFTA_WINDOW_HANN;
    if (strcmp(s, "rectangular") == 0) return FFTA_WINDOW_RECTANGULAR;
    if (strcmp(s, "hann") == 0) return FFTA_WINDOW_HANN;
    if (strcmp(s, "hamming") == 0) return FFTA_WINDOW_HAMMING;
    if (strcmp(s, "blackman") == 0) return FFTA_WINDOW_BLACKMAN;
    if (strcmp(s, "flattop") == 0) return FFTA_WINDOW_FLATTOP;
    if (strcmp(s, "kaiser") == 0) return FFTA_WINDOW_KAISER;
    if (strcmp(s, "gaussian") == 0) return FFTA_WINDOW_GAUSSIAN;
    return FFTA_WINDOW_HANN;
}

static FFTA_PeakMethod parse_peak_method(const char* s)
{
    if (!s) return FFTA_PEAK_LOCAL_MAXIMUM;
    if (strcmp(s, "max") == 0) return FFTA_PEAK_MAX;
    if (strcmp(s, "threshold") == 0) return FFTA_PEAK_THRESHOLD;
    if (strcmp(s, "adaptive") == 0) return FFTA_PEAK_ADAPTIVE;
    return FFTA_PEAK_LOCAL_MAXIMUM;
}

static FFTA_InterpolationMethod parse_interp_method(const char* s)
{
    if (!s) return FFTA_INTERP_PARABOLIC;
    if (strcmp(s, "none") == 0) return FFTA_INTERP_NONE;
    if (strcmp(s, "jacobsen") == 0) return FFTA_INTERP_JACOBSEN;
    if (strcmp(s, "quinn_second") == 0) return FFTA_INTERP_QUINN_SECOND;
    return FFTA_INTERP_PARABOLIC;
}

static int load_csv_samples(const char* path, float* samples, unsigned n)
{
    FILE* f = fopen(path, "r");
    if (!f) return 0;
    char line[256];
    unsigned count = 0;
    if (!fgets(line, sizeof(line), f)) { fclose(f); return 0; } /* header */
    while (count < n && fgets(line, sizeof(line), f)) {
        char* comma = strchr(line, ',');
        if (!comma) continue;
        samples[count++] = (float)strtod(comma + 1, NULL);
    }
    fclose(f);
    return count == n;
}

static int check_close(const char* name, double actual, double expected, double rtol, double atol)
{
    const double err = fabs(actual - expected);
    const double tol = atol + rtol * fabs(expected);
    const int ok = err <= tol;
    printf("%s actual=%.17g expected=%.17g abs_error=%.17g tolerance=%.17g %s\n",
           name, actual, expected, err, tol, ok ? "PASS" : "FAIL");
    return ok;
}

int main(int argc, char** argv)
{
    if (argc < 15) {
        fprintf(stderr,
                "Usage: %s csv N Fs window enableDc enableDetrend enableWindow peakMethod interpMethod expectedFreq expectedAmp expectedPhase rtol atol\n",
                argv[0]);
        return 2;
    }

    const char* csv = argv[1];
    const unsigned N = (unsigned)strtoul(argv[2], NULL, 10);
    const float Fs = (float)strtod(argv[3], NULL);
    const char* window = argv[4];
    const int enableDc = parse_bool(argv[5]);
    const int enableDetrend = parse_bool(argv[6]);
    const int enableWindow = parse_bool(argv[7]);
    const char* peakMethod = argv[8];
    const char* interpMethod = argv[9];
    const double expectedFreq = strtod(argv[10], NULL);
    const double expectedAmp = strtod(argv[11], NULL);
    const double expectedPhase = strtod(argv[12], NULL);
    const double rtol = strtod(argv[13], NULL);
    const double atol = strtod(argv[14], NULL);

    const unsigned bins = N / 2u + 1u;
    float* input = (float*)calloc(N, sizeof(float));
    float* time = (float*)calloc(N, sizeof(float));
    float* win = (float*)calloc(N, sizeof(float));
    FFTA_Complex32* spectrum = (FFTA_Complex32*)calloc(bins, sizeof(FFTA_Complex32));
    float* mag = (float*)calloc(bins, sizeof(float));
    float* phase = (float*)calloc(bins, sizeof(float));

    if (!input || !time || !win || !spectrum || !mag || !phase) {
        fprintf(stderr, "allocation failed\n");
        return 3;
    }
    if (!load_csv_samples(csv, input, N)) {
        fprintf(stderr, "failed to load csv: %s\n", csv);
        return 4;
    }

    FFTA_Config cfg = FFTA_DefaultConfig(N, Fs);
    cfg.window.type = parse_window(window);
    cfg.enableDcRemoval = enableDc != 0;
    cfg.enableDetrend = enableDetrend != 0;
    cfg.enableWindow = enableWindow != 0;
    cfg.peak.method = parse_peak_method(peakMethod);
    cfg.interpolation.method = parse_interp_method(interpMethod);

    FFTA_WorkBuffersF32 work = {
        .time = time,
        .window = win,
        .spectrum = spectrum,
        .magnitude = mag,
        .phase = phase,
        .timeLength = N,
        .windowLength = N,
        .spectrumLength = bins,
        .magnitudeLength = bins,
        .phaseLength = bins
    };

    FFTA_Context ctx;
    FFTA_Result result;
    FFTA_Status st = FFTA_InitF32(&ctx, &cfg, &work);
    if (st != FFTA_OK) { fprintf(stderr, "FFTA_InitF32 failed: %d\n", (int)st); return 5; }
    st = FFTA_ProcessF32(&ctx, input, N, &result);
    if (st != FFTA_OK) { fprintf(stderr, "FFTA_ProcessF32 failed: %d\n", (int)st); return 6; }

    int ok = 1;
    ok &= check_close("fundamental_frequency", result.FundamentalFrequency, expectedFreq, rtol, atol);
    ok &= check_close("fundamental_amplitude", result.FundamentalAmplitude, expectedAmp, rtol, atol);
    ok &= check_close("fundamental_phase", result.FundamentalPhase, expectedPhase, rtol, atol);

    free(input); free(time); free(win); free(spectrum); free(mag); free(phase);
    return ok ? 0 : 1;
}
