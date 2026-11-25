/*
 * cwt_usage.c — تبدیل موجک پیوسته (Morlet) و ردیابی ریج
 *
 * چرا موجک وقتی FFT داریم؟ چون FFT می‌گوید «چه فرکانس‌هایی هست»
 * ولی نمی‌گوید «کِی». برای یک چیرپ، یک کلیک، یا فرکانسی که در حال
 * تغییر است، طیف FFT فقط پهن می‌شود. CWT زمان را نگه می‌دارد.
 *
 * نشان می‌دهد:
 *   - FFTA_CwtScaleCount / WorkComplex / MinimumSamples  (اندازهٔ حافظه)
 *   - FFTA_CwtAnalyzeF32()   اسکالوگرام
 *   - FFTA_CwtRidgeF32()     دنبال‌کردن فرکانس لحظه‌ای
 *   - COI                    کجای تصویر قابل اعتماد نیست
 *
 * ⚠ حافظه: این ماژول گران است. در N=4096 با ۴ اکتاو و ۸ صدا:
 *       work  ۱۹۲ کیلوبایت  +  خروجی  ۵۱۲ کیلوبایت  =  ۷۰۴ کیلوبایت
 *   یعنی روی STM32F4 (۱۹۲ کیلوبایت RAM) جا نمی‌شود. این امکان برای
 *   هاست و MCUهای بزرگ (H7 با SDRAM) است؛ روی برد کوچک رکورد را
 *   کوتاه کنید یا تعداد اکتاو/صدا را کم کنید — اعداد زیر را
 *   FFTA_CwtWorkComplex به شما می‌گوید، پیش از آنکه مالloc کنید.
 *
 * Build (host):
 *   gcc -std=c99 -O2 -Wall -I libs/FFT_lib/include \
 *       libs/FFT_lib/src/[all].c libs/FFT_lib/examples/cwt_usage.c \
 *       -lm -o /tmp/ffta_cwt_demo
 */
#include "ffta_cwt.h"
#include <math.h>
#include <stdio.h>
#include <stdlib.h>

#define NS 2048u
#define FS 10000.0f
#define OCT 4u
#define VOI 8u

int main(void)
{
    /* --- ۱) اندازهٔ حافظه را قبل از تخصیص بپرس ------------------ */
    const uint32_t scales = FFTA_CwtScaleCount(OCT, VOI);
    const uint32_t workLen = FFTA_CwtWorkComplex(NS, OCT, VOI);
    const uint32_t minN = FFTA_CwtMinimumSamples(OCT, VOI);
    const uint32_t tlen = FFTA_CwtTransformLength(NS, OCT, VOI);

    printf("scales                 : %u\n", scales);
    printf("shortest usable record : %u samples\n", minN);
    printf("internal FFT length    : %u\n", tlen);
    printf("work buffer            : %u complex = %.1f KiB\n",
           workLen, (double)workLen * 8.0 / 1024.0);
    printf("magnitude output       : %u floats  = %.1f KiB\n",
           scales * NS, (double)scales * NS * 4.0 / 1024.0);

    if (NS < minN) { printf("record too short\n"); return 1; }

    /* --- ۲) حافظهٔ متعلق به فراخواننده -------------------------- */
    float* sig  = (float*)malloc(NS * sizeof(float));
    float* mag  = (float*)malloc((size_t)scales * NS * sizeof(float));
    float* as   = (float*)malloc(scales * sizeof(float));
    float* fz   = (float*)malloc(scales * sizeof(float));
    float* coi  = (float*)malloc(scales * sizeof(float));
    float* rHz  = (float*)malloc(NS * sizeof(float));
    float* rMag = (float*)malloc(NS * sizeof(float));
    FFTA_Complex32* work =
        (FFTA_Complex32*)malloc((size_t)workLen * sizeof(FFTA_Complex32));
    if (!sig || !mag || !as || !fz || !coi || !rHz || !rMag || !work) {
        printf("out of memory\n"); return 1;
    }

    /* --- ۳) یک چیرپ خطی: ۳۰۰ ← ۱۲۰۰ هرتز ----------------------- */
    const double f0 = 300.0, f1 = 1200.0, T = (double)NS / FS;
    for (uint32_t i = 0; i < NS; ++i) {
        const double t = (double)i / FS;
        const double ph = 2.0 * M_PI * (f0 * t + 0.5 * (f1 - f0) / T * t * t);
        sig[i] = (float)sin(ph);
    }

    /* --- ۴) تبدیل ------------------------------------------------ */
    FFTA_CwtConfig cfg;
    cfg.sampleRateHz = FS;
    cfg.octaves = OCT;
    cfg.voices  = VOI;

    FFTA_CwtResult r;
    r.scaleSamples = as;
    r.frequencyHz  = fz;
    r.coiSamples   = coi;
    r.magnitudeSq  = mag;

    FFTA_Status st = FFTA_CwtAnalyzeF32(sig, NS, &cfg, &r, work, workLen);
    if (st != FFTA_OK) { printf("analyze failed: %d\n", (int)st); return 1; }

    printf("\nscale→frequency map (اولین و آخرین چند تا):\n");
    for (uint32_t s = 0; s < scales; ++s) {
        if (s < 3u || s + 3u >= scales)
            printf("  scale %2u : a=%8.2f samples  f=%9.2f Hz  COI=%8.1f\n",
                   s, r.scaleSamples[s], r.frequencyHz[s], r.coiSamples[s]);
        else if (s == 3u) printf("  ...\n");
    }

    /* --- ۵) ریج: فرکانس لحظه‌ای ---------------------------------- */
    /* excludeCoi=true یعنی ستون‌هایی که لبهٔ رکورد آلوده‌شان کرده
     * دور ریخته می‌شوند. این مهم است: بدون آن، ابتدا و انتهای چیرپ
     * به سمت فرکانس اشتباه کشیده می‌شود. */
    st = FFTA_CwtRidgeF32(&r, true, rHz, rMag);
    if (st != FFTA_OK) { printf("ridge failed: %d\n", (int)st); return 1; }

    printf("\nridge vs the true chirp law:\n");
    printf("  %8s %12s %12s %10s\n", "t (ms)", "ridge Hz", "true Hz", "err Hz");
    double worst = 0.0; uint32_t counted = 0;
    for (uint32_t i = 0; i < NS; ++i) {
        if (rHz[i] <= 0.0f) continue;            /* داخل COI، رد شده */
        const double t = (double)i / FS;
        const double truth = f0 + (f1 - f0) * t / T;
        const double err = fabs((double)rHz[i] - truth);
        if (err > worst) worst = err;
        ++counted;
        if (i % 256u == 0u)
            printf("  %8.1f %12.2f %12.2f %10.2f\n",
                   t * 1e3, (double)rHz[i], truth, err);
    }
    printf("\n  columns outside COI : %u of %u\n", counted, NS);
    printf("  worst ridge error   : %.2f Hz\n", worst);
    printf("  (پهنای یک صدا اینجا %.1f%% است، پس چند ده هرتز خطا\n"
           "   در %.0f هرتز یعنی زیر یک صدا — همان حد تفکیک ذاتی)\n",
           100.0 * (pow(2.0, 1.0 / VOI) - 1.0), f1);

    free(sig); free(mag); free(as); free(fz); free(coi);
    free(rHz); free(rMag); free(work);
    return 0;
}
