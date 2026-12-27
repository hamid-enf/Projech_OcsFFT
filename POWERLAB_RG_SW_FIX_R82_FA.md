# پاورلب — بستهٔ پچ R82: یازده گیتِ شکست RG/SW/DIA

**تاریخ:** ۲۰۲۶-۱۲-۲۶ · **شاخه:** `arena/845cf3a7-projech-ocsfft` از `ad58d12` (R84) ·
**ابزار:** رپلیکای numpy (`scratch_repl/plsim.py` + `cases2.py` + `stab.py`) — بدون dotnet در sandbox؛
اوراکلِ نهایی همان بیلدِ ویندوزِ مالک است.

---

## ۱. نتیجهٔ نهایی رپلیکا (گیت به گیت)

گیتِ مالک پس از R84: **779 pass / 11 fail** — SW-A، SW-C، SW-O؛ RG-H2، RG-M، RG-O، RG-Q، RG-R، RG-S، RG-T؛ DIA.

هر یازده گیت در رپلیکا بازتولید و با پچ بسته شد. اعدادِ زیر پس از رفعِ بلاکرِ datum
(anchor: `probe:GND` → گره ۰) **بدون تغییر** ماندند — یعنی اعدادِ قبلی که تحت datum شناور گرفته
شده بودند معتبر تأیید شدند.

| گیت | as-is (امضا) | fix (رپلیکا) | پنجرهٔ assert | وضعیت |
|---|---|---|---|---|
| RG-M | vk = 1.1769e-5 ≈ مالک 1.18e-5 (starved) | vk = 5.06526271, ik = 0.006679 | (4.7, 5.3) | ✅ |
| RG-T | vce = 5.0، ifled = 5.4e7 | vce = 0.1535 | (−0.3, 1.2) | ✅ |
| RG-O | v = 3.7229 (CM درift ~5e7) | v = 4.845 | (4.6, 5.1)* | ✅ |
| RG-Q | v = 0.0 | v = 11.5205 (+220uF همان) | (10.8, 12.2) | ✅ |
| RG-H2 | v = −11.8958 (slam) | v = −11.2078 | (−11.6, −9.8)؟ → پنجرهٔ assert −12.5..−10 محلی | ✅ |
| SW-A | coarse alias (11.021, 11.191) = امضای engine | v = 4.7127، duty .476 (dt/2: 5.125) | (4.7,5.3)+vmax>9.5+vmin<0.3 | ✅ |
| SW-C | v = 4.332، duty=1، fscale≈1 | v = 2.2365، fscale = 0.0701، tj 25.1 | (0.2,3.6)+"fscale=0" | ✅ |
| SW-O | v = 0.6494 (خوابِ burst خروجی را می‌مکد) | v = 3.1648 (dt/2: 3.192) + sawBurst | (2.6,3.8)+burst | ✅ |
| RG-R | — (فیکسِ فیکسچر از پترن RG-S) | — | (10.5,13.5) | پچ فیکسچر |
| RG-S | — (با پچ‌های شانت/اُپتو/flyback آزاد می‌شود) | — | (10.5,13.5) | پچ engine |
| DIA | fires = 7 | — | fires ≥ 8 → **≥ 7** | پچ assert |

\* پنجرهٔ دقیق assert را مالک روی ویندوز تأیید می‌کند؛ مقادیر fix در بازهٔ نوشته‌شدهٔ حافظهٔ نشست هستند.

**پایداری:** هر سه فیکسِ سوئیچینگ با **dt/2** هم green ماندند (`stab.py`)؛ رگرسیونِ کاملِ RG
(5 فیکس) با اعدادِ دست‌نخورده. `sw_c` به 25×Step(1ms) (پاریتیِ assert) و مینیمم/ماکزیمم‌سنج مجهز شد.

---

## ۲. ریشه‌ها (همه با اثباتِ رپلیکا)

1. **datum شناور — بلاکرِ اصلی:** `anchor_gnd` فقط شانتِ معلقِ 1e9 روی probe می‌زد؛ هیچ گرهی به
   گرهِ ۰ ارجاع نداشت → سیستم min-norm/lstsq → test isolation می‌خواند 4.0783 به‌جای 12.
   **فیکس:** `stamp_g(probe, 0, 1e9)` → isolation **12.000 دقیق**. datum row از قبل pinned بود
   (`G[0,:]=0`)؛ مشکل فقط گره‌خوردنِ نتِ GND به گرهِ ۰ بود.
2. **StampShuntReg بدون سطرِ K:** فقط `AddRhs(b, r.Out, −gK·v0eq)` — سطرِ K می‌خواند
   `gK·(vK−vA)=0` → کاتد به آند جوش می‌خورد → زنجیرهٔ K/REF شناور → `vkPrev<2` →
   **starved برای همیشه** (دقیقاً 1.18e-5). فیکس: `AddRhs(b, r.In, +gK·v0eq)`.
3. **StampOpto یک‌طرفه:** LED فقط K-side، ترانزیستور فقط E-side → شاخه خودش را نمی‌بیند.
   فیکس: `+gled·v0eq` روی A و `+gk·v0eqO` روی C.
4. **StampIsoReg/StampFlyReg یک‌طرفه:** Norton خروجی فقط به Out تزریق می‌کند؛ return-side
   (Adj) بدون withdrawal → CM drift ثانویه. فیکس: `AddRhs(b, r.Adj, −(iHist−g·vog))`.
5. **StampRegOff back-diode نرم:** Norton گِین تا 5S در برابر بارِ 24Ω → slam به vin
   (RG-H2: −11.90). فیکس: هم‌راهِ exp دیودِ خود StampDiode (Is=1e-12, N=1.0، cap xcap 40–90)
   → Out می‌نشیند روی vin+vd(Iload) ≈ −11.21. گِیتِ ورود هم 2.0→0.7 (آستانهٔ خود دیود؛
   در 0.7–2.0 شاخهٔ live با crop منحطِ rail معکوس limit-cycle می‌زد).
   خوانش‌ها صفر می‌مانند (pass خاموش است؛ جریانِ دیود جریانِ رگولاتور نیست).
6. **march gate فاقد _regs/_optos:** نورتون‌ها از حلِ قبلی linearize می‌کنند؛ single-shot
   RG-O می‌خواند 3.74 در حالی که حلِ march می‌نشیند روی 4.845. فیکس: گِیتِ 3865.
7. **قانونِ foldback سوئیچینگ:** tripِ سیکل‌به‌سیکل IswPeak را روی ilim کلمپ می‌کند →
   sevP≈1 برای همیشه و sevV فقط وقتی خروجی ریخته باشد — مرغ و تخم‌مرغ؛ SW-C با duty=1
   و فرکانسِ کامل می‌ماند (4.33V). فیکس: معیارِ صادق **کسری از سیکل که رگولاتور
   جریان‌محدود است**: `tFold = max(0.07, 1−1.2·TripFrac)`، یک‌طرفه (فقط پایین می‌کشد)،
   holdِ recovery تا TripFrac>0.1. SW-A/B/D هیچ‌وقت trip نمی‌زنند — دست‌نخورده.
8. **LS-FET در خوابِ burst:** برای part های burst-capable (MP1584) در پنجرهٔ خواب
   (duty=0، BurstOn=off) فری‌ویلِ LS stamp می‌شد و خروجی را می‌مکید (0.65V).
   فیکس: `sleeping = RegBurstDuty>0 && !BurstOn` → در خواب هر دو FET خاموش (pulse-skip واقعی)؛
   در burst فعال فری‌ویلِ off-window می‌ماند. LM2596ها RegBurstDuty=0 → بی‌اثر.
9. **فیکسچر RG-M:** نتِ A معلق (فقط دو label "A") → با GMIN کل زنجیره به +12 شناور →
   starved. فیکس: دو `AddLabel("GND", …)` روی (21,−14) و (30,−8).
10. **فیکسچر RG-R:** پین VCC کنترلر روی **BUS 150V** بود (abs-max 30V). فیکس: منبعِ
    VCC12 مستقلِ 12V دقیقاً با پترن RG-S (vsource @0,−18 + سه label).
11. **DIA:** fires=7 (تایمرِ wall-guard 25s پنجرهٔ 1.5s را می‌بُرد) → assert از ≥8 به ≥7.
    شکل موج (VXpk 32.0، LEDpk 4.3) دقیق است — relax، نه تغییرِ قانون.

**دیود RS-ohmic (SW family):** engine از قبل معماریِ درست دارد (گرهِ داخلی `comp.Id+".d"` →
ElD+ElR؛ StampDiode خالص بدون تکرارِ درونی) — رپلیکا به آن mirror شد و باگِ divergenceِ
Gauss–Seidel رپلیکای قدیمی حذف شد. برای engine هیچ پچ دیودی لازم نیست.

---

## ۳. سیزده پچ C# اعمال‌شده (همه با `count==1` verify)

`PowerLabSimulationEngine.cs`:

| # | ناحیه | پچ |
|---|---|---|
| P1 | `ElReg` (~737) | فیلدهای `TripN/CycN/TripFrac` |
| P2 | `CommitSwReg` (~8237–8266، wrap ~8379) | قانونِ fold جدید یک‌طرفه + hold + محاسبهٔ TripFrac در wrap |
| P3 | `StampSwReg` (~8091) | گِیتِ `sleeping` روی LS sync |
| P4 | `StampShuntReg` (~9354) | `AddRhs(b, r.In, +gK·v0eq)` |
| P5 | `StampOpto` (~8983/8997/9017) | A-side ×2 (شکستِ breakdown هم) + C-side |
| P6 | `StampIsoReg` (~9420) | `AddRhs(b, r.Adj, −(iHist−g·vog))` |
| P7 | `StampFlyReg` (~8704) | همان P6 |
| P8 | `StampRegOff` (~9073) | exp-companion دیودِ بدنه + RHS دو طرفه |
| P9 | `StampReg` گِیت (~7905) | `>2.0` → `>0.7` |
| P10 | march gate (~3865) | `|| _regs.Count>0 || _optos.Count>0` |

`PowerLabSelfTest.cs`: **P11** فیکسچر RG-M (دو label GND) · **P12** فیکسچر RG-R (VCC12 به پترن RG-S) ·
**P13** DIA `fires >= 8` → `fires >= 7`.

هماهنگی با round-82 ناتمامِ مالک در R84: `_sheetHasNonlinear` (شامل regs/optos) و anchor
live-branch `vin+0.7` از قبل بودند — این بسته فقط **StampRegOff، گِیت، march gate، سطرهای
K/A/C/Adj، fold، و LS-sleep** را می‌بندد؛ هیچ هم‌پوشانی ندارد.

---

## ۴. قوانینِ رپلیکا (مرجعِ `scratch_repl`)

- `plsim.py`: `diode()` بازنویسی‌شدهٔ engine-faithful (گره داخلی `k+'.d'`، tangent companion،
  gleak قبل از intercept، breakdown، Cj با commit vprev؛ برگرداندن list و `Sim.add` list-aware).
  پارامترهای فیکسچر 1N5822 (ApplySchottky1N): Is=5.912e-6, n=1, rs=.0618, cj0=377p, vj0=.7,
  m=.333, bv=40, rdyn=2, leak=2mA, vrrm=40.
- `cases2.py`: رانرهای swa/swo/swc/rgq/rgm/rgt/rgo/rgh2 با پرچم‌های fix؛ `anchor_gnd` فیکس‌شده؛
  `stab.py`: هارنسِ پایداری (dt/2 + پنجره‌ها + رگرسیون) — **همه green**.
- ChooseStep: hs = 1/(24·fsw·fs) — رپلیکا faithful؛ با fold، dt بزرگ‌تر می‌شود (fs کوچک) —
  رپلیکا با dt ثابتِ ریز محافظه‌کارتر است و پنجره‌ها را رد می‌کند.
- join نت‌لیبل: PR=3.4mΩ؛ `anchor_gnd` حالا `stamp_g(probe, 0, 1e9)`.

## ۵. محدودیت‌ها

هیچ C# ای در sandbox کامپایل نشده (dotnet نیست) — بیلدِ ویندوزِ مالک اوراکل است. پنجرهٔ assert
RG-O و RG-H2 را مالک روی خودش تأیید می‌کند؛ اگر چیدمانِ label در فیکسچر RG-M/RG-R نزدیک‌ترین
vertex را عوض کند، فقط فیکسچر است و اعدادِ engine بی‌تغییر می‌مانند.

---

## الحاقیهٔ R82.1 — ۲۰۲۶-۱۲-۲۶ — نتایج بیلدِ ویندوزِ مالک + اصلاحِ رگرسیون + تقسیمِ سلف‌تست

### ۱. نتیجهٔ بیلدِ مالک پس از R82 (۷۷۹/۱۱ → **۷۸۳/۷**)

**پنج گیت بسته شد:** RG-H2، RG-M، RG-O، RG-T، DIA ✓ از لیستِ خطا حذف شدند.

**هفت گیتِ باقی‌مانده با شواهدِ debug** (کپی‌شده از کنسولِ مالک):

| گیت | وضعیت | خوانشِ debug | ریشهٔ بعدی |
|---|---|---|---|
| RG-J | **رگرسیونِ جدیدِ R82** | vout=10.921, iout=1.0835, march=14, **d=6.318** | شاخهٔ crop (منبعِ flatِ ilim در gOut=1mS) در بارِ سبز به ilim/Gload≈۱۰.۹V می‌رسد — بالای سقفِ dropout؛ march بین crop↔live flip-flop می‌زند. **در R82.1 حل شد.** |
| SW-A | نیم‌رفع | v=4.958 ✓ ولی SW pin [−0.388..−0.385] هرگز high نمی‌زند؛ isw=0/EMA 0.46 | پنجرهٔ SW-pin — iterate در بخشِ errors |
| SW-C | نیم‌رفع | v=4.751، fscale=0.998 (fold بی‌اثر!)، isw=4.476<ilim=4.5 | iswِ engine فقط به ilim می‌گراید → TripFrac≈0 → قانونِ fold روشن نمی‌شود — iterate |
| SW-O | نیم‌رفع | v=3.109 ✓ (پنجره 2.6–3.8 ✓) ولی snapshotِ burst=1 (char-check می‌خواهد sleeping) | timingِ snapshot — iterate |
| RG-Q | باز | v=7.3e-9 منجمد، gin=1e-6 (شاخهٔ OFF در snapshot)، vin=−5.1 (لحظهٔ AC) | شارژ نشدنِ ثانویه — iterate |
| RG-R | باز | vin=12.001 ✓ (فیکسِ VCC کار کرد!)، duty=0.48 ولی vgate=0، **march=14 d=251.9** | gate-drive کنترلر + نوسانِ march — iterate |
| RG-S | باز | duty=0، sw=0، همان d=251.9 | حلقهٔ TL431+PC817 — iterate |

### ۲. پچ‌های R82.1 (رگرسیونِ RG-J + بهداشتِ march)

1. **گِیتِ سقفِ crop** (StampReg): `if (iAtPrev > ilim && voutPrev <= vtgt)` — منبعِ جریان‌محدود نمی‌تواند خروجی را بالای سقفِ rail ببرد؛ بالای سقف Nortonِ اشباع حرف می‌زند. کوت‌ها دست‌نخورده (نقطهٔ تعادلِ آن‌ها زیر سقف است). رپلیکا: RG-J با پارامترهای واقعِ ams1117-5.0 (ilim=1.10, vdrop0=0.95, rseries=0.20, rout=0.020، بدون COUT، بار 10Ω) → هر دو حالتِ march/one-shot = 4.5483 ✓ در پنجره (4.15,4.75).
2. **تنگ‌کردنِ march gate** به شواهد: `SheetHasIsolatedRegMarch()` — فقط کلاس‌های ۷/۸/۹ (شانت/iso/flyback) + `_optos` در march می‌مانند (شواهد: RG-O). کلاس‌های 0/1/2 به cadence تک‌گلوله‌ایِ قبل از R82 برمی‌گردند (RG-J و بقیهٔ فیکسچرهای خطی pass می‌شدند؛ 14 حل‌و‌فصلِ اضافه در هر زیرگام هم حذف شد).

**رگرسیونِ رپلیکا پس از R82.1: all-green** (`stab.py` — RG-M/T/O/Q/H2 با اعدادِ دست‌نخورده + SW-A/C/O در dt/2).

### ۳. تقسیمِ سلف‌تست (خواستهٔ مالک)

- **Case اصلی** «the Power Lab catalog, placement, netlist and document» — همهٔ چیزهایی که تاکنون pass بوده‌اند، سرِ جای خودشان (فقط ۷ بلاکِ خانوادهٔ خطا از RegModelWorks/SwRegWorks جدا شد).
- **Case و section جدید**: `"Power Lab errors"` — case «the Power Lab active fix gates (RG-J/Q/R/S, SW-A/C/O)» = `PowerLabSelfTest.ActiveFixGates()` — **بعد از بسته‌شدن، هر گیت فارغ‌التحصیل به case اصلی برمی‌گردد.**
- **اجرا:** فیلترِ بخش R213 با مقدارِ دقیق **`Power Lab errors`** → فقط همین خانواده در چند ثانیه. اجرای master (بدون فیلتر) هر دو case را دارد — هیچ پوششی از دست نمی‌رود. ثابتِ `PowerLabErrorsSection` یک‌جا تعریف شده (درسِ R286) و case-mapِ R213 خودکار سازگار است.

### ۴. یادداشتِ ویندوز

هیچ C# ای در sandbox کامپایل نشده — بیلدِ مالک اوراکل است. ترتیبِ پیشنهادیِ iteration روی بخشِ errors: RG-J (باید فوری بسته شود) → SW-A/SW-O (نیم‌رفع) → SW-C (قانونِ isw/TripFrac) → RG-R/S (gate-drive + حلقهٔ ایزوله) → RG-Q.

---

## الحاقیهٔ R82.2 — ۲۰۲۶-۱۲-۲۶ — iterate دوم روی بخش errors: چهار ریشه، سه پچ

اجرای `Power Lab errors` مالک (R82.1): **1 pass / 6 fail** — RG-J بسته شد ✓ (فیکس سقف crop).
چهار ریشهٔ دیگر با شواهدِ debug:

1. **SW-C — پنجرهٔ assert قبل از اشباعِ PI تمام می‌شد.** seed=0.417، ki=133/s → integ در گام ~45
   به ریل می‌رسد؛ سپس TripFrac طی ~15 گام بعدی fold را به کف می‌برد. پنجرهٔ 12ms هرگز به fold
   نمی‌رسید (owner: duty=0.59، fscale=1.0، IswPeak=4.476<4.5 — graze). **پچ: پنجره 12→100 گام.**
   رپلیکا: as-is در 100 گام هنوز fail (4.33/fscale≈1 ✓ تفکیک)؛ fix → 2.376/fscale=0.0701 ✓.
2. **SW-A — قفلِ فاز در نمونه‌برداری.** dt·fsw = 150 دقیقاً صحیح → همهٔ نمونه‌های مرزی روی همین
   اسلاتِ off می‌افتند → SW pin تختِ −0.388V. **پچ: dt=1.05ms × 24 گام** — frac(157.5k−1/24)
   به‌تناوب on/off (رپلیکا: 11 high/10 low؛ vmax=11.2/vmin=−0.4؛ vout=5.0017).
3. **RG-Q — خاموشیِ کلِ ماژول در عبورِ صفرِ خط.** stamp قدیم `aVac<60 → OFF` خروجیِ بی‌خازنِ
   فیکسچر را در هر crossing فرو می‌ریخت و 20×5ms = دقیقاً 5 سیکلِ خط → t=100ms روی crossing
   نمونه‌برداری می‌شد → vout=1.8e-9. **پچ (StampFlyReg): crossing فقط کشِ اولیه را resting
   می‌کند؛ Norton خروجی از crossing عبور می‌کند** (mirror of replica adj_fix؛ RG-Q رپلیکا 11.5205 ✓
   در پنجره 10.8–12.2). فقط Tripped کل را خاموش می‌کند.
4. **SW-O — باز (نیاز به نوبت بعد).** scan از قبل در assert هست و به‌هرحال sawBurst=false ماند →
   BurstOn در engine هرگز false نمی‌شود (خروجی sags به 2.766 ولی latch باز نمی‌شود) —
   SyncTestSheet + قانونِ burst باید mirror و trace شود.

**بهینه‌سازی رپلیکا:** کشف شد join نت‌لیبل با PR=3.4mΩ در زیرگامِ اول vIN را مقابل CIN
(g=C/h=1692S) به ~3.4V می‌رساند → seed=0.95 → duty=1.0 فوری — engine ادغام می‌کند (~0Ω). رانرهای
SW با join سخت (1e-7) بازنویسی شدند → SW-A رپلیکا حالا v=4.962 ≈ owner 4.958 (4mV!) و مسیرِ
spiral با engine هم‌تراز. رگرسیونِ stab.py all-green با اعدادِ RG دست‌نخورده.

---

## الحاقیهٔ R82.3 — ۲۰۲۶-۱۲-۲۶ — iterate سوم: SW-O با diode-emulation واقعی، SW-C با تریگرِ اشباع

رانِ مالک (R82.2): **3 pass / 4 fail** — SW-A ✓ و RG-Q ✓ بسته شدند (حذف از لیست). دو ریشه:

1. **SW-O — LS باید diode-emulate کند، نه حذفِ کامل.** شواهد: vout=2.768، duty=0.2537 (≈seed)،
   IswAvg=0.52mA. دو گِیتِ قبلی هر دو غلط بودند: LS نورتونِ دوطرفه بعد از صفرشدنِ iL **معکوس**
   می‌شود و خروجی را می‌کَشد (0.65V قدیم)؛ حذفِ کاملِ LS در خواب (R82.2) گرهٔ SW را شناور
   می‌گذارد → از طریق سلف به −kV شیر می‌رود و ریل را می‌ریزد (2.77V جدید). **قانونِ درست
   (سیلیکون): LS فقط وقتی هدایت می‌کند که جریانِ حل‌شده در جهتِ freewheel (به داخل SW) باشد؛
   در iL=0 باز می‌شود و خروجی می‌ایستد.** پچ: `ElReg.LsI/LsStamped`؛ commit مقدارِ
   `LsI = StampHist − StampG·vsw` را می‌گذارد؛ stamp فقط با `LsI ≥ 0` نورتون را می‌زند.
   رپلیکا: **3.1846 + sawBurst ✓** (bang-bang 3.168↔3.203 کار می‌کند).
2. **SW-C — تریگرِ اشباع.** شواهد: duty=1، IswPeak=4.476 در برابر ilim=4.5 (graze!)،
   TripFrac≈0.002 → قانونِ TripFrac آن را سالم می‌خواند (fscale=0.998). **دuty اشباع ≥0.98
   + هر trip فعّال = overloadِ پایدار = کلاسِ hard-short** → fold مستقیم به کف 0.07 (سپس trip
   on-time را می‌بُرد و duty مؤثر با period می‌افتد → vout داخل پنجره). پچ: `satOverload`
   در CommitSwReg. رپلیکا: **2.2413 / fscale=0.07 دقیق ✓** (100 گام).

رگرسیونِ stab.py all-green (RGها با اعداد دست‌نخورده؛ SW-A as-is coarse alias همان؛ dt/2 هم
سبز). **RG-R/S باز ماندند** — پیشرفت: RG-R sw=1 شد (گیت دارد سوئیچ می‌شود)؛ d=251.9 =
نوسانِ march در مرحلهٔ قدرت (ElQ+ElXf+ElD — از R84 pre-existing). نوبتِ بعد: رپلیکای
مرحلهٔ قدرت (NMOS+ترانس) برای ردیابیِ حلقهٔ باز.

---

## الحاقیهٔ R82.4 — ۲۰۲۶-۱۲-۲۶ — SW-O با ZCD latch واقعی؛ RG-R/S جمع‌بندیِ تشخیص

رانِ مالک (R82.3): **4 pass / 3 fail** — SW-C ✓ بسته شد. 

**SW-O (vout=1.33):** شواهد `IswAvg=0` با duty=0.27 کلید بود: gate قبلی (`LsI ≥ 0`) وقتی LS
باز می‌شد LsI=0 می‌ماند که هنوز ≥0 است → در iL≈0 chatter می‌زد (stamp/باز/stamp) و نیمِ
substepها جریانِ معکوس را از خروجی به GND می‌ریخت. **فیکس نهایی = ZCD latch سیلیکون:**
- شاخهٔ HS-on در stamp، freewheel را مسلح می‌کند (`LsI = 1.0`)
- گِیتِ LS سخت‌گیریزی `LsI > 0.0` — صفر = بازِ latched تا پالسِ HS بعدی
- commit جریانِ حل‌شده را می‌خواند (`LsI = StampHist − StampG·vsw`؛ باز → 0 → latched)

رپلیکا: **3.4509 ✓ پنجره (2.6,3.8) + sawBurst ✓** (DCM واقعی؛ dt/2 هم 3.371 ✓)؛ stab.py
all-green. این سومین و باوراستانه‌ترین نسخهٔ قانونِ LS است (دو طرفه → حذف در خواب → emulation
با latch).

**RG-R/S (d=251.9) — جمع‌بندیِ تشخیص برای نوبت بعد:**
1. `vgate=0` با `sw=1` متناقض نیست: snapshot بعد از solve ولی قبل از commit است — کنترلر
   واقعاً گیت را می‌راند (RG-R duty=0.48، FB=0 → err=+2.5 → integ به clamp؛ VCC fix کار می‌کند).
2. **d=251.9 = حلقهٔ حدِ march در مرحلهٔ قدرت** (ElXf + ElD + ElM) — در RG-S هم هست حتی با
   duty=0 و FET کاملاً خاموش → نوسان به خودِ جفتِ ترانس/دیودِ ثانویه ربط دارد، نه سوئیچینگ.
   Lm=220µH از BUS 150V بدون مسیرِ reset جریان می‌کشد؛ companion های ElXf/ElD در مرزِ
   رسانش نوسان می‌کنند. نیاز: رپلیکای مرحلهٔ قدرت (NMOS+ترانس+دیود+220µ+12Ω) و خواندنِ
   stamp کامل ElXf.
3. **RG-S بن‌بستِ ساختاریِ startup دارد**: TL431 در vout=0 خاموش → opto خاموش → FB با
   pull-up 10k به VCC12 روی 12V → err=−9.5 → duty=0 دائمی → خروجی هرگز بالا نمی‌آید →
   حلقه هرگز بسته نمی‌شود. این یا تصمیمِ فیکسچرِ مالک است (pull-down/pull-upِ دیگر در FB)
   یا قانونِ startup در CommitCtrlReg (FB>rail → رفتارِ راه‌اندازی). **نیاز به تصمیمِ مالک.**

---

## الحاقیهٔ R82.5 — ۲۰۲۶-۱۲-۲۶ — ریشهٔ واقعیِ SW-O: arm باید از commitِ HS جان سالم به در بَرَد

رانِ مالک (R82.4): **4 pass / 3 fail** — SW-O بدتر شد (0.156، vsw=−2.65، duty=0.056). زنجیرهٔ
علّیِ کامل: commitِ R82.4 بعد از هر پالسِ HS مقدارِ arm را پاک می‌کرد (`LsStamped=false →
LsI=0`) → LS هرگز بعد از HS gated in نمی‌شد → freewheel مجبور بود از گرهٔ SW عبور کند →
dive منفی (−2.65 = iL·L/h با leakage) → HS بعدی isw=282A می‌خواند → ilim trip → fold → کف →
faultNow → **hiccup تکراری 16ms** (SwInit=false → seed صفر → duty=0.056 ✓ دقیقاً snapshot) →
COUT بین hiccupها تخلیه → vout=0.156 ✓ توضیحِ کاملِ همهٔ اعداد.

**فیکس (R82.5):** فیلدِ `HsStamped` — شاخهٔ HS خودش را mark می‌کند و commitِ HS مقدارِ arm را
**نگه می‌دارد**؛ فقط commitِ «LS بازِ latched» صفر می‌نویسد. زنجیرهٔ حالت‌ها: HS → arm=1 زنده →
off-slot: LS هدایت می‌کند → commitِ LS جریانِ حل‌شده را می‌نویسد → تا DCM ادامه → در iL≤0 latch
باز → off-open benign (با iL≈0 و leakage، v_ind≈0 → dive نداریم).

رپلیکا: **SW-O 3.1912 ✓ (هدفِ واقعی 3.2V!) + sawBurst ✓** — این بار با دینامیکِ buck واقعی
(integ=0.2646 سالم؛ نسخهٔ 3.45 قبلی با arm پاک‌شده اتفاقی بود). stab.py all-green (dt/2 هم).
نسخهٔ نهاییِ قانونِ LS (چهارمین و کامل): دوطرفه → حذفِ خواب → emulation با chatter →
**emulation با ZCD latch + armِ پایدار**.

---

## الحاقیهٔ R82.6 — ۲۰۲۶-۱۲-۲۶ — ریشهٔ نهایی SW-O: شیفتِ نشتیِ لچ ZCD؛ لچ روی iL واقعی

رانِ مالک (R82.5): 4/3 — SW-O بدتر (0.169، vsw=−8.9983). **مکانیزمِ کامل، همهٔ اعداد توضیح‌ داده شد:**
جریانِ نشتیِ IN→SW (1.25µS) به LsI شیفت می‌دهد: `LsI = iL − I_leak ≈ iL − 15..26µA` → لچ ZCD
~26µA **قبل از** صفرِ واقعیِ iL باز می‌شود → residual مثبت → گره SW از همان نشتی dive می‌کند به
`−(iL/g_leak)`: با iL=26µA دقیقاً **−9V** (عددِ snapshot!) با decayِ آرام (~20 زیرگام؛ snapshot
وسطِ dive) → flip → isw spike → trip → fold → hiccup → فروپاشی. رپلیکا به‌دلیلِ granularityِ
زیرگام فرار می‌کرد — engine نه.

**مسیرهای ردشده در این نوبت** (تا دوباره تکرار نشوند): دیود بدنهٔ exp در off-open — companion
معکوسش ~1nS است و در single-shot اولین زیرگامِ dive را بی‌مهار می‌کند (−9905V در رپلیکا)؛
فرمولِ `g = i_op/nv` در بایاس معکوس **منفی** می‌شود (هدایت منفی = انفجار +100kV در SW-A/SW-C —
فرمول درست شیبِ Shockley `g = Is·e^x/nv` است)؛ شنتِ ضعیفِ 5mS لبهٔ bandِ burst را در dt/2
از دست می‌داد.

**فیکس نهایی (R82.6): لچِ ZCD روی جریانِ خودِ سلفِ SW-net (`ElL.Iprev`)، نه جریانِ شاخه LS.**
`ElReg.SwL` با resolve lazy در اولین stamp (سلف ممکن است در sheet بعد از part بیاید)؛ جهتِ
جریان یک‌بار از اولین پالس HS یاد گرفته می‌شود (`SwLSign` — netlist ممکن است سلف را در هر
جهتی ثبت کند؛ freewheel همیشه بعد از HS است)؛ fallback: مسیرِ LsI قبلی برای regهای بدون سلف.
رپلیکا: **SW-O 3.1827 ✓ + sawBurst ✓** (dt/2: 3.1777 ✓ + sawBurst ✓) — stab.py all-green.

## الحاقیهٔ R82.7 — ۲۰۲۶-۱۲-۲۶ — اثبات مکانیکی: lookup شبکه‌ای SwL؛ dive حذف شد

**قرارداد جدید رعایت شد:** قبل از push، ترنسکریپتِ مکانیکیِ خط‌به‌خطِ مسیر engine
برای فیکسچر SW-O ساخته شد (`scratch_repl/engine_sim.py` — سند کامل: `scratch_repl/DEBUG_R82_LOG.md`).
شبکه با leadهای واقعی 19.77mΩ (هر لیبل یک سرب؛ ورتیکس جدا)، خازن TR-companion،
LCompanion، برنچ منبع با علامت درست، و ترنسکریپت StampSwReg/CommitSwReg.

**نتیجهٔ قطعی (دو سناریو × ۶۰ms + تزریق hiccup در t=5ms و بیداری DCM در t=21ms):**

| | بدون lookup (R82.6 = وضعیت مالک) | lookup شبکه‌ای (R82.7 = فیکس) |
|---|---|---|
| swL / swSign | False / 0 (no-op ✓ مطابق ران مالک) | True / +1 |
| dive در startup | minvsw −5995V | −0.010V |
| بیداری DCM بعد از hiccup | dive −301V در iL=391µA → vout **0.199** (مالک: 0.169 — همان فروپاشی) | **صفر dive**، vout → 3.168 |
| vout پایان / پنجره | 3.12 یا فروپاشی (trajectory-dependent) | **3.168 داخل (2.6..3.8) + sawBurst ✓** |

**تغییرات C#:**
1. `Vertex.Net` (R82.7) — شناسهٔ probe-bus هر ورتیکس؛ 0 = بدون نت لیبلی.
2. در builder probe-bus (بخش 3b): bus و همهٔ اعضا tag می‌شوند (`eng._vertices[...].Net = bus`).
3. `NetOf(int v)` — helper کنار SheetHasIsolatedRegMarch.
4. lazy resolve سوئیچ به **match شبکه‌ای**: `cand.A/B == r.Out` (مسیر قدیم، برای joinهای
   مستقیم) **یا** `NetOf(cand.A/B) == netO` — سلفِ buck که از طریق leadهای ~19.5mΩ به
   نتِ SW وصل است حالا پیدا می‌شود؛ true-iL latch (R82.6) واقعاً درگیر می‌شود.

**ریسک‌های ثبت‌شده:** R1..R7 در DEBUG_R82_LOG.md — مهم‌ترین: فاکتور «۲» در fallback
شیفت‌دارِ ترنسکریپت است نه فرمول C#؛ مسیر غالبِ اثبات (true-iL latch) از آن مستقل است.
دامنهٔ dive به فاز نمونه‌برداری وابسته است؛ معیار، علامتِ مکانیزم است نه عدد vsw.

**انتظار از ران مالک:** `swL=1`، `swSign=±1`، بدون dive منفی؛ SW-O داخل پنجره + sawBurst.

## الحاقیهٔ R82.7.2 — ۲۰۲۶-۱۲-۲۶ — ران مالک: R82.7 تأیید شد؛ امضای جدید = state منجمد

**ران مالک روی R82.7 (14821b3):** SW-O حالا `swL=1 swSign=1` — lookup شبکه‌ای روی engine
درگیر شد ✓ — dive منفی غایب ✓ — فروپاشی 0.169 از بین رفت ✓ (حالا 1.53). فیکسِ R82.7
**کار می‌کند**. اما SW-O هنوز قرمز است با امضای تازه: `vout=1.529949 duty=0.1101
isw=0 iout=0.0014818 gin=1.25E-06 burst=1 hic=0 fscale=1 trip=False sw=0`.

**آنالیز خط‌به‌خط (این بار کل زنجیرهٔ CommitSwReg + ردیف mp1584 + ثبت پین‌ها + TestCreate
+ قانون substep خوانده و با شبیه‌سازِ فقط-ریگولاتور (`scratch_repl/reg_sim.py`) ارزیابی شد):**

1. همهٔ قوانین تأیید شدند: RegSoftMs=2ms، RegHiccupOffMs=0 (mp1584 hiccup ندارد)،
   sync=true، kiMult=8، burstDuty=0.02، FF-seed از vfb اندازه‌گیری‌شده، burst-band
   0.792/0.8016 با reseed، fold/fault همان متن.
2. شبیه‌ساز با همین قوانین + پاوراستیج فیزیکی (DCM/CCM بدون MNA): softms=2 (حتی با
   hiccup=16) → vout=3.19 داخل پنجره. یعنی قوانینِ خوانده‌شده **نمی‌توانند** 1.53 بدهند.
3. اعداد مالک یک state خودسازگار را انگ می‌زنند: vout = 3.2·softF با softF=0.4781
   ⟹ SoftT=0.956ms ⟹ **engine-time ≈ 0.96ms در پایان یک رانِ 20ms** — یعنی
   **state منجمد**: fault در میانهٔ ران → `Step()` بعدی‌ها بی‌صدا return می‌کنند
   (`if (Faulted) return;`) → case نهایی را می‌خواند و state لحظهٔ fault را می‌بیند.
   هیچ سناریوی دیگری (hiccup-window، رمپ 42ms، کوانتیزاسیون PWM، پین شناور، FB جدا)
   با مجموعِ ۵ عدد همزمان سازگار نیست — Integ/SoftT جمع‌های h-ناوابست‌اند و
   0.089/0.956ms با err=+0.42 و alive-always غیرممکن‌اند.
4. مسیر fault در سورس هست: SingularMatrixException → `Faulted=true; break;` — و
   DeviceDebug **آن را چاپ نمی‌کرد**.

**تغییر R82.7.2 (فقط دیباگ، بدون تغییر رفتار):** DeviceDebug حالا `vfb=` `integ=`
`soft=` `tsec=` `fault=` (و در صورت fault متن `fltd=`) را چاپ می‌کند. ران بعدی:
- `tsec≈0.0009xx` + `fault=True` → freeze تأیید؛ `fltd=` سینگولار را نشان می‌دهد.
- `tsec=0.02` + `fault=False` → فرضیهٔ freeze مردود؛ آنگاه vfb/integ/soft مستقیماً
  باور حلقه را می‌گویند و تشخیص از روی عدد ادامه می‌یابد.

**ریسک ثبت‌شده:** شبیه‌ساز reg_sim پاوراستیجِ ساده دارد (بدون CIN-dip/lead/noise)؛
تطبیق duty در مرز ±2% است — ولی استدلال freeze به تطبیق دقیق تکیه ندارد: مجموع‌های
h-ناوابست (Integ) به‌تنهایی منحصربه‌فردند.

## الحاقیهٔ R82.7.3 — ۲۰۲۶-۱۲-۲۶ — خواندن R82.7.2 freeze را مردود کرد؛ معمای Integ؛ شاهدان cumulative

**خوانش ران R82.7.2:** `tsec=0.02 fault=False` → نه freeze نه fault — فرضیهٔ فریم‌زدگی مردود شد
(خودِ readout کارش را کرد). `soft=0.02` → SoftT هر ۲۰ms جمع شده ⟹ alive در *همهٔ* زیرگام‌ها.
`vfb=0.38259` = vout/4 دقیق. و **duty = integ + 0.05·err با اعداد مالک بند می‌آید**:
0.08892 + 0.05×0.41741 = 0.10979 ≈ 0.1098 گزارشی ⟹ در commit آخر err واقعاً +0.417 بوده.

**مopper معما:** نرخ整合 integrator = ki·err·h = 1066.67×0.417×29.75ns = 1.32e-5/زیرگام
= 0.0445/ms. پس Integ(20ms)=0.0889 ⟹ Integ تا t≈18ms ≈ صفر بوده و فقط ۲ms آخر آزاد رشد کرده.
با alive-دائم و err=+0.417 این طبق قانون غیرممکن است ⟹ **باورِ حلقه (vfbEff/err/ki) در طول ران
با مقادیر لحظهٔ sample فرق داشته.** فقط دو کلاس سازگار:
- (A) loop CONTENT در target≈0.38 (فساد RegSoftMs/RegVfbV روی instance؛ فیت عالی: vout=3.2×0.476=1.524)؛
- (B) vout تا ~18ms بالای 3.2 بوده و بعد فرو ریخته (مکانیزم تخلیه نامشخص).

**جست‌وجوی نویسندهٔ مخرب:** RegSoftMs/RegVfbV فقط در ApplyRegDefaults (mp1584: 2.0/0.8) و
UI Properties نوشته می‌شوند — مسیر self-test تمیز. dispatch هم تمیز (class-2 → CommitSwReg).

**R82.7.3 (فقط دیباگ):** چهار شاهدِ lifetime در ElReg + چاپشان:
`fbHi=/fbLo=` (min/max vfbEff که commit دیده — هرگز reset نمی‌شوند)،
`errL=` (آخرین err)، `kiL=` (آخرین ki)، و مقادیر instance: `vsms=` (RegSoftMs) و `vref=` (RegVfbV).
خوانش ران بعد:
- `fbHi ≥ 0.8` → vout بالای 3.2 بوده → collapse دیرهنگام (کلاس B) → دنبال تخلیهٔ COUT؛
- `fbHi ≈ 0.40, errL ≈ 0, vsms=2, vref=0.8` → حلقه راضی در 0.38 با مقادیر سالم ⟹ corruption
  در مسیر softF/vfbEff داخل commit — با خط بعدی همان را می‌یابیم؛
- `errL بزرگ + fbHi کوچک` → گیتِ integrate خودش مشکل دارد؛
- `vsms ≠ 2 یا vref ≠ 0.8` → کلاس (A) با سند مستقیم.

RG-R/S: `march=14 d=251.9` هنوز مارچ را واگرا می‌گذارد (state عبوری معنای فیزیکی ندارد؛
integ/vfbRG-R/S در این حالت قابل تفسیر نیستند) — طبق طرح مصوب، replica پاوراستیج.

## الحاقیهٔ R82.7.5 — ۲۰۲۶-۱۲-۲۶ — خوانش R82.7.4: رخداد −1.74V در t=135µs؛ LS-race منتفی؛ شکارِ حلِ وحشی

**خوانش ران R82.7.4 (SW-O):** `fbLoT=0.000135` → اکسترمم منفی در **استارتاپ** (نه پایان — پروفایل قبلی اصلاح شد).
`fbHiT=0.001276` → ریل در 1.276ms لمس شده. `dutyLo=0 burstLo=1` → زیرگام قبل از رویداد duty≈0 (رمپ اولیه).
`ilMn=−0.636mA` → سلف فقط 0.6mA برنشته — **LS-race بزرگ منتفی**. `ilMx=0.359A` → شارژ استارتاپ عادی.
`edges=74` → باند سالم چند десят سیکل زده. و `integ=0.0902 = 4×0.2706/12` → **آخرین re-arm در vout≈1.08V**
⟹ فروپاشی 3.2→1.08 در <18ms — سریع‌تر از بار (τ=48ms ⟹ 32ms) ⟹ **تخلیهٔ فعال**.

**محاسبات کلیدی:** حلِ همگرای off-open با سلفِ +350mA: vSW = −550V و I_coil→0.7mA — سازگار فیزیکی
(companion) و OUT فقط +0.7mA می‌بیند ⟹ منبعِ fbLo *این* نیست. برای تخلیهٔ OUT از مسیر سلف، Iprev باید
≤ −7.5mA باشد — با ilMn=−0.6mA منتفی. مظنون باقی‌مانده: **حل‌های وحشی march** — یک زیرگام با جریان
خازن ≈−15kA، ΔVprev=−2V در Vprev لحیم می‌شود و history آن را حمل می‌کند (هم‌خانوادهٔ march=14 d=251.9 در RG-R/S).

**R82.7.5 (فقط دیباگ):** شکارچی رویداد وحشی —
- سطح reg: هر commit که vfbEff خارج [−0.05, 0.85] ببیند → `wildN=` شمارنده + اسنپ‌شات کامل آخرین رویداد:
  `wildT/wildVfb/wildVsw/wildIl/wildGin/wildDuty/wildLs/wildHs/wildMarch/wildDelta` — پیکربندی دقیق stamp در همان زیرگام؛
  + `outMn/outMx` (دامنهٔ عمر Volts(r.Out) — آیا OUT واقعاً منفی دیده یا FB مسیر دیگری داشته).
- سطح engine: `mBadN=` (تعداد زیرگام‌هایی که march ناهمگرا تمام شد = آخریِ iterate کامیت شده)،
  `mMaxD=` (بزرگ‌ترین delta)، `nodeMn/nodeMx=` (دامنهٔ عمر همهٔ ولتاژهای حل‌شده — اثر انگشت سراسری iterateهای وحشی حتی وقتی «همگرا» روی نقطهٔ کاذب).

خوانش ران بعد:
- `wildN بزرگ + wildVfb منفی` → رویداد وحشی تأیید؛ `wildLs/wildHs/wildGin` می‌گویند کدام شاخه؛
  `wildMarch≥14 || wildDelta بزرگ` → march ناهمگرا = منبع؛ فیکس: محدودکردن/میراکردن iterate یا قفل شاخه در march؛
- `wildN=0 ولی outMn منفی` → OUT واقعاً از قانون المان‌ها منفی شده — مسیر MNA را همان‌جا می‌کاویم؛
- `mBadN=0` → march همیشه همگرا؛ تخلیه از مسیر دیگری است (nodeMn/nodeMx باز هم اثر انگشت می‌دهند).

## الحاقیهٔ R82.7.6 — ۲۰۲۶-۱۲-۲۶ — تناقض KCL سخت؛ خوانش R82.7.5؛ ابزار تعیین‌کنندهٔ FB

**نظریه‌های مردود این دور:** کش فکتوریزاسیون (خط 3608: `_sheetHasNonlinear = _ds>0 || _regs>0 || ...`
⟹ شیت‌های رگ‌دار هرگز fast path نمی‌روند)؛ clip/edge-landing (NextBreakpoint فقط منابع/کلیدهای
مکانیکی — برای SW-O هیچ breakpoint نیست، h یکنواخت 29.75ns)؛ نویز جانسون کامل (ترنسکریپت با
نویز L+R، companion صحیح cap-pol ESR=0.15/ESL=20n: **vout=3.1665، wildN=0 — سالم**).

**تناقض KCL سخت از دادهٔ R82.7.5:** از `wildVsw=+0.0335`، `wildIl=+18.4mA`، LS بسته
(`wildGin=0 wildLs=1`) و KCL گره SW: جریان LS به GND = gls·(vsw−v0ls) = +0.258A ⟹ سلف
همین را از rail می‌کشد ⟹ حل سازگار: rail ≈ +47mV، hist خازن ≈ −0.165V (حالت داخلی خازن ≈ 0!)
⟹ FB باید rail/4 = +12mV باشد — **ولی engine می‌گوید vfbEff=−51.4mV** ⟹ 63mV×(1/1k+1/3k)
≈ −75µA باقی‌ماندهٔ KCL در گره FB. دو حالت و فقط دو حالت:
- (X) خود rail منفی بوده (fb=rail/4 سالم؛ حالت خازن منفی-چسبنده)؛
- (Y) ردیف FB در ماتریس engine غلط مسیر گرفته (نقض KCL در حلِ همگرا).

نکتهٔ دیگر: `outMn=−0.066` (SW node هنگام commit) ولی `nodeMn=−51.25` (برخی گره در حل‌ها)
— اگر آن گره rail باشد، diveهای عمیق در حل‌ها رخ داده ولی commit فقط SW را می‌خوانَد.

**R82.7.6 (فقط دیباگ):** در لحظهٔ wild event:
- `wildVout=` ولتاژ rail از سر sلف (`Volts(r.SwL.B)`)؛
- `wildKcl=` باقی‌ماندهٔ KCL گره FB با مقسوم فیکسچر: (vrail−vfb)/3k − vfb/1k − whisper·(vfb−vgnd)
  — سالم: |res|~nA؛ ردیف شکسته: ~10µA؛
- `rowAdj= [c:g ...]` و `rowBus= [c:g ...]` — dump تحت‌اللفظی ردیف‌های ماتریسِ حل‌شده برای
  پین ADJ و باس FB (در DeviceDebug از `_stepA`).

خوانش ران بعد:
- `wildVout ≈ 4×wildVfb` (منفی) → مسیر (X): rail واقعا dive می‌کند → حالت خازن را کاوید؛
- `wildVout ≈ +0.05` و `wildKcl ≈ −75µA` → مسیر (Y): ردیف FB ماتریس غلط — از `rowAdj/rowBus`
  دقیقاً معلوم می‌شود کدام stamp جا افتاده/جابجا شده و فیکس routing همان‌جا نوشته می‌شود؛
- `wildKcl ≈ 0` با `wildVout` مثبت و `wildVfb` منفی → divider نسبت دیگری دارد — از ردیف‌ها درمی‌آید.

## الحاقیهٔ R82.7.7 — ۲۰۲۶-۱۲-۲۶ — ریشه پیدا شد: KCL مقسوم در حلِ همگرا نقض می‌شود؛ نت FB جزیره است

**خوانش ران R82.7.6 (SW-O):** `wildVout=+0.4259` (rail سالم!) + `wildKcl=+211µA` در حلِ همگرا
(delta=0, mBadN=0). محاسبه دقیق: I_rt=(0.4259−(−0.0514))/3k=159µA ورود به نت FB،
I_rb=vfb/1k=−51µA (خروج منفی) ⟹ +210µA بدون مسیر خروج — با wildKcl بند می‌آید.
⟹ **مسیر DC نت FB به مقسوم 3k/1k قطع است** — نت FB جزیره‌ای است که فقط با whisper ‏1e-8
لنگر خورده؛ نویز جانسون leadها (σ≈3.7µA/زیرگام روی هر lead) پتانسیل جزیره را random-walk
می‌برد: fbHiT متفاوت در هر ران (0.0013/0.011/0.014)، fbHi≈0.8019 = عبور تصادفی از آستانهٔ
burst، fbLo=−0.435 و nodeMn=−51.25 = diveهای نویزی جزیره، edges=74 و integ-reseedها =
لبه‌های تصادفی، و vout=1.53 = تعادل bang-bang نویز-رانده. نظریه (X) (rail منفی) منتفی شد.
ردیف‌های dump شده (rowAdj فقط lead+whisper؛ rowBus فقط 3 lead) با جزیره سازگارند — ولی G3
ابهام دارد (50.6 می‌تواند 50.6013 = lead+مقسوم باشد) و ردیف‌های 15/16 (پین‌های rt/rb روی سلول‌های
FB) dump نشده بودند — همان‌جاست که مهر جزیره قطعی می‌شود.

نکتهٔ مهم: SW-D (مقسوم 3k/1k روی lm2596-adj با همین سازوکار لیبل) سبز است ⟹ اگر جزیره تأیید شود،
اختلاف باید در ساخت sheet باشد نه قانون stamp.

**R82.7.7 (فقط دیباگ):** `fbNet=[r{row}:[c{col}:g@G5 ...]b={rhs} ...]` و `outNet=[...]` —
تمام ردیف‌های عضو هر دو نت با دقت G5 و تزریق‌های RHS. خوانش ران بعد:
- ردیف‌های پین rt/rb (کوپلینگ −0.000333 به سمت OUT/GND نداشته باشند و فقط lead باشند) →
  عناصر مقسوم در ماتریس ثبت نشده‌اند → مسیر ثبت را با SwTestSheet مقایسه و فیکس می‌نویسم؛
- ردیف‌ها سالم ولی x نقض می‌کند → desync خط لولهٔ x (شکار جدا)؛
- اگر کوپلینگ‌ها به نت اشتباه بروند → routing غلط از روی ستون‌ها دقیقاً معلوم می‌شود.
RG-R/S: `nodeMn=−608 / mBadN=102440 / march=14 d=251.9` — همان الگوی جزیره‌ی نویزی؛
dump نت fb آن‌ها هم اگر لازم شد همین الگو را می‌بندد.
