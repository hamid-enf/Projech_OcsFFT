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
            bool primaryIsMiso;
            return TryCreate(editor, boardLanes, enabledMask, out primaryIsMiso, out refusal);
        }

        /// <summary>The board's SPI slot has one mandatory primary data
        /// lane and an optional second data lane. Its wire calls the primary
        /// MOSI even when the only observed wire is MISO. Keep that role
        /// explicit so the UI can display the actual selected pin, without
        /// pretending the board transmitted a different frame kind.</summary>
        public static HwDecodeConfig TryCreate(DecoderConfig editor, int boardLanes,
            ushort enabledMask, out bool primaryIsMiso, out string refusal)
        {
            primaryIsMiso = false;
            refusal = string.Empty;
            if (editor == null) { refusal = "SPI editor is missing"; return null; }
            int? clock = editor.LaneOf(SpiDecoder.SclkPin);
            int? mosi = editor.LaneOf(SpiDecoder.MosiPin);
            int? miso = editor.LaneOf(SpiDecoder.MisoPin);
            int? cs = editor.LaneOf(SpiDecoder.CsPin);
            if (!clock.HasValue || (!mosi.HasValue && !miso.HasValue))
            { refusal = "board SPI needs SCLK and at least one data pin (MOSI or MISO); CS is optional"; return null; }
            primaryIsMiso = !mosi.HasValue;
            int data = mosi ?? miso.Value;
            int[] pins = { clock.Value, mosi ?? -1, miso ?? -1, cs ?? -1 };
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
                DataLane = data, MisoLane = primaryIsMiso ? -1 : (miso ?? -1),
                CsLane = cs ?? -1,
                Bits = bits, ClockIdleHigh = cpol == "1", SampleOnSecondEdge = cpha == "1",
                MsbFirst = order == "msb", CsActiveHigh = polarity == "high" };
            refusal = plan.Refusal(boardLanes);
            return refusal.Length == 0 ? plan : null;
        }

        /// <summary>Only a MISO-only plan aliases the board's primary
        /// data lane. Its numeric bits are decoded on the board, but that
        /// slot reports the primary frame kind as MOSI on the wire. Map
        /// the kind at the UI boundary using the user's verified pin map;
        /// do not relabel values from a dual-wire or MOSI-only capture.</summary>
        public static HwFrameKind DisplayKind(HwFrameKind wireKind, bool primaryIsMiso)
        {
            return primaryIsMiso && wireKind == HwFrameKind.Mosi
                ? HwFrameKind.Miso : wireKind;
        }
    }
}
