// =====================================================================
// ENF OcsFFT — Core / Signals / ProtocolPatterns.cs
// ---------------------------------------------------------------------
// R196 (batch 6 of the scan harvest, gap B7): THE I2C/SPI PACKET
// BUILDERS — the scan's finding: IKALogic's signal builder generates
// protocol packets for the LA's generator; our PatternOut output UART
// frames (SerialPattern, R169) — the I2C/SPI builders close the loop.
// The builders emit lane words the SAME decoders the Logic Analyzer
// runs decode back: build → LogicCapture → I2cDecoder/SpiDecoder → the
// exact rows (the round trips are PINNED in the tests — the UART
// "FromText("ENF") → UartDecoder" pattern, now for the two-wire and
// the four-wire buses).
//
// THE LANE MAP (fixed, documented — the LA decode maps the same bits):
//   * I2C: bit 0 = SCL (lane D0), bit 1 = SDA (lane D1);
//   * SPI: bit 0 = SCLK (D0), bit 1 = MOSI (D1), bit 2 = CS (D2,
//     active low).
//
// THE WIRE PLANS (hand-counted, mirror-pinned):
//   * I2C: lead idle (spb) + START — SDA falls while SCL high (spb) +
//     per byte 9 clocks (8 data MSB-first + the ACK slot) each a LOW
//     phase then a HIGH phase (spb each — data is SET while the clock
//     is low and STABLE through the rising edge) + STOP setup + STOP
//     — SDA rises while SCL high (spb each) + trail idle (spb) =
//     spb·(18·(bytes+1) + 5) words. THE ADDRESS RIDES THE WIRE as its
//     own 9-clock byte (addressByte = 7-bit address << 1 | R/W). The
//     ACK slot is driven LOW — the builder models an ACKNOWLEDGING
//     slave (a builder that NACKs its own transfer would be a lie).
//   * SPI: lead idle with CS high (spb) + CS falls while the clock
//     idles (spb) + per bit two phases (spb each) + the clock back to
//     idle under CS (spb) + CS rises — deselect (spb) = spb·(16·bytes
//     + 4) words. The four modes: for CPHA=0 the data is placed in
//     the IDLE phase and sampled at the leading edge; for CPHA=1 it
//     is valid from the leading edge through the TRAILING edge that
//     samples it.
//
// THE BENCH RULE: spb >= 2 on both (our own decoders sample at the
// bit centre — an output the bench cannot re-acquire is not
// first-class; the SerialPattern rule).
//
// Refusals (ArgumentException, the messages exact — mirror P5):
//   "The I2C framing needs at least 2 samples per bit."
//   "The I2C framing needs the data bytes."
//   "The SPI framing needs at least 2 samples per bit."
//   "The SPI framing needs at least one data byte."
//   "The SPI mode bits must be 0 or 1."
// =====================================================================

using System;

namespace Enf.OcsFFT.Core.Signals
{
    /// <summary>The I2C packet builder — the two-wire wire plan on
    /// lanes D0 (SCL) and D1 (SDA).</summary>
    public static class I2cPattern
    {
        /// <summary>The SCL lane bit (D0).</summary>
        public const int SclBit = 0;
        /// <summary>The SDA lane bit (D1).</summary>
        public const int SdaBit = 1;

        /// <summary>Build the wire words: lead idle, START, the
        /// address byte (7-bit address + R/W, MSB-first) then every
        /// data byte with its ACK slot, STOP, trail idle.</summary>
        public static uint[] ToWords(byte addressByte, byte[] data,
            int samplesPerBit)
        {
            if (samplesPerBit < 2)
            {
                throw new ArgumentException(
                    "The I2C framing needs at least 2 samples per bit.");
            }
            if (data == null)
            {
                throw new ArgumentException(
                    "The I2C framing needs the data bytes.");
            }
            var words = new System.Collections.Generic.List<uint>();
            EmitIdle(words, samplesPerBit);
            Emit(words, true, false, samplesPerBit);   // START
            EmitBits(words, addressByte, samplesPerBit);
            for (int i = 0; i < data.Length; i++)
            {
                EmitBits(words, data[i], samplesPerBit);
            }
            Emit(words, true, false, samplesPerBit);   // STOP setup
            Emit(words, true, true, samplesPerBit);    // STOP
            EmitIdle(words, samplesPerBit);
            return words.ToArray();
        }

        private static void EmitBits(
            System.Collections.Generic.List<uint> words, byte value,
            int spb)
        {
            for (int b = 7; b >= 0; b--)               // MSB first
            {
                bool bit = (value >> b & 1) == 1;
                Emit(words, false, bit, spb);          // clock LOW: set
                Emit(words, true, bit, spb);           // clock HIGH: stable
            }
            Emit(words, false, false, spb);            // the ACK slot,
            Emit(words, true, false, spb);             // driven LOW
        }

        private static void EmitIdle(
            System.Collections.Generic.List<uint> words, int spb)
        {
            Emit(words, true, true, spb);
        }

        private static void Emit(
            System.Collections.Generic.List<uint> words, bool scl,
            bool sda, int count)
        {
            uint word = (uint)((scl ? 1 : 0) << SclBit)
                | (uint)((sda ? 1 : 0) << SdaBit);
            for (int i = 0; i < count; i++)
            {
                words.Add(word);
            }
        }
    }

    /// <summary>The SPI packet builder — the four-wire wire plan on
    /// lanes D0 (SCLK), D1 (MOSI) and D2 (CS, active low).</summary>
    public static class SpiPattern
    {
        /// <summary>The SCLK lane bit (D0).</summary>
        public const int SclkBit = 0;
        /// <summary>The MOSI lane bit (D1).</summary>
        public const int MosiBit = 1;
        /// <summary>The CS lane bit (D2, active low).</summary>
        public const int CsBit = 2;

        /// <summary>Build the wire words for the given mode
        /// (CPOL/CPHA 0..3), the bytes MSB-first, CS framing the
        /// whole transfer.</summary>
        public static uint[] ToWords(byte[] data, int samplesPerBit,
            int cpol, int cpha)
        {
            if (samplesPerBit < 2)
            {
                throw new ArgumentException(
                    "The SPI framing needs at least 2 samples per bit.");
            }
            if (data == null || data.Length == 0)
            {
                throw new ArgumentException(
                    "The SPI framing needs at least one data byte.");
            }
            if ((cpol != 0 && cpol != 1) || (cpha != 0 && cpha != 1))
            {
                throw new ArgumentException(
                    "The SPI mode bits must be 0 or 1.");
            }
            bool idle = cpol == 1;
            bool active = !idle;
            var words = new System.Collections.Generic.List<uint>();
            Emit(words, idle, false, true, samplesPerBit);   // idle lead
            Emit(words, idle, false, false, samplesPerBit);  // CS falls
            for (int i = 0; i < data.Length; i++)
            {
                for (int b = 7; b >= 0; b--)                 // MSB first
                {
                    bool bit = (data[i] >> b & 1) == 1;
                    if (cpha == 0)
                    {
                        // data set in the IDLE phase, sampled at the
                        // leading edge
                        Emit(words, idle, bit, false, samplesPerBit);
                        Emit(words, active, bit, false, samplesPerBit);
                    }
                    else
                    {
                        // valid from the leading edge through the
                        // trailing edge that samples it
                        Emit(words, active, bit, false, samplesPerBit);
                        Emit(words, idle, bit, false, samplesPerBit);
                    }
                }
            }
            Emit(words, idle, false, false, samplesPerBit);  // clock to idle
            Emit(words, idle, false, true, samplesPerBit);   // CS rises
            return words.ToArray();
        }

        private static void Emit(
            System.Collections.Generic.List<uint> words, bool sclk,
            bool mosi, bool cs, int count)
        {
            uint word = (uint)((sclk ? 1 : 0) << SclkBit)
                | (uint)((mosi ? 1 : 0) << MosiBit)
                | (uint)((cs ? 1 : 0) << CsBit);
            for (int i = 0; i < count; i++)
            {
                words.Add(word);
            }
        }
    }
}
