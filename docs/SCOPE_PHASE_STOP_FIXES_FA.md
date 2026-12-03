# اصلاح cursor و شواهد عملیاتی فاز/توقف

این تغییرات دو ایراد قابل‌بازتولید firmware را اصلاح می‌کنند، اما اثبات نمی‌کنند که تمام رانش فاز یا همه توقف‌های Report3 رفع شده‌اند. مخصوصاً توقف‌های ناشی از شکست replay همچنان در صورت فقدان داده معتبر، عمداً fail-closed هستند؛ ادغام داده نامعتبر یا ادامه بی‌سروصدا اصلاح محسوب نمی‌شود.

## اصلاح‌ها

1. epoch محاسبه زمان ADC به لحظه پیش از راه‌اندازی تایمر منتقل شد. در حالت TIM6 مشترک هر سه ADC epoch یکسان دارند؛ زمان calibration و arm دیگر نمونه محسوب نمی‌شود. در fake HAL، calibration مصنوعی ۳ میلی‌ثانیه برای هر کانال در نرخ ۳ MS/s قبلاً cursorهای `16684/16684/300` و loss کاذب `300` ایجاد می‌کرد؛ اکنون `300/300/300` و loss صفر است.
2. شمارنده IRQ پایان DMA دیگر به شکل delta مستقل به cursor اضافه نمی‌شود؛ مرز مطلق `TC*RING+pos` با cursor حاصل از NDTR مقایسه می‌شود. callback دیررس برای wrap قبلاً مشاهده‌شده دیگر یک ring اضافی نمی‌سازد. نمونه بازتولید: قبلاً `16380→16386→32771`؛ اکنون `16380→16386→16387`. سه کانال بعد از ۷۰ wrap با callback دیررس CH1 همگی `1146883` و loss صفر دارند. همچنین سه lap واقعاً مشاهده‌نشده و loss آنها در آزمون باقی می‌ماند.

TC پیش از NDTR خوانده می‌شود: callbackهای ثبت‌شده فقط wrapهایی را گواهی می‌کنند که تا قبل از خواندن NDTR رخ داده‌اند، در حالی که NDTR ممکن است از wrap بعدی باشد؛ در این صورت این مرز ممکن است کمتر از cursor واقعی باشد، نه گواه کامل بودن آن. در صورت فقدان callback، تخمین lap از نرخ و زمان موجود همچنان استفاده می‌شود و قطعیت سخت‌افزاری نیست. شمارنده TC اشباع‌شونده ۳۲بیتی است؛ بعد از اشباع دیگر lap جدید را گواهی نمی‌کند. DWT، ISR، وقفه طولانی و cache در fake HAL مدل کامل سخت‌افزار ندارند.

MDMA عمداً محافظه‌کار است: اگر TC هنگام کپی یا حتی پیش از reap تغییر کند span کپی‌شده نامعتبر و CPU fallback فعال می‌شود. تست جدید مسیر واقعی status/deferred/reap را پوشش می‌دهد: callback دیررس به loss محافظه‌کارانه همان span می‌انجامد، اما ring دوم کاذب به cursor اضافه نمی‌شود. این تست تضمین نبود loss در MDMA واقعی نیست.

## لاگ‌ها و تفسیر

- profile firmware ردیف‌های append-only جدید `ADC_TC_COVERED`، `ADC_TC_EXTRA`، `ADC_TIME_EXTRA` دارد. به‌ترتیب تعداد observationهای callback جدیدی که در cursor/NDTR پیشاپیش پوشش داشت، دفعات غالب‌شدن مرز TC، و دفعات غالب‌شدن تخمین زمان‌اند. اینها تعداد observation، تجمیعی و بدون تفکیک کانال‌اند؛ علت قطعی loss یا تعداد نمونه گمشده نیستند. `ADC_LOSS_CURSOR_SPREAD` و `ADC_LOSS_NO_COMMON` و MDMA guardهای قبلی همچنان جداگانه گزارش می‌شوند. در firmware با profiler خاموش این شواهد موجود نیست.
- روی اولین شکست replay، `hole_age_ms` زمان از مشاهده hole در host تا شکست، `first_request_delay_ms` فاصله تا آغاز نخستین درخواست، `first_request_pending` اندازه صف در آن نقطه، و `last_command_ms` طول آخرین درخواست کنترل‌اند. `-1` یعنی مشاهده موجود نیست. `pendingHigh`/`spanHigh` از پیش وجود داشت. اینها timestamp یا سن cache در برد نیستند. `status-0x04` هنوز علت منحصربه‌فرد نیست. چهار ردیف جدید profile firmware برای درخواست‌های ناموفق `REPLAY_UNAVAILABLE`، `REPLAY_SID`، `REPLAY_EMPTY` و `REPLAY_SLOT_MISMATCH` به‌ترتیب سرویس غیرفعال/port ناموجود، SID نامعتبر، slot خالی و slot پُر با SID یا dseq متفاوت را از هم جدا می‌کنند؛ شمارنده‌ها تجمعی‌اند، پاسخ پروتکل را تغییر نمی‌دهند و slot متفاوت به‌تنهایی سن یا زمان انقضا را اثبات نمی‌کند. اندازه cache دستگاه ۴۰۹۶ packet و پنجره host ۸۱۹۲ است، اما صرف مقایسه آنها به تنهایی اثبات انقضای یک packet نیست.
- هر checkpoint برای RAW legacy، تا ۴۸ کد متوالی هر کانال را به صورت `WireCodeSeries`، مستقل از آرایه decoder، و `IngressSeries` هنگام ورود به store ثبت می‌کند. `WireCompared` و `WireMismatches` تعداد مقایسه و اختلاف wire/parser همان prefix هستند. برای ۸ بیت کد علامت‌دار و برای ۱۶ بیت signed little-endian است. checkpoint wire به group 7 و ingress به group 0 و نمونه‌های جداگانه زمان‌بندی تعلق دارند؛ فقط در صورت dseq/index و context سازگار مقایسه شوند. این مسیر probe غیر RAW legacy یا packed را پوشش نمی‌دهد و قبل از رسیدن packet به میزبان را مشاهده نمی‌کند.
- برای تخمین فاز سیگنال سینوسی با فرکانس و نرخ معلوم، از دو دستور زیر استفاده کنید؛ اولی ورودی wire و دومی ingress را بررسی می‌کند. سری ۴۸ نمونه‌ای با least squares و سه نقطه قدیمی با روش قبلی fit می‌شوند. برای ۱۰۰ kHz در ۳ MS/s، ۴۸ نمونه حدود ۱٫۶ سیکل است. پس از replay failure، محور wire/decoded فاقد پرچم تخمینی per-frame است؛ از آن بازه برای اثبات فاز استفاده نکنید.

```sh
python3 tools/scope_pipeline_lab/analyze_trace_phase.py report.txt --stage WireCodeSeries --frequency 100000 --rate 3000000
python3 tools/scope_pipeline_lab/analyze_trace_phase.py report.txt --stage IngressSeries --frequency 100000 --rate 3000000
```

Probeها حداکثر یک‌بار در ثانیه در هر گروه فعال و جمعاً حداکثر ۱۴۴ نمونه برای هر سری‌اند؛ event ring همچنان ۱۰۲۴ رکورد دارد و ممکن است در ترافیک تشخیصی هم overwrite یا contention رخ دهد. شمارنده‌های overwrite/contended را بررسی کنید؛ نبود رکورد، نبود خطا نیست. این trace هیچ تضمینی برای پوشش همه مسیرها، کل waveform یا نداشتن blind spot ندارد. ابزار fit، هم‌زمانی فیزیکی ADC، منبع، زمان‌بندی DAC یا raster ویندوز را اثبات نمی‌کند. trace با `OCSFFT_SCOPE_TRACE=0` قابل خاموش کردن است. سنجش overhead واقعی روی Windows و برد با ۳ MS/s هنوز انجام نشده است.

## اعتبارسنجی و حد باقی‌مانده

Regressionهای C با HAL ساختگی و sanitizers و آزمایش pipeline مستقل Linux اجرا می‌شوند؛ نتیجه آنها جای برد STM32، شبکه واقعی، ADC/DAC، اجرای compositor WPF یا benchmark مصرف منابع واقعی را نمی‌گیرد. نمونه آزمایشگاهی replay ناموفق برای packet گمشده ۱۹۲ نمونه‌ای، gap تخمینی ۱۹۰ نمونه را صریحاً با `SampleIndexEstimated` و NaN نشان می‌دهد، نه تعداد فیزیکی قطعی.

تغییر کد این نوبت از ایجاد دو cursor/loss کاذب جلوگیری می‌کند. برای هفت failure دارای `status-0x04` در Report3، هنوز دلیلی برای بی‌اثر کردن توقف، افزودن retry بی‌حد یا تغییر ظرفیت و ادعای رفع علت وجود ندارد. به‌همین‌ترتیب run 398 بدون replay failure فاز تخمینی متغیر داشت: اشکال cursor اصلاح‌شده می‌تواند یک failure mode باشد، ولی علت آن run اثبات نشده است. wiring واقعی `ENF_STM32_OnAdcDmaTc`، درستی clock، ترتیب NDTR/IRQ، هم‌زمانی مبدل‌ها و شرایط فیزیکی منبع/DAC باید در برد واقعی اعتبارسنجی شوند. مقادیر تقلبی بودجه شبکه/هویت برد در آزمایش Linux مجوز عملیاتی ۳ کانال ۱۶ بیت در ۳ MS/s نیستند.

نتایج این نوبت: host firmware `831/831`، FFTA `205/205` و CMSIS `208/208`، port stub `412/412`؛ نسخه‌های sanitizer همان مجموعه‌های پشتیبانی‌شده نیز گذشتند. MDMA fake HAL عادی و ASan/UBSan هرکدام `93/93`، شامل loss واقعی، TC اشباع‌شده و کپی deferred. Core/Transport در محیط Linux با SDK سازگار scratch و trace روشن `1550 passed, 0 failed, 240 skipped`؛ این build جای build نسخه هدف net10 و WPF نیست. lab سه‌کاناله داده ۸/۱۶ بیت، prefixهای wire/ingress، replay موفق/ناموفق، حالت‌های rolling/trigger و raster headless را آزمود، نه همه ترکیب‌های ممکن. benchmark مصنوعی جدا از اجرای هم‌زمان تست‌ها برای ۳۳٬۵۵۴٬۴۳۲ نمونه در هر کانال: trace خاموش `480,458 ms` و روشن `496,471 ms`؛ این فقط ingress/store مصنوعی است، نه overhead شبکه، wire probe، نمایش واقعی، Windows یا firmware.
