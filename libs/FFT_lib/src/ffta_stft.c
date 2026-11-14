/*
 * FFTA_STFT — Short-Time Fourier Transform Engine (implementation)
 *
 * Pipeline per frame:
 *   ring extract -> (DC removal) -> window -> FFT -> magnitude -> spectrogram row
 *
 * Scheduler: the first frame fires once fft_size samples have arrived,
 * and every hop_size samples after that. Implemented as a countdown
 * (R691 m-4) rather than `(samplesBuffered - fft_size) % hop_size == 0`,
 * which wrapped with the 32-bit counter. Same cadence:
 *   frame k covers samples [k*hop, k*hop + N)
 * with automatic overlap: hop = N      -> 0%
 *                         hop = 3N/4   -> 25%
 *                         hop = N/2    -> 50%
 *                         hop = N/4    -> 75%
 */

#include "ffta_stft.h"
#include "ffta_window.h"
#include "ffta_preprocess.h"
#include "ffta_spectrum.h"
#include "ffta_config.h"
#include <string.h>
#include <math.h>

/* ------------------------------------------------------------------ */

/* R689 (FFT audit M-7): is this engine safe to process through?
 *
 * STFT_Init memsets the engine BEFORE it validates, so an init that
 * fails -- a bad hop size, a window the build does not carry, a
 * backend that would not start -- leaves the caller holding a fully
 * zeroed engine. A zeroed engine has bufs.ring == NULL and
 * cfg.fft_size == 0, and the processing entry points used to check
 * only `engine != NULL`. The first store was through a null pointer
 * and the next operation was a modulo by zero.
 *
 * That is not a theoretical path. examples/firmware/app_live_waterfall.c
 * discards the init status outright and starts feeding samples, which
 * is precisely the sequence above.
 *
 * Checking the buffers rather than a flag is deliberate: a flag can be
 * set and the buffers still wrong, and a caller is free to build an
 * STFT_Engine by hand. These are the fields every entry point is about
 * to dereference, so these are the fields worth testing. */
static bool stft_ready(const STFT_Engine* e)
{
    return e != NULL
        && e->cfg.fft_size >= 8u
        && e->cfg.hop_size > 0u
        && e->cfg.historyFrames > 0u
        && e->bufs.ring != NULL
        && e->bufs.frame != NULL
        && e->bufs.window != NULL
        && e->bufs.spectrogram != NULL;
}

static FFTA_Status stft_validate(const STFT_Config* cfg, const STFT_Buffers* b)
{
    if (!cfg || !b) return FFTA_ERR_NULL;
    if (cfg->fft_size < 8u || (cfg->fft_size & (cfg->fft_size - 1u)) != 0u)
        return FFTA_ERR_BAD_CONFIG;
    if (cfg->hop_size == 0u || cfg->hop_size > cfg->fft_size)
        return FFTA_ERR_BAD_CONFIG;
    if (cfg->sample_rate == 0u) return FFTA_ERR_BAD_CONFIG;
    if (cfg->historyFrames == 0u) return FFTA_ERR_BAD_CONFIG;
    if (cfg->window == FFTA_WINDOW_KAISER && cfg->kaiserBeta < 0.0f)
        return FFTA_ERR_BAD_CONFIG;
    if (cfg->window == FFTA_WINDOW_GAUSSIAN &&
        (cfg->gaussianSigma <= 0.0f || cfg->gaussianSigma > 1.0f))
        return FFTA_ERR_BAD_CONFIG;

    const uint32_t bins = cfg->fft_size / 2u + 1u;
    if (!b->ring || b->ringLength < cfg->fft_size) return FFTA_ERR_SIZE;
    if (!b->frame || b->frameLength < cfg->fft_size) return FFTA_ERR_SIZE;
    if (!b->window || b->windowLength < cfg->fft_size) return FFTA_ERR_SIZE;
    if (!b->spectrum || b->spectrumLength < bins) return FFTA_ERR_SIZE;
    if (!b->magnitude || b->magnitudeLength < bins) return FFTA_ERR_SIZE;
    if (cfg->computePhase && (!b->phase || b->phaseLength < bins)) return FFTA_ERR_SIZE;
    if (!b->spectrogram || b->spectrogramRows < cfg->historyFrames ||
        b->spectrogramCols < bins) return FFTA_ERR_SIZE;
#if defined(FFTA_USE_CMSIS_DSP)
    /* R692 N-1: 2N, matching the backend contract. fft_analyzer.c got
     * this right in stage 5.6; the STFT engine kept the old N and so
     * accepted rigs that could never transform anything. */
    if (!b->packed || b->packedLength < 2u * cfg->fft_size) return FFTA_ERR_SIZE;
    if (!b->backendState) return FFTA_ERR_SIZE;
#else
    (void)b;
#endif
    return FFTA_OK;
}

static FFTA_Status stft_backend_init(STFT_Engine* e)
{
    /* DefaultConfig fills every field with valid values — a zeroed config
     * fails FFTA_ValidateConfig (maxPeaks/alpha etc). */
    FFTA_Config tmp = FFTA_DefaultConfig(e->cfg.fft_size, (float)e->cfg.sample_rate);
#if defined(FFTA_USE_CMSIS_DSP)
    return FFTA_BackendCmsisRfftF32_InitWithState(
        &e->backend, &tmp, e->bufs.backendState,
        e->bufs.packed, e->bufs.packedLength);
#else
    return FFTA_BackendReferenceF32_Init(&e->backend, &tmp);
#endif
}

/* ------------------------------------------------------------------ */

FFTA_Status STFT_Init(STFT_Engine* engine, const STFT_Config* cfg,
                      const STFT_Buffers* bufs)
{
    if (!engine) return FFTA_ERR_NULL;
    memset(engine, 0, sizeof(*engine));

    FFTA_Status st = stft_validate(cfg, bufs);
    if (st != FFTA_OK) return st;

    engine->cfg = *cfg;
    engine->bufs = *bufs;
    engine->writePos = 0u;
    engine->samplesBuffered = 0u;
    engine->frameIndex = 0u;
    engine->framesComputed = 0u;
    engine->specWriteRow = 0u;
    engine->hopCountdown = 0u;
    engine->primed = false;

    /* Window table -------------------------------------------------- */
    if (cfg->customWindow) {
        memcpy(engine->bufs.window, cfg->customWindow,
               cfg->fft_size * sizeof(float));
    } else {
        FFTA_WindowConfig wc;
        memset(&wc, 0, sizeof(wc));
        wc.type = cfg->window;
        wc.kaiserBeta = cfg->kaiserBeta;
        wc.gaussianSigma = cfg->gaussianSigma;
        st = FFTA_CreateWindowF32(&wc, engine->bufs.window, cfg->fft_size,
                                  NULL, NULL);
        if (st != FFTA_OK) return st;
    }

    st = stft_backend_init(engine);
    return st;
}

void STFT_Reset(STFT_Engine* engine)
{
    if (!stft_ready(engine)) return;   /* R689 M-7: was memset(NULL, 0, 0) */
    memset(engine->bufs.ring, 0, engine->cfg.fft_size * sizeof(float));
    engine->writePos = 0u;
    engine->samplesBuffered = 0u;
    engine->frameIndex = 0u;
    engine->framesComputed = 0u;
    engine->specWriteRow = 0u;
    engine->hopCountdown = 0u;
    engine->primed = false;
}

/* ------------------------------------------------------------------ */
/* Frame extraction + compute                                          */
/* ------------------------------------------------------------------ */

static void stft_extract_frame(STFT_Engine* e, float* out)
{
    const uint32_t N = e->cfg.fft_size;
    const uint32_t w = e->writePos;          /* ring[ w ] is oldest     */
    const uint32_t first = N - w;            /* contiguous tail length  */
    memcpy(out, &e->bufs.ring[w], first * sizeof(float));
    if (w > 0u) memcpy(&out[first], e->bufs.ring, w * sizeof(float));
}

static FFTA_Status stft_compute_frame(STFT_Engine* e)
{
    const uint32_t N = e->cfg.fft_size;
    const uint32_t bins = N / 2u + 1u;
    float* const frame = e->bufs.frame;

    if (e->cfg.removeDc) {
        FFTA_Status st = FFTA_RemoveDcF32(frame, N, NULL);
        if (st != FFTA_OK) return st;
    }
    FFTA_Status st = FFTA_ApplyWindowF32(frame, e->bufs.window, N);
    if (st != FFTA_OK) return st;

    st = e->backend.forwardReal(&e->backend, frame, N,
                                e->bufs.spectrum, e->bufs.spectrumLength);
    if (st != FFTA_OK) return st;

    /* magnitude goes directly into the spectrogram row (no extra copy) */
    float* row = &e->bufs.spectrogram[(size_t)e->specWriteRow * e->bufs.spectrogramCols];
    st = FFTA_ComputeMagnitudeF32(e->bufs.spectrum, row, bins);
    if (st != FFTA_OK) return st;

    if (e->cfg.computePhase) {
        st = FFTA_ComputePhaseF32(e->bufs.spectrum, e->bufs.phase, bins);
        if (st != FFTA_OK) return st;
    }

    e->specWriteRow = (e->specWriteRow + 1u) % e->cfg.historyFrames;
    e->framesComputed++;
    e->frameIndex++;
    return FFTA_OK;
}

/* ------------------------------------------------------------------ */
/* Stream API                                                          */
/* ------------------------------------------------------------------ */

FFTA_Status STFT_ProcessSample(STFT_Engine* engine, float sample)
{
    if (!engine) return FFTA_ERR_NULL;
    /* R689 M-7: a zeroed engine stored through a null ring here and
     * then took a modulo by zero on the next line. */
    if (!stft_ready(engine)) return FFTA_ERR_NOT_INITIALIZED;
    const uint32_t N = engine->cfg.fft_size;

    engine->bufs.ring[engine->writePos] = sample;
    engine->writePos = (engine->writePos + 1u) % N;
    engine->samplesBuffered++;

    /* R691 m-4: countdown, not a modulus over a counter that wraps.
     * Before priming, the ring is still filling and there is nothing to
     * transform; after it, a frame is due every hop_size samples. */
    bool due;
    if (!engine->primed) {
        due = (engine->samplesBuffered >= (uint64_t)N);
        if (due) engine->primed = true;
    } else {
        due = (--engine->hopCountdown == 0u);
    }

    if (due) {
        engine->hopCountdown = engine->cfg.hop_size;
        stft_extract_frame(engine, engine->bufs.frame);
        FFTA_Status st = stft_compute_frame(engine);
        if (st != FFTA_OK) return st;
        return STFT_FRAME_READY;
    }
    return FFTA_OK;
}

FFTA_Status STFT_ProcessBlock(STFT_Engine* engine, const float* samples,
                              uint32_t length)
{
    if (!engine || !samples) return FFTA_ERR_NULL;
    /* R689 M-7: checked here as well as per sample, so a zero-length
     * block on a dead engine still reports the truth rather than OK. */
    if (!stft_ready(engine)) return FFTA_ERR_NOT_INITIALIZED;
    FFTA_Status st = FFTA_OK;
    bool anyFrame = false;
    for (uint32_t i = 0u; i < length; ++i) {
        FFTA_Status r = STFT_ProcessSample(engine, samples[i]);
        if (r == STFT_FRAME_READY) {
            anyFrame = true;                 /* remember: a frame completed */
        } else if (r != FFTA_OK) {
            st = r;                          /* real error */
            break;
        }
    }
    if (st != FFTA_OK) return st;
    return anyFrame ? STFT_FRAME_READY : FFTA_OK;
}

FFTA_Status STFT_ProcessFrame(STFT_Engine* engine, const float* frame)
{
    if (!engine || !frame) return FFTA_ERR_NULL;
    if (!stft_ready(engine)) return FFTA_ERR_NOT_INITIALIZED;  /* R689 M-7 */
    memcpy(engine->bufs.frame, frame, engine->cfg.fft_size * sizeof(float));
    /* Counts toward the ingest statistic only; this path bypasses the
     * ring, so it deliberately leaves hopCountdown alone.
     * For the record, because it is easy to assume otherwise: the old
     * modulus scheduler was not disturbed by this either. Adding exactly
     * hop_size moves the counter by one full period, which changes
     * neither (sb - N) % hop nor the distance to the next fire. A
     * differential over 275 geometries confirms old and new agree here
     * (R691 m-4). */
    engine->samplesBuffered += engine->cfg.hop_size;
    return stft_compute_frame(engine);
}

/* ------------------------------------------------------------------ */
/* Accessors                                                           */
/* ------------------------------------------------------------------ */

FFTA_Status STFT_GetSpectrum(const STFT_Engine* engine, float* magnitudeOut,
                             float* phaseOut, uint64_t* frameIndexOut)
{
    if (!engine || !magnitudeOut) return FFTA_ERR_NULL;
    if (engine->framesComputed == 0u) return FFTA_ERR_NOT_INITIALIZED;
    const uint32_t bins = engine->cfg.fft_size / 2u + 1u;
    const uint32_t lastRow =
        (engine->specWriteRow + engine->cfg.historyFrames - 1u) % engine->cfg.historyFrames;
    memcpy(magnitudeOut, &engine->bufs.spectrogram[(size_t)lastRow * engine->bufs.spectrogramCols],
           bins * sizeof(float));
    if (phaseOut && engine->cfg.computePhase)
        memcpy(phaseOut, engine->bufs.phase, bins * sizeof(float));
    if (frameIndexOut) *frameIndexOut = engine->frameIndex - 1u;
    return FFTA_OK;
}

uint32_t STFT_GetSpectrogram(const STFT_Engine* engine, float* out, uint32_t maxRows)
{
    if (!engine || !out) return 0u;
    uint32_t avail = engine->framesComputed;
    if (avail > engine->cfg.historyFrames) avail = engine->cfg.historyFrames;
    if (avail > maxRows) avail = maxRows;
    if (avail == 0u) return 0u;

    const uint32_t cols = engine->bufs.spectrogramCols;
    const uint32_t firstRow =
        (engine->specWriteRow + engine->cfg.historyFrames - avail) % engine->cfg.historyFrames;
    for (uint32_t i = 0u; i < avail; ++i) {
        uint32_t r = (firstRow + i) % engine->cfg.historyFrames;
        memcpy(&out[(size_t)i * cols], &engine->bufs.spectrogram[(size_t)r * cols],
               cols * sizeof(float));
    }
    return avail;
}

FFTA_Status STFT_GetLatestRow(const STFT_Engine* engine, float* rowOut)
{
    if (!engine || !rowOut) return FFTA_ERR_NULL;
    if (engine->framesComputed == 0u) return FFTA_ERR_NOT_INITIALIZED;
    const uint32_t bins = engine->cfg.fft_size / 2u + 1u;
    const uint32_t lastRow =
        (engine->specWriteRow + engine->cfg.historyFrames - 1u) % engine->cfg.historyFrames;
    memcpy(rowOut, &engine->bufs.spectrogram[(size_t)lastRow * engine->bufs.spectrogramCols],
           bins * sizeof(float));
    return FFTA_OK;
}

/* ------------------------------------------------------------------ */
/* Helpers                                                             */
/* ------------------------------------------------------------------ */

void STFT_MagToDb(const float* mag, float* dbOut, uint32_t n,
                  float ref, float floorDb)
{
    if (!mag || !dbOut) return;
    const float r = (ref > 0.0f) ? ref : 1.0f;
    for (uint32_t i = 0u; i < n; ++i) {
        float v = (mag[i] > 0.0f) ? 20.0f * log10f(mag[i] / r) : floorDb;
        if (v < floorDb) v = floorDb;
        dbOut[i] = v;
    }
}

void STFT_MagToDbU8(const float* mag, uint8_t* rowOut, uint32_t n,
                    float ref, float floorDb, float spanDb)
{
    if (!mag || !rowOut) return;
    const float r = (ref > 0.0f) ? ref : 1.0f;
    const float inv = (spanDb > 0.0f) ? 255.0f / spanDb : 0.0f;
    for (uint32_t i = 0u; i < n; ++i) {
        float v = (mag[i] > 0.0f) ? 20.0f * log10f(mag[i] / r) : floorDb;
        if (v < floorDb) v = floorDb;
        float scaled = (v - floorDb) * inv;
        if (scaled < 0.0f) scaled = 0.0f;
        if (scaled > 255.0f) scaled = 255.0f;
        rowOut[i] = (uint8_t)(scaled + 0.5f);
    }
}
