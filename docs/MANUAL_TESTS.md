# ENF OcsFFT — Manual Test Protocol

**ENF directive (2026-09-20, standing):** every time a manual test is asked
for, the request comes as a numbered card — exact steps, exact commands, the
EXPECTED result of each step, nothing else. Never a tangled wall of prose.
If a step's result differs from the expectation, report that step number
and what appeared instead.

## The self-test paste rule (ENF directive)

- `Failed: 0` → reply only "green <passed>/0".
- Failures → copy ONLY the `FAILURES (...)` block at the end of the log
  (between the last two `====` separator lines) and paste that back.
  Never paste the full log — it wastes tokens.

## Current card — R269 (the units + trust round — the SI time axis, the raw math seed, the opt-in cursors, the loud rate window, the rolling single, the trigger map, the cleaned QUALITY/ENOB; ~35 minutes)

**What changed, in one breath:** **(۱) محور X اسکوپ واحد گرفت** — هر خط شبکه مقدارش را با واحدمش می‌نویسد (2 ms، 500 µs…)؛ در X-Y عنوان‌ها ولت می‌شوند. «از این خونه تا اون خونه چقدر» را از خود شبکه بخوان. **(۲) ریشهٔ X مچ در rolling پیدا شد:** بذر لنگر موقعیت فرمول از شمارندهٔ چارت می‌آمد که زیر sinc ×۲/×۴/×۸ متورم و در مودهای نمایشی فریز می‌شود → trace می‌رفت «اون آخر». حالا بذر از شمارندهٔ خام pump می‌آید. **(۳) کرسرهای A/B طیف اختیاری شدند** — تیک «A/B cursors» (پیش‌فرض خاموش) آنها را برمی‌گرداند. **(۴) IFFT قشنگ‌تر:** نارنجی (جواب) ۲ پیکسل توپُر، فیروزه‌ای (مرجع) نازک — در نمای F خط‌چین. **(۵) حلقهٔ live دیگر بی‌صدا نمی‌ماند:** اسکوپ استاپ شده / کانال موردنظر در run نیست / «ring holds X of Y samples» — هر حالت انتظار خودش را با پیشرفتش می‌گوید. **(۶) ENOB قابل‌اعتماد:** ریشهٔ اعداد عجیب (۰٫۰۲ بیت در 14-bit!) دامنک/رختونِ تُن خارج از bin و نشت DC حذف‌نشده بود که همه‌اش «نویز» حساب می‌شد. حالا QUALITY روی طیف تمیزشده اندازه می‌گیرد و می‌گوید چه چیزی را کنار گذاشته؛ تست کنسولی جدید موتور را پین می‌کند (سینوس کوانتیزه‌شدهٔ 10 بیتی → ENOB ≈ 10؛ پایین‌تر از پلاک = زنجیرهٔ آنالوگ، نه ریاضی). **(۷) پنجرهٔ نرخ برد بلند:** 1k/2k/3k همیشه زیر کف 3.7 kS/s برد بود («4 کیلو شد بالاخره» دقیقاً بالای کف!) — حالا Run با پیام روشن رد می‌کند و می‌گوید کار فرکانس-پایین نرخِ پایین نمی‌خواهد (bin = fs/N). **(۸) سینگل در rolling:** فریزِ پنجرهٔ زنده (یا از حالت استاپ: یک پنجره بگیر و خودش بایستد). **(۹) تریگر از داخل فرانت‌اند رد می‌شود:** جعبهٔ سطح با ولت نمایشی حرف می‌زند، مقایسه‌گر روی پین خام است — نگاشت خودکار در همهٔ مسیرهای capture (تست کنسولی: 500V نمایشی → 4.15V پین). **(۱۰) پروندهٔ STFT بسته شد** (حکم شما).

| # | Action | Expected |
|---|--------|----------|
| 0 | Pull → close the exe → **Rebuild** | builds clean |
| 1 | `tests\\run-tests.bat` | `Passed: 2775   Failed: 0` (۲ تست جدید: نگاشت معکوس فرانت‌اند + قانون ENOB) — **R269a**: ترتیب بلاک تست اصلاح شد (قبل از declare شدن hvChan نشسته بود) |
| 2 | **واحد محور:** اسکوپ را در rolling ببین؛ به X-Y سوییچ کن | خطوط شبکهٔ X مقدار+واحد دارند (SI)؛ در X-Y عنوان‌ها ولت می‌شوند |
| 3 | **مچ در rolling:** فرمول math را وسط run بده (با sinc ×2 و بدون آن)؛ Pos Y مچ را بالا بکش | trace مچ از همان لحظه روی کانال‌ها می‌نشیند — نه «اون آخر»؛ Pos X دیگر برای دیدنش لازم نیست |
| 4 | **کرسرها:** در FFT تیک A/B cursors را خاموش/روشن کن | پیش‌فرض: خط‌ها نیستند؛ با تیک برمی‌گردند و Δf می‌دهند |
| 5 | **IFFT:** Apply Mask کن و نمای F و t را ببین | نارنجی توپُرِ ضخیم (جواب) + فیروزه‌ای نازک (مرجع؛ در F خط‌چین) |
| 6 | **حالت‌های live:** mask بزن، اسکوپ را Stop کن؛ کانال live را عوض کن | هر حالت با پیام روشن می‌گوید چرا منتظر است («ring holds X of Y») — دیگر فریز بی‌توضیح نیست |
| 7 | **ENOB:** همان سناریوی 14-bit/10-bit خودت را تکرار کن (با/بدون Remove DC) | عدد ENOB حالا معنادار است و خط assumption می‌گوید DC/دامنک کنار گذاشته شده؛ با Remove DC بهترین عدد |
| 8 | **نرخ پایین:** دیال را روی 1k/2k/3k بگذار و Run | ردِ روشن با نام پنجرهٔ برد (3.7k..2M) و توضیح bin = fs/N |
| 9 | **سینگل rolling:** وسط run رولینگ Single بزن؛ از حالت استاپ هم امتحان کن | running: پنجره همان‌جا فریز می‌شود؛ stopped: یک پنجره می‌گیرد و خودش می‌ایستد |
| 10 | **تریگر با فرانت‌اند:** CH1 را scale=200/offset=−330 کن، سطح تریگر 0V بده | تریگر درست می‌گیرد (جعبه ولت نمایشی است؛ مقایسه‌گر خودش روی مقیاس پین می‌رود) |
| 11 | **برای راند بعد:** هر چیزی از این راند که روی بنچت درست نبود + شروع R270 (بازسازی کیفیت IFFT/DSP طبق حکم قبلی) | گزارشت سرآغاز R270 است |

**Known open, honest list:** BUG-015 (RMS drift), BUG-019 (closed as CONFIRMED), the 100k pull-rate question, the 200 ms question, forensic FPS §14 (F9), **R270 = the IFFT/DSP QUALITY rework + هر چیز از این راند که درست نبود**. **STFT: بسته شد (R269).**

---

## Previous card — R268 (the pair/single round — Pos Y in divisions, the MATH pair, the Single fix, the cross-mode fresh slate, the first-check overview, the dashed before, the always-ENOB)

**What changed, in one breath:** **(۱) جفت‌موقعیت کامل شد** — Pos Y حالا مثل Pos X بر حسب **دیویژن** حرف می‌زند (±۵ دیو، گام ۰٫۱؛ ولتاژش را V/div خودِ کانال می‌سازد؛ اسلایدر قدیمی ±۵V همان مکانیزم بود ولی شبیه نیمهٔ Y دیده نمی‌شد). ریداوت هر دو را می‌گوید: «2.50 div (1.25 V)». AutoScale هم همان‌جا می‌نشد. **(۲) مچ هم جفتش را گرفت:** Math Pos Y (div با V/div خود مچ) + **Math Pos X (div)** جدید — در Rolling هم زنده (re-anchor روی mirror)، آفست فقط روی نمایش می‌نشیند، نه روی هم‌ترازی مچ (قانون BUG-016 دست‌نخورده). **(۳) سینگل درست شد:** بعد از پایان تک‌کاپچر، پنجره دوباره روی صفحه assert می‌شود — دیگر لازم نیست با تیک اوورویو بازی کنی. **(۴) قانون slate تازه:** ریشهٔ «بعد از رولینگ، تریگر خیلی سنگین می‌شود» پیدا شد — رولینگ روی هر خط یک سری FIFO پر و mirror پُر جا می‌گذاشت و مود تریگر هر فریم داده‌های کهنه را دوباره رندر می‌کرد؛ حالا هر run تریگر با ClearAll شروع می‌شود (همان حالت اپ تازه که سریع بود). **(۵) تیک اول اوورویو (پنجرهٔ FFT) درست شد:** ریشه — استریپ داخل canvas عرض-صفر «می‌کشید»، پرچم dirty را می‌خورد و تایمر تا تیک دوم بی‌کار می‌ماند. **(۶) هر دو سیگنال روی چارت طیف، خوانا:** ریشهٔ «فقط رنگش عوض می‌شود» — هر دو همیشه کشیده می‌شدند ولی فیروزه‌ای (قبل) دقیقاً روی نارنجی (بعد) می‌نشست؛ حالا «قبل» **خط‌چین نازک** است: نارنجی توپُر از داخل خط‌چین‌ها دیده می‌شود — دو سیگنال، همیشه جدا. هدر چارت هم زنده نام‌شان می‌برد: «SOLID orange: AFTER · DASHED cyan: BEFORE». **(۷) ENOB همیشه چاپ می‌شود:** ریشهٔ «ADC واقعی اضافه نشده» — خط ENOB هر جا پریست SINAD سیگنال تمیز پیدا نمی‌کرد حذف می‌شد؛ حالا همیشه هست: اندازه‌گیری‌شده، یا سقف پلاک («10 bit max …») با دلیل.

| # | Action | Expected |
|---|--------|----------|
| 0 | Pull → close the exe → **Rebuild** | builds clean |
| 1 | `tests\\run-tests.bat` | `Passed: 2773   Failed: 0` (بدون تغییر — این راند Core را لمس نکرد) |
| 2 | **Pos Y:** هر کانال را با Pos Y بکش؛ V/div را عوض کن | trace به دیو جابه‌جا می‌شود؛ ریداوت div+V می‌گوید؛ بعد از AutoScale هم درست می‌ماند |
| 3 | **جفت مچ:** فرمول math بده؛ Math Pos X/Y را بکش | trace مچ همزمان می‌لغزد؛ هم‌ترازی مچ با کانال‌ها خراب نمی‌شود |
| 4 | **سینگل:** وسط یک run (رولینگ یا تریگر) Single بزن | پنجرهٔ تک‌کاپچر بلافاصله روی چارت اصلی هست — بدون هیچ تیک‌بازی |
| 5 | **نشت بین‌مودی:** رولینگ چند ثانیه → Stop → مود Triggered → Run | تریگر از همان اول سبک است (مثل اپ تازه) — دیگر «سنگین» نمی‌شود |
| 6 | **اوورویوی FFT:** تیک Overview — spectrum / — waveform را بار اول بزن | بار اول هم استریپ پر است (نه بعد از برداشتن/زدن دوباره) |
| 7 | **هر دو سیگنال:** Apply Mask بزن (هر مود نمایشی) | نارنجی توپُر (بعد) + فیروزه‌ای خط‌چین (قبل) — حتی جایی که ماسک باند را دست نمی‌زند، دو خط از هم تفکیک می‌شوند؛ هدر چارت نام‌شان می‌برد |
| 8 | **ENOB:** پنل Measurement را با سیگنال واقعی برد ببین | خط ENOB همیشه هست: اندازه‌گیری‌شده، یا «N bit max» با دلیل کوتاه؛ خط SNR/SINAD هم به‌جای حذف، دلیلش را می‌گوید |
| 9 | **برای راند بعد:** اگر بعد از «تریگر → رولینگ» هنوز FFT کند بود، **F9** را بزن و لاگ FPS را بفرست (بخش ۱۴) — ریشه‌یابی بدون عدد شروع نمی‌شود | گزارشت + لاگ F9 سرآغاز R269 است |

**Known open, honest list:** BUG-015 (RMS drift), BUG-019 (closed as CONFIRMED), the 100k pull-rate question, the 200 ms question, forensic FPS §14 (حالا با کارت F9), **R269 = the IFFT/DSP QUALITY rework (reopened by ENF) + هر چیز از این راند که روی بنچت درست نبود**.

---

## Previous card — R267 (the ergonomics + front-end round — the wide dial, the left display deck, the position PAIR, the external Scale/Offset, both signals on the spectrum, the QUALITY block)

**What changed, in one breath:** **(۱) دیال نرخ** به ردیف تمام-عرض خودش رفت، زیر ردیف acquisition — اسلایدرها با پنجره **کش می‌آیند** (ستون‌های ستاره‌ای؛ دیگر ۱۱۲/۸۸ پیکسل نیستند). **(۲) ستون چپ** زیر s/div دیگر خالی نیست: Trend Vpp، Ref A، Zoom A–B، Auto-scale، Overview و رکوردر آنجا نشستند — ردیف دِک بالا جا برای خودش پیدا کرد. **(۳) جفت‌موقعیت هر کانال:** Position عمودی که بود + **Pos X (div)** جدید (±۵ دیویژن، گام ۰٫۱) — در Rolling هم زنده است (trace روی mirror خودش دوباره لنگر می‌اندازد، وسط اجرا) و در Triggered هم پنجره جابه‌جا می‌شود؛ دو سیگنال را روی هم بگذار یا کنار هم. **(۴) فرانت‌اند خارجی — سفارش ۱۰۰۰ ولت:** هر کانال یک **Scale (×)** و یک **Offset (V)** گرفت: `v = raw × probe × scale + offset`، قبل از coupling. مثال خودت: ریل ±۵۰۰V پشت مقسوم‌کنندهٔ ÷۲۰۰ با بایاس +۱٫۶۵V روی ADC تک‌قطبی → **scale = 200، offset = −330** (دقت کامل دوبل — هزارم‌ها زنده‌اند). نامعتبر → مقدار قبلی می‌ماند با پیام صادقانه. Session هم ذخیره‌اش می‌کند. **(۵) هر دو سیگنال روی اسپکتروم dB:** در مودهای Bars و Comb، trace «قبل» حالا به‌صورت خط نازک سایه‌دار فیروزه‌ای (dashed cyan) کنار بعد کشیده می‌شود — ریشهٔ «روی Chart بالایی فقط یک سیگنال هست» همین بود: آن مودها فقط بعد را می‌کشیدند. مود Trace هم قبلاً و حالا هر دو را دارد (سرتیتر چارت رنگ‌ها را می‌گوید). **(۶) بلوک QUALITY در Measurement:** SNR و SINAD اندازه‌گیری‌شده + **ENOB — بیت مؤثر واقعی به زبان ساده**: «ENOB 11.9 bit (the measured effective bits; the nameplate says 16)» — دیگر سواد ریاضی لازم نیست. **(۷) ردیف گزینه‌های FFT** (Display و تیک‌ها و Waveform X) حالا WrapPanel است — در عرض پنجره می‌شکند، نه تا ته؛ و هدر چارت پایینی **واحد فعلی‌اش را نام می‌برد** (t یا Hz).

| # | Action | Expected |
|---|--------|----------|
| 0 | Pull → close the exe → **Rebuild** | builds clean — **R267a**: اگر هنوز چیزی قرمز بود کل لیست را بفرست (این بار خطای SciChart/WPF که کامپایلرِ من نمی‌دید گرفت؛ ریشه‌یابی شد، نه فقط صرفاً فیکس) |
| 1 | `tests\\run-tests.bat` | `Passed: 2773   Failed: 0` (2770 + ۳ تست فرانت‌اند خارجی) |
| 2 | **دیال نرخ:** به ردیف زیر acquisition نگاه کن؛ اسلایدرها را بکش | پهن و راحت؛ با کشیدن پنجره بازتر می‌شوند؛ ردیف acquisition (که پسندیدی) شکل خودش را دارد |
| 3 | **ستون چپ:** Trend / Ref A / Zoom / Auto-scale / Overview / Record | همه زیر s/div در ستون چپ‌اند؛ دکمه Stop دیگر همسایهٔ چسبیده‌ای ندارد |
| 4 | **جفت‌موقعیت:** Rolling → با Pos X هر دو کانال را جابه‌جا کن؛ CH2 را روی CH1 بینداز | trace همزمان با کشیدن اسلایدر می‌لغزد (re-anchor روی mirror)؛ در Triggered هم پنجره‌ها شیفت می‌خورند؛ Position عمودی مثل قبل |
| 5 | **فرانت‌اند خارجی:** CH1 را Scale=200 و Offset=−330 بگذار؛ شبیه‌ساز را روی سیگنال بگذار و ریل ±۵۰۰V را با مقسوم‌کننده شبیه‌سازی کن | نمایش/اندازه‌گیری‌ها ولتاژ واقعی نوک پروب را می‌گویند (نه ولتاژ پین ADC)؛ مقدار نامعتبر رد می‌شود با پیام |
| 6 | **هر دو سیگنال:** Display را روی Bars (یا Harmonic comb) بگذار → ماسک Apply کن | کنار میله‌ها/شانه، trace «قبل» به‌صورت خط چین فیروزه‌ای هست — دیگر «فقط یک سیگنال» نیست؛ مود Trace هم مثل قبل هر دو را دارد |
| 7 | **QUALITY:** پنل Measurement را ببین | بخش QUALITY: SNR، SINAD، و «ENOB … bit (the measured effective bits; the nameplate says 16)» — پاسخ سؤال «چند بیت واقعی دارم؟» روی صفحه |
| 8 | **پنل FFT:** عرض پنل را جمع کن | ردیف تیک‌ها می‌شکند و می‌رود خط بعد؛ چارت پایینی در هدرش می‌گوید t است یا Hz |
| 9 | **برای راند بعد:** چیدمان تازه را بگرد؛ هر چیزی عجیب نشست بگو — و سپس بازسازی کیفیت IFFT/DSP (R268) | گزارشت سرآغاز R268 است |

**Known open, honest list:** BUG-015 (RMS drift), BUG-019 (closed as CONFIRMED), the 100k pull-rate question, the 200 ms question, forensic FPS §14, **R268 = the IFFT/DSP QUALITY rework (reopened by ENF)**.

---

## Previous card — R266 (the display round — the level fit under a mask, the optional peak chips, the default-width measurements, the waveform X unit, the LOG RATE DIAL, the IFFT precision audit)

**What changed, in one breath:** اول و مهم‌ترین: **پنل IFFT در رییل‌تایم اعمال می‌شود — روی بنچ تو تأیید شد.** این راند بقیهٔ فهرستت است: **(۱) محور Level زیر ماسک:** ریشه پیدا شد — هنگام اعمال ماسک، چارت دو trace دارد (بعد و قبل) ولی تناسب محور فقط به «بعد» نگاه می‌کرد؛ ماسکی که تون اصلی را می‌برد سقف را زیر برجِ trace قبلی می‌انداخت و میانهٔ کفِ طیفِ ماسک‌شده فرومی‌ریخت (نصف binها صفرند — میانه ماسک را می‌سنجد نه سیگنال را) و کل بازه به سقف ۱۶۰ دسی‌بل کشیده می‌شد: همهٔ چیز له می‌شد. حالا سقف از بلندترِ آن دو trace و کف از میانهٔ طیفِ «قبل» گرفته می‌شود — نوار عبور و trace اصلی کاملاً خوانا می‌مانند؛ نوار حذف‌شده صادقانه از پایین بیرون می‌افتد (که همان قت‌شدنی است که در Overview می‌دیدی). **(۲) مارکرهای خودکار هارمونیک‌ها** (پنج پیک برتر) حالا با تیک «Peak markers» روشن می‌شوند — پیش‌فرض خاموش؛ مارکرهای خودت (M1..M12) و کرسرهای A/B همیشه در دسترس‌اند. **(۳) پنل Measurement:** همهٔ خط‌ها به عرض پیش‌فرض پنل محدود شدند (یادداشت‌ها خط خودشان را گرفتند) و متن‌ها روی کارتِ کنتراست نشستند (قاب + پرکردنهٔ ملایم) — دیگر لازم نیست پنل را بکشی تا یک خط خوانا شود. **(۴) واحد X چارت Waveform:** کمبوی «Waveform X» — Time (s) یا Frequency (Hz): نمای F همان زوج قبل/بعدِ چارت بالا را با ارتفاع کامل پنل پایین می‌آورد و محور X سرتاسری ۰ تا fs/2 پین می‌شود (نیکوئیست لبه است). **(۵) دیال لگاریتمی نرخ نمونه‌برداری:** کمبوی Rate بازنشسته شد — حالا دو اسلایدر: **پلهٔ دهه** (۱۰^۰ تا ۱۰^۱۰ هرتز = ۱ هرتز تا ۱۰ گیگاهرتز) **× دستگیرهٔ مانتیس** (×۱٫۰ تا ×۹٫۹ با گام ۰٫۱) + نمایش زندهٔ SI — هر نرخی از ۱٫۰ هرتز تا ۹٫۹ گیگاهرتز: ۱۵ هرتز، ۱۰۰ هرتز، ۱ کیلو، ۵ کیلو… پروتکل و فرمت session دست‌نخورده ماندند (مقدار می‌روید، نه ایندکس). پنجرهٔ واقعی برد (۳٫۷ کیلو تا ۲ مگا S/s) سرِ Run صادقانه اعمال می‌شود (خارجش رد با ذکر حد)؛ شبیه‌ساز کل بازه را می‌پذیرد. نرخ پایین = دقت فرکانسی FFT (bin = fs/N: با ۱۰۰ S/s و بلاک ۴۰۹۶، تفکیک ۲۴ میلی‌هرتز). **(۶) دقت IFFT در کنسول پین شد:** دو تون روی binهای دقیق؛ صفرکردن bin یکی، دیگری باید بیت‌به‌بیت برگردد (خطای < 1e-9) — هر خطای مقیاس/تقارن/نرمال‌سازی در این عدد می‌نشیند.

| # | Action | Expected |
|---|--------|----------|
| 0 | Pull → close the exe → **Rebuild** | builds clean |
| 1 | `tests\\run-tests.bat` | `Passed: 2770   Failed: 0` (2769 + ۱ تست قانون دقت IFFT) |
| 2 | **آزمون بحرانی — نمای ماسک‌شده:** Live → ماسکی بزن که تون اصلی را بردارد (high-pass یا notch روی فاندامنتال) → به محور Level نگاه کن | هر دو trace (قبل و بعد) کامل داخل تصویرند؛ نوار عبور خواناست؛ باریکهٔ حذف‌شده از پایین بیرون می‌افتد و دیگر کل نمایی «میره پایین و معلوم نیست» نیست |
| 3 | **تیک Peak markers:** پیش‌فرض خاموش است؛ روشنش کن و خاموش | خاموش = بدون چیپ‌های پیک روی هارمونیک‌ها؛ روشن = پنج پیک برتر با برچسب؛ M1..M12 و کرسرهای A/B در هر دو حالت کار می‌کنند |
| 4 | **پنل Measurement:** بدون کشیدن پنل/پنجره، خوانا باشد | همهٔ خط‌ها در عرض پیش‌فرض جا می‌شوند؛ متن‌ها روی کارت کنتراست واضح‌اند؛ یادداشت‌ها خط خودشان را دارند |
| 5 | **Waveform X → Frequency (Hz):** در گزینه‌های FFT کمبو را عوض کن | چارت پایین طیف قبل/بعد را با ارتفاع کامل می‌آورد؛ محور X سرتاسری ۰ تا fs/2؛ برگشت به Time بی‌نقص است |
| 6 | **دیال نرخ:** اسلایدر دهه را روی ۲ (×100) و مانتیس روی ×1.0 بگذار → Run (شبیه‌ساز) | نمایش زنده «100 S/s»؛ با بلاک بزرگ FFT، تفکیک فرکانسی میلی‌هرتزی؛ سپس 15 Hz (دهه ۱، مانتیس ×1.5)؛ 2.5 MHz پیش‌فرض با دهه ۶ و مانتیس ×2.5 |
| 7 | **دیال + برد واقعی:** با برد ENF یک نرخ خارج از پنجرهٔ واقعی (مثلاً 100 Hz) بزن → Run | رد صادقانه با ذکر حد (3.7 kS/s..2.0 MS/s) — بی‌سروصدا ۱۶ بیت/نرخ دیگر نمی‌گیرد |
| 8 | **برای راند بعد:** حالا که پنل زنده، دقیق و خواناست — بگو **کیفیت** چه چیزی هنوز بد است (شکل بازسازی؟ رفتار ماسک خاص؟) | سرآغاز بازسازی کامل R267 است |

**Known open, honest list:** BUG-015 (RMS drift), BUG-019 (closed as CONFIRMED), the 100k pull-rate question, the 200 ms question, forensic FPS §14, **R267 = the IFFT/DSP QUALITY rework (reopened by ENF)**.

---

## Previous card — R265 (the IFFT realtime round — the one-sided gate, the off-switch, the ADC register readback, the Auto-scale Y move)

**What changed, in one breath:** **(۱) ریشهٔ واقعی «یه لحظه میاد و می‌ره» بالاخره پیدا شد — و اعتراف صادقانه: ماسک live از راند R260 تا امروز در گیت ورودی مُرده بود.** مقایسهٔ طول‌ها بود: ماسک یک‌طرفه است (N/2+1) ولی گیت آن را با ترنسفورم کامل (N) مقایسه می‌کرد — هیچ‌وقت برابر نمی‌شد، پس هر فریم ماسک را با پیام دروغگو («bins معنایشان عوض شده») بازنشست می‌کرد. رندر خود دکمهٔ Apply تنها لحظه‌ای بود که ماسک را می‌دیدی. حالا گیت با طول یک‌طرفهٔ ادیتور مقایسه می‌کند. **(۲) کلید خاموش هم شکسته بود:** بعد از اولین فریم سواری، Undo هیچ step نداشت (فریم‌های سواری undo history را آلوده نمی‌کنند) و کاری نمی‌کرد — حالا Undo حین سواری یعنی «ماسک را بردار». **(۳) کمربندها:** اگر وسط محاسبهٔ یک فریم Undo/Reset بزنی، دیگر هیچ استثنایی رفرش live را برای همیشه نمی‌کشد (همان کلاس قاتل R264، این بار قبل از گاز گرفتن بسته شد). **(۴) ADC — «مطمئن بشیم»:** فریم‌ور حالا بعد از نوشتنِ resolution، **رجیستر واقعی ADC را پس می‌خواند** و اگر نگرفته باشد از اجرا سر باز می‌زند — یعنی جریانِ در حال اجرا خودش سند است که رجیستر روی همان رزولوشن است. تست‌های host: **۸۸/۸۸** (آرم ۱۰بیتی روی هر سه ADC خوانده می‌شود؛ write خراب → رد؛ آرم تمیز بعدش اجرا می‌شود). **⚠️ برد را با فریم‌ور این ریپو ریفلش کن** — فریم‌ور قدیمی SET را قبول می‌کند ولی بی‌صدا ۱۶ بیت نمونه می‌گیرد. **(۵) ENOB ~۹ که خودت دیدی منطقی است و ابزار راست می‌گوید:** ۱۶ بیت اسمی ≠ بیت مؤثر (اعوجاج + نویز + jitter می‌خورند؛ SQNR=6.02N+1.76 عدد ایدئال است). **(۶) Auto-scale Y از ردیف acquisition رفت کنار Zoom/Overview در ردیف display** — دیگر زیر دکمهٔ Stop نمی‌چسبد؛ ردیف acquisition که پسندیدی دست‌نخورده ماند.

| # | Action | Expected |
|---|--------|----------|
| 0 | Pull → close the exe → **Rebuild** → و **برد را ریفلش کن** (فایل‌های firmware/enf) | builds clean؛ فریم‌ور جدید روی برد |
| 1 | `tests\\run-tests.bat` | `Passed: 2769   Failed: 0` (2768 + ۱ تست قانون طولِ گیت). اگر در اجرای قبلی FAIL «Mask length must be N/2+1» دیدی: باگ در **خودِ تستِ R264** بود (ماسک تست را با اندازهٔ غلط می‌ساخت — هیچ‌جا اجرا نشده بود و ماشین تو اولین اجراکننده بود)؛ فیکس شد و بقیهٔ همان case هم حالا اجرا می‌شود |
| 2 | **آزمون بحرانی — ماسک live:** Live → یک ماسک بزن (مثلاً notch روی تون اصلی) → **۳۰+ ثانیه صبر کن** | طیف فیلترشده + نوارهای نارنجی/سایه‌ها + پنل diff (اعداد RMS/error) **می‌مانند و هر فریم تازه می‌شوند** — دیگر «میاد و می‌ره» ندارد؛ این اولین بیلدی است که ماسک live واقعاً روی آن اجرا می‌شود |
| 3 | **کلید خاموش:** حین سواریِ ماسک، Undo و Reset editor را بزن | هر دو ماسک را برمی‌دارند و جریان live بلافاصله تمیز ادامه می‌دهد (Undo در بیلدهای قبل، بعد از اولین فریم هیچ کاری نمی‌کرد) |
| 4 | **ماسک دومی حین سواری:** با ماسک اول روشن، یک ماسک دیگر Apply کن | ماسک جدید جایگزین می‌شود (جمع نمی‌شود)؛ فریم‌های بعدی فقط ماسک جدید را می‌گیرند |
| 5 | **ADC — سند رجیستر:** بعد از ریفلش، 12 bit را بزن → Run → پنل FFT | اجرا یعنی رجیستر واقعاً ۱۲ بیت است (فریم‌ور قبل از استارت رجیستر را می‌خواند؛ نگرفته بود اجرا نمی‌شد)؛ ENOB عدد صادقانه (~۹-۱۲)؛ با 8 bit کف نویز FFT محسوس بالا می‌رود |
| 6 | **Auto-scale Y:** به ردیف پایین‌تر (کنار Zoom A–B و Overview) نگاه کن | چک‌باکس دیگر زیر دکمهٔ Stop نچسبیده؛ ردیف acquisition (که پسندیدی) دست‌نخورده |
| 7 | **برای راند بعد — کیفیت IFFT:** حالا که پنل زنده است، روی همین بیلد بگو **چه چیزی** هنوز بد است: شکل موج بازسازی‌شده؟ اعداد diff؟ رفتار ماسک‌های خاص؟ | گزارشت سرآغاز بازسازی کامل R266 است — این راند رفتار را زنده کرد؛ راند بعد کیفیت را |

**Known open, honest list:** BUG-015 (RMS drift), BUG-019 (closed as CONFIRMED), the 100k pull-rate question, the 200 ms question, forensic FPS §14, **R266 = the IFFT/DSP QUALITY rework (reopened by ENF — now on a live panel)**.

---

## Previous card — R264 (the realtime round — the math anchor, the draggable cursors, the mask that finally lives, the overview checkboxes, the FULL ADC chain)

**What changed, in one breath:** **(۱) کانال MATH در Rolling، وسط اجرا هم درست جا می‌افتد:** ریشه پیدا شد — صف‌های math هنگام اعمالِ وسطِ اجرا از صفر متولد می‌شدند در حالی که کانال‌ها میلیون‌ها نمونه جلوتر بودند؛ trace به ابتدای run لنگر می‌انداخت («اون ته ته»). حالا صف‌ها جایگاه فعلی جریان کانال‌ها را به ارث می‌برند و اولین خروجی دقیقاً روی لبهٔ زنده می‌نشیند. **(۲) مارکرهای آبی (کرسرهای A/B) حالا در live هم قابل کشیدن‌اند:** SetCursors هر بار کرسرها را خراب می‌کرد و از نو می‌ساخت و FFT هر فریم صدایش می‌زد — هدفِ درگ زیر انگشت نابود می‌شد. حالا شکلِ unchanged یعنی فقط جابه‌جایی. **(۳) قاتل ماسکِ live پیدا شد (بزرگ‌ترین این راند):** پنل diff فریمِ اصلی را می‌خواند که در مسیر live تهی (null) بود → استثنا وسط commit → پرچم تحلیل هرگز ریست نمی‌شد → رفرش live برای همیشه می‌مرد. دقیقاً «یک لحظه میاد و بعدش هیچی». سه اصلاح: فریم اصلی هم حالا روی worker محاسبه می‌شود؛ هر فریم آرایهٔ تازه می‌گیرد (بافر مشترک زیر worker پاره می‌شد)؛ و ماسکِ سواری دیگر undo history را آلوده نمی‌کند. **(۴) تیک‌های Overview برای هر دو چارت FFT:** هر دو به‌طور پیش‌فرض خاموش‌اند (هزینهٔ رندر صفر)؛ با تیک روشن می‌شوند. **(۵) ADC کامل شد — از نرم‌افزار تا رجیستر واقعی:** کشف مهم: فیلد resolution در پروتکل از روز اول وجود داشت ولی PC همیشه ۱۶ می‌فرستاد و فریم‌ور ADC را هاردکد ۱۶بیت نگه داشته بود. حالا: کمبو (نام‌های بومی H7: **۸/۱۰/۱۲/۱۴/۱۶ بیت** — حالت ۶بیتی روی این سیلیکون وجود ندارد، صادقانه گفتیم) → درخواست → پیلود SET (فیلد TagResolution) → `engine_start(rate, resolution)` فریم‌ور → **رجیستر واقعی Resolution آی‌سی‌اِی‌دی** + نرمال‌سازی کد به کانتینر ۱۶بیتی (قانون ولت‌ها ثابت می‌ماند؛ بیت کمتر = کوانتیزاسیون واقعی — کف نویز FFT واقعاً بالا می‌رود). تست‌های فریم‌ور: ۸۵/۸۵ (gcc همین‌جا سبز شد). **⚠️ برای اعمال روی سخت‌افزار، برد را با فریم‌ور همین ریپو ریفلش کن.**

| # | Action | Expected |
|---|--------|----------|
| 0 | Pull → close the exe → **Rebuild** → و **برد را با فریم‌ور همین ریپو ریفلش کن** (فایل‌های firmware/enf) | builds clean؛ فریم‌ور جدید روی برد |
| 1 | `tests\\run-tests.bat` | `Passed: 2768   Failed: 0` (2765 + ۲ تست پروتکل resolution + ۱ تست ماسک بدون undo) |
| 2 | **MATH وسط اجرا:** در حالت Rolling یک فرمول بزن (Apply) بدون Stop | trace ریاضی از همان لحظه، روی لبهٔ زندهٔ چارت ظاهر می‌شود و با جریان می‌رود — دیگر «ته چارت با شیب عجیب» نیست؛ Stop/Run هم مثل قبل سالم است |
| 3 | **کرسرهای آبی در live:** FFT → Live → خطوط A/B را بکش | حین live هم روان جابه‌جا می‌شوند و readout فرکانس/دسی‌بل زیر چارت به‌روز می‌شود (قبلاً فقط بعد از استاپ کار می‌کردند) |
| 4 | **ماسک live (آزمون بحرانی):** روی live ماسک Apply بزن و ۳۰+ ثانیه صبر کن؛ Undo/Reset و تغییر Block را هم امتحان کن | طیف فیلترشده **می‌ماند و هر فریم تازه می‌شود**؛ نواحی سایه‌دار می‌مانند؛ orange (IFFT) زنده است؛ دکمهٔ Undo دیگر «یک فریم ماسک» را برنمی‌گرداند (تاریخچهٔ undo پاک می‌ماند)؛ تغییر Block فقط با پیام صادقانه ماسک را برمی‌دارد |
| 5 | **تیک‌های Overview:** در پنل FFT دو چک‌باکس Overview (spectrum / waveform) — هر دو خاموش | چارت‌ها بدون نوار مینی باز می‌شوند (پیش‌فرض خاموش، هزینه صفر)؛ تیک بزنی نوار می‌آید؛ برداری می‌رود و تایمرش می‌ایستد |
| 6 | **ADC — زنجیرهٔ کامل:** برد را ریفلش کن → کمبوی ADC را روی **12 bit** بگذار → Run → به FFT نگاه کن | hint می‌گوید زنجیرهٔ کامل؛ طیف کف نویز واقعاً بالاتر می‌رود (کوانتیزاسیون ۱۲بیتی واقعی)؛ خط ADC پنل FFT می‌گوید 12 bit · SQNR 74.2 dB؛ preset THD+N عدد ENOB واقعی (~12) می‌دهد. با 8 bit کف نویز خیلی بالاتر و فرمت سیم I8 |
| 7 | **ADC — رد کردن غیربومی:** (فقط اگر خواستی) با نرم‌افزار قدیمی یا مقدار دستی نادرست | مقادیر غیر از ۸/۱۰/۱۲/۱۴/۱۶ با پیام صریح رد می‌شوند (روی H7 حالت ۶بیتی وجود ندارد — لیست صادقانه همان پنج مقدار بومی است) |
| 8 | **مقایسهٔ ۱۶ در برابر ۸:** همان سیگنال را یک بار 16 bit و یک بار 8 bit بگیر و FFT هر دو را ببین | تفاوت کف نویز واضح است (حدود ۴۸ دسی‌بل جابجایی SQNR) — این دیگر برچسب نیست، سخت‌افزار واقعاً با رزولوشن دیگری نمونه می‌گیرد |
| 9 | **برای راند بعد:** ماسک/IFFT را دوباره باز کرده‌ای — روی همین بیلد با یک نمونهٔ واقعی بگو دقیقاً چه چیزی هنوز بد است (شکل موج بازسازی؟ اعداد diff؟ رفتار خاصی؟) | گزارشت سرآغاز بازسازی کامل R265 است |

**Known open, honest list:** BUG-015 (RMS drift), BUG-019 (closed as CONFIRMED), the 100k pull-rate question, the 200 ms question, forensic FPS §14, **R265 = the masks+IFFT rework (reopened by ENF)**.

---

## Previous card — R263 (the reachability round — the comb that was never reaching the screen, the draggable cursors, the honest ADC)

**What changed, in one breath:** **(۱) چارت شانه‌ای سرانجام واقعاً می‌آید — ریشه پیدا شد:** شاخهٔ نمایش میله‌ها شرطش `_displayMode > 0` بود که مود ۳ را هم می‌بلعید؛ یعنی کد شانه از روز اول **کد مرده** بود و هر سه راند فقط میله‌های ۴۸تایی (مستطیل) رندر می‌شد. حالا میله‌ها فقط مود ۱ و ۲ را می‌گیرند و شانه بالاخره رندر می‌شود: برای هر هارمونیک یک سوزن تک‌نمونه‌ای روی فرکانس خودش. **(۲) مارکرهای آبی (کرسرهای A/B) دوباره قابل کشیدن‌اند:** باگ R262 من بود — پاک‌کردن مارکرها هر فریم کل annotation های چارت را نابود می‌کرد، از جمله خود کرسرها را زیر انگشت شما. حالا هر خانوادهٔ مارکر (نقطه‌ای/ناحیه‌ای/راهنما) گروه ردیابی‌شدهٔ خودش را دارد و کرسرها هرگز دست نمی‌خورند. **(۳) سایهٔ نواحی ماسک می‌ماند:** همان پاک‌کردن کلی، نوارهای سایهٔ ماسک را هم هر فریم پاک می‌کرد — دلیل اینکه «میاد و می‌ره» می‌دیدی (دادهٔ طیف فیلتر می‌شد ولی هیچ نشانه‌ای از آن روی صفحه نمی‌ماند). حالا می‌ماند. **(۴) آن یک FAIL کنسول تقصیر تست خودم بود:** دامنهٔ پخش‌شدگی از صفر شروع می‌شد در حالی که همیشه زیر قله است — هر دو صفر خوانده می‌شد و قانون هیچ‌وقت مقایسه نمی‌کرد. درست شد؛ انتظار ۲۷۶۵/۰. **(۵) ADC صادقانه شد:** جواب سؤالت: بله، فعلاً نمایشی/محاسباتی است — به سخت‌افزار فرمان نمی‌دهد. الان خود tooltip هم همین را صریح می‌گوید؛ فرمان واقعی به رجیستر ADC در راند پروتکل سخت‌افزار انجام می‌شود (پلت‌لود SET مثل rate یک فیلد resolution می‌گیرد و فریم‌ور تو اعمالش می‌کند). **(۶) DSP طبق دستور شما موقتاً بسته است** (ماسک/IFFT) — تا هر وقت خودت باز کنی؛ فقط رگرسیون رندرِ نواحی که تقصیر من بود اصلاح شد.

| # | Action | Expected |
|---|--------|----------|
| 0 | Pull → close the exe → Rebuild (clean bin/obj) | builds clean |
| 1 | `tests\\run-tests.bat` | `Passed: 2765   Failed: 0` (the leakage test now really compares — Rect −14 dB vs Hann −31 dB) |
| 2 | **چارت شانه (آزمون اصلی):** FFT → Display → **Harmonic comb** روی سیگنال هارمونیک‌دار (موج مربعی یا ۵۰Hz آشفته) | **این بار واقعاً سوزن می‌بینی:** برای هر هارمونیک یک خط عمودی نازک روی فرکانس خودش (استم متلب) — دیگر مستطیل/میله نیست. اگر باز هم مستطیل دیدی، اسکرین‌شات بفرست |
| 3 | **کرسرهای آبی:** در چارت FFT خطوط A/B را با موس بگیر و بکش (حین live) | قابل کشیدن‌اند و می‌مانند — دیگر با هر فریم نابود نمی‌شوند؛ readout فرکانس/دسی‌بل زیر چارت به‌روز می‌شود |
| 4 | **نواحی ماسک می‌ماند:** Apply mask بزن (حین live) و نگاه کن | نوارهای سایهٔ نارنجی stop-band روی طیف **می‌مانند** (قبلاً یک لحظه می‌آمدند و پاک می‌شدند)؛ خطوط چین‌دار مرزها + برچسب‌ها می‌مانند |
| 5 | **ADC:** کمبوی ADC → مقدار دلخواه → ماوس را روی کمبو نگه دار و hint اسکوپ را بخوان | tooltip صادقانه می‌گوید: فعلاً display + metrology (خط ADC پنل FFT و ENOB)؛ فرمان به رجیستر واقعی ADC در راند پروتکل سخت‌افزار |
| 6 | **DSP بسته است:** طبق تصمیم خودت، بخش ماسک/IFFT فعلاً دست نمی‌خورد | — (اگر بعداً باز کردی، فقط بگو کدام قسمتش برایت مهم‌تر است تا از همان شروع کنیم) |

**Known open, honest list:** BUG-015 (RMS drift), BUG-019 (closed as CONFIRMED), the 100k pull-rate question, the 200 ms question, forensic FPS §14, **the DSP (masks+IFFT) topic PARKED by ENF until he reopens it**, the hardware-protocol round (the ADC resolution field) when he's ready.

---

## Previous card — R262 (the mixed round — the markers' fix, the overview toggle, the mask that finally stays, the true needle, the STFT closing proof, the ADC start)

**What changed, in one breath:** **(1) مارکرهای FFT درست شد — ریشه پیدا شد:** چیپ‌های مارکر روی هر فریم live روی قبلی‌ها انباشته می‌شدند (برچسب‌ها روی هم، جدول ناخوانا، یک نشتی رندر). حالا هر فریم اول پاک می‌کند بعد می‌کشد. **(2) مینی‌چارت Overview زیر چارت اسکوپ قابل خاموش‌شدن است:** چک‌باکس **Overview** کنار دکمهٔ Zoom A–B — خاموش = نوار مخفی **و** تایمر ۲۵۰ms بازکشیدنش متوقف (در Rolling همین بازکشیدنِ هر ۲۵۰ms روی کل بافر عمیق هزینهٔ FPS واقعی بود؛ برای همین Trigger روون‌تر حس می‌شد). با بستن برنامه هم حفظ می‌شود. **(3) ماسک live این بار واقعا می‌ماند:** ریشهٔ دوم پیدا شد — ماسک معمولاً روی بلاکِ نصفهٔ دورهٔ گرم‌شدن جریان اعمال می‌شد و شرط بازنشستن R261 همان اول آن را برمی‌داشت. حالا شبکهٔ سواری همان N خودِ ماسک است (هرگز کوچک نمی‌شود)، فقط حرکت دادن Block size یا تغییر sample rate واقعی آن را برمی‌دارد، و اگر داده کم است قاب آخر می‌ماند و صبر می‌کند. **(4) سوزن واقعی:** هر هارمونیک فقط یک نمونه در سطح — یک خط عمودی نازک خالص روی فرکانس خودش (استمِ متلب)، بدون هیچ سقف تخت. **(5) مارکر STFT هنگام live قابل گرفتن است:** به محض گرفتن مارکر، نما MANUAL می‌شود و محورها ثابت می‌مانند — آبشار زیر محور می‌گذرد و مارکر زیر انگشت شما می‌ماند (Fit همه‌چیز را برمی‌گرداند). **(6) باتری جمع‌بندی STFT (+۴ تست کنسول):** هر خانوادهٔ ویندو (Rect تا Gaussian) در هر فریم دامنهٔ کالیبره را می‌خواند؛ قانون leakage (دامنهٔ Hann ≥12dB زیر Rect)؛ قانون زمان (بورست یک‌پنجره‌ای دقیقاً در فریم‌های هم‌پوشان)؛ قانون Remove DC. **(7) شروع ADC:** کمبوی **ADC** (۶ تا ۱۶ بیت) در ردیف Rate اسکوپ — پنل FFT خط «— ADC —» می‌گیرد (SQNR تمام‌مقیاس = 6.02N+1.76 و ENOB) و preset تِی‌اچ‌دی+N حالا **ENOB = (SINAD−1.76)/6.02** را هم می‌گوید؛ قانون کوانتیزاسیون با تست کنسول پین شد. **(۸) معنی α و β و σ** حالا در tooltip خودشان به زبان ساده نوشته شده (β = قرقرهٔ sidelobe؛ α = قرقرهٔ حافظهٔ میانگین؛ σ = پهنای زنگ گاوسی).

| # | Action | Expected |
|---|--------|----------|
| 0 | Pull → close the exe → Rebuild (clean bin/obj) | builds clean |
| 1 | `tests\\run-tests.bat` | `Passed: 2765   Failed: 0` (2760 + 4 STFT battery + 1 quantization; a different number → report only the number) |
| 2 | **مارکرهای FFT:** Live روی هر سیگنالی → دکمه‌های Peak و ◀Peak/Peak▶ را چند بار بزن و ۳۰ ثانیه live بگذرد | چیپ‌های مارکر تمیز می‌مانند — روی هر فریم فقط مارکرهای همان فریم؛ دیگر انبوه و روی‌هم نمی‌شوند؛ جدول M1..M12 خوانا |
| 3 | **Overview خاموش:** در اسکوپ Rolling برو؛ چک‌باکس Overview را بردار و ۱۵ ثانیه نگاه کن | نوار مینی‌چارت پایین چارت مخفی می‌شود و **FPS محسوس بهتر می‌شود**؛ تیک بزنی برمی‌گردد؛ با بستن/باز کردن برنامه حفظ می‌شود |
| 4 | **ماسک می‌ماند (آزمون بحرانی):** live (به‌خصوص در Trigger یا همان اول شروع) Apply mask بزن و ۳۰ ثانیه صبر کن | طیف فیلترشده می‌ماند و با هر فریم تازه می‌شود («Live · mask ON»)؛ دیگر یک لحظه‌ای نمی‌پرد. اگر اول کار داده کم باشد پیام holding می‌آید و بعد خودش وصل می‌شود. اگر Block size را عوض کنی، پیام بازنشستن صادقانه می‌آید |
| 5 | **سوزن واقعی:** Display → Harmonic comb روی سیگنال مربعی/هارمونیک‌دار | برای هر هارمونیک فقط یک خط عمودی نازک (مثل استم متلب) روی فرکانس خودش — بدون سقف تخت، بدون میلهٔ پهن |
| 6 | **مارکر STFT هنگام live:** Run live → مارکر زمان (کهربایی) را با موس بگیر و بکش | به محض گرفتن، نما MANUAL می‌شود (پیام می‌آید) و مارکر زیر انگشت می‌ماند — دیگر با اسکرول می‌گریزد؛ Fit محورها را برمی‌گرداند |
| 7 | **باطری STFT:** ردیف ۱ (کنسول) + یک نگاه به واترفال با ویندوهای مختلف | کنسول ۵ تست جدید سبز؛ روی آبشار هم ویندوی Hann و Rect فرقشان در دامنهٔ پخش‌شدگی دیده می‌شود — جمع‌بندی STFT کامل شد |
| 8 | **ADC:** کمبوی ADC را روی 16 bit بگذار → پنل FFT را باز کن → preset THD+N/SINAD را بکش | خط «— ADC —» می‌گوید 16 bit · SQNR 98.1 dB · ENOB ≤ 16؛ preset بعد از SINAD عدد ENOB واقعی را می‌دهد؛ در اسکوپ hint قانون 6.02N+1.76 را می‌گوید |
| 9 | **α/β/σ:** روی کادر β (کنار ویندوی Kaiser)، σ (Gaussian) و α (کنار detector) ماوس را نگه دار | توضیح سادهٔ فارسی‌فهم: β = قرقرهٔ sidelobe (β بیشتر = دامنه‌های مزاحم کمتر، قلهٔ پهن‌تر)؛ α = حافظهٔ میانگین (۰=آرام، ۱=زنده)؛ σ = پهنای زنگ |
| 10 | **برای راند بعد (R263 — کار اصلی):** بخش ماسک‌ها + IFFT را با یک نمونهٔ بد واقعی تست کن و گزارش بده: کدام قسمت «افتضاح» است — شکل موج بازسازی‌شده؟ سرعت؟ دقت اعداد diff؟ چیزی که می‌بینی را توصیف کن تا بازسازی کامل روی همان باشد | (این راند فقط ریشه‌یابی می‌شود؛ بازسازی کامل ماسک+IFFT راند بعد است) |

**Known open, honest list:** BUG-015 (RMS drift), BUG-019 (closed as CONFIRMED), the 100k pull-rate question, the 200 ms question, forensic FPS §14, **R263 = the masks+IFFT rework (his verdict: افتضاح)**, the ADC device-protocol threading.

---

## Previous card — R261 (the follow-up round — the comb, the mask that stays, the STFT span + depth, the math sliders)

**What changed, in one breath:** **(1) HARMONIC COMB (پاسخ به «چقدر بمبار می‌کنه»):** نمایش هارمونیک دیگر مستطیل چاق نمی‌کشد — برای هر هارمونیک فقط یک **سوزنِ نازک** از کف تا سطح کالیبره، دقیقاً روی فرکانس خودِ همان هارمونیک؛ مثل انگشتِ اشاره که بگوید «هارمونیک اینجاست». اسم مود در منوی Display شد **Harmonic comb**. **(2) ماسک دیگر نمی‌پرد (پاسخ به «یه لحظه اتفاق می‌افته و بعدش می‌ره»):** ریشه‌اش را پیدا کردم — در مود Trigger جریانِ داده به‌آرامی پرمی‌شود و اندازهٔ بلاک تحلیل قدم‌به‌قدم بزرگ می‌شد؛ هر قدم یعنی طول طیف عوض شده و ماسکِ تازه‌اعمال‌شده همین اول کار بازنشسته می‌شد. حالا تا ماسک سوار است، بلاک تحلیل **قفل روی اندازهٔ خودِ ماسک** است؛ اگر داده هنوز نرسیده، قاب آخر روی صفحه می‌ماند و صبر می‌کند (با یک پیام)؛ فقط دو تغییر واقعی ماسک را برمی‌دارد: عوض کردن Block size یا عوض شدن sample rate اجرا. اگر وسطِ محاسبهٔ یک فریم Apply بزنی دیگر هیچ‌چیز خراب نمی‌شود. **(3) پنجرهٔ STFT — دامنهٔ فرکانسی + عمق (پاسخ به «منظورم دامنه فرکانسی و عمق»):** دو کادر **freq span: From [Hz] .. To [Hz]** با دکمهٔ **Set** — مثل FFT؛ باند می‌ماند و هر آپدیت live هم آن را نگه می‌دارد (محور زمان به اسکرول ادامه می‌دهد). دکمهٔ **Fit** همه‌چیز را به حالت خودکار برمی‌گرداند. **زوم دستی هم دیگر برنمی‌گردد:** به محض اینکه با چرخ موس یا کشیدن زوم کنی، نما «MANUAL» می‌شود و آپدیت‌های بعدی به آن دست نمی‌زنند. و **depth**: منوی انتخاب عمق (۳۰۰ تا ۴۸۰۰ فریم — قبلاً ثابت ۳۰۰ بود)؛ وسط live هم قابل تغییر است و گذشتهٔ آبشار عمیق‌تر می‌شود. **(4) اسلایدرهای ولت برای حالت ریاضی (پاسخ به توضیحت):** کانال MATH حالا **V/div و Position خودش** را دارد — همان نردبان ۱-۲-۵ و همان Position؛ دیگر از CH1 قرض نمی‌گیرد؛ نتیجهٔ بزرگ (مثل CH1×CH2) دیگر از صفحه بیرون نمی‌رود. **(5) Zoom A–B در مود Trigger:** قبلاً فقط با بافر rolling کار می‌کرد و در Trigger پنلش خالی می‌ماند — حالا از فایل/پنجرهٔ تریگر/بافر هرکدام موجود باشد می‌کشد و با هر capture تازه می‌شود. **(۶) دو اسمی که یادت رفت («Trinity PP / Newton-Raphson A»):** ردیف آخر کارت را ببین.

| # | Action | Expected |
|---|--------|----------|
| 0 | Pull → close the exe → Rebuild (clean bin/obj) | builds clean |
| 1 | `tests\\run-tests.bat` | `Passed: 2760   Failed: 0` (unchanged from R260 — this round touched no Core math) |
| 2 | **شانهٔ هارمونیک:** FFT → Display → **Harmonic comb** روی سیگنال ۱ kHz یا ۵۰ Hz شما | به‌جای مستطیل‌های چاق، برای هر هارمونیک فقط یک **خط نازک عمودی** از کف تا سطح (dB کالیبره) روی فرکانس خودش؛ اعداد دقیق همان‌طور در پنل HARMONICS |
| 3 | **ماسک که می‌ماند (مهم‌ترین تست):** روی live در مود **Trigger** ماسک بزن (Apply) و ۳۰ ثانیه صبر کن | طیف فیلترشده می‌ماند و با هر فریم تازه به‌روز می‌شود؛ دکمهٔ Live می‌گوید «Live · mask ON»؛ دیگر «یک لحظه می‌آید و می‌رود». اگر اولِ اجرا داده کم باشد، پیام «holding — waiting for the stream…» می‌آید و قاب آخر می‌ماند، بعد خودش وصل می‌شود |
| 4 | **لبه‌های ماسک:** (الف) Block size را عوض کن، (ب) برگرد و دوباره ماسک بزن، بعد Undo، (ج) دوباره ماسک بزن و Set bin | (الف) پیام بازنشستن صادقانه (bins معنایشان عوض شد) و ادامهٔ بدون ماسک؛ (ب) سواری تمام و رفرش آزاد؛ (ج) نگه‌داشتن ادیت باینری مثل قبل («Live ⏸ edit held») |
| 5 | **STFT — باند فرکانسی:** Spectrogram → Run live → در freq span بنویس From 0 و To 5000 → Set | محور فرکانس به ۰..۵ kHz می‌رود و **در هر آپدیت live همان‌جا می‌ماند** (زمان به اسکرول ادامه می‌دهد)؛ Fit همه‌چیز را برمی‌گرداند |
| 6 | **STFT — زوم:** روی خود آبشار (چارت حرارتی) با چرخ موس زوم کن و ۱۵ ثانیه صبر کن | زوم **می‌ماند** — دیگر با آپدیت بعدی برنمی‌گردد؛ hint می‌گوید MANUAL؛ دکمهٔ Fit نما را پس می‌دهد |
| 7 | **STFT — عمق:** منوی depth را بگذار روی 2400 یا 4800 frames (وسط live) | گذشتهٔ آبشار عمیق‌تر می‌شود و محور زمان طولانی‌تر؛ چیزی از بین نمی‌رود؛ hint مدت زمان تاریخچه را به ثانیه می‌گوید |
| 8 | **اسلایدرهای Math:** فرمولی با دامنهٔ بزرگ بزن (مثلاً `CH1 * CH2` یا `CH1 * 1000`) → Apply → در گروه MATH اسلایدر V/div را کم و زیاد کن و Position را تکان بده | trace ریاضی با اسلایدر خودش کوچک/بزرگ و بالا/پایین می‌شود — هم در rolling هم در نمای Trigger؛ readout کنار اسلایدر عدد را نشان می‌دهد؛ با بستن برنامه هم حفظ می‌شود |
| 9 | **Zoom A–B در Trigger:** یک اجرای TRIGGERED → دکمهٔ Zoom A–B | پنل زوم دیگر خالی نیست؛ با هر capture تازه به‌روز می‌شود؛ با کرسرهای A/B هم باریکهٔ بین آن‌ها را full-rate نشان می‌دهد |
| 10 | **دو اسمی که یادت رفت (Trinity PP / Newton-Raphson A):** یک دور در پنجرهٔ FFT این‌ها را امتحان کن: کمبوی **Trace detector** (CISPR quasi-peak / average)، کمبوی **Presets** (IP3 / SNR / −3dB / THD+N / SFDR / IMD) و دکمهٔ **CP/OBW/ACPR** | اگر هر کدام کار نکرد، فقط اسم همان کمبو/دکمه را برایم بفرست تا ریشه‌ای درستش کنم (کدش را بررسی کردم و سالم به نظر می‌رسد، ولی چشم benches جایش را نمی‌گیرد) |

**Known open, honest list:** BUG-015 (RMS drift), BUG-019 (closed as CONFIRMED — the discriminator row still worth one run), the 100k pull-rate question, the 200 ms question, forensic FPS §14.

---

## Previous card — R260 (the bench-fix round — the frequency clock, the live mask, BUG-020, the harmonic bars)

**What changed, in one breath:** **(1) THE FREQUENCY FIX (the headline — «50k → 54 Hz, 10k → worse, 100k → both wrong»):** the triggered windows were fed to the measurement engine as one CONTINUOUS sample stream — but between captures the trigger re-arms, and that gap is REAL TIME the old clock denied. A 74-sample re-arm bite out of every 1000-sample period reads 53.998 Hz — your exact number. Now every capture is stamped with its TRUE position in the stream (`TriggerAbsoluteIndex`, from the source's own emitted-samples clock) and the median picks same-window spans whenever any exist (a window is a contiguous stream slice — its spans are period measurements BY CONSTRUCTION). Two console tests pin the law (50.00 Hz EXACT under a 74-sample gap, and a 4000-sample gap can never bend it). **(2) BUG-020 CLOSED — coupling in Trigger without AutoSet:** the triggered windows now pass the channel front end (coupling / probe / invert) IN-PLACE at capture time, BEFORE history, display, measurements, the FFT tap, mask, search and export — they all see the same volts as Rolling. The trigger itself stays on the raw wire (the coupling governs it, as a scope does). This is also the root of «FFT answers better in Rolling than Trigger» — the hub tap now gets the coupled windows too. **(3) APPLY MASK IS LIVE (the second headline — «4 تا Spectrum dB وایمیسه»):** pressing Apply no longer holds the refresh — the mask RIDES every live frame (the worker re-applies the exact gain array to each new spectrum before anyone sees it; the orange filtered waveform, the shaded stop-bands and the diff panel all update too). The LIVE button says «Live · mask ON». BIN edits (Set bin / Zero bin) still HOLD the refresh — a per-bin edit is pinned to its frame; Undo / Reset editor / a block-length change ends the mask ride honestly (announced). The Y axis re-fits every frame, so the amplitude/axes stay comfortable under the mask. **(4) HARMONIC BARS (فقط هارمونیک‌ها):** a fourth Display mode — one bar per MEASURED harmonic (H1, H2, H3…), each at its own frequency slot, the calibrated amplitude in dB. No continuous trace, no leakage skirt — the distortion analyser's view. The exact numbers stay in the HARMONICS panel. **(5) THE «TWO DIFFERENT MODES» BUG (bars vs bars+peak):** root found — the auto-fit span edge hopped whenever the strongest bin traded places between two near-equal tones (your two-tone tests!), which re-mapped the bars' buckets and re-seeded the peak hold EVERY FRAME. The fit edge now LATCHES (expands instantly, shrinks only past 20 %), and a peak-hold re-seed needs a half-bar-width span change. The caps accumulate and STAY now.

| # | Action | Expected |
|---|--------|----------|
| 0 | Pull → close the exe → Rebuild (clean bin/obj) | builds clean |
| 1 | `tests\\run-tests.bat` | `Passed: 2760   Failed: 0` (2757 + 2 frequency-clock tests + 1 harmonic-law test; a different number → report only the number) |
| 2 | **The frequency fix (CH1, the headline):** TRIGGERED run on your 50 Hz at 50 kS/s — read the CH1 frequency; repeat at 10 k and 100 k | **50.0 Hz at ALL three rates** (was 54 @ 50k, worse @ 10k, wrong on both @ 100k). CH2 (your 1 kHz PW) should be exactly as before — it was already right |
| 3 | **Coupling without AutoSet (BUG-020):** TRIGGERED run, CH1 on a signal with DC offset → switch CH1 coupling DC → AC (no AutoSet, no restart) | the displayed waveform jumps to the coupled (centered) view immediately, like Rolling; the measurement Vpp/mean follow the coupled volts. Then check the FFT Analyzer on the SAME triggered run — its spectrum now matches what Rolling gives (the «FFT better in Rolling» gap closed) |
| 4 | **Apply Mask LIVE (the second headline):** FFT Analyzer → Live on any signal → set a low-pass 1500 Hz → **Apply** | the 4 dB charts KEEP MOVING (the mask rides every frame — nothing is held); the LIVE button reads «Live · mask ON»; the shaded stop-band region stays on the chart; the orange filtered waveform updates with each frame |
| 5 | **The mask ride's edges:** with the mask riding — (a) press **Undo**, (b) Apply again then **Reset editor**, (c) Apply again then change the **block length**, (d) Apply again then **Set bin** | (a) ride ends, refresh resumes unmasked, button back to «Live scope ■»; (b) same; (c) the hint says the mask RETIRED (the bins changed meaning) — re-apply on the new block; (d) the hint says the ride ended and the refresh HOLDS your bin edit («Live ⏸ edit held») — masks ride, bin edits freeze |
| 6 | **Harmonic bars (فقط هارمونیک‌ها):** feed your 1 kHz (or the 50 Hz) → Display combo → **Harmonic bars** | ONLY bars — H1 at f0, H2 at 2×f0, … one bar per measured harmonic, each the calibrated dB (matches the HARMONICS panel's numbers); no continuous trace. Switch back to Trace → the line returns |
| 7 | **The peak-hold fix (the «دو حالت مختلف» bug):** Display → **Bars + peak hold** on a live two-tone (or any signal where two components trade places as strongest) for 30 s | the amber caps ACCUMULATE and stay — no more resetting to the current frame every time the strongest bin hops; make the signal briefly louder and the caps keep the maximum |
| 8 | **From..to on the FFT (your item — shipped in R259, one more look):** the **From [Hz] To [Hz] Set span** boxes in the options panel | type any band (e.g. 40..60 for your 50 Hz) → Set → the axis zooms there and HOLDS through every live refresh; Fit signal / Full (fs/2) hand it back |

**Known open, honest list:** BUG-015 (RMS drift), BUG-019 (closed as CONFIRMED — the discriminator row still worth one run), the 100k pull-rate question, the 200 ms question, forensic FPS §14. **BUG-020 is CLOSED this round** (row 3 above).

---

## Previous card — R259 (the hands-on round — the user owns the view)

**What changed, in one breath:** **(1) Your zoom is YOURS now:** the X span has a third mode — MANUAL. The moment you zoom or pan the spectrum chart (wheel, rubber band, the toolbar arrows), the span flips to MANUAL and every live refresh leaves your view alone (the hint says so once). The **From [Hz] To [Hz] Set span** boxes in the options panel do the same by the numbers — type the band, Set, it holds. **Fit signal / Full (fs/2)** hand the axis back to the auto modes. **(2) The window proof:** 16 new console tests verify every window against its own law (coefficients, ENBW, the parametric forms) AND the two end-to-end laws: switching windows NEVER changes the calibrated amplitude (a 0.5 V tone reads 0.5 V under Rect/Hann/B-H) and it DOES change the leakage skirt (>25 dB) — that skirt is what to look at when you switch. **(3) The measurement panel is rebuilt:** three sections — SIGNAL / SPECTRUM / HARMONICS — one measurement per line, aligned, plus a WINDOW line (name + ENBW) that visibly changes with every window switch. **(4) The edit-hold is now unmistakable:** while live holds your spectrum edit, the LIVE BUTTON itself reads «Live ⏸ edit held» (it was working — it just looked dead). **(5) The mask's orange trace explained + proven:** the orange waveform is your signal AFTER the filter (the IFFT round-trip); on your 1 kHz under a 1500 Hz low-pass it sits EXACTLY on the cyan — that is the filter PASSING your tone, and a new console test proves the filter filters (1 kHz untouched within 0.05 dB, 5 kHz killed by ≥40 dB). **(6) The STFT slice never goes empty anymore (BUG-023):** the time marker starts at the first frame and RIDES the scrolling waterfall — outside the data it jumps to the centre, inside it stays where you drag it. **(7) Each channel's front end (coupling / probe / invert / BW / deskew) lives under its OWN panel on the right** — the shared top bar is retired, the top deck shrinks. **(8a) The standard display modes:** a **Display** selector on both analyzers — **Trace (line)** as before, **Bars** (the RTA bar graph: 48 bars over the visible span, each bar = its bucket's loudest bin — the positive-peak detector, engine in Core + 4 console tests), and **Bars + peak hold** (a second bar trace with the per-bar maximum — the classic meter caps). **(8) The trigger options apply LIVE:** change the level/edge/channel/type/family while a triggered run is running — the next capture fires on it, no Stop/Run (only the run MODE switch still restarts).

| # | Action | Expected |
|---|--------|----------|
| 0 | Pull → close the exe → Rebuild (clean bin/obj) | builds clean |
| 1 | `tests\\run-tests.bat` | `Passed: 2757   Failed: 0` (2737 + 16 window-law/mask + 4 bar-display tests; a different number → report only the number). Your error list is fixed: the CS0029/CS1503 cascade was one mistyped local in my new measurement formatter (a CultureInfo assigned to a string — the sandbox has no compiler; a new static check now catches that class), and the CS0649 warning was a flag the channel-panel refactor had made vestigial (retired) |
| 2 | **Your zoom is yours (the headline):** FFT Analyzer → Live on your 50 Hz (or any signal); zoom the spectrum with the WHEEL, then let it run 15 s | the zoom STAYS — no more jumping back to the fit span on every refresh; the hint says «X span: MANUAL — your zoom is held…» once. Click **Fit signal** → the auto fit resumes; zoom again → manual again |
| 3 | **The span boxes:** type From 0, To 5000 → **Set span** | the axis goes to 0..5 kHz and STAYS there through every live refresh (and a later Fit/Full still works) |
| 3b | **The display modes (میله‌ای / قله‌ای):** set the **Display** combo (under X span) to **Bars**, then **Bars + peak hold**, then back to **Trace** — on your live 50 Hz | **Bars**: the span becomes 48 bars, each reading its bucket's loudest bin (the RTA look; zoom the span and the bars follow). **Bars + peak hold**: a second bar trace holds each bar's maximum since the mode started (make the signal louder and watch the caps stay). **Trace**: the line returns. The same combo sits in the Spectrogram's options for the SLICE chart |
| 4 | **The measurement panel:** look at the MEASUREMENT area (bottom) | three labelled sections, one measurement per line, aligned: f0/A1/RMS/DC/Vpp under SIGNAL; block/bin/window/ENBW/floor/THD under SPECTRUM; the harmonic table under HARMONICS |
| 5 | **What a window switch does:** while live, switch Rect → Hann → Blackman-Harris and watch the spectrum + the WINDOW line | the WINDOW line changes with every switch; the leakage skirt and the noise floor change visibly; **A1 stays the same number** (the calibration law — the console battery proves it to 0.002 V) |
| 6 | **The edit-hold, unmistakable:** while live, Apply a mask | the LIVE BUTTON flips to «Live ⏸ edit held» (the session is holding YOUR edited spectrum, not dead); Undo or Reset editor → the button returns to «Live scope ■» and the refresh resumes |
| 7 | **The orange trace (the mask's whole-signal colour change):** on your 1 kHz with the 1500 Hz low-pass applied, look at the WAVEFORM chart | the orange (filtered) trace sits EXACTLY on the cyan (original) — your tone is inside the passband, the filter correctly changed almost nothing. Zoom the spectrum to 5 kHz+ or feed a 5 kHz component and the same mask kills it (the console test pins: 1 kHz ±0.05 dB, 5 kHz ≥40 dB down) |
| 8 | **The STFT slice (BUG-023):** Spectrogram → Run live, watch the BOTTOM chart for 60 s | the slice shows the spectrum at the amber time marker from the first frame and NEVER goes permanently empty — when the waterfall scrolls past the marker it jumps to the centre; drag the marker anywhere inside and the slice follows YOU |
| 9 | **The channel panels:** look at the right deck — CH1 and CH2 groups | each channel's coupling (DC/AC/GND), probe (1X..1000X), Inv, BW 20M and skew ns live UNDER that channel's own group; the old shared «Channel:» bar at the top is GONE (the top deck is shorter). Changes still apply live (the hint names the channel) |
| 10 | **The trigger applies LIVE (the no-restart law):** start a TRIGGERED run on your 50 Hz; then change the LEVEL, the EDGE, the trigger CHANNEL, even the trigger TYPE (e.g. Edge → Pulse width) — WITHOUT stopping | the hint says «Trigger updated LIVE: CHn …, level …, … — the next capture fires on it (no restart needed)» and the very next capture obeys the new options; an invalid value keeps the last good trigger and says so. Only the run MODE switch (Rolling/Triggered/Auto) still stops the run |
| 11 | **Still pending from the earlier cards (ride along if you have the bench time):** R256 rows 3/5/8/9/10, R257 rows 5/6, R258 rows 8 (STFT cross-check) and 9 (the DAC seam inspection) | per their cards — any that you already ran, just say «ran, ok» |

**Known open, honest list:** BUG-020 (triggered windows raw), BUG-015 (RMS drift), BUG-019 (closed as CONFIRMED — the discriminator row still worth one run), the 100k pull-rate question, the 200 ms question, forensic FPS §14.

---

## Previous card — R258 (the readability round) — the verdict: **TESTED ON THE BENCH — console 2737/0 GREEN (the DeepRing fix and the four DominantPeaks tests all passed). The freeze is reported GONE and the FFT «بینهایت خیلی واضح‌تر شده». R259 opens on the next verdict: the fit span fought his hand zoom (now a MANUAL span mode + From/To boxes), the windows needed proof (now a 16-test law battery), the edit-hold read as a dead window (now announced on the Live button), the mask's whole-signal orange needed an explanation (now a console end-to-end proof + the card's orange-trace row), the measurement panel was a pipe-wall (now vertical sections), the STFT slice came and went (BUG-023, fixed — the marker rides), the channel settings moved under their channels, and the trigger options now apply LIVE**

**What changed, in one breath:** the seven complaints, each root-caused. **(1) The freeze:** the FFT's analysis ran on a worker, but every 250 ms refresh the UI THREAD re-ran the whole render compute (an IFFT + two spectrum copies + the full re-measure) — that stack was your 1702/2007 ms freezes. Now the worker measures once and the UI thread only PUSHES to the charts, and the refresh cadence follows the block size (250 ms up to 32k, 500 ms at 64k, 1 s at 128k — a spectrum analyzer's sweep time; the big block's per-tick allocations were GC-storming). **(2) «CH1 = 50 Hz ولی محور تا 250k»:** the X axis gets two OWNED modes — **Fit signal** (a live session starts here: zooms to your signal's band, re-applied every frame so the zoom FOLLOWS the signal) and **Full (fs/2)** — and a manual zoom survives now (the old code re-pinned the axis every tick, racing your zoom). **(3) «یک تیک افتاده روی بقیه»:** the STFT options panel had THREE controls in one grid cell (the window combo, the β/σ boxes, the Remove-DC checkbox) rendering on top of each other — BUG-021, proper rows now. **(4) «اعداد dB روی‌هم‌افتاده»:** the peak markers keep a minimum separation (a 25th of the visible span — a new Core rule, tested in the console battery) so the labels never land on each other; with Fit they spread out. **(5) «aplay mask کار نمی‌کنه»:** it WORKED — and the next live frame erased it a quarter-second later (BUG-022). Now a live session HOLDS your edit (the hint says so once; Undo / Reset editor releases the refresh). **(6) STFT «جالب نبود»:** the waterfall's color ceiling was pinned at 0 dB — your sine's amplitude peaks at +2.9 dB in this dB convention, so the signal's top was clipped into the ceiling color. The ceiling now rides the data (only rises, never flickers). **(7) The DAC discontinuity:** no engine change — the FFT is showing you something real; row 9 is the inspection procedure (window + fit span) whose answer decides whether anything display-side remains.

| # | Action | Expected |
|---|--------|----------|
| 0 | Pull → close the exe → Rebuild (clean bin/obj) | builds clean |
| 1 | `tests\\run-tests.bat` | `Passed: 2737   Failed: 0` (2733 + 4 new DominantPeaks tests; the R257 build's 1 failure was my own DeepRing test bug — fixed; a different number → report only the number) |
| 2 | **The freeze retest (the headline):** the exact setup that froze — TRIGGERED 2ch/500k/50 ms with BOTH analyzers open, live FFT on CH1, let it run 60 s, watch the census | NO multi-second freezes — the UI stays responsive the whole minute (the render's compute left the UI thread; fmax should sit near the tick cost, not 1.7-2 s). If a freeze survives, copy the census block |
| 3 | **The span law:** same live session — look at the X axis; then click **Full (fs/2)**, then **Fit signal** | the live session STARTS zoomed to your signal's band (your 50 Hz line + harmonics readable, not a line at the far left edge); Full returns the whole 0..250 kHz; Fit zooms back — and the zoom KEEPS following the signal frame to frame (it no longer jumps back on the next refresh) |
| 4 | **The marker declutter:** at Fit span, read the peak labels on the spectrum | up to five labels, each on its own x position — the 50 Hz fundamental and its harmonics named with Hz + dB, no chips stacked on each other. The strongest peak's number is your dominant-peak reading (frequency + amplitude) |
| 5 | **The edit-hold (BUG-022):** while live, apply a mask (Apply) on the spectrum | the edit STAYS on screen (the shaded bands + the orange trace persist) and the hint says once: «Live refresh is HOLDING your spectrum edit — Undo / Reset editor releases it». Undo → the live refresh resumes on the next tick |
| 6 | **The STFT panel repair (BUG-021):** open the Spectrogram's SOURCE/ANALYSIS options | the Window combo, the β/σ boxes and the «Remove DC per frame» checkbox each sit in their OWN row — nothing overlapping, the checkbox clickable by itself |
| 7 | **The riding ceiling:** STFT → Run live on your 50 Hz | the waterfall's colors fit the signal (the legend's top follows the data, not a fixed 0 dB) — your line renders bright, the floor dark; if a louder component appears, the range rises to it (never flickers back down) |
| 8 | **The STFT accuracy cross-check:** with the scope on your 50 Hz, run BOTH analyzers live: FFT on CH1 (Fit span, read the fundamental's dB from the marker), STFT on CH1 (drag the freq marker onto the 50 Hz line, read the level) | the two numbers AGREE within ~1-2 dB (same samples, same amplitude-dB convention, different windows/frames — a small window difference is honest; a WILD mismatch means a real bug → report both numbers) |
| 9 | **The DAC discontinuity inspection:** feed the DAC output (the channel that looked discontinuous) to the scope, FFT live on it: first Rect (none), then Hann; both at Fit span | with Rect the discontinuity's broadband skirt shows; with Hann the window should clean the LEAKAGE (a sharp tone with sidelobes ~-31 dB down). If a broadband floor SURVIVES the Hann window, the discontinuity is IN THE SIGNAL (the DAC's own seams — a hardware finding, not a display bug). Note: in triggered mode the windows are RAW (BUG-020, open) — judge on a rolling run. Report which you see |
| 10 | **Still pending from the earlier cards (same binary, ride along):** R256 rows 3 (AC trigger coupling live), 5 (hidden channel), 8 (Search&Mark live), 9 (mask honesty rolling), 10 (Stop accounting); R257 row 5 (campaign on live), row 6 (the tap is free) | per their cards above — any that you already ran, just say «ran, ok» |

**Known open, honest list:** BUG-020 (triggered windows raw — row 9 judges around it), BUG-015 (RMS drift), BUG-019 (the sine verdict — closed as CONFIRMED, the discriminator row 6/7 of R256 still worth one run), the 100k pull-rate question, the 200 ms question, forensic FPS §14 (the decisive experiment).

---

## Previous card — R257 (the live-spectrum round) — the verdict: **TESTED ON THE BENCH — build 2732/1 (the 1 was MY OWN DeepRing test demanding 1000 samples from an 8-slot dest — CopyTail honestly clamps; fixed in R258, console expectation now 2737/0). The live analyzers WORK: real data on both, the trg census printed (BUG-017 bench-closed), trigger freq/duty read 50 Hz/50.0% STEADY (BUG-018 bench-closed), the AC census line was the SINE signature (BUG-019 confirmed). But the verdict opened R258, item by item: the FFT froze 1702/2007 ms with the analyzers open (fixed — the worker owns the render), 50 Hz sat unreadable on the 250 kHz axis (fixed — the span law), the marker labels piled on each other (fixed — DominantPeaks), Apply-mask looked dead on live (BUG-022, fixed — the edit-hold), the STFT panel had a checkbox fallen on the combo (BUG-021, fixed), the waterfall clipped at the 0 dB ceiling (fixed — the riding ceiling)**

**What changed, in one breath:** both analyzer windows were demo/file-only — the FFT's "Demo signal" (the seeded 1 kHz+2 kHz+3 kHz tone) and the spectrogram's "Demo chirp" (the fabricated 200-4200 Hz wobble behind "Run live demo") are **RETIRED from the UI** (your real-data law, now on the analyzers). The real source is the **scope's own live stream**: the board carries one session and the oscilloscope owns the wire, so the analyzers TAP the scope (a hub, the same pattern as the serial dashboard) — with no analyzer listening, the scope's hot path pays one boolean read, nothing else. Rolling feeds the channel-processed ACQUIRED stream (exactly what the scope's own measurements see); triggered feeds the raw captured windows (the trigger path bypasses the channel coupling — a found gap, BUG-020, open; the window's hint warns and Remove-DC is the honest answer there). The FFT refreshes the newest block 4x/s through the SAME analysis engine as a file; the spectrogram's waterfall advances one frame per hop on a worker thread (the UI never pays for a 2.5 MS/s tick), only NEW samples feed it, and a reader that falls behind says how many samples it dropped. The EMC mask campaign's "fresh unit per verdict" is now a fresh live snapshot per iteration.

**The R256 rows below are still pending — your last build died before them. Same binary, run them together.**

| # | Action | Expected |
|---|--------|----------|
| 0 | Pull → close the exe → Rebuild (clean bin/obj) | builds clean |
| 1 | `tests\\run-tests.bat` | `Passed: 2733   Failed: 0` (2726 + 5 from R256 + 2 this round: the tap's cursor primitive, pinned twice — a different number → report only the number) |
| 2 | **FFT LIVE (the moment of truth):** start the scope ROLLING on your 50 Hz (500 kS/s, 2ch), open FFT Analyzer → pick CH1 → «Live scope ▶» | it attaches (no refusal — the hint names the mode/rate) and the spectrum refreshes ~4x/s: your 50 Hz fundamental at its true level, the harmonics, the noise floor. Drag the timebase/rate on the scope — the next refresh follows |
| 3 | **FFT LIVE on triggered:** stop, start a TRIGGERED run, live again | it still works — the hint says «triggered windows are RAW, pre-coupling»; the spectrum shows the window's content stepping with each capture (enable Remove DC if the DC bin towers) |
| 4 | **The waterfall:** open Spectrogram (STFT) → «Run live» while the scope rolls | the waterfall scrolls with REAL data — your 50 Hz line steady at its frequency, one frame per hop; the markers read dB at their intersection; no UI freeze (the frames compute on a worker) |
| 5 | **The campaign on live data:** FFT Analyzer → enable the spectrum mask → Campaign ▶ (run-until) while live | each verdict analyzes a FRESH snapshot (a production line sampling fresh units) — the pass/fail statistics accumulate on real data |
| 6 | **The tap is free:** stop the live sessions, run the scope 60 s with both analyzers CLOSED, watch the census | identical numbers to your usual rolling census — the tap costs nothing when nobody listens |
| 7 | **R256 rows 2-10 (pending):** the trigger freq/duty moment of truth, AC trigger coupling LIVE, the census in trigger mode, the hidden-channel row, Search&Mark on a live window, the mask's rolling refusal + origin note, the 200 Hz AC discriminator, the generator's exact settings | per the R256 card above |
| 8 | **Known open, honest list:** BUG-020 (the trigger path shows raw volts — coupling/probe/invert apply in rolling only; its round comes), BUG-019 (the sine verdict — row 7's settings answer names it), BUG-015, the 100k question, the cursors | — |

---

## Previous card — R256 (the continuous-measurement round) — the verdict: **NEVER REACHED THE BENCH — the build died on CS7036 x8 (eight multi-line self-test calls missed the new sampleRateHz argument; hotfixed same day, static check #124 is the stand-in). Its rows 2-10 are STILL PENDING and ride with the R257 card below — same binary, one bench sitting**

**What changed, in one breath:** the trigger loop used to wipe its measurement engine with every captured window — a 20 ms window at 50 Hz holds ONE cycle, so frequency needed two edges and duty a complete pair: 0/0 capture after capture, a real number only on the odd phase-aligned window (your «بین صفر و یک عددی مدام جابه‌جا می‌شه»). Now the RECORD (Vpp/mean/RMS per capture — bench semantics) resets per window while the EDGE measurement (the crossing rings, the Schmitt reference, the sample clock) runs continuously — a scope's frequency counter counts edges continuously; now so does the scope. The python twin caught a second bug inside the fix: a per-window rebuild of the Schmitt reference mints FALSE crossings on a window that opens on the low phase — the reference is run-continuous now. **AC trigger coupling runs LIVE**: the trigger signal passes the SAME 10 Hz DC-blocker your vertical channel uses (one engine — live, file replay, the array Find; the «whole capture's mean» refusal and the level-shift are retired). **The census prints in trigger mode too** (it lived inside a call only the rolling status ever made — and the GC counters now re-baseline with every trigger run). Hidden channels name themselves in the measurements panel («hidden — still streaming», dimmed). Search&Mark works on the live triggered window (the status names the capture). The mask refuses rolling loudly and its verdict names the origin — **that «mysterious marker at the start» was the mask band edge sitting ON the trigger point (t=0)**. And Stop's wire accounting settles a quarter-second before reading the counters — the last in-flight datagrams were being booked as «unaccounted».

**The AC rolling rms riddle — SOLVED IN THE LAB, one bench row to name it:** two python tools (the new twin + the R249 scratch) agree — your scope's exact engines, fed the board's 50 Hz SINE tone (the R248 bench capture), reproduce your logged AC census lines almost digit-for-digit: Vpp 3.6-3.8 (the coupling pedestal's first crest lives in the since-start max forever), rms 0.985 (the settled sine), duty 38-41% (the pedestal skews the reference — a symmetric sine reads an honest-but-meaningless duty), freq 50.00 exact. NO square input can reproduce your lines, and the coded corner reads square duty/frequency EXACTLY — so the engine is honest and **your signal was a sine, not a square** (the «AC breaks duty» physics story is dead). Row 7 names it from your generator's screen; row 6 validates the engine on a KNOWN square at 200 Hz where the corner is transparent.

| # | Action | Expected |
|---|--------|----------|
| 0 | Pull → close the exe → Rebuild (clean bin/obj) | builds clean |
| 1 | `tests\\run-tests.bat` | `Passed: 2731   Failed: 0` (+5 tests this round: the continuous measurement law ×4 + the AC end-to-end; a different number → report only the number) |
| 2 | **Trigger freq/duty — the moment of truth:** TRIGGERED on your 50 Hz, 2 ms/div (a 20 ms window), Normal mode, let it run 10 s and watch the measurements panel + the census lines | freq reads **50 Hz steady** and duty reads your generator's setting STEADY — no more 0/«عدد» flicker. The census lines print every second (`mode=trg trg=N/s meas=...`). Vpp/mean/RMS still describe the LAST capture (that is per-window bench semantics — correct) |
| 3 | **AC trigger coupling LIVE:** set coupling = AC on the Edge trigger, level mid-scale on your 50 Hz, Run | NO refusal — it triggers. A large DC offset on the signal no longer moves the firing point (the level rides the coupled trace). Then try a heavily offset signal (or touch the probe): still fires |
| 4 | **The census in trigger mode:** any trigger run with the log open | one census line per second with `mode=trg`, `trg=N/s` (captures per second) and `meas=` per channel — the numbers you were missing last round. GC counts start with the run (no previous-run ghosts) |
| 5 | **Hidden channel:** uncheck CH2's display while a 2-channel run measures | CH2's row dims and reads «CH2 (hidden — still streaming)» — its numbers stay (the acquisition is real), the silence is gone |
| 6 | **THE AC DISCRIMINATOR (the rms riddle):** generator = a KNOWN square, 200 Hz, 4 Vpp, duty 30% → run ROLLING with the channel coupled AC, 30 s | at 200 Hz the 10 Hz corner is transparent (gain 0.999). The twin's pinned expectations: **freq = 200.0 exact, duty = 30.0% exact** (the corner cannot bend duty), mean ≈ +0.05, **rms ≈ 1.84** (= 4·√(0.3·0.7), the DC removed), and **Vpp ≈ 5.3, NOT 4.0** — the since-start min/max never forgets the coupling transient (the run-in pass; BUG-015's family, honest). If freq/duty/rms read right, your 50 Hz census lines were the generator's waveform, not the scope — row 7 names it. If they read WRONG, copy the whole census block |
| 7 | **The generator's exact settings (the never-answered question):** read the generator's screen for the 50 Hz signal of your last round — waveform type, Vpp, offset, duty, output load | write the five values in your report — with them the twin reproduces (or refuses) your logged lines EXACTLY |
| 8 | **Search&Mark on a live window:** while TRIGGERED runs, set an Edge search and press Mark all | marks appear on the live window (▲ at the fires); the status names «capture #N» and says the marks stay until re-marked or cleared. In ROLLING the button refuses with the reason (no fixed window) |
| 9 | **Mask honesty:** enable the mask while ROLLING | a loud refusal: «the mask tests triggered windows… rolling's axis is absolute run time» — no silent off-screen bands. In trigger mode the verdict line ends with «t=0 is the trigger point» — the band edge you saw at the start IS the trigger point |
| 10 | **Stop accounting:** Stop a 500k run after ~30 s | the finals line's «unaccounted» is 0 (or single digits) — the 250 ms settle lets the last datagrams land before the counters are read |

**Known open items (not this round, honest list):** BUG-019 (the AC rms riddle — rows 6-7 are its measurement), BUG-015 (RMS drift — same family), the 100k pull-rate + freeze question, Single-shot repro, the cursors, PushCaptureHistory/RefreshHistoryList race. **R257 is declared: FFT Analyzer + STFT go real-time live** (today both are demo/file-only — the inventory is done; the speed techniques ride over).

---

## Previous card — R255-b (the real-data trigger round) — the verdict: **TESTED ON THE BENCH — build green 2726/0, the freeze storm DEAD (Stop instant, no multi-second freezes), Stop→Run clean; the round's new findings: trigger freq/duty flickered 0↔number, AC trigger coupling refused live, the census printed nothing in trigger, hidden channels still measured, and the mask sat silent in rolling — all five root-caused and fixed in R256**

**Your last round's verdicts, from your own log:** the build was green (2726/0 — the two hotfixes landed), frequency exact in every run, and the freeze storm you asked me to investigate is now root-caused with your timestamps (below). Your duty numbers: the steady per-second values are the scope reading right; the slow DRIFTS between runs (41.3% → 29.3% while Vpp climbed 4.42 → 4.71 V) are your generator being twiddled — the two moved together, which is the signature of the source, not the instrument. The per-second jitter that remains is ~±0.3% — that is the window-cycles physics (a 20 ms window holds one 50 Hz cycle), not a bug.

**The freeze storm (your log 22:45-22:48) — the anatomy, from your own lines:** TWO causes, stacked.
1. **The opener — the Stop path ran on the UI thread:** waiting the capture task (up to 1.5 s) + the board's STOP roundtrip (up to 5 retries = 2.65 s) + Close — every Stop/option-change could block the UI for seconds.
2. **The drowning — every capture queued a FULL redraw:** while the UI was stalled, the trigger loop kept queuing redraws; the backlog only drained when the run STOPPED — that is why your freezes ENDED with a "ENF board finals" line every time (the finals line is written by the same stop path). The 26.2 s monster = a backlog of dozens of frames.
**The fix:** Stop is now instant on the UI thread (the device teardown — STOP roundtrip, finals, Close — runs on a background task), and the display shows the LATEST capture only (the backlog can never exceed one frame). A wire loss still surfaces in the hint and the log, as before.

**What else this round did (your four rulings, verbatim):**
- **«چیزهای علیکی و تست را خارج کن» — the proof bench is GONE from the trigger panel** (Load signal / Run check / its status text). The trigger tab is now a real-data surface, full stop — Search&Mark and Zone stay (they work on the shown real data), Segmented stays (it is a real acquisition mode). The 13-family golden table still runs in the console self-test (TriggerProofTests) — the coverage moved, it did not disappear.
- **«math برای خودشه» (BUG-016) — the rolling math trace now draws ON the channels' time grid.** Root cause: line 5 was appended on its OWN sample counter, which fell behind the channels at every math pause (and reset to zero at every formula re-apply) — a derived trace needs its parents' sample NUMBERS. Now every math sample carries the channels' absolute index, and the operand queues pair at their aligned overlap (a channel that lags one slice no longer drops its partner's samples — they pair next tick; the gaps that remain are honest holes, never compressions).
- **«Time Division در تریگر ناقص است» — s/div is now LIVE per capture in trigger mode.** The old code froze the window at Run and re-armed the whole run (a full device stop + open) 400 ms after every drag-settle. Now the next capture after your drag is simply the new window. Only segmented runs still re-arm (their windows are fixed at collector construction).
- **Rolling stays** (your ruling: «اشتباه گفتم، نگهش دار») — untouched except the math alignment.

| # | Action | Expected |
|---|--------|----------|
| 0 | Pull → close the exe → Rebuild (clean bin/obj) | builds clean |
| 1 | `tests\\run-tests.bat` | `Passed: 2726   Failed: 0` (no test count changed this round — code-behind work; a different number → report only the number) |
| 2 | **The proof bench is gone:** open the trigger tab | NO "Load signal", NO "Run check", NO proof status text — the panel starts at the real trigger controls; Search&Mark, Zone and Segmented still there |
| 3 | **Math on the channels (the moment of truth):** 2ch rolling (500 kS/s, 100 ms slices), apply `CH1+CH2`, let it run 30 s, then drag the view (or change s/div) | line 5 sits ON the channels — same instants, its features aligned with CH1/CH2's crossings; a pause leaves a HOLE, never a shifted region. Then re-apply the formula mid-run: the new trace continues at the SAME time position (no restart at t≈0) |
| 4 | **Math, lag pairing:** while rolling with math live, hide CH2 for ~3 s (checkbox), re-check it | while CH2 is hidden the math line keeps drawing (CH2 still streams — display-only law); after re-check the sum continues aligned (a small hole at worst) |
| 5 | **Time/Div live in trigger:** start a TRIGGERED run on your 50 Hz, then drag s/div from 2 ms to 10 ms/div and back, mid-run | the NEXT capture already uses the new window (window in the status line changes; the trace's time span follows the knob) — NO run restart, NO stop/open churn, the Run button never flickers. Segmented may still re-arm (its nature) |
| 6 | **The freeze storm — the moment of truth:** repeat your 22:45 sequence: a 90 s 500k/500 ms rolling run to buffer saturation, Stop, then several short trigger runs with option changes, Stop each | Stop returns INSTANTLY (no multi-second "not responding"); the ENF finals line still appears in the log (now from the background teardown, a second or two later); NO 1.5-26 s freezes anywhere in the log's freeze report. If any freeze > 1 s remains, copy the freeze lines + the 3 log lines before them |
| 7 | **Quick regression — rolling still smooth:** 60 s rolling 500 kS/s / 100 ms with the census on | fps in your usual 41-85 band, drop=0 while buf < 1M — the same numbers as your last round (this round did not touch the drain law) |
| 8 | **Stop→Run quick restart:** Stop a run and IMMEDIATELY press Run again (within a second) | the new run opens (the previous session's teardown completes first, bounded); no "no response on UDP" error, one session on the board at a time — finals for the old run still in the log |

**Known open items (not this round, honest list):** RMS drift verdict (BUG-015 — your censuses now carry mean/RMS per second; the 500k/500 ms run's Vpp/avg/RMS all climbed together 3.52 → 4.71 V — that is the generator, and the BUG-015 discriminator needs a same-signal A/B), the 100k pull-rate question (your 500k pulls never exceeded ~587 kS/s), Single-shot repro, the cursors. Rolling's buffer-saturation drop (10.4 M overflow-dropped over 92 s) is the drain-vs-arrival law at buf>1M — its round is coming; this round was your four rulings.

## Previous card — R255-a (the continuity round) — the verdict: **TESTED ON THE BENCH — build green 2726/0, math continuity + live toggles confirmed; the round's censuses convicted the generator (duty drift = Vpp drift) and caught the freeze storm + BUG-016 (math time phase), both fixed in R255-b** (the continuity round — math fixed, channel toggles live, and the trigger-vs-rolling investigation; ~25 minutes)

**First — your last round's verdicts, from your own paste:** the display modes are FIXED (your X-Y segment: tick 6-9 ms, no oven — «بخش display درست شد» ✓), the duty law is STEADY (28.8%/29.5% for minutes, and your t=1-5s lines show it reading 50.0% on the first signal then tracking your generator changes exactly — the median law works), frequency exact, Vpp plausible, 1ch tick 3 ms. Two of your named bugs are now root-caused and FIXED in code; the third (RMS drift) is instrumented — the honest status is below.

**What was broken and is fixed (verify with rows 2-4):**
- **MATH (BUG-012):** the rolling path fed this tick's raw arrays into a STRICT evaluator — the first tick where one channel's ring had no complete slice (or a different slice count) THREW, and the error handler killed the formula and cleared the line. That is your «یه لحظه چیزی میاد و می‌ره». Worse, a live formula forced BOTH channels off the fast slice path (the "disruption"). Now: the math channel evaluates the COMMON PREFIX (a missing channel pauses the line for that tick, never kills it), rides the same fast path as everything else, and only a genuinely bad formula dies — after ~2 s, with its message.
- **Channel toggle (BUG-013):** unchecking CH1/CH2 called the "configuration changed — press Run" stop. Now the toggle is DISPLAY-ONLY mid-run: the trace hides instantly, the run keeps running, the channel still streams and measures (the census keeps its numbers — hiding it must not lie about the wire). The device channel set is renegotiated at the next Run, as before.
- **A latent one found in review (BUG-014):** under Peak/HiRes/Envelope the math trace ran 2× fast on the time axis. Fixed with one rate.

**Your trigger-mode discovery — the honest state:** trigger mode is now INSTRUMENTED (before this round the census was rolling-only — your trigger runs were BLIND in the log, which is why no census lines appear after 21:29:32). My code-reading hypothesis: rolling drains and appends EVERY tick (~125×/s) while triggered pulls one window per trigger event (≤25×/s by its 40 ms pacing) and redraws statically — less chart work per second, especially at 100k. And the numbers "looking right" in trigger has a semantics reason you should know: **triggered stats measure the LAST CAPTURED WINDOW** (like a real scope measures the record) — a 50 ms window holds only 2.5 cycles of your 50 Hz, so duty wobbles per capture (your «CH1 متغیر شده»); rolling measures since run start (steady). Both honest — different questions. Rows 5-6 settle the performance claim with numbers.

**A confession before the card:** while writing the R254-a card I accidentally deleted the history cards below it (the previous-cards archive — ~1700 lines). Nothing outside `MANUAL_TESTS.md` was touched, and this round restores the archive from git and adds a static check (#117) so a card write can never silently eat the history again. The lesson (leftover scan after every batch) is back on the wall.

| # | Action | Expected |
|---|--------|----------|
| 0 | Pull → close the exe → Rebuild (clean bin/obj) | builds clean |
| 1 | `tests\\run-tests.bat` | `Passed: 2726   Failed: 0` (2722 + 4 new math-continuity tests; a different number → report only the number) |
| 2 | **Math, the moment-of-truth:** start 2ch rolling, apply `CH1+CH2`, watch line 5 for 30 s | the sum trace STAYS — it no longer vanishes; the census fps/tick stay in the normal band (math no longer drags the fast path) |
| 3 | Math abuse: while rolling, apply a broken formula (e.g. `CH1+`), then re-apply `CH1+CH2`; also toggle a channel off/on with math live | the broken formula dies within ~2 s WITH its message; the good one lives; the sum keeps updating while a channel is hidden (it still streams) |
| 4 | **Channel toggle, the moment-of-truth:** while 2ch rolling, uncheck CH2 | the CH2 trace hides INSTANTLY and **the run keeps running** — no Stop, no pressing Run; the census still prints 2ch `meas=`; re-check → the trace returns. Then stop, uncheck CH2, press Run → a 1ch run (the device set follows the checkboxes at Run — as before) |
| 5 | **The RMS discriminator (your drift report):** one 60 s rolling run, copy the census; then one 60 s TRIGGERED run on the same signal, copy the census | `meas=` now carries **mean and RMS** per second (format `Vpp/avg/rms/freq/duty`). If triggered's rms decays over the minute too → the SOURCE droops (the board's output settles); if only rolling's does → the app. Either way it becomes data, not a feeling |
| 6 | **The 100k question:** 30 s ROLLING at 100 kS/s + 30 s TRIGGERED at 100 kS/s, same signal, copy both censuses | the trigger lines now show `mode=trg` + `trg=N/s`; compare g50/g95/upd/rnd between the two — this decides WHY trigger feels faster, with numbers |
| 7 | **Single:** try it on a running signal — one sentence: what you did, what it did | its own round next; a repro sentence is all I need |
| 8 | **Generator settings:** what are CH1 and CH2 actually set to (freq/duty/Vpp)? | closes the duty story: rolling read CH1 28.8% steady and CH2 29.5% (then 36.5% in your last run) — if the generator says 30%/30% we are exact; trigger's «CH2=50%» then means the generator changed between your tests |

**Acceptance for this round:** rows 2-4 (math alive, toggle live) + the two 100k censuses + the generator answer. (Audit: the complete option inventory now lives in `docs/SCOPE_OPTION_AUDIT.md` — 15 bugs found / 9 fixed; BUG-015 = the RMS drift, open and instrumented.)

## Previous card — R254-a (the control-surface round) — the verdict: **TESTED ON THE BENCH — two wins, two escapes**

- **Display-mode clean-slate ✓ PASSED** — his words: «بخش display درست شد و آپدیت می‌شه خوب»; his log's X-Y segment (t≈160-190s) shows tick 6-9.7ms, fps 49-71 — the 150ms oven is dead.
- **The duty EDGE law ✓ PASSED** — steady 28.8%/29.5% for minutes (and the t=1-5s lines read 50.0% on the first signal, then tracked his generator changes exactly — the median law works).
- **Math ✗ still broken** — «یه لحظه چیزی میاد و می‌ره» → root-caused as BUG-012 (the strict evaluator killed the formula on the first transient tick) + the slice-law abandonment; FIXED in R255-a.
- **Channel toggle ✗** — unchecking a channel stopped the run → BUG-013; FIXED in R255-a (display-only toggle).
- Single ⚠ still unproven — its own round. Console self-test not pasted (expect 2722/0 on R254-a builds).

## Previous card — R253-c (the real-data law + THE decisive FPS experiment) — the verdict: **THE LAW PASSED ON THE BENCH** (every R254-a/R255-a log is real-data: 2ch/500k fps 48-101, drop=0, g50 15-19ms, wire=0g); the §14 decisive FPS experiment itself was never run and stays open

**Your ruling, implemented: the scope is a REAL-DATA instrument.** The synthetic sources are retired — every enabled channel is served by the ENF board, nothing else. Gone from the UI: the Waveform selector and the Frequency/Amplitude/Offset/Duty/Noise fields on both channels (they configured the fake generators). Gone from the code: every path that fabricated samples (sine/square/noise/DC generators, the serial taps, the PAL demo, the local simulation backend) — the scope literally cannot invent data anymore. Kept: everything REAL — enable, V/div, position, coupling, probe, BW limit, invert, deskew, the whole trigger system, cursors, math, stats, deep measure, and replaying real `.enfcap` captures. A pre-R253-c saved config loads cleanly (its generator keys are ignored).

**And the FPS investigation you ordered — done properly, one layer deeper** (`docs/FPS_FORENSICS.md`): the whole path re-walked from socket to presentation, closed hypotheses separated from open ones, and — most importantly — **two new instruments ship in the census**: every second now prints `g50/g95/g99` (the frame-gap distribution's median and tail) and `gN` (the count of mega-gaps > 50 ms), plus `upd=/rnd=` (how many chart updates vs how many actual renders). Why this matters: an average of "25 fps" can mean two completely different diseases — steady frames interrupted by rare huge stalls (environmental), or a pipeline that jittery-cannot hold cadence (ours to fix). **No FPS average in history could tell them apart. This census line can.** The document names the strongest hypothesis (bimodal: steady pipeline + environmental composition gaps — every phase we can measure is small, stalls are rate-independent, GPU load rescues them), the evidence for and against it, and exactly which reading of the new numbers confirms or kills it.

**THE experiment (the decisive one — this is the run the whole investigation was built for):**

| # | Action | Expected |
|---|--------|----------|
| 0 | Pull in `D:\Projech_OcsFFT\git3` → close the exe → Rebuild (clean bin/obj) | builds clean |
| 1 | `tests\run-tests.bat` | `Passed: 2720   Failed: 0` — unchanged (the new instruments are counters, not self-tests; a different number → report only the number) |
| 2 | **The UI sweep:** the scope's channel panel shows ONLY Enable + V/div + Position per channel — no waveform/frequency/amplitude fields anywhere; a run works with the board exactly as before (channels enabled = board channels) | two lean front-end panels; nothing fake left |
| 3 | **THE decisive run, machine otherwise idle: 1ch / 500 kS/s for 60 s → then 2ch / 500 kS/s for 60 s, back-to-back in the same session.** Copy the census (Tools → Copy performance census) after both and paste both | each line now carries `g50/g95/g99 ms gN= upd= rnd=` — THE data the forensics document needs |
| 4 | Read the new numbers with me | the three readings that decide everything are in the card's acceptance row below |

**How to read row 3's numbers (the verdict table):** ① `g50` ≈ 16-33 ms with `gN` ≤ 2 and huge `g99` → **bimodal/environmental** — the pipeline's cadence is fundamentally sound, the enemy is the stall class (then the driver fix is the road and we close the FPS front that way). ② `g95/g99` growing with the channel count → **cadence failure inside the pipeline** — and `rnd=` tells us whether the renderer repeats work (fix: one batch law) or the scheduler starves. ③ `upd` >> `rnd` with `rnd` ≈ fps → SciChart's coalescing works; appends are innocent. ④ `rnd` >> fps → redundant renders — the next law round is already designed. Paste both censuses and the verdict names itself.

**Acceptance for this round:** rows 2-3 — the lean real-data UI, and the two back-to-back censuses with the new fields. (The hunt: 8 found / 3 fixed, unchanged this round; the forensics document IS this round's hunt contribution.)

## Previous card — R253-a (the two-channel law) — the verdict: **PENDING** (superseded by ENF's real-data ruling before the test ran; the law stands and is pinned by static check #113)

## Previous card — R252-c (the chart lifecycle) — the verdict: **PENDING** (superseded by ENF's two-channel decision before the test ran) — the leak fix stands and is now pinned by static check #112; the DigitalLaneChart twin (BUG-008) was caught and fixed one round later in R253-a

## Previous card — R251-s (the lockstep ledger) — the verdict: **PASSED COMPLETELY — long-term pull spread 0.05% (5,959k/5,962k/5,962k against a 1% bar), `lock=` never grew past 8.2k through the worst stall storm yet (fps 9-26, fmax 1275ms, 13.5M overflow — all environmental, the alignment held THROUGH it), and the 3x100k run's t=7s was the law's hard-case proof: `pull=8k/8k/8k` with `buf=209k` held back for the missing siblings; the 2x100k run was flawless end-to-end (fps 38-46, drop=0, 0 gaps, produced=sent)** → the alignment war is closed; the remaining 500k front is the driver question

## Previous card — R251-r (the honest refusal + the WebGL experiment) — the verdict: **a triple confirmation** — console 2718/0; 3 x 1M REFUSED before the board opened (the guard works); the 117 s run produced = sent = 58.7M with phase-2 fps 43-56 (53-85 late), and even 3 x 100k stalled 490-968 ms (the stall is rate-independent, environmental — the final nail); WebGL load "more or less" convicted power management (first phase bled, then fps 83) → but the pump overflowed 20.0M (~34% of the run) and the deficit seconds still biased CH1 ≥ CH2 ≥ CH3 (worst 476k/464k/456k) → R251-s: the lockstep ledger

## Previous card — R251-q (the rotating head) — the verdict: **PASSED COMPLETELY — pull= stayed equal in EVERY second of both runs (even 272k/269k/269k in the worst deficit seconds), the ~1.4 s trace gap is dead; and the 71 s run's second half (t=28-71) was the target itself: fps 44-52, drop=0, the wall draining 914k → 108k** → the only remaining obstacle is the stall pattern, and R251-r's experiment decides it

Two runs. Run 1 (3 x 500k, 71 s): two phases — t=1-27 the stall pattern (fmax 350-741 ms, wall pinned at 1.05M, bled 280-675 kS/s in the stall seconds; 3.49M total ≈ 3.2% over the run, all of it in phase 1; 23 wire gaps + 66,680 unaccounted, all accumulated during the pinned phase — socket backpressure, the wall's symptom); t=28-71 PERFECT (fps 44-52, drop=0, buf 914k → 108k monotonic — the 0.8 debt box repaying ~18k/s net once the stalls stopped; box saw-toothed to 0.5 at t=65-67 when the debt cleared). Run 2 (3 x 1M, 38 s): alignment held everywhere (629k/625k/625k at the worst) but structurally over capacity — the board itself dropped 6.9M at the source (sender ~2.4M samples/s), the host wall bled 1.5-1.8 M/s in stall seconds; fps 7-35. The startup freeze watchdog fired once (1,569 ms — the known first-surface freeze, now covered by the splash).

## Previous card — R251-p (the fair share) — the verdict: **WORKED as designed, and named the next bug** — healthy seconds read pull=565k/561k/561k at 3 x 500k (CH3's starvation dead), 3 x 200k ran 35 s drop=0, the finals cross-check counted 13 real gaps + 47,643 unaccounted the old build stamped "0 gap", and 3 x 1M proved beyond the board itself (2.9M dropped at the source) — but the tail-cut residue biased CH1 ~88k/s over CH3 at over-capacity rates, compounding into the ~1.4 s trace gap ENF photographed → R251-q: the rotating head

The nine runs (17:35-17:39): 3ch/100k 33 s (fps 7-36, box saw-tooth, drop=0); 2ch/100k 13 s (fps 38-74); 2ch/100k again 12 s (fps 12-21, ~700 ms draws); 3ch/200k 35 s (drop=0, buf ≤ 246k, never pinned); 2ch/200k 11 s (drop=0); 3ch/500k 25 s (fps 8-33; pulls equal in the healthy seconds — the fair share's proof; the wall pinned at t≈18 under the ~700 ms stall cluster and bled 3.78M; 13 wire gaps + 47,643 unaccounted, all during the pinned phase = host-side socket backpressure — a symptom of the wall, not a cause); 2ch/500k 13 s (pinned once at t=11, one 333k drop second, recovered); 2ch/1M 1 s (fps 50, clean); 3ch/1M 16 s (fps 44-62 — the stall-free outlier; board dropped 2.9M at the source, host 9.1M, 2,768 unaccounted). The FPS clue of the day: stalls ANTI-correlate with load — every ≤500k run ate recurring 400-700 ms draws while BOTH 1M runs drew 8-11 ms clean: heavy load keeps the iGPU's clocks up (the power-management signature; row 4's experiment decides it). The capacity math also closes the 3 x 500k question: with ~35% stall duty the net drain (~1.46 M/s) sits under the 1.5 M/s arrival — no box depth repays that; the stall fix is the only road (at box 0.8 the headroom over 3 x 500k is 49% once the stalls die).

## Previous card — R251-o (the verdict round + the warm splash) — the verdict: **the per-present ceiling was OVERTURNED by your own 19-run paste** — 2ch/100k drew 41-107 fps (peak 107), 1ch 54-62, 3ch 49-99: no 25-35 ceiling exists, the drain path (CH3 starvation + the 0.5-box deficit) was the real bottleneck → R251-p: the fair share. The warm splash shipped and stays; the AA defaults (both on) stay

The 19 runs (16:20-16:31): consecutive 2ch/100k sweeps 39-80 → 63 → 41-56 → 42-80 → 49-64 → 76-107 fps; 1ch/100k 54-62; a 3ch run 49-99. Environmental ~500 ms stalls persist (one 1114 ms) but no ceiling. The same paste carried the two drain bugs (CH3 at 20-50% of CH1/CH2's pull; the 1.4 M/s box vs 1.5 M/s arrival at 3 x 500k) and the dishonest "0 gap" (6,174 unaccounted at 2x1M) — all fixed by R251-p. Rates re-verified from the same paste: 240 MHz divides exactly at 1M/500k; 200k keeps a constant ~-0.03 Hz; nothing above 1M runs.

## Previous card — R251-n (the sharpness tax) — the verdict: **ZERO EFFECT** — both AA arms read the same steady 21-39 fps (chart visible); the fps is point-count-independent too (500 points = 20k points), so the cost is a FIXED per-present tax on the HD 530's driver path; the post-F9 second read 58 fps (the GPU clock burst) = the power-management signature → R251-o: the verdict + the warm splash

Four runs in two arms. Arm 1 (both AA off, 56 s): steady 21-39, chart-off stretch 43-60; a 979 ms freeze (worst of the saga) and a 16-s stall cluster — drop=0 every line, 253,698 staged undrained at Stop, finals clean (5,614,959 = sent). Arm 2 (fullscreen off, series on — three runs 7-28 s): steady 13-31, chart-off 47-61, 485k undrained on the roughest run — drop=0 everywhere, finals clean every time. The AA switches change nothing measurable on this machine; the defaults (both on) are the shipped config. The wall is now 4-for-4 on stress runs with zero losses. Locked settings unchanged: Auto-detect + force-wait on + unlimited.

## Previous card — R251-m (the stall wall) — the verdict: **HELD — drop=0 through everything, including two pull=0 seconds and a 16-second stall cluster (61 s run, buf peaked 522k of the 1M wall, pump moved 18,204,417 = 3 × 6,069,004 produced − 2,595 still in the border rings)**; the healthy run drained 10.6M with 13,965 undrained → the ring-bleed class is closed; the steady-state fps is the only open front → R251-n

Two runs. Run 1 (61 s, the stress run): ~21 stall-seconds (fmax 400-646 ms), the tail t=44-59 = stall EVERY second, two census seconds swallowed whole by freezes (DispatcherTimers do not fire mid-freeze — t=7/15/39/50/54/57 missing), pull=0 S/s at t=55-56 (the UI thread drained NOTHING for entire seconds) — and drop=0 in every line, 0 overflow-dropped anywhere in the chain, finals clean. Run 2 (35 s, healthy): fps 25-34 steady, buf mostly < 10k, 13,965 undrained of 10,643,085 moved. The startup freeze stays 1.8-2.5 s (first-surface engine init — on the watch list). Honest boundary: the wall is 1M samples/ch (~10 s at 100 kS/s); a stall-EVERY-second regime nets ~+28k/s/ch into the wall — run 1's cluster would have reached the wall's end after ~35-40 more seconds. The wall absorbs STALLS of any length; a SUSTAINED under-drain regime is the fps problem — which is R251-n's to fix.

## Previous card — R251-l (the frame cap) — the verdict: force-wait WON (drop=0 through every stall), cap-30 LOST (2,449,723 dropped) → the stalls are environmental; R251-m builds the structural wall

Arm A (force-wait ON + unlimited + D3D11): fps 19-26 typical with dips to 10-16 in stall seconds, ~9-10 spikes of ~500 ms in 53 s (including one at the F9 transition with the chart off), buf peaked 136.5k — **but drop=0 in every second and clean finals**. Arm B (force-wait OFF + cap 30): stalls clustered ~1.8 s apart, buf pinned at 262,144 again and again, **2,449,723 overflow-dropped in ~45 s** (~54% of everything the board sent), and the cap did not even govern the UI pass rate (chart-off seconds read 72-79 fps). Locked settings: Auto-detect + force-wait ON + unlimited. (The paste's first run was the stale D3D9 config — noted, no census; the self-test's two "not json" config warnings are its own negative fixtures.)


## Previous card — R251-k (the engine A/B) — the verdict: D3D9 did NOT cure the spikes and added a constant ~50 ms per-pass cost (even a 200-point window drew 50-65 ms; the hidden chart cost 61-63 ms) — D3D11's normal draws were 6-13 ms → back to Auto; the spikes are backend-independent → R251-l

**Your F9 test ended the investigation: the chart's own DRAW is the stall.** With the chart visible the draw ran up to **506 ms** (dmax — on a series of only ~9.4k points per channel, which SciChart draws in single-digit milliseconds on a healthy machine); hidden, the app instantly sat at **55-60 FPS with 8-11 ms draws** and the backlog drained. Every app phase stayed innocent the whole time. That leaves the GPU/driver path — and your machine's iGPU (HD 530, 128 MB VRAM) is running SciChart on **DirectX 11** (the log said "Use Direct3D9 - False").

This build adds the official engine levers (Settings → Performance → CHART RENDERER, effect after restart — the startup log line `SciChart engine backend —` names what actually engaged):

- **DirectX backend:** Auto-detect / **DirectX 9c** / DirectX 11
- **Force wait for GPU** — the documented lever for drivers that report GPU idle wrongly (the classic Intel iGPU stutter class)

| # | Action | Expected |
|---|--------|----------|
| 0 | Pull in `D:\Projech_OcsFFT\git3` → close the exe → Rebuild (clean bin/obj) | builds clean |
| 1 | `tests\run-tests.bat` | `Passed: 2682   Failed: 0` (unchanged — engine round) |
| 2 | Settings → Performance → DirectX backend = **DirectX 9c** → OK → restart | the startup log: `SciChart engine backend — GPU (DirectX 9c).` |
| 3 | Ctrl+F5, the same state (3ch, 100 kS/s, 20 ms), 30 s | **the moment of truth: dmax stays small (no 400-500 ms draws) and fps holds 40-60** |
| 4 | Tools → Copy performance census → paste | the D3D9 census |
| 5 | If D3D9 did NOT cure it: Settings → also tick **Force wait for GPU** → restart → 30 s → paste | the deterministic-submission census |
| 6 | Whichever mode wins, leave it — and note it in your reply | the config persists; "auto" stays the default for other machines |

**The decision table:** D3D9 cures it → the HD 530's D3D11 driver path was the staller (a known iGPU class — we ship with your setting persisted). D3D9 no better + force-wait cures it → the driver's idle reporting. Neither → the next round goes deeper into SciChart's own render settings (quality/anti-aliasing/resampling modes) with dmax still watching.


## Previous card — R251-j (the render-pass separator) — the verdict landed: chart visible = dmax 443-506 ms, fps 11-31 · chart hidden = dmax 8-11 ms, fps 48-60 → the chart DRAW itself stalls → R251-k attacks the draw path

**Your census was the breakthrough — thank you.** What it proved: every phase of OUR code is innocent (tmax ≤ 7.3 ms, rmax ≤ 0.2, smax ≤ 2.1, ovmax ≤ 11.6, GC ≈ 0) while the frame gaps ran **90-557 ms** — so the time is spent INSIDE the render pass itself. It also showed the tap ring pinned at capacity (buf = 262k) with **1,020,729 samples overflow-dropped** — the render stalls starve the ticks, the ticks under-pull, the ring bleeds. The stalls are even quantized (~500 ms), which smells like driver/compositor behavior.

This build splits the render pass into its two layers and names the owner:

- **dmax** (new in every census line) = the worst CHART DRAW time (frame start → SciChart finished drawing).
- **F9** = hide/show the whole chart mid-run. The window keeps rendering, the ticks keep draining — but SciChart draws nothing.
- Every census line now also carries **cfg=** (channels/rate/window), **chart=off** when hidden, and **drop=** (the live overflow rate) — pasted lines are self-describing.

| # | Action | Expected |
|---|--------|----------|
| 0 | Pull in `D:\Projech_OcsFFT\git3` → close the exe → Rebuild (clean bin/obj) | builds clean |
| 1 | `tests\run-tests.bat` | `Passed: 2682   Failed: 0` (unchanged — instrument round) |
| 2 | Ctrl+F5, your usual worst state (whatever you ran last time is fine — cfg= records it), let it run 10 s | census lines with `dmax=` — note what dmax reads while it stutters |
| 3 | Press **F9** (chart hides — the hint line confirms), keep running 10 s | the separator moment: **fmax collapses (small gaps, fps jumps) ⇒ SciChart's draw owned the stalls** · **fmax stays ~500 ms ⇒ the time is WPF layout / DWM / driver** |
| 4 | F9 again (chart back), 5 s, Stop | the three segments in one paste |
| 5 | Tools → Copy performance census → paste all lines here | one paste decides the next round: the dmax/fmax/chart=off pattern is the verdict |

**Reading the verdict:** dmax ~40-500 ms = the chart draw itself (next round: SciChart render settings — resampling mode, quality, the D3D9/D3D11 engine choice). dmax small but fmax ~500 ms with the chart VISIBLE = between the draw and the frame (layout/DWM/driver). F9-hidden segments with fmax still big = outside the chart entirely (the window's own tree / OS compositor / GPU driver).


## Previous card — R251-i (the traceable build) — the first census arrived and SPOKE: every app phase innocent, the ring pinned, 1.02M samples overflow-dropped, gaps 90-557 ms → R251-j splits the render pass itself

Your standalone run read **fps 10-35** — but nothing in that number says WHICH build it ran (the distribution law might not even have been in it — the law was shipped in the same round you tested). This round ends that class of doubt forever:

1. **Every census line now carries its build id** (`census build=R251-i t=3s fps=…`), the startup log names the build, and the self-test header tag is bumped (it had been stale since R191!).
2. **Tools → "Copy performance census (last 64 s)"** — one click puts the last 64 census lines on the clipboard, ready to paste into the chat. That menu item exists ONLY in this build — seeing it is itself the proof you are on the new build.

| # | Action | Expected |
|---|--------|----------|
| 0 | Pull in `D:\Projech_OcsFFT\git3` → close the exe → Rebuild (clean bin/obj) | builds clean |
| 1 | `tests\run-tests.bat` | `Passed: 2682   Failed: 0` (unchanged — app-side round) |
| 2 | Settings → Performance → Software renderer **unticked** (the A/B verdict) | GPU stays |
| 3 | **Power hygiene** (a strong CPU on a Balanced/battery plan oscillates its clocks all by itself): plugged in, Windows power plan = High performance | — |
| 4 | Start WITHOUT the debugger (**Ctrl+F5**), worst state (3ch, 200 kS/s, the same s/div), 30 s | fps higher and steadier — or not; either way row 5 decides |
| 5 | **Tools → Copy performance census (last 64 s)** → paste the lines into the chat | ~30 lines, each starting `census build=R251-i` — THE data. fmax names the dips' depth; tmax/rmax/smax/ovmax/gen1 name their owner; whatever still dips gets the next round |

**What the census columns mean (one read):** `fps` = frames/s average · `fmax` = the WORST gap between two frames that second (the dip's depth — the average hides it) · `tick/tmax` = the drain tick's typical/worst time · `rmax/smax/ovmax` = the worst readout/status/overview phase · `buf` = the tap backlog · `ser` = the render series depth (must stay ≤ ~16k) · `vis` = visible samples/ch · `gen0/gen1/gen2` = GC collections per second. **The verdict rule: whichever maximum is big when fmax is big — that is the dip's owner. All maxima small + fmax big = inside SciChart's render internals → the next round goes there.**

No F5 numbers anymore — the debugger's first-chance notifications alone can halve a frame rate.


## Previous card — R251-h (the distribution law) — shipped; the standalone run still read 10-35 WITHOUT a build id → R251-i makes every report name its build

**Your A/B was the verdict we needed: WITH the tick (software renderer) it got SLOWER → the frame time is NOT in the GPU.** Keep the renderer on GPU (untick the box — the setting persists). Two more things came out of this round:

1. **The distribution law:** SciChart's own performance docs say that when a series' `IsSortedAscending` flag is false **or unknown**, the engine falls back to a **no-resampling path that is orders of magnitude slower**. Our stream series is sorted *by construction* (the anti-backward law from the unsorted-throw fix) — but we never TOLD SciChart. This build declares it officially (`UserDefinedDistributionCalculator` — the API verified against the repo's own SciChart 8.0.0.27737 DLLs with a .NET metadata walk). This is the renderer side's last unexcluded suspect for the see-saw.
2. **The debugger confound:** every FPS number you have sent so far ran UNDER THE DEBUGGER (the logs show VS symbol loading and first-chance exception notifications — each one costs the debugger an IPC round-trip). Honest FPS numbers need the app **standalone**: start it WITHOUT debugging (Ctrl+F5) or double-click the exe.

| # | Action | Expected |
|---|--------|----------|
| 0 | Pull in `D:\Projech_OcsFFT\git3` → close the exe → Rebuild (clean bin/obj) | builds clean |
| 1 | `tests\run-tests.bat` | `Passed: 2682   Failed: 0` (unchanged — chart-side round) |
| 2 | Settings → Performance → **untick** "Software renderer" → OK | the GPU renderer stays (the A/B verdict) |
| 3 | Run the app → Tools → Run self-test… | `Failed: 0` |
| 4 | **Standalone run:** start WITHOUT the debugger (Ctrl+F5 or double-click `bin\Debug\net472\Enf.OcsFFT.App.exe`), worst state (3ch, 200 kS/s, the same s/div), 30 s → Stop | **fps higher and steadier than every previous report** (no debugger + the distribution law + the demand law + the time box together) |
| 5 | Open the log (the `census` lines — Tools → Open log folder, or the newest file in the log dir) and send them | the census lines are the naming data: fmax vs tmax/rmax/smax/ovmax/gen1 — whatever still dips gets the next round |
| 6 | Stop at the end | 0 gaps, 0 dropped |

If fps still dips in the standalone run WITH all phase maxima small: the renderer-side question is closed honestly (GPU + declared-sorted + law-capped series) and the census lines decide the next target.


## Previous card — R251-g (the audit round) — the A/B ran: the software renderer was SLOWER → the GPU is exonerated and stays; the census instruments shipped → R251-h closes the renderer question and reads the verdict

You asked the right question: **why would FPS oscillate AT ALL when everything is bounded?** The audit read every UI-thread phase end-to-end with fresh eyes and the answer is structural: **everything shares ONE thread.** The drain tick, the chart append, the axis push, the overview, the readouts, the status refresh, the rendering itself — and three amplifiers sat on top: (1) the drain budget pulled up to 3× after every stall — a long tick delays the next tick, the backlog grows, the next tick pulls triple again (a self-sustaining oscillation — THE see-saw generator); (2) the tick fired at 8 ms (125 Hz) for a 60 Hz display — double the fixed cost and double the tick/render collisions for nothing; (3) the GPU: SciChart itself warned your Intel HD 530 (128 MB VRAM) is marginal — GPU frame times can see-saw on their own.

**This build:** the tick never fires faster than 16 ms (the demand law); the drain's pull phase is time-boxed at half the interval (no tick can ever hog the thread — a backlog repays gradually, `buf` shows it); and the census line now names the dip's owner every second: `fmax` (the worst frame gap — the see-saw's DEPTH, which the FPS average hides), `tmax/rmax/smax/ovmax` (the worst cost of each phase: drain tick / 15 Hz readout / status / overview), and `gen1` (the mid-generation GC pauses). Plus the **renderer A/B switch**: Settings → Performance → "Software renderer" (restart) — the official SciChart switch; the startup log line `SciChart renderer —` names the active mode.

| # | Action | Expected |
|---|--------|----------|
| 0 | Pull in `D:\Projech_OcsFFT\git3` → close the exe → Rebuild (clean bin/obj) | builds clean |
| 1 | `tests\run-tests.bat` | `Passed: 2682   Failed: 0` (unchanged — this round is window/chart-side) |
| 2 | Run the app → Tools → Run self-test… | `Failed: 0` |
| 3 | **The naming run:** your WORST state (3 channels, 200 kS/s, the same s/div), 30 s — then Stop → open the log (Tools → Open log folder) → copy the `census` lines | **fps steadier already** (the demand law + the time box). The census lines are the verdict — see row 5 |
| 4 | **The A/B run:** Settings → Performance → tick "Software renderer" → OK → restart → the SAME state 30 s → the census lines again | if the dips VANISH with the software renderer → the frame time lives in the GPU/driver (the HD 530 verdict); if UNCHANGED → the renderer is exonerated and tmax names the phase |
| 5 | The verdict table (one read) | fmax high + tmax high → the tick; + smax → the status; + ovmax → the overview; + gen1 > 0 → GC pauses; **all maxima small + fmax high → the renderer itself (row 4 decides GPU vs software)** |
| 6 | Your mode-switch test mid-run | the fps holds (the cap + the box bound what a restart used to reset) |

Send: the census lines from BOTH runs (rows 3 and 4). Those two blocks of ~30 lines each end the investigation — every path is now instrumented, every theory has a number.


## Previous card — R251-f (the flow census) — the instruments shipped; the board still see-saws 15-50 → R251-g decomposes it

Your report drew a precise signature: **good the first second, slowing onto a ~15 FPS floor by ~7 s, and a display-mode switch instantly restoring FPS.** That is a data structure FILLING — the cost grows with accumulated stream state until the structure is full, then it stands on the boundary (your word). Two structural finds came out of the reading, both fixed in this build:

1. **The render-density law was not running at 100 kS/s on your machine.** The slice path only engaged when the tick budget reached 4096 — on an 8 ms tier, 100 kS/s budgets 2400 → the old legacy path ran → every sample rendered raw. The slice length is now budget-adaptive (min(4096, budget)) — the law engages at EVERY rate including the new 10k/50k rungs.
2. **The render series' FIFO was the filling structure.** 131072 points of render-series history, fed at the envelope's pace (budget/window values per second ≈ 6.5 s to fill at a 0.2 s window) — matching your 3-7 s decline onto the floor. The render series now rides a law cap (4× the display budget, ~16k points); the MIRROR keeps the full 131072-point scrollback for cursors/overview — only the render series shrank.

**The instruments you asked for:** the status line grew **ser** (the render series depth per channel), and the app now writes a **per-second census line** to the log — the M→N record: `census t=3s fps=.. tick=..ms pull=.. buf=.. ser=.. vis=.. gen0=.. gen2=..`. The console battery grew the 16-state headless census (your 1/2/3/4-channel × rate matrix, 5 simulated seconds each, every structural invariant asserted).

| # | Action | Expected |
|---|--------|----------|
| 0 | Pull in `D:\Projech_OcsFFT\git3` → close the exe → Rebuild (clean bin/obj) | builds clean |
| 1 | `tests\run-tests.bat` | `Passed: 2682   Failed: 0` (2678 + 4 census states) |
| 2 | Run the app → Tools → Run self-test… | `Failed: 0` |
| 3 | **The sweep** — same wiring, close terminals. For each state in **{1ch, 2ch, 3ch, 4ch} × {10 kS/s, 50 kS/s, 100 kS/s, 200 kS/s}** (the RateCombo has the two new rungs): run 12-15 s at the SAME s/div every time; note the status line at t≈1 s, 3 s, 7 s, 12 s (fps · ser · buf · vis · gen2) — or paste the `census` lines from the log | the 16-row table. `ser` should stay ≤ ~16k (the law cap) and **fps should HOLD instead of flooring**. If a rate is refused by the board (its own rate table), write "refused" for that row — that is a firmware-side answer, not a bug |
| 4 | The smoking-gun read | if fps still floors **with ser flat and buf ~0 and gen2 0**, the data path is proven innocent and the renderer itself (SciChart's resampler settings) is the next round's target |
| 5 | Your mode-switch test: mid-run at the worst state, switch display X-Y → back to Y-T | the trace restarts fresh — and this time the fps should STAY high for 15+ s (the cap bounds what a restart used to reset) |
| 6 | Stop at the worst state | 0 gaps, 0 dropped on every channel |

Your two theories, answered by the reading: (a) **different frequencies do not change the render cost** — the chart is paid per SAMPLE, and every channel pushes the same samples/s whatever its tone; the CH2+CH3 pair anomaly stays a device-side question until your census table says otherwise. (b) **rate >> signal frequency is real** — that is exactly the visible density (`vis`): the new 10k/50k rungs make the law measurable on the board (the SET payload carries the VALUE — the board needs no protocol change, but its firmware may have its own rate table; a refusal is an honest error we want to see).

If a row differs: the row + the four snapshots (t=1/3/7/12) + the s/div — that names the stage.


## Previous card — R251-e (the render-density law + the anti-backward redesign) — shipped green; the board then reported the ~15 FPS floor after seconds → R251-f

Your numbers drew the map: FPS 15-32 (dips to 11), combos taking 3-4 s to open, 100 kS/s running 5-10% better than 200 kS/s. That is the renderer, not the data path: at a timebase wide enough to see 50 Hz the window holds TENS OF THOUSANDS of visible samples per channel, and the chart walks EVERY one of them EVERY render frame (30-90 ms frames). And because WPF schedules input BELOW render priority, a saturated renderer starves the UI — that is why a combo took seconds. **The fix (R251e):** over the display budget the chart now receives ONE MIN/MAX PAIR PER PIXEL-WIDE BUCKET instead of every sample (the honest scope display — nothing can hide between the pair; the raw stream still feeds the cursors/overview/scrollback exactly). The renderer's per-frame work stops scaling with the sample rate and the timebase. The status line grew the decision instruments: **buf** (the live tap backlog) and **vis** (visible samples per channel).

| # | Action | Expected |
|---|--------|----------|
| 0 | Pull the branch in `D:\Projech_OcsFFT\git3` → close the exe → Rebuild (clean bin/obj) | builds clean |
| 1 | `tests\run-tests.bat` | `Passed: 2678   Failed: 0` (2669 + 9 envelope-law checks) |
| 2 | Run the app → Tools → Run self-test… | `Failed: 0` |
| 3 | Same wiring, close terminals → **CH1+CH2+CH3**, Rate 200 kHz, the SAME s/div you tested at before → Run ~30 s | three stable traces; FPS steady (expected ~45-60); **combos and menus open INSTANTLY** (the input-starvation test); gen2 0/s; tick ≪ budget; **buf ~0** |
| 4 | Stop | 0 gaps, 0 dropped on every channel |
| 5 | The pair sweep, ~10 s each, SAME s/div every time: **CH1+CH3** → **CH2+CH3** → **CH1+CH2** | all three pairs now behave the SAME — and the full status line (FPS/tick/GC/buf/vis) from each is the data that settles your CH2+CH3 observation (if one pair still lags WITH gen2 0, buf 0, tick low — that combination points at the device side, and the next round digs the firmware) |
| 6 | Rate 100 kS/s vs 200 kS/s, same s/div | FPS now ~IDENTICAL — the render cost no longer scales with the sample rate (the law's proof) |

Note: at a wide timebase the trace is now the min/max envelope (visually identical at this density — a spike becomes its bucket's vertical line); zoom in and the window falls under the budget → the exact raw path returns automatically.

**The fix since your last run (the SciChart "unsorted in the X-Direction" error you hit):** the first build's decimated pairs carried duplicate X values and their time base came from a second counter running parallel to the chart's own — any mid-run event that divorced the two counters (a display-mode switch back to Y-T, Auto-set mid-run, sinc, ...) could land a pair BEHIND the series' last X, and SciChart throws exactly once and rejects the batch. The redesign makes the error impossible BY CONSTRUCTION: each pair now carries the TRUE indices of its extrema in time order (strictly ascending X always — flat buckets span first→last), and every append re-anchors onto the chart's own stream position — the parallel counter is deleted. The decimator also now sees the TRANSFORMED values (V/div + position), so the envelope trace can no longer jump scale. **If any SciChart error dialog ever appears again: note the EXACT action you did in the second before it (mode switch? Auto-set? sinc? timebase?) — that action names the remaining divergent path.**

If a row differs: the row number + the full status line (FPS · tick · GC · buf · vis) + the s/div — that quintet names the bottleneck in one line.


## Previous card — R251-d (the interface + tail fixes) — slice law ENGAGED; the remaining see-saw root-caused as RENDER DENSITY (R251-e)

Your three failures were the round's diagnosis, exactly: (1) "DeviceStreamSource IS the buffered source — FAIL" meant the class carried the GenerateInto METHOD but not the INTERFACE declaration — the scope's cast returned null and **the whole zero-alloc slice path never ran; your board executed the old code**, which is why nothing improved. The declaration is fixed and now pinned by a static check (that class of omission can never ship again). (2)+(3) the slice-loop failures exposed a real second bug: the loop's probe DRAINED a short tail and dropped it (a silent data gap) — the loop now pulls only CERTAIN full slices (a BufferedCount gate); a sub-slice tail stays in the ring for the next tick, untouched. Same card as R251-c, really run this time:

| # | Action | Expected |
|---|--------|----------|
| 0 | Pull the branch in `D:\Projech_OcsFFT\git3` → close the exe → Rebuild (clean bin/obj) | builds clean |
| 1 | `tests\run-tests.bat` | `Passed: 2669   Failed: 0` (your 2666+3 — the same 8 R251c checks, all passing now) |
| 2 | Run the app → Tools → Run self-test… | `Failed: 0` |
| 3 | Same wiring (PA4→PA3 · PA5→PA6 · PH10→PF7), close terminals → **CH1+CH2+CH3** on "ENF board (live)", Rate 200 kHz → Run, watch ~30 s | three stable traces; the status line's **"GC gen0 …/s · gen2 …/s" — gen2 must read 0/s**; FPS STEADY (no 9-45 see-saw); tick ms well under budget 33 ms |
| 4 | Stop | **0 gaps, 0 dropped** on every channel |
| 5 | The stress row: CH1+CH2+CH3 + **CH4 on a local source** (e.g. the 1 kHz demo sine) → Run ~20 s | four traces live; the three ENF channels stay steady |
| 6 | (the mechanism proof) only CH1, 5 s | the GC readout and FPS behaviour IDENTICAL to the 3-channel run — the channel-count dependence is gone |

If a row differs: the row number + what you saw — and if row 3 still see-saws WHILE gen2 reads 0/s and tick stays low, that combination would disprove the GC theory and point the next round at the renderer (the tick/FPS/GC triple is exactly the instrument for that call).


## Previous card — R251-c (the zero-alloc slice law) — SHIPPED DEAD ON THE BOARD: the class forgot the interface declaration, the slice path never engaged (your battery caught it); fixed + a second real bug (the tail drain-drop) as R251-d

Your "20-30% better" told me the drain law was right but not the whole story. The full audit of the hot path found the deeper culprit: **every pull allocated a fresh array, and at the drain-law budget (19 800 samples = 158 KB) every one of them landed on the Large Object Heap** — ~90 LOH allocations per second at three channels. The LOH is only reclaimed by **Gen2 garbage collections**, and every Gen2 collection is a UI freeze: the periodic freezes, the FPS see-saw, and it scales with the CHANNEL COUNT (which is exactly why CH1+CH3 and CH2+CH3 were equally bad — your pair tests disproved the different-frequencies theory and pointed at pure channel-count scaling). **The fix (R251c):** the live tick now drains in FIXED 4096-sample slices (32 KB — under the 85 KB LOH threshold by construction) through one REUSED caller-owned buffer per channel — zero allocation per tick in steady state, so nothing ever retires to the LOH. A new status-line readout makes the mechanism visible: **"GC gen0 X/s · gen2 Y/s"** — before the fix a live 3-channel run shows a non-zero gen2 rate; after it, gen2 must read **0/s**.

| # | Action | Expected |
|---|--------|----------|
| 0 | Pull the branch in `D:\Projech_OcsFFT\git3` → close the exe → Rebuild (clean bin/obj) | builds clean |
| 1 | `tests\run-tests.bat` | `Passed: 2669   Failed: 0` (2661 + 8: the GenerateInto law, the slice/LOH law) |
| 2 | Run the app → Tools → Run self-test… | `Failed: 0` (grows by the same 8) |
| 3 | Same wiring (PA4→PA3 · PA5→PA6 · PH10→PF7), close terminals → enable **CH1+CH2+CH3** on "ENF board (live)", Rate 200 kHz → Run, watch ~30 s | three stable traces; **the status line now shows "GC gen0 …/s · gen2 …/s" — gen2 must read 0/s** and the FPS must be STEADY (no see-saw); tick ms well under budget |
| 4 | Stop | the loss account reads **0 gaps, 0 dropped** on every channel |
| 5 | The stress row you asked about: enable **CH1+CH2+CH3 and add CH4 on a LOCAL source** (e.g. CH4 = "Device stream" is not allowed to mix — use CH4 = the 1 kHz demo sine) → Run ~20 s | four traces live; the three ENF channels stay steady — the per-channel tick cost is now ~0.5 ms, so channel count is no longer the enemy (the board itself caps at 3 ENF channels) |
| 6 | (optional, the confirmation for the record) switch CH1..CH3 off, enable only CH1, watch 5 s | the GC readout and FPS behaviour IDENTICAL to the 3-channel run — the channel-count dependence is gone |

If every row matches, reply "card R251-c OK" (+ the status line's GC/tick/FPS numbers from row 3 — they are the proof of the mechanism). If a row differs, the row number + what you saw.


## Previous card — R251-b (the drain law) — CONFIRMED PARTIAL: 2661/0 green, ~20-30% better; the deeper cause (the LOH/Gen2 churn) found and fixed as R251-c

Your R251 run did its job twice over: the three frequencies were EXACT on all channels, and the FPS see-saw you reported was the round's real find. **Root cause (measured, not guessed):** the live tick's pull budget was divided by the ENABLED CHANNEL COUNT — at one channel it drained 606 kS/s against 200 kS/s of arrival (3x headroom, smooth), at three channels it collapsed to 202 kS/s against 200 kS/s — **one percent of headroom**. One delayed tick (a GC pause, a heavy frame) built a backlog the cap could never repay; the 256k-sample tap rings filled in ~1.3 s, overflow dropped the OLDEST samples (the visible trace jumps) and every later tick pulled the MAXIMUM — the heaviest work — so the UI slowed further: a feedback loop, hence the FPS going up and down. **The fix (R251b):** the budget now follows the DRAIN LAW — rate x tick-interval x 3 catch-up ticks, independent of the channel count (it lives in Core as `StreamDrain` with 6 pinned self-test checks). Also fixed: the two console failures were MY hand-computed hex strings with the TLV length/value transposed — the device's payloads were RIGHT (`10 01 07` / `10 01 06`); the expectations now say the correct bytes.

| # | Action | Expected |
|---|--------|----------|
| 0 | Pull the branch in `D:\Projech_OcsFFT\git3` → close the exe → Rebuild (clean bin/obj) | builds clean |
| 1 | `tests\run-tests.bat` | `Passed: 2661   Failed: 0` (2653 + the 2 corrected hex strings + 6 drain-law checks) |
| 2 | Run the app → Tools → Run self-test… | `Failed: 0` (grows by the same 8) |
| 3 | Same wiring (PA4→PA3 · PA5→PA6 · PH10→PF7), close terminals → enable **CH1+CH2+CH3** on "ENF board (live)", Rate 200 kHz → Run, watch for ~30 s | **three stable traces** (50 Hz / 100 Hz / 1 kHz-PWM as before) and the status line's FPS STEADY (no see-saw); "tick X ms / budget 33 ms" stays well under budget; no trace jumps |
| 4 | Stop | the loss account reads **0 gaps, 0 dropped** on every channel (the tap rings no longer overflow) |
| 5 | Enable only **CH2+CH3** → Run ~15 s | two stable traces — same law, any subset |

If every row matches, reply "card R251-b OK". If a row differs, reply the row number + what you saw (for row 3, the FPS/tick numbers you see after ~30 s are the useful part).


## Previous card — R251 (the C# 3-channel mapping) — BUILT GREEN; console 2653/2 (both failures were MY test-string bug, see R251-b) and the FPS see-saw root-caused as R251-b

The board round is green, so the app catches up: **the ENF device in C# now offers CH1/CH2/CH3** (PA3/PA6/PF7), the request selects any subset (the mask law — the SET payload carries the real mask), every data datagram becomes ONE lockstep multi-channel frame, and the scope maps **scope channel CHn → board channel CHn** (enable CH1+CH2+CH3, all three on "ENF board (live)"). The honest rate window (3663 Hz..2.0 MS/s) is now refused locally before the wire. The sandbox has no .NET compiler — **your build is the first compile**; paste any CS error verbatim if one appears.

| # | Action | Expected |
|---|--------|----------|
| 0 | Pull the branch in `D:\Projech_OcsFFT\git3` → close the exe → Rebuild in Visual Studio (clean bin/obj) | builds clean (Transport + App; if not, paste the CS error — it gets fixed same-round) |
| 1 | `tests\run-tests.bat` | `Passed: 2655   Failed: 0` (2639 + 16 new R251 checks: the 3-channel session, the subset law, the rate window, the new caps) |
| 2 | Run the app → Tools → Run self-test… | `Failed: 0` (the count grows by the same 16) |
| 3 | Keep the three jumpers (PA4→PA3 · PA5→PA6 · PH10→PF7), close every terminal → in the scope enable **CH1+CH2+CH3**, all three Source = "ENF board (live)", Rate 200 kHz → Run | **three live traces**: CH1 ≈ 50 Hz sine (Vpp ≈ 2.8 V), CH2 ≈ 100 Hz sine, CH3 ≈ 1 kHz PWM at ≈ 30% high (set 1 V/div to start). If the board is silent: the app's first UDP receive triggers the Windows Firewall prompt — Allow it (the error text carries the full checklist) |
| 4 | Stop | the ConfigHint/log line carries the finals (produced = sent, dropped 0) — the same numbers the bench capture printed |
| 5 | Enable only **CH2+CH3** (both on "ENF board (live)") → Run | two live traces (the 100 Hz sine + the 1 kHz PWM) — the subset law in the app: the board packs exactly what was asked |

If every row matches, reply "card R251 OK". If a row differs, reply the row number + what you saw.


## Previous card — R250-a (the `-p1f` board round: THREE engines + the PWM loop) — CLOSED GREEN 2026-09-30, first flash, 7/7 rows

The firmware round you gave GO to is in: **three ADC engines** (CH1 = PA3/TIM6 · CH2 = PA6/TIM8 · CH3 = PF7/TIM3, **your DMA1_Stream5 ruling executed** — no BDMA), the **36 MHz async kernel**, the rate window **3663 Hz … 2.0 MS/s** (an honest ERR_PARAM outside it), the **PWM generator on PH10** (TIM5_CH1, auto-started at **1 kHz / 30 %**), grid-unit counters, and `--channels MASK` in the capture tool. Everything is pinned host-side: port stubs 81/81, host C 112/112, twin 148/148, goldens in sync.

| # | Action | Expected |
|---|--------|----------|
| 0 | Pull the branch in `D:\Projech_OcsFFT\git3` (Git Bash: `git fetch origin && git pull` on `arena/01a0aa09-projech-ocsfft`), then in CubeIDE: **the ONLY main.c edit** — the version string → `"enf-hw 0.1.0-p1f"` → Rebuild + flash | ✓ DONE — flashed; the device answers **enf-hw 0.1.0-p1f** |
| 1 | Close every terminal → run **`tools\enf-allow-udp.bat`** once (the standing machine setup) | ✓ DONE — UDP (223,258 samples) and the serial DBG echo both flowed |
| 2 | Wire the three jumpers: **PA4→PA3** · **PA5→PA6** · **PH10→PF7** | ✓ DONE — all three loops live (the signals are the proof) |
| 3 | `cd /d D:\Projech_OcsFFT\git3\tools\mirrors` then `python mirror_hw_proto.py capture --com COM5 --rate 200000 --channels 7` | ✓ **GREEN (2026-09-30)**: **223,258 grid samples / 3 channels / dseq gaps 0, produced = sent = 223,258, dropped 0** · CH1 **49.7 Hz**, Vpp 2.836 V · CH2 **99.9 Hz**, Vpp 2.833 V · CH3 **1000.2 Hz / duty 30.0 %**, full-swing 0.000..3.195 V (the mean = 29.1 % of the swing — the independent duty cross-check) · `DBG pwm: TIM5.CR1=00000001 PSC=3 ARR=59999 CCR1=18000` echoed in band — the exact §9-pinned registers |
| 4 | Same capture again with `--channels 3` | ✓ **GREEN**: **222,564 grid samples on 2 channels**, gaps 0, produced = sent, dropped 0 · CH1 **50.3 Hz** / Vpp 2.830 V · CH2 **100.2 Hz** / Vpp 2.837 V — the mask law |
| 5 | Same capture with NO `--channels` | ✓ **GREEN**: **223,166 grid samples on 1 channel**, gaps 0, produced = sent, dropped 0 · CH1 **50.2 Hz** / Vpp 2.830 V — the pre-P1f behaviour, unchanged |
| 6 | `python mirror_hw_proto.py capture --com COM5 --rate 3000 --channels 7` | ✓ **GREEN**: **START refused (3)** — ERR_PARAM, nothing streamed (the tool's hint text still said "is this the -p1c engine build?", a stale string; fixed after the run: the refusal message is now rate-window aware — below 3663 Hz it names the ARR floor, above 2M the kernel ceiling) |

**CLOSED GREEN — all 7 rows on the board, 2026-09-30, first flash.** The `-p1f` round is proven on silicon: three engines concurrent (mask 7/3/1 all honest), the PWM loop measured 1000.2 Hz / 30.0% register-exact, zero dseq gaps and produced = sent on every run, and the 3000 Hz ERR_PARAM refusal honest. The C# 3-channel mapping round opens on this card. **The C# 3-channel mapping is deliberately NOT in this round** (the app stays single-channel; `EnfDevice.cs` gate untouched) — it opens the next round on top of this card.

## Previous card — R249-c (the final wiring + «دو کانال همزمان + کانال سوم PWM»; the helper gate) — CLOSED GREEN by ENF's rulings

The helper v0.2 arrived (ENF pushed it himself, commit 26ad4fd) and confirmed the wiring table line by line; the simultaneity level is **(a) as wired** (level 1, the port keeps the per-ADC trigger table for the level-2 one-row upgrade); the ADC3 DMA ruling is **DMA1_Stream5**; **GO** given — executed as R250/`-p1f` (see HARDWARE_EPOCH §12 "R250 — EXECUTED").

## Previous card — R249-b (one ADC per channel; the PF10 gate) — SUPERSEDED by R249-c (ENF's final wiring: PF7/TIM3 + TIM5-PWM/PH10; helper v0.2 pending)

## Previous card — R249-a (the 3-ADC pin ruling + the Vpp decode) — SUPERSEDED by R249-b (ENF decided: one ADC per channel)

## Previous card — R248-3 (round 6, the median law) — the live frequency row green in substance (50.0 Hz on the board tone); the 2639/0 console count line still owed as row 0 of the current card

## Previous card — R248-3 (round 5) — the metrology rewrite, the low rungs, the greyed fields, the paste-proof firewall script — SUPERSEDED by round 6 (its one failing check root-caused and fixed)

## Previous card — R248-2 (PHASE 2: the ENF device backend) — CLOSED GREEN: console 2627/0, app 2630/0

Shipped as `712cd5e` + the same-evening fix round `676a832` (the build caught sibling-privates CS0103 ×10 + the two-level `Samples` map misread CS1503 ×3; both now permanent static checks 96/97, and a real pre-existing `_mask_csharp` verbatim-string bug was fixed on the way). ENF's run: the "Transport/ENF device (R248)" section 20/20, both runners `Failed: 0`.

## Previous card — R248-1 (P1 CLOSED — the ENF protocol in the C# suite) — CLOSED GREEN: console 2609/0 after the TLV-law/volts/stale-licensing fixes

The `-p1e` round closed the loopback: **PA4→PA3 measured 50.4 Hz (Vpp 2.832 V), PA5→PA3 measured 99.8 Hz (Vpp 2.833 V)**, means at mid-scale, 0 dseq gaps, produced = sent both runs, the DBG line healthy (DOR live, cursors walking, TIM7 counting, no underrun). The full chain — DAC register level → wire → ADC → DMA ring → UDP → parse → frequency/amplitude/shape — is PROVEN. **P1 firmware is CLOSED.** R248 phase 1 is in the repo: `EnfProtocol.cs` (the ENF v1.1 wire protocol as a C# twin of the Python mirror) + `EnfProtocolSelfTest.cs` (**19 golden checks**: CRC, the doc's byte-exact frames, the stream parser, dseq gaps, CTL/STATS/EOS chunks, the config-echo law incl. ck 0x6773, the volts rail law) — registered into BOTH the console suite and the app self-test.

| # | Action | Expected |
|---|--------|----------|
| 1 | `git pull` → open the solution in VS (or just a terminal in `OcsFFT_Solution`) → `tests\run-tests.bat` | the suite runs; the new section **"Transport/ENF protocol (R248)"** appears with 19 checks; final line `Passed: <previous+19>   Failed: 0` — reply with the count line |
| 2 | (optional, same code path) build the App → Tools → Run self-test… | `Failed: 0`, the ENF protocol section present in the log |
| 3 | (optional firmware formality, rides the same flash anytime) `bench --com COM5 --baud 1000000 --rate 200000` ×2 more on one boot, then `--rate 1000000` once | 12/12 ×2 at 200k (three total on one boot = the R245a formality) and 12/12 at 1 MHz (the acceptance run, ~22 Mbps payload) |

If every row matches, reply "card R248-1 OK" + the count line.

## Previous card — R247d/P1e (THE TONES AUTO-START) — CLOSED GREEN: 50.4 Hz / 99.8 Hz, Vpp 2.83 V, 0 gaps — the analog loopback proven, P1 firmware CLOSED

The `-p1d` round named the suspect in one run: `DBG dac: … NOT STARTED — ENF_DAC_TestTones() was never called` — the main.c line was missing (a floating pin reads room noise; that is why every run "measured" a different frequency). `-p1e` removes the dependency itself: **`ENF_STM32_Init()` starts the tones automatically** — no main.c line, nothing to forget. A refused start now reports its REASON in the diag line. After this card the firmware bring-up is DONE and the work moves to the C# scope (R248).

| # | Action | Expected |
|---|--------|----------|
| 1 | `git pull` → replace the WHOLE `firmware/enf/` folder (this round: `enf_stm32_port.c`, `enf_stm32_port.h`, `tools/mirrors/mirror_hw_proto.py`) → in main.c change ONLY the version string → `ENF_Init(&ENF_DeviceInstance, ENF_STM32_Port(), "enf-hw 0.1.0-p1e");` → build + flash | 0 errors; the ONLY main.c edit is the version string |
| 2 | Wire **PA4 → PA3** → `python tools\mirrors\mirror_hw_proto.py capture --com COM5 --baud 1000000 --rate 200000 --seconds 1` → paste the report | `fw: enf-hw 0.1.0-p1e`; a `device> DBG dac:` line with `CR=101b101b`, `DOR1/DOR2` nonzero; **freq ~50 Hz**, Vpp ~2.8 V, a clean SINE in the zoom |
| 3 | Move the wire: **PA5 → PA3** → capture again | **freq ~100 Hz**, same amplitude |
| 4 | (optional) finger on the PA3 wire → capture | the 50 Hz mains hum, big and noisy |

If row 2 still fails, the report itself now says which (reason codes: tables / DMA-owned / DAC-owned) — paste the `device>` line. Row 2 green = P1 firmware CLOSED → the C# scope wiring (R248) begins: the ENF stream into the app's oscilloscope window over Ethernet, the Python tool retired to regression duty.

## Previous card — R247c/P1d (THE RAIL TEST PASSED) — CLOSED in one run: the diag named it — NOT STARTED, the main.c line was missing; the fix is structural (auto-start, P1e)

The `-p1c` round verdict: **PA3 → GND reads 0.000 V (min −32768), PA3 → 3V3 reads 3.16–3.20 V (max +30719)** — the ADC chain is PROVEN on real silicon (your ~3.2 V reading is your rail; the tool assumes VREF 3.30). The DAC pins still read dead — and the round could not tell which of the three suspects: stale flash / missing `ENF_DAC_TestTones()` call / a register problem. `-p1d` makes the tool ask BY ITSELF: it PINGs first (the fw string prints in the report) and echoes the device's once-per-second `DBG dac:` lines. One run, all three answers.

| # | Action | Expected |
|---|--------|----------|
| 1 | `git pull` → replace the WHOLE `firmware/enf/` folder (this round: `enf_stm32_port.c`, `enf_stm32_port.h`, `tools/mirrors/mirror_hw_proto.py`) → in main.c change ONLY the version string → `ENF_Init(&ENF_DeviceInstance, ENF_STM32_Port(), "enf-hw 0.1.0-p1d");` → check the `ENF_DAC_TestTones();` line is still right after it → build + flash | 0 errors; the two USER CODE 2 lines exactly as in firmware/enf/README.md |
| 2 | Wire **PA4 → PA3** → `python tools\mirrors\mirror_hw_proto.py capture --com COM5 --baud 1000000 --rate 200000 --seconds 1` → paste the WHOLE report | `fw: enf-hw 0.1.0-p1d` (if it says anything else — that was the whole story). A `device> DBG dac:` line appears with `CR=101b101b`, `DOR1`/`DOR2` nonzero, `S2`/`S3` NOT 400/200. **freq ~50 Hz**, Vpp ~2.8 V, a clean sine in the zoom |
| 3 | Move the wire: **PA5 → PA3** → capture again | **freq ~100 Hz**, same amplitude — the pair distinguished by frequency |
| 4 | (optional) finger on the PA3 wire → capture | the 50 Hz mains hum, big and noisy |

Reading the report if row 2 is still dead (the report tells us which): `fw` not -p1d → stale flash (row 1 again); `DBG dac: … NOT STARTED` → the `ENF_DAC_TestTones();` line is missing from main.c; `DBG dac: REFUSED …` → copy the line here (a real ownership conflict); `CR/SR/DOR` wrong with `fw` right → copy the line here (the register attack, with exact numbers). No `device>` line at all → your printf goes somewhere other than UART1 TX — tell me where printf_redirect points.

## Previous card — R247b/P1c (THE FIRST BOARD ROUND READ BACK) — PARTIAL: the rail test (row 3) PASSED on hardware (GND 0.000 V / 3V3 3.16–3.20 V — the ADC chain proven), the DAC rows (4-5) still dead and the round carried no fw/DBG data (the tool never asked); diagnosis continues in R247c/P1c…P1d above

The `-p1b` board round verdict: **the engine is transport-perfect on real
silicon** (three captures: 199,926–199,971 S/s measured at 200 kS/s, dseq
gaps 0, dropped 0, produced = sent — three clean sessions on ONE boot =
the R245a proof on hardware), but every analog reading sat at a dead
~0.21 V **regardless of what was wired to PA3** (DAC1 / DAC2 / open —
means within 160 counts): the ADC never saw the DAC, because the DAC
tones never ran. Prime suspect (fixed in `-p1c`): the DAC conflict guards
read `DAC1->CR`/the stream CRs BEFORE their bus clocks were enabled — an
unclocked register read is undefined and can read as "owned", silently
refusing the start. This card settles it in ONE boot, no scope, no DMM.

| # | Action | Expected |
|---|--------|----------|
| 1 | `git pull` → replace the WHOLE `firmware/enf/` folder in the Cube project (this round: `enf_stm32_port.c`, `enf_stm32_port.h`, `tools/mirrors/mirror_hw_proto.py` changed) → in main.c change ONLY the version string → `ENF_Init(&ENF_DeviceInstance, ENF_STM32_Port(), "enf-hw 0.1.0-p1c");` → build | **0 errors, 0 new warnings** |
| 2 | Terminal OPEN (COM5) → reset the board → read the boot line `DBG dac: ...` → copy it here, THEN close the terminal | the line prints (if NOTHING prints, `ENF_DAC_TestTones();` is missing/wrong in main.c). Healthy = `CR=101b101b SR=00000000 DOR1=<nonzero, mid-scale-ish> DOR2=<nonzero> S2=<not 400> S3=<not 200> TIM7.CR1=00000001 TIM7.CNT=<changing>` — a `REFUSED` line is the smoking gun, copy it |
| 3 | **The RAIL TEST** (settles the ADC input chain alone): wire PA3 → a 3V3 pin → `capture --com COM5 --baud 1000000 --rate 200000` ; then PA3 → GND → capture again | 3V3: **volts ~3.30, counts max ≈ +32767** ; GND: **volts ~0.00, counts min ≈ −32768**. If instead it still reads ~0.2 V → the ADC is NOT seeing PA3: report the numbers (channel/pin/board issue — I switch pins) |
| 4 | Wire **PA4 → PA3** → capture | **freq ~50 Hz** (±1), volts ~0.24..3.06 (Vpp ~2.8 V), a clean SINE in the zoom plot |
| 5 | Move the wire: **PA5 → PA3** → capture | **freq ~100 Hz**, same amplitude — the pair distinguishable by frequency, the whole point |
| 6 | (optional, no hardware) finger ON the PA3 wire → capture | the 50 Hz mains hum, big and noisy — the first real-world signal |

Reading the `DBG dac:` line (row 2): `CR` both channels = TEN+TSEL(TIM7)+DMAEN+EN → `101b101b` ; `SR=0` (bits 13/29 would be a DMA underrun) ; `DOR1/DOR2` are the LIVE output registers (0 = dead, mid-scale-ish = the table is walking) ; `S2/S3` = the DMA table cursors, must have stepped off 400/200 ; `TIM7.CR1` bit0 = CEN. The capture tool now counts the WHOLE session (the -p1b head-loss bug is fixed): received == produced expected.

If every row matches, reply "card R247b/P1c OK"; otherwise the row number + what you saw (row 2's line verbatim is the most valuable single datum).

## Previous card — R247/P1b (THE ENGINE ON THE BOARD) — rows 1-6 not separately reported; rows 7-9 ran as captures: transport PERFECT (0 gaps ×3, produced=sent, ~200.0 kS/s) but no tone seen — the DAC never ran; diagnosis continues in R247b/P1c above

| # | Action | Expected |
|---|--------|----------|
| 1 | `git pull` in D:\Projech_OcsFFT\git3 → replace the WHOLE `firmware/enf/` folder in the Cube project (enf.h, enf_stm32_port.c, enf_stm32_port.h changed this round) | the folder replaces cleanly; no Cube file touched |
| 2 | `Core/Src/main.c`: version string → `ENF_Init(&ENF_DeviceInstance, ENF_STM32_Port(), "enf-hw 0.1.0-p1b");` and add ONE line right after it: `ENF_DAC_TestTones();` (the README's USER CODE 2 block shows the exact lines) | the block matches firmware/enf/README.md verbatim |
| 3 | Build | **0 errors** (the three `-p1a` errors are gone: no ADC_CLK_ENABLE, no 6CYCLES_5, calibration 3-arg). If the LINK reports `undefined reference to HAL_ADC_*`: tell me — it means adc.c is not in the project (unlikely: your hal_conf includes it) |
| 4 | Flash → CLOSE the serial terminal (the PermissionError(13) rule) → `python3 tools\mirrors\mirror_hw_proto.py bench --com COM5 --baud 1000000 --rate 200000` | **12/12**, `fw enf-hw 0.1.0-p1b`, `START … response in ~0.1 s`, both µs probes ≈1.00×, produced ≈ span×200k, serial plane clean |
| 5 | Run the SAME bench two more times on the SAME boot (no power-cycle, no re-flash) | **12/12 and 12/12 again** — the R245a proof (pack_pos is session-scoped now; session 2+ of a boot is as clean as session 1) |
| 6 | The acceptance run on the 100M link: `bench --com COM5 --baud 1000000 --rate 1000000` | **12/12** at 1 MS/s (~22 Mbps payload — the wire carries it; the engine is paced at exactly 1 MHz, 17 ADC cycles/sample = 567 ns < 1000 ns) |
| 7 | One jumper wire: **PA4 → PA3** (DAC1_OUT1, 50 Hz, into the ADC input). Then: `python3 tools\mirrors\mirror_hw_proto.py capture --com COM5 --baud 1000000 --rate 200000 --seconds 1` | the report prints: ~200k samples, dseq gaps 0, **freq ~50 Hz** (±1), volts ~0.24 .. ~3.06 (Vpp ~2.8 V), and the zoom plot shows a clean SINE shape |
| 8 | Move the wire: **PA5 → PA3** (DAC1_OUT2), re-run the same capture | **freq ~100 Hz**, same amplitude — the two tones are distinguishable by frequency, exactly the point of the pair |
| 9 | (no hardware change) capture again WITHOUT the wire (PA3 open) | noise/hum, no clean 50/100 Hz — proves rows 7-8 were really the DAC, not an artifact |
| 10 | (optional, the zero-hardware analog test) finger on PA3, capture | the 50 Hz mains hum appears (a big, noisy ~50 Hz) — the first "real world" signal |

If every row matches, reply "card R247/P1b OK"; otherwise the row number + what you saw.

## Previous card — R243 (THE P0 PROTOCOL ROUND — both planes on the REAL BOARD) — CLOSED (P0 closed 2026-09-30, 12/12 across boots)

The P0 deliverable is in the repo: the Python twin (`tools/mirrors/mirror_hw_proto.py`, selftest 101/101), the portable C library + STM32 adapter (`firmware/enf/`, host tests 81/81), and the four USER-CODE integration lines (`firmware/enf/README.md`). This card proves the protocols on ENF's own board — the last step before P1 (the ADC).

| # | Action | Expected |
|---|---|---|
| 1 | Copy the `firmware/enf/` folder next to `Core/` in the Cube project; in CubeMX uncheck LWIP's *Generate Call* for MX_LWIP_Init (Advanced Settings); add the USER-CODE lines exactly per `firmware/enf/README.md` — in USER CODE 2 (in this order): `ENF_STM32_PhyReset(); MX_LWIP_Init(); if (HAL_ETH_Start_IT(&heth) != HAL_OK) { Error_Handler(); } ENF_STM32_Init(); ENF_Init(&ENF_DeviceInstance, ENF_STM32_Port(), "enf-hw 0.1.0-p0");` — plus the include and `ENF_Poll(&ENF_DeviceInstance);` in USER CODE WHILE — HAL/Cube files untouched | the project builds clean; no Cube file changed |
| 1a | **The MPU law (R243g):** CubeMX → CORTEX_M7 → the D2 region (0x30000000): Type Ext Field = **Level 1**, Is Shareable = **Yes** (a TEX-0 region = Strongly-Ordered → the first lwIP frame raises a silent UNALIGNED HardFault) | regenerate + flash → NO `!!! FAULT !!!` print, `alive` every second |
| 1b | **The PHY bring-up (R243b):** flash, plug the cable, watch the board's RJ45 LEDs (the template alone never released the PHY from reset) | the **LINK LED is ON** within a few seconds of boot (the 2 s PHY boot runs in USER CODE 2); traffic blinks the activity LED after the bench starts |
| 1c | `ping 192.168.137.2` with the PC at static 192.168.137.1/24 | 4 replies — lwIP answers ICMP |
| 2 | Flash, connect the CP2104 USB (PC-TX → PA10, GND), set the PC NIC to 192.168.137.1; on the PC run `python3 tools/mirrors/mirror_hw_proto.py bench --com COMx --baud 1000000` | the bench opens COMx at 1 Mbaud, binds UDP 50000, prints the device IP wait |
| 3 | Let the bench run its automatic sequence (PING → GET_INFO → SET_ACQ_CONFIG → START → receive → STOP) | **IDN round-trip**: `fw_id = enf-hw 0.1.0-p0`; the config echo prints `cfg_checksum = 0x6773` (the parity law, byte-equal to the twin); **PASS: N datagrams, 0 gaps, 0 CRC errors** — the loss contract holds |
| 4 | The bench's induced-loss check (it drops every 3rd datagram on purpose) | gap counter reports EXACTLY the induced gaps; DSEQ continuity verified; the twin reorders nothing |
| 5 | Unplug/replug the USB mid-run (row only if the bench is still running) | the bench reports the serial timeout honestly (retry 100 ms × 3) and exits with a clear message — no hang |
| 6 | (opt-in) `bench ... --monitor` | the Protocol Monitor view shows the raw frames — the concealment law's ONLY window |

If every row matches, reply "card R243 OK"; otherwise the row number + what you saw.

## Previous card — R241 (THE FULL-PARITY CLOSING ROUND — the whole FFTA library audited, function by function; rows 171-187 still owed) — the OVERALL-TEST style

Per the standing directive: the master self-test + one overall pass. ENF's challenge: «یک بار دیگه کامل بررسی کن ببین واقعا واقعا آیا معادله‌ش رو درست کردی؟ با حداکثر پرفورمنس و حداکثر توانایی‌هاش؟ کامل کتابخانه سخت‌افزاری رو کش دادی به نرم‌افزار؟ با قابلیت‌های FFT، IFFT، SFFT، همه پارامترها با توانایی‌هاش» — the claim "complete" is proven by a FULL AUDIT of every public function in our own FFTA library (libs/FFT_lib, 28 headers/sources read this round), not by one more feature. Verdict: the masks/editors/IFFT/windows/averager/preprocess were already complete from the earlier parity rounds; **9 REAL gaps found and ALL closed in Core** (UI untouched — the surfacing of the new knobs is a NEXT round if ENF wants it): **(1) PHASE** — the spectrum's atan2 row, FFTA's exact semantics; **(2) AMPLITUDE UNITS** — RAW / PEAK / RMS one-sided normalization (1/N/CG vs 2/N/CG, the √2 RMS law); **(3) THE FULL FFTA PEAK DETECTOR** — all four methods (Threshold/Relative/Adaptive/Max) with the honest local-max rule, min-distance and capacity 32; **(4) HARMONIC EXTRACTION** — the search width, per-harmonic phase, and the **aliasing law** (f mod fs, the negative wrap, the fs/2 mirror — h30 of a 600 Hz fundamental lands at 18 kHz, honestly); **(5) THE METRICS SET** — THD/SNR/SINAD/SNDR/ENOB/SFDR/Crest-factor in one Compute, with the FFTA exception mask (DC±1 + every found harmonic's bins stay OUT of the noise power); **(6) THE MEAN NOISE FLOOR** (the exclude-mask average; the median stays as our robust EXTRA); **(7) THE NOTCHES** — the Gaussian notch (1−depth·exp(−½((f−c)/σ)²)) and the multi-notch (the product of shaped curves); **(8) THE PACKED REAL FFT** — maximum performance: one N/2 complex FFT + the exact twiddle fixup = **half the butterflies** of every real-signal transform, bit-equal to the full complex path to 1e-9, WITH its inverse (the Hermitian mirror + RealInverse); **(9) THE STFT REMAINDER** — per-frame phase, the custom window (the CG is a numerical mean, never a table guess), and MagToDb (the ref + floorDb law). The fixed-point (Q15/Q31), CMSIS-accelerator and UDP/UART-transport paths stay DEVICE-SIDE by ENF's own architecture law — the hardware supplies samples, the C# double engine computes.

| # | Action | Expected |
|---|--------|----------|
| 185 | Close the exe → Rebuild (clean bin/obj) → Tools → Run self-test… (All sections) | `Failed: 0` → reply "green 2590/0" (2573 + **17** R241 goldens: the phase row · RAW/PEAK/RMS units · the peak detector's four methods · the harmonic extraction with the alias law · the metrics set with the 487-bin noise floor · the Gaussian/multi-notch · RealForward == Forward to 1e-9 · the real round-trip · MagToDb) — rows 178-184 (R240) are still unrun, so this number carries BOTH rounds' goldens |
| 186 | Open `docs/FFTA_PARITY.md` in the repo and read the table | the direct answer to the challenge: EVERY public FFTA function mapped to its C# twin — EQUIVALENT / EXTRA / DEVICE-ONLY, module by module (windows, analyzer, spectrum, peak, interpolation, harmonics, metrics, noise, averager, masks, editor, STFT, filter, export, math, config; the device-side paths listed with the reason they stay there) |
| 187 | Instruments → **FFT Analyzer** (just open it) — the R241c crash row | the window opens with **NO error dialog** ("Index was outside the bounds of the array" is GONE): the window-chip row shows **8 chips** — Rect, Hann, Hamming, B-H, FlatTop, **Blackman, Kaiser, Gaussian** (hover: each chip carries its own tooltip; the Kaiser β / Gaussian σ boxes sit above the chips); click a few chips — the highlight moves, no crash |

If every row matches, reply "card R241 OK"; otherwise the row number + what you saw.

## Previous card — R240 (THE FFT/SFFT SOFTWARE-PARITY ROUND — the complete window family + the interpolators + the averager + the preprocess) — the OVERALL-TEST style

Per the standing directive: the master self-test + one overall pass. ENF's architectural verdict: «من قبلاً نظرم این بود که محاسبه FFT رو روی سخت‌افزار انجام بدیم، ولی می‌بینم چه کاریه — تو همین نرم‌افزار FFT رو سریع‌تر می‌تونیم حسابش کنیم و با دقت بالاتری هم می‌تونیم حسابش کنیم» — **the hardware supplies SAMPLES from now on; every spectral computation happens in the C# double engine.** This round completes the Optional set against our own FFTA library (libs/FFT_lib): **(1) THE COMPLETE WINDOW FAMILY** — the 3-term Blackman, the parametric **Kaiser (β)** and **Gaussian (σ)** join Rect/Hann/Hamming/Blackman-Harris/Flat-Top (8 windows), and every window now carries its **ENBW** (equivalent noise bandwidth, FFTA's exact N·Σw²/Σw²); **(2) SUB-BIN INTERPOLATION** — FFTA's four estimators (None / Parabolic with the amplitude correction / Jacobsen / Quinn-2 with the tau constants) refine the fundamental below the bin width; **(3) THE AVERAGER** — FFTA's five modes reach the UI as hold traces (**RMS power hold** — the noise floor converges while tones stay — and **Exponential hold α**); **(4) THE PREPROCESS PAIR** — **Remove DC** and **Detrend linear** as explicit, default-OFF options (the R95 law kept: the offset is always reported, removal is the user's call); **(5) THE STFT/SFFT PARITY** — the full window family with β/σ, the per-frame **Remove DC**, and the **N/8** hop (87.5% overlap); **(6) THE SOFTWARE-ONLY LAW** — the float32 native-DLL detour is GONE from the analyzer's UI (it was slower AND less precise, and the DLL never existed on the machine); the Core verification harness stays (self-test SKIPPED, never faked).

| # | Action | Expected |
|---|--------|----------|
| 178 | Close the exe → Rebuild (clean bin/obj) → Tools → Run self-test… (All sections) | `Failed: 0` → reply "green 2573/0" (2559 + **14** R240 goldens: the ENBW table, the Kaiser/Gaussian laws, the sub-bin estimators, the averager recurrences, the preprocess pair, the STFT DC law) |
| 179 | FFT Analyzer → Demo signal → Analyze → look at the WINDOW chips | **8 chips** now: the three new ones are Blackman, Kaiser, Gaussian; the Kaiser β / Gaussian σ boxes sit under the chips (8.6 / 0.5 defaults) |
| 180 | Select **Kaiser** → Analyze → read the status line | f0 gains the sub-bin suffix **"(Jacobsen +0.xxx bins)"** and the line ends with **"ENBW 1.728 bins"** (Kaiser β=8.6); switch the interpolation to **None** → f0 snaps back to the raw bin centre |
| 181 | A capture with a DC offset (or add one in the editor): check **Remove DC before analysis** → Analyze | the 0 Hz bin drops to the floor while the DC offset READING stays (removal from the spectrum, never from the reading — the honest-metrology law); **Detrend linear** removes ramps the same honest way |
| 182 | Hold combo: **RMS power hold (FFTA)** → run a mask campaign (or re-analyze repeatedly) | the hold trace's noise floor CONVERGES downward while the tone stays at full height (the power average); **Exponential hold α** with α=0.25 tracks faster than α=0.05 — the eternal average with a tunable memory |
| 183 | Look for the old "Native FFTA engine" checkbox | GONE — the C# double engine is THE engine (ENF's verdict; the float32 DLL detour is dead) |
| 184 | Spectrogram window: Window combo | the same **8-window family** (β/σ boxes + **Remove DC per frame** + the new **N/8** hop = 87.5% overlap, denser waterfall rows); the live demo stream honours them too |

If every row matches, reply "card R240 OK"; otherwise the row number + what you saw.

## Previous card — R239 (THE DISPLAY-READS ROUND — the follow, the ladder, the real scroll, the align) — the OVERALL-TEST style

Per the standing directive: the master self-test + one overall pass. The machine's verdict on R238: «نوار بهتر شد ولی سیگنال‌ها توی چارت افتضاح و درست نمایش داده نمی‌شن و اسکرولی هم در کار نیست» — FOUR real bugs found and fixed (mirror_r239 9/9), and this card SUPERSEDES the display/scroll expectations of the R238 card (rows 166-169): **(1) THE FOLLOW KILLED ITSELF** — the follow's own first window push announced itself as a user view change, so the release logic switched the follow OFF (with the lying "View released" hint) and the view snapped back to the whole-capture auto-range — a WALL of edges. The programmatic push is silent now. **(2) THE LADDER WAS SCALED FOR THE WRONG INSTRUMENT** — the rungs were 100 ms..10 s while the generator runs kHz-scale PWM at MS/s rates; even the smallest rung packed the 10 kHz lane a thousand periods into the view. The rungs run **100 µs..1 s** now and the DEFAULT is **1 ms** (every default lane, 5 Hz..100 kHz, finds a rung showing 5..50 periods). **(3) THE SCROLL WAS NEVER WIRED** — the toolbar's ▲▼ arrows were HIDDEN (the chart never implemented the vertical-pan interface, so my VerticalPanEnabled was cosmetic), the stock pan modifier clamped against the DATA extents while the R238 window maxed at 128 (a dead pan), and its X panning fought the auto-range. The modifier is GONE: right-drag is OUR pan (content follows the mouse, clamped to the geometric rail 0..128), the Y axis carries a VisibleRangeLimit, and the arrows are real. **(4) THE ALIGN NEVER CENTRED ANYTHING** — the match centres its window now.

| # | Action | Expected |
|---|--------|----------|
| 171 | Close the exe → Rebuild (clean bin/obj) → Tools → Run self-test… (All sections) | `Failed: 0` → reply "green 2559/0" (unchanged — this round touched no golden's law) |
| 172 | Open Digital Output → Run (Per-line PWM, default rates) | READABLE square waves at once: the view rides the newest sample at **1 ms** (the 10 kHz lane draws ~10 fat periods across the window); the status shows `view 1 ms`; NO wall of vertical lines, and the hint does NOT say "View released" |
| 173 | The Window ladder (now 100 µs..1 s): pick **100 µs**, then **1 s** | at 100 µs the 50/100 kHz lanes become fat clean waves; at 1 s the 5 Hz lane's periods are visible; Follow live stays checked through all of it |
| 174 | Right-drag the chart up, then down | the lanes SCROLL (the content follows the mouse): D4..D15 slide in, and the pan STOPS at D0's slot top and D15's slot bottom (the geometric rail); the toolbar now shows **▲▼** arrows — each click scrolls a quarter window; the wheel still zooms |
| 175 | Left-drag a rubber-band zoom (a manual view) → then re-check Follow live | the zoom sticks with the "View released" hint; re-checking resumes the live window at the ladder span |
| 176 | Align view = Bus pattern, value 0x0004, mask 0xFFFF → Run | the view CENTRES a 1 ms window on each match (`VIEW ALIGNED at word …`) — you actually SEE the match framed; with a value that never matches, the honest tail rides the live edge; the follow stays on |
| 177 | Open the Logic Analyzer (a decoder running) → right-drag its chart | the same lane scroll works there (the control is shared) and the decoder bands stay in their own lanes' slots while you scroll |

If every row matches, reply "card R239 OK"; otherwise the row number + what you saw.

## Previous card — R238 (THE GUARD-CATCH ROUND — the count-pass fix + the 4x scrollable lanes) — the OVERALL-TEST style

Per the standing directive: the master self-test + one overall pass. ENF's order: «فضای چارت برای ۱۶ خط جالب نیست — چهار تا از لحاظ ارتفاع بزرگترش کن و اسکرول بخوره، عیبی نداره. این ارور رو هم برطرف کن» — all delivered (mirror_r238 9/9): **(1) THE GUARD'S CATCH** — the machine's run of R237 tripped the two-pass runtime guard (2001 vs 2003): the COUNT pass counted the leading vertical but did NOT adopt the first sample's level, so the rest of the chunk was compared against the STALE carried level and the first-sample transition was counted twice (+2). The Python twin was right, the C# had deviated, the guard caught it — the fix is one line in the count pass (`previous = firstLevel`), and the twin reproduces the exact bug (buggy 7 / fixed 5 / emit 5) plus a 2000-trial parity campaign. **(2) THE 4x GEOMETRY** — every lane's waveform is now 4 units tall on an 8-unit pitch (was 1 on 2): a real square wave, not a hairline. The full scrollable span is **0..128 — sixteen COMPLETE 8-unit slots** (each lane's waveform plus its decoder-band home); the view OPENS on the top four lanes' complete slots (**D0..D3, y 96..128**) — a 4-lane window gives every lane 4× the pixels it had (25% of the view, was 6.25%). **(3) THE SCROLL** — right-drag pans the lanes (the classic SciChart pairing: left-drag zooms a band, right-drag pans), the wheel zooms Y too, and the toolbar's pan arrows go vertical. **(4) THE DECODER BANDS** ride the same geometry (the late catch: the bands' own `*2` pitch escaped the 4x change and would have drawn lane 0's band on lane ~11's slot — now every band sits in its OWN lane's slot, above the high level, so even D0's band is on screen at the top).

| # | Action | Expected |
|---|--------|----------|
| 165 | Close the exe → Rebuild (clean bin/obj) → Tools → Run self-test… (All sections) | `Failed: 0` → reply "green 2559/0" (unchanged — this round touched no golden's law) |
| 166 | Open Digital Output → Run (Per-line PWM) | every lane is a tall, readable square wave (4× the height); the view opens on **D0..D3's four complete slots** — twelve more lanes are one scroll away; the rail still names all 16 |
| 167 | Right-drag the chart up/down | the lanes SCROLL — D4..D15 slide in; at the bottom of the span D15 rides the floor (16 complete slots, 0..128); at the top D0's slot is whole |
| 168 | The wheel + the toolbar's ▲/▼ pan arrows | the wheel zooms the lane window in/out (Y now zooms too — zoom out to see many lanes at once); the toolbar's pan arrows scroll vertically |
| 169 | Let any pattern run a few minutes (Per-line PWM + Counter + Bus align) | NO guard exception (the 2001-vs-2003 crash is dead), no stutter, memory flat in Task Manager — the steady state still allocates nothing |
| 170 | Logic Analyzer with a decoder (e.g. CAN on a lane): scroll to that lane | the decoder band sits in ITS OWN lane's slot — just above the trace's high level, never on a neighbour; D0's band is fully on screen at the top of the span |

If every row matches, reply "card R238 OK"; otherwise the row number + what you saw.

## Previous card — R237 (THE DIGITAL OUTPUT ROUND — the conceptual fix + the debug + the display law) — the OVERALL-TEST style

Per the standing directive: the master self-test + one overall pass. ENF's order: «اسمش کاملاً بر عکسه و باید Digital Output باشه... این نواقص مفهومی رو برطرف کن... کاملاً ارزیابی Debug کن... از لحاظ UI بخش Chartش رو تکمیل کن... سیگنال‌ها واضح و شفاف باشن هر سیگنالی» — all delivered (mirror_r237 12/12): **(1) THE CONCEPTUAL FIX:** the instrument GENERATES the D0..D15 bus — it is the **Digital Output** everywhere it is named (workbench rail, View menu, window title; the stale "D0..D9" label corrected to the sixteen-line standard), and the window's "trigger" is honestly reframed as **Align view** — it only aligns THIS view's window onto the generated stream, while the input-side trigger stays where it belongs, in the Logic Analyzer; **(2) THE DEBUG:** the align loop rebuilt all 16 series on every fire (~400 fresh XyDataSeries per second — now ONE arm before the loop) · the time axis carried no units in this window (now Time (s) + SI ticks) · the per-lane per-tick array pairs are gone (the TWO-PASS law: count first, emit into exact-size reused buffers — the periodic patterns allocate NOTHING in steady state, and a runtime guard throws if the passes ever disagree); **(3) THE DISPLAY LAW:** the **LANE RAIL** on the chart itself — per lane a colour chip, the name D0..D15 and the LIVE level badge (0/1) — it survives the lane panel being docked away or collapsed, dims with a hidden lane, and never eats a zoom · **Follow live** + the window ladder (Full/100 ms..10 s; a manual zoom releases the view) · the view-span readout in SI units in the status line · the per-lane **Inv** (an output instrument flips the polarity it drives: duty → 1 − duty).

| # | Action | Expected |
|---|--------|----------|
| 157 | Close the exe → Rebuild (clean bin/obj) → Tools → Run self-test… (All sections) | `Failed: 0` → reply "green 2559/0" (unchanged — this round touched no golden's law) |
| 158 | The View menu + the workbench rail + the window title | everywhere it says **Digital Output — pattern generator D0..D15** (no more "Digital inputs", no more D0..D9) |
| 159 | Open Digital Output → the chart's left edge | the LANE RAIL: 16 rows top-to-bottom D0..D15, each with a colour chip matching its trace, the name, and a live 0/1 badge that follows the stream |
| 160 | Run (Per-line PWM) → dock the Lanes panel away or collapse it | the traces stay fully identified (names + colours + levels live on the chart rail) — the rail dims only with a DISABLED lane |
| 161 | The time axis + the status line | the axis is titled **Time (s)** with SI ticks; the status shows `view 200 ms`-style span readouts |
| 162 | Follow live + Window = 500 ms → Run | the newest sample rides the window's right edge at a 500 ms span; now zoom/pan with the mouse → the view stays where you put it (follow released, hint says so); re-check Follow live → it resumes |
| 163 | Lane editor: set D3 duty 0.25, run, then check D3's **Inv** and press Run again | D3's pattern is exactly mirrored (the 25%-high pulses become 75%-high) — the output's polarity control |
| 164 | Align view = Bus pattern, value 0x0004, mask 0xFFFF → Run | the view centres a window on each match (`VIEW ALIGNED at word …`), and the stream does NOT stutter (the 16-series-per-fire churn is dead) |

If every row matches, reply "card R237 OK"; otherwise the row number + what you saw.

## Previous card — R236 (THE COMPLETION ROUND — everything that remained, in one round) — the OVERALL-TEST style

Per the standing directive: the master self-test + one overall pass. ENF: «باقی‌مانده‌ها رو کامل تکمیل کن، تو همین یه پیام همه‌اش» — the last two researched canon items AND the audited canon-gap list AND the compact deck, all delivered (mirror_r236 13/13): **(1) Sinc ×2/×4/×8** — sin(x)/x display reconstruction between the sample points (Blackman-windowed, 12 taps), DISPLAY-ONLY by law: the chart's time span is unchanged (the rate scales by the same factor) and the measurements/cursors/recorder stay on the RAW samples; **(2) the always-on stats strip** — per channel Vpp over acquisitions: mean ± sigma [min..max] n=… (Welford) + the Vpp histogram (Unicode bars), riding the 66 ms throttle; **(3) Trend Vpp** — the last 512 acquisitions' Vpp drawn on line 6; **(4) Ref A** — store the frozen window → show it → live-minus-reference (the sample-aligned drift); **(5) Triggered (auto)** — trigger priority with the classic free-run fallback: no edge for the whole budget (max(150 ms, 4 windows)) → one AUTO sweep through the SAME honest pipeline → re-arm; **(6) Skew ns** — the per-channel deskew riding its own time grid; **(7) Memory** — 100 k / 1 M / 5 M deep-buffer depth (the tail carries across); **(8) Zoom A–B** — the magnified cursor span at FULL sample rate from the deep buffer; **(9) THE COMPACT DECK** — two tight rows + a collapsed "Files & info" expander + the stats strip at the bottom edge: half the height, no ragged empty space.

| # | Action | Expected |
|---|--------|----------|
| 147 | Close the exe → Rebuild (clean bin/obj) → Tools → Run self-test… (All sections) | `Failed: 0` → reply "green 2559/0" (2556 + 3 R236 goldens) |
| 148 | The deck itself: open the scope | a compact two-row deck — Run/Single/Clear/Auto-set + Mode/Detect/Sinc/Rate on row 1, the channel front-end + Memory/Display/Trend/RefA/Zoom/Rec on row 2; the file buttons hidden behind "Files & info ▾"; the stats strip lives at the deck's bottom edge |
| 149 | A 1 kHz sine at 2.5 MS/s (2.5 samples/period — spiky) → Sinc = ×4 | the trace becomes a smooth continuous sine between the sample points; the time span and the cursor readings do NOT change (display-only); Off returns the spikes |
| 150 | Any running signal — watch the stats strip at the deck's bottom | per channel: `CH1 Vpp 2.000±0.003 [1.99..2.01] n=…` growing + the `hist ▁▂▄█▆▂▁` bars (real counts over the last 512 acquisitions) |
| 151 | Trend Vpp with a slowly drifting amplitude | line 6 shows the Vpp trend over the last 512 acquisitions — the drift becomes a visible curve |
| 152 | Ref A on a stable sine: click once (store+show), twice (live−ref), three times (off) | the frozen window overlays; then the difference trace (near-zero noise for a stable signal — the DUT's drift against its own past); then clean |
| 153 | Mode = **Triggered (auto)**, trigger level set where the signal never crosses | after ~4 window-times the scope shows a free-run window anyway (status "AUTO (free-run)") and keeps doing so; the moment the signal crosses, real triggering resumes |
| 154 | Skew ns = 1000 on CH2 (two identical channels) | CH2's trace shifts 1 µs against CH1 — its own time grid moved, the others untouched |
| 155 | Memory = 100 k after a long run → Measure → Deep measure | the deep measurement covers the last 100 k samples (the ring's newest tail carried across the change); 5 M gives the long view |
| 156 | Cursors A/B on a sparse region → Zoom A–B | the floating ZOOM panel shows the A–B span at FULL sample rate — sub-interval detail the main view's decimation hides; ✕ closes it |

If every row matches, reply "card R236 OK"; otherwise the row number + what you saw.

## Previous card — R235 (THE RESEARCHED GAP LIST, PART 1 — the vertical channel + the envelope acquisition) — the OVERALL-TEST style

Per the standing directive: the master self-test + one overall pass. The researched canon delivered — the per-channel front end every real scope carries and we lacked, plus the fifth acquisition mode (mirror_r235 13/13, every number COMPUTED first): **the CHANNEL row** (pick CH1..CH4, then its front end): **Coupling DC/AC/GND** (AC = the input capacitor — the classic 10 Hz corner: the DC component drains away; GND = the front end is grounded, the trace is exactly 0 V) · **BW 20M** (the classic one-pole 20 MHz limiter: DC passes exactly, −3 dB at the corner, HF noise dies) · **Invert** (negates the displayed volts — the LAST stage) · **Probe 1X/10X/100X/1000X** (the readout carries the TIP voltage: 1 V at the BNC on 10X reads 10 V). Everything downstream — the acquisition modes, chart, cursors, DMM, measurements, recorder, deep buffer, X-Y, persistence, math — sees the CONDITIONED volts, exactly like a real scope. **Detect: Envelope** — the min/max of each sample pair across the last N acquisitions (a glitch that appears ONCE stays on screen for the whole cycle; the fresh cycle drops it; the interval rate halves honestly). The changes apply LIVE.

| # | Action | Expected |
|---|--------|----------|
| 139 | Close the exe → Rebuild (clean bin/obj) → Tools → Run self-test… (All sections) | `Failed: 0` → reply "green 2556/0" (2551 + 5 R235 goldens) |
| 140 | Channel row: CH1 + Coupling = **AC**, source = sine 1 kHz + DC offset 2 V → Run | the trace rides at 0 V (the offset drains away within a second — the input capacitor's law); switching back to DC brings the +2 V offset |
| 141 | Coupling = **GND** (any signal) | the trace is a flat EXACT 0 V line; back to DC the signal returns instantly |
| 142 | Source = sine 30 MHz at 100 MS/s: toggle **BW 20M** on/off | with BW off the sine is full height; with BW on it drops to ~64% (the one-pole at 30 MHz) and any HF noise visibly quiets — a 10 MHz sine stays ~98% (the passband is honest) |
| 143 | Toggle **Invert** on a sine | the trace mirrors around 0 — and the cursors/DMM read the negated volts (the measurements follow the front end) |
| 144 | Probe = **10X** on a 1 V sine | the trace grows ×10 and the cursors/DMM read ~10 V — the TIP voltage; 100X/1000X scale accordingly |
| 145 | Detect = **Envelope**, N = 4: a sine with a rare narrow glitch (or just noise spikes) → Run | the trace shows the fattened min/max band; a spike that appears in ONE acquisition stays painted for the whole 4-acquisition cycle, then the fresh cycle drops it |
| 146 | Coupling = AC with a very slow square (≤2 Hz) | the classic AC-coupling SAG: the flat tops droop toward 0 (the 10 Hz corner at work) — the honest analog behavior, not a bug |

If every row matches, reply "card R235 OK"; otherwise the row number + what you saw.

## Previous card — R234 (THE INDUSTRIAL PERFORMANCE LAW, WAVE 2 — the X-Y and persistence hot paths) — the OVERALL-TEST style

Per the standing directive: the master self-test + one overall pass. The audited candidates of R233's list, MEASURED before touching anything — three real findings, all fixed (mirror_r234 12/12): **(1) X-Y MODE** evicted its window from the FRONT of a List every tick (RemoveRange — the same disease R232 killed in the deep buffer: at a 100k window and 250 ticks/s, ~0.4 GB/s of pure memmove for the channel pair) AND materialized the full window into two fresh LOH arrays every tick, AND built a brand-new XyDataSeries every tick — together ~**1.2 GB/s** of copying + LOH churn at the typical point; now the carries are rings (O(1)), the frame is built DIRECTLY from the rings (`XyFrame.BuildFromRing` — zero window materialization, exactly Build's equal, pinned by golden), and ONE series per line is reused: **~20 MB/s, ~60× less, ZERO LOH allocation**; **(2) PERSISTENCE** allocated a fresh window array per channel per completed window and shifted its carry — now a true queue (`CopyHead` + `RemoveHead`, O(1)) with ONE reused scratch; **(3) THE CHART** drew the overview rect TWICE per pushed range (every rolling tick) — now exactly once (the serial guard).

| # | Action | Expected |
|---|--------|----------|
| 134 | Close the exe → Rebuild (clean bin/obj) → Tools → Run self-test… (All sections) | `Failed: 0` → reply "green 2551/0" (2549 + 2 R234 goldens) |
| 135 | X-Y mode: two channels (e.g. Ch1 sine 1 kHz + Ch2 sine 1 kHz phase 90°) → Run (Rolling) — let it run minutes; change s/div mid-run | the Lissajous figure (a circle for the 90° pair) draws live and stays crisp; no stutter, no memory creep in Task Manager (the GC pressure of the old per-tick LOH arrays is gone); s/div changes resize the window instantly |
| 136 | X-Y with different s/div windows on X vs Y history (switch channels mid-run) | the figure stays correct — the frame is tail-aligned on the two rings' common window |
| 137 | Persistence mode: a slow sine + decay sweep → Run minutes | the phosphor map still decays and paints exactly as before (the drain is a queue now — same order, same windows, zero per-window allocation) |
| 138 | Rolling Y-T mode: watch the minimap's viewport rect during a long run | the rect tracks the live window exactly as before — it is now drawn once per tick instead of twice (invisible change, half the work) |

If every row match, reply "card R234 OK"; otherwise the row number + what you saw.

## Previous card — R233 (THE RUN'S VERDICT CLOSED + the industrial performance law) — the OVERALL-TEST style

Per the standing directive: the master self-test + one overall pass. The FIRST REAL RUN of the R232/R231 work came back **2545/4** — and every failure is now understood, fixed, and pinned (mirror_r233 10/10): **(1) the R231 closed-table golden asserted the wrong pair** — 287 is the cut's last sample (−130.5 mV); the duplicate is [288] == the start == 0 V, played AGAIN at the wrap (the fold numbers 289 / 996.54 Hz / −3,460 ppm stand); **(2+3) THE PAIR LAW — the C# had `(len−1)/2` while the law is COMPLETE PAIRS (`len/2`: 400 in = 200 pairs = 400 out)** — the mirror was right, the C# deviated, the golden caught it: the system worked exactly as designed; **(4) the average golden ASSUMED its noise sigma instead of measuring it** — the engine was exactly right (0.0310 ≈ 0.1155/4 = the uniform generator's true σ/√16); a golden now measures its own input. **THE INDUSTRIAL PERFORMANCE LAW (ENF: «حداکثر دقت، حداکثر سرعت و پرفورمنس و گراف — هیچی صورت‌گیره و واقعی باشه؛ این یه محصول صنعتیه»)** — the first law delivered: the chart's AppendStream refreshed the nav region on EVERY append (up to 1,500 region walks/s) while the 250 ms overview timer already owns the region and its repaint cadence — the per-append walk is gone (4/s, **375× less**), the minimap keeps exactly the update rhythm it always had.

| # | Action | Expected |
|---|--------|----------|
| 131 | Close the exe → Rebuild (clean bin/obj) → Tools → Run self-test… (All sections) | `Failed: 0` → reply "green 2549/0" (2545 + the 4 closed) |
| 132 | A long Rolling run (4 channels, 100 MS/s, several minutes) — watch the minimap/overview strip and drag the window | the overview strip still tracks the stream at its ~250 ms rhythm (visually unchanged — that cadence is its design); the main trace, the cursors and the UI stay smooth |
| 133 | Peak detect on a noisy square (row 126's setup) — the pair-law fix changes nothing visible | the trace still "fattens" to the pair extremes; a glitch anywhere — including the LAST pair of a chunk — is shown |

If every row match, reply "card R233 OK"; otherwise the row number + what you saw.

## Previous card — R232 (THE SCOPE ROUND — the researched acquisition modes + the hot-path audit) — the OVERALL-TEST style

Per the standing directive: the master self-test + one overall pass. R232 opens the MAIN section (ENF: «بریم سراغ بخش اصلی کارمون، اسیلوسکوپ... ابتدا یک تحقیق جامع... چه اپشنی بدرد بخور هست و ما نداریمش و بذارش توی کار... یک دیباگ اساسی از همه ابعاد... حداکثر پرفورمنس»). **THE RESEARCH (Tek's TDS/MDO acquisition primer, Keysight's guide, Hantek DSO2000):** every real scope carries four acquisition modes — we had ONE (Sample). **NOW DELIVERED:** the ACQUISITION panel's "Detect" row: **Sample** (one point per interval) · **Peak detect** (the highest and lowest of each consecutive pair — a glitch narrower than the interval can never hide again; the interval rate halves, reported honestly in the time axis) · **Hi-Res** (the pairwise average — more vertical resolution, less bandwidth) · **Average N** (the running mean over N = 2..512 windows — the repetitive signal reinforces, uncorrelated noise cancels; sigma falls exactly 1/√N). **THE PERFORMANCE AUDIT (four real findings, all fixed and pinned in mirror_r232 14/14):** (1) the 1M-point deep buffer shifted up to **8 MB per tick** once full (List.RemoveRange — GB/s of pure copying at 250 ticks/s) → **DeepRing** (O(1), never moves more than the chunk — ~200× less copying at the typical tick); (2) the transform allocated a fresh array per channel per tick → reused scratch; (3) the math channel built a Dictionary + strings per tick → one prebuilt; (4) the cursor readout + stats/DMM panels churned WPF text at up to 250 Hz → a 66 ms throttle on the live path only (cursor drags stay immediate).

| # | Action | Expected |
|---|--------|----------|
| 124 | Close the exe → Rebuild (clean bin/obj) → Tools → Run self-test… (All sections) | `Failed: 0` → reply "green 2549/0" (the run's truth — see the R233 card: the first real run found 4 failures, all closed) |
| 125 | Oscilloscope → HORIZONTAL/ACQUISITION: see the new "Detect" row | "Detect:" combo (Sample / Peak detect / Hi-Res / Average) + the N box (16); the tooltip tells each mode's law |
| 126 | Ch1: square 1 MHz, Noise 0.05 → Run (Rolling) → switch Detect to **Peak detect** | the trace visibly "fattens" to the pair extremes — every noise spike between the grid points is now SHOWN (Sample mode hides sub-interval glitches); the DisplayHint explains the halved interval rate |
| 127 | Same signal, Noise 0.2 → Detect = **Hi-Res** | the trace visibly quiets (the pairwise average halves the noise, gains bits — the boxcar roll-off is the honest price) |
| 128 | Same signal, Noise 0.2 → Detect = **Average**, N = 64 | over ~a second the noise collapses (√64 = 8× quieter) while the periodic waveform itself stays — the repetitive signal reinforces, the uncorrelated noise cancels |
| 129 | Run 30 s with 2-4 channels at 100 MS/s → Measure tab → Deep measure | still correct after millions of samples — the ring kept the LAST 1,000,000 per channel (the old List spent its time memmoving) |
| 130 | During a long 4-channel run: drag the time cursors, resize the window, watch the status line | the UI stays responsive; the cursor readout tracks at ~15 Hz (visually live), cursor DRAGS are immediate; the tick-ms EMA in the status stays low — no GC storms |

If every row matches, reply "card R232 OK"; otherwise the row number + what you saw.

## Previous card — R231 (POINT ON POINT — the wrap is drawn; the end-step truth is told) — the OVERALL-TEST style

Per the standing directive: the master self-test + one overall pass. R231 answers ENF's angry question: «چرا وقتی دکمه snap رو میزنم نقطه با نقطه برابر نیست؟ از 256 تا 1024×16 دستو باز گذاشتم بازم نمی‌تونی نقطه پایان رو با نقطه شروع هماهنگ کنی!» **THE MATHEMATICAL TRUTH (simulated first, mirror_r231 9/9):** a perfect loop MUST end ONE NATURAL STEP below its start — the wrap itself supplies that step, so the pin's staircase stays perfectly uniform and the loop replays the SAME samples forever (bit-exact; max deviation 3.3e-14 over 4 loops). Forcing the end ONTO the start is even worse than a duplicated sample: the start value plays TWICE (a one-sample hold — the true next sample is +130.5 mV for the 1 kHz sine) AND the loop stretches to S+1 points, folding the frequency to 6×48000/289 = 996.54 Hz — a **−3,460 ppm frequency error**. **WHAT WAS ACTUALLY BROKEN (he was right to be angry): the chart never drew the wrap** — the trace stopped one step short of the start and looked unmatched. **THE FIX (display-only, the data never touched):** the channel render now appends one display point — the first sample — so the trace LANDS ON the start point (point on point, exactly what he wanted to see, and it is also the truth: that IS the next value the pin plays). The seam readout and the SNAP hint now say it in words, with the numbers.

| # | Action | Expected |
|---|--------|----------|
| 119 | Close the exe → Rebuild (clean bin/obj) → Tools → Run self-test… (All sections) | `Failed: 0` → reply "green 2543/0" (2541 + 2 R231 goldens) |
| 120 | Arb Editor → A: `sin(2*pi*1000*t)`, fs 48000, Length 1024 → Generate → **SNAP** → look at the chart | the trace now CLOSES: after the last sample it lands exactly ON the start point (the wrap, drawn) — point on point; the hint ends with "POINT ON POINT: the end sample sits one natural step (130.5 mV) below the start — BY DESIGN: the wrap itself supplies that step… Forcing the end ONTO the start would play the start value TWICE and stretch the loop to 289 points, folding the frequency to 996.54 Hz. The chart draws the wrap — the trace LANDS on the start point." |
| 121 | The same chart with **Seam lines** on | the dashed midline + the start line; the END line sits ONE natural step below the start line — and the drawn wrap connects them; the seam panel (LOOP SEAM) reads "ρ=1.00 ✓ perfect loop (N=288; the end sits one natural step below the start — the wrap supplies it)" |
| 122 | 60 Hz @1000 → SNAP | the same story: the trace closes on its start (the wrap drawn), one natural step (5.65 mV) below |
| 123 | 997 Hz @1024 → SNAP | the honest approx: the best cut still steps 1.4 mV (the period is not a whole number of samples — no cut can close it), and the SAME point-on-point note explains the rest |

If every row matches, reply "card R231 OK"; otherwise the row number + what you saw.

## Previous card — R230 (the H7 CLOCK TRUTH — the editor tells the pin's whole truth) — the OVERALL-TEST style

Per the standing directive: the master self-test + one overall pass. R230 answers ENF's order: «سیگنال DAC تولید کنیم توی خروجی... هم فرکانسمون پیوسته در بیاد و هم فرکانسمون دقیق در بیاد؛ چیزی که اینجا به دست میاریم همون باشه که توی سخت‌افزار می‌بینیم. اول برو در رابطه با DAC تحقیق بکن، قواعد و قانون‌هاش رو درک بکن، در رابطه با پیوستگی سیگنال تحقیق بکن، بعد روش کار کن» — the DAC is the **STM32H743IIT6's**, driven the canonical way (TIM6 TRGO on update → the DAC trigger → circular half-word DMA into DHR12R1, 12-bit right-aligned). **THE RESEARCHED LAWS (all pinned, mirror_r230 18/18):** fs = TIMxCLK/((PSC+1)(ARR+1)) with 16-bit PSC/ARR; H743 @ 480 MHz core → APB1 120 MHz → TIMxCLK 240 MHz; f = K·fs/S (S = the R229 seamless loop, K its cycles — S/K is the signal's own samples-per-cycle, INVARIANT to the cut); **EXACT iff d = K·TIMxCLK/(S·f*) is an integer that factors into two 16-bit values** (the famous prime 65537 cannot — the timer has no such divider); the DMA's NDTR is 16-bit (the table ≤ 65,535); the 12-bit DAC is specified to 1 Msps (the H743's buffer settles a full-scale step in ~1.7 µs typ — fs above that gets the honest warning, never silence); the pin is a **zero-order-hold staircase** (the fundamental comes out ×sinc(f/fs), the images live at n·fs ± f). **THE DELIVERABLE:** the LOOP SEAM panel's new **H7 program** row (f* · TIMxCLK · Vref → Compute) — report-only, the authored table is never mutated: it cuts the channel at its first return, solves the integer clock law, and prints the WHOLE firmware program — PSC/ARR, the exact-or-ppm frequency, the circular DMA (NDTR + bytes), the 12-bit codes with the worst quantization, the ZOH truth, and the settling warning.

| # | Action | Expected |
|---|--------|----------|
| 111 | Close the exe → Rebuild (clean bin/obj) → Tools → Run self-test… (All sections) | `Failed: 0` → reply "green 2541/0" (2531 + 10 R230 goldens) |
| 112 | Arb Editor → A: expression `sin(2*pi*1000*t)`, fs 48000, Length 1024 → Generate → LOOP SEAM → H7 program: f* 1000, TIMxCLK 240000000, Vref 3.3 → **Compute** | "H7 PROGRAM for channel A — the pin does EXACTLY this: Loop: the first return at 288 points (6 whole cycles), 736 dropped — the samples are untouched. TIM6: PSC=49, ARR=99 → TRGO at fs = TIMxCLK/((PSC+1)(ARR+1)) = 48000 Hz — the DAC's trigger. Frequency: f = K·fs/S = 1000 Hz — EXACT (the error is identically zero: every term an integer). DMA: circular, half-word, NDTR = 288 → 576 bytes — the loop replays forever, zero CPU. DAC: 12-bit right-aligned (DHR12R1), codes 0..4095 … worst quantization ±244 µV (LSB 488 µV; the pin's own step is Vref/4096 = 805.7 µV). The pin: a zero-order-hold staircase — the fundamental comes out ×0.999286; the images live at n·fs ± f (your reconstruction filter's job)." |
| 113 | Same table, f* 2000 → Compute | the same loop, EXACT 2,000 Hz (PSC=49, ARR=99 — the S/K invariant: any whole-cycle cut of the same signal gives the same program) |
| 114 | `sin(2*pi*997*t)` @1024 → Generate → SNAP (cut at 337) → H7 program: f* 997 → Compute | approx: "f = K·fs/S = 997.032641 Hz — the best the integers allow (Δ +0.032641 Hz = +32.7 ppm; a different TIMxCLK or a different table length can close it — never bent data)" + the honest seam note (the loop's own wrap still steps 1.440 mV) |
| 115 | f* 40000 → Compute | EXACT at fs = 1,920,000 Hz — and the warning: "[!] fs = 1.92 MHz is ABOVE the DAC's 1 Msps spec (the buffer settles a full-scale step in ~1.7 µs typ) — full-scale steps will not settle; lower fs or accept the slew." |
| 116 | TIMxCLK 200000000 (the 400 MHz core), f* 1000 → Compute | approx with its honest ppm (the clock CONFIG matters — 240 MHz hits it exactly, 200 MHz cannot) |
| 117 | `sin(2*pi*60*t)` @1000 → Generate → H7 program: f* 60 → Compute | EXACT 60.000 Hz — PSC=49, ARR=99, fs = 48 kHz, NDTR = 800 (the table the old snap refused loops perfectly on the real clock) |
| 118 | A table longer than 65,535 points (e.g. Length 70000, any expression) → Compute | "H7 program REFUSED … the loop (70,000 points) exceeds the DMA's 16-bit NDTR (65,535)" — the honest hardware law, no violence |

If every row matches, reply "card R230 OK"; otherwise the row number + what you saw.

## Previous card — R229 (the FIRST-RETURN CUT — free the length; the exactness lives in the clock) — the OVERALL-TEST style

Per the standing directive: the master self-test + one overall pass. R229 answers ENF's order: «ما قانون پوینت ثابت نذاریم ... نقطه شروع سیگنال رو در نظر می‌گیریم، اولین جایی دوباره که به نقطه شروع سیگنال‌مون رسیدیم همونو کپچر کنیم و تعداد پوینت‌های بای‌مونده رو ازش پاک کنیم ... مثلاً 1024 نقطه داریم، روی نقطه 1000 پیوسته می‌شه، اون 24 نقطه رو در آب می‌کنیم ... توی سخت‌افزار مقدار دیتایی که باید انتقال بشه (DMA) رو محدود می‌کنیم و برای فرکانس خروجی مقدار تایمرها». **THE LAW:** the length is FREE (anywhere in the ladder range 256..16384); the SAMPLES ARE NEVER TOUCHED — the loop simply ends at the signal's own first return (value AND slope, both below one DAC LSB = an exact return), and the exactness lives in the CLOCK: **f = K·fs/S exactly** (the 984.375 Hz fold is DEAD — a 1 kHz table loops at exactly 1000 Hz), and any other exact target f* comes from the timer (**fs' = f*·S/K**), never from bending the data. The R228 resample-closure is retired from the SNAP button (the engine stays for pinned-length needs). Every number simulated first (mirror_r229 17/17).

| # | Action | Expected |
|---|--------|----------|
| 101 | Close the exe → Rebuild (clean bin/obj) → Tools → Run self-test… (All sections) | `Failed: 0` → reply "green 2531/0" (2519 + 12 R229 goldens) |
| 102 | Arb Editor → A: expression `sin(2*pi*1000*t)`, fs 48000, Length 1024 → Generate → **SNAP** | "Cut channel A at the FIRST RETURN: 288 points kept (6 whole cycles), 736 dropped — the samples are UNTOUCHED (a bit-exact prefix...). EQUILIBRIUM: the wrap's value error 1.054 V → 0.000 V and the slope kink ... The loop frequency is EXACTLY 1,000 Hz = 6 × 48,000 / 288 ... that is the DMA count." — the table is now 288 points, the chart shows 6 perfect cycles, the seam start/end lines LAND ON EACH OTHER |
| 103 | Same with `sin(2*pi*2000*t)` @1024 | the cut lands at 264 (11 whole cycles of 24) — EXACT, 2,000.000 Hz; no PAD machinery, no period continuation |
| 104 | `sin(2*pi*1125*t)` @1024 → SNAP | the rational period (3 cycles in 128 samples) returns exactly at the ladder minimum: 256 points, K = SIX, exactly 1,125 Hz — the TRUE cycle count, not the count of returns |
| 105 | An expression whose table already loops (e.g. 21 cycles at 1024: `sin(2*pi*21*n/1024)` is not expressible — use Length 1024 with `sin(2*pi*984.375*t)`) → SNAP | "already loops at its own length — no shorter return exists, nothing to cut (the wrap still steps ... the sampling grid's own curvature...)" — a certified no-op, not one sample touched |
| 106 | `sin(2*pi*60*t)`, fs 48000, Length 1000 → SNAP | 1.25 cycles — the OLD snap refused this; the cut loops it PERFECTLY: 800 points, K=1, exactly 60.000 Hz (the full scan needs no period estimate) |
| 107 | `sin(2*pi*997*t)` @1024 → SNAP | no exact return exists (the period 48.144 samples is not a whole number): the BEST cut is reported honestly — "the wrap still steps 1.440 mV ... the direct loop frequency is 997.0326 Hz; for an exact target f* set the sample clock to fs' = f* × 337 / 7 (the timer math — the data stays untouched), or crossfade the residual away." |
| 108 | With **Seam lines** + **Cursors** on the cut table (row 102) | the start/end lines LAND ON EACH OTHER; the cursor-measured period × K matches the reported loop frequency exactly (1,000 Hz — no fold) |
| 109 | HW table: pick 1024 → **Build** (after row 102's cut, or on a fresh 1024 table) | "HW loop built ...: 288 points (6 whole cycles), 736 dropped — the samples are UNTOUCHED (a bit-exact prefix; nothing was resampled to the ladder). The DMA carries 288 points; the loop frequency is 1,000 Hz = 6 × 48,000 / 288 — EXACT ..." — the old snap→resample→crossfade chain is gone |
| 110 | HW table: pick 256 → Build on a `sin(2*pi*50*t)` @1024 table (first return 960 > 256? no — 960 fits) — instead try `sin(2*pi*30*t)` @1024 (return 1600 > 16384? no) — the honest window case: `sin(2*pi*10*t)` @1024 (return 4800 > 1024) | "HW loop REFUSED ... the signal's first return does not fit the 1,024-point window (pick a bigger rung)" — an honest refusal, no violence to the data |

If every row matches, reply "card R229 OK"; otherwise the row number + what you saw.

## Previous card — R228 (the FULL-PAGE CHARTS + the EQUILIBRIUM closure) — the OVERALL-TEST style

Per the standing directive: the master self-test + one overall pass. R228 answers ENF's two-part order — **the layout corrected after his follow-up** («منظور من این نبود که پنل سمت چپ رو این‌قدر زشت و عریض کنیم... به همون حالت خودش زیبا و قشنگ بود. فضای چارت‌های سمت راست رو بزرگ‌تر کنیم، یکی از چارت‌ها کل صفحه رو داشته باشه. اگه خواستم چهار تا رو ببینم، اسکرول کنم پایین»): **(1) THE LAYOUT** — the LEFT panel keeps its compact single-page self exactly as before (the sources in the top bar, the A/B selector swapping the edited channel, MATH in TABLE OPS); the RIGHT chart area is now a vertical scroll of FOUR FULL-PAGE charts — page 1 = channel A's chart on the whole screen (its V/div · s/div bar above it), scroll down = channel B's full page, then SUM, then XY/Lissajous. The A·B / SUM A+B / XY buttons JUMP to their page; a page renders when it scrolls into view (the SUM beat never burns time off-screen). **(2) THE ALGORITHM — «فوق‌فوق پیشرفته ... هم محور y هم در محور x به تعادل برسه ... به معنای واقعی کلمه باید دقیق باشه»:** the R226 snap closed the seam by RATIO (ρ ≤ 1.05) — at high frequencies a ratio-passing seam still carried a real ABSOLUTE error (~200 mV class: the wrap step vs the natural continuation), because its only precision knob was the INTEGER truncation length (one sample of S error = one full phase slip). **THE NEW ENGINE — `LoopSeam.CloseLoop` (mirror_r228 18/18):** the period estimate, then the INTEGER S search (round(K·P) ± 2 — every candidate judged on the FULL table by the wrap's VALUE error + SLOPE error), then a CONTINUOUS secant refinement of the rate inside the S bucket (the sub-sample phase); reads go through a CUBIC (Catmull-Rom) period-continuation sampler with a step-detecting linear fallback (a square never rings, a sine's crest is never cut). THE RESULT: **1 kHz @1024 closes to ≤ 10 µV** (was > 1 V raw) and matches a BORN-PERFECT 21-cycle grid table on both axes within 10 µV, every sample within 0.2 mV; the PAD case (2 kHz, S=1032 > 1024) closes through the period continuation, matching the born-perfect 43-cycle grid. **THE TRUST ANSWERS (his direct question — قابل اعتماده؟):** a passing table is a BIT-EXACT no-op (not one sample moves); the length is pinned (exactly N, never more points than designated); out[0] == src[0] (the phase anchor — NO time shift); the level is preserved (RMS within 0.2%, the fractional cycle's residual DC closed by construction); < 2.5 cycles / nonstationary content is refused honestly; and the SNAP hint now REPORTS the absolute errors: "the wrap's value error 1.054 V → 4.5 µV, the slope kink … → … (refined to sub-sample precision)". Static check **#78** (probe-FAIL both directions — the probe caught a lying-report class and the check was strengthened to pin the MEASURED errors). +10 goldens.

| # | Action | Expected |
|---|--------|----------|
| 92 | Close the exe → Rebuild (clean bin/obj) → Tools → Run self-test… (All sections) | `Failed: 0` → reply "green 2519/0" (2509 + 10 R228 goldens) |
| 93 | Arb Editor → look at the RIGHT side | channel A's chart fills the WHOLE screen; scroll down (the scrollbar, the wheel over the bars/readout, or the jump buttons) → channel B's full page, then SUM, then XY — four full-screen chart pages, each with its own bar above it; the wheel over a chart still zooms that chart; the LEFT panel is back to its compact single-page self (sources in the top bar — exactly as before) |
| 94 | The A/B selector → B, set fs/length, build an expression | the editor swaps to channel B as before (the fields load B's own values); the build lands in B, A untouched; B's chart updates on its own page (jump or scroll to it) |
| 95 | Build the DEFAULT expression on A (1024 @ 48 k) → press **SNAP** | the hint: "Seam closed for channel A — EQUILIBRIUM, both axes: the wrap's value error 1.054 V → … µV, the slope kink … (refined to sub-sample precision). 1,024 samples stay 1,024 (K=21 whole cycles), ρ 6.64 → ~1.0 ✓ seamless — the wrap now continues naturally. The loop pitch lands on the fs/N grid: f' = 984.375 Hz…" — the ABSOLUTE errors, before and after |
| 96 | Repeat 95 with a 2 kHz expression (sin(2*pi*2000*t)) — the PAD case | closes the same way: K=43, the table pads PAST its end through the period continuation (S=1032 > 1024), the result matches a born-perfect 43-cycle table — no seam inside the padded region |
| 97 | An EXACT table (e.g. 21 cycles at length 1008: expression sin(2*pi*21*t), length 1008) → **SNAP** | "already passes the seam law (ρ=1) — a BIT-EXACT no-op, not one sample touched" — good data is NEVER modified |
| 98 | With **Seam lines** on, watch the START/END lines through rows 95-97 | before: far apart; after SNAP: they LAND ON EACH OTHER (the equilibrium); on the no-op: unchanged — the visual matches the reported volts |
| 99 | **Cursors** on the closed table | the measured span corrects to the pin frequency (f 979.59 Hz → pin 984.375 Hz, K=21) — the readout, the seam and the pin all agree now |
| 100 | TABLE OPS → Math: A + B, into A → Apply | the LCM beat lands in A; undo brings A's table back |

If every row matches, reply "card R228 OK"; otherwise the row number + what you saw.

## Previous card — R227 (the space, the label clarity, and the TIME/FREQUENCY REALITY AUDIT) — the OVERALL-TEST style

Per the standing directive: the master self-test + one overall pass. R227 answers ENF's three-part report: **(1) THE SPACE** — the four left panels get real room (the POINTS box 170→320 lines of height, the column 268→296 px wide; the column keeps its scroll for the overflow). **(2) THE LABEL CLARITY** — every annotation label now carries a solid dark CHIP (readable on top of the trace) and labels can no longer pile up: the seam-guide labels sit in DISTINCT horizontal slots (left / quarter / half — even when mid, start and end land on the same value), the peak labels get their own bands, the cursor letters are chipped too. **(3) THE REALITY AUDIT (علمی و روی نمودار — همه‌چیز واقعی):** the scientific core — an N-point table looping on the DAC is a PERIODIC signal and its whole spectrum lives on the **k·fs/N grid**; so a cursor-measured fs/Δsmp is the PIN frequency only when the measured span divides the table — otherwise the looping pin plays the NEAREST GRID POINT (the fold), and the readout now SAYS SO: "f 1000 Hz → pin 984.375 Hz (K=21)" (a real measurement, not a display number). The channel readout also gains the loop rate (fs/N — the pin's true repetition frequency). Audited and verified real along the whole chain: the trace (min/max envelope decimation — a mid-bucket spike SURVIVES, nothing hides), the time axis (x = i/fs from the table's own grid), Vpp/peak/RMS/dBm (computed on the FULL table, never the decimated view), the cursors (sample-exact), the seam ρ (full effective table). Mirror **7/7**; +5 checks; static check **#77** (probe-FAIL both directions).

| # | Action | Expected |
|---|--------|----------|
| 86 | Close the exe → Rebuild (clean bin/obj) → Tools → Run self-test… (All sections) | `Failed: 0` → reply "green 2509/0" (2504 + 5 R227 goldens) |
| 87 | Arb Editor → look at the left column | the four panels fill the column's height (POINTS tall and usable); the column is wider; the scrollbar only appears when the window is genuinely small |
| 88 | Build a table → tick **Seam lines** + **Mark peaks** + **Cursors** | every label sits on a readable dark chip ON the trace; the mid/start/end labels sit at DIFFERENT horizontal positions (left / quarter / half — no pile-up even when the values coincide); the max/min labels stack in their own bands; nothing overlaps into an unreadable smudge |
| 89 | Channel A readout (any table, e.g. 1024 @ 48 k) | it now names the loop: "… · loop 21.333 ms (f 46.875 Hz) · …" — the table's true repetition period AND rate (fs/N): what the pin actually repeats at |
| 90 | Default expression (1024 @ 48 k) → **Cursors** → read the f | "f 1000 Hz → pin 984.375 Hz (K=21)" — the measured pattern says 1000, but the LOOPING pin plays the nearest grid point (the fold, live); now press **SNAP**, re-tick Cursors: the measured span corrects and the pin frequency stays 984.375; drag A/B to a span that divides the table (e.g. 512 samples, or the full 1024) → "93.75 Hz ✓grid" / "46.875 Hz ✓grid" (measured IS played) |
| 91 | The honesty sweep: zoom out fully on a table WITH a narrow spike (draw one) | the spike NEVER vanishes at any zoom (min/max envelope: any excursion becomes a vertical line); the readout numbers (Vpp/peak/RMS/dBm/ρ) are identical before and after zoom — they are computed on the full table, not the drawn view |

If every row matches, reply "card R227 OK"; otherwise the row number + what you saw.

## Previous card — R226 (the measurement markers + the pinned snap + the layout repair) — the OVERALL-TEST style

Per the standing directive: the master self-test + one overall pass. R226 answers ENF's three-part report: **(1) THE LAYOUT BUG** — after R225 added the fourth panel (LOOP SEAM), the editor's left column outgrew the window and the bottom panels clipped off-screen (only a header visible); the column now SCROLLS (POINTS keeps its own scroll at a fixed height) — no panel can hide again. **(2) THE MARKERS** — the seam is now VISIBLE and MEASURABLE: the **Seam lines** toggle draws a dashed MIDLINE at (min+max)/2 plus the START line (x[0]'s value) and END line (x[N−1]'s value) — when the loop is continuous they LAND ON EACH OTHER and their separation IS the seam step; the **Cursors** toggle adds the professional cursor pairs on each chart — two draggable vertical TIME cursors (A/B) defaulting to one measured period and two draggable horizontal VOLTAGE cursors (C/D) defaulting to max/min (ΔV = Vpp) — with a SAMPLE-EXACT readout below the bar: Δt in samples, f = fs/Δsmp at full precision (e.g. 984.375 Hz — the number you type into the Signal Generator), C/D/ΔV. **(3) THE PINNED SNAP** — ENF's law: the interpolation/resampling may NEVER produce more points than the designated length (1024/4096/…) — `LoopSeam.SnapToLength` (mirror_r226 **12/12**) snaps to K whole cycles then loop-resamples back to EXACTLY the designated N (the cycle count survives any length — the pitch lands on the fs/N grid, the fold, named in the hint). Static check **#76** (probe-FAIL-first, both directions). +11 checks.

| # | Action | Expected |
|---|--------|----------|
| 78 | Close the exe → Rebuild (clean bin/obj) → Tools → Run self-test… (All sections) | `Failed: 0` → reply "green 2504/0" (2493 + 11 R226 goldens) |
| 79 | Workbench → Arb Wave Editor → narrow the window (or any height) | the LEFT COLUMN SCROLLS: all four panels reachable (POINTS · TABLE OPS + MATH · CHANNEL OUTPUT · LOOP SEAM) — nothing clipped, no header-only ghosts; the POINTS box keeps its own inner scrollbar at fixed height |
| 80 | Channel A: Build the DEFAULT expression (length 1024, fs 48 k) → tick **Seam lines** | each chart shows THREE dashed horizontal lines with left-pinned labels: gray "mid 0.0xx V", teal "start …" and orange "end …" — on the default expression the start and end lines sit FAR APART (the 6.64 seam); the readout still shows ρ=6.64 ✗ |
| 81 | Now press **SNAP** (with Seam lines still on) | the start and end lines LAND ON EACH OTHER (one line, the teal/orange labels stacked around it — the wrap continues naturally); the hint names K=21 whole cycles and f' = 984.375 Hz; the length stays 1024 |
| 82 | Tick **Cursors** (channel A built) | two amber VERTICAL cursors A/B at one measured period of the trace + two violet HORIZONTAL cursors C/D at the table's max/min; below the view bar the readout: "A: Δt 1 ms (49→97 smp) · f 1000 Hz · C … V · D … V · ΔV 2 V" (sample-exact) |
| 83 | Drag the A/B time cursors onto any feature (e.g. one full cycle) | the readout updates LIVE; Δt and f are always whole-sample exact ("f 996.09375 Hz"-style full precision — the value to type into the Signal Generator's frequency field) |
| 84 | With Cursors on, press **Draw: A** | the Cursors tick clears itself (the pencil owns the pointer; the hint says so); ticking Cursors while Draw is on is refused with the same hint |
| 85 | Build channel B too → tick the toggles | BOTH charts carry their own seam lines and their own cursors (independent positions); the readout shows "A: … · B: …" |

If every row matches, reply "card R226 OK"; otherwise the row number + what you saw.

## Previous card — R225 (the loop-seam law — the wrap continuity, OUR standard) — the OVERALL-TEST style

Per the standing directive: the master self-test + one overall pass. R225 answers ENF's law order: «پیوستگی سیگنال در عمل از بین نره — خروجی ملاک عمله، نمایش مهم نیست» — a table that loops on the DAC must continue NATURALLY at the repeat point (no voltage pop like 5V→0V, no invented slope, no frequency change, no phantom trigger). The standard is OURS: **ρ = |x[0] − x[N−1]| / max natural step; SEAMLESS ⟺ ρ ≤ 1.05** (the wrap step may exceed the table's own biggest step by at most 5%) — pinned in `Core/Signals/LoopSeam.cs` (mirror-first `mirror_r225.py` **15/15**). The tools: **FoldFrequency** (the fs/N grid), **BestWholeCycleLength** (1008 for 1 kHz @48 k near 1024), **BuildToneTable** (folded tones — seamless by construction), **SnapToWholeCycles** (autocorr period → truncate/pad at K·P, seam-refined; THE LAW FIRST = a passing table is a no-op; honest refusals), **Crossfade** (a step becomes a ramp), **ResampleLoop** (the loop maps onto the loop — whole cycles survive ANY ladder length). UI: the editor's **LOOP SEAM** panel (live per-channel ρ + SNAP + crossfade + the HW ladder 256..16384) and the Signal Lab's arb readout carries the same verdict. The Chirp preset's half-cycle wrap bug is dead (`sin(2*pi*(t+3*t^2))` — exactly 4 cycles). Static check **#75** (probe-FAIL-first, both directions). +16 checks.

| # | Action | Expected |
|---|--------|----------|
| 70 | Close the exe → Rebuild (clean bin/obj) → Tools → Run self-test… (All sections) | `Failed: 0` → reply "green 2493/0" (2477 + 16 R225 goldens) |
| 71 | Arb Editor → channel A: Build the DEFAULT expression (`sin(2*pi*1000*t) * exp(-3*t)`, length 1024, fs 48 k) | the A readout ends "· seam ρ=6.64 ✗"; the LOOP SEAM panel reads "A: ρ=6.64 ✗ FAILS — SNAP or crossfade" (B shows its own state) |
| 72 | Press **SNAP** on that channel | the hint: "Snapped channel A IN PLACE: 1,024 samples stay 1,024 (K=21 whole cycles), ρ 6.64 → 0.9.. ✓ seamless — the wrap now continues naturally. The loop pitch lands on the fs/N grid: f' = K·fs/N = 984.375 Hz (the fold...)"; the readout flips to ✓; the length STAYS 1024 (R226: the interpolation never produces more points than the designated length); **⟲ Undo** restores the original table exactly |
| 73 | Library → **Chirp** → Load → channel (length 1024) | the readout shows "seam ρ≈1.0 ✓" — the preset loops continuously now (the old 3.5·t² ended mid-cycle: a half-cycle pop every repeat) |
| 74 | Rebuild the default expression (row 71) → HW table combo **1024** → **Build** | the hint tells the story: "HW table built ... snapped to 21 whole cycles (ρ→…), 1,024→1,024 samples, ρ=… ✓ seamless — this is what the micro's pin plays. The loop duration is now 1,024 samples (the pitch follows the length)."; the length field reads 1024; undo works |
| 75 | Channel A from anchors `0,0 / 20,0 / 20,5 / 40,5` (Build) → set Crossfade **8** → **Go** | BEFORE: ρ=1.00 ✓ (the pulse edge equals the wrap edge — an intended step, the law passes it); AFTER Go: the last 8 samples ramp down (the wrap lands at 0.556 V), ρ drops to ~0.11; undo restores the square pulse |
| 76 | Signal Lab → Kind **Arbitrary** → paste 24 numbers `0, .259, .5, .707, .866, .966, 1, ...` (a 21.333-cycle sine) → then a 21-cycle one | the readout under the table: "… samples in table · seam ρ=7.1 ✗" for the first; "· seam ρ=1.0 ✓" for the second — the same law, live, in the lab |
| 77 | Build a 1.25-cycle table in the editor (e.g. expression `sin(2*pi*60*t)` at length 1000, fs 48 k) → **SNAP** | an honest REFUSAL: "the period is not measurable (fewer than ~2.5 cycles in the table; record a longer table). Crossfade instead" — nothing changes, nothing breaks |

If every row matches, reply "card R225 OK"; otherwise the row number + what you saw.

## Previous card — SL-1 / R212 (the Signal Lab epoch opens — the output architecture) — the OVERALL-TEST style

Per the standing directive: the master self-test + one overall pass. R212 delivers the epoch's foundation — ENF's output architecture: **2 independent analog DAC channels (AO1/AO2, now named in the ChannelCatalog)** + **the 16-line digital output rack** (`Core/Signals/OutputRack.cs` — every line independently LATCH (a held 0/1) or PWM (frequency + duty), packed one uint word per sample, bit k = line k, the same words the LA side reads). Mirror-first: `tools/mirrors/mirror_r212.py` **16/16 BEFORE the C# existed**. The Signal Lab gains the DIGITAL OUTPUTS panel: a collapsed Expander (LAW-C3), 16 line-cards in a 2-column scrollable grid (LAW-C4), each card = mode combo + latch toggle or freq/duty boxes + a live LED. During Play the rack streams beside the analog channels and the LEDs follow the generated words — the DIGITAL SIMULATION of the output latch (LAW-T provenance, declared). +17 checks (census-verified 17). R213 (the targeted run) adds the test-section meta case (+2 checks) and preselects the section you work in. **SL-2 (R216): the speaker playback** — per-channel routing (AO1 → left / AO2 → right), one live level (0..400 %), the PC's DAC in-box via winmm (no NuGet): **+17 checks (mirror-pinned)**; expected **2412/0**. **R214 (ENF's machine feedback — the polish wave):** the preview axes are BOTH SI now with the unit on the Y title ("Amplitude (V)"), the channel legend names the traces (AO1 orange / AO2 cyan / the sum green — shown only while the line has data), and the rack LEDs ANSWER AT EVERY STAGE: idle shows the CONFIGURED level the moment a knob changes (High = green at once, PWM = duty glow), streaming shows the MEASURED duty-weighted level of the tick's words. **R215 (ENF's second feedback — master CONFIRMED green 2395/0 on his machine):** the ▲▼ toolbar buttons are REMOVED (ENF's order); the vertical control is now the **V/div selector** (the scope's vertical sensitivity: auto + the 1-2-5 ladder 1 mV/div .. 50 V/div, 8 zero-centred divisions, it sticks) and the **TIMED PLAY** — "Play for [value][s/ms/µs/ns]" simulates EXACTLY the entered duration of SIGNAL time (samples = duration x fs; the last tick clamps to the exact remaining count, so the run lands on the sample; below one sample = a loud refusal naming the 1/fs minimum).

| # | Action | Expected |
|---|--------|----------|
| 1 | Close the exe → Rebuild (clean bin/obj) → Tools → Run self-test… (All sections) | `Failed: 0` → reply "green 2412/0"; the log ends with a `Slowest cases:` line (top-5 with ms timings) |
| 2 | Workbench → Signal Lab | the window opens; DIGITAL OUTPUTS sits collapsed; the preview's left axis is titled "Amplitude (V)" and the bottom "Time (s)", ticks in SI ("500 m", "1 ms" style) |
| 3 | Press **Preview** (any signal, e.g. the 1 kHz preset) | the trace draws; under the Preview/Play/Clear buttons the orange **AO1** chip appears |
| 4 | Check **Channel B (dual output)** → set B's frequency different from A → **Preview** | two traces in two colours; the cyan **AO2** chip joins the legend; check "Sum A+B" → Preview again → the green **AO1+AO2** chip appears |
| 5 | On the preview's top-right combo pick **500 mV/div** (V/div) | the Y axis pins to ±2 V (8 zero-centred divisions) and STICKS through Preview and Play; pick **auto** → the axis fits the data again; the wheel zoom still sticks; double-click = fit |
| 6 | Expand DIGITAL OUTPUTS | 16 line-cards (D0..D15, two columns, the panel scrolls); every mode combo reads "Latch" (never blank); each LED is a visible dark dot with a gray ring |
| 7 | Set D1 = Latch + **High** — and watch D1's LED while clicking | D1's LED turns green THE MOMENT you check High (no Play needed); the PWM lines glow dim green at their duty as you type it (25 → quarter glow, 50 → half) |
| 8 | Set D0 = PWM (250 Hz, 25%), D5 = PWM (1000 Hz, 50%) → **Play** | RackStatus: "16-line rack streaming @ … Hz"; D1 solid green; the PWM LEDs glow STEADY at their duty (no dead-looking flicker at any sample rate); the analog traces stream with their legend chips |
| 9 | **Stop** | "rack stopped - the LEDs show the configured levels."; the LEDs return to the configured glow (D1 stays green while High is checked) |
| 10 | Narrow the window with the panel open | the rack panel scrolls (MaxHeight 230) — the chart keeps its space, nothing is pushed away |
| 11 | Tools → Run self-test… with **Signal Lab** in the Section combo (preselected while the Signal Lab window is the only tool open) | only the Signal Lab cases execute (16 of 151); the summary reads "✓ … checks passed (section 'Signal Lab' · N cases skipped)" — a fraction of the master time |
| 12 | OUTPUT ROUTING → tick **AO1 → left** (fs = 48000, the 1 kHz preset) → **Play** | SOUND from the left speaker; SpeakerStatus: "speaker streaming - AO1→left @ 48 kS/s → <device name>." (R217: the status NAMES the device — if it names the wrong one, pick it in the **Device** combo) |
| 13 | Add **AO2 → right** (Channel B on, a different frequency) → Play | stereo: A on the left, B on the right; SpeakerStatus lists both routes |
| 14 | While playing, set the speaker **Level** to **200** | the sound gets louder LIVE (no restart); setting 0 mutes; 400 is the cap (Play validates loudly outside 0..400) |
| 15 | Set the sample rate to **1 MS/s** (rate preset) with a speaker box ticked → **Play** | a loud refusal naming the 384 kS/s audition cap ("…the audible content is empty physics — the chart is the preview") |
| 16 | **Stop** | SpeakerStatus: "speaker stopped - N frames played" (+ "· X underruns" only if the stream starved — at 48 kS/s there should be none) |
| 17 | In the command strip set **Timed: 10 ms** → press **Play for** (speaker still ticked) | the run stops BY ITSELF at the exact sample count; "timed run finished - 10.00 ms = N samples @ … S/s"; the speaker stops with it (its own status line accounts the frames) |
| 18 | Set Timed: **1 µs** (with the default 48 kS/s) → **Play for** | a loud refusal: "…the smallest playable duration is one sample = 20.83 µs — the entered duration is below it." (no run starts) |
| 19 | DIGITAL OUTPUTS → set D0 = PWM (250 Hz, 25%), D1 = Latch + High → **Play** | the **DIGITAL TIMING** panel under the chart OPENS BY ITSELF and the 16 lanes draw live: D0 a 250 Hz train at 25 % duty, D1 a solid high level, the rest low — the words the output latch will carry, as a real timing view |
| 20 | While playing, collapse DIGITAL TIMING → reopen it; then **Clear** | the lanes keep streaming after the reopen; Clear empties them (with the chart) |
| 21 | R218: with DIGITAL TIMING open, look at the layout | the ANALOG chart still fills the visible page (the preview row is pinned to the viewport); scrolling DOWN brings the digital lanes — now a TALL 420 px 16-lane view, every lane legible; the status line stays FIXED at the bottom while you scroll |
| 22 | R218/SL-3: enable Channel B (two different frequencies) → **View: XY** → Preview, then Play | the preview swaps to the XY graticule: AO1 on X, AO2 on Y, volts with SI ticks on both axes; Play draws the live Lissajous figure (circle/ellipse at equal frequencies, the ratio loops at 1:2); wheel/rubber-band zoom STICKS, double-click fits |
| 23 | In XY mode, UNCHECK Channel B → Preview | the honest fallback: it switches back to the time view with the notice "XY needs Channel B (two analog channels) — switched back to the time view." (never a fake empty plot); the V/div selector is disabled while XY is active |
| 24 | R219: look at the View pair (YT / XY) at the command bar's end | the ugly stock toggle chrome is GONE: two clean theme buttons — the ACTIVE one (YT by default) carries the blue accent, the idle one the normal surface; clicking XY moves the accent |
| 25 | R219: enable Channel B → the "Editing: CH A / CH B" selector appears above Kind → click CH B → set Kind = Sweep (100→2000 Hz, 2 s) → Preview, then Play | the WHOLE definition editor is B's now: AO2 carries the sweep while AO1 keeps its tone (the time view shows both; XY shows the swept figure); switch back to CH A — A's definition is UNTOUCHED; press "Copy CH1 → CH2" — the status says it copied the FULL definition (kind: …), not one tone |
| 26 | R219: open DIGITAL TIMING (configure ≥1 line) → "Lanes: Active lines only" → then "Fit / follow live" | only the CONFIGURED lanes stay visible (the rest collapse; with no configured line it honestly shows all 16 with a notice); Fit fits everything and follows the live edge again; the row states the basis — X = time in seconds (SI), Y = the logic level of D0..D15 top-to-bottom — and "last word:" shows the live hex word while playing |
| 27 | R219: OUTPUT ROUTING → the OUTPUT ASSIGNMENT block → change AO1 ← "A + B (sum)", AO2 ← "Off (silent)" | the two combos take the choice; the summary line updates (AO1 ← A + B (sum) · AO2 ← Off (silent)) and says HONESTLY that the transport epoch (Phase 7) will carry exactly this assignment — today nothing sends; no error, no silent pretending |
| 28 | R220: open DIGITAL TIMING (configure ≥1 PWM line) → look at the command row ABOVE the lanes → press **Play** | the section has its OWN four controls — Preview / Play / Clear / Timed (box + unit + Play for) — the lanes stream, the LEDs glow, "last word:" runs, all WITHOUT touching the top strip; the Play button becomes **Stop**; scrolling to the top shows the analog Play UNTOUCHED (still "Play") |
| 29 | R220: press the top **Play** (analog) while the digital section is stopped | the analog preview/speaker play as always, but the DIGITAL lanes do NOT move and the LEDs stay at their configured idle glow — and the digital expander does NOT open by itself (each section its own play); then press the digital **Play**: the lanes move while the analog charts hold still |
| 30 | R220: the digital **Timed** run — enter 50 ms → "Play for" | the lanes stream for exactly 50 ms of rack time (2400 words @ 48 k) and stop by themselves: "digital timed run finished — 50 ms = 2,400 words @ 48 k S/s — the lanes hold the trailing window." |
| 31 | R220/SL-4: Kind = Sweep → Mode = **Step** (start 100, end 1000, Steps 10, Dwell 50 ms) → Preview | the time view shows the frequency hopping in 10 discrete, evenly spaced steps (100…1000 Hz, endpoints included) with a flat 50 ms dwell per step — a staircase, not a glide; the preview status says "Step sweep 100→1000 Hz, 10 steps × 0.05 s" |
| 32 | R220/SL-4: Sweeps = **Amplitude** (carrier 1 kHz, Amplitude 1 → 5 V, Period 0.2 s) → Preview; then Sweeps = **Freq & Ampl** with Mode = Step | amplitude: the start box relabels to "Carrier (Hz)", the end box hides, and the preview shows a FIXED-frequency tone whose envelope ramps 1→5 V and restarts (a triangle-like envelope at 0.2 s period); Freq&Ampl: both glide together (each step hops frequency AND level); entering 12 V refuses with "Sweep amplitude must be > 0 and at most 10 V (the ±10 V output arch)." |
| 33 | R220 perf: open the lab, play BOTH sections (analog Play + digital Play), scroll, stop, clear | the window should feel LIGHTER than R219 (the hidden lane chart's background ticking is gone, the word readout no longer rebuilds every tick, the analog tick carries no rack work) — subjective row: reply how it FEELS (lighter / same / heavier + where) |
| 34 | R221: open the Signal Lab → look at the preview chart | the chart surface is CLEAN: no Play/Preview/Timed strip over the signal, no V/div over the top-right — the transport controls sit in a dedicated BAR ABOVE the chart (wraps to a second line if the window is narrow); the only things on the chart are the traces, the passive AO1/AO2/sum legend chips, and a tiny "≡" handle in the top-right corner |
| 35 | R221: click the "≡" handle (top-right of the preview) | the zoom/pan toolbar unfolds (jump/pan/zoom/fit buttons); the handle becomes "×"; clicking "×" folds it away again — the signal is never covered unless YOU opened the toolbar |
| 36 | R221 app-wide: open Tools → FFT Analyzer (or the Logic Analyzer / the Scope) → look at its chart | same law everywhere: the chart's zoom toolbar starts FOLDED to the small "≡" handle (it used to sit on the signal permanently); unfold/fold works the same way |
| 37 | R222 (SL-7): in the Signal Lab pick kind **DSB-SC (suppressed carrier)**, carrier 200 Hz, modulator 30 Hz / 1 V → Preview | the preview shows the classic double-sideband envelope: full-depth nulls where the modulator crosses zero (the carrier is GONE — compare with AM depth 1 which keeps a visible carrier bump) |
| 38 | R222 (SL-7): pick **Multi-FSK**, FSK tones `500, 1000, 2000`, modulator square 10 Hz / 1 V → Preview + Play | the tone audibly/visibly SWITCHES between the three entries as the square's level moves (2 kHz on the high half, 500 Hz on the low half — the FFT view shows three honest spikes over time) |
| 39 | R222 (SL-7): pick **QPSK**, modulator amplitude 1 V sine 100 Hz → Preview + switch the view to XY (AO1 vs AO2 or math) | the carrier phase parks in quadrant steps of 90°; a constant modulator level pins ONE phase (315° at +0.5 V) |
| 40 | R222 (SL-10): pick kind **IQ**, order 16, symbol rate 1000, peak 1 V → Preview → View: XY | I rides AO1 and Q rides AO2 (Channel B is NOT needed — the pair is inherent); the XY view draws the 16-QAM constellation grid; the same numbers replay for the same seed (deterministic) |
| 41 | R222 (SL-5): pick **Sequence**, advance **Trigger (advance on button)**, steps `0.5, 1, 1000, S, -` + `0.5, 1, 200, -, M` → Play | step 1 plays then the output HOLDS its last sample; the live readout under the steps shows `step 1/2 · WAITING for trigger · S`; the **Advance ▶|** button in the bar enables — press it: step 2 plays, readout flips to `· M`; Auto mode loops without any button |
| 42 | R222 (SL-12): SPECTRUM SHAPER — lines `1000, 1, 0` + `2000, 0.5, 90`, length 4096 → **Synthesize → arb** | the Arbitrary editor loads 4096 samples; the preview shows the exact two-tone sum; the FFT of the preview puts the lines EXACTLY at 1000 and 2000 Hz (no bin smearing); a line ≥ Nyquist (e.g. 6000 at fs 10k) is refused with an honest status |
| 43 | R222 (SL-14): QUICK BUILDS — carrier 1000 Hz, SNR 20 dB → **Carrier + noise** | a Sum recipe lands in the editor: 1 kHz carrier + noise weighted to exactly 20 dB SNR (noiseRms = 0.1414 V for a 1 V carrier — the status line states it); tweak any field afterwards — it is a normal recipe |
| 44 | R222 (SL-8): OUTPUT ROUTING — Load `50 Ω`, build a Tones recipe 1 kHz @ 1 V | the level readout states `2 Vpp (peak 1 V) · into 50 Ω: 10.01 dBm`; switching to Hi-Z states `no power is drawn`; >10 V peak adds an OVER-the-arch warning |
| 45 | R222 (SL-11/13): **Save state…** with any recipe, then change everything, then **Recall state…** | the recipe, the AO1/AO2 assignment and the load all return exactly; also: open any .enfcap → **To editor** — a recipe capture restores its recipe parametrically, a plain capture becomes the Arbitrary table |
| 46 | R222 (SL-13): play a Tones recipe (1 kHz) → in the bar set Live `1.05 / 1 / 0` → **Apply** | the playing tone bends to 1.05 kHz WITHOUT stopping (the status confirms the exact old→new frequency); with nothing playing the status says so honestly — never a silent no-op |
| 47 | R222 (SL-9): WAVEFORM LIBRARY presets — Dual Tone / Chirp / Pulse Train / ECG / PAL Bars → Preview each | Dual Tone = two visible components; Chirp = accelerating sweep; Pulse Train = gated bursts with quiet gaps; ECG = P-QRS-T shape; PAL Bars = the 8-step staircase |
| 48 | R223: open Tools → Arbitrary Waveform Editor | the DUAL layout: a segmented **A / B** selector, two stacked charts (AO1·A orange chip, AO2·B cyan chip), each with its own **V/div** and **s/div** in a BAR ABOVE it (nothing on the charts), TRACK toggle, Copy A→B / Copy B→A / Swap, Send A / Send PAIR buttons |
| 49 | R223: with A selected, Generate from expression → switch to **B**, change the expression, Generate again | the fields (points / expression / fs / length) swap per channel — nothing is lost on a switch; chart A keeps its table while you edit B |
| 50 | R223: set A's **V/div** to 500 mV and **s/div** to 2 ms (a 1024-sample table @ 48 kHz) | V/div pins the Y axis to 8 zero-centred divisions and STICKS; s/div windows 10 divisions (2 ms/div → 20 ms of the ~21.3 ms table); 'auto' fits the data; the two charts' rungs are independent |
| 51 | R223: CHANNEL OUTPUT on B — scale 2, offset 0.1, Invert ON (a ±1 table) | the chart shows the OUTPUT live: out = −scale·v + dc — **the offset survives the invert** (a −1 sample reads −1.9, not −2.1); the readout carries Vpp, peak, RMS and dBm@50Ω; over ±10 V it says OVER |
| 52 | R223: TABLE OPS — Reverse / Rotate 64 / Normalize 1 / Resample 512 on the edited channel | the geometry edits apply at once; the hint reminds you the anchors stay authored (a rebuild starts clean); an all-zero normalize is refused |
| 53 | R223: Copy A→B, then Swap A↔B | the copy carries the table AND the channel settings; the swap exchanges everything; both charts update |
| 54 | R223: TRACK on, then Build from points | the build lands in BOTH channels (B gets a copy of A — the Siglent track canon); switch tracking off to diverge them again |
| 55 | R223: A = 1024 samples @ 48 kHz, B = 512 @ 48 kHz → **SUM A+B** | the honest loop sum: the readout names the LCM (1024 samples — the true beat period); with B @ 44.1 kHz the sum is REFUSED ("the sum needs ONE clock"); a capped beat says so honestly |
| 56 | R223: **XY** with two different tables | the Lissajous view: A on X, B on Y, the shortest table's window; unequal lengths get the honest "the real trace DRIFTS" note |
| 57 | R223: build both channels → **Send PAIR to Signal Lab…** | the lab opens with Channel B ENABLED: A is its Channel A (arbitrary recipe), B is its Channel B — one click, the coherent dual output |
| 58 | R223 (R221 law): look at all three views of the arb editor | every control sits in bars ABOVE the charts; the charts carry only the folded ≡ zoom handles — nothing covers a signal anywhere in the window |
| 59 | R224 (draw): build a table (≤ 1M samples) → press **Draw: A** in the view bar → left-drag across chart A | the button shows "Draw: A ●"; the drag PAINTS samples along the pointer path (gaps fill linearly — no holes on fast drags); rubber-band zoom is suspended while drawing (the wheel still zooms); switching to B moves the pencil to chart B |
| 60 | R224 (draw WYSIWYG): set channel A scale 2 / offset 0.1 / invert ON → draw on the chart | the pen lands EXACTLY under the cursor (the draw writes the INVERSE of the channel arithmetic: v = (y − dc)/(±scale)) — what you draw is what you see |
| 61 | R224 (undo): Reverse → Rotate → draw one stroke → press **⟲ Undo** (or Ctrl+Z) three times | each press steps ONE edit back (the stroke, then the rotate, then the reverse) with the label in the hint; ⟳ Redo (Ctrl+Y) walks forward; a NEW edit clears the redo path; a fresh Build clears the history (a new authoring) |
| 62 | R224 (session): build both channels with different settings → **Save session…** → change everything → **Open session…** | BOTH channels return exactly: tables, fs, scale/offset/invert, and the authored sources (points/expression texts); the undo histories start clean |
| 63 | R224 (stereo): import a STEREO WAV while editing channel A | L lands in A, R lands in B (the hint names the split and the frame count); both channels' previous tables are undoable; a MONO wav behaves as before (single channel) |
| 64 | R224 (library): pick a preset in the **Library** row → **Load → channel** | one period of the preset loads into the edited channel at the current length/fs (Track applies as usual — a second channel gets the copy) |
| 65 | R224 (math): A = a small table, B = another (same fs) → Math **A − B** into **A** → Apply | the result lands in A: the LCM beat of the two looping tables (the hint names the period); equal lengths combine element-wise; A × B multiplies; with different fs the apply is REFUSED ("one clock"); a result beyond 16M says "capped — honest truncation" |
| 66 | R224 (smooth): set Smooth window 5 → **Smooth** on the edited channel | the table smooths (the one kernel — centered moving average, partial edges); window 1 = identity; it is undoable like every edit |
| 67 | R224 (peaks): tick **Mark peaks** in the view bar | dashed point markers appear at each channel's max and min samples with value + time labels; untick removes them |
| 68 | R224 (shortcuts): focus the editor window → Ctrl+Z / Ctrl+Y | undo/redo fire from the keyboard exactly like the buttons |
| 69 | R224 (cap): build a table > 1,000,000 samples → press **Draw** | an honest refusal: the hint says the table exceeds the draw cap and points to the ops and sources |

If every row matches, reply "card SL-1 OK"; otherwise the row number + what you saw.

## Previous card — R208 (the small-window polish — the LAST software-side item) — the OVERALL-TEST style

Per the standing directive: the master self-test + one overall pass. R208 closes the R184 scan's last open row: the responsive small-window polish. The new informational audit `tools/wrap_audit.py` (NOT a static gate — width estimates are heuristics) found 14 estimated overflow rows; after excluding the 4 host-sized UserControls the real offenders were five windows. Two fix classes: (1) nine dense option rows → **WrapPanel** (the house pattern — the row flows horizontally when wide, wraps when narrow; nothing shrinks); (2) THREE long hint texts TRAPPED inside horizontal rows (the wrap trap: a TextBlock in a horizontal stack gets infinite width and never wraps — one pushed its row ~2100 px) pulled OUT to their own full-width wrapping lines. Final audit: **0 overflowing rows in 29 windows**. No code-behind change, no check change (suite stays 2376).

| # | Action | Expected |
|---|--------|----------|
| 1 | Close the exe → clean bin/obj → **Rebuild** → **Run self-test…** | `Failed: 0` → "green **2376/0**" (unchanged — a cosmetic round) |
| 2 | **Logic Analyzer** → drag the window to its MinWidth (960) | the source row (capture options) wraps to two lines instead of clipping; the lane-map hint sits on its OWN line and wraps |
| 3 | **Oscilloscope** → narrow to MinWidth (1024) → open the Capture options deck | the Mode row and the Trigger row wrap cleanly; the "Window = 10 × timebase…" hint and the Display hint wrap on their own lines |
| 4 | **Eye/Jitter** (the worst ratio: ~1014 px on a 720 px window) · **Digital Scope** · **Arb Wave Editor** → narrow each | every options row wraps; no control disappears off the right edge |

## Previous card — R207 (the automation epoch continues — the mask run-until campaign) — the OVERALL-TEST style

Per the standing directive: the master self-test + one overall pass. R207 couples the R197 one-shot spectrum-mask verdict to the R206 run-until policy (`Core/Automation/MaskRunCampaign`, mirror **13/13** in `tools/mirrors/`, first run): the policy DELEGATES to the R206 engine (never copied), and the campaign adds the production diagnostic — the RECURRING FIRST-FAIL FREQUENCY (ties resolve to the lowest) and the WORST RUN (the most failing bins, the earliest on a tie). Input consistency is refused loudly (a passing run carrying a first-fail, a failing run without one, a zero/negative fail count). UI: the mask panel's **Run until** row — each campaign run is one FRESH acquisition (the demo source draws a new noise seed per run — a production line samples fresh units; a loaded file is static and its verdicts repeat, stated); a mask edit stops the campaign. +8 checks.

| # | Action | Expected |
|---|--------|----------|
| 1 | Close the exe → clean bin/obj → **Rebuild** → **Run self-test…** | `Failed: 0` → "green **2376/0**" (8 new mask-campaign checks) |
| 2 | **FFT Analyzer** → **Demo signal** → mask `enable`, keep `900, 1100, nan, -20` (the 1 kHz pocket FAILS on the demo tone) → **Run until = Until N total fails** · N 3 · max 10 → **Campaign ▶** | the campaign loops ~3 fresh acquisitions (each with a slightly different noise floor) and stops: `run 3 · 0 pass · 3 fail · … · worst run … · first-fail recurs @ ~1 kHz (3 of 3 fails) — goal met: 3 failing runs.` |
| 3 | Edit the mask to a passing one (`0, 500, nan, -20` — below the demo band) → **Run until = Until 3 consecutive passes** → Campaign ▶ | stops at run 3 with the pass streak; the diagnostics stay silent (no fails) |
| 4 | While a longer campaign loops (max runs 20) → click **Stop ■** (or edit the mask text) | the loop stops between runs: `… — stopped by the operator.` (or the edit-stop); the R197 per-spectra stats line kept counting every acquisition |

## Previous card — R206 (the automation epoch opens — the run-until campaign) — the OVERALL-TEST style

Per the standing directive: the master self-test + one overall pass. R206 opens the automation epoch with the production-line RUN-UNTIL policy (`Core/Automation/RunUntil`, mirror **16/16** in `tools/mirrors/` before any C#): the SoundCheck "run until pass" face. The engine is PURE POLICY — it judges verdicts, it never owns an acquisition (the R197 honesty rule answered). Four modes, every parameter meaningful everywhere: PassCount / FailCount (total N) and ConsecutivePass / ConsecutiveFail (N in a row, reset by the opposite verdict), with the hard budget MaxRuns in every mode — the GOAL beats the BUDGET when both complete on the same run, and a verdict after the stop is refused (a late verdict would corrupt a finished campaign's stats). +8 checks.

| # | Action | Expected |
|---|--------|----------|
| 1 | Close the exe → clean bin/obj → **Rebuild** → **Run self-test…** | `Failed: 0` → "green **2368/0**" (8 new run-until checks) |
| 2 | **View** → **Test Sequences…** → the preloaded sine-check example → **Run until = Single run** → **Run ▶** | the classic one-shot path unchanged — one run, PASS |
| 3 | **Run until = Stop on the first FAIL** · max runs 10 → **Run ▶** | the button turns **Stop ■** · the campaign loops (the example passes every time — stop it with **Stop ■** after 2-3 runs) · status `run N · N pass · 0 fail · streak N pass · running — stopped by the operator.` |
| 4 | Edit the example's assert to fail (`limit: 1.0`) → **Run until = Until 2 consecutive passes** · N 2 · max runs 10 → Run | stops at once: `run 1 · 0 pass · 1 fail · streak 1 fail · stopped — goal met: 2 consecutive…`? no — the FAIL breaks the pass streak → the campaign runs to the budget: `budget reached: 10 runs — the goal unmet (best streak 0 of 2).` · restore the example after |

## Previous card — R205 (the B9 continuation — the PSK/APSK families) — the OVERALL-TEST style

Per the standing directive: the master self-test + one overall pass. R205 extends the modulation analyzer with the PSK and APSK families beside the R200 square-QAM engine (`Core/Signals/PskApskMath`, mirror **19/19** in `tools/mirrors/` before any C#): the same quality contract — unit average power, EVM rms referenced to 1.0, MER against the received power, Gray-label reference-aided BER, nearest-point decisions. M-PSK (2..32): the unit circle with a FULL cyclic Gray. APSK (16 = 4+12, 32 = 4+12+16): the DVB-S2-style rings, the ratio γ exact under the unit-power scaling, per-ring Gray labels with ONE seam on the 12-rings (stated — a 12-cycle is impossible in the 4-bit hypercube; the DVB bit table is a later epoch). THE ROUND'S OWN CATCH: five PIN bugs were caught by the mirror before any C# existed (float equality, a float-fragile tie construction — the ideal points carry 1-ulp trig residues —, a diagonal-not-adjacent flip, a wrong MER algebra, a hand-XOR slip); the engine never changed once. +14 checks.

| # | Action | Expected |
|---|--------|----------|
| 1 | Close the exe → clean bin/obj → **Rebuild** → **Run self-test…** | `Failed: 0` → "green **2360/0**" (14 new PSK/APSK checks) |
| 2 | **View** → **Modulation Analyzer…** → the **PSK / APSK (R205)** row → scheme = **QPSK (4)** · SNR 20 → **Compute PSK/APSK** | the four-point constellation with Gaussian clouds · `QPSK — EVM ≈ 9-10 % (≈ −20.3 dB) · MER ≈ 20 dB · BER 0 / 4000 bits` |
| 3 | scheme = **32-PSK** → Compute · then **16-APSK** (γ1 3.0) · then **32-APSK** (γ1 2.4 · γ2 3.2) | 32-PSK: the dense circle, EVM ≈ 10 %, BER > 0 at 20 dB (the 32-point circle is fragile) · 16-APSK: two rings (4 + 12) · 32-APSK: three rings (4 + 12 + 16) |
| 4 | After a PSK/APSK compute → **Save CSV…** | the CSV's `decided_label` column carries the PSK/APSK labels (the `_labels` fix — the QAM-label fallback no longer lies) |

## Previous card — R204 (the B6 tail's last piece — Rub & Buzz, the fault detector) — the OVERALL-TEST style

Per the standing directive: the master self-test + one overall pass. R204 closes the B6 electroacoustics tail with the production-line FAULT DETECTOR (`Core/Audio/RubAndBuzz`, mirror **20/20** in `tools/mirrors/` before any C#): the stepped sine (the R201 coherent lock-in, extended to the 24th harmonic), the metric = the HIGH-ORDER harmonic distortion — sqrt(Σ Hk², k ≥ 7)/H1 in dB. The demo DUTs: the BUZZ = a loose part (y = x + 10x⁷ — sin⁷ carries exactly H1/H3/H5/H7, the closed-form anchor), the CLEAN = the R201 healthy cubic (an honest zero), the RUB = deterministic LCG noise gated above 0.5 V (the coil scrape at high excursion). The steps whose 7th harmonic sits above the 24 kHz Nyquist read — (an honest absence). +15 checks.

| # | Action | Expected |
|---|--------|----------|
| 1 | Close the exe → clean bin/obj → **Rebuild** → **Run self-test…** | `Failed: 0` → "green **2346/0**" (15 new R&B checks) |
| 2 | **View** → **Audio Analyzer…** → scroll the tool stack to **RUB & BUZZ (R204)** → DUT = **Buzz — loose part** → **Run R&B** | the high-harmonic curve ≈ **−35.5 dB flat** to 3.4 kHz then stops · status `worst −35.5 dB re H1 @ 100 Hz · 19/21 drawn · the steps past 3.4 kHz read — (7·f above the 24 kHz Nyquist — an honest absence)` |
| 3 | DUT = **Clean woofer** → Run R&B | the honest zero: the curve at the lock-in floor (≈ −290 dB, below any real reading) · `worst … dB` far below −200 |
| 4 | DUT = **Rub — coil scrape** → Run R&B | a broadband high-harmonic floor ≈ **−48 dB** (the gated noise) — visibly different shape from the buzz's flat H7 line |

## Previous card — R203 (the B6 tail, part 2 — Thiele/Small + the honest-calibration convention) — the OVERALL-TEST style

Per the standing directive: the master self-test + one overall pass. R203 closes B6's tail with the free-air THIELE/SMALL identification (`Core/Signals/ThieleSmallMath`, mirror_r203 **20/20** before any C#): fs = argmax |Z|, Rmax, the sqrt(Re·Rmax) crossings f1/f2 (log-f interpolated), Qms = sqrt(r0)·fs/(f2−f1), Qes = Qms/(r0−1), Qts = Qms·Qes/(Qms+Qes). THE ROUND'S OWN CATCH: the resonance is written so the k=0 grid sample IS exact — at nu = 1 the x term IS the D denominator term, so |Z(fs)| = Re + Re·Qms/Qes BIT-FOR-BIT (the first mirror draft's hand-estimate of the low-frequency limit was also off by 10× — the pin moved only after the two independent float paths agreed). HONEST SCOPE: Re is a measurement input (a DC reading); Le = 0 (the classical method's domain); Vas needs a SECOND measurement (added mass / test box) — a stated later epoch, never a faked constant; the demo drivers are computed models per the R196 convention. +13 checks.

| # | Action | Expected |
|---|--------|----------|
| 1 | Close the exe → clean bin/obj → **Rebuild** → **Run self-test…** | `Failed: 0` → "green **2331/0**" (13 new T/S checks) |
| 2 | **View** → **Impedance / LCR Analyzer…** → the **THIELE-SMALL (R203)** panel → driver = **Classic midwoofer** → **Identify T/S** | `fs 47.300 Hz · Rmax 40.181 Ω · f1 30.678 Hz · f2 72.928 Hz` · `Qms 2.8500 · Qes 0.5200 · Qts 0.4398` + the honest-scope line (Vas = a second measurement) |
| 3 | driver = **Subwoofer** → Identify T/S | `fs 28.000 Hz … Qms 4.5000 · Qes 0.3800 · Qts 0.3504` |
| 4 | The window as a whole: the |Z|/phase charts and the impedance table still fit (the window grew 720 → 800 for the panel — nothing shrinks) | charts readable, table rows visible, the T/S readout wraps on two lines |

## Previous card — R202 (the B6 electroacoustics tail — STI + the honest-scope cut) — the OVERALL-TEST style

Per the standing directive: the master self-test + one overall pass. R202 opens B6's tail with the SPEECH TRANSMISSION INDEX — the classical IEC 60268-16 modulation method (`Core/Audio/SpeechIntelligibility`, mirror_r202 **13/13** before any C#): the MTF (7 octave bands × 14 modulation frequencies) in, snr_eff = 10·log10(m/(1−m)) per (band, mod), ti = (snr+15)/30 clipped to [0,1], the band index = the mean of 14, STI = the mean of 7. THE ROUND'S OWN HONESTY CATCH: the first draft carried band-level and masking-floor parameters that were validated-but-UNUSED (a no-op parameter is a lie) — cut from BOTH twins before any C# shipped; the masking model is a stated later epoch. +8 checks.

| # | Action | Expected |
|---|--------|----------|
| 1 | Close the exe → clean bin/obj → **Rebuild** → **Run self-test…** | `Failed: 0` → "green **2318/0**" (8 new STI checks) |
| 2 | **View** → **Audio Analyzer…** → the **SPEECH INTELLIGIBILITY (R202)** panel → channel = **Perfect channel** → **Compute STI** | `STI 1.000 — excellent   band indices (125 .. 8 kHz):   1 1 1 1 1 1 1   (perfect channel (m = 0.99) @ 7 bands × 14 mod freqs — …)` |
| 3 | channel = **Uniform SNR +6 dB** → Compute · then **0 dB** · then **−9 dB** | `STI 0.700 — good` (m = 0.7993; ti = (6+15)/30) · `STI 0.500 — fair` · `STI 0.200 — bad` — the ±15 dB dynamic range visible live |
| 4 | channel = **Dead channel** · then **One broken band (4 kHz dead)** | `STI 0.000 — bad` (clipped, never negative) · `STI 0.857 — excellent   band indices … 1 1 1 1 1 0.000 1` (the 4 kHz band dead, six of seven carry the speech) |

## Previous card — R201 (the B5 completion — the stepped-distortion campaign) — the OVERALL-TEST style

Per the standing directive: the master self-test + one overall pass. R201 closes B5's missing half — the STEPPED-SINE CAMPAIGN (THD vs frequency and vs level, the REW/ARTA suite): `Core/Audio/SteppedDistortion` (mirror_r201 **12/12** before any C# — the coherent LOCK-IN measurement, exact Fourier sums, no window, no FFT drift), the demo DUT (a memoryless cubic + a one-pole lowpass — both closed-form anchored), and the **DISTORTION SWEEP (R201)** panel in the Audio Analyzer with the campaign chart. +10 checks.

| # | Action | Expected |
|---|--------|----------|
| 1 | Close the exe → clean bin/obj → **Rebuild** → **Run self-test…** | `Failed: 0` → "green **2310/0**" (10 new campaign checks) |
| 2 | **View** → **Audio Analyzer — octave bands · A/C/Z…** → the **DISTORTION SWEEP (R201)** panel → campaign = **THD vs frequency** → **Run sweep** | The status reads `41 log steps · 100 Hz .. 20 kHz @ 1.0 V — 100 Hz → 0.5500 % · 1414 Hz → 0.4538 % · 5318 Hz → 0.3011 % · 20 kHz → — (no harmonic in band — every harmonic sits above the Nyquist rate, an honest absence)`; the chart's X axis reads in HERTZ (100, 1 k, 10 k — the LogDecade relabel) with Y "THD (%)"; the curve FALLS with frequency (the one-pole eats the harmonics) and the 20 kHz point is honestly ABSENT from the curve; wheel-zoom sticks, double-click fits |
| 3 | campaign = **THD vs level** → **Run sweep** | `10 steps @ 1 kHz · 0.1 V → 0.0241 % · 0.5 V → 0.1611 % · 1.0 V → 0.4922 %   (H2 ∝ A², H3 ∝ A³ — the memoryless laws; the demo DUT: y = x + 0.005x² + 0.02x³ through a one-pole 5 kHz)` — the curve rises superlinearly (the cubic wins); X "Level (V)" plain |
| 4 | **Save CSV…** | `Saved 41 rows → <path>` (or 10 in level mode) — the header `freq_hz,level_v,dc_v,h1_v,h2_v,h3_v,harmonics_measured,thd_percent`, the 20 kHz row reads `nan` in thd_percent, BOM, spreadsheet-clean |

## Previous card — R200 (the scan's B9 — the modulation analyzer) — the OVERALL-TEST style

Per ENF's directive (this round forward): the master self-test + ONE overall pass carry the verification; the deep per-section debugging comes later, separately. R200 delivers the scan's last big Tier-B domain — DIGITAL MODULATION ANALYSIS: `Core/Signals/ModulationMath` (mirror_r200 **17/17** before any C#, and the mirror caught three of its author's own pin errors first), the constellation scatter mode on the chart facade (the verified-API set: BasePointMarker.Fill/Stroke/StrokeThickness, IPointMarker.Width/Height — exact-word matches), and the new **Modulation** instrument (catalog 28): EVM/MER/BER (reference-aided, never blind — NaN without the known pattern), the CCDF power tail, the I/Q constellation, and the per-symbol error magnitude. +10 checks.

| # | Action | Expected |
|---|--------|----------|
| 1 | Close the exe → clean bin/obj → **Rebuild** → **Run self-test…** | `Failed: 0` → "green **2300/0**" (10 new modulation checks + the catalogue pin now 28) |
| 2 | **View** → **Modulation — EVM · MER · BER · CCDF…** → **Compute** (QPSK · 2000 symbols · SNR 20) | `EVM 13.748 % (-17.24 dB)   MER 17.31 dB   BER 0 / 4000 bits (none seen)   ·   2000 symbols @ SNR 20 dB (sigma 0.1)` — the constellation: an orange Gaussian cloud on each of the four cyan ideal points; the CCDF curve drops fast (P(>3 dB) = 0 at this SNR); the error-magnitude chart is noise around 0.14 |
| 3 | **order:** = **16-QAM** · **SNR dB:** = `25` → **Compute** · then **64-QAM** · `30` → **Compute** | 16-QAM: `EVM 7.731 % (-22.24 dB)   MER 22.32 dB   BER 0 / 8000 bits (none seen)` — 16 clouds on the ±1/±3 grid; CCDF(3 dB) ≈ 1.25 % (the higher order, the fatter tail). 64-QAM: `EVM 4.347 % (-27.24 dB)   MER 27.12 dB   BER 0 / 12000 bits (none seen)` — CCDF(3 dB) ≈ 5.9 %. Wheel-zoom the constellation into one ideal point; double-click fits |
| 4 | **Save CSV…** | `Saved 2000 rows → <path>` — the header `symbol_index,i,q,reference_label,decided_label`, BOM, spreadsheet-clean |

## Previous card — R199 (the chart epoch, wave 2 — every remaining chart)

Prereq: the R198 card green. Wave 2 finishes the epoch: EVERY remaining chart in the app gets titled axes + the mirror-pinned SI ticks, and every line chart that lived on `AutoRange="Always"` gets zoom-that-sticks + the scope's ZoomToolbar. Wired: the FFT Analyzer's spectrum (Hz/dB — its range management stays the window's own) and waveform (sticky) · the Measurement Suite's wave + trend (the trend's Y axis follows the metric: Period (s) / Frequency (Hz) / Duty) · Dashboard (honest "Sample/Level" — its channels are index-spaced) · PowerProfiler (s/A) · MixedSignal (s/V) · ArbWaveEditor + SignalLab previews (s/amplitude) · the heatmap facade gained `SetAxisTicks` (Scalogram, Eye/Jitter, Spectrogram, and the scope's own spectrogram panel). Pure wiring — no new engine checks (suite stays 2290).

| # | Action | Expected |
|---|--------|----------|
| 1 | Close the exe → clean bin/obj → **Rebuild** → **Run self-test…** | `Failed: 0` → "green **2290/0**" (unchanged — wiring only) |
| 2 | **FFT Analyzer** → **Demo signal** → **Analyze** | The window OPENS cleanly (R199a fixed the open-time null-reference: the waveform chart is ctor-made, its wiring now sits after its creation); the SPECTRUM chart: X titled "Frequency (Hz)" with SI ticks (`5 k`, `10 k`, `15 k`, `20 k`), Y "Level (dB)"; the WAVEFORM chart below: X "Time (s)" (`1 m`, `2 m`…), Y "Amplitude"; wheel-zoom on the WAVEFORM now sticks (double-click fits) |
| 3 | **Measurement Suite** → **Capture (demo)** | The charts are TALL now (R199a: the wave row was a fixed 150 px — it takes 2 shares of the window with a 200 px floor; the trend 170 px); wave: "Time (s)"/"Voltage (V)" SI ticks + the toolbar top-right; **Metric:** = `period` → the trend's Y axis retitles to "Period (s)" with SI ticks (`1 m`, `1.333 m`); `frequency` → "Frequency (Hz)"; `duty` → "Duty (fraction)"; both charts carry the toolbar and sticky zoom |
| 4 | **Dashboard** / **Power Profiler** / **Mixed Signal** | Dashboard: "Sample"/"Level" (the honest index axes); PowerProfiler: "Time (s)"/"Current (A)"; MixedSignal: "Time (s)"/"Voltage (V)" — all SI-ticked, toolbar top-right, zoom sticks |
| 5 | **Scalogram** → **Demo chirp** → **Analyze** · **Eye & Jitter** → **Build** · **Spectrogram** | The heatmaps' ticks read in SI now (time `5 m` s, frequency `5 k` Hz; the Scalogram's Y stays plain — it is scale ROWS); titles unchanged (they were already honest) |

## Previous card — R198 (the chart epoch, wave 1 — units on every axis + zoom that sticks)

Prereq: none. ENF's joint-round verdict on the scan-harvest windows: the charts were barely controllable, the axes carried NO units, near-zero values printed a bare "0", and the FRA/impedance X axes showed the raw log10 decades ("2..4"). Wave 1 fixes the four line-chart analysis windows at the root: `Core/Units/EngineeringFormat` (mirror_r198.py 34/34 before any C# — SI prefixes p..T, honest exponent fallback beyond, trimmed decimals), the Charting `EngineeringLabelProvider` (Si / Plain / **LogDecade** — the tick raises 10^log10(f) then formats in SI, so the Bode X axis reads **100 Hz .. 10 kHz** with zero data change), titled axes, `AutoStickyZoom` (the XAML default `AutoRange="Always"` fought every wheel zoom — the zoom sprang back; now the first user input owns the view, double-click fits again), and the scope's ZoomToolbar overlaid on every chart. Wave 2 (Scalogram heatmap, Eye/Jitter, the trend, Dashboard, remaining windows) follows.

| # | Action | Expected |
|---|--------|----------|
| 1 | Close the exe → clean bin/obj → **Rebuild** → menu **Tools** → **Run self-test…** | `Failed: 0` → reply "green **2290/0**" (8 new checks — the engineering formatter) |
| 2 | **View** → **Filter Designer — windowed FIR · RBJ biquads…** → **Compute response** | The X axis is TITLED "Frequency (Hz)" with SI ticks (`0`, `5 k`, `10 k`, `15 k`, `20 k`); the Y axis "Magnitude (dB)" plain ticks; **mouse-wheel zoom now STICKS** (zoom into the cutoff — it stays), **double-click = fit again**; the scope's navigation toolbar sits top-right (pan ◀ ▶, zoom − ＋, **fit**); narrow the window — the design row WRAPS to a second line instead of clipping |
| 3 | Zoom deep into the −6 dB corner (wheel) → drag with the left button (rubber band) → press **fit** | The rubber band zooms a box; fit restores the full sweep; nothing springs back mid-gesture |
| 4 | **View** → **Correlation — cross-corr · coherence · cepstrum…** → **Compute** (all three views) | Cross-correlation: X "Lag (samples)" plain, Y "Correlation (normalized)"; Coherence: X "Frequency (Hz)" SI ticks (`5 k`, `10 k`…), Y "Coherence"; Cepstrum: X "Quefrency (samples)". The toolbar rides the chart; wheel zoom sticks; every Compute refits |
| 5 | **View** → **FRA / Bode — gain · phase…** → **Run sweep** | BOTH X axes now read in HERTZ — `100`, `1 k`, `10 k` under the title "Frequency (Hz)" (the LogDecade relabel) — NOT the old bare `2..4` decades (supersedes the R191 card's step-3 wording); Y "Gain (dB)" / "Phase (deg)"; zoom sticks; toolbars on both charts |
| 6 | **View** → **Impedance — \|Z\| · phase · LCR…** → **Run sweep** | Same: X reads `100`, `1 k`, `10 k` Hz; Y "\|Z\| (dBΩ)" / "Phase (deg)"; the resonance dip stays findable under zoom (supersedes the R196 card's log10 wording) |

## Previous card — R197 (batch 7 — Tier B: the spectrum mask + the room-acoustics metrics)

Prereq: none — everything is demo-driven. Batch 7: B3 the spectrum mask on the analyzer (the R119 semantics one domain over — frequency segments, dB bounds, the R194 sigma-quality run stats) + B6 the Schroeder room-acoustics metrics (RT60/EDT/D/C50/D/C80 off impulse responses). 7 new engine checks; mirror_r197.py ran 7/7 before any C# existed (two in-round lessons: the judged-count arithmetic and the truncated-exponential last-sample cliff that fakes a −35 dB crossing).

| # | Action | Expected |
|---|--------|----------|
| 1 | Close the exe → clean bin/obj → **Rebuild** → menu **Tools** → **Run self-test…** | `Failed: 0` → reply "green **2282/0**" (7 new checks — 3 mask + 4 acoustics) |
| 2 | **View** menu → **FFT Analyzer — spectrum…** → **Demo signal** → **Analyze** → the **SPECTRUM MASK** panel (default segments `900, 1100, nan, -20`) → tick **enable** | the verdict previews IMMEDIATELY off the last spectrum (no re-acquisition): `FAIL — 270 in-mask bins · 3 fail · first @ 999 · 32,496 outside (not judged)` — the 1 kHz tone's peak group pierces the −20 dB ceiling; the stats line stays `no spectra judged yet` (a preview NEVER counts) → press **Analyze** again → the stats read `spectra: 1 judged · 1 fail · rate 100.0 % · sigma 0.0 % · 3-sigma upper 100.0 %` — the campaign counts acquisitions, not UI interactions |
| 3 | Segments → `0, 500, nan, -20` | the preview flips instantly to `PASS — 683 in-mask bins · 0 fail · 32,086 outside (not judged)` — the tone now sits OUTSIDE the segment (counted, never judged) — and the stats restart: `no spectra judged yet` → **Analyze** → `spectra: 1 judged · 0 fail · rate 0.0 % · sigma 0.0 % · 3-sigma upper 100.0 % (the rule of three — zero seen, no more than this)` |
| 4 | Segments → `0, 1000, nan, -20`, then a second line `900, 2000, nan, -20` | the finished two-line mask reads `INVALID — Mask segments must not overlap: segment 1 starts before segment 0 ends (touching is allowed).` (the intermediate keystrokes flash their own parse refusals) — nothing crashes, and **Analyze** is a no-op for the mask (the invalid mask is skipped, the analysis itself still runs) |
| 5 | **View** menu → **Audio Analyzer — octave bands · A/C/Z…** → the **ROOM ACOUSTICS (R197)** panel → **impulse response:** = **Exponential decay τ = 50 ms** → **Compute acoustics** | `RT60 (T30) 0.3454 s · EDT 0.3454 s · D50 86.47 % · C50 8.05 dB · D80 95.92 % · C80 13.72 dB   (exponential τ = 50 ms @ 48 kS/s — an unreached fitting range reads —, an honest absence)` — the closed-form anchors: RT60 = 3·ln(10)·τ, D50 = 1−e⁻² |
| 6 | **impulse response:** = **Delta at 2.1 ms (direct only)** → **Compute acoustics** | `RT60 (T30) 5.21 µs · EDT 0.0125 s · D50 100 % · C50 ∞ dB · D80 100 % · C80 ∞ dB   (delta at 2.1 ms @ 48 kS/s — an unreached fitting range reads —, an honest absence)` — all energy is the direct sound: D = 100 %, C = ∞ (zero late energy, an honest infinity); the T30/EDT ride the single-sample cliff (µs-scale, never a hidden "0 s") |
| 7 | **impulse response:** = **Flat box — 100 samples** → **Compute acoustics** | `RT60 (T30) — · EDT 0.0113 s · D50 100 % · C50 ∞ dB · D80 100 % · C80 ∞ dB   (flat box, 100 samples @ 48 kS/s — an unreached fitting range reads —, an honest absence)` — the curve bottoms at −20 dB, so T30 is the HONEST ABSENCE (—, it never reaches −35 dB); EDT = 6·90/fs = 11.25 ms exactly |

## Previous card — R196 (batch 6 — Tier B: impedance/LCR + the Morlet scalogram + the I²C/SPI builders)

Prereq: none — everything is demo-driven. Batch 6: B2 the impedance/LCR view (computed R/L/C models — a real measurement needs a real reference resistor, stated), B4 the Morlet scalogram (the CWT view beside the STFT), B7 the I²C/SPI packet builders (the PatternOut loop the scan asked for; the round trips are pinned in the self-tests). 14 new engine checks; mirror_r196.py ran 16/16 before any C# existed.

| # | Action | Expected |
|---|--------|----------|
| 1 | Close the exe → clean bin/obj → **Rebuild** → menu **Tools** → **Run self-test…** | `Failed: 0` → reply "green **2275/0**" (14 new checks — 4 impedance + 5 CWT + 5 packets) |
| 2 | **View** menu → **Impedance — \|Z\| · phase · LCR…** → **Run sweep** (DUT = Series RLC) | 41 rows, 100 Hz .. 20 kHz log; the status line reads `41 log steps · 100 Hz .. 20 kHz · the series RLC (10 Ω · 1 mH · 1 µF) — resonance f0 = 1/(2π√(LC)) = 5032.921 Hz, \|Z\|min = exactly R = 10 Ω`; row 0 reads `100 · 1590.9525 · -89.6400 · 10 · -1590.9211 · 1.0006 µF`; row 30 (the dip, f = 5318.296) reads `\|Z\| 10.5915 · 19.2385°`; the \|Z\| chart dips to a minimum then rises, the phase chart swings −90° → +90° |
| 3 | **DUT:** = **Resistor 100 Ω** → **Run sweep** | Every row `\|Z\| 100 · 0.0000° · R 100 · X 0 · —`; both charts flat lines (a resistor has no frequency) |
| 4 | **DUT:** = **Inductor 1 mH**, then **Capacitor 1 µF** | The L: phase exactly `+90.0000°` at EVERY row, \|Z\| rising 20 dB/decade; the C: phase exactly `−90.0000°`, \|Z\| falling — the pure reactances |
| 5 | **Save CSV…** | 41 rows + the header `freq_hz,z_mag_ohm,phase_deg,r_ohm,x_ohm,ls_h,cs_f` (UTF-8 BOM, spreadsheet-clean) |
| 6 | **View** menu → **Scalogram — Morlet CWT…** → **Demo chirp** → **Analyze** | The measure line reads `scales 24 = 6 octaves · a = 4·2^(m/voices)  \|  map 212.9 Hz (row 0, coarsest a=215.27) .. 11459.2 Hz (row 23, finest a=4)  \|  duration 0.341 s …`; the heatmap's bright ridge sweeps UP the rows (≈row 5 at the start = 500 Hz → ≈row 21 at the end = 8 kHz) — the chirp's time-frequency law |
| 7 | **octaves:** = `9` → **Analyze** | `Analysis failed: The octaves must sit between 1 and 8.` — nothing crashes; restore `6` |
| 8 | **View** menu → **Pattern Out — 16-lane digital output…** → the I²C row (default `A0 12 34`) → **Frame as I²C** | The status reads `loaded the I2C framing of 'A0 12 34' (590 words, SCL = D0 · SDA = D1, ACK slots driven low — decode it back with the Logic Analyzer)`; the lane preview shows D0/D1 (SCL square waves, SDA the data) |
| 9 | **Frame as SPI** (default `DE AD`) | `loaded the SPI framing of 'DE AD' (360 words, SCLK = D0 · MOSI = D1 · CS = D2, mode 0 — decode it back with the Logic Analyzer)` — D2 drops low for the frame, exactly CS |
| 10 | I²C box = `A0 ZZ` → **Frame as I²C** | `'ZZ' is not a hex byte (00..FF).` — nothing crashes |

## Previous card — R195 (batch 5 — the Tier-B depth trio: distortion suite + jitter split + rainflow)

Prereq: none — everything is demo-driven. Batch 5 opens the scan's Tier B: B5 the audio distortion suite (THD+N/SINAD, SFDR, twin-tone IMD — riding the R194 preset row), B1 the spectral jitter decomposition (RJ/PJ — riding the Eye & Jitter TIE), B8 the rainflow fatigue count (the four-point extraction, ASTM E1049 family). 10 new engine checks (4 distortion + 3 jitter + 3 rainflow); mirror_r195.py ran 12/12 before any C# existed — and caught a real algorithm bug in its own rainflow twin (the middle-pair deletion) before any C# was written.

| # | Action | Expected |
|---|--------|----------|
| 1 | Close the exe → clean bin/obj → **Rebuild** → menu **Tools** → **Run self-test…** | `Failed: 0` → reply "green **2261/0**" (10 new checks — 4 distortion + 3 jitter + 3 rainflow) |
| 2 | **View** menu → **FFT Analyzer — spectrum…** → **Demo signal** → **Analyze** → **Preset:** = **"THD+N / SINAD"** → **Run** | `THD+N   5.6403 % · -25.0 dB · SINAD +25.0 dB · f0 1.0k (every non-fundamental bin above DC is the noise+distortion)` — the demo's raw FFT bins (N=65,536, Hann; ±0.1 dB if the native engine is ticked) |
| 3 | **Preset:** = **"SFDR — spur-free range"** → **Run** | `SFDR   25.4 dB · carrier 1.0k · spur 3.0k` — the largest non-fundamental bin is the demo's own 3 kHz tone |
| 4 | **Preset:** = **"IMD — twin-tone"** → **Run** | `IMD   f1 1.0k · f2 3.0k · 3 in-band products · IMD 1.9962 % · -34.0 dB` — HONEST NOTE: the demo is not an IMD stimulus; its 2 kHz tone sits exactly at f2−f1, so the reading demonstrates the arithmetic (drive a real two-tone capture for a meaningful IMD) |
| 5 | **Preset:** = **"SNR — signal vs floor"** → **Run** | The R194 line still reads `SNR   signal +83.7 dB · floor -17.7 dB · SNR +101.4 dB` — the three new presets changed nothing beneath (the same re/im, the same row) |
| 6 | **View** menu → **Eye & Jitter — NRZ eye · TIE…** → **Build** | The stats block gains a FOURTH line: `jitter split   RJ x ns      PJ y ns @ z kHz      TJ rms w ns  (the spectral split; DDJ rides unseparated - needs pattern context)` — RJ/PJ/TJ in ns, the PJ spur's frequency named; a lone-tone TIE would read RJ ≈ 0 |
| 7 | In **jitter %**, type `0` → **Build** | The split line's RJ drops toward 0 (the demo's jitter IS the random part) and TJ ≈ PJ-dominated… or stays honest — whatever the PRBS's actual split is, the line always satisfies TJ = √(RJ²+PJ²) |
| 8 | **View** menu → **Measurement Suite — histograms · thresholds · logging…** → **Capture (demo)** | The new **Rainflow (R195)** panel (bottom) reads: `cycles   19 full + 2 half = 20 equivalent · max range 1 · 41 reversals` then `top ranges   1 @ mean 0.5 (×1) · …` (the five largest — all the trapezoid's full-height cycles) then the scope note `the count only — no S-N curve, no damage integral (bring your own Basquin/Miner math).` |
| 9 | In **Samples**, type `1184` → **Capture (demo)** | 1184 = 21 exact periods → `cycles   21 full + 1 half = 21.5 equivalent · 44 reversals` — ONE half fewer than step 8: the capture ends in phase with its start, so the residue loses a half (the count follows the capture, cycle for cycle) |

## Previous card — R194 (batch 4 of the scan harvest — the spectrum presets + the mask library)

Prereq: none — everything is demo-driven. Batch 4 of ENF's directive: A9 the one-keystroke spectral presets (IP3 / SNR / the −3 dB width) + A10 the parametric mask library with the sigma-quality run statistics. 8 new engine checks (4 presets + 4 mask); mirror_r194.py ran 9/9 before any C# existed, and the mask tests ride the REAL R119 WaveformMask engine.

| # | Action | Expected |
|---|--------|----------|
| 1 | Close the exe → clean bin/obj → **Rebuild** → menu **Tools** → **Run self-test…** | `Failed: 0` → reply "green **2251/0**" (8 new checks — 4 spectrum presets + 4 mask library) |
| 2 | **View** menu → **FFT Analyzer — spectrum…** → **Demo signal** → **Analyze** → in MEASUREMENTS, **Preset:** = **"IP3 — two-tone"** → **Run** | `Refused — IP3 needs the IM3 products inside the measurement band (2f1-f2 or 2f2-f1 lands outside).` — the demo's two strongest tones (1 kHz + 3 kHz) sit too far apart for a 2f1−f2 product; the refusal is the honest answer, nothing crashes |
| 3 | **Preset:** = **"SNR — signal vs floor"** → **Run** | `SNR   signal +83.7 dB · floor -17.7 dB · SNR +101.4 dB` — the demo's raw FFT bins (N=65,536, Hann; ±0.1 dB if the native engine is ticked) |
| 4 | **Preset:** = **"−3 dB width — occupied band"** → **Run** | `-3 dB   width 1.5 Hz · center 1.0k` — the Hann main lobe around the 1 kHz tone: 2 bins × 0.732 Hz, center 1.000 kHz |
| 5 | **View** menu → **Oscilloscope — analog CH1..CH4…** → CH1: Shape **Sine**, Frequency `1000`, Amplitude `0.8` → mode **Triggered** → s/div slider → `1 ms/div` → **Run** | The live triggered sine (windows start at the rising zero crossing — the phase the library's references assume) |
| 6 | **WAVEFORM MASK** panel → **Library:** = **sine** (freq `1000` · cycles `3` · amp `0.8` · tol `5` · segments `16` — the defaults) → **Build** | The segments box fills with 48 rows `start, end, min, max` — row 1 `0, 62.5u, -0.04, 0.346…`, row 5 `250u, 312.5u, 0.699…, 0.84` (the TRUE analytic peak + the 5% tolerance, never a sampled miss); the status line reads `48 segment(s) … waiting for the next triggered window`; **enable** ticks itself and the envelope overlay draws on the chart |
| 7 | Watch a few triggered windows | The status flips green `PASS — N in-mask samples` (the demo IS the reference sine); the run-stats line below it reads `run: N windows · 0 fail · rate 0.000 % · sigma 0.000 % · 3-sigma upper … % (the rule of three — zero seen, no more than this)` |
| 8 | CH1 Amplitude → `0.9` → watch a few windows | The status flips red `FAIL — … of … samples out of mask`; the run-stats line now counts them: `run: N windows · M fail · rate … % · sigma … % · 3-sigma upper … %` (the binomial sigma quality — the Keysight-style metric, growing honest with N) |
| 9 | Amplitude back to `0.8` → **Library:** = **square** → **Build** → CH1 Shape **Square** | The segments box now holds only the LEVEL zones (`100u, 400u, 0.72, 0.88`-style rows — the ±10% pockets, 6 rows for 3 cycles) and the status appends `· the edge gaps are never judged (samples there are counted, not failed).`; the square demo PASSES — its edges live in the gaps, exactly the industry's edge exclusion |
| 10 | **Library:** = **sine** → **cycles:** = `0` → **Build** | `INVALID — The mask needs at least one cycle.` — nothing crashes, the previous segments stay |
| 11 | **tol:** = `-1` → **Build** | `INVALID — The mask tolerance must not be negative.` |

## Previous card — R193 (batch 3 of the scan harvest — filter design + WAV + correlation)

Prereq: none — everything is demo-driven. Batch 3 of ENF's directive: A6 user FIR/IIR filter design + A7 the WAV container + A8 correlation/coherence/cepstrum. 15 new engine checks (6 filter + 5 correlation + 4 WAV); mirror_r193.py ran 14/14 before any C# existed.

| # | Action | Expected |
|---|--------|----------|
| 1 | Close the exe → clean bin/obj → **Rebuild** → menu **Tools** → **Run self-test…** | `Failed: 0` → reply "green **2243/0**" (15 new checks) |
| 2 | **View** menu → **Filter Designer — windowed FIR · RBJ biquads…** → **Compute response** | The window opens with FIR low-pass · fs 48000 · cutoff 6000 · 101 taps · hamming preset; the |H| chart draws a low-pass shelf; the anchors line reads `taps 101 (sum 1)` · `DC 0 dB` · `fc -6.021 dB` · `Nyquist < -40 dB`; the formula line reads `MATH box: fir(CH1, 6000, 101, 2)` |
| 3 | **design:** = **IIR biquad low-pass** → cutoff `1000` → Q `0.7071` → **Compute response** | The biquad shelf: the anchors read the b0..a2 coefficients and `fc -3.010 dB` (the Butterworth corner); the formula line reads `MATH box: bq(CH1, 0, 1000, 0.7071)` |
| 4 | **design:** = **FIR high-pass** → **Compute response** | `DC -inf dB` · the Nyquist at full gain (the spectral inversion); the formula reads `firhp(CH1, ...)` |
| 5 | **cutoff:** = `30000` (≥ fs/2) → **Compute response** | `Design failed: The cutoff must sit strictly between 0 and the Nyquist rate (half the sample rate).` — nothing crashes |
| 6 | **Oscilloscope** → run a demo → **Export…** → file type **WAV float32, normalized** → save | The status line reads `Exported N channel(s) → ....wav (WAV, normalized to the largest |V|)`; the file opens in any audio player (48 kHz, N channels, full scale = the capture's largest |V|) |
| 7 | **View** menu → **Correlation — cross-corr · coherence · cepstrum…** → **Compute** | The echo pair's cross-correlation; the stats line reads `peak quefrency`-era text per the view — for cross-correlation on the DEFAULT echo pair a broad peak around lag 0 |
| 8 | **source pair:** = **Delayed copy — lag 17** → **Compute** | The correlation function peaks at `lag 17` with `value 1` (POSITIVE = b lags a — the MeasurementMath convention) |
| 9 | **view:** = **Cepstrum** → **source pair:** back to **Echo pair** → **Compute** | `peak quefrency 40` — the echo's quefrency, the cepstrum's classic use |
| 10 | **view:** = **Coherence** → **source pair:** = **Tone 1875 Hz + 1% noise** → **Compute** | Coherence ≈ 1 at 1875 Hz, low elsewhere; the stats line names the mean over 257 bins |
| 11 | **Save CSV…** (either window) | The CSV carries the computed curve (the response sweep or the correlation/coherence/cepstrum table) and opens clean in a spreadsheet (UTF-8 BOM) |

## Previous card — R192 (batch 2 of the scan harvest — CAN FD + the DMM face + the disk logger)

Prereq: none — everything is demo-driven. Batch 2 of ENF's directive: A3 CAN FD from lanes + A4 the always-on DMM + A5 the CSV logger. 17 new engine checks (8 CAN FD + 5 DMM + 4 logger); mirror_r192.py ran 17/17 before any C# existed, and the CRC-17 arithmetic carries the CANalyzer-verified anchor (ID 0x5AA, 8×0xFF, BRS on → CRC17 0x6BD over 98 stuffed bits + the count field).

| # | Action | Expected |
|---|--------|----------|
| 1 | Close the exe → clean bin/obj → **Rebuild** → menu **Tools** → **Run self-test…** | `Failed: 0` → reply "green **2228/0**" (17 new checks — 8 CAN FD + 5 DMM + 4 logger) |
| 2 | **View** menu → **Logic Analyzer — 16 lanes…** → **Source:** = **"CAN FD demo (BRS 125k→500k, 12 bytes, D0)"** → **Capture** | The capture lands and the decoder combo flips to **"CAN FD"** on its own; the options panel shows **arb:** `125000` + **data:** `500000` (the two-rate panel — the serial baud box stays collapsed); the lane strip shows the frame visibly CHANGE DENSITY at the BRS hop (8-sample arb bits → 2-sample data bits) |
| 3 | Press **Decode** | EXACTLY one row: `CAN FD 0x123 std · 12 data bytes (00 00 00 00 FF FF FF FF 55 AA 00 FF) · BRS 125k→500k · ESI error-active · stuff 14 · CRC17 OK · ACK` — and an amber `CANFD` band on D0 spanning the frame (SOF to the last EOF bit) |
| 4 | Options panel, **data:** = `fast` → **Decode** | `Decode: CAN FD option 'databitrate' must be a positive whole number, got 'fast'.` — nothing crashes |
| 5 | Options panel, **arb:** = `500000`, **data:** = `125000` → **Decode** | `Decode: CAN FD data bit rate 125000 must be at least the arbitration bit rate 500000.` |
| 6 | Restore `125000`/`500000` → **Source:** = **"CAN demo (frame 0x123, 8 bytes, D0)"** → **Capture** → **Decode** | The FD decoder refuses the CLASSIC frame honestly: `CAN FD decoder: the FDF bit is dominant - a classic CAN frame, decode it with the CAN decoder` (an ERR band, no invented row) |
| 7 | Close the Logic Analyzer → **View** menu → **Oscilloscope — 4CH…** → run the demo sine (CH1) → move the A/B cursors over a few cycles | The **DMM + LOGGER** panel (below STATISTICS): the channel combo defaults **CH1**, the gate line names the A/B span, and the meter reads Vdc `2.5000` · Vac `0.7071` · Vrms `2.5981` · Vpp ≈ `2.0000` · f ≈ the demo frequency · edges + rate (the true AC RMS — never the sine-assumption Vpp/(2√2)) |
| 8 | **channel:** = a channel with no window (or collapse the gate to nothing) | The meter reads `—` honestly (no window in the gate = no invented reading) |
| 9 | DMM panel: pick a log path with **...** → **cap MB:** `10` → **Start** | The button flips to **Stop**, the status line counts up `logging — N rows, X KiB in <path>` at one row per second |
| 10 | Wait ~5 s → **Stop** | The status reads `stopped — N rows in 1 file (<path>)`; the CSV on disk opens clean in a spreadsheet: header `timestamp_utc,vdc,vac,vrms,vpp,freq,edges` + one row per second, every timestamp UTC `...Z` (UTF-8 BOM) |
| 11 | **Start** again → close the Oscilloscope window with the logger RUNNING | Nothing hangs; the file on disk ends cleanly on a row boundary (the per-row flush — a logger never loses its tail) |

## Previous card — R191 (batch 1 of the scan harvest — FRA/Bode + the measurement trend)

Prereq: none — both windows are demo-driven. ENF's batching directive: the Tier-A harvest lands in multi-item batches, each followed by this joint manual test. Batch 1 = the #1 gap (FRA/Bode) + the trend (A2 narrowed: the histograms were already R168's). 13 new engine checks; mirror_r191.py ran 12/12 before any C# existed.

| # | Action | Expected |
|---|--------|----------|
| 1 | Close the exe → clean bin/obj → **Rebuild** → menu **Tools** → **Run self-test…** | `Failed: 0` → reply "green **2211/0**" (13 new checks — 7 FRA + 6 trend) |
| 2 | **View** menu → **FRA / Bode — gain · phase…** | The window opens: **DUT:** combo = "RC low-pass (fc = 1 kHz)", **Run sweep** + **Save CSV…**, the two empty charts "Gain (dB) vs log10(f)" / "Phase (deg) vs log10(f)", the Bode table area reading "no sweep yet", the hint line names build R191 |
| 3 | Press **Run sweep** | The Bode table fills with EXACTLY: `100 Hz −0.043 / −5.621` · `200 Hz −0.170 / −11.131` · `500 Hz −0.969 / −26.117` · `1 kHz −3.010 / −44.105` · `2 kHz −6.988 / −61.644` · `5 kHz −14.141 / −74.214` · `10 kHz −20.007 / −75.337` (gain dB / phase deg — the honest golden is the digital one-pole's z-response; the textbook analog corner −3.01/−45 sits within 0.001 dB / 1° of the 1 kHz row). Gain chart: flat then −20 dB/decade; phase chart: 0° rolling toward −90°; both x-axes run 2..4 (log10 of 100 Hz..10 kHz) |
| 4 | **DUT:** = **Attenuator ×0.5** → **Run sweep** | Every row reads `−6.021 dB / 0.000°`; both charts are flat lines |
| 5 | **DUT:** = **Gain ×2** → **Run sweep** | Every row reads `+6.021 dB / 0.000°` |
| 6 | **DUT:** = **Inverter ×−2.5** → **Run sweep** | Every row reads `+7.959 dB` and a phase of exactly `±180.000°` (the boundary angle — either sign is the same angle; the wrap convention is (−180, +180]) |
| 7 | **DUT:** back to **RC low-pass** → **Run sweep** → **Save CSV…** | The CSV carries the header `freq_hz,gain_db,phase_deg` + 7 data rows and opens clean in a spreadsheet (UTF-8 BOM) |
| 8 | **View** menu → **Measurement Suite — histograms · thresholds · logging…** → **Capture (demo)** | The R168 demo as before: the trapezoid train, 19 complete cycles — plus the new **"Measurement trend (R191)"** panel under the histograms |
| 9 | Trend panel, **Metric:** = `period` | The trend chart alternates TWO levels (the 48/64-sample periods); the stats line reads `period · 19 cycles · min 0.001 · max 0.001333 · mean 0.001158 · σ 0.000166` — no "skipped" (every cycle carries a period; the skip/holes path is engine-pinned headless) |
| 10 | **Metric:** = `frequency` | Two levels again — the reciprocals: `min 750 · max 1000` |
| 11 | **Metric:** = `duty` | Two plateau levels `0.791667 / 0.84375` — the duty differs between the short and long cycles (38/48 vs 54/64 samples above mid) |
| 12 | **Save trend CSV…** | The CSV carries the header `cycle_index,period` + 19 rows (the original cycle indices 0..18 with their values); spreadsheet-clean (BOM) |

## Previous card — R190 (the small debt ledger, closed — the filter channel + the mask panel and its log ride the session)

Prereq: the Oscilloscope window. Three debts from the R187 scan's ledger, all closed: the filter preset picks its channel, the mask panel persists in sessions, and the mask event log rides the session (10 new engine checks; the live feed stays in-memory by design — CSV export unchanged).

| # | Action | Expected |
|---|--------|----------|
| 1 | Close the exe → clean bin/obj → **Rebuild** → menu **Tools** → **Run self-test…** | `Failed: 0` → reply "green **2198/0**" (10 new checks — the session-config round-trip of the mask event log) |
| 2 | In the **MATH & STATS** panel, **Filter:** row → channel combo = **"CH2"**, preset = **"Low-pass"**, parameter = `1000` → press **"Preset →"** | The math box reads `lp(CH2, 1000)` — the channel follows the combo (the R185 hardcoded CH1 is gone) |
| 3 | **WAVEFORM MASK** panel → tick **"enable"**, in the segments box type `0, 800u, -0.1, 0.1`, tick **"Log event"** → run until a FAIL lands | The feed under **"Save log CSV…"** shows a `FAIL n/m out first @ … s, … V → log` row — the mask cannot hold the default amplitude |
| 4 | Press **"Save session…"** → save anywhere | The status line confirms the session saved |
| 5 | Untick **"enable"**, press **"Clear"** (the log empties) → press **"Open session…"** → pick the file from step 4 | The panel returns EXACTLY: **"enable"** back on, the segments text, the channel, the action ticks — and the FAIL row is back in the feed (the log rode the session) |
| 6 | Check the **Filter:** row | The channel combo still reads **"CH2"** and the preset **"Low-pass"** — the composer state rode the session too |
| 7 | Press **"Save log CSV…"** | The CSV still exports (the share-out path is unchanged by the session persistence) |

## Previous card — R189 (the decoder exotic tail, wave 2 — DMX512 + JTAG)

Prereq: the Logic Analyzer window. The decoder family is now 15; two new demo sources. The engines are machine-verified headless (14 new checks; the mirror ran 18/18 before any C# existed, and caught its own fixture lessons on the way: the enter edge shifts no bit, the exit edge shifts the last one).

| # | Action | Expected |
|---|--------|----------|
| 1 | Close the exe → clean bin/obj → **Rebuild** → menu **Tools** → **Run self-test…** | `Failed: 0` → reply "green **2188/0**" (14 new checks — the DMX512 + JTAG engines) |
| 2 | Workbench → **Logic Analyzer** → Source = **"DMX512 demo (SC + 8-slot chase, D0)"** → **Capture** | The decoder pre-selects **DMX512** and the **"baud:"** box reads `250000`; lane D0 shows the ~100 µs break, the short MAB, then the 8N2 bytes |
| 3 | Press **Decode** | 9 rows: `SC 0x00 · 8 slots`, then `slot 1 = 255` and `slot 2 = 0` … `slot 8 = 0` — the chase pixel; the frame's band on the lane carries the same frame text |
| 4 | In the **"baud:"** box type `abc` → **Decode** | The hint line refuses loudly: "Decode: The baud rate must be a positive number." |
| 5 | Set **"baud:"** back to `250000` → **Decode** | The 9 rows decode again — the refusal cost nothing |
| 6 | Source = **"JTAG demo (IR 0x02, then a 32-bit DR, TCK D0)"** → **Capture** | The decoder pre-selects **JTAG**; lanes D0..D3 carry TCK/TMS/TDI/TDO at a 125 kHz clock |
| 7 | Press **Decode** | 3 rows: `resynced after 5 clock(s) of unknown state`, `IR shift: 8 bits, TDI 0x02 · TDO 0xFF`, `DR shift: 32 bits, TDI 0xFFFFFFFF · TDO 0x149511C3` — the IDCODE instruction reading the arm-marker device ID; the TMS lane is annotated `IR 0x02` and `DR 0xFFFFFFFF` |

## Previous card — R188 (the decoder exotic tail, wave 1 — PS/2 + NEC-IR)

Prereq: the Logic Analyzer window. Two new decoders (the family is now 13), two new demo sources. The engines are machine-verified headless (15 new checks; the mirror caught a real design bug before any C# existed: a NEC repeat's space merges with the idle on a real line).

| # | Action | Expected |
|---|--------|----------|
| 1 | Close the exe → clean bin/obj → **Rebuild** → menu **Tools** → **Run self-test…** | `Failed: 0` → reply "green **2174/0**" (15 new checks — the PS/2 + NEC-IR engines) |
| 2 | Workbench → **Logic Analyzer** → Source = **"PS/2 demo ('ENF' make codes, CLK D0 · DAT D1)"** → **Capture** | The decoder pre-selects **PS/2**; lanes D0/D1 show the 10 kHz clock and the data stream |
| 3 | Press **Decode** | 3 rows: `0x24 · 36`, `0x31 · 49`, `0x21 · 33` — the 'E' 'N' 'F' make codes of scancode set 2, odd parity true (no flags) |
| 4 | Source = **"NEC-IR demo (button + repeats + extended, D0)"** → **Capture** | The decoder pre-selects **NEC-IR**; lane D0 shows the 9 ms leaders and the pulse-distance bits |
| 5 | Press **Decode** | 4 rows: `addr 0x04 · cmd 0x08`, `repeat`, `repeat`, `addr 0xFF · cmd 0x09 · inverse mismatch (extended address?)` — the last one flags the extended address honestly |
| 6 | In the **"tolerance %:"** box type `abc` → **Decode** | The hint line refuses loudly: "Decode: The tolerance must be a percent in (0, 50]." |
| 7 | Set **"tolerance %:"** back to `25` → **Decode** | The 4 rows decode again — the refusal cost nothing |

## Previous card — R186 (the mask actions — on FAIL it can stop, save and log)

Prereq: the Workbench. The mask verdict engine is R119/R123's; R186 wires the RESPONSE: three opt-in on-fail actions (Stop run / Save capture / Log event) + an in-app event log (CSV-exportable). The engines are machine-verified headless (12 new checks).

| # | Action | Expected |
|---|--------|----------|
| 1 | Close the exe → clean bin/obj → **Rebuild** → menu **Tools** → **Run self-test…** | `Failed: 0` → reply "green **2159/0**" (12 new checks — the mask actions) |
| 2 | Open the **Oscilloscope** → channel CH1: Shape "Sine", frequency `1000000`, amplitude `1` → mode "Rolling (free run)" → click **Run** | The live sine trace; the **Run** button now reads "Stop" |
| 3 | Open the **WAVEFORM MASK — pass/fail (E3.1)** panel → tick **"enable"** → set the segments text to `-1, 1, -4.0, 4.0` | The mask status line reads "PASS — N in-mask samples" in green (the ±1 V sine fits the ±4 V pocket) |
| 4 | In the new **On fail:** row tick all three: **"Stop run"**, **"Save capture"**, **"Log event"** | Nothing fires — the current window still PASSes; the feed below still reads "no mask events yet" |
| 5 | Edit the segments text to `-1, 1, -0.001, 0.001` | Within a moment, all three at once: (a) the status line reads "FAIL — N of N in-mask samples OUT" in red; (b) the run STOPS BY ITSELF and the **Run** button reads "Run" again; (c) the hint line reads "Mask FAIL — the run stopped (the on-fail action).  Capture: …\mask-fails\maskfail-….enfcap"; (d) the feed shows ONE new line ending in "→ stop, save, log → maskfail-….enfcap" |
| 6 | Open the folder named in the hint (`%APPDATA%\ENF\OcsFFT\mask-fails`) | A `maskfail-….enfcap` file is there (the failing window's raw samples — reopen it later with "Open .enfcap…" if you like) |
| 7 | Click **"Save log CSV…"** → save the file → open it in a text editor | The header row `index,timestamp_utc,fail_count,judged,first_failure_s,first_failure_v,actions,saved_file` and one data row whose actions column reads `stop+save+log` and whose last column is the `maskfail-….enfcap` file name |
| 8 | Click **"Clear"** | The feed reads "no mask events yet" again; the CSV you saved in step 7 is untouched on disk |
| 9 | Untick **"Stop run"** and **"Save capture"** (leave **"Log event"** ticked) → click **Run** (the impossible mask from step 5 is still active) | The run KEEPS RUNNING this time, and the feed gains EXACTLY ONE new line ending in "→ log" — a continuous FAIL does not re-fire (the anti-spam edge) |
| 10 | While it still runs, edit the segments back to `-1, 1, -4.0, 4.0`, wait for the green PASS, then edit back to `-1, 1, -0.001, 0.001` | A SECOND new feed line appears — the PASS reset the edge, so the next FAIL is a new episode |

## Previous card — R185 (the DSP filters, wired — the formula language + the presets)

Prereq: the Workbench. R100 built the filter kernels; R185 makes them REACHABLE: they are now callable inside the math formula (`lp(CH1, 1000)`, nested `lp(hp(CH1, 100), 5000)`, envelopes `envmax/envmin`), plus a preset row that composes the text for you. The expansion engine is machine-verified headless (10 new checks).

| # | Action | Expected |
|---|--------|----------|
| 1 | Close the exe → clean bin/obj → **Rebuild** → menu **Tools** → **Run self-test…** | `Failed: 0` → reply "green **2147/0**" (10 new checks — the filter formula language) |
| 2 | Open the **Oscilloscope** → channel CH1: Shape "Sine", frequency `5000`, amplitude `1` → click **Single** | The sine trace on CH1 |
| 3 | Find the **MATH** panel → in the new **Filter:** row select **"Low-pass"**, parameter box `500` → click **Preset →** | The formula box fills with `lp(CH1, 500)`; math line 5 draws a MUCH smaller sine (~10× attenuation: a 5 kHz sine through a 500 Hz one-pole) — the filter visibly bites |
| 4 | Filter: **"High-pass"**, parameter `500` → **Preset →** | Formula `hp(CH1, 500)`; line 5 is now ~FULL SIZE (5 kHz passes a 500 Hz high-pass almost untouched) |
| 5 | Filter: **"Moving avg"**, parameter `16` → **Preset →** | Formula `movavg(CH1, 16)`; line 5 hugs the sine (a light smoothing on a pure sine) |
| 6 | Filter: **"Envelope max"**, parameter `32` → **Preset →** | Formula `envmax(CH1, 32)`; line 5 rides the TOP of the sine like a ceiling; **"Envelope min"** mirrors it as a floor |
| 7 | In the formula box, hand-edit the text to `lp(hp(CH1, 100), 5000)` → click **Apply** | The nested cascade evaluates (innermost first) — no error, a valid trace |
| 8 | Hand-edit to `lp(CH9, 100)` → **Apply** | The honest refusal in the status line: "'CH9' is not a loaded channel" |
| 9 | Hand-edit to `lp(CH1, 20000)` → **Apply** | The kernel's own refusal: the cutoff must stay below Nyquist (fs/2) |
| 10 | Hand-edit to `movavg(CH1, 2.5)` → **Apply** | The window refusal: a whole number >= 1 |

## Previous card — R183 (S8 — the Eye & Jitter analyzer: NRZ eye · TIE)

Prereq: the Workbench. The engines (PRBS demo generator, eye histogram, TIE clock fit) are machine-verified headless (8 new checks); this card verifies the window.

| # | Action | Expected |
|---|--------|----------|
| 1 | Close the exe → clean bin/obj → **Rebuild** → menu **Tools** → **Run self-test…** | `Failed: 0` → reply "green **2137/0**" (7 new checks — the eye/TIE engines) |
| 2 | Menu **View** → **Eye & Jitter — NRZ eye · TIE…** | The new analyzer window: Source **Demo PRBS**, Bit rate 1000000 Hz, Threshold 0, Jitter 2 %UI, Slew 4 %UI |
| 3 | Click **Build** | A classic NRZ eye renders as a heatmap: one unit interval on the X axis (0..1 µs), voltage on Y — the eye opens in the middle, crossings smear at both ends |
| 4 | Read the stats box under the chart | Three lines: eye height (~1.0 V) + eye width (~90 % UI) · TIE edges (~10,000) + TIE rms (~2 %UI ≈ 2 ns) + p-p · placed samples count |
| 5 | Change **Jitter (demo)** to `10` → **Build** | The eye's horizontal opening visibly SHRINKS (crossings smear more) and TIE rms grows to ~10 %UI; the height stays ~unchanged |
| 6 | Change **Jitter** back to `2`, **Slew (demo)** to `20` → **Build** | Now the eye's slanted edges get shallower — the HEIGHT shrinks (the ramps eat the vertical opening), the width barely changes |
| 7 | Set **Bit rate** to `2000000` (2 MHz) → **Build** | Still a clean eye (the demo regenerates at the new rate; the X axis now spans 0..0.5 µs) |
| 8 | **Source:** "Open .enfcap…" → **Open…** → pick any captured waveform → set its bit rate → **Build** | The eye/TIE build over the loaded capture (or an honest refusal message if the bit rate is implausible for the rate) |
| 9 | Set **Bit rate** to `0` → **Build** | The honest refusal: "Bit rate must be > 0." — nothing renders |

## Previous card — R182b (S7 — the video trigger, now watchable: the PAL demo source + the On-mode fix)

Prereq: the Workbench. The R182a card's gap ("nothing to see without hardware") is closed: channel shape **"PAL video (demo)"** generates an endless PAL-style composite field, and the Line-box bug (stayed grey after selecting "Line") is fixed.

| # | Action | Expected |
|---|--------|----------|
| 1 | Close the exe → clean bin/obj → **Rebuild** → menu **Tools** → **Run self-test…** | `Failed: 0` → reply "green **2130/0**" (4 new checks — the demo composite source, incl. the trigger-lock integration) |
| 2 | Open the **Oscilloscope** → channel CH1's **Shape** combo (currently "Sine") → select **"PAL video (demo)"** | The item appears at the bottom of the shape list, below "Device stream" |
| 3 | Set the sample-rate combo (top deck, currently "2.5 MS/s") to **"25 MS/s"** | — |
| 4 | Trigger **Type:** "Video" → **On:** "All lines" → click **Run** | The waveform shows a repeating composite field: sync tips down to -0.3 V, colour bursts, banded brightness ramps — and the trigger LOCKS at line rate (the trace is stable, not rolling) |
| 5 | Stop → **On:** "Line" | **The Line box turns white/enabled** (the R182b fix — it used to stay grey) — type `5` |
| 6 | Click **Run** again | The trace re-locks on the 5th line of each field period (a visibly different anchor point than All-lines) |
| 7 | **On:** "Line", **Line:** `0` → **Single** | No run; the hint bar shows a parse error naming "video line" |
| 8 | **Standard:** "NTSC", **Line:** `263` → **Single** → then **Line:** `314` → **Single** | 263 accepted (waits for trigger); 314 refused with the same parse error |

## Previous card — R182 (S7 — the video trigger: PAL/NTSC line sync)

Prereq: the Workbench. The machine side (full synthetic PAL/NTSC fields with colour burst and ±2% jitter) is machine-verified headless (11 new checks); this card verifies the UI wiring and the honest refusals.

| # | Action | Expected |
|---|--------|----------|
| 1 | Close the exe → clean bin/obj → **Rebuild** → menu **Tools** → **Run self-test…** | `Failed: 0` → reply "green **2126/0**" (10 new checks — the video trigger) |
| 2 | Open the **Oscilloscope** → find the trigger **Type** combo (second row of the trigger deck, currently showing "Edge") → click it | A 12th entry **"Video"** at the bottom of the list, below "A→N×B (events)" |
| 3 | Select **"Video"** | A new options row appears: **Standard:** [PAL], **On:** [All lines], a **Line** number box (greyed out), **Slice:** [-0.18] V. The Level/Edge/Coupling controls of the Edge family are hidden |
| 4 | In **On:** select **"Line"** | The **Line** box becomes enabled (white); type `5` |
| 5 | Set **Line** to `0` → click **Single** | The run does NOT start; the hint bar shows a parse error naming "video line" |
| 6 | Set **Standard:** to **NTSC**, **Line** to `263` → click **Single** | No parse error (263 = the NTSC maximum) — it starts and waits for a trigger |
| 7 | Set **Line** to `314` (still NTSC) → click **Single** | The honest refusal again (the NTSC maximum is 263) |
| 8 | With any video setting, run on a NON-video source (the sine/square demo) | The trigger honestly WAITS — it never fires on a non-video waveform (no false locks) |
| 9 | (If you have a composite-video source or a generator that makes one) **Standard:** PAL, **On:** All lines, **Slice:** -0.18 → Run | Locks at line rate; **On:** Line with 5 → only the 5th line of each field |

## Previous card — R181 (the free-SKU polish — multi-monitor finished + the keyboard map)

Prereq: the Workbench, ideally a second monitor (items 2-4 degrade gracefully without one). The Tier-1 queue's closing round.

| # | Action | Expected |
|---|--------|----------|
| 1 | Close the exe → clean bin/obj → **Rebuild** → Tools → Run self-test… | `Failed: 0` → reply "green **2116/0**" (10 new checks — the multi-monitor containment math) |
| 2 | Oscilloscope → detach the waveform (⤢ top-left of the chart) → move/resize the floating window (to the second monitor if present) → close the app → reopen | The waveform window comes back FLOATING at the same place/size (`scope/waveform` in layout.json); dock it back (✕) → close + reopen → it stays docked |
| 3 | With the waveform floating, switch the display mode to **Persistence** | The waveform REDOCKS automatically (hint: "Persistence mode uses the main window — the waveform docked back") — never a blanked floating window |
| 4 | Logic Analyzer → Capture → detach the lanes (⤢) → move the floating window → close + reopen the app | The lane window comes back floating at the same place (`la/lanes`); decoding/jumping still work while it floats |
| 5 | LA: click an empty area of the window (no box focused) → press **Space**, then **D** after a capture, then **F** | Space = Capture, D = Decode, F = focuses the pattern search (Enter cycles the matches) — each announced in the hint bar |
| 6 | LA: click into the **baud box**, type `115 200` (with spaces) | The Space keys TYPE SPACES — no capture fires (the text-entry guard: a focused box owns its keys); click away, then Space captures |
| 7 | Console → press **F1** (or Help → Keyboard map…) | The keyboard map window — every shortcut the app ships, grouped per surface |

## Previous card — R180 (the micro-closures — LA session · trigger coupling · layout persistence)

Prereq: the Workbench. Three honest gaps from the R176 scan closed in one round; the engines are machine-verified headless (24 new checks), the card verifies the UI flow.

| # | Action | Expected |
|---|--------|----------|
| 1 | Close the exe → clean bin/obj → **Rebuild** → Tools → Run self-test… | `Failed: 0` → reply "green **2106/0**" (24 new checks: 11 trigger-coupling — the four rules + one-engine stream/array + the refusals; 7 LA session — round trip, layout bytes, checksum/magic/count refusals; 6 dock layout — round trip + lenience + save refusals) |
| 2 | Logic Analyzer → Source **UART demo** → depth 10,000 → **Capture** → **Decode** → **Save session…** | Hint: "Session saved — … (10,000 samples, the capture + the decoder setup)" |
| 3 | **Clear** → the lanes empty → **Open session…** → pick the .enfla | The lanes, the per-lane stats AND the decoder setup come back (hint: "Session loaded — … the decoder setup restored. Decode runs on demand."); pressing **Decode** reproduces the same rows |
| 4 | Open the .enfla in a hex editor → flip one payload byte → **Open session…** | A loud "Cannot open the session: The .enfla session is corrupt: payload checksum mismatch — file is damaged" — nothing half-loaded |
| 5 | Oscilloscope → load a capture file (or Single) → Trigger **Edge**, Coupling **Noise rej**, band 0.05 → the trigger-aligned view | The alignment rides the armed-hysteresis edge (hair crossings near the level never fire); switch to **HF rej** width 2 — narrow glitches never move the alignment |
| 6 | Trigger **Edge**, Coupling **AC** → **Run** (live) | The honest refusal: "AC trigger coupling needs the whole capture's mean — file replay only" — the run does not start (a live stream cannot know the mean; the FILE path applies it) |
| 7 | FFT Analyzer → detach the waveform chart (⤢) → move/resize the floating window → close the app → reopen | The waveform window comes back FLOATING at the same place/size (layout.json); dock it back (✕) → close + reopen → it stays docked |

## Previous card — R179 (E4.7 the console tail — XMODEM C4 + expect-macros C3)

Prereq: the serial console (a COM port). The XMODEM engines and the macro layer are machine-verified headless (25 new checks); the card verifies the UI flow against a REAL counterpart — a null-modem pair to another PC running any terminal with XMODEM (Tera Term, ExtraPuTTY, minicom+sx…), or a bootloader/STM32 flasher that speaks XMODEM.

| # | Action | Expected |
|---|--------|----------|
| 1 | Close the exe → clean bin/obj → **Rebuild** → Tools → Run self-test… | `Failed: 0` → reply "green **2082/0**" (25 new checks: 15 XMODEM — the CRC maths, the packets, both state machines; 10 expect-macros — the substitution grammar, the capture flow, the text asserts) |
| 2 | Connect the console to the counterpart port → note the **XMODEM** group in the send panel | **Send file…** and **Receive file…** buttons sit after the checksum combo |
| 3 | On the counterpart start an XMODEM **receive** (CRC mode) → here press **Send file…** → pick a ~1 KB file | The terminal shows `— XMODEM send started: <name> —` then `— XMODEM done: N block(s), <len> bytes, CRC —`; the status text reads `XMODEM ✓ N block(s) · <len> B · CRC`; the counterpart's file is byte-identical (last block padded with 0x1A to 128 — classic XMODEM) |
| 4 | On the counterpart start an XMODEM **send** → here press **Receive file…** → pick a save path | `— XMODEM receive started… —` … `— XMODEM done —`; the saved file is byte-identical up to the 0x1A padding of the last block |
| 5 | Press **Send file…** → immediately press **✕** | Status `XMODEM ✕ cancelled` within a second (CAN CAN on the wire — cooperative, no freeze); the input/buttons re-enable |
| 6 | With NOTHING answering on the wire: **Send file…** → wait ~10 s | Status `XMODEM ✕ timeout` (the receiver never started — 10 attempts, C x3 then NAK x7) |
| 7 | A YAML sequence: `- expect: {contains: ENF, capture: idn}` → `- send: {text: SET:DEV {idn}}` → `- assert: {text: idn, contains: ENF}` → Run (console connected) | The expect row's detail reads `captured '…' as idn`; the send carries the substituted text; the text assert compares the captured value — pass |
| 8 | During any transfer: try the send input and the right-side command buttons | Both disabled (the transfer owns the wire); they re-enable when it ends |

## Previous card — R178 (E3.7 the Script Lab — C# automation over SCPI)

Prereq: the Workbench. The Script Lab drives the oscilloscope through the same SCPI engine the console speaks; scripts are C# 5 (the in-box compiler — no string interpolation, no ?. operator).

| # | Action | Expected |
|---|--------|----------|
| 1 | Close the exe → clean bin/obj → **Rebuild** → Tools → Run self-test… | `Failed: 0` → reply "green **2057/0**" (9 new checks: the skeleton, the error format, the blank script, the round trip, the USER-line compile errors, the runtime error, the cancellation, the sleep slicing, the engine integration — the seven REAL compiles add ~2-4 s to the run) |
| 2 | Workbench → **Script Lab — C# automation…** | The window opens with the example script loaded; the output pane says "Script Lab ready…"; the scope window appears behind it |
| 3 | Press **Run ▶** | Output: `hello from the script`, `identity: ENF,…`, `VDC(CH1) = <number or 9.91E+307>`, `done`; the status line reads `OK · x.x s`; the UI stays responsive throughout |
| 4 | Edit the script: change `app.Sleep(500);` to `app.Sleep(5000);` → **Run ▶** → press **Stop ■** while it sleeps | Status `cancelled`, `[cancelled]` in the output, the run ends within ~100 ms (the cooperative flag cancels at the next api call — no freeze, no abort) |
| 5 | Delete a semicolon (any line) → **Run ▶** | `[compile]` + the error list with YOUR line and column numbers (e.g. `line 6 col 1: CS1002: ; expected`); status `compile error` |
| 6 | Replace the script with `throw new System.Exception("boom");` → **Run ▶** | `[error] System.Exception: boom`; status `runtime error` |
| 7 | Press **Example** | The starter script reloads; **Open…/Save As…** round-trip a .cs file |

## Previous card — R177 (E4.7 decoder wave 2 — I²S + Manchester + SMBus)

Prereq: the Logic Analyzer window. Three new decoders (the decoder family is now 13), three new demo sources, and the I²C decode is UNCHANGED by the shared-engine refactor (the regression check pins it).

| # | Action | Expected |
|---|--------|----------|
| 1 | Close the exe → clean bin/obj → **Rebuild** → Tools → Run self-test… | `Failed: 0` → reply "green **2048/0**" (19 new checks: the I2S words/delay-both-ways/padding/partial/refusals, the Manchester round-trip/spans/Thomas inversion/runs/resync/refusals, the SMBus PEC goldens/vocabulary/Host-Notify+ARA/reserved names, the I2cBytes refactor regression, the wave-2 fuzz) |
| 2 | Workbench → Logic Analyzer → Source = **I²S demo (stereo words, SCK D0 · WS D1 · SD D2)** → depth 10,000 → **Capture** | The decoder pre-selects **I2S** (format I2S (Philips), word bits 16); lanes D0/D1/D2 show the clock/word-select/data streams |
| 3 | Press **Decode** | 4 rows: `L 0x1234 · 4660`, `R 0x5678 · 22136`, `L 0xABC · 2748`, `R 0xDEF · 3567` — the partial lead word is honestly absent |
| 4 | Format → **Left-justified** → **Decode** | Every word shifts one bit and the channels swap (`R 0x91A · 2330`, …) — the one-clock delay and the LJ polarity are both real |
| 5 | Source = **Manchester demo ('ENF' on D0, 100 kbit/s)** → Capture → **Decode** | 3 rows `0x45 'E'` / `0x4E 'N'` / `0x46 'F'` (kind byte — the UART row shape) |
| 6 | Convention → **G.E. Thomas** → **Decode** | `0xBA` / `0xB1` / `0xB9` — every byte complemented (the two conventions differ only by polarity) |
| 7 | Source = **SMBus demo (Write Byte + Read Word with PEC)** → Capture → **Decode** | 2 rows: `Write Byte 0x50 cmd 0x01 data 0x2A · PEC ok` and `Read Word 0x50 cmd 0x07 = 0x0242 (578) · PEC ok` (the PEC toggle is pre-checked by the demo) |
| 8 | Uncheck **verify PEC** → **Decode** | `Write Word 0x50 cmd 0x01 = 0x8B2A (35626)` — the trailing PEC byte stays DATA when PEC is off (never a guessed PEC) |
| 9 | Decoder → **I2C** on the same SMBus capture → **Decode** | The byte-level view (0x50 W · ACK, 0x01 · ACK, …) — unchanged by the R177 refactor (the one-truth rule: same bytes, two views) |

## Previous card — R175 (E4.7 the C-row closure — the send/expect wire steps)

Prereq: the Test Sequences window (workbench). The wire steps need a CONNECTED serial console; without one they Error honestly — that honesty is itself testable.

| # | Action | Expected |
|---|--------|----------|
| 1 | Close the exe → clean bin/obj → **Rebuild** → Tools → Run self-test… | `Failed: 0` → reply "green **2029/0**" (12 new checks: the payload composition incl. the CRC-16/MODBUS pin, the runner semantics, the no-wire honesty, stop-on-fail, the mixed document, the refusals) |
| 2 | Load the example → **Run ▶** (no console connected) | The known example still runs green (regression); the commented wire lines stay comments |
| 3 | Paste the two-line wire doc `steps:\n  - send: {text: "*IDN?"}\n  - expect: {contains: "ENF"}` → Run | Both rows **Error** with `no wire — connect the serial console first` (the honest no-wire, never a silent skip) |
| 4 | Connect the console (to a real or loopback device) → Run the same doc | send **Pass** (`sent '*IDN?\\n'`), expect waits up to 1000 ms: Pass (`got '…'`) or Fail (`timeout after 1000 ms waiting for 'ENF'`) — the app stays responsive while it waits |
| 5 | `send: {text: "*IDN?", checksum: crc16, terminator: crlf}` → Run | The detail shows the full frame `*IDN? 3F1E\\r\\n` (checksum over the text, hex after a space, THEN the terminator) |
| 6 | A bad doc: `send: {text: X, checksum: md5}` or `expect: {contains: Y, timeout_ms: 50}` → Run | `INVALID — …` at load time (never a silent misparse) |
| 6b | A QUOTED doc: `send: {text: "*IDN?"}` → Run | `INVALID — quoted scalars are not supported by the YAML subset…` (the quotes would ride the wire as content — refused loudly, R175c) |
| 7 | (With a device that answers) a mixed doc: acquire → measure → assert → send → expect → Run | The simulated ATE loop and the wire steps in ONE sequence, one results table |

## Previous card — R174 (E4.7 the F-row closure — average hold + marker-to-center)

Prereq: the FFT Analyzer window, a signal running (the demo sine), Analysis on. The two F-row remainders close the spectrum gap list: F1's marker-to-center and F2's explicit average.

| # | Action | Expected |
|---|--------|----------|
| 1 | Close the exe → clean bin/obj → **Rebuild** → Tools → Run self-test… | `Failed: 0` → reply "green **2017/0**" (5 new checks: the average-hold goldens) |
| 2 | Markers: **Peak** (places M1) → **→ center** | The chart pans so M1 sits at the CENTRE of the X axis, the zoom span kept, clamped to [0, fs/2]; the hint says "Centered on M1 (…)" |
| 3 | No markers at all → **→ center** | The hint "No marker to center - place one first (Peak / arrows)." (no crash, no pan) |
| 4 | Zoom in (mouse wheel), then **→ center** | The pan keeps the ZOOMED span (only the centre moves) |
| 5 | Hold combo → **Average hold (dB trace)** → let several analyses run on a varying signal | Chart line 3 shows the running per-bin mean (noise averages DOWN toward the floor, the carrier stays); after a block-length change the hint says "Average hold restarted - the block length changed" |
| 6 | Compare with **CISPR average detector** (two entries below) | Both work; they are DIFFERENT animals (the trace mean vs the one-pole EMC detector) - the combo order says it: the three holds together, then the two detectors |

## Previous card — R173 (E4.7 search-and-mark + the zone toggle — the adoption trilogy closes)

Prereq: the Oscilloscope window, idle. The search tool + the zone qualification live in the TRIGGER tab, under the Proof group. The proof signal (R172) doubles as the search fixture — the marks must land exactly where the pinned golden table says.

| # | Action | Expected |
|---|--------|----------|
| 1 | Close the exe → clean bin/obj → **Rebuild** → Tools → Run self-test… | `Failed: 0` → reply "green **2012/0**" (view-layer round — the count is unchanged) |
| 2 | **Proof: Load signal** → family **Edge**, level 5, Rising → **Search: Mark all** | 8 ▲ marks at exactly 11/60/89/170/200/220/240/260 ms (the R172 edge golden) + the status line "Search: 8 fire(s) of 'edge' marked on the shown window." |
| 3 | Family **Glitch**, ≤ 0.01 → Mark all | 8 ▲ marks (61/176/210/220/230/240/250/260 ms — the either-polarity golden) |
| 4 | Tick **zone-qualify**, Must enter, Zone 0 .. 0.03 s, 8 .. 12 V → Mark all (Edge @5) | **7 marks, 1 vetoed** — the runt fire at 170 ms has no ≥8 V sample in its 30 ms zone (the zone row enabled itself with the tick) |
| 5 | Zone condition → **Must stay out** (same zone) → Mark all | **1 mark, 7 vetoed** — only the runt fire's zone is untouched |
| 6 | **Clear marks** | The ▲ marks gone (the A/B cursors, if on, restored) |
| 7 | Zone 0.005 .. 0.001 (end before start) → Mark all | The guard message from the Core engine (no crash, no marks) |
| 8 | (Optional, needs a >4 M-sample .enfcap) open it → the decimated full view → Mark all | Refused with the honest hint (the decimated view is not searchable — Go-to-sample or the aligned view first) |
| 9 | Zone on + values → close the scope window → reopen | The zone check, condition and all four bounds restored |

## Previous card — R172 (E4.7 the trigger proof pack — the comparison data)

Prereq: the Oscilloscope window, idle (not running). The proof pack is the evaluation harness ENF asked for: a designed reference waveform whose every family's fire positions are KNOWN (mirror-computed, pinned in Core) - no hardware needed.

| # | Action | Expected |
|---|--------|----------|
| 1 | Close the exe → clean bin/obj → **Rebuild** → Tools → Run self-test… | `Failed: 0` → reply "green **2012/0**" (15 new runtime checks: the waveform spec, the 13 pinned family cases, the chunk-continuity) |
| 2 | TRIGGER tab → **Proof: Load signal** | The chart shows the 300 ms reference (1 kS/s): quiet start, a 31 ms pulse, a 1-sample glitch, the slow 20 ms rise/fall, the 6 ms runt at 6 V, a 24 ms quiet stretch, the 10/10/10/20 ms pulse train; the status line names the spec |
| 3 | **Proof: Run check** | `PROOF PASS — 13/13 families fired at exactly the pinned samples` (green) + the CURRENT family's fires marked ▲ on the chart + the family note in the status text |
| 4 | Family **Edge**, level 5, Rising → Run check | 8 ▲ marks (at 11/60/89/170/200/220/240/260 ms) |
| 5 | Family **Glitch**, ≤ 0.01 → Run check | 8 ▲ marks - including the LOW 10 ms half-pulses of the train (the R152 engine judges either polarity, documented) |
| 6 | Family **Timeout**, Idle ≥ 0.02 → Run check | 5 ▲ marks INSIDE the quiet stretches (at 31/81/109/160/196 ms) |
| 7 | Family **Rise time**, Lower 3 / Upper 8? — no: keep 3/7, Between 0..0.005 → Run check | 6 ▲ marks (the fast rise completes at 12, the instant glitch at 60, the four train rises at 200/220/240/260) |
| 8 | Family **Runt**, Lower = Upper (invalid) → Run check | The 13-case verdict still PASSes; the family note says `not marked: …` (the guard, no crash) |
| 9 | Any family → edit the trigger boxes → Run check again | The ▲ marks follow the new settings instantly (the same factory path as live acquisition) |

## Previous card — R171 (E4.7 the trigger catalog — the unified engine reaches the scope UI)

Prereq: the Oscilloscope window, CH1 = the default demo square (~1 kHz), mode **Triggered**. Every step: pick the family in the Trigger combo, set the boxes, press **Single** (one window) or **Run** (streaming), read the status line (it names the family + channel).

| # | Action | Expected |
|---|--------|----------|
| 1 | Close the exe → clean bin/obj → **Rebuild** → Tools → Run self-test… | `Failed: 0` → reply "green **1997/0**" (view-layer round — the count is unchanged) |
| 2 | Family **Edge**, level 0, Rising, Single | The classic path unchanged — one window centred on a rising edge (regression) |
| 3 | Family **Pulse width**, cond `in range`, 0.0002..0.0008, Single | The REWIRED family: fires on the 500 µs half-pulses (closing edge) — same behaviour as before the rewire |
| 4 | Family **Window** (enter/exit) and **Runt** (needs a runt-ish signal — use CH1 square + offset so peaks stay under the upper level) | Both still work; Runt now REQUIRES Lower < Upper strictly (a clear message refuses otherwise) |
| 5 | Family **Glitch**: Positive, ≤ 0.001 s, Single | NEW: fires at every high pulse's closing edge (each is 500 µs ≤ 1 ms) |
| 6 | Family **Timeout**: Idle ≥ 0.0004 s, Single | NEW: fires at the completion point of every quiet stretch (400 µs ≤ 500 µs gaps) |
| 7 | Family **Nth edge**: Rising, N = 2, Run | NEW: windows stream in at every 2nd rising edge — half the edge rate |
| 8 | Family **Rise time**: Lower 0.2 / Upper 0.8, Between 0..0.0005, Single | NEW: the square's instant rise (width 0) is inside the inclusive bounds → fires |
| 9 | Family **A→B (time)**: A = 0 Rising, B = 0 Falling, Window empty, Run | NEW: fires at every falling edge that follows a rising edge (the whole square period) |
| 10 | Family **A→N×B (events)**: N = 2, A Rising @0, B Falling @0, Run | NEW: every 2nd falling edge after an arm |
| 11 | On any unified family set **Holdoff** 0.02, Run | Windows arrive at most every 20 ms (suppressed events are lost, not queued) |
| 12 | Set Glitch + values → close the scope window → reopen it | The family and every box restored (the new trig.* settings keys) |

## Previous card — R170 (E4.7 the S1 completion — rise/fall-time + delay-by-events)

| # | Action | Expected |
|---|--------|----------|
| 1 | Close the exe → clean bin/obj → **Rebuild** → Tools → Run self-test… | `Failed: 0` → reply "green **1997/0**" (16 new checks: the rise/fall search goldens incl. the instant-jump width-0 pin and the gate-cut honesty, the complement, the stream fires at the COMPLETING samples, holdoff suppression + boundary, chunk-continuity, the risefall guards, the delay-by-events goldens: N=2, the re-arm reset, N=1 = edge-then-edge, holdoff, same-sample A+B, the guards) |
| 2 | (Core-only round — no new window; the two families extend the R152/R153 rule engine the scope trigger UI will adopt) | The self-test section "The S1 completion" runs between the pattern-output and power sections |

## Previous card — R169c (E4.7 the pattern output — the instant preview)

| # | Action | Expected |
|---|--------|----------|
| 1 | Close the exe → clean bin/obj → **Rebuild** → Tools → Run self-test… | `Failed: 0` → reply "green **1981/0**" (unchanged — R169a/b/c are view-layer) |
| 2 | View menu → **Pattern Out — 16-lane digital output…** | The window opens with SPACED rows and short labels (Hex words · Serial text · Word rate) — nothing cramped or overlapping; hover a label/box for its ToolTip |
| 3 | THE INSTANT PREVIEW: type `0001 0002 0004 0008` in the hex box → press **Enter** | The chart DRAWS the pattern IMMEDIATELY (one full pass, no Run needed): D0..D3 step 1→2→4→8; the status explains "bit k of each word = lane Dk" |
| 4 | Change the hex to `FFFF 0000` → **Enter** | The chart reacts instantly: all 16 lanes toggle together — every hex edit now has a visible answer |
| 5 | **Walking one 16** then **Counter 16** | Each quick fill previews instantly (the rotating single line; the 16-step count D0..D3) |
| 6 | Serial text `ENF` → **Enter** → **Run** | The UART wire previews on load, then streams; the status carries `100 k baud (10 samples/bit)` |
| 7 | Word rate `10` → **Enter** mid-run | The run restarts at the new pacing — one word per 100 ms, visibly slow; `100 ms per word · loop …` |
| 8 | Untick **Loop** → **Run** | One pass then the honest "pattern complete — N words emitted" — no crash |

## Previous card — R168 (E4.7 the measurement suite — thresholds · histograms · logging)

| # | Action | Expected |
|---|--------|----------|
| 1 | Close the exe → clean bin/obj → **Rebuild** → Tools → Run self-test… | `Failed: 0` → reply "green **1966/0**" (21 new checks: the threshold mapping + guards, the demo trapezoid goldens + the 48/64 period alternation, rise/fall = exactly 8 samples at 10/50/90, widths/duty 38/10/38⁄48, the absolute-threshold sensitivity pin, the two honest-NaN pins, the histogram hand case + flat + demo vertical + DeepMeasure horizontal, the log/alarms/CSV pins) |
| 2 | View menu → **Measurement Suite — histograms · thresholds · logging…** | The window opens: the waveform chart on top, the thresholds panel with Relative % / 10 / 50 / 90, the measurements panel all "—", the two empty histogram frames, the log row |
| 3 | Press **Capture (demo)** | The trapezoid train draws (10-sample ramps, high/low plateaus); **Rise = Fall = 166.667 µs** (exactly 8 samples @ 48 kHz), Width+ = 791.667 µs, Width− = 208.333 µs, Duty = 0.7917; levels read `0.1 / 0.5 / 0.9 V (relative to 0..1)` |
| 4 | The two histograms | Vertical: the mode bar highlighted at bin 31 (the 1.0 plateau), stats read mode/mean/σ/median; Horizontal: TWO bars apart (the 48/64-sample period jitter), the stats read `19 complete cycles · mean 1.16 ms · σ …` |
| 5 | Mode → **Absolute V**, Low/Mid/High = 0.4 / 0.5 / 0.6 → **Apply thresholds** | The measurements MOVE: Rise = Fall = 41.667 µs (exactly 2 samples) — the user's thresholds are the measurement engine, not a settings page; levels read `0.4 / 0.5 / 0.6 V (absolute)` |
| 6 | Limits — min: (empty), max: `0.00005` → **Log measurements** | The counters read `5 entries · 5 alarms` — every value exceeds 50 µs (the times are ~167–792 µs, duty 0.79), and the alarms feed lists all five out-of-limits lines |
| 7 | Clear the limit boxes, set min: `0.5`, max: (empty) → **Log measurements** | `10 entries · 9 alarms` — this batch: Duty 0.7917 ≥ 0.5 → OK, but the four time measurements (seconds, all ≪ 0.5) alarm — the limits apply per logged value, honestly across units |
| 8 | **Save CSV…** | The file opens in a spreadsheet with the header `index,time_s,label,value,min_limit,max_limit,verdict` — empty limit fields for unlimited, OK/ALARM verdicts |

## Previous card — R167 (E4.7 the mixed-signal view — one timebase)

| # | Action | Expected |
|---|--------|----------|
| 1 | Close the exe → clean bin/obj → **Rebuild** → Tools → Run self-test… | `Failed: 0` → reply "green **1945/0**" (12 new checks: the coherent demo + its i=0 golden, the comparator/cycle-counter derivation, the same-clock pin, the window math incl. clamping and the floor semantics, the capture guards, THE TIMEBASE CONTRACT) |
| 2 | View menu → **Mixed Signal — analog + digital, one timebase…** | The window opens: the analog chart above, the lane chart below, a shared zoom/scroll bar, "no capture yet" |
| 3 | Press **Capture (demo)** | Both charts fill from ONE capture: CH1 (777 Hz sine) + CH2 (its 2nd harmonic) on top, D0/D1 (their comparators) + D2/D3 (the cycle counter) below — the analog sign flip and the D0 edge land on the same sample |
| 4 | Press **Zoom +** twice, then drag the offset slider | BOTH charts move together — the same window re-slices for both domains; the readout shows the sample window and t0 |
| 5 | Zoom in far, then **Extents** | Back to the full capture on both charts |
| 6 | Set Samples to 100 and capture | The window math holds (count never 0); the charts show the tiny capture |

## Previous card — R166 (E4.7 capture → AWG one-click replay)

| # | Action | Expected |
|---|--------|----------|
| 1 | Close the exe → clean bin/obj → **Rebuild** → Tools → Run self-test… | `Failed: 0` → reply "green **1933/0**" (15 new checks: the parametric path + exact regeneration, the three honesty fall-throughs, the sample path + clone + describe golden, the inclusive 1M cap + the over-cap refusal, the four guards) |
| 2 | Signal Lab → record a Tones recipe (e.g. 100 Hz) → **Save capture** (.enfcap) → **Open capture** | The capture loads; the info line reads `source: recipe/tones` |
| 3 | Press **Play as AWG** | The capture replays as a LIVE stream; the status bar reads `playing the capture parametrically (the original recipe restored)` — the RECIPE was restored, not a table |
| 4 | Open a NON-recipe capture (e.g. a scope .enfcap) → **Play as AWG** | The status reads `playing the capture as the AWG table (N samples)` — the sample path; the trace matches the loaded capture exactly |
| 5 | Open a capture with more than 1,000,000 samples → **Play as AWG** | The honest refusal (the AWG table holds 1,000,000 — trim or decimate first, never silent) |

## Previous card — R165 (E4.7 dual-channel coherent output — one tick, both channels)

| # | Action | Expected |
|---|--------|----------|
| 1 | Close the exe → clean bin/obj → **Rebuild** → Tools → Run self-test… | `Failed: 0` → reply "green **1918/0**" (19 checks: the coherent pair — the fresh-twin pin, chunk continuity on both channels, the mutual-AM formula pins, the sum view, the track transform, the 90°-lead pin over 48,001 samples, Reset replay, the ctor guards, the CreatePair null-B contract, the recipe round-trip/back-compat/validate refusals) |
| 2 | Signal Lab → Tones (100 Hz / 0.8) → tick **Channel B (dual output)** → defaults (300 Hz / 0.5 / 0°) → Build/Preview | TWO traces: line 1 = A, line 2 = B; the status bar reads `… · dual: CH B` |
| 3 | Press **Copy CH1 to CH2** | B's fields become A's first tone (100 / 0.8 / 0) — two identical traces |
| 4 | Set **Track CH1 x** to 2.5 | B's authored frequency is overridden: the B trace runs at 250 Hz (A's first tone x 2.5); with a non-Tones recipe the honest validation message appears |
| 5 | Set **Mutual AM depth** to 0.5 | The B trace breathes with A's own samples (b × (1 + 0.5·a), pinned exactly) |
| 6 | Tick **Sum A+B (single output)** | Line 3 = the summed output; the status reads `… · summed` — and **Record now captures the SUM** (how a 2-ch AWG drives one load) |
| 7 | Press **Play** | Both traces stream together — one tick advances both channels; a fixed phase relationship holds to the last sample |
| 8 | Save the recipe, reload it | The channel-B fields and all four knobs survive (nested-recipe round-trip) |

## Previous card — R164 (E4.7 the serial dashboard — name=value frames onto the workbench charts)

| # | Action | Expected |
|---|--------|----------|
| 1 | Close the exe → clean bin/obj → **Rebuild** → Tools → Run self-test… | `Failed: 0` → reply "green **1899/0**" (19 new checks: the frame dashboard — parse/counters, chunk continuity, the terminator rules, the honest refusals incl. NaN/Infinity, the drop-oldest ring, the 7-channel cap, first-seen order, non-ASCII, Clear, the construction guards) |
| 2 | View menu → **Serial Dashboard — name=value frames…** | The window opens: the chart, an empty channel list, "no frames yet" |
| 3 | Connect (a loopback pair works), then send frames from the other side: `temp=23.5,hum=55` + newline, repeat with changing values | Two live chart lines grow; the channel list reads `line 1   temp = 23.5   (n samples)` / `line 2   hum = 55   (n samples)` in FIRST-SEEN order |
| 4 | Send a garbage line (`hello`) and a NaN line (`x=NaN`) | The chart is unaffected; the counter line shows frames/pairs skipped — nothing silently accepted |
| 5 | Send frames with more than 7 distinct names | Lines 1..7 chart; the 8th+ names list as `(no line)` and the "pairs refused (cap 7)" counter grows — the cap is honest |
| 6 | Press **Clear** | Channels, chart and every counter reset |

An ESP32 transmitter ships at `firmware/esp32-dashboard-demo` (Arduino, no sensor needed, 115200): send `d` (demo — temp/hum/pressure, step 3), `f` (flood — 9 names, step 5; press Clear first), `x` (bad lines — step 4), `s` (stop) from the SendPanel; its `#` lines are info lines (counted as skipped, never charted).

## Previous card — R163 (E4.7 PRBS + bandwidth noise + the harmonic editor)

| # | Action | Expected |
|---|--------|----------|
| 1 | Close the exe → clean bin/obj → **Rebuild** → Tools → Run self-test… | `Failed: 0` → reply "green **1880/0**" (34 new checks: 14 PRBS, 8 filter incl. the R163a SamplesEmitted contract pin, 3 noise, 9 harmonic/recipe — the PRBS periods/balance/bit-pins, the one-pole step + tail physics, the noise determinism/band, the harmonic formula/LCM/one-engine pins, the round-trips + refusals) |
| 2 | Signal Lab → kind combo → **PRBS (PN3..PN32)** → defaults (PN7, 9600 bit/s, seed 127) → Build/Preview | A 0/1 random bit stream previews (5 samples per bit); the status bar reads `PRBS PN7 @ 9600 bit/s @ 48000 Hz` (R163c: the old 1000000 default was above Nyquist at the default fs — an invalid out-of-the-box recipe) |
| 3 | PRBS panel → Bit rate 24000 (or more) | The honest validation message (bit rate must be > 0 and below Nyquist) — no silent fallback |
| 4 | Kind combo → **Noise (bandwidth)** → RMS 0.1, Bandwidth 480, Seed 42 → Preview | A visibly SLOWED noise previews; status reads `Noise 0.1 RMS / 480 Hz bw @ 48000 Hz` |
| 5 | Same panel → Bandwidth 24000 (= fs/2) | Status flips to `Noise 0.1 RMS / white @ 48000 Hz` — the bare generator, no filter |
| 6 | Kind combo → **Harmonic editor** → Fundamental 100, lines `1, 0` and `0.5, 90` → Preview | Status reads `Harmonics 2 @ 100 Hz @ 48000 Hz`; the preview is the two-tone sum (sample-exact the Tones engine) |
| 7 | Harmonic panel → 25 lines at fundamental 1000 | The honest refusal (harmonic 25 lands at 25000 Hz — above Nyquist) |
| 8 | Build each of the three, save the session/recipe, reload it | All fields survive (order/bit rate/seed; RMS/cutoff/seed; fundamental + the harmonic lines) |

## Previous card — R162c (E4.7 maintenance — the faster self-test)

| # | Action | Expected |
|---|--------|----------|
| 1 | Close the exe → clean bin/obj → **Rebuild** → Tools → Run self-test… | `Failed: 0` → reply "green **1846/0**" — the SAME count, but the run is noticeably faster (the daily soak now runs at two-wrap scale: 131,072 clean frames instead of a million, 20k fault frames instead of 100k; every check and its semantics stand — nothing was commented out) |
| 2–5 | The R162 UI steps stand (QP detector on the hold trace, the CISPR verdict + save-on-event, CP/OBW/ACPR, the no-verdict span rule) | As written on the R162 card |

## Previous card — R161 (E4.7 trigger-on-decode + console checksums)

| # | Action | Expected |
|---|--------|----------|
| 1 | Close the exe → clean bin/obj → **Rebuild** → Tools → Run self-test… | `Failed: 0` → reply "green **1812/0**" (27 new checks: the CRC anchor 0x4B37 / sum-8 0xDD / XOR-8 0x31, the empty-payload identities, formats + AppendTo, the UART trigger pins 30/130/any/holdoff/no-match, the I2C pins 16/W/R/kind-filter/no-match/error=null, 5 honest refusals, and the arming composition 80/30) |
| 2 | Main window (terminal) → type `MEAS?` → Checksum = **CRC-16** → Send | The sent line becomes `MEAS? F631` (the checksum over the payload, appended before the terminator) |
| 3 | Checksum = **XOR-8** → Send `123456789` | The line becomes `123456789 31` |
| 4 | Checksum = **None** → Send | The text passes through unchanged (the pre-R161 behavior) |
| 5 | HEX mode on → type `01 03` → Checksum = **CRC-16** → Send | The checksum rides as BYTES (binary framing): `01 03 xxxx` — the hex parser appends the checksum bytes to the wire payload |

## Previous card — R160 (E4.7 pulse + the arb library)

| # | Action | Expected |
|---|--------|----------|
| 1 | Close the exe → clean bin/obj → **Rebuild** → Tools → Run self-test… | `Failed: 0` → reply "green **1785/0**" (31 new checks: the pulse table fixture + the 50%-width pin, zero edges, the plateau-0 triangle, chunk continuity, re-entry reset, loop stability, the burst-a-pulse composition, 6 honest refusals, the 7 presets' goldens, the edit-the-formula pin, 5 library refusals, the recipe round-trip + describe goldens + validate + factory) |
| 2 | Workbench → Signal Lab → Kind = **Pulse (edges)** (defaults: period 0.01, width 0.003, delay 0, rise/fall 0.001, high 1, low 0) → **Preview** | The pulse panel's seven fields; the preview shows a 1 kHz pulse train with 1 ms edges (width = the 50% distance) |
| 3 | Set Width → `0.0005` (below the 1 ms+1 ms edge budget) → **Preview** | The honest refusal (the width cannot be below (rise+fall)/2) |
| 4 | Kind = **Arb library (presets + formula)** → Preset = **Cardiac** → **Preview** | The formula box loads the cardiac formula (five gaussians); the preview shows the P-QRS-T shape |
| 5 | Preset = **Expression (formula)** → edit the formula to `2*exp(-((t-0.5)/0.1)^2)` → **Preview** | The doubled Gaussian — the library IS the formula (any formula is a new waveform) |

## Previous card — R159b (E4.7 sequence + burst — the ctor matches the mirror contract)

| # | Action | Expected |
|---|--------|----------|
| 1 | Close the exe → clean bin/obj → **Rebuild** → Tools → Run self-test… | `Failed: 0` → reply "green **1754**/0" (the R159a count + 2 regression pins. The 1737/2 catch: the C# ctor had over-validated BEYOND the mirror contract — (a) an eager all-jump rejection threw ArgumentException where the documented RUNTIME no-progress guard owns the case (InvalidOperationException from Generate); (b) `JumpTimes >= 1` broke Burst(count 1), which legitimately builds `Jump(0, 0)` — a zero-times jump is an immediate no-op fall-through. Both ctor extras removed; the two semantics are now pinned by tests) |
| 2–5 | The R159/R159a UI steps stand (Burst panel, Sequence panel, seamless repeats, the count-0 refusal) | As written on the R159 card |

## Previous card — R158a (E4.7 spectrum markers — the delta check reads the fixture)

| # | Action | Expected |
|---|--------|----------|
| 1 | Close the exe → clean bin/obj → **Rebuild** → Tools → Run self-test… | `Failed: 0` → reply "green **1729**/0" (same count — the one broken expectation was replaced in place, strengthened with B inside the same check. The 1728/1 catch: the delta check kept the mirror's ISOLATED-arithmetic literal −20.0 dB while reading the FIXTURE, where 30 kHz is D at −30.0 dB — B holds the −20, at 20 kHz. The implementation was right all along, verified by simulation before any edit. The fixed check reads the fixture: D vs A → +25000 Hz, −30.0 dB; B vs A → +15000 Hz, −20.0 dB) |
| 2–7 | The R158 UI steps stand (the MARKERS / HOLD panel: Peak, ◀/▶ steps, Delta vs M1, max/min hold, the honest refusals) | As written on the R158 card |

## Previous card — R157a (E4.7 the modulation family — the defensive-copy check fixed)

| # | Action | Expected |
|---|--------|----------|
| 1 | Close the exe → clean bin/obj → **Rebuild** → Tools → Run self-test… | `Failed: 0` → reply "green **1702**/0" (same count as R157 — the one broken CHECK was replaced, nothing added. The 1701/1 catch: the defensive-copy check compared chunk 2's sample [9] with chunk 1's [9], forgetting the source is STATEFUL — the very property the neighboring chunk-continuity check pins — so it compared absolute samples 9 vs 19, 12 mrad apart, and could never pass. The implementation was correct all along: the constructor clones the table, verified by simulation. The fixed check probes INSIDE the mutated point's dwell: one full run, mutate, Reset, regenerate) |
| 2–6 | The R157 UI steps stand (PM / FSK / ASK / Sum / List sweep previews in Signal Lab) | As written on the R157 card |

## Previous card — R156 (E4.7 CAN from lanes: the wire-level bridge)

| # | Action | Expected |
|---|--------|----------|
| 1 | Close the exe → clean bin/obj → **Rebuild** → Tools → Run self-test… | `Failed: 0` → reply "green **1681**/0" (16 new checks: the CRC-15 RevEng catalogue anchor 0x059E, the stuffing-workhorse golden with payload + span, extended/remote/back-to-back, the CRC/stuff/form/DLC error paths with the numbers, incomplete, idle, refusals, fuzz) |
| 2 | Workbench → Logic Analyzer → Source = **CAN demo (frame 0x123, 8 bytes, D0)** → depth 10,000 → **Capture** | The decoder pre-selects **CAN**, the baud box shows 125000 |
| 3 | Press **Decode** | Exactly 1 row: `CAN 0x123 std · 8 data bytes (00 00 00 00 00 00 00 00) · CRC OK · ACK`; an amber band from the SOF on D0 (the CAN pack's chain is now complete: raw lane → frames → the event DB, joinable with the DBC side) |
| 4 | Source = **Random (seeded)** → decoder **CAN** → **Decode** | Honest error rows (stuff/CRC/form verdicts on noise) — rows render, nothing crashes, spans stay inside the capture |
| 5 | BaudBox → `600000` → **Decode** | The honest refusal: 600 kbit/s needs ≥ 2 samples per bit at 1 MS/s — shown as the decode error, not a crash |

## Previous card — R155c (E4.7 decoder wave 1 complete: LIN + 1-Wire)

| # | Action | Expected |
|---|--------|----------|
| 1 | Close the exe → clean bin/obj → **Rebuild** → Tools → Run self-test… | `Failed: 0` → reply "green **1665**/0" (21 new checks: the LIN PID table anchors, the END-AROUND-CARRY checksum pin, the break threshold pin (11 bit times = break, 10 = nothing), the full LIN error paths, the 1-Wire demo ROM with its true CRC tail, no-presence, bit discrimination, the interrupted byte; also closes the unconfirmed R155b 1644) |
| 2 | Workbench → Logic Analyzer → Source = **LIN demo (frame id 0x10, D0)** → depth 10,000 → **Capture** | The decoder pre-selects **LIN**, baud 19200, the serial panel visible |
| 3 | Press **Decode** | Exactly 1 row: `LIN id 0x10 · PID 0x50 · 2 data bytes · classic checksum OK`; an amber band from the break on D0 |
| 4 | Source = **1-Wire demo (read ROM, DS18B20, D0)** → Capture → **Decode** | 10 rows: `reset 500 us + presence`, `0x33 'read ROM'`, then the 8 ROM bytes `28 46 8B 2D 05 00 00 BA` (the last is the true CRC of the first seven) |
| 5 | Source = **Random (seeded)** → Capture → decoder **LIN** → **Decode** | 0 rows, NO error — random noise has no break, and the empty result is honest (frames start at a break) |

## Previous card — R155b (E4.7 decoder wave 1 + the error-kind catch)

| # | Action | Expected |
|---|--------|----------|
| 1 | Close the exe → clean bin/obj → **Rebuild** → Tools → Run self-test… | `Failed: 0` → reply "green **1644**/0" (22 checks; the first R155 run failed on one contract field — every Modbus ERROR row carried the lane kind instead of `error` while all TEXTS were exact — plus a test crash: mapping a lane > 15 is refused by the config layer itself, so the clock-range guard is now tested the established way, on a narrower capture) |
| 2 | Workbench → Logic Analyzer → Source = **Modbus RTU demo (query + response, D0)** → depth 10,000 → **Capture** | Hint names the source; the decoder combo pre-selects **Modbus RTU**, baud 100000, the serial options panel is visible |
| 3 | Press **Decode** | Exactly 2 rows: `RTU addr 1 · read holding registers (0x03) · 8 bytes · CRC OK` and `RTU addr 1 · read holding registers (0x03) · 25 bytes · CRC OK`; amber bands on D0 labeled `01 03`; hint "2 rows · 2 annotations" |
| 4 | Type `CRC` in the decode filter box | Both rows stay (the search narrows the table; the L1 "with search" angle rides the R80 filter) |
| 5 | Source = **Counter 0..1023** → Capture → decoder **Parallel bus** → **Decode** | Hex value rows as the counter changes (`0x00`, `0x01`, … on lanes D0..D7); no error |
| 6 | Back to Source = **Modbus RTU demo** → Capture → decoder **Modbus ASCII** → **Decode** | 0 rows, 0 annotations, NO error — the RTU bytes carry no ':' framing, and the empty result is honest (never invented) |

## Previous card — R154 (E4.7 LA adoption: lane rules + the measurement panel — self-test only)

| # | Action | Expected |
|---|--------|----------|
| 1 | Close the exe → clean bin/obj → **Rebuild** → Tools → Run self-test… | `Failed: 0` → reply "green **1622**/0" (25 new checks: the lane adapter to the one rules engine — width/glitch/timeout triggers ON LANES with the enforced level-in-(0,1) convention, the cross-engine pin LogicAnalyzer.Edges == the engine's crossings, and the L4 measurement core — mean/sd of complete high/low widths and periods in seconds, frequency, duty, the NaN-honest dead-lane conventions) |

## Previous card — R153a (the ampersand catch — self-test only)

| # | Action | Expected |
|---|--------|----------|
| 1 | Close the exe → clean bin/obj → **Rebuild** → Tools → Run self-test… | `Failed: 0` → reply "green **1597**/0" (the R153 stack unchanged — 31 new checks, all of which already passed on the first run; the single failure was the footer tag check: the R153 tag carried an ampersand the HTML report correctly escapes, so the verbatim assert broke. The tag is now HTML-safe and the constraint is guarded by static check #33) |

## Previous card — R152 (E4.7 opener: the waveform rules engine — self-test only)

| # | Action | Expected |
|---|--------|----------|
| 1 | Close the exe → clean bin/obj → **Rebuild** → Tools → Run self-test… | `Failed: 0` → reply "green **1566**/0" (21 new waveform-rules checks: edges/hysteresis, width/glitch/timeout/runt/nth-edge, the honest 4096 cap; also closes the unconfirmed R150 stack) — **CONFIRMED GREEN 1566/0 by ENF** |

## Previous card — R150c (D13 Static I/O — the pin buttons on the house style)

| # | Action | Expected |
|---|--------|----------|
| 1 | Close the exe → clean bin/obj → **Rebuild** → launch | The rail gains a "Static I/O" row (17 instruments) + the Instruments menu entry |
| 2 | Static I/O | 16 pin cards D0..D15, every pin "LED" (the safe default — the board reads, it does not drive), all dark; word **0x0000** |
| 2b | Set a pin to **Button** and another to **Toggle** | Both widgets carry the app-wide button look: dark surface background, READABLE text, a 1px border and ROUNDED corners — hover lightens, pressing tints accent-blue; the PUSH is no longer white-on-white. Toggle ON reads solid green with white "ON" |
| 3 | Pin D0 → **Toggle** (pin D8 stays LED) → WIRING: from **D0** to **D8** → **Add** | "Jumper added: D0 → D8"; the wire list gains the row; D8 stays dark (D0 is still off) |
| 4 | Click the D0 toggle | It reads **ON**; LED **D8 lights green**; the word reads **0x0101**. Click again → OFF, D8 dark, **0x0000** |
| 5 | Pin D1 → **Button** · wire D1 → D9 · hold **PUSH** | D9 lights while held, dark on release (momentary) |
| 6 | GENERATOR: LED **D10**, Hz **2** → **Attach** → **Run ▶** | D10 blinks twice a second; the clock counts; word bit 10 flickers; **Stop ■** freezes the display (buttons still respond) |
| 7 | Open the WIRING "to" combo while D10 is fed | The combo offers only FREE LEDs — one source per input, enforced in the UI (a second wire/generator is refused in plain language) |
| 8 | Set D0 (wired) back to **LED** | The status states "connection(s) on the pin were UNPLUGGED"; the wire list empties — stated, never silent |
| 9 | **Tools → Run self-test…** | `Failed: 0` → reply "green **1545/0**" (31 new Static I/O checks; also closes the unconfirmed R149 1514) |

## Previous card — R149 (E4.5 Audio UI: the Audio Analyzer window)

| # | Action | Expected |
|---|--------|----------|
| 1 | Close the exe → clean bin/obj → **Rebuild** → launch | The rail gains an "Audio Analyzer" row (16 instruments) and the Instruments menu gains "Audio Analyzer — octave bands · A/C/Z…" |
| 2 | Audio Analyzer → **Load channel…** `docs\fixtures\audio_three_tone.enfcap` | Auto-analyzes (Z · 1/1 · 20..20000). Source: "8,192 @ 8.192 kHz · 1 s". Bars: **63 → 0.0 dB (1 V)**, **1k → -6.02 dB (500 mV)**, no other band bars; the **gray OOB bar -12.04 dB (250 mV** — the 20 Hz rumble, out of band and REPORTED). Readout: in-band **1.118 Vrms (0.97 dB)** · out-of-band **250 mVrms (-12.04 dB)** · energy check **"✓ … capture RMS² (1.146 Vrms)"**. The status carries the Nyquist note (fs/2 = 4.096 kHz < 20 kHz → the top bands are empty) |
| 3 | BANDS table | Row "63 \| 44.67 – 89.09 \| 1 V \| 1 V" and row "1k \| 707.95 – 1412.54 \| 500 mV \| 500 mV" (exact base-10 centers, R80 labels) |
| 4 | weighting → **A — IEC 61672-1** | The 63-bar drops to ≈ **48.9 mV (-26.22 dB)** while its gray tick stays at 0 dB (the unweighted value); the 1k bar is unchanged (A(1k) = 0 exactly) |
| 5 | bands → **1/3 octave** | 30 bands; the tones land in the 63 band [56.23 – 70.79] and the 1k band [891.25 – 1122.0] |
| 6 | Resize the window / reopen it | The canvas redraws correctly at any size (bars, ticks, labels, OOB marker) |
| 7 | **Tools → Run self-test…** | `Failed: 0` → reply "green **1514**/0" (UI-pure round — count unchanged; also covers the unconfirmed R148b) |

## Previous card — R148b (catch #40 fix: self-test only)

| # | Action | Expected |
|---|--------|----------|
| 1 | Close the exe → clean bin/obj → **Rebuild** → Tools → Run self-test… | `Failed: 0` → reply "green **1514**/0" (the R148 run was 1510/1: the octave sweep read the spectrum's conjugate half as positive frequencies — every tone doubled; 3 new pins: Parseval balance, DC-offset honesty, Nyquist honesty) |

## Previous card — R148 (E4.5 Audio core: self-test only)

| # | Action | Expected |
|---|--------|----------|
| 1 | Rebuild → Tools → Run self-test… | ran **1510/1** on ENF's machine — the single FAIL is root-caused as catch #40 (fixed in R148b); the original 1512 expectation also carried a phantom +1 — the true stack was R146 1495 + R147 1497 + 14 = 1511 |

## Previous card — R147 (exam mode delivered; the Education pack complete)

| # | Action | Expected |
|---|--------|----------|
| 1 | **Rebuild** → Lab Player → Load lab… `docs\fixtures\rlc_exam.enflab` | The title reads **"EXAM MODE (locked until you submit)"**; the status warns in red |
| 2 | Try to close the window (the X / Alt+F4) | Refused — red status: "the window stays locked until you submit" |
| 3 | Answer + **Submit answers** | Graded as before AND the title returns to "course mode" + status: **"EXAM LOCK RELEASED — you may close the window"** |
| 4 | Close the window | It closes normally |
| 5 | **Tools → Run self-test…** | `Failed: 0` → reply "green **1498**/0" (2 new exam-flag checks) |

## Previous card — R146 (confirmed by ENF — the graded card works)

| # | Action | Expected |
|---|--------|----------|
| 1 | **Rebuild** → Lab Player → Load lab… `docs\fixtures\rlc_lab.enflab` → student: type your name | The name box sits beside the lab title |
| 2 | Answer as in the R145 card (2 / 2 / 0.700 / 440) → **Submit answers** | Score: 40 / 60 · 66.67 % · Pass 3 · Fail 1 |
| 3 | **Save report…** → `lab-card.html` → open it in a browser | A self-contained card: banner **SCORED 66.67 %**, chips **3 pass · 1 fail · 0 not answered**, your name, all 5 rows (the answers verbatim — "answered: 440 VAR"), the red hint on step 5 only; **the reference values 0.707 / 433.01 appear NOWHERE** |
| 4 | **Tools → Run self-test…** | `Failed: 0` → reply "green **1496**/0" (9 new report checks) |

## Previous card — R145 (confirmed by ENF — the Lab Player works)

| # | Action | Expected |
|---|--------|----------|
| 1 | Close the exe → clean bin/obj → **Rebuild** → launch | The rail gains a "Lab Player" row (15 instruments) |
| 2 | Instruments → **Lab _Player…** → **Load lab…** `docs\fixtures\rlc_lab.enflab` | The step list: 5 rows (1 instruction, 2 questions, 2 measurements); the instruction text shows; status "Lab loaded — 5 step(s)" |
| 3 | Step 2 → pick **"equal magnitude, opposite phase"** → Next; step 3 → pick **"1.0"** → Next; step 4 → type **0.700** → Next; step 5 → type **440** | Navigation works; the measurement steps show the unit + "±1 % / ±0.5 % of the reference" notes (never the expected value) |
| 4 | **Submit answers** | Verdicts: Info / Pass / Pass / Pass / **Fail**; Score line: **"Score: 40 / 60 · 66.67 % · Pass 3 · Fail 1 · NotAnswered 0"**; selecting step 5 now shows the red hint **"Hint: Q = V x I x sin(phi)."** |
| 5 | *(optional)* Reopen step 4, clear the box, Submit again | Its verdict flips to **NotAnswered** and the score drops — unanswered is never a silent zero-fail |
| 6 | **Tools → Run self-test…** | `Failed: 0` → reply "green **1486**/0" (pure UI round — count unchanged) |

## Previous card — R144c (confirmed green by ENF — 1486/0)

## Previous card — R143 (the CAN pack's closing bridge; awaiting its green number)

| # | Action | Expected |
|---|--------|----------|
| 1 | Close the exe → clean bin/obj → **Rebuild** → launch → CAN Analyzer | A new group under the log: "EVENT TIMELINE — decoded frames as typed events" |
| 2 | Load DBC… `docs\fixtures\demo.dbc` → Load log… `docs\fixtures\can_frames.txt` | As before: 2 ok · 1 unknown; the OK summaries now carry the message name ("EEC1: EngineTorque = 50 %; …") |
| 3 | **Build event timeline** | The event line: **"3 event(s) · 2 decode · 1 error"** + the Event DB summary; status confirms the typed events |
| 4 | **Tools → Run self-test…** | `Failed: 0` → reply "green **1471**/0" (10 new bridge checks; 1470 file + the +1) |

## Previous card — R142/R142b (confirmed by ENF — the CAN Analyzer window with the shipped fixtures)

| # | Action | Expected |
|---|--------|----------|
| 1 | Close the exe → clean bin/obj → **Rebuild** → launch | The rail gains a "CAN Analyzer" row (14 instruments) |
| 2 | **git pull** → the file is READY at **`docs\fixtures\demo.dbc`** (no typing needed; the text is reproduced below only for reference):<br><br>`VERSION ""`<br>`NS_ :`<br>`BS_:`<br>`BU_: EEC SRC`<br>`BO_ 2364539904 EEC1: 8 EEC`<br>` SG_ EngineTorque : 0\|8@1+ (0.5,0) [0\|100] "%" SRC`<br>` SG_ EngineSpeed : 24\|16@1+ (0.125,0) [0\|8031.875] "rpm" SRC`<br>` SG_ EngineState : 16\|4@1+ (1,0) [0\|15] "" SRC`<br>`BO_ 123 MSGB: 8 SRC`<br>` SG_ BigEndianSig : 7\|16@0+ (0.1,-10) [-100\|100] "m/s" EEC`<br>` SG_ SignedSig : 40\|16@1- (0.01,0) [-327.68\|327.67] "deg" EEC`<br>`VAL_ 2364539904 EngineState 0 "Off" 1 "Run" 15 "Fault" ;` | — |
| 3 | Instruments → **CAN _Analyzer…** → **Load DBC…** `demo.dbc` | Status: "2 message(s), 5 signal(s)"; the catalog: **EEC1 · 0x8CF00400** (dlc 8, sender EEC, 3 signals) and **MSGB · 0x0000007B** |
| 4 | id `0x8CF00400`, data `64 00 01 30 43 00 00 00` → **Decode** | EngineTorque raw 100 = **50 %**; EngineSpeed raw 17200 = **2150 rpm**; EngineState raw 1 = **1 · label Run** |
| 5 | id `0x7B`, data `01 02 00 00 00 34 12 00` → **Decode** | BigEndianSig raw 258 = **15.8 m/s**; SignedSig raw 4660 = **46.6 deg** |
| 6 | id `0x111`, data `01 02` → **Decode** | Status: "not in the database — never a guess" (red) |
| 7 | The log is READY at **`docs\fixtures\can_frames.txt`** (three lines: the two frames above + one unknown id) → **Load log…** `can_frames.txt` | 3 rows: two **OK** (with the signal summaries from steps 4-5) and one **UNKNOWN** "(not in the database)"; LogStat: "2 ok · 1 unknown · 0 skipped" |
| 8 | **Tools → Run self-test…** | `Failed: 0` → reply "green **1461**/0" (pure UI round — count unchanged) |

## Previous card — R141b (confirmed green by ENF — 1461/0; catch #37 was the out-in-&&-chain CS0165, one root + eleven cascade echoes)

## Previous card — R140 (confirmed by ENF — green 1445/0 AND the waterfall screenshot pixel-verified; the Motor pack complete)

| # | Action | Expected |
|---|--------|----------|
| 1 | Close the exe → clean bin/obj → **Rebuild** → launch → Instruments → Motor _Analyzer… | A second tab: "Waterfall — the RPM sweep" |
| 2 | Load tach… `tach128.enfcap` + Load vibration… `vib32.enfcap` (from the R138 card) → **Waterfall tab** → block **1024**, hop **1024** → **Analyze sweep** | "4 block(s), 4 measured, 0 without a tach reference"; the RPM strip ≈ 1905–1935 (flat, with the 1-sample quantization); the heat map: row **o1** four bright columns, rows o3/o5 dark |
| 3 | Resize the window | Both canvases redraw live (R132's lesson) |
| 4 | **Tools → Run self-test…** | `Failed: 0` → reply "green 1445/0" (pure UI round — count unchanged) |

## Previous card — R140 (confirmed by ENF's screenshot — pixel-verified: the o1 row four equal bright columns with seams at exactly the 4-block boundaries, o3/o5 silent, the RPM strip one flat green line at the block centers — the healthy constant-speed signature; the view works)

## Previous card — R139b (confirmed green by ENF — 1445/0, the +1 rule held even through the failure)

## Previous card — R138 (confirmed by ENF — and the quantization story: mean 1919.52 = the 1-sample edge quantization, min/max ±15 RPM = the 127/129-sample revolutions, the 189 uV order-3 leakage = the 0.024 Hz detune — every number the honest engine)

| # | Action | Expected |
|---|--------|----------|
| 1 | Close the exe → clean bin/obj → **Rebuild** → launch | The rail gains a "Motor Analyzer" row (13 instruments) |
| 2 | **Signal Lab** → preset **Pure sine 1 kHz** → **Sample rate = 4096**, the tone: **Frequency = 128, Amplitude = 1, Phase = 0, Shape = square** → **Duration (s) = 1** → Record → Save `tach128.enfcap` | 4,096 samples saved (the tach: 128 pulses/s) |
| 3 | Same but **Frequency = 32, Shape = sine** → Save `vib32.enfcap` | 4,096 samples saved (order-1 vibration at 1 V peak) |
| 4 | Instruments → **Motor _Analyzer…** → Load tach… `tach128.enfcap` → Load vibration… `vib32.enfcap` → **Analyze** | mean = min = max **1920 RPM**; revolutions ≈ **31 of 32**; rotation **32 Hz**; orders: order 1 = **32 Hz, 1.00 peak, 707.11 m rms, +90** deg; orders 3/5 ≈ 0 |
| 5 | probe (Hz) → **64** → **Analyze** | probe line: `64 Hz: ≈ 0 n…` (nothing there — the honest empty probe) |
| 6 | **Tools → Run self-test…** | `Failed: 0` → reply "green 1432/0" (pure UI round — count unchanged) |

## Previous card — R137 (self-test clean per ENF; the 1432 anchor still awaits its first confirmed number)

## Previous card — R136 (confirmed by ENF — every 3-phase golden on screen: P 1.5 W, I1 707.11 mA, unbalance 0 %, order ABC, id 707 mA / iq 0; licensing stays parked per ENF)

| # | Action | Expected |
|---|--------|----------|
| 1 | Close the exe → clean bin/obj → **Rebuild** → launch | The rail gains a "3-Phase & Efficiency" row (12 instruments) |
| 2 | **Signal Lab** → preset **Pure sine 1 kHz** → **Sample rate = 1024**, tone **50 / 1 / 0** → **Record** → **Save .enfcap…** → `va.enfcap`; repeat with phase **-120** → `vb.enfcap`, phase **+120** → `vc.enfcap` | Three files saved (1,024 samples each) |
| 3 | Instruments → **3-_Phase & Efficiency…** → load `va/vb/vc` into the three V slots AND the same three files into the Ia/Ib/Ic slots (V = I here) → **Analyze 3-phase** | P **1.50 W**, S **1.50 VA**, PF **1**, I1 **707.11 mA**, unbalance **0 %**, order **ABC** (green), id **707.11 mA**, iq ≈ 0; the per-phase table shows a/b/c each P **500 mW** |
| 4 | *(optional)* Efficiency → method **3V3I** → load `v50.enfcap` + `i50lag.enfcap` as the 1-AC pair (from the R131 card) → **Measure eta** | Pin **250 mW** \| Pout **1.50 W** → eta **600 %** with the red OVER-UNITY warning — honest: the input and output captures are from different experiments, exactly what the flag exists for |
| 5 | **Tools → Run self-test…** | `Failed: 0` → reply "green 1421/0" (pure UI round — count unchanged + the +1) |

## Previous card — R135 (confirmed by ENF — all four classes exercised on screen: A/B formula values correct to H20, Class C's % of I1 with even orders honestly unlimited, Class D's 0.25 W refusal)

## Previous card — R134b (confirmed green by ENF)

## Previous card — R133 (E4.1 three-phase core: confirmed green by ENF)

## Previous card — R132 (confirmed by ENF — the readout held every golden; the layout fixed; screenshot archived)

| # | Action | Expected |
|---|--------|----------|
| 1 | Close the exe → clean bin/obj → **Rebuild** → launch | Clean build |
| 2 | Instruments → **AC _Power Analyzer…** | Toolbar: **Load V… and Load I… stacked vertically**, shunt + Analyze beside them; the status line visible under the toolbar |
| 3 | Load V… `v50.enfcap` → Load I… `i50lag.enfcap` → **Analyze** | The READOUT is a COMPACT list at top-left — every value on its label's line (no giant spread); P **250 mW**, Q **433 mVAR**, phi **-60** |
| 4 | Resize the window (drag an edge) | The phasor **re-centres and resizes live** — never left behind small/off-centre |
| 5 | **Tools → Run self-test…** | `Failed: 0` → reply "green 1389/0" (pure UI round — count unchanged) |

## Previous card — R131 (E4.1 UI: confirmed by ENF's screenshot — all readout goldens correct; the layout bugs are what R132 fixes)

| # | Action | Expected |
|---|--------|----------|
| 1 | Close the exe → clean bin/obj → **Rebuild** → launch | Clean build; the rail gains an "AC Power Analyzer" row |
| 2 | **Signal Lab** → preset chip **Pure sine 1 kHz** → set **Sample rate (Hz) = 1024**, the tone row **Frequency = 50, Amplitude = 1, Phase = 0**, **Duration (s) = 1** → **Record** → **Save .enfcap…** → `v50.enfcap` (Desktop) | Record status: "recorded: 1024 retained samples" |
| 3 | Same but the tone **Phase = -60** → **Record** → **Save .enfcap…** → `i50lag.enfcap` | 1024 samples; saved (the current lags 60°) |
| 4 | Instruments → **AC _Power Analyzer…** → **Load V…** `v50.enfcap` → **Load I…** `i50lag.enfcap` → **Analyze** | Readout: P **250 mW**, S **500 mVA**, Q **433 mVAR**, PF **0.5**, DPF **0.5**, phi **-60**, THD ~0, fundamental **50 Hz**, block 1,024 @ 1.02 kHz |
| 5 | Look at the phasor | The I arrow hangs **60° below** the V arrow; caption "I lags V by 60° — inductive (Q > 0)" |
| 6 | current limits → **IEC 61000-3-2 Class A** → **Analyze** | Gate line: "PASS — …: every measured order within its limit."; the table shows PASS rows for the measured orders |
| 7 | THD limit (%) → **5** → **Analyze** | Gate line appends "THD I 0 % vs 5 % limit: PASS." |
| 8 | **Tools → Run self-test…** | `Failed: 0` → reply "green 1389/0" (pure UI round — count unchanged) |

## Previous card — R130/R130b (confirmed — self-test clean per ENF after catch #32)

## Previous card — R129 (E4.1 core: confirmed — self-test clean per ENF)

## Previous card — R128 (E3.6 UI: confirmed on real data — the sine's band charges cancel to ~0, the unclassified row caught the 100 crossing samples, A/B PASS +0 %; self-test 1367/0)

| # | Action | Expected |
|---|--------|----------|
| 1 | Close the exe → clean bin/obj → **Rebuild** → launch | Clean build; the rail gains a "Power Profiler" row |
| 2 | Instruments → **IoT _Power Profiler — states · battery · A/B…** | The window opens: bands editor (sleep/active preset), battery form, A/B panel |
| 3 | **Load .enfcap…** → `GoldenCaptures\sine_1khz.enfcap` | Status: `Loaded — 1,000 samples @ 100 kHz (treated as amps)` |
| 4 | Replace the bands with two lines: `low, -1, 100m` and `high, 300m, 1` → **Analyze** | The chart shows the sine with alternating segment bands; the table shows 2 states; the summary shows the mean |
| 5 | **Estimate life** (defaults 10u / 100 / 300u / 1000) | `avg 10.35 uA → life 4026.85 days (11.0 years)` (the mirrored golden) |
| 6 | **Set current profile as baseline** → **Compare** | `PASS` with both states at `+0.0% ok` |
| 7 | Change the `high` band's min to `400m` → **Analyze** → **Compare** | The high state shows a real delta — the A/B machinery on live data |
| 8 | **Tools → Run self-test…** | `Failed: 0` → reply "green 1367/0" (pure UI round — count unchanged) |

## Previous card — R126 (E3.5: confirmed — self-test 1346/0 + the scipy MAT round-trip on ENF's real export; VCD untried in Vivado yet)

| # | Action | Expected |
|---|--------|----------|
| 1 | Close the exe → clean bin/obj → **Rebuild** → Tools → Run self-test… | `Failed: 0` → reply "green 1346/0" (12 new export checks) |
| 2 | Instruments → **Logic Analyzer** → Capture (any source) → **Export VCD…** | A `.vcd` file is written; the hint shows "VCD saved — … (N lanes @ … Hz)" |
| 3 | Open the `.vcd` in GTKWave (or any VCD viewer) — *optional* | The lanes appear as signals D0.. with correct timing |
| 4 | Instruments → **Oscilloscope** → run/trigger → **Export…** → filter **MATLAB matrix (*.mat)** → save | Hint: "Exported N channel(s) -> ….mat (MATLAB Level 5)" |
| 5 | *(needs Python)* `python -c "import scipy.io as s; print(s.loadmat(r'D:\path\scope.mat'))"` — or open it in MATLAB | The channels + `sample_rate` + `t0` load cleanly |

## Previous card — R125 (E3.4 complete; card steps 2-4 = the Open in Python hands-on, still untried)

| # | Action | Expected |
|---|--------|----------|
| 1 | Close the exe → clean bin/obj → **Rebuild** → Tools → Run self-test… | `Failed: 0` → reply "green 1334/0" (12 new notebook checks) |
| 2 | **Tools → Open in _Python — generate a notebook…** → pick any `.enfcap` (e.g. `GoldenCaptures\sine_1khz.enfcap`) | A dialog shows the created paths: `sine_1khz.ipynb` + `sine_1khz.enfcap.py` next to the data file |
| 3 | In the dialog press **No** (skip Jupyter), then in a terminal: `python "…\sine_1khz.enfcap.py"` | Prints the capture summary, rate/min/max/mean/rms — and the matplotlib note if it is not installed (no crash) |
| 4 | Repeat step 2 with the `.enfsession` file | `session_min.ipynb` created; its script prints both captures, channels and the results |

## Previous card — R124 (confirmed green on ENF's machine: 12/12 Python + 1322/0 C#)

| # | Action | Expected |
|---|--------|----------|
| 1 | Close the exe → clean bin/obj → **Rebuild** → Tools → Run self-test… | `Failed: 0` → reply "green 1322/0" (the SDK adds no C# checks; only the build tag changed) |
| 2 | *(needs Python 3.8+)* `cd D:\Projech_OcsFFT\git3` then `python sdk\python\test_reader.py` | `OK` — 12 tests (goldens mirrored from the C# suite; NumPy test skips gracefully without NumPy) |
| 3 | *(optional)* `set PYTHONPATH=sdk\python` then `python -m enf OcsFFT_Solution\src\OcsFFT.Core\SelfTest\GoldenCaptures\session_min.enfsession` | The full session inspection: name, 2 captures with channels, config, the PASS/informational results, checksum verified |

## Previous card — R123b (confirmed green on ENF's machine: mask verdict + no freeze; self-test confirmed 1322/0)

| # | Action | Expected |
|---|--------|----------|
| 1 | Close the exe → clean bin/obj → **Rebuild** → launch | Clean build |
| 2 | Instruments → **Oscilloscope**; Mode = **Triggered** | Trace runs, windows refresh |
| 3 | **WAVEFORM MASK** → tick **enable** (default `-200u, 800u, -4.0, 4.0`) | Status `PASS — N in-mask samples` (green); red envelope + shaded band on the chart — **and the app stays responsive** |
| 4 | Change the segment to `0, 100u, -0.1, 0.1` and LEAVE IT RUNNING 30+ s | Status `FAIL — n of m … OUT (first @ …)` (red), ✕ markers — **NO freeze, RAM stable in Task Manager** |
| 5 | While the mask FAILs, drag the A/B cursors | Cursors stay visible (the mask no longer wipes them) |
| 6 | If CH3/CH4 are enabled: their traces stay visible | The mask envelope no longer replaces CH3/CH4 |
| 7 | Bad line (`foo`) → status | `INVALID — line 2: …` (plain-language) |
| 8 | FFT Analyzer → Demo → Analyze → IEC table | Bars + every-order verdict (confirmed working on ENF's machine) |
| 9 | **Tools → Run self-test…** | `Failed: 0` → reply "green 1322/0" |

## Previous card — R123 (E3.1 UI — steps 1-3 ran; step 4 froze: catch #27)

| # | Action | Expected |
|---|--------|----------|
| 1 | Close the exe → clean bin/obj → **Rebuild** → launch | Clean build |
| 2 | Instruments → **Oscilloscope**; in HORIZONTAL/ACQUISITION set Mode = **Triggered** | A trace runs, windows refresh (trigger-centred) |
| 3 | In the channels tab scroll to **WAVEFORM MASK — pass/fail (E3.1)** → tick **enable** (channel CH1, default segment `-200u, 800u, -4.0, 4.0`) | Status: `PASS — N in-mask samples` (green); the chart shows two envelope lines + a shaded band over the segment span |
| 4 | Edit the segment to `0, 100u, -0.1, 0.1` → wait one window | Status turns red: `FAIL — n of m in-mask samples OUT (first @ … s, … V)`; ✕ markers appear at the failing samples |
| 5 | Type a bad line (`foo`) → status | `INVALID — line 2: expected 'start, end, min, max'…` (plain-language, never a crash) |
| 6 | Untick **enable** | Overlay and markers disappear; status `mask off` |
| 7 | Instruments → **FFT Analyzer** → **Demo signal** → **Analyze** | The spectrum renders |
| 8 | In HARMONIC LIMITS pick **IEC 61000-3-2 Class A (H3..H13)** | One dB bar per harmonic order appears on the spectrum; the verdict lists H3..H13 (each ✓ / ✗ / `not measured ·`) + overall PASS/FAIL + the unit note |
| 9 | **Tools → Run self-test…** | `Failed: 0` → reply "green 1322/0" (pure UI round) |

## Previous card — R122c (catch #26: the load path)

| # | Action | Expected |
|---|--------|----------|
| 1 | Close the exe → clean bin/obj → **Rebuild** → launch the app | Clean build |
| 2 | Instruments → Test _Sequences… → **Load…** → pick the saved `enf-test.html` (use the "All files" filter) → **Validate** | Status turns red: `INVALID — Line 1: not a mapping entry (expected 'key: value' or '- item') — got '<!DOCTYPE html>'.` — a plain-language refusal, NO crash dialog |
| 3 | Reset the editor to the example (reopen the window), edit anything → **Save sequence…** → `my-seq.yaml` → **Load…** it back → **Validate** | Green `Valid — 5 step(s)…` — the save/load round-trip works |
| 4 | **Run ▶** on the preloaded example | `PASS — 5 step(s), 0 fail, 0 error` (regression) |
| 5 | **Tools → Run self-test…** | `Failed: 0` → reply "green 1322/0" (or paste the FAILURES block) |

## Previous card — R122 (E3.2/E3.3 UI: Test Sequences window; steps 1-6 confirmed by ENF's run)

| # | Action | Expected |
|---|--------|----------|
| 1 | Close the exe → clean bin/obj → **Rebuild** → launch the app | Build is clean; the app starts |
| 2 | **Instruments → Test _Sequences — YAML ATE · HTML report…** | The window opens; the editor is PRELOADED with `sine-check` (5 steps: acquire/measure/assert/mask/report); the instrument rail gains a "Test Sequences" row |
| 3 | Click **Validate** | Status turns green: `Valid — 5 step(s) · 100,000 Hz · 10,000 samples` |
| 4 | Click **Run ▶** (or Ctrl+Enter) | Summary: `sine-check: PASS — 5 step(s), 0 fail, 0 error` (green); the table shows 5 rows, all `pass`; a chip `vpp1 = 6.6` |
| 5 | In the editor change `limit: 6.6` → `limit: 5.0` → **Run ▶** again | Summary: `FAIL — 5 step(s), 1 fail` (red); the assert row is red with `OUT OF LIMITS`; the other rows stay green |
| 6 | Click **Save HTML report…** → save as `enf-test.html` on the Desktop → open it in a browser | Status: `Report saved — …`; the browser shows the FAIL banner, all 5 step rows and the failing detail — one self-contained file |
| 7 | Click **Load…** → pick any `.yaml`/`.txt` file | The editor is replaced with the file's text |
| 8 | Type `bogus: 1` as the FIRST line → **Validate** | Status turns red: `INVALID — Unknown top-level key 'bogus'…` (never a silent misparse) |
| 9 | **Tools → Run self-test…** | `Failed: 0` → reply "green 1319/0" (pure UI round — count unchanged) |

## Open card — R118 (2.5 UI: pattern search + auto-detect, ~2 minutes)

| # | Action | Expected |
|---|--------|----------|
| 1 | Close the exe → Rebuild (clean bin/obj) → Tools → Run self-test… | `Failed: 0` → reply "green 1241/0" |
| 2 | Workbench → Logic Analyzer | the LA window opens |
| 3 | Source = "UART demo ('ENF' D0 / 'OCS' D1)" → Capture | lanes appear; hint silent |
| 4 | Click **Auto-detect** | hint: "Auto-detect: UART on D0: ~… baud … — decoder mapping applied; press Decode." |
| 5 | Press **Decode** | rows appear (E N F / O C S bytes) |
| 6 | Pattern box: `ENF` + Enter | SearchStatus "1/1 @ …s D0"; the row is selected; the chart zooms to it |
| 7 | Pattern box: `45 4E 46` + Enter | the same match (hex == text) |
| 8 | Pattern box: `ZZ` + Enter | "0 matches" (read as text, honestly absent) |
| 9 | Source = "SPI demo (…)" → Capture → **Auto-detect** | hint: an SPI guess (CLK/CS/data) + mapping applied |

If every row matches, reply "card R118 OK"; otherwise the row number + what you saw.

## Previous card — R116d (SCPI console smoke, ~1 minute)

| # | Action | Expected |
|---|--------|----------|
| 1 | Tools → Run self-test…, wait for the end | `Failed: 0` (green 1217/0) — or paste the FAILURES block |
| 2 | View → SCPI Console… | the console opens, scope window appears |
| 3 | type `ACQuire:SRATe 2.5E6` + Enter | `(no response)`, no error line |
| 4 | type `ACQuire:SRATe?` + Enter | `2500000` |
| 5 | type `ACQuire:RUN` + Enter | `(no response)`; the scope starts running |
| 6 | wait ~2 s, type `MEAS:VOLT:DC? CH1` + Enter | a number near 0 (NOT 9.91E+307) |
| 7 | type `ACQuire:STOP` + Enter | `(no response)`; the scope stops |
| 8 | close the console | — |

If every row matches, reply: "card R116d OK". If a row differs, reply the
row number + what you saw.
