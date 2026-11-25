# Chart Lab — مقایسهٔ طیف، STFT، پروتکل و 3D

## پنج راند `R282.401` تا `R282.405` — وضعیت فعلی

ورودی‌ها مصنوعی و چارت موازی است؛ SciChart و acquisition محفوظ‌اند. پاسخ «ادامه» نتیجهٔ کارت `.400`، Windows یا برد نیست.

| راند | قابلیت و قرارداد | pure / fake-WPF / guard / جهش همان راند |
|---|---|---|
| `.401` | annotationهای word decoder واقعی UART به frame با span/label/source-role و track صریح نگاشت می‌شوند؛ `GroupId=0`، بیت/فریم از span حدس نمی‌شود. خطای parity در row و marker مستقل، seam بدون frame ساختگی است. | **530/0 · 840/0 · 439/439 · 11/11** |
| `.402` | row و annotationهای I²C با count/span/kind/label/lane/track و سقف مطابقت داده می‌شوند؛ `addr/data` frame و `START/RESTART/STOP` شرط‌اند. بایت تا rising ACK + یک sample است، نه ACK کامل یا transaction؛ seam دو marker و هیچ byte frame فرضی ندارد. | **537/0 · 845/0 · 444/444 · 13/13** |
| `.403` | `Group first bit/marker` فقط گروه غیرصفر صریح، source/lane یکسان و local coverage را می‌پذیرد. containment، پیوستگی و تراکنش حدس نمی‌شوند؛ پیمایش معمول global می‌ماند؛ oracle ‏۱۱۵۲۰ query. | **540/0 · 856/0 · 449/449 · 11/11** |
| `.404` | `Cell fit` لبه‌های واقعی سلول STFT را با context محدود به صفحه در X/Y جا می‌دهد و slice/selection حفظ می‌شوند. `Bin center` bin اصلی را با حفظ X span و Y تا حد مجاز viewport مرکز می‌کند؛ unknown یا Y-clipped marker معتبر نمی‌شود. correction یک ULP و oracleهای ۲۵۰۰ fit و ۱۵۰۰ center. | **550/0 · 868/0 · 456/456 · 13/13** |
| `.405` | چهار دکمه حرکت به ردیف/ستون مجاور اصل شبکه؛ finite انتخاب می‌شود، unknown مقصد گزارش و انتخاب حفظ می‌شود؛ لبه، hidden points یا حرکت غیرcardinal رد می‌شوند. camera و 2D مستقل می‌مانند؛ oracle ‏۱۸۰۰۰ query. | **554/0 · 876/0 · 462/462 · 12/12** |

**اصلاح پیش از انتشار (`8b31f2d`):** وقتی viewport به مرز می‌رسد bin ممکن است دقیقاً در مرکز نباشد؛ پیام اکنون محدودیت را می‌گوید. pure **555/0**، fake-WPF **877/0**، guard **463/463**، جهش تازه **1/1**، regression انتخابی **48/48** و هفت guard مرتبط **7/7**؛ ترتیب کارت fake-WPF **15/15**. این اصلاح پس از suite جامع زیر بوده و WPF واقعی نیست.

snapshot پیش از اسناد `d5574ae`، integration و WPF metadata ثالث PASS، جهش جدید **60/60**، regressionهای انتخابی **209/209**، mirror عضو **30/30**، R162a **54/54**، R282w **7/7**، چهار target غیر-WPF type-check و static **533/533**. ‏**951** anchor فقط preflight یکتایی شدند، نه اجرای همهٔ جهش‌ها. fingerprint و بازسازی در [`AGENT_BUILD_AND_TEST_PLAYBOOK_2026-10-30.md`](AGENT_BUILD_AND_TEST_PLAYBOOK_2026-10-30.md). هیچ‌یک اجرای Windows/WPF واقعی، دادهٔ برد، measurement یا benchmark نیست.

کارت واحد [`MANUAL_TESTS.md`](MANUAL_TESTS.md). Windows/WPF/DPI واقعی، ورودی و ownership/provenance و پیوستگی، گزینه‌های 2D و FFT/STFT، Editor/Scope/measurement/MSO و benchmark بازند. projection 3D frame کالیبره یا بازوی ربات نیست؛ telemetry/mirror اثبات ثبت بی‌نقص نیست.

## پنج راند `R282.396` تا `R282.400` — تاریخی

ورودی‌ها مصنوعی و چارت موازی است؛ SciChart و acquisition محفوظ‌اند. پاسخ «ادامه» نتیجهٔ کارت `.395`، Windows یا برد نیست.

| راند | قابلیت و قرارداد | pure / fake-WPF / guard / جهش همان راند |
|---|---|---|
| `.396` | `Frame highlight` قاب اختیاری frame معلوم، فیلتر source/lane؛ cap عمودی فقط endpoint واقعی است، نه برش viewport. projection نامعتبر پنهان می‌شود؛ oracle ‏۵۰۰۰ تقاطع. | **507/0 · 789/0 · 414/414 · 9/9** |
| `.397` | `Click: FRAME` اختیاری و مستقل از انتخاب bit، hit نیمه‌باز و رد gap/seam/overlap؛ drag و cursor اولویت دارند، rebind و فیلتر غیرفعال‌کننده disarm می‌کنند؛ oracle ‏۳۷۵۰ query. | **512/0 · 799/0 · 419/419 · 10/10** |
| `.398` | `Spectrum max known` بزرگ‌ترین bin متناهی اصلی در X را انتخاب می‌کند، Y clipping نادیده و tie زودتر است؛ prev/next یک bin حتی UNKNOWN، بدون تغییر viewport یا interpolation؛ پیام پس از pan ادعای بیشینهٔ فعلی نمی‌کند. FFT Hann مصنوعی bin 32 در 1500 Hz؛ oracle ‏۱۵۰۰ بازه. متن خطای projection frame نیز «offscreen or too narrow» است. | **517/0 · 813/0 · 425/425 · 12/12** |
| `.399` | `Cell T/F` یک سلول مجاور در صفحهٔ جاری را بی‌پرش از NaN انتخاب می‌کند و slice ستون به‌روز می‌شود؛ قاب فقط لبه‌های واقعی زمان/فرکانس، نه cap برش viewport؛ oracle ‏۳۰۰۰ تقاطع. | **521/0 · 824/0 · 431/431 · 11/11** |
| `.400` | با نقاط 3D روشن، نزدیک‌ترین رأس finite در ۱۲ DIP انتخاب می‌شود؛ اختلاف فاصلهٔ نزدیک‌ترین و دوم داخل شعاع تا ۱ DIP مبهم است. inset محور قابل کلیک از پشت نیست؛ با چرخش identity اصلی حفظ و با snapshot تازه پاک می‌شود. فقط screen-space، نه depth/measurement؛ oracle ‏۱۵۰۰ hit. | **526/0 · 834/0 · 436/436 · 10/10** |

snapshot پیش از اسناد `6cc148f`، integration و WPF metadata ثالث PASS، جهش جدید **52/52**، regressionهای انتخابی **119/119**، mirror عضو **30/30**، R162a **54/54**، R282w **7/7**، چهار target غیر-WPF type-check و static **533/533**. ‏**891** anchor فقط preflight یکتایی شدند، نه اجرای همهٔ جهش‌ها. fingerprint و بازسازی در [`AGENT_BUILD_AND_TEST_PLAYBOOK_2026-10-30.md`](AGENT_BUILD_AND_TEST_PLAYBOOK_2026-10-30.md). هیچ‌یک اجرای Windows/WPF واقعی، دادهٔ برد، measurement یا benchmark نیست.

کارت واحد [`MANUAL_TESTS.md`](MANUAL_TESTS.md). Windows/WPF/DPI واقعی، ورودی و ownership/provenance و پیوستگی، گزینه‌های 2D و FFT/STFT، Editor/Scope/measurement/MSO و benchmark بازند. projection 3D frame کالیبره یا بازوی ربات نیست؛ telemetry/mirror اثبات ثبت بی‌نقص نیست.

## پنج راند `R282.391` تا `R282.395` — تاریخی

ورودی‌ها مصنوعی و چارت موازی است؛ SciChart و acquisition محفوظ‌اند. پاسخ «ادامه» نتیجهٔ کارت `.390`، Windows یا برد نیست.

| راند | قابلیت و قرارداد | pure / fake-WPF / guard / جهش همان راند |
|---|---|---|
| `.391` | `Bit fit` فقط bit منتخب صریح، locally known و مرئی را در X جا می‌دهد؛ context هدف ۱۲٪ هر طرف است اما حداقل span می‌تواند بیشتر و لبهٔ fit کمتر باشد. Y و انتخاب حفظ و endpoint بریده یا دقت ناکافی اتمی رد می‌شود؛ oracle ‏۲۰۰۰ بازه. | **487/0 · 751/0 · 389/389 · 9/9** |
| `.392` | `Frame first/prev/next` تنها frameهای صریح locally known را با فیلتر source/lane و Bands، مرتب و بدون wrap جا می‌دهد. گروه ارائه‌شده و منشأ lane گزارش می‌شوند؛ `GroupId=0` نامشخص است و overlap عضویت یا تداوم نمی‌سازد؛ oracle ‏۱۸۰ snapshot. | **492/0 · 758/0 · 394/394 · 10/10** |
| `.393` | `Marker highlight` خط و حلقه را فقط در زمان صریح marker منتخب و نمایان می‌کشد؛ خارج از X، فیلتر منبع/خط یا rebind آن را پنهان می‌کند؛ داده/انتخاب/viewport در toggle حفظ می‌شوند؛ oracle ‏۵۰۰۰ projection. | **495/0 · 766/0 · 399/399 · 8/8** |
| `.394` | STFT مصنوعی Hann با N=64 و hop 16/32/64 به‌ترتیب 95/48/24 frame × 33 bin؛ sample نامعتبر در windowهای هم‌پوشان ناشناخته می‌ماند. hop=16 چهار frame ‏40–43 و hop=64 یک frame ‏10 را نامعلوم می‌کند؛ ۳۲ نمونهٔ انتهایی hop=64 بیرون window کامل‌اند. مقایسهٔ DFT مستقل برای چند frame/bin بالای −100 dB است. | **500/0 · 772/0 · 404/404 · 8/8** |
| `.395` | `3D points` رأس‌های متناهی صریح را مستقل از فیلتر خط و بدون اتصال یا پرکردن NaN نشان می‌دهد؛ شمار پیش از clipping است و نقطه‌ها ممکن است overlap شوند. سقف 64×64 یعنی 4096 رأس؛ gap مصنوعی 1518 finite و 66 UNKNOWN، تمیز 1584 finite؛ oracle ‏۱۲۰۰ شبکه. | **503/0 · 782/0 · 409/409 · 9/9** |

Snapshot نهایی پیش از ثبت اسناد `9ae8c6d`، integration و WPF metadata ثالث PASS، پنج فیلتر جهش **44/44**، regressionهای انتخابی **142/142**، mirror عضو **30/30**، R162a **54/54**، R282w **7/7**، چهار target غیر-WPF type-check و static **533/533**. ‏**839** anchor فقط preflight یکتایی شدند، نه اجرای همهٔ جهش‌ها. fingerprint، بازسازی و خطاهای fixture اولیه در [`AGENT_BUILD_AND_TEST_PLAYBOOK_2026-10-30.md`](AGENT_BUILD_AND_TEST_PLAYBOOK_2026-10-30.md). هیچ‌یک Windows/WPF واقعی، دادهٔ برد، measurement یا benchmark نیست.

کارت واحد [`MANUAL_TESTS.md`](MANUAL_TESTS.md). Windows/WPF/DPI واقعی، ورودی و ownership/provenance و پیوستگی، گزینه‌های 2D و FFT/STFT، Editor/Scope/measurement/MSO و benchmark بازند. projection 3D frame کالیبره یا بازوی ربات نیست؛ telemetry/mirror اثبات ثبت بی‌نقص نیست.

## پنج راند `R282.386` تا `R282.390` — تاریخی

همهٔ ورودی‌ها مصنوعی و چارت موازی است؛ SciChart و acquisition محفوظ‌اند. پاسخ «ادامه» تأیید کارت قبلی، Windows یا برد نیست.

| راند | قابلیت و قرارداد | pure / fake-WPF / جهش اجرایی همان راند |
|---|---|---|
| `.386` | کلیک بر بازهٔ نیمه‌باز bit صریحِ locally known، در همان lane/source نمایان؛ provenance و زمان ارائه‌شده گزارش می‌شوند. hit روی gap/seam یا هم‌پوشانی مبهم رد می‌شود، rebind انتخاب قدیم را پاک می‌کند. | **461/0 · 707/0 · 11/11** |
| `.387` | `Bit first/prev/next` برای bitهای معلوم، مرتب بر start/end/lane/index و بدون wrap؛ فیلتر منبع/خط رعایت می‌شود و X span و Y حفظ می‌شوند. پرش از ناحیهٔ نامعلوم گواه پیوستگی نیست. | **467/0 · 719/0 · 14/14** |
| `.388` | `Bit highlight` مستقل، با projection و وضعیت full/clipped/offscreen؛ cap عمودی فقط روی endpoint واقعی bit، نه لبهٔ viewport. projection با دقت ناکافی رد می‌شود؛ oracle مستقل ۵۰۰۰ تقاطع. | **473/0 · 729/0 · 12/12** |
| `.389` | `FFT Kaiser TEST` روی دوتن مصنوعی ۱۰۲۴ نمونه/۴۸ kS/s با analyzer محصول و بتای finite بین ۰ و ۳۰؛ ورودی نامعتبر بدون تغییر نمودار قبلی رد می‌شود. پنجرهٔ محصول symmetric بر `N−1` است و خروجی ۵۱۳ bin، دادهٔ برد یا measurement نیست. | **479/0 · 735/0 · 10/10** |
| `.390` | `3D wires` روی شبکهٔ مستقل، X-row، Y-column یا هر دو را بدون تغییر mesh و gap نمایش می‌دهد؛ شمار نشان‌داده‌شده پیش از clipping است. STFT gap دارای ۲۹۲۴ قطعهٔ موجود: X=۱۴۵۲ و Y=۱۴۷۲. oracle ‏۱۲۰۰ شبکهٔ دارای حفره. | **481/0 · 744/0 · 12/12** |

oracle مستقل Kaiser با سری مثبت Bessel و DFT مستقیم برای β=0, 8.6, 14، بر **27 bin بالاتر از −70 dB** بیشینهٔ خطای مختلط `1.10964e-6` و dB `6.04847e-6` داشت؛ ادعای مقایسهٔ dB همهٔ binهای کف نویز نیست. پنج فیلتر جهش **59/59**، به‌اضافهٔ mutant شناسه **1/1**، و regressionهای انتخابی **85/85** روی snapshot `0cd441f` اجرا شدند. **795** anchor فقط برای یکتایی preflight شدند، نه اجرای ۷۹۵ جهش. suite نهایی pure **481/0**، fake **745/0**، integration و guard **384/384**، metadata WPF ثالث، mirror عضو **30/30**، R162a **54/54**، R282w **7/7** و static **533/533** بود؛ منابع، fingerprint و دستورها در [`AGENT_BUILD_AND_TEST_PLAYBOOK_2026-10-30.md`](AGENT_BUILD_AND_TEST_PLAYBOOK_2026-10-30.md).

**اصلاح هویت و تاریخ:** در commitهای میانی `.386`–`.390`، `BuildInfo.Id` هنوز `.385` مانده بود، با وجود تغییر `Tag` و نسخه؛ در `0cd441f` به `.390` اصلاح و برای هماهنگی هر سه حامل guard افزوده شد. نتایج میانی به‌تنهایی صحت شناسهٔ عنوان را اثبات نمی‌کردند؛ تاریخچه بازنویسی نشد. نسبت‌دادن منطقهٔ زمانی تهران به کاربر در متن تاریخی زیر مستند نبود؛ در اجرای حاضر `2026-11-01 UTC` مشاهده شد و برای کاربر منطقه‌ای فرض نمی‌شود.

کارت واحد [`MANUAL_TESTS.md`](MANUAL_TESTS.md). Windows/WPF/DPI واقعی، ورودی با ownership/provenance و پیوستگی، گزینه‌های 2D و FFT/STFT، Editor/Scope/measurement/MSO و benchmark باقی‌اند. 3D فعلی frame کالیبره یا بازوی ربات نیست؛ telemetry/mirror اثبات ثبت بی‌نقص نیست.

## هفت راند `R282.379` تا `R282.385` — تاریخی

کاربر پس از کارت `.378` گفت «ادامه»؛ نتیجهٔ آن کارت یا پذیرش Windows/برد گزارش نشده است. همهٔ این راندها در Lab موازی و با دادهٔ مصنوعی‌اند؛ SciChart و acquisition تغییر یا جایگزین نشده‌اند.

| راند | تغییر و مرز | pure / fake-WPF / جهش اجرایی |
|---|---|---|
| `.379` | `ProtocolEncoderEngine` محصول، preview یک‌گذر I²C با SCL/SDA؛ ۹۱ word، ساعت ۴۰۰ kHz، ۲۰ bit cell و ۴ cycle. ACK فقط سطح تولیدشده است. | **417/0 · 642/0 · 6/6** |
| `.380` | decoder محصول روی preview تکرارشدهٔ ۸برابری؛ laneهای ENC SCL/SDA و SIM SCL/SDA؛ clean دارای START، آدرس، payload و STOP، seam آدرس هشدار و حذف بایت ناقص دارد. | **428/0 · 649/0 · 10/10** |
| `.381` | snap انحصاری A/B به marker صریح و known در همان lane/منبع/viewport و فاصلهٔ ۱۲ DIP؛ عبور از gap/seam ممنوع، tie زمان زودتر و index اول. | **434/0 · 664/0 · 15/15** |
| `.382` | STFT مصنوعی Rect/Hann/Hamming و Hamming gap؛ مقایسهٔ تمام ۴۸×۳۳ خانه با analyzer؛ DFT مستقل چهار frame و ۳۳ bin محاسبه و مقادیر بالاتر از `-100 dB` را مقایسه می‌کند؛ frameهای ۲۰ و ۲۱ در gap نامعلوم‌اند. | **439/0 · 669/0 · 8/8** |
| `.383` | `3D top/front/side/oblique` مستقل؛ yaw/pitch به‌ترتیب `0/90`, `0/0`, `90/0`, `-35/42`؛ pan/zoom، topology و gap حفظ می‌شوند و gesture پیش از انتشار لغو می‌شود. جهت نمایشی است، نه calibration. | **444/0 · 676/0 · 12/12** |
| `.384` | `Marker first/prev/next` بدون wrap فقط رویدادهای صریح با پوشش محلی معلوم و lane/منبع نمایان را بر اساس زمان، lane و ترتیب ورودی پیمایش می‌کند؛ مقیاس و Y حفظ می‌شوند. پرش می‌تواند از زمان نامعلوم عبور کند و پیوستگی را اثبات نمی‌کند. | **450/0 · 691/0 · 16/16** |
| `.385` | metadata هر guide، `Unspecified`، `SourceRole` یا `DisplayConvention` دارد؛ command/cycle فاقد lane و در TX/SDA قراردادی‌اند، bit role صریح است؛ row بدون lane قراردادی و lane متناقض رد می‌شود. status و snap منشأ را توضیح می‌دهند. | **455/0 · 692/0 · 13/13** |

هر جهش قابل‌کامپایل و با assertion نام‌دار رد شد؛ مجموع هفت فیلتر **80/80** است، نه اجرای تمام جهش‌ها. **735** anchor فقط preflight یکتایی شدند. guardها به‌ترتیب **295، 303، 313، 318، 328، 339 و 350** مورد پاس شدند. regressionهای cycle/bit/marker و UART/I²C جداگانه نیز اجرا شده‌اند. suite پایانی pure **455/0**، fake-WPF **692/0**، guard **350/350**، mirror عضو **30/30**، R162a **54/54**، R282w **7/7** و static **533/533** روی snapshot کد `e57ad20` با fingerprint `4a797ed5c21d6a0d7be80fe4d18f3a7cae237a939f1ebf1ddf6962fb560b1cf1` بود؛ integration و type-check WPF فقط metadata ثالث PASS. لاگ‌ها موقت و جزئیات بازسازی در [`AGENT_BUILD_AND_TEST_PLAYBOOK_2026-10-30.md`](AGENT_BUILD_AND_TEST_PLAYBOOK_2026-10-30.md) است.

`NativeProtocolLaneProvenance.SourceRole` فقط نقش صریح مبدأ است که adapter به lane نمایشی نگاشت می‌کند، نه تأیید سیم یا capture؛ `DisplayConvention` فقدان lane در همان metadata را افشا می‌کند و مقدار پیش‌فرض `Unspecified` است. preview ممکن است idle طولانی را فشرده کند و telemetry/mirror اثبات ثبت بی‌نقص نیست. بازهٔ انتخاب نمایش به مالکیت داده یا measurement دست نمی‌زند. 3D فعلی frame فیزیکی یا قابلیت بازوی ربات نیست.

برچسب `2026-11-01` در `BuildInfo` بر اساس تاریخ محلی تهران است؛ هنگام اجرا تاریخ UTC هنوز `2026-10-31` بود. بیان پیشینِ «تاریخ اشتباه» بدون ذکر منطقهٔ زمانی دقیق نبود؛ تاریخچهٔ commit بازنویسی نشده است. کارت جاری [`MANUAL_TESTS.md`](MANUAL_TESTS.md) و کارهای باقی‌مانده Windows/DPI، دادهٔ واقعی و ownership/provenance، 2D/protocol، FFT/STFT، Editor/Scope/measurement/MSO و benchmark هستند.

## هفت راند `R282.372` تا `R282.378` — تاریخی

کاربر کارت `.371` را به‌طور کلی موفق گفت، نه با لاگ جزئی Windows یا شاهد برد/سرعت. این هفت راند Lab موازی را با fixture مصنوعی گسترش دادند؛ SciChart، مجوز و acquisition محفوظ‌اند.

| راند | تغییر و قرارداد | جهش اجرایی همان راند |
|---|---|---|
| `.372` | مرزهای عمودی frame/bit نیز همانند مرزهای افقی dashed هستند؛ trace دیجیتال solid می‌ماند و clip/filter/gap تغییر نمی‌کند. | **2/2** |
| `.373` | `Bit grid` و `Bit badges` مستقل زیر `Protocol bits` هستند؛ خاموشی master انتخاب زیرگزینه‌ها را نگه می‌دارد و snapshot تازه آنها را reset می‌کند. metadata، trace و شمار suppression دست‌نخورده‌اند. | **8/8** |
| `.374` | cycleهای صریح و با پوشش معلوم به‌ترتیب start/end/lane/index مرتب می‌شوند؛ `Cycle first/prev/next` فقط encoder، فیلتر band/source و laneهای نمایان را می‌پذیرد. X با padding ۱۲٪ هر طرف در fit محدود می‌شود؛ Y و داده حفظ، انتها بدون wrap و رد اتمی است. | **14/14** |
| `.375` | `1/\|Δt\|` فقط اگر فاصله و معکوس finite و مثبت باشند با Hz نشان داده می‌شود؛ فاصلهٔ صفر/نامعتبر `—`، spectrum فقط Δf؛ متن صریحاً مختصات را از measurement جدا می‌کند. | **7/7** |
| `.376` | snap اختیاری A/B فقط به start/end بیت‌های صریح و known همان lane، منبع و بازهٔ نمایان، تا ۱۲ DIP، و تنها با پوشش پیوستهٔ مسیر است. tie زمان زودتر و سپس ترتیب metadata؛ provenance ENC/DEC و label یا حالت free گزارش می‌شود. با edge snap انحصاری است و حذف grid/master آن را disarm می‌کند. | **15/15** |
| `.377` | triad رنگی جهت مثبت محورهای نرمال mesh به yaw/pitch projection همسو است؛ در pan/zoom جای خود را نگه می‌دارد، edge-on نقطه است، در فضای کوچک حذف می‌شود و خاموشی آن مستقل است. calibration یا دستگاه مختصات ربات نیست. | **14/14** |
| `.378` | Hamming، Blackman و FlatTop در کنار Rect/Hann برای دوتن مصنوعی ۱۰۲۴نمونه/۴۸ kS/s به `SpectrumAnalyzer` محصول متصل‌اند؛ ۵۱۳ bin و provenance صریح؛ پنجرهٔ بدون پشتیبانی fixture رد می‌شود. DFT مستقیم مستقل، amplitude و بخش‌های حقیقی/موهومی ۶۵ bin را بررسی می‌کند. | **7/7** |

بر snapshot کد `afadd7b` و پیش از ثبت اسناد، pure **408/0**، fake-WPF **639/0**، guard **290/290**، integration و type-check WPF با metadata ثالث با اصالت مستقل تأییدنشده PASS. ۶۷ جهش جدید و ۶۰ regression انتخابی **127/127** در پنج اجرای فیلترشده با خروج صفر، compile و assertion نام‌دار؛ فهرست **655** anchor فقط preflight است و اجرای همهٔ ۶۵۵ جهش ادعا نمی‌شود. mirror عضو **30/30**، `R162a` **54/54** و `R282w` **7/7**؛ static جامع **533/533** با خروج صفر روی snapshot ثابت پیش از ثبت نتیجه. اثرات، fingerprint، دستورهای بازسازی و محدودیت ابزار در [`AGENT_BUILD_AND_TEST_PLAYBOOK_2026-10-30.md`](AGENT_BUILD_AND_TEST_PLAYBOOK_2026-10-30.md) ثبت‌اند. این شواهد build/اجرای WPF واقعی، دادهٔ برد، calibration، metrology، GPU، سرعت یا برابری SciChart نیستند.

مرز یا عضویت bit از تقسیم span ساخته نمی‌شود؛ metadata ناشناخته، gap و seam ممکن است حتی دادهٔ ظاهراً معتبر را محافظه‌کارانه پنهان کنند. preview محصول می‌تواند idle طولانی را فشرده کند؛ telemetry/mirror شاهد capture بی‌نقص نیست. نمایش ربات/بازوی سبک هدف بلندمدت 3D است، نه قابلیت این راندها. Windows/DPI، ownership/provenance و ورودی واقعی، گزینه‌های بیشتر protocol/FFT/STFT، Editor/Scope/measurement/MSO و benchmark بازند.

## هفت راند `R282.365` تا `R282.371` — تاریخی

کاربر کارت `.364` را به‌طور کلی موفق گفت؛ گزارش جزئی Windows یا شاهد برد/کارایی نداده است. این هفت راند فقط Lab موازی و fixture مصنوعی را گسترش دادند. SciChart، مجوز و acquisition محصول حفظ‌اند؛ این مسیر هنوز جایگزین محصول نیست.

| راند | تغییر و قرارداد | آزمون جهش همان راند روی snapshot پایانی |
|---|---|---|
| `.365` | نوارهای command/cycle/bit روی بخش قابل‌مشاهده با متن وسط‌چین، ارتفاع `min(18, rowHeight×0.12)` و لبه‌های بالا/پایین خط‌چین؛ مرز و متن فقط از metadata صریح و با clipping و سیاست محافظه‌کارانهٔ gap/seam. متن جا‌نشونده حذف می‌شود، نه کشیده یا جعل. | **5/5** |
| `.366` | هر خط معتبر 3D با میانگین ارتفاع دو رأس و ramp ثابت ۳۲رنگ آبی تا قرمز رنگ می‌گیرد؛ `3D colors` رنگ ثابت پیشین را بازمی‌گرداند. راهنمای `norm` یا dB صرفاً مقیاس نمایشی است؛ gap پل نمی‌شود و برچسب جا‌نشونده حذف می‌شود. | **8/8** |
| `.367` | `StftSnapshotPage` از batch حداکثر ۴۸۰۰ frame و FFT توان‌دوی ۸–۴۰۹۶، صفحهٔ حداکثر **128×129** کپی می‌کند؛ اندیس، زمان و edge فرکانس دقیق، بدون interpolation/pooling، و DC/Nyquist clip می‌شوند. caller باید کل منبع را حین کپی ثابت نگه دارد؛ amplitude خطادارِ فاقد محل کل صفحه را نامعلوم می‌کند. | **10/10** |
| `.368` | `STFT 256/1024/4096 PAGE` فقط برای chirp مصنوعی Hann، 48 kS/s و hop=N/2 است؛ ۲۵۶ دارای **132** frame در صفحات **128+4** و gap مصنوعی در frameهای ۱۲۷ و ۱۲۸، دو سایز دیگر ۱۶ frame دارند. تغییر صفحه انتخاب/slice و zoom را reset می‌کند و provenance صفحه را نشان می‌دهد. | **12/12** |
| `.369` | پالت‌های `COOL`, `WARM`, `ENF LAB`, `MAGMA LAB`, `VIRIDIS LAB`, `GRAY` هر یک ۱۶ سطح‌اند؛ نام‌های LAB تقریب نمایشی‌اند نه تطابق رنگ محصول. بازهٔ finite دستی در −۱۰۰۰..۱۰۰۰ dB با حداقل فاصلهٔ 0.000001 و رد اتمی؛ Y برش و رنگ با حفظ zoom X و مقادیر منبع همگام‌اند، gap همچنان rose است. | **12/12** |
| `.370` | `NativeProtocolDetails` نمایش band، bit صریح و marker را مستقل از فیلتر ALL/ENC/DEC/OFF کنترل می‌کند؛ هر دو گذر drawing تابع آن‌اند. trace، metadata، summary و suppression تغییر نمی‌کنند. snapshot پروتکل تازه هر سه را ON و سند بدون guide کنترل‌ها را غیرفعال می‌کند. | **12/12** |
| `.371` | بدون تغییر رفتار، پارس عدد مستقیم شد تا محافظ CS0165 گیر اشتباه ندهد؛ سه getter صرفاً تستی حذف شدند و آزمون مقیاس و هندسهٔ باقی‌مانده را از خروجی رسم می‌سنجد. اعشار فرهنگ جاری و invariant و متن نامعتبر آزموده شد. | **6/6** |

`N=256` همهٔ ۱۲۹ bin را در یک صفحه، `N=1024`‏ ۵۱۳ bin را در چهار صفحه و `N=4096`‏ ۲۰۴۹ bin را در ۱۶ صفحه نمایش می‌دهد. page فقط پنجرهٔ نمایشی است و دادهٔ بیرون آن را نمایش نمی‌دهد؛ این اتصال live/برد، کاهش acquisition یا تضمین ظرفیت محصول نیست. مالکیت bin-centered در Lab با floor-cell محصول تفاوت دارد. از gap و count نمی‌توان بی‌نقص‌بودن capture را نتیجه گرفت. مقیاس 3D کالیبره نیست؛ سرعت، حافظه و rendering واقعی Windows اندازه‌گیری نشده‌اند.

در snapshot `e443ab7` و پیش از ثبت این اسناد، pure **390/0**، fake-WPF **588/0**، guard **255/255**، integration، type-check WPF با metadata ثالث با اصالت مستقل تأییدنشده و type-check چهار target غیر-WPF پاس بودند. ۶۵ mutant راندهای بالا و ۶ mutant قدیمیِ مرتبط **71/71** در ۱۳ اجرای فیلترشده، با کامپایل و assertion نام‌دار گرفتار شدند؛ **588/588** anchor صرفاً preflight شدند، نه اجرای کامل mutation. `verify_checkout.py` با exit صفر CURRENT بود؛ mirror عضو **30/30**، `R162a` **54/54**؛ static جامع **533/533** با exit صفر. fingerprint ثابت فایل‌های tracked پیش/پس `e1a513ba560d91df8fc0bbba94e8d2f499c063ed7af66436097e98526d451afb`؛ جزئیات بازسازی ابزار و hash لاگ در [`AGENT_BUILD_AND_TEST_PLAYBOOK_2026-10-30.md`](AGENT_BUILD_AND_TEST_PLAYBOOK_2026-10-30.md). هیچ‌کدام Windows/WPF واقعی، برد یا measurement نیستند.

بازآزمایی نخست static در snapshot `6c7323d` پس از **201 PASS و 2 FAIL** عمداً ناتمام متوقف شد: محافظ R271a، پارامتر `out value` را به‌علت یک local همنام در متد دیگر به‌اشتباه uninitialized می‌خواند؛ سه getter صرفاً تستی هم در R282w گزارش شدند. مسیر پارس بدون تغییر منطق ساده و getterها حذف شدند؛ تست به جای آن، حفظ خطوط، رنگ و label واقعیِ درخواست رسم بعد از ورودی نامعتبر را بررسی می‌کند. R271a جداگانه PASS، R282w **7/7** و شش mutant جدید **6/6** گرفتار شدند. نتیجهٔ کامل نهایی را صرفاً از خط static بالا بخوانید؛ اجرای متوقف‌شده پاس نیست.

همچنین در پیش‌بررسی R167، enum دارای مقدار ترکیبی `All = Bands | Bits` در مدل عضو اشتباه خوانده می‌شد و روی درخت واقعی **26/28** بود. `cs_member_model.py` اکنون نام سمت چپ initializer را ثبت می‌کند و نام‌های سمت راست را عضو جدید فرض نمی‌کند؛ با fixtureهای مثبت و منفی mirror **30/30** شد. این parser همچنان compiler یا binder کامل C# نیست.

## وضعیت تاریخی `R282.364`

**وضعیت پیشین — پنج راند FFT/STFT، encoder/decoder و 3D در Lab، `R282.360` تا `R282.364`، ۲۰۲۶-۱۰-۳۱:** سورس `SpectrumAnalyzer` و `StftAnalyzer` محصول روی ورودی مصنوعی Hann/Rect و chirp به کار می‌رود؛ preview کامپایلر واقعی UART و decoder واقعی فقط روی شبیه‌سازی داخلی با bitهای دارای metadata صریح، خطای عمدی parity و seam مقایسه می‌شوند؛ 3D مستقلِ سقف‌دار همان STFT مصنوعی را نیز نشان می‌دهد. هیچ bit یا گروه گم‌شده از تقسیم span حدس زده نمی‌شود. pure **376/0**، fake-WPF **539/0**، guard **235/235**، integration و type-check metadata ثالث PASS؛ جهش‌های هدفمند پنج راند **67/67** در اجراهای جداگانه و regression انتخابی **75/75** در پنج اجرا؛ ۵۲۳ anchor یکتا صرفاً preflight هستند و اجرای کامل جهش فعلی ادعا نمی‌شود. static جامع روی snapshot پیش از ثبت اسناد **533/533**؛ `R162a` دارای **54/54** fixture و mirror عضو **28/28**. این‌ها build/اجرای Windows/WPF، دادهٔ برد، calibration، measurement، benchmark یا برابری SciChart نیستند. SciChart و acquisition محفوظ‌اند. کارت کوتاه فقط این مجموعه [`MANUAL_TESTS.md`](MANUAL_TESTS.md)، جزئیات و قیود [`CHART_LAB_SPECTRUM_PROTOCOL_3D_2026-10-31.md`](CHART_LAB_SPECTRUM_PROTOCOL_3D_2026-10-31.md)، ماتریس [`CHART_LAB_FEATURE_MATRIX_2026-10-31.md`](CHART_LAB_FEATURE_MATRIX_2026-10-31.md). اتصال دادهٔ واقعی با مالکیت/provenance و کیفیت gap، گزینه‌های FFT/STFT و protocolهای بیشتر، Editor/Scope/measurement/MSO، Windows/DPI و benchmark باقی‌اند. برای ادامهٔ مسیر آزمایشی، حدود **۶ تا ۱۲ راند دیگر** برآورد مشروط است، نه تضمین هم‌ارزی یا تعداد کل پروژه.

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
