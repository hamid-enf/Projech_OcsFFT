/*
 * enf_fft_engine.c — R280: the on-board FFT COMPUTE (the FFTA glue).
 *
 * The port's fft_poll vtable hook calls ENF_FftEngineTick once per poll
 * (ENF_Poll schedules it inside the streaming block). The tick reads the
 * LAST cfg.size grid samples of cfg.channel through the device's own
 * sample_fn hook (random access by absolute grid index — the engine rings
 * own the history, no extra buffer on the ADC path), converts them to
 * volts with the wire's own law, runs the SAME FFTA library his board
 * benchmarks (~1 us at N=4096 with his DTCM+cache placement — the C#
 * engine's fast path ends at 4096, the board keeps going), and emits the
 * results event.
 *
 * THE PARITY LAW: FFTA's default metric exclusion is +-1 bin — an off-bin
 * tone's window skirt then counts as noise and the SNR reads ~30 dB low
 * (the probe measured 10.5 dB where the truth is ~53). The C# preset's
 * own guard is the WINDOW's lobe width, +-(ceil(ENBW)+4). FFTA tells us
 * its ENBW after Init, so the guard is set from FFTA's OWN number and
 * the context re-initialised — both engines then exclude the same skirt
 * (the pinned parity: FFTA 54.30 vs the C# guard law's 53.66 on the
 * board-like fixture, 0.64 dB apart).
 *
 * LAYERING: FFTA is plain portable C (no HAL/lwIP) — including it here
 * keeps the portability check's law (HAL only in enf_stm32_port.c). The
 * ARENA is static, sized by ENF_FFT_MAX_LOG2 (default 14 = 16384,
 * ~256 KB) — move it to DTCM or shrink it in the Cube tree; a config
 * above the arena is refused honestly (no event, the app reports it).
 * R281 (his bench: «خیلی کند … سیستم سنگین شده»): the backend is
 * FFTA_BACKEND_NATIVE_FAST — his build's FFTA_USE_CMSIS_DSP rides
 * arm_rfft_fast (his own ~µs bench at N=4096); a build without CMSIS
 * falls back to the portable reference on the library's own #else (the
 * host batteries stay green). The first draft hardoded the reference
 * and his board ran an O(N^2) DFT per analysis — the round's own
 * promissory-note class, caught on the bench. backendScratch 2N floats
 * + the CMSIS state ride the arena (DTCM optional, below).
 */

#include <string.h>
#include <math.h>

#include "enf_internal.h"

#include "ffta_types.h"
#include "ffta_status.h"
#include "ffta_config.h"
#include "ffta_window.h"

/* The mirror pin: enf.h publishes ENF_FFT_WINDOW_COUNT so the protocol
 * TU can bound the window code without pulling in FFTA, and THIS TU -
 * the one that actually casts that code to FFTA_WindowType - proves the
 * two agree. Growing the catalogue without updating enf.h now fails the
 * build here instead of silently refusing the new windows on the wire. */
typedef char enf_fft_window_count_matches_ffta[
    ((int)ENF_FFT_WINDOW_COUNT == (int)FFTA_WINDOW__COUNT) ? 1 : -1];
#include "fft_analyzer.h"
#include "ffta_backend_cmsis.h"   /* R281: FFTA_CmsisRfftF32State (the fast path's state) */

/* ---- the compute arena (static, single instance — the device's own law) */
/* R280a: the arena bounds come from enf.h (ENF_FFT_MAX_LOG2 /
 * ENF_FFT_MAX_N) - ONE law with the wire's size refusal, so a build
 * with a smaller arena automatically tightens the command too. */
#define ENF_FFT_MAX_BINS ((ENF_FFT_MAX_N / 2u) + 1u)

/* R281: the FAST path's own memory laws.
 * (a) SCRATCH: the CMSIS forward path needs 2N floats (input copy +
 *     packed output — the CFFT is in-place and its in/out must not
 *     alias); the reference fallback ignores it.
 * (b) DTCM (optional, his build): define ENF_FFT_ARENA_DTCM in the Cube
 *     project to land arena+scratch+state in his .dtcmram section (the
 *     CPU-only fast home his own example uses). The 128 K DTCM then
 *     caps the arena at LOG2 <= 12 (4096: 64 K arena + 32 K scratch +
 *     state ~= 96 K, ~32 K headroom); the #error below makes a misfit a
 *     BUILD error, never a silent one. The default build keeps plain
 *     .bss (RAM_D1) with the 8192 ceiling (R281a, his map's law: his
 *     app's own 204.4 KB left no room for the 14 ceiling's 384 K) —
 *     one source, two recipes. */
/* R718: default the FFT arena+scratch+state to DTCMRAM whenever LOG2 <= 12
 * (~96.1 KiB <= 128 KiB DTCMRAM). Define ENF_FFT_ARENA_NO_DTCM to keep .bss. */
#if !defined(ENF_FFT_ARENA_DTCM) && !defined(ENF_FFT_ARENA_NO_DTCM) && (ENF_FFT_MAX_LOG2 <= 12)
#  define ENF_FFT_ARENA_DTCM 1
#endif

#if defined(ENF_FFT_ARENA_DTCM)
#  if ENF_FFT_MAX_LOG2 > 12
#    error "ENF_FFT_ARENA_DTCM: the 128K DTCM holds arena+scratch only at ENF_FFT_MAX_LOG2 <= 12 (4096: 64K + 32K + state ~= 96K) - define ENF_FFT_MAX_LOG2=12 with the DTCM recipe"
#  endif
#  define ENF_FFT_DTCM __attribute__((section(".dtcmram"), aligned(32)))
#else
#  define ENF_FFT_DTCM
#endif

static float _fft_time[ENF_FFT_MAX_N]            ENF_FFT_DTCM;
static float _fft_win[ENF_FFT_MAX_N]             ENF_FFT_DTCM;
static FFTA_Complex32 _fft_spec[ENF_FFT_MAX_BINS] ENF_FFT_DTCM;
static float _fft_mag[ENF_FFT_MAX_BINS]          ENF_FFT_DTCM;
static float _fft_phase[ENF_FFT_MAX_BINS]        ENF_FFT_DTCM;
/* the CMSIS backend's own buffers — R281a: they pay RAM ONLY in
 * FFTA_USE_CMSIS_DSP builds (the reference path needs neither; the
 * bytes are real .bss even when unused, and his map closed the RAM_D1
 * budget at 204.4 KB of app — a reference-only build keeps the arena
 * alone) */
#ifdef FFTA_USE_CMSIS_DSP
static float _fft_scratch[2u * ENF_FFT_MAX_N]    ENF_FFT_DTCM;
static FFTA_CmsisRfftF32State _fft_state         ENF_FFT_DTCM;
#endif

/* The engine's re-init key: the context is rebuilt when the analysis
 * shape changes (size / window / remove-dc / rate) — a steady run pays
 * the init once, not per analysis. */
static FFTA_Context _fft_ctx;
static uint32_t _fft_key_size, _fft_key_rate;
static uint8_t  _fft_key_window, _fft_key_dc;
static uint8_t  _fft_ctx_ready;
static uint64_t _fft_last_overruns;

/* the i16->volts border law (the wire's own volts law, one place) */
static float enf_fft_volts(int16_t raw, float vref)
{
    return ((float)raw + 32768.0f) / 65535.0f * vref;
}

/* ---- the compute engine ------------------------------------------------- */

int ENF_FftEngineTick(ENF_Device *dev)
{
    uint32_t n, bins, i;
    uint64_t cursor, start;
    uint8_t ch, res;
    float vref;
    FFTA_Config fc;
    FFTA_WorkBuffersF32 work;
    FFTA_Result rr;
    ENF_FftResults out;
    float rms_acc;

    if (!dev || !dev->streaming || !dev->fft.enable) {
        return 0;
    }
    if (dev->sample_fn == 0) {
        return 0;
    }
    n = dev->fft.size;
    if (n > ENF_FFT_MAX_N) {
        return 0;    /* the arena's honest refusal — no event, no lie */
    }
    ch = dev->fft.channel;
    if (ch > 2u || !(dev->cfg.channels & (1u << ch))) {
        return 0;    /* the configured channel is not in the session */
    }
    cursor = dev->produced;         /* grid samples per channel since START */
    if (cursor < dev->fft_last_cursor) {
        dev->fft_last_cursor = 0u;
        _fft_last_overruns = dev->dma_overruns;
    }
    if (cursor < n || cursor - dev->fft_last_cursor < n) {
        return 0;                   /* not a full NEW window yet */
    }
    /* FW-05: refuse to compute spectral metrics across a window contaminated
     * by a DMA ring overrun; advance past the gap so the next clean window runs. */
    if (dev->dma_overruns != _fft_last_overruns) {
        _fft_last_overruns = dev->dma_overruns;
        dev->fft_last_cursor = cursor;
        return 0;
    }

    /* the analysis shape changed (or the first tick): rebuild the context */
    if (!_fft_ctx_ready || _fft_key_size != n
        || _fft_key_rate != dev->cfg.rate
        || _fft_key_window != dev->fft.window
        || _fft_key_dc != dev->fft.remove_dc)
    {
        fc = FFTA_DefaultConfig(n, (float)dev->cfg.rate);
        fc.backend = FFTA_BACKEND_NATIVE_FAST;   /* R281: the FAST path —
            * FFTA_USE_CMSIS_DSP builds ride arm_rfft_fast (his ~µs
            * bench); without CMSIS the library falls back to the
            * reference on its own #else (host batteries stay green) */
        fc.window.type = (FFTA_WindowType)dev->fft.window;
        fc.enableDcRemoval = dev->fft.remove_dc ? 1 : 0;
        fc.amplitudeUnit = FFTA_AMPLITUDE_PEAK;   /* the C# A1 convention */
        fc.enableMetrics = 1;
        fc.enablePeakDetection = 1;
        fc.enablePeakInterpolation = 1;
        fc.enableHarmonicExtraction = 1;
        fc.enableNoiseFloor = 1;
        memset(&work, 0, sizeof(work));
        work.time = _fft_time;             work.timeLength = ENF_FFT_MAX_N;
        work.window = _fft_win;            work.windowLength = ENF_FFT_MAX_N;
        work.spectrum = _fft_spec;         work.spectrumLength = ENF_FFT_MAX_BINS;
        work.magnitude = _fft_mag;         work.magnitudeLength = ENF_FFT_MAX_BINS;
        work.phase = _fft_phase;           work.phaseLength = ENF_FFT_MAX_BINS;
        /* R281: the CMSIS path's own buffers — the 2N scratch law
         * (in-place CFFT + non-aliasing) and the state; the reference
         * fallback ignores both (and a reference-only build does not
         * even allocate them — R281a). */
#ifdef FFTA_USE_CMSIS_DSP
        work.backendScratch = _fft_scratch;
        work.backendScratchLength = 2u * ENF_FFT_MAX_N;
        work.backendState = &_fft_state;
        work.backendStateBytes = sizeof(_fft_state);
#endif
        if (FFTA_InitF32(&_fft_ctx, &fc, &work) != FFTA_OK) {
            _fft_ctx_ready = 0;
            return 0;               /* honest refusal — no event */
        }
        /* THE PARITY LAW (R280): FFTA's default metric exclusion is +-1
         * bin — an OFF-BIN tone's window skirt then counts as noise and
         * the SNR reads ~30 dB low (the probe measured 10.5 dB on the
         * board-like fixture whose truth is ~53 dB). The C# preset's own
         * guard is the WINDOW's lobe width: +-(ceil(ENBW)+4). FFTA tells
         * us its ENBW after Init, so the guard is set from FFTA's OWN
         * number and the context re-initialised — both engines then
         * exclude the same skirt and the parity is definition-honest. */
        {
            float enbw = _fft_ctx.enbwBins;
            if (enbw > 0.0f && enbw < 64.0f) {
                uint32_t guard = (uint32_t)(enbw + 0.999f) + 4u;
                if (guard > 63u) guard = 63u;
                fc.metrics.exclusionBins = guard;
                if (FFTA_InitF32(&_fft_ctx, &fc, &work) != FFTA_OK) {
                    _fft_ctx_ready = 0;
                    return 0;
                }
            }
        }
        _fft_ctx_ready = 1;
        _fft_key_size = n;
        _fft_key_rate = dev->cfg.rate;
        _fft_key_window = dev->fft.window;
        _fft_key_dc = dev->fft.remove_dc;
        dev->fft_last_cursor = 0;  /* the new shape starts fresh */
        if (cursor < n) {
            return 0;
        }
    }

    /* pull the LAST n grid samples of the configured channel through the
     * same hook the packer pulls (absolute index — random access, the
     * engine rings own the history; no extra buffer on the ADC path) */
    start = cursor - n;
    res = dev->cfg.resolution;
    vref = (float)dev->cfg.vref_uv / 1000000.0f;
    for (i = 0; i < n; i++) {
        _fft_time[i] = enf_fft_volts(ENF_DeviceSample(dev, ch, start + i, res), vref);
    }

    /* the RMS law = the C# TotalRms law: the time-domain RMS of the RAW
     * pulled window, DC INCLUDED. It must be accumulated BEFORE
     * FFTA_ProcessF32 — the processor works IN the time buffer (the DC
     * removal and the window both land there), so afterwards the buffer
     * holds the windowed, de-railed signal, not the channel's truth. */
    rms_acc = 0.0f;
    for (i = 0; i < n; i++) {
        rms_acc += _fft_time[i] * _fft_time[i];
    }

    if (FFTA_ProcessF32(&_fft_ctx, _fft_time, n, &rr) != FFTA_OK) {
        return 0;
    }

    memset(&out, 0, sizeof(out));
    dev->fft_seq++;
    out.seq = dev->fft_seq;
    out.f0_hz = rr.FundamentalFrequency;
    out.amp_v = rr.FundamentalAmplitude;
    out.rms_v = sqrtf(rms_acc / (float)n);
    out.snr_db = rr.SNR;
    out.thd_pct = rr.THDPercent;
    out.sinad_db = rr.SINAD;
    out.enob = rr.ENOB;
    out.sfdr_db = rr.SFDR;
    /* FFTA's NoiseFloor is a mean AMPLITUDE (volts), not dB — the panel
     * speaks dB (the C# floor's own unit), so the conversion lives here,
     * honestly floored at -240 dB (a silent channel never reads -inf). */
    out.floor_db = rr.NoiseFloor > 0.0f
        ? 20.0f * log10f(rr.NoiseFloor) : -240.0f;
    out.peak_bin = rr.PeakCount > 0u ? (uint16_t)rr.Peaks[0].binIndex : 0u;
    out.window = dev->fft.window;
    bins = n;
    out.size_log2 = 0;
    while ((bins & 1u) == 0u) { bins >>= 1; out.size_log2++; }
    out.flags = dev->fft.remove_dc ? 1u : 0u;

    dev->fft_last_cursor = cursor;
    return ENF_EmitFftResults(dev, &out) == 0 ? 1 : 0;
}
