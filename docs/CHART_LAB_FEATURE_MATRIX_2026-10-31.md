# Chart Lab — ماتریس قابلیت‌ها، gesture و نمایش، `R282.405`

## R282.433 — MSO aligned analog، preview موازی

دکمهٔ اختیاری MSO از viewport آنالوگ aligned حداکثر 8192 نمونه را روی مختصات اصلی `index/fs` کپی می‌کند؛ multi-burst نامطمئن و پنجرهٔ بزرگ‌تر رد می‌شوند و احتمال interpolation، timing/continuity نامعلوم و نبود digital/math/auto-refresh آشکارند. دادهٔ خام ADC، measurement، SciChart و pipeline اصلی جایگزین نشده‌اند. pure **633/0**، fake **1108/0**، guard **558/558** و mutation **7/7**؛ Windows/WPF/DPI، benchmark و هم‌ارزی واقعی بازند. قرارداد و محدودیت‌ها [`ACQUISITION_DIGITAL_2D_R433_2026-11-01.md`](ACQUISITION_DIGITAL_2D_R433_2026-11-01.md).

## R282.432 — وضعیت پیشین 2D موازی

`NativeTimeSnapshot` از ۱ تا ۴ سری هم‌طول و ۲–۸۱۹۲ نمونهٔ اصلی یک کپی مستقل با `i/fs` و gap صریح می‌سازد. Signal Lab فقط snapshot آخرین preview موفق recipe در YT را می‌دهد، نه پخش، دادهٔ capture یا متن ویرایش‌نشدهٔ جدید. Arb از کانال فعال جدول خام و نرخ ذخیره‌شده را کپی می‌کند: پیش از scale/offset/invert/range fit، نه خروجی DAC؛ جداول خارج سقف بدون truncation رد می‌شوند. پنجره نمایش است، بدون auto-refresh، measurement، acquisition یا write-back. Y مشترک و واحد source است؛ سمت Y، gutter، border، grid، palette، line/points، pan چپ و zoom راست در Lab هستند. SciChart، خروجی و دادهٔ اصلی باقی‌اند؛ برابری Scope/MSO/Editor/Digital، live، Windows/DPI و benchmark بازند. راندها و تست‌ها [`CHART_LAB_PROGRESS_2026-11-01.md`](CHART_LAB_PROGRESS_2026-11-01.md). توسعهٔ 3D/رباتیک متوقف است؛ شرح‌های پایین تاریخی‌اند.



## جایگاه و منبع

کاربر کارت `R282.334` را به‌طور کلی «همه تست‌ها اکی» گزارش کرد؛ جزئیات اجرا، لاگ، benchmark، سنجش برد و sync از آن نتیجه گرفته نمی‌شود. سپس خواست قابلیت چارت‌های Oscilloscope، Signal Lab، Editor، Digital Output و Digital Input از سورس بررسی و به‌تدریج در موتور بومی پیاده شوند. این سند موجودی یک snapshot از کد است، نه ادعای برابری یا پذیرش چارت‌های تولیدی. **در snapshot تاریخی این ماتریس فقط Lab و دادهٔ مصنوعی تغییر کرده بودند؛ پایلوت‌های اختیاری جدید در بند جاری بالا آمده‌اند. SciChart، مجوز، چارت‌های اصلی و acquisition حذف یا جایگزین نشده‌اند.**

منابع خوانده‌شده: `OcsFFT.App/Views/{OscilloscopeWindow,SignalLabWindow,ArbWaveEditorWindow,DigitalScopeWindow,PatternOutWindow,LogicAnalyzerWindow}.xaml{,.cs}`، کنترل‌های `OcsFFT.Charting/Views/{SimpleLineChart,DigitalLaneChart,ZoomToolbar}.xaml{,.cs}` و `OcsFFT.Charting.Native`. `DigitalScopeWindow` همان پنجرهٔ Digital Output با پیش‌نمایش PWM است؛ `PatternOutWindow` خروجی جدول/الگو را نیز پوشش می‌دهد. شمارهٔ خطوط ممکن است در آینده تغییر کند؛ نام کلاس، کنترل و handler معیار جست‌وجو است.

## به‌روزرسانی `R282.401` تا `R282.405` — تاریخی

| حوزه | اکنون در Lab مصنوعی | مرز و باقی‌مانده |
|---|---|---|
| 2D/protocol | annotation کلمهٔ UART و بایت I²C به frame تبدیل و condition از byte جدا می‌شود؛ گروه صریح امکان focus بیت/marker هم‌منبع و هم‌lane دارد. | فقط metadata ارائه‌شده، بدون حدس bit، گروه یا continuity؛ source-role الزاماً پین فیزیکی نیست و `GroupId=0` نامشخص است و پایان I²C پایان ACK کامل یا transaction نیست. input و ownership واقعی بازند. |
| FFT/STFT | `Bin center` فرکانس bin اصلی را تا حد مجاز viewport در X مرکز می‌کند و `Cell fit` لبه‌های داده‌شدهٔ سلول صفحه را در X/Y نشان می‌دهد؛ برش و انتخاب حفظ می‌شوند. | unknown همچنان unknown است و marker ساختگی نمی‌شود؛ context محدود به صفحه است؛ fit خودش محاسبهٔ STFT، کالیبراسیون یا اندازه‌گیری نیست. |
| 3D مستقل | چهار دکمهٔ حرکت یک خانه‌ای در شبکهٔ اصلی، با وضعیت UNKNOWN و حفظ selection/camera/2D. | جهت row/column داده است نه الزاماً جهت صفحه؛ رأس انتخاب‌شده می‌تواند خارج نما باشد، از gap یا لبه عبور نمی‌شود، شمارها پیش از clipping، نه depth/robot/measurement. Windows/DPI و کارایی بازند. |

پیام `Bin center` اکنون محدودیت احتمالی مرکزشدن را صریح می‌گوید؛ correction و آزمون آن `8b31f2d`، جزئیات snapshot در سند زیر.

جزئیات و آزمون‌ها [`CHART_LAB_SPECTRUM_PROTOCOL_3D_2026-10-31.md`](CHART_LAB_SPECTRUM_PROTOCOL_3D_2026-10-31.md)، کارت واحد [`MANUAL_TESTS.md`](MANUAL_TESTS.md). SciChart و acquisition محفوظ‌اند.

## به‌روزرسانی `R282.396` تا `R282.400` — تاریخی

| حوزه | اکنون در Lab مصنوعی | مرز و باقی‌مانده |
|---|---|---|
| 2D/protocol | قاب و click اختیاری فریم معلوم، فیلتر lane/source، رد gap/seam و هم‌پوشانی مبهم؛ cap فقط روی endpoint صریح. | هیچ frame/bit یا پیوستگی از span حدس نمی‌شود؛ شکست projection ممکن است offscreen یا دقت ناکافی باشد. ورودی و ownership واقعی بازند. |
| FFT/STFT | بیشینهٔ finite در X و پیمایش bin اصلی حتی unknown؛ پیمایش سلول مجاور و قاب انتخاب با لبه‌های واقعی و حفظ برش فرکانسی. | بیشینهٔ معلوم نه global/calibrated peak است نه لزوماً بیشینهٔ نمای جدید پس از pan؛ Y در جست‌وجو دخیل نیست. cell صفحه‌محلی است و unknown حذف یا دور زده نمی‌شود؛ live/calibration بازند. |
| 3D مستقل | با نقطه‌ها روشن، hit صفحه‌ای روی رأس finite با رد نزدیکی مبهم و inset محور؛ حلقه با camera حرکت می‌کند. | شعاع ۱۲ DIP، اختلاف دو نامزد داخل شعاع تا ۱ DIP مبهم؛ نه depth/robot frame/measurement. Windows/DPI و عملکرد واقعی بازند. |

جزئیات و آزمون‌ها [`CHART_LAB_SPECTRUM_PROTOCOL_3D_2026-10-31.md`](CHART_LAB_SPECTRUM_PROTOCOL_3D_2026-10-31.md)، کارت واحد [`MANUAL_TESTS.md`](MANUAL_TESTS.md). SciChart و acquisition محفوظ‌اند.

## به‌روزرسانی `R282.391` تا `R282.395` — تاریخی

| حوزه | اکنون در Lab مصنوعی | مرز و باقی‌مانده |
|---|---|---|
| 2D/protocol | Fit بیت انتخابی، first/prev/next فریم معلوم و highlight marker منتخب با کنترل مستقل. | فقط metadata صریح، lane/source و پوشش محلی؛ padding هدف ۱۲٪ هر طرف است اما حداقل span ممکن است context بیشتری بدهد و لبهٔ fit کمتر؛ Y ثابت و گروه/مرز از overlap یا طول فریم حدس زده نمی‌شود؛ ورودی و ownership واقعی بازند. |
| FFT/STFT | مقایسهٔ hop=16/32/64 روی Hann مصنوعی N=64؛ gap به frameهای هم‌پوشان منتقل می‌شود. | 95/48/24 frame؛ hop=64 شامل ۳۲ نمونهٔ انتهایی نیست. Bin-centred Lab با floor-cell محصول فرق دارد؛ calibration/live/peak و benchmark بازند. |
| 3D مستقل | نقطه‌های متناهی اختیاری و فیلتر جهت خطوط، سقف 4096 نقطه، شمار پیش از clipping. | نقطه‌ها ممکن است هم‌پوشان یا بریده شوند؛ gap پل نمی‌شود؛ projection شبکهٔ نرمال است نه مختصات ربات/اندازه‌گیری، Windows/DPI و کارایی بازند. |

جزئیات هر راند، آزمون و قیود در [`CHART_LAB_SPECTRUM_PROTOCOL_3D_2026-10-31.md`](CHART_LAB_SPECTRUM_PROTOCOL_3D_2026-10-31.md)، کارت واحد [`MANUAL_TESTS.md`](MANUAL_TESTS.md). SciChart و acquisition محفوظ‌اند.

## به‌روزرسانی `R282.386` تا `R282.390` — تاریخی

| حوزه | اکنون در Lab مصنوعی | مرز و باقی‌مانده |
|---|---|---|
| 2D/protocol | بازرسی bit صریح، first/prev/next و highlight مستقل با وضعیت clipping. | فقط bit و lane/source معلوم و نمایان؛ hit روی gap/seam یا هم‌پوشانی مبهم و projection با دقت ناکافی محافظه‌کارانه رد می‌شوند. بازه از span حدس زده نمی‌شود؛ مالکیت و ورودی واقعی باقی‌اند. |
| FFT | Kaiser محصول با بتای قابل‌تنظیم `0..30` روی دوتن مصنوعی و مقایسهٔ DFT مستقل. | پنجره symmetric `N−1`، ورودی نامعتبر رد می‌شود؛ داده، calibration، peak/averaging و benchmark محصول نیست. STFT مستقل با کار قبلی برقرار است. |
| 3D مستقل | انتخاب خطوط X/Y یا هر دو، شمار فیلترشده و کل **پیش از clipping**، بدون اتصال gap؛ داده و 2D مستقل می‌مانند. | فقط wireframe نرمال نمایشی، نه مختصات فیزیکی، robot frame یا بهینه‌سازی اثبات‌شده؛ Windows/DPI و performance بازند. |

شرح، خطای شناسه و شواهد در [`CHART_LAB_SPECTRUM_PROTOCOL_3D_2026-10-31.md`](CHART_LAB_SPECTRUM_PROTOCOL_3D_2026-10-31.md)، کارت در [`MANUAL_TESTS.md`](MANUAL_TESTS.md). SciChart و acquisition محفوظ‌اند.

## به‌روزرسانی `R282.379` تا `R282.385` — تاریخی

| حوزه | اکنون در Lab مصنوعی | مرز و باقی‌مانده |
|---|---|---|
| 2D I²C | encoder واقعی روی preview مصنوعی دوخطی، مقایسهٔ decoder محصول با clean/seam؛ marker snap و first/prev/next با lane/source نمایان. | ACK واقعی نیست؛ source role و lane قراردادی متمایزند؛ مرز بیت حدس نمی‌شود و input/ownership واقعی هنوز وصل نیست. |
| FFT/STFT | پنجره‌های Rect/Hann/Hamming در STFT مصنوعی و gap نامعلوم؛ analyzer محصول با DFT مستقل مقایسه شده است. | بازه/واحد نمایشی، نه calibration یا benchmark؛ گزینه‌ها و دادهٔ واقعی باقی‌اند. |
| 3D مستقل | نماهای top/front/side/oblique با pan/zoom و gap حفظ‌شده؛ triad همسو. | فقط دوربین نمایشی، نه frame فیزیکی، ربات یا measurement؛ Windows/DPI و سرعت بازند. |

شرح هر راند و آزمون [`CHART_LAB_SPECTRUM_PROTOCOL_3D_2026-10-31.md`](CHART_LAB_SPECTRUM_PROTOCOL_3D_2026-10-31.md)، کارت واحد [`MANUAL_TESTS.md`](MANUAL_TESTS.md). SciChart، acquisition و پشتیبانی نرم‌افزاری ۱۶ lane محفوظ‌اند؛ سخت‌افزار فعلی فقط Port H دارد و Port D/خطوط بدون اتصال باید خاموش بمانند.

## به‌روزرسانی `R282.372` تا `R282.378` — تاریخی

| حوزه | آنچه اکنون در Lab مصنوعی فراهم است | باقی‌مانده و مرز |
|---|---|---|
| 2D / encoder و decoder | مرزهای عمودی و افقی راهنما خط‌چین‌اند؛ `Bit grid` و `Bit badges` مستقل زیر master؛ فوکوس cycle صریح و معلوم encoder در lane/منبع نمایان. | guide حداکثر ۱۲۸، gap/seam محافظه‌کارانه و عدم حدس bit؛ preview واقعی محصول ممکن است idle طولانی را فشرده کند. اتصال واقعی و protocolهای دیگر بازند. |
| cursor و marker | snap انحصاری به edge نمونه یا endpoint صریح بیت در ۱۲ DIP همان lane؛ برچسب ENC/DEC و وضعیت free؛ `1/\|Δt\|` صرفاً معکوس فاصلهٔ مختصات. | مرز پنهان یا نامعلوم انتخاب نمی‌شود؛ اینها اندازه‌گیری، clock recovery یا اثبات پیوستگی نیستند. |
| FFT | analyzer محصول روی fixture مصنوعی دوتنی با پنجره‌های Rect، Hann، Hamming، Blackman و FlatTop؛ خروجی ۵۱۳ bin و provenance صریح. | دادهٔ واقعی، calibration، peak/hold/averaging و دیگر گزینه‌های محصول بازند؛ Kaiser در این fixture رد می‌شود. |
| 3D مستقل | triad جهت نرمال X/Y/Z با yaw/pitch، ثابت در pan/zoom و قابل خاموشی؛ mesh/gap مستقل باقی می‌مانند. | فقط نشان جهت، نه دستگاه مختصات ربات یا calibration؛ دادهٔ واقعی، UI Windows/DPI و performance بازند. |

شواهد و کارت در [`CHART_LAB_SPECTRUM_PROTOCOL_3D_2026-10-31.md`](CHART_LAB_SPECTRUM_PROTOCOL_3D_2026-10-31.md) و [`MANUAL_TESTS.md`](MANUAL_TESTS.md)؛ SciChart و acquisition محفوظ‌اند.

## به‌روزرسانی `R282.365` تا `R282.371` — تاریخی

| حوزه | آنچه اکنون در Lab مصنوعی فراهم است | باقی‌مانده و مرز |
|---|---|---|
| UART و protocol | نوار وسط‌چین و خط‌چین، فیلتر مستقل band/bit/marker کنار فیلتر منبع؛ trace و داده تغییر نمی‌کنند. | فقط metadata صریح؛ gap/seam محافظه‌کارانه، نه بیت حدسی یا capture واقعی. protocolهای بیشتر و هم‌ارزی محصول بازند. |
| STFT | صفحهٔ دقیق تا ۱۲۸ frame × ۱۲۹ bin از batch سقف‌دار، fixtureهای N=256/1024/4096، پیمایش زمان/فرکانس و حفظ gap نامعلوم. | فقط snapshot مصنوعی؛ مالکیت bin با محصول متفاوت، live، ownership/provenance، گزینه‌ها و عملکرد واقعی بازند. |
| heatmap و slice | شش پالت نمایشی، بازهٔ dB دستی و همگام‌سازی Y برش. | پالت‌های LAB تقریب‌اند؛ داده، واحد فیزیکی و calibration محصول ادعا نمی‌شوند. |
| 3D | ramp ارتفاع و راهنمای `norm`/dB روی wireframe مستقل، با رنگ ثابت اختیاری و gap بدون bridge. | مقیاس نمایشی، نه measurement؛ محور فیزیکی، دادهٔ واقعی، Windows/DPI و benchmark بازند. |

آزمون‌های snapshot جاری، کارت و محدودهٔ دقیق در [`CHART_LAB_SPECTRUM_PROTOCOL_3D_2026-10-31.md`](CHART_LAB_SPECTRUM_PROTOCOL_3D_2026-10-31.md) و [`MANUAL_TESTS.md`](MANUAL_TESTS.md) ثبت‌اند. SciChart و acquisition محفوظ‌اند.

## به‌روزرسانی `R282.360` تا `R282.364` — تاریخی

| حوزه | قابلیت Lab با ورودی مصنوعی | مرزها و کار باقی‌مانده |
|---|---|---|
| FFT و spectrum | `SpectrumAnalyzer` واقعی، دوتن ۱۰۲۴ نمونه/۴۸kS/s، پنجرهٔ Hann یا Rect و ۵۱۳ bin، نمودار و bars موجود. | دادهٔ واقعی، peak/hold/comb/markerهای محصول، averaging، calibration و benchmark هنوز متصل یا تأیید نشده‌اند. |
| STFT | `StftAnalyzer` واقعی، chirp مصنوعی، Hann ۶۴ و hop ۳۲، ماتریس ۴۸×۳۳، برش، bin-centered bands و نمایش دو frame نامعلوم. | قواعد مالکیت لبه با محصول ممکن است فرق کنند؛ live، input واقعی و گزینه‌ها/marker تحلیلی باقی‌اند. هیچ gap به صفر تبدیل نمی‌شود. |
| encoder | `ProtocolEncoderEngine` واقعی برای preview مصنوعی UART؛ group command/cycle و bit فقط از span/BitCells صریح، زمان tick از `Fout`. | خروجی به سخت‌افزار ارسال نمی‌شود؛ idle بلند ممکن است در preview فشرده شود و group bit بدون metadata حدس زده نمی‌شود. |
| decoder | `UartDecoder` واقعی روی شبیه‌سازی ۸برابری همان preview، دو lane مجزا، row و bit annotation، marker parity و seam. | دادهٔ capture نیست؛ در seam، warning و سرکوب محافظه‌کارانهٔ guide رخ می‌دهد. سایر protocolها و اتصال واقعی باقی‌اند. |
| 3D | wireframe مستقل CPU از STFT مصنوعی ۳۳×۴۸، بدون pooling؛ زمان شروع frame-cell و فرکانس مرکز bin در توضیح، dB نرمال‌شده و gap بدون bridge؛ پایین Lab با scroll. | محورهای فیزیکی واقعی روی کنترل، اتصال دادهٔ واقعی، rendering ویندوز و سنجش سرعت هنوز نیستند؛ GPU مجزا شرط قطعی نیست. |

**وضعیت پیشین — پنج راند FFT/STFT، encoder/decoder و 3D در Lab، `R282.360` تا `R282.364`، ۲۰۲۶-۱۰-۳۱:** سورس `SpectrumAnalyzer` و `StftAnalyzer` محصول روی ورودی مصنوعی Hann/Rect و chirp به کار می‌رود؛ preview کامپایلر واقعی UART و decoder واقعی فقط روی شبیه‌سازی داخلی با bitهای دارای metadata صریح، خطای عمدی parity و seam مقایسه می‌شوند؛ 3D مستقلِ سقف‌دار همان STFT مصنوعی را نیز نشان می‌دهد. هیچ bit یا گروه گم‌شده از تقسیم span حدس زده نمی‌شود. pure **376/0**، fake-WPF **539/0**، guard **235/235**، integration و type-check metadata ثالث PASS؛ جهش‌های هدفمند پنج راند **67/67** در اجراهای جداگانه و regression انتخابی **75/75** در پنج اجرا؛ ۵۲۳ anchor یکتا صرفاً preflight هستند و اجرای کامل جهش فعلی ادعا نمی‌شود. static جامع روی snapshot پیش از ثبت اسناد **533/533**؛ `R162a` دارای **54/54** fixture و mirror عضو **28/28**. این‌ها build/اجرای Windows/WPF، دادهٔ برد، calibration، measurement، benchmark یا برابری SciChart نیستند. SciChart و acquisition محفوظ‌اند. کارت کوتاه فقط این مجموعه [`MANUAL_TESTS.md`](MANUAL_TESTS.md)، جزئیات و قیود [`CHART_LAB_SPECTRUM_PROTOCOL_3D_2026-10-31.md`](CHART_LAB_SPECTRUM_PROTOCOL_3D_2026-10-31.md)، ماتریس [`CHART_LAB_FEATURE_MATRIX_2026-10-31.md`](CHART_LAB_FEATURE_MATRIX_2026-10-31.md). اتصال دادهٔ واقعی با مالکیت/provenance و کیفیت gap، گزینه‌های FFT/STFT و protocolهای بیشتر، Editor/Scope/measurement/MSO، Windows/DPI و benchmark باقی‌اند. برای ادامهٔ مسیر آزمایشی، حدود **۶ تا ۱۲ راند دیگر** برآورد مشروط است، نه تضمین هم‌ارزی یا تعداد کل پروژه.

## به‌روزرسانی `R282.352` تا `R282.359` — تاریخی

| حوزهٔ درخواستی | قابلیت نمایشی Lab | باقی‌مانده و حدود |
|---|---|---|
| FFT و Spectrum | bin مصنوعی ۰–۲۴ kHz، labels فرکانسی، A/B و Δf نمایشی، bars با max bucket و mask محافظه‌کارانهٔ gap. | FFT، peak واقعی، peak hold زمانی، comb، markerهای تحلیلی، window/averaging و ورودی محصول متصل نیستند. |
| STFT | heatmap مصنوعی ۴۸×۳۲ با edgeهای صریح، palette/range، zoom/pan، انتخاب cell و slice همان ستون با finite/UNKNOWN؛ محدودیت مدل ۱۲۸×۶۴. | محاسبهٔ STFT و انتخاب window/hop، live، slice تحلیلی و برابری با محصول وجود ندارند. NaN ناشناخته است نه صفر؛ فضای خارج view داده تولید نمی‌کند. |
| Encoder و Decoder | fixture دیجیتال با guideهای صریح frame/bit، GroupId و marker و filter ‏ALL/ENC/DEC/OFF؛ ۲ guide در fixture به‌علت gap سرکوب می‌شوند. | اتصال به `CompiledProtocolPlan`/decoder و دادهٔ واقعی نیست؛ GroupId صرفاً metadata است و متن گروه باید از caller بیاید. مرز bit یا عضویت گروه از span حدس زده نمی‌شود؛ ممکن است دادهٔ معتبر هم محافظه‌کارانه پنهان شود. |
| 3D | کنترل CPU wireframe مستقل با fixture ‏۳۷×۲۹، patch ناموجود، سقف ۶۴×۶۴ و dragهای pan/rotate/zoom؛ در پایین صفحه با اسکرول. | محور فیزیکی، دادهٔ واقعی، اتصال STFT و benchmark Windows/GPU نیستند؛ سقف بار اثبات سرعت یا برتری نیست. |

منطق **311/0**، fake-WPF **500/0**، guard **206/206**، جهش **456/456** در دو اجرای مجزا و metadata ثالث type-check؛ static اولیه **531/532** با false positive بود؛ guard محدود و ۲۵ fixture هدفمند پاس و در آن مقطع اجرای جامع مجدد معلق بود؛ نتیجهٔ جدید بالاست. نه build/اجرای WPF واقعی. مقایسهٔ سورس و قرارداد [`CHART_LAB_SPECTRUM_PROTOCOL_3D_2026-10-31.md`](CHART_LAB_SPECTRUM_PROTOCOL_3D_2026-10-31.md)، کارت جاری [`MANUAL_TESTS.md`](MANUAL_TESTS.md). SciChart/acquisition محفوظ و اتصال داده، Editor/Scope، measurement، Windows/DPI و سنجش کارایی باقی‌اند.

## به‌روزرسانی `R282.347` تا `R282.351` — تاریخی

Editor فقط در Lab مصنوعی: جدول ۲۵۷ نمونه‌ای با gap/seam، انتخاب نزدیک‌ترین نمونه، قلم opt-in با preview و لغو امن، تاریخچهٔ مستقل ۱۶ stroke، scale/offset/invert نمایشی و inverse قلم، و baseline خط‌چین با شمارش اختلاف committed خام. این‌ها Editor محصول یا جدول و خروجی DAC نیستند؛ Range Fit، ویرایش واقعی A/B، cursor نمونه‌دقیق و دادهٔ واقعی همچنان ساخته نشده‌اند. جزئیات [`CHART_LAB_EDITOR_2026-10-31.md`](CHART_LAB_EDITOR_2026-10-31.md)، کارت تاریخی [`MANUAL_TESTS.md`](MANUAL_TESTS.md). اجرای Windows/WPF، مالکیت داده، decoder/measurement/MSO و benchmark باقی‌اند.

## به‌روزرسانی `R282.342` تا `R282.346` — تاریخی

نقشهٔ ماندگاری **مصنوعی** با تاریخچهٔ ۱۶ sweep، وزن زمان host، کنترل RUN/HOLD/decay/clear، انتخاب سلول و نقطه‌های اختیاری sweep آخر به Lab افزوده شد. gap هر sweep retained ستون را محافظه‌کارانه پوشش می‌دهد؛ مقدار آن نامعلوم است و نقاط آخر در HOLD محو نمی‌شوند. این قابلیت، persistence واقعی Oscilloscope یا دادهٔ acquisition/measurement نیست و مساوات با map محصول را ادعا نمی‌کند. قرارداد و شواهد در [`CHART_LAB_PERSISTENCE_2026-10-31.md`](CHART_LAB_PERSISTENCE_2026-10-31.md)؛ کارت جاری در [`MANUAL_TESTS.md`](MANUAL_TESTS.md). ماتریس تاریخی پایین با این به‌روزرسانی و به‌روزرسانی‌های XY و display خوانده شود.

## به‌روزرسانی `R282.337` تا `R282.341` — تاریخی

پس از «اکی، ادامه کار چارت» پنج راند XY مصنوعی ساخته شد: زوج‌های محدود با gap و seam، انتخاب نمونهٔ اصلی، density شمارشی، حداکثر پنج frame صریح با shade ثابت و equal-DIP با letterbox. این قابلیت‌ها مربوط به **Lab مصنوعی** هستند، نه اتصال `XyChart` تولیدی Signal Lab یا Oscilloscope، نه sync، measurement، persistence زمان‌مند یا heatmap فیزیکی. انتخاب/density فقط frame آخر را به‌کار می‌برند. شرح دقیق، آزمون و کارهای باقی‌مانده در [`CHART_LAB_XY_2026-10-31.md`](CHART_LAB_XY_2026-10-31.md) و کارت فعلی در [`MANUAL_TESTS.md`](MANUAL_TESTS.md) است. جدول تاریخی زیر با این به‌روزرسانی و سپس `R282.336` خوانده شود.

## به‌روزرسانی `R282.336` — تاریخی

کاربر کارت `R282.335` را به‌طور کلی موفق گفت؛ لاگ جزئی، برد، measurement یا benchmark ارائه نشد. محور زمان با واحد span-aware و fallback دقیق، Y راست/چپ با gutter، LINE/POINTS/LINE + POINTS، annotation نمونهٔ مستقل و پالت/شبکه/border اکنون در LAB مصنوعی وجود دارند. **PHOSPHOR فقط رنگ و ضخامت یک stroke است، نه persistence/decay**؛ نقطهٔ نمونهٔ واقعی فقط در حالت نقطه یا DETAIL محدود dense نمایش داده می‌شود. مدل annotation هنوز trigger/decoder/measurement یا ویرایش واقعی نیست. شرح، تست‌های این نسخه و کارهای باقی‌مانده در [`CHART_LAB_DISPLAY_2026-10-31.md`](CHART_LAB_DISPLAY_2026-10-31.md) است. جدول و گزارش تفصیلی پایین snapshot تاریخی `R282.335` هستند و باید با این به‌روزرسانی خوانده شوند.

## ماتریس استخراج و وضعیت LAB در `R282.335` (تاریخی)

| بخش و شواهد سورس موجود | اکنون در LAB | باقی‌مانده، نه ادعای پیاده‌سازی |
|---|---|---|
| **Oscilloscope:** `WaveformHost`/`SimpleLineChart`، `ScopeZoomBar`، `CursorsVerticalCheck` و `CursorsHorizontalCheck`، `OverviewCheck`، `Zoom A–B`، `ScopeHeatmap` و حالت‌های Y–T/X–Y/Persistence. کد پنجره readout و مقادیر نمونه‌ها را جدا از رسم محاسبه می‌کند. | plot آنالوگ و دو سری آزمایشی، دامنهٔ dense، pan/zoom دوبعدی، A/B و C/D قابل drag، مختصات/تفاضل، Fit. | اتصال acquisition واقعی و مالکیت snapshot، مقدار موج در A/B، ΔV و 1/Δt معتبر، overview، deep Zoom A–B، XY، heatmap/persistence، trigger، واحد/مقیاس کانال و سنجش واقعی هنوز نیست. `\|ΔY\|` فقط اختلاف مختصات است و الزاماً ΔV اندازه‌گیری‌شده نیست. |
| **Signal Lab:** `PreviewChart.EnableMouseDragPan`، `PreviewZoomBar`، `XyChart` و حالت‌های A/B/Math/All در `SignalLabWindow.xaml.cs`. | gesture مشابه chart اشتراکی؛ `Analog A+B` نمونهٔ مصنوعی با رنگ و نمایش/پنهان‌سازی مستقل است؛ مدل حداکثر چهار سری کوچک می‌پذیرد. | محاسبهٔ Math/Result، recipe، پخش/stream، XY، markerهای sequence و اتصال نمودار به Signal Lab هنوز پیاده نشده‌اند. دو نمونهٔ مصنوعی سند هم‌زمانی نیستند. |
| **Arb Wave Editor:** `ChartA/ChartB`، `DrawToggleButton`, `UndoButton`, `RedoButton`, `CursorsToggle` و `OnFreehandEdit`؛ ویرایش table و sample-exact cursor readout متعلق به منطق پنجره است. | A/B و C/D نمایشی و اولویت hit روی خط؛ جدا از تغییر داده. | قلم، gap-fill نمونه‌های table هنگام یک stroke، inverse transform نمایش، undo/redo، نمونه‌دقیق‌بودن Δt و ویرایش واقعی A/B ساخته نشده‌اند. LAB دادهٔ ویرایشی یا جدول خروجی ندارد. |
| **Digital Output:** `DigitalScopeWindow` با `LaneChart`, `MarkerCheck`, `SetLoopMarks`, `SetDataEnd` و پیش‌نمایش timer؛ `PatternOutWindow` با جدول word و `LaneChart`. | هندسهٔ پله‌ای و ۱۶ lane مصنوعی، گروه‌بندی، پیمایش/بزرگ‌نمایی ردیف، A/B و snap اختیاری به transition نمونهٔ واقعی fixture. | ورودی جدول و تولید الگو، پیش‌نمایش مبتنی بر اعداد timer واقعی، loop/data-end/trigger و protocol guide، lane rail کامل و اتصال یا فرمان سخت‌افزار موجود نیست. |
| **Digital Input / Logic Analyzer:** `LaneChart`, `LaneZoomBar`, `MarkerCheck`, `LaneCombo`, `RecordNav`, `TimelineStrip`، انتخاب lane، measurement region و decoder guides در `LogicAnalyzerWindow` و `DigitalLaneChart`. | نمایش مستقل ۱۶ lane مصنوعی، گروه ۸تایی، حفظ X، lane window، A/B و snap اختیاری فقط به تغییر معتبر نمونه در lane محل آغاز drag. | lane rail با rename/reorder/resize، navigator/timeline، region و timing statistics، decoder/bits/word spans، capture واقعی و گسست/metadata آن هنوز در LAB نیستند. ۱۶ lane مصنوعی نمایندهٔ ۱۶ پایهٔ متصل برد نیست. |
| **کنترل مشترک:** `SimpleLineChart.EnableMouseDragPan`, `OnInteractiveMouseDown/Move/Up` و `ZoomToolbar`. | left-drag پان X/Y، right-drag زوم مستقل X/Y، wheel زوم X، double-click یا دکمه Fit، اولویت cursor و دکمه‌های X. | Shift+left box zoom، Ctrl/middle-drag، wheel انتخاب‌محور، jump start/end، کنترل عمودی toolbar و navigator هنوز نیستند. در `DigitalLaneChart` فعلی left-drag زمان و right-drag ردیف را جابه‌جا می‌کند؛ قانون یکنواخت جدید LAB عمداً بنا به درخواست کاربر متفاوت است. |

## هشت گام فنی و بصری `R282.335` (تاریخی)

1. ماتریس بالا از کنترل‌ها و handlerهای واقعی استخراج شد؛ تحلیل/پروتکل/دادهٔ سخت‌افزار از قابلیت نمایش تفکیک شده است.
2. `NativeGestureMath` محاسبهٔ دو محور را مستقل از WPF نگه می‌دارد؛ `NativeNavigation.TryPanX/TryZoomX` و gesture دوبعدی از یک قانون محور مشترک استفاده می‌کنند، نه دو مسیر ناسازگار. قرارداد API افقی قدیمی اکنون نیز همین فضای خالی محدود را مجاز می‌داند. در هر محور فضای مرور تا دو برابر span اولیه در دو طرف fit، با محدودیت مختصات `±1e9`، مجاز است؛ minimum zoom برابر بزرگ‌ترِ `1e-9` و یک‌دَه‌هزارم span اولیه است. ورود به فضای خالی مجاز است اما داده‌ای اختراع نمی‌شود؛ range نامعتبر/ناامن رد می‌شود.
3. drag چپ از view زمان فشردن و در هر دو محور pan می‌کند. drag راست، مثل قانون `SimpleLineChart`، به راست X را بزرگ‌تر و به بالا Y را بزرگ‌تر می‌کند؛ چپ/پایین زوم را کم می‌کند. نقطهٔ آغاز drag anchor است. کلیک تکی چپ یا راست دیگر zoom نیست. wheel زمان را zoom می‌کند؛ double-click چپ و Fit هر دو محور را برمی‌گردانند. محدودیت دامنه و رد دقت ممکن است جلوی حرکت را بگیرد.
4. برای هر lane دیجیتال، محور عمودی به‌جای دست‌کاری دامنهٔ صفر/یک، `NativeLaneWindow` جدا دارد؛ right-drag عمودی تعداد ردیف‌های نمایان را بین ۱ تا تعداد laneهای انتخاب‌شده تغییر می‌دهد و left-drag عمودی ردیف‌ها را حرکت می‌دهد. گروه جدید window را به تعداد جدید clamp می‌کند؛ Fit کل ردیف‌های انتخاب‌شده را نشان می‌دهد. ردیف خارج دید، hit-test و label اشتباه نمی‌گیرد. رنگ/هویت سری‌ها حفظ می‌شود. در یک lane حرکت عمودی به حد رسیده و سطح ثابت می‌ماند؛ وقتی همهٔ laneها پنهان‌اند X هنوز حرکت می‌کند، سطح Y ثابت است و UI به‌جای محور، `no visible lanes` می‌گوید.
5. A/B زمانی و C/D مقداری با خط‌چین و label مشخص‌اند و hit خط هنگام drag چپ بر pan و double-click Fit اولویت دارد. toggle روشن آنها را در ۴۰٪ و ۶۰٪ view جاری قرار می‌دهد؛ با تعویض رکورد به fit رکورد جدید reset می‌شوند و در navigation مختصات داده‌ای‌شان ثابت می‌ماند. C/D فقط آنالوگ است. readout اختلاف مطلق مختصات را نشان می‌دهد، **نه نمونه‌برداری از موج، نه نتیجهٔ اندازه‌گیری و نه frequency سنجیده‌شده**.
6. `NativeDigitalEdges.TryNearest` فقط تغییر ۰↔۱ میان دو نمونهٔ متناهی مجاور را می‌پذیرد؛ در `BreakBefore` و دو سوی NaN/Infinity transition نمی‌سازد و در فاصلهٔ برابر قبلی را انتخاب می‌کند. در حالت `Edge snap: ON`، lane از ردیفی که drag خط A/B از آن آغاز شده انتخاب می‌شود. snap فقط تا فاصلهٔ ۱۲ DIP از edge معتبر همان lane است؛ در غیر این صورت مکان آزاد و پیام `no nearby edge; free` باقی می‌ماند؛ بدون lane نمایان `no visible lane; free` است و edge پنهان قرض گرفته نمی‌شود. هیچ مرز bit از تقسیم span یا decode حدس نمی‌شود و نتیجه اثبات continuity نیست.
7. state زیر نمودار X، Y یا پنجرهٔ ردیف‌ها، `FULL VIEW`/`CUSTOM VIEW` و cursorها را توضیح می‌دهد. lineها داخل plot clip شده‌اند؛ در تغییر fixture/bank، resize، از دست‌رفتن capture یا آزادشدن دکمه، gesture قبلی لغو می‌شود. ساخت projection پیش از انتشار view از ناهماهنگی جزئی محافظت می‌کند. UI واقعی، DPI و layout هنوز نیازمند آزمایش Windows هستند.
8. probeهای منطق، UI ساختگی، جهش و guardها توسعه یافتند؛ جزئیات و فرمان‌ها پایین آمده‌اند. دادهٔ dense و ماسک محافظه‌کارانهٔ gap مجموعهٔ پیشین حفظ شدند؛ پیک در bucket دارای gap ممکن است پوشانده شود و نمونهٔ منفرد در detail هنوز glyph مستقل ندارد.

## شواهد محلی و محدودیت `R282.335` (تاریخی)

- `tools/NativeChartProbe/run_linux.py`: منطق **141/0** با clipping مستقل **10000/0**، oracle قبلی bucket/gap **1200/0** و محور **3000/0**، ۵۰۰۰ zoom-anchor و ۵۰۰۰ مسیر تصادفی lane، و ۲۰۰۰ lookup تصادفی edge/gap/seam. منابع واقعی با Roslyn 3.4.1 و runtime .NET Core 3.1.2 در Linux اجرا شدند.
- همان runner با `--wpf-stubs`: **140/0**؛ خطوط و handlerهای واقعی با WPF ساختگی، نه rasterization، اندازه‌گیری فونت، سیستم رویداد یا layout واقعی Windows. `check_integration.py` پاس و جهش ساختاری **58/58** است.
- `mutation_probe.py` تغییرات موقت قابل‌کامپایل را فقط با شکست assertion نام‌دار می‌شمارد؛ پس از یکپارچه‌سازی محور **115/115**، با SHA256 لاگ موقت `87d0b7e87782e6d2cc5ed80d20b5a3ae7499c9514d85a445af8491c79838d1f0`؛ اجرای پیش از اصلاح تک‌lane **109/109** بود.
- `compile_wpf.py` از metadata مرجع net472 ثالث با اصالت مستقل تأییدنشده استفاده می‌کند؛ فقط type-check است، نه MSBuild، build/اجرای WPF یا تضمین supply chain. چهار target غیر-WPF با مراجع Mono به‌ترتیب **310/15/4/1 فایل** فقط type-check شدند. نسخه‌ها، مسیرها، دستور بازسازی و ریسک‌ها در [`AGENT_BUILD_AND_TEST_PLAYBOOK_2026-10-30.md`](AGENT_BUILD_AND_TEST_PLAYBOOK_2026-10-30.md) ثبت شده‌اند.
- دو اجرای مقدماتی static عمداً ناتمام ماندند: نخست **27 PASS و 0 FAIL** برای بازگرداندن BOM ناخواسته و دوم **202 PASS و 0 FAIL** هنگام کشف نقص تک‌lane/همه‌پنهان. آزمون مرزی جدید پیش از اصلاح **132/6** و پس از اصلاح **140/0** شد. نخستین suite کامل روی snapshot ثابت **531/532** بود: census دو API قدیمی X و helper آنها را بلااستفاده دید. به‌جای whitelist، مسیر دوبعدی به همان API و ریاضیات مشترک متصل شد؛ پس از آن census هدفمند **6/6** شد. suite جامع پس از اصلاح با خروج صفر **532/532** شد. fingerprint پیش و پس اجرا برای هر ۲۳۳۰ مسیر یکسان بود؛ SHA256 فایل manifest ‏`69562e7571755f5c6bc53cf7b02b7d760a781612cb1fcd973d3afb0680322262` و SHA256 لاگ ‏`34cfb2166cdc7d592a19a7bd0cfbea164a0935a8a6d6b26e51b48d219f3b6abc` است. آن snapshot **پیش از ثبت این نتایج در مستندات** بود؛ سورس و تست‌ها پس از آن تغییر نکردند و guardهای مربوط به اسناد دوباره بررسی شدند. هیچ‌یک آزمایش Windows واقعی، سرعت، GPU، برد، کالیبراسیون یا متروژی نیست.

- مقایسهٔ مستقل ریاضی refactor: سورس‌های پیش و پس یکپارچه‌سازی محور با harness یکسان و seed ‏`685392`، Roslyn ‏3.4.1 و runtime ‏3.1.2 اجرا شدند؛ ۳۰٬۰۰۰ دامنهٔ مصنوعی، ۵۰۰ مورد fit نامعتبر، **177000** عملیات و **172152** پذیرش در هر دو. digest نتایج دودویی هر دو `83fa15f428e82eafc299d82f5de43d160cf13d787fe86ce3c0ed981d60a95eee` بود. این فقط مقایسهٔ رفتار همان refactor است، نه oracle صحت مطلق، نه برابری با SciChart یا WPF. harness و لاگ موقتی در `~/sessionwork/gesture-parity/` هستند؛ sourceهای پیش-refactor در مخزن commit نشده‌اند.

## ادامهٔ مشخص پس از `R282.335` (تاریخی؛ وضعیت جدید بالاتر)

کارت همین نسخه [`MANUAL_TESTS.md`](MANUAL_TESTS.md) است. در نوبت‌های بعد: قلم/undo با مالکیت جدول و اولویت رویداد؛ lane rail، navigator و annotationهای واقعی با منبع معتبر؛ اتصال نمایش امن به snapshotهای acquisition بدون کم‌کردن دادهٔ measurement؛ readout نمونه‌دقیق و عدم‌قطعیت/گسست؛ XY و heatmap؛ دیجیتال پرحجم و decoder guide مبتنی بر timestamp واقعی؛ و تست Windows/DPI، benchmark کنترل‌شده و ارزیابی برد/متروژی. ترتیب آنها با بازخورد کاربر تنظیم می‌شود. SPI پرسرعت همچنان خارج از این مجموعه است. برد فعلی LA فقط Port H دارد؛ Port D و خطوط بدون اتصال خاموش بمانند، در عین حفظ طراحی نرم‌افزاری ۱۶ خط. self-test پیشین `5055/1` و پذیرش MSO/Zoom/Power معلق‌اند، نه پاس؛ اجرای مجددشان اینجا درخواست نمی‌شود. GPU مجزا شرط قطعی نیست و مزیت سرعت، backend یا مهاجرت فقط با ارزیابی و دستور جداگانه روشن می‌شود.
