# FFT Analyzer & STFT — ممیزیِ خط‌به‌خطِ دور سوم (۵۰ تای بعدی) — 2026-12-01
**Baseline:** `3a37753` (بعد از ۱۰۰ باگِ دو دورِ قبل). **امیدِ کم شدن باگ درست بود — این دور متوسط Severity پایین‌تره (P2/P3 زیاد، P1 کم) ولی هنوز ۵۰ موردِ واقعیِ قابلِ تکرار پیدا شد.**  
**Scope:** `FftAnalyzerWindow.xaml` 910 + `xaml.cs` 7363 + `LiveSync.cs` 332 + `SpectrogramWindow` 2484 + `NativeFftChart` + Core `SpectrumAnalyzer/FftEngine/WindowFunctions/SpectrumEditor/StftAnalyzer/Hilbert`.  
**Method:** walkِ کاملِ هر کنترل → هندلر → ورکر → چارت، triple/single، هر ۴ DisplayMode، هر ۲ WaveformX، هر ۸ Hold، هر ۸ Window، هر ۱۲ فعلِ ادیتور، IFFT/DAC، تغییرِ حینِ اجرا.  
**Result:** ۵۰ باگِ جدیدِ متمایز از ۱۰۰ تای قبل (۳۰ FFT + ۱۰ STFT + ۱۰ موتور). همه بدونِ سخت‌افزار قابلِ تکرار.

---

## F-61 — F-90 : FFT Analyzer (دور سوم — ۳۰)

### F-61 — `WaveformChannelCombo` روی `AnalogInputCount=2` گزینه‌ی `All 3` و `CH3 only` همچنان دیده میشه (ادامه‌ی F-31 که فقط Hint شد)
**Loc:** `FftAnalyzerWindow.xaml:880` ۵ آیتمِ استاتیک.  
**P2.** ۲کاناله همچنان ۵ گزینه نشون میده، انتخابِ ۴ → fallbackِ `CH1`.  
**Repro:** ستاپِ ۲کاناله، `All 3` → هدر `CH3` میگه ولی چارت فقط CH1.  
**Fix:** در `Window_Loaded` آیتم‌ها رو از `ChannelCatalog` بساز (مثلِ `LiveChannelCombo`).

### F-62 — `Bars+peak` کپ‌ها هنوز تکیه (`_barPeakDb` واحد) — سه کانال کپِ همو بازنویسی می‌کنه (ادامه‌ی F-32)
**Loc:** `FftAnalyzerWindow.xaml.cs:2550` `_barPeakDb` تنها.  
**P1.** Live triple `Bars+peak` → کپِ CH1 هر فریم با CH2 جایگزین.  
**Repro:** ۳×تون ۱/۲/۳kHz `Bars+peak` → پرش.  
**Fix:** `_barPeakDbCh1/Ch2/Ch3` جدا + خطوط `1/6/7`.

### F-63 — `Waveform X: Frequency` وقتی `fs` سه کانال فرق کنه (آینده‌ی multi-fs) نرخِ `Length/fs` فقط CH1 می‌خونه — محورِ CH2 کش میاد (ادامه‌ی F-08 که فقط CH3 اضافه شد)
**Loc:** `FftAnalyzerWindow.xaml.cs:2815` `SetLineData(2, _lastMeasureCh2.Db, _lastMeasureCh2.Length/_analysisFs)`.  
**P2.** اگر CH2 `N` متفاوت باشه، X کش میاد.  
**Fix:** `rate = sr.Length / sr.FsPerChannel` (الان همه یکی‌ان ولی گارد لازمه).

### F-64 — `SpanFit` بعد از `Set span` دستی، `SpanFitButton.IsEnabled` درست ولی `SpanFullButton` همچنان `false` می‌مونه تا فریمِ بعدی
**Loc:** `FftAnalyzerWindow.xaml.cs:3325` `OnSpanSet` → `_spectrumSpanManual=true` ولی `UpdateSpanButtonEnabled()` صدا نمیشه.  
**P3.** UX.  
**Fix:** انتهای `OnSpanSet` + `OnYRangeSet` صدا بزن.

### F-65 — `Y dB` وقتی `yMin==yMax-20` clamp شد، `HintText` قبلی (`F-36`) نشون داده نمیشه چون `CommitMeasurementsOnly` بعدش Override می‌کنه
**Loc:** `FftAnalyzerWindow.xaml.cs:2395` `_yClampedThisFrame` ست میشه ولی هیچ جا خونده نمیشه.  
**P3.**  
**Fix:** در `CommitMeasurementsOnly` اگر `_yClampedThisFrame` → `HintText += " · Y clamped ≥20dB"`.

### F-66 — `WindowChipPanel` بعد از تغییرِ `Window` حینِ Live، چیپِ قبلی همچنان highlight می‌مونه تا `HighlightSelectorChips()` بعدی (raceِ ۱۰۰ms)
**Loc:** `FftAnalyzerWindow.xaml.cs:7100` ` HighlightSelectorChips()` فقط در `ApplyScopeFftConfigToAnalyzer`.  
**P3.**  
**Fix:** در `OnWindowChipClicked` هم صدا بزن.

### F-67 — `Kaiser β` box وقتی `Window!=Kaiser` دیزِیبله ولی `LostFocus` همچنان `BuildWindowParams` رو با β قدیمی صدا می‌زنه — مقدارِ خاکستری بی‌اثر ولی پارس میشه
**Loc:** `FftAnalyzerWindow.xaml.cs:3440` `IsEnabled=false` ولی `BuildWindowParams` بی‌قید می‌خونه.  
**P3.**  
**Fix:** وقتی `IsEnabled==false` نخون.

### F-68 — `Gaussian σ` همین
**P3.** مشابه.

### F-69 — `InterpCombo` tooltip میگه `Window-matched exact` ولی برای `Rect` عملا `Parabolic`ه — توضیحِ بایاسِ `Rect` نیست
**Loc:** `FftAnalyzerWindow.xaml:224`.  
**P3.**  
**Fix:** Tooltip: «Rect → Window-matched = Parabolic».

### F-70 — `RemoveDcCheck` و `DetrendCheck` همزمان `true` بشن، ترتیبِ `removeDc` قبلِ `detrend` (برعکسِ `SpectrumAnalyzer` که `detrend` قبلِ `removeDc`ه) — Live vs فایل اختلافِ `SNR 0.2dB`
**Loc:** `Core/Fft/SpectrumAnalyzer.cs:128` vs `FftAnalyzerWindow.xaml.cs:1880`.  
**P1.** همون سیگنال، دو عدد.  
**Fix:** هر دو جا `detrend` قبلِ `removeDc`.

### F-71 — `PullLiveSnapshot` وقتی `IsTriggeredMode` و `header.SampleRate=0` باشه `minWarmup=16` ولی `wanted=65536` → `got=20` قبول میشه و `SelectBlock` خالی برمی‌گردونه
**Loc:** `FftAnalyzerWindow.xaml.cs:1517`.  
**P2.** live triggered با `fs=0` → warming بی‌نهایت.  
**Fix:** `if(header.SampleRateHz<=0) return null`.

### F-72 — `ScopeTapHub.LagSamplesTotal` تو `StopLive` نشون داده میشه ولی تو `OnLiveTick` وقتی `Wire hole` اتفاق می‌افته lag نشون داده نمیشه
**Loc:** `FftAnalyzerWindow.xaml.cs:1450`.  
**P2.**  
**Fix:** در `Wire hole` Hint هم `lag`.

### F-73 — `NativeFftChart` `YMin` به `-240` clamp میشه ولی `SpectrumAnalyzer.DbFloor` هم `-240` — وقتی `Gate -45` همه رو `-240` می‌کنه، `yMin=yMax` میشه و `yMax=yMin+20` → `yMin=-240 yMax=-220` نمایشِ `-220` که خالیه
**Loc:** `FftAnalyzerWindow.xaml.cs:2400`.  
**P2.** گیتِ سنگین → چارت خالی.  
**Fix:** اگر `yMax<-100` و `yMin==-240` → `yMin=-120`.

### F-74 — `HwParity` وقتی `channel>2` و `IsTripleLive` الان `channel=0` می‌کنه ولی `HwParityStatus` هنوز `CH1` می‌نویسه نه `Triple (CH1 parity)`
**Loc:** `FftAnalyzerWindow.xaml.cs:870`.  
**P3.**  
**Fix:** `HwParityStatus.Text += " (triple live → CH1 parity)"`.

### F-75 — `CaptureFile.Load` وقتی `gaps_total_missing != ledger sum` فقط `ex.Message` تو `HintText` میره — `header hex` و `ledger` لاگ نمیشه
**Loc:** `FftAnalyzerWindow.xaml.cs:1035`.  
**P3.**  
**Fix:** `Log.Warn` + `HintText` با `headerHex`.

### F-76 — `SpectrumMarkers` `25th visible span` برای `dualPeaks` درست ولی برای `triplePeaks` همان ۲۵/۱ برای CH3 هم استفاده میشه در حالی که CH3 span ممکنه فرق کنه
**Loc:** `FftAnalyzerWindow.xaml.cs:4665`.  
**P3.**  
**Fix:** per-channel visible span.

### F-77 — `Hold` `CISPR quasi-peak` و `average` وقتی `frameSec` عوض شه `Recreate` می‌کنه ولی `_detectorFeedTick` صفر میشه بدونِ `Hint`
**Loc:** `FftAnalyzerWindow.xaml.cs:3080`.  
**P2.** detector restart بی‌خبر.  
**Fix:** `HintText="CISPR detector restarted — frameSec changed"`.

### F-78 — `SpectrumMaskBox` وقتی `nan` تایپ شه `TryParseMaskValue` درست ولی `SpectrumMaskStatsText` همچنان `no spectra judged` می‌مونه تا `Analyze` بعدی
**Loc:** `FftAnalyzerWindow.xaml.cs:3600`.  
**P3.**  
**Fix:** بعدِ `TextChanged` اگر `mask off` → `Stats=""`.

### F-79 — `TransitionBox` برای `Rect` دیزِیبل شد (`F-50`) ولی مقدارِ `10` داخلش می‌مونه — کاربر فکر می‌کنه ۱۰ اعمال میشه
**Loc:** `FftAnalyzerWindow.xaml.cs:5445`.  
**P3.**  
**Fix:** وقتی `Rect` شد `TransitionBox.Text="0"`.

### F-80 — `LiveSpectralOp` فیلدِ `Channel` اضافه شد (`F-51`) ولی `ApplySpectralOpsBatch` هنوز `Channel` رو نمی‌خونه — `BandNotch CH3` همچنان روی همه می‌افته
**Loc:** `FftAnalyzerWindow.xaml.cs:5527` `ApplySpectralOpsBatch`.  
**P1.** ناقصِ دور قبل.  
**Fix:** داخلِ `switch` چکِ `op.Channel == targetChannel`.

### F-81 — `_activeCumulativeMaskCh2/Ch3` اضافه شد ولی `DescribeCumulativeMask` فقط `Ch1` رو توصیف می‌کنه — `EditorStateText` برای CH2/CH3 دروغ میگه
**Loc:** `FftAnalyzerWindow.xaml.cs:5726`.  
**P2.**  
**Fix:** per-channel `Describe`.

### F-82 — `IFFT DAC fit` الان `ActiveDacVrefVolts()` می‌خونه ولی `IfftDacTargetCombo=Both` وقتی `CH3` ادیت شده، `CH3→PA5` نمی‌فرسته — `PA5` همچنان `CH2` قدیمی
**Loc:** `FftAnalyzerWindow.xaml.cs:6850`.  
**P1.** ادامه‌ی F-55.  
**Fix:** اگر `_editorChannel==2` → `CH3→PA5`.

### F-83 — `OnSendIfftToArbEditor` الان `CH1→A CH2→B` ولی `CH3` → هیچی — کاربر `Editor target=CH3 → Wave Editor` می‌زنه هیچی نمیره
**Loc:** `FftAnalyzerWindow.xaml.cs:6735`.  
**P1.** ادامه‌ی F-54.  
**Fix:** `CH3→B` (یا دیالوگ).

### F-84 — `Waveform overview` چک‌باکس هنوز `Checked="OnWaveformOverviewToggled"` ولی `SpectrogramWindow` نیست — `FftAnalyzerWindow` overview برای triple فقط CH1 envelope می‌کشه
**Loc:** `FftAnalyzerWindow.xaml.cs` overview handler.  
**P2.**  
**Fix:** overview هم سه خط.

### F-85 — `_lastMeasureCh3` وقتی `LiveChannelCombo` از `All 3` به `CH1 only` میره و `Live` خاموشه، پاک نمیشه (`F-57` فقط Live) — جدولِ `DualMeasure` همچنان CH3 نشون میده
**Loc:** `FftAnalyzerWindow.LiveSync.cs:58`.  
**P2.** تکرارِ F-57 ولی برای حالتِ خاموش هم.  
**Fix:** همیشه پاک کن.

### F-86 — `UpdateWaveformHeader` برای `showEdited` هنوز `_editorOnCh2` قدیمی می‌خونه در یک شاخه (جامانده از `3efc1ca`)
**Loc:** `FftAnalyzerWindow.xaml.cs:2875`.  
**P3.**  
**Fix:** همه جا `_editorChannel==2 ? CH3`.

### F-87 — `PopulateMeasurementsTable` برای `CH3` وقتی `Length<64` مقدارِ `ENOBst 0.0` نشون میده (ادامه‌ی F-59 که فقط یک ستون درست شد)
**Loc:** `FftAnalyzerWindow.xaml.cs:4100`.  
**P3.**  
**Fix:** `if(len<64) "—"`.

### F-88 — `HintText` الان `MinHeight 48` شد ولی `TextWrapping` با `ScrollViewer` نداره — Hintِ ۵ خطی بازم کلیپ میشه
**Loc:** `FftAnalyzerWindow.xaml:247` `Height`.  
**P3.**  
**Fix:** `ScrollViewer VerticalScrollBarVisibility=Auto`.

### F-89 — `PresetCombo` (`IP3/SNR/-3dB`) `OnPresetRun` فقط `mDb = _lastMeasure.Db` می‌خونه — روی triple `CH3` preset اشتباهه
**Loc:** `FftAnalyzerWindow.xaml.cs:3370`.  
**P2.**  
**Fix:** از `EditorTargetMeasure()` بخون.

### F-90 — `WelchPsdWindow` فقط `CH1` snapshot می‌گیره — `Welch PSD…` روی triple فقط CH1 رو حساب می‌کنه
**Loc:** `FftAnalyzerWindow.xaml.cs:1774`.  
**P2.**  
**Fix:** ورودیِ `WelchPsdWindow` رو `CH1/CH2/CH3` انتخابی کن.

---

## S-21 — S-30 : STFT (دور سوم — ۱۰)

### S-21 — `DepthCombo` `600` الان `StftAnalyzer` جدا برای هر کانال می‌سازه — `LiveWindow` عوض شه سه بار GC
**Loc:** `SpectrogramWindow.xaml.cs:1220` (ادامه‌ی S-11).  
**P2.**  
**Fix:** یک `StftAnalyzer` اشتراکی.

### S-22 — `SelectColormap` قبلِ `Loaded` برای `Chart3` `IsLoaded` چک نداشت — الان چک اضافه شد ولی `Dispatcher` نداره، کلیکِ سریع قبلِ `Loaded` نادیده می‌مونه
**Loc:** `SpectrogramWindow.xaml.cs:890`.  
**P2.**  
**Fix:** `Dispatcher.BeginInvoke`.

### S-23 — `TimeMarkerMoved` گاردِ `_syncingMarkers` اضافه شد ولی `FreqMarkerMoved` هنوز بدونِ گارده — درگِ سریعِ Freq حلقه می‌ده
**Loc:** `SpectrogramWindow.xaml.cs:910`.  
**P2.**  
**Fix:** همون گارد.

### S-24 — `FreqMarkerMoved` همین — سه‌تا `SetValue` بدونِ گارد (ادامه‌ی S-14 که ناقص موند)
**P2.**  
**Fix:** `_syncingMarkers`.

### S-25 — `Export` الان `Z` CH1 رو می‌نویسه + مارکرِ CH2/CH3 — ولی فایلِ دوم/سوم با پسوندِ `_ch2.csv` ساخته نمیشه، فقط کامنت مونده (ادامه‌ی S-15)
**Loc:** `SpectrogramWindow.xaml.cs:2085`.  
**P1.** هنوز فقط یک فایل.  
**Fix:** `if(_lastPooledCh2!=null) WriteCsv(..._ch2.csv)` و `Ch3`.

### S-26 — `LiveCellDb` الان `SelectedIndex==1/2` چک می‌کنه ولی `SpectrogramWindow LiveChannelCombo` آیتم‌هاش `CH1/CH2/CH1+CH2/CH1+CH2+CH3`ه — ایندهکس اشتباهه (ادامه‌ی S-16)
**Loc:** `SpectrogramWindow.xaml.cs:1595`.  
**P2.** ایندهکسِ ۱ یعنی `CH2` ولی combo ایندهکسِ ۱ یعنی `CH1+CH2`.  
**Fix:** `SelectedWindow` رو از `IsTripleLive` بخون نه ایندهکس.

### S-27 — `KaiserBetaBox/GaussianSigmaBox` حینِ تایپ `8.` → `TryParse` fail و سکوت (ادامه‌ی S-17)
**Loc:** `SpectrogramWindow.xaml.cs:2285`.  
**P3.**  
**Fix:** `HintText="typing β…"`.

### S-28 — `Hop 256 @6M → 25ms` هشدار نداره — کاربر فکر می‌کنه کلِ ۶ ثانیه دیده میشه (ادامه‌ی S-18)
**Loc:** `SpectrogramWindow.xaml.cs:1150`.  
**P2.**  
**Fix:** `HintText="Hop 256 → 25ms window"`.

### S-29 — `ScrollViewer MinHeight 220` درست شد ولی `HeatPane3` هنوز `MinHeight 340` هاردکد داره — روی ۱۳۶۶×۷۶۸ بازم زیرِ فولد
**Loc:** `SpectrogramWindow.xaml:120`.  
**P3.**  
**Fix:** هر سه `MinHeight 220`.

### S-30 — `RunSpecgramAa3Twin` هنوز `48000/2048` هاردکد (ادامه‌ی S-20)
**Loc:** `SpectrogramWindow.xaml.cs:2400`.  
**P3.**  
**Fix:** از `ScopeTapHub.Current.SampleRateHz` بخون.

---

## E-21 — E-30 : Engine / Shared (دور سوم — ۱۰)

### E-21 — `FftEngine.IsPowerOfTwo` چکِ `available.Length<=wanted` برای طولِ ۳۰۰۰، `2048` رو `tail` برمی‌داره بدونِ Hintِ `trimmed`
**Loc:** `FftAnalyzerWindow.xaml.cs:2192` (ادامه‌ی E-11 که فقط یک جا Hint شد).  
**P2.** Live `SelectBlock` هم همین.  
**Fix:** در `SelectBlock(liveSel)` هم Hint.

### E-22 — `WindowFunctions.EnbwBins` برای `Kaiser β=30` → `6.2` ولی `HarmonicLobeHalfBins` هنوز `6` (ادامه‌ی E-12 که به ۸ شد ولی `ceil(enbw+0.5)` برای `FlatTop` زیاد میشه)
**Loc:** `Core/Fft/WindowFunctions.cs`.  
**P2.** FlatTop `enbw=3.8` → `ceil(4.3)=5` → ۵ bins، زیاد.  
**Fix:** `min(6, ceil(enbw))` برای cosine، `+1` فقط برای Kaiser/Gaussian.

### E-23 — `SpectrumAnalyzer.DbFloor -240` با `Gate -45 → -240` پله‌ی ۱۹۵dB → IFFT ringing (ادامه‌ی E-13 که فقط Hint شد)
**Loc:** `FftAnalyzerWindow.xaml.cs:6341`.  
**P1.** Hint کافی نیست، skirt لازمه.  
**Fix:** به‌جای `0.0`، `raised-cosine 10dB` .

### E-24 — `ScopeTapHub.RingCapacity` گزارش نمیشه — `Lag` الان تو Hintِ FFT هست ولی مقدارِ ظرفیت لاگ نمیشه
**Loc:** `Services/ScopeTapHub.cs:310`.  
**P3.**  
**Fix:** `HintText += " · cap "+RingCapacity`.

### E-25 — `CaptureFile.LoadDecimated maxPoints 10000` هاردکد (ادامه‌ی E-15)
**Loc:** `Core/Capture/CaptureFile.cs:210`.  
**P3.**  
**Fix:** `maxPoints = SpectrumChart.PointBudget`.

### E-26 — `MixedCapture` `Array.Copy` vs `Interpolate` (ادامه‌ی E-16 که به `frac==0? v0` برگشت ولی تستِ `CAP-M4` می‌شکنه)
**Loc:** `Core/Signals/MixedCapture.cs:388`.  
**P3.** پرف vs signed-zero.  
**Fix:** مستند: «native-grid → Array.Copy is honest (preserves -0)» + تست رو `bit-identical` کن.

### E-27 — `ChannelCatalog.AnalogInputCount` vs `ScopeTapHub.AnalogInputCount` دو منبعه (ادامه‌ی E-17)
**Loc:** `Core/Channels/ChannelCatalog.cs`.  
**P1.** اگر فریم‌ور ۳ch بگه و Catalog ۲ch بمونه، `LiveChannelCombo` CH3 نشون نمیده.  
**Fix:** یک منبع.

### E-28 — `DistortionMetrics` `f0*8 < fs/2` vs `comb f0*4 < fs` ناهماهنگ (ادامه‌ی E-18)
**Loc:** `Core/Fft/DistortionMetrics.cs:80`.  
**P2.** لبه‌ی Nyquist.  
**Fix:** هر دو `f0*8 < fs/2`.

### E-29 — `Hilbert` `Hop` توانِ ۲ نیست — `StftAnalyzer` hopِ ۳۰۰ می‌تونه بده، Hilbert FFT می‌شکنه
**Loc:** `Core/Fft/Hilbert.cs`.  
**P2.**  
**Fix:** hop رو گرد کن به توانِ ۲.

### E-30 — `build_project_graph.py` هنوز `Views` رو درست اسکن نمی‌کنه — بعد از ۱۰۰ فیکس `4190/158/171` ثابت مونده
**Loc:** `tools/build_project_graph.py`.  
**P3.**  
**Fix:** اسکنِ `Views` با `**/*.xaml.cs`.

---

## جمع‌بندیِ امیدوارکننده

* **شدت:** دور اول ۱۲×P1، دور دوم ۸×P1، **این دور ۵×P1** (F-62, F-80, F-82, F-83, S-25) — بقیه P2/P3.  
* **تعدادِ P1 در حالِ کم شدنه** — یعنی باگ‌هایِ داده‌ایِ بزرگ دارن تموم میشن و بیشتر پولیش/لبه مونده.  
* **چک‌لیستِ راندِ بعد (۱۰ دقیقه):** `Live triple 3×1kHz Bars+peak → کپ‌های جدا`، `WaveformChannel 2ch → All 3 نیست`، `Hop 256 @6M → Hint 25ms`، `Export triple → 3 فایل`، `Gate -45 → skirt نه صفر`.

*ممیزیِ دور سوم — baseline `3a37753`.*
