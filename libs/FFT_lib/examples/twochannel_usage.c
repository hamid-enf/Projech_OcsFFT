/*
 * twochannel_usage.c — تحلیل دوکاناله: FRF، همدوسی، و تأخیر
 *
 * تا پیش از این ماژول، تمام کتابخانه به یک سیگنال نگاه می‌کرد.
 * این مثال به رابطهٔ میان دو سیگنال می‌پردازد — همان چیزی که
 * تحلیل مودال، پایش سلامت سازه، آکوستیک اتاق، شناسایی سامانه،
 * سونار و مکان‌یابی خطا همگی به آن نیاز دارند:
 *
 *   ۱. تابع پاسخ فرکانسی با هر سه برآوردگر H1/H2/Hv
 *   ۲. همدوسی — و چرا یک فریم همیشه عدد ۱٫۰ می‌دهد
 *   ۳. تخمین تأخیر با همبستگی متقابل (مکان‌یابی نشتی/خطا)
 *
 * ⚠ این یک تحلیلگر مودال نیست: استخراج قطب، برازش مودی و
 *   شکل مود اینجا نیست. فقط اندازه‌گیری غیرپارامتری است.
 *
 * Build (host):
 *   gcc -std=gnu99 -O2 -Wall -I libs/FFT_lib/include \
 *       libs/FFT_lib/src/[all].c libs/FFT_lib/examples/twochannel_usage.c \
 *       -lm -o /tmp/ffta_2ch_demo
 */
#include "ffta_xspectrum.h"
#include "ffta_fft.h"
#include "ffta_ifft.h"
#include <math.h>
#include <stdio.h>
#include <string.h>

#define NFFT   512u
#define FRAMES 48u
#define FS     2048.0f

static float xin[NFFT], yin[NFFT];
static FFTA_Complex32 xs[NFFT], ys[NFFT];
static float gxx[NFFT / 2 + 1], gyy[NFFT / 2 + 1];
static FFTA_Complex32 gxy[NFFT / 2 + 1];

static unsigned rngState = 2024u;
static float noise(void)
{
    rngState = rngState * 1103515245u + 12345u;
    return (float)(((rngState >> 16) & 0x7fff) / 16384.0 - 1.0);
}

int main(void)
{
    const uint32_t bins = NFFT / 2u + 1u;

    puts("\n===== ۱. تابع پاسخ فرکانسی یک سیستم مرتبه-دو =====\n");

    /* یک سیستم جرم-فنر-میرا با تشدید در ۲۰۰ هرتز که با نویز
     * سفید تحریک می‌شود. خروجی آلوده به نویز اندازه‌گیری است —
     * یعنی دقیقاً شرطی که H1 برای آن ساخته شده. */
    FFTA_XSpectrum acc;
    FFTA_XSpectrumInit(&acc, gxx, gyy, gxy, bins);

    const double fn = 200.0, zeta = 0.03;

    for (uint32_t f = 0; f < FRAMES; ++f) {
        for (uint32_t n = 0; n < NFFT; ++n) xin[n] = noise();

        /* پاسخ را در حوزهٔ فرکانس می‌سازیم تا مرجع تحلیلی داشته
         * باشیم: Y = H·X با H یک مرتبه-دو کلاسیک. */
        FFTA_ForwardRealF32(xin, xs, NFFT, NULL);

        /* Y = H·X on the lower half, then the CONJUGATE MIRROR on
         * the upper half. Bins above N/2 are negative frequencies;
         * filling them with H evaluated at a positive f = k·fs/N
         * breaks Hermitian symmetry and the inverse comes back at
         * exactly half amplitude — which is what this example did
         * on its first run, and the halving looked for all the
         * world like a library scaling bug. It was the input. */
        for (uint32_t k = 0; k <= NFFT / 2u; ++k) {
            const double fk = (double)k * FS / NFFT;
            const double r  = fk / fn;
            const double dr = 1.0 - r * r;
            const double di = 2.0 * zeta * r;
            const double den = dr * dr + di * di;
            const double hr = dr / den, hi = -di / den;
            const float  xr = xs[k].re, xi = xs[k].im;
            ys[k].re = (float)(xr * hr - xi * hi);
            ys[k].im = (float)(xr * hi + xi * hr);
        }
        for (uint32_t k = 1u; k < NFFT / 2u; ++k) {
            ys[NFFT - k].re =  ys[k].re;
            ys[NFFT - k].im = -ys[k].im;
        }
        ys[0].im = 0.0f;
        ys[NFFT / 2u].im = 0.0f;
        FFTA_InverseRealFromComplexF32(ys, yin, NFFT);

        /* نویز اندازه‌گیری فقط روی خروجی — فرض H1 */
        for (uint32_t n = 0; n < NFFT; ++n) yin[n] += 0.02f * noise();

        FFTA_ForwardRealF32(xin, xs, NFFT, NULL);
        FFTA_ForwardRealF32(yin, ys, NFFT, NULL);
        FFTA_XSpectrumAccumulate(&acc, xs, ys);
    }

    printf("  %u فریم انباشته شد، %.2f هرتز بر بین\n\n",
           acc.frames, (double)FS / NFFT);

    printf("  %-9s | %-9s | %-9s | %-9s | %-7s\n",
           "فرکانس", "|H1|", "|H2|", "حقیقت", "γ²");
    printf("  ----------+-----------+-----------+-----------+--------\n");
    /* Probe at exact bin centres: comparing a measurement at bin 13
     * (52 Hz) against truth evaluated at 50 Hz would show an error
     * that is pure quantisation and nothing to do with H1 or H2. */
    const uint32_t probeBins[] = { 13u, 38u, 50u, 75u, 125u };
    for (int i = 0; i < 5; ++i) {
        const uint32_t k = probeBins[i];
        const float probe = (float)k * FS / NFFT;
        FFTA_FrfBin h1, h2;
        FFTA_FrfBinF32(&acc, k, FFTA_FRF_H1, &h1);
        FFTA_FrfBinF32(&acc, k, FFTA_FRF_H2, &h2);

        const double r  = (double)probe / fn;
        const double dr = 1.0 - r * r, di = 2.0 * zeta * r;
        const double truth = 1.0 / sqrt(dr * dr + di * di);

        printf("  %7.1f Hz | %9.4f | %9.4f | %9.4f | %6.4f\n",
               (double)probe, (double)h1.magnitude,
               (double)h2.magnitude, truth, (double)h1.coherence);
    }

    puts("\n  H1 در قلهٔ تشدید کمی پایین‌تر از حقیقت می‌افتد و همین");
    puts("  باعث می‌شود میرایی بیش از واقع برآورد شود؛ H2 بالاتر");
    puts("  می‌افتد. این دو حقیقت را در میان می‌گیرند.");

    puts("\n===== ۲. همدوسی: دامی که یک فریم می‌گذارد =====\n");

    /* دو سیگنال کاملاً نامرتبط، فقط یک فریم. */
    FFTA_XSpectrum one;
    FFTA_XSpectrumInit(&one, gxx, gyy, gxy, bins);
    for (uint32_t n = 0; n < NFFT; ++n) { xin[n] = noise(); yin[n] = noise(); }
    FFTA_ForwardRealF32(xin, xs, NFFT, NULL);
    FFTA_ForwardRealF32(yin, ys, NFFT, NULL);
    FFTA_XSpectrumAccumulate(&one, xs, ys);

    float coh = -1.0f;
    const FFTA_Status st = FFTA_CoherenceBinF32(&one, 64u, &coh);
    printf("  دو سیگنال کاملاً نامرتبط، ۱ فریم:\n");
    printf("    فرمول خام می‌دهد : 1.000000  (کامل — و بی‌معنا)\n");
    printf("    کتابخانه می‌دهد  : status=%d  (امتناع می‌کند)\n", (int)st);
    puts("\n  با یک میانگین، نابرابری کوشی-شوارتز با تساوی برقرار");
    puts("  است؛ همدوسی ۱٫۰ می‌شود چون داده کم است، نه چون");
    puts("  اندازه‌گیری خوب است. گزارش‌نکردن، درست‌ترین پاسخ است.");

    FFTA_CoherenceReport rep;
    FFTA_CoherenceReportF32(&acc, 20u, 220u, 0.9f, &rep);
    printf("\n  حالا همان باند روی %u فریم: میانگین γ² = %.4f، "
           "%u بین از %u زیر آستانه، قابل‌اعتماد: %s\n",
           acc.frames, (double)rep.meanCoherence,
           rep.binsBelowThreshold, rep.binsConsidered,
           rep.trustworthy ? "بله" : "خیر");

    puts("\n===== ۳. مکان‌یابی با همبستگی متقابل =====\n");

    /* یک رخداد گذرا که با ۳۷ نمونه تأخیر به حسگر دوم می‌رسد —
     * الگوی نشت‌یاب لوله، مکان‌یاب خطای کابل، و سونار. */
    static FFTA_Complex32 work[4u * NFFT];
    static float corr[2u * 64u + 1u];

    memset(xin, 0, sizeof xin);
    memset(yin, 0, sizeof yin);
    for (uint32_t n = 0; n < 24u; ++n) {
        const float env = expf(-(float)n / 6.0f);
        xin[100u + n] = env * sinf(6.2831853f * 0.21f * (float)n);
        yin[137u + n] = env * sinf(6.2831853f * 0.21f * (float)n);
    }
    for (uint32_t n = 0; n < NFFT; ++n) yin[n] += 0.05f * noise();

    FFTA_DelayEstimate de;
    FFTA_Status cs = FFTA_CrossCorrelateF32(xin, yin, NFFT, 2u * NFFT,
                                            work, corr, 64u, true);
    if (cs == FFTA_OK) cs = FFTA_DelayEstimateF32(corr, 64u, FS, &de);
    if (cs == FFTA_OK) {
        printf("  تأخیر      : %+d نمونه  (%.4f ثانیه)\n",
               de.lagSamples, (double)de.delaySeconds);
        printf("  زیرنمونه‌ای : %+.3f نمونه\n", (double)de.lagSubSample);
        printf("  اوج همبستگی: %.4f\n", (double)de.peakValue);
        printf("  حاشیهٔ جدایی: %.2f برابر رقیب بعدی\n",
               (double)de.confidence);
        printf("  کدام جلوتر : %s\n",
               de.bReferenceLeads ? "کانال دوم" : "کانال اول");
        puts("\n  در یک لولهٔ آب با سرعت موج ۱۲۰۰ متر بر ثانیه، این");
        printf("  تأخیر یعنی اختلاف مسیر %.1f متر.\n",
               1200.0 * (double)de.delaySeconds);
    }

    puts("\n  ⚠ «حاشیهٔ جدایی» احتمال نیست؛ فقط می‌گوید اوج چند برابر");
    puts("    بهترین رقیبش است. عدد پایین یعنی چند مسیر یا نویز.\n");
    return 0;
}
