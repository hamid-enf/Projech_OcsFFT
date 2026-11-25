# R559–R563 — پنج باتری، ۱۰۲ بررسی

**وضعیت:** در سندباکس کامپایل نشد؛ منتظر تست جمعی مالک.

| فایل | بررسی | موضوع |
|---|---|---|
| `MathOpBatteryTests.cs` | ۱۷ | هر شش عملگر `ComputeMath`، اتحادها، پایداری علامت، رد tail و null |
| `SweepBatteryTests.cs` | ۱۹ | مبدأ فاز، برابری chunk با یک فراخوانی، `Reset`، دورهٔ ۱۰ نمونه‌ای، glide، sweep نمایی، شمارش نمونه |
| `SeamGridBatteryTests.cs` | ۲۲ | `SeamRatio` روی ramp/step/ثابت/بریده، `FoldFrequency` و `CycleCount` روی لبه‌ها، `BestWholeCycleLength`، گاردهای `SampleGridRatio` |
| `NoiseFilterBatteryTests.cs` | ۲۱ | seed و chunk و `Reset` روی ۲۰k نمونه، RMS سفید/سینوسی، passthrough دقیق، نرمال‌سازی، پهنای قطع، چهار رد ورودی |
| `FormatRackBatteryTests.cs` | ۲۳ | `Format.Bytes/Rate/Points` روی مرزها، `RateCounter`، `OutputRack` با ماسک کامل ۱۶ خط و شمارش واژه |

## نکات ریاضی که عمداً سنجیده شد

- sweep با `f0 = f1` در `fs = 10 kHz` دقیقاً هر ۱۰ نمونه تکرار می‌شود (`x[i] == x[i+10]`);
- chunk ‎۸۰ + ۱۲۰ بیت‌به‌بیت برابر ۲۰۰ نمونه است؛
- `FoldFrequency(9996, 10k, 1000)` مقدار **`10000 Hz`** را برمی‌گرداند (گرد روی شبکه، بدون wrap) — تست اولیه‌ام این را اشتباه فرض کرده بود و قبل از کامیت اصلاح شد؛
- `Points(2500000)` باید `2500 k` بدهد چون `2.5` میلیون عدد صحیح نیست؛
- `OutputRack` با همهٔ ۱۶ خط latch، ماسک کامل `0xFFFF` را می‌دهد.

## انتظار تست جمعی

`5244 + 102 = 5346` و پنج بخش تازه با شمارش ۱۷ / ۱۹ / ۲۲ / ۲۱ / ۲۳.

## مرزها

همه اعداد نرم‌افزاری‌اند. برد، پین، DAC، ریل و نویز آنالوگ در هیچ‌کدام سنجیده نشده‌اند. حالت PWM در `OutputRack` هنوز تست نشده چون معنای `OutputLineMode` بدون سند قطعی نیست.
