# واحد E — رسم، محور، transform و چیدمان

**۸۵ متد / ۳٬۶۰۴ خط. در جریان.**

بزرگ‌ترین متد کل فایل اینجاست: `RenderRollingLiveView` (۴۳۱ خط). دامنه از
همان اول پهن گرفته شد — بزرگ‌ترین‌ها اول، به‌ترتیب نزولی.

## حکم‌ها

| # | خط | چه چیزی | حکم | چرا | چه چیزی این را تأیید می‌کند |
|---|----|---------|-----|-----|------------------------------|
| E-01 | 14154 | **`RenderRollingLiveView` (۴۳۱ خط) — کامل خوانده شد.** | **OK** | سه لایه‌ای سالم: دروازه‌های ورودی (muted/not-running/hold/locked) → قانون span → pin. هیچ مسیری بدون محافظ نیست | خواندن کامل ۴۳۱ خط |
| E-02 | 14279 | نگرانی: `slideMax` از `lookahead` می‌آید که «۱۷..۳۱ms فلاتر دارد»، پس `spanWidth` هر frame عوض می‌شود و `renderFence` spam می‌کند. | **OK — نگرانی رد شد** | جبر: `slide = min(W/8, max(la, 0.048, W/10))`. `la` فقط وقتی برنده است که `la > W/8`. برای `W < 384ms` یعنی `la > 48ms` — فلاتر ۱۷..۳۱ms هرگز نمی‌رسد | sweep ۶٬۵۹۷ ترکیب عرض پنجره × pull interval |
| E-03 | 14279 | همان sweep نشان داد `lookahead` **کاملاً مرده نیست**: ۱۳۳ ترکیب که `la` نتیجه را عوض می‌کند، همه در `W ∈ [384, ~400]ms`. | **OK — عمدی** | لاگ fence برای تشخیص همان وضعیت ساخته شده («the first render at the new window … the DONE line names survival»). ظاهر شدنش در حین stall **کارکرد** است نه spam | sweep دوباره با گام ریزتر دور `W/8` |
| E-04 | 13222 | `TryGetLiveEdgeX` دو بار در یک frame صدا زده می‌شود (L14460 و L14485). | **OK** | `O(کانال‌های فعال)` با یک فراخوانی چارت هر کدام. فراخوانی اول `_drawnSpanRightSeconds` را می‌سازد، دومی بعد از pin می‌خواند تا census «محوری که کاربر می‌بیند» را ثبت کند | کامنت R282at-B5 + خواندن هر دو صدازننده |
| E-05 | 8195 | `RedrawFrozenRecord` شاخهٔ triggered (۲۲۲ خط). نگرانی: حساب برش (`preOut = round(frac*(window-1))`، `start = pre - preOut`، دو کلمپ) می‌تواند `start` یا `preOut` منفی بدهد. | **OK** | هشت ترکیب مرزی مدل شد (record ۳..۱۰۰، pre ۰..۹۹، window ۵..۱۵۰): **۸/۸ سالم**. `record.Length < 2` قبل از تقسیم رد می‌شود، پس `record.Length - 1` صفر نمی‌شود | مدل پایتونی هر هشت حالت + خواندن ۲۲۲ خط |
| E-06 | 8213 | `_deepWindow[ch] = slice` بریده است اما `_deepWindowFullRate = true`. مصرف‌کننده‌ای که به `_deepWindow` به‌عنوان پنجرهٔ کامل تکیه کند، بریده می‌بیند. | **OK — منسجم** | `_frozenDrawnStart[ch] = start` جبران برش است و **۱۰ مصرف‌کننده** آن را می‌خوانند (`RunSearchScan` L15829، `ApplyDeepZoom` L4668، `_refAPre` L3555، XY L18676 و…). طراحی صریح: `_deepWindow` = کشیده‌شده، `_frozenRecord` = کل | grep همهٔ ۱۰ خوانندهٔ `_frozenDrawnStart` |
| E-07 | 8319 | شاخهٔ rolling: محور از `ringWindow` اما `_lastWindowT0` از `takeWindow`. دو طول برای یک پنجره. | **OK — عمدی و مستند** | محور = گراتیکول ۱۰ division؛ `_lastWindow*` = پنجرهٔ **داده**. در شاخهٔ triggered صریحاً می‌گوید «a record shorter than the window draws on a partial axis (the right side honestly empty)» | مدل: `retained 500` روی `ringWindow 1000` ⇒ محور کامل، داده نصف |
| E-08 | 4582 | `DrawZoom` (۱۹۲ خط). نگرانی: کانال با `FirstEnabledChannel()` انتخاب می‌شود اما `_deepWindow` را کانال تریگر پر می‌کند. | **OK** | `FirstEnabledChannel` اولین `ch` با `_sources[ch] != null` است، و `_deepWindow` هم برای همان مجموعه پر می‌شود (هر دو شاخه روی `_frozenRecord`/`_sources` حلقه می‌زنند) | خواندن `FirstEnabledChannel` + هر دو مسیر پرکردن |
| E-09 | 5156 | نگرانی: در triggered `_deepWindow[ch]` می‌تواند بریده (از `RedrawFrozenRecord`) یا کامل (از `DisplayTriggered`) باشد، و `fs` از `StaticWindowRateHz()` می‌آید. | **OK** | `StaticWindowRateHz` برای triggered دقیقاً `RetainedTriggeredGridRate(_frozenRecordRateHz, _activeSampleRate)` را برمی‌گرداند — همان که `RedrawFrozenRecord` با نام `frozenRate` استفاده می‌کند. یک نرخ، دو نام، صفر اختلاف | خواندن `StaticWindowRateHz` + مقایسه با `frozenRate` |
