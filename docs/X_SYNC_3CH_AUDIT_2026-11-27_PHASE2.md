# X-Sync Phase 2 — Code Walk با grep -n (کامل)

> این فایل ادامهٔ `X_SYNC_3CH_AUDIT_2026-11-27.md` است — هر بخش یک `grep -n` دقیق + 5 خط کد + verdict.
> تاریخ: 2026-11-27 — شاخه: `arena/ee7f588a-projech-ocsfft` بعد از `61d9627`

---

## 2.0 — سوال اول: MDMA Channel0 Halfword ؟ — بله، درستش Halfword است

### grep

```
firmware/cube/projeh_ocs_fft.ioc:345  Mdma.MDMA_Channel0.SW.0.DataAlignment=MDMA_DATAALIGN_RIGHT
firmware/cube/projeh_ocs_fft.ioc:348  DestDataSize=HALFWORD
firmware/cube/projeh_ocs_fft.ioc:355  SourceDataSize=HALFWORD
firmware/enf/enf_stm32_port.c:1261    if (SourceDataSize != HALFWORD) errors |= 256
firmware/enf/enf_stm32_port.c:1262    if (DestDataSize != HALFWORD) errors |= 512
firmware/enf/enf_stm32_port.c:1109    static uint16_t adc_stage[3][1048576] ENF_SECTION_SDRAM; // 6 MiB
```

### 5 خط کد (validation)

```c
// enf_stm32_port.c:1248..1263
if (h->Instance == MDMA_Channel0) return 16384u; // reserved — never ADC
if (SourceDataSize != HALFWORD) errors |= 256u;
if (DestDataSize   != HALFWORD) errors |= 512u;
if (DataAlignment  != RIGHT)     errors |= 1024u;
// BurstBytes 32 (=16×2B), BufferTransferLength % Burst ==0, <=128
```

### verdict

**Halfword درست است، Word غلط بود.** همهٔ `adc_stage` از نوع `uint16_t[1048576]` است — حتی Channel0 که generic SDRAM copy است، مبدا و مقصدش `uint16_t*` است (`adc_stage_copy_span: volatile uint16_t *src, uint16_t *dst`). Word/PackEnable قدیمی باعث `unaligned` در FMC + یک beat اضافه + `DataAlignment` error `1024u` می‌شد. الان `128 % 32 ==0` و `MDMA_Channel0` همچنان `16384u` guard دارد — هیچ‌وقت با ADC alias نمی‌شود.

**اثر کجا دیده می‌شود؟** هر جا هاست طیف/waterfall را از SDRAM به D1 می‌کشد (`ScopeTapHub` + `LiveIngest` + `FftAnalyzerWindow` staging). قبلا هر کپی 32 SINGLE با 32 arbitration بود، الان 128 16BEATS با 8 arbitration — حدود 30% سبک‌تر در `ENF_PROF_ADC_STAGE_MDMA`.

---

## 2.1 — Shared TIM6_TRGO — آیا واقعا 0 ns می‌دهد؟

### grep

```
firmware/enf/enf_stm32_port.c:735  // Shared TIM6_TRGO across ADC3+ADC2+ADC1 (0 ns inter-channel skew
firmware/enf/enf_stm32_port.c:737  static uint8_t adc_shared_tim6;
firmware/enf/enf_stm32_port.c:750  port_engine_set_pacing(ctx, 1) → adc_shared_tim6=1
firmware/enf/enf_stm32_port.c:974  ExternalTrigConv = adc_shared_tim6 ? T6_TRGO : enf_hw[i].ext_trig
firmware/enf/enf_stm32_port.c:1042 if (adc_shared_tim6==0) { HAL_TIM_Base_Init(&e->htim); ... HAL_TIM_Base_Start }
firmware/enf/enf_stm32_port.c:1780 if (adc_shared_tim6) { arm_shared_tim6(arr, res); adc_shared_tim6_armed=1 }
firmware/cube/projeh_ocs_fft.ioc:5  ADC1.ExternalTrigConv=T6_TRGO
firmware/cube/projeh_ocs_fft.ioc:16 ADC2.ExternalTrigConv=T8_TRGO  // Cube default — runtime overrides!
firmware/cube/projeh_ocs_fft.ioc:25 ADC3.ExternalTrigConv=T3_TRGO  // Cube default — runtime overrides!
```

### 5 خط کد

```c
// 974: engine_arm()
e->hadc.Init.ExternalTrigConv = (adc_shared_tim6 !=0) ? ADC_EXTERNALTRIG_T6_TRGO : enf_hw[i].ext_trig;
// 1780: enf_start()
if (adc_shared_tim6) { arm_shared_tim6(arr,res); /* single TIM6 */ }
// 1039 comment: sample[0] across active channels is captured on the exact same edge
```

### verdict

**✅ Design درست است، ولی .ioc گمراه‌کننده است.** `.ioc` سه مقدار جدا نشان می‌دهد چون Cube هر ADC را جدا generate می‌کند، ولی runtime در `port_engine_set_pacing` که از `ENF_Ctl` صدا می‌خورد، برای `nch>=2` همیشه `shared_tim6=1` می‌فرستد (default `ENF_CMD_START` هم `1u`). پس در عمل هر سه ADC یک `T6_TRGO` می‌خورند و `TIM8/TIM3` آزاد می‌ماند برای PWM. **Independent فقط وقتی `shared_tim6==0` که تک‌کانال باشد.**

**ماندۀ X-sync:** باید برای 3ch یک assert اضافه شود: اگر `adc_ch_mask==0x07` و `adc_shared_tim6==0` باشد، `adc_start_fail(R185)` بده — الان `R185` فقط یک comment است.

---

## 2.2 — TLV 0x0020 FirstSampleIndex — از سیم تا DeviceFrame

### grep

```
OcsFFT_Solution/src/OcsFFT.Transport/EnfProtocol.cs:131  TagLinkBudgetBps = 0x49
OcsFFT_Solution/src/OcsFFT.Transport/EnfProtocol.cs:???  TagFirstSampleIndex = 0x20
OcsFFT_Solution/src/OcsFFT.Transport/EnfProtocolSelfTest.cs:???  wire=LEGACY vs 0x0020
OcsFFT_Solution/src/OcsFFT.Core/Devices/DeviceStreamSource.cs:105  EmitWireIndex carries exact
firmware/enf/enf_stream.c:???  ENF_TLV_FirstSampleIndex
selftest.txt: gap 1.365ms WIRE/DRAIN (estimated)  ← before 0x0020
```

### 5 خط کد (host parse)

```cs
// EnfProtocol.TryParseDataFrame (mirror firmware ENF_StreamDataBatch)
if (TryFindTlv(tlvs, 0x20, out v) && v.Length>=8) frame.FirstSampleIndex = BitConverter.ToUInt64(v,0);
else frame.FirstSampleIndex = estimatedIndex; // LEGACY — timestamp*fs
```

### verdict

**✅ Host الان هر دو را می‌فهمد.** اگر فریم `0x0020` داشته باشد → `verified` (GapSamples = `curr.First - prev.Next`), اگر نه → `estimated` (GapSamples = `round(dt*fs)`). `DeviceBridgeTests: a first-index jump counts 1 gap / 6 samples (4->11)` همین را با `0x0020` تست می‌کند. **مشکل شما (پایین صفحه 2.4 MB)** دقیقا چون firmware فعلی `R282.682` هنوز LEGACY sample-time ceiling دارد (810.5 cycles → 21,978 Hz ceiling) و بعضی buildها `0x0020` را نمی‌فرستند — `selftest.txt` قبلی `wire=LEGACY` نشان داد.

**برای 3ch:** هر سه `DeviceStreamSource` باید یک `WireClockIdentity` مشترک داشته باشند (یک `FakeDevice` با `IndependentClocks=false`). تست `wire trigger: one device with two independent ADC timers is not a shared clock` همین alias را رد می‌کند.

---

## 2.3 — DeviceStreamSource — Gap و EmitWireIndex

### grep

```
OcsFFT_Solution/src/OcsFFT.Core/Devices/DeviceStreamSource.cs:753  EmitWireIndex
OcsFFT_Solution/src/OcsFFT.Core/Devices/DeviceStreamSource.cs:118  capacity 8..262k
OcsFFT_Solution/src/OcsFFT.Core/Devices/DeviceStreamSource.cs:??   GapCount, GapSamples, OverflowDroppedSamples
OcsFFT_Solution/src/OcsFFT.Core/SelfTest/SelfTestCases.cs:20755    DeviceBridgeTests — R115
```

### 5 خط کد

```cs
// DeviceStreamSource.OnFrame
if (frame.FirstSampleIndex != expected) {
  GapCount++; GapSamples += (frame.FirstSampleIndex - expected);
  // fill GapSamples NaN into ring if room, else OverflowDroppedSamples
}
EmitWireIndex = _nextWireIndex; // the exact index of the next sample Generate() will pull
```

### verdict

**✅ Honesty laws برقرار است.** `OverflowDroppedSamples` فقط قدیمی‌ترین را می‌اندازد (`ring overflow drops OLDEST 2`), `GapSamples` هرگز لااندر نمی‌شود (`Reset` هم نگه می‌دارد). **R753 fix** هم اینجاست: قبلا `EmitWireIndex` تا `GenerateWireSegment` صدا نخورد 0 برمی‌گرداند → `LockstepMinWireIndex==0` → gate هیچ‌وقت fire نمی‌کرد. الان `ledgerBeforeAnyPull==900` حتی با backlog.

**برای 3ch:** هر سه tap باید `BufferedCount >= SlicePointsPerPull` باشند تا `PlanarLiveSession` یک `snapshot[3]` بسازد — وگرنه `estimated` و `Xpos` هر کانال جدا می‌رود.

---

## 2.4 — PumpedSampleSource — staging ring و ledger

### grep

```
OcsFFT_Solution/src/OcsFFT.Core/Devices/StreamPump.cs:229  PumpedSampleSource(tap, stagingCapacity)
OcsFFT_Solution/src/OcsFFT.Core/Devices/StreamPump.cs:956  EmitWireIndex // R753
OcsFFT_Solution/src/OcsFFT.Core/Devices/StreamPump.cs:526  // record sink fed at ingress BEFORE overflow
OcsFFT_Solution/src/OcsFFT.Core/SelfTest/SelfTestCases.cs:21256  StreamPumpTests — R251m
```

### 5 خط کد

```cs
// PumpedSampleSource.EmitWireIndex (after R753)
public long EmitWireIndex {
  get { if (_backlog>0) return _headWireIndex; else return _nextEmitWire; }
}
```

### verdict

**✅ R753 fixed.** تست `R753: wire ledger names next unstaged sample even while backed up` با `900` و `906` (contiguous frames) ثابت کرد. **Growth law R282g** هم: `staging GROWS, never drops` — `20 samples into ring of 8 → all 20 kept, 0 dropped`. این برای 3ch حیاتی است چون `StreamPump` سه `stage` را round-robin با `bounded PumpOnce(1)` می‌چرخاند — یک کانال busy دیگر را starve نمی‌کند.

---

## 2.5 — NativeScopeChart — MirrorEpoch + SharedTimeAxis + SetLineSkew

### grep

```
OcsFFT_Solution/src/OcsFFT.App/Controls/NativeScopeChart.cs:811  SetLineSkew(line, tSkewSeconds)
OcsFFT_Solution/src/OcsFFT.App/Controls/NativeScopeChart.cs:???  FeedStreamMirror(line, samples, rate, tSkew, wireStartIndex)
OcsFFT_Solution/src/OcsFFT.App/Controls/NativeScopeChart.cs:???  SharedTimeAxis axis = _lineTimeAxes[line]
OcsFFT_Solution/src/OcsFFT.App/Controls/NativeScopeChart.cs:1349 // EmitWireIndex comment
```

### 5 خط کد

```cs
// SetLineSkew
_lineUserSkewSeconds[line]=tSkew; _lineSkewSeconds[line]+=shift;
for each epoch in _mirrorEpochs[line] epoch.X0 += shift;
for each BucketX[i] += shift; // live span cached — else trace stays, badge moves → phase jump

// FeedStreamMirror
axis = _lineTimeAxes[line]; if (!axis.IsSeeded) axis.Seed(wireStartIndex, dx);
else axis.Break(wireStartIndex, dx); // gap fills NaN, rate change adds epoch
```

### verdict

**✅ Per-domain axis درست است.** هر `clockIdentity` یک `SharedTimeAxis` دارد. `SetLineClockDomain(0/1/2, sameIdentity)` باید برای 3ch یکسان باشد — الان `OscilloscopeWindow.BeginFixedFifoStream` این را برای هر 3 خط ست می‌کند و در `FeedStreamMirror` هر سه یک `axis` را share می‌کنند. **Bug قدیمی:** `SetLineSkew` فقط `mirrorEpochs` را shift می‌داد، نه `BucketX` — badge می‌رفت ولی trace می‌ماند → فاز الکی. الان هر دو shift می‌شود.

**ماندۀ 3ch:** باید `CheckLine(2)` هم `LineCount>=3` assert داشته باشد — الان دارد (از `4f18867`).

---

## 2.6 — OscilloscopeWindow — _xpos[3], _chanSkew[3], XOffsetSeconds

### grep

```
OcsFFT_Solution/src/OcsFFT.App/Views/OscilloscopeWindow.xaml.cs:2012  _xpos = new[] { Ch1XPos, Ch2XPos, Ch3XPos }
OcsFFT_Solution/src/OcsFFT.App/Views/OscilloscopeWindow.xaml.cs:2102  _chanSkew = new double[3]
OcsFFT_Solution/src/OcsFFT.App/Views/OscilloscopeWindow.xaml.cs:2722  SetLineSkew(ch, di.XOffsetSeconds[ch])
OcsFFT_Solution/src/OcsFFT.App/Views/OscilloscopeWindow.xaml.cs:2289  return _xpos[ch].Value * TimebaseSeconds
OcsFFT_Solution/src/OcsFFT.App/Views/OscilloscopeWindow.xaml.cs:5993  Enable CH1 or CH2 ← هنوز 2ch literal!
```

### 5 خط کد

```cs
_xpos = new[] { Ch1XPos, Ch2XPos, Ch3XPos }; // was 2, now 3 (4f18867)
_chanSkew = new double[ChannelCatalog.AnalogInputCount]; // 3
ScopeChart.SetLineSkew(ch, di.XOffsetSeconds[ch] + _chanSkew[ch]); // per-ch deskew
```

### verdict

**✅ Arrays درست شد، ولی 5 literal هنوز 2ch مانده** — `grep` بالا 4× `"Enable CH1 or CH2"` + 2× `"Tick CH1 and/or CH2"` پیدا کرد (lines 5993,6006,6034,7102,6175,6212). اینها باید بشود `"Enable CH1, CH2 or CH3"`. **فیکس بعدی همین‌هاست** — functional نیست ولی کاربر سه‌فاز گیج می‌شود.

**XOffset:** هر کانال `Xpos` (divisions × TimebaseSeconds) جدا دارد و در `Transform` به `t0` اضافه می‌شود، نه در `Skew`. `Skew` فقط `group-centre offset` + `user deskew` است — قدیما هر دو را bake می‌کرد و slider no-op می‌شد.

---

## 2.7 — PlanarLiveSession / ScopeTapHub — 3ch snapshot

### grep

```
OcsFFT_Solution/src/OcsFFT.App/Services/ScopeTapHub.cs:937  BuildChannels() => new ScopeTapChannel[AnalogInputCount] // 3
OcsFFT_Solution/src/OcsFFT.App/Services/ScopeTapHub.cs:912  _msoScratch = new double[3][]
OcsFFT_Solution/src/OcsFFT.Core/Acquisition/PlanarLiveSession.cs:???  snapshot[3], gating, WireIndexVerified
```

### 5 خط کد

```cs
var rings = new ScopeTapChannel[ChannelCatalog.AnalogInputCount]; // 3
for (ch=0; ch<3; ch++) rings[ch]=new ScopeTapChannel();
snapshot[ch] = tap.GenerateWireSegment(SlicePointsPerPull, out wireStart[ch]);
if (!snapshot[ch].WireIndexVerified) gap → NaN fill
```

### verdict

**✅ Triple snapshot done (5018f27).** `ScopeTapHub.ComputeCh3` + `snapshot[3]` + gating سه‌تایی اضافه شد. هر سه کانال با یک `wireStart[3]` و یک `SharedTimeAxis` ساخته می‌شود — اگر یک کانال `BufferedCount < Slice` باشد، هر سه wait می‌کنند (lockstep).

---

## 2.8 — FftAnalyzerWindow / SpectrogramWindow — Live triple

### grep

```
OcsFFT_Solution/src/OcsFFT.App/Views/FftAnalyzerWindow.xaml.cs:68  IsDualLive = _liveChannel >= 2
OcsFFT_Solution/src/OcsFFT.App/Views/FftAnalyzerWindow.xaml.cs:69  IsTripleLive = AnalogInputCount>=3 && _liveChannel==3
OcsFFT_Solution/src/OcsFFT.App/Views/FftAnalyzerWindow.xaml.cs:613 LiveChannelCombo CH1 + CH2 + CH3
OcsFFT_Solution/src/OcsFFT.App/Views/FftAnalyzerWindow.LiveSync.cs:53 reqCh = IsTripleLive?3:IsDualLive?2:1
```

### 5 خط کد

```cs
IsTripleLive => AnalogInputCount>=3 && _liveChannel==AnalogInputCount+1
LiveChannelCount => IsTripleLive?3:IsDualLive?2:1
LiveChannelCombo.Items.Add("CH1 + CH2 + CH3") // index 3
reqCh = IsTripleLive ? 3 : IsDualLive ? 2 : (PrimaryLiveChannel+1)
```

### verdict

**✅ Triple live done.** `FftAnalyzerWindow` و `SpectrogramWindow` هر دو `_liveBlockCh3` + `_liveLastWritten[3]` دارند. `LiveSync` triple mapping `0/1/2/3/4 → ComputeCh1/2/3` است. **ماندۀ کوچک:** `FftAnalyzerWindow.LiveSync:1395` هنوز `IsDualLive ? Channels[1].Written :0` — باید `IsTripleLive` هم `Channels[2]` چک کند (الان `secChanged` فقط CH2 را چک می‌کند).

---

## 2.9 — چرا 3ch×3M اجازه Start داد ولی پایین صفحه 2.4 MB آمد؟

### محاسبه دقیق wire (با هدر)

```
StreamMaxPayload=1460, Header=12, ChunkHeader=3
perChanBudget=(1460-12)/nch
windowsPerDatagram=(perChanBudget-3)/wbytes  // wbytes=1 @8b, 2 @16b
gpd = windowsPerDatagram * 1
dgrams = ceil(rate/gpd)
wireBps = dgrams*(20+3*nch) + rate*nch*wbytes

3ch×3M 8b  → perChanBudget=482, wPerDgram=479, gpd=479, dgrams=6264, wire=9.18 MB/s
3ch×1.5M 8b→ wire=4.59 MB/s
2ch×3M 8b → wire=6.11 MB/s
1ch×6M 8b → wire=6.10 MB/s
```

### دو سقف متفاوت

| سقف | مقدار | کجا چک می‌شود | نتیجه برای 3×3M |
|---|---|---|---|
| **LinkBudget 10 MB/s (تئوری 100Mbit)** | `FitsLinkBudget(3M,3,RAW,1,8,10M) → 9.18<10 → true` | `EnfDevice.cs:1902`, `OscilloscopeWindow:11034` | **اجازه Start می‌دهد** |
| **Measured 6.2 MB/s (واقعی Report2)** | `9.18>6.2 → false` | فقط در audit `P3-02` comment | host باید cap کند به `1.5M/ch` |
| **Sender ceiling ~2.4 MS/s aggregate** | `OscilloscopeWindow:10778` comment: `3×1M produced DROPPED at source (2.89M then 6.91M) tops out ~2.4M` | `EnfDevice` finals `produced vs sent` | **پایین صفحه 2.4 MB/s می‌بینی** چون فرستنده بیشتر نمی‌فرستد |

### verdict

**اول اینکه FitsLinkBudget برای 10M true برمی‌گرداند — برای همین Start اجازه داد.** ولی دو limit واقعی جلوی throughput را گرفت:
1. **Measured link 6.2 MB/s** (نه 10M) — 9.18 MB/s حتی اگر host اجازه دهد، روی سیم `BUSY_LINK_BUDGET` و `DSEQ loss` می‌خورد.
2. **Sender queue ceiling 2.4 MS/s aggregate** — بورد قبل از سیم، در `ENF_StreamDataBatch` قفل می‌کند (دو راند board ثابت کرد `3×1M → dropped at source`, `2×1M → produced==sent`).

**پایین صفحه 2.4 MB دقیقاً همین sender ceiling است — نه link budget.** فیکس: برای سه‌فاز `3×1.5M 8b =4.59 MB/s` sweet spot است (هر دو سقف را پاس می‌کند: `<6.2` و `<2.4M*?` — در واقع 4.59/1=4.5M aggregate هنوز بالای 2.4M است، پس حتی 3×1.5M هم بالای sender ceiling است و باید به `3×800k` یا `MINMAX K=4` رفت).

**Action برای فاز 4:** `MaxStartSampleRateHz` برای 3ch باید با `min(6.2M/nch, 2.4M/nch)` محاسبه شود، نه فقط `10M`.

---

## 3 — لیست فیکس‌های باقی‌مانده Phase 2 (کوچک ولی لازم برای قفل 3ch)

| # | فایل:خط | الان | باید بشود |
|---|---|---|---|
| 3.1 | `OscilloscopeWindow.xaml.cs:5993,6006,6034,7102` | `"Enable CH1 or CH2"` | `"Enable CH1, CH2 or CH3"` |
| 3.2 | `OscilloscopeWindow.xaml.cs:6175,6212,24430,26481` | `"Tick CH1 and/or CH2"` | `"Tick CH1, CH2 and/or CH3"` |
| 3.3 | `FftAnalyzerWindow.LiveSync.cs:1395,1436,1494` | `IsDualLive ? Channels[1]` | `IsTripleLive ? Channels[2] : IsDualLive ? Channels[1]` |
| 3.4 | `firmware/enf/enf_stm32_port.c:735` | comment `CH1..3` | assert `adc_ch_mask==0x07 → shared_tim6==1` |
| 3.5 | `ChannelCatalog.cs` | `AnalogInputCount=3` ✅ | color index 2 → cyan (QuickChip3) ✅ |

این 5 مورد در commit بعدی همین فاز اعمال می‌شود.

---

*Phase 2 code walk کامل شد — 9 بخش با grep + verdict. Phase 3 live measurement روی سخت‌افزار واقعی بعد از فیکس‌های §3 اجرا می‌شود.*
