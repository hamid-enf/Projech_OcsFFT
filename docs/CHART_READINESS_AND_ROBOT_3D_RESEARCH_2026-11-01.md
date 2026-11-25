# گزارش آمادگی چارت بومی 2D و طرح دو نمای مستقل 3D

> **وضعیت بعدی `.419–.425`:** بازرسی و انتخاب همگام نمونهٔ اصلی، کنترل ظاهر preview و ورود اتمی pose مصنوعی اضافه شدند؛ وضعیت جاری و شواهد در [`CHART_LAB_PROGRESS_2026-11-01.md`](CHART_LAB_PROGRESS_2026-11-01.md) است. هیچ SciChart یا acquisition جایگزین و هیچ telemetry/فرمان ربات اضافه نشده است.

> **به‌روزرسانی بعد از این پژوهش:** متن و برآورد زیر تصویر تاریخی `2a86848` است. در `.409–.410` ربات آفلاین مستقل و در `.415–.418` preview اختیاری Filter Designer و راهنمای گرافیکی ربات پیاده شدند؛ وضعیت جاری، آزمون‌ها و برآورد باقیمانده در [`CHART_LAB_PROGRESS_2026-11-01.md`](CHART_LAB_PROGRESS_2026-11-01.md) است. هیچ جایگزینی production، telemetry یا فرمان واقعی نتیجه نشده است.

- **تاریخ:** ۲۰۲۶-۱۱-۰۱، به وقت تهران
- **مبنای ممیزی سورس:** `2a86848acc169e5ecd440c1ac6c17e632ed70dca`، شاخهٔ کاری نشست `arena/bd917ae7-projech-ocsfft`
- **نوع کار:** تحقیق و گزارش؛ نه جایگزینی چارت محصول، نه اتصال ربات و نه کنترل حرکت.

## ۱. نتیجهٔ اجرایی

- **برای شروع طراحی و آزمایش یکپارچه‌سازی محدود، بله؛ برای جایگزین‌کردن چارت‌های محصول، هنوز نه.** موتور بومی در Lab مستقل امکانات قابل‌استفاده‌ای برای خط، نقطه، lane دیجیتال، XY، نمایش تراکم، persistence، editor مصنوعی، spectrum، heatmap و wireframe دارد، اما این‌ها هم‌ارزی محصول یا آماده‌بودن اتصال واقعی نیستند.
- نخستین پایلوت پیشنهادی یک نمودار **ثابت و فقط نمایشی** از پاسخ فیلتر `FilterDesignerWindow` است: در کنار چارت فعلی، با ورودی و نتیجهٔ محاسبهٔ یکسان، نه اتصال Scope یا تعویض پیش‌فرض. فقط بعد از تکمیل شروط این گزارش و اجازهٔ جداگانهٔ کاربر می‌توان به سوئیچ آزمایشی آن پنجره فکر کرد؛ SciChart باید دسترس‌پذیر و بازگشت فوری باشد.
- **برای Scope زنده، MSO، Editor عملیاتی، Digital Input/Output و FFT/STFT زنده فعلاً No-Go است.** ورودی واقعی، مالکیت و کیفیت داده، قراردادهای کنترل، ابعاد و تنظیمات و مقایسهٔ واقعی Windows هنوز بسته نشده‌اند. محاسبات، capture، export، measurement و acquisition نباید با مسیر نمایشی جایگزین شوند.
- نمای 3D کنونی یک **نقشهٔ ارتفاعی wireframe** مستقل است، نه بازوی ربات. نمای دوم باید زیر آن و با scene، مدل داده، انتخاب و دوربین مستقل ساخته شود؛ اولین نسخهٔ پیشنهادی صرفاً نمایش و حرکت مدل مصنوعی روی صفحه است. اتصال فقط‌خواندنی و سپس هرگونه کنترل واقعی، دو تصمیم جدا و مراحل بعدی‌اند.
- این گزارش مستندات قبلی را با کد مقایسه می‌کند؛ نبود یا محدودیت فقط در دامنهٔ فایل‌ها و مسیرهای ممیزی‌شده ادعا می‌شود. صحت، سرعت، ایمنی یا عملکرد اجرایی را از وجود API استنتاج نمی‌کند.

### جایگاه و برآورد مشروطِ باقی‌مانده

| محدودهٔ باقی‌مانده | برآورد | مرز برآورد |
|---|---:|---|
| پایلوت ثابت 2D با مقایسهٔ A/B و قابلیت برگشت | **۴ تا ۷ راند دیگر** | طراحی و اجرای پایلوت محدود؛ فرض می‌کند اجازهٔ ادامه داده شود و بازخورد Windows در دسترس باشد. تضمین پذیرش یا جایگزینی کل محصول نیست. |
| نمای دوم ربات، فقط مدل مصنوعیِ آفلاین | **۵ تا ۹ راند دیگر** | یک بازوی سری ساده، مفصل/فریم/دوربین و آزمون؛ بدون مدل تجاری تأییدشده، شبکه، collision کامل، physics یا فرمان واقعی. می‌تواند با حفظ اولویت 2D موازی شود. |
| هم‌ارزی کامل همهٔ پنجره‌ها و کنترل ربات صنعتی واقعی | **فعلاً قابل‌برآورد معتبر نیست** | به دامنهٔ انتخابی، نتایج Windows و benchmark، مدل و کنترلر واقعی و ارزیابی مستقل ایمنی وابسته است. این عددها به معنای زمان تحویل یا شمارش کل پروژه نیستند. |

## ۲. دامنه و روش

مستندات `NEXT_AGENT_HANDOFF_2026-10-27.md`، `SESSION_LOG.md`، `TEST_QUEUE.md`، `MANUAL_TESTS.md`، `ROADMAP.md`، ماتریس و قرارداد Lab بررسی شدند، اما جدول زیر بر اساس کد فعلی تنظیم شده است. مسیرهای اصلی:

- مصرف‌کنندگان محصول: [`OcsFFT.App/Views`](../OcsFFT_Solution/src/OcsFFT.App/Views/)، خصوصاً `OscilloscopeWindow`, `SignalLabWindow`, `ArbWaveEditorWindow`, `DigitalScopeWindow`, `PatternOutWindow`, `LogicAnalyzerWindow`, `MixedSignalWindow`, `FftAnalyzerWindow`, `SpectrogramWindow` و `FilterDesignerWindow`.
- کنترل‌های محصول: [`OcsFFT.Charting/Views`](../OcsFFT_Solution/src/OcsFFT.Charting/Views/) شامل `SimpleLineChart`, `DigitalLaneChart`, `MsoUnifiedChart`, `SimpleHeatmapChart`, `XyTraceChart`, `IZoomableChart`, `ZoomToolbar`, `RecordNavigator` و `TimelineStrip`.
- موتور و Lab: [`OcsFFT.Charting.Native`](../OcsFFT_Solution/src/OcsFFT.Charting.Native/)، [`NativeChartLabWindow.cs`](../OcsFFT_Solution/src/OcsFFT.App/Views/NativeChartLabWindow.cs)، [`ChartLabAnalysis.cs`](../OcsFFT_Solution/src/OcsFFT.App/Views/ChartLabAnalysis.cs) و [`ChartLabProtocol.cs`](../OcsFFT_Solution/src/OcsFFT.App/Views/ChartLabProtocol.cs).
- تحلیل و metadata: [`Core/Fft`](../OcsFFT_Solution/src/OcsFFT.Core/Fft/)، [`Core/Signals/Decoders`](../OcsFFT_Solution/src/OcsFFT.Core/Signals/Decoders/) و `ProtocolEncoderEngine.cs`.

جست‌وجوی مصرف در سورس نشان می‌دهد `NativeChartSurface`, `NativeHeatmapSurface` و `NativeMeshSurface` در مسیر App فعلاً در پنجرهٔ Lab ساخته می‌شوند؛ پنجرهٔ محصول هنوز کنترل‌های قبلی را مصرف می‌کند. خود [`OcsFFT.Charting.Native.csproj`](../OcsFFT_Solution/src/OcsFFT.Charting.Native/OcsFFT.Charting.Native.csproj) پروژه‌ای WPF آزمایشی و بدون ارجاع SciChart است؛ پروژهٔ [`OcsFFT.Charting.csproj`](../OcsFFT_Solution/src/OcsFFT.Charting/OcsFFT.Charting.csproj) به اسمبلی‌های SciChart ارجاع می‌دهد. مستقل‌بودن کتابخانه به معنی حذف وابستگی کل برنامه نیست.

**معنای وضعیت‌ها:** «Lab» یعنی نمونهٔ مصنوعی موجود است؛ «ناقص» یعنی بخشی وجود دارد ولی قرارداد یا اتصال محصول کامل نیست؛ «فقط محصول» یعنی رفتار در مسیر محصول دیده شد، نه این‌که تمام قابلیت آن از نظر اجرایی تأیید شده باشد؛ «غایب» فقط در مسیر بومی ممیزی‌شده است؛ «تأییدنشده» یعنی شاهد اجرایی کافی نداریم.

## ۳. موجودی واقعی 2D و اختلاف با محصول

| حوزه / پنجره | وضعیت و قابلیت واقعاً موجود در Lab | اختلاف مشخص با محصول و کار باقی‌مانده |
|---|---|---|
| حرکت، محور، ظاهر | **Lab + تأییدنشده در Windows جاری:** left-drag جابه‌جایی X/Y، right-drag زوم، wheel روی X، Fit/double-click؛ tick زمانی `s/ms/µs/ns`، فرکانسی `Hz/kHz/MHz/GHz`، Y راست/چپ، gutter، grid، border، سه palette و line/points. | **ناقص:** `NativeChartSurface` قرارداد `IZoomableChart`/`IVerticalPanChart` را پیاده نمی‌کند؛ signatures و رویدادهای toolbar، jump، auto-range، sticky/live-follow و بازگشت viewport نیاز به adapter دارند. برچسب‌های عمومی فعلی، از جمله `Y (a.u.)`، عنوان دلخواه واحد فیزیکی محصول نیستند؛ `LogDecade` محصول نیز معادل عمومی تأییدشده در Lab ندارد. رنگ/ضخامت/خط‌چین دلخواه برای هر سری مانند `SetLineStroke` محصول وجود ندارد. DPI/چیدمان و gesture واقعی هنوز اثبات نشده‌اند. |
| دادهٔ کوچک و متراکم | **Lab:** `NativeTrace` تا ۸٬۱۹۲ نمونه در هر trace؛ حداکثر چهار سری آنالوگ روی مقیاس Y مشترک یا ۱۶ lane دیجیتال؛ `NativeDenseAnalog` یک رکورد آنالوگ تا ۲۶۲٬۱۴۴ نمونه و حداکثر ۲٬۰۴۸ bucket نمایشی؛ NaN/Infinity و break باعث قطع رسم می‌شوند. | **ناقص:** مسیر dense فقط یک سری است و ضبط/جریان زنده نیست؛ `SimpleLineChart` محصول هفت خط دارد و یک MSO پیچیده‌تر هم جداست. ماسک gap در dense ممکن است نمونهٔ معتبر و پیک مجاور gap را پنهان کند و باید آشکار بماند؛ min/max bucket ترتیب دقیق و زمان پیک را نمی‌دهد. سقف‌ها حدود prototype هستند، نه ظرفیت acquisition. X و Y متناهی Lab به ±`1e9` محدودند و span حداقل `1e-9` است؛ رکورد خارج محدوده باید صریحاً رد یا طراحی مناسب شود، نه بریدهٔ پنهانی. |
| Scope و Signal Lab | **Lab:** نمایش چندموج کوچک، cursorهای A/B و C/D، annotationهای محدود، XY، قابلیت آزمون persistence و نمایش فلسفهٔ gap. | **فقط محصول/ناقص:** Scope از `FeedStreamMirror`, `BeginStreamRenderPass`, `RenderStreamWindow`, deskew، zoom عمیق، reference، trigger و نماهای حاصل از capture استفاده می‌کند؛ Signal Lab علاوه بر preview ثابت، stream، سه خط A/B/Math و XY trail دارد. `SetDocumentCore` Lab با نصب دادهٔ جدید view را به fit بازمی‌گرداند؛ این هنوز قرارداد refresh زنده و حفظ zoom نیست. mirror/telemetry به‌تنهایی اثبات capture بی‌نقص یا هم‌زمانی نیست. مقیاس، X offset، واحد، مرجع، cursor، measurement و export باید از صاحب واقعی داده حفظ شوند. |
| MSO ترکیبی | **Lab:** آنالوگ overlay و دیجیتال lane در layoutهای جداگانه. | **فقط محصول:** `MsoUnifiedChart` به‌طور هم‌زمان چهار analog، ۱۶ digital و شش math slot نرم‌افزاری با تنظیم هر slot، `V/div`, `YPos`, `XOffset`, midline و cursor reference دارد. سند Lab نوع layout را فقط `AnalogOverlay` یا `DigitalLanes` می‌پذیرد؛ بنابراین گذاشتن دو fixture کنار هم معادل MSO مشترک، هم‌زمانی یا scaling محصول نیست. |
| XY و persistence | **Lab:** XY به ترتیب زوج‌ها، selection، equal scale، density ‏۴۸×۳۲ و تا پنج frame؛ persistence تا ۱۶ sweep و شبکهٔ ۶۴×۴۸ با decay زمان میزبان. | **ناقص:** جفت‌سازی هم‌زمان دو کانال، trail زندهٔ محصول، سیاست نگهداری، تایم‌استمپ، حدود و مقدارهای calibrated و تنظیمات واقعی باید با owner و منبع معتبر تطبیق یابند. زمان میزبانِ persistence زمان capture نیست. |
| Arb Wave Editor | **Lab:** قلم روی جدول مصنوعی نرمال‌شده، inverse transform، baseline و undo/redo تا ۱۶ stroke. | **فقط محصول/ناقص:** محصول صفحات A/B/SUM/XY، state مستقل کانال‌ها، جدول، cursor نمونه‌محور، seam guides و رویداد `FreehandEdit` دارد؛ `DrawMaxSamples` محصول ۱٬۰۰۰٬۰۰۰ است، در حالی که editor Lab به `NativeTrace` و ۸٬۱۹۲ نمونه و مقدار خام `[-1,1]` محدود است. تاریخچهٔ واقعی `ArbEditStack`، transform، حفظ داده، خروجی و قرارداد خطا باید در صاحب محصول بمانند. قلم Lab نباید بی‌بررسی جدول یا خروجی DAC را تغییر دهد. |
| Digital Input / Logic Analyzer | **Lab:** تا ۱۶ lane، step، گروه نمایشی، cursor و edge snap، guideهای frame/bit/marker/cycle و انتخاب/پیمایش مبتنی بر metadata صریح. | **فقط محصول/ناقص:** `DigitalLaneChart` نام‌گذاری، reorder، pitch، فشرده‌سازی lane مخفی، rail/badge، capture/stream، marker/measure region، trigger، decoder band و click را دارد؛ صفحهٔ محصول چند decoder مستقل و navigator/timeline دارد. در `LaneBand` محصول `IsError`, `Track`, `DecoderInstance` و رنگ وجود دارد؛ مدل `NativeProtocolGuide` فعلی این فیلدهای مستقل را ندارد و سقف آن ۱۲۸ guide و label تا ۲۴ نویسه است. طبقه‌بندی، هویت و خطا را نباید برای جا شدن در این مدل حذف یا حدس زد. |
| Digital Output / Pattern / Encoder | **Lab:** مقایسهٔ مصنوعی preview encoder و decoder برای UART و I²C؛ frame، bit و marker واقعیِ فراهم‌شده قابل نمایش و فیلترند. | **فقط محصول/ناقص:** Digital Output دو چارت مستقل rack و encoder، تنظیمات و previewهای پروتکل متنوع دارد؛ Pattern Out هم preview جدول lane و سازنده‌های جدا دارد. adapter عمومی و چندinstance، رنگ/خطا، pin mapping و بازهٔ دادهٔ واقعی هنوز بسته نیست. ACK مصنوعی I²C مشاهدهٔ پاسخ peripheral نیست. `SourceRole` پایهٔ فیزیکی را اثبات نمی‌کند و `GroupId=0` نامشخص است؛ نه مرز bit از طول frame تقسیم می‌شود، نه پیوستگی یا تراکنش حدس زده می‌شود. |
| FFT / spectrum | **Lab:** bins محاسبهٔ محصول روی fixture مصنوعی، پنجره‌های Rect/Hann/Hamming/Blackman/FlatTop/Kaiser، ۴۸ bar نمایشی، bin selection/center و maximum محدود به دادهٔ finite و X جاری. | **ناقص:** FFT محصول live/file، چهار اندازهٔ بلوک، بازه‌های دستی، Fit/Full، peak و marker متعدد، مقایسهٔ before/after، holdهای گوناگون، harmonic comb، mask/FFT editor و نمودار waveform جدا دارد. در Lab یک trace spectrum است؛ bars حداکثر، معادل peak-hold زمانی و قلهٔ interpolated/calibrated نیست. اختلاف ابعاد مهم زیر را ببینید. |
| STFT / heatmap | **Lab:** heatmap حداکثر ۱۲۸ ستون زمان × ۱۲۹ ردیف فرکانس در هر صفحه، شش palette تقریبی، range دستی، انتخاب/fit سلول، slice و دادهٔ ناشناخته. از analyzer محصول روی fixture مصنوعی استفاده می‌شود. | **ناقص:** محصول waterfall زنده، عمق ۳۰۰ تا ۴۸۰۰ frame، پنجره/hop و range، marker زمان/فرکانس و slice پیوندخورده و max-pooling با قرارداد صریح دارد. صفحه‌بندی Lab نه جایگزین streaming/pooling است و نه تمام فرکانس‌ها را هم‌زمان نشان می‌دهد: برای اندازه‌های محصول `N=256,1024,4096` به‌ترتیب `129,513,2049` bin و حداقل `1,4,16` صفحهٔ فرکانسی لازم است؛ صفحه‌های زمانی به طول ورودی بستگی دارند. قرارداد مالکیت سلول فرکانسی Lab و محصول هم یکسان نیست؛ زیر توضیح داده شده است. Paletteهای Lab معادل رنگ دقیق محصول ادعا نشده‌اند. |
| سایر heatmapها و تحلیل‌ها | **Lab:** مدل `NativeHeatmap` اختصاص زمان–فرکانس و Y غیرمنفی است. | **فقط محصول/غایب در مدل عمومی Lab:** `SimpleHeatmapChart` برای Eye با محور Y ولتاژ، Scalogram با محور scale و Scope persistence با محور div هم به کار می‌رود؛ Y ولتاژ/div می‌تواند منفی باشد، ولی `NativeHeatmap.ValidateEdges(..., true)` آن را برای محور فرکانس رد می‌کند. همچنین `SimpleLineChart` در تحلیل‌های دیگری مثل Correlation و FRA با عنوان/واحد/`LogDecade` استفاده می‌شود. یک adapter مختص STFT جایگزین عمومی این‌ها نیست. |

### ۳.۱. سه اختلاف عددی/قراردادی تعیین‌کننده

1. **اندازهٔ FFT پیش‌فرض محصول داخل adapter Lab جا نمی‌شود.** محصول در [`FftAnalyzerWindow.xaml.cs`](../OcsFFT_Solution/src/OcsFFT.App/Views/FftAnalyzerWindow.xaml.cs#L278) اندازه‌های `4096, 16384, 65536, 262144` را دارد و پیش‌فرض `65536` است. تعداد bin یک‌طرفه به‌ترتیب `2049, 8193, 32769, 131073` است. [`SpectrumSnapshot`](../OcsFFT_Solution/src/OcsFFT.App/Views/ChartLabAnalysis.cs#L48) صراحتاً بیش از `NativeTrace.MaxSamples=8192` را رد می‌کند؛ پس فقط گزینهٔ ۴۰۹۶ از این چهار اندازه در این adapter فعلی جا می‌شود. این یک سقف **adapter نمایشی** است، نه سقف محاسبهٔ FFT یا acquisition. کاهش پنهانی binها قابل قبول نیست؛ paging/LOD با provenance و حفظ پیک/گسست باید جداگانه طراحی و آزمون شود.
2. **مالکیت سلول STFT متفاوت است.** adapter Lab لبهٔ فرکانسی را میان binها می‌گذارد: لبهٔ داخلی bin `k` برابر `(k−0.5)Δf` است. در [`StftAnalyzer.CellDb`](../OcsFFT_Solution/src/OcsFFT.Core/Fft/StftAnalyzer.cs#L416) و مسیر pooled محصول، bin با `floor(f/Δf)` تعیین می‌شود. مثال `fs=48000, N=256`: `Δf=187.5 Hz` و در `f=140.625 Hz=0.75Δf` انتخاب Lab در ردیف ۱ است، ولی فرمول محصول bin صفر می‌دهد. هر دو باید در قرارداد هدف و آزمون مرزی روشن شوند؛ نباید این تفاوت را هم‌ارزی بنامیم یا بدون تصمیم تغییر دهیم.
3. **مقدار ریاضی `−∞` با gap نامعلوم یکی نیست.** [`FilterDesign.MagnitudeDb`](../OcsFFT_Solution/src/OcsFFT.Core/Signals/FilterDesign.cs#L125) در magnitude دقیقاً صفر می‌تواند `NegativeInfinity` بدهد و خود پنجره آن را به صورت `-inf dB` می‌شناسد؛ `NativeTrace` همهٔ Yهای نامتناهی را قطع خط تلقی می‌کند. برای پایلوت باید معنای «صفر پاسخ / −∞ dB»، NaN نامعتبر و فقدان داده جدا حفظ شود و در صورت نیاز علامت خارج‌مقیاس با provenance نمایش داده شود. رفتار فعلی SciChart و adapter باید در Windows بررسی شود؛ تبدیل پنهانی به صفر یا نامعلوم مجاز نیست.

### ۳.۲. محدودیت آزمون‌های موجود

طبق مستندات، روی کد اصلاح `8b31f2d` آزمون‌های pure **555/0**، fake-WPF **877/0**، guard **463/463** و جهش انتخابی گزارش شده‌اند؛ ترتیب کارت مصنوعی پس از اصلاح در fake-WPF **15/15** و مجموع fake **892/0** ثبت شده است. اجرای جامع static **533/533** و mutation/regression جامع مربوط به snapshot قبلی `d5574ae` است، نه پس از اصلاح نهایی. این اعداد نتایج تاریخی‌اند، نه اجرای تازهٔ این گزارش؛ fake-WPF و metadata ثالث build یا رندر واقعی Windows نیستند. نتیجهٔ کارت `.400` و کارت فعلی `.405` روی Windows گزارش نشده است. self-test قدیمی `5055/1` و خطای `STFT JSON strongest cell round-trips` روی نسخهٔ قبلی باز است؛ علت آن در این گزارش ثابت نشده و نباید پاس اعلام شود.

## ۴. مسیر پیشنهادی پایلوت و معیار Go / No-Go

### ۴.۱. چرا Filter Designer، نه Scope زنده؟

[`FilterDesignerWindow`](../OcsFFT_Solution/src/OcsFFT.App/Views/FilterDesignerWindow.xaml.cs#L23) دقیقاً ۲۵۷ نقطهٔ پاسخ را از همان محاسبات Core با فرکانس مرتب DC تا Nyquist می‌سازد و `SimpleLineChart.SetParametricData`, عنوان محور، sticky zoom و `ZoomToolbar` را مصرف می‌کند؛ CSV از آرایه‌های محصول نوشته می‌شود. بنابراین نسبت به Scope/Editor/LA سطح کوچک‌تر و بدون اتصال مستقیم نمایشی به capture زنده دارد. این **پیشنهاد** برای آزمون موازی و نه مجوز تعویض است. نکتهٔ `−∞` بالا و تطبیق units و viewport مانع استفادهٔ فوری‌اند.

1. **طراحی مرز:** قرارداد دادهٔ read-only شامل `x/y`، نوع و واحد محور، کیفیت هر مقدار، gap، scale و style، همراه policyِ کپی/عمر داده. owner محاسبه و CSV همان محصول می‌ماند.
2. **سایهٔ A/B:** با انتخاب روشن کاربر، دو renderer نتیجهٔ واحد و یک snapshot مشترک می‌بینند؛ renderer جدید نه محاسبه را اجرا/بازنویسی می‌کند و نه در فایل خروجی دخالت دارد. مقدارهای غیرقابل نمایش و دامنه‌های خارج guard گزارش می‌شوند؛ fallback بی‌صدا و دادهٔ ظاهراً سالم ممنوع است.
3. **تطبیق تعامل:** محور Hz/dB، zero/NaN/`−∞`، خطای ورودی، Fit، left/right drag، wheel، zoom sticky، toolbar/jump، resize، DPI و چندپنجره‌ای در برابر قرارداد همان پنجره. adapter به‌جای اضافه‌کردن وابستگی SciChart به کتابخانهٔ بومی انتخاب می‌شود.
4. **تصمیم جداگانه:** اگر همهٔ معیارها و رضایت کاربر حاصل شد، فقط آن چارت با پرچم opt-in و پیش‌فرض/بازگشت به SciChart قابل آزمایش است. هر خطا، دادهٔ نامعتبر، افت معیار یا نیاز به قابلیت پشتیبانی‌نشده به برگشت امن و روشن منجر می‌شود. حذف DLL، مجوز یا دیگر چارت‌ها در دامنه نیست.

### ۴.۲. معیارهای پذیرش پیشنهادی، نه تستی که اکنون از کاربر بخواهیم

**داده و درستی — مانع قطعی:**

- برای ورودی مشترک، آرایه و metadata محاسبه، شمار/اندیس، زمان/فرکانس، نرخ، واحد، scale، channel، calibration، gap و نتیجهٔ measurement/CSV قبل و بعد از renderer بدون تغییر باقی بمانند؛ هنگام نیاز hash و مقایسهٔ عددی از خود منبع انجام شود. کم‌کردن نقاط فقط در نمایش با اعلام policy است، نه کم‌کردن acquisition یا ورودی اندازه‌گیری.
- تست‌های قطعی شامل نقاط مرزی و پیک باریک، نمونهٔ منفرد، NaN، `±∞` با معنای مشخص، gap/seam، viewport بریده و حالت all-invalid باشند؛ هیچ پلی بر gap یا مرز bit حدسی تولید نشود. تست پیک bucketهای **غیر-gap** انجام شود و ماسک‌شدن نمونهٔ مجاور gap صریحاً شمرده شود.
- transform مختصات برای viewport و plot rect مشترک با oracle مستقل در لبه/مرکز/خارج مقایسه شود؛ هدف پیشنهادی حداکثر **یک پیکسل فیزیکی** در نقاط قابل‌نمایش پس از اعمال DPI، و مقادیر/شناسه‌ها با tolerance عددی ازپیش‌تعریف‌شده برای هر سناریو. تفاوت فونت یا layout نباید به تغییر عدد منبع تعبیر شود.
- برای STFT، bin/cell و slice در طرفین هر لبه با قرارداد انتخاب‌شده چک شوند؛ برای decoder شناسهٔ instance، lane، track، category، error، label، span و کیفیت با metadata اصلی تطبیق یابند؛ دادهٔ فاقد metadata واقعی UNKNOWN/پشتیبانی‌نشده بماند.
- برای stream واقعی، مالکیت immutable snapshot یا lease، thread/Dispatcher، طول عمر، تولیدکننده/مصرف‌کننده و سیاست backpressure از قبل مشخص و قابل آزمون باشد؛ افت فریم نمایش به حذف نمونهٔ capture یا جعل پیوستگی منجر نشود. قطع، reconnect، تغییر نرخ و عدم‌قطعیت جدا گزارش شوند.

**Windows و رفتار:** build واقعی هدف `net472`/`win-x86` و اجرای WPF روی Windows؛ DPI حداقل ۱۰۰٪، ۱۵۰٪ و ۲۰۰٪، resize/پنجرهٔ باریک، جابه‌جایی مانیتور، بستن و بازکردن، دسترسی pointer/cursor و هر دو render path. نتیجهٔ کاربری باید به همان commit و نسخهٔ build وصل باشد. این‌ها جای fake-WPF را نمی‌گیرند و برعکس. شکست self-test قدیمی باید جداگانه triage شود، نه به حساب این تغییر بدون شاهد و نه نادیده گرفته شود.

**کارایی — پیشنهاد برای توافق پیش از benchmark:** روی **یک ماشین و build مشخص** با اندازه/DPI، داده، تعداد سری، قلم‌ها و policy برابر؛ ۳۰ ثانیه warm-up و دست‌کم سه اجرای ۵ دقیقه‌ای برای هر سناریوی نماینده. p50/p95/p99 زمان پاسخ ورودی و کار CPU مرحلهٔ رسم/submit، تعداد frame، حافظهٔ کاری/خصوصی، allocation و GC، و زمان/تعداد dropped render update ثبت شوند. `OnRender` به‌تنهایی زمان ارائهٔ واقعی فریم نیست؛ اگر latency تا ارائه ادعا شود باید timestamp/ابزار compositor مناسب ثبت شود. معیار اولیهٔ پیشنهادی: p95 هزینهٔ رسم CPU هر سناریو بیش از **۱٫۲ برابر baseline SciChart همان سناریو نباشد**، بدون crash، رشد حافظهٔ نامحدود، افت کیفیت داده یا تغییر measurement؛ این هدف اندازه‌گیری‌نشده و قابل بازنگری قبل از آزمایش است، نه نتیجه یا تضمین سرعت. soak طولانی، چندپنجره‌ای و بار capture جداگانه با زمان و اندازهٔ مشخص لازم است.

**برد:** در صورت رسیدن نوبت بررسی عملی، فقط سخت‌افزار موجود و کانال‌های واقعاً متصل مفروض‌اند؛ برد LA فعلی فقط Port H دارد، Port D و خطوط بدون اتصال خاموش و پشتیبانی نرم‌افزاری ۱۶ lane محفوظ است. هیچ سیگنال یا تجهیز خارجی فرض نمی‌شود. synthetic، loopback یا شمار telemetry به‌تنهایی نبود افت فیزیکی را اثبات نمی‌کند.

## ۵. نمای 3D اول: نمودار ارتفاعی موجود

[`NativeHeightMesh`](../OcsFFT_Solution/src/OcsFFT.Charting.Native/NativeMesh3D.cs#L13) یک شبکهٔ حداکثر `64×64` و ارتفاع نرمال‌شدهٔ `[-1,1]` با NaN ناشناخته است. [`NativeMeshSurface`](../OcsFFT_Solution/src/OcsFFT.Charting.Native/NativeMeshSurface.cs#L10) با `DrawingContext` خطوط و نقطه‌های **orthographic** را رسم می‌کند: دوربین چرخش/حرکت/زوم و presetهای بالا/جلو/کنار/مایل، فیلتر جهت شبکه، رنگ ارتفاع، انتخاب رأس finite و همسایهٔ صریح دارد. انتخاب بر مبنای فاصلهٔ صفحه‌ای است و overlap می‌تواند ambiguous باشد؛ depth picking یا هندسهٔ بسته و پنهان‌سازی واقعی سطوح نیست.

fixture ‏STFT از محاسبهٔ محصول با `N=64`, `hop=32`, `48 kS/s`، `48` frame و `33` bin ساخته می‌شود؛ مقدار dB برای ارتفاع **clamp و normalize** می‌شود و شمار unknown/clipped گزارش می‌گردد. محور کوچک فقط جهت X/Y/Z نرمال است؛ محدودهٔ زمان/فرکانس در توضیح fixture آمده، نه اینکه فریم/مقیاس فیزیکی کالیبره در صحنه وجود داشته باشد. انتخاب ارتفاع نرمال‌شده measurement نیست. برای نمودار 3D داده‌ای آینده، نگهداری هویت bin/frame و واحد اصلی، نمایش مقدار واقعی کنار مقدار clipped، چند صفحه، تست gap/overlap، عمق/occlusion در صورت نیاز و benchmark Windows لازم است. هیچ‌کدام به معنی ربات یا شبیه‌سازی physics نیست.

## ۶. نمای 3D دوم: طرح مستقل بازوی رباتیک

### ۶.۱. جای‌گذاری و رفتار

چیدمان پیشنهادی Lab از بالا به پایین: **2D اصلی → STFT/slice → 3D ارتفاعی موجود → 3D Robot مستقل**. صفحه با scroll معمولی و دو دکمهٔ مقصد جدا قابل دسترسی باشد. نکتهٔ مهم: دکمهٔ فعلی `3D TEST ↓` در [`NativeChartLabWindow.cs:199`](../OcsFFT_Solution/src/OcsFFT.App/Views/NativeChartLabWindow.cs#L199) از `ScrollToEnd()` استفاده می‌کند؛ با اضافه‌شدن ربات به انتها دیگر به نمای ارتفاعی نمی‌رسد. در پیاده‌سازی آینده باید هر دکمه به section خودش، مثلاً با `BringIntoView`، اشاره کند و resize/scroll/capture روی Windows تست شود. **این تغییر هنوز انجام نشده است.**

هر نما scene، داده، camera، انتخاب، تنظیمات و lifecycle مستقل داشته باشد. left-drag حرکت نما و right-drag زوم، با حالت واضح برای rotate/orbit؛ هر فرمان دوربین فقط دوربین همان نما را عوض کند. دکمهٔ reset فقط همان نما را بازنشانی کند. در Robot نمای world/base، top/front/side/oblique، محورهای خوانا، grid، انتخاب link/joint، tool و TCP، legend و وضعیت منبع/زمان توصیه می‌شوند. تشخیص و انتخاب باید عمق/پوشیدگی را در backend منتخب به‌درستی لحاظ کند؛ کلیک روی شیء پشت شیء دیگر نباید به‌طور نامعلوم انتخاب شود.

برای نسخه‌های بعدی، لایه‌های قابل‌خاموش‌کردنِ مدل مفصل/محور، قاب ابزار و TCP، waypoint و مسیر، محیط و collision پیشنهاد می‌شود. بازوی **actual**، هدف/commanded، **planned** و **simulated** باید با legend، نام و خط/شفافیت متفاوت متمایز شوند، نه فقط با رنگ؛ نبود هر دسته باید صریح باشد. panel مفصل مقدار و واحد، حد، وضعیت و کیفیت داده را نشان دهد؛ وضعیت gripper و اجسام متصل فقط اگر از منبع واقعیِ معتبر یا demo مشخص عرضه شده‌اند نشان داده شود. اعداد فاصله/موقعیت، وقتی calibration و frame معتبر ندارند، صرفاً مختصات مدل‌اند نه اندازه‌گیری متروژیک. نمایش‌دادن فضای کاری تقریبی، نیرو، بار یا برخورد بدون مدل/سنسور معتبر مجاز نیست.

مدل heightfield فعلی برای linkهای دلخواه، محور مفصل، مش مثلثی و موانع ساخته نشده است؛ از نام 3D نباید نتیجه گرفت که برای ربات آماده است. از مفهوم مستقل‌بودن camera و بعضی محاسبات ورودی می‌توان **پس از بررسی** استفاده کرد، نه از همان `NativeHeightMesh` به‌عنوان مدل بازو. نخست `Viewport3D` خود WPF به‌عنوان یک گزینهٔ بدون نیاز به SciChart بررسی شود، در کنار گزینهٔ projection ساده برای نمونهٔ skeleton؛ هیچ backend یا نیاز به GPU مجزا قبل از آزمون net472/x86، Render Tier، fallback، DPI، resize، depth picking و حافظه قطعی نیست. واردکردن STL/DAE و امثال آن را قابلیت آمادهٔ WPF یا این مخزن فرض نکنید؛ نیاز به parser/library و بازبینی سازگاری/مجوز دارد.

### ۶.۲. پژوهش مدل و انواع بازو

URDF ساختار درختی از `link` و `joint`، مبدأ/محور، حدود، visual و collision را مدل می‌کند؛ مفصل‌ها می‌توانند revolute، continuous، prismatic یا fixed باشند. URDF در مدل اصلی فقط درخت اجسام صلب را پوشش می‌دهد و برای حلقه‌بسته/parallel به نمایش یا حل‌کنندهٔ اضافی نیاز دارد. [1](https://ros-industrial.github.io/ros2_i_training/_source/urdf/introduction.html) استاندارد ROS REP-103 واحدهای SI و دستگاه راست‌دست را توصیه می‌کند؛ در UI می‌توان میلی‌متر/درجه نشان داد ولی واحد داخلی و تبدیل‌ها باید صریح باشند. [1](https://github.com/ros-infrastructure/rep/blob/master/rep-0103.rst)

| نوع | نیاز مدل | پیشنهاد دامنه |
|---|---|---|
| بازوی مفصلی سری، از جمله نمونه‌های صنعتی شش‌محور | زنجیرهٔ لینک صلب، محورهای چرخشی و limit هر مفصل، base/flange/TCP | **اولویت اول:** مدل عمومی مصنوعی؛ ابعاد/limit ساخته‌شده را به نام سازنده یا دستگاه واقعی جا نزنیم. |
| SCARA | ترکیبی از مفصل دورانی و خطی، حدود و TCP مناسب مدل | بعد از پشتیبانی مفصل prismatic و آزمون مدل واقعی. |
| Cartesian / gantry | محورهای خطی و دستگاه مبنا | بعد از مفصل خطی و نمایش scale/حدود. |
| Delta / موازی / حلقه‌بسته | چند زنجیرهٔ وابسته و constraints؛ حل loop و وضعیت نامعتبر | فاز بعد؛ یک درخت URDF ساده به‌تنهایی کافی نیست. |
| بازوی تجاری یا cobot | مدل دقیق سازنده، نسخهٔ کنترلر، calibration، ابزار، limit و مجوز فایل‌های visual/collision | فقط پس از انتخاب مدل/نسخه و تأیید مستقل اطلاعات؛ هم‌نامی با بازوی مصنوعی پشتیبانی تجاری نیست. |

این طبقه‌بندی معماری را جدا از نام/بازاریابی سازنده می‌بیند؛ انواع مفصلی، Cartesian، SCARA و Delta در مرور رباتیک صنعتی نیز جدا آمده‌اند. [2](https://ansys.synopsys.com/simulation-topics/what-is-industrial-robotics)

نمونه‌های **پژوهشی** برای اتصال تجاری آینده، نه پشتیبانی موجود یا تعهد به همهٔ مدل‌ها:

| منبع | چه چیزی می‌توان بررسی کرد | محدودیت مهم |
|---|---|---|
| UR / RTDE | دریافت فیلدهایی مانند `actual_q` و `timestamp` با recipe خروجی؛ نمونهٔ فقط‌خواندنی در ادامه آمده است. | recipe، نسخهٔ کنترلر و رفتار قطع/بستهٔ حذف‌شده باید مشخص باشد؛ RTDE قابلیت input هم دارد. |
| ABB / PC SDK | مرجع `MechanicalUnit.GetPosition()` خواندن `JointTarget` و overload آن خواندن `RobTarget` در دستگاه مختصات را توضیح می‌دهد. [2](https://developercenter.robotstudio.com/api/pcsdk/api/ABB.Robotics.Controllers.MotionDomain.MechanicalUnit.html) | وجود یک method خواندن، کل SDK یا یک نشست را فقط‌خواندنی نمی‌کند؛ واحد، frame، محورهای خارجی، نسخه، احراز هویت و مجوز باید برای مدل انتخابی جدا بررسی شود. |
| OPC UA Robotics | مدل استاندارد اطلاعات `MotionDeviceSystem`, controller و axis؛ `ActualPosition` تعریف شده و `ActualSpeed` اختیاری است. [1](https://reference.opcfoundation.org/specs/OPC-40010-1/7) | پشتیبانی واقعی، گواهی/دسترسی، timestamp و نرخ هر فروشنده یکسان فرض نشود؛ status معمولی `SafetyStates` تابع ایمنی مستقل نیست. |
| KUKA / RSI | برای مقایسهٔ معماری، سازنده RSI را پردازش چرخه‌ای سیگنال با امکان اثرگذاری بر حرکت معرفی می‌کند. [1](https://www.kuka.com/en-de/products/robot-systems/software/hub-technologies/kuka_robotsensorinterface) | RSI صرفاً telemetry نیست و خودبه‌خود کانال فقط‌خواندنی یا مجاز برای اتصال این پروژه محسوب نمی‌شود؛ گزینه، مدل و ارزیابی ریسک جدا لازم‌اند. |

**قرارداد دادهٔ پیشنهادی:** `RobotModel` شامل نام/نسخه/منبع و واحد؛ linkهای دارای visual و collision جدا، transforms محلی، jointهای named با parent/child، type/axis/origin/limits و در صورت پشتیبانی mimic؛ `RobotState` شامل مقادیر joint، نوع منبع (`SYNTHETIC`, `REPLAY`, `LIVE-READ-ONLY`)، timestamp و clock-domain، کیفیت، sequence فقط اگر منبع واقعاً دارد، عمر داده و calibration/model-id. برای یک زنجیرهٔ سری قراردادی، تبدیل از world به TCP به صورت `T_world_base × Π(T_parent_joint_origin × T_joint_motion(q)) × T_flange_TCP` محاسبه می‌شود؛ هندسهٔ visual هر link transform محلی خودش را دارد. ترتیب ضرب، راست‌دستی، quaternion/چرخش و واحدها با چند pose مرجع مستقل آزمون شوند. ROS `robot_state_publisher` نیز از مدل درختی و joint state، poseهای link و transform می‌سازد؛ این یک مرجع طراحی است، نه وابستگی اجباری پروژه. [2](https://docs.ros.org/en/rolling/p/robot_state_publisher/)

ورودی مدل آینده باید محدودیت اندازه/تعداد vertex/link، مسیر امن فایل، عدم دریافت خودکار منابع شبکه، منع XML external entity و خطای شفاف داشته باشد. هیچ مدل CAD، کتابخانه یا نام/لوگوی تجاری بدون بررسی مجوز و منبع وارد مخزن نمی‌شود.

### ۶.۳. قابلیت‌های نمایشی و کنترلی، با مرز روشن

**اول: فقط نمایش/kinematics آفلاین.** بازوی مصنوعی با slider مفصل، عدد و واحد، limit، reset مدل و انتخاب link؛ FK، frameهای world/base/tool/TCP، مسیر نمونه با waypoints، حالت دید و zoom، وضعیت نامعتبر، و نگهداری مستقل view. slider فقط حالت نمایشی را عوض کند؛ physics، نیروی تماس، بار، دقت کارخانه یا امنیت عملیاتی را القا نکند. مدل غیرقابل حل، دادهٔ خارج حدود و تغییر مدل با joint ناشناس واضح رد/علامت شوند. IK و مسیر دلخواه فقط پس از تعریف constraint، انتخاب جواب، singularity و آزمون جداگانه پیشنهاد می‌شوند؛ وجود شکل یا slider به معنی IK نیست.

**دوم: فقط‌خواندنی، در آینده و با اجازهٔ مستقل.** یک adapter دارای API صرفاً دریافت، مدل/نسخه/فریم و اتصال انتخاب‌شده؛ نمایش متمایز actual، target و مسیر plan با legend، source، سن/زمان و علامت `STALE / DISCONNECTED / UNKNOWN`. آخرین pose مانده پس از قطع نباید زنده یا واقعیِ فعلی معرفی شود؛ هیچ مفصل یا transform گم‌شده با مقدار قبلی/صفر پنهانی پُر نشود. از timestamp منبع، زمان دریافت و clock-domain استفاده شود؛ رکورد تکراری/قدیمی و reset زمان مشخص باشند. در tf2 نیز «آخرین transform موجود» لزوماً transform همین لحظه نیست و lookup به زمان وابسته است. [1](https://docs.ros.org/en/rolling/Tutorials/Intermediate/Tf2/Learning-About-Tf2-And-Time-Cpp.html) اگر منبع sequence ندارد، تعداد بستهٔ از‌دست‌رفته حدس زده نشود. مثال RTDE سازندهٔ UR خروجی‌های `timestamp` و `actual_q` و inputهای قابل‌نوشتن دارد و ممکن است تحت بار بعضی output packageها را رد کرده فقط جدیدترین را بفرستد؛ این موضوع عمومی همهٔ کنترلرها نیست. [1](https://docs.universal-robots.com/tutorials/communication-protocol-tutorials/rtde-guide.html) سازنده برای client فقط‌خواندنی یک input recipe خالی توصیف می‌کند؛ wrapper ما نیز نباید API فرمان یا writer در دسترس نما داشته باشد، هرچند handshake خود پروتکل همچنان لازم است. [2](https://docs.universal-robots.com/Universal_Robots_ROS2_Documentation/doc/ur_client_library/doc/architecture/rtde_client.html)

**سوم: برنامه‌ریزی/physics آینده، نه ادعای نسخهٔ نمایشی.** path صرفاً مجموعهٔ موقعیت‌هاست؛ trajectory به زمان و حدود سرعت/شتاب و شرایط مدل وابسته است. MoveIt این تفکیک و محدودیت‌های joint/position/orientation و بررسی برخورد خودی/محیط را شرح می‌دهد. [1](https://moveit.picknik.ai/main/doc/concepts/motion_planning.html) برای preview قابل اتکا باید هندسهٔ collision ربات و ابزار/قطعه/محیط، منبع و تازگی scene، swept/continuous collision یا محدودیت صریح نمونه‌برداری، limitها، IK ناممکن و singularity گزارش شوند. «برخوردی در مدل ندیدم» با «محیط واقعی امن است» یکی نیست. Gazebo را می‌توان به‌عنوان نمونهٔ simulation/physics و RViz را برای visualization مقایسه کرد؛ صرف نمایش pose به معنی شبیه‌سازی فیزیکی نیست. [1](https://gazebosim.org/docs/latest/ros2_interop/)

**چهارم: کنترل واقعی، فعلاً خارج دامنه و No-Go.** مطالعهٔ مستقلِ پروتکل هر کنترلر، مجوز روشن کاربر، ارزیابی ریسک، تأیید کارشناس مسئول و معماری safety-rated جدا از WPF لازم است. مشخص‌کردن نقش اپراتور، منبع و مقصد فرمان، تأیید حرکت، limitها، feedback، timeout/watchdog و رفتار قطع/reconnect و جلوگیری از replay خودکار ضرورت طراحی دارند، اما UI یا collision preview جای interlock، توقف اضطراری و حفاظت مستقل کنترلر/سلول نیست. اینکه قطع انرژی در هر دستگاه ایمن است نیز فرض نمی‌شود. ISO صفحهٔ رسمی `ISO 10218-1:2025` را مربوط به ربات صنعتی و `ISO 10218-2:2025` را مربوط به کاربرد و سلول رباتی معرفی می‌کند؛ این گزارش بررسی متن کامل استاندارد یا اثبات انطباق/صلاحیت حقوقی نیست. [1](https://www.iso.org/publication/PUB200102.html)

`MotorPlanner`, `MotorWire` و پنل موتور فعلی در Digital Output مربوط به تخصیص خروجی‌های PWM/servo/DC/stepper هستند؛ وجود آن‌ها FK، multi-joint synchronization، feedback موقعیت یا safety-rated robot controller نیست. هیچ اتصال خودکار بین 3D جدید و آن‌ها نباید برقرار شود.

### ۶.۴. آزمون‌های طراحی ربات برای مراحل بعدی

- **مدل مصنوعی:** زنجیرهٔ یک و دو مفصل با جواب تحلیلی FK، جهت محور و جابجایی، رادیان/درجه و متر/میلی‌متر، ترکیب base/TCP، joint ثابت/چرخشی/خطی، حدها، نام تکراری، NaN و model نامعتبر؛ برای مقایسهٔ عددی tolerance مشخص به ازای مدل و واحد ثبت شود.
- **رابط گرافیکی:** دوربین‌های 2D، 3D ارتفاعی و ربات مستقل؛ مقصد دو دکمه و scroll درست؛ state بعد از تغییر viewport دیگر دست‌نخورده؛ انتخاب واقعی link جلویی، overlap، DPI/resize و بستن پنجره؛ هیچ عمل دوربین/slider هیچ فرمان سخت‌افزاری صادر نکند.
- **در مرحلهٔ فقط‌خواندنیِ آینده:** replay ساختگی از stateهای مرتب، ناقص، تکراری، out-of-order، stale، قطع و reconnect و تغییر model-id؛ writer از API قابل دستیابی نباشد و هیچ pose stale به جای live جا زده نشود. این‌ها تست سخت‌افزار یا مجوز اتصال امروز نیستند.

## ۷. اولویت‌های اجرایی پس از تأیید کاربر

1. **P0 / 2D:** قرارداد typed-axis و viewport/toolbar و snapshot/quality؛ رفع تفاوت `−∞`/gap، adapter ثابت کم‌ریسک و A/B، بدون تغییر محاسبات یا حذف SciChart.
2. **P0 / 2D:** توسعهٔ چندسری/رکورد بزرگ و semantics gap و live-follow با حفظ data owner؛ تست‌های Windows/DPI و benchmark. تا پیش از آن Scope/measurement/MSO جایگزین نشوند.
3. **P1 / Digital:** مدل چند decoder با instance/track/error/label کامل و صریح، lanes/rail و ownership دادهٔ واقعی؛ فقط metadata موجود نمایش داده شود، نه حدس.
4. **P1 / FFT و STFT:** پوشش اندازه‌های واقعی spectrum، before/after/hold، یکسان‌سازی یا تفاوت مستند مرز سلول، live waterfall، slice و گزینه‌ها؛ export و نتایج محاسبات محصول مستقل بمانند.
5. **P1 / Editor و MSO:** قرارداد نویسندهٔ جدول و undo واقعی، اندازهٔ محصول، scaling و cursor؛ سپس نمای مشترک analog/digital/math و هم‌زمانی معتبر.
6. **P2 / 3D در کنار اولویت 2D:** نگهداری نمودار ارتفاعی موجود و افزودن section ربات مصنوعی مستقل با anchor صحیح و FK آزمون‌شده؛ سپس بنا به نیاز، پژوهش فقط‌خواندنی، collision و ارزیابی ایمنی جداگانه.

## ۸. شواهد این گزارش و بازسازی ممیزی

- در sandbox تازه، پس از fetch، درخت `FETCH_HEAD=2a86848` در **۲۴۰۲ فایل** با هش blob محتوا و mode در worktree مقایسه شد: **صفر اختلاف** و صفر فایل untracked اضافیِ غیراعلام‌شده؛ `windows-unified.log` در درخت همان commit موجود و دست‌نخورده بود. سپس با اثبات fast-forward، فقط ref/index هم‌راستا شدند؛ `reset`, `checkout` یا بازنویسی فایل‌ها انجام نشد.
- بررسی‌ها با `git ls-tree`, `git status`, `rg`, `sed`, Python 3 و خواندن فایل‌ها انجام شد؛ نمونهٔ بازسازی: `rg -n 'BlockSizes|_blockIndex' OcsFFT_Solution/src/OcsFFT.App/Views/FftAnalyzerWindow.xaml.cs`، `rg -n 'MaxSamples|MaxRows|MaxColumns|MaxGuides' OcsFFT_Solution/src/OcsFFT.Charting.Native` و `rg -n 'CellDb|Floor\(frequencyHz' OcsFFT_Solution/src/OcsFFT.Core/Fft/StftAnalyzer.cs`. مثال binها با فرمول `N/2+1` و مثال سلول با فرمول لبه‌های دو سورس محاسبه شده‌اند، نه اجرای WPF.
- ممیزی مستقل این گزارش روی snapshot بالا **28/28 بررسی static** را گذراند، از جمله بررسی ۱۸ آدرس محلی، مصرف کنترل‌ها، سقف‌ها، سه اختلاف عددی/قراردادی و scroll. اسکریپت موقت `~/sessionwork/research2026/audit.py` است و نباید بقای خارج از Git یا سازگاری آن با commitهای بعدی فرض شود. اجرای اولیهٔ آن **26/28** بود: دو بررسی به‌دلیل anchor متنی اشتباه `!IsFinite` به‌جای `!NativeTrace.IsFinite` و فرض خروج صفر برای `git diff --no-index --check` روی فایل جدید، نه به‌دلیل شکست محصول، قرمز شدند؛ پس از اصلاح خود harness همهٔ ۲۸ بررسی دوباره اجرا شدند. این شمارش، تست C# یا ادعای عملکرد اجرایی نیست.
- در این نوبت **کد محصول، داده، acquisition، تنظیمات سخت‌افزار و چارت‌ها تغییر نکردند**. تست runtime/build/Windows/برد/benchmark جدید اجرا یا ادعا نشد. مقایسهٔ بصری و پذیرش در زمان مناسب و با تصمیم کاربر باقی است؛ کارت‌های قبلی را این گزارش موفق اعلام نمی‌کند.

برای بازسازی مستقل مهم‌ترین مانع‌ها، از ریشهٔ مخزن اجرا شود؛ این قطعه فقط چند assertion static/ریاضی است و کل ممیزی ۲۸‌موردی را اجرا نمی‌کند:

```bash
python3 - <<'PY'
from pathlib import Path
import math, re
s = Path('OcsFFT_Solution/src')
a = (s/'OcsFFT.App/Views/FftAnalyzerWindow.xaml.cs').read_text(encoding='utf-8-sig')
l = (s/'OcsFFT.App/Views/ChartLabAnalysis.cs').read_text(encoding='utf-8-sig')
t = (s/'OcsFFT.Charting.Native/NativeTrace.cs').read_text(encoding='utf-8-sig')
p = (s/'OcsFFT.Charting.Native/NativeProjection.cs').read_text(encoding='utf-8-sig')
f = (s/'OcsFFT.Core/Signals/FilterDesign.cs').read_text(encoding='utf-8-sig')
c = (s/'OcsFFT.Core/Fft/StftAnalyzer.cs').read_text(encoding='utf-8-sig')
n = [int(x) for x in re.search(r'BlockSizes\s*=\s*\{([^}]+)\}', a).group(1).split(',')]
assert n == [4096, 16384, 65536, 262144] and '_blockIndex = 2' in a
assert [x//2+1 for x in n] == [2049, 8193, 32769, 131073]
assert 'MaxSamples = 8192' in t and 'NativeTrace.MaxSamples' in l
assert '(edge - 0.5) * result.BinWidthHz' in l
assert c.count('Math.Floor(frequencyHz / result.BinWidthHz)') >= 2
assert math.floor(140.625 / 187.5) == 0 and 140.625 > 0.5 * 187.5
assert 'return double.NegativeInfinity;' in f and '!NativeTrace.IsFinite' in p
print('PASS: source guards and numeric examples; not runtime/WPF/hardware')
PY
```
