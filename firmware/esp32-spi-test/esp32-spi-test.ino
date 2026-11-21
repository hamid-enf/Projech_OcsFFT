// ESP32 (WROVER) SPI test source - sends "ENF123456789" in every frame.
// Arduino-ESP32, VSPI, hardware CS, SPI mode 0, MSB first.
//
// Wiring: SCLK=GPIO18  MOSI=GPIO23  CS=GPIO5  GND=LA GND   (MISO GPIO19 unused)
//
// Serial Monitor (115200, Newline):
//   2700  -> set clock to 2700 kHz (2.7 MHz). Any number = kHz.
//   +     -> clock + 100 kHz
//   -     -> clock - 100 kHz
//
// Expected bytes in ONE CS-low frame:
//   45 4E 46 31 32 33 34 35 36 37 38 39 (hex) = "ENF123456789"
// The original 10..40000 kHz setting range and 1000 us CS-high gap are unchanged.
#include <Arduino.h>
#include <SPI.h>

static const int PIN_SCK = 18, PIN_MISO = 19, PIN_MOSI = 23, PIN_CS = 5;
static const uint32_t GAP_US = 1000;  // CS high time between frames
// transferBytes accepts a writable TX buffer on some Arduino-ESP32 versions.
// Keep the entire payload in ONE transfer, so hardware CS frames all 12 bytes.
static uint8_t MSG[] = { 'E', 'N', 'F', '1', '2', '3', '4', '5', '6', '7', '8', '9' };

static SPIClass spi(VSPI);
static uint32_t khz = 1000;

static void setKhz(uint32_t k) {
  if (k < 10) k = 10;
  if (k > 40000) k = 40000;
  khz = k;
  Serial.printf("SPI clock = %lu kHz\n", (unsigned long)khz);
}

void setup() {
  Serial.begin(115200);
  spi.begin(PIN_SCK, PIN_MISO, PIN_MOSI, PIN_CS);
  spi.setHwCs(true);
  setKhz(khz);
}

void loop() {
  if (Serial.available()) {
    String s = Serial.readStringUntil('\n');
    s.trim();
    if (s == "+") setKhz(khz + 100);
    else if (s == "-") setKhz(khz > 100 ? khz - 100 : 10);
    else if (s.toInt() > 0) setKhz((uint32_t)s.toInt());
  }
  spi.beginTransaction(SPISettings(khz * 1000UL, MSBFIRST, SPI_MODE0));
  spi.transferBytes(MSG, nullptr, sizeof(MSG));
  spi.endTransaction();
  delayMicroseconds(GAP_US);
}
