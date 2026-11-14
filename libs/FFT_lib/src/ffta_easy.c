/* ffta_easy.c - the one-call layer. See ffta_easy.h. */

#include "ffta_easy.h"
#include "ffta_fft.h"
#include "ffta_ifft.h"
#include "ffta_spectrum.h"
#include "ffta_math.h"
#include <math.h>
#include <string.h>
#include <stdio.h>

/* layout: time, window, magnitude, phase, aux  (fftSize floats each)
 *         + spectrum (fftSize complex) */
size_t FFTA_EasyRequiredBytes(uint32_t fftSize)
{
    const size_t n = (size_t)fftSize;
    return 5u * n * sizeof(float) + n * sizeof(FFTA_Complex32) + 64u;
}

FFTA_Status FFTA_EasyInit(FFTA_Easy* s, uint32_t fftSize, float sampleRate,
                          void* memory, size_t memoryBytes)
{
    if (!s || !memory) return FFTA_ERR_NULL;
    if (fftSize == 0u || !FFTA_IsPowerOfTwo(fftSize)) return FFTA_ERR_SIZE;
    if (sampleRate <= 0.0f) return FFTA_ERR_BAD_CONFIG;
    if (memoryBytes < FFTA_EasyRequiredBytes(fftSize)) return FFTA_ERR_NO_MEMORY;

    memset(s, 0, sizeof(*s));
    s->fftSize = fftSize;
    s->sampleRate = sampleRate;
    s->bins = fftSize / 2u + 1u;

    /* align the base to 8 bytes, then carve */
    uintptr_t p = (uintptr_t)memory;
    p = (p + 7u) & ~(uintptr_t)7u;
    float* f = (float*)p;
    s->time      = f; f += fftSize;
    s->window    = f; f += fftSize;
    s->magnitude = f; f += fftSize;
    s->phase     = f; f += fftSize;
    s->aux       = f; f += fftSize;
    s->spectrum  = (FFTA_Complex32*)(void*)f;

    s->windowType = FFTA_WINDOW_HANN;
    memset(&s->windowCfg, 0, sizeof(s->windowCfg));
    s->windowCfg.type = FFTA_WINDOW_HANN;
    s->windowCfg.kaiserBeta = 8.6f;
    s->windowCfg.gaussianSigma = 0.5f;
    s->windowCfg.tukeyAlpha = 0.5f;
    s->windowCfg.planckEpsilon = 0.1f;
    s->windowCfg.poissonAlpha = 2.0f;

    const FFTA_Status st = FFTA_CreateWindowF32(&s->windowCfg, s->window,
                                                fftSize, &s->coherentGain,
                                                &s->enbwBins);
    if (st != FFTA_OK) return st;
    s->initialized = true;
    return FFTA_OK;
}

FFTA_Status FFTA_EasySetWindow(FFTA_Easy* s, FFTA_WindowType type)
{
    if (!s || !s->initialized) return FFTA_ERR_NOT_INITIALIZED;
    if ((uint32_t)type >= (uint32_t)FFTA_WINDOW__COUNT) return FFTA_ERR_BAD_CONFIG;
    s->windowType = type;
    s->windowCfg.type = type;
    return FFTA_CreateWindowF32(&s->windowCfg, s->window, s->fftSize,
                                &s->coherentGain, &s->enbwBins);
}

FFTA_Status FFTA_EasySetWindowForGoal(FFTA_Easy* s, FFTA_WindowGoal goal)
{
    return FFTA_EasySetWindow(s, FFTA_RecommendWindow(goal));
}

/* ------------------------------------------------------------------ */
/* shared: window the input and produce the normalised one-sided
 * amplitude spectrum in s->magnitude */
static FFTA_Status easy_spectrum_core(FFTA_Easy* s, const float* input,
                                      uint32_t length, bool removeDc)
{
    if (!s || !s->initialized) return FFTA_ERR_NOT_INITIALIZED;
    if (!input) return FFTA_ERR_NULL;

    const uint32_t N = s->fftSize;
    const uint32_t use = (length < N) ? length : N;

    double mean = 0.0;
    if (removeDc) {
        for (uint32_t i = 0; i < use; ++i) mean += (double)input[i];
        mean /= (double)(use ? use : 1u);
    }
    for (uint32_t i = 0; i < use; ++i) {
        s->time[i] = (float)(((double)input[i] - mean) * (double)s->window[i]);
    }
    for (uint32_t i = use; i < N; ++i) s->time[i] = 0.0f;

    const FFTA_Status st = FFTA_ForwardRealF32(s->time, s->spectrum, N, NULL);
    if (st != FFTA_OK) return st;

    const float cg = (s->coherentGain > 0.0f) ? s->coherentGain : 1.0f;
    for (uint32_t k = 0; k < s->bins; ++k) {
        float m = sqrtf(s->spectrum[k].re * s->spectrum[k].re +
                        s->spectrum[k].im * s->spectrum[k].im);
        m = m / (float)N / cg;
        if (k > 0u && k < N / 2u) m *= 2.0f;
        s->magnitude[k] = m;
    }
    return FFTA_OK;
}

FFTA_Status FFTA_EasySpectrum(FFTA_Easy* s, const float* input, uint32_t length,
                              float* peakHz, float* peakAmplitude)
{
    const FFTA_Status st = easy_spectrum_core(s, input, length, true);
    if (st != FFTA_OK) return st;

    if (peakHz || peakAmplitude) {
        uint32_t kb = 1u;
        float best = -1.0f;
        for (uint32_t k = 1u; k < s->bins; ++k) {
            if (s->magnitude[k] > best) { best = s->magnitude[k]; kb = k; }
        }
        if (peakHz) *peakHz = (float)kb * s->sampleRate / (float)s->fftSize;
        if (peakAmplitude) *peakAmplitude = (best > 0.0f) ? best : 0.0f;
    }
    return FFTA_OK;
}

FFTA_Status FFTA_EasyNoiseDensity(FFTA_Easy* s, const float* input,
                                  uint32_t length, float* psdOut,
                                  FFTA_PsdResult* info)
{
    if (!s || !s->initialized) return FFTA_ERR_NOT_INITIALIZED;
    if (!input || !psdOut) return FFTA_ERR_NULL;

    FFTA_PsdConfig cfg;
    memset(&cfg, 0, sizeof(cfg));
    cfg.segmentLength = s->fftSize;
    cfg.overlapPercent = 50u;
    cfg.window = s->windowType;
    cfg.windowCfg = s->windowCfg;
    cfg.sampleRate = s->sampleRate;
    cfg.scaling = FFTA_PSD_DENSITY;
    cfg.removeMeanPerSegment = true;

    return FFTA_WelchPsdF32(input, length, &cfg, psdOut, info,
                            s->time, s->aux, s->spectrum);
}

/* The guard band has to be derived from the WINDOW, not hardcoded.
 * A fixed guard of 2 bins is a Hann-shaped assumption, and it is
 * catastrophically wrong for a flat-top: measured on a numerically
 * clean 1 kHz tone at N=4096, guard=2 reports
 *
 *     Hann     1.674 %        flat-top    17.927 %
 *
 * because the window's own main lobe is still above the guard and is
 * therefore counted as "noise and distortion". Scaled to the window
 * (guard = 3 x ENBW) the same tone reports
 *
 *     Hann     ~0.2 %         flat-top     0.026 %
 *
 * ENBW is the right scaling quantity: it is the only per-window
 * number the library already publishes, and main-lobe half-width
 * tracks it closely (~1.33 x ENBW for every window in the table).
 * Three times ENBW clears the lobe and the first skirt.
 *
 * Note what the Hann figure says: a Hann skirt falls at only
 * -18 dB/octave, so it sets a THD+N floor near 0.2% no matter how
 * wide the guard gets. Hann is the wrong window for distortion.
 * FFTA_WINDOW_FLATTOP or FFTA_WINDOW_HFT248D is what you want. */
static uint32_t easy_guard_bins(const FFTA_Easy* s)
{
    const float enbw = FFTA_WindowEnbwBins(s->windowType);
    float g = 3.0f * ((enbw > 1.0f) ? enbw : 1.0f);
    if (g < 3.0f) g = 3.0f;
    if (g > 64.0f) g = 64.0f;            /* never eat the whole band */
    return (uint32_t)(g + 0.5f);
}

FFTA_Status FFTA_EasyDistortion(FFTA_Easy* s, const float* input,
                                uint32_t length, FFTA_ThdPlusNResult* out)
{
    if (!out) return FFTA_ERR_NULL;
    /* removeDc=true: a DC rail otherwise lands in the noise sum and
     * inflates THD+N - a clean tone on 5 V read 24.5% before this. */
    const FFTA_Status st = easy_spectrum_core(s, input, length, true);
    if (st != FFTA_OK) return st;
    return FFTA_ThdPlusNF32(s->spectrum, s->bins, s->fftSize,
                            s->sampleRate, easy_guard_bins(s), out);
}

FFTA_Status FFTA_EasyImd(FFTA_Easy* s, const float* input,
                         uint32_t length, FFTA_ImdResult* out)
{
    if (!out) return FFTA_ERR_NULL;
    const FFTA_Status st = easy_spectrum_core(s, input, length, true);
    if (st != FFTA_OK) return st;
    /* Two tones must be at least a full main lobe apart, or one tone
     * read twice passes as a pair: with a flat-top and a fixed
     * separation of 8 bins, a SINGLE clean tone was accepted as two
     * tones and produced an IMD number out of its own main lobe. The
     * separation is therefore twice the guard, i.e. clear of both
     * lobes, and the module's own relative gate still applies. */
    const uint32_t guard = easy_guard_bins(s);
    return FFTA_ImdTwoToneF32(s->spectrum, s->bins, s->fftSize,
                              s->sampleRate, guard, 2u * guard, out);
}

FFTA_Status FFTA_EasyRipple(FFTA_Easy* s, const float* input, uint32_t length,
                            FFTA_RippleResult* out)
{
    if (!out) return FFTA_ERR_NULL;
    const FFTA_Status st = easy_spectrum_core(s, input, length, true);
    if (st != FFTA_OK) return st;
    const uint32_t use = (length < s->fftSize) ? length : s->fftSize;
    /* minRippleHz: ignore the first few bins so the residual DC and
     * any slow drift are not mistaken for the ripple line */
    const float minHz = 3.0f * s->sampleRate / (float)s->fftSize;
    return FFTA_AnalyzeRipple(input, use, s->magnitude, s->bins,
                              s->fftSize, s->sampleRate, minHz, out);
}

FFTA_Status FFTA_EasyPowerQuality(FFTA_Easy* s, const float* input,
                                  uint32_t length, float lineHz,
                                  FFTA_HarmonicStandard standard,
                                  FFTA_PowerQuality* out)
{
    if (!out) return FFTA_ERR_NULL;
    memset(out, 0, sizeof(*out));

    FFTA_Status st = easy_spectrum_core(s, input, length, true);
    if (st != FFTA_OK) return st;

    const uint32_t use = (length < s->fftSize) ? length : s->fftSize;
    const float binHz = s->sampleRate / (float)s->fftSize;

    (void)FFTA_AnalyzeRipple(input, use, s->magnitude, s->bins,
                             s->fftSize, s->sampleRate, 3.0f * binHz,
                             &out->ripple);

    /* search for the switcher above the line harmonics, up to Nyquist */
    const float swMin = (lineHz > 0.0f) ? (lineHz * 45.0f) : (20.0f * binHz);
    const float swMax = s->sampleRate * 0.45f;
    if (swMax > swMin) {
        (void)FFTA_FindSwitching(s->magnitude, s->bins, s->fftSize,
                                 s->sampleRate, swMin, swMax, &out->switching);
    }

    if (out->switching.fundamentalHz > 0.0f) {
        (void)FFTA_AnalyzeSidebands(s->magnitude, s->bins, s->fftSize,
                                    s->sampleRate, out->switching.fundamentalHz,
                                    out->switching.fundamentalHz * 0.5f,
                                    &out->sidebands);
    }

    if (lineHz > 0.0f) {
        (void)FFTA_CheckHarmonicLimits(s->magnitude, s->bins, s->fftSize,
                                       s->sampleRate, lineHz, 40u, standard,
                                       &out->harmonics);
    }

    out->sourceCount = (uint32_t)(sizeof(out->source) / sizeof(out->source[0]));
    (void)FFTA_ClassifyNoise(s->magnitude, s->bins, s->fftSize, s->sampleRate,
                             lineHz, out->switching.fundamentalHz, -60.0f,
                             out->source, &out->sourceCount);
    return FFTA_OK;
}

FFTA_Status FFTA_EasyEnvelope(FFTA_Easy* s, const float* input, uint32_t length,
                              float bandLowHz, float bandHighHz,
                              float* envelopeSpectrum,
                              FFTA_EnvelopeReport* out)
{
    if (!s || !s->initialized) return FFTA_ERR_NOT_INITIALIZED;
    if (!input || !envelopeSpectrum || !out) return FFTA_ERR_NULL;
    memset(out, 0, sizeof(*out));

    const uint32_t N = s->fftSize;
    if (length < N) return FFTA_ERR_SIZE;

    /* demodulate into aux */
    FFTA_Status st = FFTA_EnvelopeDemodulateF32(input, s->aux, N, s->sampleRate,
                                                bandLowHz, bandHighHz,
                                                s->spectrum, s->time);
    if (st != FFTA_OK) return st;

    /* rms of the band we demodulated */
    double sq = 0.0;
    for (uint32_t i = 0; i < N; ++i) sq += (double)s->aux[i] * (double)s->aux[i];
    out->carrierBandRms = (float)sqrt(sq / (double)N);

    /* window + transform the envelope */
    for (uint32_t i = 0; i < N; ++i) s->time[i] = s->aux[i] * s->window[i];
    st = FFTA_ForwardRealF32(s->time, s->spectrum, N, NULL);
    if (st != FFTA_OK) return st;

    const float cg = (s->coherentGain > 0.0f) ? s->coherentGain : 1.0f;
    uint32_t kb = 1u;
    float best = -1.0f;
    for (uint32_t k = 0; k < s->bins; ++k) {
        float m = sqrtf(s->spectrum[k].re * s->spectrum[k].re +
                        s->spectrum[k].im * s->spectrum[k].im);
        m = m / (float)N / cg;
        if (k > 0u && k < N / 2u) m *= 2.0f;
        envelopeSpectrum[k] = m;
        if (k >= 1u && m > best) { best = m; kb = k; }
    }
    out->dominantHz = (float)kb * s->sampleRate / (float)N;
    out->dominantAmplitude = (best > 0.0f) ? best : 0.0f;

    /* cepstrum of the ORIGINAL block names the sideband spacing */
    st = FFTA_RealCepstrumF32(input, s->time, N, s->spectrum);
    if (st == FFTA_OK) {
        uint32_t qb = 0u;
        float qbest = 0.0f;
        /* skip the low-quefrency region: it carries the spectral
         * envelope, not the sideband raster */
        for (uint32_t q = 16u; q < N / 2u; ++q) {
            if (s->time[q] > qbest) { qbest = s->time[q]; qb = q; }
        }
        if (qb > 0u) out->cepstrumPeakHz = s->sampleRate / (float)qb;
    }
    return FFTA_OK;
}

/* ---- filtering ---------------------------------------------------- */
static FFTA_Status easy_build(FFTA_Easy* s, FFTA_EasyFilterKind kind,
                              float f1, float f2, FFTA_BiquadCascade* c)
{
    const float fs = s->sampleRate;
    switch (kind) {
    case FFTA_EASY_LOWPASS: {
        FFTA_IirSpec d;
        memset(&d, 0, sizeof(d));
        d.family = FFTA_IIR_BUTTERWORTH; d.response = FFTA_IIR_LOWPASS;
        d.order = 4u; d.sampleRate = fs; d.cutoffHz = f1;
        return FFTA_IirDesign(&d, c);
    }
    case FFTA_EASY_HIGHPASS: {
        FFTA_IirSpec d;
        memset(&d, 0, sizeof(d));
        d.family = FFTA_IIR_BUTTERWORTH; d.response = FFTA_IIR_HIGHPASS;
        d.order = 4u; d.sampleRate = fs; d.cutoffHz = f1;
        return FFTA_IirDesign(&d, c);
    }
    case FFTA_EASY_BANDPASS: {
        FFTA_IirSpec d;
        memset(&d, 0, sizeof(d));
        d.family = FFTA_IIR_BUTTERWORTH; d.response = FFTA_IIR_BANDPASS;
        d.order = 4u; d.sampleRate = fs; d.cutoffHz = f1; d.cutoff2Hz = f2;
        return FFTA_IirDesign(&d, c);
    }
    case FFTA_EASY_BANDSTOP: {
        FFTA_IirSpec d;
        memset(&d, 0, sizeof(d));
        d.family = FFTA_IIR_BUTTERWORTH; d.response = FFTA_IIR_BANDSTOP;
        d.order = 4u; d.sampleRate = fs; d.cutoffHz = f1; d.cutoff2Hz = f2;
        return FFTA_IirDesign(&d, c);
    }
    case FFTA_EASY_NOTCH: {
        const float q = (f2 > 0.0f) ? (f1 / f2) : 30.0f;
        return FFTA_BiquadNotch(c, fs, f1, q);
    }
    case FFTA_EASY_DCBLOCK:
        return FFTA_BiquadDcBlocker(c, fs, (f1 > 0.0f) ? f1 : 1.0f);
    case FFTA_EASY_MAINS50:
        return FFTA_IirMainsNotch(c, fs, 50.0f, 3u, 30.0f);
    case FFTA_EASY_MAINS60:
        return FFTA_IirMainsNotch(c, fs, 60.0f, 3u, 30.0f);
    case FFTA_EASY_AWEIGHT:
        return FFTA_IirAWeighting(c, fs);
    default:
        return FFTA_ERR_UNSUPPORTED;
    }
}

FFTA_Status FFTA_EasyFilter(FFTA_Easy* s, const float* in, float* out,
                            uint32_t length, FFTA_EasyFilterKind kind,
                            float f1Hz, float f2Hz)
{
    if (!s || !s->initialized) return FFTA_ERR_NOT_INITIALIZED;
    if (!in || !out) return FFTA_ERR_NULL;
    {
        /* s->filterScratch, not a local: see the note on the field. */
        const FFTA_Status st = easy_build(s, kind, f1Hz, f2Hz,
                                          &s->filterScratch);
        if (st != FFTA_OK) return st;
        return FFTA_BiquadProcessBlockZeroPhase(&s->filterScratch,
                                                in, out, length);
    }
}

FFTA_Status FFTA_EasyFilterCausal(FFTA_Easy* s, const float* in, float* out,
                                  uint32_t length, FFTA_EasyFilterKind kind,
                                  float f1Hz, float f2Hz,
                                  FFTA_BiquadCascade* state)
{
    if (!s || !s->initialized) return FFTA_ERR_NOT_INITIALIZED;
    if (!in || !out || !state) return FFTA_ERR_NULL;
    if (state->sampleRate != s->sampleRate || state->stages == 0u) {
        const FFTA_Status st = easy_build(s, kind, f1Hz, f2Hz, state);
        if (st != FFTA_OK) return st;
    }
    return FFTA_BiquadProcessBlock(state, in, out, length);
}

/* ---- reporting ---------------------------------------------------- */
const char* FFTA_NoiseKindName(FFTA_NoiseKind kind)
{
    switch (kind) {
    case FFTA_NOISE_MAINS_FUNDAMENTAL:  return "mains";
    case FFTA_NOISE_MAINS_HARMONIC:     return "mains-harmonic";
    case FFTA_NOISE_SWITCHING:          return "switching";
    case FFTA_NOISE_SWITCHING_HARMONIC: return "switching-harmonic";
    case FFTA_NOISE_INTERMODULATION:    return "intermodulation";
    case FFTA_NOISE_BROADBAND:          return "broadband";
    case FFTA_NOISE_UNKNOWN:
    default:                            return "unknown";
    }
}

int FFTA_EasyDescribePower(const FFTA_PowerQuality* q, char* buffer,
                           size_t bufferSize)
{
    if (!q || !buffer || bufferSize == 0u) return 0;

    /* frequency, in whichever unit reads naturally */
    char fr[32];
    const double fd = (double)q->ripple.dominantHz;
    if (fd >= 1e6)      snprintf(fr, sizeof(fr), "%.3f MHz", fd / 1e6);
    else if (fd >= 1e3) snprintf(fr, sizeof(fr), "%.3f kHz", fd / 1e3);
    else                snprintf(fr, sizeof(fr), "%.2f Hz", fd);

    char sw[64];
    if (q->switching.fundamentalHz > 0.0f) {
        const double sd = (double)q->switching.fundamentalHz;
        if (sd >= 1e3) {
            snprintf(sw, sizeof(sw), ", switching %.3f kHz%s", sd / 1e3,
                     q->switching.spreadSpectrum ? " (spread)" : "");
        } else {
            snprintf(sw, sizeof(sw), ", switching %.2f Hz%s", sd,
                     q->switching.spreadSpectrum ? " (spread)" : "");
        }
    } else {
        sw[0] = '\0';
    }

    char thd[64];
    if (q->harmonics.count > 0u) {
        snprintf(thd, sizeof(thd), ", THD %.2f%%%s",
                 (double)q->harmonics.thdPercent,
                 q->harmonics.overallPass ? "" : " LIMITS EXCEEDED");
    } else {
        thd[0] = '\0';
    }

    /* A DC rail and an AC waveform want different sentences. Calling a
     * 1 Vrms sine "a 0.0013 V rail with 98000% ripple" is arithmetically
     * true and completely useless. */
    const bool isRail = fabsf(q->ripple.dcLevel) > 2.0f * q->ripple.rippleRms;

    int n;
    if (isRail) {
        n = snprintf(buffer, bufferSize,
            "%.4g V rail, %.3g mVpp ripple at %s (%.3g%%)%s%s",
            (double)q->ripple.dcLevel,
            (double)q->ripple.ripplePkPk * 1000.0,
            fr, (double)q->ripple.ripplePercent, sw, thd);
    } else {
        n = snprintf(buffer, bufferSize,
            "AC %.4g Vrms, fundamental %s, %.3g Vpp%s%s",
            (double)q->ripple.rippleRms, fr,
            (double)q->ripple.ripplePkPk, sw, thd);
    }
    return (n < 0) ? 0 : n;
}
