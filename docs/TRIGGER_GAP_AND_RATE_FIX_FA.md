# اصلاح محدود trigger و telemetry پس از دو ممیزی

## تغییرات این راند

### gap در paced re-arm

- gap معلوم در preflight `FeedPacedRearm` و `RearmAtPublishedTail` به‌صورت `WireCaptureDiscontinuityException` اعلام می‌شود؛ خطاهای دیگر همچنان fault می‌کنند.
- `RecoverPacedRearmGap` فقط وقتی gap واقعاً در بازهٔ retained دیده شده، store/generation، capture، calibration/rate، owner، cursor، plane order، clock و health معتبرند، cursor همهٔ planeها را به published tail همان snapshot می‌برد. مقدار برگشتی تعداد **موقعیت‌های grid شامل hole** است، نه تعداد نمونه‌های دریافت‌شده یا رخدادهای ازدست‌رفته. دسترسی انحصاری به cursorها همچنان قرارداد caller است و این یک تراکنش اتمی چندقفل نیست.
- در AC، candidate هنوز منتشر نشده و دور ریخته می‌شود؛ در DC candidate پیشین قبلاً منتشر شده است. سپس trigger تازه ساخته می‌شود؛ `Reset()` برای فیلتر AC کافی نیست چون state را نگه می‌دارد. scanner تازه پیش از firing به اندازهٔ prehistory موردنیاز پیش می‌رود و در صورت مشاهدهٔ gap جدید، candidate را رد می‌کند. فیلتر تازه از warm-up تعریف‌شدهٔ خودش شروع می‌کند؛ این ادعای بازسازی تاریخ فیزیکی AC پیش از gap یا تضمین settling در زمان دلخواه نیست.
- تعداد recovery و grid position ردشده در هشدار UI و STOP summary به‌صورت جداگانه گزارش می‌شود. eventهای احتمالی حین re-arm می‌توانند از دست بروند. اگر span از retention خارج شده، rate/calibration تغییر کرده، منبع نامنطبق است یا store fault شود، بازیابی به‌جای پنهان‌کردن مشکل رد می‌شود. gap در حین feed که به شکل eviction/ingress ambiguity دیده شود همچنان fail-closed است؛ این تغییر recovery تمام خطاها یا قطع همهٔ stopها نیست.
- catch قبلی discontinuity در مسیر capture نیز state trigger قابل استفاده‌مجدد را retire می‌کند؛ چون `AcCoupledStreamTrigger.Reset()` تاریخچهٔ capacitor را حفظ می‌کند.

### نرخ نمایش

- برچسب `achieved` با `processed throughput ≈ ... pts/s per channel (last frame window)` جایگزین شده؛ `fs` به `grid fs` تغییر نام داده است. وقتی برنامه idle است throughput قبلی نمایش داده نمی‌شود.
- direct planar، شمارش ingest را با نسبت `RawSamplesPerOutputSample` به **تخمین** نقاط grid پردازش‌شده تبدیل می‌کند، از جمله HighRes با نسبت ۲D. remainder گروه‌ها بین tickها نگه داشته و هنگام تغییر نسبت/تعداد plane پاک می‌شود. مسیرهای پردازش chunk و synchronized block طول خروجی واقعی پردازش‌شده را می‌شمارند، نه طول raw ورودی.
- این مقدار اثبات نرخ ADC، delivery واقعی، تعداد نقاط ترسیم‌شده یا نرخ فیزیکی بی‌وقفه نیست. direct صرفاً تخمینی است: mode change هم‌زمان با ingest، seam، decimation و grouping، clock مشترک UI و بسته‌شدن پنجره فقط با frame دقت آن را محدود می‌کنند. هیچ gate اکتساب با این عدد کنترل نمی‌شود.

## آزمون‌های انجام‌شده در Linux sandbox

- پیش از پیاده‌سازی تست جدید به علت نبود API جدید در build شکست خورد؛ پس از افزودن آن، harness سازگاری Core روی SDK موقت ۳.۱، با فایل‌های سازگاری و محدودیت‌های ذکرشده در گزارش‌های قبلی: **Planar ۵۴۱ قبول، صفر خطا**. این build رسمی .NET 10 نیست.
- شامل ۱۰۰ gap مصنوعی پیاپی، سه plane، نرخ اسمی ۳ MS/s و بررسی تازه‌بودن windows؛ این تست یک شبیه‌سازی بدون wall-clock واقعی، شبکه یا برد است. همچنین mismatch نرخ/owner، عدم وجود gap، ترتیب plane، تکرار recovery و reset و تغییر grid تست شدند.
- Bridge **۴۷/۰**؛ API recovery و rate counter از اسمبلی مستقل compile و اجرا شدند؛ FastMetrics harness چهار مورد پاس. guardهای Python با mutation controls، syntax parser روی فایل‌های C# تغییرکرده و `git diff --check` پاس شدند. `tools/static_checks.py` طی انتظار بیش از سه دقیقه خروجی یا پایان نداشت و متوقف شد؛ آن را پاس‌شده حساب نمی‌کنیم. این بررسی‌ها build یا WPF integration واقعی نیستند.

## اعتبارسنجی لازم و مشکلات باقی‌مانده

در Windows با SDK اصلی ابتدا build برنامه، سپس runner مناسب را اجرا کنید:

```powershell
cd OcsFFT_Solution
dotnet build .\src\OcsFFT.App\OcsFFT.App.csproj -c Release
dotnet run --project .\tests\OcsFFT.App.Planar.Tests\OcsFFT.App.Planar.Tests.csproj -c Release
```

Runner ویندوزی hidden-window است و برد را اثبات نمی‌کند. سپس rolling و triggered را با ۲ و ۳ کانال، AC و DC و نرخ‌های پایین تا ۳ MS/s تحت Run/Stop و تغییر تنظیمات بررسی کنید. برای trigger بعد از gap باید capture جدید صرفاً پس از prehistory جدید باشد، warning و summary قابل مشاهده باشند و خطاهای reset/eviction همچنان صادقانه متوقف کنند. مدت، mode، coupling، مشخصات board/firmware، شروع/پایان، وضعیت persistence و log کامل را ثبت کنید. در مقایسهٔ baseline و جدید، تنظیمات و دستگاه/شبکه باید یکسان باشند.

loss شبکه/firmware/OS و منشأ گزارش `Report3`، تلفات persistence، تضمین دقت AC stateful برای هر حالت، عملکرد همهٔ labها و حذف کامل fallbackهای قدیمی در این راند رفع یا اثبات نشده‌اند؛ این‌ها نیازمند ممیزی و آزمون مستقل بیشتر، و در برخی موارد سخت‌افزار هستند. از موفقیت self-test کاربر یا harness مصنوعی نمی‌توان نتیجهٔ صحت میدانی گرفت.
