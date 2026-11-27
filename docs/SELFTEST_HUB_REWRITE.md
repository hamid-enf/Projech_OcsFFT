# SelfTestHub — بازنویسی هرمی (piece-by-piece)

**وضعیت فعلی — 2026-11-27 — Branch `arena/ee7f588a-projech-ocsfft` HEAD `d37c75c`**

## چی شد و چرا سفید کردیم

- `SelfTestHost.cs` قدیمی (۸۰۳ خط، ۲۷۰ خط `RunCase` هاردکد در یک `RunAll`) باعث `CS0101: already contains a definition for 'SelfTestHost'` شد.
- ریشه: `OcsFFT.Core.csproj` با `EnableDefaultCompileItems=false` + `Compile Include **/*.cs` سه بار `AddItem SelfTestHost.cs` می‌ساخت (binlog id:11,21,31 → 657 به جای 656). بعدش `git mv SelfTest.cs → SelfTestHost.cs` و ۶۷۵۴ جای `SelfTest → SelfTestHost` اوضاع را بدتر کرد.
- روی دیسکِ `D:\Projech_OcsFFT` یک `OcsFFT_Solution - Copy` با `SelfTest.cs` قدیمی هم بود که `git status --ignored` نشان می‌داد.
- راه‌حل موقتِ `75aef59`: کل `SelfTest/**` را `Compile Remove` کردیم، همه‌ی `RegisterExternal`ها در `App.xaml.cs` / `SelfTestWindow` / `tests/Program.cs` کامنت شد، `Transport`/`Licensing`/`App` هم تست‌هاشان `Remove` شد — بیلد سبز با ۰ تست.

## فلسفه بازنویسی — برای ایجنت بعدی

> **این بخش بسته است — ایجنت بعدی نره روی فایلِ دیباگِ قبلی (`SelfTestHost.cs`) دست بزنه.**  
> `SelfTestHost.cs` قدیمی **خاموش** مانده (`Compile Remove SelfTest/**`) و فقط برای مرجع روی دیسک است.  
> هابِ جدید `SelfTestHub.cs` (۲۴۲ خط) جایگزینِ تمیز است.

### چرا Hub جدید دیباگ‌پذیرتر است

- **ثبتِ جدا، اجرای جدا:** تست‌ها با `SelfTestHub.Register(name, section, run)` ثبت می‌شوند، نه با ۲۷۰ خطِ هاردکد در `Host`.
- **هر کیس در `try/catch` جدا:** یک کیس کرش کند، بقیه قایم نمی‌شوند — لاگ می‌زند `▶ Section / Name` و `[FAIL] ... — UNCAUGHT: ...`.
- **سکشن = فایل:** هر سکشن یک فایل `SelfTestHub.Catalog.<Section>.cs` جدا دارد. با یک `Compile Include/Remove` یک سکشن کامل را روشن/خاموش می‌کنی — نیازی به پچِ `Host` نیست.
- **هرمِ ۵۰٪ واقعی:** اگر `CS0101` برگشت، فقط همان کاتالوگِ ۲۰تایی مقصر است، نه کل ۱۰۱ فایل.

## تیکه ۱ — انجام شد `d37c75c`

- `OcsFFT_Solution/src/OcsFFT.Core/SelfTestHub.cs` — هسته‌ی API: `SelfTestResult` + `SelfTestHub` (`Sections[13]`, `Register`, `RunAll`, `Check/CheckEqual/CheckThrows/Throws/Fail/Section` + `SectionFilterSnapshot`ها).
- هیچ کاتالوگی ندارد → `RunAll` می‌گوید `No cases registered yet — hub core only` و ۰ کیس برمی‌گرداند. بیلد سبز.

## تیکه‌های بعدی — به ترتیب (ایجنت بعدی از همین‌جا ادامه بده)

1. `SelfTestHub.Catalog.SignalLab.cs` — سکشن Signal Lab
2. `SelfTestHub.Catalog.Oscilloscope.cs`
3. `SelfTestHub.Catalog.FftSpectrum.cs`
4. `SelfTestHub.Catalog.LogicAnalyzer.cs`
5. `SelfTestHub.Catalog.CanBus.cs`
6. `SelfTestHub.Catalog.PowerMachines.cs`
7. `SelfTestHub.Catalog.AudioAcoustics.cs`
8. `SelfTestHub.Catalog.RfModulation.cs`
9. `SelfTestHub.Catalog.Automation.cs`
10. `SelfTestHub.Catalog.ConsoleSerial.cs`
11. `SelfTestHub.Catalog.CaptureSession.cs`
12. `SelfTestHub.Catalog.PlatformSystem.cs`
13. `SelfTestHub.Catalog.Sequencer.cs`

هر کاتالوگ:
- فقط `Register` می‌کند، هیچ `csproj` دستی لازم نیست — با `default glob` خودکار Include می‌شود.
- برای خاموش کردنِ هرمی، کافی است فایل را به `*.cs.off` تغییر نام دهی یا `Compile Remove` بزنی.
- هرگز `SelfTestHost.cs` قدیمی را `Include` نکن — `SelfTestHub` جایگزین است.

## قانون برای ایجنت بعدی

1. `SelfTestHost.cs` و کل `SelfTest/**` قدیمی را دست نزن — `Compile Remove` بماند.
2. تستِ جدید را فقط در `SelfTestHub.Catalog.*.cs` بنویس و با `Register` ثبت کن.
3. `App.xaml.cs` / `SelfTestWindow` / `Program.cs` که کامنت هستند، فقط وقتی `Hub` کامل شد با `SelfTestHub.RegisterExternal` (یا `Register`) برگردان.
4. هر تیکه را جدا کامیت کن: `feat(selftest): piece #N — Catalog.<Section>`.

— 2026-11-27 — arena-agent
