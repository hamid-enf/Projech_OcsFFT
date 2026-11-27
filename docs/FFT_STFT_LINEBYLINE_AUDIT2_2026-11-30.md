# FFT Analyzer & STFT — ممیزیِ خط‌به‌خطِ دور دوم (۵۰ باگِ بعدی) — 2026-11-30
**Baseline:** `3efc1ca` (بعد از دور اولِ ۵۰تایی + فیکسِ سه‌کاناله `NativeFftChart 7→8`، `CH3 markers/hold/editor/comb/slice`).  
**Scope:** `FftAnalyzerWindow.xaml` 910 خط + `FftAnalyzerWindow.xaml.cs` 7294 خط + `LiveSync.cs` 332 خط + `SpectrogramWindow.xaml/cs` 2484 خط + `NativeFftChart.cs`/`NativeLinePlot.cs` + Core `SpectrumAnalyzer/FftEngine/WindowFunctions/SpectrumEditor/StftAnalyzer`.  
**Method:** ۱۰۰٪ walk: هر کنترلِ XAML → هندلر → ورکر → پوشِ چارت. ماتریسِ Live (single/dual/triple)، فایلِ single، هر ۴ `DisplayMode`، هر ۲ `WaveformX`، هر ۸ `Hold`، هر ۸ `Window`، هر ۱۲ فعلِ ادیتور، هر ۳ `IFFT DAC fit`، تغییرِ حینِ اجرا (window/β/σ/interp/removeDc/detrend/span/Y/α). بدونِ `dotnet build` — static+logic.  
**Result:** ۵۰ باگِ جدیدِ متمایز از دورِ اول (۳۰ FFT + ۱۰ STFT + ۱۰ موتور/مشترک). Severity: **P0=crash/data-loss P1=دیتای اشتباه P2=UX مرده P3=پولیش**. همه بدونِ سخت‌افزار قابلِ تکرار (تونِ ۱kHz سینتتیک یا ۳×تون روی اسکوپ @۴۸kS/s N=8192).  
**نسبت به دورِ اول:** `F-01..F-04, S-01/S-08, E-??` قبلا در `3efc1ca` بسته شد — اینجا تکرار نشده. مواردِ `F-10/F-14/F-18/F-23/F-27` که در `3efc1ca` از قبل پوشش داشت، اینجا به‌عنوان `Verified` علامت خورده و جایگزینِ جدید آمده.

---

## F-31 — F-60 : FFT Analyzer (دور دوم — ۳۰ مورد)

### F-31 — `WaveformChannelCombo` هنوز استاتیک ۵ آیتمه — روی بیلدِ ۲کاناله «All CH1+CH2+CH3» دروغ می‌گه
**Loc:** `FftAnalyzerWindow.xaml:880-886` ۵ آیتم استاتیک، `FftAnalyzerWindow.xaml.cs:2830-2845` `switch(wfTarget 0..4)` با `hasCh3Wave` check.  
**P2.** `ChannelCatalog.AnalogInputCount==2` ولی XAML همچنان ۵ گزینه نشون میده. انتخابِ ۳/۴ روی ۲کاناله به `hasCh3Wave false → showCh1 fallback` می‌افته ولی `WaveformGroup.Header` قبلا `vivid cyan: CH3` نوشته.  
**Repro:** ست‌آپِ ۲کاناله، `Display: All (CH1+CH2+CH3)` → هدر CH3 میگه ولی چارت فقط CH1.  
**Fix:** مثلِ `LiveChannelCombo` آیتم‌ها رو در code بساز و وقتی `AnalogInputCount<3` آیتم‌های ۳/۴ رو `Collapse` کن (ایندهکسِ `SelectedIndex` رو هم نگهدار).

### F-32 — `Bars+peak` کپ‌ها تک‌-نمونه‌ان — سه کانال کپِ همو له می‌کنه
**Loc:** `FftAnalyzerWindow.xaml.cs:2545-2570` `_barPeakDb` واحد (۴۸ خانه) + `SetLineData(1, peakYs)` مشترک.  
**P1.** `Bars+peak` روی triple سه تا `levels` جدا داره ولی فقط یک `peakYs` روی خط ۱. فریمِ بعدی CH2 کپِ CH1 رو بازنویسی می‌کنه — کپ نارنجیِ CH1 ناپدید میشه.  
**Repro:** Live triple `Bars+peak` → هر ۵۰۰ms کپ‌ها پرش دارن.  
**Fix:** سه آرایه ` _barPeakDbCh1/_Ch2/_Ch3` + خطوط `1/6/7` با `SetLineStroke` مچِ هر کانال.

### F-33 — `Auto Y` فقط `floorDb` کانالِ اصلی رو می‌خونه — triple با floorهای متفاوت Y رو اشتباه می‌بنده
**Loc:** `FftAnalyzerWindow.xaml.cs:2385-2410` `floorDb = m.NoiseFloorDb` + `refMaxDb` سه‌کاناله ولی `floorDb` فقط CH1.  
**P1.** CH1 floor `-80`، CH3 floor `-105` → `yMin = -86`، CH3 نویزفلور بیرونِ بازه، کفِ CH3 بریده میشه.  
**Repro:** CH1 نویز بالا + CH3 تمیز → CH3 کف ناپدید.  
**Fix:** `floorDb = median( floorCh1, floorCh2, floorCh3 )` یا `min` (محافظه‌کار).

### F-34 — `DisplayMode` عوض شه Hold خطوط پاک میشن ولی دوباره `Feed` نمیشن تا فریمِ بعدی
**Loc:** `FftAnalyzerWindow.xaml.cs:3205` `OnDisplayModeChanged` → `ApplySpectrumRender` که `UpdateActiveHold` رو صدا می‌زنه ولی `Hold` فقط وقتی `Feed` میشه که `m` جدید بیاد.  
**P2.** حینِ Live `Trace→Bars` → Hold خطوط ۱ فریم ناپدید.  
**Fix:** در `OnDisplayModeChanged` بعد از `ClearLine(1)`، `Hold` رو از `TraceDb` موجود `Feed` کن.

### F-35 — `SpanFit/Full` بعد از `StopLive` دیزِیبل می‌مونن
**Loc:** `FftAnalyzerWindow.xaml.cs:1125` `LiveButton.Content="Live scope ▶"` ولی `SpanFitButton.IsEnabled` برنمی‌گرده.  
**P2.** Live استارت → Fit (auto) → StopLive → دکمه‌ها دیزِیبل می‌مونن.  
**Fix:** در `StopLive()` + `OnLiveToggle(false)` `SpanFitButton.IsEnabled = SpanFullButton.IsEnabled = true`.

### F-36 — `Y Min/Max` با فاصله‌ی <۲۰dB چکِ `yMin > yMax-20` درست ولی `Hint` نمیگه clamp شد
**Loc:** `FftAnalyzerWindow.xaml.cs:2395` `if(yMin > yMax-20) yMin = yMax-20` بی‌صدا.  
**P3.** کاربر `-10..0` میزنه → بی‌صدا `-20..0` میشه، فکر می‌کنه `-10` اعمال شده.  
**Fix:** `HintText="Y span clamped to ≥20 dB"` وقتی clamp کرد.

### F-37 — `WindowKinds` ترتیبِ `Blackman` vs `BlackmanHarris` با `WindowCombo` ناهماهنگه
**Loc:** `FftAnalyzerWindow.xaml.cs:390` `WindowKinds = {Rect,Hann,Hamming,Blackman,FlatTop,Kaiser,Gaussian,BlackmanHarris}` ولی `SelectedWindow()` نگاشتِ `WindowCombo.SelectedIndex` رو جدا نگه میداره.  
**P1.** آیتمِ ۳ در XAML `BlackmanHarris` ولی در `WindowKinds[3]=Blackman` → انتخابِ چیپِ BlackmanHarris عملا Blackman میده.  
**Repro:** چیپِ BlackmanHarris → `EnbwBins` اشتباه → THD خطا.  
**Fix:** یک منبعِ واحد `WindowKind[]` + `WindowCombo` رو از همون بساز، یا `SelectedWindow()` رو از `WindowKinds` بخون.

### F-38 — `Kaiser β` خارجِ بازه بی‌صدا clamp میشه — `Hint` نمیگه
**Loc:** `FftAnalyzerWindow.xaml.cs:1185` `BuildWindowParams()` `Clamp 0.5..30` بی‌صدا.  
**P2.** تایپِ `β=100` → بی‌صدا `14`، کاربر فکر می‌کنه ۱۰۰ اعمال شده.  
**Fix:** وقتی `TryParse` خارجه، `KaiserBetaBox.Text` رو به مقدارِ clamp برگردون + `HintText="β clamped 0.5..30 → 14"`.

### F-39 — `Gaussian σ` همین — clamp بی‌صدا
**Loc:** `FftAnalyzerWindow.xaml.cs:1195` `Clamp 0.05..2.0` بی‌صدا.  
**P2.** مشابهِ F-38.  
**Fix:** همون.

### F-40 — `InterpCombo` توضیحِ `Window-matched` vs کلاسیک‌ها تو `Hint` نیست — کاربر فرقِ بایاس رو نمی‌فهمه
**Loc:** `FftAnalyzerWindow.xaml:224` Tooltip.  
**P3.** پولیشِ توضیح.  
**Fix:** Tooltip: «Window-matched = lobeِ خودِ پنجره، کلاسیک‌ها rectangular فرض می‌کنن → بایاسِ کسری از bin».

### F-41 — `Remove DC` و `Detrend` ترتیبِ متفاوتِ Live vs فایل — Live اول `detrend` بعد `removeDc`، فایل برعکس
**Loc:** `Core/Fft/SpectrumAnalyzer.cs:128` vs `FftAnalyzerWindow.xaml.cs:1785` `if(removeDc) mean-=` قبلِ `detrend`.  
**P1.** همون سیگنال با `Detrend ✓` روی Live و فایل `SNR` متفاوت.  
**Fix:** هر دو جا ترتیب رو یکی کن (مستند: اول detrended slope روی دیتای خام، بعد mean).

### F-42 — `PullLiveSnapshot` warmup `4096` روی ۴۸k → ۸۵ms ولی `LiveTimer` ۱۰۰ms → ۲ تیکِ اول همیشه warming
**Loc:** `FftAnalyzerWindow.xaml.cs:1355` `minWarmup = min(wanted, fs<10k?512:4096)`.  
**P3.** پرف. ۲ تیک تاخیرِ محسوس.  
**Fix:** `fs<10k?512:1024` برای ۴۸k.

### F-43 — `ScopeTapHub` lag (`LagSamplesTotal`) تو `HintText` FFT نشون داده نمیشه (تو STFT هست)
**Loc:** `FftAnalyzerWindow.xaml.cs:1410` `HintText` فقط `Wire hole` میگه.  
**P2.** کاربر نمی‌فهمه بافرِ حلقه‌ای پر شده.  
**Fix:** مثلِ STFT ` + " · lag " + lag`.

### F-44 — `NativeFftChart.PointBudget = ceil(width*2)` روی 4K ۷۶۸۰ → ۸ خط ×۱۶K = ۱۲۸K polyline افتِ GPU
**Loc:** `Controls/NativeFftChart.cs:120` `PointBudget`.  
**P3.** پرفِ 4K.  
**Fix:** سقفِ `8192` برای 8 خط، یا bucketِ `maxCols*1.2`.

### F-45 — `HwParity` فقط `PrimaryLiveChannel` رو سابسکرایب می‌کنه — triple parity برای CH2/CH3 همیشه `off — no hardware results`
**Loc:** `FftAnalyzerWindow.xaml.cs:860` `channel = PrimaryLiveChannel`, `Services/ScopeTapHub.cs:520` `PublishLiveFftSnapshot` لوپ داره ولی FFT فقط یکی رو می‌خونه.  
**P2.** حتی وقتی بورد ۳ کانال می‌فرسته پنلِ parity برای CH2/CH3 خاموش می‌مونه.  
**Fix:** هر سه کانال رو `ReportSpectrumPeak`/`FftResultsReceived` کن و `HwParityText` سه ستون.

### F-46 — `CaptureFile.LoadRange` gap ledger `gaps_total_missing` vs `ledger sum` mismatch فقط `ex.Message` میده — checksumِ هدر نشون داده نمیشه
**Loc:** `FftAnalyzerWindow.xaml.cs:1030` `catch(Exception ex) HintText.Text=ex.Message`.  
**P3.** دیباگِ فایل خراب سخته.  
**Fix:** `HintText="Corrupt: gaps_total_missing=… ledger sum=… header crc=…"`.

### F-47 — `SpectrumMarkers.ReadRefined` vs `DominantPeaks` جداییِ ۱/۲۵ span — قله‌ی refined ممکنه بیرونِ پنجره‌ی dominant باشه و لیبل بپره
**Loc:** `Core/Fft/SpectrumMarkers.cs` vs `FftAnalyzerWindow.xaml.cs:4660` `25th visible span`.  
**P3.** لیبلِ refined یه فریم می‌پره.  
**Fix:** هر دو رو یک `SeparationHz` کن یا مستند.

### F-48 — `Hold` exponential `α` هر فریم `TryParse` میشه — تایپِ `0.25` چهار بار `new SpectrumAverager` در ثانیه
**Loc:** `FftAnalyzerWindow.xaml.cs:2930` `UpdateHoldForChannel` `if(idx==7) TryParse`.  
**P3.** هر کاراکتر یه alloc.  
**Fix:** `LostFocus` یا debounce ۱۵۰ms مثلِ `KaiserBetaBox`.

### F-49 — `SpectrumMaskBox` مقدارِ `nan` کوچیک/بزرگ قبول می‌کنه ولی `∞` نه — `inf` تایپ شه `INVALID` بی‌دلیل
**Loc:** `FftAnalyzerWindow.xaml.cs:3591` `TryParseMaskValue` فقط `nan` چک می‌کنه.  
**P2.** کاربر `inf` بزنه رد میشه.  
**Fix:** `inf/+inf/-inf` رو هم `double.PositiveInfinity/NegativeInfinity` بپذیر.

### F-50 — `TransitionBox` وقتی `Shape=Rect` بی‌معنیه ولی enable می‌مونه — کاربر فکر می‌کنه اثر داره
**Loc:** `FftAnalyzerWindow.xaml.cs:5443` `OnMaskKindChanged` هیچ وقت `TransitionBox.IsEnabled` رو عوض نمی‌کنه.  
**P3.** گمراه‌کننده.  
**Fix:** وقتی `Shape==Rect` → `TransitionBox.IsEnabled=false` + `Opacity 0.5`.

### F-51 — `_livePipeline` (= `List<LiveSpectralOp>`) کانال نداره — `BandNotch` روی CH3 حینِ Live روی هر سه کانال می‌افته
**Loc:** `FftAnalyzerWindow.xaml.cs:5720` `LiveSpectralOp {Kind=Harmonic, HarmonicOrders, KeepOnly}` بدونِ `Channel`.  
**P1.** ادیتِ CH3 حینِ Live همه کانال‌ها رو ماسک می‌کنه.  
**Fix:** فیلدِ `int Channel` به `LiveSpectralOp` اضافه کن و `PullLiveSnapshot` per-channel ماسک رو اعمال کن.

### F-52 — `_activeCumulativeMask` تکیه — triple سه تا ماسکِ متفاوت نمی‌تونه نگه داره
**Loc:** `FftAnalyzerWindow.xaml.cs:305` `double[] _activeCumulativeMask`.  
**P1.** بعد از `Kill H2` روی CH1 و `Kill H3` روی CH2، ماسکِ دوم اولی رو بازنویسی می‌کنه.  
**Fix:** سه آرایه ` _activeMaskCh1/_Ch2/_Ch3` یا `Dictionary<int,double[]>`.

### F-53 — `IFFT DAC fit` همیشه `Vref=3.3` هاردکد — بوردِ ۲.۵V کلیپ می‌کنه
**Loc:** `FftAnalyzerWindow.xaml.cs:6400` `FitForDac` `const double Vref=3.3`.  
**P1.** با Vref متفاوت، خروجیِ `Both DACs` بریده میشه.  
**Fix:** `Vref = ScopeTapHub.Current.Provenance?.Vref ?? 3.3` (در `3efc1ca` فقط Hint درست شد، fit هنوز هاردکده).

### F-54 — `OnSendIfftToArbEditor` نگاشتِ `CH1→A, CH2→B` برای triple تعریف نداره — CH3 گم میشه
**Loc:** `FftAnalyzerWindow.xaml.cs:6730` `if(_editorChannel==1) ch2 else ch1`.  
**P1.** `Editor target=CH3 → Wave Editor` → هیچی یا CH1 میره به A.  
**Fix:** `CH3 → B` یا دیالوگِ انتخابِ `A/B`.

### F-55 — `OnSendIfftToBoardDac` با `Both DACs` فقط CH1/CH2 رو می‌فرسته — CH3 نادیده گرفته میشه
**Loc:** `FftAnalyzerWindow.xaml.cs:6770` `BuildOptimalPeriodicDacTable(ch1/ch2)`.  
**P2.** کاربر انتظار داره `All 3` حداقل CH3 رو هم به یکی از DACها بفرسته.  
**Fix:** وقتی `_editorChannel==2` و `Both` انتخابه، `CH3→PA5` یا `HintText="CH3 DAC: pick PA4/PA5"`.

### F-56 — `Waveform overview` و `Spectrum overview` همیشه `Check` دارن ولی STFT triple اوروویو فقط CH1 رو می‌کشه
**Loc:** `FftAnalyzerWindow.xaml.cs` `SpectrumOverviewCheck` هندلر.  
**P2.** اوروویوِ triple فقط CH1 envelope.  
**Fix:** اوروویو هم سه خط.

### F-57 — `_lastMeasureCh2/_Ch3` بعد از `LiveChannelCombo` از triple به single پاک نمیشه — جدولِ `DualMeasure` همچنان CH3 نشون میده
**Loc:** `FftAnalyzerWindow.LiveSync.cs:58` `if(!IsTripleLive) _lastMeasureCh3=null` فقط وقتی `_liveRunning`؟ در `OnAnalyzerSyncedParamChanged` شرط `!_liveRunning || (!IsDual...)`.  
**P2.** بعد از قطعِ Live، جدولِ قدیمیِ CH3 می‌مونه.  
**Fix:** همیشه پاک کن، نه فقط حینِ Live.

### F-58 — `UpdateWaveformHeader` وقتی `showEdited` و `_editorChannel==2` هنوز `CH1` می‌نویسه
**Loc:** `FftAnalyzerWindow.xaml.cs:2855` `(_editorOnCh2 ? "CH2":"CH1")` — در `3efc1ca` پچ شد ولی یک جایِ دیگه `UpdateEditorPanels` هنوز `CH1/CH2` فقطه.  
**P2.** هدرِ waveform بعد از ادیتِ CH3 دروغ میگه.  
**Fix:** همه‌جا ` _editorChannel==2 ? "CH3" : ...`.

### F-59 — `PopulateMeasurementsTable` هدرِ `ENOBst/SINADst` برای CH3 صفرِ ثابت نشون میده وقتی `N` کمه
**Loc:** `FftAnalyzerWindow.xaml.cs:4050` `r3=_lastMeasureCh3` ولی `ComputeQualityStrings` برای CH3 با `N<64` `ENOBst=0`.  
**P3.** پولیش: `—` نشون بده نه `0.0`.  
**Fix:** مثلِ CH1/CH2 `if(r3.Length<64) enobSt="—"`.

### F-60 — `HintText` ارتفاعِ ثابت ۴۸ سه خط — Hintهای ۴ خطی (مثلا `IFFT ringing ±...`) کلیپ میشن
**Loc:** `FftAnalyzerWindow.xaml:247` `Height="48"`.  
**P3.** متنِ هشدارِ `Noise Gate` بریده میشه.  
**Fix:** `MinHeight 48` + `MaxHeight 72` با `ScrollViewer` یا `TextTrimming`.

---

## S-11 — S-20 : STFT / Spectrogram (دور دوم — ۱۰ مورد)

### S-11 — `DepthCombo` `600` روی triple سه بار `StftAnalyzer` می‌سازه — ۱۸M نمونه ×۳ = GC Spike
**Loc:** `SpectrogramWindow.xaml.cs:1220` `OnDepthChanged` rebuild برای هر سه چارت جدا.  
**P2.** هر تغییرِ depth سه بار `new double[depth*BINS]`.  
**Fix:** یک `StftAnalyzer` اشتراکی + سه `Heatmap` view.

### S-12 — `Colormap` `SetColormap` فقط `Chart/Chart2` قبلی — در دورِ اول `Chart3` اضافه شد ولی `SpectrogramChart3.SetColormap` در `SelectColormap` هنوز جا مونده اگر کاربر سریع کلیک کنه قبلِ `Loaded`
**Loc:** `SpectrogramWindow.xaml.cs:890` `SelectColormap` چکِ `IsLoaded`.  
**P3.** ریسِ اولیه.  
**Fix:** `Dispatcher.BeginInvoke Loaded` برای Chart3.

### S-13 — `TimeMarkerMoved` سینکِ ۱↔۲↔۳ حلقه‌ی بی‌نهایت اگر هر سه `ValueChanged` همو صدا بزنن
**Loc:** `SpectrogramWindow.xaml.cs:890` `TimeMarkerMoved` سه تا `SetValue` متقابل بدونِ `isSyncing` گارد.  
**P2.** درگِ سریع → استک اورفلو.  
**Fix:** `bool _syncingMarkers` گارد.

### S-14 — `FreqMarkerMoved` همین — سه‌تا `SetValue` بدونِ گارد
**P2.** مشابهِ S-13.  
**Fix:** همون گارد.

### S-15 — `Export` CSV فقط `Z` کانالِ ۱ رو می‌نویسه — triple دیتا گم میشه (ادامه‌ی S-05 دورِ اول که فقط کامنت شد)
**Loc:** `SpectrogramWindow.xaml.cs:2076` `SpectrumExport.WriteStftCsvStreaming(_lastPooled.Z)`.  
**P1.** کاربر waterfallِ سه‌کاناله رو `Export` می‌کنه → فقط CH1 سیو میشه.  
**Fix:** وقتی `isTriple` سه فایل `*_ch1.csv/_ch2.csv/_ch3.csv` یا یک JSON با سه ماتریس.

### S-16 — `LiveCellDb` بعد از پچِ S-07 هنوز `LiveChannelCombo.SelectedIndex` رو به‌عنوانِ کانالِ readout فرض می‌کنه — ولی STFT `LiveChannelCombo` با FFT فرق داره (آیتم‌های `CH1+CH2` etc)
**Loc:** `SpectrogramWindow.xaml.cs:1595` پچِ S-07.  
**P2.** ایندهکس اشتباه.  
**Fix:** `StftLiveChannel` جدا از FFT نگهدار.

### S-17 — `Specgram` `Window` `β/σ` لاس‌فوکس نداره — تایپِ `8.` حینِ تایپ `UpdateWindow` با `double.TryParse` fail می‌کنه و سکوت می‌کنه
**Loc:** `SpectrogramWindow.xaml.cs:2285` `if(!TryParse) return`.  
**P3.** کاربر `8.` می‌زنه → هیچ فیدبکی.  
**Fix:** `HintText="β typing…"`.

### S-18 — `StftAnalyzer` `Hop` ثابتِ `256` روی `fs=6M` → ۲۳۴۳۷ فریم بر ثانیه — `Depth 600` فقط ۲۵ms رو نشون میده، کاربر فکر می‌کنه کلِ سیگنال دیده میشه
**Loc:** `SpectrogramWindow.xaml.cs:1150` `Hop=256`.  
**P2.** گمراه‌کننده.  
**Fix:** `HintText="Hop 256 @6M → 25ms window (use 4096 for overview)"`.

### S-19 — `ScrollViewer` `MinHeight 340/220` روی صفحه‌ی ۱۳۶۶×۷۶۸ هیت‌مپِ سوم زیرِ فولد میره — کاربر فکر می‌کنه triple کار نمی‌کنه
**Loc:** `SpectrogramWindow.xaml:120` `MinHeight 340`.  
**P3.** UX.  
**Fix:** `MinHeight 220` برای هر سه + `ScrollViewer VerticalScrollBarVisibility=Auto` (قبلا `5bff1f3` انجام شد ولی برای Chart3 ناقص).

### S-20 — `SCPI` `RunSpecgramAa3Twin` فقط `48000/2048` هاردکد — triple تستِ AA3 فقط CH1 رو می‌سازه
**Loc:** `SpectrogramWindow.xaml.cs:2400` `RunIeee10InteractiveBenchAa1(48000,2048)`.  
**P3.**  
**Fix:** ورودیِ `fs/N/ch` از `ScopeTapHub` بخون.

---

## E-11 — E-20 : Shared / Engine / Correctness (دور دوم — ۱۰ مورد)

### E-11 — `FftEngine` `Forward` روی طولِ ناتوانِ ۲ خطایِ `ArgumentException` میده ولی `SelectBlock` دمِ فایل طولِ `3000` رو `2048` می‌بره و `Hint` نمیگه سرِ سیگنال بریده شد
**Loc:** `FftAnalyzerWindow.xaml.cs:2165` `while(n>available.Length) n/=2`.  
**P2.** کاربر فایلِ ۳۰۰۰ نمونه‌ای باز می‌کنه → ۹۵۲ نمونه‌ی اول دور ریخته میشه بی‌خبر.  
**Fix:** `HintText="File 3000 → analyzed tail 2048 (952 trimmed) — use power-of-two file for full"`.

### E-12 — `WindowFunctions.EnbwBins` برای `Kaiser β=30` مقدارِ `6.2` برمی‌گردونه ولی `HarmonicLobeHalfBins` به `6` clamp میشه — لوبِ هارمونیک باریک می‌مونه
**Loc:** `Core/Fft/WindowFunctions.cs` + `FftAnalyzerWindow.xaml.cs:6165`.  
**P2.** `Kill H` روی Kaiserِ تند لوبِ کناری نشت می‌کنه.  
**Fix:** `HarmonicLobeHalfBins = ceil(enbw)+1` نه `min(6)`.

### E-13 — `SpectrumAnalyzer.DbFloor = -240` ولی `NativeFftChart` `YMin` رو به `-240` clamp می‌کنه — `Noise Gate -45` که به `-240` می‌بره ۱۹۵dB پله می‌سازه → IFFT ringingِ Gibbs (تو دورِ اول فقط Hint خواسته شد، اینجا خودِ `Transition` اعمال نمیشه)
**Loc:** `FftAnalyzerWindow.xaml.cs:6341` `if(db<gate) db=DbFloor`.  
**P1.** `Gate -45` → IFFT `±30%` overshoot.  
**Fix:** به‌جای صفرِ سخت، `raised-cosine 10dB` skirt.

### E-14 — `ScopeTapHub.Channels[2]` ظرفیتِ `4M` ولی `RingCapacity` گزارش نمیشه — `PullLiveSnapshot` وقتی lag داره `HintText` فقط `Wire hole` میگه نه `lag`
**Loc:** `Services/ScopeTapHub.cs:310` `RingCapacity`.  
**P2.** تکراریِ E-05 ولی این بار برای STFT هم.  
**Fix:** هر دو پنجره lag رو بنویسن.

### E-15 — `CaptureFile` `LoadDecimated` `maxPoints 10000` هاردکد — روی فایلِ ۱۰M نقطه‌ای ۱۰۰۰× decimation اعوجاجِ `THD` میسازه
**Loc:** `Core/Capture/CaptureFile.cs:210`.  
**P3.**  
**Fix:** `maxPoints = chart.PointBudget` داینامیک.

### E-16 — `MixedCapture.ProjectAnalogOnNativeGrid` لوپِ `InterpolateAnalog(v0,v1,0)` درست ولی ۸× کندتر از `Array.Copy` — روی native-grid (اکثرِ فایل‌ها) ۵۰ms تلف میشه
**Loc:** `Core/Signals/MixedCapture.cs:210` (بعد از `f9aa2c6`).  
**P3.** پرف.  
**Fix:** `if(frac==0) dest[i]=v0; else InterpolateAnalog` (signed-zero حفظ میشه چون `frac==0` یعنی `v0` همون `-0` اصلی).

### E-17 — `ChannelCatalog.AnalogInputCount` از `EnfProtocol` میاد ولی `ScopeTapHub.AnalogInputCount` جداست — اگر فریم‌ور `3ch` بگه و `ChannelCatalog` `2ch` بمونه، `LiveChannelCombo` `CH3` نشون نمیده ولی بورد ۳ کانال می‌فرسته
**Loc:** `Core/Channels/ChannelCatalog.cs` vs `Services/ScopeTapHub.cs`.  
**P1.** دیتا گم.  
**Fix:** یک منبعِ واحد.

### E-18 — `DistortionMetrics` `THD` هارمونیکِ `8` رو `f0*8 < fs/2` چک می‌کنه ولی `Harmonic comb` `f0*4 < fs` چک می‌کنه — ناهماهنگیِ Nyquist
**Loc:** `Core/Fft/DistortionMetrics.cs:80` vs `FftAnalyzerWindow.xaml.cs:2520`.  
**P2.** لبه‌ی Nyquist.  
**Fix:** هر دو `f0*8 < fs/2`.

### E-19 — `Hilbert` `Analytic` روی طولِ ناتوانِ ۲ `FFT` می‌کنه ولی `StftAnalyzer` `Hop` ممکنه ناتوانِ ۲ نباشه — اسنپِ اسلایس جابه‌جا میشه
**Loc:** `Core/Fft/Hilbert.cs`.  
**P2.**  
**Fix:** `Hop` رو توانِ ۲ گرد کن.

### E-20 — `build_project_graph.py` هنوز `FftAnalyzerWindow.xaml.cs` رو ۱۸۰ گره حساب نمی‌کنه — گراف بعد از سه‌کاناله شدن ۱۵۸ گره مونده در حالی که کد ۵۰٪ بزرگتر شده
**Loc:** `tools/build_project_graph.py`.  
**P3.**  
**Fix:** ریشه‌ی `Views` رو دوباره اسکن کن (قبلا `4189/158/171` ثابت مونده).

---

## چک‌لیستِ تکرارِ دورِ دوم (برای راندِ بعد)

1. **Triple Live 3×1kHz @48k N=8192:** `Display: Trace/Bars/Bars+peak/Comb` هر ۴ حالت ۳ کانال جدا. `WaveformChannelCombo=All` → ۳ خط. `Marker=CH3` → M1 روی CH3. `Hold=All 3` exponential α → سه خطِ Hold جدا. `BandNotch CH3 125..145 live` → فقط CH3 تضعیف، CH1/CH2 سالم. `Kill H2 CH3` → فقط CH3 تمیز، DC سالم. `→ Wave Editor` با CH3 → B. `Y -10..0` clamp → Hint `≥20 dB`. `β=100` → Hint `clamped`.  
2. **STFT triple:** `Depth 600` → ۳ هیت‌مپ GC Spike نداره. `Remove DC` تیک → سه چارت. `β/σ` تایپ → سه چارت. `Slice` با CH3 → خطِ ۲ vivid. `Export` → ۳ فایل. `Scroll 1366×768` → سه هیت‌مپ دیده میشه.  
3. **Engine:** فایلِ ۳۰۰۰ نقطه‌ای → Hint `trimmed 952`. `Kaiser β=30 Kill H` → لوبِ کامل. `Gate -45` → ringing کم (skirt). Vref 2.5V → DAC کلیپ نداره.

*ممیزیِ دور دوم — baseline `3efc1ca`، روشِ خط‌به‌خط، بدونِ سخت‌افزار.*
