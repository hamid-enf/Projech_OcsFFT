# R583 — اصلاح دو شاهد DeepMeasure + نقشهٔ هفت‌جریان

## شکست‌ها (ادعای غلط شاهد، نه محصول)

| شاهد | ادعا | واقعیت | اصلاح |
|---|---|---|---|
| `R582` شمارش سیکل | `10` | `999` (شمارش، آخرین سیکل ناتمام را کنار می‌گذارد و از مرز اول شروع می‌کند) | `|count − 10| ≤ 1` |
| `R582` دو برابر | `2 × count` | `1999` (نه `1998`) | «اختلاف دقیقاً `1000` سیکل» |

قاعدهٔ ثبت‌شده: برای شمارش‌های مرزمحور، **اختلاف** را قفل کن نه مضرب را.

## نقشهٔ هفت‌جریان (درخواست مالک)

از این پس هر راند هم‌زمان روی این هفت جبهه شاهد می‌نویسد:

| جبهه | اولین نقطهٔ کد هدف |
|---|---|
| Scope | `ScopeChannel` / `CursorMath` (خوانش نشانگرها) |
| Signal Lab | `SignalRecipe.Validate` و مسیر acqusition |
| Waveform editor | `ArbTableOps` (عملیات جدول) |
| Measurement suite | `MeasurementMath` / `MeasurementSuite` |
| Digital output | `PatternOut` / `OutputRack` (گسترش) |
| Logic analyzer | `LogicBlock.CompactMaskedPrefix` (ادامهٔ بلاک) |
| Offload | `CaptureToRecipe` (مسیر انتقال) |

هر جبهه با اعداد از قرارداد، و هر جا شمارش مرزمحور است، با اختلاف.
