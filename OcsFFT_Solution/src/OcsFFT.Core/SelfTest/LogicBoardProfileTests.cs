using System;
using System.Collections.Generic;
using System.IO;
using Enf.OcsFFT.Core.Capture;
using Enf.OcsFFT.Core.Channels;
using Enf.OcsFFT.Core.Devices;
using Enf.OcsFFT.Core.Signals;
using Enf.OcsFFT.Core.Signals.Decoders;

namespace Enf.OcsFFT.Core
{
    internal static class LogicBoardProfileTests
    {
        public static void Run()
        {
            SelfTestHost.Section("Logic Analyzer board profile and stored width");
            string[] pins = { "PH8", "PH9", "PH11", "PH12", "PH13", "PH14", "PH15" };
            bool pinsOk = true;
            for (int lane = 0; lane < pins.Length; lane++)
                pinsOk &= LogicLaws.BoardPinName(null, lane) == pins[lane];
            SelfTestHost.Check(pinsOk && LogicLaws.DetectedBoardLanes(null) == 7
                && LogicLaws.DetectedBoardGroups(null) == LogicLaws.GroupH,
                "LA profile: disconnected/default STM32 profile is seven Port H inputs and excludes PH10");

            bool lanesOk = !LogicLaws.BoardLaneExists(null, -1, 16)
                && !LogicLaws.BoardLaneExists(null, 16, 16);
            for (int lane = 0; lane < ChannelCatalog.DigitalInputCount; lane++)
            {
                lanesOk &= LogicLaws.BoardLaneExists(null, lane) == (lane < 7);
                lanesOk &= LogicLaws.BoardLaneExists(null, lane, 16) == (lane < 7);
                lanesOk &= LogicLaws.BoardLaneExists(null, lane, 3) == (lane < 3);
                lanesOk &= LogicLaws.LaneExists(lane) == (lane < 7);
            }
            SelfTestHost.Check(lanesOk && ChannelCatalog.DigitalInputCount == 16,
                "LA profile: file/synthetic width intersects the board, without reducing the 16-lane catalogue");

            var stale = new DeviceCapabilities
            {
                Model = "STM32H743 ENF",
                LaChannelCount = 16,
                LaSupportedGroups = LogicLaws.GroupBoth,
                LaPinNames = new List<string> { "PH8", "PH9", "PH11", "PH12", "PH13", "PH14", "PH15", "PD2" }
            };
            SelfTestHost.Check(LogicLaws.DetectedBoardLanes(stale) == 7
                && LogicLaws.DetectedBoardGroups(stale) == LogicLaws.GroupH
                && !LogicLaws.BoardLaneExists(stale, 7, 16)
                && LogicLaws.BoardPinName(stale, 7).IndexOf("PD", StringComparison.Ordinal) < 0
                && LogicLaws.BoardLaneName(stale, 7, 16).IndexOf("file/synth", StringComparison.Ordinal) < 0,
                "LA profile: stale STM32 count, groups and Port D labels cannot re-enable or mislabel D7");

            var conflict = new DeviceCapabilities
            {
                DeviceId = "ENF-H743", Model = "Future FPGA",
                LaChannelCount = 16, LaSupportedGroups = LogicLaws.GroupBoth
            };
            SelfTestHost.Check(LogicLaws.DetectedBoardLanes(conflict) == 7
                && LogicLaws.DetectedBoardGroups(conflict) == LogicLaws.GroupH,
                "LA profile: the known STM32 identity wins over a conflicting display model");

            var unknown = new DeviceCapabilities
            {
                Model = "", LaChannelCount = 16, LaSupportedGroups = LogicLaws.GroupBoth
            };
            SelfTestHost.Check(LogicLaws.DetectedBoardLanes(unknown) == 7
                && LogicLaws.DetectedBoardGroups(unknown) == LogicLaws.GroupH,
                "LA profile: an unidentified descriptor cannot enable retired lanes");

            var future = new DeviceCapabilities
            {
                Model = "Future FPGA",
                LaChannelCount = 16,
                LaSupportedGroups = LogicLaws.GroupBoth,
                LaPinNames = new List<string> { "FP0", "FP1", "FP2", "FP3", "FP4", "FP5", "FP6", "FP7", "FP8", "FP9", "FP10", "FP11", "FP12", "FP13", "FP14", "FP15" }
            };
            SelfTestHost.Check(LogicLaws.DetectedBoardLanes(future) == 16
                && LogicLaws.DetectedBoardGroups(future) == LogicLaws.GroupBoth
                && LogicLaws.BoardLaneExists(future, 15, 16)
                && !LogicLaws.BoardLaneExists(future, 7, 7)
                && LogicLaws.BoardPinName(future, 15) == "FP15",
                "LA profile: an explicitly wider future board can use 16 lanes, but a narrower file still limits it");
            var futureSingleGroup = new DeviceCapabilities
            {
                Model = "Future FPGA single group", LaChannelCount = 16,
                LaSupportedGroups = LogicLaws.GroupH
            };
            SelfTestHost.Check(LogicLaws.CaptureLaneExtent(null, LogicLaws.GroupH) == 7
                && LogicLaws.CaptureLaneExtent(null, LogicLaws.GroupBoth) == 0
                && LogicLaws.CaptureLaneExtent(future, LogicLaws.GroupBoth) == 16
                && LogicLaws.CaptureLaneExtent(future, LogicLaws.GroupH) == 0
                && LogicLaws.CaptureLaneExtent(futureSingleGroup, LogicLaws.GroupH) == 16,
                "LA capture width: full descriptors retain 16 lanes; unknown partial topology is refused");
            var futureNarrow = new DeviceCapabilities
            {
                Model = "Future 8-lane board", LaChannelCount = 8,
                LaSupportedGroups = LogicLaws.GroupBoth
            };
            SelfTestHost.Check(LogicLaws.CaptureLaneExtent(futureNarrow, LogicLaws.GroupBoth) == 8
                && LogicLaws.CaptureLaneExtent(futureNarrow, LogicLaws.GroupH) == 0
                && LogicLaws.CaptureLaneExtent(futureNarrow, LogicLaws.GroupD) == 0
                && LogicLaws.DescribeBoardLaCapability(futureNarrow).Contains("Advertised board profile")
                && !LogicLaws.DescribeBoardLaCapability(futureNarrow).Contains("FPGA"),
                "LA capture width: even a narrower future descriptor must not guess group topology");

            var mixedWords = new uint[240];
            for (int i = 0; i < mixedWords.Length; i++)
            {
                if ((i % 20) < 10) mixedWords[i] |= (1u << 15) | 1u;
            }
            var stored = new LogicCapture(mixedWords, 1000000.0, 16);
            var visible = new bool[16];
            visible[0] = true;
            List<ProtocolGuess> allGuesses = ProtocolAutoDetect.Detect(stored);
            List<ProtocolGuess> visibleGuesses = ProtocolAutoDetect.Detect(stored, visible);
            bool highSeenWithoutMask = false, lowSeenWithMask = false, highSeenWithMask = false;
            foreach (ProtocolGuess guess in allGuesses)
                if (guess.Protocol == "PWM" && (int)guess.Suggested["lane"] == 15) highSeenWithoutMask = true;
            foreach (ProtocolGuess guess in visibleGuesses)
            {
                if (guess.Protocol == "PWM" && (int)guess.Suggested["lane"] == 0) lowSeenWithMask = true;
                if (guess.Summary.Contains("D15")) highSeenWithMask = true;
            }
            SelfTestHost.Check(highSeenWithoutMask && lowSeenWithMask && !highSeenWithMask
                && ProtocolAutoDetect.Detect(stored, new bool[0]).Count == 0
                && stored.Words[0] == ((1u << 15) | 1u),
                "LA profile: protocol auto-detect ignores disabled/high lanes without modifying raw words");

            var activity = new ActivityDecoder();
            DecoderResult activityRows = activity.Decode(stored, new DecoderConfig(), visible);
            var focusedHigh = new DecoderConfig();
            focusedHigh.MapPin(ActivityDecoder.FocusPin, 15);
            DecoderResult hiddenFocus = activity.Decode(stored, focusedHigh, visible);
            SelfTestHost.Check(activityRows.Rows.Count == 1 && activityRows.Rows[0].Text.StartsWith("D0:")
                && activityRows.Annotations.Count == 1 && activityRows.Annotations[0].Lane == 0
                && !string.IsNullOrEmpty(hiddenFocus.Error) && stored.Words[0] == ((1u << 15) | 1u),
                "LA activity: a pinless scan and explicit focus cannot read disabled high lanes");

            var bus = new ParallelBusDecoder();
            var busConfig = new DecoderConfig();
            busConfig.MapPin(ParallelBusDecoder.D0Pin, 6);
            busConfig.SetOption(ParallelBusDecoder.WidthOption, "2");
            var portH = new bool[16];
            for (int lane = 0; lane < 7; lane++) portH[lane] = true;
            DecoderResult busOff = bus.Decode(stored, busConfig, portH);
            busConfig.SetOption(ParallelBusDecoder.WidthOption, "1");
            DecoderResult busOn = bus.Decode(stored, busConfig, portH);
            SelfTestHost.Check(!string.IsNullOrEmpty(busOff.Error) && busOff.Error.Contains("D7")
                && busOn.Error == null && busOn.Rows.Count > 0,
                "LA parallel bus: every consecutive data lane must be enabled, not just d0");

            bool zeroRefused = false;
            try { LogicBlock.BuildConfig(1000000, 1024, 0, 0, 0, LogicLaws.GroupH, false, 0); }
            catch (ArgumentOutOfRangeException) { zeroRefused = true; }
            byte[] sevenLaneConfig = LogicBlock.BuildConfig(1000000, 1024, 0, 0, 0,
                LogicLaws.GroupH, false, 0x007F);
            SelfTestHost.Check(zeroRefused && sevenLaneConfig.Length == 29
                && sevenLaneConfig[25] == 0x5A && sevenLaneConfig[26] == 2
                && sevenLaneConfig[27] == 0x7F && sevenLaneConfig[28] == 0,
                "LA wire mask: zero is refused and the 7-lane mask is encoded explicitly");
            byte[] allLaneConfig = LogicBlock.BuildConfig(1000000, 1024, 0, 0, 0,
                LogicLaws.GroupBoth, false, 0xFFFF);
            byte[] legacyConfig = LogicBlock.BuildConfig(1000000, 1024, 0, 0, 0,
                LogicLaws.GroupBoth, false);
            SelfTestHost.Check(allLaneConfig.Length == legacyConfig.Length + 4
                && allLaneConfig[25] == 0x5A && allLaneConfig[26] == 2
                && allLaneConfig[27] == 0xFF && allLaneConfig[28] == 0xFF,
                "LA wire mask: explicit all-lanes resets sticky masks while legacy frames stay canonical");

            uint packedPull = LogicBlock.PackPullConfig(new[] {
                LogicPullMode.Floating, LogicPullMode.PullUp, LogicPullMode.PullDown, LogicPullMode.Floating,
                LogicPullMode.PullUp, LogicPullMode.PullDown, LogicPullMode.PullUp
            });
            SelfTestHost.Check(packedPull == 0x1924u
                && LogicBlock.UnpackPullMode(packedPull, 1) == LogicPullMode.PullUp
                && LogicBlock.UnpackPullMode(packedPull, 2) == LogicPullMode.PullDown
                && LogicBlock.UnpackPullMode(packedPull, 6) == LogicPullMode.PullUp,
                "LA pull bias: PackPullConfig and UnpackPullMode preserve 2-bit per-lane PUPDR settings");
            bool reservedPullRefused = false;
            try { LogicBlock.BuildConfig(1000000, 1024, 0, 0, 0, LogicLaws.GroupH, false, 0x7F, 0x03u); }
            catch (ArgumentOutOfRangeException) { reservedPullRefused = true; }
            byte[] pullConfigFrame = LogicBlock.BuildConfig(1000000, 1024, 0, 0, 0,
                LogicLaws.GroupH, false, 0x7F, packedPull);
            byte[] forcedZeroPullFrame = LogicBlock.BuildConfig(1000000, 1024, 0, 0, 0,
                LogicLaws.GroupH, false, 0x7F, 0u, true);
            byte[] omittedZeroPullFrame = LogicBlock.BuildConfig(1000000, 1024, 0, 0, 0,
                LogicLaws.GroupH, false, 0x7F, 0u, false);
            SelfTestHost.Check(reservedPullRefused
                && omittedZeroPullFrame.Length == 29
                && pullConfigFrame.Length == 35
                && pullConfigFrame[29] == 0x5F && pullConfigFrame[30] == 4
                && pullConfigFrame[31] == 0x24 && pullConfigFrame[32] == 0x19
                && pullConfigFrame[33] == 0 && pullConfigFrame[34] == 0
                && forcedZeroPullFrame.Length == 35 && forcedZeroPullFrame[29] == 0x5F
                && forcedZeroPullFrame[31] == 0 && forcedZeroPullFrame[34] == 0,
                "LA pull bias: TLV 0x5F encodes PUPDR bias, rejects reserved 0b11, and resets to 0 when forced");

            var scratchEdges = new int[16];
            var seamTestWords = new uint[] { 0x00u, 0x03u, 0x02u, 0x01u, 0x00u, 0x05u };
            int[] allocEdges = LogicFilter.EdgesOfAll(seamTestWords, 7, 0, 0, new[] { 3 });
            LogicFilter.EdgesOfAllInto(seamTestWords, 7, 0, 0, new[] { 3 }, scratchEdges);
            bool edgesMatch = true;
            for (int lane = 0; lane < 7; lane++) edgesMatch &= allocEdges[lane] == scratchEdges[lane];
            SelfTestHost.Check(edgesMatch && scratchEdges[0] == 4 && scratchEdges[1] == 1 && scratchEdges[2] == 1
                && LogicFilter.EdgesOf(seamTestWords, 0, 0, 0, new[] { 3 }) == 4,
                "LA edge counter: zero-allocation EdgesOfAllInto matches EdgesOfAll across seams");

            string csvPath = Path.Combine(Path.GetTempPath(), "ocsfft-la-mask-" + Guid.NewGuid().ToString("N") + ".csv");
            try
            {
                var exportWords = new uint[] { 0x8001u, 0x0001u, 0x8000u, 0x0000u };
                var exportCapture = new LogicCapture(exportWords, 1000000.0, 16);
                var onlyD0 = new bool[16];
                onlyD0[0] = true;
                int selectedRows = LogicCsvExport.SaveRunLength(csvPath, exportCapture, onlyD0);
                string[] lines = File.ReadAllLines(csvPath);
                var data = new List<string>();
                foreach (string line in lines)
                    if (line.Length > 0 && char.IsDigit(line[0])) data.Add(line);
                string vcd = VcdExport.Export(exportCapture, onlyD0);
                SelfTestHost.Check(selectedRows == 2 && data.Count == 2
                    && data[0] == "0,0,1,1" && data[1] == "2,0.000002,0,0"
                    && vcd.IndexOf(" D15 ", StringComparison.Ordinal) < 0
                    && vcd.IndexOf("#1\n", StringComparison.Ordinal) < 0
                    && vcd.IndexOf("#2\n", StringComparison.Ordinal) >= 0
                    && exportWords[0] == 0x8001u && exportWords[2] == 0x8000u,
                    "LA export: CSV words and VCD timestamps exclude hidden changes without altering stored data");
                SelfTestHost.Check(LogicCsvExport.SaveRunLength(csvPath, exportCapture, new bool[0]) == 1
                    && LogicLaws.ExportWordMask(new bool[0], 16) == 0u
                    && LogicLaws.ExportWordMask(null, 16) == uint.MaxValue,
                    "LA export: short masks fail closed; null retains the legacy full-word API");

                var onlyD15 = new bool[16];
                onlyD15[15] = true;
                int futureRows = LaneMeasurementExport.Save(csvPath, exportCapture, onlyD15, 16, future);
                string futureCsv = File.ReadAllText(csvPath);
                SelfTestHost.Check(futureRows == 1 && futureCsv.IndexOf("15,FP15,", StringComparison.Ordinal) >= 0,
                    "LA export: a future wider board's pin names survive the 16-lane measurement path");
            }
            finally { if (File.Exists(csvPath)) File.Delete(csvPath); }

            string path = Path.Combine(Path.GetTempPath(), "ocsfft-la-width-" + Guid.NewGuid().ToString("N") + ".enfla");
            try
            {
                var doc = new LaSessionDocument
                {
                    SampleRateHz = 1000000,
                    LaneCount = 16,
                    Words = new uint[] { 0x00008080u, 0x0000FFFFu, 0x00000040u },
                    SegmentStarts = new int[] { 2 },
                    WordsAreUnfiltered = true
                };
                doc.Config["lane.15.enabled"] = true;
                LaSessionFile.Save(path, doc);
                LaSessionDocument read = LaSessionFile.Load(path);
                SelfTestHost.Check(read.LaneCount == 16 && read.Words.Length == 3
                    && read.Words[0] == 0x00008080u && read.Words[1] == 0x0000FFFFu
                    && read.SegmentStarts.Length == 1 && read.SegmentStarts[0] == 2
                    && read.WordsAreUnfiltered && read.Config.ContainsKey("lane.15.enabled"),
                    "LA profile: a 16-lane session retains raw high bits, seams and opaque settings");
            }
            finally
            {
                if (File.Exists(path)) File.Delete(path);
                if (File.Exists(path + ".tmp")) File.Delete(path + ".tmp");
            }
        }
    }
}
