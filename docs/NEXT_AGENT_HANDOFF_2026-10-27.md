**آخرین گزارش کاربر، ۲۰۲۶-۱۰-۲۸:** پس از دستورهای `PSD-F1`، `ERES-F1` و `LCR-D1` گفت «خب در کل اکی، بریم ادامه فازها». گزارش کلی پذیرفته است، اما commit، تعداد و اجرای منفرد، seam یا برد مشخص نیست؛ جزئیات برای هیچ کارت ساخته نشود. تست‌های تعاملی همچنان در صف و فقط در صورت درخواست کاربر ارائه شوند.

**ادامهٔ جاری — bridge تک‌کانالهٔ v1، `CAP-G2`:** snapshot خصوصی ledger، تبدیل `ToAnalog` را برای wrapper تک‌آنالوگ دست‌نخورده typed می‌کند؛ حذف، تغییر یا افزودن بعدی ledger بدون ساخت wrapper تازه رد می‌شود و Welch seam داخلی معلوم را می‌شکند. raw مبهم v2/v3 به کانال حدس زده نمی‌شود؛ SaveUnified برای وضعیت v1 ناممثل همچنان رد می‌شود. **شواهد:** red نسخهٔ قبلی **272/19**؛ capture مصنوعی جدید **291/0** (۱۶۱ case skipped)، oracle با projection **1440/1440**، هفت fixture در دو API پایتون **7/7**، SDK با NumPy **29/29**، static دوپردازه **474/474** و compile مستقیم net472 غیر-WPF؛ Windows/WPF یا برد اجرا نشد. ده mutation اجرایی منتخب و baseline هر ۱۱ مورد، و ۱۴ mutation static کشف شدند؛ دو mutation اجرایی به خطای uncaught در همان case منتهی شدند. checksum هدر را نمی‌پوشاند، نبود ledger اثبات نبود گسست نیست و تغییر هم‌زمان یا درجا در sample array اتمیک/قابل‌تشخیص نیست. در replay مصنوعی، فایل v1 با seam و فایل تمیز frame یکسان دادند و شمارندهٔ gap صفر ماند؛ v3 دیجیتال seamدار نیز مثل فایل تمیز پخش شد. Eye، Measurement و MSO هم در بازبینی منبع ممکن است seam را دور بزنند؛ اینها هنوز اصلاح/پذیرفته نشده‌اند. کارت `CAP-G1` در صف است؛ جزئیات [`CAPTURE_GAP_LEDGER_2026-10-28.md`](CAPTURE_GAP_LEDGER_2026-10-28.md). فازهای ۱–۴ باز و SciChart محفوظ است. `verify_checkout.py` دیگر دستور reset به شاخهٔ قدیمی پیشنهاد نمی‌کند؛ fixture قدیمی static که می‌توانست فایل همنام را حذف کند به پوشهٔ موقت اختصاصی منتقل شد (تست ایزوله **2/2**).

**ادامهٔ جاری — S1P محدود در فاز ۴.۲:** از آخرین امپدانس منتشرشده با Z0 مثبت و صریح، S11 یک‌پورتی با ASCII/RI و منشأ freezeشده صادر می‌شود؛ Rref سری، Z0 نیست و FRA خام S21 نیست. مدل و تخمین سخت‌افزاری در فایل تفکیک و نبود تضمین کالیبراسیون پورت صریح است. RF مصنوعی **103/0**، decimal **100000/100000**، scikit-rf **2/2 فایل و 12/12 نقطه** و UI control-stub **17/17**؛ Windows/WPF/برد تأیید جزئی ندارند. static دوپردازه **473/473** و پس از تکمیل marker checkout دو guard مربوطه دوباره پاس؛ syntax ‏361 فایل در دو پیکربندی و XML ‏56/56، کامپایل غیر-WPF net472 و Python SDK ‏25/25 موفق‌اند. firmware host عادی/sanitized ‏271/271، FFTA هر backend ‏27/27 و port stub عادی/sanitized ‏187/187؛ اینها ARM/برد نیستند. اجرای گسترده با حذف TCP: **3586/2، exit 1**، دو شکست مسیر Windows؛ FFT بومی/ScriptHost خارج از scope محیط مصنوعی. [`TOUCHSTONE_S1P_2026-10-28.md`](TOUCHSTONE_S1P_2026-10-28.md)، کارت `S1P-F1` فقط در صف. فاز ۴.۲ و S2P/Smith/Polar، فازهای ۱–۴ و پذیرش آنها بازند؛ SciChart محفوظ، فاز ۵ شروع نشده و SPI پرسرعت به ایجنت‌های دیگر واگذار است.

**ادامهٔ جاری ۲۰۲۶-۱۰-۲۸ — اصلاح عددی divider در LCR:** clamp قبلی در H≈1 امپدانس پایین ساختگی می‌داد؛ اکنون H=1 و `|1−H|²<1e−9` با پیام صریح رد می‌شوند، نه اینکه مقدار جعلی گزارش شود. تبدیل مختلط و قدرمطلق مشترک `Impedance` به‌صورت scaleشده و پیام حفظ sweep قبلی در UI اضافه شدند. RF مصنوعی **79/0**، دو oracle مختلط و قدرمطلق هرکدام **100000/100000** و UI control-stub **6/6** است؛ full synthetic **3561/2** با دو شکست مسیر Windows و exit 1، TCP/native FFTA skipped است. Windows/WPF/برد و دقت فرانت‌اند هنوز تأیید نشده‌اند. [`IMPEDANCE_DIVIDER_2026-10-28.md`](IMPEDANCE_DIVIDER_2026-10-28.md) و کارت در صف `LCR-D1`؛ static کامل با runner دوپردازه **472/472** شد، نه اجرای CLI ترتیبی. Rref سری با Z0 یکی نیست و نسبت FRA عموماً S21 نیست؛ در زمان آن یادداشت Touchstone پیاده نشده بود؛ اکنون فقط S1P محدود بالا وجود دارد و S2P/Smith/Polar بازند.

**ادامهٔ جاری، ۲۰۲۶-۱۰-۲۸ — ERES فایل‌محور، نه ERES کامل:** snapshot محدود فایل تک‌آنالوگ v1 با میانگین کامل بلوک، split در seam، محاسبهٔ rate/center/tail و CSV فقط با نام جدید اضافه شد. Core مصنوعی بخش اسکوپ **553/0**، مقایسهٔ مستقل SciPy **12/12** و control-stub واقعی handlerها **20/20** است؛ اجرای گستردهٔ مصنوعی **3537/2** با دو شکست وابسته به مسیر Windows، TCP/native FFTA skipped و exit 1 بود. fixture واقعی سینوسی در K=16 به 62 بلوک و tail هشت نمونه رسید. Windows/WPF، فایل seamدار واقعی و Live آزموده/تکمیل نشده‌اند. جزئیات و محدودیت‌های عددی در [`ERES_2026-10-28.md`](ERES_2026-10-28.md) و کارت بدون درخواست فوری `ERES-F1` در صف است. فهرست static با runner دوپردازه **471/471** پاس شد؛ CLI ترتیبی جداگانه اجرا نشد؛ وضعیت git را جدا بخوانید. فازهای ۱–۴، از جمله Live، time-gated FFT، pyramid، power، SIMD و پروتکل/packaging بازند؛ SciChart تا پذیرش آنها محفوظ است و فاز ۵ آغاز نشده است.

**آخرین وضعیت، پس از گزارش کلی کاربر و Welch — ۲۰۲۶-۱۰-۲۷:** کاربر پس از کارت‌های Port H گفت «تست‌ها اکی هست، بریم ادامه فازها»؛ commit، تعداد و اینکه seam/برد اختیاری اجرا شده یا نه معلوم نیست. این گزارش را به جزئیات اختراع‌شده تبدیل نکنید. `WelchPsd` و snapshot محدود فایل تک‌آنالوگ v1، پنجرهٔ PSD و CSV سپس اضافه شدند: بخش FFT روی runtime مصنوعی **661/0** با FFTA native skipped، مرجع SciPy **9/9** و کنترل‌ساختگی UI **16/16**. Windows/WPF بعد از Welch گزارش نشده است. Live PSD عمداً رد می‌شود چون ring می‌تواند دادهٔ قبل از تغییر provenance/rate را نگه دارد و اندازهٔ پنجرهٔ triggered جدا از کپی خوانده می‌شود. طراحی snapshot هم‌نسل، scope time-gated FFT و ERES، همچنین سایر کارهای فازهای ۱–۴ بازند. شرح در [`WELCH_PSD_2026-10-27.md`](WELCH_PSD_2026-10-27.md) و کارت تعاملی در `TEST_QUEUE.md` است؛ SciChart تا پذیرش ۱–۴ حفظ می‌شود، فاز ۵ هنوز شروع نشده و tooltip فارسی فاز ۶ مستقل است. وضعیت commit/push را از git بخوانید و فقط شاخهٔ `arena/bd917ae7-projech-ocsfft` مجاز است.

**تصمیم و گزارش جدید کاربر — ۲۰۲۶-۱۰-۲۷:** کارت‌های **CAN-M1** و **LA-A5-S** را پاس گزارش کرده است؛ جزئیات build/commit آن اجرای تعاملی و رفتار سخت‌افزار از این گزارش به‌تنهایی معلوم نیست. برد STM32 فعلی برای LA فقط `D0..D6` روی `PH8`, `PH9`, `PH11..PH15` دارد؛ `PH10` خروجی PWM است و Port D و `D7..D15` برای این پروفایل بازنشسته‌اند. فایل/session و کاتالوگ نرم‌افزار همچنان ۱۶خطی‌اند؛ دسترسی display/decode با قابلیت برد تقاطع می‌شود و این محدودیت به‌تنهایی بیت‌های خام را حذف نمی‌کند. خروجی aligned در MSO یک نمای مشتق‌شده است، نه کپی کامل capture. برد آینده فقط با descriptor صریح می‌تواند خط‌های بیشتر را فعال کند؛ وقتی نگاشت گروهی آن معلوم نیست، انتخاب گروه ناقص حدس زده نمی‌شود. گزارش عمومی بعدی، نسخهٔ firmware یا اجرای احتمالی flash/برد را مشخص نکرده است.

**شواهد محلی پروفایل (نه Windows/WPF/برد):** firmware host عادی و sanitizer هرکدام **271/271**، FFTA هر backend **27/27**، port stub عادی و sanitizer هرکدام **187/187**؛ تست محدود Core با runtime مصنوعی **17/17** و transport/fake **140/0** با exit صفر؛ probe استخراجی متدهای LA **11/11**، کنترل‌های پروفایل LA **4/4**، MSO/math و تخمین ظرفیت **10/10**، محافظ export فایل MSO **7/7** و navigator **5/5** با کنترل‌های ساختگی. Roslyn چهار هدف غیر-WPF را با referenceهای net472 کامپایل کرد (254/15/4/1 فایل)، 349 فایل C# از نظر syntax و 54 XAML از نظر XML درست بودند؛ Python SDK **25/25**. اجرای گستردهٔ Core روی runtime مصنوعی لینوکس **3475 پاس، 2 خطای مسیرهای Windows** داشت؛ TCP و FFTA native اجرا نشدند و ScriptHost در شاخهٔ net10 غیرفعال بود. اینها MSBuild، WPF، ARM، فلش یا capture واقعی نیستند. اجرای ترتیبی static پیش از تطبیق محافظ‌های تاریخی **464/470** بود؛ شش محافظ اصلاح‌شده جداگانه **6/6** پاس شدند. سپس هر 470 عضو فهرست CHECKS در runner مستقل با دو پردازه **470/470** با exit صفر پاس شد؛ CLI ترتیبی بعد از آن اصلاحات دوباره اجرا نشده است.

**جایگاه:** فازهای ۱–۲ تیک تاریخی دارند اما پذیرش جاری باز است؛ فاز ۳ به integration/seam/UI و بنچ pyramid، switching-power، Welch/time-gated FFT/ERES و SIMD/fallback نیاز دارد؛ فاز ۴ به CAN-FD DBC/live watch، Modbus، تکمیل RF فراتر از S1P محدود، Smith/Polar، regression و packaging و روشن‌شدن دامنهٔ USB FS/LS و تعارض RTL با تصمیم English-only نیاز دارد. SciChart تا تکمیل و پذیرش فازهای ۱–۴ باقی می‌ماند؛ شروع موتور اختصاصی فاز ۵ فقط پس از این gate است. tooltip فارسی فاز ۶ مستقل است. SPI نرخ بالا طبق تصمیم کاربر منتظر گزارش ایجنت‌های دیگر است.

> **گزارش Windows از کاربر — snapshot `d32cd0a`:** `dotnet build -c Debug -p:EnableNet10=true` با App و Charting روی net472 و net10.0-windows موفق شد؛ کاربر `Core self-test — Passed: 3707 Failed: 0` را گزارش کرد. runner/TFM و master/filtered بودن self-test و جمع نهایی console suite از قطعهٔ موجود مشخص نیست. `Start-Process` اجرا شده بود؛ سپس کاربر دو کارت CAN-M1 و LA-A5-S را پاس گزارش کرد. این گزارش تست سخت‌افزار یا تغییرات جدید پروفایل نیست؛ بقیه در [`TEST_QUEUE.md`](TEST_QUEUE.md) محفوظ‌اند. طبق درخواست کاربر، در هر پاسخ موقعیت فازها و کارهای باقی‌مانده را کوتاه یادآوری کنید.
>
> **شواهد تکمیلی پیشین — ۲۰۲۶-۱۰-۲۷:** static کامل روی snapshot `8765448` با exit 0 برابر **469/469**؛ host firmware عادی و sanitizer هرکدام **270/270**، FFTA هر backend **27/27** و port stub عادی و sanitizer هرکدام **187/187**. Roslyn به‌طور مستقل ۲۵۳ فایل Core، ۱۵ فایل Transport، چهار فایل Licensing و یک فایل runner را با referenceهای ‎.NET Framework 4.7.2 کامپایل کرد؛ این compiler probe قابل‌بازتولید است: [`NET472_COMPILE_PROBE.md`](NET472_COMPILE_PROBE.md). این **build MSBuild/Windows یا اجرای self-test/WPF نیست**. SciChart تا پذیرش فازهای ۱–۴ حفظ می‌شود؛ بررسی SPI فرکانس بالا به ایجنت‌های دیگر واگذار شده و نباید مانع این کار شود. وضعیت فعلی شاخه و commit/push را از git بخوانید.
>
> **تازه‌ترین ادامهٔ ۲۰۲۶-۱۰-۲۷ — CAN و آزمون گسترده:** M/mN ساده با یک selector برای فریم کلاسیک پیاده شد؛ scale/offset انتخابگر باید 1/0 باشد، فقط شاخهٔ فعال برمی‌گردد و unknown فقط ردیف‌های مشترک/selector را می‌دهد. multiplex تو‌در‌تو، `SG_MUL_VAL_`, `SIG_VALTYPE_`, DBC/CAN-FD و live watch هنوز باز یا صریحاً رد می‌شوند: [`CAN_DBC_LIMITS.md`](CAN_DBC_LIMITS.md). مقایسهٔ مستقل با cantools برابر **16000/0**؛ بخش CAN در Core آزمایشی لینوکس **81/0** و متد UI با fake برابر **9/0** شد، نه WPF. اجرای کامل static روی snapshot کد `8765448` با exit 0 برابر **469/469** بود. ابزار و مستندات بعدی جداگانه بررسی شدند؛ این عدد فقط به همان snapshot آزمایش‌شده نسبت داده می‌شود. اجرای گستردهٔ Core آزمایشی با کد CAN جدید **3459 پاس و 2 شکست** داشت: هر دو به fixture مسیر ویندوز در لینوکس مربوط‌اند؛ TCP عمداً از این runner موقت حذف شد چون `TcpListener.Stop` حتی در برنامهٔ مستقل روی runtime محلی گیر کرد؛ FFT بومی و ScriptHost هم skip بودند. اینها Windows build/self-test یا پذیرش فاز نیستند.
>
> **به‌روزرسانی جدیدتر ۲۰۲۶-۱۰-۲۷ — build و فازهای ۳/۴:** parser واقعی Roslyn، نبودِ ویرگول در initializer فایل `PowerAnalysis.cs` را در نسخهٔ قبلی پیدا کرد؛ اصلاح شد و ۳۴۷ فایل C# از نظر syntax بدون خطا شدند، ولی این **build کامل یا type-check WPF نیست**. guard هدفمند R77 عمداً با نسخهٔ خراب red و پس از اصلاح green شد. harness محدود شامل power موجود، CAN/FD مصنوعی، persistence و envelope برابر **722/0** است؛ Windows full SelfTest، WPF، ARM و برد همچنان انجام نشده‌اند. index فاز ۳.۱ فقط snapshot و بدون اتصال UI/seam است: [`ENVELOPE_PYRAMID_PROBE.md`](ENVELOPE_PYRAMID_PROBE.md). خطای signed 64-bit DBC رفع و موارد خارج ظرفیت صریح رد می‌شوند؛ multiplex پیشرفته/CAN-FD DBC/live watch همچنان بازند: [`CAN_DBC_LIMITS.md`](CAN_DBC_LIMITS.md). اجرای static مورد اشارهٔ این یادداشت قدیمی متوقف شده بود؛ نتیجهٔ اجرای کامل بعدی برای `8765448` در یادداشت بالایی ثبت شده است. SciChart محفوظ است؛ SPI فرکانس بالا همچنان به ایجنت‌های دیگر واگذار است.
>
> **به‌روزرسانی جدیدتر ۲۰۲۶-۱۰-۲۷ — persistence:** `.enfcap` برای capture دارای seam نسخهٔ ۳ و `.enfla` برای raw شناخته‌شده یا seam نسخهٔ ۲ می‌نویسد؛ نسخه‌های قدیمی‌تر همچنان خوانده می‌شوند و reader قدیمی نسخهٔ جدید را رد می‌کند. پس از round-trip در fixture تک‌گروهی، seam باقی و match کاذب I²C صفر است. فایل‌های عمداً خراب با checksum صحیح نیز به‌علت seam/count نامعتبر رد شدند. C#↔Python در capture مختلط چندگروهی تست شده، اما این به‌معنای seam-safe بودن matcher چندگروهی نیست. CSV/VCD مرز یا زمان گمشده را نگه نمی‌دارند؛ جزئیات [`CAPTURE_FORMATS.md`](CAPTURE_FORMATS.md). مسیرهای واقعی session و فیلتر از منبع UI با controls ساختگی probe شده‌اند، ولی **build/اجرای Windows/WPF و برد انجام نشده**. کاربر اعلام کرده الزام اتصال برد پیش از اجرا برطرف شده است؛ مشکل SPI فرکانس بالا نیز طبق دستور او به ایجنت‌های دیگر واگذار است. فازهای ۳–۴ و gate پذیرش هنوز بازند و SciChart تا آن زمان حفظ می‌شود.
>
> **تکمیل جدیدتر همین نشست، ۲۰۲۶-۱۰-۲۷:** گزینه‌های راهنمای هر decoder مستقل و در session ذخیره می‌شوند؛ I²S/PS/2 bit guide مبتنی بر لبهٔ clock دارند، ولی ردیف‌های آنها پس از seam هنوز اثبات نشده است. UI اتصال دیرهنگام COM مشترک و حفظ rack را پیاده می‌کند؛ handshake حاوی STOP/SET_NET است و وضعیت Faulted retry صریح می‌خواهد. سقف producer می‌تواند bitهای انتهایی Live را حذف کند؛ هشدار می‌دهد و zoom آن را برنمی‌گرداند. harness محدود C# ‏529/0، `BoardSessionProbe` با دستگاه ساختگی 20/0، و `DecoderGuideProbe` بدون WPF برابر 11/0 است؛ اینها Windows build/WPF/برد/ARM/flash نیستند. کارت‌های باز LA-A1–LA-A8 و جزئیات در `TEST_QUEUE.md` و `LOGIC_ANALYZER_AUDIT_2026-10-27.md` است. دستورات اجرای دو probe با SDK ‏.NET 10: `dotnet run --project tools/BoardSessionProbe` و `dotnet run --project tools/DecoderGuideProbe`. فقط شاخهٔ جاری `arena/bd917ae7-projech-ocsfft` مجاز است؛ وضعیت commit/push را از git بخوانید.
>
> **یادداشت تکمیلی نشست بعدی، ۲۰۲۶-۱۰-۲۷:** گزارش و شواهد جدید در [`LOGIC_ANALYZER_AUDIT_2026-10-27.md`](LOGIC_ANALYZER_AUDIT_2026-10-27.md) و کارت‌های باز LA-A1 تا LA-A6 در [`TEST_QUEUE.md`](TEST_QUEUE.md) است. شاخهٔ تخصیص‌یافتهٔ فعلی `arena/bd917ae7-projech-ocsfft` است؛ راهنمای تغییر شاخهٔ قدیمی در متن زیر تاریخی است. وضعیت commit/push را از git بخوانید؛ Windows/WPF/ARM build/flash/برد تأیید نشده‌اند. SPI، I²C/SMBus و UART/Modbus/LIN در تست محدود نسبت به seam محافظ دارند؛ UART پس از گسست عمداً تا idle کافی منتظر می‌ماند. تریگر روی seam، poll gap، fallback واقعی، stall و ترتیب/overflow push با fake تست شده؛ در push به‌دلیل firmwareهای قدیمی، هر loss محافظه‌کارانه capture/Live را متوقف می‌کند. firmware در raw overrun اکنون queue و raw tail مبهم را دور می‌ریزد؛ count زمانی تخمینی است و برد هنوز فلش نشده. Live context ابتدای پنجره را فقط اگر نمونهٔ قبل موجود باشد حفظ می‌کند؛ matcher فقط در یک گروه دیجیتالِ بدون analog seam حافظه را رعایت می‌کند. save/load واقعی `.enfcap` نشان داد seam حذف و match کاذب دوباره ممکن است؛ persistence، session-ID مخصوص push، سایر decoderها و provenance چندگروهی بازند. CS مرز bit-cell نیست؛ شروع SPI با CS فعال یا بدون CS فقط هشدار alignment دارد.

# انتقال کار به ایجنت بعدی — 2026-10-27

> این سند خلاصهٔ معتبرِ وضعیت همین شاخه در زمان بستن سشن است. تاریخچهٔ قدیمی در `docs/SESSION_LOG.md` و برنامهٔ کلی در `docs/ROADMAP.md` باقی است؛ برای تصمیم‌های جاری، این سند و کارت تازهٔ `docs/MANUAL_TESTS.md` را مقدم بدانید.

## 1) نقطهٔ شروع قطعی

- مخزن: `hamid-enf/Projech_OcsFFT`
- شاخهٔ فعال و مجاز این نشست: `arena/bd917ae7-projech-ocsfft`؛ شاخهٔ `main` را تغییر ندهید. نام شاخه‌های دیگر در ادامه صرفاً تاریخچه است.
- baseline تاریخی این متن `186329c24cf2ecc3b5ad7e99eeeecb0a542a773f` است؛ وضعیت فعلی commit/push و تغییرات همین نشست را از `git status` و `git log -1` بخوانید.
- تاریخ: 2026-10-27. زبان پاسخ و اسناد کاربر: فارسی؛ عبری ننویسید.
- کاربر build و self-test ویندوز را اجرا می‌کند. این محیط Windows/MSBuild و SDK سراسری ندارد؛ runtime و Roslyn محلی فقط probe مصنوعی و کامپایل محدود می‌دهند. build یا قبولی Windows را بدون گزارش صریح کاربر اعلام نکنید.

## 1a) زمینهٔ کوتاهِ commitهای اخیر شاخه

- `R188b`: ارتقای `MsoSignalPeeler` برای حذف sideband متقارن/interferer (جزئیات کامل در commit/docs تاریخی).
- `R189/R189a/R189b`: کانال‌های Logic Analyzer، masked RLE و trigger، اصلاح build، و صف encoder زمان‌بندی‌شده با 11 پروتکل.
- `R190/R191/R192`: preview چرخه/bit در Encoder و طراحی‌های front-end، شماتیک‌ها و chart-restore.
- `R193`: bounded live decode/chart restore، telemetry نرخ LA، average/sample-rate synchronization، Manchester phase و جداسازی restore چارت‌ها.
- `R194`: average multi-cycle frequency + synthetic fast-SPI، SPI bit-cell annotations، fix خطای tooltip و self-test suffix.
- این فهرست زمینه است، نه گزارش قبولی end-to-end؛ هر acceptance باید از build/run واقعی بیاید.

## 2) هدف جاری کاربر

راهنمای بصری Logic Analyzer را به‌صورت مشابه Encoder تکمیل کنید: باندهای word/byte، مرزهای خط‌چین bit-cell، مقدارهای 0/1 و mapping درست به lane/pin هر نمونهٔ decoder. هر مرز و bit-cell باید از timing معتبر همان پروتکل بیاید؛ تقسیم یکنواخت span یک annotation یا حدس از طول word ممنوع است. هم‌زمان سه موضوع را دنبال کنید: اندازه‌گیری فرکانس، تنظیمات/دیکد SPI و مرزهای bit. telemetry یا آینهٔ نرم‌افزاری به‌تنهایی اثبات صحت capture سخت‌افزاری نیست.

## 3) وضعیت پیاده‌سازی فعلی

### انجام‌شده در `186329c`

- `LogicAnalyzerWindow.xaml`: سه گزینهٔ `Word spans`، `Dashed bit grid` و `0/1 bit values`؛ هر سه به‌طور پیش‌فرض روشن‌اند.
- `LogicAnalyzerWindow.xaml.cs` و `DigitalLaneChart.xaml.cs`: اتصال گزینه‌ها به chart، تفکیک `LaneBand.IsBitCell`، نمایش/مخفی‌کردن باندها و labelها، و خطوط مرزی خط‌چین کم‌رنگ‌تر برای bit-cell. باندهای word از annotationهای decoderها می‌آیند و lane از `annotation.Lane` گرفته می‌شود.
- `DecoderResult.BitAnnotations` از word annotations جدا مانده تا تعداد/معنای ردیف‌های جدول تغییر نکند.
- Bit-cell دقیق فعلاً برای SPI، UART، Modbus RTU/ASCII، LIN، I2C و SMBus تولید می‌شود. UART-family از تنظیمات واقعی baud/data/parity/stop و byte engine مشترک استفاده می‌کند؛ I2C از لبه‌های واقعی SCL استفاده می‌کند و باند روی SDA قرار می‌گیرد. SPI timing موجود از مسیر قبلی حفظ شده است.
- برای decoderهای دیگر هنوز پوشش bit-cell اثبات/تکمیل نشده است (از جمله CAN/CAN FD، DMX، I2S، JTAG، Manchester، NEC IR، OneWire، Parallel Bus و PS/2). فعلاً word span عمومی است؛ برای این decoderها bit boundaries نسازید مگر timing معتبر و regression test به دست آید.
- self-testهای UART و I2C برای label/timing دقیق اضافه شده‌اند؛ اجرای C# آن‌ها هنوز گزارش نشده است.
- توضیح XML اصلی پیش از `DigitalLaneChart.SetDecoderBands` بازگردانده شده است.

### پیشرفت مرتبط R193/R194 که باید حفظ شود

- R193 به Logic Analyzer اندازه‌گیری میانگین چند سیکل و diagnostics نرخ/داده اضافه کرد؛ mirrorهای قبلی ابزار نمونه‌گیری دوره‌ای نشان می‌دهند که مثلاً در 10 MS/s، دوره‌های 16/17/17 نمونه میانگین 600 kHz می‌دهند، درحالی‌که اندازه‌گیری تک‌دوره‌ای می‌تواند 625 kHz یا 588.235 kHz نشان دهد.
- R194 مسیر fast-SPI مصنوعی 250 kHz را در 1 MS/s و 2 MS/s با 2/4 نمونه به‌ازای هر سیکل بررسی می‌کند و SPI bit-cell annotation را اضافه کرده است.
- کاربر قبلاً 3489 پاس و 1 شکست گزارش کرد؛ هر دو نرخ 2 ردیف دادند. شکست assertion بود: MISO printable byte به صورت `0x3C '<'` چاپ می‌شود. انتظار در `10d66bf` اصلاح شد، اما اجرای مجدد کاربر پس از آن هنوز تأیید نشده است.
- build ویندوز قبلی در `DigitalLaneChart.xaml.cs` با `CS0023` شکست خورد؛ `+` اضافی در `65096c0` اصلاح شد. build پس از آن و پس از `186329c` هنوز تأیید نشده است.
- علت رفتار SPI روی سخت‌افزار واقعی، نرخ‌های بالا یا احتمال از دست رفتن نمونه‌ها معلوم نیست. برای بررسی لازم است capture خام، sample rate گزارش‌شده، SCLK/CS، lane mapping، CPOL/CPHA، word bits و diagnostics همان run دریافت شود.
- R186 در firmware/host شامل double-buffer DMA و buffering است؛ این طراحی به‌تنهایی تضمین نمی‌کند که روی سخت‌افزار هیچ نمونه‌ای از دست نرود. اثبات باید از bench/capture خام و شمارنده‌های قابل‌مقایسه بیاید.

## 4) اعتبارسنجی انجام‌شده و انجام‌نشده

در sandbox، برای commit کد:

- `python3 tools/mirrors/mirror_r193_acquisition_quality_and_la_chart.py` — PASS (آینهٔ static؛ runtime/C# را اثبات نمی‌کند).
- XML parse برای `LogicAnalyzerWindow.xaml` — PASS.
- `git diff --check` — PASS.
- build کامل WPF و C# self-test — اجرا نشده؛ ابزار .NET حاضر نیست.
- UI و capture سخت‌افزاری — تأیید نشده.

از کاربر بخواهید ابتدا `git pull` کند، در VS2022 فایل `OcsFFT_Solution/OcsFFT.sln` را Rebuild کند، سپس self-test کامل را اجرا و شمار کل/شکست‌ها یا فقط بلوک `FAILURES` را بفرستد. چون در `186329c` دو assertion جدید اضافه شده، تعداد نهایی را حدس نزنید؛ عدد واقعی کنسول را ثبت کنید.

## 5) شروع پیشنهادی برای ایجنت بعدی

1. پیش از هر تغییر `git status --short --branch` و `git log -5 --oneline` را بررسی کنید؛ ابتدا این سند، `docs/SESSION_LOG.md`, `docs/TEST_QUEUE.md`, `docs/MANUAL_TESTS.md` و `docs/ROADMAP.md` بخوانید.
2. اگر کاربر build/self-test ویندوز فرستاده، اول failure block را دقیق triage کنید؛ build را خودتان ادعا نکنید. خطای `CS0023` قدیمی در commit `65096c0` اصلاح شده، پس اگر بازگشت باید بررسی شود که checkout واقعاً روی commit جدید است.
3. ادامهٔ bit-cell coverage را decoder به decoder انجام دهید: timing source واقعی را پیدا کنید، pin/lane mapping را بررسی کنید، تست‌های timing و label اضافه کنید، سپس فقط mirrorهای مرتبط را اجرا کنید. برای decoder بدون edge/sample boundaries معتبر، فقط word span باقی بماند.
4. فرکانس: مقدار average را با محاسبهٔ دستی چند دوره‌ای بسنجید و یک دوره را با میانگین اشتباه نگیرید. نرخ اکتساب نرم‌افزار را مدرک صحت سخت‌افزار نخوانید.
5. SPI واقعی: در صورت امکان capture خام/فایل و تنظیمات دقیق بگیرید؛ پیش از تغییر تنظیمات یا الگوریتم، نرخ SCLK، تعداد نمونه در هر سیکل، CS، polarity/phase، pin map و chunk boundaries را مستند کنید.
6. فقط روی `arena/ffea5d39-projech-ocsfft` کار کنید. پیش از staging/commit/push diff مربوط را جداگانه مرور کنید؛ reset/checkout و `git add -A` یا staging کلی نکنید. اگر push لازم شد، فقط `git push origin arena/ffea5d39-projech-ocsfft`.

## 6) پرامپت آماده برای سشن بعدی

```text
ادامهٔ کار را از docs/NEXT_AGENT_HANDOFF_2026-10-27.md آغاز کن و حتماً docs/SESSION_LOG.md، docs/TEST_QUEUE.md، docs/MANUAL_TESTS.md و docs/ROADMAP.md را هم بخوان. فقط روی شاخهٔ arena/ffea5d39-projech-ocsfft کار کن؛ main را تغییر نده.

کار جاری: تکمیل راهنمای Logic Analyzer (word spans، bit boundaries خط‌چین، مقدار 0/1 و mapping به lane/pin decoderها) با timing واقعی هر پروتکل. هیچ bit-cell را با تقسیم حدسی span annotation تولید نکن. در commit 186329c گزینه‌های UI اضافه شده و timing-based BitAnnotations برای SPI، UART، Modbus، LIN، I2C و SMBus وجود دارد؛ سایر decoderها هنوز باید audit شوند. اول وضعیت build/self-test ویندوز را از من بپرس/بررسی کن و failure را دقیق رفع کن؛ این sandbox dotnet ندارد، پس build را ادعا نکن.

هم‌زمان این سه محور را نگه دار: (1) frequency measurement در نرخ‌های غیرصحیح نمونه‌برسیکل—average چند سیکل را از عدد تک‌دوره‌ای جدا کن؛ (2) تنظیمات و دیکد SPI—علت مسئلهٔ سخت‌افزار واقعی هنوز نامشخص است و باید برای triage capture خام و تنظیمات کامل بگیری؛ (3) مرزهای bit—فقط timing معتبر پروتکل. telemetry/mirror را اثبات صحت capture نخوان. R194 در 10d66bf assertion printable suffix را اصلاح کرده، اما self-test پس از آن هنوز از طرف من تأیید نشده؛ 186329c دو assertion جدید UART/I2C دارد، پس count را حدس نزن.

ابتدا git status/log و diff را بررسی کن؛ تغییرها را کوچک و پروتکل‌محور نگه دار، self-test و mirror مرتبط اضافه/اجرا کن، محدودیت build را شفاف بنویس. قبل از commit/push فایل‌های مربوط را جداگانه مرور و فقط همان‌ها را stage کن؛ reset/checkout و git add -A نکن. پاسخ و گزارش فارسی باشد، عبری ننویس.
```

## 7) نکته دربارهٔ اسناد قدیمی

`Agent_reports*`, `ReportClaude*`, `MyResponsev.txt` و گزارش‌های بنچ R282 فایل‌های تاریخی/خام‌اند؛ آن‌ها را بازنویسی نکنید و محتوای قدیمی را به‌عنوان وضعیت امروز تکرار نکنید. این سند به‌همراه Session Log، Roadmap، Task Ledger، Test Queue و Manual Test Card نقطهٔ ورود فعلی است.
