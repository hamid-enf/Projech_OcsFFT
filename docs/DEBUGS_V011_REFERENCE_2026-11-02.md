<div dir="rtl" align="right">

# مرجع وضعیت سه سشن Debugs v0.11

**ارجاع جاری R282.500:** ‏helperهای RLE در مرز offset شانزده‌بیتی، گذار دیرهنگام را بی‌صدا wrap نمی‌کنند؛ prefix با طول دقیق یا refusal صریح دارند. C معمولی/sanitized ‏۱۱/۰، host ‏۱۰/۰، جهش ‏۱۳/۱۳؛ مسیر command فعلی تا ۸۱۹۲ واژه است، نه اثبات خطای برد. شناسهٔ داخلی جدا و شمار ۱۶۲ ردیف همچنان **۲۰/۱۰۹/۳۳**. [شرح](THREE_SESSION_PROGRESS_R500_2026-11-03.md).

**ارجاع پیشین R282.499:** ‏MM-04 با برچسب ورودی‌مرجع ENOB و SL-10 با RMS خروجی آماری opt-in و سازگاری recipe قدیمی بسته شدند. پیشنهاد SPI از نرخ واژهٔ DMA و هشدار clock ناکافی اضافه شده‌اند ولی اتصال زندهٔ Output→LA، نرخ/phase و برد هنوز بازند. شمار **۲۰/۱۰۹/۳۳**. [شرح](THREE_SESSION_PROGRESS_R499_2026-11-03.md).

**ارجاع پیشین R282.498:** ‏صف push میزبان prefix موجود را هنگام overflow حفظ و پیش از خطا تخلیه می‌کند؛ suffix نامعلوم رد و رخدادها جدا شمرده می‌شوند. fake ‏**۷/۰** و جهش ‏**۵/۵**؛ نه zero-loss، gap دقیق یا آزمون برد. A-PC-05 و B04 باز؛ شمار **۱۸/۱۱۱/۳۳**. [شرح](THREE_SESSION_PROGRESS_R498_2026-11-03.md).

**ارجاع پیشین R282.497:** ‏B4 و B14 در دامنهٔ نرم‌افزاری گزارش بسته شدند: observer خراب پیام fault را پنهان نمی‌کند؛ پمپ با backoff و شمارنده کار می‌کند؛ تنظیمات و ضریب فیلتر در هر chunk یکپارچه‌اند. UDP ساختگی/loopback **۲۶/۰** و front-end هم‌زمان **۸/۰**؛ نه اثبات zero-loss، STOP، Windows/برد یا علت کرش. شمار **۱۸/۱۱۱/۳۳**. [شرح](THREE_SESSION_PROGRESS_R497_2026-11-03.md).

**ارجاع پیشین R282.496:** ‏MS-09 و MM-10 در دامنهٔ نرم‌افزاری گزارش بسته شدند: تنظیم تازه آمار را با همان پنجره یک‌بار از N=1 آغاز می‌کند؛ redraw بدون تغییر اضافه نمی‌کند و Reset صفر می‌ماند. وابستگی MSO فقط به stage پایین‌تر است و self/forward و حلقه با پیام روشن رد می‌شوند. متدهای واقعی با UI/hub/metrics ساختگی **۳۴/۰** و chart ساختگی **۳۱/۰**؛ جهش نام‌دار **۸/۸**. Windows و آزمون واقعی بازند. شمار ردیف‌های هم‌پوشان **۱۶/۱۱۳/۳۳**. [شرح](THREE_SESSION_PROGRESS_R496_2026-11-03.md).

**ارجاع پیشین R282.495:** صف RLE در مدل پورت بعد از overrun دیگر کل prefix ذخیره‌شده را دور نمی‌ریزد؛ gap بین prefix و suffix حفظ می‌شود و full queue نمونهٔ جدید را با شمار گزارش‌شده رد می‌کند. probe پورت **۲۰/۰** و wire مصنوعی **۶/۰** در هر دو build، و mutant **۷/۷**؛ زمان×نرخ همچنان تخمینی و صفر loss، شمار دقیق دورهای DMA و برد تأیید نشده‌اند. A-FW-03/A-FW-04/B03 باز، و شمار **۱۴/۱۱۵/۳۳** تغییری نکرده است. کرش با خواست کاربر فعلاً معوق است. [شرح](THREE_SESSION_PROGRESS_R495_2026-11-03.md).

**ارجاع پیشین R282.494:** [گزارش شش راند](INTEGRITY_PROGRESS_R489_R494_2026-11-03.md) سنجش ناقص، UDP/STOP، Signal Lab، Manchester و Native را با شاهد و حدود آنها تفکیک می‌کند. شمار **۱۴ انجام‌شده، ۱۱۵ باز، ۳۳ در صف** در ۱۶۲ ردیف هم‌پوشان است؛ B4، SL-17، R-08 و F10 همچنان بازند. loopback/fake برای pin و STOP در خطا **25/0** است، نه پذیرش Windows/برد یا اثبات علت کرش.

**ارجاع پیشین R282.493:** snap کرسر دیجیتال Native فقط لبهٔ واقعی داخل viewport فعلی، شامل دو مرز آن، را می‌پذیرد؛ لبهٔ بیرون حتی نزدیک کرسر دیگر نمای دروغین نمی‌سازد. oracle پنجرهٔ تصادفی و fake-WPF/جهش در [روش](../tools/NativeChartProbe/README.md) ثبت شده‌اند؛ تست واقعی WPF، برد و مقایسه با SciChart نیستند. F10 باز و SciChart محفوظ؛ شمار ۱۴/۱۱۵/۳۳ بدون تغییر.

**ارجاع پیشین R282.492:** decoder منچستر فقط بایت کامل پیش از نخستین seam را نشان می‌دهد؛ از اتصال میان فاصله یا حدس phase/byte پس از آن خودداری می‌کند و هشدار می‌دهد که مدت فاصله معلوم نیست. fixture مصنوعی ‏**10/0** و بردارهای قبلی ‏**12/0**؛ تطابق مستقل استاندارد، CAN-FD و رفتار برد هنوز بازند. شمار ۱۴/۱۱۵/۳۳ تغییر نکرد.

**ارجاع پیشین R282.491:** برای Signal Lab در مرز بیشینهٔ lag، همسایهٔ بعدی autocorrelation واقعاً محاسبه می‌شود و دیگر صفر مقداردهی‌نشده وارد interpolation نمی‌شود؛ دامنهٔ جست‌وجو تغییر نکرد. oracle ‏8/0 و regression ‏24/0 مصنوعی‌اند؛ اصلاح مرز، دقت فیزیکی، ضد alias یا معیار خطای عمومی را ثابت نمی‌کند و SL-17 باز است. شمار ۱۴/۱۱۵/۳۳ تغییر نکرد.

**ارجاع پیشین R282.490:** گیرندهٔ UDP برای هر callback به‌صورت مستقل خطا را ثبت می‌کند، خطای parser/پمپ axis را نامعلوم و run همان برد را با identity/generation متوقف می‌کند؛ retry پمپ به ۱۰۰ خطای پیاپی و backoff محدود است. شمارها مادام‌عمر منبع‌اند، نه تعداد نمونهٔ گم‌شده؛ تحویل STOP و علت کرش هنوز ثابت یا حل نشده است. [پروب](../tools/UdpFaultProbe/README.md) و fake-dispatcher واقعی WPF/برد نیستند. ردیف‌های ناقص همچنان بازند؛ شمار ۱۴/۱۱۵/۳۳ تغییر نکرد.

**ارجاع پیشین R282.489:** قرارداد اندازه‌گیری روی NaN و بی‌نهایت صریح شد: ممان‌های نمونهٔ محدود «ناقص» برچسب دارند، عبور/چرخه، fit، مقایسهٔ دوکاناله و spectrumِ gate ناقص ساخته نمی‌شوند و gate ناقص وارد آمار پنجرهٔ کامل نمی‌شود؛ [پروب بازتولید](../tools/PulseNonFiniteProbe/README.md) مصنوعی است، نه Windows یا برد. فقط ردیف MM-13 با این دامنه بسته شد: اکنون ۱۴ انجام‌شده، ۱۱۵ باز و ۳۳ در صف؛ سایر ردیف‌ها و پذیرش دستگاه بازند.

**ارجاع پیشین R282.488:** [گزارش پیوستگی و Native](ADC_TIMELINE_NATIVE_R488_2026-11-02.md) اصلاح SKIP و میانگین کسری SUM، اشباع dseq، هشدار اندیس تخمینی، مقیاس ADC8 و A/B بومی را با **95/0** synthetic و **24/24** جهش توضیح می‌دهد. diagnostic دو محدودیت باز را عمداً نشان می‌دهد؛ STOP، مقیاس aggregate، کرش، Windows و برد بسته نشده‌اند. شمار ردیف‌ها همچنان ۱۳ انجام‌شده، ۱۱۶ باز و ۳۳ در صف است.

**ارجاع پیشین R282.487:** [شواهد کرش و STOP](CRASH_STOP_EVIDENCE_2026-11-02.md) رخداد `0.1.486.0` با offset `0xa3e9c` و `error.txt` تازهٔ R282.486 را تطبیق می‌دهد؛ زمان آنها با فرض UTC+03:30 هم‌خوان است، اما فایل PID/تاریخ/timezone ندارد و ارتباط و علت fatal قطعی نیستند. یک اجرای ۱۰بیت RAW، ‏`wire=LEGACY` دارد، نه حکم دربارهٔ همهٔ تست‌های قبلی. dumpهای اکتبر تاریخی‌اند. در STOP علاوه بر late packet و firmware، بازشدن مالکیت tap پیش از فرمان نیز در مدل تأیید شد؛ هشدار Scope درمان یا مدرک بی‌اتلاف نیست. لاجیک Native فقط markerهای داخلی یکتا را می‌شمارد؛ pure **662/0** و fake-WPF **1147/0** است نه Windows. `ADC-COUNT-U32` در مدل اصلاح شده ولی پذیرش برد باز است. وضعیت هر ردیف و مجموع ۱۳ انجام‌شده، ۱۱۶ باز و ۳۳ در صف تغییر نکرده‌اند.

**ارجاع پیشین R282.486:** ادامهٔ اصلاح عریض ADC، evidence واقعی عرض بسته و محدودیت‌های برد/low32 در [گزارش ADC](ADC_START_PACKING_2026-11-02.md) ثبت است. پایان نمونه‌های firmware پس از آخرین poll و بسته‌های دیررس میزبان پس از پاسخ STOP دو محدودیت باز جداگانه‌اند؛ محافظ finals کهنه و STOP هم‌زمان به‌تنهایی آنها را حل نمی‌کند. سه گزارش و وضعیت‌های ردیف‌به‌ردیف زیر همچنان جداگانه و بازبینی‌پذیرند؛ اصلاح host/fake به‌تنهایی پذیرش برد یا بسته‌شدن خودکار ردیف‌های دیگر نیست. گزارش قبلی کاربر Scope ۱۰/۱۲/۱۴ با و بدون تیک و Capture/Native snapshot لاجیک را موفق می‌داند، اما در خود آن گزارش نسخه/firmware و width واقعی معلوم نبودند؛ شاهد جداگانهٔ یک اجرای LEGACY در ارجاع جاری بالاست. مشکل LA بالای ۱ MS/s علت اثبات‌شده ندارد. SPI معمولی و پرسرعت فعال‌اند، فقط 3D رباتیک معوق است.

**تاریخ:** ۲۰۲۶-۱۱-۰۲. **مبنای ممیزی اولیهٔ محصول:** commit <code dir="ltr">1a917e5</code>؛ دو commit بعدی <code dir="ltr">3a00a03</code> و <code dir="ltr">6467b05</code> بسته و self-test کاربر را اضافه کرده‌اند. این سند جای متن‌های تاریخی با عنوان «وضعیت جاری» را می‌گیرد، نه جای خود کد یا گزارش آزمایش. سه سشن مستقل‌اند و هیچ‌یک از دیگری کم‌اهمیت‌تر نیست.

**ادامهٔ عملی:** اصلاح‌های شاخص/Logic/SPI، RAW و چارت بومی، نتیجهٔ آزمون‌ها و snapshot دقیق در [گزارش ادامه](INTEGRITY_CONTINUATION_2026-11-02.md) آمده‌اند. باتری مصنوعی **101/101 مرحله با خروج صفر** و static مستقل **538/538** روی snapshot ثابت `7a068ce` پاس شدند. آنها Windows/WPF یا برد نیستند.

## روش خواندن وضعیت‌ها

| وضعیت | معنی دقیق |
|---|---|
| **انجام‌شده** | بخش مشخص‌شده در همان سطر در محصول یا ابزار بررسی انجام و با شاهد ذکرشده بررسی شده است؛ به‌تنهایی به معنی پذیرش کامل قابلیت، Windows یا برد نیست. |
| **باز** | نقص بازتولید شده، یا پیاده‌سازی جزئی است، یا شرط مهمی از درخواست هنوز باقی است. ادعای گزارش قدیمی بدون بازتولید امروزی قطعی شمرده نمی‌شود. |
| **در صف** | قابلیت، بهینه‌سازی یا تحقیق هنوز به سطح اجرای خواسته‌شده نرسیده است؛ در صف بودن به معنی لغو آن نیست. |

نوع ستون دوم فرق **خرابی، قابلیت، بهینه‌سازی، بررسی و آزمون** را مشخص می‌کند. برای هر بسته علاوه بر سطرهای انجام‌شده، پذیرش سیستم و سخت‌افزار جداگانه باز است. شناسه‌های مشابه در سشن‌های متفاوت یکی نیستند: <code dir="ltr">B1</code> آنالوگ با <code dir="ltr">B01</code> و <code dir="ltr">B-1</code> دیجیتال فرق دارد؛ حتی <code dir="ltr">B10</code> تا <code dir="ltr">B14</code> آنالوگ و backlog دیجیتال هم با وجود املای یکسان، دو سطر مستقل‌اند.

| سشن | انجام‌شده | باز | در صف | جمع ردیف‌ها |
|---|---:|---:|---:|---:|
| ۱: Scope | ۴ | ۱۷ | ۶ | ۲۷ |
| ۲: Mixed / Measurement / Signal Lab | ۱۵ | ۴۲ | ۳ | ۶۰ |
| ۳: LA / Digital Output / offload | ۱ | ۵۰ | ۲۴ | ۷۵ |
| جمع | ۲۰ | ۱۰۹ | ۳۳ | ۱۶۲ |

اینها **تعداد ردیف‌های ردیابی** هستند، نه ۱۶۲ کار مستقل: بعضی نیازمندی‌ها، باگ‌ها و ردیف‌های backlog عمداً به یک مسیر مشترک اشاره می‌کنند؛ شناسه‌ها برای جلوگیری از گم‌شدن درخواست‌ها جدا مانده‌اند.

## اسناد ورودی و حدود شواهد

- [بستهٔ اصلی Debugs_v0.11.zip](../Debugs_v0.11.zip) شامل master آنالوگ و دیجیتال و سه ZIP مستقل است؛ هر دو master بیرونی با نسخهٔ داخل سشن مربوطه **byte-identical** هستند. هش SHA-256 فایل بیرونی: <code dir="ltr">270a8bc307bb9b6b3579fc3c8814c5f507bcb03410757deb4f1806b495306cd3</code>.
- هر سه ZIP از نظر CRC و مسیر بررسی شدند: **۳۸ فایل آنالوگ، ۶ فایل Mixed، ۳۵ فایل دیجیتال**؛ [فهرست ۷۹ فایل و هش](../tools/DebugsV011Audit/manifest.json) و [بازرس قابل تکرار](../tools/DebugsV011Audit/verify.py) در مخزن هستند. master آنالوگ <code dir="ltr">session_1_analog/OcsFFT_MASTER_WORK_ORDER.md</code> و master دیجیتال <code dir="ltr">session_3_logic/AGENT_WORK_ORDER.md</code>، علاوه بر نسخه‌های داخلی، خوانده شده‌اند.
- مقایسهٔ byte-level با v0.1: در آنالوگ از ۳۷ فایل قدیمی **۳۵ یکسان**، دو index/README فقط دارای ارجاع master و یک master تازه؛ در Mixed هر **۶ فایل یکسان**؛ در دیجیتال از ۳۴ فایل قدیمی **۳۳ یکسان**، خلاصه فقط دارای پیوند master و یک master تازه است. این همسانی دلیل بی‌نیازی از تطبیق دوبارهٔ محصول نیست.
- خود بستهٔ آنالوگ، wiring کامل LEI و نتایج board را تحویل نداده است؛ بستهٔ دیجیتال twin و wire را نمونهٔ میزبان می‌داند؛ گزارش Mixed نیز صریحاً بخش‌هایی از UI/grade را نخوانده است. ادعای نویسندهٔ بسته با نتیجهٔ بازاجرای ما و محصول جاری مخلوط نشود.
- [selftest.txt](../selftest.txt) گزارش کاربر با سربرگ **R282.484، 5127 passed / 0 failed** و دقیقاً ۵۱۲۷ خط <code dir="ltr">[PASS]</code> است. با این حال دو خط <code dir="ltr">[PASS]</code> در واقع **skip** هستند: پل native مربوط به FFTA به‌علت <code dir="ltr">DllNotFoundException</code> و Script Lab در build شرطی <code dir="ltr">net10.0</code>. این گزارش اثبات اجرای آن دو مورد، commit دقیق، build کل WPF یا آزمون برد نیست؛ **جایگزین آخرین گزارش قدیمی 5115/0 است**، نه اثبات آزمون‌های مغفول.
- کاربر روی Windows خطای تفاوت self-test از audit گزارش کرد. تبدیل LF به CRLF همان خطا را در شبیه‌سازی بازتولید کرد، اما علت فایل محلی او بدون دیدن آن قطعی نیست. audit اکنون فقط CRLF و BOM را همسان می‌کند و تفاوت واقعی محتوا را با هش جداگانه رد می‌کند؛ این خطا خودبه‌خود failure محصول نیست.
- در این بررسی Core، Transport، Licensing و Core.Tests با referenceهای net472 کامپایل شدند؛ این **build کامل Windows/WPF نیست**. تست‌های زیر host/synthetic/fake هستند. آخرین باتری تاریخی R484: **85/85** در snapshot v4، ولی static همان snapshot **535/538 و خروج ۱**؛ static در snapshot v6 جداگانه **538/538** شد. محصول و firmware دو snapshot برابر بودند، نه کل snapshotها؛ [جزئیات](SCOPE_MSO_SPI_INTEGRITY_R484_2026-11-02.md).
- بر اساس خواستهٔ مالک، **SPI معمولی و پرسرعت، چارت بومی آزمایشی و 3D غیررباتیک فعال‌اند**؛ فقط چارت 3D رباتیک فعلاً معوق است. SciChart و مسیر rollback محفوظ‌اند. برد LA فعلی فقط **Port H** متصل دارد؛ Port D و خطوط بی‌اتصال خاموش بمانند و پشتیبانی نرم‌افزاری ۱۶ خط حذف نشود. کیفیت و پیوستگی acquisition و اندازه‌گیری بر سرعت نمایش مقدم است.

### نقشهٔ منابع هر سشن

مسیرهای داخل ستون «بسته» درون [ZIP اصلی](../Debugs_v0.11.zip) و ZIP داخلی همان سشن هستند؛ لینک‌های ستون سوم مستقیم به کد همین مخزن می‌روند.

| سشن | گزارش‌ها و اقلام اصلی داخل بسته | نمونهٔ مسیر محصول برای بررسی |
|---|---|---|
| Scope | <code dir="ltr">session_1_analog/OcsFFT_Debug_Package.zip</code>، پوشهٔ <code dir="ltr">01_Reports/</code> شامل پنج گزارش Round5، Search/Integrity، LEI، ارزیابی renderer و Run/Stop؛ پوشه‌های LEI، START، flight recorder و drain. | [Scope window](../OcsFFT_Solution/src/OcsFFT.App/Views/OscilloscopeWindow.xaml.cs)، [EnfDevice](../OcsFFT_Solution/src/OcsFFT.Transport/EnfDevice.cs)، [firmware port](../firmware/enf/enf_stm32_port.c). |
| Mixed / Measurement / Signal Lab | <code dir="ltr">session_2/ocsfft_review.zip</code>، دو گزارش <code dir="ltr">report1_mixed_signal_measurement_suite.md</code> و <code dir="ltr">report2_supplement_and_signal_lab.md</code> و سه برنامهٔ verification. | [MsoSignalPeeler](../OcsFFT_Solution/src/OcsFFT.Core/Signals/MsoSignalPeeler.cs)، [Measurement window](../OcsFFT_Solution/src/OcsFFT.App/Views/MeasurementSuiteWindow.xaml.cs)، [SignalRecipe](../OcsFFT_Solution/src/OcsFFT.Core/Signals/SignalRecipe.cs). |
| LA / Digital Output | <code dir="ltr">session_3_logic/OcsFFT_Debug_Package.zip</code>، گزارش اولیه و Round2 تا Round7، <code dir="ltr">backlog.csv</code>، <code dir="ltr">golden/</code> و <code dir="ltr">twin/</code>. | [Logic transport](../OcsFFT_Solution/src/OcsFFT.Transport/EnfDevice.Logic.cs)، [SPI decoder](../OcsFFT_Solution/src/OcsFFT.Core/Signals/Decoders/SpiDecoder.cs)، [Logic window](../OcsFFT_Solution/src/OcsFFT.App/Views/LogicAnalyzerWindow.xaml.cs)، [SPI host prototype](../tools/SpiOffloadPrototype/README.md). |

## یافتهٔ جدید مهم: مقیاس ADC در حالت ۸ بیت

**RAW در میزبان اصلاح شده؛ پنج حالت تجمیعی باز و اولویت‌دارند.** parser همچنان کد signed هشت‌بیتی <code dir="ltr">-128…127</code> را به‌عنوان دادهٔ wire نگه می‌دارد. در <code dir="ltr">EnfDevice</code> فقط وقتی format خود فریم صریحاً <code dir="ltr">I8</code> است، کد پیش از ولتاژ و کالیبراسیون روی شبکهٔ ۱۶بیتی بازمی‌گردد. format هنگام ساخت همان فریم زیر قفل snapshot می‌شود؛ format بعدی نباید فریم قبلی را تغییر دهد. این تغییر firmware نیست و دربارهٔ formatهای تجمیعی مشترک حدس نمی‌زند.

[آزمون تشخیصی](../tools/DebugsV011Audit/Adc8BitDiagnostic.cs) در مبنای پیشین، برای RAW تعداد **255/256** اختلاف داشت؛ برای نمونه <code dir="ltr">-128</code> به‌جای صفر حدود <code dir="ltr">1.643580 V</code> می‌شد. با DLL جدید، کنترل ۱۶بیتی هر شش حالت و RAW هشت‌بیتی **0/256 mismatch** دارند، اما **MINMAX، AVG، SKIP، RMS و SUM** همچنان mismatch و خروج تشخیص **1** دارند. [آزمون RAW مستقل](../tools/Adc8RawProbe/README.md) از **7/3 به 11/0** رسید: هر ۲۵۶ کد، دو کانال، profile، Vref/calibration، تعویض format و کنترل‌های ۱۰/۱۲/۱۴/۱۶ بیت؛ یک interleaving عمداً خارج از قرارداد تک‌ریسمانی source نیز snapshot فریم را می‌سنجد. اینها FakeEnfBoard و فریم مصنوعی‌اند، نه firmware اجراشده یا ولتاژ فیزیکی. format تجمیعی برای ۸ و ۱۶ بیت مشترک است و قرارداد مقیاس را اعلام نمی‌کند؛ حدس نسخه/firmware مجاز نیست. میانگین کسری SUM در R282.488 اصلاح شده، ولی مقیاس ADC8 و تفسیر فیزیکی هنوز تأیید نشده‌اند؛ RMS و مقدار ۱۲۸ نیز نیاز به بررسی جداگانه دارند. [روش بازتولید](#reproduce).

### پیگیری رد واقعی START در ۸ بیت

کاربر سپس اعلام کرد «مشکل ۸ بیت هم برطرف شد» و <code dir="ltr">Core self-test — Passed: 5127 Failed: 0</code> را گزارش داد. این تأیید خود کاربر ثبت است؛ نسخه، skipها، revision، firmware نصب‌شده و روش رفع مشخص نیستند. علت قطعی، صحت ولتاژ فیزیکی و پنج حالت تجمیعی از این گزارش نتیجه نمی‌شوند. این گزارش با فایل قدیمی دارای دو skip جداست.

گزارش کاربر <code dir="ltr">0x03</code> را نشان می‌دهد، نه مرحلهٔ داخلی خطا را. در HAL موجود در پروژهٔ Cube نسخهٔ ۰٫۲۱، مقدار API هشت‌بیت <code dir="ltr">100b</code> است اما HAL روی H743 بالاتر از Rev.Y مقدار فیزیکی <code dir="ltr">111b</code> می‌نویسد؛ مقایسهٔ قبلی می‌توانست همان شروع درست را رد کند. مدل کنترل‌شدهٔ کد قدیمی **198/199** و کد اصلاح‌شده **199/199**، با کنترل جهش **4/4**، شد. revision برد کاربر، firmware نصب‌شده و علت واقعی خطای او هنوز معلوم نیستند؛ این یک علت شرطی بازتولیدشده است، نه حکم دربارهٔ برد او.

نسخهٔ تازه ضمن حفظ <code dir="ltr">0x03</code> و پاسخ قدیمی درگاه‌های فاقد قابلیت، در شکست <code dir="ltr">engine_start</code> بدنهٔ تشخیصی نسخه‌دار اختیاری شامل مرحله، شمارهٔ ADC، وضعیت برگشتی HAL و revision می‌فرستد؛ در mismatch بازخوانی، فیلدهای واقعی و مورد انتظار RES هم می‌آیند. نرم‌افزار، echo پیکربندی و firmware گزارش‌شده را نشان می‌دهد و برای firmware قدیمی یا بدنهٔ نامعتبر صریحاً مرحله را «نامشخص» می‌گذارد. این تشخیص برای هر مسیر <code dir="ltr">0x03</code> تضمین‌شده نیست و `HAL status` به‌تنهایی کد خطای تفصیلی داخلی HAL یا اثبات سلامت آنالوگ نیست. host C **292/292** و stub **213/213** در اجرای عادی و sanitizer، آزمون START ساختگی **53/0** و جهش تشخیص **8/8** بوده‌اند؛ build/flash واقعی Cube برای نسخهٔ جدید مشخص نیست و تأیید عملی هشت‌بیتِ کاربر در بالا ثبت است.

کاربر همچنین build موفق Windows با ۱۲ هشدار <code dir="ltr">CS0649</code> گزارش کرد: شش فیلد fake-board در هر یک از دو target تکرار شده بودند. مقداردهی صریح همان defaultها اضافه شده؛ compile مرجع Linux، بررسی <code dir="ltr">/warnaserror:0649</code> و رکورد ساختگی **23/23** با جهش **7/7** گذشتند. build مجدد Windows و target <code dir="ltr">net10</code> بعد از اصلاح هنوز اجرا نشده‌اند؛ لاگ تازه startup ‏R282.486 و خلاصهٔ **5127/0** را در یک جریان دارد، ولی skipها و ارتباط قطعی با Event معلوم نیستند و سلامت برد از self-test نتیجه نمی‌شود.

## مورد تکمیلی که از فهرست اولیه جا مانده بود: بسته‌بندی ADC

**وضعیت: باز — پیاده‌سازی اختیاری در سورس انجام شده، پذیرش Windows/ARM/برد و کارایی باقی است.** پیشنهاد در گزارش سشن ۳، فایل <code dir="ltr">LA_Round3_HW_Decode_ADC_Guide_fa.md</code> بخش **E.۴** آمده؛ در master نهایی دیجیتال، ADC عمداً خارج از دامنهٔ دستور دیجیتال گذاشته شده بود. با درخواست صریح بعدی کاربر، این موضوع اکنون فعال است. شناسهٔ داخلی <code dir="ltr">ADC-PACK-E4</code> جدا از **۱۶۲ ردیف تاریخی** حساب می‌شود.

- حالت پیش‌فرض legacy است: RAW8 با <code dir="ltr">I8</code> و RAW10/12/14/16 با <code dir="ltr">I16</code>. مسیر جدید RAW10/12/14 در firmware/PC، با capability و START نسخه‌دار، فقط با گزینهٔ آزمایشی Scope برای همان نشست فعال می‌شود؛ RAW8/16 و aggregate تغییر نکرده‌اند. وضعیت فعال فقط پس از ACK معتبر نمایش داده می‌شود.
- گروه کامل <code dir="ltr">P10: 4→5</code>، <code dir="ltr">P12: 2→3</code> و <code dir="ltr">P14: 4→7</code> به‌ترتیب **۳۷٫۵٪، ۲۵٪ و ۱۲٫۵٪** صرفه‌جویی حسابی payload نسبت به I16 دارند. header، tail و escape لحاظ نشده؛ این اعداد نتیجهٔ سرعت یا zero-loss نیستند.
- فیلد format فقط سه بیت دارد؛ کدهای پیشنهادی گزارش برای ۸ و ۹ مستقیم در آن جا نمی‌شوند. wire از format `7`، count واقعی، نسخه و width و escape lossless شانزده‌بیت استفاده می‌کند؛ ورودی malformed اتمیک رد می‌شود. قابلیت غایب به legacy می‌ماند؛ فقط رد صریح طول/عدم‌پشتیبانی مجوز retry می‌دهد، نه timeout یا خطای ADC. scratch firmware ثابت **۱۴۷۲ بایت RAM اضافی** دارد.
- sender واقعی C و parser/`EnfDevice` محصول با engine/command ساختگی، دو/سه کانال، tail، backpressure، replay و سازگاری به‌صورت synthetic آزموده شده‌اند. [قرارداد و دستورهای بازسازی](ADC_START_PACKING_2026-11-02.md) و [آزمون handshake](../tools/AdcHandshakeProbe/README.md). build ARM/Cube، نقشهٔ RAM، CPU/throughput، Windows و برد واقعی باقی‌اند؛ MINMAX بسته و پنج aggregate کار باز جدا هستند.

**کنترل مستقل از ۱۶۲ ردیف — `LA-RLE-OFFSET-U16`:** گذار پس از ۶۵۵۳۵ در helperهای C و C# دیگر به offset دیگری cast نمی‌شود؛ prefix با طول پوشش یا refusal صریح است. نقص helper با دادهٔ مصنوعی بازتولید شد، ولی scan فرمان فعلی ۸۱۹۲ واژه و وقوع واقعی برد اثبات نشده است؛ [پروب و محدودیت‌ها](../tools/LogicLongRunCompactProbe/README.md). STOP و wrap `first` و loss واقعی جداگانه بازند.

**خطر باز مستقل از ۱۶۲ ردیف — `ADC-COUNT-U32`:** در baseline مصنوعی قبلی، شمارندهٔ ۳۲بیتی هنگام wrap در legacy و packed پیوستگی را حفظ نکرد و loss هم ثبت نکرد. cursor/engine عریض و آزمون synthetic اصلاح شده‌اند، اما low32 روی wire، دورهای DMA، STOP، اجرای طولانی و پذیرش برد هنوز بازند؛ [شواهد و محدودیت](ADC_START_PACKING_2026-11-02.md). این شناسهٔ پیگیری داخلی است، نه شماره‌ای از گزارش اصلی.

## سشن ۱: Scope — قابلیت‌ها و ایده‌ها

| شناسه | نوع | وضعیت | آنچه واقعاً انجام شده / گام باقی‌مانده |
|---|---|---|---|
| <code dir="ltr">F1</code> | بهینه‌سازی | **باز** | کلاس LEI بسته جداگانه **25/0** شد؛ اتصال W1–W9 به محصول، shadow comparison، pacing و سنجش عملکرد واقعی انجام نشده‌اند. |
| <code dir="ltr">F2</code> | قابلیت | **در صف** | دکمهٔ موجود Rescue است؛ Full Auto-set مستقل با time/div، نرخ، V/div، موقعیت و trigger لازم است. |
| <code dir="ltr">F3</code> | قابلیت | **در صف** | انتخاب هوشمند نرخ با فرکانس مرجع و سقف لینک/برد؛ وابسته به قرارداد F4. |
| <code dir="ltr">F4</code> | قابلیت | **باز** | نرخ finite فریم و شمارندهٔ تغییر وجود دارد؛ epoch نرخ برای همهٔ مصرف‌کننده‌ها و تغییر بی‌وقفه با مرز صادقانه کامل نیست. |
| <code dir="ltr">F5</code> | قابلیت | **در صف** | Hold فقط نمایش را ثابت کند و acquisition ادامه داشته باشد؛ snapshot و cursor/measurement ثابت باید جدا طراحی شوند. |
| <code dir="ltr">F6</code> | قابلیت | **باز** | تغذیهٔ Setup/Hold و چند polarity اصلاح مصنوعی شده؛ hysteresis، وضعیت انتظار، AUTO و تمام خانواده‌ها/Windows باقی‌اند. |
| <code dir="ltr">F7</code> | قابلیت | **باز** | نگه‌داری ۸۰۰ میلی‌ثانیه‌ای بعد از drag موجود است؛ لنگر صفحه و clock واحد برای rolling، zoom و data تازه پذیرش نشده‌اند. |
| <code dir="ltr">F8</code> | آزمون | **در صف** | flight recorder و stress در بسته‌اند، نه یکپارچهٔ محصول؛ علت crash اثبات نشده و اجرای بلندمدت واقعی لازم است. |
| <code dir="ltr">F9</code> | آزمون | **باز** | START، gap، overflow و recorder فیکسچر دارند؛ zero-loss سرتاسری، فشار پایدار، ذخیره و قطع/وصل روی برد اثبات نشده‌اند. |
| <code dir="ltr">F10</code> | قابلیت | **باز** | موتور Native آزمایشی موازی است؛ drag/editor مختصات release را لحاظ می‌کنند، callback قدیمی gesture تازه را تغییر نمی‌دهد و snap دیجیتال فقط به لبهٔ داخل viewport می‌چسبد. oracle پنجره **۲۰٬۰۰۰ مورد**، fake-WPF **1153/0** و جهش viewport **3/3** مصنوعی‌اند؛ Windows/continuity تضمین نشده است. SciChart و rollback محفوظ؛ benchmark و قابلیت‌های عملی پیش از تصمیم جایگزینی لازم‌اند. |
| <code dir="ltr">F11</code> | بررسی | **باز** | inverse/identity/CAS مصنوعی تقویت شده؛ freshness، race بعد از بررسی، AC/GND/BW و calibration/clock فیزیکی بازند. |

### Scope — باگ‌ها و موارد بررسی

| شناسه | نوع | وضعیت | آنچه واقعاً انجام شده / گام باقی‌مانده |
|---|---|---|---|
| <code dir="ltr">B1</code> | خرابی | **انجام‌شده** | صف محدود و replay پس از ACK با تست START/Scope مصنوعی **43/0** پیاده شده؛ overflow صریح است و تضمین zero-loss یا پذیرش برد نیست. |
| <code dir="ltr">B2</code> | خرابی | **باز** | محاسبهٔ lap و شمارندهٔ برخی مسیرهای firmware وجود دارد؛ چند lap، زمان‌بندی ISR و عدم splice فیزیکی نیازمند بررسی بردند. |
| <code dir="ltr">B3</code> | سخت‌سازی | **باز** | فرمول aggregate و سربار واقعی لینک/تعداد کانال باید در guard و بنچ تأیید شوند؛ عدد تخمینی بسته ظرفیت اندازه‌گیری‌شده نیست. |
| <code dir="ltr">B4</code> | خرابی | **انجام‌شده** | محدودهٔ اصل گزارش: callbackها و observerهای خطا مستقل و شمارش‌شده، پمپ دارای backoff و توقف محدود؛ loopback/fake ‏**۲۶/۰ + ۷/۰** و جهش. شمار خطا، loss نمونه نیست؛ STOP، gap و پذیرش Windows/برد جداگانه بازند. |
| <code dir="ltr">B5</code> | بهینه‌سازی | **باز** | bulk copy recorder در محصول و آزمون مصنوعی وجود دارد؛ مدل بسته **۳۰۰ ضبط و ۹٬۹۳۴٬۷۹۹ نمونه byte-identical** شد. disk I/O همگام، صف bounded و drain در فشار بازند. |
| <code dir="ltr">B6</code> | سخت‌سازی | **در صف** | <code dir="ltr">PlatformTarget</code> در پروژه App صریح نیست؛ bitness واقعی build/installer و dependencyها باید بررسی شود، نه صرفاً حدس زده شود. |
| <code dir="ltr">B7</code> | خرابی | **انجام‌شده** | اتصال data-channel و تبدیل frontend مستقل Setup/Hold و مسیر segmented با تست مصنوعی اصلاح شدند؛ رفتار فیزیکی و Windows جداگانه باز است. |
| <code dir="ltr">B8</code> | خرابی | **باز** | چند polarity و Nth/Both تست مصنوعی دارند؛ wiring hysteresis و پوشش کامل خانواده‌ها/برد هنوز باز است. |
| <code dir="ltr">B9</code> | سخت‌سازی | **باز** | استثناهای UI، teardown معطل و fault در drain باید با fault injection و حساب نمونه بررسی شوند. |
| <code dir="ltr">B10</code> | خرابی | **باز** | tail پردازش FFT، lifecycle و تخصیص‌ها به ممیزی جدا نیاز دارند؛ FFTA skipped تازه پاس محسوب نمی‌شود. |
| <code dir="ltr">B11</code> | خرابی | **باز** | inverse و guardها اصلاح جزئی دارند؛ دوباره‌اعمال trim، دامنهٔ AC، freshness و صحت فیزیکی روشن نشده‌اند. |
| <code dir="ltr">B12</code> | خرابی | **باز** | search owner/marks و invert در بخش‌هایی اصلاح شده؛ domain کامل، پاک‌کردن هدفمند، worker و hysteresis باقی‌اند. |
| <code dir="ltr">B13</code> | بهینه‌سازی | **باز** | timestamp برد مستقل فرض نمی‌شود؛ بودجهٔ RX، عمق ring، overload و نگهداری نمونه باید اندازه‌گیری شوند. |
| <code dir="ltr">B14</code> | سخت‌سازی | **انجام‌شده** | snapshot یکپارچهٔ همهٔ تنظیمات و دو ضریب فیلتر برای هر chunk با نویسندهٔ هم‌زمان **۸/۰** و جهش؛ provenance هنگام تداخل محافظه‌کارانه رد می‌شود. فیلتر تک‌مصرف‌کننده و آزمون Windows/برد جداست. |
| <code dir="ltr">X1</code> | بررسی | **باز** | رویداد تازه `0.1.486.0` با خطای `c0000005` در CoreCLR ثبت شد؛ علت و ارتباط با FFT/Stop/Start یا SciChart اثبات نشده و dump مرتبط به دست ما نرسیده است. راهنمای WER و شناسهٔ build گزارش آینده اصلاح شده‌اند؛ [شواهد](CRASH_STOP_EVIDENCE_2026-11-02.md). |
| <code dir="ltr">R1</code> | بررسی | **در صف** | بخش‌های خوانده‌نشدهٔ گزارش شامل بعضی transferها، math/XY، reboot و پهنای SDRAM در نوبت بررسی مستقل‌اند. |

overflow مصنوعی شاخص در مرز <code dir="ltr">DeviceStreamSource</code> تا حد مشخصی سخت شده است: بازهٔ منفی یا پایان انحصاریِ خارج از <code dir="ltr">Int64</code> پیش از دست‌زدن به داده و نرخ رد و تعداد channel-frame/sample آن ثبت می‌شود؛ جمع gap در سرریز با برچسب «حداقل» اشباع می‌شود و مختصات داخلی ring بدون تغییر نمونه یا مرز gap بازپایه می‌شوند. Scope هنگام run هشدار و هنگام Stop شمارندهٔ رد/عدم‌قطعیت را نشان می‌دهد و auto-trim در این حالت رد می‌شود؛ شمارش رد ممکن است با gap هم‌پوشانی داشته باشد. آزمون مرزی synthetic **13/0** و mutation **6/6** است؛ ورودی نزدیک <code dir="ltr">long.MaxValue</code> ساختگی است، نه رخداد اثبات‌شده روی برد. producerهای بالادست، همهٔ شمارنده‌های دیگر و پذیرش فیزیکی هنوز بررسی کامل نشده‌اند؛ این تغییر اثبات بی‌وقفگی capture نیست.

## سشن ۲: Mixed Signal

| شناسه | نوع | وضعیت | آنچه واقعاً انجام شده / گام باقی‌مانده |
|---|---|---|---|
| <code dir="ltr">MS-01</code> | بهینه‌سازی | **باز** | DSP همگام به تغییرات UI گره دارد؛ worker با generation/cancel و جداسازی style از محاسبه لازم است. |
| <code dir="ltr">MS-02</code> | خرابی | **باز** | شبکهٔ مشترک و interpolation وجود دارد؛ محاسبه روی نرخ native آنالوگ، provenance و skew ناشناخته حفظ شوند. |
| <code dir="ltr">MS-03</code> | خرابی | **باز** | coarse و Welch حالا تمام‌نرخ‌اند و نزدیک حامل FFT دارد؛ alias ناشی از stride هدفمند اصلاح شده، اما leakage، پیک‌های رقیب و fallback رکورد بلند باقی‌اند. |
| <code dir="ltr">MS-04</code> | خرابی | **باز** | Cancel Ref، DC، ridge و delay با مرجع مستقل بررسی شوند. |
| <code dir="ltr">MS-05</code> | قابلیت | **باز** | ابهام فاز BPSK، clock recovery و BER واقعی باید با بردار مرجع سنجیده شوند. |
| <code dir="ltr">MS-06</code> | بررسی | **باز** | bandwidth و deviation در FM و قرارداد LPF باید آزموده شوند. |
| <code dir="ltr">MS-07</code> | سخت‌سازی | **باز** | کیفیت lock و fallback/non-finite باید صریح بمانند، نه خروجی مطمئن جعلی. |
| <code dir="ltr">MS-08</code> | بررسی | **باز** | زمان، واحد مشتق/انتگرال، تقسیم و NaN در math با تست سازگار بررسی شوند. |
| <code dir="ltr">MS-09</code> | خرابی | **انجام‌شده** | فقط stage فعالِ پایین‌تر انتخاب و برحسب شماره ارزیابی می‌شود؛ حذف/افزودن و رد self/forward/چرخه با chart ساختگی **۳۱/۰** و جهش بررسی شدند. پذیرش Windows جداست. |
| <code dir="ltr">MS-10</code> | سخت‌سازی | **باز** | هم‌زمانی واقعی آنالوگ/دیجیتال بدون trigger و clock مشترک مفروض نیست؛ فایل قدیمی ممکن است provenance نداشته باشد. |
| <code dir="ltr">MS-11</code> | بهینه‌سازی | **باز** | ثابت‌های جست‌وجو، padding و leakage نیازمند benchmark و مرجع‌اند. |
| <code dir="ltr">MS-12</code> | خرابی | **باز** | رد correlation نامعتبر مصنوعی **15/0**؛ delay منفی، offset و هم‌زمانی فیزیکی باقی‌اند. |
| <code dir="ltr">MS-13</code> | خرابی | **انجام‌شده** | فرمت <code dir="ltr">0.1</code> نامناسب اصلاح و تست C# و guard هر کدام **2/2** شدند. |
| <code dir="ltr">MS-14</code> | بررسی | **در صف** | یادآوری اولویت‌های سه مورد نخست است، نه باگ مستقل؛ پیگیری همان سطرها ادامه دارد. |

### Measurement Suite

| شناسه | نوع | وضعیت | آنچه واقعاً انجام شده / گام باقی‌مانده |
|---|---|---|---|
| <code dir="ltr">MM-01</code> | خرابی | **باز** | تفکیک raw و conditioned برای اندازه‌گیری rise، overshoot و jitter روشن و تست شود. |
| <code dir="ltr">MM-02</code> | خرابی | **باز** | تشخیص کاذب sine محافظه‌کارانه بهبود و مصنوعی تست شده؛ heuristic معادل پذیرش IEEE و همهٔ duty/noise نیست. |
| <code dir="ltr">MM-03</code> | بررسی | **باز** | تعریف population/sample jitter و درجات آزادی مستقل تعیین شود. |
| <code dir="ltr">MM-04</code> | خرابی | **انجام‌شده** | هر دو ENOB در Measurement Suite ورودی‌مرجع و بدون full-scale correction برچسب دارند؛ numeric ‏۳/۰ و نگهبان برچسب ‏۶/۰ با کنترل منفی ‏۶/۶. مقدار تغییر نکرده، نام metric در log تغییر کرده؛ WPF و برد جداگانه بازند. |
| <code dir="ltr">MM-05</code> | بررسی | **باز** | SineFit، hint، alias و SINAD با ورودی مرجع و غیرسینوسی سنجیده شوند. |
| <code dir="ltr">MM-06</code> | بهینه‌سازی | **باز** | notch ثابت و padding در مقابل drift بررسی شوند. |
| <code dir="ltr">MM-07</code> | بررسی | **باز** | lag/phase دو کانال بدون اثبات sync فیزیکی گزارش قطعی نشود. |
| <code dir="ltr">MM-08</code> | بهینه‌سازی | **باز** | محاسبهٔ سنگین UI به worker با cancellation و کنترل stale نیاز دارد. |
| <code dir="ltr">MM-09</code> | بررسی | **باز** | مصرف و صحت خروجی <code dir="ltr">DeepMeasure</code> خارج از پنجره جدا بررسی شود. |
| <code dir="ltr">MM-10</code> | خرابی | **انجام‌شده** | پنجرهٔ تکراری شمرده نمی‌شود؛ تغییر قرارداد جمعیت تازه را با پنجرهٔ جاری یک‌بار آغاز می‌کند، Reset صفر می‌ماند. آزمون متدهای واقعی با hub/UI/metrics ساختگی **۳۴/۰**؛ Windows جداست. |
| <code dir="ltr">MM-11</code> | خرابی | **باز** | <code dir="ltr">UpdateRainflow</code> اکنون full-rate و با refusal سقف است، نه stride؛ **12/0 و oracle 5001/5001**. threshold نویز و پذیرش ASTM/عملی بازند. |
| <code dir="ltr">MM-12</code> | سخت‌سازی | **باز** | تطبیق run/کانال/طول و نرخ با feed مصنوعی **13/0** است؛ هم‌زمانی و skew فیزیکی از آن نتیجه نمی‌شوند. |
| <code dir="ltr">MM-13</code> | بررسی | **انجام‌شده** | ورودی غیرمحدود در gate صریحاً شمرده و ممان معتبر «ناقص» نام‌گذاری می‌شود؛ عبور، چرخه، fit، دوکاناله و spectrum ناقص ساخته و وارد آمار کامل نمی‌شوند. تابع آستانه strict می‌ماند، ولی مصرف‌کننده دیگر ورودی نامعتبر به آن نمی‌دهد؛ probe مصنوعی است، نه پذیرش Windows. |
| <code dir="ltr">MM-14</code> | بررسی | **باز** | alias هارمونیک، scalloping اسپور و انتخاب fundamental به مرجع طیفی نیاز دارند. |
| <code dir="ltr">MM-15</code> | خرابی | **باز** | <code dir="ltr">0*NaN</code> و مقیاس slew منفی با fake **6/0** اصلاح شدند؛ variance histogram و توضیح دمو باقی‌اند. |

### Signal Lab و Arb Editor

| شناسه | نوع | وضعیت | آنچه واقعاً انجام شده / گام باقی‌مانده |
|---|---|---|---|
| <code dir="ltr">SL-01</code> | خرابی | **انجام‌شده** | maskهای PRBS23/25/30 در محصول اصلاح شدند؛ جبر GF(2) **46/46** و بازاجرای C بسته دورهٔ بیشینه را نشان داد. سازگاری BERT یا خروجی برد ثابت نیست. |
| <code dir="ltr">SL-02</code> | خرابی | **انجام‌شده** | reset جفت I/Q و seed با C# **9/0** اصلاح و آزموده شد. |
| <code dir="ltr">SL-03</code> | سخت‌سازی | **باز** | mailbox/reset مستند و تست شده؛ فراخوانی دو view با count و ترتیب نامساوی هنوز بررسی می‌خواهد. |
| <code dir="ltr">SL-04</code> | قابلیت | **باز** | synthesis coherent و اثر seam/crossfade بر فرکانس و اسپور کامل نشده است. |
| <code dir="ltr">SL-05</code> | سخت‌سازی | **باز** | سقف نرخ پس از افزایش جدول و افت/پیش‌جبران ZOH نیازمند قرارداد و مرجع‌اند. |
| <code dir="ltr">SL-06</code> | خرابی | **باز** | دامنهٔ مؤثر AM و فرکانس آنی FM/PM نسبت به Nyquist اعتبارسنجی کامل می‌خواهند. |
| <code dir="ltr">SL-07</code> | خرابی | **انجام‌شده** | uniform صفر برای Gaussian و پارامترهای non-finite با C# **5/0** محافظت شدند. |
| <code dir="ltr">SL-08</code> | خرابی | **انجام‌شده** | خروجی non-finite جدول در <code dir="ltr">Sample</code> با index رد می‌شود؛ C# **8/0**. |
| <code dir="ltr">SL-09</code> | خرابی | **باز** | guard متناهی و کران <code dir="ltr">2^63</code> اضافه و **16/0** بررسی شده؛ truncation تاریخی عمداً حفظ است، پس درخواست rounding/drift هنوز تعیین تکلیف نشده است. |
| <code dir="ltr">SL-10</code> | خرابی | **انجام‌شده** | حالت RMS خروجی آماری در مولد نویز opt-in است؛ recipe قدیمی حالت پیش‌فیلتر را حفظ می‌کند. Core ‏۸/۰، متد واقعی انتشار نرخ ‏۳/۰ و جهش‌ها ‏۸/۸ + ۲/۲؛ پنجرهٔ کوتاه و DAC تضمین نشده‌اند. UI دیگر cutoff تمام‌باند را به ۰٫۴۵fs تبدیل نمی‌کند و خروجی آن مورد خاص نسبت به UI قبلی عمداً تغییر می‌کند. |
| <code dir="ltr">SL-11</code> | بررسی | **باز** | دورهٔ اعشاری sweep و مبدأ فاز با fixture تست شوند. |
| <code dir="ltr">SL-12</code> | بررسی | **باز** | قرارداد phase و alias شکل‌های naive مستقل تثبیت شود. |
| <code dir="ltr">SL-13</code> | بهینه‌سازی | **باز** | تولید live روی UI، ring و underrun به worker قابل‌اندازه‌گیری نیاز دارند. |
| <code dir="ltr">SL-14</code> | سخت‌سازی | **باز** | tail ورودی کوتاه B، عمق AM و قرارداد clip/واحد مشخص شوند. |
| <code dir="ltr">SL-15</code> | بررسی | **باز** | EVM/MER، CCDF و نگاشت QPSK/APSK با مرجع مستقل سنجیده شوند. |
| <code dir="ltr">SL-16</code> | خرابی | **انجام‌شده** | guard و جست‌وجوی مجاز divider، min/max و NDTR با oracle **160/160** و جدول **6/6** اصلاح شدند؛ clock و pin فیزیکی بازند. |
| <code dir="ltr">SL-17</code> | بهینه‌سازی | **باز** | همسایهٔ واقعی maxLag+1 به‌جای صفر در interpolation استفاده می‌شود؛ oracle فرمول **8/0** و regression **24/0** مصنوعی‌اند. دقت فیزیکی period، ضد alias و معیار خطای سرتاسری هنوز بازند. |
| <code dir="ltr">SL-18</code> | بررسی | **باز** | coherence خطوط، فعال‌شدن B و خروجی unipolar PWM روشن شوند. |
| <code dir="ltr">SL-19</code> | خرابی | **انجام‌شده** | burst با دوره برابر مدت، بدون فاصله و بدون <code dir="ltr">Wait(0)</code> با تست **9/0** اصلاح شد. |
| <code dir="ltr">SL-20</code> | سخت‌سازی | **باز** | hold در شمارنده آمده؛ reset یا phase-continuous بودن تکرار هنوز تصمیم قرارداد است. |
| <code dir="ltr">SL-21</code> | بهینه‌سازی | **باز** | کیفیت upsample صوت و underrun/overrun به benchmark نیاز دارد. |
| <code dir="ltr">SL-22</code> | بهینه‌سازی | **باز** | ساخت spectrum روی UI و امکان worker باید با حفظ داده سنجیده شود. |
| <code dir="ltr">SL-23</code> | بررسی | **در صف** | گزارش چند جزء SNR، speaker و مولد را سالم دانسته، نه باگ؛ همه مستقلاً بازآزمایی نشده‌اند. |
| <code dir="ltr">SL-24</code> | خرابی | **انجام‌شده** | Undo/Redo snapshot و metadata با مدل **10000** عملیات و fake UI اصلاح شدند؛ تنظیمات خروجی خارج history و WPF واقعی جدا هستند. |
| <code dir="ltr">SL-25</code> | خرابی | **انجام‌شده** | برش plateau کاذب محافظه‌کارانه رفع و **24/0** شد؛ ممکن است cut معتبر با شواهد ناکافی رد شود. |
| <code dir="ltr">SL-26</code> | بررسی | **باز** | قرارداد resample حلقه‌ای و endpoint-inclusive با مصرف‌کنندگان مقایسه شود. |
| <code dir="ltr">SL-27</code> | بهینه‌سازی | **باز** | moving average، مرزها، phase و حالت حلقه‌ای با مرجع و benchmark بررسی شوند. |
| <code dir="ltr">SL-28</code> | قابلیت | **باز** | توضیح DC shift و مقایسهٔ جدول خام و خروجی لازم است. |
| <code dir="ltr">SL-29</code> | خرابی | **انجام‌شده** | parser نامعتبر/non-finite را با index رد می‌کند؛ comma جداکننده است و tooltip دارد؛ **10/10** و wiring **2/2** مصنوعی. |
| <code dir="ltr">SL-30</code> | بررسی | **باز** | تعریف Smooth، anchor و seam بدون شکستن قرارداد روشن شود. |
| <code dir="ltr">SL-31</code> | بررسی | **در صف** | presets/UI آموزشی و منطق grade به‌طور کامل در گزارش اولیه خوانده نشده‌اند؛ باگ اثبات‌شده نیست. |

## سشن ۳: LA، Digital Output و hardware decode

### خواسته‌های master دیجیتال

| شناسه | نوع | وضعیت | آنچه واقعاً انجام شده / گام باقی‌مانده |
|---|---|---|---|
| <code dir="ltr">R-01</code> | قابلیت | **باز** | دادهٔ خام، gap و storage در بخشی از مسیر وجود دارند؛ حفظ بی‌وقفه در فشار نامحدود و صفر loss اثبات نشده است. |
| <code dir="ltr">R-02</code> | قابلیت | **باز** | نرخ‌های ۲/۵/۱۰/۲۰ MS/s و Deep Capture نیازمند ظرفیت واقعی، DMA، پهنای باند و سنجش بردند. |
| <code dir="ltr">R-03</code> | قابلیت | **باز** | SPI host prototype فعال است؛ scheduler، decoderهای firmware، budget و قرارداد version/caps هنوز کامل نیستند. |
| <code dir="ltr">R-04</code> | قابلیت | **باز** | نماهای Raw/Decoded/Timing و waveform بازسازی‌شده با provenance و انتقال بدون restart کامل نشده‌اند. |
| <code dir="ltr">R-05</code> | قابلیت | **باز** | trigger/search/stats PC وجود دارند؛ offload و برابری واجد شرایط با دادهٔ خام باقی است. |
| <code dir="ltr">R-06</code> | قابلیت | **باز** | guideهای فعلی و metadata واقعی نگهداری شده‌اند؛ پوشش تمام پروتکل‌ها، مرز مشاهده‌شده و کارایی chart باقی‌اند. |
| <code dir="ltr">R-07</code> | قابلیت | **باز** | هم‌پوشانی Digital Output/LA، CS و خطای sync جزئی محافظت شده؛ ریل پرسرعت و سخت‌افزار باز است. |
| <code dir="ltr">R-08</code> | آزمون | **باز** | همهٔ ۲۶ بردار به آزمون C# رسیده‌اند؛ seam منچستر با fixture ‏**10/0** به prefix پیش از فاصله محدود شد، اما اختلاف‌های CAN-FD و Manchester و انطباق مستقل استاندارد/برد همچنان بازند. |
| <code dir="ltr">R-09</code> | بررسی | **باز** | کارایی firmware شامل SDRAM، DMA، IRQ و حلقهٔ اصلی و بودجهٔ چند decoder باید روی برد اندازه‌گیری شود؛ توقف صامت موتورهای فعال پذیرفته نیست. |
| <code dir="ltr">R-10</code> | مستندسازی | **انجام‌شده** | گزارش حاضر، roadmap و handoff وضعیت هر دو ریل را ردیابی می‌کنند؛ نگهداری آنها کار جاری است. |

### ممیزی firmware در master دیجیتال

| شناسه | نوع | وضعیت | آنچه واقعاً انجام شده / گام باقی‌مانده |
|---|---|---|---|
| <code dir="ltr">A-FW-01</code> | بررسی | **باز** | پیشنهاد MPU/cache با تنظیمات Cube و سخت‌افزار واقعی بررسی شود؛ تغییر یک bit بدون سنجش coherence مجاز نیست. |
| <code dir="ltr">A-FW-02</code> | خرابی | **باز** | ring فعلی و lap چندگانه؛ طرح SDRAM/DBM/TC-IRQ و شمارندهٔ دقیق نیازمند قرارداد و بنچ است. |
| <code dir="ltr">A-FW-03</code> | خرابی | **باز** | prefix صف در overrun حفظ و gap قبل از suffix گزارش می‌شود؛ full queue نمونهٔ جدید را با gap رد می‌کند. fake-HAL/wire و mutant در [R495](THREE_SESSION_PROGRESS_R495_2026-11-03.md)؛ شمار دقیق raw-overwrite/برد و شرط حذف‌نشدن دادهٔ جدید همچنان بازند. |
| <code dir="ltr">A-FW-04</code> | خرابی | **باز** | شمارندهٔ دقیق به جای تخمین زمان×نرخ، با رفتار wrap و stop باید پیاده/اندازه‌گیری شود. |
| <code dir="ltr">A-FW-05</code> | بهینه‌سازی | **باز** | بودجهٔ ارسال، صف و link-pressure با ظرفیت واقعی سنجیده شوند؛ zero loss ادعا نشود. |
| <code dir="ltr">A-FW-06</code> | بهینه‌سازی | **در صف** | descriptor و pbuf/zero-copy نیازمند پیکربندی lwIP و سنجش دستگاه‌اند. |
| <code dir="ltr">A-FW-07</code> | خرابی | **باز** | flush tail هنگام Stop و ترتیب توقف باید روی مسیر واقعی شمرده شود. |
| <code dir="ltr">A-FW-08</code> | بررسی | **باز** | linker فعلی، ناحیهٔ SDRAM و اندازهٔ قطعه با نقشهٔ واقعی برد تطبیق شوند؛ فرض فایل قدیمی کافی نیست. |
| <code dir="ltr">A-FW-09</code> | خرابی | **باز** | host توضیح برخی refusalها را دارد؛ زیرمرحله/خطای HAL، reset و چرخه‌های واقعی arm/stop کامل نیستند. |
| <code dir="ltr">A-FW-10</code> | بررسی | **باز** | backend printf و delay مسیر DAC روی firmware ساخت واقعی بررسی شوند؛ نبود سورس Cube به معنی رخداد قطعی نیست. |
| <code dir="ltr">A-FW-11</code> | بهینه‌سازی | **در صف** | اولویت IRQها و زمان ISR بر پیکربندی واقعی اندازه‌گیری و بعد تنظیم شوند. |
| <code dir="ltr">A-FW-12</code> | بهینه‌سازی | **در صف** | محل جدول pattern و تداخل حافظه/جیتِر با سنجش و نقشهٔ واقعی تعیین شود. |
| <code dir="ltr">A-FW-13</code> | بهینه‌سازی | **در صف** | عرض DMA، FIFO، burst و alignment با GPIO و محدودیت حافظهٔ واقعی بررسی شوند. |
| <code dir="ltr">A-FW-14</code> | بررسی | **در صف** | refresh، mode-register و زمان FMC با دیتاشیت قطعهٔ واقعی سنجیده شوند. |

### ممیزی PC در master دیجیتال

| شناسه | نوع | وضعیت | آنچه واقعاً انجام شده / گام باقی‌مانده |
|---|---|---|---|
| <code dir="ltr">A-PC-01</code> | خرابی | **باز** | در push، مجموع loss بیش از <code dir="ltr">uint.MaxValue</code> اکنون پیش از ثبت sequence/index صریحاً رد می‌شود، نه clip؛ مقدار دقیقاً سقف پذیرفته است. fake-board **8/0** و mutation **2/2**، نه آزمون برد. sequence نامعلوم و سازگاری seam نسخه‌های قدیمی همچنان بازند. |
| <code dir="ltr">A-PC-02</code> | خرابی | **باز** | gap طول‌دار/absolute index بخشی از مسیر است؛ overflow محاسبهٔ phase مرز یکنواخت اصلاح شد و SPI در چهار mode، دو polarity و دو شیوهٔ guide با seam صریح یکسان بود؛ synthetic، نه اثبات گزارش gap برد. فایل قدیمی، export و ادامهٔ timeline کامل بررسی شوند. |
| <code dir="ltr">A-PC-03</code> | بهینه‌سازی | **باز** | decoder افزایشی background و پردازش کل جریان به‌جای صرفاً پنجرهٔ محدود لازم است. |
| <code dir="ltr">A-PC-04</code> | بهینه‌سازی | **باز** | allocation/expand و GC زیر فشار؛ ذخیرهٔ فشرده و pool با نگهداری داده آزمایش شوند. |
| <code dir="ltr">A-PC-05</code> | خرابی | **باز** | در overflow صف ۱۶٬۳۸۴تایی prefix حفظ و تخلیه می‌شود؛ suffix نامعلوم رد و پس از prefix خطا گزارش می‌شود. fake ‏**۷/۰** و جهش ‏**۵/۵**؛ بودجهٔ بایتی، ادامه پس از gap و برد باز. صحت ساختار RLE در probe مستقل **18/0** است. |
| <code dir="ltr">A-PC-06</code> | قابلیت | **باز** | decode و نمایش segment-aware پس از gap بدون دوخت جعلی کامل شود. |
| <code dir="ltr">A-PC-07</code> | بهینه‌سازی | **باز** | edge pyramid، single-pass و شمارندهٔ افزایشی به benchmark و حفظ raw نیاز دارند. |
| <code dir="ltr">A-PC-08</code> | خرابی | **باز** | refusal توصیف می‌شود؛ Deep Capture و ادامهٔ صادقانه با gap/ظرفیت واقعی تکمیل نشده‌اند. |
| <code dir="ltr">A-PC-09</code> | خرابی | **باز** | seam در چند decoder با fixture تقویت شده؛ تمام پروتکل‌ها، continuation و نرخ بالا هنوز کامل نیستند. |
| <code dir="ltr">A-PC-10</code> | خرابی | **باز** | خطا و timer-release در مسیرهایی محافظت شده؛ chunk طولانی SPI، CS، sync و checksum/CRC کامل سنجیده نشده‌اند. |
| <code dir="ltr">A-PC-11</code> | سخت‌سازی | **باز** | preview ‏SPI از نرخ واژهٔ DMA حداقل ۸× و ترجیحاً ۱۰× پیشنهاد می‌دهد؛ clock مشاهده‌نشده و نمونه‌برداری هم‌فاز هشدار دارند. probe ‏۷/۰ و جهش ‏۴/۴ مصنوعی‌اند؛ تبادل خودکار نرخ Output→LA، phase و board باز است. |

### قابلیت‌های پیشنهادی master دیجیتال

| شناسه | نوع | وضعیت | آنچه واقعاً انجام شده / گام باقی‌مانده |
|---|---|---|---|
| <code dir="ltr">B-1</code> | قابلیت | **باز** | pipeline حفظ raw و gap جزئی است؛ retention، backpressure و ظرفیت سر‌به‌سر لازم‌اند. |
| <code dir="ltr">B-2</code> | قابلیت | **در صف** | edge FIFO، slot/scheduler و budget firmware هنوز به محصول منتقل نشده‌اند. |
| <code dir="ltr">B-3</code> | قابلیت | **باز** | SPI C prototype میزبان وجود دارد؛ سایر decoderهای firmware و صحت مستقل هرکدام در صف‌اند. |
| <code dir="ltr">B-4</code> | قابلیت | **در صف** | جدول و encoder wire در twin هستند؛ نسخه/caps، طول، continuation و سازگاری محصول تعریف/پیاده شوند. |
| <code dir="ltr">B-5</code> | قابلیت | **در صف** | منبع hardware/software، fallback، نمایش <code dir="ltr">Reconstructed</code> و raw-window صادقانه لازم‌اند. |
| <code dir="ltr">B-6</code> | قابلیت | **باز** | نماهای raw و decode فعلی مقداری دارند؛ Timing مستقل، سوئیچ بی‌وقفه و provenance کامل نیست. |
| <code dir="ltr">B-7</code> | قابلیت | **باز** | guideهای word/bit فعلی حفظ شده‌اند؛ boundary فقط از clock/sampling مشاهده‌شده، نه تقسیم حدسی span. |
| <code dir="ltr">B-8</code> | قابلیت | **در صف** | trigger/search/stats/detect سخت‌افزاری با برچسب منبع PC/HW و مرجع مشترک لازم است. |
| <code dir="ltr">B-9</code> | قابلیت | **در صف** | deep capture، قفل ناحیه و MaxPerf با retention و سنجش واقعی ظرفیت مانده‌اند. |
| <code dir="ltr">B-10</code> | قابلیت | **باز** | ایمنی sync و هشدار نمونه‌برداری جزئی است؛ اتصال دیجیتال و رفتار high-speed هنوز باز است. |

### Backlog دیجیتال: سی ردیف مستقل

| شناسه | نوع | وضعیت | آنچه واقعاً انجام شده / گام باقی‌مانده |
|---|---|---|---|
| <code dir="ltr">B01</code> | بررسی | **باز** | MPU/cache و چرخهٔ واقعی RLE؛ نگاشت <code dir="ltr">A-FW-01</code>. |
| <code dir="ltr">B02</code> | قابلیت | **در صف** | ring بزرگ/TC-IRQ و شمارندهٔ قابل‌اتکا؛ ظرفیت و آزمون طولانی برد. |
| <code dir="ltr">B03</code> | خرابی | **باز** | حذف کل prefix صف در fake-HAL اصلاح شد؛ هنگام full، نمونهٔ جدید رد و gap پس از prefix درج می‌شود. تخمین خام و حفظ بدون loss در برد هنوز بازند؛ [R495](THREE_SESSION_PROGRESS_R495_2026-11-03.md). |
| <code dir="ltr">B04</code> | خرابی | **باز** | overflow میزبان prefix را حفظ و قبل از خطا تخلیه می‌کند (**۷/۰** و جهش **۵/۵**)؛ suffix و gap نامعلوم‌اند. Live در legacy همچنان متوقف می‌شود؛ بازیابی، gap دقیق و برد بازند و retry مصنوعی تضمین واقعی نیست. |
| <code dir="ltr">B05</code> | قابلیت | **باز** | gap طول‌دار، index، محور و CSV/VCD سرتاسری و فایل قدیمی بررسی شوند. |
| <code dir="ltr">B06</code> | بهینه‌سازی | **در صف** | decoder افزایشی background و snapshot کم‌قفل با coverage کل جریان. |
| <code dir="ltr">B07</code> | بررسی | **باز** | printf و <code dir="ltr">HAL_Delay</code> در build واقعی؛ حذف بلوک بدون حدس به backend. |
| <code dir="ltr">B08</code> | خرابی | **باز** | تشخیص arm بهتر شده؛ HAL detail و ۵۰ تکرار فیزیکی هنوز باقی است. |
| <code dir="ltr">B09</code> | بهینه‌سازی | **در صف** | اولویت IRQ و اندازه‌گیری زمان ISR؛ وابسته به B02. |
| <code dir="ltr">B10</code> | بهینه‌سازی | **در صف** | width/FIFO/burst DMA پس از تطبیق پین و محدودیت فیزیکی. |
| <code dir="ltr">B11</code> | بررسی | **در صف** | FMC/SDRAM و benchmark حافظه با مشخصات واقعی قطعه. |
| <code dir="ltr">B12</code> | بهینه‌سازی | **باز** | pool، descriptor، بودجهٔ شبکه و صف؛ فرض zero-copy آماده نیست. |
| <code dir="ltr">B13</code> | قابلیت | **باز** | SPI prototype C میزبان آمادهٔ مقایسه است؛ edge/scheduler در firmware و بودجهٔ measured نیست. |
| <code dir="ltr">B14</code> | قابلیت | **در صف** | encoder wire فقط twin است؛ port با نسخه/caps و backward compatibility لازم است. |
| <code dir="ltr">B15</code> | قابلیت | **در صف** | <code dir="ltr">HardwareDecodeSource</code>، fallback، برچسب بازسازی و raw retention لازم‌اند. |
| <code dir="ltr">B16</code> | بهینه‌سازی | **باز** | guide فعلی حفظ شده؛ renderer سریع، سبک مشترک و ۱۰هزار cell واقعی benchmark نشده‌اند. |
| <code dir="ltr">B17</code> | بهینه‌سازی | **در صف** | store فشرده، pooling و آمار edge بدون حذف acquisition. |
| <code dir="ltr">B18</code> | بهینه‌سازی | **در صف** | edge pyramid و رندر تک‌پیمایشی با oracle داده و کارایی. |
| <code dir="ltr">B19</code> | سخت‌سازی | **باز** | هشدار decoder و پیشنهاد نرخ preview جداگانه پیاده شد؛ مدل ۲۵۰ kHz/۱ MS/s هشدار و پیشنهاد ۱۰ MS/s می‌دهد. ارتباط تنظیمات دو پنجره، phase واقعی و آزمون یکپارچه/برد باقی است. |
| <code dir="ltr">B20</code> | خرابی | **باز** | خطای sync و release در مسیرهایی پوشش دارند؛ fallback و failure همهٔ مسیرها هنوز ممیزی شوند. |
| <code dir="ltr">B21</code> | بهینه‌سازی | **در صف** | انتقال table به حافظهٔ مناسب تنها با نقشه و jitter سنجیده‌شده. |
| <code dir="ltr">B22</code> | قابلیت | **باز** | capture، refusal و gap جزئی‌اند؛ deep 12M و push فیزیکی آماده نیستند. |
| <code dir="ltr">B23</code> | خرابی | **باز** | seam چند decoder تست شده؛ هر هشت پروتکل و resync کامل/استاندارد تأیید نشده‌اند. |
| <code dir="ltr">B24</code> | آزمون | **باز** | ۲۶ بردار در probeهای C# اجرا شده‌اند، نه ۱۴؛ دو اختلاف CAN-FD CRC17 و نام Manchester آشکار ثبت شده‌اند. metadata کامل، استاندارد و برد پذیرفته نشده‌اند. |
| <code dir="ltr">B25</code> | قابلیت | **در صف** | trigger/search/stats/protocol detection سخت‌افزاری و equality با مرجع. |
| <code dir="ltr">B26</code> | قابلیت | **در صف** | timeout/tick، LIN auto-baud، خطاهای CAN و حالت‌های SMBus/I²S/Parallel firmware. |
| <code dir="ltr">B27</code> | آزمون | **باز** | CAN-FD vector فعلاً provisional؛ CRC17 گزارش <code dir="ltr">0xC893</code> در برابر محصول <code dir="ltr">0x18E21</code>، مرجع مستقل لازم است. |
| <code dir="ltr">B28</code> | آزمون | **در صف** | جدول DWT و ظرفیت واقعی board، نه تخمین host. |
| <code dir="ltr">B29</code> | آزمون | **باز** | build اصلی twin این محیط روی sign-compare با <code dir="ltr">-Werror</code> شکست خورد؛ با تخفیف فقط همان warning تست شد، CI و fuzz ده‌میلیونی باقی‌اند. |
| <code dir="ltr">B30</code> | بررسی | **در صف** | DMA/TIM/ADC/USART و timing FFT/DAC/PWM با اندازه‌گیری فیزیکی. |

اعتبارسنجی تازهٔ RLE برای block خالی، سقف ۳۴۰ pair مسیر UDP و رد ۳۴۱ pair نیز کنترل سازگاری دارد. مقدار بزرگ‌تر از <code dir="ltr">int.MaxValue</code> پیش از تخصیص و ثبت وضعیت رد می‌شود، اما مقدار بزرگِ کوچک‌تر از آن هنوز می‌تواند تخصیص حافظهٔ زیاد ایجاد کند؛ سقف بودجه/سازگاری firmware قدیمی و داده‌های بلند هنوز طراحی و سنجیده نشده است. retry در fake فقط اتمیک‌ماندن وضعیت host را نشان می‌دهد و تضمین ارسال دوبارهٔ board نیست.

در برداشت finite چندبخشی، host اکنون gap/overlap شاخص، تغییر نرخ میان blockها و block بلندتر از عمق درخواست‌شده را صریحاً رد می‌کند؛ خروجی کوتاهِ واقعی حفظ و incomplete بودنش در note اعلام می‌شود. همچنین مطابق کد firmware، <code dir="ltr">0x06</code> یعنی overrun با درخواست کوچک‌تر دوباره آزموده می‌شود؛ <code dir="ltr">0x05</code> یعنی busy و سایر خطاها بی‌صدا empty نمی‌شوند. <code dir="ltr">0x03</code> پس از دادهٔ معتبر به ثبت کوتاهِ دارای هشدار می‌انجامد. fake-board توسعه‌یافته **23/0** و جهش‌های هدفمند **7/7** بود، نه تأیید firmware اجراشده، نرخ ساعت واقعی یا برد. تطبیق نرخ نخستین block با echo و سازگاری نسخه‌های قدیمی همچنان نیازمند بررسی است.

### نتیجهٔ بازآزمایی بردارها و twin

از ۲۶ بردار بسته، چهار UART/I²C در probe **20/0**، چهار SPI در **53/0**، سه Modbus/LIN/1-Wire در **19/0**، PS/2 در **7/0**، دو Parallel در **8/0** و ۱۲ بردار دیگر در probe **12/0 assertion** اجرا شدند. چهار بردار UART/I²C و سه بردار Modbus/LIN/1-Wire پس از parse از نظر همهٔ فیلدها با JSON بسته برابرند؛ چهار بردار SPI نیز از نظر ساختار داده برابرند، نه لزوماً نمایش متنی فایل JSON. دو probe اضافی I2S **10/0** و JTAG **12/0** کنترل‌های integrity دارند. اعداد assertion جمعِ تعداد vector نیستند؛ بعضی assertionها عمداً **وجود اختلاف** CAN-FD و Manchester را تأیید می‌کنند، نه تطابقشان را.

metadata بسته ۳ بردار را <code dir="ltr">external-known</code>، تعداد ۲۲ را <code dir="ltr">internal-roundtrip</code> و یکی را <code dir="ltr">provisional</code> می‌نامد؛ ما اصالت مستقل همهٔ metadata را ثابت نکرده‌ایم. twin و wire با GCC اصلی به‌علت دو هشدار <code dir="ltr">sign-compare</code> در <code dir="ltr">enf_dec_proto.c</code> زیر <code dir="ltr">-Werror</code> ساخته نشدند. همان سورس در scratch با <code dir="ltr">-Wno-error=sign-compare</code> و ASan/UBSan، twin **27/0** شامل **۳۰۰ جریان fuzz × ۱۶ decoder** و wire **26/0** داشت. این نتیجه نه build اصلی سبز است، نه firmware محصول و نه آزمون board. نسخهٔ wire و جدول بایت‌به‌بایت در بسته نمونهٔ پیشنهادی‌اند؛ اطلاعات میانگین/min/max دوره برای بازسازی jitter یا مرز bit واقعی کافی نیست.

<a id="reproduce"></a>

## روش بازتولید و خروجی‌های واقعی

۱. ممیزی فقط‌خواندنی ZIP، هش، تطبیق masterها، هفت vector و پوشش تمام شناسه‌های همین سند، بدون SDK و بدون استخراج در مخزن:

<div dir="ltr" align="left">

```bash
python3 tools/DebugsV011Audit/verify.py
python3 tools/DebugsV011Audit/test_verify.py
python3 tools/DebugsV011Audit/test_adc8_runner.py
PYTHONPATH="$PWD:$HOME/.cache/ocsfft-pydeps" python3 tools/DebugsV011Audit/run_docguards.py
```

</div>

بازرسی ZIP/شناسه‌ها و **۱۱/۱۱ آزمون audit شامل کنترل‌های منفی و همسان‌سازی CRLF/BOM** گذشتند؛ نتیجهٔ قبلی این تست‌ها **۹/۹** بود. کنترل ساختگیِ ایمنی runner تشخیصی نیز **۵/۵** بود و رد خروجی موجود و تفکیک خطای runtime از mismatch را می‌سنجد، نه خود محصول را. guardهای قدیمی مرتبط با اسناد، در اجرای نخست بدون NumPy **43/44** و خروج ۱ داشتند؛ با <code dir="ltr">PYTHONPATH</code> بالا و NumPy/SciPy نسخه‌های pinned به **44/44** رسیدند. این ۴۴ مورد اجرای دوبارهٔ تمام static suite نیست. کنترل منفی تاریخی <code dir="ltr">Round441StaticGuards/test_guards.py</code> نیز **7/7** بود. خروجی GitHub Markdown API برای سند، **۱۳ جدول** و پنج بلوک فرمان چپ‌به‌راست را واقعاً render کرد؛ این آزمونِ ظاهر برنامهٔ Windows نیست.

۲. پیش‌نیازهای pinned برای ابزارهای C# و شیوهٔ ساخت چهار هدف غیر-WPF در [playbook](AGENT_BUILD_AND_TEST_PLAYBOOK_2026-10-30.md) و <code dir="ltr">tools/net472_compile_probe.py</code> ثبت‌اند. با ابزار بازسازی‌شدهٔ آن playbook، خروجی جدا و تازهٔ Core/Transport را مبنای diagnostic زیر قرار بده. مسیرهای مثال همگی خارج از مخزن‌اند:

<div dir="ltr" align="left">

```bash
T="$HOME/.cache/ocsfft-lab-tools"
mkdir -p "$HOME/sessionwork"
W="$(mktemp -d "$HOME/sessionwork/v011-repro.XXXXXX")"
export LD_LIBRARY_PATH="$T/openssl/lib" DOTNET_SYSTEM_GLOBALIZATION_INVARIANT=1
mkdir -p "$W/core"
python3 tools/net472_compile_probe.py --dotnet "$T/sdk/dotnet" \
  --csc "$T/sdk/sdk/3.1.102/Roslyn/bincore/csc.dll" \
  --refs "$T/refs/v4.7.2" --out "$W/core"
python3 tools/DebugsV011Audit/run_adc8_linux.py --dotnet "$T/sdk/dotnet" \
  --csc "$T/sdk/sdk/3.1.102/Roslyn/bincore/csc.dll" \
  --refs "$T/refs/v4.7.2" --core-dir "$W/core" --out "$W/adc8"
```

</div>

در مبنای قبلی دستور آخر **exit 1** و شش mode نامنطبق داشت. با اصلاح RAW میزبان، هنوز **exit 1** دارد: RAW و شش کنترل ۱۶بیتی پاس، ولی پنج mode تجمیعی ۸بیتی نامنطبق‌اند. exit 2 خطای setup/build است؛ خروج ۱ را به pass تبدیل نکن. پس از هر تغییر از DLL تازه برای هر mode کنترل جدا بگیر؛ در صورت تغییر عمدی قرارداد wire، fixture و سند نسخه را هم‌زمان بازبینی کن.

۳. بعد از آماده‌سازی <code dir="ltr">T</code>، <code dir="ltr">W</code> و Core در بند قبل، هشت probe مصنوعی را با runner زیر تکرار کن؛ هر بار <code dir="ltr">--work</code> باید مسیری تازه و خارج مخزن باشد:

<div dir="ltr" align="left">

```bash
python3 tools/DebugsV011Audit/run_vectors_linux.py --dotnet "$T/sdk/dotnet" \
  --csc "$T/sdk/sdk/3.1.102/Roslyn/bincore/csc.dll" \
  --runtime-dir "$T/sdk/shared/Microsoft.NETCore.App/3.1.2" \
  --core-dir "$W/core" --work "$W/vectors"
```

</div>

<code dir="ltr">ReportDecoderVectorsProbe</code> و چند probe دیگر مسیر ساختاری v0.1 می‌خواهند؛ runner یک ZIP موقت خارج مخزن می‌سازد که ZIP داخلی دیجیتال v0.11 را **بدون تغییر** در مسیر مورد انتظار قرار می‌دهد و هر دو SHA را کنترل می‌کند. SHA-256 <code dir="ltr">vectors_all.json</code> برابر <code dir="ltr">2d2458b2244fff3ba55b49765349940e2fec0d627b9ee28c2fcf77e47149ffc5</code> است. این alias گزارش جدید یا نسخهٔ firmware نیست. اجرای runner تازه **8/8 exit صفر** داشت؛ لاگ مستقل هر probe در همان <code dir="ltr">work</code> است و 12/0 شامل ثبت دو اختلاف باز است.

۴. بازسازی مدل‌های مرجع بستهٔ آنالوگ با همان محیط و یک پوشهٔ تازه، بدون ادغام در محصول:

<div dir="ltr" align="left">

```bash
python3 tools/DebugsV011Audit/run_package_models_linux.py --dotnet "$T/sdk/dotnet" \
  --csc "$T/sdk/sdk/3.1.102/Roslyn/bincore/csc.dll" \
  --runtime-dir "$T/sdk/shared/Microsoft.NETCore.App/3.1.2" --work "$W/models"
```

</div>

دو فایل LEI بسته با stub کوچک <code dir="ltr">SelfTest.Section/Check</code> روی .NET Core 3.1، **25/0** شدند؛ ادغام محصول/Windows اجرا نشد. مدل <code dir="ltr">RecPatchTest.cs</code> بسته **۳۰۰ ضبط و ۹٬۹۳۴٬۷۹۹ نمونهٔ برابر** داشت؛ هشدار compiler مربوط به <code dir="ltr">CS0675</code> در لاگ مانده و مدل، disk واقعی نیست. برنامه‌های C مربوط به mask و Python histogram نیز اجرا شدند؛ سینوس bimodal و مثلث non-bimodal مشاهده شد، نه تأیید IEEE.

۵. برای بازتولید twin، این دستور ابتدا اعضای ZIP را با همان audit بررسی می‌کند و فقط زیرپوشه‌های <code dir="ltr">twin/</code> و <code dir="ltr">golden/</code> را در scratch می‌نویسد. build اصلی و build با تخفیف **جداگانه** لاگ می‌شوند؛ کد محصول تغییر نمی‌کند:

<div dir="ltr" align="left">

```bash
TW="$(mktemp -d "$W/twin.XXXXXX")"; export TW
mkdir -p "$TW/input" "$TW/out" "$TW/tmp"
python3 - <<'PY'
import os
from pathlib import Path
from tools.DebugsV011Audit.verify import package_audit
root = Path(os.environ['TW']) / 'input'
for name, data in package_audit().items():
    if name.startswith(('OcsFFT_Debug_Package/twin/', 'OcsFFT_Debug_Package/golden/')):
        path = root / name
        path.parent.mkdir(parents=True, exist_ok=True)
        path.write_bytes(data)
PY
(
  set -e
  export OUT="$TW/out" TMPDIR="$TW/tmp"
  cd "$TW/input/OcsFFT_Debug_Package/twin"
  if sh build.sh 300 > "$TW/upstream.log" 2>&1; then
    echo 'Original build succeeded; inspect compiler/version.'
  else
    echo 'Original build failed; inspect upstream.log.'
  fi
  sed 's/-Werror /-Werror -Wno-error=sign-compare /' build.sh > relaxed-build.sh
  sh relaxed-build.sh 300 > "$TW/relaxed.log" 2>&1
  tail -5 "$TW/relaxed.log"
)
```

</div>

روی GCC این محیط، اصل با دو خطای <code dir="ltr">-Werror=sign-compare</code> متوقف شد؛ فقط پس از آن تخفیف، twin با sanitizer **27/0** و wire **26/0** شدند. رگرسیون واقعی، برد یا سازگاری استاندارد از این نتیجه استنباط نمی‌شود.

## ترتیب نزدیک کار و معیار پذیرش

۱. اول یکپارچگی داده: قرارداد پنج mode تجمیعی ۸بیتی، مرزهای producer و شمارنده‌های باقی‌مانده، provenance/rate epoch، queue و retention با تست مرزی و سازگاری نسخه؛ هیچ gap نامعلوم به طول ساختگی تبدیل نشود.
۲. Scope و recorder/trigger هم‌زمان با LA: START/Stop، tail، چندکاناله، نرخ و disk-pressure؛ موازنهٔ کیفیت داده مقدم بر FPS است.
۳. SPI معمولی و پرسرعت در هر دو سمت: چهار mode، CS واقعی، تراکنش طولانی، sampling/phase، gap و عدم‌قطعیت؛ wire version/caps، continuation، فشار صف، fallback raw و ظرفیت قبل از offload برد.
۴. Mixed/Measurement/Signal Lab و FFT/STFT: نرخ و clock native، provenance/sync، leakage/pulse، آمار و decoder/encoder و نشانگر واقعی در کنار رندر. بازتولید CAN-FD و Manchester با مرجع مستقل.
۵. موتور native آزمایشی برای Scope، Signal Lab، Editor و Digital Input/Output: drag چپ X/Y، drag راست zoom، واحد X، Y سمت راست، حاشیه، border، style، رنگ، فسفری و عملکرد؛ SciChart و rollback تا ارزیابی واقعی حفظ شوند. فقط 3D رباتیک معوق است.
۶. آزمون‌های Windows/WPF و برد فقط در بسته‌های محدود و قابل‌تکرار؛ برد فعلی Port H دارد، فرض تجهیزات یا سیگنال خارجی لازم نیست. هیچ self-test تازه‌ای به‌دلیل این ممیزی تکرار اجباری ندارد.

برآورد برای **بستهٔ اولویت‌دار نزدیک**، نه پایان همهٔ موارد یا پذیرش استاندارد/برد: حدود **۴ تا ۸ راند دیگر**، مشروط به نتایج آزمون‌های بعدی و وضعیت واقعی firmware. شواهد تازه می‌توانند این بازه را تغییر دهند.

</div>
