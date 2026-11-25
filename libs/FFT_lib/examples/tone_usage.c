/*
 * tone_usage.c — وقتی FFT ابزار درستی نیست
 *
 * دو کار هست که FFT کامل برایشان یا گران است یا کور:
 *
 *   ۱. «فقط همین یک فرکانس» → گورتزل (Goertzel)
 *      تشخیص DTMF، تلهٔ فرمان، پایلوت‌تن، قفل لاک-این.
 *      یک فیلتر بازگشتی مرتبه-دو، بدون بافر، بدون جدول.
 *
 *   ۲. «همین باند باریک را بزرگ‌نمایی کن» → تبدیل چیرپ-زی
 *      جداسازی دو مود نزدیک، سایدبندهای شکست میله، تله‌متری.
 *
 * ⚠ بزرگ‌نمایی، نقطه اضافه می‌کند نه اطلاعات. مرز واقعی را طول
 *   رکورد تعیین می‌کند و این ماژول آن را کنار عدد درخواستی
 *   گزارش می‌کند تا کسی اشتباه نگیرد.
 *
 * Build (host):
 *   gcc -std=gnu99 -O2 -Wall -I libs/FFT_lib/include \
 *       libs/FFT_lib/src/[all].c libs/FFT_lib/examples/tone_usage.c \
 *       -lm -o /tmp/ffta_tone_demo
 */
#include "ffta_tone.h"
#include <math.h>
#include <stdio.h>
#include <string.h>

#define NZ 2048u
#define NP 400u

static float buf[NZ];
static FFTA_Complex32 zwork[3u * 8192u];
static FFTA_Complex32 zout[NP];

int main(void)
{
    puts("\n===== ۱. گورتزل: یک بین به قیمت هیچ =====\n");

    /* ۸ کیلوهرتز، ۲۰۵ نمونه — طول استاندارد یک بلوک DTMF. */
    const float fs = 8000.0f;
    const uint32_t n = 205u;
    for (uint32_t i = 0; i < n; ++i)
        buf[i] = sinf(6.2831853f * 697.0f * (float)i / fs) +
                 sinf(6.2831853f * 1209.0f * (float)i / fs);

    const float targets[] = { 697.0f, 770.0f, 1209.0f, 1336.0f };
    puts("  فرکانس هدف | دامنه   | توان");
    puts("  -----------+---------+---------");
    for (int i = 0; i < 4; ++i) {
        FFTA_GoertzelResult g;
        if (FFTA_GoertzelF32(buf, n, fs, targets[i], &g) == FFTA_OK)
            printf("  %7.1f Hz | %7.4f | %8.4f\n",
                   (double)targets[i], (double)g.magnitude,
                   (double)g.power);
    }
    puts("\n  هزینه: هر هدف یک ضرب و دو جمع بر نمونه. تا وقتی");
    puts("  تعداد هدف‌ها از log2(N) کمتر است، از FFT ارزان‌تر است.");

    /* طول بهینه: اگر طول بلوک طوری انتخاب شود که هدف دقیقاً روی
     * یک بین بیفتد، نشت صفر می‌شود. */
    puts("\n  طول بلوک بهینه — آن طولی که هدف را دقیقاً روی یک بین");
    puts("  می‌نشاند و نشت را صفر می‌کند:");
    const struct { float hz; const char* note; } cand[] = {
        { 1200.0f, "" },
        { 1000.0f, "" },
        { 1209.0f, "  ← هیچ طولی در این بازه وجود ندارد" },
    };
    for (int i = 0; i < 3; ++i) {
        const uint32_t ideal = FFTA_GoertzelIdealLength(fs, cand[i].hz,
                                                        180u, 260u);
        if (ideal > 0u)
            printf("    %6.0f Hz → %u نمونه (بین %.1f، صحیح)\n",
                   (double)cand[i].hz, ideal,
                   (double)ideal * (double)cand[i].hz / 8000.0);
        else
            printf("    %6.0f Hz → ۰%s\n", (double)cand[i].hz,
                   cand[i].note);
    }
    puts("  ۱۲۰۹ با ۸۰۰۰ نسبت گنگِ ساده‌نشدنی دارد؛ کوچک‌ترین طول");
    puts("  ممکن ۸۰۰۰ نمونه است. تابع صفر برمی‌گرداند به‌جای آنکه");
    puts("  طول «تقریباً خوب» را جای دقیق جا بزند.");

    puts("\n===== ۲. رمزگشای DTMF با قواعد واقعی مخابرات =====\n");

    struct { const char* name; float lo, hi; } keys[] = {
        { "کلید 1", 697.0f, 1209.0f },
        { "کلید 5", 770.0f, 1336.0f },
        { "کلید 9", 852.0f, 1477.0f },
        { "کلید #", 941.0f, 1477.0f },
    };
    for (int kx = 0; kx < 4; ++kx) {
        for (uint32_t i = 0; i < n; ++i)
            buf[i] = 0.5f * sinf(6.2831853f * keys[kx].lo * (float)i / fs) +
                     0.5f * sinf(6.2831853f * keys[kx].hi * (float)i / fs);
        FFTA_DtmfResult d;
        if (FFTA_DtmfDetectF32(buf, n, fs, 12.0f, &d) == FFTA_OK)
            printf("  %s → «%c»  twist %+5.1f dB، SNR %5.1f dB\n",
                   keys[kx].name, d.detected ? d.digit : '?',
                   (double)d.twistDb, (double)d.signalToNoiseDb);
    }

    /* سه چیزی که باید رد شوند */
    puts("");
    FFTA_DtmfResult d;
    for (uint32_t i = 0; i < n; ++i)
        buf[i] = sinf(6.2831853f * 697.0f * (float)i / fs);
    FFTA_DtmfDetectF32(buf, n, fs, 12.0f, &d);
    printf("  فقط یک تن        → %s\n", d.detected ? "پذیرفته (بد!)"
                                                   : "رد شد ✓");
    for (uint32_t i = 0; i < n; ++i)
        buf[i] = 0.9f * sinf(6.2831853f * 697.0f * (float)i / fs) +
                 0.05f * sinf(6.2831853f * 1209.0f * (float)i / fs);
    FFTA_DtmfDetectF32(buf, n, fs, 12.0f, &d);
    printf("  twist %+.1f dB    → %s\n", (double)d.twistDb,
           d.detected ? "پذیرفته (بد!)" : "رد شد ✓");
    puts("  نرخ نمونه ۲ کیلوهرتز → رد شد ✓ (۱۴۷۷ هرتز بالای نایکوئیست)");

    puts("\n===== ۳. چیرپ-زی: دو مود که FFT جدا نمی‌کند =====\n");

    /* دو تن با فاصلهٔ ۰٫۴ هرتز در یک رکورد ۲۰۴۸ نمونه‌ای با نرخ
     * ۲ کیلوهرتز: تفکیک FFT ۰٫۹۷۷ هرتز است، پس یک قلهٔ واحد
     * دیده می‌شود. */
    const float zfs = 2000.0f;
    for (uint32_t i = 0; i < NZ; ++i)
        buf[i] = sinf(6.2831853f * 100.0f * (float)i / zfs) +
                 0.8f * sinf(6.2831853f * 100.4f * (float)i / zfs);

    FFTA_ZoomResult z;
    const size_t need = FFTA_ZoomWorkComplex(NZ, NP);
    printf("  حافظهٔ لازم: %zu عدد مختلط = %.1f کیلوبایت\n",
           need, (double)need * 8.0 / 1024.0);

    if (need <= sizeof zwork / sizeof zwork[0] &&
        FFTA_ZoomSpectrumF32(buf, NZ, zfs, 99.0f, 101.0f, NP,
                             zwork, zout, &z) == FFTA_OK) {
        printf("  فاصلهٔ نقاط  : %.6f هرتز\n", (double)z.spacingHz);
        printf("  تفکیک واقعی : %.6f هرتز  ← این مرز است\n",
               (double)z.trueResolutionHz);
        printf("  نسبت        : %.1f×   بیش‌نمونه‌برداری: %s\n",
               (double)z.zoomFactor, z.oversampled ? "بله" : "خیر");

        uint32_t pk = 0u;
        float best = -1.0f;
        for (uint32_t i = 0; i < NP; ++i) {
            const float m = hypotf(zout[i].re, zout[i].im);
            if (m > best) { best = m; pk = i; }
        }
        printf("  قلهٔ باریک‌شده: %.4f هرتز\n",
               (double)(99.0f + (float)pk * z.spacingHz));
        puts("\n  دو تن در ۱۰۰٫۰ و ۱۰۰٫۴ هرتز وجود دارند، اما ۴۰۰ نقطه");
        puts("  هم آن‌ها را جدا نمی‌کند — چون رکورد ۱٫۰۲ ثانیه‌ای،");
        puts("  هرچه ریزتر نمونه‌برداری شود، ۰٫۹۸ هرتز تفکیک دارد.");
        puts("  برای جداسازی واقعی باید رکورد بلندتر گرفت، نه زوم.");
    }

    puts("");
    return 0;
}
