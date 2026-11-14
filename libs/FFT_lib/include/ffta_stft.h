/*
 * FFTA_STFT — Short-Time Fourier Transform Engine
 *
 * Optional higher-level manager built ON TOP of the existing FFT engine.
 * It does NOT replace the FFT core; it adds:
 *   - ring-buffer scheduling (auto frame extraction, hop/overlap)
 *   - spectrogram storage (time-frequency matrix, circular history)
 *   - waterfall row streaming (Ethernet / PC GUI ready)
 *
 * Compile ffta_stft.c only when the module is needed. It depends only on
 * the existing FFTA modules (window / preprocess / spectrum / backend).
 *
 * Thread-safety: one engine instance = one context. If ADC DMA fills the
 * ring, call STFT_ProcessBlock from the DMA-complete callback (or
 * STFT_ProcessSample from a sample IRQ).
 */

#ifndef FFTA_STFT_H
#define FFTA_STFT_H

#include <stdint.h>
#include <stdbool.h>
#include "ffta_types.h"
#include "ffta_status.h"
#include "ffta_fft.h"
#include "ffta_backend_cmsis.h"

#ifdef __cplusplus
extern "C" {
#endif

/* ------------------------------------------------------------------ */
/* Configuration                                                       */
/* ------------------------------------------------------------------ */

typedef struct {
    uint32_t fft_size;        /* FFT length N (power of two, >= 8)       */
    uint32_t hop_size;        /* samples between frames (1..N)           */
    uint32_t sample_rate;     /* Hz                                      */
    FFTA_WindowType window;   /* HANN/HAMMING/BLACKMAN/FLATTOP/KAISER/GAUSSIAN */
    float kaiserBeta;         /* used when window == FFTA_WINDOW_KAISER  */
    float gaussianSigma;      /* used when window == FFTA_WINDOW_GAUSSIAN */
    const float* customWindow;/* optional: fft_size floats; if non-NULL it
                                 overrides `window`                      */
    uint32_t historyFrames;   /* spectrogram depth (rows kept in ring)   */
    bool removeDc;            /* per-frame DC removal                    */
    bool computePhase;        /* fill phase[] per frame (optional)       */
} STFT_Config;

/* ------------------------------------------------------------------ */
/* Buffers (externally supplied — no heap in the engine)               */
/* ------------------------------------------------------------------ */

typedef struct {
    float* ring;              /* length >= fft_size: input ring buffer  */
    uint32_t ringLength;
    float* frame;             /* length >= fft_size: working frame      */
    uint32_t frameLength;
    float* window;            /* length >= fft_size: window coefficients*/
    uint32_t windowLength;
    FFTA_Complex32* spectrum; /* length >= fft_size/2+1                 */
    uint32_t spectrumLength;
    float* magnitude;         /* length >= fft_size/2+1                 */
    uint32_t magnitudeLength;
    float* phase;             /* length >= fft_size/2+1 (optional)      */
    uint32_t phaseLength;
    float* packed;            /* CMSIS backend: length >= 2*fft_size.
                                 NOT fft_size -- the forward transform
                                 needs an input copy and a non-aliasing
                                 packed output (R692 N-1).             */
    uint32_t packedLength;
    FFTA_CmsisRfftF32State* backendState; /* CMSIS backend state        */
    float* spectrogram;       /* rows x cols, row-major                 */
    uint32_t spectrogramRows; /* >= historyFrames                       */
    uint32_t spectrogramCols; /* >= fft_size/2+1                        */
} STFT_Buffers;

/* ------------------------------------------------------------------ */
/* Engine state                                                        */
/* ------------------------------------------------------------------ */

typedef struct {
    STFT_Config cfg;
    STFT_Buffers bufs;
    FFTA_FftBackendF32 backend; /* FFT engine instance (owned here)     */
    uint32_t writePos;          /* next ring write position             */
    uint64_t samplesBuffered;   /* total samples ingested (see note)    */
    uint64_t frameIndex;        /* time index of next frame             */
    uint32_t framesComputed;    /* frames stored so far                 */
    uint32_t specWriteRow;      /* next spectrogram row (circular)      */
    /* R691 m-4. Frame scheduling is a countdown, not a modulus over
     * samplesBuffered. Two reasons. (1) A uint32 counter wrapped after
     * 2^32 samples -- 24.85 h at 48 kHz -- and the wrap cost a frame and
     * shifted the cadence permanently, so frameIndex stopped describing
     * the stream. (2) The modulus ran once per sample; on a Cortex-M a
     * 64-bit `%` is a library call, so widening the counter without
     * changing the test would have put __aeabi_uldivmod in the hot path.
     * The countdown costs one decrement and never wraps.
     * samplesBuffered is now 64-bit as an honest statistic: at 48 kHz it
     * lasts 12 million years. */
    uint32_t hopCountdown;      /* samples until the next frame fires   */
    bool primed;                /* ring has held fft_size samples once  */
} STFT_Engine;

/* ------------------------------------------------------------------ */
/* API                                                                 */
/* ------------------------------------------------------------------ */

FFTA_Status STFT_Init(STFT_Engine* engine, const STFT_Config* cfg,
                      const STFT_Buffers* bufs);

void STFT_Reset(STFT_Engine* engine);

/* Stream API — scheduler decides when a frame is complete.
 * Returns STFT_FRAME_READY when a new frame was computed by this call. */
#define STFT_FRAME_READY ((FFTA_Status)100)

FFTA_Status STFT_ProcessSample(STFT_Engine* engine, float sample);
FFTA_Status STFT_ProcessBlock(STFT_Engine* engine, const float* samples,
                              uint32_t length);

/* Manual full-frame API: process one complete frame immediately. */
FFTA_Status STFT_ProcessFrame(STFT_Engine* engine, const float* frame);

/* Latest computed spectrum (copy of the newest spectrogram row). */
FFTA_Status STFT_GetSpectrum(const STFT_Engine* engine, float* magnitudeOut,
                             float* phaseOut, uint64_t* frameIndexOut);

/* Full spectrogram in chronological order (oldest row first).
 * out must hold rows*cols floats. Returns available row count. */
uint32_t STFT_GetSpectrogram(const STFT_Engine* engine, float* out,
                             uint32_t maxRows);

/* Newest row only — for Ethernet/waterfall streaming. */
FFTA_Status STFT_GetLatestRow(const STFT_Engine* engine, float* rowOut);

/* Helpers ------------------------------------------------------------ */

/* Linear magnitude to dB: db = 20*log10(mag/ref), clamped to floorDb. */
void STFT_MagToDb(const float* mag, float* dbOut, uint32_t n,
                  float ref, float floorDb);

/* dB to 8-bit waterfall row: 0..255 over [floorDb, floorDb+spanDb].
 * 1 byte per bin instead of 4 — ideal for Ethernet streaming. */
void STFT_MagToDbU8(const float* mag, uint8_t* rowOut, uint32_t n,
                    float ref, float floorDb, float spanDb);

/* Time (seconds) covered by one frame advance. */
static inline float STFT_HopDurationSeconds(const STFT_Config* cfg)
{
    return (cfg->sample_rate > 0u) ? (float)cfg->hop_size / (float)cfg->sample_rate : 0.0f;
}

#ifdef __cplusplus
}
#endif

#endif /* FFTA_STFT_H */
