# واحد M — رویدادهای UI

**۹۵ متد / ۳٬۶۸۰ خط. در جریان.** بزرگ‌ترین واحد باقی‌مانده.

این واحد همان جایی است که واحد A بیشترین نقص را داشت (۱۲ از ۲۷): هر
رویداد یک دروازهٔ ورودی است، و دروازه‌هایی که از بیش از یک جهت باز می‌شوند
حالت را در بعضی جهت‌ها ریست می‌کنند و در بعضی نه.

## حکم‌ها

| # | خط | چه چیزی | حکم | چرا | چه چیزی این را تأیید می‌کند |
|---|----|---------|-----|-----|------------------------------|
| M-01 | 21790 | **`OnFullAutoSet` (۲۲۲ خط).** `_enable[ch]` بدون گارد null، در حالی که `CountEnabledChannels` همین گارد را دارد. | **OK** | `_enable` تنها یک تخصیص دارد: `new[] { Ch1Enable, Ch2Enable }` (L1664) از دو کنترل XAML که در `InitializeComponent` مقدار می‌گیرند. **صفر مسیر به null.** ناسازگاری شکل گارد، نه نقص | enumerate تنها تخصیص + مقایسه با `CountEnabledChannels` |
| M-02 | 21939 | **`OnFullAutoSet`: `catch (Exception) { }` خالی روی `CurrentStartRateCeilingHz`.** | **FIXED** | مقدار جایگزین `EnfDeviceOptions.RateCeilingHz` یک سقف **ثابت** است که هیچ‌یک از سه ورودی واقعی را نمی‌داند: سقف سیلیکون، تعداد کانال‌های فعال، و بودجهٔ لینک. پس جایگزین می‌تواند فقط **بالاتر** از حقیقت باشد — طرح بعدی رتی پیشنهاد می‌دهد که برد رد می‌کند. اکنون پرچم `ceilingKnown` و یک جمله در `note`: «the per-channel rate ceiling could not be read … may be higher than the board will accept» | مدل: سقف واقعی = min(سه ورودی)؛ fallback هیچ‌کدام را ندارد |
| M-03 | 22100 | **`OnAutoSet` (۱۴۱ خط).** وقتی `ChooseVdivIndexKeepingPosition` به سقف می‌خورد (`VdivValues.Length - 1`) و `cur` هم همان است، `moved == false` ⇒ `any` هرگز true نمی‌شود ⇒ گزارش می‌گوید «every trace is already inside the graticule and readable — nothing touched». | **FIXED** | مدل عددی، سه از سه حالت: سیگنال `[0..40000] V` روی ۵۰۰۰ V/div ⇒ `onHigh = 8.00 div` (خارج از ۳٫۵۵)، `clipped = true`، `moved = false` ⇒ گزارش «خوانا و دست‌نخورده». **معکوس حقیقت.** اکنون `overflowNote` و شمارندهٔ `overflowed`، و زنجیرهٔ چهارسطحی ternary به بلوک بازنویسی شد چون **نمی‌توانست** حالت «بعضی تنظیم شدند و یکی نشد» را بگوید | مدل سه‌حالتهٔ `ChooseVdiv` در برابر `±GraticuleHalfDivisions` |
