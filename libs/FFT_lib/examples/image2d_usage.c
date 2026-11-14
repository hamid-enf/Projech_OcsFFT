/*
 * image2d_usage.c — تبدیل دوبعدی: تصویر، MRI، و بافت‌سنجی
 *
 * بقیهٔ کتابخانه داده را خط می‌بیند. بخش بزرگی از کار واقعی FFT
 * روی شبکه است:
 *
 *   ۱. رفت‌وبرگشت و جابه‌جایی DC — پایهٔ بازسازی MRI
 *   ۲. حذف نویز تناوبی: کاری که در حوزهٔ مکان تقریباً ناممکن است
 *   ۳. هم‌بستگی/کانولوشن سریع برای انطباق الگو
 *   ۴. پروفیل شعاعی: اندازهٔ ساختارهای تکرارشونده در بافت
 *
 * ⚠ حافظه اینجا سریع تمام می‌شود: هر پیکسل مختلط ۸ بایت است،
 *   یعنی ۵۱۲×۵۱۲ برابر ۲ مگابایت. تابع FFTA_Fft2Bytes صورتحساب
 *   را می‌دهد؛ قبل از فرض‌کردن، بپرسید.
 *
 * Build (host):
 *   gcc -std=gnu99 -O2 -Wall -I libs/FFT_lib/include \
 *       libs/FFT_lib/src/[all].c libs/FFT_lib/examples/image2d_usage.c \
 *       -lm -o /tmp/ffta_image_demo
 */
#include "ffta_fft2.h"
#include <math.h>
#include <stdio.h>
#include <string.h>

#define W 64u
#define H 64u

static FFTA_Complex32 img[W * H];
static FFTA_Complex32 kern[W * H];
static FFTA_Complex32 scratch[(W > H) ? W : H];
static float pix[W * H];
static float clean[W * H];
static float mag[W * H];
static float radial[16];

static void ascii(const float* d, const char* title)
{
    static const char ramp[] = " .:-=+*#%@";
    float lo = d[0], hi = d[0];
    for (uint32_t i = 0; i < W * H; ++i) {
        if (d[i] < lo) lo = d[i];
        if (d[i] > hi) hi = d[i];
    }
    printf("  %s  (بازه %.3f … %.3f)\n", title, (double)lo, (double)hi);
    for (uint32_t y = 0; y < H; y += 4u) {
        printf("    ");
        for (uint32_t x = 0; x < W; x += 2u) {
            const float v = (hi > lo) ? (d[y * W + x] - lo) / (hi - lo)
                                      : 0.0f;
            int s = (int)(v * 9.0f + 0.5f);
            if (s < 0) s = 0;
            if (s > 9) s = 9;
            putchar(ramp[s]);
        }
        putchar('\n');
    }
}

int main(void)
{
    puts("\n===== ۰. صورتحساب حافظه =====\n");
    const uint32_t dims[] = { 64u, 128u, 256u, 512u, 1024u };
    for (int i = 0; i < 5; ++i) {
        const size_t b = FFTA_Fft2Bytes(dims[i], dims[i]);
        printf("  %4u × %-4u → %8zu بایت  (%.1f کیلوبایت)%s\n",
               dims[i], dims[i], b, (double)b / 1024.0,
               (b > 256u * 1024u) ? "  ← بیشتر از RAM اغلب Cortex-M"
                                  : "");
    }

    puts("\n===== ۱. رفت‌وبرگشت و جابه‌جایی DC =====\n");

    /* یک قرص روشن وسط تصویر */
    for (uint32_t y = 0; y < H; ++y)
        for (uint32_t x = 0; x < W; ++x) {
            const double dx = (double)x - 32.0, dy = (double)y - 32.0;
            pix[y * W + x] = (sqrt(dx * dx + dy * dy) < 10.0) ? 1.0f : 0.0f;
        }
    memcpy(clean, pix, sizeof pix);

    FFTA_Fft2LoadRealF32(pix, img, W, H);
    FFTA_Fft2ForwardF32(img, W, H, scratch);

    double sumPix = 0.0;
    for (uint32_t i = 0; i < W * H; ++i) sumPix += (double)clean[i];
    printf("  بین DC = %.1f، جمع پیکسل‌ها = %.1f  (باید یکی باشند)\n",
           (double)img[0].re, sumPix);

    FFTA_Fft2MagnitudeF32(img, W, H, mag);
    printf("  قبل از shift: گوشه %.1f، مرکز %.3f\n",
           (double)mag[0], (double)mag[(H / 2u) * W + (W / 2u)]);
    FFTA_Fft2ShiftRealF32(mag, W, H);
    printf("  بعد از shift : گوشه %.3f، مرکز %.1f  ← جابه‌جا شد\n",
           (double)mag[0], (double)mag[(H / 2u) * W + (W / 2u)]);

    FFTA_Fft2InverseF32(img, W, H, scratch);
    double worst = 0.0;
    for (uint32_t i = 0; i < W * H; ++i) {
        const double d = fabs((double)img[i].re - clean[i]);
        if (d > worst) worst = d;
    }
    printf("  رفت‌وبرگشت: بدترین خطا %.2e  ← نرمال‌سازی ۱/(W·H) "
           "یک‌بار اعمال شد\n", worst);

    puts("\n===== ۲. حذف نویز تناوبی =====\n");

    /* نوارهای مورب: همان چیزی که اسکنر، سنسور معیوب، یا تداخل
     * منبع تغذیه روی تصویر می‌گذارد. */
    for (uint32_t y = 0; y < H; ++y)
        for (uint32_t x = 0; x < W; ++x)
            pix[y * W + x] = clean[y * W + x] +
                0.45f * (float)sin(2.0 * 3.14159265358979 *
                                   (9.0 * (double)x / W +
                                    6.0 * (double)y / H));

    ascii(pix, "تصویر آلوده به نوار:");

    FFTA_Fft2LoadRealF32(pix, img, W, H);
    FFTA_Fft2ForwardF32(img, W, H, scratch);

    /* نوار یک سینوسی خالص است، پس در طیف فقط دو بین مزدوج
     * اشغال می‌کند. پیداکردن و صفرکردنشان کار چند خط است؛ در
     * حوزهٔ مکان همین کار یک فیلتر طراحی‌شدهٔ دشوار می‌خواهد. */
    double peak = 0.0;
    uint32_t px = 0u, py = 0u;
    for (uint32_t y = 0; y < H; ++y)
        for (uint32_t x = 0; x < W; ++x) {
            if (x < 3u && y < 3u) continue;          /* DC را نگه دار */
            if (x > W - 3u && y > H - 3u) continue;
            const double m = hypot((double)img[y * W + x].re,
                                   (double)img[y * W + x].im);
            if (m > peak) { peak = m; px = x; py = y; }
        }
    printf("\n  قوی‌ترین مؤلفهٔ غیر-DC در (fx=%u, fy=%u)، دامنه %.0f\n",
           px, py, peak);
    printf("  فرکانس مکانی: %.3f و %.3f سیکل بر پیکسل\n",
           (double)FFTA_Fft2FrequencyU(px, W, 1.0f),
           (double)FFTA_Fft2FrequencyU(py, H, 1.0f));

    /* هر دو بین مزدوج را صفر کن */
    for (int dy = -1; dy <= 1; ++dy)
        for (int dx = -1; dx <= 1; ++dx) {
            const uint32_t ax = (px + (uint32_t)(dx + (int)W)) % W;
            const uint32_t ay = (py + (uint32_t)(dy + (int)H)) % H;
            const uint32_t bx = (W - ax) % W;
            const uint32_t by = (H - ay) % H;
            img[ay * W + ax].re = 0.0f; img[ay * W + ax].im = 0.0f;
            img[by * W + bx].re = 0.0f; img[by * W + bx].im = 0.0f;
        }

    FFTA_Fft2InverseF32(img, W, H, scratch);
    for (uint32_t i = 0; i < W * H; ++i) pix[i] = img[i].re;
    ascii(pix, "\n  بعد از حذف دو بین:");

    double before = 0.0, after = 0.0;
    for (uint32_t i = 0; i < W * H; ++i) {
        const double d1 = 0.45 * sin(0.0);   /* مرجع: تصویر تمیز */
        (void)d1;
        after += fabs((double)pix[i] - clean[i]);
    }
    for (uint32_t y = 0; y < H; ++y)
        for (uint32_t x = 0; x < W; ++x)
            before += fabs(0.45 * sin(2.0 * 3.14159265358979 *
                                      (9.0 * (double)x / W +
                                       6.0 * (double)y / H)));
    printf("  خطای مطلق کل: %.1f → %.1f  (%.0f٪ کاهش، با صفرکردن "
           "۰٫۴٪ از بین‌ها)\n", before, after,
           100.0 * (1.0 - after / before));

    puts("\n===== ۳. انطباق الگو با کانولوشن سریع =====\n");

    /* کانولوشن با یک دلتای جابه‌جا = انتقال تصویر. ساده‌ترین
     * آزمون درستی که هم‌زمان کاربرد را نشان می‌دهد. */
    FFTA_Fft2LoadRealF32(clean, img, W, H);
    memset(kern, 0, sizeof kern);
    kern[5u * W + 7u].re = 1.0f;

    FFTA_Fft2ForwardF32(img, W, H, scratch);
    FFTA_Fft2ForwardF32(kern, W, H, scratch);
    FFTA_Fft2MultiplyF32(img, kern, W, H);
    FFTA_Fft2InverseF32(img, W, H, scratch);

    worst = 0.0;
    for (uint32_t y = 0; y < H; ++y)
        for (uint32_t x = 0; x < W; ++x) {
            const double want = clean[((y + H - 5u) % H) * W +
                                      ((x + W - 7u) % W)];
            const double d = fabs((double)img[y * W + x].re - want);
            if (d > worst) worst = d;
        }
    printf("  کانولوشن با دلتای (۷،۵): بدترین خطا %.2e\n", worst);
    puts("  تصویر دقیقاً ۷ پیکسل راست و ۵ پیکسل پایین رفت.");
    puts("\n  ⚠ توجه: این کانولوشن «حلقوی» است — لبهٔ راست روی لبهٔ");
    puts("    چپ می‌پیچد. برای کانولوشن خطی باید هر دو را تا اندازهٔ");
    puts("    (تصویر + هسته − ۱) صفرپرکرد. ماژول نمی‌تواند این را");
    puts("    تحمیل کند چون اندازهٔ اصلی را نمی‌بیند؛ پس وظیفهٔ");
    puts("    فراخواننده است.");

    puts("\n===== ۴. پروفیل شعاعی: اندازهٔ ساختار در بافت =====\n");

    /* یک توری با گام مشخص — الگوی سطح ماشین‌کاری‌شده، بافت پارچه،
     * یا پیچ گریتینگ. */
    for (uint32_t y = 0; y < H; ++y)
        for (uint32_t x = 0; x < W; ++x)
            pix[y * W + x] = (float)(
                cos(2.0 * 3.14159265358979 * 8.0 * (double)x / W) +
                0.6 * cos(2.0 * 3.14159265358979 * 8.0 * (double)y / H));

    FFTA_Fft2LoadRealF32(pix, img, W, H);
    FFTA_Fft2ForwardF32(img, W, H, scratch);
    if (FFTA_Fft2RadialProfileF32(img, W, H, radial, 16) == FFTA_OK) {
        float top = 0.0f;
        for (int i = 0; i < 16; ++i) if (radial[i] > top) top = radial[i];
        puts("  باند شعاعی | توان نسبی");
        puts("  -----------+------------------------------");
        for (int i = 0; i < 16; ++i) {
            printf("  %10d | ", i);
            const int bars = (top > 0.0f)
                ? (int)(28.0f * radial[i] / top + 0.5f) : 0;
            for (int b = 0; b < bars; ++b) putchar('#');
            printf(" %.3g\n", (double)radial[i]);
        }
        puts("\n  قلهٔ باند ۲ یعنی ساختاری با دورهٔ ۸ پیکسل وجود دارد.");
        puts("  این همان اندازه‌گیری استاندارد بافت و زبری سطح است:");
        puts("  «چه اندازه‌هایی تکرار می‌شوند؟» بدون توجه به جهت.");
    }

    puts("");
    return 0;
}
