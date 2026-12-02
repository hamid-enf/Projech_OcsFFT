# راهنمای ردیابی مسیر دادهٔ اسیلوسکوپ — نسخهٔ ۱

## فعال‌سازی برای تست بعدی

این قابلیت **پیش‌فرض خاموش** است. برنامه را ببندید و از PowerShell، در همان پنجره‌ای که برنامه را اجرا می‌کنید، مقدار زیر را بگذارید و سپس executable همین build را اجرا کنید:

```powershell
$env:OCSFFT_SCOPE_TRACE = '1'
& 'C:\path\to\Enf.OcsFFT.App.exe'
```

مسیر exe را با مسیر واقعی خودتان عوض کنید. فقط مقدار دقیق `1` فعال است و متغیر هنگام ساخت session یا worker خوانده می‌شود؛ پس قبل از Run تنظیم شود. برای خاموش‌کردن در همان PowerShell: `Remove-Item Env:OCSFFT_SCOPE_TRACE -ErrorAction SilentlyContinue`. این تنظیم متغیر سراسری دائمی ویندوز را تغییر نمی‌دهد. در اجرای بعدی حتماً build جدید برنامه را نصب/اجرا کنید. Firmware را نیز فقط در صورت نیاز به نشانگرهای profile مستند قبلی جداگانه build و flash کنید؛ این تغییر C# به‌تنهایی firmware را تغییر نمی‌دهد.

فایل عادی لاگ برنامه `ocsfft-YYYY-MM-DD.log` در `%APPDATA%\ENF\OcsFFT\logs` است؛ در حالت portable کنار برنامه در `data\logs` قرار دارد. کل لاگ از شروع برنامه تا بعد از توقف و retirement را همراه تنظیمات نرخ، تعداد و نام کانال‌ها، حالت acquisition، decimation، زمان‌پایه، trigger، نوع پنجره و firmware/برنامه برای بررسی ارسال کنید. در راند سخت‌افزاری هم rolling و هم triggered، Sample/PeakDetect/HighRes/Average/Envelope و پنجره‌ها و تغییرات موردنظر را جداگانه اجرا و زمان رخداد قابل‌مشاهده را یادداشت کنید. لاگ از نظر طول/حساسیت و فضای دیسک بررسی شود.

## هویت، قالب و شیوهٔ خواندن

- هر session planar دارای یک `id` درون همان process است. `Run start` و `Planar ... retired` در صورت وجود session آن را به صورت `trace_id` می‌نویسند. worker rolling با `SCOPE_TRACE drain_start id=... generation=... owner=planar_session|legacy_worker` به collector خودش وصل می‌شود. اگر session planar ندارد، یک collector مستقل برای همان worker قدیمی rolling ساخته و در خروج آن بسته می‌شود؛ run triggered کاملاً legacy این collector را ندارد. ID پس از restart برنامه ممکن است تکرار شود.
- هر ثانیه و هنگام Dispose خط `SCOPE_TRACE v=1 id=... phase=periodic|end elapsed_ms=... skipped_reports=... snapshot=non_atomic` چاپ می‌شود. سپس هر site به صورت `Site=count,age_ms,a,b,c` می‌آید؛ `count` تعداد ثبت site در طول عمر collector است، `age_ms` سن آخرین ثبت است (`-1` یعنی هیچ)، و `a,b,c` **آخرین مقادیر مشاهده‌شده** هستند، نه جمع، نه میانگین. siteهای صفر نیز نوشته می‌شوند. اختلاف countها بین دو snapshot تعداد تقریبی ثبت‌ها در آن بازه است؛ ترتیب واقعی رویدادها را نشان نمی‌دهد. مقادیر لحظه‌ای هر site و حتی اجزای یک site هم اتمی/هم‌زمان نیستند و ممکن است متعلق به رخدادهای متفاوت باشند. اگر دو گزارش هم‌زمان شوند `skipped_reports` افزایش می‌یابد؛ گزارش در حال اجرا ممکن است بعد از `end` ظاهر شود. بسته‌شدن ناگهانی process یا failure لاگ ممکن است `end` را حذف کند. اعداد پس از سرریز `long` تضمین saturation ندارند.
- هیچ waveform، سطح ولتاژ یا رشتهٔ استثنا در collector نگهداری نمی‌شود. برای علت دقیق fault از خطوط خطا و census قبلی کنار trace استفاده کنید. اگر متغیر خاموش، session/worker مسیر مربوط ساخته نشده یا logger آماده نباشد ممکن است خطی نباشد؛ غیاب خط به معنای سلامت نیست.
- شمارش‌ها تشخیصی‌اند و در هیچ تصمیم acquisition استفاده نمی‌شوند. با فعال‌بودن، ثبت‌های اتمی در مسیر پرتکرار، snapshot و لاگ فایل مصرف CPU و I/O دارند و می‌توانند timing را تغییر دهند. نسخهٔ خاموش را هم مقایسه کنید. logger فعلی synchronous است: گزارش دوره‌ای روی timer و گزارش نهایی روی thread مربوط به Dispose نوشته می‌شود و در صورت کندی دیسک ممکن است تأخیر ایجاد کند.

## فرهنگ siteها (ترتیب a,b,c)

شاخص‌های grid معمولاً به ازای هر کانال‌اند، نه تعداد کل تبدیل ADC. published یک مرز انحصاری است؛ first/end اندازه‌گیری هر دو شامل‌اند. `estimated=1` یعنی موقعیت قطعی نیست.

| site | a | b | c |
|---|---|---|---|
| FrameIn | first index | تعداد نمونه/کانال frame | estimated |
| FrameAccepted | first index | تعداد نمونه/کانال | published بعد از append |
| StoreFrontierSampled64 | first valid | published | شماره frame پذیرفته‌شده؛ frame اول و هر ۶۴ام بعدی |
| GapObserved | published قبلی | first frame بعدی | estimated frame؛ مشاهدهٔ جهش، نه لزوماً میزان فیزیکی loss |
| RejectIds, RejectClock | first | تعداد frame | تعداد plane مورد انتظار |
| RejectOrder | first | تعداد frame | شماره plane ناسازگار |
| RejectStoreFault | first | تعداد frame | 0 |
| RejectAppend | first | تعداد frame | format: Int8=1, Int16=2, Float64=8 |
| IngestException | first | تعداد frame | 0؛ نوع خطا در diagnostics دیگر |
| RecorderRejected | first | تعداد frame | شماره plane؛ رد recorder، نه لزوماً رد ingress |
| SyncRead | start یا -1 | count | skipped |
| SyncAnomaly | skipped | gaps | bit 0 overflow، bit 1 gap-after، bit 2 estimated |
| SyncException | cursor | maxCount | borrowed=1 |
| MeasureWindow | plane | start شامل | end شامل |
| MeasureEmpty | plane | firstValid | published |
| MeasureResult | plane | valid samples | status |
| MeasureConfig | acquisition mode | decim | `2*avgCount + bwLimit` |
| MeasurePlane0…15 | start شامل | end شامل | status برای آخرین نتیجهٔ همان plane |
| EdgeStart | cursor | pre-trigger | post-trigger |
| EdgeScanSampled64 | cursor پس از scan | کد scan | published؛ اولین و هر ۶۴ام scan |
| EdgeAnomaly | cursor | estimated | overflow |
| EdgeCandidate | trigger grid index | pre | post؛ candidate به‌تنهایی اثبات capture کامل نیست |
| EdgeCancel | cursor | examined | generation |
| AdvancedStart | cursor | pre | post |
| AdvancedStepSampled64 | cursor | examined | step: 0 searching, 1 waiting post, 2 captured؛ نمونه‌گیری هر ۶۴ step |
| AdvancedCapture, AdvancedCancel, AdvancedException | cursor | examined | 0 |
| RollingProcessed | start grid | input count | تعداد خروجی plane اول |
| DisplayBuilt | first | end انحصاری | count |
| DisplayBuildUnavailable | firstValid | published | generation |
| DisplayApplied | firstValid | published | count |
| DisplayRejected | reason code | firstValid | published |
| DrainTick, DrainFault | generation | streak خطای پیشین/جاری | 0 |
| LegacyChunk | شماره channel | اندازهٔ ورودی | wireStartHint یا -1 |
| LegacyConfig | acquisition mode | decim | average depth |
| LegacySeam | channel | wireStart یا -1 | bit 0 raw seam، bit 1 hole-capped |
| LegacyOutput | channel | اندازهٔ خروجی | wireStart یا -1 |
| LegacyPlane0…15 | اندازهٔ ورودی | اندازهٔ خروجی | wireStart یا -1، برای آخرین chunk همان channel |

برای measurement: `status = 8*UnavailableReason + flags`، پرچم‌های `flags`: bit 0 HasData، bit 1 HasDiscontinuity، bit 2 ConditionedWindowUnavailable. enum علت: 0 None، 1 ProcessedWindowTooLarge، 2 BandwidthWindowTooLarge، 3 RateTransition، 4 FilterWarmup، 5 NoValidProcessedSamples، 6 DiscontinuousWindow. mode: 0 Sample، 1 PeakDetect، 2 HighRes، 3 Average، 4 Envelope. مقادیر مستقیماً از نتیجهٔ اولیهٔ measurement هستند؛ policy مصرف‌کننده ممکن است بعداً پنجرهٔ ناقص را رد کند.

کد `DisplayRejected`: 0 سایر/نامشخص، 1 warming، 2 run نامعتبر/غیرواجد شرایط، 3 mapping، 4 V/div یا position، 5 front-end، 6 source غایب، 7 source دستگاه دیگر، 8 X یا skew نامتناهی، 9 plane غایب، 10 کانال مرئی صفر، 11 chart frame را رد کرد. این سایت فقط در مسیر direct planar ثبت می‌شود.

### نمونه‌گیری لایهٔ ENF host

این مقادیر هر ثانیه از **instance دستگاه** خوانده می‌شوند، الزاماً متعلق به همان run نیستند؛ یک session بازنشسته و session بعدی ممکن است روی یک device overlap کنند. sampler روی gate منتظر نمی‌ماند؛ در صورت مشغول‌بودن `DeviceGateBusy` ثبت می‌شود. sampler نهایی جداگانه در Dispose اجرا نمی‌شود؛ آخرین مقادیر ممکن است پیش از STOP باشند. `DeviceSampleException` یعنی نمونه‌گیری استثنا داده است.

| site | a | b | c |
|---|---|---|---|
| UdpLifetime | datagrams دریافت socket، شامل foreign | queued | dispatched |
| UdpLossLifetime | queue-dropped datagrams | foreign datagrams | receive errors |
| DeviceParser | datagrams رسیده به device | نمونه‌های emitted در session | dseq gaps |
| DeviceParserEvents | garbage | out-of-order | duplicate |
| DeviceParserGaps | dseq gaps | wire gap samples | bit 0 axis estimated، bit 1 gaps saturated |
| DeviceFrameLifetime | planar frames emitted | تبدیل‌های double-channel legacy | planar handler faults |
| DeviceGateBusy, DeviceSampleException | 0 | 0 | 0 |

UDP فقط برای `UdpDatagramSource` ثبت می‌شود؛ fake یا منبع دیگر صفر می‌ماند و صفر ثابت نمی‌کند شبکه سالم است. واحدها و زمان reset شمارنده‌ها یکسان نیستند. queue drop، dseq gap، wire gap و firmware counters شواهد مجزا با overlap احتمالی‌اند؛ آنها را جمع نکنید. برای board از STATS/finals و profileهای موجود در لاگ و محدودیت‌های `REPORT3_C46C243_REVIEW_FA.md` استفاده کنید؛ `wire=LEGACY` نام قالب wire است، نه اثبات انتخاب موتور قدیمی.

## محدوده و موارد باز

این نسخه ابزار تشخیصی افزوده است، نه اثبات رفع افت داده یا پوشش کامل همهٔ توابع. مسیر ingress/session، recorder، synchronized read، rolling پردازش‌شده، بخشی از direct display، اندازه‌گیری plane، planar edge و advanced و chunkهای rolling قدیمی instrument شده‌اند. هنوز tracing جدید برای **همهٔ** مسیرهای triggered legacy، segmented و همهٔ انتخاب‌ها/خروجی‌های trigger، chart داخلی، FFT/STFT/ریاضی و پنجره‌های مستقل، مسیرهای storage و همهٔ خطاهای transport و تمام نقاط firmware وجود ندارد. برای آنها فقط diagnostics قبلی موجود است؛ نبود site نباید سلامت را القا کند. در board، ADC/DMA/TX با counters/profile قبلی قابل مشاهده‌اند، نه trace به ازای هر نمونه؛ qdrop صفر یا marker schema نشانهٔ سلامت انتهابه‌انتها نیست.

سنجش واقعی Windows/.NET 10/WPF، اثر کارایی در نرخ واقعی و تست با برد/firmware اینجا انجام نشده است. تا قبل از آن این بسته را پوشش کامل یا آمادهٔ تأیید تولید ندانید. تست‌های scratch Linux/.NET 3.1 فقط شواهد کمکی‌اند و جایگزین build و bench واقعی نیستند.

## شواهد آزمون این تغییر

- scratch Core در Linux/.NET Core 3.1، با trace روشن: بخش Oscilloscope، `1266 passed / 0 failed / 240 skipped`؛ با trace خاموش `1265 / 0 / 240`. روشن بودن یک تست اضافی fault sampler را اجرا می‌کند.
- scratch Transport به همراه fake board، trace روشن: بخش Platform & system، `896 / 0 / 238`؛ شامل تست sampler و بازگشت بدون انتظار روی parser gate مشغول. کد serial در scratch با stub جایگزین شد.
- full scratch Core با trace خاموش پیش از افزودن تست شرطیِ مخصوص حالت روشن: `8188 / 2 / 0`؛ دو شکست مربوط به فرض مسیر Windows در تست‌های HTML report و Python notebook در Linux است، نه نتیجهٔ موفق کامل. تست مصنوعی جداگانه نوشتن گزارش نهایی در فایل و ایزوله‌کردن exception sampler را نیز بررسی کرد.
- شش guard ساختاری مرتبط و `git diff --check` گذشتند؛ guardها اجرای WPF نیستند. build واقعی App/Windows و bench واقعی انجام نشده‌اند.
