# مدارهای پین‌به‌پین فرانت‌اند DAC / ADC / DIO — R192 update روی R191

**وضعیت:** در R192 همان شیت‌های R191 بازسیم‌کشی شده‌اند؛ نام‌های هشت خروجی موجود حفظ شده و شیت نهم برای ریل‌های مثبت/منفی op-amp افزوده شده است. PDF/PNG/SVG در `docs/schematics/R191/` از مولد `tools/generate_r191_circuit_schematics.py` ساخته شده‌اند. این‌ها **طرح مفهومی قابل بازبینی** هستند، نه طرح ساخت: KiCad/ERC/DRC، SPICE، PCB، تأیید کانکتورهای واقعی و bench validation انجام نشده است. تا آن زمان PCB نسازید و ورودی ±24V را به برد اصلی وصل نکنید.

**فرض قابل‌تغییر برای ریل منفی:** ورودی جداگانهٔ +5V ایزوله → مبدل DC/DC ایزولهٔ دوخروجی +9VA/−9VA؛ مجموع مصرف دو ریل op-amp به‌طور موقت حداکثر 1W فرض شده است. شماره‌پین/footprint و per-rail derating ماژول `NMH0509SC` در این دور تأیید نشده؛ انتخاب نهایی مبدل به بار واقعی op-amp، بار خروجی و جریان لازم وابسته است. اگر ورودی، ریل هدف یا جریان بار شما متفاوت است، آن مشخصات باید پیش از تثبیت topology/قطعه جایگزین شوند؛ فعلاً این فرض فقط برای نمونهٔ آزمایشگاهی محدود است.

**مرز سخت‌افزاری:** برد STM32H743، firmware، پین‌های موجود، `MixedSignalWindow`، Signal Lab و Measurement Suite در این R192 تغییر عملکردی نکرده‌اند. conditioning روی برد خارجی/جداشونده است. USB پرسرعت روی برد جاری پیکربندی نشده و ADC خارجی سریع نباید مستقیماً به GPIOهای تأییدنشده متصل شود. موجودی/اصالت/تحویل فروشندگان با لینک‌های زیر تضمین نمی‌شود.

## 1) پهنای‌باند واقعی پروژه: تمایز بین silicon ceiling و streaming واقعی

### ADC داخلی H743 / Ethernet فعلی

در `firmware/enf/enf_stm32_port.c` سه موتور ADC مستقل وجود دارد و سقف firmware هر موتور `2,000,000 sample/s` است؛ مقدار واقعی به resolution و sample-time انتخاب‌شده نیز وابسته است. نگاشت فعلی:

| کانال | ورودی ADC | پایه MCU | نرخ firmware | نکته |
|---|---|---|---:|---|
| CH1 | ADC1_INP15 | PA3 | حداکثر 2 MS/s | مسیر/پین جاری |
| CH2 | ADC2_INP3 | PA6 | حداکثر 2 MS/s | مسیر/پین جاری |
| CH3 | ADC3_INP3 | PF7 | حداکثر 2 MS/s | مسیر/پین جاری |

در shared pacing پیش‌فرض، سه ADC با `TIM6_TRGO` هم‌زمان trigger می‌شوند. اسناد پروژه transport را یک لینک wireless با ظرفیت اسمی 100 Mbps معرفی می‌کنند؛ firmware در مسیر دستگاه UDP دارد، اما نرخ payload واقعی/مسیر بی‌سیم در این تغییر اندازه‌گیری نشده است. بنابراین 100 Mbps فقط سقف بودجه نظری است، نه نرخ تضمین‌شده. برآورد محافظه‌کارانه RAW با ظرف 16-bit برای هر sample:

| بار | داده خام پیش از header | نتیجه |
|---|---:|---|
| 1ch × 2 MS/s | 4 MB/s | زیر لینک wireless اسمی 100Mbit/s، هنوز نیازمند اندازه‌گیری صفر-loss |
| 2ch × 2 MS/s | 8 MB/s | ممکن است، اما headroom شبکه، packet/UDP و نرخ پایدار باید آزموده شود |
| 3ch × 2 MS/s | 12 MB/s | تقریباً کل 100-Mbit/s نظری 12.5 MB/s را مصرف می‌کند؛ با overhead برای zero-loss continuous قابل قبول نیست |
| 3ch × 1 MS/s | 6 MB/s | نقطه شروع ایمن‌تر برای آزمون live multi-channel؛ تضمین نهایی فقط پس از bench |

این اعداد محاسبه‌اند، نه throughput تضمین‌شده. با اولویت «صفر فقدان و تداوم نمونه‌ها»، نرخ پیوسته باید با overhead واقعی، capture queue و شمارنده‌های drop تعیین شود؛ در غیر این صورت acquisition را local/burst انجام دهید و بعد تخلیه کنید.

### USB: 480 Mbit/s یعنی High-Speed، نه Full-Speed

- USB 2.0 **Full-Speed = 12 Mbit/s** یعنی 1.5 MB/s نرخ سیگنال خام؛ برای ADC چندکاناله سریع مناسب نیست.
- USB 2.0 **High-Speed = 480 Mbit/s** یعنی سقف سیگنال نظری 60 MB/s پیش از protocol/host overhead؛ 60 MB/s را نباید با throughput payload واقعی یکی گرفت.
- پروژه جاری در `firmware/cube/projeh_ocs_fft.ioc`، RMII Ethernet را دارد و پیکربندی data-device/USB-HS PHY در آن وجود ندارد. گزینه USB-HS نیازمند برد capture جدا با FPGA/کنترلر USB-HS، PHY/bridge، DMA، حافظه buffer و PC transport/driver است.

## 2) سه DAC خارجی پیشنهادی

سه مدل زیر برای انتخاب بین هزینه، resolution و تعداد کانال هستند. هیچ‌کدام «DAC سریع چند-MS/s» نیست؛ هدف آن‌ها افزوده‌شدن precision/کانال خروجی است، نه دورزدن سقف نرم‌افزار/انتقال داده برد.

| انتخاب | ویژگی مهم | سرعت قابل اتکا برای طراحی اولیه | بازار ایران در بررسی 2026-10-26 | کاربرد |
|---|---|---|---|---|
| `MCP4922-E/P` | 12-bit، 2 خروجی، SPI تا 20MHz، settling تیپیک 4.5µs | حداکثر نظری از settling حدود 222 kupdates/s؛ برای سینوس کم‌اعوجاج با ≥10 نقطه/دوره، حدود 20kHz کلاس و پایین‌تر | ICKala صفحه `MCP4922-E/SL` با 4 قلم نمایش می‌داد؛ بسته DIP-14 در جست‌وجوی فروشندگان ایرانی هم فهرست شده بود. بسته/اصالت را قبل سفارش تأیید کنید. | گزینه نمونه اول کم‌هزینه و پکیج DIP-14 راحت‌تر |
| `DAC8552` | 16-bit، dual، SPI تا 30MHz، settling 10µs، مرجع خارجی | حدود 100kupdates/s بر اساس settling؛ موج کم‌اعوجاج 10 نقطه/دوره حدود 10kHz کلاس | Javan Electronic (`DAC8552IDGKR`) به‌صورت سفارش/تحویل وارداتی فهرست شده بود، نه stock قطعی. | دقت/نویز بهتر از MCP4922، نرخ پایین‌تر |
| `AD5664BCPZ` | 16-bit، 4 کانال، SPI تا 50MHz، settling تا 7µs طبق دیتاشیت | نرخ settling-محور محافظه‌کارانه ≈143kupdates/s؛ ≥10 نقطه/دوره حدود 14kHz کلاس. برخی listingها 223kS/s یا 4µs ذکر می‌کنند؛ طراحی نهایی باید با limit دیتاشیت/نمونه verify شود. | Lion Electronic محصول `AD5664BCPZ` را با مشخصات 16-bit/4ch و موجودی اعلام‌شده فهرست کرده بود؛ نتیجه جست‌وجو 67 عدد نشان می‌داد. stock لحظه خرید مجدداً کنترل شود. | انتخاب پیشنهادی برای چهار کانال و 16-bit؛ LFCSP نیازمند assembly دقیق است. |

### پیشنهاد انتخاب خروجی

- **نمونه اول:** `MCP4922-E/P` برای سادگی DIP و کم‌هزینه‌بودن؛ یا `AD5664` اگر چهار خروجی 16-bit و مونتاژ SMD دقیق قابل تأمین است.
- **وقتی پهنای‌باند واقعی خروجی بالای حدود 20–30kHz تمام‌مقیاس لازم باشد:** هیچ‌یک از این سه، بر اساس settling فوق، انتخاب درست قطعی نیست. باید سراغ high-speed DAC (به‌همراه reconstruction amplifier/filter و بررسی parallel/SPI/DMA) رفت؛ آن را به‌عنوان گزینه وارداتی/مرحله بعد نگه داشتم، نه BOM بازار ایرانِ تأییدشده.
- DAC داخلی STM32H743: 12-bit، حد سیلیکونی حدود 1MS/s در شرایط مربوط. با 10 نقطه در هر دوره، یک ceiling نمونه‌ای حدود 100kHz برای sine به دست می‌آید؛ firmware فعلی مسیر generic periodic-table برای PA4/PA5 را از طریق `SetDacWaveform`/`SetDacSync` و Signal Lab پشتیبانی می‌کند و planner سقف طراحی 1MS/s دارد؛ ولی AFE پیشنهادی، distortion/load و نرخ پیوسته هنوز در bench برای این طرح تأیید نشده‌اند. بنابراین 100kHz با حداقل 10 نقطه/دوره فقط سقف محاسباتی برای sine است، نه تضمین پهنای‌باند/کیفیت.

## 3) سه ADC خارجی با سه سطح نیاز

| سطح | قطعه | توان ADC | نرخ داده خام نمونه | مناسب برای |
|---|---|---|---:|---|
| 1 / precision تک‌کانال | `ADS8685` | 16-bit, 1ch, 500 kS/s, SPI؛ input ranges برنامه‌پذیر تا ±12.288V؛ input overvoltage protection تا ±20V طبق TI | 1 MB/s با container 16-bit | یک کانال خارجی، نرخ/precision متوسط. برای رنج واقعی ±24V به attenuator خارجی نیاز دارد؛ حفاظت ±20V، مجوز ±24V مستقیم نیست. SkyTech صفحه مدل ADS8685 را فهرست می‌کرد؛ stock/بسته/اصالت لحظه خرید استعلام شود. |
| 2 / چندکاناله هم‌زمان | `AD7606B` | 16-bit، 8ch simultaneous، 800 kS/s/channel، parallel/serial؛ ±5/±10V در hardware mode؛ input clamp تا ±21V | 12.8 MB/s = 8×800k×2 | بهترین تعادل برای 4–8 کانال و capture محلی؛ full-rate همه کانال‌ها از Ethernet فعلی عبور نمی‌کند. SkyTech listing ایرانی یافت شد اما صفحه در جست‌وجو `0` موجودی نشان می‌داد. |
| 3 / سنگین، USB-HS جدا | `AD7606C-16` | 16-bit، 8ch simultaneous، 1 MS/s/channel، parallel/serial، ±5/±10V | 16 MB/s = 8×1M×2 | زیرساخت USB 2.0 High-Speed با FPGA/controller و SDRAM. این 16MB/s از لینک wireless اسمی 100Mbps فعلی به‌صورت پیوسته نمی‌گذرد؛ Full-Speed USB هم کافی نیست. موجودی ایران در این بررسی تأیید نشد؛ وارداتی/قیمت و availability نامعلوم. |

> **محدودیت حیاتی:** Full-scale input، 16-bit resolution و sample throughput هم‌زمان باید در datasheet دقیق variant انتخابی، interface bandwidth و DMA controller محاسبه شود. قطعه ADC سریع به‌تنهایی مسیر host سریع نمی‌سازد.

## 4) مدار DAC بدون IC مبدل خارجی (STM32 DAC → خروجی ±5V)

شیت: `01_DAC_Internal_Wired.png`.

### اتصال یک کانال

1. `J1.PA4/DAC1_OUT1 → R1 1kΩ → net VDAC_A → U1A(+) pin 3`.
2. `U1A` = NE5532، DIP-8: `pin1 OUTA`, `pin2 −A`, `pin3 +A`, `pin4 V−`, `pin5 +B`, `pin6 −B`, `pin7 OUTB`, `pin8 V+`.
3. `R2=20.0kΩ, 1%: pin1 → pin2`؛ `R3=9.85kΩ, 0.1%: pin2 → VREF_A=2.463V buffered`.
4. `U1 pin8=+9VA`, `pin4=−9VA`; کانال B از `PA5/DAC1_OUT2` با `U1B` pins `5(+),6(−),7(OUT)` تکرار می‌شود.
5. `OUT_A pin1 → R4 100Ω → BNC centre`; BAT54S low-cap clamp به ±9VA در سمت خروجی، PTC اختیاری و SMBJ12CA در connector فقط با طراحی برگشت chassis. بار هدف `≥1kΩ` است، نه 50Ω.
6. مرجع پیشنهادی: REF5025AIDR (SOIC-8، VIN مجاز TI از 2.7 تا 18V) از +5VA تغذیه می‌شود؛ خروجی 2.500V از تقسیم 100k/1.5k به VREF_RAW≈2.463V می‌رسد و U3A از نوع TLV2372 روی +5VA/AGND آن را buffer می‌کند. تغذیه +9VA نیز از نظر حد VIN قطعه مجاز است، اما برای جداسازی مرجع از ریل آنالوگ انتخاب نشده. اتصالات مرجع/زمین به روش star و بدون مسیر برگشت جریان دیجیتال.

رابطه: `VOUT=(1+20k/9.85k)·VDAC−(20k/9.85k)·2.463 ≈ 3.030·VDAC−5V`؛ بنابراین 0/1.65/3.3V تقریباً −5/0/+5V.

## 5) مدار DAC خارجی MCP4922

شیت: `02_DAC_External_MCP4922_Wired.png`. MCP4922-E/P در PDIP-14:

| پین | سیگنال | اتصال |
|---:|---|---|
| 1 | VDD | +5VD؛ C=100nF به pin12 |
| 2,6,7 | NC | باز بمانند |
| 3 | /CS | SPI_CS؛ pull-up 10k به +3V3 برای default inactive |
| 4 | SCK | SPI_SCK از host adapter بررسی‌شده |
| 5 | SDI | SPI_MOSI از host adapter بررسی‌شده |
| 8 | LDAC | AGND برای update با CS rising و هم‌زمان‌سازی هر دو channel |
| 9 | SHDN | +5VD با pull-up 10k |
| 10 | VOUTB | DAC channel B، 0..5V nominal |
| 11 | VREFB | مرجع 2.500V |
| 12 | VSS | AGND |
| 13 | VREFA | مرجع 2.500V |
| 14 | VOUTA | DAC channel A، 0..5V nominal |

`MCP4922 gain=2×` با VREF=2.5V → خروجی DAC nominal 0..5V. هر خروجی از 1k به op-amp NE5532 می‌رود؛ non-inverting stage با `Rf=Rg=10k`, `Rg` به buffered +5.000V، روی ±9VA کار می‌کند: `VOUT=2·VDAC−5V`. خروجی با 100Ω سری به BNC. `REF5025AIDR` با VIN از +5VD (2.7–18V مجاز طبق TI؛ +9VA هم مجاز است اما برای جداسازی انتخاب نشده) مرجع +2.500V می‌سازد: pins 2 VIN, 4 AGND, 6 VOUT, 5 TRIM/NR با خازن 1µF؛ pins 1/8 DNC, 3 TEMP (باز), 7 NC. `U3A TL072 DIP-8`: pin3=+2.500V, pin2 feedback node, Rf 10k pin1→pin2, Rg 10k pin2→AGND, pin1=+5.000V; pins8/4=±9VA. U2A/B خروجی‌ها روی NE5532 جدا هستند. هر دو DAC باید با یک دستور write و LDAC مشترک هم‌زمان latch شوند.

`MCP4922` هیچ پین SPI از MCU اصلی را در این مدار فرض نمی‌کند: J1 یک adapter خارجی با logic 3.3V است و pin-ownership واقعی MCU تعیین نشده. U3B از نوع TLV2372 روی +5VA/AGND، با Rf=Rg=10k، مرجع +2.500V را به +5.000V_BIAS buffer/gain می‌کند؛ U2A/U2B در NE5532 روی ±9VA دو channel خروجی را می‌سازند. این مدار تا وقتی SPI/DMA و waveform continuity در firmware پیاده نشده، plug-and-play نیست.

## 6) مدار ADC داخلی H743 با conditioning ±5/±15/±24V

شیت: `03_ADC_Internal_H743_Wired.png`. برای هر کانال یک ورودی، یک divider و دو مرحله op-amp؛ دامنه ورودی خارجی در connector با selector سه‌حالته BBM انتخاب می‌شود.

| Range | Rtop | Rbottom | نسبت | VDIV روی full-scale |
|---|---:|---:|---:|---:|
| ±24V | 931kΩ | 61.9kΩ | 0.0624 | ±1.497V |
| ±15V | 900kΩ | 100kΩ | 0.1 | ±1.500V |
| ±5V | 700kΩ | 300kΩ | 0.3 | ±1.500V |

`VIN → RIN 1kΩ/0.5W → common of S1`. برای هر رنج، RT بین VIN و node divider، RB از node به AGND؛ S1 wiper فقط به VDIV وصل است. TVS input SMBJ30CA به chassis برای ESD/transient (نه DC overvoltage rating)، clamp کم‌نشتی پس از RIN، مقاومت‌های E96 0.1% voltage-rated. تغییر رنج در حالی که سیگنال زنده است ممنوع.

`U2A TL072P` با pinout استاندارد dual op-amp (`1 OUTA,2−A,3+A,4 V−,5+B,6−B,7 OUTB,8 V+`) روی ±9VA به‌صورت follower بافر VDIV. یک divider `1kΩ/1kΩ` از +3V3A به AGND می‌سازد `VBIAS≈1.65V`; دو resistor برابر `R1A=R1B=100kΩ` میان BUF_DIV و VBIAS، midpoint را تقریباً `(VDIV+1.65)/2` می‌کند. `U3B TLV2372` روی +3V3A/AGND با `Rf=Rg=10kΩ` (Rg به AGND) → `VADC=VDIV+1.65V`. دامنه ایده‌آل ADC ≈0.15..3.15V. `RISO=47Ω` و `CAA=1nF` نزدیک ADC pin؛ clamp نهایی اختیاری است و تا محاسبهٔ leakage/absolute-maximum تأیید نشده.

پین‌های MCU این سه ورودی همان mapping جاری firmware هستند: `PA3/ADC1_INP15`, `PA6/ADC2_INP3`, `PF7/ADC3_INP3`. هیچ پین جدید یا جایگزینی روی برد اصلی لازم نیست.

## 7) مدار external ADC منتخب: AD7606B و کاربرد USB tier

شیت `04_ADC_External_AD7606B_Wired.png` و pin table در همین بخش. یک نکته در شیت: `REFIN/REFOUT` **pin 41**، `REFGND` pins `42,43,46`، `REFCAPA/B` pins `44,45`; `AGND` pins `2,26,35,40,47`. این pin grouping را پیش از fabrication با Rev.B datasheet تثبیت کنید.

- `AVCC`: pins `1,37,38,48` به +5VA؛ هر rail با 100nF نزدیک pin و bulk local.
- `VDRIVE pin23 → +3V3IO`; تمام GPIO/parallel logic با همین rail.
- `OS0..2 pins3..5 → GND` برای hardware mode بدون oversampling؛ `PAR/SER pin6 → GND` برای parallel interface؛ `STBY pin7 → +3V3IO`.
- `RANGE pin8`: HIGH = ±10V، LOW = ±5V (hardware mode). هنگام تغییر رنج تقریباً 80µs settle اضافه درنظر بگیرید.
- `CONVST pin9` به timer trigger روی capture controller جدا؛ `WR pin10→VDRIVE`; `RESET pin11` active-high pulse؛ `RD/SCLK pin12→HOST_RD`; `CS pin13→HOST_CS`; `BUSY pin14→HOST_BUSY`; `FRSTDATA pin15→HOST_FRSTDATA`.
- Parallel data: `DB0..DB6 pins16..22`, `DB7 pin24`, `DB8 pin25`, `DB9 pin27`, `DB10 pin28`, `DB11 pin29`, `DB12..15 pins30..33` → host 16-bit capture bus. Pins 29/24..28 multifunc; confirm parallel selection.
- `REF SELECT pin34→VDRIVE` internal reference selected. `REGCAP pins36/39`: هرکدام 1µF به AGND مجزا. `REFIN/REFOUT pin41`: 100nF به REFGND. `REFGND pins42/43/46→AGND`. `REFCAPA/B pins44/45` به هم و 10µF به AGND.
- Analog channels: `V1/V1GND 49/50`, `V2 51/52`, `V3 53/54`, `V4 55/56`, `V5 57/58`, `V6 59/60`, `V7 61/62`, `V8 63/64`. هر VxGND به star AGND نزدیک کانکتور. Divider/range network باید ±24V را به ±10V limit کند؛ ±21V internal clamp را برای ورودی 24V استفاده نکنید.

برای external ADC AFE selector، بار داخلی 5MΩ مدل AD7606B را در نسبت divider وارد کنید: ±15V با `Rtop=300kΩ, Rbottom=680kΩ` (Rbottom∥5M≈598.6k؛ خروجی تقریباً ±9.99V)؛ ±24V با `560kΩ/432kΩ` (Rbottom∥5M≈397.7k؛ خروجی تقریباً ±9.97V). ±5V مستقیم و `RANGE=LOW` (±5V). برای ±24/±15، `RANGE=HIGH` (±10V). S1 دوپل/سه‌حالته، break-before-make، هم‌زمان مسیر آنالوگ و pin 8 را تغییر می‌دهد؛ فقط acquisition متوقف باشد.

`AD7606B` parallel bus را به یک FPGA/capture controller یا adapter آینده ببرید، نه به pinهای نامشخص H743. برای AD7606C-16 در USB-HS tier، همین pinout/پکیج را کورکورانه reuse نکنید؛ pin-to-pin، external reference, power sequencing و interface mode را از datasheet C-16 دقیقاً بازبینی کنید.

## 8) Digital Output — 3.3/5V logic + load جداگانه

بخش logic: هر `ENF_PWM_BOARD` outputِ firmware به دو buffer ورودی موازی می‌رود: `SN74LVC245A` روی +3V3 و `SN74HCT245` روی +5V. برای هر IC: pin20=VCC, pin10=GND, pin1=DIR ثابت A→B, pin19=/OE با pull-up به VCC تا reset خاموش باشد. A1..A4 pins2..5 به MCU nets؛ B1..B4 pins18..15 از طریق selector BBM خروجی 3V3 یا 5V انتخاب می‌شود. **هیچ‌وقت دو خروجی buffer را به هم نبندید.** `33..68Ω` سری نزدیک IC؛ تنها logic-load با target ≤6mA.

Map فعلی `ENF_PWM_BOARD` به ترتیب slot:

| PWM slot | timer/channel | پایهٔ firmware |
|---:|---|---|
| 0 | TIM1_CH1 | PA8 |
| 1 | TIM1_CH2N | PB14 |
| 2 | TIM1_CH3N | PB1 |
| 3 | TIM12_CH2 | PB15 |
| 4 | TIM16_CH1 | PB8 |
| 5 | TIM17_CH1 | PB9 |
| 6 | TIM17_CH1N | PB7 |
| 7 | TIM5_CH1 legacy | PH10 |

این جدول mapping جاری firmware است، نه مجوز تغییر pinmux یا ترکیب کانکتور؛ ابتدا تطبیق با revision واقعی PCB و owner pin-audit لازم است. DIO logic outputs با PWM pattern outputs یکسان نیستند مگر software mapping عمداً برقرار شود.

**Load output جدا:** از `LOAD_EN` مجزا (یک پایه باید پیش از تخصیص تأیید شود) با 10k pulldown به TC4427A gate driver (`PDIP-8: 1 NC, 2 IN_A, 3 GND, 4 IN_B, 5 OUT_B, 6 VDD, 7 OUT_A, 8 NC`; IN_B پایین، VDD=`+10..12V`, decoupling 100nF+1µF)؛ pin7 OUT_A→22Ω→gate `IRLZ44N` logic-level، gate pulldown 100k؛ MOSFET `TO-220 pin1=G, pin2=D/tab, pin3=S`; Source→PGND, Drain→load return. بار خارجی 5..24V با فیوز مستقل ≤1A و SS34 flyback across load (cathode→+V, anode→drain). Motor/actuator creation disarmed by default; لاجیک بافر هرگز برای جریان موتور استفاده نشود. `IRFZ44N` را جایگزین IRLZ44N نکنید مگر gate drive و RDS(on) با VGS واقعی محاسبه شود.

## 9) Digital Input — هفت کانال LOW/HIGH

شماتیک تکرارشونده ×7؛ pin mapping قطعی:

| lane | input connector | H743 input pin |
|---|---|---|
| D0 | JIN.1 | PH8 |
| D1 | JIN.2 | PH9 |
| D2 | JIN.3 | PH11 |
| D3 | JIN.4 | PH12 |
| D4 | JIN.5 | PH13 |
| D5 | JIN.6 | PH14 |
| D6 | JIN.7 | PH15 |
| reference | JIN.8 | DGND |

`LOW`: J_Dn→R1L=10kΩ/0.5W→S1A→clamp/Schmitt input; for 3.3/5V logic only. The dual clamp is intended to bound the input to DGND/+3V3; diode current, rail back-feed and miswire/fault behavior still need bench verification. Do not leave a 12/24V source in LOW.

`HIGH`: J_Dn→R1H=27kΩ→node H; R2H=10kΩ from node H to DGND; node H→R3H=1kΩ→S1A/clamp. 12V gives ≈3.24V; 24V is clamped at +3V3 and R3H limits the injected current. S1 is break-before-make and must not move live. Threshold margin, BAV99 current, +3V3 rail absorption and fault thermal behavior remain unvalidated; this is not an isolation/surge/mains front-end.

Use three `74HC14` DIP-14: each pin14=+3V3, pin7=DGND, 100nF. Allocate two inverters per lane to restore polarity:

| lane | first gate | second gate | output series |
|---|---|---|---|
| D0 | U1A 1→2 | U1B 3→4 | 100Ω→PH8 |
| D1 | U1C 5→6 | U1D 9→8 | 100Ω→PH9 |
| D2 | U1E 11→10 | U1F 13→12 | 100Ω→PH11 |
| D3 | U2A 1→2 | U2B 3→4 | 100Ω→PH12 |
| D4 | U2C 5→6 | U2D 9→8 | 100Ω→PH13 |
| D5 | U2E 11→10 | U2F 13→12 | 100Ω→PH14 |
| D6 | U3A 1→2 | U3B 3→4 | 100Ω→PH15 |

`74HC14` at 3.3V does not guarantee 1.8V inputs. It is not galvanically isolated, not mains-rated, and not EFT/surge/automotive certified. Verify real propagation delay, cable edge, LA trigger and DMA continuity before 20 MS/s.

## 10) BOM seed and buy/assembly notes

| Role | candidate | note |
|---|---|---|
| Bipolar output/reference | NE5532P DIP-8 ×2; TLV2372 SOIC-8; REF5025AIDR SOIC-8; TL072P DIP-8 | NE5532 needs ±9VA; verify summed rail current, output current/thermal, capacitive load and stability. |
| Isolated analog rails | NMH0509SC function-labelled candidate; +5V_ISO input → ±9VA | 1W aggregate is only a provisional budget; per-rail derating, pinout, startup/ripple and real load must be verified before selection. |
| External dual DAC base | MCP4922-E/P PDIP-14 | SPI DAC with 2.5V ref, needs external ±9V analog output stage. |
| Higher resolution DAC | DAC8552IDGKR or AD5664BCPZ | DAC8552 import order; AD5664 fine-pitch LFCSP assembly. |
| ADC internal input conditioner | TL072 DIP-8 + TLV2372 SO-8 | divider precision, low leakage, input overvoltage limits and acquisition settling to be tested. |
| External precision ADC | ADS8685IPW | TSSOP-16; check exact range/mode. |
| External simultaneous ADC | AD7606BBSTZ | LQFP64; local listing existed but showed out-of-stock; confirm availability. |
| Input range digital stage | 74HC14 ×3, BAV99 dual-clamp ×7, R1L=10kΩ / R1H=27kΩ+10kΩ+R3H=1kΩ | threshold, rail back-feed and continuous fault cases are not certified. |
| 3V3/5V output buffers | SN74LVC245A + SN74HCT245; BBM selectors ×4/8 | verify exact package/datasheet pinout, VCC decoupling and reset-OE behavior. |
| External load | TC4427A, IRLZ44N, ≤1A prototype fuse, SS34 flyback, separate +12V_DRV | select ratings by actual load current/inductance; +12V_DRV is a separate gate-driver supply and the load path is not a logic output. |

### Local market references checked 2026-10-26

- `MCP4922-E/SL` listing with small observed stock: [ICKala](https://ickala.com/43-ic-parts?%253Fp%253D172=&p=138); additional domestic listing: [IC-Online MCP4922-E/P](https://www.ic-online.com/fa/products/microchip-technology/mcp4922-ep).
- `DAC8552IDGKR` order listing in DAC catalog: [Javan Electronic DAC category](https://www.javanelec.com/shop/category/906/digital-to-analog-converters-dac/%D8%A2%DB%8C-%D8%B3%DB%8C-%D9%85%D8%A8%D8%AF%D9%84-%D8%AF%DB%8C%D8%AC%DB%8C%D8%AA%D8%A7%D9%84-%D8%A8%D9%87-%D8%A2%D9%86%D8%A7%D9%84%D9%88%DA%AF).
- `AD5664BCPZ` local listing/stock field: [Lion Electronic](https://lionelectronic.ir/products/732-AD5664BCPZ).
- `REF5025AIDR` official input range and pin map (VIN 2.7–18V; pins 2 VIN, 4 GND, 5 TRIM/NR, 6 VOUT): [TI REF50xx datasheet](https://www.ti.com/lit/ds/symlink/ref50.pdf). The design intentionally uses +5VD for isolation; +9VA is also within the REF5025 VIN limit.
- `ADS8685` local listing: [SkyTech](https://www.skytech.ir/product_details.aspx?ID_Parts=13364&ADS8685IPWR=).
- `AD7606B` local listing (stock was 0 at lookup): [SkyTech listing](https://www.skytech.ir/M_Product_details.aspx?ID_Parts=16448&ADS8684=); manufacturer performance/pinout: [ADI AD7606B](https://www.analog.com/en/products/ad7606b.html) and [Rev.B datasheet](https://www.analog.com/media/en/technical-documentation/data-sheets/ad7606b.pdf).
- `AD7606C-16` 1MSPS family data: [ADI datasheet](https://www.analog.com/media/en/technical-documentation/data-sheets/ad7606c-16.pdf). Iran-stock confirmation not found during this lookup.
- `MCP4922` specs: [Microchip datasheet](https://ww1.microchip.com/downloads/en/devicedoc/21897b.pdf). `DAC8552`: [TI product page](https://www.ti.com/product/dac8552/description). `AD5664`: [ADI datasheet/product](https://www.analog.com/en/products/ad5664.html).

## 11) Assembly and validation gate

1. Validate exact manufacturer/order code, pinout, supply rails, package land patterns, resistor voltage/wattage and source stock; one-time vendor page availability is not authenticity proof.
2. Run ERC/DRC and SPICE for DAC offsets/rail headroom/stability, ADC range errors and input clamp current, digital logic thresholds, MOSFET SOA/thermal/flyback. Derive filter corners and anti-alias requirements from the required capture bandwidth.
3. Power the external board alone from current-limited supplies; verify ±9VA, +5VD, +5VA, +3V3A and reference nodes with no MCU connection.
4. DAC: begin at midscale, 10kΩ load; then ±5V extremes into 1kΩ. Measure gain, offset, distortion, settle, slew, thermal and short response. Never attach 50Ω load to current design.
5. ADC: start ±5V range at low frequency/amplitude, calibrate each range; then ±15V, finally limited-current ±24V only after divider/clamp heating checks. Confirm no ADC pin below GND or above VDDA and no alias/settling errors at target rate.
6. DIO: test low-voltage logic first with no load; test each lane and timer trigger/continuity, then 12/24V HIGH range from a current-limited isolated source. Load driver uses dummy resistor and independent fused supply before any actuator.
7. Only after the owner approves connector/pin map and bench results may the circuit be imported into KiCad and PCB routed. No STM32 IC removal/desoldering or risky board-pin repurpose is part of this design.

## 12) R192 — اصلاح شیت‌های موجود، گزینه‌های قطعه و وضعیت ریل منفی

### فایل‌های اصلیِ به‌روزشده (همان نام‌های قبلی)

مولد، هشت PNG/SVG موجود را درجا بازتولید می‌کند و یک صفحهٔ نهم برای تولید ریل‌های op-amp می‌افزاید:

- `01_DAC_Internal_Wired.png/.svg` — DAC داخلی، NE5532، مرجع 2.500V و divider/buffer 2.463V.
- `02_DAC_External_MCP4922_Wired.png/.svg` — MCP4922 واقعی با pin map، دو channel AFE و U3B برای +5V_BIAS.
- `03_ADC_Internal_H743_Wired.png/.svg` — سه divider، selector، buffer/level shift و PA3/ADC1_INP15.
- `04_ADC_External_AD7606B_PinMap.png/.svg` — pin map و bus host؛ نام فایل فعلی `PinMap` است.
- `05_ADC_External_AD7606B_AFE.png/.svg` — attenuator و pole دوم selector به RANGE pin 8.
- `06_Digital_Input_Wired.png/.svg` — یک lane از هفت ورودی Port H با LOW/HIGH selection؛ فقط PH8/PH9/PH11..PH15 در جدول.
- `07_Digital_Output_Wired.png/.svg` و `08_Digital_Load_Driver_Wired.png/.svg` — selector خروجی logic جدا از درایور بار.
- `09_Analog_Rails_NMH0509SC.png/.svg` — ورودی +5V ایزوله به ریل‌های ±9VA و نقطهٔ AGND star.
- `R191_PinLevel_Circuit_Schematics.pdf` — PDF نُه‌صفحه‌ای چندبرگی.

تولید نهایی با `tools/generate_r191_circuit_schematics.py` انجام شد (PDF نُه‌صفحه‌ای و PNG/SVGها) و هر 9 raster بازبینی بصری شد. اصلاحات نهایی شامل دورزدن مسیر مرجع 1.65V صفحه 03 از محدودهٔ J1 و حذف سیم تکراری ورودی AD7606B صفحه 05 بود. این بازبینی، تطبیق CAD/ERC، صحت هر package footprint، SPICE یا bench نیست. فضای برخی شیت‌ها هنوز متراکم است؛ پیش از ساخت باید به KiCad با symbol/library تأییدشده منتقل و ERC/DRC اجرا شود.

### تشخیص Self-Test و تغییر regression

مالک گزارش داده است `3477 passed / 1 failed`؛ تنها شکست این بود: `The lock meter (GPT-F15)` → `R189: masked RLE, trigger mask, edge qualifiers, and first/last trigger indices remain exact`. در `LogicBlock.CompactMasked` قرارداد واقعی `KeyValuePair<ushort,ushort>` برابر **(sample offset, logic state)** است؛ برای دادهٔ 4096 نمونه‌ای با mask `0x0003`، مقدار maskشده همواره `0x0001` است و خروجی درست یک زوج `(0, 0x0001)` است، نه run-length برابر 4096. بنابراین انتظار قدیمی `.Value == 4096` غلط بود و به‌احتمال زیاد علت مستقیم شکست است. ASSERT تجمیعی با هفت Check مستقل جایگزین شده: تعداد انتقال‌های unmasked، زوج offset/state و sample count، TLV mask، edge qualifier، first index، last index، و matcher compiled. این **اصلاح انتظار و گرانولاریتی** است؛ چون .NET روی محیط حاضر موجود نیست و پس از اصلاح Windows Self-Test اجرا نشده، رفع شکست/قبولی ادعا نمی‌شود. Regression mirror فقط مدل RLE و وجود assertionها را ایستا تأیید می‌کند.

### Encoder → DC Servo/Rack chart restore

`DigitalScopeWindow.Encoders.cs` اکنون `TabControl.SelectedIndex` واقعی را با `DependencyPropertyDescriptor` مشاهده می‌کند، callback را به `DispatcherPriority.Loaded` می‌فرستد و transitionهای stale را نادیده می‌گیرد؛ خروج از Encoder timer/guide/compact mode را پاک می‌کند، preview signature را invalidate می‌کند و `RequestPreview()` می‌زند. برگشت به Encoder viewport قبلی را حفظ می‌کند. handler هنگام بسته‌شدن پنجره detach می‌شود. `tools/mirrors/mirror_r192_rle_and_chart_restore.py` قرارداد source-level/RLE را PASS کرده؛ WPF build، زنده‌بودن Rack/DC Servo، zoom/pan runtime و regression UI **هنوز اجرا نشده‌اند**.

### گزینه‌های قطعه و پیوندها — stock نامطمئن است

| نقش / قطعهٔ مبنا | فروشگاه ایرانی / وضعیت مشاهده‌شده | 2–3 جایگزین مشابهِ لینک‌دار | تفاوت کلیدی / هشدار |
|---|---|---|---|
| Dual DAC: `MCP4922-E/P` | [ICKala](https://ickala.com/43-ic-parts?%253Fp%253D172=&p=138)، [IC-Online](https://www.ic-online.com/fa/products/microchip-technology/mcp4922-ep)؛ بسته/موجودی جاری تأیید نشده | [DAC8552](https://www.ti.com/product/dac8552/description) — [فهرست DAC جَوَن](https://www.javanelec.com/shop/category/906/digital-to-analog-converters-dac/%D8%A2%DB%8C-%D8%B3%DB%8C-%D9%85%D8%A8%D8%AF%D9%84-%D8%AF%DB%8C%D8%AC%DB%8C%D8%AA%D8%A7%D9%84-%D8%A8%D9%87-%D8%A2%D9%86%D8%A7%D9%84%D9%88%DA%AF)؛ [DAC80502](https://www.ti.com/product/DAC80502)؛ [AD5664](https://www.analog.com/en/products/ad5664.html) — [Lion](https://lionelectronic.ir/products/732-AD5664BCPZ) | تعداد channel، رزولوشن، پکیج، reference و پروتکل/زمان‌بندی متفاوت است؛ جایگزین مستقیم pin-compatible نیستند. جَوَن سفارش وارداتی گزارش شده بود. |
| Dual/quad precision DAC: `AD5664BCPZ` | [Lion listing](https://lionelectronic.ir/products/732-AD5664BCPZ)؛ stock درج‌شده در lookup قبلی تضمین جاری/اصالت/تحویل نیست | [DAC80504](https://www.ti.com/product/DAC80504)؛ [DAC8552](https://www.ti.com/product/dac8552/description)؛ [DAC80502](https://www.ti.com/product/DAC80502) و [فهرست DAC جَوَن](https://www.javanelec.com/shop/category/906/digital-to-analog-converters-dac/%D8%A2%DB%8C-%D8%B3%DB%8C-%D9%85%D8%A8%D8%AF%D9%84-%D8%AF%DB%8C%D8%AC%DB%8C%D8%AA%D8%A7%D9%84-%D8%A8%D9%87-%D8%A2%D9%86%D8%A7%D9%84%D9%88%DA%AF) | DAC80504 چهارکاناله، DAC80502 دوکاناله؛ supply/reference/update semantics و پکیج را جداگانه بررسی کنید. |
| ADC simultaneous 8ch: `AD7606B` | [SkyTech](https://www.skytech.ir/M_Product_details.aspx?ID_Parts=16448&ADS8684=)؛ در بررسی قبلی موجودی صفر دیده شد | [AD7606C-16](https://www.analog.com/media/en/technical-documentation/data-sheets/ad7606c-16.pdf)؛ [ADS8685](https://www.ti.com/product/ADS8685) — [SkyTech listing](https://www.skytech.ir/product_details.aspx?ID_Parts=13364&ADS8685IPWR=)؛ [صفحهٔ AD7606B](https://www.analog.com/en/products/ad7606b.html) برای variant/reference | AD7606C-16 یک family/variant با نرخ متفاوت است؛ ADS8685 تک‌کاناله و SPI است و drop-in نیست. ADS8685 listing/stock نیز تضمین نشده است. |
| Precision 2.5V reference: `REF5025AIDR` | لینک محلی SKU دقیق در این دور تأیید نشد؛ [catalog قطعات ICKala](https://ickala.com/43-ic-parts?%253Fp%253D172=&p=138) فقط مسیر جست‌وجو است | [ADR4525](https://www.analog.com/en/products/adr4525.html)؛ [LT6655-2.5](https://www.analog.com/en/products/lt6655-2.5.html)؛ [REF5025 datasheet](https://www.ti.com/lit/ds/symlink/ref50.pdf) | جایگزین‌ها pinout، drive، noise، startup و capacitor requirements متفاوت دارند؛ جریان/ظرفیت خازن باید با circuit دوباره محاسبه شود. stock ایران تأیید نشده. |
| Op-amp pair: `NE5532P` | فروشندهٔ ایرانی SKU/موجودی دقیق در این دور راستی‌آزمایی نشده؛ [جست‌وجوی دستهٔ IC در ICKala](https://ickala.com/43-ic-parts?%253Fp%253D172=&p=138) | [OPA197](https://www.ti.com/product/OPA197)؛ [TL072](https://www.ti.com/product/TL072B)؛ [NE5532](https://www.ti.com/product/NE5532) | OPA197 یک‌تایی است؛ TL072 و NE5532 ورودی/rail/output-drive متفاوت دارند و تعویض بدون محاسبهٔ common-mode، نویز، GBW و load مجاز نیست. |
| Dual low-voltage buffer: `TLV2372` | لینک ایرانی برای exact suffix تأیید نشد؛ [جست‌وجوی قطعات ICKala](https://ickala.com/43-ic-parts?%253Fp%253D172=&p=138) | [TLV9062](https://www.ti.com/product/TLV9062)؛ [OPA2192](https://www.ti.com/product/OPA2192)؛ [TLV2372](https://www.ti.com/product/TLV2372) | ورودی/خروجی rail-to-rail، offset، GBW و supply متفاوت؛ به‌ویژه +5V_BIAS topology را دوباره تحلیل کنید. stock تأیید نشده. |
| DC/DC ایزولهٔ `+5V_ISO → ±9VA` | NMH0509SC صرفاً candidate؛ در این دور فروشگاه ایرانی/موجودی و pin numbering ماژول تأیید نشد | دو جایگزین ماژول فقط پس از تعیین بار واقعی، derating هر rail، ایزولاسیون و footprint قابل انتخاب‌اند؛ فعلاً part number جایگزین پیشنهاد نشده تا نام/پین قطعه حدس زده نشود. | شرط اولیه: ورودی +5V جدا، dual ±9V، isolated, مجموع خروجی ≤1W provisional. برای نهایی‌سازی، جریان هر rail و خروجی موردنیاز را اعلام/اندازه‌گیری کنید. |

**تاریخ بازار:** صفحات محلی در 2026-10-26 بررسی شده‌اند؛ زمان این گزارش، stock، اصالت، گارانتی و تحویل دوباره تأیید نشده‌اند. محصولات TI/ADI/Microchip پیوند رسمی سازنده‌اند، نه فروشگاه ایران.

### Verification snapshot در R192

- `/tmp/r192-eda/bin/python tools/generate_r191_circuit_schematics.py`: اجرا شد؛ PDF 9 صفحه و خروجی‌های PNG/SVG تولید شدند و هر 9 raster بازبینی بصری شدند. مسیر مرجع صفحه 03 و سیم تکراری ورودی صفحه 05 پیش از خروجی نهایی اصلاح شدند.
- `/tmp/r192-eda/bin/python tools/mirrors/mirror_r192_rle_and_chart_restore.py`: PASS؛ تأیید source/model است، نه تست runtime محصول یا UI.
- `/tmp/r192-eda/bin/python tools/mirrors/mirror_r274.py`, `mirror_r277_audit.py`, `mirror_r278.py`: هر سه PASS جداگانه.
- `git diff --check`: PASS پس از تولید نهایی.
- `verify_checkout.py --root .`: پیش‌تر CURRENT روی شاخهٔ جاری و version `0.1.321` گزارش شد؛ پس از تغییرات نهایی اسناد باید دوباره اجرا شود.
- Firmware: `270/270` host عادی، `270/270` ASan/UBSan، `27/27` FFTA parity (هر دو backend)، `183/183` port stub.
- Python SDK: `20` tests، `19` passed و `1` skip به علت نبود NumPy در Python پیش‌فرض.
- `static_checks.py`: اجرای Python پیش‌فرض گزارش FAILهای R274/R277/R278/R279 را نشان داد؛ تشخیص مجزا: علت هر چهار مورد نبود NumPy در Python پیش‌فرض بود، و mirrorهای مربوطه با Python محیط `/tmp/r192-eda` که NumPy دارد PASS شدند. اجرای کامل static suite بیش از 9 دقیقه ادامه یافت و به‌دلیل کندی دستی متوقف شد؛ بنابراین verdict کامل suite ادعا نمی‌شود.
- `dotnet`, Windows WPF build/Core Self-Test، KiCad ERC/DRC، SPICE و hardware bench اجرا نشده‌اند. Stock ایرانی و اصالت قطعات تأیید نشده.
