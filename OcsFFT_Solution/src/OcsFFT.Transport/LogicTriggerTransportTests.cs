using System;
using System.Collections.Generic;
using Enf.OcsFFT.Core;
using Enf.OcsFFT.Core.Signals;

namespace Enf.OcsFFT.Transport
{
    /// <summary>Scripted command/response tests for the real triggered
    /// capture path. The fake is not a timing or physical-board test.</summary>
    internal static class LogicTriggerTransportTests
    {
        private static void Slice(FakeEnfBoard fake, uint dropped, params ushort[] words)
        {
            fake.LogicStreamSlices.Enqueue(new KeyValuePair<uint, ushort[]>(dropped, words));
        }

        private static void DecodeOwnershipAndCounters()
        {
            var fake = new FakeEnfBoard { LogicStreamArmStatus = EnfProtocol.StOk,
                LogicStreamPushMode = true, DecodeSupported = true, DecodeStatsSupported = true,
                DecodeIndex = 500, DecodeRawGapSamples = 125 };
            using (var device = new EnfDevice(fake, fake.Source, null))
            {
                device.Open();
                device.SetLogic(1000000, 8192, 0, 0, 0, LogicLaws.GroupH, 7);
                var config = new HwDecodeConfig { Protocol = HwProtocol.Spi, Slot = 0,
                    ClockLane = 0, DataLane = 1, CsLane = 2, Bits = 8 };
                string refusal = device.ConfigureDecode(new[] { config }, 7);
                string armRefusal;
                bool exclusive = device.TryArmLogicDecodeOnly(out armRefusal);
                byte[] armPayload; byte armSeq;
                bool nonPush = fake.LastPayloadOf(EnfProtocol.CmdLogicStreamArm,
                    out armPayload, out armSeq) && armPayload.Length == 1 && armPayload[0] == 0;
                EnfDecodeStats stats = device.ReadDecodeStats();
                fake.LogicStreamSlices.Enqueue(new KeyValuePair<uint, ushort[]>(0, new ushort[] { 0, 1 }));
                bool rawReaderRefused = false;
                try
                {
                    uint droppedRaw, rawRate;
                    device.ReadLogicStreamSlice(236, out droppedRaw, out rawRate);
                }
                catch (InvalidOperationException) { rawReaderRefused = true; }
                SelfTestHost.Check(rawReaderRefused && fake.LogicStreamSlices.Count == 1,
                    "decoded-only transport: raw poll cannot steal the decoder's reader cursor");
                fake.DecodeFrameQueue.Enqueue(new HwDecodeFrame { StartSample = 300,
                    DurationSamples = 8, Slot = 0, Kind = HwFrameKind.Mosi, Value = 0xA5 });
                EnfDecodeBatch batch = device.ReadDecodeFrames(48);
                SelfTestHost.Check(refusal.Length == 0 && exclusive && nonPush
                    && stats.Refusal.Length == 0 && stats.SampleIndex == 500
                    && stats.RawGapSamples == 125 && stats.PendingFrameDrops == 0
                    && batch.Refusal.Length == 0 && batch.Frames.Count == 1
                    && batch.Frames[0].Value == 0xA5,
                    "decoded-only transport: non-push owner, real frame parser and separate raw-gap stats");
                for (int i = 0; i < 55; i++)
                    fake.DecodeFrameQueue.Enqueue(new HwDecodeFrame { StartSample = 301 + i,
                        DurationSamples = 8, Slot = 0, Kind = HwFrameKind.Mosi, Value = i & 0xFF });
                fake.DecodePendingFrameDrops = 3;
                EnfDecodeBatch drained = device.DrainDecodeFrames(100);
                SelfTestHost.Check(drained.Refusal.Length == 0 && drained.Frames.Count == 55
                    && drained.Dropped == 3 && fake.CommandCount(EnfProtocol.CmdDecodeRead) >= 3,
                    "decoded-only transport: 48-frame firmware cap drains all later frames and sums reply drops");
                int before = fake.CommandCount(EnfProtocol.CmdDecodeConfig);
                string disarm = device.ConfigureDecode(new HwDecodeConfig[0], 7);
                byte[] empty; byte seq;
                SelfTestHost.Check(disarm.Length == 0 && !fake.DecodeArmed
                    && fake.CommandCount(EnfProtocol.CmdDecodeConfig) == before + 1
                    && fake.LastPayloadOf(EnfProtocol.CmdDecodeConfig, out empty, out seq)
                    && empty.Length == 0,
                    "decoded-only transport: empty config actually disarms firmware");
                device.StopLogic();
            }
            var old = new FakeEnfBoard { LogicStreamArmStatus = EnfProtocol.StOk,
                DecodeSupported = true, DecodeStatsSupported = false };
            using (var device = new EnfDevice(old, old.Source, null))
            {
                device.Open();
                device.SetLogic(1000000, 8192, 0, 0, 0, LogicLaws.GroupH, 7);
                device.ConfigureDecode(new[] { new HwDecodeConfig {
                    Protocol = HwProtocol.Spi, Slot = 0, ClockLane = 0, DataLane = 1,
                    CsLane = 2, Bits = 8 } }, 7);
                string reason;
                SelfTestHost.Check(device.TryArmLogicDecodeOnly(out reason)
                    && device.ReadDecodeStats().Refusal.Contains("unknown raw gaps"),
                    "decoded-only transport: old firmware cannot claim zero raw gaps");
                device.StopLogic();
            }
        }

        private static void DeepLossHonesty()
        {
            // 100k is already larger than the board ring. It must take the
            // same host stream as 1M, not return a 65,504-sample clamp.
            foreach (int requested in new[] { 100000, 1000000 })
            {
                var fake = new FakeEnfBoard { LogicStreamArmStatus = EnfProtocol.StOk };
                using (var device = new EnfDevice(fake, fake.Source, null))
                {
                    device.Open();
                    Slice(fake, 0, 1, 1, 0);
                    Slice(fake, 66526, 1, 0);
                    int stopsBefore = fake.CommandCount(EnfProtocol.CmdLogicStop);
                    bool rejected = false;
                    try { device.CaptureDeepStreamRecord(1000000, requested, LogicLaws.GroupH, 0x0001); }
                    catch (InvalidOperationException ex)
                    {
                        rejected = ex.Message.Contains("66526 reported missing samples")
                            && ex.Message.Contains("Received 3/" + requested + " contiguous samples")
                            && ex.Message.Contains("no data is stitched across a gap");
                    }
                    SelfTestHost.Check(rejected && fake.CommandCount(EnfProtocol.CmdLogicStop) > stopsBefore,
                        "host Capture " + requested + ": reported gap refuses partial record and disarms board");
                }
            }
        }

        private static void StopFailureHonesty()
        {
            var fake = new FakeEnfBoard { LogicStreamArmStatus = EnfProtocol.StOk,
                LogicStopStatus = EnfProtocol.StBusy };
            var pattern = new LogicPattern();
            pattern.SetLane(0, LogicQualifier.Rising);
            using (var device = new EnfDevice(fake, fake.Source, null))
            {
                device.Open();
                // A Normal trigger times out without a matching edge; STOP
                // still has to be confirmed even though no row was produced.
                Slice(fake, 0, 0, 0);
                bool unconfirmed = false;
                try
                {
                    device.CaptureTriggeredRecord(1000000, 16, pattern, 0,
                        LogicLaws.GroupH, 0xFFFF, 60, false);
                }
                catch (EnfDevice.LogicStopUnconfirmedException ex)
                {
                    unconfirmed = ex.Message.Contains("LOGIC_STOP unconfirmed");
                }
                SelfTestHost.Check(unconfirmed && fake.CommandCount(EnfProtocol.CmdLogicStop) > 0,
                    "trigger transport: failed STOP ACK refuses a clean disarm and returns a typed uncertainty");
                fake.LogicStopStatus = EnfProtocol.StOk;
                device.StopLogic();
                SelfTestHost.Check(fake.CommandCount(EnfProtocol.CmdLogicStop) > 1,
                    "trigger transport: a later successful STOP can confirm disarm");
            }
        }

        private static void PollGapCannotBecomeContiguousWords()
        {
            var fake = new FakeEnfBoard { LogicStreamArmStatus = EnfProtocol.StOk };
            using (var device = new EnfDevice(fake, fake.Source, null))
            {
                device.Open();
                string reason; bool push;
                device.TryArmLogicStream(out reason, out push);
                Slice(fake, 0, 1, 0);
                uint dropped, rate;
                ushort[] first = device.ReadLogicStreamSlice(236, out dropped, out rate);
                fake.LogicPollSkipBeforeNextBlock = 1;
                Slice(fake, 0, 1, 1);
                bool refused = false;
                try { device.ReadLogicStreamSlice(236, out dropped, out rate); }
                catch (System.IO.InvalidDataException ex) { refused = ex.Message.Contains("sequence gap"); }
                SelfTestHost.Check(first.Length == 2 && refused && device.LogicPollBlockGaps == 1,
                    "poll sequence hole refuses next block even when dropped prefix is zero");
                fake.LogicPollReplyTooShort = true;
                bool malformed = false;
                try { device.ReadLogicStreamSlice(236, out dropped, out rate); }
                catch (System.IO.InvalidDataException) { malformed = true; }
                SelfTestHost.Check(malformed, "OK poll reply shorter than mandatory loss prefix cannot report an empty clean stream");
                device.StopLogic();
            }
            var wrap = new FakeEnfBoard { LogicStreamArmStatus = EnfProtocol.StOk,
                LogicPollFirstSequence = ushort.MaxValue };
            using (var device = new EnfDevice(wrap, wrap.Source, null))
            {
                device.Open();
                string reason; bool push;
                device.TryArmLogicStream(out reason, out push);
                uint dropped, rate;
                Slice(wrap, 0, 1);
                ushort[] before = device.ReadLogicStreamSlice(236, out dropped, out rate);
                Slice(wrap, 0, 0);
                ushort[] after = device.ReadLogicStreamSlice(236, out dropped, out rate);
                wrap.LogicPollSkipBeforeNextBlock = ushort.MaxValue;
                Slice(wrap, 0, 1);
                bool duplicate = false;
                try { device.ReadLogicStreamSlice(236, out dropped, out rate); }
                catch (System.IO.InvalidDataException ex) { duplicate = ex.Message.Contains("Duplicate"); }
                SelfTestHost.Check(before.Length == 1 && after.Length == 1 && duplicate,
                    "poll 65535-to-zero wrap is contiguous; duplicate block is not replayed");
                device.StopLogic();
            }
        }

        private static void LostArmAckRequiresConfirmedStop()
        {
            foreach (bool stream in new[] { false, true })
            foreach (bool stopOk in new[] { false, true })
            {
                var fake = new FakeEnfBoard { LogicStreamArmStatus = EnfProtocol.StOk,
                    LogicArmDropAck = !stream, LogicStreamArmDropAck = stream,
                    LogicStopStatus = stopOk ? EnfProtocol.StOk : EnfProtocol.StBusy };
                using (var device = new EnfDevice(fake, fake.Source,
                    new EnfDeviceOptions { CommandTimeoutMs = 30 }))
                {
                    device.Open();
                    bool unconfirmed = false, timedOut = false;
                    try
                    {
                        if (stream)
                        { string reason; bool push; device.TryArmLogicStream(out reason, out push); }
                        else device.ArmLogic();
                    }
                    catch (EnfDevice.LogicStopUnconfirmedException) { unconfirmed = true; }
                    catch (TimeoutException) { timedOut = true; }
                    var commands = fake.CommandSequence();
                    int stop = commands.IndexOf(EnfProtocol.CmdLogicStop);
                    int lastArm = commands.LastIndexOf(stream
                        ? EnfProtocol.CmdLogicStreamArm : EnfProtocol.CmdLogicArm);
                    SelfTestHost.Check(stop > lastArm && (stopOk ? timedOut : unconfirmed),
                        "logic ARM lost ACK: STOP attempted before return, uncertainty preserved ("
                        + (stream ? "stream" : "finite") + ", stop " + (stopOk ? "OK" : "refused") + ")");
                }
            }
        }

        public static void Run()
        {
            LostArmAckRequiresConfirmedStop();
            PollGapCannotBecomeContiguousWords();
            StopFailureHonesty();
            DecodeOwnershipAndCounters();
            DeepLossHonesty();
            var fake = new FakeEnfBoard { LogicStreamArmStatus = EnfProtocol.StOk };
            var pattern = new LogicPattern();
            pattern.SetLane(0, LogicQualifier.Rising);
            using (var device = new EnfDevice(fake, fake.Source, null))
            {
                device.Open();
                int beforeInvalid = fake.CommandCount(EnfProtocol.CmdSetLogic);
                var missingLane = new LogicPattern();
                missingLane.SetLane(7, LogicQualifier.Low);
                bool missingRefused = false, disabledRefused = false;
                try { device.CaptureTriggeredRecord(1000000, 16, missingLane, 0,
                    LogicLaws.GroupH, 0xFFFF, 60, false); }
                catch (ArgumentOutOfRangeException) { missingRefused = true; }
                try { device.CaptureTriggeredRecord(1000000, 16, pattern, 0,
                    LogicLaws.GroupH, 0xFFFE, 60, false); }
                catch (ArgumentException) { disabledRefused = true; }
                SelfTestHost.Check(missingRefused && disabledRefused
                    && fake.CommandCount(EnfProtocol.CmdSetLogic) == beforeInvalid,
                    "trigger transport: missing/disabled qualifier refuses before SET_LOGIC, never matches fabricated zero");
                Slice(fake, 0, 0, 0);
                Slice(fake, 7, 1, 1, 1);
                EnfDevice.EnfLogicCapture gap = device.CaptureTriggeredRecord(
                    1000000, 16, pattern, 1, LogicLaws.GroupH, 0xFFFF, 60, false);
                SelfTestHost.Check(!gap.Triggered && gap.Note.Contains("7 dropped"),
                    "trigger transport: payload drop cannot invent an edge");

                Slice(fake, 0, 0, 0);
                Slice(fake, 8);
                Slice(fake, 0, 1, 1);
                gap = device.CaptureTriggeredRecord(
                    1000000, 16, pattern, 1, LogicLaws.GroupH, 0xFFFF, 60, false);
                SelfTestHost.Check(!gap.Triggered && gap.Note.Contains("8 dropped"),
                    "trigger transport: an empty drop report resets edge history");

                Slice(fake, 0, 0, 0);
                var afterGap = new ushort[16];
                afterGap[0] = 1;
                for (int i = 2; i < afterGap.Length; i++) afterGap[i] = 1;
                Slice(fake, 3, afterGap);
                EnfDevice.EnfLogicCapture recovered = device.CaptureTriggeredRecord(
                    1000000, 16, pattern, 3, LogicLaws.GroupH, 0xFFFF, 60, false);
                SelfTestHost.Check(recovered.Triggered && recovered.TriggerSampleIndex == 2
                    && recovered.Words.Length == 16 && recovered.Words[0] == 1
                    && recovered.Words[1] == 0 && recovered.Note.Contains("3 dropped"),
                    "trigger transport: a later valid edge uses post-gap history only");

                Slice(fake, 0, 0, 1, 1);
                Slice(fake, 4, 0, 0);
                int stopsBefore = fake.CommandCount(EnfProtocol.CmdLogicStop);
                bool interrupted = false;
                try
                {
                    device.CaptureTriggeredRecord(1000000, 16, pattern, 1,
                        LogicLaws.GroupH, 0xFFFF, 60, false);
                }
                catch (InvalidOperationException ex)
                {
                    interrupted = ex.Message.Contains("after the trigger");
                }
                SelfTestHost.Check(interrupted && fake.CommandCount(EnfProtocol.CmdLogicStop) > stopsBefore,
                    "trigger transport: post-trigger loss refuses the window and stops streaming");

                Slice(fake, 0, 1, 1);
                Slice(fake, 2);
                Slice(fake, 0, 0, 0, 0);
                EnfDevice.EnfLogicCapture automatic = device.CaptureTriggeredRecord(
                    1000000, 16, pattern, 1, LogicLaws.GroupH, 0xFFFF, 60, true);
                SelfTestHost.Check(automatic.AutoRolled && automatic.Words.Length == 3
                    && automatic.Words[0] == 0 && automatic.Note.Contains("2 dropped"),
                    "trigger transport: Auto returns only the latest contiguous tail");

                fake.LogicStreamArmStatus = EnfProtocol.StBadCmd;
                fake.LogicFiniteWords = new ushort[16];
                fake.LogicFiniteWords[14] = fake.LogicFiniteWords[15] = 1;
                EnfDevice.EnfLogicCapture finite = device.CaptureTriggeredRecord(
                    1000000, 16, pattern, 1, LogicLaws.GroupH, 0xFFFF, 60, false);
                SelfTestHost.Check(finite.FiniteFallback && finite.Triggered && finite.TriggerSampleIndex == 1
                    && finite.Words.Length == 3 && finite.Note.Contains("shorter"),
                    "trigger transport: legacy snapshot is searched and a short post-trigger window is named");
                bool largeFallbackRefused = false;
                try
                {
                    device.CaptureTriggeredRecord(1000000, 100000, pattern, 1,
                        LogicLaws.GroupH, 0xFFFF, 60, false);
                }
                catch (InvalidOperationException ex)
                {
                    largeFallbackRefused = ex.Message.Contains("No shorter Capture was substituted");
                }
                SelfTestHost.Check(largeFallbackRefused,
                    "trigger transport: old firmware cannot silently return 65k for a 100k Capture");

                fake.LogicFiniteWords = new ushort[16];
                EnfDevice.EnfLogicCapture normal = device.CaptureTriggeredRecord(
                    1000000, 16, pattern, 1, LogicLaws.GroupH, 0xFFFF, 60, false);
                automatic = device.CaptureTriggeredRecord(
                    1000000, 16, pattern, 1, LogicLaws.GroupH, 0xFFFF, 60, true);
                SelfTestHost.Check(normal.FiniteFallback && !normal.Triggered && !normal.AutoRolled
                    && normal.Words.Length == 0 && automatic.FiniteFallback && automatic.AutoRolled
                    && !automatic.Triggered && automatic.Words.Length == 16,
                    "trigger transport: legacy no-match distinguishes Normal and Auto");

                fake.LogicStreamArmStatus = EnfProtocol.StBusy;
                int finiteArmsBefore = fake.CommandCount(EnfProtocol.CmdLogicArm);
                bool refused = false;
                try
                {
                    device.CaptureTriggeredRecord(1000000, 16, pattern, 1,
                        LogicLaws.GroupH, 0xFFFF, 60, false);
                }
                catch (InvalidOperationException) { refused = true; }
                SelfTestHost.Check(refused && fake.CommandCount(EnfProtocol.CmdLogicArm) == finiteArmsBefore,
                    "trigger transport: busy stream arm is not misidentified as old firmware");

                fake.LogicStreamArmStatus = EnfProtocol.StOk;
                Slice(fake, 0, 0, 1);
                int abortCalls = 0;
                stopsBefore = fake.CommandCount(EnfProtocol.CmdLogicStop);
                EnfDevice.EnfLogicCapture cancelled = device.CaptureTriggeredRecord(
                    1000000, 16, pattern, 1, LogicLaws.GroupH, 0xFFFF, 60, false,
                    delegate { return ++abortCalls >= 2; });
                SelfTestHost.Check(cancelled == null && fake.CommandCount(EnfProtocol.CmdLogicStop) > stopsBefore,
                    "trigger transport: cancellation after a trigger stops the stream");

                fake.LogicStreamPushMode = true;
                Slice(fake, 0, 0, 0);
                Slice(fake, 5, 1, 1, 1);
                stopsBefore = fake.CommandCount(EnfProtocol.CmdLogicStop);
                bool pushRefused = false;
                try
                {
                    device.CaptureTriggeredRecord(1000000, 16, pattern, 1,
                        LogicLaws.GroupH, 0xFFFF, 60, false);
                }
                catch (InvalidOperationException ex)
                {
                    pushRefused = ex.Message.Contains("5 dropped") && ex.Message.Contains("unmarked gap");
                }
                SelfTestHost.Check(pushRefused && fake.CommandCount(EnfProtocol.CmdLogicStop) > stopsBefore,
                    "trigger transport: push payload after loss is refused for old firmware compatibility");

                Slice(fake, 0, 0, 0);
                Slice(fake, 6);
                pushRefused = false;
                try
                {
                    device.CaptureTriggeredRecord(1000000, 16, pattern, 1,
                        LogicLaws.GroupH, 0xFFFF, 60, true);
                }
                catch (InvalidOperationException ex) { pushRefused = ex.Message.Contains("6 dropped"); }
                SelfTestHost.Check(pushRefused,
                    "trigger transport: an empty push loss report is not hidden by Auto");

                fake.LogicStreamPushFirstSeq = 2;
                Slice(fake, 0, 0, 1);
                bool missingFirst = false;
                try
                {
                    device.CaptureTriggeredRecord(1000000, 16, pattern, 1,
                        LogicLaws.GroupH, 0xFFFF, 60, false);
                }
                catch (InvalidOperationException ex) { missingFirst = ex.Message.Contains("start at zero"); }
                SelfTestHost.Check(missingFirst, "trigger transport: missing initial push events are refused");
                fake.LogicStreamPushFirstSeq = 0;
                fake.LogicStreamPushMode = false;
                Slice(fake, 0, 0, 1);
                stopsBefore = fake.CommandCount(EnfProtocol.CmdLogicStop);
                bool stalled = false;
                try
                {
                    device.CaptureTriggeredRecord(1000000, 16, pattern, 1,
                        LogicLaws.GroupH, 0xFFFF, 60, false);
                }
                catch (TimeoutException ex) { stalled = ex.Message.Contains("after the trigger"); }
                SelfTestHost.Check(stalled && fake.CommandCount(EnfProtocol.CmdLogicStop) > stopsBefore,
                    "trigger transport: post-trigger sample stall aborts the incomplete window and stops streaming");
            }

            // Both wire legs use LogicBlock.Parse; a packed header carries
            // zero RLE pairs by design. The actual transport must expand
            // these samples, not silently treat them as an empty reply.
            var packedBoard = new FakeEnfBoard
            {
                LogicStreamArmStatus = EnfProtocol.StOk,
                LogicStreamPackedMode = true
            };
            using (var packedDevice = new EnfDevice(packedBoard, packedBoard.Source, null))
            {
                packedDevice.Open();
                packedDevice.SetLogic(1000000, 1024, 0, 0, 0, LogicLaws.GroupH, 0x0001);
                Slice(packedBoard, 0, 0, 1, 0, 1, 1, 0, 1, 0);
                uint dropped, rate;
                bool pollPacked;
                ushort[] poll = packedDevice.ReadLogicStreamSlice(236, out dropped, out rate, out pollPacked);
                SelfTestHost.Check(pollPacked && poll.Length == 8 && poll[0] == 0 && poll[1] == 1
                    && poll[7] == 0 && dropped == 0 && rate == 1000000,
                    "packed poll reply with zero RLE pairs expands all one-bit samples");
                packedBoard.LogicStreamPackedMode = false;
                Slice(packedBoard, 0, 1, 1, 0);
                poll = packedDevice.ReadLogicStreamSlice(236, out dropped, out rate, out pollPacked);
                SelfTestHost.Check(!pollPacked && poll.Length == 3 && poll[0] == 1 && poll[2] == 0,
                    "the same poll API keeps old-firmware RLE replies readable and reports their encoding");

                packedBoard.LogicStreamPackedMode = true;
                packedBoard.LogicStreamPushMode = true;
                Slice(packedBoard, 0, 1, 0, 1, 0, 1, 0, 1, 0);
                Slice(packedBoard, 3, 1, 1, 0);
                string refusal;
                bool push;
                bool armed = packedDevice.TryArmLogicStream(out refusal, out push);
                ushort[] live = packedDevice.WaitDequeueLogicStreamPush(0, out dropped, out rate);
                SelfTestHost.Check(armed && push && live.Length == 8 && live[0] == 1
                    && live[1] == 0 && live[7] == 0 && dropped == 0 && rate == 1000000,
                    "packed push event with zero RLE pairs expands all one-bit samples");
                live = packedDevice.WaitDequeueLogicStreamPush(0, out dropped, out rate);
                SelfTestHost.Check(live.Length == 3 && live[0] == 1 && live[1] == 1
                    && live[2] == 0 && dropped == 3 && rate == 1000000,
                    "packed push preserves reported lost samples as a seam, not a fabricated level");
            }
        }
    }
}
