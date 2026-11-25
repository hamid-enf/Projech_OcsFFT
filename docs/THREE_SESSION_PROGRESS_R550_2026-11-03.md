# R550 — the amplitude glide and the filter's own refusals

**وضعیت:** در سندباکس کامپایل نشد؛ منتظر تست جمعی مالک. (۹ بررسی)

`SelfTest/AmplitudeGlideAndFilterGuardTests.cs`

## Amplitudе glide (R220)

| بررسی | حکم |
|---|---|
| `amplitudeEnd = NaN` | سطح در `t = 0, T/2, T` ثابت `2.000` |
| glide خطی در ولت | `t=0 → 1`, `T/2 → 2`, `T → 3` و **بدون wrap** روی `T` |
| دوسویه | قله در `T/2` (`3.000`)، بازگشت به `1.000` روی `T` |
| بیرون از دوره | مقدار داخل `[1, 3]` می‌ماند |
| `amplitudeEnd` منفی | از صفر می‌گذرد و به `-2.000` می‌رسد |

## گاردهای `FilteredSource`

| بررسی | حکم |
|---|---|
| `inner = null` | `ArgumentNullException` |
| `cutoff` = `NaN` / `0` / `-500` | `ArgumentOutOfRangeException` |
| `cutoff` بالای Nyquist | `IsPassthrough` |
| `cutoff = 1e-6 Hz` | خروجی متناهی و کوچک (بدون NaN/انفجار) |

## انتظار از تست جمعی

مجموع این سشن: `R547` ۸ + `R548` ۱۱ + `R549` ۷ + `R550` ۹ = **۳۵ بررسی** → `5168 + 35 = 5203`.

## مرزها

اعداد نرم‌افزاری‌اند. ریل DAC، بار و برد اندازه‌گیری نشده‌اند.
