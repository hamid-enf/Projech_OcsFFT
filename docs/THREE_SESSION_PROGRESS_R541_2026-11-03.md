<div dir="rtl" align="right">

# پیشرفت سه سشن — R282.541، ۳ نوامبر ۲۰۲۶

## سشن ۲: sideband ای که بی‌صدا склад می‌شد

‏AM و DSB-SC یک sideband در `fc ± fm` می‌گذارند. اگر `fc + fm` به Nyquist برسد یا از آن بگذرد، آن خط در بازسازی DAC **برمی‌گردد داخل باند** (هیچ فیلتر anti-alias در این مدل نیست) و موجی که بیرون می‌آید دیگر موجی نیست که پنل توصیف می‌کند. تا امروز `SignalRecipe.Validate()` فقط `fc < Nyquist` را می‌سنجید و این حالت را **بی‌صدا قبول** می‌کرد.

‏R541 این درِ بی‌صدا را می‌بندد: برای AM/DSB-SC با **یک** تون ساده، اگر `carrier + fm ≥ Nyquist` باشد، recipe با پیام صریح رد می‌شود:

```text
The upper sideband (5500 Hz = carrier + modulator) reaches Nyquist (5000 Hz)
and would alias; lower the carrier or the modulation frequency.
```

قاعده عمداً محدود است: مدولاتور تک‌تون ساده لازم است (بدون نویز، لایه، channel B). دو تون، جدول، نویز یا مدولاتور نامعلوم → **سکوت**، چون fm معلوم نیست و حدس زدن ممنوع. مرز دقیقاً Nyquist است (`>=`): خودِ لبه هم склад می‌شود.

## شاهد: داخل Self-Test، نه پروب جدا

به درخواست مالک، آزمون این راند در **Core Self-Test** نوشته شد تا با همان دکمهٔ همیشگی اجرا شود، نه با دستورهای جدا. فایل تازه `SelfTest/AmSidebandNyquistTests.cs` و ثبت آن در `SelfTest.cs`:

```text
— AM/DSB upper sideband against Nyquist
  [PASS] R541: an AM sideband below Nyquist is accepted
  [PASS] R541: carrier 4500 + fm 1000 is refused by name
  [PASS] R541: a sideband exactly at Nyquist is already an alias
  [PASS] R541: the DSB-SC pair carries the same refusal
  [PASS] R541: a two-tone modulator has no known fm, so the rule stays silent
  [PASS] R541: the beyond-Nyquist sideband folds onto 4500 Hz
```

آزمون آخر با نمونه‌های واقعی تولیدشده (`ModulatedSignal.Am` با مدولاتور ۲۵۰۰ Hz، `fc=3000`, `fs=10000`, `A=2`, `d=0.5`) و پروجکشن تک‌بین سنجیده می‌شود: حامل `2.000`، sideband پایین `0.500`، **تصویر склад‌شده `0.500` در ۴۵۰۰ Hz**، و ۵۵۰۰ Hz تمیز. جزئیات عددی در ستون detail همان تست دیده می‌شود.

> **وضعیت صادقانه:** این راند در سندباکس عامل **کامپایل نشد** (بدون csc). تنها بررسی‌های متنی اجرا شد: **BOM ۵۱۶/۰** و **توازن آکولاد پاک**. ادعای سبزی تا اجرای Self-Test توسط مالک وجود ندارد.

## اگر Self-Test خطا داد

- **خطای کامپایل:** همان خط و فایل را بفرستید؛ در همان راند اصلاح می‌شود.
- **شکست تست `refused by name`:** یعنی قاعده اعمال نشده؛ `TrySidebandUpperHz` یا شرط `>= nyquist` را بررسی می‌کنیم.
- **شکست تست ۴۵۰۰ Hz:** یعنی فیزیک склад با فرض ما نمی‌خواند؛ عددهای detail را می‌بینیم و آستانه/فرمول را تصحیح می‌کنیم.
- **ظاهر شدن پیام `fix the definition (...)` روی یک recipe مشروع:** آن recipe را بفرستید تا دامنهٔ قاعده را دقیق‌تر کنیم.

## ریسک آگاهانه

این قاعده آخرین مرحلهٔ اعتبارسنجی پیش از تولید است؛ هر recipe ای که تا امروز با fm بالا ساخته می‌شد و **بی‌صدا alias** می‌کرد، اکنون پیام می‌گیرد. اگر جایی از برنامه یا تست‌ها به چنین ترکیبی تکیه کرده باشد، در battery ظاهر می‌شود و باید یا fm پایین بیاید یا آن مورد جدا بررسی شود.

## شمار ردیف‌ها

شمار همان **۳۲ انجام‌شده / ۹۷ باز / ۳۳ در صف** است. این یافته ردیف تازه‌ای است (`SL-32`) ولی تا **تأیید build** بسته اعلام نمی‌شود؛ آن‌وقت `۳۳/۹۶/۳۳` خواهد شد.

</div>
