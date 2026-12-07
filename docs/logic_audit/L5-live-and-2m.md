# L5 — پنجرهٔ آنالایزر منطقی، مسیر زنده، و آن «۲ میلیون»

**واحد:** `LogicAnalyzerWindow*` (۱۴٬۲۰۵ خط) + `OcsFFT.Charting` (~۲٬۲۰۰) + `Core/Capture` (۳۳٬۸۷۴) + `Signals/Decoders` (۱۰٬۳۶۱)
**حکم:** ۹ نقص **تأییدشده** (۴ عددی، ۵ ساختاری) · ۷ فرضیهٔ من که **غلط** بود · **۰ فایل منبع تغییر نکرده است** (این سند تنها فایل تازه است).

> این دور ادامهٔ `L1-core`، `L2-plumbing`، `L3-protocols`، `L3b-trigger` و `L4-capture` است.
> آنچه در آن چهار سند آمده **تکرار نمی‌شود**. هرچه این‌جا می‌آید یا در آن‌ها نبود، یا
> از آن‌ها عبور کرده بود.

---

## ۰. شکایت اصلی، و کاری که این سند با آن می‌کند

> «بخش دیجیتال به‌شدت باگ دارد، و ورودی آنالایزر منطقی بالای حدود ۲ میلیون نمونه از هم می‌پاشد.»

این جمله دو ادعای جداست و باید جدا سنجیده شوند:

| ادعا | چه‌چیزی می‌تواند آن را بسازد | در این سند |
|---|---|---|
| «بالای ۲ میلیون از هم می‌پاشد» | **حدهای حسابی** که دقیقاً در همین محدوده عوض می‌شوند (§۱) | زنجیرهٔ سازوکارها، رتبه‌بندی‌شده |
| «بخش دیجیتال باگ دارد» | ۹ نقص مستقل، هیچ‌کدام «۲۰۰ خط اشتباه» نیست | §۲ |

آنچه در این دور **نمی‌توانم** بکنم: اجرای برنامه. در این سندباکس `dotnet` نیست
(فقط `python3` و `gcc`). پس هر عددی که می‌آید یا از **کد** است یا از **آینهٔ پایتون**
که خودم نوشتم و خروجی‌اش را در متن آورده‌ام. هرجا فقط استدلال است، صریح می‌گویم.

---

## ۱. زنجیرهٔ «۲ میلیون» — هفت حد، همه حسابی

عدد `2,000,000` فقط در **یک** جای محصول هست: `AutoResumeMaxSamples`
(`LogicAnalyzerWindow.xaml.cs:11216`) و آن هیچ ربطی به نمایش زنده ندارد. پس
«۲ میلیون» یک عدد گرد از حس کاربر است، نه یک ثابت در کد. اما شش حد **واقعی**
هستند که رفتار را در همان مقیاس عوض می‌کنند:

| # | حد | مقدار | چه‌چیزی را عوض می‌کند |
|---|---|---|---|
| ۱ | `LiveChartMaxTailSamples` | `1 << 20` = **۱٬۰۴۸٬۵۷۶** | سقف مطلق ‏zoom-out در ‏Live. `SetLiveAvailableSpan(min(count, 1<<20)/rate)` |
| ۲ | `NativeTrace.MaxSamples` | **۸٬۱۹۲** نمونهٔ دیده‌شدنی | بالاتر از این، «ردیابی دقیق» **رد** می‌شود و نمودار **چگالی** می‌شود |
| ۳ | `NativeLogicDensityProjection.MaxBins` | **۲٬۰۴۸** | چگالی هرگز بیش از ۲۰۴۸ ستون ندارد |
| ۴ | `_decodeWindowSamples` | `1 << 20` ثابت، هرگز تغییر نمی‌کند | پنجرهٔ دیکود همیشه ۱٬۰۴۸٬۵۷۶ |
| ۵ | دروازهٔ هرم | `Samples == words.Length` | هرم فقط وقتی می‌کشد که رکورد **بدون** seam باشد (§۲.۶) |
| ۶ | `LiveRecord.ChunkSamples` | `1 << 20` | حذف از حلقه یک‌جا یک میلیون نمونه است |
| ۷ | `LiveViewSamples` | **۳۲٬۷۶۸** | اندازهٔ پیش‌فرض دنبالهٔ نمایش زنده |

### چرا این «از هم پاشیدن» است و نه «کند شدن»

بالای حد ۲، نمودار دیگر **لبه‌ها** را نمی‌کشد؛ آن‌ها را **می‌شمارد** و مستطیل
می‌کشد (`NativeLogicDensity`, `Ambiguous`). این طراحیِ درست است و در کد صریح
نوشته شده («never as an interpolated digital step»). اما برای کاربری که انتظار
پلهٔ دیجیتال دارد، نتیجه **ظاهری** است: سیگنال «محو» می‌شود، ‏hover عدد دقیق
نمی‌دهد، و هر چه دورتر می‌شود بدتر می‌شود. آنچه «از هم پاشیدن» می‌نامیم در
حقیقت سه چیز است که با هم رخ می‌دهند:

1. **از دست رفتن ردیابی دقیق** در ۸٬۱۹۲ نمونه (حد ۲) — توضیح داده شده، نقص نیست.
2. **سقف ۱٬۰۴۸٬۵۷۶** در طومار زنده (حد ۱). این یکی نقصِ **گزارش** است: کاربر
   تا هر عددی که ‏zoom کند، بالاتر از یک میلیون نمونه نمی‌بیند، و تنها جایی که
   این را می‌گوید `_liveChartTailAsked` است (`:6213`) که فقط وقتی پر می‌شود که
   zoom **بیشتر** از سقف بخواهد.
3. **دُمِ ۴٬۰۹۶ نمونه‌ای که خودش را جای کل رکورد جا می‌زند** — §۲.۱.

> **آنچه ثابت نمی‌کنم:** که دقیقاً در ۲٬۰۰۰٬۰۰۰ کلیف وجود دارد. سه حد اول
> (۱٬۰۴۸٬۵۷۶ / ۸٬۱۹۲ / ۲٬۰۴۸) با هم یک ناحیهٔ رفتارِ متفاوت می‌سازند که کاربر
> آن را «حدود ۲ میلیون» می‌بیند. اثبات قطعی نیاز به اجرای `docs/LA_BENCH_R717.md`
> روی سخت‌افزار دارد، و من در این سندباکس نمی‌توانم.

---

## ۲. نقص‌های تأییدشده

### ۲.۱ — `_lastLaneEdgeCounts` نامِ مستعارِ یک بافرِ مشترک است (ساختاری، شدید)

`LogicAnalyzerWindow.xaml.cs:1647`:

```csharp
LogicFilter.EdgesOfAll(words, …, _edgeCountScratch);   // ← همان آرایهٔ مشترک
_lastLaneEdgeCounts = _edgeCountScratch;              // ← نامِ مستعار، نه کپی
```

و `:5800` در `RefreshLiveQualitySnapshot` **همان** آرایه را با شمارش **دُمِ
۴٬۰۹۶ نمونه‌ای** پر می‌کند:

```csharp
int[] edges = _edgeCountScratch;
if (tail.Length > 1)
    LogicFilter.EdgesOfAllInto(tail, …, edges);
```

سه مصرف‌کننده، هر سه آلوده:

| مصرف | جای مصرف | چه می‌بیند |
|---|---|---|
| «شمارش لِین‌ها موافق است؟» | `:1163-1172` | انبار لبه‌ها (کل رکورد) را با **۴٬۰۹۶ نمونهٔ آخر** مقایسه می‌کند |
| «آیا این لِین اصلاً لبه دارد؟» | `:6613` → `:6681` (`knownEdges == 0`) | کل رکورد را «تخت» اعلام می‌کند چون ۴٬۰۹۶ نمونهٔ آخر تخت بود |
| متن زندهٔ `D0=… D1=…` | `:5800` | درست است، ولی **نتیجه‌اش** همان بافر مشترک را خراب می‌کند |

نتیجهٔ عملی: در سند `edge store … · LANE 2 DISAGREES WITH THE STORE` می‌تواند
روی رکوردی ظاهر شود که **هیچ اختلافی ندارد**، و برعکس `lane counts agree` روی
رکوردی که اختلاف دارد. و در `FillLaneStatistics`، مسیر سریعِ «لِین خاموش»
(`knownEdges == 0` → `Measure(source, lane, 0)` → همه `NaN`) ممکن است روی لِینی
اجرا شود که هزاران لبه دارد.

**درستش:** `_lastLaneEdgeCounts = (int[])_edgeCountScratch.Clone();` — یا یک
آرایهٔ دوم. کپی ۱۶ عدد `int` است و در مسیر تیک زنده بی‌معناست، پس همان‌جا که
شمارش **برای انتشار** است کپی بگیر و در تیک زنده نگیر.

### ۲.۲ — Modbus RTU: ‏CRC روی فریمِ کوتاه‌شده «CRC OK» می‌دهد (عددی)

`ModbusDecoder.cs:256-263` بایت‌های با ‏stop پایین را **قبل از ‏CRC** دور می‌ریزد:

```csharp
foreach (UartByte item in all)
{
    if (item.StopHigh) clean.Add(item);
    else if (result.CountsSample(item.StartSample)) badStopCount++;
}
…
result.AddCountedWarning("Modbus RTU: ", badStopCount,
    " byte(s) with low stop bits excluded; CRC of a shortened frame is not a wire verdict.");
```

هشدار درست و صادقانه است — اما **سطرِ** فریم همچنان `CRC OK` می‌گیرد. آینه:

```
wire            : 01 10 7F 01 EC      (0x7F با stop پایین → framing error)
پس از حذف      : 01 10 01 EC
payload        : 01 10
CRC(payload)   : EC01     got: EC01      → CRC OK
```

فریمی ۴ بایتی با کدِ تابع `0x10` (‏Write Multiple Registers) که **حداقل ۸ بایت**
باید باشد، سبز می‌شود. یعنی ابزار روی سیمی که فریم را حمل نکرده «CRC OK» می‌زند.

**درستش:** وقتی `badStopCount > 0`، `Diagnostic = Incomplete` (نه `Fault`) و متن
سطر `CRC OK — این واژه‌ها روی فریمِ ناقص نتیجهٔ سیم نیست` — دقیقاً همان الگویی که ‏DMX برای `Incomplete`
به کار می‌برد (`DmxDecoder.cs:175`) و `FrozenGuides` هم آن را ‏amber می‌کند، نه سرخ
(`LogicAnalyzerWindow.FrozenGuides.cs:221`).

### ۲.۳ — CRC کنسول در حالت ‏HEX، بایت‌معکوس روی سیم می‌رود (عددی)

`CommandChecksum.ChecksumHex` برای `Crc16`:

```csharp
case CommandChecksumKind.Crc16:
    return Compute(payload, kind).ToString("X4", CultureInfo.InvariantCulture);
```

و `MainWindow.xaml.cs:437-447` در حالت ‏HEX همین متن را دوباره به **بایت** تبدیل
می‌کند (`Codec.BuildPayload` → `ParseHex`) و به سیم می‌دهد. پس ترتیب بایت‌ها همان
ترتیب نوشتاری است: بالا-اول. آینه:

```
payload 01 03 00 00 00 0A  →  CRC = CDC5
کنسول چاپ می‌کند        :  CD C5
سیم RTU لازم دارد      :  C5 CD      ← کم‌ارزش اول
```

هر ابزار ‏Modbus همین را می‌خواهد (`C5 CD`). در حالت **ASCII** این نقص نیست: آن‌جا
CRC فقط «متنِ خوانا» است و ترتیب نمایش سلیقه است — و خودِ کد هم همین را می‌گوید
(`CommandChecksum.cs` سرصفحه). پس نقص **فقط** مسیر ‏HEX است.

**درستش:** یک `ChecksumBytes(payload, kind)` که برای `Crc16` دو بایت
`[low, high]` برگرداند، و `ChecksumHex` برای نمایش از آن استفاده کند. مسیر ‏HEX از
`ChecksumBytes` بخواند، نه از متن.

### ۲.۴ — NEC: سند و کد دو چیز مختلف می‌گویند، و هر دو دلیلشان غلط است (عددی)

`NecIrDecoder.cs:26` می‌گوید:

> «the tolerance is a percent in (0, 50] — past 50 the 0-space and 1-space windows overlap»

و `:109-113` بالای ۳۳ رد می‌کند، با این دلیل:

> «above 33% the tolerance windows overlap — a one space (1690 us) stops being
> distinguishable from the repeat space (2250 us) and from a zero space at the wide end»

هیچ‌کدام دقیق نیست. حساب:

| جفت | اولین هم‌پوشانی | با ۲۵٪ | با ۳۳٪ |
|---|---|---|---|
| ۰-فضا (۵۶۰) ↔ ۱-فضا (۱۶۸۷٫۵) | **۵۰٫۲٪** | جدا | جدا |
| ۱-فضا (۱۶۸۷٫۵) ↔ repeat-space (۲۲۵۰) | **۱۴٫۳٪** | **هم‌پوشان، ۴۲۲ µs مشترک** | **هم‌پوشان، ۷۳۷ µs مشترک** |

آستانهٔ هم‌پوشانیِ دو بازهٔ ±t حول A و B از `t = (B−A)/(A+B)` می‌آید.

یعنی: (الف) «۵۰» برای جفتِ ۰/۱ درست است ولی کد ۳۳ را رد می‌کند — سند و کد یکی
نیستند؛ (ب) دلیلِ ذکرشده («۰ در انتهای پهن») در ۳۳٪ رخ نمی‌دهد (۰-فضا
`[375..745]`، ۱-فضا `[1130..2244]`)، پس آن جمله **غلط** است؛ (ج) هم‌پوشانیِ
واقعی از **۱۴٪** شروع می‌شود و در **۲۵٪ — یعنی پیش‌فرضِ خودِ ابزار** — فعال است،
و کد آن را با **ترتیب شرط** حل می‌کند، نه با جدا بودن بازه‌ها.

آینه نشان می‌دهد این ترتیب چه می‌کند — یک ‏space که **هیچ‌کدام** از دو مقدار
معتبر ‏NEC نیست (نه ۱۶۸۷٫۵، نه ۲۲۵۰) با ۳۳٪ **«repeat» تأیید می‌شود**:

```
space 2250 → nec-repeat
space 2812 → nec-repeat        ← ۲۸۱۲ هرگز repeat نیست
space 2900 → tol 25: nec-error «bad leader space 2900 us»
             tol 33: nec-repeat
```

چون `repeatSpace` فقط **کف** دارد (`spaceMicros >= rspaceLo`) و سقفش
`RspaceUs*(1+tol)` است — در ۳۳٪ می‌شود ۲۹۹۲٫۵ µs، یعنی بازهٔ
`[1507.5..2992.5]` همه «repeat» شمرده می‌شود، هرچند یک ‏space سی درصد بلندتر از
مقدار اسمی خودش نباید هیچ برچسبی بگیرد.

**درستش:** یا بالای ۱۴٪ را رد کن (که پیش‌فرض ۲۵ را می‌شکند — پس نه)، یا
`repeatSpace` را به بازهٔ **متقارن** محدود کن (`Rs*(1-tol) .. Rs*(1+tol)`) و
اجازه بده برخورد با ۱-فضا در **ترتیب شرط** حل شود (که همین حالا هم فقط دو
`if` است) — و جملهٔ سند را با عددِ درست عوض کن. آنچه **نباید** بمانَد، سقفِ
یک‌طرفهٔ ۲۹۹۲ µs است.

### ۲.۵ — NEC: فریمی که کپچر قطعش می‌کند **هیچ سطری** نمی‌گیرد (ساختاری)

`NecIrDecoder.cs:305-308`:

```csharp
else
{
    i = j;          // capture ended mid-frame: no row
}
```

این درست نیست، چون هم‌سایه‌هایش خلافش را انجام می‌دهند:

| دیکودر | فریمِ قطع‌شده |
|---|---|
| `CanWireDecoder:473` | `CAN frame incomplete - the capture ends in the … field` |
| `CanFdWireDecoder:706` | همان |
| `DmxDecoder:175` | `Incomplete` («length is unknown, not short») |
| `ModbusDecoder:306` | `RTU frame may be incomplete at capture discontinuity` |
| **`NecIrDecoder`** | **هیچ** |

و بدتر: همان قطع، در **مسیر تکرار** سطر خطا **می‌گیرد**، در مسیر داده نمی‌گیرد.
آینه:

```
[leader 9ms, 4.5ms space, 4 بیت]        → هیچ خروجی
[leader 9ms, 2.25ms space] (کپچر تمام)  → nec-error «repeat missing trailing burst…»
```

یک پدیدهٔ فیزیکی، دو طبقه‌بندی. و پیام مسیر تکرار هم **غلط** است: ‏burst وجود
ندارد چون کپچر تمام شده، نه چون سیم آن را نفرستاد.

**درستش:** `AddError(…, incomplete: true)` با متن
`frame cut at the capture end (N bursts observed)`، و در `failure == "cut"` هم
سطر `Incomplete` بگذار — دقیقاً همان چیزی که `FrozenGuides:119` انتظار دارد
(`Incomplete` را خطای سیم نمی‌داند).

### ۲.۶ — هرمِ ناوبری روی رکوردِ زندهٔ منجمد **هرگز** کشیده نمی‌شود، و سند بی‌صدا می‌ماند (ساختاری)

`LogicAnalyzerWindow.xaml.cs:1320`:

```csharp
if (_rawSegmentStarts == null && _rawSegmentLength == 0
    && (laneMask & allLanes) == allLanes
    && _edgePyramid.Samples == words.Length)
```

و در `StopLive` (`:6368`):

```csharp
_rawSegmentLength = _liveStreamGapless ? 0 : _liveChunk;   // = 24576
```

پس برای **هر** رکورد زندهٔ منجمدی که از مسیر ‏board آمده، `_rawSegmentLength != 0`
و دروازه **بسته** است — یعنی همان مسیری که `R705m` می‌گوید «bars rendered from
the pyramid» برای این رکوردها **هرگز** اجرا نمی‌شود. هرم ساخته می‌شود
(`BuildCounts` ~۱۸٫۹ ‏ms در ۵‏M)، `DensityProfile` روی آن صدا زده نمی‌شود، و بعد
دور ریخته می‌شود. همان چیزی که خودِ کامنت `:1035` می‌گوید نباید بشود («ONCE PER
RECORD… it would be real work at 30 Hz on the live tail, so it is not wired
there» — این‌جا ‏wire **شده**، فقط بی‌مصرف).

و سند (`ScheduleEdgeStoreCensusR705m`) دو دروازهٔ بی‌صدا دارد:

```csharp
if (generation != _navCensusGenerationR705m) return;
if (!object.ReferenceEquals(words, _lastNavWordsR705m)) return;
```

هیچ‌کدام چیزی نمی‌نویسند. پس روی رکوردی که سریع دوبار ‏publish شده، هدر ناوبر
**بدون** سند می‌ماند و کاربر فکر می‌کند سند وجود ندارد. این نقضِ همان قانونی است
که این پروژه خودش نوشته: «a loss you can see is a measurement».

**درستش:** دروازه را از «هیچ ‏seam نداریم» به «همهٔ ‏laneها فعال و رکورد تک‌بخشی»
عوض کن (که برای رکوردِ زندهٔ تک‌burst هم درست است)، و در گیتِ ‏generation یک سطر
«census skipped: ‏record replaced» بگذار.

### ۲.۷ — صفِ لبه و اسلات‌ها: یک تشخیص که همیشه صفر است (ساختاری)

`DescribeDecodeSlotsR682e` همیشه `slots 0/4` می‌خواند، چون `TryAdmit` **یک**
فراخوان دارد و آن هم روی یک شیء دورانداختنی است (`:8467`):

```csharp
var estimate = new LogicDecodeScheduler();     // ← فقط برای تخمین
if (estimate.TryAdmit(config, rateHz, 1.0, out slot, out refusal))
```

`_decodeScheduler` واقعی (`:8492`) هرگز `TryAdmit` نمی‌بیند و `Pump` هم **هیچ**
فراخوانی در کل مخزن ندارد (‏grep: صفر). پس:

- `ActiveSlots` همیشه ۰ است و متن `slots 0/4` یک ثابت است، نه اندازه‌گیری؛
- `LogicEdgeFifo` با **کل** لبه‌های رکورد پر می‌شود (`:1147-1161`) و بعد هیچ‌کس
  آن را خالی نمی‌کند؛
- در نتیجه `DroppedEdges` عددی است دربارهٔ صفی که کسی مصرف نمی‌کند، ولی در
  هدر به‌صورت «DROPPED n edges» **گزارش** می‌شود.

این همان «تئاتر» است که کامنت خودش (`:1102`) از آن پرهیز می‌کند («pumping edges
into an engine that does not exist on this side would be theatre») — انبار کردن
همان تئاتر است، یک قدم جلوتر.

### ۲.۸ — `DroppedEdges` بین رکوردها ریست نمی‌شود (عددی)

`LogicEdgeFifo.Clear()` عمداً `_dropped` را نگه می‌دارد (`:183-189`)، و
`BuildEdgeStoreCensusR682d` در هر ‏publish `_edgeStore.Reset()` می‌زند ولی
`fifo.Clear()` فقط صف را خالی می‌کند. پس روی دومین رکوردِ متراکم، هدر
`DROPPED 2n edges` می‌گوید، نه `n`.

همین برای `PeakCount` و `AcceptedEdges` هم برقرار است (هیچ‌کدام ریست نمی‌شوند)، پس
«edge fifo peak 1360/1360» روی رکوردِ تازه حاصل‌جمع دو رکورد است، نه سقفِ رکوردِ
جاری.

استدلالِ «‏Clear عمداً افت را نگه می‌دارد» برای **پاک‌کردنِ صف** درست است («a loss
that disappears when you clear the view did not happen»)، ولی برای **رکوردِ جدید**
غلط است: رکورد دوم یک واقعیتِ دیگر است، نه یک نمای پاک‌شده.

**درستش:** یک `ResetDrops()` که **فقط** از مسیر ‏publish خوانده شود و در همان
سطر بنویسد «since this record».

### ۲.۹ — `SliceBuffers` و پنجرهٔ ثابت: انعطافِ مرده (ساختاری، خفیف)

`SliceBuffers.Take` (`:8668`) فقط با **تطابق دقیق طول** بافر را بازمی‌گرداند، و
`_decodeWindowSamples/_decodeGuardSamples` (`:490-491`) هرگز تغییر نمی‌کنند. نتیجه:
هندسهٔ دیکود **قابل تنظیم نیست** ولی کدِ بافر برای «طول‌های متغیر» نوشته شده. روی
رکوردی که هنوز در حال رشد است (پنجرهٔ آخر کوتاه‌تر است) هر ‏publish یک تخصیص
`uint[]` روی ‏LOH دارد — همان ۴ ‏MiB که `R699` می‌خواست حذف کند.

**درستش:** یا طول را به سقف گرد کن (‏last window هم بافر کامل بگیرد و فقط
`count` کمتر باشد)، یا هندسه را واقعاً قابل تنظیم کن.

---

## ۳. آنچه «نقص» به نظر می‌رسید و نبود — با دلیل

این بخش مهم‌ترین بخش سند است. هر مورد با آینه یا با خواندن کد **رد** شد.

### ۳.۱ — «DMX slot 513 را می‌شمارد ولی نمی‌نویسد» — درست است، نقص نیست

`DmxDecoder.cs:283-292`: `MaxSlots = 512` و `byteValues[MaxSlots + 1][1]` به‌عنوان
نشانگر خطا نگه داشته می‌شود، و `slotCount - MaxSlots` به‌صورت
`AddCountedWarning` شمارش می‌شود. اگر ‏slot 513 به بعد وجود داشته باشد، **یکی**
سطر خطا («the DMX universe is 512») و **یک** هشدار شمارشی می‌آید. هیچ‌چیز بی‌صدا
حذف نمی‌شود. (فرض اولیهٔ من: «۵۱۴ به بعد گم می‌شوند» — غلط بود، شمارش می‌شوند.)

### ۳.۲ — «`DmxDecoder` سوراخ را به‌عنوان ‏BREAK قبول می‌کند» — نه

`BreakUs = 88`، `MabUs = 8`، و `SeamRuns.SegmentEndAfter` هر ‏run را در ‏seam
می‌برد. یک ‏run پایین که به ‏seam می‌رسد **هرگز** BREAK شمرده نمی‌شود (قانون ‏R651)
چون طولش «پایین‌تر از حد» نیست، «نامعلوم» است. آینه: قطع ‏MAB → سطر `Incomplete`
با متن «length is unknown, not short». درست.

### ۳.۳ — «`LogicFilter.Apply` در ‏seamها ‏state را قرض می‌دهد» — نه

`:242-303`: هر ‏lane، هر ‏segment را **مستقل** پردازش می‌کند و ‏runِ معلق در انتهای
segment را `suppressed++` می‌کند. پس عددِ ‏suppressed که پنل نشان می‌دهد ‏seam-aware
است. آینه: دو ‏burst با پالس ۲ نمونه‌ای در مرز → suppressed = ۲، نه ۱.

### ۳.۴ — «`LogicTrigger.FindLast` از روی سوراخ تریگر می‌گیرد» — نه

`:196-245`: وقتی ‏qualifier لبه دارد، ایندکس‌های ‏seam **پرش** می‌شوند و از ۱ شروع
می‌کند. (بدون ‏qualifier، تریگر روی سطح است و ‏seam بی‌معنا.) درست.

### ۳.۵ — «`NativeLogicSlice` سکوت می‌کند بالای ۸۱۹۲» — نه، و متنش هم صادق است

دو بودجه دارد: مسیر غیر-compress بالای `8192` **رد** می‌کند، مسیر
edge-preserving وقتی لیست نقاط از `NativeTrace.MaxSamples` بگذرد **رد** می‌کند، و
هر دو متن متفاوت و گویا دارند («zoom rather than hiding them»). و
`NativeLogicDensity` جایگزینِ صادق است: هر لبه و هر ‏seam **شمرده** می‌شود، فقط
مستطیل می‌کشد. این طراحی است.

### ۳.۶ — «`LiveRecord.SliceAbsolute` استثنا می‌اندازد و ‏UI را می‌کشد» — نه

`:682-690` وقتی بازه کاملاً نگه‌داری‌شده نیست `InvalidOperationException`
می‌اندازد — درست است — و **همهٔ** چهار فراخوان در `LogicAnalyzerWindow.DecodedGate.cs`
داخل `try/catch` با `FailDecodedGate(ex.Message)` هستند (`:383`, `:743`, `:814`,
`:886`). پیام به کاربر می‌رسد، نه ‏stack trace.

### ۳.۷ — «`HwFrameCodec` آفست‌ها را در ‏COMPACT اشتباه می‌خواند» — نه

آینه: `EncodeReply` و `DecodeReply` را روی ۴۷۱ فریم (فقط ۰ ‏FULL) و ۶۳ فریم
(همه ‏FULL) در ۱۰۲۴ بایت اجرا کردم. `ReplyBytes(471,1) = 1023`،
`ReplyBytes(470,1) = 1021`، `MaxFramesMostlyCompact(1024) = 471`،
`MaxFramesAllFull(1024) = 63`. هر دو عدد در کامنتِ کد آمده‌اند و **درست** هستند.
bitmap با ‏bit 0 = FULL هم درست گارد شده (فریم ۰ نمی‌تواند ‏COMPACT باشد).

---

## ۴. آنچه در این دور اندازه‌گیری شد و **سالم** است (ثبت، نه نقص)

- **`PublishCapture` ترتیبش درست است**: پاک‌کردن ‏overlay → `LogicFilter.Apply` →
  `UpdateLaneEdgeCounts` → `LogicCapture` → `SetCaptureSegments` → `ShowCapture` →
  `PublishRecordToNavigator` → `BuildWindowIndex` → `UpdateWindowStats`. هیچ
  مصرف‌کننده‌ای قبل از تولیدکننده‌اش صدا زده نمی‌شود.
- **`StopLive` حسابداری‌اش صادق است**: `droppedPlusSkipped = wrapped + (held - words.Length)`
  و `_rawStartSample = droppedPlusSkipped`، پس محور از نمونهٔ اولِ واقعی شروع
  می‌شود. `_rawSegmentOffset = droppedPlusSkipped % _liveChunk` هم با آن هم‌خوان است.
  (مشکلِ §۱ جای دیگری است: سقفِ نمایشِ ۱٬۰۴۸٬۵۷۶، نه محور.)
- **`LogicDecodeScheduler.Pump`** منطقش درست است: ‏round-robin که **از جای خود
  ادامه** می‌دهد، `Requeue` در سر صف وقتی هیچ اسلاتی نپذیرفت، و
  `_sliceExpiries` وقتی بودجهٔ زمانی تمام شود. تنها مشکلش این است که **صدا زده
  نمی‌شود** (§۲.۷).
- **`DeepDecodePlanner.PlanAll`**: `start = ownedStart - g` با ‏clamp به
  `segStart`، بعد از هر ‏seam پنجره می‌شکند. آینه با ۳ ‏seam: هیچ پنجره‌ای از ‏seam
  عبور نمی‌کند.
- **`ObservedClockBitGuide.TryAdd`**: هر دو لبهٔ مجاورِ کلاک باید در **یک** segment
  دیده شوند و `left > start`, `right > sampleEdge`. یک راهنما هرگز از سوراخ
  عبور نمی‌کند. درست.
- **سقف‌ها در دیکودرها اعلام می‌شوند، نه پنهان.** هر سقفِ واقعی در
  `Signals/Decoders` دست‌کم یکی از سه لایهٔ گزارش را دارد (سطر خطا،
  `Warnings.Add`، یا `AddCountedWarning`):

  | دیکودر | سقف | چگونه گزارش می‌شود |
  |---|---|---|
  | `SpiDecoder` | ۶۵٬۵۳۶ کلمه / ۸٬۱۹۲ سلول | `AddCountedWarning` (۹ محل) |
  | `ParallelBusDecoder` | `RowCap = 4096` | `AddCountedWarning` |
  | `I2cBytes` | ۸٬۱۹۲ نشانه | `Warnings.Add` («omitted because…» و «capped») |
  | `UartBytes` | ۸٬۱۹۲ سلول | `Warnings.Add` («capped near the first…») |
  | `ManchesterDecoder` | سقفِ راهنمای سلول | `AddCountedWarning` (شمارش ‏seam) |
  | `JtagDecoder` | `MaxShiftBits = 65536` | `AddCountedWarning` (راهنماهای حذف‌شده) |
  | `DmxDecoder` | `MaxSlots = 512` | `AddCountedWarning` (اسلات‌های ۵۱۳+) |
  | **`NecIrDecoder`** | سقفِ سلول ندارد | **و هیچ هشدارِ سقفی هم ندارد — که اشکالی ندارد؛ اشکالش در §۲.۵ است** |

  یعنی جاروی `AddCountedWarning` که در L3 انجام شد و هشت دیکودر را «صفر» نشان
  داد، **به‌تنهایی** دلیل بر سکوت نیست (من در دور قبل تقریباً همین را نتیجه
  گرفتم و غلط بود): `I2cDecoder` و `UartBytes` از `Warnings.Add` استفاده
  می‌کنند و درست‌اند. تنها سکوتِ واقعی در این خانواده `NecIrDecoder` است، و آن
  هم سکوتِ سقف نیست — سکوتِ **طبقه‌بندیِ قطع** است (§۲.۵).

---

## ۵. تست‌هایی که باید اضافه شوند (نه کد، فقط قرارداد)

| # | سوژه | ادعا |
|---|---|---|
| T1 | `_lastLaneEdgeCounts` | پس از سه ‏tick زندهٔ متفاوت، `_lastLaneEdgeCounts` باید همان اعدادِ رکورد کامل باشد، نه دُم |
| T2 | Modbus RTU | فریم `01 10 7F 01 EC` باید `Incomplete` باشد، نه `CRC OK` |
| T3 | `CommandChecksum.ChecksumBytes` (پیشنهادی) | `Crc16` روی `01 03 00 00 00 0A` → `[0xC5, 0xCD]`، و مسیر ‏HEX همان را به سیم بدهد |
| T4 | `NecIrDecoder` | کپچرِ قطع در بیت ۴ → یک سطر با `Diagnostic = Incomplete` |
| T5 | `NecIrDecoder` | space = ۲۹۰۰ µs با ‏tol = ۳۳ → `nec-error`، نه `nec-repeat` |
| T6 | `LogicEdgeFifo` | `DroppedEdges` پس از ‏publish دوم باید فقط افت رکورد دوم را نشان دهد |
| T7 | پایرَمید | رکورد تک‌burst با `SegmentLength = 24576` باید مسیر هرم را باز کند |
| T8 | `DescribeDecodeSlotsR682e` | باید `ActiveSlots == 0` را از «هیچ اسلاتی پذیرفته نشد» تشخیص دهد |

---

## ۶. خط پایین این دور

۱. **«۲ میلیون» یک کلیفِ کد نیست؛ مجموعه‌ای از حدهای حسابی است** که در همان
   محدوده رفتار را از «ردیابی دقیق» به «شمارش چگالی» عوض می‌کنند. هیچ‌کدام
   تصادفی نیست، ولی هیچ‌کدام هم به کاربر گفته نمی‌شود.

۲. **بزرگ‌ترین نقصِ این دور §۲.۱ است** — نه چون پیچیده است، چون یک نامِ مستعار
   (`=`) است که سه تشخیص مستقل را آلوده می‌کند و یکی از آن‌ها لِینِ خاموش را
   به کل رکورد تعمیم می‌دهد.

۳. **دو نقص عددی (§۲.۲ و §۲.۳) هر دو در ‏Modbus‌اند** و هر دو با یک آینهٔ ۳۰ خطی
   در دو دقیقه اثبات می‌شوند. یکی «CRC OK» روی فریمی که سیم حملش نکرده، دیگری
   CRC معکوس روی سیم. اگر کاربر به ‏Modbus اعتماد ندارد، حق دارد.

۴. **هر دو نقص ‏NEC از یک ریشه‌اند**: طبقه‌بندیِ «کات‌شدن» با «فیزیکِ سیم» قاطی
   شده (`cut` به‌جای `Incomplete`) و بازه‌های هم‌پوشان با ترتیب `if` حل شده‌اند
   به‌جای هندسه. §۲.۴ با عدد نشان می‌دهد ۳۳٪ **تأیید غلط** تولید می‌کند.

۵. **دو سازوکار ساخته شده‌اند و روشن نشده‌اند**: هرم روی رکورد زندهٔ منجمد
   (§۲.۶) و صف/اسلات دیکود (§۲.۷). این همان الگویی است که `R681` و `R682d` خودشان
   نامش را گذاشته‌اند — «an engine with no product consumer is not a shipped
   feature» — و این‌جا هر دو نصفه‌کاره‌اند: ساخته، پر، و خوانده‌نشده.

۶. **هفت فرضیهٔ من غلط بود** (§۳). نسبت ۹ به ۷ همان نسبتی است که چهار سند قبلی
   هم داشتند؛ یعنی خواندنِ کد بدون آینه، در این مخزن، نیمی از اوقات اشتباه است.
