# واحدهای N، F و O — SCPI، FFT، کالیبراسیون

منبع: `OcsFFT_Solution/src/OcsFFT.App/Views/OscilloscopeWindow.xaml.cs`
دامنه: ۱۷ متد · ۲۵۷ خط (`classify.py --unit N --unit F --unit O`)

| # | واحد | خط | نام | حکم | دلیل | شاهد |
|---:|---|---:|---|---|---|---|
| N-01 | N | 11548 | **`WaitNoThrow` (۶ خط) — `bool` که همیشه `true` است.** `catch (Exception) { return true; }` و timeout هم `true`. | **OK، با یادداشت** | بازگشت `bool` **صفر خواننده** دارد: هر سه فراخوان (`L11520`، `L11524`، `L11535`) مقدار را دور می‌ریزند و همه با `-1` (نامحدود) صدا زده می‌شوند، پس مسیر timeout اصلاً فعال نیست. کامنت GPT-F06 خودش قانون را می‌گوید: «treats a FAULTED task as exited — a crashed borrower is gone; it cannot borrow anymore». **`true` یعنی «کارگر تمام شد»، نه «موفق بود»** — و از آنجا که هیچ‌کس نمی‌خواند، هیچ گزارشی دروغ نمی‌گوید. یک API باقی‌مانده است، نه یک نقص. | هر ۳ فراخوان + کامنت |
| N-02 | N | 11604 | **`Identity` / `Clear` / `ChannelCount` (۴ تا ۶ خط).** | **OK** | `Identity` یک رشتهٔ ساختاری است؛ `Clear` **عمداً خالی** است با کامنت صریح: «v1: the engine's error queue is the clearable state; the scope keeps its configuration (a full *RST is a later round — documented, not silently half-done)». **این بهترین شکل یک `no-op` است: مستند، محدود، و صریح در مورد آنچه انجام نمی‌دهد.** | خواندن کامل |
| N-03 | N | 11650 | **`SetSampleRate` (بخشی از `ScopeScpiInstrument`).** مقدار `NaN`/`Inf`. | **OK — و مستند** | R19/V2 S6-04 دقیقاً همین را گرفته: «NaN/Inf/non-positive used to fall through the log-distance snap — Math.Log(NaN) is NaN, every comparison false, best stayed 0 — and the scope silently ran the LOWEST rung». حالا `ScpiException(-224)` پرتاب می‌شود. **همان نقص I-08، از قبل بسته، در یک شیء دیگر.** | خواندن + کامنت |
| N-04 | N | 11598 | **`GetChannelUnit` (۵ خط).** | **OK** | `Math.Max(0, Math.Min(AnalogInputCount - 1, channel1Based - 1))` — دو سر clamp، سپس `ChannelUnit(idx)` که خودش هم گارد `_chanCfg` دارد (K خانواده). | خواندن کامل |
| F-01 | F | 3021 | **چهار فوروارد چهارخطی به FFT.** `OnSelectTabFft` → `SelectOptionsTab(4)`؛ سه تای دیگر به `Handle*`. | **OK** | خانوادهٔ فوروارد که در M ۱۹ عضو و ۳ نقص داشت اینجا **صفر منطق** دارد — هیچ شرطی، هیچ انتسابی، هیچ تجزیه‌ای. نقص در فوروارد فقط وقتی ممکن است که منطقی قاچاق کند؛ این‌ها نمی‌کنند. | خواندن کامل هر ۴ |
| O-01 | O | 25264 | **`SyncScopeCalibrationUi` (۶۴ خط).** `_calUiUpdating = true` در `try`. آیا `finally` برمی‌گرداند؟ | **OK** | بله: `finally { _calUiUpdating = false; }`. و جزئیات دیگر هم درست‌اند: `_chanCfg` با `!= null` و هر عضو با `!= null`، `CalJumpButton` با گارد. | `try/finally` تأیید شد |
| O-02 | O | 25556 | **`TrySampleRawPinVoltsForCal` (۶۸ خط).** **بهترین الگوی `Try` در فایل.** | **OK — مرجع** | هر `return false` یک `error` **نام‌دار** می‌گذارد که هم می‌گوید **چه** شد و هم **چه** کرد: «Live calibration needs a running acquisition; stopped or retained windows cannot prove current settings. **Enter the measurement manually.**»، «Shorten the time window **or enter the measurement manually**»، «Reacquire and retry». و `double.IsNaN(meanCond) \|\| IsInfinity` را با شکست `TryCompleteFrontEndObservation` **یکی می‌کند** — دو راه شکست، یک پیام، و هر دو واقعاً همان معنا را دارند («نمونه‌ها قابل اعتماد نیستند»). | خواندن کامل |
| O-03 | O | 25799 | **`TryAutoTrimPa4Preconditions` (۴۶ خط).** **بهترین گارد در کل فایل.** | **OK — مرجع** | **یازده پیش‌شرط**، هر یک با دلیل نام‌دار و پسوند «no trim applied». و خط آخرش `return reason == null;` — **نه** `return true` با یک `reason` که ممکن است جا بیفتد. یعنی «موفق» **استنتاج** می‌شود از «هیچ دلیلی نبود»، نه ادعا می‌شود. این **دقیقاً برعکس** خانوادهٔ «گزارشی که به هیچ پیش‌فرض می‌شود» است. توجه: شرط `_deepWindow[0] != null && Length > 0` **رد** می‌کند — «a retained/deep window» — که درست است چون auto-trim پنجرهٔ rolling می‌خواهد. | خواندن کامل |
| O-04 | O | 25429 | **`SetCalStudioStatus` (۲۲ خط).** | **OK** | یک نویسندهٔ وضعیت با گارد `== null` برای هر کنترل و پیام نام‌دار. | خواندن کامل |
| Z-01 | — | — | **سرشماری: ۱۷ متد در سه واحد.** N ۹ (SCPI)، F ۴ (فوروارد)، O ۴ (کالیبراسیون). | **سرشماری سالم** | `classify.py` برای هر سه واحد | این سند |

---

## بستن واحدهای N، F و O — ۱۷ متد · ۲۵۷ خط

**صفر نقص در هر سه.** با این واحدها، شمار واحدهای بی‌نقص به **شش** می‌رسد
(B، H، K، N، F، O) — از ده واحد بسته‌شده.

### الگوی حاکم: کد کوچکِ کالیبراسیون، بهترین گاردهای فایل را دارد

سه گارد برتر این فایل، همه در واحد O و هر سه کوچک‌اند:

**`TryAutoTrimPa4Preconditions`** — یازده پیش‌شرط، هر یک با دلیل نام‌دار و
پسوند «no trim applied»، و خط آخر `return reason == null;`. این مهم‌ترین
خط است: «موفق» **استنتاج** می‌شود از «هیچ دلیلی نبود»، ادعا نمی‌شود. g
`TrySampleRawPinVoltsForCal` نادر است: هر شکست هم **چه** شد را می‌گوید و
هم **چه** باید کرد.

**`Clear()` در SCPI** — یک `no-op` که کامنتش می‌گوید چرا و چه زمانی
تکمیل می‌شود: «a full *RST is a later round — documented, not silently
half-done». **بهترین شکل یک کار نکرده.**

**درس: کیفیت گارد با اندازهٔ متد نسبت عکس دارد.** سه متد کوچک O (۲۲، ۴۶،
۶۸ خط) گاردهایی دارند که ۲۴۵ خطی `EvaluateMathAligned` فقط در کامنت
توضیحشان داده. **گارد از فضای بی‌خطر می‌آید، و کد کوتاه آن را دارد.**

### `WaitNoThrow` — و تفاوت بین «API باقی‌مانده» و «گزارش دروغ»

`WaitNoThrow` همیشه `true` برمی‌گرداند، و در ممیزیِ M این **قطعاً** یک
نقص بود. اما اینجا نیست، و دلیلش دقیق است: **صفر خواننده** دارد. سه
فراخوان، هر سه مقدار را دور می‌ریزند، هر سه با `-1` (نامحدود).

`true` یعنی «کارگر تمام شد»، نه «موفق بود» — و این را کامنت GPT-F06
صریح می‌گوید («a crashed borrower is gone; it cannot borrow anymore»).
**یک گزارش دروغگو، گزارشی است که کسی می‌خوانَد.** این یکی خوانده
نمی‌شود.

### تعهدهای راستی‌آزمایی

- نحو با tree-sitter: **۰ خطا**. آکولاد **۲۷۱۵ / ۲۷۱۵**.
- پوشش از `classify.py` برای هر سه واحد.
- **صفر تغییر کد در N، F و O.**
