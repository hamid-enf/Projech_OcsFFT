# R552 / R553 — best whole-cycle length, grid ratio, and the cycle-count guard

**وضعیت:** در سندباکس کامپایل نشد؛ منتظر تست جمعی مالک. (۱۵ بررسی + ۱ تغییر محصول) — **تأییدشده با تست مالک: `5218/0`**

## R552 — ۱۰ بررسی

`SelfTest/SeamGridAndCycleGuardTests.cs`

### `LoopSeam.BestWholeCycleLength` (۶)

| بررسی | حکم |
|---|---|
| `1000 Hz @10k`, هدف `1000`, بازهٔ `[900..1100]` | `1000` |
| هدف `1050` | `1050` (نزدیک‌ترین مضرب ۱۰) |
| بازهٔ `[901..909]` | `-1` (بدون نزدیک‌ترین اشتباه) |
| `2500 Hz @10k`, هدف `1003` | `1004` (گام ۴) |
| بازهٔ `[2..90]` | `90` |
| `minLength = 1` | `ArgumentOutOfRangeException` |

### `SampleGridRatio` (۵)

ctor سرعت منبع بزرگ‌تر از شبکه، `NaN`، صفر و `maxTicks = 0` را رد می‌کند؛ شبکهٔ یکسان `AvailableTicks(1000) == 1000`؛ و روی شبکهٔ یکسان tickها بدون کسر روی همان نمونه می‌افتند.

## R553 — تغییر محصول (۵ بررسی)

**ایراد واقعی:** `LoopSeam.FoldFrequency` فرکانس `NaN`/منفی را رد می‌کرد، ولی `CycleCount` نه — و `(int)Math.Round(NaN)` بی‌صدا `0` می‌شد. گارد یکسان اضافه شد:

```csharp
NumericGuard.NonNegativeFinite(frequencyHz, "frequencyHz");
```

فراخوان‌های موجود (همه مثبت) دست‌نخورده‌اند: `1 kHz @10k/1000 → 100` و `@48k/1024 → 21` همان‌جا قفل شده‌اند.

## انتظار از تست جمعی

`5203 + 15 = 5218` ✅ (اجرای مالک)، با بخش‌های `Best whole-cycle length (R552)` ۶ خط، `Sample grid ratio properties (R552)` ۴ خط و `Cycle count guards (R553)` ۵ خط.
