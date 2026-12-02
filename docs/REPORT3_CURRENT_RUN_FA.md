# بررسی Report3 و تغییرات این راند

مبنای تحلیل، `Report3.txt` در commit `49d50c7` است؛ فایل گزارش تغییر داده نشده است. تاریخچهٔ ۳۰ commit اخیر مرور شد. این مقایسه، آزمایش A/B همسان با firmware، کانال، نرخ، طول اجرا و بار یکسان نیست و نتیجهٔ عملکردی قطعی دربارهٔ موتور قدیم/جدید نمی‌دهد. `wire=LEGACY` نام فرمت wire است، نه اثبات استفاده از موتور قدیمی.

## آنچه لاگ واقعاً نشان می‌دهد

- تست خود کاربر ۱۲۶۲ assertion موفق و صفر شکست دارد، ولی فقط ۳۱ مورد از ۲۷۱ Core در بخش Oscilloscope اجرا شده؛ ۲۴۰ Core و ۵ external رد شده‌اند. این master suite نیست.
- اجرای نخست (`Report3.txt:344–364`) برد `produced=sent=287791755` گزارش می‌کند، اما ۶۰۲۶ جهش dseq و برآورد ۱٬۴۵۶٬۷۹۵ نمونهٔ توضیح‌داده‌نشده برای هر کانال ثبت شده است. اجرای دوم (`:464–484`) ۲۹۱ جهش و برآورد ۷۰٬۳۵۵ دارد؛ اجرای کوتاه سوم (`:495–515`) صفر جهش دارد. تخمین‌ها تعداد قطعی نمونهٔ فیزیکی از دست رفته نیستند.
- در اجرای triggered (`:517–559`) شمار frame در ۴۵۱۰ ثابت و هشدار توقف ingress صادر شده است. حساب STOP: `produced=12090133`, `sent=1068500`, `dropped=dma_overrun=11021633`. در firmware این عنوان ناشی از `lost` محاسبه‌شده توسط `port_engine_status64` و پیشروی `pack_pos` است؛ معادل مستقیم شمارندهٔ سخت‌افزاری ADC OVR نیست. `adc_stage_high_water=248` پس از حساب loss به‌تنهایی نبود overwrite/backlog قبلی را ثابت نمی‌کند. علت توقف نامعلوم است.
- اجراهای `:659–678` و `:702–721` به‌ترتیب ۲۹ و ۹۳ جهش dseq دارند. در اجرای persistence (`:770–884`, `:910–912`) reader بارها از retention عقب مانده؛ board `produced=sent=123823773` و `dropped=0` ولی ۱۰۳٬۷۵۲ جهش dseq و برآورد ۲۵٬۱۲۶٬۹۴۶ نمونه/کانال گزارش شده است. `qdrop=0` فقط صف داخلی برنامه را توصیف می‌کند، نه NIC، OS یا کل شبکه. dseq و GapLedger منابع مستقل loss فرض نمی‌شوند.
- در census همین گزارش، پیش از فعال شدن persistence (`00:04:09.058`) میانهٔ تقریبی fps برابر ۶۹ و alloc برابر ۹۲۶۷ KB/s است؛ در بازهٔ persistence به‌ترتیب ۵۵ و ۴۶۴۴ و median tick حدود ۶٫۸ ms است. NIC discard در نمونه‌های همان بازه میانه حدود ۵۰۵۸/interval دارد، اما انتخاب interface و زمان‌بندی نمونه‌ها تضمین‌شده نیست. این‌ها همبستگی‌اند، نه اثبات اینکه persistence باعث packet loss شده است.

## تغییرات و دامنهٔ ادعا

1. **گزارش diagnostic خام:** fold قبلی bucketهای کامل pyramid را می‌خواند و ممکن بود gap در partial bucket انتهایی را نبیند و `gap=no` بنویسد. اکنون گزارش، snapshot و GapLedger را لحاظ می‌کند؛ در discontinuity عددهای کامل‌نما منتشر نمی‌کند. تست Core با دادهٔ سالم و gap واقعی در انتهای partial bucket، خروجی قبلی و جدید را مقایسه می‌کند. این تغییر مسیر گزارش است، نه ترمیم نمونه‌های ازدست‌رفته.
2. **stale ingress:** علاوه بر هشدار موجود، خروجی اندازه‌گیری stale در UI/SCPI، session results، logger، assistant و QuickPhase مهار و وضعیت stale پس از Stop حفظ می‌شود تا Clear یا شروع جدید. census دیگر stall را `aligned` نمی‌نامد. تست WPF مصنوعی SCPI و guardهای ساختاری اضافه شده؛ اثر روی lifecycle واقعی، همهٔ مصرف‌کنندگان، و رفتار روی برد هنوز در Windows اثبات نشده است. trace قبلی می‌تواند روی صفحه بماند و از آن نتیجهٔ صحت سیگنال گرفته نشود.
3. **تشخیص firmware، نه رفع علت stall:** سه site append-only در profile اضافه شده: `ADC_LOSS_CURSOR_SPREAD` و `ADC_LOSS_NO_COMMON` فاصلهٔ cursorها و نبود بازهٔ مشترک را فقط هنگام loss poll به واحد grid sample مشاهده می‌کنند؛ `DATA_TX_REFUSED` تلاش‌های ناموفق ارسال data را می‌شمارد، نه تعداد بسته‌های منحصربه‌فرد ازدست‌رفته. مقادیر u64 اشباع‌شده به u32 گزارش می‌شوند؛ siteهای صفر ممکن است در profile وجود نداشته باشند. هیچ‌کدام علت سخت‌افزاری را به‌تنهایی مشخص نمی‌کند؛ firmware و host جدید هر دو باید نصب شوند. پروفایل با start/reset پاک می‌شود و بررسی overhead روی برد باز است.
4. **watchdog برای runner کنسولی:** `tools/run_core_suite_watchdog.py` یک process جدا را با startup deadline و deadline از آخرین `[RUN]` کنترل می‌کند، timeout را با کد ۱۲۴ گزارش و کل suite را قطع می‌کند. موارد بعدی اجرا نمی‌شوند و PASS نیستند. runner کنسولی خط `[RUN]` برای integrationهای بعد از Core می‌نویسد. این per-case isolation با ادامهٔ suite، watchdog درون WPF، یا رفع کامل F-07 نیست. زمان‌های مجاز باید با سخت‌افزار واقعی تنظیم شوند.

### نمونهٔ اجرای Windows پس از build

از ریشهٔ checkout، پس از نصب Python و .NET 10 SDK:

```powershell
dotnet build OcsFFT_Solution/tests/OcsFFT.Core.Tests/OcsFFT.Core.Tests.csproj -c Release
python tools/run_core_suite_watchdog.py --startup-timeout 180 --case-timeout 120 -- dotnet OcsFFT_Solution/tests/OcsFFT.Core.Tests/bin/Release/net10.0/Enf.OcsFFT.Core.Tests.dll
dotnet run --project OcsFFT_Solution/tests/OcsFFT.App.Planar.Tests/OcsFFT.App.Planar.Tests.csproj -c Release
```

مسیر DLL و خروجی build را بر اساس build واقعی بررسی کنید؛ timeout طولانی/کوتاه را مطابق زمان آزمون مقصد تنظیم کنید. App planar با hidden window و دادهٔ مصنوعی است، نه bench و نه lifecycle کامل UI. در خطای build یا timeout نتیجه سبز تلقی نشود.

## تست‌های این محیط

- Core scratch روی Linux، SDK 3.1 و OpenSSL موقت با retarget و چند تغییر صرفاً در کپی harness: Oscilloscope `1262 passed / 0 failed / 240 core skipped`؛ بدون external. تست diagnostic جدید PASS است. full Core همان harness: `8185 passed / 2 failed / 0 skipped`؛ دو failure در تست‌های Automation/HTML report و Python notebook با فرض مسیر Windows در Linux. این اجرا build واقعی net10 یا WPF نیست.
- firmware host: `824/824` عادی و ASan/UBSan؛ FFTA parity `205/205` عادی و sanitizer و `208/208` CMSIS؛ port stub `412/412` عادی و sanitizer. MDMA fake HAL `79/79` عادی و sanitizer؛ compile profiler-disabled نیز PASS. این‌ها firmware board، زمان واقعی یا آزمون فیزیکی نیستند.
- چهار guard ساختاری ingress/measurement/persistence/rate با mutation controls و تست synthetic watchdog موفق؛ Roslyn parse فایل‌های تغییرکرده `syntax errors=0` و `git diff --check` موفق. parse جای compile/typecheck را نمی‌گیرد. تست WPF جدید نوشته شده ولی اینجا اجرا نشده است. CI و build واقعی Windows/net10، throughput، board و شبکه در این محیط اجرا نشده‌اند.

## مرحلهٔ بعد و موارد باز

firmware و برنامهٔ جدید را روی Windows و برد build/نصب کنید، نتیجهٔ full runner و App planar را با خروجی کامل، نسخه و commit ثبت کنید. در صورت تکرار stall، STOP ACK و کل PROFILE با siteهای جدید، زمان و وضعیت شبکه، تنظیمات ADC/کانال/trigger و workload را جمع‌آوری کنید؛ اجرای کنترل همسان بدون persistence و چند تکرار با persistence لازم است. فقدان یک row به معنای مشاهدهٔ صفر در همهٔ شرایط نیست. جداگانه counterهای NIC مناسب interface فعال و OS را ثبت کنید. فرضیه‌های TX pressure، skew cursor، stage/DMA و میزبان باید با آزمایش تفکیکی رد یا تأیید شوند؛ فعلاً ریشهٔ قطعی معلوم نیست. محدودیت persistence bounded، حصول اطمینان از انتقال lossless، و F-07 process isolation کامل باز هستند.

مسترپرامپت واحد برای دو ممیز مستقل: `docs/audit_prompts/SCOPE_MASTER_AUDIT_FA.md`. هر دو دقیقاً همان متن را دریافت کنند و کد محصول را تغییر ندهند؛ کار Claude برای معماری و توسعهٔ موتور مسیری جداگانه است.
