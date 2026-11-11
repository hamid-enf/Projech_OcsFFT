/* =====================================================================
 * ENF OcsFFT — FFTA C# glue (P/Invoke surface)
 * ---------------------------------------------------------------------
 * A thin flat API over the FFTA pipeline so the C# side never marshals
 * FFTA's large structs by value. Everything is blittable: handles,
 * primitives, and flat float arrays. Compiled together with the FFTA
 * sources into Enf.Ffta.dll by libs/FFT_lib/build-ffta-dll.bat.
 *
 * Semantics match the C# mirror engine (stage 5.1/5.2):
 *   - no DC removal, no detrend (DC is measured, never removed);
 *   - no sub-bin interpolation; harmonics at exact bins (width 0);
 *   - PEAK amplitude unit, coherent-gain corrected, single sided.
 * ===================================================================== */

#include <stdio.h>
#include <stdlib.h>
#include <string.h>
#include <stdint.h>
#include "fft_analyzer.h"
#include "ffta_memory.h"
#include "ffta_fixed_point.h"
#include "ffta_fft_fixed.h"
#include "ffta_backend_cmsis.h"

/* Stage 5.6 fix (R58c): MSVC's cl /LD does NOT auto-export symbols.
 * Without these __declspec(dllexport) markers the DLL builds "clean"
 * but carries an EMPTY export table - every P/Invoke dies with
 * EntryPointNotFoundException. (First exercised on a real MSVC build;
 * the gcc sandbox always linked the glue statically.) */
#if defined(_WIN32)
  #define FFTA_GLUE_API __declspec(dllexport)
#else
  #define FFTA_GLUE_API
#endif

/* R672 (X1): a liveness cookie, and why a flat C API needs one.
 *
 * Every entry point below used to validate its handle with `if (!h)`.
 * That catches the NULL a disposed C# wrapper passes, and nothing else.
 * It cannot catch the case that actually crashes: a handle the caller
 * still holds after Destroy -- a Stop racing a reader, which is the one
 * sequence the FftaSession doc comment warns about ("Not thread-safe")
 * and nothing enforces.
 *
 * MEASURED on this glue, host build, before this fix:
 *   - Destroy, then read:              FftaCs_Bins -> 513, the RIGHT
 *     answer out of freed memory, so the bug is invisible;
 *   - Destroy, heap reuses the block:  FftaCs_Bins -> 757,935,406.
 *     The C# wrapper does `new float[Bins]`, so that is a 3 GB
 *     allocation driven by a freed byte pattern; a value that merely
 *     LOOKS sane instead memcpy's freed memory into the managed heap.
 *     An intermittent 0xc0000005 inside CoreCLR with no managed frame
 *     is exactly what that produces, and exactly what X1 records.
 *
 * A cookie cannot make use-after-free safe -- nothing in C can. It
 * makes it LOUD: the magic is cleared before the free, so a stale
 * handle is refused with -1 instead of answering from a dead object,
 * and the remaining hole (a reused block that happens to hold the magic
 * at the same offset) is a vanishing fraction of the window that is
 * open today. */
#define FFTA_CS_MAGIC_LIVE  0x46465441u  /* "AFFF" */
#define FFTA_CS_MAGIC_DEAD  0xDEAD5A5Au

typedef struct {
    uint32_t magic;         /* R672 (X1): FIRST member, so a freed block
                             * that is partially reused still trips it */
    FFTA_Context ctx;
    FFTA_Result result;
    FFTA_WorkBuffersF32 work;
    FFTA_StageProfile lastProfile; /* stage 5.6: snapshot at Process end (re-init wipes ctx) */
    FFTA_Config cfg;        /* stage 5.6: kept for backend switching */
    float* backendScratch;  /* stage 5.6: CMSIS packed scratch (2N) */
    void* backendState;     /* stage 5.6: FFTA_CmsisRfftF32State */
    uint32_t fftSize;
} FftaCsHandle;

/* R672 (X1): the registry, and why it is a registry and not a cookie.
 *
 * The obvious guard is a magic field in the handle, cleared before the
 * free. It works, and AddressSanitizer is right to reject it: reading
 * h->magic to discover that h was freed IS a use-after-free, and this
 * repository runs its suites under ASan/UBSan precisely so that "works
 * in practice" does not get to be the standard. Under a hardened
 * allocator that unmaps the page, the check itself faults -- the guard
 * becomes the crash it was added to prevent. (Measured: ASan reported
 * heap-use-after-free INSIDE the cookie check, R672.)
 *
 * So liveness is decided WITHOUT touching the caller's pointer: every
 * live handle is listed here, and the gate is a pointer-identity scan.
 * A stale pointer is simply absent, and nothing reads through it.
 *
 * Honest limits, stated rather than papered over:
 *   - ABA: if a later Create lands on the same address, a stale caller
 *     reaches that NEW session instead of being refused. It gets valid
 *     data from the wrong object -- still no access violation, which is
 *     what this round is about.
 *   - the scan is not atomic. Slot writes are pointer-sized and aligned,
 *     so a racing reader sees either the old or the new value, never a
 *     torn one; that closes the crash, not the race.
 *   - the table is fixed: Create refuses beyond FFTA_CS_MAX_LIVE rather
 *     than grow a structure the caller cannot see. */
#define FFTA_CS_MAX_LIVE 64
static void* g_ffta_cs_live[FFTA_CS_MAX_LIVE];

static int ffta_cs_register(void* h)
{
    int i;
    for (i = 0; i < FFTA_CS_MAX_LIVE; ++i) {
        if (g_ffta_cs_live[i] == NULL) { g_ffta_cs_live[i] = h; return 1; }
    }
    return 0;
}

static void ffta_cs_unregister(void* h)
{
    int i;
    for (i = 0; i < FFTA_CS_MAX_LIVE; ++i) {
        if (g_ffta_cs_live[i] == h) { g_ffta_cs_live[i] = NULL; return; }
    }
}

static FftaCsHandle* ffta_cs_live(void* handle)
{
    int i;
    if (!handle) return NULL;
    for (i = 0; i < FFTA_CS_MAX_LIVE; ++i) {
        if (g_ffta_cs_live[i] == handle) {
            /* membership proves the object is alive, so the cookie can
             * now be read safely -- it catches a pointer that never came
             * from FftaCs_Create at all. */
            FftaCsHandle* h = (FftaCsHandle*)handle;
            return (h->magic == FFTA_CS_MAGIC_LIVE) ? h : NULL;
        }
    }
    return NULL;
}

FFTA_GLUE_API int FftaCs_Probe(void)
{
    return 0x41465446; /* "AFFT" */
}

FFTA_GLUE_API void* FftaCs_Create(uint32_t fftSize, float samplingFrequency, int windowType)
{
    if (fftSize < 2u || (fftSize & (fftSize - 1u)) != 0u) return NULL;

    FftaCsHandle* h = (FftaCsHandle*)calloc(1, sizeof(FftaCsHandle));
    if (!h) return NULL;

    FFTA_MemoryPlanF32 plan;
    if (FFTA_GetMemoryPlanF32(fftSize, 1, &plan) != FFTA_OK) { free(h); return NULL; }

    h->work.time = (float*)malloc(plan.timeBytes);
    h->work.window = (float*)malloc(plan.windowBytes);
    h->work.spectrum = (FFTA_Complex32*)malloc(plan.spectrumBytes);
    h->work.magnitude = (float*)malloc(plan.magnitudeBytes);
    h->work.phase = (float*)malloc(plan.phaseBytes);
    if (!h->work.time || !h->work.window || !h->work.spectrum ||
        !h->work.magnitude || !h->work.phase) {
        free(h->work.time); free(h->work.window); free(h->work.spectrum);
        free(h->work.magnitude); free(h->work.phase); free(h);
        return NULL;
    }
    h->work.timeLength = fftSize;
    h->work.windowLength = fftSize;
    h->work.spectrumLength = fftSize / 2u + 1u;
    h->work.magnitudeLength = fftSize / 2u + 1u;
    h->work.phaseLength = fftSize / 2u + 1u;

    /* Stage 5.6: CMSIS backend memory, allocated in EVERY build so the
     * backend can be switched at runtime when the DLL has CMSIS compiled
     * in. The reference backend ignores these fields. The forward path
     * needs 2*fftSize floats (in-place CFFT + non-aliasing in/out). */
    h->backendScratch = (float*)malloc(2u * fftSize * sizeof(float));
    h->backendState = calloc(1, FFTA_CMSIS_RFFT_F32_STATE_BYTES);
    if (!h->backendScratch || !h->backendState) {
        free(h->work.time); free(h->work.window); free(h->work.spectrum);
        free(h->work.magnitude); free(h->work.phase);
        free(h->backendScratch); free(h->backendState); free(h);
        return NULL;
    }
    h->work.backendScratch = h->backendScratch;
    h->work.backendScratchLength = 2u * fftSize;
    h->work.backendState = h->backendState;
    h->work.backendStateBytes = FFTA_CMSIS_RFFT_F32_STATE_BYTES;

    FFTA_Config cfg = FFTA_DefaultConfig(fftSize, samplingFrequency);
    cfg.window.type = (FFTA_WindowType)windowType;
    cfg.enableDcRemoval = 0;
    cfg.enableDetrend = 0;
    cfg.enablePhase = 0;
    cfg.enablePeakInterpolation = 0;
    cfg.interpolation.method = FFTA_INTERP_NONE;
    cfg.harmonic.searchWidthBins = 0;
    cfg.harmonic.maxHarmonics = 8;
    cfg.peak.method = FFTA_PEAK_MAX;

    if (FFTA_InitF32(&h->ctx, &cfg, &h->work) != FFTA_OK) {
        free(h->work.time); free(h->work.window); free(h->work.spectrum);
        free(h->work.magnitude); free(h->work.phase);
        free(h->backendScratch); free(h->backendState); free(h);
        return NULL;
    }
    h->cfg = cfg;
    h->fftSize = fftSize;
    h->magic = FFTA_CS_MAGIC_LIVE;   /* R672 (X1): last, so a half-built
                                      * handle never passes the gate */
    if (!ffta_cs_register(h)) {      /* R672: table full -> refuse cleanly */
        h->magic = FFTA_CS_MAGIC_DEAD;
        free(h->work.time); free(h->work.window); free(h->work.spectrum);
        free(h->work.magnitude); free(h->work.phase);
        free(h->backendScratch); free(h->backendState); free(h);
        return NULL;
    }
    return h;
}

FFTA_GLUE_API void FftaCs_Destroy(void* handle)
{
    FftaCsHandle* h = ffta_cs_live(handle);
    if (!h) return;                 /* R672: NULL, stale, or a second
                                     * Destroy -- all no-ops now */
    ffta_cs_unregister(h);          /* R672: delist BEFORE the free, so no
                                     * reader is ever sent down a pointer
                                     * that is already dead */
    h->magic = FFTA_CS_MAGIC_DEAD;
    free(h->work.time); free(h->work.window); free(h->work.spectrum);
    free(h->work.magnitude); free(h->work.phase);
    free(h->backendScratch); free(h->backendState);
    free(h);
}

FFTA_GLUE_API int FftaCs_Process(void* handle, const float* input, uint32_t length)
{
    FftaCsHandle* h = ffta_cs_live(handle);
    if (!h || !input) return -1;
    if (length != h->fftSize) return -2;
    int rc = (int)FFTA_ProcessF32(&h->ctx, input, length, &h->result);
    /* Snapshot the stage profile: a later SetBackend re-initializes the
     * context (wiping ctx.stageProfile), and the caller reads the profile
     * AFTER Process - the last run's numbers must survive that. */
    h->lastProfile = h->ctx.stageProfile;
    return rc;
}

FFTA_GLUE_API int FftaCs_Bins(void* handle)
{
    FftaCsHandle* h = ffta_cs_live(handle);
    if (!h) return -1;
    return (int)(h->fftSize / 2u + 1u);
}

FFTA_GLUE_API int FftaCs_GetSpectrum(void* handle, float* re, float* im, int capacity)
{
    FftaCsHandle* h = ffta_cs_live(handle);
    if (!h || !re || !im) return -1;
    const uint32_t bins = h->fftSize / 2u + 1u;
    if ((uint32_t)capacity < bins) return -2;
    const FFTA_Complex32* s = FFTA_GetSpectrumF32(&h->ctx);
    /* R672 (X1): this getter is documented NULLABLE -- it answers NULL
     * for a context whose init failed, and FFTA_InitF32 memsets the
     * context BEFORE several of its own failure returns, so "live
     * handle, dead context" is a state the library can really be in.
     * Dereferencing it is an access violation in a DLL with no stack to
     * show for it. */
    if (!s) return -5;
    for (uint32_t k = 0; k < bins; ++k) {
        re[k] = s[k].re;
        im[k] = s[k].im;
    }
    return (int)bins;
}

FFTA_GLUE_API int FftaCs_GetMagnitude(void* handle, float* magnitude, int capacity)
{
    FftaCsHandle* h = ffta_cs_live(handle);
    if (!h || !magnitude) return -1;
    const uint32_t bins = h->fftSize / 2u + 1u;
    if ((uint32_t)capacity < bins) return -2;
    const float* m = FFTA_GetMagnitudeF32(&h->ctx);
    if (!m) return -5;   /* R672 (X1): nullable, see FftaCs_GetSpectrum */
    memcpy(magnitude, m, bins * sizeof(float));
    return (int)bins;
}

FFTA_GLUE_API float FftaCs_FundamentalHz(void* handle)
{
    FftaCsHandle* h = ffta_cs_live(handle);   /* R672 (X1) */
    return h ? h->result.FundamentalFrequency : 0.0f;
}

FFTA_GLUE_API float FftaCs_FundamentalAmplitude(void* handle)
{
    FftaCsHandle* h = ffta_cs_live(handle);   /* R672 (X1) */
    return h ? h->result.FundamentalAmplitude : 0.0f;
}

FFTA_GLUE_API float FftaCs_ThdPercent(void* handle)
{
    FftaCsHandle* h = ffta_cs_live(handle);   /* R672 (X1) */
    return h ? h->result.THDPercent : 0.0f;
}

FFTA_GLUE_API float FftaCs_CoherentGain(void* handle)
{
    FftaCsHandle* h = ffta_cs_live(handle);   /* R672 (X1) */
    return h ? h->ctx.coherentGain : 0.0f;
}

FFTA_GLUE_API int FftaCs_Inverse(void* handle, const float* re, const float* im, int bins,
                   float* timeOutput, int outputLength)
{
    FftaCsHandle* h = ffta_cs_live(handle);
    if (!h || !re || !im || !timeOutput) return -1;
    const uint32_t need = h->fftSize / 2u + 1u;
    if ((uint32_t)bins < need || (uint32_t)outputLength < h->fftSize) return -2;

    FFTA_Complex32* tmp = (FFTA_Complex32*)malloc(need * sizeof(FFTA_Complex32));
    if (!tmp) return -3;
    for (uint32_t k = 0; k < need; ++k) {
        tmp[k].re = re[k];
        tmp[k].im = im[k];
    }
    FFTA_Status st = FFTA_InverseF32(&h->ctx, tmp, need, timeOutput,
                                     h->fftSize, 1);
    free(tmp);
    return (int)st;
}

FFTA_GLUE_API int FftaCs_ApplyMask(float* re, float* im, const float* mask, int bins)
{
    if (!re || !im || !mask || bins < 1) return -1;
    FFTA_Complex32* tmp = (FFTA_Complex32*)malloc((size_t)bins * sizeof(FFTA_Complex32));
    if (!tmp) return -3;
    for (int k = 0; k < bins; ++k) {
        tmp[k].re = re[k];
        tmp[k].im = im[k];
    }
    FFTA_Status st = FFTA_ApplyMaskF32(tmp, mask, (uint32_t)bins);
    if (st == FFTA_OK) {
        for (int k = 0; k < bins; ++k) {
            re[k] = tmp[k].re;
            im[k] = tmp[k].im;
        }
    }
    free(tmp);
    return (int)st;
}

/* =====================================================================
 * Stage 5.6 additions: capability probes, backend switching, the
 * fixed-point (Q15/Q31) verification paths, the stage profiler, and a
 * build-info string (the honest answer to "is the expected code really
 * compiled into this DLL?" - the stale-build trap).
 * ===================================================================== */

FFTA_GLUE_API int FftaCs_HasCmsisBackend(void)
{
#ifdef FFTA_USE_CMSIS_DSP
    return 1;
#else
    return 0;
#endif
}

FFTA_GLUE_API int FftaCs_HasProfiling(void)
{
#if FFTA_ENABLE_STAGE_PROFILING
    return 1;
#else
    return 0;
#endif
}

FFTA_GLUE_API int FftaCs_BuildInfo(char* buffer, int capacity)
{
    if (!buffer || capacity < 1) return -1;
#ifdef FFTA_USE_CMSIS_DSP
    const int cmsis = 1;
#else
    const int cmsis = 0;
#endif
#if FFTA_ENABLE_STAGE_PROFILING
    const int profiling = 1;
#else
    const int profiling = 0;
#endif
    int n = snprintf(buffer, (size_t)capacity,
                     "FFTA %s | CMSIS:%s | PROFILING:%s",
                     FFTA_LIB_VERSION,
                     cmsis ? "ON" : "OFF",
                     profiling ? "ON" : "OFF");
    return n;
}

/* backend: 0 = portable reference, 1 = CMSIS-DSP native fast.
 * Returns 0 on success; -3 when CMSIS is not compiled into this DLL
 * (the library itself would silently fall back to the reference - the
 * glue refuses to, so the caller always knows which engine ran);
 * -4 when fftSize < 32 (arm_rfft_fast minimum); -5 re-init failed. */
FFTA_GLUE_API int FftaCs_SetBackend(void* handle, int backend)
{
    FftaCsHandle* h = ffta_cs_live(handle);
    if (!h) return -1;
    if (backend != 0 && backend != 1) return -2;
#ifdef FFTA_USE_CMSIS_DSP
    if (backend == 1 && h->fftSize < 32u) return -4;
#else
    if (backend == 1) return -3;
#endif
    FFTA_Config cfg = h->cfg;
    cfg.backend = backend == 0 ? FFTA_BACKEND_PORTABLE_REFERENCE
                               : FFTA_BACKEND_NATIVE_FAST;
    if (FFTA_InitF32(&h->ctx, &cfg, &h->work) != FFTA_OK) {
        /* restore the previous (working) configuration */
        FFTA_Config previous = h->cfg;
        FFTA_InitF32(&h->ctx, &previous, &h->work);
        return -5;
    }
    h->cfg = cfg;
    return 0;
}

/* Q15 fixed-point FFT of a real block (length = power of two, >= 2).
 * Values outside +-1.0 are clamped by the Q15 quantizer. Returns the
 * one-sided bin count, or negative on error. Outputs are the UNSCALED
 * spectrum estimate: the kernel's block-scaled 1/N bins, de-quantized
 * and multiplied back by N (the documented fixed-point contract). */
FFTA_GLUE_API int FftaCs_Q15Spectrum(const float* input, uint32_t length,
                       float* outRe, float* outIm, int capacity)
{
    if (!input || !outRe || !outIm) return -1;
    if (length < 2u || (length & (length - 1u)) != 0u) return -3;
    const uint32_t bins = length / 2u + 1u;
    if ((uint32_t)capacity < bins) return -2;

    int16_t* qin = (int16_t*)malloc(length * sizeof(int16_t));
    /* R672: ask the library how much workspace it needs. This read
     * `3u * length`, which is what FFTA_FixedFftQ15WorkspaceU16()
     * returns TODAY -- a duplicated constant, not a mechanism. The
     * day the kernel needs more, the library grows and this buffer
     * does not, and a fixed-point FFT writes past the end of a heap
     * block inside a DLL. */
    const uint32_t wslen = FFTA_FixedFftQ15WorkspaceU16(length);
    int16_t* ws = (int16_t*)malloc(wslen * sizeof(int16_t));
    int16_t* qre = (int16_t*)malloc(bins * sizeof(int16_t));
    int16_t* qim = (int16_t*)malloc(bins * sizeof(int16_t));
    if (!qin || !ws || !qre || !qim) {
        free(qin); free(ws); free(qre); free(qim);
        return -4;
    }
    FFTA_F32ArrayToQ15(input, qin, length);
    FFTA_Status st = FFTA_FixedFftQ15(qin, length, qre, qim, ws, wslen);
    if (st == FFTA_OK) {
        for (uint32_t k = 0; k < bins; ++k) {
            outRe[k] = FFTA_Q15ToF32(qre[k]) * (float)length;
            outIm[k] = FFTA_Q15ToF32(qim[k]) * (float)length;
        }
    }
    free(qin); free(ws); free(qre); free(qim);
    return st == FFTA_OK ? (int)bins : -(10 + (int)st);
}

/* Q31 variant - same contract, ~20 dB tighter quantization. */
FFTA_GLUE_API int FftaCs_Q31Spectrum(const float* input, uint32_t length,
                       float* outRe, float* outIm, int capacity)
{
    if (!input || !outRe || !outIm) return -1;
    if (length < 2u || (length & (length - 1u)) != 0u) return -3;
    const uint32_t bins = length / 2u + 1u;
    if ((uint32_t)capacity < bins) return -2;

    int32_t* qin = (int32_t*)malloc(length * sizeof(int32_t));
    /* R672: ask the library how much workspace it needs. This read
     * `3u * length`, which is what FFTA_FixedFftQ31WorkspaceU32()
     * returns TODAY -- a duplicated constant, not a mechanism. The
     * day the kernel needs more, the library grows and this buffer
     * does not, and a fixed-point FFT writes past the end of a heap
     * block inside a DLL. */
    const uint32_t wslen = FFTA_FixedFftQ31WorkspaceU32(length);
    int32_t* ws = (int32_t*)malloc(wslen * sizeof(int32_t));
    int32_t* qre = (int32_t*)malloc(bins * sizeof(int32_t));
    int32_t* qim = (int32_t*)malloc(bins * sizeof(int32_t));
    if (!qin || !ws || !qre || !qim) {
        free(qin); free(ws); free(qre); free(qim);
        return -4;
    }
    FFTA_F32ArrayToQ31(input, qin, length);
    FFTA_Status st = FFTA_FixedFftQ31(qin, length, qre, qim, ws, wslen);
    if (st == FFTA_OK) {
        for (uint32_t k = 0; k < bins; ++k) {
            outRe[k] = FFTA_Q31ToF32(qre[k]) * (float)length;
            outIm[k] = FFTA_Q31ToF32(qim[k]) * (float)length;
        }
    }
    free(qin); free(ws); free(qre); free(qim);
    return st == FFTA_OK ? (int)bins : -(10 + (int)st);
}

/* Last FFTA_ProcessF32 stage profile, 14 uint64 slots (ns on host).
 * Returns 14 when profiling is compiled in, 0 when it is OFF (honest -
 * the caller shows "profiling off"), negative on argument errors. */
FFTA_GLUE_API int FftaCs_GetStageProfile(void* handle, uint64_t* slots, int capacity)
{
    FftaCsHandle* h = ffta_cs_live(handle);
    if (!h || !slots) return -1;
#if FFTA_ENABLE_STAGE_PROFILING
    if (capacity < 14) return -2;
    {
        const uint64_t* p = &h->lastProfile.copyTicks;
        for (int i = 0; i < 14; ++i) slots[i] = p[i];
    }
    return 14;
#else
    (void)capacity;
    return 0;
#endif
}
