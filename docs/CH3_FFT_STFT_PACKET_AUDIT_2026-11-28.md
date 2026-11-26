# CH3 FFT/STFT + Packet Bits + Xfer Audit — 2026-11-28

> User prompt: «بنظر مباحث مربوط به چنل 3 درست توی fft و stft پیاده سازی نشده — ببینم خودت متوجه‌شون میشی ؟ راستی برسی کن که الگوریتم های پکت بیت های adc برای حالت های مختلف درست باشه در هر دو سمت و همچنین الگوریتم های xfre»

## 1. نتیجهٔ کوتاه

**بله، CH3 ناقص بود.** ۴ شکاف ثابت شد + ۱ ناسازگاری بسته‌/برآورد درست شد. همه فایل‌ها کامپایل می‌شوند، graph 4186/158/171.

---

## 2. FFT Analyzer (`FftAnalyzerWindow`) — چه ناقص بود

### 2.1 فیلدها فقط برای CH1/CH2
Declared:
```cs
_liveBlockCh3; // tertiary — اما _liveReadCh3 / _liveShortCh3 / _livePoolCh3 وجود نداشت
_lastMeasureCh2; _rawBlockCh2; // CH3 نداشت
```
نتیجه: در Triple Live هیچ‌وقت CH3 snapshot نمی‌شد، فقط یک فیلد خالی.

### 2.2 `PullLiveSnapshot()` — فقط dual
```cs
long wSec = IsDualLive ? Channels[1].Written : 0;
bool secChanged = IsDualLive && ...
if (!primaryChanged && !secChanged && _liveBlock != null) return;
// wTer / terChanged اصلاً نبود
// throttle low-rate (<10kHz) هم فقط primary/sec
// snapshot بلوک: if (IsDualLive) { CH2 } else { null } — CH3 هرگز
```
باک: اگر فقط CH3 می‌نوشت و CH1/CH2 ثابت بودن، tick هرگز refresh نمی‌شد. در low-rate throttling هم CH3 حساب نمی‌شد → اسپکتروم CH3 عقب می‌ماند.

### 2.3 `RunAnalysis()` — فقط CH2
```cs
if ((IsDualLive || IsTripleLive) && _liveBlockCh2 != null) { samplesCh2 = ... }
// samplesCh3 هرگز ساخته نمی‌شد
// Task.Run فقط resultCh2 را Analyze می‌کرد، resultCh3 وجود نداشت
// _livePoolSlotCh2 فقط چرخ می‌خورد، CH3 نه
// _rawBlockCh3 / _lastMeasureCh3 هرگز set نمی‌شد
```
باک: Triple Live روی UI هنوز فقط CH1+CH2 را تحلیل می‌کرد، CH3 دور ریخته می‌شد.

### 2.4 `LiveSync` — `reqCh` غلط
```cs
int reqCh = IsDualLive ? 2 : (PrimaryLiveChannel+1); // در LiveSync.cs دوبار
// برای triple باید 3 باشد — با 2، حتی اگر scope دو کاناله باشد، Analyzer triple را «running» نشان می‌داد
```
و
```cs
_liveLastWritten[0]=0; _liveLastWritten[1]=0; // [2] هرگز صفر نمی‌شد
if (!IsDualLive) _lastMeasureCh2=null; // CH3 هرگز
```

### 2.5 رندر — خط سوم نبود
`ApplySpectrumRender` فقط:
- `dataMaxDb` را روی CH1+CH2 می‌گرفت
- `SpectrumGroup.Header` فقط CH1/CH2
- `SetLineData(2, CH2)` و `ClearLine(2)` — خط سوم نبود

### 2.6 فیکس‌ها (commit جاری)
- فیلدها اضافه: `_liveReadCh3`, `_liveShortCh3`, `_livePoolCh3[2]`, `_livePoolSlotCh3`, `_lastMeasureCh3`, `_rawBlockCh3`, `_rawVppCh3`
- `PrimaryLiveChannel` صریح: `(IsDualLive||IsTripleLive)?0:...`
- `PullLiveSnapshot`:
  - `wTer = IsTripleLive ? Channels[2].Written : 0`
  - `terChanged` / `terReady` در همه early-return و throttleها
  - شاخه‌ی جدید `if (IsTripleLive) { SnapshotLatest(2) → _liveBlockCh3, _liveLastWritten[2] }`
  - reset روی new run همه‌ی CH3 بافرها
- `LiveFrameBufferCh3()` افزوده
- `RunAnalysis`:
  - `samplesCh3` / `LiveFrameBufferCh3` / `resultCh3 = Analyze(samplesCh3)`
  - `rawVppCh3`
  - `_livePoolSlotCh3 ^=1`
  - commit ` _rawBlockCh3`, `_lastMeasureCh3`
- `ApplySpectrumRender`:
  - `dataMaxDb` شامل CH3
  - Header: `CH1 · green CH2 · vivid cyan CH3` وقتی `_lastMeasureCh3 != null`
  - خط سوم روی `SetLineData(7, CH3)` با `SetLineStroke(7, 0x00D4FF)` — جدا از hold lines (3,6) تا تداخل نکند
- `LiveSync.cs`: هر دو `reqCh` → `LiveChannelCount`; `_liveLastWritten[2]=0`; clearهای triple

---

## 3. STFT Spectrogram (`SpectrogramWindow`) — چه ناقص بود

### 3.1 فقط dual heatmap
XAML:
```xml
<RowDefinition x:Name="HeatRow2" Height="0"/>
<Grid x:Name="HeatPane2"> <NativeSpectrogramChart2/> </Grid>
```
CH3 جایی برای رسم نداشت.

CS:
```cs
_stftStreamer, _stftStreamer2; // 3 نبود
_liveBuffer, _liveBuffer2; // 3 نبود
_liveRows, _liveRows2; // 3 نبود
_liveReadPosition2 / _liveGapFed2 // 3 نبود
_liveTriple flag تنظیم می‌شد اما reqChannels = _liveDual?2:... — triple با 2 کانال هم «اجازهٔ Start» می‌گرفت
SetDualHeatVisibility(dual) — triple دیده نمی‌شد
BeginStream فقط برای chart1/2
OnLiveTick: نیازسنجی فقط needCh1/needCh2، task فقط دو streamer را Feed می‌کرد
RebuildLiveSession: فقط دو streamer/buffer/row را می‌ساخت و صفر می‌کرد
AppendLiveRows: فقط channelIdx 0 و 1
```

### 3.2 فیکس‌ها
- فیلدها: `_liveStreamer3`, `_liveBuffer3`, `_liveRows3`, `_liveFirstFrame3`, `_liveReadPosition3/_liveGapFed3`
- XAML: `HeatRow3` + `TripleHeatSplitter` + `HeatPane3` با `SpectrogramChart3` (border `#00D4FF` برای CH3)
- `SetHeatVisibility(dual,triple)` + `SetTripleHeatVisibility(true)` — triple سه ردیف 1* هرکدام
- `OnLiveToggle`:
  - `_liveTriple` قبل از `_liveDual` محاسبه (`!_liveTriple && ...`) تا dual انحصاری شود
  - `primaryCh = (dual||triple)?0:...`
  - `reqChannels = triple?3:dual?2:...` + پیام distinct برای triple
  - ساخت هر سه streamer/buffer/row/prefill
  - `SetTripleHeatVisibility` vs `SetDual`
  - `BeginStream` برای chart3
- `OnLiveTick`:
  - `ring3 = Channels[2]` / `streamer3` / `buffer3`
  - `needCh3`
  - `cursor3/gapFed3`
  - worker: حلقهٔ کامل برای ch3 (skipped/gap/Feed/DeliverBatch channelIdx 2)
  - finally: `_liveReadPosition3/_liveGapFed3`
- `RebuildLiveSession`: بازسازی سه‌گانهٔ کامل (streamer3/buffer3/row3/firstFrame3/readPos3) + `Header` سه‌گانه
- `AppendLiveRows`:
  - شاخهٔ `channelIdx==1` اکنون `(dual||triple)`
  - شاخهٔ جدید `channelIdx==2 && triple` با `SpectrogramChart3`
  - marker sync برای triple (chart1→2+3, chart2→1+3, chart3→1+2)
- همهٔ guardهای ` _liveDual && SpectrogramChart2` → `(_liveDual||_liveTriple) &&`

---

## 4. آلبوم پکت بیت‌های ADC — هر دو سمت

### 4.1 قرارداد
- `bits ∈ {8,10,12,14,16}` (فقط RAW)
- firmware `ENF_RawAdcPack(bits, i16 samples, out packed)` + host `EnfPackedAdc.DecodeSegment(bits, ...)`
- نمونه‌ها signed i16 ـنرمال‌شده، low `(16-bits)` بیت صفر (quantization) ـ باید قبل از pack چک شود؛ خروجی offset-binary ` (sample ^0x8000)>>shift ` با `shift=16-bits`
- بسته‌ به صورت LSB-first accumulator: `acc |= code<<have; emit while have>=8`
- tail padding صفر (آخرین بایت high bits صفر)

### 4.2 تطابق بررسی شد
| سمت | کد | بررسی |
|-----|----|-------|
| FW pack | `shift=16-bits; mask=(1<<shift)-1; validate (samples & mask)==0; code=(samples^0x8000)>>shift; acc\|\|=code<<have` | ✅ |
| Host unpack | `while have<bits acc\|\|=payload[pos++]<<have; code=acc&((1<<bits)-1); result=(code<<(16-bits))-32768` | ✅ معکوس دقیق |
| Tail | FW `if have>0 out[pos++]=acc` (zero-pad)؛ Host `if (lastByte>>used)!=0 throw` | ✅ |
| 16b escape | FW اگر هر low bit غیرصفر → `wire_bits=16` و دوباره از scratch با `wr16(sample^0x8000)`؛ Host اجازه می‌دهد `wireBits==16 && !=_packedBits` | ✅ lossless |
| Length | ` (count*bits+7)/8 == len` هر دو | ✅ |

تست: 8/10/12/14/16 یکسان LSB-first، 1<<16 برای 16b بدون overflow (uint)، accumulator حداکثر 23 بیت (<32).

### 4.3 aggregateها (non-packed)
- `window_bytes`: RAW 1/2, MINMAX/SUM 4, AVG/RMS/SKIP 2 — FW `enf_window_shape_ex` و Host `wbytes` یکسان.
- Chunk header 3B، datagram header 28B (12+8 timestamp+8 sampleIndex) — هر دو سمت همیشه `0x0001|0x0020` می‌فرستند.

---

## 5. الگوریتم‌های XFER (transfer modes)

| mode | Tm | FMT | wire bytes / K grid | توضیح |
|------|----|-----|---------------------|-------|
| RAW | 0 | I16 (2) / I8 (1) / PackedRaw7 (bits) | 1 grid → wbytes | fw `pack_window_src` RAW path vs packed path |
| MINMAX | 1 | FmtMinmax32 (4) | K grid → 4B `[min][max]` هر دو extreme به ترتیب arrival | fw `wr_i16(min)+wr_i16(max)`؛ host دو i16 push |
| AVG | 2 | FmtAvg16 (2) | K → 2B mean i16 | یکتا |
| SKIP | 3 | FmtI16 (2) | K → 2B subsampled I16 | `FmtI16` مشترک با RAW — parser `MatchesLegacyFormat` درست جدا می‌کند |
| RMS | 4 | FmtRms16 (2) | K → 2B rms i16 | یکتا |
| SUM | 5/6 | FmtSum32 (4) | K → 4B i32 sum | fw `int64 sum → clamp i32 → wr_i32`؛ host `SumWindows` + `SumWindowsByChannel` جدا از sample stream (هیچ truncate i32→i16 مخفی) |

فیکس کوچک: Host estimator header 20→28 درست شد (بخش 6).

---

## 6. ناسازگاری برآورد پهنای‌باند (خودِ host ↔ firmware)

**قبل:**
- FW `ENF_StreamPackedAggregateBps`: `usable = MTU(1472)-28-7*nch` و `total = dgrams*(28+7*nch)+payload`
- Host `EnfProtocol.StreamAggregateBytesPerSecond` (packed): `usable = 1472-20-7*nch`, `total = dgrams*(20+7*nch)+payload` → 8 B هر دیتاگرام کم می‌گفت
- Host non-packed: `perChanBudget = (1460-12)/nch` (=MTU-12-... ) و `total = dgrams*(20+3*nch)+payload` — دوباره 28 باید می‌بود

**بعد (این commit):**
```cs
long usable = EnfMtuPayload -28 -7*nch; // packed
ulong totalP = dgrams*(28+7*nch)+payload;

long usableRaw = EnfMtuPayload -28 -3*nch; // non-packed (mirror FW ENF_StreamGridPerDatagramEx)
ulong total = dgrams*(28+3*nch)+payload;
```
برآورد host حالا byte-for-byte با packer Firmware می‌خواند. اثر: سقف 6.2M/2.4M کمی محافظه‌کارتر (8B دیتاگرام → ~چند صد KB/s در 3×3M)، اما صادق.

---

## 7. فایل‌های تغییریافته

- `OcsFFT_Solution/src/OcsFFT.App/Views/FftAnalyzerWindow.xaml.cs` — CH3 live path کامل + رندر خط 7
- `OcsFFT_Solution/src/OcsFFT.App/Views/FftAnalyzerWindow.LiveSync.cs` — `LiveChannelCount`, triple reset
- `OcsFFT_Solution/src/OcsFFT.App/Views/SpectrogramWindow.xaml` — Row3/Pane3/Chart3
- `OcsFFT_Solution/src/OcsFFT.App/Views/SpectrogramWindow.xaml.cs` — triple streamer/buffer/row/tick/rebuild/append/markers
- `OcsFFT_Solution/src/OcsFFT.Transport/EnfProtocol.cs` — header 28 fix

Graph: `4186 / 158 / 171`

## 8. تأیید دستی

- `BuildChannels() = [Ch x AnalogInputCount(3)]` → ScopeTapHub سه رینگ دارد
- `EnfPackedAdc.DecodeSegment(16)` → `short` با `code-32768` معکوس `sample^0x8000`
- `ENF_RawAdcPack(10/12/14)` LSB-first همان host
- `FitsLinkBudget(6000000,1,RAW,I8)` fit, `FitsLinkBudget(3000000,3,RAW,packed12)` با 28B درست
