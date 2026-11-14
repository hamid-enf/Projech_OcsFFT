/*
 * STFT engine host self-test.
 *
 * Verifies:
 *  1. Scheduler frame counts for 0%/25%/50%/75% overlap
 *  2. Coherent sine -> peak lands on the expected bin, amplitude ~ A*N*CG/2
 *  3. Overlap: consecutive frames of a stationary sine have identical
 *     magnitude rows
 *
 * Build (from repo root):
 *   gcc -std=c99 -O2 -Wall -I stm32/include \
 *       'stm32/src/'*.c stm32/examples/stft_usage.c -lm -o /tmp/ffta_stft_test
 */
#include "ffta_stft.h"
#include <math.h>
#include <stdio.h>
#include <string.h>

#define N 1024u
#define FS 48000.0f
#define HIST 8u

/* packed is 2N: CMSIS needs an input copy plus a non-aliasing packed
 * output (R692 N-1). Sizing it N makes every transform fail. */
static float ring[N], frame[N], window[N], packed[2u * N], mag[N / 2u + 1u], ph[N / 2u + 1u];
static FFTA_Complex32 spec[N / 2u + 1u];
static float specgram[HIST * (N / 2u + 1u)];
static FFTA_CmsisRfftF32State state;

static int failures = 0;
#define CHECK(cond, msg) do { \
    if (cond) printf("PASS: %s\n", msg); \
    else { printf("FAIL: %s\n", msg); failures++; } \
} while (0)

static STFT_Engine make_engine(uint32_t hop, float f0)
{
    STFT_Config cfg = { N, hop, (uint32_t)FS, FFTA_WINDOW_HANN, 0, 0, NULL, HIST, true, false };
    STFT_Buffers b = {
        ring, N, frame, N, window, N, spec, N / 2u + 1u, mag, N / 2u + 1u,
        ph, N / 2u + 1u, packed, N, &state, specgram, HIST, N / 2u + 1u
    };
    STFT_Engine e;
    FFTA_Status st = STFT_Init(&e, &cfg, &b);
    if (st != FFTA_OK) { printf("INIT FAIL %d\n", (int)st); failures++; }
    /* feed a coherent sine (f0 = exact bin multiple) */
    const uint32_t total = N + 4u * hop; /* 4 full hops after warmup */
    for (uint32_t i = 0u; i < total; ++i)
        STFT_ProcessSample(&e, 0.8f * sinf(2.0f * 3.14159265358979f * f0 * (float)i / FS));
    return e;
}

int main(void)
{
    const float df = FS / (float)N;
    const float fCoherent = 100.0f * df; /* bin 100 */

    /* 1. frame counts ------------------------------------------------ */
    {
        const uint32_t hops[4] = { N, 3u * N / 4u, N / 2u, N / 4u }; /* 0,25,50,75% */
        const char* names[4] = { "0%", "25%", "50%", "75%" };
        for (int h = 0; h < 4; ++h) {
            STFT_Engine e = make_engine(hops[h], fCoherent);
            /* fed N + 4*hop samples -> frames: 1 (warmup at N) + 4 */
            CHECK(e.framesComputed == 5u, names[h]);
        }
    }

    /* 2. peak bin + amplitude ---------------------------------------- */
    {
        STFT_Engine e = make_engine(N / 2u, fCoherent);
        float magRow[N / 2u + 1u];
        uint64_t fidx = 0;
        FFTA_Status st = STFT_GetSpectrum(&e, magRow, NULL, &fidx);
        CHECK(st == FFTA_OK, "get spectrum");
        uint32_t peak = 0;
        for (uint32_t k = 1u; k < N / 2u + 1u; ++k) if (magRow[k] > magRow[peak]) peak = k;
        CHECK(peak == 100u, "peak bin == 100");
        /* Hann: |X[k0]| = A * N * CG / 2 = 0.8 * 1024 * 0.5 / 2 = 204.8 */
        const float expect = 0.8f * (float)N * 0.5f / 2.0f;
        CHECK(fabsf(magRow[peak] - expect) / expect < 1e-4f, "peak amplitude ~ A*N*CG/2");
        CHECK(fidx == e.frameIndex - 1u, "frame index");
    }

    /* 3. overlap -> stationary sine rows identical -------------------- */
    {
        STFT_Engine e = make_engine(N / 4u, fCoherent); /* 75% overlap */
        float rows[2][N / 2u + 1u];
        STFT_GetSpectrogram(&e, rows[0], 1u);
        STFT_GetLatestRow(&e, rows[1]);
        float maxd = 0.0f;
        for (uint32_t k = 0u; k < N / 2u + 1u; ++k) {
            float d = fabsf(rows[0][k] - rows[1][k]);
            if (d > maxd) maxd = d;
        }
        CHECK(maxd < 1e-4f, "overlap rows identical (stationary sine)");
    }

    /* 4. helpers ------------------------------------------------------ */
    {
        float db[4]; uint8_t u8[4];
        float m[4] = { 1.0f, 0.1f, 0.01f, 0.0f };
        STFT_MagToDb(m, db, 4, 1.0f, -100.0f);
        CHECK(fabsf(db[0] - 0.0f) < 1e-4f && fabsf(db[1] + 20.0f) < 1e-4f &&
              fabsf(db[2] + 40.0f) < 1e-4f, "mag to db");
        STFT_MagToDbU8(m, u8, 4, 1.0f, -60.0f, 60.0f);
        CHECK(u8[0] == 255u && u8[1] == 170u && u8[2] == 85u && u8[3] == 0u,
              "mag to db u8 waterfall row");
    }

    /* 5. ProcessBlock must report frames ------------------------------ */
    {
        STFT_Config cfg = { N, N / 2u, (uint32_t)FS, FFTA_WINDOW_HANN, 0, 0, NULL, HIST, true, false };
        STFT_Buffers b = { ring, N, frame, N, window, N, spec, N / 2u + 1u, mag, N / 2u + 1u,
                           ph, N / 2u + 1u, packed, N, &state, specgram, HIST, N / 2u + 1u };
        STFT_Engine e;
        STFT_Init(&e, &cfg, &b);
        static float blk[N / 2u];
        for (uint32_t i = 0u; i < N / 2u; ++i) blk[i] = sinf(2.0f * 3.14159265358979f * 100.0f * (float)i / FS);
        int frameEvents = 0;
        for (int b_ = 0; b_ < 6; ++b_) {   /* 6 blocks x N/2 = 3N samples */
            FFTA_Status st = STFT_ProcessBlock(&e, blk, N / 2u);
            if (st == STFT_FRAME_READY) frameEvents++;
        }
        /* N=1024, hop=512, fed 6*512=3072: frames at 1024,1536,2048,2560,3072 -> 5 */
        CHECK(frameEvents == 5, "ProcessBlock reports each ready frame");
    }

    /* 6. manual frame API --------------------------------------------- */
    {
        STFT_Config cfg = { N, N / 2u, (uint32_t)FS, FFTA_WINDOW_HANN, 0, 0, NULL, HIST, true, false };
        STFT_Buffers b = { ring, N, frame, N, window, N, spec, N / 2u + 1u, mag, N / 2u + 1u,
                           ph, N / 2u + 1u, packed, N, &state, specgram, HIST, N / 2u + 1u };
        STFT_Engine e;
        CHECK(STFT_Init(&e, &cfg, &b) == FFTA_OK, "manual init");
        static float fbuf[N];
        for (uint32_t i = 0u; i < N; ++i) fbuf[i] = sinf(2.0f * 3.14159265358979f * fCoherent * (float)i / FS);
        CHECK(STFT_ProcessFrame(&e, fbuf) == FFTA_OK, "manual frame process");
        CHECK(e.framesComputed == 1u, "manual frame count");
    }

    printf(failures == 0 ? "\nSTFT: ALL PASS\n" : "\nSTFT: %d FAILURES\n", failures);
    return failures == 0 ? 0 : 1;
}
