// =====================================================================
// ENF OcsFFT — Transport / EnfDevice.Decode.cs (partial)
// ---------------------------------------------------------------------------
// R606 — THE STEP R604 AND R605 LEFT UNDONE.
//
// R604 reserved three opcodes. R605 built the engines behind them, proved
// the two implementations agree byte for byte, and wrote §16 of
// docs/HARDWARE_DECODE_R603.md to say, in as many words, that nothing
// issues them over the serial link yet. Until this file existed, every
// "board" decode mode in the UI quietly decoded on the PC.
//
//   QueryDecodeCaps()        0x24  what this flash can decode, or nothing
//   ConfigureDecode(slots)   0x25  arm the slots, or learn why not
//   ReadDecodeFrames(...)    0x26  drain frames, with the R606 envelope
//
// THE FALLBACK LAW. A board flashed before R606 answers ST_BAD_CMD to all
// three. That is not an error and must not throw: the host decodes on the
// PC exactly as it did yesterday — and says so, by name, on the readout.
// A protocol analyzer that silently moves work around is one that cannot
// be trusted about where its numbers came from.
//
// THE GAIN IS BANDWIDTH, NOT CPU. Decoding on the board does not make the
// PC faster; it stops the raw lane stream from having to cross a ~10 MB/s
// link at all. See DigitalWireBudget and §13 of the design note.
// =====================================================================

using System;
using System.Collections.Generic;
using System.Globalization;
using Enf.OcsFFT.Core.Signals;

namespace Enf.OcsFFT.Transport
{
    /// <summary>What a board answered when asked what it can decode. A
    /// board that cannot decode at all is a perfectly good answer, and is
    /// represented here rather than by an exception or a null.</summary>
    public sealed class EnfDecodeCaps
    {
        /// <summary>Bit p set = protocol p runs on the board. Bit 0 is never
        /// set; HwProtocol.None is not a protocol.</summary>
        public int ProtocolMask;

        /// <summary>How many decoders can run at once. 0 when none can.</summary>
        public int Slots;

        /// <summary>The engine revision, so a later firmware can add a
        /// protocol without the host having to guess.</summary>
        public int Version;

        /// <summary>Empty when the board answered; otherwise the reason the
        /// host is decoding on the PC instead, in words a user can read.</summary>
        public string Fallback = string.Empty;

        public bool BoardDecodes
        {
            get { return Fallback.Length == 0 && Slots > 0 && ProtocolMask != 0; }
        }

        /// <summary>The sentence the UI prints. Never "unknown".</summary>
        public string Describe()
        {
            if (Fallback.Length != 0)
            {
                return "host decode — " + Fallback;
            }
            if (!BoardDecodes)
            {
                return "host decode — this board reports no decoder engines";
            }
            int n = 0;
            for (int bit = 1; bit < 16; bit++)
            {
                if ((ProtocolMask & (1 << bit)) != 0) n++;
            }
            return "board decode — " + n.ToString(CultureInfo.InvariantCulture)
                + " protocol" + (n == 1 ? "" : "s") + " in "
                + Slots.ToString(CultureInfo.InvariantCulture)
                + " slot" + (Slots == 1 ? "" : "s")
                + " (engine rev " + Version.ToString(CultureInfo.InvariantCulture)
                + ")";
        }
    }

    /// <summary>One drained batch of decoded frames.</summary>
    public sealed class EnfDecodeBatch
    {
        public List<HwDecodeFrame> Frames = new List<HwDecodeFrame>();

        /// <summary>Frames lost before this reply: per reply, not
        /// cumulative. DrainDecodeFrames adds the deltas. Raw sample gaps
        /// have a different counter in EnfDecodeStats.</summary>
        public long Dropped;

        /// <summary>Empty when the batch is trustworthy. When it is not, the
        /// frames are discarded rather than handed over half-parsed.</summary>
        public string Refusal = string.Empty;

        /// <summary>True when the board filled the reply to its ceiling, so
        /// there is probably more waiting. The caller loops on this.</summary>
        public bool More;
    }

    /// <summary>Read-only, non-consuming decode integrity counters. RawGapSamples
    /// is cumulative modulo 2^32 for THIS configured session; it is not a
    /// count of dropped frames. A refusal means decoded-only cannot claim
    /// the sample gaps are known.</summary>
    public sealed class EnfDecodeStats
    {
        public ulong SampleIndex;
        public uint RawGapSamples;
        public uint PendingFrameDrops;
        public string Refusal = string.Empty;
    }

    public sealed partial class EnfDevice
    {
        /// <summary>Read 0x29 AFTER an exclusive non-push arm. Old firmware
        /// refuses; the caller must fall back to host rather than printing
        /// a misleading zero for unknown raw gaps.</summary>
        public EnfDecodeStats ReadDecodeStats()
        {
            var stats = new EnfDecodeStats();
            EnfCtlResponse response;
            try
            {
                response = SendCommand(EnfProtocol.CmdDecodeStats, new byte[0],
                    _options.CommandTimeoutMs, 2);
            }
            catch (Exception ex)
            {
                stats.Refusal = "decode integrity counters unavailable: " + ex.Message;
                return stats;
            }
            if (response == null || response.Status != EnfProtocol.StOk
                || response.Body == null || response.Body.Length != 16)
            {
                string why = response == null ? "no response"
                    : response.Status == EnfProtocol.StBadCmd
                      || response.Status == EnfProtocol.StUnsupported ? "firmware predates 0x29"
                    : response.Status == EnfProtocol.StOrder ? "decoder is not exclusively armed"
                    : response.Status != EnfProtocol.StOk
                        ? "status 0x" + response.Status.ToString("X2", CultureInfo.InvariantCulture)
                        : "reply length is not 16 bytes";
                stats.Refusal = "decode integrity counters unavailable (" + why + "); "
                    + "use host raw capture rather than treating unknown raw gaps as zero";
                return stats;
            }
            byte[] b = response.Body;
            ulong index = 0;
            for (int i = 0; i < 8; i++) index |= (ulong)b[i] << (8 * i);
            stats.SampleIndex = index;
            stats.RawGapSamples = ReadU32(b, 8);
            stats.PendingFrameDrops = ReadU32(b, 12);
            return stats;
        }

        /// <summary>The ctl reply ceiling the board builds against. Mirrors
        /// ENF_DEC_REPLY_HEADER's arithmetic: 63 frames if every one is FULL,
        /// 471 if only the first is.</summary>
        public const int DecodeReplyCapBytes = EnfProtocol.MaxPayload;
        // ENF_DEC_READ_FRAMES in firmware. Asking for more is silently
        // clamped there, and comparing the reply to the larger host request
        // made DrainDecodeFrames stop early despite a full 48-frame batch.
        public const int DecodeReadMaxFrames = 48;

        private EnfDecodeCaps _decodeCaps;

        /// <summary>R606: ask the board what it can decode (0x24). A flash
        /// that predates the feature answers ST_BAD_CMD or ST_UNSUPPORTED;
        /// that is a NORMAL answer here and produces a caps object that says
        /// "host decode" and why — it never throws.</summary>
        public EnfDecodeCaps QueryDecodeCaps(bool refresh = false)
        {
            if (_decodeCaps != null && !refresh)
            {
                return _decodeCaps;
            }
            var caps = new EnfDecodeCaps();
            EnfCtlResponse response;
            try
            {
                response = SendCommand(EnfProtocol.CmdDecodeCaps, new byte[0],
                    _options.CommandTimeoutMs, 2);
            }
            catch (Exception ex)
            {
                caps.Fallback = "the board did not answer the decode-caps "
                    + "query (" + ex.Message + ")";
                _decodeCaps = caps;
                return caps;
            }
            if (response == null)
            {
                caps.Fallback = "the board did not answer the decode-caps query";
                _decodeCaps = caps;
                return caps;
            }
            if (response.Status == EnfProtocol.StBadCmd
                || response.Status == EnfProtocol.StUnsupported)
            {
                caps.Fallback = "this firmware predates on-board decoding "
                    + "(0x24 answered "
                    + (response.Status == EnfProtocol.StBadCmd
                        ? "ST_BAD_CMD" : "ST_UNSUPPORTED") + ")";
                _decodeCaps = caps;
                return caps;
            }
            if (response.Status != EnfProtocol.StOk)
            {
                caps.Fallback = "the board refused the decode-caps query "
                    + "(status 0x" + response.Status.ToString("X2",
                        CultureInfo.InvariantCulture) + ")";
                _decodeCaps = caps;
                return caps;
            }
            byte[] body = response.Body;
            if (body == null || body.Length < 4)
            {
                caps.Fallback = "the board's decode-caps reply was "
                    + (body == null ? 0 : body.Length) + " bytes; 4 are needed";
                _decodeCaps = caps;
                return caps;
            }
            caps.ProtocolMask = body[0] | (body[1] << 8);
            caps.Slots = body[2];
            caps.Version = body[3];
            if (caps.Version != EnfProtocol.DecodeWireVersion)
            {
                // R630: the version is not decoration. The 0x25 record grew
                // from 12 bytes to 22 when it turned out six fields the
                // engines need had never been on the wire at all, and a
                // board reading this host's records under the other layout
                // would not fail — it would arm the wrong lanes and answer
                // with frames that look authoritative. Decode on the PC,
                // and say which way the mismatch runs.
                caps.Fallback = "this board speaks decode wire version "
                    + caps.Version.ToString(CultureInfo.InvariantCulture)
                    + " and this build speaks "
                    + EnfProtocol.DecodeWireVersion.ToString(CultureInfo.InvariantCulture)
                    + "; the slot record is laid out differently, so the "
                    + (caps.Version < EnfProtocol.DecodeWireVersion
                        ? "board needs its firmware updated"
                        : "host is older than the board");
                caps.ProtocolMask = 0;
                _decodeCaps = caps;
                return caps;
            }
            if ((caps.ProtocolMask & 1) != 0)
            {
                // Bit 0 is HwProtocol.None. A board claiming it is a board
                // whose caps word cannot be trusted to mean what we think.
                caps.Fallback = "the board's capability word sets bit 0, "
                    + "which is not a protocol; refusing to trust it";
                caps.ProtocolMask = 0;
            }
            _decodeCaps = caps;
            return caps;
        }

        /// <summary>R606: arm the board's decoder slots (0x25). Returns the
        /// empty string on success, or the reason — the host then decodes on
        /// the PC. The payload is one 22-byte record a slot; the board
        /// re-checks every field and answers ST_PARAM for the same
        /// configurations HwDecodeConfig.Refusal rejects here, so the UI can
        /// never offer a setting the board will reject.</summary>
        public string ConfigureDecode(IList<HwDecodeConfig> slots, int boardLanes)
        {
            EnfDecodeCaps caps = QueryDecodeCaps();
            if (!caps.BoardDecodes)
            {
                return caps.Fallback.Length != 0 ? caps.Fallback
                    : "this board reports no decoder engines";
            }
            // An EMPTY configuration is the firmware's DISARM command.
            // Returning locally without sending 0x25 left slots running on
            // the board after the host thought it had released ownership.
            if (slots == null) slots = new HwDecodeConfig[0];
            if (slots.Count > caps.Slots)
            {
                return "this board has " + caps.Slots + " decoder slot"
                    + (caps.Slots == 1 ? "" : "s") + "; "
                    + slots.Count + " were requested";
            }
            var payload = new List<byte>(
                slots.Count * EnfProtocol.DecodeConfigRecordBytes);
            for (int i = 0; i < slots.Count; i++)
            {
                HwDecodeConfig cfg = slots[i];
                if (cfg == null) continue;
                string refusal = cfg.Refusal(boardLanes);
                if (refusal.Length != 0)
                {
                    return "slot " + cfg.Slot + ": " + refusal;
                }
                int protoBit = 1 << (int)cfg.Protocol;
                if ((caps.ProtocolMask & protoBit) == 0)
                {
                    return "this firmware has no " + cfg.Protocol
                        + " engine; that decoder runs on the PC";
                }
                payload.Add((byte)cfg.Slot);
                payload.Add((byte)(int)cfg.Protocol);
                payload.Add(LaneByte(cfg.ClockLane));
                payload.Add(LaneByte(cfg.DataLane));
                payload.Add(LaneByte(cfg.MisoLane));
                payload.Add(LaneByte(cfg.CsLane));
                int bits = cfg.Bits;
                payload.Add((byte)(bits & 0xFF));
                int opts = 0;
                if (cfg.ClockIdleHigh) opts |= 0x01;
                if (cfg.SampleOnSecondEdge) opts |= 0x02;
                if (cfg.MsbFirst) opts |= 0x04;
                if (cfg.CsActiveHigh) opts |= 0x08;
                if (cfg.Ieee) opts |= 0x10;
                if (cfg.ActiveLow) opts |= 0x20;
                if (cfg.LatchOnRising) opts |= 0x40;
                payload.Add((byte)opts);
                long cell = cfg.ResolvedCellQ16;
                if (cell < 0) cell = 0;
                if (cell > uint.MaxValue) cell = uint.MaxValue;
                payload.Add((byte)(cell & 0xFF));
                payload.Add((byte)((cell >> 8) & 0xFF));
                payload.Add((byte)((cell >> 16) & 0xFF));
                payload.Add((byte)((cell >> 24) & 0xFF));
                // ---- R630 ------------------------------------------------
                // The six fields the other six engines need. Before this
                // they were simply absent, and the board inferred them from
                // the SPI lane bytes: base_lane from the clock, the bus
                // width from Bits, word-select and TDO from CS, TMS from
                // MISO. None of that is what this class means. Refusal()
                // REQUIRES the strobe to sit outside the data field, so
                // base_lane = ClockLane made the board's own "it would
                // latch itself" refusal fire on every parallel bus; I2S
                // received 0xFF for word-select whenever CS was unused;
                // JTAG received no TMS or TDO; 1-Wire received no reset
                // threshold and so could not tell a reset from a write-0.
                // A field the wire does not carry must be ADDED to the
                // wire, never guessed from the neighbour that happens to
                // be nearby.
                payload.Add(LaneByte(cfg.BaseLane));
                payload.Add((byte)(cfg.Lanes < 0 ? 0
                    : (cfg.Lanes > 255 ? 255 : cfg.Lanes)));
                payload.Add(LaneByte(cfg.WsLane));
                payload.Add(LaneByte(cfg.TmsLane));
                payload.Add(LaneByte(cfg.TdoLane));
                // R660 (B26): the idle timeout, on a log scale --
                // 0 = never, n = 2^(n+3) samples. This byte was
                // reserved, so a flash that predates the timeout
                // refuses any record that asks for one, which is the
                // only safe answer: without the timeout it would weld
                // a stalled master's leftover bits to the next
                // transaction and publish a byte that was never sent.
                payload.Add(IdleShiftByte(cfg.IdleTimeoutSamples));
                long reset = cfg.ResetQ16;
                if (reset < 0) reset = 0;
                if (reset > uint.MaxValue) reset = uint.MaxValue;
                payload.Add((byte)(reset & 0xFF));
                payload.Add((byte)((reset >> 8) & 0xFF));
                payload.Add((byte)((reset >> 16) & 0xFF));
                payload.Add((byte)((reset >> 24) & 0xFF));
            }
            EnfCtlResponse response;
            try
            {
                response = SendCommand(EnfProtocol.CmdDecodeConfig,
                    payload.ToArray(), _options.CommandTimeoutMs, 2);
            }
            catch (Exception ex)
            {
                return "the board did not accept the decoder configuration ("
                    + ex.Message + ")";
            }
            if (response == null)
            {
                return "the board did not answer the decoder configuration";
            }
            if (response.Status == EnfProtocol.StBadCmd
                || response.Status == EnfProtocol.StUnsupported)
            {
                return "this firmware predates on-board decoding (0x25 refused)";
            }
            if (response.Status == EnfProtocol.StOrder)
            {
                // The board's own budget check (D8) refused the combination.
                // It knows its core clock; the host's DecodeBudget is a twin
                // of the same arithmetic, so this should have been caught
                // before the command went out — if it was not, the board wins.
                return "the board refused this combination of decoders as "
                    + "too expensive for the capture rate (its own budget "
                    + "check, which outranks the host's estimate)";
            }
            if (response.Status != EnfProtocol.StOk)
            {
                return "the board refused the decoder configuration (status 0x"
                    + response.Status.ToString("X2", CultureInfo.InvariantCulture)
                    + ")";
            }
            return string.Empty;
        }

        /// <summary>R660 (B26): samples to the wire's log-scale byte.

        /// 0 means never. Anything shorter than 16 samples is rounded UP

        /// to 16 rather than down to never, because silently turning a

        /// requested timeout into no timeout is the one answer the

        /// caller cannot detect. 12 is the ceiling the board accepts.</summary>

        internal static byte IdleShiftByte(long samples)

        {

            if (samples <= 0) return 0;

            int n = 1;

            while (n < 12 && (1L << (n + 3)) < samples) n++;

            return (byte)n;

        }


        private static byte LaneByte(int lane)
        {
            // LANE_NONE is 0xFF on the wire and -1 in C#. One place.
            return lane < 0 || lane > 254 ? (byte)0xFF : (byte)lane;
        }

        /// <summary>R606: drain decoded frames (0x26). The reply carries the
        /// R606 envelope, which is the only thing that makes the FULL/COMPACT
        /// stream parseable at all. A reply the parser cannot vouch for is
        /// discarded with its reason, never half-parsed into frames that
        /// would be confident and wrong.</summary>
        public EnfDecodeBatch ReadDecodeFrames(int maxFrames)
        {
            var batch = new EnfDecodeBatch();
            if (maxFrames < 1) maxFrames = 1;
            int ceiling = Math.Min(DecodeReadMaxFrames,
                HwFrameCodec.MaxFramesMostlyCompact(DecodeReplyCapBytes));
            if (maxFrames > ceiling) maxFrames = ceiling;
            byte[] payload = new byte[]
            {
                (byte)(maxFrames & 0xFF),
                (byte)((maxFrames >> 8) & 0xFF)
            };
            EnfCtlResponse response;
            try
            {
                response = SendCommand(EnfProtocol.CmdDecodeRead, payload,
                    _options.CommandTimeoutMs, 2);
            }
            catch (Exception ex)
            {
                batch.Refusal = "the board did not answer the decode read ("
                    + ex.Message + ")";
                return batch;
            }
            if (response == null)
            {
                batch.Refusal = "the board did not answer the decode read";
                return batch;
            }
            if (response.Status == EnfProtocol.StBadCmd
                || response.Status == EnfProtocol.StUnsupported)
            {
                batch.Refusal = "this firmware predates on-board decoding "
                    + "(0x26 refused)";
                return batch;
            }
            if (response.Status == EnfProtocol.StOrder)
            {
                batch.Refusal = "the board refused decode read (ST_ORDER): decoder or logic stream is not armed for this rate, or raw push owns the active capture; stop and re-arm an exclusive non-push decode stream before reading frames";
                return batch;
            }
            if (response.Status != EnfProtocol.StOk)
            {
                batch.Refusal = "the board refused the decode read (status 0x"
                    + response.Status.ToString("X2", CultureInfo.InvariantCulture)
                    + ")";
                return batch;
            }
            byte[] body = response.Body;
            long dropped;
            string refusal;
            List<HwDecodeFrame> frames = HwFrameCodec.DecodeReply(body,
                body == null ? 0 : body.Length, out dropped, out refusal);
            if (frames == null)
            {
                batch.Refusal = refusal;
                return batch;
            }
            batch.Frames = frames;
            batch.Dropped = dropped;
            // The board stops when the next frame would not fit, so a reply
            // that reached the asked-for count is a reply that probably left
            // something behind.
            batch.More = frames.Count >= maxFrames && frames.Count > 0;
            return batch;
        }

        /// <summary>R606: drain until the board runs dry or the budget is
        /// spent. <paramref name="maxTotal"/> bounds the loop so a board that
        /// keeps claiming "more" cannot spin here forever.</summary>
        public EnfDecodeBatch DrainDecodeFrames(int maxTotal)
        {
            var all = new EnfDecodeBatch();
            if (maxTotal < 1) maxTotal = 1;
            int guard = 0;
            while (all.Frames.Count < maxTotal && guard++ < 512)
            {
                EnfDecodeBatch one = ReadDecodeFrames(maxTotal - all.Frames.Count);
                if (one.Refusal.Length != 0)
                {
                    all.Refusal = one.Refusal;
                    break;
                }
                all.Dropped += one.Dropped;     // reply deltas, not cumulative
                if (one.Frames.Count == 0) break;
                all.Frames.AddRange(one.Frames);
                if (!one.More) break;
            }
            return all;
        }
    }
}
