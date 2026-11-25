<div dir="rtl" align="right">

# ادامهٔ موازی Logic بومی و SPI — R282.485، ۲۰۲۶-۱۱-۰۲

این سند مکمل [مرجع سه سشن و وضعیت هر شناسه](DEBUGS_V011_REFERENCE_2026-11-02.md) و [گزارش ADC](ADC_START_PACKING_2026-11-02.md) است. داده‌ها و کنترل‌های این سند synthetic هستند؛ هیچ نتیجه‌ای اجرای Windows/WPF، کیفیت الکتریکی، ظرفیت برد یا zero-loss نیست.

## پیش‌نمایش بومی مستقل LA

دکمهٔ `Native snapshot` در Logic Analyzer یک پنجرهٔ جدا از **رکورد فیلترشدهٔ فعلی و بازهٔ زمانی دیده‌شده** می‌سازد. SciChart، acquisition، decoder، raw، فایل و rollback جایگزین یا حذف نشده‌اند. فقط خطوطی که هم مجاز و هم در چارت اصلی نمایان‌اند وارد snapshot می‌شوند؛ برای این برد Port H و خطوط فیزیکی متصل، نه Port D یا پایه‌های بدون اتصال. مدل عمومی همچنان تا ۱۶ خط پشتیبانی می‌کند.

- زمان هر نمونه دقیقاً از index واقعی رکورد و نرخ همان capture ساخته می‌شود؛ label صریحاً می‌گوید زمان پس از gap فقط جایگاه نمونه‌های باقی‌مانده است، نه مدت مفقود معلوم یا دقت timing فیزیکی.
- `SegmentStarts` صریح حتی وقتی تهی باشد بر `SegmentLength`/`SegmentOffset` اولویت دارد؛ مرز burst واقعی اتصال خط و edge بین دو بخش نمی‌سازد. داده و metadata در سند بومی کپی می‌شوند.
- اگر نما بیش از 8192 نمونه دارد، پیام درخواست zoom می‌دهد و crop پنهانی انجام نمی‌شود. در حالت Live از نمایش capture قبلی به‌جای جریان جاری خودداری می‌شود. پنجره owner دارد و کنترل‌ها/gesture موجود موتور بومی را استفاده می‌کند؛ پذیرش رفتار فیزیکی drag، zoom، border، واحد و ظاهر هنوز به WPF واقعی نیاز دارد.
- آزمون snapshot نهایی native خالص **659/0**، fake-WPF برابر **1147/0** و mutation هدفمند **10/10** بود؛ type-check با metadata شخص ثالث نیز پاس شد؛ guard پیوند source، اتصال XAML و دو محافظ code-behind برابر **3/3** با کنترل منفی است، نه build واقعی SDK/Windows. در تست خالص، **۴۰۰** slice با oracle مستقل `LogicFilter.BuildSeamIndexArray`، laneهای پراکنده و داده/زمان دقیق؛ چهار mode SPI در **20 MS/s مصنوعی** با decoder محصول، لبه‌های مشاهده‌شده و seam مقایسه شدند. یک seam عمداً نباید word یا edge بسازد. تست fake-WPF و mutation حدود Live، ownership، mask، زمان و سقف نمونه را نیز می‌پوشانند. این نرخِ نمونهٔ یک بردار ورودی است، نه سرعت اثبات‌شدهٔ LA.

## راهنمای نرخ SPI معمولی و پرسرعت

اگر دست‌کم چهار دورهٔ کامل clock **مشاهده** شود و کوتاه‌ترین دوره کمتر از هشت نمونه داشته باشد، هشدار قبلی اکنون نرخ پیشنهادی حسابی `capture Fs × 8 / observed samples-per-clock` را نیز می‌دهد. مثال مصنوعی: در `20 MS/s` و ۴ نمونه بر clock مشاهده‌شده، هدف عددی `40 MS/s` است. این پیشنهاد ممکن است از سقف board بیشتر باشد؛ glitch، alias یا edge مشاهده‌نشده را تصحیح نمی‌کند و نه دقت زمان و نه صحت داده را تضمین می‌کند. دوره‌ای از دو سوی seam محاسبه نمی‌شود و کمتر از چهار دوره برای نتیجه کافی نیست. گزینه‌ها و guideهای word/bit همچنان فقط از clock و دادهٔ مشاهده‌شده‌اند؛ تقسیم حدسی span انجام نمی‌شود.

آزمون SPI روی Core تازه **59/0** و شش mutation قابل‌کامپایل **6/6** بود؛ همه مصنوعی‌اند. SPI معمولی و پرسرعت همچنان باز هستند: decoder افزایشی برای کل جریان، CS واقعی و تغییر نرخ، decoder/continuation و wire/capability firmware، RLE و فشار صف، سنجش CPU/DMA و throughput، مقایسهٔ clock/data فیزیکی و بازه‌های gap. `la_rle_discard_queue` در مسیر overrun firmware هنوز موجود است؛ پیام یا telemetry اثبات retention نیست. برای برد بدون سیگنال خارجی، سخت‌افزار یا سیگنال اضافی فرض نشود.

## بازسازی

پیش‌نیازها و منبع/محدودیت referenceها در [playbook](AGENT_BUILD_AND_TEST_PLAYBOOK_2026-10-30.md) هستند. `T` همان پوشهٔ ابزار لینوکس است. خروجی‌ها باید پوشه‌های تازه بیرون checkout باشند؛ `core` باید از همین سورس تازه کامپایل شود:

```sh
T="$HOME/.cache/ocsfft-lab-tools"
export LD_LIBRARY_PATH="$T/openssl/lib" DOTNET_SYSTEM_GLOBALIZATION_INVARIANT=1
python3 tools/net472_compile_probe.py --dotnet "$T/sdk/dotnet" \
  --csc "$T/sdk/sdk/3.1.102/Roslyn/bincore/csc.dll" --refs "$T/refs/v4.7.2" \
  --out "$HOME/sessionwork/r485-fresh-core"
python3 tools/SpiAuditProbe/run_linux.py --dotnet "$T/sdk/dotnet" \
  --csc "$T/sdk/sdk/3.1.102/Roslyn/bincore/csc.dll" \
  --runtime-dir "$T/sdk/shared/Microsoft.NETCore.App/3.1.2" \
  --core-dir "$HOME/sessionwork/r485-fresh-core" --out "$HOME/sessionwork/r485-spi"
python3 tools/SpiAuditProbe/run_rate_mutations.py --dotnet "$T/sdk/dotnet" \
  --csc "$T/sdk/sdk/3.1.102/Roslyn/bincore/csc.dll" \
  --runtime-dir "$T/sdk/shared/Microsoft.NETCore.App/3.1.2" \
  --core-dir "$HOME/sessionwork/r485-fresh-core" --out "$HOME/sessionwork/r485-spi-mutants"
python3 tools/NativeChartProbe/run_linux.py --dotnet "$T/sdk/dotnet" \
  --csc "$T/sdk/sdk/3.1.102/Roslyn/bincore/csc.dll" \
  --runtime-dir "$T/sdk/shared/Microsoft.NETCore.App/3.1.2" --out "$HOME/sessionwork/r485-native"
python3 tools/NativeChartProbe/run_linux.py --dotnet "$T/sdk/dotnet" \
  --csc "$T/sdk/sdk/3.1.102/Roslyn/bincore/csc.dll" \
  --runtime-dir "$T/sdk/shared/Microsoft.NETCore.App/3.1.2" --out "$HOME/sessionwork/r485-native-fake" --wpf-stubs
python3 tools/NativeChartProbe/mutation_probe.py --dotnet "$T/sdk/dotnet" \
  --csc "$T/sdk/sdk/3.1.102/Roslyn/bincore/csc.dll" \
  --runtime-dir "$T/sdk/shared/Microsoft.NETCore.App/3.1.2" \
  --out "$HOME/sessionwork/r485-native-mutants" --contains 'logic slice 485'
```

mutation فقط وقتی شمرده می‌شود که Core/پنجرهٔ جهش‌یافته واقعاً compile شود و assertion نام‌دار مرتبط شکست بخورد؛ شکست ابزار/کامپایل catch نیست. type-check با metadata شخص ثالث نیز build، markup compilation یا render واقعی WPF نیست. وضعیت نهایی هر اجرا و fingerprint در [handoff](NEXT_AGENT_HANDOFF_2026-10-27.md) و log آن snapshot ثبت شود، نه از مقدار قدیمی استنباط.

</div>
