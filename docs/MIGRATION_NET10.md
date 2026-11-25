# مهاجرت به .NET 10 — سند اجرایی (‏T-4، آغاز: B33)

**چرا الان:** مرگ‌های B30/B31/B32/B33 همه یک کلاس‌اند — خرابی heap کاشته‌شده + انفجار در GC خود CLR ‏(`find_first_object+0xea`، ‏دو بار با IP بایت‌به‌بایت یکسان) — و ویندوز او هیچ آپدیتی ندارد (‏CLR ‏4.8.9310.0 = آخرین نسخهٔ موجود برایش). همهٔ مظنوان باقی‌مانده داخل runtime ‏Framework زندگی می‌کنند. سفارش صریح او: «بیا بریم رو نسخه دات‌نت جدیدتر». ضمناً ‏**.NET 8 و 9 در ۱۰ نوامبر ۲۰۲۶ (یک ماه دیگر) می‌میرند؛ ‏.NET 10 LTS تا ۱۴ نوامبر ۲۰۲۸.** هدف: ‏`net10.0-windows`.

## ممیزی (کامل، grep روی کل سورس — B33)

| پروژه | امروز | WPF | بلوکرها |
|---|---|---|---|
| OcsFFT.Core | net472 (SDK-style) | نه | ۱) مسیر خواندن JSON با `JavaScriptSerializer` ‏(فایل‌ها: ‏Json.cs + CaptureAnnotations + DeepRecorder + LabTemplate + SelfTestCases) — در .NET 10 وجود ندارد؛ جایگزین: ‏**System.Text.Json که در خود .NET 10 هست** (قانون صفر-NuGet برقرار). ۲) ‏ScriptHost با کامپایلر درون‌بازی CodeDom ‏(csc) — در .NET وجود ندارد؛ ‏**Script Lab در مرحلهٔ A با feature-flag خاموش می‌شود** (اختیاری: بعداً با Roslyn). ۳) ‏`AppDomain.CurrentDomain.*` — همهٔ اعضای مصرفی در .NET 10 موجودند (تأیید در بیلد). |
| OcsFFT.Transport | net472 | نه | هیچ (پاک). |
| OcsFFT.Licensing | net472 | نه | هیچ پیدا نشد (تأیید در بیلد). |
| OcsFFT.Charting | net472 | بله | DLLهای SciChart فقط net462 در `libs/` — نسخهٔ net6.0 همان SDK را کنارش بگذار (اسناد SciChart: ‏بیلدهای net6.0 با .NET 10 سازگارند؛ ‏v8+ رسماً .NET 6 تا 10 را پشتیبانی می‌کند). |
| OcsFFT.App | net472 | بله | مصرف JavaScriptSerializer در LogicAnalyzerWindow (همان جایگزین) + WPF که خود .NET 10 دارد. |

**یادداشت B34:** ‏`HostIdentity.cs` روی net472 از `System.Management` درون‌بازی استفاده می‌کند — روی net10 همان ارجاع به پکیج NuGet ‏`System.Management` تبدیل می‌شود (مرحلهٔ B).

**بدون بلوکر:** ‏csprojها از قبل SDK-style هستند (فقط TFM عوض می‌شود)؛ ‏LangVersion در 7.3 می‌ماند (متغیرِ مهاجرت فقط runtime است، نه زبان)؛ ‏هیچ BinaryFormatter / System.Configuration / WinForms / System.Drawing / Registry / WCF در سورس نیست.

## مراحل (هر مرحله = کارت پذیرش با متر)

- **مرحلهٔ ۰ (ماشین او — کارت B45):** نصب .NET 10 SDK ‏(x64) + تأیید `dotnet --list-sdks` + ‏VS به‌روز (‏17.14+). اختیاری همین حالا: ‏کپی پوشهٔ `net6.0` از زیپ SciChart SDK به `libs/SciChart/SciChart SDK/Lib/net6.0/`. **✓ انجام شد (B47: ‏SDK 10.0.401 + 9.0.300 نصب).**
- **مرحلهٔ A (پایلوت بی‌UI):** ‏Core و Transport چندهدفهٔ `net472;net10.0` می‌شوند (اپ فعلی دست‌نخورده روی net472 می‌ماند و کار می‌کند)؛ مسیر net10 برای JSON با System.TextJson پشت `#if`؛ ‏Script Lab روی net10 خاموش. **پذیرش:** ‏`dotnet build -f net10.0` سبز روی ماشین او + خودتست ۲۸۶۶ سبز روی net10. **✓ بیلدها سبز شدند (B49: هر ۴ هدف — Core net472/net10.0، Transport net472/net10.0، صفر خطا)؛ خودتست روی net10 به پذیرش مرحلهٔ B وصل شد (خودتست داخل اپ اجرا می‌شود).**
- **مرحلهٔ B (کل اپ):** ‏Charting و App و Licensing به `net10.0-windows`؛ ‏رفرنس‌های SciChart به DLLهای net6.0. **پذیرش:** اپ روی .NET 10 بالا می‌آید + همان باتری. — **changeset لند شد (B40: ‏Licensing+Charting+App چندهدفهٔ opt-in پشت EnableNet10؛ رفرنس‌ها و payload SciChart per-TFM؛ متر = کارت B50: کپی DLLهای net6.0 از زیپ + یک بیلد).** **بیلد B50 او: Charting net10.0-windows سبز شد (DLLهای net6.0 از اول رد شدند — کپی‌اش درست بود)؛ اپ فقط ۴ خطای C# داشت که B41 پاسخ داد: ‏2×CS0104 (برخورد نام ThemeMode با System.Windows.ThemeMode جدید WPF → alias طبق الگوی خود کد) + 2×CS0246 (پنجرهٔ Script Lab → پوستهٔ صادقانهٔ خاموش روی net10).** **DLLهای net6.0 از آپلود خودش (زیپ ۲۵.۷MB) استخراج و به `Lib/net6.0/` مخزن منتقل شدند (همان الگوی net462) — تأیید استاتیک: هر ۴ نوع پروب موجود + نسخه دقیقاً 8.0.0.27737 = همان نسخهٔ اپ net472 او؛ مرحلهٔ C آزمون کنترل‌شدهٔ بی‌نقص می‌شود (همان SciChart، فقط runtime).** **(B43: آخرین کلاس خطای مرحلهٔ B بسته شد — پراپرتی آزمایشی جدید Window.ThemeMode با alias «AppTheme» دور زده شد؛ قانون C#: عضو ارثی بر using-alias غلبه می‌کند).** **(B44: اپ روی .NET 10 بالا آمد — پذیرش مرحلهٔ B؛ ۶ خطای خودتست = دو ریشه در مسیر JSON خواندن: literalهای NaN/Infinity Legacy که JSS می‌پذیرفت و STJ نه (→ قرنطینهٔ config سالم!) و شکل عددی int؛ هر دو تعمیر شد با اثبات الگوریتمی).** **(B45: ‏2858/2858 — پایان رسمی مرحلهٔ B؛ مرحلهٔ C آغاز شد: بنچ مرگ روی net10، کارت B53).** **(B46: حکم مرحلهٔ C افتاد — همان کلاس مرگ روی CoreCLR 10.0.12 هم رفت: ‏coreclr!plan_phase، همان ترد UDP، همان فتیل ~۲.۵ دقیقه؛ پس خراب‌کنندهٔ heap مستقل از runtime است — GC پیام‌آور است نه قاتل؛ مظنون اول = مسیر دادهٔ SciChart؛ ابزار بی‌سکت OCSFFT_CHART_SINK=off لند شد، کارت B54).** **(B47: جواب B54 آمد — «زنده ماند»: مقصر = مسیر دادهٔ SciChart ‏(تنها فراخوانی غیر-C# در مسیر قطع‌شده: ‏series.Clear+Append داخل SuspendUpdates)؛ مسیر رسم SciChart همان بنچ را گذراند؛ بازوی نرخ OCSFFT_CHART_SINK=slow لند شد — کارت B55).** **(B48: بازوی نرخ هم مرد — نرخ‌مستقل (انباشته): ‏۲ ingestion/ثانیه، همان plan_phase+0x164b بایت‌به‌بایت، مرگ ۰.۴ث بعد از settle پنجره؛ الگوی سه‌گانه: مرگ سوار گذارهای پنجره در نرخ ماکس است؛ بازوی پیلود drop + شاهد غیرمتناهی لند شد — کارت B56؛ دو باگ نمایشی او در T-11 ثبت شد).** **(B49: شکار بسته شد — بازوی drop زنده ماند → مقصر = پیلود Append؛ گزارش باگ SciChart نوشته شد (docs/SCICHART_BUG_REPORT.md)؛ بازوی سقف پیلود budget:N = کاندید safe-mode؛ شاهد غیرمتناهی اصلاح شد که فقط باکت‌های پُر را بشمارد — کارت B57).**
- **مرحلهٔ C (آزمون تعیین‌کننده):** همان بنچ نردبان + ژست خشن knob روی .NET 10. **اگر کلاسِ ExecutionEngineException با تعویض runtime بمیرد → runtime کل ماجرا بود. اگر زنده بماند → باغبان interop سمت SciChart/WPF است و D5/D1 فوری می‌شوند.** در هر دو حالت حکم قطعی است.

## منابع تحقیق (B33)

- SciChart — System Requirement FAQs: «SciChart WPF also supports .NET 6, .NET 7, .NET 8, .NET 9 and .NET 10 in version 8+» ‏(support.scichart.com, ‏101000516162).
- SciChart — System Requirements: «Libraries built for .NET 6.0 are forward-compatible with later .NET releases, including modern runtimes such as .NET 10» ‏(scichart.com/documentation/win/current).
- NuGet SciChart 9.1.0.29201: ‏دارایی net6.0-windows7.0 + net462؛ ‏net10.0-windows در سازگارهای محاسبه‌شده.
- چرخهٔ پشتیبانی: ‏.NET 8/9 → ‏2026-11-10؛ ‏.NET 10 LTS → ‏2028-11-14.
