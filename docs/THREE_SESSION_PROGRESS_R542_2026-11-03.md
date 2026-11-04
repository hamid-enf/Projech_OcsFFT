<div dir="rtl" align="right">

# پیشرفت سه سشن — R282.542، ۳ نوامبر ۲۰۲۶

## سشن ۲: دو ردیف که شاهدشان از قبل سبز بود

در حالی که build راند R541 در انتظار مالک است، ردیف‌های باز را با **خروجی واقعی Self-Test خودِ مالک** (build `R282.538`، `Passed: 5150 · Failed: 0`) مقابله کردم. دو ردیف، دقیقاً همان چیزی را می‌خواستند که سال‌ها پیش پیاده و pin شده بود و فقط در جدول «باز» مانده بودند:

| ردیف | خواسته | شاهد (خط در `selftest.txt`) |
|---|---|---|
| **SL-26** | قرارداد resample حلقه‌ای در برابر endpoint-inclusive | `arb ops: resample is endpoint-inclusive linear ([0,10] -> [0, 2.5, 5, 7.5, 10])` و `arb ops: periodic resample interpolates the last-to-first seam; fixed fs changes period` |
| **SL-30** | تعریف Smooth/anchor و درز، بدون فرض روش جایگزین | `arb smooth: the centered moving average with partial edges ([0,10,0,10] w3 -> [5, 3.33, 6.67, 5])`، `arb smooth: periodic mode averages across the seam instead of partial edges`، `arb smooth: window 1 is the identity` |

هر دو ردیف **بسته** شدند؛ هیچ کد محصولی در این راند تغییر نکرد. شمار: **۳۴ انجام‌شده / ۹۵ باز / ۳۳ در صف**.

## مرزها

- شاهد این دو، اجرای مالک روی build `R282.538` است، نه اجرای دوبارهٔ ما؛ در این سندباکس کامپایلر C# وجود ندارد.
- بستن ردیف یعنی «خواستهٔ متن ردیف پوشش دارد»، نه «همهٔ حالات ممکن». اگر در کار واقعی نقضی دیدید، همان ردیف دوباره باز می‌شود.

## در انتظار

- اجرای Self-Test نسخهٔ فعلی (شامل ۶ تست R541): انتظار `Passed: 5156 · Failed: 0` و بخش `AM/DSB upper sideband against Nyquist`.

</div>
