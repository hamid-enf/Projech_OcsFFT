# مهاجرت سراسری به معماری Planar/SIMD (۱ S/s تا چند GS/s)

نویسنده: عامل — ۲۰۲۶-۱۱-۲۷ · مرجع: `Report2.txt` (R21/R23)، `docs/PLANAR_ACQUISITION_READINESS.md`، `docs/FRAME_V2_CONTRACT.md`، `docs/ACQUISITION_HANDOFF_FA.md`

این سند نقشۀ سراسری است. هیچ‌کدام از فازهایش build/run نشده؛ مرجع نهایی bench ویندوز است (CI از کار افتاده است و ادعای سبزی مطرح نیست). هر فاز پشت یک kill-switch و پشت گیت bench است.

---

## ۱) پاسخ به «گلوگاه اصلی ما آن معماری است؟»

نه به‌تنهایی. به ترتیب اثر، قبل از سقف نهایی چند لایه گلوگاه فعال است:

| # | گلوگاه | شواهد | قرارداد رفع |
|---|--------|-------|-------------|
| G-a | کد per-sample قدیمی در drain (~۰٫۳ µs/متر نمونه؛ سقف ~۱٫۳–۲ MS/s/کانال) | F1/F2 گزارش R21؛ لاگ ۱٫۵ و ۳ MS/s | مسیر Planar + measurement روی pyramid (فازهای M2–M4) |
| G-b | قفل‌تک‌کاناله/lockstep که فقط یک کانال را می‌اندازد | F3 (فرضیهٔ قابل‌آزمایش؛ `lock` رشد می‌کند، `wlock ≤ 4.1k`) | skip هم‌شمار بین کانال‌ها به‌جای drop تک‌کاناله (M3) |
| G-c | برد: `dma_overrun≈۱۹٫۵٪` در ۳ MS/s (ad96b03)، بافر ~۱٬۰۴۸٬۵۷۶ نمونه | `docs/ADC_3MS_REPORT_2026-11-26_FOLLOWUP.md`؛ خط قرمز MDMA Channel0 | فقط با گردش mapping MDMA پس از تأیید مالکیت — هنوز اجرا نشده |
| G-d | میزبان/شبکه: `ReceivedDiscardedPackets` +۲۶۵ (همون trigger dseq skip)؛ GbE سقف ~۱۱۰ MB/s | لاگ R23؛ «همبستگی، نه اثبات علت» | تنظیم NIC/A-B روی bench (P0 R23)؛ سپس رَک PCIe/10GbE |
| G-e | مسیر reader در rates بالا: eviction/افتگی snapshot در ≥۳۰۰ MS/s سنتتیک | `docs/PLANAR_ACQUISITION_READINESS.md` جدول ~۲۶۳–۲۸۵ | fold هماهنگ‌شده + bounded retries + عمر reader کوتاه (M5) |
| G-f | SciChart در Startup (~۱٫۹ s freeze) | لاگ R23 | حذف/lazy یا native renderer (M6) |
| G-g | محاسبات per-sample (measurements/math/FFT روی هر نمونه) | F2 | منتقل به pyramid/O(blocks) + SIMD (M4) |

نتیجه: «تنها گلوگاه پورت ترانسیور» هدفِ **نهایی** است، نه واقعیتِ امروز. تا وقتی G-a..G-d بسته نشوند، هیچ سرعتی روی wire خودش را نمی‌رساند.

سقف واقع‌بینانه:
- با معماری فعلی (drain قدیمی): ~۱٫۳–۲ MS/s/کانال.
- Planar + SIMD روی این PC (سنتتیک، sandbox): ~۱۰۰–۲۰۰ MS/s/کانال×۲ عبور کردند؛ ۳۰۰ MS/s به بالا **unverified** و ۱ GS/s درخواستی ~۴۲۶ MS/s مشاهده شد؛ هیچ‌کدام گواهی ۱ ساعت نیست.
- ۸ GS/s یعنی ~۸ GB/s (Int8): حتی PCIe Gen4 x4 (~۷٫۹ GB/s) در لبه است؛ این نرخ‌ منطقی نیست مگر با trigger/decimation روی FPGA (مثل Interscope/Agilent) و انتقال فقط min/max + قطعهٔ دور trigger — همان بهینه‌سازی #۱۱ گزارش R21. این خارج از دامنهٔ نرم‌افزار host-only است.

---

## ۲) آنچه از R21/R23 تا امروز واقعاً پیاده شده

- .NET 10 (D1)؛ `TieredPGO=false` + `QuickJitForLoops=false` (ناقص N1؛ ReadyToRun/ServerGC نیست).
- مسیر Planar کامل: store خام Int8/16/Float64، `SimdEnvelopePyramid` (Runtime.Intrinsics)، `GapLedger`، `PlanarLiveSession` (پیش‌فرض در Window، «R-8G-1»)، `PlanarDisplayFrameBuilder` (رندر مستقیم پشت `OCSFFT_PLANAR_DIRECT=1`)، `PlanarWindowMeasurements`، `EarlyRecordAttachment`، ریکوردر خام ENFDEEP2 با گرید estimated/unknown، `SyntheticCounterDevice`، `DrainStageProfiler`، Probe/Soak ابزارها، کرنل نیتیو اسکالر C (وصل‌نشده)، FrameV2 در firmware (Experimental؛ NOT negotiated).
- Packed RAW firmware یک **sample index 8بایتی** (flag 0x0020) دارد — ولی فقط همان مسیر؛ سایر حالت‌ها هنوز timestamp ۱ MHz دارند.
- **هیچ gate عددی عبور نکرده است**: نه G1، نه G2، نه G3، نه I1–I5، نه ۱۰ دقیقهٔ بدون افت.
- مسیر live هنوز «planar پیش‌غذا → کپی → حلقه‌های legacy» است؛ legacy حذف نشده. XY/phase برای ایندکس نامعلوم refuse می‌کنند. SciChart هنوز بالا می‌آید.

---

## ۳) نقشۀ مهاجرت سراسری (هر فاز: kill-switch + گیت)

| فاز | محدوده (فایل‌ها/نواحی) | چه تغییر می‌کند | kill-switch | گیت bench |
|-----|----------------------|---------------|-------------|-----------|
| M1 | اندازه‌گیری پایه | فقط اجرا: `PlanarAcquisitionProbe`، `MeasurementBenchmark`، `EnvelopePyramidProbe`، `OCSFFT_DRAIN_PROFILE=1` (یک ران ۳ MS/s) | — | اعداد ثبت شوند؛ بدون تغییر رفتار |
| M2 | ingest (`OscilloscopeWindow` drain) | حذف per-sample از مسیر drain؛ measurement فوری از drain خارج می‌شود | `OCSFFT_DRAIN_SLIM=1` | G1: ۲ch×۲MS/s×۵دقیقه: pull ≥ ورودی، display_ring_overflow=۰ یا skip هم‌شمار، `lock ≤ ۱ slice` |
| M3 | همگام‌سازی کانال‌ها | سیاست skip هم‌شمار بین کانال‌ها به‌جای drop تک‌کاناله + ledger مربوطه | همراه M2 | همان G1 + نمایش «skip هم‌شمار» در لاگ |
| M4 | measurements/math/FFT | `RunningMeasurements` سریع برای مسیر زنده جایگزین **نمی‌شود**؛ یک «FastMetrics» روی L0/L1 pyramid نوشته می‌شود (min/max/sum/sumsq/rms/zero-cross از بلاک)؛ math روی slice آماده | `OCSFFT_FAST_METRICS=1` | bit-exact با fold خام در fuzz؛ بنچ ≥۸ GB/s/هسته؛ measurement داخل حلقهٔ زنده؛ drawSpread=۰ در overload |
| M5 | reader/رندر | Direct render پیش‌فرض برای rolling از pyramid O(pixel)؛ حالت triggered/Legacy همچنان fallback | `OCSFFT_PLANAR_DIRECT=0` = بازگشت | ۱ ساعت بدون افزایش heap؛ gen2=۰ در steady-state؛ تأخیر نمایش ≤۲۰۰ms |
| M6 | recorder/ledger/UI | Deep record خام int8/16 + GapLedger سراسری L1–L7 (یک عدد equality برای کل مسیر)؛ close-verdict در UI نشان دهد (نه فقط لاگ) | — | ۲ch×۲MS/s×۱۰ دقیقه: ledger تخمینی «کامل یا صریح» |
| M7 | transport/firmware | رفع NIC میزبان (P0 R23) → تنظیم NIC، A/B سه آزمایش؛ سپس تصمیم TCP/UDP فقط با frameV2/ledger؛ سپس red-line MDMA؛ سپس GbE→2.5/10/PCIe | — | صفر ReceivedDiscarded delta یا صریح؛ ≥۳ MS/s بدون overrun |
| M8 | پاک‌سازی legacy | حذف double/epoch-per-hole/copyهای planar→legacy؛ مسیر Planar پیش‌فرض قطعی | — | G2 (100MS/s×2) سپس G3 (1GS/s×2 سنتتیک) |
| M9 | فراتر | ۱۰ GS/s: segmented/trigger روی FPGA؛ انتقال min/max + قطعهٔ trigger؛ افزونگی conveyor | — | سخت‌افزار |

ترتیب قرینه نیست: **M0 (این سند) → M1 → M2+M3 → M4 → M5 → M6 → M7 → M8 → M9**.

---

## ۴) SIMD/عملکرد — قوانین سرتاسری (برای تمام فازها)

- فقط Int8/Int16 در مسیر ingest؛ تبدیل به double فقط در پنجرهٔ دیده‌شده (display/measurement فعلی).
- بلاک‌های ۵۱۲/۱۰۲۴ بیتی AVX2؛ `System.Runtime.Intrinsics`؛ بدون NuGet (BenchmarkDotNet ممنوع)؛ اعداد با Stopwatch داخلی گزارش شوند.
- هم‌ترازی ۶۴ B؛ صفحهٔ ۶۵٬۵۳۶نمونه‌ای؛ segment تا ~۲ MB؛ یک نویسندهٔ ingest، N خواننده با cursor؛ cursorها با padding ۶۴ B.
- صفر allocation در steady-state؛ ServerGC + `SustainedLowLatency` در مسیر اندازه‌گیری (فقط بعد از M5)؛ gen2=۰ مانیتور شود.
- `G` از نوع int64؛ نرخ num/den؛ هر محاسبهٔ زمان از نو (`t = G·den/num`)، هرگز انباشت double.
- هیچ تغییری بدون اجرای bench توسط bench این ماشین انجام نمی‌شود؛ CI سبز ادعا نمی‌شود.

## ۵) خط قرمزها

- هرگز `ENF_ADC_STAGE_USE_MDMA`/mapping Channel0 را بدون تأیید صاحب پروژه فعال نکن.
- طلایی‌ها (goldens) دستی ویرایش نمی‌شوند؛ P3-03 TIM6 دست‌نخورده.
- هیچ پرچمی بدون kill-switch و بدون مسیر بازگشت فعال نمی‌شود.
- هیچ عددی «عبور کرد» ادعا نمی‌شود تا وقتی در bench این ماشین تکرار نشده باشد.

## ۶) اجرای M1 توسط کاربر (بدون تغییر کد)

```powershell
# در ریشهٔ repo روی ویندوز:
dotnet run --project tools/PlanarAcquisitionProbe -c Release -- 5
dotnet run --project tools/MeasurementBenchmark -c Release
dotnet run --project tools/EnvelopePyramidProbe -c Release
# یک ران ۳ MS/s با پروفایل drain:
$env:OCSFFT_DRAIN_PROFILE="1"; dotnet run --project OcsFFT_Solution/src/OcsFFT.App -c Release
```

خروجی‌ها را همین‌جا بچسبان تا جدول گیت پر شود و M2 شروع شود.
