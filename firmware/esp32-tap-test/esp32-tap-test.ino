/*
  ENF OcsFFT — Serial tap test transmitter (ESP32 · e.g. Biram-32 / هر برد ESP32)
  ----------------------------------------------------------------------------
  برای تست «Serial tap» زندهٔ اسیلوسکوپ: هر تیک یک خط عددی روی سریال
  می‌فرستد. موج داخل کد تولید می‌شود — هیچ analogRead لازم نیست.

  دستورها (از کنسول سریال خود اپ بفرست):
    t  -> فقط خطوط متن اعشاری   "0.4321"     → اسیلوسکوپ: Serial tap (text)
    h  -> فقط خطوط hex          "0x0AF0"     → اسیلوسکوپ: Serial tap (hex)
    b  -> هر تیک هر دو (متن + hex)            → CH1 = tap (text)، CH2 = tap (hex)

  خطوط اطلاعاتی با '#' شروع می‌شوند — تپ‌ها آنها را بی‌اعتبار می‌شمارند و
  هرگز رسم نمی‌کنند (رفتار صادقانه، مطابق طراحی).

  سیم‌کشی: فقط کابل USB. نرخ پیش‌فرض 115200.

  تنظیم پیشنهادی سمت اپ:
    - Serial Console: Connect به پورت ESP32 با 115200
    - Oscilloscope: CH1 → Waveform = "Serial tap (text)" → Run
    - Rate = 1 MS/s و timebase ≈ 100 µs/div → پنجرهٔ 1000 نمونه‌ای ≈ ۱۰ پریود
      (با 100 خط/ثانیه، پنجره در ~10 ثانیه پر می‌شود و اسکرول می‌کند؛
      برای پرشدن سریع‌تر SAMPLE_HZ را در کد 200 بگذار)
    - در حالت hex مقادیر خام (~100..4300) رسم می‌شوند؛ V/div را مثلاً 1000 بگذار.

  تست‌های خوب:
    - وقتی دستور '#'-دار یا غیرواقعی می‌فرستی → خط skip می‌شود، trace نمی‌پرد
    - وقتی جریان قطع شود → trace صادقانه می‌ایستد (نمونهٔ جعلی ندارد)
    - حالت b → دو کانال هم‌زمان: text روی CH1، hex روی CH2 (جداسازی تپ‌ها)
*/

#define MODE_TEXT 0
#define MODE_HEX  1
#define MODE_BOTH 2

int mode = MODE_TEXT;                     // پیش‌فرض: خطوط متنی

const double TWO_PI = 6.28318530717958647692;
const float  SIGNAL_HZ = 1.0;             // فرکانس موج (1 Hz)
const int    SAMPLE_HZ = 100;             // خط در ثانیه
const float  AMP = 1.0;                   // دامنه
const float  H7 = 0.05;                   // 5% هارمونیک هفتم (برای شکل زیباتر)

const unsigned long PERIOD_US = 1000000UL / SAMPLE_HZ;
unsigned long lastUs = 0;
unsigned long n = 0;

float Sample(unsigned long i)
{
  double t = (double)i / SAMPLE_HZ;
  return AMP * sin(TWO_PI * SIGNAL_HZ * t) + H7 * sin(TWO_PI * 7.0 * SIGNAL_HZ * t);
}

void setup()
{
  Serial.begin(115200);
  delay(300);
  Serial.println();
  Serial.println("# ENF OcsFFT serial-tap test: 1 Hz sine + 5% H7, 100 lines/s");
  Serial.println("# send t (text) / h (hex) / b (both)");
}

void loop()
{
  // ---- دستورها از کنسول ----
  while (Serial.available() > 0)
  {
    char c = (char)Serial.read();
    if (c == 't') { mode = MODE_TEXT; Serial.println("# mode: text"); }
    else if (c == 'h') { mode = MODE_HEX; Serial.println("# mode: hex"); }
    else if (c == 'b') { mode = MODE_BOTH; Serial.println("# mode: both (text+hex)"); }
  }

  // ---- ساعت نمونه‌گیری (بدون delay مسدودکننده) ----
  unsigned long now = micros();
  if (now - lastUs < PERIOD_US) return;
  if (now - lastUs > 10UL * PERIOD_US) lastUs = now;   // عقب افتاده: resync
  else lastUs += PERIOD_US;

  float v = Sample(n);
  n++;

  if (mode == MODE_TEXT || mode == MODE_BOTH)
  {
    Serial.println(v, 4);                    // "0.4321\n" — یک عدد در هر خط
  }
  if (mode == MODE_HEX || mode == MODE_BOTH)
  {
    long raw = (long)((v + 1.1) * 2000.0);   // -1.05..+1.05 -> ~100..4300
    if (raw < 0) raw = 0;
    Serial.printf("0x%04lX\n", raw);         // "0x0AF0\n" — hex بدونعلامت
  }
}
