# واحد B — منابع، فرانت‌اند، ADC و مسیر عمودی

**دامنه:** ۳۸ متد / ۱٬۲۱۷ خط. مسیر از ADC خام روی سیم تا ولت روی شیشه.

**قانون این کارت:** هر حکم باید نام فایل و شمارهٔ خط امروز را داشته باشد.
شماره‌ها بین پیام‌ها جابه‌جا می‌شوند؛ از `classify.py --tsv` بگیرید، نه از
حافظه.

---

## جدول احکام

| # | خط | چه چیزی | حکم | چرا | چه چیزی این را تأیید می‌کند |
|---|----|---------|-----|-----|------------------------------|
| B-01 | 8543 | **`ApplyChannelFrontEnd` و اشتراک state فیلتر با drain worker.** این متد `_chanCfg[ch]` را `Prime` و `Process` و `RestoreFilterState` می‌کند، و `ScopeChannel.Process` در کامنت خودش می‌گوید «this does not synchronize two simultaneous Process calls». اگر drain worker هم‌زمان روی همان `_chanCfg[ch]` بکشد، هر دو یک state مشترک را خراب می‌کنند. **بررسی شد: اتفاق نمی‌افتد.** `SpawnDrainWorker()` فقط در `StartRolling` صدا زده می‌شود؛ `StartTriggered` هیچ drain worker ندارد. سه فراخوان `ApplyChannelFrontEnd` همه در مسیر triggered‌اند. پس دو نویسنده هرگز هم‌زمان نیستند. | OK | هیچ drain worker در triggered mode وجود ندارد | شمارش: `SpawnDrainWorker` فقط L6061 (در `StartRolling`)، صفر در `StartTriggered` |
| B-02 | 8543 | **`Process(window)` مقدار برگشتی‌اش دور ریخته می‌شود.** آیا فیلتر اصلاً اعمال می‌شود؟ کامنت می‌گوید «in place: the window IS the coupled record now». اگر `Process` آرایهٔ جدید می‌ساخت، پنجره بی‌فیلتر می‌ماند و هیچ‌کس نمی‌فهمید. **بررسی شد: درست است.** `ScopeChannel.Process` روی همان `chunk[i]` می‌نویسد و همان را برمی‌گرداند. | OK | امضای `Process` و بدنه‌اش | `chunk[i] = invert ? -coupled : coupled;` — نوشتن در جای |
| B-03 | 8543 | **آیا `Prime` نمونهٔ خام می‌گیرد یا ولت مقیاس‌خورده؟** `Prime` خودش `firstRawSample * _probe * _scale + _offset` می‌زند. اگر `window` قبلاً مقیاس خورده بود، دوبار اعمال می‌شد. **بررسی شد: خام است.** `result.Windows` از `tailRings[].Snapshot().Samples` می‌آید، که از `src.Generate(want)` پر می‌شود — `ISampleSource.Generate` ولت خام BNC است، قبل از هر probe/scale. | OK | زنجیرهٔ کامل `Generate` → ring → `Windows` | `FillChunk` → `src.Generate(want)` |
| B-04 | 3646 | `AdcResolutionBits` — `{8,10,12,14,16}` با fallback ۱۶. `Math.Max`-style گارد برای index بیرون بُرد | OK | — | خواندن |
| B-05 | 3681 | `AdcResolutionPending` — `_running` را گارد می‌کند و مقایسه با `_runResolutionBits` | OK | — | خواندن |
| B-06 | 3729 | `HasKnownH743` — `board != null &&` قبل از خواندن `Capabilities` | OK | — | خواندن |
| B-07 | 3735 | `HasUsableSampleTimeControl` — **درست بالای** `board != null` را چک می‌کند؛ `SampleTimeControlSupported != false` یعنی «پشتیبانی‌نشده یا نامعلوم» هر دو رد می‌شوند — محافظه‌کارانه و درست | OK | — | خواندن |
| B-08 | 3742 | `AdcSampleTimeX10` — `AutoCyclesX10` می‌تواند `ArgumentOutOfRangeException` بدهد برای نرخ نامعتبر. **بررسی شد: ممکن نیست.** `Math.Max(3700.0, SelectedSampleRate())` و `SelectedSampleRate()` خودش `_rateHz > 0 ? _rateHz : 1e6` است — NaN هم رد می‌شود | OK | — | خواندن هر دو تابع |

---

## آنچه هنوز خوانده نشده (در همین واحد)

- `TryBuildSources` — **۵۶۱ خط**، بزرگ‌ترین متد واحد B و جایی که سیم‌کشی
  کانال‌ها واقعاً اتفاق می‌افتد.
- `ApplyGraticule` (۳۳)، `ApplyPageAnchor` (۴۰)، `SyncSampleTimeUi` (۵۵)،
  `UpdateCouplingUnit` (۵۵)، `UpdateSampleTimeHint` (۲۸)،
  `CurrentAdcSiliconCeilingHz` (۲۴)، `SetSampleRate` (۲۷)،
  `TryCurrentLinearQuantity` (۱۷)، `TransferPending` (۱۶)،
  `CurrentStartRateCeilingHz` (۱۳)، `FormatPackedWireStatus` (۱۱)،
  `SetRateDial` (۱۷)، `OnRateDialChanged` (۱۱)، `MapWireFamily` (۱۶)،
  `BuildTapProvenance` (۱۸)، `MeasurementRateHz` (۱۹)،
  `ActiveChannelUnits` (۱۰)، `SelectedTransferK` (۶)،
  `SelectedTransferMode` (۱۰)، `ConfirmedPackedWireHint` (۷)،
  `RetainedTriggeredGridRate` (۵)، `StaticWindowRateHz` (۶)،
  `AcquiredRateHz` (۴)، `ActiveTransportLinkBudgetBps` (۷)،
  `FirstEnabledChannel` (۸)، `OnSincChanged` (۱۱)،
  `ReapplyDacHardwareAsync` (۳۳)، `SyncExpertAdcPacingUi` (۳۵)،
  `PersistAdcPacingSetting` (۱۰).
