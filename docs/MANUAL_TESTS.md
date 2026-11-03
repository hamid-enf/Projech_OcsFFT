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

# ENF OcsFFT — Manual Test Protocol

## Current card — بررسی اختیاری ظاهر، بدون برد و بدون تکرار

**R282.510 — فقط اگر فرصت و build تازه دارید، بدون برد:** در Signal Lab نوع Sweep را انتخاب کنید؛ گزینهٔ `Start sweep at phase 0` را روشن کنید، `Save state…` بزنید و همان فایل را با `Recall state…` باز کنید. انتظار: گزینه روشن بماند؛ state قدیمیِ فاقد این کلید حالت خاموش/legacy دارد. در بخش Tones روی Shape و Duty مکث کنید: tooltip باید نبود anti-alias و DC ناشی از duty نامتقارن را توضیح دهد. این فقط تست UI است، نه دقت DAC یا پذیرش دستگاه؛ تست‌های قبلی را تکرار نکنید. [شرح](THREE_SESSION_PROGRESS_R510_2026-11-03.md).

**R282.509:** تست تازه از شما لازم نیست؛ مرز نزدیک `Int64.MaxValue` در مدل مصنوعی تزریق شده و درخواست آزمون چندساله یا دستکاری برد نمی‌شود. اگر روزی پیام `sample index exhausted` دیدید، انتظار توقف خطادار و گزارش فریم کنارگذاشته‌شده است، نه ادامهٔ ظاهراً بی‌اتلاف. Windows/برد و تخلیهٔ STOP تأیید نشده‌اند. [شرح](THREE_SESSION_PROGRESS_R509_2026-11-03.md).

**R282.508:** تست تازه‌ای لازم نیست. اگر بعداً با build جدید در لاگ عبارت `timestamp resolution allows multiple grid gaps` را دیدید، انتظار برچسب تخمینی و برای همان packet مبهم، اگر gap مثبت باشد، عبارت `lower bound` است؛ نبود هشدار یا صفر بودن شمارش اثبات پیوستگی فیزیکی نیست. آزمایش Windows/برد انجام نشده و تست‌های قبلی را تکرار نکنید. [شرح](THREE_SESSION_PROGRESS_R508_2026-11-03.md).

**R282.507:** تست فوری تازه لازم نیست. هر وقت به Measurement Suite رفتید، روی یک رکورد موجود انتظار دارید histogram، `mean (samples)` و `σpop (samples)` را جدا از mode/median مبتنی بر bin نشان دهد؛ برای دوره‌ها نیز `periods` نوشته شده است. مقادیر روی دادهٔ انتخابی و احتمالاً فیلترشده‌اند، نه لزوماً raw برد. در jitter، `TIE RMS` با `OLS s (K-2 dof)` متفاوت است؛ مقدار دوم کف نویز فیزیکی نیست. Windows/WPF هنوز در این محیط اجرا نشده است. [شرح](THREE_SESSION_PROGRESS_R507_2026-11-03.md).

**R282.506:** تست تازه‌ای از شما لازم نیست. اگر بعداً از یک رکورد دارای gap شناخته‌شده خروجی گرفتید، CSV باید comment شاخص retained داشته باشد و VCD در viewer سازگار ناحیهٔ `X` نشان دهد؛ طول `X` مدت واقعی gap نیست و viewer ممکن است comment را نادیده بگیرد. دادهٔ خروجی ممکن است فیلترشده باشد؛ آزمون Windows/برد هنوز انجام نشده است. [شرح](THREE_SESSION_PROGRESS_R506_2026-11-03.md).

**R282.505 — یک بررسی اختیاری، فقط اگر build تازه و فرصت دارید؛ بدون برد:** در Waveform Editor طول را ۹ و نقاط را `0, 0`، `3, 0.6` و `7, 0.8` وارد کنید. `Monotone cubic` را انتخاب و Build بزنید؛ anchorها حفظ می‌شوند و نمونهٔ شاخص ۱ حدود `0.2547` است؛ `Smooth` قدیمی برای همان نمونه حدود `0.15` می‌دهد. هشدار اختلاف انتهای جدول و wrap باید دیده شود. در صورت داشتن جدول قابل Compute با حداقل ۱۶ نمونه، DC shift را خاموش کنید: متن باید OFF و «plan preview, not a pin measurement» را بگوید؛ روشن‌کردن مقدار shift را نشان می‌دهد. ارسال به DAC، کابل یا اندازه‌گیری لازم نیست. تنظیمات ممکن است تا Send عوض شوند و این بررسی پذیرش WPF یا برد نیست؛ کارت‌های قدیمی را تکرار نکنید. [شرح](THREE_SESSION_PROGRESS_R505_2026-11-03.md).

**R282.504:** برای محافظ parser تست دستی جدید لازم نیست؛ تست‌های قبلی را تکرار نکنید. سازگاری firmware و STOP روی برد هنوز تأیید نشده است.

**R282.503:** برای اصلاح ابزار static تست تازهٔ کاربر لازم نیست؛ کارت R502 پایین فقط اختیاری است و تست قبلی را تکرار نکنید.

**R282.502 — یک تست اختیاری، فقط با build تازه و بدون برد:** در Waveform Editor طول بالایی را ۲ و نقاط را دو خط `0, 0` و `1, 1` بگذارید و Build from points بزنید؛ Boundary را `Periodic (loop)`، طول Resample را ۴ کنید و Resample بزنید. انتظار: چهار مقدار `0, 0.5, 1, 0.5`، طول بالایی ۴ و Undo فعال. با تنظیم پیش‌فرض scale=1، offset=0، invert و range خاموش، Export CSV اختیاری همین مقادیر را نشان می‌دهد. Undo، انتخاب `Endpoints (one-shot)` و Resample دوباره انتظار `0, 1/3, 2/3, 1` دارد. نرخ نمونه عوض نمی‌شود و دورهٔ خروجی با طول تغییر می‌کند؛ این تست پذیرش DAC نیست. تست‌های قبلی را تکرار نکنید.

**R282.501:** تست تازهٔ دستی برای parser لازم نیست؛ موارد قبلی معوق یا اختیاری‌اند و پاس Windows/برد فرض نمی‌شوند.

**R282.500:** برای اصلاح helper لاجیک تست تازهٔ دستی لازم نیست؛ همان کارت اختیاری ظاهر پایین فقط اگر فرصت و build جدید دارید است و پاس Windows یا برد محسوب نمی‌شود.

**R282.499 — یک بررسی اختیاری، فقط اگر فرصت و build جدید دارید:** بدون برد و بدون تکرار تست‌های قبلی، در Measurement Suite متن ENOB را در نمایش و انتخابگرها ببینید که «input amplitude» و نبود تصحیح full-scale را می‌گوید؛ در Signal Lab گزینهٔ آماری نویز فقط در صورت نیاز و با پیش‌نمایش قابل مشاهده است؛ پنجرهٔ کوتاه RMS دقیق نمی‌دهد. سپس در Digital Output پیش‌نمایش SPI ‏۲۵۰ kHz باید word rate ‏۱ MHz و راهنمای ۸/۱۰ MS/s را نشان دهد. این فقط بررسی ظاهری/پیشنهاد است، نه تست wire؛ به‌ویژه نرخ بالاتر را بدون تأیید توان و پیوستگی دستگاه تحمیل نمی‌کند. آزمون‌های قبلی موفق یا معوق را تکرار نکنید. [شرح](THREE_SESSION_PROGRESS_R499_2026-11-03.md).

> **R282.498:** تست صف LA و self-test مدل گذشت؛ پذیرش Windows/برد باز است و فعلاً تست تکراری یا کرش خواسته نمی‌شود. [شرح](THREE_SESSION_PROGRESS_R498_2026-11-03.md).

> **R282.497:** تست Scope و UDP در مدل گذشت؛ پذیرش Windows/برد هنوز باز است. اکنون تست تکراری یا پیگیری کرش لازم نیست. [شرح](THREE_SESSION_PROGRESS_R497_2026-11-03.md).

> **R282.496:** آزمون‌های آماری و وابستگی مصنوعی گذشتند؛ Windows/برد برای نسخهٔ حاضر تأیید نشده و هیچ تست یا تکرار تازه‌ای الزام نیست. [شرح](THREE_SESSION_PROGRESS_R496_2026-11-03.md).

> **وضعیت R282.495:** کاربر پیگیری کرش را فعلاً کنار گذاشته است؛ کارت dump زیر تاریخی است و اقدام یا تکرار تستی خواسته نمی‌شود. نتیجهٔ تازهٔ Core ‏5127/0 بدون نسخه/skip ثبت شد؛ تأیید برد یا Windows برای نسخهٔ حاضر نیست. [شرح](THREE_SESSION_PROGRESS_R495_2026-11-03.md).

> **نکته:** کارت‌های قدیمی پایین سابقه‌اند؛ اظهارنظرهای قطعی تاریخی دربارهٔ مقصر کرش یا درخواست‌های بازتولید، حکم کنونی یا دستور تازه نیستند. شواهد رویداد جدید در [گزارش کرش](CRASH_STOP_EVIDENCE_2026-11-02.md) است.

> **وضعیت تازه:** کاربر رفع مشکل ۸‌بیت و <code dir="ltr">Core self-test — Passed: 5127 Failed: 0</code> را گزارش کرده؛ `error.txt` تازه نیز startup ‏R282.486 و خلاصهٔ 5127/0 را در یک جریان نشان می‌دهد، ولی فهرست skipها، firmware و اتصال قطعی آن جریان به Event معلوم نیستند. فایل قدیمی self-test با دو skip جداست. تکرار START یا self-test خواسته نمی‌شود.

> **R282.494، تاریخی:** شش راند نرم‌افزاری انجام شده، اما build/اجرای Windows/WPF و برد تأیید نشده‌اند. تنها کارت اختیاری فعلی جست‌وجوی dump موجود است؛ تست‌های موفق را تکرار نکنید. [جزئیات و باقیمانده](INTEGRITY_PROGRESS_R489_R494_2026-11-03.md).

> **R282.488:** آزمون تازه‌ای برای اجرا لازم نیست؛ با وجود قابلیت آزمایشی cursor، تست‌های موفق قبلی را تکرار نکنید. تنها بررسی زیر اختیاری است و نه build، flash یا بازتولید کرش می‌خواهد. [جزئیات](ADC_TIMELINE_NATIVE_R488_2026-11-02.md).

## کارت تاریخی — بررسی dump (فعلاً معوق با خواست کاربر)

بدون build، نصب، دستکاری رجیستری یا تکرار کرش، در File Explorer دو پوشهٔ `C:\OcsFFT-Dumps` و `%LOCALAPPDATA%\CrashDumps` را باز کن؛ اگر قبلاً پوشهٔ سفارشی داشته‌ای آن را هم ببین. دنبال `Enf.OcsFFT.App.exe.47260.dmp` یا dump مشابه همان برنامه بگرد. زمان Event برابر `2026-11-02T18:38:54Z` است؛ اگر ساعت ویندوز UTC+03:30 بوده، حوالی **۲۲:۰۸:۵۴ محلی** است. زمان ذخیرهٔ فایل می‌تواند بعد از رویداد باشد. PID به‌تنهایی هویت قطعی نیست و نام سفارشی ممکن است فرق کند. اگر فایل احتمالی بود، فقط نام، زمان و اندازه را بگو؛ اگر نبود بگو در این پوشه‌ها چیزی پیدا نشد. نه فایل‌ها را پاک کن و نه کرش را عمداً تکرار کن.

**حریم خصوصی:** dump کامل می‌تواند دادهٔ شخصی و حافظهٔ برنامه را داشته باشد؛ آن را بدون رضایت و بررسی در GitHub یا کانال عمومی منتشر نکن. متن تحلیل نیز می‌تواند حساس باشد. [جزئیات اختیاری B43](B43_CRASH_EVIDENCE_KIT.md). نبود فایل در این دو پوشه به‌تنهایی ثابت نمی‌کند هیچ مکان سفارشی یا جمع‌آوری دیگری وجود ندارد.

## کارت پیشین — مشاهدهٔ عرض واقعی ADC، اختیاری

این کارت قبلی برای گزارش `R282.486` باقی مانده و اکنون درخواست فعال این راند نیست؛ انجام یا تکرارش الزامی نیست.


۱. فقط اگر فرصت داشتی، نسخهٔ تازهٔ شاخه را با روش معمول خودت در Windows بساز و اجرا کن؛ در زمان این کارت شناسهٔ برنامه `R282.486` بود؛ نسخهٔ بعدی را از build جاری بررسی کن. این ساخت فقط برنامهٔ PC را عوض می‌کند، نه firmware برد؛ برای این کارت فلش لازم نیست. اگر ساخت شکست خورد، متن خطا را بفرست و مرحلهٔ بعد را انجام نده.

۲. در Scope برای یک کانال موجود، حالت `RAW` و رزولوشن `10-bit` را انتخاب کن؛ گزینهٔ `Packed RAW (experimental)` را پس از K روشن کن و `Run` را بزن. به عبارت `wire:` کنار همان گزینه در حین اجرا نگاه کن و متن یا عکس آن را بفرست؛ سپس `Stop` کن. تجهیزات یا سیگنال خارجی لازم نیست.

**انتظار:** اگر firmware فعلی قابلیت را مذاکره و packet تأییدشده ارسال کند، `PACKED-v1 / 10b N · escape 16b M samples/ch` ظاهر می‌شود. اگر `N > 0` باشد واقعاً نمونه‌های ۱۰بیتی در packetهای پذیرفته‌شده دیده شده‌اند؛ `M > 0` نشان‌دهندهٔ escape بدون برش داده است. `waiting for data` یعنی هنوز دادهٔ قابل‌قبول دیده نشده و `LEGACY` یعنی در این نشست مذاکرهٔ packing فعال نشده است؛ این دو خودبه‌خود شکست تست یا علت سخت‌افزاری را ثابت نمی‌کنند. تیک، ACK یا شمارنده‌ها اثبات zero-loss، throughput یا گذر از wrap نیستند. اگر firmware قدیمی است، انتظار `LEGACY` طبیعی است و نیازی به فلش برای این کارت نیست.

## کارت تاریخی — build ویندوز و یک نمای Logic، قبلاً گزارش‌شده

۱. در صورت فرصت، آخرین نسخهٔ شاخهٔ <code dir="ltr">arena/bd917ae7-projech-ocsfft</code> را بدون از دست دادن تغییرات محلی بگیرید و در PowerShell از ریشهٔ مخزن اجرا کنید:

```powershell
dotnet build OcsFFT_Solution\OcsFFT.sln -c Debug -p:EnableNet10=true
```

**انتظار:** build موفق و شش هشدار `CS0649` قبلی دیگر تکرار نشوند. اگر خطا بود، فقط شمارهٔ گام و متن خطا را بفرستید و گام ۲ لازم نیست. این build فقط PC است؛ firmware برد را تغییر نمی‌دهد و فلش خواسته نشده است.

۲. برنامهٔ ساخته‌شده را اجرا کنید. در Logic Analyzer اگر Live روشن است آن را متوقف کنید؛ در بخش Capture، منبع `Board capture — live, the logic engine` و عمق `1,000` را انتخاب و اگر `trigger` تیک دارد خاموش کنید. یک `Capture` بگیرید و پس از نمایش رکورد، `Native snapshot` را بزنید. اگر پیام سقف 8192 نمونه آمد، کمی بیشتر zoom و دوباره همان دکمه را بزنید.

```powershell
& ".\OcsFFT_Solution\src\OcsFFT.App\bin\Debug\net472\Enf.OcsFFT.App.exe"
```

**انتظار:** پنجرهٔ مستقل با `SOURCE: LOGIC ANALYZER FILTERED CAPTURE` باز شود، چارت اصلی باقی بماند و فقط خطوط مجاز/نمایان Port H دیده شوند؛ Port D و خطوط بدون اتصال فعال نشوند. drag چپ برای جابه‌جایی و drag راست برای zoom کار کند. نیازی به سیگنال یا تجهیزات خارجی نیست؛ ثابت بودن خطوط بی‌سیگنال طبیعی است. فقط نتیجهٔ همین کارت یا شمارهٔ گام و تفاوت مشاهده‌شده کافی است؛ آزمون‌های قبلی یا self-test تکرار نمی‌شوند.

**ENF directive (2026-09-20, standing):** every time a manual test is asked
for, the request comes as a numbered card — exact steps, exact commands, the
EXPECTED result of each step, nothing else. Never a tangled wall of prose.
If a step's result differs from the expectation, report that step number
and what appeared instead.

## The self-test paste rule (ENF directive)

- `Failed: 0` → reply only "green <passed>/0".
- Failures → copy ONLY the `FAILURES (...)` block at the end of the log
  (between the last two `====` separator lines) and paste that back.
  Never paste the full log — it wastes tokens.

## کارت تاریخی — کنترل اختیاری سلامت ZIP و جدول v0.11

۱. اگر Python 3 روی Windows نصب است و هر زمان مایل بودی، نسخهٔ تازهٔ همین شاخه را بگیر و در PowerShell از ریشهٔ مخزن اجرا کن:

```powershell
py -3 tools\DebugsV011Audit\verify.py
```

**انتظار:** پایان خروجی `AUDIT PASS` و ردیف `162 status rows` دیده شود؛ این فقط CRC/hash، تطبیق ورودی و پوشش سند است. نبود Python، یا اجرا نکردن این کارت، مشکل یا failure محصول نیست. نسخهٔ جدید ابزار تفاوت پایان‌خط Windows و BOM را می‌پذیرد. اگر همچنان `[FAIL] selftest.txt CONTENT changed` دیدی، محتوای گزارش محلی پس از این همسان‌سازی با گزارش ثبت‌شده فرق دارد؛ فایل `selftest.txt` را بدون بازنویسی برای بررسی بفرست، نه اینکه شکست محصول فرض شود.

۲. فقط اگر برنامه خطا داد، خط `[FAIL]` را بفرست؛ نیازی به self-test مجدد، اتصال اضافه یا ارسال log کامل نیست. این کارت کارکرد نرم‌افزار یا سخت‌افزار را تأیید نمی‌کند.

---

## کارت تاریخی — Signal Lab و sideband، `R282.484`، اختیاری

۱. هر زمان فرصت داشتی آخرین نسخهٔ همین شاخه را بگیر و در Windows از ریشهٔ مخزن اجرا کن:

```powershell
dotnet build OcsFFT_Solution\OcsFFT.sln -c Release
```

**انتظار:** `Build succeeded`. اگر خطا بود، شمارهٔ گام و پیام کافی است؛ گام بعد لازم نیست. این build در sandbox اجرا نشده است.

۲. برنامه را اجرا کن، از **Tools → Run self-test…** در `Section` گزینهٔ **Signal Lab** را انتخاب و **Run tests** را بزن.

```powershell
& ".\OcsFFT_Solution\src\OcsFFT.App\bin\Release\net472\Enf.OcsFFT.App.exe"
```

**انتظار، نه نتیجهٔ تأییدشده:** سربرگ `R282.484` و `Failed: 0`؛ skipped شدن بخش‌های دیگر طبیعی است. این تست فقط fixture نرم‌افزاری است، نه SPI، برد یا اندازه‌گیری فیزیکی.

۳. در صورت موفقیت `R282.484، Signal Lab، <passed>/0، <skipped> skipped` را بفرست؛ در صورت شکست فقط بلوک `FAILURES` و نسخه، یا برای خطای build شمارهٔ گام و پیام را بفرست. تست‌های قدیمی لازم نیست.

---

## کارت تاریخی — منشأ demo در MSO، `R282.476`، اختیاری

۱. هر زمان فرصت داشتی آخرین نسخهٔ همین شاخه را بگیر و از ریشهٔ مخزن روی Windows اجرا کن:

```powershell
dotnet build OcsFFT_Solution\OcsFFT.sln -c Release
```

**انتظار:** `Build succeeded`. اگر خطا بود، همان خطا و شمارهٔ گام کافی است؛ ادامه لازم نیست. این build در sandbox انجام نشده است.

۲. برنامهٔ ساخته‌شده را با دستور زیر اجرا کن و از **View → Mixed Signal — analog + digital, one timebase…** پنجرهٔ MSO را باز کن. در `SOURCE` گزینهٔ **Synthetic Demo (777 Hz coherent)** را انتخاب و **Single** را بزن.

```powershell
& ".\OcsFFT_Solution\src\OcsFFT.App\bin\Release\net472\Enf.OcsFFT.App.exe"
```

**انتظار:** نمودار demo ظاهر شود و در نوار وضعیت عبارت `synthetic demo` دیده شود؛ این دادهٔ برد نیست.

۳. **Save…** را بزن و با نامی تازه فایل را ذخیره کن؛ سپس **Open…** را بزن و همان فایل جدید را باز کن.

**انتظار:** نمودار باز شود و نوار وضعیت هم `synthetic demo` و هم `unverified source label` را نشان دهد. این فایل نمای مشتق‌شده است نه نسخهٔ lossless یا capture فیزیکی. اگر متفاوت بود، شمارهٔ گام، متن پیام و نسخه را بفرست؛ در صورت موفقیت فقط «MSO demo R282.476 درست بود» کافی است.

---

## کارت تاریخی — فقط بخش نرم‌افزاری SPI / decoder در `R282.466`، اختیاری

۱. هر زمان فرصت داشتی نسخهٔ تازهٔ همین شاخه را بگیر و از ریشهٔ مخزن در Windows اجرا کن:

```powershell
dotnet build OcsFFT_Solution\OcsFFT.sln -c Release
```

**انتظار:** `Build succeeded`. اگر خطا بود، همان خطا را بفرست و ادامه لازم نیست. این build در sandbox اجرا نشده است.

۲. `OcsFFT_Solution\src\OcsFFT.App\bin\Release\net472\Enf.OcsFFT.App.exe` را اجرا کن؛ از **Tools → Run self-test…**، در `Section` گزینهٔ **Logic analyzer & decoders** را انتخاب و **Run tests** را بزن.

**انتظار، نه نتیجهٔ تأییدشده:** سربرگ `R282.466` و پایان `Failed: 0`؛ skipped شدن بخش‌های دیگر در این اجرای فیلترشده طبیعی است. این گام تست فیزیکی SPI، throughput یا برد نیست.

۳. اگر موفق بود `R282.466، Logic، <passed>/0، <skipped> skipped` را بفرست؛ در صورت شکست، فقط بلوک پایانی `FAILURES` و نسخه را بفرست. اگر build یا باز شدن پنجره خطا داشت، شمارهٔ گام و پیام کافی است.

---

## کارت تاریخی — بخش decoder برای `R282.457`

۱. نسخهٔ تازهٔ همین شاخه را بگیر و از ریشهٔ مخزن روی Windows اجرا کن:

```powershell
dotnet build OcsFFT_Solution\OcsFFT.sln -c Release
```

**انتظار:** `Build succeeded`؛ اگر خطا بود، همان خطا را بفرست و گام بعد لازم نیست. این build در sandbox اجرا نشده است.

۲. فایل `OcsFFT_Solution\src\OcsFFT.App\bin\Release\net472\Enf.OcsFFT.App.exe` را اجرا کن؛ از **Tools → Run self-test…**، در `Section` گزینهٔ **Logic analyzer & decoders** را انتخاب و **Run tests** را بزن. **انتظار، نه نتیجهٔ تأییدشده:** سربرگ `R282.457` و پایان `Failed: 0`؛ بخش‌های دیگر عمداً skipped هستند. این فقط یک تست نرم‌افزاری برای تغییرات جدید است، نه capture از برد.

۳. اگر صفر بود `R282.457، Logic، <passed>/0، <skipped> skipped` را بفرست؛ در غیر این صورت فقط بلوک انتهایی `FAILURES` و شمارهٔ نسخه را بفرست. در صورت خطای build/پنجره، شمارهٔ گام و پیام خطا کافی است.

---

## کارت تاریخی — اختیاری SPI / Scope / Measurement / FFT (`R282.440`)

**پیش‌نیاز مشترک ۰.** هر زمان فرصت داشتی، از ریشهٔ همین شاخه در Windows بساز:

```powershell
dotnet build OcsFFT_Solution\OcsFFT.sln -c Release
```

**انتظار:** `Build succeeded`. سپس `OcsFFT_Solution\src\OcsFFT.App\bin\Release\net472\Enf.OcsFFT.App.exe` را اجرا کن. در صورت خطای build، همان خطا را بفرست و بقیه لازم نیست. خود این build در محیط ایجنت اجرا نشده است.

**۱. SPI پیش‌نمایش، بدون فعال‌کردن خروجی.** از **View → Digital Output** وارد تب **Encoders** شو؛ `SPI Master (SCLK + MOSI + CS)` را انتخاب کن. preset دو command دارد. در `SPI Clock Mode`، Mode 0 را انتخاب و **Verify** را بزن؛ سپس Mode 1، 2 و 3 را یکی‌یکی انتخاب و Verify کن. **انتظار:** برای هر mode عبارت `Synthetic preview decoder: PASS` و `pin waveform not measured` دیده شود؛ داده و مرزها مربوط به پیش‌نمایش‌اند. **Run TX را نزن**؛ این گام روی پایهٔ برد چیزی اندازه نمی‌گیرد و نیازی به سیم‌کشی ندارد. اگر انتخاب pin/timer خطا داد، همان پیام را گزارش کن.

**۲. تریگر Scope، کنترل بدون فرض موج معلوم.** در **View → Oscilloscope** و پنل Trigger، `Nth edge`، جهت `Both` و `N=2` را انتخاب کن. **انتظار:** پیام قبلی `Nth edge needs Rising or Falling (not Both)` دیده نشود. سپس نوع `Glitch` را انتخاب و گزینه‌های `Positive`، `Negative` و `Either` را ببین؛ **انتظار:** انتخاب‌ها قابل تغییر باشند و پیش‌فرض جدید Either است. برای این کنترل نیازی به Run یا پالس خارجی نیست؛ بدون پالس شناخته‌شده درستی trigger فیزیکی یا polarity در برابر invert اثبات نمی‌شود.

**۳. Measurement دمو.** در **View → Measurement Suite**، اگر Live فعال است آن را متوقف کن؛ منبع `Demo: IEEE 1241 12-Bit Sine` و عمق پیش‌فرض را انتخاب و **Capture** بزن. اگر ستون راست پنهان است با **Hist & Log** آن را باز کن. در بخش `ACQUISITION STATISTICS`، `Frequency (Hz)` را انتخاب کن؛ **انتظار:** `N = 1` دیده شود. **Fit** یا تغییر `Ref` به `Demo ≈−45° Ref` نباید N را اضافه کند؛ برای مرجع دمو برچسب `approximate circular synthetic reference` انتظار می‌رود، نه مرجع واقعی. سپس **Reset Stats**: **انتظار:** `N = 0`؛ یک **Capture** تازه: `N = 1`. اگر به‌جای مرجع دمو، `Scope Tap CH1` را روی primary دمو انتخاب کنی، نتیجهٔ dual باید `unavailable or source/window/rate mismatch` باشد. دمو، تأیید هم‌زمانی دو کانال یا اندازه‌گیری فیزیکی نیست.

**۴. FFT بومی اختیاری با دادهٔ موجود.** اگر Scope متصل همین حالا داده دارد، آن را Run کن و در **View → FFT Analyzer**، `Live scope ▶` را بزن؛ یا فایل `.enfcap` موجود خودت را باز و **Analyze** کن. با نمای طیفی حداکثر ۸۱۹۲ bin، **Native spectrum…** را بزن؛ **انتظار:** پنجرهٔ مستقل `R282.440` با `SOURCE: FFT ANALYSIS` و `Original bins …` باز شود و نمودار اصلی باقی بماند. drag چپ پنجرهٔ بومی را حرکت می‌دهد، drag راست zoom می‌کند؛ **Select max in view** شمارهٔ bin اصلی را می‌گوید. اگر محدوده بیش از ۸۱۹۲ bin است باید درخواست zoom ببینی، نه برش بی‌خبر. این صرفاً snapshot است و live update ندارد؛ دادهٔ برد و صحت فیزیکی را ثابت نمی‌کند.

اگر بخشی را آزمودی و نتیجه متفاوت بود، فقط شمارهٔ بخش/گام و پیام یا رفتار دیده‌شده را بفرست. هیچ نتیجه‌ای را به‌جای کاربر پاس فرض نکن.

---

## کارت تاریخی — اختیاری، فقط preview دیجیتال MSO (`R282.434`)

۰. هر وقت فرصت داشتی، از ریشهٔ همین شاخه روی Windows اجرا کن:

```powershell
dotnet build OcsFFT_Solution\OcsFFT.sln -c Release
```

**انتظار:** `Build succeeded`. برنامه را اجرا کن. این build هنوز اینجا اجرا نشده است.

۱. در **View → Mixed Signal**، `SOURCE` را **Synthetic Demo (777 Hz coherent)** و `DEPTH` را **Samples / 1024** انتخاب و **Single** را بزن. **انتظار:** نمودار اصلی دمو را نشان دهد؛ داده مصنوعی است و سیگنال یا تجهیزات خارجی لازم ندارد.

۲. **Native 2D · digital slice** را بزن. **انتظار:** پنجرهٔ جدا با `R282.434` و `SOURCE: MSO ALIGNED DIGITAL VIEW` باز شود؛ هشدار timing/continuity نامعلوم دیده شود و نمودار اصلی باقی بماند. روی برد فعلی Port D و خطوط بدون اتصال ظاهر فعال نگیرند. اگر نما بیش از 8192 نمونه دارد، پیام درخواست zoom انتظار می‌رود.

۳. در پنجرهٔ جدید drag چپ برای حرکت و drag راست برای zoom را امتحان کن و یک بار `D0: ON` را بزن. **انتظار:** فقط نمای کپی حرکت/zoom کند و D0 در همین پنجره مخفی شود؛ نمودار اصلی و داده تغییر نکنند. پنجره را ببند.

اگر تست کردی و نتیجه متفاوت بود، فقط شمارهٔ گام و آنچه دیدی را بگو. این کارت پیوستگی، دقت زمانی، decoder یا capture واقعی برد را اثبات نمی‌کند.

---

## کارت تاریخی — اختیاری، MSO مصنوعی و جدول Signal Lab (`R282.433`)

۰. فقط هر وقت فرصت داشتی، از ریشهٔ همین شاخه روی Windows بساز:

```powershell
dotnet build OcsFFT_Solution\OcsFFT.sln -c Release
```

**انتظار:** `Build succeeded`. این build هنوز انجام نشده است. برنامه را اجرا کن.

۱. در **View → Mixed Signal**، `SOURCE` را روی **Synthetic Demo (777 Hz coherent)** و `DEPTH` را روی **Samples / 1024** بگذار و **Single** را بزن. **انتظار:** نمودار اصلی MSO دادهٔ دمو نشان دهد؛ این داده ساختگی است و به برد وابسته نیست.

۲. **Native 2D · analog slice** را بزن. **انتظار:** پنجرهٔ جدا با `R282.433` و `SOURCE: MSO ALIGNED ANALOG VIEW` باز شود؛ نام دمو و هشدار timing/continuity نامعلوم دیده شوند و نمودار اصلی همچنان باقی بماند. اگر بیش از 8192 نمونه در نماست، پیام درخواست zoom انتظار می‌رود، نه برش پنهان.

۳. در پنجرهٔ بومی، drag چپ را برای حرکت و drag راست را برای زوم امتحان کن؛ **انتظار:** فقط نمای کپی‌شده حرکت/زوم کند و نمودار اصلی و دادهٔ دمو تغییر نکنند. پنجره را ببند.

۴. در **View → Signal Lab**، `Kind` را روی **Arbitrary (table)** بگذار و جدول را موقتاً `0, bad, 1` کن. **انتظار:** زیر جدول `Invalid table` و `item 2` ظاهر شود؛ مقدار بد نباید بی‌صدا حذف شود. سپس جدول را به `0, 0.5, 1` برگردان؛ خطا باید رفع شود. این تست خروجی برد را فعال نمی‌کند.

اگر زمانی تست کردی و نتیجه متفاوت بود فقط شمارهٔ گام و پیام/رفتار را بگو. این کارت START، measurement دقیق، پیوستگی یا firmware برد را ثابت نمی‌کند.

---

## کارت تاریخی — اختیاری، Arb و چارت موازی (`R282.432`)

۰. فقط هر وقت فرصت داشتی، نسخهٔ همین شاخه را روی Windows بساز:

```powershell
dotnet build OcsFFT_Solution\OcsFFT.sln -c Release
```

**انتظار:** `Build succeeded`. برنامه را اجرا کن؛ عنوان preview باید `R282.432` باشد. این گام هنوز انجام نشده است.

۱. از منوی **View → Arbitrary waveform editor**، کانال A را انتخاب کن. `fs (Hz)` را `1000`، `Length` را `16` و `f(t)` را `t` بگذار و **Generate from expression** را بزن. سپس **Native raw preview** را باز کن. **انتظار:** `SOURCE: ARB EDITOR RAW TABLE`، `16 original samples per series`، `1000 samples/s` و خط صعودی دیده شوند. پنجره را ببند.

۲. در `TABLE OPS + MATH` دکمهٔ **Reverse** را بزن و دوباره **Native raw preview** را باز کن. **انتظار:** همان ۱۶ نمونه با خط نزولی دیده شوند. پنجره را ببند.

۳. **Undo** را بزن و preview جدید را باز کن؛ **انتظار:** خط دوباره صعودی و نرخ همان `1000 samples/s` باشد. پنجره را ببند؛ **Redo** و سپس preview را بزن؛ **انتظار:** خط دوباره نزولی باشد. تنظیمات خروجی مانند scale/offset جزو Undo نیستند؛ پنجرهٔ بازشده نیز خودکار refresh نمی‌شود.

اگر نتیجه متفاوت بود، فقط شمارهٔ گام و آنچه دیدی را بگو. این کارت تست برد، دقت پین، START یا عملکرد رندر واقعی را ثابت نمی‌کند.

---

## کارت تاریخی — اختیاری و معوق، بازرسی فیلتر و pose مصنوعی (`R282.419` تا `R282.425`)

۰. هر وقت فرصت داشتی، برنامه را ببند و تغییرات همین شاخه را بگیر. در PowerShell از ریشهٔ پروژه اجرا کن:

```powershell
dotnet build OcsFFT_Solution\OcsFFT.sln -c Release
```

**انتظار:** `Build succeeded`. اگر خطا دیدی، متن آن را بفرست و ادامه نده. سپس `OcsFFT_Solution\src\OcsFFT.App\bin\Release\net472\Enf.OcsFFT.App.exe` را باز کن؛ عنوان پنجرهٔ preview باید `R282.425` باشد.

۱. از **View → ENF Chart Lab**، **Filter preview TEST** را بزن. در پنجرهٔ مستقل `Sample Hz` را `0` بگذار و **Find nearest** بزن؛ **انتظار:** منبع `SYNTHETIC LAB TEST`، تعداد `257 original points` و `index 0 ... 0 Hz · −∞ dB` دیده شود؛ راهنمای فرکانس هست، اما نقطهٔ Y ساختگی نیست. **Next sample** را بزن؛ **انتظار:** `index 1 ... 93.75 Hz` و نقطهٔ متناهی دیده شود. `-1` بنویس و دوباره **Find nearest** بزن؛ **انتظار:** `Query refused` و انتخاب نمونهٔ ۱ حفظ شود.

۲. **Appearance: SHOW**، **Y axis: RIGHT**، **Gutter +**، **Grid: ON** و **Border: ON** را بزن؛ **انتظار:** محور به چپ برود، `Gutter +10 DIP` و Grid/Border خاموش شوند. **Palette: COOL** را دو بار و **Response: LINE** را یک بار بزن؛ **انتظار:** `PHOSPHOR` و `POINTS`؛ انتخاب نمونه و نمای قبلی بمانند. اینها فقط ظاهرند.

۳. preview مصنوعی را ببند. از **View → Filter Designer** با مقادیر پیش‌فرض **Compute response** و سپس **Native preview…** را بزن؛ **انتظار:** نمودار اصلی بماند و preview مجزا `SOURCE: FILTER DESIGNER` و `fc 6000 Hz` نشان دهد. `Sample Hz` را `6000` بگذار و **Find nearest** بزن؛ **انتظار:** `index 64 ... 6000 Hz`. در Filter Designer مقدار cutoff را `9000` کن و **Compute response** بزن؛ **انتظار:** preview هنوز `fc 6000 Hz` باشد. سپس در preview **Refresh snapshot** را بزن؛ **انتظار:** `fc 9000 Hz` و `sample selection cleared`.

۴. preview را ببند و در Lab **Robot TEST ↓** را بزن. زاویه‌های `Yaw`, `Shoulder`, `Elbow`, `Wrist` را به‌ترتیب `0`, `90`, `-90`, `0` بنویس و **Apply SIM pose** بزن؛ **انتظار:** پیام `SIM pose applied locally only` و در متن وضعیت `simulated TCP (0.64, 0, 0.84) scene units` دیده شود. این مختصات در واحد اختیاری صحنه است؛ نمای مصنوعی اتصال یا حرکت ربات نیست.

۵. مقدار `Yaw` را `181` بگذار و **Apply SIM pose** بزن؛ **انتظار:** `SIM pose refused` و `previous pose remains`، بدون تغییر وضعیت. **Load SIM angles** را بزن؛ **انتظار:** چهار ورودی به `0`, `90`, `-90`, `0` برگردند و `nothing applied or sent` دیده شود. محدودهٔ ±۱۸۰ فقط حد عددی دمو است، نه حد فیزیکی.

اگر خواستی فقط شمارهٔ مرحله و `OK` یا آنچه متفاوت بود را بگو. این کارت اختیاری است؛ برد، ربات واقعی، تجهیزات اضافه و تکرار تست‌های معوق لازم نیستند.

## Previous card — معوق، پیش‌نمایش فیلتر و ربات آفلاین (`R282.412` تا `R282.418`)

۰. هر وقت فرصت داشتی برنامه را ببند، تغییرات همین شاخه را دریافت کن و در PowerShell از ریشهٔ پروژه اجرا کن:

```powershell
dotnet build OcsFFT_Solution\OcsFFT.sln -c Release
```

**انتظار:** `Build succeeded`. اگر خطا دیدی، متن آن را بفرست و ادامه نده. سپس `OcsFFT_Solution\src\OcsFFT.App\bin\Release\net472\Enf.OcsFFT.App.exe` را باز کن.

۱. از منوی **View → Filter Designer**، پیش از محاسبه **Native preview…** را بزن؛ **انتظار:** پیام `Compute a successful response`. با مقادیر پیش‌فرض **Compute response** و سپس **Native preview…** را بزن؛ **انتظار:** نمودار اصلی باقی بماند و پنجرهٔ مجزای `R282.418` با `SOURCE: FILTER DESIGNER`، `fc 6000 Hz` و `257 original points` باز شود. این خروجی محاسبه است، نه دادهٔ برد یا measurement.

۲. در پنجرهٔ جدید **Zoom +** را بزن؛ در Filter Designer مقدار `cutoff` را `9000` کن و **Compute response** را بزن. **انتظار:** پیش‌نمایش هنوز `fc 6000 Hz` را نشان دهد. در پیش‌نمایش **Refresh snapshot** را بزن؛ **انتظار:** `fc 9000 Hz` و `custom view retained` با هشدار احتمال `clipped` دیده شود. **Fit response** را بزن؛ **انتظار:** نمای کامل پاسخ جدید بازگردد.

۳. در Filter Designer مقدار `fs` را `1e308` بگذار و **Compute response** را بزن؛ **انتظار:** پیام `Response failed` و نمودار قبلی باقی بماند. در پیش‌نمایش **Refresh snapshot** را بزن؛ **انتظار:** همچنان `fc 9000 Hz` دیده شود. مقدار `fs` را به `48000` برگردان. این ورودی فقط برای آزمون رد خطای عددی است.

۴. از **View → ENF Chart Lab**، دکمهٔ **Filter preview TEST** را بزن؛ **انتظار:** پنجرهٔ مستقل، `SOURCE: SYNTHETIC LAB TEST`، تعداد `−∞ 1` و `unknown 0` و یک فلش پایین در DC داشته باشد و **Refresh snapshot** غیرفعال باشد. این داده مصنوعی است.

۵. پنجرهٔ preview مصنوعی را ببند و در Lab **Robot TEST ↓** را بزن؛ **انتظار:** بخش جداگانهٔ ربات آفلاین با شبکه و برچسب‌های `BASE X/Y/Z` و `TCP (sim)` دیده شود. **Robot grid: ON** و **Robot labels: ON** را خاموش و دوباره روشن کن؛ **انتظار:** فقط شبکه و برچسب‌ها تغییر کنند، نه pose یا دوربین. شبکه مرز کاری یا ایمنی نیست.

فقط شمارهٔ مرحله و `OK` یا آنچه متفاوت بود را بگو. برد، ربات واقعی، تجهیزات اضافی و تکرار تست‌های معوق لازم نیستند.

## Previous card — معوق، شش راند 2D و ربات مصنوعی (`R282.406` تا `R282.411`)

۰. هر وقت فرصت داشتی برنامه را ببند، تغییرات همین شاخه را دریافت کن و از ریشهٔ پروژه در PowerShell اجرا کن:

```powershell
dotnet build OcsFFT_Solution\OcsFFT.sln -c Release
```

**انتظار:** `Build succeeded`. اگر خطا دیدی متن آن را بفرست و ادامه نده. سپس `OcsFFT_Solution\src\OcsFFT.App\bin\Release\net472\Enf.OcsFFT.App.exe` و **ENF Chart Lab** را باز و پنجره را بزرگ کن؛ **انتظار:** عنوان `R282.411`.

۱. **Filter response TEST** را بزن؛ **انتظار:** محور Hz و dB، توضیح `synthetic` و `not board data`، شمار `−∞ 1` و `unknown 0` و یک فلش رو به پایین در DC. دکمه‌های انتخاب bin طیف غیرفعال‌اند.

۲. **FFT 16k paged TEST** را بزن؛ **انتظار:** `FFT page 1/2` و `original bins 0–4096/8193`. **FFT page next** را بزن؛ **انتظار:** `FFT page 2/2` و `original bins 4097–8192/8193`، بدون خط اتصال بین صفحات.

۳. **STFT TEST ↓**، سپس **STFT 256 PAGE** را بزن و یک سلول را کلیک کن؛ **انتظار:** وضعیت، `Ownership probe: time midpoint`، محل ۲۵٪ بازهٔ فرکانس و شمارهٔ سلول Lab و `product CellDb` را نمایش دهد و مقایسه را marker یا measurement نداند.

۴. **3D TEST ↓** و بعد **Robot TEST ↓** را بزن؛ **انتظار:** اول heightfield و سپس بخش جداگانهٔ `ROBOT TEST · OFFLINE SIMULATED SCHEMATIC` دیده شود. در ربات **Robot pose A TEST**، **Robot dots clear**، **Robot dots: OFF** و **SIM yaw +15°** را بزن؛ **انتظار:** `Robot dots: ON`، زاویهٔ yaw تقریباً `0.762 rad` و شمار `1/16 pose snapshots`؛ متن، نقاط را بدون مسیر/زمان/سرعت واقعی معرفی کند.

۵. در قاب ربات با drag چپ جابه‌جا کن، با drag راست به راست/بالا zoom کن، سپس **Robot view reset** را بزن؛ **انتظار:** فقط دوربین ربات حرکت کند و بازنشانی شود، pose عوض نشود و نمای heightfield مستقل بماند. اگر تفاوتی دیدی فقط شمارهٔ مرحله و نتیجهٔ دیده‌شده را بفرست.

## Previous card — معوق، بدون درخواست تکرار (`R282.401` تا `R282.405`)

۰. هر وقت فرصت داشتی برنامه را ببند، تغییرات همین شاخه را دریافت کن و در PowerShell از ریشهٔ پروژه اجرا کن:

```powershell
dotnet build OcsFFT_Solution\OcsFFT.sln -c Release
```

**انتظار:** `Build succeeded`. اگر خطا دیدی متن آن را بفرست و ادامه نده. سپس `OcsFFT_Solution\src\OcsFFT.App\bin\Release\net472\Enf.OcsFFT.App.exe` و **ENF Chart Lab** را باز و پنجره را بزرگ کن؛ **انتظار:** عنوان `R282.405`.

۱. **Protocol TEST**، **Frame first**، **Group first bit** و **Group first marker** را بزن؛ **انتظار:** فریم `ENC G1 0x5`، بیت `G1 b0=1` و marker به نام `G1 mark` انتخاب شوند؛ فریم و مقیاس حفظ شوند.

۲. **UART DEC TEST** را بزن؛ دکمهٔ **Protocol: ALL** را دو بار بزن تا `Protocol: DEC` شود. **Frame first** و سپس **Frame next** را بزن؛ **انتظار:** به‌ترتیب `0x45 'E'` و `0xA5`؛ `group unspecified` و دو دکمهٔ Group غیرفعال، چون decoder گروهی نداده است.

۳. **I2C DEC TEST** را بزن، Protocol را دو بار تا `DEC` و سپس **Frame first**، **Frame next**، **Marker first** و **Marker next** را بزن؛ **انتظار:** فریم‌های `0x50 W` و `0x45 'E'` و markerهای `START` و `STOP`. سپس **I2C DEC gap TEST** و Protocol را دو بار تا `DEC` بزن؛ **انتظار:** `Frame first` غیرفعال و هشدار `discontinuities`، ولی markerهای شرطی همچنان موجودند. ACK این fixture مصنوعی است.

۴. **FFT Hann TEST** و **Spectrum max known** را بزن؛ **انتظار:** `Spectrum bin #32 / 513` و `1500 Hz`. سپس **Bin next** و **Bin center** را بزن؛ **انتظار:** bin `#33` در مرکز X، با همان زوم و محور Y؛ عدد آن اندازه‌گیری کالیبره نیست.

۵. **STFT TEST ↓** و **STFT cells TEST** را بزن؛ در نقشه حدود ۴۳٪ عرض از چپ و ۲۳٪ ارتفاع از پایین کلیک کن؛ **انتظار:** `Cell r7 c20`. **Cell T next** و **Cell fit** را بزن؛ **انتظار:** `c21`، `UNKNOWN GAP`، `fully visible` و برش `0 finite · 32 UNKNOWN`. یک بار دیگر هر دو را بزن؛ **انتظار:** `c22` همچنان UNKNOWN، بدون پرش یا مقدار ساختگی.

۶. **3D TEST ↓**، **3D heights TEST**، **3D top** و **3D points: OFF** را بزن. نزدیک شکاف مرکزی با کشیدن راست به‌سمت راست بزرگ‌نمایی کن؛ روی نقطهٔ وسط، بلافاصله بالای شکاف سه‌درسه کلیک کن؛ **انتظار:** `Selected r9 c19` (اگر `ambiguous` بود بیشتر زوم کن). **3D row +** را بزن؛ **انتظار:** `r10 c19 is UNKNOWN` و انتخاب `r9 c19` حفظ شود. **3D col +** را بزن؛ **انتظار:** انتخاب `r9 c20`، بدون تغییر دوربین یا چارت 2D.

فقط شمارهٔ مرحله و `OK` یا آنچه متفاوت بود را بگو. برد، تجهیزات خارجی و تکرار تست‌های معوق لازم نیستند؛ همهٔ ورودی‌های این کارت مصنوعی‌اند.

## Previous card — پنج راند frame، طیف، STFT و 3D مصنوعی (`R282.396` تا `R282.400`؛ تاریخی، نتیجه گزارش نشده)

۰. هر وقت فرصت داشتی برنامه را ببند، تغییرات همین شاخه را دریافت کن و در PowerShell از ریشهٔ پروژه اجرا کن:

```powershell
dotnet build OcsFFT_Solution\OcsFFT.sln -c Release
```

**انتظار:** `Build succeeded`. اگر خطا دیدی متن آن را بفرست و ادامه نده. سپس `OcsFFT_Solution\src\OcsFFT.App\bin\Release\net472\Enf.OcsFFT.App.exe` و **ENF Chart Lab** را باز و پنجره را بزرگ کن؛ **انتظار:** عنوان `R282.400`.

۱. **Protocol TEST** و **Frame first** را بزن؛ **انتظار:** `Frame: 1/2` و `ENC G1 0x5` و قاب روشن فریم دیده شوند. **Frame highlight: ON** را خاموش و دوباره روشن کن؛ **انتظار:** فقط قاب برجسته حذف و برگردد و انتخاب و موج بمانند.

۲. دوباره **Protocol TEST** و **Click: BIT** را بزن؛ **انتظار:** دکمه `Click: FRAME` شود. در ردیف بالایی حدود ۲۰٪ عرض نمودار از چپ کلیک کن؛ **انتظار:** همان `ENC G1 0x5` انتخاب و برجسته شود، مقیاس عوض نشود. با کشیدنِ چپ، نما حرکت کند نه اینکه انتخاب تازه‌ای ساخته شود.

۳. **FFT Hann TEST** و سپس **Spectrum max known** را بزن؛ **انتظار:** `Spectrum bin #32 / 513`، `1500 Hz` و حلقهٔ همان bin دیده شوند. **Bin next** را بزن؛ **انتظار:** شماره `33` شود. اینها فقط binهای مصنوعی‌اند، نه پیک کالیبره یا اندازه‌گیری.

۴. **STFT TEST ↓** و **STFT cells TEST** را بزن؛ این شبکهٔ نمایشی مصنوعی است، نه خروجی STFT واقعی. در نقشه حدود ۴۳٪ عرض از چپ و ۲۳٪ ارتفاع از پایین کلیک کن؛ **انتظار:** `Cell r7 c20 (page-local)` و قاب دور سلول دیده شود. **Cell T next** را بزن؛ **انتظار:** `c21`، `UNKNOWN GAP` و `0 finite · 32 UNKNOWN` در برش فرکانسی. دوباره بزن؛ **انتظار:** `c22` هم UNKNOWN بماند، نه صفر یا پرش به خانهٔ بعد.

۵. **3D TEST ↓**، **3D heights TEST**، **3D top** و **3D points: OFF** را بزن؛ **انتظار:** نقطه‌ها روشن و متن دکمه `ON` شود. روی یک نقطهٔ واضح کلیک کن؛ **انتظار:** یا `Selected r… c…` و حلقهٔ انتخاب، یا پیام `ambiguous` برای نقاط نزدیک دیده شود؛ در حالت مبهم با کشیدن راست به‌سمت راست زوم کن و دوباره کلیک کن. انتخاب 3D اندازه‌گیری عمق نیست.

فقط شمارهٔ مرحله و `OK` یا آنچه متفاوت بود را بگو. برد، تجهیزات خارجی و تکرار تست‌های معوق لازم نیستند؛ همهٔ ورودی‌های این کارت مصنوعی‌اند.

## Previous card — پنج راند bit، frame، marker، STFT و 3D مصنوعی (`R282.391` تا `R282.395`؛ تاریخی، نتیجه گزارش نشده)

۰. برنامه را ببند، تغییرات همین شاخه را دریافت کن و در PowerShell از ریشهٔ پروژه اجرا کن:

```powershell
dotnet build OcsFFT_Solution\OcsFFT.sln -c Release
```

**انتظار:** `Build succeeded`. اگر خطا دیدی متن آن را بفرست و ادامه نده. سپس `OcsFFT_Solution\src\OcsFFT.App\bin\Release\net472\Enf.OcsFFT.App.exe` و **ENF Chart Lab** را باز و پنجره را بزرگ کن؛ **انتظار:** عنوان `R282.395`.

۱. **Protocol TEST** و سپس **Bit first** را بزن؛ **انتظار:** `G1 b0=1` و `1/6` انتخاب شود. **Bit fit** را بزن؛ **انتظار:** همان بیت و دو مرز صریحش بزرگ شوند، خط انتخاب و ارتفاع ردیف‌ها حفظ شوند.

۲. دوباره **Protocol TEST**، سپس **Frame first** را بزن؛ **انتظار:** `Frame: 1/2`، `ENC G1 0x5` و `group 1`. **Frame next** را بزن؛ **انتظار:** `Frame: 2/2`، `DEC G2 0x3` و `group 2`؛ دکمهٔ Next غیرفعال شود. این پرش اثبات پیوستگی نیست.

۳. دوباره **Protocol TEST** و **Marker first** را بزن؛ **انتظار:** `G1 mark` و `0.17 s` و روی ردیف، خط روشن با حلقه دیده شوند. **Marker highlight: ON** را خاموش و دوباره روشن کن؛ **انتظار:** فقط خط و حلقهٔ برجسته حذف و بازگردند و متن انتخاب و موج بمانند.

۴. **STFT TEST ↓** و **STFT H16 gap** را بزن؛ **انتظار:** `hop=16`، `75% overlap` و `95 frames` و یک ناحیهٔ تیرهٔ نامعلوم (چهار frame مجاور) دیده شود. در نقشه نزدیک ۴۴٪ عرض از چپ کلیک کن؛ **انتظار:** `UNKNOWN GAP` و `0 finite · 33 UNKNOWN`. سپس **STFT H64 gap** را بزن؛ **انتظار:** `hop=64`، `0% overlap`، `24 frames` و متن خارج‌بودن ۳۲ نمونهٔ انتهایی از پنجرهٔ کامل؛ یک نوار نامعلوم دیده شود.

۵. **3D TEST ↓** و **3D STFT gap** را بزن؛ **انتظار:** `66 UNKNOWN vertices` و `1518 finite source vertices before clipping` و هیچ خط عبوری از gap. **3D points: OFF** را بزن؛ **انتظار:** نقطه‌های رأس متناهی دیده شوند و متن دکمه `ON` شود. دوباره بزن؛ **انتظار:** نقطه‌ها پنهان شوند و خطوط بمانند.

فقط شمارهٔ مرحله و `OK` یا آنچه متفاوت بود را بگو. برد، تجهیزات خارجی و تکرار تست‌های معوق لازم نیستند؛ همهٔ ورودی‌های این کارت مصنوعی‌اند.

## Previous card — پنج راند bit، FFT و 3D مصنوعی (`R282.386` تا `R282.390`؛ تاریخی، نتیجه گزارش نشده)

۰. برنامه را ببند، تغییرات همین شاخه را دریافت کن و در PowerShell از ریشهٔ پروژه اجرا کن:

```powershell
dotnet build OcsFFT_Solution\OcsFFT.sln -c Release
```

**انتظار:** `Build succeeded`. در صورت خطا متن آن را بفرست و ادامه نده. سپس `OcsFFT_Solution\src\OcsFFT.App\bin\Release\net472\Enf.OcsFFT.App.exe` و **ENF Chart Lab** را باز و پنجره را بزرگ کن. **انتظار:** عنوان `R282.390`.

۱. **Protocol TEST** را بزن و در ردیف بالایی، حدود ۱۰٪ عرض نمودار از سمت چپ یک کلیک کن. **انتظار:** کادر bit انتخاب شود و متن `Bit: ENC`، `G1 b0=1`، `1/6` و `not acquisition or measurement` دیده شود؛ کلیک، مقیاس را تغییر نمی‌دهد.

۲. **Bit next** را یک بار بزن. **انتظار:** `G1 b1=0` و `2/6`. دو بار دیگر بزن؛ **انتظار:** `Bit: DEC`، `G2 b0=0` و `4/6` بدون تغییر مقیاس زمان. **Bit prev** را بزن؛ **انتظار:** `G1 b2=1` و `3/6`. پرش از gap اثبات پیوستگی نیست.

۳. **Bit highlight: ON** را خاموش و دوباره روشن کن. **انتظار:** فقط کادر روشن انتخاب حذف و بازگردد؛ متن انتخاب و موج بمانند. سپس **Protocol TEST** را دوباره بزن و در ردیف بالایی، حدود ۴۶٪ عرض نمودار کلیک کن؛ **انتظار:** ناحیهٔ gap بیت انتخاب‌شده ندارد و بیت ساختگی دیده نمی‌شود.

۴. کنار **FFT Kaiser TEST** مقدار `14` را بنویس و دکمه را بزن. **انتظار:** طیف و `Kaiser β=14`، `symmetric N−1` و `not board data` دیده شوند. مقدار `31` را وارد و دوباره بزن؛ **انتظار:** `Invalid β` و `previous view unchanged` و طیف قبلی حفظ شود.

۵. **3D TEST ↓** و سپس **3D STFT gap** را بزن. **انتظار:** `66 UNKNOWN vertices` و `2924 of 2924 adjacent segments enabled before clipping`؛ ناحیهٔ نامعلوم خط عبوری ندارد. **3D wires: X+Y** را سه بار بزن؛ **انتظار:** به‌ترتیب `X only` با `1452 of 2924`، `Y only` با `1472 of 2924` و سپس `X+Y` با `2924 of 2924`. این شمار پیش از clipping است؛ نمودار 2D تغییر نمی‌کند.

فقط شمارهٔ مرحله و `OK` یا آنچه متفاوت بود را بگو. برد، تجهیزات خارجی و تکرار تست‌های معوق لازم نیستند؛ همهٔ ورودی‌های این کارت مصنوعی‌اند.

## Previous card — هفت راند I²C، marker، STFT و 3D مصنوعی (`R282.379` تا `R282.385`؛ تاریخی، نتیجهٔ جزئی گزارش نشده)

۰. برنامه را ببند، تغییرات شاخهٔ جاری را دریافت کن و در PowerShell از ریشهٔ پروژه اجرا کن:

```powershell
dotnet build OcsFFT_Solution\OcsFFT.sln -c Release
```

**انتظار:** `Build succeeded`. در صورت خطا، متن آن را بفرست و ادامه نده. سپس `OcsFFT_Solution\src\OcsFFT.App\bin\Release\net472\Enf.OcsFFT.App.exe` و **ENF Chart Lab** را باز و پنجره را بزرگ کن. **انتظار:** عنوان `R282.385`.

۱. **I2C ENC TEST** و سپس **Cycle first** را بزن. **انتظار:** دو ردیف مصنوعی `I2C SCL` و `I2C SDA`، چرخهٔ `START` و `lane 2: display convention` دیده شوند؛ توضیح ACK می‌گوید پاسخ peripheral مشاهده نشده است.

۲. **I2C DEC TEST**، سپس **Marker first** و **Marker next** را بزن. **انتظار:** به‌ترتیب `1/2 · DEC · lane 4 · START` و `2/2 · DEC · lane 4 · STOP` با `lane: display convention` دیده شوند و مقیاس زمان عوض نشود. **I2C DEC gap TEST** را بزن؛ **انتظار:** در متن `Decoder rows/warnings` فقط `START` و `STOP` همراه هشدار `discontinuities` باشند و آدرس و payload حذف شوند؛ راهنماهای encoder همچنان مصنوعی‌اند.

۳. دوباره **I2C DEC TEST** را بزن؛ **A/B time: OFF** و **Marker snap: OFF** را روشن کن. خط A را در ردیف `SIM SDA` با چپ نزدیک marker `START` بکش. **انتظار:** خط به marker بچسبد و `DEC explicit marker [START]` و `lane is a display convention` دیده شوند.

۴. **STFT TEST ↓** را بزن؛ **STFT Rect CALC** و سپس **STFT Hamming CALC** را انتخاب کن. **انتظار:** نام پنجره و رنگ نقشه عوض شوند. **STFT Hamming gap** را بزن و روی نوار صورتی نزدیک ۴۳٪ از سمت چپ کلیک کن. **انتظار:** `UNKNOWN GAP` و در برش `0 finite · 33 UNKNOWN` دیده شوند.

۵. پایین صفحه **3D STFT gap** را بزن، کمی با چپ جابه‌جا و با راست بزرگ کن. سپس **3D top**، **3D front**، **3D side** و **3D oblique** را بزن. **انتظار:** شبکه و جهت‌نما به‌ترتیب تغییر جهت دهند، جابه‌جایی و بزرگ‌نمایی حفظ شوند و `66 UNKNOWN vertices` بدون خط عبوری باقی بمانند. نماها کالیبراسیون یا مختصات ربات نیستند.

فقط شمارهٔ مرحله و `OK` یا آنچه متفاوت بود را بگو. این کارت فقط مجموعهٔ جاری است؛ برد، تجهیزات خارجی و تکرار تست‌های معوق لازم نیستند. همهٔ ورودی‌ها مصنوعی‌اند.

## Previous card — هفت راند protocol، cursor، 3D و FFT آزمایشی (`R282.372` تا `R282.378`؛ تاریخی، نتیجهٔ جزئی گزارش نشده)

۰. برنامه را ببند، تغییرات همین شاخه را دریافت کن و در PowerShell از ریشهٔ پروژه اجرا کن:

```powershell
dotnet build OcsFFT_Solution\OcsFFT.sln -c Release
```

**انتظار:** `Build succeeded`. اگر خطا دیدی متن آن را بفرست و ادامه نده. سپس `OcsFFT_Solution\src\OcsFFT.App\bin\Release\net472\Enf.OcsFFT.App.exe` و **ENF Chart Lab** را باز و پنجره را بزرگ کن. **انتظار:** عنوان `R282.378`.

۱. **UART ENC TEST** و سپس **Cycle first** را بزن. **انتظار:** نمای بایت اول و `1/2 · B0 0x45 'E'` دیده شوند؛ مرزهای عمودی راهنما خط‌چین و موج با خط ممتد است. **Cycle next** را بزن. **انتظار:** نمای بایت دوم و `2/2 · B1 0xA5` دیده شوند.

۲. **Protocol TEST** و سپس **Bit grid: ON** را بزن. **انتظار:** خط‌های مرزی بیت ناپدید شوند ولی برچسب بیت و موج بمانند. **Bit badges: ON** را بزن؛ **انتظار:** برچسب بیت هم پنهان شود و موج بماند. **Protocol bits: ON** را خاموش و دوباره روشن کن؛ **انتظار:** انتخاب OFF هر دو گزینه حفظ شود.

۳. دوباره **Protocol TEST** را بزن تا گزینه‌ها بازنشانی شوند؛ **A/B time: OFF** و **Bit snap: OFF** را روشن کن. خط A را از ردیف بالایی با چپ نزدیک مرز بیت `G1 b1=0` در `0.25 s` بکش. **انتظار:** خط به مرز بچسبد و پایین `ENC explicit bit end [G1 b1=0]` و `1/|Δt| ... Hz` دیده شوند؛ متن می‌گوید اینها measurement نیستند. **Edge snap: OFF** را روشن کن؛ **انتظار:** `Bit snap` خودکار OFF شود.

۴. **FFT Hamming TEST**، **FFT Blackman TEST** و **FFT FlatTop TEST** را به‌ترتیب بزن. **انتظار:** نام هر پنجره و `not board data` دیده شود و شکل اطراف قله‌ها تغییر کند؛ دو قله حفظ شوند.

۵. پایین صفحه **3D STFT gap** را بزن. **انتظار:** `66 UNKNOWN vertices` و ناحیهٔ خالی بدون خط عبوری؛ در گوشه راهنمای `DIRECTION ONLY` با X/Y/Z دیده شود. **3D rotate +** را بزن؛ **انتظار:** شبکه و جهت‌نما با هم بچرخند. **3D axes: ON** را بزن؛ **انتظار:** جهت‌نما پنهان شود و شبکه بماند.

فقط شمارهٔ مرحله و `OK` یا آنچه متفاوت بود را بگو. این کارت فقط مجموعهٔ جاری است؛ برد، تجهیزات خارجی و تکرار تست‌های معوق لازم نیستند. همهٔ ورودی‌ها مصنوعی‌اند.

## Previous card — هفت راند UART، STFT و 3D آزمایشی (`R282.365` تا `R282.371`؛ تاریخی، گزارش کلی موفق)

۰. برنامه را ببند، تغییرات همین شاخه را دریافت کن و در PowerShell از پوشهٔ اصلی پروژه اجرا کن:

```powershell
dotnet build OcsFFT_Solution\OcsFFT.sln -c Release
```

**انتظار:** `Build succeeded`. اگر خطا دیدی متن آن را بفرست و ادامه نده. سپس `OcsFFT_Solution\src\OcsFFT.App\bin\Release\net472\Enf.OcsFFT.App.exe` را اجرا، **ENF Chart Lab** را باز و پنجره را بزرگ کن. **انتظار:** عنوان `R282.371`.

۱. **UART ENC TEST** را بزن. **انتظار:** متن‌های `CMD G1`، `B0 0x45 'E'` و `B1 0xA5` در نوارهای متمایز و وسط بازهٔ قابل‌نمایش دیده شوند و بالا و پایین نوارها خط‌چین باشند. اگر متن جا نشد، کمی زوم کن.

۲. **Protocol TEST** را بزن؛ **Protocol bits: ON** را خاموش کن و دوباره روشن کن، سپس **Protocol bands: ON** و **Protocol markers: ON** را خاموش کن. **انتظار:** هر کنترل فقط نوع خودش را پنهان کند و موج‌های دیجیتال باقی بمانند.

۳. **STFT TEST ↓** و **STFT 256 PAGE** را بزن؛ بعد **STFT T next**. **انتظار:** متن `frames 128–131 of 132` دیده شود. **STFT 1024 PAGE** و بعد **STFT F next** را بزن. **انتظار:** `bins 129–257 of 513`. **STFT 4096 PAGE** و **STFT F next** را بزن. **انتظار:** `bins 129–257 of 2049`.

۴. **Heat palette: COOL** را دو بار بزن. **انتظار:** `WARM` و سپس `ENF LAB` دیده شوند و رنگ نقشه عوض شود. در **Floor dB** مقدار `-105.5` و در **Ceiling dB** مقدار `-15.25` بنویس و **Apply heat range** را بزن. **انتظار:** دکمهٔ محدوده `-105.5..-15.25 dB` را نشان دهد. سپس **STFT page GAP** و **STFT T next** را بزن و روی ستون سمت چپ نقشه کلیک کن. **انتظار:** `UNKNOWN GAP` و در برش پایین `0 finite · 129 UNKNOWN` دیده شود.

۵. پایین صفحه، **3D STFT CALC** را بزن. **انتظار:** شبکه با طیف رنگی و مقیاس dB دیده شود. **3D colors: SPECTRUM** را بزن؛ **انتظار:** `MONO` و رنگ‌های ثابت خطوط. دوباره بزن تا `SPECTRUM` برگردد؛ سپس **3D STFT gap** را بزن. **انتظار:** قسمت خالی و `66 UNKNOWN vertices` دیده شود، بدون خطی که از آن عبور کند.

فقط شمارهٔ مرحله و `OK` یا آنچه متفاوت بود را بگو. این کارت فقط مجموعهٔ جاری است؛ برد، تجهیزات خارجی و تکرار تست‌های معوق لازم نیستند. همهٔ ورودی‌ها مصنوعی‌اند.

## Previous card — FFT/STFT، UART و 3D مصنوعی Chart Lab (`R282.360` تا `R282.364`؛ تاریخی، گزارش کلی موفق)

۰. برنامه را ببند، تغییرات همین شاخه را دریافت کن و در PowerShell از پوشهٔ اصلی پروژه اجرا کن:

```powershell
dotnet build OcsFFT_Solution\OcsFFT.sln -c Release
```

**انتظار:** `Build succeeded`. اگر خطا دیدی متن آن را بفرست و ادامه نده.

۱. برنامهٔ `OcsFFT_Solution\src\OcsFFT.App\bin\Release\net472\Enf.OcsFFT.App.exe` و سپس **ENF Chart Lab** را باز و پنجره را بزرگ کن. **انتظار:** `R282.364` در عنوان. **FFT Hann TEST** را بزن؛ **انتظار:** طیف با دو قله و محور `kHz`. **FFT Rect TEST** را بزن؛ **انتظار:** نام `Rect` و شکل متفاوت طیف.

۲. **UART DEC TEST** را بزن. **انتظار:** دو ردیف ENC/RX و مقدارهای `0x45 'E'` و `0xA5`. **UART DEC parity ERR** را بزن؛ **انتظار:** `PARITY ERR`. سپس **UART DEC gap TEST**؛ **انتظار:** `No decoded rows` و هشدار discontinuities، نه بیت یا فریم ساختگی.

۳. **STFT TEST ↓** و سپس **STFT gap CALC** را بزن. روی نوار تیرهٔ نزدیک وسط heatmap کلیک کن. **انتظار:** `UNKNOWN GAP` و در برش پایین `0 finite · 33 UNKNOWN` دیده شود.

۴. پایین صفحه، **3D STFT CALC** و سپس **3D STFT gap** را بزن. **انتظار:** شبکهٔ سه‌بعدی دیده شود، سپس بخشی خالی و متن `66 UNKNOWN vertices` ظاهر شود. **3D left: PAN** را بزن تا `ROTATE` شود و با دکمهٔ چپ بکش؛ **انتظار:** شبکه بچرخد. با **3D reset** نمای اولیه برگردد.

فقط شمارهٔ مرحله و `OK` یا آنچه متفاوت بود را بگو. برد و تکرار تست‌های معوق لازم نیستند؛ همهٔ ورودی‌های این کارت مصنوعی‌اند.

## Previous card — طیف، protocol، heatmap و 3D مصنوعی Chart Lab (`R282.352` تا `R282.359`؛ تاریخی، نتیجهٔ جزئی گزارش نشده)

۰. برنامه را ببند، تغییرات همین شاخه را دریافت کن و در PowerShell از پوشهٔ اصلی پروژه اجرا کن:

```powershell
dotnet build OcsFFT_Solution\OcsFFT.sln -c Release
```

**انتظار:** `Build succeeded`. اگر خطا دیدی، متن آن را بفرست و ادامه نده.

۱. `OcsFFT_Solution\src\OcsFFT.App\bin\Release\net472\Enf.OcsFFT.App.exe` را اجرا و **ENF Chart Lab** را باز کن؛ پنجره را بزرگ کن و **Spectrum TEST** را بزن. **انتظار:** عنوان `R282.359`، نمودار طیف و محور `kHz` دیده شوند. **Spectrum bars: OFF** را بزن؛ **انتظار:** به `ON` تغییر کند و نمودار میله‌ای شود. **A/B frequency: OFF** را بزن؛ **انتظار:** دو خط A/B و `|Δf|` دیده شوند.

۲. **Protocol TEST** را بزن. **انتظار:** دو ردیف پله‌ای، برچسب‌های ENC و DEC و متن `2 suppressed` دیده شوند. دکمهٔ **Protocol: ALL** را سه بار بزن. **انتظار:** به‌ترتیب `ENC`، `DEC` و `OFF` شود؛ در `OFF` راهنماها پنهان ولی موج‌ها باقی بمانند.

۳. **STFT TEST ↓** را بزن. روی یک خانهٔ رنگی کلیک کن و کمی پایین‌تر برش **FREQUENCY SLICE** را ببین. **انتظار:** بازه و dB سلول و میله‌های برش دیده شوند. روی نوار صورتی تیره نزدیک وسط heatmap کلیک کن. **انتظار:** `UNKNOWN GAP` و در برش `0 finite · 32 UNKNOWN` دیده شود، نه میله‌های صفر.

۴. روی heatmap با نگه‌داشتن دکمهٔ چپ بکش، سپس با دکمهٔ راست به راست و بالا بکش. **انتظار:** تصویر جابه‌جا و سپس بزرگ شود؛ **Heat fit** نمای کامل را برگرداند. یک خانهٔ رنگی دور از نوار gap انتخاب کن؛ روی برش با راست به راست و بالا بکش و **Slice fit** را بزن. **انتظار:** میله‌های برش بزرگ و سپس به نمای کامل برگردند.

۵. صفحه را پایین‌تر اسکرول کن تا **3D TEST** دیده شود. **انتظار:** شبکهٔ سه‌بعدی با یک قسمت خالی دیده شود. **3D left: PAN** را بزن تا `ROTATE` شود و با چپ بکش؛ **انتظار:** شبکه بچرخد. با راست به راست و بالا بکش و **3D reset** را بزن؛ **انتظار:** بزرگ شود و سپس نمای اول برگردد.

فقط شمارهٔ مرحله و `OK` یا آنچه متفاوت بود را بگو. برد و تکرار تست‌های معوق لازم نیستند؛ همهٔ نمودارهای این کارت مصنوعی‌اند.

## Previous card — Editor مصنوعی Chart Lab (`R282.347` تا `R282.351`؛ تاریخی، نتیجهٔ جزئی گزارش نشده)

۰. برنامه را ببند، تغییرات همین شاخه را دریافت کن و در PowerShell از پوشهٔ اصلی پروژه اجرا کن:

```powershell
dotnet build OcsFFT_Solution\OcsFFT.sln -c Release
```

**انتظار:** `Build succeeded`. اگر خطا دیدی متن آن را بفرست و ادامه نده.

۱. برنامهٔ `OcsFFT_Solution\src\OcsFFT.App\bin\Release\net472\Enf.OcsFFT.App.exe` را باز کن و بعد از Audio Analyzer روی **ENF Chart Lab** بزن. **انتظار:** عنوان `R282.351`. پنجره را بزرگ و **Editor TEST** را انتخاب کن. **انتظار:** موج مصنوعی با یک قسمت خالی؛ پایین `Changed: 0` دیده شود. روی موج یک کلیک چپ کن. **انتظار:** حلقه و `Editor sample #` با مقدارهای `stored` و `shown` دیده شوند.

۲. **Baseline: OFF** را بزن تا `ON` شود، سپس **Editor: NAV** را بزن تا `DRAW` شود. در نیمهٔ چپِ موج، دور از قسمت خالی، دکمهٔ چپ ماوس را نگه دار، کمی بکش و داخل نمودار رها کن. **انتظار:** هنگام کشیدن پیش‌نمایش طلایی؛ پس از رهاکردن موج تغییر کند، خط‌چین خاکستریِ شکل اولیه بماند، `Changed` بزرگ‌تر از صفر و `Undo 1/16` شود. با قلم از وسط قسمت خالی بکش؛ **انتظار:** قسمت خالی پر نشود و شمارنده تغییر نکند.

۳. **Undo** و سپس **Redo** را بزن. **انتظار:** با Undo شکل اولیه و `Changed: 0` برگردند؛ با Redo ویرایش و شمارندهٔ بزرگ‌تر از صفر برگردند.

۴. **Editor: DRAW** را بزن تا `NAV` شود. روی یک نمونهٔ غیرصفر کلیک کن و عدد `stored` آن را ببین. **Editor scale: 1x** را بزن تا `0.5x` شود و **Editor invert: OFF** را بزن تا `ON` شود. **انتظار:** `stored` همان نمونه عوض نشود، `shown` تقریباً نصف و با علامت مخالف باشد و هر دو خط تغییر نمایش دهند.

۵. با drag چپ نمودار را جابه‌جا و با drag راست به سمت راست و بالا بزرگ کن. **انتظار:** هر دو خط با هم حرکت کنند؛ **Fit view** نمای کامل را بازگرداند. سپس **Analog clean** را بزن؛ **انتظار:** موج معمولی برگردد و کنترل‌های Editor پنهان شوند.

فقط شمارهٔ مرحله و `OK` یا آنچه متفاوت بود را بگو. برد و تکرار تست‌های معوق لازم نیستند.

## Previous card — ماندگاری مصنوعی Chart Lab (`R282.342` تا `R282.346`؛ تاریخی، نتیجهٔ جزئی گزارش نشده)

۰. برنامه را ببند، تغییرات همین شاخه را دریافت کن و در PowerShell از پوشهٔ اصلی پروژه اجرا کن:

```powershell
dotnet build OcsFFT_Solution\OcsFFT.sln -c Release
```

**انتظار:** `Build succeeded`. اگر خطا دیدی، متن خطا را بفرست و ادامه نده.

۱. برنامهٔ `OcsFFT_Solution\src\OcsFFT.App\bin\Release\net472\Enf.OcsFFT.App.exe` را باز و بعد از Audio Analyzer گزینهٔ **ENF Chart Lab** را انتخاب کن. **انتظار:** عنوان `R282.346`. پنجره را بزرگ کن و **Persistence TEST** را بزن. **انتظار:** خانه‌های رنگیِ موج مصنوعی، `Sweeps: RUN` و یک نوار تیرهٔ گسست دیده شود؛ شمارندهٔ `retained sweeps` زیاد شود ولی از `16/16` بیشتر نشود.

۲. **Sweeps: RUN** را بزن تا `HOLD` شود و ۵ تا ۶ ثانیه صبر کن. **انتظار:** تعداد sweepها ثابت بماند و خانه‌های رنگی کم‌رنگ‌تر شوند؛ نوار تیرهٔ gap باقی بماند. **Decay: 1.0s** را دو بار بزن تا `NO FADE` شود. **انتظار:** خانه‌های sweepهای نگه‌داشته‌شده دوباره روشن شوند و در HOLD دیگر کم‌رنگ نشوند؛ سقف ۱۶ همچنان برقرار است.

۳. **Latest points: OFF** را بزن تا `ON` شود. **انتظار:** نقاط روشنِ آخرین sweep دیده شوند و حتی در HOLD محو نشوند؛ داخل نوار تیره نقطه‌ای نباشد. روی همان نوار تیره یک کلیک چپ کن. **انتظار:** پایین `MASKED GAP (weight unknown)` دیده شود. سپس بیرون نوار روی نمودار کلیک کن. **انتظار:** کادر سلول و عبارت `weighted hits` دیده شود؛ این عدد اندازه‌گیری نیست.

۴. روی نمودار دکمهٔ چپ را نگه دار و مورب بکش؛ **انتظار:** نمودار در دو جهت حرکت کند. سپس دکمهٔ راست را نگه دار و به راست و بالا بکش؛ **انتظار:** نمودار بزرگ شود. **Fit view** را بزن؛ **انتظار:** نمای کامل برگردد و gap همچنان تیره بماند.

۵. وقتی هنوز `HOLD` است **Clear persistence** را بزن. **انتظار:** `0/16 retained sweeps` و حذف خانه‌ها و نقاط؛ grid/محورها باقی می‌مانند. **Sweeps: HOLD** را بزن تا `RUN` شود؛ **انتظار:** sweep و نقاط دوباره ظاهر شوند. **Analog clean** را بزن؛ **انتظار:** موج معمولی برگردد و کنترل‌های persistence پنهان شوند.

فقط شمارهٔ مرحله و `OK` یا آنچه متفاوت بود را بگو. برد و تکرار تست‌های معوق لازم نیستند.

## Previous card — XY آزمایشی Chart Lab (`R282.337` تا `R282.341`؛ نتیجهٔ جزئی گزارش نشده، تاریخی)

۰. برنامه را ببند، تغییرات همین شاخه را دریافت کن و در PowerShell از پوشهٔ اصلی پروژه اجرا کن:

```powershell
dotnet build OcsFFT_Solution\OcsFFT.sln -c Release
```

**انتظار:** `Build succeeded`. اگر خطا دیدی، متن خطا را بفرست و ادامه نده.

۱. برنامهٔ `OcsFFT_Solution\src\OcsFFT.App\bin\Release\net472\Enf.OcsFFT.App.exe` را باز و بعد از Audio Analyzer گزینهٔ **ENF Chart Lab** را انتخاب کن. **انتظار:** عنوان `R282.341`. پنجره را بزرگ کن؛ **XY gaps TEST** را بزن. **انتظار:** یک منحنی مصنوعی با بخشی قطع‌شده و محورهای `a.u.`، نه زمان یا ولتاژ. روی خود منحنی یک کلیک چپ کن. **انتظار:** یک حلقه و متن `XY sample #` با X/Y نمونه دیده شود.

۲. **XY view: TRACE** را بزن. **انتظار:** `DENSITY` و خانه‌های رنگی به‌جای منحنی؛ پایین `visible pairs` و `occupied cells` دیده شود. دوباره همان دکمه را بزن. **انتظار:** `TRACE` و منحنی برگردد.

۳. **XY trail TEST** را بزن. **انتظار:** خط اصلی و چند رد کم‌رنگ دیده شوند. **XY trail: ON** را بزن؛ **انتظار:** `OFF` و فقط خط اصلی باقی بماند. دوباره بزن تا ردها برگردند. این ردها چند نمونهٔ مصنوعی‌اند، نه ماندگاری زمان‌دار واقعی.

۴. **XY scale: FREE** را بزن. **انتظار:** `EQUAL` و چارچوب نمودار تقریباً مربع و در مرکز باشد. روی نمودار با نگه‌داشتن چپ مورب بکش؛ **انتظار:** شکل حرکت کند. با نگه‌داشتن راست به راست و بالا بکش؛ **انتظار:** شکل بزرگ شود. **Fit view** را بزن؛ **انتظار:** نمای کامل برگردد.

۵. **Analog clean** را بزن. **انتظار:** موج زمانی و واحد `s` برگردند و کنترل‌های `XY view`، `XY trail` و `XY scale` غیرفعال شوند؛ دکمه‌های انتخاب نمونهٔ XY همچنان فعال‌اند.

فقط شمارهٔ مرحله و `OK` یا آنچه متفاوت بود را بگو. برد و تکرار تست‌های معوق لازم نیستند.

## Previous card — نمایش و محور Chart Lab (`R282.336`؛ نتیجهٔ جزئی گزارش نشده، تاریخی)

۰. برنامه را ببند، تغییرات همین شاخه را دریافت کن و در PowerShell از پوشهٔ اصلی پروژه اجرا کن:

```powershell
dotnet build OcsFFT_Solution\OcsFFT.sln -c Release
```

**انتظار:** `Build succeeded`. اگر خطا دیدی، متن خطا را بفرست و ادامه نده.

۱. برنامهٔ `OcsFFT_Solution\src\OcsFFT.App\bin\Release\net472\Enf.OcsFFT.App.exe` را باز و بعد از Audio Analyzer گزینهٔ **ENF Chart Lab** را انتخاب کن. **انتظار:** عنوان `R282.336`، موج مصنوعی، واحد زمان `s` و محور `Y (a.u.)` در سمت راست. **Display options: SHOW** را بزن؛ اگر دکمه‌ها جا نمی‌شوند، پنجره را بزرگ کن. **Y axis: RIGHT** را بزن؛ انتظار: عددهای Y به چپ بروند. دوباره بزن تا راست برگردند. با **Gutter +** و **Gutter −** انتظار: حاشیه کم و زیاد شود، نه مقدار داده.

۲. **Analog: LINE** را یک بار بزن؛ **انتظار:** `POINTS` و نقطه‌های نمونه بدون خط. دوباره بزن؛ **انتظار:** `LINE + POINTS`. **Analog gap + peak** را بزن؛ انتظار: نقطه‌های پیک دیده شوند و فاصلهٔ عمدی بدون نقطه بماند. شش بار **Zoom in +** بزن؛ انتظار: واحد محور زمان به `ms` تغییر کند و عددها متفاوت و خوانا باشند. سپس **Fit view** را بزن.

۳. **TEST marks: OFF** را بزن. **انتظار:** `TEST marker`, `TEST region`, `TEST guide` دیده شوند. سپس **A/B time: OFF** را بزن و دوباره **TEST marks: ON** را بزن؛ انتظار: موارد TEST حذف شوند ولی خط‌های A/B باقی بمانند. سپس A/B را خاموش کن. TESTها فقط علامت مرجع‌اند، نه اندازه‌گیری.

۴. **Dense 64k TEST** را بزن؛ **انتظار:** در نمای کامل `RANGE BINS` و نوار تیرهٔ gap دیده شود، نه ادعای نقطه‌های دقیق. شش بار **Zoom in +** بزن؛ **انتظار:** `DETAIL`، خط و نقطه‌های نمونه دیده شوند. **Fit view** را بزن. با **Palette: COOL** دو بار به `PHOSPHOR` برس؛ انتظار: رنگ موج و legend تغییر کند. **Grid** و **Border** را خاموش و دوباره روشن کن؛ انتظار: فقط ظاهر عوض شود. ظاهر PHOSPHOR ماندگاری واقعی نیست.

۵. **16 lanes + gap** را بزن؛ **انتظار:** ردیف‌های دیجیتال پله‌ای و دکمهٔ حالت آنالوگ غیرفعال باشند. روی نمودار با نگه‌داشتن چپ بکش؛ انتظار: حرکت نمودار/ردیف‌ها. با نگه‌داشتن راست به راست و بالا بکش؛ انتظار: بزرگ‌نمایی زمان/ردیف‌ها. **Fit view** را بزن؛ انتظار: نمای کامل برگردد.

فقط شمارهٔ مرحله و `OK` یا آنچه متفاوت بود را بگو. برد و تکرار تست‌های معوق لازم نیستند.

## Previous card — حرکت، zoom و cursor در Chart Lab (`R282.335`؛ گزارش کلی موفق، تاریخی)

> کاربر این کارت را به‌طور کلی موفق گفت؛ جزئیات لاگ، برد یا benchmark گزارش نشد. تکرار آن لازم نیست.

۰. برنامه را ببند، تغییرات همین شاخه را دریافت کن و در PowerShell از پوشهٔ اصلی پروژه اجرا کن:

```powershell
dotnet build OcsFFT_Solution\OcsFFT.sln -c Release
```

**انتظار:** `Build succeeded`. اگر خطا دیدی، متن خطا را بفرست و ادامه نده.

۱. برنامهٔ `OcsFFT_Solution\src\OcsFFT.App\bin\Release\net472\Enf.OcsFFT.App.exe` را باز کن و بعد از Audio Analyzer روی **ENF Chart Lab** بزن. **انتظار:** عنوان `R282.335` و موج مصنوعی دیده شود. روی نمودار، دکمهٔ چپ را نگه دار و مورب بکش؛ **انتظار:** موج در هر دو جهت حرکت کند. یک کلیک تکی نباید zoom کند.

۲. دکمهٔ **راست** را نگه دار و ماوس را به راست و بالا بکش؛ **انتظار:** نمودار در هر دو محور بزرگ شود. یک بار دیگر راست را نگه دار و به چپ و پایین بکش؛ **انتظار:** کوچک شود. سپس **Fit view** یا دوبار کلیک چپ در فضای خالی نمودار را بزن؛ **انتظار:** `FULL VIEW` برگردد.

۳. **A/B time: OFF** و **C/D value: OFF** را بزن تا هر دو `ON` شوند. خط‌چین A را با چپ بکش؛ سپس خط C را از جایی دور از تقاطع خط‌ها بکش. **انتظار:** خود خط‌ها و عددهای پایین تغییر کنند، نه بازهٔ نمودار؛ متن می‌گوید اینها فقط موقعیت‌اند و اندازه‌گیری سیگنال نیستند.

۴. **16 lanes + gap** و سپس **Fit view** را بزن. با نگه‌داشتن راست، ماوس را فقط به بالا بکش؛ **انتظار:** تعداد ردیف‌های قابل‌دید کمتر و ردیف‌ها بزرگ‌تر شوند. سپس با نگه‌داشتن چپ، از فضای دور از خط A/B به بالا و پایین بکش؛ **انتظار:** ردیف‌های دیگر دیده شوند. **Fit view** دوباره همهٔ ردیف‌های انتخاب‌شده را نشان دهد. `C/D` در دیجیتال غیرفعال است. سپس **Digital clean** را بزن و فقط رو به بالا با راست بکش؛ انتظار: ارتفاع همان تک‌ردیف و سطح‌های صفر/یک ثابت بمانند.

۵. دوباره **16 lanes + gap** و **Fit view** را بزن. سپس **Edge snap: OFF** را بزن تا `ON` شود. خط A را از روی ردیف `L08` بگیر و نزدیک یک لبهٔ عمودی همان ردیف رها کن. **انتظار:** خط به لبهٔ نزدیک می‌چسبد و پایین `L08: actual sample edge` می‌آید؛ اگر از لبه دور باشد، `no nearby edge; free` می‌آید. فاصلهٔ عمدی L08 نزدیک `0.37–0.45 s` نباید با خط به هم وصل شود. در پایان **Dense 64k TEST** را بزن؛ انتظار نمایش دادهٔ مصنوعی و کارکرد همان dragهاست.

فقط شمارهٔ مرحله و `OK` یا آنچه متفاوت بود را بگو. برد و تکرار تست‌های معوق لازم نیستند.

## Previous card — Chart Lab دادهٔ پُرحجم (`R282.334`؛ گزارش کلی موفق، تاریخی)

> کاربر این کارت را به‌طور کلی موفق گفت؛ جزئیات لاگ، برد یا benchmark گزارش نشد. تکرار آن لازم نیست.

۰. برنامه را ببند، تغییرات همین شاخه را دریافت کن و در PowerShell از پوشهٔ اصلی پروژه اجرا کن:

```powershell
dotnet build OcsFFT_Solution\OcsFFT.sln -c Release
```

**انتظار:** `Build succeeded`. اگر خطا دیدی، متن خطا را بفرست و ادامه نده.

۱. برنامهٔ `OcsFFT_Solution\src\OcsFFT.App\bin\Release\net472\Enf.OcsFFT.App.exe` را باز کن، بعد از Audio Analyzer روی **ENF Chart Lab** و سپس **Dense 64k TEST** بزن. **انتظار:** عنوان `R282.334`، عبارت `RANGE BINS`، دو پیک باریک عمدی و یک نوار تیرهٔ فاصله نزدیک `0.45–0.49 s` دیده شوند. خط تیرهٔ خیلی باریک نزدیک `0.75 s` هم گسست مصنوعی است و ممکن است برای دیدنش نیاز به zoom باشد. پنجره را کمی باریک کن؛ راهنمای بالای نمودار باید کامل بماند و در صورت نیاز به خط بعد برود.

۲. شش بار **Zoom in +** بزن. **انتظار:** پایین پنجره `DETAIL` دیده شود و اعداد محور X خوانا و متفاوت باشند. سپس **Fit view** را بزن؛ **انتظار:** `FULL VIEW` و `RANGE BINS` برگردند و X دوباره حدود `0–1 s` شود.

۳. **16 lanes** و بعد **Analog A+B** را بزن. **انتظار:** به‌ترتیب ۱۶ ردیف مصنوعی و سپس دو موج رنگی دیده شوند.

فقط شمارهٔ مرحله و `OK` یا آنچه متفاوت بود را بگو. برد و تکرار تست‌های معوق لازم نیستند.

## Previous card — Chart Lab چندسری (`R282.333`؛ گزارش کلی موفق، تاریخی)

> سابقهٔ کارت قبلی است؛ کاربر به‌طور کلی موفق گزارش کرد و تکرار آن درخواست نمی‌شود.

۰. تغییرات همین شاخه را دریافت کن، برنامه را ببند و در PowerShell از پوشهٔ اصلی پروژه اجرا کن:

```powershell
dotnet build OcsFFT_Solution\OcsFFT.sln -c Release
```

**انتظار:** `Build succeeded`. اگر خطا دیدی، متن خطا را بفرست و ادامه نده.

۱. برنامهٔ `OcsFFT_Solution\src\OcsFFT.App\bin\Release\net472\Enf.OcsFFT.App.exe` را باز کن و بعد از Audio Analyzer روی **ENF Chart Lab** بزن. **انتظار:** عنوان `R282.333` و پیام `SYNTHETIC DATA ONLY`. روی `Analog A+B` و سپس `Zoom in +` بزن: **انتظار:** دو موج A فیروزه‌ای و B سبز و بازهٔ تقریباً `X 0.25–0.75 s`.

۲. به‌ترتیب `A only`، `B only` و `A + B` را بزن. **انتظار:** به‌ترتیب فقط A، فقط B و دوباره هر دو دیده شوند؛ بازهٔ X در هر سه حالت همان `0.25–0.75 s` بماند و نام موج مخفی در legend با `(hidden)` مشخص شود.

۳. روی `16 lanes` و سپس `Zoom in +` بزن. `L01–L08`، بعد `L09–L16` و بعد `All lanes` را امتحان کن. **انتظار:** به‌ترتیب هشت ردیف اول، هشت ردیف دوم و همهٔ ۱۶ ردیف دیده شوند و بازهٔ X تغییر نکند. اگر نام‌ها جا نمی‌شوند، پنجره را بزرگ کن. با بردن ماوس روی ردیف‌ها نام ردیف و `not a measurement` دیده می‌شود.

۴. روی `16 lanes + gap`، بعد `Zoom in +` و سپس `Fit view` بزن. **انتظار:** در `L08` حدود `0.37–0.45 s` یک فاصلهٔ عمدی دیده شود؛ متن پایین پنجره `TEST` و محل gap را نشان دهد و بازهٔ X به `0–1 s` برگردد. فاصلهٔ کوچک دیگری نیز نزدیک `0.75 s` عمدی است.

لطفاً شمارهٔ مرحله و `OK` یا آنچه متفاوت بود را بگو؛ اگر ممکن بود تصویر هم بفرست. برد و تکرار آزمون‌های معوق لازم نیستند.

## Previous card — یک دور MSO / Zoom / Power (۲۰۲۶-۱۰-۳۰؛ تاریخی و معلق)

> این متن فقط سابقه است و اکنون نباید اجرای آن درخواست شود. فرمان آن یک‌بار به FAIL رسید و به مرحلهٔ ساخت fixture نرسید.

سلف‌تست ارسالی `5056/0` بررسی شده و لازم نیست دوباره جداگانه اجرا شود. اگر فرمان یکپارچهٔ زیر را قبلاً اجرا کرده‌اید، **به‌جای تکرار** marker و لاگ آن را بفرستید. هیچ سیم یا پروبی را برای این کارت وصل/جابه‌جا نکنید. فقط Port H در سخت‌افزار LA حاضر است؛ Port D و همهٔ خطوط دیجیتال بدون اتصال خاموش باشند.

۱. **فرمان یکپارچه:** اگر لازم است فرمان را اجرا کنید، ابتدا پنجره‌های برنامه را ببندید (برد را قطع نکنید). PowerShell را در ریشهٔ پروژهٔ به‌روز باز و فرمان [`TEST_QUEUE.md`](TEST_QUEUE.md) را اجرا کنید. **انتظار:** `WINDOWS UNIFIED TEST: PASS` و خط `UI FIXTURES:` با مسیر پوشهٔ فایل‌های مصنوعی. در صورت خطا، اولین خطای مربوط و `TestResults\UnifiedRound\windows-unified.log` را بفرستید؛ اجرای مجدد همین log را بازنویسی می‌کند. فرمان، target ‏net472 و probeها را می‌سنجد؛ جای اجرای تعاملی یا تست برد نیست و FFTA اختیاری ممکن است همچنان skipped باشد. پس از PASS، برنامهٔ ساخته‌شده در `OcsFFT_Solution\src\OcsFFT.App\bin\Release\net472\Enf.OcsFFT.App.exe` را باز کنید.

۲. **برد و Scope Tap، بدون سیگنال اضافی:** با اتصال معمول و کانال موجودی که هم‌اکنون از برد داده می‌دهد، در `View → Oscilloscope`، حالت `Mode: Rolling (free run)` را انتخاب و `Run` کنید؛ در صورت استفاده از CH1، `Enabled` همان کانال روشن باشد و کانال‌های بلااستفاده خاموش باشند. ورودی شناور می‌تواند نویز نشان دهد و مرجع شکل/دامنه/فرکانس نیست. سپس در `View → Mixed Signal` از `SOURCE` گزینهٔ `Scope Tap Only (Analog)` را انتخاب، تمام نمایش‌های دیجیتال بدون اتصال را خاموش و `● Live` را بزنید. **انتظار:** نمای آنالوگ اعمال شود، `accepted` طی ۱۰ ثانیه زیاد شود و عبارت `source reports running` دیده شود. در حالی که Liveِ MSO روشن است، در Oscilloscope دکمهٔ `Stop` را بزنید و ۵ تا ۱۰ ثانیه بعد به MSO برگردید: **انتظار** `source stopped` و `unchanged for at least ...` است. سپس در Oscilloscope دوباره `Run` کنید؛ بعد از نخستین نمای جدید، انتظار بازگشت `source reports running` است. در پایان `■ Stop` در MSO را بزنید؛ انتظار `Live stopped` است. اگر نمایی اعمال نشد یا پیامی متفاوت دیدید، همان متن یا تصویر را گزارش کنید. شمارنده‌ها تقریبی و process-lifetime هستند و هم‌زمانی/پیوستگی فیزیکی را ثابت نمی‌کنند.

۳. **Scope/Zoom با فایل مصنوعی، بدون برد:** فقط اگر در گام ۱ مسیر `UI FIXTURES:` ساخته شد، در Oscilloscope آنالوگ را متوقف کنید. `Mode` را `Rolling (free run)` بگذارید تا فایل با نمای کامل باز شود، `Files & info → Open .enfcap…` را بزنید و `scope-gap.enfcap` را باز کنید. در `MATH · STATISTICS` فرمول را `CH1` بگذارید و `Apply` کنید: **انتظار:** هشدار `MATH unavailable` و نبود خط Math، زیرا نمای کامل seam نمونهٔ ۶۴ را در بر می‌گیرد. `Zoom A–B` را روشن و خاموش کنید؛ روی گسست نباید خط پیوستهٔ دروغین یا نمودار قبلی بماند. فایل `scope-clean.enfcap` را باز و دوباره `CH1` را Apply کنید: **انتظار:** خط Math نمایش داده شود؛ اگر روی خط CH1 افتاده، با `Math Pos Y (div)` کمی جابه‌جایش کنید.

۴. **Power با فایل مصنوعی، بدون برد:** در `View → AC Power Analyzer`، از همان پوشه با `Load V…` فایل `power-voltage.enfcap` را باز کنید و صبر کنید `V loaded` دیده شود؛ سپس با `Load I…` فایل `power-current.enfcap` را باز و تا `I file loaded` صبر کنید؛ `shunt` خالی و گزینهٔ `I assume V and I files are sample-aligned (not verified)` فقط برای این فایل‌های مصنوعی روشن باشد. بخش `Switching-window energy` را باز کنید، `current offset` را `0` و `assumed repetition` را `100` بگذارید. در ردیف خودکار، `ON search first / last` را `10 / 17`، `OFF search first / last` را `0 / 7`، `V threshold` را `5` و `I threshold` را `1.5` بگذارید، سپس `Detect + integrate`. **انتظار:** ON=`12..16` با `5.85 J`، OFF=`2..6` با `5.55 J` و مجموع `11.4 J` با برچسب `CONDITIONAL AUTO`. برای کنترل مسیر دستی، در ردیف دستی ON=`12 / 16` و OFF=`2 / 6` را وارد و `Integrate manual windows` بزنید؛ انرژی‌ها باید همان باشند. سپس یکی از آستانه‌ها را عوض کنید؛ انتظار `No current switching-window result.` و حفظ اعداد واردشدهٔ دستی است. اعداد، آزمون نرم‌افزاری‌اند، نه اندازه‌گیری واقعی توان/deskew.

**گزارش کوتاه:** برای هر شماره `OK` یا شمارهٔ مرحله و تصویر/متن تفاوت را بدهید؛ marker فرمان و در صورت خطا اولین خطا/لاگ را نیز بفرستید. اگر ابزار یا فایل لازم در دسترس نیست، مرحله را «انجام نشد» بنویسید. آزمون LA با سیگنال معلوم و اندازه‌گیری توان/متروژی واقعی به مرجع، اتصال و تجهیزات ایمن نیاز دارد و در اختیار فعلی کاربر فرض نمی‌شود.

## Historical context — CAN / Logic Analyzer reports and queue (2026-10-27)

> **گزارش کاربر:** build دو target روی `d32cd0a` موفق و Core self-test برابر **3707/0** گزارش شد؛ runner/scope دقیق مشخص نیست. سپس CAN-M1 و LA-A5-S جداگانه پاس شدند. پس از کارت‌های پروفایل Port H کاربر به‌طور کلی گفت «تست‌ها اکی هست»، اما commit، شمار و اینکه تست اختیاری seam/برد اجرا شد را مشخص نکرد؛ نباید این جزئیات حدس زده شوند. پس از دریافت دستورهای `PSD-F1`، `ERES-F1` و `LCR-D1` کاربر گفت «در کل اکی»؛ جزئیات اجرای هر کارت، commit، seam و برد روشن نیست و پاس جزئی حدس زده نمی‌شود. کارت‌های تاریخی `S1P-F1` و دیگر موارد در [`TEST_QUEUE.md`](TEST_QUEUE.md) سابقه‌اند؛ تست کوتاه هر راند در پایان همان راند ارائه می‌شود. در هر پاسخ جایگاه مسیر و کارهای مانده را کوتاه یادآوری کنید.
>
> **به‌روزرسانی تاریخی ۲۰۲۶-۱۰-۲۷:** کارت‌های آن زمان LA-A1 تا LA-A8 در [`TEST_QUEUE.md`](TEST_QUEUE.md) قرار دارند و جایگزین کارت زیرند. LA-A7 راهنمای مستقل decoder و LA-A8 جزئیات regression اتصال دیرهنگام را پوشش می‌دهند؛ کاربر رفع الزام اتصال پیش از اجرای برنامه را تأیید کرده و LA-A8 فقط اختیاری است. وضعیت انتقال تغییرات شاخهٔ فعلی را از git و اثرانگشت کارت LA-A1 بررسی کنید؛ دستور pull شاخهٔ قبلی در کارت تاریخی زیر دستور این نشست نیست. در sandbox اصلاح firmware فقط در host stub آزموده شده؛ گزارش کلی جدید کاربر دربارهٔ ARM build/flash یا تست برد جزئیات نمی‌دهد. گزارش: [`LOGIC_ANALYZER_AUDIT_2026-10-27.md`](LOGIC_ANALYZER_AUDIT_2026-10-27.md).

## Previous card — R193/R194 Logic Analyzer acceptance (historical; superseded)

**Purpose:** validate the latest frequency diagnostics, SPI fast-rate regression and protocol-aware decoder guides. This card does not claim a hardware defect is fixed; the actual SPI issue and acquisition integrity are still open.

| # | Action | Expected / evidence to return |
|---|---|---|
| 0 | Pull `arena/ffea5d39-projech-ocsfft`; in VS2022 rebuild `OcsFFT_Solution/OcsFFT.sln`; launch the app and run the full self-test. | Build succeeds. Report the actual `Passed`/`Failed` totals; do not use the historic 3489/1 count as the expected current count. If failures exist, paste only the final `FAILURES` block. Two further UART/I2C assertions were added in `186329c`. |
| 1 | Logic Analyzer: decode known SPI, UART and I2C data. Toggle `Word spans`, `Dashed bit grid`, and `0/1 bit values` independently. | Word spans follow each decoder result and appear on the mapped data lane. Each checkbox affects only its corresponding overlay. No visual overlays appear on unrelated lanes/decoder instances. |
| 2 | Zoom into known bytes/words for SPI, UART, I2C (and LIN/Modbus/SMBus if fixtures are available). | Bit boundaries align to actual protocol timing; labels match bit order/value and ACK/NACK/parity/stop semantics. At other zoom levels labels may hide for readability, but decoded table rows remain unchanged. Decoders without exact bit timings may show word spans only—do not expect guessed equal subdivisions. |
| 3 | Use a known 600 kHz digital clock sampled at 10 MS/s, or a reproducible capture, and inspect both single-period and multi-period frequency readouts. | Single periods can be 16 or 17 samples (625 kHz or about 588.235 kHz); averaging periods `[16,17,17]` should yield 600 kHz. Record the displayed readout and raw/capture sample rate. This arithmetic verifies the quantization expectation, not hardware sampling integrity. |
| 4 | Run the R194 synthetic fast-SPI self-test already in the suite (250 kHz at 1 MS/s and 2 MS/s). | Both rates decode the same words; MISO printable byte is formatted exactly as `0x3C '<'`. The exact self-test count comes from this build, not this card. |
| 5 | If real hardware still differs: capture raw samples and provide sample rate, SCLK frequency, CPOL/CPHA, active CS polarity, word bits, SCLK/MOSI/MISO/CS lane mappings, decoder result and rate diagnostics from the same run. | Preserve raw capture and exact settings. Do not change multiple settings between runs. A telemetry counter or software mirror alone is not proof that capture/decoder data is complete. |

**Known not yet verified:** Windows build after commits `65096c0`, `10d66bf`, `186329c`; rerun of self-test after the R194 printable-suffix fix and the two latest assertions; visual UI behavior; hardware SPI root cause; losslessness of hardware capture. See [`NEXT_AGENT_HANDOFF_2026-10-27.md`](NEXT_AGENT_HANDOFF_2026-10-27.md).

## Previous card — R282 (the smart-transfer round: his ten-part transfer order REAL on the PC + the scope-page sweep — the X-shift root, the cursor snap-back, the mode-switch hang, the RX meter; ~35 minutes)

**What changed, in one breath:** دو خواستهٔ خودت، هر دو واقعی. **(۱) سیستم انتقال هوشمند — کلاس وعده‌دارِ پارسر بسته شد:** بورد از P0 خانوادهٔ §2.3 را پک می‌کرد ولی پارسر C# همهٔ دیتاگرام‌های تجمیعی را **Garbage** می‌شمرد (per=0)! حالا MINMAX جفت‌های `[min][max]` را به‌ترتیب می‌خواند (هر پیک حفظ می‌شود)، AVG/RMS یک i16 صادقانه به‌ازای پنجره، SUM به لیست خودش `SumWindows` (i32 دقیق، هرگز بریده نمی‌شود). تگ K فقط با مود تجمیعی سوار می‌شود — پیلود RAW بایت‌به‌بایت همان گلدن‌های R278 می‌ماند. **کمبوی XFER + K** کنار SMP: RAW پیش‌فرض (بدون persistence)، echo هم مود هم K را تأیید می‌کند، و ردِ صادقانه قبل از سیم (تجمیعی لازم است K≥2). نرخ مؤثر (MINMAX=2·rate/K، بقیه rate/K) یک قانونِ واحد می‌شود — تپ‌ها، مترها، FFT، رکوردر و تریگر همه روی همان گرید (تریگر قبلاً نرخ را به دایل برمی‌گرداند — فیکس شد). سقف فرستنده وایر-محور: 3×1MS/s RAW هنوز رد، **MINMAX ÷4 = 1.5M وایر/ثانیه جا می‌شود**. **(۲) ریشهٔ شیفت X کانال ۱ پیدا شد — تلرانس یک-اسلایسِ دفترچهٔ lockstep:** در 1MS/s یک اسلایس = 4096 نمونه = **4.1ms = دو صفحهٔ کامل در 200µs/div**! کانالی که یک اسلایس جلو می‌افتاد آن را به‌عنوان آفست X ثابت نگه می‌داشت و موقع پس‌گرفتن می‌پرید — همان «کشیدن محور X عقب‌جلو». دیتاگرام‌های بورد ذاتی lockstep‌اند، پس درِین حالا **دقیق** شد: هیچ کانالی حتی یک نمونه جلو نمی‌زند. **کرسر:** کلمپ 0.9×صفحه جای‌گذاری کاربر را می‌خورد و کرسر به خانهٔ 60/40 برمی‌گشت — حالا کرسرِ جابه‌جاشده به داده‌اش لنگر می‌شود (تا کل عمق رینگ). **هنگ تغییر مود:** انتظار 3 ثانیه‌ای + مسابقهٔ پورت سریال → انتظار 1.5s + پیام صادقانه «still closing the board — Run again». **پیمانهٔ اترنت:** سطر census حالا `rx=<دیتاگرام/ثانیه>/<بایت/ثانیه>/ovf=` دارد — پاسخ عددیِ «آیا به‌اندازه دریافت می‌کنی؟». **فریم‌ور: صفر بایت تغییر** — همه‌اش سمت PC بود. **انتظار کنسول: 2823/0** (+8).

| # | Action | Expected |
|---|--------|----------|
| 0 | Pull → Clean → Rebuild (بیلد R282؛ فریم‌ور دست‌نخورده — اگر R281a فلش است، همین می‌ماند) | بیلد پاک؛ کنسول `Failed: 0` — انتظار **2824/0** (‏+8 ردیف R282 + ۱ ردیف Modbus رگرسیون R282a) |
| 1 | **شیفت X (ریشه):** رولینگ، دو کانال روی یک منبع مشترک، نرخ بالا (500k×2 یا 1M تک‌کاناله)، MATH خاموش؛ چند ثانیه نگاه کن و `lock=` را در census بخوان | دو ترِیس **موازی و چسبیده** — دیگر «کشیدن محور X عقب‌جلو» نیست؛ `lock=0S` ثابت می‌ماند (قبلاً تا یک اسلایس = 4.1ms در 1MS/s مجاز بود) |
| 2 | **کرسر تایم:** رولینگ، کرسر A را روی یک قله بگذار و رها کن؛ بعد از ~1 ثانیه نگاه کن | کرسر **سر جای خودش روی داده** می‌ماند (تا عمق کامل رینگ)؛ دیگر به خانهٔ 60/40 برنمی‌گردد؛ Δt پایدار |
| 3 | **هنگ تغییر مود:** چند بار پشت‌سرهم سریع بین Rolling ↔ Triggered سوییچ کن | بدون فریز؛ بدترین حالت یک پیام صادقانه `The previous session is still closing the board — Run again in a moment` و ران دوم بلافاصله سبز |
| 4 | **انتقال هوشمند — MINMAX:** XFER=MINMAX، K=÷4، دو کانال، دایل 1.00MS/s (نرخی که RAW رد می‌کرد!) → Run | Run سبز؛ hint: `Transfer MINMAX ÷4 — the board packs 4 input samples per wire value; the app receives 500kS/s effective`؛ Vpp با RAW موافق (پیک‌ها حفظ می‌شوند)؛ مترها/FFT روی گرید 500k |
| 5 | **AVG ÷8:** XFER=AVG، K=÷8، همان تنظیم | hint نرخ مؤثر rate/8؛ نویز پیک‌به‌پیک کمتر (میانگین‌گیری واقعی روی بورد)، پیک‌ها کوتاه‌تر — صادقانه |
| 6 | **RAW پیش‌فرض:** بدون دست زدن به XFER، ران عادی + پنل پاریتی | رفتار بیت‌به‌بیت همان R281؛ پیلود SET بدون تگ 0x15 (قانون بایت گلدن‌ها)؛ echo استاتوس همان `board: … kS/s · … c · CH…` |
| 7 | **پیمانهٔ اترنت:** حین run، Tools → Copy performance census؛ سطر `rx=` را با `cfg=` مقایسه کن | `rx=<دیتاگرام/ثانیه>/<کیلوبایت/ثانیه>/ovf=0` زنده؛ حساب خام: ch×rate×2بایت (RAW i16) ≈ همان B/s — پاسخ عددیِ «آیا به‌اندازه دریافت می‌کنی؟» |
| 8 | **ردیف‌های باز R281 (۲–۷):** سرعت پاریتی (ری‌فلش اگر هنوز R280) · کنسول سیم · SFDR · echo · سه‌عددی rolling MATH در 2/20/200 ms/div + s/div پرش | همان انتظارات کارت R281 |

**بدهی‌های پابرجا (چیزی گم نشده):** C03 · متن رد 8-bit · اسنیپت R5 · جاروی DAC · FPS §14 · chart-offset · سه‌عددی MATH (ردیف ۸).

**R282a (همان روز — سه اتفاق):** (۱) **خطای بیلد خودت درست شد:** بخش ۱۱ باتری پروتکل را من اشتباهی در سطح کلاس گذاشته بودم (بیلد تو CS1519 گرفت — حق با کامپایلرت بود). جابه‌جا شد داخل متد و گارد عمق (static #153) اضافه شد: هر `SelfTest.Check` باید داخل متد باشد — روی فایل شکسته ۳۶ خطا می‌گرفت، حالا صفر. (۲) **ممیزی دو گزارش ایجنت دیگر — هر چهار یافته بازبینی شد:** **F-01 تأیید ✓ و فیکس** (سرریز ۸ بایتی پشته در GET_INFO فریم‌ور — `v[16]` با حلقه تا ۲۴؛ حالا `v[ENF_FW_LEN]` + گارد دوسویه + ردیف رگرسیون با رشتهٔ ۲۳-کاراکتری خود ریپو + **باتری ASan/UBSan** در run.sh برای هاست و استاب) · **F-02 تأیید ✓ و فیکس** (تک‌بایتِ سرگردان Modbus RTU به‌جای پیام «too short» استثنا می‌داد و کل decode را می‌کشت — گارد جلو آمد + ردیف رگرسیون) · **F-03 تأیید ✓ و فیکس** (پنج سطح تریگر — Window/Runt/Rise-Fall/ترتیب A-B/برش ویدیو — بدون عبور از فرانت‌اند به مقایسه‌گر خام می‌رفتند؛ با پروب ۱۰X سطحِ تایپ‌شده ۲۰۰۰ برابر دور می‌افتاد. حالا همه از `RawLevel` واحد عبور می‌کنند) · **F-04 رد شد (false positive، ریشه‌اش مستند شد):** رکوردر *بعد از* فرانت‌اند ذخیره می‌کند و پنجره‌های تریگر درجا couple می‌شوند (R260) — مسیر فایل/سرچ از اول یک‌دسته بود؛ کامنتِ کهنه‌ای که ممیز را گمراه کرد اصلاح شد. F-05 را خود گزارش هم باگ ندانست. (۳) **پاسخ سؤال فریم‌ور:** خانوادهٔ انتقال از P0 کامل و تست‌شده روی بورد است — `pack_window_src` شش پکر (enf_stream.c:233)، تگ‌های 0x14/0x15 با اعتبارسنجی (enf_config.c:211)، گیت RAW→k=1 (enf_device.c:107) و تست‌های پک/انتها-به-انتها (test_host.c:494-521 و 1081). تغییری لازم نداشت — فقط PC گوش نمی‌داد.

**باتری‌های R282a:** هاست **142/142** (+۱، هم روی بیلد عادی هم **ASan/UBSan**) · استاب **96/96 ×2** (عادی + ASan) · پاریتی 27/27×2 · static **154/154** (#153 گارد جای‌گذاری + #154 پین‌های ممیزی) · mirror_r282 **83/83** (بخش A: هر چهار حکم ممیزی).

**R282b (فیکس بیلد دوم):** دو خطای باقی‌ماندهٔ کامپایلرت — CS1912 (عضو `K` دو بار در یک initializer؛ خط `K = 1,` قدیمی مانده بود) و CS0136 (لوکال `tlvs` بخش ۱۱d سایهٔ `tlvs` متد از بخش ۳). هر دو فیکس؛ گارد مکانیکی #۱۵۵ برای هر دو کلاس (روی فایل شکسته دقیقاً همان خط ۵۷۷ و ۴۶۰ را می‌گیرد، روی درخت سالم صفر). کنسول همان **2824/0**.
## Previous card — R281 (the bench-verdict round: his live bench caught the engine's speed + the wire console + SFDR + the honest answers; ~30 minutes)

**R282c (حکم بنچ خودت — سه فیکس + یک عقب‌نشینی صادقانه):** (۱) **چهار ردیف FAIL کنسول همه مال بردارهای تست خودم بود، نه کد:** سه ردیف، بیت timestamp را ست می‌کردند بدون ۸ بایت timestamp (پارسر ۸ بایت می‌پرد و هدر chunk را وسط پیلود می‌خواند) — timestamp اضافه شد؛ ردیف چهارم ایندکس انتهایی K-TLV را یکی جابه‌جا خوانده بود *و* TLV کای اصلاً در انتهای پیلود نیست (نردبان صعودی: بین تگ 0x14 و SMP) — حالا پیلود واقعاً TLV-parse می‌شود؛ ضمایم: بایت‌های -200000 هم غلط بود (−254160 می‌شد). هر چهار ردیف روی قانون واقعی پارسر شبیه‌سازی و سبز شد. (۲) **«برنامه اجرا نمیشه» — باگ من:** کمبوی K از ÷2 شروع می‌شود، یعنی index صفرِ غیرفعالِ روی RAW همان ÷2 خوانده می‌شد و قانون «RAW+K» هر رانِ پیش‌فرض را رد می‌کرد. حالا K روی RAW به‌زور ۱ است (قانون خود فریم‌ور). **XFER روی RAW → Run مستقیم کار می‌کند.** (۳) **عقب‌نشینی: قانون exact-lockstep من برگشت** — سقف تلرانس دفترچه دوباره یک اسلایس است. حکم بنچ تو: قانون دقیق من لحظه‌ای که stage یکی از کانال‌ها خالی ماند همه را فریز کرد و **فرکانس CH2 مرد**. یک اسلایس = driftِ محدود و قابل‌مشاهده (‎lock=‎ در census) به‌جای استال. **شیفت X چنل ۱ هنوز باز است و دیگر بدون عدد حدس نمی‌زنم** (نظریهٔ lockstep با بنچ مرد): در لحظه‌ای که شیفت دیده می‌شود یک خط census لازم است (‎pull= · drop= · lock= · buf= · wire=‎) — همان یک خط ریشه را می‌گوید drain است یا drop یا رندر. برای MATH هم همان سه عدد قبلی (‎math= · mspread=‎ در 2/20/200 ms/div). **انتظار کنسول: 2824/0** (همان چهار ردیف، حالا سبز).

**R282d (ردیف آخر + census اول):** (۱) **ریشهٔ ردیف SUM پیدا شد — بایت‌های دست‌نویسِ خودم بار دوم هم غلط بود:** ‎00 2C CF FF‎ یعنی ‎−3,200,000‎ نه ‎−200,000‎ (کدگذاری اول ‎−254160‎ بود؛ شبه‌سازی من با struct.pack بایت درست می‌ساخت و هرگز لیترال C# را چک نکرد). درس کلاس‌بند: **پیلود تست از خود عدد ساخته شود** (BitConverter.GetBytes) — عدد و بایت دیگر نمی‌توانند واگرا شوند؛ static #۱۵۶ پین کرده. **انتظار کنسول: 2824/0.** (۲) **هشدارهای config.json باگ نیست:** «this is not json !!!» و «broken again» فیکسچر عمدی self-test هستند (تست مسیر خطای config متن خراب می‌نویسد؛ WARN یعنی مسیر خطا درست کار می‌کند). (۳) **census تحویلت عدد اول را داد:** lock=0 · drop=0 · wire=0g · pull=10k/10k برابر → **سیم و درین تبرئه؛ شیفت CH1 سمت رندر/ایندکس است.** فرکانس CH2 = 1000Hz پایدار در همهٔ خطها (فیکس R282c جا افتاد). (۴) **دو ابزار جدید census برای شکار بعدی:** `math=..ms(e=..,f=..)` — شمارنده‌های خام لگ (e= ایندکس انتهای math، f= بیشترین operand تغذیه‌شده؛ لگ منفی‌ات یعنی e>f که در یک نسل از صف‌ها ناممکن است — این دو عدد مولدش را نام‌گذاری می‌کنند) و **`xdrift=..ms`** — پخش انتهای پنجرهٔ ترسیمی بین کانال‌ها؛ اگر شیفت CH1 رندری باشد این عدد خودِ شیفت است، اگر ~0 باشد ولی شیفت دیده شود، شکار به لایهٔ محور/ویو می‌رود. (۵) فیکس یک‌خطی: تولد دوبارهٔ Ensure شمارندهٔ lag را با نسلش صفر می‌کند. (۶) حاشیه‌ها ثبت شد: فریز 2.2s UI قبل از استریم (17:46:55) · خواب 442ms درین در t=6s (fps=15، buf=777، بازیابی شد) · «1 garbage datagram» در هر نشست (finals معتبر، 0 unaccounted). **ران بعدی: همان سناریو — فرمول math در رولینگ + لحظه‌ای که شیفت CH1 را می‌بینی — و فقط همان یک خط census با e=/f=/xdrift= بفرست؛ رائه با عدد بسته می‌شود نه نظریه.**

**R282e (شکار با حساب جبری — ریشهٔ ردِ دوگانهٔ math پیدا شد):** اعداد خودت ریشه را لو دادند: ‎e−f‎ در همهٔ خطها 3936/3776/3616 بود = دقیقاً ‎4096−common‎ با پنجرهٔ 1/2/3-اسلایسی (اسلایس=160). یعنی موتور math هر ارزیابی **4096 نمونه** برمی‌گرداند — ظرفیت بافر اسکرچ، نه پنجرهٔ مشترک. مسیر صفر-کپیِ `EvaluateCommonPrefix` بافرِ اسکرچِ بازاستفاده‌شده را با طولِ ظرفیتش به `Evaluate` می‌داد و موتور به `.Length` اعتماد می‌کرد → **دادهٔ کهنهٔ تیکِ قبل، تا 377ms جلوتر از پنجرهٔ واقعی، هر بار روی چارت می‌افتاد و ارزیابی بعدی رویش می‌ریخت** — دقیقاً «دو تا سینوسی 90/180 درجه که مدام عقب‌جلو می‌شوند و روی هم می‌افتند». فیکس: پنجرهٔ موتور حالا **دقیقاً** به طول common است (بافر بلندتر همیشه کپی می‌شود)؛ رگرسیون poison-tail در کنسول (‏+۱ → **انتظار 2825/0**)؛ static #۱۵۵۷... #۱۵۷ پین کرد. **مورد دکمه‌های چارت (Fit/±/جلو-عقب):** فریز شدنِ نمای رولینگ بعد از زوم/پن «طبق طراحی» است (بازرسی بافر) ولی از صندلی تو شبیه «چارت مرد» است — داده زیر پنجرهٔ یخ‌زده رد می‌شود و صفحه خالی می‌شود. سه فیکس: (۱) Fit حالا پنجرهٔ زنده را **همان لحظه** دوباره پین می‌کند (نه تیک بعد — فلشِ fit-ALL هم دیگر دیده نمی‌شود)، (۲) چرخهٔ freeze/fit حالا در کنسول **حرف می‌زند** (`View: frozen…` / `View: live again`)، (۳) نشانگر LIVE/ZOOMED راهنمای روشن‌تر دارد. **ران بعدی:** با بیلد جدید (a) math باید تک و روی سیگنال بنشیند (e≈f)، (b) بعد از زدن Fit/±، چارت باید برگردد — اگر برنگشت، همان دو خط `View:` در لاگ می‌گویند ماشین حالت کجا گیر کرده. اگر «دو سینوسی» هنوز روی CH1 *بدون* فرمول math دیده شد، بگو — آنوقت شکار به مسیر رندر کانال می‌رود.

**R282f (تأیید math + بازطراحی ناوبری + عددخوان زلزله):** (۱) **math روی بنچ تو تأیید شد** — ‎e=f‎ دقیق در همهٔ خطهای 10k و در 1MS/s هم ‎math=4ms‎ با ‎e=f+4096‎ = دقیقاً یک اسلایس = تلرانس قانونی ledger (همان یک‌اسلایس). محافظتش: رگرسیون poison-tail در کنسول (2825/0) + static #۱۵۷ — طبق حکم تو «دوباره خراب نشه». (۲) **ناوبری رولینگ عوض شد — فریز حذف شد:** حکم تو «فقط فیت درسته، بقیه دیتا رو خراب می‌کنن» درست بود؛ فریزِ نمای رولینگ با کارِ بازرسی اشتباه گرفته می‌شد. قانون جدید: **زوم (± / چرخ ماوس) = تغییر عرضِ نمای زنده — لبهٔ راست روی نمونهٔ جدید می‌ماند و دنبال می‌کند؛ پن (جلو/عقب/پرش) = آفست ثابت پشت لبهٔ زنده — تاریخچه با فاصلهٔ ثابت می‌گذرد؛ Fit = برگشت به عرضِ ولوم s/div روی لبهٔ زنده؛ خود ولوم s/div دوباره صاحب عرض می‌شود.** فریز فقط برای ران متوقف/تریگر شده می‌ماند (جایی که بازرسی کل منظور است). (۳) **عددخوان زلزله:** دو عدد جدید در census — ‎`xq=کم..زیادms`‎ (نهفتهٔ لبهٔ راستِ محور نسبت به جدیدترین نمونه، کمینه/بیشینه در هر ثانیه — نمای سالم یک باریکهٔ باریک حول صفر است؛ زلزله = باریکهٔ پهن یا پرتاب به عقب) و ‎`xw=..ms`‎ (عرض محور در لحظهٔ census). **ران بعدی: در ثانیه‌ای که زلزله دیدی همان یک خط census را بفرست** — مخصوصاً دوره‌هایی مثل 19:07:57–19:08:30 که fps~22 و dmax~300ms بود. (۴) ثبت: پرش‌های overview با گام 250ms طبیعی است (throttle)؛ در 1MS/s خط توقف «134,598 overflow-dropped» یعنی سقف stage اشباع شده (1024k) — زیر آن بار منتظره و در دفتر ثبت شد؛ ‎lock=4.1kS‎ گاه‌به‌گاه = همان یک اسلایس قانونی.

**R282g (قانون بدون‌ریزش + فریم‌های SUM + ریشهٔ زلزله + پنل‌های مرده + چیدمان):** شش چیز این راند. (۱) **قانون تو — «هیچ دیتایی رو نریزی دور»:** رینگِ stage دیگر دیوار ثابت ندارد؛ به‌جای ریختن قدیمی‌ها **دابل می‌شود** (تا سقف مطلق یک آرایه — آنجا فقط جدیدترین‌ها نگه داشته می‌شوند و ریزش شمرده می‌شود). تأخیر نمایش مجاز است، از دست دادن نمونه نه. عدد بنچ خودت (134,598 overflow-dropped در 1MS/s) زادهٔ همین قانون است. (۲) **چارت خالی SUM پر شد:** هر پنجرهٔ i32 حالا یک نمونهٔ نمایشی است = **میانگین پنجره** (‎sum÷K‎ گردشده — میانگینِ K عدد i16 همیشه در i16 جا می‌شود)؛ انرژی خام در census سوار است: ‎`Sigma=<خام>(#<شمارش>)`‎. (۳) **ریشهٔ زلزله بسته شد — با حساب:** باند ‎xq=-16..-96ms‎ خودت دقیقاً نردبان شش‌عمقیِ چرخشی است که در هر تیک فقط یک کانال را درین می‌کرد و محور منتظر نوبتِ کانال اول می‌ماند. ساعتِ ران حالا **لبهٔ زندهٔ واحد** است (جدیدترین نمونهٔ رسم‌شده در همهٔ کانال‌ها) — re-pin محور، Resume و کرسر آبی همه روی همان یک ساعت. انتظار: باریکهٔ ‎xq≈-16..0ms‎ (یک کوانتوم درین). (۴) **پنل‌های مرده (DMM/Statistics — فیلدهای mean/min/max/sigma/RMS):** دو ریشه؛ پنل‌ها به ‎_deepWindow‎ نگاه می‌کردند که رانِ زندهٔ رولینگ هرگز پرش نمی‌کند (داده در رینگ عمیق جاری بود!) و گیتشان بازهٔ کرسر بود که تا جابه‌جایی کرسر degenerate است (‎[0,0]‎ → یک نمونه → فرکانس صفر). حالا: **پنجرهٔ متر** = کپچر استاتیک، وگرنه دُمِ رینگ عمیق به عرض پنجرهٔ دید؛ **گیت** = بازهٔ کرسر فقط اگر واقعی باشد، وگرنه کل پنجره (با برچسب ‎`gate window (full capture)`‎). (۵) **چیدمان:** اسلایدر گام‌ریز (مانتیس) بزرگ شد و پلکانی (ضریب‌ده) کوچک؛ XFER/K ردیف خودش را گرفت (جدا از Run/Single)؛ ردیف لاگر DMM می‌شکند و Start دیگر بیرون پنل نمی‌افتد؛ تب Measurements در پنل باریک اسکرول افقی دارد. (۶) hint کوتاه SUM روی خود کمبو + انکار K=1 (از قبل). **انتظار کنسول: 2825/0** (بدون تغییر — ردیف کنسولی اضافه نشد). **فیکس همان روز:** ران اول خودت ‎2823/2‎ داد — دو ردیف R251m هنوز قانون قدیمیِ «ریختن روی دیوار» را assert می‌کردند (خروجی خودت گواه قانون جدید بود: ‎`dropped 0 kept 20`‎ و ‎`dropped 0 kept 16`‎). هر دو ردیف به قانون رشد بازنویسی شدند (پاس ۲۰تایی در رینگ ۸تایی: هر ۲۰ به‌ترتیب، صفر ریخته؛ ۱۰+۶ در رینگ ۸تایی: یک رشد ۸→۱۶، هر ۱۶ به‌ترتیب، صفر ریخته) — mirror D23 پین کرد که دیگر به قانون ریختن برنگردند. انتظار همان **2825/0**.

**R282h (ارزیابی پنل FFT/STFT + اسکرول Measurement — با سند):** شش موضوع. (۱) **اسکرول Measurement اصلاح شد:** حکم تو درست بود — اسکرول افقیِ کل تب، ستون‌های CH1/CH2 را از هم باز می‌کرد. حالا تب فقط عمودی اسکرول می‌کند (مثل قبل) و **فقط بلوک DeepMeasure پایین** (جدول ۸ستونی پهن) اسکرول افقی خودش را دارد؛ جدول بالا و متن‌ها سر جای خودشان. (۲) **محدودکنندهٔ dB (پنل FFT):** ردیف جدید «Y dB: [از] to [تا] [Set Y]» زیر ردیف span — مثل همان From/To فرکانس ولی برای محور عمودی dB؛ روی هر رفرش زنده نگه داشته می‌شود و Fit آن را به داده برمی‌گرداند. **ناوبری چارت SPECTRUM dB کالیبره شد:** دکمه‌های ± و ▲▼ و fit تولبار چارت حالا همان قانون hold را می‌گیرند (قبلاً محور Y هر فریمِ زنده دوباره پین می‌شد و زومت ظرف یک فریم برمی‌گشت — «بالا پایین تنظیم نبود»). (۳) **اثبات آلفا/بتا/سیگما با عدد (سند):** هشت ردیف کنسول جدید — بتا ۵→۱۴: قلهٔ کالیبره‌شده ثابت (0.700) و دامنشت در +30 بین ۵۳dB می‌افتد؛ سیگما ۰.۳→۰.۸: دامنه ۱۸dB جابه‌جا، قله ثابت؛ EMA: حافظه با عدد (0.75/0.075)؛ remove-DC: بین صفر ۱۱۹dB فرو می‌ریزد؛ دیترند: ۲۴۰dB؛ تیک STFT وسط استریم می‌چرخد. **پاسخ سؤال «ریال‌تایم اعمال می‌شود؟»: همهٔ گره‌ها هر فریم خوانده می‌شوند — به‌جز یک باگ واقعی: α مرده بود** (میانگین‌گیر هر فریم از نو ساخته می‌شد = بدون حافظه) — حالا حافظه دارد و α وسط ران می‌چرخد. (۴) **گره‌ها مسلح می‌شوند:** β فقط با چیپ Kaiser، σ فقط با Gaussian، α فقط با hold=Exponential معنا دارد — روی هر حالت دیگر واقعاً بی‌اثر بود (برای همین حس می‌کردی تغییری نیست!)؛ حالا جعبه‌شان با انتخاب مالکش روشن و بقیهٔ وقت‌ها خاموش (خاکستری) می‌شود. (۵) **اوورویوهای FFT:** ریشه پیدا شد — امضای dirty فقط «ناحیه + تعداد نقاط» بود؛ در FFT زنده N و span ثابت است پس امضا تغییر نمی‌کرد و envelope هرگز بازرسم نمی‌شد (تاگل خاموش/روشن = بازرسم قهری). حالا نسخهٔ داده در امضا نشسته — **بدون تاگل، هر فریم تازه دیده می‌شود** (هر دو چارت FFT: spectrum و waveform). (۶) **STFT:** تیک Remove-DC **معکوس نیست** (سند: بین DC با تیک ۱۱۹dB ساکت می‌شود، دقیقاً برعکسِ حس) و حالا **وسط ران زنده** هم می‌چرخد (قبلاً در شروع live پخته می‌شد و تا استاپ بی‌اثر بود). سقف رنگ (ceiling) خودکار روی بلندترین بین سوار است — با DC حضور، بین DC مالک سقف می‌شود و پالت کش می‌آید؛ جعبهٔ «ceiling (dB)» جدید + floor حالا **وسط ران** قابل تغییرند. خط کمرنگ نزدیک صفر با تیک = انرژی واقعی کم‌فرکانس/نویز که سقفِ DC-محور پنهانش می‌کرد — برای بستن قطعی: ceiling را روی یک عدد ثابت بگذار و دو حالت تیک را عکس بگیر. **نوار ناوبری چارت اسلایس حذف شد** (به دستور خودت). **انتظار کنسول: 2833/0** (+۸ ردیف اثبات).

**R282i (هنگ CH2 + پنجره‌ها + فایروال + برچسب مارکرها + گره‌های STFT):** شش ریشه. (۱) **هنگ DeepMeasure روی CH2 — دو باگ واقعی:** جستجوی کراسینگ‌ها برای هر سیکل لیست را از صفر می‌گشت = **درجه‌دو در تعداد سیکل** (CH1 با فرکانس پایین نمی‌شکست؛ CH2 با فرکانس بالاتر منجمد می‌کرد — همان «با توجه به فرکانسش میاد» که خودت گفتی؛ و هر فشار بافرِ پرتری را آنالیز می‌کرد = بدتر شدن تدریجی). حالا یک مکان‌نمای یک‌گذر است (O(n+C)؛ آینه: ۸۰۰M تکرارِ قدیم → ۳۹,۹۹۶). دوم: گیتِ worker فقط برای >2M بود ولی سقف بافر 1M است → رولینگ **همیشه روی UI thread** اجرا می‌شد؛ حالا همهٔ آنالیزها روی worker با generation guard. (۲) **برچسب مارکرها — قانون خودت:** پنج ارتفاع، ریست هر ۵ مارکر (`i%5`)؛ دیگر نیمهٔ بالای چارت را نمی‌خورد و روی‌هم‌نیفتادن حفظ می‌شود؛ ضمناً پیک‌های خودکارِ ردشده دیگر چیپ شبح در 0Hz نمی‌سازند. (۳) **گره‌های STFT مثل FFT:** β فقط با پنجرهٔ Kaiser، σ فقط با Gaussian فعال؛ بقیهٔ وقت‌ها خاکستری. (۴) **Detrend عدد می‌گوید:** بعد از Analyze، hint شیبِ اندازه‌گیری‌شده را چاپ می‌کند («removed X V/s (Δ Y V)») یا صادقانه «no measurable trend» — روی سیگنال بدون شیب، بی‌اثر بودنش حالا دیده می‌شود نه حدس. (۵) **پنجره‌ها شهروند taskbar شدند:** هر ۱۶ پنجرهٔ ابزار `ShowInTaskbar=True` — هر کدام دکمهٔ خودش، کلیک روی دکمه (یا Alt-Tab) پنجرهٔ زیرِ پشته را می‌آورد؛ **مینیمایزِ کل برنامه دیگر لازم نیست**؛ چراغ ریل هم حالت open را نشان می‌دهد (۰.۶) و busy را کامل (۱.۰). (۶) **فایروال روشن می‌ماند:** برنامه خودش قاعدهٔ ورودی UDP را می‌پرسد (بدون ادمین)؛ اگر نبود و Open شکست خورد، پیشنهاد می‌دهد → یک تأیید UAC → برنامهٔ elevation‌شده قاعده را اضافه می‌کند («ENF OcsFFT UDP 50000»، همهٔ پروفایل‌ها) → دوباره Run. **فایروالت را روشن کن.** **انتظار کنسول: 2835/0** (+۲ ردیف اثبات: هم‌ارزیِ مکان‌نما با اسکن قدیمی روی همهٔ سیکل‌ها + کلاس ۲۰هزار-سیکلی در یک گذر).

| # | Action | Expected |
|---|--------|----------|
| 0 | Pull → Clean → Rebuild → کنسول | بیلد پاک؛ `Failed: 0` — **2835/0** |
| 1 | **DeepMeasure CH2:** رولینگ دو-کاناله ~۳۰ ثانیه؛ Analyze روی CH1 و CH2، چند بار پشت‌سرهم | هر دو **زیر یک ثانیه**، UI فریز نمی‌شود، فشارهای مکرر کندتر نمی‌شوند، کرش نیست؛ جدول سیکل‌ها کامل |
| 2 | **نردبان برچسب‌ها:** ۶+ مارکر با Peak/◀Peak/Peak▶ + تیک Peak markers | برچسب‌ها در ۵ ردیف پله‌ای، هر ۵تا ریست؛ دیگر روی‌هم نمی‌افتند و از بالای چارت بیرون نمی‌زنند |
| 3 | **گره‌های STFT:** پنجرهٔ Hamming/Kaiser/Gaussian را عوض کن | β فقط با Kaiser روشن، σ فقط با Gaussian؛ بقیه خاکستری (مثل FFT) |
| 4 | **Detrend عدد:** تیک Detrend linear + Analyze (سیگنال معمولی و یک کپچر با شیب/درفت) | hint شیب را می‌گوید یا «no measurable trend»؛ روی سیگنال درفت‌دار عدد واقعی |
| 5 | **پنجره‌ها:** اسکوپ + FFT + STFT را باز کن، روی هم؛ با دکمهٔ taskbar/Alt-Tab بین‌شان برو | هر پنجره دکمهٔ خودش با چراغ فعال؛ کلیک روی دکمهٔ هر کدام همان را جلو می‌آورد — **بدون مینیمایز**؛ چراغ ریل برای open روشن |
| 6 | **فایروال:** فایروال را **روشن** کن؛ اگر قاعده هست حذفش کن (`netsh advfirewall firewall delete rule name="ENF OcsFFT UDP 50000"`)؛ Run | Open شکست می‌خورد → دیالوگ «Add the rule now?» → Yes → UAC → پیام موفقیت → دوباره Run → لینک **با فایروال روشن** سبز؛ `netsh advfirewall firewall show rule name="ENF OcsFFT UDP 50000"` قاعده را نشان می‌دهد |

**R282j (لیست ارزیابی فاز ۲ + سه خطای کامپایلر خودت):** (۰) **سه خطای بیلد تو — یک ریشه:** `double preNote = ""` در FftAnalyzerWindow:1129 — یک رشته که double تعریف شده بود؛ دو خطای دیگر (`+=` و `.Length`) آبشارِ همان بود. یک‌توکن فیکس؛ کلاس CS0029 برای همیشه گارد شد (static #۱۶۲: هر literal رشته‌ای که به لوکال عددی برسد، هر دو جهت، قبل از بیلد تو گرفته می‌شود). **(۱) «ماسک FPS می‌گیره» — ریشه واقعی:** زمان‌بندیِ رفرش زندهٔ FFT روی بلاکِ **کمبو** کلید می‌خورد ولی ماسکِ سوارشده بلاکِ آنالیز را به N خودش قفل می‌کند — ماسک ۱۳۱هزارنمونه‌ای روی کадنس ۲۵۰msِ کمبوی ۸هزاری سوار می‌شد و بارِ کاملِ فریم بزرگ (FFT + دو IFFT + ~۸MB آرایهٔ LOH در هر فریم = ۳۲MB/s آشغال) را ۴ بار در ثانیه می‌پرداخت؛ هر GC نسل-۲ یک فریز UI بود و FPS اسکوپ هزینه‌اش را می‌داد. حالا کادنس روی **بلاک مؤثر** کلید می‌خورد (ماسک → زمان جاروبِ خودش، مثل بلاک بدون ماسکِ هم‌اندازه‌اش همیشه بود). **(۲) «SKIP در حالت فعال» — سکوت، نه باگ:** خانوادهٔ انتقال با configure سوار می‌شود — تغییر کمبو وسط ران فقط با Run بعدی اعمال می‌شود و UI **هیچی نمی‌گفت** (مرده به نظر می‌رسید). حالا هر تغییر XFER/K وسط ران، خط hint را حرف می‌زند: چه چیزی استریم می‌شود، چه چیزی صف شده، و قانونِ «با Run بعدی». **(۳) «NTH/RISETIME/FALLTIME/A&B مارک نمی‌کنن» — موتور سالم بود، اعداد به تو نمی‌رسیدند:** سه دیوار حسابی روی پنجرهٔ یک-سیکله‌پر-پنجرهٔ بنچ تو: NthEdge با N=2 به **دو** کراسینگ هم‌جهت در پنجره نیاز دارد (پنجرهٔ 20ms در 50Hz فقط **یک** بالا-رفتن دارد)؛ دیفالت 0..100µs ریز/فال هرگز بازهٔ 0.1→0.7V سیگنال 50Hz (اندازه‌گیری‌شده: **1.333ms** = ۱۳× دیفالت) را نمی‌گیرد؛ A→N×B با هر A شمارش را **ری‌استارت** می‌کند — روی سیگنال متناوب A-B شمارش هرگز از ۱ رد نمی‌شود (چهل پنجره هم باز کنی). حالا جستجوی صفر-مارک **حسابش را می‌گوید**: تعداد کراسینگ/بازهٔ اندازه‌گیری‌شده/طولانی‌ترین رَن B — با عدد و راه‌حل. **ضمناً یک باگ واقعی:** Search&Mark همیشه پنجرهٔ **CH1** را می‌داد به قانونِ تریگر — تریگر روی CH2، مارک‌ها روی ترِیس CH1 حساب می‌شدند؛ حالا پنجره از کانالِ تریگر خوانده می‌شود و نام کانال در پیام هست. **(۴) دو موردِ بازِ صادقانه (باز +/- فایروال R282i):** ماسک 10Hz و فریز اولِ ران — ردیف‌های ۸ و ۹ همین کارت عددِ تصمیم‌گیر را می‌گیرند. **انتظار کنسول: 2835/0** (بدون تغییر — همهٔ اثبات‌ها mirror+static).

| # | Action | Expected |
|---|--------|----------|
| 0 | Pull → Clean → Rebuild → کنسول | بیلد پاک (سه خطای CS0029 پیشین رفته)؛ `Failed: 0` — **2835/0** |
| 1 | **ماسک FPS:** اسکوپ رولینگ + FFT زنده؛ ماسک را روی بلاک بزرگ (131072) Apply کن و رها کن | رفرش FFT به زمان جاروبِ بلاک ماسک می‌رود (~۱ بار/ثانیه) نه ۴ بار؛ FPS اسکوپ نسبت به قبلِ ماسک محسوس‌تر حفظ می‌شود؛ دکمه همچنان «Live · mask ON» |
| 2 | **SKIP وسط ران:** ران ENF فعال؛ XFER را وسط ران به SKIP (یا K را عوض کن) بزن | خط hint: ‎`XFER SKIP ÷2 queued — the board is streaming RAW ÷1; the wire family is sent with the NEXT Run…`‎ — ران دست‌نخورده جریان دارد؛ Run بعدی حالت جدید را می‌برد (hint شروع ران SKIP + نرخ مؤثر) |
| 3 | **NTH مارک:** تریگر Nth edge، N=2، Rising، Level 0؛ سیگنال 50Hz؛ Single → Search: Mark all | صفر مارک + پیام حساب: ‎`CH1's window holds 1 rising crossing(s) at 0 V; N=2 fires on every 2nd — widen the window (s/div) or lower N`‎ — با پنجرهٔ ۲× یا N=1 مارک واقعی |
| 4 | **RISE/FALL مارک:** تریگر Rise time با دیفالت‌ها (0..100µs) → Mark all | پیام عدد: بازهٔ 0.1→0.7V اندازه‌گیری‌شده (~1.33ms روی سینوس 50Hz/3Vpp) در برابر 0..100µs + «widen the bounds»؛ بعد از Rf max=0.002 → ▲ واقعی |
| 5 | **A&B مارک:** تریگر A→N×B، N=2 (A=0.5↑ B=0.5↓) → Mark all | پیام قانون ری‌استارت: «the longest B run between two A arms is 1; N=2 needs 2 BEFORE the next A restarts the count — lower N, or make B fire twice…»؛ A→B (بدون N) همان‌جا یک مارک می‌دهد |
| 6 | **کانال جستجو:** تریگر روی **CH2** (1kHz)؛ Single → Mark all | مارک‌ها روی پنجرهٔ **CH2** حساب می‌شوند (~۲۰ ▲) و پیام‌ها «CH2's window…» می‌گویند — نه ترِیس CH1 |
| 7 | **ریزه‌های R282i (اگر هنوز تست نشده):** کارت قبل ردیف‌های ۱–۶ | همان انتظارات |
| 8 | **ماسک 10Hz (باز — عددِ تصمیم):** ماسک را با سیگنال 10Hz تست کن؛ در لحظهٔ «بی‌اثر» این سه چیز را بردار: مقدار **Freq در پنل mask library** (دیفالت 1000!)، فرکانس واقعی ژنراتور، و متن کامل خط PASS/FAIL (با شمارش in-mask/outside) | عدد‌ها ریشه را می‌گویند: اگر freq box با سیگنال نخوانده، ماسک شکل مرجعِ فرکانس دیگری است (همه‌چیز داخل tolerance می‌گذرد = «بی‌اثر»)؛ اگر freq درست است و verdict عوض نمی‌شود، عکس را بفرست |
| 9 | **فریز اولِ ران (باز — عددِ تصمیم):** برنامه را باز کن → ساعت‌ت را نگاه کن → اسکوپ را باز کن → ساعت → اولین Run → ساعت؛ خط‌های freeze لاگ (با تایم‌استمپ) را بفرست | دو فریزِ 1.6/1.9s = احتمالاً init سطح چارت (باز کردن پنجره) + گرم‌شدن پایپ‌لاین رندر (اولین Run) — تایم‌استمپ‌های لاگ می‌گویند هر کدام کجا می‌افتد؛ بعدش فیکس هدفمند (pre-warm زیر لحظهٔ باز شدن پنجره) |

**R282k (شش خواستهٔ پایانی — مارکرها به فاصله، سینگل زنده، β/σ زنده، ویدیو صادق، زبان آدمس، پرش پنل):** (۱) **مارکرها حالا خودشان فاصله را می‌فهمند** — قانون خودت («بر حسب اینکه چقدر از هم فاصله دارن»): هر چیپِ برچسب عرضِ واقعی متن خودش را روی محور قصد می‌کند و **پایین‌ترین لاینِ آزاد** را می‌گیرد؛ مارکرهای نزدیک هرگز هم‌لاین نمی‌شوند، مارکرهای دور همیشه یک لاین مشترک — و گام لاین **یک چیپ کامل به پیکسل** است (نردبان قبلی ۳.۵٪ = ۱۴px در برابر چیپ ۱۷px — همان ۱۸٪ روی‌هم‌افتادگی که هنوز می‌دیدی). برچسب‌ها حداکثر نیمهٔ بالاییِ ۴۵٪ چارت را می‌گیرند و در تجمعِ سنگین، کم‌شلوغ‌ترین لاین انتخاب می‌شود. (۲) **سینگل در مود تریگر — ریشه پیدا شد:** یک callback نمایشِ مالِ رانِ مُرده، گیتِ نمایش را نگه داشته بود و کپچرِ تنها‌یِ سینگلِ تو CAS خودش را به همان گیت می‌باخت و می‌شکست و **هرگز نمایش داده نمی‌شد** (چارتِ ClearAll-خالی همیشه — همین چیز بود که «دیتا کلاً می‌ره» می‌دیدی؛ لیست کپچر هم در همان callback رفرش می‌شد، برای همین کپچر-ویو هم می‌رفت). حالا نسل (generation) همراه خود کپچر می‌رود و callbackِ کهنه یک‌بار جفت را بازمی‌خواند — پنجرهٔ سینگلِ تو روی چارت می‌ماند و **خط hint می‌گوید چی نگه داشته**: «Single — capture #N held on screen (X ms window)». (۳) **α/β (پنجرهٔ STFT) وسط ران زنده می‌چرخد** — قبلاً ضرایب پنجره فقط موقع ساخت استریمر می‌پخت و تا استاپ/ران جدید اعمال نمی‌شد؛ حالا هر عدد تایپ‌شده برای فریم بعدیِ همان آبشار اعمال می‌شود (بدون استاپ؛ N و hop سر جایشان) و hint خودش را معرفی می‌کند: «β=14 rides the NEXT frame». فریم‌های قدیمیِ روی آبشار شکل خودشان را صادقانه نگه می‌دارند. (۴) **تریگر Video حذف نشد — چون الکی نیست:** موتورش واقعی است (جداکنندهٔ سینک PAL/NTSC با تست) ولی فقط وقتی کار می‌کند که **سیگنال ویدیوی مرکب واقعی** روی کانال تریگر باشد؛ روی سینوس/مربع هیچ سینک تلویزیونی پیدا نمی‌کند و شلیک نمی‌کند (این «بی‌عملکردی» است، نه مرده‌بودن). tooltip پنل حالا همین را صادقانه می‌گوید؛ اگر هیچ‌وقت ویدیوی مرکب نمی‌دهی، تریگر را روی Edge بگذار. (۵) **مودهای ACQUISITION به زبان آدم:** tooltip کمبو Detect حالا «چه وقت کدام» می‌گوید — Sample پیش‌فرض صادق؛ Peak Detect برای **شکار گلیچ** (نرخ نصف می‌شود، صادقانه گفته می‌شود)؛ Hi-Res برای **خط آرام‌ترِ سیگنال کند** (هر نصف‌شدن پهنای‌باند ~نیم‌بیت دقت عمودی)؛ Average برای **سیگنال تکرارشونده زیر نویز** (نویز دقیقاً ‎√N‎ کم می‌شود؛ رویداد یک‌بارمصرف میانگین می‌شود!)؛ Envelope برای **دیدنِ گلیچِ کمیاب حداقل یک‌بار** (min/max از N کپچر آخر روی صفحه می‌ماند). جعبهٔ N کنارش هم معنایش گفته شد: N بزرگ‌تر = نویز کمتر (Average) یا حافظهٔ گلیچ بیشتر (Envelope) — و پاسخ کندتر. **قاعدهٔ نمایش دیتا در تریگر (سؤالت):** پنجره = ‎10 × s/div × نرخ نمونه‌برداری‎ (کلامپ ۲..۲,۰۰۰,۰۰۰ نمونه)، نقطهٔ تریگر **وسط پنجره** (۵ دیویژن قبل، ۵ بعد) — یعنی همیشه ۱۰ دیویژن می‌بینی و s/div خودش عرض را تعیین می‌کند. Sinc هم ترجمه شد: **منحنی نرم بین نقاط** (فقط رسم؛ اندازه‌گیری‌ها روی نمونه‌های خام می‌مانند). (۶) **پرش پنل FFT بسته شد:** ردیف hint حالا **۴۸px ثابت** است (۳ خط رزروشده) — تیک Detrend هر متنی بیاورد، چیدمان پایین‌دست تکان نمی‌خورد؛ متن detrend هم فشرده شد (یک خط: «removeDC −0.1234 V · detrend −1.234E−5 V/s (Δ −0.25 V)») و علامتش قانونمند شد (میانگین منفی دیگر «--» چاپ نمی‌کند). **انتظار کنسول: 2836/0** (+۱ ردیف اثبات: سواپ زندهٔ β بیت‌به‌بیت معادل ساختِ تازه با β جدید + no-op قانون دوباره‌تایپ).

| # | Action | Expected |
|---|--------|----------|
| 0 | Pull → Clean → Rebuild → کنسول | بیلد پاک؛ `Failed: 0` — **2836/0** |
| 1 | **مارکرها به فاصله:** پنل FFT؛ ران زنده؛ ۳–۴ مارکر (Peak/◀Peak/Peak▶) روی پیک‌های **نزدیک** هم بگذار + ۲ مارکر دور | مارکرهای نزدیک **هر کدام لاین خودش** (بالا/پایین هم)؛ مارکرهای دور هر دو خطِ بالای چارت؛ دیگر هیچ چیپی روی چیپ نمی‌افتد — نه افقی نه عمودی؛ برچسب‌ها بالای ۴۵٪ چارت پایین نمی‌روند |
| 2 | **سینگل در تریگر:** مود Triggered، ران پیوسته روشن؛ **Single** را بزن (بدون استاپ دستی) | کپچر تازهٔ سینگل همان‌جا روی چارت **می‌ماند** (تاریک نمی‌شود/خالی نمی‌شود)؛ لیست کپچر رفرش می‌شود؛ hint: «Single — capture #N held on screen (…ms window)…»؛ Run برای پیوسته، Single دوباره برای بعدی |
| 3 | **سینگل از حالت خاموش:** استاپ کن، چند ثانیه صبر، Single | کپچر می‌آید و می‌ماند (این مسیر قبلاً هم گاهی کار می‌کرد — حالا هر دو مسیر قانون یکسان دارند) |
| 4 | **β/σ زنده:** STFT، Window=Kaiser، ران live؛ وسط ران β را ۵ → ۱۴ کن | hint: «Live window updated — β=14 … rides the NEXT frame»؛ از همان فریم بعد دامنهٔ نشت پایین می‌آید (skirt تنگ‌تر) — **بدون استاپ/ران**؛ فریم‌های قدیمی آبشار شکل قبلی خودشان را نگه می‌دارند؛ Gaussian هم همینطور با σ |
| 5 | **مودهای acquisition:** tooltip کمبو Detect (و جعبهٔ N، و Sinc) را بخوان | هر مود «چه وقت» خودش را دارد (شکار گلیچ / خط آرام / سیگنال تکرارشونده زیر نویز / گلیچ کمیاب) + قانون N؛ اعداد پنل با قانون مود می‌خوانند (Peak/Hi-Res نرخ نصف؛ Average نرخ کامل، نویز ‎√N‎) |
| 6 | **ویدیو:** تریگر را روی Video بگذار (سیگنال معمولی بنچ)؛ tooltip پنل را بخوان | tooltip صادق است: «IT IS NOT A FAKE MODE… needs composite video»؛ روی سینوس status روی «armed» می‌ماند (شلیک نمی‌کند — طبیعی)؛ به Edge برگرد |
| 7 | **پرش پنل FFT:** پنل FFT؛ تیک Detrend (± Remove DC) را وسط ران زنده روشن/خاموش کن | hint عدد می‌گوید («removeDC −0.1234 V · detrend …») و **ارتفاع پنل ثابت می‌ماند** — پنل‌های پایین (MARKERS/HOLD و بعدی) تکان نمی‌خورند |
| 8 | **ردیف‌های باز R282j (۸ و ۹):** ماسک 10Hz + فریز اولِ ران | همان عددخوان‌های کارت قبل — اگر گرفتی، ریشه با عدد بسته می‌شود |

**R282l (سینگل ریشهٔ دوم + حذف ویدیو + گشایش فاز AWG):** (۱) **سینگل — ریشهٔ واقعی دوم، سمت کپچر:** فیکس نمایشی R282k لازم بود ولی نصف ماجرا بود. Single تنها مسیرِ Stop→Start با فاصلهٔ صفر در کل برنامه است: Stop تیرداون دستگاه را به پس‌زمینه می‌سپارد (join تسک + فرمان STOP روی وایر با تایم‌اوت ۵۰۰ms×۲ + ضربان settle ۲۵۰ms + خواندن finals + Close ≈ به‌راحتی >۱۵۰۰ms) و TryBuildSources فقط ۱۵۰۰ms صبر می‌کند و **فست‌فیل** می‌دهد («previous session is still closing» در یک خط کم‌رنگ) — سینگل هرگز استارت نمی‌خورد؛ «هیچ اتفاقی نمیافته» همان این بود. Stop→Run دستی کار می‌کرد چون انسان چند ثانیه صبر می‌کند. حالا RestartAfterTeardown: انتظار teardown روی نخ پس‌زمینه + **قانون تیکیت** (هر استارت جدیدتر، ری‌استارتِ صف‌شده را می‌کشد) + استارت خودکار لحظهٔ آزاد‌شدن برد + خط hint که می‌گوید چه خبر است. مسیر rearm (s/div در سگمنتد) همین نعل را خورد. (۲) **تریگر Video حذف شد** — حکم بنچ خودت: موتورش واقعی بود (جداکنندهٔ سینک PAL/NTSC) ولی به سیگنال ویدیوی مرکب نیاز دارد که هیچ‌وقت نمی‌دهی؛ روی بنچ فقط ران را قفل می‌کرد. کل خانواده رفت: آیتم کمبو، پنل، هر دو builder، دو فایل Core، ۱۴ ردیف کنسول. (۳) **فاز AWG باز شد — ممیزی فاز ۱ کامل:** `docs/AWG_AUDIT_R282l.md` — پاسخ ده سؤال پرامپت با عدد + دیوارهای حسابی: سقف DAC داخلی **1 Msps** → با کف ۲۵۶ نقطه/دوره، سقف Mode A = **3.9 kHz** (مثال ۱۰kHz خود پرامپت N=100 می‌خواهد — زیر کفِ خودت!)؛ گرهٔ تایمر = fs²/240MHz (در 1MHz قدم 4.17kHz، در 20kHz فقط 1.67Hz)؛ ساعت فعلی 20kHz داربست **دقیق** است (240M/20k=12000 صحیح)؛ پلنر `DacClock.Solve` با requested/actual/error ppm **از قبل در Core هست و تست شده** — فقط به خروجی واقعی وصل نیست؛ ادیتور قانون درز ρ≤1.05 + SNAP را دارد. شکاف اصلی: **پل R211** (دانلود جدول + تایمر پویا + start/stop دو کاناله) + موتور DAC عمومی فرمویر + پنل خروجی برد + انتخاب هوشمند N. سه تصمیم با توست (انتهای سند): کف نقاط ۲۵۶ یا ۶۴؟ دو تایمر مستقل یا نسبت صحیح؟ DDS الان یا فقط فضا؟ **انتظار کنسول: 2822/0** (−۱۴ ردیف ویدیو — پایین‌آمدن شمارش عمدی است).

| # | Action | Expected |
|---|--------|----------|
| 0 | Pull → Clean → Rebuild → کنسول | بیلد پاک؛ `Failed: 0` — **2822/0** (۱۴ ردیف ویدیو حذف — عدد کمتر از راند قبل عمدی است، نه خطا) |
| 1 | **سینگل وسط ران (مهم‌ترین):** مود Triggered، ران پیوسته روشن، سیگنال وصل → **Single** | اول hint: «Single — the previous session is still closing the board…» → چندصد ms تا ~۲s بعد (بسته‌شدن سشن قبلی) ران سینگل **خودش استارت** می‌خورد → کپچر روی چارت می‌ماند + «Single — capture #N held on screen (…ms window)» + لیست کپچر رفرش؛ دیگر هیچ‌وقت «هیچ اتفاقی نمیافته» نیست |
| 2 | **سینگل دوبل:** وسط انتظارِ صف، دوباره Single بزن / یا اول Run بزن | قانون تیکیت: استارت جدیدترِ صف‌شده را می‌کشد — هیچ سینگلِ فاسد روی ران جدید شلیک نمی‌شود |
| 3 | **سینگل از استاپ:** برنامه استاپ، چند ثانیه بعد Single | مستقیم استارت (بدون صف) — کپچر می‌آید و می‌ماند |
| 4 | **ویدیو:** کمبوی تریگر را باز کن | دیگر مورد **Video نیست** (۱۱ خانواده تا A→N×B)؛ هیچ مودی ران را قفل نمی‌کند |
| 5 | **ممیزی AWG:** `docs/AWG_AUDIT_R282l.md` را بخوان — مخصوصاً «دیوارهای حسابی» و سه تصمیم فاز ۳ | جدول Fout_max، قانون گرهٔ تایمر، و سه سؤال: کف ۲۵۶ یا ۶۴؟ دو تایمر یا نسبت صحیح؟ DDS الان یا بعد؟ — جوابت فاز ۳ (معماری) را باز می‌کند |
| 6 | **ردیف‌های باز R282j (۸ و ۹)** + بقیهٔ کارت R282k (۱–۷) | همان انتظارات — ردیف ۶ کارت R282k (ویدیو) با حذف این راند منسوخ شده |

**R282m (فاز اصلی AWG — وایر کامل دو سمت + سینگل راند سوم=رصدپذیری):** (۱) **فاز اصلی هر دو سمت** (خواستهٔ «فاز اصلی رو هم شروع کن… هم سمت نرم افزار هم سمت سخت افزار»): فرمان‌های نو روی کنترل‌پلن — **SET_DAC 0x17** (TLV: کانال/N/PSC/ARR/هدف-mHz یا توقف) + **SET_DAC_DATA 0x18** (باینری ‎[ch][pad][count u16][کدها]‎ — چون بایت طول TLV سقفش ۲۵۵ است، چانک ۵۱۰-کدی در TLV نمی‌گنجد؛ ‎4+2×510=1024‎ دقیقاً سقف payload). **هاست صاحب اعداد است:** پلنر `DacClock.SelectPoints` (exact اول، بعد کمترین |ErrorHz|، بالای کف کوچک‌ترین N، زیر کف **بزرگ‌ترین** N؛ دیوار 1Msps؛ رفض با عدد — سقف cycle-based ≈15.6kHz) → N/PSC/ARR → `EnfDevice.SetDacWaveform` فریم‌به‌فریم اکو را تطبیق می‌دهد (قانون سختِ پیشرفت: چانکِ ACKشده-but-ذخیره‌نشده با عدد رد می‌شود). **دستگاه مطیع + اکو:** `enf_dac.c` نو (arm/append/complete) + موتور پورت — جدول ۲×۴۰۹۶ u16 (16KiB استاتیک)، کپی در بافر DMA هم‌خطِ ۳۲بایتی، **D-cache clean روی دقیقاً همان span گردشده به خط** (200B→224)، **NDTR=N**، کانال A روی TIM7 (TSEL6، مسیر اثبات‌شدهٔ TestTones) و کانال B روی **TIM2** (TSEL1) — هر دو APB1 با 240MHz پس یک ریاضیِ پلنر برای هر دو کانال؛ دیوار 1Msps در پورت هم گارد شده؛ تعارض TestTones با takeover (فرمان جدیدتر می‌برد). هر عدد این پاراگراف در باتری C پین شده (host 160/160 ×۲ با ASan، stub 114/114 ×۲). (۲) **سینگل راند سوم:** ممیزی ایستا همهٔ مسیرها را سالم یافت (SetXRange/PushCaptureHistory/board.Start/زرهٔ R282k) — پس شکالت باقی‌مانده = سکوت؛ فیکس این راند **رصدپذیری** است: hint «Single — ARMED: خانواده روی CHx @ سطح خام (نمایشی y V)، لبه — waiting…» لحظهٔ زنده‌شدن، **نگهبان ۵ثانیه‌ای** که اگر کپچر نیامد همین اعداد را دوباره می‌گوید، و **زرهٔ حلقه** (اکسپشن بخش post-capture حالا hint صادقانه + پایان تمیز ران، نه کشته‌شدن بی‌صدای تسک). اگر Run شلیک می‌کند ولی Single نه — یک کلمه بگو کدام. **انتظار کنسول: 2854/0** (+۳۲ ردیف: ۱۲ پلنر Core + ۱۰ سیم Transport + ۱۰ جریان EnfDevice).

| # | Action | Expected |
|---|--------|----------|
| 0 | Pull → Clean → Rebuild → کنسول | بیلد پاک؛ `Failed: 0` — **2854/0** (+۳۲ ردیف AWG: پلنر/سیم/جریان) |
| 1 | **سینگل (راند سوم):** مود Triggered، سیگنال وصل، Run روشن → **Single** | hint «Single — ARMED: …» فوراً؛ اگر شلیک شد: کپچر + «capture #N held on screen»؛ اگر ۵ث شلیک نشد: hint دوباره با همان اعداد + «Check the level / edge / channel» — سکوت دیگر وجود ندارد؛ اگر Run شلیک می‌کند ولی Single نه، متن hint را بفرست |
| 2 | **سینگل عمداً بی‌شلیک:** سطح تریگر را خارج سیگنال بگذار → Single | ۵ ثانیه بعد hint نگهبان با اعداد (سطح خام/نمایشی، لبه، کانال) — سپس با Stop جمعش کن |
| 3 | **خطای نمایش مسلح:** وسط ران سینگل‌مانند، اگر متن «Triggered run ended by a display-path fault» آمد | متن اکسپشن را بفرست — زرهٔ حلقه حالا مرحلهٔ شکست را نام می‌برد |
| 4 | **ممیزی سیم/پلنر (نرم‌افزاری):** کنسول را بگرد | ۳۲ ردیف R282m سبز — از جمله «AWG planner: 10 Hz sine = N 64, PSC 599, ARR 624 … EXACT» و «the CONFIG payload (ch 1, N=100, PSC=239, ARR=999, 10 Hz)» |
| 5 | **فاز اصلی روی بنچ (بعد از فلش فرمویر نو):** فلش R282m را بریز؛ ترمینال را باز نگه دار | خط‌های `DBG awg:` با تمام حساب‌ها (N/PSC/ARR/fs/Fout/NDTR) وقتی پنل AWG در راندهای بعد جدول می‌فرستد |
| 6 | **ردیف‌های باز قبلی** (R282j ۸و۹: ماسک 10Hz + فریز اولِ ران) + کارت R282l (۱–۵) | همان انتظارات |

**R282n (پنل BOARD OUTPUT ادیتور — سه حکم):** (۱) **«چطور سیگنال را به بورد بفرستم؟»** — بخش نو زیر LOOP SEAM: دکمه‌های **«→ DAC A (PA4)»** / **«→ DAC B (PA5)»** + **«■ Stop A/B»**. بوردِ دستگیره، سشنِ زندهٔ خود اسکوپ است (`ScopeTapHub.LiveBoard` — قانون تک-سشن؛ ادیتور هرگز دستگاه خودش را باز نمی‌کند؛ بدون ران → «NO live board — start a board run on the scope first»). مسیر: cut اولین-بازگشت با سقفِ **بورد** (16..4096 — بزرگ‌تر با عدد رد می‌شود) → `DacClock.Solve` → ردِ pre-flight بالای 1Msps → `EncodeCodes` (کد ۱۲بیتی = `round(v/Vref×4096)` به کلمپ 0..4095، هر کلمپ **شمرده**) → `SetDacWaveform` روی ترد پس‌زمینه (آپلود و استاپ هر دو — UI هرگز قفل نمی‌کند؛ دکمه‌ها تا پایان کار `_dacUploadBusy` غیرفعال). verdict = **اکوی خود بورد** (N/PSC/ARR/stored + PinNote + بازهٔ codes + clip)؛ اگر بورد گفت «bad command» → «the flash predates R282m (reflash the board)». (۲) **شبح لوپ** (حکم «اندِ نمایش = برگشتِ لوپ به ابتدا»): ترسیم حالا **دقیقاً N نمونهٔ واقعی** جدول است — نقطهٔ بستنِ نمایشیِ قدیمی (که «سیگنال روی شروعش تمام می‌شود» خوانده می‌شد) حذف شد؛ به‌جایش ادامهٔ **خط‌چین کم‌رنگ** (خط ۱، رنگ ‎0x6E768C‎، dash ‎{2,3}‎، طول ‎G=clamp(N/8, 4, 64)‎) یک دوره به راست بازتاب می‌دهد که جدول چه می‌کند وقتی می‌چرخد. (۳) **هدر صادق** (حکم «فرکانس‌های هدر چرت‌اند»): 48k با برچسب **«authoring fs»** جدا شده و خط **PIN** (PinNote: ‎PSC/ARR → fs، f، EXACT یا Hz/ppm‎) فقط از پلنِ واقعِ همان کانال می‌آید؛ گزارش H7 موتورهای واقعی را نام می‌برد (TIM7 → A/PA4، TIM2 → B/PA5، هر دو APB1 240MHz) و اسکیل پین (codes min..max، clip شمرده، سقف 4096). آپلود روی جدولِ **Effective** می‌رود (scale/offset/invert اعمال‌شده). mirror این راند: `tools/mirrors/mirror_r282n.py` (۱۵/۱۵؛ لوپ ۲۸۸نقطه‌ای f*=166.67Hz → PSC=49/ARR=99/fs=48k **EXACT** در آن بازتولید شده). کنسول: **بدون تغییر — 2854/0** (این راند UI است، دوقلوی Python آن است).

| # | Action | Expected |
|---|--------|----------|
| 0 | Pull → Clean → Rebuild → کنسول | بیلد پاک؛ `Failed: 0` — **2854/0** (R282n ردیف کنسولی ندارد — دوقلو: mirror_r282n 15/15 + static 167/167) |
| 1 | **بدون ران:** ادیتور موج اختیاری را باز کن، جدولی بساز → «→ DAC A (PA4)» | «Board: NO live board — start a board run on the scope first» — بدون کرش، بدون قفل |
| 2 | **آپلود زنده:** اسکوپ را روی بورد Run کن → ادیتور → «→ DAC A (PA4)» | verdict «Board: DAC A (PA4) RUNNING — the board's own echo: N=… PSC=… ARR=… stored N/N · PIN: fs … f … · codes ….. (12-bit, Vref … V) — nothing clipped»؛ دکمه‌ها حین آپلود خاموش، بعد برمی‌گردند |
| 3 | **موج روی پین:** پروب CH1 (یا CH2) اسکوپ را به PA4 بزن → دکمهٔ B را هم امتحان کن (PA5) | موج جدول با فرکانسِ خط PIN روی پین؛ کانال‌ها مستقل (تایمرهای جدا) و هم‌زمان |
| 4 | **شبح لوپ:** جدول سینوسی ۲۸۸نقطه‌ای یک‌دوره بساز | trace دقیقاً ۲۸۸ نمونه + ادامهٔ خط‌چین کم‌رنگ (۳۶ نمونهٔ اول، یک دوره به راست) — انتها دیگر «روی شروع» نمی‌نشیند |
| 5 | **هدر صادق:** fs تیونینگ را 48k بگذار؛ پلن H7 را باز کن | «authoring fs 48000 Hz (f … at the authoring fs)» جدا از «PIN: …» — دیگر 48k به پین نسبت داده نمی‌شود |
| 6 | **clip:** offset/scale را طوری بگذار که جدول از Vref بیرون بزند → دکمهٔ ارسال | verdict با «[!] N samples CLIPPED (the pin saturates at 0/Vref — lower the scale/offset)» — عدد شمرده‌شده، نه سکوت |
| 7 | **فلش قدیم:** اگر بورد فلشِ پیش از R282m دارد → دکمهٔ ارسال | «REFUSED — bad command → the flash predates R282m (reflash the board)» |
| 8 | **توقف:** «■ Stop A» / «■ Stop B» | موج می‌ایستد (قانون takeover با TestTones پابرجا)؛ متن دکمه/وضعیت صادق |
| 9 | **ردیف‌های باز:** R282m ردیف‌های سینگل (۱–۳) + ممیزی بنچ (۴–۵) + R282j ۸و۹ | همان انتظارات |

**R282o (آیکون‌ها — حکم «برنامه آیکون نداره، هر پنجری هم که باز میشه آیکونی نداره»):** طرح انتخابی خودت (گزینهٔ ۲ از دو کاندیدا) به یک ‎.ico‎ واقعی چندسایزی تبدیل شد — ‎Resources/app.ico‎، هفت تصویر ‎16/24/32/48/64/128/256‎، ۳۲بیت RGBA (گوشه‌های شفاف طرح حفظ شدند). **سیم‌کشی:** (۱) ‎<ApplicationIcon>‎ در csproj — آیکون خودِ exe: اکسپلورر، تسک‌بار، Alt-Tab؛ (۲) هر ۳۹ پنجرهٔ ‎Window‎ درخت ‎Icon="/Resources/app.ico"‎ می‌گیرد (پنجرهٔ دموی Charting با URI کامپوننتی ‎/OcsFFT.App;component/…‎ چون در اسمبلی دیگری lives). کنسول: **بدون تغییر — 2854/0** (این راند UI است؛ دوقلو: mirror_r282o 10/10 + static 168/168).

| # | Action | Expected |
|---|--------|----------|
| 0 | Pull → Clean → Rebuild → کنسول | بیلد پاک؛ `Failed: 0` — **2854/0** (راند آیکون ردیف کنسولی ندارد) |
| 1 | **exe:** پوشهٔ بیلد را در اکسپلورر باز کن | ‎Enf.OcsFFT.App.exe‎ آیکون انتخابی‌ات را دارد (نه آیکون پیش‌فرض) |
| 2 | **اجرای برنامه:** دابل‌کلیک → تسک‌بار و Alt-Tab را نگاه کن | آیکون همان طرح؛ پنجرهٔ اصلی و هر پنجره‌ای که باز می‌کنی (FFT، اسکوپ، ادیتور موج، دیالوگ‌ها،…) همان آیکون را دارد — دیگر هیچ پنجره‌ای روی پیش‌فرض نیست |
| 3 | **سایزها:** آیکون را در اکسپلورر با نمای Large/ExtraLarge ببین | در همهٔ سایزها تمیز و خوانا (تصویر ۲۵۶px برای نمای بزرگ) |
| 4 | **ردیف‌های باز:** R282n (۱–۹) + R282m (۱–۶) | همان انتظارات |

**R282p (قوانین مقیاس DAC — دو خواستهٔ صریح):** (۱) **شیفت DC موقع ارسال** (حکم «سیگنال منفی داریم و دک منفی نمی‌سازه … یک گزینه که پیش‌فرض فعال باشه»): چک‌باکس **«DC shift on send (midline → Vref/2)»** در بخش BOARD OUTPUT، **پیش‌فرض روشن** — خطِ میانی لوپ قبل از انکود به Vref/2 می‌رود؛ verdict آفست اعمالی را با عدد می‌گوید (`· DC +1.650 V`)؛ سرریز همچنان کلیپ و شمرده. خاموشش = جدول دست‌نخورده (منفی‌ها در 0V کلمپ — برای جدول‌های از قبل 0..Vref یا DAC/آفست خارجی). ریشهٔ «لبِ بریده»ای که روی پین دیدی همین کلمپِ منفی بود. (۲) **بیت مؤثر DAC** (حکم «کانفیگ دک چند بیتی باشه و محاسباتش هم درست در نظر بگیری»): کمبوی **Effective bits: 12/10/8** — سیلیکون ۱۲بیت است؛ بیت کمتر = کوانتیزه خشن‌تر: `code = round(v/Vref × 2^bits)` سپس `<< (12−bits)` تا مقیاس کوچک‌تر همچنان کل 0..4095 پین را بپوشاند (۱.65V در ۸بیت → 128<<4 = 2048 — همان میانگین). گزارش: LSB، بدترین پله، **SQNR = 6.02·bits + 1.76 dB**. **صادقانه:** فرکانس هرگز به بیت وابسته نیست — تایمرِ pacing آن را می‌سازد؛ اکوی خودت (N48 PSC32 ARR100 → fs=72007.2 → **1500.15 Hz** یعنی +0.15Hz/+100ppm) همین را می‌گوید؛ بیت فقط کف نویز را می‌گذارد. **یک قانون:** `EncodeForPin` هم پیش‌نمایش Compute هم ارسال → DAC را می‌سازد — چیزی که می‌بینی همان است که پین می‌نوازد. کنسول: **2855/0** (+۱ ردیف گلدن ۸بیتی).

| # | Action | Expected |
|---|--------|----------|
| 0 | Pull → Clean → Rebuild → کنسول | بیلد پاک؛ `Failed: 0` — **2855/0** (+۱ ردیف: «AWG codes (R282p): the EFFECTIVE-bits law — 8-bit codes ride the 12-bit wire at FULL scale…») |
| 1 | **شیفت DC (پیش‌فرض):** جدول کوسینوسی دوقطبی بساز → Compute | گزارش: «DC shift +1.650 V applied (midline → Vref/2 — the pin swings 0..Vref only…)» + codes مثلاً ‎0..4095‎ و «nothing clipped» (مگر پیکِ دقیقاً full-scale که کلیپش شمرده می‌شود — قانون انکودر) |
| 2 | **روی پین:** همان جدول را → DAC A بفرست؛ پروب CH2 را PA4 بزن | موج **کامل و دوقطبی‌شکل** حول Vref/2 — دیگر «لبِ بریده» نیست؛ verdict خط `· DC +1.650 V` دارد |
| 3 | **خاموش:** تیک DC shift را بردار → Compute/ارسال | گزارش: «NO DC shift — …» و کلمپ‌های منفی شمرده در clip count؛ پین نیم‌موج می‌نوازد (رفتار قدیمی، حالا صادقانه با عدد) |
| 4 | **بیت ۸:** Effective bits را 8 کن → Compute | گزارش: «12-bit right-aligned (DHR12Rx), 8 effective bits — codes .. = volts/Vref × 256 << 4 …, LSB 12.9 mV, worst ±6.4 mV, SQNR ≈ 49.9 dB (the frequency never depends on the bits — the timer makes it)» |
| 5 | **پلن فرکانس دست‌نخورده:** با 8 بیت همان f* را بده | خط PIN دقیقاً همان PSC/ARR/fs/f قبلی — بیت روی فرکانس اثری ندارد (قانون، نه شعار) |
| 6 | **ردیف‌های باز:** R282o (۱–۳) + R282n (۱–۹) + R282m (۱–۶) | همان انتظارات |

**R282q (صداقت نمونه‌برداری + خوانش‌های FFT — ریشهٔ «110/130 کیلو اصلاً ران نمیشه»):** فریم‌ور درخواست را روی **نردبان تایمر 240MHz** حل می‌کند و اکو **نرخِ واقعی** را برمی‌گرداند (‎ENF_ResolveRate‎)؛ هاست قبلاً ‎echo == request‎ می‌خواست → هر نرخِ خارج از نردبان = «echo mismatch» و ران هرگز شروع نمی‌شد. الگوی بنچت دقیقاً همین بود: ‎100/120/150/200/250k‎ دقیق‌اند (ران شدند)، ‎110k → 109991‎ و ‎130k → 130011‎ (رد شدند!). حالا: پذیرش با **دوقلوی نردبان** روی هاست تأیید می‌شود (‎ResolveRateHz‎ — عددبه‌عددِ قانون C، با همهٔ گلدن‌های باتری C)، **گرید همهٔ محاسبات = نرخِ اکو‌شده** (متِرها/محور FFT/فرکانس‌ها — دیگر هرگز فرضِ 110k روی رانِ 109991)، خلاصهٔ applied-settings می‌گوید ‎109.991 kS/s (req 110 kS/s, −9 Hz)‎، و اکوی دروغگو (نه درخواست نه پلهٔ نردبان) همچنان با **هر دو عدد** رد می‌شود. **خوانش‌ها:** فرمت فرکانس FFT سه‌اعشاری شد (‎10.466k‎ نه ‎10.47k‎ — حکم «دقت سه رقم»)؛ **فرکانسِ FFT کنار فرکانس خودِ اسکوپ** می‌نشیند (چیپ quick-measure و ردیف Frequency جدول Measurements: «‎10.466 kHz · FFT 10.470 kHz‎» — دو موتور، دو عدد)؛ و censوس حالا ‎lag=‎ چاپ می‌کند — **بک‌لاگ به ثانیه** (عددی که ماندگاریِ ۶۵ثانیه‌ای خودش را همان‌جا می‌نوشت). شکار تأخیر طبق قانون R282b با عدد می‌شود: در لحظهٔ تأخیر همان یک خط census را بفرست (‎pull= · buf= · lag= · box= · xq=‎). کنسول: **2858/0** (+۳ ردیف نردبان).

| # | Action | Expected |
|---|--------|----------|
| 0 | Pull → Clean → Rebuild → کنسول | بیلد پاک؛ `Failed: 0` — **2858/0** (+۳ ردیف: «110 kHz resolves on the ladder … RUNS» · «requested -> actual with the honest delta» · «a lying echo … refused with BOTH numbers») |
| 1 | **نرخ‌های مرده:** رولینگ، نرخ را ‎110k‎ بگذار → Run | **ران سبز** (قبلاً echo mismatch می‌داد)؛ خلاصهٔ applied-settings: «‎109.991 kS/s (req 110 kS/s, −9 Hz) · 16-bit · 8.5 c · CH1‎» |
| 2 | **130k هم:** همان با ‎130k‎ | ران سبز؛ «‎130.011 kS/s (req 130 kS/s, +11 Hz)‎» |
| 3 | **گرید صادق:** روی رانِ ‎110k‎ سیگنال مرجع بده؛ فرکانس FFT و فرکانس اسکوپ را با سیگنال‌جنراتور خارجی مقایسه کن | اعداد روی **نرخ واقعی** حساب می‌شوند (نه فرض درخواست) — اختلاف سیستماتیک ‎−81.8 ppm‎ نیست |
| 4 | **سه‌اعشاری:** FFT زنده روی تون تمیز | ‎f0‎ با سه رقم: «‎10.466k‎» (نه «‎10.47k‎») |
| 5 | **FFT کنار اسکوپ:** ران اسکوپ + پنجرهٔ FFT روی Live همان کانال | چیپِ CH بالای چارت: «‎CH1 Vpp … · 10.466 kHz · FFT 10.468 kHz‎»؛ ردیف Frequency جدول Measurements همین را دارد — دو موتور دو عدد، کنار هم |
| 6 | **تأخیر (شکار با عدد):** سمپل‌ریت پایین (مثلاً 10k)؛ فرکانس DAC را عوض کن و زمان واکنش اسکوپ را ببین؛ **در ثانیه‌ای که تأخیر دیدی یک خط census را کپی کن** | خط census با ‎lag=‎: سالم = ‎lag=0.0..0.1s‎؛ اگر دقایق خواندی، خودِ ‎lag=‎ عددش را می‌گوید و ‎pull=/buf=/box=‎ لایهٔ مقصر را نام می‌برند — بدون این عدد دیگر نظریه نمی‌دهم (قانون R282b) |
| 7 | **ردیف‌های باز:** R282p (۱–۵) + R282o (۱–۳) + R282n (۱–۹) + R282m (۱–۶) | همان انتظارات |

**R282r (راند برند — آیکون نسل دو + نام‌ها):** (۱) **آیکون امضادار ENF:** طرح انتخابی خودت (گزینهٔ ۲ از نسل دوم — با وردمارک ENF و جزئیات غنی‌تر مرتبط با پروژه: گرافیکول اسکوپ، موج نئونی، میله‌های FFT، رگه‌های مدار) جایگزین شد — همان سیم‌کشی R282o (‎<ApplicationIcon>‎ + هر ۳۹ پنجره)، فایل ‎app.ico‎ نو با هفت سایز 16..256 و ۳۲بیت RGBA. (۲) **یک استاندارد نامی:** هر پنجرهٔ کارکرده روی طرح واحد ‎«ENF OcsFFT — <ماژول>»‎ رفت: ‎Console‎ · ‎Oscilloscope‎ · ‎FFT Analyzer‎ · ‎STFT Spectrogram‎ · ‎Waveform Editor‎ — تگ‌های داخلی راندها (R33/R223) از عنوان‌ها رفتند (عنوان سطح محصول است، نه یادداشت باستان‌شناسی). کنسول: **بدون تغییر — 2858/0**.

| # | Action | Expected |
|---|--------|----------|
| 0 | Pull → Clean → Rebuild → کنسول | بیلد پاک؛ `Failed: 0` — **2858/0** (راند برند ردیف کنسولی ندارد) |
| 1 | **آیکون v2:** اکسپلورر / تسک‌بار / Alt-Tab | طرح امضادار ENF با جزئیات جدید — در همهٔ سایزها تمیز |
| 2 | **عنوان‌ها:** پنجره‌های Console · Oscilloscope · FFT · STFT · Waveform Editor را باز کن | همه با پیشوند ‎ENF OcsFFT —‎ و نام ماژول؛ بدون تگ‌های راند |
| 3 | **ردیف‌های باز:** R282q (۱–۷) + بقیه | همان انتظارات |

**R282s (قرارداد رندر + آگاهی از تغییر AWG):** ریشهٔ کلاسِ «کانال از چارت غیب می‌شود ولی متِرها/اوورویو/FFT زنده‌اند و فقط stop/run برش می‌گرداند»: سه سطح مختلف داده می‌خوانند — متِرها از درین، اوورویو از آینهٔ چارت، و **سریس چارت تنها سطحی است که می‌تواند تنهایی بیمار شود**. قانون نو: یک بار در ثانیه هر کانالِ نمایش‌داده‌شدهٔ رولینگ سه نشانهٔ بیماری را چک می‌کند (پنجرهٔ ترسیم‌ناپذیر در حالی که داده جلو رفته · لبهٔ ترسیم >۷۵٪ پنجره عقب‌تر از لبهٔ زندهٔ ران · کل پنجره بیرون از نمای محور) و خط بیمار **از خودِ آینه بازسازی می‌شود** (‎RebuildStreamFromMirror‎ — همان قانون ReanchorStream با دلتای صفر) — ترِیس در گرید واقعی خودش برمی‌گردد، بدون stop/run. censوس عددش را می‌گوید: ‎heal=‎ (۰ = سالم؛ هر ترمیم دیده می‌شود). **آگاهی از تغییر ورودی** (خواستهٔ «یه هشداری داده بشه که الان ورودی جدید اومده»): ادیتور بعد از اکوی RUNNING خودِ بورد گزارش می‌دهد (کانال، f دقیق پلن، EXACT یا نه) و اسکوپ هر گزارش را **یک بار** روی خط hint اعلام می‌کند: «AWG live: DAC A (PA4) — f 1437.39 Hz on the pin — the trace follows from the right edge». **عقب‌رفتنِ آرام CH1 نسبت به CH2 باگ نیست** — دو تایمر مستقل (TIM7/TIM2) دو پلن عدد صحیح‌اند؛ اختلاف چند-ppm واقعی است و PIN note و چیپ FFT-کنار-اسکوپ عددش را نشان می‌دهند؛ «ثابت‌ماندنِ» یکی همالیاسینگ دوره-تیک است (در 1.5kHz و تیک ~33ms دقیقاً ۵۰ دوره/تیک = منجمد به‌نظر می‌رسد؛ +100ppm دیگری = راه‌رفتِ آهسته). **پنجره‌های FFT و هارمونیک‌ها** (پرسش تو): پنجره روی **همهٔ** لوب‌ها اثر می‌گذارد — سطح سایدلوب نشتِ هر تون روی همسایه‌ها و کف را می‌سازد و ENBW پهنای نویز را؛ چون هارمونیک اول غالب است، دامنش بزرگ‌ترین چیز طیف است و اثر پنجره «فقط روی اولی» دیده می‌شود؛ برای هارمونیک‌های جدا و بدون همسایه، برآورد پیک تحت هر پنجره‌ای تقریباً بی‌طرح می‌ماند (همین را در بنچ دیدی: هارمونیک دوم با همهٔ پنجره‌ها ~2881). کنسول: **بدون تغییر — 2858/0**.

| # | Action | Expected |
|---|--------|----------|
| 0 | Pull → Clean → Rebuild → کنسول | بیلد پاک؛ `Failed: 0` — **2858/0** (راند رندر ردیف کنسولی ندارد) |
| 1 | **کانال غیب‌شده:** ران رولینگ دوکاناله طولانی؛ اگر کانالی از چارت افتاد (متِرها زنده) | **خودش برمی‌گردد** (حداکثر ~۱ث بعد — ترمیم از آینه)؛ در census همان ثانیه ‎heal=1‎ یا بیشتر؛ دیگر stop/run لازم نیست |
| 2 | **censوس سالم:** ران معمولی، یک خط census کپی کن | ‎heal=0‎ ثابت — عدد سلامت رندر؛ اگر بالای صفر خواندی همان ثانیه + ‎xdrift=/lag=‎ را بفرست (ردیب با عدد) |
| 3 | **اعلان AWG:** ران اسکوپ → در ادیتور جدول جدید → → DAC A | خط hint اسکوپ: «AWG live: DAC A (PA4) — f … Hz on the pin (EXACT) — the trace follows from the right edge» — یک بار به‌ازای هر آپلود؛ ترِیس قدیمی صادقانه از لبهٔ راست جایگزین می‌شود (یک پنجره عرض، فیزیک نه لگ) |
| 4 | **راه‌رفتنِ نسبی CH1/CH2:** دو کانال را به PA4 و PA5 بزن با همان f* | چیپ هر CH عدد FFT خودش را کنار عدد اسکوپ دارد — دو tون با اختلاف چند-ppm (دو تایمر مستقل)؛ برای نمای کاملاً ثابت مود Triggered را تست کن (فیلو-زنده رولینگ همیشه سیگنالِ در حال تغییر را نشان می‌دهد، صادقانه) |
| 5 | **پنجره‌ها/هارمونیک:** FFT با هارمونیک دومی که ساختی؛ پنجره‌ها را بچرخان | عدد f هارمونیک دوم تقریباً ثابت می‌ماند (برآورد پیک بی‌طرح)؛ کف نویز و دامن قلهٔ اول جابه‌جا می‌شود — قانون، نه شانس |
| 6 | **ردیف‌های باز:** R282r (۱–۲) + R282q (۱–۷) + بقیه | همان انتظارات |

**R282t (راند واکنش — باگِ خودِ قرارداد رندر پیدا و بسته شد):** (۱) **گیت heal هرگز شلیک نمی‌کرد** — censوس خط ‎pull=‎ پایهٔ ‎_chanPulledBase‎ را *قبل از* گیت به‌روز می‌کرد؛ در گیت دو عدد همیشه برابر بودند → هر کانال skip → قرارداد R282s روی بنچ تو هرگز اجرا نشد (غیب‌شدن‌ها، راه‌رفتن‌ها، تنها درمان auto-set). فیکس: قرارداد **اسنپ‌شات خودش** را نگه می‌دارد (‎_healPulledBase‎، به‌روز در پایان هر گذر) — مستقل از ترتیب censوس. شبیه‌سازی آینه: قانون قدیمی ۰ ترمیم در ۴ ثانیه بیماری؛ قانون نو ۴/۴. حالا انتظار واقعی: کانالِ غیب‌شده **حداکثر ~۱ ثانیه بعد خودش برمی‌گردد** و ‎heal=1+‎ در censوس دیده می‌شود. (۲) **قانون پایهٔ لوپ (کشف ۲× خودت):** ترکیب ‎sin(1000t)+0.7sin(1500t)+0.4sin(2500t)‎ اسپن‌شده به 3529: پایه = ‎gcd = 500‎ → تون اول در ‎2×‎ پایه → روی پین ‎2×3529 = 7058‎ می‌نوازد — FFT تو (7059) **درست می‌خواند**، معنا بی‌نام بود. حالا گزارش Compute خط قانون را می‌گوید: «Loop law: K=… cycles per loop — f* is the LOOP's own repetition rate; a component at the m-th multiple of the loop's base plays at m·f* (span composites so the FIRST term is the base)» و verdict خط ‎K=…/loop‎ دارد. ترفند خودت (مضرب‌های صحیح: 1000/2000/5000 → پایه = تون اول) حالا مکتوب است. (۳) **درصد full-scale (پرسش «۲ ولت به‌جای ۳»):** جدول ±1V با Vref=3.3 فقط ‎61%‎ دامنهٔ پین را می‌گیرد (codes 0..4095 → 2482 = 61%) — پین ولتِ خودِ جدول را می‌نوازد، هرگز full-scale‌سازی نمی‌کند؛ درصد حالا در گزارش و verdict هست (‎…% FS…‎) — برای پرکردن دامنه، دامنهٔ عبارت را بزرگ کن. (۴) **Auto-set کداپلینگ را دست نمی‌زند** (کد بازرسی شد — فقط V/div+Position را فیت می‌کند)؛ «AC دیده‌شدن» = سنتر کردنِ خط میانه است (سیگنال DC-شده وسط گرید می‌نشیند — طرح R268). (۵) **SNAP و دیوتی:** برش اولین-بازگشت هیچ نمونه‌ای را لمس نمی‌کند (prefix بیت‌دقیق، بدون resample) — دیوتی دست‌نخورده می‌ماند؛ فقط Crossfade درز را نرم می‌کند. (۶) **رحمانهٔ 20/26Hz باز است** (طبق قانون خودت: بدون عدد، نه نظریه) — verdict حالا کل پلن را می‌برد (‎N/PSC/ARR/K/loop · PIN · codes · %FS‎): دفعهٔ بعد که فرکانس پین غافلگیرت کرد، همان یک خط verdict را بفرست. **کرسر A/B در لایو** (پرش هنگام درگ) ثبت شد برای راند بعد. کنسول: **بدون تغییر — 2858/0**.

| # | Action | Expected |
|---|--------|----------|
| 0 | Pull → Clean → Rebuild → کنسول | بیلد پاک؛ `Failed: 0` — **2858/0** (راند UI) |
| 1 | **آزمون قرارداد:** ران رولینگ طولانی دوکاناله؛ صبر کن تا کانالی غیب شود یا عقب بیفتد | **خودش برمی‌گردد** (~۱ث)؛ censوس همان ثانیه ‎heal=1+‎؛ دیگر auto-set/stop-run لازم نیست |
| 2 | **censوس سالم:** | ‎heal=0‎ پایدار؛ اگر بالای صفر ماند، همان خط + ‎xdrift=/lag=‎ را بفرست |
| 3 | **قانون پایه:** ترکیب غیرمضرب (مثل 1000/1500/2500) را اسپن کن؛ Compute را بخوان | خط «Loop law: K=… — a component at the m-th multiple … plays at m·f*»؛ verdict: ‎K=1/loop… K=2/loop‎ و غیره — عدد m از خودت (تون اول ÷ پایه) |
| 4 | **مضرب صحیح:** 1000/2000/5000 → تون اول = پایه | FFT: قلهٔ اصلی دقیقاً روی f*، بقیه روی 2f* و 5f* (بنچ تمیز خودت) |
| 5 | **%FS:** جدول ±1V بفرست | verdict: «codes … (61% FS, 12-bit wire, Vref 3.3 V)» — برای دامنهٔ بیشتر، دامنهٔ عبارت را ببر بالا (پین full-scale‌سازی نمی‌کند) |
| 6 | **Auto-set:** بعد از auto-set کداپلینگ چنل را چک کن | کداپلینگ **دست‌نخورده** (DC می‌ماند DC)؛ فقط V/div و Position فیت می‌شوند و ترِیس DC وسط گرید می‌نشیند (سنترینگ، نه AC) |
| 7 | **20/26Hz (باز):** اگر دوباره فرکانس پین غافلگیرت کرد | همان خط verdict (‎N=… PSC=… ARR=… K=… · PIN: … · codes … %FS‎) را بفرست — پلن کامل در یک خط، ریشه با عدد |
| 8 | **ردیف‌های باز:** R282s (۱–۵) + R282r (۱–۲) + بقیه | همان انتظارات |

**R282u (سرشماری کد مرده — چهار حوزه):** موتور مکانیکی نو در ‎tools/mirrors/mirror_r282u.py‎ روی ۲۸۷ فایل ‎.cs‎ + ۵۵ ‎.xaml‎ سورس محصول، شش فایل حوزه را (اسکوپ ۱۰۴۰۱ خط · FFT ۴۱۸۸ · STFT ۱۳۱۵ · ادیتور ۱۹۱۲ + چارت ۲۶۵۸ و هاب ۳۸۲) censوس کرد: **۶۱۴ متد · ۴۰۱ فیلد · ۴۰۵ کنترلِ نام‌دار.** یافته‌ها: **۳ متد مرده** (حذف شد: `CreateBuffers` یتیمِ بازسازی حلقه‌ای R232؛ `StreamPositionOf` که R269 با شمارندهٔ خامش جایگزین کرد؛ و `OnPulseCondChanged`) · **۲۰ نامِ مردهٔ x:Name** (کنترل‌ها همه زنده‌اند — Click-سیم یا چیدمان؛ فقط نام‌ها وزنهٔ مرده بودند؛ بدون هیچ ارجاع ElementName/TargetName/FindName، ایزولهٔ per-window) · **صفر فیلد فقط-نوشتنی** · **صفر گیت بی‌مسلح** (۳۴ پرچم خام اولیه همه کوربینی موتور بودند: آرایه‌های بولی و انتساب عبارتی). **یافتهٔ «هرگز اعمال نشده» (کلاس خواستهٔ تو):** قانون تازه‌سازی ردیف شرط پالس نوشته شده بود ولی **هیچ کمبویی به آن سیم نبود** — `PulseCondCombo` به `OnAcquisitionConfigChanged` شلیک می‌کند که هرگز `UpdateTriggerControls` را صدا نمی‌زند؛ یعنی انتخاب شرت under/between ردیف «..» Max را هرگز نشان نمی‌داد تا یک تازه‌سازی اتفاقی دیگر. حالا قانون روی همان هندلری سوار است که کمبو واقعاً به آن سیم است (+ گارد InitializeComponent). **گیت دائمی:** سرشماری = چک #۱۷۴ — از این به بعد هر کد مرده‌ای که در این شش فایل بنشیند، بیلد با اسم و خطش رد می‌شود. گزارش کامل: ‎docs/DEAD_CODE_R282u.md‎. کنسول: **بدون تغییر — 2858/0**.

| # | Action | Expected |
|---|--------|----------|
| 0 | Pull → Clean → Rebuild → کنسول | بیلد پاک؛ `Failed: 0` — **2859/0** (تطبیق‌شده با بنچ خودت؛ شمار ردیف‌های runtime ملاک است) |
| 1 | **ردیف شرط پالس:** حالت Triggered → تریگر Pulse → شرط را روی under/between بگذار | ردیف «..» Max **همان لحظه** ظاهر می‌شود؛ روی شرت غیرمحدوده مخفی — بدون تغییر تایپ تریگر یا استارت/استاپ (این قانون تا حالا اعمال نمی‌شد) |
| 2 | **دودمان UI:** پنل‌های Math/Mask/Search/Export و دکمه‌های FFT/STFT/ادیتور را کلیک کن | همهٔ رفتارها مثل قبل — فقط نام‌های مرده حذف شدند، هیچ کنترلی نرفته |
| 3 | **ردیف‌های باز:** R282t (۱–۸) + بقیه | همان انتظارات |

**R282v (ردیف دوم سرشماری — همهٔ مخزن، عمیق‌تر):** سه کلاس نو که راند اول نمی‌دید: **(۱) متدهای مردهٔ گذری** — متدی که فقط متدِ مردهٔ دیگر صدا می‌زند (فیکس‌پوینت ماسک‌شده؛ زنجیره‌ها تا ته باز می‌شوند): **۱۶ مورد** حذف شد (باقی‌ماندهٔ راندهای گذشته؛ سه‌تایشان «تست هلپر»هایی بودند که تست‌شان دیگر وجود ندارد) · **(۲) کلاس‌های مرده: صفر** — سفید · **(۳) کلیدهای ریسورس:** ارجاع شکسته **صفر** (هیچ ‎{DynamicResource}‎ بی‌تعریف نیست) و **۱۲ کلید مرده** (۶ کلید × دو تم Dark/Light: Brush.Timestamp · ControlBase · DangerButton · PanelBorder · Size.CornerRadius · TextDim) حذف شد. **دو درس صداقت موتور (هر دو در خود موتور ثبت شد):** (۱) corpus اول فقط ‎src/‎ بود — پروژهٔ تست ‎tests/‎ را نگرفته بود و دو متد زنده (ApplyProvider/AddRule) را مرده نشان می‌داد؛ corpus حالا «هر آنچه sln کامپایل می‌کند» است. (۲) **قانون کلید-رشته‌ای:** ترمینال رنگ جهت‌ها را با برگرداندن نام کلید به‌صورت رشته از یک تابع می‌گیرد (‎BrushKeyFor‎ → ‎"Brush.Tx"/"Brush.Info"/"Brush.Wire"‎) — موتور اول فقط ‎FindResource("…")‎ مستقیم را می‌شمرد و سه کلید زنده را مرده اعلام کرده بود؛ حالا هر رشتهٔ نقل‌قولی برابر کلید، استفاده است (و چک قدیمی R281 هم همین را تأیید می‌کرد). چهار حوزهٔ راند اول زیر گیت خودش (#۱۷۴) همچنان پاک ماند. گیت دائمی دوم: **#۱۷۵**. خروجی سرشماری حالا **کاملاً سفید** است: ۰ متد · ۰ کلاس · ۰ ارجاع شکسته · ۰ کلید مرده. کنسول: **2859/0** (عدد بنچ تو ملاک — شمار runtime).

| # | Action | Expected |
|---|--------|----------|
| 0 | Pull → Clean → Rebuild → کنسول | بیلد پاک؛ `Failed: 0` — **2859/0** |
| 1 | **دودمان UI:** تم Dark/Light هر دو سالم؛ چند پنجره را باز کن | ظاهر بدون تغییر (فقط ریسورس‌های بی‌استفاده حذف شدند)؛ هیچ متن/دکمه‌ای نباید بی‌استایل شود — اگر شد، همان لحظه بگو (یعنی کلیدی واقعاً استفاده می‌شده) |
| 2 | **ردیف‌های باز:** R282u (۱–۳) + R282t (۱–۸) + بقیه | همان انتظارات |

**R282w (سرشماری سوم + چهار قانون بنچ):** (۱) **سرشماری سوم** با چهار کلاس نو — اعضای enum مرده (**صفر**، سفید) · پراپرتی‌های بی‌نام (**۱۴ حذف**: Oldest · PendingRx · Aggregator · IsStreaming · PendingBytes · IsDirty · Modified · AtLineStart · SourceRateHz · AvgMs · LastPhase · CutoffHz · IsInitialised · WireFramesDecoded) · **XAMLهای یتیم: دو کنترل کامل حذف شد** (KnobControl · OptionsDrawer — هیچ جا نمونه‌سازی نشده بودند؛ csproj از نوع SDK-glob) · فیلدهای خصوصی فقط-نوشتنی در کل مخزن (**۱ حذف**: ‎_snrDb‎) + درس موتور: ‎++‎/‎--‎ به‌عنوان عبارت = خواندن (‎_seq‎ زنده بود — کوربینی). خروجی هر چهار کلاس: **صفر/صفر/صفر/صفر.** (۲) **فرکانس نصف (پاسخ ریشه):** قانون اشمیت قدیمی با باند ۵٪ روی سیگنال مرکب، گودایی‌های سطح میانه را نمی‌دید و روی **هر عبور دوم** قفل می‌شد → دقیقاً f/2. قانون میز آنالیز (عبور خط میانه، بدون هیسترزیس + میانهٔ فواصل) به شمارندهٔ لایو پورت شد؛ ماشین اشمیت با مصرف‌کننده‌اش حذف شد. ردیف رگرسیون: کنسول **+1**. (۳) **رقابت کانال‌ها (+16ms):** دفترچهٔ lockstep تحملش «یک برش» = ۱۶.۷ms در بنچ تو بود و آن را به‌صورت آفست دائمی نگه می‌داشت (ترتیب تولد هرگز ترمیم نمی‌شد؛ خاموش‌کردن خواهر، دفترچه را حذف می‌کرد — برای همین تک‌کانال تمیز بود). قانون نو: دفترچه فقط هنگام **قحطی واقعی** (حلقهٔ خواهر خالی) گیر می‌اندازد — هرگز آفست ایستاده. (۴) **Auto-set فقط جای‌گذاری:** اسکیل دست نمی‌خورد مگر اینکه پوزیشن‌ها به‌تنهایی جا نشوند (پهنای >۸ div یا میانه بیرون ±5 div)؛ ری‌استارت استریم هم حذف شد (پوزیشن از خود Reanchor می‌رود). (۵) **جدول Measurements:** سقف ۱۴۰px (~۶ ردیف) → ‎MinHeight=280 · MaxHeight=470‎ (۱۲ ردیف ایستاده، اسکرول از ۲۰).

| # | Action | Expected |
|---|--------|----------|
| 0 | Pull → Clean → Rebuild → کنسول | بیلد پاک؛ `Failed: 0` — **2860/0** (+۱ ردیف R282w) |
| 1 | **فرکانس نصف:** همان سیگنال مرکب قبلی (یا هر ترکیب) روی CH1 | فرکانس اسکوپ دیگر **نصف FFT** نیست — همان عددی که میز آنالیز می‌داد (قانون یکسان) |
| 2 | **رقابت کانال‌ها:** دو کانال همزمان + FFT ریال‌تایم، تایم‌بیس 2ms/div، چند دقیقه | دیگر شیفت +16ms لازم نیست؛ دو ترِیس کنار هم می‌مانند؛ اگر جدا شدند همان خط census (‎pull=/lock=‎) را بفرست |
| 3 | **Auto-set:** با اسکیل دستی خودت بزن | فقط پوزیشن‌ها سنتر می‌شوند؛ V/div دست‌نخورده؛ بدون ری‌استارت چارت (ترِیسها می‌مانند)؛ فقط اگر سیگنال کلاً جا نشود V/div عوض می‌شود و hint می‌گوید |
| 4 | **جدول Measurements:** آنالیز را بزن | جدول حداقل ۱۲ ردیف ایستاده و تا ۲۰ ردیف بدون اسکرول — بعدش اسکرول |
| 5 | **سرشماری:** (خودکار — گیت #176 در بیلد) | هر کد مردهٔ نو در این کلاس‌ها = رد شدن بیلد با اسم و خط |
| 6 | **ردیف‌های باز:** R282v (۱–۲) + R282u (۱–۳) + بقیه | همان انتظارات |

**R282x (راند ترمیم — دو رگرسیون که بنچ خودت گرفت):** (۱) **خطای سریال ('DangerButton' resource not found):** سرشماری R282v دو کلید زنده را مرده خوانده بود چون ارجاع‌ها از الگوی مستقیم ‎FindResource("…")‎ نبودند — ‎FindResource(connected ? "DangerButton" : "PrimaryButton")‎ (سه‌گانه در ConnectionBar) و ‎ResolveBrush("Brush.Timestamp")‎ (هلپر در TerminalView). هر دو کلید در هر دو تم برگشتند و **قانون توجیه زنده** نوشته شد: هر کلیدی که نامش نقل‌قولی در corpus باشد هرگز حذف نمی‌شود (چک A3 آینه). (۲) **ردیف نویزی ۵۰Hz (۲۵۰kHz):** پورت بدون‌هیسترزیس R282w مصونیت نویز اشمیت را هم انداخته بود — نویز گاوسی سفید نزدیک هر عبور صفر، پیرهن کامل عبور را مهر می‌زد و میانه روی فاصلهٔ چتر (۴ نمونه) فرو می‌ریخت. **قانون نامتقارن (هر دو بنچ، یک قانون):** ریل‌های **مُهر** همان باند ۵٪-Vpp اشمیت می‌مانند (نویز و ویبل ناحیهٔ نزولی هرگز به آن نمی‌رسند) ولی ریل‌های **مسلح‌شدن** به خودِ میانه آمدند — گودی‌های کم‌عمقِ ترکیب دوباره مسلح می‌کنند و قفل f/2 ناممکن است. برای هر سیگنالی که از هر دو ریل می‌گذرد، مهرها **بیت‌به‌بیت همان قانون قدیمی**‌اند → گلدن نویزی همان عدد قدیمی (~50.006) را می‌دهد. شبیه‌سازی پایتونی هر پنج گلدن (نویزی ۵۰ · مرکب ۱۰۰۰ · مرکب سه‌تایی · سینوس تمیز · مربع ۲۵٪) پاس شد. کنسول: **2860/0**.

| # | Action | Expected |
|---|--------|----------|
| 0 | Pull → Clean → Rebuild → کنسول | بیلد پاک؛ `Failed: 0` — **2860/0** (ردیف نویزی سبز می‌شود) |
| 1 | **سریال:** دکمهٔ Connect را بزن (هر دو حالت وصل/قطع) | بدون هیچ خطای resource — دکمه در حالت وصل استایل قرمز DangerButton می‌گیرد، در حالت قطع PrimaryButton؛ timestamp های ترمینال رنگ خودشان را دارند |
| 2 | **هر دو تم:** Dark/Light را عوض کن | بدون خطا؛ ظاهر ترمینال و دکمه‌ها در هر دو تم سالم |
| 3 | **ردیف‌های باز:** R282w (۱–۶) + بقیه | همان انتظارات (فرکانس مرکب دیگر نصف نیست؛ ردیف ۱ نویزی همان‌جا در کنسول سبز می‌شود) |

**R282y (راند سه‌گانه — رولینگِ درس‌گرفته از تریگر + اتو-ستِ نجات + دیوار ARB):** (۱) **رولینگ (قانون «از حالت تریگر یاد بگیر»):** ریشهٔ بی‌واکنشی/شیفت، ماشین‌حالت append خود چارت بود — هر خط شمارندهٔ جریان و FIFO خودش را داشت و این‌ها از هم جدا می‌افتادند. حالت تریگر این بیماری را ندارد چون هر رفرش را از «یک اسنپ‌شات کران‌دار» می‌کشد (SetLineData — بدون state در هر خط). رولینگ حالا همان انضباط را دارد: درین فقط آینه را تغذیه می‌کند (FeedStreamMirror — overview و cursor و scrollback و لبهٔ زنده دقیق می‌مانند) و هر تیکِ نمایش، سری هر کانال مرئی را از ته‌رینگ عمیق «از نو» می‌نویسد (SetStreamWindow — Clear + جفت min/max در هر باکت، قانون R71 در هر نرخ). ماشین append از ساختار بازنشسته شد: چیزی نیست که واگرا شود یا کهنه شود — ورودی جدید به‌ساختار در یک تیک دیده می‌شود. خط math (۵) روی مسیر anchored خودش ماند؛ **حالت تریگر دست‌نخورده** (قانون خودت). (۲) **اتو-ست (قانون نجات):** ردیف مرئی هرگز دست نمی‌خورد — نه V/div نه پوزیشن (CH2_dc روی جای واقعی خودش می‌ماند). فقط ردیف ناپیدا نجات می‌یابد: اول پوزیشن (وقتی اسپن در ۸ دیویژن جا می‌شود)، V/div فقط وقتی هیچ پوزیشنی جواب ندهد. هر تغییری روی خودِ اسلایدرهای پنل می‌نشیند → سلکتور V/div و پوزیشن همان لحظه آپدیت‌اند. (۳) **دیوار ARB (~۲۰.۸k):** دیوار فقط ادیتور بود (ردِ سخت fs>1Msps) — پورت و فریم‌ور گارد نرخ ندارند و تایمر در هر نرخی دقیق قدم می‌زند. رد برداشته شد؛ verdict هشدار صادق [!]ِ settle را با عدد خودش حمل می‌کند (fs=1.0084M برنامهٔ ۴۸نقطه‌ای ۲۱k تو حالا به پین می‌رسد). عدد 1Msps spec تا settling پلهٔ full-scale است (AN4566: ~1.7µs) نه سقف pacing — قانون ابزار: بپذیر و نام‌گذاری کن، نه بپذیر و پنهان کن. کنسول: **2860/0**.

| # | Action | Expected |
|---|--------|----------|
| 0 | Pull → Clean → Rebuild → کنسول | بیلد پاک؛ `Failed: 0` — **2860/0** |
| 1 | **رولینگ واکنش:** ران رولینگ؛ دامنه/فرکانس ورودی را ناگهانی عوض کن یا سیگنال را قطع/وصل کن | تغییر در یک تیک (هم‌سرعت حالت تریگر) دیده می‌شود؛ بدون شیفت بین کانال‌ها؛ فریز-بر-ناوبری ممنوع ماند |
| 2 | **رولینگ پایداری:** دو کانال هم‌زمان چند دقیقه | دو trace هم‌تراز می‌مانند (کانون مشترک = آینه)؛ بدون drift/vanish |
| 3 | **history/فریز:** در رولینگ زنده به عقب اسکرول کن؛ بعد Freez | ناحیهٔ عقب‌رفته رسم می‌شود (take = want+offset)؛ قفل نمایش ثابت می‌ماند |
| 4 | **اتو-ست:** CH2_dc را روی مینیمم/جای واقعی بگذار + یک کانال را آف‌اسکرین کن → AutoSet | کانال مرئی دست نمی‌خورد (نه V/div نه پوزیشن)؛ آف‌اسکرین با پوزیشن برمی‌گردد؛ سلکتور V/div و پوزیشن پنل همان لحظه آپدیت؛ hint «brought back into view (visible traces untouched)» |
| 5 | **اتو-ست همه مرئی:** وقتی همهٔ ردیف‌ها روی صفحه‌اند → AutoSet | hint: «every trace is already on screen — nothing touched» — هیچ کنترلی تکان نمی‌خورد |
| 6 | **ARB دیوار:** جدول ۴۸نقطه‌ای، f*=21008.4 → Compute → Send to board | رد نمی‌شود؛ verdict RUNNING با [!] fs 1.0084 MHz above the DAC's 1 Msps settle spec؛ پین همان f دقیق برنامه را می‌دهد |
| 7 | **حالت تریگر:** مثل قبل Single/Run در حالت triggered | رفتار بیت‌به‌بیت همان قبل — مسیر تریگر دست‌نخورده |
| 8 | **ردیف‌های باز:** R282w (۱–۶) + R282v (۱–۲) + R282u (۱–۳) + بقیه | همان انتظارات |

**R282z (راند ترمیم مهر اول — ریشهٔ 2859/1):** ردیف شکست‌خورده (قانون ساعت-فرکانس R241: «گپ ۴۰۰۰نمونه‌ای هرگز نباید قرائت 50.00 را خم کند») **12.5Hz** می‌خواند. ریشه: قانون نامتقارن R282x مسلح‌شدن صریح آورده بود (`_upArmed`)، ولی در فاز پایینِ اولِ هر ران `refMin==refMax` است و گارد یال بسته است → مسلح هرگز نمی‌شود → **اولین up-crossing هر ران ساختاراً می‌افتاد**. قانون‌های قبل از R282x (اشمیت R276 و میانهٔ R282w) مسلح ضمنی داشتند و مهر اول را می‌زدند — بازنویسی این معنا را گم کرده بود. شبیه‌سازی‌های R282x همه جریان‌های بلند بودند و رینگ ۶۴تایی مهر اول را بیرون می‌اندازد → نامرئی؛ گلدن سه‌مهرهٔ R241 قربانی شد (اسپن درون‌پنجره‌ای هرگز وجود نیافت، گپ ۴۰۰۰ تصمیم گرفت). **قانون R282z: آشکارساز UP در حالت سکون مسلح است** (فیلد + Reset + rebuild — همان معنای ضمنی قبل). دوقلوی پایتونی با بازتولید بیت‌دقیق نویزی: **fd از 12.5 به 50.0000 دقیق**؛ **تمام ۸ گلدن دیگر بیت‌به‌بیت یکسان** (نویزی 50.03 هر دو — ردیف نویزی سبز می‌ماند)؛ chunk-independence برقرار. کنسول: **2860/0**.

| # | Action | Expected |
|---|--------|----------|
| 0 | Pull → Clean → Rebuild → کنسول | بیلد پاک؛ `Failed: 0` — **2860/0** (ردیف R241 سبز می‌شود، هیچ ردیف سبز دیگری عوض نمی‌شود) |
| 1 | **دیتای رولینگ (پرسش تو):** ران رولینگ چند دقیقه‌ای؛ مخصوصاً بعد از تغییر ورودی، به عقب اسکرول کن | **هیچ دیتایی دور ریخته نمی‌شود** (قانون R282g پابرجا): هر چانک به measurements · recorder · tap (FFT/STFT) · math · deep-ring یک‌میلیونی · mirror با رزولوشن کامل می‌رود؛ سری نمایش فقط جفت min/max نمایشی است (همان قانون R251e — فقط حالا هر تیک از دنبالهٔ full-res بازکشیده می‌شود، نه FIFO کهنه)؛ ناحیهٔ عقب‌رفته هم از deep ring رسم می‌شود |
| 2 | **فرکانس/دیوتی زنده:** در رولینگ و تریگر، فرکانس و دیوتی را کنار FFT چک کن | اولین لبهٔ هر ران حالا مهر می‌خورد — قرائت از همان اول ران پایدار و هم‌خوان با FFT |
| 3 | **ردیف‌های باز:** R282y (۱–۸) + R282w (۱–۶) + بقیه | همان انتظارات |

**R282y-a (ترمیم خط صاف روی صفر — بنچ رولینگ خودت):** علامت: در رولینگِ زنده فقط یک خط ممتد روی محور صفر، ولی اوورویو درست و استاپ+تغییر time/div هم درست. ریشه: شاخهٔ غیر-sinc در بلوک بازکشیدن، بافر اسکرچ `_redrawView` (تخصیص = همه صفر) را **بدون کپی‌کردن دنبالهٔ خام** درجا ترنسفورم می‌کرد — `view[i]=(0−position)/vdiv`=صفر. شاخهٔ sinc درست بود (از `_redrawRaw` می‌خواند)؛ مسیر فریز کدِ کپی خودش را داشت. فیکس: `Array.Copy(_redrawRaw, view, n)` قبل از ترنسفورم + پین کلاس در mirror_r282y (E1).

| # | Action | Expected |
|---|--------|----------|
| 0 | Pull → Clean → Rebuild → ران رولینگ با سیگنال واقعی | **trace زنده روی چارت اصلی از همان اول** — نه خط صفر؛ اوورویو و چارت اصلی هم‌شکل |
| 1 | رولینگ زنده: ورودی را عوض کن / قطع-وصل کن | تغییر در یک تیک روی چارت اصلی؛ بدون شیفت کانال‌ها |
| 2 | اسکرول به عقب در رولینگ زنده → برگرد به لبهٔ زنده | ناحیهٔ عقب رسم می‌شود؛ بازگشت به لبهٔ زنده خودکار |
| 3 | ردیف‌های باز R282y (۱–۸) + بقیه | همان انتظارات |

**R282aa (راند سه‌ریشه‌ای — شیفت X رولینگ + دیوار دوم DAC + اتو-ست v3):** (۱) **شیفت X («چرا با هم در رقابتن»):** ریشه، گرید هر خط = شمارندهٔ دریافتِ خودش بود — عدم توازن درین یا هر drop آن کانال را کل گریدش را نسبت به خواهرخوانده‌اش شیفت می‌داد و شیفت **انباشته** می‌شد. **قانون ساعت سیم:** هر چانک در موقعیت واقعی خودش به آینه تغذیه می‌شود (شمارنده‌های عمومی سورس: emitted+overflowed+gapped — همان ساعت قانون R260 تریگر، حالا در رولینگ). آینه، سری زنده، اوورویو، cursor و محور همه روی یک ساعت دستگاه می‌نشینند — دو کانالِ لاک‌استپ دیگر هرگز از هم جدا نمی‌شوند (شبیه‌سازی: drop هزارنمونه‌ای روی یک کانال — گرید قدیمی ۱۰ms واگرا، ساعت سیم 0.000000ms قفل). (۲) **دیوار دوم DAC:** دیوار ۱Msps دومی که در **پورت HAL** نشسته بود (ردِ بی‌صدای fs>1M + کانال برنامهٔ قبلی را می‌نواخت = «فرکانس پرت + ضعیف + آفست» تو). دیوار برداشته شد؛ داگ START علامت صادق [!] settle را می‌آورد؛ verdict رد هم حالا می‌گوید کانال برنامهٔ قبلی را نگه می‌دارد. تست stub تکامل یافت (۲MHz پذیرفته) و باتری فریم‌ور واقعاً اجرا شد: host **160/160** · stub **114/114** · parity 27/27. **فریم‌ور عوض شده — برد باید ری‌فلش شود.** (۳) **اتو-ست v3 (قانون سودمندی):** ردیف مفید (مرئی + اسپن ≥۰٫۵div، یا DC صادق روی جای واقعی) هرگز دست نمی‌خورد؛ ردیف مرئی اما مویی (<۰٫۵div) به خوانایی **ری‌اسکیل** می‌شود؛ ناپیدا نجات (پوزیشن تأییدشده، بعد اسکیل). کنسول: **2860/0**.

| # | Action | Expected |
|---|--------|----------|
| 0 | Pull → Clean → Rebuild → کنسول (+ **ری‌فلش فریم‌ور برد**) | بیلد پاک؛ `Failed: 0` — **2860/0**؛ DBG برد خط START با [!] در نرخ‌های بالای 1M |
| 1 | **رقابت X:** دو کانال هم‌سیگنال در رولینگ زنده چند دقیقه | دو trace **روی هم قفل** می‌مانند — هیچ فاصله‌گیری/شیفت متغیری بین آن‌ها نیست (حتی با drop یا تغییر ورودی) |
| 2 | **حساسیت ورودی:** در رولینگ زنده دامنه/فرکانس ورودی را عوض کن | تغییر در همان تیک روی چارت اصلی + اوورویو هم‌زمان (اگر باز هم کند بود: نرخ نمونه و s/div را عدد بده) |
| 3 | **DAC بالای ۲۰k:** جدول ۴۸نقطه‌ای f*=21008.4 → Send to board | RUNNING با fs=1.0084M + علامت [!] settle در verdict؛ پین همان 21,008.4Hz دقیق |
| 4 | **DAC رد صادق:** یک f* غیرممکن با همان جدول | verdict صادقاً REFUSED + «the channel keeps its PREVIOUS program» — دیگر سیگنال پرت بی‌توضیح نیست |
| 5 | **اتو-ست v3:** سیگنال کم‌دامنه (مویی) + DC روی جای واقعی + یک کانال آف‌اسکرین → AutoSet | مویی → ری‌اسکیل به ~۴-۶div؛ DC دست نمی‌خورد؛ آف‌اسکرین نجات؛ سلکتور V/div همان لحظه آپدیت؛ hint دو شمارنده را نام می‌برد |
| 6 | ردیف‌های باز: R282y-a (۰–۳) + R282z (۰–۲) + بقیه | همان انتظارات |

**R282ab (راند پیاده‌روی آینه — تنها فوکوس: عقب‌افتادگی متناوب CH1/CH2 روی X در رولینگ زنده):** ریشهٔ کامل پیدا شد: سری زنده از **دمِ deep ring** کشیده می‌شد — حلقه‌ای که حفرهٔ زمانی را نمی‌فهمد (چانک‌ها را فیزیکی پشت‌سرهم می‌چیند) — ولی لبهٔ راستش از ساعت سیمِ آینه می‌آمد. نتیجه: هر گپ سیم یا دراپ پمپ، ناحیهٔ قدیمی‌ترِ همان کانال را به‌اندازهٔ حفره **به‌جلو تاب می‌داد** (قراری که باید جای قدیمی‌تر می‌نشست، وسط دیتای بعد از حفره می‌افتاد) — کانالی که آخرین دراپ را خورده «جلو» می‌زد، خواهرخوانده «عقب» می‌ماند، و با الگوی دراپ‌ها **جابه‌جا می‌شد** — دقیقاً «گاهی یک، گاهی دو» تو. آینه اما حلقهٔ حقیقت است: روی حفره ری‌استارت می‌شود (قانون R280) و هر نمونه را روی x واقعی خودش نگه می‌دارد. **قانون جدید: سری زنده مستقیم از خود آینه کشیده می‌شود** (`CopyMirrorWindow`: پنجره + آفست تاریخچه را از حلقهٔ حقیقت پیاده می‌کند، لبهٔ راست واقعی و نرخ صادق گرید را برمی‌گرداند؛ مقادیر از قبل ترنسفورم‌شده‌اند → کل کلاس ترنسفورم/اسکرچ محلی هم مرد). شبیه‌سازی: گپ ۱۰۰۰نمونه‌ای روی یک کانال — قانون قدیمی قدیمی‌ترین نمونهٔ پنجره را **۱۰۰۱ نمونه (10.01ms) دور از زمان واقعی‌اش** می‌کشید؛ پیاده‌روی آینه خطا **0.000000** و ناحیهٔ پیش از حفره صادقانه غایب (نه تحریف‌شده). کنسول: **2860/0** (فقط نمایش؛ Core/فریم‌ور دست‌نخورده).

| # | Action | Expected |
|---|--------|----------|
| 0 | Pull → Clean → Rebuild → کنسول | بیلد پاک؛ `Failed: 0` — **2860/0** |
| 1 | **تست اصلی:** دو کانال هم‌سیگنال، رولینگ زنده طولانی (چند دقیقه، حتی با فشار UDP/تغییر ورودی) | دو trace روی هم می‌مانند — دیگر نه عقب‌افتادگی ثابت نه متناوب؛ بعد از هر گپ، حفره صادقانه دیده می‌شود (یک شکاف کوتاه) و پنجره در چند تیک دوباره پر می‌شود |
| 2 | اوورویو و چارت اصلی را کنار هم چک کن | هم‌شکل و هم‌راستا (هر دو از همان آینه) |
| 3 | اسکرول به عقب + Freez در رولینگ | ناحیهٔ عقب‌رفته با xهای واقعی رسم می‌شود؛ فریز پایدار |
| 4 | ردیف‌های باز: R282aa (۱–۶) + R282y-a (۰–۳) + بقیه | همان انتظارات |


**R282ac (راند حفرهٔ صادقانه — ۲۰٪ باقی‌مانده: «چشمک/قطع‌ووصل» + جریان شیلد زمانی + کد مردهٔ اسکوپ):** بازخورد بنچت روی R282ab: ~۸۰٪ بهتر، تناوب عقب‌افتادگی رفت — ولی «مثل این مونه که سیگنال قطع و وصل بشه … چشمک میزنه، بعضی اوقات بیشتر چنل یک» (۱۰kHz در برابر ۱kHz). **دو ریشه پیدا و بسته شد.** ریشهٔ ۱ — **خورده‌شدن حفره (sewn feed):** استیجینگِ زیر پمپ بین گپ‌های tap و UI نشسته بود و آن‌ها را می‌بلعید — شمارنده‌هایش «نمونه» می‌شمردند نه «موقعیت سیم»؛ یک دیتاگرام گم‌شده، چانکِ بعد از گپ را **پشت سر دُم قبل از گپ می‌چسباند** و ساعت سیمِ اسکوپ (جمع شمارنده‌ها) همان گریدِ دوخته را بازمی‌ساخت → آینه حفره را می‌دوخت و روی موج ۱۰kHz یک **پرش فاز** می‌افتاد (روی ۱kHz فقط یک پیچ کوچک — دقیقاً «چنل یک بیشتر چشمک میزنه»)، و کل گرید بعد از گپ به‌اندازهٔ حفره زودتر از حقیقت می‌نشست. ریشهٔ ۲ — **ویپ R280:** قانون «حفره = ری‌استارت آینه» کل تاریخچهٔ **دریافت‌شده** را می‌ریخت (تا یک آینهٔ کامل = ۱.۳۱s در 100kS/s) → کانال خاموش می‌شد و از راست پر می‌شد — همان چشمک. **قوانین جدید:** (۱) **لِجر سگمنت** — tap و استیجینگ هر چانک را با ایندکس واقعی سیمش حمل می‌کنند (`EmitWireIndex`؛ پول سگمنتی هرگز از روی حفره رد نمی‌شود؛ قراردادهای `Generate/GenerateInto` دوخته دست‌نخورده ماندند — کنسول ۲۸۶۰ دست‌نخورده)؛ (۲) **جدول epoch** — حفره، epoch جدیدی در x واقعی خودش باز می‌کند و تاریخچهٔ قبل از حفره می‌مانَد (سقف ۶۴ epoch، اخراج از قدیمی‌ترین)؛ (۳) **`RenderStreamWindow`** — رندر در یک فراخوان، داخل خود چارت: هر epoch که پنجره را قطع کند در **یک گرید باکت min/max** تا می‌شود؛ حفره = **جفت NaN غایب** (شکست صادقانهٔ خط)؛ sinc فقط per-epoch (روی حفره نمی‌زند)؛ stride از خود پنجره می‌آید (تعداد نقاط با داده تکان نمی‌خورد — قانون zero-alloc با حفره در دید هم برقرار). ثابت: مسیر تریگر دست‌نخورده (کالکتور تریگر از `Generate` دوخته می‌کشد — به‌ساختگی). **اثبات (mirror_r282ac 15/15):** گپ ۱۰۰۰نمونه‌ای — قانون قدیمی کل 131072 نمونهٔ تاریخچه را می‌انداخت؛ قانون جدید: اولین جفت روی x=0.000000، حفره = ۶۶۶+ جفت NaN درست روی گپ، جدیدترین روی x واقعی (خطای 0.000000 در برابر دروغِ ۱۰۰۱-نمونه‌ایِ دوخته)؛ رگرسیون بدون‌حفره: **bit-identical** با قانون قبلی (stride/باخت/مقادیر). **کد مردهٔ اسکوپ (خواستهٔ صریح):** ممیزی ۴۰۱ متد + ۳۰۹ فیلد در چهار فایل اسکوپ — **صفر مرد** (چهار کاندیدای اسکنر همه زنده از آب درآمدند: `==`-های اسکنر)؛ بزرگ‌ترین مردهٔ این راند کلاس خودِ walk/scratch بود که با این راند حذف شد (`_redrawRaw` ~۱۳۱k×N نمونه اسکرچ + `_sincScratch` + `CopyMirrorWindow` + `SetStreamWindow`). **پاسخ‌ها:** (داده دور ریخته می‌شود؟) رولینگ: سیم→tap(256k)→پمپ(1ms)→استیجینگ(**رشد می‌کند، هرگز نمی‌ریزد** — R282g)→درین؛ ریزش فقط اگر پمپ‌ترِد ۲.۵۶s+ بلاک شود (شمرده، `drop=`) یا بافر سوکت 4MB پر شود؛ آینه فقط 131072 نمونهٔ آخر را برای نمایش نگه می‌دارد (مترها/رکوردر روی همهٔ نمونه‌ها اجرا شده‌اند). تریگر: هر نمونهٔ استریم اسکن می‌شود؛ فقط پنجره‌های pre/post نگه داشته می‌شوند (طبیعت تریگر — نه «دور ریختن دیده‌نشده»). (FFT→شیفت؟) محاسبهٔ FFT روی ترِد جدا است (R71) ولی تخصیص‌های MB-ای و رندر مارشال‌شده‌اش UI/GC را بار می‌کنند → تیکِ Background-پriorityِ درین دیر می‌شود → `lag=` در census رشد می‌کند (تأخیر نمایش، نه ریزش — دیوار R251m). کنسول: **2860/0** (Core فقط additive).

| # | Action | Expected |
|---|--------|----------|
| 0 | Pull → Clean → Rebuild → کنسول | بیلد پاک؛ `Failed: 0` — **2860/0** |
| 1 | **چشمک (تست اصلی):** دو کانال هم‌سیگنال (۱۰k + ۱k)، رولینگ زنده طولانی | نمایش **پیوسته**؛ دیگر نه پرش فاز و نه خاموشی: اگر گپ سیم بیفتد همان لحظه یک **شکست کوتاه صادقانه در خط** دیده می‌شود (جفت NaN) و تاریخچهٔ قبل از گپ سر جایش می‌ماند؛ اگر گپ نیفتد، نمایش مثل قبل یکدست |
| 2 | **گپ واقعی سیم:** وسط ران، اتصال/قطع پروب یک کانال یا فشار به شبکه | حفرهٔ واقعی = شکست خط در همان بازه + دو کانال **قفل روی هم** (هر دو epoch را در همان x واقعی باز می‌کنند — شبیه‌سازی D3)؛ census همان ثانیه: ‎`wire=+1g`‎ و ‎`drop=0`‎ |
| 3 | **اسکرول تاریخچه از روی حفره:** به عقب برو وقتی یک گپ در پنجره است | ناحیهٔ قبل از حفره با xهای واقعی خودش سر جایش است — دیگر با هر گپ پاک نمی‌شود (ویپِ تا ۱.۳۱s تاریخچه مُرد) |
| 4 | **Sinc ×۲/×۴ با حفره در پنجره:** SincCombo را روشن کن | بازسازی per-epoch: روی حفره زنگ نمی‌زند؛ شکست خط صادقانه همان‌جا دیده می‌شود |
| 5 | **Auto-set (پاسخ دکمه):** هر دو سیگنال خوانا هستند → دکمه را بزن | پیام «every trace is already on screen and readable — nothing touched» — دکمه زنده است؛ قانون خودت (R282y/R282aa) اجازهٔ دست‌زدن به trace مفید را نمی‌دهد. برای دیدنش در عمل: V/div را تا زیر نیم‌دیویژن بالا ببر یا پوزیشن را تا بیرون‌زدن ببر → Auto-set می‌گیرد و برمی‌گرداند (پیام شمارندهٔ rescued/rescaled) |
| 6 | ردیف‌های باز: R282ab (۱–۳) + R282aa (۱–۶) + R282y-a (۰–۳) + بقیه | همان انتظارات |


**R282ae (راند جداپذیری صادقانه — شیفت X رولینگ که با s/div خوب می‌شد + دیر واکنش نشان دادن به ورودی):** علائم تو دو ریشهٔ ساختاری داشت و هر دو بسته شد. ریشهٔ ۱ — **دروغ بَج:** رولینگی که با پن/جامپ به تاریخچه اسکرول کرده بود (offset>0) بَج «● LIVE» می‌گرفت — حالت جداپذیده نامرئی بود؛ کل نما offset ثانیه عقب می‌ماند (همان «شیفت X» + «تغییر ورودی دیر دیده می‌شود») و اگر offset از فضای آینه (۱.۳۱s در 100kS/s) رد می‌شد، رندرِ miss فریم آخر را فریز می‌کرد در حالی که محور جلو می‌رفت — نمای زباله؛ تنها درمان s/div بود چون تنها هندلری است که offset را صفر می‌کند (دقیقاً اثر «تایم دیویژن رو عوض کنم خوب میشه»). ریشهٔ ۲ — **انبارهٔ خاموش:** هر رویداد تغییر نما که X را نزده بود (پن عمودی Y!) آفست را از لبهٔ «آخرین push تیک» بازمی‌ساخت و پیشرفت دادهٔ یک تیک (۱۶ms در بنچت) را هر بار به آفست می‌افزود — شیفت خزنده بدون ژست. **قوانین:** (۱) بَج حالت سوم دارد: «⟲ HISTORY −X.XXXs — resume live» (کلیک روی بَج = بازگشت آنی)؛ (۲) آفست به فضای نگه‌داشتهٔ آینه کپ می‌شود — خودترمیم هر تیک، فریمِ فریزِ جداپذیده از دسترس خارج؛ (۳) نمایی که هم‌جای pushِ خود تیک است هرگز دوباره آفست نمی‌گیرد (XViewMatchesPush — پن Y بی‌اثر)؛ (۴) sinc و کپی حفره‌جزئی روی بافر بازیافتی با capacity (قانون zero-alloc — قبلاً در پنجره‌های پهن LOH-مگابایتی در هر تیک). **پاسخ سوالات (با اعداد):** تریگر هر نمونه را می‌بیند (Examined می‌شمارد) ولی هر کپچر فقط پنجرهٔ [T−pre, T+post) را نگه می‌دارد — پنجره = 10×s/div×fs نمونه (نصف pre/نصف post؛ در 100kS/s و 2ms/div: ۲۰۰۰ نمونه = ۲۰ms)؛ بیرونِ پنجره‌ها اسکن و رها می‌شود — «از دست دادن» تریگر یعنی همین: بین رویدادها نمایش داده نمی‌شود، نه نادیده. رولینگ آینهٔ 131072 نمونه/کانال (۱.۳۱s) برای نمایش نگه می‌دارد و مترها/رکوردر روی همهٔ نمونه‌ها اجرا می‌شوند. فلسفه: تریگر = دوربین (شاتر هم‌زمان با رویداد — پایدار، فاز-قفل، تمیز)؛ رولینگ = ویدئو/نوار ثبتی (جریان پیوسته — قطعی‌ها، سکوت‌ها، روندها؛ سیگنال بدون لبهٔ تریگر فقط اینجا دیده می‌شود). مسیر تریگر دست‌نخورده.

| # | Action | Expected |
|---|--------|----------|
| 0 | Pull → Clean → Rebuild → کنسول | بیلد پاک؛ `Failed: 0` — **2860/0** |
| 1 | **تست اصلی — شیفت X:** رولینگ طولانی دو-کاناله؛ وسط کار چند بار پن عمودی (دکمه‌های Y) و یک زوم چرخ-ماوس بزن | هیچ شیفت خزنده‌ای جمع نمی‌شود؛ بعد از زوم بَج ● LIVE می‌ماند (پن Y دیگر آفست اضافه نمی‌کند) |
| 2 | **جداپذیری:** روی نوار Overview کلیک/درگ کن (اسکرول تاریخچه) | بَج «⟲ HISTORY −X.XXXs — resume live» با عدد آفست؛ کلیک روی بَج = بازگشت آنی به ● LIVE |
| 3 | **سقف:** دکمهٔ JumpStart | اسکرول حداکثر تا ابتدای فضای آینه (~۱.۳۱s) — نه فریزِ فریم؛ هر چیز قدیمی‌تر صادقانه غایب است |
| 4 | **واکنش ورودی:** وقتی LIVE استی، فرکانس/آمپلیتود مولد را عوض کن | تغییر در لبهٔ راستِ نما در همان لحظه ظاهر می‌شود؛ اگر دیر آمد → حالت HISTORY روشن است یا خط census لازم است |
| 5 | هر تأخیر/چشمک باقی‌مانده در LIVE | همان لحظه یک خط census (wire=, lag=, pull=, drop=) — عدد، نه نظریه |
| 6 | ردیف‌های باز: R282ac (۱–۵) + R282ab (۱–۳) + R282aa (۱–۶) + بقیه | همان انتظارات |


**R282af (راند لِجر شفابخش + درینِ elapsed-aware — لاک ۶۰ ثانیه‌ای تو کل راند را تعریف کرد):** اعداد تو دو ریشهٔ ساختاری را نام گذاشت. **۱) شیفت X = `lock=` ایستاده:** `xdrift=16..32ms` دقیقاً آینهٔ `lock=4–8kS` بود (۴۰۰۰ نمونه = ۱۶ms در 250kS/s) — و ۲۰+ ثانیه ماند. قانون R282w فقط وقتی کانالِ جلو را نگه می‌داشت که خواهر/برادر «گرسنه» باشد — با استیجینگ ۶.۷ میلیونی هیچ‌کس هیچ‌وقت گرسنه نبود → کلمپ هرگز شلیک نمی‌کرد → کجی برای همیشه می‌ماند. **۲) `lag=0.4→26.8s`:** بودجه و باکسِ درین از اینتروال اسمی ۱۶ms مشتق می‌شدند؛ تیک‌های Background-priority زیر بار رندر با گپ ۱۰۰–۶۵۰ms می‌افتادند (g95/g99) و هر تیکِ گرسنه حداکثر یک اینتروال اسمی را پس می‌داد → کسری بدون مسیر بازگشت. **قوانین:** (۱) **لِجر شفابخش** — تلرانس صفرِ **محافظت‌شده**: کانال جلو با هر کجی ایستاده‌ای انصراف می‌دهد تا وقتی خواهر/برادرِ عقب یک اسلایس در استیجینگ دارد (`LockstepSiblingCanCatchUp`؛ حلقه یا استیجینگِ خالی → کانال جلو آزاد — استال R282b و فریز R282w هر دو محفوظ)؛ و پولِ آخرِ کانالِ عقب به اندازهٔ باقی‌ماندهٔ کجی است (`wantLen`) → کجی روی ۰ می‌نشیند و می‌مانَد. (۲) **قانون elapsed** — بودجه و باکس از فاصلهٔ واقعی بین تیک‌ها (کلمپ [۱،۳] اینتروال): تیکِ گرسنه بدهیِ خودش را پس می‌دهد؛ قانون ضد-نوسان R251g زنده (سوراخ ۶۵۰ms در ~۱۴ تیک پس داده می‌شود، نه یک تیک غول). (۳) **census:** `dms=` (هزینهٔ میانگین/بیشینهٔ فاز درین — تفکیک هزینهٔ درین از رندر: tmax=8-26ms در برابر dmax=16-300ms حدس بود) و `etk=` (بیشینهٔ elapsed قانون). تریگر دست‌نخورده. محاسبهٔ لِجر (mirror_r282af 11/11): همان حالت بنچ (کجی ۸۰۰۰ + استیجینگ عمیق) — قانون قدیمی ۱۰۰ چرخش بعد هم ۸۰۰۰؛ قانون جدید: چرخش ۱ → ۰ و می‌مانَد؛ استال/فریز هر دو محفوظ؛ مرگِ وسط چرخه در یک پاس شفا. elapsed: گپ ۱۰۰ms → بدهی ۲۵k/کانال؛ قدیم ۱۲k پس می‌داد (۴۸٪)؛ جدید ۳۶k (۱۴۴٪).

| # | Action | Expected |
|---|--------|----------|
| 0 | Pull → Clean → Rebuild → کنسول | بیلد پاک؛ `Failed: 0` — **2860/0** |
| 1 | **تست اصلی — همان بنچ ۶۰s:** دو کانال 250k (مثلاً 10k+1k)، رولینگ طولانی | census: `lock=` → 0 (گذرای ≤۱ اسلایس) و می‌مانَد؛ `xdrift=0ms`؛ `lag=` کرانه‌دار (نه 26.8s) — اگر رندر بگذارد باید ~ثابت بماند |
| 2 | **شیفت بین‌کانالی:** در 2ms/div طولانی نگاه کن | دو ترِیس روی هم قفل — دیگر ۸–۱۶ دیویژن جدا نمی‌شوند (قبلاً xdrift=16-32ms) |
| 3 | **واکنش ورودی:** وسط ران فرکانس/آمپلیتود مولد را عوض کن | تغییر در لبهٔ راست ظاهر می‌شود با تأخیر ≤ `lag=`؛ `lag=` باید حالا زیر ~۱s بماند (قبلاً تا 26s می‌رفت) |
| 4 | **s/div وسط ران:** چند بار عوض کن | پیوستگی حفظ (lock/lag ریست نمی‌شوند)؛ رفتار همان |
| 5 | اگر `lag=` هنوز می‌روید | همان لحظه خط census با `dms=`/`etk=`/`g95` — حالا می‌دانی مقصر درین است یا رندر (dms بزرگ = درین؛ dms کوچک + g95 بزرگ = رندر/محیط) |
| 6 | حالت تریگر: Smoke تست | دست‌نخورده — همان رفتار عالی |
| 7 | ردیف‌های باز: R282ae (۱–۵) + R282ac (۱–۵) + بقیه | همان انتظارات |


**R282ag (راند snapshot-چرخشی + قانون گروه + census کامل‌دیاگ — `lock=4.0kS` شش‌ثانیه‌ایِ t=98-103 با نرخ pull برابر، حفرهٔ order-masking قانون R282af بود):** بنچ ۱۰۰ ثانیه‌ای تو R282af را تأیید کرد (pull= 240-340k ≥ ورود 250k؛ lag= 0.0-1.2s؛ تغییر مولد t=64 با lag=0.1-0.2s دیده شد = همان ~100ms حس‌شدهٔ تو) — ولی خودِ قانون شفابخش یک حفرهٔ ترتیبی داشت: قانون deficit کجی را **در نوبتِ خودِ هر کانال** مقابل minِ زنده می‌خواند. وقتی کانالِ عقب اول سرو می‌شود، pull کسری‌اش totals را هم‌تراز می‌کند، اسلایس کاملِ کانال جلو کجی را دوباره می‌سازد، و در نوبت خودِ کانال جلو گیتِ صفرِ کجی می‌خواند → گیت هرگز نمی‌بندد و کجی می‌مانَد (t=98-103: شش ثانیه lock=4.0kS با pull 263k/263k برابر). و توی پیاده‌سازی یک لایهٔ دوم همین بیماری بود که دوقلوی محاسباتی گرفت: **گاردِ** can-catch-up هم pulledِ زنده می‌خواند — کچ‌آپِ خودِ کانال عقب داخل همان چرخش، انصرافِ کانال جلو را ماسک می‌کرد؛ گارد حالا فقط «دیتا» می‌پرسد (خواهر/برادرِ lockstep با یک اسلایس استیج‌شده) و معنای «عقب‌بودن» کاملاً در کجیِ منجمد زندگی می‌کند. **قوانین:** (۱) **snapshot-چرخشی** — هر پاس، خط پایهٔ lockstep را قبل از هر pull منجمد می‌کند (`fairLockMin`/`rotLockMin`) و pull هر کانال lockstep به اندازهٔ allowance است: ‎want = slice − skew(نسبت به snapshot)‎ با کف ۰ — به ترتیبِ سرو کردن کانال‌ها بی‌اعتنا (order-immune) و شفا در یک چرخش؛ گارد can-catch-up پابرجا (استال R282b و فریز R282w محفوظ). (۲) **قانون گروه** — باکس هرگز بین خواهر/برادران lockstep که هر دو دیتا دارند نمی‌بُرد (اورانِ کران‌دار: یک اسلایس به ازای هر خواهر/برادر در هر تیک؛ مرگ باکس شمرده می‌شود) → کجی اصلاً متولد نمی‌شود. (۳) **census کامل‌دیاگ** (خواستهٔ دائمی تو): ‎lead=‎ (چه کسی جلوست و چقدر)، ‎tk=‎ (تعداد واقعی تیک‌ها در ثانیه — تایمر ۱۶ms می‌گوید ۶۲، ولی g50=25-35ms یعنی تیک‌ها coallesce می‌شوند)، ‎yld=‎ (انصراف‌های صادقانه)، ‎boxs=‎ (مرگ‌های باکس)، ‎xe=‎ (لبهٔ رسم‌شدهٔ هر کانال چند ms از لبهٔ زنده عقب است — صاحب پریدگی را با عدد نام می‌برد)، ‎ep=‎ (تعداد اپوک آینهٔ هر کانال)، ‎sinc=‎ و ‎fft=‎. محاسبات دوقلو (mirror_r282ag 11/11): G1 حفرهٔ masking عیناً بازتولید شد — همان کجی یک-اسلایسی، سروِ عقب-اول ۳۷۵ چرخش بعد هم ۴۰۰۰ ایستاد (شش ثانیهٔ لاک تو) ولی سروِ جلو-اول همان قانون را شفا می‌داد (حفره ترتیبی بود)؛ G2 قانون snapshot در هر دو ترتیب در یک چرخش صفر؛ G3 کجی زیر-اسلایس نرم می‌بندد؛ G4 استال/فریز محفوظ؛ H1 قانون گروه؛ H2 معافیت کران‌دار (خواهر/برادر بی‌دیتا باکس را نمی‌بندد باز)؛ I3 حدس فرکانسی تو با حساب تأیید شد: کجی ۱۶ms روی هر دو کانال برابر است — در 10kHz می‌شود ۱۶٪ دوره (پرشِ دیده‌شده)، در 1kHz فقط ۱.۶٪ (نامرئی). شیفت هرگز مال CH1 نبود؛ فقط **دیدنِ** آن مال CH1 بود.

| # | Action | Expected |
|---|--------|----------|
| 0 | Pull → Clean → Rebuild → کنسول | بیلد پاک؛ `Failed: 0` — **2860/0** (ردیف جدیدی اضافه نشد — census همان یک خط، فقط پهن‌تر) |
| 1 | **تست اصلی — همان بنچ ~۱۰۰s:** دو کانال 250k (CH1=10k، CH2=1k)، s/div وسط ران 1-100ms | `lock=` فقط گذرا (≤۱ چرخش) و شفا؛ `lag=` همچنان <1s؛ `buf=` پایدار؛ `yld=` گاهی >0 (انصراف صادقانه) و `boxs=` مرگ‌های باکس را می‌شمارد |
| 2 | **صاحب پریدگی:** هر وقت پرش زمانی/شیفت دیدی، همان ثانیه خط census را بفرست | `xe=` با عدد نام می‌برد: xe CH1 بزرگ‌تر = رسم CH1 عقب است (مقصر واقعی)؛ برابر = ساختاری (هر دو یکسان — بنچ قبلی همین بود: کجی برابر، دید نابرابر) |
| 3 | **رهبر لحظه‌ای:** ثانیه‌ای که `lock=` گذرا بالا رفت | `lead=` می‌گوید چه کانالی جلوست و چند نمونه (مثلاً lead=CH2 +4.0kS)؛ چرخش بعد صفر |
| 4 | **تیک واقعی:** یک ثانیه سالم را نگاه کن | `tk=` ≈ ۴۰-۶۲ (تعداد تیک واقعی؛ اگر خیلی زیر ۶۲ است، coallescing تیک — مقصر رندر/محیط، نه درین) |
| 5 | **اپوک و فاکتورها:** همان ران، `ep=` و `sinc=` و `fft=` | `ep=` هر دو کانال نزدیک هم؛ `sinc=` همان فاکتور resample؛ `fft=` فقط وقتی تیک FFT/متر زنده است 1 |
| 6 | حالت تریگر: Smoke تست | دست‌نخورده — همان رفتار عالی |
| 7 | ردیف‌های باز: R282af (۱–۵) + R282ae (۱–۵) + بقیه | همان انتظارات |

**R282ag → R282ah (راند پنجرهٔ زمان‌محور + حقیقتِ ولت پین + اعداد بنچ DAC — لاگ ۱۰۰ ثانیه‌ای تو R282ag را تأیید کرد: «تقریبا ۹۹٪ بهتر شد»؛ در ۷۱۳ ثانیهٔ census فقط ۵ ثانیه lock≠0 داشت که همه را lead= نام برد و ثانیهٔ بعد شفا شد، boxs=0، ep=1/1):** سه چیزِ باقی‌مانده، هر کدام با قانون خودش: **۱) رول زندهٔ بریده‌بریده** («سیگنال بریده بریده میشه ... زمانی که سینگلش کنم یا استاپش بکنم به هم پیوسته»): پنجره فقط روی تیک‌های داده جابه‌جا می‌شد (g50=18ms، g95 تا 594ms — نامنظم) و در 2ms/div هر تیک ۸۰-۳۰۰٪ صفحه را یک‌جا عوض می‌کرد → چشمِ کاربر عکس‌های ناپیوسته می‌دید؛ Single/Stop یک پنجرهٔ منسجم فریز می‌کرد → پیوسته. **قانون:** لبهٔ راست پنجره تابع خالص ساعتِ دیوار است بین pullها — ‎right = xNewest − max(0, L − sincePull)‎ که L همان فاصلهٔ اندازه‌گیری‌شدهٔ آخرین pull است (کلمپ [۱،۳]× اسمی) — و بازنویسیِ سری‌ها **هر فریم رندر** انجام می‌شود (`RenderRollingLiveView`، صدا زده‌شده هم از تیک هم از هوک فریم): پیوسته از میان pull (دادهٔ تازهٔ هر pull دقیقاً همان‌جا فرود می‌آید که پنجره هست)، هرگز جلوتر از داده (کلمپ تیکِ دیر)، و قیمتِ صادقانه: نمایش تا ۴۸ms که داده‌تر (داخل بودجهٔ ساختاری ~۱۰۰ms پذیرفته‌شدهٔ خودت). محاسبهٔ دوقلو (mirror_r282ah): قانون قدیمی با کادنس خودِ تیک‌های تو → ۲۱٪ فریم‌ها بی‌حرکت، فریم‌های متحرک به‌میانگین ۱۲۷٪ صفحه را یک‌جا می‌عوضند؛ قانون جدید → هر فریم به‌اندازهٔ زمانِ واقعیِ خود فریم پیش می‌رود (۸۳٪ پنجره در 60fps = فیزیک رولِ real-time)، پیوسته در pullها (حداکثر یک فریم)، بدون هیچ فریمِ منجمد به‌جز انتظارِ صادقانهٔ اسپایک‌ها. **۲) مقیاس Vref** («وی رف رو سه و سه بذارم ... پیک تو پیک دو ولته ... روی دو و یک دهم ... شد سه و یک دهم»): قانون انکود همیشه درست بود — ‎code = volts/Vref × 4096‎ — Vref **مخرجِ** نقشهٔ ولت→کد و **سقفِ** پین است، نه پیچِ دامنهٔ خروجی (Vref بزرگ‌تر = کد کوچک‌تر). عددی که غایب بود جملهٔ خودِ ولتاژ پین بود: حالا readout و Compute و → DAC همه می‌گویند ‎pin 0.650..2.650 V (2.00 Vpp · mid 1.650 V · 61% of the 3.3 V ceiling)‎ — همان عددی که Vpp اسکوپ باید بدهد (لاگ خودت: meas=1.99V با mean=1.645 = وسطِ Vref/2 ✓✓). **۳) تضعیف >۲۱kHz:** پینگ دقیق است (فرمور PSC/ARR را عیناً اجرا می‌کند) و ZOH در N=48 فقط ×0.9993 (−0.006dB) — دیوار آنجاست که ‎fs = N·f‎ از مشخصهٔ settle بافر ۱MHz رد می‌شود (در 21kHz: ‏1.0084MHz)؛ حکم نهایی با benچ جاروب فرکانس خودت (ردیف ۵).

| # | Action | Expected |
|---|--------|----------|
| 0 | Pull → Clean → Rebuild → کنسول | بیلد پاک؛ `Failed: 0` — **2860/0** (ردیف کنسول جدیدی اضافه نشد) |
| 1 | **تست اصلی — همان بنچ رولینگ:** دو کانال 250k، s/div مختلف (2ms، 5ms، 100ms) چند ثانیه در هر کدام | رول زنده **پیوسته و روان** (نه عکس‌های جهنده)؛ در s/div کوچک اسکرول تند است (فیزیک real-time) ولی یکنواخت؛ Single/Stop همان قبل |
| 2 | **census بعد از راند:** یک ثانیه سالم را نگاه کن | `xq=` حالا باریکهٔ [0..~48ms] است (قبلاً تا 144ms می‌پرید)؛ `upd=` ≈ fps (به‌روزرسانی هر فریم)؛ اگر dms رشد کرد، عددش در خط است |
| 3 | **حقیقت ولت پین:** ویوفرم ایدیتور → جدولت را Compute کن | خط hint می‌گوید `pin A..B V (C Vpp · mid D V · P% of the Vref V ceiling)` — C باید با Vpp اسکوپ یکی باشد (اسکوپ داور است) |
| 4 | **آزمایش Vref خودت، دوباره:** Vref=3.3 با جدول 2Vpp → Vpp اسکوپ؛ بعد Vref=2.1 | 3.3 → پین همان 2.00Vpp می‌نوازد (readout می‌گوید همین را)؛ 2.1 → پین 3.14Vpp و readout همان را **از قبل** می‌گوید — دیگر حدس نیست |
| 5 | **جاروب >۲۱kHz:** DAC را 15/18/20/21/22/25/30kHz بفرست؛ هر بار Vpp اسکوپ + خط verdict ایدیتور (N، fs، ZOH) را یاددارت کن | منحنی Vpp-vs-f خودش مقصر را نام می‌برد: زانو در fs≈1MHz = بافر/ستtle سخت‌افزار؛ قطع نرم RC = بار/فیلتر پین؛ پرش در Nyquistِ اسکوپ = سمت خواندن. ZOH که نیست (×0.9993) |
| 6 | حالت تریگر: Smoke تست | دست‌نخورده — همان رفتار عالی |
| 7 | ردیف‌های باز: R282ag (۱–۵) + R282af (۱–۵) + بقیه | همان انتظارات |


**R282ah → R282ai (راند بازنویسیِ متعلق به pull — لاگ بنچ R282ah خودت، قانونِ پنجره را تأیید و «تحویلِ» آن را محکوم کرد):** قانون پنجرهٔ زمان‌محور کار کرد — اما بازنویسیِ کامل سری‌ها (Clear+Append هر دو کانال + ست‌کردن بی‌قیدوشرط محور) روی **هر** pass ترکیب‌بندی اجرا می‌شد و هر pass چارت را کثیف می‌کرد و هر رندرِ کثیف pass بعدی را می‌ساخت: **توفانِ رندرِ خودپایدار**. عددهای لاگ خودت (نرمال‌شده بر زمان دیوار، بنچ قدیمی → بنچ جدید): رندر 14.1→37.0/s (در یک پنجرهٔ شمارندهٔ گرسنه تا **831**)، appendها 27.6→90.8/s (تا 1664)، بارِ رسم ~۱۳٪→**~۴۹٪** از رشتهٔ UI — و تیکِ داده (تنها puller، اولویت Background) از 13.7/s به **0.6/s** فروریخت؛ کلمپ [۱،۳]× قانونِ elapsed آن‌وقت درین را روی ‎~2×48ms‎ سیگنال بر ثانیه قفل کرد در برابر ورودی 500kS/s: **۷۴.۹ تا ۹۵.۴٪ دادهٔ هر ران undrained ماند**، lag= تا **۱۵۲.۳ ثانیه** رشد کرد، و ۵۳ هشدار فریز UI جمعاً **۱۹۹.۳ ثانیه**. مدلِ محض در dوقلو همین عدد را می‌دهد: ‎0.6 تیک/s × 48ms × 500kS/s = 14.4kS/s‎ در برابر pull اندازه‌گیری‌شدهٔ خودت **14.3kS/s** ✓✓. **قانون (سه تکه):** **۱) تیک مالکِ بازنویسی است** — سری‌ها فقط وقتی بازنویسی می‌شوند که محتوایشان می‌تواند عوض شود (pull تازه یا تغییر حالت) و روی **the span** رندر می‌شوند: پنجره + تمامِ لغزشِ در دسترس ‎(W + 3×نامینال + ۱ نمونه — عرضِ ثابت per عرض/نرخ، پس scratch چارت فقط یک‌بار allocate می‌شود)‎ که تا لبهٔ pull منهای آفست تاریخچه پایان می‌یابد؛ هر فریمِ بین pullها داخلش جا می‌گیرد (اثباتِ شبکه‌ای در mirror_r282ai). **۲) فریم فقط پین می‌کند** — مسیرِ فریم صفر کارِ سری دارد؛ فقط ‎SetXRange‎ داخل span؛ همان حرکتِ پنجره، همان قانون R282ah، بدون هزینهٔ رندرِ کامل. **۳) پین‌گارد** — پینی که محور را کمتر از ‎¼ نمونه‎ حرکت ندهد اصلاً نمی‌زند (سوختِ توفان قطع می‌شود)، کادنس پین روی سقف نمایشگر (‎64fps‎) بسته می‌شود، و escape پرش، **دلتای خودِ همان pass** را می‌خواند (ناپیوستگی — نه لغزشِ انباشته)؛ pull و refresh حالت بی‌درنگ می‌پینند. census حالا جداسازی هزینه را چاپ می‌کند: ‎pin=‎ (پین‌های فریم، سالم ≈ fps) و ‎rwr=‎ (بازنویسی‌ها، سالم ≈ تیک×کانال). **ردیف‌های ۳-۴ کارت R282ah با همین لاگ تأیید شدند:** ران ۱ CH1 خودت ‎meas=3.15V/1.671/2.004‎ = پیش‌بینیِ دقیقِ K2 (کدهای 98..3998 → پین 0.079..3.222V = **3.14Vpp**) ✓ و ران‌های آخر ‎meas=2.00V/0.000/0.707/1000Hz‎ — هدفِ طراحی‌ات 2.00Vpp با mean صفر، همین‌که readoutِ حقیقتِ پین گفت ✓✓.

| # | Action | Expected |
|---|--------|----------|
| 0 | Pull → Clean → Rebuild → کنسول | بیلد پاک؛ `Failed: 0` — **2860/0** (ردیف کنسول جدیدی نیست؛ census فقط پهن‌تر شد: ‎pin= rwr=‎ کنار ‎upd= rnd=‎) |
| 1 | **تست اصلی — همان بنچ رولینگ، ۶۰+ ثانیه:** دو کانال 250k، 2ms و 5ms و 20ms پنجره | رول **پیوسته** مثل R282ah (بردنِ پنجره همان است) اما بدون فریزهای تکراری؛ **عددهای شفا:** ‎tk=‎ برگردد به ~۱۵-۳۰/s، pump-stopUndrained < ۵٪، ‎lag=‎ تخت (≤۰.۵s)، ‎buf=‎ کران‌دار، هشدار فریز فقط استارتاپ |
| 2 | **census — جداسازی هزینه:** یک ثانیهٔ سالم را نگاه کن | ‎pin=‎ ≈ fps (۴۰-۶۰)؛ ‎rwr=‎ ≈ ۲×تیک (بازنویسی سوار تیک)؛ ‎upd=‎ برگردد به شمارِ درین؛ ‎rnd=‎/‎dmax=‎ عدد بدهند — dmaxِ رندرِ فقط-ویوپورت از 13.1ms قدیمی پایین‌تر باید بیاید؛ اگر نیامد، اهرمِ ‎performance.render_max_fps‎ (R251l) در config نامیده می‌شود — نه اسکیل مخفیانه |
| 3 | **اسکرول تاریخچه وسط ران:** بکش به عقب (badge → ‎⟲ HISTORY‎) و برگرد به LIVE | یک فریم refresh بعد هر تغییر حالت، بعد fast path؛ همان پوشش قانون قدیم (هیچ blank، هیچ فریز)؛ badge صادق |
| 4 | **تغییر s/div / زوم وسط ران** | یک فریم refresh (span با عرض/نرخ جدید)، بعد fast path؛ رول ادامه می‌یابد؛ ‎rwr=‎ فقط یک جهش می‌گیرد |
| 5 | **صداقتِ استروب در پنجرهٔ ۲ms:** بدان که در پنجرهٔ کل ۲ms، محتوا فیزیکاً استروب است (هر فریم ۱۷ms ≈ ۸.۵ پنجره جایگزین می‌کند) | پیوستگیِ رول = حرکتِ پیوستهٔ محور (‎xq=−48..0‎ نسبت به لبهٔ pull)؛ برای رولِ چشمیِ پیوسته پنجرهٔ ۵-۲۰ms را نگاه کن |
| 6 | تریگر / Single / Stop | دست‌نخورده — همان رفتار عالی (مسیر triggered از ‎SetLineData‎، قانون خودت) |
| 7 | ردیف‌های باز: **R282ah ردیف ۵ (جاروب 15-30kHz)** + R282ag (۱–۵) + R282af (۱–۵) | همان انتظارات |

**R282ai → R282aj (راند retentionِ مقیاس‌شده با پنجره + کفِ پایداری برچسب + حصار کرش — لاگ ۳۷خطیِ خودت: درینِ R282ai بالاخره جواب داد و بعد پروسه در سکوت مرد):** عددهای لاگ خودت، تأییدِ کامل راند قبل: ‎pull=245-323kS/s‎ در برابر ورودی 250k، ‎buf=20-30k‎، ‎lag=0.1s‎ تخت، ‎tk=9-14‎، ‎pin=35-40≈rnd‎ (طوفان نیست)، ‎dmax~11ms‎ — و جملهٔ خودت: «این دفعه به تغییرات ورودی سریع واکنش نشون میده» ✓. **مرگ:** لاگ در ‎t=20s‎ (20:45:36.766) ناگهانی قطع می‌شود — بدون exception، بدون finals، بدون «exited cleanly» — و لاگر با ‎File.AppendAllText‎ هر خط را فوراً روی دیسک می‌نویسد، پس هر خطای قابل‌گرفتنِ مدیریت‌شده‌ای حتماً ثبت می‌شد → **مرگِ نیتیو** (StackOverflow/OOM نیتیو/GPU)، دقیقاً بعد از تغییر time/div از 50ms به بالا (همان «یهو پرید رفت»). **بافرِ باریک — حرف خودت عیناً: «چرا پهنای بافر ایکس رو بیشتر نمی کنه مثلا بیشتر از یک ثانیه ... پهنای بافر ایکس هم میشه بیشتر کن بذار دادی بیشتر رو محور باشه»:** در گرید 25kS/s پنجرهٔ 10s به 250k نمونه نیاز دارد؛ mirror فقط ‎131072‎ نمونه (5.2s) و FIFO رندر ‎~8×پهنای پلات‎ (~12.5k نقطه = 0.5s) نگه می‌داشت → نیمهٔ چپ صفحه خالی می‌ماند و **۷۶.۲٪ هر append در 1s/div و ۹۷.۵٪ در 10s/div بی‌صدا دور ریخته می‌شد** (52,402 و 502,402 نقطه در FIFOی 12,496تایی — ده بار بر ثانیه، هر دو کانال). **قوانین چهارگانه:** **۱) نردبانِ بلند** — پله‌های 2/5/10 s/div (اسلایدر تا 21؛ پنجرهٔ نواری تا 100s). **۲) retention مقیاس‌شده با پنجره** — ‎RollingMirrorTarget = نرخ×span×1.05‎ کلمپ ‎[131072, 4M]‎ (در بنچ تو: 264k برای پنجرهٔ 10s — کلِ نوار پر می‌شود؛ در 2MSps سقف حافظه می‌گیرد و ‎mir=‎ کسری را صادقانه می‌گوید) و ‎RollingRenderFifoTarget = 2×min(نمونه‌های span, بودجه)‎ با کفِ قانون پیکسلی و سقف 2M؛ رشدِ mirror **درجا** است (تاریخچه کپی می‌شود — هیچ داده‌ای نمی‌ریزد، قانون R282g) و retargetِ FIFO **per-line در بازنویسی بعدی** (زرهٔ R104c — سواپِ دسته‌ای وسط استریم یک‌بار exception داده بود)؛ هر سه‌جا سوار است: شروع ران، چرخش وسطِ ران، زومِ به‌بیرون. **۳) کفِ پایداری برچسب («زلزله»)** — وقتی یک division (‎W/10‎) از سه فاصلهٔ pull بیشتر شود، پین‌های کادنسِ بین pullها منتظر یک division کامل می‌مانند: برچسب‌های محور با کادنس pull قدم برمی‌دارند (~10/s) نه با نرخ فریم (40/s)؛ pullها بی‌درنگ پین می‌زنند (دادهٔ تازه حداکثر یک pull gap پنهان — همان قیمت R282ah)؛ **زیرِ آستانه قانون R282ai دست‌نخورده** (تستِ دوقلو: 400 پین == 400 پین — رول سریعِ تحسین‌شده‌ات در پله‌های تند همان است؛ آنجا سرعتِ رول فیزیکِ real-time است و اهرمش خودِ time/div است، حالا تا 10s/div). **۴) حصار کرش** — از این پس هر تغییر رونگ در لاگ می‌نشیند (‎Timebase knob -> …‎)؛ اگر دوباره مرد، لاگ آخرین کارش را نام می‌برد؛ و با حذف ۷۶-۹۷٪ appendِ هدررفته، سنگین‌ترین بارِ مسیرِ پنجره‌های بزرگ هم می‌میرد. اهرمِ صادق اگر GPU همچنان گران بود: ‎performance.render_max_fps‎ (R251l) در config — نه اسکیل مخفیانه. census: ‎mir=‎ (پرشدنِ پنجره از mirror) کنار ‎vis=‎.

| # | Action | Expected |
|---|--------|----------|
| 0 | Pull → Clean → Rebuild → کنسول | بیلد پاک؛ `Failed: 0` — **2860/0** (census فقط پهن‌تر شد: ‎mir=‎ کنار ‎vis=‎) |
| 1 | **تست اصلی — پلکانی برو بالا وسط ران:** 50ms→0.1→0.2→0.5→1→2→5→10 s/div | **دیگر نپرد**؛ هر تغییر رونگ یک خط ‎`Timebase knob -> …`‎ در لاگ؛ پنجره با time/div پر می‌شود؛ در پله‌های بلند ‎mir=‎ طیِ چند ثانیه به 100% می‌رسد |
| 2 | **پر شدن پنجرهٔ بزرگ:** ران تازه را در 1s/div شروع کن و ~۱۵ثانیه نگاه کن | نوار از راست پر می‌شود تا لبهٔ چپ (‎mir=‎ صادقانه 0→100% طی ~10s)؛ بدون فریز، بدون فاصلهٔ خالی ماندگار |
| 3 | **زلزله/برچسب‌ها:** در 2s/div و 10s/div اعداد پایین محور را بخوان | ارقام ثابت و خوانا (پین‌ها با کادنس pull ≈10/s)؛ در 50ms/div همان رول سریعِ فیزیکی — اهرم تو خودِ time/div است |
| 4 | **census در پنجرهٔ بزرگ:** یک ثانیهٔ سالم در 1s/div | ‎pin=‎ ≈ کادنس pull (نه fps)؛ ‎rwr=‎ ≈ tk×کانال؛ ‎mir=‎ رو به 100%؛ ‎dmax=‎ سالم |
| 5 | تریگر / Single / Stop + اسکرول تاریخچه + زوم | دست‌نخورده (قانون خودت)؛ زومِ به‌بیرون retention را با خودش بزرگ می‌کند |
| 6 | **دک (از جدول‌های قبل):** برد را با فریمور فعلی ری‌فلاش کن — کنسولت ‎CR=101b101b‎ نشان داد فلش ‎p1f‎ قدیمی‌تر از سورس است (هر دو کانال AWG هنوز روی TIM7 ساعت می‌خورند؛ سورس فعلی کانال B را روی TIM2 برده) | بعد از ریفلش، همان تست 25kHz (480k/len=1024/سینوس 2kHz → f*=25000) باید RUNNING شود: ‎PSC=0 ARR=39 f=25000 EXACT‎ + هشدار slew؛ **ردیف ۵ R282ah (جاروب >21kHz) همین‌جا بسته می‌شود**؛ برای فرکانس بالا N را کوچک نگه دار (‎N ≤ 1MHz/f*‎) |
| 7 | ردیف‌های باز: **R282ah ردیف ۵ (بعد از ریفلش)** + R282ag (۱–۵) + R282af (۱–۵) | همان انتظارات |

**R282aj → R282ak (راند بودجهٔ عمیق‌شونده با بدهی + محدودهٔ خروجی + خطوط ممیزی ARB — لاگ ۷۱۴خطیِ خودت: خروجِ تمیز از کلِ نردبان، کرش مُرد، و FFT محکوم شد):** اول خبر خوب: ران ‎951s‎ با ‎exited cleanly‎ تمام شد، کلِ پله‌کان ‎500µs→10s/div‎ و برگشت بدون هیچ مرگِ نیتیو (حصار R282aj نگه داشت)، وایر ‎0g/0drop/finals valid‎ ✓✓ — «پریدگی سیگنال» هم نبود. **محکومیت FFT (همان «۵ تا ۳۰ ثانیه تا ورودی جدید تشخیص داده بشه»):** ‎fft=1‎ از ‎t+173s‎ تا ‎t+371s‎ (۱۹۸ثانیه) درین را روی ‎pull mean 229k‎ در برابر ورودی ‎250k/ch‎ قفل کرد → ‎lag 0.3→18.3s‎، ‎buf→4.57M‎؛ لحظهٔ بستنِ tap: ‎pull 340-390k‎ و lag با ‎~0.5s/s‎ تخلیه شد. **حساب، ذره‌ذره:** با ‎tk=7‎ قانون elapsedی R282af سهمیهٔ ‎3×48ms×250k=36,000‎ می‌دهد ولی قانون slice فقط ‎floor(36000/4096)×4096=32,768‎ می‌پردازد → ‎7×32,768=229,376/s‎ — همان ‎229k‎ اندازه‌گیری‌شده ✓. R251p در بدهی جعبهٔ زمان را ‎0.5→0.8‎ عمیق می‌کرد اما **سهمیه هرگز عمیق نمی‌شد** — جعبهٔ عمیق‌تر چیزی برای کشیدن نداشت. **قانون:** یک شرطِ منجمد (backlog قبل از هر pull) حالا **هر دو** را عمیق می‌کند: ‎DebtCatchUpTicks = 2×CatchUpTicks‎ → سهمیهٔ بدهی ‎72,000→69,632×7=487k/s‎ → lag با ‎0.95s/s‎ شفا می‌یابد؛ در حالت سالم قانون R282af دست‌نخورده (تست دوقلو). **ردیف‌های دیگر این راند:** پیش‌فرض 50Hz خودِ برد = ‎2.82Vpp‎ **عمداً** (کدهای ‎298..3798‎، داخل اسپان خطیِ ~‎0.2V‎-از-هر-ریلِ بافر خروجی — اسکوپ تو ‎2.77V=98.2%‎ آن را خواند؛ موج مربعِ full-scale همان ‎~2.9Vpp‎ را می‌دهد نه 3.3 — نوک‌ها را بافر می‌بُرد)؛ pin note حالا همان اسپان بافری را هم می‌گوید. **دامنه دستِ خودت («مینیموم و ماکسیمومش باید دست من باشه … ماکسیمومش یک و نیم ولت»):** حالت ‎Fit output range‎ در CHANNEL OUTPUT — min/max دلخواه؛ min/max خودِ جدول **دقیقاً** روی همان‌ها می‌نشیند (نقشهٔ آفین، بدون کلمپ؛ invert حول وسطِ بازه برمی‌گردد)؛ خاموش = همان قانون ‎scale/offset‎ (اتوماتیک، طبق حرف خودت). ‎±1→±1.5V‎ یعنی ‎3.00Vpp‎ روی پین. **خطوط ممیزی (قانون دائمی‌ات):** build/normalize/compute/send/verdict/stop حالا همه در لاگ می‌نشینند (این راند بدون آن‌ها جواب‌نداشت: ‎±0.8V‎ و ‎3012Hz‎ از لاگ قابل پاسخ نبودند) + شروع/پایان live آنالیزور FFT. census جدید: ‎cap=‎ (سقفِ سهمیهٔ slice-کوانتیزه‌شده — دیواری که ‎pull=‎ به آن می‌خورد).

| # | Action | Expected |
|---|--------|----------|
| 0 | Pull → Clean → Rebuild → کنسول | بیلد پاک؛ `Failed: 0` — **2860/0** (census پهن‌تر شد: ‎cap=‎ کنار ‎pull=‎) |
| 1 | **تست اصلی — FFT روشن، ران بلند:** ران 250k را روشن کن، پنجرهٔ FFT را باز و Live کن و ‎~۲دقیقه‎ نگاه کن | ورودیِ جدید مثل حالت FFT-خاموش در ‎~1-3s‎ دیده می‌شود (نه 5-30s)؛ در census: ‎lag≤~0.5s‎ می‌ماند؛ در لحظه‌های بدهی ‎box=0.8‎ و ‎cap=‎ جهش می‌کند (‎~487k‎) و بدهی را می‌خرد |
| 2 | **census با FFT:** یک ثانیهٔ سالم با پنجرهٔ FFT باز | ‎cap=‎ بالای ‎250kS/s‎ (دیگر دیوارِ ‎229k‎ نیست)؛ ‎pull=‎ ≈ ‎250k+‎؛ ‎lag=‎ حول ‎0.2-0.4s‎ ارتعاش سالم دارد (saw-tooth هیسترزیس — بسته، نه رشد) |
| 3 | **پله‌کان بدون FFT (رگرسیون):** همان بالا-پایینِ time/div با FFT بسته | رفتار R282aj عیناً؛ حالت سالم ‎cap=328k@tk=10‎ — بدون تغییرِ قانون سالم |
| 4 | **دامنه دست‌نخورده‌ات:** سینوس بساز، ‎Fit output range‎ را روشن کن، ‎min=-1.5 max=1.5‎ | preview و readout دقیقاً ‎±1.5V‎؛ ‎→ DAC‎ → اسکوپ ‎~3.0Vpp‎ (نوک‌ها اگر از ‎0.2..3.1V‎ بروند، pin note هشدار clip می‌دهد)؛ جعبه‌های scale/offset خاکستری؛ با خاموش‌کردن fit همان قانون قبلی |
| 5 | **لاگ ARB:** همین build→normalize→compute→send را انجام بده و لاگ را باز کن | خطوط ‎`ARB build/normalize/compute/send/dac`‎ با همهٔ عددها (fs, S, K, PSC, ARR, codes, dc, clipped, out-law, pin volts) + ‎`FFT live start/stop`‎ |
| 6 | **ردیف ۵ R282ah (هنوز باز):** تست 25kHz (480k/1024/سینوس 2kHz → f*=25000) | ‎RUNNING‎ با ‎PSC=0 ARR=399 f=25000 EXACT‎ + هشدار slew — این راند در لاگت اجرا نشد (CH1 فقط تا 3012Hz رفت؛ پارامترهای پلان در لاگ نبودند — حالا خواهند بود) |
| 7 | ردیف‌های باز: **R282ah ردیف ۵** + R282ag (۱–۵) + R282af (۱–۵) | همان انتظارات |

**R282ak → R282al (راند تمیزکاری و جمع‌بندی — لاگ ۱۶۳۸خطیِ خودت: تحویل‌های R282ak روی بنچ تأیید شد، دیوارِ بالای 1MS/s پیدا شد، و سرشماری کد مرده روی کل مخزن اجرا شد):** لاگت اول از همه خبر خوب داد: **بودجهٔ بدهی زیر FFT جواب داد** — کلِ سشن (~۲۸دقیقه) tap زندهٔ FFT باز بود و در ‎250k‎: ‎pull med 249k = ورودی‎، ‎lag≤1.2s‎؛ در ‎360k‎: ‎pull 358-361k‎، ‎lag≤0.4s‎؛ در ‎400k‎ و ‎611k‎ هم ‎pull=ورودی‎ ✓✓. خطوط ممیزی ARB همه نشستند (‎build×6 / compute×43 / send×46 / dac×47‎) و فیتِ بازه‌ات روی سیم رفت: ‎codes 186..3910 = 3.001Vpp‎ با هشدار ‎[!]‎ ریل — و اسکوپت ‎2.93-3.01V‎ خواند (پیش‌بینی clip نوک‌ها ✓). **قام ARB را تا 350k بردی (‎S=48‎):** بورد همهٔ پلن‌ها را RUNNING تایید کرد تا ‎fs=17.14MHz‎ (‏f=357k، ‏+20408ppm) — دیوارِ بالای ~300k با جدول ۴۸نقطه‌ای **گریدِ تایمر** است (درخواست 330k و 340k هر دو روی پلان ‎333.3k‎ افتادند؛ 350k روی ‎357.1k‎) و سقفِ صادقِ خودِ DAC برای ‎S=48‎ فقط ‎f≤20.8kHz‎ است (‏N ≤ 1MHz/f). **کشف این راند (از لاگت، شاید ندیده باشی):** بالای ~‎1.3MS/s‎ درین جا می‌ماند — ‎pull med 0.85-0.98M‎، ‎dms 39-101ms‎، تیک تا ‎103ms‎، ‎fps 25-39‎ → ‎lag تا 26.7s‎ و ‎buf تا 50.8M‎ (سقف بدهی مقصر نیست؛ ‎cap=1.5M‎ داشت — هزینهٔ پاسِ درین و کادنس تیک است)؛ و بالای ~‎1.8MS/s‎ **سیم هم گپ می‌خورد**: در ‎2ch/1000k‎ طی ۹۸ثانیه ‎376 گپ / 4.98M‎ نمونهٔ گم‌شده (~۵٪). **سرشماری کد مرده (کل مخزن، دو پاسِ خام و بی‌کامنت):** ‎3655‎ بیانیهٔ متد — **صفر** مرده؛ ‎3353‎ فیلد — ‎19‎ تک‌ارجاعی که ‎12‎ تا فیلدِ ساختارهای interop است (**زندهٔ ساختاری** — حذفشان لایوت مارشال را خراب می‌کرد، دقیقاً همان تلهٔ «اشتباها کد مرده تشخیص ندهی»)، ‎3‎ عمومی نگه داشته شد (‎DigitalOutputMask‎ قرینهٔ زندهٔ ‎DigitalInputMask‎؛ جفتِ Band A سیسپر کنار پیش‌فرض‌های زندهٔ ‎BandBcd‎)، و **۳ مورد حذف شد**: ‎WaveMapper‎ (باقی‌ماندهٔ Phase 0/1)، ‎TimestampLocal‎ (گزینه‌ای که هیچ‌جا خوانده/نوشته نمی‌شد)، ‎StreamSync‎ (همشهری R248 که چک‌های literal سینک ENFS در ‎Feed‎ جایش را گرفتند). **یک خطِ compute که لاگت دروغش را گرفت (فیکس این راند):** پلانِ H7 جدولِ خام را انکد می‌کرد ولی send جدولِ خروجی را — با فیتِ فعال، خطِ ‎ARB compute‎ می‌گفت ‎codes 807..3289 / 2.000Vpp‎ در حالی که پین ‎186..3910 / 3.001Vpp‎ می‌نواخت؛ حالا هر دو مسیر ‎Effective‎ را می‌خوانند.

| # | Action | Expected |
|---|--------|----------|
| 0 | Pull → Clean → Rebuild → کنسول | بیلد پاک؛ `Failed: 0` — **2860/0** (هیچ ردیفی حذف/اضافه نشد — تمیزکاری بود) |
| 1 | **compute == send (تست اصلی فیکس):** فیت ‎-1.5..+1.5‎ را روشن کن؛ اول Compute بعد ‎→ DAC‎ | خط ‎`ARB compute`‎ حالا همان کدهای ‎`ARB send`‎ را می‌گوید: ‎`codes=186..3910 · out: range -1.5..+1.5 V · pin 0.150..3.151 V (3.001 Vpp …) [!]`‎ — دیگر ‎807..3289 / 2.000Vpp‎ نیست؛ پیش‌نمایش H7 PROGRAM هم همین اعداد |
| 2 | رگرسیونِ فیت خاموش: toggle را بردار و Compute | هر دو خط به قانون ‎scale/offset‎ برمی‌گردند (‎codes=807..3289 · pin 0.650..2.650 · 2.000 Vpp‎) — send عیناً همان |
| 3 | **صدا از بورد @330k (ردیف اطلاعاتی برای راند بعد):** DAC را روی ~300k+ بگذار، بعد Park کن | اگر صدا با Park قطع می‌شود، از مسیر DAC/DMA است (بار جاری روی ریل‌ها)؛ اگر با ‎f≤20.8kHz‎ (‏fs≤1MHz) ساکت است، همان ‎fs=16MHz‎ مقصر است — یک خط مشاهده در لاگ بنویس |
| 4 | ردیف‌های باز: **R282ah ردیف ۵** (تست 25kHz) + دیوار ‎>1.3MS/s‎ (راند بعد: هزینهٔ پاس درین + گپ سیم ≥1.8M + echo نرخ achieved) | همان انتظارات؛ برای دیوار، ران‌های 1-2-ثانیه‌ای در 1.3/1.5/1.8M با خط census کافی است |

**R282al → R282am (راند پاسخِ ‎>1MS/s‎ — لاگ ۱۲۵۲خطیِ خودت: ردِ 1.1M هیچ ردی در لاگ نگذاشت؛ جواب از خود لاگ و کد آمد):** **سؤال ۱ («چرا بالای یک مگا اجازه نمی‌دهد؟ قبلا اجازه می‌داد»):** قانون R251r — **بودجهٔ سیم برد ‎2.0M‎ مقدار/ثانیه** است (فینال‌های خود بورد: در ‎3×1M‎ دو بار ‎2.9M‎ و ‎6.9M‎ نمونه در مبدأ ریخت؛ ‎2×1M‎ سالم رفت). درخواست تو ‎2ch×1.1M=2.2M‎ بود. در بنچ قبلی‌ات **هر ران بالای 1M تک‌کاناله بود** (تا ‎1.905M≤2M‎ ✓) — پس هیچ چیزی خراب نشده؛ اولین بار است که دوکاناله بالای 1M می‌خواهی. **سؤال ۲ («چرا در ADC 8 بیت اجرا نمیشه؟»):** رزولوشن اصلاً وارد این معادله نمی‌شود — سقف کوپلینگ SMP در تنظیمات تو (‏10b/1.5c) برابر ‎36MHz/7=5.14MS/s‎ است (در 8بیتی/1.5c هم ‎6.0M‎)؛ هر دو تلاشت (8بیتی و 10بیتی) را **همان گیت سیم** رد کرد، نه بیت‌ها. **سؤال ۳ («واکنش به ورودی دیر میشه»):** در ‎2ch/1000k‎ سیم دقیقاً روی سقف است (در ۴۲ثانیه: ‎49‎ گپ / ‎465k‎ unaccounted) و درینِ نمایش هم از توانش گذشته (‏pull 524-709k در برابر 1000k، ‏lag تا ‎15.9s‎، ‏buf تا ‎15.9M‎، ‏dms~100ms‎) — **اهرم صادق: XFER=MINMAX ÷4** (سیم و بار درین را ۴× کم می‌کند و هر قله را نگه می‌دارد؛ پیام رد خودش همین را می‌گوید)، یا 1 کاناله، یا نرخ کمتر. ضمناً امروز در ‎570k‎ هم درین عقب ماند (‏pull 425k، ‏lag 1.3s‎ در 19s) در حالی که ‎611k‎ در بنچ قبلی سالم بود — راند درینِ ‎>1M‎ که در نوبت است صاحبِ همین است. **قوانین این راند (فقط لاگ/پیام، هیچ قانون جریانی دست نخورد):** (۱) **هر ردِ ران با اسم در لاگ** — ‎`Run refused (rolling/triggered): …`‎ (گیت‌ها قبل از exception-handlerی که لاگ می‌کرد برمی‌گشتند؛ بنچت بی‌رد ماند)؛ (۲) **census حالا قانون اکویسیشنِ ران را می‌گوید** — ‎`adc=10b/1.5c/RAW`‎ بعد از ‎`mode=`‎ (سؤال «من با چند بیت ران بودم؟» از لاگ جواب می‌گیرد)؛ (۳) پیام رد حالا آگاه از تعداد کانال است («Drop to 1 channel» برای حالت دوکاناله‌ات).

| # | Action | Expected |
|---|--------|----------|
| 0 | Pull → Clean → Rebuild → کنسول | بیلد پاک؛ `Failed: 0` — **2860/0** (راند فقط لاگ/پیام بود) |
| 1 | **رد با اسم:** دو کاناله، دایل روی ‎1.1M‎ → Run | پیام «2 channel(s) at 1.1 MS/s … above the board's own sender ceiling (2 MS/s …)» + **در لاگ:** ‎`Run refused (rolling): ENF board: …`‎ — دیگر ردِ بی‌رد وجود ندارد |
| 2 | **اهرم:** همان ‎1.1M‎ دوکاناله با XFER=MINMAX ÷4 | ران می‌شود (‏سیم = ‎2×1.1M/4=550k≤2M‎)؛ census: ‎`adc=…b/…c/MINMAX ÷4`‎؛ هر قله محفوظ |
| 3 | **رگرسیون بنچ قبل:** تک‌کاناله در ‎1.9M‎ | مثل قبل ران می‌شود (‏‎1.905M≤2M‎ ✓) |
| 4 | **8-bit در نرخ ‎≤1M‎** | ران می‌شود — رزولوشن وارد بودجهٔ سیم نمی‌شود؛ census حالا ‎`adc=8b/…`‎ را می‌گوید |
| 5 | **census:** یک ثانیهٔ سالم از هر ران | توکن ‎`adc=<bits>b/<smp>c/<xfer>`‎ بعد از ‎`mode=`‎ در همان خط census |
| 6 | ردیف‌های باز: R282ah ردیف ۵ (تست 25kHz) + راند درین ‎>1M‎ (هزینهٔ پاس، etk-cap، گپ سیم ≥1.8M، echo نرخ achieved) | همان انتظارات |

**R282aq → R282ar (راند گواهی‌نامه — بنچ خودت ۳۱۷ خط، ‏15:56:30→16:02:51، بیلد R282، خروج تمیز):** سه حکم با عدد: **R282ap پاس شد** — حالت فاجعه‌بار مرگ: ‏صفر stuck episode، صفر census با ‏stuck=‎، ‏lock/yld/boxs‎ همه ۰ در کل ران (بنچ مرگ: ۵۵ census پیوسته ‏+0.951 s/s‎). **R282ao پاس شد** — اولین شلیک زندهٔ حصار رشد: ‏۱۴ رشدِ نام‌دار (دو رشد گرم‌کاری ‏8→16/32‎ + شش پله × دو کانال ‏1Mi→…→67Mi‎)، همه با شمار بدهی و ‏ceiling-dropped 0‎. **R282aq روی GC پاس شد** — تندباد Gen2/LOH مرد: ‏gen2 میانه ‎0.0/s‎ (حداکثر ۲) با پنجرهٔ باز، ‏fps 22-35‎، ترسیم نمودار میانه ‏13.2ms‎. **یافتهٔ صادقانهٔ راند — مالیات FFT زنده است و هرگز GC نبود:** میانهٔ ‏pull=‎ (نمونه/ثانیه/کانال): ‏**969k → 511k… خیر: 969k / 555k / 957k**‎ (قبل/حین/بعدِ پنجره)؛ شیب بدهی با پنجره ‏**+0.428 M/s/ch**‎ (مالیاتِ خالص بنچ مرگ ‏+0.392‎ بود؛ شتاب‌دهندهٔ stuck که آن را به ‏+0.951‎ می‌رساند مرده است)؛ و بدهی بعد از بستن پنجره **هرگز پس داده نمی‌شود** (‏buf ‏57.56M→57.52M‎ — صاف). **حساب دیوار:** درین روی رشتهٔ UI تروپات‌باند است — تیک خودش را به ‏109/118/104ms‎ می‌گیراند و فاز درین ‏85/107/86ms‎ آن را می‌خورد؛ خط لوله به‌تنهایی ‏~2.5k نمونه/ms‎ جابه‌جا می‌کند (همان اندازهٔ R251-o) و با پنجرهٔ باز ~نصف؛ در ‏2ch/1M‎ ورودی ‏1.95M/s‎ در برابر سقف تک‌رشته‌ای ‏~2.5M/s‎ = فقط ‏۲۲%‎ حاشیه — و حتی بدون پنجره هم ‏+0.044 M/s/ch‎ خونریزی هست (بمب ~۵۰ دقیقه‌ای تا پلهٔ 128Mi). **منشور راند بعد پین شد: درین از رشتهٔ UI خارج شود** (D1 معماری — خط لولهٔ per-sample روی نخ خودش؛ UI فقط با کadenس خودش رندر کند) با همین اعداد به‌عنوان خط پای پذیرش.

| # | Action | Expected |
|---|--------|----------|
| 0 | (راند فقط tools+docs است — محصول دست نخورد) | کنسول همان **2860/0** راند قبل؛ هیچ بیلد لازم نیست |
| 1 | **راند بعد — درینِ خارج از UI:** طراحی و اجرا: فاز درین (pull + ProcessAcquiredChunk + tap feed) به نخ مصرف‌کنندهٔ خودش؛ رشتهٔ UI فقط رندر؛ قوانین lockstep/box/budget با همان نام‌ها به نخ جدید | معیار پذیرش با عدد: در ‏2ch/1000k‎ بدون پنجره ‏tick=‎ به ‎~16-20ms‎ برگردد و ‏buf=‎ صاف/نزولی؛ با پنجرهٔ FFT باز ‏pull=‎ ≥ ‎900k‎ و بدهی پس داده شود (شیب منفی پس از بستن)؛ ‏fps=‎ ≥ 50 |
| 2 | رگرسیون‌ها: rolling/triggered/Single؛ ناوبری؛ ماسک زنده؛ ادیتور | همه مثل قبل — قوانین جریان فقط جابه‌جا می‌شوند، عوض نمی‌شوند |
| 3 | ردیف باز بعد از آن: راند حافظهٔ مگا (segmentation + خام 2B) | — |

**R282ar → R282as — بخش ۱ از ۲ (ترمیم نیمهٔ داده: سه گزارش دیباگرِ موازی، سه باگِ عدد واقعی + بهداشت GC):** سه ایجنت read-only تو آمدند (`Agent_reports`)، هر یافته روی کد رأی‌سنجه شد، و حکم: **نمایشگر دروغ می‌گفت.** (۱) **قانون نرخ مُدها (B F-03):** نرخ بازه‌ای از نسبت خروجی‌به‌خامِ خودِ هر مُد می‌آید — ‏PeakDetect و Envelope دو نقطه بر جفت می‌دهند (تعداد حفظ می‌شود) پس نرخ کامل می‌ماند؛ قانون نصف‌کردنِ فراگیر قدیمی محور زمان را دقیقاً ۲× کش می‌آورد: **تون 50Hz روی صفحه 25Hz خوانده می‌شد در حالی که عدد قرائت 50 می‌داد.** فقط HighRes (یک نقطه بر جفت) صادقانه نصف می‌کند؛ ایندکس سیمش هم حالا شمارِ pre-reshape می‌گیرد (قبلاً هر pull نیم-chunk عقب می‌ماند = epoch تازه در هر pull). سه readout فرکانس + math همگی روی نرخ خودِ جریان (`MeasurementRateHz`). (۲) **دیسیمیتور بدون‌دریز (B F-01 + ممیزی واحد ساعت سیم):** دیسیمیتور قدیمی زیرِ D خام پاس می‌شد (کشش ×3700 در کف دایل) و دنباله را دور می‌ریخت (تا 48.4% هر pull در باند 33..64)؛ حالا carry وضعیت‌دارِ per-channel هر نمونهٔ خام را میانگین می‌گیرد، ‏`TotalEmitted` ساعتِ خودِ گرید decimated است (قبلاً طول decimated از ایندکس RAW کم می‌شد — واحد قاطی = کشش ×D)، و pull های سرِ حفره گروه ناتمام را صادقانه می‌اندازند. (۳) **رژیم پنجره (C F-10):** آرایه‌های ضریب ثابت شدند (new[] در هر فریم = 5.24MB Gen0 در بلوک 131072)، ‏EnbwBins/CoherentGain از جمع‌های خودِ کش می‌خوانند (بیت‌یکسان، ترتیب ایندکس)، و کلید کش پارامترهای خودش را clamp می‌کند (B F-05 — کلید NaN هرگز نمی‌خورد و نشت می‌کرد). (۴) **کشتهای کوچک:** Reset ادیتور دقیقاً Half+1 می‌ماند (C F-12)، ‏originalDb جای کلون alias شد (C F-11)، نتیجهٔ SelectBlock زنده کپی می‌شود نه alias (C F-13)، و رشد آینه دو Array.Copy درز-جوش است نه گامِ modulo (C F-14 — 8-40ms نخ UI در پلهٔ 4M). **بخش ۲ (راند بعد): خودِ جابه‌جایی درین از UI + گیت آینه/پروله + پروتکل join + بازتعریف خط پای پذیرش (tk≈60 + فیلد duty).**

| # | Action | Expected |
|---|--------|----------|
| 0 | Pull → Clean → Rebuild → کنسول | بیلد پاک؛ `Failed: 0` — **2860/0** (این راند محصول را عوض کرد ولی هیچ golden عددی جابه‌جا نشد — همان ۲۸۶۰) |
| 1 | **آزمون قانون نرخ — PeakDetect:** تک‌کاناله 100k، سیگنال 50Hz معلوم، مُد روی Peak detect، Run | فرکانس روی چارت و عدد قرائت **هر دو 50Hz** (قبلاً چارت 25 می‌گفت)؛ شکل موج در پهنای زمانی درست |
| 2 | **آزمون قانون نرخ — HighRes:** همان سیگنال، مُد Hi-Res | فرکانس قرائت همچنان 50Hz (نصفِ صادقانه در تعداد، نه در نرخ)؛ بدون پرش/epoch در هر pull |
| 3 | **آزمون قانون نرخ — Envelope:** همان سیگنال، مُد Envelope | همان قانون PeakDetect — نرخ کامل، محور درست |
| 4 | **کف دایل (دیسیمیتور):** دایل روی پایین‌ترین پله (<3.7k)، سیگنال آهستهٔ معلوم (مثلاً 1Hz سینوسی)، Run ۳۰ث | محور زمان صادق: تناوب روی صفحه با واقعیت می‌خواند (قبلاً ×تا3700 کش می‌آمد)؛ census بدون drop |
| 5 | **باند 33..64:** دایل طوری که D بین 33 و 64 شود، Run | بدون چشمک/epoch؛ هر نمونهٔ خام شمرده می‌شود (قانون بدون‌دریز) |
| 6 | **رژیم GC آنالیزر:** Live با بلوک 131072 و پنجرهٔ Hann/FlatTop، ۲ دقیقه | gen0 در census آشکارا پایین‌تر از R282aq (5.24MB بر فریم مرد)؛ chips (فرکانس/هارمونیک/ENOB) بیت‌به‌بیت مثل قبل |
| 7 | **رگرسیون‌های ادیتور:** ادیت + Undo/Reset؛ ماسک زنده؛ Analyze فایل | همه مثل قبل؛ بعد از Reset طول داخلی نیم‌طیف می‌ماند (هیچ کرشی نه) |
| 8 | **رشد آینه در ناوبری:** ران بلند در پلهٔ بالا + زوم/پن متوالی | بدون فریز محسوس هنگام رشد (درز-جوش به‌جای گام) — dmax در census |
| 9 | **رگرسیون‌های اصلی:** rolling/triggered/Single؛ رکورد؛ ماسک؛ XY | همه مثل قبل — موتور تریگر دست نخورده |

**R282as-2 — حکم بنچ (راندِ «دقیقاً ×۲»):** بنچ خودت سه حکم داد: **(۱) PeakDetect و Sample دقیق ✓** — قانون نرخ نشست. **(۲) HighRes هنوز دقیقاً ×۲** — سه ساعت مصرف‌کننده هنوز روی نرخ گرید بودند: هدر تایپ‌هاب (FFT نرخش را از هدر می‌خواند که با 100k اعلام شده بود در حالی که chunk های نصف‌شده می‌آمدند → تون 50Hz در پنجرهٔ FFT دقیقاً 100Hz)، ساعت سیم کرسرها (ایندکس RAW با نرخ خروجیِ نصف‌شده = Δt دقیقاً ۲×)، و مسیرهای export/SCPI/مهر رکوردر/AUTO. حالا **یک ساعت برای همه**: ‏`AcquiredRateHz` + اعلام اتمیک `SetStreamRate` (الگوی SetResolution — تعویض مُد وسط ران همان لحظه برمی‌گردد) + ایندکس خودِ دستگاه تقسیم بر ‏D×2ʰ برای ساعت سیم. **(۳) Envelope = کانن است، نه باگ:** min/max هر جفت روی ۱۶ اکویزیشن — تون آهسته روی تایم‌بیس تند = نوار پر (باند)؛ عدد 125kHz نرخ عبور خودِ نوارِ ترسیم‌شده است، نه فرکانس ورودی. فرکانس تون را در Sample/PeakDetect/Hi-Res بخوان (یا تایم‌بیس را آهسته کن). **(۴) کرش 0xc0000005 در لاگ پوش‌شده نیست** (فایل تا 18:57:33 ‏«exited cleanly» است) — لاگ نشست تستِ مُدها را بفرست؛ و آن قطعه‌کد (`sessionChannelBytes`/`PendingFrame`/`before`) **در این ریپو وجود ندارد** — کلاس واقعی فریم `DeviceFrame.FirstSampleIndex` است.

| # | Action | Expected |
|---|--------|----------|
| A1 | همان بنچ مُدها، بیلد جدید: 50Hz در **Hi-Res** | پنل، ‏FFT و کرسر هر سه **50Hz**؛ ‏Δt≈20ms (قبلاً FFT=100Hz و Δt=40ms) |
| A2 | **تعویض مُد وسط ران:** Sample↔Hi-Res↔PeakDetect بدون توقف | عدد FFT همان لحظه به‌روز می‌شود (سواپ اتمی هدر)؛ بدون پرش/epoch |
| A3 | **رکورد در Hi-Res** + پخش فایل | تون با همان 50Hz پخش می‌شود (مهر قبلی 2× سریع پخش می‌کرد) |
| A4 | **Envelope با تون 50Hz** | نوار (باند) ±دامنه — مانند اسکوپ واقعی؛ عدد قرائت = نرخ باند، سند این رفتار است |
| A5 | رگرسیون: ‏AUTO sweep با هر مُد؛ کنسول SCPI ‏`MEAS:VOLT:DC?`؛ export سشن | همه روی ساعت جریان acquired |

**R282at-A — درزها (بخش ۱ِ استحکام‌بندی درینِ خارج از UI — قوانین سه ایجنت روی کد امروز):** هفت قانون نشست، همهٔ خروجی‌ها جز یک فیلد جدید census بیت‌یکسان: ‏چهار پرچم run حالا volatile؛ ‏آرایه‌های فروزن برای LiveBacklog و census (foreach دیگر هرگز روی List در حال تغییر نمی‌رود)؛ گیت RunningMeasurements (جفتِ NRE پنجرهٔ رکورد بسته شد + نخ سومِ همین امروز — تسک تریگر — پوشش داده شد)؛ قفل FpsMeter؛ قفل DeepRecorder (پنجرهٔ خرابی هدر/payload بسته شد)؛ درز سیگنالِ توقف Single (نیمهٔ درین فقط علامت می‌دهد، نیمهٔ UI اجرا می‌کند — قانون self-join)؛ و **سنجهٔ پذیرش اصلاح‌شده: فیلد جدید `duty=` در census** ‏(= بدترین فاز درین × شمار تیک ÷ ۱۰۰۰ — چون etk= همیشه 48 است و هرگز مخرج نیست).

| # | Action | Expected |
|---|--------|----------|
| B0 | Pull → Clean → Rebuild → کنسول | بیلد پاک؛ `Failed: 0` — **2860/0** |
| B1 | **duty= را ببین:** رولینگ 2ch/100k حدود ۳۰ث؛ بعد 2ch/1M چند دقیقه | هر خط census فیلد `duty=` دارد: ‏100k حدود ‎0.06-0.15‎؛ ‏1M حدود ‎0.5-0.75‎ (اگر >1.0 دیدی همان ثانیهٔ اضافه‌بار است — صادقانه)؛ ‏etk= همچنان 48 (سند کلمپ) |
| B2 | **Single رولینگ:** یک پنجره | مثل قبل خودش دقیقاً یک پنجره بعد متوقف می‌شود (درز سیگنال) |
| B3 | **s/div وسط ران** (پنجرهٔ رکورد فعال) | بدون کرش؛ قرائت‌ها مثل قبل بازسازی می‌شوند |
| B4 | **رکورد + Stop وسط ران + باز کردن فایل** | فایل سالم باز می‌شود (قفل رکوردر) |
| B5 | رگرسیون‌ها: مُدها؛ کرسرها؛ XY/persist؛ تریگر | همه مثل قبل |

**R282at-B — نخ worker درین (بخش ۲: درینِ خارج از UI):** نیمهٔ pull/transform/publish تیک استریم به نخ اختصاصی خودش رفت (AboveNormal، ساعت کَدنس مطلق، دروازهٔ generation در سرِ هر حلقه/ریاضی/publish — chunk کهنه در فید رها می‌شود)؛ نیمهٔ UI فقط رندر/خواندنی‌ها. ورودی‌ها فریز می‌شوند (اسلایدرها/تگل‌ها/جفت XY/مُد نمایش → یک اسنپ‌شات تغییرناپذیر در سر هر تیک UI)؛ انکرِ پول و نرخ اکتسکی از طریق بلوک census می‌گذرند؛ گیت برگ AcquisitionStats؛ اجرای grow روی بازوی خود نویسنده در مرز چانک. توقف: ‏bump بدون انتظار؛ ‏join فقط در TeardownDevice (زنجیرهٔ پس‌زمینه، قبل از DetachPump)؛ مسیر بستن پنجره قبل از FinalizeRecording بازنشستگی می‌دهد. ماتریس کامل ۱۷ردیفی + جدول در ‏docs/DESIGN_R282AT.md.

| # | Action | Expected |
|---|--------|----------|
| B6 | **بنچ ۱۰دقیقه‌ای پذیرش:** رولینگ 2ch/1M/10ms با پنجرهٔ باز | ‏`tick=` حدود ‎16-20ms‎ (نیمهٔ UI)؛ ‏`tmax=` = تیک خود worker؛ ‏duty ≤ ~0.6؛ ‏pull ≥ 900k/ch؛ ‏lag مقید؛ ‏fps ≥ 50؛ ‏yld/boxs/lock=0 |
| B7 | **دیوار 2ms:** 2ch/1M/2ms چند دقیقه | pull med ≥ ~1.8M (بدهی بازپرداخت می‌شود — کارتری worker)؛ دیگر دیوار UI نیست |
| B8 | **ماتریس توقف:** ‏Run/Stop، ‏Single، ‏Stop→Run سریع، ‏Single وسط ران، ‏تعویض مُد/حالت، ‏OnClear، ‏Open، ‏بستن پنجره (رکورد فعال)، ‏رکورد شروع/توقف، ‏s/div و تعویض مُد و show/hide وسط ران، ‏AUTO | بدون کرش/هنگ/دادهٔ دوچندان؛ فایل رکورد سالم؛ پنجرهٔ فریز Single = همان pull= آخر؛ اپ بعد از بستن می‌میرد (نخ background) |
| B9 | رگرسیون‌ها: مثل B5 + انکر رندر بین پول‌ها (پیوستگی) | موج رولینگ پیوسته («بریده بریده» برنگردد)؛ کرسرها/کوزورها مثل قبل |

**R282at-B2 — شیفت به عقب زیر 200ms/div (حکم بنچ ۱۹۶خطی شما):** قانون ساب‌تیک برعکس شد — axis از سمت pull با ساعت دیوار **جلو** می‌رود (سقف = فرود بعدی)، تازه‌ترین نمونه هنگام pull دقیقاً **روی لبهٔ راست** می‌نشیند و نوار پیش‌رو نیم‌خالی صادقانه است (هیچ داده‌ای پنهان نمی‌شود). شواهد محکوم‌کننده: ‏xq در بنچ شما ‏`-465..-16ms` در 200µs/div و ‏`-132..-1ms` حتی در 200ms/div؛ بنچ پیش-B در هر ۳۹۳ خط به لبه بست (‏max≥0). جزئیات + جدول در ‏docs/DESIGN_R282AT.md بخش B2.

| # | Action | Expected |
|---|--------|----------|
| B10 | **جاروی timebase:** از 200µs تا 2s/div در حال رولینگ، در هر پله چند ثانیه | در **هر** پله تازه‌ترین داده هنگام هر pull روی لبهٔ راست می‌نشیند (شیفت به عقب در هیچ پله‌ای برنگردد)؛ census: ‏`xq=` مثبت یا صفر (نوار خالی صادق ≤ ~20ms)؛ در پله‌های خیلی کوچک نوار خالی دیده می‌شود اما سیگنال هرگز پشت لبه پنهان نیست |

**R282at-B3 — راند خواندنی‌ها + کالبد کرش سوم (بنچ ۶۴خطی):** شیفت باقی‌مانده = گپ‌های رندر، و سوخت اصلی گپ‌ها در پنجره‌های بزرگ خودِ خواندنی‌ها بود: ‏`MeterWindow` در هر refresh پنجرهٔ دیدنی را ۳-۴ بار از ring کپی می‌کرد (۱۲-۱۶MB هر 66ms در پنجرهٔ 5s = ~200MB/s جاروی LOH → ‏`gen2=2/s`، ‏`rmax` تا 161ms، ‏fps 11-21). ترمیم: یک پنجرهٔ memo‌شده به‌ازای هر کانال در هر refresh + حذف کپی زائد گیتِ کل-پنجره + throttle تطبیقی (‏due = max(66, 3× آخرین خواند)) — مقادیر یکسان، کَدنس صادق. کرش سوم هم پین شد: وسط ران سالم، ۱۳ ثانیه بعد از آخرین چرخش knob (بدون امضای churn سریع) — شکار همچنان راند native-render.

| # | Action | Expected |
|---|--------|----------|
| B11 | **پنجرهٔ 5s/2s با 2ch/100k چند دقیقه** | ‏`rmax=` تک‌رقمی ms؛ ‏`gen2` ≤ 1/s؛ ‏`fps` ≥ 35؛ ‏`tick=` ≤ 40ms؛ کَدنس خواندنی زیر بار خودش عقب می‌نشیند (مقادیر DMM/stats مثل قبل) |
| B12 | **جاروی timebase مثل B10** | xq مثبت/صفر در همهٔ پله‌ها؛ min مقید به fmax (نوار خالی صادق) |
| B13 | **کرش‌واچ:** هر مرگ — دنبالهٔ لاگ را کامل نگه دار | آناتومی (آخرین خطوط + فاصله از آخرین knob) → فایل FEEE؛ بدون حدس علت |

**R282at-B4 — قانون پنجره (حکم سه‌ایجنت روی بنچ ۱۳۴خطی):** فلیپ B2 اجازه می‌داد viewport تا یک فاصلهٔ pull (~17ms) از لبهٔ داده **جلوتر** برود → نوار خالی = ‏17ms/W: ‏۸۹٪ پنجره در W=2ms، ‏۰.۸۵٪ در W=2s — دقیقاً مرز ۲۰۰ms شما. «فشرده» هم معلول همین بود (عقب‌نشینی به پنجره‌های بزرگ). سقف جدید: ‏advance ≤ W/8. و بودجهٔ fold اصلاً decimate نمی‌کرد (‏ser=209.6k نقطه/کانال، ‏dmax تا 286ms) — سقف صفحه: 8192 باکت (قانون R71 دست‌نخورده).

| # | Action | Expected |
|---|--------|----------|
| B14 | **جاروی timebase از 200µs تا 2s/div (2ch، ران‌های کوتاه در هر پله)** | سیگنال در **همهٔ** پله‌ها دیده می‌شود؛ تازه‌ترین نمونه روی/چسبیده به لبهٔ راست؛ census: ‏`adv=` ≤ W/8 و ≤ ~17ms؛ ‏`ser` ≤ 16.4k pts/ch در همهٔ پنجره‌ها؛ ‏`dmax` در win=1s بسیار زیر 286ms؛ ‏`fps` ≥ 35 در win=1s |

**R282ap → R282aq (رژیم GC آنالیزر — بخش ۲ِ راند ‎>1M‎: مالیات FFT از ریشه):** کشف فاز صفر: محاسبهٔ FFT از R71 روی worker می‌دوید — مالیات ‎621k در برابر 994k‎ محاسبه-on-UI نبود؛ تندباد Gen2/LOH از تخصیص‌های چند‌مگابایتیِ هر فریم بود (تشخیصِ خودِ کامنت‌های R258/R282j). سرشماری دقیق (بلوک N، فریم زندهٔ بدون ماسک، قبل): ‏windowed N + کلونِ re N + im N + خروجی F/A/D نتیجه ‎1.5N‎ + چهار کپی ‎N/2+1‎ ادیتور ‎2N‎ + کلون originalDb ‎0.5N‎ + **اندازه‌گیریِ تکراریِ m** ‎1.5N‎ = ‏8.5N‎ دابل = ‏8.9 MB‎ در بلوک 131072 — هر فریم، همه LOH. **چهار کشتار، همهٔ خروجی‌ها بیت‌به‌بیت یکسان:** (۱) **اندازه‌گیری تکراری مرد** — کامنتِ R258 قول «the worker measures once» داده بود ولی مسیر بدون ماسک همان re/im را دوباره از طریق MeasureFromSpectrum می‌سنجید (یک پاس متریک کامل دومی + ‏3×N/2+1‎ آرایهٔ تازه، برای نتیجه‌ای هم‌ارز آنچه Analyze برگردانده بود)؛ حالا ‏m = result‎؛ (۲) **کلونِ مرده مرد** — فریمِ پنجره‌شده به re کلون می‌شد و دیگر هرگز خوانده نمی‌شد؛ حالا re خودِ آن است؛ (۳) **کَشِ کرنل** — Apply برای هر نمونه Value را بازمحاسبه می‌کرد (زیر Kaiser: یک سری کامل Bessel I0 به‌ازای هر نمونه!)؛ کرنل کش می‌شود، خودِ Value می‌سازدش (بیت‌به‌بیت یکسان با ساخت)، کلید = مقادیر مؤثر پارامتریک (‏wp تهی = ‏8.6/0.5‎، همان پیش‌فرض‌های ParametricValue)، lock-guarded، ‏MRU-6‎؛ (۴) **ctor قرضی** — ادیتورِ زنده اریجینال‌هایش را از فریم قرض می‌گیرد (فقط‌خواندنی به قانونِ خود ادیتور)؛ دو کپی ‎N/2+1‎ در هر فریم می‌میرند. بعد: ‏5.0N = 5.2 MB‎ در 131072 (‏**−41%**‎) + یک پاس متریک کامل و همهٔ توابع ویژهٔ هر-نمونه از هر فریم حذف شد.

| # | Action | Expected |
|---|--------|----------|
| 0 | Pull → Clean → Rebuild → کنسول | بیلد پاک؛ `Failed: 0` — **2860/0** (هیچ نتیجهٔ عددی عوض نشد — راند بیت‌به‌بیت هم‌ارز است) |
| 1 | **آزمون مالیات:** ‏2ch/1000k‎ رولینگ؛ ۲-۳ دقیقه بدون پنجرهٔ FFT (census ها را بشمار)؛ بعد همان ران با پنجرهٔ FFT باز روی CH1 (بلوک پیش‌فرض) | میانهٔ ‏pull=‎ با FFT باز باید از ‎~621k‎ به سمت بی‌FFT (‏~994k‎) بالا برود؛ ‏gen2=/s‎ در census باید پایین بماند — اینجا اثر راند دیده می‌شود |
| 2 | **بلوک بزرگ:** Live با بلوک ‎131072‎، ۵+ دقیقه، اسکوپ رولینگ | بدون فریز UI در فریم‌های آنالیزر؛ ‏gen2=‎ پایدار پایین (قبلاً تندباد LOH هر فریم ‎8.9MB‎ بود، حالا ‎5.2MB‎) |
| 3 | **هم‌ارزی کرنل:** پنجره را روی Kaiser بگذار، Live؛ اعداد chips (فرفع/هارمونیک/ENOB) را با همان سیگنال قبل/بعد راند مقایسه کن | اعداد یکسان تا آخرین رقم نمایش — کش بیت‌به‌بیت هم‌ارز است |
| 4 | **رگرسیون‌های ادیتور:** ادیت + Undo/Reset؛ ماسک زنده (trace نارنجی + پنل diff)؛ Analyze فایل | همه مثل قبل — مسیر ماسک همان MeasureFromSpectrum ادیت‌شده را می‌سنجد، قرض‌گیری اریجینال‌ها فقط‌خواندنی است |
| 5 | ردیف‌های باز: راند حافظهٔ مگا (segmentation + خام 2B + نگهداری یک‌طرفهٔ Re/Im نتیجه) — کفِ باقی‌مانده ‎5N‎ ساختار نتیجه است و در آن راند بازطراحی می‌شود | — |

**R282ao → R282ap (راند شفای stuck — بخش ۱ِ راند ‎>1M‎: قاتلِ ران مرگ پیدا و رفع شد):** سازوکار، همان چیزی بود که R282an از بنچ ۶۳.۶ثانیه‌ای پین کرده بود و بنچ مرگِ ۴۴۳خطی زنده‌اش را دید: قانون skew-shrinkِ ‏R282ag دستورِ want را کوچک می‌کند (‏skew 3.7k روی اسلایس 4096 → ‏want=396‎)، pullِ **تمیزِ** همان ۳۹۶ برمی‌گردد، ولی گاردِ R282ac آن را با **اسلایس کامل** مقایسه می‌کرد → «partial مشکوک» → break کل روتاسیون — **قبل از bookkeeping** — و bookkeeping تنها چیزی بود که skew را شفا می‌داد. نتیجه: stuck خودش را تغذیه می‌کرد؛ در ران مرگ از ‏t=252‎ (بدون هیچ اکشنِ لاگ‌شده) درین به ‎26k/ch = 2.6%‎ سیم افتاد، ‏stuck=1‎ برای ۵۵ census پیوسته ایستاد و بدهی ‎+0.95 s/s‎ تا پلهٔ 2GiB رفت. **قانون این راند:** (۱) هر دو گارد اسمِ **want** را می‌گویند — pullِ کاملِ wantِ کوچک‌شده CLEAN است نه partial؛ (۲) breakِ دفاعی (اگر «غیرممکن» روزی شلیک شود) اول دادهٔ خارج‌شده از رینگ را process و count می‌کند بعد می‌شکند — دیگر هیچ نمونهٔ pull‌شده‌ای بی‌حساب نمی‌میرد؛ (۳) شروع و شفای هر قسمت stuck خودش را در لاگ نام‌گذاری می‌کند، یک‌بار در هر قسمت، با عددهایی که census فقط خلاصه‌اش می‌کند (قانون دائمی R282ag: هر پارامتر مشکوک در لاگ). قوانین دست‌نخورده: skew-shrink، لجر lockstep، box، نردبان رشد R282g، چترهای خشکی.

| # | Action | Expected |
|---|--------|----------|
| 0 | Pull → Clean → Rebuild → کنسول | بیلد پاک؛ `Failed: 0` — **2860/0** (هیچ ردیف کنسولی تکان نخورد) |
| 1 | **بازتولید stuck نباید:** ‏2ch/1000k‎ رولینگ + پنجرهٔ FFT باز؛ ۵+ دقیقه؛ بین راه پنجره‌ها را drag/resize کن (box cut بین sibling های lockstep را اجبار کن) | ‏stuck=‎ هرگز پایدار نمی‌ماند — اگر قسمتی شروع شود، لاگ فوراً `Drain stuck episode — CHx holds … buffered but pulled nothing (pulled=…, lockstep min=…).` می‌گوید و بعد از چند تیک `Drain stuck healed — CHx … tick(s); the round moves again.`؛ ‏pull=‎ برمی‌گردد به ‎~950k+‎ |
| 2 | **هم‌گرایی skew:** همان ران؛ ‏lock=‎ در census را بپا | بعد از هر box cut، ‏lock=‎ ظرف چند روتاسیون به ۰ برمی‌گردد (قبلاً برای همیشه می‌ایستاد — بنچ مرگ: ۵۵ census) |
| 3 | **ران طولانی بدون FFT:** ‏2ch/1000k‎ بدون پنجرهٔ FFT، ۱۰+ دقیقه | ‏buf=‎ تقریباً صاف، ‏lag=‎ ~ثابت، نردبان رشد فعال نمی‌شود — درین پایدار است |
| 4 | **رگرسیون‌ها:** rolling و triggered و Single مثل Run→Stop؛ ناوبری بین پنجره‌ها حین ران | فریز-بر-ناوگیری ممنوع؛ تریگر دست‌نخورده؛ رفتار قبلی |
| 5 | ردیف‌های باز: راند بعدی = رژیم GC آنالیزر (کشف این راند: محاسبه از R71 روی worker است؛ مالیات FFT = تندباد GC تخصیص‌های چند‌MB هر فریم طبق کامنت‌های خود R258/R282j)؛ بعد از آن راند حافظه (segmentation + خام 2B) | — |

**R282an → R282ao (راند کالبدشکافیِ کرشِ حافظه — لاگ ۴۴۳خطیِ خودت ۱۳:۲۲-۱۳:۳۲: رانِ مرگ ‏2ch/1000k‎ با FFT از ‎13:27:37‎ تا ‎13:32:49‎ دوید؛ ‏buf‎ از ‎494k/ch‎ تا ‎133.55M/ch‎ رفت و برنامه با ‏`OutOfMemoryException: Array dimensions exceeded supported range`‎ روی نخِ پمپ مرد):** **دیوار دقیقاً محاسبه شد:** staging هر کانال یک ‏`double[]`‎ تخت با نردبان رشدِ دوبرابری است (‏1M→2M→…→128Mi‎)؛ آخرین census در ‎13:32:48.361‎ گفت ‏buf=133.55M‎ = ‎99.5%‎ ظرفیت ‎134,217,728‎؛ پلهٔ بعدی ‏268,435,456×8B = 2,147,483,648B = دقیقاً 2GiB‎ در **یک** شیء — سقف آرایهٔ تکیِ ‏.NET Framework 4.7.2‎ (بدون ‏gcAllowVeryLargeObjects‎) — در حالی که ‎31.9GB RAM‎ آزاد بود. **دیوار حافظه نیست؛ دیوارِ «یک آرایه» است.** **زنجیرهٔ مقصر (هر سه نرم‌افزاری):** (۱) مالیات FFT — ‏pull میانه ‎968k→709k/ch‎ در ران اول و ‎621k/ch‎ در ران مرگ — بدهی ‎+0.39s/s‎ تا ‎72s‎؛ (۲) برخورد ‎R282ag×R282ac‎ در ‏t=252‎ **بدون هیچ اکشنِ لاگ‌شده** — ‏pull به ‎26k/ch‎ (‏2.6%‎ سیم) سقوط کرد، ‏stuck=1‎ ایستاد و بدهی ‎+0.95s/s‎ شد؛ (۳) قانون no-drop خودت (‏R282g‎) همه را در RAM نگه داشت تا پلهٔ ۲GiB. بستن FFT در ‏t=183‎ درین را به ‎994k/ch‎ برگرداند و بدهی صاف شد — اما هرگز پس داده نشد. **سیم تا آخرین ثانیه بی‌گناه بود:** ‏rx 3.75-4.21 MB/s‎ پیوسته، ‏ovf=0‎ در هر ۲۶۵ census، فینال ران اول ‏produced=sent=78,939,726/dropped=0‎ (‏0.9%‎ افت در مسیر). **قانون این راند (فقط لاگ، هیچ قانون جریانی دست نخورد):** هر پلهٔ رشدِ staging خودش را در لاگ نام‌گذاری می‌کند — ‏`Stream pump — staging grew: … -> … samples/ch (undrained …; ceiling-dropped …; R282g).`‎ — روی نخِ پمپ و بیرون از gate؛ مرگ در پلهٔ رشد دیگر استنتاج‌نیاز نیست: آخرین پلهٔ لاگ‌شده + خط ‏terminating‎ = تخصیصِ قاتل با نام (هم‌خانوادهٔ crash-fenceِ R282an). لاگ ۶۱۸خطیِ راند قبل در ‏`docs/logs/bench-2026-10-06-r282an-618lines.log`‎ حفظ شد (قرارداد تازه: بنچِ جایگزیده حفظ می‌شود، هرگز گم نمی‌شود).

| # | Action | Expected |
|---|--------|----------|
| 0 | Pull → Clean → Rebuild → کنسول | بیلد پاک؛ `Failed: 0` — **2860/0** (راند فقط یک خط لاگِ رشد افزود) |
| 1 | **نردبان:** ران ‏2ch/1000k‎ با پنجرهٔ FFT باز؛ ~۳۰-۶۰s بگذار بدهی رشد کند | هر پلهٔ رشدِ staging یک خط: `Stream pump — staging grew: 1,048,576 -> 2,097,152 samples/ch (undrained …; ceiling-dropped 0; R282g).` — پله‌ها ‎1M→2M→4M→…‎؛ هیچ پله‌ای بی‌نام نمی‌ماند |
| 2 | **بازتولید مرگ:** همان کانفیگ را رها کن تا بمیرد (~۶ دقیقه با FFT از صفر؛ ~۲.۵ دقیقه از لحظهٔ stuck) | اگر مرد: آخرین پلهٔ لاگ‌شده باید ‎`-> 134,217,728`‎ باشد و بلافاصله خط ‏terminating‎ — یعنی پلهٔ ۲GiB قاتل بود؛ گزارش کن آخرین پله و ثانیهٔ مرگ |
| 3 | **بدون FFT:** همان ‏2ch/1000k‎ بدون پنجرهٔ FFT، ۵ دقیقه | ‏buf‎ تقریباً صاف (درین ~99% سیم)، نردبان رشد نمی‌کند — جداکننده، مالیات FFT است |
| 4 | **MINMAX ÷4:** ‏XFER‎ را ‎MINMAX ÷4‎ کن؛ بعد ‏2ch/1200k‎ و ‏3ch/1000k‎ | هر دو باید پذیرفته و روان شوند (سیم ‎0.6M/0.75M‎ ≪ ‏2.0M‎) — جواب «چرا ۳ کانال با ۱ مگا نمی‌شود»: در RAW سقفِ فرستندهٔ خود برد است، نه اترنت |
| 5 | ردیف‌های باز: راند ‎>1M‎ (برخورد ‏stuck‎ + مالیات FFT + heal) و راند حافظهٔ مگا (segmentation + ذخیرهٔ خام ‎2B‎ + ‏gcAllowVeryLargeObjects‎) — هر دو با هدفِ پین‌شده در کد | — |

**R282am → R282an (راند کالبدشکافیِ کرش — لاگ ۶۱۸خطیِ خودت ۱۲:۱۸-۱۲:۳۴: رانِ تک‌کانالهٔ ‎~1.9M‎ در ‎12:24:07‎ شروع شد و پروسه به‌طور بومی مرد؛ بین خط pump و ری‌استارتِ ‎12:24:41‎ لاگ **خالی** است — نه census، نه finals، نه exit):** **کرش (FatalExecutionEngineError ‎0xc0000005‎ در همان ‏`DataAvailable`‎ dispatch که در دیباگر دیدی):** مسیر گناهکار (‏UDP → ‏`Feed`‎ → ‏`EmitFrame`‎ → dispatch) **۱۰۰٪ کد managed** است — هیچ ‏unsafe/Marshal‎‌ای در Transport نیست؛ یک FEEE آنجا یعنی خرابیِ heap در جای دیگری زاده شده (تنها native همیشه‌روشنِ پروسه موتور GPU سایی‌چارت است) و در پرکارترین نقطهٔ تخصیص (~2700 فریم/ثانیه در 1.9M) روی سطح آمده. **احتمالی است، نه ساختاری:** در همان سشن ‎1.702M‎ (6.6s) و ‎1.805M‎ (2.1s) بعد از ری‌استارت تمیز دویدند و بنچ قبلی ‎1.905M×98s‎ سالم بود. **ردِ ‎0x03‎ در ‎12:25:15‎:** سایهٔ کرش است — برد تا وقتی هاست مرده بود در جلسهٔ قبلی گیر کرده بود؛ ‏STOP‎ کورِ ‏Open‎ فقط ‏150ms×1‎ صبر دارد و تایم‌اوتش قورت داده می‌شود؛ ‏~8‎ ثانیه بعد خودش جا افتاد و همان کانفیگ (‏1ch/1600k‎) دوید. **کندی با FFT (سؤال مکررت):** در ‎2ch/1000k‎ درینِ نمایش دقیقاً روی سقفش است (‏pull میانه ‎981k/ch‎، ‏tick فقط 6-13 بار/ثانیه می‌گیرد)؛ با FFT باز ‏pull میانه ‎763k‎ می‌شود (‏**-22%**) و ‏lag با ‎+0.26s/s‎ تا ‎36s‎ می‌رود؛ بعد از بستن FFT فقط توقفِ رشد (‏-0.05s/s‎) — بدهی هیچ‌وقت پس داده نمی‌شود؛ بعد از زوم به پنجرهٔ µs، برخوردِ ‏lockstep-skew‎ × گاردِ pull-جزئی ‏pull‎ را به ‎20k‎ انداخت و ‏lag تا ‎63.6s‎ / ‏buf تا ‎63.63M‎ رفت (قانون no-drop خودت: داده حفظ شد، حافظه رشد کرد). **پاکتِ مگا (جواب «تا کجا می‌توانیم مانور دهیم»):** سیم (سخت‌افزار) — تک‌کاناله تا ‎1.805M‎ اثبات‌شده با ۰ گپ؛ دوکاناله تا ‎~1000k/ch‎ (‏992k/980k‎ تمیز؛ ‏1000k‎ با ‎0.8%‎ افت)؛ بودجهٔ فرستنده ‎2.0M‎ مقدار/ثانیه و سقف پنجره ‎2.0M‎. نمایش (نرم‌افزار) — دیوار درین ماشین تو ‎~1.0-1.25M/s‎ است: ‏1ch/1000k‎ آخرین پلهٔ بدون‌لگ (‏lag 0.1-0.2s‎)، از ‎1200k‎ به بالا لگ روبه‌رشد. **نتیجه: در مرتبهٔ مگا، سخت‌افزارِ سیم تا ~1.8M تک‌کاناله اجازه می‌دهد؛ مانع اصلی نرم‌افزاری است (کرش + درین + مالیات FFT) — راند بعدی ‎>1M‎ صاحب همهٔ این‌هاست و برخورد ‏R282ag×R282ac‎ (شکستِ پاسِ منصفانه روی pullِ کوتاهِ تمیز) با عدد پین شد.** **قانون این راند (فقط لاگ، هیچ قانون جریانی دست نخورد):** هر شروعِ ران کل کانفیگش را در ثانیهٔ صفر در لاگ می‌گذارد — ‎`Run start (rolling/triggered): N ch · dial … · grid … adc=… · win … · mirror … · fifo … · budget …/tick`‎ — کرشِ ثانیهٔ صفر دیگر هرگز رانِ بی‌شواهد نیست (هم‌خانوادهٔ crash-fenceِ R282aj).

| # | Action | Expected |
|---|--------|----------|
| 0 | Pull → Clean → Rebuild → کنسول | بیلد پاک؛ `Failed: 0` — **2860/0** (راند فقط یک خط لاگ افزود) |
| 1 | **خط شروع:** یک ران ساده (هر مود) | خط جدید ‎`Run start (rolling/triggered): … ch · dial … · grid … adc=…b/…c/… · win … · mirror …S/ch · fifo …pts · budget …/tick`‎ در همان ثانیهٔ اول — قبل از اولین census |
| 2 | **بازتولید کرش:** تک‌کاناله، دایل ‎1.9M‎ → Run (‏۲-۳ بار) | اگر کرش تکرار شد: خط ‏Run start‎ کانفیگ را لو می‌دهد حتی اگر census هرگز نیاید (‏+ بگو در ثانیهٔ چند مرد)؛ اگر تکرار نشد: احتمالی بود — گزارشش کن |
| 3 | **bisکت رندرر:** Settings → رندر نرم‌افزاری روشن → همان ‎1.9M‎ | کرش فقط با GPU = موتور GPU سایی‌چارت محکوم؛ کرش در هر دو حالت = عمیق‌تر (CLR/تخصیص) — هر دو نتیجه را گزارش کن |
| 4 | **سایهٔ ‎0x03‎:** بعد از هر کرشِ میانِ ران، تا ‎~10s‎ بعد Run بزن | ممکن است ‎`START refused: status 0x03`‎ ببینی (جلسهٔ يتیم؛ ‏STOP‎ کور ‎150ms‎ صبر دارد) — چند ثانیه بعد خودش جا می‌افتد؛ باگ جدید نیست |
| 5 | **پاکتِ مگا:** ‏1ch‎ در ‎1000k/1200k/1404k‎ هرکدام ‎30s‎ | ‏1000k‎: ‏lag 0.1-0.2s‎ (تمیز)؛ ‏1200k/1404k‎: ‏lag روبه‌رشد — دیوار درین ‎~1.0-1.25M/s‎ روی ماشین تو |
| 6 | **مالیات FFT:** ‏2ch/1000k‎ با پنجرهٔ FFT باز ‎60s‎ | ‏pull میانه ‎~760k/ch‎ در برابر ‎~980k‎ بدون FFT (‏-22%‎)، ‏lag ~+0.26s/s‎ — عددهای راند ‏>1M‎ |
| 7 | ردیف‌های باز: کارت R282am ردیف ۲ (‏MINMAX ÷4‎) + ردیف ۳ (‏1.9M‎ = ردیف ۲ همین کارت) + راند درین ‎>1M‎ (هدف پین‌شده: برخورد ‏R282ag×R282ac‎ در پاسِ منصفانه + بدهیِ هرگز-پس-داده‌نشده + مالیات FFT) | همان انتظارات |







| # | Action | Expected |
|---|--------|----------|
| 0 | Pull → Clean → Rebuild → کنسول | بیلد پاک؛ `Failed: 0` — **2833/0** (۸ ردیف R282h) |
| 1 | **اسکرول Measurement:** پنل باریک؛ تب Measurements را باز کن | جدول بالا (CH·Samples·Vpp·…) ستون‌هایش به‌هم‌چسبیده و بدون اسکرول افقی؛ فقط بلوک DeepMeasure پایین اسکرول افقی دارد |
| 2 | **Y dB:** پنل FFT، ران زنده؛ Y dB را ‎-100..-20‎ بگذار و Set Y | محور dB همان لحظه می‌رود و **در هر رفرش زنده همان‌جا می‌ماند**؛ ±/▲▼ تولبار هم حالا hold می‌گیرد؛ fit تولبار آن را برمی‌گرداند به داده |
| 3 | **بتا (سند):** چیپ **Kaiser** را انتخاب کن؛ ران زنده؛ β را ۵ و بعد ۱۴ کن | هر تغییر از فریم بعد اعمال می‌شود: دامنهٔ نشت (skirt) دور قله با β=۱۴ محسوب پایین‌تر؛ قلهٔ خودش جابه‌جا نمی‌شود. **توجه: با چیپ غیر Kaiser جعبهٔ β خاکستری است — بی‌اثر بودنش حالا دیده می‌شود** |
| 4 | **آلفا (سند):** Hold = **Exponential hold α**؛ ران زنده؛ α را 0.1 و بعد 0.9 کن | trace حالا واقعاً میانگین است: α=0.1 نرم و باحافظه، α=0.9 تقریباً فریمِ خام؛ تغییر وسط ران بلافاصله دیده می‌شود (قبلاً مرده بود) |
| 5 | **اوورویو FFT:** تیک Overview — spectrum و — waveform را روشن کن و ران زنده نگه دار | **بدون هیچ تاگلی**، envelope هر فریم تازه را دنبال می‌کند (قبلاً فقط با خاموش/روشن به‌روز می‌شد) |
| 6 | **STFT تیک زنده:** ران live؛ وسط ران Remove-DC را بزن/بردار | همان لحظه (فریم بعد) ردیف DC آبشار عوض می‌شود — دیگر لازم نیست استاپ کنی؛ floor و ceiling هم وسط ران قابل تغییرند |
| 7 | **STFT سند تیک:** سیگنال 50Hz با آفست DC؛ تیک را دو حالت کن با ceiling ثابت (مثلاً -20) | با سقف ثابت، دو حالت تیک قابل مقایسه‌اند: بدون تیک ردیف DC روشن، با تیک ساکت — اگر خط کمرنگ نزدیک صفر با تیک ماند، عکسش را بفرست (انرژی واقعی LF است، نه باگ) |
| 8 | **چارت اسلایس STFT:** باز کن | دیگر دکمهٔ ناوبری (فیت/±/عقب-جلو) روی آن نیست — اسلایس از هیتمپ دنبال می‌شود |

| # | Action | Expected |
|---|--------|----------|
| 0 | Pull → Clean → Rebuild → کنسول | بیلد پاک؛ `Failed: 0` — **2825/0** |
| 1 | **زلزله:** رولینگ 10kS/s دو-کاناله، چند ثانیه؛ یک خط census از ثانیهٔ سالم را بفرست | ‎`xq=-16..0ms`‎ (باریکهٔ باریک، حداکثر یک کوانتوم)؛ دیگر شش کوانتای فریز+پرش نیست؛ کرسر آبی (اگر روشن باشد) هم‌حرکت محور — دیگر جدا نمی‌شوند |
| 2 | **بدون‌ریزش:** 1MS/s تک‌کاناله، ~30 ثانیه نگاه، بعد Stop | خط توقف **دیگر «overflow-dropped» نمی‌گوید**؛ ‎ovf=0‎ در census؛ بدهی در ‎buf=‎ دیده می‌شود (رشد stage) — تأخیر نمایش بله، ریختن نه |
| 3 | **SUM:** XFER=SUM، K=÷4، 10kS/s، Run | چارت **زنده و پُر** (میانگین هر پنجره)؛ hint: «SUM: the trace draws each window's MEAN…»؛ census: ‎`Sigma=<i32 خام>(#<تعداد>)`‎ |
| 4 | **پنل‌های متر در رولینگ:** همان ران، پنل DMM و Statistics (CH·n·mean·min·max·sigma·RMS) را نگاه کن | مقادیر **زنده** (پنجرهٔ دم رینگ)؛ برچسب ‎`gate window (full capture)`‎ تا وقتی کرسر A/B معتبر گذاشته شده |
| 5 | **پنل‌ها در trg:** حالت Triggered، ران، پنل‌ها + فرکانس CH2 | فیلدها پر می‌شوند؛ **فرکانس CH2 ≠ 0** (گیت degenerate مرد) |
| 6 | **گیت کرسر:** کرسر A/B را روی بازه‌ای بینداز؛ پنل‌ها را دوباره نگاه کن | گیت همان بازهٔ کرسر می‌شود (‎`gate a..b s`‎ بدون برچسب full-window)؛ اعداد فقط همان بازه |
| 7 | **چیدمان:** عرض پنل چپ را کم کن؛ دایل Rate، ردیف XFER، لاگر DMM، تب Measurements | مانتیس پهن و پلکانی فشرده؛ XFER زیر Run/Single با جداکننده؛ Start لاگر DMM در همان نما؛ MeasurementGrid با اسکرول افقی کامل دیده می‌شود |
| 8 | **اگر ران trg دوباره بدون رفرش پر نشد:** ثانیهٔ گیرکرده یک خط census + اینکه مارک‌های تریگرِ کپچرهای اول آمدند یا نه را بفرست | این دو عدد ریشهٔ refresh-dance را تعیین می‌کند (coalescing نمایش vs اینولیدیشن SciChart vs اشباع UI) |

**What changed, in one breath:** بنچ خودت چهار چیز گفت و همه را گرفتیم. (۱) **کندی موتور سخت‌افزاری — حق با تو بود:** موتور، بکند مرجعِ O(N²) را هاردکد کرده بود و مسیر سریع فقط یک کامنتِ وعده‌دار بود! حالا `FFTA_BACKEND_NATIVE_FAST` انتخاب می‌شود — با `FFTA_USE_CMSIS_DSP` بیلد تو روی `arm_rfft_fast` سوار می‌شود (~µs در N=4096، بنچ خودت)، اسکرچ 2N و استیت CMSIS سیم‌کشی شد، و گزینهٔ DTCM یک قانونِ بیلد است (`ENF_FFT_ARENA_DTCM` + خطای کامپایل بالای LOG2>12 — در 4096: ‏64K آرنا + 32K اسکرچ ≈ 97K از 128K). همان باتری پاریتی حالا روی **هر دو بکند** اجرا می‌شود (روی host خودم CMSIS-DSP کامپایل شد — هر دو سبز). (۲) **کنسول سیم (خواستهٔ خودت):** لینک UDP اسکوپ حالا در همین کنسول سریال برنامه چاپ می‌شود — با **رنگ خودش** (WIRE، بنفش)؛ سریالِ اصلی و سیمِ اسکوپ دو واحد مجزا. یک خط نام‌دار به ازای هر دیتاگرام (`RX ENFS sid=1 dseq=N · … B · ch: D2[512] FC[47]`) و هر فرمان TX؛ فقط وقتی تیک خورده (هزینه = یک null-check)، با سقف 512 خط و اسم‌بردنِ رد‌شده‌ها؛ حتی با COM بسته. (۳) **CRC:** قانون پرتابل جدولی شد (بیت‌دقیق، اثبات‌شده روی 0x4B37/0xFDA9) و `ENF_CRC_HW` واحد سخت‌افزاری‌ات را سوار می‌کند — با **خودآزمایی بوت روی دو وکتور** و fallback نرم‌افزاری: کانفیگ اشتباه سایلیکن هرگز سیم را خراب نمی‌کند. (۴) **پاسخ‌های صادقانه:** گپ ENOB تو (نرم 8.2 / سخت 7.7) دقیقاً دلتای تعریفیِ مستند است (‏2.7dB/6.02=0.45bit — در پانویز پنل با عدد خودت)؛ **SFDR** حالا در بلوک QUALITY نرم‌افزار هم هست (از R241 محاسبه می‌شد، پنل نشانش نمی‌داد)؛ و شکِ «آیا تنظیمات اعمال می‌شود؟» با کلام خود بورد جواب می‌خورد: استاتوس پنل پاریتی کانفیگ **echo شدهٔ بورد** را چاپ می‌کند (`board: 10 kS/s · 10-bit · 8.5 c · CH1`). **انتظار کنسول: 2815/0** (+۱ ردیف wire-tap). ردیف‌های باز R280/R278 (۲ به بعد) عیناً پایین‌اند.

**Verdicts so far (بنچ 2026-10-04، پنل پاریتی زنده):** ردیف ۴ ✓ — SFDR نرم‌افزار **56.5 dB** (ردیف جدید QUALITY) در برابر سخت‌افزار 57.29 · ردیف ۵ ✓ — `board: 10 kS/s · 12-bit` از زبان خود بورد (echo) · ردیف ۲ اعداد ✓ — f0 ‏49.976/50.000 · ENOB ‏7.67/8.12 = دلتای **0.450 bit** در برابر قانون مستند 0.449 · SNR −2.44dB · THD توافق ۹۶٪ · RMS ‏1.9417V = sqrt(1.692²+A1²/2) دقیق (پدستال mid-rail سیم یونی‌پلار). حکم: پاریتی سالم؛ دلتاها تعریفی‌اند. باز: ردیف ۱ (کنسول 2815/0) · ردیف ۳ (کنسول سیم) · سرعت موتور (اگر فلش هنوز R280 است، ری‌فلش R281) · ردیف ۷ (سه‌عددی math).

| # | Action | Expected |
|---|--------|----------|
| 0 | Pull → Clean → Rebuild. **بیلد پیش‌فرض R281 بدون هیچ define جدیدی جا می‌شود** (سقف 8192؛ ‏RAM_D1 ≈ 77%). دستور العمل سرعت (پیشنهادی، همان بنچ خودت): defineهای خودت (`FFTA_USE_CMSIS_DSP`، `FFTA_USE_CMSIS_FAST_ATAN2=1`، `FFTA_USE_FAST_F32_ACCUM=1`، `FFTA_ENABLE_STAGE_PROFILING=1`) + `ENF_FFT_ARENA_DTCM` + `ENF_FFT_MAX_LOG2=12` → آرنا+اسکرچ در DTCM (‏96K از 128K؛ بالای 12 خطای کامپایل صریح) و RAM_D1 به ~204K برمی‌گردد. اگر `ENF_CRC_HW` هم تعریف کرده‌ای در بوت `DBG crc:` می‌گوید کدام برنده است. ری‌فلش | بیلد پاک؛ در نقشهٔ حافظه: پنج نماد `_fft_*` یا در 0x2400_xxxx (پیش‌فرض) یا در DTCMRAM (دستور العمل سرعت)؛ RAM_D1 ≤ ~400K |
| 1 | `tests\\run-tests.bat` | `Failed: 0` — انتظار **2815/0** |
| 2 | **سرعت پاریتی (قلب راند):** همان تُن CH1، 10kS/s، Blackman 4096، پنل پاریتی روشن | رویدادها روان و با نرخ پنجره (≈ هر 410ms در 4096@10kS/s)؛ «سنگینی» سیستم رفته؛ اعداد همان قوانین مستند: f0 موافق، A1≈0.67/0.70، SNR −2..3dB، ENOB≈0.45bit پایین‌تر. اگر هنوز کند است: خروجی `FFTA_PrintStageProfile` را بفرست |
| 3 | **کنسول سیم:** حین run بورد، منوی Tools → «ENF wire» را تیک بزن | خطوط بنفش WIRE زنده: `RX ENFS sid=… dseq=… · … B · ch: …` و `TX ENFC SET_FFT_CONFIG seq=…`؛ با COM بسته هم چاپ می‌شود؛ تیک خاموش = سکوت کامل |
| 4 | **SFDR نرم‌افزار:** آنالایزر FFT → بلوک QUALITY | ردیف `SFDR … dB (the largest spur outside the signal's group)` کنار SINAD/ENOBst — مقایسه‌اش با SFDR سخت‌افزار در پنل پاریتی |
| 5 | **تنظیمات اعمال‌شده (شک خودت):** استاتوس پنل پاریتی را نگاه کن | `… · board: 10 kS/s · 10-bit · 8.5 c · CH1` — کلام خود بورد از echo (اگر فلش قدیمی باشد: «(the flash's default — its echo carried no SMP tag)») |
| 6 | **ری‌ران ردیف‌های باز R280:** دیوار 2ms (ردیف ۲) · سه ردِ پنجره (۵) · overflow در لاگ (۶) | همان انتظارات کارت R280 |
| 7 | **مچ rolling MATH — اعداد لازم برای کار بعدی:** فرمول CH1+CH2 در رولینگ 10kS/s؛ سه عدد `math=`/`mspread=` را در **2 و 20 و 200 ms/div** بنویس و بگو در کدام s/div «پریدگی» دیده می‌شود | ساختار: تأخیر ~33ms در 10kS/s (قانون برش R278)؛ اعداد تو ریشه‌ی رند بعدی را می‌دهند — بدون آن‌ها فیکس کور نمی‌زنیم |
| 8 | **بدهی‌های ایستاده (وقتی رسید):** C03 (P0) · buf= در 150k · متن رد 8-bit · اسنیپت R5 · جاروی DAC · FPS §14 | هر کدام با یک عدد/متن |

**Known open, honest list:** ردیف‌های ۸–۱۳ کارت R280 (اگر هنوز نرفته) · مچ rolling MATH (منتظر سه‌عددی ردیف ۷) · C03 (P0) · buf= در 150k · متن رد 8-bit · اسنیپت R5 · جاروی DAC · FPS §14 · chart-offset. فعال‌سازی CI هنوز اختیاری (ردیف ۱۵ کارت R280).

---

## Previous card — R280 (the hardware-parity round: his four-item order — the 2 ms wall, the rolling signal-math mirror, the dead-code audit, and the FFT on the board itself — OPT-IN only; the R279/R278 rows ride along; ~25 minutes)

**What changed, in one breath:** چهار خواستهٔ خودت، همه در یک بیلد. (۱) **دیوار 2ms/div:** ریشه نمونه‌ای بود، نه زمانی — کفِ پنجره ۲۵۶ نمونه بود که در 10kS/s می‌شود 2.56ms/div؛ هر پله از 1µs تا 2ms روی همان پنجرهٔ واحد می‌افتاد و سلکتور زیر 2ms «مرده» به نظر می‌رسید. حالا پنجره sample-faithful است (کف = ۲ نمونه، همان حداقلِ خود موتور تریگر): ‎2ms/div = 200 نمونه، 1ms = 100، 100µs = 10، 20µs = 2؛ زیرِ آن پنجره صادقانه ۲ نمونه می‌ماند و خوانش s/div خودش می‌گوید «(sample-limited: 2 pts …)». (۲) **مچ رولینگِ signal-math:** خودِ trace درست بود — مچِ کرسر بود. آینهٔ readout بسته‌های ANCHOR شدهٔ MATH را بدون توجه به حفره‌ها پشت‌سرهم می‌چید (حلقه فقط contiguous می‌فهمد) → خواندن در xِ اشتباه. حالا حفره حلقه را در x0ِ خودِ بسته ری‌استارت می‌کند: خود بسته دقیق خوانده می‌شود، پیش از حفره «—» صادقانه. (۳) **ممیزی کد مرده:** یافتهٔ اصلی یک dropِ ساکت بود — پارسر C# کلِ خانوادهٔ 0xFC EVENT را Garbage می‌شمرد؛ گزارش‌های overflow برد (حسابداری ضررِ خودِ سیم) در تاریکی می‌مرد! حالا 0x05/47B پارس می‌شود (خورِ پنل پاریتی)، 0x01 با نام شمرده می‌شود (در لاگ سیم اسکوپ می‌آید)، ناشناخته‌ها UnknownEvents. DrawMath بررسی شد — زنده است (dispatch درست: rolling مال tick، استاتیک مال idle/triggered)؛ سه ثابتِ رویداد رزروِ هرگز-emit-نشده مستند شدند. حکم‌ها در `docs/DEAD_CODE_R280.md`. (۴) **FFT روی خود برد (پاریتی، فقط opt-in — چک‌باکس خودت، بدون persistence):** فرمان `0x16 SET_FFT_CONFIG` (تنها فرمانِ مجاز حین استریم — قانون تغییر زندهٔ آنالایزر)، پنج TLV، رویداد نتایج 0xFC/0x05 (47 بایت)، موتور FFTA پشت هوک `fft_poll` پورت (کتابخانه enf بدون FFTA می‌ماند)، پنل زیر همان پنل MEASUREMENTS آنالایزر؛ پنجره‌ها: Rect/Hann/Hamming/Blackman/FlatTop/Kaiser(β8.6)/Gaussian(σ0.4) سوار می‌شوند، **Blackman-Harris با اسم رد می‌شود** (معادل سخت‌افزاری ندارد). فریمور باید **ری‌فلش شود** (باتری جدید 27/27). واگرایی‌های مستند: A1 قانون peak-bin موتور (0.670 روی تُن 0.700) در برابر lobe-fit نرم‌افزار؛ SNR موتور ~2-3dB پایین‌تر (سیگنال = توان تک‌بینِ پیک در برابر جمعِ کل لوب) — هر دو قانونِ تعریفی‌اند، نه خطا؛ f0 باید موافق باشد. **انتظار کنسول: 2814/0** (2800 + ۱۴ ردیف جدید). کنسول اول: **2813/1** — شمارش دقیقاً ۲۸۱۴ ✓ و تک‌FAIL طلاییِ دست‌نویس خودِ راند بود (بایت‌های ck به‌جای چیدمان LEِ سیم — ‏`B6 93` — به‌شکل خام ‏`93 B6` چیده شده بودند؛ فیکس شد) — ری‌رانِ ردیف ۱ انتظار 2814/0. ردیف‌های باز R278/R279 (۲ به بعد) عیناً پایین‌اند.

| # | Action | Expected |
|---|--------|----------|
| 0 | Pull → Clean → Rebuild (این راند کد دارد — C# و فریمور) | بیلد پاک |
| 1 | `tests\\run-tests.bat` | `Failed: 0` — انتظار **2814/0** (بخش‌های جدید: `Transport/ENF protocol (R248)` ردیف‌های R280 و `Transport/ENF device (R248)` ردیف‌های R280) |
| 2 | **دیوار 2ms (خواستهٔ ۱):** مود تریگر (یا رولینگ)، s/div را از 5ms نرم کن: 2 → 1 → 0.5 → 0.1 → 0.02 | محور دنبال می‌کند تا 20µs/div (پنجره = ۲ نمونه)؛ زیر آن خوانش s/div می‌گوید `(sample-limited: 2 pts at …)` و پنجره صادقانه ۲ نمونه می‌ماند — دیگر هیچ پله‌ای «مرده» نیست |
| 3 | **مچ رولینگ signal-math (خواستهٔ ۲):** فرمول MATH در رولینگ، کرسر A/B را روی خط MATH بگذار و همان‌جا که در سینگل عدد می‌خوانی اینجا هم بخوان (چند x مختلف، بالای حفره و روی خود بسته) | اعدادِ سینگل و رولینگ حالا موافق‌اند؛ جای حفره «—» می‌دهد (miss صادقانه)، نه عددِ اشتباه |
| 4 | **پنل پاریتی FFT (خواستهٔ ۴ — برد باید با فریمورِ این راند ری‌فلش شده باشد):** اسیلوسکوپ روی برد در حال اجرا (10kS/s، همان تُن)، آنالایزر FFT زنده، پنل `HARDWARE FFT PARITY (R280)` زیر MEASUREMENTS → چک‌باکس را روشن کن | استاتوس «on — Blackman 4096 pts, CH1 …» و بعد رویدادها: f0 باید با نرم‌افزار موافق باشد (±0.05Hz)؛ A1 حدود 0.67 در برابر 0.70 نرم‌افزار (قانون peak-bin — مستند)؛ SNR حدود 2-3dB پایین‌تر (تعریفی — مستند در پنل)؛ RMS ولتِ دامنهٔ سیم با DC |
| 5 | **ردصادقانه‌های پنل:** در همان حالت، پنجره را Blackman-Harris کن؛ بعد Kaiser با β≠8.6؛ بعد Gaussian با σ≠0.4 | هر سه با اسم رد می‌شوند («no hardware counterpart» / «beta 8.6» / «sigma 0.4») — هیچ پنجره‌ای ساکت عوض نمی‌شود؛ برگردان به Blackman دوباره وصل می‌شود |
| 6 | **رویداد overflow (خواستهٔ ۳، مشاهده‌ای):** یک Run با سقف فرستنده (3×1MS یا هر ازدحام) و بعد Stop؛ لاگ را ببین | خط سیم حالا «N overflow event(s)» هم می‌شمارد (قبلاً Garbage می‌شد و در تاریکی می‌مرد) — کنار dseq gap و unaccounted |
| 7 | **فلش قدیمی؟** اگر فلش نکرده‌ای، همان ردیف ۴ را بزن | پنل صادقانه رد می‌کند و می‌گوید فلش از R280 قدیمی‌تر است؛ آنالایزر نرم‌افزاری دست‌نخورده کار می‌کند |
| 8 | **حکم فیکس ENOBst:** همان تُن CH1، 10bit، 10kS/s، Blackman، بلوک QUALITY را نگاه کن | `SINAD` حالا ~**+49..51dB** و `ENOBst (sine-test)` ~**7.9** (قبلا ‎−3.6..−4‎). در 16bit: SINAD ~+47 و ENOBst ~**7.5**. **SNR/ENOB/Noise Floor نباید جابه‌جا شوند** (8.2 / ‎−87‎ در 4096). اگر هنوز منفی است = بیلد تازه روی سیستم نیست |
| 9 | **MATH در رولینگ (تأخیر):** فرمول CH1+CH2، 10kS/s، s/div را 20 → 50 → 100 → 200ms → 1s بچرخان | مچ با کانال‌ها در همهٔ s/divها؛ عدد `math=` در خط وضعیت ≤ ~یک‌سوم div. اگر بالای 20ms/div هنوز می‌شکند ولی `math=` کوچک است: سه عدد `math=/mspread=` را در 2/20/200ms/div بفرست |
| 10 | **Single + Time Division:** مود تریگر، Single بزن، بعد s/div را نرم/خشن کن | رکورد فریزشده در جای خودش دوباره رندر می‌شود؛ تریگر در همان نسبت صفحه می‌ماند؛ خشن‌تر از رکورد = کل رکورد + محور صادقانه ناقص. سینگلِ رولینگ (فریز) هم همین‌طور |
| 11 | **کرسرها در رولینگ:** A/B روشن، یک کرسر را آهسته بکش و وسط درگ >1s بی‌حرکت نگه‌دار | هیچ ریست/قاپیدنی نیست؛ بعد از رها کردن ~0.8s دوباره سوار لبهٔ زنده می‌شود |
| 12 | **آزمون sample time (جانشین جاروی DAC):** کامبوی SMP، 10kS/s، همان تُن CH1، FFT (4096، Blackman): ENOB/کف را در 8.5c سپس 387.5c سپس 810.5c بنویس | اگر با پله‌های بلند ENOB بالا رفت / کف پایین آمد: فرضیهٔ امپدانس-بالا تأیید می‌شود. اگر هیچ تغییری نکرد: نویز بالاتر از ADC است. هر دو جواب ارزشمندند |
| 13 | **کوپلینگ هوشمند:** SMP را 810.5c بگذار، نرخ را 1MS بچرخان | hint خط ⚠ می‌دهد؛ Run با متن رد می‌شود. با نرخ 10kS/s در 810.5c → اجرا می‌شود |
| 14 | **بدهی‌های ایستاده:** C03 (فرکانس در نرخ مؤثر — P0) · سه‌عددی math در 2/200ms/div · buf= در 150k · متن رد 8-bit · اسنیپت R5 · جاروی دامنهٔ DAC (وقتی دستت رسید) | هر کدام با یک عدد/متن |
| 15 | **اختیاری — فعال‌سازی CI:** `tools/ci/console-selftest.yml` را به `.github/workflows/console-selftest.yml` کپی کن، کامیت و پوش کن | پوشِ خودت اولین اجرا را راه می‌اندازد؛ گزارش = شاخهٔ `ci/console-selftest` → `report/summary.md`. از آن پس هر پوشِ من هم خودش را تأیید می‌کند |

**Known open, honest list:** ردیف ۱ کارت R279 (کنسول 2800/0 — حالا با +۱۴ ردیف R280 انتظار **2814/0**) · ردیف‌های بنچ R278 (حکم ENOBst، تأخیر MATH، آزمون sample time، کوپلینگ — ردیف‌های ۸/۹/۱۲/۱۳ این کارت) · C03 (P0) · سه‌عددی math در 2/200ms/div · buf= در 150k · متن رد 8-bit · اسنیپت R5 · جاروی DAC · FPS §14 · chart-offset. فعال‌سازی CI اختیاری (ردیف ۱۵).

---

## Previous card — R279 (the console-debt round: his console caught R278 cold — 2796/4, all four MINE — the three stale goldens + the settling law's own contradiction + the CI that RUNS the suite; the R278 bench rows ride along; ~25 minutes)

**What changed, in one breath:** کنسولت R278 را لخت کرد: **2796/4** — و هر ۴ خطا مال من بود، نه بیلد تو. (۱) **سه گلدن کهنهٔ R248:** باتری EnfDevice هنوز پیلود پنج‌TLVِ SET را انتظار داشت، در حالی که بردِ R278 (درست) TLV ششمِ sample time را می‌چسباند؛ هر سه گلدن (تکی/سه‌کاناله/زیرمجموعه) حالا `23 02 55 00` را دارند — دقیقاً همان پیلودهایی که خودت پست کردی. (۲) **قانونِ متضاد:** قانون monotonicity سکون‌گیری «در هر پله اکیداً بالاتر» می‌خواست، ولی قانونِ دقیقاً یک ردیف بالاترِ خودش صفرِ صادقانهٔ 1.5/2.5c را پین می‌کند — «صفر بزرگ‌تر از صفر» تناقض است، نه قانون. حالا: هیچ پله‌ای نزول نمی‌کند + بعد از پیشوندِ صفر، صعود اکید است (آینهٔ D4 همین را مدل می‌کند). (۳) **اعتراف سرشماری:** عدد 2822 برآوردِ من بود، نه اجرا — سرشماری جایِ فراخوانی را می‌شمارد، حلقه‌ها اجرایش می‌کنند؛ عدد واقعی R278 همان **2800** خودت بود. **ترمیم ریشه‌ای کلاس:** ترمیمِ ریشه‌ای کلاس: هارنس CI در `tools/ci/console-selftest.yml` آماده است — توکنِ من اجازهٔ نوشتن در مسیر workflowها را ندارد (مالک ریپو تعیین می‌کند چه چیزی اجرا شود)؛ با یک کپیِ خودت به `.github/workflows/` + کامیت + پوش فعال می‌شود و از آن پس هر پوش، سوییت را روی **رانر واقعی ویندوز** بیلد و اجرا می‌کند و گزارش را به شاخهٔ `ci/console-selftest` می‌فرستد — انتظار کنسول دیگر حدس نیست، اجراست. **انتظار این راند: 2800/0** (همان شمارش خودت — هیچ چکی اضافه/حذف نشد، هر ۴ ترمیم درجا بود). ردیف‌های بنچ R278 (۲ تا ۹) هنوز بازند — همان‌ها، دست‌نخورده، پایین‌اند.

| # | Action | Expected |
|---|--------|----------|
| 0 | Pull → Clean → Rebuild (این راند کد دارد) | بیلد پاک |
| 1 | `tests\\run-tests.bat` | `Failed: 0` — انتظار **2800/0** (شمارش بدون تغییر؛ چهار ترمیم درجا — بخش `Devices/ADC sampling-time table (R278)` و `Transport/ENF device (R248)` حالا سبز) |
| 2 | **حکم فیکس ENOBst:** همان تُن CH1، 10bit، 10kS/s، Blackman، بلوک QUALITY را نگاه کن | `SINAD` حالا ~**+49..51dB** و `ENOBst (sine-test)` ~**7.9** (قبلا ‎−3.6..−4‎). در 16bit: SINAD ~+47 و ENOBst ~**7.5**. **SNR/ENOB/Noise Floor نباید جابه‌جا شوند** (8.2 / ‎−87‎ در 4096). اگر هنوز منفی است = بیلد تازه روی سیستم نیست |
| 3 | **MATH در رولینگ:** فرمول CH1+CH2، 10kS/s، s/div را 20 → 50 → 100 → 200ms → 1s بچرخان | مچ با کانال‌ها در همهٔ s/divها؛ عدد `math=` در خط وضعیت ≤ ~یک‌سوم div. اگر بالای 20ms/div هنوز می‌شکند ولی `math=` کوچک است: سه عدد `math=/mspread=` را در 2/20/200ms/div بفرست (آنوقت مقصر رندر/لنگر است، نه جفت‌سازی — راند بعد) |
| 4 | **Single + Time Division:** مود تریگر، Single بزن، بعد s/div را نرم/خشن کن | رکورد فریزشده در جای خودش دوباره رندر می‌شود؛ تریگر در همان نسبت صفحه می‌ماند؛ خشن‌تر از رکورد = کل رکورد + محور صادقانه ناقص. سینگلِ رولینگ (فریز) هم همین‌طور |
| 5 | **کرسرها در رولینگ:** A/B روشن، یک کرسر را آهسته بکش و وسط درگ >1s بی‌حرکت نگه‌دار | هیچ ریست/قاپیدنی نیست؛ بعد از رها کردن ~0.8s دوباره سوار لبهٔ زنده می‌شود. در سینگل مثل قبل عالی |
| 6 | **آزمون sample time (جانشین جاروی DAC):** کامبوی SMP، 10kS/s، همان تُن CH1، FFT (4096، Blackman): ENOB/کف را در 8.5c سپس 387.5c سپس 810.5c بنویس | اگر با پله‌های بلند ENOB بالا رفت / کف پایین آمد: **فرضیهٔ امپدانس-بالا + settling خودت تأیید می‌شود** (نویز، خطای جاگذاری خازن بود). اگر هیچ تغییری نکرد: نویز بالاتر از ADC است (منبع/برد). هر دو جواب ارزشمندند |
| 7 | **کوپلینگ هوشمند:** SMP را 810.5c بگذار، نرخ را 1MS بچرخان | hint خط ⚠ می‌دهد؛ Run با متن رد می‌شود («سقف 43.96 kS/s … پلهٔ 16.5c یا نرخ پایین»). با نرخ 10kS/s در 810.5c → اجرا می‌شود |
| 8 | **فلش قدیمی؟** اگر برد را ری‌فلش نکرده‌ای، یک Run بگیر | خط وضعیت صادقانه می‌گوید فلش قدیمی است و برد روی 8.5c ثابت خودش می‌ماند (هیچ‌چیز نمی‌شکند) |
| 9 | **بدهی‌های ایستاده:** C03 (فرکانس در نرخ مؤثر — P0) · سه‌عددی math در 2/200ms/div · buf= در 150k · متن رد 8-bit · اسنیپت R5 · جاروی دامنهٔ DAC (وقتی دستت رسید) | هر کدام با یک عدد/متن |
| 10 | **اختیاری — فعال‌سازی CI:** `tools/ci/console-selftest.yml` را به `.github/workflows/console-selftest.yml` کپی کن، کامیت و پوش کن | پوشِ خودت اولین اجرا را راه می‌اندازد؛ گزارش = شاخهٔ `ci/console-selftest` → `report/summary.md`. از آن پس هر پوشِ من هم خودش را تأیید می‌کند (نه حدسِ سرشماری) |

**Known open, honest list:** همهٔ ردیف‌های بنچ R278 (۲–۹: حکم ENOBst، مچ MATH، سینگل+s/div، کرسر، آزمون sample time، کوپلینگ، فلش قدیمی) · C03 (P0) · سؤال رندر/لنگر MATH اگر ردیف ۳ با math= کوچک هنوز بشکند · سه‌عددی math در 2/200ms/div · buf= در 150k · متن رد 8-bit · اسنیپت R5 · جاروی DAC (وقتی دستش رسید) · FPS §14 · chart-offset. فعال‌سازی CI اختیاری (ردیف ۱۰): بعد از آن، گزارشِ هر پوش روی شاخهٔ `ci/console-selftest` است (`report/summary.md`).

---

## Previous card — R278 (the scope round: the ENOBst fix + the slice law + Single/Time-Division + the cursor drag + the sample-time ladder; ~25 minutes)

**وضعیت ردیف‌های R278:** ردیف ۱ برگشت: **2796/4** — هر چهار خطا مال خودم بود (سه گلدن کهنهٔ پنج‌TLV در باتری R248 + قانون monotonicity متضاد با صفرِ صادقانه)؛ ترمیم در R279 و انتظار همان 2800 با صفر خطا (عدد 2822 برآوردِ سرشماری بود، نه اجرا). ردیف‌های ۲ تا ۹ (بنچ) بازند — عیناً در کارت R279 تکرار شدند.

**What changed, in one breath:** چهار خواستهٔ خودت + فیکس صفِ ممیزی، همه در یک بیلد. (۱) **فیکس ENOBst:** حلقهٔ دامن‌پاک‌کن بلوک QUALITY هستهٔ بنیادی (±2 بین — همان گروه سیگنالی که خود موتور THD+N استفاده می‌کند) را هم صفر می‌کرد؛ حالا فقط دامنِ بیرونِ گروه صفر می‌شود. روی همان طیف: پریست 9.96 / اپِ قدیم ‎−2.59‎ / اپِ جدید 9.96 (آینهٔ r278). روی سیگنال برد-مانندِ خودت زیر Blackman، مسیر قدیم ‎−2.6dB‎ چاپ می‌کرد — همان ‎−3.6..−4‎ که خودت دیدی. (۲) **تأخیر کانال MATH در رولینگ (عدد خودت: 100–200ms در 10kS/s):** ریشه = دانهٔ slice درِین (کفِ 1000 نمونه‌ای بودجه = 100ms سیگنال در هر slice؛ MATH روی لبهٔ کندترین عملوند سوار است و ledger یک slice اختلاف را مجاز می‌داند). slice حالا با ورودیِ نرخ هم‌گام است (در 10kS/s = 167 نمونه = 16.7ms) — تأخیر ساختاری به ~33ms افتاد؛ نرخ‌های بالا بیت‌به‌بیت همانند قبل. (۳) **Single + Time Division:** بعد از سینگل، چرخاندن s/div رکورد فریزشده را دوباره رندر می‌کند (تُن‌تر = برش حول تریگر با حفظ جای کسری‌اش؛ بازتر = کل رکورد) — دیگر نیازی به رقص Overview نیست. فریز رولینگ هم از حلقهٔ عمیق همین‌طور رندر می‌شود. (۴) **کرسرهای A/B:** قانون slide حالا برای تمامِ مدتِ پایین‌بودن دکمهٔ موس معلق است (نه فقط 800ms بعد از آخرین حرکت) — درگِ نگه‌داشته‌شده دیگر کرسر را نمی‌قاپد. (۵) **کنترل sample time (نردبان H7، 1.5 تا 810.5 سیکل):** کامبوی SMP کنار ADC؛ hint هوشمند هر حالت = سقف نرخ سیلیکونی (36MHz/(smp+N/2+0.5)) + پهنای‌باند دهانه (sinc) + سقف امپدانس مبدأ برای settling کامل؛ نرخِ ناسازگار قبل از Run با عدد و نامِ پلهٔ مجاز رد می‌شود. فریمور پله را روی رجیستر واقعی SMPR می‌نویسد و کوپلینگ را خودش هم اعمال می‌کند (123/123 + 96/96). فلشِ قدیم تگ را رد می‌کند و اپ صادقانه می‌گوید «فلش قدیمی است» — با این ریپو دوباره فلش کن. **بدون persistence (حرف خودت)؛ بافر خروجی DAC دست‌نخورده (حکم خودت).** امید کنسول: **2822/0** (2805 + 15 قانون جدول sample-time + 2 قانون سیمی).

| # | Action | Expected |
|---|--------|----------|
| 0 | Pull → Clean → Rebuild (این راند کد دارد) | بیلد پاک |
| 1 | `tests\\run-tests.bat` | `Failed: 0` — انتظار **2822/0** (بخش جدید: `Devices/ADC sampling-time table (R278)`) |
| 2 | **حکم فیکس ENOBst:** همان تُن CH1، 10bit، 10kS/s، Blackman، بلوک QUALITY را نگاه کن | `SINAD` حالا ~**+49..51dB** و `ENOBst (sine-test)` ~**7.9** (قبلا ‎−3.6..−4‎). در 16bit: SINAD ~+47 و ENOBst ~**7.5**. **SNR/ENOB/Noise Floor نباید جابه‌جا شوند** (8.2 / ‎−87‎ در 4096). اگر هنوز منفی است = بیلد تازه روی سیستم نیست |
| 3 | **MATH در رولینگ:** فرمول CH1+CH2، 10kS/s، s/div را 20 → 50 → 100 → 200ms → 1s بچرخان | مچ با کانال‌ها در همهٔ s/divها؛ عدد `math=` در خط وضعیت ≤ ~یک‌سوم div. اگر بالای 20ms/div هنوز می‌شکند ولی `math=` کوچک است: سه عدد `math=/mspread=` را در 2/20/200ms/div بفرست (آنوقت مقصر رندر/لنگر است، نه جفت‌سازی — راند بعد) |
| 4 | **Single + Time Division:** مود تریگر، Single بزن، بعد s/div را نرم/خشن کن | رکورد فریزشده در جای خودش دوباره رندر می‌شود؛ تریگر در همان نسبت صفحه می‌ماند؛ خشن‌تر از رکورد = کل رکورد + محور صادقانه ناقص. سینگلِ رولینگ (فریز) هم همین‌طور |
| 5 | **کرسرها در رولینگ:** A/B روشن، یک کرسر را آهسته بکش و وسط درگ >1s بی‌حرکت نگه‌دار | هیچ ریست/قاپیدنی نیست؛ بعد از رها کردن ~0.8s دوباره سوار لبهٔ زنده می‌شود. در سینگل مثل قبل عالی |
| 6 | **آزمون sample time (جانشین جاروی DAC):** کامبوی SMP، 10kS/s، همان تُن CH1، FFT (4096، Blackman): ENOB/کف را در 8.5c سپس 387.5c سپس 810.5c بنویس | اگر با پله‌های بلند ENOB بالا رفت / کف پایین آمد: **فرضیهٔ امپدانس-بالا + settling خودت تأیید می‌شود** (نویز، خطای جاگذاری خازن بود). اگر هیچ تغییری نکرد: نویز بالاتر از ADC است (منبع/برد). هر دو جواب ارزشمندند |
| 7 | **کوپلینگ هوشمند:** SMP را 810.5c بگذار، نرخ را 1MS بچرخان | hint خط ⚠ می‌دهد؛ Run با متن رد می‌شود («سقف 43.96 kS/s … پلهٔ 16.5c یا نرخ پایین»). با نرخ 10kS/s در 810.5c → اجرا می‌شود |
| 8 | **فلش قدیمی؟** اگر برد را ری‌فلش نکرده‌ای، یک Run بگیر | خط وضعیت صادقانه می‌گوید فلش قدیمی است و برد روی 8.5c ثابت خودش می‌ماند (هیچ‌چیز نمی‌شکند) |
| 9 | **بدهی‌های ایستاده:** C03 (فرکانس در نرخ مؤثر — P0) · سه‌عددی math در 2/200ms/div · buf= در 150k · متن رد 8-bit · اسنیپت R5 · جاروی دامنهٔ DAC (وقتی دستت رسید) | هر کدام با یک عدد/متن |

**Known open, honest list:** C03 (P0) · سؤال رندر/لنگرِ MATH اگر ردیف ۳ با math= کوچک هنوز بشکند · بدهی‌های ردیف ۹ · FPS §14 · chart-offset. باگ ENOBst بسته شد (این راند)؛ سقف گارد SNR با جاروی N منتفی شد (نویز واقعی است).

---

## Previous card — R277 (the FFT technical audit — diagnosis only, NO code changed; the bench rows below are the audit's own discriminator tests; ~20 minutes)

**وضعیت ردیف‌های R277 (خودت گزارش دادی):** ردیف ۲ (جاروی N) = **کامل شد — حکم: نویز ~1.1–1.2mV واقعی است** (ENOB در هر سه N ثابت، کف دقیقاً با قانون نویز سفید پایین رفت؛ سقف گارد مردود). SINADهای منفی (−3.6..−4) = امضای خود باگ ENOBst روی بنچ خودت — ردیف ۵ کارت R278 تأیید فیکس را می‌گیرد. ردیف ۳ (A/B ده‌بیت) باز است. ردیف ۴ (جاروی دامنهٔ DAC) = از دسترس خارج (خودت: «کنترل dac فعلا دست من نیست») — جایگزینش ردیف ۶ کارت R278 است (جاروی sample time).

**What changed, in one breath:** **هیچ کدی تغییر نکرد — طبق دستور خودت.** ممیزی کامل FFT در `docs/FFT_AUDIT_R277.md` است (برای مدل دیگر نوشته شده؛ همهٔ عددهایش با `tools/mirrors/mirror_r277_audit.py` محاسبه شده‌اند). **نتایج اصلی:** (۱) زنجیرهٔ مقیاس‌گذاری بیت‌دقیق است — تُن روی بین، دامنهٔ واقعی را تا 1e-12 زیر همهٔ پنجره‌ها می‌خواند؛ Parseval می‌بندد؛ هیچ double/missing scaling و هیچ اشتباه amplitude/power وجود ندارد. (۲) قانون ENOB روی حقیقتِ خودمان درست است — سینوس کوانتیزهٔ ۱۰بیتی → ENOB ‏9.96؛ پس عدد ۷–۹ بیت تو خطای ریاضی FFT نیست. (۳) **یک باگ واقعی در نمایش:** خط `ENOBst (sine-test)` در بلوک QUALITY روی کپی‌ای اجرا می‌شود که خودِ بنیادی‌اش صفر شده — روی همان طیفی که ردیف پریست 9.96 می‌خواند، آن خط ‎−2.6‎ چاپ می‌کند. تا ترمیم (راند بعد)، آن یک خط را جدی نگیر. (۴) **معمای ۷–۹ بیت:** ENOB ‏8.75 تو ⟺ نویز باندپهن ~1.15mV ⟺ کف هر-بینِ ‎−88.5dB‎ — دقیقاً کف‌هایی که خودت دیده‌ای؛ ولی در N=4096 زیر Hann، گاردِ SNR خودش سقف ~54dB می‌سازد، پس همین عدد با زنجیرهٔ تمیزتری (تا ~9.5–10 بیت) هم سازگار است. **جاروی N (ردیف ۲) این دو را از هم جدا می‌کند.** و سقف‌های پنجره‌ها همان نردبان خودت‌اند: Rect ‏2.30 (تو 2.2) · Hamming ‏5.64 (تو 5.6).

| # | Action | Expected |
|---|--------|----------|
| 0 | Pull (فقط docs/tools — بیلد لازم نیست، کد عوض نشد) | — |
| 1 | `tests\\run-tests.bat` (اگر بیلد کردی) | `Failed: 0` — بدون تغییر (انتظار 2805/0 مثل راند قبل) |
| 2 | **جاروی N (تعیین‌کننده):** همان تُن CH1، پنجرهٔ **Blackman**، ENOB را در N = 4096، 16384 و 65536 بنویس | اگر ENOB **بالا می‌رود** (مثلاً 8.7 → ~9.4-9.6): زنجیره تمیزتر از عدد 4096 است و گارد نشتی سقفش زده. اگر **ثابت** می‌ماند: نویز ~1.15mV واقعی است. هر دو جواب، ممیزی را کامل می‌کند |
| 3 | **A/B ده‌بیت:** ADC را 10-bit بگذار، Stop→Run، همان تُن، ENOB | ~8.5 (کف کوانتیزهٔ 10بیتی 0.93mV ≈ نویز آنالوگ). اگر ~10 خواند: نویز آنالوگ آن روز کمتر بوده — ردیف ۲ را همان روز تکرار کن |
| 4 | **جاروی دامنه:** دامنهٔ DAC را 25٪ / 50٪ / 100٪ بگذار و ENOB هر حالت | در رژیم نویز-محور: هر دوبرابرِ دامنه ~۱ بیت (+6dB)؛ جایی که می‌شکند، سقف (هارمونیک/نشتی) است |
| 5 | **دقیق‌سازی ENOBst (برای پرونده):** بلوک QUALITY را نگاه کن و عدد خط `ENOBst (sine-test)` را یادداشت کن | عددی منفی/نزدیک صفر روی سیگنال غیرسینوسی = باگ شناخته‌شدهٔ مستند (بخش ۲ ممیزی) — ردیف پریست THD+N عدد درست را می‌دهد |
| 6 | **ردیف‌های باز قبلی:** C03 (فرکانس در نرخ مؤثر — P0) · سه‌عددی math در 2/200ms/div · buf= در 150k · متن رد 8-bit · اسنیپت R5 | هر کدام با یک عدد/متن |
| 7 | **صف R278 (موارد دامنه که این راند فقط سه‌ول شد):** مچ در رولینگ (s/div×rate) · سینگل + Time Division (زوم روی رکورد فریزشده) · کرسرهای زمانی در رولینگ (ریست روی درگ = قانون slide) · کنترل sample time با کوپلینگ هوشمند نرخ (فرمور الان 8.5 سیکل ثابت دارد) | اولویت‌بندی با تو — باگ ENOBst هم سرصف است |

**Known open, honest list:** باگ نمایشی ENOBst (مستند، صف R278) · سقف نشتی گارد SNR در N=4096/Hann (ردیف ۲ تصمیم می‌گیرد) · C03 (P0) · سه‌عددی math · buf= · FPS §14 · chart-offset. چهار مورد دامنهٔ راند بعد هم صف شدند (ردیف ۷).

---

## Previous card — R276 (the wire-swap round — the reference-adaptation law: change the input mid-run, no Stop/Run needed; ~20 minutes)

**What changed, in one breath:** **گزارشت دو چیز را ثابت کرد و یک باگ را باز کرد.** اولی: «حتی پیک‌تو‌پیک درست می‌زنه» = قانون پنجرهٔ رکورد R275 روی بردت تأیید شد (رکورد با سیم جابه‌جا شد). دومی — فرکانسی که بعد از تعویض ورودی فریز می‌شد — ریشه‌اش آخرین چیزی بود که هنوز از ابتدای ران گیر کرده بود: **مرجع شاریت** (سطح میانه + باند هیسترزیس که کراسینگ‌ها با آن زده می‌شوند) از R256 برای «سیگنال ساکن» طراحی شده بود. سیگنال جدید یا اصلاً مرجع قدیمی را قطع نمی‌کرد (یک‌بار arm می‌شد و دیگر هرگز re-arm نه — فرکانس فریز) یا داخل باند قدیمی جا می‌شد و هیچ کراسینگی نمی‌زد؛ و حادثهٔ اولت (فرکانس صفر از همان ابتدا) هم همین بود با چهرهٔ دیگر: یک اسپیک لحظه‌ای مرجع را مسموم می‌کرد و تُن دیگر هرگز آستانهٔ مسموم را پاک نمی‌کرد. **قانون جدید:** روی کادر ثابت (هر ۱۰۲۴ نمونه)، اکسترمم‌های پنجرهٔ رکورد باید هر دو آستانهٔ شاریت را «برانند»؛ وقتی نمی‌رانند، ابزار از خود پنجره باز-مرجع‌گیری می‌کند، حلقه‌ها خالی و Schmitt دوباره مسلح می‌شود — عدد ظرف ~۲ سیکلِ منبع جدید می‌آید، **بدون Stop→Run**. سکوتِ صاف هرگز rebuild نمی‌شود (صفرِ صادقانهٔ R275 مالک سکوت است) و مود تریگر دست‌نخورده (قانون R256 خودش). دربارهٔ «تا FFT می‌ره»: مسیر FFT زنده را در کد بازرسی کردم — از `SnapshotLatest` (تازه‌ترین نمونه‌های همان tap نمایشگر) می‌خواند، نه از مترهای اسکوپ؛ نمودارش با سیم می‌آید. ادعای ENOB ۸٫۵-۹ هم صدقِ خود منبع است (نویز همراه سیگنال + پلهٔ DAC؛ قانون کنسولی همین ریاضی را روی سینوس تمیز ≈۱۰ می‌خواند).

| # | Action | Expected |
|---|--------|----------|
| 0 | Pull → close the exe → **Rebuild** | builds clean |
| 1 | `tests\\run-tests.bat` | `Failed: 0` (+۱۱ قانون → انتظار **2805/0**؛ قوانین R275/R256/R260 دست‌نخورده پین‌اند) |
| 2 | **تعویض سیم بدون Stop (تست اصلی):** رولینگ؛ ورودی CH2 را از تُن DAC به PWM ببر و ~۱-۲ ثانیه صبر کن — **هیچ Stop/Run نزن** | Vpp و **فرکانس و duty** هر سه عددِ PWM جدید را می‌گویند (قبلاً: فرکانس فریز تا ری‌استارت). اگر دیر آمد: یک پنجرهٔ کامل (10×s/div) صبر کن و بعد بنویس |
| 3 | **برگشت سیم:** دوباره به تُن DAC برگردان | دوباره همگرا — چرخهٔ تُن/PWM/تُن در یک ران |
| 4 | **DC→سیگنال:** ورودی را زمین کن، بعد سیگنال بده | در سکوت: فرکانس ۰ (صادقانه)؛ با بازگشت سیگنال: عدد ظرف چند سیکل |
| 5 | **FFT زنده:** پنجرهٔ FFT را باز نگه‌دار و همین تعویض‌ها را تکرار کن | نمودار زندهٔ FFT با سیم می‌آید (همان tap نمایشگر)؛ اگر پنل خاصی فریز ماند، **اسم همان پنل** را بگو |
| 6 | **مود تریگر مثل قبل:** همان تعویض‌ها در مود تریگر | رفتار تریگر تغییری نکرده (قانون R256؛ پنجره‌ها کپچرهای خودشان‌اند) |
| 7 | **بازهای ایستاده:** C03 (فرکانس در نرخ مؤثر — P0 بعدی) · سه‌عددی math در 2/200ms/div · buf= در 150k · متن رد 8-bit · اسنیپت R5 | هر کدام با یک عدد/متن |

**Known open, honest list:** C03 (P0 بعد از عددهای ردیف ۲) · A04 · سه‌عددی math/mspread · buf= در 150k · forensic FPS §14 · chart-offset. **TRUST_CHECKLIST.md** با تأییدهای این راند به‌روز شد (Vpp رولینگ → ۹۵٪؛ ردیف wire-swap جدید).

---

## Previous card — R275 (the rolling-window round — the record window + the stale-edge guard + the mode-transition fresh slate + the TRUST_CHECKLIST; ~25 minutes)

**What changed, in one breath:** **حدس تو دوباره درست بود و همهٔ علائم رولینگ یک ریشه داشت:** مترهای رکورد (Vpp/min/max/mean/RMS) در مود رولینگ از **ابتدای ران** جمع می‌شدند — min/max فقط می‌توانست بزرگ‌تر شود، پس هر گذرای لحظه‌ای (نویز اولِ ران، پلهٔ تعویض سیگنال) تا ابد در Vpp می‌ماند در حالی که چارت اسکرول می‌کرد و فراموشش می‌کرد. **هر ران یک عدد دیگر** = هر ران یک گذرای دیگر. سه علامت تو، یک قانون‌اند: Vpp رولینگ 4.4V روی سینوس ۳ولتی · رکورد census با Vpp فریزشده 4.46 و RMS افتان (اکسترمم فریز، میانگین از-آغاز می‌افتد) · **DC بعد از سینوس** که Vpp سینوس را روی خط صاف نگه می‌داشت. قانون جدید: **رکورد = پنجرهٔ دید (10×s/div)** — گذرا دقیقاً وقتی از نمایشگر بیرون می‌رود از اندازه‌گیری هم بیرون می‌رود. دومی: **گارد لبهٔ مانده** — حلقه‌های کراسینگ عمداً از-آگان‌اند (قانون R256)، پس روی خط صاف فرکانسِ قدیم تا ابد جواب می‌داد («فرکانس قبلی می‌مونه، باید دوباره ران کنم»)؛ حالا بعد از **۳ دورهٔ سکوت** صفرِ صادقانه می‌آید، بدون Run دوباره — و رانِ ایستاده (تریگرِ منتظر) عددش را فریز نگه می‌دارد مثل شمارندهٔ بنچ. سومی: **StartTriggered هرگز مترها را ریست نمی‌کرد** (StartRolling می‌کرد) — حلقه‌ها و ساعت مطلق رانِ رولینگ به ران تریگر نشت می‌کرد؛ صفحهٔ تازه حالا برای مترها هم هست. سند **`docs/TRUST_CHECKLIST.md`** جمع‌بندی اعتماد هر سه بخش است (درخواست «چند درصد اعتماد داریم») — نردبان تازه‌ات هم آنجا ثبت شد: **FlatTop از 7.3 به 8.2 رسید = فیکس علامت R274 روی بردت تأیید شد**، و Rect/Hamming/Gaussian (سه پنجره‌ای که سقف خودشان را می‌خوانند) هر سه با آینه می‌خوانند.

| # | Action | Expected |
|---|--------|----------|
| 0 | Pull → close the exe → **Rebuild** | builds clean |
| 1 | `tests\\\\run-tests.bat` | `Failed: 0` (قوانین جدید: پنجرهٔ رکورد + گارد لبه + صفحهٔ تازه — قوانین R256/R260 دست‌نخورده پین‌اند) |
| 2 | **تایید Vpp رولینگ (تست اصلی):** سینوس ۳ولتی CH1، مود رولینگ، 200ms/div. سه بار Stop→Run کن و هر بار Vpp پنل را بنویس | هر سه بار **3.00V ± 0.05** — دیگر هر ران یک عدد نیست (قبلاً 4.4 و پراکنده). اگر باز پراکنده بود: s/div و نرخ را بنویس |
| 3 | **تست DC بدون Run دوباره (کارت حیاتی):** در همان رانِ رولینگ، ورودی را از سینوس به DC (یا زمین) تغییر بده و ~۱ ثانیه صبر کن | Vpp → **0.00**، mean = تراز DC، **فرکانس → 0** بعد از ~۳ دورهٔ سکوت، duty → 0 — بدون Run دوباره (قبلاً: فرکانس قدیم می‌ماند) |
| 4 | **تعویض مود:** رولینگ بگذار، تریگر کن، دوباره رولینگ — هر بار پنل را نگاه کن | اعداد هر ران از صفرِ همان ران می‌آیند؛ هیچ عددی از ران قبل روی ران بعد نمی‌ماند |
| 5 | **s/div زنده:** در رولینگِ در حال اجرا، s/div را چند پله بگردان و Vpp را ببین | پنجرهٔ اندازه‌گیری با پنجرهٔ نمایش جابه‌جا می‌شود (عدد بعد از یک پنجره دوباره جا می‌افتد — رفتار بنچ) |
| 6 | **تریگر مثل قبل:** مود تریگر روی همان سیگنال | عدد Vpp/فرکانس تریگر تغییری نکرده (قانون ResetRecord دست‌نخورده) |
| 7 | **بازهای کارت قبل که هنوز بازند:** ردیف ۵ (Vpp فریز 4.46 — الان مبنایش معلوم شد: همان ریشه؛ اگر خاطره‌ات اجازه می‌دهد بگو آن لحظه چه عوض شد) · سه‌عددی math در 2/200ms/div · buf= در 150k · متن رد 8-bit · اسنیپت R5 | هر کدام با یک عدد/متن بسته می‌شوند |
| 8 | **ترتیب موج بعد:** C03 (فرکانس اسکوپ در نرخ مؤثر — P0) بعد A04 | حکم تو ترتیب را تعیین می‌کند |

**Known open, honest list:** C03 (P0 بعد از عددهای این کارت) · A04 · سؤال سه‌عددی math/mspread · buf= در 150k · BUG-015 (چهرهٔ رولینگش با R275 بسته شد) · forensic FPS §14 · chart-offset · BUG-015-trigger-face اگر در تریگر هم دیده شد. **TRUST_CHECKLIST.md** از این راند سند مرجع «چند درصد اعتماد» است.

---

## Previous card — R274 (the from-scratch window audit — the flat-top sign fix, the DC pocket law, the one-sided peak, the harmonic-bin law; ~30 minutes)

**What changed, in one breath:** **حدس تو درست بود — یک باگ یک‌کاراکتری از R20 در پنجرهٔ FlatTop مخفی بود:** ضریب پنجم آن منفی بارگذاری شده بود (فرم منتشرشدهٔ SRS-1/D'Antona — MathWorks و scipy — مثبت است). هر دو علامت scalloping زیر ۰٫۰۱dB دارند، پس حسابرسی R95 (که فقط تخت‌بودن را دید) نمی‌توانستشان را تفکیک کند؛ فقط دُم دور تفاوت را می‌گوید: علامت منفی یک پدال لبهٔ ‎−0.0143‎ می‌سازد که سقف هر SNR نسبت-توان را روی ~۴۹dB می‌بندد — ۳۸dB پایین‌تر از پنجرهٔ واقعی. جاروی تو دقیقاً همین را دید: FlatTop خواند ۴۶ در حالی که Hann/Blackman/BH/Kaiser روی فلات ۴۹–۵۱ نشسته بودند. سه ترمیم دیگر در همان بازرسی: **جیب DC** حالا لوبِ خودِ DC را می‌پوشاند (DC یک تُن در bin صفر است — لوبش به وسعت هر تُن دیگری است؛ جیب ثابت ۳-بین با FlatTop + نیم ولت DC عدد ۴۴ می‌داد به‌جای ۸۷)، **جستجوی پیک** یک‌طواه شد (بین‌های آینه‌ای هم‌توان‌اند — جستجوی دوطواه می‌توانست تصویر آینه را «تُن» تاج‌گذاری کند) و با DC حاضر دیگر SNR خراب با اطمینان چاپ نمی‌شود (پنل صادقانه می‌گوید Remove DC بزن)، و **هارمونیک‌ها** حالا از فرکانس بنیادیِ درون‌یابی‌شده حساب می‌شوند (تُن ۵۰Hz تو در bin 20.48 است؛ قانون قدیمی H8 را ۳٫۸ بین دورتر می‌گذاشت و دامنه را روی دامن Hann می‌خواند — تا ‎−۵۰dB خطا). **بقیهٔ نردبان تو فیزیک است نه باگ** — آینه از اصول اول بازتولیدش کرد: Rect سقف ۱۵٫۴ (عدد تو ۱۵٫۲)، Hamming ‏۳۵٫۴ (۳۴)، Gaussian ‏۳۰٫۸ (۳۰٫۴) — دم‌های نشتی خود پنجره‌ها روی تُنِ نیم‌بین-جا افتاده؛ برای همین آنالایزرهای واقعی SNR را زیر پنجرهٔ کلاس Blackman می‌گیرند.

| # | Action | Expected |
|---|--------|----------|
| 0 | Pull → close the exe → **Rebuild** | builds clean |
| 1 | `tests\\run-tests.bat` | `Passed: 2780   Failed: 0` (قانون‌ها ویرایش شدند، قانونی حذف/اضافه نشد — قانون جدول ضرایب حالا علامت مثبت را پین می‌کند) |
| 2 | **جاروی سریع پنجره (تایید این راند):** سیگنال CH1 را ثابت نگه‌دار و **سریع** (در یک دقیقه، کلیک چیپ‌ها) هر ۸ پنجره را بگرد و ENOB هر ۸تا را بنویس — سیگنال در run گذشته در حال افت بود (RMS از 1.57 به 0.08 در ۸ دقیقه) پس هر پنجره در لحظهٔ دیگری سیگنال دیگری دید | Hann/Blackman/BH/Kaiser/**FlatTop** یک عدد (~۸ ± نیم‌بیت)؛ Rect ~۲٫۲، Hamming ~۵٫۵، Gaussian ~۴٫۸ (این سه تا سندِ فیزیک‌بودن‌اند — سقف دم نشتی خودشان). **FlatTop که به فلات بپیوندد = ترمیم علامت تایید شد** |
| 3 | **هارمونیک‌ها:** CH1، Hann، پنل H2..H8 | H4..H8 بالا می‌پرند (قانون قدیمی دامنه را روی دامن می‌خواند — تا ۵۰dB کم‌تر) و THD% صادقانه بالا می‌رود |
| 4 | **Remove DC خاموش (فقط یک بار، برای دیدن قانون جدید):** تیک را بردار و Analyze کن | یا عدد سالم، یا خط صادقانهٔ جدید «the signal lobe overlaps the DC lobe — tick Remove DC» — دیگر هیچ‌وقت عدد خرابِ مطمئن چاپ نمی‌شود |
| 5 | **معمای Vpp (ساعت 16:38:17 در run گذشته):** همان لحظه چه عوض کردی؟ Vpp چنال ۱ روی **4.46V فریز شد** (روی ریل 3.3V ناممکن) و RMS در ۸ دقیقه از 1.57 به 0.08 افت کرد، duty از ۵۰٪ به ۲۸٫۵٪ پرید (gen0 همان لحظه ۳ بار/ثانیه شد) | بگو: DAC را reconfigure کردی یا ورودی را قطع کردی؟ این قوی‌ترین دادهٔ موجود برای باگ Vpp/min-max است (Vpp ثابت‌مانده با RMS افتان = گمان به stale min/max) |
| 6 | **MC3074:** بعد از Rebuild یک فایل XAML (مثلاً LogicAnalyzerWindow.xaml) را ببند و دوباره باز کن | هشدارها باید بروند — آنها هشدارِ «طراح»‌اند نه بیلد (اسمبلی/namespace/رفرنس هم‌نام‌اند و census خودت ثابت می‌کند چارت‌ها اجرا می‌شوند؛ در clone تازه قبل از اولین بیلدِ موفق طراح چیزی برای لودن نداشت) |
| 7 | **سه‌عددی مچ:** در 2ms/div و 200ms/div (عدد 20ms آمد: `math=-310ms mspread=0ms` — ثبت شد) | سه عدد در سه timebase = ریشهٔ گپ مچ |
| 8 | **بازهای قبلی:** سناریوی ۷ (10-bit → Stop → Run → ENOB چنال ۲) · متن رد 8-bit/150k · عدد Vpp ردیف MATH · اسنیپت R5 | هر کدام با یک عدد/متن بسته می‌شوند |
| 9 | **buf= در 150k:** در 10k دیدیم buf بین 174 تا 12.5k می‌پرد (pull دانه‌ای است؛ finals دقیق: 5,461,172 نمونه در ۵۴۶ ثانیه = 10,002 S/s — سیم سالم، جابجایی achieved 8.9–10.9k هم همین لرزش پنجره‌ای است) | عدد ۳۰ثانیه‌ای در 150k هنوز مهم است (ریشهٔ ناپایداری نرخ بالا همان‌جاست) |
| 10 | **ترتیب موج بعدی:** C03 (فرکانس اسکوپ در نرخ مؤثر — P0 ایستاده) بعد A04 | حکم تو ترتیب را تعیین می‌کند |

**Known open, honest list:** BUG-015 (RMS drift), BUG-019 (closed as CONFIRMED), the 100k pull-rate question (row 9), forensic FPS §14 (F9), the chart-offset repro, **C03 = the scope's frequency readout at effective (decimated) rates — the next P0**, the R5 DAC-stall snippet, **A07 CLOSED by this round** (the flat-top sign was the last window-dependence; the R274 mirror pins the whole ladder), the Vpp-frozen anomaly (row 5 — newest data).

---

## Previous card — R272 (the measurement-trust round — the math pair law, the lobe-fit amplitude, the chips ride the panel, the DC pocket, the A13 detector; ~30 minutes)

**What changed, in one breath:** **(۱) گپ مچ حل شد — ریشه عددی بود:** خط مچ نمونهٔ خام را در FIFO با ظرفیت ~۸۱۹۲ می‌ریخت در حالی که کانال‌ها مسیر جفت‌های min/max را می‌روند — در 10 kS/s تاریخچهٔ مچ فقط **۰٫۸۲ ثانیه** بود: در 15ms/div کل پنجره را می‌پوشاند («سالم») و در 1s/div فقط یک دُم کوتاه می‌ماند («شاید یک ثانیه عقب»). حالا خط مچ همان قانون چگالی رندر کانال‌ها را می‌رود (جفت‌های min/max با stride نمایش) و روی ایندکس مطلق لنگر می‌اندازد. **(۲) چیپ‌ها عدد پنل را می‌گویند:** چیپ fundamental حالا f0 درون‌یابی‌شده + دامنهٔ lobe-fit را می‌خواند — یک فرکانس و یک قانون دامنه روی یک صفحه؛ دامنهٔ lobe-fit خودِ تُن است (قانون جدید کنسولی: جایی که قانون bin پیک 0.89 می‌خواند، fit مقدار واقعی 1.000 را برمی‌گرداند — scalloping چیپ 1.5dB تو همان بود). **(۳) معمای Remove DC حل شد:** 2.4Hz = bin 1 — محتوای فرکانس-پایین واقعی سیگنال تو؛ با DC حاضر، لوب اصلی Blackman روی binهای 1-3 می‌نشیند و خط را می‌پوشاند؛ با تیک، حذف دقیقاً فقط bin صفر را جابه‌جا می‌کند و خط آشکار می‌شود. هر دو حالت صادق‌اند؛ چیپ‌های خودکار حالا جیب DC را کامل رد می‌کنند تا دیگر جابه‌جا نشوند. **(۴) آشکارساز ENOB ناممکن:** ENOB اندازه‌گیری‌شدهٔ بیش از نیم-بیت بالاتر از تنظیم ADC فیزیکاً ممکن نیست — پنل حالا صریح می‌گوید («the samples are CLEANER than the N-bit setting — Stop and Run again»؛ تنظیم در Run بعدی مسلح می‌شود).

| # | Action | Expected |
|---|--------|----------|
| 0 | Pull → close the exe → **Rebuild** | builds clean |
| 1 | `tests\\run-tests.bat` | `Passed: 2780   Failed: 0` (+۲ قانون: دامنهٔ lobe-fit + نسبت توان SNR) — **R272a**: بازنویسی پایان تخمین‌گر، حاصل bisection را قبل از حلقه seed کرده بود و هرگز بعدش نمی‌ساخت (delta=0، A=1.465 — کنسول تو گرفت)؛ حالا حاصل بعد از حلقه ساخته می‌شود و پین استاتیک هم جای خط را گارد می‌کند |
| 2 | **مچ در timebase باز:** رولینگ 10 kS/s، فرمول CH1+CH2؛ اول 15 ms/div، بعد 200 ms/div، بعد 1 s/div | trace مچ در هر سه timebase کل پنجره را می‌پوشاند — دیگر «ته» نمی‌رود و دُم کوتاه نمی‌ماند |
| 3 | **چیپ = پنل:** کیس 50Hz (Blackman، Window-matched)، Peak markers روشن | چیپ fundamental **50.000 Hz** می‌گوید (عدد پنل) و dB آن دامنهٔ واقعی تُن است — نه 48.8 و نه dB آشفته |
| 4 | **Jacobsen هم:** Interpolation را روی Jacobsen بگذار | چیپ fundamental همچنان عدد پنل را می‌گوید (f0 درون‌یابی‌شده)؛ فقط دامنهٔ lobe-fit مختص WindowMatched است |
| 5 | **معمای Remove DC:** کیس خودت را تکرار کن (تیک بزن/بردار) | خط 2.4Hz دیگر بین دو حالت چیپ نمی‌پرد؛ در خود trace با تیک روشن دیده می‌شود (واقعی است — با تیک خاموش زیر لوب DC پنهان بود) |
| 6 | **آشکارساز ENOB:** ADC را روی 10 بیت بگذار، Stop→Run کن، CH2 (سینوس تمیز) را ببین | اگر ENOB از 10.5 گذشت، خط «CLEANER than the 10-bit setting» ظاهر می‌شود؛ بعد از یک Stop→Run دیگر عدد باید ~10 بیاید |
| 7 | **اعداد راند قبل:** فرکانس اسکوپ در 1 kS/s (C03) هنوز باز است — اگر این راند مهم‌تر است بگو تا موج بعدی اول آن باشد | حکم تو ترتیب موج‌های اینونتاری را تعیین می‌کند |
| 8 | **عدد گپ مچ (مهم‌ترین):** فرمول را روشن نگه‌دار و خط status پایین چارت را بخوان (حالا **چندخطی** است — قبلاً تهِ خط از لبهٔ پنجره برش می‌خورد و دیده نمی‌شد): `math=` و `mspread=` و `lock=` — در 2، 20 و 200 ms/div هر کدام را بنویس | سه عدد در سه timebase = ریشهٔ گپ مچ از داخل خود برنامه (mspread بزرگ = صف‌های جفت‌سازی؛ mspread صفر با math بزرگ = رندر/لنگر) |
| 9 | **1 s/div:** اسکرین‌شات وقتی «کلاً به هم می‌ریزد» | بگو دقیقاً چه چیزی می‌شکند: فقط مچ؟ همهٔ خطوط؟ محور؟ |
| 10 | **آزمایش قطعی نویز (نسخهٔ بنچ):** سیم ورودی CH1 را از خروجی DAC برد جدا کن (یا ورودی را به GND وصل کن) و Run کن؛ FFT را ببین؛ بعد سیم را جا بزن و دوباره ببین | بدون سیگنال، کف طیف = نویز خودِ ورودی و برد؛ اگر کف بدون تُن خیلی پایین‌تر رفت، انرژی کفِ −88 از خودِ تُن DAC می‌آمد (پلکان ۲۰کیلوهرتزی + زنجیرهٔ آنالوگ) — عدد ENOB پایین در این حالت صدقِ منبع است نه خطای نرم‌افزار (ریاضی هم با قانون کنسولیِ ENOB در همین لاگِ `run-tests.bat` تبرئه شده: سینوس کوانتیزه‌شدهٔ ۱۰بیتی ≈ ۱۰ می‌خواند) | — **انجام شد (R272d): زمین=‎−96.5‎، تُن=‎−87.6‎، ریل 3.3V=‎−79.4‎ → نویزِ کف با خودِ سیگنال می‌آید؛ ۸٫۹ دسی‌بل بالاتر از زمین. تُن DAC هارمونیک دوم واقعی هم دارد (‎−82dB‎). حکم: عدد ۵٫۴ صدقِ خود منبع است، نه خطای نرم‌افزار. مشاهدهٔ جانبی: Vpp چنال یک گاهی از 2.79 تا 3.678 می‌پرد (گلیچ گاه‌به‌گاه؟ با گزارش عقب‌ماندن CH2 جور است)** |
| 11 | **متن رد 8-bit:** متن پیام رد Run در 8bit/150k را کپی کن + لحظهٔ عقب‌ماندن CH2 در نرخ بالا، عدد `lock=` را هم بنویس | رد از خود برد است (پنجرهٔ اپ مستقل از رزولوشن است) — متنش قانونش را می‌گوید؛ lock= چنال‌ها را |
| 12 | **آزمایش قطعی ۱۰-بیت (سناریوی ۷):** رزولوشن را روی 10 بیت بگذار، **Stop بزن، دوباره Run کن**، FFT چنال ۲ (PWM) را ببین | اگر ENOB به ~۱۰ برگشت: مشکل فقط تغییر mid-run بود (تنظیم با Run بعدی اعمال می‌شود). اگر هنوز بالای ۱۰٫۵ است: فلش برد قدیمی‌تر از قانون رزولوشن است — با فریم‌ور همین ریپو رفلش کن |
| 13 | **جاروی پنجره (بعد از این راند):** همان جارو را تکرار کن — چند پنجره روی CH1 و CH2 | SNR/ENOB حالا بین پنجره‌های کم-ریسینگ (Hann/Blackman/FlatTop/BH) تقریباً یکسان است (قانون کنسولی: پراکندگی < ۰٫۶dB)؛ Rect پایین‌تر می‌خواند چون دم‌های sinc واقعی‌اند. عددها از قبل جابه‌جا شده‌اند: قانون جدید نسبتِ توانِ کامل-باند است نه اختلاف ارتفاع بین‌ها |
| 14 | **buf= را بپا:** در یک run طولانی، هر ۳۰ ثانیه عدد `buf=` خط وضعیت را بنویس | ثابت (مثلاً ~3k) = جریان سالم؛ رشد پیوسته = کمبود واقعی (achieved 8.9k در برابر fs 10k که دیدی) — احتمالاً ریشهٔ ناپایداری نرخ بالا |

**Known open, honest list:** BUG-015 (RMS drift), BUG-019 (closed as CONFIRMED), the 100k pull-rate question, the 200 ms question, forensic FPS §14 (F9), the chart-offset repro, **C03 = the scope's frequency readout at effective (decimated) rates — the next P0**, the R5 DAC-stall snippet, **R273 = the inventory execution continues (A14 the Remove-DC matrix is closed by this round's root; the next P0s: A04 the limit bars, A07 the ENBW audit)**.

---

## Previous card — R271 (the bug-hunt round — the cursor basis fix, the math X fix, the DC peak-chip fix, and the 101-entry inventory)

**What changed, in one breath:** **(۱) کرسرهای A/B زمان دیگر «میاد و میره»:** ریشه پیدا شد — مبنای مختصاتِ لغزش کرسرها span بافر (چند صفحه scrollback) بود در حالی که محور فقط یک صفحهٔ زنده نشان می‌دهد؛ کرسر می‌توانست بیرون از محور به دنیا بیاید (خط SciChart بیرون از بازه نامرئی است = سوسو زدن). حالا مبنا پنجرهٔ دید است، زمان‌های مطلقِ مانده از run قبلی بعد از هر Stop→Run از نو روی قانون ۴۰/۶۰٪ صفحه می‌نشینند و هدف‌ها همیشه داخل پنجره clamp می‌شوند. **(۲) مچ در X-Y:** سورِ کاشتِ لنگر پیدا شد — فرمولی که وسط runِ رولینگ ولی در نمای X-Y اعمال می‌شد، لنگرش از لحظهٔ صفرِ run (اصل مختصات) شروع می‌کرد و trace چند صفحه دورتر می‌افتاد؛ حالا لنگر متعلق به run است نه به نمای فعلی. **(۳) هارمونیک روی فرکانس صفر:** جست‌وجوی پیک، bin صفر (DC) را هم «پیک» می‌شمرد و با DC حذف‌نشده یک چیپ روی 0.0Hz می‌نشست — DC دیگر هرگز پیک نیست. **(۴) مأموریت بزرگ اجرا شد:** `docs/BUG_INVENTORY_R271.md` — **۱۰۱ آیتم** با اولویت FFT → STFT → اسیلوسکوپ، هرکدام با فایل/مکانیزم/چک دقیق؛ شمارش کد مرده هم صادقانه انجام شد (۲ متد + ۱۴ فیلد در ~۲۰ هزار خط: کدبیس تمیز است، باگ‌ها در رفتارند نه در پوسیدگی).

| # | Action | Expected |
|---|--------|----------|
| 0 | Pull → close the exe → **Rebuild** | builds clean |
| 1 | `tests\\run-tests.bat` | `Passed: 2778   Failed: 0` (بدون تغییر — این راند UI بود) — **R271a**: خطای CS0165 ساخت (×۲) از فیکس خود راند اصلاح شد — کامپایلر تو گرفت، حالا چک استاتیک #۱۴۱ کل این کلاس را برای همیشه می‌گیرد — **R271b**: بند R271a در تگ، عملگر زنجیره را با escape یونیکد نوشته بود؛ از اسکن سورس رد شد ولی در اجرا Esc گزارش آن را amp می‌کرد و قانون footer verbatim شکست (۲۷۷۷/۱)؛ متن تگ کلمه گفت و چک #۳۳ حالا مقدار decode شده را می‌سنجد |
| 2 | **کرسرها:** رولینگ 10 kS/s، زمان‌بندی 20 ms/div، تیک A/B time cursors؛ بکششان به لبه‌ها؛ بعد Stop→Run کن (تیک روشن بماند) | هر دو خط همیشه داخل صفحه‌اند — نه سوسو، نه غیبت؛ بعد از run جدید از همان تیک اول روی ۴۰/۶۰٪ صفحه می‌نشینند |
| 3 | **مچ در X-Y:** وسط run رولینگ به X-Y برو، فرمول math (مثلاً CH1+CH2) را Apply کن، به Y-T برگرد | trace از همان لحظه روی لبهٔ زنده است — نه «اون آخر»؛ Pos X لازم نیست |
| 4 | **عددِ گپ مچ (مهم):** رولینگ، فرمول سادهٔ بدون فیلتر (CH1)، زمان‌بندی 20 ms/div — فاصلهٔ انتهای trace مچ تا لبهٔ راست صفحه را به ms بگو | عدد را بفرست — تعیین‌کنندهٔ ریشهٔ «عرض اسکوپ در نمیاد» است (دو کاندید: تاخیر جفت‌سازی یا تاخیر گروهی فیلتر — هر دو در اینونتاری C02) |
| 5 | **پیک DC:** طیف با سیگنال دارای آفست DC و تیک Peak markers | چیپ روی 0 Hz نیست — پیک‌ها فقط تُن‌اند؛ DC خط آفست پنل است |
| 6 | **نرخ پایین:** دیال 1 kS/s رولینگ، CH1=50Hz؛ پنل measurement اسکوپ را ببین | اگر فرکانس هنوز «به هم نمی‌آید»، اسکرین‌شات پنل را بفرست (C03 — موتور اندازه‌گیری زیر نرخ مؤثر) |
| 7 | **ADC 10-bit:** کامبوی رزولوشن را وسط run روی 10 بیت بگذار و بدون توقف ادامه بده؛ بعد Stop→Run | ENOB باید بعد از run جدید به ~10 بیاید؛ اگر روی 12-13 ماند یعنی فلش برد قدیمی است یا تنظیم نرسیده — خط A13 این حالت را صریح می‌گوید (C10) |
| 8 | **اینونتاری را مرور کن:** `docs/BUG_INVENTORY_R271.md` — ۱۰۱ آیتم، اولویت‌بندی‌شده FFT → STFT → اسیلوسکوپ | حکم بده کدام P0ها اول اجرا شوند (پیشنهاد ما: A14 ماتریس Remove DC، بعد C02/C03) |
| 9 | **برای راند بعد:** اجرای اینونتاری از P0ها + اعداد این کارت (گپ مچ، فرکانس نرخ-پایین) | گزارشت سرآغاز موج ۲ است |

**Known open, honest list:** BUG-015 (RMS drift), BUG-019 (closed as CONFIRMED), the 100k pull-rate question, the 200 ms question, forensic FPS §14 (F9), the chart-offset repro, **R271 = the inventory execution (the IFFT/DSP QUALITY rework rides it)**.

---

## Previous card — R270 (the precision round — the window-matched estimator, the unit-bearing SI ticks, the QUALITY v3, the low-rate decimation, the one-window trigger FFT)

**What changed, in one breath:** **(۱) ریشهٔ 48.8 پیدا شد — تخمین‌گرِ همسانِ پنجره:** عددی که دیدی بایاسِ پنجره بود، نه برد — 50Hz با 10 kS/s و block 4096 دقیقاً روی bin 20.48 می‌افتد و تخمین‌گرهای کلاسیک (Jacobsen/Quinn) هستهٔ مستطیلی را فرض می‌کنند: زیر Blackman نیم‌بین خطا می‌دهند (۲۰ × ۲٫۴۴۱ = ۴۸٫۸). تخمین‌گر پیش‌فرض جدید («Window-matched (exact)») لوبِ خودِ پنجره را روی نسبتِ binهای همسایه fit می‌کند — برای همهٔ پنجره‌های cosine-sum دقیق است و ۳ قانون کنسولی همین کیس بنچ تو را پین می‌کنند (→ 50.000 Hz). پنجره‌های پارامتری (Kaiser/Gaussian) صادقانه به Jacobsen برمی‌گردند و می‌گویند. **(۲) هارمونیک‌ها روی f0 درون‌یابی‌شده:** دیگر بایاسِ bin خام به همهٔ ردیف‌های هارمونیک نمی‌چسبد. **(۳) تیک‌های محور واحد گرفتند:** «2 ms»، «5 kHz» — واحد از عنوان محور می‌آید و روی خودِ تیک می‌نشیند (R269 فقط عنوان محور را واحددار کرده بود). **(۴) QUALITY v3:** پاک‌سازی R269 نسبت به پنجره کور بود — گارد ثابت زیر دامنک ۶-بینیِ Blackman و جیب DC که تُنِ bin≈2 را می‌خورد (ENOB منفی‌ات در 100k). حالا گارد عرضِ لوبِ خودِ پنجره است (ENBW-based)، جیب DC هرگز به تُن نمی‌رسد، **ENOB نویز** عدد اصلی پنل است (جواب واقعی سوال ADC، کنار پلاک چاپ می‌شود) و ENOBst با caveat غیرسینوسی برچسب می‌خورد — هارمونیک‌های سیگنال PWM/مربعی SIGNAL اند، نه نویز. **(۵) مسیر نرخ-پایین (خواستهٔ دوبارهٔ تو: «از فرکانس 1 هرتز تا n+1 دقت»):** زیر کف 3.7 kS/s دیگر رد نمی‌شود — برد روی کف می‌ماند و اسکوپ هر D نمونه را به یکی میانگین می‌کند (قانون Hi-Res: نمونهٔ واقعی، نرخ مؤثر صادقانه، فیلتر anti-alias مجانی، نویز به‌اندازهٔ جذر D کمتر)؛ فقط rolling — تریگر هنوز صادقانه رد می‌کند. **(۶) FFT تریگر یک-پنجره:** تشخیص خودت درست بود (هر کپچر < 4096 نمونه) — آنالایزر دقیقاً یک پنجره را تحلیل می‌کند و می‌گوید؛ دوختِ کپچرها طیفِ ساختگی می‌سازد.

| # | Action | Expected |
|---|--------|----------|
| 0 | Pull → close the exe → **Rebuild** | builds clean |
| 1 | `tests\\run-tests.bat` | `Passed: 2778   Failed: 0` (۳ قانون جدید Core — کیس بنچ خودت داخلش پین شده) — **R270a**: قانون کنسولی کارش را کرد — هستهٔ تخمین‌گر علامتِ مرکزچین‌شدن ضرایب را نگرفته بود و همان ۴۸٫۸۲۸ برمی‌گشت (دو قانون FAIL شد، delta=0)؛ هسته حالا مرکزچین است (mirror: 50.000/1234.500). قانون Gen2 سرشماری هم فقط flake بود — baseline شمارندهٔ خالی پشت GC.Collect ایزوله شد |
| 2 | **کیس خودت (48.8):** rolling 10 kS/s، CH1=50Hz؛ FFT: block 4096، Blackman، Remove DC روشن؛ Interpolation = Window-matched (پیش‌فرض جدید) | فرکانس **50.000 Hz** (خطای < 0.05 Hz) — نه 48.8؛ حالا Interpolation را روی Jacobsen بگذار: همان ~48.8 برمی‌گردد (اثباتِ ریشه) |
| 3 | **هارمونیک‌ها:** همان کیس، ردیف‌های هارمونیک پنل را ببین | 150/250 Hz روی f0 درون‌یابی‌شده‌اند — دیگر نیم‌بین شیفت ندارند |
| 4 | **100 kS/s (ENOB منفی‌ات):** همان سیگنال را با نرخ بالا ببین | ENOB نویز مثبت و معنادار — «ENOB … bit (noise; the nameplate says … bit)»؛ جیب DC دیگر تُن را نمی‌خورد و گارد از خودِ پنجره می‌آید |
| 5 | **ENOBst:** پنل Measurement را با سیگنال غیرسینوسی (PWM/مربعی) ببین | «ENOBst … bit (sine-test)» + caveat: این سیگنال سینوس نیست، هارمونیک‌هایش SIGNAL اند نه نویز — عدد نویز همان خط ENOB بالایی است |
| 6 | **نرخ پایین:** دیال را روی 1 kS/s بگذار و در rolling.Run کن | رد نمی‌شود — اعلان «Low-rate mode: the board runs at 3.7 kS/s and the scope decimates ×D … bin = rate/N»؛ نرخ مؤثر صادقانه (قانون Hi-Res) |
| 7 | **FFT تریگر:** حالت triggered با پنجره‌ای کوتاه‌تر از block، پنل live طیف را ببین | Hint: «The triggered window is N samples — analyzing ONE window …» — طیف از یک پنجرهٔ واقعی است، نه دوختِ کپچرها |
| 8 | **واحد روی تیک‌ها:** چارت زمانی اسکوپ و چارت طیف را ببین | هر تیک خودش واحد دارد: «2 ms» / «5 kHz» (واحد از عنوان محور می‌آید) |
| 9 | **برای راند بعد:** هر چیزی از این راند که روی بنچت درست نبود + شروع R271 (بازسازی کیفیت IFFT/DSP طبق حکم قبلی) | گزارشت سرآغاز R271 است |

**Known open, honest list:** BUG-015 (RMS drift), BUG-019 (closed as CONFIRMED), the 100k pull-rate question, the 200 ms question, forensic FPS §14 (F9), the chart-offset repro, **«Remove DC هر بار یه جور» = mitigation شده (گارد پنجره-آگاه + تحلیل یک-پنجره) — اگر باز دیدی repro می‌خواهیم**, **R271 = the IFFT/DSP QUALITY rework**.

---

## Previous card — R269 (the units + trust round — the SI time axis, the raw math seed, the opt-in cursors, the loud rate window, the rolling single, the trigger map, the cleaned QUALITY/ENOB)

**What changed, in one breath:** **(۱) محور X اسکوپ واحد گرفت** — هر خط شبکه مقدارش را با واحدمش می‌نویسد (2 ms، 500 µs…)؛ در X-Y عنوان‌ها ولت می‌شوند. «از این خونه تا اون خونه چقدر» را از خود شبکه بخوان. **(۲) ریشهٔ X مچ در rolling پیدا شد:** بذر لنگر موقعیت فرمول از شمارندهٔ چارت می‌آمد که زیر sinc ×۲/×۴/×۸ متورم و در مودهای نمایشی فریز می‌شود → trace می‌رفت «اون آخر». حالا بذر از شمارندهٔ خام pump می‌آید. **(۳) کرسرهای A/B طیف اختیاری شدند** — تیک «A/B cursors» (پیش‌فرض خاموش) آنها را برمی‌گرداند. **(۴) IFFT قشنگ‌تر:** نارنجی (جواب) ۲ پیکسل توپُر، فیروزه‌ای (مرجع) نازک — در نمای F خط‌چین. **(۵) حلقهٔ live دیگر بی‌صدا نمی‌ماند:** اسکوپ استاپ شده / کانال موردنظر در run نیست / «ring holds X of Y samples» — هر حالت انتظار خودش را با پیشرفتش می‌گوید. **(۶) ENOB قابل‌اعتماد:** ریشهٔ اعداد عجیب (۰٫۰۲ بیت در 14-bit!) دامنک/رختونِ تُن خارج از bin و نشت DC حذف‌نشده بود که همه‌اش «نویز» حساب می‌شد. حالا QUALITY روی طیف تمیزشده اندازه می‌گیرد و می‌گوید چه چیزی را کنار گذاشته؛ تست کنسولی جدید موتور را پین می‌کند (سینوس کوانتیزه‌شدهٔ 10 بیتی → ENOB ≈ 10؛ پایین‌تر از پلاک = زنجیرهٔ آنالوگ، نه ریاضی). **(۷) پنجرهٔ نرخ برد بلند:** 1k/2k/3k همیشه زیر کف 3.7 kS/s برد بود («4 کیلو شد بالاخره» دقیقاً بالای کف!) — حالا Run با پیام روشن رد می‌کند و می‌گوید کار فرکانس-پایین نرخِ پایین نمی‌خواهد (bin = fs/N). **(۸) سینگل در rolling:** فریزِ پنجرهٔ زنده (یا از حالت استاپ: یک پنجره بگیر و خودش بایستد). **(۹) تریگر از داخل فرانت‌اند رد می‌شود:** جعبهٔ سطح با ولت نمایشی حرف می‌زند، مقایسه‌گر روی پین خام است — نگاشت خودکار در همهٔ مسیرهای capture (تست کنسولی: 500V نمایشی → 4.15V پین). **(۱۰) پروندهٔ STFT بسته شد** (حکم شما).

| # | Action | Expected |
|---|--------|----------|
| 0 | Pull → close the exe → **Rebuild** | builds clean |
| 1 | `tests\\run-tests.bat` | `Passed: 2775   Failed: 0` (۲ تست جدید: نگاشت معکوس فرانت‌اند + قانون ENOB) — **R269a**: ترتیب بلاک تست اصلاح شد (قبل از declare شدن hvChan نشسته بود) |
| 2 | **واحد محور:** اسکوپ را در rolling ببین؛ به X-Y سوییچ کن | خطوط شبکهٔ X مقدار+واحد دارند (SI)؛ در X-Y عنوان‌ها ولت می‌شوند |
| 3 | **مچ در rolling:** فرمول math را وسط run بده (با sinc ×2 و بدون آن)؛ Pos Y مچ را بالا بکش | trace مچ از همان لحظه روی کانال‌ها می‌نشیند — نه «اون آخر»؛ Pos X دیگر برای دیدنش لازم نیست |
| 4 | **کرسرها:** در FFT تیک A/B cursors را خاموش/روشن کن | پیش‌فرض: خط‌ها نیستند؛ با تیک برمی‌گردند و Δf می‌دهند |
| 5 | **IFFT:** Apply Mask کن و نمای F و t را ببین | نارنجی توپُرِ ضخیم (جواب) + فیروزه‌ای نازک (مرجع؛ در F خط‌چین) |
| 6 | **حالت‌های live:** mask بزن، اسکوپ را Stop کن؛ کانال live را عوض کن | هر حالت با پیام روشن می‌گوید چرا منتظر است («ring holds X of Y») — دیگر فریز بی‌توضیح نیست |
| 7 | **ENOB:** همان سناریوی 14-bit/10-bit خودت را تکرار کن (با/بدون Remove DC) | عدد ENOB حالا معنادار است و خط assumption می‌گوید DC/دامنک کنار گذاشته شده؛ با Remove DC بهترین عدد |
| 8 | **نرخ پایین:** دیال را روی 1k/2k/3k بگذار و Run | ردِ روشن با نام پنجرهٔ برد (3.7k..2M) و توضیح bin = fs/N |
| 9 | **سینگل rolling:** وسط run رولینگ Single بزن؛ از حالت استاپ هم امتحان کن | running: پنجره همان‌جا فریز می‌شود؛ stopped: یک پنجره می‌گیرد و خودش می‌ایستد |
| 10 | **تریگر با فرانت‌اند:** CH1 را scale=200/offset=−330 کن، سطح تریگر 0V بده | تریگر درست می‌گیرد (جعبه ولت نمایشی است؛ مقایسه‌گر خودش روی مقیاس پین می‌رود) |
| 11 | **برای راند بعد:** هر چیزی از این راند که روی بنچت درست نبود + شروع R270 (بازسازی کیفیت IFFT/DSP طبق حکم قبلی) | گزارشت سرآغاز R270 است |

**Known open, honest list:** BUG-015 (RMS drift), BUG-019 (closed as CONFIRMED), the 100k pull-rate question, the 200 ms question, forensic FPS §14 (F9), **R270 = the IFFT/DSP QUALITY rework + هر چیز از این راند که درست نبود**. **STFT: بسته شد (R269).**

---

## Previous card — R268 (the pair/single round — Pos Y in divisions, the MATH pair, the Single fix, the cross-mode fresh slate, the first-check overview, the dashed before, the always-ENOB)

**What changed, in one breath:** **(۱) جفت‌موقعیت کامل شد** — Pos Y حالا مثل Pos X بر حسب **دیویژن** حرف می‌زند (±۵ دیو، گام ۰٫۱؛ ولتاژش را V/div خودِ کانال می‌سازد؛ اسلایدر قدیمی ±۵V همان مکانیزم بود ولی شبیه نیمهٔ Y دیده نمی‌شد). ریداوت هر دو را می‌گوید: «2.50 div (1.25 V)». AutoScale هم همان‌جا می‌نشد. **(۲) مچ هم جفتش را گرفت:** Math Pos Y (div با V/div خود مچ) + **Math Pos X (div)** جدید — در Rolling هم زنده (re-anchor روی mirror)، آفست فقط روی نمایش می‌نشیند، نه روی هم‌ترازی مچ (قانون BUG-016 دست‌نخورده). **(۳) سینگل درست شد:** بعد از پایان تک‌کاپچر، پنجره دوباره روی صفحه assert می‌شود — دیگر لازم نیست با تیک اوورویو بازی کنی. **(۴) قانون slate تازه:** ریشهٔ «بعد از رولینگ، تریگر خیلی سنگین می‌شود» پیدا شد — رولینگ روی هر خط یک سری FIFO پر و mirror پُر جا می‌گذاشت و مود تریگر هر فریم داده‌های کهنه را دوباره رندر می‌کرد؛ حالا هر run تریگر با ClearAll شروع می‌شود (همان حالت اپ تازه که سریع بود). **(۵) تیک اول اوورویو (پنجرهٔ FFT) درست شد:** ریشه — استریپ داخل canvas عرض-صفر «می‌کشید»، پرچم dirty را می‌خورد و تایمر تا تیک دوم بی‌کار می‌ماند. **(۶) هر دو سیگنال روی چارت طیف، خوانا:** ریشهٔ «فقط رنگش عوض می‌شود» — هر دو همیشه کشیده می‌شدند ولی فیروزه‌ای (قبل) دقیقاً روی نارنجی (بعد) می‌نشست؛ حالا «قبل» **خط‌چین نازک** است: نارنجی توپُر از داخل خط‌چین‌ها دیده می‌شود — دو سیگنال، همیشه جدا. هدر چارت هم زنده نام‌شان می‌برد: «SOLID orange: AFTER · DASHED cyan: BEFORE». **(۷) ENOB همیشه چاپ می‌شود:** ریشهٔ «ADC واقعی اضافه نشده» — خط ENOB هر جا پریست SINAD سیگنال تمیز پیدا نمی‌کرد حذف می‌شد؛ حالا همیشه هست: اندازه‌گیری‌شده، یا سقف پلاک («10 bit max …») با دلیل.

| # | Action | Expected |
|---|--------|----------|
| 0 | Pull → close the exe → **Rebuild** | builds clean |
| 1 | `tests\\run-tests.bat` | `Passed: 2773   Failed: 0` (بدون تغییر — این راند Core را لمس نکرد) |
| 2 | **Pos Y:** هر کانال را با Pos Y بکش؛ V/div را عوض کن | trace به دیو جابه‌جا می‌شود؛ ریداوت div+V می‌گوید؛ بعد از AutoScale هم درست می‌ماند |
| 3 | **جفت مچ:** فرمول math بده؛ Math Pos X/Y را بکش | trace مچ همزمان می‌لغزد؛ هم‌ترازی مچ با کانال‌ها خراب نمی‌شود |
| 4 | **سینگل:** وسط یک run (رولینگ یا تریگر) Single بزن | پنجرهٔ تک‌کاپچر بلافاصله روی چارت اصلی هست — بدون هیچ تیک‌بازی |
| 5 | **نشت بین‌مودی:** رولینگ چند ثانیه → Stop → مود Triggered → Run | تریگر از همان اول سبک است (مثل اپ تازه) — دیگر «سنگین» نمی‌شود |
| 6 | **اوورویوی FFT:** تیک Overview — spectrum / — waveform را بار اول بزن | بار اول هم استریپ پر است (نه بعد از برداشتن/زدن دوباره) |
| 7 | **هر دو سیگنال:** Apply Mask بزن (هر مود نمایشی) | نارنجی توپُر (بعد) + فیروزه‌ای خط‌چین (قبل) — حتی جایی که ماسک باند را دست نمی‌زند، دو خط از هم تفکیک می‌شوند؛ هدر چارت نام‌شان می‌برد |
| 8 | **ENOB:** پنل Measurement را با سیگنال واقعی برد ببین | خط ENOB همیشه هست: اندازه‌گیری‌شده، یا «N bit max» با دلیل کوتاه؛ خط SNR/SINAD هم به‌جای حذف، دلیلش را می‌گوید |
| 9 | **برای راند بعد:** اگر بعد از «تریگر → رولینگ» هنوز FFT کند بود، **F9** را بزن و لاگ FPS را بفرست (بخش ۱۴) — ریشه‌یابی بدون عدد شروع نمی‌شود | گزارشت + لاگ F9 سرآغاز R269 است |

**Known open, honest list:** BUG-015 (RMS drift), BUG-019 (closed as CONFIRMED), the 100k pull-rate question, the 200 ms question, forensic FPS §14 (حالا با کارت F9), **R269 = the IFFT/DSP QUALITY rework (reopened by ENF) + هر چیز از این راند که روی بنچت درست نبود**.

---

## Previous card — R267 (the ergonomics + front-end round — the wide dial, the left display deck, the position PAIR, the external Scale/Offset, both signals on the spectrum, the QUALITY block)

**What changed, in one breath:** **(۱) دیال نرخ** به ردیف تمام-عرض خودش رفت، زیر ردیف acquisition — اسلایدرها با پنجره **کش می‌آیند** (ستون‌های ستاره‌ای؛ دیگر ۱۱۲/۸۸ پیکسل نیستند). **(۲) ستون چپ** زیر s/div دیگر خالی نیست: Trend Vpp، Ref A، Zoom A–B، Auto-scale، Overview و رکوردر آنجا نشستند — ردیف دِک بالا جا برای خودش پیدا کرد. **(۳) جفت‌موقعیت هر کانال:** Position عمودی که بود + **Pos X (div)** جدید (±۵ دیویژن، گام ۰٫۱) — در Rolling هم زنده است (trace روی mirror خودش دوباره لنگر می‌اندازد، وسط اجرا) و در Triggered هم پنجره جابه‌جا می‌شود؛ دو سیگنال را روی هم بگذار یا کنار هم. **(۴) فرانت‌اند خارجی — سفارش ۱۰۰۰ ولت:** هر کانال یک **Scale (×)** و یک **Offset (V)** گرفت: `v = raw × probe × scale + offset`، قبل از coupling. مثال خودت: ریل ±۵۰۰V پشت مقسوم‌کنندهٔ ÷۲۰۰ با بایاس +۱٫۶۵V روی ADC تک‌قطبی → **scale = 200، offset = −330** (دقت کامل دوبل — هزارم‌ها زنده‌اند). نامعتبر → مقدار قبلی می‌ماند با پیام صادقانه. Session هم ذخیره‌اش می‌کند. **(۵) هر دو سیگنال روی اسپکتروم dB:** در مودهای Bars و Comb، trace «قبل» حالا به‌صورت خط نازک سایه‌دار فیروزه‌ای (dashed cyan) کنار بعد کشیده می‌شود — ریشهٔ «روی Chart بالایی فقط یک سیگنال هست» همین بود: آن مودها فقط بعد را می‌کشیدند. مود Trace هم قبلاً و حالا هر دو را دارد (سرتیتر چارت رنگ‌ها را می‌گوید). **(۶) بلوک QUALITY در Measurement:** SNR و SINAD اندازه‌گیری‌شده + **ENOB — بیت مؤثر واقعی به زبان ساده**: «ENOB 11.9 bit (the measured effective bits; the nameplate says 16)» — دیگر سواد ریاضی لازم نیست. **(۷) ردیف گزینه‌های FFT** (Display و تیک‌ها و Waveform X) حالا WrapPanel است — در عرض پنجره می‌شکند، نه تا ته؛ و هدر چارت پایینی **واحد فعلی‌اش را نام می‌برد** (t یا Hz).

| # | Action | Expected |
|---|--------|----------|
| 0 | Pull → close the exe → **Rebuild** | builds clean — **R267a**: اگر هنوز چیزی قرمز بود کل لیست را بفرست (این بار خطای SciChart/WPF که کامپایلرِ من نمی‌دید گرفت؛ ریشه‌یابی شد، نه فقط صرفاً فیکس) |
| 1 | `tests\\run-tests.bat` | `Passed: 2773   Failed: 0` (2770 + ۳ تست فرانت‌اند خارجی) |
| 2 | **دیال نرخ:** به ردیف زیر acquisition نگاه کن؛ اسلایدرها را بکش | پهن و راحت؛ با کشیدن پنجره بازتر می‌شوند؛ ردیف acquisition (که پسندیدی) شکل خودش را دارد |
| 3 | **ستون چپ:** Trend / Ref A / Zoom / Auto-scale / Overview / Record | همه زیر s/div در ستون چپ‌اند؛ دکمه Stop دیگر همسایهٔ چسبیده‌ای ندارد |
| 4 | **جفت‌موقعیت:** Rolling → با Pos X هر دو کانال را جابه‌جا کن؛ CH2 را روی CH1 بینداز | trace همزمان با کشیدن اسلایدر می‌لغزد (re-anchor روی mirror)؛ در Triggered هم پنجره‌ها شیفت می‌خورند؛ Position عمودی مثل قبل |
| 5 | **فرانت‌اند خارجی:** CH1 را Scale=200 و Offset=−330 بگذار؛ شبیه‌ساز را روی سیگنال بگذار و ریل ±۵۰۰V را با مقسوم‌کننده شبیه‌سازی کن | نمایش/اندازه‌گیری‌ها ولتاژ واقعی نوک پروب را می‌گویند (نه ولتاژ پین ADC)؛ مقدار نامعتبر رد می‌شود با پیام |
| 6 | **هر دو سیگنال:** Display را روی Bars (یا Harmonic comb) بگذار → ماسک Apply کن | کنار میله‌ها/شانه، trace «قبل» به‌صورت خط چین فیروزه‌ای هست — دیگر «فقط یک سیگنال» نیست؛ مود Trace هم مثل قبل هر دو را دارد |
| 7 | **QUALITY:** پنل Measurement را ببین | بخش QUALITY: SNR، SINAD، و «ENOB … bit (the measured effective bits; the nameplate says 16)» — پاسخ سؤال «چند بیت واقعی دارم؟» روی صفحه |
| 8 | **پنل FFT:** عرض پنل را جمع کن | ردیف تیک‌ها می‌شکند و می‌رود خط بعد؛ چارت پایینی در هدرش می‌گوید t است یا Hz |
| 9 | **برای راند بعد:** چیدمان تازه را بگرد؛ هر چیزی عجیب نشست بگو — و سپس بازسازی کیفیت IFFT/DSP (R268) | گزارشت سرآغاز R268 است |

**Known open, honest list:** BUG-015 (RMS drift), BUG-019 (closed as CONFIRMED), the 100k pull-rate question, the 200 ms question, forensic FPS §14, **R268 = the IFFT/DSP QUALITY rework (reopened by ENF)**.

---

## Previous card — R266 (the display round — the level fit under a mask, the optional peak chips, the default-width measurements, the waveform X unit, the LOG RATE DIAL, the IFFT precision audit)

**What changed, in one breath:** اول و مهم‌ترین: **پنل IFFT در رییل‌تایم اعمال می‌شود — روی بنچ تو تأیید شد.** این راند بقیهٔ فهرستت است: **(۱) محور Level زیر ماسک:** ریشه پیدا شد — هنگام اعمال ماسک، چارت دو trace دارد (بعد و قبل) ولی تناسب محور فقط به «بعد» نگاه می‌کرد؛ ماسکی که تون اصلی را می‌برد سقف را زیر برجِ trace قبلی می‌انداخت و میانهٔ کفِ طیفِ ماسک‌شده فرومی‌ریخت (نصف binها صفرند — میانه ماسک را می‌سنجد نه سیگنال را) و کل بازه به سقف ۱۶۰ دسی‌بل کشیده می‌شد: همهٔ چیز له می‌شد. حالا سقف از بلندترِ آن دو trace و کف از میانهٔ طیفِ «قبل» گرفته می‌شود — نوار عبور و trace اصلی کاملاً خوانا می‌مانند؛ نوار حذف‌شده صادقانه از پایین بیرون می‌افتد (که همان قت‌شدنی است که در Overview می‌دیدی). **(۲) مارکرهای خودکار هارمونیک‌ها** (پنج پیک برتر) حالا با تیک «Peak markers» روشن می‌شوند — پیش‌فرض خاموش؛ مارکرهای خودت (M1..M12) و کرسرهای A/B همیشه در دسترس‌اند. **(۳) پنل Measurement:** همهٔ خط‌ها به عرض پیش‌فرض پنل محدود شدند (یادداشت‌ها خط خودشان را گرفتند) و متن‌ها روی کارتِ کنتراست نشستند (قاب + پرکردنهٔ ملایم) — دیگر لازم نیست پنل را بکشی تا یک خط خوانا شود. **(۴) واحد X چارت Waveform:** کمبوی «Waveform X» — Time (s) یا Frequency (Hz): نمای F همان زوج قبل/بعدِ چارت بالا را با ارتفاع کامل پنل پایین می‌آورد و محور X سرتاسری ۰ تا fs/2 پین می‌شود (نیکوئیست لبه است). **(۵) دیال لگاریتمی نرخ نمونه‌برداری:** کمبوی Rate بازنشسته شد — حالا دو اسلایدر: **پلهٔ دهه** (۱۰^۰ تا ۱۰^۱۰ هرتز = ۱ هرتز تا ۱۰ گیگاهرتز) **× دستگیرهٔ مانتیس** (×۱٫۰ تا ×۹٫۹ با گام ۰٫۱) + نمایش زندهٔ SI — هر نرخی از ۱٫۰ هرتز تا ۹٫۹ گیگاهرتز: ۱۵ هرتز، ۱۰۰ هرتز، ۱ کیلو، ۵ کیلو… پروتکل و فرمت session دست‌نخورده ماندند (مقدار می‌روید، نه ایندکس). پنجرهٔ واقعی برد (۳٫۷ کیلو تا ۲ مگا S/s) سرِ Run صادقانه اعمال می‌شود (خارجش رد با ذکر حد)؛ شبیه‌ساز کل بازه را می‌پذیرد. نرخ پایین = دقت فرکانسی FFT (bin = fs/N: با ۱۰۰ S/s و بلاک ۴۰۹۶، تفکیک ۲۴ میلی‌هرتز). **(۶) دقت IFFT در کنسول پین شد:** دو تون روی binهای دقیق؛ صفرکردن bin یکی، دیگری باید بیت‌به‌بیت برگردد (خطای < 1e-9) — هر خطای مقیاس/تقارن/نرمال‌سازی در این عدد می‌نشیند.

| # | Action | Expected |
|---|--------|----------|
| 0 | Pull → close the exe → **Rebuild** | builds clean |
| 1 | `tests\\run-tests.bat` | `Passed: 2770   Failed: 0` (2769 + ۱ تست قانون دقت IFFT) |
| 2 | **آزمون بحرانی — نمای ماسک‌شده:** Live → ماسکی بزن که تون اصلی را بردارد (high-pass یا notch روی فاندامنتال) → به محور Level نگاه کن | هر دو trace (قبل و بعد) کامل داخل تصویرند؛ نوار عبور خواناست؛ باریکهٔ حذف‌شده از پایین بیرون می‌افتد و دیگر کل نمایی «میره پایین و معلوم نیست» نیست |
| 3 | **تیک Peak markers:** پیش‌فرض خاموش است؛ روشنش کن و خاموش | خاموش = بدون چیپ‌های پیک روی هارمونیک‌ها؛ روشن = پنج پیک برتر با برچسب؛ M1..M12 و کرسرهای A/B در هر دو حالت کار می‌کنند |
| 4 | **پنل Measurement:** بدون کشیدن پنل/پنجره، خوانا باشد | همهٔ خط‌ها در عرض پیش‌فرض جا می‌شوند؛ متن‌ها روی کارت کنتراست واضح‌اند؛ یادداشت‌ها خط خودشان را دارند |
| 5 | **Waveform X → Frequency (Hz):** در گزینه‌های FFT کمبو را عوض کن | چارت پایین طیف قبل/بعد را با ارتفاع کامل می‌آورد؛ محور X سرتاسری ۰ تا fs/2؛ برگشت به Time بی‌نقص است |
| 6 | **دیال نرخ:** اسلایدر دهه را روی ۲ (×100) و مانتیس روی ×1.0 بگذار → Run (شبیه‌ساز) | نمایش زنده «100 S/s»؛ با بلاک بزرگ FFT، تفکیک فرکانسی میلی‌هرتزی؛ سپس 15 Hz (دهه ۱، مانتیس ×1.5)؛ 2.5 MHz پیش‌فرض با دهه ۶ و مانتیس ×2.5 |
| 7 | **دیال + برد واقعی:** با برد ENF یک نرخ خارج از پنجرهٔ واقعی (مثلاً 100 Hz) بزن → Run | رد صادقانه با ذکر حد (3.7 kS/s..2.0 MS/s) — بی‌سروصدا ۱۶ بیت/نرخ دیگر نمی‌گیرد |
| 8 | **برای راند بعد:** حالا که پنل زنده، دقیق و خواناست — بگو **کیفیت** چه چیزی هنوز بد است (شکل بازسازی؟ رفتار ماسک خاص؟) | سرآغاز بازسازی کامل R267 است |

**Known open, honest list:** BUG-015 (RMS drift), BUG-019 (closed as CONFIRMED), the 100k pull-rate question, the 200 ms question, forensic FPS §14, **R267 = the IFFT/DSP QUALITY rework (reopened by ENF)**.

---

## Previous card — R265 (the IFFT realtime round — the one-sided gate, the off-switch, the ADC register readback, the Auto-scale Y move)

**What changed, in one breath:** **(۱) ریشهٔ واقعی «یه لحظه میاد و می‌ره» بالاخره پیدا شد — و اعتراف صادقانه: ماسک live از راند R260 تا امروز در گیت ورودی مُرده بود.** مقایسهٔ طول‌ها بود: ماسک یک‌طرفه است (N/2+1) ولی گیت آن را با ترنسفورم کامل (N) مقایسه می‌کرد — هیچ‌وقت برابر نمی‌شد، پس هر فریم ماسک را با پیام دروغگو («bins معنایشان عوض شده») بازنشست می‌کرد. رندر خود دکمهٔ Apply تنها لحظه‌ای بود که ماسک را می‌دیدی. حالا گیت با طول یک‌طرفهٔ ادیتور مقایسه می‌کند. **(۲) کلید خاموش هم شکسته بود:** بعد از اولین فریم سواری، Undo هیچ step نداشت (فریم‌های سواری undo history را آلوده نمی‌کنند) و کاری نمی‌کرد — حالا Undo حین سواری یعنی «ماسک را بردار». **(۳) کمربندها:** اگر وسط محاسبهٔ یک فریم Undo/Reset بزنی، دیگر هیچ استثنایی رفرش live را برای همیشه نمی‌کشد (همان کلاس قاتل R264، این بار قبل از گاز گرفتن بسته شد). **(۴) ADC — «مطمئن بشیم»:** فریم‌ور حالا بعد از نوشتنِ resolution، **رجیستر واقعی ADC را پس می‌خواند** و اگر نگرفته باشد از اجرا سر باز می‌زند — یعنی جریانِ در حال اجرا خودش سند است که رجیستر روی همان رزولوشن است. تست‌های host: **۸۸/۸۸** (آرم ۱۰بیتی روی هر سه ADC خوانده می‌شود؛ write خراب → رد؛ آرم تمیز بعدش اجرا می‌شود). **⚠️ برد را با فریم‌ور این ریپو ریفلش کن** — فریم‌ور قدیمی SET را قبول می‌کند ولی بی‌صدا ۱۶ بیت نمونه می‌گیرد. **(۵) ENOB ~۹ که خودت دیدی منطقی است و ابزار راست می‌گوید:** ۱۶ بیت اسمی ≠ بیت مؤثر (اعوجاج + نویز + jitter می‌خورند؛ SQNR=6.02N+1.76 عدد ایدئال است). **(۶) Auto-scale Y از ردیف acquisition رفت کنار Zoom/Overview در ردیف display** — دیگر زیر دکمهٔ Stop نمی‌چسبد؛ ردیف acquisition که پسندیدی دست‌نخورده ماند.

| # | Action | Expected |
|---|--------|----------|
| 0 | Pull → close the exe → **Rebuild** → و **برد را ریفلش کن** (فایل‌های firmware/enf) | builds clean؛ فریم‌ور جدید روی برد |
| 1 | `tests\\run-tests.bat` | `Passed: 2769   Failed: 0` (2768 + ۱ تست قانون طولِ گیت). اگر در اجرای قبلی FAIL «Mask length must be N/2+1» دیدی: باگ در **خودِ تستِ R264** بود (ماسک تست را با اندازهٔ غلط می‌ساخت — هیچ‌جا اجرا نشده بود و ماشین تو اولین اجراکننده بود)؛ فیکس شد و بقیهٔ همان case هم حالا اجرا می‌شود |
| 2 | **آزمون بحرانی — ماسک live:** Live → یک ماسک بزن (مثلاً notch روی تون اصلی) → **۳۰+ ثانیه صبر کن** | طیف فیلترشده + نوارهای نارنجی/سایه‌ها + پنل diff (اعداد RMS/error) **می‌مانند و هر فریم تازه می‌شوند** — دیگر «میاد و می‌ره» ندارد؛ این اولین بیلدی است که ماسک live واقعاً روی آن اجرا می‌شود |
| 3 | **کلید خاموش:** حین سواریِ ماسک، Undo و Reset editor را بزن | هر دو ماسک را برمی‌دارند و جریان live بلافاصله تمیز ادامه می‌دهد (Undo در بیلدهای قبل، بعد از اولین فریم هیچ کاری نمی‌کرد) |
| 4 | **ماسک دومی حین سواری:** با ماسک اول روشن، یک ماسک دیگر Apply کن | ماسک جدید جایگزین می‌شود (جمع نمی‌شود)؛ فریم‌های بعدی فقط ماسک جدید را می‌گیرند |
| 5 | **ADC — سند رجیستر:** بعد از ریفلش، 12 bit را بزن → Run → پنل FFT | اجرا یعنی رجیستر واقعاً ۱۲ بیت است (فریم‌ور قبل از استارت رجیستر را می‌خواند؛ نگرفته بود اجرا نمی‌شد)؛ ENOB عدد صادقانه (~۹-۱۲)؛ با 8 bit کف نویز FFT محسوس بالا می‌رود |
| 6 | **Auto-scale Y:** به ردیف پایین‌تر (کنار Zoom A–B و Overview) نگاه کن | چک‌باکس دیگر زیر دکمهٔ Stop نچسبیده؛ ردیف acquisition (که پسندیدی) دست‌نخورده |
| 7 | **برای راند بعد — کیفیت IFFT:** حالا که پنل زنده است، روی همین بیلد بگو **چه چیزی** هنوز بد است: شکل موج بازسازی‌شده؟ اعداد diff؟ رفتار ماسک‌های خاص؟ | گزارشت سرآغاز بازسازی کامل R266 است — این راند رفتار را زنده کرد؛ راند بعد کیفیت را |

**Known open, honest list:** BUG-015 (RMS drift), BUG-019 (closed as CONFIRMED), the 100k pull-rate question, the 200 ms question, forensic FPS §14, **R266 = the IFFT/DSP QUALITY rework (reopened by ENF — now on a live panel)**.

---

## Previous card — R264 (the realtime round — the math anchor, the draggable cursors, the mask that finally lives, the overview checkboxes, the FULL ADC chain)

**What changed, in one breath:** **(۱) کانال MATH در Rolling، وسط اجرا هم درست جا می‌افتد:** ریشه پیدا شد — صف‌های math هنگام اعمالِ وسطِ اجرا از صفر متولد می‌شدند در حالی که کانال‌ها میلیون‌ها نمونه جلوتر بودند؛ trace به ابتدای run لنگر می‌انداخت («اون ته ته»). حالا صف‌ها جایگاه فعلی جریان کانال‌ها را به ارث می‌برند و اولین خروجی دقیقاً روی لبهٔ زنده می‌نشیند. **(۲) مارکرهای آبی (کرسرهای A/B) حالا در live هم قابل کشیدن‌اند:** SetCursors هر بار کرسرها را خراب می‌کرد و از نو می‌ساخت و FFT هر فریم صدایش می‌زد — هدفِ درگ زیر انگشت نابود می‌شد. حالا شکلِ unchanged یعنی فقط جابه‌جایی. **(۳) قاتل ماسکِ live پیدا شد (بزرگ‌ترین این راند):** پنل diff فریمِ اصلی را می‌خواند که در مسیر live تهی (null) بود → استثنا وسط commit → پرچم تحلیل هرگز ریست نمی‌شد → رفرش live برای همیشه می‌مرد. دقیقاً «یک لحظه میاد و بعدش هیچی». سه اصلاح: فریم اصلی هم حالا روی worker محاسبه می‌شود؛ هر فریم آرایهٔ تازه می‌گیرد (بافر مشترک زیر worker پاره می‌شد)؛ و ماسکِ سواری دیگر undo history را آلوده نمی‌کند. **(۴) تیک‌های Overview برای هر دو چارت FFT:** هر دو به‌طور پیش‌فرض خاموش‌اند (هزینهٔ رندر صفر)؛ با تیک روشن می‌شوند. **(۵) ADC کامل شد — از نرم‌افزار تا رجیستر واقعی:** کشف مهم: فیلد resolution در پروتکل از روز اول وجود داشت ولی PC همیشه ۱۶ می‌فرستاد و فریم‌ور ADC را هاردکد ۱۶بیت نگه داشته بود. حالا: کمبو (نام‌های بومی H7: **۸/۱۰/۱۲/۱۴/۱۶ بیت** — حالت ۶بیتی روی این سیلیکون وجود ندارد، صادقانه گفتیم) → درخواست → پیلود SET (فیلد TagResolution) → `engine_start(rate, resolution)` فریم‌ور → **رجیستر واقعی Resolution آی‌سی‌اِی‌دی** + نرمال‌سازی کد به کانتینر ۱۶بیتی (قانون ولت‌ها ثابت می‌ماند؛ بیت کمتر = کوانتیزاسیون واقعی — کف نویز FFT واقعاً بالا می‌رود). تست‌های فریم‌ور: ۸۵/۸۵ (gcc همین‌جا سبز شد). **⚠️ برای اعمال روی سخت‌افزار، برد را با فریم‌ور همین ریپو ریفلش کن.**

| # | Action | Expected |
|---|--------|----------|
| 0 | Pull → close the exe → **Rebuild** → و **برد را با فریم‌ور همین ریپو ریفلش کن** (فایل‌های firmware/enf) | builds clean؛ فریم‌ور جدید روی برد |
| 1 | `tests\\run-tests.bat` | `Passed: 2768   Failed: 0` (2765 + ۲ تست پروتکل resolution + ۱ تست ماسک بدون undo) |
| 2 | **MATH وسط اجرا:** در حالت Rolling یک فرمول بزن (Apply) بدون Stop | trace ریاضی از همان لحظه، روی لبهٔ زندهٔ چارت ظاهر می‌شود و با جریان می‌رود — دیگر «ته چارت با شیب عجیب» نیست؛ Stop/Run هم مثل قبل سالم است |
| 3 | **کرسرهای آبی در live:** FFT → Live → خطوط A/B را بکش | حین live هم روان جابه‌جا می‌شوند و readout فرکانس/دسی‌بل زیر چارت به‌روز می‌شود (قبلاً فقط بعد از استاپ کار می‌کردند) |
| 4 | **ماسک live (آزمون بحرانی):** روی live ماسک Apply بزن و ۳۰+ ثانیه صبر کن؛ Undo/Reset و تغییر Block را هم امتحان کن | طیف فیلترشده **می‌ماند و هر فریم تازه می‌شود**؛ نواحی سایه‌دار می‌مانند؛ orange (IFFT) زنده است؛ دکمهٔ Undo دیگر «یک فریم ماسک» را برنمی‌گرداند (تاریخچهٔ undo پاک می‌ماند)؛ تغییر Block فقط با پیام صادقانه ماسک را برمی‌دارد |
| 5 | **تیک‌های Overview:** در پنل FFT دو چک‌باکس Overview (spectrum / waveform) — هر دو خاموش | چارت‌ها بدون نوار مینی باز می‌شوند (پیش‌فرض خاموش، هزینه صفر)؛ تیک بزنی نوار می‌آید؛ برداری می‌رود و تایمرش می‌ایستد |
| 6 | **ADC — زنجیرهٔ کامل:** برد را ریفلش کن → کمبوی ADC را روی **12 bit** بگذار → Run → به FFT نگاه کن | hint می‌گوید زنجیرهٔ کامل؛ طیف کف نویز واقعاً بالاتر می‌رود (کوانتیزاسیون ۱۲بیتی واقعی)؛ خط ADC پنل FFT می‌گوید 12 bit · SQNR 74.2 dB؛ preset THD+N عدد ENOB واقعی (~12) می‌دهد. با 8 bit کف نویز خیلی بالاتر و فرمت سیم I8 |
| 7 | **ADC — رد کردن غیربومی:** (فقط اگر خواستی) با نرم‌افزار قدیمی یا مقدار دستی نادرست | مقادیر غیر از ۸/۱۰/۱۲/۱۴/۱۶ با پیام صریح رد می‌شوند (روی H7 حالت ۶بیتی وجود ندارد — لیست صادقانه همان پنج مقدار بومی است) |
| 8 | **مقایسهٔ ۱۶ در برابر ۸:** همان سیگنال را یک بار 16 bit و یک بار 8 bit بگیر و FFT هر دو را ببین | تفاوت کف نویز واضح است (حدود ۴۸ دسی‌بل جابجایی SQNR) — این دیگر برچسب نیست، سخت‌افزار واقعاً با رزولوشن دیگری نمونه می‌گیرد |
| 9 | **برای راند بعد:** ماسک/IFFT را دوباره باز کرده‌ای — روی همین بیلد با یک نمونهٔ واقعی بگو دقیقاً چه چیزی هنوز بد است (شکل موج بازسازی؟ اعداد diff؟ رفتار خاصی؟) | گزارشت سرآغاز بازسازی کامل R265 است |

**Known open, honest list:** BUG-015 (RMS drift), BUG-019 (closed as CONFIRMED), the 100k pull-rate question, the 200 ms question, forensic FPS §14, **R265 = the masks+IFFT rework (reopened by ENF)**.

---

## Previous card — R263 (the reachability round — the comb that was never reaching the screen, the draggable cursors, the honest ADC)

**What changed, in one breath:** **(۱) چارت شانه‌ای سرانجام واقعاً می‌آید — ریشه پیدا شد:** شاخهٔ نمایش میله‌ها شرطش `_displayMode > 0` بود که مود ۳ را هم می‌بلعید؛ یعنی کد شانه از روز اول **کد مرده** بود و هر سه راند فقط میله‌های ۴۸تایی (مستطیل) رندر می‌شد. حالا میله‌ها فقط مود ۱ و ۲ را می‌گیرند و شانه بالاخره رندر می‌شود: برای هر هارمونیک یک سوزن تک‌نمونه‌ای روی فرکانس خودش. **(۲) مارکرهای آبی (کرسرهای A/B) دوباره قابل کشیدن‌اند:** باگ R262 من بود — پاک‌کردن مارکرها هر فریم کل annotation های چارت را نابود می‌کرد، از جمله خود کرسرها را زیر انگشت شما. حالا هر خانوادهٔ مارکر (نقطه‌ای/ناحیه‌ای/راهنما) گروه ردیابی‌شدهٔ خودش را دارد و کرسرها هرگز دست نمی‌خورند. **(۳) سایهٔ نواحی ماسک می‌ماند:** همان پاک‌کردن کلی، نوارهای سایهٔ ماسک را هم هر فریم پاک می‌کرد — دلیل اینکه «میاد و می‌ره» می‌دیدی (دادهٔ طیف فیلتر می‌شد ولی هیچ نشانه‌ای از آن روی صفحه نمی‌ماند). حالا می‌ماند. **(۴) آن یک FAIL کنسول تقصیر تست خودم بود:** دامنهٔ پخش‌شدگی از صفر شروع می‌شد در حالی که همیشه زیر قله است — هر دو صفر خوانده می‌شد و قانون هیچ‌وقت مقایسه نمی‌کرد. درست شد؛ انتظار ۲۷۶۵/۰. **(۵) ADC صادقانه شد:** جواب سؤالت: بله، فعلاً نمایشی/محاسباتی است — به سخت‌افزار فرمان نمی‌دهد. الان خود tooltip هم همین را صریح می‌گوید؛ فرمان واقعی به رجیستر ADC در راند پروتکل سخت‌افزار انجام می‌شود (پلت‌لود SET مثل rate یک فیلد resolution می‌گیرد و فریم‌ور تو اعمالش می‌کند). **(۶) DSP طبق دستور شما موقتاً بسته است** (ماسک/IFFT) — تا هر وقت خودت باز کنی؛ فقط رگرسیون رندرِ نواحی که تقصیر من بود اصلاح شد.

| # | Action | Expected |
|---|--------|----------|
| 0 | Pull → close the exe → Rebuild (clean bin/obj) | builds clean |
| 1 | `tests\\run-tests.bat` | `Passed: 2765   Failed: 0` (the leakage test now really compares — Rect −14 dB vs Hann −31 dB) |
| 2 | **چارت شانه (آزمون اصلی):** FFT → Display → **Harmonic comb** روی سیگنال هارمونیک‌دار (موج مربعی یا ۵۰Hz آشفته) | **این بار واقعاً سوزن می‌بینی:** برای هر هارمونیک یک خط عمودی نازک روی فرکانس خودش (استم متلب) — دیگر مستطیل/میله نیست. اگر باز هم مستطیل دیدی، اسکرین‌شات بفرست |
| 3 | **کرسرهای آبی:** در چارت FFT خطوط A/B را با موس بگیر و بکش (حین live) | قابل کشیدن‌اند و می‌مانند — دیگر با هر فریم نابود نمی‌شوند؛ readout فرکانس/دسی‌بل زیر چارت به‌روز می‌شود |
| 4 | **نواحی ماسک می‌ماند:** Apply mask بزن (حین live) و نگاه کن | نوارهای سایهٔ نارنجی stop-band روی طیف **می‌مانند** (قبلاً یک لحظه می‌آمدند و پاک می‌شدند)؛ خطوط چین‌دار مرزها + برچسب‌ها می‌مانند |
| 5 | **ADC:** کمبوی ADC → مقدار دلخواه → ماوس را روی کمبو نگه دار و hint اسکوپ را بخوان | tooltip صادقانه می‌گوید: فعلاً display + metrology (خط ADC پنل FFT و ENOB)؛ فرمان به رجیستر واقعی ADC در راند پروتکل سخت‌افزار |
| 6 | **DSP بسته است:** طبق تصمیم خودت، بخش ماسک/IFFT فعلاً دست نمی‌خورد | — (اگر بعداً باز کردی، فقط بگو کدام قسمتش برایت مهم‌تر است تا از همان شروع کنیم) |

**Known open, honest list:** BUG-015 (RMS drift), BUG-019 (closed as CONFIRMED), the 100k pull-rate question, the 200 ms question, forensic FPS §14, **the DSP (masks+IFFT) topic PARKED by ENF until he reopens it**, the hardware-protocol round (the ADC resolution field) when he's ready.

---

## Previous card — R262 (the mixed round — the markers' fix, the overview toggle, the mask that finally stays, the true needle, the STFT closing proof, the ADC start)

**What changed, in one breath:** **(1) مارکرهای FFT درست شد — ریشه پیدا شد:** چیپ‌های مارکر روی هر فریم live روی قبلی‌ها انباشته می‌شدند (برچسب‌ها روی هم، جدول ناخوانا، یک نشتی رندر). حالا هر فریم اول پاک می‌کند بعد می‌کشد. **(2) مینی‌چارت Overview زیر چارت اسکوپ قابل خاموش‌شدن است:** چک‌باکس **Overview** کنار دکمهٔ Zoom A–B — خاموش = نوار مخفی **و** تایمر ۲۵۰ms بازکشیدنش متوقف (در Rolling همین بازکشیدنِ هر ۲۵۰ms روی کل بافر عمیق هزینهٔ FPS واقعی بود؛ برای همین Trigger روون‌تر حس می‌شد). با بستن برنامه هم حفظ می‌شود. **(3) ماسک live این بار واقعا می‌ماند:** ریشهٔ دوم پیدا شد — ماسک معمولاً روی بلاکِ نصفهٔ دورهٔ گرم‌شدن جریان اعمال می‌شد و شرط بازنشستن R261 همان اول آن را برمی‌داشت. حالا شبکهٔ سواری همان N خودِ ماسک است (هرگز کوچک نمی‌شود)، فقط حرکت دادن Block size یا تغییر sample rate واقعی آن را برمی‌دارد، و اگر داده کم است قاب آخر می‌ماند و صبر می‌کند. **(4) سوزن واقعی:** هر هارمونیک فقط یک نمونه در سطح — یک خط عمودی نازک خالص روی فرکانس خودش (استمِ متلب)، بدون هیچ سقف تخت. **(5) مارکر STFT هنگام live قابل گرفتن است:** به محض گرفتن مارکر، نما MANUAL می‌شود و محورها ثابت می‌مانند — آبشار زیر محور می‌گذرد و مارکر زیر انگشت شما می‌ماند (Fit همه‌چیز را برمی‌گرداند). **(6) باتری جمع‌بندی STFT (+۴ تست کنسول):** هر خانوادهٔ ویندو (Rect تا Gaussian) در هر فریم دامنهٔ کالیبره را می‌خواند؛ قانون leakage (دامنهٔ Hann ≥12dB زیر Rect)؛ قانون زمان (بورست یک‌پنجره‌ای دقیقاً در فریم‌های هم‌پوشان)؛ قانون Remove DC. **(7) شروع ADC:** کمبوی **ADC** (۶ تا ۱۶ بیت) در ردیف Rate اسکوپ — پنل FFT خط «— ADC —» می‌گیرد (SQNR تمام‌مقیاس = 6.02N+1.76 و ENOB) و preset تِی‌اچ‌دی+N حالا **ENOB = (SINAD−1.76)/6.02** را هم می‌گوید؛ قانون کوانتیزاسیون با تست کنسول پین شد. **(۸) معنی α و β و σ** حالا در tooltip خودشان به زبان ساده نوشته شده (β = قرقرهٔ sidelobe؛ α = قرقرهٔ حافظهٔ میانگین؛ σ = پهنای زنگ گاوسی).

| # | Action | Expected |
|---|--------|----------|
| 0 | Pull → close the exe → Rebuild (clean bin/obj) | builds clean |
| 1 | `tests\\run-tests.bat` | `Passed: 2765   Failed: 0` (2760 + 4 STFT battery + 1 quantization; a different number → report only the number) |
| 2 | **مارکرهای FFT:** Live روی هر سیگنالی → دکمه‌های Peak و ◀Peak/Peak▶ را چند بار بزن و ۳۰ ثانیه live بگذرد | چیپ‌های مارکر تمیز می‌مانند — روی هر فریم فقط مارکرهای همان فریم؛ دیگر انبوه و روی‌هم نمی‌شوند؛ جدول M1..M12 خوانا |
| 3 | **Overview خاموش:** در اسکوپ Rolling برو؛ چک‌باکس Overview را بردار و ۱۵ ثانیه نگاه کن | نوار مینی‌چارت پایین چارت مخفی می‌شود و **FPS محسوس بهتر می‌شود**؛ تیک بزنی برمی‌گردد؛ با بستن/باز کردن برنامه حفظ می‌شود |
| 4 | **ماسک می‌ماند (آزمون بحرانی):** live (به‌خصوص در Trigger یا همان اول شروع) Apply mask بزن و ۳۰ ثانیه صبر کن | طیف فیلترشده می‌ماند و با هر فریم تازه می‌شود («Live · mask ON»)؛ دیگر یک لحظه‌ای نمی‌پرد. اگر اول کار داده کم باشد پیام holding می‌آید و بعد خودش وصل می‌شود. اگر Block size را عوض کنی، پیام بازنشستن صادقانه می‌آید |
| 5 | **سوزن واقعی:** Display → Harmonic comb روی سیگنال مربعی/هارمونیک‌دار | برای هر هارمونیک فقط یک خط عمودی نازک (مثل استم متلب) روی فرکانس خودش — بدون سقف تخت، بدون میلهٔ پهن |
| 6 | **مارکر STFT هنگام live:** Run live → مارکر زمان (کهربایی) را با موس بگیر و بکش | به محض گرفتن، نما MANUAL می‌شود (پیام می‌آید) و مارکر زیر انگشت می‌ماند — دیگر با اسکرول می‌گریزد؛ Fit محورها را برمی‌گرداند |
| 7 | **باطری STFT:** ردیف ۱ (کنسول) + یک نگاه به واترفال با ویندوهای مختلف | کنسول ۵ تست جدید سبز؛ روی آبشار هم ویندوی Hann و Rect فرقشان در دامنهٔ پخش‌شدگی دیده می‌شود — جمع‌بندی STFT کامل شد |
| 8 | **ADC:** کمبوی ADC را روی 16 bit بگذار → پنل FFT را باز کن → preset THD+N/SINAD را بکش | خط «— ADC —» می‌گوید 16 bit · SQNR 98.1 dB · ENOB ≤ 16؛ preset بعد از SINAD عدد ENOB واقعی را می‌دهد؛ در اسکوپ hint قانون 6.02N+1.76 را می‌گوید |
| 9 | **α/β/σ:** روی کادر β (کنار ویندوی Kaiser)، σ (Gaussian) و α (کنار detector) ماوس را نگه دار | توضیح سادهٔ فارسی‌فهم: β = قرقرهٔ sidelobe (β بیشتر = دامنه‌های مزاحم کمتر، قلهٔ پهن‌تر)؛ α = حافظهٔ میانگین (۰=آرام، ۱=زنده)؛ σ = پهنای زنگ |
| 10 | **برای راند بعد (R263 — کار اصلی):** بخش ماسک‌ها + IFFT را با یک نمونهٔ بد واقعی تست کن و گزارش بده: کدام قسمت «افتضاح» است — شکل موج بازسازی‌شده؟ سرعت؟ دقت اعداد diff؟ چیزی که می‌بینی را توصیف کن تا بازسازی کامل روی همان باشد | (این راند فقط ریشه‌یابی می‌شود؛ بازسازی کامل ماسک+IFFT راند بعد است) |

**Known open, honest list:** BUG-015 (RMS drift), BUG-019 (closed as CONFIRMED), the 100k pull-rate question, the 200 ms question, forensic FPS §14, **R263 = the masks+IFFT rework (his verdict: افتضاح)**, the ADC device-protocol threading.

---

## Previous card — R261 (the follow-up round — the comb, the mask that stays, the STFT span + depth, the math sliders)

**What changed, in one breath:** **(1) HARMONIC COMB (پاسخ به «چقدر بمبار می‌کنه»):** نمایش هارمونیک دیگر مستطیل چاق نمی‌کشد — برای هر هارمونیک فقط یک **سوزنِ نازک** از کف تا سطح کالیبره، دقیقاً روی فرکانس خودِ همان هارمونیک؛ مثل انگشتِ اشاره که بگوید «هارمونیک اینجاست». اسم مود در منوی Display شد **Harmonic comb**. **(2) ماسک دیگر نمی‌پرد (پاسخ به «یه لحظه اتفاق می‌افته و بعدش می‌ره»):** ریشه‌اش را پیدا کردم — در مود Trigger جریانِ داده به‌آرامی پرمی‌شود و اندازهٔ بلاک تحلیل قدم‌به‌قدم بزرگ می‌شد؛ هر قدم یعنی طول طیف عوض شده و ماسکِ تازه‌اعمال‌شده همین اول کار بازنشسته می‌شد. حالا تا ماسک سوار است، بلاک تحلیل **قفل روی اندازهٔ خودِ ماسک** است؛ اگر داده هنوز نرسیده، قاب آخر روی صفحه می‌ماند و صبر می‌کند (با یک پیام)؛ فقط دو تغییر واقعی ماسک را برمی‌دارد: عوض کردن Block size یا عوض شدن sample rate اجرا. اگر وسطِ محاسبهٔ یک فریم Apply بزنی دیگر هیچ‌چیز خراب نمی‌شود. **(3) پنجرهٔ STFT — دامنهٔ فرکانسی + عمق (پاسخ به «منظورم دامنه فرکانسی و عمق»):** دو کادر **freq span: From [Hz] .. To [Hz]** با دکمهٔ **Set** — مثل FFT؛ باند می‌ماند و هر آپدیت live هم آن را نگه می‌دارد (محور زمان به اسکرول ادامه می‌دهد). دکمهٔ **Fit** همه‌چیز را به حالت خودکار برمی‌گرداند. **زوم دستی هم دیگر برنمی‌گردد:** به محض اینکه با چرخ موس یا کشیدن زوم کنی، نما «MANUAL» می‌شود و آپدیت‌های بعدی به آن دست نمی‌زنند. و **depth**: منوی انتخاب عمق (۳۰۰ تا ۴۸۰۰ فریم — قبلاً ثابت ۳۰۰ بود)؛ وسط live هم قابل تغییر است و گذشتهٔ آبشار عمیق‌تر می‌شود. **(4) اسلایدرهای ولت برای حالت ریاضی (پاسخ به توضیحت):** کانال MATH حالا **V/div و Position خودش** را دارد — همان نردبان ۱-۲-۵ و همان Position؛ دیگر از CH1 قرض نمی‌گیرد؛ نتیجهٔ بزرگ (مثل CH1×CH2) دیگر از صفحه بیرون نمی‌رود. **(5) Zoom A–B در مود Trigger:** قبلاً فقط با بافر rolling کار می‌کرد و در Trigger پنلش خالی می‌ماند — حالا از فایل/پنجرهٔ تریگر/بافر هرکدام موجود باشد می‌کشد و با هر capture تازه می‌شود. **(۶) دو اسمی که یادت رفت («Trinity PP / Newton-Raphson A»):** ردیف آخر کارت را ببین.

| # | Action | Expected |
|---|--------|----------|
| 0 | Pull → close the exe → Rebuild (clean bin/obj) | builds clean |
| 1 | `tests\\run-tests.bat` | `Passed: 2760   Failed: 0` (unchanged from R260 — this round touched no Core math) |
| 2 | **شانهٔ هارمونیک:** FFT → Display → **Harmonic comb** روی سیگنال ۱ kHz یا ۵۰ Hz شما | به‌جای مستطیل‌های چاق، برای هر هارمونیک فقط یک **خط نازک عمودی** از کف تا سطح (dB کالیبره) روی فرکانس خودش؛ اعداد دقیق همان‌طور در پنل HARMONICS |
| 3 | **ماسک که می‌ماند (مهم‌ترین تست):** روی live در مود **Trigger** ماسک بزن (Apply) و ۳۰ ثانیه صبر کن | طیف فیلترشده می‌ماند و با هر فریم تازه به‌روز می‌شود؛ دکمهٔ Live می‌گوید «Live · mask ON»؛ دیگر «یک لحظه می‌آید و می‌رود». اگر اولِ اجرا داده کم باشد، پیام «holding — waiting for the stream…» می‌آید و قاب آخر می‌ماند، بعد خودش وصل می‌شود |
| 4 | **لبه‌های ماسک:** (الف) Block size را عوض کن، (ب) برگرد و دوباره ماسک بزن، بعد Undo، (ج) دوباره ماسک بزن و Set bin | (الف) پیام بازنشستن صادقانه (bins معنایشان عوض شد) و ادامهٔ بدون ماسک؛ (ب) سواری تمام و رفرش آزاد؛ (ج) نگه‌داشتن ادیت باینری مثل قبل («Live ⏸ edit held») |
| 5 | **STFT — باند فرکانسی:** Spectrogram → Run live → در freq span بنویس From 0 و To 5000 → Set | محور فرکانس به ۰..۵ kHz می‌رود و **در هر آپدیت live همان‌جا می‌ماند** (زمان به اسکرول ادامه می‌دهد)؛ Fit همه‌چیز را برمی‌گرداند |
| 6 | **STFT — زوم:** روی خود آبشار (چارت حرارتی) با چرخ موس زوم کن و ۱۵ ثانیه صبر کن | زوم **می‌ماند** — دیگر با آپدیت بعدی برنمی‌گردد؛ hint می‌گوید MANUAL؛ دکمهٔ Fit نما را پس می‌دهد |
| 7 | **STFT — عمق:** منوی depth را بگذار روی 2400 یا 4800 frames (وسط live) | گذشتهٔ آبشار عمیق‌تر می‌شود و محور زمان طولانی‌تر؛ چیزی از بین نمی‌رود؛ hint مدت زمان تاریخچه را به ثانیه می‌گوید |
| 8 | **اسلایدرهای Math:** فرمولی با دامنهٔ بزرگ بزن (مثلاً `CH1 * CH2` یا `CH1 * 1000`) → Apply → در گروه MATH اسلایدر V/div را کم و زیاد کن و Position را تکان بده | trace ریاضی با اسلایدر خودش کوچک/بزرگ و بالا/پایین می‌شود — هم در rolling هم در نمای Trigger؛ readout کنار اسلایدر عدد را نشان می‌دهد؛ با بستن برنامه هم حفظ می‌شود |
| 9 | **Zoom A–B در Trigger:** یک اجرای TRIGGERED → دکمهٔ Zoom A–B | پنل زوم دیگر خالی نیست؛ با هر capture تازه به‌روز می‌شود؛ با کرسرهای A/B هم باریکهٔ بین آن‌ها را full-rate نشان می‌دهد |
| 10 | **دو اسمی که یادت رفت (Trinity PP / Newton-Raphson A):** یک دور در پنجرهٔ FFT این‌ها را امتحان کن: کمبوی **Trace detector** (CISPR quasi-peak / average)، کمبوی **Presets** (IP3 / SNR / −3dB / THD+N / SFDR / IMD) و دکمهٔ **CP/OBW/ACPR** | اگر هر کدام کار نکرد، فقط اسم همان کمبو/دکمه را برایم بفرست تا ریشه‌ای درستش کنم (کدش را بررسی کردم و سالم به نظر می‌رسد، ولی چشم benches جایش را نمی‌گیرد) |

**Known open, honest list:** BUG-015 (RMS drift), BUG-019 (closed as CONFIRMED — the discriminator row still worth one run), the 100k pull-rate question, the 200 ms question, forensic FPS §14.

---

## Previous card — R260 (the bench-fix round — the frequency clock, the live mask, BUG-020, the harmonic bars)

**What changed, in one breath:** **(1) THE FREQUENCY FIX (the headline — «50k → 54 Hz, 10k → worse, 100k → both wrong»):** the triggered windows were fed to the measurement engine as one CONTINUOUS sample stream — but between captures the trigger re-arms, and that gap is REAL TIME the old clock denied. A 74-sample re-arm bite out of every 1000-sample period reads 53.998 Hz — your exact number. Now every capture is stamped with its TRUE position in the stream (`TriggerAbsoluteIndex`, from the source's own emitted-samples clock) and the median picks same-window spans whenever any exist (a window is a contiguous stream slice — its spans are period measurements BY CONSTRUCTION). Two console tests pin the law (50.00 Hz EXACT under a 74-sample gap, and a 4000-sample gap can never bend it). **(2) BUG-020 CLOSED — coupling in Trigger without AutoSet:** the triggered windows now pass the channel front end (coupling / probe / invert) IN-PLACE at capture time, BEFORE history, display, measurements, the FFT tap, mask, search and export — they all see the same volts as Rolling. The trigger itself stays on the raw wire (the coupling governs it, as a scope does). This is also the root of «FFT answers better in Rolling than Trigger» — the hub tap now gets the coupled windows too. **(3) APPLY MASK IS LIVE (the second headline — «4 تا Spectrum dB وایمیسه»):** pressing Apply no longer holds the refresh — the mask RIDES every live frame (the worker re-applies the exact gain array to each new spectrum before anyone sees it; the orange filtered waveform, the shaded stop-bands and the diff panel all update too). The LIVE button says «Live · mask ON». BIN edits (Set bin / Zero bin) still HOLD the refresh — a per-bin edit is pinned to its frame; Undo / Reset editor / a block-length change ends the mask ride honestly (announced). The Y axis re-fits every frame, so the amplitude/axes stay comfortable under the mask. **(4) HARMONIC BARS (فقط هارمونیک‌ها):** a fourth Display mode — one bar per MEASURED harmonic (H1, H2, H3…), each at its own frequency slot, the calibrated amplitude in dB. No continuous trace, no leakage skirt — the distortion analyser's view. The exact numbers stay in the HARMONICS panel. **(5) THE «TWO DIFFERENT MODES» BUG (bars vs bars+peak):** root found — the auto-fit span edge hopped whenever the strongest bin traded places between two near-equal tones (your two-tone tests!), which re-mapped the bars' buckets and re-seeded the peak hold EVERY FRAME. The fit edge now LATCHES (expands instantly, shrinks only past 20 %), and a peak-hold re-seed needs a half-bar-width span change. The caps accumulate and STAY now.

| # | Action | Expected |
|---|--------|----------|
| 0 | Pull → close the exe → Rebuild (clean bin/obj) | builds clean |
| 1 | `tests\\run-tests.bat` | `Passed: 2760   Failed: 0` (2757 + 2 frequency-clock tests + 1 harmonic-law test; a different number → report only the number) |
| 2 | **The frequency fix (CH1, the headline):** TRIGGERED run on your 50 Hz at 50 kS/s — read the CH1 frequency; repeat at 10 k and 100 k | **50.0 Hz at ALL three rates** (was 54 @ 50k, worse @ 10k, wrong on both @ 100k). CH2 (your 1 kHz PW) should be exactly as before — it was already right |
| 3 | **Coupling without AutoSet (BUG-020):** TRIGGERED run, CH1 on a signal with DC offset → switch CH1 coupling DC → AC (no AutoSet, no restart) | the displayed waveform jumps to the coupled (centered) view immediately, like Rolling; the measurement Vpp/mean follow the coupled volts. Then check the FFT Analyzer on the SAME triggered run — its spectrum now matches what Rolling gives (the «FFT better in Rolling» gap closed) |
| 4 | **Apply Mask LIVE (the second headline):** FFT Analyzer → Live on any signal → set a low-pass 1500 Hz → **Apply** | the 4 dB charts KEEP MOVING (the mask rides every frame — nothing is held); the LIVE button reads «Live · mask ON»; the shaded stop-band region stays on the chart; the orange filtered waveform updates with each frame |
| 5 | **The mask ride's edges:** with the mask riding — (a) press **Undo**, (b) Apply again then **Reset editor**, (c) Apply again then change the **block length**, (d) Apply again then **Set bin** | (a) ride ends, refresh resumes unmasked, button back to «Live scope ■»; (b) same; (c) the hint says the mask RETIRED (the bins changed meaning) — re-apply on the new block; (d) the hint says the ride ended and the refresh HOLDS your bin edit («Live ⏸ edit held») — masks ride, bin edits freeze |
| 6 | **Harmonic bars (فقط هارمونیک‌ها):** feed your 1 kHz (or the 50 Hz) → Display combo → **Harmonic bars** | ONLY bars — H1 at f0, H2 at 2×f0, … one bar per measured harmonic, each the calibrated dB (matches the HARMONICS panel's numbers); no continuous trace. Switch back to Trace → the line returns |
| 7 | **The peak-hold fix (the «دو حالت مختلف» bug):** Display → **Bars + peak hold** on a live two-tone (or any signal where two components trade places as strongest) for 30 s | the amber caps ACCUMULATE and stay — no more resetting to the current frame every time the strongest bin hops; make the signal briefly louder and the caps keep the maximum |
| 8 | **From..to on the FFT (your item — shipped in R259, one more look):** the **From [Hz] To [Hz] Set span** boxes in the options panel | type any band (e.g. 40..60 for your 50 Hz) → Set → the axis zooms there and HOLDS through every live refresh; Fit signal / Full (fs/2) hand it back |

**Known open, honest list:** BUG-015 (RMS drift), BUG-019 (closed as CONFIRMED — the discriminator row still worth one run), the 100k pull-rate question, the 200 ms question, forensic FPS §14. **BUG-020 is CLOSED this round** (row 3 above).

---

## Previous card — R259 (the hands-on round — the user owns the view)

> **R465 correction to this historical card:** its row 10 overclaimed immediate adoption. A normal capture already armed keeps its old trigger until it finishes; an armed segmented collector keeps its original settings for the run. New options are staged. If the old condition never fires, manual re-arming is a workaround; true in-flight no-restart adoption without losing data remains open. The current hint reports the staging instead of the old promise.

**What changed, in one breath:** **(1) Your zoom is YOURS now:** the X span has a third mode — MANUAL. The moment you zoom or pan the spectrum chart (wheel, rubber band, the toolbar arrows), the span flips to MANUAL and every live refresh leaves your view alone (the hint says so once). The **From [Hz] To [Hz] Set span** boxes in the options panel do the same by the numbers — type the band, Set, it holds. **Fit signal / Full (fs/2)** hand the axis back to the auto modes. **(2) The window proof:** 16 new console tests verify every window against its own law (coefficients, ENBW, the parametric forms) AND the two end-to-end laws: switching windows NEVER changes the calibrated amplitude (a 0.5 V tone reads 0.5 V under Rect/Hann/B-H) and it DOES change the leakage skirt (>25 dB) — that skirt is what to look at when you switch. **(3) The measurement panel is rebuilt:** three sections — SIGNAL / SPECTRUM / HARMONICS — one measurement per line, aligned, plus a WINDOW line (name + ENBW) that visibly changes with every window switch. **(4) The edit-hold is now unmistakable:** while live holds your spectrum edit, the LIVE BUTTON itself reads «Live ⏸ edit held» (it was working — it just looked dead). **(5) The mask's orange trace explained + proven:** the orange waveform is your signal AFTER the filter (the IFFT round-trip); on your 1 kHz under a 1500 Hz low-pass it sits EXACTLY on the cyan — that is the filter PASSING your tone, and a new console test proves the filter filters (1 kHz untouched within 0.05 dB, 5 kHz killed by ≥40 dB). **(6) The STFT slice never goes empty anymore (BUG-023):** the time marker starts at the first frame and RIDES the scrolling waterfall — outside the data it jumps to the centre, inside it stays where you drag it. **(7) Each channel's front end (coupling / probe / invert / BW / deskew) lives under its OWN panel on the right** — the shared top bar is retired, the top deck shrinks. **(8a) The standard display modes:** a **Display** selector on both analyzers — **Trace (line)** as before, **Bars** (the RTA bar graph: 48 bars over the visible span, each bar = its bucket's loudest bin — the positive-peak detector, engine in Core + 4 console tests), and **Bars + peak hold** (a second bar trace with the per-bar maximum — the classic meter caps). **(8) The trigger options apply LIVE:** change the level/edge/channel/type/family while a triggered run is running — the next capture fires on it, no Stop/Run (only the run MODE switch still restarts).

| # | Action | Expected |
|---|--------|----------|
| 0 | Pull → close the exe → Rebuild (clean bin/obj) | builds clean |
| 1 | `tests\\run-tests.bat` | `Passed: 2757   Failed: 0` (2737 + 16 window-law/mask + 4 bar-display tests; a different number → report only the number). Your error list is fixed: the CS0029/CS1503 cascade was one mistyped local in my new measurement formatter (a CultureInfo assigned to a string — the sandbox has no compiler; a new static check now catches that class), and the CS0649 warning was a flag the channel-panel refactor had made vestigial (retired) |
| 2 | **Your zoom is yours (the headline):** FFT Analyzer → Live on your 50 Hz (or any signal); zoom the spectrum with the WHEEL, then let it run 15 s | the zoom STAYS — no more jumping back to the fit span on every refresh; the hint says «X span: MANUAL — your zoom is held…» once. Click **Fit signal** → the auto fit resumes; zoom again → manual again |
| 3 | **The span boxes:** type From 0, To 5000 → **Set span** | the axis goes to 0..5 kHz and STAYS there through every live refresh (and a later Fit/Full still works) |
| 3b | **The display modes (میله‌ای / قله‌ای):** set the **Display** combo (under X span) to **Bars**, then **Bars + peak hold**, then back to **Trace** — on your live 50 Hz | **Bars**: the span becomes 48 bars, each reading its bucket's loudest bin (the RTA look; zoom the span and the bars follow). **Bars + peak hold**: a second bar trace holds each bar's maximum since the mode started (make the signal louder and watch the caps stay). **Trace**: the line returns. The same combo sits in the Spectrogram's options for the SLICE chart |
| 4 | **The measurement panel:** look at the MEASUREMENT area (bottom) | three labelled sections, one measurement per line, aligned: f0/A1/RMS/DC/Vpp under SIGNAL; block/bin/window/ENBW/floor/THD under SPECTRUM; the harmonic table under HARMONICS |
| 5 | **What a window switch does:** while live, switch Rect → Hann → Blackman-Harris and watch the spectrum + the WINDOW line | the WINDOW line changes with every switch; the leakage skirt and the noise floor change visibly; **A1 stays the same number** (the calibration law — the console battery proves it to 0.002 V) |
| 6 | **The edit-hold, unmistakable:** while live, Apply a mask | the LIVE BUTTON flips to «Live ⏸ edit held» (the session is holding YOUR edited spectrum, not dead); Undo or Reset editor → the button returns to «Live scope ■» and the refresh resumes |
| 7 | **The orange trace (the mask's whole-signal colour change):** on your 1 kHz with the 1500 Hz low-pass applied, look at the WAVEFORM chart | the orange (filtered) trace sits EXACTLY on the cyan (original) — your tone is inside the passband, the filter correctly changed almost nothing. Zoom the spectrum to 5 kHz+ or feed a 5 kHz component and the same mask kills it (the console test pins: 1 kHz ±0.05 dB, 5 kHz ≥40 dB down) |
| 8 | **The STFT slice (BUG-023):** Spectrogram → Run live, watch the BOTTOM chart for 60 s | the slice shows the spectrum at the amber time marker from the first frame and NEVER goes permanently empty — when the waterfall scrolls past the marker it jumps to the centre; drag the marker anywhere inside and the slice follows YOU |
| 9 | **The channel panels:** look at the right deck — CH1 and CH2 groups | each channel's coupling (DC/AC/GND), probe (1X..1000X), Inv, BW 20M and skew ns live UNDER that channel's own group; the old shared «Channel:» bar at the top is GONE (the top deck is shorter). Changes still apply live (the hint names the channel) |
| 10 | **The trigger applies LIVE (the no-restart law):** start a TRIGGERED run on your 50 Hz; then change the LEVEL, the EDGE, the trigger CHANNEL, even the trigger TYPE (e.g. Edge → Pulse width) — WITHOUT stopping | the hint says «Trigger updated LIVE: CHn …, level …, … — the next capture fires on it (no restart needed)» and the very next capture obeys the new options; an invalid value keeps the last good trigger and says so. Only the run MODE switch (Rolling/Triggered/Auto) still stops the run |
| 11 | **Still pending from the earlier cards (ride along if you have the bench time):** R256 rows 3/5/8/9/10, R257 rows 5/6, R258 rows 8 (STFT cross-check) and 9 (the DAC seam inspection) | per their cards — any that you already ran, just say «ran, ok» |

**Known open, honest list:** BUG-020 (triggered windows raw), BUG-015 (RMS drift), BUG-019 (closed as CONFIRMED — the discriminator row still worth one run), the 100k pull-rate question, the 200 ms question, forensic FPS §14.

---

## Previous card — R258 (the readability round) — the verdict: **TESTED ON THE BENCH — console 2737/0 GREEN (the DeepRing fix and the four DominantPeaks tests all passed). The freeze is reported GONE and the FFT «بینهایت خیلی واضح‌تر شده». R259 opens on the next verdict: the fit span fought his hand zoom (now a MANUAL span mode + From/To boxes), the windows needed proof (now a 16-test law battery), the edit-hold read as a dead window (now announced on the Live button), the mask's whole-signal orange needed an explanation (now a console end-to-end proof + the card's orange-trace row), the measurement panel was a pipe-wall (now vertical sections), the STFT slice came and went (BUG-023, fixed — the marker rides), the channel settings moved under their channels, and the trigger options now apply LIVE**

**What changed, in one breath:** the seven complaints, each root-caused. **(1) The freeze:** the FFT's analysis ran on a worker, but every 250 ms refresh the UI THREAD re-ran the whole render compute (an IFFT + two spectrum copies + the full re-measure) — that stack was your 1702/2007 ms freezes. Now the worker measures once and the UI thread only PUSHES to the charts, and the refresh cadence follows the block size (250 ms up to 32k, 500 ms at 64k, 1 s at 128k — a spectrum analyzer's sweep time; the big block's per-tick allocations were GC-storming). **(2) «CH1 = 50 Hz ولی محور تا 250k»:** the X axis gets two OWNED modes — **Fit signal** (a live session starts here: zooms to your signal's band, re-applied every frame so the zoom FOLLOWS the signal) and **Full (fs/2)** — and a manual zoom survives now (the old code re-pinned the axis every tick, racing your zoom). **(3) «یک تیک افتاده روی بقیه»:** the STFT options panel had THREE controls in one grid cell (the window combo, the β/σ boxes, the Remove-DC checkbox) rendering on top of each other — BUG-021, proper rows now. **(4) «اعداد dB روی‌هم‌افتاده»:** the peak markers keep a minimum separation (a 25th of the visible span — a new Core rule, tested in the console battery) so the labels never land on each other; with Fit they spread out. **(5) «aplay mask کار نمی‌کنه»:** it WORKED — and the next live frame erased it a quarter-second later (BUG-022). Now a live session HOLDS your edit (the hint says so once; Undo / Reset editor releases the refresh). **(6) STFT «جالب نبود»:** the waterfall's color ceiling was pinned at 0 dB — your sine's amplitude peaks at +2.9 dB in this dB convention, so the signal's top was clipped into the ceiling color. The ceiling now rides the data (only rises, never flickers). **(7) The DAC discontinuity:** no engine change — the FFT is showing you something real; row 9 is the inspection procedure (window + fit span) whose answer decides whether anything display-side remains.

| # | Action | Expected |
|---|--------|----------|
| 0 | Pull → close the exe → Rebuild (clean bin/obj) | builds clean |
| 1 | `tests\\run-tests.bat` | `Passed: 2737   Failed: 0` (2733 + 4 new DominantPeaks tests; the R257 build's 1 failure was my own DeepRing test bug — fixed; a different number → report only the number) |
| 2 | **The freeze retest (the headline):** the exact setup that froze — TRIGGERED 2ch/500k/50 ms with BOTH analyzers open, live FFT on CH1, let it run 60 s, watch the census | NO multi-second freezes — the UI stays responsive the whole minute (the render's compute left the UI thread; fmax should sit near the tick cost, not 1.7-2 s). If a freeze survives, copy the census block |
| 3 | **The span law:** same live session — look at the X axis; then click **Full (fs/2)**, then **Fit signal** | the live session STARTS zoomed to your signal's band (your 50 Hz line + harmonics readable, not a line at the far left edge); Full returns the whole 0..250 kHz; Fit zooms back — and the zoom KEEPS following the signal frame to frame (it no longer jumps back on the next refresh) |
| 4 | **The marker declutter:** at Fit span, read the peak labels on the spectrum | up to five labels, each on its own x position — the 50 Hz fundamental and its harmonics named with Hz + dB, no chips stacked on each other. The strongest peak's number is your dominant-peak reading (frequency + amplitude) |
| 5 | **The edit-hold (BUG-022):** while live, apply a mask (Apply) on the spectrum | the edit STAYS on screen (the shaded bands + the orange trace persist) and the hint says once: «Live refresh is HOLDING your spectrum edit — Undo / Reset editor releases it». Undo → the live refresh resumes on the next tick |
| 6 | **The STFT panel repair (BUG-021):** open the Spectrogram's SOURCE/ANALYSIS options | the Window combo, the β/σ boxes and the «Remove DC per frame» checkbox each sit in their OWN row — nothing overlapping, the checkbox clickable by itself |
| 7 | **The riding ceiling:** STFT → Run live on your 50 Hz | the waterfall's colors fit the signal (the legend's top follows the data, not a fixed 0 dB) — your line renders bright, the floor dark; if a louder component appears, the range rises to it (never flickers back down) |
| 8 | **The STFT accuracy cross-check:** with the scope on your 50 Hz, run BOTH analyzers live: FFT on CH1 (Fit span, read the fundamental's dB from the marker), STFT on CH1 (drag the freq marker onto the 50 Hz line, read the level) | the two numbers AGREE within ~1-2 dB (same samples, same amplitude-dB convention, different windows/frames — a small window difference is honest; a WILD mismatch means a real bug → report both numbers) |
| 9 | **The DAC discontinuity inspection:** feed the DAC output (the channel that looked discontinuous) to the scope, FFT live on it: first Rect (none), then Hann; both at Fit span | with Rect the discontinuity's broadband skirt shows; with Hann the window should clean the LEAKAGE (a sharp tone with sidelobes ~-31 dB down). If a broadband floor SURVIVES the Hann window, the discontinuity is IN THE SIGNAL (the DAC's own seams — a hardware finding, not a display bug). Note: in triggered mode the windows are RAW (BUG-020, open) — judge on a rolling run. Report which you see |
| 10 | **Still pending from the earlier cards (same binary, ride along):** R256 rows 3 (AC trigger coupling live), 5 (hidden channel), 8 (Search&Mark live), 9 (mask honesty rolling), 10 (Stop accounting); R257 row 5 (campaign on live), row 6 (the tap is free) | per their cards above — any that you already ran, just say «ran, ok» |

**Known open, honest list:** BUG-020 (triggered windows raw — row 9 judges around it), BUG-015 (RMS drift), BUG-019 (the sine verdict — closed as CONFIRMED, the discriminator row 6/7 of R256 still worth one run), the 100k pull-rate question, the 200 ms question, forensic FPS §14 (the decisive experiment).

---

## Previous card — R257 (the live-spectrum round) — the verdict: **TESTED ON THE BENCH — build 2732/1 (the 1 was MY OWN DeepRing test demanding 1000 samples from an 8-slot dest — CopyTail honestly clamps; fixed in R258, console expectation now 2737/0). The live analyzers WORK: real data on both, the trg census printed (BUG-017 bench-closed), trigger freq/duty read 50 Hz/50.0% STEADY (BUG-018 bench-closed), the AC census line was the SINE signature (BUG-019 confirmed). But the verdict opened R258, item by item: the FFT froze 1702/2007 ms with the analyzers open (fixed — the worker owns the render), 50 Hz sat unreadable on the 250 kHz axis (fixed — the span law), the marker labels piled on each other (fixed — DominantPeaks), Apply-mask looked dead on live (BUG-022, fixed — the edit-hold), the STFT panel had a checkbox fallen on the combo (BUG-021, fixed), the waterfall clipped at the 0 dB ceiling (fixed — the riding ceiling)**

**What changed, in one breath:** both analyzer windows were demo/file-only — the FFT's "Demo signal" (the seeded 1 kHz+2 kHz+3 kHz tone) and the spectrogram's "Demo chirp" (the fabricated 200-4200 Hz wobble behind "Run live demo") are **RETIRED from the UI** (your real-data law, now on the analyzers). The real source is the **scope's own live stream**: the board carries one session and the oscilloscope owns the wire, so the analyzers TAP the scope (a hub, the same pattern as the serial dashboard) — with no analyzer listening, the scope's hot path pays one boolean read, nothing else. Rolling feeds the channel-processed ACQUIRED stream (exactly what the scope's own measurements see); triggered feeds the raw captured windows (the trigger path bypasses the channel coupling — a found gap, BUG-020, open; the window's hint warns and Remove-DC is the honest answer there). The FFT refreshes the newest block 4x/s through the SAME analysis engine as a file; the spectrogram's waterfall advances one frame per hop on a worker thread (the UI never pays for a 2.5 MS/s tick), only NEW samples feed it, and a reader that falls behind says how many samples it dropped. The EMC mask campaign's "fresh unit per verdict" is now a fresh live snapshot per iteration.

**The R256 rows below are still pending — your last build died before them. Same binary, run them together.**

| # | Action | Expected |
|---|--------|----------|
| 0 | Pull → close the exe → Rebuild (clean bin/obj) | builds clean |
| 1 | `tests\\run-tests.bat` | `Passed: 2733   Failed: 0` (2726 + 5 from R256 + 2 this round: the tap's cursor primitive, pinned twice — a different number → report only the number) |
| 2 | **FFT LIVE (the moment of truth):** start the scope ROLLING on your 50 Hz (500 kS/s, 2ch), open FFT Analyzer → pick CH1 → «Live scope ▶» | it attaches (no refusal — the hint names the mode/rate) and the spectrum refreshes ~4x/s: your 50 Hz fundamental at its true level, the harmonics, the noise floor. Drag the timebase/rate on the scope — the next refresh follows |
| 3 | **FFT LIVE on triggered:** stop, start a TRIGGERED run, live again | it still works — the hint says «triggered windows are RAW, pre-coupling»; the spectrum shows the window's content stepping with each capture (enable Remove DC if the DC bin towers) |
| 4 | **The waterfall:** open Spectrogram (STFT) → «Run live» while the scope rolls | the waterfall scrolls with REAL data — your 50 Hz line steady at its frequency, one frame per hop; the markers read dB at their intersection; no UI freeze (the frames compute on a worker) |
| 5 | **The campaign on live data:** FFT Analyzer → enable the spectrum mask → Campaign ▶ (run-until) while live | each verdict analyzes a FRESH snapshot (a production line sampling fresh units) — the pass/fail statistics accumulate on real data |
| 6 | **The tap is free:** stop the live sessions, run the scope 60 s with both analyzers CLOSED, watch the census | identical numbers to your usual rolling census — the tap costs nothing when nobody listens |
| 7 | **R256 rows 2-10 (pending):** the trigger freq/duty moment of truth, AC trigger coupling LIVE, the census in trigger mode, the hidden-channel row, Search&Mark on a live window, the mask's rolling refusal + origin note, the 200 Hz AC discriminator, the generator's exact settings | per the R256 card above |
| 8 | **Known open, honest list:** BUG-020 (the trigger path shows raw volts — coupling/probe/invert apply in rolling only; its round comes), BUG-019 (the sine verdict — row 7's settings answer names it), BUG-015, the 100k question, the cursors | — |

---

## Previous card — R256 (the continuous-measurement round) — the verdict: **NEVER REACHED THE BENCH — the build died on CS7036 x8 (eight multi-line self-test calls missed the new sampleRateHz argument; hotfixed same day, static check #124 is the stand-in). Its rows 2-10 are STILL PENDING and ride with the R257 card below — same binary, one bench sitting**

**What changed, in one breath:** the trigger loop used to wipe its measurement engine with every captured window — a 20 ms window at 50 Hz holds ONE cycle, so frequency needed two edges and duty a complete pair: 0/0 capture after capture, a real number only on the odd phase-aligned window (your «بین صفر و یک عددی مدام جابه‌جا می‌شه»). Now the RECORD (Vpp/mean/RMS per capture — bench semantics) resets per window while the EDGE measurement (the crossing rings, the Schmitt reference, the sample clock) runs continuously — a scope's frequency counter counts edges continuously; now so does the scope. The python twin caught a second bug inside the fix: a per-window rebuild of the Schmitt reference mints FALSE crossings on a window that opens on the low phase — the reference is run-continuous now. **AC trigger coupling runs LIVE**: the trigger signal passes the SAME 10 Hz DC-blocker your vertical channel uses (one engine — live, file replay, the array Find; the «whole capture's mean» refusal and the level-shift are retired). **The census prints in trigger mode too** (it lived inside a call only the rolling status ever made — and the GC counters now re-baseline with every trigger run). Hidden channels name themselves in the measurements panel («hidden — still streaming», dimmed). Search&Mark works on the live triggered window (the status names the capture). The mask refuses rolling loudly and its verdict names the origin — **that «mysterious marker at the start» was the mask band edge sitting ON the trigger point (t=0)**. And Stop's wire accounting settles a quarter-second before reading the counters — the last in-flight datagrams were being booked as «unaccounted».

**The AC rolling rms riddle — SOLVED IN THE LAB, one bench row to name it:** two python tools (the new twin + the R249 scratch) agree — your scope's exact engines, fed the board's 50 Hz SINE tone (the R248 bench capture), reproduce your logged AC census lines almost digit-for-digit: Vpp 3.6-3.8 (the coupling pedestal's first crest lives in the since-start max forever), rms 0.985 (the settled sine), duty 38-41% (the pedestal skews the reference — a symmetric sine reads an honest-but-meaningless duty), freq 50.00 exact. NO square input can reproduce your lines, and the coded corner reads square duty/frequency EXACTLY — so the engine is honest and **your signal was a sine, not a square** (the «AC breaks duty» physics story is dead). Row 7 names it from your generator's screen; row 6 validates the engine on a KNOWN square at 200 Hz where the corner is transparent.

| # | Action | Expected |
|---|--------|----------|
| 0 | Pull → close the exe → Rebuild (clean bin/obj) | builds clean |
| 1 | `tests\\run-tests.bat` | `Passed: 2731   Failed: 0` (+5 tests this round: the continuous measurement law ×4 + the AC end-to-end; a different number → report only the number) |
| 2 | **Trigger freq/duty — the moment of truth:** TRIGGERED on your 50 Hz, 2 ms/div (a 20 ms window), Normal mode, let it run 10 s and watch the measurements panel + the census lines | freq reads **50 Hz steady** and duty reads your generator's setting STEADY — no more 0/«عدد» flicker. The census lines print every second (`mode=trg trg=N/s meas=...`). Vpp/mean/RMS still describe the LAST capture (that is per-window bench semantics — correct) |
| 3 | **AC trigger coupling LIVE:** set coupling = AC on the Edge trigger, level mid-scale on your 50 Hz, Run | NO refusal — it triggers. A large DC offset on the signal no longer moves the firing point (the level rides the coupled trace). Then try a heavily offset signal (or touch the probe): still fires |
| 4 | **The census in trigger mode:** any trigger run with the log open | one census line per second with `mode=trg`, `trg=N/s` (captures per second) and `meas=` per channel — the numbers you were missing last round. GC counts start with the run (no previous-run ghosts) |
| 5 | **Hidden channel:** uncheck CH2's display while a 2-channel run measures | CH2's row dims and reads «CH2 (hidden — still streaming)» — its numbers stay (the acquisition is real), the silence is gone |
| 6 | **THE AC DISCRIMINATOR (the rms riddle):** generator = a KNOWN square, 200 Hz, 4 Vpp, duty 30% → run ROLLING with the channel coupled AC, 30 s | at 200 Hz the 10 Hz corner is transparent (gain 0.999). The twin's pinned expectations: **freq = 200.0 exact, duty = 30.0% exact** (the corner cannot bend duty), mean ≈ +0.05, **rms ≈ 1.84** (= 4·√(0.3·0.7), the DC removed), and **Vpp ≈ 5.3, NOT 4.0** — the since-start min/max never forgets the coupling transient (the run-in pass; BUG-015's family, honest). If freq/duty/rms read right, your 50 Hz census lines were the generator's waveform, not the scope — row 7 names it. If they read WRONG, copy the whole census block |
| 7 | **The generator's exact settings (the never-answered question):** read the generator's screen for the 50 Hz signal of your last round — waveform type, Vpp, offset, duty, output load | write the five values in your report — with them the twin reproduces (or refuses) your logged lines EXACTLY |
| 8 | **Search&Mark on a live window:** while TRIGGERED runs, set an Edge search and press Mark all | marks appear on the live window (▲ at the fires); the status names «capture #N» and says the marks stay until re-marked or cleared. In ROLLING the button refuses with the reason (no fixed window) |
| 9 | **Mask honesty:** enable the mask while ROLLING | a loud refusal: «the mask tests triggered windows… rolling's axis is absolute run time» — no silent off-screen bands. In trigger mode the verdict line ends with «t=0 is the trigger point» — the band edge you saw at the start IS the trigger point |
| 10 | **Stop accounting:** Stop a 500k run after ~30 s | the finals line's «unaccounted» is 0 (or single digits) — the 250 ms settle lets the last datagrams land before the counters are read |

**Known open items (not this round, honest list):** BUG-019 (the AC rms riddle — rows 6-7 are its measurement), BUG-015 (RMS drift — same family), the 100k pull-rate + freeze question, Single-shot repro, the cursors, PushCaptureHistory/RefreshHistoryList race. **R257 is declared: FFT Analyzer + STFT go real-time live** (today both are demo/file-only — the inventory is done; the speed techniques ride over).

---

## Previous card — R255-b (the real-data trigger round) — the verdict: **TESTED ON THE BENCH — build green 2726/0, the freeze storm DEAD (Stop instant, no multi-second freezes), Stop→Run clean; the round's new findings: trigger freq/duty flickered 0↔number, AC trigger coupling refused live, the census printed nothing in trigger, hidden channels still measured, and the mask sat silent in rolling — all five root-caused and fixed in R256**

**Your last round's verdicts, from your own log:** the build was green (2726/0 — the two hotfixes landed), frequency exact in every run, and the freeze storm you asked me to investigate is now root-caused with your timestamps (below). Your duty numbers: the steady per-second values are the scope reading right; the slow DRIFTS between runs (41.3% → 29.3% while Vpp climbed 4.42 → 4.71 V) are your generator being twiddled — the two moved together, which is the signature of the source, not the instrument. The per-second jitter that remains is ~±0.3% — that is the window-cycles physics (a 20 ms window holds one 50 Hz cycle), not a bug.

**The freeze storm (your log 22:45-22:48) — the anatomy, from your own lines:** TWO causes, stacked.
1. **The opener — the Stop path ran on the UI thread:** waiting the capture task (up to 1.5 s) + the board's STOP roundtrip (up to 5 retries = 2.65 s) + Close — every Stop/option-change could block the UI for seconds.
2. **The drowning — every capture queued a FULL redraw:** while the UI was stalled, the trigger loop kept queuing redraws; the backlog only drained when the run STOPPED — that is why your freezes ENDED with a "ENF board finals" line every time (the finals line is written by the same stop path). The 26.2 s monster = a backlog of dozens of frames.
**The fix:** Stop is now instant on the UI thread (the device teardown — STOP roundtrip, finals, Close — runs on a background task), and the display shows the LATEST capture only (the backlog can never exceed one frame). A wire loss still surfaces in the hint and the log, as before.

**What else this round did (your four rulings, verbatim):**
- **«چیزهای علیکی و تست را خارج کن» — the proof bench is GONE from the trigger panel** (Load signal / Run check / its status text). The trigger tab is now a real-data surface, full stop — Search&Mark and Zone stay (they work on the shown real data), Segmented stays (it is a real acquisition mode). The 13-family golden table still runs in the console self-test (TriggerProofTests) — the coverage moved, it did not disappear.
- **«math برای خودشه» (BUG-016) — the rolling math trace now draws ON the channels' time grid.** Root cause: line 5 was appended on its OWN sample counter, which fell behind the channels at every math pause (and reset to zero at every formula re-apply) — a derived trace needs its parents' sample NUMBERS. Now every math sample carries the channels' absolute index, and the operand queues pair at their aligned overlap (a channel that lags one slice no longer drops its partner's samples — they pair next tick; the gaps that remain are honest holes, never compressions).
- **«Time Division در تریگر ناقص است» — s/div is now LIVE per capture in trigger mode.** The old code froze the window at Run and re-armed the whole run (a full device stop + open) 400 ms after every drag-settle. Now the next capture after your drag is simply the new window. Only segmented runs still re-arm (their windows are fixed at collector construction).
- **Rolling stays** (your ruling: «اشتباه گفتم، نگهش دار») — untouched except the math alignment.

| # | Action | Expected |
|---|--------|----------|
| 0 | Pull → close the exe → Rebuild (clean bin/obj) | builds clean |
| 1 | `tests\\run-tests.bat` | `Passed: 2726   Failed: 0` (no test count changed this round — code-behind work; a different number → report only the number) |
| 2 | **The proof bench is gone:** open the trigger tab | NO "Load signal", NO "Run check", NO proof status text — the panel starts at the real trigger controls; Search&Mark, Zone and Segmented still there |
| 3 | **Math on the channels (the moment of truth):** 2ch rolling (500 kS/s, 100 ms slices), apply `CH1+CH2`, let it run 30 s, then drag the view (or change s/div) | line 5 sits ON the channels — same instants, its features aligned with CH1/CH2's crossings; a pause leaves a HOLE, never a shifted region. Then re-apply the formula mid-run: the new trace continues at the SAME time position (no restart at t≈0) |
| 4 | **Math, lag pairing:** while rolling with math live, hide CH2 for ~3 s (checkbox), re-check it | while CH2 is hidden the math line keeps drawing (CH2 still streams — display-only law); after re-check the sum continues aligned (a small hole at worst) |
| 5 | **Time/Div live in trigger:** start a TRIGGERED run on your 50 Hz, then drag s/div from 2 ms to 10 ms/div and back, mid-run | the NEXT capture already uses the new window (window in the status line changes; the trace's time span follows the knob) — NO run restart, NO stop/open churn, the Run button never flickers. Segmented may still re-arm (its nature) |
| 6 | **The freeze storm — the moment of truth:** repeat your 22:45 sequence: a 90 s 500k/500 ms rolling run to buffer saturation, Stop, then several short trigger runs with option changes, Stop each | Stop returns INSTANTLY (no multi-second "not responding"); the ENF finals line still appears in the log (now from the background teardown, a second or two later); NO 1.5-26 s freezes anywhere in the log's freeze report. If any freeze > 1 s remains, copy the freeze lines + the 3 log lines before them |
| 7 | **Quick regression — rolling still smooth:** 60 s rolling 500 kS/s / 100 ms with the census on | fps in your usual 41-85 band, drop=0 while buf < 1M — the same numbers as your last round (this round did not touch the drain law) |
| 8 | **Stop→Run quick restart:** Stop a run and IMMEDIATELY press Run again (within a second) | the new run opens (the previous session's teardown completes first, bounded); no "no response on UDP" error, one session on the board at a time — finals for the old run still in the log |

**Known open items (not this round, honest list):** RMS drift verdict (BUG-015 — your censuses now carry mean/RMS per second; the 500k/500 ms run's Vpp/avg/RMS all climbed together 3.52 → 4.71 V — that is the generator, and the BUG-015 discriminator needs a same-signal A/B), the 100k pull-rate question (your 500k pulls never exceeded ~587 kS/s), Single-shot repro, the cursors. Rolling's buffer-saturation drop (10.4 M overflow-dropped over 92 s) is the drain-vs-arrival law at buf>1M — its round is coming; this round was your four rulings.

## Previous card — R255-a (the continuity round) — the verdict: **TESTED ON THE BENCH — build green 2726/0, math continuity + live toggles confirmed; the round's censuses convicted the generator (duty drift = Vpp drift) and caught the freeze storm + BUG-016 (math time phase), both fixed in R255-b** (the continuity round — math fixed, channel toggles live, and the trigger-vs-rolling investigation; ~25 minutes)

**First — your last round's verdicts, from your own paste:** the display modes are FIXED (your X-Y segment: tick 6-9 ms, no oven — «بخش display درست شد» ✓), the duty law is STEADY (28.8%/29.5% for minutes, and your t=1-5s lines show it reading 50.0% on the first signal then tracking your generator changes exactly — the median law works), frequency exact, Vpp plausible, 1ch tick 3 ms. Two of your named bugs are now root-caused and FIXED in code; the third (RMS drift) is instrumented — the honest status is below.

**What was broken and is fixed (verify with rows 2-4):**
- **MATH (BUG-012):** the rolling path fed this tick's raw arrays into a STRICT evaluator — the first tick where one channel's ring had no complete slice (or a different slice count) THREW, and the error handler killed the formula and cleared the line. That is your «یه لحظه چیزی میاد و می‌ره». Worse, a live formula forced BOTH channels off the fast slice path (the "disruption"). Now: the math channel evaluates the COMMON PREFIX (a missing channel pauses the line for that tick, never kills it), rides the same fast path as everything else, and only a genuinely bad formula dies — after ~2 s, with its message.
- **Channel toggle (BUG-013):** unchecking CH1/CH2 called the "configuration changed — press Run" stop. Now the toggle is DISPLAY-ONLY mid-run: the trace hides instantly, the run keeps running, the channel still streams and measures (the census keeps its numbers — hiding it must not lie about the wire). The device channel set is renegotiated at the next Run, as before.
- **A latent one found in review (BUG-014):** under Peak/HiRes/Envelope the math trace ran 2× fast on the time axis. Fixed with one rate.

**Your trigger-mode discovery — the honest state:** trigger mode is now INSTRUMENTED (before this round the census was rolling-only — your trigger runs were BLIND in the log, which is why no census lines appear after 21:29:32). My code-reading hypothesis: rolling drains and appends EVERY tick (~125×/s) while triggered pulls one window per trigger event (≤25×/s by its 40 ms pacing) and redraws statically — less chart work per second, especially at 100k. And the numbers "looking right" in trigger has a semantics reason you should know: **triggered stats measure the LAST CAPTURED WINDOW** (like a real scope measures the record) — a 50 ms window holds only 2.5 cycles of your 50 Hz, so duty wobbles per capture (your «CH1 متغیر شده»); rolling measures since run start (steady). Both honest — different questions. Rows 5-6 settle the performance claim with numbers.

**A confession before the card:** while writing the R254-a card I accidentally deleted the history cards below it (the previous-cards archive — ~1700 lines). Nothing outside `MANUAL_TESTS.md` was touched, and this round restores the archive from git and adds a static check (#117) so a card write can never silently eat the history again. The lesson (leftover scan after every batch) is back on the wall.

| # | Action | Expected |
|---|--------|----------|
| 0 | Pull → close the exe → Rebuild (clean bin/obj) | builds clean |
| 1 | `tests\\run-tests.bat` | `Passed: 2726   Failed: 0` (2722 + 4 new math-continuity tests; a different number → report only the number) |
| 2 | **Math, the moment-of-truth:** start 2ch rolling, apply `CH1+CH2`, watch line 5 for 30 s | the sum trace STAYS — it no longer vanishes; the census fps/tick stay in the normal band (math no longer drags the fast path) |
| 3 | Math abuse: while rolling, apply a broken formula (e.g. `CH1+`), then re-apply `CH1+CH2`; also toggle a channel off/on with math live | the broken formula dies within ~2 s WITH its message; the good one lives; the sum keeps updating while a channel is hidden (it still streams) |
| 4 | **Channel toggle, the moment-of-truth:** while 2ch rolling, uncheck CH2 | the CH2 trace hides INSTANTLY and **the run keeps running** — no Stop, no pressing Run; the census still prints 2ch `meas=`; re-check → the trace returns. Then stop, uncheck CH2, press Run → a 1ch run (the device set follows the checkboxes at Run — as before) |
| 5 | **The RMS discriminator (your drift report):** one 60 s rolling run, copy the census; then one 60 s TRIGGERED run on the same signal, copy the census | `meas=` now carries **mean and RMS** per second (format `Vpp/avg/rms/freq/duty`). If triggered's rms decays over the minute too → the SOURCE droops (the board's output settles); if only rolling's does → the app. Either way it becomes data, not a feeling |
| 6 | **The 100k question:** 30 s ROLLING at 100 kS/s + 30 s TRIGGERED at 100 kS/s, same signal, copy both censuses | the trigger lines now show `mode=trg` + `trg=N/s`; compare g50/g95/upd/rnd between the two — this decides WHY trigger feels faster, with numbers |
| 7 | **Single:** try it on a running signal — one sentence: what you did, what it did | its own round next; a repro sentence is all I need |
| 8 | **Generator settings:** what are CH1 and CH2 actually set to (freq/duty/Vpp)? | closes the duty story: rolling read CH1 28.8% steady and CH2 29.5% (then 36.5% in your last run) — if the generator says 30%/30% we are exact; trigger's «CH2=50%» then means the generator changed between your tests |

**Acceptance for this round:** rows 2-4 (math alive, toggle live) + the two 100k censuses + the generator answer. (Audit: the complete option inventory now lives in `docs/SCOPE_OPTION_AUDIT.md` — 15 bugs found / 9 fixed; BUG-015 = the RMS drift, open and instrumented.)

## Previous card — R254-a (the control-surface round) — the verdict: **TESTED ON THE BENCH — two wins, two escapes**

- **Display-mode clean-slate ✓ PASSED** — his words: «بخش display درست شد و آپدیت می‌شه خوب»; his log's X-Y segment (t≈160-190s) shows tick 6-9.7ms, fps 49-71 — the 150ms oven is dead.
- **The duty EDGE law ✓ PASSED** — steady 28.8%/29.5% for minutes (and the t=1-5s lines read 50.0% on the first signal, then tracked his generator changes exactly — the median law works).
- **Math ✗ still broken** — «یه لحظه چیزی میاد و می‌ره» → root-caused as BUG-012 (the strict evaluator killed the formula on the first transient tick) + the slice-law abandonment; FIXED in R255-a.
- **Channel toggle ✗** — unchecking a channel stopped the run → BUG-013; FIXED in R255-a (display-only toggle).
- Single ⚠ still unproven — its own round. Console self-test not pasted (expect 2722/0 on R254-a builds).

## Previous card — R253-c (the real-data law + THE decisive FPS experiment) — the verdict: **THE LAW PASSED ON THE BENCH** (every R254-a/R255-a log is real-data: 2ch/500k fps 48-101, drop=0, g50 15-19ms, wire=0g); the §14 decisive FPS experiment itself was never run and stays open

**Your ruling, implemented: the scope is a REAL-DATA instrument.** The synthetic sources are retired — every enabled channel is served by the ENF board, nothing else. Gone from the UI: the Waveform selector and the Frequency/Amplitude/Offset/Duty/Noise fields on both channels (they configured the fake generators). Gone from the code: every path that fabricated samples (sine/square/noise/DC generators, the serial taps, the PAL demo, the local simulation backend) — the scope literally cannot invent data anymore. Kept: everything REAL — enable, V/div, position, coupling, probe, BW limit, invert, deskew, the whole trigger system, cursors, math, stats, deep measure, and replaying real `.enfcap` captures. A pre-R253-c saved config loads cleanly (its generator keys are ignored).

**And the FPS investigation you ordered — done properly, one layer deeper** (`docs/FPS_FORENSICS.md`): the whole path re-walked from socket to presentation, closed hypotheses separated from open ones, and — most importantly — **two new instruments ship in the census**: every second now prints `g50/g95/g99` (the frame-gap distribution's median and tail) and `gN` (the count of mega-gaps > 50 ms), plus `upd=/rnd=` (how many chart updates vs how many actual renders). Why this matters: an average of "25 fps" can mean two completely different diseases — steady frames interrupted by rare huge stalls (environmental), or a pipeline that jittery-cannot hold cadence (ours to fix). **No FPS average in history could tell them apart. This census line can.** The document names the strongest hypothesis (bimodal: steady pipeline + environmental composition gaps — every phase we can measure is small, stalls are rate-independent, GPU load rescues them), the evidence for and against it, and exactly which reading of the new numbers confirms or kills it.

**THE experiment (the decisive one — this is the run the whole investigation was built for):**

| # | Action | Expected |
|---|--------|----------|
| 0 | Pull in `D:\Projech_OcsFFT\git3` → close the exe → Rebuild (clean bin/obj) | builds clean |
| 1 | `tests\run-tests.bat` | `Passed: 2720   Failed: 0` — unchanged (the new instruments are counters, not self-tests; a different number → report only the number) |
| 2 | **The UI sweep:** the scope's channel panel shows ONLY Enable + V/div + Position per channel — no waveform/frequency/amplitude fields anywhere; a run works with the board exactly as before (channels enabled = board channels) | two lean front-end panels; nothing fake left |
| 3 | **THE decisive run, machine otherwise idle: 1ch / 500 kS/s for 60 s → then 2ch / 500 kS/s for 60 s, back-to-back in the same session.** Copy the census (Tools → Copy performance census) after both and paste both | each line now carries `g50/g95/g99 ms gN= upd= rnd=` — THE data the forensics document needs |
| 4 | Read the new numbers with me | the three readings that decide everything are in the card's acceptance row below |

**How to read row 3's numbers (the verdict table):** ① `g50` ≈ 16-33 ms with `gN` ≤ 2 and huge `g99` → **bimodal/environmental** — the pipeline's cadence is fundamentally sound, the enemy is the stall class (then the driver fix is the road and we close the FPS front that way). ② `g95/g99` growing with the channel count → **cadence failure inside the pipeline** — and `rnd=` tells us whether the renderer repeats work (fix: one batch law) or the scheduler starves. ③ `upd` >> `rnd` with `rnd` ≈ fps → SciChart's coalescing works; appends are innocent. ④ `rnd` >> fps → redundant renders — the next law round is already designed. Paste both censuses and the verdict names itself.

**Acceptance for this round:** rows 2-3 — the lean real-data UI, and the two back-to-back censuses with the new fields. (The hunt: 8 found / 3 fixed, unchanged this round; the forensics document IS this round's hunt contribution.)

## Previous card — R253-a (the two-channel law) — the verdict: **PENDING** (superseded by ENF's real-data ruling before the test ran; the law stands and is pinned by static check #113)

## Previous card — R252-c (the chart lifecycle) — the verdict: **PENDING** (superseded by ENF's two-channel decision before the test ran) — the leak fix stands and is now pinned by static check #112; the DigitalLaneChart twin (BUG-008) was caught and fixed one round later in R253-a

## Previous card — R251-s (the lockstep ledger) — the verdict: **PASSED COMPLETELY — long-term pull spread 0.05% (5,959k/5,962k/5,962k against a 1% bar), `lock=` never grew past 8.2k through the worst stall storm yet (fps 9-26, fmax 1275ms, 13.5M overflow — all environmental, the alignment held THROUGH it), and the 3x100k run's t=7s was the law's hard-case proof: `pull=8k/8k/8k` with `buf=209k` held back for the missing siblings; the 2x100k run was flawless end-to-end (fps 38-46, drop=0, 0 gaps, produced=sent)** → the alignment war is closed; the remaining 500k front is the driver question

## Previous card — R251-r (the honest refusal + the WebGL experiment) — the verdict: **a triple confirmation** — console 2718/0; 3 x 1M REFUSED before the board opened (the guard works); the 117 s run produced = sent = 58.7M with phase-2 fps 43-56 (53-85 late), and even 3 x 100k stalled 490-968 ms (the stall is rate-independent, environmental — the final nail); WebGL load "more or less" convicted power management (first phase bled, then fps 83) → but the pump overflowed 20.0M (~34% of the run) and the deficit seconds still biased CH1 ≥ CH2 ≥ CH3 (worst 476k/464k/456k) → R251-s: the lockstep ledger

## Previous card — R251-q (the rotating head) — the verdict: **PASSED COMPLETELY — pull= stayed equal in EVERY second of both runs (even 272k/269k/269k in the worst deficit seconds), the ~1.4 s trace gap is dead; and the 71 s run's second half (t=28-71) was the target itself: fps 44-52, drop=0, the wall draining 914k → 108k** → the only remaining obstacle is the stall pattern, and R251-r's experiment decides it

Two runs. Run 1 (3 x 500k, 71 s): two phases — t=1-27 the stall pattern (fmax 350-741 ms, wall pinned at 1.05M, bled 280-675 kS/s in the stall seconds; 3.49M total ≈ 3.2% over the run, all of it in phase 1; 23 wire gaps + 66,680 unaccounted, all accumulated during the pinned phase — socket backpressure, the wall's symptom); t=28-71 PERFECT (fps 44-52, drop=0, buf 914k → 108k monotonic — the 0.8 debt box repaying ~18k/s net once the stalls stopped; box saw-toothed to 0.5 at t=65-67 when the debt cleared). Run 2 (3 x 1M, 38 s): alignment held everywhere (629k/625k/625k at the worst) but structurally over capacity — the board itself dropped 6.9M at the source (sender ~2.4M samples/s), the host wall bled 1.5-1.8 M/s in stall seconds; fps 7-35. The startup freeze watchdog fired once (1,569 ms — the known first-surface freeze, now covered by the splash).

## Previous card — R251-p (the fair share) — the verdict: **WORKED as designed, and named the next bug** — healthy seconds read pull=565k/561k/561k at 3 x 500k (CH3's starvation dead), 3 x 200k ran 35 s drop=0, the finals cross-check counted 13 real gaps + 47,643 unaccounted the old build stamped "0 gap", and 3 x 1M proved beyond the board itself (2.9M dropped at the source) — but the tail-cut residue biased CH1 ~88k/s over CH3 at over-capacity rates, compounding into the ~1.4 s trace gap ENF photographed → R251-q: the rotating head

The nine runs (17:35-17:39): 3ch/100k 33 s (fps 7-36, box saw-tooth, drop=0); 2ch/100k 13 s (fps 38-74); 2ch/100k again 12 s (fps 12-21, ~700 ms draws); 3ch/200k 35 s (drop=0, buf ≤ 246k, never pinned); 2ch/200k 11 s (drop=0); 3ch/500k 25 s (fps 8-33; pulls equal in the healthy seconds — the fair share's proof; the wall pinned at t≈18 under the ~700 ms stall cluster and bled 3.78M; 13 wire gaps + 47,643 unaccounted, all during the pinned phase = host-side socket backpressure — a symptom of the wall, not a cause); 2ch/500k 13 s (pinned once at t=11, one 333k drop second, recovered); 2ch/1M 1 s (fps 50, clean); 3ch/1M 16 s (fps 44-62 — the stall-free outlier; board dropped 2.9M at the source, host 9.1M, 2,768 unaccounted). The FPS clue of the day: stalls ANTI-correlate with load — every ≤500k run ate recurring 400-700 ms draws while BOTH 1M runs drew 8-11 ms clean: heavy load keeps the iGPU's clocks up (the power-management signature; row 4's experiment decides it). The capacity math also closes the 3 x 500k question: with ~35% stall duty the net drain (~1.46 M/s) sits under the 1.5 M/s arrival — no box depth repays that; the stall fix is the only road (at box 0.8 the headroom over 3 x 500k is 49% once the stalls die).

## Previous card — R251-o (the verdict round + the warm splash) — the verdict: **the per-present ceiling was OVERTURNED by your own 19-run paste** — 2ch/100k drew 41-107 fps (peak 107), 1ch 54-62, 3ch 49-99: no 25-35 ceiling exists, the drain path (CH3 starvation + the 0.5-box deficit) was the real bottleneck → R251-p: the fair share. The warm splash shipped and stays; the AA defaults (both on) stay

The 19 runs (16:20-16:31): consecutive 2ch/100k sweeps 39-80 → 63 → 41-56 → 42-80 → 49-64 → 76-107 fps; 1ch/100k 54-62; a 3ch run 49-99. Environmental ~500 ms stalls persist (one 1114 ms) but no ceiling. The same paste carried the two drain bugs (CH3 at 20-50% of CH1/CH2's pull; the 1.4 M/s box vs 1.5 M/s arrival at 3 x 500k) and the dishonest "0 gap" (6,174 unaccounted at 2x1M) — all fixed by R251-p. Rates re-verified from the same paste: 240 MHz divides exactly at 1M/500k; 200k keeps a constant ~-0.03 Hz; nothing above 1M runs.

## Previous card — R251-n (the sharpness tax) — the verdict: **ZERO EFFECT** — both AA arms read the same steady 21-39 fps (chart visible); the fps is point-count-independent too (500 points = 20k points), so the cost is a FIXED per-present tax on the HD 530's driver path; the post-F9 second read 58 fps (the GPU clock burst) = the power-management signature → R251-o: the verdict + the warm splash

Four runs in two arms. Arm 1 (both AA off, 56 s): steady 21-39, chart-off stretch 43-60; a 979 ms freeze (worst of the saga) and a 16-s stall cluster — drop=0 every line, 253,698 staged undrained at Stop, finals clean (5,614,959 = sent). Arm 2 (fullscreen off, series on — three runs 7-28 s): steady 13-31, chart-off 47-61, 485k undrained on the roughest run — drop=0 everywhere, finals clean every time. The AA switches change nothing measurable on this machine; the defaults (both on) are the shipped config. The wall is now 4-for-4 on stress runs with zero losses. Locked settings unchanged: Auto-detect + force-wait on + unlimited.

## Previous card — R251-m (the stall wall) — the verdict: **HELD — drop=0 through everything, including two pull=0 seconds and a 16-second stall cluster (61 s run, buf peaked 522k of the 1M wall, pump moved 18,204,417 = 3 × 6,069,004 produced − 2,595 still in the border rings)**; the healthy run drained 10.6M with 13,965 undrained → the ring-bleed class is closed; the steady-state fps is the only open front → R251-n

Two runs. Run 1 (61 s, the stress run): ~21 stall-seconds (fmax 400-646 ms), the tail t=44-59 = stall EVERY second, two census seconds swallowed whole by freezes (DispatcherTimers do not fire mid-freeze — t=7/15/39/50/54/57 missing), pull=0 S/s at t=55-56 (the UI thread drained NOTHING for entire seconds) — and drop=0 in every line, 0 overflow-dropped anywhere in the chain, finals clean. Run 2 (35 s, healthy): fps 25-34 steady, buf mostly < 10k, 13,965 undrained of 10,643,085 moved. The startup freeze stays 1.8-2.5 s (first-surface engine init — on the watch list). Honest boundary: the wall is 1M samples/ch (~10 s at 100 kS/s); a stall-EVERY-second regime nets ~+28k/s/ch into the wall — run 1's cluster would have reached the wall's end after ~35-40 more seconds. The wall absorbs STALLS of any length; a SUSTAINED under-drain regime is the fps problem — which is R251-n's to fix.

## Previous card — R251-l (the frame cap) — the verdict: force-wait WON (drop=0 through every stall), cap-30 LOST (2,449,723 dropped) → the stalls are environmental; R251-m builds the structural wall

Arm A (force-wait ON + unlimited + D3D11): fps 19-26 typical with dips to 10-16 in stall seconds, ~9-10 spikes of ~500 ms in 53 s (including one at the F9 transition with the chart off), buf peaked 136.5k — **but drop=0 in every second and clean finals**. Arm B (force-wait OFF + cap 30): stalls clustered ~1.8 s apart, buf pinned at 262,144 again and again, **2,449,723 overflow-dropped in ~45 s** (~54% of everything the board sent), and the cap did not even govern the UI pass rate (chart-off seconds read 72-79 fps). Locked settings: Auto-detect + force-wait ON + unlimited. (The paste's first run was the stale D3D9 config — noted, no census; the self-test's two "not json" config warnings are its own negative fixtures.)


## Previous card — R251-k (the engine A/B) — the verdict: D3D9 did NOT cure the spikes and added a constant ~50 ms per-pass cost (even a 200-point window drew 50-65 ms; the hidden chart cost 61-63 ms) — D3D11's normal draws were 6-13 ms → back to Auto; the spikes are backend-independent → R251-l

**Your F9 test ended the investigation: the chart's own DRAW is the stall.** With the chart visible the draw ran up to **506 ms** (dmax — on a series of only ~9.4k points per channel, which SciChart draws in single-digit milliseconds on a healthy machine); hidden, the app instantly sat at **55-60 FPS with 8-11 ms draws** and the backlog drained. Every app phase stayed innocent the whole time. That leaves the GPU/driver path — and your machine's iGPU (HD 530, 128 MB VRAM) is running SciChart on **DirectX 11** (the log said "Use Direct3D9 - False").

This build adds the official engine levers (Settings → Performance → CHART RENDERER, effect after restart — the startup log line `SciChart engine backend —` names what actually engaged):

- **DirectX backend:** Auto-detect / **DirectX 9c** / DirectX 11
- **Force wait for GPU** — the documented lever for drivers that report GPU idle wrongly (the classic Intel iGPU stutter class)

| # | Action | Expected |
|---|--------|----------|
| 0 | Pull in `D:\Projech_OcsFFT\git3` → close the exe → Rebuild (clean bin/obj) | builds clean |
| 1 | `tests\run-tests.bat` | `Passed: 2682   Failed: 0` (unchanged — engine round) |
| 2 | Settings → Performance → DirectX backend = **DirectX 9c** → OK → restart | the startup log: `SciChart engine backend — GPU (DirectX 9c).` |
| 3 | Ctrl+F5, the same state (3ch, 100 kS/s, 20 ms), 30 s | **the moment of truth: dmax stays small (no 400-500 ms draws) and fps holds 40-60** |
| 4 | Tools → Copy performance census → paste | the D3D9 census |
| 5 | If D3D9 did NOT cure it: Settings → also tick **Force wait for GPU** → restart → 30 s → paste | the deterministic-submission census |
| 6 | Whichever mode wins, leave it — and note it in your reply | the config persists; "auto" stays the default for other machines |

**The decision table:** D3D9 cures it → the HD 530's D3D11 driver path was the staller (a known iGPU class — we ship with your setting persisted). D3D9 no better + force-wait cures it → the driver's idle reporting. Neither → the next round goes deeper into SciChart's own render settings (quality/anti-aliasing/resampling modes) with dmax still watching.


## Previous card — R251-j (the render-pass separator) — the verdict landed: chart visible = dmax 443-506 ms, fps 11-31 · chart hidden = dmax 8-11 ms, fps 48-60 → the chart DRAW itself stalls → R251-k attacks the draw path

**Your census was the breakthrough — thank you.** What it proved: every phase of OUR code is innocent (tmax ≤ 7.3 ms, rmax ≤ 0.2, smax ≤ 2.1, ovmax ≤ 11.6, GC ≈ 0) while the frame gaps ran **90-557 ms** — so the time is spent INSIDE the render pass itself. It also showed the tap ring pinned at capacity (buf = 262k) with **1,020,729 samples overflow-dropped** — the render stalls starve the ticks, the ticks under-pull, the ring bleeds. The stalls are even quantized (~500 ms), which smells like driver/compositor behavior.

This build splits the render pass into its two layers and names the owner:

- **dmax** (new in every census line) = the worst CHART DRAW time (frame start → SciChart finished drawing).
- **F9** = hide/show the whole chart mid-run. The window keeps rendering, the ticks keep draining — but SciChart draws nothing.
- Every census line now also carries **cfg=** (channels/rate/window), **chart=off** when hidden, and **drop=** (the live overflow rate) — pasted lines are self-describing.

| # | Action | Expected |
|---|--------|----------|
| 0 | Pull in `D:\Projech_OcsFFT\git3` → close the exe → Rebuild (clean bin/obj) | builds clean |
| 1 | `tests\run-tests.bat` | `Passed: 2682   Failed: 0` (unchanged — instrument round) |
| 2 | Ctrl+F5, your usual worst state (whatever you ran last time is fine — cfg= records it), let it run 10 s | census lines with `dmax=` — note what dmax reads while it stutters |
| 3 | Press **F9** (chart hides — the hint line confirms), keep running 10 s | the separator moment: **fmax collapses (small gaps, fps jumps) ⇒ SciChart's draw owned the stalls** · **fmax stays ~500 ms ⇒ the time is WPF layout / DWM / driver** |
| 4 | F9 again (chart back), 5 s, Stop | the three segments in one paste |
| 5 | Tools → Copy performance census → paste all lines here | one paste decides the next round: the dmax/fmax/chart=off pattern is the verdict |

**Reading the verdict:** dmax ~40-500 ms = the chart draw itself (next round: SciChart render settings — resampling mode, quality, the D3D9/D3D11 engine choice). dmax small but fmax ~500 ms with the chart VISIBLE = between the draw and the frame (layout/DWM/driver). F9-hidden segments with fmax still big = outside the chart entirely (the window's own tree / OS compositor / GPU driver).


## Previous card — R251-i (the traceable build) — the first census arrived and SPOKE: every app phase innocent, the ring pinned, 1.02M samples overflow-dropped, gaps 90-557 ms → R251-j splits the render pass itself

Your standalone run read **fps 10-35** — but nothing in that number says WHICH build it ran (the distribution law might not even have been in it — the law was shipped in the same round you tested). This round ends that class of doubt forever:

1. **Every census line now carries its build id** (`census build=R251-i t=3s fps=…`), the startup log names the build, and the self-test header tag is bumped (it had been stale since R191!).
2. **Tools → "Copy performance census (last 64 s)"** — one click puts the last 64 census lines on the clipboard, ready to paste into the chat. That menu item exists ONLY in this build — seeing it is itself the proof you are on the new build.

| # | Action | Expected |
|---|--------|----------|
| 0 | Pull in `D:\Projech_OcsFFT\git3` → close the exe → Rebuild (clean bin/obj) | builds clean |
| 1 | `tests\run-tests.bat` | `Passed: 2682   Failed: 0` (unchanged — app-side round) |
| 2 | Settings → Performance → Software renderer **unticked** (the A/B verdict) | GPU stays |
| 3 | **Power hygiene** (a strong CPU on a Balanced/battery plan oscillates its clocks all by itself): plugged in, Windows power plan = High performance | — |
| 4 | Start WITHOUT the debugger (**Ctrl+F5**), worst state (3ch, 200 kS/s, the same s/div), 30 s | fps higher and steadier — or not; either way row 5 decides |
| 5 | **Tools → Copy performance census (last 64 s)** → paste the lines into the chat | ~30 lines, each starting `census build=R251-i` — THE data. fmax names the dips' depth; tmax/rmax/smax/ovmax/gen1 name their owner; whatever still dips gets the next round |

**What the census columns mean (one read):** `fps` = frames/s average · `fmax` = the WORST gap between two frames that second (the dip's depth — the average hides it) · `tick/tmax` = the drain tick's typical/worst time · `rmax/smax/ovmax` = the worst readout/status/overview phase · `buf` = the tap backlog · `ser` = the render series depth (must stay ≤ ~16k) · `vis` = visible samples/ch · `gen0/gen1/gen2` = GC collections per second. **The verdict rule: whichever maximum is big when fmax is big — that is the dip's owner. All maxima small + fmax big = inside SciChart's render internals → the next round goes there.**

No F5 numbers anymore — the debugger's first-chance notifications alone can halve a frame rate.


## Previous card — R251-h (the distribution law) — shipped; the standalone run still read 10-35 WITHOUT a build id → R251-i makes every report name its build

**Your A/B was the verdict we needed: WITH the tick (software renderer) it got SLOWER → the frame time is NOT in the GPU.** Keep the renderer on GPU (untick the box — the setting persists). Two more things came out of this round:

1. **The distribution law:** SciChart's own performance docs say that when a series' `IsSortedAscending` flag is false **or unknown**, the engine falls back to a **no-resampling path that is orders of magnitude slower**. Our stream series is sorted *by construction* (the anti-backward law from the unsorted-throw fix) — but we never TOLD SciChart. This build declares it officially (`UserDefinedDistributionCalculator` — the API verified against the repo's own SciChart 8.0.0.27737 DLLs with a .NET metadata walk). This is the renderer side's last unexcluded suspect for the see-saw.
2. **The debugger confound:** every FPS number you have sent so far ran UNDER THE DEBUGGER (the logs show VS symbol loading and first-chance exception notifications — each one costs the debugger an IPC round-trip). Honest FPS numbers need the app **standalone**: start it WITHOUT debugging (Ctrl+F5) or double-click the exe.

| # | Action | Expected |
|---|--------|----------|
| 0 | Pull in `D:\Projech_OcsFFT\git3` → close the exe → Rebuild (clean bin/obj) | builds clean |
| 1 | `tests\run-tests.bat` | `Passed: 2682   Failed: 0` (unchanged — chart-side round) |
| 2 | Settings → Performance → **untick** "Software renderer" → OK | the GPU renderer stays (the A/B verdict) |
| 3 | Run the app → Tools → Run self-test… | `Failed: 0` |
| 4 | **Standalone run:** start WITHOUT the debugger (Ctrl+F5 or double-click `bin\Debug\net472\Enf.OcsFFT.App.exe`), worst state (3ch, 200 kS/s, the same s/div), 30 s → Stop | **fps higher and steadier than every previous report** (no debugger + the distribution law + the demand law + the time box together) |
| 5 | Open the log (the `census` lines — Tools → Open log folder, or the newest file in the log dir) and send them | the census lines are the naming data: fmax vs tmax/rmax/smax/ovmax/gen1 — whatever still dips gets the next round |
| 6 | Stop at the end | 0 gaps, 0 dropped |

If fps still dips in the standalone run WITH all phase maxima small: the renderer-side question is closed honestly (GPU + declared-sorted + law-capped series) and the census lines decide the next target.


## Previous card — R251-g (the audit round) — the A/B ran: the software renderer was SLOWER → the GPU is exonerated and stays; the census instruments shipped → R251-h closes the renderer question and reads the verdict

You asked the right question: **why would FPS oscillate AT ALL when everything is bounded?** The audit read every UI-thread phase end-to-end with fresh eyes and the answer is structural: **everything shares ONE thread.** The drain tick, the chart append, the axis push, the overview, the readouts, the status refresh, the rendering itself — and three amplifiers sat on top: (1) the drain budget pulled up to 3× after every stall — a long tick delays the next tick, the backlog grows, the next tick pulls triple again (a self-sustaining oscillation — THE see-saw generator); (2) the tick fired at 8 ms (125 Hz) for a 60 Hz display — double the fixed cost and double the tick/render collisions for nothing; (3) the GPU: SciChart itself warned your Intel HD 530 (128 MB VRAM) is marginal — GPU frame times can see-saw on their own.

**This build:** the tick never fires faster than 16 ms (the demand law); the drain's pull phase is time-boxed at half the interval (no tick can ever hog the thread — a backlog repays gradually, `buf` shows it); and the census line now names the dip's owner every second: `fmax` (the worst frame gap — the see-saw's DEPTH, which the FPS average hides), `tmax/rmax/smax/ovmax` (the worst cost of each phase: drain tick / 15 Hz readout / status / overview), and `gen1` (the mid-generation GC pauses). Plus the **renderer A/B switch**: Settings → Performance → "Software renderer" (restart) — the official SciChart switch; the startup log line `SciChart renderer —` names the active mode.

| # | Action | Expected |
|---|--------|----------|
| 0 | Pull in `D:\Projech_OcsFFT\git3` → close the exe → Rebuild (clean bin/obj) | builds clean |
| 1 | `tests\run-tests.bat` | `Passed: 2682   Failed: 0` (unchanged — this round is window/chart-side) |
| 2 | Run the app → Tools → Run self-test… | `Failed: 0` |
| 3 | **The naming run:** your WORST state (3 channels, 200 kS/s, the same s/div), 30 s — then Stop → open the log (Tools → Open log folder) → copy the `census` lines | **fps steadier already** (the demand law + the time box). The census lines are the verdict — see row 5 |
| 4 | **The A/B run:** Settings → Performance → tick "Software renderer" → OK → restart → the SAME state 30 s → the census lines again | if the dips VANISH with the software renderer → the frame time lives in the GPU/driver (the HD 530 verdict); if UNCHANGED → the renderer is exonerated and tmax names the phase |
| 5 | The verdict table (one read) | fmax high + tmax high → the tick; + smax → the status; + ovmax → the overview; + gen1 > 0 → GC pauses; **all maxima small + fmax high → the renderer itself (row 4 decides GPU vs software)** |
| 6 | Your mode-switch test mid-run | the fps holds (the cap + the box bound what a restart used to reset) |

Send: the census lines from BOTH runs (rows 3 and 4). Those two blocks of ~30 lines each end the investigation — every path is now instrumented, every theory has a number.


## Previous card — R251-f (the flow census) — the instruments shipped; the board still see-saws 15-50 → R251-g decomposes it

Your report drew a precise signature: **good the first second, slowing onto a ~15 FPS floor by ~7 s, and a display-mode switch instantly restoring FPS.** That is a data structure FILLING — the cost grows with accumulated stream state until the structure is full, then it stands on the boundary (your word). Two structural finds came out of the reading, both fixed in this build:

1. **The render-density law was not running at 100 kS/s on your machine.** The slice path only engaged when the tick budget reached 4096 — on an 8 ms tier, 100 kS/s budgets 2400 → the old legacy path ran → every sample rendered raw. The slice length is now budget-adaptive (min(4096, budget)) — the law engages at EVERY rate including the new 10k/50k rungs.
2. **The render series' FIFO was the filling structure.** 131072 points of render-series history, fed at the envelope's pace (budget/window values per second ≈ 6.5 s to fill at a 0.2 s window) — matching your 3-7 s decline onto the floor. The render series now rides a law cap (4× the display budget, ~16k points); the MIRROR keeps the full 131072-point scrollback for cursors/overview — only the render series shrank.

**The instruments you asked for:** the status line grew **ser** (the render series depth per channel), and the app now writes a **per-second census line** to the log — the M→N record: `census t=3s fps=.. tick=..ms pull=.. buf=.. ser=.. vis=.. gen0=.. gen2=..`. The console battery grew the 16-state headless census (your 1/2/3/4-channel × rate matrix, 5 simulated seconds each, every structural invariant asserted).

| # | Action | Expected |
|---|--------|----------|
| 0 | Pull in `D:\Projech_OcsFFT\git3` → close the exe → Rebuild (clean bin/obj) | builds clean |
| 1 | `tests\run-tests.bat` | `Passed: 2682   Failed: 0` (2678 + 4 census states) |
| 2 | Run the app → Tools → Run self-test… | `Failed: 0` |
| 3 | **The sweep** — same wiring, close terminals. For each state in **{1ch, 2ch, 3ch, 4ch} × {10 kS/s, 50 kS/s, 100 kS/s, 200 kS/s}** (the RateCombo has the two new rungs): run 12-15 s at the SAME s/div every time; note the status line at t≈1 s, 3 s, 7 s, 12 s (fps · ser · buf · vis · gen2) — or paste the `census` lines from the log | the 16-row table. `ser` should stay ≤ ~16k (the law cap) and **fps should HOLD instead of flooring**. If a rate is refused by the board (its own rate table), write "refused" for that row — that is a firmware-side answer, not a bug |
| 4 | The smoking-gun read | if fps still floors **with ser flat and buf ~0 and gen2 0**, the data path is proven innocent and the renderer itself (SciChart's resampler settings) is the next round's target |
| 5 | Your mode-switch test: mid-run at the worst state, switch display X-Y → back to Y-T | the trace restarts fresh — and this time the fps should STAY high for 15+ s (the cap bounds what a restart used to reset) |
| 6 | Stop at the worst state | 0 gaps, 0 dropped on every channel |

Your two theories, answered by the reading: (a) **different frequencies do not change the render cost** — the chart is paid per SAMPLE, and every channel pushes the same samples/s whatever its tone; the CH2+CH3 pair anomaly stays a device-side question until your census table says otherwise. (b) **rate >> signal frequency is real** — that is exactly the visible density (`vis`): the new 10k/50k rungs make the law measurable on the board (the SET payload carries the VALUE — the board needs no protocol change, but its firmware may have its own rate table; a refusal is an honest error we want to see).

If a row differs: the row + the four snapshots (t=1/3/7/12) + the s/div — that names the stage.


## Previous card — R251-e (the render-density law + the anti-backward redesign) — shipped green; the board then reported the ~15 FPS floor after seconds → R251-f

Your numbers drew the map: FPS 15-32 (dips to 11), combos taking 3-4 s to open, 100 kS/s running 5-10% better than 200 kS/s. That is the renderer, not the data path: at a timebase wide enough to see 50 Hz the window holds TENS OF THOUSANDS of visible samples per channel, and the chart walks EVERY one of them EVERY render frame (30-90 ms frames). And because WPF schedules input BELOW render priority, a saturated renderer starves the UI — that is why a combo took seconds. **The fix (R251e):** over the display budget the chart now receives ONE MIN/MAX PAIR PER PIXEL-WIDE BUCKET instead of every sample (the honest scope display — nothing can hide between the pair; the raw stream still feeds the cursors/overview/scrollback exactly). The renderer's per-frame work stops scaling with the sample rate and the timebase. The status line grew the decision instruments: **buf** (the live tap backlog) and **vis** (visible samples per channel).

| # | Action | Expected |
|---|--------|----------|
| 0 | Pull the branch in `D:\Projech_OcsFFT\git3` → close the exe → Rebuild (clean bin/obj) | builds clean |
| 1 | `tests\run-tests.bat` | `Passed: 2678   Failed: 0` (2669 + 9 envelope-law checks) |
| 2 | Run the app → Tools → Run self-test… | `Failed: 0` |
| 3 | Same wiring, close terminals → **CH1+CH2+CH3**, Rate 200 kHz, the SAME s/div you tested at before → Run ~30 s | three stable traces; FPS steady (expected ~45-60); **combos and menus open INSTANTLY** (the input-starvation test); gen2 0/s; tick ≪ budget; **buf ~0** |
| 4 | Stop | 0 gaps, 0 dropped on every channel |
| 5 | The pair sweep, ~10 s each, SAME s/div every time: **CH1+CH3** → **CH2+CH3** → **CH1+CH2** | all three pairs now behave the SAME — and the full status line (FPS/tick/GC/buf/vis) from each is the data that settles your CH2+CH3 observation (if one pair still lags WITH gen2 0, buf 0, tick low — that combination points at the device side, and the next round digs the firmware) |
| 6 | Rate 100 kS/s vs 200 kS/s, same s/div | FPS now ~IDENTICAL — the render cost no longer scales with the sample rate (the law's proof) |

Note: at a wide timebase the trace is now the min/max envelope (visually identical at this density — a spike becomes its bucket's vertical line); zoom in and the window falls under the budget → the exact raw path returns automatically.

**The fix since your last run (the SciChart "unsorted in the X-Direction" error you hit):** the first build's decimated pairs carried duplicate X values and their time base came from a second counter running parallel to the chart's own — any mid-run event that divorced the two counters (a display-mode switch back to Y-T, Auto-set mid-run, sinc, ...) could land a pair BEHIND the series' last X, and SciChart throws exactly once and rejects the batch. The redesign makes the error impossible BY CONSTRUCTION: each pair now carries the TRUE indices of its extrema in time order (strictly ascending X always — flat buckets span first→last), and every append re-anchors onto the chart's own stream position — the parallel counter is deleted. The decimator also now sees the TRANSFORMED values (V/div + position), so the envelope trace can no longer jump scale. **If any SciChart error dialog ever appears again: note the EXACT action you did in the second before it (mode switch? Auto-set? sinc? timebase?) — that action names the remaining divergent path.**

If a row differs: the row number + the full status line (FPS · tick · GC · buf · vis) + the s/div — that quintet names the bottleneck in one line.


## Previous card — R251-d (the interface + tail fixes) — slice law ENGAGED; the remaining see-saw root-caused as RENDER DENSITY (R251-e)

Your three failures were the round's diagnosis, exactly: (1) "DeviceStreamSource IS the buffered source — FAIL" meant the class carried the GenerateInto METHOD but not the INTERFACE declaration — the scope's cast returned null and **the whole zero-alloc slice path never ran; your board executed the old code**, which is why nothing improved. The declaration is fixed and now pinned by a static check (that class of omission can never ship again). (2)+(3) the slice-loop failures exposed a real second bug: the loop's probe DRAINED a short tail and dropped it (a silent data gap) — the loop now pulls only CERTAIN full slices (a BufferedCount gate); a sub-slice tail stays in the ring for the next tick, untouched. Same card as R251-c, really run this time:

| # | Action | Expected |
|---|--------|----------|
| 0 | Pull the branch in `D:\Projech_OcsFFT\git3` → close the exe → Rebuild (clean bin/obj) | builds clean |
| 1 | `tests\run-tests.bat` | `Passed: 2669   Failed: 0` (your 2666+3 — the same 8 R251c checks, all passing now) |
| 2 | Run the app → Tools → Run self-test… | `Failed: 0` |
| 3 | Same wiring (PA4→PA3 · PA5→PA6 · PH10→PF7), close terminals → **CH1+CH2+CH3** on "ENF board (live)", Rate 200 kHz → Run, watch ~30 s | three stable traces; the status line's **"GC gen0 …/s · gen2 …/s" — gen2 must read 0/s**; FPS STEADY (no 9-45 see-saw); tick ms well under budget 33 ms |
| 4 | Stop | **0 gaps, 0 dropped** on every channel |
| 5 | The stress row: CH1+CH2+CH3 + **CH4 on a local source** (e.g. the 1 kHz demo sine) → Run ~20 s | four traces live; the three ENF channels stay steady |
| 6 | (the mechanism proof) only CH1, 5 s | the GC readout and FPS behaviour IDENTICAL to the 3-channel run — the channel-count dependence is gone |

If a row differs: the row number + what you saw — and if row 3 still see-saws WHILE gen2 reads 0/s and tick stays low, that combination would disprove the GC theory and point the next round at the renderer (the tick/FPS/GC triple is exactly the instrument for that call).


## Previous card — R251-c (the zero-alloc slice law) — SHIPPED DEAD ON THE BOARD: the class forgot the interface declaration, the slice path never engaged (your battery caught it); fixed + a second real bug (the tail drain-drop) as R251-d

Your "20-30% better" told me the drain law was right but not the whole story. The full audit of the hot path found the deeper culprit: **every pull allocated a fresh array, and at the drain-law budget (19 800 samples = 158 KB) every one of them landed on the Large Object Heap** — ~90 LOH allocations per second at three channels. The LOH is only reclaimed by **Gen2 garbage collections**, and every Gen2 collection is a UI freeze: the periodic freezes, the FPS see-saw, and it scales with the CHANNEL COUNT (which is exactly why CH1+CH3 and CH2+CH3 were equally bad — your pair tests disproved the different-frequencies theory and pointed at pure channel-count scaling). **The fix (R251c):** the live tick now drains in FIXED 4096-sample slices (32 KB — under the 85 KB LOH threshold by construction) through one REUSED caller-owned buffer per channel — zero allocation per tick in steady state, so nothing ever retires to the LOH. A new status-line readout makes the mechanism visible: **"GC gen0 X/s · gen2 Y/s"** — before the fix a live 3-channel run shows a non-zero gen2 rate; after it, gen2 must read **0/s**.

| # | Action | Expected |
|---|--------|----------|
| 0 | Pull the branch in `D:\Projech_OcsFFT\git3` → close the exe → Rebuild (clean bin/obj) | builds clean |
| 1 | `tests\run-tests.bat` | `Passed: 2669   Failed: 0` (2661 + 8: the GenerateInto law, the slice/LOH law) |
| 2 | Run the app → Tools → Run self-test… | `Failed: 0` (grows by the same 8) |
| 3 | Same wiring (PA4→PA3 · PA5→PA6 · PH10→PF7), close terminals → enable **CH1+CH2+CH3** on "ENF board (live)", Rate 200 kHz → Run, watch ~30 s | three stable traces; **the status line now shows "GC gen0 …/s · gen2 …/s" — gen2 must read 0/s** and the FPS must be STEADY (no see-saw); tick ms well under budget |
| 4 | Stop | the loss account reads **0 gaps, 0 dropped** on every channel |
| 5 | The stress row you asked about: enable **CH1+CH2+CH3 and add CH4 on a LOCAL source** (e.g. CH4 = "Device stream" is not allowed to mix — use CH4 = the 1 kHz demo sine) → Run ~20 s | four traces live; the three ENF channels stay steady — the per-channel tick cost is now ~0.5 ms, so channel count is no longer the enemy (the board itself caps at 3 ENF channels) |
| 6 | (optional, the confirmation for the record) switch CH1..CH3 off, enable only CH1, watch 5 s | the GC readout and FPS behaviour IDENTICAL to the 3-channel run — the channel-count dependence is gone |

If every row matches, reply "card R251-c OK" (+ the status line's GC/tick/FPS numbers from row 3 — they are the proof of the mechanism). If a row differs, the row number + what you saw.


## Previous card — R251-b (the drain law) — CONFIRMED PARTIAL: 2661/0 green, ~20-30% better; the deeper cause (the LOH/Gen2 churn) found and fixed as R251-c

Your R251 run did its job twice over: the three frequencies were EXACT on all channels, and the FPS see-saw you reported was the round's real find. **Root cause (measured, not guessed):** the live tick's pull budget was divided by the ENABLED CHANNEL COUNT — at one channel it drained 606 kS/s against 200 kS/s of arrival (3x headroom, smooth), at three channels it collapsed to 202 kS/s against 200 kS/s — **one percent of headroom**. One delayed tick (a GC pause, a heavy frame) built a backlog the cap could never repay; the 256k-sample tap rings filled in ~1.3 s, overflow dropped the OLDEST samples (the visible trace jumps) and every later tick pulled the MAXIMUM — the heaviest work — so the UI slowed further: a feedback loop, hence the FPS going up and down. **The fix (R251b):** the budget now follows the DRAIN LAW — rate x tick-interval x 3 catch-up ticks, independent of the channel count (it lives in Core as `StreamDrain` with 6 pinned self-test checks). Also fixed: the two console failures were MY hand-computed hex strings with the TLV length/value transposed — the device's payloads were RIGHT (`10 01 07` / `10 01 06`); the expectations now say the correct bytes.

| # | Action | Expected |
|---|--------|----------|
| 0 | Pull the branch in `D:\Projech_OcsFFT\git3` → close the exe → Rebuild (clean bin/obj) | builds clean |
| 1 | `tests\run-tests.bat` | `Passed: 2661   Failed: 0` (2653 + the 2 corrected hex strings + 6 drain-law checks) |
| 2 | Run the app → Tools → Run self-test… | `Failed: 0` (grows by the same 8) |
| 3 | Same wiring (PA4→PA3 · PA5→PA6 · PH10→PF7), close terminals → enable **CH1+CH2+CH3** on "ENF board (live)", Rate 200 kHz → Run, watch for ~30 s | **three stable traces** (50 Hz / 100 Hz / 1 kHz-PWM as before) and the status line's FPS STEADY (no see-saw); "tick X ms / budget 33 ms" stays well under budget; no trace jumps |
| 4 | Stop | the loss account reads **0 gaps, 0 dropped** on every channel (the tap rings no longer overflow) |
| 5 | Enable only **CH2+CH3** → Run ~15 s | two stable traces — same law, any subset |

If every row matches, reply "card R251-b OK". If a row differs, reply the row number + what you saw (for row 3, the FPS/tick numbers you see after ~30 s are the useful part).


## Previous card — R251 (the C# 3-channel mapping) — BUILT GREEN; console 2653/2 (both failures were MY test-string bug, see R251-b) and the FPS see-saw root-caused as R251-b

The board round is green, so the app catches up: **the ENF device in C# now offers CH1/CH2/CH3** (PA3/PA6/PF7), the request selects any subset (the mask law — the SET payload carries the real mask), every data datagram becomes ONE lockstep multi-channel frame, and the scope maps **scope channel CHn → board channel CHn** (enable CH1+CH2+CH3, all three on "ENF board (live)"). The honest rate window (3663 Hz..2.0 MS/s) is now refused locally before the wire. The sandbox has no .NET compiler — **your build is the first compile**; paste any CS error verbatim if one appears.

| # | Action | Expected |
|---|--------|----------|
| 0 | Pull the branch in `D:\Projech_OcsFFT\git3` → close the exe → Rebuild in Visual Studio (clean bin/obj) | builds clean (Transport + App; if not, paste the CS error — it gets fixed same-round) |
| 1 | `tests\run-tests.bat` | `Passed: 2655   Failed: 0` (2639 + 16 new R251 checks: the 3-channel session, the subset law, the rate window, the new caps) |
| 2 | Run the app → Tools → Run self-test… | `Failed: 0` (the count grows by the same 16) |
| 3 | Keep the three jumpers (PA4→PA3 · PA5→PA6 · PH10→PF7), close every terminal → in the scope enable **CH1+CH2+CH3**, all three Source = "ENF board (live)", Rate 200 kHz → Run | **three live traces**: CH1 ≈ 50 Hz sine (Vpp ≈ 2.8 V), CH2 ≈ 100 Hz sine, CH3 ≈ 1 kHz PWM at ≈ 30% high (set 1 V/div to start). If the board is silent: the app's first UDP receive triggers the Windows Firewall prompt — Allow it (the error text carries the full checklist) |
| 4 | Stop | the ConfigHint/log line carries the finals (produced = sent, dropped 0) — the same numbers the bench capture printed |
| 5 | Enable only **CH2+CH3** (both on "ENF board (live)") → Run | two live traces (the 100 Hz sine + the 1 kHz PWM) — the subset law in the app: the board packs exactly what was asked |

If every row matches, reply "card R251 OK". If a row differs, reply the row number + what you saw.


## Previous card — R250-a (the `-p1f` board round: THREE engines + the PWM loop) — CLOSED GREEN 2026-09-30, first flash, 7/7 rows

The firmware round you gave GO to is in: **three ADC engines** (CH1 = PA3/TIM6 · CH2 = PA6/TIM8 · CH3 = PF7/TIM3, **your DMA1_Stream5 ruling executed** — no BDMA), the **36 MHz async kernel**, the rate window **3663 Hz … 2.0 MS/s** (an honest ERR_PARAM outside it), the **PWM generator on PH10** (TIM5_CH1, auto-started at **1 kHz / 30 %**), grid-unit counters, and `--channels MASK` in the capture tool. Everything is pinned host-side: port stubs 81/81, host C 112/112, twin 148/148, goldens in sync.

| # | Action | Expected |
|---|--------|----------|
| 0 | Pull the branch in `D:\Projech_OcsFFT\git3` (Git Bash: `git fetch origin && git pull` on `arena/01a0aa09-projech-ocsfft`), then in CubeIDE: **the ONLY main.c edit** — the version string → `"enf-hw 0.1.0-p1f"` → Rebuild + flash | ✓ DONE — flashed; the device answers **enf-hw 0.1.0-p1f** |
| 1 | Close every terminal → run **`tools\enf-allow-udp.bat`** once (the standing machine setup) | ✓ DONE — UDP (223,258 samples) and the serial DBG echo both flowed |
| 2 | Wire the three jumpers: **PA4→PA3** · **PA5→PA6** · **PH10→PF7** | ✓ DONE — all three loops live (the signals are the proof) |
| 3 | `cd /d D:\Projech_OcsFFT\git3\tools\mirrors` then `python mirror_hw_proto.py capture --com COM5 --rate 200000 --channels 7` | ✓ **GREEN (2026-09-30)**: **223,258 grid samples / 3 channels / dseq gaps 0, produced = sent = 223,258, dropped 0** · CH1 **49.7 Hz**, Vpp 2.836 V · CH2 **99.9 Hz**, Vpp 2.833 V · CH3 **1000.2 Hz / duty 30.0 %**, full-swing 0.000..3.195 V (the mean = 29.1 % of the swing — the independent duty cross-check) · `DBG pwm: TIM5.CR1=00000001 PSC=3 ARR=59999 CCR1=18000` echoed in band — the exact §9-pinned registers |
| 4 | Same capture again with `--channels 3` | ✓ **GREEN**: **222,564 grid samples on 2 channels**, gaps 0, produced = sent, dropped 0 · CH1 **50.3 Hz** / Vpp 2.830 V · CH2 **100.2 Hz** / Vpp 2.837 V — the mask law |
| 5 | Same capture with NO `--channels` | ✓ **GREEN**: **223,166 grid samples on 1 channel**, gaps 0, produced = sent, dropped 0 · CH1 **50.2 Hz** / Vpp 2.830 V — the pre-P1f behaviour, unchanged |
| 6 | `python mirror_hw_proto.py capture --com COM5 --rate 3000 --channels 7` | ✓ **GREEN**: **START refused (3)** — ERR_PARAM, nothing streamed (the tool's hint text still said "is this the -p1c engine build?", a stale string; fixed after the run: the refusal message is now rate-window aware — below 3663 Hz it names the ARR floor, above 2M the kernel ceiling) |

**CLOSED GREEN — all 7 rows on the board, 2026-09-30, first flash.** The `-p1f` round is proven on silicon: three engines concurrent (mask 7/3/1 all honest), the PWM loop measured 1000.2 Hz / 30.0% register-exact, zero dseq gaps and produced = sent on every run, and the 3000 Hz ERR_PARAM refusal honest. The C# 3-channel mapping round opens on this card. **The C# 3-channel mapping is deliberately NOT in this round** (the app stays single-channel; `EnfDevice.cs` gate untouched) — it opens the next round on top of this card.

## Previous card — R249-c (the final wiring + «دو کانال همزمان + کانال سوم PWM»; the helper gate) — CLOSED GREEN by ENF's rulings

The helper v0.2 arrived (ENF pushed it himself, commit 26ad4fd) and confirmed the wiring table line by line; the simultaneity level is **(a) as wired** (level 1, the port keeps the per-ADC trigger table for the level-2 one-row upgrade); the ADC3 DMA ruling is **DMA1_Stream5**; **GO** given — executed as R250/`-p1f` (see HARDWARE_EPOCH §12 "R250 — EXECUTED").

## Previous card — R249-b (one ADC per channel; the PF10 gate) — SUPERSEDED by R249-c (ENF's final wiring: PF7/TIM3 + TIM5-PWM/PH10; helper v0.2 pending)

## Previous card — R249-a (the 3-ADC pin ruling + the Vpp decode) — SUPERSEDED by R249-b (ENF decided: one ADC per channel)

## Previous card — R248-3 (round 6, the median law) — the live frequency row green in substance (50.0 Hz on the board tone); the 2639/0 console count line still owed as row 0 of the current card

## Previous card — R248-3 (round 5) — the metrology rewrite, the low rungs, the greyed fields, the paste-proof firewall script — SUPERSEDED by round 6 (its one failing check root-caused and fixed)

## Previous card — R248-2 (PHASE 2: the ENF device backend) — CLOSED GREEN: console 2627/0, app 2630/0

Shipped as `712cd5e` + the same-evening fix round `676a832` (the build caught sibling-privates CS0103 ×10 + the two-level `Samples` map misread CS1503 ×3; both now permanent static checks 96/97, and a real pre-existing `_mask_csharp` verbatim-string bug was fixed on the way). ENF's run: the "Transport/ENF device (R248)" section 20/20, both runners `Failed: 0`.

## Previous card — R248-1 (P1 CLOSED — the ENF protocol in the C# suite) — CLOSED GREEN: console 2609/0 after the TLV-law/volts/stale-licensing fixes

The `-p1e` round closed the loopback: **PA4→PA3 measured 50.4 Hz (Vpp 2.832 V), PA5→PA3 measured 99.8 Hz (Vpp 2.833 V)**, means at mid-scale, 0 dseq gaps, produced = sent both runs, the DBG line healthy (DOR live, cursors walking, TIM7 counting, no underrun). The full chain — DAC register level → wire → ADC → DMA ring → UDP → parse → frequency/amplitude/shape — is PROVEN. **P1 firmware is CLOSED.** R248 phase 1 is in the repo: `EnfProtocol.cs` (the ENF v1.1 wire protocol as a C# twin of the Python mirror) + `EnfProtocolSelfTest.cs` (**19 golden checks**: CRC, the doc's byte-exact frames, the stream parser, dseq gaps, CTL/STATS/EOS chunks, the config-echo law incl. ck 0x6773, the volts rail law) — registered into BOTH the console suite and the app self-test.

| # | Action | Expected |
|---|--------|----------|
| 1 | `git pull` → open the solution in VS (or just a terminal in `OcsFFT_Solution`) → `tests\run-tests.bat` | the suite runs; the new section **"Transport/ENF protocol (R248)"** appears with 19 checks; final line `Passed: <previous+19>   Failed: 0` — reply with the count line |
| 2 | (optional, same code path) build the App → Tools → Run self-test… | `Failed: 0`, the ENF protocol section present in the log |
| 3 | (optional firmware formality, rides the same flash anytime) `bench --com COM5 --baud 1000000 --rate 200000` ×2 more on one boot, then `--rate 1000000` once | 12/12 ×2 at 200k (three total on one boot = the R245a formality) and 12/12 at 1 MHz (the acceptance run, ~22 Mbps payload) |

If every row matches, reply "card R248-1 OK" + the count line.

## Previous card — R247d/P1e (THE TONES AUTO-START) — CLOSED GREEN: 50.4 Hz / 99.8 Hz, Vpp 2.83 V, 0 gaps — the analog loopback proven, P1 firmware CLOSED

The `-p1d` round named the suspect in one run: `DBG dac: … NOT STARTED — ENF_DAC_TestTones() was never called` — the main.c line was missing (a floating pin reads room noise; that is why every run "measured" a different frequency). `-p1e` removes the dependency itself: **`ENF_STM32_Init()` starts the tones automatically** — no main.c line, nothing to forget. A refused start now reports its REASON in the diag line. After this card the firmware bring-up is DONE and the work moves to the C# scope (R248).

| # | Action | Expected |
|---|--------|----------|
| 1 | `git pull` → replace the WHOLE `firmware/enf/` folder (this round: `enf_stm32_port.c`, `enf_stm32_port.h`, `tools/mirrors/mirror_hw_proto.py`) → in main.c change ONLY the version string → `ENF_Init(&ENF_DeviceInstance, ENF_STM32_Port(), "enf-hw 0.1.0-p1e");` → build + flash | 0 errors; the ONLY main.c edit is the version string |
| 2 | Wire **PA4 → PA3** → `python tools\mirrors\mirror_hw_proto.py capture --com COM5 --baud 1000000 --rate 200000 --seconds 1` → paste the report | `fw: enf-hw 0.1.0-p1e`; a `device> DBG dac:` line with `CR=101b101b`, `DOR1/DOR2` nonzero; **freq ~50 Hz**, Vpp ~2.8 V, a clean SINE in the zoom |
| 3 | Move the wire: **PA5 → PA3** → capture again | **freq ~100 Hz**, same amplitude |
| 4 | (optional) finger on the PA3 wire → capture | the 50 Hz mains hum, big and noisy |

If row 2 still fails, the report itself now says which (reason codes: tables / DMA-owned / DAC-owned) — paste the `device>` line. Row 2 green = P1 firmware CLOSED → the C# scope wiring (R248) begins: the ENF stream into the app's oscilloscope window over Ethernet, the Python tool retired to regression duty.

## Previous card — R247c/P1d (THE RAIL TEST PASSED) — CLOSED in one run: the diag named it — NOT STARTED, the main.c line was missing; the fix is structural (auto-start, P1e)

The `-p1c` round verdict: **PA3 → GND reads 0.000 V (min −32768), PA3 → 3V3 reads 3.16–3.20 V (max +30719)** — the ADC chain is PROVEN on real silicon (your ~3.2 V reading is your rail; the tool assumes VREF 3.30). The DAC pins still read dead — and the round could not tell which of the three suspects: stale flash / missing `ENF_DAC_TestTones()` call / a register problem. `-p1d` makes the tool ask BY ITSELF: it PINGs first (the fw string prints in the report) and echoes the device's once-per-second `DBG dac:` lines. One run, all three answers.

| # | Action | Expected |
|---|--------|----------|
| 1 | `git pull` → replace the WHOLE `firmware/enf/` folder (this round: `enf_stm32_port.c`, `enf_stm32_port.h`, `tools/mirrors/mirror_hw_proto.py`) → in main.c change ONLY the version string → `ENF_Init(&ENF_DeviceInstance, ENF_STM32_Port(), "enf-hw 0.1.0-p1d");` → check the `ENF_DAC_TestTones();` line is still right after it → build + flash | 0 errors; the two USER CODE 2 lines exactly as in firmware/enf/README.md |
| 2 | Wire **PA4 → PA3** → `python tools\mirrors\mirror_hw_proto.py capture --com COM5 --baud 1000000 --rate 200000 --seconds 1` → paste the WHOLE report | `fw: enf-hw 0.1.0-p1d` (if it says anything else — that was the whole story). A `device> DBG dac:` line appears with `CR=101b101b`, `DOR1`/`DOR2` nonzero, `S2`/`S3` NOT 400/200. **freq ~50 Hz**, Vpp ~2.8 V, a clean sine in the zoom |
| 3 | Move the wire: **PA5 → PA3** → capture again | **freq ~100 Hz**, same amplitude — the pair distinguished by frequency |
| 4 | (optional) finger on the PA3 wire → capture | the 50 Hz mains hum, big and noisy |

Reading the report if row 2 is still dead (the report tells us which): `fw` not -p1d → stale flash (row 1 again); `DBG dac: … NOT STARTED` → the `ENF_DAC_TestTones();` line is missing from main.c; `DBG dac: REFUSED …` → copy the line here (a real ownership conflict); `CR/SR/DOR` wrong with `fw` right → copy the line here (the register attack, with exact numbers). No `device>` line at all → your printf goes somewhere other than UART1 TX — tell me where printf_redirect points.

## Previous card — R247b/P1c (THE FIRST BOARD ROUND READ BACK) — PARTIAL: the rail test (row 3) PASSED on hardware (GND 0.000 V / 3V3 3.16–3.20 V — the ADC chain proven), the DAC rows (4-5) still dead and the round carried no fw/DBG data (the tool never asked); diagnosis continues in R247c/P1c…P1d above

The `-p1b` board round verdict: **the engine is transport-perfect on real
silicon** (three captures: 199,926–199,971 S/s measured at 200 kS/s, dseq
gaps 0, dropped 0, produced = sent — three clean sessions on ONE boot =
the R245a proof on hardware), but every analog reading sat at a dead
~0.21 V **regardless of what was wired to PA3** (DAC1 / DAC2 / open —
means within 160 counts): the ADC never saw the DAC, because the DAC
tones never ran. Prime suspect (fixed in `-p1c`): the DAC conflict guards
read `DAC1->CR`/the stream CRs BEFORE their bus clocks were enabled — an
unclocked register read is undefined and can read as "owned", silently
refusing the start. This card settles it in ONE boot, no scope, no DMM.

| # | Action | Expected |
|---|--------|----------|
| 1 | `git pull` → replace the WHOLE `firmware/enf/` folder in the Cube project (this round: `enf_stm32_port.c`, `enf_stm32_port.h`, `tools/mirrors/mirror_hw_proto.py` changed) → in main.c change ONLY the version string → `ENF_Init(&ENF_DeviceInstance, ENF_STM32_Port(), "enf-hw 0.1.0-p1c");` → build | **0 errors, 0 new warnings** |
| 2 | Terminal OPEN (COM5) → reset the board → read the boot line `DBG dac: ...` → copy it here, THEN close the terminal | the line prints (if NOTHING prints, `ENF_DAC_TestTones();` is missing/wrong in main.c). Healthy = `CR=101b101b SR=00000000 DOR1=<nonzero, mid-scale-ish> DOR2=<nonzero> S2=<not 400> S3=<not 200> TIM7.CR1=00000001 TIM7.CNT=<changing>` — a `REFUSED` line is the smoking gun, copy it |
| 3 | **The RAIL TEST** (settles the ADC input chain alone): wire PA3 → a 3V3 pin → `capture --com COM5 --baud 1000000 --rate 200000` ; then PA3 → GND → capture again | 3V3: **volts ~3.30, counts max ≈ +32767** ; GND: **volts ~0.00, counts min ≈ −32768**. If instead it still reads ~0.2 V → the ADC is NOT seeing PA3: report the numbers (channel/pin/board issue — I switch pins) |
| 4 | Wire **PA4 → PA3** → capture | **freq ~50 Hz** (±1), volts ~0.24..3.06 (Vpp ~2.8 V), a clean SINE in the zoom plot |
| 5 | Move the wire: **PA5 → PA3** → capture | **freq ~100 Hz**, same amplitude — the pair distinguishable by frequency, the whole point |
| 6 | (optional, no hardware) finger ON the PA3 wire → capture | the 50 Hz mains hum, big and noisy — the first real-world signal |

Reading the `DBG dac:` line (row 2): `CR` both channels = TEN+TSEL(TIM7)+DMAEN+EN → `101b101b` ; `SR=0` (bits 13/29 would be a DMA underrun) ; `DOR1/DOR2` are the LIVE output registers (0 = dead, mid-scale-ish = the table is walking) ; `S2/S3` = the DMA table cursors, must have stepped off 400/200 ; `TIM7.CR1` bit0 = CEN. The capture tool now counts the WHOLE session (the -p1b head-loss bug is fixed): received == produced expected.

If every row matches, reply "card R247b/P1c OK"; otherwise the row number + what you saw (row 2's line verbatim is the most valuable single datum).

## Previous card — R247/P1b (THE ENGINE ON THE BOARD) — rows 1-6 not separately reported; rows 7-9 ran as captures: transport PERFECT (0 gaps ×3, produced=sent, ~200.0 kS/s) but no tone seen — the DAC never ran; diagnosis continues in R247b/P1c above

| # | Action | Expected |
|---|--------|----------|
| 1 | `git pull` in D:\Projech_OcsFFT\git3 → replace the WHOLE `firmware/enf/` folder in the Cube project (enf.h, enf_stm32_port.c, enf_stm32_port.h changed this round) | the folder replaces cleanly; no Cube file touched |
| 2 | `Core/Src/main.c`: version string → `ENF_Init(&ENF_DeviceInstance, ENF_STM32_Port(), "enf-hw 0.1.0-p1b");` and add ONE line right after it: `ENF_DAC_TestTones();` (the README's USER CODE 2 block shows the exact lines) | the block matches firmware/enf/README.md verbatim |
| 3 | Build | **0 errors** (the three `-p1a` errors are gone: no ADC_CLK_ENABLE, no 6CYCLES_5, calibration 3-arg). If the LINK reports `undefined reference to HAL_ADC_*`: tell me — it means adc.c is not in the project (unlikely: your hal_conf includes it) |
| 4 | Flash → CLOSE the serial terminal (the PermissionError(13) rule) → `python3 tools\mirrors\mirror_hw_proto.py bench --com COM5 --baud 1000000 --rate 200000` | **12/12**, `fw enf-hw 0.1.0-p1b`, `START … response in ~0.1 s`, both µs probes ≈1.00×, produced ≈ span×200k, serial plane clean |
| 5 | Run the SAME bench two more times on the SAME boot (no power-cycle, no re-flash) | **12/12 and 12/12 again** — the R245a proof (pack_pos is session-scoped now; session 2+ of a boot is as clean as session 1) |
| 6 | The acceptance run on the 100M link: `bench --com COM5 --baud 1000000 --rate 1000000` | **12/12** at 1 MS/s (~22 Mbps payload — the wire carries it; the engine is paced at exactly 1 MHz, 17 ADC cycles/sample = 567 ns < 1000 ns) |
| 7 | One jumper wire: **PA4 → PA3** (DAC1_OUT1, 50 Hz, into the ADC input). Then: `python3 tools\mirrors\mirror_hw_proto.py capture --com COM5 --baud 1000000 --rate 200000 --seconds 1` | the report prints: ~200k samples, dseq gaps 0, **freq ~50 Hz** (±1), volts ~0.24 .. ~3.06 (Vpp ~2.8 V), and the zoom plot shows a clean SINE shape |
| 8 | Move the wire: **PA5 → PA3** (DAC1_OUT2), re-run the same capture | **freq ~100 Hz**, same amplitude — the two tones are distinguishable by frequency, exactly the point of the pair |
| 9 | (no hardware change) capture again WITHOUT the wire (PA3 open) | noise/hum, no clean 50/100 Hz — proves rows 7-8 were really the DAC, not an artifact |
| 10 | (optional, the zero-hardware analog test) finger on PA3, capture | the 50 Hz mains hum appears (a big, noisy ~50 Hz) — the first "real world" signal |

If every row matches, reply "card R247/P1b OK"; otherwise the row number + what you saw.

## Previous card — R243 (THE P0 PROTOCOL ROUND — both planes on the REAL BOARD) — CLOSED (P0 closed 2026-09-30, 12/12 across boots)

The P0 deliverable is in the repo: the Python twin (`tools/mirrors/mirror_hw_proto.py`, selftest 101/101), the portable C library + STM32 adapter (`firmware/enf/`, host tests 81/81), and the four USER-CODE integration lines (`firmware/enf/README.md`). This card proves the protocols on ENF's own board — the last step before P1 (the ADC).

| # | Action | Expected |
|---|---|---|
| 1 | Copy the `firmware/enf/` folder next to `Core/` in the Cube project; in CubeMX uncheck LWIP's *Generate Call* for MX_LWIP_Init (Advanced Settings); add the USER-CODE lines exactly per `firmware/enf/README.md` — in USER CODE 2 (in this order): `ENF_STM32_PhyReset(); MX_LWIP_Init(); if (HAL_ETH_Start_IT(&heth) != HAL_OK) { Error_Handler(); } ENF_STM32_Init(); ENF_Init(&ENF_DeviceInstance, ENF_STM32_Port(), "enf-hw 0.1.0-p0");` — plus the include and `ENF_Poll(&ENF_DeviceInstance);` in USER CODE WHILE — HAL/Cube files untouched | the project builds clean; no Cube file changed |
| 1a | **The MPU law (R243g):** CubeMX → CORTEX_M7 → the D2 region (0x30000000): Type Ext Field = **Level 1**, Is Shareable = **Yes** (a TEX-0 region = Strongly-Ordered → the first lwIP frame raises a silent UNALIGNED HardFault) | regenerate + flash → NO `!!! FAULT !!!` print, `alive` every second |
| 1b | **The PHY bring-up (R243b):** flash, plug the cable, watch the board's RJ45 LEDs (the template alone never released the PHY from reset) | the **LINK LED is ON** within a few seconds of boot (the 2 s PHY boot runs in USER CODE 2); traffic blinks the activity LED after the bench starts |
| 1c | `ping 192.168.137.2` with the PC at static 192.168.137.1/24 | 4 replies — lwIP answers ICMP |
| 2 | Flash, connect the CP2104 USB (PC-TX → PA10, GND), set the PC NIC to 192.168.137.1; on the PC run `python3 tools/mirrors/mirror_hw_proto.py bench --com COMx --baud 1000000` | the bench opens COMx at 1 Mbaud, binds UDP 50000, prints the device IP wait |
| 3 | Let the bench run its automatic sequence (PING → GET_INFO → SET_ACQ_CONFIG → START → receive → STOP) | **IDN round-trip**: `fw_id = enf-hw 0.1.0-p0`; the config echo prints `cfg_checksum = 0x6773` (the parity law, byte-equal to the twin); **PASS: N datagrams, 0 gaps, 0 CRC errors** — the loss contract holds |
| 4 | The bench's induced-loss check (it drops every 3rd datagram on purpose) | gap counter reports EXACTLY the induced gaps; DSEQ continuity verified; the twin reorders nothing |
| 5 | Unplug/replug the USB mid-run (row only if the bench is still running) | the bench reports the serial timeout honestly (retry 100 ms × 3) and exits with a clear message — no hang |
| 6 | (opt-in) `bench ... --monitor` | the Protocol Monitor view shows the raw frames — the concealment law's ONLY window |

If every row matches, reply "card R243 OK"; otherwise the row number + what you saw.

## Previous card — R241 (THE FULL-PARITY CLOSING ROUND — the whole FFTA library audited, function by function; rows 171-187 still owed) — the OVERALL-TEST style

Per the standing directive: the master self-test + one overall pass. ENF's challenge: «یک بار دیگه کامل بررسی کن ببین واقعا واقعا آیا معادله‌ش رو درست کردی؟ با حداکثر پرفورمنس و حداکثر توانایی‌هاش؟ کامل کتابخانه سخت‌افزاری رو کش دادی به نرم‌افزار؟ با قابلیت‌های FFT، IFFT، SFFT، همه پارامترها با توانایی‌هاش» — the claim "complete" is proven by a FULL AUDIT of every public function in our own FFTA library (libs/FFT_lib, 28 headers/sources read this round), not by one more feature. Verdict: the masks/editors/IFFT/windows/averager/preprocess were already complete from the earlier parity rounds; **9 REAL gaps found and ALL closed in Core** (UI untouched — the surfacing of the new knobs is a NEXT round if ENF wants it): **(1) PHASE** — the spectrum's atan2 row, FFTA's exact semantics; **(2) AMPLITUDE UNITS** — RAW / PEAK / RMS one-sided normalization (1/N/CG vs 2/N/CG, the √2 RMS law); **(3) THE FULL FFTA PEAK DETECTOR** — all four methods (Threshold/Relative/Adaptive/Max) with the honest local-max rule, min-distance and capacity 32; **(4) HARMONIC EXTRACTION** — the search width, per-harmonic phase, and the **aliasing law** (f mod fs, the negative wrap, the fs/2 mirror — h30 of a 600 Hz fundamental lands at 18 kHz, honestly); **(5) THE METRICS SET** — THD/SNR/SINAD/SNDR/ENOB/SFDR/Crest-factor in one Compute, with the FFTA exception mask (DC±1 + every found harmonic's bins stay OUT of the noise power); **(6) THE MEAN NOISE FLOOR** (the exclude-mask average; the median stays as our robust EXTRA); **(7) THE NOTCHES** — the Gaussian notch (1−depth·exp(−½((f−c)/σ)²)) and the multi-notch (the product of shaped curves); **(8) THE PACKED REAL FFT** — maximum performance: one N/2 complex FFT + the exact twiddle fixup = **half the butterflies** of every real-signal transform, bit-equal to the full complex path to 1e-9, WITH its inverse (the Hermitian mirror + RealInverse); **(9) THE STFT REMAINDER** — per-frame phase, the custom window (the CG is a numerical mean, never a table guess), and MagToDb (the ref + floorDb law). The fixed-point (Q15/Q31), CMSIS-accelerator and UDP/UART-transport paths stay DEVICE-SIDE by ENF's own architecture law — the hardware supplies samples, the C# double engine computes.

| # | Action | Expected |
|---|--------|----------|
| 185 | Close the exe → Rebuild (clean bin/obj) → Tools → Run self-test… (All sections) | `Failed: 0` → reply "green 2590/0" (2573 + **17** R241 goldens: the phase row · RAW/PEAK/RMS units · the peak detector's four methods · the harmonic extraction with the alias law · the metrics set with the 487-bin noise floor · the Gaussian/multi-notch · RealForward == Forward to 1e-9 · the real round-trip · MagToDb) — rows 178-184 (R240) are still unrun, so this number carries BOTH rounds' goldens |
| 186 | Open `docs/FFTA_PARITY.md` in the repo and read the table | the direct answer to the challenge: EVERY public FFTA function mapped to its C# twin — EQUIVALENT / EXTRA / DEVICE-ONLY, module by module (windows, analyzer, spectrum, peak, interpolation, harmonics, metrics, noise, averager, masks, editor, STFT, filter, export, math, config; the device-side paths listed with the reason they stay there) |
| 187 | Instruments → **FFT Analyzer** (just open it) — the R241c crash row | the window opens with **NO error dialog** ("Index was outside the bounds of the array" is GONE): the window-chip row shows **8 chips** — Rect, Hann, Hamming, B-H, FlatTop, **Blackman, Kaiser, Gaussian** (hover: each chip carries its own tooltip; the Kaiser β / Gaussian σ boxes sit above the chips); click a few chips — the highlight moves, no crash |

If every row matches, reply "card R241 OK"; otherwise the row number + what you saw.

## Previous card — R240 (THE FFT/SFFT SOFTWARE-PARITY ROUND — the complete window family + the interpolators + the averager + the preprocess) — the OVERALL-TEST style

Per the standing directive: the master self-test + one overall pass. ENF's architectural verdict: «من قبلاً نظرم این بود که محاسبه FFT رو روی سخت‌افزار انجام بدیم، ولی می‌بینم چه کاریه — تو همین نرم‌افزار FFT رو سریع‌تر می‌تونیم حسابش کنیم و با دقت بالاتری هم می‌تونیم حسابش کنیم» — **the hardware supplies SAMPLES from now on; every spectral computation happens in the C# double engine.** This round completes the Optional set against our own FFTA library (libs/FFT_lib): **(1) THE COMPLETE WINDOW FAMILY** — the 3-term Blackman, the parametric **Kaiser (β)** and **Gaussian (σ)** join Rect/Hann/Hamming/Blackman-Harris/Flat-Top (8 windows), and every window now carries its **ENBW** (equivalent noise bandwidth, FFTA's exact N·Σw²/Σw²); **(2) SUB-BIN INTERPOLATION** — FFTA's four estimators (None / Parabolic with the amplitude correction / Jacobsen / Quinn-2 with the tau constants) refine the fundamental below the bin width; **(3) THE AVERAGER** — FFTA's five modes reach the UI as hold traces (**RMS power hold** — the noise floor converges while tones stay — and **Exponential hold α**); **(4) THE PREPROCESS PAIR** — **Remove DC** and **Detrend linear** as explicit, default-OFF options (the R95 law kept: the offset is always reported, removal is the user's call); **(5) THE STFT/SFFT PARITY** — the full window family with β/σ, the per-frame **Remove DC**, and the **N/8** hop (87.5% overlap); **(6) THE SOFTWARE-ONLY LAW** — the float32 native-DLL detour is GONE from the analyzer's UI (it was slower AND less precise, and the DLL never existed on the machine); the Core verification harness stays (self-test SKIPPED, never faked).

| # | Action | Expected |
|---|--------|----------|
| 178 | Close the exe → Rebuild (clean bin/obj) → Tools → Run self-test… (All sections) | `Failed: 0` → reply "green 2573/0" (2559 + **14** R240 goldens: the ENBW table, the Kaiser/Gaussian laws, the sub-bin estimators, the averager recurrences, the preprocess pair, the STFT DC law) |
| 179 | FFT Analyzer → Demo signal → Analyze → look at the WINDOW chips | **8 chips** now: the three new ones are Blackman, Kaiser, Gaussian; the Kaiser β / Gaussian σ boxes sit under the chips (8.6 / 0.5 defaults) |
| 180 | Select **Kaiser** → Analyze → read the status line | f0 gains the sub-bin suffix **"(Jacobsen +0.xxx bins)"** and the line ends with **"ENBW 1.728 bins"** (Kaiser β=8.6); switch the interpolation to **None** → f0 snaps back to the raw bin centre |
| 181 | A capture with a DC offset (or add one in the editor): check **Remove DC before analysis** → Analyze | the 0 Hz bin drops to the floor while the DC offset READING stays (removal from the spectrum, never from the reading — the honest-metrology law); **Detrend linear** removes ramps the same honest way |
| 182 | Hold combo: **RMS power hold (FFTA)** → run a mask campaign (or re-analyze repeatedly) | the hold trace's noise floor CONVERGES downward while the tone stays at full height (the power average); **Exponential hold α** with α=0.25 tracks faster than α=0.05 — the eternal average with a tunable memory |
| 183 | Look for the old "Native FFTA engine" checkbox | GONE — the C# double engine is THE engine (ENF's verdict; the float32 DLL detour is dead) |
| 184 | Spectrogram window: Window combo | the same **8-window family** (β/σ boxes + **Remove DC per frame** + the new **N/8** hop = 87.5% overlap, denser waterfall rows); the live demo stream honours them too |

If every row matches, reply "card R240 OK"; otherwise the row number + what you saw.

## Previous card — R239 (THE DISPLAY-READS ROUND — the follow, the ladder, the real scroll, the align) — the OVERALL-TEST style

Per the standing directive: the master self-test + one overall pass. The machine's verdict on R238: «نوار بهتر شد ولی سیگنال‌ها توی چارت افتضاح و درست نمایش داده نمی‌شن و اسکرولی هم در کار نیست» — FOUR real bugs found and fixed (mirror_r239 9/9), and this card SUPERSEDES the display/scroll expectations of the R238 card (rows 166-169): **(1) THE FOLLOW KILLED ITSELF** — the follow's own first window push announced itself as a user view change, so the release logic switched the follow OFF (with the lying "View released" hint) and the view snapped back to the whole-capture auto-range — a WALL of edges. The programmatic push is silent now. **(2) THE LADDER WAS SCALED FOR THE WRONG INSTRUMENT** — the rungs were 100 ms..10 s while the generator runs kHz-scale PWM at MS/s rates; even the smallest rung packed the 10 kHz lane a thousand periods into the view. The rungs run **100 µs..1 s** now and the DEFAULT is **1 ms** (every default lane, 5 Hz..100 kHz, finds a rung showing 5..50 periods). **(3) THE SCROLL WAS NEVER WIRED** — the toolbar's ▲▼ arrows were HIDDEN (the chart never implemented the vertical-pan interface, so my VerticalPanEnabled was cosmetic), the stock pan modifier clamped against the DATA extents while the R238 window maxed at 128 (a dead pan), and its X panning fought the auto-range. The modifier is GONE: right-drag is OUR pan (content follows the mouse, clamped to the geometric rail 0..128), the Y axis carries a VisibleRangeLimit, and the arrows are real. **(4) THE ALIGN NEVER CENTRED ANYTHING** — the match centres its window now.

| # | Action | Expected |
|---|--------|----------|
| 171 | Close the exe → Rebuild (clean bin/obj) → Tools → Run self-test… (All sections) | `Failed: 0` → reply "green 2559/0" (unchanged — this round touched no golden's law) |
| 172 | Open Digital Output → Run (Per-line PWM, default rates) | READABLE square waves at once: the view rides the newest sample at **1 ms** (the 10 kHz lane draws ~10 fat periods across the window); the status shows `view 1 ms`; NO wall of vertical lines, and the hint does NOT say "View released" |
| 173 | The Window ladder (now 100 µs..1 s): pick **100 µs**, then **1 s** | at 100 µs the 50/100 kHz lanes become fat clean waves; at 1 s the 5 Hz lane's periods are visible; Follow live stays checked through all of it |
| 174 | Right-drag the chart up, then down | the lanes SCROLL (the content follows the mouse): D4..D15 slide in, and the pan STOPS at D0's slot top and D15's slot bottom (the geometric rail); the toolbar now shows **▲▼** arrows — each click scrolls a quarter window; the wheel still zooms |
| 175 | Left-drag a rubber-band zoom (a manual view) → then re-check Follow live | the zoom sticks with the "View released" hint; re-checking resumes the live window at the ladder span |
| 176 | Align view = Bus pattern, value 0x0004, mask 0xFFFF → Run | the view CENTRES a 1 ms window on each match (`VIEW ALIGNED at word …`) — you actually SEE the match framed; with a value that never matches, the honest tail rides the live edge; the follow stays on |
| 177 | Open the Logic Analyzer (a decoder running) → right-drag its chart | the same lane scroll works there (the control is shared) and the decoder bands stay in their own lanes' slots while you scroll |

If every row matches, reply "card R239 OK"; otherwise the row number + what you saw.

## Previous card — R238 (THE GUARD-CATCH ROUND — the count-pass fix + the 4x scrollable lanes) — the OVERALL-TEST style

Per the standing directive: the master self-test + one overall pass. ENF's order: «فضای چارت برای ۱۶ خط جالب نیست — چهار تا از لحاظ ارتفاع بزرگترش کن و اسکرول بخوره، عیبی نداره. این ارور رو هم برطرف کن» — all delivered (mirror_r238 9/9): **(1) THE GUARD'S CATCH** — the machine's run of R237 tripped the two-pass runtime guard (2001 vs 2003): the COUNT pass counted the leading vertical but did NOT adopt the first sample's level, so the rest of the chunk was compared against the STALE carried level and the first-sample transition was counted twice (+2). The Python twin was right, the C# had deviated, the guard caught it — the fix is one line in the count pass (`previous = firstLevel`), and the twin reproduces the exact bug (buggy 7 / fixed 5 / emit 5) plus a 2000-trial parity campaign. **(2) THE 4x GEOMETRY** — every lane's waveform is now 4 units tall on an 8-unit pitch (was 1 on 2): a real square wave, not a hairline. The full scrollable span is **0..128 — sixteen COMPLETE 8-unit slots** (each lane's waveform plus its decoder-band home); the view OPENS on the top four lanes' complete slots (**D0..D3, y 96..128**) — a 4-lane window gives every lane 4× the pixels it had (25% of the view, was 6.25%). **(3) THE SCROLL** — right-drag pans the lanes (the classic SciChart pairing: left-drag zooms a band, right-drag pans), the wheel zooms Y too, and the toolbar's pan arrows go vertical. **(4) THE DECODER BANDS** ride the same geometry (the late catch: the bands' own `*2` pitch escaped the 4x change and would have drawn lane 0's band on lane ~11's slot — now every band sits in its OWN lane's slot, above the high level, so even D0's band is on screen at the top).

| # | Action | Expected |
|---|--------|----------|
| 165 | Close the exe → Rebuild (clean bin/obj) → Tools → Run self-test… (All sections) | `Failed: 0` → reply "green 2559/0" (unchanged — this round touched no golden's law) |
| 166 | Open Digital Output → Run (Per-line PWM) | every lane is a tall, readable square wave (4× the height); the view opens on **D0..D3's four complete slots** — twelve more lanes are one scroll away; the rail still names all 16 |
| 167 | Right-drag the chart up/down | the lanes SCROLL — D4..D15 slide in; at the bottom of the span D15 rides the floor (16 complete slots, 0..128); at the top D0's slot is whole |
| 168 | The wheel + the toolbar's ▲/▼ pan arrows | the wheel zooms the lane window in/out (Y now zooms too — zoom out to see many lanes at once); the toolbar's pan arrows scroll vertically |
| 169 | Let any pattern run a few minutes (Per-line PWM + Counter + Bus align) | NO guard exception (the 2001-vs-2003 crash is dead), no stutter, memory flat in Task Manager — the steady state still allocates nothing |
| 170 | Logic Analyzer with a decoder (e.g. CAN on a lane): scroll to that lane | the decoder band sits in ITS OWN lane's slot — just above the trace's high level, never on a neighbour; D0's band is fully on screen at the top of the span |

If every row matches, reply "card R238 OK"; otherwise the row number + what you saw.

## Previous card — R237 (THE DIGITAL OUTPUT ROUND — the conceptual fix + the debug + the display law) — the OVERALL-TEST style

Per the standing directive: the master self-test + one overall pass. ENF's order: «اسمش کاملاً بر عکسه و باید Digital Output باشه... این نواقص مفهومی رو برطرف کن... کاملاً ارزیابی Debug کن... از لحاظ UI بخش Chartش رو تکمیل کن... سیگنال‌ها واضح و شفاف باشن هر سیگنالی» — all delivered (mirror_r237 12/12): **(1) THE CONCEPTUAL FIX:** the instrument GENERATES the D0..D15 bus — it is the **Digital Output** everywhere it is named (workbench rail, View menu, window title; the stale "D0..D9" label corrected to the sixteen-line standard), and the window's "trigger" is honestly reframed as **Align view** — it only aligns THIS view's window onto the generated stream, while the input-side trigger stays where it belongs, in the Logic Analyzer; **(2) THE DEBUG:** the align loop rebuilt all 16 series on every fire (~400 fresh XyDataSeries per second — now ONE arm before the loop) · the time axis carried no units in this window (now Time (s) + SI ticks) · the per-lane per-tick array pairs are gone (the TWO-PASS law: count first, emit into exact-size reused buffers — the periodic patterns allocate NOTHING in steady state, and a runtime guard throws if the passes ever disagree); **(3) THE DISPLAY LAW:** the **LANE RAIL** on the chart itself — per lane a colour chip, the name D0..D15 and the LIVE level badge (0/1) — it survives the lane panel being docked away or collapsed, dims with a hidden lane, and never eats a zoom · **Follow live** + the window ladder (Full/100 ms..10 s; a manual zoom releases the view) · the view-span readout in SI units in the status line · the per-lane **Inv** (an output instrument flips the polarity it drives: duty → 1 − duty).

| # | Action | Expected |
|---|--------|----------|
| 157 | Close the exe → Rebuild (clean bin/obj) → Tools → Run self-test… (All sections) | `Failed: 0` → reply "green 2559/0" (unchanged — this round touched no golden's law) |
| 158 | The View menu + the workbench rail + the window title | everywhere it says **Digital Output — pattern generator D0..D15** (no more "Digital inputs", no more D0..D9) |
| 159 | Open Digital Output → the chart's left edge | the LANE RAIL: 16 rows top-to-bottom D0..D15, each with a colour chip matching its trace, the name, and a live 0/1 badge that follows the stream |
| 160 | Run (Per-line PWM) → dock the Lanes panel away or collapse it | the traces stay fully identified (names + colours + levels live on the chart rail) — the rail dims only with a DISABLED lane |
| 161 | The time axis + the status line | the axis is titled **Time (s)** with SI ticks; the status shows `view 200 ms`-style span readouts |
| 162 | Follow live + Window = 500 ms → Run | the newest sample rides the window's right edge at a 500 ms span; now zoom/pan with the mouse → the view stays where you put it (follow released, hint says so); re-check Follow live → it resumes |
| 163 | Lane editor: set D3 duty 0.25, run, then check D3's **Inv** and press Run again | D3's pattern is exactly mirrored (the 25%-high pulses become 75%-high) — the output's polarity control |
| 164 | Align view = Bus pattern, value 0x0004, mask 0xFFFF → Run | the view centres a window on each match (`VIEW ALIGNED at word …`), and the stream does NOT stutter (the 16-series-per-fire churn is dead) |

If every row matches, reply "card R237 OK"; otherwise the row number + what you saw.

## Previous card — R236 (THE COMPLETION ROUND — everything that remained, in one round) — the OVERALL-TEST style

Per the standing directive: the master self-test + one overall pass. ENF: «باقی‌مانده‌ها رو کامل تکمیل کن، تو همین یه پیام همه‌اش» — the last two researched canon items AND the audited canon-gap list AND the compact deck, all delivered (mirror_r236 13/13): **(1) Sinc ×2/×4/×8** — sin(x)/x display reconstruction between the sample points (Blackman-windowed, 12 taps), DISPLAY-ONLY by law: the chart's time span is unchanged (the rate scales by the same factor) and the measurements/cursors/recorder stay on the RAW samples; **(2) the always-on stats strip** — per channel Vpp over acquisitions: mean ± sigma [min..max] n=… (Welford) + the Vpp histogram (Unicode bars), riding the 66 ms throttle; **(3) Trend Vpp** — the last 512 acquisitions' Vpp drawn on line 6; **(4) Ref A** — store the frozen window → show it → live-minus-reference (the sample-aligned drift); **(5) Triggered (auto)** — trigger priority with the classic free-run fallback: no edge for the whole budget (max(150 ms, 4 windows)) → one AUTO sweep through the SAME honest pipeline → re-arm; **(6) Skew ns** — the per-channel deskew riding its own time grid; **(7) Memory** — 100 k / 1 M / 5 M deep-buffer depth (the tail carries across); **(8) Zoom A–B** — the magnified cursor span at FULL sample rate from the deep buffer; **(9) THE COMPACT DECK** — two tight rows + a collapsed "Files & info" expander + the stats strip at the bottom edge: half the height, no ragged empty space.

| # | Action | Expected |
|---|--------|----------|
| 147 | Close the exe → Rebuild (clean bin/obj) → Tools → Run self-test… (All sections) | `Failed: 0` → reply "green 2559/0" (2556 + 3 R236 goldens) |
| 148 | The deck itself: open the scope | a compact two-row deck — Run/Single/Clear/Auto-set + Mode/Detect/Sinc/Rate on row 1, the channel front-end + Memory/Display/Trend/RefA/Zoom/Rec on row 2; the file buttons hidden behind "Files & info ▾"; the stats strip lives at the deck's bottom edge |
| 149 | A 1 kHz sine at 2.5 MS/s (2.5 samples/period — spiky) → Sinc = ×4 | the trace becomes a smooth continuous sine between the sample points; the time span and the cursor readings do NOT change (display-only); Off returns the spikes |
| 150 | Any running signal — watch the stats strip at the deck's bottom | per channel: `CH1 Vpp 2.000±0.003 [1.99..2.01] n=…` growing + the `hist ▁▂▄█▆▂▁` bars (real counts over the last 512 acquisitions) |
| 151 | Trend Vpp with a slowly drifting amplitude | line 6 shows the Vpp trend over the last 512 acquisitions — the drift becomes a visible curve |
| 152 | Ref A on a stable sine: click once (store+show), twice (live−ref), three times (off) | the frozen window overlays; then the difference trace (near-zero noise for a stable signal — the DUT's drift against its own past); then clean |
| 153 | Mode = **Triggered (auto)**, trigger level set where the signal never crosses | after ~4 window-times the scope shows a free-run window anyway (status "AUTO (free-run)") and keeps doing so; the moment the signal crosses, real triggering resumes |
| 154 | Skew ns = 1000 on CH2 (two identical channels) | CH2's trace shifts 1 µs against CH1 — its own time grid moved, the others untouched |
| 155 | Memory = 100 k after a long run → Measure → Deep measure | the deep measurement covers the last 100 k samples (the ring's newest tail carried across the change); 5 M gives the long view |
| 156 | Cursors A/B on a sparse region → Zoom A–B | the floating ZOOM panel shows the A–B span at FULL sample rate — sub-interval detail the main view's decimation hides; ✕ closes it |

If every row matches, reply "card R236 OK"; otherwise the row number + what you saw.

## Previous card — R235 (THE RESEARCHED GAP LIST, PART 1 — the vertical channel + the envelope acquisition) — the OVERALL-TEST style

Per the standing directive: the master self-test + one overall pass. The researched canon delivered — the per-channel front end every real scope carries and we lacked, plus the fifth acquisition mode (mirror_r235 13/13, every number COMPUTED first): **the CHANNEL row** (pick CH1..CH4, then its front end): **Coupling DC/AC/GND** (AC = the input capacitor — the classic 10 Hz corner: the DC component drains away; GND = the front end is grounded, the trace is exactly 0 V) · **BW 20M** (the classic one-pole 20 MHz limiter: DC passes exactly, −3 dB at the corner, HF noise dies) · **Invert** (negates the displayed volts — the LAST stage) · **Probe 1X/10X/100X/1000X** (the readout carries the TIP voltage: 1 V at the BNC on 10X reads 10 V). Everything downstream — the acquisition modes, chart, cursors, DMM, measurements, recorder, deep buffer, X-Y, persistence, math — sees the CONDITIONED volts, exactly like a real scope. **Detect: Envelope** — the min/max of each sample pair across the last N acquisitions (a glitch that appears ONCE stays on screen for the whole cycle; the fresh cycle drops it; the interval rate halves honestly). The changes apply LIVE.

| # | Action | Expected |
|---|--------|----------|
| 139 | Close the exe → Rebuild (clean bin/obj) → Tools → Run self-test… (All sections) | `Failed: 0` → reply "green 2556/0" (2551 + 5 R235 goldens) |
| 140 | Channel row: CH1 + Coupling = **AC**, source = sine 1 kHz + DC offset 2 V → Run | the trace rides at 0 V (the offset drains away within a second — the input capacitor's law); switching back to DC brings the +2 V offset |
| 141 | Coupling = **GND** (any signal) | the trace is a flat EXACT 0 V line; back to DC the signal returns instantly |
| 142 | Source = sine 30 MHz at 100 MS/s: toggle **BW 20M** on/off | with BW off the sine is full height; with BW on it drops to ~64% (the one-pole at 30 MHz) and any HF noise visibly quiets — a 10 MHz sine stays ~98% (the passband is honest) |
| 143 | Toggle **Invert** on a sine | the trace mirrors around 0 — and the cursors/DMM read the negated volts (the measurements follow the front end) |
| 144 | Probe = **10X** on a 1 V sine | the trace grows ×10 and the cursors/DMM read ~10 V — the TIP voltage; 100X/1000X scale accordingly |
| 145 | Detect = **Envelope**, N = 4: a sine with a rare narrow glitch (or just noise spikes) → Run | the trace shows the fattened min/max band; a spike that appears in ONE acquisition stays painted for the whole 4-acquisition cycle, then the fresh cycle drops it |
| 146 | Coupling = AC with a very slow square (≤2 Hz) | the classic AC-coupling SAG: the flat tops droop toward 0 (the 10 Hz corner at work) — the honest analog behavior, not a bug |

If every row matches, reply "card R235 OK"; otherwise the row number + what you saw.

## Previous card — R234 (THE INDUSTRIAL PERFORMANCE LAW, WAVE 2 — the X-Y and persistence hot paths) — the OVERALL-TEST style

Per the standing directive: the master self-test + one overall pass. The audited candidates of R233's list, MEASURED before touching anything — three real findings, all fixed (mirror_r234 12/12): **(1) X-Y MODE** evicted its window from the FRONT of a List every tick (RemoveRange — the same disease R232 killed in the deep buffer: at a 100k window and 250 ticks/s, ~0.4 GB/s of pure memmove for the channel pair) AND materialized the full window into two fresh LOH arrays every tick, AND built a brand-new XyDataSeries every tick — together ~**1.2 GB/s** of copying + LOH churn at the typical point; now the carries are rings (O(1)), the frame is built DIRECTLY from the rings (`XyFrame.BuildFromRing` — zero window materialization, exactly Build's equal, pinned by golden), and ONE series per line is reused: **~20 MB/s, ~60× less, ZERO LOH allocation**; **(2) PERSISTENCE** allocated a fresh window array per channel per completed window and shifted its carry — now a true queue (`CopyHead` + `RemoveHead`, O(1)) with ONE reused scratch; **(3) THE CHART** drew the overview rect TWICE per pushed range (every rolling tick) — now exactly once (the serial guard).

| # | Action | Expected |
|---|--------|----------|
| 134 | Close the exe → Rebuild (clean bin/obj) → Tools → Run self-test… (All sections) | `Failed: 0` → reply "green 2551/0" (2549 + 2 R234 goldens) |
| 135 | X-Y mode: two channels (e.g. Ch1 sine 1 kHz + Ch2 sine 1 kHz phase 90°) → Run (Rolling) — let it run minutes; change s/div mid-run | the Lissajous figure (a circle for the 90° pair) draws live and stays crisp; no stutter, no memory creep in Task Manager (the GC pressure of the old per-tick LOH arrays is gone); s/div changes resize the window instantly |
| 136 | X-Y with different s/div windows on X vs Y history (switch channels mid-run) | the figure stays correct — the frame is tail-aligned on the two rings' common window |
| 137 | Persistence mode: a slow sine + decay sweep → Run minutes | the phosphor map still decays and paints exactly as before (the drain is a queue now — same order, same windows, zero per-window allocation) |
| 138 | Rolling Y-T mode: watch the minimap's viewport rect during a long run | the rect tracks the live window exactly as before — it is now drawn once per tick instead of twice (invisible change, half the work) |

If every row match, reply "card R234 OK"; otherwise the row number + what you saw.

## Previous card — R233 (THE RUN'S VERDICT CLOSED + the industrial performance law) — the OVERALL-TEST style

Per the standing directive: the master self-test + one overall pass. The FIRST REAL RUN of the R232/R231 work came back **2545/4** — and every failure is now understood, fixed, and pinned (mirror_r233 10/10): **(1) the R231 closed-table golden asserted the wrong pair** — 287 is the cut's last sample (−130.5 mV); the duplicate is [288] == the start == 0 V, played AGAIN at the wrap (the fold numbers 289 / 996.54 Hz / −3,460 ppm stand); **(2+3) THE PAIR LAW — the C# had `(len−1)/2` while the law is COMPLETE PAIRS (`len/2`: 400 in = 200 pairs = 400 out)** — the mirror was right, the C# deviated, the golden caught it: the system worked exactly as designed; **(4) the average golden ASSUMED its noise sigma instead of measuring it** — the engine was exactly right (0.0310 ≈ 0.1155/4 = the uniform generator's true σ/√16); a golden now measures its own input. **THE INDUSTRIAL PERFORMANCE LAW (ENF: «حداکثر دقت، حداکثر سرعت و پرفورمنس و گراف — هیچی صورت‌گیره و واقعی باشه؛ این یه محصول صنعتیه»)** — the first law delivered: the chart's AppendStream refreshed the nav region on EVERY append (up to 1,500 region walks/s) while the 250 ms overview timer already owns the region and its repaint cadence — the per-append walk is gone (4/s, **375× less**), the minimap keeps exactly the update rhythm it always had.

| # | Action | Expected |
|---|--------|----------|
| 131 | Close the exe → Rebuild (clean bin/obj) → Tools → Run self-test… (All sections) | `Failed: 0` → reply "green 2549/0" (2545 + the 4 closed) |
| 132 | A long Rolling run (4 channels, 100 MS/s, several minutes) — watch the minimap/overview strip and drag the window | the overview strip still tracks the stream at its ~250 ms rhythm (visually unchanged — that cadence is its design); the main trace, the cursors and the UI stay smooth |
| 133 | Peak detect on a noisy square (row 126's setup) — the pair-law fix changes nothing visible | the trace still "fattens" to the pair extremes; a glitch anywhere — including the LAST pair of a chunk — is shown |

If every row match, reply "card R233 OK"; otherwise the row number + what you saw.

## Previous card — R232 (THE SCOPE ROUND — the researched acquisition modes + the hot-path audit) — the OVERALL-TEST style

Per the standing directive: the master self-test + one overall pass. R232 opens the MAIN section (ENF: «بریم سراغ بخش اصلی کارمون، اسیلوسکوپ... ابتدا یک تحقیق جامع... چه اپشنی بدرد بخور هست و ما نداریمش و بذارش توی کار... یک دیباگ اساسی از همه ابعاد... حداکثر پرفورمنس»). **THE RESEARCH (Tek's TDS/MDO acquisition primer, Keysight's guide, Hantek DSO2000):** every real scope carries four acquisition modes — we had ONE (Sample). **NOW DELIVERED:** the ACQUISITION panel's "Detect" row: **Sample** (one point per interval) · **Peak detect** (the highest and lowest of each consecutive pair — a glitch narrower than the interval can never hide again; the interval rate halves, reported honestly in the time axis) · **Hi-Res** (the pairwise average — more vertical resolution, less bandwidth) · **Average N** (the running mean over N = 2..512 windows — the repetitive signal reinforces, uncorrelated noise cancels; sigma falls exactly 1/√N). **THE PERFORMANCE AUDIT (four real findings, all fixed and pinned in mirror_r232 14/14):** (1) the 1M-point deep buffer shifted up to **8 MB per tick** once full (List.RemoveRange — GB/s of pure copying at 250 ticks/s) → **DeepRing** (O(1), never moves more than the chunk — ~200× less copying at the typical tick); (2) the transform allocated a fresh array per channel per tick → reused scratch; (3) the math channel built a Dictionary + strings per tick → one prebuilt; (4) the cursor readout + stats/DMM panels churned WPF text at up to 250 Hz → a 66 ms throttle on the live path only (cursor drags stay immediate).

| # | Action | Expected |
|---|--------|----------|
| 124 | Close the exe → Rebuild (clean bin/obj) → Tools → Run self-test… (All sections) | `Failed: 0` → reply "green 2549/0" (the run's truth — see the R233 card: the first real run found 4 failures, all closed) |
| 125 | Oscilloscope → HORIZONTAL/ACQUISITION: see the new "Detect" row | "Detect:" combo (Sample / Peak detect / Hi-Res / Average) + the N box (16); the tooltip tells each mode's law |
| 126 | Ch1: square 1 MHz, Noise 0.05 → Run (Rolling) → switch Detect to **Peak detect** | the trace visibly "fattens" to the pair extremes — every noise spike between the grid points is now SHOWN (Sample mode hides sub-interval glitches); the DisplayHint explains the halved interval rate |
| 127 | Same signal, Noise 0.2 → Detect = **Hi-Res** | the trace visibly quiets (the pairwise average halves the noise, gains bits — the boxcar roll-off is the honest price) |
| 128 | Same signal, Noise 0.2 → Detect = **Average**, N = 64 | over ~a second the noise collapses (√64 = 8× quieter) while the periodic waveform itself stays — the repetitive signal reinforces, the uncorrelated noise cancels |
| 129 | Run 30 s with 2-4 channels at 100 MS/s → Measure tab → Deep measure | still correct after millions of samples — the ring kept the LAST 1,000,000 per channel (the old List spent its time memmoving) |
| 130 | During a long 4-channel run: drag the time cursors, resize the window, watch the status line | the UI stays responsive; the cursor readout tracks at ~15 Hz (visually live), cursor DRAGS are immediate; the tick-ms EMA in the status stays low — no GC storms |

If every row matches, reply "card R232 OK"; otherwise the row number + what you saw.

## Previous card — R231 (POINT ON POINT — the wrap is drawn; the end-step truth is told) — the OVERALL-TEST style

Per the standing directive: the master self-test + one overall pass. R231 answers ENF's angry question: «چرا وقتی دکمه snap رو میزنم نقطه با نقطه برابر نیست؟ از 256 تا 1024×16 دستو باز گذاشتم بازم نمی‌تونی نقطه پایان رو با نقطه شروع هماهنگ کنی!» **THE MATHEMATICAL TRUTH (simulated first, mirror_r231 9/9):** a perfect loop MUST end ONE NATURAL STEP below its start — the wrap itself supplies that step, so the pin's staircase stays perfectly uniform and the loop replays the SAME samples forever (bit-exact; max deviation 3.3e-14 over 4 loops). Forcing the end ONTO the start is even worse than a duplicated sample: the start value plays TWICE (a one-sample hold — the true next sample is +130.5 mV for the 1 kHz sine) AND the loop stretches to S+1 points, folding the frequency to 6×48000/289 = 996.54 Hz — a **−3,460 ppm frequency error**. **WHAT WAS ACTUALLY BROKEN (he was right to be angry): the chart never drew the wrap** — the trace stopped one step short of the start and looked unmatched. **THE FIX (display-only, the data never touched):** the channel render now appends one display point — the first sample — so the trace LANDS ON the start point (point on point, exactly what he wanted to see, and it is also the truth: that IS the next value the pin plays). The seam readout and the SNAP hint now say it in words, with the numbers.

| # | Action | Expected |
|---|--------|----------|
| 119 | Close the exe → Rebuild (clean bin/obj) → Tools → Run self-test… (All sections) | `Failed: 0` → reply "green 2543/0" (2541 + 2 R231 goldens) |
| 120 | Arb Editor → A: `sin(2*pi*1000*t)`, fs 48000, Length 1024 → Generate → **SNAP** → look at the chart | the trace now CLOSES: after the last sample it lands exactly ON the start point (the wrap, drawn) — point on point; the hint ends with "POINT ON POINT: the end sample sits one natural step (130.5 mV) below the start — BY DESIGN: the wrap itself supplies that step… Forcing the end ONTO the start would play the start value TWICE and stretch the loop to 289 points, folding the frequency to 996.54 Hz. The chart draws the wrap — the trace LANDS on the start point." |
| 121 | The same chart with **Seam lines** on | the dashed midline + the start line; the END line sits ONE natural step below the start line — and the drawn wrap connects them; the seam panel (LOOP SEAM) reads "ρ=1.00 ✓ perfect loop (N=288; the end sits one natural step below the start — the wrap supplies it)" |
| 122 | 60 Hz @1000 → SNAP | the same story: the trace closes on its start (the wrap drawn), one natural step (5.65 mV) below |
| 123 | 997 Hz @1024 → SNAP | the honest approx: the best cut still steps 1.4 mV (the period is not a whole number of samples — no cut can close it), and the SAME point-on-point note explains the rest |

If every row matches, reply "card R231 OK"; otherwise the row number + what you saw.

## Previous card — R230 (the H7 CLOCK TRUTH — the editor tells the pin's whole truth) — the OVERALL-TEST style

Per the standing directive: the master self-test + one overall pass. R230 answers ENF's order: «سیگنال DAC تولید کنیم توی خروجی... هم فرکانسمون پیوسته در بیاد و هم فرکانسمون دقیق در بیاد؛ چیزی که اینجا به دست میاریم همون باشه که توی سخت‌افزار می‌بینیم. اول برو در رابطه با DAC تحقیق بکن، قواعد و قانون‌هاش رو درک بکن، در رابطه با پیوستگی سیگنال تحقیق بکن، بعد روش کار کن» — the DAC is the **STM32H743IIT6's**, driven the canonical way (TIM6 TRGO on update → the DAC trigger → circular half-word DMA into DHR12R1, 12-bit right-aligned). **THE RESEARCHED LAWS (all pinned, mirror_r230 18/18):** fs = TIMxCLK/((PSC+1)(ARR+1)) with 16-bit PSC/ARR; H743 @ 480 MHz core → APB1 120 MHz → TIMxCLK 240 MHz; f = K·fs/S (S = the R229 seamless loop, K its cycles — S/K is the signal's own samples-per-cycle, INVARIANT to the cut); **EXACT iff d = K·TIMxCLK/(S·f*) is an integer that factors into two 16-bit values** (the famous prime 65537 cannot — the timer has no such divider); the DMA's NDTR is 16-bit (the table ≤ 65,535); the 12-bit DAC is specified to 1 Msps (the H743's buffer settles a full-scale step in ~1.7 µs typ — fs above that gets the honest warning, never silence); the pin is a **zero-order-hold staircase** (the fundamental comes out ×sinc(f/fs), the images live at n·fs ± f). **THE DELIVERABLE:** the LOOP SEAM panel's new **H7 program** row (f* · TIMxCLK · Vref → Compute) — report-only, the authored table is never mutated: it cuts the channel at its first return, solves the integer clock law, and prints the WHOLE firmware program — PSC/ARR, the exact-or-ppm frequency, the circular DMA (NDTR + bytes), the 12-bit codes with the worst quantization, the ZOH truth, and the settling warning.

| # | Action | Expected |
|---|--------|----------|
| 111 | Close the exe → Rebuild (clean bin/obj) → Tools → Run self-test… (All sections) | `Failed: 0` → reply "green 2541/0" (2531 + 10 R230 goldens) |
| 112 | Arb Editor → A: expression `sin(2*pi*1000*t)`, fs 48000, Length 1024 → Generate → LOOP SEAM → H7 program: f* 1000, TIMxCLK 240000000, Vref 3.3 → **Compute** | "H7 PROGRAM for channel A — the pin does EXACTLY this: Loop: the first return at 288 points (6 whole cycles), 736 dropped — the samples are untouched. TIM6: PSC=49, ARR=99 → TRGO at fs = TIMxCLK/((PSC+1)(ARR+1)) = 48000 Hz — the DAC's trigger. Frequency: f = K·fs/S = 1000 Hz — EXACT (the error is identically zero: every term an integer). DMA: circular, half-word, NDTR = 288 → 576 bytes — the loop replays forever, zero CPU. DAC: 12-bit right-aligned (DHR12R1), codes 0..4095 … worst quantization ±244 µV (LSB 488 µV; the pin's own step is Vref/4096 = 805.7 µV). The pin: a zero-order-hold staircase — the fundamental comes out ×0.999286; the images live at n·fs ± f (your reconstruction filter's job)." |
| 113 | Same table, f* 2000 → Compute | the same loop, EXACT 2,000 Hz (PSC=49, ARR=99 — the S/K invariant: any whole-cycle cut of the same signal gives the same program) |
| 114 | `sin(2*pi*997*t)` @1024 → Generate → SNAP (cut at 337) → H7 program: f* 997 → Compute | approx: "f = K·fs/S = 997.032641 Hz — the best the integers allow (Δ +0.032641 Hz = +32.7 ppm; a different TIMxCLK or a different table length can close it — never bent data)" + the honest seam note (the loop's own wrap still steps 1.440 mV) |
| 115 | f* 40000 → Compute | EXACT at fs = 1,920,000 Hz — and the warning: "[!] fs = 1.92 MHz is ABOVE the DAC's 1 Msps spec (the buffer settles a full-scale step in ~1.7 µs typ) — full-scale steps will not settle; lower fs or accept the slew." |
| 116 | TIMxCLK 200000000 (the 400 MHz core), f* 1000 → Compute | approx with its honest ppm (the clock CONFIG matters — 240 MHz hits it exactly, 200 MHz cannot) |
| 117 | `sin(2*pi*60*t)` @1000 → Generate → H7 program: f* 60 → Compute | EXACT 60.000 Hz — PSC=49, ARR=99, fs = 48 kHz, NDTR = 800 (the table the old snap refused loops perfectly on the real clock) |
| 118 | A table longer than 65,535 points (e.g. Length 70000, any expression) → Compute | "H7 program REFUSED … the loop (70,000 points) exceeds the DMA's 16-bit NDTR (65,535)" — the honest hardware law, no violence |

If every row matches, reply "card R230 OK"; otherwise the row number + what you saw.

## Previous card — R229 (the FIRST-RETURN CUT — free the length; the exactness lives in the clock) — the OVERALL-TEST style

Per the standing directive: the master self-test + one overall pass. R229 answers ENF's order: «ما قانون پوینت ثابت نذاریم ... نقطه شروع سیگنال رو در نظر می‌گیریم، اولین جایی دوباره که به نقطه شروع سیگنال‌مون رسیدیم همونو کپچر کنیم و تعداد پوینت‌های بای‌مونده رو ازش پاک کنیم ... مثلاً 1024 نقطه داریم، روی نقطه 1000 پیوسته می‌شه، اون 24 نقطه رو در آب می‌کنیم ... توی سخت‌افزار مقدار دیتایی که باید انتقال بشه (DMA) رو محدود می‌کنیم و برای فرکانس خروجی مقدار تایمرها». **THE LAW:** the length is FREE (anywhere in the ladder range 256..16384); the SAMPLES ARE NEVER TOUCHED — the loop simply ends at the signal's own first return (value AND slope, both below one DAC LSB = an exact return), and the exactness lives in the CLOCK: **f = K·fs/S exactly** (the 984.375 Hz fold is DEAD — a 1 kHz table loops at exactly 1000 Hz), and any other exact target f* comes from the timer (**fs' = f*·S/K**), never from bending the data. The R228 resample-closure is retired from the SNAP button (the engine stays for pinned-length needs). Every number simulated first (mirror_r229 17/17).

| # | Action | Expected |
|---|--------|----------|
| 101 | Close the exe → Rebuild (clean bin/obj) → Tools → Run self-test… (All sections) | `Failed: 0` → reply "green 2531/0" (2519 + 12 R229 goldens) |
| 102 | Arb Editor → A: expression `sin(2*pi*1000*t)`, fs 48000, Length 1024 → Generate → **SNAP** | "Cut channel A at the FIRST RETURN: 288 points kept (6 whole cycles), 736 dropped — the samples are UNTOUCHED (a bit-exact prefix...). EQUILIBRIUM: the wrap's value error 1.054 V → 0.000 V and the slope kink ... The loop frequency is EXACTLY 1,000 Hz = 6 × 48,000 / 288 ... that is the DMA count." — the table is now 288 points, the chart shows 6 perfect cycles, the seam start/end lines LAND ON EACH OTHER |
| 103 | Same with `sin(2*pi*2000*t)` @1024 | the cut lands at 264 (11 whole cycles of 24) — EXACT, 2,000.000 Hz; no PAD machinery, no period continuation |
| 104 | `sin(2*pi*1125*t)` @1024 → SNAP | the rational period (3 cycles in 128 samples) returns exactly at the ladder minimum: 256 points, K = SIX, exactly 1,125 Hz — the TRUE cycle count, not the count of returns |
| 105 | An expression whose table already loops (e.g. 21 cycles at 1024: `sin(2*pi*21*n/1024)` is not expressible — use Length 1024 with `sin(2*pi*984.375*t)`) → SNAP | "already loops at its own length — no shorter return exists, nothing to cut (the wrap still steps ... the sampling grid's own curvature...)" — a certified no-op, not one sample touched |
| 106 | `sin(2*pi*60*t)`, fs 48000, Length 1000 → SNAP | 1.25 cycles — the OLD snap refused this; the cut loops it PERFECTLY: 800 points, K=1, exactly 60.000 Hz (the full scan needs no period estimate) |
| 107 | `sin(2*pi*997*t)` @1024 → SNAP | no exact return exists (the period 48.144 samples is not a whole number): the BEST cut is reported honestly — "the wrap still steps 1.440 mV ... the direct loop frequency is 997.0326 Hz; for an exact target f* set the sample clock to fs' = f* × 337 / 7 (the timer math — the data stays untouched), or crossfade the residual away." |
| 108 | With **Seam lines** + **Cursors** on the cut table (row 102) | the start/end lines LAND ON EACH OTHER; the cursor-measured period × K matches the reported loop frequency exactly (1,000 Hz — no fold) |
| 109 | HW table: pick 1024 → **Build** (after row 102's cut, or on a fresh 1024 table) | "HW loop built ...: 288 points (6 whole cycles), 736 dropped — the samples are UNTOUCHED (a bit-exact prefix; nothing was resampled to the ladder). The DMA carries 288 points; the loop frequency is 1,000 Hz = 6 × 48,000 / 288 — EXACT ..." — the old snap→resample→crossfade chain is gone |
| 110 | HW table: pick 256 → Build on a `sin(2*pi*50*t)` @1024 table (first return 960 > 256? no — 960 fits) — instead try `sin(2*pi*30*t)` @1024 (return 1600 > 16384? no) — the honest window case: `sin(2*pi*10*t)` @1024 (return 4800 > 1024) | "HW loop REFUSED ... the signal's first return does not fit the 1,024-point window (pick a bigger rung)" — an honest refusal, no violence to the data |

If every row matches, reply "card R229 OK"; otherwise the row number + what you saw.

## Previous card — R228 (the FULL-PAGE CHARTS + the EQUILIBRIUM closure) — the OVERALL-TEST style

Per the standing directive: the master self-test + one overall pass. R228 answers ENF's two-part order — **the layout corrected after his follow-up** («منظور من این نبود که پنل سمت چپ رو این‌قدر زشت و عریض کنیم... به همون حالت خودش زیبا و قشنگ بود. فضای چارت‌های سمت راست رو بزرگ‌تر کنیم، یکی از چارت‌ها کل صفحه رو داشته باشه. اگه خواستم چهار تا رو ببینم، اسکرول کنم پایین»): **(1) THE LAYOUT** — the LEFT panel keeps its compact single-page self exactly as before (the sources in the top bar, the A/B selector swapping the edited channel, MATH in TABLE OPS); the RIGHT chart area is now a vertical scroll of FOUR FULL-PAGE charts — page 1 = channel A's chart on the whole screen (its V/div · s/div bar above it), scroll down = channel B's full page, then SUM, then XY/Lissajous. The A·B / SUM A+B / XY buttons JUMP to their page; a page renders when it scrolls into view (the SUM beat never burns time off-screen). **(2) THE ALGORITHM — «فوق‌فوق پیشرفته ... هم محور y هم در محور x به تعادل برسه ... به معنای واقعی کلمه باید دقیق باشه»:** the R226 snap closed the seam by RATIO (ρ ≤ 1.05) — at high frequencies a ratio-passing seam still carried a real ABSOLUTE error (~200 mV class: the wrap step vs the natural continuation), because its only precision knob was the INTEGER truncation length (one sample of S error = one full phase slip). **THE NEW ENGINE — `LoopSeam.CloseLoop` (mirror_r228 18/18):** the period estimate, then the INTEGER S search (round(K·P) ± 2 — every candidate judged on the FULL table by the wrap's VALUE error + SLOPE error), then a CONTINUOUS secant refinement of the rate inside the S bucket (the sub-sample phase); reads go through a CUBIC (Catmull-Rom) period-continuation sampler with a step-detecting linear fallback (a square never rings, a sine's crest is never cut). THE RESULT: **1 kHz @1024 closes to ≤ 10 µV** (was > 1 V raw) and matches a BORN-PERFECT 21-cycle grid table on both axes within 10 µV, every sample within 0.2 mV; the PAD case (2 kHz, S=1032 > 1024) closes through the period continuation, matching the born-perfect 43-cycle grid. **THE TRUST ANSWERS (his direct question — قابل اعتماده؟):** a passing table is a BIT-EXACT no-op (not one sample moves); the length is pinned (exactly N, never more points than designated); out[0] == src[0] (the phase anchor — NO time shift); the level is preserved (RMS within 0.2%, the fractional cycle's residual DC closed by construction); < 2.5 cycles / nonstationary content is refused honestly; and the SNAP hint now REPORTS the absolute errors: "the wrap's value error 1.054 V → 4.5 µV, the slope kink … → … (refined to sub-sample precision)". Static check **#78** (probe-FAIL both directions — the probe caught a lying-report class and the check was strengthened to pin the MEASURED errors). +10 goldens.

| # | Action | Expected |
|---|--------|----------|
| 92 | Close the exe → Rebuild (clean bin/obj) → Tools → Run self-test… (All sections) | `Failed: 0` → reply "green 2519/0" (2509 + 10 R228 goldens) |
| 93 | Arb Editor → look at the RIGHT side | channel A's chart fills the WHOLE screen; scroll down (the scrollbar, the wheel over the bars/readout, or the jump buttons) → channel B's full page, then SUM, then XY — four full-screen chart pages, each with its own bar above it; the wheel over a chart still zooms that chart; the LEFT panel is back to its compact single-page self (sources in the top bar — exactly as before) |
| 94 | The A/B selector → B, set fs/length, build an expression | the editor swaps to channel B as before (the fields load B's own values); the build lands in B, A untouched; B's chart updates on its own page (jump or scroll to it) |
| 95 | Build the DEFAULT expression on A (1024 @ 48 k) → press **SNAP** | the hint: "Seam closed for channel A — EQUILIBRIUM, both axes: the wrap's value error 1.054 V → … µV, the slope kink … (refined to sub-sample precision). 1,024 samples stay 1,024 (K=21 whole cycles), ρ 6.64 → ~1.0 ✓ seamless — the wrap now continues naturally. The loop pitch lands on the fs/N grid: f' = 984.375 Hz…" — the ABSOLUTE errors, before and after |
| 96 | Repeat 95 with a 2 kHz expression (sin(2*pi*2000*t)) — the PAD case | closes the same way: K=43, the table pads PAST its end through the period continuation (S=1032 > 1024), the result matches a born-perfect 43-cycle table — no seam inside the padded region |
| 97 | An EXACT table (e.g. 21 cycles at length 1008: expression sin(2*pi*21*t), length 1008) → **SNAP** | "already passes the seam law (ρ=1) — a BIT-EXACT no-op, not one sample touched" — good data is NEVER modified |
| 98 | With **Seam lines** on, watch the START/END lines through rows 95-97 | before: far apart; after SNAP: they LAND ON EACH OTHER (the equilibrium); on the no-op: unchanged — the visual matches the reported volts |
| 99 | **Cursors** on the closed table | the measured span corrects to the pin frequency (f 979.59 Hz → pin 984.375 Hz, K=21) — the readout, the seam and the pin all agree now |
| 100 | TABLE OPS → Math: A + B, into A → Apply | the LCM beat lands in A; undo brings A's table back |

If every row matches, reply "card R228 OK"; otherwise the row number + what you saw.

## Previous card — R227 (the space, the label clarity, and the TIME/FREQUENCY REALITY AUDIT) — the OVERALL-TEST style

Per the standing directive: the master self-test + one overall pass. R227 answers ENF's three-part report: **(1) THE SPACE** — the four left panels get real room (the POINTS box 170→320 lines of height, the column 268→296 px wide; the column keeps its scroll for the overflow). **(2) THE LABEL CLARITY** — every annotation label now carries a solid dark CHIP (readable on top of the trace) and labels can no longer pile up: the seam-guide labels sit in DISTINCT horizontal slots (left / quarter / half — even when mid, start and end land on the same value), the peak labels get their own bands, the cursor letters are chipped too. **(3) THE REALITY AUDIT (علمی و روی نمودار — همه‌چیز واقعی):** the scientific core — an N-point table looping on the DAC is a PERIODIC signal and its whole spectrum lives on the **k·fs/N grid**; so a cursor-measured fs/Δsmp is the PIN frequency only when the measured span divides the table — otherwise the looping pin plays the NEAREST GRID POINT (the fold), and the readout now SAYS SO: "f 1000 Hz → pin 984.375 Hz (K=21)" (a real measurement, not a display number). The channel readout also gains the loop rate (fs/N — the pin's true repetition frequency). Audited and verified real along the whole chain: the trace (min/max envelope decimation — a mid-bucket spike SURVIVES, nothing hides), the time axis (x = i/fs from the table's own grid), Vpp/peak/RMS/dBm (computed on the FULL table, never the decimated view), the cursors (sample-exact), the seam ρ (full effective table). Mirror **7/7**; +5 checks; static check **#77** (probe-FAIL both directions).

| # | Action | Expected |
|---|--------|----------|
| 86 | Close the exe → Rebuild (clean bin/obj) → Tools → Run self-test… (All sections) | `Failed: 0` → reply "green 2509/0" (2504 + 5 R227 goldens) |
| 87 | Arb Editor → look at the left column | the four panels fill the column's height (POINTS tall and usable); the column is wider; the scrollbar only appears when the window is genuinely small |
| 88 | Build a table → tick **Seam lines** + **Mark peaks** + **Cursors** | every label sits on a readable dark chip ON the trace; the mid/start/end labels sit at DIFFERENT horizontal positions (left / quarter / half — no pile-up even when the values coincide); the max/min labels stack in their own bands; nothing overlaps into an unreadable smudge |
| 89 | Channel A readout (any table, e.g. 1024 @ 48 k) | it now names the loop: "… · loop 21.333 ms (f 46.875 Hz) · …" — the table's true repetition period AND rate (fs/N): what the pin actually repeats at |
| 90 | Default expression (1024 @ 48 k) → **Cursors** → read the f | "f 1000 Hz → pin 984.375 Hz (K=21)" — the measured pattern says 1000, but the LOOPING pin plays the nearest grid point (the fold, live); now press **SNAP**, re-tick Cursors: the measured span corrects and the pin frequency stays 984.375; drag A/B to a span that divides the table (e.g. 512 samples, or the full 1024) → "93.75 Hz ✓grid" / "46.875 Hz ✓grid" (measured IS played) |
| 91 | The honesty sweep: zoom out fully on a table WITH a narrow spike (draw one) | the spike NEVER vanishes at any zoom (min/max envelope: any excursion becomes a vertical line); the readout numbers (Vpp/peak/RMS/dBm/ρ) are identical before and after zoom — they are computed on the full table, not the drawn view |

If every row matches, reply "card R227 OK"; otherwise the row number + what you saw.

## Previous card — R226 (the measurement markers + the pinned snap + the layout repair) — the OVERALL-TEST style

Per the standing directive: the master self-test + one overall pass. R226 answers ENF's three-part report: **(1) THE LAYOUT BUG** — after R225 added the fourth panel (LOOP SEAM), the editor's left column outgrew the window and the bottom panels clipped off-screen (only a header visible); the column now SCROLLS (POINTS keeps its own scroll at a fixed height) — no panel can hide again. **(2) THE MARKERS** — the seam is now VISIBLE and MEASURABLE: the **Seam lines** toggle draws a dashed MIDLINE at (min+max)/2 plus the START line (x[0]'s value) and END line (x[N−1]'s value) — when the loop is continuous they LAND ON EACH OTHER and their separation IS the seam step; the **Cursors** toggle adds the professional cursor pairs on each chart — two draggable vertical TIME cursors (A/B) defaulting to one measured period and two draggable horizontal VOLTAGE cursors (C/D) defaulting to max/min (ΔV = Vpp) — with a SAMPLE-EXACT readout below the bar: Δt in samples, f = fs/Δsmp at full precision (e.g. 984.375 Hz — the number you type into the Signal Generator), C/D/ΔV. **(3) THE PINNED SNAP** — ENF's law: the interpolation/resampling may NEVER produce more points than the designated length (1024/4096/…) — `LoopSeam.SnapToLength` (mirror_r226 **12/12**) snaps to K whole cycles then loop-resamples back to EXACTLY the designated N (the cycle count survives any length — the pitch lands on the fs/N grid, the fold, named in the hint). Static check **#76** (probe-FAIL-first, both directions). +11 checks.

| # | Action | Expected |
|---|--------|----------|
| 78 | Close the exe → Rebuild (clean bin/obj) → Tools → Run self-test… (All sections) | `Failed: 0` → reply "green 2504/0" (2493 + 11 R226 goldens) |
| 79 | Workbench → Arb Wave Editor → narrow the window (or any height) | the LEFT COLUMN SCROLLS: all four panels reachable (POINTS · TABLE OPS + MATH · CHANNEL OUTPUT · LOOP SEAM) — nothing clipped, no header-only ghosts; the POINTS box keeps its own inner scrollbar at fixed height |
| 80 | Channel A: Build the DEFAULT expression (length 1024, fs 48 k) → tick **Seam lines** | each chart shows THREE dashed horizontal lines with left-pinned labels: gray "mid 0.0xx V", teal "start …" and orange "end …" — on the default expression the start and end lines sit FAR APART (the 6.64 seam); the readout still shows ρ=6.64 ✗ |
| 81 | Now press **SNAP** (with Seam lines still on) | the start and end lines LAND ON EACH OTHER (one line, the teal/orange labels stacked around it — the wrap continues naturally); the hint names K=21 whole cycles and f' = 984.375 Hz; the length stays 1024 |
| 82 | Tick **Cursors** (channel A built) | two amber VERTICAL cursors A/B at one measured period of the trace + two violet HORIZONTAL cursors C/D at the table's max/min; below the view bar the readout: "A: Δt 1 ms (49→97 smp) · f 1000 Hz · C … V · D … V · ΔV 2 V" (sample-exact) |
| 83 | Drag the A/B time cursors onto any feature (e.g. one full cycle) | the readout updates LIVE; Δt and f are always whole-sample exact ("f 996.09375 Hz"-style full precision — the value to type into the Signal Generator's frequency field) |
| 84 | With Cursors on, press **Draw: A** | the Cursors tick clears itself (the pencil owns the pointer; the hint says so); ticking Cursors while Draw is on is refused with the same hint |
| 85 | Build channel B too → tick the toggles | BOTH charts carry their own seam lines and their own cursors (independent positions); the readout shows "A: … · B: …" |

If every row matches, reply "card R226 OK"; otherwise the row number + what you saw.

## Previous card — R225 (the loop-seam law — the wrap continuity, OUR standard) — the OVERALL-TEST style

Per the standing directive: the master self-test + one overall pass. R225 answers ENF's law order: «پیوستگی سیگنال در عمل از بین نره — خروجی ملاک عمله، نمایش مهم نیست» — a table that loops on the DAC must continue NATURALLY at the repeat point (no voltage pop like 5V→0V, no invented slope, no frequency change, no phantom trigger). The standard is OURS: **ρ = |x[0] − x[N−1]| / max natural step; SEAMLESS ⟺ ρ ≤ 1.05** (the wrap step may exceed the table's own biggest step by at most 5%) — pinned in `Core/Signals/LoopSeam.cs` (mirror-first `mirror_r225.py` **15/15**). The tools: **FoldFrequency** (the fs/N grid), **BestWholeCycleLength** (1008 for 1 kHz @48 k near 1024), **BuildToneTable** (folded tones — seamless by construction), **SnapToWholeCycles** (autocorr period → truncate/pad at K·P, seam-refined; THE LAW FIRST = a passing table is a no-op; honest refusals), **Crossfade** (a step becomes a ramp), **ResampleLoop** (the loop maps onto the loop — whole cycles survive ANY ladder length). UI: the editor's **LOOP SEAM** panel (live per-channel ρ + SNAP + crossfade + the HW ladder 256..16384) and the Signal Lab's arb readout carries the same verdict. The Chirp preset's half-cycle wrap bug is dead (`sin(2*pi*(t+3*t^2))` — exactly 4 cycles). Static check **#75** (probe-FAIL-first, both directions). +16 checks.

| # | Action | Expected |
|---|--------|----------|
| 70 | Close the exe → Rebuild (clean bin/obj) → Tools → Run self-test… (All sections) | `Failed: 0` → reply "green 2493/0" (2477 + 16 R225 goldens) |
| 71 | Arb Editor → channel A: Build the DEFAULT expression (`sin(2*pi*1000*t) * exp(-3*t)`, length 1024, fs 48 k) | the A readout ends "· seam ρ=6.64 ✗"; the LOOP SEAM panel reads "A: ρ=6.64 ✗ FAILS — SNAP or crossfade" (B shows its own state) |
| 72 | Press **SNAP** on that channel | the hint: "Snapped channel A IN PLACE: 1,024 samples stay 1,024 (K=21 whole cycles), ρ 6.64 → 0.9.. ✓ seamless — the wrap now continues naturally. The loop pitch lands on the fs/N grid: f' = K·fs/N = 984.375 Hz (the fold...)"; the readout flips to ✓; the length STAYS 1024 (R226: the interpolation never produces more points than the designated length); **⟲ Undo** restores the original table exactly |
| 73 | Library → **Chirp** → Load → channel (length 1024) | the readout shows "seam ρ≈1.0 ✓" — the preset loops continuously now (the old 3.5·t² ended mid-cycle: a half-cycle pop every repeat) |
| 74 | Rebuild the default expression (row 71) → HW table combo **1024** → **Build** | the hint tells the story: "HW table built ... snapped to 21 whole cycles (ρ→…), 1,024→1,024 samples, ρ=… ✓ seamless — this is what the micro's pin plays. The loop duration is now 1,024 samples (the pitch follows the length)."; the length field reads 1024; undo works |
| 75 | Channel A from anchors `0,0 / 20,0 / 20,5 / 40,5` (Build) → set Crossfade **8** → **Go** | BEFORE: ρ=1.00 ✓ (the pulse edge equals the wrap edge — an intended step, the law passes it); AFTER Go: the last 8 samples ramp down (the wrap lands at 0.556 V), ρ drops to ~0.11; undo restores the square pulse |
| 76 | Signal Lab → Kind **Arbitrary** → paste 24 numbers `0, .259, .5, .707, .866, .966, 1, ...` (a 21.333-cycle sine) → then a 21-cycle one | the readout under the table: "… samples in table · seam ρ=7.1 ✗" for the first; "· seam ρ=1.0 ✓" for the second — the same law, live, in the lab |
| 77 | Build a 1.25-cycle table in the editor (e.g. expression `sin(2*pi*60*t)` at length 1000, fs 48 k) → **SNAP** | an honest REFUSAL: "the period is not measurable (fewer than ~2.5 cycles in the table; record a longer table). Crossfade instead" — nothing changes, nothing breaks |

If every row matches, reply "card R225 OK"; otherwise the row number + what you saw.

## Previous card — SL-1 / R212 (the Signal Lab epoch opens — the output architecture) — the OVERALL-TEST style

Per the standing directive: the master self-test + one overall pass. R212 delivers the epoch's foundation — ENF's output architecture: **2 independent analog DAC channels (AO1/AO2, now named in the ChannelCatalog)** + **the 16-line digital output rack** (`Core/Signals/OutputRack.cs` — every line independently LATCH (a held 0/1) or PWM (frequency + duty), packed one uint word per sample, bit k = line k, the same words the LA side reads). Mirror-first: `tools/mirrors/mirror_r212.py` **16/16 BEFORE the C# existed**. The Signal Lab gains the DIGITAL OUTPUTS panel: a collapsed Expander (LAW-C3), 16 line-cards in a 2-column scrollable grid (LAW-C4), each card = mode combo + latch toggle or freq/duty boxes + a live LED. During Play the rack streams beside the analog channels and the LEDs follow the generated words — the DIGITAL SIMULATION of the output latch (LAW-T provenance, declared). +17 checks (census-verified 17). R213 (the targeted run) adds the test-section meta case (+2 checks) and preselects the section you work in. **SL-2 (R216): the speaker playback** — per-channel routing (AO1 → left / AO2 → right), one live level (0..400 %), the PC's DAC in-box via winmm (no NuGet): **+17 checks (mirror-pinned)**; expected **2412/0**. **R214 (ENF's machine feedback — the polish wave):** the preview axes are BOTH SI now with the unit on the Y title ("Amplitude (V)"), the channel legend names the traces (AO1 orange / AO2 cyan / the sum green — shown only while the line has data), and the rack LEDs ANSWER AT EVERY STAGE: idle shows the CONFIGURED level the moment a knob changes (High = green at once, PWM = duty glow), streaming shows the MEASURED duty-weighted level of the tick's words. **R215 (ENF's second feedback — master CONFIRMED green 2395/0 on his machine):** the ▲▼ toolbar buttons are REMOVED (ENF's order); the vertical control is now the **V/div selector** (the scope's vertical sensitivity: auto + the 1-2-5 ladder 1 mV/div .. 50 V/div, 8 zero-centred divisions, it sticks) and the **TIMED PLAY** — "Play for [value][s/ms/µs/ns]" simulates EXACTLY the entered duration of SIGNAL time (samples = duration x fs; the last tick clamps to the exact remaining count, so the run lands on the sample; below one sample = a loud refusal naming the 1/fs minimum).

| # | Action | Expected |
|---|--------|----------|
| 1 | Close the exe → Rebuild (clean bin/obj) → Tools → Run self-test… (All sections) | `Failed: 0` → reply "green 2412/0"; the log ends with a `Slowest cases:` line (top-5 with ms timings) |
| 2 | Workbench → Signal Lab | the window opens; DIGITAL OUTPUTS sits collapsed; the preview's left axis is titled "Amplitude (V)" and the bottom "Time (s)", ticks in SI ("500 m", "1 ms" style) |
| 3 | Press **Preview** (any signal, e.g. the 1 kHz preset) | the trace draws; under the Preview/Play/Clear buttons the orange **AO1** chip appears |
| 4 | Check **Channel B (dual output)** → set B's frequency different from A → **Preview** | two traces in two colours; the cyan **AO2** chip joins the legend; check "Sum A+B" → Preview again → the green **AO1+AO2** chip appears |
| 5 | On the preview's top-right combo pick **500 mV/div** (V/div) | the Y axis pins to ±2 V (8 zero-centred divisions) and STICKS through Preview and Play; pick **auto** → the axis fits the data again; the wheel zoom still sticks; double-click = fit |
| 6 | Expand DIGITAL OUTPUTS | 16 line-cards (D0..D15, two columns, the panel scrolls); every mode combo reads "Latch" (never blank); each LED is a visible dark dot with a gray ring |
| 7 | Set D1 = Latch + **High** — and watch D1's LED while clicking | D1's LED turns green THE MOMENT you check High (no Play needed); the PWM lines glow dim green at their duty as you type it (25 → quarter glow, 50 → half) |
| 8 | Set D0 = PWM (250 Hz, 25%), D5 = PWM (1000 Hz, 50%) → **Play** | RackStatus: "16-line rack streaming @ … Hz"; D1 solid green; the PWM LEDs glow STEADY at their duty (no dead-looking flicker at any sample rate); the analog traces stream with their legend chips |
| 9 | **Stop** | "rack stopped - the LEDs show the configured levels."; the LEDs return to the configured glow (D1 stays green while High is checked) |
| 10 | Narrow the window with the panel open | the rack panel scrolls (MaxHeight 230) — the chart keeps its space, nothing is pushed away |
| 11 | Tools → Run self-test… with **Signal Lab** in the Section combo (preselected while the Signal Lab window is the only tool open) | only the Signal Lab cases execute (16 of 151); the summary reads "✓ … checks passed (section 'Signal Lab' · N cases skipped)" — a fraction of the master time |
| 12 | OUTPUT ROUTING → tick **AO1 → left** (fs = 48000, the 1 kHz preset) → **Play** | SOUND from the left speaker; SpeakerStatus: "speaker streaming - AO1→left @ 48 kS/s → <device name>." (R217: the status NAMES the device — if it names the wrong one, pick it in the **Device** combo) |
| 13 | Add **AO2 → right** (Channel B on, a different frequency) → Play | stereo: A on the left, B on the right; SpeakerStatus lists both routes |
| 14 | While playing, set the speaker **Level** to **200** | the sound gets louder LIVE (no restart); setting 0 mutes; 400 is the cap (Play validates loudly outside 0..400) |
| 15 | Set the sample rate to **1 MS/s** (rate preset) with a speaker box ticked → **Play** | a loud refusal naming the 384 kS/s audition cap ("…the audible content is empty physics — the chart is the preview") |
| 16 | **Stop** | SpeakerStatus: "speaker stopped - N frames played" (+ "· X underruns" only if the stream starved — at 48 kS/s there should be none) |
| 17 | In the command strip set **Timed: 10 ms** → press **Play for** (speaker still ticked) | the run stops BY ITSELF at the exact sample count; "timed run finished - 10.00 ms = N samples @ … S/s"; the speaker stops with it (its own status line accounts the frames) |
| 18 | Set Timed: **1 µs** (with the default 48 kS/s) → **Play for** | a loud refusal: "…the smallest playable duration is one sample = 20.83 µs — the entered duration is below it." (no run starts) |
| 19 | DIGITAL OUTPUTS → set D0 = PWM (250 Hz, 25%), D1 = Latch + High → **Play** | the **DIGITAL TIMING** panel under the chart OPENS BY ITSELF and the 16 lanes draw live: D0 a 250 Hz train at 25 % duty, D1 a solid high level, the rest low — the words the output latch will carry, as a real timing view |
| 20 | While playing, collapse DIGITAL TIMING → reopen it; then **Clear** | the lanes keep streaming after the reopen; Clear empties them (with the chart) |
| 21 | R218: with DIGITAL TIMING open, look at the layout | the ANALOG chart still fills the visible page (the preview row is pinned to the viewport); scrolling DOWN brings the digital lanes — now a TALL 420 px 16-lane view, every lane legible; the status line stays FIXED at the bottom while you scroll |
| 22 | R218/SL-3: enable Channel B (two different frequencies) → **View: XY** → Preview, then Play | the preview swaps to the XY graticule: AO1 on X, AO2 on Y, volts with SI ticks on both axes; Play draws the live Lissajous figure (circle/ellipse at equal frequencies, the ratio loops at 1:2); wheel/rubber-band zoom STICKS, double-click fits |
| 23 | In XY mode, UNCHECK Channel B → Preview | the honest fallback: it switches back to the time view with the notice "XY needs Channel B (two analog channels) — switched back to the time view." (never a fake empty plot); the V/div selector is disabled while XY is active |
| 24 | R219: look at the View pair (YT / XY) at the command bar's end | the ugly stock toggle chrome is GONE: two clean theme buttons — the ACTIVE one (YT by default) carries the blue accent, the idle one the normal surface; clicking XY moves the accent |
| 25 | R219: enable Channel B → the "Editing: CH A / CH B" selector appears above Kind → click CH B → set Kind = Sweep (100→2000 Hz, 2 s) → Preview, then Play | the WHOLE definition editor is B's now: AO2 carries the sweep while AO1 keeps its tone (the time view shows both; XY shows the swept figure); switch back to CH A — A's definition is UNTOUCHED; press "Copy CH1 → CH2" — the status says it copied the FULL definition (kind: …), not one tone |
| 26 | R219: open DIGITAL TIMING (configure ≥1 line) → "Lanes: Active lines only" → then "Fit / follow live" | only the CONFIGURED lanes stay visible (the rest collapse; with no configured line it honestly shows all 16 with a notice); Fit fits everything and follows the live edge again; the row states the basis — X = time in seconds (SI), Y = the logic level of D0..D15 top-to-bottom — and "last word:" shows the live hex word while playing |
| 27 | R219: OUTPUT ROUTING → the OUTPUT ASSIGNMENT block → change AO1 ← "A + B (sum)", AO2 ← "Off (silent)" | the two combos take the choice; the summary line updates (AO1 ← A + B (sum) · AO2 ← Off (silent)) and says HONESTLY that the transport epoch (Phase 7) will carry exactly this assignment — today nothing sends; no error, no silent pretending |
| 28 | R220: open DIGITAL TIMING (configure ≥1 PWM line) → look at the command row ABOVE the lanes → press **Play** | the section has its OWN four controls — Preview / Play / Clear / Timed (box + unit + Play for) — the lanes stream, the LEDs glow, "last word:" runs, all WITHOUT touching the top strip; the Play button becomes **Stop**; scrolling to the top shows the analog Play UNTOUCHED (still "Play") |
| 29 | R220: press the top **Play** (analog) while the digital section is stopped | the analog preview/speaker play as always, but the DIGITAL lanes do NOT move and the LEDs stay at their configured idle glow — and the digital expander does NOT open by itself (each section its own play); then press the digital **Play**: the lanes move while the analog charts hold still |
| 30 | R220: the digital **Timed** run — enter 50 ms → "Play for" | the lanes stream for exactly 50 ms of rack time (2400 words @ 48 k) and stop by themselves: "digital timed run finished — 50 ms = 2,400 words @ 48 k S/s — the lanes hold the trailing window." |
| 31 | R220/SL-4: Kind = Sweep → Mode = **Step** (start 100, end 1000, Steps 10, Dwell 50 ms) → Preview | the time view shows the frequency hopping in 10 discrete, evenly spaced steps (100…1000 Hz, endpoints included) with a flat 50 ms dwell per step — a staircase, not a glide; the preview status says "Step sweep 100→1000 Hz, 10 steps × 0.05 s" |
| 32 | R220/SL-4: Sweeps = **Amplitude** (carrier 1 kHz, Amplitude 1 → 5 V, Period 0.2 s) → Preview; then Sweeps = **Freq & Ampl** with Mode = Step | amplitude: the start box relabels to "Carrier (Hz)", the end box hides, and the preview shows a FIXED-frequency tone whose envelope ramps 1→5 V and restarts (a triangle-like envelope at 0.2 s period); Freq&Ampl: both glide together (each step hops frequency AND level); entering 12 V refuses with "Sweep amplitude must be > 0 and at most 10 V (the ±10 V output arch)." |
| 33 | R220 perf: open the lab, play BOTH sections (analog Play + digital Play), scroll, stop, clear | the window should feel LIGHTER than R219 (the hidden lane chart's background ticking is gone, the word readout no longer rebuilds every tick, the analog tick carries no rack work) — subjective row: reply how it FEELS (lighter / same / heavier + where) |
| 34 | R221: open the Signal Lab → look at the preview chart | the chart surface is CLEAN: no Play/Preview/Timed strip over the signal, no V/div over the top-right — the transport controls sit in a dedicated BAR ABOVE the chart (wraps to a second line if the window is narrow); the only things on the chart are the traces, the passive AO1/AO2/sum legend chips, and a tiny "≡" handle in the top-right corner |
| 35 | R221: click the "≡" handle (top-right of the preview) | the zoom/pan toolbar unfolds (jump/pan/zoom/fit buttons); the handle becomes "×"; clicking "×" folds it away again — the signal is never covered unless YOU opened the toolbar |
| 36 | R221 app-wide: open Tools → FFT Analyzer (or the Logic Analyzer / the Scope) → look at its chart | same law everywhere: the chart's zoom toolbar starts FOLDED to the small "≡" handle (it used to sit on the signal permanently); unfold/fold works the same way |
| 37 | R222 (SL-7): in the Signal Lab pick kind **DSB-SC (suppressed carrier)**, carrier 200 Hz, modulator 30 Hz / 1 V → Preview | the preview shows the classic double-sideband envelope: full-depth nulls where the modulator crosses zero (the carrier is GONE — compare with AM depth 1 which keeps a visible carrier bump) |
| 38 | R222 (SL-7): pick **Multi-FSK**, FSK tones `500, 1000, 2000`, modulator square 10 Hz / 1 V → Preview + Play | the tone audibly/visibly SWITCHES between the three entries as the square's level moves (2 kHz on the high half, 500 Hz on the low half — the FFT view shows three honest spikes over time) |
| 39 | R222 (SL-7): pick **QPSK**, modulator amplitude 1 V sine 100 Hz → Preview + switch the view to XY (AO1 vs AO2 or math) | the carrier phase parks in quadrant steps of 90°; a constant modulator level pins ONE phase (315° at +0.5 V) |
| 40 | R222 (SL-10): pick kind **IQ**, order 16, symbol rate 1000, peak 1 V → Preview → View: XY | I rides AO1 and Q rides AO2 (Channel B is NOT needed — the pair is inherent); the XY view draws the 16-QAM constellation grid; the same numbers replay for the same seed (deterministic) |
| 41 | R222 (SL-5): pick **Sequence**, advance **Trigger (advance on button)**, steps `0.5, 1, 1000, S, -` + `0.5, 1, 200, -, M` → Play | step 1 plays then the output HOLDS its last sample; the live readout under the steps shows `step 1/2 · WAITING for trigger · S`; the **Advance ▶|** button in the bar enables — press it: step 2 plays, readout flips to `· M`; Auto mode loops without any button |
| 42 | R222 (SL-12): SPECTRUM SHAPER — lines `1000, 1, 0` + `2000, 0.5, 90`, length 4096 → **Synthesize → arb** | the Arbitrary editor loads 4096 samples; the preview shows the exact two-tone sum; the FFT of the preview puts the lines EXACTLY at 1000 and 2000 Hz (no bin smearing); a line ≥ Nyquist (e.g. 6000 at fs 10k) is refused with an honest status |
| 43 | R222 (SL-14): QUICK BUILDS — carrier 1000 Hz, SNR 20 dB → **Carrier + noise** | a Sum recipe lands in the editor: 1 kHz carrier + noise weighted to exactly 20 dB SNR (noiseRms = 0.1414 V for a 1 V carrier — the status line states it); tweak any field afterwards — it is a normal recipe |
| 44 | R222 (SL-8): OUTPUT ROUTING — Load `50 Ω`, build a Tones recipe 1 kHz @ 1 V | the level readout states `2 Vpp (peak 1 V) · into 50 Ω: 10.01 dBm`; switching to Hi-Z states `no power is drawn`; >10 V peak adds an OVER-the-arch warning |
| 45 | R222 (SL-11/13): **Save state…** with any recipe, then change everything, then **Recall state…** | the recipe, the AO1/AO2 assignment and the load all return exactly; also: open any .enfcap → **To editor** — a recipe capture restores its recipe parametrically, a plain capture becomes the Arbitrary table |
| 46 | R222 (SL-13): play a Tones recipe (1 kHz) → in the bar set Live `1.05 / 1 / 0` → **Apply** | the playing tone bends to 1.05 kHz WITHOUT stopping (the status confirms the exact old→new frequency); with nothing playing the status says so honestly — never a silent no-op |
| 47 | R222 (SL-9): WAVEFORM LIBRARY presets — Dual Tone / Chirp / Pulse Train / ECG / PAL Bars → Preview each | Dual Tone = two visible components; Chirp = accelerating sweep; Pulse Train = gated bursts with quiet gaps; ECG = P-QRS-T shape; PAL Bars = the 8-step staircase |
| 48 | R223: open Tools → Arbitrary Waveform Editor | the DUAL layout: a segmented **A / B** selector, two stacked charts (AO1·A orange chip, AO2·B cyan chip), each with its own **V/div** and **s/div** in a BAR ABOVE it (nothing on the charts), TRACK toggle, Copy A→B / Copy B→A / Swap, Send A / Send PAIR buttons |
| 49 | R223: with A selected, Generate from expression → switch to **B**, change the expression, Generate again | the fields (points / expression / fs / length) swap per channel — nothing is lost on a switch; chart A keeps its table while you edit B |
| 50 | R223: set A's **V/div** to 500 mV and **s/div** to 2 ms (a 1024-sample table @ 48 kHz) | V/div pins the Y axis to 8 zero-centred divisions and STICKS; s/div windows 10 divisions (2 ms/div → 20 ms of the ~21.3 ms table); 'auto' fits the data; the two charts' rungs are independent |
| 51 | R223: CHANNEL OUTPUT on B — scale 2, offset 0.1, Invert ON (a ±1 table) | the chart shows the OUTPUT live: out = −scale·v + dc — **the offset survives the invert** (a −1 sample reads −1.9, not −2.1); the readout carries Vpp, peak, RMS and dBm@50Ω; over ±10 V it says OVER |
| 52 | R223: TABLE OPS — Reverse / Rotate 64 / Normalize 1 / Resample 512 on the edited channel | the geometry edits apply at once; the hint reminds you the anchors stay authored (a rebuild starts clean); an all-zero normalize is refused |
| 53 | R223: Copy A→B, then Swap A↔B | the copy carries the table AND the channel settings; the swap exchanges everything; both charts update |
| 54 | R223: TRACK on, then Build from points | the build lands in BOTH channels (B gets a copy of A — the Siglent track canon); switch tracking off to diverge them again |
| 55 | R223: A = 1024 samples @ 48 kHz, B = 512 @ 48 kHz → **SUM A+B** | the honest loop sum: the readout names the LCM (1024 samples — the true beat period); with B @ 44.1 kHz the sum is REFUSED ("the sum needs ONE clock"); a capped beat says so honestly |
| 56 | R223: **XY** with two different tables | the Lissajous view: A on X, B on Y, the shortest table's window; unequal lengths get the honest "the real trace DRIFTS" note |
| 57 | R223: build both channels → **Send PAIR to Signal Lab…** | the lab opens with Channel B ENABLED: A is its Channel A (arbitrary recipe), B is its Channel B — one click, the coherent dual output |
| 58 | R223 (R221 law): look at all three views of the arb editor | every control sits in bars ABOVE the charts; the charts carry only the folded ≡ zoom handles — nothing covers a signal anywhere in the window |
| 59 | R224 (draw): build a table (≤ 1M samples) → press **Draw: A** in the view bar → left-drag across chart A | the button shows "Draw: A ●"; the drag PAINTS samples along the pointer path (gaps fill linearly — no holes on fast drags); rubber-band zoom is suspended while drawing (the wheel still zooms); switching to B moves the pencil to chart B |
| 60 | R224 (draw WYSIWYG): set channel A scale 2 / offset 0.1 / invert ON → draw on the chart | the pen lands EXACTLY under the cursor (the draw writes the INVERSE of the channel arithmetic: v = (y − dc)/(±scale)) — what you draw is what you see |
| 61 | R224 (undo): Reverse → Rotate → draw one stroke → press **⟲ Undo** (or Ctrl+Z) three times | each press steps ONE edit back (the stroke, then the rotate, then the reverse) with the label in the hint; ⟳ Redo (Ctrl+Y) walks forward; a NEW edit clears the redo path; a fresh Build clears the history (a new authoring) |
| 62 | R224 (session): build both channels with different settings → **Save session…** → change everything → **Open session…** | BOTH channels return exactly: tables, fs, scale/offset/invert, and the authored sources (points/expression texts); the undo histories start clean |
| 63 | R224 (stereo): import a STEREO WAV while editing channel A | L lands in A, R lands in B (the hint names the split and the frame count); both channels' previous tables are undoable; a MONO wav behaves as before (single channel) |
| 64 | R224 (library): pick a preset in the **Library** row → **Load → channel** | one period of the preset loads into the edited channel at the current length/fs (Track applies as usual — a second channel gets the copy) |
| 65 | R224 (math): A = a small table, B = another (same fs) → Math **A − B** into **A** → Apply | the result lands in A: the LCM beat of the two looping tables (the hint names the period); equal lengths combine element-wise; A × B multiplies; with different fs the apply is REFUSED ("one clock"); a result beyond 16M says "capped — honest truncation" |
| 66 | R224 (smooth): set Smooth window 5 → **Smooth** on the edited channel | the table smooths (the one kernel — centered moving average, partial edges); window 1 = identity; it is undoable like every edit |
| 67 | R224 (peaks): tick **Mark peaks** in the view bar | dashed point markers appear at each channel's max and min samples with value + time labels; untick removes them |
| 68 | R224 (shortcuts): focus the editor window → Ctrl+Z / Ctrl+Y | undo/redo fire from the keyboard exactly like the buttons |
| 69 | R224 (cap): build a table > 1,000,000 samples → press **Draw** | an honest refusal: the hint says the table exceeds the draw cap and points to the ops and sources |

If every row matches, reply "card SL-1 OK"; otherwise the row number + what you saw.

## Previous card — R208 (the small-window polish — the LAST software-side item) — the OVERALL-TEST style

Per the standing directive: the master self-test + one overall pass. R208 closes the R184 scan's last open row: the responsive small-window polish. The new informational audit `tools/wrap_audit.py` (NOT a static gate — width estimates are heuristics) found 14 estimated overflow rows; after excluding the 4 host-sized UserControls the real offenders were five windows. Two fix classes: (1) nine dense option rows → **WrapPanel** (the house pattern — the row flows horizontally when wide, wraps when narrow; nothing shrinks); (2) THREE long hint texts TRAPPED inside horizontal rows (the wrap trap: a TextBlock in a horizontal stack gets infinite width and never wraps — one pushed its row ~2100 px) pulled OUT to their own full-width wrapping lines. Final audit: **0 overflowing rows in 29 windows**. No code-behind change, no check change (suite stays 2376).

| # | Action | Expected |
|---|--------|----------|
| 1 | Close the exe → clean bin/obj → **Rebuild** → **Run self-test…** | `Failed: 0` → "green **2376/0**" (unchanged — a cosmetic round) |
| 2 | **Logic Analyzer** → drag the window to its MinWidth (960) | the source row (capture options) wraps to two lines instead of clipping; the lane-map hint sits on its OWN line and wraps |
| 3 | **Oscilloscope** → narrow to MinWidth (1024) → open the Capture options deck | the Mode row and the Trigger row wrap cleanly; the "Window = 10 × timebase…" hint and the Display hint wrap on their own lines |
| 4 | **Eye/Jitter** (the worst ratio: ~1014 px on a 720 px window) · **Digital Scope** · **Arb Wave Editor** → narrow each | every options row wraps; no control disappears off the right edge |

## Previous card — R207 (the automation epoch continues — the mask run-until campaign) — the OVERALL-TEST style

Per the standing directive: the master self-test + one overall pass. R207 couples the R197 one-shot spectrum-mask verdict to the R206 run-until policy (`Core/Automation/MaskRunCampaign`, mirror **13/13** in `tools/mirrors/`, first run): the policy DELEGATES to the R206 engine (never copied), and the campaign adds the production diagnostic — the RECURRING FIRST-FAIL FREQUENCY (ties resolve to the lowest) and the WORST RUN (the most failing bins, the earliest on a tie). Input consistency is refused loudly (a passing run carrying a first-fail, a failing run without one, a zero/negative fail count). UI: the mask panel's **Run until** row — each campaign run is one FRESH acquisition (the demo source draws a new noise seed per run — a production line samples fresh units; a loaded file is static and its verdicts repeat, stated); a mask edit stops the campaign. +8 checks.

| # | Action | Expected |
|---|--------|----------|
| 1 | Close the exe → clean bin/obj → **Rebuild** → **Run self-test…** | `Failed: 0` → "green **2376/0**" (8 new mask-campaign checks) |
| 2 | **FFT Analyzer** → **Demo signal** → mask `enable`, keep `900, 1100, nan, -20` (the 1 kHz pocket FAILS on the demo tone) → **Run until = Until N total fails** · N 3 · max 10 → **Campaign ▶** | the campaign loops ~3 fresh acquisitions (each with a slightly different noise floor) and stops: `run 3 · 0 pass · 3 fail · … · worst run … · first-fail recurs @ ~1 kHz (3 of 3 fails) — goal met: 3 failing runs.` |
| 3 | Edit the mask to a passing one (`0, 500, nan, -20` — below the demo band) → **Run until = Until 3 consecutive passes** → Campaign ▶ | stops at run 3 with the pass streak; the diagnostics stay silent (no fails) |
| 4 | While a longer campaign loops (max runs 20) → click **Stop ■** (or edit the mask text) | the loop stops between runs: `… — stopped by the operator.` (or the edit-stop); the R197 per-spectra stats line kept counting every acquisition |

## Previous card — R206 (the automation epoch opens — the run-until campaign) — the OVERALL-TEST style

Per the standing directive: the master self-test + one overall pass. R206 opens the automation epoch with the production-line RUN-UNTIL policy (`Core/Automation/RunUntil`, mirror **16/16** in `tools/mirrors/` before any C#): the SoundCheck "run until pass" face. The engine is PURE POLICY — it judges verdicts, it never owns an acquisition (the R197 honesty rule answered). Four modes, every parameter meaningful everywhere: PassCount / FailCount (total N) and ConsecutivePass / ConsecutiveFail (N in a row, reset by the opposite verdict), with the hard budget MaxRuns in every mode — the GOAL beats the BUDGET when both complete on the same run, and a verdict after the stop is refused (a late verdict would corrupt a finished campaign's stats). +8 checks.

| # | Action | Expected |
|---|--------|----------|
| 1 | Close the exe → clean bin/obj → **Rebuild** → **Run self-test…** | `Failed: 0` → "green **2368/0**" (8 new run-until checks) |
| 2 | **View** → **Test Sequences…** → the preloaded sine-check example → **Run until = Single run** → **Run ▶** | the classic one-shot path unchanged — one run, PASS |
| 3 | **Run until = Stop on the first FAIL** · max runs 10 → **Run ▶** | the button turns **Stop ■** · the campaign loops (the example passes every time — stop it with **Stop ■** after 2-3 runs) · status `run N · N pass · 0 fail · streak N pass · running — stopped by the operator.` |
| 4 | Edit the example's assert to fail (`limit: 1.0`) → **Run until = Until 2 consecutive passes** · N 2 · max runs 10 → Run | stops at once: `run 1 · 0 pass · 1 fail · streak 1 fail · stopped — goal met: 2 consecutive…`? no — the FAIL breaks the pass streak → the campaign runs to the budget: `budget reached: 10 runs — the goal unmet (best streak 0 of 2).` · restore the example after |

## Previous card — R205 (the B9 continuation — the PSK/APSK families) — the OVERALL-TEST style

Per the standing directive: the master self-test + one overall pass. R205 extends the modulation analyzer with the PSK and APSK families beside the R200 square-QAM engine (`Core/Signals/PskApskMath`, mirror **19/19** in `tools/mirrors/` before any C#): the same quality contract — unit average power, EVM rms referenced to 1.0, MER against the received power, Gray-label reference-aided BER, nearest-point decisions. M-PSK (2..32): the unit circle with a FULL cyclic Gray. APSK (16 = 4+12, 32 = 4+12+16): the DVB-S2-style rings, the ratio γ exact under the unit-power scaling, per-ring Gray labels with ONE seam on the 12-rings (stated — a 12-cycle is impossible in the 4-bit hypercube; the DVB bit table is a later epoch). THE ROUND'S OWN CATCH: five PIN bugs were caught by the mirror before any C# existed (float equality, a float-fragile tie construction — the ideal points carry 1-ulp trig residues —, a diagonal-not-adjacent flip, a wrong MER algebra, a hand-XOR slip); the engine never changed once. +14 checks.

| # | Action | Expected |
|---|--------|----------|
| 1 | Close the exe → clean bin/obj → **Rebuild** → **Run self-test…** | `Failed: 0` → "green **2360/0**" (14 new PSK/APSK checks) |
| 2 | **View** → **Modulation Analyzer…** → the **PSK / APSK (R205)** row → scheme = **QPSK (4)** · SNR 20 → **Compute PSK/APSK** | the four-point constellation with Gaussian clouds · `QPSK — EVM ≈ 9-10 % (≈ −20.3 dB) · MER ≈ 20 dB · BER 0 / 4000 bits` |
| 3 | scheme = **32-PSK** → Compute · then **16-APSK** (γ1 3.0) · then **32-APSK** (γ1 2.4 · γ2 3.2) | 32-PSK: the dense circle, EVM ≈ 10 %, BER > 0 at 20 dB (the 32-point circle is fragile) · 16-APSK: two rings (4 + 12) · 32-APSK: three rings (4 + 12 + 16) |
| 4 | After a PSK/APSK compute → **Save CSV…** | the CSV's `decided_label` column carries the PSK/APSK labels (the `_labels` fix — the QAM-label fallback no longer lies) |

## Previous card — R204 (the B6 tail's last piece — Rub & Buzz, the fault detector) — the OVERALL-TEST style

Per the standing directive: the master self-test + one overall pass. R204 closes the B6 electroacoustics tail with the production-line FAULT DETECTOR (`Core/Audio/RubAndBuzz`, mirror **20/20** in `tools/mirrors/` before any C#): the stepped sine (the R201 coherent lock-in, extended to the 24th harmonic), the metric = the HIGH-ORDER harmonic distortion — sqrt(Σ Hk², k ≥ 7)/H1 in dB. The demo DUTs: the BUZZ = a loose part (y = x + 10x⁷ — sin⁷ carries exactly H1/H3/H5/H7, the closed-form anchor), the CLEAN = the R201 healthy cubic (an honest zero), the RUB = deterministic LCG noise gated above 0.5 V (the coil scrape at high excursion). The steps whose 7th harmonic sits above the 24 kHz Nyquist read — (an honest absence). +15 checks.

| # | Action | Expected |
|---|--------|----------|
| 1 | Close the exe → clean bin/obj → **Rebuild** → **Run self-test…** | `Failed: 0` → "green **2346/0**" (15 new R&B checks) |
| 2 | **View** → **Audio Analyzer…** → scroll the tool stack to **RUB & BUZZ (R204)** → DUT = **Buzz — loose part** → **Run R&B** | the high-harmonic curve ≈ **−35.5 dB flat** to 3.4 kHz then stops · status `worst −35.5 dB re H1 @ 100 Hz · 19/21 drawn · the steps past 3.4 kHz read — (7·f above the 24 kHz Nyquist — an honest absence)` |
| 3 | DUT = **Clean woofer** → Run R&B | the honest zero: the curve at the lock-in floor (≈ −290 dB, below any real reading) · `worst … dB` far below −200 |
| 4 | DUT = **Rub — coil scrape** → Run R&B | a broadband high-harmonic floor ≈ **−48 dB** (the gated noise) — visibly different shape from the buzz's flat H7 line |

## Previous card — R203 (the B6 tail, part 2 — Thiele/Small + the honest-calibration convention) — the OVERALL-TEST style

Per the standing directive: the master self-test + one overall pass. R203 closes B6's tail with the free-air THIELE/SMALL identification (`Core/Signals/ThieleSmallMath`, mirror_r203 **20/20** before any C#): fs = argmax |Z|, Rmax, the sqrt(Re·Rmax) crossings f1/f2 (log-f interpolated), Qms = sqrt(r0)·fs/(f2−f1), Qes = Qms/(r0−1), Qts = Qms·Qes/(Qms+Qes). THE ROUND'S OWN CATCH: the resonance is written so the k=0 grid sample IS exact — at nu = 1 the x term IS the D denominator term, so |Z(fs)| = Re + Re·Qms/Qes BIT-FOR-BIT (the first mirror draft's hand-estimate of the low-frequency limit was also off by 10× — the pin moved only after the two independent float paths agreed). HONEST SCOPE: Re is a measurement input (a DC reading); Le = 0 (the classical method's domain); Vas needs a SECOND measurement (added mass / test box) — a stated later epoch, never a faked constant; the demo drivers are computed models per the R196 convention. +13 checks.

| # | Action | Expected |
|---|--------|----------|
| 1 | Close the exe → clean bin/obj → **Rebuild** → **Run self-test…** | `Failed: 0` → "green **2331/0**" (13 new T/S checks) |
| 2 | **View** → **Impedance / LCR Analyzer…** → the **THIELE-SMALL (R203)** panel → driver = **Classic midwoofer** → **Identify T/S** | `fs 47.300 Hz · Rmax 40.181 Ω · f1 30.678 Hz · f2 72.928 Hz` · `Qms 2.8500 · Qes 0.5200 · Qts 0.4398` + the honest-scope line (Vas = a second measurement) |
| 3 | driver = **Subwoofer** → Identify T/S | `fs 28.000 Hz … Qms 4.5000 · Qes 0.3800 · Qts 0.3504` |
| 4 | The window as a whole: the |Z|/phase charts and the impedance table still fit (the window grew 720 → 800 for the panel — nothing shrinks) | charts readable, table rows visible, the T/S readout wraps on two lines |

## Previous card — R202 (the B6 electroacoustics tail — STI + the honest-scope cut) — the OVERALL-TEST style

Per the standing directive: the master self-test + one overall pass. R202 opens B6's tail with the SPEECH TRANSMISSION INDEX — the classical IEC 60268-16 modulation method (`Core/Audio/SpeechIntelligibility`, mirror_r202 **13/13** before any C#): the MTF (7 octave bands × 14 modulation frequencies) in, snr_eff = 10·log10(m/(1−m)) per (band, mod), ti = (snr+15)/30 clipped to [0,1], the band index = the mean of 14, STI = the mean of 7. THE ROUND'S OWN HONESTY CATCH: the first draft carried band-level and masking-floor parameters that were validated-but-UNUSED (a no-op parameter is a lie) — cut from BOTH twins before any C# shipped; the masking model is a stated later epoch. +8 checks.

| # | Action | Expected |
|---|--------|----------|
| 1 | Close the exe → clean bin/obj → **Rebuild** → **Run self-test…** | `Failed: 0` → "green **2318/0**" (8 new STI checks) |
| 2 | **View** → **Audio Analyzer…** → the **SPEECH INTELLIGIBILITY (R202)** panel → channel = **Perfect channel** → **Compute STI** | `STI 1.000 — excellent   band indices (125 .. 8 kHz):   1 1 1 1 1 1 1   (perfect channel (m = 0.99) @ 7 bands × 14 mod freqs — …)` |
| 3 | channel = **Uniform SNR +6 dB** → Compute · then **0 dB** · then **−9 dB** | `STI 0.700 — good` (m = 0.7993; ti = (6+15)/30) · `STI 0.500 — fair` · `STI 0.200 — bad` — the ±15 dB dynamic range visible live |
| 4 | channel = **Dead channel** · then **One broken band (4 kHz dead)** | `STI 0.000 — bad` (clipped, never negative) · `STI 0.857 — excellent   band indices … 1 1 1 1 1 0.000 1` (the 4 kHz band dead, six of seven carry the speech) |

## Previous card — R201 (the B5 completion — the stepped-distortion campaign) — the OVERALL-TEST style

Per the standing directive: the master self-test + one overall pass. R201 closes B5's missing half — the STEPPED-SINE CAMPAIGN (THD vs frequency and vs level, the REW/ARTA suite): `Core/Audio/SteppedDistortion` (mirror_r201 **12/12** before any C# — the coherent LOCK-IN measurement, exact Fourier sums, no window, no FFT drift), the demo DUT (a memoryless cubic + a one-pole lowpass — both closed-form anchored), and the **DISTORTION SWEEP (R201)** panel in the Audio Analyzer with the campaign chart. +10 checks.

| # | Action | Expected |
|---|--------|----------|
| 1 | Close the exe → clean bin/obj → **Rebuild** → **Run self-test…** | `Failed: 0` → "green **2310/0**" (10 new campaign checks) |
| 2 | **View** → **Audio Analyzer — octave bands · A/C/Z…** → the **DISTORTION SWEEP (R201)** panel → campaign = **THD vs frequency** → **Run sweep** | The status reads `41 log steps · 100 Hz .. 20 kHz @ 1.0 V — 100 Hz → 0.5500 % · 1414 Hz → 0.4538 % · 5318 Hz → 0.3011 % · 20 kHz → — (no harmonic in band — every harmonic sits above the Nyquist rate, an honest absence)`; the chart's X axis reads in HERTZ (100, 1 k, 10 k — the LogDecade relabel) with Y "THD (%)"; the curve FALLS with frequency (the one-pole eats the harmonics) and the 20 kHz point is honestly ABSENT from the curve; wheel-zoom sticks, double-click fits |
| 3 | campaign = **THD vs level** → **Run sweep** | `10 steps @ 1 kHz · 0.1 V → 0.0241 % · 0.5 V → 0.1611 % · 1.0 V → 0.4922 %   (H2 ∝ A², H3 ∝ A³ — the memoryless laws; the demo DUT: y = x + 0.005x² + 0.02x³ through a one-pole 5 kHz)` — the curve rises superlinearly (the cubic wins); X "Level (V)" plain |
| 4 | **Save CSV…** | `Saved 41 rows → <path>` (or 10 in level mode) — the header `freq_hz,level_v,dc_v,h1_v,h2_v,h3_v,harmonics_measured,thd_percent`, the 20 kHz row reads `nan` in thd_percent, BOM, spreadsheet-clean |

## Previous card — R200 (the scan's B9 — the modulation analyzer) — the OVERALL-TEST style

Per ENF's directive (this round forward): the master self-test + ONE overall pass carry the verification; the deep per-section debugging comes later, separately. R200 delivers the scan's last big Tier-B domain — DIGITAL MODULATION ANALYSIS: `Core/Signals/ModulationMath` (mirror_r200 **17/17** before any C#, and the mirror caught three of its author's own pin errors first), the constellation scatter mode on the chart facade (the verified-API set: BasePointMarker.Fill/Stroke/StrokeThickness, IPointMarker.Width/Height — exact-word matches), and the new **Modulation** instrument (catalog 28): EVM/MER/BER (reference-aided, never blind — NaN without the known pattern), the CCDF power tail, the I/Q constellation, and the per-symbol error magnitude. +10 checks.

| # | Action | Expected |
|---|--------|----------|
| 1 | Close the exe → clean bin/obj → **Rebuild** → **Run self-test…** | `Failed: 0` → "green **2300/0**" (10 new modulation checks + the catalogue pin now 28) |
| 2 | **View** → **Modulation — EVM · MER · BER · CCDF…** → **Compute** (QPSK · 2000 symbols · SNR 20) | `EVM 13.748 % (-17.24 dB)   MER 17.31 dB   BER 0 / 4000 bits (none seen)   ·   2000 symbols @ SNR 20 dB (sigma 0.1)` — the constellation: an orange Gaussian cloud on each of the four cyan ideal points; the CCDF curve drops fast (P(>3 dB) = 0 at this SNR); the error-magnitude chart is noise around 0.14 |
| 3 | **order:** = **16-QAM** · **SNR dB:** = `25` → **Compute** · then **64-QAM** · `30` → **Compute** | 16-QAM: `EVM 7.731 % (-22.24 dB)   MER 22.32 dB   BER 0 / 8000 bits (none seen)` — 16 clouds on the ±1/±3 grid; CCDF(3 dB) ≈ 1.25 % (the higher order, the fatter tail). 64-QAM: `EVM 4.347 % (-27.24 dB)   MER 27.12 dB   BER 0 / 12000 bits (none seen)` — CCDF(3 dB) ≈ 5.9 %. Wheel-zoom the constellation into one ideal point; double-click fits |
| 4 | **Save CSV…** | `Saved 2000 rows → <path>` — the header `symbol_index,i,q,reference_label,decided_label`, BOM, spreadsheet-clean |

## Previous card — R199 (the chart epoch, wave 2 — every remaining chart)

Prereq: the R198 card green. Wave 2 finishes the epoch: EVERY remaining chart in the app gets titled axes + the mirror-pinned SI ticks, and every line chart that lived on `AutoRange="Always"` gets zoom-that-sticks + the scope's ZoomToolbar. Wired: the FFT Analyzer's spectrum (Hz/dB — its range management stays the window's own) and waveform (sticky) · the Measurement Suite's wave + trend (the trend's Y axis follows the metric: Period (s) / Frequency (Hz) / Duty) · Dashboard (honest "Sample/Level" — its channels are index-spaced) · PowerProfiler (s/A) · MixedSignal (s/V) · ArbWaveEditor + SignalLab previews (s/amplitude) · the heatmap facade gained `SetAxisTicks` (Scalogram, Eye/Jitter, Spectrogram, and the scope's own spectrogram panel). Pure wiring — no new engine checks (suite stays 2290).

| # | Action | Expected |
|---|--------|----------|
| 1 | Close the exe → clean bin/obj → **Rebuild** → **Run self-test…** | `Failed: 0` → "green **2290/0**" (unchanged — wiring only) |
| 2 | **FFT Analyzer** → **Demo signal** → **Analyze** | The window OPENS cleanly (R199a fixed the open-time null-reference: the waveform chart is ctor-made, its wiring now sits after its creation); the SPECTRUM chart: X titled "Frequency (Hz)" with SI ticks (`5 k`, `10 k`, `15 k`, `20 k`), Y "Level (dB)"; the WAVEFORM chart below: X "Time (s)" (`1 m`, `2 m`…), Y "Amplitude"; wheel-zoom on the WAVEFORM now sticks (double-click fits) |
| 3 | **Measurement Suite** → **Capture (demo)** | The charts are TALL now (R199a: the wave row was a fixed 150 px — it takes 2 shares of the window with a 200 px floor; the trend 170 px); wave: "Time (s)"/"Voltage (V)" SI ticks + the toolbar top-right; **Metric:** = `period` → the trend's Y axis retitles to "Period (s)" with SI ticks (`1 m`, `1.333 m`); `frequency` → "Frequency (Hz)"; `duty` → "Duty (fraction)"; both charts carry the toolbar and sticky zoom |
| 4 | **Dashboard** / **Power Profiler** / **Mixed Signal** | Dashboard: "Sample"/"Level" (the honest index axes); PowerProfiler: "Time (s)"/"Current (A)"; MixedSignal: "Time (s)"/"Voltage (V)" — all SI-ticked, toolbar top-right, zoom sticks |
| 5 | **Scalogram** → **Demo chirp** → **Analyze** · **Eye & Jitter** → **Build** · **Spectrogram** | The heatmaps' ticks read in SI now (time `5 m` s, frequency `5 k` Hz; the Scalogram's Y stays plain — it is scale ROWS); titles unchanged (they were already honest) |

## Previous card — R198 (the chart epoch, wave 1 — units on every axis + zoom that sticks)

Prereq: none. ENF's joint-round verdict on the scan-harvest windows: the charts were barely controllable, the axes carried NO units, near-zero values printed a bare "0", and the FRA/impedance X axes showed the raw log10 decades ("2..4"). Wave 1 fixes the four line-chart analysis windows at the root: `Core/Units/EngineeringFormat` (mirror_r198.py 34/34 before any C# — SI prefixes p..T, honest exponent fallback beyond, trimmed decimals), the Charting `EngineeringLabelProvider` (Si / Plain / **LogDecade** — the tick raises 10^log10(f) then formats in SI, so the Bode X axis reads **100 Hz .. 10 kHz** with zero data change), titled axes, `AutoStickyZoom` (the XAML default `AutoRange="Always"` fought every wheel zoom — the zoom sprang back; now the first user input owns the view, double-click fits again), and the scope's ZoomToolbar overlaid on every chart. Wave 2 (Scalogram heatmap, Eye/Jitter, the trend, Dashboard, remaining windows) follows.

| # | Action | Expected |
|---|--------|----------|
| 1 | Close the exe → clean bin/obj → **Rebuild** → menu **Tools** → **Run self-test…** | `Failed: 0` → reply "green **2290/0**" (8 new checks — the engineering formatter) |
| 2 | **View** → **Filter Designer — windowed FIR · RBJ biquads…** → **Compute response** | The X axis is TITLED "Frequency (Hz)" with SI ticks (`0`, `5 k`, `10 k`, `15 k`, `20 k`); the Y axis "Magnitude (dB)" plain ticks; **mouse-wheel zoom now STICKS** (zoom into the cutoff — it stays), **double-click = fit again**; the scope's navigation toolbar sits top-right (pan ◀ ▶, zoom − ＋, **fit**); narrow the window — the design row WRAPS to a second line instead of clipping |
| 3 | Zoom deep into the −6 dB corner (wheel) → drag with the left button (rubber band) → press **fit** | The rubber band zooms a box; fit restores the full sweep; nothing springs back mid-gesture |
| 4 | **View** → **Correlation — cross-corr · coherence · cepstrum…** → **Compute** (all three views) | Cross-correlation: X "Lag (samples)" plain, Y "Correlation (normalized)"; Coherence: X "Frequency (Hz)" SI ticks (`5 k`, `10 k`…), Y "Coherence"; Cepstrum: X "Quefrency (samples)". The toolbar rides the chart; wheel zoom sticks; every Compute refits |
| 5 | **View** → **FRA / Bode — gain · phase…** → **Run sweep** | BOTH X axes now read in HERTZ — `100`, `1 k`, `10 k` under the title "Frequency (Hz)" (the LogDecade relabel) — NOT the old bare `2..4` decades (supersedes the R191 card's step-3 wording); Y "Gain (dB)" / "Phase (deg)"; zoom sticks; toolbars on both charts |
| 6 | **View** → **Impedance — \|Z\| · phase · LCR…** → **Run sweep** | Same: X reads `100`, `1 k`, `10 k` Hz; Y "\|Z\| (dBΩ)" / "Phase (deg)"; the resonance dip stays findable under zoom (supersedes the R196 card's log10 wording) |

## Previous card — R197 (batch 7 — Tier B: the spectrum mask + the room-acoustics metrics)

Prereq: none — everything is demo-driven. Batch 7: B3 the spectrum mask on the analyzer (the R119 semantics one domain over — frequency segments, dB bounds, the R194 sigma-quality run stats) + B6 the Schroeder room-acoustics metrics (RT60/EDT/D/C50/D/C80 off impulse responses). 7 new engine checks; mirror_r197.py ran 7/7 before any C# existed (two in-round lessons: the judged-count arithmetic and the truncated-exponential last-sample cliff that fakes a −35 dB crossing).

| # | Action | Expected |
|---|--------|----------|
| 1 | Close the exe → clean bin/obj → **Rebuild** → menu **Tools** → **Run self-test…** | `Failed: 0` → reply "green **2282/0**" (7 new checks — 3 mask + 4 acoustics) |
| 2 | **View** menu → **FFT Analyzer — spectrum…** → **Demo signal** → **Analyze** → the **SPECTRUM MASK** panel (default segments `900, 1100, nan, -20`) → tick **enable** | the verdict previews IMMEDIATELY off the last spectrum (no re-acquisition): `FAIL — 270 in-mask bins · 3 fail · first @ 999 · 32,496 outside (not judged)` — the 1 kHz tone's peak group pierces the −20 dB ceiling; the stats line stays `no spectra judged yet` (a preview NEVER counts) → press **Analyze** again → the stats read `spectra: 1 judged · 1 fail · rate 100.0 % · sigma 0.0 % · 3-sigma upper 100.0 %` — the campaign counts acquisitions, not UI interactions |
| 3 | Segments → `0, 500, nan, -20` | the preview flips instantly to `PASS — 683 in-mask bins · 0 fail · 32,086 outside (not judged)` — the tone now sits OUTSIDE the segment (counted, never judged) — and the stats restart: `no spectra judged yet` → **Analyze** → `spectra: 1 judged · 0 fail · rate 0.0 % · sigma 0.0 % · 3-sigma upper 100.0 % (the rule of three — zero seen, no more than this)` |
| 4 | Segments → `0, 1000, nan, -20`, then a second line `900, 2000, nan, -20` | the finished two-line mask reads `INVALID — Mask segments must not overlap: segment 1 starts before segment 0 ends (touching is allowed).` (the intermediate keystrokes flash their own parse refusals) — nothing crashes, and **Analyze** is a no-op for the mask (the invalid mask is skipped, the analysis itself still runs) |
| 5 | **View** menu → **Audio Analyzer — octave bands · A/C/Z…** → the **ROOM ACOUSTICS (R197)** panel → **impulse response:** = **Exponential decay τ = 50 ms** → **Compute acoustics** | `RT60 (T30) 0.3454 s · EDT 0.3454 s · D50 86.47 % · C50 8.05 dB · D80 95.92 % · C80 13.72 dB   (exponential τ = 50 ms @ 48 kS/s — an unreached fitting range reads —, an honest absence)` — the closed-form anchors: RT60 = 3·ln(10)·τ, D50 = 1−e⁻² |
| 6 | **impulse response:** = **Delta at 2.1 ms (direct only)** → **Compute acoustics** | `RT60 (T30) 5.21 µs · EDT 0.0125 s · D50 100 % · C50 ∞ dB · D80 100 % · C80 ∞ dB   (delta at 2.1 ms @ 48 kS/s — an unreached fitting range reads —, an honest absence)` — all energy is the direct sound: D = 100 %, C = ∞ (zero late energy, an honest infinity); the T30/EDT ride the single-sample cliff (µs-scale, never a hidden "0 s") |
| 7 | **impulse response:** = **Flat box — 100 samples** → **Compute acoustics** | `RT60 (T30) — · EDT 0.0113 s · D50 100 % · C50 ∞ dB · D80 100 % · C80 ∞ dB   (flat box, 100 samples @ 48 kS/s — an unreached fitting range reads —, an honest absence)` — the curve bottoms at −20 dB, so T30 is the HONEST ABSENCE (—, it never reaches −35 dB); EDT = 6·90/fs = 11.25 ms exactly |

## Previous card — R196 (batch 6 — Tier B: impedance/LCR + the Morlet scalogram + the I²C/SPI builders)

Prereq: none — everything is demo-driven. Batch 6: B2 the impedance/LCR view (computed R/L/C models — a real measurement needs a real reference resistor, stated), B4 the Morlet scalogram (the CWT view beside the STFT), B7 the I²C/SPI packet builders (the PatternOut loop the scan asked for; the round trips are pinned in the self-tests). 14 new engine checks; mirror_r196.py ran 16/16 before any C# existed.

| # | Action | Expected |
|---|--------|----------|
| 1 | Close the exe → clean bin/obj → **Rebuild** → menu **Tools** → **Run self-test…** | `Failed: 0` → reply "green **2275/0**" (14 new checks — 4 impedance + 5 CWT + 5 packets) |
| 2 | **View** menu → **Impedance — \|Z\| · phase · LCR…** → **Run sweep** (DUT = Series RLC) | 41 rows, 100 Hz .. 20 kHz log; the status line reads `41 log steps · 100 Hz .. 20 kHz · the series RLC (10 Ω · 1 mH · 1 µF) — resonance f0 = 1/(2π√(LC)) = 5032.921 Hz, \|Z\|min = exactly R = 10 Ω`; row 0 reads `100 · 1590.9525 · -89.6400 · 10 · -1590.9211 · 1.0006 µF`; row 30 (the dip, f = 5318.296) reads `\|Z\| 10.5915 · 19.2385°`; the \|Z\| chart dips to a minimum then rises, the phase chart swings −90° → +90° |
| 3 | **DUT:** = **Resistor 100 Ω** → **Run sweep** | Every row `\|Z\| 100 · 0.0000° · R 100 · X 0 · —`; both charts flat lines (a resistor has no frequency) |
| 4 | **DUT:** = **Inductor 1 mH**, then **Capacitor 1 µF** | The L: phase exactly `+90.0000°` at EVERY row, \|Z\| rising 20 dB/decade; the C: phase exactly `−90.0000°`, \|Z\| falling — the pure reactances |
| 5 | **Save CSV…** | 41 rows + the header `freq_hz,z_mag_ohm,phase_deg,r_ohm,x_ohm,ls_h,cs_f` (UTF-8 BOM, spreadsheet-clean) |
| 6 | **View** menu → **Scalogram — Morlet CWT…** → **Demo chirp** → **Analyze** | The measure line reads `scales 24 = 6 octaves · a = 4·2^(m/voices)  \|  map 212.9 Hz (row 0, coarsest a=215.27) .. 11459.2 Hz (row 23, finest a=4)  \|  duration 0.341 s …`; the heatmap's bright ridge sweeps UP the rows (≈row 5 at the start = 500 Hz → ≈row 21 at the end = 8 kHz) — the chirp's time-frequency law |
| 7 | **octaves:** = `9` → **Analyze** | `Analysis failed: The octaves must sit between 1 and 8.` — nothing crashes; restore `6` |
| 8 | **View** menu → **Pattern Out — 16-lane digital output…** → the I²C row (default `A0 12 34`) → **Frame as I²C** | The status reads `loaded the I2C framing of 'A0 12 34' (590 words, SCL = D0 · SDA = D1, ACK slots driven low — decode it back with the Logic Analyzer)`; the lane preview shows D0/D1 (SCL square waves, SDA the data) |
| 9 | **Frame as SPI** (default `DE AD`) | `loaded the SPI framing of 'DE AD' (360 words, SCLK = D0 · MOSI = D1 · CS = D2, mode 0 — decode it back with the Logic Analyzer)` — D2 drops low for the frame, exactly CS |
| 10 | I²C box = `A0 ZZ` → **Frame as I²C** | `'ZZ' is not a hex byte (00..FF).` — nothing crashes |

## Previous card — R195 (batch 5 — the Tier-B depth trio: distortion suite + jitter split + rainflow)

Prereq: none — everything is demo-driven. Batch 5 opens the scan's Tier B: B5 the audio distortion suite (THD+N/SINAD, SFDR, twin-tone IMD — riding the R194 preset row), B1 the spectral jitter decomposition (RJ/PJ — riding the Eye & Jitter TIE), B8 the rainflow fatigue count (the four-point extraction, ASTM E1049 family). 10 new engine checks (4 distortion + 3 jitter + 3 rainflow); mirror_r195.py ran 12/12 before any C# existed — and caught a real algorithm bug in its own rainflow twin (the middle-pair deletion) before any C# was written.

| # | Action | Expected |
|---|--------|----------|
| 1 | Close the exe → clean bin/obj → **Rebuild** → menu **Tools** → **Run self-test…** | `Failed: 0` → reply "green **2261/0**" (10 new checks — 4 distortion + 3 jitter + 3 rainflow) |
| 2 | **View** menu → **FFT Analyzer — spectrum…** → **Demo signal** → **Analyze** → **Preset:** = **"THD+N / SINAD"** → **Run** | `THD+N   5.6403 % · -25.0 dB · SINAD +25.0 dB · f0 1.0k (every non-fundamental bin above DC is the noise+distortion)` — the demo's raw FFT bins (N=65,536, Hann; ±0.1 dB if the native engine is ticked) |
| 3 | **Preset:** = **"SFDR — spur-free range"** → **Run** | `SFDR   25.4 dB · carrier 1.0k · spur 3.0k` — the largest non-fundamental bin is the demo's own 3 kHz tone |
| 4 | **Preset:** = **"IMD — twin-tone"** → **Run** | `IMD   f1 1.0k · f2 3.0k · 3 in-band products · IMD 1.9962 % · -34.0 dB` — HONEST NOTE: the demo is not an IMD stimulus; its 2 kHz tone sits exactly at f2−f1, so the reading demonstrates the arithmetic (drive a real two-tone capture for a meaningful IMD) |
| 5 | **Preset:** = **"SNR — signal vs floor"** → **Run** | The R194 line still reads `SNR   signal +83.7 dB · floor -17.7 dB · SNR +101.4 dB` — the three new presets changed nothing beneath (the same re/im, the same row) |
| 6 | **View** menu → **Eye & Jitter — NRZ eye · TIE…** → **Build** | The stats block gains a FOURTH line: `jitter split   RJ x ns      PJ y ns @ z kHz      TJ rms w ns  (the spectral split; DDJ rides unseparated - needs pattern context)` — RJ/PJ/TJ in ns, the PJ spur's frequency named; a lone-tone TIE would read RJ ≈ 0 |
| 7 | In **jitter %**, type `0` → **Build** | The split line's RJ drops toward 0 (the demo's jitter IS the random part) and TJ ≈ PJ-dominated… or stays honest — whatever the PRBS's actual split is, the line always satisfies TJ = √(RJ²+PJ²) |
| 8 | **View** menu → **Measurement Suite — histograms · thresholds · logging…** → **Capture (demo)** | The new **Rainflow (R195)** panel (bottom) reads: `cycles   19 full + 2 half = 20 equivalent · max range 1 · 41 reversals` then `top ranges   1 @ mean 0.5 (×1) · …` (the five largest — all the trapezoid's full-height cycles) then the scope note `the count only — no S-N curve, no damage integral (bring your own Basquin/Miner math).` |
| 9 | In **Samples**, type `1184` → **Capture (demo)** | 1184 = 21 exact periods → `cycles   21 full + 1 half = 21.5 equivalent · 44 reversals` — ONE half fewer than step 8: the capture ends in phase with its start, so the residue loses a half (the count follows the capture, cycle for cycle) |

## Previous card — R194 (batch 4 of the scan harvest — the spectrum presets + the mask library)

Prereq: none — everything is demo-driven. Batch 4 of ENF's directive: A9 the one-keystroke spectral presets (IP3 / SNR / the −3 dB width) + A10 the parametric mask library with the sigma-quality run statistics. 8 new engine checks (4 presets + 4 mask); mirror_r194.py ran 9/9 before any C# existed, and the mask tests ride the REAL R119 WaveformMask engine.

| # | Action | Expected |
|---|--------|----------|
| 1 | Close the exe → clean bin/obj → **Rebuild** → menu **Tools** → **Run self-test…** | `Failed: 0` → reply "green **2251/0**" (8 new checks — 4 spectrum presets + 4 mask library) |
| 2 | **View** menu → **FFT Analyzer — spectrum…** → **Demo signal** → **Analyze** → in MEASUREMENTS, **Preset:** = **"IP3 — two-tone"** → **Run** | `Refused — IP3 needs the IM3 products inside the measurement band (2f1-f2 or 2f2-f1 lands outside).` — the demo's two strongest tones (1 kHz + 3 kHz) sit too far apart for a 2f1−f2 product; the refusal is the honest answer, nothing crashes |
| 3 | **Preset:** = **"SNR — signal vs floor"** → **Run** | `SNR   signal +83.7 dB · floor -17.7 dB · SNR +101.4 dB` — the demo's raw FFT bins (N=65,536, Hann; ±0.1 dB if the native engine is ticked) |
| 4 | **Preset:** = **"−3 dB width — occupied band"** → **Run** | `-3 dB   width 1.5 Hz · center 1.0k` — the Hann main lobe around the 1 kHz tone: 2 bins × 0.732 Hz, center 1.000 kHz |
| 5 | **View** menu → **Oscilloscope — analog CH1..CH4…** → CH1: Shape **Sine**, Frequency `1000`, Amplitude `0.8` → mode **Triggered** → s/div slider → `1 ms/div` → **Run** | The live triggered sine (windows start at the rising zero crossing — the phase the library's references assume) |
| 6 | **WAVEFORM MASK** panel → **Library:** = **sine** (freq `1000` · cycles `3` · amp `0.8` · tol `5` · segments `16` — the defaults) → **Build** | The segments box fills with 48 rows `start, end, min, max` — row 1 `0, 62.5u, -0.04, 0.346…`, row 5 `250u, 312.5u, 0.699…, 0.84` (the TRUE analytic peak + the 5% tolerance, never a sampled miss); the status line reads `48 segment(s) … waiting for the next triggered window`; **enable** ticks itself and the envelope overlay draws on the chart |
| 7 | Watch a few triggered windows | The status flips green `PASS — N in-mask samples` (the demo IS the reference sine); the run-stats line below it reads `run: N windows · 0 fail · rate 0.000 % · sigma 0.000 % · 3-sigma upper … % (the rule of three — zero seen, no more than this)` |
| 8 | CH1 Amplitude → `0.9` → watch a few windows | The status flips red `FAIL — … of … samples out of mask`; the run-stats line now counts them: `run: N windows · M fail · rate … % · sigma … % · 3-sigma upper … %` (the binomial sigma quality — the Keysight-style metric, growing honest with N) |
| 9 | Amplitude back to `0.8` → **Library:** = **square** → **Build** → CH1 Shape **Square** | The segments box now holds only the LEVEL zones (`100u, 400u, 0.72, 0.88`-style rows — the ±10% pockets, 6 rows for 3 cycles) and the status appends `· the edge gaps are never judged (samples there are counted, not failed).`; the square demo PASSES — its edges live in the gaps, exactly the industry's edge exclusion |
| 10 | **Library:** = **sine** → **cycles:** = `0` → **Build** | `INVALID — The mask needs at least one cycle.` — nothing crashes, the previous segments stay |
| 11 | **tol:** = `-1` → **Build** | `INVALID — The mask tolerance must not be negative.` |

## Previous card — R193 (batch 3 of the scan harvest — filter design + WAV + correlation)

Prereq: none — everything is demo-driven. Batch 3 of ENF's directive: A6 user FIR/IIR filter design + A7 the WAV container + A8 correlation/coherence/cepstrum. 15 new engine checks (6 filter + 5 correlation + 4 WAV); mirror_r193.py ran 14/14 before any C# existed.

| # | Action | Expected |
|---|--------|----------|
| 1 | Close the exe → clean bin/obj → **Rebuild** → menu **Tools** → **Run self-test…** | `Failed: 0` → reply "green **2243/0**" (15 new checks) |
| 2 | **View** menu → **Filter Designer — windowed FIR · RBJ biquads…** → **Compute response** | The window opens with FIR low-pass · fs 48000 · cutoff 6000 · 101 taps · hamming preset; the |H| chart draws a low-pass shelf; the anchors line reads `taps 101 (sum 1)` · `DC 0 dB` · `fc -6.021 dB` · `Nyquist < -40 dB`; the formula line reads `MATH box: fir(CH1, 6000, 101, 2)` |
| 3 | **design:** = **IIR biquad low-pass** → cutoff `1000` → Q `0.7071` → **Compute response** | The biquad shelf: the anchors read the b0..a2 coefficients and `fc -3.010 dB` (the Butterworth corner); the formula line reads `MATH box: bq(CH1, 0, 1000, 0.7071)` |
| 4 | **design:** = **FIR high-pass** → **Compute response** | `DC -inf dB` · the Nyquist at full gain (the spectral inversion); the formula reads `firhp(CH1, ...)` |
| 5 | **cutoff:** = `30000` (≥ fs/2) → **Compute response** | `Design failed: The cutoff must sit strictly between 0 and the Nyquist rate (half the sample rate).` — nothing crashes |
| 6 | **Oscilloscope** → run a demo → **Export…** → file type **WAV float32, normalized** → save | The status line reads `Exported N channel(s) → ....wav (WAV, normalized to the largest |V|)`; the file opens in any audio player (48 kHz, N channels, full scale = the capture's largest |V|) |
| 7 | **View** menu → **Correlation — cross-corr · coherence · cepstrum…** → **Compute** | The echo pair's cross-correlation; the stats line reads `peak quefrency`-era text per the view — for cross-correlation on the DEFAULT echo pair a broad peak around lag 0 |
| 8 | **source pair:** = **Delayed copy — lag 17** → **Compute** | The correlation function peaks at `lag 17` with `value 1` (POSITIVE = b lags a — the MeasurementMath convention) |
| 9 | **view:** = **Cepstrum** → **source pair:** back to **Echo pair** → **Compute** | `peak quefrency 40` — the echo's quefrency, the cepstrum's classic use |
| 10 | **view:** = **Coherence** → **source pair:** = **Tone 1875 Hz + 1% noise** → **Compute** | Coherence ≈ 1 at 1875 Hz, low elsewhere; the stats line names the mean over 257 bins |
| 11 | **Save CSV…** (either window) | The CSV carries the computed curve (the response sweep or the correlation/coherence/cepstrum table) and opens clean in a spreadsheet (UTF-8 BOM) |

## Previous card — R192 (batch 2 of the scan harvest — CAN FD + the DMM face + the disk logger)

Prereq: none — everything is demo-driven. Batch 2 of ENF's directive: A3 CAN FD from lanes + A4 the always-on DMM + A5 the CSV logger. 17 new engine checks (8 CAN FD + 5 DMM + 4 logger); mirror_r192.py ran 17/17 before any C# existed, and the CRC-17 arithmetic carries the CANalyzer-verified anchor (ID 0x5AA, 8×0xFF, BRS on → CRC17 0x6BD over 98 stuffed bits + the count field).

| # | Action | Expected |
|---|--------|----------|
| 1 | Close the exe → clean bin/obj → **Rebuild** → menu **Tools** → **Run self-test…** | `Failed: 0` → reply "green **2228/0**" (17 new checks — 8 CAN FD + 5 DMM + 4 logger) |
| 2 | **View** menu → **Logic Analyzer — 16 lanes…** → **Source:** = **"CAN FD demo (BRS 125k→500k, 12 bytes, D0)"** → **Capture** | The capture lands and the decoder combo flips to **"CAN FD"** on its own; the options panel shows **arb:** `125000` + **data:** `500000` (the two-rate panel — the serial baud box stays collapsed); the lane strip shows the frame visibly CHANGE DENSITY at the BRS hop (8-sample arb bits → 2-sample data bits) |
| 3 | Press **Decode** | EXACTLY one row: `CAN FD 0x123 std · 12 data bytes (00 00 00 00 FF FF FF FF 55 AA 00 FF) · BRS 125k→500k · ESI error-active · stuff 14 · CRC17 OK · ACK` — and an amber `CANFD` band on D0 spanning the frame (SOF to the last EOF bit) |
| 4 | Options panel, **data:** = `fast` → **Decode** | `Decode: CAN FD option 'databitrate' must be a positive whole number, got 'fast'.` — nothing crashes |
| 5 | Options panel, **arb:** = `500000`, **data:** = `125000` → **Decode** | `Decode: CAN FD data bit rate 125000 must be at least the arbitration bit rate 500000.` |
| 6 | Restore `125000`/`500000` → **Source:** = **"CAN demo (frame 0x123, 8 bytes, D0)"** → **Capture** → **Decode** | The FD decoder refuses the CLASSIC frame honestly: `CAN FD decoder: the FDF bit is dominant - a classic CAN frame, decode it with the CAN decoder` (an ERR band, no invented row) |
| 7 | Close the Logic Analyzer → **View** menu → **Oscilloscope — 4CH…** → run the demo sine (CH1) → move the A/B cursors over a few cycles | The **DMM + LOGGER** panel (below STATISTICS): the channel combo defaults **CH1**, the gate line names the A/B span, and the meter reads Vdc `2.5000` · Vac `0.7071` · Vrms `2.5981` · Vpp ≈ `2.0000` · f ≈ the demo frequency · edges + rate (the true AC RMS — never the sine-assumption Vpp/(2√2)) |
| 8 | **channel:** = a channel with no window (or collapse the gate to nothing) | The meter reads `—` honestly (no window in the gate = no invented reading) |
| 9 | DMM panel: pick a log path with **...** → **cap MB:** `10` → **Start** | The button flips to **Stop**, the status line counts up `logging — N rows, X KiB in <path>` at one row per second |
| 10 | Wait ~5 s → **Stop** | The status reads `stopped — N rows in 1 file (<path>)`; the CSV on disk opens clean in a spreadsheet: header `timestamp_utc,vdc,vac,vrms,vpp,freq,edges` + one row per second, every timestamp UTC `...Z` (UTF-8 BOM) |
| 11 | **Start** again → close the Oscilloscope window with the logger RUNNING | Nothing hangs; the file on disk ends cleanly on a row boundary (the per-row flush — a logger never loses its tail) |

## Previous card — R191 (batch 1 of the scan harvest — FRA/Bode + the measurement trend)

Prereq: none — both windows are demo-driven. ENF's batching directive: the Tier-A harvest lands in multi-item batches, each followed by this joint manual test. Batch 1 = the #1 gap (FRA/Bode) + the trend (A2 narrowed: the histograms were already R168's). 13 new engine checks; mirror_r191.py ran 12/12 before any C# existed.

| # | Action | Expected |
|---|--------|----------|
| 1 | Close the exe → clean bin/obj → **Rebuild** → menu **Tools** → **Run self-test…** | `Failed: 0` → reply "green **2211/0**" (13 new checks — 7 FRA + 6 trend) |
| 2 | **View** menu → **FRA / Bode — gain · phase…** | The window opens: **DUT:** combo = "RC low-pass (fc = 1 kHz)", **Run sweep** + **Save CSV…**, the two empty charts "Gain (dB) vs log10(f)" / "Phase (deg) vs log10(f)", the Bode table area reading "no sweep yet", the hint line names build R191 |
| 3 | Press **Run sweep** | The Bode table fills with EXACTLY: `100 Hz −0.043 / −5.621` · `200 Hz −0.170 / −11.131` · `500 Hz −0.969 / −26.117` · `1 kHz −3.010 / −44.105` · `2 kHz −6.988 / −61.644` · `5 kHz −14.141 / −74.214` · `10 kHz −20.007 / −75.337` (gain dB / phase deg — the honest golden is the digital one-pole's z-response; the textbook analog corner −3.01/−45 sits within 0.001 dB / 1° of the 1 kHz row). Gain chart: flat then −20 dB/decade; phase chart: 0° rolling toward −90°; both x-axes run 2..4 (log10 of 100 Hz..10 kHz) |
| 4 | **DUT:** = **Attenuator ×0.5** → **Run sweep** | Every row reads `−6.021 dB / 0.000°`; both charts are flat lines |
| 5 | **DUT:** = **Gain ×2** → **Run sweep** | Every row reads `+6.021 dB / 0.000°` |
| 6 | **DUT:** = **Inverter ×−2.5** → **Run sweep** | Every row reads `+7.959 dB` and a phase of exactly `±180.000°` (the boundary angle — either sign is the same angle; the wrap convention is (−180, +180]) |
| 7 | **DUT:** back to **RC low-pass** → **Run sweep** → **Save CSV…** | The CSV carries the header `freq_hz,gain_db,phase_deg` + 7 data rows and opens clean in a spreadsheet (UTF-8 BOM) |
| 8 | **View** menu → **Measurement Suite — histograms · thresholds · logging…** → **Capture (demo)** | The R168 demo as before: the trapezoid train, 19 complete cycles — plus the new **"Measurement trend (R191)"** panel under the histograms |
| 9 | Trend panel, **Metric:** = `period` | The trend chart alternates TWO levels (the 48/64-sample periods); the stats line reads `period · 19 cycles · min 0.001 · max 0.001333 · mean 0.001158 · σ 0.000166` — no "skipped" (every cycle carries a period; the skip/holes path is engine-pinned headless) |
| 10 | **Metric:** = `frequency` | Two levels again — the reciprocals: `min 750 · max 1000` |
| 11 | **Metric:** = `duty` | Two plateau levels `0.791667 / 0.84375` — the duty differs between the short and long cycles (38/48 vs 54/64 samples above mid) |
| 12 | **Save trend CSV…** | The CSV carries the header `cycle_index,period` + 19 rows (the original cycle indices 0..18 with their values); spreadsheet-clean (BOM) |

## Previous card — R190 (the small debt ledger, closed — the filter channel + the mask panel and its log ride the session)

Prereq: the Oscilloscope window. Three debts from the R187 scan's ledger, all closed: the filter preset picks its channel, the mask panel persists in sessions, and the mask event log rides the session (10 new engine checks; the live feed stays in-memory by design — CSV export unchanged).

| # | Action | Expected |
|---|--------|----------|
| 1 | Close the exe → clean bin/obj → **Rebuild** → menu **Tools** → **Run self-test…** | `Failed: 0` → reply "green **2198/0**" (10 new checks — the session-config round-trip of the mask event log) |
| 2 | In the **MATH & STATS** panel, **Filter:** row → channel combo = **"CH2"**, preset = **"Low-pass"**, parameter = `1000` → press **"Preset →"** | The math box reads `lp(CH2, 1000)` — the channel follows the combo (the R185 hardcoded CH1 is gone) |
| 3 | **WAVEFORM MASK** panel → tick **"enable"**, in the segments box type `0, 800u, -0.1, 0.1`, tick **"Log event"** → run until a FAIL lands | The feed under **"Save log CSV…"** shows a `FAIL n/m out first @ … s, … V → log` row — the mask cannot hold the default amplitude |
| 4 | Press **"Save session…"** → save anywhere | The status line confirms the session saved |
| 5 | Untick **"enable"**, press **"Clear"** (the log empties) → press **"Open session…"** → pick the file from step 4 | The panel returns EXACTLY: **"enable"** back on, the segments text, the channel, the action ticks — and the FAIL row is back in the feed (the log rode the session) |
| 6 | Check the **Filter:** row | The channel combo still reads **"CH2"** and the preset **"Low-pass"** — the composer state rode the session too |
| 7 | Press **"Save log CSV…"** | The CSV still exports (the share-out path is unchanged by the session persistence) |

## Previous card — R189 (the decoder exotic tail, wave 2 — DMX512 + JTAG)

Prereq: the Logic Analyzer window. The decoder family is now 15; two new demo sources. The engines are machine-verified headless (14 new checks; the mirror ran 18/18 before any C# existed, and caught its own fixture lessons on the way: the enter edge shifts no bit, the exit edge shifts the last one).

| # | Action | Expected |
|---|--------|----------|
| 1 | Close the exe → clean bin/obj → **Rebuild** → menu **Tools** → **Run self-test…** | `Failed: 0` → reply "green **2188/0**" (14 new checks — the DMX512 + JTAG engines) |
| 2 | Workbench → **Logic Analyzer** → Source = **"DMX512 demo (SC + 8-slot chase, D0)"** → **Capture** | The decoder pre-selects **DMX512** and the **"baud:"** box reads `250000`; lane D0 shows the ~100 µs break, the short MAB, then the 8N2 bytes |
| 3 | Press **Decode** | 9 rows: `SC 0x00 · 8 slots`, then `slot 1 = 255` and `slot 2 = 0` … `slot 8 = 0` — the chase pixel; the frame's band on the lane carries the same frame text |
| 4 | In the **"baud:"** box type `abc` → **Decode** | The hint line refuses loudly: "Decode: The baud rate must be a positive number." |
| 5 | Set **"baud:"** back to `250000` → **Decode** | The 9 rows decode again — the refusal cost nothing |
| 6 | Source = **"JTAG demo (IR 0x02, then a 32-bit DR, TCK D0)"** → **Capture** | The decoder pre-selects **JTAG**; lanes D0..D3 carry TCK/TMS/TDI/TDO at a 125 kHz clock |
| 7 | Press **Decode** | 3 rows: `resynced after 5 clock(s) of unknown state`, `IR shift: 8 bits, TDI 0x02 · TDO 0xFF`, `DR shift: 32 bits, TDI 0xFFFFFFFF · TDO 0x149511C3` — the IDCODE instruction reading the arm-marker device ID; the TMS lane is annotated `IR 0x02` and `DR 0xFFFFFFFF` |

## Previous card — R188 (the decoder exotic tail, wave 1 — PS/2 + NEC-IR)

Prereq: the Logic Analyzer window. Two new decoders (the family is now 13), two new demo sources. The engines are machine-verified headless (15 new checks; the mirror caught a real design bug before any C# existed: a NEC repeat's space merges with the idle on a real line).

| # | Action | Expected |
|---|--------|----------|
| 1 | Close the exe → clean bin/obj → **Rebuild** → menu **Tools** → **Run self-test…** | `Failed: 0` → reply "green **2174/0**" (15 new checks — the PS/2 + NEC-IR engines) |
| 2 | Workbench → **Logic Analyzer** → Source = **"PS/2 demo ('ENF' make codes, CLK D0 · DAT D1)"** → **Capture** | The decoder pre-selects **PS/2**; lanes D0/D1 show the 10 kHz clock and the data stream |
| 3 | Press **Decode** | 3 rows: `0x24 · 36`, `0x31 · 49`, `0x21 · 33` — the 'E' 'N' 'F' make codes of scancode set 2, odd parity true (no flags) |
| 4 | Source = **"NEC-IR demo (button + repeats + extended, D0)"** → **Capture** | The decoder pre-selects **NEC-IR**; lane D0 shows the 9 ms leaders and the pulse-distance bits |
| 5 | Press **Decode** | 4 rows: `addr 0x04 · cmd 0x08`, `repeat`, `repeat`, `addr 0xFF · cmd 0x09 · inverse mismatch (extended address?)` — the last one flags the extended address honestly |
| 6 | In the **"tolerance %:"** box type `abc` → **Decode** | The hint line refuses loudly: "Decode: The tolerance must be a percent in (0, 50]." |
| 7 | Set **"tolerance %:"** back to `25` → **Decode** | The 4 rows decode again — the refusal cost nothing |

## Previous card — R186 (the mask actions — on FAIL it can stop, save and log)

Prereq: the Workbench. The mask verdict engine is R119/R123's; R186 wires the RESPONSE: three opt-in on-fail actions (Stop run / Save capture / Log event) + an in-app event log (CSV-exportable). The engines are machine-verified headless (12 new checks).

| # | Action | Expected |
|---|--------|----------|
| 1 | Close the exe → clean bin/obj → **Rebuild** → menu **Tools** → **Run self-test…** | `Failed: 0` → reply "green **2159/0**" (12 new checks — the mask actions) |
| 2 | Open the **Oscilloscope** → channel CH1: Shape "Sine", frequency `1000000`, amplitude `1` → mode "Rolling (free run)" → click **Run** | The live sine trace; the **Run** button now reads "Stop" |
| 3 | Open the **WAVEFORM MASK — pass/fail (E3.1)** panel → tick **"enable"** → set the segments text to `-1, 1, -4.0, 4.0` | The mask status line reads "PASS — N in-mask samples" in green (the ±1 V sine fits the ±4 V pocket) |
| 4 | In the new **On fail:** row tick all three: **"Stop run"**, **"Save capture"**, **"Log event"** | Nothing fires — the current window still PASSes; the feed below still reads "no mask events yet" |
| 5 | Edit the segments text to `-1, 1, -0.001, 0.001` | Within a moment, all three at once: (a) the status line reads "FAIL — N of N in-mask samples OUT" in red; (b) the run STOPS BY ITSELF and the **Run** button reads "Run" again; (c) the hint line reads "Mask FAIL — the run stopped (the on-fail action).  Capture: …\mask-fails\maskfail-….enfcap"; (d) the feed shows ONE new line ending in "→ stop, save, log → maskfail-….enfcap" |
| 6 | Open the folder named in the hint (`%APPDATA%\ENF\OcsFFT\mask-fails`) | A `maskfail-….enfcap` file is there (the failing window's raw samples — reopen it later with "Open .enfcap…" if you like) |
| 7 | Click **"Save log CSV…"** → save the file → open it in a text editor | The header row `index,timestamp_utc,fail_count,judged,first_failure_s,first_failure_v,actions,saved_file` and one data row whose actions column reads `stop+save+log` and whose last column is the `maskfail-….enfcap` file name |
| 8 | Click **"Clear"** | The feed reads "no mask events yet" again; the CSV you saved in step 7 is untouched on disk |
| 9 | Untick **"Stop run"** and **"Save capture"** (leave **"Log event"** ticked) → click **Run** (the impossible mask from step 5 is still active) | The run KEEPS RUNNING this time, and the feed gains EXACTLY ONE new line ending in "→ log" — a continuous FAIL does not re-fire (the anti-spam edge) |
| 10 | While it still runs, edit the segments back to `-1, 1, -4.0, 4.0`, wait for the green PASS, then edit back to `-1, 1, -0.001, 0.001` | A SECOND new feed line appears — the PASS reset the edge, so the next FAIL is a new episode |

## Previous card — R185 (the DSP filters, wired — the formula language + the presets)

Prereq: the Workbench. R100 built the filter kernels; R185 makes them REACHABLE: they are now callable inside the math formula (`lp(CH1, 1000)`, nested `lp(hp(CH1, 100), 5000)`, envelopes `envmax/envmin`), plus a preset row that composes the text for you. The expansion engine is machine-verified headless (10 new checks).

| # | Action | Expected |
|---|--------|----------|
| 1 | Close the exe → clean bin/obj → **Rebuild** → menu **Tools** → **Run self-test…** | `Failed: 0` → reply "green **2147/0**" (10 new checks — the filter formula language) |
| 2 | Open the **Oscilloscope** → channel CH1: Shape "Sine", frequency `5000`, amplitude `1` → click **Single** | The sine trace on CH1 |
| 3 | Find the **MATH** panel → in the new **Filter:** row select **"Low-pass"**, parameter box `500` → click **Preset →** | The formula box fills with `lp(CH1, 500)`; math line 5 draws a MUCH smaller sine (~10× attenuation: a 5 kHz sine through a 500 Hz one-pole) — the filter visibly bites |
| 4 | Filter: **"High-pass"**, parameter `500` → **Preset →** | Formula `hp(CH1, 500)`; line 5 is now ~FULL SIZE (5 kHz passes a 500 Hz high-pass almost untouched) |
| 5 | Filter: **"Moving avg"**, parameter `16` → **Preset →** | Formula `movavg(CH1, 16)`; line 5 hugs the sine (a light smoothing on a pure sine) |
| 6 | Filter: **"Envelope max"**, parameter `32` → **Preset →** | Formula `envmax(CH1, 32)`; line 5 rides the TOP of the sine like a ceiling; **"Envelope min"** mirrors it as a floor |
| 7 | In the formula box, hand-edit the text to `lp(hp(CH1, 100), 5000)` → click **Apply** | The nested cascade evaluates (innermost first) — no error, a valid trace |
| 8 | Hand-edit to `lp(CH9, 100)` → **Apply** | The honest refusal in the status line: "'CH9' is not a loaded channel" |
| 9 | Hand-edit to `lp(CH1, 20000)` → **Apply** | The kernel's own refusal: the cutoff must stay below Nyquist (fs/2) |
| 10 | Hand-edit to `movavg(CH1, 2.5)` → **Apply** | The window refusal: a whole number >= 1 |

## Previous card — R183 (S8 — the Eye & Jitter analyzer: NRZ eye · TIE)

Prereq: the Workbench. The engines (PRBS demo generator, eye histogram, TIE clock fit) are machine-verified headless (8 new checks); this card verifies the window.

| # | Action | Expected |
|---|--------|----------|
| 1 | Close the exe → clean bin/obj → **Rebuild** → menu **Tools** → **Run self-test…** | `Failed: 0` → reply "green **2137/0**" (7 new checks — the eye/TIE engines) |
| 2 | Menu **View** → **Eye & Jitter — NRZ eye · TIE…** | The new analyzer window: Source **Demo PRBS**, Bit rate 1000000 Hz, Threshold 0, Jitter 2 %UI, Slew 4 %UI |
| 3 | Click **Build** | A classic NRZ eye renders as a heatmap: one unit interval on the X axis (0..1 µs), voltage on Y — the eye opens in the middle, crossings smear at both ends |
| 4 | Read the stats box under the chart | Three lines: eye height (~1.0 V) + eye width (~90 % UI) · TIE edges (~10,000) + TIE rms (~2 %UI ≈ 2 ns) + p-p · placed samples count |
| 5 | Change **Jitter (demo)** to `10` → **Build** | The eye's horizontal opening visibly SHRINKS (crossings smear more) and TIE rms grows to ~10 %UI; the height stays ~unchanged |
| 6 | Change **Jitter** back to `2`, **Slew (demo)** to `20` → **Build** | Now the eye's slanted edges get shallower — the HEIGHT shrinks (the ramps eat the vertical opening), the width barely changes |
| 7 | Set **Bit rate** to `2000000` (2 MHz) → **Build** | Still a clean eye (the demo regenerates at the new rate; the X axis now spans 0..0.5 µs) |
| 8 | **Source:** "Open .enfcap…" → **Open…** → pick any captured waveform → set its bit rate → **Build** | The eye/TIE build over the loaded capture (or an honest refusal message if the bit rate is implausible for the rate) |
| 9 | Set **Bit rate** to `0` → **Build** | The honest refusal: "Bit rate must be > 0." — nothing renders |

## Previous card — R182b (S7 — the video trigger, now watchable: the PAL demo source + the On-mode fix)

Prereq: the Workbench. The R182a card's gap ("nothing to see without hardware") is closed: channel shape **"PAL video (demo)"** generates an endless PAL-style composite field, and the Line-box bug (stayed grey after selecting "Line") is fixed.

| # | Action | Expected |
|---|--------|----------|
| 1 | Close the exe → clean bin/obj → **Rebuild** → menu **Tools** → **Run self-test…** | `Failed: 0` → reply "green **2130/0**" (4 new checks — the demo composite source, incl. the trigger-lock integration) |
| 2 | Open the **Oscilloscope** → channel CH1's **Shape** combo (currently "Sine") → select **"PAL video (demo)"** | The item appears at the bottom of the shape list, below "Device stream" |
| 3 | Set the sample-rate combo (top deck, currently "2.5 MS/s") to **"25 MS/s"** | — |
| 4 | Trigger **Type:** "Video" → **On:** "All lines" → click **Run** | The waveform shows a repeating composite field: sync tips down to -0.3 V, colour bursts, banded brightness ramps — and the trigger LOCKS at line rate (the trace is stable, not rolling) |
| 5 | Stop → **On:** "Line" | **The Line box turns white/enabled** (the R182b fix — it used to stay grey) — type `5` |
| 6 | Click **Run** again | The trace re-locks on the 5th line of each field period (a visibly different anchor point than All-lines) |
| 7 | **On:** "Line", **Line:** `0` → **Single** | No run; the hint bar shows a parse error naming "video line" |
| 8 | **Standard:** "NTSC", **Line:** `263` → **Single** → then **Line:** `314` → **Single** | 263 accepted (waits for trigger); 314 refused with the same parse error |

## Previous card — R182 (S7 — the video trigger: PAL/NTSC line sync)

Prereq: the Workbench. The machine side (full synthetic PAL/NTSC fields with colour burst and ±2% jitter) is machine-verified headless (11 new checks); this card verifies the UI wiring and the honest refusals.

| # | Action | Expected |
|---|--------|----------|
| 1 | Close the exe → clean bin/obj → **Rebuild** → menu **Tools** → **Run self-test…** | `Failed: 0` → reply "green **2126/0**" (10 new checks — the video trigger) |
| 2 | Open the **Oscilloscope** → find the trigger **Type** combo (second row of the trigger deck, currently showing "Edge") → click it | A 12th entry **"Video"** at the bottom of the list, below "A→N×B (events)" |
| 3 | Select **"Video"** | A new options row appears: **Standard:** [PAL], **On:** [All lines], a **Line** number box (greyed out), **Slice:** [-0.18] V. The Level/Edge/Coupling controls of the Edge family are hidden |
| 4 | In **On:** select **"Line"** | The **Line** box becomes enabled (white); type `5` |
| 5 | Set **Line** to `0` → click **Single** | The run does NOT start; the hint bar shows a parse error naming "video line" |
| 6 | Set **Standard:** to **NTSC**, **Line** to `263` → click **Single** | No parse error (263 = the NTSC maximum) — it starts and waits for a trigger |
| 7 | Set **Line** to `314` (still NTSC) → click **Single** | The honest refusal again (the NTSC maximum is 263) |
| 8 | With any video setting, run on a NON-video source (the sine/square demo) | The trigger honestly WAITS — it never fires on a non-video waveform (no false locks) |
| 9 | (If you have a composite-video source or a generator that makes one) **Standard:** PAL, **On:** All lines, **Slice:** -0.18 → Run | Locks at line rate; **On:** Line with 5 → only the 5th line of each field |

## Previous card — R181 (the free-SKU polish — multi-monitor finished + the keyboard map)

Prereq: the Workbench, ideally a second monitor (items 2-4 degrade gracefully without one). The Tier-1 queue's closing round.

| # | Action | Expected |
|---|--------|----------|
| 1 | Close the exe → clean bin/obj → **Rebuild** → Tools → Run self-test… | `Failed: 0` → reply "green **2116/0**" (10 new checks — the multi-monitor containment math) |
| 2 | Oscilloscope → detach the waveform (⤢ top-left of the chart) → move/resize the floating window (to the second monitor if present) → close the app → reopen | The waveform window comes back FLOATING at the same place/size (`scope/waveform` in layout.json); dock it back (✕) → close + reopen → it stays docked |
| 3 | With the waveform floating, switch the display mode to **Persistence** | The waveform REDOCKS automatically (hint: "Persistence mode uses the main window — the waveform docked back") — never a blanked floating window |
| 4 | Logic Analyzer → Capture → detach the lanes (⤢) → move the floating window → close + reopen the app | The lane window comes back floating at the same place (`la/lanes`); decoding/jumping still work while it floats |
| 5 | LA: click an empty area of the window (no box focused) → press **Space**, then **D** after a capture, then **F** | Space = Capture, D = Decode, F = focuses the pattern search (Enter cycles the matches) — each announced in the hint bar |
| 6 | LA: click into the **baud box**, type `115 200` (with spaces) | The Space keys TYPE SPACES — no capture fires (the text-entry guard: a focused box owns its keys); click away, then Space captures |
| 7 | Console → press **F1** (or Help → Keyboard map…) | The keyboard map window — every shortcut the app ships, grouped per surface |

## Previous card — R180 (the micro-closures — LA session · trigger coupling · layout persistence)

Prereq: the Workbench. Three honest gaps from the R176 scan closed in one round; the engines are machine-verified headless (24 new checks), the card verifies the UI flow.

| # | Action | Expected |
|---|--------|----------|
| 1 | Close the exe → clean bin/obj → **Rebuild** → Tools → Run self-test… | `Failed: 0` → reply "green **2106/0**" (24 new checks: 11 trigger-coupling — the four rules + one-engine stream/array + the refusals; 7 LA session — round trip, layout bytes, checksum/magic/count refusals; 6 dock layout — round trip + lenience + save refusals) |
| 2 | Logic Analyzer → Source **UART demo** → depth 10,000 → **Capture** → **Decode** → **Save session…** | Hint: "Session saved — … (10,000 samples, the capture + the decoder setup)" |
| 3 | **Clear** → the lanes empty → **Open session…** → pick the .enfla | The lanes, the per-lane stats AND the decoder setup come back (hint: "Session loaded — … the decoder setup restored. Decode runs on demand."); pressing **Decode** reproduces the same rows |
| 4 | Open the .enfla in a hex editor → flip one payload byte → **Open session…** | A loud "Cannot open the session: The .enfla session is corrupt: payload checksum mismatch — file is damaged" — nothing half-loaded |
| 5 | Oscilloscope → load a capture file (or Single) → Trigger **Edge**, Coupling **Noise rej**, band 0.05 → the trigger-aligned view | The alignment rides the armed-hysteresis edge (hair crossings near the level never fire); switch to **HF rej** width 2 — narrow glitches never move the alignment |
| 6 | Trigger **Edge**, Coupling **AC** → **Run** (live) | The honest refusal: "AC trigger coupling needs the whole capture's mean — file replay only" — the run does not start (a live stream cannot know the mean; the FILE path applies it) |
| 7 | FFT Analyzer → detach the waveform chart (⤢) → move/resize the floating window → close the app → reopen | The waveform window comes back FLOATING at the same place/size (layout.json); dock it back (✕) → close + reopen → it stays docked |

## Previous card — R179 (E4.7 the console tail — XMODEM C4 + expect-macros C3)

Prereq: the serial console (a COM port). The XMODEM engines and the macro layer are machine-verified headless (25 new checks); the card verifies the UI flow against a REAL counterpart — a null-modem pair to another PC running any terminal with XMODEM (Tera Term, ExtraPuTTY, minicom+sx…), or a bootloader/STM32 flasher that speaks XMODEM.

| # | Action | Expected |
|---|--------|----------|
| 1 | Close the exe → clean bin/obj → **Rebuild** → Tools → Run self-test… | `Failed: 0` → reply "green **2082/0**" (25 new checks: 15 XMODEM — the CRC maths, the packets, both state machines; 10 expect-macros — the substitution grammar, the capture flow, the text asserts) |
| 2 | Connect the console to the counterpart port → note the **XMODEM** group in the send panel | **Send file…** and **Receive file…** buttons sit after the checksum combo |
| 3 | On the counterpart start an XMODEM **receive** (CRC mode) → here press **Send file…** → pick a ~1 KB file | The terminal shows `— XMODEM send started: <name> —` then `— XMODEM done: N block(s), <len> bytes, CRC —`; the status text reads `XMODEM ✓ N block(s) · <len> B · CRC`; the counterpart's file is byte-identical (last block padded with 0x1A to 128 — classic XMODEM) |
| 4 | On the counterpart start an XMODEM **send** → here press **Receive file…** → pick a save path | `— XMODEM receive started… —` … `— XMODEM done —`; the saved file is byte-identical up to the 0x1A padding of the last block |
| 5 | Press **Send file…** → immediately press **✕** | Status `XMODEM ✕ cancelled` within a second (CAN CAN on the wire — cooperative, no freeze); the input/buttons re-enable |
| 6 | With NOTHING answering on the wire: **Send file…** → wait ~10 s | Status `XMODEM ✕ timeout` (the receiver never started — 10 attempts, C x3 then NAK x7) |
| 7 | A YAML sequence: `- expect: {contains: ENF, capture: idn}` → `- send: {text: SET:DEV {idn}}` → `- assert: {text: idn, contains: ENF}` → Run (console connected) | The expect row's detail reads `captured '…' as idn`; the send carries the substituted text; the text assert compares the captured value — pass |
| 8 | During any transfer: try the send input and the right-side command buttons | Both disabled (the transfer owns the wire); they re-enable when it ends |

## Previous card — R178 (E3.7 the Script Lab — C# automation over SCPI)

Prereq: the Workbench. The Script Lab drives the oscilloscope through the same SCPI engine the console speaks; scripts are C# 5 (the in-box compiler — no string interpolation, no ?. operator).

| # | Action | Expected |
|---|--------|----------|
| 1 | Close the exe → clean bin/obj → **Rebuild** → Tools → Run self-test… | `Failed: 0` → reply "green **2057/0**" (9 new checks: the skeleton, the error format, the blank script, the round trip, the USER-line compile errors, the runtime error, the cancellation, the sleep slicing, the engine integration — the seven REAL compiles add ~2-4 s to the run) |
| 2 | Workbench → **Script Lab — C# automation…** | The window opens with the example script loaded; the output pane says "Script Lab ready…"; the scope window appears behind it |
| 3 | Press **Run ▶** | Output: `hello from the script`, `identity: ENF,…`, `VDC(CH1) = <number or 9.91E+307>`, `done`; the status line reads `OK · x.x s`; the UI stays responsive throughout |
| 4 | Edit the script: change `app.Sleep(500);` to `app.Sleep(5000);` → **Run ▶** → press **Stop ■** while it sleeps | Status `cancelled`, `[cancelled]` in the output, the run ends within ~100 ms (the cooperative flag cancels at the next api call — no freeze, no abort) |
| 5 | Delete a semicolon (any line) → **Run ▶** | `[compile]` + the error list with YOUR line and column numbers (e.g. `line 6 col 1: CS1002: ; expected`); status `compile error` |
| 6 | Replace the script with `throw new System.Exception("boom");` → **Run ▶** | `[error] System.Exception: boom`; status `runtime error` |
| 7 | Press **Example** | The starter script reloads; **Open…/Save As…** round-trip a .cs file |

## Previous card — R177 (E4.7 decoder wave 2 — I²S + Manchester + SMBus)

Prereq: the Logic Analyzer window. Three new decoders (the decoder family is now 13), three new demo sources, and the I²C decode is UNCHANGED by the shared-engine refactor (the regression check pins it).

| # | Action | Expected |
|---|--------|----------|
| 1 | Close the exe → clean bin/obj → **Rebuild** → Tools → Run self-test… | `Failed: 0` → reply "green **2048/0**" (19 new checks: the I2S words/delay-both-ways/padding/partial/refusals, the Manchester round-trip/spans/Thomas inversion/runs/resync/refusals, the SMBus PEC goldens/vocabulary/Host-Notify+ARA/reserved names, the I2cBytes refactor regression, the wave-2 fuzz) |
| 2 | Workbench → Logic Analyzer → Source = **I²S demo (stereo words, SCK D0 · WS D1 · SD D2)** → depth 10,000 → **Capture** | The decoder pre-selects **I2S** (format I2S (Philips), word bits 16); lanes D0/D1/D2 show the clock/word-select/data streams |
| 3 | Press **Decode** | 4 rows: `L 0x1234 · 4660`, `R 0x5678 · 22136`, `L 0xABC · 2748`, `R 0xDEF · 3567` — the partial lead word is honestly absent |
| 4 | Format → **Left-justified** → **Decode** | Every word shifts one bit and the channels swap (`R 0x91A · 2330`, …) — the one-clock delay and the LJ polarity are both real |
| 5 | Source = **Manchester demo ('ENF' on D0, 100 kbit/s)** → Capture → **Decode** | 3 rows `0x45 'E'` / `0x4E 'N'` / `0x46 'F'` (kind byte — the UART row shape) |
| 6 | Convention → **G.E. Thomas** → **Decode** | `0xBA` / `0xB1` / `0xB9` — every byte complemented (the two conventions differ only by polarity) |
| 7 | Source = **SMBus demo (Write Byte + Read Word with PEC)** → Capture → **Decode** | 2 rows: `Write Byte 0x50 cmd 0x01 data 0x2A · PEC ok` and `Read Word 0x50 cmd 0x07 = 0x0242 (578) · PEC ok` (the PEC toggle is pre-checked by the demo) |
| 8 | Uncheck **verify PEC** → **Decode** | `Write Word 0x50 cmd 0x01 = 0x8B2A (35626)` — the trailing PEC byte stays DATA when PEC is off (never a guessed PEC) |
| 9 | Decoder → **I2C** on the same SMBus capture → **Decode** | The byte-level view (0x50 W · ACK, 0x01 · ACK, …) — unchanged by the R177 refactor (the one-truth rule: same bytes, two views) |

## Previous card — R175 (E4.7 the C-row closure — the send/expect wire steps)

Prereq: the Test Sequences window (workbench). The wire steps need a CONNECTED serial console; without one they Error honestly — that honesty is itself testable.

| # | Action | Expected |
|---|--------|----------|
| 1 | Close the exe → clean bin/obj → **Rebuild** → Tools → Run self-test… | `Failed: 0` → reply "green **2029/0**" (12 new checks: the payload composition incl. the CRC-16/MODBUS pin, the runner semantics, the no-wire honesty, stop-on-fail, the mixed document, the refusals) |
| 2 | Load the example → **Run ▶** (no console connected) | The known example still runs green (regression); the commented wire lines stay comments |
| 3 | Paste the two-line wire doc `steps:\n  - send: {text: "*IDN?"}\n  - expect: {contains: "ENF"}` → Run | Both rows **Error** with `no wire — connect the serial console first` (the honest no-wire, never a silent skip) |
| 4 | Connect the console (to a real or loopback device) → Run the same doc | send **Pass** (`sent '*IDN?\\n'`), expect waits up to 1000 ms: Pass (`got '…'`) or Fail (`timeout after 1000 ms waiting for 'ENF'`) — the app stays responsive while it waits |
| 5 | `send: {text: "*IDN?", checksum: crc16, terminator: crlf}` → Run | The detail shows the full frame `*IDN? 3F1E\\r\\n` (checksum over the text, hex after a space, THEN the terminator) |
| 6 | A bad doc: `send: {text: X, checksum: md5}` or `expect: {contains: Y, timeout_ms: 50}` → Run | `INVALID — …` at load time (never a silent misparse) |
| 6b | A QUOTED doc: `send: {text: "*IDN?"}` → Run | `INVALID — quoted scalars are not supported by the YAML subset…` (the quotes would ride the wire as content — refused loudly, R175c) |
| 7 | (With a device that answers) a mixed doc: acquire → measure → assert → send → expect → Run | The simulated ATE loop and the wire steps in ONE sequence, one results table |

## Previous card — R174 (E4.7 the F-row closure — average hold + marker-to-center)

Prereq: the FFT Analyzer window, a signal running (the demo sine), Analysis on. The two F-row remainders close the spectrum gap list: F1's marker-to-center and F2's explicit average.

| # | Action | Expected |
|---|--------|----------|
| 1 | Close the exe → clean bin/obj → **Rebuild** → Tools → Run self-test… | `Failed: 0` → reply "green **2017/0**" (5 new checks: the average-hold goldens) |
| 2 | Markers: **Peak** (places M1) → **→ center** | The chart pans so M1 sits at the CENTRE of the X axis, the zoom span kept, clamped to [0, fs/2]; the hint says "Centered on M1 (…)" |
| 3 | No markers at all → **→ center** | The hint "No marker to center - place one first (Peak / arrows)." (no crash, no pan) |
| 4 | Zoom in (mouse wheel), then **→ center** | The pan keeps the ZOOMED span (only the centre moves) |
| 5 | Hold combo → **Average hold (dB trace)** → let several analyses run on a varying signal | Chart line 3 shows the running per-bin mean (noise averages DOWN toward the floor, the carrier stays); after a block-length change the hint says "Average hold restarted - the block length changed" |
| 6 | Compare with **CISPR average detector** (two entries below) | Both work; they are DIFFERENT animals (the trace mean vs the one-pole EMC detector) - the combo order says it: the three holds together, then the two detectors |

## Previous card — R173 (E4.7 search-and-mark + the zone toggle — the adoption trilogy closes)

Prereq: the Oscilloscope window, idle. The search tool + the zone qualification live in the TRIGGER tab, under the Proof group. The proof signal (R172) doubles as the search fixture — the marks must land exactly where the pinned golden table says.

| # | Action | Expected |
|---|--------|----------|
| 1 | Close the exe → clean bin/obj → **Rebuild** → Tools → Run self-test… | `Failed: 0` → reply "green **2012/0**" (view-layer round — the count is unchanged) |
| 2 | **Proof: Load signal** → family **Edge**, level 5, Rising → **Search: Mark all** | 8 ▲ marks at exactly 11/60/89/170/200/220/240/260 ms (the R172 edge golden) + the status line "Search: 8 fire(s) of 'edge' marked on the shown window." |
| 3 | Family **Glitch**, ≤ 0.01 → Mark all | 8 ▲ marks (61/176/210/220/230/240/250/260 ms — the either-polarity golden) |
| 4 | Tick **zone-qualify**, Must enter, Zone 0 .. 0.03 s, 8 .. 12 V → Mark all (Edge @5) | **7 marks, 1 vetoed** — the runt fire at 170 ms has no ≥8 V sample in its 30 ms zone (the zone row enabled itself with the tick) |
| 5 | Zone condition → **Must stay out** (same zone) → Mark all | **1 mark, 7 vetoed** — only the runt fire's zone is untouched |
| 6 | **Clear marks** | The ▲ marks gone (the A/B cursors, if on, restored) |
| 7 | Zone 0.005 .. 0.001 (end before start) → Mark all | The guard message from the Core engine (no crash, no marks) |
| 8 | (Optional, needs a >4 M-sample .enfcap) open it → the decimated full view → Mark all | Refused with the honest hint (the decimated view is not searchable — Go-to-sample or the aligned view first) |
| 9 | Zone on + values → close the scope window → reopen | The zone check, condition and all four bounds restored |

## Previous card — R172 (E4.7 the trigger proof pack — the comparison data)

Prereq: the Oscilloscope window, idle (not running). The proof pack is the evaluation harness ENF asked for: a designed reference waveform whose every family's fire positions are KNOWN (mirror-computed, pinned in Core) - no hardware needed.

| # | Action | Expected |
|---|--------|----------|
| 1 | Close the exe → clean bin/obj → **Rebuild** → Tools → Run self-test… | `Failed: 0` → reply "green **2012/0**" (15 new runtime checks: the waveform spec, the 13 pinned family cases, the chunk-continuity) |
| 2 | TRIGGER tab → **Proof: Load signal** | The chart shows the 300 ms reference (1 kS/s): quiet start, a 31 ms pulse, a 1-sample glitch, the slow 20 ms rise/fall, the 6 ms runt at 6 V, a 24 ms quiet stretch, the 10/10/10/20 ms pulse train; the status line names the spec |
| 3 | **Proof: Run check** | `PROOF PASS — 13/13 families fired at exactly the pinned samples` (green) + the CURRENT family's fires marked ▲ on the chart + the family note in the status text |
| 4 | Family **Edge**, level 5, Rising → Run check | 8 ▲ marks (at 11/60/89/170/200/220/240/260 ms) |
| 5 | Family **Glitch**, ≤ 0.01 → Run check | 8 ▲ marks - including the LOW 10 ms half-pulses of the train (the R152 engine judges either polarity, documented) |
| 6 | Family **Timeout**, Idle ≥ 0.02 → Run check | 5 ▲ marks INSIDE the quiet stretches (at 31/81/109/160/196 ms) |
| 7 | Family **Rise time**, Lower 3 / Upper 8? — no: keep 3/7, Between 0..0.005 → Run check | 6 ▲ marks (the fast rise completes at 12, the instant glitch at 60, the four train rises at 200/220/240/260) |
| 8 | Family **Runt**, Lower = Upper (invalid) → Run check | The 13-case verdict still PASSes; the family note says `not marked: …` (the guard, no crash) |
| 9 | Any family → edit the trigger boxes → Run check again | The ▲ marks follow the new settings instantly (the same factory path as live acquisition) |

## Previous card — R171 (E4.7 the trigger catalog — the unified engine reaches the scope UI)

Prereq: the Oscilloscope window, CH1 = the default demo square (~1 kHz), mode **Triggered**. Every step: pick the family in the Trigger combo, set the boxes, press **Single** (one window) or **Run** (streaming), read the status line (it names the family + channel).

| # | Action | Expected |
|---|--------|----------|
| 1 | Close the exe → clean bin/obj → **Rebuild** → Tools → Run self-test… | `Failed: 0` → reply "green **1997/0**" (view-layer round — the count is unchanged) |
| 2 | Family **Edge**, level 0, Rising, Single | The classic path unchanged — one window centred on a rising edge (regression) |
| 3 | Family **Pulse width**, cond `in range`, 0.0002..0.0008, Single | The REWIRED family: fires on the 500 µs half-pulses (closing edge) — same behaviour as before the rewire |
| 4 | Family **Window** (enter/exit) and **Runt** (needs a runt-ish signal — use CH1 square + offset so peaks stay under the upper level) | Both still work; Runt now REQUIRES Lower < Upper strictly (a clear message refuses otherwise) |
| 5 | Family **Glitch**: Positive, ≤ 0.001 s, Single | NEW: fires at every high pulse's closing edge (each is 500 µs ≤ 1 ms) |
| 6 | Family **Timeout**: Idle ≥ 0.0004 s, Single | NEW: fires at the completion point of every quiet stretch (400 µs ≤ 500 µs gaps) |
| 7 | Family **Nth edge**: Rising, N = 2, Run | NEW: windows stream in at every 2nd rising edge — half the edge rate |
| 8 | Family **Rise time**: Lower 0.2 / Upper 0.8, Between 0..0.0005, Single | NEW: the square's instant rise (width 0) is inside the inclusive bounds → fires |
| 9 | Family **A→B (time)**: A = 0 Rising, B = 0 Falling, Window empty, Run | NEW: fires at every falling edge that follows a rising edge (the whole square period) |
| 10 | Family **A→N×B (events)**: N = 2, A Rising @0, B Falling @0, Run | NEW: every 2nd falling edge after an arm |
| 11 | On any unified family set **Holdoff** 0.02, Run | Windows arrive at most every 20 ms (suppressed events are lost, not queued) |
| 12 | Set Glitch + values → close the scope window → reopen it | The family and every box restored (the new trig.* settings keys) |

## Previous card — R170 (E4.7 the S1 completion — rise/fall-time + delay-by-events)

| # | Action | Expected |
|---|--------|----------|
| 1 | Close the exe → clean bin/obj → **Rebuild** → Tools → Run self-test… | `Failed: 0` → reply "green **1997/0**" (16 new checks: the rise/fall search goldens incl. the instant-jump width-0 pin and the gate-cut honesty, the complement, the stream fires at the COMPLETING samples, holdoff suppression + boundary, chunk-continuity, the risefall guards, the delay-by-events goldens: N=2, the re-arm reset, N=1 = edge-then-edge, holdoff, same-sample A+B, the guards) |
| 2 | (Core-only round — no new window; the two families extend the R152/R153 rule engine the scope trigger UI will adopt) | The self-test section "The S1 completion" runs between the pattern-output and power sections |

## Previous card — R169c (E4.7 the pattern output — the instant preview)

| # | Action | Expected |
|---|--------|----------|
| 1 | Close the exe → clean bin/obj → **Rebuild** → Tools → Run self-test… | `Failed: 0` → reply "green **1981/0**" (unchanged — R169a/b/c are view-layer) |
| 2 | View menu → **Pattern Out — 16-lane digital output…** | The window opens with SPACED rows and short labels (Hex words · Serial text · Word rate) — nothing cramped or overlapping; hover a label/box for its ToolTip |
| 3 | THE INSTANT PREVIEW: type `0001 0002 0004 0008` in the hex box → press **Enter** | The chart DRAWS the pattern IMMEDIATELY (one full pass, no Run needed): D0..D3 step 1→2→4→8; the status explains "bit k of each word = lane Dk" |
| 4 | Change the hex to `FFFF 0000` → **Enter** | The chart reacts instantly: all 16 lanes toggle together — every hex edit now has a visible answer |
| 5 | **Walking one 16** then **Counter 16** | Each quick fill previews instantly (the rotating single line; the 16-step count D0..D3) |
| 6 | Serial text `ENF` → **Enter** → **Run** | The UART wire previews on load, then streams; the status carries `100 k baud (10 samples/bit)` |
| 7 | Word rate `10` → **Enter** mid-run | The run restarts at the new pacing — one word per 100 ms, visibly slow; `100 ms per word · loop …` |
| 8 | Untick **Loop** → **Run** | One pass then the honest "pattern complete — N words emitted" — no crash |

## Previous card — R168 (E4.7 the measurement suite — thresholds · histograms · logging)

| # | Action | Expected |
|---|--------|----------|
| 1 | Close the exe → clean bin/obj → **Rebuild** → Tools → Run self-test… | `Failed: 0` → reply "green **1966/0**" (21 new checks: the threshold mapping + guards, the demo trapezoid goldens + the 48/64 period alternation, rise/fall = exactly 8 samples at 10/50/90, widths/duty 38/10/38⁄48, the absolute-threshold sensitivity pin, the two honest-NaN pins, the histogram hand case + flat + demo vertical + DeepMeasure horizontal, the log/alarms/CSV pins) |
| 2 | View menu → **Measurement Suite — histograms · thresholds · logging…** | The window opens: the waveform chart on top, the thresholds panel with Relative % / 10 / 50 / 90, the measurements panel all "—", the two empty histogram frames, the log row |
| 3 | Press **Capture (demo)** | The trapezoid train draws (10-sample ramps, high/low plateaus); **Rise = Fall = 166.667 µs** (exactly 8 samples @ 48 kHz), Width+ = 791.667 µs, Width− = 208.333 µs, Duty = 0.7917; levels read `0.1 / 0.5 / 0.9 V (relative to 0..1)` |
| 4 | The two histograms | Vertical: the mode bar highlighted at bin 31 (the 1.0 plateau), stats read mode/mean/σ/median; Horizontal: TWO bars apart (the 48/64-sample period jitter), the stats read `19 complete cycles · mean 1.16 ms · σ …` |
| 5 | Mode → **Absolute V**, Low/Mid/High = 0.4 / 0.5 / 0.6 → **Apply thresholds** | The measurements MOVE: Rise = Fall = 41.667 µs (exactly 2 samples) — the user's thresholds are the measurement engine, not a settings page; levels read `0.4 / 0.5 / 0.6 V (absolute)` |
| 6 | Limits — min: (empty), max: `0.00005` → **Log measurements** | The counters read `5 entries · 5 alarms` — every value exceeds 50 µs (the times are ~167–792 µs, duty 0.79), and the alarms feed lists all five out-of-limits lines |
| 7 | Clear the limit boxes, set min: `0.5`, max: (empty) → **Log measurements** | `10 entries · 9 alarms` — this batch: Duty 0.7917 ≥ 0.5 → OK, but the four time measurements (seconds, all ≪ 0.5) alarm — the limits apply per logged value, honestly across units |
| 8 | **Save CSV…** | The file opens in a spreadsheet with the header `index,time_s,label,value,min_limit,max_limit,verdict` — empty limit fields for unlimited, OK/ALARM verdicts |

## Previous card — R167 (E4.7 the mixed-signal view — one timebase)

| # | Action | Expected |
|---|--------|----------|
| 1 | Close the exe → clean bin/obj → **Rebuild** → Tools → Run self-test… | `Failed: 0` → reply "green **1945/0**" (12 new checks: the coherent demo + its i=0 golden, the comparator/cycle-counter derivation, the same-clock pin, the window math incl. clamping and the floor semantics, the capture guards, THE TIMEBASE CONTRACT) |
| 2 | View menu → **Mixed Signal — analog + digital, one timebase…** | The window opens: the analog chart above, the lane chart below, a shared zoom/scroll bar, "no capture yet" |
| 3 | Press **Capture (demo)** | Both charts fill from ONE capture: CH1 (777 Hz sine) + CH2 (its 2nd harmonic) on top, D0/D1 (their comparators) + D2/D3 (the cycle counter) below — the analog sign flip and the D0 edge land on the same sample |
| 4 | Press **Zoom +** twice, then drag the offset slider | BOTH charts move together — the same window re-slices for both domains; the readout shows the sample window and t0 |
| 5 | Zoom in far, then **Extents** | Back to the full capture on both charts |
| 6 | Set Samples to 100 and capture | The window math holds (count never 0); the charts show the tiny capture |

## Previous card — R166 (E4.7 capture → AWG one-click replay)

| # | Action | Expected |
|---|--------|----------|
| 1 | Close the exe → clean bin/obj → **Rebuild** → Tools → Run self-test… | `Failed: 0` → reply "green **1933/0**" (15 new checks: the parametric path + exact regeneration, the three honesty fall-throughs, the sample path + clone + describe golden, the inclusive 1M cap + the over-cap refusal, the four guards) |
| 2 | Signal Lab → record a Tones recipe (e.g. 100 Hz) → **Save capture** (.enfcap) → **Open capture** | The capture loads; the info line reads `source: recipe/tones` |
| 3 | Press **Play as AWG** | The capture replays as a LIVE stream; the status bar reads `playing the capture parametrically (the original recipe restored)` — the RECIPE was restored, not a table |
| 4 | Open a NON-recipe capture (e.g. a scope .enfcap) → **Play as AWG** | The status reads `playing the capture as the AWG table (N samples)` — the sample path; the trace matches the loaded capture exactly |
| 5 | Open a capture with more than 1,000,000 samples → **Play as AWG** | The honest refusal (the AWG table holds 1,000,000 — trim or decimate first, never silent) |

## Previous card — R165 (E4.7 dual-channel coherent output — one tick, both channels)

| # | Action | Expected |
|---|--------|----------|
| 1 | Close the exe → clean bin/obj → **Rebuild** → Tools → Run self-test… | `Failed: 0` → reply "green **1918/0**" (19 checks: the coherent pair — the fresh-twin pin, chunk continuity on both channels, the mutual-AM formula pins, the sum view, the track transform, the 90°-lead pin over 48,001 samples, Reset replay, the ctor guards, the CreatePair null-B contract, the recipe round-trip/back-compat/validate refusals) |
| 2 | Signal Lab → Tones (100 Hz / 0.8) → tick **Channel B (dual output)** → defaults (300 Hz / 0.5 / 0°) → Build/Preview | TWO traces: line 1 = A, line 2 = B; the status bar reads `… · dual: CH B` |
| 3 | Press **Copy CH1 to CH2** | B's fields become A's first tone (100 / 0.8 / 0) — two identical traces |
| 4 | Set **Track CH1 x** to 2.5 | B's authored frequency is overridden: the B trace runs at 250 Hz (A's first tone x 2.5); with a non-Tones recipe the honest validation message appears |
| 5 | Set **Mutual AM depth** to 0.5 | The B trace breathes with A's own samples (b × (1 + 0.5·a), pinned exactly) |
| 6 | Tick **Sum A+B (single output)** | Line 3 = the summed output; the status reads `… · summed` — and **Record now captures the SUM** (how a 2-ch AWG drives one load) |
| 7 | Press **Play** | Both traces stream together — one tick advances both channels; a fixed phase relationship holds to the last sample |
| 8 | Save the recipe, reload it | The channel-B fields and all four knobs survive (nested-recipe round-trip) |

## Previous card — R164 (E4.7 the serial dashboard — name=value frames onto the workbench charts)

| # | Action | Expected |
|---|--------|----------|
| 1 | Close the exe → clean bin/obj → **Rebuild** → Tools → Run self-test… | `Failed: 0` → reply "green **1899/0**" (19 new checks: the frame dashboard — parse/counters, chunk continuity, the terminator rules, the honest refusals incl. NaN/Infinity, the drop-oldest ring, the 7-channel cap, first-seen order, non-ASCII, Clear, the construction guards) |
| 2 | View menu → **Serial Dashboard — name=value frames…** | The window opens: the chart, an empty channel list, "no frames yet" |
| 3 | Connect (a loopback pair works), then send frames from the other side: `temp=23.5,hum=55` + newline, repeat with changing values | Two live chart lines grow; the channel list reads `line 1   temp = 23.5   (n samples)` / `line 2   hum = 55   (n samples)` in FIRST-SEEN order |
| 4 | Send a garbage line (`hello`) and a NaN line (`x=NaN`) | The chart is unaffected; the counter line shows frames/pairs skipped — nothing silently accepted |
| 5 | Send frames with more than 7 distinct names | Lines 1..7 chart; the 8th+ names list as `(no line)` and the "pairs refused (cap 7)" counter grows — the cap is honest |
| 6 | Press **Clear** | Channels, chart and every counter reset |

An ESP32 transmitter ships at `firmware/esp32-dashboard-demo` (Arduino, no sensor needed, 115200): send `d` (demo — temp/hum/pressure, step 3), `f` (flood — 9 names, step 5; press Clear first), `x` (bad lines — step 4), `s` (stop) from the SendPanel; its `#` lines are info lines (counted as skipped, never charted).

## Previous card — R163 (E4.7 PRBS + bandwidth noise + the harmonic editor)

| # | Action | Expected |
|---|--------|----------|
| 1 | Close the exe → clean bin/obj → **Rebuild** → Tools → Run self-test… | `Failed: 0` → reply "green **1880/0**" (34 new checks: 14 PRBS, 8 filter incl. the R163a SamplesEmitted contract pin, 3 noise, 9 harmonic/recipe — the PRBS periods/balance/bit-pins, the one-pole step + tail physics, the noise determinism/band, the harmonic formula/LCM/one-engine pins, the round-trips + refusals) |
| 2 | Signal Lab → kind combo → **PRBS (PN3..PN32)** → defaults (PN7, 9600 bit/s, seed 127) → Build/Preview | A 0/1 random bit stream previews (5 samples per bit); the status bar reads `PRBS PN7 @ 9600 bit/s @ 48000 Hz` (R163c: the old 1000000 default was above Nyquist at the default fs — an invalid out-of-the-box recipe) |
| 3 | PRBS panel → Bit rate 24000 (or more) | The honest validation message (bit rate must be > 0 and below Nyquist) — no silent fallback |
| 4 | Kind combo → **Noise (bandwidth)** → RMS 0.1, Bandwidth 480, Seed 42 → Preview | A visibly SLOWED noise previews; status reads `Noise 0.1 RMS / 480 Hz bw @ 48000 Hz` |
| 5 | Same panel → Bandwidth 24000 (= fs/2) | Status flips to `Noise 0.1 RMS / white @ 48000 Hz` — the bare generator, no filter |
| 6 | Kind combo → **Harmonic editor** → Fundamental 100, lines `1, 0` and `0.5, 90` → Preview | Status reads `Harmonics 2 @ 100 Hz @ 48000 Hz`; the preview is the two-tone sum (sample-exact the Tones engine) |
| 7 | Harmonic panel → 25 lines at fundamental 1000 | The honest refusal (harmonic 25 lands at 25000 Hz — above Nyquist) |
| 8 | Build each of the three, save the session/recipe, reload it | All fields survive (order/bit rate/seed; RMS/cutoff/seed; fundamental + the harmonic lines) |

## Previous card — R162c (E4.7 maintenance — the faster self-test)

| # | Action | Expected |
|---|--------|----------|
| 1 | Close the exe → clean bin/obj → **Rebuild** → Tools → Run self-test… | `Failed: 0` → reply "green **1846/0**" — the SAME count, but the run is noticeably faster (the daily soak now runs at two-wrap scale: 131,072 clean frames instead of a million, 20k fault frames instead of 100k; every check and its semantics stand — nothing was commented out) |
| 2–5 | The R162 UI steps stand (QP detector on the hold trace, the CISPR verdict + save-on-event, CP/OBW/ACPR, the no-verdict span rule) | As written on the R162 card |

## Previous card — R161 (E4.7 trigger-on-decode + console checksums)

| # | Action | Expected |
|---|--------|----------|
| 1 | Close the exe → clean bin/obj → **Rebuild** → Tools → Run self-test… | `Failed: 0` → reply "green **1812/0**" (27 new checks: the CRC anchor 0x4B37 / sum-8 0xDD / XOR-8 0x31, the empty-payload identities, formats + AppendTo, the UART trigger pins 30/130/any/holdoff/no-match, the I2C pins 16/W/R/kind-filter/no-match/error=null, 5 honest refusals, and the arming composition 80/30) |
| 2 | Main window (terminal) → type `MEAS?` → Checksum = **CRC-16** → Send | The sent line becomes `MEAS? F631` (the checksum over the payload, appended before the terminator) |
| 3 | Checksum = **XOR-8** → Send `123456789` | The line becomes `123456789 31` |
| 4 | Checksum = **None** → Send | The text passes through unchanged (the pre-R161 behavior) |
| 5 | HEX mode on → type `01 03` → Checksum = **CRC-16** → Send | The checksum rides as BYTES (binary framing): `01 03 xxxx` — the hex parser appends the checksum bytes to the wire payload |

## Previous card — R160 (E4.7 pulse + the arb library)

| # | Action | Expected |
|---|--------|----------|
| 1 | Close the exe → clean bin/obj → **Rebuild** → Tools → Run self-test… | `Failed: 0` → reply "green **1785/0**" (31 new checks: the pulse table fixture + the 50%-width pin, zero edges, the plateau-0 triangle, chunk continuity, re-entry reset, loop stability, the burst-a-pulse composition, 6 honest refusals, the 7 presets' goldens, the edit-the-formula pin, 5 library refusals, the recipe round-trip + describe goldens + validate + factory) |
| 2 | Workbench → Signal Lab → Kind = **Pulse (edges)** (defaults: period 0.01, width 0.003, delay 0, rise/fall 0.001, high 1, low 0) → **Preview** | The pulse panel's seven fields; the preview shows a 1 kHz pulse train with 1 ms edges (width = the 50% distance) |
| 3 | Set Width → `0.0005` (below the 1 ms+1 ms edge budget) → **Preview** | The honest refusal (the width cannot be below (rise+fall)/2) |
| 4 | Kind = **Arb library (presets + formula)** → Preset = **Cardiac** → **Preview** | The formula box loads the cardiac formula (five gaussians); the preview shows the P-QRS-T shape |
| 5 | Preset = **Expression (formula)** → edit the formula to `2*exp(-((t-0.5)/0.1)^2)` → **Preview** | The doubled Gaussian — the library IS the formula (any formula is a new waveform) |

## Previous card — R159b (E4.7 sequence + burst — the ctor matches the mirror contract)

| # | Action | Expected |
|---|--------|----------|
| 1 | Close the exe → clean bin/obj → **Rebuild** → Tools → Run self-test… | `Failed: 0` → reply "green **1754**/0" (the R159a count + 2 regression pins. The 1737/2 catch: the C# ctor had over-validated BEYOND the mirror contract — (a) an eager all-jump rejection threw ArgumentException where the documented RUNTIME no-progress guard owns the case (InvalidOperationException from Generate); (b) `JumpTimes >= 1` broke Burst(count 1), which legitimately builds `Jump(0, 0)` — a zero-times jump is an immediate no-op fall-through. Both ctor extras removed; the two semantics are now pinned by tests) |
| 2–5 | The R159/R159a UI steps stand (Burst panel, Sequence panel, seamless repeats, the count-0 refusal) | As written on the R159 card |

## Previous card — R158a (E4.7 spectrum markers — the delta check reads the fixture)

| # | Action | Expected |
|---|--------|----------|
| 1 | Close the exe → clean bin/obj → **Rebuild** → Tools → Run self-test… | `Failed: 0` → reply "green **1729**/0" (same count — the one broken expectation was replaced in place, strengthened with B inside the same check. The 1728/1 catch: the delta check kept the mirror's ISOLATED-arithmetic literal −20.0 dB while reading the FIXTURE, where 30 kHz is D at −30.0 dB — B holds the −20, at 20 kHz. The implementation was right all along, verified by simulation before any edit. The fixed check reads the fixture: D vs A → +25000 Hz, −30.0 dB; B vs A → +15000 Hz, −20.0 dB) |
| 2–7 | The R158 UI steps stand (the MARKERS / HOLD panel: Peak, ◀/▶ steps, Delta vs M1, max/min hold, the honest refusals) | As written on the R158 card |

## Previous card — R157a (E4.7 the modulation family — the defensive-copy check fixed)

| # | Action | Expected |
|---|--------|----------|
| 1 | Close the exe → clean bin/obj → **Rebuild** → Tools → Run self-test… | `Failed: 0` → reply "green **1702**/0" (same count as R157 — the one broken CHECK was replaced, nothing added. The 1701/1 catch: the defensive-copy check compared chunk 2's sample [9] with chunk 1's [9], forgetting the source is STATEFUL — the very property the neighboring chunk-continuity check pins — so it compared absolute samples 9 vs 19, 12 mrad apart, and could never pass. The implementation was correct all along: the constructor clones the table, verified by simulation. The fixed check probes INSIDE the mutated point's dwell: one full run, mutate, Reset, regenerate) |
| 2–6 | The R157 UI steps stand (PM / FSK / ASK / Sum / List sweep previews in Signal Lab) | As written on the R157 card |

## Previous card — R156 (E4.7 CAN from lanes: the wire-level bridge)

| # | Action | Expected |
|---|--------|----------|
| 1 | Close the exe → clean bin/obj → **Rebuild** → Tools → Run self-test… | `Failed: 0` → reply "green **1681**/0" (16 new checks: the CRC-15 RevEng catalogue anchor 0x059E, the stuffing-workhorse golden with payload + span, extended/remote/back-to-back, the CRC/stuff/form/DLC error paths with the numbers, incomplete, idle, refusals, fuzz) |
| 2 | Workbench → Logic Analyzer → Source = **CAN demo (frame 0x123, 8 bytes, D0)** → depth 10,000 → **Capture** | The decoder pre-selects **CAN**, the baud box shows 125000 |
| 3 | Press **Decode** | Exactly 1 row: `CAN 0x123 std · 8 data bytes (00 00 00 00 00 00 00 00) · CRC OK · ACK`; an amber band from the SOF on D0 (the CAN pack's chain is now complete: raw lane → frames → the event DB, joinable with the DBC side) |
| 4 | Source = **Random (seeded)** → decoder **CAN** → **Decode** | Honest error rows (stuff/CRC/form verdicts on noise) — rows render, nothing crashes, spans stay inside the capture |
| 5 | BaudBox → `600000` → **Decode** | The honest refusal: 600 kbit/s needs ≥ 2 samples per bit at 1 MS/s — shown as the decode error, not a crash |

## Previous card — R155c (E4.7 decoder wave 1 complete: LIN + 1-Wire)

| # | Action | Expected |
|---|--------|----------|
| 1 | Close the exe → clean bin/obj → **Rebuild** → Tools → Run self-test… | `Failed: 0` → reply "green **1665**/0" (21 new checks: the LIN PID table anchors, the END-AROUND-CARRY checksum pin, the break threshold pin (11 bit times = break, 10 = nothing), the full LIN error paths, the 1-Wire demo ROM with its true CRC tail, no-presence, bit discrimination, the interrupted byte; also closes the unconfirmed R155b 1644) |
| 2 | Workbench → Logic Analyzer → Source = **LIN demo (frame id 0x10, D0)** → depth 10,000 → **Capture** | The decoder pre-selects **LIN**, baud 19200, the serial panel visible |
| 3 | Press **Decode** | Exactly 1 row: `LIN id 0x10 · PID 0x50 · 2 data bytes · classic checksum OK`; an amber band from the break on D0 |
| 4 | Source = **1-Wire demo (read ROM, DS18B20, D0)** → Capture → **Decode** | 10 rows: `reset 500 us + presence`, `0x33 'read ROM'`, then the 8 ROM bytes `28 46 8B 2D 05 00 00 BA` (the last is the true CRC of the first seven) |
| 5 | Source = **Random (seeded)** → Capture → decoder **LIN** → **Decode** | 0 rows, NO error — random noise has no break, and the empty result is honest (frames start at a break) |

## Previous card — R155b (E4.7 decoder wave 1 + the error-kind catch)

| # | Action | Expected |
|---|--------|----------|
| 1 | Close the exe → clean bin/obj → **Rebuild** → Tools → Run self-test… | `Failed: 0` → reply "green **1644**/0" (22 checks; the first R155 run failed on one contract field — every Modbus ERROR row carried the lane kind instead of `error` while all TEXTS were exact — plus a test crash: mapping a lane > 15 is refused by the config layer itself, so the clock-range guard is now tested the established way, on a narrower capture) |
| 2 | Workbench → Logic Analyzer → Source = **Modbus RTU demo (query + response, D0)** → depth 10,000 → **Capture** | Hint names the source; the decoder combo pre-selects **Modbus RTU**, baud 100000, the serial options panel is visible |
| 3 | Press **Decode** | Exactly 2 rows: `RTU addr 1 · read holding registers (0x03) · 8 bytes · CRC OK` and `RTU addr 1 · read holding registers (0x03) · 25 bytes · CRC OK`; amber bands on D0 labeled `01 03`; hint "2 rows · 2 annotations" |
| 4 | Type `CRC` in the decode filter box | Both rows stay (the search narrows the table; the L1 "with search" angle rides the R80 filter) |
| 5 | Source = **Counter 0..1023** → Capture → decoder **Parallel bus** → **Decode** | Hex value rows as the counter changes (`0x00`, `0x01`, … on lanes D0..D7); no error |
| 6 | Back to Source = **Modbus RTU demo** → Capture → decoder **Modbus ASCII** → **Decode** | 0 rows, 0 annotations, NO error — the RTU bytes carry no ':' framing, and the empty result is honest (never invented) |

## Previous card — R154 (E4.7 LA adoption: lane rules + the measurement panel — self-test only)

| # | Action | Expected |
|---|--------|----------|
| 1 | Close the exe → clean bin/obj → **Rebuild** → Tools → Run self-test… | `Failed: 0` → reply "green **1622**/0" (25 new checks: the lane adapter to the one rules engine — width/glitch/timeout triggers ON LANES with the enforced level-in-(0,1) convention, the cross-engine pin LogicAnalyzer.Edges == the engine's crossings, and the L4 measurement core — mean/sd of complete high/low widths and periods in seconds, frequency, duty, the NaN-honest dead-lane conventions) |

## Previous card — R153a (the ampersand catch — self-test only)

| # | Action | Expected |
|---|--------|----------|
| 1 | Close the exe → clean bin/obj → **Rebuild** → Tools → Run self-test… | `Failed: 0` → reply "green **1597**/0" (the R153 stack unchanged — 31 new checks, all of which already passed on the first run; the single failure was the footer tag check: the R153 tag carried an ampersand the HTML report correctly escapes, so the verbatim assert broke. The tag is now HTML-safe and the constraint is guarded by static check #33) |

## Previous card — R152 (E4.7 opener: the waveform rules engine — self-test only)

| # | Action | Expected |
|---|--------|----------|
| 1 | Close the exe → clean bin/obj → **Rebuild** → Tools → Run self-test… | `Failed: 0` → reply "green **1566**/0" (21 new waveform-rules checks: edges/hysteresis, width/glitch/timeout/runt/nth-edge, the honest 4096 cap; also closes the unconfirmed R150 stack) — **CONFIRMED GREEN 1566/0 by ENF** |

## Previous card — R150c (D13 Static I/O — the pin buttons on the house style)

| # | Action | Expected |
|---|--------|----------|
| 1 | Close the exe → clean bin/obj → **Rebuild** → launch | The rail gains a "Static I/O" row (17 instruments) + the Instruments menu entry |
| 2 | Static I/O | 16 pin cards D0..D15, every pin "LED" (the safe default — the board reads, it does not drive), all dark; word **0x0000** |
| 2b | Set a pin to **Button** and another to **Toggle** | Both widgets carry the app-wide button look: dark surface background, READABLE text, a 1px border and ROUNDED corners — hover lightens, pressing tints accent-blue; the PUSH is no longer white-on-white. Toggle ON reads solid green with white "ON" |
| 3 | Pin D0 → **Toggle** (pin D8 stays LED) → WIRING: from **D0** to **D8** → **Add** | "Jumper added: D0 → D8"; the wire list gains the row; D8 stays dark (D0 is still off) |
| 4 | Click the D0 toggle | It reads **ON**; LED **D8 lights green**; the word reads **0x0101**. Click again → OFF, D8 dark, **0x0000** |
| 5 | Pin D1 → **Button** · wire D1 → D9 · hold **PUSH** | D9 lights while held, dark on release (momentary) |
| 6 | GENERATOR: LED **D10**, Hz **2** → **Attach** → **Run ▶** | D10 blinks twice a second; the clock counts; word bit 10 flickers; **Stop ■** freezes the display (buttons still respond) |
| 7 | Open the WIRING "to" combo while D10 is fed | The combo offers only FREE LEDs — one source per input, enforced in the UI (a second wire/generator is refused in plain language) |
| 8 | Set D0 (wired) back to **LED** | The status states "connection(s) on the pin were UNPLUGGED"; the wire list empties — stated, never silent |
| 9 | **Tools → Run self-test…** | `Failed: 0` → reply "green **1545/0**" (31 new Static I/O checks; also closes the unconfirmed R149 1514) |

## Previous card — R149 (E4.5 Audio UI: the Audio Analyzer window)

| # | Action | Expected |
|---|--------|----------|
| 1 | Close the exe → clean bin/obj → **Rebuild** → launch | The rail gains an "Audio Analyzer" row (16 instruments) and the Instruments menu gains "Audio Analyzer — octave bands · A/C/Z…" |
| 2 | Audio Analyzer → **Load channel…** `docs\fixtures\audio_three_tone.enfcap` | Auto-analyzes (Z · 1/1 · 20..20000). Source: "8,192 @ 8.192 kHz · 1 s". Bars: **63 → 0.0 dB (1 V)**, **1k → -6.02 dB (500 mV)**, no other band bars; the **gray OOB bar -12.04 dB (250 mV** — the 20 Hz rumble, out of band and REPORTED). Readout: in-band **1.118 Vrms (0.97 dB)** · out-of-band **250 mVrms (-12.04 dB)** · energy check **"✓ … capture RMS² (1.146 Vrms)"**. The status carries the Nyquist note (fs/2 = 4.096 kHz < 20 kHz → the top bands are empty) |
| 3 | BANDS table | Row "63 \| 44.67 – 89.09 \| 1 V \| 1 V" and row "1k \| 707.95 – 1412.54 \| 500 mV \| 500 mV" (exact base-10 centers, R80 labels) |
| 4 | weighting → **A — IEC 61672-1** | The 63-bar drops to ≈ **48.9 mV (-26.22 dB)** while its gray tick stays at 0 dB (the unweighted value); the 1k bar is unchanged (A(1k) = 0 exactly) |
| 5 | bands → **1/3 octave** | 30 bands; the tones land in the 63 band [56.23 – 70.79] and the 1k band [891.25 – 1122.0] |
| 6 | Resize the window / reopen it | The canvas redraws correctly at any size (bars, ticks, labels, OOB marker) |
| 7 | **Tools → Run self-test…** | `Failed: 0` → reply "green **1514**/0" (UI-pure round — count unchanged; also covers the unconfirmed R148b) |

## Previous card — R148b (catch #40 fix: self-test only)

| # | Action | Expected |
|---|--------|----------|
| 1 | Close the exe → clean bin/obj → **Rebuild** → Tools → Run self-test… | `Failed: 0` → reply "green **1514**/0" (the R148 run was 1510/1: the octave sweep read the spectrum's conjugate half as positive frequencies — every tone doubled; 3 new pins: Parseval balance, DC-offset honesty, Nyquist honesty) |

## Previous card — R148 (E4.5 Audio core: self-test only)

| # | Action | Expected |
|---|--------|----------|
| 1 | Rebuild → Tools → Run self-test… | ran **1510/1** on ENF's machine — the single FAIL is root-caused as catch #40 (fixed in R148b); the original 1512 expectation also carried a phantom +1 — the true stack was R146 1495 + R147 1497 + 14 = 1511 |

## Previous card — R147 (exam mode delivered; the Education pack complete)

| # | Action | Expected |
|---|--------|----------|
| 1 | **Rebuild** → Lab Player → Load lab… `docs\fixtures\rlc_exam.enflab` | The title reads **"EXAM MODE (locked until you submit)"**; the status warns in red |
| 2 | Try to close the window (the X / Alt+F4) | Refused — red status: "the window stays locked until you submit" |
| 3 | Answer + **Submit answers** | Graded as before AND the title returns to "course mode" + status: **"EXAM LOCK RELEASED — you may close the window"** |
| 4 | Close the window | It closes normally |
| 5 | **Tools → Run self-test…** | `Failed: 0` → reply "green **1498**/0" (2 new exam-flag checks) |

## Previous card — R146 (confirmed by ENF — the graded card works)

| # | Action | Expected |
|---|--------|----------|
| 1 | **Rebuild** → Lab Player → Load lab… `docs\fixtures\rlc_lab.enflab` → student: type your name | The name box sits beside the lab title |
| 2 | Answer as in the R145 card (2 / 2 / 0.700 / 440) → **Submit answers** | Score: 40 / 60 · 66.67 % · Pass 3 · Fail 1 |
| 3 | **Save report…** → `lab-card.html` → open it in a browser | A self-contained card: banner **SCORED 66.67 %**, chips **3 pass · 1 fail · 0 not answered**, your name, all 5 rows (the answers verbatim — "answered: 440 VAR"), the red hint on step 5 only; **the reference values 0.707 / 433.01 appear NOWHERE** |
| 4 | **Tools → Run self-test…** | `Failed: 0` → reply "green **1496**/0" (9 new report checks) |

## Previous card — R145 (confirmed by ENF — the Lab Player works)

| # | Action | Expected |
|---|--------|----------|
| 1 | Close the exe → clean bin/obj → **Rebuild** → launch | The rail gains a "Lab Player" row (15 instruments) |
| 2 | Instruments → **Lab _Player…** → **Load lab…** `docs\fixtures\rlc_lab.enflab` | The step list: 5 rows (1 instruction, 2 questions, 2 measurements); the instruction text shows; status "Lab loaded — 5 step(s)" |
| 3 | Step 2 → pick **"equal magnitude, opposite phase"** → Next; step 3 → pick **"1.0"** → Next; step 4 → type **0.700** → Next; step 5 → type **440** | Navigation works; the measurement steps show the unit + "±1 % / ±0.5 % of the reference" notes (never the expected value) |
| 4 | **Submit answers** | Verdicts: Info / Pass / Pass / Pass / **Fail**; Score line: **"Score: 40 / 60 · 66.67 % · Pass 3 · Fail 1 · NotAnswered 0"**; selecting step 5 now shows the red hint **"Hint: Q = V x I x sin(phi)."** |
| 5 | *(optional)* Reopen step 4, clear the box, Submit again | Its verdict flips to **NotAnswered** and the score drops — unanswered is never a silent zero-fail |
| 6 | **Tools → Run self-test…** | `Failed: 0` → reply "green **1486**/0" (pure UI round — count unchanged) |

## Previous card — R144c (confirmed green by ENF — 1486/0)

## Previous card — R143 (the CAN pack's closing bridge; awaiting its green number)

| # | Action | Expected |
|---|--------|----------|
| 1 | Close the exe → clean bin/obj → **Rebuild** → launch → CAN Analyzer | A new group under the log: "EVENT TIMELINE — decoded frames as typed events" |
| 2 | Load DBC… `docs\fixtures\demo.dbc` → Load log… `docs\fixtures\can_frames.txt` | As before: 2 ok · 1 unknown; the OK summaries now carry the message name ("EEC1: EngineTorque = 50 %; …") |
| 3 | **Build event timeline** | The event line: **"3 event(s) · 2 decode · 1 error"** + the Event DB summary; status confirms the typed events |
| 4 | **Tools → Run self-test…** | `Failed: 0` → reply "green **1471**/0" (10 new bridge checks; 1470 file + the +1) |

## Previous card — R142/R142b (confirmed by ENF — the CAN Analyzer window with the shipped fixtures)

| # | Action | Expected |
|---|--------|----------|
| 1 | Close the exe → clean bin/obj → **Rebuild** → launch | The rail gains a "CAN Analyzer" row (14 instruments) |
| 2 | **git pull** → the file is READY at **`docs\fixtures\demo.dbc`** (no typing needed; the text is reproduced below only for reference):<br><br>`VERSION ""`<br>`NS_ :`<br>`BS_:`<br>`BU_: EEC SRC`<br>`BO_ 2364539904 EEC1: 8 EEC`<br>` SG_ EngineTorque : 0\|8@1+ (0.5,0) [0\|100] "%" SRC`<br>` SG_ EngineSpeed : 24\|16@1+ (0.125,0) [0\|8031.875] "rpm" SRC`<br>` SG_ EngineState : 16\|4@1+ (1,0) [0\|15] "" SRC`<br>`BO_ 123 MSGB: 8 SRC`<br>` SG_ BigEndianSig : 7\|16@0+ (0.1,-10) [-100\|100] "m/s" EEC`<br>` SG_ SignedSig : 40\|16@1- (0.01,0) [-327.68\|327.67] "deg" EEC`<br>`VAL_ 2364539904 EngineState 0 "Off" 1 "Run" 15 "Fault" ;` | — |
| 3 | Instruments → **CAN _Analyzer…** → **Load DBC…** `demo.dbc` | Status: "2 message(s), 5 signal(s)"; the catalog: **EEC1 · 0x8CF00400** (dlc 8, sender EEC, 3 signals) and **MSGB · 0x0000007B** |
| 4 | id `0x8CF00400`, data `64 00 01 30 43 00 00 00` → **Decode** | EngineTorque raw 100 = **50 %**; EngineSpeed raw 17200 = **2150 rpm**; EngineState raw 1 = **1 · label Run** |
| 5 | id `0x7B`, data `01 02 00 00 00 34 12 00` → **Decode** | BigEndianSig raw 258 = **15.8 m/s**; SignedSig raw 4660 = **46.6 deg** |
| 6 | id `0x111`, data `01 02` → **Decode** | Status: "not in the database — never a guess" (red) |
| 7 | The log is READY at **`docs\fixtures\can_frames.txt`** (three lines: the two frames above + one unknown id) → **Load log…** `can_frames.txt` | 3 rows: two **OK** (with the signal summaries from steps 4-5) and one **UNKNOWN** "(not in the database)"; LogStat: "2 ok · 1 unknown · 0 skipped" |
| 8 | **Tools → Run self-test…** | `Failed: 0` → reply "green **1461**/0" (pure UI round — count unchanged) |

## Previous card — R141b (confirmed green by ENF — 1461/0; catch #37 was the out-in-&&-chain CS0165, one root + eleven cascade echoes)

## Previous card — R140 (confirmed by ENF — green 1445/0 AND the waterfall screenshot pixel-verified; the Motor pack complete)

| # | Action | Expected |
|---|--------|----------|
| 1 | Close the exe → clean bin/obj → **Rebuild** → launch → Instruments → Motor _Analyzer… | A second tab: "Waterfall — the RPM sweep" |
| 2 | Load tach… `tach128.enfcap` + Load vibration… `vib32.enfcap` (from the R138 card) → **Waterfall tab** → block **1024**, hop **1024** → **Analyze sweep** | "4 block(s), 4 measured, 0 without a tach reference"; the RPM strip ≈ 1905–1935 (flat, with the 1-sample quantization); the heat map: row **o1** four bright columns, rows o3/o5 dark |
| 3 | Resize the window | Both canvases redraw live (R132's lesson) |
| 4 | **Tools → Run self-test…** | `Failed: 0` → reply "green 1445/0" (pure UI round — count unchanged) |

## Previous card — R140 (confirmed by ENF's screenshot — pixel-verified: the o1 row four equal bright columns with seams at exactly the 4-block boundaries, o3/o5 silent, the RPM strip one flat green line at the block centers — the healthy constant-speed signature; the view works)

## Previous card — R139b (confirmed green by ENF — 1445/0, the +1 rule held even through the failure)

## Previous card — R138 (confirmed by ENF — and the quantization story: mean 1919.52 = the 1-sample edge quantization, min/max ±15 RPM = the 127/129-sample revolutions, the 189 uV order-3 leakage = the 0.024 Hz detune — every number the honest engine)

| # | Action | Expected |
|---|--------|----------|
| 1 | Close the exe → clean bin/obj → **Rebuild** → launch | The rail gains a "Motor Analyzer" row (13 instruments) |
| 2 | **Signal Lab** → preset **Pure sine 1 kHz** → **Sample rate = 4096**, the tone: **Frequency = 128, Amplitude = 1, Phase = 0, Shape = square** → **Duration (s) = 1** → Record → Save `tach128.enfcap` | 4,096 samples saved (the tach: 128 pulses/s) |
| 3 | Same but **Frequency = 32, Shape = sine** → Save `vib32.enfcap` | 4,096 samples saved (order-1 vibration at 1 V peak) |
| 4 | Instruments → **Motor _Analyzer…** → Load tach… `tach128.enfcap` → Load vibration… `vib32.enfcap` → **Analyze** | mean = min = max **1920 RPM**; revolutions ≈ **31 of 32**; rotation **32 Hz**; orders: order 1 = **32 Hz, 1.00 peak, 707.11 m rms, +90** deg; orders 3/5 ≈ 0 |
| 5 | probe (Hz) → **64** → **Analyze** | probe line: `64 Hz: ≈ 0 n…` (nothing there — the honest empty probe) |
| 6 | **Tools → Run self-test…** | `Failed: 0` → reply "green 1432/0" (pure UI round — count unchanged) |

## Previous card — R137 (self-test clean per ENF; the 1432 anchor still awaits its first confirmed number)

## Previous card — R136 (confirmed by ENF — every 3-phase golden on screen: P 1.5 W, I1 707.11 mA, unbalance 0 %, order ABC, id 707 mA / iq 0; licensing stays parked per ENF)

| # | Action | Expected |
|---|--------|----------|
| 1 | Close the exe → clean bin/obj → **Rebuild** → launch | The rail gains a "3-Phase & Efficiency" row (12 instruments) |
| 2 | **Signal Lab** → preset **Pure sine 1 kHz** → **Sample rate = 1024**, tone **50 / 1 / 0** → **Record** → **Save .enfcap…** → `va.enfcap`; repeat with phase **-120** → `vb.enfcap`, phase **+120** → `vc.enfcap` | Three files saved (1,024 samples each) |
| 3 | Instruments → **3-_Phase & Efficiency…** → load `va/vb/vc` into the three V slots AND the same three files into the Ia/Ib/Ic slots (V = I here) → **Analyze 3-phase** | P **1.50 W**, S **1.50 VA**, PF **1**, I1 **707.11 mA**, unbalance **0 %**, order **ABC** (green), id **707.11 mA**, iq ≈ 0; the per-phase table shows a/b/c each P **500 mW** |
| 4 | *(optional)* Efficiency → method **3V3I** → load `v50.enfcap` + `i50lag.enfcap` as the 1-AC pair (from the R131 card) → **Measure eta** | Pin **250 mW** \| Pout **1.50 W** → eta **600 %** with the red OVER-UNITY warning — honest: the input and output captures are from different experiments, exactly what the flag exists for |
| 5 | **Tools → Run self-test…** | `Failed: 0` → reply "green 1421/0" (pure UI round — count unchanged + the +1) |

## Previous card — R135 (confirmed by ENF — all four classes exercised on screen: A/B formula values correct to H20, Class C's % of I1 with even orders honestly unlimited, Class D's 0.25 W refusal)

## Previous card — R134b (confirmed green by ENF)

## Previous card — R133 (E4.1 three-phase core: confirmed green by ENF)

## Previous card — R132 (confirmed by ENF — the readout held every golden; the layout fixed; screenshot archived)

| # | Action | Expected |
|---|--------|----------|
| 1 | Close the exe → clean bin/obj → **Rebuild** → launch | Clean build |
| 2 | Instruments → **AC _Power Analyzer…** | Toolbar: **Load V… and Load I… stacked vertically**, shunt + Analyze beside them; the status line visible under the toolbar |
| 3 | Load V… `v50.enfcap` → Load I… `i50lag.enfcap` → **Analyze** | The READOUT is a COMPACT list at top-left — every value on its label's line (no giant spread); P **250 mW**, Q **433 mVAR**, phi **-60** |
| 4 | Resize the window (drag an edge) | The phasor **re-centres and resizes live** — never left behind small/off-centre |
| 5 | **Tools → Run self-test…** | `Failed: 0` → reply "green 1389/0" (pure UI round — count unchanged) |

## Previous card — R131 (E4.1 UI: confirmed by ENF's screenshot — all readout goldens correct; the layout bugs are what R132 fixes)

| # | Action | Expected |
|---|--------|----------|
| 1 | Close the exe → clean bin/obj → **Rebuild** → launch | Clean build; the rail gains an "AC Power Analyzer" row |
| 2 | **Signal Lab** → preset chip **Pure sine 1 kHz** → set **Sample rate (Hz) = 1024**, the tone row **Frequency = 50, Amplitude = 1, Phase = 0**, **Duration (s) = 1** → **Record** → **Save .enfcap…** → `v50.enfcap` (Desktop) | Record status: "recorded: 1024 retained samples" |
| 3 | Same but the tone **Phase = -60** → **Record** → **Save .enfcap…** → `i50lag.enfcap` | 1024 samples; saved (the current lags 60°) |
| 4 | Instruments → **AC _Power Analyzer…** → **Load V…** `v50.enfcap` → **Load I…** `i50lag.enfcap` → **Analyze** | Readout: P **250 mW**, S **500 mVA**, Q **433 mVAR**, PF **0.5**, DPF **0.5**, phi **-60**, THD ~0, fundamental **50 Hz**, block 1,024 @ 1.02 kHz |
| 5 | Look at the phasor | The I arrow hangs **60° below** the V arrow; caption "I lags V by 60° — inductive (Q > 0)" |
| 6 | current limits → **IEC 61000-3-2 Class A** → **Analyze** | Gate line: "PASS — …: every measured order within its limit."; the table shows PASS rows for the measured orders |
| 7 | THD limit (%) → **5** → **Analyze** | Gate line appends "THD I 0 % vs 5 % limit: PASS." |
| 8 | **Tools → Run self-test…** | `Failed: 0` → reply "green 1389/0" (pure UI round — count unchanged) |

## Previous card — R130/R130b (confirmed — self-test clean per ENF after catch #32)

## Previous card — R129 (E4.1 core: confirmed — self-test clean per ENF)

## Previous card — R128 (E3.6 UI: confirmed on real data — the sine's band charges cancel to ~0, the unclassified row caught the 100 crossing samples, A/B PASS +0 %; self-test 1367/0)

| # | Action | Expected |
|---|--------|----------|
| 1 | Close the exe → clean bin/obj → **Rebuild** → launch | Clean build; the rail gains a "Power Profiler" row |
| 2 | Instruments → **IoT _Power Profiler — states · battery · A/B…** | The window opens: bands editor (sleep/active preset), battery form, A/B panel |
| 3 | **Load .enfcap…** → `GoldenCaptures\sine_1khz.enfcap` | Status: `Loaded — 1,000 samples @ 100 kHz (treated as amps)` |
| 4 | Replace the bands with two lines: `low, -1, 100m` and `high, 300m, 1` → **Analyze** | The chart shows the sine with alternating segment bands; the table shows 2 states; the summary shows the mean |
| 5 | **Estimate life** (defaults 10u / 100 / 300u / 1000) | `avg 10.35 uA → life 4026.85 days (11.0 years)` (the mirrored golden) |
| 6 | **Set current profile as baseline** → **Compare** | `PASS` with both states at `+0.0% ok` |
| 7 | Change the `high` band's min to `400m` → **Analyze** → **Compare** | The high state shows a real delta — the A/B machinery on live data |
| 8 | **Tools → Run self-test…** | `Failed: 0` → reply "green 1367/0" (pure UI round — count unchanged) |

## Previous card — R126 (E3.5: confirmed — self-test 1346/0 + the scipy MAT round-trip on ENF's real export; VCD untried in Vivado yet)

| # | Action | Expected |
|---|--------|----------|
| 1 | Close the exe → clean bin/obj → **Rebuild** → Tools → Run self-test… | `Failed: 0` → reply "green 1346/0" (12 new export checks) |
| 2 | Instruments → **Logic Analyzer** → Capture (any source) → **Export VCD…** | A `.vcd` file is written; the hint shows "VCD saved — … (N lanes @ … Hz)" |
| 3 | Open the `.vcd` in GTKWave (or any VCD viewer) — *optional* | The lanes appear as signals D0.. with correct timing |
| 4 | Instruments → **Oscilloscope** → run/trigger → **Export…** → filter **MATLAB matrix (*.mat)** → save | Hint: "Exported N channel(s) -> ….mat (MATLAB Level 5)" |
| 5 | *(needs Python)* `python -c "import scipy.io as s; print(s.loadmat(r'D:\path\scope.mat'))"` — or open it in MATLAB | The channels + `sample_rate` + `t0` load cleanly |

## Previous card — R125 (E3.4 complete; card steps 2-4 = the Open in Python hands-on, still untried)

| # | Action | Expected |
|---|--------|----------|
| 1 | Close the exe → clean bin/obj → **Rebuild** → Tools → Run self-test… | `Failed: 0` → reply "green 1334/0" (12 new notebook checks) |
| 2 | **Tools → Open in _Python — generate a notebook…** → pick any `.enfcap` (e.g. `GoldenCaptures\sine_1khz.enfcap`) | A dialog shows the created paths: `sine_1khz.ipynb` + `sine_1khz.enfcap.py` next to the data file |
| 3 | In the dialog press **No** (skip Jupyter), then in a terminal: `python "…\sine_1khz.enfcap.py"` | Prints the capture summary, rate/min/max/mean/rms — and the matplotlib note if it is not installed (no crash) |
| 4 | Repeat step 2 with the `.enfsession` file | `session_min.ipynb` created; its script prints both captures, channels and the results |

## Previous card — R124 (confirmed green on ENF's machine: 12/12 Python + 1322/0 C#)

| # | Action | Expected |
|---|--------|----------|
| 1 | Close the exe → clean bin/obj → **Rebuild** → Tools → Run self-test… | `Failed: 0` → reply "green 1322/0" (the SDK adds no C# checks; only the build tag changed) |
| 2 | *(needs Python 3.8+)* `cd D:\Projech_OcsFFT\git3` then `python sdk\python\test_reader.py` | `OK` — 12 tests (goldens mirrored from the C# suite; NumPy test skips gracefully without NumPy) |
| 3 | *(optional)* `set PYTHONPATH=sdk\python` then `python -m enf OcsFFT_Solution\src\OcsFFT.Core\SelfTest\GoldenCaptures\session_min.enfsession` | The full session inspection: name, 2 captures with channels, config, the PASS/informational results, checksum verified |

## Previous card — R123b (confirmed green on ENF's machine: mask verdict + no freeze; self-test confirmed 1322/0)

| # | Action | Expected |
|---|--------|----------|
| 1 | Close the exe → clean bin/obj → **Rebuild** → launch | Clean build |
| 2 | Instruments → **Oscilloscope**; Mode = **Triggered** | Trace runs, windows refresh |
| 3 | **WAVEFORM MASK** → tick **enable** (default `-200u, 800u, -4.0, 4.0`) | Status `PASS — N in-mask samples` (green); red envelope + shaded band on the chart — **and the app stays responsive** |
| 4 | Change the segment to `0, 100u, -0.1, 0.1` and LEAVE IT RUNNING 30+ s | Status `FAIL — n of m … OUT (first @ …)` (red), ✕ markers — **NO freeze, RAM stable in Task Manager** |
| 5 | While the mask FAILs, drag the A/B cursors | Cursors stay visible (the mask no longer wipes them) |
| 6 | If CH3/CH4 are enabled: their traces stay visible | The mask envelope no longer replaces CH3/CH4 |
| 7 | Bad line (`foo`) → status | `INVALID — line 2: …` (plain-language) |
| 8 | FFT Analyzer → Demo → Analyze → IEC table | Bars + every-order verdict (confirmed working on ENF's machine) |
| 9 | **Tools → Run self-test…** | `Failed: 0` → reply "green 1322/0" |

## Previous card — R123 (E3.1 UI — steps 1-3 ran; step 4 froze: catch #27)

| # | Action | Expected |
|---|--------|----------|
| 1 | Close the exe → clean bin/obj → **Rebuild** → launch | Clean build |
| 2 | Instruments → **Oscilloscope**; in HORIZONTAL/ACQUISITION set Mode = **Triggered** | A trace runs, windows refresh (trigger-centred) |
| 3 | In the channels tab scroll to **WAVEFORM MASK — pass/fail (E3.1)** → tick **enable** (channel CH1, default segment `-200u, 800u, -4.0, 4.0`) | Status: `PASS — N in-mask samples` (green); the chart shows two envelope lines + a shaded band over the segment span |
| 4 | Edit the segment to `0, 100u, -0.1, 0.1` → wait one window | Status turns red: `FAIL — n of m in-mask samples OUT (first @ … s, … V)`; ✕ markers appear at the failing samples |
| 5 | Type a bad line (`foo`) → status | `INVALID — line 2: expected 'start, end, min, max'…` (plain-language, never a crash) |
| 6 | Untick **enable** | Overlay and markers disappear; status `mask off` |
| 7 | Instruments → **FFT Analyzer** → **Demo signal** → **Analyze** | The spectrum renders |
| 8 | In HARMONIC LIMITS pick **IEC 61000-3-2 Class A (H3..H13)** | One dB bar per harmonic order appears on the spectrum; the verdict lists H3..H13 (each ✓ / ✗ / `not measured ·`) + overall PASS/FAIL + the unit note |
| 9 | **Tools → Run self-test…** | `Failed: 0` → reply "green 1322/0" (pure UI round) |

## Previous card — R122c (catch #26: the load path)

| # | Action | Expected |
|---|--------|----------|
| 1 | Close the exe → clean bin/obj → **Rebuild** → launch the app | Clean build |
| 2 | Instruments → Test _Sequences… → **Load…** → pick the saved `enf-test.html` (use the "All files" filter) → **Validate** | Status turns red: `INVALID — Line 1: not a mapping entry (expected 'key: value' or '- item') — got '<!DOCTYPE html>'.` — a plain-language refusal, NO crash dialog |
| 3 | Reset the editor to the example (reopen the window), edit anything → **Save sequence…** → `my-seq.yaml` → **Load…** it back → **Validate** | Green `Valid — 5 step(s)…` — the save/load round-trip works |
| 4 | **Run ▶** on the preloaded example | `PASS — 5 step(s), 0 fail, 0 error` (regression) |
| 5 | **Tools → Run self-test…** | `Failed: 0` → reply "green 1322/0" (or paste the FAILURES block) |

## Previous card — R122 (E3.2/E3.3 UI: Test Sequences window; steps 1-6 confirmed by ENF's run)

| # | Action | Expected |
|---|--------|----------|
| 1 | Close the exe → clean bin/obj → **Rebuild** → launch the app | Build is clean; the app starts |
| 2 | **Instruments → Test _Sequences — YAML ATE · HTML report…** | The window opens; the editor is PRELOADED with `sine-check` (5 steps: acquire/measure/assert/mask/report); the instrument rail gains a "Test Sequences" row |
| 3 | Click **Validate** | Status turns green: `Valid — 5 step(s) · 100,000 Hz · 10,000 samples` |
| 4 | Click **Run ▶** (or Ctrl+Enter) | Summary: `sine-check: PASS — 5 step(s), 0 fail, 0 error` (green); the table shows 5 rows, all `pass`; a chip `vpp1 = 6.6` |
| 5 | In the editor change `limit: 6.6` → `limit: 5.0` → **Run ▶** again | Summary: `FAIL — 5 step(s), 1 fail` (red); the assert row is red with `OUT OF LIMITS`; the other rows stay green |
| 6 | Click **Save HTML report…** → save as `enf-test.html` on the Desktop → open it in a browser | Status: `Report saved — …`; the browser shows the FAIL banner, all 5 step rows and the failing detail — one self-contained file |
| 7 | Click **Load…** → pick any `.yaml`/`.txt` file | The editor is replaced with the file's text |
| 8 | Type `bogus: 1` as the FIRST line → **Validate** | Status turns red: `INVALID — Unknown top-level key 'bogus'…` (never a silent misparse) |
| 9 | **Tools → Run self-test…** | `Failed: 0` → reply "green 1319/0" (pure UI round — count unchanged) |

## Open card — R118 (2.5 UI: pattern search + auto-detect, ~2 minutes)

| # | Action | Expected |
|---|--------|----------|
| 1 | Close the exe → Rebuild (clean bin/obj) → Tools → Run self-test… | `Failed: 0` → reply "green 1241/0" |
| 2 | Workbench → Logic Analyzer | the LA window opens |
| 3 | Source = "UART demo ('ENF' D0 / 'OCS' D1)" → Capture | lanes appear; hint silent |
| 4 | Click **Auto-detect** | hint: "Auto-detect: UART on D0: ~… baud … — decoder mapping applied; press Decode." |
| 5 | Press **Decode** | rows appear (E N F / O C S bytes) |
| 6 | Pattern box: `ENF` + Enter | SearchStatus "1/1 @ …s D0"; the row is selected; the chart zooms to it |
| 7 | Pattern box: `45 4E 46` + Enter | the same match (hex == text) |
| 8 | Pattern box: `ZZ` + Enter | "0 matches" (read as text, honestly absent) |
| 9 | Source = "SPI demo (…)" → Capture → **Auto-detect** | hint: an SPI guess (CLK/CS/data) + mapping applied |

If every row matches, reply "card R118 OK"; otherwise the row number + what you saw.

## Previous card — R116d (SCPI console smoke, ~1 minute)

| # | Action | Expected |
|---|--------|----------|
| 1 | Tools → Run self-test…, wait for the end | `Failed: 0` (green 1217/0) — or paste the FAILURES block |
| 2 | View → SCPI Console… | the console opens, scope window appears |
| 3 | type `ACQuire:SRATe 2.5E6` + Enter | `(no response)`, no error line |
| 4 | type `ACQuire:SRATe?` + Enter | `2500000` |
| 5 | type `ACQuire:RUN` + Enter | `(no response)`; the scope starts running |
| 6 | wait ~2 s, type `MEAS:VOLT:DC? CH1` + Enter | a number near 0 (NOT 9.91E+307) |
| 7 | type `ACQuire:STOP` + Enter | `(no response)`; the scope stops |
| 8 | close the console | — |

If every row matches, reply: "card R116d OK". If a row differs, reply the
row number + what you saw.

**R282at-B8 — بنچ راستی‌آزمایی پس از موج ایجنت (طوفان بازنویسی + تیک رانگ‌های بزرگ + سیم):** سه پرامپت ایجنت روی بنچ لاغر ۴۶۳خطی سه معما را پین کرد: (۱) **طوفان خودخور** — دو فریز خودجوش در 100k/50ms بدون هیچ ورودی (‏t=27 با `upd=254`، t=33 با `upd=544, tf=1` — نخ UI در حلقهٔ ~۲۷۲ پاس/ثانیه بازنویسی زنده بود در حالی که تیک Normal و heartbeat گرسنه ماندند؛ pmax≤1.5ms، dmax~11، gen2≤1، lag=0)؛ (۲) **تیک رانگ‌های بزرگ** — ‏`utk=257-270ms` در 1s/5s (fps 7-9 لحظهٔ عبور sweep)؛ (۳) **سیم** — فینال ران 2M: ‏۲۸ dseq gap + ‏۳۳۷,۲۵۹ نمونهٔ unaccounted (۰.۲۷٪)، اولین غیرصفر تاریخ بنچ‌ها. ابزار تریاژ هم دو یافتهٔ dwell اضافه کرد: رانگ 0.2ms در **کل ۵۴ ردیف** خود `ser=454-456k` نگه می‌دارد (۲۸× سقف fold — مسیر dense/sinc، نه ترنزینت) و یک ردیف `srs=123ms` در رانگ 1ms (نقض سقف ~49ms). این کارت **بعد از لند فیکس‌های B8** اجرا شود.

| # | Action | Expected |
|---|--------|----------|
| B15 | **Dwell ماتریسی (2ch):** ‏100k/50ms به‌مدت ۶۰ثانیه، سپس 1M در 1s/div و 5s/div هرکدام ۱۰ثانیه dwell | بدون فریز خودجوش؛ ‏`cint=` هر سطر ≈ 1.00s (شمارنده‌ها دیگر بازهٔ کش‌شده می‌خوانند) و نرخ واقعی ‏`upd`/(2×cint) ≤ ~120/s؛ ‏`tf` ≥ 20/s همه‌جا؛ در 1s/5s: ‏`fps` ≥ 25 و ‏`utk` بسیار زیر 270ms (مرتب‌سازی میانه از مسیر داغ حذف شد) |
| B16 | **رگرسیون مثلث:** ARB 100kHz فعال، جاروی 20µs تا 200ms/div با dwell کوتاه در هر پله | سیگنال سینوسی درست (نه مثلثی) در همهٔ پله‌ها؛ ‏`ser` ≈ نمونه‌های اسپن (stride-1 در ریزها)؛ در 0.2ms دقیقاً ۴۵۴-۴۵۶ **نقطه** (واحد FormatRate: زیر ۱۰۰۰ بدون k — ادعای «454k» خطای واحدِ خودمان بود، قانون B7 از اول برقرار بود) |
| B17 | **بقا:** فرود سریع knob از 5s تا 5µs و بالعکس در 1M، ‏۱۰ بار | صفر کرش؛ census پیوسته؛ finals هر ران: ‏`dseq gaps=0`، ‏`unaccounted=0` |
| B18 | **ماتریس توقف:** Run→Stop، Run→بستن پنجره، Run→Single، تعویض trigger وسط ران، Stop بلافاصله بعد از Start | هر مسیر تمیز می‌ایستد (finals valid، بدون هنگ؛ join فقط در TeardownDevice) |
| B19 | **خاک ۱۰دقیقه‌ای:** 2ch/1M در 50ms/div بدون دست زدن | بدون فریز/کرش؛ ‏`lag=0`؛ ‏`gen2` ≤ 1/s؛ رشد نداشتن `duty` |
| B20 | **FFT زنده ۶۰ثانیه:** بلوک 131072 روی ران rolling | فریم‌ها می‌آیند؛ ‏`gen2` پایدار (نه صعودی)؛ بدون چسبندگی پنجرهٔ FFT |
| B21 | **تریاژ:** لاگ را کامیت کن و اجرا کن: ‏`python3 tools/bench_triage.py docs/logs/bench-…-Nlines.log` | خروجی جدول رانگ‌ها + outliers + پذیرش B7 + سیم؛ ‏`ser` همه‌جا به «نقطه» خوانده می‌شود (قانون واحد B8) و STORM نرخ واقعی upd/(2×cint) را چاپ می‌کند؛ مقایسه با بنچ B7 (463 خط) |
| B23 | **Rejoin کانال:** ران rolling 2ch در 1M → کانال ۲ را خاموش کن، ~۱۵ ثانیه صبر، روشن کن (۲-۳ بار تکرار؛ پنجره‌های بزرگ هم امتحان شود) | سریِ منجمد کانال خاموش بعد از عبور از آستانه از نمای زنده خارج می‌شود (چیز کهنه‌ای روی صفحهٔ زنده نمی‌ماند)؛ با روشن‌شدن، کانال در **یک census** به لبهٔ زنده برمی‌گردد (`stall=H/R` در لاگ: مخفی‌شده/بازپیوسته)؛ `xdrift` بعد از rejoin باید ~۰ شود (نه ۱۴ ثانیه +۱۰۰۰ms/s) |
| B27 | **تمایزدهندهٔ محرک (بدون بیلد جدید):** دو اجرای جدا — (الف) فقط خاموش/روشن کانال در پنجرهٔ 5s/div، **بدون حتی یک بار چرخش knob**، ۵ دقیقه؛ (ب) فقط چرخش شدید knob در پنجره‌های 1-2s، **بدون دست زدن به کانال‌ها**، ۵ دقیقه | کدام اجرا کرش کرد = محرک واقعی: (الف) → مسیر toggle/restart؛ (ب) → churn ریتارگت mirror/FIFO. اگر هیچ‌کدام تک‌دستی کرش نکرد → ترکیبِ دو، هم‌افزایی churn را نشان می‌دهد. این عدد بعد از ‏!verifyheap، طراحی دورزدن (retarget law) را می‌سازد |
| B28 | **بنچ پذیرش FIFO-ONCE (پس از پچ B13 — طرح ایجنت۳):** «واحد churn» = در یک ران rolling دوکاناله در 1M جریان، از پنجرهٔ 1s/div: چرخش knob به 2s/div ← برگشت به 1s/div ← خاموش‌کردن کانال ۲ ← روشن‌کردن آن (هر ۴ حرکت = ۱ واحد؛ در لاگ = دو خط Timebase knob + یک stall=H/R). **۱۰۰ واحد × ۳ سشن تازه** (بستن کامل برنامه بین سشن‌ها؛ سشن ۱ و ۲ با رندرر GPU، سشن ۳ با رندرر نرم‌افزاری از Settings — پوشش هر دو بازوی A/B) | صفر کرش/مرگ در هر ۳ سشن؛ finals هر ران: ‏`dseq gaps=0` و `unaccounted=0` (بدون drop/گپ سیم)؛ **هر خط run-start و هر خط knob چاپ `fifo=2.10Mpts fixed`** (سقف ثابت — دیگر عدد پنجره‌ای نیست)؛ بدون فریز ناوبری (`fgap=` کوچک)؛ `mem=` پایدار (جهش ~67MB در شروع هر ران مجاز است — هزینهٔ یک‌بارهٔ FIFO-ONCE)؛ پذیرش آماری: ۹۰۰ واحدِ صفرِ مرگ → p<0.0033 به‌ازای واحد (۹۵٪ یک‌طرفه). اگر حتی یک مرگ آمد: همان لحظه کارت B26 (!verifyheap) روی همان پروسه |
| B29 | **بازجویی دمپِ آفلاین (‏`C:\OcsFFT-Crash\B13-first-stop.dmp` — موجود، ~1GB):** WinDbg را باز کن → File → Start debugging → **Open dump file** → همان مسیر. بعد در خط فرمان پایین، به همین ترتیب: ‏`.logopen C:\OcsFFT-Crash\B13-dump-transcript.txt` (کل خروجی از این به بعد داخل فایل می‌رود) → `.symfix` → `.reload` → `.loadby sos clr` → سپس: ‏**`.exr -1`** (رکورد exception — اگر خالی/نبود یعنی دمپ پیش از مرگ گرفته شده؛ بازم مفید است) · `r` · `k` · `!analyze -v` · `!clrstack` · **`!verifyheap`** (روی دمپ ~۱GB چند دقیقه طول می‌کشد — صبر کن؛ خطوط ‏`object <address>: bad method table` = نام نوعِ قربانیِ overrun) · `!eeheap -gc` → در آخر `.logclose` | فایل transcript کامل بفرست/کامیت شود (متنش کوچک است؛ خود دمپ ~1GB **هرگز** وارد Git نشود). ماتریس تفسیر: کارت B26. خروجی !verifyheap = نوعِ اولین آبجکت خراب = محلهٔ قاتل؛ !analyze -v = ماژول و آفستِ انفجار (با نقشهٔ ModLoad: انتظار داخل clr.dll در RVA ~0x91b5e) |
| B30 | **ماتریس افتراق سه‌سوءظنی (پس از حکم B29):** **(الف) ۵ دقیقه، روی همان دمپ:** اگر WinDbg باز است همان‌جا، وگرنه File → Open dump file → `C:\OcsFFT-Crash\B13-first-stop.dmp`؛ سپس: ‏`.logopen C:\OcsFFT-Crash\B30-followup.txt` → `!dumpobj 000002cc188a9df0` (نوع و اندازهٔ آخرین شیءِ سالم — اگر size=536 و نوعش آرایه بود، همسایهٔ فساد شناخته می‌شود) → `dq 000002cc188a9df0 L40` و `dq 000002cc188aa000 L20` (الگوی بایت‌های اطراف: زمان‌های صعودی ~167s = ستون x؛ ولتاژهای نوسانی ±3V = ستون y؛ ASCII = متن) → `.logclose` و فایل را بفرست. **(ب) تست دات‌نت:** الان CLR = ‏4.8.9310.0 = ‏4.8.1 RTM آگوست ۲۰۲۲ بدون CU؛ آخرین Cumulative Update دات‌نت ۴.۸.۱ را نصب کن (Windows Update یا KB Catalog؛ چک: `(Get-Item C:\Windows\Microsoft.NET\Framework64\v4.0.30319\Clr.dll).VersionInfo.FileVersion` باید از 4.8.9310.0 جلو بزند) → همان بنچ churn ران ۲ سشن؛ اگر باز مرد → CLR به‌عنوان فاسدکننده مرده. **(ج) تست x86:** csproj را فقط لوکلی (بدون کامیت) به ‏`<Prefer32Bit>true</Prefer32Bit>` تغییر بده → بیلد → همان بنچ churn (حافظه با FIFO-ONCE سقف‌دار است، در ۳۲بیتی+LAA جا می‌شود)؛ اگر x86 زنده ماند جایی که x64 مرد → overrun در کتابخانهٔ native-X64 (VXccelEngine2D) محکوم؛ اگر x86 هم مرد → فساد مستقل از bitness | فایل‌های transcript هر سه قسمت؛ حکم هر سوءظن با عدد. (د) — راند بعدِ محصول: خاموش‌کردن extreme resamplers (~۱۵ خط، پلهٔ ۲ نردبان ایجنت۱) اگر (الف) ستون‌های ریسمپل را نشان داد |
| B31 | **بنچ شناساگر UIA + کنترلِ «بدون دیباگر» (پس از بیلد B14):** اصلاح شد — ابزار ریموتی وجود ندارد؛ همهٔ مرگ‌های شناخته‌شده زیر دیباگرِ وصل‌شده رخ داده‌اند (VS یا WinDbg) و در کل تاریخ یک بنچِ EXE-تمیز هرگز اجرا نشده. (۰) `git pull` + بیلد تازه. (۱) **سشن ۱ — بدون هیچ دیباگر:** مستقیم `bin\Debug\net472\Enf.OcsFFT.App.exe` را دابل‌کلیک کن (VS باز نباشد/attach نباشد، WinDbg هم نه) → همان بنچ churn کارت B28 (۱۰۰ واحد). (۲) **سشن ۲ — با VS مثل همیشه:** همان بنچ (۱۰۰ واحد) زیر VS با دیباگ همیشگی. (۳) هر دو لاگ را بفرست. **تفسیر:** سشن ۱ زنده + سشن ۲ مرگ → دیباگر/ابزار XAMLِ VS عامل هم‌راه (مسیر جدید تحقیق)؛ هر دو مرگ → زهر مستقل از دیباگر (B30-ب/ج ادامه)؛ هر دو زنده → این الگوی churn محرک نبود یا مهار B14 کافی بود. خطوط `automation peer ask #` (اگر بیایند) می‌گویند چه چیزی، کِی، زیر کدام سشن درخت را می‌پیمود |
| B32 | **مشاهدهٔ ساخت‌یافتهٔ آفست X (در همان سشن معمولی، هر وقت دوباره دیدی):** (۱) لحظه‌ای که آفست محور بین دو کانال را روی صفحه دیدی، بدون دست زدن به چیزی: منوی **Tools → Copy performance census** را بزن و خروجی را نگه دار/بفرست (همان لحظهٔ علامت، با همهٔ مترها). (۲) این عددها را یادداشت کن: نرخ نمونه (kS/s یا MS/s)، ‏s/div فعلی، حدود آفست به ثانیه (از کدام x تا کدام x هر کانال کشیده شده)، و چند ثانیه از Run گذشته بود که diverge کرد. (۳) اگر راحت بود: یک بار با 100kS/s و یک بار با 1MS/s تکرار کن (شروعِ واگرایی ~5-6s وابسته به نرخ است یا نه — این عدد، قانونِ mirror-cap را از قانونِ sick-threshold جدا می‌کند). (۴) ضمناً نتیجهٔ سشن بدون دیباگر (کارت B31 سشن ۱) را هم صریح بگو: کرش کرد یا ۱۰۰ واحد سالم ایستاد؟ | خروجی census همان لحظه + ۴ عدد؛ اینها ورودی مستقیم موج B15 هستند (ایجنت۱ به قانون سرمشق نیاز دارد). بدون این اعداد، راند نظریه نمی‌سازد (قانون R282c) |
| B33 | **بنچ پذیرش «یک پاس، یک لنگر» (پس از بیلد B16):** (۰) `git pull` + بیلد تازه. (۱) **سشن آفست — همان تنظیم مشاهدهٔ خودت:** ‏1MS/s، دوکاناله، ‏500ms/div، بدون خاموش/روشن کانال، ~۶۰ ثانیه؛ انتظار: آفست چشمی CH1-CH2 (شروع‌های نابرابر) **از بین رفته**؛ در census فیلد تازهٔ `xs=` روی **~0ms** می‌ایستد (قبل از فیکس ~100-122ms می‌خواند)؛ ‏`xe=`/`xdrift=` مثل قبل 0-4ms. (۲) **سشن قانون پوشش (عدد ایجنت۳):** ‏100kS/s، پنجرهٔ 100s/div؛ CH2 را ~۱۰ ثانیه خاموش کن و روشن؛ انتظار: فیلد `xo=` حدود طول حفره (~۱۰s) را چاپ کند تا وقتی حفره در ring مانده و بعد بیفتد — این «قانون پوشش» است (رفتار صادقانه، تصمیمِ نمایشش در B17). (۳) **رگرسیون churn:** همان بنچ استاندارد ۱۰۰ واحدی کارت B28 | (۱)+(۳) سبز → راند بسته؛ اگر در (۱) هنوز آفست چشمی بود ولی `xs=0ms` → آفست از خانوادهٔ دیگری است (فوریت: گزارش با عکس/توضیح، بدون کارت جدید)؛ اگر کرشی آمد → کارت B26/B29 همان لحظه |
| B34 | **بنچ پذیرش برش نردبان (پس از بیلد B18):** (۰) `git pull` + بیلد تازه. (۱) **همان دستور قاتل:** در 100kS/s دوکاناله rolling، همان نردبان برق‌آسای ۸پله‌ای که دوبار کشت (از 2ms تا سقف نردبان — که حالا 1s/div است — در زیر یک ثانیه، چند بار بالا و پایین، با برگشت‌های فوری) × ~۲۰ تکرار | انتظار: سقف نردبان دیگر 2/5/10s نیست (slider تا 1s/div می‌رود)؛ **صفر کرش** — دامنهٔ over-cap زیر 419kS/s غیرقابل‌دسترس شده؛ census سالم؛ `xs=~0ms` همه‌جا. (۲) رگرسیون سریع: یک سشن 1M مثل همیشه (چند دقیقه churn) | اگر کرش آمد: یعنی محرک خودِ چرخش سریع knob است نه پنجره‌های بزرگ → کارت B26/B29 همان لحظه + گزارش؛ اگر سبز → دامنهٔ مرگ بسته شد و راند بعدی B17 است (مسیر rebuild پوزیشن X) |
| B35 | **بنچ پذیرش قانون پوزیشن X (پس از بیلد B17):** (۰) `git pull` + بیلد تازه. (۱) **جاروی پوزیشن X — همان مسیر مرگِ قدیمی:** ران rolling دوکاناله (هر نرتی)، اسلایدر Pos X کانال ۱ را از −5 تا +5 div با قدم‌های 0.1 جارو بزن (بالا و پایین، چند رفت‌وبرگشت = ده‌ها قدم)؛ همین کار را روی Math Pos X هم بکن | بدون کرش/فریز؛ جابه‌جایی نرم trace در بازنویسی بعدی (≤ کوانتوم رفرش)؛ ‏`mem=` پایدار ( دیگر جهش ۶۷MB در هر قدم نیست)؛ ‏`xs=~0ms`؛ بعد از جارو، پن به عقب = تاریخچه سالم (truncation مرده) | (۲) **چک هم‌ترازی نسبی:** ‏CH1 روی +0.2 div → trace آن باید ۰.۲ division راست‌تر از CH2 بنشیند؛ کرسر روی هر دو کانال باید فاز واقعی را بخواند (کراس‌چنل = همان زمانِ داده) | (۳) **رگرسیون churn:** بنچ استاندارد ۱۰۰ واحدی کارت B28 | همه سبز → راند بسته؛ کرش → لاگ + همان لحظه گزارش |
| B36 | **بنچ پذیرش B20 (اصلاحات ایجنت‌های خارجی):** (۰) `git pull` + بیلد تازه. (۱) **تکرار سناریوی ران مرگ ۱M:** ران rolling دوکاناله 1M + چرخش نردبان (مثل بنچ آخر) حداقل ۲-۳ دقیقه؛ زیر بارش wire-gap طبیعی | بدون کرش؛ ‏`bw=0` در همهٔ سرشماری‌ها (شمارندهٔ chunkهای پس‌رو — قانون anti-backward برقرار)؛ ‏`ep=` فقط با gap واقعی بالا می‌رود و پایین می‌آید (epoch صادقانهٔ رو به جلو)؛ ‏`xs=~0`؛ ‏`heal=0` در حالت پایدار | (۲) **تست مسیر mode-return:** وسط ران 1M برو X-Y (یا Persistence) و برگرد Y-T | trace تمیز restart می‌شود (scrollback تازه)، بدون vanish/کرش؛ دفعهٔ بعد که کرش کرد این مسیر دیگر مظنون نیست | (۳) **رگرسیون نردبان 100k:** یک رفت‌وبرگشت کامل | سبز مثل بنچ قبل | (۴) اختیاری: قطع‌ووصل کوتاه کابل دستگاه برای ایجاد gap عمدی | ‏`bw=0` بماند (gap رو به جلو = epoch تازه، نه chunk پس‌رو) | همه سبز → یافته‌های ایجنت‌های خارجی بسته؛ کرش در ران 1M → لاگ همان لحظه |
| B37 | **بنچ پذیرش B21 (موج دوم ممیزی):** (۰) `git pull` + بیلد تازه. (۱) **تکرار سناریوی مرگ 1M:** ران rolling دوکاناله 1M + نردبان (مثل بنچ آخر) چند دقیقه؛ زیر بارش wire-gap طبیعی | **مرگ دیگر بی‌صدا ممکن نیست:** یا سبز، یا لاگ خط نامدار (`Drain tick fault #…` یا `Stream pump — thread fault`) + توقف مرتب؛ ‏`bw=0`؛ ‏`ep=` فقط با gap واقعی | (۲) **تست عملکرد Pos-X (قانون کامل‌شده):** وسط ران rolling، ‏Pos X کانال ۱ را +0.2 div بگذار | trace کانال ۱ باید **۰.۲ division راست‌تر** از کانال ۲ بنشیند (تک‌بار اعمال — دیگر خنثی نیست)؛ برگشت به صفر = برگشت trace؛ کرسر cross-channel فاز واقعی | (۳) **رگرسیون:** نردبان 100k یک رفت‌وبرگشت + جاروی Pos-X (کارت B35) | سبز | (۴) اختیاری (صفر کد، فقط اگر خواستی): در دمپ موجود B13 دستور `~*k` را بزن و ببین هیچ نخی داخل بازهٔ VXccel نبود | هر نتیجه فقط ثبت می‌شود — کسی دنبالش نمی‌دود |
| B38 | **بنچ پذیرش B22 (سیستم دیاگ خودت + فیکس‌های گزارش چهارم):** (۰) `git pull` + بیلد تازه. (۱) **فعال‌کردن آپشن:** منوی Tools ← تیک **Runtime debug trace (ScopeDiag)** | لاگ خط `ScopeDiag — ARMED` بزند؛ بستن و بازکردن برنامه ← تیک باید سرِجایش باشد (ماندگاری marker) | (۲) **ران عادی:** ران rolling + چند قدم نردبان + یک بار Pos-X | سرشماری هر ثانیه `diag=N site1=.. site2=..` بدهد؛ fps نباید محسوس بخورد (وقتی تیک خاموش است هزینه صفر است — یک ران هم با تیک خاموش مقایسه کن) | (۳) **سناریوی مرگ 1M:** مثل همیشه با نردبان | اگر مرد بی‌صدا: لاگ تا لحظهٔ مرگ `diag=` دارد — آخرین ردیف‌ها را بفرست (جا مانده‌ترین سایت‌های آخر = صحنهٔ جرم)؛ اگر خطا کرد: `ScopeDiag FAULT DUMP` با ۲۵۶ رویداد آخر + `Drain tick fault #` می‌آید | (۴) **چک حفرهٔ صادقانه:** با گپ سیم طبیعی، ‏`wire-anchor` در diag ظاهر شود (اختلاف لنگر = طول حفره — باگ F1 قدیمی حالا دیده و درست می‌شود) | (۵) **تست overview:** هنگام ران، نماییار (minimap) باید بدون خطا و بدون فریز رفرش شود (حالا زیر gate است) | همه سبز → سیستم دیاگ operational؛ هر مرگ بعدی حداقل یک ردِ ۲۵۶رویدادی دارد |
| B39 | **پذیرش B23 (بیلد سبز + قانون batch):** (۰) `git pull` + بیلد تازه | **Error List باید کاملاً سبز باشد** — نه CS، نه MC، نه CS0414؛ اگر چیزی ماند همان لحظه متن کاملش را بفرست | (۱) اجرا و راستی‌آزمایی سریع که رندر سالم است (یک ران rolling کوتاه + نردبان) — قانون SuspendUpdates روی مسیر داغ است، هر آنومالی بصری فوری گزارش شود | (۲) سپس کل کارت **B38** (که به‌خاطر بیلد شکسته هنوز اجرا نشده): تیک ScopeDiag + سناریوی مرگ 1M + خواندن `diag=` | همه سبز → بنچ B38 حکم‌دار می‌شود؛ ارور باقی‌مانده → متن Error List |
| B40 | **پذیرش B24 (سه ویژگی):** (۰) بیلد تازه + Error List سبز | هر سه باید کار کنند؛ ارور → متن کامل | (۱) **SCPI/TCP:** تیک Tools←«SCPI server (TCP 5025)» → در PowerShell: `python -c "import socket;s=socket.create_connection(('127.0.0.1',5025));s.sendall(b'*IDN?\n');print(s.recv(200))"` (یا telnet) → رشتهٔ هویت برنامه باید برگردد؛ با `RUN` و `MEAS:CHAN1?` هم امتحان کن؛ لاگ باید خط `SCPI: ...` داشته باشد | (۲) **تزریق خطا:** Signal Lab ← یک square بساز ← «Extra noise σ» = 0.05 و بعد Droop=20 و بعد Runt every N=3 → هر سه باید روی trace دیده شوند؛ دوبار Play همان recipe → تصویر یکسان (دترمیتیستیک) | (۳) **Setup & Hold:** تریگر type=«Setup & hold»، ‏CH1=کلاک (square)، ‏CH2=دیتا، ‏Setup/Hold=چند نمونه → Single باید دقیقاً روی نقض‌ها بگیرد؛ دادهٔ ثابت → هرگز نگرفتن | همه سبز → سه ویژگی لند؛ خطا → لاگ + متن |
| B41 | **شکار مرگِ knob (B26):** (۰) بیلد تازه + تیک ScopeDiag روشن | هدف: مرگ سختِ بومی بعد از گردش تایم‌بیس (دو مرگ اخیر هر دو ≤۱ ثانیه بعد از knob، بدون هیچ رد مدیریت‌شده) | (۱) سناریوی مرگ را تکرار کن: در dial 100k و بعد 1M، نردبان تایم‌بیس را بالا و پایین بچرخان (مثل همین لاگ) | (۲) **اگر مرد:** ۱۰ خط آخر لاگ را بفرست — خط `render fence: BEGIN/DONE` نیمهٔ مرگ را نام می‌برد (داخل fold/append یا بعد از push محور = مسیر native/GPU) | (۳) **شاهد خود ویندوز (مهم‌ترین):** ‏Event Viewer ← Windows Logs ← Application ← رویداد «Application Error» (ID 1000) مربوط به OcsFFT.exe در لحظهٔ کرش ← متن **Exception Code** و **Faulting Module** را بفرست (‏0xC0000005=نقض دسترسی، ‏0xC00000FD=سرریز پشته؛ نام DLL قاتل را می‌گوید) | (۴) **آزمون رندرر:** ‏Settings ← Performance ← تیک software render ← ری‌استارت ← همان نردبان — زنده ماند = استک GPU/DirectX با آزمایش محکوم؛ دوباره مرد = قاتل CPU-side | (۵) اختیاری: WER LocalDumps (دو کلید رجیستری) برای dump کامل | هر مرگ از این به بعد نام خودش را دارد |
| B42 | **پذیرش B27 (گیرهٔ لبهٔ زنده + متر cov):** (۰) بیلد تازه | (۱) همان نردبانی که باگ را نشان می‌داد: در 2ms/div بمان و نردبان را بچرخان؛ **اکنون باید کل پنجره پر از سیگنال باشد** (محور دیگر هرگز از داده جلوتر نمی‌رود) | (۲) سرشماری را ببین: `cov=` جدید باید در حالت پایدار ~100% بخواند؛ اگر عددی زیر ~90% دیدی که چشم هم تأیید می‌کند → همان لحظه لاگ را بفرست (متر و چشم با هم قاتل را نام می‌برند) | (۳) فریزها: اگر دوباره ۲ ثانیه‌ای دیدی، دقیقاً همان لحظه چه کاری می‌کردی (استارتاپ؟ zoom؟) + فهرست برنامه‌های VM (اشتراک کلیپ‌بورد/accessibility پاراللز را خاموش کن و مقایسه کن) | (۴) سپس B41 (اگر مرگ knob برگشت: fence + Event Viewer + آزمون software render — حالا آزمون اصلی) | پایدار + cov~100% → این دیباگ بسته می‌شود و معماری جدید طبق اعلام خودت شروع می‌شود |
| B43 | **شواهد کرش بومی، اختیاری:** ابتدا dump موجود با PID، زمان و build همین رخداد را بررسی کن؛ `Enf.OcsFFT.App.exe` و راهنمای `docs/B43_CRASH_EVIDENCE_KIT.md`. برای رخداد آینده فقط با رضایت: WER ‏HKLM، ‏`DumpFolder` از نوع `REG_EXPAND_SZ`، ‏`DumpCount=5`، ‏`DumpType=2`؛ مجوز پوشه و فضای دیسک بررسی شود. | dump و متن تحلیل ممکن است دادهٔ خصوصی داشته باشند؛ پیش از اشتراک بازبینی و از انتشار عمومی پرهیز شود. | Event 1000 و 1023، زمان/PID/نسخه و stack به تفکیک بررسی شوند؛ `c0000005` محل و نوع خطاست، نه علت قطعی. | `analyze-dump.bat` برای net10 به `coreclr` و برای net472 به `clr` متکی است؛ موفقیت symbol/SOS و WER روی Windows باید جدا تأیید شود. | بدون dump یا stack تازه، مقصر و رفع کرش نامعلوم‌اند. |
| B44 | **آزمون‌های پس از کالبدشکافی B31 (هویت باغبان خرابی):** **(آزمون ۱ — تعیین‌کننده — رندر نرم‌افزاری ×۳):** برنامه را کاملاً ببند → در نوار آدرس File Explorer این را paste کن و Enter: `%APPDATA%\ENF\OcsFFT` → فایل `config.json` را با Notepad باز کن → در بخش `"performance"` مقدار `"software_render"` را `true` کن (کلید نبود، اضافه کن؛ بقیه دست نخورد) → ذخیره → برنامه را باز کن → **در ابتدای لاگ این خط باید باشد: `SciChart renderer — SOFTWARE (VisualXccelerator disabled by config).`** (نوشت GPU = سوییچ نگرفته؛ فایل را دوباره چک کن) → همان سناریوی عریض: dial ‏1.00M + پنجرهٔ 10s + فرود سریع 5.5s→2.2s→1.1s→112.5ms → **×۳** → بعد `"software_render": false` و ری‌استارت. **چرا تعیین‌کننده:** کالبدشکافی ثابت کرد کل کد ما safe است و تنها مسیر native فعالِ سنگین، رندر GPU (SciChart→DX11→ترجمهٔ Parallels) بود. رندر نرم‌افزاری یعنی هیچ pinning/upload بومی — اگر ×۳ زنده ماند، باغبان محکوم است و D5 (رندر نرم‌افزاری پیش‌فرض) فوری می‌شود؛ اگر باز در clr.dll مرد، لاگ + دو فیلد Event Viewer را بفرست | **(آزمون ۲ — بعد از آزمون ۱، کنترل‌های ارزان):** ‏(الف) ‏Windows Update → همه را نصب + ریبوت → چک نسخه: `(Get-Item C:\Windows\Microsoft.NET\Framework64\v4.0.30319\clr.dll).VersionInfo.FileVersion` (ب) **آپدیت Parallels Tools** روی مک + آخرین نسخهٔ Parallels Desktop (لایهٔ ترجمهٔ DX11→Metal همین است) — هر بار فقط یکی، وگرنه دو متغیر همزمان عوض می‌شود | (۳) لاگ هر ران را بفرست؛ تحلیل dump انجام شد و آرشیو گشت (`docs/logs/autopsy-2026-10-10-cdb-18236.md`) | **نتیجهٔ A/B ثبت شد (B32): سشن ۱ با رندر نرم‌افزاری هم مرد (بعد از خشن‌ترین ژست knob تاریخ در 100kS/s؛ سشن ۲ آرام‌تر زنده ماند و تمیز خارج شد) → مسیر ترسیم GPU تبرئه، فرضیهٔ خودت (خشونت ژست Time Division) = محرک تأییدشده، و قانون دَوِل پیاده شد: پنجرهٔ اعمالی حداکثر یک‌بار در 350ms، ریزخوانی زنده، آخرین پله همیشه می‌نشیند، متر `dwell=` در خط settle** | **قدم‌های بعدی:** (۱) **dump مرگ امروز:** ‏`C:\OcsFFT-Dumps` حالا باید dump تازهٔ ساعت 13:43:31 را داشته باشد → `analyze-dump.bat` را دوباره اجرا کن و `analysis-*.txt` جدید را بفرست (کالبدشکافی یک مرگِ رندر-نرم‌افزاری: آیا امضای خرابی همان است؟) (۲) **Windows Update** (نصب همه + ریبوت + چک نسخهٔ clr.dll) — حالا اولویت بالاتر دارد چون مظنون CLR-زیر-فشار قوی شد (۳) **آپدیت Parallels Tools/Desktop** — لایهٔ ترکیب WPF (milcore) حتی با رندر نرم‌افزاری از DX و درایور نمایش پاراللز می‌گذرد (۴) بعد از pull: **همان بنچ نردبان با قانون دَوِل جدید** — این‌بار ژست خشن را عمداً تکرار کن (همان wiggle تند) ×۳ و لاگ بفرست تا متر `dwell=` کارکرد قانون را اثبات کند |
| B45 | **مرحلهٔ ۰ مهاجرت دات‌نت + بنچ دَوِل درست + dump تازه:** (۰) `git pull` + بیلد — از این راند هر لاگ خودش را معرفی می‌کند (`build R282.33` در خط اول و `version 0.1.33` در رکوردهای Event Viewer) | (۱) **نصب .NET 10 SDK:** از `dotnet.microsoft.com/download` ← ‏**.NET 10.x SDK (x64)** را نصب کن ← در PowerShell بزن `dotnet --list-sdks` و خروجی‌اش را بفرست (باید نسخهٔ 10 را لیست کند؛ ‏VS را هم آپدیت نگه‌دار) | (۲) **اختیاری همین حالا:** در زیپ SciChart SDK که DLLهای فعلی از آن آمده، پوشهٔ `Lib\net6.0` را به `libs\SciChart\SciChart SDK\Lib\net6.0\` کپی کن (برای مرحلهٔ B لازم می‌شود؛ اگر زیپ را نداری، فعلاً رد شو) | (۳) **بنچ دَوِل — این‌بار درست:** ران rolling طولانی + **ژست knob میان‌ران** (پنجره را حین ران چند بار تند بالا-پایین کن) تا متر `dwell=` در خط‌های `Timebase settled` ظاهر شود ×۳ + یک بنچ عادی نردبان؛ لاگ‌ها را بفرست — این‌بار می‌دانیم کدام بیلد بوده و آیا قانون دَوِل مرگ را قطع کرده | (۴) **dump مرگ 14:24:56:** ‏`C:\OcsFFT-Dumps` باید dump تازه داشته باشد → `tools\diagnostics\analyze-dump.bat` را دوباره اجرا کن و `analysis-*.txt` جدید را بفرست (مقایسهٔ امضا با dump قبلی: آیا باز هم GC + شیء مسیر UDP؟) | (۵) ویندوز به‌روز است (گفتی) — همین ثبت شد؛ متغیر بسته شد |
| B46 | **بنچ B34 — پنجرهٔ زنده + خط هویت:** (۰) `git pull` + بیلد — بیلد = `R282.34` (خط اول لاگ) و `version 0.1.34` (رکوردهای Event Viewer) | (۱) در ابتدای لاگ دنبال خط جدید **`Host identity —`** بگرد — اسم GPU/درایور/VRAM/نسخهٔ SciChart را باید بنویسد؛ **اولین ۱۵ خط لاگ را بفرست** | (۲) **آزمون پنجرهٔ زنده:** ران rolling + حین ران knob تایم‌بیس را بچرخان — **چارت باید همان لحظه دنبال دستت بیاید** (این رفع مشاهدهٔ خودت بود: قانون دَوِل قبلاً کل پنجره را نگه می‌داشت؛ حالا فقط کار سنگین ۳۵۰ms صبر می‌کند) | (۳) **متر دَوِل هنوز کار می‌کند:** چند ژست تند بزن و در خط‌های `Timebase settled` عدد `dwell=` غیرصفر را ببین ×۳ | (۴) همان نردبان عادی + اگر .NET 10 SDK را هنوز نصب نکردی: نصب + `dotnet --list-sdks` | (۵) اگر dump مرگ 14:24:56 را هنوز تحلیل نکردی: `analyze-dump.bat` + فایل `analysis-*.txt` | لاگ‌ها را بفرست — این‌بار با خط هویت و متر، هر چیز قابل ردیابی است |
| B47 | **پس از حکم B37 — تنها گام مسدودکننده: نصب .NET 10 SDK:** (۰) `git pull` + بیلد `R282.37` | (۱) از `dotnet.microsoft.com/download` ← ‏**.NET 10.x SDK (x64)** را نصب کن ← در PowerShell بزن `dotnet --list-sdks` و **خروجی‌اش را بفرست** — به همین یک خط، راند بعد پایلوت مرحلهٔ A (چندهدفه‌کردن Core+Transport با مسیر JSON جدید) لند می‌شود؛ اپ فعلی دست‌نخورده روی net472 کارش را می‌کند | (۲) اختیاری ولی ارزشمند: **بقیهٔ فایل `analysis-Enf.OcsFFT.App.exe.8048.txt`** را بفرست (بخش STACK_TEXT و انتهای !verifyheap — این‌بار نام شیء آسیب‌دیدهٔ این مرگ را می‌بینیم؛ آیا باز شیء مسیر UDP؟) | (۳) اختیاری: پوشهٔ `Lib\net6.0` زیپ SciChart SDK را به `libs\SciChart\SciChart SDK\Lib\net6.0\` کپی کن | تا SDK نصب نباشد، بنچ‌های بیشتر روی net472 دادهٔ جدیدی ندارند — کلاس مرگ ثابت شده (دو تابع GC، هر mitigation امتحان‌شده)؛ انرژی صرف مهاجرت می‌شود |
| B48 | **پذیرش مرحلهٔ A مهاجرت (پایلوت net10 — بدون ریسک برای جریان عادی‌ات):** (۰) `git pull` — بیلد عادی VS تغییری نمی‌کند (پیش‌فرض فقط net472 می‌سازد؛ صفر پکیج‌دانلود) | (۱) در PowerShell (از ریشهٔ `D:\Projech_OcsFFT\git4`): ‏`dotnet build OcsFFT_Solution\src\OcsFFT.Core\OcsFFT.Core.csproj -p:EnableNet10=true` ← باید با **Build succeeded / 0 Error** (و چند Warning) تمام شود — بار اول یک‌بار System.Management را از NuGet می‌گیرد (اینترنت لازم) | (۲) بعد: ‏`dotnet build OcsFFT_Solution\src\OcsFFT.Transport\OcsFFT.Transport.csproj -p:EnableNet10=true` ← همان انتظار | (۳) **خروجی هر دو را بفرست** (کپی متن؛ حتی اگر خطا داشت — خطای دقیق، متر من است) | اگر هر دو سبز شدند: مرحلهٔ A پذیرفته شده و راند بعد مرحلهٔ B (کل اپ روی net10) آماده می‌شود؛ اپ فعلی‌ات همچنان net472 است و کار می‌کند |
| B49 | **تکمیل پذیرش مرحلهٔ A — پکیج سریال اضافه شد (۴ خطای CS1069 پاسخ داده شد):** فقط همین را بزن (از ریشهٔ مخزن): ‏`dotnet build OcsFFT_Solution\src\OcsFFT.Transport\OcsFFT.Transport.csproj -p:EnableNet10=true` ← انتظار: ‏**Build succeeded / 0 Error** برای هر سه خط خروجی (‏Core net472، ‏Core net10.0، ‏Transport net10.0) — warningها (SYSLIB0051/CA1416) بی‌خطر و موقتی‌اند | خروجی کامل را بفرست (سبز یا قرمز — قرمز یعنی خطای بعدیِ دقیق برای راند بعد) | اگر سبز شد: **مرحلهٔ A پذیرفته شده** و راند بعد مرحلهٔ B است (‏Charting+App روی net10.0-windows با DLLهای net6.0 ‏SciChart) |
| B50 | **پذیرش changeset مرحلهٔ B (کل اپ روی net10 — پشت پرچم، جریان عادی‌ات دست‌نخورده):** (۰) `git pull` | (۱) DLLهای net6.0 ‏SciChart: پوشهٔ `Lib\net6.0` را از زیپ SciChart SDK خودت کپی کن داخل `libs\SciChart\SciChart SDK\Lib\` (طوری که `...\Lib\net6.0\SciChart.Core.dll` وجود داشته باشد). مثال: ‏`Copy-Item 'C:\مسیر\زیپ\Lib\net6.0' -Destination 'D:\Projech_OcsFFT\git4\libs\SciChart\SciChart SDK\Lib' -Recurse` — بعد چک: ‏`dir 'libs\SciChart\SciChart SDK\Lib\net6.0'` ← باید SciChart.Core.dll و SciChart.Data.dll و SciChart.Drawing.dll و SciChart.Charting.dll را ببینی | (۲) از ریشهٔ مخزن: ‏`dotnet build OcsFFT_Solution\src\OcsFFT.App\OcsFFT.App.csproj -p:EnableNet10=true` ← کل درخت ۵ پروژه را دو-مسیره می‌سازد | (۳) **خروجی کامل را بفرست** — سبز یا قرمز؛ قرمز = خطای دقیق برای راند بعد (جریان B48→B49) | اگر سبز شد: راند بعد خود اپ روی .NET 10 بالا می‌آید و بعد مرحلهٔ C = همان بنچ مرگ |
| B51 | **پذیرش مرحلهٔ B — بخش آخر (B43: پوستهٔ Script Lab ✓ و امضاها ✓ در بیلد خودت اثبات شدند؛ برخورد با پراپرتی آزمایشی جدید Window.ThemeMode با alias «AppTheme» بسته شد):** (۰) ~~رفع انسداد یک‌بارمصرف pull~~ ✓ خودت انجام دادی و درست کار کرد — حالا فقط `git pull` تازه برای B43 — فایل‌های net6.0 ‏SciChart که خودت در B50 دستی کپی کرده بودی حالا به‌صورت رسمی در مخزن‌اند (استخراج از زیپ آپلودی خودت، ‏B41b)؛ pull روی کپی محلیِ untracked می‌ایستد. پاکش کن (بی‌ضرر — همان فایل‌ها بلافاصله با pull برمی‌گردند): ‏`Remove-Item 'D:\Projech_OcsFFT\git4\libs\SciChart\SciChart SDK\Lib\net6.0' -Recurse -Force` و بعد `git pull` ← باید بدون خطا چند کامیت جلو برود (اصلاحات B41 = همان ۴ خطا) | (۱) همان دستور: ‏ (۱) همان دستور: ‏`dotnet build OcsFFT_Solution\src\OcsFFT.App\OcsFFT.App.csproj -p:EnableNet10=true` ← انتظار: **Build succeeded / 0 Error** برای همهٔ خطوط (net472 و net10 هر دو) | (۲) **اگر سبز شد:** خودِ اپ net10 را اجرا کن: ‏`& 'OcsFFT_Solution\src\OcsFFT.App\bin\Debug\net10.0-windows\Enf.OcsFFT.App.exe'` ← باید مثل همیشه بالا بیاید (اسپلش، پنجرهٔ اصلی، ترمینال)؛ فقط Script Lab روی این بیلد پیام «موتور خاموش (پایلوت net10)» می‌دهد — عمدی است | (۳) خروجی بیلد + توضیح کوتاه اینکه اپ چه کرد (بالا آمد؟ اسپلش؟ پنجره؟ اگر کرش کرد، Event Viewer → Application آخرین خطای Enf.OcsFFT.App را بفرست) | بالا آمدن اپ روی .NET 10 = پذیرش مرحلهٔ B؛ بعدش مرحلهٔ C: همان بنچ مرگ روی runtime جدید |
| B52 | **تأیید نهایی مرحلهٔ B (دو ریشهٔ ۶ خطا تعمیر شد — هر دو در مسیر JSON خواندنِ net10):** (۰) `git pull` | (۱) اجرای اپ net10: ‏`& 'OcsFFT_Solution\src\OcsFFT.App\bin\Debug\net10.0-windows\Enf.OcsFFT.App.exe'` ← اولین خط لاگ باید **R282.44** بگوید | (۲) منوی خودتست را اجرا کن ← انتظار: ‏**Passed: 2845 · Failed: 0** (کیس Script Lab = SKIPPED صادقانه) | (۳) بلوک FAILURES (اگر بود) یا فقط خط «Core self-test — Passed» را بفرست | نکتهٔ جانبی: در اجرای قبلی، اگر تنظیمات واقعی اپ (پنجره‌ها/ترمینال) ریست به حالت اولیه به نظر رسید، علتش همان قرینهٔ قرنطینه بود — فایل سالم در پوشهٔ quarantine برنامه ذخیره است؛ با بیلد جدید دیگر اتفاق نمی‌افتد | سبز کامل = پایان مرحلهٔ B؛ راند بعد مرحلهٔ C: همان بنچ مرگ روی runtime جدید |
| B53 | **مرحلهٔ C — آزمون تعیین‌کننده: بنچ مرگ روی .NET 10.** همه‌چیز کنترل‌شده است: ‏همان ماشین، ‏همان config (هر دو exe یک فایل می‌خوانند)، ‏همان SciChart ‏(8.0.0.27737 روی هر دو مسیر)؛ **تنها متغیر = runtime.** | (۰) `git pull` و بیلد: ‏`dotnet build OcsFFT_Solution\src\OcsFFT.App\OcsFFT.App.csproj -p:EnableNet10=true` | (۱) **اپ net10** را اجرا کن (نه net472!): ‏`& 'OcsFFT_Solution\src\OcsFFT.App\bin\Debug\net10.0-windows\Enf.OcsFFT.App.exe'` ← اولین خط لاگ باید **R282.45** بگوید | (۲) همان بنچ مرگ همیشگی: ‏کانفیگ مرگ (‏۲ کانال / 1 MS/s / پنجرهٔ 50ms، رولینگ، same renderer مثل بنچ‌های مرگ) را بگذار و **بگذار برود** — حداقل **۲۰ دقیقه** (۳ برابر طولانی‌ترین فتیل مرگ net472 که ۳-۷ دقیقه بود)؛ هر چه بیشتر، بهتر | (۳) **اگر زنده ماند:** فقط بگو «در X دقیقه زنده بود» + چند خط آخر لاگ. **اگر مرد:** همان کیت همیشگی — Event Viewer → Application خطای Enf.OcsFFT.App + dump (`analyze-dump.bat`) + لاگ کامل | پیش‌بینی از B30 ثبت است: ‏اگر کلاس مرگ با runtime عوض شود، قاتل GC ‏CLR 4.8 بود؛ اگر زنده ماند، باغبان interop است و D5/D1 داغ می‌شوند. هر دو جواب، جواب است |
| B54 | **آزمون بی‌سکت (از حکم B46: خراب‌کنندهٔ heap مستقل از runtime است — حالا پیدا‌اش می‌کنیم):** ابزار: متغیر `OCSFFT_CHART_SINK=off` مسیر دادهٔ SciChart را ساکت می‌کند؛ سیم/درین/رندر-تیک/سرشماری‌ها با نرخ کامل می‌دویند | (۰) `git pull` و بیلد: ‏`dotnet build OcsFFT_Solution\src\OcsFFT.App\OcsFFT.App.csproj -p:EnableNet10=true` | (۱) در همان PowerShell: ‏`$env:OCSFFT_CHART_SINK='off'` و بعد اجرای اپ net10: ‏`& 'OcsFFT_Solution\src\OcsFFT.App\bin\Debug\net10.0-windows\Enf.OcsFFT.App.exe'` ← در لاگ باید خط **«Chart sink OFF (OCSFFT_CHART_SINK=off) — the B46 bisect instrument»** را ببینی و در censusها امضای `upd=0` | (۲) همان بنچ مرگ: کانفیگ مرگ (2ch/1M/50ms رولینگ) و **حداقل ۲۰ دقیقه** (کنترل امروز: بدون ابزار، در ~۲.۵ دقیقه مرد) | (۳) نتیجه: ‏**زنده ماند** → مسیر دادهٔ SciChart مقصر است (بعدش: گزارش باگ SciChart با دو کالبدشکافی) · **مرد** → مظنون بالادست چارت است (نتیجهٔ فوق‌العاده — بلافاصله Event Viewer + dump) | یادت باشد: متغیر فقط برای همان پنجرهٔ PowerShell است؛ پنجره را که ببندی، اپ عادی برمی‌گردد |
| B55 | **بازوی نرخ (از حکم B47: مسیر دادهٔ SciChart مقصر است — حالا: مسابقه یا انباشته؟):** ابزار: `OCSFFT_CHART_SINK=slow` مسیر دادهٔ چارت را کامل نگه می‌دارد ولی بازنویسی سریس را حداکثر ۱ بار/ثانیه می‌کند (سیم/درین/fold با نرخ کامل) | (۰) `git pull` و بیلد: ‏`dotnet build OcsFFT_Solution\src\OcsFFT.App\OcsFFT.App.csproj -p:EnableNet10=true` | (۱) در همان PowerShell: ‏`$env:OCSFFT_CHART_SINK='slow'` و اجرای اپ net10 ← در لاگ خط **«Chart sink SLOW (OCSFFT_CHART_SINK=slow) — the B47 rate arm»** را ببین (census: ‏upd≈1/s) | (۲) همان بنچ مرگ، **حداقل ۲۰ دقیقه** | (۳) نتیجه: ‏**زنده ماند** → خراب‌کننده به نرخ بالای ingestion نیاز دارد (مسابقه درون SciChart) و احتمالاً throttle کردن خودش mitigation است · **مرد** → حتی ۱ هرتز خراب می‌کند (انباشته — قوی‌ترین مدرک باگ) | (۴) و در همین پیام: ‏لاگ B54 را هم بفرست (کامیت `ocsfft-2026-10-06.log` مثل همیشه) + یک جمله: در ران B54 شبکه/محورهای چارت (بدون ترس) در حرکت بودند؟ (شاهد تبرئهٔ مسیر رسم) |
| B56 | **بازوی پیلود (از حکم B48: نرخ‌مستقل — حالا: پیلود یا خودِ فراخوانی‌ها؟):** ابزار: `OCSFFT_CHART_SINK=drop` کل مسیر با نرخ کامل می‌دود ولی تحویل سریس فقط ۲ نقطه است (خود ترس یک خط خرده‌است — عمدی) | (۰) `git pull` و بیلد: ‏`dotnet build OcsFFT_Solution\src\OcsFFT.App\OcsFFT.App.csproj -p:EnableNet10=true` | (۱) در همان PowerShell: ‏`$env:OCSFFT_CHART_SINK='drop'` و اجرای اپ net10 ← خط **«Chart sink DROP (OCSFFT_CHART_SINK=drop) — the B48 payload arm»** را ببین | (۲) همان بنچ مرگ (2ch/1M/50ms رولینگ + همان بازی با پنجره‌ها که تو می‌کنی) و **حداقل ۲۰ دقیقه** | (۳) نتیجه: ‏**زنده ماند** → پیلود مقصر است (آرایه‌های بزرگ + resampler بومی SciChart) · **مرد** → خودِ دنبالهٔ Clear+Append/گذارها مستقل از اندازه | (۴) لاگ را کامیت کن؛ اگر در هر رانی خط «R282at-B48 witness: … NaN/Infinity» ظاهر شد، حتماً بگو — عددِ مشاهدهٔ «خط بی‌نهایت» توست |
| B57 | **کاندید safe-mode + آستانهٔ پیلود (از حکم B49: مقصر = پیلود):** ابزار: `OCSFFT_CHART_SINK=budget:N` کل مسیر با نرخ کامل ولی سقف بودجهٔ نقاط fold = N (پیش‌فرض 2048؛ قانون min/max همهٔ قله‌ها را نگه می‌دارد) | (۰) `git pull` و بیلد: ‏`dotnet build OcsFFT_Solution\src\OcsFFT.App\OcsFFT.App.csproj -p:EnableNet10=true` | (۱) ‏`$env:OCSFFT_CHART_SINK='budget:4096'` و اجرای اپ net10 ← خط **«Chart sink BUDGET (OCSFFT_CHART_SINK=budget:4096)»** را ببین — این بار ترس باید نرمال دیده شود (پنجم پیلود قبلی) | (۲) بنچ مرگ کامل: ‏کانفیگ مرگ + بازی پنجره‌ها + **این بار کامل ۲۰ دقیقه** | (۳) نتیجه: ‏**زنده ماند و نمایش خوب بود** → ‏4096 = کاندید safe-mode؛ برو سراغ ران عادی چندساعته با همین متغیر · **مرد** → ‏`$env:OCSFFT_CHART_SINK='budget:2048'` و تکرار ۲۰ دقیقه | (۴) لاگ را کامیت کن؛ اگر خط **«R282at-B49 witness»** آمد (فقط باکت‌های پُر — حفره‌ها دیگر نمی‌شمارند) حتماً بگو: دادهٔ غیرمتناهی واقعی است | (۵) وقتی راحت بودی: ‏گزارش `docs/SCICHART_BUG_REPORT.md` آمادهٔ ارسال به پشتیبانی SciChart است — با سه کالبدشکافی و جدول ۴ آزمون |
| B58 | **تأیید تعمیر حالت X-Y (از تشخیص B50: جفت‌شدن X/Y قبلاً بر اساس «شمار» بود، نه اندیس سیم — هر حفرهٔ سیم روی یک کانال، همهٔ جفت‌های زیر حفره را کج می‌کرد و «ساعت» حلقهٔ هیسترزیس می‌پرید؛ حالا XY مستقیم از آینهٔ استریم خوانده می‌شود، جفت روی اندیس مطلق سیم، حفره = شکست صادقانه).** حالت X-Y هم حالا زیر سقف budget:4096 است (قبلاً بدون سقف بود) | (۰) `git pull` و بیلد: ‏`dotnet build OcsFFT_Solution\src\OcsFFT.App\OcsFFT.App.csproj -p:EnableNet10=true` | (۱) اجرای اپ net10 ← خط اول لاگ باید **R282.50** بگوید | (۲) دو کانال را روشن کن با دو سیگنال هم‌بسته (مثلاً همان خروجی و ورودی مدار، یا SIN دو کانال هم‌فرکانس) → Display Mode = **X-Y** ← حلقهٔ لیساژو/هیسترزیس باید **پایدار** بماند — نه بچرخد، نه کج شود، نه برقصد | (۳) چند دقیقه بگذار بگذرد؛ اگر بورست شبکه/حفرهٔ سیم آمد، حلقه ممکن است **شکسته** دیده شود (درز NaN = صادقانه) ولی **جابه‌جایی/چرخش زمانی نباید** باشد — این تفاوت تعمیر است | (۴) سوییچ رولینگ ↔ X-Y چند بار — این بار گرم است (آینه تغذیه می‌شود؛ دیگر از صفر شروع نمی‌شود) | (۵) اگر budget:4096 گذاشتی: XY هم سقف را می‌خورد — پایداری بیشتر، جزئیات کمتر | (۶) نتیجه + لاگ را کامیت کن؛ اگر حلقه هنوز زمان‌بندی‌اش «تحت تأثیر» بود، دقیق بگو چه دیدی (چرخش؟ لرزش؟ پرش؟) — مرز شناخته‌شده: تک‌شاتِ یخ‌زده هنوز جفت‌شدن شماری دارد | پذیرش: حلقهٔ پایدار در ران زنده + رفتار صادقانه روی حفره = باگ B50 بسته |
| B59 | **بی‌سکت فریز persistence (از گزارش B51 — شواهد دریافت شد، کامیت `1c501b0`: ‏دو سشن در یک فایل. کرش عصر: بیلد 0.1.47، کالبدشکافی = ‏`INVALID_POINTER_READ_c0000005_coreclr.dll!WatsonLastChance` + ‏EEE 80131506 روی ترد UDP + «GC heap not in a valid state» = مرگ ۵-م خانوادهٔ فساد heap. بازتولید شب: بیلد R282.50 با `budget:4096` فعال — **سقف نجاتش نداد، باز هنگ کرد** (Event 1002). چارت خط کل ران مخفی بود (upd=0 — مسیر محکوم‌شدهٔ B49 اصلاً اجرا نشد) → مظنون اول: تحویل heatmap پس از سوییچ persistence (سریس تازه + ۵۱٫۲k سلول هر تیک، بیرون از سقف). حالا خانوادهٔ `OCSFFT_CHART_SINK` روی خود `SetData` گیت می‌زند)** | (۰) `git pull` و بیلد: ‏`cd D:\Projech_OcsFFT\git4` بعد `git pull` بعد `dotnet build OcsFFT_Solution\src\OcsFFT.App\OcsFFT.App.csproj -p:EnableNet10=true` — خط اول لاگ باید **R282.51** بگوید | (۱) آرتیفکت‌های کرش قبلی ✓ دریافت شد (لاگ + Event 1002 + کالبدشکافی) — فقط اگر ران تازه‌ای هنگ کرد: لاگ `Get-Content "$env:APPDATA\ENF\OcsFFT\logs\ocsfft-2026-10-11.log" -Tail 40` و **قبل از بستن اپ** دامپ: ‏`rundll32.exe comsvcs.dll,MiniDump $((Get-Process Enf.OcsFFT.App).Id) full D:\Projech_OcsFFT\hang.dmp` | (۲) **بازوی تفکیک (مهم‌ترین):** ‏`$env:OCSFFT_CHART_SINK='off'` و اجرا ← خط **«Chart sink arms cover the HEATMAP handoffs (R282at-B51)»** را ببین ← همان بازی (نردبان s/div + چارت مخفی + FFT باز + سوییچ persistence) ← **زنده ماند** → مقصر = تحویل heatmap به SciChart · **باز هم not responding شد** → مظنون بالادست (درین/decay) — بلافاصله لاگ + دامپ | (۳) اگر off زنده ماند: ‏`$env:OCSFFT_CHART_SINK='budget:4096'` ← فسفر max-pool شده (قله‌ها محفوظ) — کیفیت تصویر را بنویس | (۴) لاگ ران‌ها را کامیت کن + یک جمله نتیجهٔ هر بازو | تفکیک off (زنده/مرد) = حکم B51؛ بعدش تعمیر واقعی با مدرک |
| B60 | **تأیید تعمیر فریز persistence (از حکم B52: با `off` هم هنگ کرد → چارت تبرئه؛ مقصر = حلقهٔ drain حالت persistence بدون سقف — هر پنجرهٔ کامل‌شده یک Decay کامل ۵۱٫۲k سلولی، در پنجره‌های کوچک هزاران پنجره/ثانیه → ترد UI هیچ‌وقت برنمی‌گردد؛ شاهد: tick سنسوس شب ۴→۲۵ms با کوچک‌شدن پنجره. باگ دوم هم بسته شد: بازسازی رینگ‌ها از دو ترد بدون گات).** تعمیر: ‏پژوهش زمان‌محور (یک Decay در هر تیک)، ‏drain سقف‌دار (۱۶ پنجره/تیک)، ‏درز صادقانه با WARN شمارنده‌دار، ‏گات `_persistRingGate`، ‏لاگ سوییچ حالت | (۰) `git pull` و بیلد: ‏`cd D:\Projech_OcsFFT\git4` بعد `git pull` بعد `dotnet build OcsFFT_Solution\src\OcsFFT.App\OcsFFT.App.csproj -p:EnableNet10=true` | (۱) اجرا (بدون متغیر) ← خط اول **R282.52** ← سوییچ به persistence ← خط **«Display mode -> persistence»** را در لاگ ببین | (۲) **بازی مرگ:** در persistence نوب را تند بچرخان تا پنجره‌های کوچک (تا ۱۰۰µs) ← اپ باید **پاسخگو بماند**؛ اگر خط **«persistence drain capped — N stale window(s) dropped»** آمد طبیعی است (درز صادقانه — بنویس چند بار آمد) | (۳) بعد برگرد رولینگ و همان چرخش را تکرار کن — هر دو حالت باید زنده بمانند | (۴) **اگر باز هم Not Responding شد:** قبل از بستن اپ، در پنجرهٔ دوم PowerShell: ‏`rundll32.exe comsvcs.dll,MiniDump $((Get-Process Enf.OcsFFT.App).Id) full D:\Projech_OcsFFT\hang.dmp` و بعد `cd D:\Projech_OcsFFT\git4` و `git add hang.dmp 2>$null; git commit -m "hang dump"` (فایل بزرگ است — اگر نشد فقط مسیرش را بگو) | (۵) لاگ را کامیت کن + یک جمله: هر حالت چه کرد؟ | پاسخگویی در هر دو حالت + رفتار صادقانه درز = باگ فریز B51/B52 بسته |
| B61 | **سه حکم او + قانون متناهی (B53):** ‏(۱) قانون متناهی — منبع «خط بی‌نهایت» پیدا شد: ارزیاب ریاضی خودش اعتراف کرده بود `1/0 = Infinity (honest)` — حالا سه لایه گارد: منبع (ارزیاب، hold-last)، مرز (گیت TransformDrain با WARN شمارنده‌دار)، نقاط مشکوک (گارد تقسیم). حفره‌های سیم همچنان NaN صادقانه‌اند (غیبت ≠ فساد) (۲) تراکم فسفر — سقف ۱۶ پنجرهٔ B52 صفحه را تاریک می‌کرد؛ حالا بودجهٔ دوگانه: ‏۲۵۶ پنجره × ‏۱۳۱k نمونه/تیک = رنگ کامل در نرخ‌های تو (۳) نوب در X-Y — از ساختار کد زنده است؛ آزمون تمیزدهنده: سیگنال غیرمتناوب | (۰) `git pull` و بیلد: ‏`cd D:\Projech_OcsFFT\git4` بعد `git pull` بعد `dotnet build OcsFFT_Solution\src\OcsFFT.App\OcsFFT.App.csproj -p:EnableNet10=true` | (۱) اجرا ← خط اول **R282.53** ← **آزمون خط بی‌نهایت:** کانال ریاضی را روی `CH2/CH1` بگذار و ران را شروع کن — شروعِ ران (لحظه‌ای که CH1 هنوز داده ندارد) قبلاً خط بی‌نهایت می‌کشید؛ حالا نباید — اگر خط **«non-finite sample(s) replaced»** در لاگ آمد، قانون شلیک کرده (بنویس چند بار) | (۲) **فسفر:** persistence + همان بازی نوب (تا پنجره‌های ریز) — این بار نقشه باید **پر و روشن** دیده شود، نه تاریک؛ اگر خط «persistence drain capped» آمد یعنی از ۲۵۶ پنجره/تیک هم رد شده (بنویس) | (۳) **X-Y با آزمون تمیزدهنده:** دو کانال با سیگنال **غیرمتناوب** (مثلاً sinc یا نویز از Signal Builder، یا دو فرکانس غیرهم‌ارز) → X-Y → نوب را بچرخان **بدون استاپ** — طول/تراکم حلقه باید همان لحظه عوض شود؛ اگر عوض نشد، باگ واقعی است — دقیق گزارش کن | (۴) لاگ را کامیت کن + نتیجهٔ هر سه آزمون | هر سه سبز = T-11 بخش ۱ بسته + فسفر کامل + XY روشن |






















| B26 | **!verifyheap — اسم اولین آبجکت خراب:** دفعهٔ بعد که VS روی FEEE ایستاد (همان لحظه، قبل از هر چیز): ‏**اول موتور دیباگ را عوض کنید: Tools → Options → Debugging → General → تیک ‏Use Managed Compatibility Mode — این گزینه در **پایینِ همان صفحهٔ General** است (صفحه ~۴۰ گزینه دارد؛ چیزی که بالای صفحه می‌بینی فقط ابتدای لیست است؛ تا انتها اسکرول کن) (دیباگر پیش‌فرض VS دستور SOS را قبول نمی‌کند — همین باعث خطای «Command .load is not valid» شد) + ری‌استارت کامل VS؛ اگر بعد از اسکرول کامل واقعا وجود نداشت → WinDbg جدید از استور (‏SDK لازم نیست): ‏`winget install --id Microsoft.WinDbg -e` → اجرای WinDbg → ‏F6 attach به ‏Enf.OcsFFT.App.exe در حال اجرا → پیش از کرش ‏`.loadby sos clr` → بازتولید کرش → در توقف: ‏`!verifyheap` سپس ‏`k`؛ سپس هنگام توقف روی FEEE، در پنجرهٔ Immediate (‏Ctrl+Alt+I — نه Command Window)** → تایپ کنید ‏`.load sos` → بعد ‏`!verifyheap` (اگر ‏`.load sos` خطا داد با مسیر کامل داخل گیومه: ‏`.load "C:\Windows\Microsoft.NET\Framework64\v4.0.30319\SOS.dll"`) → کل خروجی را عیناً بفرستید (خط‌هایی مثل ‏`object <address>: bad method table` طلا هستند — نوعِ آبجکتِ overrun شده را نام می‌برند). اگر گفت heap سالم است، همان‌جا ‏`!clrstack` هم بگیرید | خروجی !verifyheap = نام تابع/نوع صاحب حافظهٔ خراب → مسیر قاتل؛ اگر heap سالم بود → سوءظن از CLR/سخت‌افزار: تست رم ویندوز (‏`mdsched.exe`، ~۲۰ دقیقه، نیاز به ری‌استارت) — چون کد ما (ممیزی‌شده)، FftaNative (غایب)، رندرر (A/B تبرئه) و دیوار حافظه (x64 پایدار) همگی از فهرست خارج شده‌اند |
| B25 | **شکارگر خرابی هپ (PageHeap):** بعد از هر کرشِ آینده زیر دیباگر — ابزار استاندارد ویندوز که پروسه را **در لحظهٔ نوشتنِ خراب‌کار** متوقف می‌کند (نه لحظهٔ انفجار). اجرا: (۱) از منوی استارت، **Developer Command Prompt for VS 2022** را با **Run as administrator** باز کنید؛ (۱‌ب) ‏`gflags` جزو VS نیست — با Debugging Tools برای Windows SDK نصب می‌شود و در PATH نیست: اول ‏`where /r "C:\Program Files (x86)\Windows Kits" gflags.exe` اگر پیدا شد با مسیر کامل داخل گیومه اجرا کنید؛ اگر نبود، همان تنظیم را مستقیم در رجیستری بنویسید (دقیقاً کاری که gflags می‌کند): ‏`reg add "HKLM\SOFTWARE\Microsoft\Windows NT\CurrentVersion\Image File Execution Options\Enf.OcsFFT.App.exe" /v GlobalFlag /t REG_SZ /d 0x02000000 /f` و بعد ‏`... /v PageHeapFlags /t REG_SZ /d 0x3 /f`؛ (۲) دستور: ‏`gflags /p /enable Enf.OcsFFT.App.exe /full`؛ (۳) برنامه را مثل همیشه زیر دیباگر VS اجرا کنید و دستور کرش را بزنید؛ (۴) این‌بار به‌جای FEEE، دیباگر باید **همان لحظهٔ نوشتنِ خارج از محدوده** بایستد — **Call Stack کامل (Debug → Windows → Call Stack)** + متن exception را عیناً گزارش/اسکرین‌شات کنید؛ (۵) بعد از آزمون، حتماً غیرفعال: ‏`gflags /p /disable Enf.OcsFFT.App.exe` | با PageHeap بایستد: استکِ نام ماژول و تابعی که خارج از محدوده نوشته = قاتلِ واقعی. اگر PageHeap چیزی نگرفت (کرش همچنان FEEE در new[] ماند): همان لحظه در پنجرهٔ **Immediate** ویژوال استودیو تایپ کنید ‏`!verifyheap` — گزارش اولین آبجکت خرابِ GC heap را عیناً بفرستید |
| B24 | **آزمون محکومیت کرش (A/B رندرر):** همان دستور کرش (خاموش/روشن کانال + چرخش knob در پنجره‌های 1-2s در 1M) — یک‌بار با رندرر GPU (VisualXccelerator، وضعیت فعلی) و یک‌بار با رندرر نرم‌افزاری از Settings | اگر کرش فقط با GPU می‌آید و با نرم‌افزاری نه → موتور VisualXccelerator روی این iGPU (هشدار VRAM ۱۲۸MB خود SciChart) محکوم می‌شود؛ نتیجهٔ هر دو اجرا (کرش/عدم کرش) گزارش شود — این عدد، تصمیم default رندرر را می‌سازد |
| B22 | **مالکیت استال:** هر بنچ بعدی به‌طور طبیعی این را می‌سنجد — اگر فریز یا لگ احساس کردید، همان لحظه یادداشت کنید چه کار می‌کردید | هر سطر census ‏`fgap=` دارد (بدترین گپ فریمِ ران، latched — دیگر بین دو census قورت داده نمی‌شود)؛ با FFT روشن ‏`fftms=` هم هست؛ اگر WARN فریز آمد، سطرش `trail:` دارد که **آخرین خیابان UI** را نام می‌برد (frame/knob/view/ui-tick/fft/beat) — آن سطر را عیناً گزارش کنید |

اگر همهٔ ردیف‌ها خوانا بود، پاسخ: «کارت B15-B21 OK» + خروجی bench_triage. اگر ردیفی فرق داشت: شمارهٔ ردیف + چیزی که دیدید.
