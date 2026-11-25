# R584 — پنج جبهه در یک راند (۲۴ شاهد)

| جبهه | بررسی | چه چیزی قفل شد |
|---|:---:|---|
| **Scope** — `CursorMath` | ۶ | `DeltaSeconds` در دو ترتیب، `DeltaVolts`، درون‌یابی خطی بین دو نمونه (`1.500`)، نمونهٔ دقیق، و **بیرون از رکورد → null** |
| **Waveform editor** — `ArbTableOps` | ۱۱ | `Reverse` و برابری دوبار معکوس، `Rotate` با حفظ مجموعه و اتحاد در `0`/`len`، `NormalizeToPeak` به قلهٔ `2.0`، سکوت بدون `NaN`، طول `Resample`/`ResamplePeriodic`، جدول ثابت پس از resample، `ApplyChannel` اتحاد و وارونگی، `ApplyRange` داخل بازه |
| **Digital output** — `PatternTable`/`SerialPattern` | ۴ | شمارندهٔ `0..3`، شمارندهٔ صفر، walking-one `1 2 4`، فریم UART با بیت start و data |
| **Logic analyzer** — `CompactMaskedPrefix` | ۳ | پوشش کامل با فضای کافی، پوشش فقط run اول با `maxPairs = 1`، رد `null` |

## چه چیزی ادعا نمی‌شود

- جهت چرخش `Rotate` عمداً قفل نشد (فقط مجموعه و اتحاد) — چون قرارداد جهت در سند نیست.
- `Measurement suite`، `Offload` و مسیر `SignalRecipe.Validate` این راند باز نشدند؛ در راند بعد با خواندن امضای دقیقشان.

## انتظار تست جمعی

`6327 + 24 = 6351`.
