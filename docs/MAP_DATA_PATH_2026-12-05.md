# نقشهٔ مسیر داده و ممیزی lock-order — ۲۰۲۶-۱۲-۰۵

## دامنه و مبنا

این گزارش مسیر استاتیکِ دادهٔ آنالوگ را از نمونه‌برداری firmware تا نصب هندسه در chart دنبال می‌کند و مسیرهای ثبت/تحلیل جانبی را نیز مشخص می‌کند. مبنا، checkout شاخهٔ `arena/b93e0672-projech-ocsfft` در commit `a3c733329278e30637325550ff1c1104279abe3b` است. این سند بررسی کد است؛ اجرای واقعی برد، آزمون هم‌زمانی یا اثبات رسمی نبود deadlock نیست.

پیوست خام کاربر با نام `ocsfft-2026-12-05.log` اکنون دریافت و بررسی شد (۱۳۶۸ خط، ۷٬۰۲۹٬۷۹۷ بایت). یافته‌های runtime در بخش جداگانه آمده‌اند تا از ممیزی استاتیک تفکیک شوند. خود log به مخزن کپی نشده است. این فایل telemetry و probeهای محدود است، نه deep recording؛ در هر ۹ session ثبت عمیق خام خاموش بوده است.

## خلاصهٔ اجرایی

- مسیر اصلی RAW چنین است: **ADC/DMA و stage در STM32 → `ENF_Poll` و packer → callback ارسال UDP → صف bounded دریافت میزبان → مرتب‌سازی/parse و ساخت `PendingFrame` → صف خروجی فریم → `EmitFrame` و callback هم‌زمان planar → `PlanarLiveSession` و `PlanarAcquisitionStore` → worker ساخت display frame → handoff سه‌slot → apply روی UI → `NativeScopeChart.RenderPlot` / `RenderOverview`**.
- نمایش مستقیم planar فقط در حالت‌های واجد شرایط فعال می‌شود (از جمله rolling RAW و وضعیت سالم session/store). در غیر این صورت مسیر drain/mirror و `RenderStreamWindow` fallback است. ثبت، FFT و measurement مسیرهای مصرفی جداگانه دارند؛ «فریم نصب‌شده در chart» معادل اجرای همهٔ آن‌ها نیست.
- لاگ پیوست‌شده ۹ session (`trace_id=397..405`) در حالت rolling، سه کانال، RAW/LEGACY، ۳ MS/s را نشان می‌دهد. هشت session با `unverified-no-known-gaps` پایان یافته‌اند؛ session 398 به‌علت عبور از پنجرهٔ reorder میزبان خودکار متوقف شده و ۴۹۳٬۲۷۱ sample-index در هر کانال به‌صورت gap ثبت شده است.
- در trace 398، شمارنده‌های ADC/DMA firmware خطایی گزارش نمی‌کنند و صف ingress برنامه هم drop ثبت نکرده. telemetry رابط Ethernet میزبان `disc` غیرصفر دارد، پس افت در مسیر interface/IP میزبان مظنون جدی‌تری است؛ اما adapter به‌صورت heuristic انتخاب شده و counter همهٔ ترافیک رابط را می‌بیند، بنابراین علت فیزیکی هنوز قطعی نیست.
- ممیزی هدفمند chart اکنون ترتیب قفل‌های مورد سؤال را نشان می‌دهد: `SetLineClockDomain` تنها محل گرفتن `_clockDomainGate` است و آن را پیش از یک `_mirrorGates[line]` می‌گیرد؛ مسیرهای mirror به ترتیب معکوس به `_clockDomainGate` برنمی‌گردند. جاهایی که چند mirror را هم‌زمان می‌گیرند ترتیب شاخص صعودی دارند و در پایان نزولی آزاد می‌کنند. در `RenderPlot` و `RenderOverview`، snapshot محور زمان در صورت نیاز از داخل قفل mirror خوانده می‌شود (`mirror → SharedTimeAxis`)، نه برعکس.
- این مشاهدات deadlock را در کل برنامه رد نمی‌کنند. به‌ویژه callbackهای ثبت‌کننده‌ها، UI dispatcher، چرخهٔ عمر session و همهٔ شاخه‌های `EnfDevice` در آزمون runtime این نوبت بررسی نشده‌اند.
- پس از افزودن تحلیل لاگ، `git diff --check` بدون خطا و `python3 tools/gate_preflight.py` سبز شد (۱۵۷ assertion؛ stampها سازگار و HEAD مطابق origin). build .NET و آزمون‌های firmware اجرا نشدند؛ SDK دات‌نت در محیط موجود نیست.

## نمودار مسیر

```text
ADC DMA rings (و در صورت نیاز adc_stage / MDMA)
  → ENF_Poll: frontier/loss و batchهای محدود
  → ENF_StreamDataBatch: ENFS { SID, dseq, timestamp, sample index, channel chunks }
  → port_stream_send / lwIP UDP
  → UdpDatagramSource.ReceiveLoop (pin + copy به صف 4096تایی)
  → DispatchLoop (callback خارج از _dispatchGate)
  → EnfDevice.OnOrderedSessionDatagram / OnDatagramCore (_gate)
  → PendingFrame و FrameOutputBatch
  → صف FrameOutput (تا 32768 مورد، سقف payload تجمیعی 64 MiB)
  → FrameOutputLoop → EmitFrameCore
       ├─ PlanarDataAvailable → PlanarLiveSession.OnPlanarFrameAvailable
       │    → PlanarAcquisitionStore.Append* → صفحات + pyramid + time axis + gaps
       │    → recorders / taps و سیگنال بیدارباش worker نمایش
       ├─ RawAdcAvailable (RAW archive، در صورت ثبت‌نام)
       └─ legacy DeviceData handlers (تبدیل/مسیر قدیمی، اگر ثبت‌نام شده)

نمایش مستقیم، اگر واجد شرایط:
  Store snapshot → PlanarDisplayFrameBuilder در worker
  → PlanarFrameExchange سه‌slot → acquire/pin در UI
  → TryApplyDirectPlanarStandaloneFrame → chart-owned point/bucket arrays
  → RenderPlot → trace WriteableBitmap
  → RenderOverview: direct overview یا fold از mirror

نمایش fallback:
  PlanarChannelStreamSource → drain از Store → processing/measurements
  → FeedStreamMirrorWithGroupCentre → NativeScopeChart mirror
  → RenderStreamWindow / RenderPlot و RenderOverview
```

## مراحل و مرزهای داده

### ۱. نمونه‌برداری و تولید در firmware

- `firmware/enf/enf_stm32_port.c:2729-2792` کپی بلوکی RAW را از حلقهٔ نمونه انجام می‌دهد؛ خروجی برحسب رزولوشن به کدهای wire تبدیل می‌شود.
- `port_engine_sample_raw_block` (`firmware/enf/enf_stm32_port.c:2810-2877`) اجازهٔ خواندن مستقیم از D2 DMA ring را فقط با شرط‌های headroom، cursor/TC و guard زمانی می‌دهد. پس از خواندن، وضعیت دوباره بررسی می‌شود؛ اگر guard پس‌نگر رد شود، داده از `adc_stage` دوباره کپی می‌شود. خود کد هم guard را محافظه‌کارانه می‌داند، نه اثبات عملکرد بی‌نقص ADC/DMA.
- `ENF_Poll` (`firmware/enf/enf_device.c:146` و به‌ویژه `:285-323`) frontier تولیدشده/از‌دست‌رفته را می‌خواند، batch را به `ENF_StreamDataBatch` می‌دهد و حداکثر سه batch اضافه را تا guard زمانی ۱۵۰۰ µs، با حداقل ۵۱۲ sample pending، امتحان می‌کند. هر batch همچنان به حد `ENF_POLL_BATCH_MAX` مقید است؛ این فرصت اضافه ضمانت ظرفیت لینک نیست.
- `ENF_StreamDataBatch` (`firmware/enf/enf_stream.c:621-750`) chunkهای کانال‌های انتخاب‌شده را با SID، `dseq`، timestamp و sample index می‌سازد؛ در RAW می‌تواند callback بلوکی port را به‌کار گیرد، و در حالت‌های دیگر پنجره‌های transfer را pack می‌کند. incomplete tail در بعضی حالت‌ها نگه داشته می‌شود؛ در مسیرهای خطا/overflow شمارنده‌ها و رفتار نگه‌داشتن یا رد کردن داده باید از همان شاخه خوانده شوند.
- `enf_tx` (`firmware/enf/enf_stream.c:114-138`) replay cache را فقط پس از آن به‌روزرسانی می‌کند که `stream_send` موفق برگشته باشد. در `port_stream_send` (`firmware/enf/enf_stm32_port.c:682-730`)، کمبود TX descriptor می‌تواند bulk stream را سریع رد کند؛ control path حداکثر ۳۵۰ µs منتظر می‌ماند. بنابراین `sent`/goodput firmware به معنی دریافت datagram توسط میزبان نیست.
- `port_engine_status64_bounded` در `firmware/enf/enf_stm32_port.c:2454` و مسیرهای MDMA/stage اطراف آن، frontierهای قابل‌انتشار و فاصلهٔ channelها را محافظت می‌کنند؛ این شمارنده‌ها به‌تنهایی دریافت یا پردازش host را اثبات نمی‌کنند.

### ۲. دریافت UDP و parse در میزبان

- `UdpDatagramSource` در `OcsFFT_Solution/src/OcsFFT.Transport/EnfDevice.cs:101-130` دو worker دارد: socket receive و dispatcher. `ReceiveLoop` sender را با IP pin بررسی می‌کند و فقط datagramهای پذیرفته‌شده را به slotهای preallocated کپی می‌کند (`:792` به بعد؛ enqueue در `:636-676`). ظرفیت پیش‌فرض صف ۴۰۹۶ datagram است (`:103-118`). صف پر، datagram بیش‌ازحد یا shutdown باعث رد و شمارش می‌شود؛ این صف losslessِ نامحدود نیست.
- `DispatchLoop` (`EnfDevice.cs:701` به بعد) slot را زیر `_dispatchGate` انتخاب می‌کند، سپس callbackها را **پس از خروج از آن قفل** اجرا می‌کند. slot تا پایان callbackها محفوظ می‌ماند. این جداسازی باعث می‌شود lock صف در طول parse/مصرف‌کننده نگه داشته نشود؛ بااین‌حال کندشدن مصرف‌کننده می‌تواند صف را پر کند.
- در صورت recovery فعال، `OnOrderedSessionDatagram` در `EnfDevice.ReliableUdp.cs:215-300` gapهای `dseq` را تا پنجرهٔ میزبان ۸۱۹۲ datagram مرتب/نگه می‌دارد (`:94-100`). درخواست replay یا ack به‌تنهایی اثبات نمی‌کند copy UDP برگشته و پذیرفته شده است؛ اگر datagram در دسترس نباشد recovery abandon می‌شود و محور به‌عنوان estimated علامت می‌خورد (`:421-481`). سیاست replay، RAW/observer و `Auto` در `EnfDevice.cs:2842-2852` تعیین می‌شود؛ پشتیبانی firmware/برد شرط است.
- `OnDatagramCore` (`EnfDevice.cs:4179` به بعد) parser و ledger را زیر `_gate` اجرا می‌کند. بعد از parse، دادهٔ معتبرِ session به `PendingFrame` با index و وضعیت تخمینی ساخته می‌شود (`:4584-4635`). gapهای قابل‌استنتاج به محور wire وارد می‌شوند؛ اگر index قابل‌نمایش نباشد یا continuity نامطمئن شود، کد به‌جای ادعای axis دقیق، وضعیت estimated/fault را ثبت می‌کند.
- پس از خروج از `_gate`، batch خروجی ساخته و به `DeliverFrameOutputBatch` سپرده می‌شود. برای منبع UDP، `EnfDevice` صف خروجی را فعال می‌کند (`:1172-1201`)، با حداکثر ۳۲۷۶۸ node و ۶۴ MiB payload تجمیعی (`:942-959`). worker آن صف callbackها را بعد از آزادکردن `_frameOutputGate` اجرا می‌کند (`:3944` به بعد). پرشدن صف می‌تواند parser-dispatch را معطل کند؛ این فقط تأخیر را جابه‌جا می‌کند و تضمین عدم‌افت نیست.

### ۳. تبدیل فریم و ورود به store

- `EmitFrameCore` (`EnfDevice.cs:5073` به بعد) از `PendingFrame` گروه کانال planar می‌سازد و map کالیبراسیون را به‌صورت affine همراه فریم می‌دهد (`:5185-5196`). در transfer نوع SUM، ورودی planar به `Float64` میانگین/مقدار engineering تبدیل شده است (`:5201` به بعد)؛ این مسیر معادل نگهداری کدهای خام هر sample نیست. RAW archive callback جداست و فقط در شاخهٔ RAW فعال می‌شود.
- `PlanarDataAvailable` callbackها به‌ترتیب و **هم‌زمان** در همان `EmitFrameCore` فراخوانی می‌شوند (`EnfDevice.cs:1524-1535`, `:5260-5293`؛ رخداد خارج از `_gate` parser). callback planar خطاها را جدا ثبت می‌کند، اما زمان‌بر بودن callback همچنان زمان worker خروجی را مصرف می‌کند.
- `PlanarLiveSession` از قبل از START به رخداد subscribe می‌شود (`PlanarLiveSession.cs:106-118`). `OnPlanarFrameAvailable` زیر `_ingestGate` گروه را اعتبارسنجی می‌کند، سپس `AppendFrameGroup`/`AppendNormalizedByteFrame` را فراخوانی می‌کند و در ادامه recorders را forward و worker فریم را بیدار می‌کند (`:397-494`). forwarding recorder نیز در همان callback/ناحیهٔ قفل انجام می‌شود (`:497-590`). پس تأخیر recorder می‌تواند به frame-output و سپس UDP dispatch backpressure منتقل شود؛ اثر واقعی آن در این ممیزی اندازه‌گیری نشده است.
- `PlanarAcquisitionStore.AppendFrameGroupCore` (`PlanarAcquisitionStore.cs:495-680`) زیر `_writeGate` gap/rate/calibration را اعمال می‌کند، page و pyramid را می‌نویسد و در پایان `PublishedG` را منتشر می‌کند (`:650-680`). خواندن snapshot/query/fold نیز زیر همان قفل است؛ دسترسی‌های داخلی به `SharedTimeAxis` و `GapLedger` از این مسیر به قفل‌های خودشان می‌روند (`CaptureSnapshot`, `CaptureConditioningBoundary`: `:307-353`). snapshot مرز داده را ثبت می‌کند اما pageها را pin نمی‌کند؛ builder باید eviction هم‌زمان را تشخیص دهد و retry/رفض کند.

### ۴. ساخت فریم و رسم UI

- در rolling RAW واجد شرایط، `PlanarFrameWorkerLoop` (`OscilloscopeWindow.xaml.cs:17708-180xx`) روی thread جدا منتظر تغییر frame/knob می‌ماند و buildها را تقریباً به cadence نمایش coalesce می‌کند؛ ingest را throttle نمی‌کند. زیر `_preparedPlanarLock` پارامترها را freeze و slot نویسنده انتخاب می‌کند، سپس قفل را رها کرده و conditioning map و `PlanarDisplayFrameBuilder.TryBuildWithProcessing` را روی snapshot store اجرا می‌کند (`:17755-180xx`). builder خودش snapshot می‌گیرد، fold/copy را انجام می‌دهد و در برابر eviction retry می‌کند (`PlanarDisplayFrameBuilder.cs:146-348`, `:349` به بعد).
- اگر مسیر `ProcessedPyramid` لازم شود، کد آن را صریحاً approximate معرفی می‌کند: raw extrema/means لزوماً همهٔ processing انتخاب‌شده را بازسازی نمی‌کنند (`OscilloscopeWindow.xaml.cs:17907` به بعد). این verdict را نباید با waveform processing کامل اشتباه گرفت.
- `PlanarFrameExchange<T>` (`Views/PlanarFrameExchange.cs:8-70`) سه slot دارد. `Acquire` slot را برای UI pin می‌کند؛ producer تا `Release` حق نوشتن در آن را ندارد. UI در `TryRenderDirectPlanarWindow` slot را اعتبارسنجی و در `finally` آزاد می‌کند (`OscilloscopeWindow.xaml.cs:18139-183xx`).
- `TryApplyDirectPlanarStandaloneFrame` (`NativeScopeChart.cs:2124-2265`) مقادیر را به آرایه‌های point/bucket متعلق به chart کپی می‌کند و invalidate می‌کند؛ روش UI-only است و در این تابع قفل `_mirrorGates` گرفته نمی‌شود. direct overview نیز از دادهٔ ساخته‌شده اعمال می‌شود، اگر worker آن را تولید کرده باشد.
- `RenderRollingLiveView` (`OscilloscopeWindow.xaml.cs:18544`، direct-vs-fallback در `:18795-18835`) ابتدا در مسیر rewrite یک `BeginStreamRenderPass` می‌گیرد. اگر direct frame رد/ناموجود باشد، direct state پاک و `RenderStreamWindow` برای خطوطِ visible به‌عنوان fallback اجرا می‌شود. این مسیر fallback با drain، `PlanarChannelStreamSource.GenerateIntoRateSegment` (`PlanarChannelStreamSource.cs:258-290`) و mirror تغذیه می‌شود؛ source gate را می‌گیرد و سپس store را می‌خواند.
- `NativeScopeChart.RenderPlot` (`NativeScopeChart.cs:3589-3655`) در صورت dirty/تغییر اندازه trace bitmap را rebuild می‌کند. direct bucketها مستقیماً rasterize می‌شوند؛ در مسیر mirror، `RasterizeEnvelopeFromMirror` زیر یک `_mirrorGates[line]` داده/summary را می‌خواند و snapshot محور را می‌گیرد (`:4347-`)، سپس بخش rasterization پس از خروج از آن قفل ادامه می‌یابد. `WriteableBitmap.WritePixels` وضعیت chart bitmap را به‌روزرسانی می‌کند؛ این مدرک نصب هندسه/bitmap است، نه اثبات اینکه compositor ویندوز واقعاً پیکسل را روی نمایشگر نشان داده است.
- `RenderOverview` (`NativeScopeChart.cs:4938-5014`) direct overview آماده را مصرف می‌کند یا `BuildRollingOverview` را برای هر خط جدا صدا می‌زند (`:4875-4916`). شاخهٔ mirror در `BuildRollingOverview` یک mirror gate در هر فراخوانی می‌گیرد و snapshot محور را از همان‌جا می‌خواند. overview فقط وقتی visible است و با cadence محدود invalidate می‌شود (`:643-650`).

## شواهد runtime از لاگ پیوست‌شده

### نمای کلی runها

۹ session با `trace_id=397..405` ثبت شده‌اند؛ همه rolling، سه‌کاناله، `RAW wire=LEGACY`، ADC هشت‌بیتی و grid برابر ۳ MS/s هستند. در هر ۹ مورد `Deep record — off` آمده، پس این log history کامل نمونه‌ها یا packet capture نیست.

| session | نتیجهٔ پایان | شواهد اصلی |
|---|---|---|
| 397 و 399–405 (هشت run) | STOP/EOS موفق؛ `rejected=0`, `faults=0`, `missing/ch=0`; وضعیت `unverified-no-known-gaps` | در این runها gap ثبت‌شده‌ای در store دیده نشده؛ این برچسب تضمین continuity نیست. در بعضی stopها FastMetrics به علت `unavailable(snapshot)` برای یک یا چند کانال کامل نیست. |
| 398 | توقف خودکار به علت خطای replay میزبان؛ `continuity=observed-gaps` | پنجرهٔ reorder از حد عبور کرد؛ store ۴۹۳٬۲۷۱ sample-index gap در هر کانال ثبت کرد و کل run را incomplete اعلام کرد. |

### trace 398: شکاف transport ثبت شد و به‌درستی پنهان نشد

- START در `12:41:40.229`; در `12:41:57.828` پیام `UDP replay abandoned` ثبت شد و `Scope` در `12:41:57.956` با علت `RAW UDP host reorder window exceeded ... acquisition is incomplete` متوقف شد. replay policy روی `Auto` بود و setup پیام `enabled` داده بود؛ این فقط فعال‌شدن setup است، نه تضمین بازیابی.
- جزئیات abandonment: `received=206019`, `expected=197826`, `ahead=8193`, `hostWindow=8192`, `pending=6254`, `pendingHigh=6254`, `spanHigh=8193`, `hole_age_ms=1`, `first_request_delay_ms=0`, `first_request_pending=6220`, `last_command_ms=-1`. در این warning، `received=206019` خود dseq دیتاگرام جاری است؛ `ahead=8193` فاصلهٔ sequence از `expected` است، نه تعداد packetهای ازدست‌رفته. چون map حداکثر ۸۱۹۲ dseq جلوتر را نگه می‌دارد، در لحظهٔ overflow پنجره یک پله از ظرفیت عبور کرده بود؛ ۶۲۵۴ packet متمایز در map نگه داشته می‌شدند. با توجه به اینکه هر entry یک dseq یکتای جلوتر از `_repairNext` است، `8192-6254=1938` جایگاه آینده داخل پنجره پر نشده بود، به‌علاوهٔ dseq مورد انتظارِ مفقود؛ یعنی ۱۹۳۹ جایگاه sequence مفقود در آن snapshot (استنتاج از map، نه فیلد مستقیم log). `first_request_delay_ms=0` نشان می‌دهد درخواست recovery تقریباً بی‌درنگ آغاز شده؛ `last_command_ms=-1` می‌گوید زمان تکمیل command برای همان hole تا لحظهٔ abandon ثبت نشده است، نه اینکه درخواست حتماً ارسال نشده باشد. از شمار pending در شروع command تا overflow، تعداد entryهای متمایزِ held به‌صورت خالص ۳۴ مورد بیشتر شد.
- snapshot دوره‌ای trace در t≈17.056s شمارنده‌های recovery را `requests=2189`, `filled=2188`, `pending=1406`, worker فعال نشان می‌دهد؛ هنگام overflow، pending به ۶۲۵۴ رسید. `filled` در این instrumentation یعنی slot مرتب‌شده پر شد و ممکن است بستهٔ اصلیِ دیررس باشد، نه الزاماً retransmission؛ این نشان می‌دهد recovery فعال بود، اما از backlog جلو نزد.
- ورودی UDP برنامه برای همین run: `rx=pinned=queued=dispatched=208928`, `qdrop=0`, `foreign=0`, `oversize=0`, `rxerr=0`; ظرفیت صف ۴۰۹۶ و high-water برابر ۱۰۰۶ datagram بود. بنابراین drop در صف bounded خود برنامه گزارش نشده.
- لاگ یک شمارندهٔ رابط هم دارد: برنامه اولین adapter فعال Ethernet را با heuristic انتخاب می‌کند و `GetIPStatistics()` را برای **کل ترافیک رابط** می‌خواند (نه فقط UDP دستگاه). در censusهای timestampشده داخل trace 398، `disc` جمعاً ۳۰۵۶ (بیشینهٔ ۱۰۳۱ در یک بازه) و `err=0` بود؛ آخرین census پیش از هشدار پنجره `disc=167,err=0` نشان می‌دهد. این یک سرنخ واقعی برای discard در مسیر interface/IP میزبان است، به‌خصوص همراه صف برنامهٔ بدون drop؛ ولی چون انتخاب رابط/ترافیک route-specific نیست و بازهٔ اول ممکن است از مرز START بگذرد، علت را اثبات نمی‌کند.
- `dispatch_cb` برای یک callback تا ۸۹٬۹۲۱ µs و `qwait` تا ۸۹٬۹۶۰ µs ثبت شده؛ queue high-water همان ۱۰۰۶/۴۰۹۶ بود و queue drop همچنان صفر ماند. **استنباط محتاطانه:** کد `AbandonRecovery` suffix نگه‌داشته‌شده را مرتب کرده و در همان callback دریافت، ۶٬۲۵۴ datagram را به‌ترتیب parse می‌کند (`EnfDevice.ReliableUdp.cs:457-465`). بنابراین callback حدود ۹۰ ms و انتظار صف به‌احتمال زیاد پیامد flush پس از شکست recovery هستند، نه مدرک علت اولیهٔ gap؛ log برای یک callback شناسهٔ زمانی جداگانه ندارد و این تطبیق را به‌تنهایی قطعی نمی‌کند.
- شمارندهٔ firmware در STOP: `produced=sent=53193252`, `dropped=0`, `dma_overrun=0`, `non_dma_drop=0`, `poll_gap_max_us=105`; ADC OVR latch و ADC DMA error نیز هر سه کانال صفرند. این شواهد علیه overrun گزارش‌شده در ADC/DMA هستند، اما `sent` موفقیت callback ارسال firmware را می‌شمارد و رسیدن UDP به host را ثابت نمی‌کند.
- خروجی session: `frames=206448`, `samples(all channels)=158099943`, `rejected=0`, `clock-rejected=0`, `faults=0`, `missing/ch=493271`, `index-estimated=True`; pyramid integrity `10/10` بود اما خود log تصریح می‌کند این continuity را نمی‌سنجد. هر سه FastMetrics به علت `discontinuous` عمداً unavailable شدند. در trace رویدادها، ۲۴ رویداد `GapObserved` ثبت شده که مجموع فاصلهٔ indexهایشان دقیقاً ۴۹۳٬۲۷۱ است؛ بزرگ‌ترین شکاف ۸۴٬۷۱۰ sample، حدود ۲۸٫۲ ms در ۳ MS/s است. این یعنی حدود ۱۶۴٫۴ ms sample-index ناموجود به‌ازای هر کانال در آن run.
- تطبیق حسابداری: `158099943 / 3 = 52699981` نمونهٔ رسیده برای هر کانال؛ به‌علاوهٔ `493271` موقعیت gap برابر `53193252` می‌شود، دقیقاً عدد `produced` firmware. این تطبیق نشان می‌دهد host/store دادهٔ رسیده و موقعیت‌های مفقود را روی grid حساب کرده، نه اینکه gap را بی‌صدا به waveform پیوسته تبدیل کند؛ محل فیزیکی از‌دست‌رفتن datagram را تعیین نمی‌کند.

### شواهد مشترک و محدودیت تشخیص

- UDP lifetime در خروج برنامه: `rx=2876088` datagram و `2293684012` byte؛ `pinned=queued=dispatched`, `qdrop=0`, `foreign=0`, `oversize=0`, `rxerr=0`; high-water کلی ۱۰۰۶ و qwait حداکثر ۸۹٬۹۶۰ µs (میانگین ۴۴ µs). این آمار سلامت صف خود برنامه است؛ counter رابط Ethernet که بالا توضیح داده شد جداگانه و غیرمختص به flow است.
- هر ۹ run پیام `Direct planar chart active` دارند و traceها build/apply فریم‌های نمایش را ثبت می‌کنند؛ این نشان می‌دهد مسیر direct انتخاب شده، نه اینکه compositor حتماً هر bitmap را روی نمایشگر فیزیکی نشان داده باشد. برای trace 398، gap به chart rejection نسبت داده نشده است.
- در snapshot دوره‌ای trace 398 در t≈17.056s شمارندهٔ `GapObserved` هنوز صفر است؛ event log سپس ۲۴ gap را در t=17.521..17.701s ثبت می‌کند. این بازه از حدود ۷۸ ms پیش از warning پنجره تا حدود ۱۰۲ ms پس از آن امتداد دارد، پس همهٔ gapها را نباید به‌عنوان «پس از abandonment» زمان‌بندی کرد. `event_overwritten=0` و `contended_total=0` بود. لاگ برای trace 398 یک افت continuity قابل‌اندازه‌گیری را ثابت می‌کند. `disc` رابط میزبان، discard در مسیر interface/IP را مظنون می‌کند، اما چون route و جریان‌داده مشخص نیست، لاگ ثابت نمی‌کند datagramهای ENF همان packetهای discardشده بوده‌اند یا اینکه replay copy تا پایان پنجره برنگشته است.
- UI نیز مکث‌های جداگانه ثبت کرده است: دو freeze حدود ۴۰۰/۵۰۵ ms پیش از START اول، و یک freeze حدود ۲۹۵ ms در run 397؛ برای نمونه `compLag=198 ms` در یک `[ui-gap]` با `drawLast=1.6 ms` همراه بود. این‌ها شواهد UI scheduling/composition stall هستند، نه اثبات کندی rasterizer و نه علت اثبات‌شدهٔ شکست transport در trace 398 (که حدود ۵۴ ثانیه بعد شروع شد). برنامه در انتها `exited cleanly`; `WSACancelBlockingCall` پس از خروج با قطع ReceiveFrom هنگام shutdown سازگار است.

## lock-order مشاهده‌شده

### مسیر دریافت/parse و replay

- `_dispatchGate` در دریافت فقط برای ring/slot به‌کار می‌رود و callback پس از آزادشدن آن اجرا می‌شود (`EnfDevice.cs:645-675`, `:701` به بعد).
- parser از `_gate` استفاده می‌کند. پس از خروج از parser، `DeliverFrameOutputBatch` صف خروجی را با `_frameOutputGate` enqueue می‌کند؛ worker آن gate را هنگام پردازش callback نگه نمی‌دارد (`:3902-3934`, `:3944` به بعد). بنابراین edge مشاهده‌شده این نیست که صف dispatch یا output gate در تمام مسیر callback نگه داشته شود.
- هنگام recovery، `AbandonRecovery` ترتیب `_repairGate → _gate` را صریحاً به‌کار می‌برد (`EnfDevice.ReliableUdp.cs:426-440`)؛ `OnOrderedSessionDatagram` نیز parse مرتب را از زیر repair gate فراخوانی می‌کند (`:238-255`). مسیر START بعد از خروج از `_gate`، `StartOrderedRecovery` را صدا می‌زند (`EnfDevice.cs:2972-2975`)، و نمونه‌برداری diagnostics در `EnfDevice.cs:1277-1312` دو gate را با `TryEnter` **جداگانه** می‌گیرد. در مسیرهای بررسی‌شده edge معکوسِ nested از `_gate` به `_repairGate` پیدا نشد؛ این نتیجه فقط برای کد/مسیرهای بررسی‌شده است.

### Planar ingest، store و conditioning

- `PlanarLiveSession.OnPlanarFrameAvailable`: `_ingestGate → PlanarAcquisitionStore._writeGate`; store در عملیات مربوطه به قفل‌های داخلی time axis/gap ledger می‌رود (`PlanarLiveSession.cs:397-494`, `PlanarAcquisitionStore.cs:495-680`). `PlanarChannelStreamSource` نیز ترتیب `_gate → _writeGate` دارد (`PlanarChannelStreamSource.cs:268-290`). store callbackی به این gateهای بیرونی ندارد.
- `PlanarConditioningTracker` زیر `_stateGate` مرز store را می‌گیرد/اعتبارسنجی می‌کند، پس edge آن `_stateGate → _writeGate` است (`PlanarConditioningTracker.cs:75-119`, `:132-208`). مشاهدهٔ front-end از `ScopeChannel` revisionهای optimistic می‌خواند؛ در این مسیر `_frontEndConfigGate` برای تمام محاسبه نگه داشته نمی‌شود. در مسیرهای بررسی‌شده store به tracker یا `ScopeChannel` callback نمی‌کند.
- `RequestDetach` زیر `_detachGate` unsubscribe می‌کند و بعد از آزادکردن آن wake می‌دهد؛ `Dispose` جداگانه روی `_ingestGate` منتظر callback جاری می‌ماند (`PlanarLiveSession.cs:601-630`). این کد نشان می‌دهد detach completion مساوی پایان callback جاری نیست و نباید recorder/session را زودتر آزاد کرد.

### `NativeScopeChart`: `_clockDomainGate` و `_mirrorGates[]`

- تنها محل قفل‌گیری `_clockDomainGate` در این فایل `SetLineClockDomain` است (`NativeScopeChart.cs:1357-1384`). ترتیب داخل آن `_clockDomainGate → _mirrorGates[line]` است؛ پس از چک یک خط، انتخاب/اشتراک axis انجام می‌شود.
- مسیرهای `NoteStreamClock`, `TryGetDerivedClockSpan`, `FeedStreamMirrorWithGroupCentre`, `RasterizeEnvelopeFromMirror` و `BuildRollingOverview` قفل یک mirror line می‌گیرند؛ بعضی از آن‌ها داخل همان قفل `SharedTimeAxis.GetSnapshot/Seed/Break` را صدا می‌زنند (`:1390-1427`, `:1533-`، `:4347-`, `:4875-4916`). این ترتیب `mirror → SharedTimeAxis` است. `BeginFixedFifoStream` محورهای یکتا را reset می‌کند و سپس mirrorها را جداگانه آماده می‌کند (`:1430-1515`)، نه اینکه axis را گرفته و در همان scope وارد `_clockDomainGate` شود.
- جست‌وجوی همهٔ نقاط `lock (_clockDomainGate)` در فایل فقط همان `SetLineClockDomain` را نشان داد؛ مسیر mirror بررسی‌شده `_clockDomainGate` را نمی‌گیرد. بنابراین بین **این دو دستهٔ قفل** reverse edge دیده نشد.
- دو/چند mirror هم‌زمان در `BeginStreamRenderPass` به ترتیب `0..LineCount-1` گرفته و `LineCount-1..0` آزاد می‌شوند (`:1881-1923`, `:1929-1971`). pair readers مانند `ReadXyGridState`, `TryGetDirectPlanarXyWindow` و `SnapshotXyPair` ابتدا `min(lineA,lineB)` و بعد `max(...)` را می‌گیرند (`:3042`, `:3062`, `:3136`). این‌ها ترتیب یکسانی دارند.
- در نتیجه، در مسیرهای chart بررسی‌شده چرخهٔ lock-order از شکل `_clockDomainGate ↔ _mirrorGates` یا از جابه‌جایی ترتیب pair-mirror به‌دست نیامد. هنوز امکان مسئلهٔ هم‌زمانی خارج از این graph (خصوصاً مالکیت stateهای UI، lifecycle یا callbackهای خارجی) رد نشده است.

### Handoff فریم نمایش

`PlanarFrameWorkerLoop` زیر `_preparedPlanarLock`، `exchange.SelectWrite` را صدا می‌زند؛ این یک ترتیب کوتاه `_preparedPlanarLock → exchange._gate` است. UI، `exchange.Acquire` را می‌گیرد و gate داخلی قبل از chart apply آزاد می‌شود؛ `Release` نیز جداگانه اجرا می‌شود. در مسیرهای بررسی‌شده هیچ nested reverse از exchange gate به `_preparedPlanarLock` دیده نشد (`OscilloscopeWindow.xaml.cs:17755-17815`, `:18228-18320`; `PlanarFrameExchange.cs:30-70`).

## محدودیت‌ها و آنچه از این گزارش نتیجه نمی‌شود

1. شمارنده‌های firmware مثل `produced` و `sent` در مرز firmware هستند؛ `sent` فقط موفقیت callback ارسال را می‌گوید. شمارنده‌های host (`rx`, `pinned`, `queued`, `dispatched`)، parser-accepted، store `PublishedG`، display-built/applied و chart bitmap هرکدام مرز جداگانه‌اند. اختلاف آن‌ها باید با همان run و timestamp بررسی شود؛ هیچ‌یک به‌تنهایی پیوستگی کامل تا نمایشگر را اثبات نمی‌کند.
2. queueهای UDP و frame-output محدودند؛ forwarding synchronous به recorders می‌تواند backpressure ایجاد کند. log پیوست high-water/wait صف UDP را ثبت می‌کند: در مجموع ۲٬۸۷۶٬۰۸۸ datagram دریافت، enqueue و dispatch شد، qdrop=0، high-water=۱۰۰۶ از ظرفیت ۴۰۹۶، qwait حداکثر ۸۹٬۹۶۰ µs و میانگین ۴۴ µs. در trace 398 callback حداکثر ۸۹٬۹۲۱ µs بود. شمارندهٔ `disc` رابط Ethernet نیز غیرصفر است، اما route/UDP-specific نیست و انتظار قفل‌ها را اندازه نمی‌گیرد؛ نسبت‌دادن callback بلند به flush recovery استنباطی است.
3. snapshotهای store pin نمی‌کنند. retry و validation به جلوگیری از استفاده از محدودهٔ بازنشسته کمک می‌کنند، اما این گزارش تضمین زمان‌بندی یا دسترسی بی‌وقفه نمی‌دهد. `TimeAxis` و `Gaps` نیز از store قابل‌دسترسی‌اند؛ mutation بیرونی باید در هر تحلیل رقابت جداگانه لحاظ شود.
4. lock-order بالا ممیزی استاتیک مسیرهای مشخص‌شده است، نه deadlock proof کل repository. قفل‌های recorders، WPF dispatcher، event handlers دیگر، shutdown همهٔ transportها و interleavingهای واقعی کامل exhaust نشده‌اند.
5. اکنون log خام برنامه برای ۵ دسامبر موجود است و یک gap واقعی در trace 398 را نشان می‌دهد. فایل `Deep record` را در هر ۹ session خاموش گزارش می‌کند. telemetry رابط Ethernet (`disc`/`err`) وجود دارد، اما adapter با heuristic انتخاب شده، counter کل ترافیک آن را می‌بیند و لزوماً مسیر برد نیست؛ packet capture و counter اختصاصی UDP socket/route وجود ندارد. پس این داده host interface/IP را به‌عنوان مظنون تقویت می‌کند، اما علت فیزیکی را ثابت نمی‌کند و waveform کامل را بازسازی نمی‌کند. گزارش‌های تحلیلی قدیمی همچنان جای این log را نمی‌گیرند.

## اعتبارسنجی همین تغییر

- این بازنگری شامل ممیزی استاتیک قبلی و تحلیل لاگ پیوست‌شده است؛ خود فایل log به مخزن اضافه نشده. پس از ویرایش، `git diff --check` پاک و `python3 tools/gate_preflight.py` سبز شد: **۱۵۷ assertion**، stampها سازگار، HEAD مطابق origin.
- build دات‌نت اجرا نشده (SDK در محیط نصب/موجود نیست)، `firmware/enf/tests/run.sh` اجرا نشده و هیچ تست سخت‌افزاری/رفتاری اجرا نشده است؛ خواندن لاگ موجود معادل اجرای مجدد acquisition نیست.
