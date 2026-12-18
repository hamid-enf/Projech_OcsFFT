# تحقیق تاپ-۲۰ نرم‌افزار شبیه‌سازی مدار — مبنای «Power Schematic Lab»

> تاریخ: ۲۰۲۶-۱۲-۱۷ · روش: ۱۸ دسته جستجوی وب + مرور منابع دست‌اول (صفحات رسمی
> سازندگان، مستندات، مقایسه‌های مستقل) · وضعیت: سند زندهٔ تحقیق برای مرحلهٔ
> «ایجاد آزمایشگاه جدید».
>
> هدف تحقیق (به تصریح مالک): آزمایشگاهی بسازیم که مدارهای طراحی‌شده در
> ‏Altium Designer را بتوان اینجا طراحی و شبیه‌سازی کرد و رفتار نزدیک به
> واقعیت را دید؛ تمرکز اول روی ‏**‏مدارات تغذیهٔ خطی و سویچینگ** (و
> ترانسفورماتوری)، دامنهٔ ‏**‏آنالوگ**‏، خروجی ‏**‏شماتیک ۲بعدی** — بدون برد و بدون
> حالت سه‌بعدی. آیسی‌های دیجیتال مجازند اما هدف اول نیستند؛ قطعات
> قابل‌برنامه‌ریزی (‏STM32، آردوینو و…) فعلاً خارج از دامنه‌اند.

---

## خلاصهٔ اجرایی — دوازده اصل استخراج‌شده از ۲۰ ابزار

۱. **‏هیچ شبیه‌سازی بدون مدلِ خوب، دقیق نیست.** دقت به‌دست‌آمده تابع کیفیت
   مدلِ فروشنده، پارازیتیک‌ها، دما و تلرانس است — نه تابع رابطِ کاربری.
   واقع‌بینانه‌ترین هدف: «دقت در حدِ مدل»، نه ادعای درصدی سراسری.‏ [2](https://siliconwit.com/education/philosophy-of-science-engineering/models-maps-reality/)

۲. **‏مرجع بازار برای شماتیک+شبیه‌سازی، الگوی ‏Altium است:** شماتیک‌گیری با
   قواعد الکتریکی، موتور ‏SPICE داخل همان شماتیک، داشبورد تنظیم تحلیل
   (Simulation Dashboard)، نمایش موج در همان پنجره، و ‏netlist قابل‌بازبینی.‏ [3](https://www.altium.com/documentation/altium-designer/circuit-simulation?version=22)

۳. **‏سه لایهٔ بازار وجود دارد:** (الف) مجموعهٔ ‏EDA کامل با شبیه‌ساز داخلی
   ‏(Altium، ‏OrCAD، ‏Multisim، ‏Proteus، ‏EasyEDA)؛ (ب) شبیه‌سازهای تخصصی
   ‏(LTspice، ‏QSPICE، ‏TINA-TI، ‏PSpice)؛ (پ) ابزارهای تخصصی توان
   ‏(SIMPLIS، ‏PSIM، ‏PLECS، ‏Simscape). آزمایشگاه ما می‌خواهد «الف + ب» با
   تمرکز تغذیه باشد.

۴. **‏برای تغذیهٔ سویچینگ، دو موتور موازی در صنعت وجود دارد:** موتور
   SPICE-کلاس (دقت گذرا، پارازیتیک، افت‌ها) و موتور ‏PWL/میانگین‌گیر
   ‏(SIMPLIS و ‏PLECS — سرعت و نقطهٔ عملکرد پایدار). هر دو را باید بشناسیم؛
   فاز اول ما ‏SPICE-کلاس است.‏ [2](https://www.simplistechnologies.com/product/simplis) [5](https://www.wolfspeed.com/knowledge-center/article/selecting-between-wolfspeeds-design-tools/)

۵. **‏تحلیل‌های «پروفایل محصول» یکسان‌اند در همهٔ ابزارهای جدی:** Operating
   Point، ‏Transient، ‏DC Sweep، ‏AC Sweep، ‏Noise، ‏Temperature Sweep،
   Parametric Sweep. آنچه ‏PSpice را متمایز می‌کند لایهٔ آماری است: Monte
   Carlo، ‏Worst-Case، ‏Sensitivity، ‏Smoke (استرس) و ‏Optimizer.‏ [3](https://www.cadence.com/en_US/home/resources/datasheets/pspice-advanced-circuit-simulation-ds.html)

۶. **‏شبیه‌سازهای رایگانِ امروز جدی‌اند:** LTspice و ‏QSPICE رایگان و
   صنعتی‌اند؛ ‏ngspice موتور متن‌بازِ پشتهٔ ‏KiCad و ‏EasyEDA Pro است؛
   ‏Micro-Cap بعد از تعطیلی شرکت رایگان شد. گزینهٔ موتور ما بین اینهاست.‏ [1](https://www.hackster.io/news/qorvo-s-qspice-is-a-free-next-generation-mixed-mode-spice-simulation-tool-bd3222ea0e77) [3](https://qucs-s-help.readthedocs.io/en/latest/welcome/what-is-qucs-s.html)

۷. **«رایگان» ≠ «متن‌باز»:** ‏QSPICE رایگان است اما مجوز انتشار/ادغام
   نمی‌دهد؛ ‏Xyce و ‏ngspice مجوز ‏GPL دارند؛ ‏Falstad هم ‏GPL است. برای ادغام
   در محصول خصوصی، باید مسیر «فرایند جداسازی‌شده» یا «موتور خودمان» را
   انتخاب کنیم.‏ [3](https://www.cloudspress.com/qorvos-qspice-circuit-simulator-features-commercial-use-and-requirements/) [1](https://xyce.sandia.gov/about-xyce/)

۸. **‏الگوی ‏UX برنده‌ها دو قطبی است:** سمتی مثل ‏Altium/Multisim —
   شماتیک سلسله‌مراتبی، کتابخانهٔ عظیم، داشبورد تحلیل؛ سمتی مثل
   ‏EveryCircuit/Falstad — انیمیشن زنده روی خودِ شماتیک. برای محصول ما:
   پایهٔ ‏Altium (جدیت و ساختار) + الهام از انیمیشن‌ها (بازخورد فوری).‏ [1](https://everycircuit.com/) [1](https://www.mrtechking.com/falstad-circuit-simulator/)

۹. **‏الگوی مدل‌سازی فروشنده، قلبِ «همان مدارِ آلتیوم» است:** مدل‌های
   ‏.model/.subckt فروشندگان (‏TI، ‏ADI، ‏onsemi…) زبان مشترک‌اند —
   ‏KiCad، ‏EasyEDA، ‏QSPICE همگی همین‌ها را می‌خورند. سازگاری با همین
   قالب‌ها یعنی سازگاری با دنیای ‏Altium.‏ [2](https://electronicsdesign.au/questions/kicad-spice-simulation-ngspice)

۱۰. **«Convergence Assistant» و راهنمای خطای گسسته، امروز جزء انتظارات
    است:** ‏Multisim دستیار همگرا دارد؛ ‏TI گزینهٔ ‏AutoConverge دارد؛
    همهٔ راهنماها یک چیز می‌گویند: پارازیتیک واقع‌گرایانه + مسیر ‏DC به
    زمین + گره‌های شناور ممنوع.‏ [4](https://www.ni.com/docs/en-US/bundle/multisim/page/topics/simulation-methods.html) [1](http://www.intusoft.com/articles/converg.pdf)

۱۱. **‏گزارهٔ «دقت ۹۹٫۹۹٪» باید تبدیل شود به چهار ضابطهٔ قابل‌اندازه‌گیری:**
    (۱) سازگاری ‏SPICE با مدل‌های فروشنده؛ (۲) گزارش صریح فرض‌ها و
    پارازیتیک‌ها؛ (۳) تحلیل‌های آماری تلرانس/دما؛ (۴) هم‌ارزیِ تأییدشده
    با دو ابزار مرجع روی مدارهای شاخص. جزئیات در سند الزامات.‏ [3](https://ecee.colorado.edu/~ecen5807/hw/hw6/SpiceConvergenceTips.html)

۱۲. **UI مدرن امروز یعنی:** کانواس با الکتریکال‌گرید، جابه‌جایی کشسان
    سیم‌ها، هایلایت نت (‏net) هنگام انتخاب، پروب با یک کلیک روی هر گره،
    پنجرهٔ موج چندردیفی با ‏cursor و اندازه‌گیری، ‏undo/redo سراسری، و
    «Simulation Dashboard» برای هر تحلیل. مرجع: صفحات رسمی ‏Altium و
    ‏Multisim.‏ [2](https://www.altium.com/altium-designer/features/schematic-capture) [1](https://www.ni.com/en/shop/electronic-test-instrumentation/application-software-for-electronic-test-and-instrumentation-category/what-is-multisim/multisim-designers/select-edition.html)

---

## جدول مقایسه‌ای ۲۰ ابزار

| # | نرم‌افزار | دسته | موتور شبیه‌سازی | شماتیک ۲بعدی | برجستهٔ تغذیه | لایسنس/قیمت (حدود، از منابع) |
|---|---|---|---|---|---|---|
| ۱ | Altium Designer | EDA کامل | SPICE داخلی (سازگار ‏PSpice/LTspice/XSpice) | بله — مرجع بازار | تحلیل‌های کامل + Monte Carlo | اشتراکی گران |
| ۲ | Cadence OrCAD PSpice | EDA + شبیه‌ساز | PSpice | OrCAD Capture | Smoke/Optimizer/Parametric Plotter | تجاری (کانال فروش ‏Cadence) |
| ۳ | NI Multisim | EDA آموزشی/حرفه‌ای | SPICE 3f5 + XSPICE | بله | مدل‌های ‏SMPS در نسخه‌های بالا | تجاری؛ سه نسخه |
| ۴ | LTspice | شبیه‌ساز تخصصی | SPICE بهینه‌شدهٔ سویچینگ | بله (ساده) | FRA، ‏steady-state، سرعت | رایگان (‏ADI) |
| ۵ | QSPICE | شبیه‌ساز تخصصی | SPICE بازنویسی‌شده | بله | مدل‌ساز ‏C++/Verilog، مناسب ‏SMPS | رایگان؛ متن‌باز نیست |
| ۶ | TINA-TI | شبیه‌ساز تخصصی | SPICE (TI) | بله | کتابخانهٔ تغذیهٔ ‏TI | رایگان (‏TI) |
| ۷ | SIMetrix/SIMPLIS | شبیه‌ساز تخصصی | SPICE + PWL | بله | POP، ‏AC روی مدل سویچینگ | تجاری از حدود £۱٬۵۰۰ |
| ۸ | PSIM | تخصص توان | PWL اختصاصی | بله | ۱۰ تا ۱۰۰ برابر سرعت‌تر از ‏SPICE | تجاری از حدود $۲٬۵۰۰ |
| ۹ | PLECS | تخصص توان | میانگین‌گیر + سویچ ایده‌آل | بلوک‌دیاگرام | thermal و سرعت | تجاری از حدود €۳٬۵۰۰ |
| ۱۰ | KiCad + ngspice | EDA متن‌باز | ngspice | بله | مدل‌های فروشنده، رایگان | رایگان/متن‌باز |
| ۱۱ | MATLAB Simscape Electrical | سیستم‌گرا | فیزیکی/بلوکی | بلکه بلوک | سطح سیستم، ‏HIL | تجاری گران |
| ۱۲ | ngspice (مستقل) | موتور/ابزار | SPICE متن‌باز | ندارد (‏netlist) | پایهٔ بسیاری از ابزارها | رایگان/متن‌باز (‏GPL) |
| ۱۳ | Xyce | موتور موازی | SPICE-سازگار، از صفر ‏C++ | ندارد | HB، نمونه‌گیری آماری | رایگان/متن‌باز (‏GPL) |
| ۱۴ | Qucs-S | رابط + چندموتور | ngspice/Xyce/Qucsator | بله | AC/DC/TRAN/DISTO/NOISE/SENS | رایگان/متن‌باز |
| ۱۵ | EasyEDA Pro | EDA وب | ngspice (+Simulide) | بله | مدل‌ساز ‏SPICE، کتابخانهٔ ‏LCSC | رایگان (هسته) |
| ۱۶ | Proteus | EDA + VSM | SPICE مخلوط | بله (‏ISIS) | ابزارهای مجازی، ‏co-sim MCU | تجاری گران |
| ۱۷ | Micro-Cap | شبیه‌ساز تخصصی | SPICE سازگار | بله | Periodic Steady State، ‏Smoke | رایگان (بدون پشتیبانی) |
| ۱۸ | Falstad / CircuitJS | وب آموزشی | گسستهٔ زمانی خودش | بله | انیمیشن زنده | رایگان/متن‌باز (‏GPL) |
| ۱۹ | EveryCircuit | وب/موبایل | بلادرنگ اختصاصی | بله | انیمیشن روی شماتیک | رایگان محدود؛ $۱۵ یک‌باره |
| ۲۰ | CircuitLab | وب | SPICE مرورگری | بله | لینک اشتراک‌گذاری | اشتراکی؛ دانشجویی رایگان |

---

## پروفایل تفصیلی — ۲۰ ابزار

### ۱. Altium Designer — مرجع تطابق (‏Benchmark)

- **‏دسته:** مجموعهٔ ‏EDA حرفه‌ای؛ شماتیک + PCB + شبیه‌ساز + مدیریت
  قطعات/BOM در یک محیط واحد (فلسفهٔ «Unified»).
- **‏موتور:** شبیه‌سازِ مخلوط‌سیگنال داخلی، سازگار با مدل‌های ‏PSpice و
  ‏LTspice؛ در نسخهٔ ۲۰ موتور جدید چندبار سریع‌تر با همگرایی بهتر جایگزین
  شد و پشتیبانی ‏SimCode قدیمی حذف شد.‏ [4](https://www.altium.com/documentation/altium-designer/nfs-20-0new-simulation-support-ad?version=20.0)
- **‏تحلیل‌ها:** Operating Point، ‏Transient، ‏DC Sweep، ‏AC Sweep، ‏Noise،
  Pole-Zero، ‏Transfer Function، ‏Temperature Sweep، ‏Parameter Sweep،
  Monte Carlo.‏ [1](https://resources.altium.com/p/circuit-simulation-free)
- **‏الگوی کاری (مهم‌ترین درس):** ‏Simulation Dashboard — تأیید ‏ERC و
  وجود مدل برای همهٔ قطعات، فهرست منابع/پروب‌ها، تنظیم تحلیل و خروجی
  موج همه در یک پنجره؛ ‏netlist قابل بازبینی و اجرای مستقیم از ‏netlist؛
  نمایش موج داخلی با ‏Fourier و اندازه‌گیری‌های کاربری.‏ [3](https://www.altium.com/documentation/altium-designer/circuit-simulation?version=22)
- **‏شماتیک:** سیم، ‏Net Label، ‏Bus، ‏Bus Entry، ‏Port، ‏Sheet Entry،
  Off-sheet Connector، ‏Signal Harness، ‏Power Port؛ طراحی تخت و
  سلسله‌مراتبی؛ ‏Device Sheets و ‏Snippets برای استفادهٔ مجدد؛ ‏ERC هنگام
  Compile.‏ [2](https://www.altium.com/altium-designer/features/schematic-capture)
- **‏امکانات دیگر:** واردکردن طرح ‏LTspice با ‏Wizard؛ تنظیمات مسیر مدل‌ها؛
  پلاگین رابط ‏SIMetrix/SIMPLIS.‏ [5](https://www.altium.com/documentation/altium-designer/preferences/simulation)
- **‏درس برای ما:** کل «Dashboard» Altium را به‌عنوان الگوی پنجرهٔ اصلی
  آزمایشگاه جدید برداریم: یک ستون چپ (کتابخانه)، کانواس وسط، پنل راست
  (تنظیم تحلیل + نتایج). قواعد ‏ERC و نمایش ‏netlist هم از همان‌جا.

### ۲. Cadence OrCAD PSpice

- **‏موتور:** PSpice — مرجع صنعتی مدل‌ها؛ بیش از ۳۳٬۰۰۰ تا ۳۵٬۰۰۰ مدل
  پارامتریک.‏ [1](https://rankite.com/blog/best-circuit-simulation-software) [3](https://www.cadence.com/en_US/home/resources/datasheets/pspice-advanced-circuit-simulation-ds.html)
- **‏تحلیل‌های پیشرفته (لایهٔ تمایز):** Sensitivity (حساسیت هر قطعه به
  هدف)، ‏Monte Carlo (یلْد با توزیع گاوس/یکنواخت)، ‏Worst-Case (دو مرحله:
  حساسیت سپس بدترین مقادیر)، ‏Smoke (استرس ولتاژ/جرم/دما — EOS)،
  Optimizer (چهار موتور ‏LSQ/modified LSQ/random/discrete)، ‏Parametric
  Plotter (تندش چندپارامتری تو در تو).‏ [1](https://resources.pcb.cadence.com/blog/2025-advanced-pspice-features-for-circuit-analysis) [5](https://ftdautomation.com/orcad-pspice-advanced-analysis/)
- **‏یکپارچگی:** همان شماتیکِ ‏Capture = همان شبیه‌سازی = همان ‏PCB؛
  co-simulation با ‏Simulink از طریق ‏SLPS.
- **‏نسخهٔ رایگان «PSpice for TI»:** آفلاین، بدون سقف گره، کتابخانهٔ
  حدود ۵٬۷۰۰ مدلی، ‏Monte Carlo و ‏worst-case دارد؛ اما ‏probe هم‌زمان
  فقط۳ گره برای مدل‌های شخص ثالث.‏ [2](https://www.ti.com/lit/pdf/SLYP725)
- **‏درس برای ما:** پنج تحلیل پیشرفتهٔ ‏PSpice را نقشهٔ راه «فاز ۲+»
  آزمایشگاه بگذاریم؛ ‏Smoke برای تغذیه‌ها طلایی است (ولتاژ/جرم/دما
  هر قطعه در برابر حداکثر مجاز).

### ۳. NI Multisim

- **‏نسخه‌ها:** Base (۴۷٬۰۰۰+ قطعه)، ‏Full (۴۹٬۰۰۰+، ۱۷ تحلیل)،
  Power Pro (۵۵٬۰۰۰+، ۲۰ تحلیل، ۳۰ ابزار مجازی).‏ [1](https://www.ni.com/en/shop/electronic-test-instrumentation/application-software-for-electronic-test-and-instrumentation-category/what-is-multisim/multisim-designers/select-edition.html)
- **‏موتور:** SPICE 3f5/XSPICE مخلوط‌سیگنال با دویره: Netlist Parser،
  Command Interpreter، ‏Interactive Event Manager، موتورهای آنالوگ/دیجیتال.‏ [3](https://www.ni.com/docs/en-US/bundle/multisim/page/topics/simulation-methods.html)
- **‏تحلیل‌ها:** ۱۷ تا ۲۰ تحلیل شامل ‏Interactive، ‏AC/DC/Transient،
  Distortion، ‏Fourier، ‏Monte Carlo، ‏Noise، ‏Parameter Sweep، ‏Pole-Zero،
  Sensitivity، ‏Temperature Sweep، ‏Transfer Function، ‏Worst Case، ‏Batched،
  Noise Figure.
- **‏ابزارهای مجازی (درس ‏UX):** اسکوپ، مولتی‌متر، ژنراتور، تحلیلگر
  سیگنال، ‏Bode Plotter — کاربر «روی برد مجازی» اندازه می‌گیرد؛
  ‏Convergence Assistant خطای همگرایی را راهنمایی می‌کند؛ قطعات
  تعاملی با کلیک ماوس حین شبیه‌سازی.
- **‏کتابخانهٔ تغذیه:** مدل‌های ‏Switched Mode Power Supply در
  نسخه‌های بالا.‏ [4](https://pdfcoffee.com/download/ni-multisim-and-ultiboard-brochure-pdf-free.html)
- **‏درس برای ما:** پنل «ابزارهای مجازی» (اسکوپ/مولتی‌متر/ژنراتور) برای
  آزمایشگاه جدید — دقیقاً همان حس «آزمایشگاه» را می‌دهد بدون اینکه
  دقت ‏SPICE قربانی شود.

### ۴. LTspice (Analog Devices)

- **‏وضعیت:** رایگان، بدون سقف گره؛ پرکاربردترین شبیه‌ساز آنالوگ/توان.‏ [1](https://rankite.com/blog/best-circuit-simulation-software)
- **‏موتور:** solver اختصاصی بهینه‌شده برای گذراهای سریع
  سویچینگ‌ها؛ همگرایی بهتر در ‏SMPS نسبت به ‏SPICE کلاسیک؛
  ‏RELTOL پیشنهادی ۰٫۰۱ برای اجرای اولیه و ۰٫۰۰۱ برای دقت نهایی.‏ [4](https://www.ema-eda.com/ema-resources/blog/ltspice-vs-pspice-comparison-emd/)
- **‏تحلیل‌های تغذیه:** steady-state detection، پاسخ گذرا هنگام
  روشن‌شدن، محاسبهٔ توان/بازده، ‏FRA (پاسخ فرکانسی حلقه)،
  ‏.step/.measure برای ‏Monte Carlo دستی.
- **‏کتابخانه:** مدل‌های تأییدشدهٔ ‏ADI/Linear؛ خواندن ‏netlist
  استاندارد ‏SPICE؛ مدل‌های ‏PSpice گاهی اصلاح ‏syntax می‌خواهند.
- **‏محدودیت:** رابط قدیمی؛ بدون ‏PCB؛ مدل‌سازی تلرانس دستی.‏ [2](https://components101.com/articles/best-circuit-simulation-software-free-and-paid-that-you-should-try-in-2025)
- **‏درس برای ما:** معیار سرعت و همگرایی در مدارهای سویچینگ دقیقاً
  همان چیزی است که کاربر تغذیه می‌سنجد؛ ‏FRA و .measure الگوهای
  قابل‌کپی‌برداری برای «تحلیل حلقه» داریم.

### ۵. QSPICE (Qorvo — سازندهٔ ‏LTspice)

- **‏تاریخچه:** مایکل انگلهارت (خالق ‏LTspice) از ۲۰۲۳؛ بازنویسی ‏SPICE
  برای حذف تکینگی‌ها و ناپیوستگی‌های منحنی ‏I-V؛ ادعای اولین
  شبیه‌سازی‌کنندهٔ کاملِ ‏benchmark شکنجهٔ ۶۲ تایی ۱۹۹۰ (ادعای
  فروشنده، مستقل تأیید نشده).‏ [5](https://www.powerelectronicsnews.com/a-conversation-with-mike-engelhardt-on-qspice/)
- **‏ویژگی کلیدی:** کامپایل مدل‌های ‏C++/Verilog به کد بومی قبل از اجرا —
  کنترلر ‏SMPS را می‌توان در ‏C++ نوشت؛ تولید مدل ‏MOSFET/دیود/JFET
  از منحنی‌های دیتاشیت با «دیجیتایز کردن» منحنی.‏ [2](https://www.digikey.ee/en/resources/design-tools/qspice)
- **‏تحلیل‌ها:** DC OP، ‏Transient، ‏AC؛ رابط ‏GPU؛ نمودار چندپنجره‌ای
  با ‏cursor.
- **‏لایسنس:** رایگان حتی تجاری؛ ‏**‏متن‌باز نیست**‏؛ فقط ویندوز؛
  مدل‌ها با کپی‌پیست ‏.model/.subckt وارد می‌شوند.‏ [3](https://www.cloudspress.com/qorvos-qspice-circuit-simulator-features-commercial-use-and-requirements/)
- **‏درس برای ما:** (۱) مسیر «کد رفتاری کاربر داخل مدار» (مثل
  کنترلر ‏PWM) برای آینده الهام‌بخش است؛ (۲) Model Generator از
  دیتاشیت — دقیقاً همان نیاز «قطعهٔ بدون مدل» در بازار ایران.

### ۶. TINA-TI (Texas Instruments)

- **‏وضعیت:** رایگان؛ ‏SPICE-محور با کتابخانهٔ تأییدشدهٔ ‏TI (operational
  amplifier، رگولاتور، ‏مبدل‌ها).‏ [1](https://320volt.com/en/ucretsiz-spice-tabanli-elektronik-devre-simulatoru-tina-ti/)
- **‏تحلیل‌ها:** DC/AC/Transient/دیجیتال/مخلوط، ‏Group Delay،
  Parameter Sweep، ‏Fourier، ‏Monte Carlo و ‏worst-case در نسخهٔ
  کامل (در ‏TINA-TI رسمی نیست — جایگزین: sweep چندمقداری)،
  آنالیز مستقیم از ‏netlist.
- **‏ابزارهای مجازی:** اسکوپ، ژنراتور، مولتی‌متر، تحلیلگر سیگنال،
  ‏Bode Plotter، ‏XY Recorder.
- **‏درس برای ما:** مدل‌های ‏TI مستقیم وارد شوند؛ گزینهٔ
  ‏AutoConverge الگوی خوبی برای «کمک به همگرایی» است.‏ [2](https://www.ti.com/lit/pdf/SLYP725)

### ۷. SIMetrix / SIMPLIS

- **‏تخصص:** شبیه‌سازی منابع تغذیهٔ سویچینگ (‏SMPS) با مدل‌سازی
  ‏Piecewise-Linear؛ ۱۰ تا ۵۰ برابر سریع‌تر از ‏SPICE برای گذرا.‏ [2](https://www.simplistechnologies.com/product/simplis)
- **‏دو تحلیل انحصاری (بسیار مهم برای تغذیه):**
  - ‏POP (Periodic Operating Point): نقطهٔ عملکرد پایدار چرخه‌ای را
    بدون شبیه‌سازی استارت‌آپ پیدا می‌کند — ثانیه‌ها به جای دقیقه‌ها.
  - ‏Small-signal AC روی خودِ مدلِ سویچینگ (بدون مدلِ میانگین‌گیر
    دستی) — یعنی ‏Bode حلقه مستقیم از مدار واقعی.
- **‏سازگاری:** تبدیل مدل‌های ‏SPICE به فرمت ‏PWL با استخراج پارامتر
  از یک اجرای ‏SPICE؛ کتابخانهٔ دیجیتال پیشرفته (شمارنده، ‏ADC، ‏DAC).
- **‏درس برای ما:** POP و ‏AC-روی-سویچینگ را در نقشهٔ راه فاز ۳
  برای کاربر تغذیه بگذاریم — این دو ویژگی‌اند که کاربر حرفه‌ایِ
  SMPS را از یک ‏SPICE معمولی قانع می‌کنند. (مرجع رایگان: ابزار
  ‏OASIS/ADI روی همین موتور.‏ [4](https://www.analog.com/en/resources/design-tools-and-calculators/ee-sim.html))

### ۸. PSIM (Powersim)

- **‏تخصص:** الکترونیک توان و کنترل موتور؛ سرعت ۱۰ تا ۱۰۰ برابر
  ابزارهای ‏SPICE برای سیستم‌های پیچیده؛ الگوریتم ‏PWL اختصاصی
  ثبت‌شده.‏ [1](https://zipdo.co/best/power-electronics-simulation-software/)
- **‏ویژگی‌ها:** کتابخانهٔ مبدل/اینورتر/ماشین الکتریکی، یکپارچگی
  HIL، بلوک ‏C برای مدل‌سازی سفارشی، تولید کد ‏C.
- **‏محدودیت:** پشتیبانی محدود از آنالوگ عمومی/مخلوط.
- **‏قیمت (حدود از منبع):** از حدود $۲٬۵۰۰ پایه تا $۵٬۰۰۰–۱۵٬۰۰۰
  نسخه‌های حرفه‌ای.‏ [1](https://zipdo.co/best/power-electronics-simulation-software/)
- **‏درس برای ما:** تأیید اینکه «ابزار تخصصی توان» بازار جدا دارد؛
  اگر روزی حالت «میانگین‌گیر سریع» خواستیم، معماری ‏PSIM/PLECS
  (بلوک + سویچ ایده‌آل) الگو است — نه کپی از ‏SPICE.

### ۹. PLECS (Plexim)

- **‏تخصص:** مبدل‌ها، درایوها، کنترل و ‏**‏حرارت**‏؛ سویچ‌های ایده‌آل با
  گام‌زمانی متغیر؛ تلفات به‌صورت تابع/جدول از دیتاشیت.‏ [5](https://www.wolfspeed.com/knowledge-center/article/selecting-between-wolfspeeds-design-tools/)
- **‏سرعت:** تا ۱۰۰ برابر ابزارهای مبتنی بر مدار (بهای آن: نمی‌تواند
  گذراهای سویچینگ واقعی، ‏overshoot، ‏EMC را پیش‌بینی کند — خودِ
  منبع صراحتاً می‌گوید برای آن، ‏SPICE و اندازه‌گیری لازم است).
- **‏قیمت (حدود):** از حدود €۳٬۵۰۰ مجوز دائمی.‏ [1](https://zipdo.co/best/power-electronics-simulation-software/)
- **‏درس برای ما:** مرز صادقانهٔ «مدل میانگین در برابر مدل گذرا» را
  در ‏UI خودمان هم شفاف بگذاریم؛ طراحی حرارتی (دما-گره) در فازهای
  بعدی جدی گرفته شود.

### ۱۰. KiCad + ngspice

- **‏الگوی معماری (مهم‌ترین درس معماری):** KiCad موتور را ‏**‏از صفر
  ننوشت** — ‏ngspice را جاسازی کرد و شماتیک را به ‏netlist ترجمه
  می‌کند.‏ [2](https://electronicsdesign.au/questions/kicad-spice-simulation-ngspice)
- **‏گردش کار:** اختصاص مدل (راست‌کلیک → Edit Simulation Model →
  فایل .lib/.mod/.subckt) + نماد زمین اجباری + دستور تحلیل
  ‏(.tran/.ac/.dc/.op) + پروب با کلیک روی گره حین فعال‌بودن
  شبیه‌ساز.‏ [2](https://electronicsdesign.au/questions/kicad-spice-simulation-ngspice)
- **‏نکتهٔ ظریف:** «Pin Assignment» — تطبیق ترتیب پین‌های نماد با
  ترتیب پین‌های .subckt (مثلاً ‏SOT23 در برابر ترتیب ‏SPICE).‏ [1](https://ngspice.sourceforge.io/ngspice-eeschema.html)
  این دقیقاً همان لایه‌ای است که در آزمایشگاه ۳بعدی ما هم دیدیم
  (نگاشت پین) و باید از اول درست طراحی شود.
- **‏درس برای ما:** معماری «شماتیک ما + موتور ‏ngspice» همین است؛
  لایهٔ نگاشت پین نماد↔مدل باید اولین شیء دادهٔ طراحی ما باشد.

### ۱۱. MATLAB / Simulink / Simscape Electrical

- **‏تخصص:** مدل‌سازی فیزیکی چندحوزه‌ای (الکتریکی، مکانیکی، حرارتی)؛
  کنترل‌ها در ‏Simulink؛ تولید کد ‏C برای ‏HIL.‏ [1](https://www.mathworks.com/help/sps/getting-started-with-simscape-electrical.html)
- **‏دو سطح fidelity:** بلوک‌های کم‌کیفیت (‏PWL، سریع، برای سیستم) و
  پرکیفیت (غیرخطی، برای جزء) — توصیهٔ رسمی: از کم‌کیفیت شروع کن،
  بعد به پرکیفیت برو.‏ [3](https://uk.mathworks.com/help/simscape-electrical/ug/choose-blocks-to-model-electrical-systems.html)
- **‏قیمت (حدود):** مجوز پایهٔ ‏MATLAB+Simulink از حدود $۱۰٬۰۰۰.‏ [1](https://zipdo.co/best/power-electronics-simulation-software/)
- **‏درس برای ما:** سطح‌بندی ‏fidelity در ‏UI (quick-check در برابر
  تحلیل دقیق) را از همین‌جا وام بگیریم.

### ۱۲. ngspice (مستقل)

- **‏جایگاه:** موتور متن‌باز (‏GPL) که ‏KiCad، ‏EasyEDA Pro و ‏Qucs-S
  روی آن ساخته شده‌اند؛ «بیشتر مدل‌های صنعتی ‏SPICE با آن
  سازگارند».‏ [3](https://qucs-s-help.readthedocs.io/en/latest/welcome/what-is-qucs-s.html)
- **‏تحلیل‌ها:** ‏.op، .dc، .ac، .tran، .noise، .four، .tf،
  ‏.polezero، .sens، ‏.step/سنجش چندپارامتری؛ اجرای ‏DC خودکار
  قبل از ‏AC/Noise برای خطی‌سازی.‏ [1](https://nmg.gitlab.io/ngspice-manual/analysesandoutputcontrol_batchmode/analyses/op_operatingpointanalysis.html) [2](https://vlsida.github.io/chip-tutorials/ngspice.html)
- **‏درس برای ما:** گزینهٔ اصلی موتور فاز ۱ (جزئیات و مجوز در سند
  الزامات).

### ۱۳. Xyce (Sandia)

- **‏موتور:** نوشته‌شده از صفر به ‏C++ برای موازی‌سازی (‏MPI + Trilinos)؛
  سازگار ‏SPICE اما ادامه‌دهندهٔ ‏SPICE نیست؛ مجوز ‏GPL.‏ [1](https://xyce.sandia.gov/about-xyce/)
- **‏تحلیل‌ها:** DC/TRAN/AC/NOISE + Harmonic Balance، ‏Sensitivity،
  ‏.SAMPLING برای ‏Monte Carlo و ‏Latin Hypercube، ‏.MEASURE،
  مدل‌های ‏BSIM/PSP/VDMOS، کامپایلر ‏Verilog-A (ADMS).‏ [2](https://github.com/Xyce/Xyce) [3](https://xyce.sandia.gov/news/)
- **‏درس برای ما:** ‏.MEASURE و .SAMPLING الگوی خوبی برای
  «اندازه‌گیری روی خروجی + آمار» در محصول ما هستند.

### ۱۴. Qucs-S

- **‏معماری:** رابط کاربری ‏Qt با قابلیت تعویض موتور (‏ngspice
  توصیه‌شده، ‏Xyce، ‏Qucsator) بدون ری‌استارت.‏ [2](https://github.com/ra3xdh/qucs_s/wiki)
- **‏تحلیل‌ها:** AC، ‏DC، ‏TRAN، ‏S-Parameter، ‏FFT، ‏Distortion،
  Pole-Zero، ‏Parametric Sweep، ‏NOISE، ‏SENS، طیف؛ ‏HB با ‏Xyce؛
  اسکریپت ‏Nutmeg.
- **‏درس برای ما:** «لایهٔ رابط از موتور جدا باشد» — همان معماری
  پیشنهادی ما: یک ‏API موتور واحد پشت چند موتور قابل‌تعویض.

### ۱۵. EasyEDA Pro

- **‏مدل:** EDA وب/دسکتاپ رایگانِ «برای همیشه» با حلقهٔ کامل
  طراحی→LCSC→JLCPCB؛ کتابخانهٔ بیش از ۱٫۴ میلیون نماد/فوت‌پرینت.‏ [1](https://prodocs.easyeda.com/en/introduction/introduction/)
- **‏موتور:** از نسخهٔ ۳٫۲ دو موتور — ‏Simulide برای اجرای بلادرنگ
  ورودی و ‏**ngspice** برای گذرا/AC؛ نسخهٔ ‏Std روی ‏LTspice.‏ [3](https://www.wellpcb.com/blog/pcb-manufacturing/easyeda/)
- **‏درس برای ما:** (۱) مدل «دو موتور» (سریع/دقیق) را تأیید می‌کند؛
  (۲) جستجوی قطعه با شمارهٔ فروشنده هنگام طراحی — الگویی که برای
  کاربر ایرانی بسیار کاربردی است.

### ۱۶. Proteus (Labcenter)

- **‏تخصص:** شماتیک (‏ISIS) + SPICE مخلوط + **‏شبیه‌سازی فرمور
  میکروکنترلر (‏VSM)** با ۷۵۰+ پردازنده؛ ابزارهای مجازی و
  آنالیزور پروتکل.‏ [1](https://www.proteus.no/vsm_simulation.html)
- **‏تحلیل‌ها:** گذرا، ‏AC، ‏DC Sweep بر پایهٔ گراف + ابزارهای مجازی.‏ [3](https://github.com/replicraft/remade/issues/58)
- **‏درس برای ما:** «ابزار مجازی سیم‌کشی‌شده روی شماتیک» (اسکوپ
  وصل‌شده به گره) الگوی تعاملی خوبی است؛ ‏MCU اما فعلاً خارج از
  دامنهٔ ماست.

### ۱۷. Micro-Cap (Spectrum Software)

- **‏وضعیت:** ۱۹۸۲ تا ۲۰۲۱؛ بعد از تعطیلی شرکت (۲۰۱۹) رایگان و بدون
  پشتیبانی.‏ [1](https://en.wikipedia.org/wiki/Micro-Cap)
- **‏ویژگی‌ها (کامل‌ترین فهرست در میان رایگان‌ها):** تحلیل پویا هنگام
  ویرایش، ‏Worst Case، ‏Smoke، ‏**Periodic Steady State**‏،
  بهینه‌ساز داخلی چندروشی، طراحی فیلتر، ۳۳٬۰۰۰+ قطعه،
  مدل‌سازی رفتاری آنالوگ/دیجیتال، ‏Monte Carlo، ‏Smith Chart.‏ [2](https://320volt.com/en/micro-cap-free-circuit-simulation-software/)
- **‏درس برای ما:** (۱) «تحلیل پویا حین ویرایش» آرزوی ‏UX ماست؛
  (۲) PSS آن هم‌معنای ‏POP است — تأیید اهمیتش؛ (۳) نصب‌کننده‌اش
  برای مرجع داخلی قابل دانلود است (بدون لایسنس).

### ۱۸. Falstad / CircuitJS

- **‏وضعیت:** متن‌باز ‏GPL، مرورگر + نسخهٔ آفلاین دسکتاپ؛
  حدود ۳۰۰ مثال کارشده.‏ [1](https://www.mrtechking.com/falstad-circuit-simulator/) [2](https://circuitsim.com/p/circuitjs-alternative)
- **‏الگوی ‏UX:** ولتاژ با رنگ، جریان با نقطه‌های متحرک، اسکوپ
  پایین صفحه، تغییر مقدار حین اجرا؛ رابط ‏JavaScript برای
  خواندن ولتاژ گره‌ها از بیرون.
- **‏درس برای ما:** انیمیشن «جریان روی سیم» برای فاز تعاملی
  آزمایشگاه جدید — نه برای جایگزینی تحلیل دقیق، بلکه برای
  فهمِ فوری.

### ۱۹. EveryCircuit

- **‏الگوی ‏UX (بهترین در کلاس):** انیمیشن ولتاژ/جرم/شار ‏**‏روی
  خودِ شماتیک**‏؛ مینی‌موج روی سیم‌ها؛ رنگ‌بندی دیجیتال؛
  XY mode؛ تغییر مقدار حین اجرا با پاسخ فوری.‏ [1](https://everycircuit.com/)
- **‏مدل:** رایگان محدود (۵ قطعه در مدار خودت)؛ $۱۵ یک‌باره.‏ [2](https://automatismosmundo.com/en/everycircuit-review-interactive-circuit-simulator/)
- **‏درس برای ما:** «شماتیک حیوانِ زنده» — هنگام اجرای تحلیل،
  خودِ شماتیک زنده شود (رنگ گره، موج روی سیم). هدف نهایی ‏UX.

### ۲۰. CircuitLab

- **‏تخصص:** SPICE کامل در مرورگر — شماتیک جدی، ‏DC/AC/Transient،
  لینک اشتراک‌گذاری هر مدار؛ دانشجویان .edu رایگان.‏ [3](https://www.electronicsinfoline.com/resources/circuit-simulators)
- **‏درس برای ما:** «هر مدار = یک لینک قابل‌اشتراک» برای آیندهٔ
  همکاری/گزارش‌دهی ایدهٔ خوبی است؛ مدل رایگان محدود اما
  مدل اشتراکی پایدار است.

---

## درس‌های کلیدی به تفکیک حوزه

### A. موتور شبیه‌سازی — گزینه‌ها و وضعیت مجوز

| گزینه | وضعیت مجوز (از منابع) | مزیت | ریسک |
|---|---|---|---|
| ngspice به‌صورت فرایند جداگانه | GPL (منبع: توصیف ‏Qucs-S) | مدل‌های فروشنده، پشتهٔ ‏KiCad/EasyEDA | تعهد ‏GPL هنگام انتشار عمومی — بررسی حقوقی لازم |
| Xyce | GPL (منبع: صفحهٔ رسمی) | موازی، ‏HB، .SAMPLING | همان ریسک + کوچک‌ترین اکوسیستم |
| موتور خودمان (توسعهٔ ‏MNA موجود) | مالکیت کامل | بدون ریسک مجوز، کنترل کامل | تلاش عظیم برای بلوغ مدل‌های نیمه‌رسانه‌ای |
| QSPICE | رایگان، متن‌باز نیست | سرعت/کیفیت عالی | حق ادغام/توزیع نداریم |
| موتور تجاری قابل‌اجاره (‏SIMetrix و…) | تجاری | پشتیبانی | هزینهٔ مجوز |

**‏جمع:** برای فاز ۱، «شماتیک ما + ngspice در فرایند جدا» سریع‌ترین
مسیر به مدل‌های واقعی فروشندگان است (‏KiCad همین کار را کرده).
موتور داخلی فعلی پروژه برای پیش‌نمایش زنده نگه داشته شود. تصمیم
نهایی مجوزی، قبل از هر انتشار عمومی بازبینی حقوقی می‌شود.

### B. شماتیک‌گرافیک و ‏UX (مرجع: Altium + Multisim)

- الکتریکال‌گرید با جذب (‏snap) و نمایش پینِ فعال.
- سیم کشیدنی با ‏Bend خودکار؛ جابه‌جایی کشسان (‏rubber-banding)
  قطعه و سیم‌ها هنگام درگ.‏ [1](https://www.ni.com/en/shop/electronic-test-instrumentation/application-software-for-electronic-test-and-instrumentation-category/what-is-multisim/multisim-designers/select-edition.html)
- Net Highlight با کلیک؛ پروب با یک کلیک روی گره/پین.
- ERC هنگام ‏Compile (گرهٔ بدون مسیر، پین وصل‌نشده، تغذیهٔ
  ناقص…) — دقیقاً با روح «قانون دقت» پروژهٔ ما.
- Netlist قابل بازبینی و صادرات (پل ارتباطی با موتور).
- Simulation Dashboard (الگوی ‏Altium): وضعیت آمادگی → منابع
  و پروب‌ها → تنظیم تحلیل → اجرا → تاریخچهٔ نتایج.‏ [3](https://www.altium.com/documentation/altium-designer/circuit-simulation?version=22)
- درخت پروژه/چندبرگه‌ای در فازهای بعدی (‏Altium و ‏Multisim هر دو
  hierarchical دارند).

### C. تحلیل‌های پیشرفته (نقشهٔ راه)

| اولویت | تحلیل | مرجع |
|---|---|---|
| فاز ۱ | DC Operating Point، ‏Transient، ‏AC Sweep، ‏DC Sweep | همهٔ ۲۰ ابزار |
| فاز ۲ | Noise، ‏Temperature Sweep، ‏Parameter Sweep، ‏Fourier/THD | PSpice/Multisim/TINA |
| فاز ۳ | Monte Carlo + Worst-Case + Sensitivity | PSpice Advanced Analysis‏ [1](https://resources.pcb.cadence.com/blog/2025-advanced-pspice-features-for-circuit-analysis) |
| فاز ۳ | Smoke/استرس قطعات | PSpice/Micro-Cap |
| فاز ۴ | POP/PSS و ‏FRA تحلیل حلقه | SIMPLIS/LTspice/Micro-Cap |
| فاز ۴ | Optimizer (بهینه‌ساز مقادیر) | PSpice/Micro-Cap |

### D. تخصص تغذیهٔ سویچینگ — چه چیزی لازم است

- مدل‌های نیمه‌رسانه‌ای سطح زیرمدار (‏MOSFET با ‏Ciss/Crss، دیود
  با بازیابی، ‏IGBT) — نه فقط مدل ایده‌آل.‏ [3](https://ecee.colorado.edu/~ecen5807/hw/hw6/SpiceConvergenceTips.html)
- منبع ورودی با ترانس/پل/خازن فیلتر (سناریوی تغذیهٔ خطی) و
  منبع ‏PWM با حلقهٔ جبران‌ساز (سناریوی سویچینگ).
- پارازیتیک‌های واقع‌گرایانه: ESR/ESL خازن، مقاومت سیم‌پیچ،
  ‏snubber.‏ [1](http://www.intusoft.com/articles/converg.pdf)
- اندازه‌گیری‌های استاندارد تغذیه: ریپل، بازده، توان ورودی/خروجی،
  زمان پاسخ بار، ‏over/undershoot.
- تلرانس قطعات و تحلیل دما (۲۷ درجهٔ سانتی‌گراد پیش‌فرضِ ‏SPICE
  کافی نیست).‏ [2](https://siliconwit.com/education/philosophy-of-science-engineering/models-maps-reality/)

### E. در برابر ادعای «دقت ۹۹٫۹۹٪» — چه چیزی واقعی است

- هیچ شبیه‌سازی‌کننده‌ای درصد تضمینی نمی‌دهد؛ «مدلی که واقعیت را
  در ۵٪ پیش‌بینی کند، ابزار طراحی قابل‌اعتمادی است».‏ [2](https://siliconwit.com/education/philosophy-of-science-engineering/models-maps-reality/)
- دقت از چهار جا می‌آید: (۱) مدل فروشنده به‌جای مدل ایده‌آل؛
  (۲) پارازیتیک و شرایط واقعی (درجه حرارت، بار، تلرانس)؛
  (۳) همگرایی صادقانه (گزارش خطا به‌جای تساهل بی‌صدا —
  «مدلی که فقط با ‏RELTOL شل همگرا شود را نباید کامل دانست».‏ [4](https://circuitsim.com/p/spice-convergence-error))
  (۴) هم‌ارزی با مرجع: همان مدار در ‏LTspice/PSpice هم اجرا شود و
  نتایج مقایسه شود.
- این چهار ضابطه در سند الزامات به‌صورت معیار پذیرش درآمده‌اند.

### F. کتابخانه و مدل‌ها

- قالب مشترک: ‏.model و .subckt (SPICE) — پل ما با دنیای
  Altium.‏ [2](https://electronicsdesign.au/questions/kicad-spice-simulation-ngspice)
- نگاشت پین نماد ↔ مدل (‏Pin Assignment) شیءی اولیه در طراحی.‏ [1](https://ngspice.sourceforge.io/ngspice-eeschema.html)
- تولید مدل از دیتاشیت (الگوی ‏QSPICE Model Generator) برای
  قطعات بدون مدل.‏ [2](https://www.digikey.ee/en/resources/design-tools/qspice)
- جستجوی قطعه با شمارهٔ فروشنده هنگام طراحی (الگوی ‏EasyEDA/LCSC).‏ [1](https://prodocs.easyeda.com/en/introduction/introduction/)
- هشدار منابع: مدل‌های .MODEL ساده برای دستگاه‌های توان
  کافی نیستند؛ زیرمدل (‏subcircuit) لازم است.‏ [1](http://www.intusoft.com/articles/converg.pdf)

---

## فهرست منابع (برچسب‌ها مطابق شناسهٔ نتیجهٔ جستجو)

- Altium: [1](https://resources.altium.com/p/circuit-simulation-free) ·
  [2](https://www.altium.com/altium-designer/features/schematic-capture) ·
  [3](https://www.altium.com/documentation/altium-designer/circuit-simulation?version=22) ·
  [4](https://www.altium.com/documentation/altium-designer/nfs-20-0new-simulation-support-ad?version=20.0) ·
  [5](https://www.altium.com/documentation/altium-designer/preferences/simulation)
- PSpice/OrCAD: [1](https://resources.pcb.cadence.com/blog/2025-advanced-pspice-features-for-circuit-analysis) ·
  [3](https://www.cadence.com/en_US/home/resources/datasheets/pspice-advanced-circuit-simulation-ds.html) ·
  [4](https://www.flowcad.com/en/allegro-pspice-system.htm) ·
  [5](https://ftdautomation.com/orcad-pspice-advanced-analysis/)
- Multisim: [1](https://www.ni.com/en/shop/electronic-test-instrumentation/application-software-for-electronic-test-and-instrumentation-category/what-is-multisim/multisim-designers/select-edition.html) ·
  [3](https://www.ni.com/docs/en-US/bundle/multisim/page/topics/simulation-methods.html) ·
  [4](https://pdfcoffee.com/download/ni-multisim-and-ultiboard-brochure-pdf-free.html)
- LTspice: [1](https://rankite.com/blog/best-circuit-simulation-software) ·
  [4](https://www.ema-eda.com/ema-resources/blog/ltspice-vs-pspice-comparison-emd/)
- QSPICE: [1](https://www.hackster.io/news/qorvo-s-qspice-is-a-free-next-generation-mixed-mode-spice-simulation-tool-bd3222ea0e77) ·
  [2](https://www.digikey.ee/en/resources/design-tools/qspice) ·
  [3](https://www.cloudspress.com/qorvos-qspice-circuit-simulator-features-commercial-use-and-requirements/) ·
  [5](https://www.powerelectronicsnews.com/a-conversation-with-mike-engelhardt-on-qspice/)
- TINA-TI/PSpice for TI: [1](https://320volt.com/en/ucretsiz-spice-tabanli-elektronik-devre-simulatoru-tina-ti/) ·
  [2](https://www.ti.com/lit/pdf/SLYP725)
- SIMPLIS: [2](https://www.simplistechnologies.com/product/simplis) ·
  [4](https://www.analog.com/en/resources/design-tools-and-calculators/ee-sim.html)
- PSIM/PLECS/Simscape (مقایسه توان): [1](https://zipdo.co/best/power-electronics-simulation-software/) ·
  [5](https://www.wolfspeed.com/knowledge-center/article/selecting-between-wolfspeeds-design-tools/)
- KiCad/ngspice: [1](https://ngspice.sourceforge.io/ngspice-eeschema.html) ·
  [2](https://electronicsdesign.au/questions/kicad-spice-simulation-ngspice) ·
  [3](https://community.element14.com/technologies/open-source-hardware/b/blog/posts/kicad-8-working-with-circuit-simulations)
- Qucs-S: [1](https://qucs-s-help.readthedocs.io/en/legacy/RF.html) ·
  [2](https://github.com/ra3xdh/qucs_s/wiki) ·
  [3](https://qucs-s-help.readthedocs.io/en/latest/welcome/what-is-qucs-s.html)
- Xyce: [1](https://xyce.sandia.gov/about-xyce/) ·
  [2](https://github.com/Xyce/Xyce) · [3](https://xyce.sandia.gov/news/)
- ngspice: [1](https://nmg.gitlab.io/ngspice-manual/analysesandoutputcontrol_batchmode/analyses/op_operatingpointanalysis.html) ·
  [2](https://vlsida.github.io/chip-tutorials/ngspice.html)
- EasyEDA: [1](https://prodocs.easyeda.com/en/introduction/introduction/) ·
  [2](https://easyeda.com/page/about) ·
  [3](https://www.wellpcb.com/blog/pcb-manufacturing/easyeda/)
- Proteus: [1](https://www.proteus.no/vsm_simulation.html) ·
  [2](https://www.electronicsforu.com/buyers-guides/proteus-electronic-design-automation) ·
  [3](https://github.com/replicraft/remade/issues/58)
- Micro-Cap: [1](https://en.wikipedia.org/wiki/Micro-Cap) ·
  [2](https://320volt.com/en/micro-cap-free-circuit-simulation-software/)
- Falstad: [1](https://www.mrtechking.com/falstad-circuit-simulator/) ·
  [2](https://circuitsim.com/p/circuitjs-alternative) ·
  [3](https://mokxi.com/learn/tinkercad-alternatives)
- EveryCircuit/CircuitLab: [1](https://everycircuit.com/) ·
  [2](https://automatismosmundo.com/en/everycircuit-review-interactive-circuit-simulator/) ·
  [3](https://www.electronicsinfoline.com/resources/circuit-simulators)
- Simscape: [1](https://www.mathworks.com/help/sps/getting-started-with-simscape-electrical.html) ·
  [3](https://uk.mathworks.com/help/simscape-electrical/ug/choose-blocks-to-model-electrical-systems.html)
- دقت/همگرایی: [1](http://www.intusoft.com/articles/converg.pdf) ·
  [2](https://siliconwit.com/education/philosophy-of-science-engineering/models-maps-reality/) ·
  [3](https://ecee.colorado.edu/~ecen5807/hw/hw6/SpiceConvergenceTips.html) ·
  [4](https://circuitsim.com/p/spice-convergence-error) ·
  [5](https://community.infineon.com/t5/Knowledge-Base-Articles/Resolving-convergence-challenges-in-LTspice/ta-p/1053215)
- مقایسه‌های عمومی: [1](https://rankite.com/blog/best-circuit-simulation-software) ·
  [2](https://components101.com/articles/best-circuit-simulation-software-free-and-paid-that-you-should-try-in-2025) ·
  [3](https://techlife.blog/posts/pcb-design-software-2025/) ·
  [5](https://worldmetrics.org/best/electric-circuit-design-software/)
