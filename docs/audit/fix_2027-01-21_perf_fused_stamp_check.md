# پرفورمنس 2027-01-21 — فیوژن چک finite و مقایسه‌ی ماتریس در یک اسکن (FusedStampCheck)

## مکانیزم (یک پاراگراف)

در هر پاس main و march، دو اسکن O(N²) جدا اجرا می‌شد:
`StampNonFinite` (چک finite روی همه‌ی سلول‌ها و b) و
بعد `MatrixMatchesPrev` (مقایسه با تلرانس ‎1e-6‎). مرحله‌ی ۱
(`8b42e17`) میان‌بُر bit-equal را به حلقه‌ی مقایسه اضافه
کرد. مرحله‌ی ۲ (`FusedStampCheck`) این دو را در یک اسکن
واحد ادغام می‌کند: ترتیب پیمایش و معناشناسی witness دقیقاً
مثل `StampNonFinite` (‏`b[i]` در ابتدای هر سطر، اولین
سلول بد برنده است، Bad بر Mismatch مقدم است چون finite
قبلاً کامل چک می‌شد) و رأی مقایسه دقیقاً مثل قبلی (همان
تلرانس و میان‌بُر) — با این تفاوت که mismatch شناخته‌شده
دیگر early-exit نمی‌کند، چون چک finite باید کامل شود.
خروجی سه‌حالته: ‎0‎=match (reuse)، ‎1‎=differ (refactor)،
‎2‎=bad (همان break قبلی به retry-ladder در main و
abandon-pass در march). دم witness بدون تغییر به
`StampBadWitness` استخراج شد و بین هر دو مصرف‌کننده
مشترک است.

## نقشه نقاط مرتبط و رأی هر نقطه

| نقطه | فایل:خط | رأی | دلیل |
|---|---|---|---|
| سایت main (clip + factor) | Engine ~5212 | تغییر کرد | `stampChkMain` با prev درست (`_clipPrev`/`_matPrev`)؛ lazy-create ‏clipLu همان‌جا ماند |
| سایت march | Engine ~5489 | تغییر کرد | `stampChkMarch` با `_matPrev`؛ break روی chk==2 مثل قبل |
| `StampNonFinite`/`MatrixMatches*` | Engine 1474/9823 | بررسی شد، درست است | بدون caller ماندند (حذفشان در پاک‌سازی جدا؛ متد private بدون استفاده وارنینگ نمی‌دهد) |
| witness ‏`_matBad*` | `StampBadWitness` | تغییر کرد (استخراج) | بدنه verbatim منتقل شد؛ فیلدها و dump سطر عیناً |
| ترتیب Bad>...>Mismatch | `FusedStampCheck` | بررسی شد، درست است | finite در همان اسکن کامل می‌شود؛ بد در هر نقطه برگشت ۲ می‌دهد |
| ClipLu با total عوض‌شده | شاخه‌ی clip در main | بررسی شد، درست است | prev با طول ناهماهنگ ⇒ differ=1 ⇒ ساخت+factor مسیر قبلی |
| SelfTestها | مسیر Step پیش‌فرض | بررسی شد، درست است | رأی‌ها bit‌به‌بیت معادل‌اند؛ SelfTestهای solver دست نخورده |

## موازنه کناری (اعداد)

- پاس‌های match (اکثریت در march همگرا): دو اسکن کامل
  ‎O(N²)‎ ← یک اسکن. پاس‌های mismatch: قبلاً اسکن finite
  کامل + مقایسه‌ی early-exit؛ حالا یک اسکن کامل — تقریباً
  خنثی، چون early-exit مقایسه معمولاً چند سطر اول بود.
- ‏NaN در b یا a: همان witness و همان break قبلی.
- بدون تغییر در Factor/SetMatrix/Solve و شمارش‌ها
  (`FactorCalls`، `LastStepFactorSkips`) — باید در ران
  تأیید با 01-20/01-21 یکسان بماند.

## آنچه تغییر کرد

- `FusedStampCheck` + استخراج `StampBadWitness`؛ هر دو
  سایت تصمیم factor به رأی سه‌حالته وصل شدند (۶ جایگزینی
  asserted). tree-sitter صفر خطا.

## پیش‌بینی ابطال‌پذیر

- ‏`factor/substep` و نتایج تنظیم بدون تغییر (‎2.85‎ در
  RBOOST)؛ ‏`wall/substep` چند درصد پایین‌تر (حذف یک
  اسکن کامل O(N²) در پاس‌های match). اگر `FactorCalls`
  عوض شد ⇒ رأی‌ها معادل نیستند و باید برگردیم.
- تست bootstrap skip هنوز باز است: یک ران ×2/×5 برای
  تأیید armشدن skip لازم است (هر دو پچ امروز در ×1
  خنثی‌اند).
