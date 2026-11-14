/* =====================================================================
 * ENF OcsFFT — host conformance tests for the C# P/Invoke glue (R672).
 *
 * WHY THIS FILE EXISTS. Before R672 the glue was the only C in the tree
 * with no test at all: it is compiled exclusively by a Windows .bat that
 * no battery runs. It is also the only C that can take the whole
 * application down, because it executes inside the CLR's process with
 * no managed frame to catch anything. X1 records an unexplained
 * 0xc0000005 in CoreCLR; the untested file is the one that produces
 * that exception code.
 *
 * The laws below are the ones a flat handle API has to keep:
 *   - a live handle answers;
 *   - a NULL handle is refused (what a disposed wrapper passes);
 *   - a STALE handle is refused (what a Stop racing a reader passes) --
 *     measured before the fix: 513 bins out of freed memory, and
 *     757,935,406 once the allocator reused the block, which the C#
 *     wrapper turns into `new float[757935406]`;
 *   - a double Destroy is safe;
 *   - a nullable getter is never dereferenced;
 *   - the fixed-point workspace is the size the LIBRARY asks for, not a
 *     constant copied into the caller.
 *
 * Build (host): see tools/firmware_host_battery.py, which compiles this
 * with the FFTA sources and the glue, twice (plain and sanitized).
 * ===================================================================== */

#define _POSIX_C_SOURCE 200809L
#include <stdio.h>
#include <stdlib.h>
#include <string.h>
#include <stdint.h>

#include "fft_analyzer.h"
#include "ffta_memory.h"
#include "ffta_fft_fixed.h"

/* the glue's exported surface (it has no header: the consumer is C#) */
extern void *FftaCs_Create(uint32_t fftSize, float fs, int windowType);
extern void  FftaCs_Destroy(void *handle);
extern int   FftaCs_Probe(void);
extern int   FftaCs_Process(void *handle, const float *input, uint32_t length);
extern int   FftaCs_Bins(void *handle);
extern int   FftaCs_GetMagnitude(void *handle, float *magnitude, int capacity);
extern int   FftaCs_GetSpectrum(void *handle, float *re, float *im, int capacity);
extern int   FftaCs_SetBackend(void *handle, int backend);
extern int   FftaCs_GetStageProfile(void *handle, uint64_t *slots, int capacity);
extern int   FftaCs_Inverse(void *handle, const float *re, const float *im,
                            int bins, float *timeOutput, int outputLength);
extern float FftaCs_FundamentalHz(void *handle);
extern float FftaCs_ThdPercent(void *handle);
extern int   FftaCs_Q15Spectrum(const float *input, uint32_t length,
                                float *outRe, float *outIm, int capacity);
extern int   FftaCs_Q31Spectrum(const float *input, uint32_t length,
                                float *outRe, float *outIm, int capacity);
extern int   FftaCs_IirFilter(const float *input, float *output, int length,
                              int family, int response, int order,
                              float sampleRate, float f1Hz, float f2Hz,
                              float rippleDb, int zeroPhase);
extern int   FftaCs_IirResponse(int family, int response, int order,
                                float sampleRate, float f1Hz, float f2Hz,
                                float rippleDb, const float *freqHz,
                                float *magDb, int points);

static int passed, failed;

static void check(const char *name, int ok)
{
    if (ok) {
        passed++;
    } else {
        failed++;
        printf("  FAIL  %s\n", name);
    }
}

#define N 1024u
#define BINS (N / 2u + 1u)

int main(void)
{
    static float in[N], mag[BINS], re[BINS], im[BINS], tim[N];
    uint64_t slots[14];
    uint32_t i;

    setvbuf(stdout, NULL, _IONBF, 0);
    for (i = 0; i < N; ++i) {
        in[i] = 0.5f * (float)((i % 64u) < 32u ? 1 : -1);
    }

    /* ---------------- a live handle answers ---------------- */
    check("probe magic", FftaCs_Probe() == 0x41465446);

    void *h = FftaCs_Create(N, 48000.0f, 0);
    check("create returns a handle", h != NULL);
    check("live: bins", FftaCs_Bins(h) == (int)BINS);
    check("live: process", FftaCs_Process(h, in, N) == 0);
    check("live: magnitude", FftaCs_GetMagnitude(h, mag, (int)BINS) == (int)BINS);
    check("live: spectrum", FftaCs_GetSpectrum(h, re, im, (int)BINS) == (int)BINS);
    check("live: fundamental is finite", FftaCs_FundamentalHz(h) >= 0.0f);
    check("live: thd is finite", FftaCs_ThdPercent(h) >= 0.0f);
    check("live: inverse", FftaCs_Inverse(h, re, im, (int)BINS, tim, (int)N) == 0);
    check("live: profile slots", FftaCs_GetStageProfile(h, slots, 14) >= 0);

    /* a capacity smaller than the bin count must be refused, not write past */
    check("short capacity refused (magnitude)",
          FftaCs_GetMagnitude(h, mag, (int)BINS - 1) == -2);
    check("short capacity refused (spectrum)",
          FftaCs_GetSpectrum(h, re, im, (int)BINS - 1) == -2);

    /* ---------------- NULL: what a disposed wrapper passes ------------- */
    check("null: bins", FftaCs_Bins(NULL) == -1);
    check("null: process", FftaCs_Process(NULL, in, N) == -1);
    check("null: magnitude", FftaCs_GetMagnitude(NULL, mag, (int)BINS) == -1);
    check("null: spectrum", FftaCs_GetSpectrum(NULL, re, im, (int)BINS) == -1);
    check("null: setbackend", FftaCs_SetBackend(NULL, 0) == -1);
    check("null: profile", FftaCs_GetStageProfile(NULL, slots, 14) == -1);
    check("null: inverse", FftaCs_Inverse(NULL, re, im, (int)BINS, tim, (int)N) == -1);
    check("null: destroy is a no-op", (FftaCs_Destroy(NULL), 1));

    /* ---------------- STALE: what a Stop racing a reader passes --------
     * R672 (X1). This is the whole point of the round. Before the
     * liveness cookie every one of these answered from freed memory. */
    void *stale = h;
    FftaCs_Destroy(h);

    check("stale: bins refused", FftaCs_Bins(stale) == -1);
    check("stale: process refused", FftaCs_Process(stale, in, N) == -1);
    check("stale: magnitude refused",
          FftaCs_GetMagnitude(stale, mag, (int)BINS) == -1);
    check("stale: spectrum refused",
          FftaCs_GetSpectrum(stale, re, im, (int)BINS) == -1);
    check("stale: setbackend refused", FftaCs_SetBackend(stale, 0) == -1);
    check("stale: profile refused", FftaCs_GetStageProfile(stale, slots, 14) == -1);
    check("stale: inverse refused",
          FftaCs_Inverse(stale, re, im, (int)BINS, tim, (int)N) == -1);
    check("stale: fundamental is 0, not freed memory",
          FftaCs_FundamentalHz(stale) == 0.0f);
    check("stale: double destroy is safe", (FftaCs_Destroy(stale), 1));

    /* and again once the allocator has handed the block out: the case
     * that produced 757,935,406 bins before the fix */
    void *squat[64];
    for (i = 0; i < 64; ++i) {
        squat[i] = malloc(sizeof(void *) * 96);
        memset(squat[i], 0x5A, sizeof(void *) * 96);
    }
    check("stale after heap reuse: bins refused", FftaCs_Bins(stale) == -1);
    check("stale after heap reuse: magnitude refused",
          FftaCs_GetMagnitude(stale, mag, (int)BINS) == -1);
    for (i = 0; i < 64; ++i) {
        free(squat[i]);
    }

    /* ---------------- the nullable getters ----------------------------
     * FFTA_InitF32 memsets the context before several of its own failure
     * returns, so "live handle, dead context" is reachable inside the
     * library. The getters are documented to answer NULL for it. */
    {
        FFTA_Context ctx;
        memset(&ctx, 0, sizeof ctx);
        check("library getters are nullable (magnitude)",
              FFTA_GetMagnitudeF32(&ctx) == NULL);
        check("library getters are nullable (spectrum)",
              FFTA_GetSpectrumF32(&ctx) == NULL);
        check("library getters are nullable (phase)",
              FFTA_GetPhaseF32(&ctx) == NULL);
        check("and nullable for a NULL context",
              FFTA_GetMagnitudeF32(NULL) == NULL);
    }

    /* ---------------- the fixed-point workspace -----------------------
     * The glue must size the scratch from the library's own answer. */
    check("Q15 workspace is the library's number",
          FFTA_FixedFftQ15WorkspaceU16(N) >= 3u * N);
    check("Q31 workspace is the library's number",
          FFTA_FixedFftQ31WorkspaceU32(N) >= 3u * N);
    check("Q15 spectrum runs", FftaCs_Q15Spectrum(in, N, re, im, (int)BINS) == (int)BINS);
    check("Q31 spectrum runs", FftaCs_Q31Spectrum(in, N, re, im, (int)BINS) == (int)BINS);
    check("Q15 refuses a short capacity",
          FftaCs_Q15Spectrum(in, N, re, im, (int)BINS - 1) == -2);
    check("Q31 refuses a short capacity",
          FftaCs_Q31Spectrum(in, N, re, im, (int)BINS - 1) == -2);
    check("Q15 refuses a non-power-of-two", FftaCs_Q15Spectrum(in, 100u, re, im, 51) == -3);
    check("Q31 refuses a non-power-of-two", FftaCs_Q31Spectrum(in, 100u, re, im, 51) == -3);
    check("Q15 refuses NULL", FftaCs_Q15Spectrum(NULL, N, re, im, (int)BINS) == -1);
    check("Q31 refuses NULL", FftaCs_Q31Spectrum(in, N, NULL, im, (int)BINS) == -1);

    /* ---------------- R690: the IIR designer across the ABI ----------
     * Band types used to come back as -(10 + FFTA_ERR_UNSUPPORTED)
     * from this entry point, because the designer could not build
     * them at all. They work now, so the glue has to prove it -- and
     * prove the edges land where each family defines them. */
    {
        float fq[3], db[3], sig[256], out[256];
        int rc;

        fq[0] = 100.0f; fq[1] = 1000.0f; fq[2] = 10000.0f;

        rc = FftaCs_IirResponse(0, 2, 4, 48000.0f, 900.0f, 1100.0f,
                                0.5f, fq, db, 3);
        check("glue: butterworth band-pass designs over the ABI", rc == 0);
        check("glue: band-pass rejects 100 Hz and 10 kHz, passes 1 kHz",
              rc == 0 && db[0] < -40.0f && db[2] < -40.0f && db[1] > -1.0f);

        rc = FftaCs_IirResponse(0, 3, 4, 48000.0f, 900.0f, 1100.0f,
                                0.5f, fq, db, 3);
        check("glue: butterworth band-stop designs over the ABI", rc == 0);
        check("glue: band-stop passes 100 Hz and 10 kHz",
              rc == 0 && db[0] > -0.1f && db[2] > -0.1f);

        /* stopDb is not on this ABI; the library must fall back to the
         * documented 40 dB rather than to the memset zero. */
        fq[0] = 1000.0f;
        rc = FftaCs_IirResponse(2, 0, 6, 48000.0f, 1000.0f, 0.0f,
                                0.5f, fq, db, 1);
        check("glue: cheby2 with no stopDb uses the documented 40 dB",
              rc == 0 && db[0] < -39.9f && db[0] > -40.1f);

        /* rippleDb likewise defaults to 0.5 dB when the caller sends 0 */
        rc = FftaCs_IirResponse(1, 1, 5, 48000.0f, 1000.0f, 0.0f,
                                0.0f, fq, db, 1);
        check("glue: cheby1 with no rippleDb uses the documented 0.5 dB",
              rc == 0 && db[0] < -0.45f && db[0] > -0.55f);

        rc = FftaCs_IirResponse(9, 0, 4, 48000.0f, 1000.0f, 0.0f,
                                0.5f, fq, db, 1);
        check("glue: an unknown family is refused, not silently butterworth",
              rc == -(10 + 2));

        for (i = 0; i < 256u; ++i) {
            sig[i] = (float)((i % 48u) < 24u ? 1.0 : -1.0);
        }
        rc = FftaCs_IirFilter(sig, out, 256, 0, 2, 4, 48000.0f,
                              900.0f, 1100.0f, 0.5f, 0);
        check("glue: band-pass filters a real block", rc == 0);
        check("glue: band-pass output is finite",
              rc == 0 && out[255] == out[255] && out[255] < 1.0e6f);
    }

    /* ---------------- create's own refusals ---------------- */
    check("create refuses a non-power-of-two", FftaCs_Create(1000u, 48000.0f, 0) == NULL);
    check("create refuses N<2", FftaCs_Create(1u, 48000.0f, 0) == NULL);

    printf("\nFFTA C# glue host tests: %d passed, %d failed\n", passed, failed);
    return failed == 0 ? 0 : 1;
}
