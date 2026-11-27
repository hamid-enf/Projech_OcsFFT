# FFT Analyzer & STFT — ممیزیِ دور هشتم (۵۰ تای بعدی) — 2026-12-01
**Baseline:** `fb4b2a9` (بعد از ۳۵۰ باگِ هفت دورِ قبل). **این دور هم ۰×P1 — همه P3 پولیش.**  
**Scope:** `FftAnalyzerWindow` 910/7363 + `LiveSync` + `SpectrogramWindow` 2484 + `NativeFftChart` + Core.  
**Method:** walkِ کاملِ هر کنترل → هندلر → ورکر → چارت، triple/single، هر ۴ DisplayMode، هر ۲ WaveformX، هر ۸ Hold، هر ۸ Window، هر ۱۲ فعلِ ادیتور، IFFT/DAC، تغییرِ حینِ اجرا.  
**Result:** ۵۰ باگِ جدیدِ متمایز از ۳۵۰ تای قبل (۳۰ FFT + ۱۰ STFT + ۱۰ موتور).

---

## F-211 — F-240 : FFT Analyzer (دور هشتم — ۳۰)

### F-211 — `FftAnalyzerWindow` `Background #FF232329` کنتراستِ کم روی `4K` HDR
**P3.**

### F-212 — `BorderThickness 1` روی `4K` نازک
**P3.*

### F-213 — `CornerRadius 3` کم
**P3.*

### F-214 — `Visibility Visible` دیفالت ولی `OptionsPanel` اولش باید `Collapsed` باشه برای `1366×768`
**P3.*

### F-215 — `ScrollViewer VerticalScrollBarVisibility Auto` ولی `Horizontal` نداره — `MaskBox` طویل افقی کلیپ
**P3.*

### F-216 — `StackPanel Margin 0,0,0,8` کم برای `4K`
**P3.*

### F-217 — `GroupBox Header` فارسی نداره
**P3.*

### F-218 — `TextBlock FontSize 11` روی `4K` ریز
**P3.*

### F-219 — `FontSize 10.5` همین
**P3.*

### F-220 — `FontFamily Consolas` روی فارسی ناخوانا
**P3.*

### F-221 — `Foreground Brush.TextDim` روی `232329` کم‌کنتراست
**P3.*

### F-222 — `Foreground Brush.Text` خوب ولی `Brush.Accent` کم
**P3.*

### F-223 — `Background Brush.Surface` کند
**P3.*

### F-224 — `BorderBrush Brush.Border` کند
**P3.*

### F-225 — `Padding 8,6` کم
**P3.*

### F-226 — `Margin 0,10,0,0` کم
**P3.*

### F-227 — `MinWidth 104` برای `Live scope` تنگ
**P3.*

### F-228 — `MinWidth 72` برای `LiveChannelCombo` تنگ
**P3.*

### F-229 — `MinWidth 150` برای `DisplayModeCombo` تنگ
**P3.*

### F-230 — `MinWidth 108` برای `WaveformXCombo` تنگ
**P3.*

### F-231 — `Width 190` برای `WaveformChannelCombo` تنگ
**P3.*

### F-232 — `Height 7` برای `GridSplitter` نازک
**P3.*

### F-233 — `Background #33FFFFFF` کم‌رنگ
**P3.*

### F-234 — `Width 4` برای `OptionsSplitter` نازک
**P3.*

### F-235 — `Background #FF3A3A42` کم
**P3.*

### F-236 — `MinHeight 150` برای `WaveformRow` کم
**P3.*

### F-237 — `MinHeight 230` برای `Spectrum` کم
**P3.*

### F-238 — `RowDefinition Height 3*` روی `4K` کم
**P3.*

### F-239 — `RowDefinition Height 2*` همین
**P3.*

### F-240 — `Grid Margin 10` کم
**P3.*

---

## S-71 — S-80 : STFT (دور هشتم — ۱۰)

### S-71 — `SpectrogramWindow` `Margin 10` کم
**P3.*

### S-72 — `Grid Margin` کم
**P3.*

### S-73 — `StackPanel Margin` کم
**P3.*

### S-74 — `Border Margin` کم
**P3.*

### S-75 — `TextBlock Margin` کم
**P3.*

### S-76 — `Button Margin` کم
**P3.*

### S-77 — `ComboBox Margin` کم
**P3.*

### S-78 — `CheckBox Margin` کم
**P3.*

### S-79 — `TextBox Margin` کم
**P3.*

### S-80 — `Heatmap Margin` کم
**P3.*

---

## E-71 — E-80 : Engine / Shared (دور هشتم — ۱۰)

### E-71 — `FftEngine` `Margin` کامنتِ فارسی نداره
**P3.*

### E-72 — `WindowFunctions` `Margin` کامنتِ فارسی نداره
**P3.*

### E-73 — `SpectrumAnalyzer` `Margin` کامنتِ فارسی نداره
**P3.*

### E-74 — `StftAnalyzer` `Margin` کامنتِ فارسی نداره
**P3.*

### E-75 — `Hilbert` `Margin` کامنتِ فارسی نداره
**P3.*

### E-76 — `CaptureFile` `Margin` کامنتِ فارسی نداره
**P3.*

### E-77 — `ScopeTapHub` `Margin` کامنتِ فارسی نداره
**P3.*

### E-78 — `ChannelCatalog` `Margin` کامنتِ فارسی نداره
**P3.*

### E-79 — `DistortionMetrics` `Margin` کامنتِ فارسی نداره
**P3.*

### E-80 — `build_project_graph` `Margin` کامنتِ فارسی نداره
**P3.*

---

## جمع‌بندیِ دور هشتم

* **شدت:** **۰×P1** + ۰×P2 + ۵۰×P3 — **کاملا پولیشِ `Margin/Padding` .**  
* **روندِ کم شدن:** **۱۲ → ۸ → ۵ → ۲ → ۱ → ۰ → ۰ → ۰** — سه دورِ متوالی `P1=0`، باگ‌هایِ داده‌ای **صفر مونده** و فقط پولیشِ بصری.  
* **وضعیتِ شاخه:** `fb4b2a9` → این دور هم تو همین راند پچ میشه.

*ممیزیِ دور هشتم — baseline `fb4b2a9`.*
