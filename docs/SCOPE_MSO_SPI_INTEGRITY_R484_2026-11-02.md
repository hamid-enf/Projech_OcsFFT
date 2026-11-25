# هشت راند کیفیت داده و SPI: R282.477 تا R282.484

این‌ها هشت گام مهندسی پیوسته در یک بسته‌اند، نه هشت build ویندوز یا هشت آزمایش برد. شناسهٔ سورس `R282.484` و نسخهٔ App `0.1.484` است. آخرین گزارش کاربر **Core 5115 passed / 0 failed** است؛ build، section و تعداد skipped آن اعلام نشده‌اند، بنابراین آن را به نسخهٔ جدید، Windows یا برد نسبت نمی‌دهیم. نقشهٔ جداگانهٔ هر سه ZIP و تفکیک باگ، درخواست و بهینه‌سازی همچنان در [`REPORTS_REVIEW`](REPORTS_REVIEW_2026-11-01.md) است؛ این خلاصه جای آن گزارش‌ها نیست.

## تغییر و شاهد هر راند

| راند | کار | شاهد و مرز |
|---|---|---|
| 477 | Auto-Trim Scope مالکیت دو source را به دستگاه فعلی محدود و snapshot جدول calibration و توکن انتشار را حفظ می‌کند؛ اگر دستگاه، منبع، جدول یا revision عوض شود، درخواست کهنه اعمال نمی‌شود. | suite گسترش‌یافته **57/0 fake**؛ شامل source/device متفاوت، race، ABA، duplicate و invalid-rate حین read. توکن، همهٔ نویسنده‌های بعدی و تازگی فیزیکی پنجره را تضمین نمی‌کند. |
| 478 | یک decoder C **آزمایشی خارج firmware** با ورودی sample-indexed، chunk، wordهای ۱–۳۲ بیت و CPOL/CPHA، دو lane و CS، flag عدم‌قطعیت، gap و backpressure نوشته شد. مقایسه با decoder C# و oracle مستقل و قرارداد pointer/overlap افزوده شد. | بعد از محافظ overlap: **240/240** تطابق C/host؛ **112/112** ماتریس مستقل، ۱۲۰ جریان random، تراکنش **3072 word/lane**؛ API عادی و ASan/UBSan هر کدام **18/0** و پنج جریان منتخب sanitized. backpressure تنها اگر caller نمونهٔ مصرف‌نشده را نگه دارد lossless است؛ DMA واقعی ممکن است آن را از دست دهد. schema نمونه قرارداد wire یا قابلیت برد نیست. |
| 479 | دو اسکن sideband و تک‌مزاحم Peeler از نمونه‌برداری stride بدون فیلتر به Welch/Hann تمام‌نرخ عوض شدند؛ tail نیز دیده می‌شود. | baseline اولیه **8/4** و سپس **12/0**؛ alias ساختگی **1199.580** به جای sideband واقعی 600 Hz و محدودشدن ساختگی BW از بین رفت. کنار حامل و رقابت شدید هنوز به تنهایی با Welch حل نشده بود. |
| 480 | `BoardSession` هنگام publication توکن را عوض می‌کند و حتی اگر device بعد از publication در conditional یا ordinary apply خطا دهد، notification در `finally` صادر می‌شود؛ CAS پس از ABA یا publication هم‌زمان قدیمی را رد می‌کند. | baseline notification عادی **17/1**، اصلاح **18/0 fake**؛ **13/13** mutation کامپایل‌شدهٔ Scope/CAS با شکست نام‌دار. rollback فیزیکی تضمین نیست؛ مسیرهای sync/open ممکن است پس از انتشار و پیش از notification خطا دهند و باید مستقل بررسی شوند. |
| 481 | `DeviceStreamSource` فقط نرخ finite و مثبت frame **پذیرفته‌شده** را به‌روز می‌کند؛ metadata نامعتبر یا تغییر نرخ را جداگانه و run-cumulative می‌شمارد. Pump منتقل می‌کند؛ Auto-Trim در مشاهدهٔ این عدم‌قطعیت رد می‌شود و خلاصهٔ stop شمارنده‌ها را جدا گزارش می‌کند. دادهٔ frame نامعتبر حذف نمی‌شود. | baseline نرخ **3/6**، suite گسترش‌یافته **12/0**، guard متنی **1/1 + 8/8 negative** و پنج assertion در self-test bridge. نرخ fallback سازگاری دارد و per-segment نیست؛ summary snapshot، late frame را تضمین نمی‌کند. |
| 482 | هنگام spectrum/XY → dense، عرض gutter و شمار bucketها برای عنوان محور زمانی **ورودی** و سمت Y صحیح محاسبه می‌شود؛ cache به عنوان وابسته است. | chart fake-WPF از **1123/2** به **1125/0**؛ mutation هدفمند **1/1** هر دو شکست نام‌دار را برمی‌گرداند. WPF واقعی، DPI و SciChart آزموده نشده‌اند. |
| 483 | برای sideband/مزاحم نزدیک carrier، Welch تمام‌نرخ با FFT Hann تمام‌رکورد و interpolation تا سقف `1<<22` نمونه ترکیب شد. بالای سقف، جست‌وجوی coherent روی کل نرخ با سقف ۱۲۸ گام اجرا می‌شود. | دو regression baseline **13/2**، سپس suite کامل **19/0** شامل balanced، طول غیرتوان‌دو، alias و دو نمونهٔ ۴٬۱۹۴٬۳۰۵؛ جفت ۳ Hz به حدود **2.823 Hz** و guard مزاحم ۱۰۰ Hz به حدود **50.588 Hz** رسید. **9/9** mutant جریان/طیف، شامل alias و حذف ناحیهٔ نزدیک، با شکست نام‌دار رد شد. هیچ مجموعهٔ محدودی اثبات همهٔ رقبا/leakage نیست؛ fallback با ۱۲۸ گام برای همهٔ peakهای خیلی باریک در رکوردهای خیلی بلند کافی نیست. |
| 484 | آزمون نهایی، کنترل‌های منفی و روش بازسازی به battery اضافه شد. Self-testهای Signal Lab و bridge fixture نرم‌افزاری جدید دارند؛ سه گزارش، راهنما و کارت اختیاری به‌روز شدند. | Signal Lab مدل‌شده **578/0 با 186 skipped**، نه Framework/Windows. اجرای اولیهٔ battery پس از ۲۷ مرحلهٔ موفق در مرحلهٔ ۲۸ (`R476` mutation) شکست خورد: guard جدید CAS نقص حذف guard قدیمی را می‌پوشاند؛ تست refusal پیش از dialog و آزمون identity جداشده اضافه شدند، baseline جدا **1/0** و جهش قدیمی اصلاح‌شده **27/27**. آمار نهایی فقط پس از اجرای کامل و با snapshot مشخص گزارش می‌شود. |

## مرزهای دقت و داده

- نرخ invalid باعث دورریختن frame نمی‌شود: آخرین نرخ finite/یا hint قبلی برای سازگاری باقی است، پس زمان‌بندی دادهٔ مختلط یا نرخ عوض‌شده دقیقاً segment-aware نیست. `ObservedRateChanges` تعداد گذارهای دیده‌شده و stop مجموع channel-tapها است، نه تعداد نمونه‌های از دست‌رفته یا نرخ فیزیکی. frameهای بعد از snapshot stop ممکن است در خلاصه نیایند.
- **نقص بازِ index در frame مخدوش:** بازتولید synthetic با `FirstSampleIndex=long.MaxValue-1` و سه نمونه، سپس index یک، باعث wrap در `first+total` و `AdvanceWire` شد: یکی از indexهای برگشتی و شمار `GapSamples` برابر `-9223372036854775808` شدند. چهار مقدار نمونه در fixture buffer شدند، اما زمان/گزارش gap غلط است؛ این وقوع روی برد معمولی را اثبات نمی‌کند. diagnostic اختیاری پایین عمداً **exit 1** دارد و پاس نیست. راه‌حل نیازمند قرارداد روشن حفظ/گزارش raw و نمایهٔ نامعلوم، مرز overflow و عدم جعل continuity است؛ با discard خاموش یا saturate ساختگی رفع‌شده اعلام نکنید.
- کنترل Auto-Trim بعد از آخرین check و قبل از apply هنوز race با تغییر جریان دارد؛ cache ممکن است history از epoch قدیمی بدهد. وجود Streaming، PA4 و جدول calibration اثبات سیم، خروجی، freshness یا ADC نیست. نویسندهٔ unconditional پس از CAS ممکن است دوباره بازنویسی کند؛ apply روی device ممکن است بعد از publication خطا دهد و rollback نشده باشد. همچنان hardware validation لازم است.
- Welch ضد alias ناشی از decimation را با حذف stride بهبود می‌دهد، اما Hann leakage و انتخاب heuristic و ضعف peakها حل عمومی نشده‌اند. FFT کامل دو آرایهٔ `double` اضافی دارد؛ برای ۴٬۱۹۴٬۳۰۴ نمونه مجموعاً حدود **64 MiB** فقط این دو آرایه‌اند، بدون ورودی/سایر bufferها. در یک اجرای مصنوعی میزبان، scan/guard با FFT تازه **631/490 ms**، روش coherent مستقیم **3130/2971 ms** و baseline **809/1906 ms** بود؛ این benchmark تک‌اجرا نه responsiveness Windows است، نه توان برد یا حد latency.
- `MixedCapture` و file label، نمودار native و recorder هیچ‌کدام صرفاً با یک flag یا counter منشأ، sync یا سلامت فیزیکی را ثابت نمی‌کنند. SciChart و rollback محفوظ‌اند. خود پروتوتایپ SPI در firmware گنجانده نشده و `tools/SpiOffloadPrototype/README.md` قراردادها و گام‌های پیشنهادی را جدا می‌گوید.

## سه مسیر جداگانه و باقی‌مانده

1. **Scope / acquisition:** این دور identity، CAS و نرخ را محدودتر و قابل‌تشخیص کرد؛ epoch/freshness واقعی، race نهایی، calibration badge، AC/GND/BW، trigger مسلح بدون restart، drain/recorder، cursor/search و Windows/برد بازند. آستانه‌ها و summary را lossless یا calibration proof معرفی نکنید.
2. **MSO / Measurement / Signal Lab / FFT/STFT:** sideband نرخ کامل و نزدیک carrier و گوشه‌های non-power-of-two بهتر شدند؛ clock مشترک و provenance، قله‌های رقیب و leakage، fallback رکورد بسیار بلند، mixed-rate segmenting، Measurement واقعی، عملکرد و UI واقعی FFT/STFT همچنان بازند. snapshot و recipe مصنوعی capture نیستند. native/SciChart موازی می‌مانند؛ pan چپ، zoom راست، واحد و سمت Y، حاشیه، style، border، رنگ، فسفری، DPI و عملکرد در Windows نیازمند ارزیابی‌اند.
3. **LA / Digital Output / SPI و offload:** SPI مخصوصاً پرسرعت در دامنهٔ فعال است. نسخه/caps واقعی، negotiation، event layout و زمان، gap/overflow، پشتیبانی mode و طول، استمرار CS، retention و ظرفیت firmware، raw fallback، فلاش و مقایسه با دادهٔ برد باقی‌اند؛ C/host مصنوعی نتیجهٔ سخت‌افزاری نیست. decode راهنمای bit باید بر metadata واقعی تکیه کند؛ CAN-FD CRC17، Manchester، فایل قدیمی non-byte و collision بدون scope یکتا بازند. برد فعلی فقط Port H متصل دارد؛ Port D و خطوط بدون اتصال خاموش، مدل نرم‌افزاری ۱۶ خط محفوظ باشد.

فقط چارت سه‌بعدی رباتیک معوق است. برای بستهٔ مهندسی نزدیک **۴ تا ۸ راند دیگر** برآورد مشروط است، نه تعداد کل پروژه یا قول پذیرش سخت‌افزار؛ یافته‌های جدید و سیگنال/تجهیزات در دسترس می‌تواند آن را تغییر دهد.

## بازسازی Linux، با خروجی بیرون checkout

پیش‌نیازها و هشدار WPF metadata ثالث در [`playbook`](AGENT_BUILD_AND_TEST_PLAYBOOK_2026-10-30.md) آمده‌اند. Core و response file برای mutation باید از **همان ریشهٔ سورسی** باشند. `--out` هر probe باید مسیری تازه باشد؛ Framework/Windows/WPF یا برد اجرا نمی‌شوند.

```bash
export LD_LIBRARY_PATH="$HOME/.cache/ocsfft-lab-tools/openssl/lib"
export DOTNET_SYSTEM_GLOBALIZATION_INVARIANT=1 PYTHONPATH="$HOME/.cache/ocsfft-pydeps"
T="$HOME/.cache/ocsfft-lab-tools"; W="$(mktemp -d "$HOME/sessionwork/r484-repro.XXXXXX")"
D="$T/sdk/dotnet"; C="$T/sdk/sdk/3.1.102/Roslyn/bincore/csc.dll"
R="$T/sdk/shared/Microsoft.NETCore.App/3.1.2"
python3 tools/net472_compile_probe.py --dotnet "$D" --csc "$C" --refs "$T/refs/v4.7.2" --out "$W/core"
for p in ScopeAutoTrimProbe BoardCalibrationCasProbe StreamRateIntegrityProbe; do
  python3 "tools/$p/run_linux.py" --dotnet "$D" --csc "$C" --runtime-dir "$R" --core-dir "$W/core" --out "$W/$p"
done
python3 tools/StreamRateIntegrityProbe/check_wiring.py
python3 tools/MsoSidebandIntegrityProbe/run_linux.py --dotnet "$D" --csc "$C" --runtime-dir "$R" --core-dir "$W/core" --out "$W/sideband" --long-fallback
python3 tools/SpiOffloadPrototype/run_linux.py --dotnet "$D" --csc "$C" --runtime-dir "$R" --core-dir "$W/core" --out "$W/spi"
for p in Round477MutationProbe Round483MutationProbe; do
  python3 "tools/$p/run_linux.py" --dotnet "$D" --csc "$C" --runtime-dir "$R" --core-dir "$W/core" --out "$W/$p"
done
python3 tools/NativeChartProbe/mutation_probe.py --dotnet "$D" --csc "$C" --runtime-dir "$R" --out "$W/native-mutant" --contains 'dense-title 482'
python3 tools/Round464Battery/run_linux.py --dotnet "$D" --csc "$C" --refs "$T/refs/v4.7.2" --wpf-refs "$T/unverified-wpf-refs" --runtime-dir "$R" --out "$W/battery" --skip-static
python3 tools/static_checks.py
```

diagnostic نقص باز عمداً جزو battery پاس‌شونده نیست و تا رفع مشکل **exit 1** می‌دهد؛ خروجی خام نباید پاس اعلام شود:

```bash
python3 tools/StreamRateIntegrityProbe/run_linux.py --dotnet "$D" --csc "$C" --runtime-dir "$R" --core-dir "$W/core" --out "$W/index-diagnostic" --index-overflow-diagnostic
```

در snapshot بعدی، static ابتدا **BOM گمشدهٔ فایل self-test جدید** را گزارش کرد؛ UTF-8 BOM یک‌بار افزوده و guard هدفمند پاس شد، اما آن اجرای ناتمام static پاس نیست. battery همان snapshot پس از شناسایی اختلاف و پیش از اتمام متوقف شد.

Snapshot اصلاح‌شدهٔ بعدی، با manifest پیش از تست `6c8de7aa0274b238f18ccf835768fd0ed536b53d2f2c52a86f2cfcf0743ae5d4`، battery جداگانهٔ **85/85** و doc guard **44/44** را گذراند؛ static کامل اما **535/538، exit 1** بود: mirror تاریخی R188 هنوز کف قدیمی مبتنی بر bin را مطالبه می‌کرد و دو guard چارت یک call قدیمی dense را به‌اشتباه شرط XY می‌دانستند. این شکست‌ها را حذف یا پاس اعلام نکنید. mirror اکنون کف تفکیک مبتنی بر طول segment و بازهٔ نزدیک کل رکورد را در متد واقعی با سه negative control بررسی می‌کند؛ مدل‌های عددی قدیمی همچنان تاریخی‌اند و parity نیستند. guard چارت اکنون مسیر واقعی letterbox و جداگانه عنوان/gutter دادهٔ dense را پین می‌کند. بازآزمایی هدفمند mirror **8/8**، static R188 **1/1**، integration بومی PASS و جهش‌های ساختاری **563/563** شد؛ این نتایج هدفمند به‌تنهایی اجرای جامع مجدد نیستند.

یک تلاش جامع بعدی پس از شروع متوقف شد، چون شمار ثابت محافظ ساختاری در runner هنوز `558/558` بود؛ شمار پس از افزودن پنج کنترل واقعی به `563/563` اصلاح و خود دو تابع static نیز هدفمند بازآزموده شدند. توقف آن snapshot یک نتیجهٔ جامع نیست.

**Snapshot ایستای اصلاح‌شده:** ۲۶۴۹ مسیر، manifest `eb5c945c8616f4bce9693d10f3dc4c45cef15d7110b1392bc38d552e5e514951`، قبل و پس از تست برابر؛ static جامع **538/538، exit 0** و doc guard **44/44**. هش لاگ static `175c4bb769244e5ca175f892d24f4e1898ac289f40d0d6d4ed3471a278fb6f1e` است. نسبت به snapshot باتری **85/85** فقط همین سند، دو فایل guard بومی، mirror R188 و شمارندهٔ `static_checks.py` متفاوت بودند؛ سورس محصول، firmware و مراحل اجرایی battery یکسان بودند. بعد از snapshot فقط اسناد نتیجه به‌روز و doc guard دوباره **44/44** شد. این دو snapshot را یکی معرفی نکنید؛ هیچ‌کدام اجرای Windows/WPF یا برد نیستند.

برای صحت reproducibility، battery و static روی snapshot ثابت و جدا از checkout و `PYTHONPATH` مناسب اجرا شوند؛ status، `results.jsonl` و لاگ‌ها را بخوانید، timeout یا build failure را پاس نشمارید. تنظیم `OPENBLAS_NUM_THREADS=1 OMP_NUM_THREADS=1 MKL_NUM_THREADS=1` از oversubscription مدل‌های NumPy جلوگیری می‌کند و نتیجه را به Windows یا برد تعمیم نمی‌دهد. mirror تاریخی R282 قبلاً **80/83** بوده و سه pin مستقل جایگزین تاریخی را پاس اعلام نمی‌کنند. کارت کاربر در [`MANUAL_TESTS`](MANUAL_TESTS.md) اختیاری است؛ تست‌های قدیمی را انباشته نکنید.
