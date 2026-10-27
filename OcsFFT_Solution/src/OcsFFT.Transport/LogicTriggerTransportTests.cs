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

        public static void Run()
        {
            var fake = new FakeEnfBoard { LogicStreamArmStatus = EnfProtocol.StOk };
            var pattern = new LogicPattern();
            pattern.SetLane(0, LogicQualifier.Rising);
            using (var device = new EnfDevice(fake, fake.Source, null))
            {
                device.Open();
                Slice(fake, 0, 0, 0);
                Slice(fake, 7, 1, 1, 1);
                EnfDevice.EnfLogicCapture gap = device.CaptureTriggeredRecord(
                    1000000, 16, pattern, 1, LogicLaws.GroupH, 0xFFFF, 60, false);
                SelfTest.Check(!gap.Triggered && gap.Note.Contains("7 dropped"),
                    "trigger transport: payload drop cannot invent an edge");

                Slice(fake, 0, 0, 0);
                Slice(fake, 8);
                Slice(fake, 0, 1, 1);
                gap = device.CaptureTriggeredRecord(
                    1000000, 16, pattern, 1, LogicLaws.GroupH, 0xFFFF, 60, false);
                SelfTest.Check(!gap.Triggered && gap.Note.Contains("8 dropped"),
                    "trigger transport: an empty drop report resets edge history");

                Slice(fake, 0, 0, 0);
                var afterGap = new ushort[16];
                afterGap[0] = 1;
                for (int i = 2; i < afterGap.Length; i++) afterGap[i] = 1;
                Slice(fake, 3, afterGap);
                EnfDevice.EnfLogicCapture recovered = device.CaptureTriggeredRecord(
                    1000000, 16, pattern, 3, LogicLaws.GroupH, 0xFFFF, 60, false);
                SelfTest.Check(recovered.Triggered && recovered.TriggerSampleIndex == 2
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
                SelfTest.Check(interrupted && fake.CommandCount(EnfProtocol.CmdLogicStop) > stopsBefore,
                    "trigger transport: post-trigger loss refuses the window and stops streaming");

                Slice(fake, 0, 1, 1);
                Slice(fake, 2);
                Slice(fake, 0, 0, 0, 0);
                EnfDevice.EnfLogicCapture automatic = device.CaptureTriggeredRecord(
                    1000000, 16, pattern, 1, LogicLaws.GroupH, 0xFFFF, 60, true);
                SelfTest.Check(automatic.AutoRolled && automatic.Words.Length == 3
                    && automatic.Words[0] == 0 && automatic.Note.Contains("2 dropped"),
                    "trigger transport: Auto returns only the latest contiguous tail");

                fake.LogicStreamArmStatus = EnfProtocol.StBadCmd;
                fake.LogicFiniteWords = new ushort[16];
                fake.LogicFiniteWords[14] = fake.LogicFiniteWords[15] = 1;
                EnfDevice.EnfLogicCapture finite = device.CaptureTriggeredRecord(
                    1000000, 16, pattern, 1, LogicLaws.GroupH, 0xFFFF, 60, false);
                SelfTest.Check(finite.FiniteFallback && finite.Triggered && finite.TriggerSampleIndex == 1
                    && finite.Words.Length == 3 && finite.Note.Contains("shorter"),
                    "trigger transport: legacy snapshot is searched and a short post-trigger window is named");

                fake.LogicFiniteWords = new ushort[16];
                EnfDevice.EnfLogicCapture normal = device.CaptureTriggeredRecord(
                    1000000, 16, pattern, 1, LogicLaws.GroupH, 0xFFFF, 60, false);
                automatic = device.CaptureTriggeredRecord(
                    1000000, 16, pattern, 1, LogicLaws.GroupH, 0xFFFF, 60, true);
                SelfTest.Check(normal.FiniteFallback && !normal.Triggered && !normal.AutoRolled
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
                SelfTest.Check(refused && fake.CommandCount(EnfProtocol.CmdLogicArm) == finiteArmsBefore,
                    "trigger transport: busy stream arm is not misidentified as old firmware");

                fake.LogicStreamArmStatus = EnfProtocol.StOk;
                Slice(fake, 0, 0, 1);
                int abortCalls = 0;
                stopsBefore = fake.CommandCount(EnfProtocol.CmdLogicStop);
                EnfDevice.EnfLogicCapture cancelled = device.CaptureTriggeredRecord(
                    1000000, 16, pattern, 1, LogicLaws.GroupH, 0xFFFF, 60, false,
                    delegate { return ++abortCalls >= 2; });
                SelfTest.Check(cancelled == null && fake.CommandCount(EnfProtocol.CmdLogicStop) > stopsBefore,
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
                SelfTest.Check(pushRefused && fake.CommandCount(EnfProtocol.CmdLogicStop) > stopsBefore,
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
                SelfTest.Check(pushRefused,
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
                SelfTest.Check(missingFirst, "trigger transport: missing initial push events are refused");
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
                SelfTest.Check(stalled && fake.CommandCount(EnfProtocol.CmdLogicStop) > stopsBefore,
                    "trigger transport: post-trigger sample stall aborts the incomplete window and stops streaming");
            }
        }
    }
}
