// ENF OcsFFT — Transport / SimulatedLink.cs
//
// R290 (HIS CORRECTION): «ایده لینک خوشم اومد ... ولی فکر کنم یه چیزی کم داره.
// پس رابط PCI توش نیست ... و این ایده بهتره: اون کدی که میرفت برای سخت افزار،
// حالا اینجا تشخیص بده که الان به همچین سخت افزاری وصل هست.»
//
// A LINK IS A HARDWARE IDENTITY, NOT A RATE SETTING.
//
// The previous round made the budget a number he picks. He then asked the better
// question: what does the number MEAN? His answer, and it is the right one: the
// choice identifies WHICH HARDWARE the instrument is attached to, and the
// hardware then brings its own capabilities -- sampling ceiling, channel count,
// ADC widths, wire format. The scope should not be told a rate; it should be told
// a BENCH, and then behave as it would on that bench.
//
// That is also why PCIe belongs here and was missing: a bench with a PCIe
// digitiser is a completely different proposition from one on the H743's 100 MbE,
// and leaving it out made the list look like a list of cables rather than a list
// of instruments.
//
// WHAT EACH LINK DESCRIBES:
//   payload bytes/s   -- what the wire carries, after framing
//   converter ceiling -- what the attached hardware can SAMPLE (not what this
//                        simulator can generate; those are separate numbers and
//                        conflating them was the R287 bug)
//   wire format       -- what the link naturally carries: packetised Ethernet
//                        frames, or a block DMA transfer. It changes the
//                        per-datagram overhead, so it changes the honest byte
//                        count rather than being cosmetic.
//
// NOT MODELLED, stated rather than faked: per-packet jitter, retransmission,
// and congestion. Those need a scenario, not a dropdown.

using System;

namespace Enf.OcsFFT.Transport
{
    /// <summary>R290: how a link moves bytes. It changes the framing overhead and
    /// therefore the honest throughput, so it is not decoration.</summary>
    public enum SimulatedWireKind
    {
        /// <summary>Datagram Ethernet: 1472-byte MTU payload, 28-byte DATA header
        /// per packet, 3 bytes of channel index. This is the ENF board's own
        /// format and the one every existing test asserts.</summary>
        EthernetUdp = 0,
        /// <summary>Block DMA over PCIe: one contiguous transfer, no per-packet
        /// header. It is why a PCIe digitiser reaches rates a packetised link
        /// cannot, and modelling it as Ethernet-with-a-bigger-budget would have
        /// hidden the difference.</summary>
        PcieDma = 1,
        /// <summary>USB bulk transfer: large blocks, but with a fixed bulk
        /// endpoint overhead per transfer.</summary>
        UsbBulk = 2
    }

    /// <summary>R290: one bench. Everything here is a fact about hardware, so the
    /// instrument can be told what it is attached to and derive the rest.</summary>
    public sealed class SimulatedLinkProfile
    {
        public string Name;
        /// <summary>Payload bytes per second after framing. For Ethernet this is
        /// line rate x 0.8 / 8; for PCIe the encoded payload of the lane count.</summary>
        public double PayloadBytesPerSecond;
        /// <summary>What the attached converter can sample. This is the number the
        /// DEVICE announces, and it is per-bench because a PCIe digitiser and an
        /// H743 are not the same instrument.</summary>
        public double ConverterCeilingHz;
        /// <summary>How many channels the attached hardware has.</summary>
        public int Channels;
        /// <summary>ADC widths the attached hardware supports.</summary>
        public int[] AdcWidths;
        /// <summary>The natural wire format.</summary>
        public SimulatedWireKind Wire;
        /// <summary>One line a human reads: what this represents on a bench.</summary>
        public string Description;

        public SimulatedLinkProfile Clone()
        {
            return new SimulatedLinkProfile
            {
                Name = Name,
                PayloadBytesPerSecond = PayloadBytesPerSecond,
                ConverterCeilingHz = ConverterCeilingHz,
                Channels = Channels,
                AdcWidths = AdcWidths != null ? (int[])AdcWidths.Clone() : new int[0],
                Wire = Wire,
                Description = Description
            };
        }

        public override string ToString() { return Name; }
    }

    /// <summary>R290: the catalogue. Ordered from the smallest bench to the
    /// largest, because that is the order an operator thinks in.</summary>
    public static class SimulatedLinks
    {
        // Payload figures. Ethernet: line rate/10 * 8 -> the 8b/10b era, and the
        // same 0.8 discipline kept for the faster standards because the ENF header
        // cost (28 bytes per 1472) dominates here anyway.
        private const double Mb100 = 10000000.0;              //  100 Mbit  =  10 MB/s
        private const double Mb1000 = 125000000.0;            //    1 Gbit  = 125 MB/s
        private const double Mb2500 = 312500000.0;            //  2.5 Gbit
        private const double Mb5000 = 625000000.0;            //    5 Gbit
        private const double Mb10000 = 1250000000.0;          //   10 Gbit
        private const double Mb25000 = 3125000000.0;          //   25 Gbit
        private const double Mb40000 = 5000000000.0;          //   40 Gbit
        private const double Mb100000 = 12500000000.0;        //  100 Gbit

        // PCIe: x lane, Gen, encoded payload per direction. Gen3 = 8 GT/s with
        // 128b/130b, so ~985 MB/s per lane raw and ~0.97 GB/s usable; the table
        // uses the widely-quoted ceiling figures rather than a re-derivation,
        // because a wrong PCIe number here would be indistinguishable from a
        // wrong Ethernet number and both would be taken as truth.
        private const double Pcie3x4 = 3940000000.0;          //  3.94 GB/s
        private const double Pcie3x8 = 7880000000.0;          //  7.88 GB/s
        private const double Pcie3x16 = 15750000000.0;        // 15.75 GB/s
        private const double Pcie4x16 = 31500000000.0;        // 31.5 GB/s
        private const double Pcie5x16 = 63000000000.0;        // 63.0 GB/s

        private const double H743Ceiling = 24000000.0;         // the real board's own
        private const double DigitiserCeiling = 10e9;          // a 10 GS/s digitiser

        /// <summary>The catalogue, in the order a bench is built in.</summary>
        public static readonly SimulatedLinkProfile[] All =
        {
            new SimulatedLinkProfile
            {
                Name = "ENF board — 100 Mbit Ethernet (the real H743 bench)",
                PayloadBytesPerSecond = Mb100,
                ConverterCeilingHz = H743Ceiling,
                Channels = 3,
                AdcWidths = new[] { 8, 10, 12, 14, 16 },
                Wire = SimulatedWireKind.EthernetUdp,
                Description = "the actual hardware: 24 MS/s converter, 3 channels, "
                    + "10 MB/s of payload. Everything the real board does, nothing it cannot."
            },
            new SimulatedLinkProfile
            {
                Name = "USB 3.2 Gen 2x1 — 1.21 GB/s (10 Gbit)",
                PayloadBytesPerSecond = 1210000000.0,
                ConverterCeilingHz = 24000000.0,
                Channels = 3,
                AdcWidths = new[] { 8, 10, 12, 14, 16 },
                Wire = SimulatedWireKind.UsbBulk,
                Description = "the same board behind a faster pipe: the converter is "
                    + "unchanged, so the ceiling is not raised by the link."
            },
            new SimulatedLinkProfile
            {
                Name = "1 Gbit Ethernet — 125 MB/s",
                PayloadBytesPerSecond = Mb1000,
                ConverterCeilingHz = H743Ceiling,
                Channels = 3,
                AdcWidths = new[] { 8, 10, 12, 14, 16 },
                Wire = SimulatedWireKind.EthernetUdp,
                Description = "the board on a Gigabit PHY: the classic bench upgrade."
            },
            new SimulatedLinkProfile
            {
                Name = "2.5 Gbit Ethernet — 312 MB/s",
                PayloadBytesPerSecond = Mb2500,
                ConverterCeilingHz = H743Ceiling,
                Channels = 3,
                AdcWidths = new[] { 8, 10, 12, 14, 16 },
                Wire = SimulatedWireKind.EthernetUdp,
                Description = "2.5 GbE: rare on a bench, common in a lab."
            },
            new SimulatedLinkProfile
            {
                Name = "5 Gbit Ethernet — 625 MB/s",
                PayloadBytesPerSecond = Mb5000,
                ConverterCeilingHz = H743Ceiling,
                Channels = 3,
                AdcWidths = new[] { 8, 10, 12, 14, 16 },
                Wire = SimulatedWireKind.EthernetUdp,
                Description = "5 GbE."
            },
            new SimulatedLinkProfile
            {
                Name = "10 Gbit Ethernet — 1.25 GB/s",
                PayloadBytesPerSecond = Mb10000,
                ConverterCeilingHz = 1e9,
                Channels = 3,
                AdcWidths = new[] { 8, 10, 12, 14, 16 },
                Wire = SimulatedWireKind.EthernetUdp,
                Description = "a 10 GbE front end: a 1 GS/s converter fits, and the "
                    + "ceiling is raised BECAUSE the attached hardware is different."
            },
            new SimulatedLinkProfile
            {
                Name = "25 Gbit Ethernet — 3.12 GB/s",
                PayloadBytesPerSecond = Mb25000,
                ConverterCeilingHz = 2.5e9,
                Channels = 3,
                AdcWidths = new[] { 8, 10, 12, 14, 16 },
                Wire = SimulatedWireKind.EthernetUdp,
                Description = "25 GbE: a 2.5 GS/s converter."
            },
            new SimulatedLinkProfile
            {
                Name = "40 Gbit Ethernet — 5.00 GB/s",
                PayloadBytesPerSecond = Mb40000,
                ConverterCeilingHz = 4e9,
                Channels = 3,
                AdcWidths = new[] { 8, 10, 12, 14, 16 },
                Wire = SimulatedWireKind.EthernetUdp,
                Description = "40 GbE: a 4 GS/s converter."
            },
            new SimulatedLinkProfile
            {
                Name = "100 Gbit Ethernet — 12.5 GB/s",
                PayloadBytesPerSecond = Mb100000,
                ConverterCeilingHz = 10e9,
                Channels = 3,
                AdcWidths = new[] { 8, 10, 12, 14, 16 },
                Wire = SimulatedWireKind.EthernetUdp,
                Description = "100 GbE: a 10 GS/s digitiser, the order's top."
            },
            new SimulatedLinkProfile
            {
                Name = "PCIe Gen3 x4 — 3.94 GB/s",
                PayloadBytesPerSecond = Pcie3x4,
                ConverterCeilingHz = DigitiserCeiling,
                Channels = 4,
                AdcWidths = new[] { 8, 12, 14, 16 },
                Wire = SimulatedWireKind.PcieDma,
                Description = "a PCIe digitiser card: BLOCK DMA, not packets, so the "
                    + "per-datagram header disappears and the honest throughput rises. "
                    + "Four channels, which is what these cards have."
            },
            new SimulatedLinkProfile
            {
                Name = "PCIe Gen3 x8 — 7.88 GB/s",
                PayloadBytesPerSecond = Pcie3x8,
                ConverterCeilingHz = DigitiserCeiling,
                Channels = 4,
                AdcWidths = new[] { 8, 12, 14, 16 },
                Wire = SimulatedWireKind.PcieDma,
                Description = "8 lanes of Gen3."
            },
            new SimulatedLinkProfile
            {
                Name = "PCIe Gen3 x16 — 15.75 GB/s",
                PayloadBytesPerSecond = Pcie3x16,
                ConverterCeilingHz = DigitiserCeiling,
                Channels = 8,
                AdcWidths = new[] { 8, 12, 14, 16 },
                Wire = SimulatedWireKind.PcieDma,
                Description = "16 lanes of Gen3: an 8-channel digitiser."
            },
            new SimulatedLinkProfile
            {
                Name = "PCIe Gen4 x16 — 31.5 GB/s",
                PayloadBytesPerSecond = Pcie4x16,
                ConverterCeilingHz = DigitiserCeiling,
                Channels = 8,
                AdcWidths = new[] { 8, 12, 14, 16 },
                Wire = SimulatedWireKind.PcieDma,
                Description = "Gen4 x16."
            },
            new SimulatedLinkProfile
            {
                Name = "PCIe Gen5 x16 — 63.0 GB/s",
                PayloadBytesPerSecond = Pcie5x16,
                ConverterCeilingHz = DigitiserCeiling,
                Channels = 8,
                AdcWidths = new[] { 8, 12, 14, 16 },
                Wire = SimulatedWireKind.PcieDma,
                Description = "Gen5 x16: 63 GB/s is past what this simulator's engine "
                    + "generates, so the ENGINE becomes the limit and the panel says so."
            }
        };

        /// <summary>The default bench: the real board. His own instruction, run
        /// several times: the simulator should behave like the hardware he has.</summary>
        public static SimulatedLinkProfile Default { get { return All[0]; } }

        public static SimulatedLinkProfile ByName(string name)
        {
            if (string.IsNullOrEmpty(name)) return Default;
            for (int i = 0; i < All.Length; i++)
                if (string.Equals(All[i].Name, name, StringComparison.Ordinal)) return All[i];
            return Default;
        }

        /// <summary>Per-datagram byte overhead for this wire. Ethernet carries the
        /// ENF DATA header and the channel index in every packet; block DMA carries
        /// one header per transfer and nothing per sample.</summary>
        public static int HeaderBytesFor(SimulatedWireKind wire, int channels)
        {
            switch (wire)
            {
                case SimulatedWireKind.PcieDma: return 16;     // one transfer header
                case SimulatedWireKind.UsbBulk: return 12 + 3 * channels;
                default: return 28 + 3 * channels;             // the ENF DATA datagram
            }
        }
    }
}
