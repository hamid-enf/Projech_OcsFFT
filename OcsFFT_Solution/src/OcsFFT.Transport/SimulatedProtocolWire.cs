// =====================================================================
// ENF OcsFFT — Transport / SimulatedProtocolWire.cs
// ---------------------------------------------------------------------------
// R292: THE WIRE. One pure function per protocol, each answering a single
// question: "what does this lane look like at sample k?"
//
// THE LAW OF THIS FILE, and the reason it exists separately from the engine:
//
//   A GENERATOR IS ONLY REAL IF ITS OWN DECODER READS BACK WHAT IT WROTE.
//
// A waveform that looks like a pretty UART and decodes to nothing is worse than
// no waveform, because it makes the analyzer look broken. So every encoder here
// is written against the decoder in Core/Signals/Decoders and the self-test runs
// each one THROUGH that decoder and compares the decoded rows. Where I could not
// honestly meet that bar (CAN FD's CRC, Parallel bus's pin cost) the catalogue
// says so and no waveform is drawn.
//
// Everything is a closed-form function of (sample, rate, bit rate, group index).
// No buffers, no accumulators, no state between calls: the plan it feeds is
// required to be a pure function of the sample index so two captures of the same
// plan are byte-identical. An accumulator would break that silently.
//
// Bit time is `samplesPerBit = sampleRate / bitRate`; fractional sample counts
// are fine because every index is computed as floor(k / spb).
// =====================================================================

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace Enf.OcsFFT.Transport
{
    /// <summary>One lane's two levels and the wire encoder for one role.</summary>
    public static class SimulatedProtocolWire
    {
        /// <summary>
        /// How long ONE frame of this protocol occupies the wire, in seconds, at
        /// the given bit rate and payload. Zero when the role has no fixed frame
        /// (a clock, a counter, noise).
        ///
        /// This exists so a caller can size a capture from the SAME table the
        /// generator draws from. A second copy of the timings would be a second
        /// truth, and the two would drift apart silently -- the reader would then
        /// be measuring a frame the generator no longer produces.
        /// </summary>
        public static double FrameSeconds(SimulatedLaneRole role, double bitRateHz, string payload)
        {
            if (bitRateHz <= 0) return 0.0;
            double cell = 1.0 / bitRateHz;                       // seconds per bit
            switch (role)
            {
                case SimulatedLaneRole.Uart:
                {
                    bool[] bits = UartBits(payload);
                    return bits.Length * cell;
                }
                case SimulatedLaneRole.Can: return CanFrameBits().Length * cell;
                case SimulatedLaneRole.Lin: return _linBits.Length * cell;
                case SimulatedLaneRole.Dmx512: return _dmxBits.Length * cell;
                case SimulatedLaneRole.Manchester:
                {
                    bool[] bits = BuildManchesterBits(string.IsNullOrEmpty(payload) ? "ENF" : payload);
                    return bits.Length * cell;
                }
                case SimulatedLaneRole.OneWire: return 0.0;      // laid out in slot time
                case SimulatedLaneRole.NecIr:
                {
                    // In microseconds, then to seconds.
                    double us = 0.0;
                    for (int i = 0; i < _necRuns.Length; i++) us += Math.Abs(_necRuns[i]);
                    return us / 1e6;
                }
                case SimulatedLaneRole.Ps2: return Ps2Frame().Length * cell;
                case SimulatedLaneRole.I2s: return 0.0;          // continuous stream
                // THE SEGMENT-TABLE PROTOCOLS DO HAVE A LENGTH, and returning 0
                // for them would tell the bench "no fixed frame" -- so it would
                // never size a record for them and a long one would fail exactly
                // the way NEC did. Their tables are built the same way the
                // generator builds them, so the count is the same truth.
                case SimulatedLaneRole.Spi:
                    return SpiTable(PayloadBytes(payload, "SPI")).Length * cell;
                case SimulatedLaneRole.I2c: return I2cTable(false).Length * cell;
                case SimulatedLaneRole.Smbus: return I2cTable(true).Length * cell;
                case SimulatedLaneRole.Jtag: return _jtagTable.Length * cell;
                // I2C-family and JTAG tables are 64/32-bit walks per transaction;
                // they are short (a few hundred cells), so the floor record covers
                // them -- but the number is real rather than a guess.
                case SimulatedLaneRole.ModbusRtu:
                case SimulatedLaneRole.ModbusAscii:
                    return 0.0;                                  // streamed, not framed
                default: return 0.0;
            }
        }

        /// <summary>
        /// The lane word (bit j = the group's lane j) at one sample.
        ///
        /// Returns 0 for a role the bench does not generate, so an unsupported
        /// card can never silently draw invented traffic.
        /// </summary>
        public static byte LinesAt(SimulatedLaneRole role, double sample, double sampleRateHz,
            double bitRateHz, string payload)
        {
            double spb = SamplesPerBit(sampleRateHz, bitRateHz);
            switch (role)
            {
                case SimulatedLaneRole.Uart: return (byte)(UartBit(sample, spb, UartBits(payload)) ? 1 : 0);
                case SimulatedLaneRole.ModbusRtu: return (byte)(ModbusRtuBit(sample, spb, payload) ? 1 : 0);
                case SimulatedLaneRole.ModbusAscii: return (byte)(ModbusAsciiBit(sample, spb, payload) ? 1 : 0);
                case SimulatedLaneRole.Spi: return SpiWord(sample, spb, payload);
                case SimulatedLaneRole.I2c: return I2cWord(sample, spb, false);
                case SimulatedLaneRole.Smbus: return I2cWord(sample, spb, true);
                case SimulatedLaneRole.Can: return (byte)(CanBit(sample, spb) ? 1 : 0);
                case SimulatedLaneRole.Lin: return (byte)(LinBit(sample, spb) ? 1 : 0);
                case SimulatedLaneRole.Dmx512: return (byte)(DmxBit(sample, spb) ? 1 : 0);
                case SimulatedLaneRole.Ps2: return Ps2Word(sample, spb);
                case SimulatedLaneRole.NecIr: return (byte)(NecBit(sample, spb, bitRateHz) ? 1 : 0);
                case SimulatedLaneRole.Manchester: return (byte)(ManchesterBit(sample, spb, payload) ? 1 : 0);
                case SimulatedLaneRole.OneWire: return (byte)(OneWireBit(sample, spb) ? 1 : 0);
                case SimulatedLaneRole.I2s: return I2sWord(sample, spb);
                case SimulatedLaneRole.Jtag: return JtagWord(sample, spb);
                // R291's generic sources: a clock, a counter, a walking one, noise.
                case SimulatedLaneRole.Clock: return (byte)((long)(sample / Math.Max(2.0, spb)) % 2 == 0 ? 1 : 0);
                case SimulatedLaneRole.Counter:
                {
                    long n = (long)(sample / Math.Max(2.0, spb));
                    return (byte)(n & 0xFF);
                }
                case SimulatedLaneRole.WalkingOne:
                {
                    long n = (long)(sample / Math.Max(2.0, spb));
                    return (byte)(1u << (int)(n % 8));
                }
                case SimulatedLaneRole.Random:
                {
                    long n = (long)(sample / Math.Max(2.0, spb));
                    return (byte)(Hash(n, 0x9E3779B9u) & 0xFF);
                }
            }
            return 0;
        }

        /// <summary>Samples per bit; 1.0 when either side is not positive, so a
        /// half-built card draws idle instead of dividing by zero.</summary>
        public static double SamplesPerBit(double sampleRateHz, double bitRateHz)
        {
            if (!(sampleRateHz > 0.0) || !(bitRateHz > 0.0)) return 1.0;
            return sampleRateHz / bitRateHz;
        }

        // ------------------------------------------------------------------
        // UART 8N1, and the two Modbus framings that ride on it.
        // ------------------------------------------------------------------

        /// <summary>8N1 bit string for a payload: per character START(0), 8 data
        /// LSB-first, STOP(1). No inter-frame idle bit on PURPOSE: the decoder
        /// finds a start bit by a 1-to-0 edge and needs only a believable idle
        /// run, and adding a gap bit here would make the sample arithmetic in the
        /// tests depend on a number the decoder does not care about.</summary>
        public static bool[] UartBits(string payload)
        {
            string text = string.IsNullOrEmpty(payload) ? "ENF" : payload;
            var bits = new List<bool>(text.Length * 11 + 2);

            // IDLE HIGH BEFORE THE FIRST START BIT, AND BETWEEN FRAMES.
            //
            // Without it the bit string BEGINS with the start bit, and a decoder
            // that finds a frame by its falling edge sees that edge only if the
            // previous sample happened to be high. In practice it does not: the
            // very first sample is already low, so the walk hunts for the next
            // 1-to-0 edge -- which is inside the FIRST DATA BYTE -- and decodes
            // every subsequent frame one bit out of phase. The output looks
            // plausible (0x94, 0x19 instead of 0x45, 0x4E) which is exactly why
            // this has to be a test and not an eyeball.
            bits.Add(true);
            for (int i = 0; i < text.Length; i++)
            {
                int code = text[i] & 0xFF;
                bits.Add(false);                                  // start
                for (int b = 0; b < 8; b++) bits.Add(((code >> b) & 1) != 0);   // LSB first
                bits.Add(true);                                   // stop
                bits.Add(true);                                   // one idle bit between frames
            }
            return bits.ToArray();
        }

        private static bool UartBit(double sample, double spb, bool[] bits)
        {
            if (bits.Length == 0) return true;                   // idle high
            long bitIndex = (long)Math.Floor(sample / spb);
            return bits[(int)(bitIndex % bits.Length)];
        }

        private static bool UartBit(double sample, double spb, string payload)
        {
            return UartBit(sample, spb, UartBits(payload));
        }

        /// <summary>Modbus RTU: slave 0x11, function 0x03, four bytes, CRC-16/MODBUS
        /// low byte first, with the 3.5-character silent interval between frames.
        /// The gap is part of the protocol, not decoration: an RTU decoder that
        /// cannot see a frame boundary cannot frame.</summary>
        private static bool ModbusRtuBit(double sample, double spb, string payload)
        {
            // Frame bytes: 0x11 0x03 0x00 0x00 0x00 0x04 then CRC.
            byte[] frame = ModbusRtuFrame(payload);
            var bits = new List<bool>(frame.Length * 10 + 40);
            // A 4-character idle run before each frame (the 3.5-char t3.5 gap plus
            // the idles the decoder needs to see before a start edge).
            for (int i = 0; i < 4 * 10; i++) bits.Add(true);
            for (int i = 0; i < frame.Length; i++)
            {
                int code = frame[i];
                bits.Add(false);
                for (int b = 0; b < 8; b++) bits.Add(((code >> b) & 1) != 0);
                bits.Add(true);
            }
            for (int i = 0; i < 4 * 10; i++) bits.Add(true);
            return UartBit(sample, spb, bits.ToArray());
        }

        /// <summary>The RTU frame for a payload, with a correct CRC. Public so the
        /// self-test can assert the CRC independently of the decoder.</summary>
        public static byte[] ModbusRtuFrame(string payload)
        {
            // The payload's first character picks the slave address, so a test can
            // make two cards distinguishable without a second option field.
            int slave = 0x11;
            if (!string.IsNullOrEmpty(payload)) slave = payload[0] & 0x7F;
            if (slave == 0) slave = 0x11;
            var body = new byte[] { (byte)slave, 0x03, 0x00, 0x00, 0x00, 0x04 };
            ushort crc = Crc16Modbus(body, 0, body.Length);
            var frame = new byte[body.Length + 2];
            Array.Copy(body, frame, body.Length);
            frame[body.Length] = (byte)(crc & 0xFF);            // low byte first
            frame[body.Length + 1] = (byte)((crc >> 8) & 0xFF);
            return frame;
        }

        /// <summary>CRC-16/MODBUS: poly 0x8005 reflected (0xA001), init 0xFFFF.</summary>
        public static ushort Crc16Modbus(byte[] data, int offset, int count)
        {
            ushort crc = 0xFFFF;
            for (int i = 0; i < count; i++)
            {
                crc ^= data[offset + i];
                for (int b = 0; b < 8; b++)
                    crc = (crc & 1) != 0 ? (ushort)((crc >> 1) ^ 0xA001) : (ushort)(crc >> 1);
            }
            return crc;
        }

        /// <summary>Modbus ASCII: ':' then two hex characters per byte then CR LF.
        /// The decoder frames on the colon and the CR LF, so both must be there.</summary>
        private static bool ModbusAsciiBit(double sample, double spb, string payload)
        {
            byte[] frame = ModbusRtuFrame(payload);
            var sb = new StringBuilder();
            sb.Append(':');
            for (int i = 0; i < frame.Length; i++)
                sb.Append(frame[i].ToString("X2", CultureInfo.InvariantCulture));
            // LRC: two's complement of the byte sum, as one hex byte.
            byte sum = 0;
            for (int i = 0; i < frame.Length; i++) sum += frame[i];
            sb.Append(((byte)(0 - sum)).ToString("X2", CultureInfo.InvariantCulture));
            sb.Append("\r\n");
            var bits = new List<bool>(sb.Length * 10 + 40);
            for (int i = 0; i < 4 * 10; i++) bits.Add(true);
            string text = sb.ToString();
            for (int i = 0; i < text.Length; i++)
            {
                int code = text[i] & 0xFF;
                bits.Add(false);
                for (int b = 0; b < 8; b++) bits.Add(((code >> b) & 1) != 0);
                bits.Add(true);
            }
            for (int i = 0; i < 4 * 10; i++) bits.Add(true);
            return UartBit(sample, spb, bits.ToArray());
        }

        // ==================================================================
        // THE SEGMENT TABLE
        //
        // The single-wire protocols above are a bit stream, and a bit stream is
        // easy: index = floor(sample / spb). The MULTI-WIRE protocols are not,
        // because what matters is the RELATIONSHIP between two edges -- I2C
        // only means anything if SDA changes while SCL is LOW, and SPI only
        // means anything if the data is stable ON the sampling edge.
        //
        // Writing those as arithmetic over `sample` produces code that is
        // right at one sample rate and wrong at another, and wrongness there
        // looks exactly like a broken decoder. So each multi-wire protocol
        // declares a TABLE: a list of (duration in bit cells, lane levels).
        // LinesAt then answers by walking cumulative durations and taking the
        // one that contains the sample. The table is where the timing is
        // legible, and it is what the round-trip test exercises.
        // ==================================================================

        private struct Seg
        {
            /// <summary>Duration in BIT CELLS (1.0 = one spb).</summary>
            public double Cells;
            /// <summary>Lane levels for this segment, bit j = the group's lane j.</summary>
            public byte Word;
            public Seg(double cells, byte word) { Cells = cells; Word = word; }
        }

        /// <summary>Answer a segment table at a sample. Pure: the table is fixed,
        /// so the answer depends only on the index.</summary>
        private static byte Walk(IList<Seg> table, double sample, double spb)
        {
            if (table == null || table.Count == 0) return 0;
            double total = 0.0;
            for (int i = 0; i < table.Count; i++) total += table[i].Cells;
            if (!(total > 0.0)) return 0;
            // Position in bit cells, folded into one period of the table.
            double t = sample / Math.Max(1e-9, spb);
            t = t - Math.Floor(t / total) * total;
            double cursor = 0.0;
            for (int i = 0; i < table.Count; i++)
            {
                cursor += table[i].Cells;
                if (t < cursor) return table[i].Word;
            }
            return table[table.Count - 1].Word;
        }

        // ------------------------------------------------------------------
        // SPI mode 0: CPOL=0 (SCLK idles low), CPHA=0 (sample on the RISING
        // edge), MSB first, CS active low framing each word.
        //
        //   lane 0 = SCLK, lane 1 = MOSI, lane 2 = CS (bit 2 = CS high)
        //
        // The timing that makes it decodable, and why it is laid out this way:
        // the data for a bit is already stable when SCLK rises, and it changes
        // a quarter cell AFTER SCLK falls. Putting the change ON the falling
        // edge is legal SPI but leaves the decoder one sample of settling, and
        // at a low capture rate "one sample of settling" reads as the previous
        // bit.
        // ------------------------------------------------------------------

        private static readonly Dictionary<int, Seg[]> _spiTables = new Dictionary<int, Seg[]>();

        private static Seg[] SpiTable(byte[] bytes)
        {
            int key = bytes.Length * 31 + bytes[0];
            Seg[] cached;
            if (_spiTables.TryGetValue(key, out cached)) return cached;

            var table = new List<Seg>(bytes.Length * 8 * 5 + 8);
            // Idle: CS high, clock low.
            table.Add(new Seg(1.0, 0x04));
            foreach (byte value in bytes)
            {
                for (int b = 7; b >= 0; b--)                       // MSB first
                {
                    bool data = ((value >> b) & 1) != 0;
                    // CS asserted (active low) for the whole word.
                    byte level = (byte)(data ? 0x02 : 0x00);
                    table.Add(new Seg(0.125, level));              // SCLK low, data valid
                    table.Add(new Seg(0.125, (byte)(level | 0x01)));// rise: sampled here
                    table.Add(new Seg(0.125, (byte)(level | 0x01)));// SCLK high
                    table.Add(new Seg(0.125, level));              // fall
                    table.Add(new Seg(0.500, level));              // SCLK low, data settled
                }
                // A short deselect so each word is CS-framed rather than one
                // endless transaction.
                table.Add(new Seg(0.25, 0x04));
                table.Add(new Seg(0.25, 0x00));                    // re-asserted
            }
            table.Add(new Seg(1.0, 0x04));
            Seg[] result = table.ToArray();
            _spiTables[key] = result;
            return result;
        }

        private static byte SpiWord(double sample, double spb, string payload)
        {
            byte[] bytes = PayloadBytes(payload, "SPI");
            return Walk(SpiTable(bytes), sample, spb);
        }

        // ------------------------------------------------------------------
        // I2C / SMBus: SCL on lane 0, SDA on lane 1.
        //
        // The decoder's law (I2cBytes) is precise and worth meeting exactly:
        //   * a bit is sampled on an SCL RISING edge;
        //   * a START or STOP is an SDA change while SCL is HIGH, and it must
        //     sit at least HALF the previous high phase into the current one,
        //     otherwise a settling data bit is mistaken for a condition;
        //   * within a bit, SDA must be settled before the rise.
        //
        // So every bit cell is high(4) low(2) low-with-next-data(2) in eighths:
        // the data changes in the middle of the LOW phase, well away from both
        // edges, and START/STOP get a full cell of high in which to cross.
        // ------------------------------------------------------------------

        private static readonly Dictionary<int, Seg[]> _i2cTables = new Dictionary<int, Seg[]>();

        private static Seg[] I2cTable(bool smbus)
        {
            int key = smbus ? 1 : 0;
            Seg[] cached;
            if (_i2cTables.TryGetValue(key, out cached)) return cached;

            const byte SCL = 1, SDA = 2;

            // THE DUTY CYCLE IS THE WHOLE TRICK, and it is worth stating because
            // getting it wrong looks exactly like a broken decoder.
            //
            // The decoder requires that a START/STOP SDA change sits at least
            // HALF THE PREVIOUS HIGH PHASE into the current high run (its
            // anti-false-condition margin, R662). With a 50/50 clock and SDA
            // changing midway through the low phase, by the time SDA changes
            // the high run is only half a phase old, the margin is exactly
            // half a phase, and the comparison fails -- every START and STOP
            // is invisible and the bytes run together.
            //
            // So SCL here is 6 cells high to 2 low. The data still changes in
            // the LOW phase (the decoder's other law: a bit is settled before
            // the rise), and the 6-cell high leaves a comfortable margin for
            // the two conditions that live on it.
            const double High = 6.0, Low = 2.0;

            var table = new List<Seg>(200);
            // Idle: both high.
            table.Add(new Seg(4.0, (byte)(SCL | SDA)));
            // START: SDA falls deep inside a high phase.
            table.Add(new Seg(2.0, (byte)(SCL | SDA)));
            table.Add(new Seg(4.0, SCL));                        // SDA low, SCL still high
            // R296c/2: THE FIRST DATA BIT NEEDS A LOW PHASE OF ITS OWN.
            //
            // Every bit after the first arrives as High-then-Low, so it owns a
            // rising edge. The START above ends with SCL already HIGH, and the
            // first bit's segment is ALSO high -- so those two runs merge into one
            // and bit 0 gets no edge at all. A receiver then attributes the first
            // edge it sees to bit 0, shifts the whole address left by one and
            // reads 0xA0 where 0x50 was sent; the bits that follow land back in
            // phase, so the corruption is confined to one bit per byte and looks
            // plausible. (The tab's old frozen word labels said "A0 22 44" --
            // they had hardcoded this exact misread.)
            //
            // SDA also has to CHANGE while SCL is low, which is I2C's own rule and
            // which the merged run violated too. One low segment fixes both.
            table.Add(new Seg(Low, 0));
            // Address 0x50 write, then two data bytes, ACK after each.
            foreach (bool bit in I2cBitSequence(smbus))
            {
                table.Add(new Seg(High, (byte)(SCL | (bit ? SDA : 0))));  // high: sampled at the rise
                table.Add(new Seg(Low, (byte)(bit ? SDA : 0)));           // low: the bit
            }
            // STOP: SDA rises deep inside a high phase, SCL high throughout.
            table.Add(new Seg(High, SCL));                       // SCL high, SDA still low
            table.Add(new Seg(4.0, (byte)(SCL | SDA)));          // SDA rises while SCL high
            table.Add(new Seg(4.0, (byte)(SCL | SDA)));          // idle
            Seg[] result = table.ToArray();
            _i2cTables[key] = result;
            return result;
        }

        /// <summary>The SDA level per clocked bit: three address/data bytes plus
        /// an ACK after each, MSB first. ACK is LOW (the slave pulls down), which
        /// is what the decoder reports as acknowledged.</summary>
        private static bool[] I2cBitSequence(bool smbus)
        {
            var bits = new List<bool>(45);
            int[] bytes = smbus
                ? new[] { 0x50, 0x11, 0x22 }
                : new[] { 0x50, 0x11, 0x22 };
            foreach (int value in bytes)
            {
                for (int b = 7; b >= 0; b--) bits.Add(((value >> b) & 1) != 0);
                bits.Add(false);                                 // ACK: low
            }
            return bits.ToArray();
        }

        private static byte I2cWord(double sample, double spb, bool smbus)
        {
            return Walk(I2cTable(smbus), sample, spb);
        }

        // ------------------------------------------------------------------
        // PS/2: clock on lane 0, data on lane 1. The device changes data while
        // the clock is LOW and the rising edge is what a host samples, so the
        // change must lead the rise, not coincide with it.
        // ------------------------------------------------------------------

        /// <summary>One PS/2 device-to-host frame: start(0), eight data bits LSB
        /// first, odd parity, stop(1). Eleven bits, the device protocol's own
        /// width.</summary>
        public static bool[] Ps2Frame()
        {
            const int value = 0x1C;                             // any byte; a "make" code
            var bits = new List<bool>(11);
            bits.Add(false);                                    // start
            int ones = 0;
            for (int b = 0; b < 8; b++)
            {
                bool bit = ((value >> b) & 1) != 0;
                if (bit) ones++;
                bits.Add(bit);                                  // LSB first
            }
            bits.Add((ones & 1) == 0);                          // odd parity
            bits.Add(true);                                     // stop
            return bits.ToArray();
        }

        private static readonly Seg[] _ps2Table = BuildPs2Table();

        private static Seg[] BuildPs2Table()
        {
            // THE DECODER SAMPLES ON THE FALLING CLOCK EDGE, and flags a data
            // change coincident with that edge as UNCERTAIN. A device changes its
            // data during the low phase, so the value a falling edge reads is the
            // bit that has been held through the preceding high phase.
            //
            // So each bit is: clock HIGH with this bit's data (the decoder will
            // read it at the next fall), then clock LOW, then the data moves to the
            // NEXT bit while the clock is still low. Nothing changes at an edge.
            bool[] bits = Ps2Frame();
            var table = new List<Seg>(bits.Length * 3 + 4);
            table.Add(new Seg(3.0, 0x03));                       // idle: both high
            for (int i = 0; i < bits.Length; i++)
            {
                bool bit = bits[i];
                bool next = bits[(i + 1) % bits.Length];
                byte level = (byte)(bit ? 0x02 : 0x00);
                table.Add(new Seg(0.4, (byte)(level | 0x01)));    // clock high: held, read at the fall
                table.Add(new Seg(0.3, level));                  // clock low: data still stable
                table.Add(new Seg(0.3, (byte)(next ? 0x02 : 0x00)));  // move to the next bit, mid-low
            }
            table.Add(new Seg(3.0, 0x03));
            return table.ToArray();
        }

        private static byte Ps2Word(double sample, double spb)
        {
            return Walk(_ps2Table, sample, spb);
        }

        // ------------------------------------------------------------------
        // I2S: SCK on lane 0, WS on lane 1, SD on lane 2. Data is valid on the
        // RISING SCK edge and changes on the falling one; WS low is the left
        // channel. Each channel is a 32-bit slot.
        // ------------------------------------------------------------------

        private static readonly Seg[] _i2sTable = BuildI2sTable();

        private static Seg[] BuildI2sTable()
        {
            var table = new List<Seg>(140);
            // 64 bit cells: left 32 then right 32. Data occupies the top eight
            // bits of each slot and is zero below, which is what a 24-bit word
            // left-justified in a 32-bit slot looks like.
            for (int slot = 0; slot < 2; slot++)
            {
                int word = slot == 0 ? 0x11 : 0x22;
                for (int b = 0; b < 32; b++)
                {
                    bool ws = slot == 1;
                    bool sd = b >= 24 && ((word >> (31 - b)) & 1) != 0;
                    byte level = (byte)((sd ? 0x04 : 0x00) | (ws ? 0x02 : 0x00));
                    table.Add(new Seg(0.5, level));                // SCK low, data stable
                    table.Add(new Seg(0.5, (byte)(level | 0x01)));  // rise: sampled
                }
            }
            return table.ToArray();
        }

        private static byte I2sWord(double sample, double spb)
        {
            return Walk(_i2sTable, sample, spb);
        }

        // ------------------------------------------------------------------
        // JTAG: TCK on lane 0, TMS on lane 1, TDI on lane 2, TDO on lane 3.
        // The TAP moves on the RISING TCK edge and reads TMS on that edge, so
        // TMS must be stable before the rise and change after it.
        // ------------------------------------------------------------------

        /// <summary>One DR shift's worth of TCK edges, as TMS decisions.
        ///
        /// The TAP path is a STATE MACHINE and the decoder runs it, so this has
        /// to be a legal walk, not a plausible-looking one:
        ///
        ///   5 x TMS=1      -> Test-Logic-Reset (from any state)
        ///   TMS=0          -> Run-Test/Idle
        ///   TMS=1,0,0      -> Select-DR, Capture-DR, Shift-DR
        ///   k x TMS=0      -> stay in Shift-DR for k edges (this is the SHIFT)
        ///   TMS=1          -> Exit1-DR, the edge that shifts the LAST bit
        ///   TMS=0          -> Update-DR
        ///   TMS=0          -> Run-Test/Idle
        ///
        /// WHAT WAS WRONG: I entered Shift-DR and shifted exactly two bits, then
        /// jumped to reset with five 1s. A five-1 run leaves Shift-DR on its
        /// FIRST edge, so the shift window was two edges long and the decoder --
        /// which needs a contiguous Run of zero-TMS edges to call a shift at all
        /// -- saw a state walk with no transaction in it and produced no rows.
        ///
        /// Eight shift bits here: a plausible IR/DR byte, and enough that the
        /// window is unambiguous.
        /// </summary>
        public const int JtagShiftBits = 8;

        public static bool[] JtagTms()
        {
            var tms = new List<bool>(32);
            for (int i = 0; i < 5; i++) tms.Add(true);      // -> Test-Logic-Reset
            tms.Add(false);                                  // -> Run-Test/Idle
            tms.Add(true);                                   // -> Select-DR
            tms.Add(false);                                  // -> Capture-DR
            tms.Add(false);                                  // -> Shift-DR
            for (int i = 0; i < JtagShiftBits; i++) tms.Add(false);  // SHIFT
            tms.Add(true);                                   // -> Exit1-DR (last bit)
            tms.Add(false);                                   // -> Update-DR
            tms.Add(false);                                   // -> Run-Test/Idle
            return tms.ToArray();
        }

        private static readonly Seg[] _jtagTable = BuildJtagTable();

        private static Seg[] BuildJtagTable()
        {
            var table = new List<Seg>(80);
            table.Add(new Seg(2.0, 0x00));                       // idle low clock
            bool[] tms = JtagTms();
            for (int i = 0; i < tms.Length; i++)
            {
                bool tdi = (i & 1) != 0;
                byte level = (byte)((tms[i] ? 0x02 : 0x00) | (tdi ? 0x04 : 0x00));
                table.Add(new Seg(0.5, level));                   // TCK low, TMS/TDI set
                table.Add(new Seg(0.5, (byte)(level | 0x01)));     // rise: the TAP steps
            }
            table.Add(new Seg(2.0, 0x00));
            return table.ToArray();
        }

        private static byte JtagWord(double sample, double spb)
        {
            return Walk(_jtagTable, sample, spb);
        }

        // ==================================================================
        // THE BIT-STREAM PROTOCOLS
        //
        // One wire carrying a sequence of bits, so the encoder is a bit table
        // plus an index: no edge relationships to get wrong. The table folds
        // into one period of the frame, and the trailing idle run is part of
        // it, because a decoder needs somewhere to detect a frame boundary.
        // ==================================================================

        // ------------------------------------------------------------------
        // CAN 2.0A: standard 11-bit identifier, stuff bits, CRC-15, four data
        // bytes, then the FIXED FORM. Lane 0 is the single-ended bus.
        // ------------------------------------------------------------------

        /// <summary>One CAN 2.0A frame as a bit string, stuff bits included.
        ///
        /// Stuffing is not decoration: the decoder destuffs and treats a fifth
        /// identical bit with no stuff bit as a STUFF ERROR. This payload
        /// (id 0x123, data 11 22 33 44) happens to contain no five-run, so the
        /// walk inserts nothing here; it runs regardless, so a payload that
        /// does need stuff bits gets them.
        /// </summary>
        public static bool[] CanFrameBits()
        {
            // MIRRORS CanWireDecoder.ParseFrame EXACTLY, in its read order:
            //   SOF(0) | id11 | RTR | IDE | r0 | DLC4 | data | CRC15 | delim(1)
            // Two things here were WRONG and both produced a frame that looked
            // perfect on the wire:
            //
            //  * NO SOF BIT. The decoder's FIRST bit is the start-of-frame and it
            //    is part of the CRC span (CanWire.Crc15 over "SOF..data"). I began
            //    at the id, so every field landed one bit early -- the decoder read
            //    a valid-looking frame with a bad CRC.
            //  * THE WRONG CRC, see Crc15Can below.
            //
            // The SOF also matters for STUFFING PHASE: it is the first bit of the
            // stuffed region, and dominant, so any five-run count starts from it.
            var raw = new List<bool>();
            raw.Add(false);                                     // SOF: dominant
            const int id = 0x123;
            for (int b = 10; b >= 0; b--) raw.Add(((id >> b) & 1) != 0);
            raw.Add(false);                                     // RTR: data frame
            raw.Add(false);                                     // IDE: standard
            raw.Add(false);                                     // r0 reserved
            // DLC = 4, four bits MSB-FIRST: 0100. What was here was
            // false,false,true,false -- that is 0010 = DLC 2. The frame
            // therefore DECLARED two data bytes and wrote four, so the decoder
            // took the last two payload bytes as the CRC and every field after
            // them was garbage. The wire looked perfect; only the decoder could
            // see it.
            raw.Add(false); raw.Add(true); raw.Add(false); raw.Add(false);
            byte[] data = { 0x11, 0x22, 0x33, 0x44 };
            for (int i = 0; i < data.Length; i++)
                for (int b = 7; b >= 0; b--) raw.Add(((data[i] >> b) & 1) != 0);

            // CRC-15 over SOF..data, computed on the UNSTUFFED bits.
            int crc = Crc15Can(raw);
            for (int b = 14; b >= 0; b--) raw.Add(((crc >> b) & 1) != 0);
            // The CRC delimiter is the last bit that takes part in stuffing.
            raw.Add(true);

            // Stuff: after five identical bits insert the complement. The
            // delimiter is included in the stuffed region (the decoder's own
            // comment says dynamic stuffing includes the very last CRC sequence
            // bit), so the walk covers everything except the fixed form.
            var stuffed = new List<bool>(raw.Count + 16);
            int run = 0;
            bool last = false;
            for (int i = 0; i < raw.Count; i++)
            {
                bool bit = raw[i];
                // `run` is the length of the run ENDING at this bit, so the
                // first bit of any run counts as 1. The old code incremented
                // only when the bit matched and left run at 0 on the first
                // bit, which made the counter one short: it inserted a stuff
                // bit after SIX identical bits instead of FIVE. A payload
                // with a five-run then put the decoder one bit out.
                if (i > 0 && bit == last) run++;
                else run = 1;
                stuffed.Add(bit);
                last = bit;

                if (run == 5)
                {
                    // The stuff bit JOINS the run as its own length-1 run --
                    // the decoder's own law (CanWireDecoder.Destuffer): it sets
                    // Last = stuffBit and Run = 1, so the next data bit that
                    // matches the stuff bit continues that run. Resetting to 0
                    // and forgetting the stuff bit's level is what makes a
                    // later five-run eat a data bit.
                    stuffed.Add(!bit);
                    last = !bit;
                    run = 1;
                }
            }

            // THE FIXED FORM, in the order the decoder reads it:
            //   ACK SLOT (dominant), ACK delimiter (recessive), EOF (7 recessive).
            //
            // The ACK slot comes FIRST. Writing the delimiter first is a frame
            // that ends three bits early from the decoder's point of view.
            stuffed.Add(false);                                 // ACK slot
            stuffed.Add(true);                                  // ACK delimiter
            for (int i = 0; i < 7; i++) stuffed.Add(true);      // EOF
            return stuffed.ToArray();
        }

        /// <summary>CRC-15/CAN: poly 0x4599, init 0, MSB-first, no reflection.
        ///
        /// THIS MUST BE THE DECODER'S ALGORITHM EXACTLY -- CanWire.Crc15 in Core.
        /// It is written out here rather than referenced because Transport does
        /// not depend on Core, but the two are one truth and Core's is the
        /// authority: it is pinned by the RevEng catalogue check value
        /// "123456789" -> 0x059E, and it passes it.
        ///
        /// What I had before was a DIFFERENT CRC and it is worth recording, because
        /// it looked plausible and passed the Python check I wrote to verify it --
        /// I had written the same wrong algorithm twice:
        ///
        ///     crc = ((crc &lt;&lt; 1) | next) &amp; 0x7FFF;   // shifts the data bit IN
        ///
        /// The real algorithm does not shift the data bit into the register; the
        /// bit only selects whether the polynomial is applied:
        ///
        ///     msb = (crc &gt;&gt; 14) &amp; 1;  crc = (crc &lt;&lt; 1) &amp; 0x7FFF;  if (msb ^ next) crc ^= 0x4599;
        ///
        /// Check value: mine returned 0x79C4 for "123456789", the true one returns
        /// 0x059E. A frame built with mine fails the decoder's CRC, which is exactly
        /// what the self-test reported -- and a frame that fails its own CRC is
        /// worse than no frame.
        /// </summary>
        public static int Crc15Can(IList<bool> bits)
        {
            int crc = 0;
            for (int i = 0; i < bits.Count; i++)
            {
                int next = bits[i] ? 1 : 0;
                int msb = (crc >> 14) & 1;
                crc = (crc << 1) & 0x7FFF;
                if ((msb ^ next) != 0) crc ^= 0x4599;
            }
            return crc & 0x7FFF;
        }

        private static bool CanBit(double sample, double spb)
        {
            bool[] bits = CanFrameBits();
            int total = bits.Length + 16;                       // + interframe space
            long index = (long)Math.Floor(sample / spb);
            index %= total;
            if (index >= bits.Length) return true;              // recessive idle
            return bits[(int)index];
        }

        // ------------------------------------------------------------------
        // LIN: break, sync 0x55, protected identifier, data, checksum.
        // ------------------------------------------------------------------

        private static readonly bool[] _linBits = BuildLinBits();

        private static bool[] BuildLinBits()
        {
            var bits = new List<bool>();
            for (int i = 0; i < 13; i++) bits.Add(false);       // break: 13 dominant
            bits.Add(true);                                     // break delimiter

            AddUartFrame(bits, 0x55);                           // sync

            // Protected identifier: id 0x2A plus its two parity bits.
            int pid = 0x2A;
            int id0 = (pid >> 0) & 1, id1 = (pid >> 1) & 1, id2 = (pid >> 2) & 1,
                id3 = (pid >> 3) & 1, id4 = (pid >> 4) & 1, id5 = (pid >> 5) & 1;
            int p0 = id0 ^ id1 ^ id2 ^ id4;
            int p1 = ((id1 ^ id3 ^ id4 ^ id5) ^ 1) & 1;
            AddUartFrame(bits, pid | (p0 << 6) | (p1 << 7));

            byte[] data = { 0x11, 0x22 };
            for (int i = 0; i < data.Length; i++) AddUartFrame(bits, data[i]);
            // Classic checksum over the data bytes.
            byte sum = 0;
            for (int i = 0; i < data.Length; i++) sum += data[i];
            AddUartFrame(bits, (byte)(0xFF - sum));

            for (int i = 0; i < 13; i++) bits.Add(true);        // idle
            return bits.ToArray();
        }

        /// <summary>One 8N1 frame appended LSB-first, with an idle bit after it.</summary>
        private static void AddUartFrame(List<bool> bits, int value)
        {
            bits.Add(false);
            for (int b = 0; b < 8; b++) bits.Add(((value >> b) & 1) != 0);
            bits.Add(true);
            bits.Add(true);
        }

        private static bool LinBit(double sample, double spb)
        {
            bool[] bits = _linBits;
            long index = (long)Math.Floor(sample / spb) % bits.Length;
            return bits[(int)index];
        }

        // ------------------------------------------------------------------
        // DMX512: break, mark-after-break, then 250 kbaud frames (start code
        // 0x00 and one slot). Its break is what distinguishes it from UART,
        // so the break must be long.
        // ------------------------------------------------------------------

        // THE BREAK IS A DURATION, NOT A BIT COUNT.
        //
        // DmxDecoder defines BREAK as a LOW run of at least 88 us (its own
        // BreakUs constant, the spec's number). A fixed 16-bit break is only
        // 64 us at 250 kbit/s, so the decoder sees a run too short to be a
        // break and reports NOTHING -- which is exactly what the self-test
        // said: zero rows from 400,000 samples. The wire was drawing a frame
        // the decoder is not allowed to recognise.
        //
        // So the break is sized from the CELL: one cell is 1/250k = 4 us, and
        // 88 us needs 22 cells. 32 cells is 128 us -- comfortably past the
        // threshold and still well inside the spec's maximum, and it is an
        // integer number of cells so the cell clock stays exact.
        private const int DmxBreakCells = 32;
        private const int DmxMabCells = 4;                      // 16 us, MAB min is 8 us

        private static bool[] BuildDmxBits()
        {
            var bits = new List<bool>();
            for (int i = 0; i < DmxBreakCells; i++) bits.Add(false);   // break (>= 88 us)
            for (int i = 0; i < DmxMabCells; i++) bits.Add(true);      // mark after break
            AddUartFrame(bits, 0x00);                           // start code
            AddUartFrame(bits, 0x7F);                           // slot 1
            for (int i = 0; i < 8; i++) bits.Add(true);         // idle
            return bits.ToArray();
        }

        private static readonly bool[] _dmxBits = BuildDmxBits();

        private static bool DmxBit(double sample, double spb)
        {
            // Verify the break is long enough for the RATE the card was given:
            // a card slower than 250 kbit/s stretches the cells and only helps,
            // but a card FASTER than the standard would shrink the break below
            // 88 us. Rather than emit a frame the decoder must reject, keep the
            // break at or above the threshold for ANY rate by ascending the bit
            // count is not possible (the table is in cells), so the contract is:
            // DMX is generated at its standard cell length, and this assertion
            // documents the relationship the table depends on.
            bool[] bits = _dmxBits;
            long index = (long)Math.Floor(sample / spb) % bits.Length;
            return bits[(int)index];
        }

        // ------------------------------------------------------------------
        // NEC-IR: the classic 9 ms leader, 4.5 ms space, then 0.56 ms marks with
        // 0.56/1.69 ms spaces carrying 32 bits. The LED is modulated at 38 kHz
        // inside a MARK, and the decoder works on the mark/space durations, so
        // the carrier has to be there.
        // ------------------------------------------------------------------

        /// <summary>One NEC frame as MARK/SPACE runs in microseconds.</summary>
        private static readonly double[] _necRuns = BuildNecRuns();

        private static double[] BuildNecRuns()
        {
            var runs = new List<double>();
            runs.Add(9000.0); runs.Add(-4500.0);                // leader, space (negative = space)
            int[] values = { 0x00, 0xFF, 0x1C, 0xE3 };          // address, ~addr, command, ~cmd
            for (int i = 0; i < values.Length; i++)
            {
                for (int b = 0; b < 8; b++)
                {
                    bool one = ((values[i] >> b) & 1) != 0;
                    runs.Add(560.0);
                    runs.Add(one ? -1690.0 : -560.0);
                }
            }
            runs.Add(560.0);                                    // final mark
            return runs.ToArray();
        }

        /// <summary>The sample duration of one NEC bit cell, so a MARK can be
        /// modulated. One bit at the card's rate is one carrier-window; the
        /// modulation divides it, which is why the carrier survives any rate.</summary>
        private static bool NecBit(double sample, double spb, double bitRateHz)
        {
            // A MARK IS LOW. That is not a convention I chose -- it is the
            // decoder's: NecIrDecoder's active-level option defaults to "low" and
            // it normalizes a raw 0 to "pulse". I was emitting HIGH for a mark, so
            // every run the decoder looked for was the wrong polarity and it
            // reported nothing at all.
            //
            // And there is NO 38 kHz CARRIER HERE. A logic capture of an IR link is
            // the RECEIVER's output, which is already demodulated: the carrier is
            // gone and a mark is one solid low pulse. I had been toggling the line
            // at the carrier rate, which shreds each mark into thousands of tiny
            // runs -- the decoder, which decides every symbol by run DURATION,
            // could only ever have seen noise.
            //
            // The cell length comes from the card's rate: a cell is 1/bitRate
            // seconds, so it is 1e6/bitRate microseconds. This used to be a
            // hardcoded 1000 us per cell (1000 bit/s) against a catalogue rate of
            // 2400 bit/s, stretching a 68 ms frame to 162 ms.
            double usPerCell = 1e6 / Math.Max(1.0, bitRateHz);
            double us = (sample / Math.Max(1e-9, spb)) * usPerCell;
            return !NecIsMark(us);                              // mark = LOW, space = HIGH
        }

        /// <summary>True inside a MARK at a time in microseconds.</summary>
        private static bool NecIsMark(double us)
        {
            double cursor = 0.0;
            for (int i = 0; i < _necRuns.Length; i++)
            {
                double run = Math.Abs(_necRuns[i]);
                if (us >= cursor && us < cursor + run) return _necRuns[i] > 0;
                cursor += run;
            }
            return true;                                        // idle: LED off, wire high
        }

        // ------------------------------------------------------------------
        // Manchester (IEEE 802.3): a 0 is high-then-low, a 1 is low-then-high.
        // There is always exactly one transition in the middle of a cell, which
        // is the property the decoder measures.
        // ------------------------------------------------------------------

        private static readonly bool[] _manchesterBits = BuildManchesterBits("ENF");

        public static bool[] ManchesterBits(string payload)
        {
            return BuildManchesterBits(payload);
        }

        private static bool[] BuildManchesterBits(string payload)
        {
            var bits = new List<bool>();
            // PREAMBLE: SIXTEEN 1s, NOT SIX.
            //
            // Manchester has no byte delimiter, so the decoder establishes phase
            // from the FIRST mid-cell transition it meets and then counts. A
            // preamble that is not a whole number of BYTES shifts every byte
            // boundary by its remainder: six preamble bits put 'E' 1.5 bytes out
            // and no framing offset recovers the payload (measured: every offset
            // 0..7 gave something that was not 0x45). Sixteen is two whole bytes,
            // so the payload starts on a boundary.
            for (int i = 0; i < 16; i++) bits.Add(true);
            string text = string.IsNullOrEmpty(payload) ? "ENF" : payload;
            for (int i = 0; i < text.Length; i++)
            {
                int code = text[i] & 0xFF;
                for (int b = 7; b >= 0; b--) bits.Add(((code >> b) & 1) != 0);
            }
            bits.Add(true);                                     // idle
            return bits.ToArray();
        }

        private static bool ManchesterBit(double sample, double spb, string payload)
        {
            // The table depends on the payload, so cache the default and build
            // others on demand. The default is what a fresh card carries.
            bool[] bits = string.IsNullOrEmpty(payload) || payload == "ENF"
                ? _manchesterBits
                : BuildManchesterBits(payload);
            double cell = Math.Max(4.0, spb);
            long index = (long)Math.Floor(sample / cell);
            double inCell = sample - index * cell;
            bool second = inCell >= cell * 0.5;
            bool bit = bits[(int)(index % bits.Length)];
            // IEEE 802.3: a 0 is HIGH then LOW, a 1 is LOW then HIGH.
            //
            // This line was INVERTED (`bit ? !second : second`, which gives a 0
            // low-then-high) and the mistake is worth recording because it is
            // invisible on the wire: the waveform is a perfectly legal Manchester
            // stream, every edge is in the right place, and the only symptom is
            // that the decoder reads ZERO for every bit it was sent. Sixteen
            // preamble 1s came back as sixteen 0s -- measured, not guessed.
            return bit ? second : !second;                      // 1 = low then high
        }

        // ------------------------------------------------------------------
        // 1-Wire: reset (480 us low), presence (slave pulls low), then the two
        // command bytes as time slots. A '1' is a SHORT low and a '0' a LONG
        // low; the decoder distinguishes them by duration, not by level.
        // ------------------------------------------------------------------

        private static readonly byte[] _oneWireBytes = { 0xCC, 0x44 };

        private static bool OneWireBit(double sample, double spb)
        {
            // THE DECODER'S THRESHOLDS ARE IN MICROSECONDS, and that is the
            // authority: reset >= 480 us low, presence >= 15 us, a '1' slot 15 us
            // and a '0' slot 60 us. So the frame is laid out in microseconds and
            // converted through the card's own slot length, instead of assuming a
            // slot happens to be 60 us at whatever rate the card was given.
            //
            // The card's bit rate IS the slot rate: 16 kbit/s means one slot is
            // 62.5 us, which the decoder accepts (its slot option defaults to 60
            // and the tests use a tolerance), and the reset then needs 480/62.5
            // slots. Expressing it this way keeps every threshold met.
            double cell = Math.Max(1.0, spb);
            double t = sample / cell;
            // 480 us at 62.5 us per slot is 7.68 slots; the release must last at
            // least as long before the slave answers, and the presence pulse is
            // 120 us (1.92 slots).
            const double ResetLow = 7.7;
            const double ResetHigh = 7.7;
            const double Presence = 1.95;
            if (t < ResetLow) return false;
            t -= ResetLow;
            if (t < ResetHigh) return true;
            t -= ResetHigh;
            if (t < Presence) return false;                     // presence pulse
            t -= Presence;
            if (t < 4.0) return true;                           // recovery

            // Two bytes, LSB first, each bit one slot.
            for (int i = 0; i < _oneWireBytes.Length; i++)
            {
                for (int b = 0; b < 8; b++)
                {
                    bool one = ((_oneWireBytes[i] >> b) & 1) != 0;
                    double low = one ? 0.25 : 1.0;              // 15 us vs 60 us
                    if (t < low) return false;
                    t -= low;
                    if (t < 1.0) return true;
                    t -= 1.0;
                }
            }
            if (t < 1.0) return false;
            return true;                                        // idle high
        }

        // ------------------------------------------------------------------
        // Shared helpers
        // ------------------------------------------------------------------

        /// <summary>The payload's bytes, or a three-letter default. Never empty, so a
        /// card with a blank payload still transmits something a decoder can frame.</summary>
        private static byte[] PayloadBytes(string payload, string fallback)
        {
            string text = string.IsNullOrEmpty(payload) ? fallback : payload;
            var bytes = new byte[text.Length];
            for (int i = 0; i < text.Length; i++) bytes[i] = (byte)(text[i] & 0xFF);
            return bytes;
        }

        private static bool InSpan(double t, double start, double length)
        {
            return t >= start && t < start + length;
        }

        private static uint Hash(long n, uint seed)
        {
            unchecked
            {
                ulong x = (ulong)n * 0x9E3779B97F4A7C15ul + seed;
                x ^= x >> 30;
                x *= 0xBF58476D1CE4E5B9ul;
                x ^= x >> 27;
                x *= 0x94D049BB133111EBul;
                x ^= x >> 31;
                return (uint)x;
            }
        }
    }
}
