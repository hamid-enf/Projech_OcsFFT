# خروجی کامل Scope Logger و مرورگر بزرگ ENFLOG — آزمون و محدودیت‌ها

## تشخیص «فایل باز می‌شود ولی داده دیده نمی‌شود»

فایل خرابِ موردنظر کاربر در workspace موجود نیست؛ بنابراین **علت دقیق همان فایل معلوم نیست**. دو محدودیت قابل‌تکرار داریم: Excel در هر sheet فقط ۱٬۰۴۸٬۵۷۶ ردیف (با header: ۱٬۰۴۸٬۵۷۵ نمونه) نشان می‌دهد؛ CSV بزرگ‌تر از این مقدار اگر با Excel باز شود، **تمام ردیف‌ها نمایش داده نمی‌شوند**، حتی اگر روی دیسک وجود داشته باشند. جداکنندهٔ منطقه‌ای بعضی محیط‌ها، از جمله NL، کاما را به‌طور خودکار تشخیص نمی‌دهد؛ از Excel → Data → From Text/CSV با delimiter=`comma` استفاده کنید. ستون `value` نهمین ستون است؛ روی gap مقدار خالی و ستون `missing` تعداد نمونه‌های **ضبط‌نشده** را نشان می‌دهد؛ اینها نمونهٔ حذف‌شده هنگام تبدیل نیستند. TSV یا فایل خلاصه جایگزین CSV کامل نیست.

برای تشخیص مستقل از UI (بدون نصب pandas و با مصرف حافظهٔ ثابت):

```bash
python tools/ScopePreviewProbe/verify_full_csv.py my-session.csv
python tools/ScopePreviewProbe/verify_full_csv.py my-session.csv.gz --expected-samples 1048576
```

در Python معمولی: `csv.DictReader(open('my-session.csv', newline='', encoding='utf-8-sig'))` یا `csv.DictReader(gzip.open('my-session.csv.gz', 'rt', newline='', encoding='utf-8-sig'))`. در pandas: `pd.read_csv('my-session.csv.gz', compression='gzip', chunksize=100_000)` و chunkها را یکی‌یکی پردازش کنید. `pd.read_csv(...)` بدون chunksize در هر دو فرمت کل جدول ۱۰ستونی را در RAM می‌سازد؛ برای فایل چندمیلیونی RAM بسیار بیشتر از اندازهٔ دیسک لازم دارد. در CSV کامل هر سطر شامل UTC، کانال، نوع، نام/واحد، اندیس قاب و offset است؛ برای بازسازی اندیس نمونهٔ شبکه در قاب‌های indexed از `first_index + offset` استفاده کنید. همهٔ `kind`ها لزوماً Waveform نیستند (FFT و metric و gap نیز ثبت می‌شوند).

## تغییرات lossless

- **CSV · full** همچنان همان ترتیب، header و بایت‌های قبلی را دارد؛ مقدار `value` برای هر نمونه دقیقاً با `double.ToString("R", InvariantCulture)` نوشته می‌شود. بافر بزرگ‌تر شده و مسیر نوشتن واحد با نسخهٔ فشرده مشترک است.
- **CSV.gz · full (compact)** گزینهٔ جدیدی است: دقیقاً همان بایت‌های CSV کامل در gzip استاندارد؛ header و ردیف یا مقدار حذف/گرد نمی‌شوند. Python مستقیماً می‌خواند؛ برای Excel ابتدا از حالت CSV کامل استفاده کنید یا gzip را باز کنید، و همچنان سقف ردیف Excel پابرجاست. فایل با نام موقت ساخته می‌شود؛ لغو/خطا آن را پاک می‌کند. `.enflog` مبدا دست‌نخورده می‌ماند.
- **XLSX · full** فرادادهٔ ثابت هر قاب را یک بار قالب‌بندی می‌کند و رشته‌های تکراری را در `sharedStrings.xml` ذخیره می‌کند. نگهداری رشته‌های یکتا تا ۶۵٬۵۳۶ مدخل محدود است؛ فراتر از آن cell متنی inline نوشته می‌شود، نه اینکه سطر حذف شود. هر ۱٬۰۴۸٬۵۷۵ نمونه sheet جدید می‌گیرد. شیوهٔ خواندن همچنان XLSX معمولی است. هیچ ردیف نمایشی/خلاصه‌ای جای full را نگرفته است.
- موازی‌کردن نوشتن XLSX به ZIP واحد با وابستگی ترتیبی sheet و row ممکن است پیچیدگی حافظه/IO و ریسک خرابی فایل را بالا ببرد؛ به‌جای ادعای سرعت چندنخی، قالب‌بندی و حجم کار تکراری در pipeline کاسته شده است. تبدیل همچنان خارج از acquisition، روی worker انجام می‌شود.

## آزمون مصنوعی (Linux/.NET Core 3.1؛ نه سرعت تضمینی Windows)

منبع `big.enflog` مصنوعی، ۱٬۰۴۸٬۵۷۶ نمونه در ۱۶ قاب، ۸٬۳۸۹٬۵۸۴ بایت:

| خروجی | بایت | مدت Convert با Inspect |
|---|---:|---:|
| CSV کامل قبلی و فعلی | ۱۰۲٬۸۵۴٬۱۰۵ | فعلی ~۵۹۶ ms؛ قبلی ~۶۲۹ ms |
| CSV.gz کامل جدید | ۱۵٬۶۲۸٬۳۱۷ | ~۹۹۰ ms |
| XLSX کامل قبلی | ۶۱٬۲۹۲٬۱۷۸ | ~۷٬۷۳۵ ms |
| XLSX کامل جدید | ۶۱٬۱۷۸٬۵۵۰ | ~۶٬۷۹۱ ms |

در CSV خام نسبت به باینری حدود ۱۲٫۳ برابر حجم از schema و تکرار متادیتا می‌آید. gzip آن را به حدود ۱۵٫۲٪ CSV خام می‌رساند؛ فشرده‌سازی زمان CPU اضافی دارد. XLSX full تنها حدود ۰٫۲٪ کوچک‌تر و در این آزمایش حدود ۱۲٪ سریع‌تر شد؛ انتظار کوچک‌شدن چشمگیر XLSX full با همان ۱۰ سلول در هر نمونه واقع‌بینانه نیست. در Python `csv.DictReader` برای **هر دو فایل** دقیقاً ۱٬۰۴۸٬۵۷۶ سطر داده، بدون gap و بدون nonfinite، خواند؛ CSV فعلی با فایل پیشین byte-for-byte برابر بود. XLSX جدید در `openpyxl.load_workbook(read_only=True)` به‌صورت streaming با **۱٬۰۴۸٬۵۷۶ داده و دو header در دو sheet** کامل خوانده شد (~۷۲ ثانیه برای parse همهٔ سلول‌ها). بنابراین «باز می‌شود ولی داده نیست» برای *این fixture* بازتولید نشد؛ برای عیب‌یابی فایل واقعی باید خود `.csv`/`.enflog` و ابزار/نحوهٔ بازکردن آن بررسی شود.

Core self-test بخش Capture & session: **۱۴۲۹ passed، ۰ failed** با مدل Framework در Linux؛ شامل مقایسهٔ byte-for-byte CSV و gzip، XLSX shared strings و rollover، لغو و پاکسازی. پروب‌های static UI نیز pass شدند. **WPF/Excel خود Windows و رفتار تعاملی mouse در این محیط اجرا نشده‌اند**.

## مرورگر بزرگ در Signal Lab

گزینهٔ `Browse large .enflog` همان مرورگر فایل-backed را باز می‌کند، ولی نمودارش اکنون `NativeScopeChart` است. Header/راهنما/label/status منابع رنگ theme را می‌گیرند. drag چپ pan؛ drag راست به راست zoom in و به چپ zoom out؛ wheel zoom، Shift-drag zoom-box؛ دکمه‌های Start/Back/Forward/End/Zoom/Fit برای حرکت رفت‌وبرگشت. محدوده به یک epoch کران‌بندی می‌شود و eventهای پیاپی drag با debounce درخواست دیسک را کم می‌کنند. viewport همچنان حداکثر ۲۰۴۸ نقطهٔ **فقط نمایشی** می‌گیرد؛ `Save exact range` و handoff محدود به ۸۱۹۲ نمونه از اصل CRC-checked می‌خوانند. PC visual play خروجی DAC ندارد. `.enfcap` ضبط/بازکردن capture جداگانه است و به `.enflog` تبدیل خودکار نمی‌شود.
