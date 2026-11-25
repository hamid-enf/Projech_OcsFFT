# واحد Q — حالت‌های capture و lossless

منبع: `OcsFFT_Solution/src/OcsFFT.App/Views/OscilloscopeWindow.xaml.cs`
دامنه: ۱۵ متد · ۴۸۸ خط (`classify.py --unit Q`)

| # | خط | نام | حکم | دلیل | شاهد |
|---:|---:|---|---|---|---|
| Q-01 | 26431 | **`RetireLosslessLeg` (۶۹ خط) — `catch (Exception) { held = 0; }`.** پنجمین `catch` خالی خانواده. | **OK — همان شرط دوگانهٔ H-05** | کامنت قانون را می‌گوید: «A store that cannot report holds nothing we could save, so it is dropped rather than carried forever». و دو شرط برقرار است: (۱) `Report().Retained` یک **بازبینی** است، (۲) نگه‌داشتن store ای که فایلش خواندنی نیست فایده‌ای ندارد و **رهایش کار درست است**. توجه: `held = 0` هم **محافظه‌کارانه** است — store را نگه نمی‌دارد، که جهت ایمن است (نمی‌تواند داده‌ای را که نیست ادعا کند). | خواندن کامل |
| Q-02 | 27021 | **`OpenCaptureCsv` (۷۱ خط).** ورودی فایل — پرخطرترین مسیر Q. | **OK — مرجع** | `PostHint` **تفکیک صریح** می‌کند بین دادهٔ واقعی و حدس: «rate read from the file's header» در برابر «the file carries no header, so it was placed at the dial's current rate». **این دقیقاً قانون «یک ثابت، یک اندازه‌گیری نیست» است** — و اینجا هر دو مورد **نام برده می‌شوند**، نه فقط یکی. و `catch (Exception ex)` هم `PostHint` می‌دهد و هم `Log.Info` — دو مسیر، هر دو صدا. | خواندن کامل |
| Q-03 | 26431 | **`_finishedGate` (قفل) و `FinishedSnapshot`.** آیا قفل روی I/O گرفته می‌شود؟ | **OK — بهترین استدلال قفل فایل** | کامنت دقیقاً می‌گوید چه چیزی قفل است و چه چیزی نیست: «It is held for list copies only -- never across a Report() or any I/O -- so the UI beat cannot be delayed by a slow disk». `FinishedSnapshot` کپی می‌گیرد و برمی‌گردد؛ مصرف‌کننده روی کپی کار می‌کند. **و `_finishedCaptures` «هرگز جمع نمی‌شود»**: «One entry per channel, replaced when a new run starts -- never accumulated, so a session that runs a hundred times holds one recording, not a hundred». این همان نقص «فهرستی که خودش را باد می‌کند» است، از قبل بسته. | خواندن کامل + `_finishedGate` |
| Q-04 | 26342 | **`AttachLosslessToSources` (۵۹ خط).** | **OK** | `try/finally` با `_losslessAttachBusy = false` — پرچم در همهٔ مسیرها برمی‌گردد. نام‌گذاری فایل با `stem + "_" + (i+1)` وقتی چند tap هست، پس هیچ فایلی روی دیگری نوشته نمی‌شود. | خواندن کامل |
| Q-05 | 26678 | **`RunCaptureWrite` / `WriteCaptureCsv` / `WriteCaptureBin` (۳۵+۳۱+۳۲ خط).** نوشتن فایل. | **OK** | R742d رشد آرایه را با **عدد** توجیه می‌کند: «A List for 134 million entries allocates, doubles and recopies its way to ~2.7 GB of traffic for 1 GB of samples». هر سه مسیر `catch` نام‌دار + `PostHint` دارند. | خواندن کامل هر سه |
| Q-06 | 26831 | **`BuildLosslessDiskPath` (۱۷ خط) و `CapturesToSave` (۲۱ خط).** | **OK** | `CapturesToSave` همان گارد مسابقه‌ای است که R742e در `ExportCapture` (I-04) توضیح داده: «takes the gate and is the only thing allowed to look». | خواندن کامل |
| Q-07 | — | **سرشماری: ۱۵ متد Q.** ۶ چرخهٔ عمر capture، ۴ نوشتن فایل، ۳ خواندن، ۲ وضعیت. صفر `File.Write` بدون `try`، صفر `catch {}` بدون توجیه، صفر قفل روی I/O. | **سرشماری سالم** | `classify.py --unit Q` | این سند |

---

## بستن واحد Q — ۱۵ متد · ۴۸۸ خط

**صفر نقص. مرجع‌ترین واحد فایل.**

`OpenCaptureCsv` تفکیک صریح می‌کند بین **دادهٔ واقعی** و **حدس**: «rate read
from the file's header» در برابر «the file carries no header, so it was
placed at the dial's current rate». این قانون چهارم است («یک ثابت، یک
اندازه‌گیری نیست») — و اینجا **هر دو مورد نام برده می‌شوند**.

و `_finishedGate` بهترین استدلال قفل فایل را دارد: «held for list copies
only — never across a Report() or any I/O — so the UI beat cannot be
delayed by a slow disk». قفل روی I/O در M سه بار موضوع نقص بود؛ اینجا
صریحاً بیرون از آن است.

پنجمین `catch` خالی هم اینجاست (`held = 0`) و **درست است**، چون
`Report().Retained` یک بازبینی است و رها کردن store ای که فایلش خواندنی
نیست، جهت ایمن است.

### تعهدهای راستی‌آزمایی

- نحو با tree-sitter: **۰ خطا**. آکولاد **۲۷۱۵ / ۲۷۱۵**.
- پوشش از `classify.py --unit Q`.
