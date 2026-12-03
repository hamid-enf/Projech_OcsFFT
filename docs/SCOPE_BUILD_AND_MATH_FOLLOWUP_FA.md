# پیگیری خطای build و توسعهٔ مسیر نمایش/تشخیص

## خطای گزارش‌شدهٔ Windows

در `3f04793` امضای `TriggerLoop` به سه آرگومان تغییر کرد اما فراخوانی AUTO handoff دو آرگومان داشت و `CS7036` ایجاد می‌کرد. این فراخوانی اصلاح شد؛ collector مربوط به session planar بازاستفاده می‌شود، و برای worker غیرplanar collector مختص worker در پایان task یا خطای زمان‌بندی بسته می‌شود. guard ساختاری همهٔ فراخوانی‌های فعلی را از نظر تعداد آرگومان بررسی می‌کند و mutation آن آزمایش می‌شود، ولی **کامپایلر نیست**. بدلیل نبود SDK/WPF هدف در این محیط، این راند `dotnet build OcsFFT.sln -c Release` واقعی را اجرا نکرده و تأیید build باید در Windows انجام شود.

## Math و نمایش

- در مسیر نمایش مستقیم، وقتی کانال‌ها به bucket تقلیل یافته‌اند، برای Math یک builder جدا با سقف 65536 نقطه و بدون skew نمایشی ساخته می‌شود. اگر بتواند نمونه‌های پردازش‌شدهٔ هم‌زمان را به شکل point نگه دارد، ابتدا `MathEngine` روی آنها اعمال و سپس خروجی به حداکثر 2048 bucket کمینه/بیشینه تقلیل می‌شود. سیگنال‌های مقابل `CH1-CH2` در تست متراکم raw به `±200` می‌رسند؛ Sinc×4 نیز تست شده است.
- این راه‌حل **محدود** است: پنجره‌های بزرگ‌تر یا خروجی Sinc که از بودجهٔ point فراتر می‌رود می‌توانند همچنان unavailable باشند. محاسبهٔ سراسری sample-exact برای هر اندازه/حالت پیاده نشده است. Math روی خروجی per-channel `PeakDetect` یا `Envelope` هم عمداً رد می‌شود، چون min/max مستقل زمان یکسان را تضمین نمی‌کنند. اختلاف timestamp یا تعداد pointها نیز رد می‌شود. ناحیهٔ bucket با خروجی غیرمتناهی gap می‌ماند.
- برای `Envelope` تا سقف 32768 نمونهٔ خام در پنجره، شاخهٔ میان‌بر extrema خام برداشته شد و پردازش واقعی bounded اجرا می‌شود؛ نتیجه تحت همان قرارداد warmup/retention موجود است، نه proof همهٔ stateهای پیش از پنجره.
- برای پنجرهٔ بزرگ‌تر، `ProcessedPyramid` هنوز می‌تواند از extrema/mean خام استفاده کند؛ پردازش دقیق stateful برای این fallback پیاده نشده است. علاوه بر warning log و route counter، هنگام نمایش آن در `ConfigHint` هشدار `Approximate display ...` و درخواست zoom نمایش داده می‌شود. این اطلاع‌رسانی جای اصلاح عددی نیست و fallback هم نمونه‌دقیق نیست.
- برای Math حالت Sinc نرخ evaluator متناسب با فاکتور بازنمونه‌سازی است. قطعه‌بندی gap در کانال‌های مختلف می‌تواند آرایه‌های هم‌طول اما با timestamp متفاوت تولید کند؛ اکنون بررسی timestamps مانع جفت‌کردن اشتباه می‌شود.

## trace و آزمون

`SegmentConfig`, `SegmentCaptured`, `SegmentOutcome` و `AutoSweepPath` اضافه شده‌اند؛ schema در `SCOPE_DATA_TRACE_FA.md` است. AUTO قدیمی هنوز counterهای lifetime خود را دارد؛ برای اجتناب از فایل‌نویسی در UI به ازای هر sweep، collector جدا در UI ساخته نمی‌شود. ring محدود و قابل اتلاف است؛ پوشش تمام مسیرهای برنامه، پنجره‌ها، firmware و همهٔ خطاها هنوز اثبات نشده است.

آزمون Core scratch روی Linux/.NET Core 3.1 با کپی پروژه و تغییرات سازگاری موقت (حذف `HostIdentity`، cast تست Sequencer، define مربوط به net10) در بخش Oscilloscope: trace روشن `1282/0/240`، خاموش `1281/0/240` (موفق/شکست/ردشده). full Core scratch با trace خاموش `8204/2/0` شد؛ دو شکست Automation/HTML report و Automation/Python notebook همان تست‌های فرض مسیر Windows در Linux هستند. این جای build رسمی net10 یا اجرای App نیست. شش guard ساختاری و parse نحوی App گذشت؛ parse معنایی WPF نیست. تست Windows و برد باید جداگانه گزارش شود. نتیجهٔ برد و نرخ‌ها از این آزمایش‌ها قابل استنباط نیست.

## دستور تست Windows

پس از دریافت commit این راند، در PowerShell و از پوشهٔ `OcsFFT_Solution`:

```powershell
git log -1 --oneline
dotnet build OcsFFT.sln -c Release
$env:OCSFFT_SCOPE_TRACE = '1'
& '.\src\OcsFFT.App\bin\Release\net10.0-windows\Enf.OcsFFT.App.exe'
```

ابتدا خطای build جدید را کامل بفرستید. در اجرای بعد، بعد از توقف عادی، فایل لاگ کامل را همراه mode، نرخ، decim، sinc، فرمول Math و زمان تقریبی هر تغییر ارسال کنید. برای دیدن trace هنگام AUTO/segmented و route نمایش به `SCOPE_DATA_TRACE_FA.md` مراجعه شود؛ برای مقایسهٔ فشار trace، اجرای همسان بدون متغیر هم لازم است (`Remove-Item Env:OCSFFT_SCOPE_TRACE`).
