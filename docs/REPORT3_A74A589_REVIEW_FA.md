# بررسی لاگ و گزارش ممیز Report3 — a74a589

## هویت ورودی و اعتبار آزمون

این سند مربوط به `Report3.txt` در `a74a589`، شامل ۱۲۰۵ خط و SHA-256 `516e28ea76d1b866338cf50506a352742a33a99202c296283abb4e9a5c3cad7f` است. خطوط ۱–۶۵۳ لاگ اجرا، و خطوط ۶۶۲–۱۲۰۵ گزارش و پیشنهادهای ممیز است. با فایل هم‌نام گزارش ممیز قبلی یا لاگ قدیمی یکسان نیست. این ممیزی در متن خودش مقدماتی است. دو گزارش دیگر هنوز ارائه نشده‌اند و نتیجه‌ای برای آنها جعل نشده است.

کاربر نتیجهٔ واقعی Windows را ارائه کرده است: Oscilloscope، `1281 passed / 0 failed`، ۳۱ مورد از ۲۷۱ مورد Core اجرا و ۲۴۰ مورد Core و ۵ external رد شده‌اند. این نتیجه خبر خوبی برای همان بخش است، نه موفقیت مستند کل suite یا سلامت برد. log گزارش build tag `R282.682` دارد؛ بدون hash باینری، انطباق دقیق فایل exe با commit را نمی‌توان از tag تنها اثبات کرد. این گزارش در هر چهار run `trace_id=off` دارد و شامل trace افزوده‌شده با `OCSFFT_SCOPE_TRACE=1` نیست.

## تفکیک درست چهار run

| ردیف و خط | mode و نرخ | فریم planar | DSEQ gap | برآورد unaccounted / محور هر کانال | GapLedger / کانال |
|---|---|---:|---:|---:|---:|
| ۲۰، ۶۴–۶۵ | rolling، ۱ MS/s | 31,573 | 0 | 0 | 0 |
| ۶۸، ۴۹۰–۴۹۱ | rolling، ۳ MS/s، ۱۰۰µs | 1,227,575 | 38,438 | 9,430,016 | 9,430,016 |
| ۴۹۴، ۶۰۱–۶۰۲ | triggered، ۳ MS/s | 273,239 | 2,576 | 631,303 | 631,303 |
| ۶۰۶، ۶۴۷–۶۴۸ | rolling، ۳ MS/s، ۵۰۰µs | 72,574 | 2,443 | 599,289 | 599,289 |

**اصلاح ضروری گزارش ممیز:** ردیف‌های Rolling ۳ MS/s و Triggered و اعداد `9,430,016` و `631,303` در متن ممیز جابه‌جا نام‌گذاری شده‌اند. به‌ویژه خط ۵۹۹ (273,468 datagram) متعلق به Triggered است، نه Rolling. برآوردهای wire و GapLedger از همان پرش‌های شاخص مشتق‌اند و دو شاهد مستقل برای منشأ فیزیکی نیستند. qdrop/rxerr صفر فقط دربارهٔ اجزای ثبت‌شدهٔ host است، نه NIC، مسیر شبکه یا ADC. produced=sent در counters برد نیز تحویل همهٔ نمونه‌ها را ثابت نمی‌کند. لاگ و startup queue را بدون دلیل معادل UDP replay از cache تلقی نکنید.

## ارزیابی یافته‌ها

1. **وابستگی Replay به RAW observer درست بود.** در کد مبنا، `requestReplay` برای RAW فقط با وجود `_rawAdcHandlerSnapshot` فعال می‌شد، در حالی که session planar پیش از START رویداد جداگانهٔ `PlanarDataAvailable` را subscribe می‌کند. اینکه این خط‌مشی علت همهٔ gapهای واقعی باشد ثابت نشده است: بازپخش cache محدود است، ممکن است داده پیش از cache از دست رفته باشد، cache منقضی شود یا ظرفیت انتقال کافی نباشد.
2. **Re-arm:** خطوط ۵۷۹–۵۸۰ متعلق به Triggered هستند: ۳۲ بازهٔ recovery و ۵٬۴۹۸٬۸۹۶ موقعیت grid شامل hole؛ حداقل ۶۱٬۸۰۴٬۱۲۸ نمونه به trigger AC feed شده و ۲٬۰۵۹٬۹۲۸ تصمیم از `Feed >= 0` شمارش شده‌اند. Stop شمارش «تا آن لحظه» است؛ نمونه‌های fed تقسیم بر ۳M حدود ۲۰٫۶ ثانیهٔ *محور نمونه* است، نه الزاماً wall-clock یا تعداد نمونهٔ ADC ازدست‌رفته. تصمیم‌های detector را بدون قرارداد خانوادهٔ trigger و تضمین یکتایی رخداد، تعداد قطعی رخدادهای فیزیکی مستقل فرض نکنید. حذف dead-time یا حفظ همهٔ رخدادها در این راند انجام نشده است.
3. **FastMetrics:** `DiscontinuousWindow` برای پنجرهٔ ناپیوسته رفتار درست و محافظه‌کارانه است؛ صفرگذاری یا میان‌یابی انجام نشده. در گزارش تغییر اندازه‌گیری‌های CH3 دیده می‌شود، اما بدون waveform مرجع نمی‌توان خطای اندازه‌گیری یا تغییر واقعی سیگنال را تعیین کرد.
4. **M6:** ساختار pyramid و پیوستگی acquisition جدا هستند. این راند کنار `M6` عبارت `pyramid integrity only` و وضعیت `observed-gaps` یا `unverified-no-known-gaps` اضافه می‌کند؛ دومی هم اثبات سلامت انتهابه‌انتها نیست.
5. **ProcessedPyramid:** هشدار تقریبی‌بودن همچنان درست و لازم است. جایگزین sample-exact برای پنجره‌های بزرگ، ممیزی همهٔ مصرف‌کنندگان و آزمایش مرز همهٔ حالت‌ها هنوز انجام نشده‌اند.
6. **درصد معماری:** ممیز اعداد 69.6/12.7/17.7 درصد و 8474/1545/2158 LOC را فقط برای مجموعه‌ای از ماژول‌های منتخب مطرح کرده و UI، chart و transport را خارج کرده است. بدون فهرست کامل فایل‌ها، طبقه‌بندی متدها، تعریف دقیق شمارش و اسکریپت شمارش، این اعداد را مستقلاً بازتولید یا به سهم کل معماری/runtime تعمیم نمی‌دهیم. شاخص مجزای ۱۸ anchor در `SCOPE_DATA_ENGINE_ARCHITECTURE_PERCENT_FA.md` نیز شاخص محدود خودش است، نه سهم کل.
7. **Gigascale و حذف موتور قدیمی:** پیشنهاد معماری است، نه عملکرد پیاده‌شده. حفظ مسیرهای موجود و GapLedger ضروری است. ظرفیت ring یا خروجی simulator اثبات توان ۱ GS/s، FPGA یا ثبت بدون افت نیست.

## اصلاح Replay این راند

`UdpReplayPolicy` برای هر START معرفی شده: `Auto`، `Disabled`، `BestEffort`، `Required`. پیش‌فرض `Auto` برای RAW با subscriber planar از firmware درخواست replay می‌کند، مستقل از آرشیو اختیاری؛ RAW archive همچنان replay را اجباری می‌کند و `Disabled` در حضور آن رد می‌شود. اجرای `Required` روی firmware ناسازگار قبل از START رد می‌شود. Auto/BestEffort فقط پس از پاسخ صریح `BAD_CMD` یا `UNSUPPORTED` بدون replay ادامه می‌دهند؛ timeout، ACK خراب و سایر خطاها را موفقیت فرض نمی‌کنند. مذاکره قبل از START و پیش از آزادسازی prefix آن انجام می‌شود؛ تعمیر با worker و صف محدود قبلی است، نه انتظار برای serial در UDP receive. شکست همچنان suffix را estimated کرده، gap را حفظ و خطا اعلام می‌کند؛ هیچ نمونهٔ مصنوعی تزریق نمی‌شود.

Scope گزینهٔ `OCSFFT_SCOPE_UDP_REPLAY` را هنگام START می‌خواند: خالی/`auto`، `off`، `best-effort`، `required`. مقدار نامعتبر صریحاً رد می‌شود. این تغییر **رفتار عملی برد را تغییر می‌دهد**: firmware سازگار در حالت replay علاوه بر cache حدود ۵٫۷۸ MiB، سیاست freeze/early-end برای جلوگیری از lap بافر ADC دارد و سربار حافظه/CPU/شبکه و فشار فرمان serial واقعی ممکن است شدید شود؛ بازیابی با این مسیر در بار پیوسته اثبات نشده است. `off` تنها برای مقایسهٔ کنترل‌شده، و نه برای پوشاندن loss است. در صورت archive، `off` عمداً رد می‌شود.

ابتدای run، policy و نتیجهٔ setup لاگ می‌شود. STOP تعداد درخواست‌ها، holeهای پرشده و failures را همراه DSEQ و unaccounted گزارش می‌کند. در شکست replay پیام هشدار STOP و حکم INCOMPLETE برای deep record planar صادر می‌شود، حتی اگر اولین packet مفقود بوده و GapLedger نتوانسته بازهٔ گم‌شده را تعیین کند. این حکم در App هنوز روی Windows اجرا نشده است. `holesFilled` نام دقیق‌تری از retransmissions است: original دیررس و کپی replay روی سیم قابل تفکیک قطعی نیستند. trace اختیاری `DeviceReplay` و `DeviceReplayQueue` و `DeviceReplayGateBusy` نیز به گزارش دوره‌ای اضافه شده‌اند؛ نمونه‌بردار منتظر قفل نمی‌ماند و snapshot غیراتمی است.

## شواهد نرم‌افزاری این راند

کپی scratch پروژه در Linux با SDK 3.1 و سازگاری موقت (حذف `HostIdentity`، cast تست Sequencer، حذف فایل‌های واقعی serial/port enumeration و جایگزینی stub) فقط برای رگرسیون استفاده شد؛ این نه .NET 10 رسمی است، نه COM/UDP واقعی یا board. تست بخش Oscilloscope همراه external fake-board در trace خاموش `1535 passed / 0 failed / 240 skipped` و روشن `1538 / 0 / 240` بود. تست fake دو کانالهٔ واقعی Store را برای بستهٔ مفقودِ موجود در cache و cache-expired، prefix قبل از ACK، EOS terminal، unsupported، Required و Disabled تمرین می‌کند؛ replay fake به معنی اثبات firmware واقعی نیست. `firmware/enf/tests/run.sh` در host: مجموعهٔ اصلی `827/827`، FFTA `205/205` و CMSIS `208/208`، port stub `412/412`؛ هیچ‌کدام اجرای برد نیستند. شش guard ساختاری و parse نحوی App موفق شدند؛ اینها جای build WPF یا اجرای رگرسیون جدید verdict در App را نمی‌گیرند.

## گام آزمایش و موارد باز

1. روی Windows build Release را از commit جدید انجام دهید، و نسخهٔ firmware، build/commit، تعداد کانال، نرخ، نرخ لینک فیزیکی و تنظیمات را ثبت کنید. ابتدا یک run کوتاه همسان با `$env:OCSFFT_SCOPE_UDP_REPLAY='off'` و سپس `auto` بگیرید؛ بدون RAW archive برای این مقایسه. هر دو را کنترل‌شده stop کنید. برای trace، پیش از اجرای exe `$env:OCSFFT_SCOPE_TRACE='1'` بگذارید و فایل کامل لاگ را بفرستید.
2. `ENF UDP replay setup`, `UDP replay ... requests/holesFilled/failures`, `UDP run ingress`, `ENF board finals`, `Planar session retired`, `DeviceReplay`، `event_overwritten/contended` و firmware STOP/profile را با هم مقایسه کنید. `unsupported` به معنی عدم بازیابی است. استمرار نرخ، freeze احتمالی و افزایش delay نیز باید دیده شوند. `holesFilled` اثبات retransmit واقعی نیست.
3. تست کنترل‌شدهٔ حذف یک دایگرام در مسیر UDP با firmware واقعی و حالت cache-expired، START/STOP/SID واقعی، بار sustained و latency هنوز انجام نشده است. نتیجهٔ fake را به آزمایش برد تبدیل نکنید.
4. شمارش دقیق suppression و جدا کردن trigger از UI، full exact processed display، inventory تمام consumerها و صحت سهم معماری کل، و پوشش کامل logger باز هستند. منتظر دو گزارش بعدی می‌مانیم و آنها را با شناسهٔ commit و شواهد خودشان تطبیق می‌دهیم.
