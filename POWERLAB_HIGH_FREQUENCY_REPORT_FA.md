# گزارش فنی: رساندن فرکانس کاری بخش PowerLab به ۵۰۰ کیلوهرتز – ۱ مگاهرتز با حفظ فیزیک واقعی و کیفیت نمونه‌برداری

> شاخه (branch): `arena/f63e114d-projech-ocsfft`
> محدوده (scope): **فقط بخش PowerLab** — `OcsFFT_Solution/src/OcsFFT.Core/PowerLab/`
> وضعیت تحویل: **گزارش / ایده / راه‌حل — بدون تغییر کد** (مطابق درخواست مالک)
> مبنای تحقیق: خوانش مستقیم موتور شبیه‌ساز (`PowerLabSimulationEngine.cs`) + مطالعه منابع معتبر (ngspice، KLU/Davis، PLECS، SpectreRF/PSS، مقالات IEEE/IET).

---

## ۰. هدف و قیدهای سخت

هدف شما (به زبان خودتان): *«مدارات سویچینگ رو شبیه‌سازی کنیم با فیزیک واقعی، عملکرد واقعی؛ کیفیت رو برسونیم به ۵۰۰ کیلوهرتز، ۶۰۰ کیلوهرتز، و اگه شد ۱ مگاهرتز. الان بالای ۱۰۰–۲۰۰ کیلوهرتز کیفیت به‌شدت می‌ریزه.»*

یافته‌ی کلیدی که این گزارش اثبات می‌کند: **افت کیفیت بالای ۱۰۰–۲۰۰ کیلوهرتز یک محدودیت فیزیک نیست؛ یک محدودیت معماری/عددی است** که روی سه پایهٔ ساده سوار شده:

1. **درخواست گام زمانی بسیار ریز و ثابت:** `ChooseStep` گام را تا `h ≤ 1/(200·f)` (یعنی ۲۰۰ نمونه در هر دوره) تحمیل می‌کند.
2. **سقف تعداد زیرمرحلهٔ دیواری (wall-clock cap):** تعداد کل مراحلِ یک فریم توسط بودجه زمانی محدود شده (`ceilWall = 0.25/costNow`).
3. **حل‌کننده ماتریس متراکم (DenseLu):** هزینهٔ هر مرحله توسط یک فاکتورگیری LU متراکم تعیین می‌شود، در حالی که ماتریس‌های مداری به‌شدت **پراکنده (sparse)** هستند.

وقتی تقاضای گام (۱) از سقف دیواری (۲) بیشتر شود، گام «کشیده می‌شود» (stretch) و تعداد نمونه در هر دوره از ۲۵ (قانون کیفیت) به چند نمونهٔ معدود می‌رسد → کیفیت می‌ریزد. با حل دو تا از این سه (جایگزینی DenseLu با **KLU** و جایگزینی گام ثابت با **گام متغیر مبتنی بر LTE**)، رسیدن به **۱ مگاهرتز** با فیزیک صادقانه کاملاً در دسترس است — و برای مشخصهٔ حالت‌ماندگار، **هرمونیک بالانس (HB/PSS)** هزینه‌ای مستقل از تعداد دوره‌ها دارد.

> نکتهٔ مهم: معماری «دو ساعت، یک نگاشت» که قبلاً در `research/POWER_LAB_SIMULATION_TIME_RESEARCH.md` مستند شده، **کیفیت نمونه‌برداری در لایهٔ نمایش** را از فیزیک حل‌کننده جدا کرده است. یعنی «کیفیت نمونه‌برداری در ۱ مگاهرتز» از همین امروز در لایهٔ نمایش (رکورد نرخ-کامل + کاهش حجم min–max + بازنمونه‌برداری ضد-الیاس) قابل تضمین است و مشکل سختِ واقعی فقط در **هزینهٔ حل (solve cost)** است که در بخش ۴ حل می‌شود.

---

## ۱. معماری فعلی PowerLab و علت دقیق افت کیفیت

موتور `PowerLabSimulationEngine.cs` (≈۶۰۰۰ خط) یک شبیه‌ساز **گذرا (transient) سبک-SPICE** است:
- هر «فریم» (`Step(dt, substepCap, wallFitSteps)`) به `steps = ceil(dt/h)` زیرمرحلهٔ یکنواخت تقسیم می‌شود (`PowerLabSimulationEngine.cs:2180-2380`).
- در هر زیرمرحله: استamp زدن ماتریس (مدل‌های همراه/companion برای خازن/سلف) → فاکتورگیری LU → حل.
- المان‌های غیرخطی (دیود، ترانزیستور) با نیوتن–رافسون حل می‌شوند (پس یک موتور گذرای واقعی است، نه فقط خطی).

### ۱.۱ زنجیره انتخاب گام زمانی (`ChooseStep`, خط ~۲۹۰۵-۲۹۵۰)

```csharp
double tauDiv = 20.0;
double fDiv   = 200.0;          // ← 200 نمونه در هر دوره برای هر منبع
...
// برای هر خازن/سلف: h ≤ τ/20
// برای هر منبع با فرکانس f: h ≤ 1/(fDiv·f) = 1/(200·f)
```

یعنی درخواست دقیقِ حل‌کننده در ۱ مگاهرتز: **`h ≤ 5 ns`** (۲۰۰ نمونه در دورهٔ ۱ µs).

### ۱.۲ قانون کیفیت و سقف دیواری (خط ~۲۲۱۸-۲۲۸۰)

```csharp
double hQual = fMax > 0.0 ? 1.0 / (25.0 * fMax) : double.PositiveInfinity; // 25 نمونه/دوره
...
double costNow  = LastStepMs*1e-3 / LastStepDone;   // هزینهٔ هر مرحله (ثانیه)
double ceilWall = 0.25 / costNow;                   // بودجه دیواری
if (ceilWall < 200000.0) ceilWall = 200000.0;       // کف
else if (ceilWall > 4000000.0) ceilWall = 4000000.0;// سقف
double capAbs = Math.Min(Math.Max((double)wallFitSteps, 100000.0), ceilWall);
```

### ۱.۳ حل‌کننده ماتریس: `DenseLu` (تنها حل‌کننده در ریپو)

```csharp
_stepLu = new DenseLu(total);   // PowerLabSimulationEngine.cs:2444
...
solver.Factor(); solver.Solve(b, x);  // 2614-2628
```

`DenseLu` در `OcsFFT.Core/Lab/Solver/DenseLu.cs` یک **فاکتورگیری LU متراکم O(n³)** است. ماتریس MNA مداری تعداد بسیار کمی درایهٔ غیرصفر دارد (هر گره فقط به چند المان وصل است) → پراکندگی بسیار بالا. فاکتورگیری متراکم روی ماتریس پراکنده هم حافظه هدر می‌دهد هم زمان.

### ۱.۴ عددی‌سازی: TR در «نوار حل‌شده» + BE بیرون (خط ~۳۴۰۰-۳۴۲۰)

```csharp
bool useTr = h * _maxSrcHz <= 0.125;   // h ≤ 1/(8·fMax)  ⟺  ω·h ≤ π/4
// TR فقط در نوار حل‌شده (resolved band)؛ بیرون از آن Backward-Euler
// (450 kHz bench در h=1.2µs: TR p2p=0.25V در حالی که BE p2p=1.81V)
```

این گاردِ «نوار حل‌شده» (Round-59b) از نظر عددی **درست** است: تراپزوئیدال در ω·h نزدیک π/4 پاسخ را در خروجی نمونه‌برداری‌شده «صفر» می‌کند (nulling) و شکل موج را خراب می‌کند، در حالی که BE الیاس (aliasing) بی‌خطری دارد. پس مشکل از عددی‌سازی نیست؛ مشکل از این است که **هزینهٔ هر مرحله آن‌قدر بالاست که نمی‌توان h را در ۱ مگاهرتز در نوار حل‌شده نگه داشت.**

### ۱.۵ محاسبهٔ نقطه‌ای: چرا در ۱ مگاهرتز کیفیت می‌ریزد

فرض کنیم فریم `dt = 50 ms` (نرخ بازخوانی زنده)، و هزینهٔ هر مرحله `costNow ≈ 1.2 µs` (عددی که خود کامنت‌های موتور ذکر کرده‌اند):

| f | h درخواستی (۱/(۲۰۰f)) | مراحل لازم در ۵۰ms | سقف دیواری (capAbs≈200k) | h کشیده‌شده | نمونه/دورهٔ واقعی | وضعیت |
|---|---|---|---|---|---|---|
| ۱۰۰ kHz | ۵۰ ns | ۱.۰ M | ۲۰۰ k | ۲۵۰ ns | ۴۰ | اوکی |
| ۲۰۰ kHz | ۲۵ ns | ۲.۰ M | ۲۰۰ k | ۲۵۰ ns | ۲۰ | اوکی (مرز) |
| ۵۰۰ kHz | ۱۰ ns | ۵.۰ M | ۲۰۰ k | ۲۵۰ ns | **۸** | زیر ۲۵ → افت |
| ۱ MHz | ۵ ns | ۱۰.۰ M | ۲۰۰ k | ۲۵۰ ns | **۴** | ریزش شدید |

این دقیقاً همان پدیده‌ای است که مالک گزارش می‌دهد: «بالای ۱۰۰–۲۰۰ کیلوهرتز کیفیت به‌شدت می‌ریزه.» عددها با هم جور درمی‌آیند. پس **تثبیت شد**: عامل محدودکننده `capAbs` (سقف دیواری) در برابر تقاضای `1/(200f)` است، نه فیزیک.

---

## ۲. اصل «دو ساعت، یک نگاشت» — جداسازی کیفیت نمونه‌برداری از فیزیک حل‌کننده

این بخش قبلاً در `research/POWER_LAB_SIMULATION_TIME_RESEARCH.md` (بخش ۳، ۴، ۶، ۱۰) مستند شده و اینجا فقط به‌عنوان **زیربنای کیفیت نمونه‌برداری** بازآوری می‌شود:

1. **رکورد نرخ-کامل (full-rate record):** موتور یک بازه را با گام فیزیکی حل می‌کند و همهٔ نمونه‌ها را در حافظه/فایل نگه می‌دارد. اندازه‌گیری‌ها و تشخیص رخداد همیشه از **رکورد کامل** می‌خوانند، نه از نقاط نمایش.
2. **کاهش حجم نمایش با min–max (envelope):** اسکوپ به‌جای نمونه‌برداریِ `x[::k]` (که الیاس می‌دهد)، در هر ستون پیکسل کمینه/بیشینه را نگه می‌دارد — یک گلیتچ تک-نمونه‌ای در ۱۰⁶ نمونه دیده می‌شود و سیگنال سینوسی بیش‌برداری به صورت باند توپر (بدون الیاس) رندر می‌شود [Tektronix، NI].
3. **بازنمونه‌برداری ضد-الیاس (sinc / polyphase):** وقتی رکورد کامل باید روی یک توری یکنواخت (برای FFT/خروجی) بازنمونه شود، از interpolation ضد-الیاس استفاده می‌شود تا قضیهٔ نایکوییست رعایت شود.

**نتیجه:** کیفیت نمونه‌برداری در ۱ مگاهرتز یک مسئلهٔ **لایهٔ نمایش/بازسازی** است که همین امروز با معماری موجود قابل تضمین است. مشکل سختِ باقی‌مانده فقط این است: **چطور موتور را ارزان‌تر کنیم تا بتواند در ۱ مگاهرتز گام فیزیکی کافی بردارد** — که موضوع بخش ۴ است.

---

## ۳. راه‌حل‌های فنی (قلب گزارش)

هر راه‌حل شامل **مکانیسم / چرا فیزیک حفظ می‌شود / اثبات و مرجع / بهبود انتظاری / نگاشت به ریپو** است.

---

### راه‌حل A — گام زمانی متغیر با کنترل خطای برش محلی (LTE)

**مکانیسم.** به‌جای گام ثابت `h = 1/(200f)`، از کنترل **Local Truncation Error (LTE)** استفاده کن: در هر مرحله خطای برشِ هر بار خازن/فلاکس سلف را از تفاضل‌های تقسیم‌شده (divided differences) برآورد کن؛ اگر خطا بالای تلرانس بود مرحله را کوتاه‌تر تکرار کن، وگرنه مرحلهٔ بعدی را از برآورد بزرگ‌تر کن (حداکثر ۲× قدم قبل). روی لبه‌های سوییچینگ (مشتق عظیم) مرحله خودبه‌خود نانوثانیه‌ای می‌شود؛ در بخش‌های یکنواخت هر دوره (حالت on/off که ولتاژ آرام تغییر می‌کند) چند مرحلهٔ درشت کافی است.

**چرا فیزیک حفظ می‌شود.** خطای عددی در هر جا زیر تلرانس (reltol/abstol/chgtol) کنترل می‌شود → زمان‌ثابت‌ها (time constants) و شکل موج‌های واقعی عیناً حفظ می‌شوند. این دقیقاً الگوریتمی است که **ngspice / HSPICE / Spectre** استفاده می‌کنند [ngspice manual; Kundert "The Designer's Guide to SPICE and Spectre"].

**اثبات و مرجع.** مستندات ngspice صراحتاً می‌گوید: *«after each step the local truncation error of every capacitor charge, inductor flux and device charge is estimated from divided differences; a step whose error is above tolerance is redone shorter, otherwise the next step is sized from the estimate (at most twice the last one)»* [rspice/GitHub; ngspice Transient Options]. طبق همان منبع، روی یک پاسخ RC صاف با `reltol=1e-6`: **۳۲۶ مرحله در رتبه ۲ در مقابل ۱۲۵ مرحله در رتبه ۴** — یعنی مراحلِ بسیار کمتر برای همان دقت. در یک مبدل سویچینگ ۱ مگاهرتز، بخش عمدهٔ هر دوره صاف است → تعداد مراحل از «۲۰۰ × تعداد دوره‌ها» به چیزی نزدیک «۲–۵ × تعداد رخدادها» می‌رسد.

**بهبود انتظاری.** برای مبدل سویچینگ در حالت ماندگار، تعداد مراحل را **یک تا دو رتبه (۱۰×–۱۰۰×)** کم می‌کند بدون از دست دادن فیزیک.

**نگاشت به ریپو.** جایگزینی بلوک `fDiv = 200.0` در `ChooseStep` (خط ۲۹۱۴) با یک حلقهٔ تخمین LTE؛ یا حداقل: تغییر `1/(200f)` به `1/(25f .. 50f)` **فقط در صورتی که** یک برآورد مشتق/خطا اجازه دهد (یعنی همان ایدهٔ Round-53c/54d را تعمیم بده). این کوچک‌ترین تغییر با بیشترین اثر است.

---

### راه‌حل B — شبیه‌سازی رخداد-محور / تکه‌ای-خطی (PWL) با سوییچ ایده‌آل

**مکانیسم.** در مدارات سویچینگ، **بین لحظات سوییچینگ مدار LTI (خطی-تغییرناپذیر با زمان) است.** پس به‌جای گام‌زدنِ میلیونی، رخدادها (تغییر وضعیت سوییچ، کاموتاسیون دیود، تغییر مقایسه‌کننده) را صریحاً تشخیص بده و بین آن‌ها پاسخ را با **ماتریس نمایی (state-transition)** `x(t) = e^{A(t−t₀)}·x(t₀)` ببند — بستن فرم تحلیلی، بدون گام‌زدن. فقط ۲ مرحله در اطراف هر رخداد.

**چرا فیزیک حفظ می‌شود.** بین رخدادها مدار دقیقاً همان مدار فیزیکی است (همان المان‌های R/L/C/منبع)؛ فقط حل به جای گام‌زدن عددی، به صورت تحلیلی انجام می‌شود که دقیق‌تر هم هست. این همان روشی است که **PLECS** (استاندارد صنعت شبیه‌سازی الکترونیک قدرت) استفاده می‌کند [Wikipedia/PLECS; Plexim].

**اثبات و مرجع.** مستندات Plexim: *«To handle discontinuities at the switching instants, only two integration steps are required (one for before the instant, and one after). Both of these advantages speed up the simulation considerably, without sacrificing accuracy.»* [Plexim Power Semiconductors]. پانترونیکس: *«Event-based simulation treats switching events as first-class citizens… Between switching events, many power electronics networks behave linearly… The solver can therefore compute responses efficiently and precisely until the next event occurs.»* [pantronicsindia.com]. این روش برای سوییچینگ سنگین SiC/GaN (dV/dt و di/dt بالا) پایدارتر از گام ثابت است.

**بهبود انتظاری.** برای یک باک ۱ مگاهرتز: ~۲ رخداد/دوره × ۵۰,۰۰۰ دوره در ۵۰ms = **~۱۰۰k رخداد**، هر کدام یک به‌روزرسانی تحلیلی — در مقابل ۱۰M گام ثابت. **~۱۰۰× سریع‌تر** برای همین فیزیک.

**نگاشت به ریپو.** `PowerLabSimulationEngine` همین امروز سوییچ (R_on=0.001Ω) و دیود و مقایسه‌کننده دارد. کافی است یک «تشخیص رخداد» (عبور آستانه/کاموتاسیون) اضافه شود که ماتریس MNA را برای هر ترکیب وضعیت سوییچ **یک‌بار** فاکتور کند و بین رخدادها فقط حل (forward/back substitution) کند.

---

### راه‌حل C — هارمونیک بالانس / حالت ماندگار دوره‌ای (PSS/HB)

**مکانیسم.** وقتی هدف **مشخصهٔ حالت ماندگار** یک مبدل سویچینگ است (ریپل خروجی، طیف EMI، راندمان، اعوجاج)، نیازی به زمان‌گذرا نیست. **Periodic Steady-State (PSS)** یا **Harmonic Balance (HB)** پاسخ دوره‌ای را مستقیماً در حوزهٔ فرکانس (ضرایب فوریه) حل می‌کند — هزینه مستقل از این است که چند دوره را شبیه‌سازی کنی.

**چرا فیزیک حفظ می‌شود.** HB قانون کیرشهف را در هر هارمونیک و هر گره با نیوتن–رافسون برقرار می‌کند (`F(V) = Y·V + I_NL(V) + jΩ·Q_NL(V) − I_S = 0`). همان مدل‌های المان (با ESR/ESL/غیرخطی) اعمال می‌شوند [rfengineer.net/Harmonic-Balance].

**اثبات و مرجع.** Cadence در وبلاگ رسمی‌اش PSS را برای **شبیه‌سازی رگولاتور سویچینگ DC-DC** (باک ۱۲→۵V) به کار می‌برد و می‌گوید نتایج دقیقاً با transient یکی است [Cadence Community]. یک مقاله IEEE (8478777) روش HB افزایش‌یافته برای مبدل‌های سویچینگ ارائه می‌دهد و **speedup قابل‌توجهی نسبت به SPICE** گزارش می‌کند. مقالهٔ دانشگاه گنت یک روش حوزه‌فرکانس برای آنالیز حالت ماندگار مبدل‌های PWM ارائه می‌دهد که **۳۰× سریع‌تر از transient** (۱.۰۴ ثانیه در مقابل transient) با دقت عالی است [UGent PDF].

**بهبود انتظاری.** برای مشخصهٔ حالت ماندگار ۱ مگاهرتز، هزینه عملاً **مستقل از تعداد دوره** → از نظر محاسباتی معادل شبیه‌سازی یک دوره.

**نگاشت به ریپو.** یک «موتور PSS» موازی با موتور گذرا اضافه شود (نه جایگزین). وقتی کاربر «حالت ماندگار» را می‌خواهد، PSS؛ وقتی «راه‌اندازی/خطا/تک-شات» می‌خواهد، گذرا (راه‌حل A/B). این دقیقاً همان تقسیم نقشی است که `research/...TIME_RESEARCH.md` بخش ۵ برای ngspice/native kernel پیشنهاد داده بود.

---

### راه‌حل D — شبیه‌سازی چندنرخی / تفکیک زمانی (Multi-rate / Partitioned)

**مکانیسم.** یک مبدل قدرت **مقیاس‌های زمانی بسیار متفاوت** دارد: سویچینگ (میکرو/نانوثانیه) در برابر حلقهٔ کنترل/گرمایی (میلی/ثانیه). سیستم را به **زیرسیستم سریع** (پاور استیج) و **زیرسیستم کند** (کنترل/حرارت) تقسیم کن؛ هر کدام را با گام زمانی خودش حل کن و در یک «فاصلهٔ ارتباطی» (communication interval) کمیت‌های جفت‌شده را رد و بدل کن (پیش‌بین، درون‌یابی متغیر کند در سریع، میانگین‌گیری متغیر سریع در کند).

**چرا فیزیک حفظ می‌شود.** فرض بنیادی: ۱) خروجی زیرسیستم کند روی فاصلهٔ ارتباطی تقریباً خطی با زمان است؛ ۲) مؤلفه‌های فرکانس‌بالای زیرسیستم سریع روی پاسخ زیرسیستم کند اثر ناچیز دارند (پایهٔ همان میانگین‌گیری فضای حالت). این روش در ادبیات قدرت استاندارد است [MST; IET 2020; CJEE 2025].

**اثبات و مرجع.** مقالهٔ IET 2020 (Khan et al.) چارچوب **Adaptive Multi-Resolution** ارائه می‌دهد و می‌گوید PECها «مقادیر ویژه با گسترهٔ چند مرتبه‌ای» دارند و متد چندنرخی آن‌ها را تسریع می‌کند [Wiley/IET]. مقالهٔ CJEE 2025 یک چارچوب **co-simulation چندنرخی** با حل‌کنندهٔ متغیر-گام مبتنی بر سری تیلور ارائه می‌دهد که برای **۵۷۶ دستگاه سویچینگ** سرعت را **بیش از ۲۰۰×** بالا برد در حالی که **خطای نسبی < ۱٪** بود [CJEE 2025]. مقالهٔ MST افزایش سرعت **۱۸۳–۲۸۱٪** نسبت به تک-نرخی گزارش می‌دهد [Scholars Mine MST].

**بهبود انتظاری.** برای شبیه‌سازی‌های طولانی (راه‌اندازی چندثانیه‌ای، حل حرارتی، گذرای بار) **۳×–۲۰۰×** بسته به تعداد سویچ.

**نگاشت به ریپو.** وضعیت سوییچ (State) را از متغیرهای کنترل/حرارت جدا کن؛ پاور استیج را با گام ریز (راه‌حل A/B) و حلقهٔ PID/حرارت را با گام درشت‌تر حل کن.

---

### راه‌حل E — میانگین‌گیری فضای حالت (State-Space Averaging) برای اعتبارسنجی حلقهٔ کنترل

**مکانیسم.** وقتی هدف **حلقهٔ کنترل، پایداری، Bode، راندمان در برابر duty** است (نه ریپل سویچینگ)، مدل میانگین‌شدهٔ Middlebrook پاور استیج را با یک مدل پیوسته (وزن‌دار با duty) جایگزین می‌کند → می‌توانی با گام میلی‌ثانیه‌ای شبیه‌سازی کنی صرف‌نظر از اینکه f_sw = ۱MHz است.

**چرا فیزیک حفظ می‌شود (در محدودهٔ خود).** این مدل ریپل سویچینگ را حذف می‌کند (پس مکمل است، نه جایگزین)؛ اما رفتار کنترل/پایداری را با دقت خوب می‌دهد. قید: زمان‌ثابت‌های فیلتر باید ≫ T_sw باشند (اگر < ~۱۰×T_sw شد، دقت زنگ می‌خورد) [Middlebrook/Caltech; StackExchange EE].

**اثبات و مرجع.** Middlebrook & Čuk (NASA-CR-135174, Caltech 1972/1977) — بنیان نظری تمام ابزارهای کنترل مبدل‌های امروز [NTRS NASA; CaltechAUTHORS]. مدل canonical شامل ترانسفورم‌های خط به خروجی و duty به خروجی، صفر نیم‌صفحهٔ راست (RHP zero) و قطب‌های پیچیده است.

**بهبود انتظاری.** برای تحلیل حلقه: عملاً **بی‌نهایت** سریع‌تر (چون دیگر ۱MHz را نمی‌سازد). مکملِ A/B/C است، نه رقیب.

**نگاشت به ریپو.** یک حالت «Averaged Model» در کنار حالت «Switching» در UI؛ برای تونینگ PID و Bode از همین استفاده شود.

---

### راه‌حل F — حل‌کنندهٔ پراکنده **KLU** به‌جای `DenseLu` + بازاستفاده از فاکتور

**مکانیسم (۱):** `DenseLu` (O(n³) متراکم) را با **KLU** (Timothy Davis، SuiteSparse) جایگزین کن — حل‌کنندهٔ مستقیم پراکنده‌ای که برای **ساختار ماتریس‌های MNA مداری** بهینه شده است. ماتریس‌های مداری به‌شدت پراکنده‌اند → KLU تعداد عملیات را به O(flops(LU)) واقعی می‌رساند.

**اثبات و مرجع.** مقالهٔ پیاده‌سازی KLU در ngspice: *«KLU is direct solver optimized for the structure of linear systems resulting from the nodal analysis of electronic circuits that has been demonstrated to be up to 1000 times faster than Sparse 1.3 in solving an MNA linear system»* [ResearchGate KLU/ngspice]. در خود ngspice: با KLU روی مدار ۲۰۰k ترانزیستور speedup **فاکتور ۳+**؛ میانگین speedup در transient **~۲× تا ۱۱×** (و تا ۱۰۰× روی برخی بنچ‌ها) [ngspice applic; SourceForge KLU status]. Xyce هم به‌طور پیش‌فرض از KLU به‌عنوان حل‌کنندهٔ سریال مستقیم استفاده می‌کند [Xyce users].

**مکانیسم (۲) — بازاستفاده از فاکتور (factor reuse):** موتور همین امروز `_matValid`/`_stampAge`/`SwitchStampSig` دارد (فقط وقتی توپولوژی عوض شود دوباره استamp می‌زند). این را تقویت کن: وقتی بخش خطی ماتریس (`G`) ثابت ماند (همان وضعیت سوییچ)، **فاکتور را نگه دار** و فقط RHS را حل کن (forward/back substitution ارزان). برای مدارات سویچینگ: فقط ۲ فاکتور (یکی برای هر وضعیت سوییچ) بساز و بین‌شان جابه‌جا شو.

**بهبود انتظاری.** فقط با F، هزینهٔ هر مرحله چند برابر کم می‌شود → `ceilWall = 0.25/costNow` بزرگ‌تر می‌شود → تعداد مراحل بیشتر در همان بودجه دیواری → رسیدن به **~۴۰۰–۵۰۰ kHz** با کیفیت فعلی، قبل از هر تغییر عددی دیگر.

**نگاشت به ریپو.** پیاده‌سازی یک `ISparseSolver` (با KLU یا UMFPACK) و جایگزینی `new DenseLu(total)` در خطوط ۲۴۴۴ / ۲۵۵۷ / ۲۸۶۸. KLU تحت BSD/LGPL است و در ngspice/Windows پیش‌فرض فعال است → پورت‌پذیر.

---

### راه‌حل G — ارتقای عددی‌سازی (Gear/BDF متغیر-رتبه + میرایی تراپزوئیدال)

**مکانیسم.** موتور همین امروز بین TR (در نوار حل‌شده `h·fMax ≤ 0.125`) و BE (بیرون) سوییچ می‌کند — که درست است. آن را ارتقا بده:
- **Gear/BDF متغیر-رتبه** (رتبه ۱=BE تا ۶) اضافه کن: روی سیستم‌های سفت (stiff) مثل سویچینگ قدرت، Gear پایدارتر و کاراتر از TR است [ngspice Manual; Intusoft]. روی موج‌های صاف رتبهٔ بالاتر مراحل بسیار کمتری می‌خواهد (همان ۳۲۶→۱۲۵ مرحله در بالا).
- **میرایی تراپزوئیدال (XMU):** کاهش کوچک xmu (مثلاً ۰.۴۹۵) «ringing» تراپزوئیدال را سرکوب می‌کند بدون خفه‌کردن نوسان واقعی [ngspice Manual].
- **نگه‌داشتن گارد نوار حل‌شده:** همین `useTr = h·_maxSrcHz ≤ 0.125` را حفظ کن (اثبات‌شده در ۴۵۰kHz bench).

**اثبات و مرجع.** مستندات ngspice: *«The Gear method acts as a filter, removing the oscillations found in the trapezoidal method. Highly nonlinear circuits such as operational amplifiers can require very long execution times with the Gear method. Circuits that are not convergent with trapezoidal integration often converge with GEAR.»* و *«Gear of order 3 and up is not A-stable: it amplifies lightly damped oscillations»* پس رتبه را روی ۲ نگه دار مگر روی موج صاف [ngspice Manual].

**بهبود انتظاری.** ۵–۵۰٪ سرعت اضافه روی سیستم‌های سفت، بدون تغییر فیزیک.

**نگاشت به ریپو.** تابع همراه خازن/سلف (خط ~۳۳۹۰-۳۴۲۰) را به انتخاب میان TR/BE/Gear با رتبه کنترل‌شده بسط بده، همراه با `xmu` قابل تنظیم.

---

### راه‌حل H — بازسازی/نمونه‌برداری صحیح برای «کیفیت نمونه‌برداری»

**مکانیسم.** این راه‌حل مستقیماً به نگرانی مالک دربارهٔ «کیفیت نمونه‌برداری» پاسخ می‌دهد:
- رکورد داخلی را **نرخ-کامل** نگه دار (راه‌حل A/B اجازه می‌دهد گام فیزیکی ریز باشد، پس رکورد واقعاً پر است).
- برای نمایش: **min–max decimation** (نه subsample) — تضمین‌شده بدون الیاس [Tektronix; NI Memory Management].
- برای FFT/خروجی روی توری یکنواخت: **بازنمونه‌برداری ضد-الیاس (polyphase/sinc)** طبق قضیهٔ نایکوییست — تا خروجی در ۱MHz هم فاقد الیاس باشد.

**اثبات و مرجع.** Tektronix (Real-Time vs Equivalent-Time): بازسازی موج فرکانس‌بالا از رکورد نرخ-کامل، نه از حلِ هر-فریم [Tek]. NI: max–min decimation گلیتچ تک-نمونه‌ای را در ۱۰⁶ نمونه مرئی نگه می‌دارد [NI].

**نگاشت به ریپو.** همین معماری «دو ساعت» که قبلاً مستند شد را در لایهٔ ingestion (`PlanarAcquisitionStore` / `BenchScopeAcquisition`) پیاده نگه دار؛ فقط اطمینان حاصل کن که بازنمونه‌برداریٔ خروجی از یک فیلتر ضد-الیاس عبور کند.

---

## ۴. نقشه راه پیشنهادی (ترکیب با معماری موجود)

معماری موجود (`research/POWER_LAB_SIMULATION_TIME_RESEARCH.md` بخش ۵.۳) از قبل می‌گوید: **ngspice = مرجع حقیقت (ground truth)**، **native kernel = مسیر اجرا**، و native فقط وقتی پذیرفته می‌شود که با ngspice در تلرانس توافق کند. این دقیقاً «نظم اثبات‌شده» است که مالک می‌خواهد. نقشه راه:

| فاز | کار | خروجی انتظاری | مدرک اثبات |
|---|---|---|---|
| **F0** | Benchmark پایه: بنچ‌های طلایی را با `DenseLu` در ۱۰۰k/۵۰۰k/۱M حل کن، زمان/حافظه/باقیمانده را اندازه بگیر | عدد پایهٔ واقعی (نه حدس) | self-test موجود |
| **F1** | جایگزینی `DenseLu`→`KLU` + factor-reuse | **~۴۰۰–۵۰۰ kHz** با کیفیت فعلی | [KLU/ngspice] speedup ۲–۱۱× |
| **F2** | گام متغیر + LTE (راه‌حل A) روی موتور گذرا | **۱ MHz** (گذرا/تک-شات) با فیزیک صادقانه | [ngspice LTE] ۱۰–۱۰۰× کمتر مرحله |
| **F3** | موتور PSS/HB (راه‌حل C) برای حالت ماندگار | مشخصهٔ ۱MHz، هزینهٔ مستقل از تعداد دوره | [Cadence PSS; UGent] ۳۰× |
| **F4** | رخداد-محور PWL (راه‌حل B) برای سویچینگ سنگین | باک/بوست/فلای‌بک ۱MHz، ~۱۰۰× سریع‌تر | [Plexim] ۲ مرحله/رخداد |
| موازی | چندنرخی (D) + میانگین‌گیری (E) + Gear (G) + بازسازی (H) | شبیه‌سازی‌های طولانی + حلقه کنترل + نمایش بی‌الیاس | [IET/CJEE/Middlebrook] |

**اولویت توصیه‌شده:** F1 (KLU) → F2 (LTE) → F3 (PSS). این سه تا به تنهایی ۱MHz را با فیزیک واقعی باز می‌کنند. F4 (رخداد-محور) برای بنچ‌مارک‌های سویچینگ سنگین گل سرسبد است اما پیاده‌سازی‌اش بزرگ‌تر است.

---

## ۵. نظم «اثبات‌شده بودن» (Verification Discipline)

مالک صراحتاً گفت: «ایده‌هات و راه‌حل‌هات باید کاملاً مستند شده و اثبات شده باشن.» این را چطور تضمین کنیم:

**۵.۱ بنچ‌های مرجع طلایی (Golden References).** سه توپولوژی پایه را در ngspice بساز (فرمت netlist همین امروز در `NetlistBuilder` خروجی SPICE می‌دهد):
- Buck (CCM) ۱۲→۵V در ۱۰۰k / ۵۰۰k / ۱MHz
- Boost در همین فرکانس‌ها
- Flyback یا half-bridge (برای کاموتاسیون دیود/ترانسفورمر)

**۵.۲ معیار پذیرش (Acceptance).** native kernel فقط وقتی «پذیرفته» است که روی هر بنچ، با ngspice در تلرانس توافق کند:
- خروجی DC: Δ < ۱٪
- ریپل/پیک: Δ < ۵٪
- زمان سویچینگ و dead-time: Δ < ۲ns یا ۲٪
- طیف FFT (برای EMI): هارمونیک‌های اصلی within ۳dB

**۵.۳ تحمل باقیمانده (Residual tolerance).** کنترل خطا دقیقاً همان پارامترهای ngspice: `reltol` (پیش‌فرض ۱e-۳)، `abstol`، `chgtol` (تلرانس بار خازن/فلاکس)، `trtol` (۷)، `itl4` (۱۰)، `maxord` [ngspice Manual; Intusoft «RELTOl=.01 can increase speed 10–50% with minor loss»].

**۵.۴ بازتولیدپذیری (Determinism).** موتور همین امروز قانون Round-34 دارد: «تیک دقیقاً روی dt می‌نشیند» → شبیه‌سازی deterministic است. این برای مقایسه با ngspice حیاتی است.

---

## ۶. ریسک‌ها و ضدالگوها (Anti-patterns — چیزی که نباید کرد)

1. **گام ثابتِ خیلی ریز را با force ادامه نده** (مثل `1/(200f)` در ۱MHz بدون LTE). این دقیقاً علت ریزش فعلی است. از LTE/رخداد-محور استفاده کن.
2. **«کشیدن» گام (stretch) زیر نوار حل‌شده** را بدون توجه به `useTr` (ω·h ≤ π/4) انجام نده — تراپزوئیدال در ω·h≈π/4 خروجی را null می‌کند (bench ۴۵۰kHz: TR 0.25V vs BE 1.81V). گارد موجود را حفظ کن.
3. **نمونه‌برداری subsample (`x[::k]`) در نمایش** → الیاس. حتماً min–max decimation.
4. **DenseLu را روی مدار بزرگ نگه ندار** — O(n³) متراکم روی ماتریس پراکنده هدرِ وقت/حافظه است. KLU.
5. **فیزیک را فدا نکن تا سرعت بالا برود** — هیچ‌کدام از راه‌حل‌های بالا فیزیک را قربانی نمی‌کنند؛ همه بر پایهٔ حل صحیح معادلات (تحلیلی یا با کنترل خطا) هستند.
6. **تلهٔ «timestep too small»:** وقتی edge خیلی تند باشد، ngspice هشدار می‌دهد [ngspice]. مدل زمان انتقال سوییچ را ≥ ۱۰× گام نگه دار (راه‌حل B این را طبیعتاً حل می‌کند چون لبه را تحلیلی می‌بندد).

---

## ۷. مراجع (مستند و قابل بازخوانی)

1. **ngspice Manual — Transient Analysis Options** (reltol/abstol/chgtol/trtol/itl4/maxord/method): https://nmg.gitlab.io/ngspice-manual/analysesandoutputcontrol_batchmode/simulatorvariables__options/transientanalysisoptions.html
2. **rspice (GitHub) — adaptive step / LTE control description** (توصیف دقیق الگوریتم ngspice): https://github.com/Black-Hawk21/rspice
3. **KLU sparse direct linear solver into ngspice** (Davis; up to 1000× faster than Sparse 1.3 for MNA): https://www.researchgate.net/publication/254041555_KLU_sparse_direct_linear_solver_implementation_into_NGSPICE
4. **ngspice — KLU / SkyWater applications** (speedup factor 3+ on 200k transistors; Windows build has KLU): https://ngspice.sourceforge.io/applic.html
5. **ngspice-devel KLU status update** (2–11× in transient, up to 100× on some benches): https://sourceforge.net/p/ngspice/discussion/127605/thread/3ba1be2e4f/
6. **PLECS — Wikipedia** (piecewise-linear event-driven simulation): https://en.wikipedia.org/wiki/PLECS
7. **Plexim — Power Semiconductors (ideal switch, 2 steps per event)**: https://www.plexim.com/products/plecs/electrical/semiconductors
8. **Pantronics — Why PLECS is the Industry Standard** (event-based vs fixed-step for PWM/SiC/GaN): https://pantronicsindia.com/why-plecs-is-the-industry-standard-for-power-electronics/
9. **Cadence — Periodic Steady-State Analysis for DC-DC Converters** (PSS for buck, matches transient): https://community.cadence.com/cadence_blogs_8/b/rf/posts/periodic-steady-state-analysis-for-dc-to-dc-converters
10. **IEEE Xplore — Efficient Steady-State Simulation of Switching Power Converter Circuits** (HB extensions, speedup over SPICE): https://ieeexplore.ieee.org/document/8478777/
11. **UGent — Steady-State Analysis of Switching Converters via Frequency-Domain** (30× speedup vs transient): https://backoffice.biblio.ugent.be/download/8124586/8124614
12. **RF Engineer Network — Harmonic Balance vs Transient** (when to use HB vs transient): https://rfengineer.net/harmonic-balance-simulation/
13. **MST — Multirate method for power-electronic systems** (183–281% speedup): https://scholarsmine.mst.edu/cgi/viewcontent.cgi?article=6925&context=ele_comeng_facwork
14. **IET — Adaptive multi-resolution framework for PECs** (stiff, multi-timescale): https://ietresearch.onlinelibrary.wiley.com/doi/full/10.1049/iet-cds.2019.0320
15. **CJEE 2025 — Multi-rate Co-simulation for Grid-connected Converters** (>200× speedup, <1% error, 576 switches): https://www.sciopen.com/article/10.23919/CJEE.2025.000111
16. **NASA-CR-135174 / Middlebrook & Čuk — State-space averaging** (foundation of converter control modeling): https://ntrs.nasa.gov/citations/19780021408
17. **CaltechAUTHORS — Low-Frequency Characterization of Switched dc-dc Converters** (Wester & Middlebrook 1972): https://authors.library.caltech.edu/records/pjxf6-d4951
18. **Intusoft — Solving Convergence Problems** (RELTOl=.01 → 10–50% faster; METHOD=GEAR for power electronics): http://www.intusoft.com/articles/converg.pdf
19. **Tektronix — Real-Time vs Equivalent-Time Sampling** (reconstruction from full-rate record): https://www.tek.com/en/documents/application-note/real-time-versus-equivalent-time-sampling
20. **NI — Memory Management for Large Data Sets** (max–min decimation, no aliasing): https://www.ni.com/docs/en-US/bundle/labview/page/memory-management-for-large-data-sets.html
21. **Star-Hspice Manual — Transient (LVLTIM, Gear, TRAP, RELQ, TRTOL)**: https://web.engr.oregonstate.edu/~moon/ece323/hspice98/files/chapter_7.pdf

---

## ۸. جمع‌بنده (پاسخ مستقیم به سؤال مالک)

> «چطوری بتونیم کیفیت کار رو برسونیم به ۱ مگاهرتز؟ اگه به ۱ مگاهرتز برسه عالی میشه.»

**بله، ۱ مگاهرتز با فیزیک واقعی و کیفیت نمونه‌برداری کاملاً شدنی است** — و نه با trick، بلکه با همان روش‌هایی که ngspice/Spectre/PLECS/Xyce در صنعت استفاده می‌کنند:

1. **فوری (بدون تغییر عددی):** حل‌کنندهٔ `DenseLu` را با **KLU** (پراکنده) عوض کن و factor-reuse را تقویت کن → هزینهٔ هر مرحله چند برابر کم می‌شود → **~۴۰۰–۵۰۰ kHz** در همان کیفیت فعلی (راه‌حل F).
2. **برای ۱ MHz (گذرا/تک-شات):** گام ثابت `1/(200f)` را با **گام متغیر + LTE** جایگزین کن → مراحل ۱۰–۱۰۰× کمتر، فیزیک دست‌نخورده (راه‌حل A).
3. **برای مشخصهٔ حالت ماندگار ۱ MHz:** یک موتور **PSS/HB** اضافه کن → هزینه مستقل از تعداد دوره (راه‌حل C).
4. **برای سویچینگ سنگین:** **رخداد-محور PWL** (راه‌حل B) — ~۱۰۰× سریع‌تر برای همین فیزیک.
5. **کیفیت نمونه‌برداری در ۱ MHz:** با معماری «دو ساعت» موجود (رکورد نرخ-کامل + min–max + بازنمونهٔ ضد-الیاس) از همین امروز در لایهٔ نمایش تضمین‌شده است (راه‌حل H + بخش ۲).

و تمام این‌ها زیر **نظم اثبات‌شده**: هر روش فقط وقتی پذیرفته است که روی بنچ‌های طلایی (buck/boost/flyback در ۱۰۰k/۵۰۰k/۱M) با **ngspice به‌عنوان مرجع حقیقت** در تلرانس توافق کند.

**قتطعهٔ کلیدی برای شروع:** فاز F1 (KLU به‌جای DenseLu) کمترین ریسک و بیشترین نسبت سود/هزینه را دارد و مستقیماً عدد ۵۰۰kHz را باز می‌کند؛ بعد F2 (LTE) را روی آن سوار کن تا به ۱MHz برسی.
