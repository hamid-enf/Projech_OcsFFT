# R557 — the rate counter and the digital output rack

**وضعیت (R558):** مالک اجرا کرد — `Passed: 5244 · Failed: 0`، بخش در خط ۴۹۴ و جمع در خط ۵۶۶۴. ۹ بررسی سبز.

`SelfTest/RateCounterAndOutputRackTests.cs`

| بررسی | حکم |
|---|---|
| `RateCounter.Add(100)`, `Add(250)` | `Total == 350` |
| `RatePerSecond()` | متناهی و `≥ 0` |
| `Reset()` | `Total == 0` و نرخ `0.0` |
| `Add(0)` | `Total` بدون تغییر |
| `OutputRack.DefaultConfigs()` | طول > ۰ و هیچ ورودی `null` نیست |
| rack تازه | ۸ واژه، همه `0`، `WordsEmitted == 8`، `SampleRateHz == 10000` |
| latch روی خط ۰ و ۲ | هر واژه دقیقاً `0b101` |
| `Reset()` | `WordsEmitted == 0` |
| `GenerateWords(-1)` / `(0)` | رد / آرایهٔ خالی |

## مرزها

واژه‌های باس در نرم‌افزار ساخته شده‌اند؛ پین، برد، بار و ریل سنجیده نشده‌اند. حالت PWM عمداً تست نشده چون معنای `OutputLineMode` بدون سند تعیین‌کننده نیست.

## انتظار تست جمعی

`5235 + 9 = 5244`.
