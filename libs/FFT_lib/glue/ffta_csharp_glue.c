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

/* =====================================================================
 * v3 EXPORTS - window catalogue, filters, PSD, power analysis.
 *
 * These mirror, one for one, the capabilities the C# side previously
 * had to implement in managed code because FFTA did not have them
 * (FftaCapabilities.cs recorded each as a gap). Every function here is
 * a thin pass-through: the measurement logic lives in the library, so
 * the native and managed answers cannot drift.
 *
 * Buffers are caller-owned on the C# side too - nothing here allocates
 * except where the existing glue already did.
 * ================================================================== */

#include "ffta_window.h"
#include "ffta_ifft.h"
#include "ffta_iir.h"
#include "ffta_fir.h"
#include "ffta_psd.h"
#include "ffta_power.h"
#include "ffta_easy.h"
#include "ffta_cwt.h"
#include "ffta_emc.h"
#include "ffta_distortion.h"

/* ---- window catalogue -------------------------------------------- */

/* How many windows this build knows. Lets C# enumerate rather than
 * hard-code a list that can fall out of step. */
FFTA_GLUE_API int FftaCs_WindowCount(void)
{
    return (int)FFTA_WINDOW__COUNT;
}

/* Figures of merit for window `type`. Returns 0 on success. */
FFTA_GLUE_API int FftaCs_WindowInfo(int type, float* nenbw, float* bw3dB,
                                    float* sidelobeDb, float* flatnessDb,
                                    float* overlapPct, int* isFlatTop,
                                    int* isParametric)
{
    const FFTA_WindowInfo* i = FFTA_WindowInfoOf((FFTA_WindowType)type);
    if (!i) return -1;
    if (nenbw)        *nenbw = i->nenbw;
    if (bw3dB)        *bw3dB = i->bw3dB;
    if (sidelobeDb)   *sidelobeDb = i->sidelobeDb;
    if (flatnessDb)   *flatnessDb = i->flatnessDb;
    if (overlapPct)   *overlapPct = i->overlapPct;
    if (isFlatTop)    *isFlatTop = i->isFlatTop ? 1 : 0;
    if (isParametric) *isParametric = i->isParametric ? 1 : 0;
    return 0;
}

/* ASCII name of window `type` copied into `buffer`. */
FFTA_GLUE_API int FftaCs_WindowName(int type, char* buffer, int capacity)
{
    if (!buffer || capacity <= 0) return -1;
    const char* n = FFTA_WindowName((FFTA_WindowType)type);
    int i = 0;
    while (n[i] != '\0' && i < capacity - 1) { buffer[i] = n[i]; ++i; }
    buffer[i] = '\0';
    return i;
}

/* Generate window `type` of `length` points; returns coherent gain and
 * the true ENBW for the parameters actually used. */
FFTA_GLUE_API int FftaCs_CreateWindow(int type, float* window, int length,
                                      float kaiserBeta, float gaussianSigma,
                                      float tukeyAlpha, float planckEpsilon,
                                      float* coherentGain, float* enbwBins)
{
    if (!window || length <= 0) return -1;
    FFTA_WindowConfig cfg;
    memset(&cfg, 0, sizeof(cfg));
    cfg.type = (FFTA_WindowType)type;
    cfg.kaiserBeta = kaiserBeta;
    cfg.gaussianSigma = gaussianSigma;
    cfg.tukeyAlpha = tukeyAlpha;
    cfg.planckEpsilon = planckEpsilon;
    cfg.poissonAlpha = 2.0f;
    const FFTA_Status st = FFTA_CreateWindowF32(&cfg, window, (uint32_t)length,
                                                coherentGain, enbwBins);
    return (st == FFTA_OK) ? 0 : -(10 + (int)st);
}

FFTA_GLUE_API int FftaCs_RecommendWindow(int goal)
{
    return (int)FFTA_RecommendWindow((FFTA_WindowGoal)goal);
}

/* ---- complex transform / cepstrum -------------------------------- */

/* Full two-sided complex FFT of a real block (the transform the
 * library gained in v3). outRe/outIm need `length` entries each. */
FFTA_GLUE_API int FftaCs_ForwardComplex(const float* input, int length,
                                        float* outRe, float* outIm)
{
    if (!input || !outRe || !outIm || length <= 0) return -1;
    FFTA_Complex32* buf = (FFTA_Complex32*)malloc((size_t)length * sizeof(FFTA_Complex32));
    if (!buf) return -4;
    const FFTA_Status st = FFTA_ForwardRealF32(input, buf, (uint32_t)length, NULL);
    if (st == FFTA_OK) {
        for (int k = 0; k < length; ++k) { outRe[k] = buf[k].re; outIm[k] = buf[k].im; }
    }
    free(buf);
    return (st == FFTA_OK) ? 0 : -(10 + (int)st);
}

/* Complex IFFT -> real output. */
FFTA_GLUE_API int FftaCs_InverseComplex(const float* inRe, const float* inIm,
                                        int length, float* output)
{
    if (!inRe || !inIm || !output || length <= 0) return -1;
    FFTA_Complex32* buf = (FFTA_Complex32*)malloc((size_t)length * sizeof(FFTA_Complex32));
    if (!buf) return -4;
    for (int k = 0; k < length; ++k) { buf[k].re = inRe[k]; buf[k].im = inIm[k]; }
    const FFTA_Status st = FFTA_InverseRealFromComplexF32(buf, output, (uint32_t)length);
    free(buf);
    return (st == FFTA_OK) ? 0 : -(10 + (int)st);
}

FFTA_GLUE_API int FftaCs_RealCepstrum(const float* input, int length, float* cepstrum)
{
    if (!input || !cepstrum || length <= 0) return -1;
    FFTA_Complex32* buf = (FFTA_Complex32*)malloc((size_t)length * sizeof(FFTA_Complex32));
    if (!buf) return -4;
    const FFTA_Status st = FFTA_RealCepstrumF32(input, cepstrum, (uint32_t)length, buf);
    free(buf);
    return (st == FFTA_OK) ? 0 : -(10 + (int)st);
}

/* ---- time-domain filtering --------------------------------------- */

/* Design an IIR and filter a block in one call.
 *   family   0=Butterworth 1=Cheby1 2=Cheby2 3=Bessel
 *   response 0=LP 1=HP 2=BP 3=BS
 *   zeroPhase != 0 -> forward+reverse (no phase distortion)        */
/* NOTE: this ABI carries rippleDb but not stopDb, so a Chebyshev-II
 * design through here always gets the documented 40 dB default. That
 * is the library's own fallback (ffta_iir.h), not an accident of the
 * memset below -- but it does mean managed callers cannot ask for a
 * different stop band without a new entry point. Adding a parameter
 * here would break the P/Invoke signature, so it waits for one. */
FFTA_GLUE_API int FftaCs_IirFilter(const float* input, float* output, int length,
                                   int family, int response, int order,
                                   float sampleRate, float f1Hz, float f2Hz,
                                   float rippleDb, int zeroPhase)
{
    if (!input || !output || length <= 0) return -1;
    FFTA_IirSpec d;
    memset(&d, 0, sizeof(d));
    d.family = (FFTA_IirFamily)family;
    d.response = (FFTA_IirResponse)response;
    d.order = (uint32_t)order;
    d.sampleRate = sampleRate;
    d.cutoffHz = f1Hz;
    d.cutoff2Hz = f2Hz;
    d.rippleDb = rippleDb;

    FFTA_BiquadCascade c;
    FFTA_Status st = FFTA_IirDesign(&d, &c);
    if (st != FFTA_OK) return -(10 + (int)st);
    st = zeroPhase
       ? FFTA_BiquadProcessBlockZeroPhase(&c, input, output, (uint32_t)length)
       : FFTA_BiquadProcessBlock(&c, input, output, (uint32_t)length);
    return (st == FFTA_OK) ? 0 : -(10 + (int)st);
}

/* Magnitude response in dB of the same design, for plotting. */
FFTA_GLUE_API int FftaCs_IirResponse(int family, int response, int order,
                                     float sampleRate, float f1Hz, float f2Hz,
                                     float rippleDb, const float* freqHz,
                                     float* magDb, int points)
{
    if (!freqHz || !magDb || points <= 0) return -1;
    FFTA_IirSpec d;
    memset(&d, 0, sizeof(d));
    d.family = (FFTA_IirFamily)family;
    d.response = (FFTA_IirResponse)response;
    d.order = (uint32_t)order;
    d.sampleRate = sampleRate;
    d.cutoffHz = f1Hz;
    d.cutoff2Hz = f2Hz;
    d.rippleDb = rippleDb;

    FFTA_BiquadCascade c;
    const FFTA_Status st = FFTA_IirDesign(&d, &c);
    if (st != FFTA_OK) return -(10 + (int)st);
    for (int i = 0; i < points; ++i) magDb[i] = FFTA_BiquadMagnitudeDb(&c, freqHz[i]);
    return 0;
}

/* Mains hum removal (f0 + harmonics), zero-phase. */
FFTA_GLUE_API int FftaCs_MainsNotch(const float* input, float* output, int length,
                                    float sampleRate, float mainsHz,
                                    int harmonics, float q)
{
    if (!input || !output || length <= 0) return -1;
    FFTA_BiquadCascade c;
    FFTA_Status st = FFTA_IirMainsNotch(&c, sampleRate, mainsHz,
                                        (uint32_t)harmonics, q);
    if (st != FFTA_OK) return -(10 + (int)st);
    st = FFTA_BiquadProcessBlockZeroPhase(&c, input, output, (uint32_t)length);
    return (st == FFTA_OK) ? 0 : -(10 + (int)st);
}

FFTA_GLUE_API int FftaCs_AWeight(const float* input, float* output, int length,
                                 float sampleRate)
{
    if (!input || !output || length <= 0) return -1;
    FFTA_BiquadCascade c;
    FFTA_Status st = FFTA_IirAWeighting(&c, sampleRate);
    if (st != FFTA_OK) return -(10 + (int)st);
    st = FFTA_BiquadProcessBlockZeroPhase(&c, input, output, (uint32_t)length);
    return (st == FFTA_OK) ? 0 : -(10 + (int)st);
}

/* ---- envelope demodulation --------------------------------------- */
FFTA_GLUE_API int FftaCs_EnvelopeDemodulate(const float* input, float* envelope,
                                            int length, float sampleRate,
                                            float bandLowHz, float bandHighHz)
{
    if (!input || !envelope || length <= 0) return -1;
    FFTA_Complex32* sp = (FFTA_Complex32*)malloc((size_t)length * sizeof(FFTA_Complex32));
    float* tmp = (float*)malloc((size_t)length * sizeof(float));
    if (!sp || !tmp) { free(sp); free(tmp); return -4; }
    const FFTA_Status st = FFTA_EnvelopeDemodulateF32(input, envelope,
                                                      (uint32_t)length, sampleRate,
                                                      bandLowHz, bandHighHz, sp, tmp);
    free(sp); free(tmp);
    return (st == FFTA_OK) ? 0 : -(10 + (int)st);
}

/* ---- Welch PSD ---------------------------------------------------- */

/* Returns the bin count on success, negative on failure.
 * scaling 0=density(V^2/Hz) 1=spectrum(V^2) 2=rms                   */
FFTA_GLUE_API int FftaCs_WelchPsd(const float* input, int inputLength,
                                  int segmentLength, int overlapPercent,
                                  int windowType, float sampleRate, int scaling,
                                  float* psd, float* binWidthHz,
                                  float* enbwBins, int* segmentsUsed)
{
    if (!input || !psd || segmentLength <= 0) return -1;
    FFTA_PsdConfig cfg;
    memset(&cfg, 0, sizeof(cfg));
    cfg.segmentLength = (uint32_t)segmentLength;
    cfg.overlapPercent = (uint32_t)overlapPercent;
    cfg.window = (FFTA_WindowType)windowType;
    cfg.windowCfg.kaiserBeta = 8.6f;
    cfg.windowCfg.gaussianSigma = 0.4f;   /* == FFTA_DefaultConfig */
    cfg.windowCfg.tukeyAlpha = 0.5f;
    cfg.windowCfg.planckEpsilon = 0.1f;
    cfg.windowCfg.poissonAlpha = 2.0f;
    cfg.sampleRate = sampleRate;
    cfg.scaling = (FFTA_PsdScaling)scaling;
    cfg.removeMeanPerSegment = true;

    float* st_ = (float*)malloc((size_t)segmentLength * sizeof(float));
    float* sw_ = (float*)malloc((size_t)segmentLength * sizeof(float));
    FFTA_Complex32* sp = (FFTA_Complex32*)malloc((size_t)segmentLength * sizeof(FFTA_Complex32));
    if (!st_ || !sw_ || !sp) { free(st_); free(sw_); free(sp); return -4; }

    FFTA_PsdResult r;
    memset(&r, 0, sizeof(r));
    const FFTA_Status st = FFTA_WelchPsdF32(input, (uint32_t)inputLength, &cfg,
                                            psd, &r, st_, sw_, sp);
    free(st_); free(sw_); free(sp);
    if (st != FFTA_OK) return -(10 + (int)st);
    if (binWidthHz)   *binWidthHz = r.binWidthHz;
    if (enbwBins)     *enbwBins = r.enbwBins;
    if (segmentsUsed) *segmentsUsed = (int)r.segmentsUsed;
    return (int)r.bins;
}

FFTA_GLUE_API float FftaCs_BandPower(const float* psd, int bins, float binWidthHz,
                                     float lowHz, float highHz, int scaling)
{
    if (!psd || bins <= 0) return 0.0f;
    return FFTA_BandPowerF32(psd, (uint32_t)bins, binWidthHz, lowHz, highHz,
                             (FFTA_PsdScaling)scaling);
}

FFTA_GLUE_API int FftaCs_OccupiedBandwidth(const float* psd, int bins,
                                           float binWidthHz, float fraction,
                                           float* lowHz, float* highHz)
{
    if (!psd || bins <= 0) return -1;
    const FFTA_Status st = FFTA_OccupiedBandwidthF32(psd, (uint32_t)bins,
                                                     binWidthHz, fraction,
                                                     lowHz, highHz);
    return (st == FFTA_OK) ? 0 : -(10 + (int)st);
}

FFTA_GLUE_API float FftaCs_Acpr(const float* psd, int bins, float binWidthHz,
                                float centerHz, float channelWidthHz, float offsetHz)
{
    if (!psd || bins <= 0) return 0.0f;
    return FFTA_AcprF32(psd, (uint32_t)bins, binWidthHz, centerHz,
                        channelWidthHz, offsetHz);
}

/* ---- power-electronics analysis ----------------------------------- */

/* Ripple: 10 floats out -> dc, pkpk, rms, percent, dominantHz,
 * dominantAmp, fundRms, harmRms, broadbandRms, switchingRatio */
FFTA_GLUE_API int FftaCs_AnalyzeRipple(const float* timeSamples, int timeLength,
                                       const float* magnitude, int spectrumLength,
                                       int fftSize, float sampleRate,
                                       float minRippleHz, float* out10)
{
    if (!out10) return -1;
    FFTA_RippleResult r;
    const FFTA_Status st = FFTA_AnalyzeRipple(timeSamples, (uint32_t)timeLength,
                                              magnitude, (uint32_t)spectrumLength,
                                              (uint32_t)fftSize, sampleRate,
                                              minRippleHz, &r);
    if (st != FFTA_OK) return -(10 + (int)st);
    out10[0] = r.dcLevel;      out10[1] = r.ripplePkPk;
    out10[2] = r.rippleRms;    out10[3] = r.ripplePercent;
    out10[4] = r.dominantHz;   out10[5] = r.dominantAmplitude;
    out10[6] = r.fundamentalRms; out10[7] = r.harmonicRms;
    out10[8] = r.broadbandRms; out10[9] = r.switchingRatio;
    return 0;
}

/* Switching: 7 floats -> fundHz, amp, harmonicsFound, combScore,
 * thdPercent, spreadSpectrum(0/1), spreadWidthHz */
FFTA_GLUE_API int FftaCs_FindSwitching(const float* magnitude, int spectrumLength,
                                       int fftSize, float sampleRate,
                                       float minHz, float maxHz, float* out7)
{
    if (!magnitude || !out7) return -1;
    FFTA_SwitchingResult r;
    const FFTA_Status st = FFTA_FindSwitching(magnitude, (uint32_t)spectrumLength,
                                              (uint32_t)fftSize, sampleRate,
                                              minHz, maxHz, &r);
    if (st != FFTA_OK) return -(10 + (int)st);
    out7[0] = r.fundamentalHz; out7[1] = r.fundamentalAmplitude;
    out7[2] = (float)r.harmonicsFound; out7[3] = r.combScore;
    out7[4] = r.thdPercent; out7[5] = r.spreadSpectrum ? 1.0f : 0.0f;
    out7[6] = r.spreadWidthHz;
    return 0;
}

/* Sidebands: 5 floats -> carrierHz, spacingHz, pairs, depth, worstDbc */
FFTA_GLUE_API int FftaCs_AnalyzeSidebands(const float* magnitude, int spectrumLength,
                                          int fftSize, float sampleRate,
                                          float carrierHz, float searchSpanHz,
                                          float* out5)
{
    if (!magnitude || !out5) return -1;
    FFTA_SidebandResult r;
    const FFTA_Status st = FFTA_AnalyzeSidebands(magnitude, (uint32_t)spectrumLength,
                                                 (uint32_t)fftSize, sampleRate,
                                                 carrierHz, searchSpanHz, &r);
    if (st != FFTA_OK) return -(10 + (int)st);
    out5[0] = r.carrierHz; out5[1] = r.spacingHz;
    out5[2] = (float)r.pairsFound; out5[3] = r.modulationDepth;
    out5[4] = r.worstSidebandDbc;
    return 0;
}

/* Harmonic limits. Per harmonic 6 floats are written into `rows`:
 * order, frequencyHz, amplitude, percentOfFund, limit, pass(0/1).
 * Returns the harmonic count; summary4 gets fundHz, fundAmp,
 * thdPercent, overallPass. */
FFTA_GLUE_API int FftaCs_CheckHarmonicLimits(const float* magnitude,
                                             int spectrumLength, int fftSize,
                                             float sampleRate, float lineHz,
                                             int maxOrder, int standard,
                                             float* rows, int rowCapacity,
                                             float* summary4)
{
    if (!magnitude || !rows || !summary4) return -1;
    FFTA_HarmonicCompliance c;
    const FFTA_Status st = FFTA_CheckHarmonicLimits(magnitude, (uint32_t)spectrumLength,
                                                    (uint32_t)fftSize, sampleRate,
                                                    lineHz, (uint32_t)maxOrder,
                                                    (FFTA_HarmonicStandard)standard, &c);
    if (st != FFTA_OK) return -(10 + (int)st);
    summary4[0] = c.fundamentalHz; summary4[1] = c.fundamentalAmplitude;
    summary4[2] = c.thdPercent;    summary4[3] = c.overallPass ? 1.0f : 0.0f;

    int n = (int)c.count;
    if (n > rowCapacity) n = rowCapacity;
    for (int i = 0; i < n; ++i) {
        float* r = &rows[i * 6];
        r[0] = (float)c.harmonic[i].order;
        r[1] = c.harmonic[i].frequencyHz;
        r[2] = c.harmonic[i].amplitude;
        r[3] = c.harmonic[i].percentOfFund;
        r[4] = c.harmonic[i].limit;
        r[5] = c.harmonic[i].pass ? 1.0f : 0.0f;
    }
    return n;
}

/* Noise attribution. Per source 4 floats: frequencyHz, amplitude, dbc,
 * kind. Returns the count written. */
FFTA_GLUE_API int FftaCs_ClassifyNoise(const float* magnitude, int spectrumLength,
                                       int fftSize, float sampleRate,
                                       float mainsHz, float switchingHz,
                                       float thresholdDbc, float* rows,
                                       int rowCapacity)
{
    if (!magnitude || !rows || rowCapacity <= 0) return -1;
    FFTA_NoiseSource* src = (FFTA_NoiseSource*)malloc((size_t)rowCapacity * sizeof(FFTA_NoiseSource));
    if (!src) return -4;
    uint32_t n = (uint32_t)rowCapacity;
    const FFTA_Status st = FFTA_ClassifyNoise(magnitude, (uint32_t)spectrumLength,
                                              (uint32_t)fftSize, sampleRate,
                                              mainsHz, switchingHz, thresholdDbc,
                                              src, &n);
    if (st == FFTA_OK) {
        for (uint32_t i = 0; i < n; ++i) {
            rows[i * 4 + 0] = src[i].frequencyHz;
            rows[i * 4 + 1] = src[i].amplitude;
            rows[i * 4 + 2] = src[i].dbc;
            rows[i * 4 + 3] = (float)src[i].kind;
        }
    }
    free(src);
    return (st == FFTA_OK) ? (int)n : -(10 + (int)st);
}

/* ---- Morlet scalogram --------------------------------------------- */

/* Sizing, so the C# side can allocate before it calls.
 * out4 = scaleCount, transformLength, workComplex, minimumSamples. */
FFTA_GLUE_API int FftaCs_CwtPlan(int samples, int octaves, int voices, int* out4)
{
    if (!out4) return -1;
    out4[0] = (int)FFTA_CwtScaleCount((uint32_t)octaves, (uint32_t)voices);
    out4[1] = (int)FFTA_CwtTransformLength((uint32_t)samples, (uint32_t)octaves,
                                           (uint32_t)voices);
    out4[2] = (int)FFTA_CwtWorkComplex((uint32_t)samples, (uint32_t)octaves,
                                       (uint32_t)voices);
    out4[3] = (int)FFTA_CwtMinimumSamples((uint32_t)octaves, (uint32_t)voices);
    return out4[0] > 0 ? 0 : -2;
}

FFTA_GLUE_API float FftaCs_CwtScaleFrequency(float scaleSamples, float sampleRate)
{
    return FFTA_CwtScaleFrequencyHz(scaleSamples, sampleRate);
}

/* The transform. magnitudeSq is row-major scaleCount x samples; the
 * three per-scale arrays hold scaleCount entries each. Returns the
 * scale count, negative on failure. */
FFTA_GLUE_API int FftaCs_CwtAnalyze(const float* samples, int n,
                                    float sampleRate, int octaves, int voices,
                                    float* scaleSamples, float* frequencyHz,
                                    float* coiSamples, float* magnitudeSq)
{
    if (!samples || !scaleSamples || !frequencyHz || !coiSamples || !magnitudeSq) {
        return -1;
    }
    const uint32_t wc = FFTA_CwtWorkComplex((uint32_t)n, (uint32_t)octaves,
                                            (uint32_t)voices);
    if (wc == 0u) return -2;
    FFTA_Complex32* work = (FFTA_Complex32*)malloc((size_t)wc * sizeof(FFTA_Complex32));
    if (!work) return -4;

    FFTA_CwtConfig cfg;
    cfg.sampleRateHz = sampleRate;
    cfg.octaves = (uint32_t)octaves;
    cfg.voices = (uint32_t)voices;

    FFTA_CwtResult r;
    memset(&r, 0, sizeof(r));
    r.scaleSamples = scaleSamples;
    r.frequencyHz = frequencyHz;
    r.coiSamples = coiSamples;
    r.magnitudeSq = magnitudeSq;

    const FFTA_Status st = FFTA_CwtAnalyzeF32(samples, (uint32_t)n, &cfg, &r, work, wc);
    free(work);
    return (st == FFTA_OK) ? (int)r.scaleCount : -(10 + (int)st);
}

/* The ridge over an already-computed scalogram. */
FFTA_GLUE_API int FftaCs_CwtRidge(const float* magnitudeSq, const float* frequencyHz,
                                  const float* coiSamples, int scaleCount, int samples,
                                  float sampleRate, int excludeCoi,
                                  float* ridgeHz, float* ridgeMagnitude)
{
    if (!magnitudeSq || !frequencyHz || !coiSamples) return -1;
    FFTA_CwtResult r;
    memset(&r, 0, sizeof(r));
    r.scaleCount = (uint32_t)scaleCount;
    r.samples = (uint32_t)samples;
    r.sampleRateHz = sampleRate;
    r.frequencyHz = (float*)frequencyHz;
    r.coiSamples = (float*)coiSamples;
    r.magnitudeSq = (float*)magnitudeSq;
    const FFTA_Status st = FFTA_CwtRidgeF32(&r, excludeCoi ? true : false,
                                            ridgeHz, ridgeMagnitude);
    return (st == FFTA_OK) ? 0 : -(10 + (int)st);
}

FFTA_GLUE_API int FftaCs_CwtScaleEnergy(const float* magnitudeSq,
                                        const float* coiSamples,
                                        int scaleCount, int samples, float* energy)
{
    if (!magnitudeSq || !coiSamples || !energy) return -1;
    FFTA_CwtResult r;
    memset(&r, 0, sizeof(r));
    r.scaleCount = (uint32_t)scaleCount;
    r.samples = (uint32_t)samples;
    r.magnitudeSq = (float*)magnitudeSq;
    r.coiSamples = (float*)coiSamples;
    const FFTA_Status st = FFTA_CwtScaleEnergyF32(&r, energy);
    return (st == FFTA_OK) ? 0 : -(10 + (int)st);
}

/* ---- EMC: CISPR detectors, limit lines, dBuV --------------------- */

FFTA_GLUE_API float FftaCs_DbuVRmsFromDbVPeak(float dbVPeak, float correctionDb)
{
    return FFTA_DbuVRmsFromDbVPeak(dbVPeak, correctionDb);
}

FFTA_GLUE_API float FftaCs_DbuVRmsFromAmplitude(float amplitudePeak, float correctionDb)
{
    return FFTA_DbuVRmsFromAmplitude(amplitudePeak, correctionDb);
}

/* The detector is stateful, so the C# side holds the three state
 * arrays and passes them in. band: 0 = A, 1 = B (150 kHz-30 MHz),
 * 2 = C/D (30 MHz-1 GHz, R689). 1 keeps its old meaning and its old
 * constants, so existing managed callers are unaffected. `frames` carries
 * the feed count in and out so the precharge rule survives the
 * boundary without a native handle. */
FFTA_GLUE_API int FftaCs_CisprFeed(const float* envelopeLinear, const float* db,
                                   int bins, int band, float dtSeconds,
                                   float chargeMs, float dischargeMs, float averageMs,
                                   float* qpState, float* avgState, float* peakState,
                                   int* frames)
{
    if (!qpState || !avgState || !peakState || !frames || bins <= 0) return -1;
    if (!envelopeLinear && !db) return -1;

    FFTA_CisprDetector d;
    d.qp = qpState; d.avg = avgState; d.peak = peakState;
    d.bins = (uint32_t)bins;
    d.frames = (uint32_t)(*frames);
    /* R689 (FFT audit M-4): ask the library for the band's constants
     * instead of keeping a second copy of the table here. This copy
     * is exactly how band C/D would have stayed wrong on the managed
     * side after the core was fixed. band: 0 = A, 1 = B, 2 = C/D;
     * anything else is refused rather than silently treated as B. */
    if (FFTA_CisprBandTimes((FFTA_CisprBand)band, &d.chargeMs,
                            &d.dischargeMs) != FFTA_OK) {
        return -1;
    }
    d.averageMs = FFTA_CISPR_AVERAGE_MS;
    if (chargeMs > 0.0f && dischargeMs > 0.0f && averageMs > 0.0f) {
        (void)FFTA_CisprSetTimes(&d, chargeMs, dischargeMs, averageMs);
    }

    const FFTA_Status st = envelopeLinear
        ? FFTA_CisprFeedLinear(&d, envelopeLinear, (uint32_t)bins, dtSeconds)
        : FFTA_CisprFeedDb(&d, db, (uint32_t)bins, dtSeconds);
    if (st != FFTA_OK) return -(10 + (int)st);
    *frames = (int)d.frames;
    return 0;
}

/* kind: 0 = quasi-peak, 1 = average, 2 = peak. */
FFTA_GLUE_API int FftaCs_CisprTraceDb(const float* qpState, const float* avgState,
                                      const float* peakState, int bins, int kind,
                                      float floorDb, float* outDb)
{
    if (!qpState || !avgState || !peakState || !outDb || bins <= 0) return -1;
    FFTA_CisprDetector d;
    d.qp = (float*)qpState; d.avg = (float*)avgState; d.peak = (float*)peakState;
    d.bins = (uint32_t)bins; d.frames = 1u;
    d.chargeMs = FFTA_CISPR_BCD_CHARGE_MS;
    d.dischargeMs = FFTA_CISPR_BCD_DISCHARGE_MS;
    d.averageMs = FFTA_CISPR_AVERAGE_MS;
    const FFTA_Status st = FFTA_CisprTraceDb(&d, kind, outDb, (uint32_t)bins, floorDb);
    return (st == FFTA_OK) ? 0 : -(10 + (int)st);
}

/* preset: 0 = CISPR32 class B QP, 1 = class B average, 2 = class A QP.
 * Custom lines come in through mhz/dbuv when preset < 0. */
static int glue_limit_line(FFTA_LimitLine* line, int preset,
                           const float* mhz, const float* dbuv, int count)
{
    FFTA_Status st;
    switch (preset) {
    case 0:  st = FFTA_LimitLineCispr32ClassBQp(line); break;
    case 1:  st = FFTA_LimitLineCispr32ClassBAverage(line); break;
    case 2:  st = FFTA_LimitLineCispr32ClassAQp(line); break;
    default:
        if (!mhz || !dbuv || count < 2) return -1;
        st = FFTA_LimitLineSet(line, mhz, dbuv, (uint32_t)count);
        break;
    }
    return (st == FFTA_OK) ? 0 : -(10 + (int)st);
}

/* Returns 1 and writes the limit when inside the span, 0 when outside
 * (NOT a pass), negative on an argument error. */
FFTA_GLUE_API int FftaCs_LimitLineValue(int preset, const float* mhzPts,
                                        const float* dbuvPts, int count,
                                        float atMhz, float* limitDbuv)
{
    FFTA_LimitLine line;
    const int rc = glue_limit_line(&line, preset, mhzPts, dbuvPts, count);
    if (rc != 0) return rc;
    if (!limitDbuv) return -1;
    return FFTA_LimitLineValueAtMhz(&line, atMhz, limitDbuv) ? 1 : 0;
}

/* out6 = judged, pass, worstMarginDb, worstFrequencyHz,
 *        firstViolationHz (-1 = none), binsJudged.
 * Returns the violating-bin count, negative on failure. */
FFTA_GLUE_API int FftaCs_LimitLineEvaluate(int preset, const float* mhzPts,
                                           const float* dbuvPts, int count,
                                           const float* frequenciesHz,
                                           const float* dbuv, int bins,
                                           float* out6)
{
    if (!frequenciesHz || !dbuv || !out6 || bins <= 0) return -1;
    FFTA_LimitLine line;
    const int rc = glue_limit_line(&line, preset, mhzPts, dbuvPts, count);
    if (rc != 0) return rc;

    FFTA_LimitVerdict v;
    const FFTA_Status st = FFTA_LimitLineEvaluate(&line, frequenciesHz, dbuv,
                                                  (uint32_t)bins, &v);
    if (st != FFTA_OK) return -(10 + (int)st);
    out6[0] = v.judged ? 1.0f : 0.0f;
    out6[1] = v.pass ? 1.0f : 0.0f;
    out6[2] = v.worstMarginDb;
    out6[3] = v.worstFrequencyHz;
    out6[4] = v.firstViolationHz;
    out6[5] = (float)v.binsJudged;
    return (int)v.binsViolating;
}

/* ---- THD+N and two-tone IMD --------------------------------------- */

/* out6 = fundamentalHz, fundamentalAmplitude, thdPlusNPercent,
 *        thdPlusNDb, sinadDb, enobBits. */
FFTA_GLUE_API int FftaCs_ThdPlusN(const float* re, const float* im, int bins,
                                  int fftSize, float sampleRate, int guardBins,
                                  float* out6)
{
    if (!re || !im || !out6 || bins <= 0) return -1;
    FFTA_Complex32* sp = (FFTA_Complex32*)malloc((size_t)bins * sizeof(FFTA_Complex32));
    if (!sp) return -4;
    for (int k = 0; k < bins; ++k) { sp[k].re = re[k]; sp[k].im = im[k]; }

    FFTA_ThdPlusNResult r;
    const FFTA_Status st = FFTA_ThdPlusNF32(sp, (uint32_t)bins, (uint32_t)fftSize,
                                            sampleRate, (uint32_t)guardBins, &r);
    free(sp);
    if (st != FFTA_OK) return -(10 + (int)st);
    out6[0] = r.fundamentalHz;   out6[1] = r.fundamentalAmplitude;
    out6[2] = r.thdPlusNPercent; out6[3] = r.thdPlusNDb;
    out6[4] = r.sinadDb;         out6[5] = r.enobBits;
    return 0;
}

/* out10 = f1Hz, f2Hz, f1Amp, f2Amp, imdPercent, imdDb, productCount,
 *         imd3Db, worstProductHz, worstProductDbc. */
FFTA_GLUE_API int FftaCs_ImdTwoTone(const float* re, const float* im, int bins,
                                    int fftSize, float sampleRate, int guardBins,
                                    int minSeparationBins, float* out10)
{
    if (!re || !im || !out10 || bins <= 0) return -1;
    FFTA_Complex32* sp = (FFTA_Complex32*)malloc((size_t)bins * sizeof(FFTA_Complex32));
    if (!sp) return -4;
    for (int k = 0; k < bins; ++k) { sp[k].re = re[k]; sp[k].im = im[k]; }

    FFTA_ImdResult r;
    const FFTA_Status st = FFTA_ImdTwoToneF32(sp, (uint32_t)bins, (uint32_t)fftSize,
                                              sampleRate, (uint32_t)guardBins,
                                              (uint32_t)minSeparationBins, &r);
    free(sp);
    if (st != FFTA_OK) return -(10 + (int)st);
    out10[0] = r.f1Hz;        out10[1] = r.f2Hz;
    out10[2] = r.f1Amplitude; out10[3] = r.f2Amplitude;
    out10[4] = r.imdPercent;  out10[5] = r.imdDb;
    out10[6] = (float)r.productCount;
    out10[7] = r.imd3Db;      out10[8] = r.worstProductHz;
    out10[9] = r.worstProductDbc;
    return 0;
}
