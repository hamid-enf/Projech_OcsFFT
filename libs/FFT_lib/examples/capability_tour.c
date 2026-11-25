/*
 * ============================================================================
 *  capability_tour.c — تور کامل قابلیت‌های FFT Analyzer Library
 * ============================================================================
 *  این فایل همه قابلیت‌های کتابخانه را یک‌به‌یک با مثال واقعی نشان می‌دهد.
 *  هر بخش مستقل است (می‌توانی فقط بخش‌های لازم را نگه داری).
 *
 *  بخش‌ها:
 *    [0] زمان‌سنجی DWT (سخت‌افزاری، H7)
 *    [1] Build info (نسخه + defineهای فعال)
 *    [2] ساخت سیگنال (۵ موج)
 *    [3] تحلیل کامل فریم (FFT + پیک + هارمونیک + متریک + پروفایل stage)
 *    [4] انواع پنجره (Rect/Hann/FlatTop → اثر روی دامنه)
 *    [5] Detrend خطی
 *    [6] روش‌های Peak detection (MAX/THRESHOLD/ADAPTIVE/LOCAL_MAX)
 *    [7] روش‌های Interpolation (Parabolic/Jacobsen/Quinn)
 *    [8] Noise floor (فراخوانی مستقیم)
 *    [9] Averaging (Linear/RMS/Exponential/PeakHold)
 *    [10] ویرایش طیف + IFFT (delete/extract/notch/bandpass + بازسازی)
 *    [11] فیلترهای آماده روی طیف
 *    [12] STFT Engine (spectrogram + waterfall)
 *    [13] Fixed-point Q15/Q31
 *    [14] خروجی (JSON / CSV)
 *    [15] Memory planner
 *
 *  Build (host):
 *    gcc -std=c99 -O2 -Wall -I stm32/include 'stm32/src/'*.c \
 *        stm32/examples/capability_tour.c -lm -o /tmp/ffta_tour && /tmp/ffta_tour
 *
 *  روی STM32: همین فایل + تعریف‌های پروژه (FFTA_USE_CMSIS_DSP, ARM_MATH_CM7)
 *  — بخش DWT خودکار فعال می‌شود (گارد __arm__).
 * ============================================================================
 */

#define _POSIX_C_SOURCE 199309L

#include <stdio.h>
#include <stdint.h>
#include <string.h>
#include <math.h>

#include "fft_analyzer.h"
#include "ffta_spectrum.h"
#include "ffta_backend_cmsis.h"
#include "ffta_mask.h"
#include "ffta_ifft.h"
#include "ffta_filter.h"
#include "ffta_spectrum_edit.h"
#include "ffta_noise.h"
#include "ffta_average.h"
#include "ffta_memory.h"
#include "ffta_export.h"
#include "ffta_fixed_point.h"
#include "ffta_stft.h"

/* ==========================================================================
 * [0] زمان‌سنجی DWT — روی ARM واقعی؛ روی host با clock_gettime جایگزین می‌شود
 * ========================================================================== */

#if defined(__arm__) || defined(__CC_ARM) || defined(__ICCARM__)

static uint32_t cyccnt_last;

void DWT_Init(void)
{
    CoreDebug->DEMCR |= CoreDebug_DEMCR_TRCENA_Msk;   /* برای H7 لازم است */
    DWT->CTRL |= DWT_CTRL_CYCCNTENA_Msk;
    DWT->CYCCNT = 0;
    cyccnt_last = 0;
}

uint64_t cyccnt64(void)
{
    static uint32_t last = 0;
    static uint64_t high = 0;
    uint32_t now = DWT->CYCCNT;
    if (now < last) high += 1ull << 32;   /* wrap */
    last = now;
    return high | now;
}

uint32_t micros_abs(void)
{
    return (uint32_t)(cyccnt64() / (SystemCoreClock / 1000000u));
}

#else   /* ---- host fallback ---- */
#include <time.h>
static uint64_t host_ns(void)
{
    struct timespec ts;
    clock_gettime(CLOCK_MONOTONIC, &ts);
    return (uint64_t)ts.tv_sec * 1000000000ull + (uint64_t)ts.tv_nsec;
}
void DWT_Init(void) { }
uint64_t cyccnt64(void) { return host_ns(); }
uint32_t micros_abs(void) { return (uint32_t)(host_ns() / 1000ull); }
#endif

/* ==========================================================================
 * تنظیمات کلی و بافرها — DTCM روی H7، حافظه استاتیک روی host
 * ========================================================================== */

#define N 4096u
#define FS 100000.0f

#if defined(__arm__)
#define DTCM_SECTION __attribute__((section(".dtcmram"), aligned(32)))
#else
#define DTCM_SECTION __attribute__((aligned(32)))
#endif

static float input[N];
static float workTime[N]                    DTCM_SECTION;
static float workWindow[N]                  DTCM_SECTION;
static FFTA_Complex32 workSpectrum[N/2u+1u] DTCM_SECTION;
static float workMagnitude[N/2u+1u]         DTCM_SECTION;
static float workPhase[N/2u+1u]             DTCM_SECTION;
static float workPacked[N]                  DTCM_SECTION;
static FFTA_CmsisRfftF32State workState     DTCM_SECTION;

static float maskBuf[N/2u+1u];
static float ifftOut[N];

/* ==========================================================================
 * [2] ساخت سیگنال — ۵ موج (همان سناریوی تو)
 * ========================================================================== */

void Init_inputs(void)
{
    for (uint32_t n = 0; n < N; ++n) {
        float wave1 = (1.0f)      * 0.8f  * sinf(2.0f * 3.14159265358979323846f * 1.0f * 1000.0f * (float)n / FS);
        float wave2 = (0.5f)      * 0.65f * cosf(2.0f * 3.14159265358979323846f * 2.0f * 1000.0f * (float)n / FS);
        float wave3 = (1.0f/3.0f) * 0.5f  * sinf(2.0f * 3.14159265358979323846f * 3.0f * 1000.0f * (float)n / FS);
        float wave4 = (1.0f/4.0f) * 0.3f  * cosf(2.0f * 3.14159265358979323846f * 4.0f * 1000.0f * (float)n / FS);
        float wave5 = (1.0f/5.0f) * 0.1f  * sinf(2.0f * 3.14159265358979323846f * 5.0f * 1000.0f * (float)n / FS);
        input[n] = wave1 + wave2 + wave3 + wave4 + wave5;
    }
}

/* ساخت context + تحلیل یک فریم — هسته مشترک همه بخش‌ها */
static FFTA_Context gCtx;
static FFTA_Result  gRes;

static int build_analyzer_ex(const FFTA_Config* cfg, const float* samples)
{
    FFTA_WorkBuffersF32 work = {
        .time = workTime, .window = workWindow, .spectrum = workSpectrum,
        .magnitude = workMagnitude, .phase = workPhase,
        .timeLength = N, .windowLength = N,
        .spectrumLength = N/2u+1u, .magnitudeLength = N/2u+1u, .phaseLength = N/2u+1u,
        .backendScratch = workPacked, .backendScratchLength = N,
        .backendState = &workState, .backendStateBytes = sizeof(workState),
    };
    FFTA_Status st = FFTA_InitF32(&gCtx, cfg, &work);
    if (st != FFTA_OK) { printf("  !! INIT FAIL status=%d\n", (int)st); return -1; }
    st = FFTA_ProcessF32(&gCtx, samples, N, &gRes);
    if (st != FFTA_OK) { printf("  !! PROCESS FAIL status=%d\n", (int)st); return -1; }
    return 0;
}

static int build_analyzer(const FFTA_Config* cfg)
{
    return build_analyzer_ex(cfg, input);
}

/* ==========================================================================
 * [3] تحلیل کامل فریم — همه خروجی‌های FFTA_Result
 * ========================================================================== */

void Demo_FullAnalysis(void)
{
    printf("\n================ [3] تحلیل کامل فریم ================\n");

    FFTA_Config cfg = FFTA_DefaultConfig(N, FS);
    cfg.window.type              = FFTA_WINDOW_HANN;
    cfg.enableDcRemoval          = true;
    cfg.enableWindow             = true;
    cfg.enablePhase              = true;
    cfg.phaseOnlyOnPeaks         = true;            /* فاز فقط روی پیک‌ها */
    cfg.peak.thresholdRelativeToMax = 0.001f;       /* -60dB نسبت به پیک */
    cfg.backend                  = FFTA_BACKEND_NATIVE_FAST;  /* CMSIS */

    if (build_analyzer(&cfg) != 0) return;

    printf("Fundamental: %.3f Hz | amplitude %.6f | phase %.6f rad\n",
           gRes.FundamentalFrequency, gRes.FundamentalAmplitude, gRes.FundamentalPhase);

    /* همه پیک‌ها */
    printf("Peaks (%u):\n", gRes.PeakCount);
    for (uint32_t i = 0; i < gRes.PeakCount; ++i) {
        printf("  [%2u] f=%9.3f Hz  amp=%9.6f  phase=%+.4f rad  bin=%u (interp %.3f)\n",
               i, gRes.Peaks[i].frequency, gRes.Peaks[i].amplitudePeak,
               gRes.Peaks[i].phaseRad, gRes.Peaks[i].binIndex,
               gRes.Peaks[i].interpolatedBin);
    }

    /* همه هارمونیک‌ها */
    printf("Harmonics (%u):\n", gRes.HarmonicCount);
    for (uint32_t i = 0; i < gRes.HarmonicCount; ++i) {
        const FFTA_Harmonic* h = &gRes.Harmonics[i];
        if (!h->found) continue;
        float dbc = 20.0f * log10f(h->amplitudePeak / gRes.FundamentalAmplitude);
        printf("  h%2u  f=%9.3f Hz  amp=%9.6f (%6.2f dBc)  phase=%+.4f rad\n",
               h->order, h->frequency, h->amplitudePeak, dbc, h->phaseRad);
    }

    /* متریک‌های کیفیت */
    printf("Metrics:\n");
    printf("  THD=%.3f%% (%.3f dB)  SNR=%.3f dB  SINAD=%.3f dB  ENOB=%.3f bits\n",
           gRes.THDPercent, gRes.THDdB, gRes.SNR, gRes.SINAD, gRes.ENOB);
    printf("  SFDR=%.3f dB  Crest=%.3f  NoiseFloor=%.6f\n",
           gRes.SFDR, gRes.CrestFactor, gRes.NoiseFloor);

    /* تصحیح فاز واقعی (حذف انحراف کسری باین) — فازِ ابتدای پنجره */
    float delta = gRes.Peaks[0].interpolatedBin - (float)gRes.Peaks[0].binIndex;
    float truePhase = gRes.Peaks[0].phaseRad
                    - 3.14159265358979f * (float)(N-1) / (float)N * delta;
    printf("TruePhase (شروع پنجره): %.3f rad\n", truePhase);

    /* پروفایل stage — وقت هر بلوک کجا می‌رود */
    FFTA_PrintStageProfile(&gCtx.stageProfile, 480u);  /* H7@480MHz → cycles/µs */
    printf("(روی host مقدار cycles/µs فرضی ۴۸۰ است؛ روی H7 واقعی است)\n");

    /* فاز باین‌های غیر پیک باید صفر باشد (phaseOnlyOnPeaks) */
    printf("phase[100] (غیر پیک) = %.4f  → %s\n", workPhase[100],
           (workPhase[100] == 0.0f) ? "phaseOnlyOnPeaks ACTIVE" : "full phase");
}

/* ==========================================================================
 * [4] انواع پنجره — اثر روی دامنه اندازه‌گیری‌شده
 * ========================================================================== */

void Demo_Windows(void)
{
    printf("\n================ [4] انواع پنجره ================\n");
    const FFTA_WindowType types[] = {
        FFTA_WINDOW_RECTANGULAR, FFTA_WINDOW_HANN, FFTA_WINDOW_HAMMING,
        FFTA_WINDOW_BLACKMAN,    FFTA_WINDOW_FLATTOP
    };
    const char* names[] = { "Rect", "Hann", "Hamming", "Blackman", "FlatTop" };
    for (int w = 0; w < 5; ++w) {
        FFTA_Config cfg = FFTA_DefaultConfig(N, FS);
        cfg.window.type      = types[w];
        cfg.enableDcRemoval  = true;
        cfg.enableWindow     = true;
        cfg.enablePhase      = false;
        cfg.backend          = FFTA_BACKEND_NATIVE_FAST;
        if (build_analyzer(&cfg) != 0) continue;
        printf("  %-8s → amp=%.4f  (مرجع 0.8)\n",
               names[w], gRes.FundamentalAmplitude);
    }
    printf("  (نکته: با پنجره غیر Rect و فرکانس غیرهمدوس، دامنه کمتر دیده می‌شود —\n"
           "   این تضعیف Scalloping است؛ با فرکانس همدوس همه ≈0.8 می‌شوند)\n");
}

/* ==========================================================================
 * [5] Detrend خطی — حذف شیب/رانش از سیگنال
 * ========================================================================== */

void Demo_Detrend(void)
{
    printf("\n================ [5] Detrend خطی ================\n");
    /* سیگنال + رانش خطی بزرگ (مثل درفت حرارتی سنسور) */
    static float x[N];
    for (uint32_t n = 0; n < N; ++n)
        x[n] = input[n] + 5.0f * (float)n / (float)N;   /* رانش 0..5.0 */

    FFTA_Config cfg = FFTA_DefaultConfig(N, FS);
    cfg.enableDetrend = true;
    cfg.enableDcRemoval = true;
    cfg.backend = FFTA_BACKEND_NATIVE_FAST;
    if (build_analyzer_ex(&cfg, x) != 0) return;

    /* انرژی ۲۰ باین پایین (جایی که رانش/لوب‌ها می‌نشینند) */
    float lowEnergy = 0.0f;
    for (uint32_t k = 0; k < 20u; ++k) lowEnergy += workMagnitude[k];
    printf("  با Detrend:    fund=%.3f Hz amp=%.4f  انرژی ۲۰ باین پایین=%.4f\n",
           gRes.FundamentalFrequency, gRes.FundamentalAmplitude, lowEnergy);

    /* بدون detrend — رانش خطی باقی می‌ماند → انرژی عظیم در باین‌های پایین */
    cfg.enableDetrend = false;
    if (build_analyzer_ex(&cfg, x) == 0) {
        lowEnergy = 0.0f;
        for (uint32_t k = 0; k < 20u; ++k) lowEnergy += workMagnitude[k];
        printf("  بدون Detrend: fund=%.3f Hz amp=%.4f  انرژی ۲۰ باین پایین=%.4f  ← رانش حذف نشد\n",
               gRes.FundamentalFrequency, gRes.FundamentalAmplitude, lowEnergy);
    }
}

/* ==========================================================================
 * [6] روش‌های Peak detection
 * ========================================================================== */

void Demo_PeakMethods(void)
{
    printf("\n================ [6] روش‌های Peak detection ================\n");
    const char* names[] = { "MAX", "THRESHOLD", "ADAPTIVE", "LOCAL_MAXIMUM" };
    for (int m = 0; m < 4; ++m) {
        FFTA_Config cfg = FFTA_DefaultConfig(N, FS);
        cfg.backend = FFTA_BACKEND_NATIVE_FAST;
        cfg.peak.method = (FFTA_PeakMethod)m;
        if (m == 1) cfg.peak.threshold = 0.05f;              /* THRESHOLD */
        if (m == 2) { cfg.peak.adaptiveMultiplier = 6.0f; }  /* ADAPTIVE */
        if (build_analyzer(&cfg) != 0) continue;
        printf("  %-12s → peaks=%u  fund=%.3f Hz\n",
               names[m], gRes.PeakCount, gRes.FundamentalFrequency);
    }
    printf("  (LOCAL_MAXIMUM پیش‌فرض؛ MAX فقط قوی‌ترین؛ THRESHOLD با آستانه؛\n"
           "   ADAPTIVE با noiseFloor×multiplier)\n");
}

/* ==========================================================================
 * [7] روش‌های Interpolation — دقت فرکانس/دامنه
 * ========================================================================== */

void Demo_Interpolation(void)
{
    printf("\n================ [7] روش‌های Interpolation ================\n");
    const char* names[] = { "NONE", "PARABOLIC", "JACOBSEN", "QUINN_SECOND" };
    for (int m = 0; m < 4; ++m) {
        FFTA_Config cfg = FFTA_DefaultConfig(N, FS);
        cfg.backend = FFTA_BACKEND_NATIVE_FAST;
        cfg.interpolation.method = (FFTA_InterpolationMethod)m;
        if (build_analyzer(&cfg) != 0) continue;
        float binErr = gRes.Peaks[0].interpolatedBin
                     - (1000.0f * (float)N / FS);   /* خطا نسبت به bin واقعی 40.96 */
        printf("  %-12s → f=%.4f Hz  (خطای bin=%.4f)\n",
               names[m], gRes.Peaks[0].frequency, binErr);
    }
}

/* ==========================================================================
 * [8] Noise floor — فراخوانی مستقیم
 * ========================================================================== */

void Demo_NoiseFloor(void)
{
    printf("\n================ [8] Noise floor ================\n");
    FFTA_Config cfg = FFTA_DefaultConfig(N, FS);
    cfg.backend = FFTA_BACKEND_NATIVE_FAST;
    if (build_analyzer(&cfg) != 0) return;
    float nf = 0.0f;
    FFTA_Status st = FFTA_EstimateNoiseFloorMeanF32(workMagnitude, N/2u+1u, NULL, &nf);
    printf("  noise floor (mean) = %.6f  (status=%d)\n", nf, (int)st);
}

/* ==========================================================================
 * [9] Averaging — هموارسازی طیف در زمان
 * ========================================================================== */

void Demo_Averaging(void)
{
    printf("\n================ [9] Averaging ================\n");
    FFTA_Config cfg = FFTA_DefaultConfig(N, FS);
    cfg.backend = FFTA_BACKEND_NATIVE_FAST;
    if (build_analyzer(&cfg) != 0) return;

    static float avgState[4 * (N/2u+1u)];   /* state buffer هر روش */
    static float avgOut[N/2u+1u];
    static float noisyMag[N/2u+1u];
    const char* names[] = { "NONE", "LINEAR", "RMS", "EXPONENTIAL", "PEAK_HOLD" };
    uint32_t seed = 12345u;
    for (int m = 1; m < 5; ++m) {
        FFTA_AveragingConfig acfg = cfg.averaging;
        acfg.method = (FFTA_AveragingMethod)m;
        acfg.count = 8u;
        acfg.alpha = 0.3f;
        FFTA_AveragerF32 avg;
        if (FFTA_AveragerInitF32(&avg, &acfg, avgState, N/2u+1u) != FFTA_OK) continue;
        /* هر تکرار: همان طیف + نویز شبه‌تصادفی (LFSR ساده) */
        for (int rep = 0; rep < 8; ++rep) {
            for (uint32_t k = 0; k < N/2u+1u; ++k) {
                seed = seed * 1664525u + 1013904223u;
                float noise = ((float)(seed >> 16) / 65535.0f - 0.5f) * 0.02f;
                noisyMag[k] = workMagnitude[k] + noise;
            }
            FFTA_AveragerProcessF32(&avg, noisyMag, avgOut, N/2u+1u);
        }
        printf("  %-10s → avg[bin41]=%.6f  نویز در یک فریم=%+.4f  ← هموار شد\n",
               names[m], avgOut[41], noisyMag[41] - workMagnitude[41]);
    }
}

/* ==========================================================================
 * [10] ویرایش طیف + IFFT — حذف/استخراج/نچ + بازسازی زمان
 * ========================================================================== */

void Demo_SpectrumEditIfft(void)
{
    printf("\n================ [10] ویرایش طیف + IFFT ================\n");
    FFTA_Config cfg = FFTA_DefaultConfig(N, FS);
    cfg.enableWindow = false;         /* round-trip تمیز */
    cfg.enableDcRemoval = false;
    cfg.backend = FFTA_BACKEND_NATIVE_FAST;

    /* سیگنال محلی با فرکانس‌های همدوس (مضرب دقیق Δf=24.414Hz):
     *   f1 = 40×Δf = 976.6Hz (اصلی)   f2 = 80×Δf = 1953.1Hz (هارمونیک) */
    static float xc[N];
    const float df = FS / (float)N;
    const float f1 = 40.0f * df;
    const float f2 = 80.0f * df;
    for (uint32_t n = 0; n < N; ++n)
        xc[n] = 0.8f * sinf(2.0f * 3.14159265358979f * f1 * (float)n / FS)
              + 0.325f * cosf(2.0f * 3.14159265358979f * f2 * (float)n / FS);
    if (build_analyzer_ex(&cfg, xc) != 0) return;

    /* (الف) Round-trip خالی — باید ~صفر خطا */
    FFTA_Status st = FFTA_IFFTRealF32(&gCtx.backend, workSpectrum, N/2u+1u,
                                      N, ifftOut, N, true);
    float maxErr = 0.0f;
    for (uint32_t n = 0; n < N; ++n) {
        float e = fabsf(ifftOut[n] - xc[n]);
        if (e > maxErr) maxErr = e;
    }
    printf("  (الف) round-trip: max err=%.3e  (status=%d)\n", maxErr, (int)st);

    /* (ب) Notch روی هارمونیک دوم (همدوس → حذف دقیق) */
    st = FFTA_CreateNotchMaskF32(maskBuf, N, FS, f2, 3.0f * df, 1.0f, FFTA_MASK_HANN);
    FFTA_ApplyRealMaskF32(workSpectrum, maskBuf, N/2u+1u);
    FFTA_IFFTRealF32(&gCtx.backend, workSpectrum, N/2u+1u, N, ifftOut, N, true);
    float err2k = 0.0f;
    for (uint32_t n = 0; n < N; ++n) {
        float ref = xc[n] - 0.325f * cosf(2.0f * 3.14159265358979f * f2 * (float)n / FS);
        float e = fabsf(ifftOut[n] - ref);
        if (e > err2k) err2k = e;
    }
    printf("  (ب) notch %.1fHz (همدوس): max err vs مرجع=%.3e\n", f2, err2k);

    /* (ج) Delete bin + Extract bin */
    uint32_t bin2k = (uint32_t)lroundf(2000.0f * (float)N / FS);
    st = FFTA_DeleteBinsF32(workSpectrum, N/2u+1u, &bin2k, 1u, 0u);
    printf("  (ج) delete bin %u: status=%d\n", bin2k, (int)st);

    /* (د) تغییر دامنه/فاز یک bin */
    st = FFTA_ChangeBinAmplitudeF32(workSpectrum, N/2u+1u, 40u, 2.0f);
    st = FFTA_ChangeBinPhaseF32(workSpectrum, N/2u+1u, 40u, 0.5f);
    printf("  (د) change bin amp/phase: status=%d\n", (int)st);
}

/* ==========================================================================
 * [11] فیلترهای آماده روی طیف
 * ========================================================================== */

void Demo_Filters(void)
{
    printf("\n================ [11] فیلترهای آماده روی طیف ================\n");
    FFTA_Config cfg = FFTA_DefaultConfig(N, FS);
    cfg.enableWindow = false;
    cfg.enableDcRemoval = false;
    cfg.backend = FFTA_BACKEND_NATIVE_FAST;
    if (build_analyzer(&cfg) != 0) return;

    /* هر فیلتر روی یک کپی از طیف (در-place روی workSpectrum) */
    static const struct { const char* name; float lo, hi; } cases[] = {
        { "lowpass 1.5kHz", 0.0f, 1500.0f },
        { "highpass 3kHz",  3000.0f, 0.0f },
        { "bandpass 0.5-3k", 500.0f, 3000.0f },
        { "bandstop 1-3k",  1000.0f, 3000.0f },
    };
    for (int i = 0; i < 4; ++i) {
        /* کپی طیف اصلی */
        FFTA_Complex32 copy[N/2u+1u];
        memcpy(copy, workSpectrum, sizeof(copy));
        FFTA_Status st;
        if (i == 0) st = FFTA_FilterLowPassF32(copy, maskBuf, N, FS, cases[i].hi, 200.0f, FFTA_MASK_HANN);
        else if (i == 1) st = FFTA_FilterHighPassF32(copy, maskBuf, N, FS, cases[i].lo, 200.0f, FFTA_MASK_HANN);
        else if (i == 2) st = FFTA_FilterBandPassF32(copy, maskBuf, N, FS, cases[i].lo, cases[i].hi, 200.0f, FFTA_MASK_HANN);
        else st = FFTA_FilterBandStopF32(copy, maskBuf, N, FS, cases[i].lo, cases[i].hi, 200.0f, FFTA_MASK_HANN);
        /* انرژی باقی‌مانده بعد از فیلتر */
        float e = 0.0f;
        for (uint32_t k = 0; k < N/2u+1u; ++k) e += copy[k].re * copy[k].re + copy[k].im * copy[k].im;
        printf("  %-18s → status=%d  انرژی باقی‌مانده=%.3e\n", cases[i].name, (int)st, e);
    }
}

/* ==========================================================================
 * [12] STFT Engine — spectrogram + waterfall
 * ========================================================================== */

void Demo_Stft(void)
{
    printf("\n================ [12] STFT Engine ================\n");
    static float stftRing[N], stftFrame[N], stftWindow[N], stftPacked[N];
    static FFTA_Complex32 stftSpec[N/2u+1u];
    static float stftMag[N/2u+1u], stftPhase[N/2u+1u];
    static float stftSpecgram[16u * (N/2u+1u)];
    static FFTA_CmsisRfftF32State stftState;
    static float stftRowIn[N/2u+1u];
    static uint8_t stftRowU8[N/2u+1u];

    STFT_Config scfg = { N, 1024u, (uint32_t)FS, FFTA_WINDOW_HANN, 8.6f, 0.4f,
                         NULL, 16u, true, false };
    STFT_Buffers sbufs = {
        stftRing, N, stftFrame, N, stftWindow, N, stftSpec, N/2u+1u,
        stftMag, N/2u+1u, stftPhase, N/2u+1u, stftPacked, N, &stftState,
        stftSpecgram, 16u, N/2u+1u
    };
    STFT_Engine eng;
    if (STFT_Init(&eng, &scfg, &sbufs) != FFTA_OK) { printf("  STFT init fail\n"); return; }

    /* تغذیه ۳ فریم کامل + ۲ hop */
    int frames = 0;
    for (uint32_t i = 0; i < N + 2u * 1024u; ++i) {
        FFTA_Status st = STFT_ProcessSample(&eng, input[i % N]);
        if (st == STFT_FRAME_READY) frames++;
    }
    printf("  frames computed=%d (با hop=1024, overlap=75%%)\n", frames);

    STFT_GetLatestRow(&eng, stftRowIn);
    STFT_MagToDbU8(stftRowIn, stftRowU8, N/2u+1u, 1.0f, -90.0f, 90.0f);
    printf("  latest row dB→u8: bin0=%u  bin41=%u  max=%u\n",
           stftRowU8[0], stftRowU8[41], 255u);

    /* کل spectrogram (ردیف‌های زمانی) */
    static float specOut[16u * (N/2u+1u)];
    uint32_t rows = STFT_GetSpectrogram(&eng, specOut, 16u);
    printf("  spectrogram rows=%u  cols=%u\n", rows, N/2u+1u);
}

/* ==========================================================================
 * [13] Fixed-point Q15/Q31
 * ========================================================================== */

void Demo_FixedPoint(void)
{
    printf("\n================ [13] Fixed-point Q15/Q31 ================\n");
    static int16_t q15[N];
    static int32_t q31[N];
    static float back[N];

    /* F32 → Q15 → F32 (بازگشت) */
    FFTA_Status st = FFTA_F32ArrayToQ15(input, q15, N);
    FFTA_Q15ArrayToF32(q15, back, N);
    float maxErr15 = 0.0f;
    for (uint32_t i = 0; i < N; ++i) {
        float e = fabsf(back[i] - input[i]);
        if (e > maxErr15) maxErr15 = e;
    }
    printf("  Q15: max round-trip err=%.3e  (status=%d)\n", maxErr15, (int)st);

    /* Q31 */
    st = FFTA_F32ArrayToQ31(input, q31, N);
    FFTA_Q31ArrayToF32(q31, back, N);
    float maxErr31 = 0.0f;
    for (uint32_t i = 0; i < N; ++i) {
        float e = fabsf(back[i] - input[i]);
        if (e > maxErr31) maxErr31 = e;
    }
    printf("  Q31: max round-trip err=%.3e  (status=%d)\n", maxErr31, (int)st);

    /* دات‌پروداکت Q15 → Q30 */
    int16_t a[4] = { 16384, 8192, 4096, 2048 };    /* 0.5, 0.25, 0.125, 0.0625 */
    int16_t b[4] = { 32767, 32767, 32767, 32767 }; /* ≈1.0 در Q15 */
    int64_t dot;
    st = FFTA_Q15DotProductQ30(a, b, 4, &dot);
    printf("  Q15 dot = %lld  (تئوری 0.9375×2^30≈%.0f)  status=%d\n",
           (long long)dot, 0.9375 * 1073741824.0, (int)st);
}

/* ==========================================================================
 * [14] خروجی — JSON / CSV (از طریق callback)
 * ========================================================================== */

static FFTA_Status my_writer(const char* data, uint32_t length, void* user)
{
    uint32_t* total = (uint32_t*)user;
    *total += length;
    return FFTA_OK;
}

void Demo_Export(void)
{
    printf("\n================ [14] خروجی JSON / CSV ================\n");
    FFTA_Config cfg = FFTA_DefaultConfig(N, FS);
    cfg.backend = FFTA_BACKEND_NATIVE_FAST;
    if (build_analyzer(&cfg) != 0) return;

    uint32_t nJson = 0;
    FFTA_Status st = FFTA_ExportResultJson(&gRes, my_writer, &nJson);
    printf("  JSON: %u bytes  (status=%d)\n", nJson, (int)st);

    /* بردار فرکانس برای CSV */
    static float freq[N/2u+1u];
    for (uint32_t k = 0; k < N/2u+1u; ++k)
        freq[k] = FFTA_BinToFrequency(k, N, FS);

    uint32_t nCsv = 0;
    st = FFTA_ExportMagnitudeCsv(freq, workMagnitude, workPhase, N/2u+1u,
                                 my_writer, &nCsv);
    printf("  CSV: %u bytes  (status=%d)\n", nCsv, (int)st);
}

/* ==========================================================================
 * [15] Memory planner
 * ========================================================================== */

void Demo_Memory(void)
{
    printf("\n================ [15] Memory planner ================\n");
    FFTA_MemoryPlanF32 plan;
    FFTA_Status st = FFTA_GetMemoryPlanF32(N, 1u, &plan);
    if (st == FFTA_OK) {
        printf("  N=%u → time=%uB window=%uB spectrum=%uB magnitude=%uB "
               "phase=%uB mask=%uB TOTAL=%uB\n",
               plan.fftSize, plan.timeBytes, plan.windowBytes, plan.spectrumBytes,
               plan.magnitudeBytes, plan.phaseBytes, plan.maskBytes, plan.totalBytes);
    } else {
        printf("  memory plan fail status=%d\n", (int)st);
    }
    printf("  (بافرهای کاری DTCM این مثال: ~%uKB — در DTCM 128KB جا می‌شود)\n",
           (plan.totalBytes + 3u*plan.timeBytes) / 1024u);
}

/* ==========================================================================
 * main — اجرای همه بخش‌ها
 * ========================================================================== */

int main(void)
{
    DWT_Init();
    FFTA_PrintBuildInfo();
    Init_inputs();

    uint32_t t0 = micros_abs();
    Demo_FullAnalysis();
    Demo_Windows();
    Demo_Detrend();
    Demo_PeakMethods();
    Demo_Interpolation();
    Demo_NoiseFloor();
    Demo_Averaging();
    Demo_SpectrumEditIfft();
    Demo_Filters();
    Demo_Stft();
    Demo_FixedPoint();
    Demo_Export();
    Demo_Memory();
    uint32_t t1 = micros_abs();
    printf("\nکل زمان اجرای همه دموها: %u µs\n", t1 - t0);
    return 0;
}
