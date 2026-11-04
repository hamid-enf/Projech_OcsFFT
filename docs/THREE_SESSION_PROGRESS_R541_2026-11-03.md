<div dir="rtl" align="right">

# پیشرفت سه سشن — R282.541، ۳ نوامبر ۲۰۲۶

## سشن ۲: sideband ای که بی‌صدا склад می‌شد

‏AM و DSB-SC یک sideband در `fc ± fm` می‌گذارند. اگر `fc + fm` به Nyquist برسد یا از آن بگذرد، آن خط در بازسازی DAC **برمی‌گردد داخل باند** (هیچ فیلتر anti-alias در این مدل نیست) و موجی که بیرون می‌آید دیگر موجی نیست که پنل توصیف می‌کند. تا امروز `SignalRecipe.Validate()` فقط `fc < Nyquist` را می‌سنجید و این حالت را **بی‌صدا قبول** می‌کرد.

‏R541 این درِ بی‌صدا را می‌بندد: برای AM/DSB-SC با **یک** تون ساده، اگر `carrier + fm ≥ Nyquist` باشد، recipe با پیام صریح رد می‌شود:

```text
The upper sideband (5500 Hz = carrier + modulator) reaches Nyquist (5000 Hz)
and would alias; lower the carrier or the modulation frequency.
```

قاعده عمداً محدود است: مدولاتور تک‌تون ساده لازم است (بدون نویز، لایه، channel B). دو تون، جدول، نویز یا مدولاتور نامعلوم → **سکوت**، چون fm معلوم نیست و حدس زدن ممنوع. مرز دقیقاً Nyquist است (`>=`): خودِ لبه هم склад می‌شود.

## شاهد طراحی‌شده (و وضعیتش)

دو تست به `SignalModulationProbe` اضافه شد:

1. **قاعده:** `fc=1500, fm=1000` پذیرفته؛ `fc=4500, fm=1000` رد با پیام حاوی `sideband` و `Nyquist`؛ `fc=4000, fm=1000` (دقیقاً Nyquist) رد؛ همان حالت برای DSB-SC؛ مدولاتور دو-تون رد **نمی‌شود**.
2. **فیزیک:** موج با `ModulatedSignal.Am` مستقیم ساخته می‌شود (`fc=3000, fm=2500, fs=10000, A=2, d=0.5`) و با Goertzel سنجیده می‌شود: حامل `2.0` در ۳ kHz، sideband پایین `0.5` در ۵۰۰ Hz، **تصویر склад‌شده `0.5` در ۴۵۰۰ Hz**، و ۵۵۰۰ Hz تمیز (`<0.02`). یعنی ردکردن، تشریفاتی نیست.

سه جهش هم ثبت شد: حذف رد، بازکردن مرز (`>` به‌جای `>=`)، و نادیده‌گرفتن fm (`CarrierHz` به‌جای `CarrierHz + fm`).

> **هشدار صادقانه:** این راند **کامپایل و اجرا نشد**. سندباکسِ این سشن هیچ کامپایلر C# ندارد (dotnet/csc/mono حذف شده‌اند و میزبان‌های دانلود SDK بسته‌اند). تنها بررسی‌های متنی اجرا شد: **BOM: ۵۱۶ فایل، ۰ مشکل** و **توازن آکولاد: پاک**. بقیهٔ شاهد باید با build مالک تأیید شود. تا آن لحظه هیچ ادعای سبزی برای R541 وجود ندارد.

## دستور تأیید (روی ماشینی که csc دارد)

```sh
T="$HOME/.cache/ocsfft-lab-tools"
export LD_LIBRARY_PATH="$T/openssl/lib" DOTNET_SYSTEM_GLOBALIZATION_INVARIANT=1
D="$T/sdk/dotnet"; C="$T/sdk/sdk/3.1.102/Roslyn/bincore/csc.dll"
RT="$T/sdk/shared/Microsoft.NETCore.App/3.1.2"
O="$HOME/sessionwork/r541"
python3 tools/net472_compile_probe.py --dotnet "$D" --csc "$C" --refs "$T/refs/v4.7.2" --out "$O/core"
python3 tools/SignalModulationProbe/run_linux.py --dotnet "$D" --csc "$C" --runtime-dir "$RT" \
    --core-dir "$O/core" --out "$O/mod"
```

انتظار: خط `MODULATION PARAMETER PROBE: … 0 failed`، و در خط‌های oracle:

```text
carrier 2.000 lower 0.500 image@4500 0.500 @5500 0.0xx
```

اگر build ایراد داد، همان خطا را برگردانید تا در همان راند اصلاح شود.

## ریسک آگاهانه

این قاعده آخرین مرحلهٔ اعتبارسنجی پیش از تولید است؛ هر recipe ای که تا امروز با fm بالا ساخته می‌شد و **بی‌صدا alias** می‌کرد، اکنون پیام می‌گیرد. اگر جایی از برنامه یا تست‌ها به چنین ترکیبی تکیه کرده باشد، در battery ظاهر می‌شود و باید یا fm پایین بیاید یا آن مورد جدا بررسی شود.

## شمار ردیف‌ها

شمار همان **۳۲ انجام‌شده / ۹۷ باز / ۳۳ در صف** است. این یافته ردیف تازه‌ای است (`SL-32`) ولی تا **تأیید build** بسته اعلام نمی‌شود؛ آن‌وقت `۳۳/۹۶/۳۳` خواهد شد.

</div>
