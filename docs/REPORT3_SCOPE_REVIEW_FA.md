# بررسی محدود گزارش جدید و مسیر Oscilloscope

مبنای این بررسی commit `d0b3142` و `Report3.txt` همان commit است. این سند ممیزی خط‌به‌خط کل Oscilloscope نیست؛ دامنه‌اش گزارش جدید، منشأ `achieved`، شاخه‌های drain و محل شکست re-arm است. self-test گزارش‌شده توسط کاربر ۸۸۴۱ قبول و صفر خطاست؛ این نتیجه تست سخت‌افزار و شبکه نیست.

## ۱. `achieved` و «موتور قدیمی»

- `OscilloscopeWindow.xaml.cs:22271–22275` نرخ نمایش‌داده‌شده را از `_fps.PointsPerSecond / _enabledCount` می‌سازد. `FpsMeter` در `OcsFFT.Charting/FpsMeter.cs` شمارندهٔ instrumentation است؛ پنجرهٔ یک‌ثانیه‌ای‌اش با `Frame()` بسته می‌شود و اگر frame نیاید مقدار منتشرشده ممکن است قدیمی بماند. در جست‌وجوی مسیر scope، مصرف `PointsPerSecond` همین وضعیت نمایش بود؛ خود نام `achieved` شاهد اجرای موتور قدیمی نیست.
- در rolling RAW، شاخهٔ direct با شرط‌های `OscilloscopeWindow.xaml.cs:14597–14602` و skip منبع Planar در `14632–14644` اجرا می‌شود؛ `_fps.AddPoints` را همان شاخه نیز در حدود `15225` تغذیه می‌کند. بنابراین `pathLife ... directSkips` با `rollPlanarBlocks:0` به‌خودی‌خود نشانهٔ نبود Planar نیست: block counter مربوط به شاخهٔ non-RAW در حدود `14300` است.
- نام `wire=LEGACY` در گزارش نیز به انتخاب encoding/protocol مربوط است (`OscilloscopeWindow.xaml.cs:4257` و `OcsFFT.Transport/EnfDevice.cs:4633`)؛ معادل اجرای موتور قدیمی acquisition نیست. ولی این به معنای حذف همهٔ اجزای قدیمی هم نیست.
- مسیرهای باقی‌مانده واقعاً وجود دارند: drain غیرplanar و پردازش `ProcessAcquiredChunk` در حدود `16576`، فراخوانی `TriggeredAcquisition.CaptureMulti` و `CaptureMultiAdvanced` به‌عنوان fallback در حدود `8497–8545`، و pipeline پردازش مشترک در `PublishProcessedAcquisition`. برای هرکدام باید قابلیت دسترسی، ورودی و لزوم نگهداری در تمام modeها جداگانه اثبات شود. حذف صرف بر اساس نام یا شمارش فایل خطرناک است.
- **ناهمگونی قابل مشاهدهٔ واحد شمارنده:** direct عدد ingest تجمعی همهٔ planeها را بر `pDecim` تقسیم می‌کند، اما مسیر chunk و block مقدار طول ورودی پیش از acquire-mode را به `AddPoints` می‌دهند (`16589`, `14307`, `17071`). direct همچنین زمانی نقطه را اضافه می‌کند که `outPerPlane > 0` باشد، و `outPerPlane` در HighRes از `rawPerOut=2*decim` استفاده می‌کند در حالی که شمارندهٔ FPS فقط بر `decim` تقسیم می‌شود (`15209–15225`, `PlanarConditioningTracker.cs:505–510`). به همین دلیل نمی‌توان این برچسب را در همهٔ مسیرها هم نرخ raw ورودی و هم نرخ خروجی پردازش‌شده دانست. تقسیم صحیح برای هر mode، رفتار بازه‌های کوچک و تغییر تنظیمات، ورودی non-RAW و تعداد کانال باید با oracle و تست integration مشخص شود؛ تعویض عجولانهٔ divisor می‌تواند معنی دیگری را خراب کند. نرخ‌ها estimate ابزار هستند، نه تأیید سلامت فیزیکی wire.

## ۲. شواهد هر run در Report3

| run | مشاهدات گزارش | برداشت محدود |
|---|---|---|
| rolling اول، خطوط 333–354 | produced=sent=271,790,891؛ dropped=0؛ 137,081 dseq gap و 34,651,114 نمونه unaccounted؛ qdrop=0 | دنبالهٔ دریافتی گزارش‌شده gap دارد؛ qdrop صفر منشأ آن را تعیین نمی‌کند. |
| triggered gen=2، خطوط 355–403 | policy v2 با channel AC؛ 3,107,659 نمونه feed و 103,584 decision بدون ثبت capture در re-arm؛ produced=21,739,771، sent=3,112,367، dropped=dma_overrun=18,627,404؛ یک overflow event | policy جدید اجرا شده؛ مقادیر firmware و event دامنه/انتساب خود را دارند. دلیل توقف دریافت، صرفاً از این گزارش ثابت نمی‌شود. |
| triggered gen=4، خطوط 405–434 | capture اولیه، سپس خطای gap re-arm؛ 79 dseq gap و 19,942 unaccounted؛ produced=sent=3,621,780 و dropped=0 | شکست فعلی از نوع gap تشخیص‌داده‌شده در re-arm است، نه همان retention-behind گزارش پیشین. منشأ gap معلوم نیست. |
| triggered gen=5، خطوط 435–462 | خطای همان policy پس از حدود 518ms؛ 83 dseq gap و 20,119 unaccounted؛ produced=sent=1,460,039 و dropped=0 | همان محدودیت استنتاج برای علت gap برقرار است. |
| rolling آخر، خطوط 464–606 | produced=sent=118,646,510؛ dropped=0؛ 7,768 dseq gap و 1,962,334 unaccounted؛ qdrop=0 | مسئله محدود به trigger نیست؛ منشأ gap هنوز تفکیک نشده است. |

`sent` تحویل به برنامه را اثبات نمی‌کند؛ گزارش، شمارنده‌های firmware را low-word می‌نامد و `unaccounted` را estimate. شمارندهٔ store-wide GapLedger تعداد holeهای نمایان برای مصرف‌کنندگان را نشان می‌دهد، نه محل از دست رفتن. `AC-monitored-no-capture` عمداً در بازهٔ paced re-arm capture ثبت نمی‌کند؛ تصمیم‌های مشاهده‌شده و نمونه‌های feed‌شده آمار acquisition loss نیستند. هشدارهای persistence و UI freeze نیز افت/تأخیر نمایش‌اند و نباید با افت wire جمع شوند.

## ۳. چرا runهای triggered روی gap متوقف می‌شوند؟

در `PlanarAdvancedTriggerRunner.cs:225`، اگر tail re-arm با gap تقاطع داشته باشد، `InvalidOperationException` پرتاب می‌شود؛ قرارداد `FeedPacedRearm` می‌گوید trigger پس از شکست نباید reuse شود. در `OscilloscopeWindow.xaml.cs:8593` catch مخصوص `WireCaptureDiscontinuityException` در بخش capture وجود دارد، اما فراخوانی re-arm در `8648` خارج از همان try قرار دارد و فقط cancellation را در جای خود می‌گیرد. خطا به `TriggerLoop` در `7938–7951` می‌رسد و run را fault می‌کند. این رفتار fail-closed مانع ارائهٔ capture ناپیوسته می‌شود، اما recovery پیوسته نیست؛ و پیشنهاد تغییر صرف نوع exception به‌تنهایی ایمن نیست، زیرا filter، cursor، prehistory، clocks، rate، retention و generation باید همگی با هم بازسازی شوند. همچنین capture پیش از re-arm تا موفقیت آن ممکن است به بخش نمایش نرسد؛ این ترتیب باید با تست App بررسی شود.

## ۴. گام‌های اصلاح و آزمون پیش از ادعای رفع

1. تعریف صریح و جداگانهٔ raw ingest، drain input، processed output و display throughput؛ طراحی counters مستقل با واحد، grid، channel count، زمان و reset معلوم. regression برای D=1 و D>1، HighRes، PeakDetect/Envelope، بازهٔ کوچک و تغییر mode و چند کانال؛ سپس تست WPF روی direct و block و nonplanar. تا آن زمان `achieved` را نرخ یکسان در همهٔ حالت‌ها تلقی نکنید.
2. طراحی recovery gap بین captureها: بازنشستگی trigger state قبلی، تشخیص wire seam واقعی، همگام‌سازی cursor همهٔ planes، ایجاد trigger/filter جدید و prehistory معتبر پس از gap؛ با policy صریح دربارهٔ warm-up و missed events. آزمایش‌های single/continuous، paired و AC/DC، gap داخل capture و در re-arm، eviction، rate/config changes، concurrent Stop/Run و cancellation لازم‌اند. از نمایش capture قطع‌شده جلوگیری شود. این سند policy بازیابی را تأییدشده یا پیاده‌سازی‌شده معرفی نمی‌کند.
3. تفکیک منشأ loss با تطبیق یک run واحد از firmware تولید/ارسال، توالی UDP در NIC/OS/socket و parser و ingest، همراه timestamps و شناسهٔ run، packet capture در نقاط مجاز، کالیبراسیون counters و آزمایش نرخ‌های پایین تا 3 MS/s با 1/2/3 کانال. `qdrop=0` و `sent=produced` هیچ‌یک به‌تنهایی شبکه یا میزبان را تبرئه نمی‌کنند.
4. persistence و UI را جداگانه با profiling و سقف نرخ/هزینه بررسی کنید؛ محدودیت نمایش را loss ورودی جا نزنید.
5. ممیزی و نقشهٔ feature/migration را کامل کنید؛ دو دستور ممیزی مستقل همراه این سند هستند. برای four Power labs و حالت‌های non-RAW، fallbackها و تست‌های Windows/برد بررسی مستقل لازم است. درصد کلی مهاجرت بدون تعریف مخرج، callerها و پوشش معتبر نیست.

## ۵. آزمون محلی و اصلاح guard

`tools/tests/check_acquisition_path_counters.py` در اولین اجرا شکست خورد: guard رشته‌ای قدیمی انتظار داشت بلافاصله پس از افزایش شمارنده، همان سطر قدیمی فراخوانی runner بیاید؛ افزودن diagnostics این مجاورت را تغییر داده بود. guard به شکل فعلی instrumentation به‌روزرسانی و ترتیب ingress check، increment و فراخوانی runner صریحاً بررسی شد. پس از اصلاح، همین guard و `check_trigger_diagnostics_wiring.py` با `.arena/py/bin/python` پاس شدند؛ هر دو ساختاری‌اند و معادل آزمون runtime نیستند. `git diff --check` نیز پاس شد.

این بررسی به تغییر کد runtime منجر نشده است: ریشهٔ loss هنوز تفکیک نشده و تغییر سیاست gap یا نرخ بدون regression و اجرای محیط Windows/برد می‌تواند ابزار را ظاهراً سالم و داده را غلط نشان دهد. ابزار و برد کاربر در این محیط اجرا نشده‌اند.
