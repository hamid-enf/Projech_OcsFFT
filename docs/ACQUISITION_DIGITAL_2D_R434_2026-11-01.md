# R282.434 — پیگیری Scope، دیجیتال، اندازه‌گیری و 2D

## مرز و شواهد

این مجموعه گزارش‌های سه ZIP را دوباره با کد جاری تطبیق می‌دهد، نه با شماره‌خط‌های قدیمی. [`REPORTS_REVIEW_2026-11-01.md`](REPORTS_REVIEW_2026-11-01.md) نقشهٔ کامل یافته‌هاست؛ موارد قبلاً اصلاح‌شده دوباره باگ تازه شمرده نمی‌شوند. SPI پرسرعت واگذار شده و توسعهٔ 3D و رباتیک متوقف است. SciChart حذف یا جایگزین نشده؛ کیفیت و پیوستگی داده مقدم بر کاهش تأخیر نمایش است. برد LA فعلی فقط Port H متصل دارد؛ Port D و خطوط بی‌اتصال خاموش، پشتیبانی نرم‌افزاری ۱۶ خط محفوظ.

نتایج زیر ورودی مصنوعی و اجرا در Linux با Core بهینه‌شده‌اند؛ هیچ‌کدام build یا اجرای Windows، XAML/WPF واقعی، داده یا زمان‌بندی برد، firmware flash، کالیبراسیون، انطباق استاندارد یا benchmark صنعتی نیست. بازخورد قبلی کاربر دربارهٔ کارکرد XFER ارزشمند است، ولی جزئیات تنظیم، zero-loss و flash را ثابت نمی‌کند.

## اصلاحات و کنترل‌ها

1. **TRG-1/2 و ownership:** `IPairedStreamTrigger` دادهٔ کانال انتخابی را پیش از نمونهٔ کلاک هم‌فاز feed می‌کند؛ کانال متفاوت و فعال، نرخ و شمار هم‌تراز لازم‌اند و chunk یا post-window کوتاه با خطا رد می‌شود، نه با کپی کلاک. در بازبینی، دو post-window هم‌اندازه اما هر دو کوتاه پیش از اصلاح **27/1** نتیجه می‌دادند؛ اکنون رد می‌شوند و لغوِ پنجرهٔ ناقص Triggered اعلام نمی‌شود. threshold داده از frontend همان کانال برمی‌گردد. overload قدیمی single-input حفظ شده و sentinel داخلی آرایه‌ای معتبر دارد. Core **29/0**؛ setup/hold واقعی داخل runner فیلترشدهٔ Power **155/0** با **189 case skipped**. متد segmented واقعی با اطراف ساختگی **13/0** و worker/tail واقعی با dispatcher و دستگاه ساختگی **8/0**. در rearm از setup/hold به edge، feed قبلی دوباره مصرف نمی‌شود. generation از stop، hint و tail قدیمی محافظت می‌کند. متد واقعی ساخت history با frontend/display ساختگی و Core واقعی **4/0** است.
2. **تنظیم زندهٔ تریگر:** خطای قابل‌بازتولید «مقدار نامعتبر با وجود پیام حفظ آخرین تنظیم، بخشی از fieldها را عوض می‌کرد» **3/5→9/0** شد. candidate پیش از انتشار validate می‌شود؛ انتشار و ساخت detector هر capture با یک gate کوتاه انجام می‌شوند و انتظار داده زیر lock نیست. segmented برای کل collector کانال، خانواده و feed خودش را ثابت نگه می‌دارد و تغییر UI را برای run بعدی نام می‌برد. تست هم‌زمان مصنوعی ۲۰۰۰ انتشار و خوانندهٔ تحت lock، و جهش‌های برنامه‌ریزی‌شده **8/8**؛ جهش tail **4/4**. این scheduling اثبات تمام interleavingها یا WPF واقعی نیست.
3. **REC-1:** در little-endian، کپی دسته‌ای از `double[]` به بلوک 64 KiB با bit pattern اصلی است؛ fallback رفتار پیشین big-endian را نگه می‌دارد. ترتیب `FlushBlock`، FNV و checkpoint تغییر نکرده است. oracle مستقل **18/0** شامل ۳۲٬۷۹۳ الگوی seeded، شش chunk، NaN payload، signed zero، gap ledger و interrupted checkpoint؛ دو جهش offset/hash گرفته شدند. سرعت عملی، big-endian، خرابی برق و حافظه/دیسک واقعی تأیید نشده‌اند؛ write-behind و backpressure پیشنهاد جداگانه‌اند.
4. **SL-25:** همسانی دو نقطه روی plateau دیگر به‌تنهایی بازگشت یک cycle نیست؛ continuation، excursion، بازهٔ period معتبر و budget محدود لازم‌اند. مربع و phase/duty، جدول بزرگ، عدم شواهد و `DacClock` مصنوعی **24/0**؛ دو جهش هدفمند گرفته شدند. این تشخیص محافظه‌کار می‌تواند cut معتبر را رد کند و نرخ/pin برد را ثابت نمی‌کند.
5. **دیکودرها:** بردارهای Modbus RTU، LIN و 1-Wire با corruption، seam، بازهم‌ترازی پس از reset و ثبت پنجرهٔ presence ناقص **19/0**؛ mutation 1-Wire post-gap گرفته شد. مرز bit از span حدسی ساخته نشده و بعد از gap تا reset مشاهده‌شده byte alignment نامعلوم است. `RomCrc8` helper است؛ خود decoder ادعای اعتبار CRC ROM ندارد. سازگاری کامل استاندارد، capture فیزیکی، دیگر decoderها و firmware offload هنوز بازند.
6. **Measurement:** `Vpp` دیگر با `0*NaN` آلوده نمی‌شود و واحد slew منفی بر قدر مطلق انتخاب می‌شود و علامت محفوظ می‌ماند؛ متدهای واقعی در host ساختگی **6/0**. هیستوگرام حالت پالس برای sine متراکم قبلاً حالت کاذب و overshoot مصنوعی می‌ساخت؛ پس از dwell محافظه‌کار، fixtures سینوس/مثلث و پالس نویزی **8/0** و mutation گرفته شد. پهنای ۸٪ و نسبت ۵۵٪ heuristic هستند، نه الزام IEEE یا تضمین برای undersampling، duty خیلی باریک یا نویز دلخواه. histogram correction، jitter، calibration، alias و بقیهٔ MMها بازند.
7. **FFT/STFT:** در مقایسهٔ مستقل با NumPy: **72 پیکربندی، 1472 frame و 80320 cell** با چهار window، سه N، سه hop و remove-DC؛ بیشینهٔ خطای FFT برابر `1.42e-13`، dB برابر `1.11e-11` و phase دوری `9.1e-13 rad` بود. batch و stream برای chunkهای آزموده bit-identical بودند؛ چهار frame دارای NaN به‌صورت hole ثبت شدند. نزدیک حذف دقیق DC، phase/log نامعین است و فقط کران دامنه بررسی شد. آزمایش gap/overflow و سیگنال برد نیست. شکست تاریخی Windows `5055/1` در round-trip دقیق STFT JSON هنوز باز است؛ diagnostics با مقدار G17، bits و نوع node اضافه شده ولی هیچ tolerance یا علت اثبات‌نشده‌ای تحمیل نشده.
8. **2D موازی MSO:** preview دیجیتال از نمونه‌های نمای aligned فعلی و فقط laneهای مجاز ساخته می‌شود؛ ۲ تا ۸۱۹۲ نمونه و شاخص‌های اصلی `(start+i)/fs` بدون برش پنهان؛ multi-burst رد می‌شود. محتوا ممکن است ZOH-aligned باشد، raw ADC/LA، timing یا continuity تأییدشده نیست. مستقل از SciChart و بدون acquisition، measurement، decoder یا auto-refresh. pure **640/0**، fake-WPF **1113/0**، wiring **3/3**، جهش دیجیتال **5/5** و type-check metadata WPF؛ gesture، رنگ و رندر واقعی هنوز Windows می‌خواهند.

چهار پروژهٔ غیر-WPF با Roslyn و refs ‏net472 کامپایل شدند. افزون بر آن `tools/AppSyntheticCompileProbe`، **118 فایل C# محصول**، **53 partial مصنوعی XAML** و **1499 نام** را با metadata ثالث type-check کرد؛ جهش نام ناموجود با CS0103 رد شد. همهٔ پروژه‌های WPF در یک assembly مصنوعی و `InitializeComponent` جعلی هستند؛ namespace/name-scope، XAML واقعی، linker چندپروژه‌ای، WPF و اصالت refs ثابت نشده‌اند.

Scope producer و hub واقعی با کنترل‌ها/منابع ساختگی **63/0**؛ `run_scope_linux.py` آن را بازسازی می‌کند. Linux filtered: Scope روی Core v6 برابر **686/3** با 174 skipped؛ FFT و LA روی Core v5 به‌ترتیب **767/3** با 177 skipped و **584/2** با 184 skipped؛ هر هشت failure به نبود `System.Web.Extensions` مربوط بود. اینها master pass نیستند؛ در Platform، runner مربوط به SCPI TCP متوقف شد و نتیجهٔ نهایی ندارد، دو process یتیم متوقف شدند. نتایج snapshot کامل `.433` (**535/535**) به تغییرات `.434` تعمیم داده نمی‌شوند.

### بازاجرای ترتیبی فعلی

روی checkout پس از اصلاح BOM و pinهای تاریخی، Core تازه و **۳۵ مرحلهٔ هدفمند** پیاپی با خروج صفر اجرا شدند؛ `final-probes-b/*.log` و `run-targeted-final-b.sh` در scratch نتیجهٔ هر مرحله را دارند. از جمله trigger **29/0 + 155/0 (189 skipped) + 13/0 + 8/0 + 4/0 + 9/0**، جهش options **8/8** و tail **4/4**، recorder **18/0**، loop **24/0**، digital **19/0 + 20/0**، measurement **8/0 + 6/0**، جهش متقاطع **9/9**، FFT/STFT مستقل **72**، producer **63/0**، native **640/0 + 1113/0 + 558/558 guards** و START مصنوعی **43/0**. تست هم‌زمان همان اجرا **۱۲٬۶۸۲ خواندن و صفر snapshot مخلوط** داشت؛ این عدد فقط نتیجهٔ همان زمان‌بندی است. metadata WPF و App synthetic PASS؛ wiring، policy و pins نیز گذشتند. این battery هدفمند جای suite کامل static یا Windows/برد نیست.

اجرای static میانی `434a` پیش از پوشش دو پنجرهٔ هم‌زمان کوتاه عمداً متوقف شد و نتیجهٔ جامع ندارد. تنظیم `PYTHONPATH` برای NumPy در آن اجرا جا افتاد و mirrorهای وابسته import نشدند؛ عنوان کارت جاری هم با حفظ تاریخچه رفع شد. اجرای میانی `434b` بلافاصله به‌دلیل افتادن BOM دو فایل پس از ویرایش متوقف و BOM بدون تغییر محتوا بازگردانده شد. هیچ‌یک نتیجهٔ جامع `.434` نیست؛ preflightهای BOM، تاریخچه و pinها پس از اصلاح جداگانه گذشتند.

### snapshot نهایی static

کپی ایزولهٔ `final-snapshot-434c` شامل **۲۵۱۳ مسیر** tracked/untracked بدون خروجی‌های ignored بود؛ manifest شامل مسیر، kind، mode و SHA-256 محتوا، پیش/پس از کپی و پس از suite یکسان ماند: `1bfbc7f00b0178333575f35db44df8f8a244623fa031672f109fee1a76451442`. کل `tools/static_checks.py` با NumPy و threadهای محدود، **535/535 و exit 0**؛ SHA-256 لاگ `9ab5870c876bc7a3ed5e170c6ff0383e79b2fcfbd6d1605ba8768133e47d060c`. battery هدفمند ۳۵ مرحله‌ای روی checkout پیش از snapshot، با همین سورس به‌جز بازگردانی صرف BOM دو فایل، خروج صفر داشت. پس از suite فقط اسناد ثبت نتیجه تغییر کردند؛ این نتیجه Windows، WPF، master self-test، سخت‌افزار یا benchmark نیست.

## بازسازی

SDK 3.1.102، runtime 3.1.2، OpenSSL 1.1 و refs طبق [`AGENT_BUILD_AND_TEST_PLAYBOOK_2026-10-30.md`](AGENT_BUILD_AND_TEST_PLAYBOOK_2026-10-30.md). برای ساخت جدید، خروجی scratch تازه و خارج از checkout انتخاب شود؛ runnerها فایل محصول را تغییر نمی‌دهند. `tools/net472_compile_probe.py` ابتدا Core، Transport، Licensing و Core.Tests را می‌سازد. سپس:

- `tools/SetupHoldCaptureProbe/{run_linux.py,run_builtin.py,segmented_probe.py,tail_probe.py,history_probe.py,live_options_probe.py,options_mutations.py,tail_mutations.py}`؛ دوتای آخر در کپی موقت جهش می‌زنند.
- `tools/{DeepRecorderProbe,LoopSeamRegressionProbe,DigitalExternalProbe,MeasurementRegressionProbe}/` و `tools/Round434MutationProbe/run_linux.py`؛ این جهش‌سنج به Core response file بهینه‌شده نیاز دارد.
- `tools/FftIndependentProbe/run_linux.py` علاوه بر ابزار بالا NumPy 1.x نیاز دارد؛ `--core` به Core تازه اشاره کند. `tools/AppSyntheticCompileProbe/run_linux.py` به refs متادیتای WPF ثالث و Core/Transport/Licensing تازه نیاز دارد.
- `tools/NativeChartProbe/{run_linux.py,mutation_probe.py,compile_wpf.py,test_mso_native_wiring.py}`، فیلتر جهش `mso digital 434`؛ `tools/MsoFreshCaptureProbe/check_scope_producer.py --emit-cs` و template مالکیت Scope را بازتولید می‌کند.

مسیرها و فرمان‌های دقیق در playbook ثبت شده‌اند. scratch این جلسه زیر `~/sessionwork/report20261101/r434/` است، داده و خروجی تولیدی وارد Git نشده‌اند.

## باقی‌مانده و اولویت

- اعتبارسنجی Windows/XAML و اجرای محدود واقعی Scope، MSO و decoderها بدون فرض سیگنال خارجی؛ تست کاربر فقط کارت اختیاری جاری است، نه تمام تست‌های معوق.
- LA DMA/ring و loss/gap از firmware تا UI/export، bound و interleaving پس از آخرین Poll، recorder تحت backpressure و trigger در قطع/ریست واقعی؛ دادهٔ نامعلوم هرگز هموار یا جعل نشود.
- بقیهٔ TRG/CUR/AUT/CAL/Search، Measurement `MM-01…15`، Signal Lab/Arb و clock، FFT/STFT/export و علت JSON، decoderهای باقی‌مانده و offload تنها بعد از parity C#، compatibility و ظرفیت واقعی برد.
- LEI/shadow comparison با حفظ هر نمونهٔ acquisition/measurement، و ادامهٔ parity گرافیک 2D برای Scope، Lab، Editor و Digital با provenance، marker و واحدهای دقیق؛ نسخهٔ بومی همچنان آزمایشی و SciChart قابل بازگشت بماند.

برآورد مشروط **۶ تا ۱۰ راند دیگر برای بستهٔ نزدیک بالا** است، نه تعداد راند کل پروژه و نه تعهد به پایان hardware/استاندارد. مانع جدید، لاگ Windows یا شواهد برد می‌تواند آن را تغییر دهد.
