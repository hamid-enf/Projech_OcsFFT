# ENF Instrument Studio — هویت تصویری و اصلاح هم‌زمانی فایل Scope

## نام و تصویر

نام نمایشی جدید **ENF Instrument Studio** است: علاوه بر اسیلوسکوپ و FFT، امکانات ابزارهای آنالوگ/دیجیتال، سریال، DSP و آزمایشگاه‌های مهندسی را پوشش می‌دهد و امضای ENF را نگه می‌دارد. عنوان پنجره‌ها، About، متن‌های نمایشی و گزارش‌های تولیدی، metadata محصول در پروژه‌های اصلی و صفحهٔ آغازین هماهنگ شدند. متن قدیمی About که امکانات فعلی را صرفاً «roadmap» می‌نامید اصلاح شد.

نشان سه‌بعدی جدید در `src/OcsFFT.App/Resources/enf-instrument-studio-mark.png` منبع اصلی است: پنل فلزی، موج آنالوگ فیروزه‌ای، پالس دیجیتال و طیف که در یک خط به هم وصل‌اند. `tools/build_brand_assets.py` با Pillow نسخهٔ برش‌خوردهٔ About (`*-mark-ui.png`)، آیکون ICO با فریم‌های ۱۶/۲۴/۳۲/۴۸/۶۴/۱۲۸/۲۵۶ و صفحهٔ آغازین را می‌سازد. نسخهٔ About به‌صورت WPF Resource ثبت شده؛ `app.ico` در EXE و URI همهٔ پنجره‌ها باقی است. برای بازتولید: `python -m pip install Pillow` و سپس `python tools/build_brand_assets.py` از ریشهٔ مخزن. روی ویندوز فونت Arial و روی محیط فعلی DejaVu Sans استفاده می‌شود؛ خود خروجی‌های تصویری در مخزن ثبت‌اند.

**سازگاری:** نام اسمبلی، namespace، مسیرهای دادهٔ کاربر، `ENFLOG` و هویت قانون فایروال (`ENF OcsFFT UDP`) عمداً تغییر نکردند. عبارت قدیمی در برخی توضیحات تاریخی و بردار آزمون CRC هم نام محصول در UI نیست. تغییر متن گزارش‌های تولیدی ممکن است در مقایسهٔ *byte-for-byte* با گزارش‌های نسخهٔ قدیم تفاوت ایجاد کند؛ فرمت‌ها و محاسبات دست‌نخورده‌اند.

## شکست Windows در `ScopeSessionAuditTests.OfflineConverter`

Windows علاوه بر `FileAccess`، **share mask هر دو handle** را می‌سنجد: writer با `FileAccess.Write, FileShare.Read` فعال است، اما readerِ `Inspect` با `FileShare.Read` اجازهٔ هم‌زمانی به write handle موجود نمی‌دهد و قبل از بررسی completion marker با `IOException` می‌افتد. خواننده‌های `Inspect`، `ReadFrames`، کپیِ `Recover` و indexed view اکنون با `FileShare.ReadWrite` باز می‌کنند؛ writer همچنان فقط خواندن هم‌زمان را مجاز می‌گذارد. CRC و completion marker در `Convert` عوض نشده‌اند: فایل فعالِ بدون مهر پایانی با `InvalidDataException` **قبل از ساخت خروجی** رد می‌شود؛ فایل sealed در حضور یک write handle قابل خواندن و تبدیل است. در خودآزمایی، write handle قطعی روی فایل sealed نگه داشته می‌شود تا روی Windows عدم سازگاری share قبل از اصلاح دوباره قابل بازتولید باشد؛ آزمون فعال بودن writer و عدم وجود فایل موقت/ناقص نیز باقی است.

## شواهد و محدودیت‌ها

- ساخت Core با `csc` مرجع .NET Framework 4.7.2: موفق (تنها warning ابزار قدیمی دربارهٔ `-noconfig`).
- بخش واقعی `Capture & session` روی Linux/.NET Core 3.1 با مدل `System.Web.Extensions`: **1422 PASS / 0 FAIL / 225 skipped**؛ آزمون‌های جدید share، indexed playback و رد فایل بدون مهر PASS.
- بخش واقعی `Signal Lab` در همان محیط: **2222 PASS / 0 FAIL / 207 skipped**.
- probe مستقل خواندن/تبدیل sealed در حضور write handle و رد active بدون خروجی: **۸ PASS**.
- `tools/test_instrument_studio_brand.py`: **۱۰ PASS**؛ mirror icon/title: **۱۰/۱۰** و **۶/۶**؛ mirror MAT/VCD: **۷ PASS**؛ guardهای مرتبط با عنوان/آیکون/Scope: **۴ PASS**.

**Windows WPF/Explorer، build کامل برنامه و آزمون واقعی اشتراک فایل روی NTFS در این sandbox لینوکسی قابل اجرا نیستند.** خودآزمایی Windows کاربر باید دوباره اجرا شود؛ انتظار: `Scope logger audit` بدون `IOException` و `Failed: 0`. این نتیجه هنوز ادعای مشاهدهٔ اجرا روی Windows نیست.
