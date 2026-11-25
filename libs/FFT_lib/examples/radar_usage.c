/*
 * radar_usage.c — آشکارسازی CFAR و هندسهٔ رادار FMCW
 *
 * پیداکردن هدف در یک طیف، «بزرگ‌ترین قله را بردار» نیست. کف نویز
 * ناشناخته است، در باند تغییر می‌کند و با زمان جابه‌جا می‌شود. یک
 * آستانهٔ ثابت یا در هشدار کاذب غرق می‌شود یا کور می‌ماند.
 *
 *   ۱. چرا آستانهٔ ثابت شکست می‌خورد و CFAR نمی‌خورد
 *   ۲. CA در برابر OS: ماسک‌شدن دو هدف نزدیک
 *   ۳. هندسهٔ FMCW: بین → متر و متر بر ثانیه
 *   ۴. نقشهٔ برد-داپلر و CFAR دوبعدی
 *
 * ⚠ اینجا زاویه‌یابی، ردگیری و خوشه‌بندی نیست. یک نقشه وارد
 *   می‌شود، فهرستی از سلول‌ها بیرون می‌آید.
 *
 * Build (host):
 *   gcc -std=gnu99 -O2 -Wall -I libs/FFT_lib/include \
 *       libs/FFT_lib/src/[all].c libs/FFT_lib/examples/radar_usage.c \
 *       -lm -o /tmp/ffta_radar_demo
 */
#include "ffta_detect.h"
#include "ffta_fft.h"
#include <math.h>
#include <stdio.h>
#include <string.h>

#define NCELL 512u
#define RROWS 64u
#define RCOLS 64u

static float profile[NCELL];
static float rdmap[RROWS * RCOLS];
static FFTA_Detection dets[32];
static FFTA_Detection2d dets2[32];

static unsigned rs = 20261104u;
static double expnoise(void)
{
    rs = rs * 1103515245u + 12345u;
    double u = (double)((rs >> 16) & 0x7fff) / 32768.0;
    if (u < 1e-9) u = 1e-9;
    return -log(u);
}

int main(void)
{
    puts("\n===== ۱. آستانهٔ ثابت در برابر CFAR =====\n");

    /* یک پروفیل برد که کف نویزش در نیمهٔ اول پایین و در نیمهٔ دوم
     * بالاست — دقیقاً شکل بازتاب زمین نزدیک در برابر دور. */
    for (uint32_t i = 0; i < NCELL; ++i) {
        const double level = (i < NCELL / 2u) ? 1.0 : 30.0;
        profile[i] = (float)(level * expnoise());
    }
    profile[80]  += 25.0f;    /* هدف روی کف پایین  */
    profile[380] += 750.0f;   /* هدف روی کف بالا   */

    puts("  آستانهٔ ثابت، سه انتخاب:");
    const float fixedThr[] = { 20.0f, 100.0f, 400.0f };
    for (int t = 0; t < 3; ++t) {
        int n = 0, a = 0, b = 0;
        for (uint32_t i = 0; i < NCELL; ++i)
            if (profile[i] > fixedThr[t]) ++n;
        a = profile[80]  > fixedThr[t];
        b = profile[380] > fixedThr[t];
        printf("    آستانه %5.0f → %3d عبور، هدف نزدیک %s، هدف دور %s\n",
               (double)fixedThr[t], n, a ? "دیده شد" : "گم شد",
               b ? "دیده شد" : "گم شد");
    }
    puts("  هیچ آستانهٔ ثابتی هر دو را بدون سیل هشدار کاذب نمی‌گیرد.");

    FFTA_CfarConfig cfg = FFTA_CfarDefaults();
    cfg.trainingCells = 16u;
    cfg.guardCells = 2u;
    cfg.falseAlarmRate = 1.0e-4f;

    FFTA_DetectionReport rep;
    if (FFTA_CfarDetect1dF32(profile, NCELL, &cfg, dets, 32,
                             &rep) == FFTA_OK) {
        printf("\n  CFAR با Pfa=1e-4، %u سلول آموزش، %u محافظ:\n",
               cfg.trainingCells, cfg.guardCells);
        printf("    α = %.3f، کف برآوردی میانگین = %.2f\n",
               (double)rep.alpha, (double)rep.meanNoiseFloor);
        printf("    %u آشکارسازی در %u سلول آزموده‌شده\n",
               rep.totalDetections, rep.cellsTested);
        printf("    %u سلول در دو انتها اصلاً آزمودنی نبودند\n",
               rep.edgeCellsSkipped);
        for (uint32_t i = 0; i < rep.count; ++i)
            printf("      سلول %3u: مقدار %8.1f، آستانهٔ محلی %7.1f، "
                   "SNR %5.1f dB\n", dets[i].index,
                   (double)dets[i].value, (double)dets[i].threshold,
                   (double)dets[i].snrDb);
        puts("\n  آستانه با کف بالا می‌رود و پایین می‌آید؛ نرخ هشدار");
        puts("  کاذب ثابت می‌ماند. «C» در CFAR همین است.");
    }
    puts("\n  ⚠ آن سلول‌های کور در دو انتها واقعی‌اند: با ۱۶+۲ سلول،");
    puts("    ۱۸ سلول اول و آخر پنجرهٔ مرجع ندارند. روی یک پروفیل");
    puts("    کوتاه این یعنی بیشترِ برد. کتابخانه تعدادشان را");
    puts("    گزارش می‌کند تا «هدفی نبود» با «نگاه نکردم» اشتباه نشود.");

    puts("\n===== ۲. CA در برابر OS: ماسک‌شدن =====\n");

    /* دو هدف با فاصلهٔ ۶ سلول و قدرت ۱۸ دسی‌بل بالای کف.
     * اولین نسخهٔ این مثال هدف‌ها را ۲۰۰ برابر گرفته بود و CA هم
     * هر دو را می‌دید — ماسک‌شدن پدیدهٔ هدفِ متوسط است، نه هدف
     * غول‌پیکر، و با عدد غلط اصلاً دیده نمی‌شد. */
    for (uint32_t i = 0; i < NCELL; ++i)
        profile[i] = (float)expnoise();
    profile[200] = 60.0f;
    profile[206] = 60.0f;

    FFTA_CfarConfig ca = cfg, os = cfg;
    ca.trainingCells = 6u;
    os.trainingCells = 6u;
    ca.kind = FFTA_CFAR_CA;
    os.kind = FFTA_CFAR_OS;
    os.osRank = 0.75f;

    const char* names[2] = { "CA (میانگین)    ", "OS (آمارهٔ مرتبی)" };
    FFTA_CfarConfig* cfgs[2] = { &ca, &os };
    printf("  دو هدف هم‌قدرت (%.0f) در سلول‌های ۲۰۰ و ۲۰۶، "
           "کف نویز ۱٫۰\n\n", (double)profile[200]);
    for (int v = 0; v < 2; ++v) {
        FFTA_DetectionReport r;
        int found = 0;
        if (FFTA_CfarDetect1dF32(profile, NCELL, cfgs[v], dets, 32,
                                 &r) != FFTA_OK) continue;
        for (uint32_t i = 0; i < r.count; ++i)
            if (dets[i].index == 200u || dets[i].index == 206u) ++found;
        printf("  %s → %d از ۲ هدف پیدا شد\n", names[v], found);
    }

    /* عدد خامی که همه‌چیز را توضیح می‌دهد: آستانهٔ محلی هر روش
     * دقیقاً روی سلول ۲۰۰. برای همین یک سلول هر دو را دستی
     * می‌سنجیم — تفاوت در تخمین کف است، نه در α. */
    {
        double mean = 0.0;
        float sorted[12];
        uint32_t m = 0u;
        for (uint32_t d = ca.guardCells + 1u;
             d <= ca.guardCells + ca.trainingCells; ++d) {
            sorted[m++] = profile[200u - d];
            sorted[m++] = profile[200u + d];
        }
        for (uint32_t i = 0; i < m; ++i) mean += (double)sorted[i];
        mean /= (double)m;
        for (uint32_t i = 1; i < m; ++i)       /* insertion sort */
            for (uint32_t j = i; j > 0u && sorted[j] < sorted[j - 1u]; --j) {
                const float t = sorted[j];
                sorted[j] = sorted[j - 1u];
                sorted[j - 1u] = t;
            }
        const uint32_t k = (uint32_t)(0.75 * (double)m + 0.5);
        const float alpha = FFTA_CfarAlpha(m, ca.falseAlarmRate);
        printf("\n  روی سلول ۲۰۰، %u سلول مرجع، α = %.2f:\n", m,
               (double)alpha);
        printf("    CA: کف = میانگین = %6.2f → آستانه %7.2f  (هدف %5.1f)\n",
               mean, alpha * mean, (double)profile[200]);
        printf("    OS: کف = %u-اُمین = %6.2f → آستانه %7.2f  (هدف %5.1f)\n",
               k, (double)sorted[k - 1u], alpha * (double)sorted[k - 1u],
               (double)profile[200]);
        puts("\n  هدف همسایه داخل پنجرهٔ آموزش است و میانگین را بالا");
        puts("  می‌برد؛ آمارهٔ مرتبی آن را به ته صف می‌فرستد و نادیده");
        puts("  می‌گیرد. همین یک عدد، تفاوت دیدن و ندیدن است.");
    }
    puts("\n  در CA، هر هدف در سلول‌های آموزشِ دیگری می‌نشیند و کف را");
    puts("  بالا می‌برد؛ هدف دوم خودش را پنهان می‌کند. OS به‌جای");
    puts("  میانگین، k-اُمین مقدار مرتب را برمی‌دارد و چند سلول");
    puts("  مزاحم دیگر تخمین را نمی‌کشند.");

    puts("\n===== ۳. هندسهٔ FMCW خودرویی ۷۷ گیگاهرتز =====\n");

    FFTA_FmcwConfig fc;
    fc.sweepBandwidthHz  = 1.0e9f;
    fc.sweepTimeSeconds  = 50.0e-6f;
    fc.centerFrequencyHz = 77.0e9f;
    fc.sampleRate        = 20.0e6f;
    fc.samplesPerChirp   = 512u;
    fc.chirpsPerFrame    = 128u;

    FFTA_FmcwGeometry g;
    if (FFTA_FmcwGeometryOf(&fc, &g) == FFTA_OK) {
        printf("  پهنای جاروب   : %.1f گیگاهرتز\n",
               (double)fc.sweepBandwidthHz / 1e9);
        printf("  شیب چیرپ      : %.1f مگاهرتز بر میکروثانیه\n",
               (double)g.chirpSlopeHzPerS / 1e12);
        printf("  طول موج       : %.2f میلی‌متر\n",
               (double)g.wavelengthM * 1000.0);
        printf("  تفکیک برد     : %.3f متر   ← فقط از پهنای باند\n",
               (double)g.rangeResolutionM);
        printf("  بیشینهٔ برد    : %.1f متر\n", (double)g.maxRangeM);
        printf("  تفکیک سرعت    : %.3f متر بر ثانیه\n",
               (double)g.velocityResolutionMs);
        printf("  بیشینهٔ سرعت   : ±%.2f متر بر ثانیه (±%.1f کیلومتر بر ساعت)\n",
               (double)g.maxVelocityMs, (double)g.maxVelocityMs * 3.6);

        puts("\n  چند بین و فاصله‌شان بر حسب متر:");
        for (uint32_t b = 0; b <= 40u; b += 10u)
            printf("    بین برد %3u → %7.2f متر\n", b,
                   (double)FFTA_FmcwRangeOfBin(&fc, b));
        puts("\n  و داپلر — نیمهٔ بالایی منفی است:");
        const uint32_t db[] = { 1u, 10u, 64u, 118u, 127u };
        for (int i = 0; i < 5; ++i)
            printf("    بین داپلر %3u → %+7.2f متر بر ثانیه %s\n",
                   db[i], (double)FFTA_FmcwVelocityOfBin(&fc, db[i]),
                   FFTA_FmcwVelocityOfBin(&fc, db[i]) < 0.0f
                       ? "(دور می‌شود)" : "(نزدیک می‌شود)");
        puts("\n  خواندن نیمهٔ بالای داپلر به‌صورت سرعت مثبتِ بزرگ،");
        puts("  خودرویی که دارد نزدیک می‌شود را به خودرویی که با");
        puts("  بیشترین سرعت ممکن می‌گریزد تبدیل می‌کند.");

        /* تفکیک برد فقط به پهنای باند بسته است */
        FFTA_FmcwConfig big = fc;
        big.samplesPerChirp = 4096u;
        FFTA_FmcwGeometry g2;
        FFTA_FmcwGeometryOf(&big, &g2);
        printf("\n  با ۸ برابر کردن طول FFT: تفکیک برد %.3f → %.3f متر\n",
               (double)g.rangeResolutionM, (double)g2.rangeResolutionM);
        puts("  یعنی هیچ تغییری. بین بیشتر، تفکیک همان. درست مثل");
        puts("  زوم چیرپ-زی در ماژول tone.");
    }

    puts("\n===== ۴. CFAR دوبعدی روی نقشهٔ برد-داپلر =====\n");

    for (uint32_t i = 0; i < RROWS * RCOLS; ++i)
        rdmap[i] = (float)expnoise();
    /* سه هدف: ایستا، نزدیک‌شونده، دورشونده */
    rdmap[12u * RCOLS + 64u % RCOLS] = 0.0f;
    rdmap[12u * RCOLS + 0u]  = 400.0f;   /* برد نزدیک، سرعت صفر */
    rdmap[30u * RCOLS + 8u]  = 600.0f;   /* نزدیک‌شونده          */
    rdmap[45u * RCOLS + 120u % RCOLS] = 0.0f;
    rdmap[45u * RCOLS + 56u] = 500.0f;   /* دورشونده             */

    FFTA_CfarConfig c2 = FFTA_CfarDefaults();
    c2.guardCells = 2u;
    c2.trainingCells = 4u;
    c2.falseAlarmRate = 1.0e-5f;

    FFTA_DetectionReport r2;
    if (FFTA_CfarDetect2dF32(rdmap, RROWS, RCOLS, &c2, dets2, 32,
                             &r2) == FFTA_OK) {
        printf("  α = %.2f روی حلقهٔ مرجع، %u سلول آزموده شد\n",
               (double)r2.alpha, r2.cellsTested);
        printf("  %u آشکارسازی:\n\n", r2.totalDetections);
        puts("   ردیف | ستون |    برد   |   سرعت    | SNR");
        puts("   -----+------+----------+-----------+------");
        for (uint32_t i = 0; i < r2.count && i < 8u; ++i) {
            FFTA_FmcwConfig m = fc;
            m.samplesPerChirp = RROWS;
            m.chirpsPerFrame = RCOLS;
            printf("   %4u | %4u | %6.2f m | %+7.2f m/s | %4.1f dB\n",
                   dets2[i].row, dets2[i].col,
                   (double)FFTA_FmcwRangeOfBin(&m, dets2[i].row),
                   (double)FFTA_FmcwVelocityOfBin(&m, dets2[i].col),
                   (double)dets2[i].snrDb);
        }
        puts("\n  حلقهٔ مرجع در دو بعد است: مربع بیرونی منهای هستهٔ");
        puts("  محافظ. هدفی که چند سلول پهن شده، خودش را در تخمین");
        puts("  کف وارد نمی‌کند.");
    }

    puts("");
    return 0;
}
