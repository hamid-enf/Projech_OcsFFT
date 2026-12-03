# دیباگ مسیر داده تا نمودار — Report3، trace 397–401

این گزارش دربارهٔ `Report3.txt` commit `3adeda3` با SHA-256 `5da18c1db6a2edde73ba09dc1ae0e0cebc99dcf9ed5c2d1abbb9c8f2cf2899aa` است. هدف تعیین مرز هر مشاهده، آزمایش مسیر واقعیِ قابل‌اجرا و ثبت باگ‌های پیدا شده است؛ نه ادعای اثبات صحت همهٔ modeها، همهٔ پیکسل‌ها یا سخت‌افزار.

## مسیر واقعی و شواهد

| مرحله | کد و کار | شاهد و محدودیت |
|---|---|---|
| ADC → DMA → stage | `firmware/enf/enf_stm32_port.c:port_engine_status64`, `adc_stage_mdma_reap`؛ برای هر ADC cursor محاسبه و تقاطع بازهٔ قابل‌خواندن تعیین می‌شود. | در 397 برد اختلاف بزرگ cursorها، نبود ناحیهٔ مشترک، `produced=20477341 sent=1327770 dropped=dma_overrun=19149571` گزارش کرد. **باگ شمارش TC زیر می‌تواند خودِ این اعداد را آلوده کند**؛ آن‌ها به‌تنهایی اثبات تعداد واقعی conversion ازدست‌رفته نیستند. |
| stage → بسته‌بندی و ارسال | `firmware/enf/enf_device.c:ENF_Poll`, `enf_stream.c:ENF_StreamDataBatch`؛ min cursor سرعت مشترک را محدود می‌کند، loss روی grid مشترک حساب می‌شود. | در 397 خروجی میزبان تا 1,327,770 نمونه/channel پیش رفته و بعد راکد مانده است. `boardCapacityStop=False`؛ این رخداد را به capacity-stop نسبت نمی‌دهیم. |
| UDP → ترتیب و decode | `EnfDevice.ReliableUdp.cs:OnOrderedSessionDatagram`, `EnfDevice.cs:OnDatagramCore`, `EnfProtocol.cs`؛ replay و parser و تخمین index. | در 397 `qdrop=0`, dseq gap صفر و replay `0/0/0`؛ این‌ها عدم loss پیش از ارسال را اثبات نمی‌کنند. سایر اجراها replay فعال و بدون failure ثبت‌شده داشتند. |
| decode → frame → store | `EnfDevice.EmitFrameCore` کدها و calibration map را به `PlanarDataAvailable` می‌دهد؛ `PlanarLiveSession.OnPlanarFrameAvailable` و `PlanarAcquisitionStore.AppendFrameGroupCore` اعتبار، ترتیب و grid را بررسی می‌کنند. | 397: `FrameAccepted=5508` و frontier نهایی `1327770`، reject و fault صفر؛ توقف frontier با توقف ارسال سازگار است، نه اثبات علت آن. trace نمونه‌برداری و غیراتمی است. |
| store → شاخهٔ rolling | `PlanarDisplayFrameBuilder.TryBuildWithProcessing` داده را با map و mode به point یا bucket تبدیل می‌کند؛ worker در `PlanarFrameWorkerLoop` می‌سازد. | 397: 3964 فریم ساخته، 638 اعمال؛ آخرین بازهٔ ساخته‌شده `1327169..1327770` (انتهای انحصاری)، مسیر RawPoints. این شمارنده‌ها دادهٔ ADC جدید یا پیکسل نیستند. |
| worker → UI → chart | `TryRenderDirectPlanarWindow`، سپس `NativeScopeChart.TryApplyDirectPlanarStandaloneFrame` و رسم native؛ دادهٔ chart به مختصات division تبدیل و gapها جدا می‌شوند. | نقص مالکیت triple-buffer و نرخ بالای ساخت در پایین؛ trace قبلی بازهٔ واقعی فریم اعمال‌شده را جداگانه ثبت نمی‌کرد. |
| شاخهٔ triggered | `PlanarAdvancedTriggerRunner` / scanner → `TriggerLoop` → `ApplyChannelFrontEnd` → `DisplayLatestTriggered`. | AC re-arm در `TriggerLoop` عمداً 40ms مکث می‌کند و `FeedPacedRearm` نمونه‌ها را برای حفظ وضعیت trigger می‌خواند، ولی تصمیم‌های دیده‌شده در این بازه را capture نمی‌کند. شمارنده‌های 399/400 **loss ADC نیستند**؛ این blind-to-capture behavior یک محدودیت واقعی طراحی است، نه صرفاً یک عدد نامفهوم. در این تغییر بازطراحی نشده. |
| اندازه‌گیری، archive و بقیهٔ مصرف‌کنندگان | `PlanarFastMetricsFeed`, taps، deep recorder و RAW archive مسیرهای جدا از نمایش‌اند. | `unavailable(snapshot)` در 398 از diagnostic raw retained آمده، نه transition cache زنده. همان snapshot برای همهٔ کانال‌ها استفاده و retention برای هر خواندن کنترل می‌شود؛ eviction هم‌زمان ممکن است اما علت قطعی نیست. |

## یافتهٔ F1 — باگ قابل بازتولید firmware، هنوز رفع نشده

در `port_engine_status64`، `adc_tc_laps[i]` قبل از خواندن NDTR گرفته می‌شود و اختلاف TC با اختلاف موقعیت حلقه ترکیب می‌شود. رخداد محتمل از نظر ترتیب زمانی:

1. موقعیت قبلی 16380؛ سخت‌افزار NDTR را reload می‌کند و poll موقعیت 2 را می‌بیند، در حالی که ISR مربوط به همان wrap هنوز اجرا نشده است. cursor به 16386 می‌رسد.
2. ISR همان TC را ثبت می‌کند؛ poll بعدی موقعیت 3 را می‌بیند. فرمول جاری `pos >= prev_pos`، TC دیررس را یک دور **جدید** حساب می‌کند؛ cursor به 32771 می‌رسد نه 16387.
3. اگر این اتفاق روی یکی از کانال‌های هم‌زمان تکرار شود، oldest یک کانال از cursor بقیه جلو می‌افتد؛ `ENF_Poll` دادهٔ مشترک را lost حساب می‌کند و ممکن است بازهٔ قابل ارسال از بین برود.

این توالی با خود کد STM32 port تحت fake HAL بازتولید شد: یک کانال `16380 → 16386 → 32771`, `lost=1`؛ در ۷۰ wrap هماهنگ سه کانال، cursorها `2293763/1146883/1146883` و بیشینهٔ loss گزارش‌شده `1130497` شدند، در حالی که موقعیت‌های fake سه DMA عمداً مساوی حرکت کردند. خروجی کامل command: `bash firmware/enf/tests/repro_adc_delayed_tc.sh`؛ این **regression عمداً جدا از suite سبز است و فعلاً exit 1 می‌دهد**. Fake HAL ترتیب را تزریق می‌کند، زمان‌بندی IRQ واقعی را شبیه‌سازی نمی‌کند. hook TC در این repo اختیاری و در Cube پروژهٔ برد باید سیم‌کشی شود؛ از لاگ موجود نه سیم‌کشی واقعی و نه این interleaving مشخص است. بنابراین F1 یک باگ اثبات‌شده و یک نامزد جدی برای 397 است، **نه اثبات علت همان run**.

این راند عمداً تغییر الگوریتم cursor firmware نداده است. صرفاً کم کردن یک TC دیررس بدون قرارداد دقیق IRQ کافی نیست: اگر callback واقعاً حذف/coalesce شود یا فاصلهٔ poll از چند دور بیشتر شود، همان شکل مشاهده می‌تواند مربوط به دورهای واقعی تازه باشد؛ اشتباه در جهت دیگر loss واقعی را پنهان می‌کند. اصلاح ایمن به همگام‌سازی snapshot NDTR/TC و قرارداد callback/flag برد، تعیین رفتار ابهام (fail-closed به جای اختراع continuity)، پوشش MDMA deferred و wrap چندگانه و تأیید روی firmware واقعی نیاز دارد. مسئله باز است و repro باید بعد از اصلاح سبز شود.

## یافتهٔ F2 — race و ownership در مسیر نمایش مستقیم، اصلاح شد

UI قبلاً ابتدا ready index را می‌خواند، سپس بدون lock آن را به عنوان slot در حال خواندن اعلام می‌کرد. worker می‌توانست بین این دو عمل فریم جدیدی publish کند و slot قبلی را برای نوشتن انتخاب کند؛ UI هم‌زمان همان arrays mutable را به chart می‌داد. علاوه بر آن، worker بازنشسته و run جدید pool مشترک داشتند و مقایسهٔ صرف index امکان ABA داشت. این یک interleaving اثبات‌شده از کد است، نه مدرک اینکه 397 به دلیل آن رخ داده.

`PlanarFrameExchange<T>` اکنون خواندن index و pin را اتمی می‌کند؛ writer slot آماده یا pinned را نمی‌نویسد، هر run exchange/slots مستقل دارد، و revision به جای index برای تازگی بررسی می‌شود. انتشار worker منقضی به exchange run جدید ممکن نیست. تست deterministic و concurrent روی کلاس واقعی PASS؛ guard سیم‌کشی فقط ساختاری است و WPF runtime در این محیط اجرا نشده.

## یافتهٔ F3 — تولید بیش از حد فریم نمایش، اصلاح شد

در trace 398 تعداد `DisplayBuilt=474096` در حدود 59.9s است، در برابر `DisplayApplied=3760`؛ حدود 126 ساخت برای هر اعمال (تقریباً 7900 build/s در برابر 63 apply/s). در 401 نیز 106063 در برابر 714 است. این‌ها شمارندهٔ فریم‌اند، نه نمونه و نه اندازه‌گیری مستقیم CPU. worker قبلاً با هر frame ورودی بیدار می‌شد و بدون سقف، ساخت گران را تکرار می‌کرد. اکنون تلاش‌های ساخت با فاصلهٔ حداقل حدود 16ms coalesce می‌شوند؛ ingest، store و trigger throttle یا حذف نمی‌شوند. این کاهش کار برنامه را هدف می‌گیرد، ولی از لاگ نمی‌توان آن را علت قطعی freeze یا مشکل برد دانست. رفتار واقعی latency و draw باید در Windows اندازه‌گیری شود.

## یافتهٔ F4 — ردیابی انتهای نمایش و بازه، اصلاح شد

پیش از این slot مقادیر `firstValid/published` را از خواندن bounds قبل از build نگه می‌داشت، در حالی که builder می‌توانست snapshot جدیدتری گرفته باشد. اکنون از snapshot خود builder استفاده می‌شود و `DisplayAppliedRange=first,endExclusive,count` اضافه شده است. این مقدار محدوده‌ای را که به chart تحویل شد نشان می‌دهد، نه محتوای پیکسل یا تأیید continuity. امکان مقایسه با `DisplayBuilt` و `FrameAccepted` را بهتر می‌کند؛ trace غیراتمی و event ring محدود می‌مانند.

## تست‌های انجام‌شده

- در fake-board واقعی Transport، بایت‌های UDP کالیبره‌شدهٔ 8/16-bit تا نقاط `PlanarDisplayFrameBuilder` و ترتیب و زمان‌ها PASS؛ replay موفق دو کانال تا نقاط display صحیح و replay ناموفق تا NaNهای gap هر دو کانال PASS. این‌ها hardware، socket واقعی و WPF renderer را پوشش نمی‌دهند.
- تست جدید App برای store → builder → `NativeScopeChart` شامل scale و عدم interpolation از روی gap اضافه شده، اما روی Linux قابل اجرای WPF نیست و **هنوز PASS ادعا نمی‌شود**. تست chart با Core واقعی و chart stub به‌صورت isolated کامپایل شده است؛ این semantic build کل App یا اجرای chart نیست. همین‌طور App exchange wiring در build واقعی Windows هنوز باید تأیید شود.
- تست‌های exchange روی کلاس واقعی به‌صورت جداگانه PASS، شامل pin، دو publish هنگام read، ABA، run قدیمی/جدید و concurrent stress. قوانین pacing نیز جداگانه تست شدند.
- focused Core/Transport با سازگاری‌های scratch و stub serial: `1547/0`، 240 مورد Core skipped؛ این WPF یا .NET 10 نیست. Parser پنج فایل تغییرکرده صفر خطای نحوی، guardهای منتخب PASS. firmware host `827/827`، FFTA `205/205` و CMSIS `208/208`، port stub `412/412` و MDMA fake HAL `79/79` (عادی و sanitizer) PASS؛ برد واقعی نیستند. تست F1 جداگانه عمداً FAIL است.

## کار باقی‌مانده و آزمون مشخص

اصلاح ایمن F1 و اثباتش روی برد، اصلاح/تغییر contract AC re-arm، بررسی full WPF chart/pixels، snapshot 398 و PG-1، و بررسی سایر modeها، نرخ‌ها، تنظیمات و بقیهٔ مصرف‌کنندگان بازند. هیچ نتیجه‌ای اثبات ممیزی کامل همهٔ pipelineها یا lossless نیست.

در Windows پس از دریافت commit: `dotnet build .\\OcsFFT.sln -c Release` و اجرای App و هر دو self-test. با trace فعال (`$env:OCSFFT_SCOPE_TRACE='1'`) آزمون rolling سه کانال را اجرا کنید و مقادیر `DisplayBuilt`, `DisplayApplied`, `DisplayAppliedRange`, fps و لگ را با همین تنظیمات مقایسه کنید. این commit firmware الگوریتم را اصلاح نکرده؛ برای تشخیص F1 باید نسخه و hook واقعی Cube و ترتیب IRQ/NDTR در آن برد بررسی شود، نه اینکه صرفاً build برنامه را تکرار کنیم.
