# PYR-Q1..Q8 — لغو query، seam متراکم و رزرو

> به‌روزرسانی بعدی: PYR-I1..I8 سازگاری snapshot، seam و هویت پنجرهٔ Zoom را سخت‌گیرانه‌تر کرد؛ گزارش و کارت جاری در [`PYRAMID_SNAPSHOT_INTEGRITY_2026-10-30.md`](PYRAMID_SNAPSHOT_INTEGRITY_2026-10-30.md) است. قرارداد ثبات ورودی و محدودیت‌های پایین همچنان برقرارند.

تاریخ ۲۰۲۶-۱۰-۳۰؛ هشت راند مرتبط پس از PYR-L1..L8. تغییر به Core و
runnerهای آزمایشی محدود است؛ گزینهٔ preview فقط در File Zoom و همچنان
پیش‌فرض خاموش است. آزمون سادهٔ همین مجموعه در [`TEST_QUEUE.md`](TEST_QUEUE.md)
است؛ نتیجهٔ Windows را هنوز کاربر گزارش نکرده است.

## بازتولید در پایه و نتیجهٔ اصلاح

چهار بازتولید روی **کپی ابزاردار مصنوعی** از Core و همان fixtureها اجرا
شدند؛ hookهای شمارش فقط در scratch بودند و زمان‌بندی فیزیکی یا UI نیستند.

| وضعیت تزریق‌شده | پایهٔ `29a1bd0` | پس از اصلاح |
|---|---:|---:|
| لغو بلافاصله پس از نخستین bucket از ۶۴ | ۶۳ bucket دیگر نوشته شد | ۰ bucket دیگر |
| لغو پس از نخستین projection از ۶۴ | ۲۵۲ نقطهٔ بیشتر و شمارندهٔ hidden ناقص ۱ | ۰ نقطهٔ بیشتر و شمارندهٔ خروجی ۰ |
| یک bucket شامل ۵۰٬۰۰۰ seam داخلی | ۵۰٬۰۰۰ پیمایش خطی seam | ۳۱ مقایسه در دو جست‌وجوی دودویی، همان bucket پنهان |
| شکست مصنوعی getter token در ساخت lease | رزرو با شمارندهٔ lease ساختگی نشت کرد | رزرو پس از retirement آزاد شد |

شکست آخر با `CancellationTokenSource` عمداً disposeشده و جایگزینی کنترل‌شدهٔ
source در یک pool مخصوص تست رخ داد؛ **OOM واقعی یا همهٔ interleavingها**
شبیه‌سازی نشده‌اند. مقایسهٔ seam شمار عملیات است، نه benchmark زمان UI.

## هشت راند و pinهای اختصاصی

| راند | اصلاح/کنترل و آزمایش هدفمند |
|---|---|
| Q1 | overload قدیمی bucket حفظ شد؛ overload جدید token دارد و حتی پنجرهٔ خالیِ لغوشده موفق گزارش نمی‌شود. **۴ pin**. |
| Q2 | checkpoint پیش/بین bucketها و پس از bucket یکتا؛ لغو پس از نخستین bucket واقعی از نوشتن بعدی جلوگیری می‌کند. **۴ pin**. |
| Q3 | token از projector به گردآوری bucket می‌رسد؛ لغو آن مرحله نقطه یا count منتشر نمی‌کند. **۲ pin**. |
| Q4 | projection هر bucket لغو را کنترل می‌کند و countها فقط پس از موفقیت نهایی commit می‌شوند؛ لغو پس از آخرین bucket نیز رد می‌شود. **۵ pin**. |
| Q5 | seamهای درون bucket با lower bound دودویی رد می‌شوند؛ seam تکراری روی مرز بعدی، break باقی می‌ماند و seam ابتدای viewport break تازه نمی‌سازد. **۲ pin**. |
| Q6 | overload قابل‌لغو در ۱۲۰۰ viewport تصادفی با extrema و nonfinite پیمایش مستقیم مقایسه شد. **۱ pin**. |
| Q7 | retirement پس از projection واقعی، query را لغو و claim را تا dispose آخرین lease حفظ می‌کند؛ owner بعدی سپس پذیرفته می‌شود. **۳ pin**. |
| Q8 | `Holder.Acquire` ابتدا lease را می‌سازد و فقط بعد count را زیاد می‌کند؛ خطای ساخت مصنوعی رزرو را جا نمی‌گذارد. **۲ pin**. |

callbackهای داخلی self-test در همان مسیر محاسباتی فراخوانی می‌شوند و فقط
برای تزریق قطعی‌اند؛ API عمومی callback ندارد. لغو همکارانه است: عملیاتی
که در یک bucket شروع شده ممکن است تمام شود و بافرهای فراخواننده پس از
شکست ممکن است بخشی نوشته شده باشند؛ **نباید منتشر شوند**. حتی پس از
بازگشت موفق query، مصرف‌کنندهٔ asynchronous باید پیش از تحویل همچنان
مالک فعلی/retirement را کنترل کند. شمارنده‌های `hidden/edge` فقط پس از
کنترل نهایی لغو commit می‌شوند.

## شواهد و مرز آنها

- Core مصنوعی: **۲۳ pin اختصاصی**؛ بخش Capture **1295/0**، با **164 case
  دیگر skipped**. این full self-test نیست. oracle مستقل runner، **۲۰۰۰
  viewport و ۶۲٬۵۸۹ bucket** از چهار نوع ledger، با **۸۸۰۴ bucket پنهان،
  ۱۴٬۳۴۸ edge break و ۳۹٬۴۳۷ bucket سالم** را با نمونه‌ها و ledger خام و
  شرط عدم bridge مقایسه کرد؛ duplicate و ابتدا/انتهای فایل هم دارند.
- stress موجود slot: **۳۰۰ job روی ۶ thread، ۱۰۲ admission ردشده زیر
  lease بازنشسته و صفر builder هم‌پوشان**. این شبیه‌سازی proof همهٔ
  زمان‌بندی‌ها، UI یا سخت‌افزار نیست.
- **۸/۸ جهش رفتاری منتخب** جداگانه روی کپی Core کامپایل و با failure گروه
  متناظر Q1 تا Q8 رد شدند. **۶/۶** runner ناقص/معیوب به‌درستی exit غیرصفر
  دادند. guard ساختاری Q **38/38**، guardهای منطبق C و L به‌ترتیب
  **49/49 و 62/62**؛ static متنی، proof معنایی یا جای کامپایلر نیست.
- regression مصنوعی Pyramid/Zoom/Lazy/Reference/Trigger/Seam/Snapshot/Sparse/
  Lifecycle **9/9** و سه generator استخراجی **3/3**. چهار هدف غیر-WPF و
  runner Q با reference اسمبلی‌های net472 به‌طور مستقیم type-check شدند
  (**5/5**)؛ این MSBuild ویندوز، اجرای Framework، WPF یا SciChart واقعی نیست.
- static جامع روی snapshot نهایی **512/512**؛ firmware host عادی و
  ASan/UBSan هرکدام **271/271**، port stub در هر دو حالت **187/187**،
  FFTA در هر backend **27/27** و Python SDK با NumPy **29/29**. firmware
  و SDK در این مجموعه تغییر نکردند؛ اینها ARM، فلش یا آزمون برد نیستند.
- یک اجرای نمونهٔ benchmark قبلی L روی Linux/Core 3.1 پس از Q برای ۲ میلیون
  نمونه: آماده‌شدن **35.706 ms**، direct ‏p50/p95 **8.614/9.839 ms**،
  Scope استخراجی با chart ساختگی **0.473/0.636 ms**. partition، مراحل و
  تخصیص‌ها متفاوت‌اند؛ این اعداد تضمین speedup، latency UI یا peak RAM نیستند.

`FirstSeamAtOrAfter` فقط پیمایش seam **درون index مالک** را به جست‌وجوی
دودویی تبدیل می‌کند؛ `CaptureGapBoundaries.ForWindow` در مسیر UI هنوز ledger
را جداگانه خطی اعتبارسنجی می‌کند، پس برای کل UI ادعای O(log G) نمی‌شود.
slot محصول حداکثر **48 MiB payload اضافی** با سقف ۴ میلیون نمونه رزرو
می‌کند؛ منبع، chart، بافرها، سربار آرایه، GC و self-test جزو آن نیستند،
بنابراین سقف کل/peak RAM یا مصونیت از OOM نیست. ورودی باید تمام عمر cache
ثابت بماند. ledger خالی، FNV یا telemetry اثبات پیوستگی فیزیکی یا اصالت
header نیست. seam روی دادهٔ گمشده زمان مصنوعی نمی‌سازد.

## جایگاه و کارهای باز

فازهای ۱–۴ و پذیرش بازند: Windows build/full self-test/WPF و SciChart واقعی،
seam و RAM/latency واقعی، switching/DPT فراتر از پنجرهٔ دستی، کارایی واقعی
MSO، سایر roadmap و برد/firmware/metrology. SciChart محفوظ است و فاز ۵ منوط
به gateها و تعیین تکلیف ریسک‌هاست؛ S2P به دادهٔ واقعی یا منبع معتبر نیاز
دارد. برآورد **۸ تا ۱۸ راند دیگر** شامل آزمون و پذیرش است، نه شمار کل، و
غیرقطعی است؛ SPI پرسرعت واگذارشده در آن نیست. برد LA فعلی فقط Port H دارد؛
Port D و خطوط بدون اتصال خاموش و پشتیبانی نرم‌افزاری ۱۶ خط محفوظ است.
