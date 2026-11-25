/*
 * distortion_usage.c — اندازه‌گیری اعوجاج: THD+N، SINAD، ENOB و IMD
 *
 * نشان می‌دهد:
 *   - FFTA_EasyDistortion()   یک فراخوانی: THD+N از یک بافر خام
 *   - FFTA_EasyImd()          یک فراخوانی: اعوجاج تقابلی دو-تنی
 *   - FFTA_ThdPlusNF32()      مسیر مستقیم، وقتی طیف از قبل موجود است
 *
 * نکتهٔ اندازه‌گیری: برای یک تُن غیرهمدوس (non-coherent) پنجرهٔ
 * flat-top دقیق‌ترین دامنه را می‌دهد. با پنجرهٔ Hann دامنهٔ پیک تا
 * ۱.۵ دسی‌بل خطا دارد مگر اینکه تصحیح scalloping اعمال شود — که
 * این کتابخانه خودش انجام می‌دهد، ولی flat-top حاشیهٔ امن‌تری دارد.
 *
 * Build (host):
 *   gcc -std=c99 -O2 -Wall -I libs/FFT_lib/include \
 *       libs/FFT_lib/src/[all].c libs/FFT_lib/examples/distortion_usage.c \
 *       -lm -o /tmp/ffta_distortion_demo
 */
#include "ffta_easy.h"
#include "ffta_distortion.h"
#include <math.h>
#include <stdio.h>

#define N  4096u
#define FS 48000.0f

/* آرنای کتابخانه: هیچ malloc ای در کتابخانه نیست، حافظه مال شماست. */
static unsigned char arena[114752]; /* = FFTA_EasyRequiredBytes(4096) */
static float signalBuf[N];

static void banner(const char* t)
{
    printf("\n== %s ==\n", t);
}

int main(void)
{
    FFTA_Easy easy;
    FFTA_Status st;

    /* --- ۱) راه‌اندازی ------------------------------------------- */
    printf("FFTA_EasyRequiredBytes(%u) = %zu bytes\n",
           N, FFTA_EasyRequiredBytes(N));

    st = FFTA_EasyInit(&easy, N, FS, arena, sizeof(arena));
    if (st != FFTA_OK) { printf("init failed: %d\n", (int)st); return 1; }

    /* flat-top برای دقت دامنه روی تُن غیرهمدوس */
    FFTA_EasySetWindow(&easy, FFTA_WINDOW_FLATTOP);

    /* --- ۲) THD+N روی یک تُن با هارمونیک دوم عمدی --------------- */
    banner("THD+N: تُن ۱ کیلوهرتز + ۱٪ هارمونیک دوم");
    {
        const float f0 = 1000.0f;
        for (unsigned i = 0; i < N; ++i) {
            const double t = (double)i / FS;
            signalBuf[i] = (float)(1.0 * sin(2.0 * M_PI * f0 * t)
                                 + 0.01 * sin(2.0 * M_PI * 2.0 * f0 * t));
        }

        FFTA_ThdPlusNResult r;
        st = FFTA_EasyDistortion(&easy, signalBuf, N, &r);
        if (st != FFTA_OK) { printf("  failed: %d\n", (int)st); return 1; }

        printf("  fundamental      : %10.3f Hz\n", r.fundamentalHz);
        printf("  THD+N            : %10.4f %%   (%.2f dB)\n",
               r.thdPlusNPercent, r.thdPlusNDb);
        printf("  SINAD            : %10.2f dB\n", r.sinadDb);
        printf("  ENOB             : %10.2f bits\n", r.enobBits);
        /* ۱٪ هارمونیک دوم ⇒ THD+N باید حدود ۱٪ باشد */
    }

    /* --- ۳) همان اندازه‌گیری روی یک تُن تمیز -------------------- */
    banner("THD+N: تُن تمیز (کف عددی float32)");
    {
        for (unsigned i = 0; i < N; ++i)
            signalBuf[i] = (float)sin(2.0 * M_PI * 1000.0 * (double)i / FS);

        FFTA_ThdPlusNResult r;
        if (FFTA_EasyDistortion(&easy, signalBuf, N, &r) == FFTA_OK) {
            printf("  THD+N            : %10.4f %%\n", r.thdPlusNPercent);
            printf("  SINAD            : %10.2f dB\n", r.sinadDb);
            printf("  ENOB             : %10.2f bits\n", r.enobBits);
            printf("  (این سقف دقت float32 است، نه اعوجاج سیگنال)\n");
        }
    }

    /* --- ۴) یک ریل DC نباید THD+N را خراب کند ------------------- */
    banner("THD+N: همان تُن روی ریل ۵ ولت DC");
    {
        for (unsigned i = 0; i < N; ++i)
            signalBuf[i] = 5.0f +
                (float)sin(2.0 * M_PI * 1000.0 * (double)i / FS);

        FFTA_ThdPlusNResult r;
        if (FFTA_EasyDistortion(&easy, signalBuf, N, &r) == FFTA_OK) {
            printf("  fundamental      : %10.3f Hz  (باید ۱۰۰۰ بماند)\n",
                   r.fundamentalHz);
            printf("  THD+N            : %10.4f %%\n", r.thdPlusNPercent);
            printf("  (کل لوب اصلی DC از جست‌وجوی پیک و از جمع نویز حذف\n"
                   "   می‌شود؛ وگرنه همین سیگنال ۲۴.۵٪ خوانده می‌شد)\n");
        }
    }

    /* --- ۵) IMD دو-تنی ------------------------------------------- */
    banner("IMD: دو تُن ۱۹ و ۲۰ کیلوهرتز");
    {
        for (unsigned i = 0; i < N; ++i) {
            const double t = (double)i / FS;
            const double a = 0.5 * sin(2.0 * M_PI * 19000.0 * t);
            const double b = 0.5 * sin(2.0 * M_PI * 20000.0 * t);
            /* غیرخطی‌سازی مکعبی ⇒ محصولات مرتبهٔ سوم */
            const double x = a + b;
            signalBuf[i] = (float)(x - 0.02 * x * x * x);
        }

        FFTA_ImdResult r;
        st = FFTA_EasyImd(&easy, signalBuf, N, &r);
        if (st != FFTA_OK) {
            printf("  refused (status %d) — دو تُن معتبر پیدا نشد\n", (int)st);
        } else {
            printf("  tone 1 / tone 2  : %8.1f Hz / %8.1f Hz\n",
                   r.f1Hz, r.f2Hz);
            printf("  IMD total        : %10.4f %%   (%.2f dB)\n",
                   r.imdPercent, r.imdDb);
            printf("  third-order (IM3): %10.2f dB\n", r.imd3Db);
            printf("  worst product    : %8.1f Hz at %.2f dBc\n",
                   r.worstProductHz, r.worstProductDbc);
            printf("  products counted : %10u\n",
                   (unsigned)r.productCount);
        }
    }

    /* --- ۶) کتابخانه باید اندازه‌گیری بی‌معنا را رد کند ---------- */
    banner("ردِ ورودی نامعتبر");
    {
        for (unsigned i = 0; i < N; ++i)
            signalBuf[i] = (float)sin(2.0 * M_PI * 1000.0 * (double)i / FS);

        FFTA_ImdResult r;
        st = FFTA_EasyImd(&easy, signalBuf, N, &r);
        printf("  IMD روی یک تُن تنها: status %d %s\n", (int)st,
               st == FFTA_OK ? "(!! باید رد می‌شد)"
                             : "— درست: عدد ساختگی تولید نمی‌کند");
    }

    printf("\n");
    return 0;
}
