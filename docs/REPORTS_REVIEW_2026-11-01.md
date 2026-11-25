> **مرجع به‌روز v0.11 و self-test ۲۰۲۶-۱۱-۰۲:** [سند سه سشن و وضعیت تک‌تک شناسه‌ها](DEBUGS_V011_REFERENCE_2026-11-02.md) را بر تاریخچهٔ پایین مقدم بدانید. گزارش کاربر **R282.484، 5127/0** است، اما دو placeholder مربوط به FFTA و Script Lab در همان شمارش **skipped** هستند؛ آزمون Windows/WPF یا برد فرض نشود. ممیزی تازه اختلاف مقیاس ۸بیتی RAW و پنج حالت انتقال دیگر را در `EnfDevice` با برد ساختگی بازتولید کرد؛ diagnostic با **exit 1** باز است.
>
> **وضعیت تاریخی R477–R484:** گزارش پیشین کاربر **Core 5115/0** با build و skipped نامعلوم بود؛ جدول‌های تاریخی پایین حفظ شده‌اند. [`R484`](SCOPE_MSO_SPI_INTEGRITY_R484_2026-11-02.md) و کد جاری را بر snapshotهای قبلی مقدم بدانید.
>
> | گزارش جداگانه | پیشرفت این بسته | بازماندهٔ اصلی |
> |---|---|---|
> | ۱ Scope | identity و CAS محافظت‌شده، نرخ finite frame پذیرفته‌شده و گزارش عدم‌قطعیت؛ **57/0** Scope و **18/0** Board fake. | diagnostic frame مخدوش نزدیک `long.MaxValue` wrap index و gap منفی را بازتولید کرد؛ epoch/history، race نهایی، calibration فیزیکی، no-restart، drain، cursor و Windows/برد بازند. |
> | ۲ MSO/Measurement/Signal Lab | Welch تمام‌نرخ و FFT نزدیک carrier، **19/0** مصنوعی؛ چارت native transition با **1125/0 fake** و SciChart محفوظ. | leakage و peakهای رقیب، نرخ segment-aware، provenance/sync، Measurement و FFT/STFT واقعی، WPF/DPI. |
> | ۳ LA/Digital Output/SPI | نمونهٔ C آزمایشی خارج firmware، **240/240** تطابق host و **112/112** oracle ماتریس؛ حالت‌ها، CS، chunk و gap مصنوعی. | wire version/caps، firmware، retention/capacity، raw fallback و SPI پرسرعت واقعی؛ Port H تنها خطوط متصل فعلی است. |
>
> **وضعیت تاریخی R467–R476:** کاربر **Core 5106/0** گزارش کرده است؛ build و skipped نامعلوم. نتایج پایین synthetic/modelled/static هستند، نه Windows یا برد. جدول تفصیلی هر سه گزارش همچنان در ادامه است؛ [`R476`](MSO_SCOPE_SPI_INTEGRITY_R476_2026-11-02.md) تغییرات و روش بازسازی را جداگانه دارد.
>
> | گزارش | انجام‌شده | باز / شرط پذیرش |
> |---|---|---|
> | ۱ Scope | guard و هشدار Auto-Trim، وضعیت Streaming، هویت دستگاه، جلوگیری از دادهٔ نامعتبر و گزارش عدم‌قطعیت failure؛ **47/0 fake**. | epoch پنجره و provenance، badge calibration، no-restart در trigger مسلح، recorder/drain و Windows/برد. |
> | ۲ MSO / Measurement / Signal Lab | Peeler/Math **50/0**، زنجیره **23/0**، منشأ نمودار/native **15/0** و فایل **69/0** در harness مصنوعی/مدل‌شده؛ SciChart محفوظ. | sidebandهای strided، قله‌های نزدیک، sync/metrology، FFT/STFT و renderer واقعی؛ فایل قدیمی و false-flag اثبات hardware نیستند. |
> | ۳ LA / Digital Output / SPI | index ناوبری synthetic **10/0** و ۹۰٬۰۰۰ زمان grid؛ کنترل منفی. | SPI پرسرعت host/firmware، نسخه/caps/continuation و overflow، برد/ظرفیت، CRC CAN-FD و Manchester؛ firmware offload هنوز وجود ندارد. |

> **وضعیت تاریخی R458–R466:** گزارش کاربر **Core 5095/0** با build/skip نامعلوم است. جزئیات و محدودیت‌ها [`R466`](DATA_INTEGRITY_SPI_SCOPE_R466_2026-11-02.md)؛ همهٔ شواهد زیر مصنوعی، مدل‌شده یا static‌اند و نه Windows/برد. جدول‌های جداگانهٔ گزارش‌ها در ادامه حفظ شده‌اند.
>
> | بسته | انجام‌شده | باز / پذیرش |
> |---|---|---|
> | ۱ Scope | inverse و جهت trigger در DC، band و ورودی دوکاناله؛ **21/0** مرجع و مرز عددی، oracle ده‌هزار مورد و **17/0+10/0** مسیرهای App fake و هشدار تنظیم زنده **9/0**؛ setup/hold **16/0** و capture **41/0**. | epoch پنجرهٔ calibration ممکن است کهنه باشد؛ اعمال بی‌وقفهٔ تنظیم trigger در capture مسلح، AC/GND/BW، drain، search/cursor، WPF و برد باز. |
> | ۲ MSO / Measurement / Signal Lab | STFT custom **8/0**، DFT **1116** cell و FFT مستقل **72 حالت/80320 cell**؛ native edge oracle **۲۰٬۰۰۰+۱۲٬۰۰۰**. | sync و metrology واقعی، منبع/epoch، renderer WPF، واحد/سبک/کارایی؛ SciChart محفوظ. |
> | ۳ LA / Digital Output / hardware decode | SPI frameهای interleaved و start-order با **17/0 و مدل 500 جریان**، bus/UI fake **15/0** و guard جهشی. | SPI پرسرعت، host/firmware/caps/continuation و ظرفیت/overflow؛ CRC CAN-FD، Manchester و فایل‌های قدیمی؛ zero-loss اثبات نشده. |

> **به‌روزرسانی ۲۰۲۶-۱۱-۰۲ / R449–R457:** گزارش کاربر **Core 5092/0** است؛ build، section و skip نامعلوم و آزمون برد نیست. جدول‌های تفصیلی سه گزارش در ادامه حفظ شده‌اند. نتایج تازه و روش بازتولید [`R457`](MEASUREMENT_DECODERS_SPI_R457_2026-11-02.md).
>
> | بسته | نتیجهٔ تازه | همچنان باز |
> |---|---|---|
> | ۱ Scope | بررسی Pulse متد واقعی **27/0 مصنوعی شامل diagnostic نقص**؛ inverse و جهت trigger با invert ناسازگارند، نه رفع‌شده. | invert/AC/BW و edge/bounds چندکاناله/segmented، search/cursor، drain، WPF و برد. |
> | ۲ MSO / Measurement / Signal Lab | Rainflow full-rate و حدود صریح **12/0 + oracle 5001/5001**؛ داده decimate نمی‌شود. | ASTM، sync و calibration واقعی، clock/provenance، FFT/STFT، adapterهای native و UI/برد. |
> | ۳ LA / Digital Output / offload | I2S **10/0**، JTAG **12/0**، دوازده vector **12/0 assertion**، SPI byte/frame و جداسازی instanceها **14/0**، diagnostic نقص باز interleaving و merge بدون حذف داده **13/0**. | false-negative جست‌وجو در decoderهای درهم‌رفته؛ CRC CAN-FD و نام Manchester با مرجع مستقل؛ SPI پرسرعت/firmware و قرارداد caps/continuation، زمان‌بندی و ظرفیت برد؛ فایل‌های SPI قدیمی group ندارند. |

> **به‌روزرسانی ۲۰۲۶-۱۱-۰۲ / R442–R448:** مرور جداگانهٔ سه بسته و همهٔ موارد بازِ جدول‌های زیر همچنان معتبر است؛ این به‌روزرسانی بر عبارت‌های تاریخی مقدم است. Scope freshness به‌طور محدود و مصنوعی اصلاح شد؛ PS/2 و Parallel seam/enable/عدم‌قطعیت و SPI deselect با oracle و جهش سنجیده شدند؛ SL-16 divider/guard و min/max/NDTR اصلاح شد. جزئیات و نتیجهٔ هر آزمون [`R448`](DIGITAL_SCOPE_DAC_R448_2026-11-02.md). Windows/برد هنوز تأیید نشده‌اند؛ فقط 3D رباتیک معوق است و SPI پرسرعت فعال می‌ماند.
>
> | بسته | پیشرفت R442–R448 | همچنان باز |
> |---|---|---|
> | ۱ Scope | Search owner روی پنجرهٔ تازه پاک می‌شود؛ فایل **62/0 fake + 1342/0 بخش Capture** و lazy **102/0 fake**. | WPF، domain invert/AC، cursor/hysteresis/worker، crash و حفظ نمونهٔ واقعی. |
> | ۲ Measurement / Signal Lab / MSO | SL-16 جست‌وجوی timer و حدود سخت‌افزار با oracle **160/160** و **6/6 sweep**؛ Measurement/FFT regression جدا پاس مصنوعی. | metrology، clock واقعی، raw/filtered، jitter/ENOB، timing/sync و UI/برد. |
> | ۳ LA / Digital Output / offload | Parallel seam **7/0**، enable **8/0** و PS/2 **7/0**؛ SPI **53/0** و twin **11/11 assertion با تفاوت‌های عمدی**. | SPI پرسرعت روی برد، ۱۲ بردار دیگر و قرارداد نسخه/caps/continuation و مقایسهٔ C#/firmware؛ zero-loss اثبات نشده. |

> **به‌روزرسانی ۲۰۲۶-۱۱-۰۲ / R441:** جدول‌های سه سشن زیر همچنان ریز ادعاها و پیشنهادهای مستقل‌اند؛ یافته‌های جدیدِ واقعی و وضعیت متفاوت از تاریخ خود هر ردیف را این جدول بر آنها مقدم بدان. جزئیات، محدودیت‌ها و آزمون‌ها [`R441`](REPORTED_SELFTEST_R441_2026-11-02.md).
>
> | بسته | پیشرفت تازه | هنوز باز / شرط پذیرش |
> |---|---|---|
> | ۱ Scope | SM-3 تفکیک مالکیت search/mask با نمودار ساختگی **10/0**؛ JSON حساس به Framework با reader مدل‌شده اصلاح؛ file-trigger **1342/0 + 58/0 fake** و oracle **5000/5000**. | SM-1/2/4/5 شامل domain، freshness، worker و hysteresis؛ CUR، acquisition/drain واقعی، crash و Windows/SciChart. سرچ قدیمی پس از capture تازه warning دارد، پاک خودکار هنوز ندارد. |
> | ۲ MSO/Measurement/Signal Lab | snapshot اتمی sample/end/epoch و reset جمعیت **25/0 + 18/0**؛ reference **13/0**؛ Sequence/Burst duration **16/0** و oracle ده‌هزار ورودی دقیق. | physical sync/calibration، هم‌پوشانی و frontend، raw/filtered، jitter/ENOB، UI و نرخ واقعی؛ هیچ هم‌زمانی فیزیکی ادعا نشده است. |
> | ۳ LA/Digital Output/decoders | fixtureهای SPI سازگار با uncertainty و negative-control، راهنمای bit انتهای live با ring، **51/0**؛ C proposal و C# محدود **11/11 assertion شامل تفاوت‌های عمدی**. | high-speed روی برد، ۱۵ vector گزارش، قرارداد offload با نسخه/capability و continuation، raw/gap/provenance و ظرفیت و تطابق firmware؛ twin گواه parity یا zero-loss نیست. |

# بررسی مستقل سه بستهٔ گزارش — ۱ نوامبر ۲۰۲۶

## دامنه، منبع و درجهٔ اطمینان

منبع مشترک [`Debugs_v0.1.zip`](../Debugs_v0.1.zip)، اندازهٔ ۳۷۰٬۷۲۰ بایت و SHA-256 `c5baefc8e805f11b0c0d420683618a79969f259542e702323bd3ffcbdfa97a0a` است. سه فایل ZIP داخلی جداگانه‌اند: سشن ۱ `ade0eb0a99c515261e92b3d8225eb7eceb03751c8f3ca786650aae7978e048e0`؛ سشن ۲ `4790a7d76999e8aef9b4ceffd089a362df4ccb736f6d30f60dc8213cf79b51ff`؛ سشن ۳ `ad6af4ebf86609350f52688cff758db35054356ebe5c4b4282015ccc3f8c8676`. استخراج با کنترل مسیر و بیرون از checkout انجام شد؛ patch یا باینری آمادهٔ گزارش وارد محصول نشد. سورس C twin گزارش جداگانه در scratch کامپایل و اجرا شد؛ نتیجه و محدودیت آن پایین آمده است. گزارش‌ها به checkout قدیمی‌تری مربوط‌اند؛ شماره‌خط‌های گزارش مرجع‌اند، نه تضمین کد جاری.

برای جلوگیری از تلقی هر ادعای گزارش به‌عنوان باگ تازه، این سند از چهار وضعیت استفاده می‌کند: **بازتولید** = اجرای مستقل روی کد واقعی موجود با ورودی مصنوعی؛ **سورس** = همان الگو در کد جاری دیده شده اما اثر/شدت runtime جدا اندازه‌گیری نشده؛ **باز** = ادعا یا طرح به بازتولید و بررسی بیشتری نیاز دارد؛ **اصلاح/جزئی** = تغییر این مجموعه یا بخشی از رفتار از قبل موجود است، بدون ادعای رفع کامل. تست‌های sandbox خود گزارش به نام گزارش ذکر می‌شوند و جای تست مستقل کد محصول یا برد نیستند. اصلاحات و تست‌های فعلی در [`CHART_LAB_PROGRESS_2026-11-01.md`](CHART_LAB_PROGRESS_2026-11-01.md) و روش بازسازی در [`AGENT_BUILD_AND_TEST_PLAYBOOK_2026-10-30.md`](AGENT_BUILD_AND_TEST_PLAYBOOK_2026-10-30.md) ثبت‌اند.

## ۱. سشن Scope: `session_1/OcsFFT_Debug_Package.zip`

### ورودی‌ها و دستاوردهای گزارش

- پنج گزارش `01_Reports/` شامل cursor، همهٔ triggerها، autoset، rate، hold، calibration، Search & Mark، streaming integrity، LEI و Run/Stop؛ افزون بر آنها `LEI_Integration_Spec.md`، `START_Race_Report.md`، گزارش crash و `Drain_Path_Report.md` خوانده شدند. LEI یک کلاس و harness جدا با ۲۵ check، حدود ۱۴۰ هزار پنجره و benchmark گزارش‌شده است؛ اتصال به چارت فقط **طرح** است. افزایش حدود ۴۲–۴۶ برابر فقط همان benchmark مصنوعی پنجرهٔ ۵ میلیون نمونه است، نه نتیجهٔ رایانه یا برد کاربر.
- patch کامل `EnfDevice_R285.patch`، تست مسابقه، flight recorder و مدل کپی recorder پیشنهاد هستند، نه کد اعمال‌شده. علت بسته‌شدن برنامه هنگام FFT live و restart **اثبات نشده**. flight recorder پیشنهادی نیازمند طراحی retention، privacy، lifecycle و تست واقعی است.
- اصلاحات خود گزارش: MTR-1 دربارهٔ min-edge چند trace **پس گرفته شده**؛ اولویت کاربر Hold/Snapshot بود. ادعای وجود هرم live موجود نیز اصلاح شده؛ W9 باید در هر طرح LEI پوشش داده شود. تفاوت floor/round تایمر حدود ۱۳ ppm تخمین گزارش و اطلاع است، نه علت ثابت‌شدهٔ خطای کاربر. `FftaSession` lead مردود است. START پاسخ سریال نیست؛ پاسخ فرمان هم UDP است.

### وضعیت یافته‌ها در کد جاری

آخرین اصلاحات و حدود شواهد: [`R434`](ACQUISITION_DIGITAL_2D_R434_2026-11-01.md). static جامع snapshot این مجموعه **535/535** است؛ Windows/برد اجرا نشده‌اند. جزئیات تاریخی پایین گزارش در زمان خود نوشته شده‌اند.

| شناسه / موضوع | ارزیابی و مسیر بعدی |
|---|---|
| START | **اصلاح و آزمون مصنوعی:** نقص پیش از ACK و بستهٔ مختلط قبلاً مستقل بازتولید شد؛ صف bounded و replay ترتیبی با SID معتبر و rollback tap، START probe **43/0** و Scope wiring **2/2** دارند. STOP در شکست best-effort است؛ شمارش مشاهده‌شده، پیوستگی فیزیکی و صفر loss را ثابت نمی‌کند. patch گزارش اعمال نشده و آزمون Windows/برد باز است. جزئیات [`ACQUISITION_DIGITAL_2D_R433_2026-11-01.md`](ACQUISITION_DIGITAL_2D_R433_2026-11-01.md). |
| STR-1، STR-3، STR-4، STR-5 | **باز:** lap حلقهٔ DMA پیش از poll و timestamp وابسته به index، فشار thread دریافت و عمق ring نیازمند ردیابی end-to-end و تست تزریق تأخیر روی firmware واقعی‌اند. صفر بودن شمارنده تضمین عدم loss نیست. طراحی IRQ/counter باید wraps چندگانه، atomicity و ظرفیت را ثابت کند. |
| STR-2 | **محدودیت طراحی، نه اندازه‌گیری برد:** بودجهٔ نظری لینک ۱۰۰ Mbps گزارش حدود ۵٫۸۶ میلیون نمونهٔ ۱۶بیتی در ثانیهٔ aggregate با سربار فرض‌شده است؛ نرخ واقعی و ترکیب کانال باید جدا سنجیده و صریح اعلام شود. |
| STR-6 | رفتارهای موجود drain/ledger، backpressure و عدم جعل continuity باید در هر اصلاح حفظ شوند؛ گزارش وجودشان را proof صفر loss در کل مسیر نمی‌داند. |
| CUR-1…5، CRS-1 | `OscilloscopeWindow` هنوز `CursorDragHoldMs=800`، فراخوانی‌های `UpdateCursorReadout` و مسیر cursor دارد (**سورس**). شدت snap/crawl، تغییر s/div و exception باید با زمان/تست Windows بررسی شوند؛ بدون نمایش واقعی نتیجه قطعی نیست. |
| TRG-1…7 | **TRG-1/2/3/5 جزئی اصلاح و مصنوعی:** paired Setup/Hold، Nth/Both و Glitch polarity با migration و diagnostic در [`R440`](SPI_TRIGGER_MEASUREMENT_FFT_R440_2026-11-01.md)؛ Core/پیرامون ساختگی و runner فیلترشده پاس شده‌اند. hysteresis، Pulse Width، armed/waiting، Windows و برد بازند. |
| AUT-1، RAT-1، CAL-1…3، HW-1 | autoset کامل، epoch نرخ زنده و calibration AC/invert/probe نیازمند قرارداد و آزمون هستند؛ تغییر نرخ در جریان بدون مرز epoch مجاز نیست. `HW-1` اطلاع/تخمین است نه اولویت مستقل. |
| SM-1…5 | **جزئی:** مالک `scope.search` پس از تغییر پنجرهٔ نمایش پاک می‌شود و mask/cursor جدا می‌مانند، fixture ساختگی در R442؛ دامنهٔ invert/AC، تمام مسیرهای freshness، اسکن UI، hysteresis و WPF واقعی بازند. |
| RF-1…5 / LEI | `RenderStreamWindow` و mirror فعلی در مسیر نمایش‌اند. هر بهینه‌سازی باید W1…W9، eviction، gap/seam، non-finite، ترتیب min/max، readers و locking را در shadow mode با legacy مقایسه کند؛ دادهٔ acquisition/measurement نباید حذف، فشرده یا جعل شود. GPU یا موتور بومی به‌تنهایی هزینهٔ ساخت داده را حذف نمی‌کند. |
| F1…F5 و crash FFT | exception receiver، dispatcher swallow، teardown، faulted drain و bitness باید مستقل بررسی شوند؛ تشخیص crash مجهول است. پیشنهاد stress/flight-recorder و log exit، جایگزین شواهد واقعی crash نیست. |
| REC-1 | **اصلاح و مصنوعی:** bulk copy در little-endian با fallback پیشین big-endian؛ oracle **18/0** و جهش offset/hash. ترتیب checkpoint/FNV حفظ شده؛ speed، big-endian، خرابی برق و write-behind/backpressure هنوز تأیید نشده‌اند. [`R434`](ACQUISITION_DIGITAL_2D_R434_2026-11-01.md). |
| DRN-1/2، FE-1، BS-1/2 | headroom و debt drain، snapshot اتمی front-end و قطع/ریست برد بازند. در کد گزارش شده drain worker و مصرف‌کننده‌های کپی‌کننده وجود دارند؛ بازخوانی و آزمون قطع/overflow لازم است. |

### ریز ادعاها و طرح‌های Scope برای پیگیری جداگانه

این جدول صورت دقیق‌تر ادعا/پیشنهاد نویسنده است؛ مگر جایی که بالا «بازتولید» یا «سورس» نوشته شده، تأیید مستقل کد جاری نیست.

| شناسه | ادعا و پیشنهاد گزارش؛ دروازهٔ آزمون |
|---|---|
| CUR-1 | hold هشتصد میلی‌ثانیه و cursor لنگرشده به زمان داده می‌تواند در s/div کوچک به لبه snap کند؛ لنگر کسری نسبت به viewport و drag مالک view پیشنهاد شده. تست چند s/div و drag سه‌ثانیه‌ای. |
| CUR-2 | به‌روزرسانی cursor و pin محور دو cadence دارند و ممکن است crawl بسازند؛ یک clock با همان بازهٔ `SetXRange` پیشنهاد شده؛ مقایسهٔ پیکسل در Windows. |
| CUR-3 | offset برحسب ثانیه بعد از تغییر timebase ممکن است clamp شود؛ نسبت به عرض viewport پیشنهاد شده؛ زمان/واحد و حالت ثابت باید حفظ شوند. |
| CUR-4 | دو رویداد حرکت cursor می‌توانند دو readout پرهزینه در هر tick بسازند؛ coalescing و suppression حرکت برنامه‌ای، همراه با تست نرخ فراخوانی. |
| CUR-5 | هر کلیک چپ ممکن است drag cursor تلقی شود و `!=` اعشاری جابه‌جایی کوچک را کاربر فرض کند؛ hit-test و tolerance به‌جای تغییر بدون تست. |
| CRS-1…4 | exception از callback، رقابت UI readout، توقف loop در exception trigger و race فرضی نرخ/رندر؛ گزارش پیشنهاد log/coalesce، پیام fault و epoch مرزبندی‌شده دارد. علت crash ثابت نیست. |
| TRG-1 | در گزارش قدیمی مسیر normal/Single دادهٔ Setup/Hold را feed نمی‌کند؛ interface جفت و آزمون دوکانالهٔ مثبت/منفی پیشنهاد شده. مسیر فعلی و segmented جداگانه سنجیده شوند. |
| TRG-2 | تبدیل threshold داده ممکن است frontend کلاک را استفاده کند؛ تبدیل مجزا برای هر channel با تست probe/scale/offset متفاوت. |
| TRG-3 | **اصلاح مصنوعی:** Nth/Both در UI پذیرفته و در stream/search شمارش می‌شود؛ diagnostic صفر با هر دو جهت. متد واقعی و کنترل ساختگی **15/0**؛ file replay و Windows/برد بازند. |
| TRG-4 | hysteresis در خانواده‌های unified ممکن است اعمال نشود؛ تنظیم مشترک live/search و مرجع noise/threshold نیازمند طراحی است، نه اعمال مقدار حدسی. |
| TRG-5 | **اصلاح مصنوعی:** قبلاً جهت از UI خوانده می‌شد اما engine آن را برای Glitch نادیده می‌گرفت. Positive/Negative/Either با opt-in و migration preset قدیمی به Either، search/stream **9/0** و runner فیلترشدهٔ trigger **208/0، 189 skip**؛ frontend/invert و برد بازند. |
| TRG-6 | polarity عرض پالس قبلاً از edge و با قرارداد احتمالی معکوس برداشت می‌شد؛ معیار positive/negative و تست چهار condition لازم است. |
| TRG-7 | «armed و بدون trigger» ممکن است صفحهٔ خالی بدهد؛ وضعیت waiting، شمار examined و warning مبتنی بر داده پیشنهاد شده؛ window/runt/rise/fall/timeout تست شوند. |
| AUT-1 | Rescue موجود با Full Auto-set پیشنهادی فرق دارد؛ پیشنهاد جداگانه بدون جابه‌جاکردن traceهای visible و با تست نرخ/trigger/timebase. |
| RAT-1 | پیشنهادها: restart با gap، decimation ضد alias یا live-rate با فرمان/epoch؛ پیش‌نیاز همه، rate epoch در mirror، trigger، FFT/STFT، recorder و measurement است. |
| MTR-1 | برداشت min-edge **پس گرفته شد**؛ درخواست معتبر Hold/Snapshot نمایشی است که acquisition را متوقف نکند و بازگشت به live داشته باشد. |
| CAL-1/2/3 | AC/invert در برداشت کالیبراسیون، اعمال دوگانهٔ probe و کهنگی در اثر تغییر frontend؛ باید با قرارداد خام/engineering و منبع معتبر سنجیده شوند، نه منبع خارجی مفروض. |
| HW-1 / Expert clocks | اختلاف floor/round تخمینی اطلاعاتی است؛ clockهای مستقل، skew، اشتراک timer و calibration حین conversion با board لازم‌اند. هیچ ادعای اندازه‌گیری جدید نیست. |
| SM-1…5 | تفاوت domain جست‌وجو با invert/AC، mark کهنه، احتمال پاک‌شدن guide دیگر، کار UI و hysteresis. پیشنهاد raw-domain/برچسب، generation، clear هدفمند، worker و تطبیق trigger/search؛ هر اثر جداگانه بازتولید شود. |
| RF-1…5 | fold هر frame، هزینهٔ پیش از SciChart، قوانین envelope، زنجیرهٔ تبدیل و گزارش اشتباه GPU احتمالی. LEI، frame pacing و shadow comparison پیشنهادند؛ تعویض صرف renderer علاج اثبات‌شده نیست. |
| F1…5 | exception گیرنده و UI، teardown معطل، ledger در drain fault و bitness؛ کنترل exception، timeout/diagnostic و fault injection پیشنهادند و هیچ‌یک به‌تنهایی منشأ crash را ثابت نمی‌کند. |

بخش‌های خود گزارش که پوشش نداده‌اند: بخشی از transfer mode، `ProcessAcquiredChunk`، math/XY/persistence/mask/Zoom/history/save، reboot/unplug/silence، `fft_poll` و پهنای SDRAM. آنها صرفاً به‌خاطر نبود در گزارش سالم یا خراب اعلام نمی‌شوند.

## ۲. سشن Mixed Signal، Measurement و Signal Lab: `session_2/ocsfft_review.zip`

دو گزارش و سه برنامهٔ عددی PRBS و sine در بسته موجودند. موارد زیر وضعیت کل شناسه‌ها را جدا نگه می‌دارد. **باز** به معنی رد یا تأیید نهایی یک ادعای قدیمی نیست؛ قبل از تغییر، قرارداد و بازتولید جدید لازم است.

### Mixed Signal: MS-01…14

| شناسه | ارزیابی جاری / اقدام لازم |
|---|---|
| MS-01 | **سورس:** `MixedSignalWindow.ReevaluateAllMathCards` از کنترل‌های ظاهری و `Render` فراخوانی و `MsoSignalPeeler.Process` همگام اجرا می‌شود. جداسازی reconfigure/DSP، cache و worker دارای generation/cancel با تست UI و نتایج stale باز است. زمان انجماد ادعایی اندازه‌گیری نشده. |
| MS-02 | **سورس:** `MixedCapture` از `max(analogFs,digitalFs)` و interpolation استفاده می‌کند. حفظ داده/clock native و هم‌ترازی دیجیتال روی شبکهٔ آنالوگ برای محاسبه طرح است؛ skew واقعی نامعلوم بماند. |
| MS-03 | **جزئی/باز:** `MsoSignalPeeler` اکنون coarse/Welch تمام‌نرخ و FFT نزدیک حامل دارد؛ alias ناشی از stride هدفمند اصلاح و **19/0 مصنوعی** بررسی شد. leakage، رقابت قله‌ها و fallback رکورد بلند هنوز نیازمند مرجع مستقل‌اند؛ [`R484`](SCOPE_MSO_SPI_INTEGRITY_R484_2026-11-02.md). |
| MS-04 | باز: Cancel Ref و DC/intercept، ridge و delay؛ ورودی DC معلوم + reference + تأخیر و مرجع مستقل لازم است. |
| MS-05 | باز: ابهام π، timing و طول خروجی BPSK؛ DBPSK/sync word، BER و baud offset پیشنهادند، نه وعدهٔ سازگاری فعلی. |
| MS-06 | باز: ارتباط deviation، پهنای FM و LPF؛ قرارداد فیلدها و تست دامنه برای narrow/wide FM. |
| MS-07 | باز: fallback، ورودی non-finite، solver و شاخص lock؛ هر fallback باید بدون مقدار جعلی آشکار شود. |
| MS-08 | باز: تراز زمانی منابع، واحد مشتق/انتگرال، clamp تقسیم و NaN؛ تغییر واحد پیش‌فرض نیازمند سازگاری و fixture است. |
| MS-09 | باز: وابستگی کارت‌ها پس از حذف/افزودن و چرخه؛ تست ترتیب و مرتب‌سازی وابستگی پیشنهادی. |
| MS-10 | باز: captureهای آنالوگ و دیجیتال لزوماً هم‌زمان نیستند؛ skew بدون trigger/timestamp مشترک معلوم فرض نشود. |
| MS-11 | باز: ثابت‌های پهنای جستجو، padding و leakage؛ ابتدا بنچ و مرجع. |
| MS-12 | **جزئی اصلاح/باز:** `MixedCorrelationMath` آخرین لبهٔ صعودی آنالوگ پیش از دیجیتال را جفت می‌کند؛ lane خارج capture، آنالوگ غایب/نامعتبر و correlation چند burst اکنون صریحاً رد یا unknown می‌شوند؛ probe واقعی و UI ساختگی **15/0**. تأخیر منفی، offset، هم‌زمانی فیزیکی و fixture مستقل ±delay همچنان بازند. |
| MS-13 | **اصلاح:** سه فرمت عددی `0.1` در MSO/LA به `0.0` تغییر کرد؛ تست فرمت C# **۲/۰** و guard ساختاری **۲/۲**. |
| MS-14 | یادآوری اولویت MS-01/02/03 است، نه باگ مجزا. |

### Measurement: MM-01…15

| شناسه | ارزیابی جاری / اقدام لازم |
|---|---|
| MM-01 | **سورس:** `MeasurementSuiteWindow.RenderFullCapture` ابتدا `_rawSamples` را `ConditionWave` می‌کند و `RefreshMeasurementsOnly` از `_samples` استفاده می‌کند. تفکیک raw/filtered و نام‌گذاری مسیر باید قبل از تغییر با تست rise، overshoot و jitter تعیین شود. |
| MM-02 | **اصلاح محافظه‌کار و مصنوعی:** sine کاذب مستقل در C# **4/4→8/0** با sine/triangle/pulse؛ dwell heuristic است، نه تعریف IEEE یا تضمین برای همهٔ duty/noise/undersampling. مرجع عملی و coverage بازند. |
| MM-03 | باز: تعریف population/sample jitter و degrees-of-freedom، برچسب و مرجع آماری. |
| MM-04 | باز: ENOB وابسته به full-scale و دامنه؛ ورود FS یا برچسب صحیح و fixture. |
| MM-05 | باز: SineFit/alias/hint و معناداربودن SINAD؛ fixture موج‌های سینوسی و غیرسینوسی. |
| MM-06 | باز: notch فرکانس ثابت و padding برای فرکانس driftدار. |
| MM-07 | باز: lag/phase و محدودیت skew دو کانال؛ هم‌زمانی ورودی ابتدا روشن شود. |
| MM-08 | باز: محاسبهٔ سنگین روی UI و worker/cancel. |
| MM-09 | **سورس:** `_deep` در فایل پنجره نوشته می‌شود ولی خوانش دیگری در همان فایل یافت نشد؛ اثر، مصرف در فایل‌های دیگر و صحت الگوریتم را جدا اثبات کن. |
| MM-10 | **اصلاح مصنوعی:** redraw و polling پنجرهٔ تکراری دیگر N را افزایش نمی‌دهند، Reset صفر می‌گذارد، و پنجره‌های هم‌پوشان/σ population مشخص‌اند؛ متد واقعی با UI/hub ساختگی **8/0**. تغییر تنظیمات ممکن است تا Reset جمعیت را مخلوط کند؛ Windows باز است. |
| MM-11 | **جزئی/باز:** `UpdateRainflow` اکنون نمونه‌های تمام‌نرخ را با `AnalyzeBounded` مصرف می‌کند و بالاتر از سقف صریحاً رد می‌کند، نه stride؛ **12/0 و oracle 5001/5001**. threshold نویز و پذیرش ASTM/مرجع عملی بازند؛ [`R457`](MEASUREMENT_DECODERS_SPI_R457_2026-11-02.md). |
| MM-12 | **محافظه‌کارانه و مصنوعی:** تطبیق run، subscription، نسخهٔ کانال، طول، نرخ و end-position و در triggered کلید window؛ reference فایل از همان فایل با نرخ/طول برابر. primary/reference واقعی استخراج‌شده با hub واقعی و feed ساختگی **13/0**؛ equal software position اثبات skew یا sync فیزیکی نیست. مرجع دمو تأخیر دوری تقریبی است، نه سیگنال مستقل. |
| MM-13 | باز: تفاوت قرارداد NaN در ThresholdMath/Analyze، ورودی نامعتبر و پیام صریح. |
| MM-14 | باز: هارمونیک alias، scalloping اسپور در SFDR و انتخاب بزرگ‌ترین bin به‌عنوان fundamental؛ مقیاس dB/Parseval در گزارش درست دانسته شده؛ مرجع طیفی مستقل لازم است. |
| MM-15 | **جزئی:** `0*NaN` در cycle Vpp و واحد slew منفی بازتولید و اصلاح شدند؛ متد واقعی با host ساختگی **6/0**. واریانس histogram، تصحیح Sheppard و comment دمو بازند. |

### Signal Lab و Editor: SL-01…31

| شناسه | ارزیابی جاری / اقدام لازم |
|---|---|
| SL-01 | **اصلاح:** سه mask PN23/25/30 اصلاح و دوره به‌صورت جبر GF(2) **۴۶/۴۶** اثبات شد؛ C# **۱۰/۰** شامل prefix/reset/chunk. maximal period معادل interoperability با BERT استاندارد یا waveform برد نیست. |
| SL-02 | **اصلاح:** reset هر view جفت I/Q، seed، فاز، symbol، mailbox و شمارندهٔ هر دو را بازمی‌گرداند؛ C# **۹/۰**. |
| SL-03 | **جزئی/باز:** رفتار mailbox و reset مستند و آزموده شد؛ قرارداد استفاده از viewها با count نامساوی و همهٔ مصرف‌کننده‌ها نیازمند بررسی مستقل است. |
| SL-04 | **بسته (R570، شاهد موجود):** هم‌دوسی/درز فرکانس با قانون درز حلقه و انتخاب طول جوش قفل شد — seam snap در خطوط ۷۶–۷۷ (`21.333` سیکل → `1008` نمونه، و `20.833` سیکل بی‌درز)، و بخش‌های تأییدشدهٔ `Loop seam law and table grid (R549)`، `Seam and grid battery (R561)` و `Sweep phase origin and decimal period (R545)`. > ادعای «نرخ واقعی DAC» با این ردیف **سنجیده نمی‌شود** و به مسیر سخت‌افزار می‌ماند. |
| SL-05 | **بسته (R581، اجرای مالک `6308/0`):** همان بخش `Live budget and rate ceiling (R572)` — سقف عددی نرخ، کلمپ حداقل/حداکثر، یکنوایی، و ظرفیت پوشانندهٔ نرخ، همه با عدد از قرارداد. > افت ZOH روی سخت‌افزار ادعا نمی‌شود. |
| SL-06 | **اصلاح (R537 + R540):** فرکانس آنی/گام فاز FM/PM که به Nyquist می‌رسد صریح رد می‌شود (R537)؛ دامنهٔ مؤثر AM/DSB-SC/Sum/FM/PM و تون سینوسی با فرم بسته محاسبه می‌شود و رابط آن را با برچسب «computed from the recipe, not measured» و dBm فقط روی بار اعلام‌شده نشان می‌دهد؛ oracle موج واقعی **۵/۵**، Core **۳۲/۰**، جهش **۲۳/۲۳**، رابط جعلی **۲۲/۰** و جهش آن **۱۳/۱۳**. sideband-alias و rail واقعی DAC خارج از متن این ردیف‌اند و باز می‌مانند. |
| SL-07 | **اصلاح:** فقط uniform دقیقاً صفر به midpoint غیرصفر نگاشت می‌شود؛ پارامترهای non-finite رد می‌شوند. C# **۵/۰**؛ باقی توزیع و seed تغییر داده نشده است. |
| SL-08 | **اصلاح:** `Sample` در اولین NaN/Infinity با index خطای صریح می‌دهد و جدول ناقص بازنمی‌گرداند؛ scalar و hold-last کانالی حفظ شدند. C# **۸/۰**. |
| SL-09 | **جزئی/باز:** `SignalRecipe.TryDurationSamples` برای مقدار non-finite و کران `2^63` guard دارد و **16/0** آزموده شده؛ truncation تاریخی عمداً حفظ است. درخواست rounding و جلوگیری از drift، با قرارداد نیم‌نمونه و سازگاری قبلی هنوز تعیین تکلیف نشده است؛ [`R441`](REPORTED_SELFTEST_R441_2026-11-02.md). |
| SL-10 | **بسته (R547، تأیید R551):** اندازه‌گیری با seed و پنجرهٔ ثابت قفل شد — `fs=10k`, `noiseRms=0.1`, پنجرهٔ `100k`, seedهای `4242`/`99`: همان seed همان نویز بیت‌به‌بیت، `Reset()` پنجره را بازمی‌گرداند، RMS سفید `0.100 ± 3%`، قطع `fs/2` passthrough دقیق، low-pass نرمال‌شده `0.09–0.11` و بدون نرمال‌سازی `< 0.08`. شاهد: Self-Test ‏**5203/0**، بخش `Filtered noise RMS, fixed seed and window (R547/SL-10)` (۸ بررسی). |
| SL-11 | **بسته (R545، تأیید R546):** مبدأ فاز قفل شد — سازندهٔ قدیمی advance-first (`sample 0 = sin(step)`)، `zeroPhase` دقیقاً صفر، DC بعد از فاز؛ و دورهٔ اعشاری (`0.1` / `0.0333` = ۳۳۳ نمونه / `0.03335` = ۳۳۳٫۵) کریر را بازتنظیم نمی‌کند (سه دوره، یک موج تا `1e-15`). شاهد: Self-Test ‏**5168/0**، بخش `Sweep phase origin and decimal period (R545/SL-11)` (۵ بررسی). |
| SL-12 | **بسته (R570، شاهد موجود):** قرارداد فاز مثلث در خطوط ۲۳–۲۴ (`triangle starts -1`، `triangle midpoint 0`)، و قانون alias در خطوط ۲۰۴–۲۰۵ (`R50`): هارمونیک‌های بالاتر از Nyquist در جای aliased‌شان با همان دامنه پیدا می‌شوند و `Extract(EnableAliasing = true)` همان نتیجهٔ مسیر دیگر را می‌دهد. |
| SL-13 | **بسته (R581، اجرای مالک `6308/0`):** بخش‌های `Live budget and rate ceiling (R572)` و `Frame decoder accounting (R574)` با ۱۷ بررسی سبز — بودجهٔ tick، کلمپ‌ها، ضریب catch-up `3×`، سقف ≈`12.8 MS/s`، و حساب‌داری decoder که با آشغال استثنا نمی‌دهد. > underrun زمان‌دار و رینگ WPF ادعا نمی‌شود. |
| SL-14 | **بسته (R544، تأیید R546):** قرارداد واقعی قفل شد — `ComputeMath` فقط طول برابر می‌پذیرد و tail نابرابر را **با نام** رد می‌کند (`A=3, B=2`)، پس «صفر شدن tail» هرگز رفتار نبود؛ عمق AM ثابت `0.5`، soft clip `3*tanh((A+B)/3)` با سقف عددمحور `3`. شاهد: Self-Test ‏**5168/0**، بخش `Signal Lab math contract (R544/SL-14)` (۷ بررسی). |
| SL-15 | **بسته (R569، شاهد موجود در اجرای مالک):** EVM روی مرجع توان واحد (`100·sqrt(2)·0.01 = 1.41421%`) و خوانش بی‌نهایت برای خطای صفر (خط ۴۱۱۴)، `MER = 10·log10(mean|r|²/mean|e|²)` (خط ۴۱۱۵)، CCDF با توان‌های `[1,1,1,9]` (خط ۴۱۱۷)، و جریان QPSK تمیز با `EVM 0، MER +inf، BER 0` (خط ۴۱۲۳). |
| SL-16 | **اصلاح عددی/مصنوعی R448:** guard و کران NDTR/min/max، جست‌وجوی تضمین‌شدهٔ عامل‌های مجاز در دامنهٔ int حفظ‌شده و پرهیز از exact کاذب؛ oracle گویا **160/160** و انتخاب جدول **6/6**. نرخ، clock و pin فیزیکی هنوز اندازه‌گیری نشده‌اند. |
| SL-17 | **بسته (R569، شاهد موجود):** resample خطی با گنبد نقطهٔ پایان (`[0,10] -> [0, 2.5, 5, 7.5, 10]`، خط ۶۲) و درز دوره‌ای (خط ۶۳)؛ period estimation با first-return cut که ۶۰ Hz را کامل loop می‌کند و snap را در سیکل ناقص رد می‌کند (خط ۱۲۱). > یادداشت: مسیر anti-alias/decimation ردیف جدا می‌ماند. |
| SL-18 | **بسته (R581، اجرای مالک `6308/0`):** بخش `Spectral line coherence (R573)` با ۱۵ بررسی سبز — خط روی شبکه بی‌درز و خط `1234 Hz` درزدار، RMS `0.70711`، چرخش فاز بدون تغییر RMS/قله، جمع توانی دو خط، و پنج رد ورودی. > unipolar PWM (نقطهٔ کد پیدا نشد) و فعال‌شدن پنهان B در UI ادعا نمی‌شود. |
| SL-19 | **اصلاح:** دورهٔ برابر مدت burst به‌جای `Wait(0)` بدون فاصله تولید می‌شود؛ C# **۹/۰** همراه SL-20، شامل مساوی، فاصلهٔ مثبت، chunk و reset. |
| SL-20 | **جزئی:** نمونه‌های hold در `SamplesEmitted` شمرده می‌شوند؛ phase-continuous در repeat عمداً حفظ شده و الزام reset هر تکرار هنوز تصمیم محصول است. |
| SL-21/22 | باز: کیفیت upsample صوت و ساخت spectrum روی UI؛ بنچ/worker و کیفیت قبل از تغییر. |
| SL-23 | گزارش خود موارد SNR، WaveOut layout، speaker ring و چند مولد را صحیح ارزیابی کرده؛ باگ جدید محسوب نشوند، اما مستقلاً همه بازآزمایی نشدند. |
| SL-24 | **اصلاح:** Undo/Redo جدول جاری را clone و نرخ/source note را همراه snapshot بازمی‌گرداند؛ C# **۱۳/۰** شامل مدل ۱۰٬۰۰۰ عملیات، fake-UI **۷/۰**، structural **۱۲/۱۲** و mirror **۱۷/۱۷**. history هر کانال جداست؛ copy مقصد، swap و tracked build هدف را invalidate می‌کنند. تنظیمات خروجی مانند scale/offset/invert/range fit داخل history نیستند و UI صریح می‌گوید. XAML/WPF واقعی اجرا نشده است. |
| SL-25 | **اصلاح محافظه‌کار و مصنوعی:** بازگشت کاذب plateau در C# بازتولید و continuation/excursion به آن افزوده شد؛ **6/18→24/0** و دو جهش. cut معتبر ممکن است به‌دلیل شواهد ناکافی رد شود؛ period و pin واقعی بازند. |
| SL-26 | **بسته (شاهد در Self-Test، build R282.538):** هر دو قرارداد pin شده‌اند — `arb ops: resample is endpoint-inclusive linear ([0,10] -> [0, 2.5, 5, 7.5, 10])` و `arb ops: periodic resample interpolates the last-to-first seam; fixed fs changes period`؛ مصرف‌کننده‌ها (Arb ops) روی همین دو مسیر کار می‌کنند. |
| SL-27 | **بسته (R569، شاهد موجود):** میانگین متحرک مرکزگرا با لبه‌های ناقص (`[5, 3.33, 6.67, 5]`، خط ۳۳۳)، حالت دوره‌ای روی درز (خط ۳۳۴)، پنجرهٔ ۱ به‌عنوان اتحاد (خط ۳۳۵). > ادعای پیچیدگی O(N) با benchmark سنجیده نشد و ادعا نمی‌شود. |
| SL-28 | **بسته (R581، اجرای مالک `6308/0`):** بخش `DC offset default and samples (R571/SL-28)` با ۸ بررسی سبز — پیش‌فرض صفر، گردش دیکشنری، فایل بدون کلید → صفر، میانگین `0.250` روی ده سیکل، `Vpp` نمونه‌برداری‌شده `1.902113`، منبع بی‌محتوا = offset، offset منفی `-0.5`، بازگشت RMS نویز، و سویپ با offset. > ریل DAC ادعا نمی‌شود. |
| SL-29 | **اصلاح با قرارداد صریح:** parser sweep/Arb/FSK توکن نامعتبر و non-finite را با index رد می‌کند و جدول جزئی نمی‌دهد. comma/semicolon/whitespace جداکننده‌اند؛ `1,25` دو مقدار است و tooltip هشدار می‌دهد. C# **10/10** و wiring **2/2**؛ UI واقعی هنوز اجرا نشده است. |
| SL-30 | **بسته (شاهد در Self-Test، build R282.538):** anchor مرکزی با لبه‌های جزئی و حالت دوره‌ای با درز، هر دو عددی pin شده‌اند — `arb smooth: the centered moving average with partial edges ([0,10,0,10] w3 -> [5, 3.33, 6.67, 5])`، `arb smooth: periodic mode averages across the seam instead of partial edges`، `arb smooth: window 1 is the identity`. |
| SL-31 | گزارش presets و UI آموزشی را Info دانسته و منطق grade را نخوانده؛ مورد باگ اثبات‌شده نیست. |
| SL-32 | **اصلاح (R541، تأیید R543):** sideband بالای AM/DSB-SC که به Nyquist می‌رسد یا از آن می‌گذرد اکنون در `SignalRecipe.Validate()` صریح رد می‌شود (پیش‌تر بی‌صدا alias می‌شد). قاعده فقط برای مدولاتور تک-تون؛ دو-تون/جدول/نویز/لایه بی‌صدا. شاهد مالک: Self-Test ‏**5156/0** با بخش `AM/DSB upper sideband against Nyquist` (۶ تست، شامل موج کنترل که نشان می‌دهد انرژی ۴۵۰۰ از склад می‌آید). |

ایده‌های این سشن، نه تغییرات انجام‌شده: خودراستی‌آزمایی recipe، سنتز coherent و پیش‌جبران ZOH، band-limited oscillator/DDS، دادهٔ واقعی با pulse shaping، بردار ground-truth Peeler، تزریق نقص seedدار، dither/noise shaping و پخش ring-buffer با underrun. بدون اثبات عددی/بردی وارد مسیر واقعی نشوند.

## ۳. سشن LA / Digital Output / offload: `session_3/OcsFFT_Debug_Package.zip`

### شواهد و مرزها

گزارش‌های LA/DO، راهنماهای round 2…7، master spec، `backlog.csv` با B01…B30، `golden/vectors_all.json` با ۲۶ بردار، جدول بایت‌به‌بایت wire، و twin C همراه fuzz/encoder مستقل از پروژه مرور شدند. در scratch، twin C گزارش با تخفیف دو هشدار NEC کامپایل و با ASan/UBSan اجرا شد: **27/0** شامل ۲۶ بردار و ۳۰۰ جریان fuzz، و wire **26/0**. مقایسهٔ محدود مستقیم C پیشنهادی با C# برای SPI، **11/11 assertion شامل ناسازگاری‌های عمدی** نشان داد؛ هیچ‌کدام firmware محصول یا برد نیست. بیشتر بردارها internal-roundtrip و CAN-FD صریحاً provisional است؛ صرف round-trip یک generator/parser مشترک اثبات انطباق با استاندارد نیست. شمارش پروتکل‌های لایه‌ای با تعداد فایل‌های decoder یکسان فرض نشود. کاهش حجم ادعایی در خود گزارش اصلاح شده: بر بردارهای کوتاه RLE حدود ۱٫۷ تا ۱۶ برابر با header، نه ۲۰ تا ۱۰۰ برابر تضمین‌شده روی ترافیک واقعی.

از قبل در LA محصول گزینه‌های word spans، bit grid و bit values وجود دارد؛ گزارش اولیهٔ «عدم وجود کامل» را خود بسته اصلاح کرده است. `NativeProtocolGuides` در Lab بر metadata صریح تکیه دارد؛ مرز bit را با تقسیم دلخواه span، گروه را از هم‌پوشانی و continuity را از telemetry حدس نزن. نمایش `Reconstructed` را از دادهٔ raw، معین و provenanceدار جدا کن. Port H برد فعلی تنها گروه متصل است؛ Port D و خطوط بدون اتصال خاموش بمانند و پشتیبانی نرم‌افزاری ۱۶ lane حفظ شود. SPI، از جمله پرسرعت، یکی از مسیرهای فعال است؛ ظرفیت فیزیکی اندازه‌گیری نشده.

### شناسه‌های خام و موارد خارج از backlog نهایی

شناسه‌های گزارش اولیه به ردیف‌های B جدول بعدی نگاشت می‌شوند؛ این فهرست مانع گم‌شدن مواردی است که در جمع‌بندی B01…B30 ادغام یا کنار گذاشته شده‌اند. سطح «باز» یعنی هنوز با fixture/سورس جاری یا برد مستقل اثبات نشده، نه تأیید گزارش قدیمی.

| شناسهٔ گزارش | موضوع و گام پیشنهادی |
|---|---|
| LA-FW-01 | RLE نمونه‌ای و فرض کش‌نشدن SDRAM → B01/B13؛ MPU/cache و coherence با اندازه‌گیری و پیکربندی برد سنجیده شوند. |
| LA-FW-02 | ظرفیت حلقه و lap چندگانه → B02؛ DBM/ISR، شمارندهٔ مطلق و مالکیت buffer بدون ادعای zero-loss طراحی شوند. |
| LA-FW-03/04 | تخلیهٔ صف در overrun و dropped تخمینی → B03/B02؛ صف پذیرفته‌شده و مقدار گم‌شدهٔ واقعاً معلوم باید متمایز شوند. |
| LA-FW-05/06 | بودجهٔ RLE/شبکه و descriptor/pbuf → B12؛ مرجع، نرخ/edge واقعی و تنظیم شبکهٔ session دیگر باید اندازه‌گیری شوند. |
| LA-FW-07 | احتمال ازدست‌رفتن tail هنگام Stop → B02/B03؛ مرز توقف و آخرین نمونه در fixture/برد شمرده شود. |
| LA-FW-08/09 | طول ناحیهٔ SDRAM در linker و امکان سرویس درخواست DMA در ۲۰ MS/s → B10/B11/B28؛ مشخصات سخت‌افزار و load مستقل لازم‌اند. |
| LA-HOST-01/05 | توقف push با loss/sequence و فشار صف → B04؛ کد جاری هم `netGap` دارد هم در دو خطای نامعلوم throw می‌کند. ادامه نباید طول gap را جعل کند. |
| LA-HOST-02/08 | decode روی UI و پنجرهٔ محدود/بدون state → B06/B13/B15؛ worker افزایشی با seam و generation. |
| LA-HOST-03/06 | فقدان طول gap و مرز contiguous → B05/B17/B23؛ timeline و export باید gap معلوم/نامعلوم را صریح نگه دارند. |
| LA-HOST-04/07 | expand/کپی و هزینهٔ رسم/آمار → B16/B17/B18؛ pooling/LOD فقط پس از حفظ داده و سنجش allocation. |
| DO-01 / DO-FW-01/02 | نسبت نرخ LA به الگو، حافظهٔ pattern و محدودیت چند تایمر → B19/B21؛ این مجموعه به نمونه‌برداری یا پین واقعی ادعا ندارد. |
| DO-HOST-01/02 | downgrade/sync و رهاشدن hold → B20؛ اصلاح transport/UI با fixture مصنوعی انجام شده، callerهای دیگر و برد بازند. |
| DO-HOST-03 | **جزئی اصلاح مصنوعی:** ۱۲۷ بایت در مدل فعلی در یک جدول جا می‌گیرد و ۱۲۸ بایت TX اتمیک رد می‌شود؛ preview مصنوعی byte/mode را مقایسه می‌کند. transaction طولانی‌تر، continuation بدون شکست CS و سرعت واقعی برد همچنان بازند. |
| DO-HOST-04/05 | jitter زمان‌بندی میزبان و checksum ضعیف → B20؛ قرارداد زمان و integrity و سازگاری هر پروتکل جدا سنجیده شود. |
| CAP-01…04 | discard در gap، سقف عمق، STOP میزبان/RTT و پیام خطا → B22/B04/B08؛ capture ناقص صریح و event پایان با حفظ دادهٔ پذیرفته‌شده بررسی شوند. |
| DEC-01…06 | **جزئی:** Modbus/LIN/1-Wire مصنوعی **19/0**؛ SPI چهار mode، ۱۱۲ ترکیب و gap/عدم‌قطعیت **42/0**. استقلال استاندارد، seam سایر decoderها و board بازند؛ SPI پرسرعت فعال است، نه تعویق. |
| X-01…03 | مسیر recovery `0x06`، reset timer و تشخیص HAL → B08؛ refusalهای مجزای فعلی موجودند، reset/timing واقعی اثبات نشده. |
| X-04…06 | هزینهٔ صف/LOH، محور زمان در gap و حد رسم به‌ازای عرض → B17/B05/B16؛ باید با gap و viewport مستقل آزمایش شوند. |
| XFER K>8 | **اصلاح با fixture مصنوعی:** threshold متناسب با حداکثر payload قابل‌تولید، رد K>2048 پیش از arm و host SET، flush پنجرهٔ کامل و حساب tail، و هم‌ترازی پس از loss اجرا شدند؛ host **288/288** عادی و sanitizer، oracle مستقل **270 حالت** و mirror **154/154**. آزمایش board و نمونه‌های میان آخرین Poll و توقف فیزیکی بازند؛ MAXPERF در mirror نیست. |
| ADC 8-bit / packing / MaxPerf | گزارش احتمال ناسازگاری رزولوشن و بسته‌بندی، و توقف ADC/DAC/pattern در MaxPerf و ایدهٔ restore را مطرح کرده؛ **باز و خارج از رفع این مجموعه**. بازیابی خودکار خروجی ممکن است خطرناک باشد و نیازمند قرارداد و اجازهٔ مستقل است. |
| N-01…09 | backend `printf`، `HAL_Delay(3)`، شبکه، مدت poll، invalidation UART، هزینهٔ FFT، SDRAM، NVIC و مقیاس UI/ذخیره؛ `HAL_Delay(3)` در سورس جاری دیده شد، سایر آثار/فرض‌ها بدون فایل تولیدشده یا سنجش جدا قطعیت ندارند. کار شبکه به session دیگر سپرده شده و درخواست فایل تکرار نمی‌شود. |

### وضعیت B01…B30 نسبت به محصول جاری

| ID | ارزیابی و دروازهٔ بعدی |
|---|---|
| B01 | باز: MPU/cache و پهنای SDRAM؛ اعمال setting پیشنهادی فقط پس از دیتاشیت/bench و سنجش DWT، نه از روی گزارش قدیمی. |
| B02 | باز: ظرفیت و lap حلقهٔ LA و شمارندهٔ دقیق؛ بررسی ISR/CT/NDTR و تست چند wrap، stall و overflow، سپس برد. |
| B03 | باز: رفتار صف RLE و gap دقیق را در کد جاری و fixture صف/overflow دوباره بسنج؛ بدون proof روی برد «zero loss» اعلام نکن. |
| B04 | **جزئی و اصلاح مهم نسبت به نسخهٔ گزارش:** `EnfDevice.Logic.WaitDequeueLogicStreamPush` قبلاً `netGap = First-(expected+dropped)` دارد، ولی برای sequence گمشده/queue overflow هنوز آگاهانه throw می‌کند؛ UI نیز می‌گوید push هنگام loss متوقف می‌شود. حذف throw بدون قرارداد loss-only event می‌تواند تعداد نامعلوم را جعل کند. |
| B05 | باز: طول/ایندکس ۶۴بیتی gap در LiveRecord، CSV/VCD و زمان فشرده‌نشده؛ UI فعلی مواردی با «missing durations unknown» و export بدون marker را صریح می‌گوید. |
| B06 | باز: decoder incremental خارج UI، snapshot و backpressure؛ timer UI در سورسِ جاری هست؛ ولی `LiveDecodeMaxSamples=250000` **دیگر نیست** — فراخوانش را R603 برداشت و خودِ ثابت را R641 حذف کرد، پس این سطر از گزارشِ اصلی منسوخ است. |
| B07 | باز: printf/HAL_Delay در مسیر firmware و logging غیرمسدودکننده؛ زمان‌بندی را با DWT روی برد بسنج. |
| B08 | **جزئی:** `enf_logic.c` قبلاً `logic_refusal` و زیرکدهای DMA/TIMER دارد؛ ادعای نبود کامل تشخیص منسوخ است. جزئیات HAL error، reset تایمر و ۵۰ Arm/Stop روی برد هنوز بررسی نشده‌اند. |
| B09 | باز: priority/latency ISR پس از تعیین معماری DMA و بررسی پیکربندی واقعی، نه اعمال اعداد پیشنهادی کورکورانه. |
| B10 | باز: عرض/align/burst DMA و تناسب با GPIO/حافظه و پین‌های متصل؛ اصلاح بدون بنچ/board خطرناک است. |
| B11 | باز: FMC/SDRAM در برابر چیپ واقعی و refresh؛ پهنای باس گزارش فرض configuration قدیمی است. |
| B12 | باز: بودجهٔ ارسال، RLE queue، lwIP و descriptor؛ اندازه‌گیری دستگاه و نمایش loss واقعی. |
| B13 | باز: پورت edge extraction، FIFO و scheduler به firmware تنها پس از صحت و بودجهٔ measured. فایل twin مستقیماً به firmware کپی نشده. |
| B14 | باز: wire encoder گزارش فقط در twin؛ شناسه‌ها، نسخه/capability، حد طول، backward compatibility، overflow و برد لازم‌اند. |
| B15 | باز: `IDecodeSource`، پارسر host، provenance raw/reconstructed، fallback نرم‌افزاری صریح و برابری رکوردها/markerها. |
| B16 | جزئی آزمایشی: موتور بومی 2D و راهنماهای Lab هست، نه replacement LA؛ LOD/hover، تعداد بالا و benchmark/Windows/metadata واقعی بازند. |
| B17 | باز: ساختار LiveRecord/pressure و RLE/Pool با gap و ownership؛ کوچک‌کردن صرف نمایش نباید data را حذف کند. |
| B18 | باز: هرم لبه و پیمایش chunk، آزمون loss/order و benchmark واقعی. |
| B19 | باز: نسبت نرخ LA به خروجی و هشدار هم‌فاز؛ بدون فرض سیم/منبع خارجی. |
| B20 | **جزئی اصلاح‌شده در این مجموعه:** برای transport encoder، fallback بی‌صدای finite/hold حذف، echo و mask دقیق کنترل شد؛ UI روی error/cancel توقف best-effort و گزارش ACK دارد. fixture transport **۱۷/۰** و fake-UI **۸/۰**؛ callerهای مستقل، همهٔ پنجره‌های DO و وضعیت فیزیکی پین نیازمند بررسی‌اند. ACK مدرک توقف یا skew فیزیکی نیست. |
| B21 | باز: محل حافظهٔ pattern و cache/jitter بعد از اندازه‌گیری واقعی. |
| B22 | باز: triggered capture، discontinuity و سقف deep capture با firmware/host و memory budget واقعی. |
| B23 | باز: seam-aware برای پروتکل‌های نام‌برده؛ هیچ فریم نباید از gap نامعلوم عبور کند. |
| B24 | **جزئی/باز:** هر ۲۶ بردار گزارش به probeهای C# رسیده‌اند: ۱۴ بردار قبلی و ۱۲ بردار دیگر با **12/0 assertion**؛ دو assertion عمداً اختلاف CRC17 مربوط به CAN-FD و نام Manchester را ثبت می‌کنند، نه انطباق استاندارد. هفت بردار انتخابی UART/I²C و Modbus/LIN/1-Wire و چهار SPI از نظر ساختار JSON با v0.11 برابرند؛ همهٔ metadata، استاندارد و برد مستقل تأیید نشده‌اند. چهار mode SPI، LSB، gap، CS و طول همچنان برای parity/offload مهم‌اند؛ [مرجع v0.11](DEBUGS_V011_REFERENCE_2026-11-02.md)، [`R457`](MEASUREMENT_DECODERS_SPI_R457_2026-11-02.md). |
| B25 | باز: trigger/search/statistics/detect سخت‌افزاری بعد از integrity و fixture مستقل. |
| B26 | باز: LIN auto-baud/timeout، Modbus/DMX tick، CAN error، SMBus کامل و خلاصهٔ I²S/Parallel؛ ادعای پوشش twin کافی نیست. |
| B27 | باز: بردار CAN-FD provisional با مرجع مستقل یا ضبط معتبر بازبینی شود؛ قبل از آن انطباق ادعا نشود. |
| B28 | باز: ظرفیت واقعی و DWT/ISR CPU روی برد، نه تخمین sandbox. |
| B29 | باز: CI امن و fuzz طولانی برای twin/پورت پس از review مجوز، ورودی‌های trust boundary، محدودیت منابع و خروجی. |
| B30 | باز: مرور تکمیلی DMA/TIM/ADC/USART و histogram زمان poll، با تفکیک کار sessionهای موازی. |

### ترتیب فنی مشروط

۱. حل و آزمون conservation و gap در START/LA، همراه با محدودیت لینک و overflow آشکار؛ بعد recorder و shadow render. ۲. مقایسهٔ golden انتخاب‌شده با C#، سپس حداقل یک offload عمودی کوچک با version/caps/wire و fallback بدون حذف raw؛ افزایش پروتکل‌ها فقط بعد از برابری، seam و budget. ۳. native 2D موازی با provenance واقعی/recipe و امکان بازگشت، نه حذف SciChart. ۴. MSO/measurement/Signal Lab با fixture عددی و benchmark مستقل. این ترتیب مانع کار موازی نیست، اما هیچ‌کدام تضمین zero loss یا آمادگی hardware decode نیستند. فقط چارت 3D رباتیک معوق است؛ 3D طیف/STFT غیررباتیک در دامنه باقی می‌ماند.
