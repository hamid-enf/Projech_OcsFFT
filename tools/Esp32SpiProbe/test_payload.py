"""Static SPI stimulus contract; an ESP32 toolchain/board is needed to verify timing."""
from pathlib import Path
import re
import unittest

SKETCH = Path(__file__).resolve().parents[2] / "firmware/esp32-spi-test/esp32-spi-test.ino"


class SpiStimulus(unittest.TestCase):
    def test_frame_is_enf_followed_by_digits_one_through_nine(self):
        code = SKETCH.read_text(encoding="utf-8")
        literal = re.search(r"static uint8_t MSG\[\] = \{([^}]+)\};", code)
        self.assertIsNotNone(literal)
        chars = re.findall(r"'([^']*)'", literal.group(1))
        self.assertEqual("ENF123456789", "".join(chars))
        self.assertEqual([0x45, 0x4E, 0x46, *range(0x31, 0x3A)], [ord(c) for c in chars])
        self.assertIn("spi.transferBytes(MSG, nullptr, sizeof(MSG));", code)
        self.assertEqual(1, len(re.findall(r"spi\.transferBytes\(", code)))

    def test_original_spi_controls_and_framing_remain(self):
        code = SKETCH.read_text(encoding="utf-8")
        for expected in (
            "PIN_SCK = 18, PIN_MISO = 19, PIN_MOSI = 23, PIN_CS = 5",
            "GAP_US = 1000", "SPIClass spi(VSPI)", "spi.setHwCs(true)",
            "if (k < 10) k = 10;", "if (k > 40000) k = 40000;",
            "s == \"+\"", "s == \"-\"", "s.toInt() > 0",
            "SPISettings(khz * 1000UL, MSBFIRST, SPI_MODE0)",
            "spi.endTransaction();", "delayMicroseconds(GAP_US);",
        ):
            self.assertIn(expected, code)


if __name__ == "__main__":
    unittest.main()
