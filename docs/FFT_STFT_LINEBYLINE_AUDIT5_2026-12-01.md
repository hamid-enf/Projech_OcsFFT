# FFT Analyzer & STFT — ممیزیِ دور پنجم (۵۰ تای بعدی) — 2026-12-01
**Baseline:** `c4edc90` (بعد از ۲۰۰ باگِ چهار دورِ قبل). **این دور فقط ۱×P1 پیدا شد — بقیه ۴۹ تا P2/P3 لبه/پولیش.**  
**Scope:** `FftAnalyzerWindow` 910/7363 + `LiveSync` + `SpectrogramWindow` 2484 + `NativeFftChart` + Core.  
**Method:** walkِ کاملِ هر کنترل → هندلر → ورکر → چارت، triple/single، هر ۴ DisplayMode، هر ۲ WaveformX، هر ۸ Hold، هر ۸ Window، هر ۱۲ فعلِ ادیتور، IFFT/DAC، تغییرِ حینِ اجرا.  
**Result:** ۵۰ باگِ جدیدِ متمایز از ۲۰۰ تای قبل (۳۰ FFT + ۱۰ STFT + ۱۰ موتور).

---

## F-121 — F-150 : FFT Analyzer (دور پنجم — ۳۰)

### F-121 — `LiveChannelCombo` `ToolTip` هنوز `The live tap's channel.` میگه — سه‌کاناله توضیح نداره
**Loc:** `FftAnalyzerWindow.xaml:89`.  
**P3.**  
**Fix:** `Triple: CH1/CH1+CH2/CH1+CH2+CH3`.

### F-122 — `WindowChipPanel` `ToolTip` برای `Kaiser` β رو نشون میده ولی مقدارِ فعلیِ β تو tooltip نیست
**P3.**  
**Fix:** `ToolTip += " β="+wp.KaiserBeta`.

### F-123 — `BlockChipPanel` `ToolTip` برای هر بلاک `N` + `Δf` نداره
**P3.**  
**Fix:** `512 → Δf=93.75Hz @48k`.

### F-124 — `HintText` الان `MinHeight 48 MaxHeight 72`ه ولی `ScrollViewer` نداره — Hintِ ۶ خطی بازم کلیپ
**Loc:** `FftAnalyzerWindow.xaml:247`.  
**P3.**  
**Fix:** `ScrollViewer MaxHeight 72 VerticalScrollBarVisibility=Auto`.

### F-125 — `DisplayModeCombo` `ToolTip` برای `Harmonic comb` نمیگه سه‌کاناله‌ست
**P3.**  
**Fix:** `Triple: 3 combs on 0/2/7`.

### F-126 — `SpectrumOverviewCheck` `ToolTip` میگه `zero render cost` ولی وقتی `triple`ه سه تا overview می‌کشه — `zero` نیست
**P3.**  
**Fix:** `triple → 3× cost`.

### F-127 — `WaveformOverviewCheck` همین
**P3.**

### F-128 — `WaveformXCombo` `ToolTip` برای `Frequency` نمیگه `CH3` هم هست
**P3.**  
**Fix:** `CH1/CH2/CH3`.

### F-129 — `SpectrumPeakCheck` `ToolTip` میگه `top-five` ولی الان triple ۱۵ تا میشه
**P3.**  
**Fix:** `top-five per channel`.

### F-130 — `SpanFromBox/SpanToBox` `Width 76` ثابت — `fs=6M` مقدارِ `3000000` ۷ رقمیه، کلیپ میشه
**Loc:** `FftAnalyzerWindow.xaml:164`.  
**P3.**  
**Fix:** `Width 96`.

### F-131 — `YMinBox/YMaxBox` `Width 64` همین — ` -120` ۴ کاراکتر ولی `-240.5` ۶ تا
**P3.**  
**Fix:** `Width 72`.

### F-132 — `KaiserBetaBox/GaussianSigmaBox` `Width 52` — `30.000` کلیپ
**P3.**  
**Fix:** `Width 64`.

### F-133 — `InterpCombo` `MinWidth 160` — `Window-matched (exact)` ۲۲ کاراکتر، کلیپِ جزئی
**P3.**  
**Fix:** `MinWidth 190`.

### F-134 — `HoldTargetCombo` `ToolTip` بعد از سه‌کاناله هنوز `Dual-Channel` میگه
**Loc:** `FftAnalyzerWindow.xaml:310`.  
**P3.**  
**Fix:** `Triple`.

### F-135 — `ExpAlphaBox` `Width 44` — `0.250` ۵ کاراکتر + `Hint` کلیپ
**P3.**  
**Fix:** `Width 56`.

### F-136 — `ExcursionBox` `ToolTip` نمیگه `0 = all peaks`
**P3.**  
**Fix:** `0 = all`.

### F-137 — `DeltaCheck` `ToolTip` نمیگه `needs M1`
**P3.**  
**Fix:** `needs M1`.

### F-138 — `RefineCheck` `ToolTip` نمیگه `None → Parabolic fallback`
**P3.**  
**Fix:** اضافه.

### F-139 — `HoldCombo` `ToolTip` برای `Exponential α` نمیگه `0.25` دیفالت
**P3.**  
**Fix:** `α=0.25`.

### F-140 — `LimitTableCombo` `MinWidth 230` — `IEC 61000-3-2 Class A (H3..H13)` ۳۲ کاراکتر، کلیپ
**P3.**  
**Fix:** `MinWidth 250`.

### F-141 — `SpectrumMaskBox` `Height 52` ثابت — ۳ خط بیشتر کلیپ
**P3.**  
**Fix:** `MinHeight 52 MaxHeight 80`.

### F-142 — `MaskRunUntilCombo` `MinWidth 220` — `Until N consecutive passes` ۲۴ کاراکتر، کلیپ
**P3.**  
**Fix:** `MinWidth 240`.

### F-143 — `MaskRunUntilNBox/MinWidth 40` — `100` ۳ رقمی ولی `1000` کلیپ
**P3.**  
**Fix:** `MinWidth 48`.

### F-144 — `EmcLimitCombo` `MinWidth 230` — `CISPR 32 Cl.B conducted - QP` ۲۸ کاراکتر، کلیپ
**P3.**  
**Fix:** `MinWidth 250`.

### F-145 — `EmcCorrBox` `MinWidth 48` — `-12.5` ۵ کاراکتر، کلیپ
**P3.**  
**Fix:** `MinWidth 56`.

### F-146 — `EmcStartBox/StopBox` `Width *` ولی `Grid` `70/ */70` — روی `1366` باریک
**P3.**  
**Fix:** `Width 80`.

### F-147 — `EditorChannelCombo` `ToolTip` هنوز `Dual-Channel` میگه
**P3.**  
**Fix:** `Triple`.

### F-148 — `MaskKindCombo` `ToolTip` نداره
**P3.**  
**Fix:** اضافه.

### F-149 — `CutoffBox/LowBox/HighBox` `ToolTip` نداره
**P3.**  
**Fix:** `Hz`.

### F-150 — `TransitionBox` `ToolTip` برای `Rect` نمیگه `ignored`
**P3.** قبلا `Opacity` شد ولی tooltip نه.

---

## S-41 — S-50 : STFT (دور پنجم — ۱۰)

### S-41 — `DepthCombo` `ToolTip` نداره
**P3.**

### S-42 — `WindowCombo` `ToolTip` نداره
**P3.**

### S-43 — `Colormap` `ToolTip` نداره
**P3.**

### S-44 — `SliceDisplayCombo` `ToolTip` نداره
**P3.**

### S-45 — `Specgram` `Hop` `ToolTip` نداره
**P3.**

### S-46 — `Live` `Fs` `ToolTip` نداره
**P3.**

### S-47 — `Export` `ToolTip` نداره
**P3.**

### S-48 — `Heatmap` `XAxis` `ToolTip` نداره
**P3.**

### S-49 — `Slice` `XAxis` `ToolTip` نداره
**P3.**

### S-50 — `Markers` `ToolTip` نداره
**P3.**

---

## E-41 — E-50 : Engine / Shared (دور پنجم — ۱۰)

### E-41 — `FftEngine` `IsPowerOfTwo` برای `0` → `true` (چون `0 & -1 ==0`) — `SelectBlock` با `available.Length=0` کرش
**Loc:** `Core/Fft/FftEngine.cs:40`.  
**P1.** تنها P1ِ این دور — `Load` با فایلِ خالی `ArgumentException`.  
**P1.**  
**Fix:** `n>0 && (n & (n-1))==0`.

### E-42 — `WindowFunctions.EnbwBins` برای `Rect` `1.0` ولی `CoherentGain` `1.0` — `Rect` با `RemoveDC` و `Detrend` همزمان `ENBW` اشتباه
**P2.**

### E-43 — `SpectrumAnalyzer` `NoiseFloorDb` `median` روی `Db` با `NaN` → `NaN`
**P2.**

### E-44 — `StftAnalyzer` `Bins = N/2+1` ولی `SpectrogramWindow` `Bins = N/2` حساب می‌کنه — یک bin اختلاف
**P2.**

### E-45 — `Hilbert` `Analytic` برای `N` فرد `FFT` می‌شکنه
**P2.**

### E-46 — `CaptureFile` `HeaderSize` `20` هاردکد — اگر `Tag 0x49` بیاد `20` نیست
**P2.**

### E-47 — `ScopeTapHub` `LiveTickMaxMs` `int` ولی `Stopwatch` `long` — overflow بعدِ ۲۴ روز
**P3.**

### E-48 — `ChannelCatalog` `AnalogInputCount` `int` ولی `EnfProtocol` `byte` — `255` نشون داده نمیشه
**P3.**

### E-49 — `DistortionMetrics` `SINAD` با `ENBW` اشتباه برای `Kaiser`
**P2.**

### E-50 — `build_project_graph` `158` گره ثابت — `Views` اسکن ناقص (ادامه‌ی `E-30` که هنوز ۱۵۸ه)
**P3.**

---

## جمع‌بندیِ دور پنجم

* **شدت:** **۱×P1** (`E-41` `IsPowerOfTwo(0)`) + ۹×P2 + ۴۰×P3 — **واقعا پولیش.**  
* **روندِ کم شدن:** **۱۲ → ۸ → ۵ → ۲ → ۱** — باگ‌هایِ داده‌ای تقریبا تموم، الان فقط UI/لبه.  
* **وضعیتِ شاخه:** `c4edc90` → این دور هم تو همین راند پچ میشه.

*ممیزیِ دور پنجم — baseline `c4edc90`.*
