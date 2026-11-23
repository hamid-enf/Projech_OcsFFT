# واحد G — ماسک، پنل آمار و pass/fail

منبع: `OcsFFT_Solution/src/OcsFFT.App/Views/OscilloscopeWindow.xaml.cs`
دامنه: ۱۵ متد · ۳۸۵ خط (`classify.py --unit G`)

| # | خط | نام | حکم | دلیل | شاهد |
|---:|---:|---|---|---|---|
| G-01 | 20806 | **`ParseMaskSegments` (۶۹ خط).** دروازهٔ متن ماسک — چهار عدد در هر خط. | **OK — دومین بهترین دروازهٔ فایل** | گارد **هفت‌شرطی** با شمارهٔ خط در هر پیام: تعداد فیلد، تجزیهٔ هر چهار عدد، `start < end`، `min <= max`، **ترتیب و عدم‌همپوشانی** با segment قبلی، و **پوچی** («define at least one segment»). و R667 یک نقص «حکم پوچ» را گرفته که در هیچ ممیزی دیگری دیده نشد: «a band no sample can wear is not a mask ... a green PASS over an empty band, which is the vacuous-verdict failure the mask is supposed to refuse». یعنی یک ماسک که هیچ نمونه‌ای نمی‌تواند بپوشد، **هر نمونه را بیرون** می‌دید و PASS سبز می‌داد. گارد حالا `\|t\| <= 1e9`، `\|v\| <= 1e12`، و `end - start > 0` را می‌سنجد. | خواندن کامل ۸۹ خط |
| G-02 | 21094 | **`FeedMaskVerdict` (۵۱ خط).** عملِ on-fail و گزارشش. | **OK — همان درس M-41، از قبل رعایت‌شده** | M-41 «قفلِ گزارشی که خودش را می‌شوید» بود. اینجا سه‌گانهٔ صریح: `saved` (صف شد، نام دارد) / `SaveCapture` خواسته شد اما `saved == null` («Capture save was not queued») / اصلاً نخواسته شد. کامنت دلیل را می‌گوید: «Insert the event before enqueueing. The worker can finish immediately; its completion may then fill in the filename on the UI thread, but **a queued/failed write is never called saved**». و `Stop(reason)` مسیر ذخیره‌شده را حمل می‌کند چون «Stop() owns the hint line, so a save would otherwise vanish the moment it stops». | خواندن کامل |
| G-03 | 20727 | **`MaskLibField` (۱۴ خط) + `WholeField` (۱۶ خط).** تجزیهٔ عدد و عدد صحیح. | **OK** | `MaskLibField` گارد `NaN`/`Infinity` دارد (خانوادهٔ K-01، نسخهٔ محلی) و پیام با **مقدار واقعی** و رنگ قرمز. `WholeField` در `-1` شکست می‌خورد و کامنت می‌گوید چرا **دوباره پیام نمی‌دهد**: «the parse message is already on the status line». **بلعیدن پیام وقتی پیام قبلی همان است، درست است.** | خواندن کامل هر دو |
| G-04 | 20443 | **`UpdateStatsPanel` (۱۰۷ خط — بزرگ‌ترین G).** گیت پنل آمار. | **OK** | گاردهای پیاپی: `_statsCells[0] == null` («panel not built yet»)، `DisplayMode != 0` ⇒ همه ردیف‌ها `BlankStatsRow` + «gate — (Y-T only)»؛ سپس `unavailable` flag که هر ردیف را با «در دسترس نیست» پر می‌کند. توجه: R282g یک **باگ گزارش‌شدهٔ کاربر** را حل کرده («متغیرهای ریاضی فیلدهاشون مقدار نمی‌گیرن» + «DMM Logger در trg کار نکرد») — پنل‌ها گروگان گیت مکان‌نما بودند که تا کاربر مکان‌نما نگذارد تباه است. | خواندن کامل + هر دو فراخوان |
| G-05 | 20551 | **`BlankStatsRow` / `HasMaskWindow` / `MaskScreenOffset` / `IsNonFinite` / `ClearMaskOverlay` (۵ تا ۱۵ خط).** | **OK** | همه توابع کوچک با گاردهای صریح؛ `IsNonFinite` یک helper **واحد** برای یک قانون است (همان `IsFinite` که I-08 ساخت، با نام منفی). | خواندن کامل هر ۵ |
| G-06 | — | **سرشماری: ۱۵ متد G.** ۶ ماسک-متن، ۴ پنل آمار، ۳ عمل on-fail، ۲ کمکی. | **سرشماری سالم** | `classify.py --unit G` | این سند |

---

## بستن واحد G — ۱۵ متد · ۳۸۵ خط

**صفر نقص، شش حکم.**

`ParseMaskSegments` دومین بهترین دروازهٔ فایل است، و R667 یک نقص
«حکم پوچ» را گرفته که در هیچ واحد دیگری دیده نشد: **ماسکی که هیچ نمونه‌ای
نمی‌تواند بپوشد، هر نمونه را بیرون می‌دید و PASS سبز می‌داد.** گارد
هفت‌شرطی حالا عرض صفر، بازهٔ غیرقابل‌دسترس و پوچی را رد می‌کند.

و `FeedMaskVerdict` همان درس M-41 را از قبل رعایت می‌کند: سه‌گانهٔ صریح
«ذخیره شد / صف شد / صف نشد»، با کامنت «a queued/failed write is never
called saved».

### تعهدهای راستی‌آزمایی

- نحو با tree-sitter: **۰ خطا**. آکولاد **۲۷۱۵ / ۲۷۱۵**.
- پوشش از `classify.py --unit G`.
