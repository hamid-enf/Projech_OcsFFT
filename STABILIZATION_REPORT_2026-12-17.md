# گزارش جمع‌بندی بررسی و تثبیت آزمایشگاه Circuit Lab

تاریخ: 2026-12-17 · شاخه: `arena/1b6eead4-projech-ocsfft` (پایه: `fe8500e`)
محدوده: فقط تثبیت وضع موجود و آماده‌سازی برای release — **هیچ قابلیت جدیدی اضافه نشده**.
محدودیت اجرا: sandbox بدون .NET SDK است؛ همهٔ بررسی‌ها با خواندن خط‌به‌خط + ابزارهای ایستا (tree-sitter، static_checks، اسکریپت‌های پایتون) انجام شده و **اجرای تست و build بر عهدهٔ صاحب پروژه است**.

---

## 1. پروژه را چه می‌دانم (درک کلی)

**ENF OcsFFT** یک میزکار چند-ابزاری روی .NET 10 / WPF است (کنسول سریال، اسکوپ، FFT/IFFT، لاب سیگنال، لاجیک آنالایزر، RF/Robotics/DSP labs) با چارتینگ بومی WPF و کتابخانهٔ بومی FFTA. build فقط روی Windows. مخزن خصوصی است.

**آزمایشگاه Circuit Lab** (تمرکز تیم) حدود **۲۰۰ هزار خط** است:

| بخش | حجم |
|---|---|
| `OcsFFT.Core/Lab` | 170,398 خط — Domain 22,969 · Solver 14,712 · **Analysis 104,448 (934 فایل)** · Editing 14,785 · Parts 7,713 · Semiconductors 1,913 · IntegratedCircuits 3,858 |
| `CircuitLabWindow.*` (106 partial) | 18,789 خط · 677 متد — بزرگ‌ترین‌ها `.Workbench.cs` (1811/54)، `.xaml.cs` (1962/56) |
| `OcsFFT.App/Lab` (سه‌بعدی `LabScene3D.*`) | 11,944 خط |
| `CircuitLabEngine.cs` | 1,130 خط |

**قانون‌های معماری** (از `docs/lab/LAB_ARCHITECTURE.md`): تنها یک `CircuitGraph` (Law 1)؛ اتصال از طریق پین/نود، نه Wire؛ شناسه‌های رشته‌ای پایدار؛ MNA با نامعلوم‌های جریان شاخه (بدون Norton 1MΩ)؛ BE + trapezoidal؛ LU متراکم تا ۶۴ گره؛ پروب `Ideal|Realistic|RealisticButExcluded`؛ کیفیت از بدترین provenance. پارامترها `ParameterSpec` با provenance هستند (Law 3 — عدد بدون انتساب ممنوع).

**وضعیت release** (از `CIRCUIT_LAB_RELEASE_BASELINE.md`): هنوز **release-qualified نیست**. بچ‌های S01–S25 همگی source-only و "NotRun"؛ WP وزنی ۷.۵٪ و هر ۱۱ بستهٔ پذیرش باز؛ REL-001 (CI به دلیل billing limit اجرا نشد)؛ REL-004 (ADC/DAC/SPI-vs-PWM) باز؛ P0=0 / P1=31 / P2=18. شواهد مالک: آخرین سر سبز `79886 passed / 0 failed`. بلوکرهای باز: مدت حل ADC/DAC، linear-pass reverse-ADJ، optical-coupler در نیوتن اول، گام زیر-حد دستگاه، بسته‌شدن انرژی/حرارت، چک کتابخانه/گرافیک توسط مالک، round-trip ذخیره/بارگذاری.

---

## 2. روش بررسی

1. **اسناد اول**: README، ROADMAP، ARCHITECTURE، SESSION_LOG، TASK_LEDGER، TEST_QUEUE، `docs/lab/*` (LAB_ARCHITECTURE، V1_STABILIZATION، PHASE0_AUDIT، HANDOFF، COMPETITOR_STUDY، LIBRARY_READABILITY)، `CIRCUIT_LAB_RELEASE_BASELINE.md`، `report.txt` (سه ممیزی: گلوگاه‌های عملکرد + باگ‌های صحت BUG-01..11 + ممیزی firmware/host).
2. **کد، خط‌به‌خط روی فایل‌های کلیدی**: `NewtonSolver.cs` (658)، `MnaAssembler.cs` (545)، `TransientSession.cs` (692)، `CircuitGraph.cs`، `LabEditor.cs` (Rewire/Place/MergeNets)، `DiodeModel.cs`، `History.cs`، `TransientSession.Schedule.cs` (قفل‌ها)، `CircuitLabWindow.Runtime.cs` (تیک)، `OnRunOperatingPoint`/`OnRunAcFrequency`/`OnRunAcSweep`، `AcTwoPort(.Sweep).cs`، `BiasedAcAnalysis.cs`، `NativeCircuitCanvas.cs`، `Scope.cs`، `StarterCircuits.cs`، `LabScene3D.ProjectPhysical.cs`.
3. **ابزارهای ایستا** (به‌جای کامپایلر): tree-sitter C# روی همهٔ فایل‌های ویرایش‌شده (۰ خطا)؛ اسکریپت‌های پایتون برای الگوهای باگ (TODO/HACK، catch خالی، culture-parse، DateTime.Now، double==دقیق، امضای تکراری، handlerهای XAML)؛ `tools/static_checks.py` (۳۸۴ چک).
4. **محدودیت‌ها رعایت شد**: هیچ تست بلندی در sandbox اجرا نشد؛ هیچ قابلیت جدیدی اضافه نشد؛ فقط اصلاحاتی که با خواندن، امن بودنِ آن‌ها اثبات شد.

**درس محوری (SESSION_LOG R673)**: سبز ایستا ≠ درست کامپایل‌شده؛ تنها oracle نهایی build + SelfTest خودِ مالک است.
**درس دوم**: شماره‌خط‌های `report.txt` متعلق به شاخه‌های دیگرند — هر یافته پیش از اصلاح دوباره روی HEAD همین شاخه بازبینی شد (مثال: H-01 و BUG-01/03/04/05/06/07/09 از قبل روی HEAD فیکس بودند).

---

## 3. راستی‌آزمایی یافته‌های `report.txt` روی HEAD

### 3.1 باگ‌های صحت (BUG-01..11)

| باگ | وضعیت روی HEAD این شاخه | اقدام |
|---|---|---|
| BUG-01 Rewire بدون rollback | **فیکس‌شده** (`LabEditor.Rewire` با pre-validate + rollback) | — |
| BUG-02 ده کپی Gaussian با پیووت کلمپ‌شده | ۱۰ فایل باز (شامل `NativeCircuitCanvas`) | **فیکس جزئی: فقط `NativeCircuitCanvas` (محدوده Circuit Lab)** — ۹ موتور DSP/RF/Robotics عمداً دست‌نخورده (بیرون از محدوده) |
| BUG-03 `SendHistory.Limit=0` | **فیکس‌شده** (`History.cs`) | — |
| BUG-04 عنوان سند | **فیکس‌شده** (`Title=_documentTitle`) | — |
| BUG-05 `LabEditor.Place` غیراتمی | **فیکس‌شده** | — |
| BUG-06 `MergeNets` پرچم Ground | **فیکس‌شده** | — |
| BUG-07 Dispose CTS در Resume | **فیکس‌شده** (`_runtimeBusy` guard) | — |
| BUG-08 پارک-ابدی teardown (`Task.Wait`) | باز | **عمداً باز** — چرخهٔ حیات teardown؛ ریسک بالا بدون تست |
| BUG-09 `(int)ReadDouble` برای pins | **فیکس‌شده** (فینیت/بازه/عددصحیح) | — |
| BUG-10 پیش‌فرض‌های خاموش NativeCircuitCanvas | باز (فقط readout نمایشی) | **عمداً باز** — تغییر رفتار نمایشی، P4 |
| BUG-11 EditSession در حالت modeless | باز (طراحی آینده) | **عمداً باز** — نیازمند قانون معماری «هر سند یک EditSession زنده» |
| CR-01 جریان DC سلف `Vdiff×1e12` | باز | **عمداً باز** — اصلاح عددی حساس؛ نیازمند بنچمارک مالک |

### 3.2 گلوگاه‌های عملکرد — وضعیت پس از این نوبت

| شناسه | وضعیت قبل | وضعیت بعد |
|---|---|---|
| VH-03 تحلیل‌های همگام روی UI | باز | **فیکس شد** (سه هندلر async) |
| VH-05 طوفان Exp/Log دیود | باز | **فیکس شد** (کش سازنده) |
| VH-06 بایاس DC به‌ازای هر فرکانس sweep | باز | **فیکس شد** (Prepare یک‌باره) |
| VH-08 صف‌های تاریخچه بدون قفل | باز (نهفته) | **فیکس شد** (`_historyGate`) |
| H-11 rebuild پالت در هر کلید | باز | **فیکس شد** (debounce 250ms) |
| M-07 رندر اسکوپ در پنل مخفی | باز | **فیکس شد** (skip تا show) |
| BUG-02 (NativeCircuitCanvas) | باز | **فیکس شد** (رد صریح سینگولار) |
| VH-01 سریالایز JSON در هر درگ | باز | **فیکس جزئی (امن)**: در `CommitComponentDrop` یک snapshot به‌جای سهتا (guard + dispatch بدون هیچ تعامل بینابینی؛ re-read بعد از modal shunt-confirmation حفظ شد) — ۸ به ۵ snapshot در چرخهٔ کامل درگ. باقی‌مانده: `Begin*` baselines و `DeleteSelected` (هر دو یا baseline لازمند یا بعد از modal باید تازه خوانده شوند) و کل `SnapshotBenchDocument` در هر drag-start — نیازمند `LabProject.Clone()` واقعی |
| VH-02 بازسازی کامل 3D در هر ویرایش | باز | باز — ۵۶ محل فراخوانی؛ نیازمند طراحی throttle |
| VH-04/VH-07/H-02..H-08/H-12/H-13 | باز | باز — بازطراحی تخصیص موتور؛ پیش‌نیاز بنچمارک |
| CR-01 | باز | باز (بالا) |
| H-01 (O(B²) در اسمبل) | **از قبل فیکس‌شده** (branchPosition dict) | — |
| H-02 (جست‌جوی سطر) | جزئی (کش Workspace row) | باز |

---

## 4. تغییرات اعمال‌شده (۷ فایل، بدون هیچ قابلیت جدید)

همهٔ فایل‌ها با tree-sitter پارس شدند (۰ خطا) و BOM/پایان‌خط فایل‌ها با HEAD مطابقت دارد.

### 4.1 `DiodeModel.cs` — کش مقادیر ترانسندنتال (VH-05)
مدل دیود از نظر ساختاری **immutable** است (همهٔ پراپرتی‌ها get-only، `ParameterSpec.Typ` هم get-only — پس کش کاملاً امن است). در پایان سازنده محاسبه و کش می‌شود: `_thermalVoltage`، `_nvt`، `_isatAtModelTemperature`، `_criticalVoltage` **به‌علاوهٔ سه مقدار ثابت شاخهٔ بالای vcrit** (`_criticalExp/_criticalCurrent/_criticalConductance` که قبلاً در هر ارزیابی دوباره ساخته می‌شدند). `ThermalVoltage/Nvt/CriticalVoltage` و دو مسیر `Current()` و `ForwardJunctionCurrent()` (که `ExtendedCurrent` هم از آن عبور می‌کند) از کش می‌خوانند.
**اثر**: در هر ارزیابی residual نیوتن و هر یک از تا ۶۰ backtrack، به‌جای `Pow+Exp+Log` اضافه (در `SaturationCurrentAt` و `CriticalVoltage`) و یک `Exp` در شاخهٔ خطی‌سازیِ بالای vcrit — دقیقاً همان عدد، همان ترتیب عملیات (bit-identical).

### 4.2 `TransientSession.cs` — قفل تاریخچه (VH-08)
یک `object _historyGate` فقط روی: صف‌های `_times`/`_retainedStepIndices`/`_records`/`_receiverRecords` در `Record()` (که روی worker اجرا می‌شود) و **کپی آرایه‌ها** در `Snapshot()` (که UI صدا می‌زند) + `BufferedSamples`. در `Snapshot` اول کل صف‌ها زیر قفل کپی می‌شوند، بعد بقیهٔ snapshot (فیلدهایی که فقط whole-replace می‌شوند) بدون قفل خوانده می‌شوند.
**ایمنی**: تنها یک قفل در کل کلاس، هیچ solve یا تخصیص سنگین زیر قفل نیست، `Append` فقط از `Record` (زیر قفل) صدا زده می‌شود — احتمال بن‌بست صفر. خروجی: snapshot همیشه مربوط به یک مرز گام پذیرفته‌شده است، نه مخلوط نیمه‌کاره.

### 4.3 `AcTwoPort.cs` + `AcTwoPortSweep.cs` — حذف بایاس تکراری (VH-06)
`AcTwoPort.Run` به سه بخش تقسیم شد: `Prepare` (اعتبارسنجی پورت‌ها + کپی نودها + `PassiveNetwork.Compile` + `BiasedAcCircuit.Create` یعنی بایاس DC نیوتن + شناسهٔ probe) ← `RunPrepared` (دو آزمایش AC و گزارش، به‌ازای هر فرکانس) ← `Run` عمومی (رفتار و ترتیب استثناهای قبلی را دقیقاً حفظ می‌کند). `AcTwoPortSweep.Run` یک‌بار `Prepare` می‌زند و در حلقهٔ فرکانس فقط `RunPrepared` را صدا می‌زند؛ اگر Prepare رد شود، به مسیر قدیمی per-fallback می‌افتد تا هر سطر دقیقاً همان refusal قبلی را بدهد.
**ایمنی**: `LabElement` و `ParameterSpec` immutable‌اند و `BiasedAcCircuit` خروجی فقط‌خواندنی است؛ ماتریس AC در هر فرکانس جداگانه assemble/factorize می‌شود (عدد فرکانسی عوض نشده). تست‌های `AcTwoPortTests` از مسیر `Run` رد می‌شوند.

### 4.4 `CircuitLabWindow.xaml.cs` — سه تحلیل استاتیک async (VH-03)
`OnRunOperatingPoint`، `OnRunAcFrequency`، `OnRunAcSweep` به `async void` با الگوی دقیقاً موجودِ `AcPower.cs` تبدیل شدند:
1. همهٔ اعتبارسنجی‌ها و snapshot ورودی‌ها روی UI thread (کپی لیست المنت‌ها/دیودها/منبع، کپی نودهای گراف مثل الگوی AcPower، `ElementsWithProbe`، …)؛
2. فقط حل (`NonlinearStorageSolver.OperatingPoint` + `Validate` + `MeasureProbeError`، `AcAnalysis.AtFrequency`، `AcAnalysis.SweepVoltage`) داخل `Task.Run`؛
3. انتشار/commit (`_dcSupply=…`، `_scene.Rebuild`، `RefreshSupplyReadback`، `UpdatePartObservations`، چارت، `ResultBox`) بعد از `await`، با **epoch guard** (`epoch!=_runtimeEpoch → return`) و پرچم مشترک `_passiveEffectBusy` (جلوگیری از هم‌پوشانی، همان قرارداد بقیهٔ handlerها) و `finally` برای آزادسازی پرچم.
`MeasureProbeError` به هستهٔ static با پارامتر صریح + یک overload راحتی برای dispatcher split شد (فراخوان دیگر: `OnProbeModeChanged` — همگام ماند).
**اثر**: فریز چند-ثانیه‌ای UI هنگام OP/AC/61-point sweep حذف شد؛ اگر تحلیل وسط راه invalidate شود، نتیجهٔ قدیمی منتشر نمی‌شود.

### 4.5 `CircuitLabWindow.xaml.cs` — debounce جستجوی پالت (H-11)
`OnPaletteSearchChanged` به‌جای rebuild فوری، یک `DispatcherTimer` 250ms ری‌استارت می‌کند؛ `OnPaletteFamilyChanged` (کلیک عمدی) همچنان فوری است.

### 4.6 `NativeCircuitCanvas.cs` — رد صریح ماتریس سینگولار (BUG-02، گزینهٔ کم‌ریسک گزارش)
- `SolveGaussian` و `SolveComplexGaussian`: اگر پیووت بعد از جابه‌جایی `< 1e-12` باشد → `return null` (به‌جای تقسیم بر کلَمپ و جواب ساختگی).
- مسیر DC (`SolveFreeFormMna`): رشتهٔ `* REFUSED: …` برمی‌گردد؛ نه `SchematicSolved` شلیک می‌شود نه `LastSpiceNetlist` به‌روز می‌شود.
- مسیر گذرا: توقف حلقه و نگه‌داشتن آخرین حالت به‌جای یکپارچه‌سازی حالت ساختگی.
- مسیر AC Bode: کف خودِ روش (‎−140dB = 20log10(1e-7)) برای این و همهٔ فرکانس‌های بعدی، به‌جای پاسخ ساختگی.
**دامنه**: فقط این فایل (محدوده Circuit Lab). ۹ موتور دیگر فهرست BUG-02 (DSP/RF/Robotics) باقی ماندند — مهاجرت به `DenseLu` پروژهٔ جداگانه‌ای است.

### 4.7 `CircuitLabWindow.Scope.cs` — skip رندر اسکوپ در پنل مخفی (M-07)
اول `RenderScopeFrame`: اگر `ScopePanel.Visibility != Visible` → return. بازرسی XAML نشان داد **همهٔ کنترل‌هایی که `RenderScopeFrame` و `RenderScopeHistory` لمس می‌کنند داخل `ScopePanel` هستند** و `ShowScope` هنگام باز کردن پنل دوباره رندر می‌کند — پس هیچ حالتی کهنه نمی‌ماند. هیچ تستی این متن‌های UI را نمی‌خواند (بررسی شد).

### 4.8 `CircuitLabWindow.Workbench.cs` — جلوگیری از شبکهٔ سرگردان در وایر مستقیم
در `ConnectWorkbenchPins` مسیر «هر دو پین بی‌شبکه»: اگر `Connect` برای پین اول یا دوم رد می‌شد (پینِ فرسوده از کامپونندهٔ حذف‌شده و …)، شبکهٔ تازه‌ساخته‌شده به‌صورت ghost باقی می‌ماند و پیام «CircuitGraph updated» دروغ می‌گفت. حالا مانند `InsertSelectedPinIntoBreadboard` (الگوی موجود خودِ فایل): شکست پین اول ← `RemoveEmptyNet`؛ شکست پین دوم ← `Disconnect` پین اول + `RemoveEmptyNet` و پیام دقیق.

### 4.9 `CircuitLabWindow.Insertion.cs` — ادغام snapshotهای پشت‌سرهم (VH-01 جزئی)
`DropGestureGuard.Require` با خواندن کاملِ بدنه تأیید شد که **خالص است** (فقط می‌خواند). پس در `CommitComponentDrop` یک `SnapshotBenchDocument()` به‌جای دو/سه فراخوانی پشت‌سرهم (guard ← dispatch بدون هیچ modal یا mutate در بین) کافی است: هر مسیر drop (physical/glyph/native) اکنون baseline مشترک می‌گیرد و **re-read بعد از `MessageBox` تأیید shunt حفظ شده** (آن یکی واقعاً لازم است). چرخهٔ کامل درگ: ۸ snapshot → ۵. رفتار منتشرشده یکسان است؛ فقط یک round-trip کمتر روی UI thread.

---

## 5. آنچه **عمداً** رفع نشد (و چرا)

| مورد | دلیل |
|---|---|
| CR-01 (جریان DC سلف `Vdiff×1e12`) | اصلاح numerics؛ نیازمند بنچمارک قبل/بعد توسط مالک؛ ریسک «خراب‌کردن جواب درست» |
| VH-01 (JSON round-trip در هر درگ) | نیازمند `LabProject.Clone()` عمیق + حفظ دروازهٔ اعتبارسنجی `FromJson`؛ نوشتن clone بدون کامپایلر = ریسک جاافتادن فیلد |
| VH-02 (بازسازی 3D در هر ویرایش/ماوس) | ۵۶ محل فراخوانی؛ throttle طراحی می‌خواهد نه patch |
| VH-04/VH-07، H-02..H-08، H-12/H-13 | بازطراحی تخصیصال موتور/اسکوپ؛ بدون بنچمارک و تست، «بهینه‌سازی» = ریسک |
| BUG-08 (پارک teardown)، BUG-11 (modeless EditSession) | چرخهٔ حیات async و طراحی session؛ بدون تست تزریق، دست‌زدن خطرناک است |
| BUG-10، ۹ موتور BUG-02 | خارج از محدودهٔ تثبیت Circuit Lab / P4 نمایشی |
| H-05/H-06/H-09/H-10 | نیازمند profiling (dotTrace) طبق خودِ گزارش |

---

## 6. مقایسه با رقبا (پژوهش اینترنت + `docs/COMPETITOR_STUDY.md` R252-a)

۱۰ رقیب PC-Scope بررسی شد؛ خروجی کلیدی برای **این فاز** (تثبیت، نه فیچر):

- **نقاط قوت ما که رقبا ندارند**: اتصال سخت‌افزاری ENF، بنچبرد نان‌برد سه‌بعدی، کمپین‌های عدم قطعیت/نویز، دسکتاپ آفلاین، صداقت عددی (رد صریح سینگولار، provenance).
- **کاستی‌های ما نسبت به بازار** (برای فازهای بعد، نه الان): اشتراک‌گذاری مرورگری، انیمیشن زندهٔ جریان، شبیه‌سازی حین درگ، import مدل‌های SPICE فروشنده (`.subckt`)، آپشن رایگان سخاوت‌مندانه (رقبا: Falstad رایگان کامل، LTspice رایگان بدون سقف، CircuitLab با سقف ۱۰ جزء، EveryCircuit با سقف ۵ جزء).
- **گپ‌های مستندشده داخلی** (از R252-a): نبود مِنی‌مپ envelope (بزرگ‌ترین گپ رندر)، نبود CIC-before-wire، نبود run recorder، `OnStreamTick` روی UI thread.
- نکتهٔ آماری بازار (2026): LTspice هنوز مرجع رایگان full-SPICE است ولی UI قدیمی دارد؛ Falstad سریع است ولی SPICE نیست — یعنی «پایدار + صادق + دسکتاپ» جایگاه ماست، نه رقابت مرورگری.

---

## 7. وضعیت کیفیت این نوبت

- **`tools/static_checks.py` روی درختِ تغییریافته**: `RESULT: 41 of 384 checks FAILED` (343 PASS).
- **`tools/static_checks.py` روی درختِ پریستاین** (HEAD دست‌نخورده از طریق `git worktree`): `RESULT: 41 of 384 checks FAILED` (343 PASS).
- **دیف نام‌های شکست‌خورده: کاملاً یکسان (41 = 41)** — یعنی این تغییرات **صفر شکست جدید** ایجاد نکرده‌اند. baseline واقعی این شاخه ۴۱ است (اسناد عدد «۲۸ از ۳۸۳» را برای checkout/شاخهٔ دیگری ثبت کرده‌اند — این مغایرت از قبل وجود داشته و ربطی به این نوبت ندارد). جزئیاتی که فایل‌های تغییریافته را نام می‌برند (`.Exists(`، `.Conjugate(`، قانون volt-tick) همگی الگوهای **از قبل موجود** در کد دست‌نخورده‌اند و در هر دو اجرا یکسان ثبت شده‌اند.
- **هیچ تست بلندی اجرا نشد** (طبق درخواست). مالک باید اجرا کند:
  1. `dotnet build` روی Windows (این تنها کامپایلر-اورکل است — درس R673)؛
  2. SelfTest معمولش (به‌ویژه: `AcTwoPortTests`، تست‌های free-form DspLab، تست‌های اسکوپ/`ScopeCapture*`، `LabDiagnosticLogTests`، `LabMeshOptimizationTests`)؛
  3. بنچمارک‌های گزارش: B-CR01 (جریان سلف)، B-VH05 (‎−۹۰٪ Exp)، B-VH06 (‎−۷۰٪ sweep)، B-VH03 (زمان UI)، B-VH08 (۰ race)، B-REG (بدون رگرسیون).

---

## 8. قدم‌های پیشنهادی بعدی (مشترک)

1. مالک: build + SelfTest + بنچمارک‌های بالا؛ اگر سبز بود، این ۷ فایل commit/push و PR.
2. در صورت سبزی: موج بعد با اولویت — **CR-01** (با بنچمارک)، **VH-01** (با clone API + حفط دروازهٔ validation)، **BUG-08/11** (با تست تزریق)، سپس موج موتور (VH-04/VH-05 باقی‌مانده/H-02/H-03).
3. برای release: بستن P1های S16، REL-004، و چک‌های save/load و کتابخانه/گرافیک توسط مالک.

---

### پیوست — فایل‌های تغییریافته در این نوبت

```
OcsFFT_Solution/src/OcsFFT.App/Controls/NativeCircuitCanvas.cs        (+BUG-02)
OcsFFT_Solution/src/OcsFFT.App/Views/CircuitLabWindow.Scope.cs        (+M-07)
OcsFFT_Solution/src/OcsFFT.App/Views/CircuitLabWindow.xaml.cs         (+VH-03 ×3، +H-11، MeasureProbeError split)
OcsFFT_Solution/src/OcsFFT.Core/Lab/Analysis/AcTwoPort.cs             (+VH-06 Prepare/RunPrepared)
OcsFFT_Solution/src/OcsFFT.Core/Lab/Analysis/AcTwoPortSweep.cs        (+VH-06 sweep یک‌باره)
OcsFFT_Solution/src/OcsFFT.Core/Lab/Solver/DiodeModel.cs              (+VH-05 کش سازنده)
OcsFFT_Solution/src/OcsFFT.Core/Lab/Solver/TransientSession.cs        (+VH-08 _historyGate)
```

---

## پیوست: پیشرفت بازبینی خط‌به‌خط — دور دوم (۲۰۲۶-۱۲-۱۷)

**کامل خوانده شد (خط‌به‌خط):** `CircuitLabWindow.Workbench.cs` (۱۸۱۰)، `Insertion.cs` (۳۵۵)، `BoardDrag.cs` (۹۸)، `Effects.cs` (۵۶) + انضباط پرچم `_passiveEffectBusy` در هر سه هندلر جدید، `CircuitGraph.cs` (۵۶۶)، `BreadboardInsertion.cs` + `.Inline.cs` (۲۹۶)، `TransientSession.Schedule/SourceBoundaries/ThermalEvidence` (۳۲۲)، `ScopeHistoryStore.cs` (۷۹ + همهٔ کاربران)، `Balance.cs` (۹۳)، `AcAnalysis.Assemble/SweepVoltage/SolveComplex`، `DiodeModel.Extension` (تأیید اینکه `ExtendedCurrent` هم از همان مسیر کش‌شده عبور می‌کند).

**در این دور فیکس شد (committed در `13b6550`):** ۴.۸ ghost-net rollback وایر مستقیم، ۴.۹ ادغام snapshot درگ (VH-01 جزئی)، و گسترش کش دیود به ثابت‌های شاخهٔ بالای vcrit.

**معماری ایمنی تأیید شد (بدون نقص):**
- ۲۳ هندلر `async void` بدون `catch` محلی وجود دارد — اما همه به calleeهایی با `catch (OperationCanceledException) + catch(…ArgumentException/InvalidOperationException)` واگذار می‌کنند و **`App.OnDispatcherUnhandledException`** (با fault-storm detection، dedup مودال، `CrashWatch` و `e.Handled=true`) هر استثنای غیرمنتظرهٔ UI را می‌بلعد و اپ ادامه می‌دهد. طراحی عمدی است؛ نیاز به تغییر ندارد.
- `TransientSession` تنها مالک `ScopeHistoryStore` است و Append/Snapshot هر دو زیر `_historyGate` (VH-08) انجام می‌شوند.
- `LabExpansionHubWindow.OnRunAssistant` بدون catch محلی است ولی زیر همان شبکهٔ ایمنی سراسری است.

**باقی‌ماندهٔ داغ برای ادامه:** `AcAnalysis.Assemble`-per-point (H-07 — نیازمند تقسیم API + benchmark؛ LU برای n=64 حدود ۸n³ flop در هر نقطه)، `ScopeHistoryStore.Append/Snapshot` (H-08 — نیازمند طراحی بازاستفادهٔ بافر)، باقی‌ماندهٔ VH-01 (نیازمند `LabProject.Clone()` واقعی)، VH-02 (throttle هر-حرکت درگ) و پوشهٔ `Editing/` (≈۱۳۰ فایل کوچک با الگوی validate-first که نمونه‌هایش عاری از نقص بود).

**تکمیل دور دوم:** `CircuitLabWindow.xaml.cs` (۲۰۸۶ — **کامل**)، `Scope.cs` (۳۹۰ — کامل؛ rollback پیوست scope و مسیر presentation-only درست)، `ElectricalVisuals.cs` (۳۶۲ — کامل؛ pin کردن frame قبل از دیالوگ ذخیره، گارد `_runtimeBusy` در snapshot)، `StarterCircuits.cs` (۳۸۴ — کامل؛ همان‌جا `SnapshotBenchDocument` کامل است: JSON round-trip عمدی به‌عنوان دروازهٔ اعتبارسنجی save/load)، `Passives.cs` (۳۰۶ — کامل؛ همهٔ ویرایشگرهای passive fail-closed). هیچ نقص جدیدی پیدا نشد. دو پرسش معماری هم روشن شد: (۱) `PublishNativeValueDraft` بعد از هر مودال `Matches(SnapshotBenchDocument())` تازه می‌گیرد — gap مودال همیشه رد می‌شود؛ (۲) snapshot قبل از مودال در `OnConfigureSelectedPassive` عمداً فقط منبع ساخت draft است، نه baseline تأیید.

**ادامهٔ دور سوم:** `ProjectPhysical.cs` (۱۴۲ — دروازهٔ مرکزی `AdoptPhysicalProjectAtomically`) + کل زنجیرهٔ تراکنش `ProjectPublicationJournal.Apply` → `ProjectPublicationPlan.Execute` → `ProjectDocumentPublisher` خوانده شد: **تازگی سه‌بار تأیید می‌شود** (قبل از publish، بعد از preflight، و برابری کانونی دقیق بعد از publish) و شکستِ بعد از publish با `publish(Before())` بازیابی می‌شود؛ `RecoveryFailed` → `RequiresReset`. `FriendlyTerminalWiring` (۲۳۰)، `ProjectPhysicalHarness` (۳۳۲ — هر مسیر جهش با `Finish` = اعتبارسنجی کامل)، `Appearance.cs` (۳۴۶)، `JumperBatch.cs` (۳۲۰) هم کامل خوانده شدند. اسکن ساختاری ۱۱۵ فایل باقی‌ماندهٔ `Editing/`: صفر مشکل واقعی (۴ مورد اولیهٔ heuristic همگی false positive از آب درآمدند).

**فیکس جدید:** ذخیرهٔ draft و خروجی CSV در `JumperBatch.cs` قبلاً با `WriteAllText` مستقیم بود (برخلاف استاندارد `temp+Move` بقیهٔ خروجی‌های همین پنجره) — حالا با الگوی اتمیک پروژه (فایل موقت با Guid + `File.Move(...,true)` + پاک‌سازی در `finally`) نوشته می‌شود؛ قطع نوشتن دیگر draft/CSV قبلی را نمی‌شکند.

**ادامهٔ دور سوم (۲):** `Diffusion.cs` (۲۸۹)، `Jumpers.cs` (۲۳۳)، `JumperGeometry.cs` (۲۶۴)، `ElectricalHistory.cs` (۲۳۳)، `PublicationHistory.cs` (۱۷۴ — کامل‌کنندهٔ داستان undo/redo: callback انتشار دوربین/انتخاب را در `finally` برمی‌گرداند)، `Schedule.cs` (۱۹۹ — همهٔ اکشن‌ها زیر `RequireRuntimeScheduleOwner`) — همه خوانده شدند؛ صفر نقص منطقی. الگوی سه‌لایهٔ jumper (prepare ← check با گارد version/epoch ← apply با acknowledgement) درست است و rollback ساخت jumper امن است (`RemoveJumper` هرگز throw نمی‌کند؛ `AddJumper` قبل از افزودن اعتبارسنجی می‌کند).

**فیکس‌های اتمیک (۳ مورد دیگر، commit `af6cfdf`):** ذخیرهٔ draft و خروجی CSV در `JumperGeometry.cs` و export در `Diffusion.cs` هم به الگوی `temp+Move` ارتقا یافتند. سایر `WriteAllText`‌های مستقیمِ App عمدتاً **محتوای بازتولیدشدنی** (CSV محاسبه‌شده، diagnostics) هستند — طبق قاعدهٔ «فقط فیکس‌های ارزشمند و امن» دست نخوردند؛ دادهٔ دست‌نویس کاربر (draftها) و خروجی‌های بزرگ پنجره همه اتمیک شدند.

**ادامهٔ دور سوم (۳):** `ProjectPhysicalRuntime.cs` (۲۳۱ — play/tick/pause با مالکیت token و epoch؛ fault فقط prefix پذیرفته‌شده را publish می‌کند؛ هر publication با match تازهٔ سند)، `AuthoredWireBends.cs` (۲۲۴ — سه‌گانهٔ prepare/check/apply با fingerprint و re-validate کردن clearance روی worker قبل از هر undo/redo)، `FeatureAccess.cs` (۲۰۹ — F1 finder و Ctrl+Z/Y با احترام به فوکوس TextBox)، `Generator.cs` (۲۰۶) و `DcSupply.cs` (۲۰۰) — هر دو با الگوی attach-with-rollback و queue کردن ویرایش هنگام اجرای session)، `JumperClearance.cs` (۲۱۱ — گارد generation/version/epoch و رد شدن margin منفی توسط ctor خود `JumperClearanceOptions`). همه کامل خوانده شدند؛ **صفر نقص، صفر فیکس لازم**.

**ادامهٔ دور سوم (۴) — پایان پوشش `CircuitLabWindow` در سطح ساختاری:** `InstrumentLayout.cs` (۱۵۰ — drag/click/rotate با `RestoreInstrumentPreview` مشروط به برابری preview bytes و `click=false` بعد از refusal)، `ScopeEvents.cs` (۱۴۹ — resolve روی frame تازه به‌جای اتکا به relative time قدیمی)، `HistoryFiles.cs` (۱۰۲ — `Matches` بعد از هر مودال، نوشتن اتمیک با readback، alignment سخت‌گیرانهٔ import). سپس **اسکن‌های ساختاری روی کل ۱۰۶ partial**:
- جفت‌شدن پرچم‌های `_passiveEffectBusy`، `_runtimeBusy`، `_cableShapeBusy`، `_libraryPlacementBusy`، `_jumperClearanceBusy`، `_authoredBendBusy`: **هر `=true` دقیقاً یک `finally =false` دارد — صفر نشت پرچم** (قفل UI غیرممکن از این مسیر).
- همهٔ `await Task.Run`ها `catch` دارند (۰ مورد بدون catch).
- ۴ مورد `Task.Run` بدون epoch: همگی توجیه‌شده — `OpenSimpleAnalogLibrary` (publish بعداً fresh-snapshot تأیید می‌کند) و سه‌تای cable/bend با گارد `version+token` به‌جای epoch (محور درست: نسخهٔ هندسهٔ صحنه نه epoch اجرا).

با این‌ها **پوشش خط‌به‌خط تمام partialهای بزرگ + پوشش ساختاری تمام partialهای کوچک `CircuitLabWindow` کامل شد.**

---

## ادامهٔ ۵ — ریشه‌یابی۱۴ شکست selftest و فیکس آن‌ها (۲۰۲۶-۱۲-۱۷)

### قضاوت اولیه با مدرک (پیش از فیکس)
هر ۱۴ شکست در دامنهٔ **هندسه/نشست/چرخش native + CAD باند مقاومت** بود و هیچ‌کدام از ۱۵ فیکس قبلی (DiodeModel/TransientSession/AcTwoPort + UI handlerها) به این دامنه وصل نمی‌شد:
- گراف وابستگی: مسیر کامل `NativeRotationDraft`/`NativePoseReview`/`NativeProjectInsertion`/`NativeSeatGeometry`/`BreadboardInsertion` → **صفر ارجاع** به فایل‌های تغییریافته.
- دامنهٔ diff من = ۱۳ فایل (۸ UI + ۴ Analysis/Solver + ۱ گزارش)؛ هیچ فایلی از `Lab/Editing/`.
- آخرین commit خودِ این کدها = `fe8500e` (commit ریشه).

### ریشهٔ خوشه‌های A/B/C — ۱۲ مورد از ۱۴ (یک باگ واحد)
**عدم تطابق دو فرمول ارتفاع برای بستهٔ غیرمحوری (radial):**

| محل | فرمول Z |
|---|---|
| `NativeSeatGeometry.BodyHeight` (مبنای `AtTerminal` و `ExpectedHeight`) | `H/2 + Clamp(H×0.25, 1.5mm, 3.0mm)` ← طراحی جدید |
| `BreadboardInsertion.Plan` و `PlanInline` | `H/2 + 1.2mm` ← legacy |

اختلاف ≥۰٫۳ میلی‌متر ≫ tolerance ‏`1e-8` → دقیقاً:
- **C** (`NativePoseCopperTests:33`): `Ready=true` ولی `Same(Plan.Placement, pose)=false` چون planner Z را بازمحاسبه می‌کرد و proposed.Z را نادیده می‌گیرد.
- **A** (سه `ReadyForPreparation=false`): نشست در Z legacy، review با `ExpectedHeight` جدید → finding بلاک‌کنندهٔ `WrongHeight`.
- **B** (سه `ArgumentException: no accepted exact terminal turn`): گیت پذیرش فیکسچر `Ready && Same(...)` برای همهٔ ترکیب‌ها رد می‌شد.
- محوری‌ها (axial): هر دو فرمول یکسان → پاس؛ **همان الگوی شکست‌ها**.

**فیکس (`4676a12`)**: هر دو سایت planner → `NativeSeatGeometry.BodyHeight(footprint, pins.Count)`. محوری ۲پایه bit-for-bit بدون تغییر؛ `LegacyBodyHeight`/`IsAtInsertionHeight` (خوانش سند قدیمی) دست‌نخورده.

### ریشهٔ خوشهٔ D — ۲ مورد (یک تناقض تستی)
`PackageAssetVisualTests` (App) برای `Encode(1000,5)` ‏**۴ باند** («دو رقم معنادار + ضریب + تلرانس» = قرارداد واقعی قهوه-سیاه-قرمز-طلایی) می‌خواست، `WorkbenchGeometryRegressionTests` (Core) **۵ باند** (`[1,0,0,1,10]`) — هرگز همزمان قابل پاس شدن نبود. حلقهٔ `digits=3`‌اول همیشه کد۵بانده می‌داد.

**فیکس (`b777fff`)**: سیاست تلرانس‌محور — تلرانس خشن `{5,10,20}٪` → اول ۲ رقم (۴بانده، قرارداد دنیای واقع)؛ تلرانس دقیق `{0.05..2}٪` → اول ۳ رقم (۵بانده)؛ با fallback به عرض دیگر برای مقادیر غیرقابل‌نمایش (مثل `1050Ω`، `0.1Ω`). ادعای اصلی تست Core (باندها از مقدار محاسبه می‌شوند، نه پالت hardcode) حفظ شد؛ assertion به `[1,0,2,10]` به‌روزرسانی شد. `AddAxialResistorBands` از قبل هر دو چیدمان ۴/۵بانده را دارد ✓.

### لبهٔ شناخته‌شده (سند‌های قدیمی)
اگر سندی از build قبلی بستهٔ غیرمحوری را در Z legacy نشانده باشد: review امروز هم `WrongHeight` می‌دهد (پیش‌از فیکس هم بود) و keyboard-move پس از فیکس با پیام واضح «Planner proposed a different pose» رد می‌شود — راه‌حل: بلند کردن و re-drop (در همان لحظه به صفحهٔ جدید نشست می‌کند). baseline منتشرنشده، کاربر نهایی قدیمی وجود ندارد.

### اعتبارسنجی
- parse tree-sitter: ۴/۴ فایل OK؛ diff دقیقاً ۴ تغییر مورد انتظار (+۵/−۷).
- `tools/static_checks.py` در حال اجرا (نتیجه در ادامه ثبت می‌شود؛ baseline = 41/384).
- **در انتظار**: push (قطعی TLS به github.com در sandbox — retry می‌شود) و **اجرای selftest توسط کاربر** — انتظار: ۱۴ → حداکثر ۰ (۱۲ فیکس ارتفاع +۲ فیکس باند).

---

## ادامهٔ ۶ — تریاژ کامل باگ‌های report.txt و فیکس دو مورد باز (۲۰۶-۱۲-۱۷)

### وضعیت واقعی جدول BUG-01..11 (با کد، نه با گزارش — گزارش در این موارد قدیمی بود)

| باگ | وضعیت واقعی | شاهد |
|---|---|---|
| BUG-01 Rewire نیمه‌کاره (P1) | ✅ قبلاً فیکس | validate مقصد قبل از Disconnect + rollback با `_graph.Connect(pin,from)` |
| BUG-02 پیووت کلمپ‌شده (P2) | ✅ **فعلاً فیکس شد (این دور)** |۹ موتور → `DenseLu`؛ canvas از قبل فیکس بود |
| BUG-03 SendHistory Limit=0 (P3) | ✅ قبلاً فیکس | `if(Limit==0){ResetCursor();return;}` |
| BUG-04 بازنویسی Title در Save (P4) | ✅ قبلاً فیکس | `Title = _documentTitle` |
| BUG-05 Place غیراتمی (P2) | ✅ قبلاً فیکس | `Enum.IsDefined(PinElectricalType)` قبل از `AddComponent` |
| BUG-06 Ground در MergeNets (P2) | ✅ قبلاً فیکس | انتقال پرچم داخل خود `MergeNets` |
| **BUG-07 Dispose زیر CTS در حال استفاده (P3)** | ✅ **فعلاً فیکس شد (این دور)** | حذف هر دو `_runtimeCancellation?.Dispose()` در Resume/fresh-start |
| BUG-08 پارک ابدی teardown اسکوپ (P3) | ❌ باز — نیازمند تصمیم طراحی (سناریوی شکست planar detach) | `Task.Wait()` روی TCS در `OscilloscopeWindow:14169` هنوز هست |
| BUG-09 سرریز cast پین (P3) | ✅ قبلاً فیکس | اعتبارسنجی `IsFinite`/بازه/تمامیت قبل از `(int)number` |
| BUG-10 پیش‌فرض‌های readout (P4) | ❌ باز — فقط نمایشی | گره مفقود→0 و R<0→0.1Ω در canvas |
| BUG-11 سشن per-window (P4) | ❌ «ریسک طراحی» نه باگ فعلی | طراحی معامله‌ای modal تا زمان modeless |

### فیکس BUG-02 — مهاجرت ۹ موتور به `DenseLu` (R297)
مالک مستندات پروژه دقیقاً همین را می‌خواست: `DenseLu.cs` می‌گفت «نه نسخهٔ خصوصی Gaussian هنوز زنده‌اند؛ هر کدام پیووت را به `1e-12` کلمپ می‌کند و جواب موجه-اما-غلط می‌دهد».
- `RfLabEngine.SolveLinearSystem` · `RoboticsAdvancedLabEngine.SolveNxN` · `RoboticsGapClosureEngine.SolveLinearN` · `RoboticsLabWorldEngine.Solve3x3` · `DspGapClosureEngine.SolveRealLinear` · `DspPhaseAH1ZeroGapEngine.GaussianSolve` · `DspPhaseT2StandardEngine.SolveLinearSystem` (ورودی ۱-پایه → فشرده‌سازی ۰-پایه) · `DspPhaseW2Engine.SolveLinearSystem` · `ModernControlAndCircuitsEngine.SolveSmallLeastSquares` (نرمال‌شده با ridge `1e-9` حفظ شد)
- رفتار: سیستم تکین حالا `SingularMatrixException` با نام ردیف/گره می‌دهد (آستانهٔ scale-aware)؛ سیستم‌های خوب‌شرط همان جواب قبلی را می‌دهند (همان الگوریتم LU با pivot جزئی). بلوک ورودی با کپی دقیق `[0..n)` حفظ می‌شود؛ `n<=0` → آرایهٔ خالی مثل قبل.
- `using Enf.OcsFFT.Core.Lab.Solver;` به هر ۹ فایل اضافه شد. جمع: **۱۰ فایل، +۱۵۳/−۲۳۴ خط**؛ tree-sitter: **۱۰/۱۰ OK**.

### فیکس BUG-07
حذف هر دو `_runtimeCancellation?.Dispose()` در `CircuitLabWindow.ProjectPhysicalRuntime.cs` (شاخهٔ Resume و شاخهٔ شروع تازه) + توضیح کامنت. CTS بدون WaitHandle توسط GC امن بازیابی می‌شود؛ dispose زیر پای worker باعث `ObjectDisposedException` بلعیده‌شده به‌عنوان «FAULT MAIN PHYSICAL» می‌شد.

### راستی‌آزمایی selftest کاربر
اجراهای اخیر کاربر: **۳۸۴,۳۸۸ پاس / ۰ خطا** (ولی با فیلتر بخش، فقط۸۵ کیس Circuit Lab). برای تأیید نهایی فیکس۱۴تایی قبلی + این دور، **یک bar master run بدون فیلتر** لازم است (فلترِ بخش۷۳۴ کیس را رد می‌کند).

## ادامهٔ ۷ — VH-01: حذف round-trip JSON از مسیرهای داغ ویرایش (۲۰۲۶-۱۲-۱۷)

**مسیر اجرا (تأییدشده توسط کاربر: «فعلا بریم جلو»):** VH-01 → BUG-08 → smoke ذخیره/بارگذاری.

### ریشهٔ مسئله
دو مسیرِ تولیدی، سند را کامل سریالایز و دوباره پارس می‌کردند:
1. **`ProjectPhysicalEdits.Copy`** — قبل از **هر** تراکنش ویرایش فیزیکی (drop/move/rotate/connect/… و باز کردن هر دیالوگ `ProjectPhysical*`): `LabProject.FromJson(project.ToJson())`.
2. **`SnapshotBenchDocument`** — قبل از هر شروع درگ/دیالوگ/عملیات تاریخچه روی نخ UI: درگِ درج (Insertion)، `BoardDragSession` (دو بار)، `AnalogLibrary` (دو بار برای امضا)، `HistoryFiles` (۲–۳ بار)، `FinishComponentDrag` (تا ۴ بار).

### آنچه ساخته شد (۵ فایل، بدون قابلیت جدید)
- **`LabProject.Clone()`** (`Domain/LabProject.cs`): کپی عمیق در-حافظه با همان محتوای `FromJson(ToJson())`. استرکچرها (`Graph`، `Breadboards`، `BreadboardSeats`، `WireRoutes`، تجهیزات، `PhysicalParts`، `PhysicalSettings`، `State`، `Placements`) عمیق کپی می‌شوند؛ رکوردهای `PartValue` **عمداً مشترک**‌اند — در کل کد فقط با `ValueMap.Set` جایگزین کلی می‌شوند و هیچ‌جا in-place mutate نمی‌شوند (grep اثبات: هیچ `.Primary =` / `.Source =` / `.Typ =` روی رکوردهای موجود نیست). `ProjectPhysicalSettings.Clone()` اضافه شد (سازنده دوباره dictionary را می‌سازد؛ اشتراک storage ندارد).
- **`LabProject.ContentRefusalDetail()`**: همان چک‌های loader برای سندِ بدون فایل — `ValidateDiscreteSources` + `ValidatePhysicalParts` (پرتاب خام، مثل مسیر save) + مشکلات non-warning نشست‌ها + `Graph.IsValid`، با همان پیام‌های refusal قبلی **و** جزئیات حداکثر ۸ مشکل (مثل پیام قدیمی `read.Detail + join(problems)`).
- **`SnapshotBenchDocument`**: `Graph=_graph.Clone()` (گپِ alias-مشترکِ ثبت‌شده بسته شد) + حذف کامل دُم `FromJson(ToJson())` → `ContentRefusalDetail` با همان قرارداد `Current project snapshot was refused: …`.
- **`ProjectPhysicalEdits.Copy`**: حذف round-trip → `ContentRefusalDetail` + `Clone()` با همان قرارداد `Main-project transactional copy refused: …`.

### جاهایی که round-trip **عمداً** ماند (مدل ذخیره‌سازی است، نه کپی داغ)
`ProjectPhysicalEditSession` (دفترچهٔ staged با بودجهٔ ۴ مگاکاراکتر)، `ProjectHistoryArchive`، `ProjectPublicationPlan`/`Journal`، `ProjectPhysicalPackage` (مرز دیسک) و تست‌های persistence — همه جایی‌اند که JSON خودِ ذخیره‌سازی است.

### تست‌های طلایی (در `LabProjectTests` — کیس ثبت‌شدهٔ «the project document»)
- **`CloneMatchesTheJsonRoundTrip`**: برابری بایت‌به‌بایت `ToJson` بین original، `Clone()` و `FromJson(ToJson())` (با fixture پر: چیدمان+state+مقادیر+مقیاس‌های غیرپیش‌فرض) + ۱۳ assertion عدم-اشتراک referential برای همهٔ فیلدهای ساختاری + `ContentRefusalDetail()==null`.
- **`CloneIsIndependentOfTheOriginal`**: ایزولاسیون mutation (title/-placement/component روی کلون به اصل نمی‌رسد؛ JSON دو سند بعد از واگرایی متفاوت می‌شود).

### انحراف آگاهانه از طرح P-VH01 (با دلیل)
- **«امضای AnalogLibrary با هش ساختاری» انجام نشد.** هشِ دستیِ کاملِ سند = یک serializer دوم است که با اضافه‌شدن فیلد جدید به `LabProject` **بی‌صدا** می‌پوسد؛ guardِ امضا باز می‌شود و placementِ همزمان می‌تواند ویرایش کاربر را بی‌صدا بازنویسی کند (دقیقاً همان چیزی که این guard برای جلوگیری از آن ساخته شده). پس از VH-01 آن جریان فقط **۲× ساخت رشته بدون هیچ parse** است و per-keystroke نیست (روی کلیک placement اجرا می‌شود). توصیه: اول اندازه‌گیری در اجرای کاربر؛ در صورت نیاز واقعی، `document-revision stamp` (exact) نه هش تقریبی.
- **`ProjectPublicationJournal.ExportArchive` (M-09)**: هر ورودیِ بایگانی نسخهٔ کامل سند را نگه می‌دارد؛ تغییر آن = تغییر فرمت پایداری با migration — جداگانه و با احتیاط. `Matches` فعلاً ۱× Encode است.

### راستی‌آزمایی
- tree-sitter: **۵/۵ OK** (LabProject, ProjectPhysicalParts, ProjectPhysicalEdits, StarterCircuits, LabProjectTests)؛ `git diff --check` تمیز؛ BOM دو فایل بازگردانی شد.
- audit caller: `Copy` →۷ دیالوگ `ProjectPhysical*` + ده‌ها تست SelfTest؛ `SnapshotBenchDocument` → درج/دراگ/تاریخچه/امضا (بایت‌پایداری `ToJson` از `TheRoundTripIsByteIdentical` + تست جدید Clone پشتیبانی می‌کند).
- static_checks کاملِ مخزن در حال اجراست (لاگ: `/tmp/static_checks_vh01.log`) — نتیجه در پیام تحویل.

### برای کاربر
1. build؛ ۲. **master run بدون فیلتر بخش** (کیس‌های Clone جدید در بخش Circuit Laboratory اجرا می‌شوند؛ همچنان تأیید فیکس‌های قبلی)؛ ۳. در صورت تمایل، اندازه‌گیری B-SNAPSHOT: `Stopwatch` روی `SnapshotBenchDocument` (یا `Clone`) ×۱۰۰ روی پروژهٔ پر — انتظار میانگین «بسیار زیر ۵ms» چون بدون سریالایز است.

## ادامهٔ ۸ — BUG-08: پارک ابدی teardown اسکوپ (۲۰۲۶-۱۲-۱۷)

**وضعیت: ✅ فیکس شد** (جدول continuation-6 را جایگزین می‌کند).

### ریشه
در `OscilloscopeWindow.TeardownDevice`، شاخهٔ `planar` داخل حلقهٔ walk زنجیره: اگر detachِ planar **عملاً مرده** باشد (`planarDrainStartError != null` یا task faulted/canceled)، کد به‌جای پیگیری، thread را روی `new TaskCompletionSource<bool>().Task.Wait()` برای همیще می‌خواباند. نتیجه برای کاربر: باید برنامه را Kill می‌کرد؛ و چون park داخل `try` بود، `finally` (که خط `RUN_END` را چاپ می‌کند) هرگز اجرا نمی‌شد.

### چرا «حذف صرف wait» خطرناک بود (همان‌چه مستندات remediation گفته بود)
اگر walk تمام می‌شد، `_deviceTeardown` کامل می‌شد و گیتِ شروعِ `TryBuildSources` — که `doomed = FaultedStopping` را **فقط داخل** شرط `!gate.IsCompleted` می‌خواند — رد نمی‌شد؛ یعنی start جدید روی bundleِ جدا نشدهٔ planar (دقیقاً همان hazard که park برای جلوگیری از آن بود).

### فیکس (۲ بخش — گزینهٔ A گزارش + قانون GPT-F06/R100)
1. **`TeardownDevice`:** جایگزینی park با `break`. زنجیره از قبل هنگام اولین park در `FaultedStopping@planar` است (دقیقاً همان‌جا `OnFault` پیام «restart required» را در `ConfigHint` فرستاده)، `WaitExit` این stage دیگر هیچ‌گاه رد نمی‌شود، و `finally` حالا `RUN_END` را با حقایق «ناشناخته» چاپ می‌کند (به‌قول خود کامنت: «fields the host cannot read are unknown»).
2. **`TryBuildSources`:** خواندن `doomed` **خارج** از شرطِ تکمیلِ gate — verdict خراب دیگر از کنار گیت رد نمی‌شود (پوشش همچنین hole نهفتهٔ stageهای دیگر مثل `device` که با `else break` برمی‌گشتند). دو پیام صادقانه:
   - walk زنده → همان متن قبلی («held until its borrower actually exits» — با خروج borrower، walk ادامه می‌یابد و زنجیره تمام می‌شود؛ رفتار قبلی حفظ ✓)
   - walk مرده → «the teardown returned without a clean detach; restart the application (see the log)»
   - `_startBusyRefusal` مطابق قانون R100: فقط برای BUSY واقعی true می‌شود.

### راستی‌آزمایی
tree-sitter **OK** · `git diff --check` · BOM بازگردانی · grep: هیچ تستی متن/رفتار قدیمی park را نقل نمی‌کند · متغیرهای `runEnd*` همه قبل از `try` مقدار اولیه دارند (finally امن) · `doomed` بدون تعارض نام · متغیرهای walk (drain/trigger/previous/planar) دست‌نخورده. تست واحد جدید ممکن نبود: مسیر lifecycle مربوط به پنجرهٔ WPF است؛ خودِ `TeardownChain` دست‌نخورده و تست‌های GPT-F06 (`SelfTestCases:44028–44226`) پابرجاست.

**نکتهٔ اجرا برای کاربر:** build مجدد + اجرای master run؛ سناریوی بازگشتیِ BUG-08 (شکست detach planar) عملاً قابل بازتولید test-only نیست — پوشش از طراحیِ gate + تست‌های وضعیت زنجیره است.


---

## ادامهٔ ۹ — رفع شکست باقی‌ماندهٔ self-test: `NativeRotationFamilyTests.BoardAwareQuarterTurn` (شکستِ پیش‌فرضِ تست، نه محصول)

**نتیجهٔ اجرای کاربر پس از VH-01 + BUG-08:** `Passed:590364 Failed:1` — تنها شکست:
`UNCAUGHT in workbench reported native family exact rotation regressions — System.ArgumentException: Authored fixture found no accepted exact terminal turn for led.red.generic at NativeReviewFixture.cs:line85 at NativeRotationFamilyTests.BoardAwareQuarterTurn():line139`.

### ریشه (اثبات‌شده، نه حدس)

- **بدون regression از commitهای این دور:** چهار مسیر چرخش (`NativeRotationDraft`, `NativeProjectInsertion`, `BreadboardPackageRotation`, `BreadboardInsertion`) در `git log` همگی از `fe8500e` (پایه) دست نخورده‌اند؛ مسیرهای ۱۸۰°/۴۵°ِ همین فایل هم سبزند.
- **شکست فقط در turn=π/2 است:** چهار فراخوان `TerminalFixture` با turn=π در سه تست دیگر می‌گذرند (`NativeRotationFamilyTests.TerminalTurnHalf` ×2، `NativePoseCopperTests:87`، `NativeSeatedRotationSessionTests:25`)؛ تنها فراخوان π/2 (`BoardAwareQuarterTurn:143`) وارد حلقهٔ جست‌وجو می‌شود و پس از انواع‌کشیِ هر pose ممکن، `TerminalFixture` در خط 85 `throw` می‌کند.
- **اثبات هندسی (چرا هیچ pose‌ای برای π/2 پذیرفتنی نیست):**
  1. بورد `breadboard.solderless.830` = 63 ستون × (۵ حفره در هر فیلد + شیار 7.62mm)، گام 2.54mm؛ `BuildStrips` هر strip را **ستونِ ۵حفره‌ای در راستای Y** می‌سازد (`bb.tl.NN` / `bb.tr.NN`)؛ همسایهٔ X = strip مجاور (جدا)، همسایهٔ Y = همان strip.
  2. footprint LED با `pinPitchM=0.00254` = دقیقاً **یک گامِ بورد**؛ `TerminalOffset` = ±1.27mm.
  3. قانونِ `BreadboardInsertion.cs:71-72`: اگر هر دو پینِ ورودی `EffectiveStripId` یکسان داشته باشند → `ShuntsComponent=true` و با `allowShunt=false` (پیش‌فرض `NativeProjectInsertion`) رد صریح («Both leads would share continuous copper…»).
  4. هر ۴ heading اولیه: h=Y یا h=π → هر دو پین روی همان ستون → **شورت در همان درجِ اولیه** (Ready=false)؛ h=X آماده است اما چرخش 90° حول پینِ پیوت بردار (2.54,0) را به (0,2.54) می‌برد → پین دوم روی **همان stripِ پیوت** (شورت) یا در r=0/4 بیرون از فیلد (حفرهٔ ناموجود) → رد. شکاف شیار 10.16mm = 4×گام هم جایگزین نیست.
  5. ⇒ **روی این بورد هیچ pose‌ای چرخش 90° بومی-نشسته را برای LED دوپینِ 2.54mm نمی‌پذیرد؛ فراخوانی `TerminalFixture(..., π/2)` ذاتاً محکوم به `throw` است.** (`git log -S` نشان می‌دهد تست، قانون shunt و بازنشستگی `OfferDetachedPackageRotation` همگی در همان `fe8500e` آمده‌اند — تاریخچه shallow است و قابل اثبات نیست که این تست هرگز سبز بوده باشد.)

### قرارداد محصول (که فیکس به آن وفادار ماند)

`BreadboardPackageRotation` در doc خود می‌نویسد: «No command silently detaches a package or moves it to the bench» — نشستِ بومی 90° یا باید re-seat دقیق و غیرشورت باشد (`NativeRotationDraft`) یا **با دلیل صریح رد شود**؛ مسیر detached (`OfferDetachedPackageRotation`) نیز همان‌جا بازنشسته شده. یعنی رفتارِ درستِ این حالت **ردِ صادقانه است، نه پذیرش** — و این دقیقاً الگویِ همان فایلِ تست است (`BoardAwareRejectsFortyFive`، `FamilyNoncardinalRefusal`).

### فیکس (فقط تست — `NativeRotationFamilyTests.BoardAwareQuarterTurn`)

- بدنهٔ تست بازنویسی شد: به‌جای جست‌وجوی بی‌نتیجهٔ poseِ پذیرفته، ابتدا LED نشستهٔ معتبر با `TerminalFixture("led.red.generic", Math.PI)` ساخته می‌شود (همان مسیری که هر ۴ فراخوان π با آن سبزند)، سپس `BreadboardPackageRotation.Prepare(source, Owner, 90, pivot)` صدا زده می‌شود و **همان قراردادی که محصول مستند کرده** assert می‌شود: `Reject(...)` (یعنی `ArgumentException` از `CheckThrows<ArgumentException>`) + سند مرجع **byte-identical** می‌ماند.
- کامنتِ متد، اثبات هندسی بالا را برای نگهداری می‌سپارد.
- **پوشش از دست نرفت:** تنها پوششِ مسیرِ «پذیرشِ 90° بومی-نشسته» همین تست بود (grep: `NativeRotationFamilyTests:143/177/198/215` + caller تولیدی `CircuitLabWindow.Workbench.cs:1782`)؛ چون آن مسیر روی این بورد ناممکن است، چیزی برای پوششِ مثبت باقی نمانده. **شکاف پوششِ ثبت‌شده:** مسیر retained (`PhysicalRetainedMotion.RotateAroundTerminal` — تنها مسیر 90° کاریِ باقی‌مانده برای پارت‌های retained) تست اختصاصی ندارد.
- راستی‌آزمایی: `git diff --stat` = یک فایل، **+23/−14**؛ tree-sitter **OK**؛ `git diff --check` OK؛ فایل از اول بدون BOM بوده (همچنان بدون BOM).

**نکتهٔ اجرا برای کاربر:** build مجدد + اجرای master run؛ انتظار `Failed:0`.


---

## ادامهٔ ۱۰ — صف بهینه‌سازی: H-07 و H-08 (دو فیکس کم‌ریسکِ مسیر داغ)

### H-07 — `AcAnalysis.SweepVoltage`: اسمبلِ هر-نقطه‌ای + تخصیص LU در هر نقطه (ردیف report.txt:34، «قطعی»)

**مسئله:** هر نقطهٔ sweep (سقف ۲۰۰۰۱) کل `Assemble` را از صفر اجرا می‌کرد — اسکن ground، شماره‌گذاری نود (`Dictionary`+`List`+`branchIndices`)، تخصیص `AcSystem` با آرایه‌های n²، رشته‌های `RowLabels`/`RowNet` — و داخل `SolveComplex` یک `DenseLu` نو با ماتریس m²=4n² و برچسب‌های سطر، **در حالی که توپولوژی مدار بین نقاط ثابت است** (فقط ω عوض می‌شود).

**فیکس (bit-identical، یک فایل):**

1. **تقسیم `Assemble`** به سه تکهٔ خصوصی: `BuildStructure` (اعتبارسنجی drive، اسکن ground/datum، شماره‌گذاری نود، جمع‌آوری شاخه‌ها، برچسب‌ها — همه بدون وابستگی به فرکانس) + `AllocateSystem` + `StampSystem` (همان حلقهٔ stamp قدیمی با `Array.Clear` به‌جای آرایهٔ تازه). `Assemble` عمومی = ترکیبِ همان سه تکه؛ **ترتیب مشاهده‌پذیر، پرتاب‌ها و آر bitwise یکسان**.
2. **انتقالِ اثبات‌شده:** بلوک‌های اعتبارسنجی drive، اسکن ground و حلقهٔ stamp با اسکریپت از HEAD استخراج و byte-identical منتقل شدند (`True/True/True`)؛ تنها تغییرها `sys→structure` در مقداردهی اولیه/برچسب‌ها و حذف `return sys;` از جایِ درستش است.
3. **`SweepVoltage`:** ساختار و بافرهای سیستم **یک‌بار** (نقطهٔ اول) + **یک `DenseLu` بازاستفاده‌شده** (`SweepSolver` با همان منطق `SolveComplex`: همان چک‌ها، همان پیام‌ها، همان ترتیب). هر نقطه فقط: چکِ f≤۰ (همان رَدِ `Assemble`) → `Array.Clear` + stamp → `ValidateMeasurementRows` → `SetComplexBlockMatrix` + `Factor` + `Solve`.
4. **چرا bit-identical ممکن است:** `Factor()` برای بازاستفاده طراحی شده (کپی `_matrix`→`_lu` و pivot identity در هر بار — `DenseLu.cs:261-266`، مستندسازیِ «refactorisation is a real operation»)؛ `SetComplexBlockMatrix` کل بافرِ owned را overwrite می‌کند؛ همان arithmetic در همان ترتیب → همان عدد.
5. **حذفی به‌ازای هر نقطه:** اسکن ground، سه Dictionary/List، آرایه‌های `AcSystem` (2n²+2n)، رشته‌های RowLabels، آبجکت+ماتریس `DenseLu` (m²×2)، آرایهٔ `b`، برچسب‌های سطر. **باقی‌ماندهٔ ضروری (ریاضی):** `Factor` O(m³) چون ماتریس واقعاً به ω وابسته است + stamp O(المان‌ها) + کپی m².
6. **پوشش:** `AcAssemblyOptimizationTests` (مقایسهٔ `==` دقیق ماتریس/برچسب/B)، `AcAnalysisTests` (golden تا 1e-15)، `AcExcitationTests`، `BiasedAcDiodeTests`، `DiscreteLibraryTests`، `LabChartDataTests`، `LoadedTwoPortTests` — همه از API عمومیِ دست‌نخورده.

### H-08 — `ScopeHistoryStore`: کپی دیکشنری در هر گام + بازسازی Snapshot در هر تیک (ردیف report.txt:35، «قطعی»)

**مسئله:** `Append` در هر گامِ پذیرفتهٔ transient دیکشنری ورودی را کامل کپی می‌کرد (علاوه بر دیکشنری‌ای که خودِ caller همان لحظه ساخته)؛ `Snapshot` در هر تیک flatten + Sort + کپی/اعتبارسنجی همهٔ باکت‌ها را از نو انجام می‌داد.

**فیکس (کم‌ریسک، ۲ فایل):**

1. **`AppendOwned` (internal):** تنها فراخوانِ تولیدی، `TransientSession.Record` است که در هر گام یک دیکشنریِ **تازه** می‌سازد و دیگر هرگز لمسش نمی‌کند → مالکیت به store منتقل می‌شود **بدون کپی** (نیمی از تخصیص دیکشنریِ هر گام حذف). مسیر عمومی `Append` همان کپی دفاعی قبلی را نگه داشته — قرارداد API و تست‌ها (`BenchScopeHistoryTests`، `ScopeHistoryBandTests`) دست‌نخورده.
2. **کشِ Snapshot با `_version`:** هر appendِ موفق نسخه را bump می‌کند — **با bump قبل از `Promote`** تا خطای احتمالی میانه‌ای promotion هرگز کشِ کهنه را بر وضعیتِ نیمه‌تغییره برنگرداند؛ `Snapshot()` وقتی هیچ داده‌ای عوض نشده همان instanceِ immutable قبلی را برمی‌گرداند (flatten/Sort/کپی/اعتبارسنجی فقط وقتی کثیف). `RejectedAppendIsAtomic` و `SnapshotIsolation` با این طراحی سازگارند: پرتاب‌ها قبل از هر mutation رخ می‌دهند و snapshotهای منتشرشده immutable‌اند.
3. **باقی‌ماندهٔ ذاتی (خارج از این راند):** «شیء باکت در هر گام» = خودِ ساختار interval-bucket است (هر باکت = یک بازهٔ زمانی)؛ حذفش بازطراحی P-VH78 می‌خواهد. Sortِ هر تیک هم فقط در مسیرِ dirty می‌ماند (≤1280 عضو ≈ چند µs). **طرح کامل P-VH78** (قفل RW دور Record/Snapshot، snapshot سبای تیک، کرسر افزایشی اسکوپ، skip رندر وقتی پنل مخفی است) همچنان باز است و ریسکِ متوسطِ خودش را دارد.

### راستی‌آزمایی

tree-sitter **OK** ×3 · `git diff --check` OK · انتقال byte-identical بلوک‌های `exc`/`ground`/`stamp` با اسکریپت اثبات (`True/True/True`) · BOM: `AcAnalysis.cs` = `efbbbf` حفظ/بازگردانی شد؛ `ScopeHistoryStore.cs` و `TransientSession.cs` از اول بدون BOM (`757369`) ✓ · `static_checks` موازی در حال اجرا (`/tmp/static_checks_h07.log`) · بنچمارک ممکن نیست (بدون `dotnet`) — اما تغییرات ذاتاً کارِ هر نقطه را کاهش می‌دهند و هرگز اضافه نمی‌کنند (Clear به‌جای تخصیص، بازاستفاده به‌جای نوسازی).

**نکتهٔ اجرا برای کاربر:** build + master run؛ انتظار: تست‌های AC golden (Q تا 1e-15)، `AcAssemblyOptimizationTests` (مقایسهٔ exact)، `BenchScopeHistoryTests`/`ScopeHistoryBandTests` بدون تغییر سبز شوند و `Failed:0`.


---

## ادامهٔ ۱۱ — F-01: قراردادِ شمارشِ شکست در `SelfTestHost` (تثبیت با تستِ هدفمند)

**مسئله (report.txt:679):** تست‌های AC پس از `Check`ِ یک prerequisiteِ ناموفق با `return` زودهنگام تمام می‌شوند و assertionهای وابسته اجرا نمی‌شوند — اثبات مستقلِ نتیجه به قرارداد `Check` وابسته است؛ اگر `Check` فقط گزارش کند بدون شمارش، مجموعه‌ای که بخشی از معیارهایش اجرا نشده می‌تواند سبز دیده شود.

**بررسی (خودِ کد + شاهد تجربی):** `SelfTestHost.Check(false, ...)` دقیقاً `_failed++` + `_failures.Add(name)` + `RememberFailure(line)` می‌کند (`SelfTestHost.cs`، متد `Check`) — قرارداد **درست است**. شاهد تجربی: رانِ خودِ کاربر `Passed:590364 Failed:1` دقیقاً همان شکستِ early-returnِ `BoardAwareQuarterTurn` را شمرد، گزارش کرد و در verdict آورد. یعنی الگوی return-امنِ فعلی، مشروط به درستیِ همین قرارداد، safe است.

**فیکس (تثبیتِ قرارداد تا شکستنی‌نشدنِ بی‌صدا):**

1. **`SelfTestHost.RunCheckContractProbe(out restoredLiveState)`** — پروبِ ایزوله: state زندهٔ ران (`_log`، شمارنده‌ها، لیست شکست‌ها، `_section`، بلوک FAILURES انتهای ران) را ذخیره و عوض می‌کند؛ یک `Check` موفق + یک `Check` ناموفق (با `detail` تزریقی) می‌زند — دقیقاً الگویِ «Checkِ prerequisite سپس return»؛ نتیجه را به‌صورت `SelfTestResult` برمی‌گرداند و در `finally` همه‌چیز را بازمی‌گرداند؛ پرچم `restoredLiveState` با مقایسهٔ reference/state اثبات می‌کند بازگشت واقعاً رخ داده. داخل رانِ زنده: نه خط `[FAIL]` چاپ می‌شود، نه شمارنده‌ای نشت می‌کند.
2. **تست جدید `SelfTestContractTests`** (ثبت در section `Platform & system`، **قبلِ** متا-تست نقشهٔ section — همان section، پس ترتیب/نقشه دست‌نخورده): چهار assertion که قفل می‌کنند `probe.Passed==1`، `probe.Failed==1 && Failures.Count==1`، `!probe.AllPassed`، و `restored`.
3. **باقی‌ماندهٔ F-01 (ثبت‌شده، عمداً انجام‌نشده):** گزارشِ «تعداد assertionهای skipped» نیازمند نشان‌گذاری صریحِ شروط الزامی داخل خودِ تست‌هاست — یک طراحیِ جداگانه، خارج از محدودهٔ «بدون feature جدید»ِ این راند.

**راستی‌آزمایی:** tree-sitter OK ×2 · `git diff --check` OK · **BOM بازگردانی شد** (`efbbbf` مطابق HEAD — تلهٔ همیشگیِ `edit_file`) · فایل جدید بدون BOM مطابق بقیهٔ فایل‌های تست (`757369`) · +4 Check در ران (انتظار: 590364 → 590368 با Failed:0).

**نکتهٔ اجرا برای کاربر:** build + master run؛ چهار assertion جدید در section `Platform & system` باید سبز شوند.


---

## ادامهٔ ۱۲ — VH-02: کشفیِ طراحی قبل از پیاده‌سازی (فاز۱ِ پیشنهادیِ گزارش، بدون بازطراحی، unsafe است)

**بررسی برای شروع P-VH02 (کم‌ریسکِ ادعاییِ report.txt):**

1. **ساختار صحنه:** `_scene` یک `Model3DGroup` تخت است؛ `AddPlacedComponent` (`LabScene3D.PackageAudit.cs:112`) برای هر قطعه یک **بازهٔ چند-فرزندی** به `_scene` اضافه می‌کند (بدنه + پین‌ها + جزئیات) و **ریشهٔ per-component وجود ندارد**. پیکینگ از `_pickables` (لیست `MeshHit`) می‌خواند، نه از traversal صحنه — تغییر والدین meshها پیکینگ را خراب نمی‌کند.
2. **`RebuildPlacementPreview` = `Rebuild` کامل** با سرکوب موقت publication overlay (try/finally) — تأیید شد.
3. **⚠️ یافتهٔ کلیدی (مانع فاز۱):** `AddCircuitWires` (`LabScene3D.Workbench.cs:311`) هر انتهای سیم را با `TryGetPinPosition(graph, placements, pin, ...)` از **placements** حساب می‌کند (خطوط 341-342، 394، 443-465، 608-614) — یعنی در previewِ امروزِ هر MouseMove، **سیم‌ها دنبالِ قطعهٔ درحال‌درگ می‌روند**. اگر preview فقط `Transform` بدنه را جابه‌جا کند (پیشنهادِ کوتاه‌مدتِ گزارش)، **بدنه می‌رود و سیم‌ها/اورلی‌ها/نقاط اتصالelectrical در جای قبلی می‌مانند** = ناهمگامیِ بصریِ بدتر از وضعیت فعلی، در هر مسیرِ درگِ قطعهٔ دارای سیم. همین‌طور `ShowInsertionTargets` بعد از Rebuild و `_ledBodies` و `BeginElectricalGeometry` از همان placements ساخته می‌شوند.
4. **نتیجه:** فاز۱ِ «کم‌ریسک»ِ گزارش در عمل **medium-risk** است؛ درست‌کردنش یعنی **stratification صحنه**: ریشهٔ per-component (re-parent بازهٔ فرزندان در گروه با transform هویتی — از نظر بصری بی‌اثر و سازگار با پیکینگ ✓) + **گروه جداگانهٔ سیم‌ها** (پاک‌سازی/بازسازی فقط سیم‌ها در هر preview) + گروه‌های overlay (insertion targets / electrical / publication) که هر کدام جدا refresh شوند — و بعد `PreviewComponentDragCore` به‌جای Rebuild کامل: move ریشه + refill گروه سیم‌ها + refresh اورلی‌ها.

**تصمیم (امن‌بودن):** پیاده‌سازی این تغییرِ ساختاریِ WPF **without a runnable control test** («preview سپس commit ≡ rebuild مستقیم» + picking بعد از درگ — هر دو نیازمند اجرای UI) خارج از قانون «فیکس امن» است → **این راند پیاده‌سازی نشد**. نکتهٔ یافته بالا ثبت شد تا راند بعدی با همین دانش شروع کند: ترتیب پیشنهادی = (۱) re-parent ریشهٔ per-component در `AddPlacedComponent` (با rollback سازگار با `sceneStart`)، (۲) استخراج سیم‌ها به `_wireGroup`، (۳) preview = transform + wire-refill، (۴) کنترل‌تستِ scripted همان‌طور که طرح می‌خواهد.

**وضعیت بقیهٔ صف:** H-07 ✓ (`2c4bfc4`)، H-08 ✓ (`1d2fe6a`)، F-01 ✓ (`7da79cb`)؛ بعدی: VH-02 (با طرح فوق) سپس H-09/H-10/H-11 (همگی «قطعی» در report.txt:36-38).
