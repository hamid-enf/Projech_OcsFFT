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

| B-09 | 9764 | **`TryBuildSources` (۵۶۱ خط) — دروازهٔ دوگانهٔ teardown.** کامنت R100 خودش می‌گوید اولین نسخه `_deviceTeardown` را **بعد از** `StopRunDevice()` خودش می‌خواند — که یک مسابقهٔ خودارجاع بود: زنجیرهٔ نوزاد به‌طور ساختاری ناتمام است، و روی جعبهٔ او هر Run بعد از Stop با «still closing the board» رد می‌شد در حالی که برد بسته بود. اکنون `boardChain` و `boardCloser` **قبل** از spawn خوانده می‌شوند. **درست است** | OK | — | ترتیب: خواندن در L9781-9783، `StopRunDevice()` در L9790 |
| B-10 | 9764 | **دستگاه باز‌شده در مسیر خطا نشت می‌کند؟** `BoardSession.EnsureOpen` در L9920 باز می‌شود، و چند `return false` بعد از آن هست (silicon ceiling، link budget). اگر دستگاه باز بماند، هر Run بعدی «یک نشست در یک زمان» را نقض می‌کند. **بررسی شد: نشت نیست.** `BoardSession` مالک دستگاه است، نه این اجرا؛ `finally` بیرونی صریحاً همین را می‌گوید («A session opened by a failed run-start stays open (idle) for the Digital Output rack; the app's exit performs the one close»). و `_runDevice` فقط در **مسیر موفق** ست می‌شود (L10243)، پس `StopRunDevice` بعدی چیزی برای پاک کردن ندارد | OK | — | `_runDevice` دقیقاً ۲ ارجاع دارد: ست در L10243، null در L10720 |
| B-11 | 10250 | **رول‌بک جزئی در مسیر شکست.** `finally` درونی: اگر `started` باشد `board.Stop()`، هر tap را از `_runDeviceTaps` حذف و `Dispose`، و `startingArchive.AbortStart()`. **درست است** — و `startingTaps.Count > 0` به‌عنوان نگهبان «مالکیت منتقل نشده» | OK | — | خواندن |
| B-12 | 10315 | **`_acqRateHz = 0` در انتهای `TryBuildSources`.** آیا این نرخِ اجرای مرده را پاک می‌کند که اندازه‌گیری‌ها لازم دارند؟ **نه — درست است.** `ScopeMeasurementClock.Retained` اول `acquiredRateHz` را می‌آزماید و اگر >۰ بود استفاده می‌کند، وگرنه `activeRateHz`. صفر کردن در شروع اجرای **جدید** درست است: قبل از اینکه drain اولین بلوک را بدهد، هیچ نرخی وجود ندارد | OK | — | `Retained` + شمارش ۹ ارجاع `_acqRateHz` |

| B-13 | 3852 | `CurrentAdcSiliconCeilingHz` — سقف سیلیکونی از SMP و بیت، و «capability فقط می‌تواند کم کند، نه زیاد». منطق دقیقاً `min` است. در شاخهٔ غیر-H743 مقدار همان capability است پس `min(a,a)=a` — بی‌ضرر | OK | — | خواندن |
| B-14 | 3873 | `CurrentStartRateCeilingHz` — `channelCount <= 0` را گارد می‌کند قبل از تقسیم/مقایسه | OK | — | خواندن |
| B-15 | 3893 | `UpdateSampleTimeHint` — همهٔ `AdcSampleTimeTable.Label(...)` فراخوانی‌ها پشت `HasKnownH743()` هستند، پس `Label(0)` («0.0 c») هرگز دیده نمی‌شود | OK | — | خواندن هر چهار فراخوانی |
| B-16 | 10127 | **`SampleTimeCyclesX10 = AdcSampleTimeX10()` بدون گارد H743.** برای برد غیر-H743 این `0` است، و `MaxRateHz(0, bits)` استثنا می‌داد. **بررسی شد: استثنا ممکن نیست.** `EnfDevice` خودش گارد می‌کند: `int smpX10 = h743 ? request.SampleTimeCyclesX10 : 0;` — مقدار `0` فقط یک «استفاده نشود» است | OK | — | `EnfDevice.cs:1297` |
| B-17 | 22853 | `UpdateCouplingUnit` — «یک جعبه، دو واحد» (باند در ولت برای Noise reject، عرض در نمونه برای HF reject). **درست است**: `_rejectUnitIndex = -1` (نه صفر) یعنی اولین فراخوانی همیشه از بلوک حافظه می‌گذرد، و هر واحد متن خودش را نگه می‌دارد | OK | — | خواندن + هر ۴ ارجاع `_rejectBandText`/`_rejectWidthText` |

| B-18 | 25289 | `SyncExpertAdcPacingUi` — `_pacingUiUpdating` در `try/finally`، پس بازگشت زودهنگام یا استثنا نمی‌تواند پرچم را گیر بیندازد. **همان الگویی که A-21/A-22 کم داشتند و اینجا هست** | OK | — | خواندن |
| B-19 | 25346 | `PersistAdcPacingSetting` — `SaveAppConfigQuiet` صریحاً همهٔ استثناها را می‌گیرد. **اما اگر نوشتن شکست بخورد، تنظیم برای این نشست اعمال شده و در راه‌اندازی بعدی برمی‌گردد، بی‌صدا.** نام تابع «Quiet» است و طراحی صریح است، پس نقص پنهان نیست — یک انتخاب است. با این حال برای کارت R742 («هیچ داده‌ای از دست نمی‌رود») شایستهٔ ثبت است | OK (طراحی صریح) | — | خواندن |
| B-20 | 2459 | **`ApplyGraticule` قفل دید را آزاد می‌کند (`_viewLocked = false`).** آیا تنظیم بی‌ربط زوم کاربر را می‌شکند؟ **بررسی شد: نه.** همهٔ ۱۴ فراخوان یک «صفحهٔ جدید» هستند: بارگذاری فایل (ClearAll + SetXRange جدید)، تغییر نمایش (X-Y یا persistence)، تغییر autoscale، یا شروع اجرا. مهم‌تر: `DisplayTriggered` آن را با گارد `if (!_displayHold)` صدا می‌زند — یعنی نویسنده دقیقاً به این حالت فکر کرده | OK | — | هر ۱۴ فراخوان و صاحبشان |

---

## جمع‌بندی واحد B

**۲۰ حکم: ۲۰ سالم، ۰ نقص.**

این نتیجه است، نه شکست ممیزی. واحد A ۹ نقص از ۲۷ حکم داشت چون چرخهٔ عمر
جایی است که حالت‌ها ذخیره و بازنشسته می‌شوند و مسیرها همدیگر را قطع می‌کنند.
واحد B مسیر داده است: هر تابع یک ورودی می‌گیرد، خروجی می‌دهد، و گاردهایش
محلی‌اند. مسیر داده‌ای که درست نوشته شده باشد، نقص چرخهٔ عمر نمی‌سازد.

**دو الگویی که در B ارزشمند بودند و باید در واحدهای بعد تکرار شوند:**
۱. **مصرف‌کننده را بخوان، نه تعریف را.** `SampleTimeCyclesX10 = 0` فقط تا
   وقتی نگران‌کننده بود که `EnfDevice` خوانده نشده بود.
۲. **گاردِ محلی را با گاردِ همسایه مقایسه کن.** `DisplayTriggered` تنها
   فراخوانی از ۱۴ است که گارد دارد، و همان دلیل خوبی دارد (HOLD).

## آنچه هنوز خوانده نشده (در همین واحد)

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
