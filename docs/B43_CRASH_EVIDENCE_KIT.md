<div dir="rtl" align="right">

# کیت شواهد کرش B43 — گردآوری اختیاری و امن

> این راهنما گردآوری شواهد را آسان‌تر می‌کند، اما **رفع کرش یا تشخیص علت را تضمین نمی‌کند**. `error.txt` فعلی لاگ R282.486 است و تطبیق زمانی آن با رویداد ۲ نوامبر بدون تاریخ، timezone و PID قطعی نیست؛ فایل قدیمی هم‌نام و dump اکتبر جداگانه‌اند. [جزئیات R282.487](CRASH_STOP_EVIDENCE_2026-11-02.md).

**حریم خصوصی:** dump کامل می‌تواند چند گیگابایت و شامل داده‌های حافظه، مسیرها و اطلاعات خصوصی باشد؛ خروجی debugger هم ممکن است اطلاعات حساس داشته باشد. قبل از ارسال بازبینی کن. آن را در مخزن یا Release عمومی بارگذاری نکن. نگهداری پنج dump می‌تواند جایگزینی فایل قدیمی در همان پوشه را به همراه داشته باشد؛ فضای دیسک و نسخهٔ پشتیبان شواهد مهم را در نظر بگیر.

## گام ۱ — ابتدا دنبال dump موجود بگرد

اگر dump قبلاً فعال بوده، تنظیم مجدد برای رخدادی که گذشته لازم نیست. نام برنامه از `<AssemblyName>` در `OcsFFT.App.csproj` برابر **`Enf.OcsFFT.App.exe`** است. پوشهٔ قبلی پروژه `C:\OcsFFT-Dumps` و پوشهٔ پیش‌فرض WER، `%LOCALAPPDATA%\CrashDumps` را بررسی کن؛ محل سفارشی ممکن است فرق کند. نام و **زمان، PID و نسخه** را با رخداد مطابقت بده؛ تازه‌ترین dump لزوماً متعلق به این کرش نیست و PID قابل استفادهٔ مجدد است.

برای Event 1000 جدید، PID به‌شکل hex برابر `0xb89c` و در مبنای ده برابر `47260` است؛ زمان رخداد `2026-11-02T18:38:54Z` است. این عدد کمک جست‌وجوست، نه اثبات هویت فایل. از پوشه‌ها فقط فهرست بگیر؛ فایل‌ها را پاک نکن. اگر مطمئن نیستی، نام فایل، اندازه و زمانش را بفرست.

## گام ۲ — فقط اگر برای کرش بعدی dump لازم است

تنظیم **اختیاری، machine-wide و نیازمند Administrator** است. پیش از تغییر، اگر کلید زیر از قبل وجود دارد، مقادیر فعلی را یادداشت یا export کن تا در صورت نیاز قابل بازیابی باشند. به‌طور خودکار اجرا نمی‌شود و کرش گذشته را بازسازی نمی‌کند.

در PowerShell ادمین ۶۴بیتی در ریشهٔ ریپو، یکی از راه‌های زیر را انتخاب کن:

```powershell
# راه A: اسکریپت؛ full پیش‌فرض است، -Kind mini اختیاری است.
powershell.exe -NoProfile -ExecutionPolicy Bypass -File .\tools\diagnostics\Enable-CrashDumps.ps1
```

یا این چهار دستور را اجرا کن:

```powershell
reg add "HKLM\SOFTWARE\Microsoft\Windows\Windows Error Reporting\LocalDumps\Enf.OcsFFT.App.exe" /v DumpFolder /t REG_EXPAND_SZ /d "C:\OcsFFT-Dumps" /f
reg add "HKLM\SOFTWARE\Microsoft\Windows\Windows Error Reporting\LocalDumps\Enf.OcsFFT.App.exe" /v DumpCount /t REG_DWORD /d 5 /f
reg add "HKLM\SOFTWARE\Microsoft\Windows\Windows Error Reporting\LocalDumps\Enf.OcsFFT.App.exe" /v DumpType /t REG_DWORD /d 2 /f
New-Item -ItemType Directory -Force -Path "C:\OcsFFT-Dumps" | Out-Null
```

راه دیگر import فایل `tools/diagnostics/Enf.OcsFFT-WER-LocalDumps.reg` است؛ آن فایل **پوشه را نمی‌سازد**. می‌توان با `regedit` نیز کلید `HKEY_LOCAL_MACHINE\SOFTWARE\Microsoft\Windows\Windows Error Reporting\LocalDumps\Enf.OcsFFT.App.exe` را ساخت: `DumpFolder` از نوع **Expandable String Value**، `DumpCount` و `DumpType` از نوع DWORD با مقدار ۵ و ۲.

برای دیدن تنظیمات:

```powershell
reg query "HKLM\SOFTWARE\Microsoft\Windows\Windows Error Reporting\LocalDumps\Enf.OcsFFT.App.exe"
```

انتظار: `DumpFolder REG_EXPAND_SZ C:\OcsFFT-Dumps`، ‏`DumpCount REG_DWORD 0x5` و `DumpType REG_DWORD 0x2`. پس از تنظیم، با حساب عادی‌ای که برنامه را اجرا می‌کند از مجوز نوشتن آن پوشه مطمئن شو؛ اسکریپت ACL را تغییر نمی‌دهد. در صورت استفاده از مسیر دلخواه، آن مسیر را هم به تحلیل‌گر بده. Full dump شامل حافظه است و در موارد خرابی heap معمولاً از mini مفیدتر است، اما به‌تنهایی علت را ثابت نمی‌کند.

## گام ۳ — اجرای معمول و محدودیت WER

پس از آماده‌سازی، برنامه را در حالت عادی اجرا کن؛ **لازم نیست عمداً کرش را تکرار کنی**. دیباگر متصل می‌تواند exception را بگیرد؛ تنظیم automatic debugging برای application crash طبق مستندات WER مانع LocalDumps می‌شود. همچنین گزارش‌گر کرش سفارشی یا مجوز پوشه می‌تواند بر جمع‌آوری اثر بگذارد. پس نبود dump نه اثبات سلامت است و نه موفقیت تنظیم. برای مشخصات دقیق، [مستند Microsoft دربارهٔ LocalDumps](https://learn.microsoft.com/en-us/windows/win32/wer/collecting-user-mode-dumps) را ببین.

## گام ۴ — Event Viewer و لاگ هم‌زمان

‏Win+R → `eventvwr` → **Windows Logs → Application** → رویداد **Application Error** با ID 1000 در زمان موردنظر. در متن دنبال `Faulting module name`، ‏`Exception code`، ‏offset، نسخه، PID و زمان بگرد. Event 1023 ‏`.NET Runtime` و Event 1001 نیز اگر هم‌زمان‌اند مفیدند. ابتدا جزئیات خصوصی را بازبینی کن.

برای فهرست اجمالی (ممکن است رخداد برنامه‌های دیگر را هم نشان دهد):

```powershell
Get-WinEvent -FilterHashtable @{LogName='Application'; Id=1000} -MaxEvents 3 | Format-List
```

`0xc0000005` یعنی access violation؛ نام DLL محل مشاهده است و به‌تنهایی مقصر واقعی را تعیین نمی‌کند. کد، PID و offset سرنخ‌اند، نه stack یا اثبات فساد heap. فایل `crash-*.txt` مدیریت‌شده و لاگ `ocsfft-*.log` فقط اگر مربوط به **همان زمان و build** باشند مکمل‌اند. مسیر لاگ معمولاً `%APPDATA%\ENF\OcsFFT\logs` است؛ حالت portable می‌تواند فرق داشته باشد.

## گام ۵ — تحلیل محلی dump

اگر فایل مناسب موجود است و ابزار debugger را داری، از پوشهٔ ریپو:

```powershell
# نسخهٔ net10، صریحاً با مسیر dump مرتبط؛ خروجی در C:\OcsFFT-Dumps
.\tools\diagnostics\analyze-dump.bat "C:\OcsFFT-Dumps\Enf.OcsFFT.App.exe.47260.dmp" net10
# برای .NET Framework، آرگومان دوم net472 است.
```

بدون آرگومان، بات جدیدترین dump با نام همین برنامه در `C:\OcsFFT-Dumps` را انتخاب و **net10** فرض می‌کند؛ حتماً هویت آن را با رخداد کنترل کن. برای `net10` فرمان `.loadby sos coreclr` و برای `net472` فرمان `.loadby sos clr` انتخاب می‌شود. نخست `!analyze -v` و `.ecxr`/`kv` اجرا می‌شوند و بعد SOS؛ ممکن است نمادها، نسخهٔ صحیح SOS یا اتصال به سرور symbol لازم باشند. `!verifyheap` می‌تواند طولانی شود یا مثلاً وسط GC ناموفق بماند و به‌تنهایی مسبب را نام نمی‌برد. exit code صفر هم اثبات موفقیت همهٔ دستورها نیست؛ خطاها را در متن بررسی کن. برای SOS نسخهٔ .NET جدید، [راهنمای رسمی dotnet-sos](https://learn.microsoft.com/en-us/dotnet/core/diagnostics/dotnet-sos) را ببین.

اگر debugger موجود نیست، نصب آن اختیاری است: `winget install --id Microsoft.WinDbg -e --accept-source-agreements --accept-package-agreements` یا WinDbg مایکروسافت از Store. ابزار مسیر `%LOCALAPPDATA%\Microsoft\WindowsApps\cdbX64.exe` و مسیرهای معمول Windows Kits را بررسی می‌کند. اجرای واقعی، symbol و SOS باید روی همان ویندوز جداگانه تأیید شوند.

**اگر تصمیم به اشتراک گرفتی:** `C:\OcsFFT-Dumps\analysis-<نام-dump>.txt` را ابتدا از نظر اطلاعات خصوصی بازبینی کن؛ dump خام را فقط با رضایت و در کانال خصوصی مناسب ارسال کن. عدم ارسال به معنی توقف کار نیست؛ از شواهد موجود فقط نتیجهٔ محدود گرفته می‌شود.

## بازگردانی تنظیمات

مقادیر قبلی‌ای را که پیش از تغییر ذخیره کرده‌ای بازگردان. حذف کل کلید با `reg delete` هر تنظیم قبلی همان برنامه را هم حذف می‌کند و نباید خودکار یا بدون بررسی انجام شود.

</div>
