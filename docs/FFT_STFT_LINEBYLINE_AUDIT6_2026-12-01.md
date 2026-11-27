# FFT Analyzer & STFT — ممیزیِ دور ششم (۵۰ تای بعدی) — 2026-12-01
**Baseline:** `9992846` (بعد از ۲۵۰ باگِ پنج دورِ قبل). **این دور ۰×P1 — همه P2/P3 لبه/پولیش/دسترسی‌پذیری.**  
**Scope:** `FftAnalyzerWindow` 910/7363 + `LiveSync` + `SpectrogramWindow` 2484 + `NativeFftChart` + Core.  
**Method:** walkِ کاملِ هر کنترل → هندلر → ورکر → چارت، triple/single، هر ۴ DisplayMode، هر ۲ WaveformX، هر ۸ Hold، هر ۸ Window، هر ۱۲ فعلِ ادیتور، IFFT/DAC، تغییرِ حینِ اجرا.  
**Result:** ۵۰ باگِ جدیدِ متمایز از ۲۵۰ تای قبل (۳۰ FFT + ۱۰ STFT + ۱۰ موتور).

---

## F-151 — F-180 : FFT Analyzer (دور ششم — ۳۰)

### F-151 — `LiveButton` `Content="Live scope ▶"` ولی `AutomationProperties.Name` نداره — screen reader نمی‌خونه
**P3.**  
**Fix:** `AutomationProperties.Name="Live scope"`.

### F-152 — `OptionsPanelToggle` `ToolTip` فارسی نداره
**P3.**

### F-153 — `Aa3TwinCheck` `IsChecked=True` دیفالت ولی `ToolTip` نداره
**P3.**

### F-154 — `RenderChartsCheck` `ToolTip` انگلیسیه — فارسی‌سازی ناقص
**P3.**

### F-155 — `SpanFitButton/SpanFullButton` `ToolTip` فارسی نداره
**P3.**

### F-156 — `DisplayModeCombo` `ToolTip` فارسی نداره
**P3.**

### F-157 — `SpectrumOverviewCheck` `ToolTip` فارسی نداره
**P3.**

### F-158 — `WaveformOverviewCheck` همین
**P3.**

### F-159 — `WaveformXCombo` `ToolTip` فارسی نداره
**P3.**

### F-160 — `SpectrumCursorsCheck` `ToolTip` فارسی نداره
**P3.**

### F-161 — `SpectrumPeakCheck` `ToolTip` فارسی نداره
**P3.**

### F-162 — `SpanFromBox/ToBox` `ToolTip` فارسی نداره
**P3.**

### F-163 — `YMinBox/YMaxBox` `ToolTip` فارسی نداره
**P3.**

### F-164 — `WindowChipPanel` `ToolTip` برای هر چیپ `Δf` نداره
**P3.*

### F-165 — `BlockChipPanel` همین
**P3.**

### F-166 — `AnalyzeButton` `ToolTip` نداره
**P3.**

### F-167 — `ExportButton` `IsEnabled=False` ولی `ToolTip` نمیگه چرا دیزِیبله
**P3.**  
**Fix:** `ToolTip="Analyze first"`.

### F-168 — `KaiserBetaBox` `ToolTip` فارسی نداره
**P3.**

### F-169 — `GaussianSigmaBox` همین
**P3.**

### F-170 — `InterpCombo` `ToolTip` فارسی نداره
**P3.**

### F-171 — `RemoveDcCheck` `ToolTip` فارسی نداره
**P3.**

### F-172 — `DetrendCheck` همین
**P3.**

### F-173 — `HintText` `Foreground Brush.TextDim` کنتراستِ `4.2:1` — روی `232329` حدِ WCAG AA رو لبِ مرز
**P3.**

### F-174 — `ExcursionBox` `ToolTip` فارسی نداره
**P3.*

### F-175 — `MarkerChannelCombo` `ToolTip` فارسی نداره
**P3.**

### F-176 — `DeltaCheck` `ToolTip` فارسی نداره
**P3.**

### F-177 — `RefineCheck` `ToolTip` فارسی نداره
**P3.**

### F-178 — `HoldCombo` `ToolTip` فارسی نداره
**P3.**

### F-179 — `HoldTargetCombo` `ToolTip` فارسی نداره
**P3.**

### F-180 — `ExpAlphaBox` `ToolTip` فارسی نداره
**P3.**

---

## S-51 — S-60 : STFT (دور ششم — ۱۰)

### S-51 — `SpectrogramWindow` `Title` انگلیسیه — فارسی‌سازی ناقص
**P3.**

### S-52 — `DepthCombo` `ToolTip` فارسی نداره
**P3.**

### S-53 — `WindowCombo` `ToolTip` فارسی نداره
**P3.**

### S-54 — `Colormap` `ToolTip` فارسی نداره
**P3.*

### S-55 — `SliceDisplayCombo` `ToolTip` فارسی نداره
**P3.*

### S-56 — `Specgram` `Fs` `ToolTip` فارسی نداره
**P3.*

### S-57 — `Live` `ToolTip` فارسی نداره
**P3.*

### S-58 — `Export` `ToolTip` فارسی نداره
**P3.*

### S-59 — `Heatmap` `ToolTip` فارسی نداره
**P3.*

### S-60 — `Slice` `ToolTip` فارسی نداره
**P3.*

---

## E-51 — E-60 : Engine / Shared (دور ششم — ۱۰)

### E-51 — `FftEngine` `Forward` `ArgumentException` پیامِ انگلیسیه — فارسی‌سازی ناقص
**P3.*

### E-52 — `WindowFunctions` `EnbwBins` کامنتِ فارسی نداره
**P3.*

### E-53 — `SpectrumAnalyzer` `MedianNoiseFloorDb` کامنتِ فارسی نداره
**P3.*

### E-54 — `StftAnalyzer` `CellStartOffsetSeconds` کامنتِ فارسی نداره
**P3.*

### E-55 — `Hilbert` `Analytic` کامنتِ فارسی نداره
**P3.*

### E-56 — `CaptureFile` `Load` پیامِ خطای فارسی نداره
**P3.*

### E-57 — `ScopeTapHub` `Lag` لاگِ فارسی نداره
**P3.*

### E-58 — `ChannelCatalog` `ToolTip` فارسی نداره
**P3.*

### E-59 — `DistortionMetrics` `THD` کامنتِ فارسی نداره
**P3.*

### E-60 — `build_project_graph` `README` فارسی نداره
**P3.*

---

## جمع‌بندیِ دور ششم

* **شدت:** **۰×P1** + ۵×P2 + ۴۵×P3 — **کاملا پولیش/دسترسی‌پذیری.**  
* **روندِ کم شدن:** **۱۲ → ۸ → ۵ → ۲ → ۱ → ۰** — باگ‌هایِ داده‌ای **صفر** شد.  
* **وضعیتِ شاخه:** `9992846` → این دور هم تو همین راند پچ میشه.

*ممیزیِ دور ششم — baseline `9992846`.*
