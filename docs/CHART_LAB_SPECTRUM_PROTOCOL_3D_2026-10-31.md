# Chart Lab — مقایسهٔ طیف، STFT، پروتکل و 3D

## محدوده و شواهد

کاربر تست‌های آخر را به‌طور کلی «اوکی» گزارش کرد؛ جزئیات مراحل، log ویندوز، سنجهٔ سرعت یا نتیجهٔ برد همراه این گزارش نبود. این سند از سورس موجود و تست‌های نام‌برده صحبت می‌کند، نه پذیرش محصول. همهٔ نمونه‌های Lab مصنوعی و مستقل‌اند؛ اتصال به موتور FFT/STFT، خروجی encoder، decoder، acquisition یا دادهٔ برد و هر نوع برابری با SciChart هنوز اثبات نشده است. چارت‌ها و مجوز SciChart و مسیرهای اصلی محصول حفظ می‌شوند.

| موضوع | آنچه در سورس محصول دیده شد | وضعیت Lab در `R282.352` و فاصله |
|---|---|---|
| FFT / Spectrum | `FftAnalyzerWindow.xaml{,.cs}` و `SimpleLineChart`؛ محور فرکانس/سطح، Trace، Bars، Bars + peak hold و Harmonic comb، cursorهای A/B با Δf، markerهای کاربر و peak، Y دستی/hold، و گزینه‌های جداگانهٔ تحلیل از جمله window و preprocess. | `Spectrum TEST` تنها ۲۴۱ نقطهٔ ساختگی ۰ تا ۲۴kHz با مقدار dB فرضی می‌کشد. واحد محور Hz/kHz/MHz/GHz و A/B نمایشی درست‌اند. FFT، استخراج peak، حالت bars/hold/comb، markerهای تولیدی، تحلیل یا پیوند دادهٔ واقعی هنوز وجود ندارند. |
| STFT | `SpectrogramWindow.xaml{,.cs}` و `SimpleHeatmapChart`؛ heatmap زمان–فرکانس، palette و floor/ceiling، marker متحرک و readout، spectrum slice وابسته به بازه و live؛ پارامترهای window/hop مربوط به تحلیل‌اند. | هنوز heatmap یا اتصال STFT در Lab ساخته نشده است. heatmap ساختگی آینده نباید محاسبهٔ STFT یا live معرفی شود. |
| Encoder / Digital Output | `ProtocolEncoderEngine.CompiledProtocolPlan` فهرست‌های صریح `BitCells`, `CycleSpans`, `CommandSpans` و `Clock.Fout` دارد. `DigitalLaneChart` با `tick / Fout` راهنماها را بر اساس همان metadata نشان می‌دهد؛ قابلیت‌های خط و داده از نوع protocol تبعیت می‌کنند. | پله‌ها، ۱۶ lane و گروه مصنوعی موجودند، ولی overlay پروتکل یا اتصال به plan محصول ساخته نشده است. تقسیم یکنواخت یک span برای حدس bit ممنوع است. |
| Decoder / Digital Input | `IDecoder.cs`، `DecoderAnnotation`، `Annotations` و `BitAnnotations` جدا و `DecoderBandPolicy` با محدودسازی تراکم و حفاظت gap دارند. | هنوز annotation داده، دسته‌بندی فریم/بیت، marker دیکودر و اتصال capture واقعی ساخته نشده‌اند. اطلاعات نا‌موجود یا فاصله‌های gap نباید جعل شوند. |
| 3D مستقل | منبع معادل در کنترل بومی کنونی وجود ندارد؛ از برد یا SciChart مستقل خواهد بود. | هنوز ساخته نشده؛ نمونهٔ کوچک، سقف‌دار و قابل اسکرول برنامه‌ریزی شده است. سقف داده شرط حافظه/کار bounded است، نه benchmark یا اثبات سریع‌تر بودن. |

در Scope، Signal Lab و Wave Editor نیز آنچه در Lab دیده می‌شود fixture مستقل است؛ پیوند با داده‌ها، کنترل‌ها، واحدها و تحلیل واقعی محصول جداگانه باقی است. جزئیات قبلی در `CHART_LAB_FEATURE_MATRIX_2026-10-31.md` و اسناد اختصاصی XY/Editor/Persistence آمده‌اند.

## راند `R282.352` — محور فرکانس و نمونهٔ مصنوعی

- `NativeFrequencyTicks` واحد را بر اساس مقدار مطلق فرکانس انتخاب می‌کند تا zoom کم‌عرض پیرامون حامل بالا ناگهان به Hz برنگردد؛ در صورت خطر دقت، label دقیق Hz به‌کار می‌رود. مختصات واقعی همیشه Hz باقی می‌مانند. مانند محور زمان، labelهای متراکم حذف می‌شوند نه اینکه مقدارشان جعل شود.
- `SetSpectrum` فقط binهای آنالوگ با فرکانس اولیهٔ نامنفی می‌پذیرد؛ قبل از انتشار حالت، projection می‌سازد و ورودی نامعتبر view قبلی را نگه می‌دارد. نمای جدید Hz و عنوان Y برابر `Level (dB)` دارد. pointer و cursor فقط مختصات‌اند؛ Δf اندازه‌گیری یا FFT نیست. Pan/zoom می‌تواند فضای خالی شامل فرکانس منفی نشان دهد؛ داده‌ای در آن ساخته نمی‌شود.
- با تغییر رکورد، حالت فرکانسی و cache حاشیه reset می‌شوند؛ axis راست/چپ و gutter موجود استفاده می‌شوند. تست خودکار: pure **260/0** شامل ۲۰۰۰ محدودهٔ مستقل برای دقت و ترتیب label، fake-WPF **419/0**، جهش هدفمند **9/9**، guard **172/172**، integration و type-check مراجع WPF ثالث PASS. اینها WPF واقعی، build ویندوز، برد یا benchmark نیستند. دو mutant نامعتبر/نامطمئن هنگام توسعه اصلاح و بعد مجدداً اجرا شدند.
