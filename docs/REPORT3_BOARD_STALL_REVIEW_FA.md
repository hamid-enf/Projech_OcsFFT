# بررسی Report3 جدید و هشدار توقف ورود داده

مبنای این بررسی `Report3.txt` در commit `760e44b` است؛ فایل کاربر تغییر نکرده است. خودآزمایی گزارش‌شدهٔ Oscilloscope: ۱۲۵۰ موفق، صفر ناموفق؛ ۳۱ از ۲۷۱ مورد Core این بخش اجرا شده و بقیه و ۵ آزمون external رد شده‌اند. این نتیجه را full-suite یا اثبات سخت‌افزار تلقی نکنید.

## یافته‌ها

- اجرای triggered حدود 20:46:26 تا 20:47:02 با `AC-monitored-no-capture` در Stop تعداد ۵۲ recovery interval ثبت کرده و شمارندهٔ `trgAdvancedPlanar` پس از نخستین gap از ۲۱ به ۷۵۷ رسیده است. این شواهد اجرای واقعی و ادامهٔ مسیر بعد از gap است، نه بررسی صحت تک‌تک captureها. مقدار ۹٬۵۷۲٬۷۱۵، grid positionهای کنارگذاشته‌شده **شامل holes** است؛ نه تعداد رخداد trigger ازدست‌رفته و نه تعداد نمونهٔ از دست رفتهٔ acquisition. Front-end روی AC و trigger coupling روی DC است، پس این گزارش آزمون مستقل policy بازآماده‌سازی DC را ثابت نمی‌کند.
- اجرای rolling اول پس از ۲٬۸۵۶٬۱۰۸ نمونهٔ sent عملاً دریافت جدید ندارد؛ `p` در census ثابت می‌ماند و دادهٔ قدیمی همچنان نمایش داده می‌شود. در Stop برد `produced=17174255 sent=2856108 dropped=14318147 dma_overrun=14318147` گزارش می‌کند. این‌ها counterهای گزارش‌شدهٔ firmware هستند؛ محاسبهٔ status از cursor و clock و همچنین freeze/Stop را باید در نظر گرفت. یک overflow event ثبت شده، ولی SID صفر مانع انتساب بی‌قید آن به run است. نبود gap در host ledger پس از قطع stream دلیل سلامت جریان نیست: نمونهٔ بعدی برای آشکار کردن فاصله نرسیده است. علت توقف sender یا دریافت و معنای دقیق counts با این گزارش ثابت نیست.
- چهار run بعدی با `dropped=0` برد و `qdrop=0` صف برنامه، به‌ترتیب حدود ۲٫۱۷٪، ۱٫۲۳٪، ۱٫۱۱٪ و ۱٫۲۱٪ missing/ch نسبت به produced گزارش کرده‌اند. gap sequence و GapLedger از یک مسیر مشتق می‌شوند و الزاماً دو شاهد مستقل نیستند. `qdrop=0` وضعیت شبکه، NIC، socket یا firmware را ثابت نمی‌کند.
- یک قرینهٔ مهم دیگر: با تطبیق مکانیکی هر هشدار `wire gap burst` با نخستین census حداکثر پنج خط بعد از آن، ۸۱ جفت قابل تطبیق یافت شد؛ در ۷۷ جفت، تعداد delta در `nic` دقیقاً برابر delta در dseq است (چهار جفت برابر نیستند). در کد، `disc` از `NetworkInterface.GetIPStatistics().IncomingPacketsDiscarded` خوانده می‌شود، نه خود شمارندهٔ dseq. این همبستگی قوی ارزش بررسی NIC/میزبان دارد، اما NIC با heuristic اولین Ethernet فعال انتخاب می‌شود، نه الزاماً مسیر برد؛ counters شامل ترافیک کل رابط‌اند، زمان نمونه‌گیری کاملاً اتمی نیست و خود فایل بخش‌های truncated دارد. از آن به‌تنهایی علت قطعی، محل دقیق discard یا اثبات اینکه همهٔ missingها از NIC هستند نتیجه نمی‌شود.
- freezeهای UI شامل ۶۱۰ و ۴۶۴ میلی‌ثانیه و چند ui-gap دیده می‌شوند؛ علیتشان با مشکل stream ثابت نشده است. first-chance exceptionهای مربوط به gap در recovery به‌خودی‌خود crash نیستند؛ cancellation هنگام Stop نیز به‌تنهایی خطا محسوب نمی‌شود.

## تغییر این نوبت

`PlanarIngressProgressMonitor` پیشرفت تعداد frameهای پذیرفته‌شدهٔ session را با ساعت monotonic بررسی می‌کند. هنگام acquisition زندهٔ planar از دستگاه، هشدار قابل‌مشاهده و مستقل از footer در نبود پیشرفت ظاهر می‌شود؛ متن تصریح می‌کند trace و measurement ممکن است کهنه باشند و علت ناشناخته است. هشدار پس از پیشرفت برطرف و resume در log ثبت می‌شود، بدون ادعای پیوستگی. حداقل آستانه ۳ ثانیه است و در نرخ پایین بر اساس یک allowance محافظه‌کارانهٔ ۸۱۹۲ نمونه بزرگ‌تر می‌شود؛ در نرخ نامعلوم ۱۰ ثانیه. تغییر run، reset counter و بازگشت ساعت پایش را reset می‌کند. تشخیص روی تیک UI انجام می‌شود، پس هنگام freeze خود UI تأخیر دارد، قطعی نیست و به‌خصوص delivery عمدی کند می‌تواند هشدار ایجاد کند. این detector تنها نبود **ورود frame** را می‌بیند، نه ایستادن هر consumer یا صحت سیگنال.

در مسیر formatter موجودِ measurement، تا هنگام stall مقادیر عددی با خط تیره جایگزین و quick chip پنهان می‌شوند؛ هشدار مستقل حتی با footer خاموش پابرجاست. خود نمودار/دادهٔ retained و snapshot پس از Stop حذف نمی‌شوند، export/ابزارهای دیگر با این patch به‌طور جامع مسدود نمی‌شوند. پس از Stop دادهٔ ذخیره‌شده لزوماً آخرین دادهٔ قبل از stall است؛ از آن نباید به‌عنوان دادهٔ لحظهٔ Stop نتیجه گرفت.

انتخاب heuristic رابط شبکه اکنون نام و ID آن را با اخطار اینکه لزوماً مسیر برد نیست و آمار برای تمام ترافیک رابط است در log ثبت می‌کند. انتخاب route، شمارندهٔ firmware و پارامترهای NIC تغییر داده نشده‌اند.

## آزمون‌ها و محدودیت‌ها

- regression مستقل Core برای stall، resume، owner جدید، غیرفعال‌شدن، reset شمارنده و ساعت و rate پایین؛ کامپایل سازگاری محلی و planar **۵۴۲/۰**؛ Bridge **۴۷/۰**؛ API public در assembly جدا PASS؛ چهار FastMetrics PASS.
- guardهای ساختاری ingress-stall با mutation controls، trigger، rate و acquisition PASS؛ parse نحوی C# و XML/XAML و `git diff --check` PASS. این‌ها اجرای WPF نیستند.
- کامپایل محلی با SDK قدیمی و سازگاری موقت انجام شده و جایگزین build اصلی .NET 10/Windows نیست. ما Windows، برد، full self-test و hardware soak را در این نوبت اجرا نکرده‌ایم. اقدامات بالا منشأ توقف برد یا packet loss را رفع نکرده و persistence capped و باقی مهاجرت نیز حل کامل نشده‌اند.

## آزمایش تفکیکی بعدی روی Windows/برد

۱. build همین commit را اجرا کنید؛ adapter انتخاب‌شده در log را با رابط واقعاً متصل به برد تطبیق دهید. در run اولِ تکرارپذیر، اگر frameها متوقف شدند، منتظر هشدار بمانید و زمان شروع/هشدار/Stop و تمام log تا STOP ACK را حفظ کنید؛ سپس بررسی کنید آیا بعد از resume هشدار پاک می‌شود. این تست را هم با footer روشن و هم خاموش اجرا کنید. اگر هشدار نیامد، اصلاً توقف رخ داده و session واقعاً planar و device-backed بوده یا نه را از census بررسی کنید.
۲. چند run هم‌مدت و با تنظیمات ثابت، ابتدا یک کانال و سپس سه کانال، چند نرخ پایین‌تر و ۳M؛ برای هرکدام produced/sent/dropped، `poll_gap_max_us`، dseq، `nic disc/err`، qdrop، adapter و نوع اتصال را مقایسه کنید. تغییرها را تک‌متغیره نگه دارید. در صورت امکان کابل/پورت/رابط دیگر یا اتصال مستقیم را جداگانه آزمایش کنید؛ تنظیمات driver، offload، interrupt moderation یا receive buffers را فقط با baseline ثبت‌شده و یک تغییر در هر بار بسنجید.
۳. برای اثبات policy DC، trigger و channel coupling را طوری انتخاب کنید که policy گزارش‌شده واقعاً DC باشد؛ waveform و تعداد captureهای درست را در کنار log و gap بررسی کنید. برای AC نیز طولانی‌تر و با الگوی trigger شناخته‌شده تست کنید؛ counter تصمیم‌ها شمارش قطعی eventهای missed نیست.
۴. اگر stop اول تکرار شد، بدون تغییر تصادفی firmware، log کامل diagnostics/PROFILE و علت زمانی توقف را همراه با نسخهٔ دقیق firmware و تنظیمات ارسال کنید؛ instrumentation هدفمند یا تست روی برد برای تفکیک TX، ADC/stage و کنترل Stop لازم است.
