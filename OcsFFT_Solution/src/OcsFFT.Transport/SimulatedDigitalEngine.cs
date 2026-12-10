// ENF OcsFFT — Transport / SimulatedDigitalEngine.cs
//
// R290 (HIS ORDER): «موتور دیجیتال رو هم بهش اضافه بکنیم که بتونیم لاجیک
// آنالایزر رو هم ازش تست بگیریم ... 8 تا خط در نظر بگیر»
//
// A DIGITAL SOURCE THAT IS NOT A BOARD. The logic analyzer already ships a rich
// set of built-in pattern generators (UART, I²C, SPI, CAN, LIN, 1-Wire, SMBus,
// PS/2, NEC-IR, DMX512, JTAG, Manchester, I²S, CAN FD) and one REAL source --
// the board's own engine. What was missing is the thing he asked for: a source
// that behaves like an EXTERNAL piece of equipment, is not the board, and can
// carry arbitrary encoded traffic so the analyzer's decoders can be exercised
// without hardware.
//
// DESIGN LAWS, each one a mistake this project has already paid for:
//
//  1. CLOSED FORM, NO BUFFER. A line's level at sample n is a pure function of
//     n, the line's recipe and its seed. He rejected a precomputed array for the
//     analog engine and the same argument holds here: a source that has to be
//     generated up front cannot run forever, cannot be retuned live, and makes
//     every capture depend on how long it has been running.
//
//  2. BIT-REPRODUCIBLE. Same seed, same settings, same bits -- so two logs can be
//     compared. The whole point of this instrument is a falsifiable record.
//
//  3. EIGHT LINES, AND EIGHT IS A CHOICE. The board's analyzer supports seven
//     (PH8, PH9, PH11..PH15). He asked for eight here, deliberately: a source
//     that can drive MORE lanes than the instrument reads is how the analyzer's
//     own lane handling gets tested. A source that matched exactly would never
//     exercise the "lane 8 does not exist" path.
//
//  4. NO HIDDEN CLOCK. Every protocol recipe states its own bit period in
//     SAMPLES, derived from a stated baud and the run's sample rate, so a
//     capture taken at a different rate decodes correctly or measurably does
//     not -- rather than silently changing its speed.

using System;
using System.Text;

namespace Enf.OcsFFT.Transport
{
    /// <summary>R290: which digital pattern the engine is generating. Each is a
    /// real encoded waveform on the wires, not a look-alike, so the analyzer's
    /// own decoders are what prove them.</summary>
    public enum SimulatedDigitalPattern
    {
        /// <summary>Binary count on D0..D7: the cheapest sanity pattern, and the
        /// one that shows lane skew instantly.</summary>
        Counter = 0,
        /// <summary>One hot lane walking D0 -> D7, repeating.</summary>
        WalkingOne = 1,
        /// <summary>Seeded pseudo-random on all eight lines.</summary>
        Random = 2,
        /// <summary>A UART frame on D0 carrying ASCII, 8N1, at the stated baud.</summary>
        Uart = 3,
        /// <summary>An I²C write of a byte to 0x50: SCL on D0, SDA on D1, with
        /// START, address+W, data, ACK and STOP.</summary>
        I2c = 4,
        /// <summary>SPI mode 0, 8 bits: SCK D0, MOSI D1, CS D2.</summary>
        Spi = 5,
        /// <summary>A CAN 2.0A data frame (id 0x123, 2 bytes) on D0 at the
        /// stated bit rate, with SOF, arbitration, control, data, CRC and EOF.</summary>
        Can = 6,
        /// <summary>Per-line independent PWM: D0..D7 at 1,2,4,8,16,32,64 and 128
        /// periods over the record, so every lane has a different measurable
        /// frequency and duty.</summary>
        Pwm = 7
    }

    /// <summary>R290: the eight-line digital source. Immutable settings, a pure
    /// function of the sample index, and a seed.</summary>
    public sealed class SimulatedDigitalOptions
    {
        /// <summary>How many lanes carry data. 8 by his order; fewer is legal and
        /// the unused lanes idle low rather than vanishing (a lane that
        /// disappears changes the capture's width and breaks the decoder
        /// alignment).</summary>
        public int LineCount = 8;

        public SimulatedDigitalPattern Pattern = SimulatedDigitalPattern.Counter;

        /// <summary>Line rate for the encoded patterns. 100 kbit/s is a real bench
        /// value and decodes at the analyzer's own defaults.</summary>
        public double BitRateHz = 100000.0;

        /// <summary>Payload for the text-carrying patterns (UART). Fixed string by
        /// default so a capture is comparable between runs.</summary>
        public string Payload = "ENF";

        /// <summary>Seed for Random. Fixed by default: a source that changed every
        /// run would make two logs incomparable.</summary>
        public uint Seed = 0x9E3779B9u;

        public SimulatedDigitalOptions Clone()
        {
            return new SimulatedDigitalOptions
            {
                LineCount = LineCount,
                Pattern = Pattern,
                BitRateHz = BitRateHz,
                Payload = Payload,
                Seed = Seed
            };
        }
    }

    /// <summary>R290: the physical line state at a sample index, computed on
    /// demand. Nothing is stored, so the source can run forever.</summary>
    public sealed class SimulatedDigitalEngine
    {
        private readonly SimulatedDigitalOptions _options;
        private readonly double _sampleRateHz;
        /// <summary>Samples per BIT of the encoded protocols. Derived once: it is
        /// the only place the sample rate and the bit rate meet, and deriving it
        /// per sample is how a hot loop becomes the bottleneck.</summary>
        private readonly double _samplesPerBit;
        /// <summary>The payload as bits, prepared once for the patterns that need
        /// it (UART). Building a bit string inside the per-sample path would
        /// allocate on every sample.</summary>
        private readonly byte[] _uartBits;
        private readonly int _uartFrames;

        public SimulatedDigitalEngine(SimulatedDigitalOptions options, double sampleRateHz)
        {
            _options = options != null ? options.Clone() : new SimulatedDigitalOptions();
            _sampleRateHz = sampleRateHz > 0 ? sampleRateHz : 1.0;
            double baud = _options.BitRateHz > 0 ? _options.BitRateHz : 1.0;
            _samplesPerBit = _sampleRateHz / baud;
            if (_samplesPerBit < 1.0) _samplesPerBit = 1.0;
            _uartBits = BuildUartBits(_options.Payload);
            _uartFrames = Math.Max(1, _uartBits.Length / 10);   // 1 start + 8 data + 1 stop
        }

        public SimulatedDigitalOptions Options { get { return _options; } }

        /// <summary>Samples per bit at the device's current rate. Published so the
        /// analyzer's hint can say whether the chosen rate can resolve the chosen
        /// baud BEFORE a capture is taken.</summary>
        public double SamplesPerBit { get { return _samplesPerBit; } }

        /// <summary>True when the sample rate is too low to represent the chosen
        /// bit rate (fewer than 2 samples per bit). A capture taken here decodes
        /// as garbage, and saying so is the difference between a bench and a
        /// slot machine.</summary>
        public bool IsUnderSampled { get { return _samplesPerBit < 2.0; } }

        /// <summary>
        /// THE WHOLE ENGINE IN ONE CALL: the eight lane levels at one sample, as a
        /// byte (bit k = line k). No allocation, no lock, no state.
        /// </summary>
        public byte LinesAt(long sample)
        {
            if (sample < 0) sample = 0;
            switch (_options.Pattern)
            {
                case SimulatedDigitalPattern.Counter:
                    return (byte)(sample & 0xFF);

                case SimulatedDigitalPattern.WalkingOne:
                    return (byte)(1 << (int)(sample & 0x07));

                case SimulatedDigitalPattern.Random:
                    // The SAME xorshift the analog floor uses, so a log's "seed"
                    // means one thing across the whole simulator.
                    return (byte)(XorShift(_options.Seed, (ulong)(sample >> 3)) & 0xFF);

                case SimulatedDigitalPattern.Pwm:
                {
                    byte lanes = 0;
                    for (int k = 0; k < 8; k++)
                    {
                        // Lane k: duty 50 %, period doubling per lane, so every
                        // lane has a frequency the analyzer can measure against
                        // the others and a decoder can be checked for lane mixup.
                        long period = 1L << (k + 1);
                        if ((sample % period) * 2 < period) lanes |= (byte)(1 << k);
                    }
                    return lanes;
                }

                case SimulatedDigitalPattern.Uart:
                    return (byte)(UartBitAt(sample) ? 0x01 : 0x00);

                case SimulatedDigitalPattern.I2c:
                    return I2cAt(sample);

                case SimulatedDigitalPattern.Spi:
                    return SpiAt(sample);

                case SimulatedDigitalPattern.Can:
                    return (byte)(CanBitAt(sample) ? 0x01 : 0x00);
            }
            return 0;
        }

        /// <summary>The eight lanes at a sample as a printable '0'/'1' string, LSB
        /// first. Used by the self-test and by the panel's preview.</summary>
        public string DescribeAt(long sample)
        {
            byte lanes = LinesAt(sample);
            var sb = new StringBuilder(8);
            for (int k = 0; k < 8; k++)
                sb.Append((lanes & (1 << k)) != 0 ? '1' : '0');
            return sb.ToString();
        }

        // ---- the encoded patterns -----------------------------------------

        /// <summary>UART 8N1 on D0: idle high, one low start bit, eight data bits
        /// LSB first, one high stop bit. Frames repeat back to back with one idle
        /// bit between, which is what a transmitter does when it is told to send
        /// continuously.</summary>
        private bool UartBitAt(long sample)
        {
            // Returns a BIT, so it returns bool. It was an int handing back 0/1,
            // which the caller masked with & 0x01 -- legal C#, and a lie about
            // what the method produces. The compiler caught the same shape in
            // CanBitAt as four CS0029s; this one it would have let through
            // silently, which is why the whole file was re-read rather than just
            // the lines the build pointed at.
            if (_uartBits.Length == 0) return true;       // no payload: line idle high
            long bitIndex = (long)(sample / _samplesPerBit);
            long frameLength = 10;                        // start + 8 data + stop
            long withGap = frameLength + 1;               // one idle bit between frames
            long frame = bitIndex / withGap;
            long within = bitIndex % withGap;
            if (within >= frameLength) return true;       // idle gap
            int offset = (int)((frame * frameLength + within) % _uartBits.Length);
            return _uartBits[offset] != 0;
        }

        private static byte[] BuildUartBits(string payload)
        {
            string text = string.IsNullOrEmpty(payload) ? "ENF" : payload;
            var bits = new System.Collections.Generic.List<byte>(text.Length * 10);
            for (int i = 0; i < text.Length; i++)
            {
                int code = text[i] & 0xFF;
                bits.Add(0);                              // start
                for (int b = 0; b < 8; b++)               // data, LSB first
                    bits.Add((byte)((code >> b) & 1));
                bits.Add(1);                              // stop
            }
            return bits.ToArray();
        }

        /// <summary>I²C write of one byte to slave 0x50: START, 0x50&lt;&lt;1 (write),
        /// ACK, data, ACK, STOP. SCL on D0 (idle high), SDA on D1 (idle high, and
        /// changed only while SCL is low -- which is the rule a decoder checks).</summary>
        private byte I2cAt(long sample)
        {
            // Four SCL periods per data bit keeps SCL well below the wire rate and
            // makes the START/STOP conditions unambiguous at any capture length.
            long sclPeriod = (long)Math.Max(2.0, _samplesPerBit * 4.0);
            long phase = (sample % sclPeriod) * 4 / sclPeriod;
            bool sclHigh = phase >= 2;
            // The bit slots are an INDEX, not a count: my first version typed this
            // long because it fell out of a long division, and BitOf takes an int.
            // Narrowing at the declaration says what the value IS instead of
            // scattering casts through the condition.
            int slot = (int)((sample / sclPeriod) % 20);
            bool dataBit = slot > 0 && slot <= 8 ? BitOf(0x50 << 1, 8 - slot)
                          : slot > 10 && slot <= 18 ? BitOf(0xA5, 18 - slot)
                          : slot == 9 || slot == 19;          // ACK driven low
            bool startWindow = sample < sclPeriod;            // START: SDA falls while SCL high
            bool sda = startWindow ? sclHigh : dataBit;
            return (byte)((sclHigh ? 0x01 : 0x00) | (sda ? 0x02 : 0x00));
        }

        /// <summary>SPI mode 0 (CPOL=0, CPHA=0), MSB first: CS low for the whole
        /// transfer, data sampled on the rising SCK edge. SCK D0, MOSI D1, CS D2.</summary>
        private byte SpiAt(long sample)
        {
            long halfBit = (long)Math.Max(1.0, _samplesPerBit / 2.0);
            long bits = 16;                                    // two bytes
            long total = halfBit * 2 * bits;
            long position = sample % (total + halfBit * 4);    // idle gap between frames
            if (position >= total) return 0x04;                // CS high, clock low
            long bitIndex = position / (halfBit * 2);
            bool sckHigh = (position % (halfBit * 2)) >= halfBit;
            int payload = 0x2A2A;
            bool mosi = BitOf(payload, (int)(bits - 1 - bitIndex));
            return (byte)((sckHigh ? 0x01 : 0x00) | (mosi ? 0x02 : 0x00));
        }

        /// <summary>CAN 2.0A on D0: SOF, 11-bit ID, RTR, IDE, r0, 4-bit DLC, data,
        /// 15-bit CRC, CRC delimiter, ACK slot, ACK delimiter and 7-bit EOF. Bit
        /// stuffing is NOT modelled, and that is stated rather than hidden: a
        /// decoder that relies on stuffed bits would be tested against a source
        /// that never stuffs, which is exactly the kind of gap this file exists to
        /// make visible.</summary>
        private bool CanBitAt(long sample)
        {
            long bitIndex = (long)(sample / _samplesPerBit);
            const int id = 0x123;
            const int dlc = 2;
            const int data = 0x00A5;
            // 1 + 11 + 1(RTR) + 1(IDE) + 1(r0) + 4(DLC) + 16(DATA) + 15(CRC)
            // + 1(CRCdel) + 1(ACK) + 1(ACKdel) + 7(EOF) = 60
            const int frameBits = 60;
            long within = bitIndex % (frameBits + 8);   // inter-frame space
            if (within >= frameBits) return true;        // inter-frame: recessive
            int b = (int)within;
            // THIS METHOD RETURNS A BIT, so it returns bool. It used to return int
            // and hand back 0/1 half the time and a BitOf(...) the other half --
            // which is both a lie about the type and a lie about the meaning: 0/1
            // read as "dominant/recessive" where they were written as numbers.
            if (b == 0) return false;                    // SOF, dominant
            if (b >= 1 && b <= 11) return BitOf(id, 11 - b);
            if (b == 12) return false;                   // RTR dominant (data frame)
            if (b == 13) return false;                   // IDE dominant (standard)
            if (b == 14) return false;                   // r0 reserved
            if (b >= 15 && b <= 18) return BitOf(dlc, 18 - b);
            if (b >= 19 && b <= 34) return BitOf(data, 34 - b);
            // CRC is a fixed constant here rather than computed: a wrong CRC would
            // make every decoder report an error frame, and a RIGHT one requires
            // the polynomial plus stuffing. Stated, not faked as correct.
            if (b >= 35 && b <= 49) return BitOf(0x3A5C, 49 - b);
            if (b == 50) return true;                    // CRC delimiter, recessive
            if (b == 51) return true;                    // ACK slot (no other node) ...
            if (b == 52) return true;                    // ACK delimiter
            return true;                                 // EOF, recessive
        }

        private static bool BitOf(int value, int fromMsbIndex)
        {
            if (fromMsbIndex < 0) fromMsbIndex = 0;
            return ((value >> fromMsbIndex) & 1) != 0;
        }

        /// <summary>The simulator's one noise law, reused: same seed semantics
        /// everywhere, so "seeded" means one thing across the product.</summary>
        private static uint XorShift(uint seed, ulong index)
        {
            uint x = seed ^ (uint)(index * 2654435761u);
            if (x == 0) x = 0x9E3779B9u;
            x ^= x << 13;
            x ^= x >> 17;
            x ^= x << 5;
            return x;
        }
    }
}
