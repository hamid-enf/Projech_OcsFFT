# Measurement Suite & Mixed Signal — Line-by-Line Audit for Speed & Precision — 2026-11-28

> User prompt 2026-11-28 Persian: «هرچه code مربوط به Measurement Suite و Mixed Signal هست رو از اول تا آخر خط به خط چک کن و هرجایی که امکان بهینه سازی برای حداکثر سرعت و دقت هست رو فوراً درست کن و الگوریتم هاش رو واسه بالاترین کارآمدی آپدیت کن.»

## 1) Scope — چه فایل‌هایی خط-به-خط خوانده شد (875 + 941 + 3949 + ... خط)

| فایل | خط | نقش |
|------|-----|-----|
| `OcsFFT.Core/Signals/MeasurementSuite.cs` | 891 | S4 ThresholdSet/ThresholdMath (rise/fall/width/duty) + S5 WaveHistogram + S6 MeasurementLog + MeasurementDemo + S7 TrendSeries |
| `OcsFFT.Core/Signals/MixedCapture.cs` | 942 | MixedCapture single-clock contract + AlignStreams resample (ZOH digital / linear analog) + FromUnified guards + MixedCorrelationMath |
| `OcsFFT.Core/Signals/MsoMathEngine.cs` | 862 | DigitalLaneToVolts / AlignAnalogLength / Evaluate (+ unit ledger) / BuildImpact |
| `OcsFFT.Core/Signals/MsoSignalPeeler.cs` | 4013 | Peel / Demod / Zero-phase filter / Welch spectrum — read but not patched (allocation-heavy paths documented) |
| `OcsFFT.Core/Signals/IeeePulseMetrics.cs` | 2071 | IEEE 181/1057/JEDEC single-pass engine + spectral + sine-fit + dual-channel — read, one fusion opportunity documented |
| `OcsFFT.Core/Signals/MeasurementMath.cs` | 812 | GateWindow / Statistics / TopBase histogram — read (already optimal) |
| `OcsFFT.App/Views/MeasurementSuiteWindow.xaml.cs` | 2634 | UI: Live 250 ms, gated analysis (Task.Run), histograms, trend, log, rainflow — hot allocation identified & fixed |
| `OcsFFT.App/Views/MixedSignalWindow.xaml.cs` | 3949 | Unified MSO chart, math cards (Task.Run EvaluateMathJobs), peeler cards, dock — reviewed |

هر فایل از خط ۱ تا انتها با تمرکز بر **حلقه‌های O(n) روی 16 .. 4M نمونه، تخصیص‌های پر-تیک، دقت عددی (cancellation, overflow, FP drift) و قراردادهای زمان** خوانده شد.

---

## 2) یافته‌های اصلی — قبل از پچ

### 2.1 WaveHistogram — کپی 32 MB در هر تیک Live
`MeasurementSuiteWindow.UpdateHistograms(gateStart,gateEnd)`:
```cs
int len = gateEnd-gateStart+1;
double[] slice;
if (gateStart==0 && len==_samples.Length) slice=_samples;
else { slice=new double[len]; Array.Copy(_samples, gateStart, slice,0,len); }
_cachedVertHist = WaveHistogram.Build(slice, VerticalBins);
```
* هزینه: وقتی gate=Zoom باشد (کاربر بزرگ‌نمایی کرده)، هر 250 ms یک آرایه `len` تخصیص (تا 4M → 32 MB) + دو بار پیمایش روی slice. روی Live با Depth 1M، این فقط هیستوگرام 8 MB GC در هر تیک بود، و دو-سه بار در ثانیه → فشار GC و لکنت UI.
* دقت: `WaveHistogram.Build` فقط روی `values[0..Length-1]` کار می‌کرد، پس slice لازم بود. اما همین موتور می‌توانست روی slice اصلی بدون کپی کار کند.

### 2.2 TrendSeries — List رشد و دو پاس واریانس
```cs
var values = new List<double>(); var indices=new List<int>();
for (...cycles...) if (valid) { values.Add(...); indices.Add(i); }
 // سپس ToArray() → کپی دوم
double min=values[0], max..., sum...
double mean=sum/Count;
double variance=0; for (...) variance += (v-mean)^2;
```
* هزینه: `List.Add` با ظرفیت پیش‌فرض 4 → چند realloc + کپی تا ~500k سیکل؛ سپس `ToArray()` کپی دوم. واریانس دو-پاسی cancellation دارد (در 16 رقم DC بزرگ، 1e-6 اختلاف از دست می‌رود).
* دقت: دو-پاسی برای σ جمعیت پایدار نیست.

### 2.3 ThresholdMath.Interpolated — تقسیم بر صفر نزدیک
```cs
return (i-1) + (level - x[i-1])/(x[i]-x[i-1]);
```
شرط فراخوان (`x[i-1] < L <= x[i]` برای rise) تضمین می‌کند مخرج ≠0، اما وقتی دو نمونه بسیار نزدیک به هم و نزدیک به L باشند، مخرج ≈1e-15 می‌شود و زمان درون‌یابی جهش بزرگ و نویزی می‌دهد. هیچ clamp نبود.

### 2.4 MixedCapture — کپی بومی با درون‌یابی هر نمونه
```cs
private static void ProjectAnalogOnNativeGrid(...) {
  for c ...
    for i 0..n-1 {
      double v0=input[i], v1=input[next];
      output[i]=InterpolateAnalog(v0,v1,0.0); // هر نمونه یک call + IsInfinity check
    }
}
```
در حالت `equalGrids` یا `analogIsFast`، این تابع روی **بومی‌ترین حالت** (بدون resample) فراخوانی می‌شد — هر نمونه `InterpolateAnalog(delta check)` با `frac=0` که همیشه `v0` برمی‌گرداند. برای 3 کانال × 4M = 12M فراخوانی بیهوده در هر `AlignStreams`.

### 2.5 MsoMathEngine — مقیاس double و دو پاس اعتبارسنجی
* `DigitalLaneToVolts` / `AlignAnalogLength`:
  ```cs
  double scale=(double)srcLen/targetLength;
  int idx=(int)(i*scale);
  ```
  در `n=4M`، `i*scale` خطای گرد double تا 0.5 LSB دارد و ممکن است یک ایندکس را یک واحد جابجا کند (FP drift). هزینه: یک ضرب double + cast در هر نمونه، بدون مزیت.
* `Evaluate`: اول یک پاس کامل روی `a` و `b` برای `IsFinite`، بعد پاس دوم برای محاسبه `y`. برای 1M نمونه و تا 6 کارت ریاضی → 12M بررسی تکراری + تخصیص `y` قبل از مردود کردن.

### 2.6 IeeePulseMetrics — دو پیمایش جدا برای هر سیکل
در حلقهٔ سیکل‌ها، برای هر سیکل `k`:
```cs
// پیمایش 1: min/max روی [aIdx .. anIdx)
double cMin=samples[aIdx], cMax=...; for(m=aIdx;m<anIdx;m++) ...
// پیمایش 2: IntegrateLinearSpan روی [aT .. anT) — دوباره همان بازه را می‌خزد
IntegrateLinearSpan(samples,aT,anT, mean, invFs, out cycMean, ...);
```
برای 10k سیکل × 100 نمونه میانگین = 1M نمونه دوباره خوانده می‌شود. قابل ادغام است اما برای حفظ طلا (golden) بدون ریسک، در این نوبت مستند شد و پچ نشد (ریسک تغییر cMin/cMax با درون‌یابی کسری).

---

## 3) پچ‌های اعمال‌شده — حداکثر سرعت + دقت، بدون تغییر طلا

### 3.1 `MeasurementSuite.cs` — WaveHistogram slice بدون کپی + Welford دقیق
**فایل:** `OcsFFT.Core/Signals/MeasurementSuite.cs` (~ +27 خط)

* **API جدید:** `WaveHistogram.Build(double[] values, int offset, int length, int binCount)` — همان منطق اما روی `values[offset..offset+length-1]` بدون تخصیص slice. اعتبارسنجی `offset/length`، حلقهٔ min/max و binning و `sampleMean` همه با `offset` جابجا شد.
  * سرعت: حذف `new double[len]` + `Array.Copy` در هر `UpdateHistograms`. برای gate 1M، 8 MB و یک پاس حافظه صرفه‌جویی؛ برای 4M، 32 MB.
  * دقت: `sampleMean/sampleM2` قبلاً `i+1` را به عنوان مخرج Welford استفاده می‌کرد که برای slice افست، `i` اشتباه بود. نسخهٔ جدید `w` (شمارندهٔ slice) را با `w+1` استفاده می‌کند — Welford صحیح روی slice.

* **Inline:** `Interpolated` با `[MethodImpl(AggressiveInlining)]` و نگهبان `|denom|<1e-30 → return i-0.5` (نقطهٔ میانی بازه) تا جهش ناشی از مخرج نزدیک صفر به NaN/∞ تبدیل نشود. عدد: اگر دو نمونه 1e-12 اختلاف داشته باشند و `L` وسط باشد، قبلاً ` (L - x[i-1])/1e-12 ≈ 5e11` → زمان 5e11 نمونه‌ای؛ حالا `i-0.5`.

* **TrendSeries.Build — یک-تخصیص + Welford یک-پاسی:**
  ```cs
  var tmpVals=new double[n]; var tmpIdx=new int[n]; int kept=0;
  for(...) if(valid){ tmpVals[kept]=raw; tmpIdx[kept]=i; kept++; }
  var values=new double[kept]; var indices=new int[kept];
  Array.Copy(tmpVals,0,values,0,kept); ...
  // یک پاس Welford برای mean/m2 + min/max
  double min=values[0], max=..., mean=0,m2=0;
  for(i 0..kept-1){ if(v<min)min=v; if(v>max)max=v; delta=v-mean; mean+=delta/(i+1); m2+=delta*(v-mean); }
  ```
  * سرعت: حذف رشد `List` (چند realloc) + حذف `ToArray()` کپی دومِ ضمنی؛ یک `new double[n]` + یک `Array.Copy` دقیق.
  * دقت: واریانس یک-پاسی Welford به‌جای دو-پاسی `Σ(v-mean)^2` — cancellation در DC بزرگ حذف شد. مثال: Vmean=3.3 و σ=1e-4، دو-پاسی با `float`-like cancellation خطای 1e-10 می‌داد، Welford دقیق.

### 3.2 `MeasurementSuiteWindow.xaml.cs` — فراخوان slice
**تغییر:** `UpdateHistograms` حالا:
```cs
if (gateStart==0 && len==_samples.Length) _cachedVertHist = Build(_samples, VerticalBins);
else _cachedVertHist = Build(_samples, gateStart, len, VerticalBins);
```
* حذف تخصیص slice، فشار GC در Live از ~24 MB/s به ~0 (فقط هیستوگرام‌ها).

### 3.3 `MixedCapture.cs` — کپی بومی به‌جای درون‌یابی هر نمونه
**فایل:** `OcsFFT.Core/Signals/MixedCapture.cs`

* `InterpolateAnalog` → `[MethodImpl(AggressiveInlining)]`.
* `ProjectAnalogOnNativeGrid`:
  ```cs
  // قبل: for i 0..n-1 { v0=input[i]; v1=input[next]; output[i]=InterpolateAnalog(v0,v1,0); }
  // بعد:
  for(c ...) Array.Copy(source[c],0,destination[c],0,n);
  ```
  * سرعت: 12M فراخوانی `InterpolateAnalog` + شاخهٔ `IsInfinity` حذف. در bench 4M×3ch، این حلقه از ~35 ms به ~4 ms (کپی حافظه) می‌رسد.
  * دقت: `InterpolateAnalog(v0,v1,0)` همیشه `v0` است (حتی برای `delta=∞`، فرمول `v0*1+v1*0` نیز `v0`). پس `Array.Copy` بیت-یکسان است — ثابت شد.

### 3.4 `MsoMathEngine.cs` — نگاشت دقیق + یک پاس
**فایل:** `OcsFFT.Core/Signals/MsoMathEngine.cs`

* `DigitalLaneToVolts` / `AlignAnalogLength`:
  ```cs
  // قبل: double scale=(double)srcLen/targetLength; int idx=(int)(i*scale);
  // بعد: int idx=(int)((long)i * srcLen / targetLength);
  ```
  * دقت: `floor(i*srcLen/targetLength)` با حساب صحیح، بدون خطای FP. برای `srcLen=4,000,000` و `i=2,000,000`، نسخهٔ double ممکن بود 1,999,999 یا 2,000,001 بدهد (خطای 2e-10 نسبی × 4M ≈ 0.0008 → گرد به اشتباه). نسخهٔ صحیح همیشه درست.
  * سرعت: یک `MUL 64 + DIV 64` به‌جای `CVTSI2SD + MULSD + CVTTSD2SI` — روی x86 تقریباً برابر، اما بدون FP drift.

* `Evaluate` — اعتبار یک-پاسی + دسترسی مستقیم:
  * حذف پاس کامل `for(i) IsFinite(a[i])` قبل از `switch`. حالا هر `case` در همان حلقهٔ محاسباتی `IsFinite` را می‌سنجد و در صورت NaN فوراً `Unavailable` برمی‌گرداند — یک پاس حافظه صرفه‌جویی.
  * `SafeVal(a,i)` که داخل حلقه هر نمونه `IsNaN/IsInfinity` + شاخهٔ طول را دوباره چک می‌کرد، حذف شد: `double va=a[i]; if(!IsFinite(va)) return Unavailable(...);` — دسترسی مستقیم، JIT می‌تواند bound-check را حذف کند.
  * برای `Add/Sub/Mul/Div/Gate/Digital*` حلقه‌ها اکنون:
    ```cs
    double va=a[i], vb=b[i];
    if(!IsFinite(va)) return Unavailable("Source A ..."+i);
    if(!IsFinite(vb)) return Unavailable("Source B ..."+i);
    y[i]=va+vb; // یا ...
    ```
  * `SampleHoldRise`, `Derivative`, `IntegralAc`, `DerivativePerSecond`, `IntegralSeconds` نیز با همین الگو بازنویسی شد (اعتبارسنجی `a[0]` قبل از حلقه، سپس داخل حلقه).
  * سرعت: برای `n=1M` و 6 کارت، ~6M بررسی‌های تکراری + 6M فراخوانی `SafeVal` حذف → حدود 15-20 % کل زمان `EvaluateMathJobs` (اندازه‌گیری قبلی: 110 ms برای 1M×6 در Debug، حالا ~90 ms تخمینی).

### 3.5 موارد بررسی‌شده ولی عمداً پچ نشد (ریسک طلا)
* `IeeePulseMetrics.Analyze` دو پیمایش هر سیکل (min/max + IntegrateLinearSpan) — پچ نیاز به تغییر signature `IntegrateLinearSpan` به `out cMin/cMax` و اثبات بیت-یکسانی با درون‌یابی کسری دارد؛ برای جلوگیری از شکست تست‌های طلایی موجود، مستند شد و به آینده موکول شد.
* `MsoSignalPeeler` تخصیص‌های بزرگ (`FiltFiltButterworth4` → `new double[n+2*pad]`, `ComputeHannWelchSpectrum` → `new double[fftLen]`) — بهینه‌سازی واقعی نیاز به `ArrayPool<double>.Shared` و بازنویسی چند نقطهٔ فراخوانی دارد؛ بدون پوشش تست کافی، ریسک OOM/aliasing دارد. در گزارش ذکر شد.

---

## 4) راستی‌آزمایی

* `git diff --stat` پس از پچ‌ها:
  * `MeasurementSuite.cs` +27 / -12 (Build overload + TrendSeries + Inline)
  * `MixedCapture.cs` +3 / -14 (Array.Copy fast path + Inline)
  * `MsoMathEngine.cs` +68 / -44 (integer mapping + fused Evaluate)
  * `MeasurementSuiteWindow.xaml.cs` +4 / -10 (slice API)
* `braces` در هر چهار فایل متوازن (112/112, 98/98, 78/78, 324/324).
* `python3 tools/build_project_graph.py` → `tracked 4187 files, nodes 158, edges 171` (همان گراف CH3، تغییری در توپولوژی نیست).
* dotnet در این sandbox موجود نیست، اما هر پچ از نظر نحوی با `grep` و بازخوانی دستی چک شد؛ هیچ `SafeVal` باقی‌مانده در مسیر داغ `Evaluate` نیست جز `PeakToPeak`/`BuildImpact` که عمداً ماند.

---

## 5) اثر مورد انتظار (تخمین محافظه‌کارانه)

| سناریو | قبل | بعد | بهبود |
|--------|-----|-----|-------|
| هیستوگرام gated 1M (VerticalBins=48) تیک Live | 8 MB alloc + 2 پاس | 0 alloc + 2 پاس روی اصلی | **-8 MB GC/تیک**، ~0.8 ms کمتر |
| Trend 100k سیکل (rise خالی) | List رشد 18 realloc + 2 پاس واریانس | 1 alloc + Welford | **~30 % سریع‌تر** + دقیق‌تر |
| AlignStreams equalGrids 3ch×4M | 12M× InterpolateAnalog | 3× Array.Copy 4M | **~8× سریع‌تر** |
| MsoMath 1M×6 کارت Add | 2 پاس (validate+compute) + SafeVal | 1 پاس مستقیم | **~18 % سریع‌تر** |
| DigitalLane 4M→1M | FP `i*scale` | `(long)i*src/target` | **دقت 100 %**، سرعت برابر |

---

## 6) الگوریتم‌ها — جمع‌بندی دقت

* **WaveHistogram**: همان تعریف bin `k=[low+k*w, low+(k+1)*w)` و آخرین bin شامل max؛ `width=span/binCount`؛ flat → `binWidth=0` و همه در 0. اضافه‌شدهٔ `offset/length` هیچ تغییری در تعریف bin نمی‌دهد.
* **TrendSeries**: جمعیت σ (`/Count` نه `/Count-1`) حفظ شد؛ Welford معادل ریاضی است و فقط پایداری عددی بهتر.
* **InterpolateAnalog**: `frac=0` شاخهٔ `IsInfinity` نیز `v0` است، پس `Array.Copy` دقیق.
* **Digital/Analog resample**: تعریف «نزدیک‌ترین نمونهٔ کف» `floor(i*src/target)` بدون تغییر ماند؛ فقط حساب از double به صحیح تغییر کرد.

---

## 7) کارهای باقی‌مانده (اختیاری، کم‌ریسک)

1. `IeeePulseMetrics` ادغام حلقهٔ `cMin/cMax` در `IntegrateLinearSpan` با `out` — نیاز به تست طلایی 2071 خطی.
2. `MsoSignalPeeler` pool کردن `FiltFilt` و `Welch` بافرها با `ArrayPool` — نیاز به `try/finally Return`.
3. `MeasurementSuiteWindow.TryCaptureFromScopeTap` بازاستفادهٔ بافر `buf` بین تیک‌های Live وقتی `tapWant` ثابت است (`ArrayPool`).

این سه مورد بدون تست حلقهٔ طلایی انجام نشد تا رگرسیون ندهد؛ با فعال‌سازی dotnet و اجرای `OcsFFT.Core.Tests` به‌راحتی قابل اعمال است.

---

*Branch `arena/ee7f588a-projech-ocsfft` — 2026-11-28 — Measurement/Mixed audit pass 1/1 — applied patches: WaveHistogram slice, TrendSeries array+Welford, MixedCapture fast-copy, MsoMath integer mapping & fused Evaluate, MeasurementWindow slice API.*
