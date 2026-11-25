/*
  ENF OcsFFT — Serial dashboard test transmitter (ESP32 · e.g. Biram-32 / هر برد ESP32)
  ----------------------------------------------------------------------------
  برای تست «Serial Dashboard» (R164, gap C2): فریم‌های name=value روی سریال
  می‌فرستد تا کانال‌های زندهٔ داشبورد ساخته شوند. مقادیر داخل کد تولید
  می‌شوند — هیچ سنسور و analogRead لازم نیست (سنسور واقعی: فقط مقدار temp
  را از کتابخانهٔ سنسور خود بخوانید و بقیهٔ کد همین بماند).

  قالب فریم (قرارداد موتور FrameDashboard):
    نام=مقدار، با کاما جدا، یک فریم در هر خط، پایان خط \n
    Serial.println خودش \r\n می‌فرستد — موتور جفت \r\n را «یک» خاتمه
    می‌شمارد (پین‌شده در آینهٔ R164)، پس printf با \n یا println فرقی ندارد.

  دستورها (از SendPanel کنسول خود اپ بفرستید):
    d  -> دمو: temp/hum/pressure با مقادیر آرام متغیر        (کارت: گام ۳)
    f  -> سیل: ۹ نام متمایز در هر فریم                        (کارت: گام ۵ —
          ۷ تای اول خط می‌گیرند، ۲ تای بعدی «(no line)» و شمارندهٔ
          refused رشد می‌کند. اول در اپ Clear بزنید تا ترتیب
          first-seen از نو شمرده شود)
    x  -> بد: خطوط garbage و NaN و غیره                        (کارت: گام ۴ —
          هیچ چیزی رسم نمی‌شود، فقط شمارنده‌های skip رشد می‌کنند)
    s  -> توقف ارسال فریم (فقط شنیدن)

  خطوط اطلاعاتی با '#' شروع می‌شوند — داشبورد آنها را «فریم skip‌شده»
  می‌شمارد و هرگز کانال نمی‌سازد (رفتار صادقانه، مطابق طراحی).

  سیم‌کشی: فقط کابل USB. نرخ 115200.

  تنظیم سمت اپ:
    - Serial Console: Connect به پورت ESP32 با 115200
    - View → Serial Dashboard — name=value frames…
    - از SendPanel مثلاً d بفرستید و پنجرهٔ داشبورد را ببینید.

  تست‌های خوب (مطابق کارت MANUAL_TESTS):
    - d → سه خط زنده با ترتیب اولین-دیدن: line 1 temp، line 2 hum، line 3 pressure
    - x → چارت دست‌نخورده، شمارندهٔ «frames skipped» بالا می‌رود
    - f → خط ۸ و ۹ در لیست «(no line)»، «pairs refused (cap 7)» رشد می‌کند
    - Clear در اپ → همه‌چیز ریست؛ دوباره d → کانال‌ها از نو
*/

#define MODE_DEMO 0
#define MODE_FLOOD 1
#define MODE_BAD 2
#define MODE_STOP 3

int mode = MODE_DEMO;                      // پیش‌فرض: دموی سه‌کاناله

const double TWO_PI = 6.28318530717958647692;
const double SIGNAL_HZ = 0.05;             // خیلی آرام (دورهٔ ۲۰ ثانیه)
const int    FRAME_HZ = 10;                // فریم در ثانیه

const unsigned long PERIOD_US = 1000000UL / FRAME_HZ;
unsigned long lastUs = 0;
unsigned long n = 0;

double Sine(double offset, double amp, double gain)
{
  double t = (double)n / FRAME_HZ;
  return offset + amp * sin(TWO_PI * SIGNAL_HZ * t + gain);
}

void setup()
{
  Serial.begin(115200);
  delay(300);
  Serial.println();
  Serial.println("# ENF OcsFFT serial-dashboard demo: name=value frames, 10/s");
  Serial.println("# send d (demo) / f (flood 9 names) / x (bad lines) / s (stop)");
}

void loop()
{
  // ---- دستورها از کنسول ----
  while (Serial.available() > 0)
  {
    char c = (char)Serial.read();
    if (c == 'd') { mode = MODE_DEMO;  Serial.println("# mode: demo (temp,hum,pressure)"); }
    else if (c == 'f') { mode = MODE_FLOOD; Serial.println("# mode: flood (9 names - press Clear in the app first)"); }
    else if (c == 'x') { mode = MODE_BAD;  Serial.println("# mode: bad (garbage + NaN - nothing should chart)"); }
    else if (c == 's') { mode = MODE_STOP;  Serial.println("# mode: stop"); }
  }

  // ---- ساعت فریم (بدون delay مسدودکننده) ----
  unsigned long now = micros();
  if (now - lastUs < PERIOD_US) return;
  if (now - lastUs > 10UL * PERIOD_US) lastUs = now;   // عقب افتاده: resync
  else lastUs += PERIOD_US;

  if (mode == MODE_STOP) { n++; return; }

  if (mode == MODE_DEMO)
  {
    // سه کانال با مقادیر آرام — ترتیب اولین-دیدن: temp، hum، pressure
    double temp = Sine(23.5, 1.2, 0.0);
    double hum = Sine(55.0, 8.0, 1.1);
    double pressure = Sine(1013.25, 1.5, 2.3);
    Serial.printf("temp=%.2f,hum=%.1f,pressure=%.2f\n", temp, hum, pressure);
    // سنسور واقعی (مثال): temp را از DHT22 بخوانید —
    //   #include <DHT.h>  →  DHT dht(4, DHT22);  →  double temp = dht.readTemperature();
    // بقیهٔ فریم همین‌طور بماند؛ NaN/خطای خواندن را خودتان رد کنید
    // (dht.readTemperature() روی خطا NaN می‌دهد — موتور ما NaN را هم رد می‌کند،
    //  اما تمیزتر است که مقدار قبلی را نگه دارید).
  }
  else if (mode == MODE_FLOOD)
  {
    // ۹ نام متمایز در یک فریم — سقف صادقانهٔ ۷ خط داشبورد را تست می‌کند
    Serial.printf("a=%lu,b=%lu,c=%lu,d=%lu,e=%lu,f=%lu,g=%lu,h=%lu,i=%lu\n",
                  n, n + 1, n + 2, n + 3, n + 4, n + 5, n + 6, n + 7, n + 8);
  }
  else if (mode == MODE_BAD)
  {
    // یکی در هر تیک، چرخشی — هیچ‌کدام نباید کانال بسازند
    const char* bad[] =
    {
      "hello\n",          // اصلاً جفت نیست
      "x=NaN\n",          // NaN رد می‌شود
      "=5\n",             // نام خالی
      "y=\n",             // مقدار خالی
      "z=1=2\n",          // دو تساوی
    };
    Serial.print(bad[n % 5]);
  }

  n++;
}
