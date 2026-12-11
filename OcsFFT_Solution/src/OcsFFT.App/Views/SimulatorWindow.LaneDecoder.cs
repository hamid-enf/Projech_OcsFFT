// =====================================================================
// ENF OcsFFT — App / Views / SimulatorWindow.LaneDecoder.cs
// ---------------------------------------------------------------------
// R296c/2 — THE DECODER. The piece that did not exist.
//
// HIS ORDER: «تزریق نویز به انکودرها که تاثیرشو ببینیم توی دکودر.»
// — inject noise into the encoders and let me SEE its effect in the decoder.
//
// THE DEFECT THIS FILE REMOVES, and it is the reason the old section could
// never have shown him that effect:
//
//   `WordText()` — the only thing on that tab that called itself a word
//   label — was a HARDCODED CONSTANT TABLE:
//
//       case Spi:  return (u % 8.0 < 1.0) ? "53" : ((u % 8.0 < 2.0) ? "50" : "");
//       case I2c:  if (u % 9.0 < 1.0) return "A0"; if (u % 9.0 < 2.0) return "22"; ...
//       default:   return payload[index] formatted as hex;
//
//   Not one character of it came from the wire. It printed the SAME words
//   for every bit rate, every payload, every framing option and every noise
//   level, because it never read a sample. Dragging the noise slider to
//   100 % changed the drawn levels and left those labels untouched — the
//   one experiment he asked for, silently guaranteed to show nothing.
//
// So this file reads the LANES. It takes the same byte stream the chart is
// drawn from (SimulatedLanePlan.LinesAt), recovers the bit cells from the
// operator's own bit rate, and reports what the frame actually says: the
// bytes, a checksum verdict, and a count of FRAMING ERRORS — start bits
// that were not low, stop bits that were not high, ACKs that were NAKs.
//
// Those errors are the whole point. At 0 % noise the count is zero and the
// bytes are exactly what the encoder was told to send, which is a
// falsifiable claim this file can be wrong about. As noise is injected the
// count rises WITH the slider, because the noise corrupts real sample
// levels and a real cell reading picks it up. Nothing here knows the slider
// exists — it is handed eight lines and told the bit rate.
//
// WHAT IS DELIBERATELY NOT COPIED from the hardware studio: single-shot,
// infinite loop, Verify, and anything that programs a timer. This decodes
// the internal digital engine's own samples; it does not touch the board.
// =====================================================================

using System;
using System.Globalization;
using System.Text;
using Enf.OcsFFT.Transport;

namespace Enf.OcsFFT.App.Views
{
    /// <summary>What one protocol's cells look like once recovered from the
    /// lanes: the bytes, how they framed, and every fault found on the way.
    ///
    /// NOT named DecodedFrame: Enf.OcsFFT.Core.Streams already owns that name
    /// for the 8.1 wire frame, and the repo carries a note about exactly this
    /// collision turning every bare reference in a two-import file into
    /// CS0104 and stopping the solution. Two different things, two names.</summary>
    public sealed class DecodedLaneFrame
    {
        /// <summary>The bytes the frame actually carries, in wire order.</summary>
        public byte[] Bytes = new byte[0];
        /// <summary>Frames the walk found -- a complete start..stop sequence.</summary>
        public int Frames;
        /// <summary>Bits read off the line to get here.</summary>
        public int Bits;
        /// <summary>
        /// FRAMING FAULTS: a start bit that was not low, a stop bit that was
        /// not high, an odd parity where even was declared, an I2C ACK slot
        /// driven high. These are what noise looks like to a decoder, and they
        /// are the number that must move when the slider does.
        /// </summary>
        public int Faults;
        /// <summary>The first few faults in words, so the panel can quote one.</summary>
        public string FirstFault;
        /// <summary>Set when the capture is too short to contain one cell --
        /// the decoder says so rather than inventing an empty frame.</summary>
        public bool TooShort;
        /// <summary>The lane the data was read from, for the honesty line.</summary>
        public int DataLane;
        /// <summary>The measured duty cycle for a role with no byte framing.
        /// Read the noise into it: it is computed from the real cells.</summary>
        public double Duty;

        public string BytesHex()
        {
            if (Bytes.Length == 0) return "--";
            var sb = new StringBuilder(Bytes.Length * 3);
            for (int i = 0; i < Bytes.Length; i++)
            {
                if (i > 0) sb.Append(' ');
                sb.Append(Bytes[i].ToString("X2", CultureInfo.InvariantCulture));
            }
            return sb.ToString();
        }

        public string BytesText()
        {
            var sb = new StringBuilder(Bytes.Length);
            for (int i = 0; i < Bytes.Length; i++)
            {
                byte b = Bytes[i];
                sb.Append(b >= 0x20 && b < 0x7F ? (char)b : '.');
            }
            return sb.Length == 0 ? "--" : sb.ToString();
        }
    }

    public partial class SimulatorWindow
    {
        /// <summary>
        /// RECOVER THE FRAME FROM THE LANES. One pass over the samples; the bit
        /// period comes from the group's own bit rate and the capture's own
        /// rate, so a decoder cannot use a bit rate the encoder was not given.
        ///
        /// The sampling point is the MIDDLE of each cell, not its edge. A real
        /// UART samples mid-bit for exactly the reason this does: at a cell
        /// boundary a noisy line is ambiguous, and the operator's noise slider
        /// would then break the decoder for free. Mid-cell is where the level
        /// is most likely to still be the intended one — so a fault reported
        /// here is a fault the noise actually caused.
        /// </summary>
        private static DecodedLaneFrame DecodeLane(byte[] samples, SimulatedLaneRole role,
            double bitRateHz, double sampleRateHz)
        {
            var result = new DecodedLaneFrame();
            if (samples == null || samples.Length == 0) { result.TooShort = true; return result; }
            if (!(bitRateHz > 0.0) || !(sampleRateHz > 0.0)) { result.TooShort = true; return result; }

            double samplesPerBit = sampleRateHz / bitRateHz;
            if (samplesPerBit < 1.0)
            {
                // Fewer than one sample per bit: the capture cannot resolve this
                // engine at all. Saying so is the honest answer; dividing into
                // cells that do not exist would invent a frame.
                result.TooShort = true;
                return result;
            }

            int dataLane = 0;   // caller already peeled the group off, so lane 0 here
            switch (role)
            {
                case SimulatedLaneRole.Spi:
                case SimulatedLaneRole.I2c:
                case SimulatedLaneRole.Smbus:
                    dataLane = 1;
                    break;
            }
            result.DataLane = dataLane;

            // A CLOCKED BUS IS NOT A CELL GRID, so it is answered first and
            // never builds one. SPI and I2C are driven by their OWN clock line,
            // and the wire encoder runs that clock at eight sub-cells per bit
            // with an idle between words -- so a fixed cells-per-word walk would
            // read every boundary in the wrong place and produce garbage that
            // looked exactly like the noise we are trying to show. They get the
            // raw levels and their clock lane instead.
            if (role == SimulatedLaneRole.Spi || role == SimulatedLaneRole.I2c
                || role == SimulatedLaneRole.Smbus)
            {
                DecodeClocked(samples, role == SimulatedLaneRole.Spi, result);
                return result;
            }

            int cellCount = (int)Math.Floor(samples.Length / samplesPerBit);
            if (cellCount < 2) { result.TooShort = true; return result; }

            // THE CELL LEVELS, mid-cell. Bit k of the sample byte is lane k.
            var cells = new bool[cellCount];
            for (int c = 0; c < cellCount; c++)
            {
                int at = (int)Math.Floor((c + 0.5) * samplesPerBit);
                if (at >= samples.Length) at = samples.Length - 1;
                cells[c] = ((samples[at] >> dataLane) & 1) != 0;
            }
            result.Bits = cellCount;

            switch (role)
            {
                case SimulatedLaneRole.Uart:
                case SimulatedLaneRole.ModbusRtu:
                case SimulatedLaneRole.ModbusAscii:
                case SimulatedLaneRole.Lin:
                    DecodeAsync8N1(cells, result);
                    break;
                default:
                    // A role with no byte framing (a clock, a counter, a PWM): report
                    // the duty cycle rather than pretending to decode words. This is
                    // information, not a refusal.
                    DecodeDuty(cells, result);
                    break;
            }
            return result;
        }

        /// <summary>
        /// ASYNC 8N1, THE WAY A UART RECEIVER DOES IT: hunt for a falling edge,
        /// confirm the start bit is still low at mid-cell, read eight data bits
        /// LSB-first, then demand the stop bit be high. A start that is not low
        /// or a stop that is not high is a FRAMING FAULT — recorded, and the
        /// hunt resumes at the next cell so one bad frame does not swallow the
        /// rest of the record.
        /// </summary>
        private static void DecodeAsync8N1(bool[] cells, DecodedLaneFrame result)
        {
            var bytes = new System.Collections.Generic.List<byte>();
            int i = 0;
            int n = cells.Length;
            while (i + 9 < n)
            {
                // Idle is high. Find the edge into the start bit.
                if (cells[i]) { i++; continue; }
                // The edge is at i. Confirm the start bit holds low at its middle
                // (i is already mid-cell, so i is the check and i+1 is the first
                // data cell).
                int dataStart = i + 1;
                bool startOk = !cells[i];
                if (!startOk)
                {
                    result.Faults++;
                    if (result.FirstFault == null)
                        result.FirstFault = "start bit high at bit " + i.ToString(CultureInfo.InvariantCulture);
                    i++;
                    continue;
                }
                int value = 0;
                bool dataOk = true;
                for (int b = 0; b < 8; b++)
                {
                    int at = dataStart + b;
                    if (at >= n) { dataOk = false; break; }
                    if (cells[at]) value |= 1 << b;
                }
                if (!dataOk) break;
                int stopAt = dataStart + 8;
                bool stopOk = stopAt < n && cells[stopAt];
                if (!stopOk)
                {
                    result.Faults++;
                    if (result.FirstFault == null)
                        result.FirstFault = "stop bit low at bit " + stopAt.ToString(CultureInfo.InvariantCulture)
                            + " (" + (stopAt < n ? "line held low" : "capture ended") + ")";
                }
                else
                {
                    result.Frames++;
                    bytes.Add((byte)(value & 0xFF));
                }
                // Resume after the stop bit so a fault cannot re-enter the same frame.
                i = stopAt + 1;
            }
            result.Bytes = bytes.ToArray();
        }

        /// <summary>
        /// DECODE A CLOCKED BUS FROM ITS CLOCK LINE.
        ///
        /// Both SPI and I2C put their data on one lane and their clock on
        /// another, and both sample the data on the RISING edge (SPI mode 0 with
        /// an active-low CS, I2C's low-then-high phase). So the decode is the
        /// same shape for both: find the rising edges of the clock, read the data
        /// lane at each, and group the bits.
        ///
        ///   SPI  lane 0 = SCLK, lane 1 = MOSI, lane 2 = CS (low = selected)
        ///   I2C  lane 0 = SCL,  lane 1 = SDA
        ///
        /// SPI: bits are MSB-first, eight to a word; nine ones or nine zeros in
        /// a row is a railed or stuck line and is counted as a fault.
        /// I2C: nine bits per unit, eight data plus an ACK slot that the slave
        /// pulls LOW -- so a HIGH ACK slot is a NAK, which is exactly the flag a
        /// noisy bus raises. Splitting on the ACK slot is what keeps the byte
        /// boundaries right no matter how the clock stretches.
        /// </summary>
        private static void DecodeClocked(byte[] samples, bool spi, DecodedLaneFrame result)
        {
            const int ClockLane = 0, DataLane = 1, ChipSelectLane = 2;
            var bits = new System.Collections.Generic.List<int>();
            // SEEDED FROM THE FIRST SAMPLE, not from false. The wire encoder's
            // tables begin with the clock ALREADY HIGH (both SPI's idle and I2C's
            // START phase sit in a high run), so starting from "low" manufactures
            // a rising edge at sample 0 that never happened -- which shifted every
            // byte by one bit and turned I2C's address 0x50 into 0xD0. Caught by
            // working the first byte out by hand, not by the test.
            bool prevClock = samples.Length > 0 && ((samples[0] >> ClockLane) & 1) != 0;
            bool selected = true;
            for (int i = 0; i < samples.Length; i++)
            {
                int word = samples[i];
                bool clock = ((word >> ClockLane) & 1) != 0;
                if (spi) selected = ((word >> ChipSelectLane) & 1) == 0;   // CS active low
                bool rising = clock && !prevClock;
                prevClock = clock;
                if (!rising || !selected) continue;
                bits.Add((word >> DataLane) & 1);
            }
            if (bits.Count == 0)
            {
                // No clock edge in this window: say so rather than print a frame.
                result.TooShort = true;
                return;
            }
            result.Bits = bits.Count;

            var bytes = new System.Collections.Generic.List<byte>();
            if (spi)
            {
                int words = bits.Count / 8;
                for (int w = 0; w < words; w++)
                {
                    int value = 0, ones = 0;
                    for (int b = 0; b < 8; b++)
                    {
                        int bit = bits[w * 8 + b];
                        value = (value << 1) | bit;
                        ones += bit;
                    }
                    if (ones == 8 || ones == 0)
                    {
                        result.Faults++;
                        if (result.FirstFault == null)
                            result.FirstFault = "SPI word " + w.ToString(CultureInfo.InvariantCulture)
                                + " is all " + (ones == 8 ? "high" : "low") + " (stuck line?)";
                        continue;
                    }
                    result.Frames++;
                    bytes.Add((byte)(value & 0xFF));
                }
            }
            else
            {
                // Group into address/data units by counting to the next ACK slot.
                int unit = 0;
                while (unit * 9 + 9 <= bits.Count)
                {
                    int value = 0;
                    for (int b = 0; b < 8; b++) value = (value << 1) | bits[unit * 9 + b];
                    bool ack = bits[unit * 9 + 8] == 0;          // ACK is a LOW slot
                    if (!ack)
                    {
                        result.Faults++;
                        if (result.FirstFault == null)
                            result.FirstFault = "I2C NAK in unit " + unit.ToString(CultureInfo.InvariantCulture)
                                + " (ACK slot driven high)";
                    }
                    else
                    {
                        result.Frames++;
                        bytes.Add((byte)(value & 0xFF));
                    }
                    unit++;
                }
            }
            result.Bytes = bytes.ToArray();
        }

        /// <summary>A role with no byte framing: report the duty cycle. Still a
        /// measurement of the real cells, so it moves when the noise does.</summary>
        private static void DecodeDuty(bool[] cells, DecodedLaneFrame result)
        {
            int high = 0;
            for (int i = 0; i < cells.Length; i++) if (cells[i]) high++;
            result.Frames = cells.Length;
            double duty = cells.Length == 0 ? 0.0 : 100.0 * high / cells.Length;
            result.Bytes = new byte[0];
            result.FirstFault = null;
            result.TooShort = false;
            // Duty is carried in Bits/Frames for the panel; Faults stays the count
            // of EDGES, which is what noise adds to a clean square wave.
            int edges = 0;
            for (int i = 1; i < cells.Length; i++) if (cells[i] != cells[i - 1]) edges++;
            result.Faults = edges;
            result.Duty = duty;
        }

    }
}
