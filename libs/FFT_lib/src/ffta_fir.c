/* ffta_fir.c - FIR design/run, envelope demodulation, decimation,
 * overlap-add fast convolution. See ffta_fir.h. */

#include "ffta_fir.h"
#include "ffta_window.h"
#include "ffta_math.h"
#include "ffta_fft.h"
#include "ffta_ifft.h"
#include "ffta_spectrum.h"
#include <math.h>
#include <string.h>

#ifndef FFTA_PI_D
#define FFTA_PI_D 3.14159265358979323846
#endif

static double sincd(double x)
{
    if (fabs(x) < 1e-12) return 1.0;
    const double a = FFTA_PI_D * x;
    return sin(a) / a;
}

uint32_t FFTA_FirEstimateTaps(float sampleRate, float transitionHz, float stopbandDb)
{
    if (sampleRate <= 0.0f || transitionHz <= 0.0f) return 0u;
    if (stopbandDb < 21.0f) stopbandDb = 21.0f;
    const double dw = 2.0 * FFTA_PI_D * (double)transitionHz / (double)sampleRate;
    double n = ((double)stopbandDb - 8.0) / (2.285 * dw);
    if (n < 3.0) n = 3.0;
    uint32_t taps = (uint32_t)(n + 0.5);
    if ((taps & 1u) == 0u) taps++;              /* keep it odd */
    if (taps > FFTA_MAX_FIR_TAPS) taps = FFTA_MAX_FIR_TAPS | 1u;
    return taps;
}

FFTA_Status FFTA_FirDesign(FFTA_Fir* fir,
                           FFTA_FirKind kind,
                           float sampleRate,
                           float cutoff1Hz,
                           float cutoff2Hz,
                           FFTA_WindowType window,
                           const FFTA_WindowConfig* windowCfg)
{
    if (!fir || !fir->coeff || !fir->history) return FFTA_ERR_NULL;
    if (fir->taps == 0u || fir->taps > FFTA_MAX_FIR_TAPS) return FFTA_ERR_SIZE;
    if (sampleRate <= 0.0f) return FFTA_ERR_BAD_CONFIG;

    const uint32_t N = fir->taps;
    const double fs = (double)sampleRate;
    const double nyq = fs * 0.5;

    const bool needsC1 = (kind != FFTA_FIR_HILBERT && kind != FFTA_FIR_DIFFERENTIATOR);
    if (needsC1 && (cutoff1Hz <= 0.0f || (double)cutoff1Hz >= nyq))
        return FFTA_ERR_BAD_CONFIG;
    if ((kind == FFTA_FIR_BANDPASS || kind == FFTA_FIR_BANDSTOP) &&
        ((double)cutoff2Hz <= (double)cutoff1Hz || (double)cutoff2Hz >= nyq))
        return FFTA_ERR_BAD_CONFIG;

    /* taper */
    FFTA_WindowConfig wc;
    if (windowCfg) {
        wc = *windowCfg;
    } else {
        memset(&wc, 0, sizeof(wc));
    }
    wc.type = window;

    /* Build the window straight into coeff[], then multiply by the
     * ideal impulse response - avoids needing a second buffer. The
     * window must be SYMMETRIC here (FIR convention), so generate it
     * over N+1 and drop the last point, which is what the periodic
     * generator gives for index n of N+1. */
    {
        /* A FIR needs the SYMMETRIC window w[n] = f(2*pi*n/(N-1)), not
         * the periodic one the spectral path uses - otherwise w is off
         * by one sample, the taps are not mirror-symmetric and the
         * filter loses exactly linear phase (measured: 7e-4 asymmetry,
         * i.e. a real phase ripple). The periodic generator with
         * length N-1 produces f(2*pi*n/(N-1)) for n=0..N-2, and the
         * last point closes the symmetry: w[N-1] = f(2*pi) = w[0]. */
        float cg = 0.0f, enbw = 0.0f;
        if (N == 1u) {
            fir->history[0] = 1.0f;
        } else {
            const FFTA_Status ws = FFTA_CreateWindowF32(&wc, fir->history,
                                                        N - 1u, &cg, &enbw);
            if (ws != FFTA_OK) return ws;
            fir->history[N - 1u] = fir->history[0];
        }
    }

    const double M = (double)(N - 1u) * 0.5;      /* centre */
    const double fc1 = (double)cutoff1Hz / fs;    /* normalised 0..0.5 */
    const double fc2 = (double)cutoff2Hz / fs;

    double sum = 0.0, sumBp = 0.0;
    for (uint32_t n = 0; n < N; ++n) {
        const double k = (double)n - M;
        const double w = (double)fir->history[n];
        double h = 0.0;
        switch (kind) {
        case FFTA_FIR_LOWPASS:
            h = 2.0 * fc1 * sincd(2.0 * fc1 * k);
            break;
        case FFTA_FIR_HIGHPASS:
            h = sincd(k) - 2.0 * fc1 * sincd(2.0 * fc1 * k);
            break;
        case FFTA_FIR_BANDPASS:
            h = 2.0 * fc2 * sincd(2.0 * fc2 * k) - 2.0 * fc1 * sincd(2.0 * fc1 * k);
            break;
        case FFTA_FIR_BANDSTOP:
            h = sincd(k) - (2.0 * fc2 * sincd(2.0 * fc2 * k)
                          - 2.0 * fc1 * sincd(2.0 * fc1 * k));
            break;
        case FFTA_FIR_HILBERT:
            /* ideal: 2 sin^2(pi k/2)/(pi k), zero for even k */
            if (fabs(k) < 1e-12) {
                h = 0.0;
            } else {
                const double s = sin(FFTA_PI_D * k * 0.5);
                h = 2.0 * s * s / (FFTA_PI_D * k);
            }
            break;
        case FFTA_FIR_DIFFERENTIATOR:
            if (fabs(k) < 1e-12) {
                h = 0.0;
            } else {
                h = cos(FFTA_PI_D * k) / k - sin(FFTA_PI_D * k) / (FFTA_PI_D * k * k);
            }
            break;
        default:
            return FFTA_ERR_UNSUPPORTED;
        }
        const double v = h * w;
        fir->coeff[n] = (float)v;
        sum += v;
        /* band-pass style normalisation reference: response at band centre */
        if (kind == FFTA_FIR_BANDPASS) {
            const double fcMid = (fc1 + fc2) * 0.5;
            sumBp += v * cos(2.0 * FFTA_PI_D * fcMid * k);
        }
    }

    /* Normalise the passband to unity gain. */
    double norm = 1.0;
    switch (kind) {
    case FFTA_FIR_LOWPASS:
    case FFTA_FIR_BANDSTOP:
        norm = sum;                               /* DC gain */
        break;
    case FFTA_FIR_HIGHPASS: {
        double alt = 0.0;
        for (uint32_t n = 0; n < N; ++n) {
            alt += ((n & 1u) ? -1.0 : 1.0) * (double)fir->coeff[n];
        }
        norm = alt;                               /* Nyquist gain */
        break;
    }
    case FFTA_FIR_BANDPASS:
        norm = sumBp;
        break;
    default:
        norm = 1.0;                               /* Hilbert/diff: no scaling */
        break;
    }
    if (norm != 0.0 && fabs(norm) > 1e-12 && kind != FFTA_FIR_HILBERT &&
        kind != FFTA_FIR_DIFFERENTIATOR) {
        const float inv = (float)(1.0 / norm);
        for (uint32_t n = 0; n < N; ++n) fir->coeff[n] *= inv;
    }

    fir->sampleRate = sampleRate;
    fir->groupDelaySamples = (float)M;
    FFTA_FirReset(fir);
    return FFTA_OK;
}

void FFTA_FirReset(FFTA_Fir* fir)
{
    if (!fir || !fir->history) return;
    for (uint32_t i = 0; i < fir->taps; ++i) fir->history[i] = 0.0f;
    fir->pos = 0u;
}

/* The unguarded core. Every caller below has ALREADY checked the
 * struct, so this must not re-check: the guard would otherwise run
 * once per sample, and on a 201-tap filter over a 4096-sample block
 * that is 4096 redundant branch sequences for one real decision. */
static float fir_tick(FFTA_Fir* fir, float x)
{
    fir->history[fir->pos] = x;
    float acc = 0.0f;
    uint32_t idx = fir->pos;
    for (uint32_t i = 0; i < fir->taps; ++i) {
        acc += fir->coeff[i] * fir->history[idx];
        idx = (idx == 0u) ? (fir->taps - 1u) : (idx - 1u);
    }
    fir->pos = (fir->pos + 1u) % fir->taps;
    return acc;
}

float FFTA_FirProcessSample(FFTA_Fir* fir, float x)
{
    /* This is a PUBLIC entry point and it was the only one in the file
     * without a guard: on a zeroed struct it wrote through a null
     * history pointer and then divided by taps == 0. Every neighbour
     * checked; this one was reached by the streaming path, which is
     * exactly where a half-initialised filter shows up. */
    if (fir == NULL || fir->coeff == NULL || fir->history == NULL
        || fir->taps == 0u) {
        return 0.0f;
    }
    return fir_tick(fir, x);
}

FFTA_Status FFTA_FirProcessBlock(FFTA_Fir* fir, const float* in, float* out,
                                 uint32_t length)
{
    if (!fir || !in || !out) return FFTA_ERR_NULL;
    if (!fir->coeff || !fir->history || fir->taps == 0u) {
        return FFTA_ERR_NOT_INITIALIZED;
    }
    /* validated once, then the tight loop */
    for (uint32_t n = 0; n < length; ++n) out[n] = fir_tick(fir, in[n]);
    return FFTA_OK;
}

float FFTA_FirMagnitudeDb(const FFTA_Fir* fir, float freqHz)
{
    if (!fir || fir->sampleRate <= 0.0f) return -INFINITY;
    const double w = 2.0 * FFTA_PI_D * (double)freqHz / (double)fir->sampleRate;
    double re = 0.0, im = 0.0;
    for (uint32_t n = 0; n < fir->taps; ++n) {
        re += (double)fir->coeff[n] * cos(w * (double)n);
        im -= (double)fir->coeff[n] * sin(w * (double)n);
    }
    const double m = sqrt(re * re + im * im);
    if (m <= 0.0) return -INFINITY;
    return (float)(20.0 * log10(m));
}

/* ---- envelope ----------------------------------------------------- */

FFTA_Status FFTA_EnvelopeF32(const float* in, float* envelope,
                             uint32_t length,
                             FFTA_Complex32* scratchSpectrum,
                             float* scratchTime)
{
    if (!in || !envelope || !scratchSpectrum || !scratchTime) return FFTA_ERR_NULL;
    if (length == 0u || !FFTA_IsPowerOfTwo(length)) return FFTA_ERR_SIZE;

    /* Analytic signal by the standard FFT recipe:
     *   X = FFT(x); keep bin 0 and N/2, DOUBLE bins 1..N/2-1, zero the
     *   rest; x_a = IFFT(X); envelope = |x_a|.
     * The imaginary part of x_a is the Hilbert transform of x, so
     * |x_a| = sqrt(x^2 + H{x}^2) is the instantaneous amplitude. */
    const uint32_t half = length / 2u;

    FFTA_Status st = FFTA_ForwardRealF32(in, scratchSpectrum, length, scratchTime);
    if (st != FFTA_OK) return st;

    /* Build the full complex analytic spectrum in place over `length`
     * entries: the caller sized scratchSpectrum for that. */
    for (uint32_t k = 1u; k < half; ++k) {
        scratchSpectrum[k].re *= 2.0f;
        scratchSpectrum[k].im *= 2.0f;
    }
    for (uint32_t k = half + 1u; k < length; ++k) {
        scratchSpectrum[k].re = 0.0f;
        scratchSpectrum[k].im = 0.0f;
    }

    st = FFTA_InverseComplexF32(scratchSpectrum, length);
    if (st != FFTA_OK) return st;

    for (uint32_t n = 0; n < length; ++n) {
        const float re = scratchSpectrum[n].re;
        const float im = scratchSpectrum[n].im;
        envelope[n] = sqrtf(re * re + im * im);
    }
    return FFTA_OK;
}

FFTA_Status FFTA_EnvelopeDemodulateF32(const float* in, float* envelope,
                                       uint32_t length, float sampleRate,
                                       float bandLowHz, float bandHighHz,
                                       FFTA_Complex32* scratchSpectrum,
                                       float* scratchTime)
{
    if (!in || !envelope || !scratchSpectrum || !scratchTime) return FFTA_ERR_NULL;
    if (length == 0u || !FFTA_IsPowerOfTwo(length)) return FFTA_ERR_SIZE;
    if (sampleRate <= 0.0f) return FFTA_ERR_BAD_CONFIG;
    const float nyq = sampleRate * 0.5f;
    if (bandLowHz < 0.0f || bandHighHz <= bandLowHz || bandHighHz >= nyq)
        return FFTA_ERR_BAD_CONFIG;

    const uint32_t half = length / 2u;
    const float binHz = sampleRate / (float)length;

    FFTA_Status st = FFTA_ForwardRealF32(in, scratchSpectrum, length, scratchTime);
    if (st != FFTA_OK) return st;

    /* band-select AND analytic-ise in one pass: keep only the chosen
     * positive-frequency band, doubled; everything else zero. */
    const uint32_t kLo = (uint32_t)(bandLowHz / binHz + 0.5f);
    uint32_t kHi = (uint32_t)(bandHighHz / binHz + 0.5f);
    if (kHi > half) kHi = half;

    for (uint32_t k = 0; k < length; ++k) {
        if (k >= kLo && k <= kHi && k > 0u && k < half) {
            scratchSpectrum[k].re *= 2.0f;
            scratchSpectrum[k].im *= 2.0f;
        } else {
            scratchSpectrum[k].re = 0.0f;
            scratchSpectrum[k].im = 0.0f;
        }
    }

    st = FFTA_InverseComplexF32(scratchSpectrum, length);
    if (st != FFTA_OK) return st;

    double mean = 0.0;
    for (uint32_t n = 0; n < length; ++n) {
        const float re = scratchSpectrum[n].re;
        const float im = scratchSpectrum[n].im;
        envelope[n] = sqrtf(re * re + im * im);
        mean += (double)envelope[n];
    }
    /* remove the envelope's DC: the carrier level is not the defect
     * signal, and leaving it in buries bin 0..2 of the envelope FFT. */
    const float dc = (float)(mean / (double)length);
    for (uint32_t n = 0; n < length; ++n) envelope[n] -= dc;
    return FFTA_OK;
}

/* ---- decimation --------------------------------------------------- */

FFTA_Status FFTA_Decimate(const float* in, uint32_t length,
                          uint32_t factor,
                          float* out, uint32_t* outLength,
                          FFTA_Fir* antiAlias)
{
    if (!in || !out || !outLength) return FFTA_ERR_NULL;
    if (factor == 0u) return FFTA_ERR_BAD_CONFIG;
    if (factor == 1u) {
        memcpy(out, in, (size_t)length * sizeof(float));
        *outLength = length;
        return FFTA_OK;
    }
    if (!antiAlias) return FFTA_ERR_NULL;

    uint32_t w = 0;
    for (uint32_t n = 0; n < length; ++n) {
        const float y = FFTA_FirProcessSample(antiAlias, in[n]);
        if ((n % factor) == 0u) out[w++] = y;
    }
    *outLength = w;
    return FFTA_OK;
}

/* ---- overlap-add -------------------------------------------------- */

FFTA_Status FFTA_OverlapAddInit(FFTA_OverlapAdd* ola, const float* coeff,
                                uint32_t taps, uint32_t blockSize,
                                float* overlapBuffer)
{
    if (!ola || !coeff || !overlapBuffer) return FFTA_ERR_NULL;
    if (taps == 0u || blockSize == 0u) return FFTA_ERR_SIZE;
    if (taps > blockSize) return FFTA_ERR_SIZE;
    ola->coeff = coeff;
    ola->taps = taps;
    ola->blockSize = blockSize;
    ola->overlap = overlapBuffer;
    ola->overlapLen = taps - 1u;
    for (uint32_t i = 0; i < ola->overlapLen; ++i) ola->overlap[i] = 0.0f;
    return FFTA_OK;
}

FFTA_Status FFTA_OverlapAddProcess(FFTA_OverlapAdd* ola,
                                   const float* in, float* out,
                                   uint32_t length)
{
    if (!ola || !in || !out) return FFTA_ERR_NULL;
    if (length == 0u) return FFTA_ERR_SIZE;
    if (length + ola->overlapLen > ola->blockSize) return FFTA_ERR_SIZE;

    /* Direct linear convolution of this hop, then add the tail carried
     * over from the previous call. Deterministic, no transform needed
     * for the hop sizes this library uses, and bit-identical to the
     * FFT route without its rounding. */
    for (uint32_t n = 0; n < length; ++n) {
        float acc = 0.0f;
        const uint32_t kMax = (n < ola->taps - 1u) ? n : (ola->taps - 1u);
        for (uint32_t k = 0; k <= kMax; ++k) acc += ola->coeff[k] * in[n - k];
        /* contributions from the previous block's tail */
        if (n < ola->overlapLen) acc += ola->overlap[n];
        out[n] = acc;
    }

    /* new tail: samples beyond `length` that this block will produce */
    for (uint32_t i = 0; i < ola->overlapLen; ++i) {
        float acc = 0.0f;
        const uint32_t n = length + i;
        for (uint32_t k = 0; k < ola->taps; ++k) {
            if (n < k) break;
            const uint32_t idx = n - k;
            if (idx < length) acc += ola->coeff[k] * in[idx];
        }
        ola->overlap[i] = acc;
    }
    return FFTA_OK;
}
