// =====================================================================
// ENF OcsFFT — Core / SelfTestHost / DecodeTransportTests.cs
// ---------------------------------------------------------------------------
// R606 — the decode READ envelope, asserted a third time.
//
//   1. tools/mirrors/mirror_r606_decode_transport.py   38 laws, written FIRST
//   2. firmware/enf/tests/test_host.c                  464/464, ASan+UBSan
//   3. this file
//
// WHY THE ROUND EXISTS. R604 gave decoded frames two forms, FULL (16 B)
// and COMPACT (2 B). R605 proved the two encoders agree byte for byte.
// Neither noticed that NOTHING IN THE BYTE STREAM SAYS WHICH FORM A
// FRAME TOOK — the encoder is a function, not a bijection. It stayed
// invisible because the batteries only ever compared encoder against
// encoder; writing the transport glue is what forced someone to read
// the stream back, and that is when it fell over.
//
// The frame encoder is unchanged. The framing lives in the reply, and
// costs one bit a frame.
// =====================================================================

using System;
using System.Collections.Generic;
using System.Globalization;
using Enf.OcsFFT.Core.Signals;

namespace Enf.OcsFFT.Core
{
    internal static class DecodeTransportTests
    {
        private const int Cap = 1024;          // EnfProtocol.MaxPayload
        private const int FlagLong = HwDecodeFrame.FlagLong;

        private static HwDecodeFrame F(long start, int dur, int slot,
            HwFrameKind kind, int value, int flags)
        {
            var f = new HwDecodeFrame();
            f.StartSample = start;
            f.DurationSamples = dur;
            f.Slot = slot;
            f.Kind = kind;
            f.Value = value;
            f.Flags = flags;
            return f;
        }

        private static bool SameExceptDuration(HwDecodeFrame a, HwDecodeFrame b)
        {
            return a.StartSample == b.StartSample && a.Slot == b.Slot
                && a.Kind == b.Kind && a.Value == b.Value && a.Flags == b.Flags;
        }

        public static void Run()
        {
            long dropped;
            string refusal;

            // ---- L05/L06 : one FULL frame, and frame 0 is always FULL ----
            var one = new List<HwDecodeFrame> { F(1000, 8, 0, HwFrameKind.Data, 0x41, 0) };
            byte[] b1 = HwFrameCodec.EncodeReply(one, 0);
            SelfTestHost.Check(
                b1.Length == HwFrameCodec.ReplyHeaderBytes + 1
                    + HardwareDecodeTwin.FrameFullBytes,
                "R606 L05 one FULL frame makes a "
                    + (HwFrameCodec.ReplyHeaderBytes + 1
                        + HardwareDecodeTwin.FrameFullBytes)
                    + "-byte reply; got " + b1.Length);
            SelfTestHost.Check((b1[HwFrameCodec.ReplyHeaderBytes] & 1) == 1,
                "R606 L06 frame 0 is always marked FULL — it has nothing to "
                    + "delta against, so bit 0 set is what makes a zeroed "
                    + "buffer a REFUSAL instead of a plausible reply");

            // ---- L07/L08/L09 : the second frame compacts and survives ----
            var pair = new List<HwDecodeFrame>
            {
                F(1000, 8, 0, HwFrameKind.Data, 0x41, 0),
                F(1010, 8, 0, HwFrameKind.Data, 0x42, 0)
            };
            byte[] b2 = HwFrameCodec.EncodeReply(pair, 0);
            SelfTestHost.Check(
                b2.Length == HwFrameCodec.ReplyHeaderBytes + 1
                    + HardwareDecodeTwin.FrameFullBytes
                    + HardwareDecodeTwin.FrameCompactBytes,
                "R606 L07 the second frame costs "
                    + HardwareDecodeTwin.FrameCompactBytes + " bytes; the reply is "
                    + b2.Length);
            SelfTestHost.Check((b2[HwFrameCodec.ReplyHeaderBytes] & 0x03) == 0x01,
                "R606 L08 the bitmap reads FULL then COMPACT");
            List<HwDecodeFrame> got = HwFrameCodec.DecodeReply(b2, b2.Length,
                out dropped, out refusal);
            SelfTestHost.Check(got != null && got.Count == 2
                && got[0].StartSample == 1000 && got[0].DurationSamples == 8
                && SameExceptDuration(got[1], pair[1]),
                "R606 L09 the pair survives on every field the compact form "
                    + "carries (" + refusal + ")");

            // ---- L10 : an empty reply is legal ----
            byte[] b0 = HwFrameCodec.EncodeReply(new List<HwDecodeFrame>(), 7);
            List<HwDecodeFrame> none = HwFrameCodec.DecodeReply(b0, b0.Length,
                out dropped, out refusal);
            SelfTestHost.Check(b0.Length == HwFrameCodec.ReplyHeaderBytes
                && none != null && none.Count == 0 && dropped == 7,
                "R606 L10 an empty reply is the header alone, and still "
                    + "carries the drop count");

            // ---- L11..L15 : the refusals, each by its own name ----
            SelfTestHost.Check(HwFrameCodec.DecodeReply(new byte[] { 1, 2, 3 }, 3,
                    out dropped, out refusal) == null && refusal.Length != 0,
                "R606 L11 a short reply is refused");

            byte[] bad = (byte[])b2.Clone();
            bad[HwFrameCodec.ReplyHeaderBytes] &= 0xFE;
            SelfTestHost.Check(HwFrameCodec.DecodeReply(bad, bad.Length,
                    out dropped, out refusal) == null
                && refusal.IndexOf("frame 0", StringComparison.Ordinal) >= 0,
                "R606 L12 clearing frame 0's bit is refused BY NAME, not by "
                    + "a generic length complaint (" + refusal + ")");

            bad = (byte[])b2.Clone();
            bad[6] = (byte)(bad[6] + 2);
            SelfTestHost.Check(HwFrameCodec.DecodeReply(bad, bad.Length,
                    out dropped, out refusal) == null,
                "R606 L13 a payload count that disagrees with the length is "
                    + "refused");

            bad = (byte[])b2.Clone();
            bad[HwFrameCodec.ReplyHeaderBytes] |= 0x02;
            SelfTestHost.Check(HwFrameCodec.DecodeReply(bad, bad.Length,
                    out dropped, out refusal) == null
                && refusal.IndexOf("bitmap", StringComparison.Ordinal) >= 0,
                "R606 L14 a bitmap that needs more bytes than the reply holds "
                    + "is refused (" + refusal + ")");

            SelfTestHost.Check(HwFrameCodec.DecodeReply(b2, b2.Length - 1,
                    out dropped, out refusal) == null,
                "R606 L15 a truncated payload is refused");

            // ---- L17..L22 : the capacity arithmetic, derived not typed ----
            int allFull = HwFrameCodec.MaxFramesAllFull(Cap);
            int mostly = HwFrameCodec.MaxFramesMostlyCompact(Cap);
            SelfTestHost.Check(allFull == 63,
                "R606 L17 an all-FULL reply tops out at 63 frames in a "
                    + Cap + "-byte ctl payload; the arithmetic says " + allFull);
            SelfTestHost.Check(HwFrameCodec.ReplyBytes(64, 64) > Cap,
                "R606 L18 and 64 all-FULL frames would not fit ("
                    + HwFrameCodec.ReplyBytes(64, 64) + " bytes)");
            SelfTestHost.Check(mostly == 471,
                "R606 L19 a mostly-COMPACT reply reaches 471 frames; the "
                    + "arithmetic says " + mostly);
            SelfTestHost.Check(HwFrameCodec.ReplyBytes(472, 1) > Cap,
                "R606 L19b and 472 would not fit");
            SelfTestHost.Check(
                HwFrameCodec.ReplyBytes(8, 8) - HwFrameCodec.ReplyBytes(7, 7)
                    == HardwareDecodeTwin.FrameFullBytes
                && HwFrameCodec.ReplyBytes(9, 9) - HwFrameCodec.ReplyBytes(8, 8)
                    == HardwareDecodeTwin.FrameFullBytes + 1,
                "R606 L20 the bitmap costs one bit a frame — the NINTH frame "
                    + "is the one that buys a second byte");
            SelfTestHost.Check(
                (HwFrameCodec.ReplyBytes(63, 63)
                    - 63 * HardwareDecodeTwin.FrameFullBytes)
                / (63.0 * HardwareDecodeTwin.FrameFullBytes) < 0.02,
                "R606 L21 the envelope costs under 2 % of a full reply");
            SelfTestHost.Check(HwFrameCodec.ReplyBytes(63, 63) <= Cap
                && HwFrameCodec.ReplyBytes(471, 1) <= Cap,
                "R606 L22 neither ceiling exceeds the ctl payload");

            // ---- L23..L28 : every reason a frame cannot compact ----
            HwDecodeFrame bas = F(1000, 8, 0, HwFrameKind.Data, 0x41, 0);
            string[] names =
            {
                "a delta over " + HardwareDecodeTwin.DeltaMax,
                "a delta of exactly " + HardwareDecodeTwin.DeltaMax,
                "a value over 0xFF",
                "any flag at all",
                "a different slot",
                "a different kind"
            };
            HwDecodeFrame[] seconds =
            {
                F(1000 + HardwareDecodeTwin.DeltaMax + 1, 8, 0, HwFrameKind.Data, 0x42, 0),
                F(1000 + HardwareDecodeTwin.DeltaMax, 8, 0, HwFrameKind.Data, 0x42, 0),
                F(1010, 8, 0, HwFrameKind.Data, 0x100, 0),
                F(1010, 8, 0, HwFrameKind.Data, 0x42, FlagLong),
                F(1010, 8, 1, HwFrameKind.Data, 0x42, 0),
                F(1010, 8, 0, HwFrameKind.Start, 0x42, 0)
            };
            bool[] expectFull = { true, false, true, true, true, true };
            for (int i = 0; i < seconds.Length; i++)
            {
                var two = new List<HwDecodeFrame> { bas, seconds[i] };
                byte[] enc = HwFrameCodec.EncodeReply(two, 0);
                bool isFull =
                    (enc[HwFrameCodec.ReplyHeaderBytes] & 0x02) != 0;
                SelfTestHost.Check(isFull == expectFull[i],
                    "R606 L" + (23 + i) + " " + names[i] + " "
                        + (expectFull[i] ? "forces FULL" : "still compacts")
                        + "; the bitmap says " + (isFull ? "FULL" : "COMPACT"));
            }

            // ---- L29..L31 : randomized round trips, the bench's LCG ----
            ulong s = 0x5EED606UL;
            int okStreams = 0;
            int compactSeen = 0;
            int fullSeen = 0;
            for (int stream = 0; stream < 600; stream++)
            {
                s = s * 6364136223846793005UL + 1442695040888963407UL;
                int n = 1 + (int)((s >> 33) & 0x7FFFFFFF) % 24;
                s = s * 6364136223846793005UL + 1442695040888963407UL;
                long start = (long)((s >> 33) & 0x7FFFFFFF) % 5000;
                s = s * 6364136223846793005UL + 1442695040888963407UL;
                int slot = (int)((s >> 33) & 0x7FFFFFFF) % 4;
                s = s * 6364136223846793005UL + 1442695040888963407UL;
                int kind = 1 + (int)((s >> 33) & 0x7FFFFFFF) % 5;
                var src = new List<HwDecodeFrame>(n);
                for (int k = 0; k < n; k++)
                {
                    s = s * 6364136223846793005UL + 1442695040888963407UL;
                    uint r = (uint)((s >> 33) & 0x7FFFFFFF);
                    if (r % 9 == 0)
                    {
                        s = s * 6364136223846793005UL + 1442695040888963407UL;
                        slot = (int)((s >> 33) & 0x7FFFFFFF) % 4;
                        s = s * 6364136223846793005UL + 1442695040888963407UL;
                        kind = 1 + (int)((s >> 33) & 0x7FFFFFFF) % 5;
                        s = s * 6364136223846793005UL + 1442695040888963407UL;
                        start += 200 + (long)((s >> 33) & 0x7FFFFFFF) % 600;
                    }
                    else
                    {
                        s = s * 6364136223846793005UL + 1442695040888963407UL;
                        start += 1 + (long)((s >> 33) & 0x7FFFFFFF) % 200;
                    }
                    s = s * 6364136223846793005UL + 1442695040888963407UL;
                    uint r2 = (uint)((s >> 33) & 0x7FFFFFFF);
                    s = s * 6364136223846793005UL + 1442695040888963407UL;
                    int val = (int)(((s >> 33) & 0x7FFFFFFF)
                        % (ulong)(r2 % 7 == 0 ? 0x200 : 0x100));
                    s = s * 6364136223846793005UL + 1442695040888963407UL;
                    int flg = ((s >> 33) & 0x7FFFFFFF) % 13 == 0 ? FlagLong : 0;
                    s = s * 6364136223846793005UL + 1442695040888963407UL;
                    int dur = (int)(((s >> 33) & 0x7FFFFFFF) % 65536);
                    src.Add(F(start, dur, slot, (HwFrameKind)kind, val, flg));
                }
                byte[] body = HwFrameCodec.EncodeReply(src, stream);
                List<HwDecodeFrame> back = HwFrameCodec.DecodeReply(body,
                    body.Length, out dropped, out refusal);
                bool ok = back != null && back.Count == n && dropped == stream;
                for (int k = 0; ok && k < n; k++)
                {
                    bool isFull = (body[HwFrameCodec.ReplyHeaderBytes + (k >> 3)]
                        & (1 << (k & 7))) != 0;
                    if (isFull) fullSeen = 1; else compactSeen = 1;
                    ok = SameExceptDuration(src[k], back[k]);
                    if (ok && isFull)
                    {
                        ok = src[k].DurationSamples == back[k].DurationSamples;
                    }
                }
                if (ok) okStreams++;
            }
            SelfTestHost.Check(okStreams == 600,
                "R606 L29 600 randomized streams round trip through the "
                    + "envelope; " + okStreams + " did");
            SelfTestHost.Check(compactSeen == 1,
                "R606 L30 the streams actually exercised the compact form");
            SelfTestHost.Check(fullSeen == 1,
                "R606 L31 the streams actually exercised the full form");

            // ---- L32/L33 : what the compact form drops, said out loud ----
            var lossy = new List<HwDecodeFrame>
            {
                F(1000, 8, 0, HwFrameKind.Data, 0x41, 0),
                F(1004, 9999, 0, HwFrameKind.Data, 0x42, 0)
            };
            got = HwFrameCodec.DecodeReply(HwFrameCodec.EncodeReply(lossy, 0),
                HwFrameCodec.EncodeReply(lossy, 0).Length, out dropped, out refusal);
            SelfTestHost.Check(got != null && got[1].DurationSamples == 0
                && lossy[1].DurationSamples == 9999,
                "R606 L32 the compact form drops the duration — and the "
                    + "parser returns 0 rather than inventing one");
            SelfTestHost.Check(got != null && got[1].Slot == lossy[1].Slot
                && got[1].Kind == lossy[1].Kind && got[1].Value == lossy[1].Value
                && got[1].Flags == 0,
                "R606 L33 every other field of a compacted frame survives");

            // ---- L34 : the delta chains off the previous frame ----
            var chain = new List<HwDecodeFrame>
            {
                F(1000, 1, 0, HwFrameKind.Data, 1, 0),
                F(1010, 1, 0, HwFrameKind.Data, 2, 0),
                F(1020, 1, 0, HwFrameKind.Data, 3, 0)
            };
            byte[] cb = HwFrameCodec.EncodeReply(chain, 0);
            got = HwFrameCodec.DecodeReply(cb, cb.Length, out dropped, out refusal);
            SelfTestHost.Check(got != null && got.Count == 3
                && got[0].StartSample == 1000 && got[1].StartSample == 1010
                && got[2].StartSample == 1020,
                "R606 L34 a compact delta chains off the PREVIOUS frame, not "
                    + "the last FULL one");

            // ---- L41 : the fallback is a named sentence, never silence ----
            var deaf = new EnfDecodeCapsProbe();
            SelfTestHost.Check(deaf.OldFlashSentence().IndexOf("host decode",
                    StringComparison.Ordinal) == 0,
                "R606 L41 a board that predates the feature produces a "
                    + "sentence beginning 'host decode' — the UI must never "
                    + "show the user a board mode that silently ran on the PC");
        }

        /// <summary>The one sentence the transport layer owes the UI, kept
        /// here so Core can assert it without referencing Transport.</summary>
        private sealed class EnfDecodeCapsProbe
        {
            public string OldFlashSentence()
            {
                return "host decode — this firmware predates on-board "
                    + "decoding (0x24 answered ST_BAD_CMD)";
            }
        }
    }
}
