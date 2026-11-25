# START، XFER، دیجیتال، Measurement و نمای بومی MSO — R282.433

این سند وضعیت شش مسیر موازی را از روی سورس و آزمون‌های همین مجموعه ثبت می‌کند؛ هیچ‌کدام جای build/اجرای Windows یا آزمون برد را نمی‌گیرند. گزارش‌های مبدأ و شناسه‌های هر سه ZIP در [`REPORTS_REVIEW_2026-11-01.md`](REPORTS_REVIEW_2026-11-01.md) هستند. هیچ patch آمادهٔ گزارش اعمال نشده است. SciChart، مسیر capture و measurement حذف یا با موتور آزمایشی جایگزین نشده‌اند. SPI پرسرعت، 3D و رباتیک در دامنهٔ این مجموعه نیستند.

## ۱. Scope / START

- `EnfDevice.Start` پیش از ارسال فرمان، دریافت را تا تعیین SID با سقف **۴۰۹۶ دیتاگرام و ۴ MiB payload** با کپی مالکیت‌دار نگه می‌دارد. parser سایه پاسخ کنترل را فوری پردازش می‌کند؛ پس از ACK معتبر، دیتاگرام‌ها به‌ترتیب arrival با parser اصلی replay می‌شوند. بستهٔ مختلط داده/پاسخ نیز replay می‌شود، اما پاسخ کنترل، شمار دریافت و log دوبار ثبت نمی‌شوند. callback داده روی thread فراخوانندهٔ START هنگام replay رخ می‌دهد و تحت قفل `_gate` نیست؛ مصرف‌کننده باید برای این قرارداد آماده باشد. شمار `StaleResponsesDropped` در عمر instance تجمعی است؛ START mailbox فرمان بعدی را پاک نمی‌کند و برای آمار یک run باید اختلاف دو snapshot گرفته شود.
- ورود هم‌زمان به START یا Configure در هر دو ترتیب رد می‌شود؛ Close هم Configure معلق را لغو می‌کند. در تکرار Configure، از لحظهٔ ارسال SET تا echo معتبر، حالت Armed قبلی نامعتبر می‌شود: timeout/echo نامعتبر نمی‌تواند با تنظیمات قدیمی START کند. خطای اعتبارسنجی قبل از ارسال، تنظیم قبلی را حفظ می‌کند. lease شروع تا پایان STOP خطا نگه داشته می‌شود تا STOP قدیمی اجرای جدید را متوقف نکند؛ شکست START حتی اگر STOP پاسخ ندهد host را از Armed خارج و Configure موفق تازه را الزامی می‌کند. این به معنی تأیید توقف فیزیکی نیست. Stop/Close هنگام انتظار، شروع را لغو می‌کنند. SID صفر، پاسخ ناقص/بدشکل، timeout و سرریز آشکارا شروع را رد می‌کنند؛ STOP در شکست صرفاً **best-effort** است و تأیید وضعیت فیزیکی برد نیست. مقدار `StartupUnbufferedDatagrams` تعداد دیتاگرام کپی‌نشده است، نه تعداد نمونهٔ گمشده. telemetry فقط آنچه نرم‌افزار مشاهده کرده را می‌شمارد، نه اثبات zero-loss یا زمان واقعی ADC.
- Scope همهٔ `DeviceStreamSource`ها را **قبل از START** subscribe می‌کند. پس از موفقیت، مالکیت به run منتقل می‌شود؛ در شکست یا انتشار ناقص mapping، tapها unsubscribe و حذف و در صورت شروع‌شدن STOP best-effort درخواست می‌شود. probe بلوک واقعی Scope را بدون بازنویسی از سورس استخراج و با دستگاه، parser و tap واقعی اما transport و window ساختگی اجرا می‌کند؛ WPF اجرا نمی‌شود.
- red قدیمی ۵ بسته پیش و ۳ پس از ACK فقط ۳ frame/۴۸ نمونه با gap صفر منتشر می‌کرد؛ probe جاری **43/0** با محتوای تک‌تک نمونه‌ها، مختلط، SID خارجی، gap/duplicate/out-of-order، capهای جدا، لغو Stop/Close، ورود مجدد، timeout، رقابت دوطرفهٔ Configure و START، failure cleanup و چهار آزمون بلوک Scope سبز است. static wiring **2/2**؛ این interleaving مصنوعی اثبات رفتار همهٔ زمان‌بندی‌ها یا شبکه/برد نیست.

## ۲. XFER / firmware

- در modeهای aggregate، `K>2048` روی میزبان پیش از ارسال SET و روی firmware پیش از arm رد می‌شود. RAW مشمول این سقف نیست. هدف تجمیع ارسال `min(700, channels × (3 + floor(2048/K) × windowBytes))` است تا مثلاً MINMAX/K=16 و یک کانال به‌دلیل نرسیدن به ۷۰۰ بایت قفل نشود. سقف، سازگاری با flash قدیمی و نرخ شبکهٔ قابل‌تحقق را ثابت نمی‌کند.
- در STOP و ورود MAXPERF، پنجره‌های کامل مشاهده‌شده flush و tail ناقص بدون padding یک‌بار dropped می‌شود. در P0 بودجه برای K فرد به پنجرهٔ کامل پایین گرد می‌شود؛ در loss نامتقارن مقدار loss به تولید مشترک محدود و suffix پنجرهٔ بریده جدا از `dma_overruns` dropped می‌شود، تا پنجرهٔ بعدی روی grid اولیه بماند.
- در engine میزبان: **288/288** عادی و **288/288** ASan/UBSan؛ oracle مستقل همهٔ مقدارها و channelها در **۲۷۰ حالت** از ۵ mode × ۱۸ K × ۳ mask و مرزها را مقایسه می‌کند. دو backend FFTA هرکدام **27/27** و دو اجرای port stub هرکدام **187/187**؛ mirror پروتکل **154/154** و بدون MAXPERF است. این تست‌ها سنتتیک‌اند. ledger فقط تا آخرین Poll مشاهده‌شده پوشش دارد؛ نمونه‌های میان آن و توقف فیزیکی هنوز اثبات نشده‌اند. build و flash firmware یا رفتار واقعی TX/DMA انجام نشده است.

## ۳. دیجیتال و مرز بیت

`tools/DigitalGoldenProbe/vectors_uart_i2c.json` چهار بردار UART 8N1/8E1 و I²C write/read است که از `session_3/vectors_all.json` بستهٔ دریافتی انتخاب شده‌اند. SHA-256 مجموعهٔ اصلی `2d2458b2244fff3ba55b49765349940e2fec0d627b9ee28c2fcf77e47149ffc5` و زیرمجموعه `f07754bfaf2cbec7f15c431517e60fdbfe0cf7af3145a94fea7aacc2075b8cca` است. بردارها از twin گزارش و internal-roundtrip هستند؛ مرجع استاندارد مستقل یا مشاهدهٔ سخت‌افزار نیستند.

C# decoder و راهنمای محصول **20/0**: بایت، parity، ACK/NACK، مرزهای گزارش، bit labels، و قطع gap عمدی را می‌سنجند؛ هر بردار I²C همچنین با تغییر نامنظم طول سطح‌ها اجرا می‌شود و مرزها از لبه‌های واقعی clock انتظار می‌روند، نه تقسیم حدسی span. سه جهش قابل‌کامپایل شامل ترتیب بیت UART، تقسیم مساوی مصنوعی I²C و ترتیب بیت I²C همگی **3/3** با assertion نام‌دار گرفتار شدند. فقط ۴ مورد از ۲۶ بردار بررسی شده‌اند؛ افزایشی/همهٔ پروتکل‌ها و firmware decoder هنوز انجام نشده‌اند. ۱۶ lane نرم‌افزاری باقی است؛ برد فعلی فقط Port H دارد و Port D و خطوط بدون اتصال خاموش بمانند.

## ۴. Measurement / MSO

`MixedCorrelationMath.Analyze` در ورودی مستقیم `MixedCapture` قبلاً lane خارج از `LaneCount` را تا بیت ۳۰ می‌خواند، channel آنالوگ غایب را ۰ Vpp/RMS نشان می‌داد و در وجود NaN می‌توانست Vpp محدود و edgeهای دو سوی دادهٔ نامعتبر را کنار هم گزارش کند. fixture واقعی **3/6 شکست → 9/0** این موارد را بازتولید و اصلاح کرد: lane خارج capture و مقادیر آنالوگ نامعتبر/بزرگ‌تر از حد امن RMS، نتیجهٔ آنالوگ و cross-domain را نامعلوم می‌گذارند؛ آمار دیجیتال مستقل باقی می‌ماند. همان حد محافظه‌کار قبلی `0.5*sqrt(Double.MaxValue/N)` در گذر محاسبهٔ موجود بررسی می‌شود، نه یک گذر اضافی. فراخواننده باید آرایه‌ها را در طول محاسبه ثابت نگه دارد.

در UI، برای multi-burst که زمان بین burstها مشخص نیست، نوار correlation به‌جای شمارش edge دو سوی seam یا گزارش فرکانس/تأخیر ساختگی `unavailable` می‌گوید. بلوک واقعی UI استخراج‌شده با کنترل‌های ساختگی چهار حالت دیگر را می‌سنجد؛ مجموع **15/0** و static guard **2/2** است. این فقط نوار correlation را محافظت می‌کند، نه تمام measurementها؛ pair فعلی آخرین لبهٔ صعودی آنالوگ پیش از edge دیجیتال است و هم‌زمانی فیزیکی یا calibration را ثابت نمی‌کند.

## ۵. Signal Lab

`SignalTableParser` فهرست sweep، arbitrary و FSK را invariant و اتمی می‌خواند: جداکننده‌ها comma، semicolon یا whitespace، خطای توکن نامعتبر یا non-finite با مکان، و خروجی جزئی ممنوع است. بنابراین `1,25` عمداً **دو مقدار** است، نه اعشار ۱٫۲۵؛ tooltip همین قرارداد را هشدار می‌دهد. C# با فرهنگ comma-decimal **10/10** و wiring/XAML ساختاری **2/2**؛ اجرای رابط واقعی هنوز باقی است.

## ۶. نمودار بومی 2D موازی MSO

دکمهٔ اختیاری `Native 2D · analog slice` از **نمای aligned آنالوگ MSO** یک snapshot viewport را باز می‌کند، نه ADC خام. نمونه‌های اصلی به تعداد حداکثر **8192** بدون resampling یا truncation پنهان و با مختصات `(firstIndex+i)/fs` حفظ می‌شوند؛ بازهٔ بزرگ‌تر، انتخاب تهی یا multi-burst نامطمئن صریحاً رد می‌شود. ممکن است نمای MSO قبلاً interpolation داشته باشد؛ source note، نام منبع و نامعلوم‌بودن timing/continuity و نبود digital/math و auto-refresh در عنوان/وضعیت دیده می‌شوند. SciChart و دادهٔ اصلی دست‌نخورده‌اند.

آزمون مرزهای دقیق `7/48000` تا `27/48000` ابتدا **632/1** بود؛ binary search روی مختصات خود نمایش اصلاح شد. pure **633/0**، fake-WPF **1108/0**، integration PASS، guard **558/558**، جهش منتخب **7/7**، wiring جدید **2/2** و WPF metadata ثالث PASS. fake کنترل واقعی WPF یا رندر/DPI Windows نیست؛ benchmark، parity با SciChart و capture/measurement برد نیست.

## باقی‌مانده و اولویت

۱. بررسی آخرین Poll تا توقف فیزیکی، DMA چند-wrap/بافر و end-to-end برد و قطع/overflow بدون جعل gap. ۲. decoderهای دیگر و بردارهای مستقل، state/seam افزایشی، سازگاری نسخه/capability/fallback و بودجهٔ واقعی پیش از هر offload. ۳. trigger/search و recorder/LEI با قرارداد ownership و shadow هم‌ارز، بدون کاهش acquisition. ۴. پایداری/کارایی محاسبهٔ measurement، provenance و alignment واقعی MSO، تست عددی و burstهای منفصل. ۵. بررسی جداگانهٔ lifecycle `Open/Close` و interleavingهای آزمایش‌نشده؛ leaseهای START/Configure اثبات همهٔ ترتیب‌ها نیستند. ۶. هم‌ارزی 2D برای Scope/LA/DO/Editor و FFT/STFT، markerهای ناشی از پروتکل، ظاهر و drag/zoom، benchmark و Windows/DPI. ۷. build و self-test واقعی Windows؛ شکست تاریخی STFT **5055/1** و Signal Lab محدود Linux **541/2 با 185 skipped** پاس تلقی نمی‌شوند. بستهٔ نزدیک با هم‌پوشانی مسیرها به‌طور مشروط **۷ تا ۱۱ راند دیگر** برآورد می‌شود، نه اتمام کل پروژه یا پذیرش دستگاه.

روش بازسازی و فرمان‌ها در [`AGENT_BUILD_AND_TEST_PLAYBOOK_2026-10-30.md`](AGENT_BUILD_AND_TEST_PLAYBOOK_2026-10-30.md) و کارت اختیاری بدون تجهیز خارجی در [`MANUAL_TESTS.md`](MANUAL_TESTS.md) ثبت است.

### آزمون موجود transport در runner فیلترشدهٔ Linux

`run_transport_selftest.py` علاوه بر probe جدید، `EnfDeviceSelfTest` موجود را با برد ساختگی به بخش انتخابی self-test ثبت می‌کند. بخش Power + transport **282/0** بود؛ ۱۸۹ case بخش‌های دیگر طبق filter اجرا نشدند و ۱۴۲ assertion در زیرگزارش transport گذشت. این master self-test نیست. بخش Scope + transport **686/3** با ۱۷۴ case skipped و بخش LA + transport **583/2** با ۱۸۴ case skipped بودند؛ هر پنج failure ناشی از فقدان `System.Web.Extensions` در runtime سازگاری Linux است، نه PASS ویندوز و نه اثبات خرابی خود محصول. خروجی‌ها حفظ و برای عامل بعدی در session log ثبت شده‌اند.

### جمع‌بندی شش راند برای کاربر

| راند | انجام‌شده | تست شما | مانده |
|---|---|---|---|
| ۱ — START/Scope | حفظ prefix، ترتیب و rollback؛ تست مصنوعی 43/0. | فعلاً لازم نیست؛ تست برد بعد از build ویندوز، بدون فرض سیگنال خارجی. | پیوستگی end-to-end و زمان‌بندی واقعی. |
| ۲ — XFER | progress و ledger تا آخرین Poll؛ firmware host 288/288. | فعلاً لازم نیست؛ firmware جدید هنوز build/flash نشده است. | توقف فیزیکی، DMA و TX روی برد. |
| ۳ — دیجیتال | چهار بردار UART/I²C، لبه و gap؛ 20/0. | فعلاً لازم نیست؛ fixtureها مصنوعی‌اند. | ۲۲ بردار دیگر، مرجع مستقل و compatibility. |
| ۴ — Measurement/MSO | lane ناموجود، analog نامعتبر و چند burst بدون زمان معلوم؛ 15/0. | گام دمو در کارت اختیاری مشترک. | مرجع اندازه‌گیری و هم‌زمانی فیزیکی. |
| ۵ — Signal Lab | parser اتمی و پیام خطا؛ 10/10. | گام جدول در کارت اختیاری مشترک. | اجرای WPF واقعی و سازگاری سایر ورودی‌ها. |
| ۶ — native 2D | کپی viewport آنالوگ aligned و حفظ SciChart؛ pure 633/0 و fake 1108/0. | گام نمای بومی و drag/zoom در کارت اختیاری مشترک. | برابری نماهای دیگر، DPI، سرعت و Windows. |

برآورد مشترکِ بستهٔ نزدیک **۷ تا ۱۱ راند دیگر** است، نه جمع برآوردهای سطرها و نه وعدهٔ اتمام پروژه. یک کارت اختیاری مشترک در [`MANUAL_TESTS.md`](MANUAL_TESTS.md) است و تست معوق اجباری ایجاد نمی‌شود.

### تأیید مجموعهٔ آزمون نهایی

بر snapshot با manifest `385c0b6be67b3ce63d46c95f3f4cfbd1aac64617248bdf23aca2a0e59f9c42f8`، **۳۹ گام هدفمند** و static جامع **535/535** با خروج صفر پایان یافتند. firmware host و sanitizer هرکدام **288/288**، FFTA هر backend **27/27** و port stub هر دو **187/187** بودند؛ sanitizer skip نشد. START **43/0**، دیجیتال **20/0**، MSO **15/0**، native pure **633/0**، fake-WPF **1108/0** و guard **558/558** بودند. کنترل پذیرفته‌شدن SID/SUM **3/3**، pinهای محافظ **4/4** و جهش mirror STOP/Close **2/2**؛ mirror SUM **49/49**. Power + transport فقط بخش فیلترشده **282/0 با 189 مورد اجرا‌نشده** بود. لاگ‌های scratch و روش بازسازی در playbook ثبت‌اند.

manifest شامل ۲۴۸۱ مسیر nonignored، hash محتوا، نوع و mode است و پیش/پس از battery تغییر نکرد. پس از آن فقط متن اسناد و آزمون ساختاری جدول تقویت شدند؛ آزمون به‌روزشدهٔ جدول مجدداً **2/2** و بررسی‌های مرتبط با اسناد **34/34** اجرا شدند و محصول/firmware نسبت به snapshot تغییری نکرده است. نتیجه جای build/اجرای Windows، board یا flash را نمی‌گیرد.
