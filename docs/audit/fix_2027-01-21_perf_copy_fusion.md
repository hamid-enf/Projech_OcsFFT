# پرفورمنس 2027-01-21 — فیوژن کپی ماتریس (از داخل LU) + استفاده‌ی مجدد بافرهای skip

## مکانیزم (یک پاراگراف)

دو سربار مکانیکی در مسیر داغ: (۱) بعد از هر refactor،
اسنپ‌شات `_matPrev`/`_clipPrev` با خواندن دوباره‌ی آرایه‌ی
دوبعدی assembly ساخته می‌شد (`SavePrevMatrix`)، درحالی‌که
`DenseLu.SetMatrix` همان لحظه یک کپی تخت از همان ماتریس
داخل solver دارد و `Factor` آن را دست نمی‌زند (فقط
`_matrix→_lu` کپی می‌کند) — پس اسنپ‌شات می‌تواند یک
`Array.Copy` تخت از داخل LU باشد. متد افزوده‌ی
`DenseLu.CopyOriginalTo` همین را می‌دهد؛ `SaveFactoredMatrix`
و `SaveClipMatrix` حالا از solver می‌گیرند و `SavePrevMatrix`
حذف شد. (۲) `SkipEnsureBuffers` در هر arm موفق skip، ۱۷
آرایه تازه تخصیص می‌داد؛ حالا با همان الگوی موجود
`SkipZeroed` (استفاده‌ی مجدد + صفرکردن، دقیقاً مثل
accumulatorهای span) سایزبندی و صفر می‌شوند — محتوای
اولیه عین fresh allocation است و snapshot قبل از هر
خواندن بازنویسی می‌شود.

## نقشه نقاط مرتبط و رأی هر نقطه

| نقطه | فایل:خط | رأی | دلیل |
|---|---|---|---|
| `SaveFactoredMatrix` + callerهای main/march | Engine ~9949/5292/5520 | تغییر کرد | از `lu.CopyOriginalTo(_matPrev)`؛ مقادیر bit‌به‌بیت همان کپی قبلی (SetMatrix verbatim کپی کرده، Factor ‏`_matrix` را دست نمی‌زند) |
| `SaveClipMatrix` + caller | Engine ~9957/5269 | تغییر کرد | از `_clipLu.CopyOriginalTo(_clipPrev)` |
| `SavePrevMatrix` | Engine (حذف شد) | تغییر کرد | caller دیگری نداشت (grep سراسری) |
| `DenseLu.CopyOriginalTo` | Lab/Solver/DenseLu.cs ~225 | جدید (افزوده) | API افزوده؛ رفتار قبلی solver و تست‌هایش دست نخورده |
| `SkipEnsureBuffers` | Engine ~16522 | تغییر کرد | `SkipZeroed` per array؛ صفرشدن مثل fresh |
| `TheveninOhm` (ممیزی R6/R15) | Engine 6137/6331 | **بررسی شد، درست است — تغییری نشد** | callerها با گارد `RthOhm <= 0` فقط اولین ChooseStep هر ران را می‌سازند و Reset صفرش می‌کند؛ «۱۰ LU در هر Step» ممیزی با کد فعلی نمی‌خواند. تنها مسیر تکرار، برگشت ‎0.0‎ (هر دو رأس بی‌ردیف) است که قبل از کار سنگین return می‌کند |

## موازنه کناری (اعداد)

- اسنپ‌شات: قبلاً خواندن دوبعدی ‎O(N²)‎ از `a[r,c]`؛ حالا
  یک `Array.Copy` تخت. در پاس refactor (اکثریت پاس‌ها روی
  بوست) یک پاس کامل ‎O(N²)‎ حذف شد؛ Factor ‎O(N³)‎ دست
  نخورده.
- ‏`CopyOriginalTo` روی solver بدون SetMatrix: `_matrix`
  صفر است — ولی callerها فقط بعد از SetMatrix+Factor
  موفق صدایش می‌زنند (catch قبلی break می‌کند)؛ مثل قبل.
- بافرهای skip: طول‌ها تابع شمارش‌های ثابت per-run
  هستند؛ `SkipZeroed` در ناهماهنگی سایز allocation جدید
  می‌دهد.

## آنچه تغییر کرد

- `DenseLu.CopyOriginalTo` (افزوده)؛ `SaveFactoredMatrix`/
  `SaveClipMatrix` از LU؛ حذف `SavePrevMatrix`؛
  `SkipEnsureBuffers` روی `SkipZeroed`. tree-sitter هر دو
  فایل صفر خطا؛ 8 جایگزینی asserted.

## پیش‌بینی ابطال‌پذیر

- ‏`FactorCalls` و نتایج تنظیم بدون تغییر؛ `wall/substep`
  چند درصد دیگر پایین (حذف کپی دوبعدی در هر refactor +
  حذف churn آرایه‌های skip در حالت arm). اگر
  `FactorCalls` عوض شد ⇒ اسنپ‌شات از مسیر LU برابر
  نیست و باید برگردیم.
- صف بعدی: batch ترمال (سهم فقط ‎2–3%‎ — اولویت پایین)،
  و تست bootstrap skip با ×2/×5 از سمت کاربر (هنوز باز).
