// =====================================================================
// ENF OcsFFT — Transport / SimulatedProtocolCatalog.cs
// ---------------------------------------------------------------------------
// R292 (HIS ORDER): «خود انکودرهایی که اینجا هستن برای دیجیتال لاین باید معادل
// همون چیزایی باشن که توی لاجیک آنالایزر میتونیم داشته باشیم ... من میخوام همه
// رو تست کنم، هر چیزی که ساپورت میشه رو میخوام اونجا تولید کنیم، بعد اونجا
// تستش کنیم.»
//
// THE BENCH MUST BE ABLE TO PRODUCE EVERYTHING THE ANALYZER CAN DECODE.
//
// That is a stronger requirement than "the four famous protocols work", and it
// has a structural consequence: the list cannot live in the UI. If the panel
// owned the list, the analyzer's decoder catalogue and the generator's
// catalogue would drift apart the first time somebody added a decoder, and the
// drift would look like "that protocol just does not decode" rather than like
// a missing feature. So the catalogue lives HERE, in Transport, and the panel
// RENDERS it.
//
// WHAT IS AND IS NOT GENERATED, stated once so no card overclaims:
//
//   GENERATED COMPLETELY — the wire is fully synthesised and the decoder reads
//   a real frame off it:
//       UART, Modbus RTU (UART framing + CRC), Modbus ASCII (UART + LRC),
//       SPI, I2C, SMBus (I2C electrically), CAN, LIN, DMX512, PS/2, NEC-IR,
//       Manchester, 1-Wire, I2S, JTAG.
//
//   NOT GENERATED, and the panel says so instead of drawing a fake:
//       Activity — it is not a protocol, it is "how often do these lanes
//       move". Any traffic satisfies it, so a generator would be a tautology.
//       CAN FD — its CRC differs from CAN 2.0 (stuff-bit counting over 17/21
//       bit CRCs) and emitting the classic CRC under the FD name would
//       produce a capture the FD decoder refuses. A named refusal is honest;
//       a CRC it rejects is worse than nothing.
//       Parallel bus — the decoder keys off a clock and a data line it reads
//       as a bus word; the board ships eight lanes and reserving three for a
//       bus that carries a single value is a worse use of them than the
//       protocol engines. Available in the analyzer, not generated here.
//
// The catalog is pure data plus a couple of pure functions. It has no WPF
// reference and no board state, so the self-test can walk it without a window.
// =====================================================================

using System;
using System.Collections.Generic;
using System.Globalization;

namespace Enf.OcsFFT.Transport
{
    /// <summary>What the bench can do with one decoder: generate its wire,
    /// generate it with a caveat, or say by name why it cannot.</summary>
    public enum SimulatedProtocolSupport
    {
        /// <summary>The wire is fully synthesised; a decoder reads a real frame.</summary>
        Generated = 0,
        /// <summary>Not a protocol to generate (Activity) or deliberately out.</summary>
        NotGenerated = 1
    }

    /// <summary>
    /// One protocol the bench knows about. Everything the UI needs to draw a
    /// card and everything the analyzer needs to map pins is here, so there is
    /// one description and not two.
    /// </summary>
    public sealed class SimulatedProtocolInfo
    {
        /// <summary>The generator's identity. Also the wire encoder's switch key.</summary>
        public SimulatedLaneRole Role;

        /// <summary>The decoder's own Name, VERBATIM from Core (e.g. "Modbus RTU").
        /// Kept as a field rather than inferred from the enum so a test can assert
        /// the two catalogues agree by name and not by order.</summary>
        public string DecoderName;

        /// <summary>Short identity for a chip on the canvas ("UART", "I2C").</summary>
        public string ShortName;

        /// <summary>What the operator will see decoded, in their words.</summary>
        public string Carries;

        /// <summary>Lanes this role occupies, in bus order (the decoder's pin
        /// roles are given in the same order in <see cref="PinRoles"/>).</summary>
        public int LanesNeeded;

        /// <summary>The decoder pin role for each of those lanes, in lane order.
        /// The analyzer's pin map is BY ROLE, so this is the mapping a test can
        /// assert against Decoder.Pins.</summary>
        public string[] PinRoles;

        /// <summary>What each of those lanes is called on a schematic
        /// ("SCLK", "MOSI"...), for the lane labels.</summary>
        public string[] LaneNames;

        /// <summary>Sample-rate multiples of the bit rate below which this
        /// protocol cannot be resolved. 4 is the ordinary UART/SPI floor; I2C
        /// needs more because SCL runs at a quarter of the wire rate; CAN's
        /// stuff bits mean the effective bit time can stretch.</summary>
        public double MinimumSamplesPerBit;

        /// <summary>The bit rate the card starts at, in bit/s.</summary>
        public double DefaultBitRateHz;

        /// <summary>Transport-level support (generated or not).</summary>
        public SimulatedProtocolSupport Support;

        /// <summary>Why it is not generated, or the caveat when it is. Empty
        /// for a plain generated protocol.</summary>
        public string Note;

        /// <summary>True when this entry can be placed on the bench.</summary>
        public bool CanGenerate { get { return Support == SimulatedProtocolSupport.Generated; } }
    }

    /// <summary>
    /// The one catalogue. Ordered by how often a bench actually needs it, not
    /// alphabetically: the first four are the ones an embedded bring-up uses,
    /// and a list sorted by name would put "1-Wire" ahead of "UART".
    /// </summary>
    public static class SimulatedProtocolCatalog
    {
        private static readonly SimulatedProtocolInfo[] All =
        {
            new SimulatedProtocolInfo
            {
                Role = SimulatedLaneRole.Uart, DecoderName = "UART", ShortName = "UART",
                Carries = "8N1 frames carrying a text payload, LSB first, one idle bit between frames",
                LanesNeeded = 1, PinRoles = new[] { "rx" }, LaneNames = new[] { "TX" },
                MinimumSamplesPerBit = 4.0, DefaultBitRateHz = 115200.0,
                Support = SimulatedProtocolSupport.Generated, Note = ""
            },
            new SimulatedProtocolInfo
            {
                Role = SimulatedLaneRole.Spi, DecoderName = "SPI", ShortName = "SPI",
                Carries = "CPOL=0 CPHA=0, MSB first, 8-bit words, CS framed per word",
                LanesNeeded = 3, PinRoles = new[] { "sclk", "mosi", "cs" },
                LaneNames = new[] { "SCLK", "MOSI", "CS" },
                // 250 kbit/s rather than 1 Mbit/s: at 4 samples per bit the floor is
                // 1 MS/s, so this default decodes on the SMALLEST bench the simulator
                // offers (2 MS/s) with 8x margin. A default that only works on the
                // fastest bench would make the first thing an operator sees an
                // under-sampling warning.
                MinimumSamplesPerBit = 4.0, DefaultBitRateHz = 250000.0,
                Support = SimulatedProtocolSupport.Generated, Note = ""
            },
            new SimulatedProtocolInfo
            {
                Role = SimulatedLaneRole.I2c, DecoderName = "I2C", ShortName = "I2C",
                Carries = "START, 0x50 write address, data byte, ACK, STOP at 100 kHz SCL",
                LanesNeeded = 2, PinRoles = new[] { "scl", "sda" }, LaneNames = new[] { "SCL", "SDA" },
                MinimumSamplesPerBit = 16.0, DefaultBitRateHz = 100000.0,
                Support = SimulatedProtocolSupport.Generated, Note = ""
            },
            new SimulatedProtocolInfo
            {
                Role = SimulatedLaneRole.Can, DecoderName = "CAN", ShortName = "CAN",
                Carries = "standard 11-bit ID frame with stuff bits, CRC and 4-bit DLC payload",
                LanesNeeded = 1, PinRoles = new[] { "rx" }, LaneNames = new[] { "CANH" },
                MinimumSamplesPerBit = 8.0, DefaultBitRateHz = 500000.0,
                Support = SimulatedProtocolSupport.Generated, Note = ""
            },
            new SimulatedProtocolInfo
            {
                Role = SimulatedLaneRole.ModbusRtu, DecoderName = "Modbus RTU", ShortName = "MB-RTU",
                Carries = "slave 0x11, function 0x03, four register bytes, CRC-16/MODBUS",
                LanesNeeded = 1, PinRoles = new[] { "rx" }, LaneNames = new[] { "TX" },
                MinimumSamplesPerBit = 6.0, DefaultBitRateHz = 19200.0,
                Support = SimulatedProtocolSupport.Generated, Note = ""
            },
            new SimulatedProtocolInfo
            {
                Role = SimulatedLaneRole.ModbusAscii, DecoderName = "Modbus ASCII", ShortName = "MB-ASC",
                Carries = "colon-framed hex ASCII with an LRC and CR LF",
                LanesNeeded = 1, PinRoles = new[] { "rx" }, LaneNames = new[] { "TX" },
                MinimumSamplesPerBit = 6.0, DefaultBitRateHz = 9600.0,
                Support = SimulatedProtocolSupport.Generated, Note = ""
            },
            new SimulatedProtocolInfo
            {
                Role = SimulatedLaneRole.Smbus, DecoderName = "SMBus", ShortName = "SMBus",
                Carries = "the I2C electrical shape with SMBus timing and a PEC-style byte",
                LanesNeeded = 2, PinRoles = new[] { "scl", "sda" }, LaneNames = new[] { "SCL", "SDA" },
                MinimumSamplesPerBit = 16.0, DefaultBitRateHz = 100000.0,
                Support = SimulatedProtocolSupport.Generated, Note = ""
            },
            new SimulatedProtocolInfo
            {
                Role = SimulatedLaneRole.Lin, DecoderName = "LIN", ShortName = "LIN",
                Carries = "break, sync 0x55, a protected identifier, data and checksum",
                LanesNeeded = 1, PinRoles = new[] { "rx" }, LaneNames = new[] { "LIN" },
                MinimumSamplesPerBit = 8.0, DefaultBitRateHz = 19200.0,
                Support = SimulatedProtocolSupport.Generated, Note = ""
            },
            new SimulatedProtocolInfo
            {
                Role = SimulatedLaneRole.Dmx512, DecoderName = "DMX512", ShortName = "DMX",
                Carries = "250 kbaud break, mark-after-break, start code 0x00 and a slot",
                LanesNeeded = 1, PinRoles = new[] { "dmx" }, LaneNames = new[] { "DMX" },
                MinimumSamplesPerBit = 6.0, DefaultBitRateHz = 250000.0,
                Support = SimulatedProtocolSupport.Generated, Note = ""
            },
            new SimulatedProtocolInfo
            {
                Role = SimulatedLaneRole.Ps2, DecoderName = "PS/2", ShortName = "PS/2",
                Carries = "11-bit device-to-host frames with odd parity on clock and data",
                LanesNeeded = 2, PinRoles = new[] { "clk", "dat" }, LaneNames = new[] { "CLK", "DAT" },
                MinimumSamplesPerBit = 10.0, DefaultBitRateHz = 12500.0,
                Support = SimulatedProtocolSupport.Generated, Note = ""
            },
            new SimulatedProtocolInfo
            {
                Role = SimulatedLaneRole.NecIr, DecoderName = "NEC-IR", ShortName = "NEC",
                Carries = "38 kHz modulated leader and a 32-bit address/command frame",
                LanesNeeded = 1, PinRoles = new[] { "ir" }, LaneNames = new[] { "IR" },
                MinimumSamplesPerBit = 40.0, DefaultBitRateHz = 2400.0,
                Support = SimulatedProtocolSupport.Generated, Note = ""
            },
            new SimulatedProtocolInfo
            {
                Role = SimulatedLaneRole.Manchester, DecoderName = "Manchester", ShortName = "MANCH",
                Carries = "IEEE 802.3 style bit cells, one edge per bit, mid-cell transition",
                LanesNeeded = 1, PinRoles = new[] { "rx" }, LaneNames = new[] { "RX" },
                MinimumSamplesPerBit = 8.0, DefaultBitRateHz = 100000.0,
                Support = SimulatedProtocolSupport.Generated, Note = ""
            },
            new SimulatedProtocolInfo
            {
                Role = SimulatedLaneRole.OneWire, DecoderName = "1-Wire", ShortName = "1-WIRE",
                Carries = "reset pulse, presence pulse, ROM command and a byte on one wire",
                LanesNeeded = 1, PinRoles = new[] { "dio" }, LaneNames = new[] { "DQ" },
                MinimumSamplesPerBit = 20.0, DefaultBitRateHz = 16000.0,
                Support = SimulatedProtocolSupport.Generated, Note = ""
            },
            new SimulatedProtocolInfo
            {
                Role = SimulatedLaneRole.I2s, DecoderName = "I2S", ShortName = "I2S",
                Carries = "32-bit slots, WS low for the left word, data on the falling SCK edge",
                LanesNeeded = 3, PinRoles = new[] { "sck", "ws", "sd" },
                LaneNames = new[] { "SCK", "WS", "SD" },
                MinimumSamplesPerBit = 8.0, DefaultBitRateHz = 48000.0,
                Support = SimulatedProtocolSupport.Generated, Note = ""
            },
            new SimulatedProtocolInfo
            {
                Role = SimulatedLaneRole.Jtag, DecoderName = "JTAG", ShortName = "JTAG",
                Carries = "a run-test-idle reset, then TMS stepping through the 16-state machine",
                LanesNeeded = 4, PinRoles = new[] { "tck", "tms", "tdi", "tdo" },
                LaneNames = new[] { "TCK", "TMS", "TDI", "TDO" },
                // THE FLOOR IS THE DECODER'S, AND THE DECODER MEASURES THE TCK.
                //
                // JtagDecoder refuses a capture when the TCK PERIOD spans fewer
                // than 4 samples, and its period is rising-edge to rising-edge
                // = ONE bit cell. So the honest floor is 4 samples per bit, not
                // the 6 I had declared -- and the default rate has to clear it at
                // the bench's own rate.
                //
                // 1 Mbit/s was wrong twice over: at 2 MS/s it is 2 samples per
                // period (the decoder's exact error message), and no real JTAG
                // adapter clocks a TAP at 1 MHz without a bit-bang. 250 kbit/s is
                // 8 samples at 2 MS/s, a normal JTAG clock, and 4x the floor.
                MinimumSamplesPerBit = 4.0, DefaultBitRateHz = 250000.0,
                Support = SimulatedProtocolSupport.Generated, Note = ""
            },
            new SimulatedProtocolInfo
            {
                Role = SimulatedLaneRole.Idle, DecoderName = "Activity", ShortName = "ACTIVITY",
                Carries = "how often a lane moves: a measurement, not a wire format",
                LanesNeeded = 1, PinRoles = new[] { "rx" }, LaneNames = new[] { "D" },
                MinimumSamplesPerBit = 1.0, DefaultBitRateHz = 100000.0,
                Support = SimulatedProtocolSupport.NotGenerated,
                Note = "Activity is not a protocol to transmit; it is a census of edges, so any "
                     + "traffic in the plan satisfies it. It is measured on whatever the other "
                     + "cards put on the wire."
            },
            new SimulatedProtocolInfo
            {
                Role = SimulatedLaneRole.CanFd, DecoderName = "CAN FD", ShortName = "CAN-FD",
                Carries = "",
                LanesNeeded = 1, PinRoles = new[] { "rx" }, LaneNames = new[] { "CANH" },
                MinimumSamplesPerBit = 8.0, DefaultBitRateHz = 1000000.0,
                Support = SimulatedProtocolSupport.NotGenerated,
                Note = "CAN FD's CRC is computed over the stuff-bit count of a 17 or 21 bit "
                     + "polynomial, not over the data as CAN 2.0 does. Emitting the classic "
                     + "CRC under the FD name would hand the FD decoder a frame IT rejects, "
                     + "which is a worse outcome than saying so."
            },
            new SimulatedProtocolInfo
            {
                Role = SimulatedLaneRole.ParallelBus, DecoderName = "Parallel bus", ShortName = "PAR",
                Carries = "",
                LanesNeeded = 3, PinRoles = new[] { "d0", "clk", "en" },
                LaneNames = new[] { "D0", "CLK", "EN" },
                MinimumSamplesPerBit = 4.0, DefaultBitRateHz = 1000000.0,
                Support = SimulatedProtocolSupport.NotGenerated,
                Note = "The decoder reads a bus WORD off a clock, so it wants as many data "
                     + "lanes as the word is wide. On an eight-lane bus that costs more pins "
                     + "than any of the protocol engines, so it stays an analyzer feature."
            }
        };

        /// <summary>Everything the bench knows about, in placement order.</summary>
        public static SimulatedProtocolInfo[] Entries { get { return All; } }

        /// <summary>The entries that can actually be placed on the bench.</summary>
        public static SimulatedProtocolInfo[] Generatable
        {
            get
            {
                var list = new List<SimulatedProtocolInfo>();
                foreach (SimulatedProtocolInfo info in All)
                    if (info.CanGenerate) list.Add(info);
                return list.ToArray();
            }
        }

        /// <summary>The entry for a role, or null. Used by the panel and by the
        /// lane renderer, so a lane always knows whose colours it wears.</summary>
        public static SimulatedProtocolInfo ForRole(SimulatedLaneRole role)
        {
            foreach (SimulatedProtocolInfo info in All)
                if (info.Role == role) return info;
            return null;
        }

        /// <summary>The decoder name for a role, or null when the bench cannot
        /// generate it. This is what the analyzer panel shows next to a lane, so
        /// the two names are the same string by construction.</summary>
        public static string DecoderNameOf(SimulatedLaneRole role)
        {
            SimulatedProtocolInfo info = ForRole(role);
            return info == null ? null : info.DecoderName;
        }

        /// <summary>Lane count for a role, straight from the catalogue. The plan
        /// uses this instead of a switch, so adding a protocol cannot forget to
        /// update the width rule in one of two places.</summary>
        public static int LanesFor(SimulatedLaneRole role)
        {
            SimulatedProtocolInfo info = ForRole(role);
            return info == null ? 1 : info.LanesNeeded;
        }

        /// <summary>Whether a role can be generated at all.</summary>
        public static bool CanGenerate(SimulatedLaneRole role)
        {
            SimulatedProtocolInfo info = ForRole(role);
            return info != null && info.CanGenerate;
        }

        /// <summary>The lane's human name within its group (index 0..n-1), or the
        /// bare lane number when the group is unknown.</summary>
        public static string LaneNameOf(SimulatedLaneRole role, int indexInGroup)
        {
            SimulatedProtocolInfo info = ForRole(role);
            if (info == null || info.LaneNames == null || info.LaneNames.Length == 0)
                return "D" + indexInGroup.ToString(CultureInfo.InvariantCulture);
            int i = Math.Max(0, Math.Min(info.LaneNames.Length - 1, indexInGroup));
            return info.LaneNames[i];
        }

        /// <summary>The sample rate this protocol needs before it can be resolved,
        /// from its own minimum. The panel compares this against the bench rate and
        /// says which side is short, rather than applying one floor to all.</summary>
        public static double MinimumRateFor(SimulatedLaneRole role, double bitRateHz)
        {
            SimulatedProtocolInfo info = ForRole(role);
            double floor = info == null ? 4.0 : info.MinimumSamplesPerBit;
            return Math.Max(1.0, bitRateHz) * floor;
        }

        /// <summary>Every decoder name Core knows, for the catalogue-parity test.
        /// Kept here as a literal ON PURPOSE: if Core gains a decoder and this list
        /// does not, the self-test fails and names the missing one, which is the
        /// only way "the bench can produce everything the analyzer decodes" stays
        /// true after somebody edits Core.</summary>
        public static readonly string[] DecodersInCore =
        {
            "Activity", "UART", "I2C", "SPI", "Modbus RTU", "Modbus ASCII",
            "Parallel bus", "LIN", "1-Wire", "CAN", "I2S", "Manchester",
            "SMBus", "PS/2", "NEC-IR", "DMX512", "JTAG", "CAN FD"
        };
    }
}
