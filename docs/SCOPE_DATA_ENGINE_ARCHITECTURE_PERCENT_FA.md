# گزارش درصد معماری موتور دادهٔ اسیلوسکوپ

## نتیجه و محدوده

**درصد دقیق معماری کل موتور قدیم، مشترک و جدید هنوز تعیین نشده است.** گراف کامل همهٔ مسیرها و مرزهای سخت‌افزاری/نرم‌افزاری استخراج و طبقه‌بندی نشده؛ نتیجهٔ زیر را نباید به‌عنوان پاسخ کامل یا درصد مهاجرت کل اسیلوسکوپ استفاده کرد.

برای آنکه یک نتیجهٔ عددی مشخص، قابل رسیدگی و غیرساختگی داشته باشیم، در این راند یک **شاخص محدود از ۱۸ نقطهٔ منتخب گراف** برای مقایسهٔ دو مسیر rolling واقعی در سورس تعریف و حساب شد. هر نقطه یک وزن مساوی دارد، چه یک تابع کوچک باشد چه یک کلاس؛ بنابراین این شاخص به انتخاب و دانه‌بندی نقاط حساس است و **نسبت حجم کد، زمان اجرا، نمونه‌ها، تعداد قابلیت‌ها یا پیشرفت مهاجرت نیست**. از ۱۸ نقطه، چهار نقطه فقط در شاخهٔ قدیم انتخاب‌شده، نه نقطه دارای نقش/نام در هر دو شاخه، و پنج نقطه فقط در شاخهٔ جدید انتخاب‌شده‌اند:

| سهم | تعداد/مخرج | درصد دقیق به دو رقم اعشار |
|---|---:|---:|
| قدیم در این مقایسه | ۴ / ۱۸ | **۲۲٫۲۲٪** |
| مشترک در این مقایسه | ۹ / ۱۸ | **۵۰٫۰۰٪** |
| جدید در این مقایسه | ۵ / ۱۸ | **۲۷٫۷۸٪** |

مقدار دقیق کسری به‌ترتیب `2/9`, `1/2`, `5/18` است؛ دو مقدار نخست و آخر در جدول گرد شده‌اند. این‌ها درصدهای معماری **کل** نیستند؛ در دامنهٔ ناقص، تغییر انتخاب نقاط حتی بدون تغییر برنامه می‌تواند درصد را تغییر دهد. این جدول برای پاسخ به خواستهٔ اصلی کافی نیست و نباید برای آن استفاده شود.

## تعریف دو شاخه و معنای دسته‌ها

- **قدیم انتخاب‌شده:** نسخهٔ تاریخی `b7ff6f7856aeb7dfef70477a0e1e53320c98b344`، مسیر برد STM32 روی rolling با `OCSFFT_PLANAR_LIVE=0`، حالت RAW و مسیر mirror، بدون shadow planar. این نسخه در حالت پیش‌فرض نیز planar داشته است؛ همهٔ baseline را «قدیمی» نمی‌خوانیم.
- **جدید انتخاب‌شده:** snapshot سورس `c006371`، مسیر برد مشترک‌کلاک، rolling RAW، Sample و بدون decimation، با شرایط لازم برای نمایش direct planar و session سالم. این مقایسه استاتیک است؛ اجرای این دو configuration روی برد، تأیید firmware نصب‌شده و زمان‌بندی واقعی اندازه‌گیری نشده‌اند.
- **مشترک:** یک نقش/نماد منتخب در هر دو شاخه وجود دارد و در گراف انتخابی استفاده می‌شود. به معنی یکسان بودن متن کد بین دو commit، انحصار این نماد به این دو شاخه یا برابر بودن عملکرد نیست؛ برای مثال implementation نمایش تغییر کرده است.
- **قدیم/جدید:** عضویت در این دو شاخهٔ انتخاب‌شده است، نه ادعای انحصار در همهٔ وضعیت‌ها یا قضاوت از روی نام، تاریخ commit یا فرمت wire. `ProcessAcquiredChunk` هنوز در سورس فعلی برای مسیرهای nonplanar وجود دارد، و بعضی اجزای planar از قبل در baseline نیز وجود داشته‌اند.

## گراف‌های منتخب، از ورودی تا نمایش

```text
مشترکِ دو سناریو، در snapshot مربوط به هرکدام:
  ADC / DMA -> port_engine_status64 -> ENF_Poll -> ENF_StreamDataBatch
  -> port_stream_send -> UDP ReceiveLoop -> DispatchLoop
  -> OnDatagramCore / parser -> EmitFrameCore
                                  |
قدیم انتخاب‌شده:                 +-> DataAvailable -> DeviceStreamSource.OnFrame
                                      -> StreamPump / PumpedSampleSource
                                      -> RunDrainTick -> ProcessAcquiredChunk
                                      -> mirror -> NativeScopeChart.RenderPlot

جدید انتخاب‌شده:                 +-> PlanarDataAvailable -> PlanarLiveSession.OnPlanarFrameAvailable
                                      -> PlanarAcquisitionStore.AppendFrameGroupCore
                                      -> WritePlanesAndPyramidsLocked -> store/pyramid
                                      -> PlanarDisplayFrameBuilder.TryBuildWithProcessing
                                      -> TryRenderDirectPlanarWindow
                                      -> NativeScopeChart.RenderPlot
```

این گراف، نمایش سادهٔ مسیر اصلی است نه فراخوانی هم‌زمان یا مستقیمِ هر دو جعبه؛ ارسال و دریافت async، thread و شرط دارند. لایه‌های ADC/DMA، کنترل Start، parser داخلی، واسط event، زمان‌بندی و mirror در نمودار برای فهم مسیر آمده‌اند ولی همه جزو ۱۸ anchor انتخابی نیستند. بنابراین جدول لزوماً یک شمارش کامل از همهٔ گره‌های همین نمودار هم نیست. فهرست کامل ۱۸ مورد شمارش‌شده، نام، فایل، خط و SHA-256 **هر فایل در هر snapshot** در `SCOPE_ROLLING_PATH_ANCHORS.csv` است.

شواهد اتصال مهم: در baseline، `OscilloscopeWindow.xaml.cs:11490–11547` انتخاب env و ساخت `DeviceStreamSource` با `null` را نشان می‌دهد؛ `DeviceStreamSource.cs:144–149` اتصال `DataAvailable` را و `OscilloscopeWindow.xaml.cs:12076–12125` ساخت pump و staging را نشان می‌دهد. در snapshot جدید، `OscilloscopeWindow.xaml.cs:12311–12354` ساخت session/source، `PlanarLiveSession.cs:113,322–364` اشتراک و append، `PlanarAcquisitionStore.cs:495–643` ورود به storage، و `OscilloscopeWindow.xaml.cs:17471,17646,17770` ساخت/تحویل فریم مستقیم را نشان می‌دهند. `RunDrainTick` در snapshot جدید با شرط RAW سالم، sourceهای planar را در شاخهٔ drain قدیم وارد نمی‌کند (`:14722–14773`)؛ این چیزی دربارهٔ سایر حالت‌ها ثابت نمی‌کند.

## بازتولید و حدود شاهد

از root مخزن با Git و Python 3:

```sh
python3 tools/scope_architecture_anchor_report.py
python3 tools/scope_architecture_anchor_report.py --csv > /tmp/rolling-anchors.csv
cmp /tmp/rolling-anchors.csv docs/SCOPE_ROLLING_PATH_ANCHORS.csv
```

برنامه snapshotها را از Git می‌خواند، برای هر نقش انتخابی محل نماد و hash فایل را استخراج می‌کند و چند اتصال کلیدی را با وجود رشته‌های سورس کنترل می‌کند. این کنترل خودکار **اثبات گراف فراخوانی، پوشش کامل یا اجرای runtime نیست**؛ انتخاب نقاط و تفسیر یال‌ها دستی‌اند. فایل CSV ثبت‌شده خروجی آن است. بازتولید به وجود هر دو commit در Git نیاز دارد.

## چه چیزهایی برای درصد کل باقی است؟

سناریوهای triggered edge/advanced/auto/single/segmented، non-RAW، حالت‌های acquisition/decimation، measurement، math، FFT/STFT، persistence و XY، recorder، logger، SCPI، load/export و fault/stop/restart در این مخرج ۱۸تایی نیستند. زنجیرهٔ کامل board از clock و IRQ/HAL/linker تا شبکه و دستگاه فیزیکی نیز در این جدول پوشش ندارد. اتصال‌های پویا و وابستگی‌های مشترک تا نقطهٔ ثابت و بازه‌های کد باید استخراج و بازبینی شوند؛ موجودی ۷۶ فایل `SCOPE_ENGINE_CANDIDATE_INVENTORY.csv` هم فقط نامزد است.

برای سه درصد دقیق **کل معماری** باید ابتدا گراف کامل و دفتر پوشش، با یک سطح دانه‌بندی ثابت و تعریف صریح common/old/new/unknown، کامل و داوری شود؛ سپس از همان مخرج منجمد، تعداد هر دسته و نقاط نامعلوم اعلام شوند. درصد فعالیت واقعی علاوه بر آن نیازمند instrumentation هم‌واحد برای هر stage، سناریو و run روی Windows و برد است؛ درصد نقاط گراف را نمی‌توان به آن تبدیل کرد. تا پایان این کار، عدد کل قدیم/مشترک/جدید را نمی‌توان با قطعیت اعلام کرد.
