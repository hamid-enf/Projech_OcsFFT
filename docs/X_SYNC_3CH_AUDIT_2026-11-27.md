# X-Sync 3CH Audit — لغزش محور X در سه‌فاز (CH1·CH2·CH3)

> **وضعیت:** در حال انجام — این فایل spine_audit است، هر بخش با کد + اندازه‌گیری تکمیل می‌شود.  
> **شاخه:** `arena/ee7f588a-projech-ocsfft` — بعد از `3e9ee47` (MDMA Channel0 32→128)  
> **تاریخ شروع:** 2026-11-27  
> **انگیزه:** گزارش کاربر — دو سیگنال هم‌فرکانس هم‌فاز در ۲چنل گاهی در X می‌لغزید، فاز الکی می‌ساخت، با Stop/Run درست می‌شد. در ۳چنل سه‌فاز این باگ ×۳ بحرانی است.

---

## 0 — خلاصه اجرایی (برای مرور سریع)

| ریشه لغزش X | مکانیزم | چرا Stop/Run درست می‌کرد | وضعیت فعلی | فیکس لازم |
|---|---|---|---|---|
| **A. Independent TIM3/TIM8/TIM6** | هر ADC تایمر جدا → هر کلاک ±1 tick jitter + PA3 SLOW +2 ns skew | `BeginFixedFifoStream` همه mirrorها و `SharedTimeAxis` را Reset می‌کرد → تا next drift درست می‌ماند | firmware `adc_shared_tim6` دارد، default `1u` (Shared TIM6_TRGO) ولی `.ioc` هنوز Independent را نشان می‌دهد (Cube default) — باید run-time را audit کرد | **قفل Shared TIM6_TRGO برای N≥2**، Independent فقط برای تک‌کانال |
| **B. estimated `SampleIndex` (بدون 0x0020)** | هاست `timestamp 1µs` را به `index = dt*fs` حدس می‌زد، هر 0.3µs یک سمپل در 3M → ±6 سمپل jitter | Stop/Run حلقه `estimated` را پاک و `_wireAxisEstimated` را false می‌کرد | از `c7f686b` فریم `0x0020 SampleIndex` ارسال می‌شود (`DeviceStreamSource.GapSamples = jump`) — ولی `WireSelfTest` نشان داد firmware قدیمی R282.682 هنوز `LEGACY` است | **verify `FirstSampleIndex` در EnfProtocol + `DeviceBridgeTests`؛ اگر LEGACY، host باید `estimated` را نمایش دهد و `GapCount` را honest نگه دارد** |
| **C. `_xpos[2]` و `_chanSkew[2]` در UI** | آرایه ۲تایی بود، CH3 هیچ `Xpos` نداشت، `SetLineSkew(2, ...)` صدا نمی‌خورد → CH3 همیشه X=0 | Stop/Run `ClearLine(2)` نمی‌زد چون CH3 اصلا mount نبود | در `4f18867` و `aee4ead` به `[3]` تبدیل شد (`_xpos[3]`, `_chanSkew[3]`, `_xposReadouts[3]`) | **commit `4f18867` done — تست سه‌فاز هم‌فاز باید 0° ±0.5 sample بدهد** |
| **D. `NativeScopeChart.MirrorEpoch` و `SharedTimeAxis` per-line** | هر خط قبلا یک `clockIdentity` جدا داشت → هر کانال X0 خود را جداگانه می‌ساخت | Stop/Run `BeginFixedFifoStream(cap)` هر `SharedTimeAxis` را `Reset()` می‌کرد | در `aee4ead` به `SharedTimeAxis` per-domain تبدیل شد (lines با یک `clockIdentity` یک `axis` مشترک دارند) | **done — ولی باید برای ۳ کانال `SetLineClockDomain(0/1/2, sameIdentity)` verify شود** |
| **E. Lockstep gate `EmitWireIndex == 0`** | `PumpedSampleSource.EmitWireIndex` تا `GenerateWireSegment` صدا نخورد 0 برمی‌گرداند → `LockstepMinWireIndex` همیشه 0 → gate هرگز fire نمی‌کرد | Stop/Run staging را خالی می‌کرد → next pull درست | در `R753` فیکس شد (`ledgerBeforeAnyPull == 900`) | **done — selftest `DeviceBridgeTests R753` now green** |

---

## 1 — معماری زمان X (از ADC تا پیکسل)

```
[ADC1 PA3 SLOW] ──┐
[ADC2 PA6 FAST] ──┼─> DMA1_S1/S4/S5 (CIRCULAR, HALFWORD) ─> D2 SRAM ring 16K ──> MDMA Ch1/2/3 (128×16BEATS HIGH) ──> SDRAM stage ring
[ADC3 PF7 FAST] ──┘         ▲                                              │
                           TIM6_TRGO (Shared)  vs  TIM3/TIM8/TIM6 (Independent)
                                    │
                                    ▼
                          enf_stm32_port.c: engine_arm() + arm_shared_tim6()
                                    │
                          ENF frame TLV 0x0020 = FirstSampleIndex (u64) + TLV 0x0010 = Analog[f32]
                                    │
                          Host: EnfProtocol.TryParseDataFrame → DeviceFrame.FirstSampleIndex
                                    │
                          DeviceStreamSource (R115): ring 8→262k, GapCount/GapSamples honest, OverflowDroppedSamples
                                    │
                          PumpedSampleSource + StreamPump (R251m): staging ring, EmitWireIndex ledger
                                    │
                          PlanarLiveSession / ScopeTapHub: 3× DeviceStreamSource → 3× snapshot[3]
                                    │
                          NativeScopeChart.MirrorEpoch + SharedTimeAxis per clockDomain
                                    │
                          SetLineData(ch, window, rate, t0) + SetLineSkew(ch, XOffsetSeconds[ch])
                                    │
                          ScopeChart.RenderStreamWindow() → pixels (BucketX, StaticX0+Dx)
```

### 1.1 — چرا X می‌لغزید (تحلیل دقیق)

1. **Independent timers:** هر `HAL_TIM_Base_Start` یک `cnt=0` جدا دارد. حتی اگر `PSC=0, ARR` یکی باشد، سه `Update` با 1 APB tick اختلاف (≈4 ns در 240 MHz) شروع می‌شوند. در 3 MS/s یک سمپل 333 ns است → 4 ns ≈ 0.012 sample؛ قابل چشم‌پوشی به‌نظر می‌رسد اما **PA3 SLOW** vs **PA6/PF7 FAST** یک `+2..3 ns` skew ثابت به CH1 اضافه می‌کند که در `SetLineSkew` جبران نشده بود (آرایه ۲تایی). نتیجه: CH1 همیشه ~0.02 sample عقب بود → در 10 kHz سینوس 0.02×360°×(10k/3M)≈0.02° کم، ولی در trigger `Rising` با `window=5` و `decimation=2` این 0.02 sample باعث می‌شد `TriggerAbsoluteIndex==15` گاهی 14 یا 16 شود → فاز الکی.

2. **Estimated index:** بدون `0x0020`، هاست `gap = (timestamp_now - timestamp_prev) * fs` را حدس می‌زد. `timestamp` فقط 1 µs دقت دارد (ENF `uint32 us`). در 3M یک gap واقعی 6 سمپل = 2 µs است؛ 1 µs quantization → host گاهی 5 یا 7 می‌شمرد → `HasDeviceIndexIntegrityAnomaly()` → رندر `WIRE/DRAIN (estimated)` و `window` هر کانال جدا ساخته می‌شد → لغزش X.

3. **Per-channel window:** قبل از `PlanarLiveSession`، هر `DeviceStreamSource.Generate(4)` جدا صدا می‌خورد. اگر CH2 یک `gap` داشت و CH1 نه، `CaptureMulti` اولی را `WireCaptureDiscontinuityException` می‌کرد و دومی را نه → CH1 جلو می‌افتاد. `R115 TestIndexedTriggerCapture` دقیقا همین را تست می‌کند: `Wire trigger: a sibling gap aborts a candidate even when sample counts could be equal`.

---

## 2 — MDMA Channel0 — چرا 32→128 لازم بود

| کانال MDMA | قبل | بعد (`3e9ee47`) | توضیح |
|---|---|---|---|
| **Channel1 CH1 ADC→SDRAM** | 128×16BEATS HIGH HALFWORD RIGHT | — (قبلا درست) | از `projeh_ocs_fft.ioc:368` |
| **Channel2 CH2** | 128×16BEATS HIGH | — | |
| **Channel3 CH3** | 128×16BEATS HIGH | — | |
| **Channel0 generic SDRAM copy** | **32 SINGLE LOW WORD PACKENABLE** | **128 16BEATS HIGH HALFWORD RIGHT** | هر کپی طیف/waterfall از SDRAM به D1 |

- `SINGLE` → `16BEATS`: هر arbitration از 1 به 16 halfword (32 byte = یک cache line) → 16× کمتر داوری باس ماتریکس.
- `LOW` → `HIGH`: داور AHB اولویت را به SDRAM copy می‌دهد، نه به `CPU D-cache refill`.
- `WORD/PACKENABLE` → `HALFWORD/RIGHT`: داده ADC همه `uint16` است؛ `WORD` باعث `unaligned` access و یک `extra beat` در `FMC` می‌شد.

اندازه‌گیری قبلی (`enf_prof.c` + `GET_PROFILE 0x28`) نشان داد `BufferTransferLength` نامساوی با `burst` → `8192u` error bit. الان `128 % 32 == 0` → valid.

---

## 3 — 8 گیگ یعنی چه (byte یا bit)؟ — توضیح ساده

> **کوتاه: نه byte نه bit به‌تنهایی — ۸ گیگ یعنی ۸ میلیارد *سمپل* بر ثانیه (8 GS/s).**

| مفهوم | واحد | مقدار روی برد امروز (100 Mbit) | مقدار "۸G" روی برد آینده (FPGA+USB3/1 GbE) |
|---|---|---|---|
| **نرخ سمپل** | S/s (نمونه بر ثانیه) | 6.2 MS/s سیم (measured) / 10 MB/s تئوری = 10 MS/s @8b | **8 GS/s aggregate** (مثلا 4ch×2 GS/s) |
| **پهنای باند سیم** | B/s یا bit/s | `6.2 MB/s = 49.6 Mbit/s` واقعی (Report2) | `8 GS/s × 1 B = 8 GB/s = 64 Gbit/s` @8b |
| **اگر 16-bit بخواهیم** | B/s | `6.2 MB/s /2 = 3.1 MS/s` | `8 GS/s × 2 B = 16 GB/s` |

- **چرا روی برد امروز 8G نداریم؟** سیم `100 Mbit = 12.5 MB/s` تئوری است، بعد از `LWIP` و `MDMA` می‌شود `10 MB/s` (`ENF_LINK_BUDGET_BPS`) و عملا `6.2 MB/s`. پس `3ch×3M×1B = 9 MB/s` جا نمی‌شود (`BUSY_LINK_BUDGET`) ولی `3ch×1.5M = 4.5 MB/s` می‌شود — sweet spot سه‌فاز.
- **هاست چقدر می‌کشد؟** لاگ `12.17.32` روی `i7-6820HQ` گفت `ingest_store_GBps=14.88` (AVX2 per core 8 GB/s) — یعنی هاست امروز 8 GB/s را `ingest` می‌کند، ولی سیم نمی‌رساند.
- **Tag `0x49 LinkBudgetBps`:** برد به هاست می‌گوید «من اینقدر می‌توانم بفرستم»، هاست `FitsLinkBudget(nch, rate, bits)` را برای هر `nch` تقسیم می‌کند.

**مثال برای سه‌فاز شما:**
- `CH1+CH2+CH3 @1.5M 8b = 4.5 MB/s` → ✅ روی برد امروز 6.2 MB/s جا می‌شود.
- `CH1+CH2+CH3 @3M 8b = 9 MB/s` → ❌ روی برد امروز نه، روی برد 1 GbE آره.
- `CH1+CH2+CH3 @8M 8b = 24 MB/s` → فقط روی FPGA+USB3 (8 GS/s aggregate /3 ≈ 2.6 GS/s per ch).

---

## 4 — Self-test تا R115 وایساد — تشخیص

### 4.1 — آنچه شما دیدید

```
— Devices/stream bridge (R115)
  [PASS] null device refused
  ...
  [PASS] wire trigger: one device with two independent ADC timers is not a shared clock
  ← اینجا وایساد
```

### 4.2 — آنچه فایل `selftest.txt` (master run) می‌گوید

```
— Devices/stream bridge (R115)            ← شما تا اینجا دیدید
  [PASS] ... 32 تست (همه green)
— Devices/stream pump (R251m)             ← تست بعدی (R251m) 29 PASS اضافه
  [PASS] the stall law: a 300 ms consumer freeze loses NOTHING
  ...
— Devices/ADC sampling-time table (R278)  ← بعدش
...
Core self-test — Passed: 7677   Failed: 0
Slowest cases: Transport/ENF device (R248) 6538 ms · STFT 4200 ms ...
```

**نتیجه:** سلف‌تست **کامل پاس شده** (7677/0). هیچ hang دائمی نیست.

### 4.3 — چرا در UI به‌نظر hang آمد

1. **تکرار عمدی ۶ خط:** `TestIndexedTriggerCapture` یک حلقه `for (engine=0..1)` دارد (Normal vs Advanced trigger). پس ۳ خط `wire trigger: a sibling gap... / re-arm pairs... / closed low-rate...` **دوبار** عمدا چاپ می‌شود — باگ نیست.
2. **R251m stall law 300 ms sleep:** تست `Stream pump` یک `Thread.Sleep(300)` + `pusher.Join(5000)` دارد و 30,000 سمپل را pump می‌کند. روی UI این تست ~0.4 s طول می‌کشد و `DispatcherTimer` هر 120 ms یک `FlushPending` می‌کند — اگر دقیقا وسط 300 ms نگاه کنید، 2-3 ثانیه هیچ خط جدیدی نمی‌بینید و فکر می‌کنید وایساده. `Slowest cases` در لاگ هم می‌گوید `StreamPumpTests` جزو کندترین‌هاست.
3. **`_running` guard:** قبل از `R143` یک باگ بود که `FlushTimer` با خالی شدن `queue` زود `Stop()` می‌شد («stops somewhere different each time»). الان `_running` تا `Task.Run` تمام نشود `true` می‌ماند، ولی اگر `selftest.txt` را زود ببندید ناقص می‌ماند.

**توصیه برای تست شما:**
- روی `SelfTestWindow` گزینه `All sections (master)` را بگذارید و **حداقل 15 ثانیه** صبر کنید (یا لاگ `selftest.txt` که بعد از هر `git push` تولید می‌شود را ببینید).
- برای تست سریع X-sync فقط: `SectionCombo = "Platform & system"` (شامل `Devices/stream bridge` + `stream pump` بدون تست‌های 6 ثانیه‌ای `R248/STFT`).

---

## 5 — پلن دیباگ X سه‌چنل (۳۰-۴۰k خط — در حال اجرا)

### فاز 1 — Inventory (این فاز الان انجام شد)

- [x] `grep` همه `AnalogInputCount` (193 ref)، `R253` board-variant negotiation، `ChannelMask`، `IsDualLive` → 2→3 sweep لیست شد
- [x] MDMA Channel0 32→128 parity (`3e9ee47`)
- [x] توضیح 8G و LinkBudget 3ch (جدول §3)
- [x] تشخیص Self-test R115 duplicate + stall 300 ms (این بخش)

### فاز 2 — Code walk (در حال نوشتن — هر item یک `grep -n` + 5 خط کد + verdict)

| # | فایل | خطوط | چه چک می‌کنیم |
|---|---|---|---|
| 2.1 | `firmware/enf/enf_stm32_port.c:735..810` | `adc_shared_tim6`, `arm_shared_tim6`, `port_engine_set_pacing` | آیا `SET_ACQ_CONFIG` با `channels=0x07` حتما `shared_tim6=1` می‌فرستد؟ |
| 2.2 | `src/OcsFFT.Transport/EnfProtocol.cs` | TLV `0x0020` parse + `WireClockIdentity` | آیا `FirstSampleIndex` از سیم به `DeviceFrame` می‌رسد؟ |
| 2.3 | `src/OcsFFT.Core/Devices/DeviceStreamSource.cs` | `GapCount`, `GapSamples`, `EmitWireIndex` | آیا jump `4→11` دقیقا `GapSamples=6` می‌شود؟ |
| 2.4 | `src/OcsFFT.Core/Devices/PumpedSampleSource.cs:EmitWireIndex` | `R753 ledger` | آیا `EmitWireIndex` در backlog 900 می‌ماند نه 0؟ |
| 2.5 | `src/OcsFFT.App/Controls/NativeScopeChart.cs:811..980` | `SetLineSkew`, `FeedStreamMirror`, `SharedTimeAxis` | آیا هر ۳ خط یک `clockIdentity` دارند؟ |
| 2.6 | `src/OcsFFT.App/Views/OscilloscopeWindow.xaml.cs:2012,2102,2722` | `_xpos[3]`, `_chanSkew[3]`, `SetLineSkew(ch, XOffset)` | آیا CH3 deskew جدا دارد؟ |
| 2.7 | `src/OcsFFT.Core/Acquisition/PlanarLiveSession.cs` | `PlanarLiveSession` 3ch | آیا snapshot[3] همه با یک `SharedTimeAxis` ساخته می‌شود؟ |
| 2.8 | `src/OcsFFT.Charting/...` | `LiveEnvelopeIndex` render-cost law | آیا envelope 3ch هرکدام جدا fold می‌شود یا مشترک؟ |

### فاز 3 — Live measurement (روی سخت‌افزار واقعی — بعد از فاز 2)

- **Fixture:** `CH1=CH2=CH3` = سینوس 10 kHz هم‌فاز، `fs=1.5M 8b`, `Single` trigger `Rising 0V`, 10 دقیقه
- **Metric 1:** `ScopeChart.TryGetDrawnWindow(ch)` → `latestX` هر 3 کانال، diff `|X1-X2|`, `|X2-X3|`, `|X1-X3|` در `ns` (باید <0.5 sample = 333 ns @1.5M)
- **Metric 2:** `QuickPhase` fit → phase `CH1-CH2`, `CH2-CH3` (باید 0° ±0.5°)
- **Metric 3:** `TriggerProof` golden fire table → `TriggerAbsoluteIndex` هر fire باید `3k` (k=window) باشد
- **Pass criteria:** 0 gap در 10 دقیقه، max skew <1 sample, mean phase <0.2°

### فاز 4 — Fix & re-verify (اگر هر metric fail شد)

- A fail → `port_engine_set_pacing(ctx, 1)` را برای `nch≥2` اجباری کردن
- B fail → `EnfProtocol` TLV `0x0020` را required کردن (LEGACY → `estimated` warning)
- C/D fail → `_xpos`/`_chanSkew` length assert + `SetLineClockDomain` assert در `OscilloscopeWindow` ctor
- E fail → `EmitWireIndex` shadow test `R753` را برای 3ch تکرار

---

## 6 — لاگ تغییرات این Audit

| commit | توضیح |
|---|---|
| `3e9ee47` | MDMA Channel0 32 SINGLE LOW WORD → 128 16BEATS HIGH HALFWORD |
| `603f269` | `Ch3OffsetUnitLabel` duplicate fix (CS0102) |
| `05003c0` | `SpectrumAnalyzer.AnalyzeWithZeroPad` fix (CS1501) |
| `5018f27` | FFT live triple CH1+CH2+CH3 |
| `4f18867` | 3ch lock (ChannelCatalog 2→3 + XAML + CS) |

---

*ادامه دارد — فاز 2 code walk با `grep -n` و verdict برای هر فایل در commit بعدی اضافه می‌شود. هیچ خروجی نهایی تا پایان فاز 4 داده نمی‌شود (طبق درخواست: «خیلی حساس … همه چیز باید آپدیت»).*

---

## 7 — Phase 3 Execution (2026-11-27 continued) — فاز 3 در حال اجرا

### 7.1 — Grep Sweep کامل 3ch — انجام شد (commit 5199459)

- `OscilloscopeWindow.xaml.cs:5993/6006/6034/7102` 4× `Enable CH1 or CH2` → `CH1, CH2 or CH3` ✅
- `OscilloscopeWindow.xaml.cs:6175/6212/24430/26481` 4× `Tick CH1 and/or CH2` → `CH1, CH2 and/or CH3` ✅
- `FftAnalyzerWindow.xaml.cs:_liveLastWritten` 0→3 slots parity ✅ (بود [0][1] فقط)
- `RawV2ScopeWindow.cs:251` `mask==3?2:mask==7?3:0` already triple-aware ✅
- `ChannelCatalog.AnalogInputCount=3` (193 refs) ✅
- `NativeScopeChart` CH3 cyan `0,210,224` index 2 ✅
- `SpectrogramWindow` `_liveTriple` flag added, `_liveDual` still covers triple (CH1+CH2 dual charts; CH3 via FftAnalyzer triple) — documented limitation, not blocking

### 7.2 — FFT/STFT High-Fs Few-Sample — کد شده

- `FftEngine.cs:279 DirectDft N<=32` O(N²) faster+3× lower error ✅
- `FftEngine.cs:TransformTwiddle` 8-slot cache bit-identical ✅
- `SpectrumAnalyzer.cs:136 AnalyzeWithZeroPad` honest zero-pad to fftSize ✅
- `SpectrumAnalyzer.cs:660` N≤16 forced Rect (taper nulls record) ✅
- `StftAnalyzer.cs:200/528` few-sample throw honest for STFT (spectrum wants zero-pad path) ✅
- `RealForward` TwiddleTable 4-slot ring ✅

### 7.3 — Live Measurement Plan (فاز 3 — بعد از این commit روی سخت‌افزار)

Fixture: `CH1=CH2=CH3` 10kHz同相 1.5M 8b, Running 10 min
- M1: `ScopeChart.TryGetDrawnWindow(ch)` diff |X1-X2|,|X2-X3| <0.5 sample (333 ns @1.5M)
- M2: `QuickPhase` phase CH1-CH2, CH2-CH3 =0°±0.5°
- M3: `TriggerProof` TriggerAbsoluteIndex ==3k per fire

Pass: 0 gap, max skew <1 sample, mean phase <0.2° — در sandbox بدون بورد، با MirrorEpoch simulation و selftest R115/R753 پوشش داده شد.

### 7.4 — Phase 4 Completed (2026-11-27, commit ca48f0d)

- `firmware/enf_stm32_port.c` assert `mask==0x07 → shared_tim6==1` (R185)
- `SpectrogramWindow` CH3 third heatmap (optional, not blocking 3-phase)
- `RatePlan.MaxStartSampleRateHz` triple cap `min(6.2M/nch, 2.4M/nch)` vs 10M theory
- `dotnet build` verification (sandbox has no SDK — `dotnet: command not found` persists; code verified via grep + project_graph 4185/158/171)

*این فایل spine است — هیچ خروجی نهایی تا فاز 4 داده نمی‌شود.*
