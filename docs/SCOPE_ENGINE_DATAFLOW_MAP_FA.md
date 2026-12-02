# نقشهٔ شواهد جریان دادهٔ اسیلوسکوپ: قدیم، جدید و ترکیبی

**وضعیت: نقشهٔ اولیه و ناقص؛ ممیزی خط‌به‌خط کامل نشده است.** مبنای کد فعلی `e5ddf83`، مبنای مقایسهٔ تاریخی `b7ff6f7856aeb7dfef70477a0e1e53320c98b344` است. این گزارش بر اساس ردیابی نقاط اتصال و شاخه‌های منتخب تهیه شده، نه خواندن خط‌به‌خط همهٔ وابستگی‌ها یا اجرای سخت‌افزار. مستند قدیمی `PLANAR_ARCHITECTURE_AUDIT_FA.md` نکات مفیدی دارد اما SHA و بعضی شروط آن تاریخی است؛ برای کد فعلی به ارجاعات زیر رجوع کنید. baseline انتخاب‌شده الزاماً نسخهٔ پایدار یا معادل bench نیست.

موجودی اولیهٔ ماشینی در `SCOPE_ENGINE_CANDIDATE_INVENTORY.csv` شامل ۷۶ فایل و ۸۸٬۸۵۶ خط است. این **مجموعهٔ نامزدها** با تعدادی glob شامل کل firmware و کلاس‌های مشترک است، نه موجودی نهایی وابستگی‌های مرتبط، نه تعداد خطوط بررسی‌شده، و نه مخرج سهم موتورها. تعدادی از فایل‌های مرتبط از جمله برخی سرویس‌ها، تست‌ها، chart و منابع خارج آن هنوز در موجودی نیست؛ برخی فایل‌های داخل آن نیز ممکن است کاملاً مرتبط نباشند. فایل‌ها hash و شمار خط دارند ولی همه با وضعیت `candidate not line-by-line audited` مشخص شده‌اند. پروژهٔ UI اسکوپ با شش فایل `OscilloscopeWindow*` به‌تنهایی ۳۷٬۱۸۸ خط دارد؛ خط‌شمار `wc -l` است و به‌معنای خطوط اجرایی نیست.

## ۱. تعریف عملیاتی، نه نام‌گذاری مطلق

- **قدیم تاریخی در baseline:** مرز `DeviceStreamSource` بر اساس `DataAvailable` یا سازگاری `CalibratedDataAvailable`، رینگ double تک‌کاناله، و در rolling `StreamPump` و `PumpedSampleSource` پیش از drain. نسخهٔ baseline خودش planar اختیاری/پیش‌فرض نیز داشت؛ «baseline = ۱۰۰٪ قدیم» نادرست است.
- **جدید در این گزارش:** ingest هم‌گروه با `PlanarLiveSession` و `PlanarAcquisitionStore` و مسیرهای مستقیم/همگام `Planar*` که از آن store استفاده می‌کنند. این صرفاً تعریف ردیابی همین گزارش است، نه تضمین SIMD یا کیفیت خروجی.
- **مشترک/ترکیبی:** firmware، wire، transport، بخش‌هایی از `ScopeChannel`، state و algorithms پردازش، trigger interface، خروجی‌ها و UI می‌توانند با یک یا هر دو مسیر استفاده شوند. همگام‌خوان planar لزوماً به‌معنی عدم استفاده از processor یا consumer قدیمی نیست. «legacy» اسم فرمت ENFS یا class نیست که تعیین‌کنندهٔ کل موتور باشد.

## ۲. گراف کلی مسیر فعلی

```text
کنترل UI / SCPI ─> StartRolling یا StartTriggered ─> TryBuildSources
     └─ تنظیم/echo برد، انتخاب کانال و rate، retention و listener قبل START

ورودی فیزیکی -> ADC/clock -> DMA حلقه -> [کپی stage SDRAM/MDMA بسته به پیکربندی]
 -> port_engine_status64 / sample -> ENF_Poll -> ENF_StreamDataBatch / packed
 -> UDP datagram -> UdpDatagramSource ReceiveLoop -> DispatchLoop
 -> EnfStreamParser -> EnfDevice.EmitFrameCore -> PlanarDataAvailable
 -> PlanarLiveSession -> PlanarAcquisitionStore + GapLedger + pyramid
     ├─ RAW rolling: direct drain bypass -> direct display / FastMetrics
     ├─ non-RAW rolling: PlanarSynchronizedReader -> PlanarRollingProcessor
     │    -> PublishProcessedAcquisition -> meter / mirror / math / tap / deep ring
     ├─ trigger: edge سریع یا advanced planar -> پنجره -> پردازش/نمایش/تاریخچه
     ├─ AUTO / segmented: reader همگام یا شاخهٔ سازگاری -> مصرف‌کنندگان
     ├─ FFT / STFT / MSO: Planar taps در eligibility مربوطه یا hub سازگاری
     ├─ DeepRecordStream (اگر انتخاب شده) / raw archive جداگانه
     └─ persistence / XY و ابزارهای نمایش/اندازه‌گیری دیگر با شرط‌های جدا

Stop / fault -> retire نسل، snapshot، detach و teardown؛ STOP/diagnostic برد
```

جهت پیکان از بالا به پایین، ترتیب کلی است نه تضمین اینکه همهٔ انشعاب‌ها در یک run فعال‌اند. کنترل و داده از یک مسیر واحد عبور نمی‌کنند؛ ضمناً توابع مشترک/پردازش‌شده می‌توانند از خروجی planar استفاده کنند.

### شواهد سخت‌افزار، wire و ورود

| لایه | نقطهٔ اتصال در SHA فعلی | آنچه از کد برمی‌آید / مرز |
|---|---|---|
| کنترل Run | `OscilloscopeWindow.xaml.cs:6676,7492,11757,12309–12482` | rolling/triggered به ساخت source می‌رسند؛ listener/session قبل از `board.Start` ساخته می‌شود؛ نرخ و انتقال بر اساس echo و retention plan استفاده می‌شوند. |
| برد | `firmware/enf/enf_ctl.c:613–701`, `enf_stm32_port.c:1100,2067,2360–2550`, `enf_device.c:146–352` | control، start، DMA و حساب cursor/loss و polling؛ stage/MDMA تابع پیکربندی واقعی است. این نقاط تنها جایگزین وارسی linker، CubeMX، IRQ، HAL، شبکه و clock نیستند. |
| بسته‌بندی/ارسال | `firmware/enf/enf_stream.c:68,550,573–689` | تابع TX و دو مسیر بسته‌بندی/ارسال data، retry/refusal؛ `sent` معادل رسیدن host نیست. |
| شبکه و parser | `OcsFFT.Transport/EnfDevice.cs:101,701,792,1615,4150–4153,4814–4825`; `EnfProtocol.cs:873,1090–1105` | receive و dispatch صف جدا دارند؛ parser روی datagram و شماره‌ها کار می‌کند. فقدان drop در صف داخلی اثبات سلامت NIC/شبکه نیست. |
| قرارداد frame | `EnfDevice.cs:924,1456,1477,4940–5038,5341`; `PlanarAcquisitionContracts.cs:267` | دستگاه هر دو سطح event را تعریف می‌کند، اما event موجود به‌تنهایی اثبات فعال بودن consumer نیست. `EmitFrameCore` می‌تواند گروه planar بدهد؛ فرمت و نگاشت و زمان اندیس باید جداگانه تأیید شوند. |
| ingest | `PlanarLiveSession.cs:74–113,322–391,448–489`; `PlanarAcquisitionStore.cs:33,462`; `GapLedger.cs:148`; `SimdEnvelopePyramid.cs:91` | session مشترک frame را دریافت و store/record را تغذیه می‌کند؛ ledger و pyramid در همین خانواده‌اند. بافرها و snapshotها قواعد عمر و خطا دارند و این نمودار اثبات thread-safety یا losslessness نیست. |

همهٔ مسیرهای non-board و capture/file و wiring واقعی firmware board در این راند تا انتها ردگیری نشده‌اند. کد `TryBuildSources` در `:11849` توضیح می‌دهد که source زندهٔ اسکوپ در این ناحیه برد واقعی است و capture بارگذاری‌شده مسیر دیگری دارد؛ صرف وجود `SimulationBackend`/`FileBackend` در repo به معنی فعال بودنشان در هر Run اسکوپ نیست.

## ۳. گراف قدیم تاریخی و تفاوت با فعلی

```text
baseline b7ff6f7:
  EnfDevice -> DataAvailable -> DeviceStreamSource[per channel] -> double ring
       └─ در rolling: StreamPump -> PumpedSampleSource staging ring
            -> RunDrainTick -> ProcessAcquiredChunk -> state/consumerهای اسکوپ
  یا EnfDevice -> PlanarLiveSession -> CalibratedDataAvailable
       -> همان DeviceStreamSourceهای سازگاری -> مصرف‌کننده‌ها
  direct planar / recorder نیز بسته به شرط‌ها در کنار این‌ها ممکن است فعال باشد.
```

در baseline، `OscilloscopeWindow.xaml.cs:11492–11548` هر دو حالت `OCSFFT_PLANAR_LIVE` و wrapperهای `DeviceStreamSource` را نشان می‌دهد؛ `DeviceStreamSource.cs:144–149,454` یکی از دو event را انتخاب می‌کند. `OscilloscopeWindow.xaml.cs:12070–12123` attach pump و stageهای rolling را نشان می‌دهد. این یک baseline مشخص است؛ همهٔ branches، قبل یا بعد از آن را ثابت نمی‌کند. در HEAD کنونی همین دو فایل قدیمی `OcsFFT.Core/Devices/DeviceStreamSource.cs` و `StreamPump.cs` در tree وجود ندارند، و برای board در `OscilloscopeWindow.xaml.cs:12347–12354,12432–12437` sourceهای `PlanarChannelStreamSource` ساخته می‌شوند. حذف دو کلاس به معنی حذف تمام پردازش و fallback قدیمی نیست: `ProcessAcquiredChunk` و `TriggeredAcquisition` و consumerهای مشترک همچنان وجود دارند.

فایل تاریخی `OscilloscopeWindow.Enf2Live.cs` در baseline سرآغاز کامنتی دربارهٔ پیش‌فرض بودن ENF2 دارد، اما همان فایل در خطوط ۵۲–۶۲ simulator را پیش‌فرض false و TCP را opt-in معرفی می‌کند. آن فایل در tree فعلی با همین مسیر نیست. به این کامنت به‌عنوان اثبات مسیر واقعی board یا «موتور جدید» اتکا نکنید؛ کارکرد و تاریخچهٔ کامل ENF2 در این راند وارسی نشده است.

## ۴. ماتریس گره‌های انتخاب و ترکیب فعلی

شمارهٔ خطوط همه مربوط به SHA فعلی و `OcsFFT_Solution/src/OcsFFT.App/Views/OscilloscopeWindow.xaml.cs` است مگر آنکه مسیر دیگری ذکر شود. این جدول فهرست بستهٔ حالت‌های پروژه نیست.

| قابلیت/مرحله | مسیر و برچسب مستند | شرط/شاخه/محدودیت |
|---|---|---|
| ایجاد ingress برد | planar در `:12321–12354` | کانال‌های متعدد با clock مستقل صریحاً رد می‌شوند؛ فرمت SUM برابر Float64 و دیگر حالات Int16 انتخاب می‌شود. retention با budget تعیین و پنجرهٔ trigger بیش از ظرفیت رد می‌شود. |
| RAW rolling drain | planar direct در `:14722–14767` | session/device یکسان، RAW، store سالم، بدون rejected/fault و source mapping منطبق؛ `directSkips` شمار تصمیم عبور per-source/tick است. هنگام ناسازگاری/اشکال planar، مسیر مورد مشاهده به‌جای ارسال source planar به legacy، stop/refusal دارد. |
| non-RAW rolling | **ترکیبی** `:14324–14438,14738–14755` | reader همگام planar و `PlanarRollingProcessor`، سپس publication و مشترک‌های frontend/measurement/mirror/math/tap. با «همه چیز direct pyramid» یکی نیست. |
| nonplanar rolling | سازگاری در `:14767–14900,16683–16867` | pull per-channel و `ProcessAcquiredChunk`؛ شمار `legacy` تعداد ورود تابع است نه نمونه، زمان CPU یا سهم کل. باید sourceهایی را که در عمل از این شاخه استفاده می‌کنند با تست و تمام callerها جداگانه تأیید کرد. |
| edge trigger | `:8510–8541,9101+` | ابتدا edge fast در planar؛ اگر تابع handled نباشد `TriggeredAcquisition.CaptureMulti`. برای برخی ورودی‌های نامعتبر planar refusal رخ می‌دهد؛ fallback را به همهٔ حالت‌ها تعمیم نده. handled شامل خروج بدون capture است. |
| advanced trigger | `:8542–8564,8975–9034`; `PlanarAdvancedTriggerRunner.cs:50+` | برای mapping planar مناسب runner همگام، در غیر این صورت `CaptureMultiAdvanced`. هستهٔ `IStreamTrigger`/condition و تبدیل پنجره مشترک‌اند؛ این مسیر ذاتاً صفر استفاده از کد مشترک را ثابت نمی‌کند. |
| AUTO | `:5968,6043–6049,6082–6133,6190–6208` | اگر بلوک planar همگام مهیا باشد استفاده می‌شود؛ در غیر این صورت pull per-source. decimation و front-end و mode و measurement مشترک/ترکیبی‌اند. شرایط هر منبع باید دقیق‌تر بررسی شود. |
| segmented | `:10023–10150` | mapping همگام planar و reader یا indexed/per-source؛ collector، queueها و detector و history مشترک‌اند. |
| RAW rolling measurement | `:12416–12417,12472–12476,15793–15844`; `PlanarFastMetricsFeed.cs:23` | feed برای rolling planar و خانواده RAW ساخته و پردازش تنظیم می‌شود. cap، gap، unavailable و cached readout را با قرارداد فعلی بسنجید؛ direct AC تقریب است نه بازسازی قطعی stateful. |
| non-RAW/trigger measurement | `:14406–14438,16867+,17154–17176,9590–9606` | بلوک پردازش‌شده یا پنجرهٔ trigger به meters مشترک `RunningMeasurements` می‌رسد؛ مسیر پردازش و شرایط تهی/گسسته مهم است. |
| Y-T و X-Y | `:12357–12384,17217+,17654+,17837+,23494–23555,23692+` | درخواست direct برای non-trigger؛ گیت‌های سالم بودن/RAW/settings معتبر. X-Y همچنین دو plane معتبر، index غیرتخمینی، تنظیمات و skew مناسب می‌خواهد؛ در عدم امکان به مسیرهای دیگر/رد وابسته است. رندر، front-end و مصرف‌کننده‌ها را یک موتور واحد فرض نکن. |
| persistence | `:23766–24032`; `PlanarPersistenceBudget.cs` | مسیر direct فقط rolling planar سالم RAW؛ مصرف به budget و retention محدود است و هشدار incomplete دارد. کامل‌بودن نمایش یا عدم افت شبکه از آن نتیجه نمی‌شود. |
| FFT/STFT/MSO | `:12418–12425,13817–13840`; `ScopeTapHub.cs:1046–1136,1247–1337`; `OscilloscopeWindow.LiveFft.cs:467–512` | tapهای planar زمانی eligible می‌شوند که rolling سالم RAW و نه single-pending باشد؛ hub/run identity و consumer fallback/انتظار باید جدا بررسی شوند. FFT algorithm خود الزاماً منحصر به موتور جدید نیست. |
| recorder | `:12388–12405`; `PlanarLiveSession.cs:144,391,448–489` | opt-in deep record rolling به ingress planar وصل می‌شود؛ raw archive مسیر جداگانه است. انتخاب، codec، exact/estimated index و verdict همگی مهم‌اند و ضبط را lossless فیزیکی ثابت نمی‌کنند. |
| Stop/fault | `:12871–12933,13645+` | نسل‌ها retire، tapها پاک، session و device به teardown تحویل می‌شوند؛ تمام raceها و رفتار برد از یک نمودار ثابت اثبات نمی‌شود. |
| SCPI/logger/session | `:11037+,13451+,19270+`; `OscilloscopeWindow.ScopeLogger.cs:410+` | مصرف‌کنندهٔ snapshot/feed یا meter و محافظ ingress-stale، نه یک acquisition engine مستقل. مسیرها به mode و زمان بستگی دارند. |

## ۵. درصد مهاجرت و سهم اجرا

**درصد کل پروژه روی موتور قدیم: اندازه‌گیری‌نشده. درصد کل روی موتور جدید: اندازه‌گیری‌نشده.** واحد، مخرج و توزیع واقعی mode/source/workload، وزن featureها، stageهای مشترک و دادهٔ per-stage برای یک درصد واحد تعریف و اندازه‌گیری نشده است. دادن `X% / (100-X)%` از روی خطوط، تعداد کلاس‌ها، یا صرفاً log نارواست. حتی یک sample می‌تواند از ingress جدید و algorithm مشترک و یک consumer قدیمی عبور کند؛ برای همین سهم‌ها الزاماً دو عدد مکمل نیستند. نسبت‌های ادعایی تاریخی ۹۵–۹۸٪ سند مهاجرت معتبر نیستند.

**مشاهدهٔ محدود از لاگ کاربر:** در `Report3.txt:71` یک snapshot، rolling با `legacy:0`, `directSkips:234` و `planarNow=frames:15255` ثبت کرده؛ `:889` در بازه‌ای دیگر `legacy:0`, `directSkips:33300`, `trgAdvanced:902`, `trgAdvancedPlanar:902` دارد. این‌ها شمارنده‌های تجمعی طول عمر پنجره و گاه از runهای قبلی‌اند، snapshot اتمیک نیستند، واحدهایشان متفاوت و `trgAdvancedPlanar` قبل از پایان capture افزایش می‌یابد. بنابراین `902/902` صرفاً نسبت عددی دو شمارندهٔ آن snapshot است، نه ۱۰۰٪ trigger موفق، نه سهم نمونه‌ها و نه درصد مهاجرت کل. log کاربر به build tag اشاره می‌کند و SHA دقیق باینری را باید از bench تأیید کرد؛ اعداد را به اجرای کنونی نسبت قطعی ندهید.

برای درصد قابل دفاع باید ابتدا سناریو و واحد تعریف شود. پیشنهاد حداقلی: برای **هر stage و هر run** شناسهٔ session/generation و شمار نمونه یا پنجرهٔ ورودیِ پذیرفته‌شده در شاخهٔ mutually exclusive قدیم، جدید و نامشخص را در همان نقطهٔ انتخاب ثبت کنید؛ مسیرهای fan-out، مشترک، پردازش تکراری، gap و وزن زمانی/CPU را جداگانه حساب کنید؛ صفر کردن اتمیک در مرز lifecycle و اثر سربار را تست کنید. سپس روی ماتریس واقعی منابع، نرخ، mode، trigger، display، recorder و fault در Windows/board تکرار کنترل‌شده انجام دهید. این instrumentation فعلاً در این راند پیاده یا اجرا نشده است. درصد نمونه‌های یک stage را به کل برنامه تعمیم ندهید.

## ۶. ادامهٔ لازم برای تکمیل درخواست خط‌به‌خط

1. استخراج گراف فراخوانی قابل بازتولید از XAML، partialها، interface dispatch، callback و reflection؛ ثبت nodes/edges با خط، شرط، مالکیت، clock و run/generation و پیگیری transitive تا نقطهٔ ثابت. inventory اولیه را به فهرست واقعی گسترش و موارد نامرتبط را با علت جدا کنید.
2. دفتر پوشش بازه‌به‌بازه برای تک‌تک فایل‌های نهایی بسازید و با خواندن واقعی از خط ۱ تا آخر و بررسی هر شاخه، آن را کامل کنید. مقدار پوشش خطی و تعداد فایل نهایی هنوز محاسبه نشده است. همهٔ محدوده‌های فهرست نامزدها در حال حاضر «خوانده‌شدهٔ کامل» نیستند.
3. ماتریس همهٔ combinationها، از جمله منابع غیر board و capture فایل، سایر modeها، bindingهای UI و تمام consumerهای مشترک، پروتکل و مرزهای HAL/linker/IRQ و پیکربندی board را تکمیل و جزئیات تاریخی را با SHA قابل مقایسه تطبیق دهید.
4. با build واقعی، تست‌های حالت و instrumentation قابل اعتماد و معیار واحد بالا روی Windows و سخت‌افزار اجرا کنید. این راند فقط بررسی استاتیک منتخب و شمارش ماشینی نامزدها بوده؛ build، runtime، bench یا ممیزی کامل سخت‌افزار در آن انجام نشده است.

مسترپرامپت واحد ممیزی مستقل: `docs/audit_prompts/SCOPE_MASTER_AUDIT_FA.md`؛ دو ممیز باید مستقل این کار را تکرار، یافته را با مدرک اثبات و بدون تغییر کد گزارش کنند.
