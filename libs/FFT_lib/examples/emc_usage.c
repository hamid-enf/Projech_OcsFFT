/*
 * emc_usage.c — آشکارسازهای CISPR و مقایسه با خط حد
 *
 * این برای پیش-انطباق (pre-compliance) است: تشخیص اینکه برد شما
 * احتمالاً در آزمایشگاه رد می‌شود، پیش از آنکه پول آزمایشگاه را
 * بدهید. ⚠ این کتابخانه گواهی صادر نمی‌کند — RBW واقعی، آنتن،
 * LISN و اتاق را ندارد. عدد را به‌عنوان «هشدار»، نه «نتیجه»، بخوانید.
 *
 * نشان می‌دهد:
 *   - FFTA_DbuVRmsFromAmplitude()  تبدیل دامنهٔ FFT به dBµV
 *   - FFTA_CisprInit/FeedLinear    آشکارسازهای peak / QP / average
 *   - چرا quasi-peak وجود دارد     یک کلیک تنها در برابر قطار پالس
 *   - FFTA_LimitLineCispr32ClassBQp + Evaluate   حکم عبور/رد
 *
 * Build (host):
 *   gcc -std=c99 -O2 -Wall -I libs/FFT_lib/include \
 *       libs/FFT_lib/src/[all].c libs/FFT_lib/examples/emc_usage.c \
 *       -lm -o /tmp/ffta_emc_demo
 */
#include "ffta_emc.h"
#include <math.h>
#include <stdio.h>
#include <string.h>

#define BINS 8u

/* حالت آشکارساز مال فراخواننده است — کتابخانه چیزی تخصیص نمی‌دهد. */
static float qpState[BINS], avgState[BINS], peakState[BINS];
static float envelope[BINS], traceDb[BINS];

static void feed_train(FFTA_CisprDetector* d, float level,
                       int repetitionsPerSecond, float seconds)
{
    /* قاب‌های ۱ میلی‌ثانیه‌ای؛ پالس در هر تکرار یک قاب روشن است. */
    const float dt = 0.001f;
    const int frames = (int)(seconds / dt);
    const int period = (repetitionsPerSecond > 0)
                     ? (int)(1.0f / (dt * (float)repetitionsPerSecond)) : 0;
    for (int f = 0; f < frames; ++f) {
        const int on = (period > 0) ? ((f % period) == 0) : (f == 0);
        for (uint32_t b = 0; b < BINS; ++b)
            envelope[b] = on ? level : 0.0f;
        FFTA_CisprFeedLinear(d, envelope, BINS, dt);
    }
}

static float qp_of(FFTA_CisprDetector* d)
{
    FFTA_CisprTraceDb(d, 0 /* QP */, traceDb, BINS, -200.0f);
    return traceDb[0];
}

int main(void)
{
    /* --- ۱) واحدها: دامنهٔ FFT ← dBµV ---------------------------- */
    printf("== واحدها ==\n");
    printf("  1 V peak              = %.4f dBuV (rms)\n",
           FFTA_DbuVRmsFromAmplitude(1.0f, 0.0f));
    printf("  1 V peak, +10 dB probe= %.4f dBuV\n",
           FFTA_DbuVRmsFromAmplitude(1.0f, 10.0f));
    printf("  (ترم %.4f dB تبدیل peak به rms است — جاافتادنش یعنی\n"
           "   ۳ دسی‌بل خوش‌بینی در گزارش)\n", FFTA_PEAK_TO_RMS_DB);

    /* --- ۲) چرا quasi-peak اصلاً وجود دارد ----------------------- */
    /* QP نویز را بر اساس «چقدر آزاردهنده است» وزن می‌دهد: یک کلیک
     * تک، هرچقدر هم بلند، کم‌اهمیت است؛ همان دامنه با تکرار بالا
     * جدی است. peak هر دو را یکسان می‌بیند. */
    printf("\n== چرا quasi-peak؟ (همان دامنه، نرخ تکرار متفاوت) ==\n");
    {
        const float level = 1.0f;
        const struct { const char* name; int rate; } cases[] = {
            { "یک کلیک تنها", 0 }, { "۱۰ بار در ثانیه", 10 },
            { "۱۰۰ بار در ثانیه", 100 }, { "۵۰۰ بار در ثانیه", 500 },
        };
        for (unsigned c = 0; c < 4u; ++c) {
            FFTA_CisprDetector d;
            memset(qpState, 0, sizeof qpState);
            memset(avgState, 0, sizeof avgState);
            memset(peakState, 0, sizeof peakState);
            if (FFTA_CisprInit(&d, FFTA_CISPR_BAND_BCD, qpState, avgState,
                               peakState, BINS) != FFTA_OK) {
                printf("  init failed\n"); return 1;
            }
            feed_train(&d, level, cases[c].rate, 1.0f);
            FFTA_CisprTraceDb(&d, 2 /* peak */, traceDb, BINS, -200.0f);
            const float pk = traceDb[0];
            const float qp = qp_of(&d);
            printf("  %-18s peak %8.2f dB   QP %8.2f dB   (QP %.2f dB زیر peak)\n",
                   cases[c].name, pk, qp, pk - qp);
        }
        printf("  ⇒ peak برای هر چهار یکسان است، QP نیست. این دقیقاً\n"
               "    همان چیزی است که استاندارد می‌خواهد.\n");
    }

    /* --- ۳) خط حد CISPR 32 کلاس B و درون‌یابی -------------------- */
    printf("\n== خط حد CISPR 32 Class B (QP) ==\n");
    {
        FFTA_LimitLine line;
        if (FFTA_LimitLineCispr32ClassBQp(&line) != FFTA_OK) {
            printf("  limit line failed\n"); return 1;
        }
        const float probe[] = { 0.15f, 0.2739f, 0.5f, 5.0f, 10.0f, 30.0f };
        for (unsigned i = 0; i < 6u; ++i) {
            float lim = 0.0f;
            if (FFTA_LimitLineValueAtMhz(&line, probe[i], &lim))
                printf("  %8.4f MHz -> %7.3f dBuV\n", probe[i], lim);
            else
                printf("  %8.4f MHz -> خارج از بازه\n", probe[i]);
        }
        printf("  (درون‌یابی لگاریتمی در فرکانس است، نه خطی: نقطهٔ\n"
               "   میانی لگاریتمی ۰.۲۷۳۹ مگاهرتز دقیقاً ۶۱ dBuV می‌دهد؛\n"
               "   درون‌یابی خطی ۶۲.۴۶ می‌داد و ۱.۵ دسی‌بل حاشیه را\n"
               "   اشتباه گزارش می‌کرد)\n");

        /* --- ۴) حکم روی یک طیف ساختگی ------------------------- */
        printf("\n== حکم عبور/رد ==\n");
        const float freqs[BINS] = { 200e3f, 400e3f, 800e3f, 2e6f,
                                    6e6f, 12e6f, 20e6f, 28e6f };
        /* یک دستگاه که در ۸۰۰ کیلوهرتز بد رفتار می‌کند */
        float dbuv[BINS] = { 50.0f, 48.0f, 72.0f, 45.0f,
                             52.0f, 50.0f, 51.0f, 49.0f };
        FFTA_LimitVerdict v;
        if (FFTA_LimitLineEvaluate(&line, freqs, dbuv, BINS, &v) != FFTA_OK) {
            printf("  evaluate failed\n"); return 1;
        }
        printf("  judged            : %s\n", v.judged ? "بله" : "خیر");
        printf("  verdict           : %s\n", v.pass ? "PASS" : "FAIL");
        printf("  bins judged       : %u (violating %u)\n",
               v.binsJudged, v.binsViolating);
        printf("  worst margin      : %+.2f dB at %.3f MHz\n",
               v.worstMarginDb, v.worstFrequencyHz / 1e6f);
        printf("  first violation   : %.3f MHz\n", v.firstViolationHz / 1e6f);
        printf("  (حاشیهٔ منفی = بالاتر از حد)\n");

        /* همان دستگاه بعد از اینکه فیلتر ورودی اضافه شده */
        dbuv[2] = 52.0f;
        if (FFTA_LimitLineEvaluate(&line, freqs, dbuv, BINS, &v) == FFTA_OK)
            printf("\n  بعد از فیلتر: %s، بدترین حاشیه %+.2f dB در %.3f MHz\n",
                   v.pass ? "PASS" : "FAIL", v.worstMarginDb,
                   v.worstFrequencyHz / 1e6f);
    }

    printf("\n⚠ یادآوری: این پیش-انطباق است. گواهی انطباق نیست.\n");
    return 0;
}
