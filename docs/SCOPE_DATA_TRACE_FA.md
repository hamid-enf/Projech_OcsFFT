# راهنمای ردیابی مسیر دادهٔ اسیلوسکوپ — نسخهٔ ۱

## فعال‌سازی و فایل

در برنامهٔ دسکتاپ این trace بعد از راه‌اندازی logger **به‌طور پیش‌فرض فعال است**؛ کاربر لازم نیست برای Run متغیری تنظیم کند. فایل عادی `ocsfft-YYYY-MM-DD.log` در `%APPDATA%\ENF\OcsFFT\logs` و در حالت portable در `data\logs` کنار برنامه است. برنامهٔ جدید را اجرا کنید و کل لاگ، از Run start تا بعد از Stop و retirement، را نگه دارید. اگر لازم است برای مقایسهٔ overhead آن را خاموش کنید، برنامه را ببندید و در PowerShell قبل از اجرای exe مقدار `$env:OCSFFT_SCOPE_TRACE = '0'` بگذارید؛ حذف متغیر یا مقدار `1` دوباره در App آن را فعال می‌کند. کتابخانهٔ Core به‌تنهایی پیش‌فرض خاموش است و برای آزمایش مستقل `OCSFFT_SCOPE_TRACE=1` می‌خواهد. مقدار هنگام ساخت collector خوانده می‌شود؛ تغییر وسط یک run آن collector را عوض نمی‌کند.

**حریم خصوصی:** از این نسخه چند مقدار واقعی نمونه و تنظیمات کانال در لاگ ذخیره می‌شود؛ کل waveform ذخیره نمی‌شود. پیش از ارسال لاگ، حساسیت داده و فضای دیسک بررسی شود. logger ممکن است به دلیل مجوز/دیسک خاموش یا ناموفق باشد؛ صرف روشن‌بودن trace اثبات نوشتن فایل نیست.

## هویت، قالب و شیوهٔ خواندن

- هر session planar دارای یک `id` درون همان process است. `Run start` و `Planar ... retired` در صورت وجود session آن را به صورت `trace_id` می‌نویسند. worker rolling با `SCOPE_TRACE drain_start id=... generation=... owner=planar_session|legacy_worker` به collector خودش وصل می‌شود. اگر session planar ندارد، worker قدیمی rolling یا triggered یک collector مستقل دارد که هنگام خروج بسته می‌شود. `Trigger startup` پس از بازنشستگی worker شناسه و مالک trigger را گزارش می‌کند؛ برای crash ناگهانی ممکن است آن خط وجود نداشته باشد. ID پس از restart برنامه ممکن است تکرار شود.
- هر ثانیه و هنگام Dispose خط `SCOPE_TRACE v=1 id=... phase=periodic|end elapsed_ms=... skipped_reports=... snapshot=non_atomic` چاپ می‌شود. سپس هر site به صورت `Site=count,age_ms,a,b,c` می‌آید؛ `count` تعداد ثبت site در طول عمر collector است، `age_ms` سن آخرین ثبت است (`-1` یعنی هیچ)، و `a,b,c` **آخرین مقادیر مشاهده‌شده** هستند، نه جمع، نه میانگین. siteهای صفر نیز نوشته می‌شوند. اختلاف countها بین دو snapshot تعداد تقریبی ثبت‌ها در آن بازه است؛ ترتیب واقعی رویدادها را نشان نمی‌دهد. مقادیر لحظه‌ای هر site و حتی اجزای یک site هم اتمی/هم‌زمان نیستند و ممکن است متعلق به رخدادهای متفاوت باشند. اگر دو گزارش هم‌زمان شوند `skipped_reports` افزایش می‌یابد؛ گزارش در حال اجرا ممکن است بعد از `end` ظاهر شود. بسته‌شدن ناگهانی process یا failure لاگ ممکن است `end` را حذف کند. اعداد پس از سرریز `long` تضمین saturation ندارند.
- رخدادهای انتخابی gap/reject، sync anomaly، trigger candidate/cancel/fault، recorder reject، seam و exception علاوه بر شمارنده‌ها در حلقهٔ محدود ۱۰۲۴تایی ثبت می‌شوند و در `SCOPE_TRACE_EVENTS` خروجی دارند. هر `event=sequence,elapsed_ms,site,thread,a,b,c` است؛ sequence ترتیب گرفتن قفل حلقه است، نه الزاماً ترتیب واقعی زمان در threadها. `overwritten_total` و `contended_total` شمار تجمعی رخدادهای بازنویسی‌شده یا ثبت‌نشده به علت قفل مشغول‌اند؛ همان‌ها در snapshot با نام `event_overwritten` و `event_contended` هم هستند. producer هرگز منتظر قفل حلقه نمی‌ماند. ring فقط سایت‌های انتخاب‌شده را نگه می‌دارد، نه تمام رخدادها. بین گزارش‌ها یا در خروج ناگهانی امکان از دست‌رفتن وجود دارد.
- فقط چند checkpoint عددی از waveform و ولتاژ نگه داشته می‌شود، نه waveform کامل یا رشتهٔ استثنا. برای علت دقیق fault از خطوط خطا و census قبلی کنار trace استفاده کنید؛ خطای worker نمایش و trigger اکنون نوع و پیام exception را در log عادی دارد، نه stack trace کامل. اگر متغیر خاموش، session/worker مسیر مربوط ساخته نشده یا logger آماده نباشد ممکن است خطی نباشد؛ غیاب خط به معنای سلامت نیست.
- شمارش‌ها تشخیصی‌اند و در هیچ تصمیم acquisition استفاده نمی‌شوند. با فعال‌بودن، ثبت‌های اتمی در مسیر پرتکرار، snapshot و لاگ فایل مصرف CPU و I/O دارند و می‌توانند timing را تغییر دهند. نسخهٔ خاموش را هم مقایسه کنید. logger فعلی synchronous است: گزارش دوره‌ای روی timer و گزارش نهایی روی thread مربوط به Dispose نوشته می‌شود و در صورت کندی دیسک ممکن است تأخیر ایجاد کند.

## checkpointهای قبل/بعد: `probe=`

در `SCOPE_TRACE_EVENTS` هر checkpoint به‌شکل `probe=sequence,elapsed_ms,thread,stage,channel,index,value` است؛ channel صفرمبناست (0=CH1، 1=CH2، 2=CH3)، `value` عدد double با فرهنگ invariant است و NaN نیز ممکن است. برای stageهای آرایه‌ای، index برابر `-1` طول آرایهٔ معتبر را نشان می‌دهد؛ value برابر `-1` یعنی آرایه null یا طول نامعتبر است. هر گروه با `event=sequence,elapsed_ms,ProbeContext,thread,group_lane,anchor,count` شروع می‌شود. `group=group_lane & 255` و `lane=group_lane >> 8` است. برای تطبیق، `id`، thread و نزدیک‌ترین context پیشین همان گروه را همراه sequence و زمان ببینید. threadها می‌توانند رویدادها را درهم بنویسند؛ گم‌شدن context یا value (از جمله به علت contention/overwrite) اتصال را نامطمئن می‌کند. `ProbeError` به معنی شکست خود تشخیص است، نه الزاماً شکست acquisition. Snapshot سایت `ProbeValue` آخرین bitهای IEEE است؛ مقدار قابل‌خواندن در event است.

برای هر گروه (و در streamهای مستقل برای هر کانال)، حداکثر تقریباً یک checkpoint در ثانیه، شامل اولین/میانی/آخرین نمونهٔ آن قطعه، ثبت می‌شود؛ گروه‌های مختلف لزوماً از یک packet یا frame نیستند. این یک نمونه‌برداری تشخیصی است، **نه ضبط همهٔ داده‌ها و نه تضمین مشاهدهٔ هر نقص گذرا**. No data و no event مساوی سلامت نیست. نمونه‌ها در زمان‌های جدا ممکن است به پنجره‌ها و indexهای مختلف تعلق داشته باشند؛ صرف کنارهم بودن آن‌ها قبل/بعدِ یک نمونه را ثابت نمی‌کند. Log I/O روی timer است، نه روی هر نمونه؛ حافظه و حلقه محدودند، writer قفل event را انتظار نمی‌کشد و `event_contended`/`event_overwritten` فقدان رکورد تشخیصی را آشکار می‌کنند. snapshotها اتمی نیستند. Stop ممکن است synchronous در logger منتظر دیسک شود. overhead کامل روی Windows و برد هنوز اندازه‌گیری نشده است.

| گروه | مرز و دامنهٔ index |
|---|---|
| 0 | بعد از پذیرش planar: `anchor=first grid`, `count=frame count`؛ `IngressCode`, `StoredReadOk`, `StoredCode`, `HardwareVolts` روی grid مطلق، برای هر کانال و همان سه نقطه. `MapSlope/Intercept/Flags` map **store** و `FrameFormat/Rate/Estimated` در anchor هستند. ورودی byte در حالت normalization ممکن است به Int16 ضربدر 256 تبدیل شود؛ `HardwareVolts` حاصل map روی کد خوانده‌شده از store است، نه خواندن مستقل از ADC. |
| 6 | ورود datagram داده به callback برنامه، قبل از ترتیب/replay؛ `anchor=dseq`, `count=bytes`, `DatagramSid`. اینجا داده‌هایی که پیش از callback در شبکه/OS از دست رفته‌اند مشاهده نمی‌شوند. |
| 7 | پس از parser: `anchor=dseq`, `count=bytes`, `DatagramSid/Accepted/Replay`. اگر همان datagram frame بسازد، `DatagramFrameSeq/Count`، dseq و count را روی grid اولین frame پیوند می‌دهد؛ `DecodedCode`/`DecodedSum` و `DecodedFormat` سه موقعیت از دادهٔ parser برای هر کانال‌اند (format: 1 byte signed، 2 word، 3 sum). برای IDهای استاندارد CH1…CH16 شمارهٔ کانال از ID است؛ در غیر این صورت شمارهٔ plane استفاده می‌شود. این گروه مستقل از 0 نمونه‌برداری می‌شود. |
| 1 | یک فریم مستقیم **اعمال‌شده به chart**: anchor اولین grid builder و count تعداد point/bucket. `DisplayPoint` یا `DisplayBucketMin/Max/Flags` و `DisplayTime` قبل و `ChartMin/Max/Flags/Time` از آرایهٔ واقعاً کپی‌شدهٔ chart بعد از تبدیل V/div و position؛ index، شمارهٔ محلی point/bucket است، نه الزاماً raw grid. flags bit0 has، bit1 gap. route، mode، count، بازه و V/div و position نیز ثبت می‌شوند. `ChartMin/Max` در واحد division هستند. |
| 2 | rolling synchronized، anchor=start grid و count ورودی؛ `RollingInput` روی grid خام ولی برحسب مقدار calibrated است؛ `RollingConditioned` و `RollingAcquired` index محلی خروجی دارند و ممکن است تعداد/زمان‌شان به‌علت decimation و mode متفاوت باشد. `RollingMode/Decimation/Depth/Rate/Seam` و تنظیمات front-end همراه‌اند. آرایه‌های processor ممکن است alias شوند و مشاهدات بعد از بازگشت آن انجام می‌شوند. |
| 3 | capture تریگر عادی/segmented: `anchor=TriggerAbsoluteIndex` یا `-1`، count=index trigger در پنجرهٔ خام؛ در segmented مقدار count شماره segment است. `TriggerRaw`, `TriggerDecimated`, `TriggerConditioned` با index محلی پنجره؛ این raw قبل از front-end اسکوپ است و لزوماً ADC code نیست. segmented لاگ `TriggerDecimated` ندارد. |
| 4 | اعمال triggered: anchor/index trigger و مقادیر `TriggerConditioned`, `TriggerView`, `ChartValue`، تنظیمات front-end، `TriggerVisible/DisplayMode` و محور static واقعی chart. index محلی پنجره است. حالت XY و persistence chart static یکسانی ندارند. |
| 5 | مسیر legacy rolling برای هر lane: anchor wireStart یا -1، count ورودی و `LegacyInput/Conditioned/Acquired` با index محلی. |
| 8 | اجرای `RenderPlot` در WPF: اندازهٔ کنترل، bitmap موجود، rebuild، mask خطوط و مدت render. این نشان می‌دهد WPF تابع رسم را اجرا کرده، **نه تأیید compositor، روشن بودن نمایشگر یا پیکسل‌های واقعاً دیده‌شده**. |
| 9 | مسیر mirror rolling بعد از fold chart: برای هر lane، بازه و `ChartTime/Min/Max/Flags` روی index محلی bucket. مقدارها در واحد chart هستند، نه raw. |
| 10 | AUTO sweep برای هر lane: anchor wireStart یا -1، count، `AutoInput/Conditioned/Acquired/View`، mode و front-end؛ زمان و index خروجی الزماً هم‌ارز input نیست. `ChartValue` در نمایش static بعد از نصب chart است. |
| 11 و 15 | X-Y: مقدار X/Y کپی‌شده به آرایهٔ parametric chart و انتخاب کانال‌ها، route و guard؛ 15 route برابر 0 ناموجود، 1 planar، 2 planar تقریبی، 3 mirror است. این دو گروه جداگانه نمونه‌برداری می‌شوند. |
| 12 و 13 | persistence: برای planar مستقیم، قبل/بعد conditioning و acquire و تبدیل division برای هر کانال و flags مرز؛ 13 نمونهٔ پنجرهٔ واقعاً تحویل‌شده به `PersistenceMap` است. مرحلهٔ heatmap/رنگ هر پیکسل با checkpoint پوشش کامل ندارد. |
| 14 | تنظیمات front-end و map ترکیبی و sinc برای build مستقیم؛ این مشاهده مستقل و غیراتمی است و تضمین نمی‌کند تنظیم هنگام کل build ثابت مانده باشد. |

`FrontEndCoupling/Bandwidth/Probe/Scale/Offset/Invert` در زمان نمونه‌برداری جداگانه خوانده می‌شوند و ممکن است با تغییر هم‌زمان knob ناسازگار باشند. `DisplayBuilt`, `DisplayAppliedRange`, `DisplayRejected`, `Trigger*`, `Legacy*`, `GapObserved`, `DeviceReplay*` و شمارنده‌های UDP موجود همچنان وضعیت/بازه را حتی بین checkpointها خلاصه می‌کنند. برای یک capture کوتاه یا بستن سریع، ممکن است collector پیش از اجرای callback معوق UI بسته شود؛ لاگ نهایی display/render از دست برود. در مسیر ENF non-planar، checkpoint UDP به collector فعال worker متصل می‌شود؛ بین retirement و handoff ممکن است collector فعالی وجود نداشته باشد. AUTO legacy برای هر sweep نمونه‌برداری‌شده collector کوتاه‌عمر جدا دارد، با id جدا و flush پس‌زمینه؛ render معوق پس از بسته‌شدن آن ممکن است ثبت نشود. بین source callback و اتصال collector در START نیز پوشش کامل نیست. لاگ خامِ payload، همهٔ پردازش‌های درونی هر mode، render نهایی compositor، و همهٔ شاخه‌های غیرمستقیم/تاریخچه اثبات نشده‌اند؛ این‌ها نقاط کور باقی‌مانده‌اند.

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
| DisplayApplied | firstValid snapshot builder | published snapshot builder | count |
| ProbeContext | group + 256*lane | anchor گروه | count گروه؛ event هم دارد |
| ProbeValue | stage*256 + channel | index | bitهای double؛ مقدار قابل‌خواندن در `probe=` |
| DisplayAppliedRange | اولین grid در builder | انتهای انحصاری grid در builder | تعداد point/bucket؛ این بازه به chart تحویل شد، نه اثبات پیکسل یا continuity |
| DisplayRejected | reason code | firstValid | published |
| DrainTick, DrainFault | generation | streak خطای پیشین/جاری | 0 |
| LegacyChunk | شماره channel | اندازهٔ ورودی | wireStartHint یا -1 |
| LegacyConfig | acquisition mode | decim | average depth |
| LegacySeam | channel | wireStart یا -1 | bit 0 raw seam، bit 1 hole-capped |
| LegacyOutput | channel | اندازهٔ خروجی | wireStart یا -1 |
| LegacyPlane0…15 | اندازهٔ ورودی | اندازهٔ خروجی | wireStart یا -1، برای آخرین chunk همان channel |
| BuildRawPoints, BuildRawPyramid, BuildProcessedPoints, BuildProcessedBuckets, BuildProcessedPyramid | first grid | end انحصاری | تعداد نقطه/باکت؛ هر بار که worker ساخت موفق را ثبت کند |
| DisplayConfig | acquisition mode | decim | sinc factor |
| DisplayMathUnavailable | math builder mode (0 empty, 1 points, 2 envelope) | build موفق=1 | error موجود=1 |
| DisplayWorkerException | generation | 0 | 0 |
| TriggerRun | generation | segmented=1 | 0 |
| TriggerConfig | نوع trigger به عدد UI | channel index صفرمبنا | capture decimation |
| TriggerFastPath, TriggerFallbackPath | نوع trigger (edge=0) | pre خام | post خام؛ handled/انتخاب مسیر است نه تعداد capture موفق |
| TriggerOutcome | -1 نتیجه null، 0 بدون trigger، 1 triggered | examined | trigger absolute index یا -1 |
| TriggerLoopFault | generation | 0 | 0 |
| SegmentConfig | مسیر: 1 planar، 2 indexed، 3 pull مستقل | نوع trigger | تعداد segment درخواستی |
| SegmentCaptured | تعداد segment کامل pushشده | index محلی نمونه | generation |
| SegmentOutcome | تعداد segment جمع‌شده (شامل ناقص) | تعداد samples بررسی‌شده | pair fault=1؛ همهٔ علت‌های توقف در این فیلد نیستند |
| AutoSweepPath | planar=1، fallback=0 | raw request | تعداد block planar، یا -1 برای fallback؛ فقط session planar trace دارد |
| DeviceReplay | تعداد درخواست دستور replay | sequence positionهای پرشده در زمان انتظار | تعداد شکست recovery؛ در همان run reset می‌شوند. پرشدن ممکن است از original دیررس باشد نه retransmit |
| DeviceReplayQueue | تعداد دیتاگرام‌های نگه‌داشته‌شده | recovery فعال=1 | worker در حال اجرا=1 |
| DeviceReplayGateBusy | 0 | 0 | 0؛ نمونه‌بردار قفل recovery را نگرفت و منتظر نشد |

پنج شمارندهٔ Build فقط توزیع **فریم‌های موفق worker نمایش مستقیم planar** را نشان می‌دهند. تقسیم هر یک بر جمع همین پنج شمارنده برای همین session و بازه، درصد انتخاب مسیر فریم است، نه درصد CPU، پهنای باند، سهم کل موتور، یا شمار نمونه‌ها. فریم ساخته‌شده الزاماً روی chart اعمال نشده است؛ با `DisplayApplied` و `DisplayRejected` جداگانه مقایسه کنید. `BuildProcessedPyramid` خصوصاً هشدار است: این fallback برای برخی modeها از extrema/mean خام استفاده می‌کند و اجرای دقیق همهٔ پردازش‌های انتخاب‌شده را اثبات نمی‌کند. خط warning یک‌بار برای هر worker نیز می‌آید.

برای measurement: `status = 8*UnavailableReason + flags`، پرچم‌های `flags`: bit 0 HasData، bit 1 HasDiscontinuity، bit 2 ConditionedWindowUnavailable. enum علت: 0 None، 1 ProcessedWindowTooLarge، 2 BandwidthWindowTooLarge، 3 RateTransition، 4 FilterWarmup، 5 NoValidProcessedSamples، 6 DiscontinuousWindow. mode: 0 Sample، 1 PeakDetect، 2 HighRes، 3 Average، 4 Envelope. مقادیر مستقیماً از نتیجهٔ اولیهٔ measurement هستند؛ policy مصرف‌کننده ممکن است بعداً پنجرهٔ ناقص را رد کند.

کد `DisplayRejected`: 0 سایر/نامشخص، 1 warming، 2 run نامعتبر/غیرواجد شرایط، 3 mapping، 4 V/div یا position، 5 front-end، 6 source غایب، 7 source دستگاه دیگر، 8 X یا skew نامتناهی، 9 plane غایب، 10 کانال مرئی صفر، 11 chart frame را رد کرد. این سایت فقط در مسیر direct planar ثبت می‌شود.

### نمونه‌گیری لایهٔ ENF host

این مقادیر هر ثانیه از **instance دستگاه** خوانده می‌شوند، الزاماً متعلق به همان run نیستند؛ یک session بازنشسته و session بعدی ممکن است روی یک device overlap کنند. sampler روی gate منتظر نمی‌ماند؛ در صورت مشغول‌بودن `DeviceGateBusy` ثبت می‌شود. sampler نهایی جداگانه در Dispose اجرا نمی‌شود؛ آخرین مقادیر ممکن است پیش از STOP باشند. `DeviceSampleException` یعنی نمونه‌گیری استثنا داده است.

| site | a | b | c |
|---|---|---|---|
| UdpLifetime | datagrams دریافت socket، شامل foreign | queued | dispatched |
| UdpLossLifetime | queue-dropped datagrams | foreign datagrams | receive errors |
| TcpLifetime | records دریافت TCP (length-framed) | queued | dispatched |
| TcpErrorsLifetime | malformed records | receive errors | handler faults |
| DeviceParser | datagrams رسیده به device | نمونه‌های emitted در session | dseq gaps |
| DeviceParserEvents | garbage | out-of-order | duplicate |
| DeviceParserGaps | dseq gaps | wire gap samples | bit 0 axis estimated، bit 1 gaps saturated |
| DeviceFrameLifetime | planar frames emitted | تبدیل‌های double-channel legacy | planar handler faults |
| DeviceGateBusy, DeviceSampleException | 0 | 0 | 0 |

UDP فقط برای `UdpDatagramSource` و TCP فقط برای `TcpStreamSource` ثبت می‌شوند؛ fake یا منبع دیگر صفر می‌ماند و صفر ثابت نمی‌کند شبکه سالم است. مسیر TCP شمارندهٔ drop ندارد (backpressure با receive window)؛ هزینه به‌صورت qwait/qhigh در خط «TCP run ingress» دیده می‌شود، نه در این سایت‌ها. واحدها و زمان reset شمارنده‌ها یکسان نیستند. queue drop، dseq gap، wire gap و firmware counters شواهد مجزا با overlap احتمالی‌اند؛ آنها را جمع نکنید. برای board از STATS/finals و profileهای موجود در لاگ و محدودیت‌های `REPORT3_C46C243_REVIEW_FA.md` استفاده کنید؛ `wire=LEGACY` نام قالب wire است، نه اثبات انتخاب موتور قدیمی.

## محدوده و موارد باز

این نسخه ابزار تشخیصی افزوده است، نه اثبات رفع افت داده یا پوشش کامل همهٔ توابع. مسیر ingress/session، recorder، synchronized read، rolling پردازش‌شده، بخشی از direct display، اندازه‌گیری plane، planar edge و advanced، انتخاب و نتیجهٔ trigger معمولی قدیم/جدید، آغاز/نتیجهٔ segmented و هر segment کامل، مسیر AUTO planar و chunkهای rolling قدیمی instrument شده‌اند. AUTO قدیمی نیز checkpoint دارد، اما همهٔ گزینه‌ها و شاخه‌های chart داخلی، FFT/STFT/ریاضی و پنجره‌های مستقل، مسیرهای storage و همهٔ خطاهای transport و تمام نقاط firmware هنوز پوشش کامل ندارند. برای آنها فقط diagnostics قبلی موجود است؛ نبود site نباید سلامت را القا کند. در board، ADC/DMA/TX با counters/profile قبلی قابل مشاهده‌اند، نه trace به ازای هر نمونه؛ qdrop صفر یا marker schema نشانهٔ سلامت انتهابه‌انتها نیست.

سنجش واقعی Windows/.NET 10/WPF، اثر کارایی در نرخ واقعی و تست با برد/firmware اینجا انجام نشده است. تا قبل از آن این بسته را پوشش کامل یا آمادهٔ تأیید تولید ندانید. تست‌های scratch Linux/.NET 3.1 فقط شواهد کمکی‌اند و جایگزین build و bench واقعی نیستند.

## شواهد تاریخی آزمون trace اولیه (نه نتایج آخرین تغییر)

- scratch Core در Linux/.NET Core 3.1، با trace روشن: بخش Oscilloscope، `1266 passed / 0 failed / 240 skipped`؛ با trace خاموش `1265 / 0 / 240`. روشن بودن یک تست اضافی fault sampler را اجرا می‌کند.
- scratch Transport به همراه fake board، trace روشن: بخش Platform & system، `896 / 0 / 238`؛ شامل تست sampler و بازگشت بدون انتظار روی parser gate مشغول. کد serial در scratch با stub جایگزین شد.
- full scratch Core با trace خاموش پیش از افزودن تست شرطیِ مخصوص حالت روشن: `8188 / 2 / 0`؛ دو شکست مربوط به فرض مسیر Windows در تست‌های HTML report و Python notebook در Linux است، نه نتیجهٔ موفق کامل. تست مصنوعی جداگانه نوشتن گزارش نهایی در فایل و ایزوله‌کردن exception sampler را نیز بررسی کرد.
- شش guard ساختاری مرتبط و `git diff --check` گذشتند؛ guardها اجرای WPF نیستند. build واقعی App/Windows و bench واقعی انجام نشده‌اند.

برای نتایج و محدودیت‌های راند رسیدگی به گزارش ممیز مستقل، از جمله لاگ‌های جدید این نسخه، به `REPORT3_INDEPENDENT_AUDIT_FOLLOWUP_FA.md` مراجعه کنید؛ اعداد بالا مربوط به commit قبلی‌اند.

## تفکیک مسیر نمایش planar در بررسی نرخ‌های اعشاری

این siteهای شمارنده به انتهای enum افزوده شده‌اند و `DisplayBuilt` هنوز **قبل** از انتشار slot است. هر شمارنده مانند سایر siteها به‌شکل `count,age_ms,a,b,c` است و snapshot آن اتمی نیست:

- `DisplayAxisUnseeded`: builder برگشته ولی محور snapshot آماده نیست؛ `a` نسل worker.
- `DisplayClockRejected`: نرخ snapshot با نرخ خام مورد انتظار یکسان نیست؛ `a` و `b` بیت‌های IEEE-754 دو double به‌ترتیب نرخ store و نرخ مورد انتظار (Hz)، `c` نسل. این اعداد signed int64 در log هستند؛ باید با بازتفسیر بیت‌ها، نه تبدیل عددی، خوانده شوند. محافظ همچنان اختلاف بیش از یک ppm را رد می‌کند و اکنون NaN/Infinity را هم رد می‌کند.
- `DisplayPublished`: slot پس از build واقعاً به exchange منتشر شده؛ `a` نسل، `b` شماره slot و `c` frontier snapshot است. منتشر شدن به معنی اعمال در چارت نیست.
- `DisplayNoSlot`: `a=1` exchange هنوز وجود ندارد، `a=2` exchange slot آماده ندارد؛ در حالت دوم `b` revision است.
- `DisplaySlotRejected`: `a` ماسک علت، `b/c` بیت‌های double عرض slot و عرض مورد انتظار برحسب ثانیه. بیت‌ها: 1 slot تهی، 2 اعتبار/مالک session، 4 visibility یا envelope، 8 mode/decimation/average/sinc/BW، 16 فرمول یا موقعیت Math، 32 عرض viewport، 64 builder یا تعداد نقاط. چند بیت می‌توانند هم‌زمان روشن باشند.

این siteها شمارنده‌اند نه رخداد به‌ازای هر فریم در حلقهٔ bounded؛ آخرین مقادیرشان می‌توانند با آخرین count ناهم‌زمان باشند. با trace خاموش صفر یا نبود site نشانهٔ سلامت نیست. برای تمایز مراحل از `DisplayBuilt`، `DisplayPublished`، `DisplayNoSlot`، `DisplaySlotRejected` و `DisplayApplied` همراه یکدیگر استفاده کنید.
