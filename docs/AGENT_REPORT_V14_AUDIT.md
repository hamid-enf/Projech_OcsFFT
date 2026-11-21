# ارزیابی و پیگیری گزارش `Agent_reports_v14.txt`

## بازبینی مجدد شاخهٔ فعلی (پس از `c236846`)

این گزارش دو سری **شناسهٔ LA-01…** با معنای متفاوت دارد و از کدی قدیمی‌تر از اصلاحات `6380a4d` و `7755764` نوشته شده است؛ آن‌ها را نباید با یکدیگر یا با وضعیت فعلی یکی دانست. در این دور کد و آزمون‌های آن دو commit دوباره بررسی شد. **تغییر تازه:** باگ باقی‌ماندهٔ سری جدید، LA-05، در `LogicEdgeStore` اکنون به‌جای حذف کامل سرشماری در حضور DMA seam، با checkpoint مستقل در هر seam حل شده است: تغییر سطح میان دو burst نه edge است و نه run، اما `Reconstruct` کلمات اصلی را حتی بعد از seam دقیقاً برمی‌گرداند؛ UI اکنون این مسیر را برای سرشماری و مقایسهٔ شمار لبه‌های کانال صدا می‌زند. آزمون Core روی دو seam، edge واقعی دو طرف، بازسازی کامل و بازه‌ای، حذف گذار کاذب و پاک‌شدن state اضافه شد. در سری قدیمی LA-01، انباشت **چندپنجره‌ای** ردیف‌ها/راهنماها اکنون در خود worker به ۱۶٬۳۸۴ ردیف و ۳۲٬۷۶۸ annotation از هر نوع محدود و تعداد حذف‌شده صریحاً اعلام می‌شود؛ هر پنجره پیش از cap از نظر زمان مرتب می‌شود و راهنماهای پس از اولین سطر حذف‌شده نیز حذف می‌شوند. این رفعِ سقف تجمعی است، **نه** سقف حافظهٔ تولید یک پنجره یا export کامل همهٔ رویدادها.

**شواهد این دور:** Core/net472 روی Linux با reference assembly، ۰ خطا/۰ هشدار؛ اجرای harness مستقل برای شمار/بازسازی seam و ۳۲ ورودی تصادفیِ بذرثابت موفق؛ پنج ماژول guard پایتون ۴۰ آزمون/۰ شکست؛ XAML code-behind تغییرکرده با parser C# بدون خطای نحوی. آزمون جدید Core در `AgentV14NewLogicTests` ثبت و کامپایل شده ولی اجرای full Core self-test روی Windows و build واقعی WPF در این میزبان انجام نشده است.

**هنوز باز و نباید «همه رفع شد» اعلام شود:** در سری قدیمی، Stop گیت هنوز `Wait(10000)`/`GetResult` روی UI دارد (LA-06)، سهمیهٔ ثابت Frozen ممکن است ظرفیت خالی را بدون استفاده بگذارد (LA-05)، برخی decoderها پس از seam مانند Manchester به‌عمد ادامه نمی‌دهند (LA-10)، همهٔ نوع‌های truncation/resync قرارداد typed کامل ندارند (LA-14)، مالکیت همهٔ rowها بر پایهٔ اندیس صحیح سمپل نیست (LA-17/21)، سقف تولید در مبدأ و قرارداد quota یکپارچه نیست (LA-01/23). در سری جدید، برای twin تنها SPI/UART مدل شده‌اند و تفاضل کامل firmware/board انجام نشده (LA-01)، و بازآزمون WPF/برد لازم است. هر تغییر async در Stop یا تغییر قرارداد row بدون آزمون چرخهٔ عمر و ABI می‌تواند data loss بسازد؛ وضعیت باز را با تغییر پیام پنهان نمی‌کنیم.


**وضعیت: اصلاحات گسترده اما هنوز بدون گواهی رفع کامل WPF/برد یا آزمون fault-injection.** تاریخ ۲۰۲۶-۱۱-۱۶. «اصلاح‌شده» در جدول یعنی تغییر سورس و آزمون محلی Core/guard؛ نه اجرای WPF/برد. «بخشی» یعنی دست‌کم یک زیرادعا هنوز باز است. «مشروط» یعنی از سورس می‌توان ریسک را دید ولی سناریو/شدت/تعمیم گزارش بدون آزمون مستقل ثابت نیست. مسیرهای زیر نسبت به `OcsFFT_Solution/src/` هستند؛ `ST` یعنی `OcsFFT.Core/SelfTest/SelfTestCases.cs` و `UI` یعنی `OcsFFT.App/Views/LogicAnalyzerWindow.xaml.cs`. این سند گزارش خودِ کار انجام‌شده است، نه جایگزین تست Windows.

| شناسه | ارزیابی، شاهد سورس و وضعیت آزمون/اصلاح |
|---|---|
| LA-01 | **درست، اصلاح محلی**: `UI` و `LogicAnalyzerWindow.DecodedGate.cs`، no-match اکنون `preserveGateDisplay` را به `PublishCapture` می‌دهد؛ guard `tools/DecodedGateProbe/test_live_wiring.py` پاس؛ مسیر WPF اجرا نشده. |
| LA-02 | **درست، اصلاح محلی**: `OcsFFT.Core/Capture/DecodedIntervalGate.cs` از گروه‌های قدیمی عبور نمی‌کند/حافظهٔ matcher را محدود می‌کند؛ آزمون‌های gate در `ST`، اما soak طولانی Live انجام نشده. |
| LA-03 | **بخشی**: `LogicAnalyzerWindow.DecodedGate.cs` finite scan اکنون `await Task.Run` با cancel/generation guard دارد و dispatcher را بین batchها آزاد می‌کند؛ مسیر `DrainStoppedGate` هنگام Stop هنوز `GetAwaiter().GetResult()` دارد و آزمون WPF responsiveness نداریم. |
| LA-04 | **درست، اصلاح موضعی ولی مشروط**: `LogicAnalyzerWindow.DecodedGate.cs` پایان دقیقاً مساوی آخرین مرز را دیگر صرفاً به‌خاطر `>=` حذف نمی‌کند؛ این به‌تنهایی قرارداد کامل‌بودن frameهای نیازمند look-ahead را ثابت نمی‌کند. آزمون finite شامل فریم کامل/ناقص، مرز میانی و فایل ذخیره‌شده باز است. |
| LA-05 | **درست، اصلاح محلی**: `OcsFFT.Core/Capture/{DecodeEvents,ProtocolMatcher,DecodedIntervalGate,UnifiedCapture}.cs` علامت `EndIsExclusive` را تا matcher حمل می‌کند؛ آزمون مرز ۱۴ برای UART و متن در `ST` پاس؛ SPI با end لبه‌ای +۱ می‌گیرد. آزمون round-trip فایل و نوع انتهای تمام decoderها باز است. |
| LA-06 | **درست، اصلاح محلی ناقص‌الاثبات**: `UI` دیگر قبل acquisition سند را پاک نمی‌کند، callbackهای cancel/error state گیت را restore می‌کنند؛ `LogicAnalyzerWindow.DecodedGate.cs` catch بدون پاک‌کردن chart است. تست cancel/fake transport در WPF باز است. |
| LA-07 | **درست، اصلاح محلی**: `UI` شمار `instance.count` را پیش از loop محدود و validate می‌کند؛ guard/fixture دستکاری header مستقل لازم است. |
| R-01 | **مشروط، اصلاح احتیاطی محلی**: `UI:StopLive` اگر Join شکست بخورد پیش از freeze/state release برمی‌گردد و `_liveRunning` را حفظ می‌کند؛ snapshot words/seams/gaps زیر یک lock است؛ Clear/Close مالکیت worker را رعایت می‌کنند. race اولیه هنوز با worker-block بازتولید نشده؛ آزمون fault-injection باز. |
| R-02 | **درست به‌عنوان lifecycle، اصلاح محلی**: `UI:OnAnalyzerClosed` timer را stop می‌کند و callback completion با `_analyzerClosed` از تغییر UI انصراف می‌دهد؛ crash قبلی اثبات نشده و shutdown test باز است. |
| R-03 | **درست در ورودی ناسازگار، اصلاح محلی**: `OcsFFT.Transport/EnfDevice.Logic.cs` تغییر chunkRate در triggered collector را رد می‌کند؛ fake transport نرخ متغیر هنوز اجرا نشده، دربارهٔ برد ادعایی نیست. |
| R-04 | **درست برای fail-closed، اصلاح محلی با قید**: `EnfDevice.Logic.cs` در triggered path شکست STOP را به caller می‌دهد؛ `UI` در Live و در callback finite شکست STOP را ثبت و پیش از re-arm با `ConfirmPreviousLogicStop` دوباره بررسی می‌کند؛ `EnfDevice.LogicStopUnconfirmedException` خطا را حتی در Cancel متمایز می‌کند و Close تا پایان capture در حال اجرا MaxPerf را آزاد نمی‌کند. samples دریافتی در Live freeze می‌شوند؛ در triggered failure خروجی موفق برنمی‌گردد و دادهٔ in-memory در دسترس UI نیست. fake transport در `LogicTriggerTransportTests.StopFailureHonesty` شکست STOP و retry ACK را با **۲/۰** پاس کرده؛ fault injection WPF/Live، semantics خروج کامل Application و cleanup MaxPerf پس از بسته‌شدن هنوز باز. |
| C-1 | **درست برای ترتیب بیت، اصلاح محلی؛ «۱۰۰٪» مشروط**: `OcsFFT.Core/Signals/Decoders/CanFdWireDecoder.cs` بیت اضافه FEFF حذف شد؛ round-trip CAN FD در `ST` پاس، ولی generator و decoder می‌توانند خطای مشترک داشته باشند؛ golden مستقل لازم است. |
| C-2 | **درست، اصلاح محلی**: `I2cBytes.cs` محاسبات expensive را فقط در edge path انجام می‌دهد؛ آزمون Core I²C پاس، benchmark idle طولانی/SMBus باز. |
| C-3 | **درست در fixture، اصلاح محلی**: `LinDecoder.cs` تخمین auto baud و regression ۱۹٫۲/۲۰ kbaud در `ST` پاس. |
| C-4 | **درست برای repeat واقعی، اصلاح محلی**: `NecIrDecoder.cs` و demo در `UI`؛ تست trailing burst در `ST` پاس؛ درصد «۱۰۰٪» برای همهٔ ضبط‌ها قابل تعمیم نیست. |
| C-5 | **درست برای فاز و بازهٔ منفی، اصلاح محلی**: `ManchesterDecoder.cs` فاز را با لبهٔ مشاهده‌شده بازقفل می‌کند و bounds را guard می‌کند؛ fixture در `ST` پاس، jitter واقعی باز. |
| C-6 | **درست، اصلاح محلی**: `UI:ApplyOptionsToPanels/OnDecoderChanged` کلید `bitrate` CAN/Manchester را از `baud` جدا می‌کند؛ آزمون تعامل تب‌های WPF باز. |
| H-1 | **درست برای CRC-tail/seam، بخش اصلی اصلاح**: `CanWireDecoder.cs` stuff پس از CRC و seam را guard می‌کند؛ `BuildBits` از قبل long idle را با سقف ۱۶/۳۲ bit در هر run محدود کرده بود، پس ادعای «بی‌حد» فعلی گزارش نادرست است. CRC-tail و seam در `ST` پاس؛ DLC>8 سیاست اختیاری هنوز باز. |
| H-2 | **درست برای seam، بخشی**: `CanFdWireDecoder.cs` مانع عبور seam است؛ رفتار Resync back-to-back به golden مستقل نیاز دارد. |
| H-3 | **درست، اصلاح محلی**: `DmxDecoder.cs` خطای slot صفر را پیش از empty check گزارش می‌کند و seam را guard می‌کند؛ تست‌های مرتبط Core پاس. |
| H-4 | **درست، اصلاح محلی**: `UartBytes.cs` از مرکز stop resume می‌کند، start bit را با `SampleBit` می‌سنجد، warning فقط تعداد را جمع می‌زند، و بدون byte راهنمای بیت اعلام نمی‌کند. Core tests پاس؛ soak دریفت واقعی انجام نشده. |
| H-5 | **درست، اصلاح محلی**: `ParallelBusDecoder.cs` clock/data overlap، RowCap در seam/enable/final span و شمار omitted guides بعد از cap guard شده‌اند؛ fixture cap چند seam مستقل هنوز لازم است. |
| H-6 | **درست با قید NACK**: `SmbusDecoder.cs` انتهای بدون STOP را به آخرین byte/START بعدی محدود، PEC را فقط از final segment دارای data جدا، empty START/STOP را بدون آدرس جعلی گزارش، NACK address/write data و PEC/no STOP را ERR می‌کند و block payload را نشان می‌دهد. NACK پایان read **عمدی** است و blanket error نیست. regressionهای `ST` برای missing STOP، empty، repeated START empty و address NACK پاس. |
| H-7 | **درست، اصلاح محلی بخش اصلی**: `ModbusDecoder.cs` JudgeRtu تکرارشونده، ASCII stop bit/exception/تعداد بایت؛ تست‌های Core پاس، fixture طولانی noisy و ASCII seam باز. |
| H-8 | **درست، اصلاح محلی**: `NecIrDecoder.cs` seamهای leader/space/trailer بررسی می‌شوند؛ آزمون‌های Core پاس. |
| H-9 | **درست، اصلاح محلی**: `OcsFFT.Core/Capture/DecodedValueIgnoreFilter.cs` محدوده و lane مستقل؛ تست‌های gate و Python guard پاس. |
| H-10 | **درست برای state نامحدود، اصلاح محلی**: `DecodedIntervalGate.cs` state محدود؛ `LogicAnalyzerWindow.DecodedGate.cs` byte آخر مرز batch را قبول می‌کند و در display restriction فقط tolerance زیرنمونه‌ای می‌دهد. soak/round-trip WPF باز. |
| H-11 | **ادعای گزارش برای سورس فعلی نادرست**: `UI:FindPattern` با متن یکسان از قبل `JumpToNextPatternMatch` را فرا می‌خواند و `ReportPatternMatch` برای row پنهان/out-of-cap از قبل chart را مستقیم zoom می‌کند؛ این دو رفتار را دوباره تغییر ندادیم. تست رفتار WPF/۵۰۰۱ ردیف باز. |
| H-12 | **درست، اصلاح محلی با محدودیت پوشش**: `UI:DecodePlanned` روی `part.Error` از قبل `break` می‌کند؛ spike census در worker `DecodePass` انجام می‌شود، GoToDecodeMatch از cached resultِ همین capture/config استفاده می‌کند نه decode مجدد UI، Frozen click با `SelectDecoderPage(..., false)` و HashSet است. آزمون WPF responsiveness و pass sweep باز. |
| M-1 | **درست، اصلاح محلی**: `UartDecoder.cs`, `ModbusDecoder.cs`, `ManchesterDecoder.cs` lane مستقل؛ `DecodeEvents.cs` از row lane استفاده می‌کند؛ Core tests پاس. |
| M-2 | **درست، اصلاح محلی**: `DecodedGateCondition.cs` uncertainty/error و decimal/binary را می‌پالاید/می‌خواند؛ regression gate در `ST` پاس. |
| M-3 | **درست، اصلاح محلی**: `LinDecoder.cs` PID diagnostic کلاسیک، auto baud و payload row؛ `UartBytes.AddBitAnnotationsAtSamplesPerBit` هندسهٔ fractionally measured SYNC را حفظ می‌کند؛ byte cursor از rescanning هر break جلوگیری می‌کند. regressionهای LIN در `ST` پاس، benchmark/guide geometry مستقل باز. |
| M-4 | **درست، اصلاح محلی**: `SpiDecoder.cs` هشدار bitهای partial از `Counts` جمع‌پذیر می‌آید و guard `transactionsSeen > 0` دارد؛ آزمون merge چندپنجره‌ای مستقل باز. |
| M-5 | **درست، اصلاح محلی**: `JtagDecoder.cs` و `Ps2Decoder.cs` پایین‌صدک دوره به‌جای کمینهٔ مطلق؛ JTAG pin overlap را رد و بدون TDI/TDO متن 0x00 جعلی تولید نمی‌کند. glitch و walk-only tests در `ST` پاس. |
| M-6 | **درست/بخشی**: `OneWireDecoder.cs` opcode فقط اولین بایت پس از reset است، fixture payload `0x33` پاس؛ overdrive حضور ۸µs آزمون نشده (سورس `Math.Min(PresenceMinSeconds, resetSeconds*0.1)` است، پس ادعای «کاملاً hardcoded» گزارش نادرست است). |
| M-7 | **درست، اصلاح محلی**: `I2sDecoder.cs` decimal را sign-extend و annotation را کوتاه می‌کند؛ تست منفی ۱۶بیتی `ST` پاس، ۲۴/۳۲ جداگانه باز. |
| M-8 | **درست، اصلاح محلی**: `DecoderDisplayOrder.cs` bit cells را هم‌تراز earliest retained row با cap جداگانه می‌گیرد؛ `SeamSafeRows.cs` هشدارها را counted ثبت می‌کند؛ تست ۱۰ bit/byte در `ST` پاس، merge warning دو پنجره باز. |
| M-9 | **درست برای claimed I²C، بخشی/مشروط**: `ProtocolAutoDetect.cs` claimed را ثبت می‌کند؛ `ScoreUart` هنوز shortest<2 را رد می‌کند؛ تفسیر یک glitch به‌عنوان باگ عمومی بدون fixture پروتکلی قطعی نیست. |
| M-10 | **ترکیبی**: `LogicDecodeScheduler.cs:Pump` واقعاً round-robin تک‌اسلات است، اما `UI:BuildEdgeStoreCensusR682d` فقط FIFO را پر می‌کند و *Pump را در این UI فراخوانی نمی‌کند*؛ ادعای شکست قطعی چند decoder در پنجره فعلی **نادرست/بی‌مسیر** است. `UI:DescribeDecodeOffload` محاسبهٔ max با config واقعی اصلاح شد؛ `DecodeTrigger.cs` BREAK/error را کنار می‌گذارد، fixture framing در `ST` پاس. Scheduler standalone هنوز قرارداد fan-out روشن/تست‌شده ندارد. |
| U-1 | **درست، اصلاح محلی**: `OcsFFT.App/Views/LogicAnalyzerWindow.xaml` برچسب IEEE را اکنون ۰=falling و ۱=rising مطابق `ManchesterDecoder.cs` نشان می‌دهد؛ WPF visual test باز است. |
| U-2 | **درست/بخشی**: `UI` پنل 1-Wire و wiring گزینه‌ها و بعضی کنترل‌های بی‌اثر را تغییر داده؛ build بصری WPF و همهٔ مسیرهای restore/add باز. |
| U-3 | **بخشی/مشروط**: `DmxDecoder.cs`, `NecIrDecoder.cs`, `Ps2Decoder.cs` خطاها را با annotation `ERR` روی lane واقعی می‌گذارند، `SmbusDecoder.cs` نیز PEC/NACK/no STOP را صریح می‌کند؛ `FrozenGuides.cs` zero-width bit و kindهای -error/desync را می‌پذیرد. هنوز یک فیلد typed سراسری `IsError` برای تمام ۱۸ decoder وجود ندارد؛ NACK پایان read خطا نیست و assertion کلی گزارش نادرست است. WPF density test باز. |
| U-4 | **درست، اصلاح محلی**: `UI` snapshot Add/Remove/session و Live page summary را اصلاح کرده، خلاصهٔ صفحه نتیجهٔ رکورد/تنظیمات قدیمی را معتبر نمی‌خواند و `RefreshDecoderGuideSupport` اکنون از `BitGuideCoverage.Find` می‌خواند؛ تست WPF با تب/restore باز. |
| U-5 | **درست برای وابستگی demo به Fs، اصلاح محلی بخشی**: `UI` نرخ demo و گزینه‌های مرتبط reset شده؛ ادعای دقیق «۱۳ از ۱۵» بدون اجرای تک‌تک demoها ثابت نیست. |
| U-6 | **بخشی**: `UI:OnBandClicked` lane را رعایت می‌کند و جدول/search F9 دارد؛ `NativeLogicAnalyzerChart.cs` متن band را trim/clip، brush را cache و BitGrid بیرون view را پنهان می‌کند. nested ScrollViewer/ارتفاع ثابت DecodeResultsTabs هنوز تغییر نکرده؛ layout WPF باید آزمون شود. |

## اجرای قابل تکرار و محدودیت

- Roslyn دستی Core با `/tmp/mso-dotnet/build-decode-gate/OcsFFT.Core.v14.rsp` موفق؛ `V14Runner.exe 'Logic analyzer & decoders'`: **780/0**؛ FFT پس از تغییرات مرزی **750/0**؛ CAN **84/0**. `Capture & session` با corpus اصلی `GoldenCaptures` در کنار runner: **1351/0** (شکست قبلی فقط نبود corpus در مسیر runner بود). Transport نیز با Roslyn دستی کامپایل و `LaTransportTargeted2.exe` شامل fake STOP failure: **808/0** اجرا شد.
- `python -m unittest tools.DecodedGateProbe.test_live_wiring tools.NativeChartProbe.test_logic_integration tools.NativeChartProbe.test_frozen_decoder_guides tools.NativeChartProbe.test_v14_closure_guards -q`: **31/0**؛ این‌ها عمدتاً guard متن سورس‌اند. `git diff --check` موفق.
- Windows Core self-test گزارش‌شدهٔ کاربر **7588/0 مربوط به قبل از v14** است. WPF، fault injection مخصوص Live/UI، board، benchmark idle/soak، round-trip انتخاب interval و Stop Live async هنوز آزمون نشده‌اند.
- برچسب شدت/درصدهای گزارش دوم به‌صورت پیش‌فرض پذیرفته نشده‌اند؛ به‌ویژه «۱۰۰٪»، throughput و ادعای scheduler/renderer بدون مسیر runtime نیاز به شاهد مستقل دارند.

## پیوست: بازبینی نسخهٔ تازهٔ گزارش بر مبنای HEAD `6e7e639` (۲۰۲۶-۱۱-۱۶)

**دو مجموعهٔ هم‌نام را با هم قاطی نکنید:** ۹ شناسهٔ «تازه» در خطوط ۱–۲۲۷ گزارش دربارهٔ twin/Skip/session و زمان‌اند؛ ۲۴ شناسهٔ «قدیمی» در خطوط ۲۲۸–۱۲۵۵ دربارهٔ UI/gate/دیکودرهاست و به snapshot تاریخی `6380a4d` اشاره می‌کند. جدول زیر نتیجهٔ تغییرات *ثبت‌نشدهٔ فعلی* روی این شاخه است. «اصلاح موضعی» یعنی سورس و تست مربوطه تغییر کرده‌اند، **نه** اینکه کل محصول روی ویندوز/برد تأیید شده باشد. بخش‌های تاریخی سند بالا (از جمله 780/0 و 7588/0) گزارش اجرای قدیمی هستند، نه نتیجهٔ نهایی این پیوست.

### یافته‌های تازه (LA-01..09 خطوط ۱–۲۲۷)

| یافته | وضع فعلی و شاهد | باقیمانده |
|---|---|---|
| LA-01 | **اصلاح موضعی**: `HardwareDecodeTwin.Configure` پروتکل غیر SPI/UART را رد می‌کند؛ `FeedRun` برای UART همهٔ نمونه‌ها را مصرف می‌کند، start در مرکز بازتأیید و vote/hold/long flag در `HardwareDecode.cs` افزوده شده؛ آزمون Feed/FeedRun و گلیچ در `AgentV14NewLogicTests`. | هنوز آزمون تفاضلی bit-for-bit با C، نرخ‌های fractional، back-to-back و fault queue نداریم؛ twin فقط دو موتور را مدل می‌کند و با همهٔ پروتکل‌های firmware یکسان نیست. |
| LA-02 | **اصلاح موضعی**: `DecoderRow.OwnedLaneMask` برای ParallelBus، `DecodedValueIgnoreFilter` و mask همان سطر در UI؛ mask در merge و live offset حفظ می‌شود. تست Core ماسک هشت‌لاین و مسیر دوطرفه؛ guard UI. | تصویر WPF با موج‌های هم‌زمان SPI/I²C/ParallelBus اجرا نشده؛ مالکیت مشترک clock عمداً blank نمی‌شود. |
| LA-03 | **اصلاح موضعی/مشروط**: `NoteDecodePassR682e` از `CoveredEndSample` و `CoveredStartSample` استفاده می‌کند؛ session با هویت آرایهٔ words ریست می‌شود؛ `CoverGap` بازهٔ retry را از gap کم می‌کند؛ تست pending/split/reset. | تابع `CoverGap` باید توسط مصرف‌کنندهٔ واقعی پس از retry فراخوانی شود؛ هویت آرایه فقط در طول عمر همان آرایه معتبر است، نه شناسهٔ persist شدهٔ capture یا Live rolling. |
| LA-04 | **اصلاح موضعی**: scheduler در تابع توصیفی release نمی‌شود و تخمین روی نمونهٔ محلی است؛ firmware هزینهٔ UART/Manchester/1-Wire/NEC timed را با meanRun تقسیم نمی‌کند، مثل host؛ تست عددی Core و firmware. | مقایسهٔ سرتاسری تمام configها و اندازه‌گیری چرخهٔ CPU برد انجام نشده؛ تخمین UI «standalone» است نه رزرو واقعی slot. |
| LA-05 | **مهار موضعی**: UI سرشماری edge store را برای capture دارای seam صریحاً غیرفعال می‌کند (خود store هنوز API seam-aware ندارد)؛ spike census seamها را جدا می‌کند و UI آن‌ها را می‌فرستد؛ تست spike جدا. | بازپخش/سرشماری edge store چندقطعه‌ای و آزمون رکورد واقعی DMA روی برد باقی است. |
| LA-06 | **اصلاح موضعی**: شکست `ArmDecodedGate` تایمر، ingest و حالت MAXPERF تازه‌فعال‌شده را rollback می‌کند؛ guard سورس. | fault injection با UI/board اجرا نشده. |
| LA-07 | **اصلاح موضعی**: lane داده برای ۱۰ دیکودر و activity ردیف‌ها را پر می‌کند؛ assert I²C/JTAG. | `AssignUnknownRowLanes` در انتهای decode، نه قرارداد سازندهٔ `DecoderRow`، اجرا می‌شود؛ مسیرهای early return/error و همهٔ نوع ردیف‌ها با waveform واقعی آزمون نشده‌اند. |
| LA-08 | **اصلاح موضعی**: `$dumpvars` در VCD با زمان نمونهٔ آغاز capture نوشته می‌شود و متن UI هم همان محور را می‌گوید؛ تست #5000/#5001. | مشاهدهٔ فایل در viewer واقعی انجام نشده. |
| LA-09 | **اصلاح موضعی/با قرارداد**: زمان edge از `SampleIndexToTimeSeconds` می‌آید؛ `MeasureRange` در چرخه‌های کامل از rising-to-rising و در رکورد بی‌چرخه از همان قرارداد `Measure` استفاده می‌کند؛ نشانگر trigger با نرخ capture مقیاس می‌شود؛ assert full range. | پنجرهٔ ناقصِ فاقد چرخه عمداً duty را از نسبت نمونه‌ها (و frequency نامعلوم) می‌گیرد؛ UI marker روی رکوردهای segment-gap آزمایش بصری نشده. |

### یافته‌های قدیمی (LA-01..24 خطوط ۲۲۸–۱۲۵۵)

| شناسه | وضعیت در کد فعلی، و محدودیت صریح |
|---|---|
| LA-01 | **بخشی**: سطرهای Frozen *پس از* decode هر instance به ۱۶٬۳۸۴ محدود و حذف از جدول/export با شمارش هشدار داده می‌شود؛ حافظهٔ ساخت خود decoder و guideها هنوز می‌تواند قبل از clamp بزرگ شود؛ پروفایل ۵۰M نداریم. |
| LA-02 | **اصلاح موضعی**: dispatch پنل بر اساس نوع decoder است، serial framing بی‌اثر disabled و baud/bitrate جدا است؛ تست wiring/XAML، نه تعامل WPF. |
| LA-03 | **اصلاح موضعی**: slot/reset در XAML و harvest/restore گزینه‌های 1-Wire هستند؛ demo overdrive + restore session روی WPF تست نشده. |
| LA-04 | **باز**: پنجرهٔ finite/live و guard محدودند (`DecodedGateRetention`, `DecodeGateBatch`)، فریم طولانی Modbus/UART ممکن است هیچ row کاملی ندهد؛ متن «No Start» اکنون احتمال پنجرهٔ کوتاه را می‌گوید، اما اثبات coverage و redesign پنجره هنوز نیاز است. |
| LA-05 | **باز**: `FrozenGuides.OfferFrozenEvidence` هنوز سهم ثابت `MaxFrozenGuides / Jobs.Count` و ریزسقف word/bit/error دارد؛ علت omissions در مسیرهای دیگر گزارش می‌شود، اما starvation عادلانه‌سازی نشده. |
| LA-06 | **باز**: `FinishDecodedGate` از `pending.Wait(10000)` و `DrainStoppedGate` از `GetAwaiter().GetResult()` روی Stop استفاده می‌کنند؛ cancel/generation guard finite به‌تنهایی این دو را async نمی‌کند. |
| LA-07 | **بخشی**: CSV اکنون از `R` به‌جای F6 و ستون `lane` استفاده می‌کند؛ ستون instance و EndIsExclusive/اندیس صحیح سمپل و round-trip CSV نداریم؛ export فقط ردیف‌های **retained** را می‌نویسد. |
| LA-08 | **اصلاح موضعی**: انتخاب ردیف، GoToMatch و zoom capture frozen از نرخ خود capture استفاده می‌کنند؛ تست WPF با تغییر rate نمایش لازم است. |
| LA-09 | **اصلاح + تست**: NEC repeat ناقص بی‌trailing burst رد می‌شود؛ fixture مستقل با leader+4.5ms+leader اضافه شد. |
| LA-10 | **بخشی**: Manchester از عبور seam به‌عمد خودداری می‌کند (phase/byte alignment نامعلوم)، بنابراین دادهٔ بعد از seam هنوز decode نمی‌شود؛ گارد `rawStart < 0` پیش از clamp اصلاح شد؛ fixture seam/phase مستقل باز است. |
| LA-11 | **اصلاح + تست**: TDI=TDO رد می‌شود؛ guard عمومی تمام roleها در `RebuildPinMap` هنوز در همهٔ پروتکل‌ها پیاده نشده. |
| LA-12 | **اصلاح موضعی**: lane برای ده decoder گزارش تازه و activity پر می‌شود؛ همان محدودیت early-return/constructor در LA-07 تازه. |
| LA-13 | **اصلاح موضعی**: متن PS/2 در `BitGuideCoverage` با تعداد سلول رسم‌شده هماهنگ است؛ سنجش گرافیکی انجام نشده. |
| LA-14 | **باز/بخشی**: `FrozenGuides.HasExplicitDecodeError` هنوز heuristics متنی/Kind دارد و تمایز سه‌حالتهٔ error/truncation/resync در قرارداد typed overlay نیست؛ متن بعضی decoderها اصلاح شده، نه کل ماتریس. |
| LA-15 | **اصلاح + تست**: DMX تعداد *همهٔ* slotهای مازاد را هشدار می‌دهد، با fixture ۵۱۵ slot؛ فقط slot 513 به‌عنوان row خطا نگه داشته می‌شود. |
| LA-16 | **اصلاح موضعی**: Modbus RTU/ASCII و LIN stop-low حذف‌شده را می‌شمارند/هشدار می‌دهند؛ RTU fixture افزوده؛ fixtures مستقل ASCII/LIN هنوز باز است. |
| LA-17 | **بخشی + تست**: فهرست دستی DecodeEvents برای DMX/I²S/JTAG/PS2/NEC/SMBus/1-Wire گسترش یافته و مرزهای UART/SPI/DMX/1-Wire تست شده‌اند؛ انتقال `EndIsExclusive` به قرارداد خود `DecoderRow` انجام نشده و احتمال kind جاافتاده باقی است. |
| LA-18 | **اصلاح متن**: دکمهٔ self-check دامنهٔ سه decoder را نام می‌برد، نه «همه»؛ matrix همهٔ ۱۸ decoder را اجرا نمی‌کند. |
| LA-19 | **باز**: هر تغییر متن فیلتر جدول را دوبار تا سقف ردیف‌های retained مرور می‌کند؛ debounce/cancellation نشده. |
| LA-20 | **اصلاح موضعی**: SPI شمارش transaction را در seam قطع و طول نامعلوم را هشدار می‌دهد؛ fixture اختصاصی transaction دوطرف seam لازم است. |
| LA-21 | **باز/ریسک**: مالکیت merge هنوز با `Math.Floor(seconds*rate+0.5)` است؛ start/end سمپل صحیح و بدون اعشار در `DecoderRow` وجود ندارند. |
| LA-22 | **باز/latent**: قرارداد `DeepDecodePlan.Complete` در sweep segmentدار بازنگری نشده، مسیر مطرح‌شده در گزارش عملاً قابل‌دسترسی نیست؛ بی‌دلیل true فرض نشود. |
| LA-23 | **بخشی**: سقف‌های live/frozen/guide/table/export و وضعیت «retained» در UI صریح‌تر شده‌اند؛ یک قرارداد quota یکپارچه هنوز وجود ندارد. |
| LA-24 | **اصلاح متن**: صفحهٔ Activity پیشوند ۲۵۰k را از edge ledger کل رکورد جدا نام می‌برد؛ آزمون رندر WPF باز است. |

### بازتولید و حد اطمینان

- Core دستی با Roslyn/.NET Framework 4.7.2 reference assemblies کامپایل شد؛ `V14Runner.exe 'Logic analyzer & decoders'` پس از این تغییرات **798/0**؛ `Capture & session` پس از تازه‌ترین تغییرات **1351/0**. این **build واقعی WPF نیست**.
- `python -m unittest tools.DecodedGateProbe.test_live_wiring tools.DecodedGateProbe.test_v14_new_logic_wiring tools.NativeChartProbe.test_logic_integration tools.NativeChartProbe.test_frozen_decoder_guides tools.NativeChartProbe.test_v14_closure_guards -q`: پس از آخرین ویرایش guard UI **36/0**. XML XAML و tree-sitter برای code-behind بدون خطا؛ tree-sitter روی `SelfTestCases.cs` به‌علت واژهٔ C# `partial` به‌عنوان identifier خطای parser می‌دهد، با وجود موفقیت کامپایل Roslyn.
- `firmware/enf/tests/run.sh`: host عادی/ASan **776/776**، FFTA عادی/ASan **205/205** و CMSIS **208/208**. Port stub عادی **369/369**؛ port stub ASan نخست **368/369** در تست نامرتبط DAC high-rate و اجرای مجدد همان باینری **369/369**؛ نوسان را نباید موفقیت کامل پایدار خواند. برد/USB و اندازه‌گیری کارایی انجام نشده.
- Windows Core **7625/0** که کاربر برای SMP تأیید کرد **برای این اصلاحات LA نیست**. نتیجهٔ مثبت Core، Python و host C جای WPF/board/soak را نمی‌گیرد.

## دور تکمیلی به درخواست «همه رو ببند» (همان شاخه، ۲۰۲۶-۱۱-۱۶)

این بخش جدیدتر از جدول‌های بالا است؛ status قدیمی LA-04/14/19/22 و اعداد آزمون قبلی را با این بخش بخوانید. **همهٔ یافته‌ها بسته نیستند**: بستن صوری بدون build/اجرای WPF یا آزمون روی برد، خلاف معیار اثبات گزارش است.

- **قدیمی LA-04، بخش پنجرهٔ بلند:** `DecodedGateRetention.ScanFrameGuard` از نرخ/baud/framing و طول استاندارد RTU (۲۵۶ بایت) یا ASCII (۵۱۵ کاراکتر با `:` و CRLF) guard می‌سازد؛ finite و live و drain همان محاسبه را مصرف می‌کنند. اگر context بیش از ۴٬۱۹۴٬۳۰۴ نمونه شود به‌جای «No Start» مبهم، gate صریحاً رد می‌شود. `ModbusAsciiDecoder` اکنون فریم بزرگ‌تر از ۲۵۶ بایت را LRC-OK نمی‌خواند. تست محاسبه/رد و fixture ASCII بزرگ افزوده شد. **هنوز باز:** همهٔ decoderها قرارداد maximum-frame ندارند؛ throughput Live با guard بزرگ و رفتار UX روی WPF آزمون نشده؛ فریمِ غیر استاندارد یا decoder بدون طول معلوم هنوز تضمین هم‌ارزی پنجره ندارد.
- **قدیمی LA-14، بخش provenance:** `DecoderRowDiagnostic` به ردیف‌های incomplete CAN/CAN-FD/1-Wire/Modbus RTU اعمال و هنگام merge/offset/lane-assignment حفظ می‌شود. FrozenGuides برای این ردیف‌ها نقطهٔ کهربایی غیرخطا می‌کشد و ERR annotation هم‌زمان را قرمز نمی‌کند؛ assertions CAN و 1-Wire و guard منبع اضافه شد. **هنوز باز:** سایر decoderهای دارای پیام truncation/resync هنوز type نشده‌اند؛ visual/density WPF اجرا نشده و heuristic متنی باقی است.
- **قدیمی LA-19، اصلاح موضعی:** فیلتر جدول ۲۰۰ms debounce دارد، پس از Close timer خاموش می‌شود و شمارش/ساخت ۵۰۰۰ آیتم با یک pass روی ردیف‌های retained انجام می‌شود؛ guard wiring پاس. **هنوز باز:** benchmark UI واقعی و virtualisation جدول انجام نشده.
- **قدیمی LA-22، اصلاح احتیاطی:** `BuildSweep` فقط اگر از window صفر شروع کرده و همهٔ windowهای رکورد را گرفته باشد `Complete` است؛ آزمون sweep segmentدار از میانه اضافه شد. ادعای شکست runtime گزارش برای مسیر قبلی همچنان latent است.
- **قدیمی LA-01/05/06/07/10/11/17/21/23 و تازه LA-01/03/05:** محدودیت‌های جدول‌های بالا باقی‌اند. به‌خصوص سقف Frozen پس از تولید اعمال می‌شود، `FinishDecodedGate` هنوز synchronous Wait/Drain دارد، سهمیهٔ Frozen هنوز سهم ثابت دارد و قرارداد سمپل صحیح/EndIsExclusive هنوز در سازندهٔ همهٔ DecoderRowها نیست. این‌ها را با تغییر متن «closed» نکردیم.

آزمون پس از تغییرات این دور: Roslyn Core موفق؛ `Logic analyzer & decoders` **801/0** و `Capture & session` **1351/0**؛ پنج ماژول Python wiring/chart **39/0**؛ XML XAML و parsing فایل‌های code-behind بدون خطا، `git diff --check` موفق. **این‌ها build/اجرای WPF یا تست برد نیستند.** آزمون host C از دور پیشین 776/776 و نوسان port-stub sanitizer همان‌طور که بالاتر آمده است.
