/*
 * power_usage.c — کیفیت توان، کنتور برق، و عیب‌یابی درایو
 *
 * این مثال پنج اندازه‌گیری استانداردمحور را نشان می‌دهد که در
 * نیروگاه، تابلو، کنتور و درایو واقعاً گرفته می‌شوند:
 *
 *   ۱. گروه‌بندی هارمونیک طبق IEC 61000-4-7  (چرا خواندن یک بین غلط است)
 *   ۲. کمیت‌های توان طبق IEEE 1459            (چرا S² = P² + Q² دیگر برقرار نیست)
 *   ۳. مؤلفه‌های متقارن و نامتعادلی           (IEC در برابر NEMA)
 *   ۴. MCSA — میله‌ی شکستهٔ روتور            (و شرط قابل‌اندازه‌گیری بودن)
 *   ۵. یکسوساز / DC-link و ریپل سوئیچینگ      (خازن خسته یا دیود سوخته؟)
 *
 * ⚠ هیچ‌کدام گواهی نیست: نه کنتور تجاری قانونی می‌سازد، نه زنجیرهٔ
 *   تجمیع Class A استاندارد IEC 61000-4-30 را پیاده می‌کند.
 *
 * Build (host):
 *   gcc -std=c99 -O2 -Wall -I libs/FFT_lib/include \
 *       libs/FFT_lib/src/[all].c libs/FFT_lib/examples/power_usage.c \
 *       -lm -o /tmp/ffta_power_demo
 */
#include "ffta_grid.h"
#include "ffta_drive.h"
#include <math.h>
#include <stdio.h>
#include <string.h>

#define BINS 1024u

static float mag[BINS];
static FFTA_Complex32 vspec[BINS], ispec[BINS];

int main(void)
{
    /* ================= ۱) IEC 61000-4-7 ================= */
    puts("== ۱) گروه‌بندی هارمونیک (IEC 61000-4-7) ==");
    {
        const float lineHz = 50.0f;
        const uint32_t cycles = FFTA_IecCyclesForLine(lineHz);
        printf("  پنجرهٔ استاندارد : %u سیکل = ۲۰۰ میلی‌ثانیه\n", cycles);
        printf("  در نرخ ۱۰ کیلوهرتز: %u نمونه\n",
               FFTA_IecWindowSamples(10000.0f, lineHz));
        printf("  تفکیک حاصل      : %.1f Hz\n\n", lineHz / (float)cycles);

        /* دو بار واقعی:  (الف) هارمونیک پنجم تمیز و روی بین،
         *                 (ب) همان انرژی ولی روی همسایه‌ها پخش شده —
         * که دقیقاً کاری است که یک بار نوسانی با شبکه می‌کند. */
        FFTA_IecHarmonic h[6];
        FFTA_IecSummary s;

        memset(mag, 0, sizeof mag);
        mag[10] = 230.0f; mag[50] = 23.0f;       /* ۱۰٪ هارمونیک ۵ */
        FFTA_IecHarmonicGroupsF32(mag, BINS, cycles, 5.0f, h, 6, &s);
        printf("  (الف) هارمونیک ۵ دقیقاً روی بین:\n");
        printf("        تک‌بین %6.2f  زیرگروه %6.2f  THD-bin %5.2f%%  THD-S %5.2f%%\n",
               h[4].harmonicBin, h[4].subgroup, s.thdBinPct, s.thdSubgroupPct);

        memset(mag, 0, sizeof mag);
        mag[10] = 230.0f;
        mag[49] = 16.26f; mag[51] = 16.26f;      /* همان توان، پخش‌شده */
        FFTA_IecHarmonicGroupsF32(mag, BINS, cycles, 5.0f, h, 6, &s);
        printf("  ( ب ) همان انرژی ولی پخش روی همسایه‌ها:\n");
        printf("        تک‌بین %6.2f  زیرگروه %6.2f  THD-bin %5.2f%%  THD-S %5.2f%%\n",
               h[4].harmonicBin, h[4].subgroup, s.thdBinPct, s.thdSubgroupPct);
        printf("\n  ⇒ خواندن تک‌بین می‌گوید «هیچ اعوجاجی نیست». زیرگروه\n"
               "    همان ۱۰ درصد را می‌بیند. این تمام دلیل وجود\n"
               "    گروه‌بندی در استاندارد است.\n");

        /* بین‌هارمونیک: چیزی که روی هیچ هارمونیکی نمی‌نشیند */
        memset(mag, 0, sizeof mag);
        mag[10] = 230.0f; mag[35] = 12.0f;       /* ۱۷۵ هرتز */
        FFTA_IecHarmonicGroupsF32(mag, BINS, cycles, 5.0f, h, 6, &s);
        printf("\n  بین‌هارمونیک ۱۷۵ هرتز (اینورتر PV / شارژر خودرو):\n");
        printf("        THD-S %.3f%%  ولی گروه بین‌هارمونیک = %.2f\n",
               s.thdSubgroupPct, h[2].interharmGroup);
        printf("        (در THD دیده نمی‌شود — ولی فلیکر می‌سازد)\n");
    }

    /* ================= ۲) IEEE 1459 ================= */
    puts("\n== ۲) کمیت‌های توان (IEEE 1459-2010) ==");
    {
        FFTA_PowerQuantities q;
        const float r2 = (float)M_SQRT2;

        /* بار خطی: ۲۳۰ ولت، ۱۰ آمپر، ضریب توان ۰.۸ تأخیری */
        memset(vspec, 0, sizeof vspec); memset(ispec, 0, sizeof ispec);
        vspec[10].re = 230.0f * r2;
        const double ph = -acos(0.8);
        ispec[10].re = 10.0f * r2 * (float)cos(ph);
        ispec[10].im = 10.0f * r2 * (float)sin(ph);
        FFTA_PowerQuantitiesF32(vspec, ispec, BINS, 10u, &q);
        printf("  بار خطی، PF=0.8 تأخیری:\n");
        printf("    P %8.1f W   Q1 %8.1f var   S %8.1f VA\n",
               (double)q.activeP, (double)q.reactiveQ1, (double)q.apparentS);
        printf("    PF %.4f   PF جابه‌جایی %.4f   THD_I %.2f%%\n",
               (double)q.powerFactor, (double)q.displacementPf,
               (double)q.thdCurrentPct);
        printf("    ⇒ اینجا بانک خازنی جواب می‌دهد: تمام توان غیرفعال\n"
               "      از جابه‌جایی فاز می‌آید.\n");

        /* بار غیرخطی: همان توان فعال، ولی جریان اعوجاجی */
        memset(ispec, 0, sizeof ispec);
        ispec[10].re = 10.0f * r2;            /* ۱۰ آمپر، هم‌فاز */
        ispec[50].re =  5.0f * r2;            /* ۵ آمپر هارمونیک ۵ */
        ispec[70].re =  3.0f * r2;            /* ۳ آمپر هارمونیک ۷ */
        FFTA_PowerQuantitiesF32(vspec, ispec, BINS, 10u, &q);
        printf("\n  بار غیرخطی (یکسوساز)، همان ۲۳۰۰ وات:\n");
        printf("    P %8.1f W   S %8.1f VA   SN %8.1f VA\n",
               (double)q.activeP, (double)q.apparentS, (double)q.apparentSn);
        printf("    DI %7.1f  DV %7.1f  SH %7.1f   N %8.1f var\n",
               (double)q.distortionDi, (double)q.distortionDv,
               (double)q.apparentSh, (double)q.nonactiveN);
        printf("    PF %.4f   PF جابه‌جایی %.4f   THD_I %.2f%%\n",
               (double)q.powerFactor, (double)q.displacementPf,
               (double)q.thdCurrentPct);
        printf("    ⇒ PF جابه‌جایی برابر ۱ است ولی PF واقعی نیست.\n"
               "      بانک خازنی اینجا هیچ کمکی نمی‌کند — فیلتر\n"
               "      اکتیو لازم است. دقیقاً همین تفکیک، دلیل وجود\n"
               "      IEEE 1459 است.\n");
        const double lhs = (double)q.apparentSn * q.apparentSn;
        const double rhs = (double)q.distortionDi * q.distortionDi
                         + (double)q.distortionDv * q.distortionDv
                         + (double)q.apparentSh * q.apparentSh;
        printf("    بررسی اتحاد SN² = DI²+DV²+SH² : %.1f  vs  %.1f\n",
               lhs, rhs);
    }

    /* ================= ۳) نامتعادلی سه‌فاز ================= */
    puts("\n== ۳) مؤلفه‌های متقارن و نامتعادلی ==");
    {
        FFTA_SequenceComponents sc;
        const double A = 400.0, B = 404.0, C = 394.0;

        /* ⚠ دام: نمی‌توان سه دامنهٔ خط-به-خط را با زوایای اسمی
         *   ۰/−۱۲۰/+۱۲۰ به Fortescue داد. سه ولتاژ خط-به-خط باید
         *   جمعشان صفر شود، و زوایای اسمی این شرط را نقض می‌کنند؛
         *   نتیجه یک توالی صفرِ ساختگی است که روی هیچ سیستم
         *   سه‌سیمه‌ای وجود ندارد. زوایای واقعی را از قانون
         *   کسینوس‌ها می‌سازیم تا مثلث ببندد. */
        const double angB = acos((A * A + B * B - C * C) / (2.0 * A * B));
        const double t1 = -(M_PI - angB);
        FFTA_Complex32 vab, vbc, vca;
        vab.re = (float)A;                 vab.im = 0.0f;
        vbc.re = (float)(B * cos(t1));     vbc.im = (float)(B * sin(t1));
        vca.re = (float)(-(A + B * cos(t1)));
        vca.im = (float)(-(B * sin(t1)));

        printf("  ولتاژهای خط-به-خط : %.0f / %.0f / %.0f V\n", A, B, C);
        printf("  بررسی بسته‌شدن     : |Vab+Vbc+Vca| = %.3e\n",
               hypot((double)(vab.re + vbc.re + vca.re),
                     (double)(vab.im + vbc.im + vca.im)));

        if (FFTA_SequenceComponentsF32(vab, vbc, vca, &sc) == FFTA_OK) {
            printf("  توالی مثبت  V1    : %8.3f\n", (double)sc.positiveMag);
            printf("  توالی منفی  V2    : %8.3f\n", (double)sc.negativeMag);
            printf("  توالی صفر   V0    : %8.3e  (سه‌سیمه ⇒ باید صفر باشد)\n",
                   (double)sc.zeroMag);
            printf("\n  نامتعادلی IEC (فازورها) : %6.4f %%\n",
                   (double)sc.unbalanceIecPct);
        }
        printf("  نامتعادلی IEC (دامنه‌ها): %6.4f %%\n",
               (double)FFTA_UnbalanceIecFromMagnitudesPct(
                           (float)A, (float)B, (float)C));
        printf("  نامتعادلی NEMA          : %6.4f %%\n",
               (double)FFTA_UnbalanceNemaPct((float)A, (float)B, (float)C));
        printf("\n  ⇒ دو مسیر مستقل IEC تا هفت رقم یکی می‌شوند؛ پس هر دو\n"
               "    درست پیاده شده‌اند. ولی NEMA عدد دیگری می‌دهد — چون\n"
               "    تعریف دیگری است، نه چون یکی اشتباه است. هر حدی را\n"
               "    با همان تعریفی بسنجید که با آن نوشته شده.\n"
               "    ۲ درصد توالی منفی می‌تواند ۸ درصد یا بیشتر به دمای\n"
               "    سیم‌پیچ موتور اضافه کند.\n");
    }

    /* ================= ۴) MCSA ================= */
    puts("\n== ۴) MCSA — میله‌ی شکستهٔ روتور ==");
    {
        const float lineHz = 50.0f;
        const uint32_t poles = 4u;
        const float nsync = FFTA_MotorSynchronousRpm(lineHz, poles);
        const float nrun = 1470.0f;
        const float slip = FFTA_MotorSlip(nsync, nrun);
        printf("  موتور ۴ قطب، ۵۰ هرتز، %.0f دور بر دقیقه\n", (double)nrun);
        printf("  سرعت سنکرون %.0f   لغزش %.4f (%.2f%%)\n",
               (double)nsync, (double)slip, 100.0 * (double)slip);
        printf("  پس باندهای کناری در %.1f و %.1f هرتز\n\n",
               (double)(lineHz * (1.0f - 2.0f * slip)),
               (double)(lineHz * (1.0f + 2.0f * slip)));

        /* رکورد بلند: ۶۵۵۳۶ نمونه در ۲ کیلوهرتز = ۳۲.۸ ثانیه */
        enum { NF = 65536 };
        static float a[NF / 2 + 1];
        const float fs = 2000.0f;
        const double bw = (double)fs / NF;
        FFTA_RotorBarReport rb;

        const struct { const char* name; float sb; } cases[] = {
            { "سالم",            0.00178f },   /* -55 dBc */
            { "مشکوک",           0.0045f  },   /* -47 dBc */
            { "میله شکسته",      0.01f    },   /* -40 dBc */
            { "چند میله / رینگ", 0.05f    },   /* -26 dBc */
        };
        printf("  %-18s %-10s %s\n", "وضعیت واقعی", "dBc", "تشخیص");
        for (unsigned c = 0; c < 4u; ++c) {
            memset(a, 0, sizeof a);
            a[(int)(50.0 / bw + 0.5)] = 1.0f;
            a[(int)(48.0 / bw + 0.5)] = cases[c].sb;
            a[(int)(52.0 / bw + 0.5)] = cases[c].sb;
            if (FFTA_RotorBarScanF32(a, NF / 2 + 1, NF, fs,
                                     lineHz, slip, 3u, &rb) != FFTA_OK)
                continue;
            printf("  %-18s %-10.1f %s\n", cases[c].name,
                   (double)rb.worstDbc,
                   FFTA_RotorConditionName(rb.condition));
        }

        /* و حالا موردی که اصلاً قابل اندازه‌گیری نیست */
        enum { NS = 4096 };
        static float b[NS / 2 + 1];
        memset(b, 0, sizeof b);
        b[(int)(50.0 / ((double)fs / NS) + 0.5)] = 1.0f;
        FFTA_RotorBarScanF32(b, NS / 2 + 1, NS, fs, lineHz, 0.002f, 2u, &rb);
        printf("\n  موتور کم‌بار (لغزش ۰.۲٪) با رکورد کوتاه:\n");
        printf("    فاصلهٔ باند کناری : %.3f Hz = %.2f بین (حداقل لازم %.0f)\n",
               (double)rb.sidebandSpacingHz, (double)rb.binsToSideband,
               (double)FFTA_MCSA_MIN_SIDEBAND_BINS);
        printf("    تشخیص            : %s\n",
               FFTA_RotorConditionName(rb.condition));
        printf("    توصیه            : دست‌کم %.1f ثانیه ضبط کنید\n",
               (double)rb.requiredSeconds);
        printf("    ⇒ کتابخانه عدد می‌دهد ولی نمره نمی‌دهد. بدون این\n"
               "      شرط، دامنهٔ خودِ فرکانس اصلی به‌عنوان «خرابی\n"
               "      شدید» خوانده می‌شد.\n");
    }

    /* ================= ۵) یکسوساز و سوئیچینگ ================= */
    puts("\n== ۵) یکسوساز / DC-link و ریپل سوئیچینگ ==");
    {
        enum { NR = 4096 };
        static float r[NR / 2 + 1];
        const float rfs = 4096.0f;      /* binHz = 1 */
        FFTA_RectifierReport rep;

        /* باس DC سالم شش‌پالسه */
        memset(r, 0, sizeof r);
        r[0] = 600.0f; r[300] = 6.0f; r[600] = 2.0f;
        FFTA_RectifierAnalyzeF32(r, NR / 2 + 1, NR, rfs, 50.0f, &rep);
        printf("  باس سالم  : %u-pulse، ریپل %.1f Hz، %.3f%% از %.0f V",
               rep.pulseNumber, (double)rep.rippleHz,
               (double)rep.ripplePercent, (double)rep.dcLevel);
        printf("، عدم‌تقارن %.1f%%\n", (double)rep.asymmetryPercent);

        /* خازن خسته: همان باس، ریپل سه‌برابر */
        memset(r, 0, sizeof r);
        r[0] = 600.0f; r[300] = 18.0f; r[600] = 6.0f;
        FFTA_RectifierAnalyzeF32(r, NR / 2 + 1, NR, rfs, 50.0f, &rep);
        printf("  خازن خسته : %u-pulse، ریپل %.3f%%، عدم‌تقارن %.1f%%\n",
               rep.pulseNumber, (double)rep.ripplePercent,
               (double)rep.asymmetryPercent);

        /* دیود سوخته: ریپل هم بالا، ولی حالا در فرکانس شبکه هم انرژی هست */
        memset(r, 0, sizeof r);
        r[0] = 600.0f; r[300] = 8.0f; r[50] = 9.0f; r[100] = 5.0f;
        FFTA_RectifierAnalyzeF32(r, NR / 2 + 1, NR, rfs, 50.0f, &rep);
        printf("  دیود سوخته: %u-pulse، ریپل %.3f%%، عدم‌تقارن %.1f%%"
               "، نشتی ۵۰ هرتز %.1f\n",
               rep.pulseNumber, (double)rep.ripplePercent,
               (double)rep.asymmetryPercent, (double)rep.lineFrequencyLeak);
        printf("  ⇒ هر دو ریپل بالا دارند، ولی تعمیرشان یکی نیست. انرژی\n"
               "    در فرکانس شبکه یعنی یک دیود/فاز کار نمی‌کند، نه\n"
               "    اینکه خازن پیر شده.\n");

        /* باس ۱۲-پالسه نباید ۶-پالسه خوانده شود */
        memset(r, 0, sizeof r);
        r[0] = 600.0f; r[600] = 5.0f; r[1200] = 1.0f;
        FFTA_RectifierAnalyzeF32(r, NR / 2 + 1, NR, rfs, 50.0f, &rep);
        printf("  باس ۱۲-پالسه: تشخیص %u-pulse در %.0f Hz "
               "(فرض ۶-پالسه، ریپل خیالی ۳۰۰ هرتز می‌ساخت)\n",
               rep.pulseNumber, (double)rep.rippleHz);

        /* ریپل مبدل سوئیچینگ: فیلتر لازم است یا لِی‌اوت؟ */
        FFTA_ConverterRipple cv;
        memset(r, 0, sizeof r);
        r[0] = 3.3f; r[500] = 0.010f; r[1000] = 0.005f; r[1500] = 0.002f;
        FFTA_ConverterRippleF32(r, NR / 2 + 1, NR, rfs, 0.0f, 0.0f, &cv);
        printf("\n  مبدل الف: f_sw %.0f Hz، ریپل کل %.4f V، "
               "سهم پهن‌باند %.3f\n", (double)cv.switchingHz,
               (double)cv.totalRippleRms, (double)cv.broadbandFraction);
        printf("            ⇒ مسئلهٔ فیلتر است: خازن/سلف بزرگ‌تر.\n");

        memset(r, 0, sizeof r);
        r[0] = 3.3f; r[500] = 0.002f;
        for (int k = 600; k < 1400; k += 7) r[k] = 0.002f;
        FFTA_ConverterRippleF32(r, NR / 2 + 1, NR, rfs, 500.0f, 50.0f, &cv);
        printf("  مبدل  ب : f_sw %.0f Hz، ریپل کل %.4f V، "
               "سهم پهن‌باند %.3f\n", (double)cv.switchingHz,
               (double)cv.totalRippleRms, (double)cv.broadbandFraction);
        printf("            ⇒ مسئلهٔ لِی‌اوت/ESR است. خازن بیشتر\n"
               "              هیچ کاری نمی‌کند.\n");
    }

    puts("\n⚠ این ابزار اندازه‌گیری است، نه گواهی انطباق.");
    return 0;
}
