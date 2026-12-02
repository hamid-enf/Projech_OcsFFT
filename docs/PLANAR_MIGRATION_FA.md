# مهاجرت سراسری به معماری Planar/SIMD (۱ S/s تا چند GS/s)

> **تصحیح وضعیت جاری:** متن و درصدهای مراحل زیر تاریخی‌اند، نه گواه اتمام مهاجرت.
> پردازش مستقیم فقط در شرایط خاص فعال است؛ `ProcessAcquiredChunk`، trigger و اجزای سازگاری هنوز فعال‌اند.
> معیار «هیچ فراخوانی `ProcessAcquiredChunk` در همهٔ حالت‌ها» هنوز برقرار نیست. برای شواهد و مرزها
> [حسابرسی معماری جاری](PLANAR_ARCHITECTURE_AUDIT_FA.md) را ببینید. هیچ نرخ GS/s با سخت‌افزار تأیید نشده است.
>
> **قرارداد فعلی FastMetrics، جایگزین ادعاهای تاریخی این سند:** هنگام ایجاد session planar برای rolling غیر-trigger با خانوادهٔ wire از نوع RAW، feed ساخته می‌شود؛ محدودیت Sample/Decim=1 و کلید `OCSFFT_FAST_METRICS=0` در کد فعلی این گیت وجود ندارند. `SetProcessing` حالت acquisition و decimation را به feed می‌دهد. پنجره‌های پردازش‌شده فراتر از cap با علت مشخص unavailable هستند، نه fallback خام؛ HighRes/Average تا ۱۹۶۶۰۸ و سایر حالت‌های نیازمند پردازش تا ۶۵۵۳۶ نمونهٔ خام. پنجرهٔ دارای gap برای مصرف‌کنندهٔ App unavailable است؛ timing حالت Envelope نیز نامشخص است. این قرارداد، برابری همهٔ مسیرهای legacy، سلامت شبکه یا تأیید سخت‌افزار را اثبات نمی‌کند.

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
| M4 | measurements/math/FFT | FastMetrics روی هرم و feed پس‌زمینه؛ گیت فعلی rolling غیر-trigger با planar و wire خانوادهٔ RAW، با ارسال تنظیمات mode/decimation به feed | گیت و محدودیت‌های اندازه و گسست: تصحیح ابتدای سند؛ opt-out قدیمی در کد فعلی وجود ندارد | مسیرها و محدودیت‌ها نیازمند آزمون Windows/WPF و برد؛ درصد اتمام معتبر نیست |
| M5 | reader/رندر | Direct render پیش‌فرض برای rolling از pyramid O(pixel)؛ حالت triggered/Legacy همچنان fallback | `OCSFFT_PLANAR_DIRECT=0` = بازگشت | ۱ ساعت بدون افزایش heap؛ gen2=۰ در steady-state؛ تأخیر نمایش ≤۲۰۰ms |
| M6 | recorder/ledger/UI | Deep record خام int8/16 + GapLedger سراسری L1–L7 (یک عدد equality برای کل مسیر)؛ close-verdict در UI نشان دهد (نه فقط لاگ) | — | ۲ch×۲MS/s×۱۰ دقیقه: ledger تخمینی «کامل یا صریح» |
| M7 | transport/firmware | رفع NIC میزبان (P0 R23) → تنظیم NIC، A/B سه آزمایش؛ سپس تصمیم TCP/UDP فقط با frameV2/ledger؛ سپس red-line MDMA؛ سپس GbE→2.5/10/PCIe | — | صفر ReceivedDiscarded delta یا صریح؛ ≥۳ MS/s بدون overrun |
| M8 | پاک‌سازی legacy | حذف double/epoch-per-hole/copyهای planar→legacy؛ مسیر Planar پیش‌فرض قطعی | — | G2 (100MS/s×2) سپس G3 (1GS/s×2 سنتتیک) |
| M9 | فراتر | ۱۰ GS/s: segmented/trigger روی FPGA؛ انتقال min/max + قطعهٔ trigger؛ افزونگی conveyor | — | سخت‌افزار |

ترتیب اجرا (به‌روزرسانی با اعداد report.txt): **M0 (این سند) → M1 (انجام شد) → M4 (FastMetrics روی pyramid؛ اولویت اول) → M2+M3 (slim drain + skip هم‌شمار) → M5 → M6 → M7 → M8 → M9**.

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

## ۶) نتایج M1 — اجراشده ۲۰۲۶-۱۱-۲۷ (bench ویندوز، .NET 10.0.12، AVX2=True)

- Build: موفق در ۶۴٫۲s (App+Core+…؛ `net10.0` / `net10.0-windows` x64).
- **Core self-test: Passed 8290 — Failed 0** (بعد از pull کامیت `5cf7173`).
- `PlanarAcquisitionProbe` (store-only؛ ۵s/case؛ AVX2):

| حالت | MS/s/کانال | aggregate خام |
|------|-----------:|--------------:|
| Int8 ×1 | 403.5 | 0.40 GB/s |
| Int8 ×2 | 206.8 | 0.41 GB/s |
| Int16 ×1 | 406.3 | 0.81 GB/s |
| Int16 ×2 | 202.7 | 0.81 GB/s |
| Int16 ×4 | 102.8 | 0.82 GB/s |
| Float64 ×1 | 185.9 | 1.49 GB/s |
| Float64 ×2 | 93.1 | 1.49 GB/s |

  یعنی کپی+pyramid مسیر فعلی روی این PC ~۰٫۴–۱٫۵ GB/s است؛ نه G3 (هنوز)، نه تضمین ≥۸ GB/s/هسته برای fold (بنچ خالص pyramid اجرای جدا می‌خواهد). نکتهٔ مقیاس‌پذیری: ۱ch→۴۰۳ MS/s ولی ۲ch→۲۰۷ MS/s/ch — sublinear (قفل store/حافظه)؛ باید در M2/M4 بررسی شود.
- `MeasurementBenchmark` (مسیر per-sample قدیمی): window=0 → 66.9 MS/s؛ 4k → 16.8؛ 200k → 40.9؛ 5M → 40.2. نتیجه: مسیر زندهٔ measurement حتی ۱۰۰ MS/s را با یک هسته نگه نمی‌دارد → **اولویت M4 بیشتر از M5 شد**.
- `EnvelopePyramidProbe`: ORACLE **PASSED** (ranges=11000، buckets=241872)؛ `--exhaustive` و `--benchmark` اجرا نشدند.
- `OCSFFT_DRAIN_PROFILE=1`: خروجی تولید نشد — acquisition زنده‌ای روی wire نبود؛ drainی رخ نداد. (اختیاری؛ بدون برد، اعداد آن را نداریم.)

خروجی‌ها را همین‌جا ثبت کردم؛ هر M2 پیشرفت بعدی به دست تو و اعداد bench وابسته است.

## ۷) اعداد لایو از `report.txt` / `Report3.txt` (ران 3 MS/s، اجرا روی build=R282.682)

> این ران قبل از کامیت `5cf7173` بود ولی مسیر acquisition در آن تغییر نکرده؛ اعداد معتبرند.

**سهم دیوارزمانی drain (print نهایی STOP، هر کانال، نمونه‌برداری هر ۱۶امین chunk):**

| مؤلفه | CH1 ms | CH2 ms | سهم تقریبی |
|---|---:|---:|---:|
| **measurements** (و `measurement_lock_held≈639/652 ms`) | **643.0** | **656.0** | **≈۸۴٪** |
| transform | 42.4 | 42.5 | ~۶٪ |
| frontend | 73.7 | 76.8 | ~۱۰٪ |
| deep_and_tick | 35.6 | 34.5 | ~۵٪ |
| mirror | 9.1 | 15.6 | ~۲٪ |
| acquire_and_taps + setup | ~3.3 | ~5.4 | ~۱٪ |

> در سه print قبلی همان ران هم همین الگو بود: 753/753 ms، 448/446 ms، 808/788 ms (lock_held ≈ همان). تشخیص کمیِ G-g تأیید شد: **measurements per-sample تنها گلوگاه نرم‌افزاری این ران است.**

**سلامت برد در همین ران (STOP finals):** produced=sent=**151,072,735**، dropped=0، **dma_overrun=0**، ADC OVR/DMA ErrorCode=0/0؛ `adc_stage_high_water=516`؛ `MDMA_MODE=1`.
**UDP:** qdrop=0، rxerr=0، 372,250 datagrams dispatched ~ mean16µs/max2719µs.
**Planar:** frames=371,743؛ samples(all ch)=302,145,470؛ rejected=0؛ missing/ch=0؛ index-estimated=**False**.
**StreamPump:** moved 302,131,000؛ 132,920 undrained؛ **0 overflow-dropped**؛ display_ring_overflow (ovf) **همیشه ۰**.
**ناسازگاری ثبت‌نشده:** در t=42s یک burst با «19 dseq position(s) skipped» رخ داد (`wire=19g` در censusهای بعدی) ولی STOP finals عدد ۰ dseq-gap گزارش می‌کند؛ دو شمارندهٔ متفاوت (burst warning در حین اجرا در برابر finals) — باید هنگام ترسیم ledger سراسری یکسان شوند.
**mem:** 326/182 MB؛ gen0≈26/s؛ gen2=0/s — GC پایدار در steady-state.
**UI:** چند freeze دیده شد (بزرگ‌ترین «7561 ms»)؛ SciChart هنوز در شروع بالا می‌آید (~۱٫۸s).

**نتیجهٔ تصمیم:** ترتیب فازها باید عوض شود — **M4 (FastMetrics روی pyramid / انتقال measurement از drain) اول از M2 می‌آید**، چون اعداد، Measurement را به‌وضوح گلوگاه نشان می‌دهند. M2/M3 (slim drain) همچنان لازم است ولی بعد از M4 اثر ۸۰–۸۵٪ی دارند نه اول.

## ۸) M4-step1 — پیاده‌سازی شد (منتظر اجرا روی bench)

- `OcsFFT_Solution/src/OcsFFT.Core/Acquisition/FastWindowMetrics.cs` (جدید): `FastWindowMetrics` — Min/Max/Vpp/Mean/Rms/Variance از `PyramidAggregate` (O(blocks)، بدون حلقه per-sample؛ sums دقیق int64) + `CountZeroCrossingsInt8/Int16` (اسکالر روی پنجرهٔ دیده‌شده فقط، نه drain). هیچ چیز به مسیر زنده وصل نشده؛ فراخوان اختیاری است.
- `tools/FastMetricsBench/` (جدید): fuzz ضدقانونی FastWindowMetrics در برابر `RunningMeasurements` (Int8/Int16) + توان عملیات pyramid (MS/s، GB/s) + هزینهٔ `QueryAlignedL0Span` برای پنجرهٔ ۱۰k + ns/sample شمارش zero-cross. **هنوز روی bench اجرا نشده**؛ بدون این اعداد هیچ ادعایی دربارهٔ ≥8 GB/s/هسته نیست.
- گام بعد (M4-step2، با اجرا/تأیید bench): وصل‌کردن FastMetrics پشت پرچم `OCSFFT_FAST_METRICS=1` در مسیر drain (جایگزینی `_measurements[ch].Add(chunk)` برای vpp/mean/rms/min/max؛ frequency همچنان opt-in)، سپس اندازه‌گیری wall-time جدید drain روی برد.

**نتایج bench ۲۰۲۶-۱۱-۲۷ (ویندوز، .NET 10.0.12، AVX2/SSE41):**
- Build: موفق (۶۸٫۳s).
- `FastMetricsBench`:
  - **FUZZ PASS** Int8 و Int16 (min/max/vpp/mean/rms pyramid ≡ legacy، vpp=210 هر دو).
  - `Ingest [Int8]`: 357.0 MS/s؛ 0.36 GB/s. `Ingest [Int16]`: 380.6 MS/s؛ 0.76 GB/s.
  - `QueryAlignedL0Span(10k window)`: **0.47 µs** در هر فراخوانی ×10000 — هزینهٔ متریک پنجره‌ای عملاً صفر است.
  - ZeroCross sweep: 1.05 ns/sample.
- **یافتهٔ صادقانهٔ D2:** سرعت ingest مدیریت‌شده (~۰٫۳۶–۰٫۷۶ GB/s) به هدف ≥۸ GB/s/هسته نزدیک نیست؛ حتی ۱ GS/s روی این PC با این مسیر مدیریت‌شده عملی نیست. نتیجه: برای نرخ‌های >۲۰۰–۴۰۰ MS/s لازم است (الف) اثربخشی مسیر موازی pyramid (≥۴ هسته؛ bench آن را بررسی کند) یا (ب) سیم‌کشی kernel نیتیو (fallback تصمیم D2) یا (ج) پذیرش G2 (۱۰۰ MS/s×۲) به‌عنوان گیت عملی این دستگاه — نه G3.
- پیاده‌سازی brickهای M4 تأیید شد (متریک از pyramid ≡ legacy؛ query تقریباً رایگان)؛ گلوگاه Measurement از drain حذف‌شدنی است.

## ۹) M4-step2 — روی bench تأیید شد (لاگ `ocsfft-2026-11-28.log`، build=R282.682)

ران زندهٔ ۲کانالهٔ 3 MS/s با `OCSFFT_FAST_METRICS=1`:

| معیار | قبل (بدون پرچم) | با FAST_METRICS=1 |
|---|---:|---:|
| `measurements_ms` (هر کانال) | ~650 ( lock_held ~650) | **0.06–0.07** |
| `duty` (چرخه کار drain) | 0.48–0.57 | **0.09–0.10** |
| `tp=` | 0.7/7.0/… | 0.1–0.3/1.3–1.4/… |
| drain در نرخ کامل؟ | بله (با هزینهٔ زیاد) | **بله — pull=3.00M/3.00MS/s با ovf=0، wire=0g** |
| پنل‌های اندازه‌گیری | فعال | فریز (طراحی‌شده) |
| mem / gen2 | 326MB / 0 | ~430MB در t=22s / 0 |
| `lock=` | 0 | 9.9 kS (ناهم‌زمانی دو کانال — بررسی شود) |

یافته/باگ جانبی: در worker exit، `_runPlanarShadow` توسط teardown زودتر `null` می‌شود (`_runPlanarShadow = null` در StopRunDevice) → خط «no planar session». فیکس: session در ورود worker capture شد (`drainPlanar`). یافتهٔ سوم: GC پایدار (gen0≈24/s, gen2=0).

صادقانه: این ران قبل از فیکس capture بود (FastMetrics اعداد را نشان نداد)؛ build=R282.682. بعد از pull تازه، اعداد pyramid-روی-دادهٔ-زنده در STOP چاپ می‌شوند.

### ۹-الف) تأیید کامل M4-step2 روی bench (لاگ `ocsfft-2026-11-4.log`، f7453bd، 3 MS/s، ~20 s)

ران کامل با `$env:OCSFFT_FAST_METRICS='1'; OCSFFT_DRAIN_PROFILE='1'` از PowerShell:

```
01:19:18.588 OCSFFT_FAST_METRICS=1 — … پنل‌ها به‌روز نمی‌شوند …
01:19:38.197 Planar drain … measurements_ms=0.04 / 0.04 (در ران عادی: 199–318)
01:19:38.209 FastMetrics (pyramid, retained raw codes):
             CH1 n=1012032 min=-20992 max=19712 vpp=40704 mean=-156.78 rms=13975.89 gap=no
             CH2 n=1012032 min=-21504 max=19968 vpp=41472 mean=-267.31 rms=14075.41 gap=no
             rate=3000000Hz estimated=no
```

| معیار | ران عادی (۰۱:۰۹/۰۱:۱۴) | با FAST_METRICS=1 |
|---|---:|---:|
| `measurements_ms` | 199–318 | **0.04** |
| census `dms` | 6.6–8.6 | **1.4–1.7** |
| census `duty` | 0.41–0.54 | **0.09–0.11** |
| pull | 3.0 M/s/ch | 2.93–3.05 M/s/ch ✓ |
| ovf / drop | 0 | 0 ✓ |
| gen2 | 0/s | 0/s ✓ |
| پنل‌ها / census `meas=` | فعال | `meas=-,-` (طراحی‌شده) |

خوانش عددها: کدهای خام ۱۶بیتی high-aligned دیده می‌شوند (۲۰۹۹۲ = 82<<8) ⇒ vpp≈159/162 LSB، mean≈‑0.6/‑1.0 LSB (≈ صفر برای AC-coupled ✓)، rms≈54.6/55.0 LSB. exit-recompute روی ~1.01M نمونه‌ی retained (held=1,000,000 + دمدار) کار کرد و gap=no داد.

نکته‌های صادقانه: (۱) این فقط exit-recompute است؛ پنل‌ها هنوز per-sample هستند. (۲) فرکانس/دیوتی‌سایکل از pyramid محاسبه نمی‌شوند (zero-cross در brick هست ولی به گزارش exit وصل نیست). (۳) این ران `missing/ch=96464` (wire، ≈۳۲ ms در 20 s) و burstهای 63/93 dseq داشت — همان الگوی wire قبلی؛ برای M6 ثبت شد. (۴) mem تا ~413MB رسید (retenion pyramid) — قابل قبول ولی رصد شود.

نتیجه: M4-step2 کامل تأیید شد — pyramid می‌تواند جای Measurement را در drain بگیرد و هزینه‌ی آن ≈ صفر است. قدم بعدی پیشنهادی: M4-step3 (سیم‌کشی پنل‌ها به FastWindowMetrics همگام با render/window) — نیازمند تصمیم شما (و همچنین باز نگه‌داشتن سؤال D2: G2 در برابر native kernel).

## ۱۰) M4-step3 — پنل‌های اندازه‌گیری روی pyramid وصل شدند (این commit؛ بیلد/اجرا روی bench لازم است)

معماری: `PlanarFastMetricsFeed` (App) — کش ۱۰ Hz بالای `PlanarLiveSession.MeasurePlane` که از قبل در Core کامل ساخته و تست شده بود (`PlanarWindowMeasurements.MeasureWindow`: لحظه‌ای O(blocks) از pyramid + برشِ tail برای timing + `TryExtractTimingViaPyramidDescent` برای پنجره‌های >65536 نمونه). **هیچ مصرف‌کننده‌ای تا قبل از این commit آن را صدا نمی‌زد.**

چه چیزی عوض شد (همه پشت `OCSFFT_FAST_METRICS=1`؛ بدون پرچم = رفتار قبلی، صفر رگرسیون):
- ردیف پنل (Count/Vpp/Min/Max/Mean/Rms/Freq/Duty/tr/tf): از snapshot pyramid بدل legacy. واحد ولت اعمال می‌شود (displayMap). Freq/Duty/tr/tf اگر ناظر نباشد NaN → چاپ "—".
- Quick chip، census `meas=`، SCPI `MEAS?`، IntentKind.Measure (دستیار)، و استریپ/ترند Vpp rolling (`_acqStats`/`_trendRing` — یک نقطه در هر render، معادل cadence قبلی).
- تغذیه فقط rolling (`!_triggerMode`)؛ trigger همچنان capture-cadence legacy.
- window: `max(_rollingWindowSeconds, 0.05 s)` — پایهٔ ۵۰ ms تا ≥۲ سیکل تا ~۴۰ Hz دیده شود؛ زیر آن فرکانس صادقانه "—".
- fail-safe: هر refusal/catch → سلول "—" (هرگز عدد صفر یا stale)؛ یک‌بار Warn در اولین خطا + هشدار کندی >250 ms.
- چرخهٔ عمر: session موقع STOP/teardown null می‌شود و feed هم با آن؛ بدون نشت بین runها. feed فقط پشت پرچم آزمایش و فقط وقتی session planar زندهٔ آن run ساخته شده باشد ایجاد می‌شود.

چیزهایی که عمداً دست نخوردند: `_statsCells` (پنجرهٔ قابل مشاهده، مستقیم از mirror)، session export (`Results`)، DeepMeasure، پنل‌های trigger، صفر تا صفر مسیر legacy.

صادقانه و ناتمام: (۱) **هیچ‌کدام از این روی bench ساخته/اجرا نشده** — سندوبکس toolchain ندارد؛ اولین build روی bench قضاوت می‌کند. (۲) اگر `_runPlanarLive` در حالت trigger نباشد ولی feed ساخته شده باشد، شمارش rolling فقط روی snapshot live است. (۳) retention=1048576 نمونه ⇒ momentها روی پنجرهٔ ≥۵۰ ms از pyramid کاملند ولی آمار کلِ run نیست (legacy cumulative بود) — برای سیگنال ثابت هم‌ارز است. (۴) tr/tf از pyramid snapshot شمارش support ندارد (برخلاف legacy که n=نمایش می‌داد).

دستور bench: pull → `dotnet build … -c Release` → اجرای برنامه با `$env:OCSFFT_FAST_METRICS='1'` → در Status/پنل‌ها باید Vpp/Min/Max/Mean/Rms ≈ اعداد دیجیتال مولتی‌متر و census `meas=` زنده و Freq≈100k نشان دهد؛ `dms≈1.5` و `duty≈0.09` ادامه دارد.

### ۱۰-الف) M4-step3 روی bench تأیید شد (لاگ `ocsfft-2026-11-5.log`، 81a0b67، 3 MS/s، دو ران ~20 s)

- `FastMetrics feed attached` در هر دو ران ✓؛ هیچ خطای `MeasurePlane refused` و هیچ هشدار کندی (>250 ms) ثبت نشد ✓
- پنل/census `meas=`: `2.05V/0.000/0.709/100000Hz/50.001%` — زنده و از pyramid ✓ (فرکانس 99998–100003 می‌لرزد = quantization timing، صادقانه)
- `measurements_ms=0.04–0.05`، `duty(drain)=0.09–0.10`، `dms≈1.5`، pull=3.0 MS/s/ch، ovf=0، drop=0، gen2=0 ✓
- FastMetrics exit هر دو ران: n=1,017,344 و n=984,256، gap=no ✓
- build با 81a0b67 سبز شد (فیکس یک‌خطی using System.Threading)

مقایسه با legacy (صادقانه): Vpp از 1.99V (cumulative legacy) به 2.05V (پنجرهٔ retained pyramid) تغییر کرد — یعنی+۳٪. RMS 0.704→0.709 (<۱٪). فرکانس ۱۰۰ kHz هر دو ✓؛ دیوتی ۵۰٪ هر دو ✓. علت احتمالی Vpp: پنجرهٔ متفاوت (max(rolling,50ms) retained vs since-reset cumulative) + اکسترمال int64 دقیق در pyramid. قضاوت مطلق با مولتی‌متر/شکل سیگنال bench ممکن است؛ اگر Vpp pyramid با دیتارو باکس فرق دارد، window semantics را جدا تنظیم می‌کنیم.

ملاحظات:
- حافظه در ۲۰ ثانیه به ~483 MB رسید (legacy ~266) — هزینهٔ retention pyramid؛ برای runهای طولانی باید دیده شود.
- wire gaps ادامه دارد (40g→496g در ران اول؛ finals ران دوم 339 dseq؛ Device accounting: 12 gap / 274,350 نمونه) — همان مسئلهٔ wire قبلی، مستقل از M4.
- خط «OcsFFT exited cleanly» در این لاگ نیست؛ آخرین خط accounting کامل STOP است. برای ران بعدی به خروج تمیز دقت شود.
- ستون tr/tf پنل در این لاگ دیده نمی‌شود (شمارش support در snapshot وجود ندارد) — در پنل واقعی باید دیده شود.

## ۱۱) M5 — Direct planar rolling render پیش‌فرض شد (kill-switch: OCSFFT_PLANAR_DIRECT=0)

تغییر: eligibility همان ماند (rolling + RAW/Sum یا حالت‌های passthrough + بدون decimation + تنظیمات passthrough دست‌نخورده)، ولی دیگر نیاز به ست‌کردن env نیست؛ پیش‌فرض روشن است. `OCSFFT_PLANAR_DIRECT=0` kill-switch رسمی بازگشت به mirror است (همان‌طور که نقشه نام برده). رفتارهای حاشیه‌ای:
- هر run واجد، خط `Direct planar chart armed (default since M5; ...=0 disables)` را لاگ می‌کند؛ فعال/غیرفعال شدن در هر frame-transition یک‌بار در لاگ گفته می‌شود (مثل قبل).
- fallback خودکار به mirror باقی است: اگر guards شکست بخورد (retention جابجا، تغییرات فرانت‌اند در میانهٔ fold، settings دست‌خورده)، فریم از سازگاری/mirror رندر می‌شود و suffix بالای UI می‌گوید `DIRECT PLANAR CHART: mirror fallback`.
- pنل/متریک‌ها دست‌نخورده‌اند (از M4-step3 می‌آیند)؛ SCPI/اسکرین‌شات/deep record دست‌نخورده‌اند.
- X-Y direct path هم eligibility خودش را دارد و بدون تغییر است.

صادقانه و ناتمام:
1. **روی bench بیلد/اجرا نشده** — سندوبکس toolchain ندارد. اولین اجرا باید در لاگ این‌ها را نشان دهد: `Direct planar chart armed`، suffix بالای UI یا `DIRECT PLANAR CHART` یا `mirror fallback`، FPS و lag ≈ قبل، gen2=0.
2. gate رسمی M5 (۱ ساعت بدون رشد heap؛ gen2=۰؛ تأخیر نمایش ≤۲۰۰ ms) **هنوز اجرا نشده** — این یک flip پیش‌فرض است، نه عبور گیت. برای اعتماد کامل: ۱ ساعت soak روی bench با `mem=` در census (~۱ هر ثانیه) و مقایسه با قبل؛ سپس تصمیم نگه‌داشتن پیش‌فرض.
3. اگر در HUD/suffix نوسان seen DIRECT/fallback بود («افت اوج» بین فریم‌ها)، علت‌های ممکن: فرانت‌اند دست‌خورده بین فریم‌ها، یا eviction retention؛ هر کدام در لاگ با Warn خودش را معرفی می‌کند.
4. فرم RAW با 8-bit: format Int16 با normalize — eligibility دارد ✓؛ ولی Sum→Float64 هم eligibility دارد.

### ۱۱٫۱) یافتهٔ bench (لاگ ۲۰۲۶-۱۱-۶) + ابزار تشخیصی جدید

ران bench با بیلد M5 (R282.682) بدون خطا اجرا شد و تمیز exit کرد (`OcsFFT exited cleanly` 09:28:12)؛ `Direct planar chart armed` و `FastMetrics feed attached` و census (fps 44–61، pull≈2.9–3.3 MS/s/ch، gen2=۰) همگی سالم بودند. **اما مسیر direct هرگز فعال نشد** — هیچ خط `Direct planar chart active` در لاگ نیست. ریشه‌ها:
1. فرانت‌اند این ران `AC · 1X` بود؛ `TryCapturePassthroughSettings` فقط `DC`+invert/scale/offset/probe پیش‌فرض را قبول می‌کند، پس `_planarDirectBuilder` از همان START ساخته نشد.
2. گارد `OverflowDroppedSamples != 0` روی tapها تجمعی است و این bench در کل ران ۳۰۰٬۸۰۵ نمونه overflow-drop داشت؛ حتی با DC هم همین guard جلوی فعال‌سازی را می‌گرفت (همان الگوی همهٔ لاگ‌های 11-2…11-6).

ابزار جدید (فقط تشخیصی؛ رندر دست‌نخورده): هر بار که direct frame رد شود، دلیلش در `_planarDirectBlockReason` نگه‌داشته می‌شود، حداکثر هر ۵ ثانیه یک خط `Direct planar chart declined: <reason>` در لاگ می‌افتد، و suffix نوار وضعیت در fallback دلیل را نشان می‌دهد (`DIRECT PLANAR CHART: mirror fallback (front-end not passthrough/changed)`). صفحهٔ X-Y از همین helper استفاده نمی‌کند و بی‌تغییر است.

تصمیمات باز (نیازمند ENF):
1. eligibility به AC/invert/probe/scale/offset از طریق `PlanarConditioningTracker`+`ComposeScopeFrontEnd` گسترش یابد (affine، با baseline تقریبی AC و بدون BW-limit — یعنی BW-limit همیشه mirror) یا eligibility DC-only بماند.
2. گارد overflow-drop تجمعی بماند یا به صورت per-window (delta) محاسبه شود.
۳. اجرا و عبور gate رسمی M5 (۱ ساعت soak) هنوز معلق است؛ تا آن زمان M5 «پیش‌فرض flip شده اما verified نیست» می‌ماند.

### ۱۱٫۲) تصمیم ENF (۲۰۲۶-۱۱-۲۷): eligibility کاملِ affine + حذف گارد cumulative

تصمیم‌های گرفته‌شده (به سؤال‌های صریح «بهترین حالت»):
1. **eligibility به هر فرانت‌اندِ affine باز شد**: کوپلینگ AC/DC/GND، Invert، Probe≠۱، Scale≠۱، Offset≠۰ — همگی یک نگاشت affine واحد هستند و با foldِ pyramid سازگارند. Baseline سیگنال AC با `PlanarConditioningTracker` ترَک می‌شود (همان تقریبی که FastMetrics/measurements فعلی دارند؛ یعنی ارائهٔ AC روی رینگِ rolling تقریبیِ بلوک-میانگین است، نه فیلترِ نمونه‌به‌نمونهٔ دقیق). **BW-limit فقط وقتی که در نرخ ران بی‌اثر باشد** (fs < ۴۰ MHz ≈ ۲×pole) واجد است؛ در غیر این صورت mirror. (X-Y direct path دست‌نخورده ماند و هنوز passthrough-only است.)
2. **گارد تجمعیِ OverflowDroppedSamples روی tap/pump از eligibility direct حذف شد**: آن شمارنده‌ها مربوط به رینگ compatibility هستند که direct اصلاً به آن دست نمی‌زند (منبع direct = planar store، تغذیه از همان رویداد دستگاه ولی مستقل). پشتیبانِ واقعی، چکِ epoch/tolerance (planar در برابر لنگر نمودار تا ۱/۸ نمونه) و گیت‌های سلامت session باقی است. نکتهٔ صادقانانه: حتی "per-window delta" روی این bench جواب نمی‌داد — با ~۴۸۰ drop در ثانیه، هر پنجره‌ای ناصفر است؛ پس یا حذف کامل یا ناتوانی کامل. این فقط eligibility را باز می‌کند؛ هیچ گیت انسان‌تأییدشده‌ای را دور نمی‌زند.
3. تغییرهای پیرو: `IsUnchangedDisplaySettings`/`TryCaptureDisplaySettings` (کوچک‌تریـن قرارداد؛ revision رقیب را با خود کانتر displaySettingsRevision نگه می‌دارد)، `PlanarDisplayFrameBuilder.TryBuild(left, right, displayMaps?)` (اختیاری؛ بدون آرگومان، رفتار قبلی)، suffix و لاگ به «front-end affine» بازنوشته شد، cursor exact-index read هم از composed map می‌خواند (یکدست با چیزی که روی صفحه است).
4. اثبات بنچ: هنوز انجام نشده. اولین ران روی bench باید نشان دهد: `Direct planar chart armed`، *عدم* ظهور `mirror fallback` در suffix، ظهور `Direct planar chart active`، fps و lag ≈ قبل، gen2=۰. تا آن موقع M5 همچنان «verified نشده» است.

### ۱۱٫۳) اثباتِ bench برای activation (لاگ ۲۰۲۶-۱۱-۷، R282.682 + کامیت‌های 5140f30/1692a56)

آرایش: ۳ch × ۱٫۰۰ MS/s/ch «AC · 1X» · 8b/8.5c/RAW LEGACY · ۱۲۸MB fifo · win 200 µs. build string همان R282.682 می‌ماند ولی متن خط armed (`front-end affine …`) اجرای باینریِ جدید را اثبات می‌کند.
- 09:58:26.672 armed؛ 09:58:26.907 **`Direct planar chart active`**؛ همان tick سطر `render fence: DONE — fold + append + axis pin survived`.
- zero خط `Direct planar chart declined:` و zero تعویض به `unavailable → mirror fallback` در کل ران ⇒ یک‌تنه روش direct در تمامِ tickهای rolling کشیده شد.
- سلامت: fps ۴۰–۶۲، lag=۰٫۰s، cov=۱۰۰/۱۰۰/۱۰۰، ep=۱/۱/۱، ovf=۰، drop=۰، gen1=۰/s (پس از t=2)، gen2=۰/s (جز t=۱ که ۱/s)، estimated=False، `index-estimated=False`، pull≈۱٫۰ MS/s/ch، xdraw چند tick صفر (fold ارزان)، meas= زنده (M4).
- annealing: یک `stall rejoin` در t≈۲s (heal=۳، خودترمیم) و دو اخطار UI freeze کوتاه (یکی پیش از START؛ یکی ۲۵۱ms در t≈۵s). STOP تمیز ثبت شد (EOS، frames=64594، pump moved 45٬563٬301، ۰ overflow-drop). خط `OcsFFT exited cleanly` در این لاگ نیست — لاگ احتمالاً لحظه‌ای زودتر برداشته شده است و خروجِ پردازش تصدیق نشد.
- mem حدود ۲۳۸→۳۷۲ MB (managed ۱۵۱→۲۸۷ MB) در ۱۴ s — همان روندِ صعودِ زودگذرِ قبلی؛ **تثبیت هنوز اثبات نشده**؛ نمونهٔ ۱ساعته لازم است.

چیزی که این لاگ ثابت نمی‌کند: (الف) گیتِ حذفِ گارد cumulative روی bench «پر-drop» (این ران صفر drop داشت)؛ (ب) گیت رسمی M5 (۱ساعت، gen2=۰ پایدار، ≤۲۰۰ms) — xq=−۱۶..−۴۵ms خوش‌بینانه است ولی اختیار سنجش همان ۱۰۰۰ms پنجره است؛ (ج) یکدستیِ بصریِ AC (تقریبِ baseline) — فقط چشمِ ENF روی bench داوری می‌کند؛ (د) نمودارهای lag/gain در زمانِ دراز. X-Y direct همچنان passthrough-only است.

## ۱۲) M6 آغاز شد — close-verdict ریکورد در UI (۲۰۲۶-۱۱-۲۷)

M6 سه جزء دارد: (الف) deep record خام int8/16؛ (ب) GapLedger سراسری؛ (ج) close-verdict در UI.
وضعیت: **(ج) انجام شد** (`CloseRunRecorder` حالا علاوه بر لاگ، verdict را روی نوار وضعیت (ConfigHint) نشان می‌دهد — همان سازوکار `CombineStopAccountingHint`/`CanApplyTeardownHint` کنار بقیهٔ hintهای توقف؛ فقط وقتی رکوردی واقعاً باز شده). **(الف) بخشی از مسیر موجود است ولی وصل نیست**: DeepRecordStream امروز فقط از مسیر tap با f64 (ENFDEEP2، AttachApproximate) نوشته می‌شود؛ خام int8/16 از مسیر planar (`ForwardToDeepRecorder` → `AttachDeepRecorder`، کدش هست) **هیچ‌جا صدا زده نمی‌شود** — سیمی‌کشی‌اش یک فاز جداست و فایل semantics را عوض می‌کند (فرمت/ایندکس). **(ب) تعریف L1–L7 در مرجع‌ها نامشخص است** و عدد equality را CloseRunRecorder از داخل حساب می‌کند (accounted vs offered)؛ نیازمند منبع تعریف است.
راستی‌آزمایی: فقط balance-check؛ bench اجرا نشده — با یک ران با Deep record فعال، پس از Stop باید verdict بالای UI دیده شود (مثلاً `Deep record: CONTENT COMPLETE (…)`).

## ۱۳) M6-step1 و M5 روی bench — ۲۰۲۶-۱۱-۲۸ (لاگ ocsfft-2026-11-8.log)

ران ۱۸ ثانیه‌ای، ۳ch×۱MHz، AC، RAW LEGACY، RAW 8b/8.5c، deep record روشن. راستی‌آزمایی‌شده:

- **M6-step1 تأیید شد**: نوار وضعیت بعد از Stop متن `Deep record: UNVERIFIED (ENFDEEP2 indices and gaps are uncertain; host counts do not certify physical completeness). See log.` را نشان داد (اسکرین‌شات مالک؛ سازوکار کامیت 2af603b روی bench کار می‌کند).
- **M5 direct planar همچنان فعال**: `Direct planar chart armed` ← `Direct planar chart active` (۱۰:۱۱:۴۱.۵۸۱)؛ صفر `declined:` و صفر fallback در تمام ران.
- **رکورد عمیق**: ۵۲٬۲۷۳٬۸۹۳ نمونه offered = written، delta=۰، holes=۰، dropped=۰، faults=۰، EOS_marker=observed، STOP=confirmed، planar_ingress_incomplete=False. ورdict فقط به خاطر معلوم‌نبودن ایندکس ENFDEEP2 روی UNVERIFIED است — رفتار فرمت، نه خطا.
- **سلامت**: fps≈۵۴–۶۵، lag=۰٫۰s، ovf=۰، drop=۰، gen2=۰/s، mem≈۴۲۱–۴۶۴MB (باند صاف، بدون پلهٔ رشد)، missing/ch=۰، estimated=False، EOS=True، ۱۹۷dseq، wire=۰g. یک stall rejoin در t≈۲s (heal=۳، خودترمیم).
- **ثبت‌ناشده / نکات صادقانۀ تازه**: (۱) خط `OcsFFT exited cleanly` باز هم در لاگ نیست → خروج پردازش همچنان تصدیق‌نشده. (۲) لاگ می‌گوید `R-8G-4 Planar RawRecorderV2 ready … — deep record will use it` ولی فایل واقعاً‌نوشته‌شده همان `.enfdeep`/ENFDEEP2 است؛ Leader قولِ planar-RawRecorderV2 عملاً محقق نشد (یا لاگ گمراه‌کننده است). (۳) یک `UI freeze 2558 ms` حدود t=۱۷s — احتمالاً نزدیک Stop/close است؛ علت ثابت‌نشده. (۴) `OCSFFT_FAST_METRICS=1` در محیط این ران فعال بوده (measurementهای دیوانه bypassed؛ meas= در census احتمالاً مانده‌قدیمی است). (۵) FastMetrics: vpp CH1/CH2≈۳۹٬۴۰۰ و CH3≈۶۰٬۶۷۲ کد خام (clip=منطقی CH3=۲۰kHz بزرگ‌تر) — برای داوری بصری ENF.
نتیجه: M6-step1 «verified روی bench»، M5 همچنان «فعال ولی گیت رسمی نزده». لاگ 11-8+تصویر باید در repo ثبت شود (این بخش).

## ۱۴) M6-step2 — deep record مستقیم از مسیر planar (۲۰۲۶-۱۱-۲۷، کد؛ bench نزده)

اصلاح لاگ‌گمراه‌کننده و وصل‌کردن مسیر واقعی: بلوک «R-8G-4 Planar RawRecorderV2 ready» که فقط یک فایل **صفر‌بایتی** `.planarrow` می‌ساخت و می‌گفت «deep record will use it» **حذف شد**. جایش:

- ثبت‌نام DeepRecordStream روی `PlanarLiveSession.AttachDeepRecorder` (همان API که تست‌های self-test سال‌ها صدا می‌زدند و تا امروز **هیچ‌جا در اپ وصل نبود**).
- فعال‌ساز با kill-switch و فقط با opt-in صریح: `OCSFFT_PLANAR_RECORD=1` + تیک DeepRecordEnable. پیش‌فرض **بدون تغییر** (همان tap/ENFDEEP2 f64 آزموده‌شده).
- فرمت: raw int دقیق (ENFDEEP exact-index)، ایندکس‌های estimated صریحاً رد و شمرده می‌شوند (لایهٔ ForwardToDeepRecorder).
- وقتی planar-raw فعال است، رکورد tap عمداً **رد می‌شود** (دو برابر نوشتن روی دیسک بی‌معنی است).
- verdict مخصوص مسیر raw در teardown (**بعد از retire شدن session**): `CloseRunPlanarRecorder` — همان لایهٔ exactlyِ Step1 با اوری‌اَکانتِ session (`IngestedSamplesTotal` در برابر `written+dropped`)؛ verdict روی نوار وضعیت + لاگ. ConfigHint اولِ ران هم حالا می‌گوید «Deep recording (planar raw) active…».
- نگیت: گفته‌ی «planarrow placeholder» دیگر وجود ندارد؛ فایل‌های صفر‌بایتی `PLANAR_*.planarrow` قدیمی روی bench بی‌صاحب‌اند (دستی پاک شوند).
تست bench لازم: دو ران (پیش‌فرض و `OCSFFT_PLANAR_RECORD=1`) با تیک Deep record — ران پیش‌فرض باید دقیقاً مثل 11-8 (UNVERIFIED ENFDEEP2 + همین نوار وضعیت) باشد؛ ران دوم باید `Deep record (planar raw) — attached` + در Stop `Deep record (planar raw): CONTENT COMPLETE (...)` با `record_accounting_delta=0` نشان دهد + فایل `record-raw-*.enfdeep` در records. تا آن ران، «کد کامل، bench نزده».

## ۱۵) M6-step2 و گواهی خروج — bench ۲۰۲۶-۱۱-۲۸ (لاگ ocsfft-2026-11-9.log، باینری fd96421)

دو ران کامل با همان ماشین/بورد، build R282.682:

**ران A (۱۰:۲۳:۱۴ → خروج ۱۰:۲۳:۵۰)، پیش‌فرض:** deep record همون tap/ENFDEEP2؛ `Direct planar chart active`؛ صفر declined؛ `Deep record — closed: … 49٬820٬928 نمونه، delta=۰، EOS_marker=observed، STOP=confirmed، UNVERIFIED (ENFDEEP2…)` — **رفتار ۱۱-۸ بدون رگرسیون** ✓؛ و **`OcsFFT exited cleanly.` در ۱۰:۲۳:۵۰.۱۷۲** — نخستین‌بار که خط گواهی خروج در لاگ دیده شد ✓.

**ران B (۱۰:۲۴:۲۲ → خروج ۱۰:۲۴:۴۰)، `OCSFFT_PLANAR_RECORD=1` + تیک Deep record:**

- `Deep record (planar raw) — attached before START: record-raw-20261128-102422-….enfdeep` ✓
- `Deep record — planar raw active; the tap ENFDEEP2 (f64) record is skipped for this run.` ✓
- direct planar active؛ صفر declined؛ frames=۴۴٬۸۸۳؛ index-estimated=False؛ rejected=۰
- `Deep record (planar raw) — closed: … 31٬969٬533 نمونه · channel-seconds 31.97 · planar_ingested=31٬969٬533 · record_accounting_delta=۰ · session_index_estimated=False · session_faults=۰ · recorder_rejected_chunks=۰ · recorder_unindexed_chunks=۰ · EOS_marker=observed · STOP=confirmed · **CONTENT COMPLETE (raw planar path; END_OF_SESSION marker observed)**` ✓
- `OcsFFT exited cleanly.` در ۱۰:۲۴:۴۰.۰۹۰ ✓

سلامت هر دو ران: drop=۰، ovf=۰، lag=۰٫۰s، gen2=۰/s (یک‌بار ۱/s)، fps≈۴۲–۵۵، mem صعودیِ همان الگوی زودگذر (ران B: ۲۴۷→۳۴۲MB در ۱۰ ثانیه). دو freeze بزرگ: ۱۵۴۶ms (ران A میانی) و ۳۰۶۲ms (ران B میانی، ~۴٫۶ ثانیه بعد START) — از کلاس «UI freeze» همیشگی؛ تصادفی/دورهای bench ثبت شود، نه نشانِ خطای جدید.

**جمع‌بندی M6 پس از این ران:** گیت ۲-شقهٔ (raw planar record) **verified روی bench**؛ گواهی خروج **closed**؛ verdictهای هر دو مسیر (ENFDEEP2 و raw planar) روی نوار وضعیت + لاگ تأیید شدند؛ integrity equality برای مسیر raw = ingest برابر written+dropped، delta=۰. **باقیدهست:** UI freezeها (میانی/stop، علت اثبات‌نشده)؛ GapLedger سراسری در UI (Equality برای رکوردکار هست؛ per-level pyramid completeness در UI نیست)؛ XY؛ M5 gate (soak ۱ساعته) همچنان باز؛ فایل‌های صفر‌بایتی `PLANAR_*.planarrow` قدیمی همچنان روی دیسک bench (پاک شوند).

## ۱۶) چند تسک یک‌جا — ۲۰۲۶-۱۱-۲۷/۲۸ (کد؛ bench نزده برای pathGap)

**A. GapLedger سراسری روی لاگ بستن** (کامیت بعدی): عدد `path_gap_samples` از `PlanarAcquisitionStore.Gaps.TotalMissingSamples` (کل مسیر، per-run) به هر دو خط بستن رکورد اضافه شد؛ اگر >۰ باشد یک WARN هم می‌آید. لایهٔ verdict تغییر نکرد (holes رکوردکار همان دروازهٔ ایدئال است).

**B. XY direct planar** — ادعای «dead lead» اشتباه بود: `_planarDirectXyActive` خوراکِ `RunStateSegment()` است (پس‌زمینهٔ وضعیت «DIRECT PLANAR X-Y»). فعلاً هیچ‌وقت true نمی‌شود چون `TrySnapshotDirectPlanarXy` عمداً passthrough است؛ دست نزدیم. برای فعال‌سازی باید همان مسیر compose/toleranceِ rolling Y-T را برای XY پیاده کرد — تسک مستقل و نیازمند داوری بصری ENF.

**C. UI freeze (۱۵۴۶ms ران A / ۳۰۶۲ms ران B، هردو میانیِ ران)** — بررسی شد، رفع نشد:
- همهٔ `.Wait()`های قرص-دار UI-thread در این نسخه **نیستند**؛ سایت‌های blocking (`old.Wait(1500)`، `teardown.Wait(10000)`، `_deviceTeardown.Wait`) داخل `Task.Run(...)` می‌چرخند، نه روی dispatcher — پس از مسیر «Wait روی UI» بیرون آمدند.
- GC علت نیست: census هر ثانیه ~۱۳ gen0 و ~۰–۲ gen1 و **۰ gen2** را ثبت می‌کند؛ ۱٫۵–۳ ثانیه با gen0/1 سبک ممکن نیست.
- mem≈+۹۰MB در ۱۰ ثانیه ≈ نرخ تخلیهٔ طبیعی این رندر است (نه leak — gen0 بالا می‌رود ولی gen2 صفر است).
- کاندیدای باقی‌مانده: ارائه‌ای رندر ۱M-point @ 60FPS روی Intel HD 530 (iGPU میراثی)؛ `ChartSinkSlow` همین حالا هم clamp یک- rewrite بر ثانیه را دارد ولی فقط وقتی روشن شود. **پیشنهاد به bench:** یک ران با `ChartSinkSlow` روشن، fps/freezeها را مقایسه کنید؛ اگر freezeها حذف شد، پیش‌فرض بودنش تصمیمِ شماست. تا آن‌جا: هیچ تغییری در پیش‌فرض داده نشد (بدون bench هیچ رفتاری دست‌نمی‌خورد).
- این freezeها از کلاس «UI freeze» همیشگی‌اند و در لاگ‌های 11-6/11-7/11-8 هم دیده شده‌اند؛ هیچ regression تازه‌ای در این تسک نبوده است.

**D. گیت M6-step3 / XY / gap-راوند / pre-existing bench items** — در `TEST_QUEUE.md` ثبت شدند.

**آنچه bench باید ببیند (ران بعدی، بعد از pull):** هر دو مسیر رکورد باید خط بستن را با `path_gap_samples=0` (یا >0 + یک WARN) چاپ کنند — و فقط + همان behaviorهای ران 11-9.

## ۱۷) چند تسک دیگر یک‌جا — ۲۰۲۶-۱۱-۲۷/۲۸ (کد؛ bench نزده)

**E. XY direct planar — parity با Y-T rolling (همان الگوی composed-affine).** `TrySnapshotDirectPlanarXy` دیگر `IsUnchangedPassthroughSettings` نمی‌خواهد؛ حالا همان eligible-setِ front-end affineِ rolling را با `IsUnchangedDisplaySettings` می‌گیرد، و maps را از `session.UpdateConditioningMap(xp/yp, cfg)` ترکیب می‌کند (نه `CaptureSnapshotWithHardwareMaps`). همان تقریب ACِ بلوک-میانگین (مثل Y-T مستقیم و FastMetrics). ایندکس estimated همچنان رد است؛ epoch/tolerance checks intact. اگر هر دو مسیر درست کار کنند، وضعیت نوار وضعیت در حالت XY باید `DIRECT PLANAR X-Y` نشان دهد (قبلاً هیچ‌وقت نمی‌شد). **نیاز به bench:** یک ران در حالت XY با ۱۰۰kHz~۵۰٪ AC و مقایسهٔ direct در برابر mirror (`OCSFFT_PLANAR_DIRECT=0`). بصری با چشم ENF.

**F. FastMetrics «+۳٪» — رفع شبههٔ پیش‌فرضِ مقایسهٔ واحدها.** دو خروجی متفاوت است: `FastMetricsDrainReport` (لاگ، **raw codes**: vpp≈۳۹٬۴۲۴ کد CH1/CH2، ≈۶۰٬۶۷۲ کد CH3 در ران 11-8) و `PlanarMeasurementSnapshot` (پنل‌ها، engineering units از map ترکیبی). مقایسهٔ قبلی apples-to-oranges بود؛ برای داوری درست، Vpp پنل‌های FastMetrics باید در برابر پنل‌های legacy **در ولت** و در یک پنجرهٔ یکسان سنجیده شود — نه با خط لاگ. هیچ کد M4 بدون این داوری دست‌نخورده.

**G. GapLedger اکنون روی نوار وضعیت هم قابل دیدن است** (وقتی >۰ باشد): `Path gaps: N samples; see log.` + همان `path_gap_samples` در هر دو خط بستن رکورد، و یک WARN مستقل. صفر یعنی مسیر سالم؛ verdict lattice عمداً عوض نشد.

**H. No-op در این راند:** تغییر پیش‌فرض ChartSinkSlow رد شد (تصمیم رفتاری بدون bench نداریم) — کافی است bench یک ران با آن روشن اجرا کند تا اثرش روی freezeها سنجیده شود.

**وضعیت bench مورد انتظار (ران بعدی بعد از pull):** (۱) ران پیش‌فرض: همان 11-9 + `path_gap_samples=0` در هر دو/یک خط close؛ (۲) ران `OCSFFT_PLANAR_RECORD=1`: همان 11-9 ران B + `path_gap_samples=0`؛ (۳) ران XY (AC، ۱۰۰kHz): وضعیت `DIRECT PLANAR X-Y` دیده شود و منحنی روی چارت مثل mirror (به‌صورت approxِ baseline) باشد؛ (۴) همهٔ ران‌ها همچنان `OcsFFT exited cleanly.` بدهند.

## ۱۸) bench ۲۰۲۶-۱۱-۱۰ (لاگ ocsfft-2026-11-10.log، باینری 9953e43) — فقط یک ران ۳ch×۱MHz raw-planar، ~۲۴ثانیه

- **M6-step3a تأیید شد برای مسیر raw**: خط close با `path_gap_samples=0`؛ CONTENT COMPLETE دوباره؛ ۷۱٬۶۴۵٬۲۲۰ نمونه؛ delta=۰؛ EOS observed؛ `OcsFFT exited cleanly.` دوباره ✓.
- سلامت: drop=۰، ovf=۰، lag=۰٫۰s، gen2=۰/s (۲۱ از ۲۲ census)، fps≈۴۳–۵۹؛ یک freeze ۲۴۸ms کنار Stop؛ freezeهای میانیِ بزرگ **دیده نشدند** — ولی یک ران، هیچی اثبات نمی‌کند.
- **mem در این ران با دامنهٔ طولانی‌تر، صاف نشد**: از ~۲۵۴MB تا ~۴۶۷MB در ~۲۳ ثانیه (~۹ MB/s). gen2=۰ است ولی این شیب در خودِ رانِ کوتاه هم صاف نمی‌شود؛ برای gate (soak ۱ساعته) حیاتی ثبت شود — نمی‌توان طولانی‌مدت را با این لاگ داوری کرد.
- **آنچه این لاگ تأیید نمی‌کند**: خط بستن **مسیر tap** (`record_accounting_delta=… path_gap_samples=…`) — در این ران tap رکوردکار بسته نشد؛ کدش یکی است ولی عملاً اجرا نشد؛ ران پیش‌فرض بعدی لازم است. و **XY** (کد فقط compile-checked). و مسیر پیش‌فرض با `path_gap_samples=0`.

## ۱۹) bench ۲۰۲۶-۱۱-۱۱ (لاگ ocsfft-2026-11-11.log، باینری ba895a2) — دو ران؛ حالت X-Y دستی روشن شد

**ران ۱ (پیش‌فرض، tap deep record، win 0.5ms):** direct planar active؛ cov=100% چند census اول؛ **`Display mode -> X-Y` در ۱۰:۳۹:۱۲.۹۴۹** — و از census بعدی: **`xyg=512` و `xyn=500=xyw`** یعنی `TrySnapshotDirectPlanarXy` با compose-affine **روی بنچ فعال شد**؛ منحنی کامل کشیده شد؛ صفر drop؛ lag=۰٫۰s. `Deep record — closed`: ۵۹٬۱۴۰٬۵۶۹ نمونه، delta=۰، **path_gap_samples=۰**، EOS observed، UNVERIFIED (ENFDEEP2). **`OcsFFT exited cleanly.`** ✓
- هشدار: **freeze ۱۴.۲ ثانیه‌ای در اولین رانِ این باینری** (اسپن boot→START، شامل lazy-init چارت SciChart روی HD 530) — بزرگ‌ترین freeze ثبت‌شده؛ رفتار جدیدی نیست (کلاس همیشگی، دفعه‌ی اولِ بازشدن چارت) ولی دفعه‌ی اول هر نصب را سنگین می‌کند. freezeهای میانی: ۱۵۶۲/۲۰۵۵ms؛ کنار Stop: ۲۴۸ms.
- fps این ران ≈ ۲۰–۳۵ (window بزرگ‌تر ≈ ۰٫۵ms؛ قابل انتظار).

**ران ۲ (OCSFFT_PLANAR_RECORD=1، win 0.2ms):** direct active؛ `Display mode -> X-Y` (همان رفتار)؛ xyg=512/xyn=200 هم تکرار شد؛ raw record: ۶۶٬۱۶۱٬۸۳۲ نمونه، delta=۰، **path_gap_samples=۰**، CONTENT COMPLETE، **`OcsFFT exited cleanly.`** ✓

نتیجهٔ این لاگ: (۱) مسیر tap هم `path_gap_samples=0` را print کرد — M6-step3a کاملاً verified؛ (۲) **XY direct planar روی بنچ فعال شد** (bench-proof) — فقط قضاوت بصری ENF برای یکدستی AC می‌ماند؛ (۳) خروجی هر دو ران تمیز؛ (۴) drop/ovf/lag/gen2 همگی صفر؛ (۵) mem صعودی ۲۶۶→۳۵۴MB (ران ۱) — همان روند کوتاه‌مدت.

## ۲۰) بستن پروندهٔ نرم‌افزارِ امروز — ۲۰۲۶-۱۱-۲۷/۲۸ (کد؛ bench نزده)

سه تغییر بسته شد تا «نرم‌افزار کامل باشد برای همین معماری، و اگر فردا ترانسفر عوض شد آماده باشد»:

**A. Deep record = planar RAW **پیش‌فرض** شد** (`record-raw-*.enfdeep`). دیگر نیازی به env نیست؛ `OCSFFT_PLANAR_RECORD=0` یعنی بازگشت به مسیر tap/ENFDEEP2 (UNVERIFIED). attach شکست بخورد هم خودکار برمی‌گردد. نوار وضعیت/لاگ و verdictها بی‌تغییر. متن زیر چک‌باکس هم صادقانه شد. **چرا حالا:** سه ران متوالی (11-9/11-10/11-11) CONTENT COMPLETE با delta=۰ دادند — دیگر ریسک «experimental» برچسب زدن به آن معنی ندارد.
**B. SciChart زیر اسپلش گرم می‌شود** — InitializeChart (همان lazy bootstrap) با `ChartingBoot.EnsureInitialized()` از App.xaml.cs **قبل از ساخت MainWindow**، زیر همان اسپلش (تا چشمک‌زدن و مرزهای UI-freeze از Run به launch منتقل شود). شکست = برگشت به رفتار lazy قبلی (warn + ادامه). **ادعا نمی‌شود فرض شود**: روی bench باید بعد از این build، freeze ۱۴٫۲ ثانیه‌ای رخ ندهد (یا به‌عنوان freeze در boot ظاهر شود — همان کار، جای بهتر).
**C. متن گمرهٔ FastMetrics مُعضِل_شد** — دیگر نمی‌گوید «panels will not update»؛ صادقانه می‌گوید panels از pyramid (10 Hz) به‌روز می‌شوند.

**هنوز باقی‌ماندهٔ نرم‌افزار (راستین):** UI freezeهای میانی (۱٫۵–۳ ثانیه؛ ریشه: رندر HD 530؛ نیازمند انتخاب bench: ChartSinkSlow) — بین uploads ثبت شد، رفع محاسباتی/کور امکان‌پذیر نیست؛ یکدستی بصری AC روی direct — داوری ENF؛ گیت‌های عددی (M5 soak، G2) — bench؛ برد/firmware (M7) — خارج از این پرونده.

---

## ۲۱) ممیزی شواهد مخزن روی `b7ff6f7` و ریشه‌یابی P0 / P1 / P2 (۲۰۲۶-۱۱-۲۸)

### P0 — جدول راستی‌آزمایی ادعاها در برابر کد واقعی و `report.txt` (ساخت `R282.682`)

| ادعا / فرضیه پیشین | وضعیت واقعی روی `b7ff6f7` | شواهد قطعی کد / لاگ |
|---|---|---|
| شاخه `arena/f003f8c4-projech-ocsfft` با کامیت `d0807bb` و لاگ‌های `11-12`..`11-14` در دسترس است | **رد شد (عدم تطابق محیط)** | مخزن روی `arena/b7999301-projech-ocsfft` و کامیت `b7ff6f7` است (`d0807bb` وجود ندارد)؛ مسیر `/tmp/arena-coding-uploads` وجود ندارد؛ تنها لاگ تازه `report.txt` (اجرای `3ch/1000k/0.2ms`، `build=R282.682`) است. |
| `7be9cfb` مسیر ENF2 live را به‌صورت پیش‌فرض روی برد فعال کرده است | **رد شد / برگردانده شده** | در `OscilloscopeWindow.Enf2Live.cs` پرچم `_enf2SimulatorEnabled = false` است و ENF2 فقط با فعال‌سازی دستی و پیش‌فرض شبیه‌ساز (`PacedPeriodicFrameSourceV2`) یا `OCSFFT_ENF2_TCP=1` کار می‌کند؛ اجرای واقعی برد همچنان روی مسیر میراث `ENFS/UDP` + `PlanarLiveSession` است. |
| بافر نگهداری `64 MSa/ch` روی اسکوپ فعال است | **اغراق / ناتمام** | `64 MSa/ch` (`1L << 26`) تنها ثابت `PlanarAcquisitionStore.DefaultRetentionSamples` است؛ در `OscilloscopeWindow.xaml.cs` ظرفیت جلسهٔ زنده روی `1048576L` (`1 MSa/ch`) ثابت شده و در `report.txt` نیز `held=1000000/ch` دیده می‌شود. |
| توان عبور پایدار `6 GB/s` و تکمیل ۱۰۰٪ `R24` + دریافت بی‌افت `3 MS/s/ch` اثبات شده است | **رد شد** | `docs/R24_IMPLEMENTATION_STATUS.md` صریحاً تکمیل `R24` و عبور از گیت `3 MS/s/ch` بدون افت را رد می‌کند؛ در `FastMetricsBench` نرخ اندازه‌گیری‌شده `0.36 GB/s` (`Int8`) و `0.76 GB/s` (`Int16`) بود؛ `report.txt` خود روی `1 MS/s/ch` است (`3.16 MB/s` روی شبکه). |
| گیت `tools/static_checks.py` سبز است و `dotnet` در این محیط بیلد می‌گیرد | **رد شد** | ابزار `dotnet` در این محیط لینوکس نصب نیست (`OcsFFT.App.csproj` هدف `net10.0-windows` دارد). اجرای `static_checks.py` به‌علت باقیماندن `Update_ocs.zip`، نبود هندلر در `RfLabWindow`/`RoboticsLabWindow`، خطای فایل تست، کمبود ۴ `using` و تایم‌اوت `check_type_usings` خطا می‌دهد. |
| فریزهای پی‌درپی در `report.txt` (`226–23037 ms`) از رندر HD 530 هستند (§۲۰) | **رد شد (P1)** | علت اصلی storm فریزهای کاذب، ناهماهنگی تایمرهای `UiFreezeWatchdog` در `App.xaml.cs` است: آستانه به `200.0 ms` پایین آمده ولی تایمر ضربان روی `250 ms` و تایمر پایش روی `500 ms` باقی مانده است (`500 = 2 × 250`). فریم‌های سالم (`41–57 FPS` با `fmax <= 138 ms` و حالت بیکار `16 ms`) به‌طور قفل‌فاز (phase-lock) خطای `202–266 ms` و طول کاذب `507–23037 ms` ثبت کردند. تنها وقفهٔ واقعی بالای `200 ms` در `report.txt` بلاک یک‌بارهٔ شروع اجرا در `10:52:51.488–51.851` (`~341–658 ms`، هم‌گام با `BoardSession.EnsureOpen` / `board.Configure` / `board.Start` روی نخ UI) بوده است. |
| صعود حافظه در `report.txt` (`150 -> 389 MB` با شیب `10.18 MiB/s` در `t=5..28s`) ناشی از retention هرم در `PlanarAcquisitionStore` است | **رد شد (P2)** | `PlanarAcquisitionStore` یک رینگ با اندازهٔ ثابت (`1048576` نمونه/کانال) است و پس از گرم‌شدن پایه (`150 MB` در `t=4s`) رشدی ندارد. علت اصلی صعود خطی در حالی که `gen2=0/s` است، تخصیص سنگین روی **LOH** (`>= 85,000` بایت، که فقط در `Gen2` آزاد می‌شود) در هر تیک `500 ms` (`2 Hz`) از `_statusTimer` است: (۱) `TickQuickPhase` با `QuickPhaseCheck="True"` وقتی `OCSFFT_FAST_METRICS=1` باشد هینت فرکانس را از `_measurements[ch]` خالی (`0`) می‌گیرد، پس به `65536` نمونه (`outX`/`outY` در `TrySnapshotPhasePair` = `1.00 MiB` LOH) + دو بار `SpectralHint` با `fftN=65536` در `ScopePhaseDifference.EstimateAuto` (`block[65536]`, `re/im[32769]`, `zr/zi[32768]` × دو کانال = `3.00 MiB` LOH) برمی‌گردد ← **`4.00 MiB × 2 Hz = 8.00 MiB/s` (`8.39 MB/s`) LOH**؛ و (۲) `PlanarFastMetricsFeed` از طریق `PlanarWindowMeasurements.MeasureWindowAtBoundary` (`new double[50000]` × ۳ کانال = `1.14 MiB`) × `2 Hz` = **`2.29 MiB/s` (`2.40 MB/s`) LOH** (و دلیل `smax = 10.4–13.4 ms`). مجموع **`10.29 MiB/s` LOH** با شیب دیده‌شده در `report.txt` (`10.18 MiB/s`) منطبق است. |

### فیکس‌های اعمال‌شده روی کد برای P1 و P2 (در انتظار بیلد و راستی‌آزمایی ویندوز)

- **P1 (`OcsFFT.App/App.xaml.cs`):** با حفظ آستانهٔ `200.0 ms` (`R-8G-6`)، بازهٔ `_uiHeartbeatTimer` از `250 ms` به **`40 ms`** (`5×` سریع‌تر از آستانه، اولویت `Normal`) و بازهٔ `_freezeMonitorTimer` از `500 ms` به **`100 ms`** تغییر یافت تا قفل‌فاز هارمونیک و هشدار کاذب در حالت بیکار و پخش سالم متوقف شود و فریز واقعی بالای `200 ms` همچنان بی‌درنگ ثبت و بسته شود.
- **P2 الف (`PlanarWindowMeasurements.cs`, `PlanarConditioningTracker.cs`):** بازاستفادهٔ ایمن در سطح نخ (`[ThreadStatic]` با گارد re-entrancy و آزادسازی در `finally`) برای بافرهای `slice`، `conditioned`، `blockBuf`، لیست‌های لبه و بافر گرم‌سازی فیلتر BW-limit و پایهٔ AC کم‌سرعت — حذف کامل تخصیص‌های LOH و Gen0 متریک هرم (`-2.29 MiB/s` LOH).
- **P2 ب (`OscilloscopeWindow.QuickPhase.cs`, `NativeScopeChart.cs`, `ScopePhaseDifference.cs`):** (۱) دریافت هینت فرکانس از `_fastMetricsFeed` در صورت فعال بودن `OCSFFT_FAST_METRICS=1` تا پنجرهٔ `QuickPhase` بر اساس فرکانس واقعی کوچک شود (`4096` نمونه برای `100 kHz` به‌جای `65536` نمونه، بدون نیاز به FFT هینت و با حفظ کامل راستی‌آزمایی روی نمونه‌های هم‌شاخص در `ScopePhaseDifference`)؛ (۲) افزودن overload بازاستفادهٔ بافر در `NativeScopeChart.TrySnapshotPhasePair` و `ScopePhaseDifference.Estimate`/`EstimateAuto` با طول معتبر صریح (`sampleCount`)؛ و (۳) بازاستفادهٔ بافرهای FFT در `SpectralHint` به‌همراه `FftEngine.RealForward(block, re, im, zr, zi)` در حالت نبود هینت — حذف کامل تخصیص LOH مسیر فاز سریع (`-8.00 MiB/s` LOH).
- **خودآزمون‌ها:** موارد تکمیلی برای بازاستفادهٔ بافر با اندازهٔ بزرگ‌تر و بازیابی re-entrant به `ScopeQuickPhaseTests`، `CheckPlanarMeasurementBoundaries` و `NativeChartingTests` اضافه شد (نیازمند اجرای `dotnet build` / `SelfTest` و تست بنچ ویندوز).

---

## ۲۲) راستی‌آزمایی `Report3.txt`، رفع شکست `ScopeQuickPhaseTests` و تکمیل ۱۰۰٪ `M4`

### الف) نتایج اندازه‌گیری‌شده از `Report3.txt` (کامیت `6280753` روی ویندوز، ۲ ران `51s` + `30s`، `3ch × 1 MS/s`)
- **P1 (UI Watchdog) — تاییدشد روی سخت‌افزار:** در هر دو ران زنده (`51s` + `30s`) صفر فریز در طول جریان داده؛ تنها یک استال واقعی `294 ms -> 374 ms` در لحظهٔ شروع ران اول (`Run start`) رخ داد. ضربان تایمر `~46–47 ms` بدون قفل‌فاز ادامه داشت.
- **P2 (حافظه/LOH) — تاییدشد روی سخت‌افزار:** heap مدیریت‌شده در تمام مدت `51s` روی `148–151 MB` (`gen2=0/s`) و در ران دوم (`30s`) روی `210–214 MB` (`gen2=0/s`) کاملاً صاف ماند (در برابر رشد `+10.18 MiB/s` در `report.txt`).
- **مشاهدهٔ کلیدی دربارهٔ M4 در `Report3.txt`:** به‌علت فعال‌نبودن متغیر محیطی `OCSFFT_FAST_METRICS=1` در اجرا، مسیر قدیمی per-sample در drain فعال مانده بود (`duty=0.25–0.37`، `cap=2880–2925 kS/s` در برابر `duty=0.14–0.16`، `cap=4700–5200 kS/s` با FastMetrics).

### ب) رفع شکست ۱ از ۸۲۹۱ در `OcsFFT.Core.Tests`
- **علت در `ScopePhaseDifference.cs` (خط ۲۱۵):** متد `EstimateAuto(..., int sampleCount, ...)` پس از مسیر `cycleDrift < 0.08` متد ۵-آرگومانی `Estimate(first, second, fs, a.FrequencyHz, b.FrequencyHz)` را صدا می‌زد و `sampleCount` را پاس نمی‌داد؛ در نتیجه برای بافر بزرگ‌تر `8192` از انتها به `NaN` در شاخص `[4096..8191]` برخورد می‌کرد.
- **اصلاح:** خط ۲۱۵ به فراخوانی ۶-آرگومانی `Estimate(first, second, sampleCount, fs, a.FrequencyHz, b.FrequencyHz)` اصلاح شد و تست برابر/نابرابر بافر بزرگ‌تر در `ScopeQuickPhaseTests` (`SelfTestCases.cs`) افزوده شد.

### پ) تکمیل شکاف‌های باقی‌ماندهٔ `M4` (۸۵٪ → ۱۰۰٪ کد/تست)
1. **گیت تاریخی (دیگر معتبر نیست):** توصیف قدیمیِ opt-out، Sample و Decim=1 با کد فعلی هم‌خوان نیست؛ قرارداد جاری و محدودیت‌های آن در ابتدای سند آمده است. Trigger و خانواده‌های wire غیر RAW همچنان از این feed استفاده نمی‌کنند.
2. **پوشش کامل همهٔ مصرف‌کنندگان و حفظ خوانش پس از `Stop` (`_stoppedFastMetrics`):** افزودن `PlanarFastMetricsFeed.TryGetCached` و کش `_stoppedFastMetrics` برای نگهداری آخرین اسنپ‌شات‌های معتبر پس از توقف (تا شروع ران بعدی یا `Clear`)، و اتصال کامل `OscilloscopeWindow.ScopeLogger.cs` (`OnScopeLogTick`)، `BuildSessionDocument` (خروجی جلسه)، `Scpi.Measure`، `IntentKind.Measure`، و `TickQuickPhase`.
3. **برابری کامل گزارش خروج و شمارندهٔ لبه (`PlanarWindowMeasurements.cs`, `OscilloscopeWindow.xaml.cs`):** افزودن `RiseEdgeCount`/`FallEdgeCount` به `PlanarMeasurementSnapshot` و نمایش `(n rx/fx) ref` در `TransitionSuffix`؛ افزودن `freq=` و `duty=` به `FastMetricsDrainReport` بدون تخصیص LOH؛ و افزودن تست‌های واحد M4 در `NextGenAnalogEngineTests` (`CheckFastMetricsParityAndEdges`) و `NativeChartingTests` (`PlanarFastMetricsFeedContract`).

---

## ۲۳) جداسازی کامل `M5` (Direct Planar Standalone) و مسیر سبک `M2 + M3` (`OCSFFT_DRAIN_SLIM=1`)

### الف) `M5` مستقل از حلقهٔ میراث (۱۰۰٪ کد/تست؛ در انتظار بیلد و بنچ ویندوز)
1. **بازهٔ نگهداری و retry قفل‌فریم (`PlanarAcquisitionStore.TryGetRetainedTimeBounds`, `PlanarDisplayFrameBuilder`):** پنجرهٔ نمایش و لبهٔ زنده مستقیم از `PlanarAcquisitionStore` خوانده می‌شود و `TryBuild` در برابر eviction هم‌زمان تا `MaxSnapshotRetries = 3` بار با snapshot تازه retry می‌کند. متد `TryBuildOverview` بدون هیچ تخصیص LOH، کل بازهٔ retained را درون `320` باکت (`MaxOverviewBuckets`) تا می‌زند.
2. **رندر، نمای کلی و مرجع محور مستقل در `NativeScopeChart`:** افزودن `TryApplyDirectPlanarStandaloneFrame`، `TryApplyDirectPlanarStandaloneOverview`، `ClearDirectPlanarState` و نگه‌داری مستقیم `_directLiveEdgeX` / `_directOldestX` / `_directRetainedSpanSec` / `DirectOverview` تا `TryGetDrawnWindow`، `StreamOldestX`، `TryGetFullXSpan`، `RenderOverview` و اسلایدر history بدون هیچ فراخوانی به `FeedStreamMirror` یا `TryGetDirectPlanarPass` کار کنند.
3. **چشم‌انداز X-Y و کرسر بدون mirror و بدون LOH (`OscilloscopeWindow.xaml.cs`, `NativeScopeChart.cs`):** افزودن `SetLiveXyData(line, xs, ys, count)` با طول صریح برای بازاستفاده از بافرهای پیش‌تخصیصی `_planarDirectXyX` / `_planarDirectXyY` در `TrySnapshotDirectPlanarXy`، و پیاده‌سازی `TryGetDirectPlanarCursorValue` مستقیم از `PlanarAcquisitionStore.TryReadCalibratedAtTime` با retry بدون وابستگی به `TryGetDirectPlanarCursorEndpoints`.

### ب) `M2 + M3` حذف تخصیص میراث و پرش هم‌شمار روی حلقهٔ سازگاری (`OCSFFT_DRAIN_SLIM=1`)
1. **`M2` توقف و ازسرگیری هوشمند پل سازگاری (`PlanarLiveSession`):** پرچم پویای `SetCompatibilityBridgePaused(bool)` هنگام active بودن `DirectPlanar + FastMetrics` روی جریان عادی `Sample` (`RAW`، `Decim=1`، `Sinc<=1`، بدون `FFT`/`Math`/`Persist`/`Recorder`/`RefA`/`HOLD`/`Single`/فیلتر نرم‌افزاری، و `X-Y` غیرتخمینی) تبدیل `Double[][]` و feed به حلقه‌های سازگاری را با نرخ صفر تخصیص متوقف و با `CompatibilitySkippedFrames` / `CompatibilitySkippedSamples` ثبت می‌کند. با تغییر لحظه‌ای هر کنترل نیازمند سازگاری، پل در مرز دستهٔ کامل بی‌درنگ از سر گرفته می‌شود؛ و هنگام `StopRunDevice` دم آخرین بازه (`SnapshotPlanarTailToDeepBufferOnStop`) با حفظ مرزهای گسست (`seam`) به `_deepBuffer` منتقل می‌شود تا توقف، زوم، `RefA` و export یکپارچه بمانند.
2. **`M3` پرش هم‌شمار کانال‌ها (`StreamDrain.EvaluateSynchronizedSkip` و `SkipBeforeWireIndex`):** در هر تیک `RunDrainTick` روی کانال‌های lockstep (`DeviceStreamSource` / `StreamPump` و `PumpedSampleSource`) اگر عقب‌افتادگی از سقف مجاز فراتر رود، هدف هم‌تراز بر حسب شاخص سیم واحد با گارد سرریز محاسبه شده و اشارهٔ خواندن تمام کانال‌ها هم‌زمان (`SynchronizedSkippedSamples`) بدون افزایش شمارندهٔ overflow جلو برده می‌شود.
3. **خودآزمون‌ها:** افزوده شدن ۳ تست Core در `NextGenAnalogEngineTests` (`CheckPlanarStandaloneOverviewAndRetainedBounds`, `CheckSynchronizedChannelAlignedSkip`, `CheckPlanarCompatibilityBridgePauseResume`) و ۱ تست STA در `NativeChartingTests` (`DirectPlanarStandaloneAndZeroAllocXy`).

---

## ۲۴) راستی‌آزمایی سخت‌افزاری `Report3.txt` (کامیت `4eefb0d`، ۸ ران تا `3 MS/s`) و رفع ۴ باگ گزارش‌دهی و راه‌اندازی

### الف) خلاصهٔ نتایج ثبت‌شده روی سخت‌افزار واقعی در `Report3.txt` (`build=R282.682`)
1. **اثربخشی کامل `M4 + M5` و `M2 + M3` (`OCSFFT_DRAIN_SLIM=1`) روی ران‌های `1/2/3 MS/s`:**
   - **ران ۱ (`3ch × 1 MS/s`، پیش‌فرض `M4+M5` بدون `SLIM`، ۶۴ ثانیه):** `M4 FastMetrics` کارکرد `duty` تیک drain را به `0.04–0.05` رساند، `mem=148–151 MB` (`gen2=0/s`) ثابت ماند، `X-Y` با `59–63 fps` بدون افت (`dropped=0`, `wire=0g`) اجرا شد، و با فعال‌شدن `BW-limit` (`bw=156..2337`) بازگشت به mirror به‌درستی عمل کرد.
   - **ران ۲ و ۳ (`3ch × 1 MS/s` با `SLIM`، X-Y و Triggered):** در حالت slim مقدار `duty` به `0.00` رسید (`144–148 MB`)؛ `X-Y` با `xyn=500` مستقیم کار کرد و پس از توقف، `M2 Stop snapshot` دقیقاً `1,000,000` نمونه/کانال به `_deepBuffer` منتقل کرد؛ حالت `Triggered` نیز با پل سازگاری بدون اختلال کار کرد.
   - **ران ۴ (`3ch × 1 MS/s` با `SLIM` + `BW-limit` + `FFT` زنده، ۶۶ ثانیه):** تغییر کنترل‌های نیازمند سازگاری پل را به‌طور خودکار و زنده باز کرد (`duty=0.05`، `fftms=18ms`) و `56` پرش واقعی UDP (`13280` نمونه) در `Path gap samples` ثبت شد.
   - **ران ۵ (`3ch × 1 MS/s`، ۶۳ ثانیه، فقط `SLIM`):** `62,931,442` نمونه/کانال بدون ALLOC سازگاری پردازش شد؛ `duty=0.00`، `wire=0g`، `dropped=0`، `ovf=0`، `gen2=0/s` (برای ۴۳ ثانیه) و حافظهٔ مدیریت‌شدهٔ پایدار روی `154–156 MB`.
   - **ران ۶ (`3ch × 2 MS/s`، ۳۳ ثانیه) و ران ۷ (`2ch × 3 MS/s`، ۳۰ ثانیه):** بیش از `65.35M` و `87.87M` نمونه/کانال در نرخ‌های `2 MS/s` و `3 MS/s` بدون افت drain (`drop=0`) و با `duty=0.00` و `fps=40–51` و `gen2=0/s` ثبت شد (`wire` در `3 MS/s` پیوسته فقط `2` گپ = `813` نمونه داشت؛ یعنی تحویل UDP حدود `99.9991%`).
   - **ران ۸ (`2ch × 3 MS/s`، ۵۰ ثانیه با `FFT` زنده در `t=23..40s`):** پیش و پس از `FFT` مسیر با `wire=0g` و `duty=0.00` کار کرد؛ هنگام فعال‌سازی `FFT` زنده پل سازگاری به‌نرمی بیدار شد (`pull=3.00M/3.00MS/s`، `fftms=0–1ms`) و هنگام توقف `FFT` دوباره متوقف شد (`duty=0.00`, `wire=0g`).

### ب) ۴ اشکال شناسایی‌شده در تحلیل `Report3.txt` و فیکس‌های اعمال‌شده روی کد
1. **نشت اولیه `4096` یا `106,496` نمونه در پل سازگاری با وجود `startPaused=True` (`OscilloscopeWindow.xaml.cs`):** در `StartRunDevice` دستور `startingPlanar.SetCompatibilityBridgePaused(canStartPaused)` پس از `board.Start(...)` فراخوانی می‌شد و `_planarDirectBlockReason` نیز از ران قبلی پاک نمی‌شد (و دلیل گرم‌شدن اولیه `planar store warming` نیز موقتاً پل را بیدار می‌کرد). با انتقال `SetCompatibilityBridgePaused(canStartPaused)` به **پیش از** `board.Start(...)`، پاک‌کردن `_planarDirectBlockReason` در شروع/پایان ران و هنگام `SetPlanarDirectDisplayState(true)`، و نادیده‌گرفتن دلیل `PlanarDirectWarmingReason` در `ShouldPausePlanarCompatibilityBridgeUi`، نشت فریم اول حذف می‌شود (`t=0 p=0 h=0`).
2. **استثنای `first-chance ArgumentException` در `RatePlan.cs:100` (`OscilloscopeWindow.xaml.cs`, `RatePlan.cs`):** `_rateEpochs` در شروع ران جدید (`ResetDisplayBuffers` / `SnapshotPlanarTailToDeepBufferOnStop`) بازنشانی نمی‌شد، بنابراین هنگام تغییر نرخ (`1 MS/s -> 2 MS/s -> 3 MS/s`) مقدار `LifetimeSamples()` از `FirstSample` ران قبل کوچک‌تر بود و `Advance` استثنا پرتاب می‌کرد (و نرخ ثبت‌شده در `_rateEpochs` همچنان `1 MS/s` می‌ماند). بازنشانی قفل‌دار `_rateEpochs` همراه با بررسی `LastFirstSample` مشکل را برطرف کرد.
3. **آمار کاذب `gap sample(s)` و پیام کاذب `stall rejoin` هنگام ازسرگیری عمدی `M2` (`PlanarLiveSession.cs`, `DeviceStreamSource.cs`, `OscilloscopeWindow.xaml.cs`):** پرش شاخص در زمان `SetCompatibilityBridgePaused(true)` عمدی بود ولی `DeviceStreamSource.OnFrame` تمام فاصله (`94,960,065` در ران ۲ و `140,165,278` در ران ۸) را به‌عنوان `gap sample(s)` گزارش می‌کرد، و چک `PulledTotal` نیز وقتی `DirectPlanar` مالک نمودار بود خط را به‌خطا stalled علامت می‌زد تا هنگام بازشدن `FFT` پیام کاذب `stall rejoin` چاپ شود. با افزودن `CompatibilityIntentionalSkipForResume` در `PlanarLiveSession` و جداسازی پرش عمدی `M2` (`CompatibilityPauseSkippedSamples`) از `GapSamples`/`GapCount` (با حفظ کامل گپ‌های واقعی سیم مانند `13,280` نمونه در ران ۴) و نادیده‌گرفتن کانال‌های تحت مالکیت `DirectPlanar` در گیت stall، حسابرسی و لاگ ۱۰۰٪ صادقانه شد.
4. **گزارش `mir=` و `xyd=` در census هنگام فعال‌بودن `DirectPlanar` (`NativeScopeChart.cs`, `OscilloscopeWindow.xaml.cs`):** `RollingRetentionFillPercent` پیش‌تر تنها `StreamMirrorHeld` را می‌خواند (که در ران ۵ بدون نشت `mir=0%` و در ران‌های ۶ تا ۸ تنها به‌واسطهٔ `4096` نشت کاذب `mir=100%` نشان می‌داد)، و `BuildCensusXy` در حالت مستقیم فقط `xyt=0/0` داشت. با افزودن `NativeScopeChart.IsDirectPlanarLine`، در نظر گرفتن بازهٔ نگهداری `PlanarAcquisitionStore` در `RollingRetentionFillPercent` و افزودن فیلد `xyd=<retained>` به `BuildCensusXy`، هر دو گزارش نمایانگر وضعیت واقعی نگهداری می‌شوند.

### پ) وضعیت واقعی مایلستون‌ها پس از راستی‌آزمایی `Report3.txt` (`fb8f852`)
- **M4 (`FastMetrics`):** ۱۰۰٪ — تأییدشده در کد، تست Core و بنچ سخت‌افزاری `Report3.txt` (`duty=0.04–0.05`؛ در slim برابر `0.00`).
- **M5 (`DirectPlanar` مستقل):** ۱۰۰٪ کد/تست (`NativeChartingTests` در بخش `Platform & system` پنجرهٔ `SelfTestWindow`) و تأییدشده روی سخت‌افزار (`Y-T` و `X-Y` مستقیم، `mir=100%` و `xyd`).
- **M2 + M3 (`OCSFFT_DRAIN_SLIM=1`):** ۱۰۰٪ کد، تست Core و راستی‌آزمایی سخت‌افزاری مکرر روی `2a1db67` و `fb8f852` (تمام چهار فیکس حسابرسی و راه‌اندازی شامل `held=0/0/0` در شروع، نبودِ `ArgumentException` در `RatePlan.cs`، صحت `compatSkippedSamplesPerCh=179,553,117` با `no gaps` در `Device stream accounting`، و `mir=100%` تأیید شدند).
- **M1 (`PlanarFftTap` مستقیم بدون پل `Double[][]`) — ۱۰۰٪ کد، تست Core (`8303/0`) و راستی‌آزمایی سخت‌افزاری روی `fb8f852` (`3ch × 2 MS/s`، ۱۰۷ ثانیه، `OCSFFT_DRAIN_SLIM=1`):**
  - در فاز `FFT #1` (`t=12..24s`، ۴۸ فریم `CH1+CH2+CH3`) لاگ دقیقاً `M1 PlanarFftTap active` ثبت کرد و در طول `FFT` زنده مقدار `pull=0/0/0S/s`، `held=0/0/0`، `duty=0.00` و `buf=0` ثابت ماند (صفر بیداری `M2`).
  - در فاز `STFT` (`t=35.5..53s`، ۳۳٬۹۹۲ فریم) پل `M2` به‌طور خودکار و زنده بیدار شد (`ep=1/1/1`، `pull=2.00MS/s`، `duty=0.11–0.19`) و بلافاصله پس از بستن `STFT` در `t=54s` دوباره به خواب رفت (`pull=0/0/0S/s`، `duty=0.00`، `gen1=0/s`، `gen2=0/s`).
  - در فاز `FFT #2` (`t=62..83s`، ۸۱ فریم سه‌کاناله در `FftAnalyzerWindow`) باز هم بدون بیداری `M2` اجرا شد (`pull=0/0/0S/s`، `duty=0.00`، `fftms=0ms` / `tickmax=0ms`، `snapshots n=0` روی رینگ‌های legacy، `gen2=0/s` پیوسته از `t=54s` تا پایان ران در `t=106s`، و ۴۲ ثانیهٔ پایانی از `t=65..106s` کاملاً بدون پرش سیم روی `wire=110g` ثابت ماند؛ در کل ران ۲۱۴٫۵M نمونه با `dropped=0` روی برد).
  - پس از `Stop` نیز `M2 Stop snapshot` دقیقاً `1,000,000` نمونه/کانال را بازیابی کرد و خروج تمیز (`OcsFFT exited cleanly.`) ثبت شد.
- **گام بعدی پیشنهادی (پس از اتمام M1):**
  - گام‌های Option A، Option B و رفع شکست هدفمند `Platform & system` روی کد و خودآزمون‌ها اعمال شدند (بخش ۲۵ را ببینید)؛ در انتظار بیلد و راستی‌آزمایی روی ویندوز.

---

## ۲۵) پیاده‌سازی هم‌زمان Option A + Option B و رفع شکست `۱/۱۳۱۴` در اجرای هدفمند `Platform & system` (کد و تست؛ در انتظار بیلد ویندوز)

### الف) ریشه‌یابی شکست `۱/۱۳۱۴` در بخش `Platform & system` (`SelfTestWindow`)
- اجرای هدفمند ویندوز نشان داد `Charting.Native engine (R595/C38)` به‌طور کامل در `626 ms` سبز شده است، اما `SelfTestHost.RunAll(..., sectionFilter)` در `SelfTestHost.RunCase` دستور `RegisterSection(_area)` را پیش از بررسی `_sectionFilter` اجرا می‌کرد؛ در نتیجه تمام بخش‌های اسکیپ‌شده همچنان در `_sectionOrder` ثبت می‌شدند.
- همچنین `TestSectionMapTests` (`R213`) بدون اعلام `SelfTestHost.Section(...)` پس از آخرین بخش (`EngineeringFormatTests` که در `Platform & system` می‌نشیند) اجرا می‌شد و روی شمارش بخش‌های فیلترنشده (`sectionFilter == null`) و ناهمخوانی نام بخش شکست می‌خورد.
- **اصلاح (`OcsFFT.Core/SelfTest/SelfTestHost.cs`):** `RegisterSection(_area)` به **پس از** چک `_sectionFilter` منتقل شد و `TestSectionMapTests.Run()` با `SelfTestHost.Section("The test-section map (R213)")` صریح شد تا هم اجرای کامل Core و هم اجرای هدفمند هر بخش در `SelfTestWindow` با `Failed: 0` عبور کنند.

### ب) Option A — پیش‌فرض‌کردن `M2+M3` (`OCSFFT_DRAIN_SLIM`) و تاخیر ایمن `StreamPump`
1. **تبدیل `OCSFFT_DRAIN_SLIM` به پیش‌فرض روشن (`OscilloscopeWindow.xaml.cs`):** در مسیر زندهٔ planar rolling بدون `Trigger`، حالت سبک `M2+M3` اکنون به‌طور پیش‌فرض فعال است و کلید توقف `OCSFFT_DRAIN_SLIM=0` مسیر قدیمی (`Double[][]` کامل و پمپ فوری) را برای عیب‌یابی A/B برمی‌گرداند.
2. **تاخیر ایمن ساخت `StreamPump` / `PumpedSampleSource` (`~100.6 MB` + نخ پمپ):** در `StartRolling()` هنگامی که `M2` به‌صورت مکث‌شده آغاز می‌شود (`_runPlanarShadow.CompatibilityBridgePaused == true`)، پیش‌تخصیص حلقه‌های staging و نخ `StreamPump` انجام نمی‌شود.
3. **بیداری تنبل و ایمن در مرز تیک (`TryAttachRollingPumpLazyForWorker` + `_pumpLifecycleGate`):** اگر هنگام اجرا نیاز سازگاری رخ دهد (مانند بازکردن `MSO` یا `MeasurementSuite`، یا تغییر به `Average` / `Decim` / `Math` / `Hold` / `BW-limit` در `fs >= 40 MHz`)، `RunDrainTick` پیش از کشیدن منابع و پیش از فراخوانی `SetCompatibilityBridgePaused(false)` پمپ `StreamPump` را خارج از نخ UI می‌سازد، زیر قفل `_pumpLifecycleGate` با `Volatile.Read(ref _drainGeneration)` به `_sources` متصل می‌کند و در `StopRunDevice()` / `DetachPump()` نیز ایمن بازنشسته می‌شود.

### پ) Option B — `PlanarStftTap` مستقیم بدون بیداری پل `M2`
1. **جدول قطعهٔ محور زمان (`SharedTimeAxisSnapshot.TryGetSegmentSpanAt`):** بازگرداندن هم‌زمان قطعهٔ فعال و شروع قطعهٔ بعدی (`nextSegmentStartIndex`) برای قطع خواندن دقیق پیش از مرز تغییر نرخ نمونه.
2. **خوانندهٔ جریانی `PlanarStftTap` (`OcsFFT.Core/Acquisition/PlanarStftTap.cs`):** خوانش مستقیم از `PlanarAcquisitionStore` روی `PlanarConditioningTracker` بدون بیداری `M2`، با جداسازی دقیق مرز گپ سیم (`GapInterval`) و تغییر نرخ (`RateMismatch` برای بازسازی نشست STFT)، محافظت در برابر eviction یا ویرایش هم‌زمان فرانت‌اند (`IsSnapshotRangeStillRetained` و قفل‌نسل) و شمارش افت رپ (`TotalLagSamples`).
3. **تفکیک اشتراک‌های `ScopeTapHub` و اتصال `SpectrogramWindow`:** تفکیک `TapKind.Compatibility`، `TapKind.FftSnapshot` (`SubscribeFftSnapshot`) و `TapKind.StftStream` (`SubscribeStftStream`)؛ در نتیجه هم‌زیستی هم‌زمان `Scope + Live FFT + STFT` مقدار `RequiresCompatibilityFeed == false` را حفظ می‌کند و `M2` + `StreamPump` را خاموش نگه می‌دارد (با کلید `OCSFFT_PLANAR_STFT=0`).
4. **خودآزمون‌های جدید:** افزودن `CheckPlanarStftTapContiguousGapsRateBreaksAndWrapLag` در `NextGenAnalogEngineTests` (Core) و `PlanarStftTapWithoutCompatibilityWakeup` در `NativeChartingTests` (App / `Platform & system`).

### ت) گام‌های بعدی باقی‌مانده در نقشهٔ راه
- اجرای بیلد، خودآزمون‌های `OcsFFT.Core.Tests` + `Platform & system` و بنچ سخت‌افزاری ویندوز برای راستی‌آزمایی Option A + Option B (بررسی کاهش فریز و مصرف حافظه در شروع ران و ماندن `pull=0` / `duty=0.00` هنگام اجرای هم‌زمان `FFT + STFT`).
- پس از تایید سخت‌افزاری ‏Option A + B: تکمیل باقی‌ماندهٔ ‏`M6` (نمایش ‏per-level completeness در ‏UI) و بررسی فریزهای باقی‌ماندهٔ شروع اجرا (‏`BoardSession` / ‏`ChartSinkSlow`) و تست استقامت بلندمدت ‏`M5`.

---

## ۲۶) بستن کامل ۵ گام نرم‌افزاری مهاجرت ‏Planar (‏`F-10 STFT`، ‏`M6`، ‏`DirectPlanar XPos+Skew`، خواب ‏`M2` در ‏`Hold/Ref A` و ‏`MeasurementSuite`)

1. **‏`F-10` در ‏STFT زنده بدون تخصیص مجدد ردیف‌ها (‏`StftStreamer.cs` و ‏`SpectrogramWindow.xaml.cs`):**
   - افزوده شدن سربارگذاری بودجه‌دار ‏`FeedFrames(samples, offset, count, maxFrames, rowBuffer, frameSink)` در ‏`StftStreamer` که پیش از ‏`FastForwardCore` محدودهٔ ورودی را اعتبارسنجی کرده و مستقیم به ‏`FeedCore` هدایت می‌شود (با حفظ کامل قراردادهای ‏`check_f10_stft_feed_allocation` و ‏`check_gpt_f07_stft_grid` و صفر تخصیص داخل استریمر).
   - استفاده از صف بازگشت‌پذیر ‏`ConcurrentQueue<double[]>` در ‏`SpectrogramWindow` برای بازیافت ردیف‌های بیرون‌رانده‌شده از رینگ ‏`_liveRows` و نشست‌های باطل‌شده، به‌همراه گزارش آمار ‏`poolHits` و ‏`warmUpAllocs` در ‏`StopLive()`.
2. **حسابرسی کامل هرم ۱۰-سطحی ‏`M6` و ‏`GapLedger` (‏`SimdEnvelopePyramid.cs`، ‏`PlanarAcquisitionStore.cs` و ‏`OscilloscopeWindow.xaml.cs`):**
   - افزوده شدن ‏`LevelCapacity` و ‏`LevelShift` روی ‏`SimdEnvelopePyramid` و متد ‏`AuditPyramidCompleteness(maxChecksPerLevel)` روی ‏`PlanarAcquisitionStore` برای بررسی وجود سطل‌های هم‌تراز در ‏`L0..L9` و انطباق پرچم ‏`HasGap` با ‏`GapLedger`.
   - کش‌کردن بررسی محدود ‏`256` سطل در هر سطح با آهنگ ۱ هرتز در ‏`OnStatusTick` و نمایش وضعیت در ‏`RunStateSegment()`، به‌علاوهٔ حسابرسی جامع (‏`maxChecksPerLevel = 0`) پس از پایان مصرف‌کننده در ‏`TeardownDevice` داخل لاگ ‏`Planar session retired:`.
3. **پشتیبانی ‏`DirectPlanar` از جابه‌جایی افقی و کالیبراسیون زمانی هر کانال (‏`PlanarDisplayFrameBuilder.cs`، ‏`NativeScopeChart.cs` و ‏`OscilloscopeWindow.xaml.cs`):**
   - انتقال ‏`lineSkews[p] = MaskScreenOffset(ch)` (مجموع ‏`XPosSeconds(ch) + _chanSkew[ch]`) به ‏`PlanarDisplayFrameBuilder.TryBuild` (اجتماع بازهٔ زمانی خام برای نقاط و ارسال مستقیم به ‏`TryFoldSynchronizedDisplayBuckets` در حالت پوش)، ‏`NativeScopeChart.TryApplyDirectPlanarStandaloneFrame` و ‏`TryGetDirectPlanarCursorValue`، بدون برهم‌زدن قانون ‏`B17` روی ‏`xOffset` و ‏`xOffsetXy`.
4. **بیدارنشدن ‏`M2 StreamPump` در حالت ‏`Hold` و ‏`Ref A` (‏`PlanarAcquisitionStore.cs` و ‏`OscilloscopeWindow.xaml.cs`):**
   - افزوده شدن ‏`TryCopyLatestContinuousCalibrated` با کنترل یکپارچگی ‏`GapLedger` و بخش‌های ‏`TimeAxis`؛ اتصال مستقیم ‏`OnRefACycle`، ‏`DrawRefA`، ‏`LifetimeSamples()` و بازترسیم خروج از ‏`Hold` به ‏`_runPlanarShadow.Store` و حذف مسدودکننده‌های ‏`_refA != null` و ‏`_displayHold` از ‏`ShouldPausePlanarCompatibilityBridgeUi` و ‏`canStartPaused`.
5. **خوانش مستقیم ‏`MeasurementSuiteWindow` از ‏`PlanarFftTap` (‏`PlanarFftTap.cs`، ‏`ScopeTapHub.cs` و ‏`MeasurementSuiteWindow.xaml.cs`):**
   - افزوده شدن ‏`TrySnapshotAtEnd` و ‏`TrySnapshotPlanarFftAtEnd` برای هم‌زمانی دقیق مرز ‏`endG` میان کانال مرجع و اصلی؛ جابه‌جایی اشتراک پنجره به ‏`ScopeTapHub.SubscribeFftSnapshot()` با حفظ بازگشت خودکار به حلقهٔ سازگاری در حالت‌های ‏Triggered، ‏Math، ‏Decimate و غیر‏RAW.
6. **خودآزمون‌های جدید:** افزوده شدن ۳ آزمون ‏Core در ‏`NextGenAnalogEngineTests` (‏`CheckStftBudgetedFeedFramesZeroAllocParity`، ‏`CheckM6PyramidCompletenessAndContinuousTailCopy` و ‏`CheckPlanarDisplayFrameBuilderSkewAndExactEndFftTap`) و ۲ آزمون ‏STA در ‏`NativeChartingTests` (‏`DirectPlanarLineSkewAndXPosRendering` و ‏`ScopeTapHubFftSnapshotMeasurementSuiteParity`)؛ در انتظار بیلد و راستی‌آزمایی سخت‌افزاری روی ویندوز.


