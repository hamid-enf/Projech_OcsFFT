#include "ffta_export.h"
#include <stdio.h>
#include <stdarg.h>

static FFTA_Status write_fmt(FFTA_WriteCallback write, void* user, const char* fmt, ...)
{
    if (!write || !fmt) return FFTA_ERR_NULL;
    char buffer[192];
    va_list args;
    va_start(args, fmt);
    int n = vsnprintf(buffer, sizeof(buffer), fmt, args);
    va_end(args);
    if (n < 0) return FFTA_ERR_NUMERIC;
    if ((uint32_t)n >= sizeof(buffer)) return FFTA_ERR_SIZE;
    return write(buffer, (uint32_t)n, user);
}

FFTA_Status FFTA_ExportResultJson(const FFTA_Result* result, FFTA_WriteCallback write, void* user)
{
    if (!result || !write) return FFTA_ERR_NULL;
    FFTA_Status st;
    st = write_fmt(write, user, "{\n"); if (st != FFTA_OK) return st;
    st = write_fmt(write, user, "  \"FundamentalFrequency\": %.9g,\n", result->FundamentalFrequency); if (st != FFTA_OK) return st;
    st = write_fmt(write, user, "  \"FundamentalAmplitude\": %.9g,\n", result->FundamentalAmplitude); if (st != FFTA_OK) return st;
    st = write_fmt(write, user, "  \"FundamentalPhase\": %.9g,\n", result->FundamentalPhase); if (st != FFTA_OK) return st;
    st = write_fmt(write, user, "  \"THD\": %.9g,\n", result->THD); if (st != FFTA_OK) return st;
    st = write_fmt(write, user, "  \"THDPercent\": %.9g,\n", result->THDPercent); if (st != FFTA_OK) return st;
    st = write_fmt(write, user, "  \"THDdB\": %.9g,\n", result->THDdB); if (st != FFTA_OK) return st;
    st = write_fmt(write, user, "  \"SNR\": %.9g,\n", result->SNR); if (st != FFTA_OK) return st;
    st = write_fmt(write, user, "  \"SINAD\": %.9g,\n", result->SINAD); if (st != FFTA_OK) return st;
    st = write_fmt(write, user, "  \"SNDR\": %.9g,\n", result->SNDR); if (st != FFTA_OK) return st;
    st = write_fmt(write, user, "  \"ENOB\": %.9g,\n", result->ENOB); if (st != FFTA_OK) return st;
    st = write_fmt(write, user, "  \"SFDR\": %.9g,\n", result->SFDR); if (st != FFTA_OK) return st;
    st = write_fmt(write, user, "  \"CrestFactor\": %.9g,\n", result->CrestFactor); if (st != FFTA_OK) return st;
    st = write_fmt(write, user, "  \"NoiseFloor\": %.9g,\n", result->NoiseFloor); if (st != FFTA_OK) return st;
    st = write_fmt(write, user, "  \"SamplingFrequency\": %.9g,\n", result->SamplingFrequency); if (st != FFTA_OK) return st;
    st = write_fmt(write, user, "  \"FFTSize\": %lu,\n", (unsigned long)result->FFTSize); if (st != FFTA_OK) return st;
    st = write_fmt(write, user, "  \"PeakCount\": %lu,\n", (unsigned long)result->PeakCount); if (st != FFTA_OK) return st;
    st = write_fmt(write, user, "  \"HarmonicCount\": %lu\n", (unsigned long)result->HarmonicCount); if (st != FFTA_OK) return st;
    return write_fmt(write, user, "}\n");
}

FFTA_Status FFTA_ExportMagnitudeCsv(const float* frequencyHz,
                                    const float* magnitude,
                                    const float* phase,
                                    uint32_t length,
                                    FFTA_WriteCallback write,
                                    void* user)
{
    if (!frequencyHz || !magnitude || !write) return FFTA_ERR_NULL;
    FFTA_Status st = write_fmt(write, user, phase ? "frequency_hz,magnitude,phase_rad\n" : "frequency_hz,magnitude\n");
    if (st != FFTA_OK) return st;
    for (uint32_t i = 0; i < length; ++i) {
        if (phase) st = write_fmt(write, user, "%.9g,%.9g,%.9g\n", frequencyHz[i], magnitude[i], phase[i]);
        else st = write_fmt(write, user, "%.9g,%.9g\n", frequencyHz[i], magnitude[i]);
        if (st != FFTA_OK) return st;
    }
    return FFTA_OK;
}
