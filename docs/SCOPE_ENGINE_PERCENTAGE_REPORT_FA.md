# درصدهای قابل استخراج از Report3 و مرز واقعی محاسبه

مبنای فایل لاگ: `Report3.txt` در commit `49d50c7`؛ checkout در شروع این بررسی `dfb8009` است. در fetch شاخهٔ جاری، نسخهٔ جدیدتری از Report3 دیده نشد؛ بنابراین نتیجهٔ ۱۲۶۲/۰ که کاربر فرستاده را به‌عنوان نتیجهٔ آزمایش او ثبت می‌کنیم، نه مدرک اینکه این فایل به‌تازگی تغییر کرده یا build آن الزاماً برابر `dfb8009` است. این گزارش تغییری در `Report3.txt` نمی‌دهد.

## ۱. پاسخ مستقیم

**درصد واقعی قدیم/جدید/مشترک برای کل عملکرد اسیلوسکوپ: فعلاً قابل محاسبه نیست.** نقشهٔ قبلی ما کامل استخراج نشده بود؛ ارائه‌کردن آن به‌عنوان گراف جامع درست نیست. علاوه بر آن، برای یک درصد کلی باید واحد وزن‌دهی مشخص شود: درصد نمونه‌ها در یک stage، تعداد قابلیت‌ها، CPU، زمان، خطوط یا تعداد گره‌های گراف نتایج متفاوتی می‌دهند. یک نمونه هم می‌تواند پشت سر هم از firmware مشترک، ورودی جدید، پردازش مشترک و consumer دیگر عبور کند؛ بنابراین صرف دانستن گراف نیز به‌تنهایی توزیع اجرای واقعی سه بخش را تعیین نمی‌کند. آنچه در ادامه واقعاً از همین لاگ قابل محاسبه است، **سهم جدید در یک مرز مشخص ingress** است، نه درصد کل پروژه.

## ۲. یک درصد واقعی با مخرج مشخص: ورود transport به session جدید

در هفت جفت پیام STOP زیر هر run در نزدیک‌ترین census با `cfg=3ch` آمده است. `SamplesEmitted` در خط board finals شمار grid-sampleهای خروجی transport برای هر کانال است؛ `samples(all channels)` در خط Planar session، مجموع sample-countهای ثبت‌شدهٔ تمام planeهای session است. برای شرایط سه‌کانالهٔ این گزارش، شاخص شمارشی این مرز برابر است با:

`Planar accepted all-channel samples / (3 × transport emitted samples/channel) × 100`

| خطوط Report3: board / session | خروجی transport در هر کانال | پذیرش session برای همهٔ کانال‌ها | نسبت شمارش در این مرز |
|---|---:|---:|---:|
| 363 / 364 | 286,334,960 | 859,004,880 | 100% |
| 483 / 484 | 119,868,464 | 359,605,392 | 100% |
| 514 / 515 | 5,249,242 | 15,747,726 | 100% |
| 558 / 559 | 1,068,500 | 3,205,500 | 100% |
| 677 / 678 | 116,313,492 | 348,940,476 | 100% |
| 720 / 721 | 18,248,270 | 54,744,810 | 100% |
| 910 / 911 | 98,696,827 | 296,090,481 | 100% |
| **جمع هفت run** | **645,779,755** | **1,937,339,265** | **100%** |

این نتیجه یعنی در این گزارش و برای این مرز، مجموع حساب planar با سه‌برابر شمار transport برابر است. **این نسبت گواه مسیر تک‌تک نمونه‌ها، نبود duplication، سلامت فیزیکی acquisition، یا ۱۰۰٪ اجرای کل موتور جدید نیست.** نتیجه به درستی هم‌انتسابی پیام‌های STOP/session و سه‌کاناله‌بودن آن اجراها وابسته است. Runها طول و بار متفاوت دارند و جمع، weighted by samples است نه توزیع همهٔ کاربردهای پروژه.

پشتوانهٔ معنای شمارنده در کد فعلی: `OcsFFT_Solution/src/OcsFFT.Transport/EnfDevice.cs:4375–4459` شمار transport را با `count` جلو می‌برد؛ `OcsFFT_Solution/src/OcsFFT.Core/Acquisition/PlanarLiveSession.cs:322–373` پس از append موفق `SampleCount * ChannelCount` را به ingest اضافه می‌کند. چون SHA باینری گزارش مستقل تأیید نشده، انطباق کامل نسخهٔ source با باینری یک پیش‌فرض صریح است، نه نتیجهٔ خود لاگ.

برای محاسبهٔ بازتولیدپذیر، از ریشهٔ checkout، روی همین Report3 اجرا کنید:

```sh
python3 - <<'PY'
import re
lines = open('Report3.txt', encoding='utf-8').readlines()
total_emitted = total_ingested = 0
for i, line in enumerate(lines):
    if 'ENF board finals' not in line:
        continue
    m = re.search(r'(\d+) sample\(s\) emitted by transport', line)
    if not m:
        continue
    for j in range(i + 1, min(i + 4, len(lines))):
        n = re.search(r'Planar session retired: frames=\d+ samples\(all channels\)=(\d+)', lines[j])
        if n:
            emitted, ingested = int(m.group(1)), int(n.group(1))
            total_emitted += emitted
            total_ingested += ingested
            print(f'{i+1}/{j+1}: {ingested}/(3*{emitted}) = {100*ingested/(3*emitted):.6f}%')
            break
print('total:', total_ingested, '/', 3 * total_emitted,
      '=', 100 * total_ingested / (3 * total_emitted), '%')
PY
```

این استخراج فرض ۳ کانال و نزدیکی حداکثر سه خطی پیام‌ها را دارد، parser عمومی یا تأییدکنندهٔ هویت run نیست؛ برای log دیگر لازم است این پیش‌فرض‌ها ابتدا کنترل شوند.

## ۳. شواهد واقعی از مسیر قدیمی و مشترک، بدون تبدیل به درصد کل

- در هفت STOP پروفایل host مقدار `data_callback_n=0` است. در این مرزِ خاص، callback قدیمی `DataAvailable` در پروفایل ثبت نشده؛ این صفر به‌تنهایی اثبات عدم فعالیت هر قطعهٔ قدیمی در کل اسکوپ نیست. نام `device_stream_source_OnFrame` در همان profile را نباید معادل استفاده از کلاس تاریخی فرض کرد: کد فعلی `EnfDevice.cs:5005–5025` همین شمارندهٔ timing را در callbackهای planar نیز به‌کار می‌برد.
- censusها `legacy=0` و direct-skips رو به رشد نشان می‌دهند. `legacy` شمار ورود `ProcessAcquiredChunk`، و `directSkips` تصمیم per-source/tick است (`OscilloscopeWindow.xaml.cs:14722–14767,16683–16695,21940–21949`). این دو واحد یکسان ندارند؛ تقسیم آن‌ها «درصد نمونه‌های جدید» یا «سهم کل قدیم» نیست.
- در trigger پیشرفته `trgAdvanced=902` و `trgAdvancedPlanar=902` در snapshot خط ۸۸۹ دیده می‌شود. این‌ها شمارش lifetime و غیرا‌تمیک‌اند، و شمار planar قبل از پایان capture افزایش می‌یابد (`:8542,8999`). تساوی عددی، مدرک ۱۰۰٪ capture موفق یا ۱۰۰٪ کل trigger نیست.
- مسیر non-RAW از `PlanarSynchronizedReader` و `PlanarRollingProcessor` به `PublishProcessedAcquisition` می‌رسد (`OscilloscopeWindow.xaml.cs:14324–14438,14738–14755`). خود processor از `ScopeChannel` و `ScopeAcquisition.StreamPairs/StreamAverager/StreamEnvelope` استفاده می‌کند (`PlanarRollingProcessor.cs:87–111`). پس ورودی جدید و state/الگوریتم مشترک در یک زنجیره‌اند. در triggered نیز `IStreamTrigger` و مصرف پنجرهٔ اندازه‌گیری مشترک می‌توانند با reader جدید کنار هم باشند (`:8440–8564,8975–9034,9590–9606`).
- در مقابل، `ProcessAcquiredChunk` و `TriggeredAcquisition.CaptureMulti/CaptureMultiAdvanced` به‌عنوان شاخه‌های سازگاری در source باقی‌اند؛ صرف موجودبودنشان به معنی سهم غیرصفر در این run نیست. شاخهٔ fallback، refusal و consumer را باید با شرایط runtime تک‌تک سنجید.

نقشه و فهرست اولیهٔ نقاط کد: `docs/SCOPE_ENGINE_DATAFLOW_MAP_FA.md` و `docs/SCOPE_ENGINE_CANDIDATE_INVENTORY.csv`. این‌ها کامل یا دفتر پوشش line-by-line نیستند.

## ۴. loss و تست ارسالی، مستقل از درصد موتور

در run پایانی `sent=123823773`، شمار transport `98696827` و wire estimate `25126946` است؛ از نظر همین حساب، نسبت transport به sent حدود **79.71%** و نسبت برآورد unaccounted حدود **20.29%** است. این‌ها درصد موتور نیستند و برآورد wire هم محل یا علت فیزیکی loss را ثابت نمی‌کند. `qdrop=0` سلامت NIC/OS/network را ثابت نمی‌کند. run triggered دیگری افت firmware گزارش می‌کند و علت stall همچنان نامعلوم است. برای نتیجهٔ جامع هر کدام از این‌ها باید جداگانه و تحت تنظیمات کنترل‌شده بررسی شوند.

تست ارسالی **۱۲۶۲ passed و صفر failed** برای Oscilloscope شامل ۳۱ از ۲۷۱ Core است و ۲۴۰ Core و ۵ external skip شده‌اند. این عدد نه درصد migration و نه نتیجهٔ master suite است. این راند build ویندوز، WPF یا bench جدید اجرا نکرده است.

## ۵. چه داده‌ای برای سه درصد لازم است؟

ابتدا واحد توافق‌شده، مجموعهٔ قابلیت‌ها/منابع و وزن و تعریف سه دسته معلوم شود. سپس گراف وابستگی کامل و دسته‌بندی گره‌ها با محل دقیق استخراج شود؛ موارد ترکیبی و نامشخص حذف یا به دلخواه بین دو دسته پخش نشوند. برای درصد runtime باید در هر مرز انتخاب، شمارهای مستقل و هم‌واحد با run/generation و مبدأ مشخص، به‌همراه CPU/time در صورت نیاز، به‌شکل قابل‌اعتبارسنجی ثبت شوند. trace تحت ماتریس واقعی rolling/trigger/AUTO/segmented، RAW/non-RAW، انواع display، recorder، source و fault و سخت‌افزار جمع شود. جمع درصدها تنها برای واحدهای واقعاً mutually exclusive مجاز است؛ سناریوهای آزمایش‌نشده باید جداگانه unknown بمانند. تا انجام این مراحل عدد سه‌گانهٔ کل، حدس است.
