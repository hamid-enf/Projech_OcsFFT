<div dir="rtl" align="right">

# شواهد کرش و مرز STOP — R282.487، ۲۰۲۶-۱۱-۰۲

**به‌روزرسانی R522:** اعداد diagnostic پورت در این سند تاریخی‌اند؛ همان fixture اکنون در fake HAL برابر ۵۲/۰ است. مشاهدهٔ cursor هنگام توقف هنوز توسط مسیر portable برای flush مصرف نمی‌شود و STOP انتهابه‌انتها باز است. [شرح و محدودیت جاری](THREE_SESSION_PROGRESS_R522_2026-11-03.md).

این بسته ادامهٔ [ADC/packing](ADC_START_PACKING_2026-11-02.md)، [مرجع مستقل سه سشن Debugs v0.11](DEBUGS_V011_REFERENCE_2026-11-02.md) و [کیت اختیاری کرش](B43_CRASH_EVIDENCE_KIT.md) است. در این محیط هیچ Windows، برد، dump تازه، Cube link یا اجرای firmware روی MCU نداریم.

## ۱. آنچه از کاربر دریافت شد و آنچه نشده است

- کاربر **Core 5127 passed / 0 failed** و موفقیت تست قبلی Scope/LA را گزارش کرده است. فایل `selftest.txt` قدیمی‌تر جداگانه مربوط به R282.484 با دو placeholder skipped است؛ به گزارش دیگر یا این commit نسبتش ندهید.
- رویدادهای هم‌زمانی که کاربر برای کرش داد: ‏`.NET Runtime`، ID **1023** و ‏`Application Error`، ID **1000** در `2026-11-02T18:38:54Z`. برنامه `Enf.OcsFFT.App.exe` نسخهٔ `0.1.486.0`؛ ماژول مشاهده‌شده `coreclr.dll` نسخهٔ `10.0.1226.42308`، ‏`.NET 10.0.12`؛ exception ‏`0xc0000005` و خروج ‏`0x80131506`؛ offset ‏`0x00000000000a3e9c` و PID رویداد 1000 برابر `0xb89c` (ده‌دهی **47260**). اینها موضع/نوع رخداد و هویت build را گزارش می‌کنند، نه عامل واقعی یا دستور خراب‌کنندهٔ قبلی را.
- کاربر سپس `error.txt` را در commit ‏`745daf39ac1133f7140c03c5d2defd352025ab43` به‌روز کرد. فایل فعلی **۱۵۳۱ خط** و SHA256 ‏`12329520fdbe6ac0814afd5c8adff81f35bbbc69e826cae4244d75659fd5fcd3` دارد. بخش نخست، startup ‏`R282.486` ساعت `22:07:29.149`، خلاصهٔ self-test ‏**5127/0** ساعت `22:08:12.359`، شروع Scope ‏دوکاناله، `100 kS/s`، ‏`10-bit/RAW` و **`wire=LEGACY`** ساعت `22:08:48.799`، آخرین census ساعت `22:08:54.392` و startup دیگری ساعت `22:10:31.787` را نشان می‌دهد. برای آن اجرای Scope پروتکل legacy گزارش شده؛ حالت تیک، نسخهٔ firmware و عرض packet آزمون‌های دیگر کاربر از این فایل معلوم نمی‌شوند و موفقیت قبلی او زیر سؤال نمی‌رود. شمار mirror یا نرخ مشاهده‌شده نیز گواه capture بی‌اتلاف نیست.
- اگر ساعت رایانه هنگام ثبت لاگ **UTC+03:30** بوده باشد، `22:08:54` و زمان Event از نظر ثانیه هم‌خوان‌اند؛ اما خود فایل تاریخ، timezone و PID ندارد. بنابراین تطبیق آن جریان با Event ‏`47260` یا تعیین ترتیب دقیق بر پایهٔ این هم‌زمانی **قطعی نیست**. stack حادثه یا علت کرش در فایل دیده نمی‌شود. فایل شامل ۱۴۶۱ پیام DEBUG از نوع first-chance، ۵۶ INFO و ۸ WARN است؛ ۱۴۶۰ first-chance پیش از پایان self-test آمده‌اند و بسیاری با آزمون‌های منفی کد سازگارند. first-chance به‌تنهایی استثنای fatal نیست؛ هشدارهای config مربوط به مسیر موقت `ocsfft-tests-*` نیز با fixture تخریب عمدی ConfigTests در سورس هم‌خوان‌اند، نه اثبات خرابی config شخصی کاربر.
- لاگ یک `DllNotFoundException` در probe ‏`Enf.Ffta.dll` یا یکی از وابستگی‌هایش نشان می‌دهد؛ سورس در نبود آن بخش FFTA native را skip می‌کند، نه اینکه دسترسی آن را تأیید کند. خلاصهٔ لاگ تعداد یا فهرست skipها را چاپ نمی‌کند؛ نسخهٔ کامل self-test این جریان در اختیار نیست و دو skip فایل تاریخی به آن تعمیم داده نمی‌شود.
- نسخهٔ پیشین `error.txt` با SHA256 ‏`38be0f0a13ae5a8d4826bfed8b15c9cc85d0c9dcb0331c62caafd6340ab435d4` از **۲۳ اکتبر** و `version 0.1.0.0` است و فقط به‌صورت تاریخی با `git show 745daf3^:error.txt` بازیابی می‌شود: ‏managed `NullReferenceException` در `LogicAnalyzerWindow.OnRateChanged`، مستقل از stack اثبات‌نشدهٔ رخداد جدید. نسخهٔ فایل، DLL ‏Core را گزارش می‌کرد، نه لزوماً exe. guard فعلی ابتدای handler برخی کنترل‌های null را بررسی می‌کند، اما این مشاهده به‌تنهایی آزمایش Windows یا اثبات رفع واقعهٔ تاریخی نیست.
- در dump تاریخی ۱۰ اکتبر با همین **شمارهٔ نسخه**ی CoreCLR، `docs/logs/bench-2026-10-10-r28245-net10-planphase-death.log` offset ‏`0xa85fb` و stack ‏`gc_heap::plan_phase+0x164b` ثبت شده است. offset رویداد تازه `0xa3e9c` است، **نه همان offset**. بدون symbol و dump تازه نمی‌توان آن را همان function یا همان علت نامید. سوابق `SCICHART_BUG_REPORT.md` و `DESIGN_R282AT.md` آزمایش‌های قدیمی و فرضیهٔ data-ingestion را شرح می‌دهند؛ عبارات قطعی تاریخی دربارهٔ تبرئه/مقصر را به واقعهٔ تازه تعمیم ندهید. خود crash محل مشاهده را مشخص می‌کند، نه زمان یا مبدأ هر خرابی احتمالی حافظه.

## ۲. جمع‌آوری شواهد درست، بدون ادعای تعمیر

- `Enable-CrashDumps.ps1` قبلاً نام `OcsFFT.App.exe` و `HKCU` داشت؛ برای WER LocalDumps طبق [مستند Microsoft](https://learn.microsoft.com/en-us/windows/win32/wer/collecting-user-mode-dumps) اکنون پیش‌فرض `HKLM` و `Enf.OcsFFT.App.exe`، نوع full، پوشهٔ `C:\OcsFFT-Dumps` و شمارش ۵ است. preflight ویندوز، سطح Administrator، نمای ۶۴بیتی و مسیر مطلق پیش از نوشتن اجرا می‌شود. ACL را تغییر نمی‌دهد؛ حق نوشتن حساب برنامه و فضای دیسک باید در عمل بررسی شود. به هیچ عنوان خودکار اجرا یا رجیستری کاربر از این محیط تغییر داده نشده است.
- فایل `.reg` و راهنمای B43 نیز با نام و مقادیر هم‌راستا و `DumpFolder` از نوع `REG_EXPAND_SZ` هستند. بازگردانی تنظیمات قبلی و اثر جایگزینی dump قدیمی صریح است. full dump و حتی متن تحلیل ممکن است دادهٔ شخصی داشته باشند؛ آپلود عمومی توصیه نمی‌شود. وجود تنظیم مساوی تولید موفق dump نیست؛ debugger، پوشه و custom reporting باید بررسی شوند.
- `analyze-dump.bat` در پیش‌فرض net10، ‏`.loadby sos coreclr` و با آرگومان `net472`، ‏`.loadby sos clr` را انتخاب می‌کند؛ native analysis پیش از SOS است، نام و زمان/PID dump باید مطابقت داده شود، کد خروج cdb بررسی می‌شود و exit صفر موفقیت symbol/SOS/`!verifyheap` را تضمین نمی‌کند. وابستگی به debugger، SOS و symbol server در Windows باید راستی‌آزمایی شود.
- `CrashWatch.WriteReport` به‌جای جا زدن نسخهٔ assembly ‏Core به‌عنوان نسخهٔ برنامه، نسخهٔ **entry assembly** را جداگانه ثبت می‌کند و اگر در دسترس نیست `unknown` می‌نویسد. مسیر اختیاری WER و محدودیت/حریم خصوصی اصلاح شده است. این اصلاحات گزارش آینده را دقیق‌تر می‌کنند؛ **هیچ‌کدام علت کرش fatal جدید را درمان نکرده‌اند**.
- `tools/triage_log.py error.txt --quiet` برای لاگ فعلی صادقانه **UNKNOWN** می‌دهد؛ فرمت first-chance آن را به stack fatal تبدیل نمی‌کند. guard تاریخی R166 قبلاً هر `UNKNOWN` را به خطای static تبدیل می‌کرد، چون `error.txt` را همواره log کامپایل فرض می‌کرد؛ اکنون صحت verdict/exit را بررسی می‌کند و fixtureهای مستقل LIVE/STALE همچنان اجباری‌اند. لاگ بدون ورودی قابل‌مکان‌یابی دیگر مدل حجیم سورس را بی‌دلیل نمی‌سازد؛ این تغییر **تشخیص یا انکار کرش نیست**.

## تکمیل R282.490/R282.494: STOP پس از fault و حدود آن

در مدل جدا، `FireError`، دستگاه مشترک را Faulted می‌کرد و `Stop` با SID فعال هیچ فرمانی نمی‌فرستاد؛ Scope هم در teardown دستگاه مشترک را Close نمی‌کرد. اکنون STOP در این حالت یک بار تلاش می‌شود و Faulted حفظ می‌گردد؛ پاسخ معتبر، timeout، پاسخ ردشده، عدم ارسال تکراری و تداخل با START/Configure/STOP در fake آزموده شده‌اند. loopback/fake توسعه‌یافته **25/0** و Scope fake-dispatcher **7/0** است، نه Windows یا برد. پاسخ ردشده یا timeout، حتی پس از ارسال فرمان، **توقف فیزیکی را ثابت نمی‌کند**؛ finals نامعتبرند و `Close` blind STOP مستقلی دارد. این تغییر سه محدودیت جداگانهٔ زیر را رفع نمی‌کند؛ [گزارش شش راند](INTEGRITY_PROGRESS_R489_R494_2026-11-03.md).

## ۳. سه مرز مستقل STOP: نتیجهٔ نمونه‌سازی، نه صحت فیزیکی

1. **Portable firmware:** `flush_session_tail` پیش از `engine_stop` اجرا می‌شود و Idle دیگر status نمی‌پرسد. در `stop_tail_diagnostic` واقعیِ portable C با fake engine، پس از آخرین poll، شمار فرضی از ۱۰۰ به ۱۲۳ می‌رسد، ولی finals برابر `produced=100 sent=100 dropped=0` می‌ماند. چهار حالت legacy/packed و یک/سه کانال: هر اجرای normal و ASan/UBSan عمداً **۱۲ کنترل پاس، ۴ شکست موردانتظار** دارد و executable خروج ۱ می‌دهد. runner با بازتولید آن خروج صفر می‌دهد، **نه به‌معنای رفع باگ**.
2. **خود پورت STM32:** `port_stop_diagnostic` سورس واقعی `enf_stm32_port.c` را در fake HAL فراخوانی می‌کند. در independent/shared pacing و مستقیم/staged، وقتی NDTR فرضی پیش از STOP از ۱۰۰ به ۱۲۳ حرکت کند، پس از `port_engine_stop`، `running=0` باعث می‌شود status هنوز ۱۰۰ باشد؛ در حالت staged tail فرضی نیز کپی نمی‌شود. یک کنترل دیگر عمداً poll را تا ۱۲۳ می‌برد و **سپس** پیش از stop به ۱۳۰ پیش می‌رود: هنوز ۷ نمونه در مدل مشاهده نمی‌شوند؛ پس «یک poll قبل stop» به‌تنهایی freeze اتمیک نیست. در هر یک از normal و ASan/UBSan، **۴۰ کنترل / ۱۲ شکست موردانتظار** ثبت شد؛ این fake فقط رجیستر را تقلید می‌کند و پیشرفت ADC، cache و رفتار فیزیکی HAL/IRQ را مدل نمی‌کند.
3. **میزبان و Scope:** در مدل فعلی، packet سالم same-SID پس از پاسخ STOP در Idle تحویل acquisition نمی‌شود. یافتهٔ مستقل جدید: مرحلهٔ `resources` در Scope قبل از `device.Stop()`، ‏`DeviceStreamSource` tapها را dispose می‌کند. در synthetic واقعیِ Transport/tap، فریم سه‌نمونه‌ای قبل از STOP reply پس از detach می‌آید: `SamplesEmitted` از ۳ به ۶ می‌رسد ولی tap روی ۳ می‌ماند؛ با tap هنوز مشترک، به ۶ می‌رسد. این کنترل فقط مالکیت synthetic را نشان می‌دهد. UI/log اکنون حتی با wire estimate صفر، tail را **unverified** می‌گوید و شمارش transport را اثبات تحویل acquisition نمی‌نامد. این هشدار **دادهٔ ازدست‌رفته را بازیابی نمی‌کند**. خواب ۲۵۰ms نه reorder buffer است نه drain.

بازبینی HAL واقعی در ZIP ‏`projeh_ocs_fft_v0.21.zip` نشان می‌دهد `HAL_ADC_Stop_DMA` ابتدا `ADC_ConversionStop` را فراخوانی و سپس ADC DMA را غیرفعال و در حالت BUSY، ‏`HAL_DMA_Abort` را اجرا می‌کند؛ abort منتظر غیرفعال‌شدن stream می‌ماند. در کد آن نسخه نوشتن صریح NDTR دیده نشد، اما اثر سیلیکون بر NDTR، conversion نیمه‌تمام، FIFO، cache line، خطای HAL، و هم‌زمانی سه کانال از این کد به‌تنهایی ثابت نمی‌شود. `SCB_InvalidateDCache_by_Addr` در CMSIS همان ZIP محدوده را به cache lineها گسترش می‌دهد؛ fake invalidate فقط فراخوانی را می‌شمارد. **تعویض کور ترتیب stop/flush یا یک poll اضافه، راه‌حل اثبات‌شده نیست.**

## ۴. گرافیک بومی موازی، مستقل از SciChart

پیش‌نمایش دیجیتال Native تعداد **breakهای داخلیِ علامت‌دار بین نمونه‌های کپی‌شده** را فقط یک‌بار برای رکورد، نه یک‌بار به‌ازای هر lane، نشان می‌دهد. seamهای تکراری یا بیرون بازه شمرده نمی‌شوند و اولویت `SegmentStarts` صریح حفظ شده است. صفر marker نشانهٔ نبود gap نام‌گذاری‌نشده، مدت غیبت، timing فیزیکی یا capture سالم نیست. چارت، acquisition، فایل و SciChart اصلی دست‌نخورده‌اند. تست pure، fake-WPF و mutant در پایین آمده؛ render، DPI و gesture واقعی Windows هنوز تأیید نشده‌اند.

## ۵. بازتولید و نتیجهٔ کنترل‌ها

ابزارهای ثالث/reference و محدودیت آنها در [playbook](AGENT_BUILD_AND_TEST_PLAYBOOK_2026-10-30.md) ثبت است. نمونهٔ دستورها با خروجی تازه بیرون ریپو:

```sh
T="$HOME/.cache/ocsfft-lab-tools"
export LD_LIBRARY_PATH="$T/openssl/lib" DOTNET_SYSTEM_GLOBALIZATION_INVARIANT=1
D="$T/sdk/dotnet"; C="$T/sdk/sdk/3.1.102/Roslyn/bincore/csc.dll"
R="$T/refs/v4.7.2"; RT="$T/sdk/shared/Microsoft.NETCore.App/3.1.2"
python3 tools/CrashEvidenceProbe/run_linux.py --dotnet "$D" --csc "$C" --runtime-dir "$RT" --out "$HOME/sessionwork/crash-fresh"
PYTHONPATH="$T/powershell-parser" python3 tools/CrashEvidenceProbe/test_wiring.py
python3 tools/CrashEvidenceProbe/test_triage_gate.py
python3 tools/triage_log.py error.txt --quiet
python3 tools/AdcWireProbe/run_stop_diagnostic.py --out "$HOME/sessionwork/stop-fw-fresh"
python3 tools/AdcWireProbe/run_port_stop_diagnostic.py --out "$HOME/sessionwork/stop-port-fresh"
python3 tools/AdcWireProbe/run_firmware.py --dotnet "$D" --csc "$C" --refs "$R" --out "$HOME/sessionwork/stop-wire-fresh"
python3 tools/AdcHandshakeProbe/run_linux.py --dotnet "$D" --csc "$C" --refs "$R" --control "$HOME/sessionwork/stop-wire-fresh"
python3 tools/StartRaceProbe/test_scope_tail_warning.py
python3 tools/NativeChartProbe/run_linux.py --dotnet "$D" --csc "$C" --runtime-dir "$RT" --out "$HOME/sessionwork/native-pure-fresh"
python3 tools/NativeChartProbe/run_linux.py --dotnet "$D" --csc "$C" --runtime-dir "$RT" --out "$HOME/sessionwork/native-stub-fresh" --wpf-stubs
python3 tools/NativeChartProbe/mutation_probe.py --dotnet "$D" --csc "$C" --runtime-dir "$RT" --out "$HOME/sessionwork/native-seam-mutants" --contains 'logic seam 487'
```

- `CrashWatch` سورس واقعی با دو assembly نسخهٔ متفاوت در Linux/.NET Core 3.1: **۷/۷**، خطای مسیر **۱/۱** و **۳/۳ mutant**؛ این تست اجرای WER/cdb/Windows نیست. guardهای PowerShell/`.reg`/batch، پنج تست با negativeها **۵/۵** و grammar parser ‏tree-sitter نصب‌شده از PyPI؛ parser فقط syntax است و PowerShell/registry را اجرا نمی‌کند. guard تفکیک log/runtime و سازگاری verdict/exit نیز **۶/۶** است؛ آن را به battery آینده افزوده‌ایم، نه اینکه اجرای کامل snapshot قدیمی را شاملش بدانیم.
- `run_firmware` روی سورس آن زمان: sender ‏**470/0** هر دو حالت، parser ‏**356/0**؛ handshake ‏**82/0** شامل دو شاهد Scope بالا، START/STOP ‏**64/0** و mutation ‏**6/6**؛ Scope wiring ‏**4/4** و guard هشدار tail بعد از کنترل عدم بازنویسی hint اجرای فعال ‏**4/4**. این guard رفتاریِ source/منفی است، نه آزمون scheduler واقعی WPF. اینها شبکه، Windows یا برد نیستند.
- Native pure ‏**662/0**، fake-WPF ‏**1147/0**، سه mutant مستقل **3/3** و اتصال handler با negativeها **3/3**؛ WPF واقعی و hardware نیستند.
- battery ترتیب‌دار بر snapshot ثابت با **113/113 مرحلهٔ exit صفر** و static داخلی **538/538** گذشت. manifest شامل ۲۷۴۳ مسیر و SHA256 ‏`1414611fb5a528bba1a7552a45c83514d75cf92dd94175e6ca276cd26bb8cf6f` است؛ در `~/sessionwork/r487-final-snapshot` و خروجی `~/sessionwork/r487-final-battery` در زمان تست، با بازبینی هش دست‌نخورده بود. snapshot پیش از دریافت `error.txt` تازه و ویرایش‌های آخر بود؛ از جمله `triage_log.py`، guard R166 و runner battery پس از snapshot تغییر کردند و یک guard تازه اضافه شد. Scope پس از snapshot یک کامنت و محافظ hint هنگام `_running` گرفت. پس 113/113 را اجرای بایت‌به‌بایت checkout نهایی ندانید؛ guard جدید **6/6**، R166 روی checkout و Scope **4/4** جداگانه پاس شدند. پس از تغییر Scope، type-check مصنوعی **123 فایل C# با 53 partial ساختگی XAML** و metadata ثالث پاس شد؛ build یا اجرای Windows نیست. فایل‌های scratch ممکن است بعداً باقی نمانند؛ دستور بازسازی در playbook و READMEهاست.

## ۶. باقیمانده

اول: dump/stack هم‌زمان، بررسی راه‌اندازی WER در ویندوز و مقایسهٔ کنترل‌شدهٔ مسیر rendering بدون تحمیل تست؛ علت fatal تا آن زمان نامعلوم. سپس طراحی/اجرای freeze اتمیک با گزارش خطا و وضعیت conversion/DMA/cache/NDTR و ring laps، protocol versioned و EOS، host reorder/drain با محدودیت و epoch، حفظ tap/pump/recorder تا تحویل واقعی و آزمون‌های شکست و برد. همچنین پنج aggregate هشت‌بیتی، RAM/map/throughput و packing مشاهده‌شده روی سخت‌افزار، SPI معمولی و پرسرعت/RLE، Scope/recorder/trigger، MSO/Measurement/Signal Lab و FFT/STFT فعال‌اند. فقط 3D رباتیک معوق است؛ SciChart و rollback محفوظ. برد فعلی فقط Port H؛ Port D و خطوط بی‌اتصال خاموش و پشتیبانی نرم‌افزاری ۱۶ خط حفظ شود.

</div>
