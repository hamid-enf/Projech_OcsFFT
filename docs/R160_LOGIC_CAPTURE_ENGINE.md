# R160 — موتور کپچر منطقی: منبع واقعی Logic Analyzer

نسخه: **0.1.262**
فرمان‌های تازه فریمور: `SET_LOGIC 0x1C` · `LOGIC_ARM 0x1D` · `LOGIC_STOP 0x1E` · `LOGIC_BLOCK 0x1F`

---

## ۱. چرا این راند

تا R159، منطق آنالایزر از این منابع می‌خواند: دموی داخلی، الگوهای تولیدی، و فایل. یک منبع کم بود: **خود برد**.
R160 همان شکاف را می‌بندد — کپچر سخت‌افزاری واقعی، با یک قانون واحد در سه جا: C فریمور، C# میزبان، و آینهٔ پایتونی.

## ۲. قانون‌ها (یک جا، سه پیاده‌سازی)

| قانون | مقدار | رد شدن |
|---|---|---|
| نرخ نمونه | `1000 .. 10,000,000` هرتز | `ENF_ST_PARAM` |
| عمق | `16 .. 262144` نمونه | `ENF_ST_PARAM` |
| pre-trigger | `pre < depth` | `ENF_ST_PARAM` |
| مقدار تریگر | `(value & ~mask) == 0` | `ENF_ST_PARAM` |
| نبود موتور | — | `ENF_ST_UNSUPPORTED (0x07)` |

هیچ عددی «کلمپ» نمی‌شود؛ عدد بد **با نام** رد می‌شود. دلیلش ساده است: اگر برد نرخ دیگری بگیرد و کپچر را با نرخ درخواستی برچسب بزند، کل محور زمان دروغ می‌شود.

## ۳. نیمهٔ قابل‌حمل — `firmware/enf/enf_logic.c`

- `ENF_LogicCommand` — پارس TLV (`0x50` نرخ، `0x51` عمق، `0x52` تریگر، `0x53` pre) و اعمال قانون‌ها.
- `ENF_LogicEcho` — همان چهار TLV برمی‌گردد؛ برنامه عدد خودش را با پژواک برد مقایسه می‌کند.
- `ENF_LogicArm` / `ENF_LogicStop` — بدون قلاب پورت ⇒ `UNSUPPORTED`.
- `ENF_LogicCompact` — فشرده‌سازی run-length: **نمونهٔ اول + هر تغییر**. برش در سقف جفت‌ها صادقانه است (`out_count` می‌گوید چند نمونه پوشش داده شد).
- `ENF_LogicBlock` — هدر ۱۷ بایتی: `seq u16 | flags u8 | first u32 | samples u32 | rate u32 | pairs u16` و بعد هر جفت `offset u16 | word u16` — همه little-endian.
- `ENF_LogicFindTrigger` — تریگر نرم: اولین نمونه‌ای که `(word & mask) == value`، شروع = `i > pre ? i - pre : 0`.

`offset` داخل بلوک است، نه ایندکس مطلق؛ `first` شروع مطلق را حمل می‌کند. برای همین یک رکورد ۵ میلیونی هم فیلد ۱۶ بیتی را سرریز نمی‌کند.

## ۴. نیمهٔ سیلیکون — `enf_stm32_port.c`

- **TIM4** (APB1) با `ENF_TIM_CLK` پالس می‌دهد؛ هر رویداد update یک درخواست DMA می‌زند.
- **DMA2 Stream4** از `GPIOH->IDR` می‌خواند و در `la_buf` می‌نویسد: هر نمونه یک عکس اتمی از کل پورت، **صفر بار CPU**.
- خط‌ها: بایت بالا — `PH8..PH15 → D0..D7` (PH10 خروجی PWM ما است؛ قانون: بایت خوانده شود، ماسک را میزبان بزند).
- سقف این پورت: **۶۵۵۳۶ نمونه** (۱۲۸ کیلوبایت). عمق بیشتر ⇒ رد صریح (`PARAM`)؛ لایهٔ قابل‌حمل تا ۲۶۲۱۴۴ را می‌پذیرد و همین اختلاف را می‌گوید.
- اگر یک خروجی PWM روی TIM4 باشد، کپچر **رد** می‌شود (یک تایمر، یک کار).
- خواندن‌ها با `SCB_InvalidateDCache_by_Addr` همراه است؛ بدون آن CPU حافظهٔ کهنه می‌بیند.
- شمارهٔ DMAMUX **دستی نوشته نمی‌شود**: نام `DMA_REQUEST_TIM4_UP` از `hal_dma.h` می‌آید (درس R151).

**صادقانه:** این کد روی برد اجرا نشده است. شکل‌های HAL از همان الگوی اثبات‌شدهٔ ADC در همین فایل می‌آیند و باتری میزبان مسیر start/stop/read را با استاب می‌زند؛ عدد واقعی نرخ/عمق را فقط بنچ می‌گوید.

## ۵. نیمهٔ میزبان — C#

- `Core/Signals/LogicLaws.cs` — خانهٔ واحد قانون‌ها + `Explain(...)` که متن رد را برای پنجره می‌سازد.
- `Core/Signals/LogicBlock.cs` — `Parse` / `Expand` / `Compact` / `BuildBlock` / `BuildRequest` / `BuildConfig`. هدر کوتاه، هدر دروغین (`pairs > 240`)، نرخ صفر، و بلوک بریده همه با پیام رد می‌شوند.
- `Transport/EnfDevice.Logic.cs` (`partial`) — `SetLogic` (پژواک را با درخواست مقایسه می‌کند)، `ArmLogic`، `StopLogic`، `ReadLogicBlock`، `CaptureLogic` (arm → settle → stop → همهٔ بلوک‌ها را می‌کشد و رکورد را می‌سازد).
- پژواک `SET_LOGIC` مثل `SET_ACQ_CONFIG` با **CRC-16 دو بایتی** شروع می‌شود؛ پارسر از بایت ۲ می‌خواند.

## ۶. پنجرهٔ Logic Analyzer

در فهرست منابع، گزینهٔ تازه:

```
Board capture (real — needs the logic engine)
```

رفتار:
- برد وصل نیست ⇒ پیام نام‌دار، **کپچر قبلی دست‌نخورده**.
- موتور نیست (فلش قدیمی) ⇒ پیام `UNSUPPORTED` و توضیح اینکه فلش پیش از R160 است.
- موفق ⇒ رکورد واقعی برد؛ متن منبع می‌گوید «چند نمونه، با چه نرخ، تریگر نرم یا آزاد».
- تیک تریگر روشن باشد ⇒ ماسک/مقدار از همان دکمه‌های X/0/1 ساخته می‌شود و به برد می‌رود.

## ۷. اثبات بدون سخت‌افزار

| باتری | نتیجه |
|---|---|
| `python3 tools/mirrors/mirror_r160_logic_engine.py` | **۴۷/۴۷** |
| `sh firmware/enf/tests/run.sh` — میزبان C (ساده + ASan/UBSan) | **۲۱۹/۲۱۹** (دو بار) |
| همان اسکریپت — پورت stub | **۱۳۸/۱۳۸** (ساده + ASan/UBSan) |
| FFTA parity (دو بک‌اند) | سبز |
| کارت‌های self-test R160 در برنامه | ۵ کارت |

کارت‌های تازهٔ self-test:
1. بلوک run-length رفت‌وبرگشت می‌کند (۴ جفت، ۳۳ بایت).
2. بلوک عمیق شروع مطلق را نگه می‌دارد (۵٬۰۰۰٬۰۰۰) و جفت‌ها آفست بلوکی می‌مانند.
3. بلوک بریده با نام رد می‌شود.
4. چهار قانون با نام رد می‌کنند.
5. `SET_LOGIC` چهار TLV را به ترتیب تگ‌های فریمور می‌سازد.

## ۸. تست دستی (۹ مرحله، بدون سخت‌افزار)

```
1. برنامه را باز کن → Logic Analyzer.
2. منبع را روی Board capture بگذار (بدون برد).
3. Capture را بزن.
4. باید پیام «هیچ بردی وصل نیست» بیاید و کپچر قبلی بماند.
5. حالا یک برد وصل کن و دوباره Capture بزن.
6. اگر فلش قدیمی باشد: پیام UNSUPPORTED با اشاره به R160.
7. با فلش R160: منبع باید بگوید چند نمونه، با چه نرخ.
8. تیک Trigger را بزن، دو خط X/1 بگذار، Capture.
9. رکورد باید از همان الگو شروع شود یا صریح بگوید «تریگر دیده نشد».
```

## ۹. شکاف‌های باقی‌مانده (بعد از R160)

| شکاف | وضعیت |
|---|---|
| گروه دوم LA (Port D: PD2..PD7) | ⬜ نوشته نشده |
| تریگر سخت‌افزاری (مقایسه‌گر) | ⬜ H7 روی GPIO ندارد؛ تریگر نرم است |
| دیکودر پلاگین‌پذیر | ⬜ |
| دید ترکیبی LA+DAC/ADC | ⬜ |
| بورد واقعی برای اثبات نرخ/عمق | ⬜ |
| یک پترن بر تایمر (`pat_by_tim`) در Digital Output | ⬜ |
| burst-DMA سه‌فاز و open-drain I²C | ⬜ |

## ۱۰. فایل‌های این راند

```
firmware/enf/enf_logic.c                 (جدید)
firmware/enf/enf.h                       (+ چهار فرمان، شش تگ، قانون‌ها، سه قلاب پورت)
firmware/enf/enf_ctl.c                   (+ چهار case)
firmware/enf/enf_device.c                (+ defaults)
firmware/enf/enf_stm32_port.c            (+ موتور TIM4/DMA2/GPIOH)
firmware/enf/tests/run.sh                (+ enf_logic.c)
firmware/enf/tests/test_host.c           (+ موک‌ها و ۱۸ کارت)
firmware/enf/tests/stubs/*               (+ TIM4, DMA2_Stream4, DMA_NORMAL)
OcsFFT.Solution/src/OcsFFT.Core/Signals/LogicLaws.cs   (جدید)
OcsFFT.Solution/src/OcsFFT.Core/Signals/LogicBlock.cs  (جدید)
OcsFFT.Solution/src/OcsFFT.Transport/EnfDevice.Logic.cs (جدید)
OcsFFT.Solution/src/OcsFFT.Transport/EnfDevice.cs       (partial)
OcsFFT.Solution/src/OcsFFT.Transport/EnfProtocol.cs     (+ چهار فرمان)
OcsFFT.Solution/src/OcsFFT.App/Views/LogicAnalyzerWindow.xaml(.cs)  (+ منبع برد)
OcsFFT.Solution/src/OcsFFT.Core/SelfTest/SelfTestCases.cs           (+ پنج کارت)
tools/mirrors/mirror_r160_logic_engine.py               (جدید، ۴۷/۴۷)
tools/static_checks.py                                  (+ check_r160)
```

---

**نکتهٔ ساخت:** در این محیط `dotnet` نصب نیست، پس بیلد C# اجرا نشده است. صحت سمت C با کامپایلر واقعی (gcc، ‎-Werror‎) و باتری‌ها اثبات شد؛ سمت C# با `tools/static_checks.py` و بازبینی متن تأیید می‌شود، نه با ادعای بیلد.
