/*
 * machine_usage.c — پایش وضعیت ماشین دوار: بلبرینگ، ISO 20816، عیب‌یابی
 *
 * بزرگ‌ترین کاربرد صنعتی FFT همین است: پمپ، الکتروموتور، فن،
 * کمپرسور، گیربکس. پرسش واقعی «چه فرکانس‌هایی هست» نیست، بلکه
 * «آیا این بلبرینگ دارد خراب می‌شود و چقدر وقت دارم» است.
 *
 * نشان می‌دهد:
 *   - FFTA_BearingFrequenciesF32()  BPFO/BPFI/BSF/FTF از هندسه
 *   - FFTA_VelocityRmsMmPerSec()    شدت ارتعاش طبق ISO 20816
 *   - FFTA_Iso20816Zone()           منطقهٔ A/B/C/D
 *   - FFTA_TimeIndicatorsF32()      کرست فاکتور و کورتوسیس
 *   - FFTA_MachineDiagnoseF32()     نابالانسی / ناهم‌محوری / لقی / بلبرینگ
 *
 * ⚠ یک عدد تنها حکم نیست. مبنا (baseline) بگیرید و روند را دنبال
 *   کنید؛ منطقهٔ شدت بدون تاریخچهٔ ماشین معنای کمی دارد.
 *
 * Build (host):
 *   gcc -std=c99 -O2 -Wall -I libs/FFT_lib/include \
 *       libs/FFT_lib/src/[all].c libs/FFT_lib/examples/machine_usage.c \
 *       -lm -o /tmp/ffta_machine_demo
 */
#include "ffta_machine.h"
#include "ffta_easy.h"
#include <math.h>
#include <stdio.h>
#include <string.h>

#define N  4096u
#define FS 4096.0f           /* binHz = 1.0 — خواندن مثال را ساده می‌کند */
#define RPM 1800.0f          /* ۳۰ هرتز محور */

static unsigned char arena[114752];
static float sig[N];
static float amp[N / 2u + 1u];

int main(void)
{
    /* --- ۱) بلبرینگ ۶۲۰۵: فرکانس‌های خرابی از هندسه ------------- */
    puts("== بلبرینگ 6205 در ۱۸۰۰ دور بر دقیقه ==");
    {
        /* هر سازنده‌ای این چهار عدد را منتشر می‌کند. */
        FFTA_BearingGeometry g;
        g.ballCount       = 9u;
        g.ballDiameter    = 7.94f;    /* mm */
        g.pitchDiameter   = 39.04f;   /* mm */
        g.contactAngleDeg = 0.0f;     /* شیار عمیق */

        FFTA_BearingFrequencies b;
        if (FFTA_BearingFrequenciesF32(&g, RPM, &b) != FFTA_OK) {
            puts("  geometry refused"); return 1;
        }
        printf("  shaft (1x)       : %8.3f Hz\n", b.shaftHz);
        printf("  FTF  (قفسه)      : %8.3f x  = %8.2f Hz\n",
               b.ftfOrder, b.ftfHz);
        printf("  BPFO (رینگ بیرونی): %8.3f x  = %8.2f Hz\n",
               b.bpfoOrder, b.bpfoHz);
        printf("  BPFI (رینگ داخلی) : %8.3f x  = %8.2f Hz\n",
               b.bpfiOrder, b.bpfiHz);
        printf("  BSF  (ساچمه)     : %8.3f x  = %8.2f Hz\n",
               b.bsfOrder, b.bsfHz);
        printf("\n  هیچ‌کدام مضرب صحیحِ سرعت محور نیستند — و همین\n"
               "  چیزی است که آن‌ها را از نابالانسی (۱x) و ناهم‌محوری\n"
               "  (۲x) و لقی (سری هارمونیک) جدا می‌کند.\n");
        printf("  ناوردا: BPFO + BPFI = %.4f = تعداد ساچمه (%u)\n",
               b.bpfoOrder + b.bpfiOrder, g.ballCount);
    }

    /* --- ۲) شدت ارتعاش طبق ISO 20816 ----------------------------- */
    puts("\n== شدت ارتعاش (ISO 20816-3) ==");
    {
        /* یک طیف شتاب ساختگی: ۱x با دامنهٔ در حال رشد. */
        const float levels[] = { 0.5f, 1.5f, 3.0f, 6.0f };
        printf("  %-10s %-12s %-6s %s\n",
               "1x (m/s^2)", "v (mm/s)", "zone", "معنی");
        for (unsigned c = 0; c < 4u; ++c) {
            memset(amp, 0, sizeof amp);
            amp[30] = levels[c];               /* ۳۰ هرتز = ۱x */
            float v = 0.0f;
            if (FFTA_VelocityRmsMmPerSec(amp, N / 2u + 1u, N, FS,
                                         0.0f, 0.0f, &v) != FFTA_OK) continue;
            const FFTA_IsoZone z =
                FFTA_Iso20816Zone(v, FFTA_ISO_GROUP2, FFTA_ISO_RIGID);
            static const char* meaning[] = {
                "نو / بازسازی‌شده", "کارکرد بلندمدت مجاز",
                "نامطلوب — تعمیر را برنامه‌ریزی کنید",
                "غیرقابل‌قبول — خطر آسیب"
            };
            printf("  %-10.2f %-12.4f %-6s %s\n",
                   levels[c], v, FFTA_IsoZoneName(z), meaning[(int)z]);
        }
        printf("\n  (انتگرال‌گیری در حوزهٔ فرکانس انجام می‌شود — تقسیم بر\n"
               "   2*pi*f — نه در حوزهٔ زمان، چون آفست DC شتاب‌سنج در\n"
               "   حوزهٔ زمان به یک رمپ تبدیل می‌شود و جواب را می‌بلعد.\n"
               "   به همین دلیل هم استاندارد کف ۱۰ هرتز می‌گذارد.)\n");
        printf("  مرز منطقهٔ A برای این ماشین: %.2f mm/s\n",
               FFTA_Iso20816ZoneLimit(FFTA_ISO_ZONE_A,
                                      FFTA_ISO_GROUP2, FFTA_ISO_RIGID));
    }

    /* --- ۳) شاخص‌های زمانی: ضربه‌ای بودن ------------------------- */
    puts("\n== کرست فاکتور و کورتوسیس ==");
    {
        FFTA_TimeIndicators ti;
        const char* names[] = { "سینوس خالص", "نویز یکنواخت",
                                "سینوس + ضربه‌های نادر" };
        for (unsigned c = 0; c < 3u; ++c) {
            unsigned seed = 12345u;
            for (uint32_t i = 0; i < N; ++i) {
                seed = seed * 1103515245u + 12345u;
                const float rnd = (float)((seed >> 16) & 0x7FFFu) / 16383.5f - 1.0f;
                const float sine = (float)sin(2.0 * M_PI * 30.0 * i / FS);
                if (c == 0u) sig[i] = sine;
                else if (c == 1u) sig[i] = rnd;
                else sig[i] = sine + ((i % 512u == 0u) ? 8.0f : 0.0f);
            }
            if (FFTA_TimeIndicatorsF32(sig, N, &ti) != FFTA_OK) continue;
            printf("  %-22s rms %7.3f  crest %6.2f  kurtosis %8.2f\n",
                   names[c], ti.rms, ti.crestFactor, ti.kurtosis);
        }
        printf("\n  سینوس خالص : کرست دقیقاً sqrt(2)=1.414، کورتوسیس 1.5\n"
               "  نویز یکنواخت: کورتوسیس 1.8 (مولد اینجا یکنواخت است،\n"
               "               نه گاوسی؛ گاوسی 3.0 می‌دهد)\n"
               "  ضربه‌ای    : کورتوسیس خیلی بالاتر — و این زودتر از\n"
               "               خود طیف بالا می‌رود.\n"
               "  ⚠ تله: وقتی بلبرینگ از یک حفره به چند حفره می‌رسد،\n"
               "    rms سریع‌تر از پیک رشد می‌کند و کرست فاکتور *پایین*\n"
               "    می‌آید. کرست نزولی همراه rms صعودی یعنی مرحلهٔ\n"
               "    آخر، نه بهبود.\n");
    }

    /* --- ۴) عیب‌یابی از روی طیف --------------------------------- */
    puts("\n== نسبت‌دادن عیب ==");
    {
        const uint32_t bins = N / 2u + 1u;
        struct { const char* name; int kind; } cases[] = {
            { "فقط 1x",                 0 },
            { "1x و 2x هم‌اندازه",       1 },
            { "سری ۸ هارمونیکی",         2 },
            { "خطوط غیرهم‌زمان (BPFO)",  3 },
            { "طیف صاف",                4 },
        };
        for (unsigned c = 0; c < 5u; ++c) {
            memset(amp, 0, sizeof amp);
            for (uint32_t k = 1u; k < bins; ++k) amp[k] = 0.001f;  /* کف */
            switch (cases[c].kind) {
                case 0: amp[30] = 1.0f; break;
                case 1: amp[30] = 1.0f; amp[60] = 1.0f; break;
                case 2:
                    for (int h = 1; h <= 8; ++h) {
                        amp[30 * h] = 1.0f / (float)h;
                    }
                    break;
                case 3: amp[108] = 1.0f; amp[215] = 0.6f;
                        amp[323] = 0.4f; break;
                default: break;
            }
            FFTA_MachineReport r;
            if (FFTA_MachineDiagnoseF32(amp, bins, N, FS, RPM, &r) != FFTA_OK)
                continue;
            printf("  %-24s -> %-16s conf %.2f  harm %u  nonsync %.2f\n",
                   cases[c].name, FFTA_MachineFaultName(r.fault),
                   r.confidence, r.harmonicCount, r.nonSynchronousRatio);
        }
        printf("\n  conf یک «حاشیهٔ جدایی» است، نه احتمال. مقدار کم یعنی\n"
               "  «طیف چیز روشنی نمی‌گوید»، نه «احتمالاً سالم است».\n");
    }

    /* --- ۵) زنجیرهٔ کامل: از نمونه تا حکم ------------------------ */
    puts("\n== زنجیرهٔ کامل روی یک سیگنال خام ==");
    {
        FFTA_Easy easy;
        if (FFTA_EasyInit(&easy, N, FS, arena, sizeof arena) != FFTA_OK) {
            puts("  init failed"); return 1;
        }
        FFTA_EasySetWindow(&easy, FFTA_WINDOW_HANN);

        /* یک موتور با نابالانسی: ۱x غالب، کمی ۲x، کمی نویز */
        unsigned seed = 999u;
        for (uint32_t i = 0; i < N; ++i) {
            seed = seed * 1103515245u + 12345u;
            const float rnd = (float)((seed >> 16) & 0x7FFFu) / 16383.5f - 1.0f;
            const double t = (double)i / FS;
            sig[i] = (float)(2.5 * sin(2.0 * M_PI * 30.0 * t)
                           + 0.3 * sin(2.0 * M_PI * 60.0 * t)
                           + 0.05 * rnd);
        }

        FFTA_TimeIndicators ti;
        FFTA_TimeIndicatorsF32(sig, N, &ti);

        float peakHz = 0.0f, peakAmp = 0.0f;
        if (FFTA_EasySpectrum(&easy, sig, N, &peakHz, &peakAmp) == FFTA_OK) {
            float v = 0.0f;
            FFTA_VelocityRmsMmPerSec(easy.magnitude, easy.bins, N, FS,
                                     0.0f, 0.0f, &v);
            const FFTA_IsoZone z =
                FFTA_Iso20816Zone(v, FFTA_ISO_GROUP2, FFTA_ISO_RIGID);
            FFTA_MachineReport r;
            FFTA_MachineDiagnoseF32(easy.magnitude, easy.bins, N, FS, RPM, &r);

            printf("  peak dominant    : %.2f Hz (amp %.3f)\n",
                   peakHz, peakAmp);
            printf("  crest / kurtosis : %.2f / %.2f\n",
                   ti.crestFactor, ti.kurtosis);
            printf("  velocity rms     : %.3f mm/s  -> zone %s\n",
                   v, FFTA_IsoZoneName(z));
            printf("  diagnosis        : %s (conf %.2f)\n",
                   FFTA_MachineFaultName(r.fault), r.confidence);
            printf("  1x / 2x / 3x     : %.3f / %.3f / %.3f\n",
                   r.order1Amplitude, r.order2Amplitude, r.order3Amplitude);
        }
    }

    puts("");
    return 0;
}
