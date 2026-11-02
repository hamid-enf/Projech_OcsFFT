<div dir="rtl" align="right">

# ادامهٔ ممیزی v0.11: صحت داده، Logic/SPI و چارت بومی — ۲۰۲۶-۱۱-۰۲

**افزودهٔ جدیدتر R282.486:** تشخیص START، packing opt-in، نمایش تفکیکی ACK/عرض packet و اصلاح سورس شمارندهٔ عریض ADC در [گزارش START و ADC](ADC_START_PACKING_2026-11-02.md) هستند؛ پیش‌فرض legacy است و پذیرش برد و telemetry عریض هنوز بازند. این صفحه نتایج integrity قبلی را حفظ می‌کند. [پیش‌نمایش بومی Logic و نرخ SPI](NATIVE_LOGIC_SPI_R485_2026-11-02.md) موازی‌اند؛ fake، آزمون Windows یا برد نیست.

این گزارش ادامهٔ عملی [مرجع جداگانهٔ سه سشن](DEBUGS_V011_REFERENCE_2026-11-02.md) است، نه ادعای بسته‌شدن ۱۶۲ ردیف هم‌پوشان آن. وضعیت خلاصهٔ مرجع همچنان ۱۳ انجام‌شده، ۱۱۶ باز و ۳۳ در صف است. Git، سورس جاری و لاگ واقعی هر اجرا مقدم بر گزارش‌های تاریخی‌اند. گزارش کاربر <code dir="ltr">R282.484</code> برابر 5127/0 دو placeholder skipped برای FFTA و Script Lab دارد؛ نتایج زیر آن را گسترش نمی‌دهند و هیچ‌یک اجرای تازهٔ Windows/WPF، برد یا تضمین zero-loss نیست.

## اصلاح‌ها و شاهد قابل بازتولید

| مسیر | نتیجهٔ پیش و پس از اصلاح | محدودیت یا گام بعد |
|---|---|---|
| fingerprint سند | همسان‌سازی فقط CRLF و BOM؛ **11/11** تست audit، تغییر واقعی محتوا همچنان رد | خطای کاربر با CRLF شبیه‌سازی شد، اما علت فایل محلی بدون دیدن آن قطعی نیست. خود audit محصول را اجرا نمی‌کند. |
| ADC هشت‌بیتی RAW | diagnostic قدیم **255/256** mismatch؛ پس از اصلاح RAW **0/256** و probe مستقل fake <code dir="ltr">7/3 → 11/0</code> | فقط frame با format صریح <code dir="ltr">I8</code> و snapshot همان frame اصلاح شد. MINMAX، AVG، SKIP، RMS و SUM همچنان mismatch دارند؛ نسخه/قرارداد firmware و ولتاژ واقعی بررسی نشده‌اند. |
| شاخص و هشدار Scope | diagnostic شاخص <code dir="ltr">3/8 → 13/0</code>؛ نرخ **12/0**، Auto-Trim ساختگی **60/0**، جهش **6/6** | interval نامعتبر پیش از commit رد می‌شود و شمارندهٔ اشباع/رد با وضعیت هشدار همراه است؛ شمار رد و gap بعدی ممکن است هم‌پوشان باشند. freshness و race فیزیکی بازند. |
| Logic push | <code dir="ltr">4/2 → 8/0</code>، جهش **2/2** | loss بزرگ‌تر از <code dir="ltr">uint.MaxValue</code> پیش از ثبت state رد می‌شود؛ retry همان sequence فقط در fake است و وعدهٔ retransmission برد نیست. |
| Logic RLE | <code dir="ltr">6/10 → 18/0</code>، جهش **9/9** و ۱۰۰۰ بلوک معتبر | flag، offset اول، ترتیب، مرز و count پیش از ثبت و پیش از expand کنترل می‌شوند. مقدار بزرگ زیر <code dir="ltr">int.MaxValue</code> هنوز می‌تواند allocation سنگین ایجاد کند؛ سیاست بودجه/سازگاری باز است. |
| رکورد محدود Logic | ساختگی **23/0**، جهش وضعیت/رکورد **7/7** | gap/overlap، تغییر نرخ و فراتر از depth رد؛ رکورد ناقص با note حفظ می‌شود. <code dir="ltr">0x06</code> overrun با حداکثر ۳۵ pair دوباره خوانده و <code dir="ltr">0x05</code> busy خطا می‌ماند؛ <code dir="ltr">0x03</code> پایان در assembly اجازهٔ prefix ناقص می‌دهد. API خواندن مستقیم همچنان <code dir="ltr">0x03</code> را خطا می‌دهد. نسخه‌های قدیمی و نرخ فیزیکی بازند. |
| چارت native آزمایشی | release fake <code dir="ltr">1125/5 → 1134/0</code>؛ reentrancy <code dir="ltr">1135/3 → 1141/0</code>، جهش release **4/4** و reentrancy **5/5**؛ pure **647/0** | مختصات نهایی drag و callback بازگشتی در سناریوهای synthetic لحاظ شد؛ WPF واقعی و DPI/benchmark بازند. SciChart حذف یا جایگزین نشده است. |
| seam مشترک و SPI | SPI <code dir="ltr">53/3 → 56/0</code> در build معمولی و <code dir="ltr">checked+</code>؛ جهش **4/4** | ۱۰٬۰۰۰ phase قطعی با oracle ‏Int64 و چهار mode، دو CS و دو policy مقایسه شدند؛ نه اثبات گزارش واقعی gap، تداوم acquisition یا throughput برد. |
| FFT/STFT و decoderها | STFT custom **8/0**، مرجع NumPy مستقل **۷۲ پیکربندی/۸۰٬۳۲۰ خانه**؛ Parallel ‏7/0، I2S ‏10/0، JTAG ‏12/0، PS/2 ‏7/0 | اینها ورودی ساختگی و بخشی از مسیرند، نه پذیرش جامع measurement/استاندارد یا برد. |

همچنین مرجع SPI میزبان C در **240/240** مورد شامل ماتریس مستقل **112/112** برابر بود و API ‏**18/0** همراه نمونه‌های sanitizer پاس شد؛ پیاده‌سازی آزمایشی داخل firmware قرار نگرفته و wire/caps، ظرفیت، timing و offload واقعی را ثابت نمی‌کند. self-test محدود Logic برابر **489/0 با 186 skip** و Transport برابر **282/0 با 191 skip** است؛ skip را نباید با pass ادغام کرد.

## بازتولید و جداسازی شواهد

روش نصب runtime، compiler و referenceها در [playbook](AGENT_BUILD_AND_TEST_PLAYBOOK_2026-10-30.md) و دستور اختصاصی هر بخش در READMEهای [RAW](../tools/Adc8RawProbe/README.md)، [index](../tools/StreamRateIntegrityProbe/README.md)، [push](../tools/LogicPushLossProbe/README.md)، [RLE](../tools/LogicBlockIntegrityProbe/README.md)، [record](../tools/LogicRecordIntegrityProbe/README.md)، [SPI](../tools/SpiAuditProbe/README.md) و [native](../tools/NativeChartProbe/README.md) است. از DLL و فایل response همان checkout، پوشهٔ خروجی تازه و خارج از مخزن استفاده کن. WPF reference شخص ثالث صرفاً metadata با اصالت مستقل تأییدنشده است؛ آن را با build یا اجرای Windows اشتباه نگیر.

<code dir="ltr">tools/Round464Battery/run_linux.py</code> اکنون مراحل index، push، RLE، record، native و seam و کنترل سیاست archive/API را هم اجرا می‌کند. مرحله‌ها در <code dir="ltr">results.jsonl</code> ثبت و در اولین خطا متوقف می‌شوند؛ <code dir="ltr">--skip-static</code> بدون اجرای مستقل static جامع، باتری کامل نیست. اجرای اولیهٔ جامع، سه ناسازگاری یافت: whitelist قبلی ZIP جدید را نمی‌شناخت، property عمومی <code dir="ltr">IsRunLength</code> پس از سخت‌سازی دیگر مصرف نمی‌شد، و census متد عمومی <code dir="ltr">ReadLogicBlock</code> را مرده می‌پنداشت. آن اجرای static پس از آشکارشدن این موارد و battery هم پس از ۶۳ مرحلهٔ موفق، پیش از انتها متوقف شد؛ هیچ‌کدام پاس کامل نیستند. اصلاح، نام/هش دقیق دو ZIP، محدودیت دقیق استثنای API و پرچم‌های RLE را نگه می‌دارد؛ آزمون policy با کنترل‌های منفی **10/10** و census **6/6**، دو mirror هدفمند به‌ترتیب **7/7 و 6/6**، RLE با **9/9** mutant و API مستقیم با fixture سالم و statusهای مختلف بررسی شدند. تأیید نهایی snapshot، شمار مرحله‌ها و خروج‌ها: باتری مصنوعی **101/101 مرحله با خروج صفر** و static مستقل **538/538** روی snapshot ثابت <code dir="ltr">7a068ce</code> پاس شدند.

snapshot آزمون‌شده commit ‏<code dir="ltr">7a068cef15eb1bf5967e678ce3704fb357d5b5f1</code> و tree ‏<code dir="ltr">bb61992a2c779d2a9077993410f1c1ce7582cb49</code> است؛ اثر محتوای فایل‌های tracked پیش و پس از دو اجرای موازی با فرمان <code dir="ltr">git ls-files -z | xargs -0 sha256sum | sha256sum</code> برابر <code dir="ltr">7e46ce5f8bb5b042ce0b92f9f3293440a18ebc98174dc68032efb8114e3dd23d</code> بود. این fingerprint به‌تنهایی mode را پوشش نمی‌دهد؛ tree ‏Git آن را پوشش می‌دهد. SHA-256 لاگ static برابر <code dir="ltr">175c4bb769244e5ca175f892d24f4e1898ac289f40d0d6d4ed3471a278fb6f1e</code> و <code dir="ltr">results.jsonl</code> باتری برابر <code dir="ltr">0664de772dfa6d3e1eb24878d3b7e1200a6d18a84759a349195c4ca169f9308e</code> است. پس از snapshot فقط اسناد نتیجه تغییر کردند؛ لاگ‌ها خارج Git و موقتی‌اند. در مرحلهٔ firmware-host، host معمولی و ASan/UBSan هرکدام **288/288** و port-stub معمولی و sanitizer هرکدام **187/187** شدند؛ این هم اجرای firmware روی برد نیست.

پس از ثبت اسناد، guardهای مرتبط با مستندات **44/44** پاس شدند. GitHub Markdown API برای مرجع **۱۳ جدول** و برای همین ادامه **یک جدول** را همراه با wrapper راست‌به‌چپ و کدهای چپ‌به‌راست render کرد؛ این فقط صحت ساختار سند است، نه ظاهر برنامهٔ Windows.

<code dir="ltr">tools/DebugsV011Audit/verify.py</code> سلامت ZIP، census گزارش و پوشش سند را می‌سنجد؛ <code dir="ltr">test_verify.py</code> کنترل منفی دارد. diagnostic aggregate عامدانه تا رفع مسئله **exit 1** می‌دهد؛ خطای setup آن **exit 2** است. نتایج مصنوعی را با self-test کاربر یا evidence فیزیکی ترکیب نکن.

## مسیر باز

۱. قرارداد مقیاس پنج aggregate هشت‌بیتی، بودجهٔ RLE، accounting gap/rejection و سازگاری firmwareهای قدیمی؛ هیچ نمونه‌ای برای سبزشدن آزمون حذف یا جعل نشود.
۲. Scope acquisition/recorder/trigger، rate epoch و freshness؛ حفظ raw و اندازه‌گیری بر FPS نمایش مقدم است.
۳. SPI معمولی و پرسرعت: CS واقعی، mode/phase، bit-guide و عدم‌قطعیت، continuation، صف، wire/caps و ظرفیت فیزیکی؛ offload را قبل از قرارداد/آزمون برد تأییدشده فرض نکن.
۴. Mixed/MSO، Measurement و Signal Lab، FFT/STFT، provenance و خطاهای مرجع CAN-FD/Manchester در کنار decoder/encoder.
۵. موتور 2D بومی Scope، Signal Lab، Editor و Digital I/O، drag چپ X/Y و راست zoom، واحد و محور/ظاهر، با حفظ SciChart و rollback؛ فقط 3D رباتیک فعلاً معوق است. LA واقعی فقط Port H دارد: Port D و خطوط بی‌اتصال خاموش، پشتیبانی نرم‌افزاری ۱۶ خط محفوظ.
۶. Windows/WPF و برد در فرصت کاربر؛ آزمایش‌های معوق پاس فرض یا انباشته تحمیل نشوند و هیچ سیگنال خارجی مفروض نباشد.

برآورد **۴ تا ۸ راند دیگر** برای بستهٔ نزدیک، مشروط به سازگاری firmware و نتایج واقعی است، نه برآورد پایان همهٔ ردیف‌ها.

</div>
