# بررسی Report3 و self-test ویندوز — ورودی 3adeda3

ورودی: `Report3.txt` در commit `3adeda3`، ۶۷۸ خط، SHA-256 `5da18c1db6a2edde73ba09dc1ae0e0cebc99dcf9ed5c2d1abbb9c8f2cf2899aa`. نتایج ارسالی Windows: Oscilloscope `1285/0` (۳۱ مورد از ۲۷۱ Core، ۲۴۰ Core و ۵ external اجرا نشده)؛ Platform & system `1339/1` (۳۳ مورد Core، ۲۳۸ Core skipped، external اجرا شده). این دو نتیجه برای نسخهٔ پیش از اصلاح زیرند.

## شکست FastMetrics

تست App انتظار داشت PeakDetect و Envelope با ۱۵۰٬۰۰۰ نمونه و decimation=1 رد شوند. قرارداد جاری، بدون bandwidth limit مؤثر، برای هر دو mode سقف ۱۹۶٬۶۰۸ نمونه دارد؛ بنابراین این انتظار قدیمی بود، نه شاهدی از fallback خام. تست جایگزین برای هر mode جداگانه پنجره‌های دقیق ۱۵۰٬۰۰۰ و ۱۹۶٬۶۰۸ را با moments حاصل از پردازش واقعی مقایسه می‌کند و ۱۹۶٬۶۰۹ را با reason `ProcessedWindowTooLarge` و مقادیر NaN رد می‌کند. شکل موج Envelope عمداً RMS متفاوتی با خام دارد. مقایسه از تابع پردازش Core به عنوان oracle استفاده می‌کند؛ تست مستقل تمام pipeline یا ویندوز نیست. Core پیش‌تر هم تست مرزی و oracle داشته است.

## شواهد اجراهای 397–401

همه با سه کانال و replay Auto بودند؛ `missing/ch=0` و `qdrop=0` تنها شمارنده‌های میزبان‌اند. زمان‌ها تقریبی‌اند. `filled` ممکن است شامل بستهٔ اصلیِ دیررس باشد.

| trace | حالت / مدت | replay requests/filled/failures | produced / sent / dropped برد | یافته |
|---|---|---:|---:|---|
| 397 | rolling / 12.4 s | 0/0/0 | 20,477,341 / 1,327,770 / 19,149,571 | جریان حدود 0.443 s داده/channel پیش رفت و راکد شد؛ stale warning؛ یک overflow؛ dma_overrun=19,149,571؛ capacity-stop=False |
| 398 | rolling / 59.9 s | 5862/5862/0 | 179,433,952 / 179,433,952 / 0 | pending/span high 2661/2661؛ DAC underrun recoveries کانال ۱/۲ برابر 1/1 |
| 399 | triggered / 33 s | 1643/1643/0 | 98,880,282 / 98,880,282 / 0 | pending/span high 1685/1685؛ re-arm AC طولانی |
| 400 | triggered / 26 s | 1196/1196/0 | 78,168,430 / 78,168,430 / 0 | pending/span high 2757/2757؛ re-arm AC طولانی |
| 401 | rolling / 11.5 s | 1182/1182/0 | 34,354,010 / 34,354,010 / 0 | pending/span high 1181/1289 |

در 397، dseq gap و برآورد unaccounted صفر **به معنی نبود loss نیست**: نمونه‌های dropشده پیش از ارسال در شمارندهٔ برد آمده‌اند. firmware با `engine_status64`، oldest سریع‌ترین کانال و cursor کندترین کانال loss مشترک را محاسبه می‌کند؛ `ADC_LOSS_CURSOR_SPREAD` حداکثر 16,561,647 و `ADC_LOSS_NO_COMMON` حداکثر 15,513,071 grid را نشان می‌دهند. این‌ها از ناسازگاری/فاصلهٔ cursorها و نبود ناحیهٔ مشترک در مشاهدات پشتیبانی می‌کنند، ولی علت ریشه‌ای، منشأ اختلاف یا علت توقف خروجی را مشخص نمی‌کنند. ADC OVR latch و DMA error code ثبت‌شده صفر بودند؛ این‌ها علت loss را رد یا اثبات نمی‌کنند. `DATA_TX_REFUSED` در هر پنج اجرا دیده می‌شود و به تنهایی تعداد loss نیست. مقایسهٔ firmware، clocks و stage/MDMA روی برد و بازتولید کنترل‌شده لازم است. capacity-stop فعال‌شده گزارش نشده است و نباید این run را به آن نسبت داد.

در 398–401 نه gap ثبت‌شده، نه dropped در finals و نه failure replay گزارش شده؛ این شواهد مثبت محدودند، نه اثبات continuity فیزیکی یا throughput پایدار. در 399/400 شمارنده‌های re-arm با نبود capture به‌ترتیب دست‌کم 98,309,561 و 77,799,634 نمونه و 2,277,529 و 518,401 تصمیم‌اند؛ شمارندهٔ افت ADC نیستند. مسئلهٔ re-arm همچنان باز است.

398 در گزارش raw retained پایان drain برای CH2/CH3 عبارت `unavailable(snapshot) gap=unknown` داشت. این گزارش از `PlanarRawMetricsDiagnostic.Format` است، نه transitionهای cache زندهٔ `PlanarFastMetricsFeed`: یک snapshot مشترک capture می‌شود و `TryMeasureWindow` برای هر کانال retention را تأیید می‌کند. پیشروی و eviction هم‌زمان در حین محاسبه یک توضیح ممکن است، ولی لاگ علت قطعی را نمی‌گوید. نبود warning transition زنده شاهد دسترسی یا نبود gap در آن گزارش نیست. دو UI-freeze و یک first-chance `WSACancelBlockingCall` هنگام close هم ثبت شده‌اند؛ لاگ به تنهایی ریشهٔ آن‌ها یا آسیب به داده را ثابت نمی‌کند.

## اصلاح محدود گزارش integrity

در STOP، drop معتبر برد (wide در صورت اعتبار، در غیر این صورت low word) یا overflow باعث هشدار UI می‌شود حتی وقتی wire estimate و host gap صفرند. verdict ضبط deep planar نیز در این حالت `INCOMPLETE` است؛ overflow بدون شمارش نمونه تفسیر می‌شود و count از آن اختراع نمی‌شود. آرشیو RAW جداگانه از قبل در final بررسی overflow و drops را داشت. این تغییر پایان run را بهتر گزارش می‌کند؛ به معنی توقف fail-closed بلادرنگ همهٔ حالت‌ها، ترمیم داده، رفع مشکل firmware یا اثبات continuity نیست. دریافت رویداد و STATS تضمین نشده‌اند و در run 397 ضبط deep خاموش بوده است.

## آزمون‌های این راند و محدودیت‌ها

- harness موقت Linux: فایل واقعی `PlanarFastMetricsFeed.cs` و بخش جدید تست App با Core scratch، شش حالت مرزی بالا PASS؛ WPF نیست.
- harness موقت verdict: خود helper و تست استخراج‌شده PASS؛ warningهای CS0649 مربوط به فیلدهای استفاده‌نشده در harness ناقص‌اند، نه build کامل App.
- focused Core/Transport روی scratch SDK 3.1 با stub و سازگاری‌های شرح‌داده‌شده در گزارش قبلی: `1543/0`, 240 Core skipped. parser هر دو فایل App صفر خطای نحوی؛ guards trace، counters، trigger، ingress، measurement، persistence و diagnostic labels و `git diff --check` PASS. parser، semantic build WPF نیست. Firmware در این راند تغییر نکرد؛ نتایج host/stub راند قبل جای آزمون روی برد نیستند.
- PG-1 recovery هماهنگ، root cause run 397، re-arm، رفتار UI واقعی و ممیزی کل موتور همچنان بازند. CI قبلی به علت حساب/محدودیت هزینه اجرا نشده بود و این گزارش CI سبز ادعا نمی‌کند.

## بازآزمایی پیشنهادی Windows و برد

۱. همین شاخه را با commit جدید pull کنید، .NET 10 SDK را تأیید و در PowerShell از `OcsFFT_Solution` اجرا کنید: `dotnet build .\OcsFFT.sln -c Release` و `dotnet run --project .\src\OcsFFT.App\OcsFFT.App.csproj -c Release`.
۲. در Self-test هر دو بخش Oscilloscope و Platform & system را اجرا و نتیجهٔ کامل و فهرست skippedها و هر failure را ارسال کنید؛ شمارندهٔ موفقیت با اضافه‌شدن تست‌ها تغییر می‌کند. این آزمایش نسخهٔ واقعی WPF است.
۳. با firmware و تنظیمات شناسایی‌شده، rolling و triggered را با سه کانال تکرار کنید؛ لاگ کامل از START تا STOP، trace، replay setup/counters، STATS/overflow، wide STOP و hardware/profile diagnostics را نگه دارید. در صورت مشاهدهٔ سکون، زمان شروع سکون و وضعیت UI را بنویسید و دستی STOP کنید؛ زمان‌بندی UI و داده‌های retained لزوماً ساعت ADC نیستند. با نرخ پایین‌تر نیز مقایسه کنید. برای تست جداگانهٔ verdict ضبط، deep record را روی فضای کافی روشن کنید؛ هرگز دادهٔ ناقص را lossless فرض نکنید. بدون تولید عمدی fault، ظاهر شدن هشدار جدید قابل تضمین نیست.
۴. برای تشخیص 397، نسخه/تنظیمات firmware، مدل برد، کابل و نرخ/کانال‌های دقیق و تکرارپذیری را کنار لاگ بفرستید؛ آزمایش علت نیاز به instrumentation و بررسی مستقل دارد.
