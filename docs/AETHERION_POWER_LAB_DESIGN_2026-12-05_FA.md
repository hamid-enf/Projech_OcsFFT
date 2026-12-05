# طرح محصول و معماری — Aetherion: Power & Motion Laboratory

**تاریخ:** 2026-12-05
**وضعیت:** پوستهٔ یک Instrument، چهار تب، Tap read-only و نخستین مسیر live scalar پیاده‌سازی شده‌اند. پنل مشترک با mapping و scale دستی می‌تواند از یک run فعال Scope، mean/RMS جریان و در صورت نگاشت ولتاژ، RMS/P/S/PF/charge/energy را روی بخش پیوسته محاسبه کند. این نتایج مشروط‌اند؛ محاسبات live اختصاصی چهار تب، هارمونیک/فاز و پذیرش metrology هنوز کامل نیستند. build/runtime این مسیر در محیط فعلی تأیید نشده است.

## 1. تصمیم محصول

نام پیشنهادی و انتخاب‌شده برای ورودی واحد Instrument:

> **Aetherion — Power & Motion Laboratory**
> زیرعنوان فارسی: **رصدخانهٔ توان و حرکت**

چهار ابزار فعلی به چهار Instrument جدا تبدیل نمی‌شوند؛ در یک Instrument و یک پنجرهٔ واحد، چهار فضای کاری/تب خواهند بود:

1. **Power Profile** — جریان، توان و انرژی مصرفی، حالت‌های کاری و مقایسهٔ A/B.
2. **AC Analyzer** — توان AC تک‌فاز، شکل‌موج، فازور، هارمونیک و گذراها.
3. **Polyphase & Efficiency** — چندفاز، مؤلفه‌های توالی، عدم‌تعادل و راندمان.
4. **Motor & Motion** — توان مکانیکی، RPM، گشتاور، تحلیل order و ارتعاش.

**Live از ADC منبع اصلی تجربه است.** فایل، replay و import/export به‌عنوان مسیرهای مکمل باقی می‌مانند و باید از همان قرارداد داده و موتور محاسباتی live استفاده کنند؛ فایل نباید حالت پیش‌فرض یا هویت محصول شود.

## 2. یافته‌های کد موجود

- `WorkbenchInstruments.All` اکنون یک ورودی `Aetherion` دارد؛ چهار ID قدیمی برای workspace/automation حفظ شده و به ID یگانه resolve می‌شوند. tier آن `LiveTapOrSerial` است، اما badge به‌تنهایی مدرک منبع سخت‌افزاریِ run یا آماده‌بودن metrology نیست.
- منوی `MainWindow` یک ورودی دارد و factory یک `PowerLaboratoryWindow` با چهار تب می‌سازد. چهار UI قبلی به `UserControl`های lazy-loaded تبدیل شده‌اند؛ منطق فعلی و cancellation jobهای پنجره‌های Power حفظ شده و با بسته‌شدن پنجرهٔ میزبان retire می‌شوند.
- Aetherion header جاری `ScopeTapHub` را نمایش می‌دهد و دکمهٔ Scope همان Oscilloscope موجود را باز می‌کند. پنل `LIVE MAP` فقط با شروع صریح کاربر، یک `PowerLiveStreamRunner` با cursor مستقل می‌سازد؛ worker بلوک‌های planar را بیرون UI thread مصرف می‌کند و هیچ session/store/device را در اختیار UI نمی‌گذارد یا lifecycle Scope را تغییر نمی‌دهد. mapping کانال و scaleها دستی و مشروط‌اند.
- تحلیل اختصاصی هر چهار View همچنان file-driven است: پروفایل جریان از `.enfcap`، تحلیل AC با فایل V و I جدا، تحلیل چندفاز با ورودی‌های capture و تحلیل موتور با فایل tach/vibration. پنل مشترک Aetherion اکنون scalarهای پایهٔ time-domain را live محاسبه می‌کند، اما هنوز به classifier/segmentهای Profile، تحلیل AC طیفی، topology چندفاز/بازده یا order tracking موتور وصل نشده است؛ replay مشترک نیز انجام نشده.
- هستهٔ محاسباتی قابل بازاستفاده وجود دارد: `PowerProfiler`, `PowerAnalysis`, `PolyPhaseAnalysis`, `EfficiencyAnalysis`, `RpmAnalysis` و `OrderWaterfall`. این APIها عمدتاً روی آرایه/بلوک‌های capture کار می‌کنند؛ به‌روزرسانی افزایشی و پیوسته برای جریان بلندمدت باید جداگانه طراحی شود.
- مسیر Scope زنده از قبل یک مالک اتصال دارد: Scope/BoardSession دستگاه را باز می‌کند و Windowهای تحلیل‌گر نباید `EnfDevice` دیگری بسازند. `ScopeTapHub` با `Subscribe()` مشترک، دادهٔ Scope را برای مصرف‌کننده‌ها در دسترس می‌گذارد. Header آن نرخ مؤثر، تعداد کانال، حالت rolling/triggered، واحدها و `AcquisitionProvenance` را حمل می‌کند.
- `ScopeTapHub` یک ring مستقل برای هر کانال با ظرفیت `524,288` نمونه دارد و تنها وقتی مصرف‌کنندهٔ Tap فعال است feed می‌شود. در ring فعلی، این ظرفیت در 2 MS/s تقریباً **0.262 s** تاریخچهٔ هر کانال است؛ برای 3 کانال حدود **12 MiB** دادهٔ double فقط برای ringها. این ring برای short-tail و consumer polling مناسب است، اما خودش تضمین ذخیره‌سازی بلندمدت یا هم‌زمانی metrology-grade نیست.
- `ScopeTapHub` APIهای per-channel دارای cursor و گزارش hole/overflow دارد؛ snapshot چندکانالهٔ Planar هم در سرویس موجود است، اما برخی helperهای MSO داخلی‌اند و snapshot scratch آن مسیر به 65,536 نمونه محدود است. برای پردازش پیوسته و جفت‌سازی چندکاناله نباید صرفاً به snapshot نمایشی تکیه کرد.
- زیرساخت planar قوی‌تر در Core موجود است: `PlanarLiveSession`، `PlanarAcquisitionStore` و `TryCopySynchronizedContiguousSegment` امکان خواندن بخش پیوستهٔ همهٔ planeها از یک cursor مشترک و اعلام gap/overflow/rate را فراهم می‌کنند. اکنون `PlanarLiveReadOnlyTap` و cursorهای مستقل، بلوک‌های owned را از مسیر `ScopeTapHub.LivePlanarReadOnlyTap` در اختیار مصرف‌کننده می‌گذارند؛ مصرف‌کننده نه session/store/device را می‌گیرد و نه cursorهای `PlanarChannelStreamSource` را جلو می‌برد. Start/Stop و مالکیت اتصال همچنان فقط در Scope/BoardSession است.

### پیامد مهم ظرفیت کانال

فرض موقت UDP **سه کانال در 2 MS/s** مربوط به آزمایش شبکه است و هنوز اعتبارسنجی بلندمدت یا نهایی نیست. علاوه بر آن، این تعداد کانال به‌تنهایی برای همهٔ workflowها کافی نیست: مثلاً اندازه‌گیری کامل 3V3I به شش waveform هم‌زمان نیاز دارد؛ آزمون موتورِ راندمان نیز به ورودی‌های torque/speed در کنار توان الکتریکی نیازمند است. برای هر topology باید تعداد و هم‌زمانی کانال لازم preflight شود؛ رابط کاربری نباید اندازه‌گیریِ ناقص را به‌صورت نتیجهٔ کامل نشان دهد.

## 3. استانداردها و بازار: چه چیزی را باید از آن‌ها بیاموزیم

این فهرست برای تعریف کمیت‌ها و طراحی آزمون است، نه ادعای انطباق محصول:

- **IEEE 1459-2025** کمیت‌ها و نمادگذاری توان را برای شرایط سینوسی/غیرسینوسی و متعادل/نامتعادل تعریف می‌کند و به دورهٔ مشاهدهٔ اندازه‌گیری نیز می‌پردازد: [صفحهٔ IEEE](https://standards.ieee.org/ieee/1459/7578/).
- **IEC 61000-4-30:2025** (با نسخهٔ اصلاح‌شدهٔ 2026-07 در صفحهٔ IEC) روش‌های اندازه‌گیری کیفیت توان در شبکه‌های 50/60 Hz و کلاس‌های A/S را پوشش می‌دهد؛ خود صفحه اثر transducerها را می‌پذیرد اما جزئیات آن‌ها را کامل مشخص نمی‌کند: [صفحهٔ IEC](https://webstore.iec.ch/en/publication/71611). **IEC 62586-2** آزمون‌های عملکرد و عدم‌قطعیت ابزارهای کیفیت توان را پوشش می‌دهد [3](https://webstore.iec.ch/en/publication/71255) و **IEC TS 62586-3:2025** مرجع مرتبط با نگهداری/کالیبراسیون است [5](https://webstore.iec.ch/en/publication/85314).
- **IEC 61000-4-7** مرجع روش اندازه‌گیری هارمونیک/بین‌هارمونیک در برق 50/60 Hz است؛ صفحهٔ IEC نسخهٔ تجمیعی فعلی و آماده‌سازی نسخهٔ بعدی را فهرست می‌کند. پیش از پیاده‌سازی پروفایل استاندارد باید وضعیت نسخه دوباره بررسی شود: [صفحهٔ IEC](https://webstore.iec.ch/en/publication/4226).
- **IEC 60034-2-1:2024** روش‌های آزمون تلفات/راندمان ماشین‌های گردان را معرفی می‌کند: [IEC](https://webstore.iec.ch/en/publication/67756). **IEC 60034-2-3:2024** برای موتور AC تغذیه‌شده از مبدل، نقاط بار و رویهٔ interpolation اهمیت دارد: [IEC](https://webstore.iec.ch/en/publication/67758). **IEC 60034-30-1:2025** کلاس‌های راندمان موتورهای AC خطی را فقط در دامنهٔ تعریف‌شدهٔ خودش پوشش می‌دهد: [IEC](https://webstore.iec.ch/en/publication/91195). **IEEE 112-2017** رویهٔ آزمون و گزارش موتور/ژنراتور القایی چندفاز را تعریف می‌کند: [IEEE](https://standards.ieee.org/ieee/112/4807/).
- برای ارتعاش، **ISO 13373-2:2016** روش‌های پردازش، تحلیل و ارائهٔ دادهٔ ارتعاش را شرح می‌دهد [1](https://www.iso.org/standard/68128.html). **ISO 13373-9:2026** روش‌های عیب‌یابی ارتعاشی موتور را مشخص می‌کند و صریحاً ولتاژ/جریان را جایگزین اندازه‌گیری ارتعاش نمی‌داند [4](https://www.iso.org/standard/86668.html). **ISO 20816-3:2026** ارزیابی ارتعاش پهن‌باند ماشین‌های صنعتی را در دامنهٔ تعریف‌شدهٔ خود پوشش می‌دهد: [ISO](https://www.iso.org/standard/89922.html).
- نمونه‌های صنعتی نشان می‌دهند workflow واقعی به شکل‌موج و چند ورودی هم‌زمان، تحلیل هارمونیک، ورودی موتور و ثبت نتیجه نیاز دارد: [Yokogawa WT5000](https://tmi.yokogawa.com/solutions/products/power-analyzers/wt5000/). برای نقشهٔ راندمان/تلفات، روش عملی شامل torque و RPM و نقاط سرعت/بار است: [یادداشت کاربردی Hioki](https://www.hioki.com/us-en/learning/applications/detail/id_n1267612). برای پروفایل DC، [Joulescope JS220](https://docs.joulescope.com/en/products/js220/datasheet.html) نمونه‌ای از ولتاژ/جریان هم‌زمان در 2 MS/s و محاسبهٔ power/energy/charge است.

**قید محصول:** ارجاع به استاندارد، برچسب «IEC/IEEE/ISO compliant» نمی‌سازد. چنین ادعایی به تعریف دقیق window/aggregation، توپولوژی اتصال، transducer، کالیبراسیون، traceability، uncertainty budget و آزمون تطبیق‌پذیری نیاز دارد.

## 4. معماری UI/UX پیشنهادی

### قاب واحد

- **نوار بالایی:** وضعیت منبع `ADC LIVE / REPLAY / FILE`, شناسهٔ run، نرخ نمونه‌برداری مؤثر، حالت acquisition، کانال‌های فعال، `Arm / Start / Hold / Stop`, علامت‌گذاری رویداد، `Record` و export. Replay و file ورودی‌های ثانویه‌اند؛ شروع پیش‌فرض به اتصال live راهنمایی می‌کند.
- **پیش‌بررسی مشترک (Preflight):** mapping کانال به V/I/Torque/Speed/Vibration، topology، واحد، probe/sensor ratio، جهت و قطبیت، deskew، محدودهٔ مجاز و وضعیت کالیبراسیون. اگر تعداد کانال، هم‌زمانی یا کیفیت داده کافی نباشد، تب مربوطه disabled/conditional می‌شود و علت روشن دارد.
- **نوار شواهد اندازه‌گیری:** source واقعی (ADC یا synthetic یا file)، representation و provenance، واحدها، effective rate، window، gap/overflow، sensor/calibration profile و کیفیت sync. اتصال بودن board به‌تنهایی proof منبع سخت‌افزاریِ run نیست؛ باید run جاری بررسی شود.
- **چهار تب در همان پنجره:** `Profile`, `AC`, `3-Phase & Efficiency`, `Motor`. Context مشترک شامل منبع، کانال‌ها، تنظیمات capture، رویدادها و provenance است. پنجره‌های فعلی باید به ماژول/View قابل‌استفاده در shell تبدیل شوند؛ Windowهای جدا نباید داخل تب‌ها دوباره ساخته شوند.

### محتوای تب‌ها

**Profile**
- نمودار هم‌زمان V/I/P، مقدار لحظه‌ای و متوسط، charge و energy با پوشش زمانی و نشانگر gap.
- طبقه‌بندی state با مرزهای نام‌دار، hysteresis و dwell/debounce، نمایش dwell time، تعداد transition، درصد unclassified و histogram/distribution.
- رخدادهای inrush/wake/sleep، مقایسهٔ baseline/candidate با تنظیمات و نسخهٔ profile یکسان، و برآورد عمر باتری با مدل رویداد و فرضیات آشکار.

**AC**
- Waveform چندکاناله، RMS/average، frequency و phase، phasor، مقدار cycle-by-cycle و trend.
- P, Q, S, true PF و displacement PF با تعریف روشن؛ جدول هارمونیک/بین‌هارمونیک و trend؛ رخدادهای sag/swell/interruption، inrush و transient با pre-trigger/post-trigger.
- فرکانس/phase tracking برای سیگنال drifting؛ انتخاب window و aggregation در خود recipe. حدود و نتایج «مشروط به روش اجرا» نمایش داده شوند، نه نشان تاییدیه.

**3-Phase & Efficiency**
- انتخاب صریح 3P3W/3P4W و سیم‌بندی؛ per-phase و total P/Q/S/PF، neutral/residual، sequence مثبت/منفی/صفر، unbalance، phasor و Clarke/Park dq با مرجع زاویهٔ قابل‌ردیابی.
- workflow راندمان 2V2I/3V3I موجود، به‌علاوهٔ روش‌های آزمونِ مشخص‌شده؛ ورودی و خروجی باید هم‌زمان و در بازهٔ زمانی سازگار اندازه‌گیری شوند.
- نمودار روند و نقشهٔ راندمان برحسب بار/سرعت، و breakdown تلفات فقط وقتی ورودی‌ها و مدل لازم حاضر باشند.

**Motor & Motion**
- RPM از tach/encoder با pulses-per-revolution و quality/gap؛ torque و mechanical power؛ هم‌ترازی ورودی مکانیکی و الکتریکی؛ order amplitudes/phase و order waterfall/Campbell plot.
- Vibration time waveform/spectrum/overall و bearing/gearbox features فقط وقتی accelerometer مناسب، محور/نصب، حساسیت، واحد و کالیبراسیون ثبت شده باشند. ولتاژ/جریان تنها جایگزین سنسور ارتعاش نمی‌شود.
- نقشهٔ η برحسب speed/torque و روند thermal/load فقط با ورودی واقعی/مستند.

**Offline Twin / simulation** در صفحهٔ اصلی ابزار حرفه‌ای نباشد؛ اگر حفظ می‌شود به بخش `Simulation & Validation` منتقل شود، پیش‌فرض خاموش باشد و هرگز با live/ADC یکسان نمایش داده نشود.

## 5. محاسبات و قرارداد نتیجه

### جریان نمونه و کمیت‌های پایه

برای دادهٔ هم‌زمان و پیوسته با فاصلهٔ نمونه `Δt`:

- `p[n] = v[n] · i[n]`
- `P̄ = Σ p[n] / N`
- `V_rms = sqrt(Σ v[n]² / N)`, `I_rms = sqrt(Σ i[n]² / N)`
- `S = V_rms · I_rms`, `PF_true = P̄ / S` (در `S=0` نامعتبر/تعریف‌نشده، نه صفر ساختگی)
- `Q₁ = V₁,rms · I₁,rms · sin(φ₁)` برای مؤلفهٔ fundamental؛ Q و توان غیر‌فعالِ ناشی از distortion نباید با یک فرمول سادهٔ `sqrt(S²−P²)` یکی فرض شوند.
- انرژی و بار الکتریکی با انتگرال‌گیری روی دادهٔ واقعی: `E = Σ v[n]i[n]Δt`, `Q_charge = Σ i[n]Δt`. روش انتگرال‌گیری و window باید در metadata ثبت شود.

در live، خروجی هر پنجره باید حاوی **مقدار + واحد + بازهٔ زمانی + channel map + روش + تعداد نمونه + وضعیت کیفیت/provenance** باشد. اگر window از gap، تغییر نرخ، تغییر calibration یا تغییر تنظیمات عبور کند، یا باید جداگانه segment شود یا نتیجهٔ آن window invalid شود؛ نباید با صفر/نمونهٔ مجاور پر شود.

### راندمان و موتور

- `η = P_out / P_in` فقط در صورت مثبت/معتبر بودن توان ورودی و داشتن هم‌زمانی و قرارداد علامت روشن.
- برای محور مکانیکی: `P_mech = τ · ω = τ · 2π · RPM / 60` و `η_mech = P_mech / P_electrical_in`؛ torque و RPM باید از سنسور/encoder یا منبع مشخص‌شده بیایند.
- `η > 100%` یا تغییر جهت توان به‌صورت anomaly/regen/invalid بررسی شود؛ مقدار را clamp نکنیم.
- برای state profile از hysteresis و debounce استفاده شود تا نویز مرزی transition کاذب نسازد. state و event boundary باید از blockی به block بعدی پایدار بماند.

### کالیبراسیون و uncertainty

هر run باید دست‌کم این metadata را نگه دارد: مدل/شناسهٔ sensor و probe، gain/offset، واحد، transfer ratio، phase response/deskew در صورت وجود، تاریخ/شناسهٔ کالیبراسیون، نرخ/representation ADC، mapping فازها، topology، طول پنجره، event markers و gap/overflow. uncertainty budget به‌تدریج باید سهم ADC/timebase، سنسور، gain/offset، phase error، sync/deskew، نویز/quantization و repeatability را نشان دهد؛ در PF پایین اثر خطای فاز می‌تواند غالب شود. خروجی `conditional`/`estimated`/`validated` باید با شواهد تعریف شود و «بدون gap گزارش‌شده» به معنی «اثبات پیوستگی» نیست.

## 6. مسیر داده و طراحی CPU-low

### مسیر پیشنهادی

```text
BoardSession / ADC
  → Scope (تنها مالک device session)
  → PlanarLiveSession + PlanarAcquisitionStore (common sample index, maps, gap ledger)
  → ScopeTapHub.LivePlanarReadOnlyTap → per-consumer cursor (aligned contiguous blocks)
  → read-only PowerMeasurementSource (future adapter)
  → PowerStreamProcessor (worker thread, incremental accumulators)
  → immutable compact snapshots
  → UI (coalesced Dispatcher, bounded-rate updates)
```

`ScopeTapHub` برای subscribe/cursor، live waveform و history کوتاه مفید است؛ آزمایشگاه نباید device را دوباره باز کند. برای single-channel/short-tail می‌توان از ring فعلی شروع کرد، اما برای multi-phase متریک مسیر نهایی باید blockهای هم‌تراز را از store مشترک بخواند. App-service باید ownership را حفظ کند: آزمایشگاه فقط Tap/reader handle می‌گیرد و `PlanarLiveSession` را dispose یا mutate نمی‌کند.

### قرارداد read-only فعلی (بدون PowerStreamProcessor)

- Scope پس از `RunStarted` همان `PlanarLiveSession` خودش را به `ScopeTapHub` معرفی می‌کند. Hub فقط `PlanarLiveReadOnlyTap` را منتشر می‌کند؛ public API نه session، نه store، نه device و نه `PlanarChannelStreamSource` را در اختیار مصرف‌کننده نمی‌گذارد.
- `CreateReader()` برای هر consumer یک cursor مستقل در لبهٔ جاری (`PublishedG`) می‌سازد. `TryRead(maxCount)` در هر بار حداکثر 65,536 نمونه می‌گیرد و از کپی owned با cursor مشترک store استفاده می‌کند؛ آرایه‌های plane از block بیرون داده نمی‌شوند، فقط sample access یا کپی به حافظهٔ مصرف‌کننده ممکن است.
- هر block شامل run ID، start index، تعداد نمونه، نرخ خودِ store، hardware-map و Scope-channel mapping هر plane، skipped samples/gap events، overflow، `GapAfter`, estimated-index و شمارنده‌های ingress است. بلوک در مرز gap و نرخ قطع می‌شود؛ تغییر نرخ پذیرفته‌شده در block بعدی با نرخ تازه دیده می‌شود. reset store یا تغییر کالیبراسیون tap را retire می‌کند؛ Stop/Run جدید از مسیر Hub نیز آن را invalidate می‌کند.
- مقادیر از hardware map ذخیره‌ساز عبور کرده‌اند، اما Scope vertical conditioning و acquire-mode reshaping روی آن‌ها اعمال نشده است. نرخ block از planar store می‌آید و با نرخ احتمالی stream پردازش‌شدهٔ FFT یکی فرض نمی‌شود. هیچ‌یک از این metadataها اثبات پیوستگی فیزیکی، traceability کالیبراسیون یا هم‌زمانی phase در سطح metrology نیست.
- پنل مشترک Aetherion با Start صریح، map کانال و scale کاربر، reader مستقل می‌سازد و از بلوک‌های bounded اندازه‌گیری‌های scalar تجمعی را محاسبه می‌کند؛ gap، overflow، index تخمینی، تغییر نرخ/run/calibration epoch در metadata باقی می‌مانند و جمع‌زن در مرزها reset می‌شود. این فقط time-domain MVP است؛ محاسبات per-module، frequency/phase/harmonics و metrology proof ندارد. آزمون synthetic برای Tap و processor به `NextGenAnalogEngineTests` افزوده شده است. در این محیط .NET compiler/runtime و دستگاه واقعی موجود نیستند، پس build، اجرای self-test و آزمون سخت‌افزاری تأیید نشده‌اند.

### سیاست پردازش

- ingestion و math بیرون UI thread؛ پردازش block-based و افزایشی، نه ساخت آرایهٔ کل run.
- هر block با absolute start index، sample rate، run/config epoch، channel map، calibration/provenance و gap/overflow همراه باشد. Cursor و gap ledger تنها منبع پیشرفت‌اند.
- محاسبات scalar مانند `Σv²`, `Σi²`, `Σvi`, charge و energy در یک عبور O(N) جمع شوند. برای توان/هارمونیک، تحلیل طیفی روی پنجرهٔ cadence‌دار انجام شود، نه روی هر packet یا هر frame نمایش.
- فقط بافرهای محدود و reusable؛ برای طول‌عمرهای بلند دادهٔ خام را async به recorder بسپار. صف پر یا cursor عقب‌افتاده باید drop/gap قابل‌مشاهده بسازد، نه اینکه acquisition را block کند یا داده را silently دور بریزد.
- display reduction فقط برای رسم است: envelope از min/max یا bucketهای محدود؛ هرگز آن را ورودی محاسبهٔ P/energy/THD یا مبنای ادعای metrology نکنیم.
- به‌روزرسانی عددها با نرخ محدود و coalesced (مثلاً 10–20 Hz)، رسم حداکثر متناسب با refresh UI (حدود 30 Hz). UI نباید event/Dispatcher call به ازای هر نمونه بسازد.
- برای هر run، CPU time، worker backlog، GC/allocation، ring/store overrun، gap count و تعداد نمونهٔ پردازش‌شده log/نمایش شوند. سقف/هدف CPU را پس از benchmark روی دستگاه هدف تعیین کنیم؛ پیش از اندازه‌گیری واقعی عدد کارایی قطعی وعده ندهیم.

### وضعیت 3 کانال / 2 MS/s

در مسیر double فعلی ScopeTapHub، سقف payload خامِ ورودی 3×2 MS/s حدود **48 MB/s** پیش از copyهای دیگر است. خود ring فقط حدود یک‌چهارم ثانیه را نگه می‌دارد، پس برای logging طولانی باید recorder/worker cursor درست طراحی شود. پذیرفتن این نرخ فعلی برای UDP را نتیجهٔ soak test تلقی نمی‌کنیم: soak چنددقیقه‌ای/چندساعته، loss/overflow، تغییر شرایط شبکه، مصرف CPU/GC و restart/stop آزمایش جداگانه‌اند.

## 7. نقشهٔ پیاده‌سازی و دروازه‌های پذیرش

1. **قرارداد منبع و پیش‌بررسی — API synthetic پیاده شده، پذیرش کامل باز است:** `PlanarLiveReadOnlyTap` و cursorهای مستقل برای blockهای هم‌زمان، metadata gap/overflow/rate و retire شدن epoch؛ آزمون synthetic به SelfTest افزوده شد ولی به‌علت نبود .NET runtime هنوز اجرا نشده است. تست روی منبع واقعی، soak و صحت metrology همچنان در انتظارند؛ مالکیت BoardSession تغییر نکرده است.
2. **ادغام سطح Workbench — پوسته و discovery انجام شد:** یک ID و یک entry با نام Aetherion؛ alias شناسه‌های قدیمی برای workspace/bookmarkها؛ factory واحد و window واحد؛ چهار View داخلی؛ وضعیت Scope و وجود Tap read-only از run header خوانده می‌شود. Aetherion هنوز block مصرف نمی‌کند و محاسبات live file-driven باقی‌اند. badge ثابت Workbench به‌تنهایی وضعیت داده را تعیین نمی‌کند.
3. **Live MVP — نخستین زیرمرحله انجام‌شده:** پنل مشترک فعلی mapping/scale صریح و accumulator محدود برای mean/RMS/P/S/PF/charge/energy دارد و gap/epoch را به‌عنوان مرز segment نشان می‌دهد. باقی مرحله: اتصال این snapshot به نمودار و state bands پروفایل و تحلیل AC پنجره‌ای (frequency/phase/harmonics)، preflight سنسور/topology، envelope، raw record و stop/replay. نتایج ناقص در gap/config boundary نباید پیوسته جلوه داده شوند.
4. **چندفاز و راندمان:** topology-aware input mapping، حداقل کانال/هم‌زمانی، sequence/unbalance، دو روش ورودی/خروجی، سپس load-point/efficiency map.
5. **موتور و metrology:** torque/speed و vibration ورودی‌های مستقل، order/waterfall live، calibration/uncertainty ledger، گزارش repeatable و استانداردهای آزمون.
6. **سخت‌سازی بلندمدت:** soak و fault injection، شناسهٔ gap، channel drop، CPU/GC، recorder throughput، restart/stop و consistency live-vs-replay. نرخ UDP سه‌کاناله تا عبور از این مرحله فقط «فرض پذیرفته‌شده برای ادامهٔ آزمایش» است.

**پذیرش اولیهٔ هر نتیجهٔ live:** یکسانی run/config epoch، نرخ مؤثر شناخته‌شده، واحد و map معتبر، تعداد نمونهٔ واقعی، پنجرهٔ پیوستهٔ بدون hole شناخته‌شده، دادهٔ waveform مناسب برای متریک، و ثبت روش/metadata. اگر هر شرط برقرار نباشد، نرم‌افزار باید مقدار را مشروط یا invalid علامت بزند، نه اینکه آن را به‌ظاهر قطعی نمایش دهد.
