/*
 * acoustics_usage.c — باندهای اکتاوی، وزن‌دهی A/C، و توصیفگرهای صدا
 *
 * آکوستیک با «بین FFT» حرف نمی‌زند؛ با باندهای کسری-اکتاوی
 * IEC 61260-1 حرف می‌زند. این مثال نشان می‌دهد:
 *
 *   ۱. مرکز باندها واقعاً از کجا می‌آید (پایهٔ ۱۰، نه پایهٔ ۲)
 *   ۲. وزن‌دهی A و C و تفاوت‌شان
 *   ۳. تحلیل یک‌سوم اکتاو روی طیف FFT — و کجا دروغ می‌شود
 *   ۴. توصیفگرهای طیفی و MFCC برای دسته‌بندی صدا
 *
 * ⚠ جمع‌کردن بین‌های FFT با فیلتربانک استاندارد یکی نیست. رواداری
 *   کلاس ۱/۲ دربارهٔ دامنهٔ فیلتر است؛ این روش آن را به ارث نمی‌برد.
 *   این ماژول گواهی صداسنج نمی‌سازد.
 *
 * Build (host):
 *   gcc -std=gnu99 -O2 -Wall -I libs/FFT_lib/include \
 *       libs/FFT_lib/src/[all].c libs/FFT_lib/examples/acoustics_usage.c \
 *       -lm -o /tmp/ffta_acoustics_demo
 */
#include "ffta_octave.h"
#include "ffta_features.h"
#include <math.h>
#include <stdio.h>
#include <string.h>

#define NFFT 8192u
#define BINS (NFFT / 2u + 1u)

static float amp[BINS];
static FFTA_OctaveBand bands[40];
static float melEnergy[26];
static float mfcc[13];

int main(void)
{
    const float fs = 48000.0f;

    puts("\n===== ۱. مرکز باندها: پایهٔ ۱۰ در برابر پایهٔ ۲ =====\n");

    puts("  اندیس | IEC (پایهٔ ۱۰) | پایهٔ ۲ (رایج اما غلط) | برچسب");
    puts("  ------+----------------+------------------------+-------");
    for (int x = -2; x <= 3; ++x) {
        const float iec = FFTA_OctaveCenterHz(FFTA_OCTAVE_1_1, x);
        const double b2 = 1000.0 * pow(2.0, (double)x);
        const float nom = FFTA_OctaveNominalHz(FFTA_OCTAVE_1_1, x);
        printf("  %+5d | %13.2f | %21.2f | %6.0f\n", x, (double)iec,
               b2, (double)nom);
    }
    puts("\n  در ۸ کیلوهرتز اختلاف ۵۷ هرتز است. استاندارد از ۲۰۱۴");
    puts("  پایهٔ ۱۰ را الزامی می‌کند: G = 10^(3/10) = 1.995262.");
    printf("\n  ضریب کیفیت یک‌سوم اکتاو: Q = %.4f (پایهٔ ۲ می‌گوید %.4f)\n",
           (double)FFTA_OctaveQ(FFTA_OCTAVE_1_3),
           1.0 / (pow(2.0, 1.0 / 6.0) - pow(2.0, -1.0 / 6.0)));

    float lo = 0.0f, hi = 0.0f;
    FFTA_OctaveBandEdges(FFTA_OCTAVE_1_3, 0, &lo, &hi);
    printf("  لبه‌های باند ۱ کیلوهرتز: %.2f تا %.2f هرتز "
           "(پهنای نسبی %.1f٪)\n", (double)lo, (double)hi,
           100.0 * (hi - lo) / 1000.0);

    puts("\n===== ۲. وزن‌دهی A و C =====\n");
    puts("  فرکانس | A (dB)  | C (dB)  | تفاوت");
    puts("  -------+---------+---------+-------");
    const float wf[] = { 20.0f, 31.5f, 63.0f, 125.0f, 500.0f,
                         1000.0f, 4000.0f, 8000.0f, 16000.0f };
    for (int i = 0; i < 9; ++i) {
        const float a = FFTA_AWeightingDb(wf[i]);
        const float c = FFTA_CWeightingDb(wf[i]);
        printf("  %6.0f | %+7.2f | %+7.2f | %+6.2f\n",
               (double)wf[i], (double)a, (double)c, (double)(c - a));
    }
    puts("\n  A گوش انسان را در تراز پایین تقلید می‌کند و باس را شدیداً");
    puts("  کم می‌کند؛ C تقریباً تخت است و برای تراز قله به کار می‌رود.");
    puts("  در ۲۰ هرتز اختلافشان بیش از ۴۰ دسی‌بل است — انتخاب وزن،");
    puts("  نه یک جزئیات، که تعیین‌کنندهٔ نتیجه است.");

    puts("\n===== ۳. تحلیل یک‌سوم اکتاو روی طیف =====\n");

    /* غرش یک دستگاه تهویه: انرژی عمدتاً در فرکانس پایین (دامنه
     * ~1/f)، بعلاوهٔ زوزهٔ ۱ کیلوهرتزی پروانه.
     *
     * نسخهٔ اول این مثال تنِ ۱ کیلوهرتزی را غالب گذاشته بود و
     * چون وزن A در ۱ کیلوهرتز صفر است، تراز A و بی‌وزن هر دو
     * ۸۰٫۵ در می‌آمد — عددش درست بود ولی چیزی نشان نمی‌داد. */
    const double binHz = (double)fs / NFFT;
    memset(amp, 0, sizeof amp);
    for (uint32_t k = 1; k < BINS; ++k) {
        const double f = (double)k * binHz;
        if (f < 20.0 || f > 20000.0) continue;
        amp[k] = (float)(0.02 / f);
    }
    amp[(uint32_t)(1000.0 / binHz + 0.5)] += 0.0015f;

    FFTA_OctaveSummary sum;
    if (FFTA_OctaveAnalyzeF32(amp, BINS, NFFT, fs, FFTA_OCTAVE_1_3,
                              -16, 2.0e-5f, bands, 40, &sum) == FFTA_OK) {
        printf("  %u باند، پهنای بین %.3f هرتز\n", sum.count,
               (double)sum.binWidthHz);
        printf("  تراز کل: %.1f dB   وزن‌دار A: %.1f dBA   "
               "(اختلاف %.1f دسی‌بل)\n\n",
               (double)sum.totalDb, (double)sum.totalAWeightedDb,
               (double)(sum.totalDb - sum.totalAWeightedDb));

        puts("  مرکز    | بین | تراز dB | dBA    | معتبر؟");
        puts("  --------+-----+---------+--------+--------");
        for (uint32_t i = 0; i < sum.count; ++i) {
            const FFTA_OctaveBand* b = &bands[i];
            if (b->centerHz > 2000.0f) continue;
            printf("  %7.1f | %3u | %7.1f | %6.1f | %s\n",
                   (double)b->centerHz, b->binCount,
                   (double)b->powerDb, (double)b->aWeightedDb,
                   b->reliable ? "بله" : "خیر ⚠");
        }
        printf("\n  %u باند نامعتبر علامت خورد.\n", sum.unreliableBands);
        puts("  باند ۲۵ هرتز فقط ۵٫۸ هرتز پهنا دارد و پهنای بین ۵٫۹");
        puts("  هرتز است: یک بین. «تراز باند»ی که از یک بین در می‌آید");
        puts("  عدد است، اما اندازه‌گیری نیست. کتابخانه آن را برچسب");
        puts("  می‌زند به‌جای آنکه مثل بقیه گزارش کند.");
        puts("\n  برای باند ۲۵ هرتز به تفکیک بهتر — یعنی رکورد بلندتر —");
        puts("  نیاز است، نه به FFT بزرگ‌تر روی همان داده.");
    }

    puts("\n===== ۴. توصیفگرهای طیفی و MFCC =====\n");

    struct { const char* name; float tilt; float tonePos; } cases[] = {
        { "صدای بم (تاپ تاپ)", 0.030f,  120.0f },
        { "صدای روشن (سوت)  ", 0.002f, 4000.0f },
        { "نویز پهن‌باند     ", 0.0f,      0.0f },
    };

    puts("  منبع               | مرکز ثقل | پخش   | تخت‌بودن | آنتروپی");
    puts("  -------------------+----------+-------+----------+--------");
    for (int c = 0; c < 3; ++c) {
        memset(amp, 0, sizeof amp);
        for (uint32_t k = 1; k < BINS; ++k) {
            const double f = (double)k * binHz;
            if (f > 16000.0) continue;
            amp[k] = (cases[c].tilt > 0.0f)
                ? (float)exp(-cases[c].tilt * f / 100.0)
                : 0.01f;
        }
        if (cases[c].tonePos > 0.0f)
            amp[(uint32_t)(cases[c].tonePos / binHz + 0.5)] += 1.0f;

        FFTA_SpectralFeatures ft;
        if (FFTA_SpectralFeaturesF32(amp, BINS, NFFT, fs, 85.0f,
                                     &ft) != FFTA_OK) continue;
        printf("  %s | %7.0f  | %5.0f | %8.4f | %6.3f\n",
               cases[c].name, (double)ft.centroidHz,
               (double)ft.spreadHz, (double)ft.flatness,
               (double)ft.entropy);
    }
    puts("\n  تخت‌بودن نزدیک ۱ یعنی نویزِ شبه‌سفید، نزدیک ۰ یعنی تنال.");
    puts("  همین یک عدد، تفاوت «یاتاقان سالم» و «یاتاقان سوت‌کش» است.");

    /* MFCC روی طیف آخر */
    if (FFTA_MfccF32(amp, BINS, NFFT, fs, 50.0f, 8000.0f, 26,
                     mfcc, 13, 22.0f) == FFTA_OK) {
        printf("\n  ۱۳ ضریب MFCC (با lifter=22):\n   ");
        for (int i = 0; i < 13; ++i) printf(" %6.2f", (double)mfcc[i]);
        puts("\n\n  اینها ورودی استاندارد هر دسته‌بند صوتی‌اند: تشخیص");
        puts("  گفتار، شناسایی گوینده، پایش صدای ماشین. ضریب صفر");
        puts("  تراز کلی است و معمولاً کنار گذاشته می‌شود.");
    }

    if (FFTA_MelFilterBankF32(amp, BINS, NFFT, fs, 50.0f, 8000.0f,
                              26, melEnergy) == FFTA_OK) {
        printf("\n  پهنای فیلتر مل: اولی %.0f→%.0f هرتز، آخری %.0f→%.0f\n",
               (double)FFTA_MelToHz(FFTA_HzToMel(50.0f)),
               (double)FFTA_MelToHz(FFTA_HzToMel(50.0f) +
                   (FFTA_HzToMel(8000.0f) - FFTA_HzToMel(50.0f)) / 27.0f),
               (double)FFTA_MelToHz(FFTA_HzToMel(50.0f) +
                   25.0f * (FFTA_HzToMel(8000.0f) -
                            FFTA_HzToMel(50.0f)) / 27.0f),
               (double)8000.0f);
        puts("  فیلترها در بم باریک و در زیر پهن‌اند — همان کاری که");
        puts("  حلزون گوش می‌کند، و همان کاری که باندهای اکتاوی");
        puts("  می‌کنند. دو راه برای یک ایده.");
    }

    puts("");
    return 0;
}
