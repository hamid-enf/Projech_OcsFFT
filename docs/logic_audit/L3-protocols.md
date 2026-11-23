# L3 — شانزده پروتکل

**واحد:** L3 + ۱۵ زیرواحد · **فایل‌ها:** ۲۸ · **متدها:** ۱۹۱ · **خطوط:** ۷٬۰۴۶

---

## ۰. ترتیب کار: چگالی پوشش، نه حدس

نخست یک اندازه‌گیری — با **نام کلاس اعلان‌شده**، نه نام فایل (همان
تلّه‌ای که قبلاً `Modbus` را ۰ نشان داده بود):

| واحد | متد | خط | ارجاع تست | خط/ارجاع | انواع |
|---|---:|---:|---:|---:|---|
| **DMX** | ۵ | ۲۶۱ | ۴ | **۶۵٫۲** | DmxDecoder |
| SMBus | ۷ | ۳۹۵ | ۹ | ۴۳٫۹ | SmbusDecoder |
| NEC-IR | ۶ | ۲۸۹ | ۷ | ۴۱٫۳ | NecIrDecoder |
| PS/2 | ۳ | ۲۲۳ | ۶ | ۳۷٫۲ | Ps2Decoder |
| 1-Wire | ۵ | ۲۲۱ | ۷ | ۳۱٫۶ | OneWireDecoder |
| Modbus | ۱۳ | ۵۴۶ | ۲۱ | ۲۶٫۰ | ModbusRtuDecoder/Ascii |
| Manchester | ۳ | ۲۰۷ | ۸ | ۲۵٫۹ | ManchesterDecoder |
| LIN | ۸ | ۶۰۶ | ۳۱ | ۱۹٫۵ | LinDecoder |
| JTAG | ۳ | ۳۰۸ | ۱۸ | ۱۷٫۱ | JtagDecoder |
| I2S | ۱ | ۲۰۴ | ۱۳ | ۱۵٫۷ | I2sDecoder |
| I2C | ۴ | ۳۶۵ | ۳۰ | ۱۲٫۲ | I2cBytes/I2cDecoder |
| UART | ۱۸ | ۵۸۵ | ۶۰ | ۹٫۸ | UartBytes/UartDecoder |
| SPI | ۱۲ | ۸۳۰ | ۱۰۸ | ۷٫۷ | SpiDecoder |
| Parallel | ۴ | ۲۷۶ | ۳۹ | ۷٫۱ | ParallelBusDecoder |
| CAN | ۳۸ | ۹۴۱ | ۳۲۶ | ۲٫۹ | CanFdWire/CanWire |

**SPI با ۷٫۷ خط بر ارجاع، پرپوشش‌ترین است — و DMX با ۶۵٫۲ کم‌پوشش‌ترین.**
از کم‌پوشش‌ترین شروع شد.

## ۱. `DmxDecoder` — نگهبان مالکیت، مصرف‌شده ولی هرگز پذیرفته‌نشده

### نقص تأییدشده (اصلاح شد)

`DmxDecoder` این را دارد:

```csharp
if (result.CountsSample(byteValues[MaxSlots + 1][1]))
    result.AddCountedWarning("DMX: ", slotCount - MaxSlots, "... slot(s) beyond ...");
```

`CountsSample` از بازهٔ مالکیت R713 می‌خواند. ولی `RestrictCountsTo`
**هرگز صدا زده نمی‌شد**، پس بازه روی پیش‌فرض
`[long.MinValue, long.MaxValue)` می‌ماند و `CountsSample` **همیشه true**
برمی‌گرداند. نه دیکودر دیگر `UartBytes` این کار را می‌کند؛
L3-modbus ران را گفت.

### زنجیرهٔ رسیدن به کاربر

`LogicAnalyzerWindow.xaml.cs:7225` — ادغام پنجره‌ای واقعی:

```csharp
config.RestrictCountsTo(win.OwnedStart - win.Start, win.OwnedEnd - win.Start);
DecoderResult part = InvokeDecoder(...);
config.CountEverySample();     // restore
```

هر پنجره، هر دیکودر. DMX از این قرار مستثنا بود.

### اثر عددی

قاب ۵۱۵ اسلاتی، دو پنجرهٔ دیکود. هندسهٔ تست: `fs=1e6`،
`spb = 4` نمونه/بیت، هر بایت ۸N2 = ۴۴ نمونه.

| | پنجرهٔ چپ `[0,11508)` | پنجرهٔ راست `[11508,∞)` | مجموع ادغام |
|---|---:|---:|---:|
| ۵۱۳امین اسلات در نمونه | 22884 — **بیرون** | 22884 — **داخل** | |
| **قبل** (بازه پیش‌فرض، همه true) | ۳ | ۳ | **۶** ❌ |
| **بعد** (بازه پذیرفته) | ۰ | ۳ | **۳** ✅ |

**اصلاح:** یک خط، `result.RestrictCountsTo(config.CountedOwnedStart, config.CountedOwnedEnd)`
در ورودی `Decode`، همان‌جا که نُه دیکودر دیگر آن را دارند.

**تست:** `SelfTestCases.cs` درون بلوک موجود DMX. همان کپچر را دو بار
با دو بازهٔ نیمه دیکود می‌کند و می‌خواهد مجموع `CountedWarnings` برابر
۳ باشد، نه ۶. آینهٔ پایتون هندسهٔ عددی را تأیید کرد: قبل=۶، بعد=۳.

### چه چیزِ دیگری در DMX سنجیده شد و سالم بود

| ادعا | روش | نتیجه |
|---|---|---|
| پیشروی `j2` بایت بعدی را می‌بلعد | ۳٬۰۰۰ قاب تصادفی ۱..۱۲ اسلات | ۰ اختلاف |
| stop-bit-low اسلات را می‌سازد | ۵ موقعیت شکست | قطع دقیق در اسلات درست، بی‌ساخت |
| `SampleBit` از سرریز شیفت | بازهٔ `1.5..10.5` بیت با `spb≥2` | همیشه در قاب |
| BREAK/MAB با آستانهٔ زمانی | ۸۸/۸ µs روی `fs=1e6` | تشخیص درست |

## ۲. یافتهٔ ساختاری: `UartBytes` نگهبان را قرض می‌دهد، نه می‌گیرد

`UartBytes` یک `static class` است، نه `IDecoder`. `owner.CountsSample`
را از **نتیجهٔ فراخوان** می‌خواند، پس بازه‌ای را که دیکودرِ صداکننده
پذیرفته به ارث می‌برد. بررسی: LIN و Modbus هر دو `RestrictCountsTo`
دارند و هر دو `AddFrameDropWarning` را صدا می‌زنند. **درست است.**

## ۳. آنچه DMX ندارد و LIN/Modbus دارند

`DmxDecoder` `UartBytes.AddFrameDropWarning` را صدا **نمی‌زند**.
چون بایت را خودش با `SampleBit` می‌خواند و `UartBytes.Extract` را
به کار نمی‌برد، `UartFrameDrops` هم تولید نمی‌شود.

**حکم: عمدی، نه نقص.** DMX قاب را با `cut`/`failedSlot` می‌بندد و
همین‌ها را به سطر خط می‌دهد. `AddFrameDropWarning` برای مسیر
`Extract` است که DMX در آن نیست.

## خط پایین L3 (تا اینجا)

**نقص تأییدشده و اصلاح‌شده:** ۱ — نگهبان مالکیت DMX (شمارش دوباره در ادغام)
**تست اضافه‌شده:** ۱ (قبل از اصلاح می‌شکست)
**بازبینی‌شده و سالم:** DMX در ۴ ویژگی دیگر · `UartBytes` وراثت نگهبان

## قانون تازه

- **نگهبان را نصفه نپذیر.** اگر کدی `CountsSample` را می‌پرسد، باید
  `RestrictCountsTo` را هم صدا بزند؛ وگرنه نگهبان در عمل `true` ثابت
  است و خواندنش توهم امنیت است. یک جست‌وجوی مکانیکی این را پیدا کرد:
  `CountsSample>0 && RestrictCountsTo==0` روی همهٔ دیکودرها.
- **نام فایل، نام کلاس نیست** — دومین بار که همین درس هزینه داد.

---

## ۴. جاروی کامل لایهٔ هشدارهای شمارشی (۲۰ محل)

`CountedWarning` در ادغام پنجره‌ها **جمع** می‌شود، پس هر شمارشی باید به
نمونه‌ای لنگر بیندازد وگرنه دوبار شمرده می‌شود. تمام ۲۰ محل
`AddCountedWarning` در ۱۹ فایل دیکودر بازبینی شد و هر شمارش تا محل
افزایشش ردیابی شد:

| دیکودر | شمارش | لنگر `CountsSample` | حکم |
|---|---|---|---|
| DMX | `slotCount - MaxSlots` | **نداشت** | **اصلاح شد** |
| JTAG | `omittedGuides` | `edge` (×۲) | سالم |
| LIN | `badStopCount`, `badSync` | دارد | سالم |
| Manchester | `ownedSeams` | دارد | سالم |
| Modbus RTU | `badStopCount`, `badParityCount` | دارد | سالم |
| Modbus ASCII | `parityFailures` | دارد | سالم |
| Parallel | `omittedGuides` (×۲ محل) | `i` | سالم |
| SPI | `ownedSeams`, `_omitted`(×۲), `transactionsSeen`(×۲), `droppedPartialWords/Bits`, `samplingTransitions`, `omittedBitAnnotations`(×۴), `gapResumesWithoutCs`, `unframedWordsSuppressed`, `wordsOverBudget`, `unframedWords` | همه دارند | سالم |
| UartBytes | `drops.Count` | از `drops.Note` که خودش `owner.CountsSample` می‌پرسد | سالم |

**نتیجه: ۱۹ از ۲۰ سالم، ۱ معیوب (DMX) و اصلاح‌شده.**

## ۵. پنج فرضیهٔ من که غلط بودند — با دلیل

اینجا باید صریح باشم: **پنج بار در این واحد گمان کردم نقصی هست و
اندازه‌گیری گفت نه.** اینها ثبت می‌شوند تا نسل بعد دوباره دنبالشان
نرود.

| گمان | چرا غلط بود |
|---|---|
| پیشروی `j2` در DMX بایت بعد را می‌بلعد | ۳٬۰۰۰ قاب تصادفی: ۰ اختلاف. رانِ آخر هر بایت پیش از `endSample` تمام می‌شود |
| `SampleBit` از انتهای قاب می‌خواند | بازهٔ `1.5..10.5` بیت با `spb≥2` همیشه داخل قاب است |
| «قطعهٔ نشسته» در `I2cBytes` روی seam مثل پایان قاب رفتار نمی‌کند | رفتار روی seam **محافظه‌کارانه و درست** است: نمونه‌گیری از قطعهٔ بعد یعنی نمونه‌گیری از آن‌سوی گپ، که داده می‌سازد |
| `ParallelBusDecoder` شمارش بی‌لنگر دارد | `&& result.CountsSample(i)` در همان شرط چندخطی هست؛ اسکنر من فقط ۲۰۰ کاراکتر عقب را دید |
| `SpiDecoder:668` شمارش بی‌لنگر دارد | `result.CountsSample(transactionStartSample >= 0 ? ... : i - 1)` در خط قبل است |

## ۶. آنچه در SMBus سنجیده شد

| ادعا | روش | نتیجه |
|---|---|---|
| CRC-8 با چندجمله‌ای ۰x07 درست است | مقدار آزمون استاندارد CRC-8/SMBUS روی `"123456789"` | `0xF4` ✅ |
| PEC شامل بایت آدرس است | `Segment.Data[0] = address byte` و `message` همهٔ `Data`ها را جمع می‌کند | ✅ مطابق SMBus 2.0 §5.5 |
| PEC بدون payload (Quick Command) درست رد می‌شود | تحلیل حالت `payload == 0` | هیچ بایتی برای PEC نیست؛ نگهبان سازگار |
| Send/Receive Byte با PEC | `[addr][data][pec]` → `payload=2`، `pecByte=Data[2]`، `message=[addr,data]` | ✅ |
