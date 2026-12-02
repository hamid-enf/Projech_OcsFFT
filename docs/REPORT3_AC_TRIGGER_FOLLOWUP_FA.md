# پیگیری گزارش ۷۱۰ خطی Report3

مبنای این گزارش `Report3.txt` در commit `eb2f80b` و self-test اعلام‌شدهٔ کاربر است: بخش Oscilloscope، ۳۱ مورد از ۲۷۱ مورد Core و **۱۲۴۰ قبول، صفر خطا**. این آزمون اجرای واقعی UI و برد را تضمین نمی‌کند.

## آنچه گزارش نشان می‌دهد

- ده اجرای triggered؛ در گزارش، هم 3 MS/s و هم 300 kS/s با capture اولیه و سپس خطای `Planar trigger scan fell behind retained data` دیده می‌شوند. در نمونهٔ 3M، cursor=2402 و first=131072 است؛ در 300k، cursor=2581 و first=65536. این عقب‌ماندن در حافظهٔ میزبان است، نه اثبات علت خاص firmware یا شبکه.
- هیچ خط `Planar trigger re-arm dead time` وجود ندارد. patch قبلی عمداً AC را از re-arm سریع مستثنی کرده بود، اما این لاگ coupling یا commit برنامهٔ اجراشده را مشخص نمی‌کند؛ پس از لاگ نمی‌توان با قطعیت گفت AC بوده یا نسخهٔ دیگری اجرا شده است. build قبلی دارای متن ثابت `R282.682` است و شناسهٔ commit نیست.
- rolling اول: `produced=53364991`, `sent=12093764`, `dropped=dma_overrun=41271227`؛ UDP یک overflow event، ۱۱۸۰ dseq gap و wire estimate برابر ۲۸۶٬۶۷۶ نمونه؛ GapLedger برابر ۲۸۶٬۶۹۶ نمونه/ch. تفاوت estimate و ledger را نباید نادیده گرفت یا یکسان جلوه داد. قفل‌شدن ارسال یا علت overrun از این گزارش قطعی نیست.
- rolling دوم: firmware produced=sent=208717211 و dropped صفر؛ UDP qdrop صفر ولی ۴۵٬۷۳۹ dseq gap و ۱۱٬۵۶۰٬۲۶۳ نمونه/ch unaccounted و GapLedger missing. محل فیزیکی gap معلوم نیست.
- persistence در یکی از دفعات تا `total 33873` و در بازگشت بعدی تا `total 42934` channel-window حذف‌شده گزارش کرد. رفع افت persistence و توقف/overrun firmware در این patch انجام نشده است.

## اصلاح trigger

برای continuous advanced planar با conditioning AC، پس از capture موفق، دادهٔ **خام** post-trigger و سپس همهٔ نمونه‌های بازهٔ نگه‌داشته‌شده تا یک snapshot ثابت، با حفظ ترتیب و در blockهای محدود به همان trigger داده می‌شوند؛ بنابراین AC capacitor بر خلاف rearm پرشی از دادهٔ پردازش‌نشده عبور نمی‌کند. سپس اسکن معمولی از cursor مشترک ازسر گرفته می‌شود. این پردازش پیش از تغییر in-place پنجره توسط front-end نمایش انجام می‌شود. rate، calibration، نسل store، هویت capture، clock، gap، eviction، fault، cancellation و cursor بررسی می‌شوند؛ خطا همچنان صریح است.

در بازهٔ re-arm، **capture جدید ثبت نمی‌شود**، هرچند trigger ورودی را برای حفظ conditioning می‌بیند. شمارندهٔ نمونه‌های fed و تعداد decisionهای مشاهده‌شده در UI و لاگ آشکارند؛ هیچ‌کدام تضمین تعداد کل رویدادهای ازدست‌رفته نیستند. مسیر DC قبلی همچنان بازه‌ای unscanned دارد و آن را جداگانه گزارش می‌کند. این کار trigger بدون dead time یا lossless نیست. Single و segmented تغییر نکرده‌اند. اولویت این patch رفع عقب‌ماندگی AC محتمل است، نه ادعای اینکه AC قطعاً علت گزارش بوده است.

لاگ جدید `Planar trigger re-arm policy v2` یک بار در هر generation حالت `AC-monitored-no-capture`، `DC-unmonitored` یا `single` و couplingها را می‌نویسد. این متن برای تشخیص مسیر اجرای build جدید است، نه تأیید اتصال یا صحت فیزیکی داده. اگر نباشد، نتیجهٔ build/نسخه و همان بازهٔ log بررسی شود.

## آزمون‌ها و محدودیت

Core سازگاری Linux/.NET Core 3.1: Planar **۵۳۵/۰**، Bridge **۴۷/۰**. AC single-plane و AC دو ورودی در برابر oracle پردازش پیوستهٔ تک‌نمونه‌ای مقایسه شدند؛ post-trigger، tail ۱۲۰٬۰۰۰ نمونه‌ای، مرز block، ۱۰ دور تکرار با عبور از ظرفیت retention، و رد gap واقعی تست شد. آزمون API از اسمبلی مستقل و guardهای ساختاری پاس‌اند؛ WPF/.NET 10 Windows و برد اینجا اجرا نشده‌اند.

بنچ موقت دو ثانیه‌ای با producer هم‌زمان شبیه‌سازی‌شده، سه کانال int16 و `Thread.Sleep(1)` بین blockهای ۳۰۰۰ نمونه‌ای: دو اجرا به‌ترتیب ۲٫۴۲ و ۲٫۴۴ میلیون نمونه/ch/ثانیه تولید، ۳۱ و ۳۲ capture و بیشینهٔ feed حدود ۴۰٫۶ و ۳۳٫۹ ms، بدون خطا داشتند. این بنچ 3 MS/s واقعی، 8-bit، Windows، UI، شبکه یا سخت‌افزار را اثبات نمی‌کند؛ تعداد decisionهای ثبت‌شده در بازه‌های بدون capture قابل توجه است، پس هشدار dead time باید جدی گرفته شود.

## آزمایش کاربر

commit دقیق جدید را pull و solution را build کنید. سپس بخش **Oscilloscope** self-test را اجرا کنید. یک run continuous triggered در 3M/8-bit/RAW سه‌کاناله با همان تنظیمات مشکل‌دار و حداقل ۳۰ ثانیه انجام دهید؛ `Planar trigger re-arm policy v2`، نوع coupling، هشدار روی UI، گزارش trigger، counters و لاگ کامل start/stop را ارسال کنید. AC و DC و Single را جداگانه امتحان کنید. اگر build خطا داد کل خروجی آن را بفرستید. چهار Power lab و رفع persistence/network/firmware همچنان بازند؛ درصد ۵٪ کل بدون معیار قابل دفاع نیست.
