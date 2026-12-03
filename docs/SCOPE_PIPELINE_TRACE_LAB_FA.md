# لاگ مسیر اسکوپ و آزمایش مستقل سه‌کاناله

خواستهٔ این راند، ابزار تشخیصی در مسیر واقعی برنامه است، نه توسعهٔ صرف self-test. اجرا در App جدید بدون تنظیم دستی فعال است. نام و محل فایل، قالب `SCOPE_TRACE`، معنی همهٔ checkpointها، حریم خصوصی و محدودیت‌ها در [SCOPE_DATA_TRACE_FA.md](SCOPE_DATA_TRACE_FA.md) است.

## چه چیزی در خود برنامه اضافه شده است؟

- ورودی ENF در callback دیتاگرام، parser/تصمیم replay و dseq، تبدیل آن datagram به frame، سه نمونهٔ decoded هر کانال و index همان frame. پس از append نیز raw input، readback واقعی store و ولتاژ map‌شده روی همان index برای هر کانال ثبت می‌شود. این readback یک نمونه‌گیری محدود است و صحت کالیبراسیون فیزیکی را تأیید نمی‌کند.
- rolling synchronized و legacy: نمونه‌های قبل و بعد front-end/acquisition، mode، decimation، depth، seam و تنظیمات کانال. AUTO و trigger عادی/segmented نیز در مرزهای capture، decimation، front-end و تحویل نمایش checkpoint دارند.
- برای direct planar، مقادیر builder و دادهٔ **کپی‌شدهٔ واقعی** در ساختار داخلی chart، زمان، flags gap، scale و position در همان نقطه برای هر کانال ثبت می‌شوند. برای mirror rolling، static trigger، X-Y و persistence نیز checkpointهای منتخب اضافه شده‌اند. فراخوانی `RenderPlot`، mask خطوط، وجود bitmap، rebuild و زمان render جداگانه ثبت می‌شود.
- اطلاعات رویداد به حافظهٔ محدود و nonblocking می‌رود و گزارش دوره‌ای و تبدیل به متن روی timer انجام می‌شود؛ نه یک فایل‌نویسی برای هر sample. در نقطهٔ اشباع/رقابت، شمارنده‌های فقدان event افزایش می‌یابند. تنظیمات، ID و index دامنه‌های مختلف دارند؛ از راهنما برای مقایسه استفاده شود.

**این نسخه «صفر نقطهٔ کور» را تضمین نمی‌کند.** نمونه‌برداری ممکن است نقص گذرا را نبیند؛ حلقه یا logger هم ممکن است رکوردی را از دست بدهند، پایان ناگهانی process ممکن است flush نشود، تنظیمات هم‌زمان ممکن است تغییر کنند و eventها می‌توانند interleave شوند. برخی شاخه‌ها شامل pixel heatmap، همهٔ پردازش‌های میانی، تاریخچه، START پیش از اتصال collector و compositor نهایی هنوز به‌طور کامل مشاهده یا آزمایش نشده‌اند. در trigger کوتاه ممکن است UI callback پس از بسته‌شدن collector بیاید. این محدودیت‌ها را عمداً در راهنما ذکر کرده‌ایم و غیبت رخداد را سلامت نمی‌دانیم. با trace نمی‌توان ۳ میلیون مقدار در ثانیه را به فایل متنی ثبت کرد و هم‌زمان هزینهٔ ناچیز و عدم از دست‌رفتن را تضمین کرد.

## آزمایش دستی قابل تکرار در Linux

`tools/scope_pipeline_lab` یک برنامهٔ آزمایش مستقل است. داده را با fake command/datagram source از طریق **EnfDevice واقعی**، parser، session و store وارد می‌کند؛ نه یک کپی از الگوریتم decoder. الگو برای سه کانال مستقل است. این آزمایش با 3 MS/s به عنوان rate تنظیم‌شده اجرا می‌شود ولی بسته‌ها مصنوعی، کوتاه و نه real-time هستند. برای 16-bit سه کانال، شناسه و link budget fake عمداً محدودیت واقعی H743/اترنت را دور می‌زنند؛ نتیجه ادعای امکان آن پیکربندی روی برد نیست.

با SDK .NET 10 از ریشهٔ repo:

```bash
dotnet run --project tools/scope_pipeline_lab/ScopePipelineLab.csproj -- /tmp/scope-lab-logs
```

برای افزودن آزمایش CPU raster، همان تابع‌های pure از source واقعی chart در فایلی موقت استخراج می‌شوند (نه کپی نگهداری‌شده در repo):

```bash
python3 tools/scope_pipeline_lab/extract_headless_raster.py /tmp/ScopeRasterProbe.cs
dotnet run --project tools/scope_pipeline_lab/ScopePipelineLab.csproj -p:ScopeRasterSource=/tmp/ScopeRasterProbe.cs -- /tmp/scope-lab-logs
```

هر run در زیرپوشهٔ جداگانهٔ log خروجی دارد و exit code غیرصفر نشانهٔ شکست است. fake board موجود در اسمبلی Transport با reflection فراخوانی می‌شود و جزو API عمومی production نیست. این پروژه جای برنامهٔ واقعی، شبکه و WPF را نمی‌گیرد.

در محیط فعلی Linux، چون SDK .NET 10 و WindowsDesktop موجود نبود، کد lab با scratch Core/Transport روی SDK 3.1 اجرا شد؛ serial stub و سازگاری‌های scratch اعمال شده‌اند. نتایج آخرین اجرا:

1. 160 دیتاگرام 16-bit، 30720 نمونه برای **هر سه کانال** تا store؛ raw هر کانال در چند مرز بسته مستقل از parser تأیید شد. تمام 2304 مقدار نمونهٔ پنجرهٔ مستقیم Sample با oracle الگوی wire و map خود کانال بررسی شد. یک بستهٔ 8-bit نیز برای هر سه کانال، همهٔ نمونه‌ها تا builder، جداگانه بررسی شد.
2. Sample، PeakDetect، HighRes، Average، Envelope و بازگشت به Sample با decimation 1/2 و sinc 1/2 روی همان builder اجرا شدند؛ RawPoints، ProcessedPoints، RawPyramid و ProcessedBuckets پوشش یافتند. سه کانال غیرخالی بررسی شدند، اما برای خروجی عددی تمام modeها oracle مستقل کامل نداریم. BW و skew ساخته شدند، ولی oracle عددی فیلتر بررسی نشد.
3. rolling processor با تغییر متوالی همین modeها و decimation، ورودی سه کانال را با oracle مستقل چک کرد؛ خروجی‌ها غیرخالی و متناهی بودند. trigger عادی edge و advanced edge/window، پنجرهٔ کامل هر سه کانال را با oracle مستقل wire تطبیق دادند؛ این همهٔ خانواده‌های trigger، segmented یا orchestration WPF نیست.
4. replay موفق سه کانال تمام کدهای سه بسته را دقیق بازگرداند. در replay ناموفق با حذف فیزیکی یک بستهٔ مصنوعی 192-sample، timestamp با granularity یک میکروثانیه در 3 MS/s تعداد gap تخمینی 190 را گزارش کرد، index صریحاً estimated شد و این 190 جایگاه برای هر سه کانال در builder NaN بودند؛ کدهای suffix نیز بررسی شدند. این تفاوت محدودیت تخمین است، نه اثبات شمار loss روی برد.
5. از خروجی builder سه‌کاناله به توابع rasterization CPU استخراج‌شدهٔ production برای static و direct-planar رفتیم و هم pixelهای انتخابی و هم عدم اتصال از روی gap مصنوعی چک شدند. نصب داده در chart WPF، `WritePixels`، dispatcher و compositor در Linux اجرا نشدند.
6. خود فایل لاگ جدید بررسی شد: decoded، ingress و stored برای هر سه کانال در سه index انتخابی دقیقاً با الگوی ورودی منطبق‌اند و parser/frame ثبت شده است. این تست همهٔ stageهای WPF لاگ را تأیید نمی‌کند.

### هزینه

در اندازه‌گیری مصنوعی جداگانه، چهار run شامل هر کدام 33,554,432 نمونه/کانال از `SyntheticCounterDevice` تا store و سه کانال، با trace خاموش/روشن مقایسه شدند. این فقط سرعت حافظه و ingress/store روی این Linux است؛ نه بار هم‌زمان UDP، chart، ویندوز، دیسک کند یا برد. در آخرین اجرای همین محیط، زمان خاموش 639 و 576 ms و روشن 609 و 598 ms بود؛ اختلاف و نویز بین اجراها اجازهٔ نتیجه‌گیری دقیق از overhead را نمی‌دهند. مقدارهای هر اجرا در خروجی `BENCH` چاپ می‌شوند. این اعداد تضمین سقف overhead برای 3 MS/s واقعی نیستند؛ مقایسهٔ trace روشن/خاموش در Windows با دریافت واقعی، CPU، dropها، FPS، latency و اندازهٔ فایل لازم است.

## کار با لاگ روی دستگاه واقعی

برنامهٔ همین نسخه را نصب/اجرا و یک rolling و یک triggered با سه کانال و تنظیمات موردنظر بگیرید. برای هر بار، کل فایل و زمان رخداد دیده‌شده را نگه دارید؛ مشخص کنید کدام channel، acquisition mode، decimation، coupling، BW، time/div، نمایش XY/persistence و trigger انتخاب شده بود. برای بررسی overhead یک بار با متغیر `OCSFFT_SCOPE_TRACE=0` و تنظیمات یکسان تکرار کنید. قبل از نسبت‌دادن عددی به loss یا مقایسهٔ قبل/بعد، `estimated`, `event_overwritten`, `event_contended`, `ProbeError`, `age_ms` و دامنهٔ index/time آن stage را بررسی کنید. Firmware F1 بازتولیدشده در گزارش قبلی هنوز اصلاح نشده است.

### نمونهٔ بررسی‌شدهٔ فایل واقعی lab

از فایل خروجی همان run (نام و timestamp حذف شده‌اند)، برای frame اول 16-bit:

```text
DatagramFrameSeq,0,0,0   DatagramFrameCount,0,0,192
DecodedCode,0,0,-8000    DecodedCode,0,95,-7996    DecodedCode,0,191,-7991
DecodedCode,1,0,-6500    DecodedCode,1,95,-6496    DecodedCode,1,191,-6491
DecodedCode,2,0,-5000    DecodedCode,2,95,-4996    DecodedCode,2,191,-4991
```

تست مقدارهای `IngressCode` و `StoredCode` روی همان indexها را نیز برای سه کانال بررسی کرد. در لاگ اصلی قبل از هر سه‌تایی، sequence، زمان نسبی و thread نیز وجود دارد؛ مثال بالا عمداً فقط فیلدهای stage/channel/index/value را نشان می‌دهد. لاگ خام در `.arena/` موقت است و جزو داده‌های ماندگار پروژه نیست.
