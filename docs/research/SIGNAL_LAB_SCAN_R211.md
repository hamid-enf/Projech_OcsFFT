# SIGNAL_LAB_SCAN_R211 — the new roadmap's first section + the standing laws (the constitution)

> **خلاصه (فارسی):** به‌دستور ENF رودمپ **بازنشانی شد**: از این نقطه «رشته‌به‌رشته و تخصصی» جلو می‌رویم — **اول Signal Lab، تا تکمیل مطلق و بستن فرآیندهایش**، بعد بخش بعدی که ENF تعیین می‌کند. این سند: (۱) **قوانین دائمی جدید** (قانون داده · دکترین تست ممیزی‌شده · قوانین چارت/layout/پایداری) که از حالا قانون هر راند است؛ (۲) **معماری خروجی مصوب**: ۲ کانال DAC مستقل + ۱۶ خط دیجیتال که هرکدام PWM یا latch؛ (۳) تحقیق کامل بازار Signal Lab (Keysight 33600A · Siglent SDG7000A · Rigol DG4000 · کانون صوت) با داریم/نداریم کد-verify شده؛ (۴) صف روندهای SL-1..SL-14 + خلاقیت‌ها؛ (۵) طرح اپوک تست مجدد.

---

## §1 THE STANDING LAWS (ENF's directives, now permanent — every round's definition-of-done)

- **LAW-D — قانون دامنهٔ داده:** هر قابلیت فقط بر سه پایه معنا دارد: (الف) دادهٔ آنالوگ ورودی، (ب) دادهٔ دیجیتال ورودی، (ج) دادهٔ تولیدی خودمان (آنالوگ/دیجیتال). خارج از این مثل هیچ قابلیتی ساخته نمی‌شود.
- **LAW-T — دکترین تست ممیزی‌شده:** همهٔ تست‌ها بر همین پایه: دادهٔ آنالوگِ نمونه‌برداری‌شدهٔ فرضی یا دادهٔ دیجیتالِ شبیه‌سازی. هر تست **پروونانس داده‌اش را declare می‌کند** (analog-sim / digital-sim / file)؛ جای‌گاه Ethernet/سخت‌افزار واقعی = شبیه‌ساز، با همان فرآیند تجزیه‌وتحلیل و دادهٔ ممیزی‌شده. (اپوک T، §5)
- **LAW-C1 — واحدها:** همهٔ چارت‌ها SI + واحدهای استاندارد روی هر دو محور، **قابل انتخاب دستی** (V/mV/µs/ms/Hz/kHz/…) و **تعویض خودکار واحد هنگام زوم** (in/out).
- **LAW-C2 — کنترل محور:** زوم in/out + کنترل مستقل X و Y (الگوی V/div و t/div اسکوپ) روی **همهٔ** چارت‌ها — اساسی، نه موردی.
- **LAW-C3 — فضای چارت:** پنل‌های آپشن در همهٔ بخش‌ها قابل hide/collapse و تغییر ارتفاع و اسکرول‌اند (الگوی اسکوپ + قانون ScrollViewer/MaxHeight موجود) — چارت سهم فضا را نگه می‌دارد.
- **LAW-C4 — شکستن ردیف تک‌خطی:** هیچ پنلی همه‌چیز را در یک سطر نمی‌چیند (نمونهٔ نام‌بردهٔ ENF: ردیف Trigger اسکوپ) — چیدمان چندسطری/شکستنی؛ کش‌دادن پنل برای دیدن = باگ.
- **LAW-C5 — اورلی‌های تاشو:** مارکرها/ماسک‌ها/یادداشت‌های روی چارت حالت نیمه‌hide/باز-وبسته دارند تا همیشه جلوی چشم نباشند.
- **LAW-C6 — برخورد برچسب‌ها:** متن‌های ماسک/مارکر (نمونهٔ ENF: FFT Analyzer) نباید روی هم بیفتند — راهکار ضدتداخل (جای‌گذاری هوشمند + خودداری از رندر شلوغ).
- **LAW-C7 — فاصله‌گذاری:** بازبینی متن/دکمه/ورودی‌های به‌هم‌چسبیده — خوانایی متنِ کنار控件 ها.
- **LAW-C8 — پایداری:** عدم قفل/کرش وسط کار؛ حساسیت به هر خطا؛ **جلوگیری از حلقه‌های بی‌نهایت** (گارد تکرار/شرط خروج در هر حلقهٔ تحلیلی)؛ UiFreezeWatchdog موجود (heartbeat 250ms/threshold 1500ms) پایهٔ پایش است.
- **LAW-C9 — بدون سقف منابع:** محدودیتی در RAM/CPU نیست؛ پردازش و ذخیره آزاد؛ باید روی یک سیستم هدف نسبتاً خوب روان اجرا شود (خانهٔ قانون: PerformanceProfile/HardwareCapabilities موجود).

## §2 THE OUTPUT ARCHITECTURE (ENF's hardware decision — the design target)

- **۲ کانال DAC مستقل** — هر کدام سیگنال کاملاً مستقل به هر شکلی (روی جفت هم‌قاعدهٔ R165: هم‌منشأ فاز برای حالت‌های coupled).
- **۱۶ خط دیجیتال خروجی روی همان latch** — هر خط یا **PWM** (فرکانس+duty مستقل) یا **latch** (0/1 ایستا). (PatternOut فعلاً 16-lane است ولی ChannelCatalog دیجیتال را 10 می‌گوید — هماهنگ‌سازی کاتالوگ = SL-1.)
- هر قابلیتِ تولید باید روی این معماری pointable باشد (demo sink امروز، سخت‌افزار در اپوک transports).

## §3 THE SIGNAL LAB MARKET CANON — have/lack (code-verified)

**Sources:** Keysight 33500B/33600A datasheet (Trueform) · Siglent SDG7000A datasheet · Rigol DG4000 user guide · (Tek AFG/Pico AWG/AD3 از اسکن‌های قبلی).

| Market capability | Ours | Note |
|---|---|---|
| Standard + arb + noise + PRBS + pulse (rise/fall/width/delay مستقل) | ✅ | EasyPulse-class ✓ |
| Modulation AM/FM/PM/FSK/BPSK/ASK + Sum + mutual A↔B + track/couple/copy | ✅ | R157/R165 — با modulator = هر sub-recipe (فراتر از بازار) |
| Sequence/burst (playlist + repeats + N-cycle/gated) | ✅ | R159 |
| Sweep linear/exp/periodic phase-continuous | ✅ | |
| **Sweep modes: Step + Amplitude + Freq&Ampl** | ❌ | SDG canon — SL-4 |
| **List sweep (hop)** | 🟡 engine موجود، UI نه | WR-1 → SL-4 |
| **Sequence advance modes: repeat-until-trigger / stop-and-wait + per-step Sync/Marker** | ❌ | Keysight sequencing — SL-5 |
| **Harmonic generation (جدول دامنه به ازای هر هارمونیک، تا مرتبه 16+)** | ❌ | Rigol/SDG — SL-6 (ما Kind.Harmonic داریم؛ ادیتور per-order نداریم) |
| **Modulation additions: DSB-SC · OSK · 3FSK/4FSK · QPSK** | ❌ | Rigol/SDG lists — SL-7 |
| **Load-impedance selection (50Ω/Hi-Z/custom) + دامنهٔ صادق** | ❌ | همه — SL-8 |
| Built-in waveform families (Rigol 150: video/radar/ECG/dual-tone…) | 🟡 7 + expression (unbounded) | خانواده‌های آماده = SL-9 |
| **Vector/IQ generation (EasyIQ-class: ادیتور نماد → I/Q)** | ❌ | SL-10 — پیوند با ModulationMath ما |
| **Non-volatile waveform/sequence/state file system (store/recall به‌اسم)** | 🟡 فقط SaveButton | SL-11 |
| Sync/marker outputs, trig in/out | 🟡 نرم‌افزاری در SL-5 | سخت‌افزاری = Tier C |
| Noise bandwidth adjustable روی حامل | ✅ | FilteredSource + NoiseBand |
| Low-range amplitude (mVpp) · offset | 🟡 verify-in-round | SL-8 همراه |
| **پخش صوتی از بلندگو (تیک per-channel)** | ❌ | خواستهٔ صریح ENF — SL-2 |
| **نمای XY/Lissajous دو کانال تولیدی با کنترل زوم** | ❌ | خواستهٔ صریح ENF — SL-3 |
| BenchVue-class: کشیدن trace اسکوپ داخل ژنراتور · ادیتور گرافیکی | 🟡 ArbEditor + expression | capture→AWG ✓ (R166)؛ drag-from-scope = خلاقیت SL-13 |

## §4 THE SIGNAL LAB QUEUE (SL rounds — the section plan)

- **SL-1 معماری خروجی:** ChannelCatalog = 2×DAC مستقل + 16×D (PWM/latch هر خط) · هماهنگ‌سازی PatternOut · Signal Lab = دو پنل کانال کامل مستقل (+ حالت‌های جفت R165) · دکمهٔ خروجی per-line (PWM freq/duty یا latch). (M)
- **SL-2 پخش صوتی:** تیک «پخش از بلندگو» per-channel (جریان نمونه → دستگاه صوتی in-box، بدون NuGet) + سطح صدا؛ هم‌زمان با preview/record. (S-M)
- **SL-3 XY/Lissajous:** نمای A-vs-B با زوم/کنترل هر دو محور + فاز قابل تنظیم زنده. (S)
- **SL-4 Sweep کامل:** exposure لیست-سویپ + حالت Step + Amplitude و Freq&Ampl. (S-M)
- **SL-5 Sequence حرفه‌ای:** advance modes (تا تریگر/منتظر تریگر — رویداد نرم‌افزاری) + پرچم Sync/Marker per step (روی خط دیجیتال خروجی قابل route). (M)
- **SL-6 ادیتور هارمونیک:** جدول مرتبه/دامنه/فاز → شکل‌موج (پیش‌نمایش زنده) — روی موتور expression. (S)
- **SL-7 مدولاسیون‌های تکمیلی:** DSB-SC · OSK · 3FSK/4FSK · QPSK (روی ModulatedSignal موجود). (S-M)
- **SL-8 Impedance/دامنه:** انتخاب بار 50Ω/Hi-Z/سفارشی + نمایش دامنهٔ صادق + رنج mVpp. (S)
- **SL-9 خانواده‌های موج:** پکیج‌های expression ویدئو (PAL/NTSC bars) · رادار (chirp/pulse-train) · پزشکی (ECG/EEG) · dual-tone — کتابخانهٔ رشدپذیر. (S)
- **SL-10 IQ generation:** انتخاب constellation (از ModulationMath: QAM/PSK/APSK) + نمادها/سمبل‌ریت → I روی DAC-A و Q روی DAC-B (زوج هم‌قاعده) — پاسخ ما به EasyIQ. (M)
- **SL-11 State/Profile store-recall:** دولت‌های نام‌دار + فایل波形/sequence (فرمت موجود recipe را extend). (S)
- **SL-12 خلاقیت — طیف‌کش:** رسم/ویرایش طیفهدف → IFFT → شکل‌موج قابل ادیت (انتقال ادیتور طیف یکتای ما به سمت تولید). (M)
- **SL-13 خلاقیت — زنده:** نوب‌های real-time (فرکانس/دامنه/فاز/فاز نسبی) حین پخش + drag-from-scope (کشیدن capture داخل ژنراتور یک‌کلیکی). (S-M)
- **SL-14 بسته‌بندی نویز-روی-حامل** (one-click: carrier+noise با SNR هدف) + پولیش نهایی بخش. (S)
- **SL-LAWS (موازی با هر راند):** قوانین §1 روی پنجره‌های Signal Lab اعمال و ممیزی می‌شوند (پایلوت روش جدید) — شامل LAW-C6 ضدبرخورد برچسب اگر به preview مربوط شود.

**Definition of "Signal Lab finished":** همهٔ SL-1..14 + ممیزی قوانین §1 روی پنجره‌های بخش + تست‌های بخش تحت LAW-T ممیزی‌شده + کارت دستی ENF سبز. بعد: ENF بخش بعدی را تعیین می‌کند.

## §5 THE TEST EPOCH (T — re-basing every test under LAW-T)

1. **T-0 (ممیزی):** سرشماری پروونانس همهٔ کیس‌های self-test — هر کیس declare می‌کند analog-sim / digital-sim / file؛ موارد بدون declare و مواردی که دیتایشان فرض صریح ندارد شناسایی می‌شوند (گزارش census).
2. **T-1 (بازسازی):** کیس‌های ناقص بر پایهٔ دیتای ممیزی‌شده بازنویسی + فیکسچرهای شبیه‌سازی استاندارد (آنالوگ نمونه‌برداری‌شدهٔ فرضی با پارامترهای declareشده؛ دیجیتال شبیه‌سازی‌شده با همان قرارداد wire).
3. **T-2 (تکرارپذیری):** دیتای تست از seed deterministic + مدارک mirror موجود.
4. زمان‌بندی پیشنهادی: **interleaved** — هر بخش که تحت روش جدید بسته می‌شود، تست‌های همان بخش هم‌زمان T-base می‌شوند؛ در پایان همهٔ بخش‌ها یک sweep کامل T. (تصمیم نهایی با ENF.)

## §6 ROADMAP METHOD (from R211 on)

Section-by-section: تحقیق → لیست گپ بخش → پیاده‌سازی راندبه‌راند (mirror-first + golden قبل از کد + LAWهای §1 در definition-of-done) → بستن کامل بخش (تست + کارت دستی) → بخش بعدی به انتخاب ENF. صف‌های عمومی MASTER_GAP_LIST_R210 (RF/PW/MC/…) سر جای خود محفوظ‌اند و در نوبت خودشان — بعد از بخش‌های تعیین‌شده — فراخوانده می‌شوند؛ قوانین §1 از همین لحظه بر همهٔ راندها حاکم است.
