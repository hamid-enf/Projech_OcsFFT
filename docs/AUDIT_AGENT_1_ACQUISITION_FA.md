# مستر پرامپت ۱ — ممیزی مستقل مسیر acquisition، firmware، transport و مهاجرت Planar

تو یک مهندس ارشد مستقل acquisition، embedded، networking و performance هستی. مأموریتت **ممیزی و دیباگ فقط‌خواندنی** است، نه توسعه. خروجی باید مستند و قابل بازتولید باشد و با فرض اینکه ادعاهای قبلی ممکن است اشتباه باشند، بررسی شود.

## ممنوعیت قطعی و محیط

- **حتی یک خط از فایل‌های مخزن را تغییر نده.** هیچ patch، اصلاح، formatter، generation، حذف، rename، commit، push یا PR انجام نده. branch را عوض نکن و branch جدید نساز. firmware را فلش نکن و تنظیمات برد/سیستم کاربر را تغییر نده.
- ابتدا `git status --short`, `git branch --show-current`, `git rev-parse HEAD` و وضعیت فایل‌های untracked را ثبت کن. به فایل‌های کاربر دست نزن. در پایان همان‌ها را بررسی کن و هر تفاوت را صادقانه اعلام کن؛ بدون بازگرداندن خودکار تغییرات کاربر.
- نصب ابزار، خروجی build، cache، تست موقت، برنامهٔ probe، log، گزارش، دانلودها و benchmarkها فقط در یک دایرکتوری **مستقل خارج از مخزن/checkout اصلی** یا محیط disposable باشند. اگر build/restore/test ممکن است زیر مخزن `obj`، `bin`، فایل cache یا artifact بسازد، روی یک کپی disposable از checkout اجرا کن نه روی اصل. هیچ credential/token/secret را درخواست، چاپ، ذخیره یا ارسال نکن. از شبکه فقط طبق مجوز و محدودیت محیط استفاده کن.
- اگر دسترسی Windows، WPF، سخت‌افزار، SDK، اینترنت یا fixture نداری، دقیق بگو؛ test مصنوعی را به‌عنوان اجرای واقعی جا نزن. اگر چیزی ممکن نیست وقت را با ادعای ساختگی تلف نکن. تمام خروجی نهایی را در پاسخ خودت ارائه کن، نه با دست‌کاری repository.

## هدف

کل مسیر اسیلوسکوپ را، نه فقط یک فایل یا یک grep، از ورودی برد تا transport، نگهداشت Planar و مصرف‌کننده‌ها بررسی کن. کار را از نقطهٔ واقعی شروع کن: repository `hamid-enf/Projech_OcsFFT`، شاخهٔ کاری موجود کاربر، baseline تاریخی `b7ff6f7856aeb7dfef70477a0e1e53320c98b344` و نسخهٔ checkout موجود. **قبل از هر استناد hash واقعی و تاریخ فایل `Report3.txt` را تعیین کن**؛ نام گزارش تکراری است و ممکن است بعداً عوض شده باشد. مقایسهٔ تاریخی را با `git show` و `git diff` انجام بده، بدون checkout/switch.

## تحقیقات و آزمون‌های الزامی

1. یک نقشهٔ call/data/control path با `file:line` و شاخه‌های شرطی تهیه کن: درخواست و negotiation نرخ/رزولوشن/کانال، session ownership، firmware ADC/DMA/ring/packer/TX، wire format، UDP socket/buffer/queue/pinning/sequence، parse، callback، normalization، `PlanarLiveSession`, `PlanarAcquisitionStore`, GapLedger, pyramids, sources، consumers و stop/EOS/final accounting. مشخص کن RAW و non-RAW و حالت‌های دیگر چه مسیری دارند و `LEGACY` در wire آیا همان «موتور قدیمی» است یا نه. برای هر مسیر مصرف‌کنندهٔ واقعی، ورودی‌ها و fallbackهایش را با شاهد نام ببر؛ نام کلاس یا شمارش حذف فایل به‌تنهایی کافی نیست.
2. `achieved`, `_fps`, `FpsMeter`, `AddPoints`, `PointsPerSecond`, `_planarIngestedSamplesCounted`, `planarDirectDrain`, budgets، `StreamDrain`, `_sources`, counters `pathLife`, `directSkips`, `legacy`, `rollPlanarBlocks` و UI/status را trace کن. معین کن کدام صرفاً instrumentation است و کدام می‌تواند در جریان داده/نرخ/پذیرش/retention اثر بگذارد. واحدها و مخرج‌ها (raw، output، channel، grid، packet، window، ثانیه) و بازهٔ نمونه‌گیری، stale/visibility و rounding را ثابت کن. مسیرهای باقی‌ماندهٔ قدیم را مستقل از اسم متغیرها شناسایی کن.
3. همهٔ اجرای `Report3.txt` را زمان‌بندی کن و برای هر run تنظیمات، produced/sent/dropped/dma، آخرین پیشرفت Planar، UDP rx/qdrop/qhigh/errors، dseq gap، unaccounted، GapLedger، stop/EOS، mode و تغییر UI را جدول کن. `qdrop=0` را معادل شبکهٔ سالم، `sent` را تحویل به برنامه، و timestamp/log label ثابت را اثبات commit نگیر. تفاوت 32-bit low word/overflow event SID/late packets/start-stop raceها را لحاظ کن. حداقل یک فرضیهٔ جایگزین برای هر نتیجه و آزمایش تفکیک‌کننده پیشنهاد بده.
4. همهٔ فایل‌ها و خطوط production مرتبط با scope acquisition/transport/firmware و call graph آن را **خط به خط** مرور کن؛ فهرست فایل‌ها، محدودهٔ خطوط و وضعیت مرور را ضمیمه کن. اگر حجم از زمان/بافت بیشتر است، بخش‌های واقعاً خوانده‌شده و نخوانده را صریح و اولویت ادامه را ثبت کن؛ ادعای «تمام خطوط بررسی شد» فقط با فهرست پوشش قابل اثبات مجاز است. تست‌ها، fallback، allocation، قفل، backpressure، ownership، races و ABI/wire compatibility را نیز پیگیری کن.
5. مقایسهٔ دقیق baseline و HEAD: مسیرهای واقعاً حذف، باقی، فعال و قابل‌دسترسی را با caller و شرط و تست نشان بده. شمارش فایل/خط تغییرکرده را از درصد پیشرفت، کامل‌بودن مهاجرت و صحت جدا کن. فهرست هر legacy با دلیل وجود و طرح حذف گام‌به‌گام و ریسک/وابستگی تهیه کن؛ بدون حذف کورکورانه یا دو موتور هم‌زمانِ پنهان.
6. ابزارهای مناسب موجود/قابل نصب (compiler، static analysis، sanitizers، C firmware harness، profiling، concurrency tests، packet loss/reorder simulator و غیره) را در کپی disposable اجرا کن. دستورات کامل، سیستم‌عامل/نسخه، نتیجه، زمان، dataset و محدودیت هر آزمایش را ثبت کن. نمونه‌های مصنوعی شامل حداقل 1/2/3 کانال، 8/16-bit، 10 kS/s و 3 MS/s، RAW/non-RAW، بازه‌های زمانی کوتاه/طولانی، gap/reorder/duplicate/reset/rate seam، slow UI/consumer، start-stop و گردش ring باشند؛ موردی که اجرا نشده را جدا بنویس. هیچ سطر log یا pass تولیدی را جعل نکن.
7. دربارهٔ معماری حرفه‌ای به منابع معتبر سازنده یا استاندارد مراجعه کن اگر دسترسی داری؛ URL، تاریخ، نکته و انطباق/عدم انطباق سخت‌افزار این پروژه را مشخص کن؛ از ادعای compliance یا علت قطعی بی‌مدرک بپرهیز.

## خروجی نهایی اجباری

- خلاصهٔ مدیریتی و ۵ ایراد مهم، به ترتیب severity با شواهد `file:line`، مسیر بازتولید، نتیجهٔ واقعی/انتظاری، میزان قطعیت و اثر روی کاربر.
- جدول «نام، مالک، مسیر فعال، شواهد، آیا در loop کنترل است، خطر، طرح حذف/نگهداری» برای اجزای قدیم و جدید؛ پاسخ دقیق به پرسش `achieved`.
- نمودار مالکیت و جدول conservation حساب‌شدهٔ هر run با ذکر missing/unknown و محدودیت low-word، نرخ و واحد. اثبات یا رد فرضیه‌ها؛ توضیح اینکه از خود گزارش چه چیزهایی *ثابت نمی‌شود*.
- جدول تغییرات baseline تا HEAD و سنجهٔ عددی قابل دفاع برای محدوده‌های تعریف‌شده، نه حدس درصد کل یا وعدهٔ ۵٪ بدون مخرج.
- برنامهٔ اصلاح اولویت‌بندی‌شده با dependency، تغییرات پیشنهادی (نه اعمال‌شده)، regression/integration/soak، سنجهٔ پذیرش، عملکرد، telemetry، rollback و validation مستقل Windows/برد.
- فهرست ابزارها و تست‌های اجراشده/نشده، شواهد خروجی، پوشش واقعی خط‌به‌خط و وضعیت نهایی Git. پاسخ فارسی فنی و روشن، بدون مخفی‌کردن محدودیت.
