# پرامپت دیباگ کلاود — R282.56 (بخش‌ها: Oscilloscope · FFT · STFT · Waveform Editor · کل پروژه)

> **نحوهٔ استفاده (این بلوک را پست نکن):** کل متنِ بعد از خط جداکننده را کپی کن و همراه مخزن
> (یا با فعال بودن ابزار خواندن فایل) به Claude بده. خروجی‌اش را برگردان تا در خط لولهٔ
> خودمان (قانون B34 — تردید در خروجی مدل‌های دیگر) شاهد به شاهدش را محک بزنیم.

---

## نقش تو

تو یک **ممیز ارشد DSP + WPF/SciChart + .NET** هستی که پروژهٔ **ENF OcsFFT** — یک اسیلوسکوپ/آنالایزر FFT دو کانالهٔ دسکتاپ (WPF روی net10.0-windows با کتابخانهٔ SciChart 8.0.0.27737 و سخت‌افزار برد ENF با نرخ 100 kS/s و 1 MS/s به ازای هر کانال) — را ممیزی عمیق می‌کنی. پروژه سال‌ها زیر بنچ واقعی و با لاگ‌های instrumentation-heavy پالایش شده؛ هیچ چیز را از پیش فرض نکن، همه‌چیز را از کد و لاگ اثبات کن.

## قوانین طلایی پروژه (نقض = گزارش بی‌اعتبار)

1. **شاهد یا سکوت:** هر ادعا باید `file:line` یا یک سطر لاگ پشتوانه‌اش باشد. حدس جدا از واقعیت، با برچسب «فرضیه» بیاید.
2. **census اول است:** هر پدیدهٔ رفتاری ابتدا در سطرهای census لاگ جست‌وجو می‌شود (واژه‌نامه پایین). اگر کمیتی برای دیدنِ یک باگ وجود ندارد، پیشنهاد بده آن کمیتیinstrument شود.
3. **حلقهٔ آینه (mirror) حقیقت است:** دادهٔ جریان در حلقه‌های per-line با epochها (شکاف‌های wire به‌صورت NaN صادقانه) نگهداری می‌شود و همهٔ مصرف‌کننده‌ها (چارت، XY، فسفر، کرسر) از همان یک حقیقت می‌خوانند. هر پیشنهادی که «یک مسیر دادهٔ موازی» بسازد مردود است.
4. **جفت min/max قانون R71:** هیچ نمونه‌ای بین دو min/max جا نمی‌ماند (decimation بدون از دست دادن اکسترمم‌ها).
5. **NaN/Infinity هرگز وارد آرایه‌ها نمی‌شود** (قانون متناهی B53، hold-last با شمارندهٔ WARN).
6. **قانون FIFO-ONCE و wire-clock:** سریس‌های SciChart وسط ران عوض نمی‌شوند؛ شبکهٔ هر کانال با ایندکس مطلق دستگاه می‌چسبد.
7. اگر کدی تغییر می‌دهی، هر سه گیت باید سبز بماند (فرمان‌ها در انتها): static checks 253، mirror 63، self-test 2858. فایل‌های `.cs`/`.xaml` باید **UTF-8 with BOM** بمانند.

## محیط بنچ (واقعی — از لاگ‌ها)

- ویندوز 10 19045 · x64 · GPU: Intel HD 530 (iGPU) · پردازندهٔ رندر SciChart تحت فشار شناخته‌شده است.
- build فعال: R282.55 · نسخهٔ exe 0.1.55 · net10.0.1226.42308 · self-test: 2858/0.
- لاگ‌های زمان اجرا: `%APPDATA%\ENF\OcsFFT\logs\ocsfft-YYYY-MM-DD.log` (یک سطر census در ثانیه).
- پروفایل پرفورمنس: «charts 60 FPS @ 1 M points».

## نقشهٔ کد (نقاط شروع ممیزی)

| بخش | فایل‌ها | اندازه |
|---|---|---|
| **اوسیلوسکوپ** | `OcsFFT_Solution/src/OcsFFT.App/Views/OscilloscopeWindow.xaml.cs` (+ .xaml) | ~13,240 خط |
| **فایساد چارت** | `OcsFFT_Solution/src/OcsFFT.Charting/Views/SimpleLineChart.xaml.cs` | ~3,830 خط |
| **FFT** | `OcsFFT_Solution/src/OcsFFT.App/Views/FftAnalyzerWindow.xaml.cs` + `src/OcsFFT.Core/Fft/` (FftEngine, FftaNative, FftHarmonics, FftMetrics, FftPeakDetector, WindowFunctions, Spectrum*) | ~4,250 + ~4,000 خط |
| **STFT/اسپکتروگرام** | `src/OcsFFT.Core/Fft/StftAnalyzer.cs` · `StftStreamer.cs` + `src/OcsFFT.App/Views/SpectrogramWindow.xaml.cs` | ~1,830 خط |
| **اسکالوگرام (خویشاوند STFT)** | `src/OcsFFT.App/Views/ScalogramWindow.xaml.cs` | ~200 خط |
| **ویفورم ادیتور (ARB)** | `src/OcsFFT.App/Views/ArbWaveEditorWindow.xaml.cs` | ~2,200 خط |
| **تاریخچهٔ تصمیم‌ها** | `docs/DESIGN_R282AT.md` (۳,۶۰۰ خط) · `docs/TASK_LEDGER.md` · `docs/FFT_AUDIT_R277.md` · `docs/FPS_FORENSICS.md` · `docs/ARCHITECTURE.md` | — |

**مطالعهٔ الزامی قبل از گزارش:** `docs/DESIGN_R282AT.md` (قوانین و تاریخچهٔ ۵۵ راندِ آخر) و `docs/TASK_LEDGER.md` — تا چیزهای محکوم‌شده و تعمیرشده را دوباره گزارش نکنی.

## باگ‌های بسته (دوباره گزارش نکن — فقط رگرسیون‌شان را چک کن)

1. **X-Y خالی/منجمد:** دو علت محکوم و تعمیر شد: (B54) فیتِ auto-range خودِ سوییچ به‌عنوان «زوم کاربر» خوانده می‌شد و محور X روی بازهٔ زمانی کهنه پین می‌ماند؛ (B55) `SetParametricData` بی‌قید و شرط mirror خط ۰ (حلقهٔ زندهٔ کانال X) را می‌کشت — حالا قانون VIEW: گرید جریانِ زنده از handoff جان سالم به در می‌برد. آخرین بنچ: `xyg=128` در ۱۲۴ ثانیه، جفت زنده و دنبال‌کنندهٔ نوب.
2. **فسفر persistence:** drain نرخ‌محور با dual-budget (B52/B53) — بنچ تبرئه: `pcnt=6-100/s, pdrop=0`.
3. **خط بی‌نهایت:** قانون متناهی سه‌لایه (B53).
4. **هنگ persistence:** بسته (B52b، بنچ مرگ‌آفرین زنده ماند).
5. **مرگ‌های native (ExecutionEngineException):** جابجا به net10؛ خراب‌کار مسیر payload دادهٔ SciChart بود (B49) — باگ به SciChart گزارش شد.

## موارد باز و مشکوک — از تازه‌ترین لاگ بنچ (۱۴:۳۵ تا ۱۴:۴۲ امروز)

این‌ها را با اولویت بالا بررسی کن؛ این مشاهده‌های واقعی هستند، نه فرضیه:

**(الف) سقوط FPS به ۱-۲ در پنجره‌های بزرگ rolling همراه با تپ FFT زنده.**
سطرهای ۱۴:۴۱:۰۳ تا ۱۴:۴۱:۴۸ با `cfg=2ch/100k/500ms` و `1000ms`:
`fps=1..2 · fmax=438..1053ms · gN=1 · fgap=1053ms · dmax=323..940ms · upd=0/rnd=2 · pin=0 · rwr=0 · tf=1..11 · fft=1 fftms=6ms · pmax=0.0ms · ser=100.0k/ch · mem=456/118MB`.
نکتهٔ عجیب: `pmax=0` و `upd=0` (مسیر رندر چارت ساکت) ولی `dmax=687..940ms` — یعنی هزینهٔ یک‌ثانیه‌ای در خود **drain worker** (نه UI/SciChart) نشسته، در حالی که `tmax=1.4ms` است. کدام مسیر در drain با پنجرهٔ ۱ ثانیه یک کار ~۹۰۰ms می‌سازد؟ (عمیق‌بینی: `ProcessAcquiredChunk`، مسیر تپ FFT زنده `ScopeTapHub`، حلقهٔ retention/grow، `RunningMeasurements` در پنجرهٔ بزرگ، `_deepBuffer`). تاریخچهٔ مرتبط: راند B7، «رانگ ۱ ثانیه در 1M با fps 6 غرق شد — بازنویسی کل span با نرخ pull = 110% ترد UI».

**(ب) لحظه‌های گذرای گارد XY در ورود مود/چرخش نوب.**
تک‌ثانیه‌هایی با `xyg=32` (گارد span) و `xyg=1` (خطِ تکراری!) در ۱۴:۴۰:۱۵-۱۴:۴۰:۳۰ و ۱۴:۴۲:۳۹ — `xyt=X/Y` تقریباً برابر ولی یک تیک drain فاصله (مثلاً 30400/27200). یک ثانیه بعد خودش خوب می‌شود. دو پرسش: آیا `xyg=1` (xLine==yLine) از clamp منفی‌شدن `SelectedIndex` کمبوها در لحظهٔ reflow می‌آید؟ (`SelectedXyXChannel/SelectedXyYChannel` هر دو به 0 کلمپ می‌شوند) و آیا آن یک ثانیهٔ gap واقعاً بی‌ضرر است؟

**(ج) فریز استارتاپ.** دو فریز 1.8-2.7 ثانیه‌ای در ۱۴:۳۵:۴۸ و ۱۴:۳۶:۱۱ (کلاس شناخته‌شدهٔ استارت، هنوز تحویل‌نشده).

**(د) تسک باز T-11 بخش ۲:** «رسم کسری در تایم‌دیویژن‌های پایین» — پوشش ۱/۱۰ تا ۱/۲ پنجره در رانگ‌های کوچک از مبدأ داده.

## ماموریت‌های ممیزی (به این ترتیب عمیق برو)

### ۱. اوسیلوسکوپ (OscilloscopeWindow + SimpleLineChart)
- **درستی محاسبات:** فرمول‌های اندازه‌گیری (Vpp/Mean/RMS/فرکانس/duty — `RunningMeasurements`)، نرمال‌سازی واحد ولت/دیو، deskew و X-position (قانون B17)، decimation بدون اتلاف (R71)، بازسازی sinc (`_sincFactor`)، معیار Epoch و NaN seam، درستی `TrySnapshotXyPair` (جفت‌سازی ایندکس‌مطلق)، heal و `RebuildStreamFromMirror`.
- **باگ‌های ساختاری:** هر جا دو «حقیقت» موازی برای یک داده وجود دارد؛ هر جا حالت UI از snapshot فریز‌شده (`DrainInputs`) جدا می‌خواند؛ race های UI-thread/worker؛ مسیرهای خاموش‌شده یا مرده؛ утеقت‌ها (event handler های unsubscribe‌نشده، آرایه‌های scratch بی‌مالک).
- **پرفورمنس:** هر هزینهٔ per-frame (`OnCompositionFrame`)، per-tick (`OnStreamTick`)، per-pull (drain). آیا قانون quantum بازنویسی (B7) در همهٔ رانگ‌ها برقرار است؟ هزینهٔ `UpdateNavRegion`/Overview؟ `dms/tmax/rmax/smax/pmax` در لاگ‌ها چه می‌گویند؟

### ۲. FFT (FftAnalyzerWindow + Core/Fft)
- **درستی علمی:** پنجره‌ها (`WindowFunctions` — ضریب نرمال‌سازی coherent/incoherent، ENBW، scalloping loss)، مقیاس‌گذاری طیف (dBm/V/پیک)، تفاوت پنجم گیت `fftms=6ms` با نرخ به‌روزرسانی، آشکارساز پیک (`FftPeakDetector`) و درستی interpolation بین binها، هارمونیک‌ها/THD (`FftHarmonics`)، نقشهٔ native (`FftaNative` — pinvoke درست؟ fallback؟)، تمیز بودن zero-padding و بازهٔ نمایش DC/Nyquist.
- **باگ‌های محتمل:** off-by-one در اندیس bin، پنجره‌ای که دوبار اعمال می‌شود، buffer اشتراکی که بین دو پنل قاطی می‌شود، نرخ اعلامی تپ (`AnnounceAcquiredRate`) با نرخ واقعی پردازش.
- **پرفورمنس:** مالیات تپ زنده روی UI (تاریخچهٔ B9: fps 44→32 با fft=1) — بستر `ScopeTapHub`: آیا subscriber ها روی ترد درست pool می‌شوند؟ راه‌های batching؟

### ۳. STFT / اسپکتروگرام (StftAnalyzer, StftStreamer, SpectrogramWindow)
- **درستی علمی:** انتخاب پیش‌فرض hop/overlap، نرمال‌سازی قدرت بر حسب ENBW، colormap و داینامیک رنج dB، رفتار مرز پنجره (پنجرهٔ کوتاه‌شده در انتها)، هم‌راستایی محور زمان با ساعت wire (نه ساعت دریافت)، رفتار با نرخ‌های غیرصحیح (100k/1M).
- **باگ‌های محتمل:** از دست رفتن frameها هنگام فشار، ترتیب ستون‌های heatmap در wrap، کش نشدن ضریب‌های پنجره، تخصیص آرایهٔ جدید به‌ازای هر فریم در مسیر streaming (`StftStreamer`).
- **پرفورمنس:** هزینهٔ SetData هیت‌مپ در SciChart؛ آیا قانون bisect sink (off/slow/drop/budget) همهٔ فراخوانی‌های SetData را پوشش می‌دهد (B51 ادعا می‌کند بله — راستی‌آزمایی کن).

### ۴. ویفورم ادیتور (ArbWaveEditorWindow + مسیر آپلود ARB)
- درستی ریاضی مولد فرم‌ها (sine/sweep/noise/math expression)، محدودیت‌های عمق/نرخ برد، گرد کردن نمونه‌ها به رزولوشن DAC، رفتار editor با فایل‌های بزرگ (loading decimated)، آپلود بی‌درز به برد (بدون glitch)، و ممیزی `docs/AWG_AUDIT_R282l.md` برای یافتن موارد باز مانده.

### ۵. کل پروژه (جاروی افقی)
- deadlock ها و lock-order ها (`_mirrorGates` چندتایی + `_persistRingGate` + UI dispatcher)، الگوهای `volatile`/`Volatile.Read`، cancellation و teardown (`TeardownDevice`/rejoin)، مدیریت حافظهٔ آرایه‌های بزرگ (LOH)، تنظیمات GC (سرعت‌های gen0/1/2 در census چه می‌گویند)، پنجره‌های دیگر (Digital, SignalLab, Correlation, FRA, Impedance, Modulation…) فقط از نظر الگوهای خطای مشترک.
- **ایده‌های FPS:** تکنیک‌های مشخص این دامنه — min/max + LTTB ترکیبی، coalescing بازنویسی با quantum، freeze محور در steady-state، spatial downsampling هیت‌مپ، `ScheduledUpdates`/`SuspendUpdates` SciChart، کاهش فشار GC با buffer pool، رندر نرخ‌تقسیم‌شده برای پنل‌های ثانویه. برای هر ایده: هزینه، سود تخمینی، و ریسک نقض کدام قانون پروژه.

## قالب خروجی (الزامی)

1. **گزارش یافته‌ها** — رتبه‌بندی‌شده (P0 ساختارشکن / P1 کارکرد / P2 کیفیت)، هر یافته: عنوان · شاهد (`file:line` + سطر لاگ) · توضیح مکانیزم · راه‌حل پیشنهادی · سطح اطمینان (مطمئن/محتمل/فرضیه).
2. **پچ‌های پیشنهادی** — برای P0/P1ها به‌صورت diff کامل و کوچک؛ بدون تغییر الگوهای معماری مگر استدلال قوی.
3. **لیست ایده‌ها** — جدا از باگ‌ها: بهبود علمی، تجربهٔ کاربری، پرفورمنس؛ هر کدام با سود/هزینه/ریسک.
4. **آنچه تبرئه شد** — چیزهایی که بررسی کردی و سالم بودند (که دوباره ممیزی نشوند).
5. اگر کدی تغییر دادی: خروجی هر سه گیت (فرمان‌ها پایین) + فهرست فایل‌ها؛گرمی‌های شناخته‌شده: فایل‌های `.cs`/`.xaml` باید BOM داشته باشند؛ کامنت‌ها به سبک موجود (انگلیسی فنی با شمارهٔ راند R282xx).

## واژه‌نامهٔ سطر census (برای خواندن لاگ‌ها)

`fps` فریم‌برثانیه · `fmax/g50/g95/g99/gN` بدترین/صدک‌های گپ فریم · `upd` بازنویسی سریس در ثانیه · `rnd/rwr` رندر/بازنویسی‌های pull-own · `dmax/tmax/rmax/smax/pmax` بدترین هزینهٔ drain/tick/readout/status/pin(ms) · `tf` بقای تیک UI · `pull` نرخ pull واقعی · `xe` لگ هر کانال از لبهٔ زنده · `cov` پوشش کشیده‌شده · `ep/bw` شمار epoch/چانک‌های عقب‌ریخته · `ser` بیشینه نقاط سریس · `mir` پرشدگی mirror · `xyw/xyg/xyn/xyt/xyb` میدان‌های X-Y (پنجره/گارد/نقاط/توتال‌ها/شروع‌ها) · `pcnt/pdrop` پنجره‌های رنگ‌شده/ریختهٔ فسفر · `fft/fftms` تپ FFT زنده و هزینه‌اش · `gen0/1/2` نرخ GC · `mem` بایت خصوصی/هیپ مدیریت‌شده.

## فرمان‌های گیت (PowerShell — روی ماشین بنچ)

```powershell
# static checks (باید: all 253 passed)
python tools\static_checks.py

# behavioral mirror (باید: 63/63 PASS)
python tools\mirrors\mirror_r282at.py

# بیلد + خودآزمون
dotnet build OcsFFT_Solution\src\OcsFFT.App\OcsFFT.App.csproj -p:EnableNet10=true

# دنبالهٔ لاگ زنده
Get-Content "$env:APPDATA\ENF\OcsFFT\logs\ocsfft-$(Get-Date -Format yyyy-MM-dd).log" -Tail 60

# رویدادهای کرش
Get-WinEvent -FilterHashtable @{LogName='Application';Id=1002} -MaxEvents 5 | Format-List TimeCreated,Message
```

## جملهٔ پایانی برای تو

این پروژه با انضباط «هر باگ با شاهد محکوم می‌شود» جلو رفته — تو هم همین‌طور کار کن: اول لاگ، بعد کد، بعد فرضیه با برچسب. بی‌دلیل چیزی را «باگ» نخوان؛ چیزی را که نمی‌فهمی «سالم» هم نخوان. گزارشت باید طوری باشد که مهندس پروژه بتواند هر سطرش را در ۵ دقیقه با کد تطبیق دهد.
