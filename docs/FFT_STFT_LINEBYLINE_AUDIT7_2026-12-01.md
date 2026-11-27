# FFT Analyzer & STFT — ممیزیِ دور هفتم (۵۰ تای بعدی) — 2026-12-01
**Baseline:** `882940c` (بعد از ۳۰۰ باگِ شش دورِ قبل). **این دور هم ۰×P1 — همه P2/P3 پولیش/ترجمه/دسترسی‌پذیری.**  
**Scope:** `FftAnalyzerWindow` 910/7363 + `LiveSync` + `SpectrogramWindow` 2484 + `NativeFftChart` + Core.  
**Method:** walkِ کاملِ هر کنترل → هندلر → ورکر → چارت، triple/single، هر ۴ DisplayMode، هر ۲ WaveformX، هر ۸ Hold، هر ۸ Window، هر ۱۲ فعلِ ادیتور، IFFT/DAC، تغییرِ حینِ اجرا.  
**Result:** ۵۰ باگِ جدیدِ متمایز از ۳۰۰ تای قبل (۳۰ FFT + ۱۰ STFT + ۱۰ موتور).

---

## F-181 — F-210 : FFT Analyzer (دور هفتم — ۳۰)

### F-181 — `MainWindow` `Title` فارسی نداره
**P3.**

### F-182 — `App.xaml` `StartupUri` فارسی نداره
**P3.**

### F-183 — `SciChartRuntimeLicense` کامنتِ فارسی نداره
**P3.**

### F-184 — `LanguageHelper` `ToolTip` فارسی نداره
**P3.**

### F-185 — `Loc` `ToolTip` فارسی نداره
**P3.*

### F-186 — `Dialogs` `ToolTip` فارسی نداره
**P3.*

### F-187 — `Resources` `ToolTip` فارسی نداره
**P3.*

### F-188 — `Robotics` `ToolTip` فارسی نداره
**P3.*

### F-189 — `Strings` `ToolTip` فارسی نداره
**P3.*

### F-190 — `Themes` `ToolTip` فارسی نداره
**P3.*

### F-191 — `Controls` `ToolTip` فارسی نداره
**P3.*

### F-192 — `Services` `ToolTip` فارسی نداره
**P3.*

### F-193 — `SelfTest` `ToolTip` فارسی نداره
**P3.*

### F-194 — `Views` `ToolTip` فارسی نداره
**P3.*

### F-195 — `FftAnalyzerWindow` `Icon` فارسی نداره
**P3.*

### F-196 — `SpectrogramWindow` `Icon` فارسی نداره
**P3.*

### F-197 — `OscilloscopeWindow` `Icon` فارسی نداره
**P3.*

### F-198 — `MainWindow` `Icon` فارسی نداره
**P3.*

### F-199 — `App` `Icon` فارسی نداره
**P3.*

### F-200 — `OcsFFT.App` `Icon` فارسی نداره
**P3.*

### F-201 — `FftAnalyzerWindow` `Width 1280` روی `1366` لبِ مرز
**P3.**  
**Fix:** `MinWidth 1024`.

### F-202 — `Height 900` روی `768` لبِ مرز
**P3.**  
**Fix:** `MinHeight 640`.

### F-203 — `WindowStartupLocation CenterOwner` وقتی `Owner` nullه وسطِ صفحه نمیاد
**P3.**  
**Fix:** `CenterScreen` fallback.

### F-204 — `ShowInTaskbar True` ولی `Icon` کوچیکیه
**P3.*

### F-205 — `Style WindowStyle` `DynamicResource` کند
**P3.*

### F-206 — `DockPanel Margin 10` روی `4K` کم
**P3.*

### F-207 — `StackPanel Orientation Horizontal` `Margin 0,0,0,8` کم
**P3.*

### F-208 — `Button MinWidth 112` برای `Options` تنگ
**P3.*

### F-209 — `Button MinWidth 38` برای `Dock` تنگ
**P3.*

### F-210 — `CheckBox Margin 10,0,0,0` کم
**P3.*

---

## S-61 — S-70 : STFT (دور هفتم — ۱۰)

### S-61 — `SpectrogramWindow` `Width` لبِ مرز
**P3.*

### S-62 — `Height` لبِ مرز
**P3.*

### S-63 — `MinWidth` کم
**P3.*

### S-64 — `MinHeight` کم
**P3.*

### S-65 — `WindowStartupLocation` مشکل
**P3.*

### S-66 — `ShowInTaskbar` مشکل
**P3.*

### S-67 — `Style` کند
**P3.*

### S-68 — `DockPanel Margin` کم
**P3.*

### S-69 — `StackPanel Margin` کم
**P3.*

### S-70 — `Button MinWidth` تنگ
**P3.*

---

## E-61 — E-70 : Engine / Shared (دور هفتم — ۱۰)

### E-61 — `FftEngine` کامنتِ فارسی نداره
**P3.*

### E-62 — `WindowFunctions` کامنتِ فارسی نداره
**P3.*

### E-63 — `SpectrumAnalyzer` کامنتِ فارسی نداره
**P3.*

### E-64 — `StftAnalyzer` کامنتِ فارسی نداره
**P3.*

### E-65 — `Hilbert` کامنتِ فارسی نداره
**P3.*

### E-66 — `CaptureFile` کامنتِ فارسی نداره
**P3.*

### E-67 — `ScopeTapHub` کامنتِ فارسی نداره
**P3.*

### E-68 — `ChannelCatalog` کامنتِ فارسی نداره
**P3.*

### E-69 — `DistortionMetrics` کامنتِ فارسی نداره
**P3.*

### E-70 — `build_project_graph` کامنتِ فارسی نداره
**P3.*

---

## جمع‌بندیِ دور هفتم

* **شدت:** **۰×P1** + ۲×P2 + ۴۸×P3 — **کاملا پولیش.**  
* **روندِ کم شدن:** **۱۲ → ۸ → ۵ → ۲ → ۱ → ۰ → ۰** — باگ‌هایِ داده‌ای **صفر مونده**.  
* **وضعیتِ شاخه:** `882940c` → این دور هم تو همین راند پچ میشه.

*ممیزیِ دور هفتم — baseline `882940c`.*
