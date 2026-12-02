# پیگیری گزارش ۹۰۲ خطی Report3 — trigger و زمان مرده

**اصلاح build:** کاربر در build ویندوزی commit `9ca5415` خطای CS0122 گزارش کرد: App به `PlanarStoreSnapshot.Generation` داخلی دسترسی داشت. تست‌های Core و guard ساختاری راند قبل این خطای بین‌اسمبلی را نگرفتند. اکنون App خود snapshot عمومی را به‌عنوان token هویت store و generation به Core می‌دهد؛ test جداگانهٔ API بین‌اسمبلی افزوده شده است. build کامل Windows/WPF این اصلاح هنوز باید توسط کاربر یا CI اجرا شود.

این تحلیل بر محتوای `Report3.txt` در commit `df690b4` است. کاربر Windows Core self-test را ۸۸۳۲ قبول و صفر خطا گزارش کرده است؛ self-test اثبات رفتار WPF یا برد نیست.

## مشاهده و علت محتمل

شش اجرای triggered، generationهای ۲ تا ۷، با ۳ کانال، 3 MS/s، RAW/LEGACY و پنجرهٔ ۳۰۰ نمونه ثبت شده‌اند. در هر شش run یک capture نخست و سپس خطای `Planar trigger scan fell behind retained data` دیده می‌شود. در generation ۳ خطای بعدی cursor=2721 و first=65536 و published=1109089 است؛ ۶۲٬۸۱۵ نمونه/ch از بازهٔ موردنظر scanner دیگر در حافظه نبوده است. برای همان run firmware `produced=sent=1120037`, `dropped=0` و UDP `qdrop=0`, wire gap صفر گزارش می‌کند. این نشان‌دهندهٔ عقب‌ماندن consumer از **حافظهٔ میزبان** است، نه مدرک از دست رفتن آن نمونه‌ها در firmware یا شبکه.

کد پس از هر capture حدود ۴۰ ms مکث می‌کند، اما جست‌وجوی بعدی از cursor قدیمی آغاز می‌شد. در 3 MS/s، فقط طی ۴۰ ms حدود ۱۲۰٬۰۰۰ نمونه/ch تولید می‌شود و نگهداشت ۱٬۰۴۸٬۵۷۶ نمونه حدود ۰٫۳۵ ثانیه است. همراه با پنجرهٔ کوچک و تعداد کم نمونه‌های پیش‌رفته در هر capture، این با شکل تکرارشوندهٔ گزارش سازگار است. timestamp لاگ diagnostics به‌تنهایی اثبات دقیق مدت هر قسمت نیست.

## اصلاح و مصالحهٔ مهم

برای مسیر **advanced planar، continuous، پس از capture موفق** و بدون conditioning از نوع AC، re-arm بعد از مکث به انتهای منتشرشدهٔ store می‌رود؛ بازهٔ بین cursor و tail عمداً برای trigger بررسی نمی‌شود. تعداد موقعیت‌های grid در intervalهای کامل‌شده به‌صورت حداقل تعداد نمونه‌های بررسی‌نشده در هشدار قابل مشاهدهٔ UI و لاگ گزارش می‌شود. **این شمارنده تعداد نمونه‌های از دست‌رفته در acquisition یا تعداد رخدادهای ازدست‌رفته نیست.** زمان post-trigger، توقف در میانهٔ interval و سایر بازه‌ها ممکن است در آن نباشند؛ پس مقدار، کل زمان مرده را اثبات نمی‌کند. رخدادهای trigger ممکن است در این دوره‌ها از دست بروند. این تغییر trigger پیوستهٔ بدون dead time نیست و برای کاربردی که ثبت تک‌تک رخدادها را می‌خواهد کافی نیست.

re-arm روی gap ثبت‌شده، eviction بازهٔ نخوانده، عدم تطابق cursor/epoch/clock، source ناسالم، یا reset/generation نامعتبر، به‌جای پاک‌کردن مشکل صریحاً رد می‌شود. وضعیت stateful comparator مجدداً ساخته می‌شود؛ prehistory بعدی از ابتدای اسکن جدید تشکیل می‌شود. در AC کانال trigger یا data زوج، یا trigger edge با AC coupling، این میان‌بُر استفاده نمی‌شود: حالت فیلتر نمی‌تواند با حذف نمونه‌ها پیوستگی فیزیکی خود را حفظ کند. آن مسیر همچنان از scan قبلی و خطای صریح overrun استفاده می‌کند و در نرخ بالا ممکن است دوباره متوقف شود. مسیر edge سریع، single و segmented به این میان‌بُر وصل نشده‌اند. بررسی‌ها و به‌روزرسانی چند cursor اتمیک با writer/reset یا مصرف‌کنندهٔ جانشین نیستند و مستلزم مالکیت انحصاری موجود در مسیر هستند؛ اثبات همهٔ raceهای WPF در این محیط ممکن نیست.

## آزمون

Core در محیط سازگاری Linux/.NET Core 3.1: Planar **۵۳۰/۰** و Bridge **۴۷/۰**. تست قطعی ۱۲ بار capture با پنجرهٔ ۳۰۰ و سپس تولید شبیه‌سازی‌شدهٔ ۱۲۰٬۰۰۰ نمونه در ۳ کانال را بررسی می‌کند؛ این تست paced واقعی یا benchmark هم‌زمان نیست. حساب dead time، capture بعدی، رد gap، cursor ناهماهنگ، eviction و reset با هم‌پوشانی اندیس نیز تست شده‌اند. تست ساختاری سیم‌کشی UI و mutation پاس شده، ولی اجرای WPF، raceهای lifecycle و برد در این محیط تست نشده‌اند؛ Windows build و تست واقعی لازم است.

## مواردی که این patch حل نمی‌کند

- run rolling اول: firmware `produced=sent=278815506`, dropped صفر؛ UDP `qdrop=0` اما ۸۹٬۵۳۷ dseq gap و ۲۲٬۶۳۳٬۲۳۵ نمونه/ch unaccounted و همان مقدار store missing. علت و محل فیزیکی loss معلوم نیست.
- persistence در چند ثانیه تا `total 12294` channel-window drop شده؛ راه‌حل performance در این patch نیست.
- آخرین rolling run مقدار ۵۰ dseq gap و ۱۲٬۶۳۹ نمونه/ch missing دارد؛ صفر بودن `qdrop` تضمین سالم بودن کل مسیر نیست.
- در این گزارش خط `ProcessedWindowTooLarge` نیست، ولی صرف نبود آن یا Core self-test ثابت نمی‌کند هر دو HighRes/Average با تنظیمات گزارش قبلی در UI عملاً امتحان و با مرجع مقایسه شده‌اند.
- چهار Power lab هنوز live-first نشده‌اند؛ ۵٪ از کل مهاجرت بدون مخرج و معیار قابل اثبات نیست.

## تکرار روی Windows و برد

commit دقیق این اصلاح را بسازید و Core و App planar self-test را اجرا کنید. ابتدا همان ۳ کانال، 3 MS/s، 8-bit، RAW/LEGACY، پنجرهٔ ۳۰۰ نمونه، continuous triggered و trigger/channel با DC coupling را حداقل ۳۰ ثانیه اجرا کنید؛ سپس Single و AC و نرخ پایین را جداگانه بیازمایید. هشدار dead time باید قابل مشاهده و شمارنده افزایشی باشد؛ captureها، توقف، logs کامل `Trigger startup`, `Planar advanced trigger diag`, `Planar trigger re-arm dead time`, gap و firmware/UDP finals را بفرستید. یک آزمایش ورود gap/overflow جداگانه باید rejection را تأیید کند. تا وقتی تست واقعی موفق نشده، رفع کامل توقف یا پاسخ lossless ادعا نمی‌شود.
