**R282.539، ۲۰۲۶-۱۱-۰۳:** پنج شاهد کهنهٔ آزمون ترمیم شد: anchor جهش SPI پس از تغییر `FrameGroup` در R533، فایل `SignalLevelBound.cs` بدون BOM، کنترل بی‌اثر teardown-hint در مرحلهٔ ۲۰۹، pin شمارش R529، و هشدار کاذب sweep نگهبان GPT-F10 روی `ModulatedSignal` که کدش با helper محافظت شده بود (اجرای اول static ‏**۵۴۲/۵۴۳**). battery نهایی **۲۵۹/۲۵۹** و static ‏**۵۴۳/۵۴۳**؛ نگهبان BOM با ۴/۴ کنترل به مراحل ۱–۲ battery اضافه شد. رفتار محصول تغییر نکرده، جز BOM؛ شمار **۳۱/۹۸/۳۳** و ‏SL-06 باز. [شرح](THREE_SESSION_PROGRESS_R539_2026-11-03.md).

**R282.538، ۲۰۲۶-۱۱-۰۳:** Level پنل AM/DSB/Sum به‌جای حامل یا dBm جعلی، کران محافظه‌کارانهٔ گرد‌شده و `not measured` می‌دهد؛ رابط جعلی **۱/۱۸→۱۹/۰** و helper ‏**۲۴/۰** با ۱۸۰۰ recipe مصنوعی. ‏SL-06 و rail واقعی باز؛ شمار **۳۱/۹۸/۳۳**. battery snapshot ‏R535 پس از **۱۳۳/۲۴۸** در ۱۳۴ به anchor قدیمی SPI خورد و ۱۱۴ مرحلهٔ بعد نرفت؛ static همان snapshot ‏**۵۴۲/۵۴۳** بود (wrapper شمار ۳۱ را می‌خواست و کنترل ۳۵/۰ بود). هیچ‌کدام نتیجهٔ این نسخه نیست. [شرح](THREE_SESSION_PROGRESS_R538_2026-11-03.md).

**R282.537، ۲۰۲۶-۱۱-۰۳:** نمونهٔ نامتناهی فرزند و FM/PM با گام مشاهده‌شدهٔ خارج Nyquist رد می‌شوند؛ chunk نامعتبر کامل رد و والد تا reset موفق fault می‌ماند. ‏QPSK/Multi-FSK در ورودی بزرگ به انتهای درست clamp می‌شوند؛ fixture ‏**۴/۳۲→۳۶/۰**، نه Windows/DAC. ‏SL-06 برای دامنهٔ مؤثر و sideband باز؛ شمار **۳۱/۹۸/۳۳**. [شرح](THREE_SESSION_PROGRESS_R537_2026-11-03.md).

**R282.536، ۲۰۲۶-۱۱-۰۳:** مرز عددی AM/FM/PM/FSK و Multi-FSK در Core و recipe محافظت شد؛ fixture همسان **۱۱/۳۶→۴۷/۰** و Signal Lab انتخابی **۵۸۹/۰ با ۱۸۶ skip**. دامنهٔ واقعی AM، فرکانس آنی، نمونهٔ نامعتبر child و DAC/Windows بازند؛ ‏SL-06 باز و شمار **۳۱/۹۸/۳۳**. battery/static snapshot ‏R535 در جریان‌اند؛ نه نتیجهٔ این نسخه. [شرح](THREE_SESSION_PROGRESS_R536_2026-11-03.md).

**R282.535، ۲۰۲۶-۱۱-۰۳:** شاهد STOP و MAXPERF برای packing تقویت شد؛ firmware مصنوعی **۴۸۰/۰** و جهش فرمان **۱۲/۱۲**. نگهبان قدیمی STOP به دلیل callback سوم شکست می‌خورد؛ اکنون هر سه جدا کنترل و **۱۳/۱۳** منفی رد شدند. این راند اصلاح تست است، نه باگ محصول. battery ‏R529 بعد از **۲۲۱ پاس** در ۲۲۲ شکست خورد؛ ۱۳ مرحله اجرا نشد. ‏B9/F9 و پذیرش فیزیکی باز؛ شمار **۳۱/۹۸/۳۳**. [شرح](THREE_SESSION_PROGRESS_R535_2026-11-03.md).

**R282.534، ۲۰۲۶-۱۱-۰۳:** heatmap، slice و mesh غیررباتیک Native اکنون مختصات نهایی release را اعمال می‌کنند و click/pick یا cancel کهنه از callback به gesture جدید نشت نمی‌کند. fixture همسان **۱۰/۳۵→۴۵/۰**، جهش **۲۵/۲۵**، Lab جعلی **۱۱۶۶/۰** و pure ‏**۶۶۲/۰**؛ نه WPF واقعی/برد. ‏F10 باز، شمار **۳۱/۹۸/۳۳**. battery مستقل R529 پس از **۲۲۱/۲۳۵** در مرحلهٔ **۲۲۲** شکست خورد؛ ۱۳ مرحلهٔ بعد نرفت. static همان snapshot ‏**۵۴۳/۵۴۳**؛ هیچ‌یک نتیجهٔ این نسخه نیست. [شرح](THREE_SESSION_PROGRESS_R534_2026-11-03.md).

**R282.533، ۲۰۲۶-۱۱-۰۳:** پایان یا frame-start نامعتبر decoder دیگر بی‌سروصدا byte معتبر یا frame جعلی نمی‌سازد؛ row با برچسب عدم‌قطعیت حفظ می‌شود. fixture همسان **۴/۱۷→۲۱/۰**، جهش **۱۲/۱۲**، pattern ‏**۲۳/۰**، SPI frame ‏**۱۵/۰**، SPI audit ‏**۶۰/۰** و batch ‏**۱۰/۰** مصنوعی؛ نه Windows/برد. نتیجهٔ مثبت‌بی‌نهایت پیش‌تر نیز توسط matcher رد می‌شد. ‏A-PC-10 باز؛ شمار **۳۱/۹۸/۳۳**. static ‏R529 ‏**۵۴۳/۵۴۳** و battery همان snapshot در آخرین مشاهده **۱۹۹/۲۳۵**؛ نه نتیجهٔ R533. [شرح](THREE_SESSION_PROGRESS_R533_2026-11-03.md).

**R282.532، ۲۰۲۶-۱۱-۰۳:** تعریف step پیش از اعتبارسنجی یک‌بار snapshot می‌شود؛ تغییر بعدیِ kind/source/budget/jump/flag اجرای جاری را عوض نمی‌کند. نوع/advance نامعتبر و idle نامتناهی صریح رد می‌شوند؛ child مشترک و thread-safe نیست. fixture همسان **۲/۲۲→۲۴/۰**، جهش **۱۸/۱۸**، رگرسیون Sequence و duration هرکدام **۱۶/۰** و Signal انتخابی **۵۸۹/۰ با ۱۸۶ skip**؛ نه Windows/DAC. static snapshot مستقل R529 روی `7202567` با **۵۴۳/۵۴۳** پایان یافت، battery همان snapshot هنوز کامل نشده است. شمار **۳۱/۹۸/۳۳**. [شرح و بازسازی](THREE_SESSION_PROGRESS_R532_2026-11-03.md).

**R282.531، ۲۰۲۶-۱۱-۰۳:** توقف Hub برای gate کانال یا لاگر منتظر نمی‌ماند؛ گزارش با run-id، هشدار مشغول/جایگزین و سقف ۸ batch همراه است. bundle بدون device نیز آغاز بعدی را gate می‌کند و hint خطای قبلی را نگه می‌دارد. fixture همسان **۸/۱۴→۲۲/۰**، mutant **۱۲/۱۲** و wiring **۱/۱ + ۱۶/۱۶**؛ نه Windows، برد یا تضمین STOP کامل. ‏B9/F9 باز؛ شمار **۳۱/۹۸/۳۳**. [شرح و بازسازی](THREE_SESSION_PROGRESS_R531_2026-11-03.md).

**R282.530، ۲۰۲۶-۱۱-۰۳:** خروج واقعی پمپ شرط آزادسازی stage/tap است و snapshot حساب gated روی پس‌زمینه می‌رود؛ کنترل قدیمی **۱۵/۱۲→۲۷/۰**، جهش **۱۰/۱۰** و wiring **۱/۱ + ۱۵/۱۵**؛ نه Windows/برد یا پایان STOP. ‏B9/F9 باز، شمار **۳۱/۹۸/۳۳**. باتری و static snapshot ‏R529 هنوز در جریان‌اند. [شرح و بازسازی](THREE_SESSION_PROGRESS_R530_2026-11-03.md).

**R282.529، ۲۰۲۶-۱۱-۰۳:** چهار خطای static ‏R526 و anchor جهش هدفمند بازبینی شدند؛ guardها **۳۴/۰**، census ‏**۶/۶**، mutant تاریخی **۲۷/۲۷** و UI جعلی MSO ‏**۲۲/۰**، نه اجرای جامع سبز یا Windows/برد. snapshot/battery تازه لازم است؛ شمار **۳۱/۹۸/۳۳**. [شرح](THREE_SESSION_PROGRESS_R529_2026-11-03.md).

**R282.528، ۲۰۲۶-۱۱-۰۳:** cursor دیجیتال Native از seam/فاصلهٔ نامعلوم به لبهٔ طرف دیگر snap نمی‌شود؛ helper ‏**۱۴/۱۰→۲۴/۰** با oracle ‏۶۰۰۰ و **۸/۸** mutant، fake-WPF ‏**۱۱۶۳/۳→۱۱۶۶/۰** و pure ‏**۶۶۲/۰**؛ نه Windows یا برد. F10 و SPI فعال و باز، SciChart محفوظ، شمار **۳۱/۹۸/۳۳**. [شرح](THREE_SESSION_PROGRESS_R528_2026-11-03.md).

**R282.527، ۲۰۲۶-۱۱-۰۳:** MAXPERF در مدل نتیجهٔ stop خروجی، مالکیت held و شروع رقیب را با fault چسبنده کنترل می‌کند؛ **۲۳/۵۰→۷۳/۰** و **۴۱/۴۱** جهش، نه توقف فیزیکی. ARM ده object و +۳۲ بایت device بدون link؛ battery ‏R526 پس از **۹۴ PASS** در **۹۵/۲۳۲** به anchor قدیمی رسید، نه موفقیت کامل؛ static همان snapshot **۴/۵۴۲ شکست** دارد و ریشه‌یابی لازم است. STOP، HAL و B-9 باز/در صف؛ شمار **۳۱/۹۸/۳۳**، SPI/Native فعال و SciChart محفوظ. [شرح](THREE_SESSION_PROGRESS_R527_2026-11-03.md).

**R282.526، ۲۰۲۶-۱۱-۰۳:** ریاضی MSO دو عملگر زمانی با نرخ نمونه و واحد نسبی دارد؛ دو عملگر قبلی عدد و شمارهٔ خود را با برچسب display-scaled حفظ می‌کنند. خلاصه و cursor/midline/scale ریاضی دیگر بی‌دلیل ولت نمی‌گویند؛ انتقال به Arb با نرخ معتبر و تأیید بازتفسیر انجام می‌شود. موتور ‏**۱۱/۱۵→۲۶/۰**، UI جعلی ‏**۹/۱۳→۲۲/۰** و جهش ‏**۲۶/۲۶**؛ نه Windows/WPF یا برد. ‏MS-08 و provenance باز، شمار **۳۱/۹۸/۳۳**، SPI/Native فعال و SciChart محفوظ. [شرح](THREE_SESSION_PROGRESS_R526_2026-11-03.md).

**R282.525، ۲۰۲۶-۱۱-۰۳:** تغییر MAXPERF در `SET_LOGIC` پس از اعتبارسنجی کامل از مسیر مشترک توقف ADC/DAC/PWM و callback عبور می‌کند؛ freeze نامطمئن هر دو حالت ON و OFF را رد می‌کند. fixture ‏**۸/۱۵→۲۳/۰**، جهش ‏**۱۶/۱۶**؛ توقف portable ‏**۱۰۷/۰** و پورت با HAL جعلی ‏**۴۱/۰**، نه اثبات برد. callbackهای خروجی و شروع رقیب هنوز نیازمند بررسی‌اند؛ B-9 در صف و STOP باز، شمار **۳۱/۹۸/۳۳**؛ SPI/Native فعال و SciChart محفوظ. [شرح](THREE_SESSION_PROGRESS_R525_2026-11-03.md).

**R282.524، ۲۰۲۶-۱۱-۰۳:** شکست یا timeout ‏MAXPERF دیگر موفقیت ظاهری نیست؛ وضعیت نامعلوم، START/SET_LOGIC را در همان شیء میزبان می‌بندد و UI در صورت عدم تأیید، hold را حفظ می‌کند. fixture میزبان ‏**۱/۱۴→۱۵/۰** و UI ساختگی ‏**۲/۱۴→۱۶/۰**؛ نه برد، WPF یا اندازه‌گیری فیزیکی. شکست STOP قبلی با ACK خاموش‌سازی MAXPERF پاک نمی‌شود؛ اتصال مجدد به‌تنهایی reset نیست. ‏B-9 در صف و STOP باز، شمار **۳۱/۹۸/۳۳**؛ SciChart محفوظ، SPI و Native فعال، کرش و فقط 3D رباتیک معوق. [شرح](THREE_SESSION_PROGRESS_R524_2026-11-03.md).

**R282.523، ۲۰۲۶-۱۱-۰۳:** ‏STOP/MAXPERF روی پورت اختیاری جدید، پس از توقف pacing، پیشوند NDTR را پیش از قطع DMA مشاهده و سپس با loss و K درست flush می‌کند؛ HAL ناموفق یا cursor کهنه با BUSY و fault چسبنده، بدون خواندن بافر نامطمئن رد می‌شود. fixture portable ‏**۵/۱۰۲→۱۰۷/۰** و پورت+کنترل واقعی با HAL جعلی **۱۲/۲۹→۴۱/۰**؛ جهش **۲۳/۲۳**. این اثبات برد، conversion پس از NDTR یا تحویل Scope نیست؛ پورت قدیمی gap دارد. ‏A-FW-07 و STOP باز، شمار **۳۱/۹۸/۳۳**؛ SciChart محفوظ، SPI و Native فعال، کرش و فقط 3D رباتیک معوق. [شرح](THREE_SESSION_PROGRESS_R523_2026-11-03.md).

**R282.522، ۲۰۲۶-۱۱-۰۳:** پورت STM32 ابتدا timerهای pacing را متوقف، سپس NDTR هر سه کانال را در وضعیت فعال مشاهده و در صورت نیاز stage می‌کند و بعد DMA را قطع می‌کند. fixture یکسان fake HAL ‏**۴۰/۱۲→۵۲/۰**؛ آزمون مستقل ‏**۵۳/۰** و جهش قابل‌کامپایل **۹/۹**، نه برد. callback portable هنوز پیش از این مرحله flush می‌کند؛ conversion در پرواز، دور کامل پنهان، HAL/cache و drain میزبان بازند. ‏A-FW-07 و STOP باز، شمار **۳۱/۹۸/۳۳**؛ SciChart محفوظ، Native/SPI فعال، کرش و فقط 3D رباتیک معوق. [شرح](THREE_SESSION_PROGRESS_R522_2026-11-03.md).

**R282.521، ۲۰۲۶-۱۱-۰۳:** release چارت بومی پس از لغو یا تغییر view بازگشتی دیگر draft/click قدیمی را اعمال نمی‌کند؛ تغییر صرفاً ظاهری border همچنان stroke معتبر را نگه می‌دارد. روی fixture یکسان، fake-WPF ‏**۱۱۵۶/۶→۱۱۶۲/۰**، pure ‏**۶۶۲/۰** و جهش‌های جدید **۴/۴** و قبلی **۵/۵**؛ نه WPF/Windows یا برد. ‏F10 باز و SciChart محفوظ؛ شمار **۳۱/۹۸/۳۳**. [شرح](THREE_SESSION_PROGRESS_R521_2026-11-03.md).

**R282.520، ۲۰۲۶-۱۱-۰۳:** twin دیجیتال گزارش در scratch پس از دو patch سخت‌گیرانه و RNG آزمون اصلاح‌شده، ‏۲۷/۰ و wire ‏۲۶/۰، با ۱۰۰۰ جریان و ۱۵٫۴۶ میلیون واژهٔ نمونه شد؛ این برد/firmware یا ۱۵ میلیون مورد مستقل نیست. اصل ZIP هنوز زیر GCC دو خطا دارد؛ CI/Actions ‏۴۰۳ و B29 باز. باتری R519 پس از ۲۵ پاس در مرحلهٔ ۲۶/۲۱۷ به guard قدیمی رسید؛ اصلاح هدفمند ۱/۱ و ۸/۸ منفی، نه پاس جامع. شمار **۳۱/۹۸/۳۳**؛ SciChart محفوظ، Native/SPI فعال، کرش و فقط 3D رباتیک معوق. [شرح](THREE_SESSION_PROGRESS_R520_2026-11-03.md).

**R282.519، ۲۰۲۶-۱۱-۰۳:** سه guard عامل شکست static ‏R516 اصلاح شدند؛ کنترل مستقل ‏۱۰/۴→۱۴/۰ و guard تاریخی ‏۹/۰. guard نوع همچنان heuristic و وابسته به ترتیب set است؛ اجرای جامع جدید هنوز مشاهده نشده و شکست قبلی پاک نمی‌شود. شمار **۳۱/۹۸/۳۳**؛ STOP، packed، SPI پرسرعت و Native فعال/باز؛ SciChart محفوظ، کرش و فقط 3D رباتیک معوق. [شرح و بازتولید](THREE_SESSION_PROGRESS_R519_2026-11-03.md).

**R282.518، ۲۰۲۶-۱۱-۰۳:** ring میانی پیش از wrap با حفظ slot/مرز gap بازپایه و سرریز شمارندهٔ خواندن tap/stage پیش از مصرف رد می‌شود؛ شمار تشخیصی stage و جمع Scope اشباع را نام می‌برند. Core مصنوعی ‏۲/۹→۱۱/۰، جهش ‏۱۲/۱۲ و oracle دوکاناله؛ نه Windows/برد و نه بازیابی خودکار tail. battery مستقل R516 پس از ۱۳۹ پاس در مرحلهٔ ۱۴۰/۲۰۷ شکست خورد؛ fixture مربوط به refusal قدیمی اصلاح و UDP ‏۲۶/۰ شد؛ static همان snapshot ‏۳ شکست از ۵۳۸ داشت و اجرای جامع هنوز پاس نیست. شمار **۳۱/۹۸/۳۳**؛ STOP، ADC8، packed و SPI پرسرعت باز؛ SciChart محفوظ، Native/SPI فعال، کرش و فقط 3D رباتیک معوق. [شرح](THREE_SESSION_PROGRESS_R518_2026-11-03.md).

**R282.517، ۲۰۲۶-۱۱-۰۳:** ‏SL-20 فقط نرم‌افزاری بسته: repeat فاز را ادامه می‌دهد، ورود دوباره reset و hold شمرده می‌شود؛ منبع خشک Auto، overflow و خطای child صریح‌اند، UI تک‌منبعی خروجی شکست‌خورده را پخش نمی‌کند و tail را نامعلوم می‌گوید. Core ‏۹/۷→۱۶/۰، جهش ‏۱۰/۱۰، UI جعلی ‏۶/۰ و جهش ‏۵/۵، Signal ‏۵۸۹/۰ با ۱۸۶ skip؛ نه Windows/DAC. ‏SL-09 و fractional drift باز؛ شمار **۳۱/۹۸/۳۳**. STOP/tail، ADC8، packed فیزیکی، provenance و SPI پرسرعت باز؛ SciChart محفوظ، Native/SPI فعال، کرش و فقط 3D رباتیک معوق. [شرح](THREE_SESSION_PROGRESS_R517_2026-11-03.md).

**R282.516، ۲۰۲۶-۱۱-۰۳:** از ۲۸ شکست static snapshot قدیمی R511، بازاجرای هدفمند با وابستگی درست ۲۵ پاس/۳ شکست داد. سه guard/census برای اسپیکر، پاک‌سازی XY و API عمومی pending اصلاح شدند: اسپیکر ۹/۹ منفی، XY ‏۱۴/۱۴، Pair ‏۲۳/۰؛ نه آزمون جامع سبز یا Windows/برد. battery از این پس نبود NumPy/SciPy را پیش از شروع گزارش می‌کند؛ اجرای قدیمی پس از ۱۵۸ پاس ناقص ماند. شمار **۳۰/۹۹/۳۳**؛ STOP/tail، ADC8، packed فیزیکی، provenance و SPI پرسرعت باز؛ SciChart محفوظ، Native/SPI فعال، کرش و فقط 3D رباتیک معوق. [شرح](THREE_SESSION_PROGRESS_R516_2026-11-03.md).

**R282.515، ۲۰۲۶-۱۱-۰۳:** ‏MM-09 بخشی پیش رفت، اما باز است: mid-crossing واقعاً مشاهده‌شده مقادیر اختیاری period/frequency/duty می‌دهد؛ anchor و seam جعل نمی‌شوند، فیلدهای قدیمی حفظ‌اند و Scope ‏`~`/`*` را توضیح می‌دهد. Core ‏۲/۱۴→۱۶/۰، جهش ۱۰/۱۰، UI fake ‏۱/۶→۷/۰، Scope/Measurement ‏۶۳۲/۰ با ۱۷۶ skip؛ نه Windows/برد. static snapshot قدیمی R511 ‏۲۸/۵۳۸ شکست داشت و battery پس از ۱۵۸ پاس به نبود NumPy خورد؛ بازاجرای هدفمند در جریان. شمار **۳۰/۹۹/۳۳**؛ STOP/tail، ADC8، packing فیزیکی، provenance و SPI پرسرعت باز؛ SciChart محفوظ، Native/SPI فعال، کرش و فقط 3D رباتیک معوق. [شرح](THREE_SESSION_PROGRESS_R515_2026-11-03.md).

**R282.514، ۲۰۲۶-۱۱-۰۳:** ‏SL-03 در دامنهٔ نرم‌افزاری بسته: پس از گرفتن هر دو view مشترک، درخواست نامساوی یا تکرار یک سمت پیش از تغییر state رد و twin حفظ می‌شود. تک-view قدیمی و late-join یک بلوک محفوظ؛ پس از چند بلوک solo باید reset کرد. ‏۶/۹→۱۵/۰، جهش ۱۰/۱۰ با دو مورد حساس به پیام، Pair ‏۲۳/۰، Signal ‏۵۸۶/۰ با ۱۸۶ skip؛ نه Windows/DAC. شمار **۳۰/۹۹/۳۳**؛ STOP/tail، ADC8، packing فیزیکی، provenance و SPI پرسرعت باز؛ SciChart محفوظ، Native/SPI فعال، کرش و فقط 3D رباتیک معوق. [شرح](THREE_SESSION_PROGRESS_R514_2026-11-03.md).

**R282.513، ۲۰۲۶-۱۱-۰۳:** جست‌وجوی دیجیتال الگوی hex ناقص را کوتاه نمی‌کند؛ UI خطای صریح و پاک‌سازی نتایج قدیمی دارد. پایان نامعتبر/باز رویداد مانع matcher است، نه بایت تأییدشده. ‏۴/۱۹→۲۳/۰، جهش ۱۱/۱۱، UI fake ‏۴/۲→۶/۰، SPI audit ‏۶۰/۰ و LA ‏۴۹۳/۰ با ۱۸۶ skip؛ نه Windows یا برد. پشتیبانی ASCII و فرمت‌های معتبر قبلی حفظ؛ hardware trigger، gap/provenance و SPI پرسرعت همچنان باز. شمار **۲۹/۱۰۰/۳۳**؛ STOP و tail فیزیکی، ADC8 و packing برد باز؛ SciChart محفوظ، Native و SPI فعال، کرش و فقط 3D رباتیک معوق. [شرح](THREE_SESSION_PROGRESS_R513_2026-11-03.md).

**R282.512، ۲۰۲۶-۱۱-۰۳:** پاسخ non-OK فرمان STOP دیگر موفقیت نیست و Scope خطا/احتمال ادامهٔ برد را نشان می‌دهد؛ callback نسل قدیمی حتی پس از توقف اجرای تازه hint آن را عوض نمی‌کند. baseline ‏۳/۸→۱۱/۰، جهش ‏۵/۵، UI جعلی ‏۵/۰، START synthetic ‏۶۴/۰؛ نه Windows/برد. Host `Idle` اثبات توقف فیزیکی نیست؛ detach زودهنگام tap، tail، late packet، DMA/NDTR/cache و zero-loss باز؛ شمار **۲۹/۱۰۰/۳۳**. static و باتری مستقل snapshot R511 در جریان‌اند. کرش و فقط 3D رباتیک معوق؛ SPI/Native فعال و SciChart محفوظ. [شرح](THREE_SESSION_PROGRESS_R512_2026-11-03.md).

**R282.511، ۲۰۲۶-۱۱-۰۳:** زوج A/B فقط نمونه‌های واقعی را نگه و منتشر می‌کند؛ math طول نابرابر و جدول DAC کوتاه رد می‌شوند، UI تاریخچهٔ B نمی‌سازد. Spectrum هشدار seam دارد و Send بی‌صدا B را فعال نمی‌کند. SL-14 و SL-18 در محدودهٔ نرم‌افزاری بسته؛ pair ‏۳/۲۰→۲۳/۰ و mutation ‏۱۷/۱۷، spectrum ‏۸/۷→۱۵/۰ و mutation ‏۸/۸، UI ساختگی نه WPF. Scope شمار فریم/نقطهٔ محور withheld را گزارش می‌کند نه بازیابی. static موقت ‏۱/۵۳۸ شکست؛ static نهایی هنوز لازم است. شمار مرجع **۲۹/۱۰۰/۳۳**. STOP، tail، ADC8، packing واقعی، provenance، Windows و برد باز؛ کرش و فقط 3D رباتیک معوق، SPI/Native فعال و SciChart محفوظ. [شرح](THREE_SESSION_PROGRESS_R511_2026-11-03.md).

**R282.510 — sweep و شکل:** ‏SL-11/SL-12 در محدودهٔ نرم‌افزاری بسته؛ دورهٔ کسری با remainder و مبدأ صفر opt-in، پیش‌فرض legacy و خروجی دورهٔ صحیح در fixture محفوظ. قرارداد مثلث‌های متفاوت و هشدار alias/DC روشن شد، نه anti-alias یا پذیرش pin. ‏**۳/۱۶→۱۹/۰**، oracle ‏۲۰۴، جهش ‏۱۵/۱۵، شکل ‏۶/۰؛ همه مصنوعی. باتری snapshot R507 بدون static ‏۱۷۴/۱۷۴ و static جدا ۵ شکست از ۵۳۸؛ شمار **۲۷/۱۰۲/۳۳**. [شرح](THREE_SESSION_PROGRESS_R510_2026-11-03.md).

**R282.509 — مرز اندیس ADC و SUM:** gap غیرقابل‌نمایش با حفظ نمونه و برچسب تخمینی کنار گذاشته می‌شود؛ اگر خود فریم جا نشود، تمام همان فریم با شمار مشخص رد و fault اعلام می‌شود، نه wrap یا zero-loss. baseline ‏**۱۱۹/۱۱→۱۳۰/۰** و جهش **۴۲/۴۲** مصنوعی؛ شمار SUM در START تازه reset می‌شود. فاز K، STOP و صحت برد باز؛ شمار مرجع **۲۵/۱۰۴/۳۳** بدون تغییر. [شرح](THREE_SESSION_PROGRESS_R509_2026-11-03.md).

**R282.508 — timestamp ADC:** بازهٔ نامزدها با وضوح ۱µs محاسبه می‌شود؛ در ۱ MS/s فاصلهٔ یک نمونه دیگر صفر فرض نمی‌شود و در ۲ MS/s ابهام با حد پایین و اندیس تخمینی مشخص است. baseline ‏۹۶/۸، نهایی با ۱۵ assertion تازه ‏۱۱۹/۰، oracle ‏۲۰٬۰۰۰ مورد و جهش ‏۳۲/۳۲؛ firmware/host/tap مصنوعی‌اند. STOP، فاز K، سرریز اندیس producer و صحت فیزیکی باز؛ ردیف تازه‌ای بسته نشد و شمار **۲۵/۱۰۴/۳۳** است. [شرح](THREE_SESSION_PROGRESS_R508_2026-11-03.md).

**R282.507 — Measurement:** ‏Core ‏۱۵/۰، histogram/jitter UI جعلی ‏۶/۰، stats جعلی ‏۳۵/۰، جهش ‏۱۶/۱۶، XML/policy ‏۷/۷؛ تست واقعی WPF/برد انجام نشده. sampleهای نمایش ممکن است conditioned باشند و OLS فرض آماری دارد. آزمون سابق R440 ابتدا روی mutant اشتباه fail شد، anchorها جدا و همهٔ ۱۸ mutant سپس caught شدند. [روش](../tools/MeasurementHistogramJitterProbe/README.md).

**R282.506 — خروجی LA:** ‏Core ‏۱۶/۰، fake UI ‏۶/۰، جهش ‏۱۴/۱۴ و XML با ۵ کنترل منفی و parser مستقل روی یک fixture؛ X نمادین، CSV grid پایین‌نمونه‌برداری‌شده و reader نادیده‌گیرندهٔ comment محدودیت دارند. Windows/برد و فایل قدیمی باز؛ [روش](../tools/LogicGapExportProbe/README.md). static راند ۵۰۳ جدا **۵۳۸/۵۳۸** و باتری همان snapshot با skip-static **۱۵۸/۱۵۸** به پایان رسید، نه روی کد R504 به بعد.

**R282.505 — Arb:** ‏Core ‏۱۱/۰، handler واقعی با کنترل جعلی ‏۱۳/۰، جهش ‏۱۳/۱۳ و XML با ۷ کنترل منفی و R230 با یک کنترل منفی؛ بازسازی و محدودیت‌ها در [روش](../tools/ArbPointPlanProbe/README.md). Windows/WPF و DAC واقعی تست نشده‌اند؛ کارت دستی فقط اختیاری است.

**R282.504 — فرمت ADC:** فرمت نامناسب برای mode/SID مصنوعی رد و axis estimated می‌شود؛ ‏۶۶/۰ و جهش ۷/۷، grid ‏۷۸/۰، RAW8 ‏۱۱/۰ و handshake ‏۸۲/۰. تست firmware قدیمی/برد و STOP هنوز بازند؛ تست دستی تازه تحمیل نمی‌شود. [روش](../tools/AdcSessionFormatProbe/README.md).

**R282.503 — کیفیت static:** snapshot راند ۴۹۹ برابر ۱۴۵/۱۴۶ و مرحلهٔ آخر با ۵/۵۳۸ شکست پایان یافت. اصلاح هدفمند: mirror عضو ۳۰/۳۰، model ‏۱۷/۱۷، event ‏۸/۸، census ‏۳/۳، جهش ‏۱۰/۱۰ و compiler ‏۴/۴؛ R33 جدا با وابستگی‌ها بدون خطا. census روی کد ثابت نتیجهٔ byte-identical و حدود ۹۳→۱۷ ثانیه داشت. full static تازه و باتری کامل جدید باید جدا تمام شوند؛ [روش](../tools/StaticGuardIntegrityProbe/README.md).

**R282.502 — رگرسیون Arb:** ‏Core ‏۱۸/۰، fake UI ‏۹/۰، جهش ‏۱۳/۱۳ و XML با ۷ کنترل منفی؛ one-shot قدیمی حفظ و loop پیش‌فرض UI شد. benchmark و fallback در [روش](../tools/ArbLoopIntegrityProbe/README.md) است؛ Windows/WPF، export/پخش فیزیکی و ضد alias تأیید نشده‌اند.

**R282.501 — دروازهٔ static:** اجرای طولانی روی درخت متغیر با ۶ شکست از ۵۳۸ پایان یافت؛ BOM فایل SPI اصلاح و کنترل مستقل آن پاس شد، یک timeout و چهار خطای guard باید در snapshot تازه تعیین تکلیف شوند. این اجرا پاس نیست.

**R282.501 — رگرسیون ADC:** ‏C sender با موتور/TX ساختگی → EnfDevice ‏۷۸/۰ و جهش ‏۱۰/۱۰؛ self-test ‏۶۳۶/۰ با ۱۸۶ skip، RAW8 ‏۱۱/۰، packed parser ‏۳۵۶/۰، handshake ‏۸۲/۰. Windows، سخت‌افزار، مقیاس پنج aggregate و STOP پاس نشده‌اند. تست تازهٔ کاربر الزام ندارد. [شرح](THREE_SESSION_PROGRESS_R501_2026-11-03.md).

**R282.500 — رگرسیون RLE بلند:** C ‏۱۱/۰ عادی و sanitized، C# ‏۱۰/۰، mutation ‏۱۳/۱۳، parser/fake ‏۱۸/۰؛ host firmware ‏۲۹۲/۲۹۲، FFTA ‏۳۴/۳۴ و fake-port ‏۲۱۴/۲۱۴ در هر دو build. self-test بخش LA/Transport با مدل ‏۶۳۵/۰ و ۱۸۶ skip است؛ اینها Windows، Cube یا برد نیستند. تست تازهٔ کاربر الزام ندارد. [شرح](THREE_SESSION_PROGRESS_R500_2026-11-03.md).

**R282.499 — تست‌های خودکار و مرز پذیرش:** ‏ENOB عددی ۳/۰، برچسب ۶/۰، کنترل منفی ۶/۶؛ نویز RMS ‏۸/۰ و UI نرخ ‏۳/۰، جهش ‏۸/۸ + ۲/۲؛ SPI plan/decoder ‏۷/۰، regression ‏۵۹/۰، جهش ‏۴/۴ و wiring ‏۱/۱ با ۲ کنترل منفی. Core مرجع و App metadata مصنوعی‌اند، Windows/WPF و برد نیستند. برای SPI، پیشنهاد ۱۰ MS/s توان واقعی یا بی‌اتلافی را ثابت نمی‌کند؛ خودکار اعمال نمی‌شود و بررسی loss/phase باز است. تست‌های موفق کاربر تکرار نشوند؛ [شرح](THREE_SESSION_PROGRESS_R499_2026-11-03.md).

**R282.498 — صف جاری:** صف push prefix را حفظ می‌کند اما Live پس از فشار ادامه نمی‌دهد؛ gap دقیق، firmware/برد، STOP و Windows باز. SPI عادی/پرسرعت، ADC، MSO و Native فعال؛ کرش معوق و تست تکراری تحمیل نشود. [شرح](THREE_SESSION_PROGRESS_R498_2026-11-03.md).

**R282.497 — صف پیشین:** B4/B14 در دامنهٔ نرم‌افزاری بسته، پذیرش Windows/برد و STOP/gap باز است؛ از کاربر اکنون تکرار یا تست کرش خواسته نمی‌شود. ادامهٔ ADC/LA، SPI، MSO، Measurement و Native. [شرح](THREE_SESSION_PROGRESS_R497_2026-11-03.md).

**R282.496 — صف پیشین:** MM-10 و MS-09 در مدل مستقل بسته‌اند؛ پذیرش Windows جداست. کار بعدی: STOP/freeze و ADC/LA، SPI عادی/پرسرعت، MS-08، Measurement/Signal Lab و Native. کرش فعلاً معوق؛ هیچ تست تکراری تحمیل نشود. [شرح](THREE_SESSION_PROGRESS_R496_2026-11-03.md).

**R282.495 — صف پیشین:** کرش فعلاً با خواست کاربر معوق است؛ کارت dump پایین تاریخی است و هیچ اقدامی از کاربر نمی‌خواهد. ادامهٔ کار ایجنت: بستن ردیف‌های قابل‌اثبات سه سشن، حفظ داده و gap در ADC/LA، SPI عادی و پرسرعت، MSO/Measurement/Signal Lab و Native؛ فقط 3D رباتیک معوق و SciChart محفوظ. loss raw و STOP/برد بازند. [شرح](THREE_SESSION_PROGRESS_R495_2026-11-03.md).

**R282.494 — صف پیشین، ۲۰۲۶-۱۱-۰۳:** بعد از شش راند، تنها بررسی اختیاریِ کاربر جست‌وجوی dump موجود در [کارت جاری](MANUAL_TESTS.md) است؛ بازتولید کرش، build/flash و تکرار تست‌های موفق خواسته نمی‌شود. برای ایجنت: freeze DMA و bounded drain/epoch، اندیس/aggregate8، SPI عادی و پرسرعت/RLE، Measurement/MSO/FFT/STFT و Native در کنار SciChart؛ علت LA بالای ۱ MS/s و علت crash نامعلوم‌اند. [گزارش شش راند](INTEGRITY_PROGRESS_R489_R494_2026-11-03.md)؛ مرجع ۱۴/۱۱۵/۳۳ و تخمین مشروط بستهٔ نزدیک **۴ تا ۸ راند دیگر**، نه کل پروژه.

**R282.488 — وضعیت پیشین، ۲۰۲۶-۱۱-۰۲:** محور SKIP با K و دقت کسری SUM اصلاح شد؛ نیم‌چرخهٔ dseq رد، شمار گپ اشباع و timestamp نامعتبر/اندیس تخمینی نام‌گذاری می‌شود. sender C قابل‌حمل و Transport/tap مصنوعی **95/0**، جهش **24/24**؛ Native snapshot دکمهٔ A/B و snap اختیاری دارد، fake-WPF **1150/0** و جهش **4/4**. فاز غیرمضرب K اکنون تخمینی نشان داده می‌شود ولی مرز دقیق و overflow اندیس producer در diagnostic همچنان بازند؛ خروج صفر آن یعنی بازتولید، نه رفع. پرچم در تمام فایل‌های ذخیره منتشر نمی‌شود. مقیاس ADC8 تجمیعی هشدار دارد، حدسی تغییر نکرده است. STOP، کرش، Windows و برد همچنان بازند. [جزئیات و روش](ADC_TIMELINE_NATIVE_R488_2026-11-02.md). کارت جاری فقط بررسی اختیاری dump است؛ تست موفق قبلی را تکرار نکنید. SPI معمولی/پرسرعت و گرافیک بومی فعال، SciChart محفوظ و فقط 3D رباتیک معوق؛ LA فقط Port H متصل، ۱۶ خط نرم‌افزاری محفوظ. برآورد مشروط بستهٔ نزدیک **۵ تا ۹ راند دیگر**، نه پایان همهٔ ردیف‌های باز.

**صف پیشین R282.487:** `error.txt` تازه startup ‏R282.486، ‏5127/0 و یک اجرای ۱۰بیت `wire=LEGACY` دارد؛ تطبیق آن با Event فقط در فرض UTC+03:30 از نظر ثانیه سازگار است و بدون تاریخ/PID قطعی نیست. تنها بررسی درخواستی از کاربر *اختیاری* است: وجود dump با PID ‏`47260` و زمان رویداد در مسیرهای راهنمای [B43](B43_CRASH_EVIDENCE_KIT.md)، بدون نصب، تکرار تست یا بازتولید کرش. فقط نام/زمان/اندازه را اطلاع دهد؛ full dump و متن تحلیل ممکن است خصوصی باشند و قبل از اشتراک باید بررسی شوند. نبود dump، موفقیت 5127/0 یا تست موفق قبلی را باطل نمی‌کند و دلیل تنظیم WER نیست. فعال‌سازی جمع‌آوری آینده، اجرای debugger و بازتولید فقط با تصمیم جداگانهٔ کاربر.

**کارهای ایجنت، نه درخواست انباشته از کاربر:** طراحی مدل freeze DMA و ownership/drain با failure و reorder/epoch، سپس کنترل مصنوعی و در صورت امکان Cube link/board؛ بازبینی علت کرش بر پایهٔ dump مرتبط اگر وجود داشت؛ ادامهٔ نمودار Native 2D در کنار SciChart و markerهای صادقانه؛ SPI عادی/پرسرعت و RLE، recorder، trigger، FFT/STFT، MSO/Measurement/Signal Lab؛ آزمایش تک‌موردی Windows/برد فقط پس از آمادگی و رضایت. فعال‌شدن packing در تست‌های موفق قبلی با width ثبت نشده و لاگ تازه فقط یک `LEGACY` دارد؛ LA بالای ۱ MS/s هنوز باز است؛ تست موفق گذشته را دوباره تحمیل نکن. Port H فقط، Port D/خطوط آزاد خاموش، ۱۶ خط نرم‌افزاری حفظ. تخمین مشروط این بسته **۵–۹ راند دیگر**؛ کل ۱۶۲ ردیف و تشخیص قطعی کرش نیست.

**صف پیشین R282.486:** کاربر Core **5127/0**، کارکرد ۸‌بیت، Scope با ۱۰/۱۲/۱۴ با و بدون تیک و Capture/Native snapshot را گزارش کرده؛ در آن گزارش نسخه/skip/firmware و فعال‌شدن واقعی packing معلوم نبودند. شاهد جداگانهٔ اجرای LEGACY در صف جاری بالاست. علت LA بالای ۱ MS/s همچنان باز است. کارت قدیمی width در [MANUAL_TESTS](MANUAL_TESTS.md) تاریخی شده و درخواست فعال نیست؛ فلش، سیگنال خارجی و تکرار تست‌های موفق خواسته نمی‌شود.

**STOP — دو مسئلهٔ باز شناسایی‌شده در R282.486:** ۱) پس از آخرین poll، نمونه‌های تازهٔ engine تا توقف فیزیکی می‌توانند در totals نباشند؛ مدل با ۲۳ نمونه در چهار حالت و عادی/sanitizer عمداً شکست می‌خورد. ۲) packet معتبر پس از پاسخ STOP، چون میزبان Idle و SID پاک است، تحویل نمی‌شود؛ خواب Scope آن را drain نمی‌کند. پیش از رفع، freeze/NDTR/cache و قرارداد bounded drain/epoch و ترتیب دوباره‌راه‌اندازی طراحی و با race test آزموده شود. محافظ finals کهنه و STOP هم‌زمان در میزبان جداگانه پیاده و synthetic بررسی شده‌اند؛ هیچ‌کدام پذیرش سخت‌افزاری نیستند. [جزئیات](ADC_START_PACKING_2026-11-02.md).

**CRC اختیاری:** ناسازگاری نام‌ها و مقادیر در HAL واقعی ZIP اصلاح شد؛ ترجمهٔ ARM پورت با/بدون `ENF_CRC_HW` و fake-HAL ‏12/12 عادی/sanitized با 5/5 mutant پاس‌اند. این Cube link یا CRC روی برد نیست؛ قبل از فعال‌سازی عملی، هر دو مستقل بررسی شوند. [بازسازی](../tools/AdcArmObjectProbe/README.md#actual-h743-hal-headers-and-optional-crc-adapter).

**ADC-COUNT-U32:** سورس wide و epoch اصلاح و در host/fake با رگرسیون **161/161 + 20/20** عادی/sanitized، جهش **9/9** و FFT **34/34 + 1/1 mutant** بررسی شده است؛ پذیرش عملی باز است. wire همچنان low32 و NDTR ناتوان از تشخیص دور کامل بین pollهاست؛ ARM/Cube/link/map، Windows/WPF، برد، STOP، CPU و throughput واقعی آزموده نشده‌اند. در aggregate و finals ناسازگار `unaccounted` نامعلوم است، نه loss ساختگی. [جزئیات](ADC_START_PACKING_2026-11-02.md).

**برآورد پیشین R282.486:** پنج aggregate هشت‌بیت و gap، SPI معمولی/پرسرعت و RLE، Scope/recorder/trigger، MSO/Measurement/FFT/STFT و native 2D با SciChart و rollback محفوظ. فقط 3D رباتیک معوق؛ Port H متصل، Port D و خطوط بی‌اتصال خاموش با پشتیبانی ۱۶ خطی. **۴ تا ۸ راند دیگر** برای بستهٔ نزدیک مشروط به نتیجه و دسترسی، نه اتمام کل پروژه.

**صف تاریخی پیش از R282.486:** کاربر رفع ۸‌بیت و Core self-test **5127/0** را گزارش کرده، ولی نسخه، skip، revision و firmware نامشخص‌اند؛ START/self-test تکرار نمی‌شوند. [یک کارت اختیاری](MANUAL_TESTS.md) شامل build ویندوز و یک snapshot چارت Logic است، بدون فرض سیگنال خارجی یا flash. آزمون‌های معوق قبلی تحمیل یا پاس فرض نمی‌شوند. کنترل‌های مصنوعی packing، سازگاری، SPI و native در [ADC](ADC_START_PACKING_2026-11-02.md) و [LA/SPI](NATIVE_LOGIC_SPI_R485_2026-11-02.md) آمده‌اند؛ ARM/Cube/map، Windows و برد، throughput/continuity و aggregate همچنان بازند. **۳ تا ۷ راند دیگر** برای بستهٔ نزدیک، مشروط به شواهد و نه کل پروژه.

**نتیجهٔ تاریخی خودکار v6:** battery مصنوعی **112/112** و static جامع جداگانه **538/538** روی محصول هم‌هش؛ Windows/WPF، Cube/GCC و برد نیستند. diagnostic شکست شناخته‌شدهٔ زیر در این پاس‌ها شمرده نشده است. [handoff و fingerprint](NEXT_AGENT_HANDOFF_2026-10-27.md).

**شکست تاریخی نشست طولانی پیش از اصلاح — `ADC-COUNT-U32`:** diagnostic مصنوعی عبور شمارندهٔ ۳۲بیتی در firmware برای هر دو legacy و packed خروج **۱** دارد: ۶۰۰ نمونه در حالت non-wrap فرستاده شد، اما با wrap نه ارسال شد و نه افت ثبت شد؛ برد آزمایش نشده است. رفع باید engine/ring/cursor/timestamp/epoch و loss را با هم پوشش دهد؛ [جزئیات](ADC_START_PACKING_2026-11-02.md).

**صف تاریخی START و ADC، پیش از R282.485:** کارت قبلی START با گزارش موفق کاربر جایگزین شد؛ [کارت اختیاری](MANUAL_TESTS.md) اکنون فقط بررسی build ویندوز است. بدون flash نمی‌توان نسخهٔ firmware را تغییر داد. تست‌های معوق قبلی نه تحمیل می‌شوند و نه پاس فرض. گام بعدی: تفسیر evidence واقعی، قرارداد نسخه/قابلیت و شمار دقیق قطعات packing، سازگاری قدیمی، CPU/throughput و aggregate؛ [جزئیات و محدودیت‌ها](ADC_START_PACKING_2026-11-02.md). سه سشن، SPI معمولی/پرسرعت و native فعال و SciChart محفوظ؛ فقط 3D رباتیک معوق، فقط Port H متصل، ۱۶ خط نرم‌افزاری. **۴ تا ۸ راند دیگر** برای بستهٔ نزدیک، مشروط به نتایج.

**صف پیشین ادامهٔ v0.11:** خودآزمایی جدید یا بازاجرای تست‌های معوق از کاربر الزام نمی‌شود. فقط در صورت فرصت، کارت [MANUAL_TESTS](MANUAL_TESTS.md) کنترل اختیاری خطای fingerprint قبلی است؛ به معنی آزمون محصول/برد نیست. میزبان برای RAW ‏I8 اصلاح و با fake آزموده شده، اما پنج aggregate، بودجهٔ RLE، firmware قدیمی، integrity واقعی، WPF و برد بازند. اولویت‌ها و شمار آزمون‌ها در [گزارش ادامه](INTEGRITY_CONTINUATION_2026-11-02.md)؛ باتری مصنوعی **101/101 مرحله با خروج صفر** و static مستقل **538/538** روی snapshot ثابت `7a068ce` پاس شدند. گزارش واقعی خود کاربر **5127/0 با دو skip** است. سه سشن، SPI پرسرعت، Scope/recorder/trigger، MSO/Measurement/FFT/STFT و نمودار بومی فعال؛ SciChart محفوظ و فقط 3D رباتیک معوق. Port H فعلی، خطوط بی‌اتصال و Port D خاموش، پشتیبانی ۱۶ خط محفوظ. برآورد بستهٔ نزدیک **۴ تا ۸ راند دیگر** مشروط به نتایج، نه کل پروژه.

**ممیزی Debugs v0.11 — وضعیت پیش از ادامه، تاریخی، ۲۰۲۶-۱۱-۰۲:** [مرجع سه سشن و ۱۶۲ ردیف](DEBUGS_V011_REFERENCE_2026-11-02.md) شامل ۱۳ انجام‌شده، ۱۱۶ باز و ۳۳ در صف است؛ اینها ردیف‌های هم‌پوشان‌اند، نه ۱۶۲ کار مستقل. آخرین `selftest.txt` کاربر **R282.484، 5127/0** است، اما FFTA و Script Lab دو placeholder skipped دارند؛ این گزارش اثبات board یا Windows/WPF کامل نیست. **نقص باز اولویت‌دار:** `EnfDevice` با برد ساختگی و فریم‌های منطبق با بسته‌بندی firmware برای ADC هشت‌بیتی در RAW، MINMAX، AVG، SKIP، RMS و SUM مقیاس ولتاژ ناسازگار نشان می‌دهد؛ RAW **255/256** اختلاف، شش کنترل ۱۶بیتی پاس و diagnostic عمداً **exit 1** دارد. قرارداد parser و سازگاری نسخهٔ firmware باید قبل از اصلاح سنجیده شوند؛ board واقعی اجرا نشده است. همهٔ ۲۶ vector به C# رسیده‌اند ولی CAN-FD CRC17 و نام Manchester اختلاف ثبت‌شده دارند؛ twin با `-Werror` اصلی شکست خورد و فقط با تخفیف sign-compare در scratch اجرا شد. SPI پرسرعت و native chart فعال و SciChart محفوظ است؛ فقط 3D رباتیک معوق، فقط Port H متصل و ۱۶ خط نرم‌افزاری محفوظ است. تکرار self-test تازه یا تست‌های قبلی لازم نیست؛ یک کنترل اختیاری فقط برای سند در [MANUAL_TESTS](MANUAL_TESTS.md). برآورد مشروط بستهٔ نزدیک **۵ تا ۹ راند دیگر**، نه پایان کل پروژه. متن‌های بعدی تاریخی‌اند.

**صف تاریخی پیش از ادامه:** هیچ تست کاربر جدید برای این ممیزی لازم نیست. کنترل اختیاری سند/ZIP در [MANUAL_TESTS](MANUAL_TESTS.md) برد یا self-test نیست. آزمون‌های Windows/WPF و برد پیشین تا فرصت کاربر بازند و انباشته یا پذیرفته فرض نمی‌شوند. diagnostic ۸بیتی یک آزمون ساختگی داخلی و عمداً ناموفق است؛ تا اصلاح، آن را سبز گزارش نکن.

**R282.477–484 — وضعیت تاریخی، ۲۰۲۶-۱۱-۰۲:** گزارش کاربر **Core 5115/0** است؛ build/section/skipped نامعلوم و نه آزمون برد است و نه منتسب به نسخهٔ `R282.484/0.1.484`. Auto-Trim و CAS اکنون identity/revision را محافظت می‌کنند؛ Scope **57/0 fake** و BoardSession **18/0 fake**، ولی freshness و race نهایی فیزیکی باز است. diagnostic یک frame مخدوش نزدیک `long.MaxValue` wrap index و `GapSamples` منفی را بازتولید کرد و عمداً exit 1 دارد؛ اصلاح قرارداد حفظ نمونه/نمایهٔ نامعلوم باز است. نرخ frame پذیرفته‌شدهٔ finite و شمارنده‌های metadata/change: **12/0** مصنوعی و wiring **1/1 + 8/8 negative**. Peeler: Welch تمام‌نرخ و FFT ناحیهٔ نزدیک، **19/0** شامل fallback بالای سقف؛ FFT نتیجهٔ heuristic و leakage عمومی یا همهٔ رکوردهای خیلی بلند اثبات نشده است. SPI C فقط prototype خارج firmware است: **240/240** C/host و API معمولی/sanitized هر یک **18/0**، پنج جریان sanitized و **112/112** oracle ماتریس؛ قرارداد wire/caps، ظرفیت و برد بازند. نمودار native **1125/0 fake** و mutation هدفمند **1/1**؛ جهش‌های Scope/CAS **13/13** و جریان/طیف **9/9**. Signal Lab مدل‌شده **578/0/186 skip**؛ اینها Windows/WPF یا hardware نیستند. جزئیات و بازسازی [`R484`](SCOPE_MSO_SPI_INTEGRITY_R484_2026-11-02.md)، سه گزارش مستقل [`REPORTS_REVIEW`](REPORTS_REVIEW_2026-11-01.md)، یک تست اختیاری [`MANUAL_TESTS`](MANUAL_TESTS.md). SciChart و rollback محفوظ؛ SPI و 3D غیررباتیک فعال و فقط 3D رباتیک معوق. LA فعلی فقط Port H؛ Port D/خطوط بی‌اتصال خاموش و ۱۶ خط نرم‌افزاری محفوظ. تخمین مشروط **۴ تا ۸ راند دیگر**، نه تعداد کل پروژه؛ وضعیت‌های زیر تاریخی‌اند.

**بازآزمون بستهٔ جاری:** باتری مصنوعی **85/85** و static جداگانه **538/538**، با product/firmware یکسان ولی snapshotهای متفاوت؛ doc guard **44/44**. شکست‌های میانی، fingerprint و محدودیت‌ها در گزارش R484 ثبت‌اند؛ اینها تأیید Windows/WPF یا برد نیستند.

**R282.467–476 — وضعیت جاری، ۲۰۲۶-۱۱-۰۲:** گزارش کاربر **Core 5106/0** است؛ build/section/skipped نامعلوم و آزمون برد نیست. Scope Auto-Trim با هشدار history و guardهای فعلی **47/0 fake**؛ MSO Peeler/Math suite گسترش‌یافته **50/0**، wiring **23/0**، render/native preview **15/0 fake** و handler فایل با reader مدل‌شده **69/0**؛ SPI trigger-index مصنوعی **10/0** و **90,000** timestamp. کنترل‌های منفی کامپایل‌شده **27/27**؛ battery بدون static جامع **76/76** و static جداگانهٔ snapshot **538/538**. هیچ‌کدام Windows/WPF، serializer واقعی یا برد نیست. `MixedCapture` placeholderهای تک‌دامنه را علامت می‌زند؛ نبود پرچم اثبات منشأ فیزیکی نیست، فایل قدیمی ممکن است نامعلوم باشد. Sidebandهای strided، epoch پنجرهٔ calibration، no-restart trigger، SPI پرسرعت و offload/caps/continuation و ظرفیت فیزیکی بازند. mirror تاریخی R282 **80/83، exit 1** و سه pin جدید فقط به‌شکل static و با کنترل منفی بررسی شده‌اند. جزئیات و بازسازی [`R476`](MSO_SCOPE_SPI_INTEGRITY_R476_2026-11-02.md)، نقشهٔ جداگانهٔ سه گزارش [`REPORTS_REVIEW`](REPORTS_REVIEW_2026-11-01.md)، یک کارت اختیاری [`MANUAL_TESTS`](MANUAL_TESTS.md). SciChart محفوظ؛ SPI و 3D غیررباتیک فعال، فقط 3D رباتیک معوق. LA فعلی Port H؛ Port D و خطوط بی‌اتصال خاموش، ۱۶ خط نرم‌افزاری محفوظ. برآورد مشروط بستهٔ نزدیک **۵ تا ۹ راند دیگر**، نه اتمام کل پروژه. بلوک‌های بعد تاریخی‌اند.

**R282.458–466 — وضعیت جاری، ۲۰۲۶-۱۱-۰۲:** آخرین گزارش کاربر **Core 5095/0** است؛ build و skip نامعلوم و آزمون برد نیست. SPI scoped interleaving **17/0** و bus/UI fake **15/0**؛ Scope invert و مرز عددی **21/0**، oracle عددی **10000** مورد، segmented **17/0** و tail **10/0** fake؛ setup/hold **16/0** و capture **41/0**؛ STFT custom **8/0** و DFT مستقل **1116** cell؛ native edge oracle **۲۰٬۰۰۰+۱۲٬۰۰۰**. هشدار وضعیت trigger **9/0**؛ جهش‌های جدید **29/29** و قبلی **21/21** فقط مصنوعی‌اند. calibration ممکن است window قبل از تغییر تنظیمات را بخواند؛ AC/GND/BW و هم‌ترازی فیزیکی تأیید نشده‌اند. اعمال بی‌وقفهٔ تنظیم جدید روی trigger مسلح همچنان باز است؛ battery R466 بدون static جامع **63/63**، static جداگانه در زمان ثبت هنوز ناتمام؛ mirror مستقل قدیمی **80/83** و سه اختلاف باز. جزئیات و fingerprint در [`R466`](DATA_INTEGRITY_SPI_SCOPE_R466_2026-11-02.md). یک تست اختیاری در [`MANUAL_TESTS`](MANUAL_TESTS.md)؛ SciChart محفوظ، SPI پرسرعت و chart بومی فعال، فقط 3D رباتیک معوق. Port H فقط؛ Port D و خطوط بدون اتصال خاموش، پشتیبانی ۱۶ خط محفوظ. برآورد مشروط **۴ تا ۸ راند دیگر** برای بستهٔ نزدیک، نه کل پروژه. بلوک‌های بعد تاریخی‌اند.

> سابقهٔ R449–R457 (تاریخی؛ وضعیت جدید بالا مقدم است):
> **R282.449–457 — وضعیت جاری، ۲۰۲۶-۱۱-۰۲:** کاربر **Core 5092 passed / 0 failed** گزارش کرده است؛ build، section و skip نامشخص‌اند و این گزارش آزمون برد نیست. **5032/42 تاریخی** را تغییر ندهید. Rainflow full-rate و numeric **12/0، oracle 5001/5001**؛ I2S **10/0** با reacquisition واقعی؛ JTAG **12/0**؛ ۱۲ بردار تازه **12/0 assertion** شامل اختلاف باز CAN-FD و نام Manchester. SPI فقط word هشت‌بیتی را byte-searchable می‌داند و CS واقعاً مشاهده‌شده را تا event، live-offset و فایل حفظ و decoderهای هم‌نام را در timeline جدا می‌کند؛ **14/0** مصنوعی، با diagnostic جداگانهٔ نقص باز false-negative در byteهای درهم‌رفته. merge رویداد بدون حذف داده و stable **13/0** و mutation هدفمند **21/21**؛ Logic با reader مدل‌شده **487/0 با 184 skip**. Pulse Scope **27/0 diagnostic** عمداً نقص باز inverse/edge در invert را نشان می‌دهد، رفع نشده است. اجرای Windows/WPF و برد، offload و zero-loss تأیید نشده‌اند؛ battery نهایی هنگام ثبت موقت **48/49** است و static جامع هنوز در حال اجراست؛ نتیجه فقط مطابق [`R457`](MEASUREMENT_DECODERS_SPI_R457_2026-11-02.md) و لاگ واقعی است. سه بسته جداگانه در [`REPORTS_REVIEW`](REPORTS_REVIEW_2026-11-01.md)، روش ابزار [`playbook`](AGENT_BUILD_AND_TEST_PLAYBOOK_2026-10-30.md)، یک تست اختیاری [`MANUAL_TESTS`](MANUAL_TESTS.md). SciChart محفوظ؛ گرافیک بومی و SPI پرسرعت فعال، فقط چارت 3D رباتیک معوق. LA فقط Port H؛ Port D و خطوط بدون اتصال خاموش و پشتیبانی نرم‌افزاری ۱۶ خط محفوظ. برآورد مشروط بستهٔ نزدیک **۵ تا ۹ راند دیگر**، نه کل پروژه. بلوک‌های پایین سابقه‌اند.

**R282.442–448 — وضعیت تازه، ۲۰۲۶-۱۱-۰۲:** هفت راند روی Scope freshness، Parallel seam/enable/عدم‌قطعیت، PS/2، SPI deselect و SL-16 برنامه‌ریز DAC انجام شد. آزمون‌های مصنوعی: فایل **62/0 fake + 1342/0 Capture**، lazy **102/0 fake**، Parallel seam **7/0** و enable **8/0**، PS/2 **7/0**، SPI **53/0**؛ DAC **9/0**، oracle گویا **160/160** و sweep **6/6**، جهش‌های **26/26 + 12/12 + 8/8**. بخش‌های Core با reader مدل‌شده: گزارش **443/0 با 189 skip**، Logic **484/0 با 184 skip**، Signal Lab **571/0 با 185 skip**. battery ترتیبی snapshot **40/40** و static جامع **537/537**؛ fingerprint، timeout و محدودیت‌ها در [`R448`](DIGITAL_SCOPE_DAC_R448_2026-11-02.md)؛ نقشهٔ جداگانهٔ سه گزارش در [`REPORTS_REVIEW`](REPORTS_REVIEW_2026-11-01.md). در زمان آن بسته، آخرین گزارش Windows **5032/42** بود؛ WPF، برد و offload تأیید نشده‌اند. یک کارت اختیاری [`MANUAL_TESTS.md`](MANUAL_TESTS.md)، دستور بازسازی [`playbook`](AGENT_BUILD_AND_TEST_PLAYBOOK_2026-10-30.md). Port H تنها گروه متصل؛ Port D و خطوط بی‌اتصال خاموش و ۱۶ خط نرم‌افزاری محفوظ؛ SPI پرسرعت فعال و فقط 3D رباتیک معوق. برآورد مشروط بستهٔ نزدیک **۶ تا ۱۰ راند دیگر**، نه کل پروژه. متن‌های پس از این بند سابقه‌اند.

**R282.441 — وضعیت تازه، ۲۰۲۶-۱۱-۰۲:** گزارش واقعی Windows کاربر **5032/42** است، نه پاس. reader محدود Linux روی Core مبنا **396/42/189 skip** و پس از اصلاح **441/0/189 skip**؛ این اجرای Windows نیست. JSON، fixture دستکاری R184 و goldenهای SPI با کنترل نامطمئن مستقل اصلاح شدند؛ SPI طولانی/guide مصنوعی **51/0**، chart owner ساختگی **10/0**، Measurement **25/0 + hub واقعی با feed مصنوعی 18/0**، Signal duration **16/0** با ۱۰٬۰۰۰ ورودی دقیق، و mutation **26/26**. battery ترتیبی **22/22 مرحله**؛ static نخست روی snapshot برابر **531/536، خروج ۱**؛ پنج guard اصلاح و هدفمند پاس شدند و بازاجرای جامع هنوز باز است. Windows/WPF، برد، offload و zero-loss تأیید نشده‌اند. سه گزارش جداگانه و دامنهٔ باز در [`REPORTS_REVIEW`](REPORTS_REVIEW_2026-11-01.md)، جزئیات [`R441`](REPORTED_SELFTEST_R441_2026-11-02.md)، بازسازی و کارت اختیاری به‌ترتیب [`playbook`](AGENT_BUILD_AND_TEST_PLAYBOOK_2026-10-30.md) و [`MANUAL_TESTS`](MANUAL_TESTS.md). پورت H تنها گروه متصل؛ Port D و خطوط بی‌اتصال خاموش، پشتیبانی نرم‌افزاری ۱۶ خط محفوظ. SPI پرسرعت فعال است، تنها چارت 3D رباتیک معوق. متن‌های بعدی تاریخی‌اند.

**R282.435–440 — وضعیت جاری، ۲۰۲۶-۱۱-۰۱:** شش مسیر منطقی پیوسته: SPI فعال شامل mode/word/gap/عدم‌قطعیت و preview اتمیک **42/0**؛ مقایسهٔ محدود C پیشنهادی با C# **11/11 assertion که چند ناسازگاری مهم را عمداً آشکار می‌کند**، نه parity کامل؛ Nth/Both و Glitch با migration **15/0 + 9/0**؛ Measurement statistics/reference **8/0 + 13/0**؛ مدل reader Framework برای JSON **7/0** و oracle FFT/STFT **72 پیکربندی**؛ native FFT فقط snapshot اختیاری با SciChart محفوظ، pure **647/0** و fake-WPF **1121/0**. جهش‌های جدید **17/17**، options **11/11** و native FFT **6/6**؛ ۳۵ مرحلهٔ هدفمند exit صفر. اینها مصنوعی‌اند؛ WPF/Windows، برد، offload، zero-loss و انطباق استاندارد تأیید نشده‌اند. شکست Windows قدیمی **5055/1** فقط علت محتمل مدل‌شده دارد و باز است. جزئیات [`R440`](SPI_TRIGGER_MEASUREMENT_FFT_R440_2026-11-01.md)، کارت اختیاری [`MANUAL_TESTS.md`](MANUAL_TESTS.md) و نقشهٔ جداگانهٔ سه گزارش [`REPORTS_REVIEW`](REPORTS_REVIEW_2026-11-01.md). فقط چارت 3D رباتیک معوق است؛ SPI پرسرعت و 3D غیررباتیک فعال‌اند. LA فعلی فقط Port H؛ Port D و خطوط بی‌اتصال خاموش و پشتیبانی ۱۶ خط محفوظ. برآورد مشروط بستهٔ نزدیک **۶ تا ۱۰ راند دیگر**، نه کل پروژه. suite جامع اولیه **531/535** و خروج ۱ بود؛ چهار guard اصلاح و متمرکز پاس شدند، اما بازاجرای جامع نهایی هنگام ثبت بسته هنوز در جریان بود، نه پاس‌شده. جزئیات و fingerprint در R440 است. متن‌های زیر تاریخی‌اند.

**R282.434 — وضعیت پیشین، ۲۰۲۶-۱۱-۰۱:** خطای دوکانالهٔ Setup/Hold و تبدیل مستقل frontend، حفظ تنظیم زندهٔ معتبر و snapshot کانال/خانوادهٔ تریگر اصلاح شد؛ Core **29/0**، segmented **13/0**، worker/tail **8/0**، history **4/0**، تنظیمات **9/0** و جهش‌های انتخابی گذشتند. recorder bulk **18/0**، loop plateau **24/0**، Modbus/LIN/1-Wire **19/0**، Measurement **6/0 + 8/0** و oracle مستقل FFT/STFT **72 پیکربندی**؛ پیش‌نمایش دیجیتال MSO بومی موازی است و SciChart محفوظ. suite جامع static روی snapshot ایزوله **535/535**، خروج صفر؛ آزمون‌های رفتاری مصنوعی‌اند؛ Windows/WPF، برد، zero-loss و IEEE تأیید نشده‌اند. آخرین جزئیات و بازسازی [`ACQUISITION_DIGITAL_2D_R434_2026-11-01.md`](ACQUISITION_DIGITAL_2D_R434_2026-11-01.md)، فقط یک کارت اختیاری [`MANUAL_TESTS.md`](MANUAL_TESTS.md). Port H تنها گروه متصل؛ Port D و خطوط بدون اتصال خاموش، ۱۶ lane نرم‌افزاری محفوظ؛ SPI پرسرعت و توسعهٔ 3D/رباتیک معوق. برآورد مشروط بستهٔ نزدیک **۶ تا ۱۰ راند دیگر**، نه کل پروژه. متن‌های زیر سابقه‌اند.

**R282.433 — وضعیت پیشین، ۲۰۲۶-۱۱-۰۱:** START با صف bounded و replay پس از ACK، Scope tap پیش از START و rollback صریح: transport/Scope مصنوعی **43/0**؛ firmware XFER و tail/loss با oracle مستقل **270 حالت** و host **288/288** عادی و sanitizer؛ MSO correlation و UI ساختگی **15/0**؛ چهار بردار UART/I²C با clock نامنظم **20/0** و mutation **3/3**؛ parser Signal Lab **10/10** و wiring **2/2**؛ preview اختیاری native از viewport آنالوگ aligned MSO، pure **633/0**، fake **1108/0**، guard **558/558** و mutation **7/7**. WPF refs ثالث فقط metadata است؛ Windows/WPF، برد، firmware flash، pin، benchmark و پیوستگی فیزیکی اجرا/اثبات نشده‌اند. SciChart محفوظ است؛ preview دادهٔ خام ADC نیست. Port H تنها گروه متصل؛ Port D و خطوط بدون اتصال خاموش، ۱۶ lane نرم‌افزاری حفظ شود. SPI پرسرعت، 3D و رباتیک خارج از توسعهٔ جاری‌اند. برآورد مشروط بستهٔ نزدیک **۷ تا ۱۱ راند دیگر**، نه اتمام کل پروژه. جزئیات و دروازه‌ها [`ACQUISITION_DIGITAL_2D_R433_2026-11-01.md`](ACQUISITION_DIGITAL_2D_R433_2026-11-01.md)، کارت اختیاری [`MANUAL_TESTS.md`](MANUAL_TESTS.md). suite ترتیبی snapshot با ۳۹ گام هدفمند و static **535/535** و خروج صفر پاس شد؛ پس از آن فقط اسناد و کنترل منفی جدول تغییر کردند و کنترل جدول دوباره **2/2** گذشت. جزئیات و محدودیت‌ها در سند مجموعه ثبت‌اند.

# TEST_QUEUE — صف تست‌های نیازمند کاربر

> **R282.432 — وضعیت پیشین، ۲۰۲۶-۱۱-۰۱:** سه ZIP و گزارش‌های Scope، MSO/Measurement/Signal Lab و LA/DO/HW جداگانه تطبیق شدند؛ نقشهٔ تک‌تک یافته‌ها در [`REPORTS_REVIEW_2026-11-01.md`](REPORTS_REVIEW_2026-11-01.md). PRBS، reset IQ، صفر Box–Muller، Undo/Redo Arb با نرخ/source، burst برابر، شمارش hold، فرمت readout، finite expression و حفاظت echo/sync encoder اصلاح شدند. preview خام Arb و recipe زمانی Signal Lab فقط موازی و snapshot هستند؛ SciChart، acquisition و measurement جایگزین نشده‌اند. START همچنان نقص باز است: دادهٔ پیش از پاسخ/در بستهٔ مختلط از دست می‌رود و gap صفر گزارش می‌شود؛ gate واقعی دو شکست دارد و patch گزارش اعمال نشده. C# سیگنال **56/0**، GF(2) **46/46**، editor fake **7/0**، transport **17/0**، encoder fake **8/0**، native pure **620/0**، native fake **1101/0**، guard **558/558**، جهش Arb **5/5**؛ چهار هدف غیر-WPF و متدهای WPF با metadata ثالث فقط type-check شدند. آزمون جامع snapshot اولیه **529/535** بود؛ شش شکست هدفمند اصلاح/بازآزمایی شدند و census **4/4** شد، اما نتیجهٔ بازآزمون جامع snapshot نهایی هنوز معلوم نیست. Windows/WPF واقعی، برد، pin/skew و benchmark اجرا نشده؛ Signal Lab محدود Linux **541/2 و 185 skipped** و شکست تاریخی Windows **5055/1** پاس تلقی نمی‌شوند. کارت واحد اختیاری [`MANUAL_TESTS.md`](MANUAL_TESTS.md)، بازسازی [`AGENT_BUILD_AND_TEST_PLAYBOOK_2026-10-30.md`](AGENT_BUILD_AND_TEST_PLAYBOOK_2026-10-30.md)؛ تست‌های معوق تحمیل نشوند. Port H تنها گروه متصل، Port D و خطوط بدون اتصال خاموش و ۱۶ lane نرم‌افزاری محفوظ. SPI پرسرعت خارج از کار جاری است؛ توسعهٔ 3D و رباتیک در فاز و تیم جدا متوقف است. برآورد فقط بستهٔ نزدیک باقی‌مانده **۸ تا ۱۲ راند مشروط**، نه اتمام پروژه یا تأیید سخت‌افزار. پایین این بند سابقهٔ تاریخی است.


> **وضعیت پیشین — هفت راند `R282.419` تا `R282.425`، ۲۰۲۶-۱۱-۰۱:** preview موازی Filter Designer جست‌وجو و نشانگر نمونهٔ اصلی و تنظیم ظاهر دارد؛ هیچ نقطهٔ Y برای NaN/∞ یا مقدار خارج نما ساخته نمی‌شود. متن و پیمایش از انتخاب خود نمودار می‌خوانند؛ تغییر ظاهر داده/انتخاب/CSV را تغییر نمی‌دهد و refresh موفق انتخاب را پاک می‌کند. نمای مستقل ربات زیر heightfield چهار زاویهٔ مصنوعی را فقط پس از Apply معتبر و اتمی می‌پذیرد؛ ±۱۸۰ محدودیت عددی دمو است، نه حد فیزیکی. SciChart، acquisition و measurement جایگزین نشده‌اند؛ ربات telemetry، فرمان، collision یا safety واقعی ندارد. جزئیات [`CHART_LAB_PROGRESS_2026-11-01.md`](CHART_LAB_PROGRESS_2026-11-01.md)، کارت اختیاری [`MANUAL_TESTS.md`](MANUAL_TESTS.md). pure **610/0**، fake-WPF **1059/0** شامل **15/15** assertion کارت، guard **531/531**، جهش `.425` **5/5** و regression انتخاب/marker/ظاهر **23/23**؛ metadata WPF ثالث فقط type-check است. شمارشگر `R282w` پس از اصلاح **7/7** و یکتایی **1079/1079** anchor فقط preflight است، نه اجرای همهٔ جهش‌ها. اجرای جامع روی `74dac6f` با **532/533** شکست خورد: accessor انتخاب فقط در fake مصرف می‌شد؛ `.425` مصرف واقعی برقرار کرد و اجرای جامع روی snapshot `b16b623` با **533/533 و خروج صفر**، بدون تغییر fingerprint، پاس شد؛ بعد از آن فقط اسناد نتیجه به‌روز شده‌اند. Windows/WPF/DPI، برد، benchmark و self-test فعلی اجرا نشده‌اند؛ شکست تاریخی STFT با **5055/1** باز است و تست‌های معوق تحمیل نمی‌شوند. LA فعلی فقط Port H؛ Port D و خطوط بی‌اتصال خاموش و نرم‌افزار ۱۶ خط محفوظ است. باقی‌مانده: Windows/DPI و عملکرد پایلوت 2D، adapterهای Scope/Signal Lab/Editor/Digital و قرارداد پروتکل، و تکمیل ظاهر و آزمون ربات آفلاین. برآورد مشروطِ فقط باقیمانده: پایلوت فیلتر **۲ تا ۴ راند دیگر** و دموی ربات آفلاین **۱ تا ۳ راند دیگر**؛ مسیرها هم‌پوشانی دارند و جمع نمی‌شوند. اتصال یا حرکت واقعی به تصمیم و اجازهٔ جدا نیاز دارد. متن‌های پایین سابقهٔ زمان خود هستند.

> **وضعیت پیشین — هفت راند `R282.412` تا `R282.418`، ۲۰۲۶-۱۱-۰۱:** پاسخ فیلتر بومی اکنون fit از مقادیر متناهی و حفظ مشروط viewport دارد؛ `Native preview…` در Filter Designer پنجرهٔ موازی snapshot آخرین محاسبهٔ موفق را باز می‌کند و `Refresh snapshot` فقط دستی است. شکست آزموده‌شدهٔ sweep قبل از انتشار، CSV قبلی را نگه می‌دارد؛ SciChart و acquisition جایگزین نشده‌اند. زیر heightfield، ربات چهارمفصلی مصنوعیِ مستقل اکنون شبکهٔ مرجع و برچسب‌های اختیاری دارد؛ هیچ telemetry، فرمان، collision یا safety واقعی نیست. ریز هر راند [`CHART_LAB_PROGRESS_2026-11-01.md`](CHART_LAB_PROGRESS_2026-11-01.md)، کارت کوتاه اختیاری [`MANUAL_TESTS.md`](MANUAL_TESTS.md). pure **601/0**، fake-WPF نهایی **1000/0** شامل **13/13** assertion کارت، guard **506/506**، جهش هفت راند **44/44** و regression ربات **14/14**؛ integration، چهار type-check غیر-WPF و WPF metadata ثالث PASS. کل static روی snapshot کد `fc3112d` پیش از ثبت کارت و اسناد **533/533** با خروج صفر بود؛ **1031/1031 anchor** فقط preflight است. هیچ‌کدام build/اجرای Windows/WPF/DPI، برد، measurement یا benchmark نیست. کارت‌های قبلی گزارش نشده‌اند و تحمیل نمی‌شوند. برد LA فعلی فقط Port H، خطوط بی‌اتصال خاموش و پشتیبانی نرم‌افزاری ۱۶ خط محفوظ است. باقی‌مانده: Windows/DPI و مقایسهٔ واقعی و benchmark پایلوت فیلتر، adapterهای 2D سایر ابزارها، ورود pose/ظاهر ربات آفلاین؛ اتصال واقعی فقط با تصمیم و مجوز مستقل. برآورد مشروطِ باقیمانده: پایلوت محدود فیلتر **۲ تا ۴ راند دیگر** و دموی آفلاین ربات **۲ تا ۵ راند دیگر**؛ این مسیرها هم‌پوشانی دارند و جمع نمی‌شوند. متن‌های پایین سابقهٔ زمان خود هستند.

> **وضعیت پیشین — شش راند `R282.406` تا `R282.411`، ۲۰۲۶-۱۱-۰۱:** Lab مصنوعی اکنون پاسخ فیلتر با تفکیک `−∞/+∞/unknown`، صفحه‌بندی binهای اصلی FFT تا ۱۳۱۰۷۳ bin و مقایسهٔ صریح مالکیت STFT Lab با `CellDb` محصول دارد. نمای دوم بازوی چهارمفصلی زیر heightfield کاملاً آفلاین است؛ دوربین مستقل، گام‌های مصنوعی، gesture و حداکثر ۱۶ نقطهٔ pose بدون ادعای مسیر/زمان دارد. هیچ SciChart، acquisition یا measurement جایگزین نشده و هیچ اتصال، telemetry، فرمان، collision یا safety ربات اضافه نشده است. ریز هر راند و محدودیت‌ها در [`CHART_LAB_PROGRESS_2026-11-01.md`](CHART_LAB_PROGRESS_2026-11-01.md). روی snapshot کد `9cdb98a` با اصلاح ابزار و اجرای کارت fake: pure **596/0**، fake-WPF **936/0**، integration و type-check متادیتای WPF ثالث PASS، guard **473/473**، جهش شش راند **35/35** و هفت regression بازیابی‌شده **7/7**؛ در کل **987/987 anchor** فقط preflight شد، نه اجرای همهٔ جهش‌ها. اجرای جامع static نخست پس از کشف خطای corpus متوقف شد و هنوز به‌صورت کامل پس از اصلاح گزارش نشده است. اینها اجرای Windows/WPF/DPI، برد، measurement یا benchmark نیستند. کارت اختیاری این مجموعه [`MANUAL_TESTS.md`](MANUAL_TESTS.md) است؛ نتیجهٔ کارت قبلی و Windows فعلی گزارش نشده، تست معوق تحمیل نشود. برد فعلی Port H دارد، Port D و خطوط بی‌اتصال خاموش و پشتیبانی ۱۶ خط محفوظ است. باقی‌مانده: پایلوت موازی Filter Designer با حفظ SciChart، CSV بر دادهٔ اصلی و sticky viewport، Windows/DPI و benchmark؛ ورود pose و ظاهر 3D آفلاین. اتصال واقعی فقط با تصمیم و مجوز جداگانه. متن‌های پایین، سابقهٔ زمان خودشان‌اند.

> **وضعیت پیشین — پنج راند `R282.401` تا `R282.405`، ۲۰۲۶-۱۱-۰۱ UTC:** در Lab مصنوعی frameهای کلمهٔ UART و بایت I²C از metadata decoder، پیوند bit/marker بر مبنای group صریح، fit سلول STFT و مرکزکردن bin طیف، و پیمایش رأس مجاور 3D مستقل افزوده شدند. شرط I²C فریم بایت نیست؛ پایان span بایت پایان کامل ACK یا transaction نیست؛ group صفر نامشخص و عضویت/پیوستگی حدسی ممنوع است. در 3D رأس UNKNOWN انتخاب نمی‌شود و از gap پرش نمی‌شود. روی snapshot کد `d5574ae` پیش از اسناد: pure **554/0**، fake-WPF **876/0**، guard **462/462**، جهش پنج راند **60/60** و regression انتخابی **209/209**؛ integration، type-check metadata WPF ثالث، mirror عضو **30/30**، `R162a` **54/54**، `R282w` **7/7** و static جامع **533/533**. اینها build/اجرای Windows/WPF/DPI واقعی، برد، کالیبراسیون، measurement، benchmark یا برابری SciChart نیستند. کارت واحد [`MANUAL_TESTS.md`](MANUAL_TESTS.md)، قرارداد [`CHART_LAB_SPECTRUM_PROTOCOL_3D_2026-10-31.md`](CHART_LAB_SPECTRUM_PROTOCOL_3D_2026-10-31.md) و بازسازی [`AGENT_BUILD_AND_TEST_PLAYBOOK_2026-10-30.md`](AGENT_BUILD_AND_TEST_PLAYBOOK_2026-10-30.md). نتیجهٔ Windows کارت قبلی `.400` و کارت فعلی گزارش نشده؛ «ادامه» پذیرش آنها نیست. ورودی واقعی و ownership/provenance و کیفیت gap، گزینه‌های بیشتر 2D/FFT/STFT، Editor/Scope/measurement/MSO، Windows/DPI و benchmark بازند؛ SciChart و acquisition محفوظ‌اند. برد فعلی فقط Port H دارد، Port D و خطوط بی‌اتصال خاموش و پشتیبانی نرم‌افزاری ۱۶ خط محفوظ است. تست‌های معوق خودکار تکرار نشوند.

> **اصلاح پیش از انتشار در همین مجموعه (`8b31f2d`):** در `Bin center` اگر مرز پیمایش اجازهٔ مرکزشدن کامل ندهد، پیام دیگر مرکزشدن قطعی را ادعا نمی‌کند؛ وضعیت داده، مقیاس و محور Y تغییر نکرده‌اند. آزمون پس از اصلاح: pure **555/0**، fake-WPF **877/0**، guard **463/463**، جهش اصلاح **1/1** و regression انتخابی **48/48**، هفت guard مرتبط **7/7**، قرارداد و metadata WPF ثالث PASS؛ ترتیب کارت **15/15** در fake-WPF. بررسی جامع **533/533** بالا بر snapshot قبلی `d5574ae` بود، نه بر این اصلاح؛ اجرای واقعی Windows/WPF و برد همچنان انجام نشده است.

> **وضعیت پیشین — پنج راند `R282.396` تا `R282.400`، ۲۰۲۶-۱۱-۰۱ UTC:** در Lab مصنوعی، highlight و انتخاب کلیکی frame صریح، بازرسی binهای طیف، حرکت به سلول STFT مجاور و قاب با لبه‌های واقعی، و انتخاب نقطهٔ متناهی در 3D مستقل اضافه شدند. frame در gap/seam یا overlap مبهم انتخاب قطعی نمی‌شود؛ bin نامعلوم، صفر یا پیک اندازه‌گیری‌شده نیست؛ سلول نامعلوم حذف نمی‌شود و انتخاب 3D فقط فاصلهٔ صفحه‌ای است نه عمق. روی snapshot کد `6cc148f` پیش از اسناد: pure **526/0**، fake-WPF **834/0**، guard **436/436**، جهش پنج راند **52/52** و regression انتخابی **119/119**؛ integration، type-check metadata WPF ثالث، mirror عضو **30/30**، `R162a` **54/54**، `R282w` **7/7** و static جامع **533/533**. اینها build/اجرای Windows/WPF/DPI واقعی، برد، کالیبراسیون، measurement، benchmark یا برابری SciChart نیستند. کارت واحد [`MANUAL_TESTS.md`](MANUAL_TESTS.md)، قرارداد [`CHART_LAB_SPECTRUM_PROTOCOL_3D_2026-10-31.md`](CHART_LAB_SPECTRUM_PROTOCOL_3D_2026-10-31.md) و بازسازی [`AGENT_BUILD_AND_TEST_PLAYBOOK_2026-10-30.md`](AGENT_BUILD_AND_TEST_PLAYBOOK_2026-10-30.md). نتیجهٔ Windows کارت قبلی `.395` و کارت فعلی گزارش نشده؛ «ادامه» پذیرش آنها نیست. ورودی واقعی و ownership/provenance و کیفیت gap، گزینه‌های بیشتر 2D/FFT/STFT، Editor/Scope/measurement/MSO، Windows/DPI و benchmark بازند؛ SciChart و acquisition محفوظ‌اند. برد فعلی فقط Port H دارد، Port D و خطوط بی‌اتصال خاموش و پشتیبانی نرم‌افزاری ۱۶ خط محفوظ است. تست‌های معوق خودکار تکرار نشوند.

> **وضعیت پیشین — پنج راند `R282.391` تا `R282.395`، ۲۰۲۶-۱۱-۰۱ UTC:** در Lab مصنوعی `Bit fit`، پیمایش فریم صریح known، highlight marker انتخاب‌شده، هم‌پوشانی STFT مصنوعی و نقطه‌های متناهی شبکهٔ 3D مستقل اضافه شدند. مرز bit/group/marker فقط از metadata ارائه‌شده است؛ پرش میان نواحی شناخته‌شده اثبات پیوستگی نیست. در hop=64، ۳۲ نمونهٔ انتهایی خارج پنجرهٔ کامل‌اند؛ شمار نقطه‌های 3D پیش از clipping است و gap پل نمی‌شود. روی snapshot کد `9ae8c6d` پیش از ثبت اسناد: pure **503/0**، fake-WPF **782/0**، guard **409/409**، جهش پنج راند **44/44** و regression انتخابی **142/142**؛ integration، type-check metadata WPF ثالث، mirror عضو **30/30**، `R162a` **54/54**، `R282w` **7/7** و static جامع **533/533**. اینها build/اجرای Windows/WPF/DPI واقعی، برد، کالیبراسیون، measurement، benchmark یا برابری SciChart نیستند. کارت واحد [`MANUAL_TESTS.md`](MANUAL_TESTS.md)، قرارداد [`CHART_LAB_SPECTRUM_PROTOCOL_3D_2026-10-31.md`](CHART_LAB_SPECTRUM_PROTOCOL_3D_2026-10-31.md) و بازسازی [`AGENT_BUILD_AND_TEST_PLAYBOOK_2026-10-30.md`](AGENT_BUILD_AND_TEST_PLAYBOOK_2026-10-30.md). نتیجهٔ کارت `.390` و کارت فعلی گزارش نشده است؛ «ادامه» پذیرش آنها نیست. ورودی واقعی و ownership/provenance و کیفیت gap، گزینه‌های بیشتر 2D/FFT/STFT، Editor/Scope/measurement/MSO، Windows/DPI و benchmark بازند؛ SciChart و acquisition محفوظ‌اند. برد فعلی فقط Port H دارد، Port D و خطوط بی‌اتصال خاموش و پشتیبانی نرم‌افزاری ۱۶ خط محفوظ است. تست‌های معوق خودکار تکرار نشوند.

> **وضعیت پیشین — پنج راند `R282.386` تا `R282.390`، ۲۰۲۶-۱۱-۰۱ UTC:** در Lab مصنوعی، انتخاب و پیمایش bit صریحِ known با فیلتر lane/source و gap/seam، برجسته‌سازی با clipping صادقانه، FFT دو‌تن با Kaiser قابل‌تنظیم و فیلتر جهت خطوط 3D مستقل افزوده شد. مرز بیت حدسی نیست، پرش از gap اثبات پیوستگی نیست و شمار خطوط 3D قبل از clipping است. snapshot نهایی `0cd441f` پیش از ثبت اسناد: pure **481/0**، fake-WPF **745/0**، guard **384/384**، جهش پنج راند **59/59** و آزمون شناسه **1/1**؛ regressionهای انتخابی **85/85**، integration، metadata WPF ثالث، mirror عضو **30/30**، `R162a` **54/54**، `R282w` **7/7** و static جامع **533/533**. اینها Windows/WPF/DPI واقعی، برد، کالیبراسیون، measurement، benchmark یا برابری SciChart نیستند. کارت واحد [`MANUAL_TESTS.md`](MANUAL_TESTS.md)، قرارداد [`CHART_LAB_SPECTRUM_PROTOCOL_3D_2026-10-31.md`](CHART_LAB_SPECTRUM_PROTOCOL_3D_2026-10-31.md) و بازسازی [`AGENT_BUILD_AND_TEST_PLAYBOOK_2026-10-30.md`](AGENT_BUILD_AND_TEST_PLAYBOOK_2026-10-30.md). ورودی واقعی و ownership/provenance و کیفیت gap، گزینه‌های بیشتر 2D/FFT/STFT، Editor/Scope/measurement/MSO، Windows/DPI و benchmark بازند؛ SciChart و acquisition محفوظ‌اند. برد فعلی فقط Port H دارد، Port D و خطوط بی‌اتصال خاموش و پشتیبانی نرم‌افزاری ۱۶ خط محفوظ است. تست‌های معوق خودکار تکرار نشوند.

> **وضعیت پیشین — هفت راند `R282.379` تا `R282.385`، ۲۰۲۶-۱۱-۰۱ به وقت تهران:** Lab مستقل با ورودی مصنوعی اکنون preview دوخطی I²C و مقایسهٔ decoder با seam، marker snap و پیمایش marker، پنجره‌های STFT و نماهای دوربین 3D دارد. lane فرمان/cycle و marker ردیف بدون lane «قرارداد نمایشی» است، نه metadata صریح یا پین فیزیکی؛ ACK مشاهدهٔ peripheral نیست. pure **455/0**، fake-WPF **692/0**، guard **350/350**، جهش هفت راند **80/80** و static جامع **533/533** بر snapshot کد `e57ad20` پیش از ثبت اسناد؛ integration و WPF metadata ثالث PASS. کارت واحد [`MANUAL_TESTS.md`](MANUAL_TESTS.md)، شرح [`CHART_LAB_SPECTRUM_PROTOCOL_3D_2026-10-31.md`](CHART_LAB_SPECTRUM_PROTOCOL_3D_2026-10-31.md) و بازسازی [`AGENT_BUILD_AND_TEST_PLAYBOOK_2026-10-30.md`](AGENT_BUILD_AND_TEST_PLAYBOOK_2026-10-30.md). Windows/WPF/DPI، ورودی واقعی با ownership/provenance، کیفیت و پیوستگی، گزینه‌های 2D/protocol و FFT/STFT، Editor/Scope/measurement/MSO و benchmark باقی‌اند؛ 3D جهت نمایشی است، نه ربات یا calibration. SciChart و acquisition محفوظ‌اند. نتیجهٔ کارت قبلی `.378` یا پذیرش برد گزارش نشده؛ تست‌های معوق را تحمیل نکنید.

> **وضعیت پیشین — هفت راند protocol، cursor، 3D و FFT در Lab، `R282.372` تا `R282.378`، ۲۰۲۶-۱۱-۰۱:** مرزهای عمودی راهنما نیز خط‌چین‌اند؛ `Bit grid` و `Bit badges` زیر فیلتر اصلی بیت مستقل‌اند. پیمایش cycle فقط بر span صریح encoder و lane/منبع نمایان و پوشش gap/seam تکیه دارد؛ A/B می‌تواند به endpoint صریح و مجاز بیت نزدیک شود و فاصلهٔ معکوس را فقط به‌عنوان مختصات، نه فرکانس اندازه‌گیری‌شده، نشان دهد. راهنمای جهت X/Y/Z مستقل 3D با دوربین می‌چرخد و FFT مصنوعی پنجره‌های Hamming، Blackman و FlatTop را کنار Hann/Rect با analyzer محصول مقایسه می‌کند. داده‌ها مصنوعی‌اند، نه خروجی/دادهٔ برد. pure **408/0**، fake-WPF **639/0**، guard **290/290**، integration و type-check metadata ثالث PASS؛ جهش هفت راند **67/67** و regressionهای انتخابی **60/60** در پنج اجرای فیلترشده؛ **655** anchor فقط preflight شدند، نه اجرای تمام جهش‌ها. mirror عضو **30/30**، `R162a` **54/54** و `R282w` **7/7**؛ static جامع **533/533** با خروج صفر روی snapshot ثابت پیش از ثبت نتیجه. کارت کوتاه [`MANUAL_TESTS.md`](MANUAL_TESTS.md)، قرارداد و شواهد [`CHART_LAB_SPECTRUM_PROTOCOL_3D_2026-10-31.md`](CHART_LAB_SPECTRUM_PROTOCOL_3D_2026-10-31.md)، ماتریس [`CHART_LAB_FEATURE_MATRIX_2026-10-31.md`](CHART_LAB_FEATURE_MATRIX_2026-10-31.md). Windows/WPF/DPI واقعی، داده و ownership/provenance و پیوستگی، گزینه‌های بیشتر protocol/FFT/STFT، Editor/Scope/measurement/MSO و benchmark بازند؛ 3D فعلی فقط جهت نمایشی است، نه رباتیک. SciChart و acquisition محفوظ‌اند و تست‌های معوق گذشته را خودکار تکرار نکنید.

> **وضعیت پیشین — هفت راند UART، STFT و 3D در Lab، `R282.365` تا `R282.371`، ۲۰۲۶-۱۰-۳۱:** متن frame/bit میان نوار قابل‌مشاهده و لبه‌ها خط‌چین‌اند؛ 3D طیف ارتفاع رنگی و راهنمای مقیاس نمایشی دارد. صفحه‌بندی دقیق STFT مصنوعی حداکثر ۱۲۸ frame × ۱۲۹ bin را بدون pooling از batch سقف‌دار کپی می‌کند؛ fixtureهای ۲۵۶، ۱۰۲۴ و ۴۰۹۶ و پیمایش زمان/فرکانس، شش پالت Lab و بازهٔ dB دستی، و فیلتر مستقل band/bit/marker فراهم‌اند؛ راند پایانی اعتبارسنجی عدد و مقیاس 3D را با آزمون مقاوم‌تر کرد. مرز bit تنها از metadata صریح و با رعایت gap/seam است. pure **390/0**، fake-WPF **588/0**، guard **255/255**، integration و WPF metadata ثالث PASS؛ ۶۵ جهش هفت راند و ۶ regression قدیمی در ۱۳ اجرای جداگانه **71/71**، و **588/588** anchor فقط preflight شدند، نه mutation کامل. mirror عضو **30/30** و `R162a` **54/54**؛ static جامع روی snapshot قبل از ثبت اسناد **533/533** با exit صفر. کارت کوتاه همین مجموعه [`MANUAL_TESTS.md`](MANUAL_TESTS.md)، قرارداد و محدودیت‌ها [`CHART_LAB_SPECTRUM_PROTOCOL_3D_2026-10-31.md`](CHART_LAB_SPECTRUM_PROTOCOL_3D_2026-10-31.md)، ماتریس [`CHART_LAB_FEATURE_MATRIX_2026-10-31.md`](CHART_LAB_FEATURE_MATRIX_2026-10-31.md). هیچ نتیجه‌ای build/اجرای واقعی Windows/WPF، capture، کالیبراسیون، measurement، benchmark یا برابری SciChart نیست. SciChart و acquisition محفوظ‌اند؛ Windows/DPI، ورودی واقعی با ownership/provenance و پیوستگی، گزینه‌های بیشتر FFT/STFT و protocol، Editor/Scope/measurement/MSO و سنجش کارایی باقی‌اند؛ آزمون‌های معوق گذشته را خودکار تکرار نکنید.

> **وضعیت پیشین — پنج راند FFT/STFT، encoder/decoder و 3D در Lab، `R282.360` تا `R282.364`، ۲۰۲۶-۱۰-۳۱:** سورس `SpectrumAnalyzer` و `StftAnalyzer` محصول روی ورودی مصنوعی Hann/Rect و chirp به کار می‌رود؛ preview کامپایلر واقعی UART و decoder واقعی فقط روی شبیه‌سازی داخلی با bitهای دارای metadata صریح، خطای عمدی parity و seam مقایسه می‌شوند؛ 3D مستقلِ سقف‌دار همان STFT مصنوعی را نیز نشان می‌دهد. هیچ bit یا گروه گم‌شده از تقسیم span حدس زده نمی‌شود. pure **376/0**، fake-WPF **539/0**، guard **235/235**، integration و type-check metadata ثالث PASS؛ جهش‌های هدفمند پنج راند **67/67** در اجراهای جداگانه و regression انتخابی **75/75** در پنج اجرا؛ ۵۲۳ anchor یکتا صرفاً preflight هستند و اجرای کامل جهش فعلی ادعا نمی‌شود. static جامع روی snapshot پیش از ثبت اسناد **533/533**؛ `R162a` دارای **54/54** fixture و mirror عضو **28/28**. این‌ها build/اجرای Windows/WPF، دادهٔ برد، calibration، measurement، benchmark یا برابری SciChart نیستند. SciChart و acquisition محفوظ‌اند. کارت کوتاه فقط این مجموعه [`MANUAL_TESTS.md`](MANUAL_TESTS.md)، جزئیات و قیود [`CHART_LAB_SPECTRUM_PROTOCOL_3D_2026-10-31.md`](CHART_LAB_SPECTRUM_PROTOCOL_3D_2026-10-31.md)، ماتریس [`CHART_LAB_FEATURE_MATRIX_2026-10-31.md`](CHART_LAB_FEATURE_MATRIX_2026-10-31.md). اتصال دادهٔ واقعی با مالکیت/provenance و کیفیت gap، گزینه‌های FFT/STFT و protocolهای بیشتر، Editor/Scope/measurement/MSO، Windows/DPI و benchmark باقی‌اند. برای ادامهٔ مسیر آزمایشی، حدود **۶ تا ۱۲ راند دیگر** برآورد مشروط است، نه تضمین هم‌ارزی یا تعداد کل پروژه.

> **وضعیت پیشین — هفت راند چارت مصنوعی و اصلاح قالب، `R282.352` تا `R282.359`، ۲۰۲۶-۱۰-۳۱:** بر پایهٔ سورس FFT/STFT و پروتکل محصول، Lab مستقل اکنون محور و bars طیف مصنوعی، راهنمای frame/bit/marker با زمان صریح و پوشش محافظه‌کارانهٔ gap، heatmap با سلول‌های نامعلوم و برش ستون انتخابی، و 3D wireframe مستقل با pan/zoom/rotate و اسکرول دارد. هفت راند `.352`–`.358` ویژگی‌اند و `.359` اصلاح هشت BOM و محافظ جلوگیری از تکرار است. pure **311/0**، fake-WPF **500/0**، guard **206/206**، integration و type-check metadata ثالث PASS؛ جهش **456/456** در مجموع دو اجرای مجزا پوشش داده شد، نه یک اجرای پیوسته؛ static جامعِ پیش از اصلاح محافظ **531/532** شد؛ ۲۰۰ تشخیص `Math.Floor/Ceiling` کاذب بودند. در آن مقطع محافظِ اصلاح‌شده و ۲۵ fixture هدفمند پاس بودند و تکرار جامع معلق بود؛ نتیجهٔ جدید در بند جاری ثبت است. اینها build/اجرای واقعی Windows/WPF، محاسبهٔ FFT/STFT، decoder/encoder واقعی یا اثبات سرعت نیستند. SciChart، مجوز و acquisition محفوظ‌اند. کارت فقط همین مجموعه [`MANUAL_TESTS.md`](MANUAL_TESTS.md)، حدود و سورس‌ها [`CHART_LAB_SPECTRUM_PROTOCOL_3D_2026-10-31.md`](CHART_LAB_SPECTRUM_PROTOCOL_3D_2026-10-31.md). اتصال داده و ownership/provenance، محاسبات و گزینه‌های واقعی، Editor/Scope/measurement/MSO، Windows/DPI و benchmark باقی‌اند.

> **وضعیت پیشین — پنج راند Editor مصنوعی Chart Lab، `R282.347` تا `R282.351`، ۲۰۲۶-۱۰-۳۱:** کاربر پس از کارت persistence گفت «اکی، ادامه»؛ این تأیید جزئی Windows/WPF یا برد نیست. جدول و قلم مصنوعی، undo/redo تا ۱۶ stroke، transform نمایشی با inverse قلم و baseline اختیاری با count نمونه‌های خام تغییرکرده ساخته شده‌اند؛ gap/seam و viewport حفظ می‌شوند. منطق 251/0، oracle baseline 3500/0، fake-WPF 408/0، mutation هدفمند راند 351 برابر 22/22، guard 170/170، mutation کامل 351/351، integration و WPF metadata ثالث PASS؛ static جامع پس از اصلاح census با exit صفر 532/532 روی snapshot پیش از ثبت اسناد PASS؛ نخستین اجرا 531/532 بود چون دو getter مورد استفادهٔ fake-WPF خارج از محدودهٔ census بودند، و شاهد محدود آن‌ها 12/12 آزمون مثبت/منفی دارد. این‌ها build/اجرای واقعی Windows/WPF نیستند. جزئیات [`CHART_LAB_EDITOR_2026-10-31.md`](CHART_LAB_EDITOR_2026-10-31.md) و کارت همان مجموعه [`MANUAL_TESTS.md`](MANUAL_TESTS.md). Editor محصول و اتصال دادهٔ واقعی، decoder/measurement/MSO، Windows/DPI و benchmark باقی‌اند. SciChart و acquisition محفوظ‌اند.
>
> **وضعیت پیشین — پنج راند persistence مصنوعی Chart Lab، `R282.342` تا `R282.346`، ۲۰۲۶-۱۰-۳۱:** کاربر پس از کارت XY گفت «اکی ادامه» و «ادامه»ی بعدی را هنگام بازآزمایی همین مجموعه فرستاد؛ هیچ‌کدام تأیید جزئی Windows یا برد نیست. Lab موازی اکنون تاریخچهٔ حداکثر ۱۶ sweep، نقشهٔ ۶۴×۴۸ با decay زمان میزبان، RUN/HOLD و نیمه‌عمر ۱/۳ ثانیه یا NO FADE، clear، انتخاب سلول با gap نامعلوم و نقطه‌های اختیاری آخرین sweep دارد؛ نقطه‌ها در HOLD محو نمی‌شوند و gapها محافظه‌کارانه ماسک‌اند. منطق **212/0**، fake-WPF **314/0**، mutation کامل **248/248**، guard **146/146** و static جامع **532/532** روی snapshot پیش از ثبت نتیجه؛ metadata WPF ثالث فقط type-check است، نه build/اجرای Windows. جزئیات [`CHART_LAB_PERSISTENCE_2026-10-31.md`](CHART_LAB_PERSISTENCE_2026-10-31.md)، کارت همین مجموعه [`MANUAL_TESTS.md`](MANUAL_TESTS.md) و ماتریس [`CHART_LAB_FEATURE_MATRIX_2026-10-31.md`](CHART_LAB_FEATURE_MATRIX_2026-10-31.md). اتصال واقعی و provenance داده، editor/undo، decoder/measurement/MSO، Windows/DPI و benchmark باقی‌اند؛ SciChart، مجوز و acquisition محفوظ‌اند. متن‌های پایین تاریخچه‌اند.
>
> **وضعیت پیشین — پنج راند XY آزمایشی Chart Lab، `R282.337` تا `R282.341`، ۲۰۲۶-۱۰-۳۱:** کاربر پس از کارت `R282.336` گفت «اکی، ادامه کار چارت»؛ تأیید جزئی آن کارت، Windows، برد یا benchmark نیست. Lab موازی مصنوعی اکنون snapshot زوج‌های X/Y با gap و seam، انتخاب نزدیک‌ترین زوج اصلی، density ‏۴۸×۳۲، trail حداکثر پنج frame صریح و equal-DIP با letterbox دارد. انتخاب و density فقط frame آخرند؛ trail رنگ ثابت دارد، نه decay زمان‌مند. منطق **194/0**، fake-WPF **250/0**، mutation قابل‌کامپایل **195/195**، guard **110/110** و static جامع **532/532** روی snapshot پیش از ثبت اسناد؛ metadata ‏WPF ثالث فقط type-check است. جزئیات [`CHART_LAB_XY_2026-10-31.md`](CHART_LAB_XY_2026-10-31.md)، ماتریس [`CHART_LAB_FEATURE_MATRIX_2026-10-31.md`](CHART_LAB_FEATURE_MATRIX_2026-10-31.md) و کارت جاری [`MANUAL_TESTS.md`](MANUAL_TESTS.md). Windows/WPF این نسخه، XY ورودی واقعی و هم‌زمانی آن، persistence زمان‌مند، editor/undo، decoder/measurement/MSO و benchmark باقی‌اند؛ SciChart، مجوز و acquisition محفوظ‌اند. متن‌های پایین تاریخچه‌اند.
>
> **وضعیت پیشین — Chart Lab محور، نمایش و annotation، `R282.336`، ۲۰۲۶-۱۰-۳۱:** کاربر کارت `R282.335` را به‌طور کلی موفق گفت، نه لاگ جزئی یا تأیید برد/سرعت/measurement. در Lab مصنوعی و مستقل، واحدهای زمان بر پایهٔ span با fallback دقیق، محور Y راست/چپ و gutter قابل‌تنظیم، LINE/POINTS/LINE + POINTS، marker/region/guide مرجع، سه palette با فسفر صرفاً ظاهری، grid و border افزوده شدند. نمونه‌های منفرد در point mode و dense DETAIL دیده می‌شوند، نه در RANGE BINS؛ نقص موقعیت tick در بازهٔ هفت ULP نیز با آزمون قرمز/سبز اصلاح شد. آزمون منطق **162/0**، fake-WPF **189/0**، mutation **148/148**، guard **75/75** و static جامع **532/532** روی snapshot پیش از ثبت نتیجه؛ metadata ‏WPF ثالث صرفاً type-check است. جزئیات [`CHART_LAB_DISPLAY_2026-10-31.md`](CHART_LAB_DISPLAY_2026-10-31.md)، ماتریس [`CHART_LAB_FEATURE_MATRIX_2026-10-31.md`](CHART_LAB_FEATURE_MATRIX_2026-10-31.md) و کارت جاری [`MANUAL_TESTS.md`](MANUAL_TESTS.md). Windows/WPF این نسخه، XY و persistence واقعی، editor/undo، دادهٔ واقعی، decoder/measurement/MSO و benchmark باقی‌اند؛ SciChart و acquisition محفوظ‌اند. متن‌های پایین تاریخچه‌اند.
>
> **وضعیت پیشین — Chart Lab حرکت دوبعدی و cursor، `R282.335`، ۲۰۲۶-۱۰-۳۱:** کاربر کارت `R282.334` را به‌طور کلی موفق گفت، نه لاگ جزئی یا تأیید برد/سرعت/measurement. سورس Oscilloscope، Signal Lab، Editor، Digital Output و Digital Input بررسی و ماتریس پیاده‌شده/باقی‌مانده در [`CHART_LAB_FEATURE_MATRIX_2026-10-31.md`](CHART_LAB_FEATURE_MATRIX_2026-10-31.md) ثبت شد. Lab مصنوعی اکنون left-drag دوبعدی، right-drag zoom مستقل دو محور، double-click Fit، lane window و cursorهای A/B و C/D و snap اختیاری به edge واقعی نمونه دارد؛ حتی با یک lane یا پنهان‌بودن همهٔ laneها محور سطح دیجیتال ثابت می‌ماند؛ cursor فقط مختصات است، نه اندازه‌گیری. آزمون منطق **141/0** با oracleهای تصادفی، fake-WPF **140/0**، جهش اجرایی **115/115** و guard ساختاری **58/58** و static جامع **532/532** روی snapshot پیش از ثبت نتایج؛ جزئیات و حدود در گزارش است. کارت جاری [`MANUAL_TESTS.md`](MANUAL_TESTS.md). اجرای Windows/WPF این نسخه، editor draw/undo، دادهٔ واقعی، overview، decoder و measurement، XY/heatmap/MSO و benchmark باقی‌اند؛ SciChart و acquisition محفوظ‌اند. متن‌های پایین تاریخچه‌اند.
>
> **وضعیت پیشین — Chart Lab دادهٔ مصنوعی پُرحجم، `R282.334`، ۲۰۲۶-۱۰-۳۱:** کاربر کارت `R282.333` را به‌طور کلی موفق گفت، نه گزارش جزئی یا benchmark/برد، و توسعهٔ فنی و ظاهری هم‌زمان خواست. Lab موازی اکنون رکورد فقط آنالوگ تا ۲۶۲٬۱۴۴ نمونه، fixture ‏۶۵٬۵۳۶ نمونه، نمایش بازهٔ min/max با ماسک محافظه‌کارانهٔ gap، detail با نمونه‌های مجاور و محور دقیق‌تر دارد. ماسک ممکن است پیک نزدیک gap را موقتاً پنهان کند؛ نمونهٔ منفرد هم فعلاً در DETAIL به شکل نقطه رسم نمی‌شود. دادهٔ acquisition/measurement تغییر نکرده است. آزمون منطق **115/0**، clipping **10000/0**، oracle بازه **1200/0**، محور **3000/0**، fake-WPF **97/0**، جهش رفتاری **92/92** و guard ساختاری **42/42**؛ WPF metadata و چهار target غیر-WPF type-check شدند، نه build یا اجرای Windows. suite جامع static روی snapshot پیش از ثبت نتیجه **532/532** پاس شد. کارت جاری [`MANUAL_TESTS.md`](MANUAL_TESTS.md) و قرارداد [`CHART_LAB_DENSE_ANALOG_2026-10-31.md`](CHART_LAB_DENSE_ANALOG_2026-10-31.md)؛ SciChart محفوظ و Windows/WPF، دادهٔ دیجیتال پُرحجم، measurement، heatmap/XY/MSO واقعی و benchmark بازند. متن‌های زیر تاریخچه‌اند.
>
> **وضعیت پیشین — Chart Lab چندسری، `R282.333`، ۲۰۲۶-۱۰-۳۱:** کاربر کارت کوتاه `R282.332` را به‌طور کلی موفق گفت و توسعهٔ هم‌زمان فنی/گرافیکی خواست؛ لاگ جزئی یا تست برد/benchmark نداد. اکنون Lab مصنوعی، overlay دو موج با legend رنگی، ۱۶ lane با گروه ۱–۸/۹–۱۶/همه، gap عمدی L08، حفظ zoom و pointer غیراندازه‌گیری دارد. probe منطق **77/0** و oracle **10000/0**، fake-WPF **76/0** و guard ساختاری **32/32**؛ WPF metadata type-check موفق است، نه build یا اجرای Windows. جهش اجرایی **58/58**؛ static جامع snapshot پیش از ثبت نتیجه **532/532**. کارت تازه [`MANUAL_TESTS.md`](MANUAL_TESTS.md) و قرارداد/کارهای باز [`CHART_LAB_MULTISERIES_2026-10-31.md`](CHART_LAB_MULTISERIES_2026-10-31.md). SciChart و acquisition محفوظ‌اند؛ measurement، دادهٔ زیاد، heatmap/XY/MSO واقعی، Windows و benchmark بازند. متن‌های قدیمی‌تر پایین این بند، سابقهٔ زمان خودشان هستند.
>
> **بازخورد پیشین — Chart Lab، ۲۰۲۶-۱۰-۳۰، `R282.332`:** کاربر در Windows اولیه پیک/گسست و ناکارآمدی ظاهری Fit و کلیک‌زوم را گزارش کرد. پیک و برخی gapها در fixture قبلی عمدی بودند، اما علت همهٔ مشاهدات قطعی نیست؛ کلیک‌زوم قبلاً وجود نداشت. اکنون پیش‌فرض‌های تمیز، fixtureهای `TEST` با برچسب artifact، دکمه‌های زوم/حرکت/Fit، کلیک چپ/راست، drag/wheel، وضعیت X و pointer غیراندازه‌گیری پیاده شده‌اند. پنجره شناسهٔ build را نشان می‌دهد. probe منطق **52/0**، oracle ‏**10000/0**، رابط با WPF ساختگی **51/0**، جهش منتخب **37/37** و ساختاری **22/22**؛ type-check metadata ‏WPF موفق است. اینها Windows build یا اجرای واقعی WPF نیستند. آزمایش همان مجموعه در [`MANUAL_TESTS.md`](MANUAL_TESTS.md)، تحلیل و کارهای باز در [`CHART_LAB_INTERACTION_2026-10-30.md`](CHART_LAB_INTERACTION_2026-10-30.md). SciChart/acquisition محفوظ و آزمون‌های قبلی همچنان معلق‌اند؛ پس از بازخورد، axis/multi-lane، دادهٔ زیاد، measurement معتبر، heatmap/XY/MSO و benchmark واقعی بازند.
>
> **زمینهٔ گام پیشین — آزمایشگاه چارت بومی موازی، ۲۰۲۶-۱۰-۳۰:** کاربر خواست روش نصب ابزار، type-check و آزمون این ایجنت برای سشن‌های بعدی ثبت شود و موتور چارت به‌صورت debugمحور در گزینه‌ای جدا توسعه یابد. `ENF Chart Lab` با نشان `LAB` بعد از Audio Analyzer اضافه شده؛ فعلاً فقط دادهٔ مصنوعی آنالوگ/دیجیتال، نمایش ابتدایی و zoom/pan/fit دارد. هیچ چارت، تنظیم، مجوز یا وابستگی SciChart حذف یا جایگزین نشده و حتی پس از بلوغ، ادامهٔ مسیر منوط به تصمیم جداگانهٔ کاربر است. گزارش‌های دیگر ایجنت‌ها هنوز آماده نیستند. build/اجرای Windows/WPF این نسخه و مقایسهٔ سرعت واقعی هنوز انجام نشده است. جزئیات [`CHART_LAB_PHASE1_2026-10-30.md`](CHART_LAB_PHASE1_2026-10-30.md)، روش ابزار و حدود آزمون [`AGENT_BUILD_AND_TEST_PLAYBOOK_2026-10-30.md`](AGENT_BUILD_AND_TEST_PLAYBOOK_2026-10-30.md)، و کارهای قبلی [`DEFERRED_UNIFIED_MSO_ZOOM_POWER_2026-10-30.md`](DEFERRED_UNIFIED_MSO_ZOOM_POWER_2026-10-30.md).
>
> **گام پژوهش پیشین — آغاز بررسی چارت اختصاصی، ۲۰۲۶-۱۰-۳۰:** کاربر دکمهٔ `Zoom A–B` را پیدا کرد؛ بقیهٔ پیگیری‌های دور قبل فعلاً به [`DEFERRED_UNIFIED_MSO_ZOOM_POWER_2026-10-30.md`](DEFERRED_UNIFIED_MSO_ZOOM_POWER_2026-10-30.md) سپرده شده‌اند، نه پاس. در آن گام به دستور او **بررسی مقدماتی فاز موتور چارت اختصاصی** آغاز شد و نخست علت و هدف بررسی شد؛ اولویت جدید جایگزین تعویقِ قبلیِ آغاز پژوهش فاز ۵ است، نه پذیرش فازهای ۱–۴. SciChart تا ارزیابی و پذیرش جایگزین محفوظ است؛ کد محصول در آن بررسی تاریخی تغییر نکرد. اعداد برابری/سرعت سند قدیم اثبات نشده‌اند. نتیجه و شواهد [`CHART_ENGINE_RESEARCH_2026-10-30.md`](CHART_ENGINE_RESEARCH_2026-10-30.md)؛ برآورد ۳ تا ۱۳ راندِ پیشین، برآورد ساخت کامل موتور جدید نیست.
>
> **نتیجهٔ تازهٔ Windows، ۲۰۲۶-۱۰-۳۰:** لاگ آپلودی `windows-unified.log` در commit کاربر `9d2e910` build کامل solution از جمله App/WPF ‏net472/win-x86 را موفق نشان می‌دهد، اما خودتست کنسولی **5055 passed / 1 failed** و marker نهایی `WINDOWS UNIFIED TEST: FAIL` دارد. شکست یگانه `STFT JSON strongest cell round-trips` و Core به‌تنهایی **5033/1** است؛ FFTA native واقعاً skipped است. اسکریپت روی همان خطا، پیش از probeهای بعدی و تولید fixtureهای UI متوقف شد، پس آن فایل‌ها در این اجرا ساخته نشدند. علت دقیق مقایسهٔ عددی هنوز ثابت نیست. کاربر دکمهٔ `Zoom A–B` را پیدا کرده است؛ نتیجهٔ جزئی عملکرد Zoom و سایر گام‌های UI/برد گزارش نشده است. او پیگیری دستی را فعلاً معلق و بررسی مقدماتی فاز چارت اختصاصی را آغاز کرده است. جزئیات [`UNIFIED_MSO_ZOOM_POWER_2026-10-30.md`](UNIFIED_MSO_ZOOM_POWER_2026-10-30.md).
>
> **گزارش پیشین self-test net10 کاربر، ۲۰۲۶-۱۰-۳۰:** فایل `selftest.txt` در commit کاربر `f6a0197`، ‏**5056 passed / 0 failed** دارد و عبارت اجرای net10 را نشان می‌دهد. دو بخش واقعاً اجرا نشده‌اند: bridge بومی FFTA به‌دلیل load نشدن `Enf.Ffta.dll` یا وابستگی آن، و Script Lab در net10 به‌دلیل feature flag. این دو در لاگ به‌صورت `[PASS] ... SKIPPED` ثبت شده‌اند و پاس واقعی نیستند. استمپ `R282.330` شناسهٔ commit اجرای برنامه نیست. فایل، marker فرمان یکپارچه یا شواهد build/WPF/بنچ این مجموعه را ندارد. کاربر می‌گوید برد متصل و داده‌ده است ولی ابزار دیگری ندارد؛ این گزارش را به پاس جزئی آزمون سخت‌افزار تعمیم ندهید. کارت تاریخی همین مجموعه در [`MANUAL_TESTS.md`](MANUAL_TESTS.md) و فرمان آن در [`TEST_QUEUE.md`](TEST_QUEUE.md) ثبت‌اند؛ شمارنده/دادهٔ شناور اثبات continuity، هم‌زمانی یا calibration نیست. ۳ تا ۱۳ راند **دیگر** برآورد مشروط باقی‌مانده است، نه تعداد کل.
>
> **گزارش کلی پیشین کاربر، 2026-10-28:** پس از دریافت دستورهای `PSD-F1`، `ERES-F1` و `LCR-D1` گفت «خب در کل اکی، بریم ادامه فازها». این تأیید کلی ثبت می‌شود؛ commit، تعداد، اجرای تک‌تک گام‌ها، seam یا برد از آن معلوم نیست و هیچ کارت بی‌دلیل پاس جزئی نمی‌شود. پیش‌تر روی `d32cd0a` build Windows دو target و Core self-test ‏**3707/0** گزارش شده بود (runner/TFM/scope نامعلوم) و CAN-M1 و LA-A5-S جداگانه پاس شده بودند. تأیید جزئی Windows/WPF و برد و پذیرش همهٔ فازها همچنان باز است. خروجی محدود S1P پس از این گزارش اضافه شد.
>
> **گزارش کلی پیشین:** پس از کارت‌های پروفایل Port H کاربر گفته بود «تست‌ها اکی هست»؛ commit، تعداد و اجرای موارد اختیاری seam/برد را مشخص نکرده بود.
>
> **دستور فعال کاربر (۲۰۲۶-۱۰-۲۸، جایگزین R104):** با هر دستور ۵ تا ۱۰ راند مرتبط را پیوسته و با کیفیت انجام دهید؛ در پایان مجموعه تست کوتاه و ساده با نتیجهٔ مورد انتظار و جایگاه مسیر و کارهای باقی‌مانده بگویید. تست‌ها را انباشته نکنید. کاربر پس از دستورهای طولانی S1P/CAP گفت آنها را خوب نفهمیده ولی ظاهراً مشکل ندیده است؛ از این گزارش کلی پاس جزئی یا تست برد نسازید و دستورهای طولانی قبلی را خودکار تکرار نکنید. SPI فرکانس بالا به ایجنت‌های دیگر واگذار است.
>
> **درخواست فعلی:** موارد قبلی همچنان معلق‌اند. برای گام تازه، کارت کوتاه آزمایشگاه چارت در [`MANUAL_TESTS.md`](MANUAL_TESTS.md) ثبت شده است؛ این کارت به برد یا تکرار runner قبلی نیاز ندارد. نتیجهٔ Windows/WPF آن هنوز گزارش نشده است.
>
> **تاریخچهٔ تحویل 2026-10-19:** بنچ آن زمان سه حکم داد — 3204/11 (R113)، 3229/4 (R115)،
> سپس 3233/0 (R116، استمپ R282.217). این آمار تاریخی است و وضعیت build/self-test شاخهٔ امروز را نشان نمی‌دهد.

## دور واحد MSO/Zoom/Power — فرمان یکپارچهٔ Windows (تاریخی؛ پیگیری فعلاً معلق)

این فرمان صرفاً برای سابقه باقی می‌ماند؛ اجرای کاربر در لاگ `windows-unified.log` به **FAIL** رسید. کاربر فعلاً تکرار آن را نخواسته است:

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File .\tools\UnifiedRoundProbe\Run-Unified.ps1
```

**انتظار اولیه:** `WINDOWS UNIFIED TEST: PASS`؛ **نتیجهٔ مشاهده‌شده:** FAIL پس از یک شکست STFT. لاگ به‌طور پیش‌فرض در `TestResults\UnifiedRound\windows-unified.log` ذخیره می‌شود. SDK، ابزار ساخت WPF و developer pack دات‌نت Framework 4.7.2 لازم‌اند. اسکریپت solution را برای net472 می‌سازد، self-test کنسولی آن target و probeهای مصنوعی این دور را اجرا می‌کند و فایل‌های نمونهٔ مصنوعی برای بررسی تعاملی می‌سازد؛ لاگ net10 کاربر جای این فرمان را نمی‌گیرد. بخش اختیاری FFTA ممکن است حتی در self-test سبز هم skipped بماند. این فرمان آزمایش برد نیست؛ کارت تاریخی بررسی تعاملی و برد در [`MANUAL_TESTS.md`](MANUAL_TESTS.md) است و اکنون درخواستی برای اجرای آن نیست.

## MSO-A1..A7 — کارت تاریخی (نتیجهٔ Windows گزارش نشده)

در Windows، PowerShell را داخل پوشهٔ اصلی پروژهٔ به‌روزشده باز کنید و اجرا کنید:

```powershell
dotnet run --project tools/MsoFreshCaptureProbe -c Debug
```

**انتظار:** خط `MSO-A1..A7 PASS` دیده شود. همان خط یا خطا را بفرستید. برد لازم نیست؛ SDK و targeting pack ‏.NET Framework 4.7.2 لازم‌اند. این تست هاب واقعی با ورودی مصنوعی و کنترل ساختگی است، نه WPF، برد یا full self-test. جزئیات: [`MSO_LIVE_RETRY_2026-10-30.md`](MSO_LIVE_RETRY_2026-10-30.md).

## MSO-S1..S7 — کارت تاریخی (نتیجهٔ Windows گزارش نشده)

در Windows، PowerShell را داخل پوشهٔ اصلی پروژهٔ به‌روزشده باز کنید و اجرا کنید:

```powershell
dotnet run --project tools/MsoFreshCaptureProbe -c Debug
```

**انتظار:** خط `MSO-S1..S7 PASS` دیده شود. همان خط یا خطا را بفرستید. برد لازم نیست؛ SDK و targeting pack ‏.NET Framework 4.7.2 لازم‌اند. این تست هاب واقعی با ورودی مصنوعی و کنترل ساختگی است، نه WPF، برد یا full self-test. جزئیات: [`MSO_SNAPSHOT_PERFORMANCE_2026-10-30.md`](MSO_SNAPSHOT_PERFORMANCE_2026-10-30.md).

## MSO-P1..P8 — کارت تاریخی (نتیجهٔ Windows هنوز گزارش نشده)

در Windows، PowerShell را داخل پوشهٔ اصلی پروژهٔ به‌روزشده باز کنید و اجرا کنید:

```powershell
dotnet run --project tools/MsoAlignmentPerfProbe -c Debug
```

**انتظار:** نزدیک پایان `MSO-P1..P8 PASS` دیده شود. همان خط یا خطا را بفرستید. برد و فایل capture لازم نیست؛ SDK و targeting pack ‏.NET Framework 4.7.2 لازم‌اند. این آزمون Core و ورودی مصنوعی است، نه WPF، برد یا full self-test. جزئیات: [`MSO_ALIGNMENT_PERFORMANCE_2026-10-30.md`](MSO_ALIGNMENT_PERFORMANCE_2026-10-30.md).

## PROF-A1..A8 — کارت تاریخی (نتیجهٔ Windows هنوز گزارش نشده)

در Windows، PowerShell را داخل پوشهٔ اصلی پروژهٔ به‌روزشده باز کنید و اجرا کنید:

```powershell
dotnet run --project tools/PowerProfilerAsyncProbe -c Debug
```

**انتظار:** نزدیک پایان `PROF-A1..A8 PASS` دیده شود. همان خط یا خطا را بفرستید. برد لازم نیست؛ SDK و targeting pack ‏.NET Framework 4.7.2 لازم‌اند. این آزمون Core و کنترل/dispatcher ساختگی است، نه WPF، برد یا full self-test. جزئیات: [`POWER_PROFILER_ASYNC_2026-10-30.md`](POWER_PROFILER_ASYNC_2026-10-30.md).

## LOAD-A1..A8 — کارت تاریخی (نتیجهٔ Windows هنوز گزارش نشده)

در Windows، PowerShell را داخل پوشهٔ اصلی پروژهٔ به‌روزشده باز کنید و اجرا کنید:

```powershell
dotnet run --project tools/PowerLoadAsyncProbe -c Debug
```

**انتظار:** نزدیک پایان `LOAD-A1..A8 PASS` دیده شود. همان خط یا خطا را بفرستید. برد لازم نیست؛ SDK و targeting pack ‏.NET Framework 4.7.2 لازم‌اند. این آزمون Core و کنترل/dispatcher ساختگی است، نه WPF، برد یا full self-test. جزئیات: [`POWER_LOAD_ASYNC_2026-10-30.md`](POWER_LOAD_ASYNC_2026-10-30.md).

## AC-A1..A8 — کارت تاریخی (نتیجهٔ Windows هنوز گزارش نشده)

در Windows، PowerShell را داخل پوشهٔ اصلی پروژهٔ به‌روزشده باز کنید و اجرا کنید:

```powershell
dotnet run --project tools/AcPowerAsyncProbe -c Debug
```

**انتظار:** نزدیک پایان `AC-A1..A8 PASS` دیده شود. همان خط یا خطا را بفرستید. برد لازم نیست؛ SDK و targeting pack ‏.NET Framework 4.7.2 لازم‌اند. این آزمون Core و کنترل/dispatcher ساختگی است، نه WPF، برد یا full self-test. جزئیات: [`POWER_AC_ASYNC_2026-10-30.md`](POWER_AC_ASYNC_2026-10-30.md).

## SW-A1..A8 — کارت تاریخی (نتیجهٔ Windows هنوز گزارش نشده)

در Windows، PowerShell را داخل پوشهٔ اصلی پروژهٔ به‌روزشده باز کنید و اجرا کنید:

```powershell
dotnet run --project tools/SwitchingAsyncProbe -c Debug
```

**انتظار:** نزدیک پایان `SW-A1..A8 PASS` دیده شود. همان خط یا خطا را بفرستید. برد لازم نیست؛ SDK و targeting pack ‏.NET Framework 4.7.2 لازم‌اند. این آزمون Core و کنترل/dispatcher ساختگی است، نه WPF، برد یا full self-test. جزئیات: [`POWER_SWITCHING_ASYNC_2026-10-30.md`](POWER_SWITCHING_ASYNC_2026-10-30.md).

## PYR-I1..I8 — کارت تاریخی (نتیجهٔ Windows هنوز گزارش نشده)

در Windows، PowerShell را داخل پوشهٔ اصلی پروژهٔ به‌روزشده باز کنید و اجرا کنید:

```powershell
dotnet run --project tools/PyramidIntegrityProbe -c Debug
```

**انتظار:** خط آخر `PYR-I1..I8 PASS` است. همان خط یا خطا را بفرستید. برد لازم نیست؛ SDK و targeting pack ‏.NET Framework 4.7.2 لازم‌اند. این آزمون Core و Scope ساختگی است، نه WPF، برد یا full self-test. جزئیات: [`PYRAMID_SNAPSHOT_INTEGRITY_2026-10-30.md`](PYRAMID_SNAPSHOT_INTEGRITY_2026-10-30.md).

## PYR-Q1..Q8 — کارت تاریخی (نتیجهٔ Windows هنوز گزارش نشده)

در Windows، PowerShell را داخل پوشهٔ اصلی پروژهٔ به‌روزشده باز کنید و اجرا کنید:

```powershell
dotnet run --project tools/PyramidQueryProbe -c Debug
```

**انتظار:** خط آخر `PYR-Q1..Q8 PASS` است. همان خط یا خطا را بفرستید. برد لازم نیست؛ SDK و targeting pack ‏.NET Framework 4.7.2 لازم‌اند. این آزمون Core و دادهٔ ساختگی است، نه WPF، برد یا full self-test. جزئیات: [`PYRAMID_QUERY_CANCELLATION_2026-10-30.md`](PYRAMID_QUERY_CANCELLATION_2026-10-30.md).

## PYR-L1..L8 — کارت تاریخی (نتیجهٔ Windows هنوز گزارش نشده)

در PowerShell، داخل پوشهٔ اصلی پروژهٔ به‌روزشده اجرا کنید:

```powershell
dotnet run --project tools/PyramidZoomProbe -c Debug
```

**انتظار:** خط آخر `PYR-L1..L8 PASS` است. همان خط یا خطا را بفرستید. برد لازم نیست؛ SDK و targeting pack ‏.NET Framework 4.7.2 لازم‌اند. این تست Core و کنترل‌های ساختگی است، نه WPF، برد یا full self-test.

## PYR-C1..C8 — کارت تاریخی (نتیجهٔ Windows هنوز گزارش نشده)

در PowerShell، داخل پوشهٔ اصلی پروژهٔ به‌روزشده اجرا کنید:

```powershell
dotnet run --project tools/PyramidCaptureProbe -c Debug
```

**انتظار:** خط آخر `PYR-C1..C8 PASS` است. همان خط یا خطا را بفرستید. تست Core و chart ساختگی است؛ WPF، برد و full self-test نیست. SDK و targeting pack ‏.NET Framework 4.7.2 لازم‌اند.

## CAP-D78..D85 — کارت تاریخی (نتیجهٔ Windows هنوز گزارش نشده)

در PowerShell، داخل پوشهٔ اصلی پروژهٔ به‌روزشده اجرا کنید:

```powershell
dotnet run --project tools/FileSparseProbe -c Debug
```

**انتظار:** خط آخر `CAP-D78..D85 PASS` است. همان خط یا خطا را بفرستید. این آزمون Core و کنترل ساختگی است؛ WPF، برد و full self-test نیست. SDK و targeting pack ‏.NET Framework 4.7.2 لازم‌اند.

## CAP-D70..D77 — کارت تاریخی (نتیجهٔ Windows هنوز گزارش نشده)

در PowerShell، داخل پوشهٔ اصلی پروژهٔ به‌روزشده اجرا کنید:

```powershell
dotnet run --project tools/FileZoomProbe -c Debug
```

**انتظار:** خط آخر `CAP-D70..D77 PASS` است. همان خط یا خطا را بفرستید. این آزمون Core و کنترل ساختگی است؛ WPF، برد و full self-test نیست. SDK و targeting pack ‏.NET Framework 4.7.2 لازم‌اند.

## CAP-D62..D69 — کارت تاریخی (نتیجهٔ Windows هنوز گزارش نشده)

۱. در PowerShell، داخل پوشهٔ اصلی پروژهٔ به‌روزشده اجرا کنید:

   ```powershell
   dotnet run --project tools/FileSeamRenderProbe -c Debug
   ```

   **انتظار:** خط آخر `CAP-D62..D69 PASS` است. همان خط یا خطا را بفرستید. این بخش با کنترل ساختگی است، نه آزمون WPF/برد یا full self-test؛ SDK و targeting pack ‏.NET Framework 4.7.2 لازم‌اند.

۲. **اختیاری برای مشاهدهٔ نمودار واقعی:** فرمان زیر یک فایل ساختگی کوچک در پوشهٔ موقت می‌سازد و مسیرش را چاپ می‌کند:

   ```powershell
   dotnet run --project tools/FileSeamRenderProbe -c Debug -- --fixture
   ```

   فایل چاپ‌شده را در Oscilloscope باز کنید؛ نمایش روی Y-T و CH1 روشن باشد. **انتظار:** دو پاره‌خط افقی در دو سطح، بدون خط موربِ اتصال بین آنها و هشدار `gap-aware preview` دیده شود. پس از آزمایش می‌توان فایل موقت را حذف کرد. این فقط رفتار WPF روی یک فایل ساختگی است، نه گواهی پیوستگی برد. جزئیات [`FILE_TRACE_DECLARED_SEAMS_2026-10-29.md`](FILE_TRACE_DECLARED_SEAMS_2026-10-29.md).

## CAP-D54..D61 — کارت تاریخی (نتیجهٔ Windows هنوز گزارش نشده)

۱. در Windows، PowerShell را در پوشهٔ اصلی پروژهٔ به‌روزشده باز کنید و اجرا کنید:

   ```powershell
   dotnet run --project tools/ReferenceLifecycleProbe -c Debug
   ```

۲. **انتظار:** در پایان `CAP-D54..D61 PASS` دیده شود. همان خط یا خطا را بفرستید. برد لازم نیست؛ SDK و targeting pack ‏.NET Framework 4.7.2 لازم‌اند.

این فرمان Core و handlerهای استخراجی را با فایل، کنترل و dispatcher ساختگی می‌سنجد؛ WPF واقعی، build کل برنامه، برد و full self-test را تأیید نمی‌کند. فایل ساختگی موقت حدود ۳۲ مگابایت است. جزئیات: [`REFERENCE_LIFECYCLE_CANCELLATION_2026-10-29.md`](REFERENCE_LIFECYCLE_CANCELLATION_2026-10-29.md).

## CAP-D46..D53 — کارت تاریخی (نتیجهٔ Windows هنوز گزارش نشده)

۱. در Windows، PowerShell را در پوشهٔ اصلی پروژهٔ به‌روزشده باز کنید و اجرا کنید:

   ```powershell
   dotnet run --project tools/CaptureSnapshotProbe -c Debug
   ```

۲. **انتظار:** در پایان `CAP-D46..D53 PASS` دیده شود. همان خط یا خطا را بفرستید. برد لازم نیست؛ SDK و targeting pack ‏.NET Framework 4.7.2 لازم‌اند.

این فرمان Core و handlerهای استخراجی را با فایل، کنترل و dispatcher ساختگی می‌سنجد؛ WPF واقعی، build کل برنامه، برد و full self-test را تأیید نمی‌کند. جزئیات: [`CAPTURE_SNAPSHOT_CANCELLATION_2026-10-29.md`](CAPTURE_SNAPSHOT_CANCELLATION_2026-10-29.md).

## TRIG-Z38..Z45 — کارت تاریخی (نتیجهٔ Windows هنوز گزارش نشده)

۱. در Windows، PowerShell را در پوشهٔ اصلی پروژهٔ به‌روزشده باز کنید و اجرا کنید:

   ```powershell
   dotnet run --project tools/ZoneTriggerProbe -c Debug
   ```

۲. **انتظار:** هشت خط `TRIG-Z38` تا `TRIG-Z45` با `PASS` و در پایان `TRIG-Z38..Z45 PASS` دیده شود. همان خط پایانی یا خطا را بفرستید. برد لازم نیست؛ SDK و targeting pack ‏.NET Framework 4.7.2 لازم‌اند.

این فرمان بخش Core اسیلوسکوپ را با نمونه‌های ساختگی بررسی می‌کند؛ WPF، build کل برنامه، برد و full self-test را تأیید نمی‌کند. جزئیات: [`ZONE_TRIGGER_NUMERIC_INTEGRITY_2026-10-29.md`](ZONE_TRIGGER_NUMERIC_INTEGRITY_2026-10-29.md).

## CAP-D31..D37 — کارت تاریخی (نتیجهٔ Windows هنوز گزارش نشده)

۱. در Windows، PowerShell را در پوشهٔ اصلی پروژهٔ به‌روزشده باز کنید و اجرا کنید:

   ```powershell
   dotnet run --project tools/FileTriggerProbe -c Debug
   ```

۲. **انتظار:** در پایان `CAP-D31..D37 PASS` دیده شود. همان خط یا خطا را بفرستید. برد لازم نیست؛ SDK و targeting pack ‏.NET Framework 4.7.2 لازم‌اند.

این فرمان Core و handlerهای استخراج‌شده را با فایل، کنترل و dispatcher ساختگی می‌سنجد؛ WPF واقعی، build کل برنامه، برد و full self-test را تأیید نمی‌کند. جزئیات: [`FILE_TRIGGER_DECLARED_SEAMS_2026-10-29.md`](FILE_TRIGGER_DECLARED_SEAMS_2026-10-29.md).

## CAP-D21..D30 — کارت تاریخی (نتیجهٔ Windows هنوز گزارش نشده)

۱. در Windows، PowerShell را در پوشهٔ اصلی پروژهٔ به‌روزشده باز کنید و اجرا کنید:

   ```powershell
   dotnet run --project tools/LazyCaptureProbe -c Debug
   ```

۲. **انتظار:** در پایان `CAP-D21..D30 PASS` دیده شود. همان خط یا خطا را بفرستید. برد لازم نیست؛ SDK و targeting pack ‏.NET Framework 4.7.2 لازم‌اند.

این فرمان با فایل‌ها و کنترل‌های ساختگی اجرا می‌شود؛ WPF واقعی، ساخت کل برنامه، برد و full self-test را تأیید نمی‌کند. جزئیات ده راند: [`LAZY_FILE_WINDOWS_SEAMS_2026-10-29.md`](LAZY_FILE_WINDOWS_SEAMS_2026-10-29.md).

## POWER-P16..P20 — کارت تاریخی (نتیجهٔ Windows هنوز گزارش نشده)

1. در Windows، PowerShell را در ریشهٔ پوشهٔ به‌روزشدهٔ همین شاخه باز کنید و بزنید:
   ```powershell
   dotnet run --project tools/SwitchingPowerProbe -c Debug -- --make-fixtures
   ```
2. **انتظار:** `POWER-P16..P20 PASS` و مسیر دو فایل مصنوعی نمایش داده شود. همان خط یا خطا را بفرستید؛ SDK و targeting pack ‏.NET Framework 4.7.2 لازم‌اند و برد لازم نیست.
3. **برای تست جداگانهٔ پنجرهٔ واقعی، اگر برنامهٔ نسخهٔ جدید را ساخته‌اید:** در برنامه، View → AC Power Analyzer را باز کنید. با `Load V` و `Load I` دو مسیر چاپ‌شده را بار کنید، shunt را خالی بگذارید و فقط برای این دو فایل مصنوعی تأیید هم‌ترازی را بزنید.
4. بخش `Manual switching-window energy` را باز کنید؛ ON را `4` و `7`، OFF را `0` و `4`، فرکانس را `100` بگذارید و `Integrate windows` را بزنید. **انتظار:** `sum 24.5 J` و `2450 W` همراه هشدار مشروط. تغییر فرکانس یا اندیس باید نتیجه را پاک کند. پوشهٔ فایل‌های مصنوعی داخل Temp پس از پایان قابل حذف است.

فرمان مرحلهٔ ۱ خودِ WPF یا Windows build و برد را اجرا نمی‌کند؛ مرحلهٔ ۳ و ۴ هم فقط تعامل WPF با مثال ساختگی است، نه تأیید هم‌زمانی، deskew، کالیبراسیون، DPT یا full self-test. کارت‌های قدیمی خودکار تکرار نمی‌شوند. جزئیات: [`POWER_SWITCHING_WINDOWS_2026-10-29.md`](POWER_SWITCHING_WINDOWS_2026-10-29.md).

## POWER-P11..P15 — کارت تاریخی (نتیجهٔ Windows هنوز گزارش نشده)

1. در Windows، PowerShell را در ریشهٔ پوشهٔ به‌روزشدهٔ همین شاخه باز کنید.
2. اجرا کنید:
   ```powershell
   dotnet run --project tools/PowerProfilerProbe -c Debug
   ```
3. **انتظار:** `POWER-P11..P15 PASS`. همان خط یا متن خطا را بفرستید؛ SDK و targeting pack ‏.NET Framework 4.7.2 لازم‌اند و برد لازم نیست.

تست Core و handlerهای استخراجی را با فایل/کنترل ساختگی می‌سنجد؛ WPF واقعی، Windows build، برد، کالیبراسیون و full self-test را تأیید نمی‌کند. کارت‌های قبلی تاریخی‌اند و خودکار تکرار نمی‌شوند. جزئیات: [`POWER_PROFILER_FILE_NUMERIC_SAFETY_2026-10-29.md`](POWER_PROFILER_FILE_NUMERIC_SAFETY_2026-10-29.md).

## POWER-P6..P10 — کارت تاریخی (نتیجهٔ Windows هنوز گزارش نشده)

1. در Windows، PowerShell را در ریشهٔ پوشهٔ به‌روزشدهٔ همین شاخه باز کنید.
2. اجرا کنید:
   ```powershell
   dotnet run --project tools/PolyPhaseCaptureProbe -c Debug
   ```
3. **انتظار:** `POWER-P6..P10 PASS`. همان خط یا متن خطا را بفرستید؛ SDK و targeting pack ‏.NET Framework 4.7.2 لازم‌اند و برد لازم نیست.

این فرمان Core و handlerهای استخراجی را با فایل و کنترل ساختگی می‌سنجد؛ WPF واقعی، برد، کالیبراسیون، هم‌زمانی فیزیکی و کل self-test را تأیید نمی‌کند. کارت‌های قبلی تاریخی‌اند و خودکار تکرار نمی‌شوند. جزئیات: [`POWER_POLYPHASE_FILE_INTEGRITY_2026-10-29.md`](POWER_POLYPHASE_FILE_INTEGRITY_2026-10-29.md).

## POWER-P1..P5 — کارت تاریخی (نتیجهٔ Windows هنوز گزارش نشده)

1. در Windows، PowerShell را در ریشهٔ پوشهٔ به‌روزشدهٔ همین شاخه باز کنید.
2. اجرا کنید:
   ```powershell
   dotnet run --project tools/PowerCaptureProbe -c Debug
   ```
3. **انتظار:** `POWER-P1..P5 PASS`. همان خط یا متن خطا را بفرستید؛
   SDK و targeting pack ‏.NET Framework 4.7.2 لازم‌اند و برد لازم نیست.

این فرمان Core و handlerهای استخراجی پنجره را با فایل و کنترل ساختگی
می‌سنجد؛ WPF واقعی، برد، کالیبراسیون، هم‌زمانی فیزیکی و کل self-test را
تأیید نمی‌کند. کارت قبلی فقط سابقه است و خودکار تکرار نمی‌شود. جزئیات:
[`POWER_AC_FILE_INTEGRITY_2026-10-28.md`](POWER_AC_FILE_INTEGRITY_2026-10-28.md).

## CAP-M24..M28 — کارت تاریخی (نتیجهٔ Windows هنوز گزارش نشده)

1. در Windows، PowerShell را در ریشهٔ پوشهٔ به‌روزشدهٔ همین شاخه باز کنید.
2. اجرا کنید:
   ```powershell
   dotnet run --project tools/MsoFreshCaptureProbe -c Debug
   ```
3. **انتظار:** `CAP-M24..M28 PASS`. همان خط یا متن خطا را بفرستید؛
   SDK و targeting pack ‏.NET Framework 4.7.2 لازم‌اند و برد لازم نیست.

فرمان هاب واقعی و بخش‌هایی از کد Scope/MSO را با داده و کنترل ساختگی
می‌سنجد؛ WPF واقعی، برد، هم‌زمانی فیزیکی و کل self-test را اجرا نمی‌کند.
آزمون‌های مجموعهٔ قبلی داخل همین فرمان هستند؛ نتیجهٔ Windows آنها نیز
هنوز گزارش نشده و کارت جداگانه‌ای تکرار نمی‌شود. جزئیات:
[`MSO_SNAPSHOT_COHERENCE_2026-10-28.md`](MSO_SNAPSHOT_COHERENCE_2026-10-28.md).

## CAP-M14..M18 — کارت تاریخی (نتیجهٔ Windows هنوز گزارش نشده)

1. در Windows، PowerShell را در ریشهٔ پوشهٔ به‌روزشدهٔ همین شاخه باز کنید.
2. اجرا کنید:
   ```powershell
   dotnet run --project tools/MsoFreshCaptureProbe -c Debug
   ```
3. **انتظار:** هر دو عبارت `CAP-M9 PASS` و `CAP-M14..M18 PASS` دیده شوند.
   همین دو خط یا متن خطا را بفرستید. برد لازم نیست؛ SDK و targeting pack
   ‏.NET Framework 4.7.2 لازم‌اند.

این فرمان Core و هاب واقعی را با دادهٔ مصنوعی می‌سنجد؛ پنجرهٔ WPF، برد،
هم‌زمانی فیزیکی یا کل self-test را اجرا نمی‌کند. جزئیات و محدودیت‌ها:
[`MSO_PRODUCER_LEASE_2026-10-28.md`](MSO_PRODUCER_LEASE_2026-10-28.md).

## CAP-M9..M13 — کارت تاریخی (در فرمان جاری هم اجرا می‌شود؛ نتیجهٔ Windows گزارش نشده)

1. در Windows، PowerShell را در ریشهٔ پوشهٔ به‌روزشدهٔ همین شاخه باز کنید.
2. اجرا کنید:
   ```powershell
   dotnet run --project tools/MsoFreshCaptureProbe -c Debug
   ```
3. **انتظار:** `CAP-M9 PASS`؛ همان خط یا متن خطا را بفرستید. برد لازم نیست؛ SDK و targeting pack ‏.NET Framework 4.7.2 لازم‌اند.

فرمان، planner و هاب واقعی را با feed مصنوعی می‌سنجد؛ پنجرهٔ WPF،
محافظ‌های burst پنجره، برد و هم‌زمانی فیزیکی را تست نمی‌کند. جزئیات و
محدودیت‌ها: [`MSO_FRESH_EPOCH_BURSTS_2026-10-28.md`](MSO_FRESH_EPOCH_BURSTS_2026-10-28.md).

## CAP-M8 — کارت تاریخی راند قبل (هنوز نتیجهٔ Windows گزارش نشده)

1. در Windows، PowerShell را در ریشهٔ پوشهٔ به‌روزشدهٔ همین شاخه باز کنید.
2. این دستور را اجرا کنید:
   ```powershell
   dotnet run --project tools/MsoOutputSpanProbe -c Debug
   ```
3. **انتظار:** `CAP-M8 PASS`. همان خط یا متن خطا را بفرستید. تست بدون برد است؛ SDK و targeting pack ‏.NET Framework 4.7.2 لازم‌اند.

این فقط بررسی Core با دادهٔ مصنوعی است، نه WPF واقعی، برد، هم‌نسلی،
هم‌زمانی فیزیکی یا کل self-test. جزئیات:
[`MSO_SINGLE_SHOT_SPAN_2026-10-28.md`](MSO_SINGLE_SHOT_SPAN_2026-10-28.md).

## CAP-M7 — کارت تاریخی راند قبل (هنوز نتیجهٔ Windows گزارش نشده)

1. در Windows، PowerShell را در ریشهٔ پوشهٔ به‌روزشدهٔ همین شاخه باز کنید.
2. این دستور را اجرا کنید:
   ```powershell
   dotnet run --project tools/MsoDepthIntegrityProbe -c Debug
   ```
3. **انتظار:** `CAP-M7 PASS`. همان خط یا متن خطا را بفرستید. تست بدون برد است؛ SDK و targeting pack ‏.NET Framework 4.7.2 لازم‌اند.

این فقط بررسی Core با دادهٔ مصنوعی است، نه WPF واقعی، برد، هم‌نسل‌بودن
snapshot یا کل self-test. جزئیات:
[`MSO_DEPTH_INTEGRITY_2026-10-28.md`](MSO_DEPTH_INTEGRITY_2026-10-28.md).

## CAP-M6 — کارت تاریخی راند قبل (هنوز نتیجهٔ Windows گزارش نشده)

1. در Windows، PowerShell را در ریشهٔ پوشهٔ به‌روزشدهٔ همین شاخه باز کنید.
2. این دستور را اجرا کنید:
   ```powershell
   dotnet run --project tools/MsoLiveNumericIntegrityProbe -c Debug
   ```
3. **انتظار:** `CAP-M6 PASS`. همان خط یا متن خطا را بفرستید. این تست بدون برد است؛ SDK و targeting pack ‏.NET Framework 4.7.2 لازم‌اند.

این فقط محافظ عددی Core را با دادهٔ مصنوعی می‌سنجد، نه WPF واقعی، برد،
هم‌نسل‌بودن snapshot یا کل self-test. جزئیات:
[`MSO_LIVE_NUMERIC_SAFETY_2026-10-28.md`](MSO_LIVE_NUMERIC_SAFETY_2026-10-28.md).

## CAP-M5 — کارت تاریخی راند قبل (هنوز نتیجهٔ Windows گزارش نشده)

1. در Windows، PowerShell را در ریشهٔ پوشهٔ به‌روزشدهٔ همین شاخه باز کنید.
2. این دستور را اجرا کنید:
   ```powershell
   dotnet run --project tools/MsoTapIntegrityProbe -c Debug
   ```
3. **انتظار:** `CAP-M5 PASS`. همان خط یا متن خطا را بفرستید. این تست بدون برد است؛ SDK و targeting pack ‏.NET Framework 4.7.2 لازم‌اند.

این دستور فقط محافظ Core را با دادهٔ مصنوعی می‌سنجد، نه WPF واقعی، حلقهٔ هم‌نسل، برد یا کل self-test. طول مساوی اثبات هم‌زمانی یا پیوستگی نیست. جزئیات: [`MSO_SCOPE_TAP_INTEGRITY_2026-10-28.md`](MSO_SCOPE_TAP_INTEGRITY_2026-10-28.md).

## CAP-M4 — کارت تاریخی راند قبل (هنوز نتیجهٔ Windows گزارش نشده)

1. در Windows، PowerShell را در ریشهٔ پوشهٔ به‌روزشدهٔ همین شاخه باز کنید.
2. این دستور را اجرا کنید:
   ```powershell
   dotnet run --project tools/MsoTimebaseIntegrityProbe -c Debug
   ```
3. **انتظار:** `CAP-M4 PASS`. همان خط یا متن خطا را بفرستید. این تست بدون برد است؛ SDK و targeting pack ‏.NET Framework 4.7.2 لازم‌اند.

این فرمان فقط محور زمانی Core را با دادهٔ مصنوعی می‌سنجد، نه WPF واقعی، برد، هم‌فازی یا کل self-test. غیبت گزارش loss اثبات پیوستگی نیست. جزئیات: [`MSO_TIMEBASE_INTEGRITY_2026-10-28.md`](MSO_TIMEBASE_INTEGRITY_2026-10-28.md).

## CAP-M3 — کارت تاریخی راند قبل (هنوز نتیجهٔ Windows گزارش نشده)

1. در Windows، PowerShell را در ریشهٔ پوشهٔ به‌روزشدهٔ همین شاخه باز کنید.
2. این دستور را اجرا کنید:
   ```powershell
   dotnet run --project tools/MsoNumericIntegrityProbe -c Debug
   ```
3. **انتظار:** `CAP-M3 PASS`. همان خط یا متن خطا را بفرستید. این تست بدون برد است؛ SDK و targeting pack ‏.NET Framework 4.7.2 لازم‌اند.

این فرمان فقط محافظ Core فایل MSO و fixture مصنوعی را می‌سنجد، نه WPF واقعی، برد، دقت محور زمان یا کل self-test. نرخ‌های بسیار حدی و دیگر مصرف‌کنندگان هنوز نیازمند بررسی‌اند. جزئیات: [`MSO_FILE_NUMERIC_SAFETY_2026-10-28.md`](MSO_FILE_NUMERIC_SAFETY_2026-10-28.md).

## CAP-M2 — کارت تاریخی راند قبل (هنوز نتیجهٔ Windows گزارش نشده)

1. در Windows، PowerShell را در ریشهٔ پوشهٔ به‌روزشدهٔ همین شاخه باز کنید.
2. این دستور را اجرا کنید:
   ```powershell
   dotnet run --project tools/MsoExportIntegrityProbe -c Debug
   ```
3. **انتظار:** `CAP-M2 PASS`. همان خط یا متن خطا را بفرستید. این تست بدون برد است؛ SDK و targeting pack ‏.NET Framework 4.7.2 لازم‌اند.

این فرمان محافظ Core برای نشانگر multi-burst، وضعیت Live/capture و هویت نما را می‌سنجد؛ پنجرهٔ واقعی WPF، Dispatcher و برد را آزمایش نمی‌کند. فایل مشتق قدیمی که مرزش قبلاً حذف شده ممکن است همچنان پذیرفته شود؛ نبود گزارش gap نشانهٔ پیوستگی نیست. جزئیات: [`MSO_LIVE_EXPORT_SAFETY_2026-10-28.md`](MSO_LIVE_EXPORT_SAFETY_2026-10-28.md).

## CAP-M1 — کارت تاریخی راند قبل (هنوز نتیجهٔ Windows گزارش نشده)

1. در Windows، PowerShell را در ریشهٔ پوشهٔ به‌روزشدهٔ همین شاخه باز کنید.
2. این دستور را اجرا کنید:
   ```powershell
   dotnet run --project tools/MsoIntegrityProbe -c Debug
   ```
3. **انتظار:** `CAP-M1 PASS`. همان خط یا متن خطا را بفرستید. این تست بدون برد است و فایل‌های مصنوعی را در پوشهٔ موقت اختصاصی می‌سازد؛ SDK و targeting pack ‏.NET Framework 4.7.2 لازم‌اند.

این فرمان محافظ Core فایل MSO و ایجاد خروجی جدید را می‌سنجد، نه پنجرهٔ واقعی WPF، برد یا کل self-test. نبود گزارش loss اثبات پیوستگی نیست؛ فایل‌های دارای seam شناخته‌شده محافظه‌کارانه رد می‌شوند و تحلیل seam-aware و Live هنوز بازند. جزئیات و محدودیت‌ها: [`MSO_FILE_INTEGRITY_2026-10-28.md`](MSO_FILE_INTEGRITY_2026-10-28.md).

## CAP-A1 — کارت تاریخی راند قبل (هنوز نتیجهٔ Windows گزارش نشده)

1. در Windows، PowerShell را در ریشهٔ پوشهٔ به‌روزشدهٔ پروژه باز کنید.
2. این دستور را اجرا کنید:
   ```powershell
   dotnet run --project tools/AnalysisIntegrityProbe -c Debug
   ```
3. **انتظار:** `CAP-A1 PASS`. همان خط یا متن خطا را بفرستید. این تست بدون برد است و فایل‌های مصنوعی را در پوشهٔ موقت اختصاصی می‌سازد؛ SDK و targeting pack ‏.NET Framework 4.7.2 لازم‌اند.

این فرمان محافظ Core را می‌سنجد، نه خود پنجره‌های واقعی WPF، اتصال برد یا کل self-test. Eye و Measurement در فایل‌های دارای گسست شناخته‌شده محافظه‌کارانه رد می‌کنند؛ پس از آن CAP-M1 محافظ جداگانهٔ فایل MSO را افزود، ولی Live و تحلیل seam-aware همچنان بازند. نبود گزارش loss اثبات پیوستگی نیست.

## CAP-R1 — کارت تاریخی راند قبل (هنوز نتیجهٔ Windows گزارش نشده)

1. در Windows، پوشهٔ به‌روزشدهٔ پروژه روی شاخهٔ همین نشست را باز کنید و PowerShell را در ریشهٔ پروژه اجرا کنید.
2. این یک دستور را بزنید:
   ```powershell
   dotnet run --project tools/ReplayIntegrityProbe -c Debug
   ```
3. **انتظار:** در خروجی `CAP-R1 PASS` دیده شود. همان خط را بفرستید؛ اگر خطا دیدید، متن خطا را بفرستید. این تست بدون برد است و فایل‌های مصنوعی را در مسیر موقت اختصاصی می‌سازد.

این فرمان بخش واقعی Core مربوط به capture را اجرا می‌کند، نه کل self-test، UI/WPF یا برد. این محافظ فقط `FileBackend` را پوشش می‌دهد؛ فایل دارای loss یا seam را به‌جای پخش پیوسته رد می‌کند و پخش seam-aware هنوز ساخته نشده است. نبود گزارش loss اثبات lossless بودن نیست.

## CAP-G1 — metadata گسست آنالوگ v1 و صداقت نمایش (در صف؛ فقط هنگام درخواست کاربر)

این کارت به برد نیاز ندارد و فقط فایل‌های **مصنوعی** و تعامل Windows/WPF را می‌سنجد؛ آن را نشانهٔ capture بی‌نقص یا پذیرش فاز ندانید. از شاخهٔ مجاز استفاده کنید، commit واقعی را با `git rev-parse --short HEAD` ثبت کنید و هیچ فایل موجودی را پاک یا بازنویسی نکنید.

1. در Windows راه‌حل `OcsFFT_Solution/OcsFFT.sln` را Rebuild و از ریشه `dotnet run --project OcsFFT_Solution/tests/OcsFFT.Core.Tests -c Debug` را اجرا و `$LASTEXITCODE` را ثبت کنید. **انتظار:** build موفق و همهٔ تست‌ها از جمله `Analog capture gap metadata` بدون FAIL؛ کل واقعی `Passed/Failed` و هر بلوک FAILURES از خروجی همین اجرا ثبت شود، نه از عدد تاریخی.
2. اگر SDK ‏.NET 10 و Python آماده‌اند، از ریشهٔ checkout در PowerShell دستورات زیر را اجرا کنید؛ هر دستور باید exit صفر داشته باشد. **انتظار:** `7 fixtures written`، سپس `7/7` و `1440/1440` (۲۴۰ معتبر، ۱۲۰۰ ردشده؛ شامل حفظ ledger در projection تک‌کانالهٔ v1)، و `Scope handler extracted stub: 8 passed, 0 failed` و سپس `Ran 2 tests` / `OK` برای امنیت ابزارها. handler کنترل ساختگی است، نه WPF واقعی. اگر پیش‌نیازی موجود نیست، همین گام را انجام‌نشده گزارش کنید.
   ```powershell
   $out = Join-Path $env:TEMP ("enf-gap-" + [guid]::NewGuid().ToString("N"))
   dotnet run --project tools/CaptureGapProbe -p:EnableNet10=true -- $out
   if ($LASTEXITCODE -ne 0) { throw "C# fixture probe failed" }
   python tools/CaptureGapProbe/verify_python.py $out
   if ($LASTEXITCODE -ne 0) { throw "Python fixture probe failed" }
   python tools/CaptureGapProbe/check_parity.py
   if ($LASTEXITCODE -ne 0) { throw "parity probe failed" }
   python tools/CaptureGapProbe/check_scope_stub.py
   if ($LASTEXITCODE -ne 0) { throw "scope stub failed" }
   python tools/test_verification_safety.py -q
   if ($LASTEXITCODE -ne 0) { throw "verification safety tests failed" }
   ```
3. در Scope، `Open .enfcap…` را برای `$out\typed.enfcap` بزنید. **انتظار:** `INTERRUPTED`، عبارت `payload checksum verified` و `3 holes` با `6 samples missing`. سپس `$out\empty-truncated.enfcap` را باز کنید. **انتظار:** `Gap ledger incomplete`، `5 samples reported missing`، `no gap positions retained` و `ledger truncated`. سپس `$out\orphan-invalid.enfcap` را باز کنید. **انتظار:** `Could not open capture`؛ فایل نامعتبر نباید جای دادهٔ قبلی را بگیرد.
4. **اختیاری، حدود ۹۲ MiB فضای موقت:** با کد زیر سه فایل بزرگ در پوشهٔ تازه بسازید و در Scope باز کنید. `large-normal.enfcap` باید `payload checksum not verified` و `large-interrupted.enfcap` علاوه بر آن `INTERRUPTED` و `4,000,001` را نشان دهد. `large-damaged.enfcap` عمداً payload خراب دارد: مسیر lazy آن را بدون بررسی کل payload باز می‌کند و باید همچنان `payload checksum not verified` بگوید، نه اینکه سلامت آن را تأیید کند. این یک محدودیت عمدیِ مسیر header-only است، نه تست سلامت فایل.
   ```powershell
   $large = Join-Path $env:TEMP ("enf-gap-large-" + [guid]::NewGuid().ToString("N"))
   dotnet run --project tools/CaptureGapProbe -p:EnableNet10=true -- --large $large
   if ($LASTEXITCODE -ne 0) { throw "large fixture probe failed" }
   ```

نسخه، گام‌های واقعاً اجراشده و خروجی خطا/هشدار را نگه دارید. فقط در زمان درخواست کاربر این کارت ارائه شود. جزئیات سازگاری و محدودیت bridge در [`CAPTURE_GAP_LEDGER_2026-10-28.md`](CAPTURE_GAP_LEDGER_2026-10-28.md) است.

## S1P-F1 — خروجی مدل یک‌پورتی (در صف؛ فقط هنگام درخواست کاربر)

این کارت به برد نیاز ندارد و مدل مصنوعی، dialog و فایل را می‌سنجد؛ کالیبراسیون یا S21 را تأیید نمی‌کند. پیش از شروع commit جاری همین شاخه را با git ثبت و build Windows و self-test را اجرا کنید؛ **انتظار:** build موفق و بخش `One-port Touchstone from impedance` بدون FAIL. شمار کل فقط از خروجی واقعی خوانده شود.

1. در PowerShell مقدار `$f = Join-Path $env:TEMP 'S1P-F1-model-50.s1p'` و سپس `Test-Path -LiteralPath $f` را اجرا کنید. **انتظار:** `False`؛ اگر فایل موجود است نام جدید انتخاب و `$f` را همان‌طور تغییر دهید، هیچ فایل قبلی را حذف یا بازنویسی نکنید.
2. Impedance/LCR را باز و مدل `Resistor 100 Ω` با Fmin=`100`، Fmax=`20000` و Steps=`41` را اجرا کنید. فیلد `Port Z0(Ω)` را خالی بگذارید و `Save S11 .s1p…` بزنید، سپس مقدار `0` را امتحان کنید. **انتظار:** هر دو بار پیام نیاز به Z0 مثبت و متناهی؛ dialog فایل باز نشود.
3. Z0=`50` بگذارید و با نام `$f` ذخیره کنید. **انتظار:** پیام ذخیره و منشأ مدل؛ فایل بدون BOM و شامل `# Hz S RI R 50`، کامنت `simulated impedance model` و عدم تضمین کالیبراسیون است. در PowerShell دستورهای زیر را اجرا کنید؛ **انتظار:** به‌ترتیب `33,32,69`، عدد `41` و عدد `0`:
   ```powershell
   $b = [IO.File]::ReadAllBytes($f); ($b[0..2] -join ',')
   $rows = @(Get-Content -LiteralPath $f | Where-Object { $_ -and -not $_.StartsWith('!') -and -not $_.StartsWith('#') })
   $rows.Count
   $bad = @($rows | Where-Object { $v = $_ -split ' +'; $v.Count -ne 3 -or [math]::Abs([double]::Parse($v[1], [Globalization.CultureInfo]::InvariantCulture) - (1.0/3.0)) -gt 1e-14 -or [double]::Parse($v[2], [Globalization.CultureInfo]::InvariantCulture) -ne 0 }); $bad.Count
   ```
   فرکانس‌ها صعودی و ابتدا/انتها تقریباً `100` و `20000 Hz` هستند؛ Z=100 و Z0=50 باید S11≈`1/3 + j0` بدهد.
4. **بدون Run sweep تازه**، `R_ref` را `75` و انتخاب DUT را روی سخت‌افزار بگذارید، اما capture سخت‌افزاری را شروع نکنید. Z0 را `100` و نام فایل جدید دیگری را انتخاب کنید. **انتظار:** تمام S11ها صفر و منشأ فایل همچنان مدل است؛ انتخاب کنونی DUT یا تغییر Rref نتیجهٔ قبلی را بازبرچسب نمی‌زند.
5. `(Get-FileHash -Algorithm SHA256 -LiteralPath $f).Hash` را ثبت کنید؛ دوباره همان نام `$f` را برای ذخیره انتخاب کنید. **انتظار:** `S1P save failed` و hash بدون تغییر. هنگام خطای I/O ممکن است فایل جدیدِ ناقص باقی بماند؛ فایل ورودی یا قبلی را بازنویسی نکنید.

شرح دامنه، محدودیت و شواهد در [`TOUCHSTONE_S1P_2026-10-28.md`](TOUCHSTONE_S1P_2026-10-28.md)؛ تست مدل به معنی تأیید WPF سخت‌افزاری یا دستگاه نیست.

## LCR-D1 — تبدیل divider و مرز نزدیک مدار باز (در صف؛ فقط هنگام درخواست کاربر)

1. commit جاری همین شاخه را شناسایی و build Windows و self-test موجود را اجرا کنید. **انتظار:** build موفق و بخش `LCR divider transfer, conditioning and numeric range` بدون FAIL؛ تعداد کل را از خروجی واقعی بخوانید. این گام به برد نیاز ندارد.
2. اگر SDK ‏.NET 10 و Python آماده‌اند، در PowerShell از ریشهٔ checkout دستورهای `$out = Join-Path $env:TEMP ("lcr-" + [guid]::NewGuid().ToString("N") + ".csv")`، سپس `dotnet run --project tools/ImpedanceDividerProbe -p:EnableNet10=true -- $out` و `python tools/ImpedanceDividerProbe/compare_complex.py $out` را اجرا کنید. **انتظار:** `100000 complex-division comparisons passed`؛ خطای حداکثر `1e-11`. بدون پیش‌نیاز، گام انجام‌نشده است.
3. با همان پیش‌نیازها `$mag = Join-Path $env:TEMP ("lcr-mag-" + [guid]::NewGuid().ToString("N") + ".csv")`، سپس `dotnet run --project tools/ImpedanceDividerProbe -p:EnableNet10=true -- --magnitude $mag` و `python tools/ImpedanceDividerProbe/compare_magnitude.py $mag` را اجرا کنید. **انتظار:** `100000 magnitude-hypot comparisons passed`؛ خطای حداکثر `1e-14`. بدون پیش‌نیاز، گام انجام‌نشده است.
4. بدون برد، در پنجرهٔ Impedance/LCR گزینهٔ مدل `Resistor 100 Ω` و تنظیمات پیش‌فرض sweep را انتخاب و `Run sweep` بزنید. **انتظار:** جدول مدل در همهٔ نقاط `100 Ω` و فاز `0` را نشان دهد؛ این فقط regression مدل مصنوعی است، نه اجرای مسیر divider سخت‌افزاری.

رفتار مدار باز/short واقعی، دقت front-end، WPF مسیر خطای sweep سخت‌افزاری و Touchstone با این کارت تأیید نمی‌شوند. حد عددی نزدیک `H=1`، جزئیات failure و تمایز `Rref` از `Z0` در [`IMPEDANCE_DIVIDER_2026-10-28.md`](IMPEDANCE_DIVIDER_2026-10-28.md) است.

## ERES-F1 — میانگین بلوک فایل اسکوپ و CSV (در صف؛ فقط هنگام درخواست کاربر)

1. commit جاری همین شاخه را شناسایی و build Windows و self-test موجود را اجرا کنید. **انتظار:** build موفق و بخش `ERES offline block means and known discontinuities` بدون FAIL؛ تعداد کل فقط از خروجی واقعی خوانده شود. این کارت به برد نیاز ندارد.
2. در Oscilloscope، در `Files & info` با `Open .enfcap…` فایل `OcsFFT_Solution\src\OcsFFT.Core\SelfTest\GoldenCaptures\sine_1khz.enfcap` را باز کنید؛ `ERES opened file…` را بزنید. **انتظار:** نام فایل، `1,000 of 1,000` نمونه، `100000 S/s`، `RAW assumed, not verified` و `0 known interior seam` در پنجره دیده شود؛ فایل اصلی تغییر نکند.
3. `K=16 · +2.0 ideal bits` را انتخاب و Compute کنید. **انتظار:** `fs out=6250 S/s`، `centre/delay=7.5` نمونه، نسبت σ برابر `0.25`، بهرهٔ boxcar در Nyquist حدود `−3.91 dB`، `blocks=62`, `input runs=1`, `short=0`, `discarded tails=8`. نمودار run اول روی محور اندیس retained است؛ متن صریحاً می‌گوید بیت ایده‌آل، ENOB اندازه‌گیری‌شده نیست.
4. با نام **جدید** CSV ذخیره کنید. **انتظار:** ۶۲ سطر داده؛ ردیف اول `1,0,16,7.5,0.304629127035...` و آخرین بلوک `[976,992)` با مرکز `983.5` است؛ ۸ نمونهٔ انتهایی در دادهٔ خروجی نیستند. همان نام را دوباره انتخاب کنید؛ **انتظار:** `CSV save failed` و محتوای فایل قبلی بدون تغییر. هیچ‌گاه فایل ورودی را بازنویسی نکنید.
5. K را به `64` تغییر دهید. **انتظار:** نتیجه و ذخیرهٔ قبلی غیرفعال می‌شوند. Compute: **انتظار:** `blocks=15`, `discarded tails=40`, `fs out=1562.5 S/s`, `centre/delay=31.5` و `+3.0 bits (not ENOB)`. در `Output run` مقدار 2 وارد و `Show run` بزنید؛ **انتظار:** خطای بازهٔ `[1, 1]` و نمودار run معتبر تغییر نکند.

این کارت seam، Live، عملکرد برد یا پذیرش کامل فاز ۳.۳ را اثبات نمی‌کند؛ جزئیات عددی و محدودیت‌ها در [`ERES_2026-10-28.md`](ERES_2026-10-28.md) است.

## PSD-F1 — Welch فایل، gate و CSV (در صف؛ فقط هنگام درخواست کاربر)

1. commit جاری همین شاخه را با git شناسایی و build Windows و self-test موجود را اجرا کنید؛ **انتظار:** build موفق، بخش `Welch PSD (window, gate and known discontinuities)` بدون FAIL؛ تعداد کل را از اجرای واقعی بخوانید. این کارت نیازی به برد ندارد.
2. در FFT Analyzer با `Open .enfcap…` فایل `OcsFFT_Solution\src\OcsFFT.Core\SelfTest\GoldenCaptures\sine_1khz.enfcap` را باز کنید؛ Block N را `4096` و پنجرهٔ FFT را Hann انتخاب، سپس `Welch PSD…` را بزنید. **انتظار:** منبع فایل، `1,000 of 1,000` نمونه، `100000 S/s` و منشأ RAW فرضی نه تأییدشده دیده شود؛ فایل تغییر نکند.
3. در پنجرهٔ PSD، `Frame N=512`، overlap ‏50%، Hann، `Remove mean per frame` خاموش، gate ‏`0` تا `1000` را بگذارید و Compute بزنید. **انتظار:** `averages=2`, `runs=1`, `short=0`, `seams=0`, `unused=232`، `Δf≈195.313 Hz`, `ENBW≈292.969 Hz` و `ΣPSD·Δf≈0.244999 input-unit²`؛ بزرگ‌ترین bin نزدیک `976.5625 Hz` است، نه الزاماً دقیقاً 1 kHz. این fixture نمونهٔ ±0.7 دارد؛ واحد ولت را بدون دانستن منشأ آن تحمیل نکنید.
4. CSV را با نام **جدید** ذخیره کنید. **انتظار:** ردیف‌های metadata با `#`، ستون‌های `frequency_hz,psd_input_unit_squared_per_hz`، تعداد 257 bin کامل و مقدار bin ‏`976.5625 Hz` حدود `0.000820938`؛ CSV خطی و بدون floor نمودار است. دوباره همان نام را انتخاب کنید؛ **انتظار:** `CSV save failed` و فایل قبلی بدون تغییر بماند. هیچ‌وقت فایل منبع را بازنویسی نکنید.
5. gate را `0..256` با N=512 بگذارید و Compute بزنید. **انتظار:** خطای `No complete frame` و بدون CSV قابل ذخیره؛ سپس N=128 و همان gate: **انتظار:** `averages=3`, `unused=0`, `Δf=781.25 Hz`. تغییر تنظیمات باید نتیجه و امکان export قبلی را پاک کند. نبود seam گزارش‌شده اثبات پیوستگی فیزیکی نیست.

این کارت WPF/فایل است، نه پذیرش Live، time-gated FFT، ERES یا کل ۳.۳. حدود و آزمون مستقل در [`WELCH_PSD_2026-10-27.md`](WELCH_PSD_2026-10-27.md) آمده است.

## LA-H1 — پروفایل Port H و حفظ فایل عریض (در صف؛ فقط هنگام درخواست کاربر)

1. بعد از دریافت commit جدید همین شاخه، build Windows و self-test را با دستور کارت LA-A1 اجرا کنید. **انتظار:** build موفق و بخش `Logic Analyzer board profile and stored width` بدون FAIL؛ تعداد کل را فقط از اجرای واقعی بخوانید.
2. بدون برد، در Logic Analyzer `Counter 0..1023`، عمق ۱۰۰۰ و نرخ ۱ MS/s را Capture کنید. **انتظار:** فقط D0..D6 قابل انتخاب و استفاده‌اند؛ D7..D15 در chart، pin-map، تشخیص protocol، آمار و export فعال نمی‌شوند. خطوط غیرفعال نباید در word خروجی CSV یا timestamp تغییر VCD اثر بگذارند.
3. یک session **۱۶خطی موجود با بیت‌های بالاتر و در صورت وجود seam** را بدون بازنویسی فایل اصلی باز و با نام جدید ذخیره کنید. **انتظار:** خط‌های بالاتر در پروفایل STM32 قابل انتخاب نیستند، اما wordهای خام، عرض ۱۶، seam و تنظیم‌های ناشناخته در فایل جدید محفوظ‌اند. برای منشأ legacy/unknown، فیلتر قدیمی نباید کورکورانه دوباره اعمال شود. اگر چنین fixtureای در اختیار نیست، این گام را «انجام‌نشده» گزارش کنید.
4. در MSO منبع Demo را باز کنید و تنظیم خطوط و math operand را ببینید. **انتظار:** D7..D15 غیرفعال‌اند و نمی‌توانند نتیجهٔ math بسازند؛ اگر operand عریض از قبل در همین پنجره انتخاب شده و پروفایل تغییر کرده باشد، انتخاب در حافظه می‌ماند اما محاسبه برای ورودی غیرفعال متوقف می‌شود. این کارت WPF است، نه گواه رفتار برد.

## MSO-H1 — حفاظت فایل منبع و هشدار نمای مشتق‌شده (در صف؛ فقط هنگام درخواست کاربر)

1. در Windows یک `.enfcap` با حداقل یک seam و ترجیحاً دو گروه دیجیتال را در MSO باز کنید. **انتظار:** status صریحاً نمای aligned و نمایش‌ندادن gap را اعلام کند. اگر fixture در دسترس نیست این گام انجام‌نشده است؛ خود فایل را تغییر ندهید.
2. Save را بزنید و همان مسیر ورودی را انتخاب کنید؛ اگر Windows تأیید جایگزینی خواست، Yes بزنید. **انتظار:** سپس هشدار حفاظت فایل برنامه و هیچ بازنویسی. سپس یک مسیر متفاوت بدهید و در هشدار export گزینهٔ No را انتخاب کنید؛ **انتظار:** فایلی نوشته نشود.
3. دوباره مسیر متفاوت بدهید و Yes را انتخاب کنید. **انتظار:** خروجی فقط نمای aligned و فاقد seam/گروه‌های اضافی/برخی metadata است، نه نسخهٔ lossless؛ فایل اصلی بدون تغییر باقی بماند. نام و مسیر خروجی را جداگانه نگه دارید.

## LA-H2 — firmware و سخت‌افزار Port H (در صف؛ فقط هنگام درخواست کاربر)

1. فقط پس از build و flash آگاهانهٔ firmware جدید و ثبت نسخه، یک ورودی منطقی مجاز را به هرکدام از PH8، PH9 و PH11..PH15 وصل و تک‌به‌تک capture کنید. **انتظار:** به‌ترتیب D0..D6 دیده شوند؛ PH10 و Port D به LA اختصاص نیابند و D7..D15 فعال نشوند.
2. اگر ابزار ارسال فرمان مستقیم در دسترس است، گروه D، گروه H+D، trigger روی D7 و mask صریح D7 را درخواست کنید. **انتظار:** firmware آنها را قبل از ARM با خطای پارامتر رد کند؛ گروه H معتبر باشد. اجرای موفق شبیه‌ساز به‌تنهایی این گام را پاس نمی‌کند.

## CAN-M1 — multiplex ساده در Windows/WPF (پاس به گزارش کاربر، ۲۰۲۶-۱۰-۲۷)

کاربر این کارت را پاس گزارش کرد؛ snapshot دقیق این اجرای تعاملی در گزارش تعیین نشده است. این نتیجه پذیرش CAN-FD، live watch یا باس واقعی نیست.

1. پس از انتقال commitهای همین شاخه و اجرای build کارت LA-A1، در CAN Analyzer روی **Load DBC…** فایل `docs\fixtures\simple_mux.dbc` را باز کنید. **انتظار:** `1 message(s) · 4 signal(s)` و پیام `SimpleMux` با ID `0x00000010`.
2. در `id` مقدار `0x10` و در `data (hex)` مقدار `01 2A 4D` وارد کنید و **Decode** بزنید. **انتظار:** دقیقاً `First=42` با label `forty-two`، `Common=77` و `Mode=1`؛ هیچ `Second` نباشد.
3. داده را به `02 2A 4D` تغییر دهید و **Decode** بزنید. **انتظار:** دقیقاً `Second=42`، `Common=77` و `Mode=2`، بدون `First`. سپس `03 2A 4D`: **انتظار:** فقط `Common=77` و `Mode=3`، بدون هر دو شاخه.
4. با **Load log…** فایل `docs\fixtures\simple_mux_log.txt` را باز کنید. **انتظار:** `3 ok · 0 unknown · 0 skipped` و هر سطر فقط شاخهٔ صحیح خود را داشته باشد؛ **Build event timeline** باید `3 event(s) · 3 decode · 0 error` بدهد. این کارت به سخت‌افزار نیاز ندارد و به‌تنهایی پذیرش فاز ۴ نیست.

## کارت‌های LA-A1 تا LA-A8 — صف بررسی؛ LA-A5-S به گزارش کاربر پاس شده است

**پیش‌شرط مشترک:** پیش از اجرای کارت build، وضعیت commit/push شاخهٔ نشست و اثرانگشت فایل‌ها را بررسی کنید؛ تغییراتی که هنوز push نشده‌اند با `git pull` منتقل نمی‌شوند. کارت‌ها صف‌اند، نه درخواست انجام فوری. نتیجهٔ هر اختلاف: شمارهٔ کارت/گام و مقدار واقعی. هیچ‌یک اثبات خودکار سلامت برد نیست.

### LA-A1 — build و self-test (بخشی گزارش شد، جزئیات runner باز)

کاربر build دو target در Windows و Core self-test برابر 3707/0 را گزارش کرده است؛ این قطعه به‌تنهایی مشخص نمی‌کند self-test از کدام runner/TFM و با چه scope اجرا شده یا جمع نهایی console suite چه بوده است. گام‌های زیر نسخهٔ کامل کارت تاریخی‌اند، نه درخواست فوری تکرار build.

1. در PowerShell از ریشهٔ checkout ویندوز، `git status --short --branch` و سپس `Select-String -Path OcsFFT_Solution\src\OcsFFT.Core\SelfTest\SelfTestCases.cs -Pattern "LA audit: early CS assertion"` را اجرا کنید. **انتظار:** عبارت تست در checkout دیده شود؛ اگر نه، نسخه هنوز منتقل نشده است و ادامه ندهید.
2. در VS2022 فایل `OcsFFT_Solution\OcsFFT.sln` را باز و **Rebuild Solution** کنید. **انتظار:** build موفق؛ در صورت خطا، نخستین خط خطا از پنجرهٔ Output و نام پروژه را گزارش کنید.
3. از ریشهٔ همان checkout اجرا کنید: `cd OcsFFT_Solution` و بعد `.\tests\run-tests.bat`. **انتظار:** `Failed: 0`؛ تعداد `Passed` را از خروجی واقعی بخوانید. اگر شکست وجود داشت فقط بلوک نهایی `FAILURES` را بفرستید؛ عدد 3489/1 انتظار این نسخه نیست.

### LA-A2 — فرکانس و راهنمای SPI با منبع شناخته‌شده

**دامنهٔ کنونی:** بررسی مشکل SPI فرکانس بالا طبق دستور کاربر به ایجنت‌های دیگر واگذار شده و در این نشست مانع پیشروی نیست؛ این کارت برای زمان دریافت گزارش آنها باقی می‌ماند.

1. در پنل lane، همهٔ عرض‌های glitch را با گزینهٔ پاک‌کردن فیلتر روی `0 µs` قرار دهید. یک ساعت 600 kHz از منبع قابل‌مقایسه را با نرخ 10 MS/s بگیرید. **انتظار:** در نمونه‌برداری گسسته دوره‌های 16 یا 17 نمونه دیده می‌شوند؛ اگر سه دورهٔ متوالی 16/17/17 بودند میانگین آنها 600 kHz است، در حالی که تک‌دوره‌ها 625 و حدود 588.235 kHz هستند. readout و نرخ واقعی capture را ثبت کنید؛ خطای منبع/جیتِر را هم در نظر بگیرید.
2. روی سیگنال SPI معلوم، SCLK=250 kHz، mode 0، CS فعال‌پایین، 8 بیت و MSB-first، به‌ترتیب 1، 2، 5 و 10 MS/s capture بگیرید. laneهای SCLK/MOSI/MISO/CS و مقادیر ارسالی را ثابت نگه دارید؛ در صورت امکان CS را ابتدا idle و سپس assertion آن را در خود capture ثبت کنید. **انتظار ایده‌آل:** wordها با منبع برابرند؛ نمونهٔ مصنوعی `MOSI=0xA5`, `MISO=0x3C` در هر چهار نرخ این رفتار را در Core دارد، ولی نتیجهٔ برد هنوز باز است. شروع با CS فعال یا نبود CS باید هشدار ابهام alignment بدهد، نه تضمین درستی word نخست. نرخ درخواست‌شده، نرخ echoشده، نتیجه و dropهای گزارش‌شده را برای هر capture ثبت کنید.
3. `Word spans`, `Dashed bit grid`, `0/1 bit values` را جداگانه روشن/خاموش و روی هر lane مربوط zoom کنید. **انتظار:** فقط مؤلفهٔ همان گزینه تغییر کند؛ word روی lane و instance درست بماند. در CPHA=0 اگر لبهٔ launch پیش از بیت اول دیده نشده، guide بیت نخست حذف و هشدار داده می‌شود؛ با آخرین لبهٔ لازمِ مشاهده‌شده، بیت‌های بعدی به لبه‌های واقعی متصل‌اند. label ممکن است در zoom دور پنهان شود.
4. اگر امکان تنظیم زمان CS وجود دارد، یک‌بار CS را خیلی زود پیش از نخستین SCLK فعال کنید و یک‌بار پس از آخرین SCLK با مکث آزاد کنید. **انتظار:** آغاز/پایان cell حدسی تا CS کشیده نشود؛ دیکد word با منبع مقایسه شود. در CPHA=1 نیز انتهای نامشهودِ بیت آخر نباید extrapolate شود.

### LA-A3 — ACK و پایان capture در I²C

1. با منبع I²C معلوم، یک byte آدرس و ACK را ثبت و تنظیم SCL/SDA را همان laneهای سیم‌کشی‌شده بگذارید. capture را طوری متوقف کنید که لبهٔ صعودی ساعت ACK ثبت شده ولی لبهٔ نزولی بعد از آن ثبت نشده باشد. **انتظار:** ردیف byte هنوز مطابق دادهٔ دیده‌شده می‌آید، ولی guide کامل ACK ساخته نمی‌شود و هشدار حذف guide دیده می‌شود.
2. در capture جدا، پس از ACK یک STOP معتبر هنگام SCL بالا و سپس یک تراکنش جدید با ساعت مجزا ایجاد کنید. **انتظار:** guide ACK قبلی تا ساعت تراکنش جدید کشیده نشود. در Live دارای seam گزارش‌شده انتظار محافظ استخراج I²C/SMBus و هشدار گسست هست؛ این کارت همهٔ حالت‌های seam یا کیفیت برد را اثبات نمی‌کند.

### LA-A4 — Live، فیلتر و گزارش drop

1. با یک سیگنال تکرارشونده و فیلتر همهٔ laneها `0 µs`، Live را شروع کنید؛ مقدار `request`, `timer`, `host RX`, `stream drops` و `ring evicted` را ثبت کنید. **انتظار:** وضعیت، حالت DMA را نشان دهد نه تضمین «بدون افت»؛ شمارندهٔ صفر فقط عدد گزارش‌شده است.
2. یک فیلتر glitch معلوم را فقط روی lane مربوط روشن کنید و بعد خاموش کنید. **انتظار:** تصویر و دیکد هر دو از همان نوع فیلتر استفاده کنند؛ برای قضاوت روی یک لبه، محدودیت snapshotهای ناهم‌زمان را ثبت کنید و تطابق تیک‌به‌تیک فرض نکنید.
3. فقط اگر drop گزارش‌شده واقعاً رخ داد، حالت stream و شمارنده‌ها، پیام و تصویر را نگه دارید. **انتظار در push:** Live با پیام توقف می‌ایستد و payload آسیب‌دیده را نمی‌پذیرد؛ در صورت وجود، دادهٔ پیشین freeze می‌شود. **انتظار در poll:** مرز گزارش‌شده ثبت می‌شود و SPI نباید از روی آن word واحد بسازد؛ UART/Modbus با context موجود منتظر idle کافی می‌مانند. نبود context، وقوع یا عدم‌وقوع drop بدون گزارش و ذخیرهٔ seam در `.enfla` از این تست ثابت نمی‌شوند.

### LA-A5-S — round-trip مصنوعی session بدون برد (پاس به گزارش کاربر، ۲۰۲۶-۱۰-۲۷)

این پاس، گزارش کاربر است؛ snapshot دقیق اجرای او مشخص نشده و این کارت نه تست برد است و نه تست تغییرات بعدی پروفایل Port H.

این تست نمونهٔ مصنوعی، فیلتر و نرخ ثبت‌شده را در UI می‌سنجد، نه سخت‌افزار یا نگهداری seam واقعی. برای تست نیاز به pull یا build دوباره پس از همان snapshot نیست.

1. در Logic Analyzer با **⚙ Capture** پنل را باز کنید، trigger و Live را خاموش بگذارید، `Source = Counter 0..1023`، عمق `1,000` و نرخ `1 MS/s` انتخاب کنید و **Capture** بزنید. **انتظار:** 1,000 نمونهٔ مصنوعی در 1 MS/s و موج شمارنده؛ D1 فعال باشد.
2. **Glitch: Off** یا **⚙ Decoders → PH/PD Glitch & Pins** را باز کنید. در ردیف D1 عرض فیلتر را `2` µs بگذارید. **انتظار:** D1 هنوز **499 edges** دارد، چون هر سطح این counter دو نمونه است و عرض آستانه هم دو نمونه است.
3. با **Save session…** در خارج از مخزن، با نام جدیدی مانند `LA-A5-counter.enfla` ذخیره کنید؛ فایل موجود `la-session.enfla` را بازنویسی نکنید. **انتظار:** پیام `Session saved` از 1,000 `unfiltered input samples` و `0 gap boundary/boundaries` نام ببرد.
4. `Source = Walking one`، نرخ `2 MS/s` و عمق `1,000` انتخاب و **Capture** کنید. **انتظار:** الگوی تازه با A متفاوت باشد.
5. با **Open session…** فایل مرحلهٔ 3 را باز کنید. **انتظار:** الگوی A، نرخ ثبت‌شدهٔ **1000000 Hz** در پیام `Session loaded`، فیلتر D1=`2` و شمار **499 edges** برگردند. انتخابگر نرخِ capture بعدی می‌تواند همچنان `2 MS/s` بماند؛ نرخ رکورد را از پیام loaded بخوانید.
6. بدون گرفتن capture جدید، فیلتر D1 را `3` µs و سپس `0` کنید. **انتظار:** شمار D1 به **0 edges** و سپس به **499 edges** بازگردد؛ پیام بازنشر نرخ رکورد **1 MS/s** را نام ببرد، نه دادهٔ B را. اختلاف را با شمارهٔ گام و تصویر/پیام ثبت کنید.

**نکتهٔ شناخته‌شده از بازبینی منبع، نه مشاهدهٔ WPF:** tooltipهای `Save/Open session` در snapshot `d32cd0a` هنوز متن قدیمی «gap ذخیره/بازیابی نمی‌شود» دارند و باید اصلاح شوند؛ به‌جای آنها پیام پس از ذخیره/بازکردن ملاک این کارت است. متن خلاصهٔ فیلتر در پنل Lanes نیز ممکن است هنگام بازکردن رکورد با نرخ متفاوت، نرخ تنظیم capture بعدی را نام ببرد؛ خود تأثیر فیلتر و شمار لبه را بررسی کنید. هیچ‌یک از این دو مشاهدهٔ کد، نتیجهٔ اجرای UI نیست.

### LA-A5 — ذخیره/بازکردن session و provenance (پیاده‌سازی شده؛ WPF باز)

1. در Logic Analyzer منبع A با شکل قابل‌شناسایی بگیرید و نرخ A و فیلتر را ثبت کنید. حداقل یک بار با فیلتر غیرصفر `Save session…` بزنید؛ سپس capture متفاوت B با نرخ متفاوت بگیرید.
2. با `Open session…` فایل A را باز کنید. **انتظار:** شکل A، نرخ A، فهرست laneها و تنظیمات مربوط بازگردند. فیلتر همان lane را تغییر دهید. **انتظار:** بازنشر از دادهٔ A و با نرخ A انجام شود، نه داده/نرخ B. اگر A از نسخهٔ جدید و raw-unfiltered بوده، خاموش‌کردن فیلتر می‌تواند نمونهٔ اصلی آن را دوباره نشان دهد؛ برای فایل v1 قدیمی با منشأ نامعلوم چنین تضمینی وجود ندارد.
3. A را دوباره ذخیره و باز کنید. **انتظار:** نرخ، داده، عرض lane و تنظیمات پایدار بمانند؛ اگر در خود A یک مرز گسست شناخته‌شده وجود دارد، نشانگر آن نیز پس از بازکردن بماند. صرفاً برای این تست لازم نیست افت واقعی ایجاد شود؛ فایل قدیمی‌ای که پیش‌تر seam را از دست داده، قابل بازیابی خودکار نیست.
4. روی `Record CSV…` و `VCD…` مکث و یکی را ذخیره کنید. **انتظار:** tooltip/پیام می‌گویند خروجی ممکن است فیلتر شده باشد و marker گسست یا مدت دادهٔ گمشده را حفظ نمی‌کند. `.enfla` نسخهٔ جدید حامل seam و منشأ شناخته‌شده است؛ CSV/VCD جایگزین بی‌اتلاف آن نیستند.
5. برای هر اختلاف، شمارهٔ گام، نرخ‌های A/B، نوع فایل قدیم/جدید و تنظیم فیلتر را همراه تصویر ثبت کنید. این کارت تا اجرای Windows/WPF باز است.

### LA-A6 — تریگر و سیاست توقف روی افت (باز؛ پس از LA-A1)

1. منبع capture را روی برد و D0 را فعال بگذارید؛ با منبع منطقی سازگار با ورودی برد، D0 را ثابت در سطح low نگه دارید و یک capture قبلی قابل‌شناسایی بگیرید. `⚙ Trig Setup` را باز و `trigger` را روشن کنید؛ همهٔ خط‌ها را `X` و فقط D0 را `↑` (Rising)، `pre` را 16 نمونه، `wait` را `1 s` و `mode` را `Normal` بگذارید. Capture را بزنید. **انتظار در stream:** پس از timeout پیام نبود تریگر و حفظ capture قبلی. **انتظار در firmware فاقد فرمان stream (`StBadCmd`):** پیام نبود تریگر در یک `finite snapshot`، نه ادعای انتظار پیوسته یا timeout.
2. بدون تغییر سیگنال، حالت را `Auto` کنید و Capture بزنید. **انتظار:** رکورد untriggered/free-run و marker تریگر حذف شود؛ اگر fallback فعال است متن finite snapshot دیده شود.
3. همان D0 را با منبع دارای لبهٔ Rising معلوم تغییر دهید و دوباره `Normal` را اجرا کنید. **انتظار:** marker روی لبهٔ مشاهده‌شده باشد و تعداد pre واقعاً موجود کنار آن خوانده شود؛ اگر fallback snapshot کوتاه‌تر از post درخواستی است، پیام کوتاه‌بودن را ثبت کنید. نوع firmware، نرخ echo و تصویر/تنظیمات را همراه نتیجه نگه دارید.
4. نیازی به ایجاد عمدی اختلال نیست. اگر در push واقعاً loss/خطای sequence یا صف گزارش شد، **انتظار:** Capture ناقص رد شود؛ Live در صورت وجود دادهٔ قبلی آن را freeze کند و payload آسیب‌دیده را نپذیرد. در poll، drop پیش از تریگر تاریخچهٔ قبل را پاک و drop پس از تریگر window را رد می‌کند. نبود loss گزارش‌شده دلیل نبود loss نیست.

### LA-A7 — راهنمای مستقل هر decoder و حدود آن (باز؛ پس از LA-A1)

1. یک capture معلوم بگیرید؛ دو instance مجزا بسازید، مثلاً SPI روی laneهای خودش و UART روی lane دیگر. در صفحهٔ SPI فقط `Word spans` را خاموش کنید. **انتظار:** wordهای SPI پنهان شوند، اما تنظیم‌ها و wordهای UART تغییر نکنند؛ جدول decode تغییر نکند.
2. در SPI به‌ترتیب `Dashed bit grid` و `0/1 bit values` را مستقل خاموش/روشن کنید؛ سپس به صفحهٔ UART بروید و گزینه‌های آن را متفاوت بگذارید. **انتظار:** خط‌چین و مقدار فقط برای instance انتخاب‌شده تغییر کنند؛ در zoom دور ممکن است label یا برخی bandها برای محدودیت نمایش پنهان شوند.
3. session را ذخیره و باز کنید و هر دو صفحه را بررسی کنید. **انتظار:** هر سه گزینه برای هر instance همان مقدار ذخیره‌شده را داشته باشد؛ یک session قدیمیِ بدون این کلیدها باید پیش‌فرض روشن داشته باشد. محدودیت منشأ فایل قدیمی و نیاز به تأیید WPF در LA-A5 همچنان برقرار است.
4. در صورت دسترسی به I²S یا PS/2 معلوم، bit guide را با clock مشاهده‌شده مقایسه کنید. **انتظار:** I²S با لبه‌های clock محدود می‌شود؛ PS/2 بازه‌های clock را نمایش می‌دهد، نه تضمین پایداری سطح data در کل بازه، و cell شروع را عمداً حذف می‌کند. اگر مرز دیده نشده یا seam وجود دارد نباید cell حدسی کشیده شود. ردیف دیکد پس از seam هنوز نیازمند بررسی مستقل است.
5. یک decoder دیگر، مثلاً CAN یا Manchester، انتخاب کنید. **انتظار:** UI آن را word/frame-only معرفی کند؛ بیت‌ها با تقسیم حدسی word ساخته نشوند. اگر پیام سقف producer آمد، بزرگ‌نمایی به‌تنهایی cellهای حذف‌شده را برنمی‌گرداند؛ capture کوتاه‌تر بگیرید.

### LA-A8 — اتصال دیرهنگام (regression اختیاری؛ پس از LA-A1)

کاربر گزارش کرده الزام اتصال برد پیش از اجرای برنامه برطرف شده است؛ این گزارش به‌عنوان تصمیم جاری پذیرفته می‌شود و این کارت صرفاً regression اختیاریِ جزئیات قطع/وصل و ایمنی است، نه مانع ادامهٔ کار.

**ایمنی:** مدار قدرت و موتور را غیرفعال/ایمن کنید. بازکردن session شامل فرمان‌های STOP و SET_NET است؛ اتصال خودکار عملی کاملاً بی‌اثر نیست. هیچ PWM، Live یا Capture نباید خودکار آغاز شود. تغییر COM یک session فعال را قطع نمی‌کند.

1. برنامه را وقتی برد خاموش/جداست باز کنید؛ Digital Output و Logic Analyzer را باز بگذارید. نام COM برد را از Windows Device Manager پس از اتصال بخوانید، در `Board COM` وارد و `Use port` کنید؛ این COM با پورت terminal مستقل است. **انتظار:** پیش از اتصال، rack فقط assumed/preview و Apply قفل باشد؛ هیچ خروجی اعمال نشود.
2. برد را روشن/وصل و شبکهٔ آن را آماده کنید؛ برای retry خودکار تا حدود ۱۰ ثانیه منتظر بمانید یا `Refresh board`/`Connect board` را بزنید. **انتظار:** همان session مشترک و descriptor واقعی در هر دو پنجره شناخته شوند؛ output و capture همچنان متوقف باشند. اگر session در وضعیت Faulted است، retry صریح لازم است؛ نبود تشخیص فوری قطع فیزیکی را یادداشت کنید.
3. پیش از اتصال یک duty، frequency و dead-time مشخص در rack وارد کنید؛ بعد از اتصال و در صورت descriptor یکسان آنها را بخوانید. **انتظار:** کنترل‌ها و مقادیر حفظ شوند؛ گزینهٔ live-slider پس از تعویض session خودکار مسلح نشود. اگر descriptor فرق دارد، پیام بازسازی را بخوانید و mapping موتور/encoder و ردیف‌های ازدست‌رفته را پیش از هر Apply بررسی کنید.
4. فقط پس از کنترل سیم‌کشی، یک Apply و یک Capture مجزا را عمداً اجرا کنید. **انتظار:** هر کدام فقط با فرمان کاربر و روی برد متصل انجام شوند. پنجره‌ها را هنگام اتصال در حال انجام ببندید؛ **انتظار:** callback تأخیری پنجرهٔ بسته را به‌روزرسانی نکند. سپس سناریوی بردِ روشن پیش از اجرای برنامه را نیز مقایسه کنید.

**نکتهٔ firmware:** اصلاح `firmware/enf/enf_stm32_port.c` در host stub تست شده، اما ARM build/flash و رفتار برد هنوز انجام نشده است. تا زمان build و فلشِ توافق‌شده، آن را رفع‌شده روی برد موجود ندانید؛ حتی پس از فلش هم host به‌طور محافظه‌کارانه push را در drop متوقف می‌کند.

**تفسیر گسست:** UART/Modbus پس از seam ممکن است تا یک frame-time idle-high، دادهٔ معتبر را عمداً کنار بگذارند؛ LIN به BREAK دیده‌شده نیاز دارد. هشدار سایر decoderها به معنی محافظت از ردیف‌های آنها نیست. جست‌وجوی تک‌گروه دیجیتال فقط seamهای موجود در حافظه را رعایت می‌کند؛ `.enfla` و `.enfcap` آنها را ذخیره نمی‌کنند.

**گزارش فنی و محدودیت‌ها:** [`LOGIC_ANALYZER_AUDIT_2026-10-27.md`](LOGIC_ANALYZER_AUDIT_2026-10-27.md).

## R193/R194 — پذیرش پیشین Logic Analyzer (تاریخی؛ با کارت‌های بالا جایگزین شده است)

1. در VS2022، شاخهٔ فعال را pull و `OcsFFT_Solution/OcsFFT.sln` را Rebuild کنید؛ سپس full self-test را اجرا و تعداد واقعی پاس/شکست را بفرستید. اگر شکست هست فقط بلوک پایانی `FAILURES` را بفرستید.
2. UI: سه گزینهٔ `Word spans`, `Dashed bit grid`, `0/1 bit values` را جداگانه toggle کنید؛ بررسی کنید wordها به decoder instance و lane نگاشت‌شده متصل بمانند.
3. با fixture/capture معتبر، SPI/UART/I2C (و در صورت امکان LIN/Modbus/SMBus) را zoom کنید؛ تأیید کنید مرزها از timing پروتکل می‌آیند و labelها با bit order، value و ACK/NACK تطبیق دارند. decoder بدون مرز معتبر باید word span داشته باشد، نه تقسیم حدسی.
4. فرکانس 600 kHz در 10 MS/s: اگر دوره‌ها 16/17/17 sample باشند، average سه‌دوره‌ای 600 kHz است؛ period منفرد 625 kHz یا حدود 588.235 kHz ممکن است. عدد UI و sample rate را گزارش کنید؛ این محاسبه به‌تنهایی capture سخت‌افزاری را تأیید نمی‌کند.
5. اگر SPI سخت‌افزار هنوز مشکل دارد، ضمیمهٔ raw capture و نرخ نمونه‌برداری، SCLK، CPOL/CPHA، CS polarity، word bits و mapping هر pin/lane را بفرستید. telemetry/mirror را مدرک نبودن loss ندانید.

**ارجاع:** دستورهای گام‌به‌گام در [`MANUAL_TESTS.md`](MANUAL_TESTS.md)؛ شرح commitها، محدودهٔ پوشش bit cells و prompt ایجنت بعدی در [`NEXT_AGENT_HANDOFF_2026-10-27.md`](NEXT_AGENT_HANDOFF_2026-10-27.md).

## R103 — جریان یکپارچهٔ I²C + دیوار baseline صفر (استمپ R282.204)

1. **بیلد** ‏(‏Release، net10.0-windows، هر دو TTM شامل App): سبز — فقط هشدارهای
   شناخته‌شده: ‏`SYSLIB0051` ‏Codec.cs:21؛ ‏`CA1416` ‏(‏HostIdentity×5/PortEnumerator×6).
2. **بنچ بدون DLL:** ‏۳۲۱۰ گذرانده / ‏۰ شکست؛ **با DLL:** ‏۳۲۱۱.
3. **جست‌وجوی پروتکل از مرز آدرس→دادهٔ I²C:** کپچر I²C دیکد → الگوی `50 01 42`
   (آدرس + دو داده) → باید ۱ تطبیق بیاید (قبل: ۰). الگوی عبوری از خلأ بزرگ بین دو
   تراکنش دور → نباید تطبیق بیاید.
4. **جدول دیکد پایدار:** دیکد SPI تمام‌دوبلکس → ردیف‌های هم‌زمان (MOSI/MISO) همیشه
   به همان ترتیب؛ با refresh هم همان.

## R104 — زمان‌بندی/گزینه‌های دیکدر (استمپ R282.205)

1. **بیلد:** سبز با همان هشدارهای شناخته‌شدهٔ بالا.
2. **بنچ بدون DLL:** ‏۳۲۱۷ گذرانده / ‏۰ شکست؛ **با DLL:** ‏۳۲۱۸.
3. **پنل SPI — دو گزینهٔ جدید:** ‏«CS» ‏(‏active-low/active-high) و «word bits» ‏(‏1..32)؛
   مقدار 0 یا 33 در word bits → خطای گزینه پیش از دیکد؛ ذخیره/بازکردن جلسه → گزینه‌ها
   per-instance می‌مانند (کپی نمونه هم می‌برد).
4. **CS-abort بدون ساعت:** کپچر SPI که وسط بایت CS بالا می‌رود «بدون لبهٔ ساعت» و
   برمی‌گردد → بایت بعدی باید تمیز دیکد شود (نه یک ردیف مخلوط).
5. **هشدار CPOL:** سیم CPOL برعکس دیکد شود → ردیف جدول همچنان می‌آید و در خلاصهٔ
   decode-all پیام «(!) SPI: SCLK idles … while CPOL=… — set CPOL=…» دیده شود؛
   CPOL درست → بی‌صدا.
6. **CAN FD نرخ کسری:** نمونهٔ ‏500k arb / ‏5M data روی 12 ‏MS/s → فریم باید کامل و
   CRC-OK دیکد شود (قبل از R104 دِسینک می‌شد).
7. **Modbus RTU سریع:** فریم 100 kbaud با مکث ~500µs بین دو بایت → باید «یک» فریم
   بماند (قبل: خرد می‌شد و CRC خطا می‌داد).

## R105 — سطح دیکد I²C/UART (استمپ R282.206)

1. **بیلد:** سبز با همان هشدارهای شناخته‌شده.
2. **بنچ بدون DLL:** ‏۳۲۲۰ گذرانده / ‏۰ شکست؛ **با DLL:** ‏۳۲۲۱.
3. **جدول I²C:** ردیف‌های START/RESTART/STOP (span یک‌نمونه‌ای، روی
   SDA) به‌صورت زمانی در جدول و نشانگر روی موج دیده شوند؛ ترتیب
   ردیف‌های بایتی پیش از قبل.
4. **جست‌وجوی پروتکل I²C:** فهرست Source ها حالا i2c + i2c-start +
   i2c-stop دارد؛ الگوهای بایتی فقط روی جریان «i2c» تطبیق می‌خورند
   (رفتار قبلی حفظ شده).
5. **BREAK:** یک کپچر UART با خط نگه‌داشته‌شده در پایین (≥ یک فریم) →
   ردیف «BREAK» (نه «0x00 — framing error»).
6. **نویز UART:** اگر کپچر نویزی داری، بایت‌های حساس به گلیچ حالا
   باید مقاوم‌تر دیکد شوند (رأی اکثریت).

## R106 — اکتساب/جلسه/کارایی LA (استمپ R282.207)

1. **بیلد:** سبز با همان هشدارهای شناخته‌شده.
2. **بنچ بدون DLL:** ‏۳۲۲۳ گذرانده / ‏۰ شکست؛ **با DLL:** ‏۳۲۲۴.
3. **جلسهٔ کامل LA:** چند نمونهٔ دیکدر بساز (مثلاً SPI با word bits=16 و
   cs-polarity=high + UART با parity=odd + LIN با checksum=enhanced)،
   متفاوت انتخاب کن، جلسه ذخیره کن (`Save session`)، باز کن → «همهٔ»
   نمونه‌ها با پین‌ها و گزینه‌های خودشان برگردند و همان نمونهٔ انتخابی
   در ادیتور باشد. فایل جلسهٔ قدیمی (قبل از این راند) هم باید مثل قبل
   باز شود.
4. **پیش‌تریگر:** جعبهٔ «pre» کنار تریگر الگو را مثلاً ۵۰ بگذار و کپچر
   بگیر → متن تریگر باید «trigger @ sample X (in-window 50) · pre 50»
   بگوید و نمونه‌های قبل از تطبیق در شکل موج باشند؛ pre=0 → شکل قدیم.
5. **مارکرها:** کش لبه — جابه‌جایی سریع A/B روی کپچر بزرگ نباید لگ
   محسوس بدهد (قبلاً هر حرکت Edges را از نو می‌ساخت).
6. **اکتساب تریگرشدهٔ دیجیتال (پنجرهٔ Digital Scope/Suite اگر در دسترس):**
   رفتار مثل قبل (کارت‌های chunk-invariance و دُم صادق در بنچ پین‌اند).

## R107 — خوشهٔ ریاضی/DSP (استمپ R282.208)

1. **بیلد:** سبز با همان هشدارهای شناخته‌شده.
2. **بنچ بدون DLL:** ‏۳۲۲۷ گذرانده / ‏۰ شکست؛ **با DLL:** ‏۳۲۲۸.
3. **پنل DAC/Clock (اگر در دسترس):** هدف ۱۰ Hz مثل قبل ‏N=64, ‏PSC=599,
   ‏ARR=624, ‏d=375000 می‌دهد — حالا بی‌درنگ (اسکن با اولین طرح exact
   می‌شکند؛ کش فاکتور دنبالهٔ بزرگ-N را می‌خورد). LSB گزارش‌شده =
   span/4095 (گام واقعی کدها، نه ۴۰۹۶).
4. **کانال ریاضی:** فرمول `sign(0/0)` دیگر کانال را نمی‌کشد — NaN
   پخش می‌شود و قانون finite-hold خودش کارش را می‌کند؛
   `sign(-3)+sign(2)+sign(0)` = ‏۰. فرمول با ~۴۰ پرانتز تودرتو هنوز
   محاسبه می‌شود؛ بمب ۱۰۰۰پرانتزی پیام خطای تمیز می‌دهد (نه کرش).
   نرخ GC روی کانال‌های تابع‌دار باید محسوس پایین بیاید (بافر per-node
   به‌جای تخصیص هر فراخوانی).
5. **همبستگی (MeasurementMath):** دو سیگنال بی‌ربطِ با آفست DC مشترک
   دیگر «تطبیق ~۱٫۰ در lag صفر» نمی‌دهند (حذف میانگین؛ شکل Pearson)؛
   جفت واقعاً هم‌راستا با تأخیر، قله را در lag درست با کنتراست می‌گیرد؛
   مقدار قلهٔ کپی تأخیری = همان فرمول Pearson فیکسچر.
6. **طراح FIR (پنل فیلتر):** طراحی LowPass با تپ فرد ‏(‏۱۱/۲۱/۱۰۱) و
   پنجرهٔ Hamming — ضریب‌ها آینه‌ای دقیق و تأخیر گروه دقیقاً
   ‏(taps−1)/2 ‏(‏۵٫۰۰ در ۱۱ تپ؛ قبلاً ۵٫۲۴). فیلترهای زوج-تپ اگر
   جایی در UI پشتیبانی می‌شوند، مثل قبل کار می‌کنند (پنجرهٔ متقارن
   تعریفش را دارد).

## R108 — نمای عمیق صادق + Script Lab صادق (استمپ R282.209)

1. **بیلد:** سبز با همان هشدارهای شناخته‌شده.
2. **بنچ بدون DLL:** ‏۳۲۲۹ گذرانده / ‏۰ شکست؛ **با DLL:** ‏۳۲۳۰.
   (کارت دفتر اسمبلی فقط روی بیلد net472 می‌گذرد — خانوادهٔ flag-off
   یِ B38؛ روی بنچ net10 شمرده نمی‌شود.)
3. **فایل عمیق (بزرگ‌تر از ۴M نمونه):** باز کردن → نمای «preview:
   1 of every N (aliased)» فوراً می‌آید و پس از یک گذر پس‌زمینه‌ای
   «full view: true extremes (checksum-verified)» جایش را می‌گیرد؛
   spikeهای بین نقاط شبکه دیگر ناپدید نیستند و اندازه‌گیری‌های
   ‏(Vpp و…) روی مقادیر واقعی می‌نشینند. رندر مجدد ‏(‏V/div) از کش
   فوری servir می‌شود. فایل آسیب‌دیده (بایت چرخیده): پیش‌نمایش
   می‌ماند + یادداشت «envelope unavailable: payload checksum
   mismatch, preview stays» — و دیگر در هر رندر دوباره خوانده
   نمی‌شود.
4. **کانال مرجع (Ref ×) با فایل بزرگ:** حالا پاکت است — مقادیر
   واقعیِ spikeها در سطح سطل؛ خواندن روی ترد پس‌زمینه (UI فریز
   نمی‌شود)؛ حین خواندن hint «reading … (true extremes,
   checksum-verified)…».
5. **Script Lab (بیلد net472):** دکمهٔ Stop متن واقعی خودش را
   می‌گوید («stops at its next app.* call»)؛ اسکریپتِ حلقهٔ خالصِ
   CPU بعد از ۲ ثانیه یادداشت صادق می‌گیرد (یک‌بار)؛ بستن پنجره
   وسط اجرا هشدار می‌دهد که اسکریپت تا پایانش به کارش ادامه
   می‌دهد و ابزار را می‌راند؛ بعد از هر اجرا خط دفتر:
   «runs this session: N — each compiled assembly lives until the
   app exits (the in-box compiler cannot unload)».

## R109 — گیت خطای UI + فرزند بی‌رابطهٔ فایروال + مارشال مهاردار SCPI (استمپ R282.210)

1. **بیلد:** سبز با همان هشدارهای شناخته‌شده.
2. **بنچ بدون DLL:** ‏۳۲۲۹ گذرانده / ‏۰ شکست؛ **با DLL:** ‏۳۲۳۰ (بدون کارت
   جدید — راند تماماً لایهٔ App؛ متر R108 پابرجا).
3. **توفان خطا (اگر قابل بازسازی است):** خطای تکرارشونده در حلقهٔ UI
   (مثلاً render با دادهٔ خراب) → فقط «یک» جعبهٔ مودال برای اولین
   رخدادِ هر خانواده؛ بقیه در لاگ + شمارندهٔ notice غیرمودال
   («… fault(s) in this storm so far») — دیگر ماشین جعبه نیست؛ برنامه
   زنده می‌ماند و کار می‌کند.
4. **فایروال (اگر قانون اضافه شد):** پذیرش UAC → فرزند بالا می‌آید،
   «بدون هیچ پنجره‌ای» کارش را می‌کند و خارج می‌شود؛ خط نتیجه در
   `%LOCALAPPDATA%\…\logs\firewall-helper.log`؛ کد خروج 0/2/3/4 (اگر
   اسکریپت صدا می‌زند). Run بعدی خودش وضعیت را از QUERY می‌گوید.
5. **سرور SCPI روی UI مشغول:** کلاینتی که حین یک رندر طولانی/مودال
   فرمان می‌فرستد → حداکثر ۲ ثانیه بعد پاسخ null (سکوت سیم) — اتصال
   باز می‌ماند و فرمان بعدی سالم اجرا می‌شود؛ خط timeout در لاگ
   نام‌گذاری شده.
6. **برد خاموش/بی‌جواب:** فشردن Run → حداکثر ~۱٫۶۵ ثانیه مکث (صفحهٔ
   کشف: STOP+SET_NET+PING×2) و بعد پیام چک‌لیست صادق — این مسیرِ
   شکست است و راند بعدی (طرح async-start) کار خودش را می‌گیرد.

## R110 — سه‌گانهٔ S2: ریستِ بازمسلح، حکم PEC، ری‌پلی وفادار (استمپ R282.211)

1. **بیلد:** سبز با همان هشدارهای شناخته‌شده.
2. **بنچ بدون DLL:** ‏۳۲۳۱ گذرانده / ‏۰ شکست؛ **با DLL:** ‏۳۲۳۲.
3. **ری‌پلی فایل دوبار پشت هم (منبع Free-SKU):** یک فایل را به‌عنوان
   دستگاه باز پخش کن، بگذار تمام شود، تَپ را Reset کن و دوباره Start —
   ران دوم باید از ایندکس صفر تمیز جریان پیدا کند (قبلاً هر فریم
   «duplicate» شمرده می‌شد و استریم ساکت می‌مرد).
4. **ری‌پلی با مصرف‌کنندهٔ کُند:** اگر جایی FileBackend سیم‌کشی می‌شود،
   دلیگیت `WaitForRoom` را به بافر تَپ وصل کن — با مصرف‌کنندهٔ کندتر
   از دیسک، `OverflowDroppedSamples` باید صفر بماند و Completed فقط
   بعد از تحویل آخرین نمونه بیاید؛ Stop حتی وسط انتظار، در یک برش
   ۵ms جدا می‌شود.
5. **SMBus PEC:** بدون تغییر — حکم این راند: CRC-8 با پلی 0x07 «قانون
   خود پروتکل» است؛ قوی‌تر کردنش پیام‌های دستگاه‌های سالم را رد
   می‌کند (شکست interop).

## R111 — زبانهٔ راستین سیم + لولهٔ کرکره‌دار + حکم کانفیگ (استمپ R282.212)

1. **بیلد:** سبز با همان هشدارهای شناخته‌شده.
2. **بنچ بدون DLL:** ‏۳۲۳۲ گذرانده / ‏۰ شکست؛ **با DLL:** ‏۳۲۳۳.
3. **دنبالهٔ تست YAML روی کنسول سریال:** payload با کاراکترهای بالای
   127 ‏(‏مثل é یا °) حالا بایتِ خودش را روی سیم می‌رود (Latin-1) و
   پاسخ‌های بایت‌بالا هم به‌همان شکل دیکد می‌شوند — الگوی expect با
   چیزی که ترمینال نشان می‌دهد هم‌خوان می‌شود؛ کاراکتر بالای 255 در
   payload خطای صریح می‌دهد (نه '?' خاموش). بافر انبوه روی کنسول
   شلوغ دیگر هر ۲۵ms کل تاریخچه را بازسازی نمی‌کند.
4. **انتقال XMODEM با گیرندهٔ معلق:** صف RX حالا سقف ۶۴KiB دارد —
   بافت انتقال با CRC/NAK خودش ترمیم می‌شود و فرایند زنده می‌ماند؛
   DroppedBytes تعداد را صادقانه می‌گوید.
5. **کانفیگ (بدون تغییر — حکم راند):** نردبان primary→bak→defaults
   از قبل هر پنجرهٔ کرشِ fallback را شفا می‌دهد؛ScopeDiag هم
   سالم است.

## R112 — سه‌تای آخر باز-۳۶: درزِ گرهٔ عمق + حکم بودجه + حکم Autoset (استمپ R282.213)

1. **بیلد:** سبز با همان هشدارهای شناخته‌شده.
2. **بنچ بدون DLL:** ‏۳۲۳۲ گذرانده / ‏۰ شکست؛ **با DLL:** ‏۳۲۳۳ (بدون کارت
   جدید — راند تماماً لایهٔ App).
3. **تغییر عمق حین ران رولینگ:** Memory را وسط استریم چند بار عوض کن
   ‏(‏۱۰۰k ↔ ‏۵M) — تاریخچهٔ عمیق باید پیوسته بماند؛ DeepMeasure بلافاصله
   بعد از هر تعویض، هیچ حفره‌ای نشان ندهد (قبلاً تا یک تیکِ نمونه در هر
   تعویض بی‌صدا گم می‌شد).
4. **آزمایش ۶ب (سقف بودجهٔ چارت — دستور این راند):** سه اجرا با
   `OCSFFT_CHART_SINK=budget:4096`، ‏`=budget:8192` و بدون آن (پیش‌فرض
   16384) روی کپچر سنگین رولینگ؛ در هر اجرا سطرهای ser= و dmax= از
   سرشماری را ثبت کن — عددِ امنِ پیش‌فرض را بنچ انتخاب می‌کند، نه حدس.
5. **Autoset (بدون تغییر — حکم راند):** طبق فرمان خودت در R282y،
   Autoset فقط نجاتِ عمودی است و به اثری که دیده می‌شود دست نمی‌زند؛
   اگر روزی Autoset افقی خواستی، راند جدیدِ ویژگی است — دستور با توست.

## R113 — راند کامپایل: دو بیماری CS0103 + بازرسی درز (استمپ R282.214)

1. **بیلد:** `dotnet build -c Debug` — سبز (هر دو هدف). اگر خطای
   تازه‌ای از لایهٔ App آمد (کامپایلر شما هنوز به آن نرسیده بود)،
   همان‌جا پیشم بیاور — این راند همهٔ فایل‌های App تغییرکرده از R100
   را دستی و با پارس ماشین بررسی کرد، ولی داور نهایی کامپایلرِ
   توست.
2. **بنچ بدون DLL:** ‏۳۲۳۲ گذرانده / ‏۰ شکست؛ **با DLL:** ‏۳۲۳۳ (راند
   کامپایل، بدون کارت تازه).
3. **پنل برنامه‌ریز DAC (بعد از فیکس SolveCore):** یک هدف را Compute
   کن — گزارش باید مثل قبل مسیر (exact/approx)، ‏PSC/ARR، ‏fs، خطا و
   ppm را بدهد؛ حالا هویت (TIMxCLK/f*/طول حلقه) هم روی نتیجهٔ جاروب
   SelectPoints سوار است.
4. **نمای عمیق فایل بزرگ (بعد از فیکس hash):** یک کپچر ۵M نمونه‌ای
   باز کن — پاک‌نویسی «preview: 1 of every N» و سپس ارتقای پس‌زمینه
   به «full view: true extremes (checksum-verified)» باید مثل R108
   کار کند؛ فایل خرابِ عمدی هنوز دیوار checksum را صادقانه نشان
   می‌دهد.

## R114 — تگ صادق (F-01): سربرگ self-test دوباره راند خودش را نام می‌برد (استمپ R282.215)

1. **بیلد:** سبز.
2. **سربرگ سلف‌تست (خودِ این راند):** خروجی کنسول باید حالا با
   `build R282.215 · 2026-10-19 — the honest tag round …` باز شود — نه
   `R270` (۴۴ راند این‌طور نبود). این سطر را در خروجی تازه چک کن.
3. **بنچ بدون DLL:** ‏۳۲۳۲ گذرانده / ‏۰ شکست؛ **با DLL:** ‏۳۲۳۳ (راند
   ثابت‌ها — بدون کارت تازه).
4. **گزارش HTML سلف‌تست:** فوتر باید همان تگ تازه را ESCAPE-shده حمل
   کند و مجموعهٔ تست همان را verbatim بیابد (قانون R153a — تگ تازه
   پاک است، هر دو سمت برقرار).

## R115 — حکم بنچ: هر ۱۱ شکست داوری شد (۳ موتور + ۶ کارت) — استمپ R282.216

1. **بیلد + بنچ:** `dotnet build` سبز؛ سلف‌تست را دوباره بگیر — هر ۱۱
   کارتِ شکست‌خورده باید سبز شوند و دنبالهٔ کارت‌هایی که با کرشِ خود
   کارت‌ها مُردند (انتهای بخش I2C 6.3 و SPI) برگردند. عدد نهاییِ
   «گذرانده» را همان اجرا تعیین می‌کند — دیگر پیش‌بینی نمی‌کنیم، می‌شماریم.
2. **سربرگ:** حالا باید `build R282.216 · 2026-10-19 — the bench-verdict
   round …` بگوید (قانون برابری R114 — سربرگ دیگر R270 نمی‌گوید).
3. **نکتهٔ فیکس‌های موتور:** (الف) فرمول عمیق ۴۰-پرانتزی حالا در
   ArbEditor پارس می‌شود؛ (ب) تراکنش I2C که آخرین بایتش ACK است و
   بعدش STOP می‌آید — ACK درست خوانده می‌شود (قبلاً در حالت
   نگه‌داشتن SCL، NACK کاذب)؛ (ج) خروجی MAT دوباره بایت‌به‌بایت
   scipy است — در MATLAB/پایتون `scipy.io.loadmat` فایل را باز کن.
4. **VCD:** مهرهای زمانی در واحد پیکوثانیه‌اند (timescale 1 ps) —
   همان قانون «نزدیک‌ترین ps» که کارت حالا صادقانه می‌خواهد.

## R116 — بنچ دوم (‏۳۲۲۹/۴): قطعهٔ نشسته + شرط‌های نامرئی (استمپ R282.217)

1. **بیلد + بنچ:** چهار کارت باقی‌ماندهٔ I2C (هر چهار در بخش 6.3) باید
   سبز شوند. اگر بنا باشد — عدد نهایی را اجرای تو می‌دهد.
2. **سربرگ:** `build R282.217 · 2026-10-19 — the settled-segment round …`
3. **نکتهٔ فیکس موتور ۱:** تراکنشی که بیت‌هایش با ذره‌ای تأخیر بعد از
   لبهٔ ساعت می‌نشینند (نمونه‌برداری خشن) حالا مقدارِ نشسته را
   می‌خواند، و بایتی که ساعت بعدش نگه داشته می‌شود ACK-اش درست است.
4. **نکتهٔ فیکس موتور ۲:** جست‌وجوی پروتکل (`50 01 42` و مانند آن) حالا
   از مرز تراکنش هم می‌گذرد — کل جریان `50 01 42 50 7F` یک match
   می‌شود؛ رویدادهای START/STOP در فهرست رویدادها سر جایشان هستند.
## R117 — پنجرهٔ هر دیکدر + نام پین‌ها + کلیک≠درگ ‏(R282.218)

1. **بیلد + بنچ:** باید سبز بماند (بدون کارت کنسولِ تازه — راندِ پنجره‌ای است).
2. **پنجرهٔ دیکدر:** در LA روی «＋ Add decoder» بزن: پنجرهٔ همان دیکدر بغل آنالایزر باز می‌شود (نام + رنگ نمونه + خلاصهٔ پین‌ها + جدول خودش).
3. **مخفی‌بندی:** X آن پنجره را بزن — دیکدر از فهرست نمی‌رود و به دیکد ادامه می‌دهد؛ با دابل‌کلیک روی آیتمش در فهرست (یا دکمهٔ «⧉ decoder window») همان پنجره برمی‌گردد.
4. **کم‌شلوغی داک:** ویرایشگر را برای خشک‌ترین دیکدر (SPI) باز کن — جدول دیکد پایین دیگر له نمی‌شود؛ ویرایشگر داخل خودش اسکرول می‌شود.
5. **نام پین:** روی اسم یک لین سمت چپ دابل‌کلیک کن، بنویس `SCL` و Enter — از این به بعد آن لین با این نام دیده می‌شود (و در سشن .enfla می‌ماند). اسم خالی = برگشت به D{n}.
6. **کلیک≠درگ:** روی نام‌ها تک‌کلیک کن — هیچ لینی جابه‌جا نمی‌شود؛ درگ واقعی (بیش از ~۶ پیکسل) همان reorder قبلی است.
7. **دیتاچ:** در LA دیگر دکمهٔ جداکردن چارت نیست (در اسکوپ و FFT هنوز هست — اگر آن‌ها را هم نمی‌خواهی بگو).

## R118 — هم‌فازی دو DAC ‏(R282.219 — ⚠️ اول فرمور را ری‌فلش کن)

1. **بیلد + بنچ:** کارت‌های تازهٔ DAC ‏(‏R118: فریم SYNC و اکو و سناریوهای ماسک) باید سبز باشند. اجرای `firmware/enf/tests/run.sh` هم ‏۱۶۷/۱۶۷ و ‏۱۱۵/۱۱۵ می‌دهد.
2. **ری‌فلش فرمور R282.219** — فلش قدیم دکمهٔ Sync را با پیام صادقانه رد می‌کند («sync refused … reflash»).
3. **هم‌فازی:** هر دو کانال را Send کن (یکی A یکی B — با مکث بینشان)، روی اسکوپ اختلاف فاز را ببین؛ بعد «↺ Sync both» — هر دو از نمونهٔ صفر با هم شروع می‌کنند. حکم روی Board line می‌آید («A + B restarted together…»).
4. **فرکانس‌های نابرابر:** بعد از Sync فقط لحظهٔ شروع مشترک است (هر کانال پریود خودش) — این «درست» است، نه باگ؛ پیامش هم همین را می‌گوید.
5. **کراس‌تاک:** A در حال پخش، B را Send کن — A نباید ذره‌ای به‌هم بریزد. اگر هنوز ریخت، چند خط DBG دور لحظهٔ Send ‏(خطوط `DBG awg:` و دیاگ ۱-ثانیه‌ای که حالا وضعیت AWG را می‌گوید) را بفرست؛ مظنون بعدی را از روی همان رجیسترها پیدا می‌کنم.
6. **فقط یک کانال پخش:** Sync پیام «only A/B is playing» می‌دهد و کانال خاموش را روشن نمی‌کند.

## R119 — نشان ماندگار XFER ‏(R282.220)

1. **بیلد + بنچ:** سبز می‌ماند.
2. **وسط ران XFER را عوض کن:** کنار کمبو نشان کهربایی «queued — applies next RUN» می‌ماند (حتی وقتی hintهای دیگر می‌آیند). برش گردانی به مقدار در حال پخش → نشان می‌رود.
3. **بدون Stop، فقط Run دوباره:** نشان پاک می‌شود و حالت تازه واقعاً روی سیم است (خط وضعیت نرخ مؤثر تازه را می‌گوید).
4. سؤالت «نمای عمیق چیه»: ‏DeepMeasure — آمار پری‌سایکل روی بافر عمیق (پایین پنجرهٔ اسکوپ؛ کمبوی memory depth خوراکش است). و ‏Script Lab در منوی پنجرهٔ اصلی است (اسکریپت #C روی SCPI).
## R120 — فیکس کامپایل ‏(R282.221)

1. **بیلد:** `dotnet build -c Debug` و نسخهٔ `EnableNet10=true` باید هر دو کامل سبز شوند (همان دو CS0103 در ‏EnfDeviceSelfTest بود؛ لایهٔ App را هم نمادبه‌نماد دستی بازبینی کردم چون بیلد قبلی به آن نرسیده بود).
2. **بنچ:** کارت‌های ‏R118 (پنج کارت) حالا واقعاً اجرا می‌شوند — سبز بودنشان را به‌علاوهٔ عدد نهایی بفرست.
3. بعد نوبت همان صف تعاملی ‏R117–R119 است (پنجره‌های دیکدر، ری‌فلش فرمور و ‏Sync، نشان XFER).
## R121 — فیکس ‏CS0051 ‏(R282.222)

1. **بیلد:** هر دو بیلد باید این بار تا ‏OcsFFT.App هم سبز شوند ‏(خطا فقط همان ‏CS0051 بود — ‏DecodeRowItem حالا public است؛ کل ‏App را هم با جاروب دسترسی گشتم، فرار دومی نیست).
2. **بنچ + صف تعاملی:** مثل ردیف ‏R120 ‏(کارت‌های ‏R118 و بعد تست‌های پنجره/برد ‏R117–R119).

## R122 — اولین ارسال نباید کانال دیگر را خراب کند ‏(R282.223)

1. **ری‌فلش فرمور** ‏(مثل قبل: بیلد و برنامه‌ریزی با ‏PowerShell کنار این سفارش).
2. **تست اصلی (همان قبلی):** بورد را تازه بالا بیاور ‏(هر دو پین تون بوت دارند) — از ویرایشگر فقط برای ‏DAC1 دیتا بفرست: ‏DAC2 باید به خواندن تون ۱۰۰ هرتزش ادامه بدهد ‏(قبلاً می‌مُرد). برعکسش هم: فقط ‏DAC2 → ‏DAC1 تون ۵۰ هرتزش را ادامه می‌دهد.
3. **در لاگ دیباگ:** هنگام اولین ارسال به ‏DAC1 خط ‏`tone RE-PACED to TIM2` باید بیاید ‏(پیس‌ر تون کانال ۲ به تایمر آزاد کوچیده). اگر هنوز جایی خرابی دیدی، همان چند خط ‏DBG دور لحظهٔ ارسال را بفرست — حکم را از روی رجیسترهای همان خط‌ها می‌خوانم.

## R123 — صفحهٔ اختصاصی هر دیکدر در داک راست ‏(R282.224)

1. **ظاهر تازه:** در آنالایزر لاجیک، زیر دکمهٔ ‏Add decoder حالا نواری از **تب‌ها**ست ‏(مثل ‏CH 1-4 / TRIGGER اسیلوسکوپ) — هر دیکدر تب خودش را با رنگش دارد ‏(مثلاً ‏I2C D2/D3) و پایینش **صفحهٔ خودش**: نوع، پین‌ها، آپشن‌ها و تهِ صفحه خلاصه‌اش ‏(پین‌ها/وضعیت/تعداد لبه‌ها). پنجرهٔ جدای دیکدر دیگر نیست.
2. **تست «ست شد و ماند»:** یک دیکدر ‏I2C بساز، پین‌هایش را عوض کن ‏(مثلاً ‏SDA=D5, SCL=D6)؛ یک دیکدر دوم ‏(UART) اضافه کن و بودش را ‏115200 کن؛ برگرد روی تب اولی — باید دقیقاً همان ‏D5/D6 را ببینی، بدون هیچ ‏Edit یا پرسش دوباره. هر تغییر روی صفحه همان لحظه اعمال و دیکد دوباره اجرا می‌شود ‏(دکمهٔ ‏Done دیگر نیست).
3. **حذف:** دکمهٔ ‏× remove صفحهٔ جاری را می‌بندد و صفحهٔ همسایه باز می‌شود.
4. اگر جایی تنظیمات یک دیکدر بعد از رفت‌وبرگشت بین تب‌ها جور دیگری دیده شد، بگو کدام دیکدر و کدام فیلد.

## R124 — محور زمان استاندارد + فلش روی خود سیکل + پنل اسکرولی ‏(R282.225)

1. **محور X:** روی یک کپچر زوم کن و برگرد: تیک‌ها باید با واحد درستِ همان زوم بیایند (بیرون: ‏s، داخل: ‏ms، عمیق: ‏µs) و هیچ تیکِ تکراری یا «همه‌اش صفر» نبینی — حتی وقتی عمیق روی وسط یک کپچر طولانی زوم کردی.
2. **فلش‌های هاور:** موس را روی یک سیکل نگه دار — نوک فلش‌ها باید دقیقاً لب‌به‌لبِ لبه‌های همان ران بنشینند (نه چند پیکسل جلوتر). چند جا امتحان کن: چپ چارت، وسط، راست (خطای قبلی سمت راست بیشتر بود).
3. **پنل باریک:** پنل ‏Measurement & decode را باریک نگه دار — ردیف فیلتر/اکسپورت/پترن باید تمیز بپیچد و زیر هم بیاید، بدون این‌که لازم باشد پنل را به چپ بکشی.
4. **اسکرول پنل:** یک دیکدر پرتنظیم (مثلاً ‏SPI) بگذار — کل پنل باید اسکرول شود و تب‌های نتیجه (ردیف‌های دیکد/میجرمنت/آمار لین) له نشوند؛ داخل خودشان هم اسکرول جدا دارند.
5. اگر جایی فلش هنوز ننشست، اسکرین‌شات همان نقطه (با موس روی همان سیکل) حکم را روشن می‌کند.

## R282.248 — C-01 هم کامل بسته شد (فرمت سیم نسخهٔ ۲: CRC-16)
- **دربارهٔ سؤال‌تان:** بله، حدس‌تان درست بود — CRC-16 انتخاب استانداردِ این اندازه فریم است (CRC-8 روی فریم ۲۶۰ بایتی از هر ۲۵۶ فریم جعلی یکی را رد نمی‌کرد؛ CRC-16 این را می‌کند ۱ از ۶۵۵۳۶ و همهٔ خطاهای ۱ و ۲ بیتی را می‌گیرد — در آینه با ۳۲۴۰ حالت یکی‌یکی ثابت کردم). و الان بهترین وقت تغییرش بود: هنوز هیچ firmwareـی با این اسکلت حرف نمی‌زند (برد واقعی پروتکل ENF خودش را دارد)، پس تغییر فرمت رایگان بود؛ بعد از فاز ۹ گران می‌شد. نوع دقیقش CRC-16/CCITT-FALSE است و مقدار چک استانداردش (0x29B1) هم در هدر فایلِ قرارداد نوشته شده و هم در تست‌ها قفل است تا روز firmware ابهامی نباشد.
- **توقف «طول جعلی» هم بسته شد:** اگر هدر خراب/جعلی روی سیم بیاید و دیکدر منتظر بایت‌هایی بماند که نمی‌آیند، بعد از ~۱۰۰ میلی‌ثانیه سکوت یک بایت از سر صف قربانی می‌شود و شکار از نو هم‌تراز می‌شود — فریم‌های واقعی دیگر پشت یک هدر مرده گرسنه نمی‌مانند.
- **نکتهٔ عملی:** اگر بیرون از این ریپو اسکریپت یا ابزار آزمایشی‌ای دارید که با فرمت قبلی (CRC-8، سربار ۷ بایت) فریم می‌سازد، از این نسخه به بعد باید CRC-16 بزند (سربار ۸ بایت) — داخل خود برنامه همه‌چیز دوطرفه و خودکار است.
- اجرا: `git pull` ← `dotnet build -c Debug` ← `tests\run-tests.bat`. انتظار: سبز کامل؛ بخش «Streams/FrameCodec» حالا سه کارت تازه با برچسب R147/C-01 دارد. فقط خط‌های پایانی/FAILURES را بفرستید.
- وضعیت گزارش‌تان بعد از این راند: از آپدیت اخیر فقط **C-02** باز است (منتظر جواب سؤال sid ـتان) و **B-02** که همان U5 پارک‌شده است. آپدیت بعدی گزارش (بخش‌های خوانده‌نشده) هر وقت آماده شد، همان‌طور تکه‌تکه می‌بندیمش.

## R282.247 — B-01 از آپدیت گزارش‌تان بسته شد (پرش RMS/DC بعد از ویرایش طیف)
- **خلاصهٔ تریاژ آپدیت‌تان:** از یافته‌های تازه، **B-01** واضح بود و همین راند بسته شد. **C-02** را پارک کردم چون به سؤال خود گزارش از شما بستگی دارد: «firmware بعد از ریبوت sid جدید می‌گیرد یا همان را نگه می‌دارد؟» — اگر sid عوض می‌شود، مورد منتفی است؛ جوابش را وقتی رسیدید بفرستید. **B-02** همان ارتقای پارک‌شدهٔ U5 است (دست نخورده). **C-03** فقط یادداشت شاهد برای U1 است. **C-01** در صف داوری من است (کم‌اولویت و فقط مسیر Wire؛ بعد از این راند با مدرک تصمیمش را می‌گیرم). تأیید A-08 هم با همان راه‌حلی که در R128 نشست مو نمی‌زند.
- **B-01 چه بود و چه شد:** در پنجرهٔ FFT، به محض اولین ویرایش طیف (حتی گین ۰٫۹۹۹ روی یک بین) عددهای RMS و DC بی‌ربط به ادیت می‌پریدند (با پنجرهٔ Hann ‏: RMS حدود ‎×۰٫۶۱‎ و DC نصف می‌شد)، چون روی قابِ پنجره‌خورده حساب می‌شدند. حالا سیگنال فیلترشده در دامنهٔ خام (بدون پنجره) بازسازی می‌شود و مترولوژی آن را می‌خواند — بازسازی نمایشیِ صفحه دست نخورده.
- اجرا: `git pull` ← `dotnet build -c Debug` ← `tests\run-tests.bat` (انتظار: سبز کامل، با کارت‌های تازهٔ بخش «FFT spectrum editor»).
- **تست چشمی (۲ دقیقه):** پنجرهٔ FFT را باز کنید، یک سینوس بگذارید و عدد RMS/DC را نگاه کنید؛ بعد یک ادیت خیلی کوچک روی طیف بزنید (مثلاً ماسک/گین جزئی روی یک بین دوردست). **قبلاً:** عددها ناگهان ~۴۰٪ می‌افتادند. **حالا:** نباید هیچ پرش بی‌ربطی باشد — فقط اثر واقعی همان ادیت. یک ادیت بزرگ‌تر هم امتحان کنید (حذف ناچِ تون اصلی): RMS باید به‌درستی به سمت DC سقوط کند. نتیجه را با همان خط‌های پایانی سوئیت بفرستید.

## R282.246 — آخرین دو قرمز هم ریشه‌یابی شدند (قانون دقت فاز/تأخیر)
- 🎉 اول از همه: **3260 پاس از 3262** — سوئیت برای اولین بار کامل و تا انتها اجرا شد. آن دو فیل، هر دو در اندازه‌گیری «اختلاف فاز» بودند: جایی که تأخیر دقیقاً ربع‌پریود است باید 90.000 درجه بخواند، 89.908 می‌خواند (خطای 0.09 درجه).
- **تشخیص (بدون حدس):** عددی که فرستادید (`89.9079205208053`) را در سندباکس از روی خود الگوریتم **رقم‌به‌رقم بازتولید کردم** — یعنی مدل ذهنی‌ام دقیقاً خود کد است. بعد جراحی‌اش کردم: روشِ پیدا کردن قله بی‌گناه بود؛ مقصر این بود که «امتیاز شباهت» دو کانال با جابه‌جایی پنجره روی یک رکورد کوتاه، کمی کج می‌شد و قله را 0.026 نمونه می‌کشید کنار. در گرید آزمایش خودم همین بیماری در بعضی حالت‌ها تا ۱٫۷ نمونه هم خطا می‌داد — یعنی بنچ نمونهٔ خفیفش را گرفته بود!
- **درمان:** امتیاز شباهت به شکل استاندارد کتابی‌اش (همبستگی نرمال‌شده) درآمد؛ حالا خطای همان تست 0.0009 نمونه است (۲۷ برابر بهتر) و روی کل گرید، قانون صادقانهٔ ابزار این است: تأخیر تا 0.01 نمونه دقیق. تلرانس تست‌ها هم از همین قانون اثبات‌شده آمد، نه از شل‌کردن الکی. همهٔ قوانین قبلی (DC، نان، کانال تخت) دوباره بازپخش و سبز شدند.
- اجرا: `git pull` ← `dotnet build -c Debug` ← `tests\run-tests.bat`. انتظار: **`Passed: 3262   Failed: 0`** — اولین سوئیت کاملاً سبز. فقط دو سه خط پایانی خروجی (از `Passed:` به بعد) را بفرستید؛ اگر Failed صفر نبود، بلوک FAILURES مثل همیشه.

## R282.245 — ایستِ دوم هم علت‌یابی و رفع شد (قانون «تقاضا از سیم زنده»)
- **تشخیص:** این بار واقعاً خودِ سوئیت ایستاده بود — دقیقاً سر اولین تستِ «سورس زنده» (همان‌جا که لاگتان تمام شد). در بازنویسی R128، حلقهٔ شکار تریگر از سیم زنده طلب می‌کرد حتماً ۴۰۹۶ نمونه پر شود تا جلو برود؛ ولی کل اسکریپتِ آن سیمِ آزمایشی ۵۳۰ نمونه است — پس تا ابد هر ۲۰ میلی‌ثانیه یک «صبر کن» می‌زد و منتظر دیتایی می‌ماند که قرار نبود بیاید. مصرف CPU نزدیک صفر (= همان «عادی» که دیدید) دقیقاً امضای همین انتظار است. با آینه بازتولیدش کردم (۵۳۰ نمونه جمع می‌شد، بعد هزاران انتظار بی‌حاصل) و اصلاح شد: حالا از سیم زنده فقط هرچه رسیده برداشته می‌شود؛ عدد ثابت فقط جایی طلب می‌شود که وجود دیتا ثابت شده باشد. همین شکل در مسیر تریگر پیشرفته هم بود و اگر نمی‌بستمش، ایستِ سوم می‌شد.
- اجرا: `git pull` ← `dotnet build -c Debug` ← `tests\run-tests.bat` (یا دکمهٔ Test). این بار باید از نقطهٔ ایستِ قبلی **رد شود** و کل بخش‌های TriggerTests و بقیهٔ سوئیت تا انتها برود. یک کارت تازه هم گذاشتم که همین کلاس خطا را برای همیشه قفل می‌کند («اسکریپت زنده‌ای کوتاه‌تر از یک چانک»).
- خروجی را تا خط پایانی (`Passed: … Failed: …`) بگیرید و **بلوک FAILURES** انتهای لاگ را بفرستید. اگر باز جایی ایستاد: آخرین خطِ دیده‌شده + درصد CPU در Task Manager — با همین دو داده، علت را همان‌روز از روی درخت درمی‌آورم (مثل همین دو بار).

## R282.244 — رفع انجماد سلف‌تست (علت پیدا شد)
- **تشخیص:** سوئیت گیر نمی‌کرد؛ **نمایش خروجی‌اش** گیر می‌کرد. تایمر ۱۲۰ میلی‌ثانیه‌ای که خط‌های لاگ را به پنجرهٔ تست می‌رساند، با اولین سکوتِ محاسباتیِ بالای ۱۲۰ms خودش را برای همیشه خاموش می‌کرد — سوئیت پشت صحنه ادامه می‌داد ولی شما دیگر چیزی نمی‌دیدید (برای همین هر دفعه یک جا «وایمیستاد»). در R143 درست شد؛ دوقلوی کنسولی‌اش (کلیک/سلکت داخل کنسول ویندوز که خروجی را قفل می‌کند) هم خلع سلاح شد.
- اجرا: `git pull` ← `dotnet build -c Debug` ← `tests\run-tests.bat` (یا دکمهٔ Test در برنامه). این بار خروجی باید **پیوسته جریان** داشته باشد. بیلد Debug ممکن است چند دقیقه طول بکشد — تا دیدن خط پایانی (`Passed: … Failed: …`) صبر کنید و **بلوک FAILURES انتهای خروجی** را بفرستید (فقط خط‌های قرمز با عددهایشان).
- اگر باز جایی بی‌حرکت ماند: در Task Manager نگاه کنید CPU پروسه چند درصد است (نزدیک ۱۰۰٪ِ یک هسته = حلقهٔ محاسباتی؛ نزدیک صفر = انتظار) و همان را با آخرین خطِ دیده‌شده بفرستید.

## R282.241 تا R282.243 — ری‌بیلد + اجرای SelfTest (رفع CS0246 + دو سرشماری پیش‌دستانه)
- اول `git pull`، بعد همان دو دستور: `dotnet build -c Debug` و `dotnet build -c Debug -p:EnableNet10=true`. خطای `R20ScriptedFiniteSource could not be found` رفع شده (R140).
- سمت App را هم پیش‌دستانه سرشماری کردم (R141): همهٔ شناسه‌هایی که هانک‌های کارزار در دو فایل App صدا زده‌اند با اعلان واقعی‌شان چک شدند و قانون اسکوپ روی هر ۳۰۰ فایل src تمیز است — با این حال اگر کامپایلر چیزی رو کرد، **کل لاگ بیلد را بفرستید**؛ هر لاگ همان روز، به همین روش بسته می‌شود.
- وقتی بیلد سبز شد: **`tests\run-tests.bat`** را اجرا کنید (یا دکمهٔ Test داخل برنامه) و خروجی را بفرستید — مخصوصاً بلوک **FAILURES** انتهای لاگ که فقط خط‌های قرمز با عددهایشان است. سبز بودنش را هم از این طرف تضمین کرده‌ام که دروغین نباشد: سرشماری R142 ثابت کرد هر ۱۶۴ کلاس تست واقعاً در رانر ثبت‌اند و کارت‌های کارزار همه داخل مالک‌های ثبت‌شده‌اند (کلاسی که کامپایل شود ولی هرگز صدا زده نشود از چشم کامپایلر پنهان می‌ماند؛ از چشم این سرشماری نه).
- ۶ وارنینگ SYSLIB0051/CA1416 از قبل بوده‌اند (فایل‌های Codec/HostIdentity، دست‌نخورده در این کارزار) — ارور نیستند.

## R282.236 تا R282.240 — فقط یک بیلد بهتر
- **بدون آیتم مشاهده‌ای تازه.** R135 تا R138 راندهای اثباتی بودند: کارت‌های تازهٔ آن‌ها (ENBW بلکمن‌هریس 2.004 و قانون N فرد و نیم‌پهنا و مراجع BesselI0؛ فاز خطی تأخیر واحد و تطابق FFT پک‌شده؛ خوانش ‎−6.0206‎ دسی‌بل در همهٔ فریم‌های STFT و ردیف حفره؛ اعداد مطلق فیکسچر A متریک‌ها و گوشه‌های Status) فقط باید در SelfTest روی میز سبز شوند. R139 فقط سرشماری بود.
- اگر هر کدام قرمز شد، عدد گزارش‌شده در پیام کارت را بفرست — یعنی یک اختلاف واقعی بین C# و فیزیک مرجع پیدا می‌شود.

*(R134 بنچ نداشت — صفر تغییر رفتار.)*

## R125 — نمونهٔ خراب نباید کانال/آمار را بکشد ‏(R282.226)

۱. **گپ در استریم:** یک فید محاسباتی/دمی که وسطش ‏gap ‏(NaN) دارد پخش کن؛ حالت ‏Envelope: روی گپ نباید خط صفرِ ساختگی بیاید (شکاف خالی دیده شود) و بعد از گپ موج سالم ادامه پیدا کند.
۲. **کوپلینگ AC + BW با فید گپ‌دار:** کانال را ‏AC + BW limit بگذار و همان فید را بده — بعد از گپ کانال نباید «مرده/NaN» بماند؛ موج باید برگردد.
۳. **پنل آمار روی موج گپ‌دار:** عدد ‏n باید فقط نمونه‌های سالم را بشمارد و mean/min/max عدد واقعی باشند، نه ‏NaN همیشگی.
۴. (اختیاری) نرخ خیلی پایین + حالت ‏Envelope ساعت‌ها ‏Run — کرش «ایندکس خارج از محدوده» نباید دیده شود.

## R126 — کوپلینگ در Single/Normal از همان اول درست کار کند ‏(R282.227)

۱. **مهم:** اسکوپ را تازه باز کن و **قبل از هر Run رولینگی** مستقیم برو ‏Single یا ‏Normal. کانال را ‏AC بگذار و سیگنال ‏DC+AC بده ‏(مثلاً سینوس روی آفست ۱٫۵ ولت): موجِ گرفته‌شده باید حول صفر باشد ‏(DC حذف شده)، نه روی ۱٫۵ ولت. با ‏BW limit روشن هم موج نباید صفرِ تخت باشد.
۲. همان تست با نرخ متفاوت پشت سر هم ‏(نرخ را عوض کن و دوباره ‏Single بگیر) — کوپلینگ باید با نرخ جدید درست بماند.
۳. **Autoset با اسپایک:** سیگنالی با یک اسپایک تکی بزرگ بده و ‏Autoset بزن — مقیاس باید روی خود سیگنال بنشیند، نه این‌که به‌خاطر اسپایک موج ریز شود.
۴. **برچسب BW:** در نرخ‌های پایین ‏(مثلاً ۱ ‏MSa/s) خلاصه‌ی فرانت‌اند باید بنویسد ‏BW limit inactive؛ در نرخ بالا همان ‏BW 20 MHz.

## R127 — فرکانس/فاز روی پنجره‌های کوتاه و شروعِ بالا ‏(R282.228)

۱. **پنجرهٔ کوتاه متولدبالا:** سیگنالی بده که پنجره‌ی نمایش از وسط فاز بالایش شروع شود و فقط ~۲ دوره دیده شود — فرکانس‌خوان باید عدد درست بدهد (قبلاً تا ‎+۲۵٪ بالا می‌خواند؛ روی پنجره‌ی یک‌لبه‌ای هم به‌جای عدد ساختگی «—»).
۲. **فاز بین دو کانال:** دو سینوس هم‌فرکانس با اختلاف فاز معلوم (مثلاً ~۴۵ درجه) در نرخ پایینِ نمونه‌به‌دوره — ‏Phase/Delay باید نزدیک مقدار واقعی باشد، نه پلکانیِ قدم‌های ‎۱۸ درجه‌ای.
۳. **تریگر Rise Time زیرنمونه‌ای:** لبه‌ی خیلی تند با کران ‏Inside باریک دورِ کمتر از یک نمونه تنظیم کن — باید بر اساس پهنای واقعی کسری قضاوت شود.
۴. **شروع تازه روی سیگنال بالا:** کانال را روی سیگنالی که همان لحظه بالاست روشن کن — اولین خوانش فرکانس نباید جهشِ غلط داشته باشد و به‌سرعت روی عدد درست بنشیند.

## R128 — ترازی دوکاناله نباید هیچ‌وقت دروغ باشد ‏(R282.229)

۱. **فاز واقعی صفر:** یک سیگنال را به هر دو کانال بده ‏(یا دمو دوکاناله‌ی هم‌فاز): ‏Phase/Delay باید ‎۰ باشد — مخصوصاً بعد از این سناریو: اول چند ثانیه فقط یک کانال ‏Run باشد، بعد کانال دوم را روشن کن و ‏Single/Normal بگیر؛ اختلاف ساختگی نباید دیده شود.
۲. **تایم‌بیس کند + سیم زنده:** در نرخ پایین که پنجره دیر پر می‌شود، ‏Single بگیر — هر دو کانال باید روی همان لبه تراز باشند (قبلاً در انتظارهای سیم، کانال دوم جلو می‌افتاد).
۳. **XY:** به‌جای خط راست مورب برای سیگنال مشترک، بیضی به‌خاطر ‏skew نباید ظاهر شود.

## R129 — معنای UI تریگر ‏(R282.230)

۱. **برچسب Pulse:** در Trigger نوع Pulse را انتخاب کن: کامبوی جهت باید «‎−Width (low pulse)» / «‎+Width (high pulse)» / «Either» بگوید؛ با عوض‌کردن تایپ به Edge دوباره Rising/Falling/Both شود.
۲. **Nth Edge با Both:** روی مربع، N=3 و Both: تریگر روی سومین لبه — چه بالا چه پایین — باید بشیند (نه سومین بالارونده)؛ با Rising رفتار قدیمیِ سومین بالارونده حفظ شود.

## R130 — نرخ فریم در سینک ×۸ ‏(R282.231)

۱. **روانی رندر:** با پنجرهٔ زمانی پهن و Sinc روی ‎×۸، اسکوپ زنده بايد روان‌تر از قبل باشد (به‌خصوص چندکاناله + پنجره‌های دیگر هم‌زمان). اگر شاخص FPS/قاب داری، عدد قبل/بعد را مقایسه کن — خود شکل موج نباید ذره‌ای عوض شده باشد (پاریتهٔ بیتی در کارت ثابت است؛ این تست فقط سرعت است).

## R131 — نشست AC بین کپچرها ‏(R282.232)

۱. **شبح پلهٔ DC:** کانال را AC کن؛ سیگنالی با آفست ‎۳٫۳V بده و Single بگیر، بعد آفست را ‎۵V کن (یا منبع دوم) و دوباره Single بگیر: شروع پنجرهٔ دوم نباید افت/خیز نماییِ ابتدای رکورد داشته باشد (قبلاً ~‎+۱٫۷V شبحِ روبه‌میرایی دیده می‌شد).
۲. **رولینگ دست‌نخورده:** در حالت Run پیوستهٔ AC، رفتار مثل قبل بماند (نشست فقط یک بار در شروع اجرا، نه با هر فریم).

## R132 — اسموک تریگرهای Pulse/Runt بعد از حذف طعمه‌ها ‏(R282.233)

۱. **هیچ‌چیز نباید عوض شده باشد:** در اسیلوسکوپ Pulse (هر سه حالت ‎−Width/+Width/Either) و Runt (هر دو جهت) را روی یک موج معلوم امتحان کن — رفتار باید دقیقاً مثل قبل باشد (مسیر زنده از قبل موتور یکپارچه بود؛ کلاس‌های حذف‌شده فقط در تست‌ها بودند).
۲. **سشن قدیمی:** یک سشن ذخیره‌شدهٔ قبلی با تریگر Pulse/Runt بارگذاری کن؛ بدون خطا اعمال شود.

## R133 — CAN FD واقعی ‏(R282.234)

۱. **دمو (اسموک):** در آنالایزر منطقی دموِ CAN FD را اجرا و دیکد کن — مثل قبل تمیز دیکد شود (سازنده و دیکدر هر دو روی شبکهٔ درست ISO رفتند).
۲. **باس واقعی (اگر دستت رسید):** یک ضبط واقعی CAN FD (خودرو/برد) بگیر و دیکد کن: قبل از این راند هر فریم واقعی با خطای فرم/کانت رد می‌شد (فیلد CRC یک بیت زود خوانده می‌شد)؛ حالا باید فریم‌ها با ID/داده/CRC سالم بنشینند. اگر ضبطی داری که هنوز خطای «the CRC field does not open with the fixed stuff bit» می‌دهد، همان را بفرست — یعنی فرستنده‌اش غیر-ISO ‏(Bosch v1.0 قدیم) است و صادقانه همین را گزارش می‌کنیم.
