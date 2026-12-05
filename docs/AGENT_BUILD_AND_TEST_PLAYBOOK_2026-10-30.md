# راهنمای قابل‌بازتولید ساخت و آزمون برای ایجنت بعدی

این سند بنا به درخواست کاربر توضیح می‌دهد این سشن چگونه خطاها را زودتر پیدا کرد؛ «ترفند» تضمین صفر باگ نیست. فرمان‌های مصنوعی و type-check **جای build/اجرای واقعی Windows/WPF یا برد را نمی‌گیرند**. مخزن، سابقهٔ git و نتیجهٔ واقعی هر اجرا منابع حقیقت‌اند؛ ابزارهای موقتی ممکن است پس از بسته‌شدن سشن باقی نمانند.

## قانون گیت — R690

یک گارد که به دلیلی «مشهور» شکست می‌خورد، **دیگر خوانده نمی‌شود** — و همین یک بار
یک CS0117 را یک راند کامل پنهان کرد. `mirror_r167_member_exists` راندها ۲۸/۳۰ بود و
دو شکستش «از قبل موجود» نوشته می‌شد؛ یکی از آن دو
(`T2SmithElementKind.ShortStubLambda`) **در همان راندِ قبل توسط خودِ ما اضافه شده بود.**
پس:

1. **هیچ شکستی بدون نشانی پذیرفته نیست.** هر شکستِ گارد باید یا رفع شود، یا جای
   دقیقش نوشته شود: فایل، خط، و اینکه چرا از قبل موجود است. «از قبل بود» به‌تنهایی
   **مدرک نیست**.
2. **عددها به راندِ بعد تعمیم نمی‌یابند.** «۸۴۹۰/۰ در R689» دربارهٔ R690 هیچ نمی‌گوید.
3. **ادعا در حدِّ شاهد.** پورتِ پایتونی، «منطق درست است» را می‌سنجد نه «کامپایل
   می‌شود»؛ گاردِ ساختاری، «شکل درست است» را می‌سنجد نه «رفتار». جملهٔ مجاز:
   *«منطق با دقت ماشین تأیید شد و شکل با N گارد سنجیده شد؛ build اجرا نشد.»*
4. **گاردی که خودش را تأیید می‌کند، گارد نیست.** هر ادعای عددی باید با یک محاسبهٔ
   **مستقل** (پایتون/`mpmath`) بازآزمایی شود. اتحادها بهتر از مقادیرند:
   `short(L) ≡ open(L+λ/4)` چیزی را می‌سنجد که «شاخه وجود دارد» نمی‌سنجد.
5. **آزمونِ خودت مشکوک‌تر از موتور است.** در R690 هر هشت باگی که با خواندن پیدا شد
   در **آزمون یا کدِ نمایشی** بود، نه در موتور. موتورها را با محاسبهٔ مستقل بسنج،
   آزمون‌ها را با **بازسازیِ همان شرط**.

### قانونِ GitHub — افزودهٔ R690

**push بخشی از کار است، نه تشریفاتی پس از آن.** در R690 سندباکس ریست شد و
checkout به clone تازهٔ `b7ff6f7` برگشت؛ شش کامیت از دیسکِ محلی رفتند. چون هر
دسته push شده بود، `git fetch` + `git reset --hard origin/<branch>` همه را
برگرداند. اگر یک دسته push نشده بود، **هیچ راه بازیابی نبود** — reflog فقط
`clone` و `checkout` داشت، و کامیت‌ها هرگز در snapshot نوشته نشده بودند.

پس در **شروع هر دور کاری**، پیش از هر ویرایش:

```bash
git status --porcelain
git rev-parse HEAD origin/<branch>
git rev-list --left-right --count HEAD...origin/<branch>   # باید 0  0 باشد
```

و در **پایان هر دسته**: `git push` و سپس **تأیید** با `git ls-remote`.
«کارِ آنکامیت = کارِ ازدست‌رفته.» پیامِ commit تنها حافظهٔ پایدارِ پروژه است —
دلیل، عدد، و آنچه ادعا نمی‌شود را همان‌جا بنویس، چون پس از reset فقط همان می‌ماند.

## فرمت نشست ADC — R282.504

[پروب مستقل](../tools/AdcSessionFormatProbe/README.md) با DLL همان snapshot ‏۲۹ فرمت اشتباه، rollback event/dseq، سازگاری RAW و SID و شروع مجدد را می‌سنجد. mutant فقط با شکست رفتاری نام‌دار پذیرفته می‌شود. sender portable و handshake را جدا اجرا کن؛ هیچ‌یک برد یا Windows نیستند. firmware قدیمی با format نامستند را بدون قرارداد نسخه‌دار حدس نزن.

## بازسازی R489 تا R494

[گزارش شش راند](INTEGRITY_PROGRESS_R489_R494_2026-11-03.md) baseline و محدودیت‌ها را جدا می‌کند. از snapshot ثابت و خروجی تازه استفاده کن: دستورهای [UDP/STOP](../tools/UdpFaultProbe/README.md)، [Measurement](../tools/PulseNonFiniteProbe/README.md)، [period](../tools/LoopPeriodEdgeProbe/README.md)، [Manchester](../tools/ManchesterSeamProbe/README.md) و [Native](../tools/NativeChartProbe/README.md) قابل بازسازی‌اند. `Round489MutationProbe` نیازمند DLL و response file تازه از همان snapshot است؛ mutant فقط با compile موفق و شکست assertion نام‌دار پذیرفته می‌شود. battery به‌روز مراحل را در `results.jsonl` ثبت می‌کند؛ `--skip-static` نتیجهٔ جامع نیست. metadata WPF ثالث و fake dispatcher/routing جای Windows و برد را نمی‌گیرند.

## کنترل پیوستگی و warning — R282.488

[راهنمای AdcTimelineProbe](../tools/AdcTimelineProbe/README.md) دارای فرمان‌های control هش‌دار، ۲۴ mutant و diagnostic **دو محدودیت باز** است. خروج صفر diagnostic به معنی رفع نیست. runnerها به نام‌گذاری مشابه `run_linux.py` در دو پوشه حساس‌اند: بارگذاری مجزا اکنون صریح است و پس از تغییر هر source هش‌شده باید control جدید با پوشهٔ scratch تازه ساخته شود. هشدار Scope ایستا و Native fake-WPF نیز جدا اجرا می‌شوند؛ Windows/WPF/برد نیستند. [گزارش نتایج و مرزها](ADC_TIMELINE_NATIVE_R488_2026-11-02.md).

## شواهد کرش و سه مرز STOP — R282.487

[گزارش شواهد و دستورهای جدا](CRASH_STOP_EVIDENCE_2026-11-02.md)، [CrashEvidenceProbe](../tools/CrashEvidenceProbe/README.md)، [پورت STOP با fake HAL](../tools/AdcWireProbe/README.md#stm32-stop-observed-prefix-regression-fake-hal) و [Scope ownership](../tools/StartRaceProbe/README.md) را روی snapshot ثابت اجرا کنید. در R523، runner پورت باید ۵۲/۰ پاس شود؛ diagnostic انتهای portable عمداً پورت قدیمی بدون hook و شکست موردانتظارش را بازتولید می‌کند. برای مسیر جدید [پروب ترکیبی STOP](../tools/AdcStopDrainProbe/README.md) را نیز اجرا کنید. هیچ‌یک اثبات رفع acquisition انتهابه‌انتها نیست. PowerShell/registry، WER، cdb/SOS/DAC و Windows/board اجرا نشده‌اند؛ parser اختیاری PowerShell فقط syntax را می‌سنجد. tree-sitter نسخهٔ `0.26.0` و grammar نسخهٔ `0.26.4` خارج checkout با PyPI در cache نصب شد و ممکن است از بین برود. لاگ قدیمی و جدید یا crash ناپیوسته را مخلوط نکنید؛ build بازتولید و خروجی آن را ثبت کنید.

## کنترل پورت با HAL واقعی و CRC اختیاری

پورت را علاوه بر probe ده-object قابل‌حمل، با فرمان `tools/AdcArmObjectProbe/run_port_hal.py` در [README](../tools/AdcArmObjectProbe/README.md#actual-h743-hal-headers-and-optional-crc-adapter) روی ZIP و Zig سنجاق‌شده و خروجی تازه و خارج checkout کنترل کن. هر دو variant بدون/با `ENF_CRC_HW` به Cortex-M7 object می‌رسند؛ lwIP و libc ساختگی، و CRC رفتاری fake است. **12/12** هر دو حالت عادی/sanitizer و **5/5** mutant سند Cube link یا اجرای برد نیستند؛ بعد از تغییر محصول باید probeهای مرتبط دوباره اجرا شوند.

## بازسازی و حدود STOP

اگر mirrorهای static خروجی خالی دارند، stderr را جدا بررسی کن: در اجرای هدفمند v7، چهار کنترل R278/F05/R33/R61 به‌خاطر `ModuleNotFoundError: numpy` شکست خوردند و اجرا ناتمام ماند؛ برای NumPy/SciPy محلی `PYTHONPATH="$HOME/.cache/ocsfft-pydeps" OPENBLAS_NUM_THREADS=1 OMP_NUM_THREADS=1` لازم بود. شکست پنجم آن اجرا، حذف marker تاریخی `R31/V2 S1-11` در catch بازآرایی‌شده بود؛ marker و anchor آزمون منفی بازیابی و mirror و دو تست منفی اجرا شدند. هیچ suite ناتمام را پاس اعلام نکن.

[STOP lifecycle probe](../tools/StartRaceProbe/README.md) تداخل STOP/Close/Open و START را با همان DLL محصول و جهش‌های قابل‌کامپایل بازسازی می‌کند؛ پیش از محافظ، دو STOP می‌توانستند هم‌زمان در صف باشند. برای بررسی finals کهنه و timeout، [handshake probe](../tools/AdcHandshakeProbe/README.md) نیز لازم است. [diagnostic انتهای firmware](../tools/AdcWireProbe/README.md#known-stop-tail-gap-expected-failure-diagnostic) عمداً **چهار شکست و خروج executable برابر ۱** را انتظار دارد: نمونه‌های مدل‌شدهٔ بین آخرین poll و STOP در totals دیده نمی‌شوند. runner صرفاً بازتولید همین نقص را exit صفر می‌دهد. در میزبان، بستهٔ دیررس بعد از پاسخ STOP نیز از دست می‌رود؛ این دو مسیر مستقل‌اند. هیچ‌یک تأیید برد، cache، UDP واقعی یا راه‌حل کامل drain نیست.

## static انتخابی ADC و محدودیت آن

روی snapshot v8 کنترل انتخابیِ زیر **227/227 و exit صفر** بود، نه static جامع. انتخاب بر اساس ارجاع مستقیم به برخی فایل‌های محصول تغییرکرده در فهرست زیر و `check_bom` است، نه تمام فایل‌ها و وابستگی‌های غیرمستقیم؛ `check_r162_scope_class` و `check_r167_member_exists` سطح‌بالا عمداً حذف‌اند، هرچند بعضی کنترل‌های انتخاب‌شده خود mirror r167 را اجرا می‌کنند. تعداد و انطباق انتخاب را برای تغییرات آینده دوباره بسنج:

```bash
export PYTHONPATH="$HOME/.cache/ocsfft-pydeps" OPENBLAS_NUM_THREADS=1 OMP_NUM_THREADS=1
mkdir -p "$HOME/sessionwork"
python3 -u - <<'PY' > "$HOME/sessionwork/adc-static-selected.log" 2>&1
import inspect, sys
from tools import static_checks as checks
needles = ('EnfDevice.cs', 'EnfProtocol.cs', 'OscilloscopeWindow.xaml.cs',
           'OscilloscopeWindow.xaml', 'OcsFFT.App.csproj', 'enf_stm32_port.c')
exclude = {'check_r162_scope_class', 'check_r167_member_exists'}
selected = []
for title, fn in checks.CHECKS:
    try: source = inspect.getsource(fn)
    except (OSError, TypeError): continue
    if fn.__name__ not in exclude and (fn.__name__ == 'check_bom' or any(n in source for n in needles)):
        selected.append((title, fn))
failed = 0
for title, fn in selected:
    try: problems = fn()
    except Exception as exc: problems = ['crashed: ' + repr(exc)]
    if problems:
        failed += 1; print('FAIL', title, problems, flush=True)
    else: print('PASS', title, flush=True)
print('TARGETED RESULT', len(selected) - failed, '/', len(selected), flush=True)
sys.exit(1 if failed else 0)
PY
```

این خروجی باید همراه با exit و log بررسی شود و جای همهٔ کنترل‌های `tools/static_checks.py` را نمی‌گیرد. مسیرهای scratch پایدار نیستند.

## بازسازی wrap و epoch در ADC

در snapshot ثابت و مسیرهای خروجی تازه و خارج checkout، `python3 tools/AdcWireProbe/run_wrap.py --out "$HOME/sessionwork/wrap-fresh"` و `python3 tools/AdcWireProbe/run_fft_epoch.py --out "$HOME/sessionwork/fft-epoch-fresh"` را اجرا کن. اولی firmware portable و STM32 port/fake-HAL را عادی و ASan/UBSan با جهش‌هایی که باید با assertion نام‌دار شکست بخورند می‌آزماید؛ دومی FFTA واقعی روی host و mutant قابل‌کامپایل START/SID است. هیچ‌کدام Cube link، اجرای برد یا throughput نیست. manifest runner همهٔ سربرگ‌های nested مربوط به fake-lwIP را نیز hash می‌کند. oracle مستقل timestamp و P0 از ضرب ۱۲۸بیتی استفاده می‌کند تا آزمونِ سرریز ضرب ۶۴بیتی خودش سرریز نشود؛ پیاده‌سازی firmware تقسیم/باقیمانده دارد. port جدید با callbackهای عریض باید دوباره build شود؛ low32 wire، مالکیت تک‌رشته‌ای و ناتوانی NDTR در تشخیص دور کامل بین pollها در [قرارداد](ADC_START_PACKING_2026-11-02.md) ثبت‌اند.

## بازسازی START و codec بسته‌بندی ADC

[گزارش فارسی](ADC_START_PACKING_2026-11-02.md)، [probe revision/HAL](../tools/AdcRevisionProbe/README.md) و [فرمان‌های کامل reference و helper محصول](../tools/AdcPackingProbe/README.md) مرجع این ادامه‌اند. از پوشهٔ خروجی تازه و خارج checkout استفاده کنید؛ دستورهای codec پیش/پس hash سورس و hash بردار را ثبت و decoder داخلی DLL تازهٔ Transport را اجرا می‌کنند. برای START علاوه بر `sh firmware/enf/tests/run.sh`، جهش‌های `tools/AdcRevisionProbe/run_mutations.py` و `tools/AdcStartDiagnosticProbe/run_mutations.py` باید با خروجی تازه اجرا شوند؛ baseline، خروج و محدودیت‌ها را ثبت کنید. کنترل HAL روی میزبان است، build ARM یا برد نیست. چهار target غیر WPF و WPF metadata شخص ثالث، build رسمی Windows نیستند. sender/parser در سورس از START اختیاری و capability نسخه‌دار استفاده می‌کنند و پیش‌فرض legacy است؛ [فرمان‌های C→parser→EnfDevice، legacy و mutation](../tools/AdcHandshakeProbe/README.md) را با یک snapshot و خروجی تازه اجرا کن. در battery همچنین رگرسیون handshake، parser، sender، Scope START، هشدار نرخ SPI و native LA اضافه شده است؛ legacy به‌علت نیاز به Git جداست. برای [LA بومی و SPI](NATIVE_LOGIC_SPI_R485_2026-11-02.md) راهنمای جدا وجود دارد. [cross-object محدود ARM و اندازهٔ ABI](../tools/AdcArmObjectProbe/README.md) قابل بازسازی است، اما Cube/GCC، RAM map، board، Windows و CPU/throughput هنوز نپذیرفته‌اند.

## بازسازی ادامهٔ v0.11 — integrity و رگرسیون جامع

جزئیات وابستگی، مبنای ثابت و حدود شواهد در [گزارش ادامه](INTEGRITY_CONTINUATION_2026-11-02.md) است. runner زیر در بخش بعد اکنون probeهای RAW، index، push، RLE، finite record، SPI seam، native و دو کنترل سیاست ZIP/API را نیز اجرا می‌کند. از snapshot ثابت، Core/Transport تازه و پوشهٔ خروجی تازه خارج از checkout استفاده کن. اگر از `--skip-static` استفاده شد، فقط بعد از پایان موفق `python3 -u tools/static_checks.py` روی همان snapshot و بررسی خروج هر دو، نتیجهٔ کامل اعلام شود. تغییر صرف اسناد پس از snapshot جدا گزارش شود.

برای کنترل‌های مستقل سریع: `python3 tools/ReportRegressionProbe/test_static_policy.py`، `python3 tools/MsoFreshCaptureProbe/test_census_roots.py`، `python3 tools/DebugsV011Audit/verify.py` و `python3 tools/DebugsV011Audit/test_verify.py`. نخستین اجرای جامع قدیمی به‌علت whitelist نسخهٔ ZIP و census دو API دچار ناسازگاری شد و ناقص ماند؛ فقط اجرای اصلاح‌شدهٔ پایان‌یافته را مبنا قرار بده. WPF reference ثالث metadata است، نه Windows/WPF؛ `Adc8BitDiagnostic` برای پنج aggregate هنوز عمداً خروج ۱ دارد.

## بازسازی بستهٔ R458–R476

در checkout یا snapshot ثابت، ابتدا با `git status -sb` شاخه و سورس را تأیید کن. همهٔ runnerها به خروجی تازه و خارج checkout نیاز دارند. اینها Windows/WPF، Framework واقعی یا برد نیستند؛ metadata WPF ثالث مستقل تأیید نشده و DLL مدل reader نباید منتشر شود. نسخهٔ پایهٔ ابزارها و hash منابع در بخش‌های بعدی این سند است.

```bash
R="$HOME/.cache/ocsfft-lab-tools"; D="$R/sdk/dotnet"; C="$R/sdk/sdk/3.1.102/Roslyn/bincore/csc.dll"
RT="$R/sdk/shared/Microsoft.NETCore.App/3.1.2"; REF="$R/refs/v4.7.2"; WREF="$R/unverified-wpf-refs"
export LD_LIBRARY_PATH="$R/openssl/lib${LD_LIBRARY_PATH:+:$LD_LIBRARY_PATH}" DOTNET_SYSTEM_GLOBALIZATION_INVARIANT=1
export PYTHONPATH="$HOME/.cache/ocsfft-pydeps${PYTHONPATH:+:$PYTHONPATH}" OPENBLAS_NUM_THREADS=1 OMP_NUM_THREADS=1
python3 tools/Round464Battery/run_linux.py --dotnet "$D" --csc "$C" --refs "$REF" --wpf-refs "$WREF" --runtime-dir "$RT" --out "$HOME/sessionwork/r476-recheck"
```

هر مرحله در `results.jsonl` و `logs/` ثبت و در نخستین خطا متوقف می‌شود؛ نتیجهٔ ناقص پاس نیست. گزینهٔ `--skip-static` فقط battery ناقص می‌دهد؛ برای اجرای موازی سریع، روی همان snapshot ثابت `python3 -u tools/static_checks.py` را جدا اجرا و خروج هر دو و manifest را بررسی کن. بدون static جداگانه آن را suite کامل ننام. `ScopeInvertProbe`، calibration و `ScopeTriggerLiveNoticeProbe` متدهای App را با stub اجرا می‌کنند؛ segmented و tail فقط WPF fake دارند. `ScopeInverseNumericProbe` مرجع Decimal مستقل و parity bit به bit برای مسیر معمول، `ScopedMatcherProbe` مدل مستقل و parity legacy، `SetupHoldIntegrityProbe` پیوستگی، `StftCustomWindowProbe` DFT مستقیم و `NativeEdgeSearchProbe` oracle ترتیبی دارند. `Round464MutationProbe` فقط mutant کامپایل‌شده با assertion نام‌دار را می‌پذیرد و hook کنترل‌شدهٔ پس از کپی را فقط در Core scratch قرار می‌دهد. `Round464StaticGuards/test_guards.py` برای حذف anchor و comment decoy کنترل منفی دارد. `ReportedSelfTestProbe --section 'Oscilloscope' --extra-class SetupHoldTests` case واقعی را جدا اجرا می‌کند تا Platform/SCPI نامرتبط را دور بزند؛ همهٔ آنها subset و reader مدل‌شده‌اند. `--master --timeout 120` فقط تلاش مدل‌شده است؛ timeout، پاس نیست. `tools/static_checks.py --help` نیز کل suite را اجرا می‌کند.

در `R457 final-v4` battery قبلی **49/49 و static 537/537** بود؛ R466 بدون static **63/63** است و static جداگانه هنگام ثبت نخست هنوز تأیید نشده بود؛ نتیجهٔ نهایی آن در [`R466`](DATA_INTEGRITY_SPI_SCOPE_R466_2026-11-02.md) است. نام مسیرهای `Round464*` تاریخی است و runner اکنون R467–R476 را نیز شامل می‌شود. `ScopeAutoTrimProbe`، `MsoFreshCaptureProbe`، Peeler/Math، provenance/render/file، SPI trigger-index و جهش‌های `Round476MutationProbe` به آن افزوده شده‌اند. جزئیات، شکست‌های اولیه، محدودیت‌ها و نتایج [`R476`](MSO_SCOPE_SPI_INTEGRITY_R476_2026-11-02.md) است؛ برای جهش‌ها Core را از همان ریشهٔ snapshot بساز. خطر epoch پنجرهٔ calibration، محدودیت trigger مسلح، سه وضعیت گزارش و باقی‌مانده در همان اسناد آمده است.

## بازسازی R449–R457 و battery ترتیبی

متدهای واقعی محصول با ورودی مصنوعی و reader مدل‌شده اجرا می‌شوند؛ WPF refs فقط metadata ثالث با ناشر تأییدنشده‌اند. ZIP گزارش با hash مشخص باید حاضر باشد. فقط snapshot ثابت را اجرا کن؛ فولدر خروجی باید تازه و خارج از checkout باشد. اسکریپت ابتدا Core و App مصنوعی را type-check و سپس probeهای جدید، regression قدیم، mutation، firmware host و static را **ترتیبی** اجرا می‌کند و در اولین شکست متوقف می‌شود. هر log و خروجی در `results.jsonl` ثبت می‌شود؛ شمارش مرحله را از همان فایل بخوان، نه از راند قبلی.

```bash
R="$HOME/.cache/ocsfft-lab-tools"; D="$R/sdk/dotnet"; C="$R/sdk/sdk/3.1.102/Roslyn/bincore/csc.dll"
RT="$R/sdk/shared/Microsoft.NETCore.App/3.1.2"; REF="$R/refs/v4.7.2"; WREF="$R/unverified-wpf-refs"
export LD_LIBRARY_PATH="$R/openssl/lib${LD_LIBRARY_PATH:+:$LD_LIBRARY_PATH}" DOTNET_SYSTEM_GLOBALIZATION_INVARIANT=1
export PYTHONPATH="$HOME/.cache/ocsfft-pydeps${PYTHONPATH:+:$PYTHONPATH}" OPENBLAS_NUM_THREADS=1 OMP_NUM_THREADS=1
python3 tools/Round457Battery/run_linux.py --dotnet "$D" --csc "$C" --refs "$REF" --wpf-refs "$WREF" --runtime-dir "$RT" --out "$HOME/sessionwork/r457-recheck"
```

جزئیات بردارها، اختلاف CAN-FD/Manchester، fixtureهای مستقل، diagnostic رفع‌نشدهٔ invert و محدودیت فایل قدیمی SPI در [`R457`](MEASUREMENT_DECODERS_SPI_R457_2026-11-02.md) ثبت‌اند. DLL مدل و WPF metadata را توزیع نکن. این روش Windows، board، انطباق استاندارد یا throughput فیزیکی نیست.

## بازسازی R442–R448 و battery ترتیبی

منابع و حدود نتیجه [`R448`](DIGITAL_SCOPE_DAC_R448_2026-11-02.md) است. این runner خروجی را فقط در فولدر **تازه و خارج از source tree** می‌گذارد، ۴۰ مرحله را پشت‌سرهم اجرا و برای هر مرحله log و exit در `results.jsonl` ثبت می‌کند؛ اولین شکست یا timeout را متوقف می‌کند. `static_checks.py --help` هم کل suite را اجرا می‌کند. پیش از اجرا، با روش manifest مسیر/نوع/mode/SHA256 پایین همین سند از tracked و untracked مجاز snapshot ثابت بگیر و اصل/کپی را پیش و پس مقایسه کن؛ اسناد پس از ثبت نتیجه ممکن است عمداً با snapshot تفاوت داشته باشند. فایل‌های build موقت ignored هستند و نباید commit شوند.

```bash
R="$HOME/.cache/ocsfft-lab-tools"; D="$R/sdk/dotnet"; C="$R/sdk/sdk/3.1.102/Roslyn/bincore/csc.dll"
RT="$R/sdk/shared/Microsoft.NETCore.App/3.1.2"; REF="$R/refs/v4.7.2"; WREF="$R/unverified-wpf-refs"
export LD_LIBRARY_PATH="$R/openssl/lib${LD_LIBRARY_PATH:+:$LD_LIBRARY_PATH}" DOTNET_SYSTEM_GLOBALIZATION_INVARIANT=1
export PYTHONPATH="$HOME/.cache/ocsfft-pydeps${PYTHONPATH:+:$PYTHONPATH}" OPENBLAS_NUM_THREADS=1 OMP_NUM_THREADS=1
python3 tools/Round448Battery/run_linux.py --dotnet "$D" --csc "$C" --refs "$REF" --wpf-refs "$WREF" --runtime-dir "$RT" --out "$HOME/sessionwork/r448-recheck"
```

خروجی buildهای ساختگی، مدل reader و DLLها را توزیع نکن. refs ثالث WPF تنها metadata و ناشرشان مستقلاً تأیید نشده است؛ این روش build واقعی Windows/ARM یا آزمایش برد نیست. oracle جداگانهٔ DAC با `tools/DacClockProbe/{exact_oracle.py,selection_oracle.py}` از `DacClock.dll` همان battery استفاده می‌کند؛ معیارها و خطاها داخل خود اسکریپت‌اند. ابزارها در cache و لاگ‌ها در sessionwork ممکن است بعد از بازسازی sandbox پاک شوند.

## بازسازی R441 و بازتولید گزارش Windows

گزارش **5032/42** تاریخی است؛ کاربر سپس Core **5092/0** گزارش کرد، با build/section/skip نامشخص. متن‌های پایین دربارهٔ 5055/1 نیز تاریخی‌اند. اجرای Linux در بهترین حالت مدل محدود reader و subset است. خروجی‌ها باید تازه و خارج checkout باشند؛ `--help` برای static کل suite را اجرا می‌کند. محیط و hash ابزارها در همین سند پایین‌اند؛ محتوای `~/.cache` و `~/sessionwork` ممکن است حذف شود.

```bash
set -eu
R="$HOME/.cache/ocsfft-lab-tools"; D="$R/sdk/dotnet"; C="$R/sdk/sdk/3.1.102/Roslyn/bincore/csc.dll"
RT="$R/sdk/shared/Microsoft.NETCore.App/3.1.2"; REF="$R/refs/v4.7.2"; WREF="$R/unverified-wpf-refs"
O="$HOME/sessionwork/r441-repro"; mkdir -p "$O"
export LD_LIBRARY_PATH="$R/openssl/lib${LD_LIBRARY_PATH:+:$LD_LIBRARY_PATH}" DOTNET_SYSTEM_GLOBALIZATION_INVARIANT=1
export PYTHONPATH="$HOME/.cache/ocsfft-pydeps${PYTHONPATH:+:$PYTHONPATH}" OPENBLAS_NUM_THREADS=1 OMP_NUM_THREADS=1
python3 tools/net472_compile_probe.py --dotnet "$D" --csc "$C" --refs "$REF" --out "$O/core"
python3 tools/AppSyntheticCompileProbe/run_linux.py --dotnet "$D" --csc "$C" --refs "$WREF" --core-dir "$O/core" --out "$O/app"
python3 tools/ReportedSelfTestProbe/run_linux.py --dotnet "$D" --csc "$C" --runtime-dir "$RT" --core-dir "$O/core" --out "$O/reported"
python3 tools/ReportedSelfTestProbe/run_linux.py --dotnet "$D" --csc "$C" --runtime-dir "$RT" --core-dir "$O/core" --out "$O/signal" --section 'Signal Lab'
python3 tools/SignalDurationProbe/run_linux.py --dotnet "$D" --csc "$C" --runtime-dir "$RT" --core-dir "$O/core" --out "$O/duration"
python3 tools/ScopeMarkerProbe/run_linux.py --dotnet "$D" --csc "$C" --runtime-dir "$RT" --out "$O/markers"
python3 tools/FileTriggerProbe/run_linux.py --dotnet "$D" --csc "$C" --runtime-dir "$RT" --core-dir "$O/core" --out "$O/file-trigger"
python3 tools/FileTriggerProbe/check_trigger_oracle.py --dotnet "$D" --assembly "$O/file-trigger/FileTrigger.dll"
python3 tools/SpiAuditProbe/run_linux.py --dotnet "$D" --csc "$C" --runtime-dir "$RT" --core-dir "$O/core" --out "$O/spi"
python3 tools/SpiAuditProbe/test_live_wiring.py
python3 tools/MeasurementStatsProbe/run_linux.py --dotnet "$D" --csc "$C" --refs "$REF" --core-dir "$O/core" --out "$O/stats"
python3 tools/MeasurementStatsProbe/run_hub_linux.py --dotnet "$D" --csc "$C" --runtime-dir "$RT" --core-dir "$O/core" --out "$O/hub"
python3 tools/MeasurementReferenceProbe/run_linux.py --dotnet "$D" --csc "$C" --runtime-dir "$RT" --core-dir "$O/core" --out "$O/reference"
python3 tools/Round441MutationProbe/run_linux.py --dotnet "$D" --csc "$C" --refs "$REF" --runtime-dir "$RT" --core-dir "$O/core" --out "$O/mutants"
python3 tools/verify_checkout.py
python3 tools/Round441StaticGuards/test_guards.py
# فقط پس از ثابت‌کردن snapshot، جدا و بدون اجرای سنگین هم‌زمان:
python3 tools/static_checks.py
```

برای بازتولید مبنای **396/42** یا certificate قدیمی، سورس Core را بدون تغییر checkout با `git archive d3b8ee232fbe3ab94413b81ffda4e101285cfc70 OcsFFT_Solution/src/OcsFFT.Core` یا `git archive d89effc4ca7e1c1c1b1a5f40f819125365a812d2 OcsFFT_Solution/src/OcsFFT.Core` در scratch استخراج و با Roslyn و refs `v4.7.2` مانند `tools/net472_compile_probe.py` کامپایل کن. اولی را به `ReportedSelfTestProbe --core-dir` بده؛ خروج **۱ با ۴۲ شکست** انتظار baseline است، نه پاس. برای legacy/current، دو فولدر Core تازه را به `tools/ReportedSelfTestProbe/run_certificate_compat.py --dotnet "$D" --csc "$C" --runtime-dir "$RT" --legacy-core-dir <legacy-core-dir> --core-dir "$O/core" --out "$O/certificate"` بده. فایل نمونه و DLL مدل صرفاً synthetic و خارج checkout است و نباید توزیع شود. تفاوت checksum notes و تغییر کوچک G12 به‌عمد به‌عنوان محدودیت دیده می‌شود، نه باگ رازداری/اصالت حل‌شده.

`git status`, `git cat-file -e <sha>^{commit}` و manifest byte/mode راه تشخیص snapshot هستند؛ دست‌کاری index با `reset/checkout` یا stage انبوه ممنوع است. Platform/SCPI قبلاً hang شد؛ نتیجهٔ پاس ندارد. `.440` static قدیمی **531/535** بود و اجرای دوم تا 57/0 متوقف شد؛ اینها پاس نهایی نیستند.

## آغاز هر سشن و محدودیت‌ها

1. ابتدا `docs/NEXT_AGENT_HANDOFF_2026-10-27.md`, `SESSION_LOG.md`, `TEST_QUEUE.md`, `MANUAL_TESTS.md`, `ROADMAP.md` و گزارش مرتبط را بخوان؛ اطلاعات قدیمی را با سورس/لاگ تطبیق بده. دستور تازهٔ کاربر مقدم است.
2. فقط شاخهٔ Arena تعیین‌شدهٔ **همان سشن** را با `git status -sb` کنترل کن؛ شاخهٔ فعلی `arena/bd917ae7-projech-ocsfft` است. به `main` دست نزن، شاخه نساز/عوض نکن و فقط شاخهٔ مجاز را push کن. `reset`, `checkout`, `git add -A` نزن. قبل از commit و push، diff هر فایل مرتبط را جدا ببین و فقط همان مسیرها را صریح stage کن.
3. کاربر درخواست کرده با «ادامه» ۵ تا ۱۰ راند مرتبط و با کیفیت جلو برود؛ آزمون هر مجموعه کوتاه، شماره‌دار و با انتظار روشن باشد. SPI، از جمله پرسرعت، مسیر فعال است؛ LA فعلی فقط Port H دارد، Port D/خطوط بدون اتصال خاموش و نرم‌افزار ۱۶ خط را حفظ کن. هیچ سیگنال یا ابزار مرجع خارجی فرض نکن.
4. لاگ `windows-unified.log` قبلی build net472 موفق و self-test **5055/1** با شکست STFT دارد و runner قبل fixture متوقف شده؛ مدل عددی Framework در R440 یک علت محتمل را پوشش می‌دهد، اما رفع در Windows هنوز تأیید نشده و کاربر تست معوق را کنار گذاشته است. نتیجهٔ جداگانهٔ net10 و skipها را با آن مخلوط نکن. فایل [`DEFERRED_UNIFIED_MSO_ZOOM_POWER_2026-10-30.md`](DEFERRED_UNIFIED_MSO_ZOOM_POWER_2026-10-30.md) برای فرصت بعدی است.
5. بیشتر چارت جدید در **ENF Chart Lab** با دادهٔ مصنوعی رشد می‌کند؛ از `.415` پاسخ Filter Designer، از `.429` recipe زمانی Signal Lab و از `.432` جدول خام Arb نیز فقط به previewهای اختیاری و مستقل وصل‌اند. SciChart موجود و نمودارهای فعلی باقی می‌مانند؛ هیچ جایگزینی یا حذفی را بدون دستور بعدی کاربر فرض نکن. سه گزارش ZIP اکنون دریافت و جداگانه تطبیق شده‌اند؛ [`REPORTS_REVIEW_2026-11-01.md`](REPORTS_REVIEW_2026-11-01.md). فقط چارت 3D رباتیک فعلاً معوق است؛ 3D غیررباتیک ادامه دارد.

## بازسازی بستهٔ جاری R282.435–440

خروجی‌های زیر تازه و خارج checkout باشند. این دستورها بر Linux و دادهٔ مصنوعی‌اند؛ `WREF` متادیتای ثالث با اصالت مستقل تأییدنشده است، نه WPF/Windows یا firmware. NumPy/SciPy را طبق بخش نصب این سند در `ocsfft-pydeps` نصب کن. مراحل سنگین را ترتیبی اجرا کن.

```bash
R="$HOME/.cache/ocsfft-lab-tools"; D="$R/sdk/dotnet"; C="$R/sdk/sdk/3.1.102/Roslyn/bincore/csc.dll"
RT="$R/sdk/shared/Microsoft.NETCore.App/3.1.2"; REF="$R/refs/v4.7.2"; WREF="$R/unverified-wpf-refs"
O="$HOME/sessionwork/r440-recheck"; mkdir -p "$O"
export LD_LIBRARY_PATH="$R/openssl/lib${LD_LIBRARY_PATH:+:$LD_LIBRARY_PATH}" DOTNET_SYSTEM_GLOBALIZATION_INVARIANT=1
export PYTHONPATH="$HOME/.cache/ocsfft-pydeps${PYTHONPATH:+:$PYTHONPATH}" OPENBLAS_NUM_THREADS=1 OMP_NUM_THREADS=1
python3 tools/net472_compile_probe.py --dotnet "$D" --csc "$C" --refs "$REF" --out "$O/core"
python3 tools/AppSyntheticCompileProbe/run_linux.py --dotnet "$D" --csc "$C" --refs "$WREF" --core-dir "$O/core" --out "$O/app"
python3 tools/SpiAuditProbe/run_linux.py --dotnet "$D" --csc "$C" --runtime-dir "$RT" --core-dir "$O/core" --out "$O/spi"
python3 tools/SpiTwinComparisonProbe/run_linux.py --dotnet "$D" --csc "$C" --runtime-dir "$RT" --core-dir "$O/core" --out "$O/spi-twin"
python3 tools/EncoderSafetyProbe/run_linux.py --dotnet "$D" --csc "$C" --refs "$REF" --out "$O/encoder" --ui --wpf-refs "$WREF"
python3 tools/GlitchPolarityProbe/run_linux.py --dotnet "$D" --csc "$C" --runtime-dir "$RT" --core-dir "$O/core" --out "$O/glitch"
python3 tools/GlitchPolarityProbe/run_builtin.py --dotnet "$D" --csc "$C" --refs "$REF" --core-dir "$O/core" --out "$O/glitch-builtin"
python3 tools/SetupHoldCaptureProbe/live_options_probe.py --dotnet "$D" --csc "$C" --refs "$REF" --core-dir "$O/core" --out "$O/options"
python3 tools/SetupHoldCaptureProbe/options_mutations.py --dotnet "$D" --csc "$C" --refs "$REF" --core-dir "$O/core" --out "$O/options-mutants"
python3 tools/MeasurementStatsProbe/run_linux.py --dotnet "$D" --csc "$C" --refs "$REF" --core-dir "$O/core" --out "$O/stats"
python3 tools/MeasurementStatsProbe/run_hub_linux.py --dotnet "$D" --csc "$C" --runtime-dir "$RT" --core-dir "$O/core" --out "$O/stats-hub"
python3 tools/MeasurementReferenceProbe/run_linux.py --dotnet "$D" --csc "$C" --runtime-dir "$RT" --core-dir "$O/core" --out "$O/reference"
python3 tools/MeasurementReferenceProbe/test_snapshot_guards.py
python3 tools/verify_checkout.py
python3 tools/FftJsonPrecisionProbe/run_linux.py --dotnet "$D" --csc "$C" --runtime-dir "$RT" --core-dir "$O/core" --out "$O/json"
python3 tools/FftIndependentProbe/run_linux.py --dotnet "$D" --csc "$C" --runtime-dir "$RT" --core "$O/core/Enf.OcsFFT.Core.dll" --out "$O/oracle"
python3 tools/NativeChartProbe/run_linux.py --dotnet "$D" --csc "$C" --runtime-dir "$RT" --out "$O/native"
python3 tools/NativeChartProbe/run_linux.py --dotnet "$D" --csc "$C" --runtime-dir "$RT" --out "$O/native-ui" --wpf-stubs
python3 tools/NativeChartProbe/compile_wpf.py --dotnet "$D" --csc "$C" --refs "$WREF" --out "$O/native-meta"
python3 tools/NativeChartProbe/mutation_probe.py --dotnet "$D" --csc "$C" --runtime-dir "$RT" --out "$O/native-mutants" --contains 'fft snapshot 440'
python3 tools/NativeChartProbe/test_fft_native_wiring.py
python3 tools/Round440MutationProbe/run_linux.py --dotnet "$D" --csc "$C" --refs "$REF" --runtime-dir "$RT" --core-dir "$O/core" --out "$O/mutants"
```

`SpiTwinComparisonProbe` از ZIP کاربر فقط دو سورس هش‌شده را در scratch استخراج می‌کند؛ ۱۱ assertion آن شامل موارد ناسازگار موردانتظار است، نه گواه parity. برای battery قبلی Setup/Hold/recorder/digital و دستور static، بخش `.434` پایین و [`R440`](SPI_TRIGGER_MEASUREMENT_FFT_R440_2026-11-01.md) را بخوان. `tools/static_checks.py --help` suite را اجرا می‌کند.

## آزمون‌های تازهٔ گزارش و START (R282.432)

[`tools/ReportRegressionProbe/README.md`](../tools/ReportRegressionProbe/README.md) فرمان‌های قابل‌بازتولید برای GF(2)، سیگنال، history، readout، encoder، fixture UI، metadata ثالث و START را با مسیر خروجی بیرون checkout دارد. چهار DLL محصول را پیش از START با encoder runner یا `tools/net472_compile_probe.py` بساز. حالت پیش‌فرض START عمداً exit 1 با دو شکست conservation است؛ `--expect-known-race` فقط وجود defect را تصدیق می‌کند، نه رفع آن. patch و کد اجرایی ZIP بدون بررسی و sandbox نباید در محصول کپی یا اجرا شوند. برای آزمون جامع، snapshot جداگانه با hash مسیر/نوع/mode/محتوا و exit code نگه دار؛ metadata ثالث WPF اثبات اصالت یا اجرای Windows نیست.

## روش کار مؤثر، نه یک آزمون جادویی

- تغییر کوچک را از قرارداد و سورس واقعی شروع کن؛ مسیر فایل، اتصال XAML/handler، قرارداد ورودی، وضعیت و مالکیت بافر و اثر جانبی روی داده را بررسی کن. موارد ناشناخته را فرض نکن. برای هر کد واقعی، آزمون boundary/خطا و یک مرجع مستقل بنویس؛ آزمایش happy path به‌تنهایی کافی نیست.
- **type-check واقعی پیش از تحویل:** `tools/net472_compile_probe.py` چهار target غیر-WPF را با Roslyn و referenceهای Framework کامپایل می‌کند. برای چارت جدید `tools/NativeChartProbe/compile_wpf.py` علاوه بر آن فایل‌های فهرست‌شدهٔ موتور WPF (در `R282.359` تعداد ۲۵ فایل؛ فهرست جاری را از خود runner بخوان)، فایل‌های پنجرهٔ فهرست‌شده در runner و `BuildInfo` را مستقیماً با metadata ‏`PresentationFramework`, `PresentationCore`, `WindowsBase` type-check می‌کند؛ fallback این سشن از کپی ثالث با اصالت مستقل تأییدنشده است. به‌خاطر نبود MSBuild/Windows در این محیط، نه XAML build کامل و نه اجرای WPF ادعا نمی‌شود. `docs/NET472_COMPILE_PROBE.md` محدودیت probe عمومی را شرح می‌دهد.
- **رفتار واقعی با fixture مصنوعی:** probe منطق، سورس تولیدی را مستقیم کامپایل می‌کند؛ تست clipping از الگوریتم مرجع متفاوت استفاده می‌کند. برای event/UI، کد پنجرهٔ واقعی با اشیای WPF ساختگی اجرا شده تا wiring، وضعیت و دکمه‌ها بررسی شوند، نه اینکه رندر WPF واقعی شبیه‌سازی‌شده تلقی شود.
- **آزمون کیفیت آزمون:** `mutation_probe.py` نسخه‌های معیوبِ موقتی می‌سازد، الزام می‌کند هر کدام کامپایل شوند و سپس assertion نام‌دار آنها را رد کند. guardهای ساختاری mutation جدا دارند. تستی که فقط موفق می‌شود اما تغییر خراب را نمی‌گیرد کافی نیست. جهش نامعتبر یا کامپایل‌نشده نباید «شناسایی رفتاری» حساب شود.
- **ابزارهای محافظ:** `python3 tools/static_checks.py` کل suite را اجرا می‌کند؛ `--help` نیز کل suite را اجرا می‌کند. `python3 tools/verify_checkout.py` فقط markerهای checkout را چک می‌کند، نه build. `tools/NativeChartProbe/check_integration.py` و `test_integration_guards.py` مرز چارت موازی، ترتیب/نشان LAB و حفظ SciChart را بررسی می‌کنند. برای suite کامل، snapshot کد/اسناد را در طول اجرا تغییر نده و چند اجرای سنگین هم‌زمان راه نینداز.
- BOM اولیهٔ `.cs` و `.xaml` باید دقیقاً یک `EF BB BF` باشد؛ `edit_file` می‌تواند BOM را حذف کند. BOM اسناد موجود و تاریخچهٔ `MANUAL_TESTS.md`/`SESSION_LOG.md` را نیز حفظ کن. در تغییر کد محصول، `BuildInfo.Id`, ابتدای `BuildInfo.Tag` و `OcsFFT.App.csproj` نسخهٔ برابر و جدید داشته باشند؛ این استمپ، شناسهٔ commit نیست.
- هنگام آزمایش allocation/سرعت، baseline و نسخهٔ جدید را با ورودی و محیط یکسان مقایسه و دامنهٔ benchmark را گزارش کن. دادهٔ نمودار صرفاً نسخهٔ نمایشی است؛ خلاصه‌سازی آن نباید دادهٔ acquisition یا measurement را کم یا gap را پنهان کند. هیچ checksum/telemetry، continuity فیزیکی یا sync را اثبات نمی‌کند.
- خروجی و وضعیت هر فرمان را واقعاً بخوان؛ اگر test skipped، ناقص یا شکست‌خورده است به‌صورت پاس کلی گزارش نکن. `libs/FFT_lib/build-ffta-dll-cmsis.bat` بعضی `*.obj`ها را حذف و DLLها را overwrite می‌کند؛ خودسرانه اجرا نشود. لاگ کاربر را overwrite نکن.

## روی Windows واقعی

در ریشهٔ checkout، با .NET SDK مناسب، Windows WPF workload و .NET Framework 4.7.2 Developer Pack، build واقعی solution را جداگانه اجرا کن:

```powershell
dotnet build OcsFFT_Solution\OcsFFT.sln -c Release
```

این کار الزاماً تست runtime یا UI نیست. آزمون‌های مصنوعی مستقل زیر به SDK دات‌نت ۱۰ نیاز دارند و برد نمی‌خواهند:

```powershell
dotnet run --project tools\NativeChartProbe -c Release
dotnet run --project tools\NativeChartWpfStubProbe -c Release
python tools\NativeChartProbe\check_integration.py
python tools\NativeChartProbe\test_integration_guards.py
```

دومی fake WPF است. برای سنجش واقعی گزینه، برنامهٔ ساخته‌شده باید روی Windows باز شود. تا نتیجهٔ آن ثبت نشده، آزمون بصری یا عدم باگ ادعا نکن. به درخواست کاربر، تست‌های تعلیق‌شدهٔ قبلی را خودکار تکرار نکن.

## ابزار نصب‌شده در sandbox این سشن

همه زیر `~/.cache/ocsfft-lab-tools` خارج از Git هستند و **ممکن است بین سشن‌ها از بین بروند**:

- بستهٔ npm `dotnet-sdk-3.1-linux-x64` نسخهٔ `3.1.1007` شامل SDK **3.1.102** و runtime **3.1.2**؛ Roslyn داخل آن **3.4.1-beta4-19614-01**. این SDK قدیمی و خارج از پشتیبانی صرفاً برای بررسی محلی است، نه برنامهٔ production یا هدف net10. SHA256 آرشیو: `7f1b1aa762c2763e5d45bbb0f6416a12c645dc99fb3bf88cea6953aef12b83e0`.
- سورس OpenSSL **1.1.1w** (نیاز runtime قدیمی در سیستم OpenSSL 3)، ساخته‌شده فقط در همان cache؛ SHA256 آرشیو: `2130e8c2fb3b79d1086186f78e59e8bc8d1a6aedf17ab3907f4cb9ae20918c41`. نسخهٔ 1.1.1 پشتیبانی امنیتی عادی ندارد؛ سیستم، برنامه یا مسیر production را با آن جایگزین نکن. `LD_LIBRARY_PATH` فقط برای فرمان‌های این probe تنظیم شود.
- مراجع Mono، commit `680013abda911528f6befca67eed5669d80c85d5`، فقط metadata غیر-WPF؛ SHA256 آرشیو دریافتی این سشن: `de321d6fd167ade26806d93ab99c0d44966767a0637cd86fa9c1b4ffce6c0422`. اینها runtime نیستند و `PresentationFramework`/`PresentationCore` ندارند.
- برای type-check WPF، به‌علت مسدودبودن `api.nuget.org`، یک **کپی ثالث و نه منبع رسمی قابل‌تأیید مستقل** از بستهٔ Microsoft `ReferenceAssemblies.net472` نسخهٔ `1.0.3` از GitHub blob `62f3be28447dbb6fa88bdae05ecda3b656a0d800` در مخزن `dredditoyouu/StilSoft` خوانده شد. SHA-512 فایل با checksum موجود در همان کپی برابر بود (`PvZKpFbtsxtJBi6hJyzt/iaK71qGdu9mNVpJT43+i1Wp23ym57YVuQI+BEnO/99K2pxPMEgYtz62n7yZFEgi2A==`)؛ این **اصالت ناشر را مستقل اثبات نمی‌کند**. فقط metadata برای compiler استفاده شد و DLLها اجرا یا commit نشدند. در محیط دارای دسترسی، developer pack رسمی یا بستهٔ رسمی و تأییدشدهٔ Microsoft/NuGet را ترجیح بده؛ به کپی ثالث به‌عنوان زنجیرهٔ تأمین قابل‌اعتماد اتکا نکن.
- Python سیستم **3.11.2** و GCC **12.2.0** بودند. در راند قبل `numpy==1.26.4` و `scipy==1.12.0` در cache جدا نصب شده بودند؛ در sandbox قبلی این مجموعه `numpy==1.24.4`, `scipy==1.10.1` و برای preview، `pillow==11.3.0` استفاده شدند. پس از بازسازی sandbox، فقط NumPy و SciPy با همان نسخه‌های اخیر در `~/.cache/ocsfft-pydeps` دوباره نصب شدند؛ Pillow و تصویر موقت جداگانه بازسازی نشده‌اند. ضروری‌بودن آنها را از خود تست بخوان و در صورت نیاز در پوشهٔ موقت نصب کن، نه در Git.

### بازسازی ابزار Linux در صورت نیاز

فقط در محیط مورداعتماد و خارج از checkout، و با شبکهٔ مجاز. اول hashهای ثبت‌شده را کنترل کن؛ تغییر بسته/نسخه را پنهان نکن:

```bash
set -euo pipefail
R="$HOME/.cache/ocsfft-lab-tools"
mkdir -p "$R/sdk" "$R/refs" "$R/openssl-src"
curl -fLsS 'https://registry.npmjs.org/dotnet-sdk-3.1-linux-x64/-/dotnet-sdk-3.1-linux-x64-3.1.1007.tgz' -o "$R/dotnet-sdk.tgz"
curl -fLsS 'https://codeload.github.com/mono/reference-assemblies/tar.gz/680013abda911528f6befca67eed5669d80c85d5' -o "$R/mono-refs.tgz"
curl -fLsS 'https://codeload.github.com/openssl/openssl/tar.gz/refs/tags/OpenSSL_1_1_1w' -o "$R/openssl.tgz"
printf '%s  %s\n' \
  7f1b1aa762c2763e5d45bbb0f6416a12c645dc99fb3bf88cea6953aef12b83e0 "$R/dotnet-sdk.tgz" \
  de321d6fd167ade26806d93ab99c0d44966767a0637cd86fa9c1b4ffce6c0422 "$R/mono-refs.tgz" \
  2130e8c2fb3b79d1086186f78e59e8bc8d1a6aedf17ab3907f4cb9ae20918c41 "$R/openssl.tgz" | sha256sum -c -
tar -xzf "$R/dotnet-sdk.tgz" -C "$R/sdk" --strip-components=1
tar -xzf "$R/mono-refs.tgz" -C "$R/refs" --strip-components=1 --wildcards '*/v4.7.2/*'
tar -xzf "$R/openssl.tgz" -C "$R/openssl-src" --strip-components=1
(cd "$R/openssl-src" && ./config --prefix="$R/openssl" --openssldir="$R/openssl/ssl" shared no-tests && make -j4 && make install_sw)
export LD_LIBRARY_PATH="$R/openssl/lib${LD_LIBRARY_PATH:+:$LD_LIBRARY_PATH}"
export DOTNET_SYSTEM_GLOBALIZATION_INVARIANT=1 DOTNET_CLI_TELEMETRY_OPTOUT=1 DOTNET_SKIP_FIRST_TIME_EXPERIENCE=1
```

از ریشهٔ مخزن، بدون نصب ابزار در Git:

```bash
D="$R/sdk/dotnet"
C="$R/sdk/sdk/3.1.102/Roslyn/bincore/csc.dll"
RT="$R/sdk/shared/Microsoft.NETCore.App/3.1.2"
python3 tools/net472_compile_probe.py --dotnet "$D" --csc "$C" --refs "$R/refs/v4.7.2" --out "$R/net472-probe"
python3 tools/NativeChartProbe/run_linux.py --dotnet "$D" --csc "$C" --runtime-dir "$RT" --out "$R/pure-probe"
python3 tools/NativeChartProbe/run_linux.py --dotnet "$D" --csc "$C" --runtime-dir "$RT" --out "$R/stub-probe" --wpf-stubs
python3 tools/NativeChartProbe/mutation_probe.py --dotnet "$D" --csc "$C" --runtime-dir "$RT" --out "$R/mutation-probe"
```

برای WPF type-check، `--refs` باید دایرکتوری Framework 4.7.2 **شامل** `PresentationFramework.dll`, `PresentationCore.dll`, `WindowsBase.dll`, `System.Xaml.dll` باشد؛ Mono به‌تنهایی کافی نیست. متغیر `NET472_WPF_REFS` را به مسیر پوشهٔ DLLهای بستهٔ رسمی و تأییدشده تنظیم کن:

```bash
: "${NET472_WPF_REFS:?Set this to your verified net472 reference folder first}"
python3 tools/NativeChartProbe/compile_wpf.py --dotnet "$D" --csc "$C" --refs "$NET472_WPF_REFS" --out "$R/wpf-probe"
```

اگر صرفاً می‌خواهی **دقیقاً fallback تأییدنشده به‌صورت مستقل در این سشن** را بازسازی کنی، با آگاهی از ریسک زنجیرهٔ تأمین می‌توانی فرمان زیر را اجرا کنی؛ نام پوشه عمداً `unverified` است. این فقط DLLهای metadata را استخراج می‌کند، نه کد اجراشدنی، و مقصد باید تازه/خالی باشد:

```bash
gh api repos/dredditoyouu/StilSoft/git/blobs/62f3be28447dbb6fa88bdae05ecda3b656a0d800 > "$R/ref-blob.json"
python3 - "$R" <<'PY_REFS'
import base64, hashlib, io, json, sys, zipfile
from pathlib import Path
r = Path(sys.argv[1])
blob = json.loads((r / 'ref-blob.json').read_text())
data = base64.b64decode(''.join(blob['content'].split()), validate=True)
git_hash = hashlib.sha1(b'blob ' + str(len(data)).encode() + b'\0' + data).hexdigest()
sha512 = base64.b64encode(hashlib.sha512(data).digest()).decode()
if len(data) != 20790130 or git_hash != '62f3be28447dbb6fa88bdae05ecda3b656a0d800' or sha512 != 'PvZKpFbtsxtJBi6hJyzt/iaK71qGdu9mNVpJT43+i1Wp23ym57YVuQI+BEnO/99K2pxPMEgYtz62n7yZFEgi2A==':
    raise SystemExit('reference-archive mismatch: do not use')
prefix = 'build/.NETFramework/v4.7.2/'
out = r / 'unverified-wpf-refs'
with zipfile.ZipFile(io.BytesIO(data)) as z:
    entries = [e for e in z.infolist() if e.filename.startswith(prefix)
               and e.filename.endswith('.dll') and '/' not in e.filename[len(prefix):]]
    if len(entries) != 133 or sum(e.file_size for e in entries) > 100_000_000:
        raise SystemExit('unexpected reference archive contents')
    out.mkdir(exist_ok=False)
    for e in entries:
        (out / e.filename[len(prefix):]).write_bytes(z.read(e))
print(out, '(metadata only; origin NOT independently authenticated)')
PY_REFS
NET472_WPF_REFS="$R/unverified-wpf-refs"
python3 tools/NativeChartProbe/compile_wpf.py --dotnet "$D" --csc "$C" --refs "$NET472_WPF_REFS" --out "$R/wpf-probe"
```

تطابق Git blob و SHA-512 کپی‌شده، کنترل خراب‌نشدن داده است، **اثبات اصالت Microsoft نیست**. پیش از توزیع/production از منبع رسمی استفاده کن. فایل JSON و referenceها در cache می‌مانند و وارد Git نمی‌شوند.

برای بازسازی وابستگی‌های Python و اجرای suite سراسری به‌تنهایی، در صورت نیاز:

```bash
python3 -m pip install --target "$HOME/.cache/ocsfft-pydeps" 'numpy==1.24.4' 'scipy==1.10.1'
mkdir -p "$HOME/sessionwork"
PYTHONPATH="$HOME/.cache/ocsfft-pydeps" OPENBLAS_NUM_THREADS=1 OMP_NUM_THREADS=1 \
  python3 -u tools/static_checks.py > "$HOME/sessionwork/static.log" 2>&1
# خروجی و exit status را بررسی کن؛ لاگ ممکن است طولانی باشد.
tail -30 "$HOME/sessionwork/static.log"
```

هر `--out` دایرکتوری scratch بیرون checkout باشد؛ ابزار فقط خروجی‌های نام‌بردهٔ خودش را جایگزین می‌کند. در این سشن آزمایش MSBuild پروژهٔ کپی‌شده روی Linux/SDK 3.1 با `NETSDK1107` شکست خورد؛ تلاش جانبی با SDK دسکتاپ صرفاً در کپی موقت نیز به `MSB4019` و نبود `Microsoft.WinFX.props` رسید. موفقیت Roslyn را build Windows جا نزن.

## نتیجهٔ نسخهٔ اولیه (تاریخی) و ادامه

در snapshot کد و اسناد پیش از ثبت این نتیجه، suite کامل static **532/532** پاس شد. probe منطق چارت **47/0** با oracle مستقل **10000/0**، fake-WPF **18/0**، mutation اجرایی **15/15**، guard ساختاری **15/15**، type-check WPF جدید با reference و چهار target غیر-WPF **310/15/4/1** موفق شدند. صحت ظاهری، latency و مصرف Windows/برد آزمایش نشده است. شرح قابلیت‌های موجود، محدودیت و اولویت‌های بعدی در [`CHART_LAB_PHASE1_2026-10-30.md`](CHART_LAB_PHASE1_2026-10-30.md) ثبت شده‌اند. هیچ تضمین «صفر باگ» یا سرعت نسبت به SciChart داده نمی‌شود.


## ادامهٔ تعامل Chart Lab — `R282.332`

دستورهای همان بخش بالا اکنون fixtureهای صریح clean/test، دکمه‌ها و click/drag/capture، pointer غیراندازه‌گیری و عنوان build را می‌سنجند. `run_linux.py --wpf-stubs`, پروژهٔ stub و `compile_wpf.py` فایل `BuildInfo.cs` واقعی را نیز با همان سورس Lab کامپایل می‌کنند؛ جهش‌ها در scratch ساخته می‌شوند و هرکدام باید کامپایل و سپس با assertion نام‌دار رد شوند. نتیجهٔ این snapshot: منطق **52/0**، clipping **10000/0**، fake-WPF **51/0**، جهش اجرایی **37/37** و guard ساختاری **22/22**؛ WPF metadata type-check موفق بود. اینها اجرای WPF/Windows یا دستگاه نیستند. بازخورد کاربر، علت‌های ثابت‌نشده و کارت کوتاه در [`CHART_LAB_INTERACTION_2026-10-30.md`](CHART_LAB_INTERACTION_2026-10-30.md) و [`MANUAL_TESTS.md`](MANUAL_TESTS.md) هستند.

اجرای کامل static روی snapshot پیش از ثبت این نتیجه **532/532** با exit صفر بود؛ fingerprint ‏2315 فایل پیش/پس یکسان و SHA256 لاگ `fbd04da5684bad1dcbfc233587fc358d12ba645b9c964ac84c50aec999417e1c` است. پس از آن فقط متن نتیجه به اسناد افزوده شد.

## چندسری Chart Lab — `R282.333`

همان فرمان‌های `run_linux.py` و `compile_wpf.py` اکنون `NativeChartDocument.cs` و `NativeDocumentProjection.cs` را هم به‌طور صریح کامپایل می‌کنند؛ پروژهٔ pure نیز دو فایل را لینک می‌کند و پروژهٔ stub فایل‌های Native را با glob می‌گیرد. پروب fake فرمان‌های رسم را برای تطبیق ردیف‌ها و رنگ‌ها ثبت می‌کند، ولی WPF واقعی را شبیه‌سازی نمی‌کند. نتیجهٔ فعلی: منطق **77/0** و clipping **10000/0**، fake-WPF **76/0**، جهش اجرایی **58/58** و structural **32/32**، type-check WPF با همان مرجع ثالث و غیر-WPF ‏**310/15/4/1** فایل؛ suite جامع **532/532** در snapshot پیش از ثبت نتیجه پاس شد؛ جزئیات در [`CHART_LAB_MULTISERIES_2026-10-31.md`](CHART_LAB_MULTISERIES_2026-10-31.md) است. مسیرها، بازسازی و ریسک اعتبار reference همان بخش‌های بالا هستند. اجرا در Windows هنوز جداگانه لازم است.


## آنالوگ پُرحجم Chart Lab — `R282.334`

`run_linux.py`, پروژهٔ pure و `compile_wpf.py` سه فایل `NativeDenseAnalog.cs`, `NativeDenseProjection.cs`, `NativeAxisTicks.cs` را نیز صریحاً کامپایل می‌کنند. تست‌های مستقل `DenseTests.cs` و `DenseUiTests.cs` به ترتیب به pure و fake-WPF وصل‌اند و `mutation_probe.py` آنها را در هر mutant کامپایل می‌کند. نتیجه: منطق **115/0**، oracle clipping **10000/0**، brute-force ‏**1200/0**، دقت محور **3000/0**، fake-WPF **97/0**، جهش **92/92** و guard ساختاری **42/42**؛ metadata WPF ثالث و چهار target غیر-WPF نیز type-check شدند. static جامع روی snapshot پیش از ثبت نتیجه **532/532** پاس شد. بازسازی ابزارها و هش‌های بالاتر هنوز معتبرند؛ هیچ‌یک Windows/WPF واقعی یا benchmark نیست. قرارداد، محدودیت‌ها و کارت در [`CHART_LAB_DENSE_ANALOG_2026-10-31.md`](CHART_LAB_DENSE_ANALOG_2026-10-31.md) هستند.

شمارش PASS/FAIL لاگ static باید ابتدای خط (`^\[PASS\]` و `^\[FAIL\]`) را بسنجد: عبارت `[FAIL]` می‌تواند داخل شرح یک PASS آمده باشد و جست‌وجوی substring شمارش غلط می‌دهد. `RESULT` و exit واقعی را نیز کنترل کن.

برای بازبینی بصری غیررسمی، با `FakeWpf.cs` یک برنامهٔ scratch بساز که `NativeChartSurface.SetDenseAnalog`، سپس `FakeRender(new DrawingContext())` را صدا بزند و `RectangleRecords`, `Lines`, `TextRecords` را به شکل‌های رنگی در Pillow تبدیل کند. نتیجهٔ `~/sessionwork/dense-visual/dense.png` موقتی است و واقعی‌بودن WPF، font، DPI، clipping یا layout را تأیید نمی‌کند؛ آن را benchmark یا test Windows حساب نکن.

در بازسازی workspace این نوبت، HEAD محلی ابتدا commit پایهٔ `7c5abd0` را نشان می‌داد، ولی شاخهٔ مجاز منتشرشده `b9ceda8` بود. پس از fetch همان شاخه، **تمام ۲۳۱۸ مسیر و blob و mode**، نبود staged و نبود فایل untracked اضافه مستقل مقایسه شد؛ همگی دقیقاً با `b9ceda8` برابر بودند. فقط سپس شاخص و ref شاخه بدون تغییر محتوای کاربر همگام شدند. این روش را روی دادهٔ متفاوت یا index staged تکرار نکن؛ اگر تطبیق کامل یا روش غیرمخرب روشن نیست، از کاربر بپرس. `reset`, `checkout`, `git add -A` و تغییر شاخه ممنوع‌اند.


### بازسازی و حدود گام gesture و cursor (`R282.335`)

فرمان‌های بخش بالا اکنون `NativeGestureMath.cs` و `NativeDigitalEdges.cs` را نیز صریحاً کامپایل می‌کنند. پروژهٔ pure آنها را لینک می‌کند و پروژهٔ fake-WPF با glob می‌گیرد. `GestureMathTests.cs`, `GestureUiTests.cs` و `CursorUiTests.cs` به runner Linux و mutation متصل‌اند؛ برای بازسازی از همان دستورهای `run_linux.py`, `compile_wpf.py` و `mutation_probe.py` استفاده کنید. static guard عدد 58/58 و wrapper متناظر در `tools/static_checks.py` دارد. منطق **141/0** با oracleهای ۵۰۰۰ anchor، ۵۰۰۰ lane و ۲۰۰۰ edge و clipping ‏۱۰۰۰۰؛ fake-WPF **140/0**، جهش قابل‌کامپایل **115/115** و guard **58/58**؛ type-check چهار target غیر-WPF ‏**310/15/4/1** فایل بود. `NativeNavigation.TryPanX/TryZoomX` و gesture دوبعدی به یک منطق محور با محدودهٔ fit گسترش‌یافته متصل‌اند؛ census مستقل پس از یکپارچه‌سازی **6/6** شد. metadata ثالث صرفاً type-check است و stand-in واقعی WPF، layout، DPI و clipping را ثابت نمی‌کند. هویت، حدود و ماتریس منابع در [`CHART_LAB_FEATURE_MATRIX_2026-10-31.md`](CHART_LAB_FEATURE_MATRIX_2026-10-31.md) است.

suite جامع نهایی `R282.335` روی snapshot ثابت ۲۳۳۰مسیره **532/532** با خروج صفر بود؛ SHA256 manifest پیش و پس `69562e7571755f5c6bc53cf7b02b7d760a781612cb1fcd973d3afb0680322262` و لاگ `34cfb2166cdc7d592a19a7bd0cfbea164a0935a8a6d6b26e51b48d219f3b6abc`؛ لاگ موقتی `~/sessionwork/gesture-shared-static-final.log` است. snapshot قبل از ثبت این نتیجه در اسناد است و کد/تست پس از آن تغییر نکرد. برای ارزیابی صرفاً ریاضی یکپارچه‌سازی، دو سورس موقت پیش/پس و `Parity.cs` در `~/sessionwork/gesture-parity/` با seed ‏`685392` و همان compiler/runtime اجرا شدند: ۱۷۷٬۰۰۰ عملیات، ۱۷۲٬۱۵۲ پذیرش، ۵۰۰ fit نامعتبر و SHA256 خروجی دودویی یکسان `83fa15f428e82eafc299d82f5de43d160cf13d787fe86ce3c0ed981d60a95eee`. این فایل‌های scratch خارج از Git و سورس پیش-refactor commit نشده‌اند؛ چنین تطابقی آزمون درستی مستقل، WPF یا parity با SciChart نیست. دستورهای پایدار بازسازی probeهای جاری بالاتر ثبت شده‌اند.


### بازسازی محور/نمایش/annotation (`R282.336`)

`run_linux.py` و پروژهٔ pure اکنون `NativeTimeTicks.cs`, `NativeAnnotations.cs`, `NativePoints.cs` و `DisplayFeatureTests.cs` را نیز کامپایل می‌کنند؛ runner fake و mutation شامل `DisplayUiTests.cs` هستند و `compile_wpf.py` چهارده سورس Native را صریحاً type-check می‌کند. همان دستورهای بالای سند، با همان ریسک reference ثالث، کاربرد دارند. نتیجهٔ فعلی: منطق **162/0** (clipping **10000/0**، ۵۰۰۰ محور زمان، ۳۰۰۰ region، ۲۰۰۰ نقطه و ۲۰۰۰ بازهٔ ULP)، fake-WPF **189/0**، mutation اجرایی **148/148** و guard **75/75**. آزمون هفت ULP قبل از اصلاح **160/1** بود. census مستقل **6/6**، checkout verification و type-check چهار target غیر-WPF ‏**310/15/4/1** نیز پاس شدند. مدل محاسبهٔ tick و gutter با تغییر viewport/DPI invalidate می‌شود؛ این صرفاً شواهد correctness/reuse است، نه benchmark. جزئیات [`CHART_LAB_DISPLAY_2026-10-31.md`](CHART_LAB_DISPLAY_2026-10-31.md). Windows/WPF واقعی و DPI هنوز جداگانه باید آزموده شوند.


suite جامع `R282.336` روی snapshot ثابت **۲۳۳۶ مسیر**، از جمله فایل‌های جدید untracked، با خروج صفر **532/532** بود. SHA256 فایل manifest پیش و پس `7a2ddce1d18b739737850e0fc72df04920c881be5ec53eb34ffd620c98d4f75f` و SHA256 لاگ `34cfb2166cdc7d592a19a7bd0cfbea164a0935a8a6d6b26e51b48d219f3b6abc` است؛ لاگ موقتی `~/sessionwork/display-static-final.log`. شمارش شامل فقط خطوط `^\[PASS\]`/`^\[FAIL\]` و `RESULT` نهایی است. snapshot پیش از ثبت همین نتیجه در اسناد گرفته شد؛ پس از آن تنها اسناد نتیجه و کارت دستی تغییر کردند، نه کد یا تست خودکار. manifestها در `~/sessionwork/display-static-{before,after}.json` موقت‌اند و ممکن است پاک شوند؛ برای بازسازی دوباره از فایل‌های tracked و untracked مجاز، mode و SHA256 محتوای هر مسیر را با ترتیب نام ثابت ثبت و پیش/پس مقایسه کن.

برای بازسازی manifest مشابه، از **ریشهٔ مخزن**، قبل و بعد از suite جداگانه با نام خروجی متفاوت اجرا و سپس `cmp` کن؛ فایل‌های ignored عمداً داخل آن نیستند:

```bash
mkdir -p "$HOME/sessionwork"
python3 - "$HOME/sessionwork/chart-manifest-before.json" <<'PYTHON'
import hashlib, json, os, stat, subprocess, sys
from pathlib import Path
paths = subprocess.check_output(["git", "ls-files", "-z", "--cached", "--others", "--exclude-standard"]).split(b"\0")
result = {}
for raw in paths:
    if not raw:
        continue
    name = os.fsdecode(raw)
    path = Path(name)
    info = path.lstat()
    if stat.S_ISREG(info.st_mode):
        h = hashlib.sha256()
        with path.open("rb") as stream:
            for chunk in iter(lambda: stream.read(1024 * 1024), b""):
                h.update(chunk)
        result[name] = {"mode": oct(stat.S_IMODE(info.st_mode)), "size": info.st_size, "sha256": h.hexdigest()}
    elif stat.S_ISLNK(info.st_mode):
        result[name] = {"mode": "symlink", "target": os.readlink(path)}
    else:
        raise SystemExit("unexpected path kind: " + name)
Path(sys.argv[1]).write_text(json.dumps(result, sort_keys=True, indent=1, ensure_ascii=False) + "\n")
PYTHON
sha256sum "$HOME/sessionwork/chart-manifest-before.json"
# بعد از suite فرمان Python را با chart-manifest-after.json تکرار کن:
cmp "$HOME/sessionwork/chart-manifest-before.json" "$HOME/sessionwork/chart-manifest-after.json"
```


## ادامهٔ XY آزمایشی — `R282.337` تا `R282.341`

دستورهای بخش Linux بالا `NativeXy.cs` و تمام آزمون‌های XY مرتبط را با سورس تولیدی کامپایل می‌کنند؛ runner و mutation، فهرست صریح فایل‌ها دارند، پس با افزودن فایل آزمون هر دو فهرست را نیز بررسی کن. `mutation_probe.py --contains 'xy aspect'` فقط ۱۰ جهش scale را اجرا می‌کند؛ حذف فیلتر **همهٔ ۱۹۵** مورد را می‌سنجد. هر mutant باید compile شود و assertion نام‌دار آن را بگیرد. محافظ ساختاری `test_integration_guards.py` در این snapshot **110/110** و integration PASS بود؛ اینها رفتار یا WPF واقعی نیستند.

نتیجهٔ نهایی مجموعه: pure **194/0**، fake-WPF **250/0**، oracleهای مستقل XY ‏**10000 clipping / 5000 انتخاب / 500 شبکهٔ density / 20000 layout، همگی صفر mismatch**؛ آزمون تجمیع trail در **500 view / 2500 projection / صفر mismatch** با همان projection تک‌frame مقایسه شد، نه با یک الگوریتم clipping مستقل. mutation کامل **195/195** با SHA256 لاگ `6e687d65f4aa9dd5a3c14611d02fbbdfb8358f64d2eb378e8fe45158d6c05bff`. WPF metadata ثالث type-check و چهار target غیر-WPF **310/15/4/1** type-check شدند؛ census **6/6** و verify checkout PASS. اینها build/اجرای واقعی Windows/WPF یا آزمون برد نیستند.

static جامع روی snapshot ثابت کد و اسناد **پیش از ثبت نتیجه** با exit صفر **532/532** و هیچ FAIL اجرا شد؛ fingerprint پیش/پس برای **2347 مسیر** یکسان بود. SHA256 manifest `24cf62e19f22f43c70465c9ac8929baffc91a47c66908adcd17adbe8dd0e8dfc` و SHA256 لاگ `34cfb2166cdc7d592a19a7bd0cfbea164a0935a8a6d6b26e51b48d219f3b6abc`. پس از آن فقط اسناد این مجموعه به‌روز شدند؛ مستندات و کارت [`CHART_LAB_XY_2026-10-31.md`](CHART_LAB_XY_2026-10-31.md)، [`MANUAL_TESTS.md`](MANUAL_TESTS.md).


## ادامهٔ persistence مصنوعی — `R282.342` تا `R282.346`

`NativePersistence.cs` در runner pure، WPF metadata و پروژهٔ pure صریحاً لینک است. `PersistenceTests.cs` همراه پنج فایل `Persistence*UiTests.cs` در `run_linux.py` و `mutation_probe.py` ثبت شده‌اند؛ پروژهٔ fake-WPF سورس‌ها را با glob برمی‌دارد. با افزودن فایل آزمون، هر دو فهرست صریح runner/mutation و پروژهٔ pure را بررسی کن. همان فرمان‌های ابتدای سند به‌کار می‌روند؛ مثلاً اضافه‌کردن `--contains 'persistence 346'` به فرمان mutation فقط **۱۱** جهش overlay را اجرا می‌کند، حذف فیلتر **۲۴۸** مورد کل چارت را اجرا می‌کند. برای compile شدن و assertion نام‌دار هر mutant، خروجی کامل/exit را چک کن. اجرای نخست کامل پس از افزودن fixture به یک anchor قدیمی تکراری خورد؛ چهار anchor قدیمی با context اختصاصی اصلاح شد. اجرای **248/248** اولیه قبل از جداکردن declaration ثابت‌ها بود. پس از جداکردن، کل mutation دوباره روی snapshot ثابت **248/248** با exit صفر پاس شد: fingerprint ‏۲۳۵۶ مسیر `f5cfc681b872708cf8d2971e9eb4a1bb2749a81a775e59b2777dc4d3aa0ef924` و SHA256 لاگ `45a095dc4518f8690cfb297040d2d6a21d334e3a55c9c5de9c8ccc5fd4458a06`. لاگ scratch موقت است و ممکن است پاک شود.

منطق نهایی **212/0**، fake-WPF **314/0**، oracle سلول **10000/0** و ۳۰۰ شبکه/overlay با صفر اختلاف؛ guard **146/146** و integration و WPF metadata ثالث فقط type-check. نوع ساعت تزریق‌شده صرفاً test fake است، نه Dispatcher واقعی. یک اجرای مقدماتی static با **263 PASS و یک FAIL** برای BOM متوقف شد؛ BOM فایل جدید اضافه و `check_bom()` جداگانه پاس شد. اجرای مقدماتی دوم پس از **27 PASS و صفر FAIL** برای اصلاح شمارش قدیمی wrapper عمداً متوقف شد. اجرای کامل بعدی **529/532** به false positive در تشخیص `Rows` از declaration چندمتغیره رسید؛ declarationهای `Columns` و `Rows` با همان مقدارها جدا شدند و guard مستقل هر دو و شمارش wrapper **146/146** شد. mirror عضو **28/28** و هر سه check شکست‌خورده پس از اصلاح هدفمند PASS شدند. بازآزمایی جامع پس از اصلاح با exit صفر، **532 PASS / 0 FAIL** و `RESULT: all 532 checks passed` تمام شد. fingerprint پیش/پس شامل ۲۳۵۶ مسیر tracked/untracked، mode و SHA256 محتوا، `348b6a726ab2e47a8d411a3f235a0d1aef8343a0d84ce1fa92bca4788f0b752f` و SHA256 لاگ `34cfb2166cdc7d592a19a7bd0cfbea164a0935a8a6d6b26e51b48d219f3b6abc` بود. snapshot پیش از ثبت این نتیجه در اسناد بود و پس از آن فقط اسناد نتیجه تغییر کردند؛ فایل‌های scratch موقتی‌اند. هیچ‌یک build/اجرای Windows/WPF، برد، measurement یا benchmark نیست. سند قرارداد و کارت در [`CHART_LAB_PERSISTENCE_2026-10-31.md`](CHART_LAB_PERSISTENCE_2026-10-31.md) و [`MANUAL_TESTS.md`](MANUAL_TESTS.md).


## Editor مصنوعی Chart Lab — `R282.347` تا `R282.351`

`NativeEditor.cs` در runner pure و `compile_wpf.py` به‌طور صریح وارد می‌شود؛ `EditorTests.cs` فقط به runner pure و mutation وصل است، نه type-check metadata WPF. `EditorUiTests.cs`, `EditorDrawUiTests.cs`, `EditorHistoryUiTests.cs`, `EditorTransformUiTests.cs` و `EditorBaselineUiTests.cs` در فهرست‌های explicit دو runner لینوکس و mutation، و از طریق glob در پروژهٔ fake-WPF وارد می‌شوند. برای راند آخر `--contains 'editor 351'` فقط ۲۲ mutant هدفمند را اجرا می‌کند؛ بدون فیلتر در snapshot آن راند همهٔ **351** جهش آن زمان اجرا می‌شدند. قبل از اجرای کامل، uniqueness تک‌تک anchorها را چک کن؛ هر mutant باید کامپایل و با assertion نام‌دار رد شود. guard ساختاری آن snapshot برابر **170/170** بود و wrapper ثابت `tools/static_checks.py` باید با تعداد جاری هماهنگ بماند. راه نصب، SHA و محدودیت metadata WPF ثالث همان بخش‌های قبلی است.

خروجی مجموعهٔ تاریخی Editor، منطق **251/0**، fake-WPF **408/0**، oracle baseline **3500/0**، mutation هدفمند **22/22**، mutation کامل **351/351** و guard **170/170** است؛ static نخست **531/532** بود: `mirror_r282w` فقط سورس و تست‌های درون `OcsFFT_Solution` را می‌شمرد و دو getter صرفاً آزمایشی `EditorSnapshot` و `EditorPreviewVisible` را با وجود استفادهٔ واقعی در fake-WPF ندیده بود. شاهد استثنا به نام و مسیر دقیق همان عضوها محدود است، لینک فایل به runner، فراخوانی تست از `Main` و خواندن عضو در بدنهٔ آن را لازم می‌داند و مصرف محصول را ادعا نمی‌کند. `python3 tools/NativeChartProbe/test_r282w_chart_witnesses.py` با **12/12** شامل حالت بدون لینک/فراخوانی و ارجاع فقط در comment/string بررسی می‌کند. بازآزمایی مقدماتی پس از **201 PASS / 1 FAIL** عمداً متوقف شد: اجرای همان census به timeout ثابت 300 ثانیه خورد، نه تفاوت کد محصول. شرط‌های شمارش صفر/غیرصفر enum و property بدون تغییر حوزهٔ جست‌وجو short-circuit شدند؛ `python3 tools/NativeChartProbe/test_r282w_census_equivalence.py` برابری با قانون قبلی را روی fixture هدفمند و **200 fixture تصادفی** بررسی می‌کند (**2/2**). mirror هدفمند **7/7** و wrapper هدفمند PASS شدند؛ بازآزمایی جامع با exit صفر، **532 PASS / 0 FAIL** و `RESULT: all 532 checks passed` روی snapshot ثابت تمام شد. fingerprint پیش/پس برای ۲۳۶۶ مسیر `aba0a678bc6da03cc6638949ebb36135a930f79d7c0bb26e93a8024a9daf7aa1` و SHA256 لاگ `34cfb2166cdc7d592a19a7bd0cfbea164a0935a8a6d6b26e51b48d219f3b6abc` بود. snapshot پیش از ثبت همین نتیجه در اسناد بود؛ پس از آزمون فقط اسناد تغییر کردند. لاگ scratch موقتی است. SHA256 لاگ اجرای متوقف‌شده `5c154f0e8df1e565d2baf707bb3a61f8b680bd1683a53d0ac4bdb7b1cf1dbab1` و fingerprint آن پیش/پس یکسان بود. SHA256 لاگ نخست static `9919c48fdf4e7080d652b6e21c41a9f28bfc6794cdc749263b6ebe17f7e8cdda` و fingerprint پیش/پس یکسان بود. اولین اجرای کامل پس از ۵۱ جهش به mutant مرزی undo خالی رسید که پیش از چاپ assertion به `IndexOutOfRangeException` می‌رسید؛ شرط `CanUndo` و `CanRedo` به ابتدای assertion منتقل شد. راند 349 جداگانه **22/22** و سپس همهٔ **351/351** با exit صفر پاس شدند. SHA256 لاگ موقت اجرای کامل `68cf81ec2772b2eaffc4a321387ffe3ad0e17367e88cb45cab3af148cc0d3643` است. اینها اجرای واقعی Windows/WPF، layout/DPI، تجهیزات، measurement یا benchmark نیستند. قرارداد، موارد باقی‌مانده و کارت همان مجموعه در [`CHART_LAB_EDITOR_2026-10-31.md`](CHART_LAB_EDITOR_2026-10-31.md) و [`MANUAL_TESTS.md`](MANUAL_TESTS.md).


## طیف، protocol، heatmap/slice و 3D — `R282.352` تا `R282.359`

فهرست فایل‌های جدید و تست‌ها به `run_linux.py`, `mutation_probe.py`, `compile_wpf.py` و دو پروژهٔ probe وصل است؛ `--contains 'slice 358'` فقط موارد آن راند را اجرا می‌کند و بدون فیلتر تمام جهش‌های جاری اجرا می‌شوند. شواهد و قرارداد در [`CHART_LAB_SPECTRUM_PROTOCOL_3D_2026-10-31.md`](CHART_LAB_SPECTRUM_PROTOCOL_3D_2026-10-31.md) و کارت کوتاه در [`MANUAL_TESTS.md`](MANUAL_TESTS.md) هستند. pure **311/0**، fake-WPF **500/0**، integration، WPF metadata ثالث و guard **206/206** پاس‌اند؛ اینها Windows/WPF واقعی یا benchmark نیستند.

در `.359`، پس از کشف نبود BOM در هشت فایل و توقف عمدی mutation جامع ناتمام، ابتدا هشت فایل با یک BOM اصلاح شدند و `check_bom()` صفر مشکل داد؛ guard سریع Lab غیبت BOM، دوبل، garbled و BOM میانی را با شش مورد منفی بررسی می‌کند. پس از افزودن structural mutants، marker شمارش سخت‌کدشدهٔ `check_native_chart_lab_guards` در `tools/static_checks.py` نیز باید با خروجی runner برابر بماند؛ در همان snapshot مقدار آن `206/206` بود و wrapper جداگانه پاس شد؛ مقدار جاری را از نتیجهٔ جدید پایین بخوان. اجرای دوم mutation پس از **۱۷۷** مورد برای اصلاح چهار anchor قدیمی عمداً متوقف شد؛ چهار مورد جداگانه **1/1** کامپایل و با assertion رد شدند و preflight هر **۴۵۶** anchor را یکتا یافت. ادامهٔ ۲۷۹ مورد با exit صفر کامل شد؛ با ۱۷۷ مورد گرفتار پیش از توقف، در مجموع **456/456** موردِ یکتا در دو اجرا پوشش یافتند، نه یک CLI پیوسته. در مراحل بعد پیش از اجرای طولانی، همین wrapper، `check_bom()` و فهرست explicit کامپایل را هدفمند بررسی کن. برای همهٔ anchorهای mutation نیز پیش از اجرای طولانی دستور زیر را بزن؛ خروجی صفر خطا لازم است، اما خود این چک جای compile و assertion جهش‌ها نیست. static جامع پیش از اصلاح guard با exit یک **531/532** بود؛ علت ۲۰۰ تشخیص کاذب برای `Math.Floor/Ceiling` بود. پس از معافیت محدود receiver، `python3 tools/test_r162a_math_receiver.py` برابر **25/25** و guard واقعی هدفمند PASS شد؛ اجرای جامع در آن snapshot معلق بود و نتیجهٔ جدید پایین ثبت شده است. هیچ اجرای ناقص به‌تنهایی پاس محسوب نمی‌شود.

```bash
python3 - <<'PYTHON'
import importlib.util
spec = importlib.util.spec_from_file_location('chart_mutation', 'tools/NativeChartProbe/mutation_probe.py')
module = importlib.util.module_from_spec(spec); spec.loader.exec_module(module)
failed = [(name, path.read_text(encoding='utf-8-sig').count(old))
          for name, _, path, old, _ in module.CASES
          if path.read_text(encoding='utf-8-sig').count(old) != 1]
print('mutation anchors:', len(module.CASES), 'cases;', len(failed), 'invalid')
for item in failed: print(item)
if failed: raise SystemExit(1)
PYTHON
```

ثبت بازسازی‌پذیر mutation این مجموعه: سورس محصول و تست‌ها ثابت بودند؛ فقط چهار entry پس از prefix در `mutation_probe.py` اصلاح شدند. لاگ ۱۷۷ مورد و سورس قبلی از `fb08c29` با AST prefix تطبیق داده شد و fingerprint پیشین ۸۵مسیره `56e0c91e41df416d33a395fccb9a33eb8037defc543aac61c0c66b2fa90f2440` با جایگزینی محتوای همان harness بازسازی شد. fingerprint بخش دوم پیش/پس `90750b84c7a3a3c4421bdee0dfd07be16a33a6d9455a4e7449204a2ca9bd7d3c` است؛ همهٔ ۴۵۶ نام به‌ترتیب و بدون تکرار در دو لاگ بررسی شدند. SHA256 لاگ نخست `f15ad8bd74d3cdb48652b5498871935a4fa07fd9f48d19dad323c348beb066cc` و لاگ دوم `1bf0ec6ff75b2ed30d88c3a22c87a683cd386577176087f59f841d357e8adde2`، لاگ چهار مورد هدفمند `672040c0993891922eab9fb414de131ae6a06f6c4d05be2a048bded02c5625a8` است. ابزار audit و لاگ‌ها در `~/sessionwork/spectral/` خارج Git و موقت‌اند؛ برای بازتولید ساده‌تر، دستور کامل `mutation_probe.py` در بخش Linux را روی snapshot ثابت یک‌باره اجرا کن. پس از بازآزمایی، pure **311/0**، fake-WPF **500/0**، guard **206/206**، integration و metadata ثالث پاس بودند.


## پنج راند FFT/STFT و UART تا mesh — `R282.360` تا `R282.364`

منابع `ChartLabAnalysis.cs` و `ChartLabProtocol.cs` از Core واقعی FFT/STFT و `ProtocolEncoderEngine`/`UartDecoder` فقط روی fixture مصنوعی استفاده می‌کنند؛ فایل‌های جدید probe باید در `run_linux.py`, `mutation_probe.py`, پروژهٔ pure و fake-WPF و type-check metadata مطابق فهرست هر runner ثبت شوند. فرمان‌های Linux ابتدای سند همچنان معتبرند؛ برای هر گروه به `mutation_probe.py` فیلتر `--contains 'fft 360'`, `stft 361`, `uart 362`, `uart 363`, `mesh 364` بده و exit و assertion نام‌دار را ببین. در snapshot آن زمان، بدون فیلتر همهٔ **523** جهش همان زمان اجرا می‌شدند؛ preflight یکتایی به‌تنهایی اجرای آن‌ها نیست. سه گروه جهش انتخابی قدیمی و FFT/STFT فعلی با مجموع **75/75** جداگانه پاس شدند و هدفمند پنج راند در مجموع **67/67**. pure **376/0**، fake-WPF **539/0** و guard **235/235**، integration و metadata ثالث PASS. metadata ثالث صرفاً type-check است و اجرای Windows/WPF نیست.

برای بازآزمودن R162a، `python3 tools/test_r162a_math_receiver.py` باید **54/54** شود. lexer interpolation و owner در partial را تا محدودهٔ تست‌شده می‌شناسد، اما binder کامل و raw string C# 11 نیست. برای mirror عضو، `python3 tools/mirrors/mirror_r167_member_exists.py` در آن snapshot **28/28** بود (شمارش جاری پایین)؛ مدل قدیمی عضو هنوز declarationهای initializer چندمتغیره را کامل نمی‌خواند، برای همین ثابت‌های `NativeHeatmap.MaxColumns/MaxRows` با همان مقدار جدا شده‌اند و دو مورد guard جدا دارند. در اجرای static بی‌dependencyها چهار شکست dependency و در اجرای بعد سه شکست این mirror دیده شد؛ هیچ‌کدام پاس نیستند.

static جامع روی snapshot پیش از ثبت اسناد با تنظیم `PYTHONPATH="$HOME/.cache/ocsfft-pydeps" OPENBLAS_NUM_THREADS=1 OMP_NUM_THREADS=1`، Python/NumPy/SciPy **3.11.2/1.24.4/1.10.1** و exit صفر **533/533** بود. قبل و بعد، manifest **2402** مسیر یکسان با SHA-256 `e4077833eb75076169f81221acc1a0f15761ab16a2db793689bc534d40b1c564` و log SHA-256 `b2fc32f24e542a220e3580656e5f7d7388d8cdc90119d26129dd4232901a4bad` ثبت شد. شواهد scratch موقت‌اند. Windows/DPI/برد، اتصال واقعی و benchmark همچنان بازند؛ هیچ چارت SciChart حذف یا جایگزین نشده است.

## هفت راند خوانایی UART، STFT صفحه‌ای و 3D — `R282.365` تا `R282.371`

نسخهٔ سورس پیش از ثبت اسناد `e443ab7` (`R282.371`/`0.1.371`) بود. `verify_checkout.py` با exit صفر و verdict CURRENT؛ pure **390/0**، fake-WPF **588/0**، guard **255/255**، integration PASS و type-check سه assembly ‏WPF با metadata ثالث و چهار target غیر-WPF پاس بودند. metadata ثالث همان منبع **تأییدنشدهٔ مستقل** بخش نصب است؛ کامپایل جزئی metadata، build/MSBuild یا اجرای Windows نیست. fixtureها مصنوعی‌اند؛ دادهٔ برد، acquisition، measurement، calibration، performance و parity محصول اثبات نشده‌اند.

راندهای `.365`–`.370` به‌ترتیب نوارهای protocol، رنگ 3D، کپی bounded صفحهٔ STFT، پیمایش fixture، پالت/محدوده و فیلتر detail را اضافه کردند. `.371` پس از بازآزمایی ناموفق محافظ‌ها، بدون تغییر قواعد ورودی، پارس عددی را مستقیم کرد و سه getter صرفاً تستی scale را حذف کرد؛ fake-WPF اکنون حفظ هندسه، رنگ و label پس از رد ورودی را بر اساس فرمان‌های رسم می‌سنجد. سه fixture دربارهٔ اعشار culture جاری/invariant و رشتهٔ نامعتبر و شش mutant آن افزوده شدند. جزئیات مدل، gap، سقف‌ها و کارت در [`CHART_LAB_SPECTRUM_PROTOCOL_3D_2026-10-31.md`](CHART_LAB_SPECTRUM_PROTOCOL_3D_2026-10-31.md) و [`MANUAL_TESTS.md`](MANUAL_TESTS.md) هستند.

بررسی R167 ابتدا روی درخت `.370` برابر **26/28** شد، چون enum ترکیبی را از روی اسم RHS می‌خواند. مدل `tools/cs_member_model.py` فقط lhs initializer را به‌عنوان عضو ثبت می‌کند؛ دو fixture مثبت/منفی در mirror افزوده شدند و **30/30** شد؛ محدودیت declaration چندمتغیره و semantic binding کامل همچنان پابرجاست. wrapperهای R167 و guard Lab در `tools/static_checks.py` با شمارش جدید **30/30** و **255/255** هماهنگ شده‌اند. static اولیه روی `6c7323d` پس از **201 PASS / 2 FAIL** عمداً ناتمام متوقف شد: R271a پارامتر `out` را با local همنامِ متد دیگر خلط می‌کرد و R282w سه getter تستی را گزارش کرده بود. پس از تغییر، R271a جداگانه PASS و mirror R282w **7/7** شد. این اجرای ناقص پاس نیست؛ اجرای جامع نهایی پایین آمده است.

با متغیرهای `R`, `D`, `C`, `RT` و environment بخش نصب Linux همین playbook، بازآزمایی دقیق mutationهای جاری (نه همهٔ mutationها) به این صورت است:

```bash
for ROUND in 365 366 367 368 369 370 371; do
  python3 -u tools/NativeChartProbe/mutation_probe.py --dotnet "$D" --csc "$C" \
    --runtime-dir "$RT" --out "$R/mutation-probe" --contains " $ROUND "
done
for NAME in 'uart 363 decoder seam dropped' 'mesh 364 gap becomes floor' \
  'stft 361 time grid unchecked' 'slice 358 unknown painted as bars' \
  'heatmap 355 palette fixed' 'protocol 356 category filter ignored'; do
  python3 -u tools/NativeChartProbe/mutation_probe.py --dotnet "$D" --csc "$C" \
    --runtime-dir "$RT" --out "$R/mutation-probe" --contains "$NAME"
done
python3 tools/mirrors/mirror_r167_member_exists.py  # 30/30
python3 tools/test_r162a_math_receiver.py            # 54/54
python3 tools/NativeChartProbe/test_integration_guards.py # 255/255
```

در snapshot بالا، هفت گروه **65/65** و شش regression قدیمی **6/6** در ۱۳ اجرای مجزا با کامپایل و assertion نام‌دار گرفتار شدند. همهٔ **588** anchor یکتا فقط preflight شدند؛ این، اجرای همهٔ ۵۸۸ جهش نیست. fingerprint **2402** فایل tracked در آغاز و پایان هر دو اجرای regression و static ثابت `e1a513ba560d91df8fc0bbba94e8d2f499c063ed7af66436097e98526d451afb` بود. فقط پس از اتمام آزمون‌ها اسنادِ تحویل تغییر کردند. `git status --porcelain` قبل و بعد خالی بود. لاگ‌های scratch ممکن است در سشن بعد نباشند؛ SHA256 لاگ regression `c2f90d301a38063dba309cf05538f8dbc005208df457f6b04cd547ab3f9cacab` و لاگ static `0ac08c0953bce0a3db23a050b6466e3078e312f23b07e078cf354f7fc15dc6cb`، نتیجهٔ static `533/533` با exit صفر است.

برای بازسازی fingerprint، روی checkout پاک (`git status --porcelain` خالی) از root اجرا کن؛ این روش فقط trackedها را می‌شمارد و mode اجرایی/لینک را نیز وارد hash می‌کند:

```bash
python3 - <<'PYTHON'
import hashlib, os, stat, subprocess
from pathlib import Path
root = Path.cwd().resolve()
paths = subprocess.check_output(['git', 'ls-files', '-z'], cwd=root).split(b'\0')
h = hashlib.sha256(); count = 0
for path in sorted(p for p in paths if p):
    full = os.path.join(os.fsencode(root), path)
    st = os.lstat(full)
    if stat.S_ISLNK(st.st_mode):
        kind = b'link'; content = os.readlink(full)
    elif stat.S_ISREG(st.st_mode):
        kind = b'exec' if st.st_mode & 0o111 else b'file'
        with open(full, 'rb') as f: content = f.read()
    else:
        raise RuntimeError('unexpected tracked file type: ' + os.fsdecode(path))
    h.update(path + b'\0' + kind + b'\0' + str(len(content)).encode() + b'\0'
             + hashlib.sha256(content).digest())
    count += 1
print('TRACKED TREE: %d files SHA256 %s' % (count, h.hexdigest()))
PYTHON
```


## هفت راند مرز پروتکل، cursor، جهت 3D و پنجره FFT — `R282.372` تا `R282.378`

snapshot کد `afadd7b` (`R282.378` / `0.1.378`) پیش از ثبت اسناد: pure **408/0**، fake-WPF **639/0**، guard **290/290**، integration و type-check WPF با metadata ثالث PASS. منطق پروتکل، ۱۰۰۰ lookup تصادفی bit boundary و هندسهٔ جهت 3D در ۲۰۰۰ زاویه بررسی شدند. پنجره‌های FFT با DFT مستقیم complex و amplitude روی ۶۵ bin مقایسه شدند. اینها Windows/MSBuild/WPF واقعی، calibration، برد، معیار سرعت یا برابری SciChart نیستند.

جهش‌ها در پنج اجرای جداگانه و روی snapshot ثابت: `--contains ' 37'` شامل راندهای 370–378 **85/85**؛ `protocol 365` **5/5**، `fft 360` **10/10**، `mesh 366` **8/8** و `protocol 356` **19/19**؛ جمع **127/127** با compile و assertion نام‌دار. سهم راندهای 372–378 برابر **2, 8, 14, 7, 15, 14, 7** یعنی **67**؛ ۶۰ مورد دیگر regression انتخابی‌اند. preflight جداگانه **655/655 anchor یکتا** را می‌بیند، نه نتایج همهٔ جهش‌ها. fingerprint محتوای فایل‌های tracked پیش/پس regression یکسان بود: `b583fa18e86e74548c3ff4f4b705b5a0b4c39912b50df2e4dcab95362e8c09e3`؛ این fingerprint mode فایل را پوشش نمی‌دهد. فرمان همان اجرا `git ls-files -z | xargs -0 sha256sum | sha256sum` بود (۲۴۰۲ فایل tracked).

در راند ۳۷۸ نخستین mutation تا چهار مورد پیش رفت و سپس به anchor غیرمنحصربه‌فرد ضریب Hamming رسید: target اشتباهاً `FftEngine.cs` بود و به مسیر صریح `WindowFunctions.cs` اصلاح شد. اجرای بعدی FlatTop را نگرفت، زیرا علامت ضریب در fixture دوتنی همدوس ممکن بود قدرمطلق bin را تغییر ندهد؛ oracle مستقل برای بخش‌های حقیقی/موهومی افزوده شد، سپس هر هفت جهش با assertion نام‌دار گرفتار شدند. این اجراهای ناقص پاس کلی شمرده نمی‌شوند.

برای بازتولید از بخش نصب Linux بالا و در scratch خارج از Git (موتانت‌ها محصول را دست‌کاری نمی‌کنند):

```bash
set -euo pipefail
R="$HOME/.cache/ocsfft-lab-tools"
export LD_LIBRARY_PATH="$R/openssl/lib" DOTNET_SYSTEM_GLOBALIZATION_INVARIANT=1
D="$R/sdk/dotnet"; C="$R/sdk/sdk/3.1.102/Roslyn/bincore/csc.dll"
RT="$R/sdk/shared/Microsoft.NETCore.App/3.1.2"; O="$HOME/sessionwork/chart-regression"
python3 tools/NativeChartProbe/run_linux.py --dotnet "$D" --csc "$C" --runtime-dir "$RT" --out "$O/pure"
python3 tools/NativeChartProbe/run_linux.py --dotnet "$D" --csc "$C" --runtime-dir "$RT" --out "$O/stub" --wpf-stubs
python3 tools/NativeChartProbe/compile_wpf.py --dotnet "$D" --csc "$C" --refs "$R/unverified-wpf-refs" --out "$O/wpf"
python3 tools/NativeChartProbe/check_integration.py
python3 tools/NativeChartProbe/test_integration_guards.py
for selector in ' 37' 'protocol 365' 'fft 360' 'mesh 366' 'protocol 356'; do
  python3 -u tools/NativeChartProbe/mutation_probe.py --dotnet "$D" --csc "$C" --runtime-dir "$RT" --out "$O/mutation" --contains "$selector"
done
```

`--refs` بالا صرفاً کپی metadata ثالث با اصالت مستقل تأییدنشده است؛ ترجیح واقعی developer pack رسمی Microsoft است. دستورات preflight anchor و static جامع با وابستگی‌ها و fingerprint قابل‌بازتولید در بخش‌های بالاتر آمده‌اند. mirror عضو **30/30**، `R162a` **54/54** و `R282w` **7/7**؛ static جامع **533/533** با خروج صفر روی snapshot ثابت پیش از ثبت نتیجه. چهار target غیر-WPF با مراجع Mono به‌ترتیب ۳۱۰/۱۵/۴/۱ فایل فقط type-check شدند، نه اجرا؛ `verify_checkout.py` نیز CURRENT بود. fingerprint محتوای ۲۴۰۲ مسیر tracked پیش/پس static برابر `b29a5330daf6af32d93907e5bf8ef3ce704022933e09c27bfe221ee1e98978fd` و SHA-256 لاگ `b2fc32f24e542a220e3580656e5f7d7388d8cdc90119d26129dd4232901a4bad` بود. پس از آن فقط نتیجه و یک توضیح ظاهری کارت در همین اسناد ثبت شد؛ لاگ‌های scratch زیر `~/sessionwork/chart378/{final,repository}` موقت‌اند. کارت فقط مجموعهٔ جاری در [`MANUAL_TESTS.md`](MANUAL_TESTS.md) و قرارداد در [`CHART_LAB_SPECTRUM_PROTOCOL_3D_2026-10-31.md`](CHART_LAB_SPECTRUM_PROTOCOL_3D_2026-10-31.md) هستند.


## هفت راند `R282.379` تا `R282.385` — بازسازی و شواهد

snapshot کد `e57ad20` تمیز بود؛ آزمون‌ها قبل از ثبت همین اسناد و به‌صورت سری اجرا شدند، نه با چند suite سنگین هم‌زمان. دستورهای pure/fake و metadata در بخش بالا هستند. هفت اجرای mutation با همان `D`, `C`, `RT` و out موقت و `--contains` به‌ترتیب `'i2c 379'`, `'i2c 380'`, `'protocol 381'`, `'stft 382'`, `'mesh 383'`, `'protocol 384'`, `'protocol 385'` تعداد **6/6، 10/10، 15/15، 8/8، 12/12، 16/16، 13/13** را با خروج صفر گزارش کردند؛ مجموع **80/80** است. قبل از آن **735** anchor یکتا preflight شدند، اما این preflight اجرای همهٔ جهش‌ها نیست. جهش‌های سازگار با تغییر anchorهای قدیمی جداگانه با فیلتر cycle **14/14**، bit **15/15**، marker **15/15**، I²C decoder **10/10** و UART decoder **14/14** بازآزمایی شدند.

منطق نهایی **455/0**، fake-WPF **692/0**، integration و **350/350** guard ساختاری PASS؛ type-check سه هدف WPF فقط از metadata ثالث با اصالت مستقل تأییدنشده استفاده کرد. چهار target غیر-WPF از metadata Mono **310/15/4/1 فایل** type-check شدند، نه اجرا. `verify_checkout.py` گزارش CURRENT داد؛ `mirror_r167_member_exists.py` **30/30**، `test_r162a_math_receiver.py` **54/54**، `mirror_r282w.py` **7/7** و `static_checks.py` با `PYTHONPATH="$HOME/.cache/ocsfft-pydeps"`, `OPENBLAS_NUM_THREADS=1`, `OMP_NUM_THREADS=1` با خروج صفر **533/533** بودند. SHA256 لاگ static `b2fc32f24e542a220e3580656e5f7d7388d8cdc90119d26129dd4232901a4bad` است. fingerprint محتوای trackedها پیش/پس برابر `4a797ed5c21d6a0d7be80fe4d18f3a7cae237a939f1ebf1ddf6962fb560b1cf1` بود؛ دستور:

```bash
git ls-files -z | xargs -0 sha256sum | sha256sum
```

این hash mode فایل را پوشش نمی‌دهد. پس از آن فقط اسناد نتیجه و کارت به‌روز شدند؛ ۳۴ guard وابسته به اسناد به‌علاوهٔ بررسی یکتایی کارت و نام دکمه‌ها **35/35** پاس شدند (`~/sessionwork/chart385/doc_checks.py` و `doc-checks.log` موقت‌اند). لاگ و runner موقت در `~/sessionwork/chart385/final/` ممکن است از بین بروند. مستندات اصلی در [`CHART_LAB_SPECTRUM_PROTOCOL_3D_2026-10-31.md`](CHART_LAB_SPECTRUM_PROTOCOL_3D_2026-10-31.md) و کارت واحد [`MANUAL_TESTS.md`](MANUAL_TESTS.md) است. `2026-11-01` زمان محلی تهران است و هنگام اجرا UTC هنوز `2026-10-31` بود؛ بازنویسی تاریخچه انجام نشده. هیچ‌یک اجرای واقعی Windows/WPF/DPI یا آزمون برد و اندازه‌گیری نیست.


## پنج راند `R282.386` تا `R282.390` — بازسازی و شواهد

کد نهایی `0cd441f` پیش از ثبت اسناد با همان SDK 3.1.102، OpenSSL محلی، metadata Mono و WPF ثالثِ با اصالت مستقل تأییدنشده بررسی شد. دستورهای build/probe بالای سند معتبرند؛ `--refs "$R/unverified-wpf-refs"` فقط type-check سه target WPF است، نه اجرای Windows/MSBuild. pure **481/0**، fake-WPF **745/0**، integration و guard **384/384**، metadata WPF و چهار target غیر-WPF PASS؛ `verify_checkout.py` فقط CURRENT بودن markerها را می‌سنجد. همهٔ نتایج غیرسخت‌افزاری و بدون اثبات UI واقعی‌اند.

پنج فیلتر `--contains 'protocol 386'`, `'protocol 387'`, `'protocol 388'`, `'fft 389'`, `'3d 390'` به‌ترتیب **11/11، 14/14، 12/12، 10/10 و 12/12**؛ فیلتر `'build 390'` **1/1**. regressionهای `'protocol 374'`, `'protocol 376'`, `'protocol 381'`, `'protocol 384'`, `'mesh 383'`, `'fft 360'` و سه فیلتر `'left click unexpectedly zooms'`, `'right click unexpectedly zooms'`, `'pointer stale after navigation'` به‌ترتیب **14/14، 15/15، 15/15، 16/16، 12/12، 10/10 و سه 1/1**؛ جمع regression **85/85** است. هر mutant کامپایل و توسط assertion نام‌دار رد شد. **795** anchor با شمار وقوع ۱ preflight شدند، نه اجرای کامل همهٔ جهش‌ها. اجراها سری بودند. oracle Kaiser ‏27 bin بالای −70 dB و oracle mesh ‏1200 شبکهٔ تصادفی دارند.

شناسهٔ `BuildInfo.Id` در پنج commit میانی سهواً `.385` مانده بود؛ `0cd441f` آن را `.390` کرد، fast integration برابر بودن Id و نخستین token ‏Tag و نسخهٔ App را بررسی می‌کند و چهار mutant ساختاری و یک mutant رفتاری آن را پوشش می‌دهند. در هر راند بعد، **هر سه** را هم‌زمان افزایش بده و `check_integration.py`, `test_integration_guards.py`, `check_native_chart_lab_guards()` و build identity parity را پیش از commit اجرا کن؛ wrapper جامع در `tools/static_checks.py` شمار دقیق guard را پین می‌کند و باید هم‌زمان با افزودن fixture به‌روزرسانی شود. آزمون pure/fake قبلی به‌تنهایی درست‌بودن شناسه را ثابت نمی‌کرد. تاریخچه بازنویسی نشد. نسبت‌دادن timezone تهران به کاربر در گزارش قبلی مستند نبود؛ زمان این اجرا `2026-11-01 UTC` ثبت شد.

mirror عضو **30/30**، `R162a` **54/54** و `R282w` **7/7**؛ static جامع بر snapshot ثابت پیش از ثبت اسناد **533/533** با خروج صفر؛ fingerprint محتوای trackedها پیش/پس `0b7e51a4362e44a4ca1e2f636f4bb692ddd991209a4cb1b2dc04791c2fafa518` و SHA256 لاگ `b2fc32f24e542a220e3580656e5f7d7388d8cdc90119d26129dd4232901a4bad`. فرمان fingerprint همان `git ls-files -z | xargs -0 sha256sum | sha256sum` است و mode را پوشش نمی‌دهد. پس از ویرایش اسناد، ۳۴ guard وابسته به مستندات و کنترل یکتایی کارت، مرحله‌ها، نام دکمه‌ها و مسیرهای Windows در مجموع **35/35** پاس شدند (`~/sessionwork/chart386/doc-checks-390.py` موقتی است). لاگ‌ها و ابزار نصب‌شده زیر `~/sessionwork/chart386/` و `~/.cache/ocsfft-lab-tools/` موقتی‌اند. کارت واحد [`MANUAL_TESTS.md`](MANUAL_TESTS.md)؛ جزئیات قرارداد [`CHART_LAB_SPECTRUM_PROTOCOL_3D_2026-10-31.md`](CHART_LAB_SPECTRUM_PROTOCOL_3D_2026-10-31.md).


## پنج راند `R282.391` تا `R282.395` — بازسازی و شواهد

کد `9ae8c6d` پیش از ثبت اسناد با همان SDK 3.1.102، OpenSSL محلی، metadata Mono و WPF ثالثِ با اصالت مستقل تأییدنشده بررسی شد. دستورهای بخش Linux معتبرند؛ `--refs "$R/unverified-wpf-refs"` فقط WPF metadata type-check است، نه MSBuild یا اجرای Windows. pure **503/0**، fake-WPF **782/0**، integration و guard **409/409**، metadata WPF و چهار target غیر-WPF PASS. `verify_checkout.py` فقط CURRENT بودن markerها را می‌سنجد، نه build.

پنج فیلتر `--contains 'protocol 391'`, `'protocol 392'`, `'protocol 393'`, `'stft 394'`, `'mesh 395'` به‌ترتیب **9/9، 10/10، 8/8، 8/8 و 9/9** یعنی **44/44** جهش قابل‌کامپایل و ردشده با assertion نام‌دار بودند. regressionهای انتخابی در همان snapshot: `protocol 374` **14/14**، `protocol 376` **15/15**، `protocol 381` **15/15**، `protocol 384` **16/16**، `protocol 386` **11/11**، `protocol 387` **14/14**، `protocol 388` **12/12**، `fft 389` **10/10**، `3d 390` **12/12**، `mesh 383` **12/12**، `fft 360` **10/10**، `build 390` **1/1**؛ جمع **142/142**. همه سری اجرا شدند؛ **839** anchor فقط برای یکتایی preflight شدند و اجرای همهٔ آنها ادعا نمی‌شود. oracleها شامل ۲۰۰۰ bit-fit، ۱۸۰ snapshot فریم، ۵۰۰۰ marker projection، DFT انتخابی STFT و ۱۲۰۰ شبکهٔ نقطه‌ای است.

پیش‌بررسی `.391` و `.392` چند anchor قدیمی را به‌علت اشتراک متن پیدا کرد؛ شرط‌های هم‌ارز متمایز و دوباره بررسی شدند. mutant `.393` ابتدا با index خارج از محدوده crash کرد و پس از محافظ به assertion نام‌دار رسید؛ تست `.394` ابتدا روی بُعد غلط از آرایه بیرون رفت و پس از شرط بُعد دوباره کامل اجرا شد. این اجراهای نخست پاس شمرده نشدند. هر سه شناسهٔ `BuildInfo.Id`، نخستین token ‏Tag و نسخهٔ App در هر راند هماهنگ شدند.

mirror عضو **30/30**، `R162a` **54/54** و `R282w` **7/7**؛ static جامع روی snapshot کد/اسناد ثابت پیش از ثبت این نتیجه **533/533** با خروج صفر؛ fingerprint محتوای trackedها پیش/پس `f6ccab06fe44b73f9c5778bdf541649878106531948e96da8708b46634a584ad`، SHA256 لاگ `b2fc32f24e542a220e3580656e5f7d7388d8cdc90119d26129dd4232901a4bad`. فرمان fingerprint `git ls-files -z | xargs -0 sha256sum | sha256sum` است و mode را پوشش نمی‌دهد. لاگ‌ها و ابزار در `~/sessionwork/chart391/` و `~/.cache/ocsfft-lab-tools/` موقتی‌اند. پس از این suite فقط اسناد این مجموعه به‌روز شدند؛ ۳۴ guard وابسته به اسناد و کنترل مستقل کارت، مرحله‌ها، دکمه‌ها، مسیرها و BOM در مجموع **35/35** پاس شدند (`~/sessionwork/chart391/doc-checks-395.py` موقتی است). کارت واحد [`MANUAL_TESTS.md`](MANUAL_TESTS.md). Windows/DPI، ورودی واقعی و ownership/provenance، measurement و benchmark بازند؛ gap یا telemetry اثبات capture بی‌نقص نیست.


## پنج راند `R282.396` تا `R282.400` — بازسازی و شواهد

کد `6cc148f` پیش از ثبت اسناد با SDK 3.1.102، OpenSSL محلی، metadata Mono و WPF ثالثِ با اصالت مستقل تأییدنشده بررسی شد. فرمان‌های Linux بالای سند معتبرند؛ `--refs "$R/unverified-wpf-refs"` فقط type-check است، نه MSBuild یا اجرای Windows. pure **526/0**، fake-WPF **834/0**، integration و guard **436/436**، metadata WPF و چهار target غیر-WPF PASS. `verify_checkout.py` فقط CURRENT بودن markerها را می‌سنجد.

پنج فیلتر `--contains 'protocol 396'`, `'protocol 397'`, `'398'`, `'heat 399'`, `'mesh 400'` به‌ترتیب **9/9، 10/10، 12/12، 11/11 و 10/10** یعنی **52/52** جهش قابل‌کامپایل و ردشده با assertion نام‌دار؛ regressionهای انتخابی همان snapshot: `protocol 386` **11/11**، `protocol 392` **10/10**، `protocol 393` **8/8**، `fft 360` **10/10**، `stft 394` **8/8**، `stft 368` **12/12**، `heatmap 355` **15/15**، `mesh 357` **20/20**، `mesh 395` **9/9**، `3d 390` **12/12**، `left click unexpectedly zooms` **1/1**، `right click unexpectedly zooms` **1/1**، `pointer stale after navigation` **1/1**، `build 390` **1/1**؛ جمع **119/119**. اجراها سری بودند؛ **891** anchor صرفاً برای یکتایی preflight شدند، نه اجرای همهٔ جهش‌ها. oracleها شامل ۵۰۰۰ تقاطع frame، ۳۷۵۰ hit frame، ۱۵۰۰ بازهٔ طیف، ۳۰۰۰ تقاطع سلول و ۱۵۰۰ hit 3D است.

جهت بازسازی، پس از نصب ابزار بخش Linux، `D="$R/sdk/dotnet"`, `C="$R/sdk/sdk/3.1.102/Roslyn/bincore/csc.dll"`, `RT="$R/sdk/shared/Microsoft.NETCore.App/3.1.2"` و scratch خارج از Git را تنظیم کن و `tools/NativeChartProbe/run_linux.py` را یک‌بار pure و یک‌بار `--wpf-stubs` اجرا کن. سپس `check_integration.py`, `test_integration_guards.py`, `compile_wpf.py` را اجرا و mutation را برای هر فیلتر بالا با `--dotnet "$D" --csc "$C" --runtime-dir "$RT" --out "$O/mutation" --contains "$filter"` جدا اجرا کن. WPF refs ثالث فقط metadata است. `PYTHONPATH="$HOME/.cache/ocsfft-pydeps"`, `OPENBLAS_NUM_THREADS=1`, `OMP_NUM_THREADS=1` برای `python3 tools/static_checks.py`؛ خروج و شمار کامل را ببین.

`.397` mutant seam ابتدا با assertion گرفتار نشد؛ fixture فریم معلوم پس از seam و rebind مستقیم افزوده شدند و mutantهای غیرقابل‌کامپایل به mutantهای واقعی اصلاح شدند. `.398` دو guard قدیمیِ مشترک با نام‌های متمایز اصلاح شدند و پیام جست‌وجوی نامعلوم به آخرین نمای جست‌وجوشده محدود شد. `.399` نام `DrawingContext.Lines` و ستون‌های 21–22 واقعی fixture تصحیح شدند. `.400` محاسبهٔ transform رندر و hit مشترک و `using` تست تکمیل شد. اجراهای ناقص پاس شمرده نشدند.

mirror عضو **30/30**، `R162a` **54/54** و `R282w` **7/7**؛ static جامع روی snapshot کد/اسناد ثابت پیش از ثبت این نتیجه **533/533** با خروج صفر؛ fingerprint محتوای trackedها پیش/پس `6afd7c001ba91c4847037c0b0ebb7a60d518af6cae00830917bc6221e2c58f4f`، SHA256 لاگ `b2fc32f24e542a220e3580656e5f7d7388d8cdc90119d26129dd4232901a4bad`. فرمان fingerprint `git ls-files -z | xargs -0 sha256sum | sha256sum` است و mode را پوشش نمی‌دهد. لاگ‌ها و ابزار `~/sessionwork/chart396/` و `~/.cache/ocsfft-lab-tools/` موقتی‌اند. پس از suite فقط اسناد به‌روز شدند؛ ۳۴ guard وابسته به اسناد و کنترل جداگانهٔ کارت، مرحله‌ها، دکمه‌ها، مختصات fixture، مسیرها و BOM در مجموع **35/35** پاس شدند (`~/sessionwork/chart396/doc-checks-400.py` موقتی است). کارت واحد [`MANUAL_TESTS.md`](MANUAL_TESTS.md). Windows/DPI، ورودی واقعی و ownership/provenance، measurement و benchmark بازند؛ telemetry/gap اثبات capture بی‌نقص نیست.


## پنج راند `R282.401` تا `R282.405` — بازسازی و شواهد

کد `d5574ae` پیش از ثبت اسناد با SDK 3.1.102، OpenSSL محلی، metadata Mono و WPF ثالثِ با اصالت مستقل تأییدنشده بررسی شد. فرمان‌های Linux بالای سند معتبرند؛ `--refs "$R/unverified-wpf-refs"` فقط type-check است، نه MSBuild یا اجرای Windows. pure **554/0**، fake-WPF **876/0**، integration و guard **462/462**، metadata WPF و چهار target غیر-WPF PASS. `verify_checkout.py` فقط CURRENT بودن markerها را می‌سنجد.

پنج فیلتر `--contains 'uart 401'`, `'i2c 402'`, `'group 403'`, `'focus 404'`, `'mesh 405'` به‌ترتیب **11/11، 13/13، 11/11، 13/13 و 12/12** یعنی **60/60** جهش قابل‌کامپایل و ردشده با assertion نام‌دار؛ regressionهای انتخابی همان snapshot: `uart 363` **14/14**، `i2c 380` **10/10**، `protocol 386` **11/11**، `protocol 387` **14/14**، `protocol 392` **10/10**، `protocol 393` **8/8**، `protocol 396` **9/9**، `protocol 397` **10/10**، `398` **12/12**، `heat 399` **11/11**، `fft 360` **10/10**، `stft 394` **8/8**، `stft 368` **12/12**، `heatmap 355` **15/15**، `mesh 395` **9/9**، `mesh 400` **10/10**، `mesh 357` **20/20**، `3d 390` **12/12**، `left click unexpectedly zooms` **1/1**، `right click unexpectedly zooms` **1/1**، `pointer stale after navigation` **1/1**، `build 390` **1/1**؛ جمع **209/209**. اجراها سری بودند؛ **951** anchor صرفاً برای یکتایی preflight شدند، نه اجرای همهٔ جهش‌ها. oracleها شامل ۱۱۵۲۰ تطبیق group، ۲۵۰۰ fit سلول، ۱۵۰۰ center bin و ۱۸۰۰۰ همسایهٔ 3D است.

جهت بازسازی، پس از نصب ابزار بخش Linux، `D="$R/sdk/dotnet"`, `C="$R/sdk/sdk/3.1.102/Roslyn/bincore/csc.dll"`, `RT="$R/sdk/shared/Microsoft.NETCore.App/3.1.2"` و scratch خارج از Git را تنظیم کن و `tools/NativeChartProbe/run_linux.py` را یک‌بار pure و یک‌بار `--wpf-stubs` اجرا کن. سپس `check_integration.py`, `test_integration_guards.py`, `compile_wpf.py` را اجرا و mutation را برای هر فیلتر بالا با `--dotnet "$D" --csc "$C" --runtime-dir "$RT" --out "$O/mutation" --contains "$filter"` جدا اجرا کن. WPF refs ثالث فقط metadata است. `PYTHONPATH="$HOME/.cache/ocsfft-pydeps"`, `OPENBLAS_NUM_THREADS=1`, `OMP_NUM_THREADS=1` برای `python3 tools/static_checks.py`؛ خروج و شمار کامل را ببین.

`.401` runner آرگومان positional می‌خواست و anchor helper قدیمی پس از `internal` شدن اصلاح شد؛ `.402` trailing space پاک و `.403` scope guard اصلاح شد. در `.404` اجرای اولیه **548/1** نشان داد roundoff در edge یک ULP clipping می‌کند؛ clamp و آزمون مرز اضافه شدند. mutant invalid-row ابتدا exception داشت و wrapper `RefusesCellFit` آن را به assertion صریح تبدیل کرد؛ فقط بازآزمون نهایی **13/13** پاس است. کارت در ترتیب یک Lab با fixture مصنوعی محصول و fake-WPF جدا، **15/15** assertion بررسی شد؛ source و runner موقت `~/sessionwork/chart401/card-check/` هستند و ممکن است پاک شوند. برای بازسازی، در probe fake-WPF یک تست partial موقت به `Program` متصل کن: قدم‌های کارت را روی یک پنجره اجرا کن، از `ChartLabSamples.MeshDemo()` و projection حالت top، `r9 c19` را انتخاب و حرکت به `r10 c19` نامعلوم و `r9 c20` معلوم را بررسی کن. محیط fake حتی در این حالت WPF واقعی نیست.

mirror عضو **30/30**، `R162a` **54/54** و `R282w` **7/7**؛ static جامع روی snapshot کد/اسناد ثابت پیش از ثبت این نتیجه **533/533** با خروج صفر؛ fingerprint محتوای trackedها پیش/پس `f1eabfab907e9c8d14a9bbc16d3ad4e5d6f309d753ddce8569bbe4032373c836`، SHA256 لاگ `b2fc32f24e542a220e3580656e5f7d7388d8cdc90119d26129dd4232901a4bad`. فرمان fingerprint `git ls-files -z | xargs -0 sha256sum | sha256sum` است و mode را پوشش نمی‌دهد. لاگ‌ها و ابزار `~/sessionwork/chart401/` و `~/.cache/ocsfft-lab-tools/` موقتی‌اند. پس از suite فقط اسناد به‌روز شدند؛ ۳۴ guard وابسته به اسناد و کنترل جداگانهٔ کارت، دکمه‌ها، مختصات fixture، مسیرها و BOM در مجموع **35/35** پاس شدند (`~/sessionwork/chart401/doc-checks-405.py` موقتی است). کارت واحد [`MANUAL_TESTS.md`](MANUAL_TESTS.md). Windows/DPI، ورودی واقعی و ownership/provenance، measurement و benchmark بازند؛ telemetry/gap اثبات capture بی‌نقص نیست.


## اصلاح پیام محدودیت `Bin center` پس از suite جامع `.405`

در بازبینی قبل از push مشخص شد zoom-out حداکثری می‌تواند viewport را در bounds نگه دارد و با وجود bin در نما، مرکز ریاضی bin را محقق نکند. آزمون روی view حداکثری ابتدا fake-WPF را **876/1** با assertion `bounded spectrum center honestly reports...` قرمز کرد؛ پس از اصلاح پیام و دقیق‌کردن comment مربوط به context سلول در `8b31f2d`، pure **555/0**، fake-WPF **877/0**، integration PASS، guard **463/463** و WPF metadata ثالث PASS شد. هیچ رفتار acquisition یا داده تغییر نکرده است.

پس از اصلاح، اجرای سری `--contains` برای `center 405`, `focus 404`, `mesh 405`, `group 403`, `398` به‌ترتیب **1/1، 13/13، 12/12، 11/11، 12/12** یعنی **49/49** جهش قابل‌کامپایل و گرفتار شد؛ اولی تازه است و بقیه regressionند. cardinal/card اصلی در یک پنجرهٔ fake-WPF دوباره **15/15**، و هفت چک منتخب static شامل BOM، HTML tag، control chars، hollow source، double BOM، native contract و native guards هم **7/7** شدند. بازسازی با runner و فیلترهای بالای سند و انتخاب تابع‌های `check_bom`, `check_build_tag_html_safe`, `check_no_control_chars_in_sources`, `check_no_hollow_sources`, `check_r282at_b35_double_bom_fixed`, `check_native_chart_lab_contract`, `check_native_chart_lab_guards` از `tools/static_checks.py:CHECKS` ممکن است. scratch موقت `~/sessionwork/chart401/center-followup/` است.

fingerprint محتوای trackedها قبل/بعد از بازآزمون پس از اصلاح `e86ef55737435e9db20d2d162ddc39ec1be8949ff2381a85882c3e392c8208e6`، شامل اسناد `e99cf7c` پیش از این یادداشت؛ mode تحت پوشش hash نیست. **533/533 جامع در این بخش اجرا نشده**؛ آن نتیجه مربوط به `d5574ae` در بخش قبلی است. Windows/WPF/DPI واقعی، برد، measurement و benchmark همچنان بازند.


## شش راند پاسخ فیلتر، FFT/STFT و ربات آفلاین — `R282.406` تا `R282.411`

روی کد `9cdb98a` و پس از همگام‌سازی ابزار و تست کارت، pure **596/0**، fake-WPF **936/0**، integration و guard **473/473** و WPF metadata type-check ثالث PASS؛ ۳۵ جهش مربوط به شش راند در شش اجرای جدا **35/35** و هفت جهش قدیمی با anchor اصلاح‌شده **7/7** کامپایل و با assertion نام‌دار رد شدند. ممیزی anchor همهٔ ۹۸۷ مورد **987/987** فقط preflight بود، نه اجرای کل mutation suite. wrapper جامع `static_checks.py` شمار guard را صریح پین می‌کند؛ هنگام افزودن guard آن را هم به‌روز کن. در پایان `.410` ابتدا متن راهنما تغییر کرد و guard روی anchor قدیمی شکست خورد؛ پس از اصلاح، مجموعهٔ محدود همان راند دوباره اجرا شد. اینها Windows، DPI، measurement، benchmark یا سخت‌افزار نیستند.

برای بازتولید، ابزار Linux و WPF metadata را با توضیح بالای همین سند فراهم کن؛ مراجع WPF ثالث اصالت مستقل تأییدشده ندارند. با `D`, `C`, `RT`, `O` همان فرمان‌های بخش Linux، pure و `--wpf-stubs` را اجرا کن، سپس `check_integration.py`, `test_integration_guards.py`, `compile_wpf.py` و فیلترهای زیر را به‌صورت سری اجرا کن:

```bash
for filter in 'filter 406' 'pages 407' 'ownership 408' 'robot 409' 'robot 410' 'integrity 411' \
  'fft 360 invalid count accepted' 'bars 354 setting survives fixture change' \
  'mesh 353 scroll jump disconnected' 'frequency 352 spectrum domain never set' \
  'frequency 352 spectrum domain survives fixture switch' 'editor 348 default draw enabled' \
  'editor 347 callback sees partial table'; do
  python3 tools/NativeChartProbe/mutation_probe.py --dotnet "$D" --csc "$C" --runtime-dir "$RT" --out "$O/mutations" --contains "$filter"
done
```

کارت اختیاری [`MANUAL_TESTS.md`](MANUAL_TESTS.md) به نتیجهٔ واقعی Windows وابسته است. نمای ربات هیچ telemetry، فرمان، ربات صنعتی کالیبره یا سیستم safety نیست؛ دادهٔ Lab منبع acquisition یا measurement نیست.

در پایان، چهار هدف غیر-WPF فقط type-check و mirrorها **30/30، 54/54، 7/7** بودند؛ `verify_checkout` صرفاً CURRENT بودن markerها را گزارش می‌کند. هشت محافظ هدفمند و ۳۴ تابع وابسته به کارت/دفتر جلسه به‌صورت جداگانه PASS شدند؛ اینها جای **اجرای کامل static** را نمی‌گیرند. اجرای جامع نخست با هشدار سه accessor متوقف شد، `mirror_r282v` پس از اصلاح **6/6** شد و اجرای کامل پس از آن در این نوبت ادعا نشده است. تابع‌های وابسته به اسناد را با فهرست خود runner بازسازی کن:

```bash
python3 - <<'PYTHON'
import inspect, runpy
checks = runpy.run_path('tools/static_checks.py')['CHECKS']
selected = [(name, fn) for name, fn in checks
            if 'MANUAL_TESTS.md' in inspect.getsource(fn)
            or 'SESSION_LOG.md' in inspect.getsource(fn)]
failures = [(name, problems) for name, fn in selected if (problems := fn())]
print('doc checks:', len(selected) - len(failures), '/', len(selected))
for failure in failures: print('FAIL', failure)
raise SystemExit(bool(failures))
PYTHON
```

این قطعه به Python 3.8+ نیاز دارد و تابع‌های دیگری را که غیرمستقیم به اسناد وابسته‌اند لزوماً پیدا نمی‌کند؛ برای پوشش کامل خود `tools/static_checks.py` را اجرا و خروج و شمار آن را ببین. کارت ساختگی `ManualCard411UiTests.cs` ترتیب fixtureها را می‌سنجد، اما Windows/WPF واقعی را تأیید نمی‌کند.

## هفت راند پایلوت فیلتر و ربات آفلاین — `R282.412` تا `R282.418`

سورس نهایی محصول `fc3112d` است. پس از ثبت fixture پایدار کارت و اصلاح دو anchor جهش، pure **601/0**، fake-WPF **1000/0** شامل کارت ترتیبی **13/13**، integration و guard **506/506**، metadata WPF ثالث و چهار target غیر-WPF فقط type-check PASS شدند. ۴۴ جهش هفت راند به ترتیب **6/6، 6/6، 5/5، 6/6، 5/5، 7/7، 9/9** پس از اصلاح و ثبت کارت دوباره اجرا شدند؛ رگرسیون ربات قبلی **14/14**. preflight **1031/1031** فقط یکتایی anchor است و اجرای ۱۰۳۱ جهش را ادعا نمی‌کند.

برای بازتولید از ریشه، پس از تنظیم `R`, `D`, `C`, `RT` در بخش Linux و انتخاب scratch خارج از Git:

```bash
O="$HOME/sessionwork/chart-recheck"
mkdir -p "$O"
python3 tools/NativeChartProbe/run_linux.py --dotnet "$D" --csc "$C" --runtime-dir "$RT" --out "$O/pure"
python3 tools/NativeChartProbe/run_linux.py --dotnet "$D" --csc "$C" --runtime-dir "$RT" --out "$O/fake" --wpf-stubs
python3 tools/NativeChartProbe/check_integration.py
python3 tools/NativeChartProbe/test_integration_guards.py
python3 tools/NativeChartProbe/compile_wpf.py --dotnet "$D" --csc "$C" --refs "$R/unverified-wpf-refs" --out "$O/wpf"
for filter in 'fit 412' 'sticky 413' 'preview 414' 'pilot 415' 'transaction 416' 'refresh 417' 'robot 418'; do
  python3 tools/NativeChartProbe/mutation_probe.py --dotnet "$D" --csc "$C" --runtime-dir "$RT" --out "$O/mutants" --contains "$filter"
done
```

`ManualCard418UiTests.cs` در همان runner fake مراحل کارت را به‌ترتیب اجرا می‌کند؛ کنترل‌ها، SciChart و dialog آن ساختگی‌اند و متن کارت یا Windows را اجرا نمی‌کنند. آزمون byte-for-byte CSV و ۲۵۷ مقدار، و شکست sweep با `1e308` در `FilterDesignerPreviewUiTests.cs` هستند. WPF refs ثالث اصالت مستقل تأییدشده ندارند. هیچ ابزار scratch یا DLL در Git ثبت نشده است.

اجرای جامع `PYTHONPATH="$HOME/.cache/ocsfft-pydeps" OPENBLAS_NUM_THREADS=1 OMP_NUM_THREADS=1 python3 tools/static_checks.py` روی snapshot `fc3112d` پیش از دو commit آزمونی و تغییر اسناد **533/533** و خروج صفر شد. fingerprint و hash لاگ در گزارش پیشرفت ثبت‌اند؛ mode را پوشش نمی‌دهند. پس از تغییر اسناد، **34/34** guard وابسته و ساختار مرحله‌ها، نام کنترل‌ها، لینک‌ها و BOM جدا پاس شدند؛ آنها جای suite کاملِ snapshot جدید نیستند. همهٔ این شواهد مصنوعی یا static هستند، نه Windows/WPF، برد، ربات، measurement یا benchmark.

## بازرسی نمونه و pose آفلاین — `R282.419` تا `R282.424`

سورس نهایی محصول `a7c0852` است. fixture اختیاری کارت `ManualCard424UiTests.cs` در commit `f008e05` با همان runner fake به‌ترتیب **15/15** assertion دارد و مجموع fake **1052/0**، منطق pure **610/0**، guard **529/529** و metadata WPF ثالث PASS بوده‌اند. روی `f008e05`، ۴۳ جهش شش راند و ۴۴+۱۴ جهش رگرسیونی همه اجرا و رد شدند. `e03c70a` anchor قدیمی `.398` را یکتا کرد؛ همان گروه **11/11** اجرا شد و کل **1074/1074** anchor فقط از نظر یکتایی preflight شدند. اینها Windows واقعی، برد، ربات، measurement یا benchmark نیستند.

از ریشه و پس از تنظیم `R`, `D`, `C`, `RT` و محیط Linux بالاتر:

```bash
O="$HOME/sessionwork/chart424-recheck"; mkdir -p "$O"
python3 tools/NativeChartProbe/run_linux.py --dotnet "$D" --csc "$C" --runtime-dir "$RT" --out "$O/pure"
python3 tools/NativeChartProbe/run_linux.py --dotnet "$D" --csc "$C" --runtime-dir "$RT" --out "$O/fake" --wpf-stubs
python3 tools/NativeChartProbe/check_integration.py
python3 tools/NativeChartProbe/test_integration_guards.py
python3 tools/NativeChartProbe/compile_wpf.py --dotnet "$D" --csc "$C" --refs "$R/unverified-wpf-refs" --out "$O/wpf"
for filter in 'sample 419' 'lookup 420' 'marker 421' 'appearance 422' 'pose 423' 'input 424' 'spectrum 398'; do
  python3 tools/NativeChartProbe/mutation_probe.py --dotnet "$D" --csc "$C" --runtime-dir "$RT" --out "$O/mutants" --contains "$filter"
done
```

موارد `lookup 420` پس از marker دوباره اجرا شدند؛ preflight، کامپایل یا اجرای Windows نیست. نوع‌سنجی metadata ثالث تأیید اصالت مرجع یا رندر WPF نیست. جدول هر راند و محدودیت‌ها در [`CHART_LAB_PROGRESS_2026-11-01.md`](CHART_LAB_PROGRESS_2026-11-01.md) و تنها کارت اختیاری در [`MANUAL_TESTS.md`](MANUAL_TESTS.md) است. برای static جامع پس از پایان تغییرات، snapshot تمیز و hash و exit را جدا ثبت کن.

### تصحیح یک منبع انتخاب — `R282.425`

در snapshot `74dac6f`، suite جامع **532/533** بود: `mirror_r282w` برای `SelectedFilterSample` مصرف در corpus محصول نمی‌یافت. `.425` در `c375f93` readout و پیمایش preview را از همان property نمودار می‌خواند و فیلد تکراری را حذف می‌کند، نه whitelist. آزمون pure **610/0**، fake **1059/0**، guard **531/531**، mutation **5/5** و regression `.420/.421/.422` برابر **23/23** و census **7/7** هستند. **1079/1079 anchor** فقط preflight است. پس از تنظیم ابزار Linux، `python3 tools/mirrors/mirror_r282w.py` و همان فرمان `mutation_probe.py` با `--contains 'sync 425'` این دو دسته را جدا بازسازی می‌کنند. بازاجرای comprehensive روی `b16b623` با **533/533 و خروج صفر**، pure **610/0**، fake **1059/0**، چهار type-check غیر-WPF و metadata ثالث WPF PASS بود؛ `verify_checkout` صرفاً markerها را می‌سنجد. fingerprint ۲۴۲۴ فایل tracked شامل mode پیش/پس `256c6d3c484e6098aa98b826f4f1ad6fd6dcb605a21b112366cf5fe499eab8e2` بود؛ پس از اجرای suite فقط اسناد نتیجه تغییر کرده‌اند. hash لاگ و tree در گزارش پیشرفت ثبت‌اند. هیچ build/اجرای Windows ادعا نمی‌شود.

## بازسازی R282.433 — START، XFER، دیجیتال و 2D/MSO

این ابزارها مصنوعی‌اند. `.NET Core 3.1` و Roslyn و OpenSSL موجود در scratch و مراجع Framework طبق بخش نصب بالای همین سند لازم‌اند؛ کپی ثالث WPF فقط metadata با اصالت مستقل تأییدنشده است. همهٔ outputها خارج checkout باشند؛ `firmware/enf/tests/run.sh` فقط در `firmware/enf/tests/build` که نادیده گرفته شده می‌نویسد. خروج کد و تعداد هر بخش را جدا کنترل کن؛ sanitizer ممکن است در نبود پشتیبانی صریحاً SKIP شود و نباید PASS خوانده شود.

```bash
R="$HOME/.cache/ocsfft-lab-tools"
D="$R/sdk/dotnet"; C="$R/sdk/sdk/3.1.102/Roslyn/bincore/csc.dll"
RT="$R/sdk/shared/Microsoft.NETCore.App/3.1.2"
REF="$R/refs/v4.7.2"; WREF="$R/unverified-wpf-refs"
O="$HOME/sessionwork/r433-recheck"; mkdir -p "$O"
export LD_LIBRARY_PATH="$R/openssl/lib${LD_LIBRARY_PATH:+:$LD_LIBRARY_PATH}"
export DOTNET_SYSTEM_GLOBALIZATION_INVARIANT=1 DOTNET_CLI_TELEMETRY_OPTOUT=1
export PYTHONPATH="$HOME/.cache/ocsfft-pydeps" OPENBLAS_NUM_THREADS=1 OMP_NUM_THREADS=1

sh firmware/enf/tests/run.sh
python3 tools/mirrors/mirror_hw_proto.py selftest
python3 tools/net472_compile_probe.py --dotnet "$D" --csc "$C" --refs "$REF" --out "$O/net472"
python3 tools/StartRaceProbe/run_linux.py --dotnet "$D" --csc "$C" --refs "$REF" --out "$O/net472"
# Existing fake-board transport self-test + Power section; other sections skipped.
python3 tools/StartRaceProbe/run_transport_selftest.py --dotnet "$D" --csc "$C" --refs "$REF" --out "$O/net472"
python3 tools/StartRaceProbe/test_scope_wiring.py
python3 tools/StartRaceProbe/test_sum_guard.py
python3 tools/mirrors/mirror_r282g.py
python3 tools/StartRaceProbe/test_static_pins.py
python3 tools/StartRaceProbe/test_mirror_r31.py
python3 tools/MsoCorrelationProbe/run_linux.py --dotnet "$D" --csc "$C" --refs "$REF" --out "$O/net472"
python3 tools/MsoCorrelationProbe/test_ui_guard.py
python3 tools/MsoLiveNumericIntegrityProbe/check_rms_bound.py
python3 tools/DigitalGoldenProbe/run_linux.py --dotnet "$D" --csc "$C" --runtime-dir "$RT" --out "$O/digital"
python3 tools/DigitalGoldenProbe/mutation_probe.py --dotnet "$D" --csc "$C" --runtime-dir "$RT" --out "$O/digital-mutants"
python3 tools/ReportRegressionProbe/run_linux.py --dotnet "$D" --csc "$C" --runtime-dir "$RT" --out "$O/signals"
python3 tools/ReportRegressionProbe/test_table_contract.py
python3 tools/NativeChartProbe/run_linux.py --dotnet "$D" --csc "$C" --runtime-dir "$RT" --out "$O/native"
python3 tools/NativeChartProbe/run_linux.py --dotnet "$D" --csc "$C" --runtime-dir "$RT" --out "$O/native-ui" --wpf-stubs
python3 tools/NativeChartProbe/check_integration.py
python3 tools/NativeChartProbe/test_integration_guards.py
python3 tools/NativeChartProbe/test_mso_native_wiring.py
python3 tools/NativeChartProbe/compile_wpf.py --dotnet "$D" --csc "$C" --refs "$WREF" --out "$O/wpf"
python3 tools/NativeChartProbe/mutation_probe.py --dotnet "$D" --csc "$C" --runtime-dir "$RT" --out "$O/mutants" --contains 'mso 433'
python3 -u tools/static_checks.py
```

`StartRaceProbe/run_linux.py` بلوک واقعی Scope را در scratch استخراج و به fieldهای ساختگی وصل می‌کند؛ خود `EnfDevice`، `DeviceStreamSource` و parser واقعی‌اند. `MsoCorrelationProbe` نوار UI واقعی را در scratch استخراج می‌کند، اما کنترل‌هایش fake هستند. `DigitalGoldenProbe` چهار بردار `vectors_uart_i2c.json` را به C# واقعی می‌دهد؛ نسخهٔ کامل و زیرمجموعه با SHA و ماهیت internal-roundtrip در [`ACQUISITION_DIGITAL_2D_R433_2026-11-01.md`](ACQUISITION_DIGITAL_2D_R433_2026-11-01.md) ثبت شده‌اند. پروژهٔ مستقل آن برای SDK 10 با فرمان `dotnet run --project tools/DigitalGoldenProbe/DigitalGoldenProbe.csproj -- tools/DigitalGoldenProbe/vectors_uart_i2c.json` قابل بازسازی است؛ اجرای SDK 10 در این محیط ادعا نمی‌شود. هیچ دستور بالا firmware ARM را build/flash یا دستگاه را آزمایش نمی‌کند.

### ثبت snapshot و خروج نهایی R282.433

اجرای ترتیبی در `~/sessionwork/report20261101/final-snapshot-433g/` با ۳۹ گام هدفمند و static جامع **535/535** پایان یافت؛ تمام ۴۰ stage خروج صفر، firmware host/sanitizer هر دو **288/288** و port stub/sanitizer هر دو **187/187** بودند. خروج Power + transport فقط **282/0 با 189 case skipped** به‌دلیل filter است، نه self-test جامع. گزارش Scope و LA محدود Linux با فقدان `System.Web.Extensions` و ۵ failure قبلی همچنان Windows PASS نیست. لاگ‌های این اجرا در `~/sessionwork/report20261101/final-433g/` و به‌صورت scratch هستند، نه فایل‌های نسخه‌شده؛ با فرمان‌های بالا بازسازی شوند. SHA-256 لاگ static `9ab5870c876bc7a3ed5e170c6ff0383e79b2fcfbd6d1605ba8768133e47d060c`، firmware `7a9f84c9a3579258f7b87b1c4c818cffd9dab43758db32a49f9d56ae8c895559` و START `c98b482e08aeae1c568aba83ad4888ee5c40796e2635d1c2a2cccccde8f0c2bc` است.

روش fingerprint: `git ls-files --cached --others --exclude-standard -z`، مرتب‌سازی نام ۲۴۸۱ مسیر، و برای هر مسیر یک JSONL با کلیدهای مرتب `path`, `kind` (file/link), `mode` چهاررقمی octal و `sha256` محتوای فایل یا متن target لینک؛ JSON به‌صورت ASCII و بدون فاصله با newline پایانی. manifest کپی، پیش و پس از کپی منبع و پس از battery برابر و SHA-256 آن `385c0b6be67b3ce63d46c95f3f4cfbd1aac64617248bdf23aca2a0e59f9c42f8` بود. خروجی buildهای ignored در manifest نیست. پس از battery، فقط اسناد و `tools/ReportRegressionProbe/test_table_contract.py` تغییر کردند؛ کنترل منفی جدول روی فایل واقعی بازنویسی و **2/2** و ۳۴ بررسی مرتبط با اسناد **34/34** مستقلاً اجرا شدند. همهٔ سورس محصول، firmware و بقیهٔ ابزارها با snapshot برابرند. هیچ‌یک Windows/WPF، فلاش ARM یا برد واقعی را تأیید نمی‌کند.

## بازسازی R282.434 — trigger، recorder، decoder، measurement و MSO/FFT

روش نصب بالا، SDK 3.1.102، runtime 3.1.2، refs net472 و OpenSSL 1.1 لازم‌اند. `WREF` متادیتای شخص ثالث با اصالت مستقل نامشخص است؛ `AppSyntheticCompileProbe` از partialهای ساختگی XAML استفاده می‌کند، همهٔ WPF را در یک assembly می‌گذارد و Windows/MSBuild/XAML/assembly-link واقعی نیست. هر `--out` زیر یک پوشهٔ **تازه و خارج checkout** باشد. NumPy برای oracle FFT لازم است. اینها برد یا سیگنال واقعی نیستند.

```bash
R="$HOME/.cache/ocsfft-lab-tools"
D="$R/sdk/dotnet"; C="$R/sdk/sdk/3.1.102/Roslyn/bincore/csc.dll"
RT="$R/sdk/shared/Microsoft.NETCore.App/3.1.2"; REF="$R/refs/v4.7.2"
WREF="$R/unverified-wpf-refs"; O="$HOME/sessionwork/r434-recheck"; mkdir -p "$O"
export LD_LIBRARY_PATH="$R/openssl/lib${LD_LIBRARY_PATH:+:$LD_LIBRARY_PATH}"
export DOTNET_SYSTEM_GLOBALIZATION_INVARIANT=1 DOTNET_CLI_TELEMETRY_OPTOUT=1
export PYTHONPATH="$HOME/.cache/ocsfft-pydeps${PYTHONPATH:+:$PYTHONPATH}" OPENBLAS_NUM_THREADS=1 OMP_NUM_THREADS=1
python3 tools/net472_compile_probe.py --dotnet "$D" --csc "$C" --refs "$REF" --out "$O/core"
python3 tools/AppSyntheticCompileProbe/run_linux.py --dotnet "$D" --csc "$C" --refs "$WREF" --core-dir "$O/core" --out "$O/app"
for runner in run_linux.py run_builtin.py segmented_probe.py tail_probe.py history_probe.py live_options_probe.py options_mutations.py tail_mutations.py; do
  python3 "tools/SetupHoldCaptureProbe/$runner" --dotnet "$D" --csc "$C" --refs "$REF" --core-dir "$O/core" --out "$O/${runner%.py}"
done
python3 tools/DeepRecorderProbe/run_linux.py --dotnet "$D" --csc "$C" --runtime-dir "$RT" --core-dir "$O/core" --out "$O/recorder"
python3 tools/LoopSeamRegressionProbe/run_linux.py --dotnet "$D" --csc "$C" --refs "$REF" --core-dir "$O/core" --out "$O/loop"
python3 tools/DigitalExternalProbe/run_linux.py --dotnet "$D" --csc "$C" --runtime-dir "$RT" --out "$O/digital-external"
python3 tools/MeasurementRegressionProbe/run_core.py --dotnet "$D" --csc "$C" --refs "$REF" --core-dir "$O/core" --out "$O/measurement-core"
python3 tools/MeasurementRegressionProbe/run_linux.py --dotnet "$D" --csc "$C" --refs "$REF" --core-dir "$O/core" --out "$O/measurement-app"
python3 tools/Round434MutationProbe/run_linux.py --dotnet "$D" --csc "$C" --runtime-dir "$RT" --core-dir "$O/core" --out "$O/mutants"
python3 tools/FftIndependentProbe/run_linux.py --dotnet "$D" --csc "$C" --runtime-dir "$RT" --core "$O/core/Enf.OcsFFT.Core.dll" --out "$O/fft-oracle"
python3 tools/MsoFreshCaptureProbe/run_scope_linux.py --dotnet "$D" --csc "$C" --runtime-dir "$RT" --core-dir "$O/core" --out "$O/mso-scope"
python3 tools/NativeChartProbe/run_linux.py --dotnet "$D" --csc "$C" --runtime-dir "$RT" --out "$O/native"
python3 tools/NativeChartProbe/run_linux.py --dotnet "$D" --csc "$C" --runtime-dir "$RT" --out "$O/native-ui" --wpf-stubs
python3 tools/NativeChartProbe/compile_wpf.py --dotnet "$D" --csc "$C" --refs "$WREF" --out "$O/native-wpf-meta"
python3 tools/NativeChartProbe/mutation_probe.py --dotnet "$D" --csc "$C" --runtime-dir "$RT" --out "$O/native-mutants" --contains 'mso digital 434'
python3 tools/NativeChartProbe/test_mso_native_wiring.py
python3 -u tools/static_checks.py
```

`run_builtin.py` یک self-test واقعی را در runner فیلترشده صدا می‌زند؛ شمار موارد skipped را گزارش کن و به کل master تعمیم نده. جهش‌ها فقط کپی scratch را کامپایل می‌کنند و باید با assertion رفتاری نام‌دار رد شوند؛ CS compiler failure کافی نیست. FFT در دامنهٔ نزدیک صفر فاز را بی‌معنا می‌داند. `check_scope_producer.py` کپی generated را با source تطبیق می‌دهد و `run_scope_linux.py` منتخب واقعی Scope/hub را با fakes اجرا می‌کند. نتیجه‌ها و محدودیت‌های دقیق در [`ACQUISITION_DIGITAL_2D_R434_2026-11-01.md`](ACQUISITION_DIGITAL_2D_R434_2026-11-01.md) است؛ Platform/SCPI TCP که قبلاً متوقف شد کورکورانه تکرار نشود.


### نتیجهٔ snapshot نهایی `.434`

پس از ۳۵ مرحلهٔ هدفمند exit 0 روی checkout، صرفاً BOM دو سورس بازگردانده و snapshot `final-snapshot-434c` طبق روش manifest بالا ساخته شد. **۲۵۱۳ مسیر**، SHA-256 manifest برابر `1bfbc7f00b0178333575f35db44df8f8a244623fa031672f109fee1a76451442` و source/copy پیش/پس و copy پس از اجرای static یکسان بودند. با `PYTHONPATH="$HOME/.cache/ocsfft-pydeps"`، `OPENBLAS_NUM_THREADS=1` و `OMP_NUM_THREADS=1`، static **535/535، exit 0** و SHA-256 لاگ `9ab5870c876bc7a3ed5e170c6ff0383e79b2fcfbd6d1605ba8768133e47d060c` است. پس از snapshot فقط اسناد نتیجه تغییر کردند؛ Windows/WPF، برد و master self-test هنوز اجرا نشده‌اند. مراحل متوقف‌شده و failure محیطی NumPy/BOM در گزارش R434 صریح ثبت شده‌اند.
