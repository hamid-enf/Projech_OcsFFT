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
- این بودجه byteهای ENFS datagram را می‌شمارد؛ IP/UDP/Ethernet و framing رکورد TCP خارج از بودجه‌اند.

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

## 6. بودجهٔ پهنای‌باند (هم‌اکنون، firmware ↔ host)

نسخهٔ قدیمی این بخش header داده را ۲۰ بایت می‌شمرد و برای RAW از یک ظرفیت per-channel ناهماهنگ با emitter استفاده می‌کرد. آن فرمول را نباید به‌عنوان قرارداد فعلی خواند. هر DATA datagram واقعاً ۲۸ بایت header دارد: ۱۲ بایت پایه + timestamp هشت‌بایتی + sample-index هشت‌بایتی؛ به‌ازای هر کانال نیز ۳ بایت chunk header اضافه می‌شود. هر دو flag مربوط به timestamp/index روی wire حاضرند. سقف admission برابر `ENF_LINK_BUDGET_BPS = 10,000,000 B/s` است و فقط byteهای ENFS datagram را می‌شمارد، نه IP/UDP/Ethernet یا framing رکورد TCP.

برای RAW و transferهای aggregate، firmware `ENF_StreamGridPerDatagramEx` و host `EnfStreamLimits.StreamAggregateBytesPerSecond` از این geometry پیروی می‌کنند:

```text
usable      = 1472 - 28 - 3*C
per_channel = floor(usable / C)
if window_bytes >= 2: per_channel &= ~1       // فقط sample/window کامل
windows_per_datagram = floor(per_channel / window_bytes)
grid_per_datagram    = windows_per_datagram * window_grid
D = ceil(grid / grid_per_datagram)
payload = floor(grid / window_grid) * window_bytes * C
wire_bytes = D * (28 + 3*C) + payload
```

در این‌جا RAW دارای `window_bytes=1` برای 8-bit یا `2` برای I16 و `window_grid=1` است؛ MINMAX و SUM چهار بایت بر window می‌گیرند و AVG/RMS/SKIP دو بایت. ظرفیت، alignment، تعداد datagram و overhead host/fw یکسان‌اند.

Packed RAW (10/12/14-bit) از مسیر جداگانهٔ `ENF_StreamPackedAggregateBps` استفاده می‌کند. هر channel chunk بودجهٔ ۷ بایتی metadata/header دارد و ظرفیت هر datagram بر مبنای فرارِ lossless به 16-bit رزرو می‌شود:

```text
per_ch_16 = floor((1472 - 28) / C)
max_count = floor((per_ch_16 - 7) / 2)
D = ceil(rate / max_count)
wire_bytes = D*(28 + 7*C) + C*sum_j ceil(count_j*bits/8)
```

`j` هر chunk مستقل است؛ padding آخر هر channel chunk جداگانه به بایت گرد می‌شود. Emitter، budget firmware و host mirror همین `max_count` و همین padding را به‌کار می‌برند. نمونهٔ emitter دوکانالهٔ 12-bit/714 grid samples برابر دو datagram × 1,114 B = 2,228 B بود.

اعداد boundary دوباره برای RAW دوکانالهٔ 8-bit تأیید شدند: 4,884,502 Hz دقیقاً `10,000,000 B/s` و یک هرتز بالاتر `10,000,002 B/s`؛ 4.9 MS/s برابر `10,031,744 B/s` است و باید رد شود. مثال‌های دیگر: packed 2ch/12-bit/3.2 MS/s برابر `9,985,452 B/s`، packed 3ch/12-bit/2 MS/s برابر `9,426,168 B/s`. این‌ها نتیجهٔ مدل ENFS-byte هستند، نه تضمین توان عملی لینک یا throughput firmware؛ coalescing، refusal و لایه‌های پایین‌تر باید جداگانه سنجیده شوند.

---

## 7. GET_STATUS — telemetry زمان‌مندِ backpressure

فرمان `GET_STATUS` همان `0x03` می‌ماند و چهار TLV legacy (`0x30..0x33`: produced/sent/dropped و Mbps×10) را بدون تغییر و در ابتدای پاسخ نگه می‌دارد. یک TLV افزایشیِ command-scoped، tag `0x34`، payload نسخهٔ 1 با طول 72 بایت است؛ host قدیمی می‌تواند آن را نادیده بگیرد.

| offset در value | اندازه | مقدار |
|---:|---:|---|
| 0 | u8 | version = 1 |
| 1 | u8 | flags اعتبار clock/session/refusal و منبع/اعتبار send-buffer و ADC stage |
| 2 | u8 | transport جاری: UDP=0 / TCP=1 |
| 3 | u8 | reserved=0 |
| 4 | u64 | زمان snapshot از monotonic `now_us` برد، µs |
| 12 | u64 | ابتدای bucket زمانی، µs |
| 20 | u64 | تعداد کل DATA-send refusal در Run |
| 28 | u64 | DATA-send refusalهای همین bucket |
| 36 | u64 | زمان آخرین DATA refusal، µs |
| 44 | u32 | backlog فعلی، grid sampleهای تولیدشده و هنوز عبور نکرده از pack cursor |
| 48 | u32 | ADC stage pending high-water کل Run |
| 52 | u32 | ADC stage pending high-water از ابتدای bucket |
| 56 | u32 | ظرفیت `TCP_SND_BUF` برحسب بایت |
| 60 | u32 | فضای آزاد فعلیِ `tcp_sndbuf(pcb)`، بایت |
| 64 | u32 | بیشترین استفادهٔ send-buffer در Run |
| 68 | u32 | بیشترین استفاده از ابتدای bucket |

درخواست خالی فقط snapshot می‌گیرد و state را پاک نمی‌کند. درخواست یک‌بایتی `[1]` پاسخ همان bucket را می‌سازد و سپس interval refusal، ADC-stage window high-water و TCP send-buffer window high-water را برای bucket بعدی reset می‌کند؛ مقدار session-total / session-high-water باقی می‌ماند. Stage-window با backlog فعلی rebase می‌شود. هر selector دیگر `PARAM` و payload بلندتر `BAD_LEN` است. `GET_STATUS` ازاین‌رو یک snapshot سری‌زمانیِ pull-based می‌دهد؛ cadence را caller تعیین می‌کند و timestamp برد مبناست، نه ساعت host.

`DATA_TX_REFUSED` فقط تلاش datagram داده‌ای را می‌شمارد که adapter رد کرده است؛ count نسبت نمونه‌های ازدست‌رفته نیست. هر refusal دارای timestamp آخرین رویداد است و همان رخداد در profile site 32 نیز می‌ماند. برای TCP، STM32 `tcp_sndbuf` را پیش و پس از queue شدن هر stream record و هنگام status snapshot نمونه می‌گیرد؛ high-waterها از همین نمونه‌ها هستند. free/capacity فقط وقتی validity flag می‌گوید معتبرند معنا دارند؛ UDP یا port بی‌send-buffer مقدار صفر را به‌عنوان «buffer خالی» جا نمی‌زند. کنترل، stats و DATA همگی همان lwIP send queue را مصرف می‌کنند.

Host `EnfDevice.GetStatus(resetIntervalAfterRead)` parser نسخه‌دار را صدا می‌زند. روی firmware قدیمی اگر payload reset با `BAD_LEN` رد شود، host با درخواست خالی دوباره چهار counter legacy را می‌خواند و diagnostics را unavailable علامت می‌زند، نه صفر.

## 8. فایل‌های مرتبط با این audit

- `OcsFFT_Solution/src/OcsFFT.App/Views/FftAnalyzerWindow.xaml.cs`، `FftAnalyzerWindow.LiveSync.cs`، `SpectrogramWindow.xaml` و `.xaml.cs` — مسیر سه‌کاناله FFT/STFT
- `OcsFFT_Solution/src/OcsFFT.App/Views/OscilloscopeWindow.xaml.cs` — توضیح بودجهٔ ENFS
- `OcsFFT_Solution/src/OcsFFT.Transport/EnfProtocol.cs`، `EnfProtocolSelfTest.cs`، `EnfDevice.cs` و `EnfDeviceSelfTest.cs` — header 28، parity estimate و GET_STATUS telemetry/query
- `firmware/enf/enf.h`, `enf_stream.c`, `enf_ctl.c`, `enf_device.c`, `enf_stm32_port.c`, `firmware/enf/tests/test_host.c` — admission/emitter و telemetry سری‌زمانی
- `tools/mirrors/mirror_r661_contracts.py`, `tools/mirrors/mirror_r282am.py`, `docs/ledger.json` — contract mirrors و سابقهٔ عددی
- `docs/CH3_FFT_STFT_PACKET_AUDIT_2026-11-28.md` — همین audit

Graph تاریخی این audit: `4186 / 158 / 171`.

## 9. اعتبارسنجی این مرحله

- Firmware C: `862/862`، با ASan/UBSan نیز `862/862`.
- FFTA parity: portable `205/205`، ASan/UBSan `205/205`، CMSIS fast `208/208`.
- STM32-port host stubs: `427/427`.
- `mirror_r661_contracts.py`: `38/38`; `mirror_r282am.py`: `7/7`; `git diff --check` پاک.
- C# parser/device self-tests برای GET_STATUS اضافه شده‌اند، اما build/run نشده‌اند چون .NET SDK در محیط موجود نیست.

## 10. تأیید دستیِ packet/ADC

- `BuildChannels() = [Ch x AnalogInputCount(3)]` → ScopeTapHub سه رینگ دارد
- `EnfPackedAdc.DecodeSegment(16)` → `short` با `code-32768` معکوس `sample^0x8000`
- `ENF_RawAdcPack(10/12/14)` LSB-first همان host
- `FitsLinkBudget(6000000,1,RAW,I8)` fit, `FitsLinkBudget(3000000,3,RAW,packed12)` با 28B درست
