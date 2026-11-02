<div dir="rtl" align="right">

# ادامهٔ ADC: خطای START، هشدار build و بسته‌بندی نمونه‌ها — ۲۰۲۶-۱۱-۰۲

این سند وضعیت جدیدتر از [ادامهٔ integrity](INTEGRITY_CONTINUATION_2026-11-02.md) و مکمل [مرجع سه گزارش](DEBUGS_V011_REFERENCE_2026-11-02.md) است. ردیف جداگانهٔ <code dir="ltr">ADC-PACK-E4</code> **باز** است و به مجموع ۱۶۲ ردیف هم‌پوشان تاریخی اضافه نشده است. این متن شواهد گزارش کاربر، مدل/میزبان و برد واقعی را از هم جدا می‌کند.

## گزارش تازهٔ کاربر

کاربر صراحتاً گزارش کرد: <code dir="ltr">Core self-test — Passed: 5127 Failed: 0</code>، رفع مشکل ۸‌بیت، کارکرد Scope در ۱۰/۱۲/۱۴ بیت با تیک Packed RAW روشن و خاموش، و موفقیت Capture/Native snapshot لاجیک. نسخه، تعداد skip، revision برد و firmware فلش‌شده مشخص نیستند و معلوم نیست در تست Scope واقعاً packet فشرده مذاکره یا دیده شده باشد. علت مشکل LA بالای ۱ MS/s نیز ثابت نشده است. این گزارش‌ها را به commit یا علت خاص نسبت نمی‌دهیم و از آنها صحت ولتاژ فیزیکی، پنج aggregate یا zero-loss نتیجه نمی‌گیریم. گزارش قبلی <code dir="ltr">selftest.txt</code> با دو skip جداگانه است؛ آزمون‌های موفق قبلی را بی‌دلیل تکرار نکنید.

## شواهد و اصلاح START

- کاربر گزارش کرد Scope با انتخاب ADC هشت‌بیت در <code dir="ltr">START</code> کد <code dir="ltr">0x03</code> می‌دهد. این کد به‌تنهایی مرحلهٔ خرابی را مشخص نمی‌کند. گزارش Windows او build موفق با ۱۲ هشدار و self-test برابر **5127/0** است؛ نسخه و skipهای آن گزارش تازه مشخص نیستند. فایل پیشین <code dir="ltr">selftest.txt</code> جداگانه مربوط به <code dir="ltr">R282.484</code> با 5127/0 و دو placeholder skipped است؛ این دو گزارش را یکی یا منتسب به commit تازه نکنید.
- در پروژهٔ Cube موجود در مخزن، HAL برای H743 مقدار ثابت API هشت‌بیت را <code dir="ltr">100b</code> نگه می‌دارد، اما روی revision بالاتر از Y مقدار واقعی <code dir="ltr">CFGR.RES</code> را <code dir="ltr">111b</code> می‌نویسد. مقایسهٔ قبلی مقدار صحیح این revision را رد می‌کرد؛ اصلاح متناسب با همان شرط HAL است و readback خراب همچنان رد می‌شود. این نقص در مدل بازتولید شد، اما revision سیلیکون، HAL/firmware فلش‌شده و علت واقعی همان خطای برد هنوز معلوم نیستند. سایر خطاهای تنظیم نرخ، mask، رزولوشن یا مراحل HAL نیز می‌توانند <code dir="ltr">0x03</code> بدهند. [بازسازی و چهار mutation](../tools/AdcRevisionProbe/README.md).
- firmware جدید می‌تواند در پاسخ خطا یک بدنهٔ تشخیصی نسخه‌دار و اختیاری بدهد: مرحله، موتور، رزولوشن، وضعیت HAL، revision و readback/expected. برای مقادیر در دسترس‌نبوده sentinel صریح دارد. میزبان بدنهٔ معتبر را نشان می‌دهد و بدنهٔ غایب/ناشناخته به حالت نامشخص برمی‌گردد؛ reply موفق و SID تغییر نکرده‌اند. host قدیمی با پاسخ جدید فقط روی برد ساختگی کنترل شد، نه روی دستگاه فیزیکی.
- بعد از افزودن helper بسته‌بندی، رگرسیون host firmware در هر اجرای عادی و ASan/UBSan **292/292**، parity **27/27** و port stub **213/213** بود. probe پاسخ START **53/53** و جهش‌های تشخیص **8/8** و readback **4/4** پیش‌تر روی سورس مربوط پاس شدند. اینها build ARM، flash یا اجرای برد نیستند.

## دوازده هشدار

شش فیلد کنترل برد ساختگی فقط با reflection تنظیم می‌شدند و هشدار <code dir="ltr">CS0649</code> هر کدام برای دو target تکرار شده بود. مقداردهی صریح با همان مقدار پیش‌فرض انجام شد، نه تغییر رفتار. چهار target غیر WPF با referenceهای لینوکس ساخته شدند، Transport با <code dir="ltr">-warnaserror:0649</code> گذشت، finite-record fake برابر **23/23** و جهش‌های منتخب **7/7** بودند. build Windows/net10 پس از این اصلاح هنوز توسط ما اجرا نشده است؛ بقیهٔ هشدارهای احتمالی را مستقل گزارش کنید.

## بسته‌بندی: گزارش، وضعیت واقعی و اندازه‌ها

پیشنهاد در <code dir="ltr">Debugs_v0.11.zip → session_3_logic → LA_Round3_HW_Decode_ADC_Guide_fa.md §E.4</code> بود، اگرچه master دیجیتال نهایی ADC را از دامنهٔ خودش بیرون گذاشته بود. درخواست فعلی کاربر آن را وارد دامنهٔ فعال می‌کند.

| انتخاب RAW | مسیر فعال فعلی | گروه پیشنهادی | صرفه‌جویی حسابی payload نسبت به مسیر فعلی |
|---|---|---|---|
| ۸ | I8 signed، یک بایت/نمونه | ۱ نمونه/۱ بایت | صفر؛ همین حالا فشرده است |
| ۱۰ | I16 signed، دو بایت/نمونه | ۴ نمونه/۵ بایت | ۳۷٫۵٪ |
| ۱۲ | I16 signed، دو بایت/نمونه | ۲ نمونه/۳ بایت | ۲۵٪ |
| ۱۴ | I16 signed، دو بایت/نمونه | ۴ نمونه/۷ بایت | ۱۲٫۵٪ |
| ۱۶ | I16 signed، دو بایت/نمونه | ۱ نمونه/۲ بایت | صفر |

این اعداد برای گروه کامل و فقط payload هستند، نه سرعت اندازه‌گیری‌شده، مجموع headers، زمان CPU یا تضمین عدم افت. wire پیشنهادشده کد ADC بی‌علامت offset-binary و ترتیب bit از کم‌ارزش به پرارزش با padding صفر دارد؛ حتی حالت‌های ۸ و ۱۶ این fixture، wire قدیمی signed نیستند.

### قرارداد پیاده‌شده در سورس — هنوز پذیرش عملی نشده

مسیر پیش‌فرض **همچنان legacy** است. Scope گزینهٔ اختیاری **Packed RAW (experimental)** را بعد از K قرار می‌دهد و در شروع برنامه خاموش است؛ فقط RAW ده/دوازده/چهارده‌بیت واجد شرایط‌اند. `Start()` قدیمی بدون payload می‌ماند؛ `Start(true)` فقط برای همان نشست درخواست می‌کند. ACK با `wire=PACKED-v1` از legacy جداست؛ برچسب زنده علاوه بر مذاکره، تعداد نمونه‌های grid در packetهای پذیرفته‌شده با عرض انتخابی و escape شانزده‌بیتی را جدا نشان می‌دهد. `waiting for data` فقط انتظار داده است و تیک یا ACK به‌تنهایی اثبات صرفه‌جویی یا نبود loss نیست. بازآزمایی START/STOP و staging/hint **64/0** و guard سیم‌کشی **4/4** مصنوعی بود. در وضعیت Faulted نیز `PackedRawActive` دیگر true گزارش نمی‌شود. RAW8، RAW16 و پنج حالت تجمیعی روی wire قدیمی می‌مانند.

قرارداد نسخهٔ ۱ در سورس، بدون استفاده از عددهای ناممکن ۸ و ۹ در format سه‌بیتی:

1. اگر port دارای engine لازم باشد، پاسخ `GET_INFO` یک TLV افزایشی با tag ‏`0x60` و body ‏`[1, 0x07]` می‌دهد؛ بیت‌های ۰ تا ۲ به‌ترتیب پشتیبانی RAW10/12/14 را اعلام می‌کنند. capability غایب، تکراری، malformed یا نسخهٔ ناشناخته، opt-in را فعال نمی‌کند. host قدیمی TLV ناآشنا را نادیده می‌گیرد.
2. START در صورت opt-in و capability معتبر payload چهار‌بایتی `['P','K',1,bits]` دارد؛ برد باید RAW و رزولوشن همسان را تأیید و دقیقاً `[sid,'P','K',1,bits]` برگرداند. قبل از این تأیید، دادهٔ startup فقط در صف محدود نگهداری و سپس با parser مجاز همان SID بازپخش می‌شود.
3. فقط پاسخ صریح `StBadLen` یا `StUnsupported` اجازهٔ تلاش مجددِ START خالی و legacy می‌دهد. timeout، `StParam`، ACK ناسازگار یا صف startup سرریز‌شده **fallback خاموش نیستند**؛ خطا اعلام، دادهٔ تأییدنشده منتشر نمی‌شود و STOP محدود best-effort است، نه گواه توقف برد.
4. format سه‌بیتی `7` برای قطعهٔ نسخه‌دار است: `[version=1, wireBits, count u16 LE, packed codes]`. داده offset-binary و LSB-first است؛ count تعداد واقعی، نه طول گرد‌شدهٔ بایت‌ها، را مشخص می‌کند. padding مصرف‌نشده صفر و payload دقیق است. تمام کانال‌های همان datagram باید یک‌بار و با count و width مشترک بیایند؛ parser کل datagram نامعتبر را اتمیک رد می‌کند و grid/sequence را جلو نمی‌برد. reset مجوز SID را پاک می‌کند.
5. firmware نمونه‌های همهٔ کانال‌ها را یک‌بار در scratch ثابت snapshot می‌کند. اگر داده‌ای دقیقاً بر grid رزولوشن ننشیند یا helper شکست بخورد، همان snapshot با escape ‏`wireBits=16` به شکل offset-binary ارسال می‌شود؛ نمونه truncate، reread یا جعل نمی‌شود. هنگام backpressure زنده cursor و sequence حفظ می‌شوند؛ failure هنگام flush طبق شمارندهٔ loss موجود صریح شمرده می‌شود. `STOP` tail بسته را پیش از لغو مجوز flush می‌کند.

این مسیر به sender و parser محصول **در سورس متصل و opt-in است**، نه صرفاً helper؛ ولی build/flash/اجرای STM32 و Windows برای نسخهٔ حاضر و عملکرد واقعی هنوز انجام نشده‌اند. در ABI محدود Cortex-M7، scratch ثابت **۱۴۷۲ بایت** است و کل `ENF_Device` نسبت به header پیش از packing از **40056 به 41560 بایت** رسیده است؛ `ENF_Port` از **144 به 152 بایت** رسیده و دو ساختار جدا هستند، نه کل بودجهٔ RAM. همهٔ portها و firmware باید با header جدید بازسازی شوند. map/link واقعی ARM، stack، CPU، cache/DMA و ظرفیت لینک هنوز اندازه‌گیری نشده‌اند. افزون بر overhead هر datagram، escape می‌تواند صرفه‌جویی payload را از اعداد آرمانی جدول کمتر یا صفر کند؛ از آن اعداد throughput یا zero-loss نتیجه نمی‌گیریم.

### `ADC-COUNT-U32` — اصلاح سورس و خطرات باقی‌مانده

پیش از اصلاح، fake engine نزدیک `2^32` در legacy و packed با عبور از مرز، پس از دو poll **۰ ارسال و ۰ افت ثبت‌شده** داشت، در حالی که کنترل نزدیک بدون عبور **۶۰۰** نمونه می‌فرستاد؛ این شواهد تاریخی synthetic است، نه آزمایش برد. اکنون شمارندهٔ engine چندکاناله، cursor، تولید/ارسال/افت و index بسته‌ها ۶۴بیتی‌اند، محاسبهٔ timestamp بدون سرریز ضرب انجام می‌شود، K و tail روی grid عریض می‌مانند و cadence موتور FFT برای هر START از نو تنظیم می‌شود، حتی اگر SID هشت‌بیتی تکرار شود. callbackهای wide اختیاری در انتهای `ENF_Port` قرار دارند؛ ترکیب wide ناقص به‌جای ارسال P0 ساختگی رد می‌شود و پورت قدیمی هنوز فقط سازگاری best-effort دارد.

رگرسیون firmware واقعی با engine ساختگی **161/161** و پورت STM32 با fake-HAL **20/20**، هر دو عادی و ASan/UBSan؛ جهش‌های رفتاری **9/9** و آزمون epoch واقعی FFT **34/34** با mutation **1/1**. این اصلاح سورس/host است و `ADC-COUNT-U32` تا ساخت Cube و آزمون برد **باز از نظر پذیرش** می‌ماند. wire قدیمی GET_STATUS/STATS/STOP/EOS همچنان فقط low32 می‌فرستد؛ وقتی wrap آشکار یا finals ناسازگار است و نیز در aggregate که واحد display با grid برابر نیست، مقایسهٔ `unaccounted` مقدار unknown می‌دهد. حتی برآورد سازگار RAW نمی‌تواند wrap پنهان کامل یا افت فیزیکی را رد کند.

`NDTR` دورهای کامل بین poll را نشان نمی‌دهد: برای ring پیش‌فرض ۱۶۳۸۴ نمونه نیم‌زمان در ۱ MS/s حدود **8.192 ms** است. مالکیت تک‌رشته‌ای برای u64 روی MCU سی‌ودوبیتی لازم است؛ atomic بودن فرض نشود. زمان `2^32` نمونه در ۱ MS/s حدود **۷۱ دقیقه و ۳۵ ثانیه** صرفاً محاسبه است، نه زمان امن یا اجرای واقعی؛ CPU، cache، STOP و پیوستگی/throughput روی برد بازند. [روش بازسازی](../tools/AdcWireProbe/README.md#cross-wrap-regression-and-bounded-evidence).

### شواهد پایان نشست: finals کهنه و بستهٔ دیررس

در میزبان، `LastFinals` نشست قبلی می‌توانست پس از timeout فرمان STOP معتبر بماند و به نشست تازه نسبت داده شود. diagnostic میزبان مصنوعی پیش از اصلاح، دو assertion مجزای START و STOP را شکست داد؛ اکنون شروع نشست جدید و آغاز STOP پیش از انتظار پاسخ، finals پیشین را نامعتبر می‌کنند، در حالی که STOP موفق دادهٔ خودش را ثبت و STOP بی‌اثر در حالت Idle آن را حفظ می‌کند. این محافظ به‌معنی تأیید توقف برد نیست.

یک بازتولید مستقل نشان داد STOP دومِ هم‌زمان می‌تواند پشت STOP اول صف شود و پس از بازگشت اول به Idle همچنان در پرواز باشد، در حالی که Configure تازه هم وارد صف شده است. محافظ جدید STOP هم‌زمان یا هنگام Close را صریح رد می‌کند و تا اتمام انتشار state/finals مانع Open/Configure/START تازه می‌شود؛ پس از timeout نیز lease باید آزاد شود. رد هم‌زمانی به‌معنی تأیید توقف سخت‌افزار نیست. بازسازی، آزمون Close/reopen و جهش‌ها در [START/STOP probe](../tools/StartRaceProbe/README.md) است.

دو محدودیت مستقل **هنوز بازند**:

- در diagnostic firmware با engine ساختگی، پس از آخرین poll مقدار engine از ۱۰۰ به ۱۲۳ نمونه می‌رسد؛ STOP بدون بازخوانی آن، totals برابر `produced=100, sent=100, dropped=0` می‌دهد. چهار حالت legacy/packed و یک/سه کانال در عادی و sanitizer هرکدام **12 کنترل پاس / 4 شکستِ موردانتظار** دارند؛ executable عمداً خروج ۱ می‌دهد. این افتِ مشاهده‌شده در مدل است نه اندازه‌گیری برد. رفع ایمن به قرارداد توقف pacing، conversion در پرواز، NDTR، cache و مالکیت ring و آزمون سخت‌افزاری نیاز دارد. [بازسازی](../tools/AdcWireProbe/README.md#known-stop-tail-gap-expected-failure-diagnostic).
- در diagnostic میزبان، یک packet سالم و جدید با SID نشست که بعد از پاسخ STOP رسید در parser پذیرفته شد، ولی چون میزبان از قبل SID را پاک و به Idle رفته بود، به acquisition تحویل نشد. مکث ۲۵۰ میلی‌ثانیه‌ای Scope پس از `Stop()` این بسته را drain نمی‌کند. رفع به قرارداد صریح ordering/epoch و drain محدود، بدون دوخت یا جعل داده نیاز دارد. حتی اختلاف `unaccounted` پس از مکث ممکن است بستهٔ دیررس باشد، نه اثبات محل افت. [بازسازی synthetic](../tools/AdcHandshakeProbe/README.md).

### کنترل جداگانهٔ HAL واقعی و CRC اختیاری

پورت STM32 با هدرهای HAL/CMSIS و `usart.h` همان ZIP پروژهٔ H743، ولی با lwIP و declarationهای libc ساختگی، برای Cortex-M7 به object بدون لینک ترجمه شد. کنترل در هر دو حالت پیش‌فرض و `ENF_CRC_HW` اکنون پاس است. پیش از اصلاح، حالت اختیاری CRC با دو نام عضو ناموجود compile نمی‌شد و دو مقدار `DISABLE` نیز تنظیم «استفاده از پیش‌فرض» را ناخواسته انتخاب می‌کردند. نام‌های واقعی `GeneratingPolynomial` و `InputDataFormat` و مقادیر `DEFAULT_*_DISABLE` جایگزین شدند؛ این اصلاح به‌تنهایی feature را فعال نمی‌کند.

همان adapter در fake-HAL با ورودی‌های طول و alignment مختلف، دو بردار خودآزمون هنگام آغاز و بازگشت به CRC نرم‌افزاری هنگام شکست init یا هر یک از بردارها **12/12** عادی و **12/12** با ASan/UBSan بود؛ پنج جهش قابل‌کامپایل برای مقدار تنظیم، چندجمله‌ای، خودآزمون و fallback نیز **5/5** با assertion رفتاری رد شدند. این کنترل‌ها مدل ساختگی CRC هستند؛ خودآزمون فقط هنگام راه‌اندازی است و درستی دائمی سیلیکون را ثابت نمی‌کند. **CubeIDE/ARM GCC، لینک، lwIP/libc واقعی، نقشهٔ حافظه و CRC روی برد هنوز اجرا نشده‌اند.** [روش دقیق و هش ZIP](../tools/AdcArmObjectProbe/README.md#actual-h743-hal-headers-and-optional-crc-adapter).

### شواهد قابل بازسازی و محدودیت

- در snapshot **پیش از محافظ STOP** به نام `adc64-snapshot-v5-final-product`، هش manifest برابر `61bee10edd77a574aa235ceb0ab004b7960119c2f756dd12c5919374c6771787` و ۲۷۳۰ مسیر منبع/کپی قبل و بعد از کنترل‌ها برابر بودند. روی همان snapshot: firmware host **292/292** عادی و ASan/UBSan؛ FFTA دو backend **34/34**؛ port stub **213/213** عادی و ASan/UBSan، بدون skip؛ wrap و CRC مطابق شمارهای بالا؛ ممیزی اسناد **12/12**، wiring ‏**4/4** و docguards ‏**44/44**. سپس محافظ lifecycle میزبان، کامنت Scope، تست‌های آن و اسناد تغییر کردند؛ این snapshot نمایندهٔ کد نهایی نیست. اینها Windows یا برد نیستند.
- snapshot `adc64-snapshot-v7-stop-lease` شامل ۲۷۳۲ مسیر و manifest `f0ea37e3723b2850bf2da92d5b4278637f341fc490e137bbdeba2d7b8403ae3f` است. روی این سورس: sender ‏**470/0** عادی/sanitized، parser ‏**356/0**، handshake ‏**80/0** و legacy ‏**4/0**؛ جهش parser ‏**11/11**، sender ‏**9/9**، handshake میزبان ‏**20/20**، firmware ‏**10/10** و lifecycle ‏**6/6**؛ START/STOP و Scope staging ‏**64/0** و wiring ‏**4/4**. `APP SYNTHETIC C# METADATA` فقط type-check با مرجع ثالث است، نه build یا اجرای WPF/Windows. پس از این snapshot دو فایل diagnostic و توضیح‌ها اضافه، و marker کامنت R31 در Transport و anchor آزمون mirror بازگردانده شد؛ firmware با v7 هم‌هش است اما بایت سورس میزبان به‌خاطر همان کامنت با v7 یکسان نیست.

**بازآزمایی پس از marker:** snapshot `~/sessionwork/adc64-snapshot-v8-r31-final` با ۲۷۳۴ مسیر و SHA256 manifest برابر `951cbb42e5e0abf2b0039ec924af41f0dc0ad06ab09c92aae2bd1e190aa66522` ساخته شد. integration v11 روی همان کپی، firmware برابر **470/0** عادی و ASan/UBSan، parser **356/0**، مذاکره **80/0**، میزبان قدیمی **4/0** و جهش‌های parser/sender/host/firmware/STOP به‌ترتیب **11/11، 9/9، 20/20، 10/10، 6/6** بود. تست START/STOP برابر **64/0**، سیم‌کشی Scope برابر **4/4**، mirror R31 و دو آزمون منفی آن سبز؛ چهار هدف غیر-WPF با `warnaserror:0649` و type-check مصنوعی App هم گذشتند. diagnostic STOP مجدداً همان **12 کنترل و 4 شکست موردانتظار** را در هر build بازتولید کرد، نه رفع نقص. ARM روی v8 نیز **10/10** object و **1/1** جهش ABI، هر دو object پورت با HAL واقعی، CRC ساختگی **12/12** در هر build و **5/5** جهش را تکرار کرد؛ این Cube link/CRC فیزیکی نیست. static انتخابیِ مرتبط روی v8 با محیط NumPy/SciPy برابر **227/227 و exit صفر** بود، نه اجرای کامل ۵۳۸ کنترل؛ دو census سطح‌بالای r162/r167 از انتخاب کنار گذاشته شدند، هرچند برخی کنترل‌های انتخاب‌شده خود mirror r167 را اجرا کردند. پس از v8، به‌جز اسناد، فقط `run_wrap.py` برای ثبت شش سربرگ nested مربوط به fake-lwIP کامل شد؛ بازاجرای آن روی سورس محصول یکسان، **161/161** و **20/20** در هر build و **9/9** جهش گرفت؛ FFT epoch **34/34** و **1/1** بود.
- battery ترتیبی **112/112 مرحلهٔ synthetic** روی snapshot v4 و static **538/538** روی v3، هر دو با خروج صفر، قبل از اصلاح CRC و محافظ‌های STOP بودند؛ suite کامل روی v7 یا v8 تکرار نشده است. battery تاریخی دیگری با همین شمارها پیش از اصلاح شمارنده بود. fingerprint و محدودیت‌ها در [handoff](NEXT_AGENT_HANDOFF_2026-10-27.md).
- کنترل helper جداگانه: هر دو encoder C در اجرای عادی و sanitizer **7173** مورد؛ oracle مستقل **1596** بردار، decoder مرجع و DLL تازهٔ Transport هرکدام **1596** بردار و **5342** ورودی malformed، جهش **13/13**. payload آزمایشی ۸ و ۱۶ در این helper عمداً wire signed قدیمی نیست. [بازسازی](../tools/AdcPackingProbe/README.md).
- sender واقعی C با TX/engine ساختگی روی سورس R282.486: **470/0** در هر دو حالت عادی و ASan/UBSan؛ ۳۶ نشست از خود firmware به parser محصول **356/0**. جهش sender **9/9** و parser **11/11** نیز روی سورس و fixture هم‌هش تازه گرفته شدند؛ تست board نیستند. [جزئیات wire و runner](../tools/AdcWireProbe/README.md).
- `EnfDevice` واقعی با command-plane ساختگی و packetهای تولیدشده توسط C، پذیرش و replay، volts، عرض واقعی payload، reset نشست، سازگاری و محافظ finals را روی snapshot v8 برابر **80/0** بررسی کرد؛ جهش‌های handshake host **20/20** و firmware **10/10** گرفته شدند. میزبان source قدیمی `4965fd1` با descriptor جدید مصنوعی **4/0** بود؛ این به‌معنی هم‌آزمایی با برد واقعی نیست. [دستورها و سازگاری](../tools/AdcHandshakeProbe/README.md).
- کنترل یکپارچهٔ sender، parser، handshake و جهش‌های آنها در scratch `packing-final-v2` روی سورس و fixture هم‌هش اجرا شد؛ کنترل helper بالا اجرای مستقلی است؛ SHA-256 فایل manifest سورس `106b6f6df30a1040928c30f3b812cd13c702017d24dacb5647057ba045cd3653` و خود fixture برابر `9a7bb0cc20f7de9f68d8b259316876949c65bc62439660999222c9f9a7a13fa0` است. این logها ممکن است بین سشن‌ها حذف شوند و دستور بازسازی در مخزن است. MINMAX بسته و تعریف دقیق پنج aggregate مخصوصاً مقیاس هشت‌بیت، مسئلهٔ جداگانهٔ بازند.
- کنترل مستقل cross-object با Zig 0.13/Clang 18، هدف `cortex-m7` و ABI ‏hard-float، ده فایل C قابل‌حمل را **10/10** به ELF32 ARM ترجمه کرد. در همین ABI، `sizeof(ENF_Device)` از **40056** بایت در header ‏`4965fd1` به **41560**، scratch به **1472** و `ENF_Port` از **144 به 152** بایت رسید؛ تغییر ساختگی scratch پس از compile با assertion نام‌دار **1/1** کشف شد. این کنترل header جایگزینِ صرفاً اعلان‌کنندهٔ `string.h` و `gnu11` دارد و port/FFT engine را در آن ده object شامل نمی‌شود؛ بدون linker، HAL/lwIP، Cube/GCC، map، stack و اجراست. wheel ثالث با hash و محدودیت اصالت در [بازسازی ARM](../tools/AdcArmObjectProbe/README.md) ثبت شده است؛ نتیجه به‌هیچ‌وجه fit یا throughput برد را ثابت نمی‌کند.

## ادامه و شواهد لازم

[کارت اختیاری](MANUAL_TESTS.md) فقط برای فرصت کاربر است و START هشت‌بیتِ تأییدشده را تکرار نمی‌کند؛ بدون فلش firmware جدید، ساخت PC نمی‌تواند کد داخل برد را عوض کند. نبود تجهیزات یا سیگنال خارجی فرض شده و هیچ تست قدیمی تکرار یا پاس اعلام نمی‌شود. SPI معمولی و پرسرعت، سه سشن، Scope/recorder/trigger، MSO/Measurement، FFT/STFT و نمودار native فعال‌اند؛ SciChart و rollback باقی می‌مانند و فقط 3D رباتیک معوق است. برای LA این برد فقط Port H متصل است؛ Port D و خطوط بی‌اتصال خاموش با حفظ ۱۶ خط نرم‌افزاری. برآورد بستهٔ نزدیک **۳ تا ۷ راند دیگر** با شرط نتیجهٔ پروتکل و دسترسی به تست عملی است، نه ادعای اتمام کل پروژه یا همهٔ ردیف‌های باز.

</div>
