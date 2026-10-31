# Chart Lab — مقایسهٔ طیف، STFT، پروتکل و 3D

## وضعیت جاری `R282.364`

**وضعیت جاری — پنج راند FFT/STFT، encoder/decoder و 3D در Lab، `R282.360` تا `R282.364`، ۲۰۲۶-۱۰-۳۱:** سورس `SpectrumAnalyzer` و `StftAnalyzer` محصول روی ورودی مصنوعی Hann/Rect و chirp به کار می‌رود؛ preview کامپایلر واقعی UART و decoder واقعی فقط روی شبیه‌سازی داخلی با bitهای دارای metadata صریح، خطای عمدی parity و seam مقایسه می‌شوند؛ 3D مستقلِ سقف‌دار همان STFT مصنوعی را نیز نشان می‌دهد. هیچ bit یا گروه گم‌شده از تقسیم span حدس زده نمی‌شود. pure **376/0**، fake-WPF **539/0**، guard **235/235**، integration و type-check metadata ثالث PASS؛ جهش‌های هدفمند پنج راند **67/67** در اجراهای جداگانه و regression انتخابی **75/75** در پنج اجرا؛ ۵۲۳ anchor یکتا صرفاً preflight هستند و اجرای کامل جهش فعلی ادعا نمی‌شود. static جامع روی snapshot پیش از ثبت اسناد **533/533**؛ `R162a` دارای **54/54** fixture و mirror عضو **28/28**. این‌ها build/اجرای Windows/WPF، دادهٔ برد، calibration، measurement، benchmark یا برابری SciChart نیستند. SciChart و acquisition محفوظ‌اند. کارت کوتاه فقط این مجموعه [`MANUAL_TESTS.md`](MANUAL_TESTS.md)، جزئیات و قیود [`CHART_LAB_SPECTRUM_PROTOCOL_3D_2026-10-31.md`](CHART_LAB_SPECTRUM_PROTOCOL_3D_2026-10-31.md)، ماتریس [`CHART_LAB_FEATURE_MATRIX_2026-10-31.md`](CHART_LAB_FEATURE_MATRIX_2026-10-31.md). اتصال دادهٔ واقعی با مالکیت/provenance و کیفیت gap، گزینه‌های FFT/STFT و protocolهای بیشتر، Editor/Scope/measurement/MSO، Windows/DPI و benchmark باقی‌اند. برای ادامهٔ مسیر آزمایشی، حدود **۶ تا ۱۲ راند دیگر** برآورد مشروط است، نه تضمین هم‌ارزی یا تعداد کل پروژه.

## وضعیت تاریخی `R282.359`

هفت راند قابلیت `.352` تا `.358` به‌علاوهٔ اصلاح قالب `.359` منتشر شده‌اند. fixtureها مستقل و مصنوعی‌اند: طیف و bars، راهنمای صریح encoder/decoder با gap، heatmap و برش ستون انتخابی، و wireframe سه‌بعدی با پیمایش و اسکرول. pure **311/0**، fake-WPF **500/0**، guard **206/206**، integration و metadata ثالث PASS؛ همهٔ **456/456** جهش در مجموع دو اجرای مجزا گرفتار شدند، نه یک CLI پیوسته. static جامع پیش از اصلاح guard برابر **531/532** بود؛ آزمون هدفمند guard پس از اصلاح پاس و اجرای جامع در آن مقطع معلق بود؛ نتیجهٔ تازه بالاست. build و اجرای Windows/WPF یا دادهٔ واقعی هنوز آزمایش نشده‌اند؛ کارت جاری [`MANUAL_TESTS.md`](MANUAL_TESTS.md). جدول بعدی وضعیت تاریخی آغاز `.352` را توصیف می‌کند، نه وضعیت نهایی.

## محدوده و شواهد

کاربر تست‌های آخر را به‌طور کلی «اوکی» گزارش کرد؛ جزئیات مراحل، log ویندوز، سنجهٔ سرعت یا نتیجهٔ برد همراه این گزارش نبود. این سند از سورس موجود و تست‌های نام‌برده صحبت می‌کند، نه پذیرش محصول. همهٔ نمونه‌های Lab مصنوعی و مستقل‌اند؛ اتصال محاسبات FFT/STFT و encoder/decoder محصول فقط برای fixtureهای مصنوعی انجام شده است. اتصال acquisition یا دادهٔ برد و هر نوع برابری با SciChart هنوز اثبات نشده است. چارت‌ها و مجوز SciChart و مسیرهای اصلی محصول حفظ می‌شوند.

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

## راند `R282.353` — شروع 3D مستقل و اسکرول

- یک کنترل جداگانهٔ `NativeMeshSurface` و مدل immutable به Lab افزوده شد. نمونهٔ ۳۷×۲۹، ارتفاع‌های نرمال‌شده و یک حفرهٔ NaN صریح دارد. Projection عمود، فقط همسایه‌های معتبر را وصل می‌کند؛ هیچ خطی از سلول ناموجود عبور نمی‌کند. سقف مدل ۶۴×۶۴ و حداکثر ۸۰۶۴ segment است؛ هندسه روی تغییر زاویه محاسبه و در redraw استفاده می‌شود، ولی زمان، حافظهٔ کل، GPU و برتری سرعت اندازه‌گیری نشده‌اند.
- `3D TEST ↓` پایین صفحه را نشان می‌دهد و خود صفحه نیز اسکرول عمودی دارد. Grid اصلی در محتوای با ارتفاع نامحدود، حداقل ارتفاع و حداقل ۲۲۰ DIP برای سطح اصلی دارد؛ حداقل ریشه با viewport افزایش می‌یابد و کنترل‌های wrapشده می‌توانند محتوا را بلندتر کنند. `3D rotate +` نمای wireframe را می‌چرخاند و `3D reset` بازمی‌گرداند. فعلاً دکمه‌ها هستند، drag سه‌بعدی و محور دادهٔ واقعی ساخته نشده‌اند.
- pure **272/0** با oracle مستقیم **۱۲۰۰** شبکه و بررسی gap/مرزها، fake-WPF **432/0**، جهش **12/12**، guard **175/175**، integration و type-check مراجع WPF ثالث PASS. fake-WPF رفتار اندازه‌گذاری یا اسکرول واقعی WPF را شبیه‌سازی نمی‌کند؛ اندازه، DPI، scroll و کارایی همچنان تست تعاملی Windows می‌خواهند.

## راند `R282.354` — bars طیف مصنوعی

`Spectrum bars: ON` حداکثر هر یک از ۴۸ بازهٔ نمایشی را از binهای واقعی fixture انتخاب می‌کند، بدون تغییر trace یا تحلیل. بازهٔ خالی خالی می‌ماند؛ interval هر NaN/Infinity یا `BreakBefore`، همهٔ bucketهای درگیر و یک bucket همسایه در هر طرف را محافظه‌کارانه mask می‌کند و ممکن است دادهٔ معتبر را پنهان کند. هنگام pan/zoom خلاصه بر اساس محدودهٔ جدید ساخته و در redraw همان view cache می‌شود؛ Y فقط برای رسم clip است. حالت قبلی LINE/POINTS بعد از خاموش‌کردن bars برمی‌گردد. اینها peak hold در زمان، FFT، تحلیل طیف یا اثبات سرعت نیستند.

pure **280/0** از جمله **۱۴۰۰** ورودی تصادفی با oracle جست‌وجوی مستقیم bucket، fake-WPF **445/0**، mutation **11/11**، guard **177/177**، integration و WPF metadata ثالث PASS؛ WPF واقعی و benchmark همچنان بازند.

## راند `R282.355` — heatmap شبیه STFT، بدون تحلیل

- بخش `STFT TEST ↓` بین سطح اصلی و نمونهٔ 3D قرار دارد. مدل immutable دارای edgeهای صریح زمان و فرکانس و مقادیر سلول است؛ سقف ۱۲۸×۶۴ سلول، واحد s و Hz و فرکانس نامنفی برای دادهٔ ورودی. fixture ‏۴۸×۳۲ و دو ستون NaN دارد. رنگ متفاوت gap و متن `UNKNOWN GAP` آن را از dB کم جدا می‌کند؛ سلول‌ها interpolate یا از STFT محاسبه نمی‌شوند.
- محور زمان پایین و فرکانس راست، دو palette و دو preset رنگ، کلیک برای بازه و مقدار **سلول مصنوعی اصلی**، pan با drag چپ، zoom مستقل X/Y با drag راست و Fit افزوده شد. zoom می‌تواند فضای خالی فراتر از domain، از جمله فرکانس منفی، نشان دهد ولی داده نمی‌سازد. selection به cell اصلی تعلق دارد و با navigation عوض نمی‌شود؛ مرز داخلی متعلق به cell بعدی و آخرین لبه متعلق به آخرین cell است. تغییر palette/range مقدار سلول را تغییر نمی‌دهد. spectrum slice متصل، window/hop/STFT واقعی، markerهای قابل drag و live باقی‌اند.
- pure **290/0** با oracle خطی **۲۰۰۰** lookup شبکهٔ غیریکنواخت و مرز دقیق، fake-WPF **459/0**، mutation **15/15**، guard **180/180**، integration و WPF metadata ثالث PASS. هیچ build یا اجرای واقعی Windows/WPF، layout/scroll/DPI یا benchmark انجام نشده است.


## راند `R282.356` — نمایش metadata صریح پروتکل

- `Protocol TEST` دو lane مصنوعی ENC/DEC، frame و bit با زمان‌های غیریکنواخت، group ID و markerهای جدا دارد؛ مقدار، دسته، زمان شروع/پایان و شناسهٔ گروه فقط ورودی صریح‌اند. هیچ تقسیم span به bit یا حدس عضویت گروه از روی هم‌پوشانی انجام نمی‌شود. `Protocol: ALL/ENC/DEC/OFF` فقط metadata نمایشی را فیلتر می‌کند؛ trace دست‌نخورده می‌ماند. سقف ۱۲۸ guide و ۱۶ lane است؛ متن، زمان و نوع ورودی اعتبارسنجی می‌شوند.
- راهنما به همان snapshot دیجیتال immutable و lane اصلی مقید است. اگر تمام interval با segmentهای متوالی finite و بدون `BreakBefore` پوشش نداشته باشد، کل guide محافظه‌کارانه پنهان می‌شود. marker دقیقاً روی یک نمونه در مجاورت seam/gap هم ممکن است پنهان شود؛ **دو guide این fixture حذف می‌شوند** و شمارش آشکار است. این policy ممکن است دادهٔ معتبر را پنهان کند و اثبات capture بی‌نقص نیست. در zoom مرز clip به‌عنوان مرز واقعی frame رسم نمی‌شود؛ با پنهان‌کردن lane یا تعویض snapshot راهنمای نامربوط نشان داده نمی‌شود.
- pure **297/0** با oracle خطی مستقل **۲۵۰۰** حالت زمان غیریکنواخت/NaN/seam و marker، fake-WPF **471/0**، جهش هدفمند **19/19**، guard **189/189**، integration و type-check metadata ثالث PASS. اتصال به `CompiledProtocolPlan`، decoder، دادهٔ واقعی، تطبیق همهٔ آپشن‌ها و نمایش دقیق روی Windows هنوز انجام نشده‌اند؛ fake-WPF/metadata نه build Windows‌اند نه اثبات کارایی.


## راند `R282.357` — تعامل نمای 3D مستقل

- `3D left: PAN` پیش‌فرض است و drag چپ هندسهٔ صفحه را در X/Y جابه‌جا می‌کند. با تغییر به `ROTATE` همان drag، yaw و pitch را تغییر می‌دهد؛ drag راست به سمت راست/بالا zoom یکنواخت را حول محل فشار زیاد و چپ/پایین کم می‌کند. دکمهٔ reset یا دوبارکلیک pose، pan و zoom را برمی‌گرداند؛ دکمهٔ mode انتخابی در reset باقی می‌ماند و بارگذاری mesh جدید به PAN برمی‌گردد.
- حالت دوربین محدود است: zoom برابر ۰٫۲۵ تا ۸، pitch برابر ۰ تا ۹۰ درجه، yaw با wrap و offset محدود؛ اعداد نامعتبر یا عملیات خارج از محدوده بدون انتشار حالت ناقص رد می‌شوند. pan/zoom هندسهٔ نرمال cache‌شده را به‌کار می‌برند و فقط rotation projection را می‌سازد؛ سقف mesh همان ۶۴×۶۴ است. دقت تعامل و سرعت واقعی Windows/GPU/DPI هنوز اندازه‌گیری نشده است.
- pure **306/0** و oracle مستقل **۵۰۰۰** zoom حول anchor، fake-WPF **486/0**، mutation هدفمند **20/20** و regression جهش 3D قبلی **12/12**، guard **194/194**، integration و type-check metadata ثالث PASS. این تست‌ها build یا اجرای WPF واقعی نیستند؛ 3D هنوز دادهٔ فیزیکی/محور واحددار، اتصال STFT و benchmark ندارد.


## راند `R282.358` — برش فرکانسی یک ستون مصنوعی

- با کلیک یک سلول در `STFT TEST ↓`، نمای مستقل `FREQUENCY SLICE` همهٔ خانه‌های همان ستون زمانی را با **edgeهای فرکانس صریح** به شکل بازه‌های رنگی نشان می‌دهد. مقدار هیچ خانه، مرکز فرکانس، interpolation، FFT، STFT یا میانگین زمانی جدیدی ساخته نمی‌شود. شمار finite و UNKNOWN متعلق به کل ستون است، نه فقط قسمت قابل مشاهده. سلول NaN یک بازهٔ صورتی تمام‌ارتفاع است؛ ستون‌های ۲۱ و ۲۲ نمونه همه نامعلوم‌اند، نه ۰ dB.
- محور فرکانس پایین و سطح سمت راست‌اند؛ مقدار bar به محدودهٔ dB قابل مشاهده clip می‌شود و ممکن است مقدار خارج از view پنهان یا محدود شود، نه اینکه دادهٔ اصلی تغییر کند. drag چپ در دو محور pan و drag راست zoom می‌کند؛ `Slice fit` محدودهٔ ۰–۲۴ kHz و −۱۱۰ تا ۰ dB پیش‌فرض fixture را برمی‌گرداند. تغییر ستون در همان map، view را حفظ و تغییر map/پاک‌شدن انتخاب، برش کهنه را پاک می‌کند.
- pure **311/0** با oracle مستقیم **۱۲۰۰** ستون نامنظم، fake-WPF **500/0**، mutation هدفمند **19/19** و regression heatmap قبلی **15/15**، guard **200/200**، integration و type-check metadata ثالث PASS. برش از fixture نمایشی است، نه ورودی/خروجی محصول، marker تحلیلی، پردازش STFT واقعی یا اثبات کارایی؛ build و اجرای واقعی Windows/WPF/DPI هنوز لازم‌اند.


## اصلاح `R282.359` — محافظ قالب منبع و آزمون پایانی

در بررسی پیش از regression جامع، guard عمومی `check_bom` نبودن UTF-8 BOM در هشت فایل Lab جدید/ویرایش‌شده را پیدا کرد؛ آزمون جهش جامع در حال اجرا پس از ده مورد عمداً متوقف شد و **نتیجهٔ آن اجرا پاس نیست**. هر هشت فایل دقیقاً با یک BOM اصلاح شدند، بدون تغییر محتوای C#؛ guard سریع یکپارچگی Lab اکنون BOM همهٔ فایل‌های موتور، نمونه، پنجره و `BuildInfo` را کنترل می‌کند و شش جهش missing/double/garbled/middle را می‌گیرد. `check_bom` پس از اصلاح صفر مسئله. اجرای بعدی پس از ۱۷۷ جهش عمداً متوقف شد چون preflight چهار anchor قدیمیِ باقی‌مانده را نامعتبر یافت؛ همان چهار مورد retarget شدند و هر یک جداگانه **1/1** با compile و assertion پاس شد. در ادامه ۲۷۹ جهش باقیمانده با خروج صفر و fingerprint ثابت اجرا شدند. از آنجا که پیش از توقف ۱۷۷ جهش نخست هریک با assertion گرفتار شده بود، مجموعهٔ **456/456** مورد در دو اجرا پوشش یافت؛ این یک CLI پیوسته نیست. مقایسهٔ AST ثابت کرد چهار مورد اصلاح‌شده فقط در بخش دوم‌اند، فهرست نام‌ها و ترتیب دو لاگ کامل و بدون تکرار است و fingerprint نسخهٔ قبل از اصلاح harness با ۸۵ ورودی بازسازی شد؛ fingerprint بخش دوم پیش و پس برابر بود. SHA256 لاگ prefix ‏`f15ad8bd74d3cdb48652b5498871935a4fa07fd9f48d19dad323c348beb066cc` و suffix ‏`1bf0ec6ff75b2ed30d88c3a22c87a683cd386577176087f59f841d357e8adde2` است. پس از آن pure **311/0**، fake-WPF **500/0**، guard **206/206**، integration و metadata ثالث مجدداً پاس شدند. لاگ‌ها و script audit در `~/sessionwork/spectral/` موقت‌اند. static جامع روی snapshot ثابت با exit یک **531/532** شد: تنها guard قدیمی R162a برای ۲۰۰ فراخوانی معتبر `Math.Floor/Ceiling` خطای کاذب داد. SHA256 لاگ `17cbff8c95a1feb31c4f2da38b10c24f9781cd649b92a5800a39512e5f378daf` و manifest پیش/پس برابر بود. معافیت محدود receiver چارچوب افزوده شد، نه معافیت کلی نام property؛ alias/shadow و receiver دیگر همچنان بررسی می‌شوند. ۲۵ fixture مثبت/منفی و guard واقعی هدفمند پاس شدند؛ این regex حل‌کنندهٔ کامل نام C# یا جایگزین کامپایل نیست و اجرای جامع در آن مقطع معلق بود؛ نتیجهٔ جدید در بازآزمایی پایانی پایین آمده است.


## راند `R282.360` — FFT محصول با ورودی مصنوعی

`FFT Hann TEST` و `FFT Rect TEST` سیگنال مصنوعی دوتنی ۱۰۲۴نمونه‌ای با نرخ ۴۸ kS/s را به `SpectrumAnalyzer` واقعی Core می‌دهند و همان فرکانس و dB هر ۵۱۳ bin را در snapshot مستقل و کپی‌شده نشان می‌دهند. دادهٔ برد، acquisition، کالیبراسیون و measurement نیست؛ موتور رسم هنوز به Core یا SciChart وابسته نیست. گزینهٔ پنجره واقعاً محاسبه را عوض می‌کند. هر نمونهٔ نامتناهی، همهٔ binها را UNKNOWN می‌کند تا floor موتور به‌جای دادهٔ خراب، سکوت وانمود نکند؛ سطح نامتناهی منفرد نیز NaN می‌شود. ورودی با count یا grid نامعتبر و حجم بیش از ۸۱۹۲ bin رد می‌شود؛ حین کپی caller نباید نتیجه را تغییر دهد.

آزمون منطق **323/0** شامل DFT مستقیم برای ۶۵ bin در هر پنجره، fake-WPF **508/0**، جهش هدفمند **10/10**، guard **212/212**، integration و type-check metadata ثالث پاس شدند؛ build و اجرای واقعی Windows/WPF، ورودی واقعی و benchmark تأیید نشده‌اند.


## راند `R282.361` — STFT محصول روی نمونهٔ مصنوعی

در پایین Lab، `STFT Hann CALC` و `STFT gap CALC`، chirp مصنوعی را با `StftAnalyzer` محصول و Hann ‏N=64، hop=32، ‏48 kS/s محاسبه می‌کنند. ۴۸ frame و ۳۳ bin بدون pooling یا میانگین کپی می‌شوند؛ دو frame شامل نمونهٔ نامتناهی عمداً UNKNOWN هستند. offset زمانی دقیق `FrameStartSeconds` محصول حفظ شده است. باندهای فرکانسی حول مرکز bin و در DC/Nyquist بریده‌اند؛ **این انتخاب مالکیت سلول با floor در `StftAnalyzer.CellDb` محصول یکسان نیست** و در UI اعلام می‌شود؛ هیچ فرکانس بالاتر از Nyquist نمایش داده نمی‌شود. عدم مکان‌یابی `InvalidAmplitudeCells` کل map را محافظه‌کارانه UNKNOWN می‌کند. `STFT cells TEST` fixture قدیمیِ غیرمحاسبه‌شده را با برچسب درست بازمی‌گرداند و تعویض map، slice کهنه را پاک می‌کند.

آزمون منطق **337/0**، ۱۶۰ مورد ابعاد/گام متفاوت، fake-WPF **516/0**، جهش هدفمند **14/14**، guard **217/217**، integration و metadata ثالث پاس؛ یک anchor از آزمون FFT سابق به متن یکتا retarget و مجدداً **1/1** گرفتار شد. اجرای Windows/WPF، اتصال واقعی، هم‌ارزی readout محصول و سنجش سرعت هنوز بازند.

### R282.362 — product encoder preview metadata in Lab

- `UART ENC TEST` and `UART parity TEST` compile a tiny synthetic `0x45 0xA5` single-shot UART plan using `ProtocolEncoderEngine.Compile` (8N1 or 8E1). They do **not** transmit or acquire. The trace is a copy of `PreviewWords` at `Clock.Fout`; the final endpoint extends the last tick only. Product preview may compress some long idle spans, so this is not a general hardware-output timing guarantee.
- Command, cycle and bit coordinates are copied from `CommandSpans`, `CycleSpans`, and `BitCells`; command/cycle group identity uses the explicit `CommandIndex`, but bit `GroupId=0` because bit metadata has no command index. Distinct cycle bands keep byte labels separate from command labels; parity values are taken from metadata. Invalid roles, unsupported plans, ticks, identity and excess guides fail closed.
- Actual Core source + native logic, Linux/Roslyn: **353/0**; fake-WPF: **523/0**; WPF metadata and integration PASS; guards **223/223**; targeted mutation **14/14**. These are not a Windows/WPF render, a board test, or evidence of output/capture fidelity. Decoder and synthetic STFT-to-3D remain next.

### R282.363 — synthetic encoder/decoder comparison

- `UART DEC TEST`, `UART DEC parity ERR`, and `UART DEC gap TEST` run the **product UART decoder** on an eight-times oversampled, explicitly simulated 8E1 encoder preview. ENC preview and RX simulation are separately labelled lanes: no device input or transmission. The error fixture flips only the first explicitly supplied parity cell. The gap fixture supplies a seam to both the product decoder and the RX trace.
- Decoder word/bit spans and labels are copied from its own annotations, with lane 0 explicitly mapped to display lane 1; no bit groups are invented. The parity marker is **derived** from the decoder's error row at its supplied start, not claimed as a native decoder marker. Decoder rows and discontinuity warnings remain visible; the gap fixture reports no decoded rows rather than inventing them. Explicit guides crossing the seam are suppressed.
- Core + native source on Linux/Roslyn: **366/0**; fake-WPF: **532/0**; WPF metadata and integration PASS; guards **228/228**; targeted mutation **14/14**. No Windows rendering, hardware capture/output, general protocol coverage or performance claim.

### R282.364 — computed synthetic STFT on the independent 3D wireframe

- `3D STFT CALC` and `3D STFT gap` independently calculate the same bounded synthetic chirp with the real product Hann STFT (N=64, hop=32, 48 kS/s). Each frame/bin intersection becomes one mesh vertex (48 columns × 33 rows); there is no pooling. The wireframe remains CPU/index-grid and is not coupled to 2D selection. `3D heights TEST` restores the earlier made-up height grid.
- X vertices are product **frame-cell starts** in seconds, Y vertices are DC-to-Nyquist bin centres in Hz; Z is relative dB **clipped to −110..0 then normalized −1..1 for display**, not a calibrated voltage or quantitative 3D readout. Counts disclose clipping and unknown vertices. The poisoned synthetic sample makes 66 unknown vertices in two frames; all incident edges are omitted, so the gap is never bridged. Quality counts without cell identity conservatively mask the entire surface. A grid exceeding 64×64 is refused, not silently pooled.
- Core + native source on Linux/Roslyn: **376/0**, including **180** randomized bounded STFT mesh cases; fake-WPF **539/0**; WPF metadata and integration PASS; guards **233/233**; targeted mutation **15/15**. A previously existing STFT mutation was retargeted to a unique anchor and caught **1/1**. Neither Windows/WPF, real data, GPU, nor a performance comparison was tested.


### بازآزمایی پایانی و guardهای استاتیک `R282.364`

پس از پنج راند، خروجی روی snapshot واقعی: pure **376/0**، fake-WPF **539/0**، integration و metadata ثالث PASS، guard **235/235**. جهش‌های هدفمند FFT/STFT/encoder/decoder/mesh به‌ترتیب **10/10، 14/14، 14/14، 14/14، 15/15** در اجراهای جدا، mutant قدیمی retargetشده **1/1** و preflight یکتایی **523** anchor بود. پس از اصلاح declaration حدود، regression انتخابی `protocol 356`, `mesh 353`, `mesh 357`, `fft 360`, `stft 361` به‌ترتیب **19/19، 12/12، 20/20، 10/10، 14/14** پاس شد؛ fingerprint پیش/پس همان manifest جامع و SHA-256 لاگ `3ac4280d05ff8d612938835ce7aa1b2739c7b1715b484df9e414d029722f7183` بود. این preflight جای اجرای کامل ۵۲۳ جهش را نمی‌گیرد؛ اجرای جامع جدید mutation ادعا نشده است.

محافظ R162a اکنون receiver را محدود بررسی می‌کند، interpolation اجرایی را از literal/comment تفکیک و shadow در partial هم‌نام با namespace/type را محافظه‌کارانه جمع می‌کند؛ `global::System.Math` صریح معاف است. fixture هدفمند **54/54** و guard واقعی صفر تشخیص بود. این lexer، تحلیل معنایی کامل C# یا raw stringهای C# 11 را پیاده نمی‌کند. ابتدا اجرای static بدون `PYTHONPATH` به ۴ FAIL وابستگی رسید و پس از ۱۹۹ PASS متوقف شد؛ اجرای بعد با dependencyها پس از **448 PASS / 3 FAIL** متوقف شد: mirror عضو، declaration چندمتغیرهٔ `MaxRows` را نمی‌دید. دو ثابت `MaxColumns` و `MaxRows` بدون تغییر مقدار جدا شدند، برای هر دو guard مستقل افزوده شد و mirror واقعی **28/28** پاس شد. محدودیت کلی parser declarationهای چندمتغیره باقی است؛ این رفع، بازنویسی parser یا مجوز نادیده‌گرفتن memberها نیست. هر دو اجرای ناقص پاس نیستند.

بازآزمایی جامع با `PYTHONPATH=$HOME/.cache/ocsfft-pydeps`, `OPENBLAS_NUM_THREADS=1`, `OMP_NUM_THREADS=1` و NumPy **1.24.4** / SciPy **1.10.1**، خروج صفر و **533 PASS / 0 FAIL** و `RESULT: all 533 checks passed` داشت. manifest شامل **2402** مسیر پیش/پس یکسان، SHA-256 `e4077833eb75076169f81221acc1a0f15761ab16a2db793689bc534d40b1c564`؛ SHA-256 لاگ `b2fc32f24e542a220e3580656e5f7d7388d8cdc90119d26129dd4232901a4bad`. snapshot پیش از ثبت همین نتایج در اسناد است؛ لاگ و ابزار scratch خارج Git و موقتی‌اند. Windows/WPF، برد، کالیبراسیون و عملکرد واقعی همچنان ارزیابی نشده‌اند.
