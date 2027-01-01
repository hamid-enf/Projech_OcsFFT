# پرفورمنس 2027-01-21 — مسیر refactor ارزان‌تر: SetMatrixTrusted + حذف کپی در Factor

## داده‌ی راهنما (phSub لاگ 2027-01-21، نمونه‌برداری ۱ از ۱۶)

| بنچ | Stamp | Factor | Solve |
|---|---|---|---|
| LM2576-ADJ | ۲۲٪ | **۶۰٪** | ۱۸٪ |
| UC3843-fly | ۱۷٪ | **۶۷٪** | ۱۷٪ |
| MT3608 | ۲۴٪ | **۵۷٪** | ۱۹٪ |

Factor گلوگاه است؛ ولی داخل آن دو سربار مکانیکی هست که
با parity ریاضی حذف می‌شوند: اسکن اعتبارسنجی finite در
`DenseLu.SetMatrix` (انجین همین حالا finite بودن را در
`FusedStampCheck` تضمین کرده و chk==1 یعنی finite) و کپی
‎`_matrix→_lu`‎ در ابتدای `Factor` (وقتی _lu عیناً تازه
assemble شده). اصلاح: متد افزوده‌ی
`DenseLu.SetMatrixTrusted` (بدون اسکن validate؛ _matrix و
_lu در یک حلقه) + پرچم `_luCurrent` که Factor در صورت
true بودن کپی را skip می‌کند و خودش مصرفش می‌کند. هر سه
سایت refactor انجین (main/clip/march) به Trusted مهاجرت
کردند؛ مسیر سرد TheveninOhm همان SetMatrix معتبرساز
ماند. همه‌ی نویسنده‌های `_matrix` پرچم را مدیریت
می‌کنند: SetMatrix/SetEntry/SetComplexBlockMatrix پاک،
SetMatrixTrusted ست، Factor مصرف و پاک — ترتیب
SetComplexBlockMatrix در بازبینی پیدا و اصلاح شد (وگرنه
Factor روی _lu کهنه می‌افتاد).

## نقشه نقاط مرتبط و رأی هر نقطه

| نقطه | فایل:خط | رأی | دلیل |
|---|---|---|---|
| `SetMatrixTrusted` | DenseLu ~193 | جدید (افزوده) | چك ابعاد و state مثل SetMatrix؛ فقط validate-scan ندارد |
| پرچم `_luCurrent` | DenseLu ~94 + همه‌ی نویسنده‌ها | تغییر کرد | SetMatrix/SetEntry/SetComplexBlockMatrix=false، Trusted=true، Factor مصرف+پاک |
| `Factor` skip-copy | DenseLu ~323 | تغییر کرد | فقط وقتی _lu عین ماتریس تازه است؛ در غیر این صورت کپی قبلی |
| سایت‌های refactor انجین | Engine 5255/5275/5498 | تغییر کرد | هر سه پشت chk==1 ‏(`FusedStampCheck`) یعنی finite تضمین‌شده |
| `SetMatrix` معتبرساز + تست‌هایش | DenseLu/SelfTest | بررسی شد، درست است | دست نخورده؛ مسیر TheveninOhm و تست‌های NaN-throw سر جایشان |
| تلرانس reuse ‎1e-6‎ | `FusedStampCheck` eps | معوق با دلیل | شل‌کردن تلرانس (Newton یخ‌زده) تعداد factor را کم می‌کند ولی دقت/همگرایی را عوض می‌کند — نیازمند ران SelfTest از سمت کاربر، جدا از این پچ |

## موازنه کناری (اعداد)

- به‌ازای هر refactor: یک اسکن validate ‏O(N²)‎ دوبعدی و
  یک `Array.Copy` ‏O(N²)‎ حذف شد. Factor خالص
  ‎O(N³)‎ دست نخورده (سهم آن از زمان Factor با N=33:
  کپی‌ها ≲۱۵٪، N=59 کمتر).
- caller با SetMatrixTrusted که finite نداده باشد:
  NaN وارد Factor می‌شود — قرارداد متد صریحاً همین را
  می‌گوید و هر سه سایت انجین پشت چک finite هستند.
- ‏`Refactor()` فقط Factor است ⇒ پرچم را درست مصرف
  می‌کند (بعد از اولین Factor، _lu فاکتور است و
  _luCurrent=false ⇒ کپی بعدی انجام می‌شود).

## آنچه تغییر کرد

- `DenseLu.SetMatrixTrusted` + پرچم `_luCurrent` در هر پنج
  نویسنده/مصرف‌کننده؛ مهاجرت ۳ سایت refactor انجین.
  tree-sitter هر دو فایل صفر خطا.

## پیش‌بینی ابطال‌پذیر

- ‏`FactorCalls` و نتایج عددی بدون تغییر (همان ماتریس،
  همان فاکتور)؛ زمان Factor در `phSub` چند درصد
  پایین‌تر. اگر `FactorCalls` یا نتایج عوض شد ⇒
  پرچم در مسیری اشتباه مانده و باید برگردیم.
- صف بعدی با داده: آزمایش تلرانس reuse (نیازمند ران
  SelfTest کاربر)؛ batch ترمال کنار گذاشته شد چون
  سهم state فقط ‎2–3٪‎ است.
