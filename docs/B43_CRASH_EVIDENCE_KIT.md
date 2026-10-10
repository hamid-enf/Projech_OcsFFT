# کیت شواهد کرش B43 — راهنمای گام‌به‌گام (‏R282at-B29b)

> **قانون این کیت:** اسم exe از سورس راستی‌آزمایی شده است: ‏`Enf.OcsFFT.App.exe`
> (از `<AssemblyName>` در ‏`OcsFFT.App.csproj`؛ تأییدشده با ‏`docs/BUILD.md`).
> سند z.ai و نسخهٔ اول کارت B43 می‌گفتند `OcsFFT.App.exe` — کلید با آن اسم
> **هیچ dump‌ای نمی‌نوشت و بی‌صدا شکست می‌خورد** (دقیقاً همان کلاس خطای خاموشی
> که این پروژه ممنوع کرده). چک #225 این قرارداد را پین کرده: اسم کلید WER
> باید با `AssemblyName` ‏csproj یکی باشد، وگرنه باتری قرمز می‌شود.

---

## گام ۱ — فعال‌سازی dump ‏(یک‌بار، ۲ دقیقه، بدون تغییر کد، بدون ریبوت)

### راه A (پیشنهادی): چهار خط در PowerShell ادمین

1. راست‌کلیک روی دکمهٔ **Start** → **Terminal (Admin)** (در ویندوز ۱۰: ‏**Windows PowerShell (Admin)**) → روی **Yes** کلیک کن.
2. این چهار خط را paste کن و Enter بزن:

```powershell
reg add "HKLM\SOFTWARE\Microsoft\Windows\Windows Error Reporting\LocalDumps\Enf.OcsFFT.App.exe" /v DumpFolder /t REG_SZ /d "C:\OcsFFT-Dumps" /f
reg add "HKLM\SOFTWARE\Microsoft\Windows\Windows Error Reporting\LocalDumps\Enf.OcsFFT.App.exe" /v DumpCount /t REG_DWORD /d 5 /f
reg add "HKLM\SOFTWARE\Microsoft\Windows\Windows Error Reporting\LocalDumps\Enf.OcsFFT.App.exe" /v DumpType /t REG_DWORD /d 2 /f
New-Item -ItemType Directory -Force -Path "C:\OcsFFT-Dumps" | Out-Null
```

3. راستی‌آزمایی — این را بزن:

```powershell
reg query "HKLM\SOFTWARE\Microsoft\Windows\Windows Error Reporting\LocalDumps\Enf.OcsFFT.App.exe"
```

انتظار: سه مقدار `DumpCount REG_DWORD 0x5` و `DumpFolder REG_SZ C:\OcsFFT-Dumps` و `DumpType REG_DWORD 0x2`. اگر هر سه آمدند، تمام است.

- **ریبوت لازم نیست.**
- **DumpCount=5 (نه ۱۰ که سند z.ai می‌گفت):** هر dump کامل تقریباً به‌اندازهٔ حافظهٔ پروسه است (چند صد MB تا ~۱.۵GB)؛ روی VM فضای دیسک گران است. ۵ کرش آخر نگه داشته می‌شود — کافی است.

### راه B: فایل آمادهٔ ریپو

بعد از `git pull` (یا اجرای `sync-workspace.bat`) روی همان ماشین ویندوزی، فایل
`tools/diagnostics/Enf.OcsFFT-WER-LocalDumps.reg` را **دابل‌کلیک** کن → ‏**Yes** به سؤال UAC و **Yes** به هشدار Registry Editor. همان سه مقدار را می‌نویسد.

### راه C: ‏regedit دستی (فقط اگر خواستی خودت ببینی)

1. ‏Win+R → تایپ `regedit` → Enter → ‏Yes.
2. این مسیر را در نوار آدرست برو: ‏`HKEY_LOCAL_MACHINE\SOFTWARE\Microsoft\Windows\Windows Error Reporting\LocalDumps`
3. راست‌کلیک روی `LocalDumps` → **New → Key** → اسمش را دقیقاً بگذار: ‏`Enf.OcsFFT.App.exe`
4. داخل آن کلید سه مقدار بساز:
   - **New → String Value** → نام `DumpFolder` → مقدار `C:\OcsFFT-Dumps`
   - **New → DWORD (32-bit) Value** → نام `DumpCount` → مقدار `5`
   - **New → DWORD (32-bit) Value** → نام `DumpType` → مقدار `2`
5. پوشهٔ `C:\OcsFFT-Dumps` را دستی بساز.

---

## گام ۲ — اجرا (مهم‌ترین شرط)

**exe را standalone اجرا کن — نه زیر Visual Studio.** زیر دیباگرِ وصل‌شده، ‏WER
هرگز dump نمی‌نویسد (دیباگر خودش exception را می‌گیرد و جلوی WER را می‌گیرد).

- مسیر: دابل‌کلیک روی `bin\Debug\net472\Enf.OcsFFT.App.exe` — ‏VS باز نباشد / attach نباشد، ‏WinDbg هم نه.
- این دقیقاً همان **سشن ۱ کارت B31** است — دو هدف با یک اجرا: ‏dump بومی + آزمونِ «بدون دیباگر». (یادآوری B31: تا امروز **همهٔ مرگ‌های شناخته‌شده زیر دیباگرِ وصل‌شده** رخ داده‌اند و یک بنچ EXE-تمیز هرگز اجرا نشده است.)
- بعدش همان سناریوی نردبان همیشگی.

---

## گام ۳ — بعد از کرش

1. پنجرهٔ «Enf.OcsFFT.App has stopped working» ظاهر می‌شود؛ **۳۰ تا ۶۰ ثانیه صبر کن** (نوشتن dump کامل روی دیسک زمان می‌برد) بعد ببند.
2. برو به `C:\OcsFFT-Dumps` → فایل‌هایی به شکل `Enf.OcsFFT.App.exe.12345.dmp` (عدد = شناسهٔ پروسه).
3. **چه بفرستی:** خود فایل dump بهترین است؛ ولی اگر انتقال فایل بزرگ سخت است، گام ۴ به‌تنهایی برای رأی اولیه کافی است.

---

## گام ۴ — ‏Event Viewer ‏(جای همان دو فیلد)

1. ‏Win+R → تایپ کن: ‏`eventvwr` → Enter.
2. در درخت سمت چپ: **Windows Logs → Application**.
3. در لیست وسط، نزدیک زمان کرش، دنبال ردیف **قرمز (Error)** بگرد که ستون **Source** آن **Application Error** است (‏Event ID = **1000**). ردیف‌های 1001 با Source=Windows Error Reporting هم مفیدند.
4. **دابل‌کلیک** روی آن → در تب **General** متنی مثل این می‌بینی:

```
Faulting application name: Enf.OcsFFT.App.exe, version: 1.0.0.0, ...
Faulting module name: ntdll.dll, version: ...
Exception code: 0xc0000374
Fault offset: 0x0000000000xxxxxx
```

5. **دو چیزی که لازم دارم:** مقدار **`Exception code`** و **`Faulting module name`**.
6. کل متن را کپی کن: راست‌کلیک روی event → **Copy → Copy Details as Text** — و در همان لاگی که می‌فرستی بگذار.

### میان‌بر بدون Event Viewer (یک خط PowerShell — ادمین هم لازم ندارد)

```powershell
Get-WinEvent -FilterHashtable @{LogName='Application'; Id=1000} -MaxEvents 3 | Format-List
```

۳ کرش آخر برنامه‌ها را با همهٔ فیلدها چاپ می‌کند — همان خروجی را کپی کن.

---

## معنِ کدها — رأی اولیه بین دو فرضیهٔ زنده

| چه می‌بینی | یعنی چه |
|---|---|
| `Exception code: 0xc0000374` | **heap corruption** — فرضیهٔ UIA/GC (سند z.ai، ‏H1) جلو می‌افتد |
| `0xc0000005` + ماژول گرافیکی (d3d11 / dxgi / درایور GPU / ‏Parallels) | فرضیهٔ رندر native (حکم B28) جلو می‌افتد |
| `Faulting module` = یکی از DLLهای SciChart | مستقیم‌تر از هر دو — خود کتابخانه |
| `Faulting module: unknown` یا خالی | کرش در کد native در حال انتشار — dump حیاتی می‌شود |

---

## ضمیمه — اگر WER روی VM غیرفعال بود

اگر بعد از کرش نه dump آمد و نه event: ‏Sysinternals **procdump** را دانلود کن و قبل از اجرای برنامه این را بزن (اسم درستِ exe!):

```powershell
procdump -ma -e 1 -x C:\OcsFFT-Dumps Enf.OcsFFT.App.exe
```

اولین exception را full-dump می‌کند. (این پچ از سند z.ai با نامِ درست.)

## ضمیمه — حذف تنظیمات (اگر روزی خواستی)

```powershell
reg delete "HKLM\SOFTWARE\Microsoft\Windows\Windows Error Reporting\LocalDumps\Enf.OcsFFT.App.exe" /f
```


---

## گام ۵ — تحلیل dump محلی (وقتی فایل *.dmp گرفتی)

فایل dump کامل (~1.7GB) از کانال چت رد نمی‌شود؛ به‌جایش **خروجی متنی تحلیلش** را می‌فرستی:

1. بعد از pull، در `tools\diagnostics` فایل **`analyze-dump.bat`** را دابل‌کلیک کن (همان dump جدید را خودش پیدا می‌کند؛ یا مسیر فایل را به‌عنوان آرگومان بده).
2. چند دقیقه صبر کن (آخرین مرحله کل heap را برای خرابیِ کاشته‌شده می‌گردد). علامت پایان: نوشته **DONE**.
3. فایل `C:\OcsFFT-Dumps\analysis-<اسم-dump>.txt` را بفرست — کوچک است.

این bat چه می‌کند: ‏cdb (ابزار رسمی دیباگ ویندوز) را پیدا می‌کند، سمبل‌ها را از سرور مایکروسافت می‌گیرد و چهار فرمان حکم را اجرا می‌کند: `!analyze -v` (حکم بومی: استکِ لحظهٔ مرگ)، `!pe` (شیء exception مدیریت‌شده — همان ExecutionEngineException)، `!clrstack` (استک مدیریت‌شدهٔ تردِ خطادار)، `!verifyheap` (بازرسی کل heap برای یافتن خرابی کاشته‌شده — همین یکی اسم subsystem باغبان را می‌گوید).

**اگر debugger پیدا نشد (نسخهٔ v2 پیام دقیق می‌دهد):** در PowerShell این یک خط را بزن: `winget install --id Microsoft.WinDbg -e --accept-source-agreements --accept-package-agreements` — یا از Microsoft Store برنامهٔ WinDbg مایکروسافت (رایگان ~۱۰۰MB). بعد Settings ← Apps ← ‏App execution aliases چک کن `cdbX64.exe` روشن باشد، و دوباره bat را اجرا کن (نسخهٔ v2 مسیر `%LOCALAPPDATA%\Microsoft\WindowsApps\cdbX64.exe` را می‌شناسد). راه جایگزین: ‏Windows SDK با گزینهٔ Debugging Tools for Windows — دانلود بزرگ‌تر.

**اگر خروجی مبهم بود:** خود فایل dump را می‌توان از طریق GitHub Release هم فرستاد (سقف فایل ۲GB است؛ اول zip کن) — فقط اگر لازم شد.
