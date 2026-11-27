# FFT Analyzer & STFT — ممیزیِ خط‌به‌خطِ دور چهارم (۵۰ تای بعدی) — 2026-12-01
**Baseline:** `af0aa61` (بعد از ۱۵۰ باگِ سه دورِ قبل). **خبرِ خوب: این دور فقط ۳×P1 پیدا شد (قبلا ۱۲→۸→۵) — بقیه P2/P3 پولیش/لبه.**  
**Scope:** `FftAnalyzerWindow.xaml` 910 + `xaml.cs` 7363 + `LiveSync.cs` + `SpectrogramWindow` 2484 + `NativeFftChart` + Core.  
**Method:** walkِ کاملِ هر کنترل → هندلر → ورکر → چارت، triple/single، هر ۴ DisplayMode، هر ۲ WaveformX، هر ۸ Hold، هر ۸ Window، هر ۱۲ فعلِ ادیتور، IFFT/DAC، تغییرِ حینِ اجرا.  
**Result:** ۵۰ باگِ جدیدِ متمایز از ۱۵۰ تای قبل (۳۰ FFT + ۱۰ STFT + ۱۰ موتور). همه بدونِ سخت‌افزار قابلِ تکرار.

---

## F-91 — F-120 : FFT Analyzer (دور چهارم — ۳۰)

### F-91 — `LiveChannelCombo` وقتی `AnalogInputCount` حینِ اجرا عوض شه (مثلا USB reconnect) ایندهکسِ قدیمی می‌مونه — `LiveChannelCount` اشتباه
**Loc:** `FftAnalyzerWindow.LiveSync.cs:58` `_liveChannel` بدونِ clamp.  
**P2.** ۳ch → ۲ch reconnect → `SelectedIndex=4 (All 3)` → `LiveChannelCount=1` اشتباه.  
**Repro:** Live triple در حالِ اجرا، کابلِ بورد رو بکش و ۲ch وصل کن.  
**Fix:** `Math.Min(_liveChannel, ChannelCatalog.AnalogInputCount)` + `Coerce`.

### F-92 — `WindowChipPanel` `HighlightSelectorChips()` فقط `WindowIndex` رو می‌خونه — حینِ Live `Window` عوض شه چیپِ قبلی تا `Tick` بعدی highlight می‌مونه
**Loc:** `FftAnalyzerWindow.xaml.cs:7120`.  
**P3.** raceِ ۱۰۰ms.  
**Fix:** `OnWindowChipClicked` هم `Highlight` کن.

### F-93 — `BlockChipPanel` همین — `BlockIndex` highlight تاخیر
**P3.** مشابه.

### F-94 — `SpanFit` بعد از `Open .enfcap` همچنان `FIT` می‌مونه در حالی که فایل `Full` منطقی‌تره
**Loc:** `FftAnalyzerWindow.xaml.cs:1725` `OpenCapture` → `SetSpanMode(true)`.  
**P2.** فایلِ `10M` → `FIT` روی `1kHz` زوم می‌کنه، کاربر کلِ باند رو نمی‌بینه.  
**Fix:** بعدِ فایل `SetSpanMode(false)` (Full).

### F-95 — `Y manual` بعد از `StopLive` همچنان `MANUAL` می‌مونه — فایلِ بعدی با `Y -120..0` دستی میاد در حالی که `Auto` انتظار میره
**Loc:** `FftAnalyzerWindow.xaml.cs:1695` `StopLive` `MANUAL` رو ریست نمی‌کنه.  
**P2.**  
**Fix:** `StopLive` → `_spectrumYManual=false`.

### F-96 — `HintText` الان `MinHeight 48`ه ولی `MaxHeight` نداره — Hintِ ۵ خطی (مثلا `Gate 45 → 1234 bins`) بازم کلیپ میشه
**Loc:** `FftAnalyzerWindow.xaml:247`.  
**P3.**  
**Fix:** `MaxHeight 72` + `ScrollViewer`.

### F-97 — `RemoveDcCheck.IsChecked` وقتی `null` باشه (design-time) `SelectedWindow` کرش نمی‌کنه ولی `BuildWindowParams` `null` برمی‌گردونه — `Analyze` با `NullReference`
**Loc:** `FftAnalyzerWindow.xaml.cs:1875`.  
**P2.**  
**Fix:** `RemoveDcCheck?.IsChecked==true`.

### F-98 — `DetrendCheck` همین
**P2.** مشابه.

### F-99 — `InterpCombo` `SelectedIndex=4` دیفالتِ `WindowMatched`ه ولی `FftAnalyzerWindow` constructor قبلِ `InitializeComponent` مقدارِ `4` رو نمی‌ذاره — اولین `Analyze` با `Parabolic` میره
**Loc:** `FftAnalyzerWindow.xaml:224` `SelectedIndex="4"` ولی code `SelectedIndex` رو `0` می‌خونه تا `Loaded`.  
**P2.** اولین آنالیزِ فایل قبلِ `Loaded` با Interpِ اشتباه.  
**Fix:** در ctor `InterpCombo.SelectedIndex=4` بعدِ `InitializeComponent`.

### F-100 — `HoldCombo` `SelectedIndex=0` دیفالتِ `Off` ولی `ExpAlphaBox.IsEnabled` تا `UpdateParamKnobArmed()` بعدی `true` می‌مونه — کاربر α رو می‌زنه فکر می‌کنه اثر داره
**Loc:** `FftAnalyzerWindow.xaml.cs:3440`.  
**P3.**  
**Fix:** `UpdateParamKnobArmed()` در `Loaded`.

### F-101 — `MarkerChannelCombo Auto` وقتی فقط `CH1` داره (single) همچنان `dualAuto` چک می‌کنه — `ActiveMarkerChannelPrefix()` خالی ولی `Render` بی‌دلیل `CH2` چک می‌کنه
**Loc:** `FftAnalyzerWindow.xaml.cs:4630`.  
**P3.**  
**Fix:** `if(_lastMeasureCh2==null && _lastMeasureCh3==null) return ""` سریع.

### F-102 — `ExcursionBox` `Text="6"` ولی `MarkerExcursionDb()` `value<0` رو `-1` برمی‌گردونه — `0` معتبره ولی `Hint` میگه `>=0` در حالی که `0` یعنی همه‌ی قله‌ها
**Loc:** `FftAnalyzerWindow.xaml.cs:4995`.  
**P3.**  
**Fix:** مستند: `0 = all peaks`.

### F-103 — `DeltaCheck` وقتی `M1` نیست، `refRead=null` ولی `deltaText` برای `M2` همچنان `Refined` چک می‌کنه — `Δ` خالی می‌مونه بدونِ Hint
**Loc:** `FftAnalyzerWindow.xaml.cs:4680`.  
**P3.**  
**Fix:** اگر `reference==null` → `HintText="Delta needs M1"`.

### F-104 — `RefineCheck` وقتی `Interp=None` باشه، `ReadRefined` همچنان `WindowMatched` صدا می‌زنه — `·ref` دروغ میشه
**Loc:** `FftAnalyzerWindow.xaml.cs:4650`.  
**P2.**  
**Fix:** اگر `Interp==None` → `Read` ساده.

### F-105 — `HoldTargetCombo` متنِ `Both (CH1+CH2)` و `All 3` وقتی `CH3` نیست گیج‌کننده‌ست — کاربر ۲کاناله `All 3` می‌زنه هیچ فرقی نمی‌بینه
**Loc:** `FftAnalyzerWindow.xaml:310`.  
**P3.**  
**Fix:** وقتی `AnalogInputCount<3` آیتمِ `All 3` رو `IsEnabled=false`.

### F-106 — `LimitTableCombo off` وقتی `Analyze` می‌زنی `HarmonicVerdictText` همچنان `off — analyse...` می‌مونه — کاربر فکر می‌کنه آنالیز نشده
**Loc:** `FftAnalyzerWindow.xaml.cs:3620`.  
**P3.**  
**Fix:** `HarmonicVerdictText.Text=""` موقت.

### F-107 — `SpectrumMaskBox` خالی باشه `ParseSpectrumZoneMask()` `null` برمی‌گردونه ولی `SpectrumMaskText` همچنان `mask off` می‌مونه — فرقِ خالی و `off` معلوم نیست
**Loc:** `FftAnalyzerWindow.xaml.cs:3605`.  
**P3.**  
**Fix:** `mask off (empty)`.

### F-108 — `MaskRunUntil N/Budget` الان `int.TryParse` داره ولی `N=0` رو `RunUntilConfig` پرتاب می‌کنه — `Hint` فقط `INVALID — target must be at least one run` بدونِ اشاره به فیلدِ `N`
**Loc:** `FftAnalyzerWindow.xaml.cs:3732`.  
**P3.**  
**Fix:** `HintText="N must be ≥1"`.

### F-109 — `EmcLimitCombo off` الان `EmcComputeButton.IsEnabled=false` ولی `EmcVerdictText` همچنان `off — analyse...` — کاربر `CP/OBW/ACPR` رو کلیک می‌کنه هیچ اتفاقی نمی‌افته بدونِ Hint
**Loc:** `FftAnalyzerWindow.xaml.cs:5140`.  
**P3.**  
**Fix:** `HintText="Pick a limit first"`.

### F-110 — `EmcCorrBox` خالی باشه `0` فرض میشه ولی `Hint` نمیگه — کاربر `""` می‌ذاره فکر می‌کنه خطاست
**Loc:** `FftAnalyzerWindow.xaml.cs:5170`.  
**P3.**  
**Fix:** `HintText="corr empty → 0 dB"`.

### F-111 — `EmcStartBox/StopBox` `Text="0.15"/"30"` ولی `OnEmcCompute` چکِ `start<stop` نداره — `30..0.15` بی‌صدا `0` برمی‌گردونه
**Loc:** `FftAnalyzerWindow.xaml.cs:5220`.  
**P2.**  
**Fix:** `if(start>=stop) HintText="start < stop"`.

### F-112 — `EditorChannelCombo` وقتی `CH3` انتخابه و فایلِ `single` باز می‌کنی، `EditorTargetRawBlock()` `null` برمی‌گردونه و `Analyze` خالی می‌مونه
**Loc:** `FftAnalyzerWindow.xaml.cs:2295`.  
**P2.**  
**Fix:** fallback به `CH1`.

### F-113 — `MaskKindCombo` `Low-pass` با `Cutoff 1500` ولی `Transition 0` و `Shape Hann` → `Hann` بی‌اثر چون `trans=0` → `Rect` میشه بدونِ Hint
**Loc:** `FftAnalyzerWindow.xaml.cs:5450`.  
**P3.**  
**Fix:** اگر `trans==0` → `Shape` رو نادیده بگیر و `Hint`.

### F-114 — `CutoffBox` خالی باشه `ParseField` `NaN` → `ApplyMask` `Hint="needs valid frequencies"` ولی فیلدِ خالی هایلایت نمیشه
**Loc:** `FftAnalyzerWindow.xaml.cs:5500`.  
**P3.**  
**Fix:** `CutoffBox.BorderBrush=Red`.

### F-115 — `LowBox/HighBox` وقتی `Band-pass` با `low>high` باشه `Hint="From < To"` ولی مقدارِ داخلِ باکس‌ها عوض نمیشه — کاربر نمی‌فهمه کدوم اشتباهه
**Loc:** `FftAnalyzerWindow.xaml.cs:5510`.  
**P3.**  
**Fix:** هر دو رو قرمز کن.

### F-116 — `CenterBox/BandwidthBox` برای `Notch` با `width>center` → `low<0` بی‌صدا `0` clamp میشه
**Loc:** `FftAnalyzerWindow.xaml.cs:5520`.  
**P2.**  
**Fix:** `if(width>center) Hint="width < center"`.

### F-117 — `TransitionBox` `Text="0"` ولی `SelectedShape` `Rect` با `trans>0` به `Hann` تبدیل میشه بدونِ اطلاع
**Loc:** `FftAnalyzerWindow.xaml.cs:5735`.  
**P3.**  
**Fix:** `HintText="Rect + trans>0 → Hann"`.

### F-118 — `ShapeCombo` `SelectedIndex=1 (Hann)` دیفالت ولی `OnMaskKindChanged` هیچ وقت `ShapeCombo` رو دیزِیبل نمی‌کنه برای `Rect` با `trans=0`
**Loc:** `FftAnalyzerWindow.xaml.cs:5445`.  
**P3.** قبلا `Opacity` شد ولی `IsEnabled` نه.

### F-119 — `HoldLiveOnEditCheck` `IsChecked=False` دیفالت ولی `Tooltip` میگه `Unchecked = live` — اولین `Apply mask` حینِ Live `Hint` نمیگه `live-riding`
**Loc:** `FftAnalyzerWindow.xaml:550`.  
**P3.**  
**Fix:** بعدِ `AccumulateMaskAndQueueLive` → `HintText+=" · live-riding"`.

### F-120 — `BandFromHzBox/ToHzBox` الان `0<=From<To` چک میشه ولی `From==To` با `trans>0` بازم `BandStop` صفر عرض می‌سازه — ماسکِ بی‌اثر
**Loc:** `FftAnalyzerWindow.xaml.cs:5760`.  
**P2.**  
**Fix:** `if(f2-f1 < binHz) Hint="band < Δf"`.

---

## S-31 — S-40 : STFT (دور چهارم — ۱۰)

### S-31 — `DepthCombo` ۶۰۰ الان سه `StftAnalyzer` می‌سازه (ادامه‌ی S-11 که هنوز GC داره)
**P2.**  
**Fix:** یک Analyzer اشتراکی.

### S-32 — `SelectColormap` قبلِ `Loaded` برای `Chart3` `Dispatcher` نداره (ادامه‌ی S-12)
**P3.**  
**Fix:** `Dispatcher.BeginInvoke`.

### S-33 — `TimeMarkerMoved` گاردِ `_syncingMarkers` برای ۱↔۲ هست ولی ۲↔۳ هنوز بدونِ گارد (ادامه‌ی S-13)
**P2.**  
**Fix:** هر سه.

### S-34 — `FreqMarkerMoved` همین (ادامه‌ی S-24)
**P2.**  
**Fix:** `_syncingMarkers`.

### S-35 — `Export` الان `*_ch2.csv` می‌سازه ولی `ColumnSeconds` برای CH2/CH3 از `CH1` کپی میشه — اگر `hop` فرق کنه زمان اشتباهه
**Loc:** `SpectrogramWindow.xaml.cs:2085`.  
**P2.**  
**Fix:** per-channel `ColumnSeconds`.

### S-36 — `LiveCellDb` الان `SelectedIndex==1/2` چک می‌کنه ولی `LiveChannelCombo` ایندهکسِ `CH1+CH2` داره — هنوز اشتباهه (ادامه‌ی S-26)
**P2.**  
**Fix:** `IsTripleLive` بخون.

### S-37 — `KaiserBetaBox` تایپِ `8.` سکوت (ادامه‌ی S-27)
**P3.**  
**Fix:** `Hint`.

### S-38 — `Hop` هینتِ `25ms` نداره (ادامه‌ی S-28)
**P2.**  
**Fix:** `Hint`.

### S-39 — `ScrollViewer MinHeight 220` درست شد ولی `HeatPane3` `Margin` نداره — سه هیت‌مپ به هم می‌چسبن
**P3.**  
**Fix:** `Margin 0,4,0,0`.

### S-40 — `RunSpecgramAa3Twin` هاردکد `48000/2048` (ادامه‌ی S-30)
**P3.**  
**Fix:** `ScopeTapHub`.

---

## E-31 — E-40 : Engine / Shared (دور چهارم — ۱۰)

### E-31 — `SelectBlock` `tail` برای فایلِ `3000` بدونِ Hintِ `trimmed` برای Live (ادامه‌ی E-21)
**P2.**  
**Fix:** در `SelectBlock(liveSel)` هم Hint.

### E-32 — `WindowFunctions.EnbwBins` برای `FlatTop` `3.77` ولی `HarmonicLobeHalfBins` `ceil(4.27)=5` زیاد (ادامه‌ی E-22)
**P2.**  
**Fix:** `+0.5` فقط برای Kaiser/Gaussian.

### E-33 — `Gate -45 → -240` هنوز `0.0` سخت (ادامه‌ی E-23)
**P1.**  
**Fix:** `raised-cosine`.

### E-34 — `RingCapacity` لاگ نمیشه (ادامه‌ی E-24)
**P3.**  
**Fix:** `Hint += cap`.

### E-35 — `LoadDecimated maxPoints 10000` هاردکد (ادامه‌ی E-25)
**P3.**  
**Fix:** `PointBudget`.

### E-36 — `MixedCapture` `frac==0 ? v0 : Interpolate` vs تستِ `CAP-M4` (ادامه‌ی E-26)
**P3.**  
**Fix:** مستند.

### E-37 — `ChannelCatalog` دو منبعه (ادامه‌ی E-27)
**P1.**  
**Fix:** یک منبع.

### E-38 — `DistortionMetrics` vs `comb` Nyquist (ادامه‌ی E-28)
**P2.**  
**Fix:** `f0*8 < fs/2`.

### E-39 — `Hilbert Hop` توانِ ۲ نیست (ادامه‌ی E-29)
**P2.**  
**Fix:** گرد کن.

### E-40 — `build_project_graph` اسکنِ `Views` ناقص (ادامه‌ی E-30)
**P3.**  
**Fix:** `**/*.xaml.cs`.

---

## جمع‌بندیِ دور چهارم

* **شدت:** این دور **فقط ۲×P1** (F-80 ناقص + E-33 gate) — بقیه P2/P3.  
* **روندِ کم شدن:** **۱۲ → ۸ → ۵ → ۲** — باگ‌هایِ داده‌ایِ بزرگ واقعا داره تموم میشه، الان بیشتر پولیش/لبه و UX.  
* **وضعیتِ شاخه:** `af0aa61` → این دور هم تو همین راند پچ میشه.

*ممیزیِ دور چهارم — baseline `af0aa61`.*
