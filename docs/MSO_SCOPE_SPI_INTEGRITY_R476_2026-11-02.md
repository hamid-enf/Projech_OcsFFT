> **سند تاریخی snapshot R476:** گزارش جدیدتر کاربر **5115/0** با build و skipped نامعلوم است. CAS/identity Scope و sidebandهای strided بعداً محدوداً اصلاح شدند؛ برای وضعیت جاری و مرزها [`R484`](SCOPE_MSO_SPI_INTEGRITY_R484_2026-11-02.md) را ببینید. داده‌های این صفحه را به نسخهٔ جدید تعمیم ندهید.

# ده راند پیوستهٔ کیفیت داده، Scope و MSO: R282.467 تا R282.476

این ده راند یک بستهٔ کد هستند، نه ده build ویندوز یا ده آزمون برد. آخرین گزارش کاربر **Core self-test: 5106 passed / 0 failed** است؛ build، section و تعداد skipped آن اعلام نشده و نباید آن را به نسخهٔ حاضر یا آزمون برد نسبت داد. شناسهٔ جدید محصول `R282.476` و نسخهٔ اجرایی `0.1.476` است؛ build یا اجرای این نسخه در Windows/WPF هنوز تأیید نشده است. سه گزارش مستقل و تفکیک باگ، خواسته و بهینه‌سازی در [`REPORTS_REVIEW`](REPORTS_REVIEW_2026-11-01.md) حفظ شده‌اند؛ این صفحه جای آنها نیست.

## سهم هر مسیر و شواهد مصنوعی

| راند منطقی | تغییر / بررسی | آزمون و مرز آن |
|---|---|---|
| 467 | ریشه‌یابی `LockToneFrequencyHz`: انتخاب هر Nاُمین نمونه بدون فیلتر می‌توانست انرژی خارج باند را داخل باند تا کند. مثال ۲۷۰۰ Hz به **3299.675 Hz** می‌رفت. جست‌وجوی درشت اکنون Welch با segmentهای Hann در نرخ کامل است و پالایش از کل رکورد استفاده می‌کند. | در suite اولیه **15 passed / 22 failed**؛ suite گسترش‌یافتهٔ بعدی **50/0**، شامل DFT مستقیم مستقل، چهار مورد alias قبلی و toneهای ۵۲۴٬۲۸۹ و ۴٬۰۰۰٬۰۰۰ نمونه. داده مصنوعی است؛ قله‌های نزدیک/رقیب و leakage عمومی اثبات نشده‌اند. |
| 468 | MSO Math برای A/B گمشده، طول ناسازگار، NaN/Infinity، نرخ نامعتبر، تقسیم بر صفر و overflow مقدار صفر/اشباع جعلی تولید نمی‌کند؛ خطا به زنجیره و نمودار منتقل می‌شود. تقسیم متناهی دیگر در ±100 بریده نمی‌شود. | مسیرهای معتبر و نامعتبر در Peeler/Math؛ مقایسهٔ مستقل مصنوعی است، نه metrology یا sync. |
| 469 | Peeler دیگر نمونهٔ خراب را صفر، نرخ نامعتبر را 1000 S/s یا مرجع گمشده را خروجی پردازش‌شده فرض نمی‌کند؛ mode ناشناخته، telemetry و خروجی نامعتبر رد می‌شوند. | **۱۴ mode** با مسیر مثبت مصنوعی سنجیده شده‌اند؛ هر ۱۴ mode تأیید استاندارد یا همهٔ ورودی‌های عملی نیست. |
| 470 | اتصال Math در پنجرهٔ واقعی: ورودی غایب unavailable، زنجیره با ترتیب شمارهٔ stage از دادهٔ همین دور محاسبه و پس از حذف/افزودن از دادهٔ کهنه پاک می‌شود؛ Auto Detect شکست‌خورده تنظیم اپراتور را بازنویسی نمی‌کند. | handlerهای واقعی با کنترل و نمودار fake: suite اولیه **6/9 → 15/0**؛ suite گسترش‌یافته **23/0**. WPF یا SciChart اجرا نشده است. |
| 471 | بازبینی مستقل host/firmware، Scope، MSO، timeline و native preview؛ فرض خطای `Level(cs,0)` رد شد. تضاد منشأ placeholder در containerهای تک‌دامنه‌ای پیدا شد؛ برد LA فقط Port H دارد. | مرور سورس و fixture، نه رفتار برد؛ پرچم نبودن یا نام‌گذاری داده به‌تنهایی provenance نیست. |
| 472 | `ProtocolTrigger` پس از decode، timestamp متناهی grid را به نزدیک‌ترین index تبدیل و ردیف null/زمان غیرمتناهی را حذف می‌کند؛ `Seconds` و لبه‌های decoder تغییری ندارند. | baseline **2/3**: لبهٔ واقعی fixture با index 21 به 20 truncate می‌شد و **3999/90000** زمان grid خطا داشت؛ suite گسترش‌یافته **10/0**. این تغییر ادعای بهبود پرش بصری UI نیست. |
| 473 | Auto-Trim از پنجرهٔ متوقف/retained، دستگاه غیر-Streaming، حالت processed/triggered، منبع یا front-end نامعتبر، کمتر از چهار دوره، نرخ پایین و نمونهٔ غیرمتناهی جلوگیری می‌کند. تأیید صریح با پیش‌فرض No، هشدار history/ADC/wiring نامعلوم، کنترل هویت دستگاه و منبع، revision و ABA و پیام شکست پس از apply اضافه شد. | handler واقعی با device/UI fake: baseline **3/20**، suite گسترش‌یافته **47/0**، شامل fault یا تعویض دستگاه حین خواندن. با وجود guardها `MeterWindowCached` ممکن است history قدیمی بخواند؛ وضعیت Streaming و فرمان PA4 اثبات تازگی، سیم‌کشی، خروجی یا calibration فیزیکی نیست. |
| 474 | سناریوهای synthetic SPI با timestampهای grid، off-grid/tie، ردیف خراب و خطای decoder و رفتار timestamp ثابت گسترش یافت. | **10/0، شامل 90,000** timestamp روی شش نرخ synthetic؛ nearest در زمان off-grid یک قرارداد گردکردن است، نه کشف لبهٔ پروتکل یا اثبات ضبط کامل. |
| 475 | Peeler با residual tone ناخواسته، انتهای رکورد، ۱۴ mode و طول‌های بزرگ سنجیده و mode ناشناخته اصلاح شد. | **50/0** در suite گسترش‌یافته؛ removal با مؤلفهٔ قوی‌تر خارج باند و tail-only بررسی شد. `ScanSymmetricSidebandPeakHz` و مسیرهای strided دیگر هنوز anti-alias عمومی ندارند و باید جداگانه بررسی شوند. |
| 476 | `MixedCapture.AlignStreams` monitor آنالوگِ مولد از digital-only و comparator دیجیتالِ مولد از analog-only را immutable علامت می‌زند؛ Math، correlation، chart، native preview و export آنها را اندازه‌گیری واقعی فرض نمی‌کنند. export منبع را در `mso_view_source` نگه می‌دارد و reopen آن را محدود، sanitized و **unverified** نمایش می‌دهد؛ demo صریحاً synthetic می‌ماند. | Math wiring **23/0**، render/correlation/native preview با UI fake **15/0** و handler فایل واقعی با reader مدل‌شده **69/0**؛ **27/27** mutant کامپایل‌شده با assertion نام‌دار رد شد. نه WPF، نه Framework serializer واقعی، نه برد. |

### منشأ و سازگاری فایل

- شکل قدیمی container همچنان placeholder می‌سازد تا API `MixedCapture` نشکند؛ consumerهای اصلاح‌شده آن را پنهان/حذف می‌کنند. demo مصنوعیِ آگاهانه هر دو دامنه را نمایش می‌دهد، با برچسب synthetic.
- پرچم false فقط می‌گوید `AlignStreams` آن placeholder را در این بار نساخته است؛ حتی `new MixedCapture(...)` یا فایل قدیمی با هر دو دامنه ممکن است مصنوعی یا منشأنامعلوم باشند. فایل‌های پیشین قابل بازشناسی قطعی نیستند، label ذخیره‌شده authentication نیست، و هیچ‌یک اثبات calibration، زمان‌بندی مشترک، پیوستگی، سلامت نمونه یا hardware نیست.
- export نمای aligned منبع اصلی، eventها، همهٔ metadata و مرزهای gap را بازتولید نمی‌کند؛ فایل اصلی حفظ شود. فایل قدیمی ممکن است مانیتور/مقایسه‌گر مصنوعی بدون پرچم داشته باشد.

## پیگیری مجزای سه گزارش

1. **Scope / acquisition:** اعتبار epoch پنجرهٔ calibration و badge قدیمی `BenchTwoPoint`/`CalTable.IsCalibrated`، تغییر واقعی trigger در capture مسلح بدون توقف، AC/GND/BW، recorder/gap/drain، cursor/search و رفتار WPF/برد بازند. این بسته فقط guard و هشدار را اصلاح می‌کند، نه تضمین پنجرهٔ تازه یا no-restart. از نظر سورس، snapshotِ `ActiveCalibration` تا `ApplyCalibration` قرارداد version/CAS ندارد؛ تغییر هم‌زمان جدول در thread دیگر و پیوند مالک device در source باید مستقل بازتولید و بررسی شوند، نه اینکه رفع‌شده فرض شوند.
2. **MSO / Measurement / Signal Lab / FFT:** تعیین provenance و clock/sync، raw/filtered، سنجش واقعی و مسیر sidebandهای strided، قله‌های رقیب Peeler، و آزمون عملی FFT/STFT و performance باقی‌اند. نتایج قبلی STFT **8/0 و oracle 72 تنظیم/80320 cell** مصنوعی‌اند. چارت native فقط موازی است؛ SciChart و rollback باقی‌اند. pan چپ و zoom راست، محور راست، واحد، حاشیه، style، border، رنگ، فسفری، DPI و کارایی به ارزیابی WPF نیاز دارند.
3. **LA / Digital Output / SPI و offload:** SPI پرسرعت، طول بلند و همهٔ modeها فعال‌اند؛ هنوز پیاده‌سازی decoder offload در `firmware/enf/` ارائه نشده است. قرارداد نسخه/caps، ادامهٔ transaction، overflow/gap، raw fallback و سنجش ظرفیت/زمان‌بندی روی برد و مقایسهٔ host/firmware بازند. fixture/twin/telemetry اثبات zero-loss نیست. CRC17 CAN-FD و نام‌گذاری Manchester، فایل قدیمی با word غیرهشت‌بیتی و caller بدون scope یکتا بازند. Port D و خطوط بی‌اتصال روی برد فعلی خاموش و پشتیبانی نرم‌افزاری ۱۶ خط حفظ شود.

فقط چارت 3D رباتیک معوق است؛ 3D غیررباتیک، SPI پرسرعت و سایر مسیرها معوق اعلام نشده‌اند. برای بستهٔ مهندسی نزدیک، **۵ تا ۹ راند دیگر** مشروط بر نتایج و نیازهای firmware تخمین است، نه زمان قطعی یا پایان کل پروژه؛ پذیرش سخت‌افزار ممکن است وابسته به دسترسی/سیگنال جداگانه باشد.

## روش بازسازی و آزمون

پیش‌نیاز و هشدار منشأ DLLهای WPF ثالث در [`playbook`](AGENT_BUILD_AND_TEST_PLAYBOOK_2026-10-30.md) است. ابزار Linux فقط type-check/مدل است؛ Windows/Framework/WPF نیست. در محیط آمادهٔ ایزوله (همهٔ خروجی‌ها خارج checkout):

```bash
export LD_LIBRARY_PATH="$HOME/.cache/ocsfft-lab-tools/openssl/lib"
export DOTNET_SYSTEM_GLOBALIZATION_INVARIANT=1 PYTHONPATH="$HOME/.cache/ocsfft-pydeps"
T="$HOME/.cache/ocsfft-lab-tools"; W="$(mktemp -d "$HOME/sessionwork/r476-repro.XXXXXX")"
D="$T/sdk/dotnet"; C="$T/sdk/sdk/3.1.102/Roslyn/bincore/csc.dll"
R="$T/sdk/shared/Microsoft.NETCore.App/3.1.2"
python3 tools/net472_compile_probe.py --dotnet "$D" --csc "$C" --refs "$T/refs/v4.7.2" --out "$W/core"
python3 tools/ScopeAutoTrimProbe/run_linux.py --dotnet "$D" --csc "$C" --runtime-dir "$R" --core-dir "$W/core" --out "$W/scope"
python3 tools/MsoFreshCaptureProbe/run_linux.py --dotnet "$D" --csc "$C" --runtime-dir "$R" --core-dir "$W/core" --out "$W/fresh"
python3 tools/MsoPeelerIntegrityProbe/run_linux.py --dotnet "$D" --csc "$C" --runtime-dir "$R" --core-dir "$W/core" --out "$W/peeler"
python3 tools/MsoMathWiringProbe/run_linux.py --dotnet "$D" --csc "$C" --runtime-dir "$R" --core-dir "$W/core" --out "$W/wiring"
python3 tools/MsoRenderOriginProbe/run_linux.py --dotnet "$D" --csc "$C" --runtime-dir "$R" --core-dir "$W/core" --out "$W/render"
python3 tools/MsoIntegrityProbe/run_linux.py --dotnet "$D" --csc "$C" --runtime-dir "$R" --core-dir "$W/core" --out "$W/file"
python3 tools/SpiTriggerIndexProbe/run_linux.py --dotnet "$D" --csc "$C" --runtime-dir "$R" --core-dir "$W/core" --out "$W/spi"
python3 tools/Round476MutationProbe/run_linux.py --dotnet "$D" --csc "$C" --runtime-dir "$R" --core-dir "$W/core" --out "$W/mutations"
python3 tools/Round476StaticGuards/test_guards.py
```

`MsoIntegrityProbe` handlerهای واقعی و serializer مدل‌شده دارد؛ `MsoRenderOriginProbe` widget و پنجرهٔ preview fake دارد. `--quick` در Peeler عمدی است و sweep عمیق را حذف می‌کند، از آن نتیجهٔ full نسازید. `Round476MutationProbe` به response file کامپایل Core وابسته است: Core و probe باید از **همان ریشهٔ سورس/snapshot** باشند؛ استفاده از Core ساخته‌شده در snapshot دیگر به خطای `source/output missing in response` می‌انجامد و نتیجهٔ آزمون نیست. تست‌های Core اضافه‌شده در `DerivedDomainAndTriggerIntegrityTests` نیز فقط fixture نرم‌افزاری‌اند. چهار target غیر-WPF با refهای net472 کامپایل و App با metadata ثالث type-check شده است، نه build واقعی.

mirror تاریخی R282 در این checkout **80/83 و exit 1** است؛ D5 به property خودکار قدیم، S5a به wait قدیمی UI و S6a به متغیر طول قدیمی گره خورده‌اند. `Round476StaticGuards` شکل جاریِ getterهای lock، refusal فوری/UI و wait پس‌زمینه، و شمارش فقط arrival را با کنترل‌های منفی بررسی می‌کند؛ این کار mirror تاریخی را پاس‌شده یا اجرای هم‌زمان واقعی را ثابت نمی‌کند. guard تاریخی R188 دیگر نام clamp حذف‌شده را الزام نمی‌کند و به جای آن wiring نرخ کامل و tail را pin می‌کند؛ خود mirror قدیمی R188 الگوریتم محصول را اجرا نمی‌کند. هیچ compiler error یا شکست نامرتبطی به‌عنوان mutant گرفته نمی‌شود.

بازآزمایی یکپارچهٔ MSO با مدل reader: Capture **1351/0، با 166 case ردشده از فیلتر**، به‌علاوهٔ **177/0** handler پنجرهٔ fake، **45/0** retry و سایر guardهای hub/snapshot؛ ابزار و دستور بازسازی در `tools/MsoFreshCaptureProbe/` ثبت شده است. native fake-WPF پس از افزودن دو check برای رد placeholder، **1123/0** شد؛ اینها Windows/WPF واقعی نیستند.

ثبت شفاف مرحله‌های ناموفق: snapshot قبلی battery تا **67/75** گذشت و مرحلهٔ 68 به علت نداشتن دو فیلد جدید در fake MSO کامپایل نشد؛ fake و دو کنترل رفتاری اصلاح شدند. static همان snapshot در بررسی نخست به علت BOM نداشتن فایل جدید self-test شکست داشت و پیش از پایان متوقف شد؛ BOM اضافه و guard متمرکز پاس شد. سه اجرای مقدماتی دیگر پس از ۱۳، ۱۰ و ۳۱ مرحله برای اصلاح/افزودن guard آگاهانه متوقف شدند. هیچ‌یک از اجراهای ناقص پاس اعلام نمی‌شود.

**نتیجهٔ snapshot نهایی:** روی ۲۶۳۰ مسیر با SHA-256 مانیفست `1ab17b218b598de43de80df461da7f0adb09847cec787ba395c72a7c5f85e38d`، battery با `--skip-static` برابر **76/76 مرحله و exit 0**، و static جامع جداگانه **538/538 و exit 0** شد. پس از snapshot فقط اسناد نتیجه و handoff به‌روز شدند، نه محصول یا runner؛ **44/44** guard انتخاب‌شدهٔ وابسته به اسناد روی نسخهٔ به‌روزشده جداگانه پاس شدند، نه اینکه static جامع دوباره اجرا شده باشد. کارت اختیاری فعلی [`MANUAL_TESTS`](MANUAL_TESTS.md) است؛ کارت‌های قبلی که نتیجه‌شان گزارش نشده همچنان بازند و تکرارشان اکنون درخواست نمی‌شود.
