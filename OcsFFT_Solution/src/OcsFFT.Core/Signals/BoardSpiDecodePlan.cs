// Explicitly limited bridge from the LA's SPI editor to the board's SPI slot.
// A refusal leaves the ordinary raw/host path available; no guessed pins.
using System;
using System.Globalization;
using Enf.OcsFFT.Core.Signals.Decoders;

namespace Enf.OcsFFT.Core.Signals
{
    public static class BoardSpiDecodePlan
    {
        public static HwDecodeConfig TryCreate(DecoderConfig editor, int boardLanes,
            ushort enabledMask, out string refusal)
        {
            refusal = string.Empty;
            if (editor == null) { refusal = "SPI editor is missing"; return null; }
            int? clock = editor.LaneOf(SpiDecoder.SclkPin);
            int? mosi = editor.LaneOf(SpiDecoder.MosiPin);
            int? miso = editor.LaneOf(SpiDecoder.MisoPin);
            int? cs = editor.LaneOf(SpiDecoder.CsPin);
            // The current board wire uses DataLane for MOSI. MISO-only is
            // NOT interchangeable: assigning MISO to DataLane would label
            // incoming bits as MOSI. Keep it on the host for now.
            if (!clock.HasValue || !mosi.HasValue)
            { refusal = "board SPI needs both SCLK and MOSI mapped; MISO-only stays on HOST"; return null; }
            int[] pins = { clock.Value, mosi.Value, miso ?? -1, cs ?? -1 };
            int used = 0;
            foreach (int lane in pins)
            {
                if (lane < 0) continue;
                if (lane >= boardLanes || lane >= 16 || (enabledMask & (1 << lane)) == 0)
                { refusal = "board SPI pin D" + lane + " is not enabled/captured"; return null; }
                if ((used & (1 << lane)) != 0)
                { refusal = "board SPI cannot assign two roles to D" + lane; return null; }
                used |= 1 << lane;
            }
            string cpol = editor.Option(SpiDecoder.CpolOption, "0").Trim();
            string cpha = editor.Option(SpiDecoder.CphaOption, "0").Trim();
            string order = editor.Option(SpiDecoder.BitOrderOption, "msb").Trim();
            string polarity = editor.Option(SpiDecoder.CsPolarityOption, "low").Trim();
            int bits;
            if ((cpol != "0" && cpol != "1") || (cpha != "0" && cpha != "1")
                || (order != "msb" && order != "lsb")
                || (polarity != "low" && polarity != "high")
                || !int.TryParse(editor.Option(SpiDecoder.BitsOption, "8").Trim(),
                    NumberStyles.Integer, CultureInfo.InvariantCulture, out bits)
                || bits < 1 || bits > 16)
            { refusal = "board SPI supports CPOL/CPHA 0/1, msb/lsb, CS low/high and 1..16 bits; other settings stay on HOST"; return null; }
            var plan = new HwDecodeConfig {
                Protocol = HwProtocol.Spi, Slot = 0, ClockLane = clock.Value,
                DataLane = mosi.Value, MisoLane = miso ?? -1, CsLane = cs ?? -1,
                Bits = bits, ClockIdleHigh = cpol == "1", SampleOnSecondEdge = cpha == "1",
                MsbFirst = order == "msb", CsActiveHigh = polarity == "high" };
            refusal = plan.Refusal(boardLanes);
            return refusal.Length == 0 ? plan : null;
        }
    }
}
