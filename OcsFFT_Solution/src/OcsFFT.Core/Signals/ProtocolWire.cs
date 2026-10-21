// =====================================================================
// ENF OcsFFT — Core / Signals / ProtocolWire.cs
// ---------------------------------------------------------------------------
// R154 (his order: «پروتکل‌های دیگه رو پیاده‌سازی بکن، ولی تستشون رو بذاریم
// تا بخش لاجیک آماده بشه»).
//
// WHAT THIS IS: the bridge from the existing LANE-WORD builders
// (ProtocolPatterns: I2C on D0/D1, SPI on D0/D1/D2) to the REAL PINS of
// the Digital Output instrument — one PWM channel per wire, each playing
// a duty table on the timer's DMA pattern engine (zero CPU).
//
// THE LAW THAT MAKES IT POSSIBLE: every pin of a protocol must share ONE
// timer, because the frequency (PSC/ARR) is per timer and a protocol's
// bit clock is ONE rate. `ProtocolFit` refuses otherwise, and the panel
// says which pins to pick instead of producing a bus that only works in
// the preview.
//
// HONEST LIMITS (stated here, not discovered on the bench):
//   * I2C is a BIDIRECTIONAL two-wire bus: SDA is driven by the slave
//     during the ACK bit. A push-pull PWM pin cannot release the line,
//     so this generator produces the MASTER'S frame with the ACK slot
//     driven LOW (the same model the lane builder uses) — a real slave
//     may fight it. A correct I2C master needs tri-state (open-drain):
//     that is the next output-stage phase. The frame is exact; the
//     electrical layer is not.
//   * SPI is unidirectional here (no MISO read-back) — a generator can
//     only push; reading needs a capture channel.
//   * I2S is unidirectional too, and the number of BCLK edges in one
//     table is bounded by ENF_PAT_MAX_POINTS (4096): at 32 bits x 2
//     channels x 2 edges that is ~32 samples per table — enough to prove
//     the format, not to stream audio.
// =====================================================================

using System;
using System.Collections.Generic;

namespace Enf.OcsFFT.Core.Signals
{
    /// <summary>The three wire protocols the pattern engine can carry.</summary>
    public enum ProtocolBus
    {
        I2C,
        SPI,
        I2S
    }

    /// <summary>A protocol rendered onto board pins.</summary>
    public sealed class ProtocolPlan
    {
        public ProtocolBus Bus;
        /// <summary>The role names in pin order: "SCL","SDA" / "SCLK",
        /// "MOSI","CS" / "BCLK","WS","SD".</summary>
        public string[] Roles = new string[0];
        /// <summary>The output indices chosen for those roles.</summary>
        public int[] Outputs = new int[0];
        /// <summary>The lane-word stream (bit k = lane k).</summary>
        public uint[] Words = new uint[0];
        /// <summary>Samples (PWM periods) per bit.</summary>
        public int SamplesPerBit = 4;
        /// <summary>The carrier the table must run at (bit rate x spb).</summary>
        public double CarrierHz;

        public int Points { get { return Words.Length; } }
        public double BitRateHz
        {
            get { return SamplesPerBit > 0 ? CarrierHz / SamplesPerBit : 0.0; }
        }

        /// <summary>The duty table for one role (0/1 per carrier period).</summary>
        public double[] DutiesFor(int roleIndex)
        {
            if (roleIndex < 0 || roleIndex >= Roles.Length)
            {
                throw new ArgumentOutOfRangeException("roleIndex");
            }
            var duties = new double[Words.Length];
            for (int i = 0; i < Words.Length; i++)
            {
                duties[i] = ((Words[i] >> roleIndex) & 1u) == 1u ? 1.0 : 0.0;
            }
            return duties;
        }
    }

    /// <summary>The I2S builder (3-wire: BCLK, WS, SD), the standard
    /// Philips format: WS low = left slot, data MSB-first, one BCLK delay
    /// after a WS edge (the "1-bit" offset).</summary>
    public static class I2sPattern
    {
        public const int BclkBit = 0;
        public const int WsBit = 1;
        public const int SdBit = 2;

        /// <summary>Build the wire words: `channels` samples (left then
        /// right), `bits` per sample, `samplesPerBit` periods per BCLK
        /// half-cycle. The frame ends with WS's falling edge (the next
        /// left slot's start).</summary>
        public static uint[] ToWords(int[] samples, int bits, int samplesPerBit)
        {
            if (samplesPerBit < 2)
            {
                throw new ArgumentException(
                    "The I2S framing needs at least 2 samples per bit.");
            }
            if (samples == null || samples.Length == 0)
            {
                throw new ArgumentException("The I2S framing needs at least one sample.");
            }
            if (bits < 8 || bits > 32)
            {
                throw new ArgumentException("The I2S word length must be 8..32 bits.");
            }
            var words = new List<uint>();
            // one idle period with BCLK low, WS low (the left slot is next)
            Emit(words, false, false, 0, 1);
            for (int s = 0; s < samples.Length; s++)
            {
                bool left = (s % 2) == 0;
                int value = samples[s];
                // WS changes one BCLK before the first data bit (I2S's
                // one-bit delay), then the MSB-first bits follow.
                Emit(words, false, left, 0, 1);
                for (int b = bits - 1; b >= 0; b--)
                {
                    int bit = (value >> b) & 1;
                    Emit(words, false, left, bit, samplesPerBit);   // BCLK low: data set
                    Emit(words, true, left, bit, samplesPerBit);    // BCLK high: sampled
                }
            }
            Emit(words, false, true, 1, 1);   // park: BCLK low, WS high, line idle high
            return words.ToArray();
        }

        private static void Emit(List<uint> words, bool bclk, bool ws, int sd, int count)
        {
            uint word = (uint)((bclk ? 1 : 0) << BclkBit)
                | (uint)((ws ? 1 : 0) << WsBit)
                | (uint)((sd != 0 ? 1 : 0) << SdBit);
            for (int i = 0; i < count; i++) words.Add(word);
        }
    }

    /// <summary>The planner/validator for a protocol on real pins.</summary>
    public static class ProtocolWire
    {
        /// <summary>The pattern table's hard ceiling (the firmware's).</summary>
        public const int MaxPoints = 4096;

        public static string[] RolesFor(ProtocolBus bus)
        {
            switch (bus)
            {
                case ProtocolBus.I2C: return new[] { "SCL", "SDA" };
                case ProtocolBus.SPI: return new[] { "SCLK", "MOSI", "CS" };
                default: return new[] { "BCLK", "WS", "SD" };
            }
        }

        /// <summary>Render the protocol's frames onto the chosen outputs.
        /// `outputTimers` are the timers of those outputs (the caller
        /// passes them from the board's descriptor).</summary>
        public static ProtocolPlan Build(ProtocolBus bus, int[] outputs, int[] outputTimers,
            byte[] payload, int samplesPerBit, int cpol, int cpha, int bits, double bitRateHz)
        {
            if (outputs == null || outputTimers == null
                || outputs.Length != RolesFor(bus).Length
                || outputTimers.Length != outputs.Length)
            {
                throw new ArgumentException(
                    "This bus needs exactly " + RolesFor(bus).Length
                    + " outputs (and their timers).");
            }
            for (int i = 1; i < outputTimers.Length; i++)
            {
                if (outputTimers[i] != outputTimers[0])
                {
                    throw new ArgumentException(
                        "Every wire of the bus must sit on ONE timer — the frequency "
                        + "(PSC/ARR) is per timer, and a bus has one bit clock. "
                        + "These outputs are on TIM" + outputTimers[0] + " and TIM"
                        + outputTimers[i] + ".");
                }
            }
            var plan = new ProtocolPlan
            {
                Bus = bus,
                Roles = RolesFor(bus),
                Outputs = (int[])outputs.Clone(),
                SamplesPerBit = samplesPerBit,
                CarrierHz = bitRateHz * samplesPerBit
            };
            NumericGuard.PositiveFinite(plan.CarrierHz, "bitRateHz",
                "The bit rate must be positive.");

            switch (bus)
            {
                case ProtocolBus.I2C:
                {
                    if (payload == null || payload.Length < 2)
                    {
                        throw new ArgumentException(
                            "An I2C frame needs the address byte AND at least one data byte.");
                    }
                    var data = new byte[payload.Length - 1];
                    Array.Copy(payload, 1, data, 0, data.Length);
                    plan.Words = I2cPattern.ToWords(payload[0], data, samplesPerBit);
                    break;
                }
                case ProtocolBus.SPI:
                    plan.Words = SpiPattern.ToWords(payload, samplesPerBit, cpol, cpha);
                    break;
                default:
                {
                    if (payload == null || payload.Length == 0)
                    {
                        throw new ArgumentException("An I2S frame needs at least one sample.");
                    }
                    var samples = new int[payload.Length / 2 * 2];
                    for (int i = 0; i < samples.Length; i++)
                    {
                        samples[i] = payload[i];
                    }
                    plan.Words = I2sPattern.ToWords(samples, bits, samplesPerBit);
                    break;
                }
            }
            if (plan.Words.Length > MaxPoints)
            {
                double maxBits = MaxPoints / (double)samplesPerBit;
                throw new ArgumentException(
                    "This frame needs " + plan.Words.Length + " table points; the pattern "
                    + "engine holds " + MaxPoints + " (" + maxBits.ToString("0")
                    + " bit-times at " + samplesPerBit + " samples per bit). "
                    + "Shorten the payload or lower the samples per bit.");
            }
            return plan;
        }

        /// <summary>How many payload bytes fit at this framing — the honest
        /// answer the panel shows before the operator types a wall of text.</summary>
        public static int MaxPayloadBytes(ProtocolBus bus, int samplesPerBit, int bits)
        {
            int pointsPerUnit;
            switch (bus)
            {
                case ProtocolBus.I2C: pointsPerUnit = 18 * samplesPerBit; break;   // per byte
                case ProtocolBus.SPI: pointsPerUnit = 16 * samplesPerBit; break;   // per byte
                default: pointsPerUnit = bits * 2 * samplesPerBit; break;          // per sample
            }
            if (pointsPerUnit <= 0) return 0;
            int units = MaxPoints / pointsPerUnit;
            return bus == ProtocolBus.I2S ? units * 2 : units;   // I2S units are samples
        }
    }
}
