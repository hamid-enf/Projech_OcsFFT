// =====================================================================
// ENF OcsFFT — Transport / EnfDeviceSelfTest.cs
// ---------------------------------------------------------------------------
// R248 (P1 UI, phase 2): the ENF device backend, end-to-end against a
// scripted FAKE board — the C# sibling of the Python benchsim. The fake
// is an ITransport that decodes ENF-CTL frames (EnfProtocol.TryDecodeFrame)
// and answers on a direct datagram source, exactly the way the real board
// does: commands in on serial, EVERYTHING back on the currently-selected
// stream path — including control responses. The scenario scripts mirror
// the proven board rounds:
//
//   * Open: blind STOP (a leftover session) -> SET_NET (aim the stream
//     at this PC — the bench default 192.168.137.1:50000) -> PING ->
//     GET_INFO -> caps -> optional SET_STREAM_TRANSPORT
//   * Configure: the SET frame's PAYLOAD must be the golden bytes; the
//     echo is verified by checksum AND values; a corrupted echo refuses
//   * Start/Stop: sid capture, finals reconciliation, the idle no-op
//   * Data: golden ramp datagrams -> volts frames in index order; a dseq
//     gap is counted; STATS is surfaced
//   * Close: the blind STOP always goes out, even from Idle
//   * Unreachable: a silent board makes Open throw (never hang)
//
// Registered via SelfTestHost.RegisterExternal (Core never references
// Transport; the runners compose).
// =====================================================================

using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Text;
using Enf.OcsFFT.Core.Capture;
using Enf.OcsFFT.Core.Acquisition;
using System.Threading;
using Enf.OcsFFT.Core;
using Enf.OcsFFT.Core.Calibration;
using Enf.OcsFFT.Core.Devices;
using Enf.OcsFFT.Core.Signals;

namespace Enf.OcsFFT.Transport
{
    public static class EnfDeviceSelfTest
    {
        internal static void CheckLaProfileDescriptors()
        {
            byte[] staleInfo = EnfTestBytes.Concat(
                EnfProtocol.Tlv(EnfProtocol.TagBoardId, Encoding.ASCII.GetBytes("ENF-H743")),
                EnfProtocol.Tlv(EnfProtocol.TagLaCount, new byte[] { 16 }),
                EnfProtocol.Tlv(EnfProtocol.TagLaGroups, new byte[] { 3 }));
            DeviceCapabilities stale = EnfDevice.BuildCapabilities(staleInfo, "test");
            SelfTestHost.Check(LogicLaws.DetectedBoardLanes(stale) == 7
                && LogicLaws.DetectedBoardGroups(stale) == LogicLaws.GroupH,
                "GET_INFO: legacy STM32 descriptor cannot reactivate retired Port D");

            byte[] futureInfo = EnfTestBytes.Concat(
                EnfProtocol.Tlv(EnfProtocol.TagBoardId, Encoding.ASCII.GetBytes("FPGA-TEST")),
                EnfProtocol.Tlv(EnfProtocol.TagModelName, Encoding.ASCII.GetBytes("Future FPGA")),
                EnfProtocol.Tlv(EnfProtocol.TagLaCount, new byte[] { 16 }),
                EnfProtocol.Tlv(EnfProtocol.TagLaGroups, new byte[] { 3 }),
                EnfProtocol.Tlv(EnfProtocol.TagLaPinNames, Encoding.ASCII.GetBytes(
                    "FP0\0FP1\0FP2\0FP3\0FP4\0FP5\0FP6\0FP7\0FP8\0FP9\0FP10\0FP11\0FP12\0FP13\0FP14\0FP15")));
            DeviceCapabilities future = EnfDevice.BuildCapabilities(futureInfo, "test");
            SelfTestHost.Check(LogicLaws.DetectedBoardLanes(future) == 16
                && LogicLaws.DetectedBoardGroups(future) == LogicLaws.GroupBoth
                && LogicLaws.BoardPinName(future, 15) == "FP15",
                "GET_INFO: an explicit future board retains its 16 lanes and its own pin names");

            byte[] unnamedInfo = EnfTestBytes.Concat(
                EnfProtocol.Tlv(EnfProtocol.TagBoardId, Encoding.ASCII.GetBytes("FPGA-NO-PINS")),
                EnfProtocol.Tlv(EnfProtocol.TagLaCount, new byte[] { 16 }),
                EnfProtocol.Tlv(EnfProtocol.TagLaGroups, new byte[] { 3 }));
            DeviceCapabilities unnamed = EnfDevice.BuildCapabilities(unnamedInfo, "test");
            SelfTestHost.Check(LogicLaws.BoardPinName(unnamed, 0) == "D0"
                && LogicLaws.BoardPinName(unnamed, 15) == "D15",
                "GET_INFO: a future board without pin names never inherits STM32 pins");

            var futureBoard = new FakeEnfBoard
            {
                BoardId = "FPGA-TEST",
                BoardModel = "Future FPGA",
                LogicCount = 16,
                LogicGroups = 3,
                LogicPinNames = "FP0\0FP1\0FP2\0FP3\0FP4\0FP5\0FP6\0FP7\0FP8\0FP9\0FP10\0FP11\0FP12\0FP13\0FP14\0FP15"
            };
            using (var device = new EnfDevice(futureBoard, futureBoard.Source, null))
            {
                device.Open();
                SelfTestHost.Check(device.State == DeviceState.Idle
                    && LogicLaws.DetectedBoardLanes(device.Capabilities) == 16
                    && LogicLaws.BoardPinName(device.Capabilities, 15) == "FP15",
                    "GET_INFO: fake-board Open publishes the explicit future LA descriptor");
                device.SetLogic(1000000, 1024, 0, 0, 0, LogicLaws.GroupBoth, 0x0001);
                bool subsetApplied = futureBoard.LogicLaneMask == 0x0001;
                device.SetLogic(1000000, 1024, 0, 0, 0, LogicLaws.GroupBoth, 0xFFFF);
                SelfTestHost.Check(subsetApplied && futureBoard.LogicLaneMask == 0xFFFF,
                    "SET_LOGIC: explicit all-lanes mask resets a previously selected subset");
            }
        }

        /// <summary>R760: the rate guard must answer "what is the highest rate
        /// THIS configuration can deliver, and which wall binds?" -- not
        /// silently lower the pace and leave the dial at 5.00 MS/s.
        ///
        /// The run that prompted this asked 5.00 MS/s at 16-bit on two
        /// channels. The app clamped the ADC to 1.80 MS/s and reported
        /// cfg=2ch/5000k beside clamp=1.80MS/s, so every other subsystem kept
        /// believing 5.00; the board then discarded 248,234,133 of the
        /// 1,222,335,061 samples it converted (20.3 %) inside its own pool,
        /// and the display was fed a stream with 44,037 holes in 407 s.
        /// </summary>
        internal static void CheckR760DialRateGuard()
        {
            const long budgetBytes = 10000000L;   // the 100 Mbit wire
            const byte raw = EnfProtocol.TmRaw;
            const double phz = 1.0e15;            // a representable probe ceiling

            // This is a synthetic Rev-Y/36 MHz scenario: at that silicon
            // clock the ADC ceiling is 3.6 MS/s and the two-channel 100 Mbit
            // link ceiling (~2.456 MS/s) is the active constraint. The table
            // deliberately defaults to a conservative 18 MHz until a board
            // reports its revision, so pin the revision for this pure law
            // test and restore process-wide state afterwards.
            uint previousRevision = AdcSampleTimeTable.SiliconRevisionId;
            AdcSampleTimeTable.SetSiliconRevision(AdcSampleTimeTable.RevisionIdY);
            try
            {
                // 16-bit RAW on two channels: the LINK is the wall, not the ADC.
                double silicon16 = AdcSampleTimeTable.MaxRateHz(15, 16);
                double link16x2 = EnfStreamLimits.MaxStartSampleRateHz(2, phz, raw, 1, 16, false, budgetBytes);
                SelfTestHost.Check(Math.Abs(silicon16 - 3.6e6) < 1.0
                    && link16x2 > 2.4e6 && link16x2 < 2.6e6,
                    "R760 guard: 16-bit on two channels is LINK-bound ("
                    + (link16x2 / 1e6).ToString("F3", CultureInfo.InvariantCulture)
                    + " MS/s) even though the ADC alone reaches "
                    + (silicon16 / 1e6).ToString("F3", CultureInfo.InvariantCulture)
                    + " MS/s -- a refusal must name the LINK, not the ADC");
    
                // The reported request is above BOTH walls.
                SelfTestHost.Check(5.0e6 > link16x2 && 5.0e6 > silicon16,
                    "R760 guard: 16-bit / 2 ch / 5.00 MS/s is above BOTH walls -- the run that produced 248 M board-side drops must be refused, not clamped");
    
                // One channel at 16-bit: the SILICON becomes the wall.
                double link16x1 = EnfStreamLimits.MaxStartSampleRateHz(1, phz, raw, 1, 16, false, budgetBytes);
                SelfTestHost.Check(link16x1 >= silicon16 - 1.0
                    && link16x1 < 5.0e6,
                    "R760 guard: at 16-bit on ONE channel the link stops binding ("
                    + (link16x1 / 1e6).ToString("F3", CultureInfo.InvariantCulture)
                    + " MS/s offered against the ADC's "
                    + (silicon16 / 1e6).ToString("F3", CultureInfo.InvariantCulture)
                    + ") -- the refusal text must change with the configuration");
    
                // 8-bit on two channels moves the wall again: 4.00 is legal,
                // 5.00 is not. A fixed "5 M is impossible" rule would wrongly
                // allow it; a pure ADC rule would wrongly refuse 4.00.
                double link8x2 = EnfStreamLimits.MaxStartSampleRateHz(2, phz, raw, 1, 8, false, budgetBytes);
                SelfTestHost.Check(link8x2 > 4.4e6 && link8x2 < 5.0e6
                    && !(4.0e6 > link8x2) && 5.0e6 > link8x2,
                    "R760 guard: 8-bit / 2 ch reaches "
                    + (link8x2 / 1e6).ToString("F3", CultureInfo.InvariantCulture)
                    + " MS/s -- 4.00 is allowed and 5.00 is refused, so the guard follows the CONFIGURATION and not a fixed ceiling");
    
                // MaxStartSampleRateHz does `long hi = (long)capped`. A double
                // outside long's range converts to an UNSPECIFIED value in
                // unchecked C#, which makes the binary search answer 0 -- i.e.
                // "the link binds at zero". Pin the representable ceiling.
                double link8x1 = EnfStreamLimits.MaxStartSampleRateHz(1, phz, raw, 1, 8, false, budgetBytes);
                SelfTestHost.Check(link8x1 > 8.0e6 && link8x1 < 11.0e6,
                    "R760 guard: the 1e15 Hz probe ceiling is representable and the link search answers "
                    + (link8x1 / 1e6).ToString("F3", CultureInfo.InvariantCulture)
                    + " MS/s for 8-bit / 1 ch -- a double outside long's range would silently return 0");
                }
            finally
            {
                if (previousRevision == 0)
                    AdcSampleTimeTable.ResetSiliconRevision();
                else
                    AdcSampleTimeTable.SetSiliconRevision(previousRevision);
            }
        }

        internal static void CheckB3LinkBudgetAndStartFault()
        {
            SelfTestHost.Check(EnfStreamLimits.FitsLinkBudget(3600000.0, 1, EnfProtocol.TmRaw, 1, 16, false, 10000000L),
                "B3 link budget: 1 ch x 3.6 MS/s 16-bit RAW fits 10 MB/s Ethernet wire budget");
            SelfTestHost.Check(EnfStreamLimits.FitsLinkBudget(6000000.0, 1, EnfProtocol.TmRaw, 1, 8, false, 10000000L),
                "B3 link budget: 1 ch x 6.0 MS/s 8-bit RAW fits 10 MB/s Ethernet wire budget");
            SelfTestHost.Check(!EnfStreamLimits.FitsLinkBudget(2000000.0, 3, EnfProtocol.TmRaw, 1),
                "B3 link budget: 3 ch x 2 MS/s 16-bit RAW exceeds 10 MB/s Ethernet wire budget");
            SelfTestHost.Check(EnfStreamLimits.FitsLinkBudget(2000000.0, 3, EnfProtocol.TmMinmax, 4),
                "B3 link budget: 3 ch x 2 MS/s MINMAX/4 fits 10 MB/s Ethernet wire budget");

            byte[] v2Link = new byte[20];
            v2Link[0] = (byte)'A'; v2Link[1] = (byte)'S'; v2Link[2] = 2; v2Link[3] = 0x8D;
            v2Link[5] = 16; v2Link[6] = 0xFF;
            string msg = EnfDevice.FormatStartFault(v2Link);
            SelfTestHost.Check(msg.Contains("100 Mbit Ethernet link budget") && msg.Contains("16-bit"),
                "B3 START fault v2: 0x8D decodes link-budget refusal explicitly", msg);
            v2Link[3] = 0x84;
            SelfTestHost.Check(EnfDevice.FormatStartFault(v2Link).Contains("previous engine freeze failed")
                && !EnfDevice.FormatStartFault(v2Link).Contains("already streaming"),
                "START BUSY 0x05/0x84 is a failed STOP, not a streaming rate or already-running diagnosis");
            v2Link[3] = 0x88;
            SelfTestHost.Check(EnfDevice.FormatStartFault(v2Link).Contains("unpaired 64-bit engine"),
                "START v2 substage 0x88 follows the firmware header, not the previous shifted host mapping");

            // A 3 MS/s 8-bit Scope STOP that the board refuses must not
            // be mistaken for a successfully idle acquisition. The next
            // Configure requests a confirmed STOP before changing the old
            // mode/K, then START runs exactly once. A still-refused STOP
            // allows neither a new config nor a blind START.
            using (var stopBoard = new FakeEnfBoard())
            using (var stopDevice = new EnfDevice(stopBoard, stopBoard.Source, null))
            {
                stopDevice.Open();
                var stopReq = new AcquisitionRequest { SampleRateHz = 3000000,
                    ResolutionBits = 8, SampleTimeCyclesX10 = 15 };
                stopReq.Channels.Add(new ChannelRequest { ChannelId = "CH1" });
                stopDevice.Configure(stopReq);
                stopDevice.Start();
                stopBoard.AcqStopStatus = EnfProtocol.StBusy;
                bool firstStopFailed = false;
                try { stopDevice.Stop(); }
                catch (InvalidOperationException) { firstStopFailed = true; }
                int startsBefore = stopBoard.CommandCount(EnfProtocol.CmdStart);
                int configsBefore = stopBoard.CommandCount(EnfProtocol.CmdSetAcqConfig);
                bool recoveryRefused = false;
                try { stopDevice.Configure(stopReq); }
                catch (InvalidOperationException ex)
                { recoveryRefused = ex.Message.Contains("recovery STOP"); }
                bool noUnsafeStart = startsBefore == stopBoard.CommandCount(EnfProtocol.CmdStart)
                    && configsBefore == stopBoard.CommandCount(EnfProtocol.CmdSetAcqConfig);
                stopBoard.AcqStopStatus = EnfProtocol.StOk;
                stopDevice.Configure(stopReq);
                stopDevice.Start();
                bool restarted = stopDevice.State == DeviceState.Streaming
                    && stopBoard.CommandCount(EnfProtocol.CmdStart) == startsBefore + 1;
                stopDevice.Stop();
                stopDevice.Configure(stopReq);
                stopDevice.Start();
                stopDevice.Stop();
                SelfTestHost.Check(firstStopFailed && recoveryRefused && noUnsafeStart && restarted
                    && stopDevice.State == DeviceState.Idle
                    && stopBoard.CommandCount(EnfProtocol.CmdStart) == startsBefore + 2,
                    "Scope 8-bit 3 MS/s Stop/Run: failed STOP blocks new config until ACKed recovery; subsequent normal STOP/Run also works");
            }
            using (var busyBoard = new FakeEnfBoard())
            using (var busyDevice = new EnfDevice(busyBoard, busyBoard.Source, null))
            {
                busyDevice.Open();
                var req = new AcquisitionRequest { SampleRateHz = 3000000,
                    ResolutionBits = 8, SampleTimeCyclesX10 = 15 };
                req.Channels.Add(new ChannelRequest { ChannelId = "CH1" });
                busyDevice.Configure(req);
                var fault = new byte[20];
                fault[0] = (byte)'A'; fault[1] = (byte)'S'; fault[2] = 2;
                fault[3] = 0x84; fault[5] = 8; fault[6] = 0xFF;
                busyBoard.AcqStartStatus = EnfProtocol.StBusy;
                busyBoard.AcqStartFaultBody = fault;
                bool namedStop = false;
                try { busyDevice.Start(); }
                catch (InvalidOperationException ex)
                { namedStop = ex.Message.Contains("previous engine freeze failed")
                    && !ex.Message.Contains("busy (streaming?)"); }
                SelfTestHost.Check(namedStop,
                    "Scope START status 0x05 surfaces firmware freeze substage instead of generic busy streaming");
            }

            using (var fake = new FakeEnfBoard())
            using (var dev = new EnfDevice(fake, fake.Source, null))
            {
                dev.Open();
                byte[] pl1, pl2;
                byte seq1, seq2;
                // A fake board with no reported MCU revision must obey the
                // conservative 18 MHz / (1.5 + 4.5) = 3 MS/s SAR ceiling.
                var req1 = new AcquisitionRequest { SampleRateHz = 3000000, ResolutionBits = 8, SampleTimeCyclesX10 = 15 };
                req1.Channels.Add(new ChannelRequest { ChannelId = "CH1" });
                dev.Configure(req1);
                bool mask1Ok = fake.LastPayloadOf(EnfProtocol.CmdSetAcqConfig, out pl1, out seq1)
                    && pl1 != null && pl1.Length >= 3 && pl1[0] == 0x10 && pl1[2] == 0x01;

                var req2Fail = new AcquisitionRequest { SampleRateHz = 6000000, ResolutionBits = 8, SampleTimeCyclesX10 = 15 };
                req2Fail.Channels.Add(new ChannelRequest { ChannelId = "CH1" });
                req2Fail.Channels.Add(new ChannelRequest { ChannelId = "CH2" });
                bool dual6mRefused = false;
                try { dev.Configure(req2Fail); }
                catch (ArgumentException) { dual6mRefused = true; }

                var req2Ok = new AcquisitionRequest { SampleRateHz = 3000000, ResolutionBits = 8, SampleTimeCyclesX10 = 15 };
                req2Ok.Channels.Add(new ChannelRequest { ChannelId = "CH1" });
                req2Ok.Channels.Add(new ChannelRequest { ChannelId = "CH2" });
                dev.Configure(req2Ok);
                bool mask2Ok = fake.LastPayloadOf(EnfProtocol.CmdSetAcqConfig, out pl2, out seq2)
                    && pl2 != null && pl2.Length >= 3 && pl2[0] == 0x10 && pl2[2] == 0x03;

                var req3Minmax = new AcquisitionRequest { SampleRateHz = 1500000, ResolutionBits = 16, SampleTimeCyclesX10 = 15 };
                req3Minmax.Channels.Add(new ChannelRequest { ChannelId = "CH1" });
                req3Minmax.Channels.Add(new ChannelRequest { ChannelId = "CH2" });
                req3Minmax.Channels.Add(new ChannelRequest { ChannelId = "CH3" });
                dev.Configure(req3Minmax, EnfProtocol.TmMinmax, 4);

                SelfTestHost.Check(mask1Ok && dual6mRefused && mask2Ok,
                    "Unknown-revision ADC ceiling: 1 or 2 ch @ 3 MS/s 8b pass; 2 ch @ 6 MS/s 8b refused before arming");
            }

            // The production firmware announces STM32H743IIT6, not the
            // synthetic ENF-H743 fixture ID. Verify the real identity's TLV,
            // ceiling and echoed SMP; the missing match caused START 0x03.
            using (var actualId = new FakeEnfBoard { BoardId = "STM32H743IIT6" })
            using (var devActual = new EnfDevice(actualId, actualId.Source, null))
            {
                devActual.Open();
                var req = new AcquisitionRequest { SampleRateHz = 1000000, ResolutionBits = 16, SampleTimeCyclesX10 = 85 };
                req.Channels.Add(new ChannelRequest { ChannelId = "CH1" });
                devActual.Configure(req);
                byte[] set; byte seq; byte[] smp; List<KeyValuePair<byte, byte[]>> tlvs;
                bool carriesSmp = actualId.LastPayloadOf(EnfProtocol.CmdSetAcqConfig, out set, out seq)
                    && EnfProtocol.TryParseTlvs(set, 0, set.Length, out tlvs)
                    && EnfProtocol.TryFindTlv(tlvs, EnfProtocol.TagSampleTime, out smp)
                    && smp.Length == 2 && smp[0] == 85 && smp[1] == 0;
                SelfTestHost.Check(AdcSampleTimeTable.IsKnownEnfH743(devActual.Capabilities)
                    && carriesSmp && devActual.SampleTimeControlSupported == true,
                    "Production STM32H743IIT6 GET_INFO owns H7 SMP: SET carries 8.5 c and verifies its echo");
                bool refused = false;
                try
                {
                    var over = new AcquisitionRequest { SampleRateHz = 3000000, ResolutionBits = 16, SampleTimeCyclesX10 = 15 };
                    over.Channels.Add(new ChannelRequest { ChannelId = "CH1" });
                    devActual.Configure(over);
                }
                catch (ArgumentException ex) { refused = ex.Message.Contains("1800000"); }
                SelfTestHost.Check(refused,
                    "Production STM32 Rev unknown: 16-bit 3 MS/s even at 1.5 c exceeds conservative 1.8 MS/s ceiling before START");
            }
            using (var revY = new FakeEnfBoard { BoardId = "STM32H743IIT6", SiliconRevision = AdcSampleTimeTable.RevisionIdY })
            using (var devY = new EnfDevice(revY, revY.Source, null))
            {
                devY.Open();
                var fast = new AcquisitionRequest { SampleRateHz = 3000000, ResolutionBits = 16, SampleTimeCyclesX10 = 25 };
                fast.Channels.Add(new ChannelRequest { ChannelId = "CH1" });
                devY.Configure(fast);
                SelfTestHost.Check(AdcSampleTimeTable.EffectiveKernelHz == 36000000
                    && devY.State == DeviceState.Armed && devY.SampleTimeControlSupported == true,
                    "Rev Y GET_INFO before first START: single-channel 3 MS/s 16-bit 2.5 c configures (3.27 MS/s conversion ceiling)");
            }
            using (var revV = new FakeEnfBoard { BoardId = "STM32H743IIT6", SiliconRevision = 0x2003u })
            using (var devV = new EnfDevice(revV, revV.Source, null))
            {
                devV.Open();
                bool refused = false;
                try
                {
                    var fast = new AcquisitionRequest { SampleRateHz = 3000000, ResolutionBits = 16, SampleTimeCyclesX10 = 15 };
                    fast.Channels.Add(new ChannelRequest { ChannelId = "CH1" });
                    devV.Configure(fast);
                }
                catch (ArgumentException ex) { refused = ex.Message.Contains("1800000"); }
                SelfTestHost.Check(refused && AdcSampleTimeTable.EffectiveKernelHz == 18000000,
                    "Rev V GET_INFO resets prior Rev Y: 3 MS/s 16-bit impossible even with shortest H7 aperture");
            }
            // Future 480 Mbps USB / external ADC board: GET_INFO TagLinkBudgetBps (0x49)
            // lifts the wire budget to 40 MB/s and non-STM32 board ID unlocks > 6 MS/s up to 24 MS/s.
            using (var fakeUsb = new FakeEnfBoard { BoardId = "FPGA-USB2", BoardModel = "Future USB2 ADC", LinkBudgetBps = 40000000u, SiliconRevision = AdcSampleTimeTable.RevisionIdY })
            using (var devUsb = new EnfDevice(fakeUsb, fakeUsb.Source, null))
            {
                devUsb.Open();
                var reqFast = new AcquisitionRequest { SampleRateHz = 16000000, ResolutionBits = 16, SampleTimeCyclesX10 = 15 };
                reqFast.Channels.Add(new ChannelRequest { ChannelId = "CH1" });
                devUsb.Configure(reqFast);
                byte[] fpgaSet; byte fpgaSeq;
                List<KeyValuePair<byte, byte[]>> fpgaTlvs;
                byte[] unwantedSmp;
                bool noH7Tag = fakeUsb.LastPayloadOf(EnfProtocol.CmdSetAcqConfig, out fpgaSet, out fpgaSeq)
                    && EnfProtocol.TryParseTlvs(fpgaSet, 0, fpgaSet.Length, out fpgaTlvs)
                    && !EnfProtocol.TryFindTlv(fpgaTlvs, EnfProtocol.TagSampleTime, out unwantedSmp);
                SelfTestHost.Check(devUsb.Capabilities.LinkBudgetBytesPerSecond == 40000000L
                    && AdcSampleTimeTable.SiliconRevisionId == 0 // never trust an FPGA's H7-shaped tag
                    && devUsb.Capabilities.MaxSampleRateHz == 24000000.0
                    && devUsb.State == DeviceState.Armed && noH7Tag
                    && devUsb.EchoedAcqSummary.IndexOf(" c", StringComparison.Ordinal) < 0,
                    "Future FPGA/external ADC: 16 MS/s allowed, no STM32 SMP TLV or H7 readout");
            }
            using (var oldFlash = new FakeEnfBoard { OmitSampleTimeEcho = true })
            using (var devOld = new EnfDevice(oldFlash, oldFlash.Source, null))
            {
                devOld.Open();
                var first = new AcquisitionRequest { SampleRateHz = 20000, SampleTimeCyclesX10 = 8105 };
                first.Channels.Add(new ChannelRequest { ChannelId = "CH1" });
                devOld.Configure(first);
                bool identified = devOld.SampleTimeControlSupported == false
                    && devOld.SampleTimeNotEchoed;
                var next = new AcquisitionRequest { SampleRateHz = 1000000, SampleTimeCyclesX10 = 8105 };
                next.Channels.Add(new ChannelRequest { ChannelId = "CH1" });
                devOld.Configure(next); // must use 8.5 c, not enforce stale 810.5 c
                SelfTestHost.Check(identified && devOld.State == DeviceState.Armed
                    && devOld.SampleTimeControlSupported == false
                    && devOld.EchoedAcqSummary.Contains("8.5 c")
                    && !devOld.SampleTimeNotEchoed,
                    "Old STM32 flash: missing SMP echo disables control and subsequent runs use its fixed 8.5 c ceiling");
            }
        }

        internal static void CheckB1StartupBuffering()
        {
            var fake = new FakeEnfBoard();
            using (EnfDevice dev = new EnfDevice(fake, fake.Source, null))
            {
                dev.Open();
                var req = new AcquisitionRequest { SampleRateHz = 1000000 };
                req.Channels.Add(new ChannelRequest { ChannelId = "CH1" });
                dev.Configure(req);
                var frames = new List<DeviceFrame>();
                dev.DataAvailable += delegate(object s, DeviceDataEventArgs e) { lock (frames) frames.Add(e.Frame); };
                fake.BeforeStartAck = delegate
                {
                    fake.PushData(MultiChannelDatagram(0, I16Data(new short[] { 100, 200, 300, 400 })));
                };
                dev.Start();
                WaitFor(delegate { lock (frames) return frames.Count >= 1; }, 5000);
                SelfTestHost.Check(dev.StartupBufferedDatagrams >= 1
                    && frames.Count == 1
                    && frames[0].Channels[0].Analog.Length == 4
                    && dev.DseqGaps == 0,
                    "B1 startup buffering: early dseq=0 datagram before START ACK is buffered and replayed cleanly");
                dev.Stop();
            }
        }

        /// <summary>Real ENF START transaction with a fake board; no WPF or hardware.</summary>
        public static void CheckEarlyStartRecording()
        {
            for (int fail = 0; fail < 2; fail++)
            {
                string path = Path.Combine(Path.GetTempPath(), "enf-early-start-" + Guid.NewGuid().ToString("N") + ".enfdeep");
                bool ok = true;
                try
                {
                    var fake = new FakeEnfBoard();
                    if (fail != 0) fake.AcqStartStatus = EnfProtocol.StBusy;
                    using (var dev = new EnfDevice(fake, fake.Source, null))
                    {
                        dev.Open();
                        var req = new AcquisitionRequest { SampleRateHz = 1000000, ResolutionBits = 16 };
                        req.Channels.Add(new ChannelRequest { ChannelId = "CH1" });
                        req.Channels.Add(new ChannelRequest { ChannelId = "CH2" });
                        dev.Configure(req, EnfProtocol.TmRaw, 1);
                        var session = new PlanarLiveSession(dev, SampleCodeFormat.Int16,
                            new int[] { 0, 1 }, 65536, null, new string[] { "CH1", "CH2" });
                        var taps = new PlanarChannelStreamSource[] {
                            new PlanarChannelStreamSource(session, dev, 0, "CH1", 1000000),
                            new PlanarChannelStreamSource(session, dev, 1, "CH2", 1000000)
                        };
                        var rec = new Enf.OcsFFT.Core.Storage.DeepRecordStream(path, 2, 1000000, 1024, true, true);
                        session.AttachDeepRecorder(rec, null);
                        fake.BeforeStartAck = delegate
                        {
                            fake.PushData(MultiChannelDatagram(0, I16Data(100, 200, 300, 400),
                                I16Data(500, 600, 700, 800)));
                        };
                        bool threw = false;
                        try { dev.Start(); } catch (InvalidOperationException) { threw = true; }
                        if (fail == 0)
                        {
                            WaitFor(delegate { return session.IngestedFrames == 1 && taps[0].BufferedCount >= 4 && taps[1].BufferedCount >= 4; }, 5000);
                            ok = !threw && dev.StartupBufferedDatagrams >= 1 && dev.StartupReplayedDatagrams >= 1
                                && session.IngestedFrames == 1;
                            dev.Stop();
                        }
                        else ok = threw && dev.State != DeviceState.Streaming && session.IngestedFrames == 0;
                        session.Dispose();
                        bool closed = rec.Close();
                        long[] next = { 0, 0 };
                        long read = Enf.OcsFFT.Core.Storage.DeepRecordStream.ReadApproximateChunks(path,
                            delegate(int ch, long first, double[] values, int count)
                            {
                                if (ch < 0 || ch >= 2 || first != next[ch]) { ok = false; return; }
                                for (int i = 0; i < count; i++)
                                {
                                    double raw = 100.0 * (1 + first + i + 4 * ch);
                                    double expected = (raw + 32768.0) / 65535.0 * 3.3;
                                    if (Math.Abs(values[i] - expected) > 1e-12) ok = false;
                                }
                                next[ch] += count;
                            });
                        long expectedCount = fail == 0 ? 8 : 0;
                        ok = ok && closed && read == expectedCount && rec.WrittenSamples == expectedCount
                            && rec.DroppedSamples == 0 && rec.WriteFaults == 0
                            && session.FaultCount == 0 && session.RejectedFrames == 0;
                        rec.Dispose();
                    }
                }
                finally { try { if (File.Exists(path)) File.Delete(path); } catch (IOException) { ok = false; } }
                SelfTestHost.Check(ok, "early record covers actual ENF START buffering and failed ACK, refused=" + fail);
            }
        }

        /// <summary>Fake-transport parity and legacy-conversion bypass; not a physical-board test.</summary>
        public static void CheckPlanarFrameParity()
        {
            foreach (int bits in new[] { 8, 16 })
            {
                var fake = new FakeEnfBoard();
                using (var dev = new EnfDevice(fake, fake.Source, null))
                {
                    dev.Open();
                    CalTable cal = CalTable.CreateFromSiliconVref(3.284, dev.Capabilities.Model, dev.Capabilities.Firmware);
                    cal.UpsertAdc(new AdcChannelCal { ChannelId = "CH1", GainTrim = 1.01, OffsetVolts = -0.005, ProbeTrim = 10.0 });
                    dev.ApplyCalibration(cal);
                    dev.Capabilities.FindChannel("CH1").Profile = SensorProfile.CurrentShunt(-2.0, 0.7);
                    var req = new AcquisitionRequest { SampleRateHz = 1000000, ResolutionBits = bits };
                    req.Channels.Add(new ChannelRequest { ChannelId = "CH1" });
                    dev.Configure(req, EnfProtocol.TmRaw, 1);
                    var session = new PlanarLiveSession(dev, bits == 8 ? SampleCodeFormat.Int8 : SampleCodeFormat.Int16,
                        new int[] { 0 }, 65536, null, new string[] { "CH1" });
                    var planarTap = new PlanarChannelStreamSource(session, dev, 0, "CH1", 1000000);
                    double[] legacy = null;
                    EventHandler<DeviceDataEventArgs> handler = delegate(object sender, DeviceDataEventArgs e)
                    {
                        if (e.Frame.Channels.Count > 0 && e.Frame.Channels[0].Analog != null)
                            Volatile.Write(ref legacy, (double[])e.Frame.Channels[0].Analog.Clone());
                    };
                    dev.DataAvailable += handler;
                    dev.Start();
                    byte[] data = bits == 8 ? new byte[] { 0x80, 0, 0x7f } : I16Data(short.MinValue, 0, short.MaxValue);
                    ushort flags = (ushort)(1 | ((bits == 8 ? EnfProtocol.FmtI8 : EnfProtocol.FmtI16) << 1));
                    fake.PushData(EnfTestBytes.Concat(EnfProtocol.StreamHeader(1, flags, 0),
                        EnfTestBytes.U32(1000000), new byte[4], EnfProtocol.Chunk(0, data)));
                    WaitFor(delegate { return Volatile.Read(ref legacy) != null && session.IngestedFrames >= 1 && planarTap.BufferedCount >= 3; }, 5000);
                    double[] observed = Volatile.Read(ref legacy);
                    bool parity = observed != null && observed.Length == 3 && session.FaultCount == 0
                        && session.RejectedFrames == 0 && session.Store.PublishedG == 3
                        && session.Store.GetHardwareMap(0).Unit == "A";
                    long tapStart;
                    double[] tapValues = planarTap.GenerateWireSegment(3, out tapStart);
                    parity = parity && tapStart == 0 && tapValues.Length == 3 && planarTap.IsFromDevice(dev);
                    for (int i = 0; i < 3 && parity; i++)
                    {
                        double code;
                        parity = session.Store.TryReadRawSample(0, i, out code)
                            && Math.Abs(session.Store.GetHardwareMap(0).MapValue(code) - observed[i]) < 1e-12
                            && Math.Abs(tapValues[i] - observed[i]) < 1e-12;
                    }
                    // Drive the very same store -> direct display builder path
                    // from bytes delivered through the fake ENF datagram source.
                    var display = new PlanarDisplayFrameBuilder(session.Store, 16, 4);
                    var scope = new ScopeChannel();
                    var displayMap = session.UpdateConditioningMap(0, scope);
                    bool displayOk = observed != null && display.TryBuildWithProcessing(0, 0.00000325,
                        new[] { displayMap }, new[] { false }, null, AcquireMode.Sample, 1, 1, 1)
                        && display.Mode == PlanarDisplayFrameBuilder.FrameMode.Points
                        && display.FirstIndex == 0 && display.EndIndexExclusive == 3 && display.Count == 3;
                    for (int i = 0; i < 3 && displayOk; i++)
                        displayOk &= Math.Abs(display.Times[i] - i / 1000000.0) < 1e-12
                            && Math.Abs(display.Values[0][i] - observed[i]) < 1e-12;
                    SelfTestHost.Check(displayOk, "fake UDP " + bits + "-bit calibrated samples reach direct-display points in wire order");
                    long converted = dev.LegacyDoubleChannelConversions;
                    dev.DataAvailable -= handler;
                    fake.PushData(EnfTestBytes.Concat(EnfProtocol.StreamHeader(1, flags, 1),
                        EnfTestBytes.U32(1000003), new byte[4], EnfProtocol.Chunk(0, data)));
                    WaitFor(delegate { return session.IngestedFrames >= 2 && planarTap.BufferedCount >= 3; }, 5000);
                    double[] secondTap = planarTap.GenerateWireSegment(3, out tapStart);
                    parity = parity && tapStart == 3 && secondTap.Length == 3 && converted == 1 && session.IngestedFrames == 2
                        && session.Store.PublishedG == 6 && dev.LegacyDoubleChannelConversions == converted
                        && dev.PlanarHandlerFaults == 0 && session.FaultCount == 0;
                    SelfTestHost.Check(parity, "planar " + bits + "-bit fake wire matches legacy voltage and bypasses unused double conversion");
                    dev.Stop();
                    session.Dispose();
                }
            }
            var highRateBoard = new FakeEnfBoard();
            using (var dev = new EnfDevice(highRateBoard, highRateBoard.Source, null))
            {
                dev.Open();
                var req = new AcquisitionRequest { SampleRateHz = 2000000, ResolutionBits = 8, SampleTimeCyclesX10 = 25 };
                req.Channels.Add(new ChannelRequest { ChannelId = "CH1" });
                req.Channels.Add(new ChannelRequest { ChannelId = "CH2" });
                dev.Configure(req, EnfProtocol.TmRaw, 1);
                var live = new PlanarLiveSession(dev, SampleCodeFormat.Int16, new int[] { 0, 1 }, 65536, null,
                    new string[] { "CH1", "CH2" }, true);
                var approxLive = new PlanarLiveSession(dev, SampleCodeFormat.Int16, new int[] { 0, 1 }, 65536, null,
                    new string[] { "CH1", "CH2" }, true);
                var tap = new PlanarChannelStreamSource(live, dev, 0, "CH1", 2000000);
                var tap2 = new PlanarChannelStreamSource(live, dev, 1, "CH2", 2000000);
                var legacyHighRate = new List<DeviceFrame>();
                EventHandler<DeviceDataEventArgs> legacyHighRateHandler = delegate(object sender, DeviceDataEventArgs e)
                {
                    lock (legacyHighRate) legacyHighRate.Add(e.Frame);
                };
                dev.DataAvailable += legacyHighRateHandler;
                string approximatePath = Path.Combine(Path.GetTempPath(), "enf-fake-approx-" + Guid.NewGuid().ToString("N") + ".enfdeep");
                string exactPath = Path.Combine(Path.GetTempPath(), "enf-fake-exact-" + Guid.NewGuid().ToString("N") + ".enfdeep");
                var approximateRecord = new Enf.OcsFFT.Core.Storage.DeepRecordStream(approximatePath, 2, 2000000, 1024, true);
                var exactRecord = new Enf.OcsFFT.Core.Storage.DeepRecordStream(exactPath, 2, 2000000, 1024);
                live.AttachDeepRecorder(exactRecord, null);
                approxLive.AttachDeepRecorder(approximateRecord, null);
                dev.Start();
                ushort flags = (ushort)(1 | (EnfProtocol.FmtI8 << 1));
                byte[] data = new byte[] { 128, 0, 127, 5 };
                for (ushort i = 0; i < 3; i++)
                    highRateBoard.PushData(EnfTestBytes.Concat(EnfProtocol.StreamHeader(1, flags, i),
                        EnfTestBytes.U32((uint)(1000000 + 2 * i)), new byte[4], EnfProtocol.Chunk(0, data), EnfProtocol.Chunk(1, data)));
                WaitFor(delegate { lock (legacyHighRate) return live.IngestedFrames >= 3 && approxLive.IngestedFrames >= 3 && legacyHighRate.Count >= 3; }, 5000);
                long start, start2; double[] displayed = tap.GenerateWireSegment(20, out start);
                double[] displayed2 = tap2.GenerateWireSegment(20, out start2);
                bool ok = start == 0 && start2 == 0 && displayed.Length == 12 && displayed2.Length == 12
                    && live.Store.EstimatedIndexFrames == 2 && live.SampleIndexEstimated
                    && tap.IndexIntegrityAnomaly && tap2.IndexIntegrityAnomaly
                    && live.RecorderUnindexedChunks == 4 && live.RecorderRejectedChunks == 4;
                lock (legacyHighRate)
                {
                    ok = ok && legacyHighRate.Count == 3;
                    for (int f = 0; f < legacyHighRate.Count && f < 3 && ok; f++)
                    {
                        var legacyFrame = legacyHighRate[f];
                        ok = legacyFrame.Channels.Count == 2 && legacyFrame.Channels[0].Analog.Length == 4
                            && legacyFrame.Channels[1].Analog.Length == 4;
                        for (int i = 0; i < 4 && ok; i++)
                            ok = Math.Abs(displayed[f * 4 + i] - legacyFrame.Channels[0].Analog[i]) < 1e-12
                                && Math.Abs(displayed2[f * 4 + i] - legacyFrame.Channels[1].Analog[i]) < 1e-12;
                    }
                }
                dev.Stop(); dev.DataAvailable -= legacyHighRateHandler; live.Dispose(); approxLive.Dispose();
                bool exactClosed = exactRecord.Close();
                bool approximateOk = exactClosed && exactRecord.WrittenSamples == 8 && approximateRecord.Close();
                long n0 = 0, n1 = 0;
                long saved = Enf.OcsFFT.Core.Storage.DeepRecordStream.ReadApproximateChunks(approximatePath,
                    delegate(int ch, long index, double[] values, int count)
                    {
                        long offset = ch == 0 ? n0 : n1;
                        double[] reference = ch == 0 ? displayed : displayed2;
                        if (ch < 0 || ch > 1 || offset + count > reference.Length) approximateOk = false;
                        else for (int i = 0; i < count; i++)
                            if (Math.Abs(values[i] - reference[(int)offset + i]) > 1e-12) approximateOk = false;
                        if (ch == 0) n0 += count; else if (ch == 1) n1 += count; else approximateOk = false;
                    });
                bool exactRefused = false;
                try { Enf.OcsFFT.Core.Storage.DeepRecordStream.ReadAllChunks(approximatePath, null); }
                catch (InvalidDataException) { exactRefused = true; }
                approximateOk = approximateOk && saved == 24 && n0 == 12 && n1 == 12 && exactRefused;
                exactRecord.Dispose(); approximateRecord.Dispose();
                try { if (File.Exists(approximatePath)) File.Delete(approximatePath); if (File.Exists(exactPath)) File.Delete(exactPath); } catch (IOException) { approximateOk = false; }
                SelfTestHost.Check(ok, "planar two-channel 2 MS/s fake wire keeps estimated timestamps visible but excludes them from exact-index recording");
                SelfTestHost.Check(approximateOk, "fake ENF two-channel estimated frames persist as ENFDEEP2 and exact readers refuse them");
            }
            var mixedBoard = new FakeEnfBoard();
            using (var dev = new EnfDevice(mixedBoard, mixedBoard.Source, null))
            {
                dev.Open();
                var req = new AcquisitionRequest { SampleRateHz = 1000000, ResolutionBits = 8 };
                req.Channels.Add(new ChannelRequest { ChannelId = "CH1" });
                dev.Configure(req, EnfProtocol.TmRaw, 1);
                var live = new PlanarLiveSession(dev, SampleCodeFormat.Int16, new int[] { 0 }, 65536, null,
                    new string[] { "CH1" }, true);
                var tap = new PlanarChannelStreamSource(live, dev, 0, "CH1", 1000000);
                var legacy = new List<double>();
                dev.DataAvailable += delegate(object sender, DeviceDataEventArgs args)
                {
                    lock (legacy) legacy.AddRange(args.Frame.Channels[0].Analog);
                };
                dev.Start();
                ushort f8 = (ushort)(1 | (EnfProtocol.FmtI8 << 1));
                ushort f16 = (ushort)(1 | (EnfProtocol.FmtI16 << 1));
                mixedBoard.PushData(EnfTestBytes.Concat(EnfProtocol.StreamHeader(1, f8, 0),
                    EnfTestBytes.U32(1000000), new byte[4], EnfProtocol.Chunk(0, new byte[] { 128, 0, 127 })));
                mixedBoard.PushData(EnfTestBytes.Concat(EnfProtocol.StreamHeader(1, f16, 1),
                    EnfTestBytes.U32(1000003), new byte[4], EnfProtocol.Chunk(0, I16Data(short.MinValue, 0, 32512))));
                WaitFor(delegate { return live.IngestedFrames >= 2 && tap.BufferedCount >= 6; }, 5000);
                long start; double[] actual = tap.GenerateWireSegment(16, out start);
                bool same;
                lock (legacy)
                {
                    same = start == 0 && actual.Length == 6 && legacy.Count == 6
                        && live.RejectedFrames == 0 && live.FaultCount == 0 && live.Store.CalibrationTransitions == 0;
                    for (int i = 0; i < Math.Min(actual.Length, legacy.Count); i++)
                        same = same && Math.Abs(actual[i] - legacy[i]) < 1e-12;
                }
                dev.Stop(); live.Dispose();
                SelfTestHost.Check(same, "planar normalized live tap matches mixed 8/16-bit fake-wire packets");
            }
            foreach (byte mode in new byte[] { EnfProtocol.TmMinmax, EnfProtocol.TmAvg,
                EnfProtocol.TmSkip, EnfProtocol.TmRms, EnfProtocol.TmSum })
            {
                var board = new FakeEnfBoard();
                using (var dev = new EnfDevice(board, board.Source, null))
                {
                    dev.Open();
                    var req = new AcquisitionRequest { SampleRateHz = 1000000, ResolutionBits = 16 };
                    req.Channels.Add(new ChannelRequest { ChannelId = "CH1" });
                    dev.Configure(req, mode, 2);
                    var format = mode == EnfProtocol.TmSum ? SampleCodeFormat.Float64 : SampleCodeFormat.Int16;
                    var live = new PlanarLiveSession(dev, format, new int[] { 0 }, 65536, null, new string[] { "CH1" });
                    var tap = new PlanarChannelStreamSource(live, dev, 0, "CH1", dev.EffectiveSampleRateHz);
                    double[] observed = null;
                    dev.DataAvailable += delegate(object sender, DeviceDataEventArgs args)
                    {
                        if (args.Frame.Channels.Count > 0)
                            Volatile.Write(ref observed, (double[])args.Frame.Channels[0].Analog.Clone());
                    };
                    int fmt = mode == EnfProtocol.TmMinmax ? EnfProtocol.FmtMinmax32
                        : mode == EnfProtocol.TmAvg ? EnfProtocol.FmtAvg16
                        : mode == EnfProtocol.TmSkip ? EnfProtocol.FmtI16
                        : mode == EnfProtocol.TmRms ? EnfProtocol.FmtRms16 : EnfProtocol.FmtSum32;
                    byte[] raw = mode == EnfProtocol.TmSum
                        ? EnfTestBytes.Concat(EnfTestBytes.U32(20), EnfTestBytes.U32(40))
                        : mode == EnfProtocol.TmMinmax ? I16Data(-30, 20, -10, 40) : I16Data(10, 20);
                    ushort flags = (ushort)(1 | (fmt << 1));
                    dev.Start();
                    board.PushData(EnfTestBytes.Concat(EnfProtocol.StreamHeader(1, flags, 0),
                        EnfTestBytes.U32(1000000), new byte[4], EnfProtocol.Chunk(0, raw)));
                    WaitFor(delegate { return Volatile.Read(ref observed) != null && live.IngestedFrames > 0 && tap.BufferedCount > 0; }, 5000);
                    long start;
                    double[] actual = tap.GenerateWireSegment(32, out start);
                    double[] expected = Volatile.Read(ref observed);
                    bool same = expected != null && actual.Length == expected.Length && start == 0
                        && live.RejectedFrames == 0 && live.FaultCount == 0;
                    if (expected != null)
                        for (int i = 0; i < Math.Min(actual.Length, expected.Length); i++)
                            same = same && Math.Abs(actual[i] - expected[i]) < 1e-12;
                    dev.Stop(); live.Dispose();
                    SelfTestHost.Check(same, "planar-backed tap matches fake wire aggregate transfer mode " + mode.ToString(CultureInfo.InvariantCulture));
                }
            }
            var lifecycleBoard = new FakeEnfBoard();
            using (var dev = new EnfDevice(lifecycleBoard, lifecycleBoard.Source, null))
            using (var ack = new ManualResetEvent(false))
            {
                dev.Open();
                var req = new AcquisitionRequest { SampleRateHz = 1000000, ResolutionBits = 8 };
                req.Channels.Add(new ChannelRequest { ChannelId = "CH1" });
                dev.Configure(req, EnfProtocol.TmRaw, 1);
                var session = new PlanarLiveSession(dev, SampleCodeFormat.Int8,
                    new int[] { 0 }, 65536, null, new string[] { "CH1" });
                var liveTap = new PlanarChannelStreamSource(session, dev, 0, "CH1", 1000000);
                string recPath = Path.Combine(Path.GetTempPath(), "enf-eos-planar-" + Guid.NewGuid().ToString("N") + ".enfdeep");
                var rec = new Enf.OcsFFT.Core.Storage.DeepRecordStream(recPath, 1, 1000000, 1024);
                try
                {
                    session.AttachDeepRecorder(rec, null);
                    ushort flags = (ushort)(1 | (EnfProtocol.FmtI8 << 1));
                    lifecycleBoard.BeforeStartAck = delegate
                    {
                        lifecycleBoard.PushData(EnfTestBytes.Concat(EnfProtocol.StreamHeader(1, flags, 0),
                            EnfTestBytes.U32(1000000), new byte[4], EnfProtocol.Chunk(0, new byte[] { 251, 6 })));
                    };
                    dev.Start();
                    WaitFor(delegate { return session.IngestedFrames >= 1; }, 5000);
                    lifecycleBoard.AfterStopAck = delegate { ack.Set(); };
                    Exception senderFailure = null;
                    var sender = new Thread(delegate()
                    {
                        try
                        {
                            if (!ack.WaitOne(1000)) throw new InvalidOperationException("STOP ACK not observed");
                            Thread.Sleep(25);
                            lifecycleBoard.PushData(EnfTestBytes.Concat(EnfProtocol.StreamHeader(1, flags, 1),
                                EnfTestBytes.U32(1000002), new byte[4], EnfProtocol.Chunk(0, new byte[] { 7, 8 })));
                            lifecycleBoard.PushEos(2, 4, 4);
                        }
                        catch (Exception ex) { senderFailure = ex; }
                    });
                    sender.IsBackground = true;
                    sender.Start();
                    bool marker = dev.StopAndObserveTail(1000);
                    bool joined = sender.Join(5000);
                    double first, last;
                    bool ok = joined && senderFailure == null && marker && dev.StartupBufferedDatagrams >= 1
                        && session.IngestedFrames == 2 && session.Store.PublishedG == 4
                        && session.Store.TryReadRawSample(0, 0, out first) && first == -5
                        && session.Store.TryReadRawSample(0, 3, out last) && last == 8
                        && session.RejectedFrames == 0 && session.FaultCount == 0;
                    session.Dispose();
                    long tapStart;
                    double[] tapSamples = liveTap.GenerateWireSegment(16, out tapStart);
                    var recorded = new List<double>();
                    var recordStarts = new List<long>();
                    bool closed = rec.Close();
                    long read = Enf.OcsFFT.Core.Storage.DeepRecordStream.ReadAllChunks(recPath,
                        delegate(int ch, long firstIdx, double[] samples, int count)
                        {
                            recordStarts.Add(firstIdx);
                            for (int i = 0; i < count; i++) recorded.Add(samples[i]);
                        });
                    ok = ok && closed && read == 4 && tapStart == 0 && tapSamples.Length == 4 && recorded.Count == 4
                        && recordStarts.Count == 2 && recordStarts[0] == 0 && recordStarts[1] == 2
                        && session.RecorderRejectedChunks == 0;
                    for (int i = 0; i < Math.Min(tapSamples.Length, recorded.Count); i++)
                        ok = ok && Math.Abs(tapSamples[i] - recorded[i]) < 1e-12;
                    SelfTestHost.Check(ok, "planar fake wire retains the pre-START prefix and post-ACK tail through EOS, tap and deep recorder");
                }
                finally
                {
                    rec.Dispose();
                    try { if (File.Exists(recPath)) File.Delete(recPath); } catch (IOException) { }
                }
            }
        }

        internal static void CheckRawAdcArchiveHandoff()
        {
            string dir = Path.Combine(Path.GetTempPath(), "enf-raw-border-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(dir);
            try
            {
                foreach (int bits in new[] { 8, 10, 12, 14, 16 })
                {
                    var fake = new FakeEnfBoard();
                    using (var dev = new EnfDevice(fake, fake.Source, null))
                    {
                        dev.Open();
                        var req = new AcquisitionRequest { SampleRateHz = 1000000, ResolutionBits = bits };
                        req.Channels.Add(new ChannelRequest { ChannelId = "CH1" });
                        dev.Configure(req, EnfProtocol.TmRaw, 1);
                        string path = Path.Combine(dir, "raw-" + bits + ".enfraw");
                        int codeBits = bits == 8 ? 8 : 16;
                        var journal = new RawAdcJournal(path, "CH1", bits, codeBits, 1000000);
                        using (var pump = new RawAdcCapturePump(journal, 1024 * 1024))
                        {
                            int rawSeen = 0, calibratedSeen = 0, planarSeen = 0;
                            double[] analog8 = null;
                            bool metadata = true, accepted = true, planarMetadata = true;
                            string observedMetadata = "no RAW event";
                            object sync = new object();
                            EventHandler<EnfRawAdcEventArgs> handler = delegate(object sender, EnfRawAdcEventArgs e)
                            {
                                bool ok = pump.TryEnqueue(e.FirstSampleIndex,
                                    e.SampleIndexEstimated, e.Codes[0], 0, e.Codes[0].Length);
                                lock (sync)
                                {
                                    rawSeen++;
                                    accepted &= ok;
                                    observedMetadata = "index=" + e.FirstSampleIndex.ToString(CultureInfo.InvariantCulture)
                                        + " estimated=" + e.SampleIndexEstimated
                                        + " resolution=" + e.ResolutionBits.ToString(CultureInfo.InvariantCulture)
                                        + " code=" + e.CodeBits.ToString(CultureInfo.InvariantCulture)
                                        + " rate=" + e.SampleRateHz.ToString("R", CultureInfo.InvariantCulture)
                                        + " channels=" + e.Channels.Length.ToString(CultureInfo.InvariantCulture)
                                        + " id=" + (e.Channels.Length > 0 ? e.Channels[0].Id : "none");
                                    metadata &= e.FirstSampleIndex == 0 && !e.SampleIndexEstimated
                                        && e.ResolutionBits == bits && e.CodeBits == codeBits
                                        && e.SampleRateHz == 1000000 && e.Channels.Length == 1
                                        && e.Channels[0].Id == "CH1";
                                }
                            };
                            dev.RawAdcAvailable += handler;
                            dev.PlanarDataAvailable += delegate(object sender, PlanarFrameEventArgs e)
                            {
                                var group = e.Group;
                                lock (sync)
                                {
                                    planarSeen++;
                                    planarMetadata &= group.IsRawAdcCodeData && group.ResolutionBits == bits
                                        && group.Format == (bits == 8 ? SampleCodeFormat.Int8 : SampleCodeFormat.Int16)
                                        && group.Int16ContainsSignedByteCodes == (bits == 8)
                                        && group.SampleCount == 3 && group.ChannelIds != null
                                        && group.ChannelIds.Length == 1 && group.ChannelIds[0] == "CH1";
                                }
                            };
                            dev.DataAvailable += delegate(object sender, DeviceDataEventArgs e)
                            {
                                lock (sync)
                                {
                                    calibratedSeen++;
                                    if (bits == 8 && e.Frame.Channels.Count > 0
                                        && e.Frame.Channels[0].Analog != null)
                                        analog8 = (double[])e.Frame.Channels[0].Analog.Clone();
                                }
                            };
                            dev.Start();
                            byte[] data = bits == 8 ? new byte[] { 0x80, 0, 0x7F }
                                : I16Data(short.MinValue, 0, short.MaxValue);
                            ushort flags = (ushort)(1 | ((bits == 8 ? EnfProtocol.FmtI8 : EnfProtocol.FmtI16) << 1));
                            // A zero timestamp means "unavailable" in the
                            // ENF protocol and correctly marks the axis
                            // estimated. Exercise a real, nonzero first
                            // timestamp to pin the asserted verified flag.
                            fake.PushData(EnfTestBytes.Concat(EnfProtocol.StreamHeader(1, flags, 0),
                                EnfTestBytes.U32(1000000), new byte[4], EnfProtocol.Chunk(0, data)));
                            WaitFor(delegate { lock (sync) return rawSeen == 1 && calibratedSeen == 1 && planarSeen == 1; }, 5000);
                            dev.Stop();
                            SelfTestHost.Check(planarSeen == 1 && planarMetadata,
                                "RAW" + bits + ": planar producer marks ADC-code provenance, resolution and stored byte-code representation");
                            dev.RawAdcAvailable -= handler;
                            if (bits == 8)
                            {
                                double vref = dev.EffectiveVrefVolts;
                                double vMin = EnfVolts.ToVoltsCode(-32768.0, vref);
                                double vZero = EnfVolts.ToVoltsCode(0.0, vref);
                                double vMax = EnfVolts.ToVoltsCode(32512.0, vref);
                                bool i8Voltage = analog8 != null && analog8.Length == 3
                                    && Math.Abs(analog8[0] - vMin) < 1e-12
                                    && Math.Abs(analog8[1] - vZero) < 1e-12
                                    && Math.Abs(analog8[2] - vMax) < 1e-12;
                                SelfTestHost.Check(i8Voltage,
                                    "RAW8: signed wire codes -128/0/+127 are re-expanded to left-aligned i16 before the volts mapping",
                                    analog8 == null ? "no converted frame" : string.Join(",",
                                        Array.ConvertAll(analog8, x => x.ToString("G17", CultureInfo.InvariantCulture))));
                            }
                            bool drained = pump.Complete(30000);
                            SelfTestHost.Check(drained && rawSeen == 1 && calibratedSeen == 1
                                && metadata && accepted && pump.RefusedSamples == 0
                                && dev.RawAdcHandlerFaults == 0,
                                "RAW" + bits + ": fake board -> pre-calibration event -> writer, without blocking disk on receiver",
                                observedMetadata + " seen=" + rawSeen + "/" + calibratedSeen
                                    + " accepted=" + accepted + " drained=" + drained
                                    + " refused=" + pump.RefusedSamples
                                    + " faults=" + dev.RawAdcHandlerFaults);
                        }
                        var codes = new List<short>();
                        RawAdcInspection file = RawAdcJournal.Inspect(path, delegate(RawAdcBlock block)
                        { codes.AddRange(block.Codes); });
                        SelfTestHost.Check(file.Sealed && file.Samples == 3 && file.ResolutionBits == bits
                            && file.CodeBits == codeBits && !file.IndexEstimated && codes.Count == 3
                            && codes[0] == (bits == 8 ? -128 : short.MinValue)
                            && codes[1] == 0 && codes[2] == (bits == 8 ? 127 : short.MaxValue),
                            "RAW" + bits + ": signed ADC extrema survive real ENF parser and archive exactly");
                    }
                }
                // Fail-fast is a notification, not a missing-code estimator:
                // STATS with board drop and a later dseq hole alert only once
                // per START; the receiver must still deliver accepted frames.
                var lossBoard = new FakeEnfBoard();
                using (var lossDevice = new EnfDevice(lossBoard, lossBoard.Source, null))
                {
                    lossDevice.Open();
                    var req = new AcquisitionRequest { SampleRateHz = 1000000, ResolutionBits = 16 };
                    req.Channels.Add(new ChannelRequest { ChannelId = "CH1" });
                    lossDevice.Configure(req, EnfProtocol.TmRaw, 1);
                    int alerts = 0, delivered = 0;
                    string firstReason = null;
                    lossDevice.RunIntegrityFaultObserved += delegate(string reason)
                    {
                        firstReason = reason;
                        Interlocked.Increment(ref alerts);
                    };
                    lossDevice.DataAvailable += delegate { Interlocked.Increment(ref delivered); };
                    lossDevice.Start();
                    lossBoard.PushData(DatagramWithDseq(0, 1000000UL));
                    lossBoard.PushData(EnfTestBytes.Concat(EnfProtocol.StreamHeader(1, 0, 1),
                        EnfProtocol.Chunk(EnfProtocol.ChStats,
                            EnfTestBytes.Concat(EnfTestBytes.U32(16), EnfTestBytes.U32(15),
                                EnfTestBytes.U32(1), EnfTestBytes.U32(1)))));
                    lossBoard.PushData(DatagramWithDseq(3, 1000032UL));
                    SelfTestHost.Check(Volatile.Read(ref alerts) == 1 && firstReason != null
                        && firstReason.Contains("dropped") && Volatile.Read(ref delivered) == 2
                        && lossDevice.DseqGaps == 1 && lossDevice.LastStats != null
                        && lossDevice.LastStats.Dropped == 1u,
                        "RAW fail-fast observes a board drop once, still delivers later accepted codes and counts the separate UDP hole");
                    lossDevice.Stop();
                }
                var gapBoard = new FakeEnfBoard();
                using (var gapDevice = new EnfDevice(gapBoard, gapBoard.Source, null))
                {
                    gapDevice.Open();
                    var req = new AcquisitionRequest { SampleRateHz = 1000000, ResolutionBits = 16 };
                    req.Channels.Add(new ChannelRequest { ChannelId = "CH1" });
                    gapDevice.Configure(req, EnfProtocol.TmRaw, 1);
                    int gapAlerts = 0;
                    gapDevice.RunIntegrityFaultObserved += delegate(string reason)
                    {
                        if (reason.Contains("sequence gap")) Interlocked.Increment(ref gapAlerts);
                    };
                    gapDevice.Start();
                    gapBoard.PushData(DatagramWithDseq(0, 1000000UL));
                    gapBoard.PushData(DatagramWithDseq(2, 1000032UL));
                    SelfTestHost.Check(gapAlerts == 1 && gapDevice.DseqGaps == 1,
                        "RAW fail-fast sees a session UDP dseq gap without waiting for EOS");
                    gapDevice.Stop();
                }
                var aggregateBoard = new FakeEnfBoard();
                using (var aggregate = new EnfDevice(aggregateBoard, aggregateBoard.Source, null))
                {
                    aggregate.Open();
                    var req = new AcquisitionRequest { SampleRateHz = 1000000, ResolutionBits = 16 };
                    req.Channels.Add(new ChannelRequest { ChannelId = "CH1" });
                    aggregate.Configure(req, EnfProtocol.TmSkip, 2);
                    int rawCallbacks = 0, processed = 0;
                    aggregate.RawAdcAvailable += delegate { Interlocked.Increment(ref rawCallbacks); };
                    aggregate.DataAvailable += delegate { Interlocked.Increment(ref processed); };
                    aggregate.Start();
                    aggregateBoard.PushData(MultiChannelDatagram(0, I16Data(10, 20, 30)));
                    WaitFor(delegate { return Volatile.Read(ref processed) == 1; }, 5000);
                    aggregate.Stop();
                    SelfTestHost.Check(Volatile.Read(ref rawCallbacks) == 0 && Volatile.Read(ref processed) == 1,
                        "SKIP transport is never presented as an all-ADC-codes RAW archive");
                }
            }
            finally
            {
                try { Directory.Delete(dir, true); }
                catch (IOException) { }
                catch (UnauthorizedAccessException) { }
            }
        }

        private static void CheckArchiveStopMarker()
        {
            // The versioned wide event shares the EOS datagram. Even if
            // the low words match, a divergent wide counter invalidates
            // the WHOLE datagram rather than certifying a hidden u32 wrap.
            {
                ulong made = (1UL << 32) + 44UL;
                ulong lost = (1UL << 32) + 4UL;
                byte[] marker = EnfTestBytes.Concat(
                    EnfProtocol.StreamHeader(1, 0, 0),
                    EnfProtocol.Chunk(EnfProtocol.ChEndOfSession,
                        EnfTestBytes.Concat(EnfTestBytes.U32((uint)made), EnfTestBytes.U32(40))),
                    EnfProtocol.Chunk(EnfProtocol.ChEvent,
                        EnfTestBytes.Concat(new byte[] { EnfProtocol.EvFinals64, 1 },
                            EnfTestBytes.U64(made), EnfTestBytes.U64(40),
                            EnfTestBytes.U64(lost), EnfTestBytes.U64(lost))));
                var parser = new EnfStreamParser();
                SelfTestHost.Check(parser.Feed(marker) && parser.EndOfSession != null
                    && parser.EndOfSession.WideValid
                    && parser.EndOfSession.Produced64 == made
                    && parser.EndOfSession.Dropped64 == lost,
                    "EOS: same-datagram wide grid counters distinguish a full u32 wrap");
                byte[] hardwareDiagnostics = EnfTestBytes.Concat(
                    new byte[] { EnfProtocol.EvHardwareDiagnostics, 1 },
                    EnfTestBytes.U32(3u), EnfTestBytes.U32(5u), EnfTestBytes.U32(7u),
                    EnfTestBytes.U32(0x10u), EnfTestBytes.U32(0x20u), EnfTestBytes.U32(0x30u),
                    EnfTestBytes.U32(11u), EnfTestBytes.U32(13u),
                    EnfTestBytes.U32(17u), EnfTestBytes.U32(19u),
                    EnfTestBytes.U32(1234u), EnfTestBytes.U32(5678u));
                byte[] withHardwareDiagnostics = EnfTestBytes.Concat(marker,
                    EnfProtocol.Chunk(EnfProtocol.ChEvent, hardwareDiagnostics));
                parser.Reset();
                SelfTestHost.Check(parser.Feed(withHardwareDiagnostics)
                    && parser.EndOfSession != null
                    && parser.EndOfSession.HardwareDiagnosticsValid
                    && parser.EndOfSession.AdcOvrLatchObservations[0] == 3u
                    && parser.EndOfSession.AdcOvrLatchObservations[2] == 7u
                    && parser.EndOfSession.AdcDmaErrorCodes[2] == 0x30u
                    && parser.EndOfSession.DacUnderrunRecoveries[1] == 13u
                    && parser.EndOfSession.DacRearmFailures[0] == 17u
                    && parser.EndOfSession.AdcPollGapMaxUs == 1234u
                    && parser.EndOfSession.AdcStageHighWater == 5678u,
                    "EOS: versioned ADC/DMA/DAC hardware diagnostics decode transactionally");
                byte[] hardwareDiagnosticsV2 = EnfTestBytes.Concat(
                    new byte[] { EnfProtocol.EvHardwareDiagnostics, 2 },
                    EnfTestBytes.U32(3u), EnfTestBytes.U32(5u), EnfTestBytes.U32(7u),
                    EnfTestBytes.U32(0x10u), EnfTestBytes.U32(0x20u), EnfTestBytes.U32(0x30u),
                    EnfTestBytes.U32(11u), EnfTestBytes.U32(13u),
                    EnfTestBytes.U32(17u), EnfTestBytes.U32(19u),
                    EnfTestBytes.U32(1234u), EnfTestBytes.U32(5678u),
                    new byte[] { 2, 1, 0, 1 });
                byte[] withV2 = EnfTestBytes.Concat(marker,
                    EnfProtocol.Chunk(EnfProtocol.ChEvent, hardwareDiagnosticsV2));
                parser.Reset();
                SelfTestHost.Check(parser.Feed(withV2)
                    && parser.EndOfSession != null
                    && parser.EndOfSession.HardwareDiagnosticsValid
                    && parser.EndOfSession.AdcOvrLatchObservations[0] == 3u
                    && parser.EndOfSession.AdcStageHighWater == 5678u
                    && parser.EndOfSession.FirmwareStopReason == 2,
                    "EOS: HARDWARE_DIAGNOSTICS v2 decodes the appended stop reason and leaves the v1 bytes in place");
                parser.Reset();
                SelfTestHost.Check(parser.Feed(withHardwareDiagnostics)
                    && parser.EndOfSession != null
                    && parser.EndOfSession.FirmwareStopReason == 0,
                    "EOS: HARDWARE_DIAGNOSTICS v1 reports FirmwareStopReason 0 (absent, never a fabricated 1)");
                byte[] corrupted = (byte[])marker.Clone();
                corrupted[corrupted.Length - 32] ^= 1; // contradict EOS produced low word
                parser.Reset();
                SelfTestHost.Check(!parser.Feed(corrupted) && parser.EndOfSession == null,
                    "EOS: contradictory wide totals reject the whole datagram atomically");
                byte[] capacity = EnfTestBytes.Concat(marker,
                    EnfProtocol.Chunk(EnfProtocol.ChEvent,
                        new byte[] { EnfProtocol.EvCapacityStop, 1 }));
                parser.Reset();
                SelfTestHost.Check(parser.Feed(capacity) && parser.EndOfSession != null
                    && parser.EndOfSession.CapacityStopped,
                    "EOS: explicit retention stop is a separate, same-datagram physical boundary");
                parser.Reset();
                SelfTestHost.Check(!parser.Feed(EnfTestBytes.Concat(
                    EnfProtocol.StreamHeader(1, 0, 0),
                    EnfProtocol.Chunk(EnfProtocol.ChEvent,
                        new byte[] { EnfProtocol.EvCapacityStop, 1 })))
                    && parser.EndOfSession == null,
                    "retention stop event without its EOS is rejected atomically");
            }
            // Capacity EOS can arrive while only a planar consumer is
            // attached. It must be visible to the ordinary device-error
            // observer rather than only to the optional RAW archive.
            var capacityBoard = new FakeEnfBoard();
            using (var capacityDev = new EnfDevice(capacityBoard, capacityBoard.Source, null))
            {
                capacityDev.Open();
                var request = new AcquisitionRequest { SampleRateHz = 1000000, ResolutionBits = 8 };
                request.Channels.Add(new ChannelRequest { ChannelId = "CH1" });
                capacityDev.Configure(request, EnfProtocol.TmRaw, 1);
                capacityDev.PlanarDataAvailable += delegate { };
                int capacityErrors = 0;
                capacityDev.Error += delegate(object sender, DeviceErrorEventArgs error)
                { if (error.Message.Contains("stopped ADC early")) Interlocked.Increment(ref capacityErrors); };
                capacityDev.Start();
                capacityBoard.PushData(EnfTestBytes.Concat(EnfProtocol.StreamHeader(1, 0, 0),
                    EnfProtocol.Chunk(EnfProtocol.ChEndOfSession,
                        EnfTestBytes.Concat(EnfTestBytes.U32(0), EnfTestBytes.U32(0))),
                    EnfProtocol.Chunk(EnfProtocol.ChEvent,
                        EnfTestBytes.Concat(new byte[] { EnfProtocol.EvFinals64, 1 },
                            EnfTestBytes.U64(0), EnfTestBytes.U64(0), EnfTestBytes.U64(0), EnfTestBytes.U64(0))),
                    EnfProtocol.Chunk(EnfProtocol.ChEvent, new byte[] { EnfProtocol.EvCapacityStop, 1 })));
                WaitFor(delegate { return Volatile.Read(ref capacityErrors) != 0; }, 3000);
                SelfTestHost.Check(Volatile.Read(ref capacityErrors) == 1
                    && capacityDev.LastEndOfSession != null && capacityDev.LastEndOfSession.CapacityStopped,
                    "planar-only capacity-stop EOS is published as an early-acquisition error",
                    "errors=" + Volatile.Read(ref capacityErrors) + " eos=" + (capacityDev.LastEndOfSession != null)
                    + " garbage=" + capacityDev.GarbageDatagrams + " replayFailures=" + capacityDev.ReplayFailures);
                capacityDev.Stop();
            }
            // Firmware sends its EOS *after* STOP ACK, on the old UDP SID.
            // A normal Stop retires the SID immediately; the archive opt-in
            // instead gives that final data packet time to reach its callback.
            var diagnosticStopBoard = new FakeEnfBoard { StopHardwareDiagnostics = true };
            using (var diagnosticDev = new EnfDevice(diagnosticStopBoard,
                diagnosticStopBoard.Source, null))
            {
                diagnosticDev.Open();
                var diagnosticRequest = new AcquisitionRequest {
                    SampleRateHz = 1000000, ResolutionBits = 8
                };
                diagnosticRequest.Channels.Add(new ChannelRequest { ChannelId = "CH1" });
                diagnosticDev.Configure(diagnosticRequest, EnfProtocol.TmRaw, 1);
                diagnosticDev.Start();
                diagnosticDev.Stop();
                EnfSessionFinals finals = diagnosticDev.LastFinals;
                SelfTestHost.Check(finals.Valid && finals.WideValid
                    && finals.HardwareDiagnosticsValid
                    && finals.AdcOvrLatchObservations[0] == 3u
                    && finals.AdcDmaErrorCodes[2] == 0x30u
                    && finals.DacUnderrunRecoveries[1] == 13u
                    && finals.DacRearmFailures[0] == 17u
                    && finals.AdcPollGapMaxUs == 1234u
                    && finals.AdcStageHighWater == 5678u,
                    "ordinary STOP parses the reliable HWD1 diagnostic suffix");
            }
            var fake = new FakeEnfBoard();
            using (var dev = new EnfDevice(fake, fake.Source, null))
            {
                dev.Open();
                var req = new AcquisitionRequest { SampleRateHz = 1000000, ResolutionBits = 8 };
                req.Channels.Add(new ChannelRequest { ChannelId = "CH1" });
                dev.Configure(req, EnfProtocol.TmRaw, 1);
                int codes = 0;
                dev.RawAdcAvailable += delegate(object sender, EnfRawAdcEventArgs e)
                { Interlocked.Add(ref codes, e.Codes[0].Length); };
                dev.Start();
                ushort flags = (ushort)(1 | (EnfProtocol.FmtI8 << 1));
                fake.PushData(EnfTestBytes.Concat(EnfProtocol.StreamHeader(1, flags, 0),
                    EnfTestBytes.U32(1000000), new byte[4], EnfProtocol.Chunk(0, new byte[] { 1, 2 })));
                using (var ack = new ManualResetEvent(false))
                {
                    fake.AfterStopAck = delegate { ack.Set(); }; // after the fake's STOP ACK
                    Exception senderFailure = null;
                    var senderThread = new Thread(delegate()
                    {
                        try
                        {
                            if (!ack.WaitOne(1000)) throw new InvalidOperationException("STOP ACK not observed");
                            Thread.Sleep(25); // exercise actual post-ACK wait, not a pre-ACK EOS
                            fake.PushData(EnfTestBytes.Concat(EnfProtocol.StreamHeader(1, flags, 1),
                                EnfTestBytes.U32(1000002), new byte[4], EnfProtocol.Chunk(0, new byte[] { 3, 4 })));
                            fake.PushEos(2, 4, 4);
                        }
                        catch (Exception ex) { senderFailure = ex; }
                    });
                    senderThread.Start();
                    bool marker = dev.StopAndObserveTail(1000);
                    senderThread.Join();
                    SelfTestHost.Check(senderFailure == null && marker && Volatile.Read(ref codes) == 4
                        && dev.LastEndOfSession != null && dev.LastEndOfSession.Sid == 1
                        && dev.DseqGaps == 0 && dev.State == DeviceState.Idle,
                        "RAW archive STOP keeps SID and callback live through post-ACK data + same-SID EOS");
                }
            }
            var frozen = new FakeEnfBoard { AcqStopDrainReplies = 2 };
            using (var dev = new EnfDevice(frozen, frozen.Source, null))
            {
                dev.Open();
                var req = new AcquisitionRequest { SampleRateHz = 1000000, ResolutionBits = 8 };
                req.Channels.Add(new ChannelRequest { ChannelId = "CH1" });
                dev.Configure(req, EnfProtocol.TmRaw, 1);
                dev.Start();
                frozen.AfterStopAck = delegate { frozen.PushEos(0, 440000, 439000); };
                bool observed = dev.StopAndObserveTail(1000);
                SelfTestHost.Check(observed && frozen.CommandCount(EnfProtocol.CmdStop) == 3
                    && dev.LastFinals.Valid && dev.LastEndOfSession != null
                    && dev.State == DeviceState.Idle,
                    "STOP: frozen TX tail retries typed DRN with fresh sequences before EOS");
            }
            var repairedBoard = new FakeEnfBoard();
            using (var dev = new EnfDevice(repairedBoard, repairedBoard.Source, null))
            {
                dev.Open();
                var req = new AcquisitionRequest { SampleRateHz = 1000000, ResolutionBits = 16 };
                req.Channels.Add(new ChannelRequest { ChannelId = "CH1" });
                req.Channels.Add(new ChannelRequest { ChannelId = "CH2" });
                dev.Configure(req, EnfProtocol.TmRaw, 1);
                var left = new List<short>();
                var right = new List<short>();
                var indices = new List<long>();
                object resultGate = new object();
                dev.RawAdcAvailable += delegate(object sender, EnfRawAdcEventArgs frame)
                {
                    lock (resultGate)
                    {
                        indices.Add(frame.FirstSampleIndex);
                        left.AddRange(frame.Codes[0]);
                        right.AddRange(frame.Codes[1]);
                    }
                };
                dev.Start();
                Func<uint, byte[]> packet = delegate(uint dseq)
                {
                    return EnfTestBytes.Concat(EnfProtocol.StreamHeader(1, 1, dseq),
                        EnfTestBytes.U32(1000000u + dseq * 2u), new byte[4],
                        EnfProtocol.Chunk(0, I16Data((short)(10 + 2 * dseq), (short)(11 + 2 * dseq))),
                        EnfProtocol.Chunk(1, I16Data((short)(20 + 2 * dseq), (short)(21 + 2 * dseq))));
                };
                repairedBoard.PushData(packet(0));
                repairedBoard.RetainForReplay(packet(1)); // first UDP copy lost
                repairedBoard.PushData(packet(2));
                WaitFor(delegate { lock (resultGate) return left.Count == 6; }, 3000);
                repairedBoard.PushData(packet(1)); // original arrives late after its replay
                repairedBoard.AfterStopAck = delegate { repairedBoard.PushEos(3, 6, 6); };
                bool tail = dev.StopAndObserveTail(1000);
                lock (resultGate)
                {
                    SelfTestHost.Check(tail && repairedBoard.CommandCount(EnfProtocol.CmdReplayGet) >= 1
                        && dev.DseqGaps == 0 && dev.WireGapSamples == 0
                        && dev.OutOfOrderDatagrams == 1 && dev.RecoveredUdpDatagrams >= 1
                        && indices.Count == 3 && indices[0] == 0 && indices[1] == 2 && indices[2] == 4
                        && left.Count == 6 && right.Count == 6
                        && left[0] == 10 && left[2] == 12 && left[4] == 14
                        && right[0] == 20 && right[2] == 22 && right[4] == 24,
                        "RAW replay: missing 2-channel datagram restored byte-exact in shared grid order before EOS");
                }
            }
            // Planar-only consumers must negotiate repair without an archive.
            // The fake retains missing bytes before sending the suffix; the
            // real store must see a contiguous, byte-exact common grid.
            foreach (bool retained in new[] { true, false })
            {
                var planarBoard = new FakeEnfBoard();
                using (var dev = new EnfDevice(planarBoard, planarBoard.Source, null))
                {
                    dev.Open();
                    var req = new AcquisitionRequest { SampleRateHz = 1000000, ResolutionBits = 16 };
                    req.Channels.Add(new ChannelRequest { ChannelId = "CH1" });
                    req.Channels.Add(new ChannelRequest { ChannelId = "CH2" });
                    dev.Configure(req, EnfProtocol.TmRaw, 1);
                    using (var live = new PlanarLiveSession(dev, SampleCodeFormat.Int16,
                        new[] { 0, 1 }, 65536, null, new[] { "CH1", "CH2" }))
                    {
                        dev.Start();
                        Func<uint, byte[]> packet = delegate(uint seq)
                        {
                            return EnfTestBytes.Concat(EnfProtocol.StreamHeader(1, 1, seq),
                                EnfTestBytes.U32(1000000u + seq * 2u), new byte[4],
                                EnfProtocol.Chunk(0, I16Data((short)(10 + 2 * seq), (short)(11 + 2 * seq))),
                                EnfProtocol.Chunk(1, I16Data((short)(20 + 2 * seq), (short)(21 + 2 * seq))));
                        };
                        planarBoard.PushData(packet(0));
                        if (retained) planarBoard.RetainForReplay(packet(1));
                        planarBoard.PushData(packet(2));
                        WaitFor(delegate { return retained ? live.IngestedFrames >= 3 : dev.ReplayFailures > 0 && live.IngestedFrames >= 2; }, 5000);
                        var snap = live.Store.CaptureSnapshot();
                        var times = new double[6]; var values = new[] { new double[6], new double[6] };
                        var maps = new[] { ChannelLinearMap.Identity(16), ChannelLinearMap.Identity(16) };
                        bool copied = retained && live.Store.TryCopySynchronizedDisplayPoints(snap, snap.FirstValidG, 6, maps, times, values);
                        bool ok = dev.ReplaySetupStatus == "enabled" && planarBoard.CommandCount(EnfProtocol.CmdReplaySetup) == 1
                            && planarBoard.CommandCount(EnfProtocol.CmdReplayGet) >= 1
                            && (retained ? dev.ReplayFailures == 0 && dev.RecoveredUdpDatagrams >= 1
                                && dev.DseqGaps == 0 && live.Store.Gaps.TotalMissingSamples == 0 && copied
                                && values[0][2] == 12 && values[1][2] == 22
                                : dev.ReplayFailures == 1 && dev.DseqGaps == 1
                                    && live.Store.Gaps.TotalMissingSamples == 2 && live.SampleIndexEstimated);
                        var display = new PlanarDisplayFrameBuilder(live.Store, 16, 4);
                        bool displayOk = display.TryBuildWithProcessing(0, 0.00000625, maps,
                            new[] { false, false }, null, AcquireMode.Sample, 1, 1, 1)
                            && display.Mode == PlanarDisplayFrameBuilder.FrameMode.Points
                            && display.FirstIndex == 0 && display.EndIndexExclusive == 6 && display.Count == 6;
                        for (int i = 0; i < 6 && displayOk; i++)
                        {
                            displayOk &= Math.Abs(display.Times[i] - i / 1000000.0) < 1e-12;
                            for (int ch = 0; ch < 2; ch++)
                            {
                                double value = display.Values[ch][i];
                                if (!retained && (i == 2 || i == 3)) displayOk &= double.IsNaN(value);
                                else displayOk &= value == (ch == 0 ? 10 : 20) + i;
                            }
                        }
                        SelfTestHost.Check(displayOk, retained
                            ? "repaired fake UDP gap reaches both display planes in exact order"
                            : "unrecoverable fake UDP gap reaches both display planes as NaNs, not a joined trace");
                        SelfTestHost.Check(ok, retained ? "planar-only RAW replay restores a missing packet before Store publication"
                            : "planar-only expired replay keeps the gap and marks the suffix estimated",
                            "setup=" + dev.ReplaySetupStatus + " requests=" + dev.ReplayRequests
                            + " repaired=" + dev.RecoveredUdpDatagrams + " failures=" + dev.ReplayFailures
                            + " gaps=" + dev.DseqGaps + " storeMissing=" + live.Store.Gaps.TotalMissingSamples
                            + " frames=" + live.IngestedFrames + " estimated=" + live.SampleIndexEstimated);
                        planarBoard.AfterStopAck = delegate { planarBoard.PushEos(3, 6, 6); };
                        dev.Stop();
                    }
                }
            }
            var startupPlanar = new FakeEnfBoard();
            using (var dev = new EnfDevice(startupPlanar, startupPlanar.Source, null))
            {
                dev.Open();
                var req = new AcquisitionRequest { SampleRateHz = 1000000, ResolutionBits = 16 };
                req.Channels.Add(new ChannelRequest { ChannelId = "CH1" });
                dev.Configure(req, EnfProtocol.TmRaw, 1);
                using (var live = new PlanarLiveSession(dev, SampleCodeFormat.Int16, new[] { 0 }, 65536, null, new[] { "CH1" }))
                {
                    Func<uint, byte[]> packet = delegate(uint seq)
                    {
                        return EnfTestBytes.Concat(EnfProtocol.StreamHeader(1, 1, seq),
                            EnfTestBytes.U32(1000000u + seq * 2u), new byte[4],
                            EnfProtocol.Chunk(0, I16Data((short)(1 + seq * 2), (short)(2 + seq * 2))));
                    };
                    startupPlanar.BeforeStartAck = delegate
                    {
                        startupPlanar.PushData(packet(0));
                        startupPlanar.RetainForReplay(packet(1));
                        startupPlanar.PushData(packet(2));
                    };
                    dev.Start();
                    WaitFor(delegate { return live.IngestedFrames >= 3; }, 5000);
                    var commands = startupPlanar.CommandSequence();
                    SelfTestHost.Check(dev.StartupBufferedDatagrams >= 2 && dev.RecoveredUdpDatagrams >= 1
                        && live.IngestedFrames == 3 && live.Store.Gaps.TotalMissingSamples == 0
                        && commands.IndexOf(EnfProtocol.CmdReplaySetup) >= 0
                        && commands.IndexOf(EnfProtocol.CmdReplaySetup) < commands.IndexOf(EnfProtocol.CmdStart),
                        "planar replay is negotiated before START and repairs its buffered prefix before publication",
                        "buffered=" + dev.StartupBufferedDatagrams + " recovered=" + dev.RecoveredUdpDatagrams
                        + " frames=" + live.IngestedFrames + " gaps=" + live.Store.Gaps.TotalMissingSamples);
                    startupPlanar.AfterStopAck = delegate { startupPlanar.PushEos(3, 6, 6); };
                    dev.Stop();
                }
            }
            // Firmware cache depth and host hold depth are independent: a
            // missing original/replay already in flight may arrive after more
            // than 4096 newer packets. At the host's exact cap, a duplicate
            // must not consume another slot or falsely abandon the run.
            var lateBoard = new FakeEnfBoard { DropReplay = true };
            using (var entered = new ManualResetEvent(false))
            using (var release = new ManualResetEvent(false))
            using (var dev = new EnfDevice(lateBoard, lateBoard.Source, null))
            {
                dev.Open();
                var req = new AcquisitionRequest { SampleRateHz = 1000000, ResolutionBits = 16 };
                req.Channels.Add(new ChannelRequest { ChannelId = "CH1" });
                dev.Configure(req, EnfProtocol.TmRaw, 1);
                int frames = 0, wrongOrder = 0;
                dev.PlanarDataAvailable += delegate(object sender, PlanarFrameEventArgs e)
                {
                    if (e.Group.FirstSampleIndex != frames) wrongOrder++;
                    frames++;
                };
                dev.Start();
                lateBoard.BeforeReplayGet = delegate { entered.Set(); release.WaitOne(30000); };
                Func<uint, byte[]> packet = delegate(uint seq)
                {
                    return EnfTestBytes.Concat(EnfProtocol.StreamHeader(1, 1, seq),
                        EnfTestBytes.U32(1000000u + seq), new byte[4],
                        EnfProtocol.Chunk(0, I16Data((short)(seq % 30000))));
                };
                bool ready = false, held = false, delivered = false, staleRefused = false, staleStopRefused = false, nextHoleRepaired = false;
                try
                {
                    lateBoard.Source.Raise(packet(0));
                    lateBoard.Source.Raise(packet(2));
                    ready = entered.WaitOne(5000);
                    if (ready)
                    {
                        uint last = (uint)EnfDevice.ReplayHostWindowDatagrams + 1u;
                        for (uint seq = 3; seq <= last; seq++) lateBoard.Source.Raise(packet(seq));
                        lateBoard.Source.Raise(packet(last)); // duplicate at the full bounded map
                        held = EnfDevice.ReplayHostWindowDatagrams == 65536 && dev.ReplayFailures == 0
                            && dev.ReplayPendingHighWater == EnfDevice.ReplayHostWindowDatagrams
                            && dev.ReplaySpanHighWater == (uint)EnfDevice.ReplayHostWindowDatagrams;
                        lateBoard.Source.Raise(packet(1)); // late original, still byte-exact
                        delivered = dev.ReplayFailures == 0 && dev.DseqGaps == 0 && wrongOrder == 0
                            && frames == EnfDevice.ReplayHostWindowDatagrams + 2;
                        // The STOP path may also observe pending work just
                        // before it is repaired. Recheck under the same gate.
                        var flags = System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic;
                        int generation = (int)typeof(EnfDevice).GetField("_repairGeneration", flags).GetValue(dev);
                        var abandon = typeof(EnfDevice).GetMethod("AbandonRecovery", flags);
                        staleStopRefused = !(bool)abandon.Invoke(dev,
                            new object[] { (byte)1, generation, "stale stop result", null, true });
                        // Model the exact interleaving after a worker inspected
                        // an ORDER response for dseq 1, but before it commits
                        // failure: a late original filled 1 and a NEW hole is
                        // already waiting. Invoke the real atomic failure path.
                        lateBoard.Source.Raise(packet(last + 2u));
                        bool abandoned = (bool)abandon.Invoke(dev, new object[] { (byte)1, generation, "stale replay result", (uint?)1u, false });
                        staleRefused = !abandoned && dev.ReplayFailures == 0 && !dev.WireAxisEstimated;
                        lateBoard.Source.Raise(packet(last + 1u));
                        nextHoleRepaired = dev.ReplayFailures == 0 && dev.DseqGaps == 0 && wrongOrder == 0
                            && frames == EnfDevice.ReplayHostWindowDatagrams + 4;
                    }
                }
                finally { release.Set(); }
                SelfTestHost.Check(ready && staleRefused && staleStopRefused && nextHoleRepaired,
                    "stale replay or STOP failure cannot abandon recovered data or a later hole",
                    "ready=" + ready + " staleRefused=" + staleRefused + " staleStopRefused=" + staleStopRefused + " nextHoleRepaired=" + nextHoleRepaired
                    + " failures=" + dev.ReplayFailures + " gaps=" + dev.DseqGaps);
                SelfTestHost.Check(ready && held && delivered,
                    "ENF packet replay holds a full bounded host window including a duplicate until a late original fills the hole",
                    "ready=" + ready + " held=" + held + " delivered=" + delivered + " frames=" + frames
                    + " wrongOrder=" + wrongOrder + " high=" + dev.ReplayPendingHighWater
                    + " failures=" + dev.ReplayFailures + " detail=" + dev.ReplayFailureDetail);
                dev.Stop();
            }
            // GPT-R283: one abandoned hole must not freeze the replay worker
            // for the rest of the session. His 2026-12-06 bench (build
            // e3d5353) lost dseq 330204 board-side, the worker abandoned it —
            // and the software then never repaired anything again: gaps grew
            // ~200/s for 84 s with replayReq frozen at 5397. A LATER shallow
            // hole must be requested and served from the board's replay
            // cache; the abandoned hole itself is never re-requested.
            var freezeBoard = new FakeEnfBoard { DropReplay = true };
            using (var dev = new EnfDevice(freezeBoard, freezeBoard.Source, null))
            {
                dev.Open();
                var req = new AcquisitionRequest { SampleRateHz = 1000000, ResolutionBits = 16 };
                req.Channels.Add(new ChannelRequest { ChannelId = "CH1" });
                dev.Configure(req, EnfProtocol.TmRaw, 1);
                int frames = 0;
                dev.PlanarDataAvailable += delegate { frames++; };
                dev.Start();
                // The first transmission of dseq 1 and dseq 3 is "lost on the
                // wire"; the board's cache keeps both (RetainForReplay runs
                // before the swallow), a replay of either is delivered.
                var swallow = new System.Collections.Generic.HashSet<uint> { 1u, 3u };
                freezeBoard.DatagramSender = delegate(byte[] dgram, byte transport)
                {
                    if (dgram.Length >= 12 && dgram[5] == 1
                        && swallow.Remove(EnfProtocol.ReadU32(dgram, 8)))
                        return; // lost on the wire, never reached the host
                    freezeBoard.Source.Raise(dgram);
                };
                Func<uint, byte[]> packet = delegate(uint seq)
                {
                    return EnfTestBytes.Concat(EnfProtocol.StreamHeader(1, 1, seq),
                        EnfTestBytes.U32(1000000u + seq), new byte[4],
                        EnfProtocol.Chunk(0, I16Data((short)(seq % 30000))));
                };
                freezeBoard.PushData(packet(0));
                freezeBoard.PushData(packet(1)); // swallowed; dseq 2 arrives after it
                freezeBoard.PushData(packet(2)); // held; deep hole at 1
                // The repair worker abandons dseq 1 after three failed
                // attempts (DropReplay: StOk but never the datagram).
                WaitFor(delegate { return dev.ReplayFailures == 1; }, 10000);
                bool abandoned = dev.ReplayFailures == 1 && dev.WireAxisEstimated
                    && dev.DseqGaps == 1;
                // A LATER shallow hole must still be repairable: the board now
                // replays from its cache.
                freezeBoard.DropReplay = false;
                freezeBoard.PushData(packet(3)); // swallowed on FIRST transmit only; cached
                freezeBoard.PushData(packet(4)); // held; shallow hole at 3
                WaitFor(delegate { return frames >= 4; }, 10000);
                bool reAsked = dev.ReplayRequests > 3; // the first abandon consumed exactly 3
                bool filled = frames == 4 && dev.DseqGaps == 1
                    && dev.ReplayFailures == 1; // the filled hole must NOT add a failure or a gap
                SelfTestHost.Check(abandoned && reAsked && filled,
                    "an abandoned hole re-arms the replay path instead of freezing it for the session",
                    "abandoned=" + abandoned + " failures=" + dev.ReplayFailures
                    + " gaps=" + dev.DseqGaps + " requests=" + dev.ReplayRequests
                    + " frames=" + frames + " axisEstimated=" + dev.WireAxisEstimated);
                dev.Stop();
            }
            // Exceeding the new bound must still fail honestly; the extra
            // host cushion must never manufacture or hide an evicted hole.
            var limitBoard = new FakeEnfBoard { DropReplay = true };
            using (var entered = new ManualResetEvent(false))
            using (var release = new ManualResetEvent(false))
            using (var dev = new EnfDevice(limitBoard, limitBoard.Source, null))
            {
                dev.Open();
                var req = new AcquisitionRequest { SampleRateHz = 1000000, ResolutionBits = 16 };
                req.Channels.Add(new ChannelRequest { ChannelId = "CH1" });
                dev.Configure(req, EnfProtocol.TmRaw, 1);
                dev.PlanarDataAvailable += delegate { };
                dev.Start();
                limitBoard.BeforeReplayGet = delegate { entered.Set(); release.WaitOne(30000); };
                Func<uint, byte[]> packet = delegate(uint seq)
                {
                    return EnfTestBytes.Concat(EnfProtocol.StreamHeader(1, 1, seq),
                        EnfTestBytes.U32(1000000u + seq), new byte[4],
                        EnfProtocol.Chunk(0, I16Data((short)(seq % 30000))));
                };
                bool ready = false, visibleFailure = false;
                try
                {
                    limitBoard.Source.Raise(packet(0));
                    limitBoard.Source.Raise(packet(2));
                    ready = entered.WaitOne(5000);
                    if (ready)
                    {
                        limitBoard.Source.Raise(packet((uint)EnfDevice.ReplayHostWindowDatagrams + 2u));
                        visibleFailure = dev.ReplayFailures == 1 && dev.WireAxisEstimated && dev.DseqGaps > 0
                            && dev.ReplaySpanHighWater == (uint)(EnfDevice.ReplayHostWindowDatagrams + 1)
                            && dev.ReplayFailureDetail.Contains("ahead=" + (EnfDevice.ReplayHostWindowDatagrams + 1).ToString(System.Globalization.CultureInfo.InvariantCulture))
                            && dev.ReplayFailureDetail.Contains("hostWindow=" + EnfDevice.ReplayHostWindowDatagrams.ToString(System.Globalization.CultureInfo.InvariantCulture));
                    }
                }
                finally { release.Set(); }
                SelfTestHost.Check(ready && visibleFailure,
                    "ENF packet replay exceeding the host window exposes the gap and marks the axis estimated",
                    "ready=" + ready + " visibleFailure=" + visibleFailure + " failures=" + dev.ReplayFailures
                    + " gaps=" + dev.DseqGaps + " detail=" + dev.ReplayFailureDetail);
                dev.Stop();
            }

            // ---- R700: an abandonment must report where the STREAM had got to,
            // not just where the hole is.
            //
            // On 2026-12-05 the failure detail gave `next=259759`, but nothing
            // in it said what the highest dseq seen was. To work out the lag I
            // subtracted the ingress counter (272393) from the hole -- and
            // ingress also counts replay replies, so that arithmetic was
            // meaningless. The conclusion I drew from it (a 12,634-packet lag)
            // was contradicted by spanHigh in the same line.
            // That number is now recorded and reported as streamLag.
            var lagBoard = new FakeEnfBoard { DropReplay = true };
            using (var entered = new ManualResetEvent(false))
            using (var release = new ManualResetEvent(false))
            using (var dev = new EnfDevice(lagBoard, lagBoard.Source, null))
            {
                dev.Open();
                var req = new AcquisitionRequest { SampleRateHz = 1000000, ResolutionBits = 16 };
                req.Channels.Add(new ChannelRequest { ChannelId = "CH1" });
                dev.Configure(req, EnfProtocol.TmRaw, 1);
                dev.PlanarDataAvailable += delegate { };
                dev.Start();
                lagBoard.BeforeReplayGet = delegate { entered.Set(); release.WaitOne(30000); };
                Func<uint, byte[]> packet = delegate(uint seq)
                {
                    return EnfTestBytes.Concat(EnfProtocol.StreamHeader(1, 1, seq),
                        EnfTestBytes.U32(1000000u + seq), new byte[4],
                        EnfProtocol.Chunk(0, I16Data((short)(seq % 30000))));
                };
                bool ready = false, tracks = false, named = false;
                uint highest = 0;
                string detail = "";
                try
                {
                    lagBoard.Source.Raise(packet(0));
                    // 1 is the hole: it is deliberately never raised. Raising
                    // it would fill the hole and leave nothing to measure --
                    // my first version of this test did exactly that and would
                    // have passed while testing nothing.
                    lagBoard.Source.Raise(packet(2));
                    ready = entered.WaitOne(5000);
                    if (ready)
                    {
                        // 499 more past the hole. Highest seen becomes 500 and
                        // the span becomes 499 -- both from dseq alone, never
                        // from an ingress counter that also counts replay
                        // replies.
                        for (uint seq = 3u; seq <= 500u; seq++)
                            lagBoard.Source.Raise(packet(seq));
                        highest = dev.ReplayHighestSeenDseq;
                        tracks = highest == 500u
                            && dev.ReplaySpanHighWater == 499u;
                        // Force the abandonment by running past the window.
                        for (uint seq = 501u; seq <= (uint)EnfDevice.ReplayHostWindowDatagrams + 3u; seq++)
                            lagBoard.Source.Raise(packet(seq));
                        detail = dev.ReplayFailureDetail ?? "";
                        named = dev.ReplayFailures == 1
                            && detail.Contains("highestSeen=")
                            && detail.Contains("streamLag=");
                    }
                }
                finally { release.Set(); }
                SelfTestHost.Check(ready && tracks && named,
                    "replay abandonment reports the stream lag from dseq alone, never from an ingress counter",
                    "ready=" + ready + " highest=" + highest
                    + " tracks=" + tracks + " named=" + named + " detail=" + detail);
                dev.Stop();
            }
            // An old firmware's explicit refusal is a best-effort fallback;
            // archive/Required remain fail-closed before START.
            var planarOld = new FakeEnfBoard { ReplaySupported = false };
            using (var dev = new EnfDevice(planarOld, planarOld.Source, null))
            {
                dev.Open();
                var req = new AcquisitionRequest { SampleRateHz = 1000000, ResolutionBits = 16 };
                req.Channels.Add(new ChannelRequest { ChannelId = "CH1" });
                dev.Configure(req, EnfProtocol.TmRaw, 1);
                dev.PlanarDataAvailable += delegate { };
                dev.Start();
                SelfTestHost.Check(dev.ReplaySetupStatus == "unsupported" && planarOld.CommandCount(EnfProtocol.CmdStart) == 1,
                    "planar best-effort replay explicitly falls back only on unsupported firmware");
                dev.Stop();
            }
            var planarDisabled = new FakeEnfBoard();
            using (var dev = new EnfDevice(planarDisabled, planarDisabled.Source, null))
            {
                dev.Open();
                var req = new AcquisitionRequest { SampleRateHz = 1000000, ResolutionBits = 16 };
                req.Channels.Add(new ChannelRequest { ChannelId = "CH1" });
                dev.Configure(req, EnfProtocol.TmRaw, 1);
                dev.PlanarDataAvailable += delegate { };
                dev.ReplayPolicy = UdpReplayPolicy.Disabled;
                dev.Start();
                bool blockedChange = false;
                try { dev.ReplayPolicy = UdpReplayPolicy.Required; }
                catch (InvalidOperationException) { blockedChange = true; }
                SelfTestHost.Check(blockedChange && dev.ReplaySetupStatus == "disabled"
                    && planarDisabled.CommandCount(EnfProtocol.CmdReplaySetup) == 0,
                    "replay disabled avoids negotiation and policy is frozen for the run");
                dev.Stop();
            }
            var planarRequired = new FakeEnfBoard { ReplaySupported = false };
            using (var dev = new EnfDevice(planarRequired, planarRequired.Source, null))
            {
                dev.Open();
                var req = new AcquisitionRequest { SampleRateHz = 1000000, ResolutionBits = 16 };
                req.Channels.Add(new ChannelRequest { ChannelId = "CH1" });
                dev.Configure(req, EnfProtocol.TmRaw, 1);
                dev.PlanarDataAvailable += delegate { };
                dev.ReplayPolicy = UdpReplayPolicy.Required;
                bool refused = false;
                try { dev.Start(); } catch (InvalidOperationException) { refused = true; }
                SelfTestHost.Check(refused && planarRequired.CommandCount(EnfProtocol.CmdStart) == 0,
                    "required planar replay refuses START on unsupported firmware");
            }
            var archiveDisabled = new FakeEnfBoard();
            using (var dev = new EnfDevice(archiveDisabled, archiveDisabled.Source, null))
            {
                dev.Open();
                var req = new AcquisitionRequest { SampleRateHz = 1000000, ResolutionBits = 16 };
                req.Channels.Add(new ChannelRequest { ChannelId = "CH1" });
                dev.Configure(req, EnfProtocol.TmRaw, 1);
                dev.RawAdcAvailable += delegate { };
                dev.ReplayPolicy = UdpReplayPolicy.Disabled;
                bool refused = false;
                try { dev.Start(); } catch (InvalidOperationException) { refused = true; }
                SelfTestHost.Check(refused && archiveDisabled.CommandCount(EnfProtocol.CmdStart) == 0,
                    "disabled replay cannot silently downgrade the RAW archive integrity contract");
            }
            var damagedHead = new FakeEnfBoard();
            using (var dev = new EnfDevice(damagedHead, damagedHead.Source, null))
            {
                dev.Open();
                var req = new AcquisitionRequest { SampleRateHz = 1000000, ResolutionBits = 16 };
                req.Channels.Add(new ChannelRequest { ChannelId = "CH1" });
                dev.Configure(req, EnfProtocol.TmRaw, 1);
                var codes = new List<short>();
                dev.RawAdcAvailable += delegate(object sender, EnfRawAdcEventArgs frame)
                { lock (codes) codes.AddRange(frame.Codes[0]); };
                dev.Start();
                byte[] good = EnfTestBytes.Concat(EnfProtocol.StreamHeader(1, 1, 0),
                    EnfTestBytes.U32(1000000), new byte[4], EnfProtocol.Chunk(0, I16Data(7, 8)));
                byte[] bad = (byte[])good.Clone();
                bad[21] = 0xFF; // expected dseq, invalid chunk length; no later dseq to expose a hole
                damagedHead.RetainForReplay(good);
                // Corrupt the host's first UDP copy, not the board's cache.
                // PushData would also cache bad and overwrite good, making
                // this fixture an impossible byte-exact replay scenario.
                damagedHead.Source.Raise(bad);
                WaitFor(delegate { lock (codes) return codes.Count == 2; }, 3000);
                lock (codes)
                    SelfTestHost.Check(codes.Count == 2 && codes[0] == 7 && codes[1] == 8
                        && dev.RecoveredUdpDatagrams == 1 && dev.DseqGaps == 0,
                        "RAW replay repairs a rejected expected dseq even without a later packet",
                        "codes=" + codes.Count + " requests=" + dev.ReplayRequests
                        + " recovered=" + dev.RecoveredUdpDatagrams
                        + " failures=" + dev.ReplayFailures + " gaps=" + dev.DseqGaps);
                dev.Stop();
            }
            var missingEnd = new FakeEnfBoard();
            using (var dev = new EnfDevice(missingEnd, missingEnd.Source, null))
            {
                dev.Open();
                var req = new AcquisitionRequest { SampleRateHz = 1000000, ResolutionBits = 8 };
                req.Channels.Add(new ChannelRequest { ChannelId = "CH1" });
                dev.Configure(req, EnfProtocol.TmRaw, 1);
                dev.RawAdcAvailable += delegate { }; // negotiate bounded ENF packet replay
                dev.Start();
                missingEnd.PushData(EnfTestBytes.Concat(EnfProtocol.StreamHeader(1, 3, 0),
                    EnfTestBytes.U32(1000000), new byte[4],
                    EnfProtocol.Chunk(0, new byte[] { 12, 13 })));
                missingEnd.AfterStopAck = delegate
                {
                    // The original EOS was transmitted but lost as the
                    // LAST UDP packet. No later dseq exists to reveal a gap.
                    missingEnd.RetainForReplay(EnfTestBytes.Concat(
                        EnfProtocol.StreamHeader(1, 0, 1),
                        EnfProtocol.Chunk(EnfProtocol.ChEndOfSession,
                            EnfTestBytes.Concat(EnfTestBytes.U32(2), EnfTestBytes.U32(2)))));
                };
                bool tail = dev.StopAndObserveTail(1000);
                SelfTestHost.Check(tail && dev.DseqGaps == 0
                    && missingEnd.CommandCount(EnfProtocol.CmdReplayGet) >= 1
                    && dev.RecoveredUdpDatagrams >= 1
                    && dev.LastEndOfSession != null && dev.LastEndOfSession.Sid == 1,
                    "RAW replay: proactive post-ACK probe recovers the terminal EOS even with no later dseq");
            }
            var oldFlash = new FakeEnfBoard { ReplaySupported = false };
            using (var dev = new EnfDevice(oldFlash, oldFlash.Source, null))
            {
                dev.Open();
                var req = new AcquisitionRequest { SampleRateHz = 1000000, ResolutionBits = 8 };
                req.Channels.Add(new ChannelRequest { ChannelId = "CH1" });
                dev.Configure(req, EnfProtocol.TmRaw, 1);
                dev.RawAdcAvailable += delegate { };
                bool refused = false;
                try { dev.Start(); }
                catch (InvalidOperationException) { refused = true; }
                SelfTestHost.Check(refused && oldFlash.CommandCount(EnfProtocol.CmdStart) == 0,
                    "RAW archive requires explicit firmware replay negotiation before ADC START");
            }
            var expired = new FakeEnfBoard();
            using (var dev = new EnfDevice(expired, expired.Source, null))
            {
                dev.Open();
                var req = new AcquisitionRequest { SampleRateHz = 1000000, ResolutionBits = 16 };
                req.Channels.Add(new ChannelRequest { ChannelId = "CH1" });
                dev.Configure(req, EnfProtocol.TmRaw, 1);
                int alerts = 0;
                dev.RawAdcAvailable += delegate { };
                dev.RunIntegrityFaultObserved += delegate(string reason)
                { if (reason.Contains("unavailable")) Interlocked.Increment(ref alerts); };
                dev.Start();
                expired.PushData(EnfTestBytes.Concat(EnfProtocol.StreamHeader(1, 1, 0),
                    EnfTestBytes.U32(1000000), new byte[4], EnfProtocol.Chunk(0, I16Data(1, 2))));
                expired.PushData(EnfTestBytes.Concat(EnfProtocol.StreamHeader(1, 1, 2),
                    EnfTestBytes.U32(1000004), new byte[4], EnfProtocol.Chunk(0, I16Data(5, 6))));
                WaitFor(delegate { return Volatile.Read(ref alerts) != 0; }, 3000);
                SelfTestHost.Check(Volatile.Read(ref alerts) != 0 && dev.DseqGaps == 1
                    && dev.WireAxisEstimated && expired.CommandCount(EnfProtocol.CmdReplayGet) >= 1
                    && dev.ReplayPendingHighWater >= 1
                    && dev.ReplayFailureDetail.Contains("packet 1")
                    && dev.ReplayFailureDetail.Contains("last=status-0x04")
                    && dev.ReplayFailureDetail.Contains("pendingHigh=")
                    && dev.ReplayFailureDetail.Contains("hole_age_ms=")
                    && dev.ReplayFailureDetail.Contains("first_request_delay_ms=")
                    && dev.ReplayFailureDetail.Contains("first_request_pending=")
                    && dev.ReplayFailureDetail.Contains("last_command_ms="),
                    "RAW replay: expired datagram fails integrity explicitly with status and bounded queue evidence");
                dev.Stop();
                dev.Configure(req, EnfProtocol.TmRaw, 1);
                dev.Start();
                SelfTestHost.Check(dev.ReplayFailures == 0 && dev.ReplayPendingHighWater == 0
                    && dev.ReplaySpanHighWater == 0 && dev.ReplayFailureDetail == "none",
                    "RAW replay diagnostic evidence resets on the next START");
                dev.Stop();
            }
            // An ACK only proves firmware accepted REPLAY_GET. If every
            // replayed UDP copy is lost, the held suffix must fail openly.
            var lostReplay = new FakeEnfBoard { DropReplay = true };
            using (var dev = new EnfDevice(lostReplay, lostReplay.Source, null))
            {
                dev.Open();
                var req = new AcquisitionRequest { SampleRateHz = 1000000, ResolutionBits = 16 };
                req.Channels.Add(new ChannelRequest { ChannelId = "CH1" });
                dev.Configure(req, EnfProtocol.TmRaw, 1);
                int rawSuffix = 0, rawEstimated = 0, planarSuffix = 0, planarEstimated = 0, alerts = 0;
                dev.RawAdcAvailable += delegate(object sender, EnfRawAdcEventArgs e)
                {
                    if (e.FirstSampleIndex > 0)
                    {
                        if (e.SampleIndexEstimated) Interlocked.Increment(ref rawEstimated);
                        Interlocked.Increment(ref rawSuffix);
                    }
                };
                dev.PlanarDataAvailable += delegate(object sender, Enf.OcsFFT.Core.Acquisition.PlanarFrameEventArgs e)
                {
                    if (e.Group.FirstSampleIndex > 0)
                    {
                        if (e.Group.SampleIndexEstimated) Interlocked.Increment(ref planarEstimated);
                        Interlocked.Increment(ref planarSuffix);
                    }
                };
                dev.RunIntegrityFaultObserved += delegate(string reason) { Interlocked.Increment(ref alerts); };
                dev.Start();
                Func<uint, byte[]> packet = delegate(uint seq)
                {
                    return EnfTestBytes.Concat(EnfProtocol.StreamHeader(1, 1, seq),
                        EnfTestBytes.U32(1000000u + seq * 2u), new byte[4],
                        EnfProtocol.Chunk(0, I16Data((short)(1 + seq * 2), (short)(2 + seq * 2))));
                };
                lostReplay.PushData(packet(0));
                lostReplay.RetainForReplay(packet(1));
                lostReplay.PushData(packet(2));
                WaitFor(delegate { return Volatile.Read(ref alerts) > 0 && Volatile.Read(ref rawSuffix) > 0
                    && Volatile.Read(ref planarSuffix) > 0; }, 5000);
                SelfTestHost.Check(dev.ReplayFailures == 1 && dev.RecoveredUdpDatagrams == 0
                    && dev.DseqGaps == 1 && dev.WireAxisEstimated
                    && lostReplay.CommandCount(EnfProtocol.CmdReplayGet) >= 3
                    && dev.ReplayFailureDetail.Contains("last=ok-ack-copy-not-observed")
                    && dev.ReplayFailureDetail.Contains("attempts=3")
                    && Volatile.Read(ref alerts) > 0 && Volatile.Read(ref rawSuffix) == 1
                    && Volatile.Read(ref rawEstimated) == 1 && Volatile.Read(ref planarSuffix) == 1
                    && Volatile.Read(ref planarEstimated) == 1,
                    "RAW replay: failed retransmission marks held RAW and planar suffix estimated before delivery",
                    "requests=" + dev.ReplayRequests + " failures=" + dev.ReplayFailures
                    + " recovered=" + dev.RecoveredUdpDatagrams + " gaps=" + dev.DseqGaps
                    + " estimated=" + dev.WireAxisEstimated + " alerts=" + Volatile.Read(ref alerts)
                    + " raw=" + Volatile.Read(ref rawEstimated) + "/" + Volatile.Read(ref rawSuffix)
                    + " planar=" + Volatile.Read(ref planarEstimated) + "/" + Volatile.Read(ref planarSuffix));
                dev.Stop();
            }
            var withoutMarker = new FakeEnfBoard();
            using (var dev = new EnfDevice(withoutMarker, withoutMarker.Source, null))
            {
                dev.Open();
                var req = new AcquisitionRequest { SampleRateHz = 1000000, ResolutionBits = 8 };
                req.Channels.Add(new ChannelRequest { ChannelId = "CH1" });
                dev.Configure(req, EnfProtocol.TmRaw, 1);
                dev.Start();
                // A valid-looking END on an unrelated SID must not satisfy
                // the pending STOP for this run.
                withoutMarker.AfterStopAck = delegate
                {
                    withoutMarker.Source.Raise(EnfTestBytes.Concat(
                        EnfProtocol.StreamHeader(2, 0, 0),
                        EnfProtocol.Chunk(EnfProtocol.ChEndOfSession,
                            EnfTestBytes.Concat(EnfTestBytes.U32(7), EnfTestBytes.U32(7)))));
                };
                bool marker = dev.StopAndObserveTail(25);
                SelfTestHost.Check(!marker && dev.LastEndOfSession == null
                    && dev.State == DeviceState.Idle && dev.LastFinals.Valid,
                    "STOP ACK or foreign-SID EOS never certifies this run's terminal boundary");
            }
        }


        // R1 UDP ingress: socket reception must not execute parser/device
        // callbacks. The reader only copies into a bounded FIFO; one dedicated
        // dispatcher preserves packet order and owns each slot until callbacks
        // return. These loopback tests pin both the happy path and the overflow
        // accounting path of the production UdpDatagramSource.
        private static int ReserveUdpLoopbackPort()
        {
            using (var probe = new UdpClient(new IPEndPoint(IPAddress.Loopback, 0)))
                return ((IPEndPoint)probe.Client.LocalEndPoint).Port;
        }

        private static byte[] UdpSequencePayload(int sequence)
        {
            return new byte[]
            {
                (byte)(sequence & 0xFF), (byte)((sequence >> 8) & 0xFF),
                (byte)((sequence >> 16) & 0xFF), (byte)((sequence >> 24) & 0xFF),
                0x45, 0x4E, 0x46, 0x53
            };
        }

        private static int ReadUdpSequence(byte[] packet, int length)
        {
            if (packet == null || length < 4) return -1;
            return packet[0] | (packet[1] << 8) | (packet[2] << 16) | (packet[3] << 24);
        }

        private static void CheckStreamTransportSelection()
        {
            var tcpBoard = new FakeEnfBoard();
            var tcpOptions = new EnfDeviceOptions
            {
                ApplyStreamTransport = true,
                DataTransport = EnfDataTransport.Tcp,
                CommandTimeoutMs = 250
            };
            using (var tcpDevice = new EnfDevice(tcpBoard, tcpBoard.Source, tcpOptions))
            {
                tcpDevice.Open();
                List<byte> sequence = tcpBoard.CommandSequence();
                byte[] selectorPayload;
                byte selectorSeq;
                bool selectorSent = tcpBoard.LastPayloadOf(
                    EnfProtocol.CmdSetStreamTransport, out selectorPayload, out selectorSeq);
                SelfTestHost.Check(tcpDevice.State == DeviceState.Idle
                    && sequence.Count >= 5
                    && sequence[0] == EnfProtocol.CmdStop
                    && sequence[1] == EnfProtocol.CmdSetNet
                    && sequence[2] == EnfProtocol.CmdPing
                    && sequence[3] == EnfProtocol.CmdGetInfo
                    && sequence[4] == EnfProtocol.CmdSetStreamTransport
                    && selectorSent && selectorPayload.Length == 1
                    && selectorPayload[0] == EnfProtocol.StreamTransportTcp,
                    "R817 host Open: request TCP after UDP destination, PING and GET_INFO",
                    "commands=" + string.Join(",", sequence)
                        + " selector=" + (selectorPayload == null ? "missing" : Hex(selectorPayload)));
                SelfTestHost.Check(tcpBoard.LastResponseTransport == EnfProtocol.StreamTransportUdp
                    && tcpBoard.StreamTransport == EnfProtocol.StreamTransportTcp,
                    "R817 host Open: TCP selector ACK is received on the old UDP path before the board changes mode",
                    "ackPath=" + tcpBoard.LastResponseTransport
                        + " applied=" + tcpBoard.StreamTransport);
            }

            var returnBoard = new FakeEnfBoard
            {
                StreamTransport = EnfProtocol.StreamTransportTcp
            };
            var udpOptions = new EnfDeviceOptions
            {
                ApplyStreamTransport = true,
                DataTransport = EnfDataTransport.Udp,
                CommandTimeoutMs = 250
            };
            using (var udpDevice = new EnfDevice(returnBoard, returnBoard.Source, udpOptions))
            {
                udpDevice.Open();
                SelfTestHost.Check(returnBoard.LastResponseTransport == EnfProtocol.StreamTransportTcp
                    && returnBoard.StreamTransport == EnfProtocol.StreamTransportUdp,
                    "R817 host recovery: a process restarted while the board was on TCP can select UDP, with its ACK on TCP",
                    "ackPath=" + returnBoard.LastResponseTransport
                        + " applied=" + returnBoard.StreamTransport);
            }

            var legacyUdp = new FakeEnfBoard { StreamTransportSupported = false };
            using (var legacyUdpDevice = new EnfDevice(legacyUdp, legacyUdp.Source,
                new EnfDeviceOptions
                {
                    ApplyStreamTransport = true,
                    DataTransport = EnfDataTransport.Udp,
                    CommandTimeoutMs = 250
                }))
            {
                bool opened = true;
                try { legacyUdpDevice.Open(); }
                catch (Exception) { opened = false; }
                SelfTestHost.Check(opened && legacyUdpDevice.State == DeviceState.Idle
                    && legacyUdp.StreamTransport == EnfProtocol.StreamTransportUdp,
                    "R817 backwards compatibility: an old UDP-only board's BAD_CMD selector does not break the default UDP open");
            }

            var legacyTcp = new FakeEnfBoard { StreamTransportSupported = false };
            using (var legacyTcpDevice = new EnfDevice(legacyTcp, legacyTcp.Source,
                new EnfDeviceOptions
                {
                    ApplyStreamTransport = true,
                    DataTransport = EnfDataTransport.Tcp,
                    CommandTimeoutMs = 250
                }))
            {
                bool refused = false;
                try { legacyTcpDevice.Open(); }
                catch (NotSupportedException ex)
                {
                    refused = ex.Message.Contains("SET_STREAM_TRANSPORT");
                }
                SelfTestHost.Check(refused,
                    "R817 compatibility refusal: TCP gives a clear firmware-version error instead of waiting for a stream that cannot arrive");
            }
        }

        private static void CheckDualStreamIngress()
        {
            TcpListener listener = null;
            TcpClient peer = null;
            EnfDualDatagramSource dual = null;
            Thread acceptThread = null;
            int udpPort = 0;
            int tcpPort = 0;
            bool tcpConnected = false;
            bool listenerAccepted = false;
            bool bothDelivered = false;
            bool exactBytes = false;
            bool tcpObserved = false;
            string detail = "";

            try
            {
                listener = new TcpListener(IPAddress.Loopback, 0);
                listener.Start();
                tcpPort = ((IPEndPoint)listener.LocalEndpoint).Port;
                using (var udpProbe = new UdpClient(new IPEndPoint(IPAddress.Loopback, 0)))
                    udpPort = ((IPEndPoint)udpProbe.Client.LocalEndPoint).Port;

                using (var accepted = new ManualResetEvent(false))
                using (var delivered = new ManualResetEvent(false))
                {
                    var packets = new List<byte[]>();
                    object packetGate = new object();
                    dual = new EnfDualDatagramSource(
                        new UdpDatagramSource(udpPort, "127.0.0.1", 16),
                        new TcpStreamSource("127.0.0.1", tcpPort, 16));
                    dual.DatagramReceived += delegate(byte[] buffer, int length)
                    {
                        var copy = new byte[length];
                        Buffer.BlockCopy(buffer, 0, copy, 0, length);
                        lock (packetGate)
                        {
                            packets.Add(copy);
                            if (packets.Count >= 3) delivered.Set();
                        }
                    };
                    acceptThread = new Thread(delegate()
                    {
                        try
                        {
                            peer = listener.AcceptTcpClient();
                            accepted.Set();
                        }
                        catch (Exception) { }
                    });
                    acceptThread.IsBackground = true;
                    acceptThread.Name = "ENF TCP ingress self-test accept";
                    acceptThread.Start();

                    dual.Start();
                    tcpConnected = dual.WaitForTcpConnected(3000);
                    listenerAccepted = accepted.WaitOne(1000);
                    if (tcpConnected && listenerAccepted && peer != null)
                    {
                        byte[] udpPacket = EnfProtocol.StreamHeader(1, 0, 0x11223344u);
                        byte[] tcpPacket = EnfProtocol.StreamHeader(2, 0, 0xA1B2C3D4u);
                        using (var sender = new UdpClient(AddressFamily.InterNetwork))
                            sender.Send(udpPacket, udpPacket.Length,
                                new IPEndPoint(IPAddress.Loopback, udpPort));

                        byte[] firstRecord = EnfTcpRecordFraming.Encode(tcpPacket, tcpPacket.Length);
                        byte[] secondPacket = EnfProtocol.StreamHeader(3, 0, 0x55667788u);
                        byte[] secondRecord = EnfTcpRecordFraming.Encode(secondPacket, secondPacket.Length);
                        NetworkStream stream = peer.GetStream();
                        stream.Write(firstRecord, 0, 1); // split the LE16 prefix
                        stream.Write(firstRecord, 1, 4); // finish prefix + partial ENFS header
                        byte[] coalesced = new byte[firstRecord.Length - 5 + secondRecord.Length];
                        Buffer.BlockCopy(firstRecord, 5, coalesced, 0, firstRecord.Length - 5);
                        Buffer.BlockCopy(secondRecord, 0, coalesced,
                            firstRecord.Length - 5, secondRecord.Length);
                        stream.Write(coalesced, 0, coalesced.Length); // finish one + coalesce next
                        bothDelivered = delivered.WaitOne(3000);

                        byte[] gotUdp = null;
                        byte[] gotTcp = null;
                        byte[] gotTcpSecond = null;
                        lock (packetGate)
                        {
                            for (int i = 0; i < packets.Count; i++)
                            {
                                uint dseq = packets[i].Length >= 12
                                    ? EnfProtocol.ReadU32(packets[i], 8) : 0u;
                                if (dseq == 0x11223344u) gotUdp = packets[i];
                                if (dseq == 0xA1B2C3D4u) gotTcp = packets[i];
                                if (dseq == 0x55667788u) gotTcpSecond = packets[i];
                            }
                        }
                        exactBytes = ByteArraysEqual(gotUdp, udpPacket)
                            && ByteArraysEqual(gotTcp, tcpPacket)
                            && ByteArraysEqual(gotTcpSecond, secondPacket);
                        // TCP ingress observability parity: bytes, queue
                        // high-water and the per-run window must agree with
                        // what was actually delivered.
                        TcpStreamSource tcpSource = dual.Tcp;
                        long recordsBefore = tcpSource.ReceivedRecords;
                        long dispatchedBefore = tcpSource.DispatchedRecords;
                        tcpSource.BeginAcquisitionDiagnostics();
                        byte[] thirdPacket = EnfProtocol.StreamHeader(4, 0, 0x0BADF00Du);
                        byte[] thirdRecord = EnfTcpRecordFraming.Encode(thirdPacket, thirdPacket.Length);
                        peer.GetStream().Write(thirdRecord, 0, thirdRecord.Length);
                        bool thirdDispatched = false;
                        for (int attempt = 0; attempt < 100; attempt++)
                        {
                            if (tcpSource.DispatchedRecords >= dispatchedBefore + 1) { thirdDispatched = true; break; }
                            System.Threading.Thread.Sleep(20);
                        }
                        string tcpRunLine = tcpSource.EndAcquisitionDiagnostics("SELFTEST");
                        tcpObserved = thirdDispatched
                            && tcpSource.ReceivedRecords >= recordsBefore + 1
                            && tcpSource.ReceivedBytes == (long)tcpPacket.Length + secondPacket.Length + thirdPacket.Length
                            && tcpSource.QueuedRecords == tcpSource.DispatchedRecords
                            && tcpSource.DispatchQueueHighWatermark >= 1
                            && tcpSource.MalformedRecords == 0
                            && tcpRunLine != null
                            && tcpRunLine.Contains("records=1")
                            && tcpRunLine.Contains("TCP run ingress (SELFTEST)");
                        detail = "packets=" + packets.Count
                            + " udp=" + (gotUdp == null ? "missing" : "exact")
                            + " tcp=" + (gotTcp == null ? "missing" : "exact")
                            + " coalesced=" + (gotTcpSecond == null ? "missing" : "exact")
                            + " rxErrors=" + dual.ReceiveErrors
                            + " tcpBytes=" + tcpSource.ReceivedBytes
                            + " queued=" + tcpSource.QueuedRecords
                            + " dispatched=" + tcpSource.DispatchedRecords
                            + " qhigh=" + tcpSource.DispatchQueueHighWatermark;
                    }
                }
            }
            catch (Exception ex)
            {
                detail = ex.GetType().Name + ": " + ex.Message;
            }
            finally
            {
                if (dual != null) try { dual.Dispose(); } catch (Exception) { }
                if (peer != null) try { peer.Close(); } catch (Exception) { }
                if (listener != null) try { listener.Stop(); } catch (Exception) { }
                if (acceptThread != null && acceptThread.IsAlive)
                    acceptThread.Join(500);
            }

            SelfTestHost.Check(tcpConnected && listenerAccepted && bothDelivered
                && exactBytes && dual != null && dual.ReceiveErrors == 0,
                "R817 host ingress: dual UDP/TCP source preserves UDP datagrams and reassembles split/coalesced TCP records byte-exactly",
                detail);

            SelfTestHost.Check(tcpObserved,
                "R818 host ingress: the TCP path reports receive bytes, queue high-water and a per-run ingress line, with byte-exact accounting (no drop counters by design)",
                detail);
        }

        private static void CheckTcpEnfDeviceDataPath()
        {
            TcpListener listener = null;
            TcpClient boardPeer = null;
            EnfDualDatagramSource dual = null;
            EnfDevice device = null;
            UdpClient boardUdp = null;
            Thread acceptThread = null;
            int hostUdpPort = 0;
            bool accepted = false;
            bool opened = false;
            bool activeStreamTcp = false;
            bool configured = false;
            bool started = false;
            bool delivered = false;
            bool exact = false;
            byte selectorAckPath = 0xFF;
            byte dataPath = 0xFF;
            string detail = "";
            object boardSendGate = new object();

            try
            {
                listener = new TcpListener(IPAddress.Loopback, 0);
                listener.Start();
                int boardTcpPort = ((IPEndPoint)listener.LocalEndpoint).Port;
                using (var udpProbe = new UdpClient(new IPEndPoint(IPAddress.Loopback, 0)))
                    hostUdpPort = ((IPEndPoint)udpProbe.Client.LocalEndPoint).Port;
                IPEndPoint hostUdpEndPoint = new IPEndPoint(IPAddress.Loopback, hostUdpPort);
                boardUdp = new UdpClient(AddressFamily.InterNetwork);

                using (var acceptReady = new ManualResetEvent(false))
                using (var frameReady = new ManualResetEvent(false))
                {
                    var receivedFrames = new List<DeviceFrame>();
                    object frameGate = new object();
                    var fake = new FakeEnfBoard();
                    fake.DatagramSender = delegate(byte[] dgram, byte transport)
                    {
                        if (transport == EnfProtocol.StreamTransportUdp)
                        {
                            boardUdp.Send(dgram, dgram.Length, hostUdpEndPoint);
                            return;
                        }
                        byte[] record = EnfTcpRecordFraming.Encode(dgram, dgram.Length);
                        lock (boardSendGate)
                        {
                            if (boardPeer == null)
                                throw new InvalidOperationException("The host TCP client has not connected.");
                            NetworkStream stream = boardPeer.GetStream();
                            stream.Write(record, 0, record.Length);
                        }
                    };

                    dual = new EnfDualDatagramSource(
                        new UdpDatagramSource(hostUdpPort, "127.0.0.1", 64),
                        new TcpStreamSource("127.0.0.1", boardTcpPort, 64));
                    device = new EnfDevice(fake, dual, new EnfDeviceOptions
                    {
                        ApplyStreamTransport = true,
                        DataTransport = EnfDataTransport.Tcp,
                        VrefVolts = 3.3,
                        DestIp = "127.0.0.1",
                        DestPort = hostUdpPort,
                        SourceIp = "127.0.0.1",
                        CommandTimeoutMs = 500,
                        TcpConnectTimeoutMs = 3000
                    });
                    device.DataAvailable += delegate(object sender, DeviceDataEventArgs args)
                    {
                        lock (frameGate)
                        {
                            receivedFrames.Add(args.Frame);
                            frameReady.Set();
                        }
                    };

                    acceptThread = new Thread(delegate()
                    {
                        try
                        {
                            boardPeer = listener.AcceptTcpClient();
                            acceptReady.Set();
                        }
                        catch (Exception) { }
                    });
                    acceptThread.IsBackground = true;
                    acceptThread.Name = "ENF board TCP self-test accept";
                    acceptThread.Start();

                    device.Open();
                    opened = device.State == DeviceState.Idle;
                    activeStreamTcp = device.SelectedStreamTransport == EnfDataTransport.Tcp;
                    selectorAckPath = fake.LastResponseTransport;
                    bool transportSelected = fake.StreamTransport == EnfProtocol.StreamTransportTcp;
                    accepted = acceptReady.WaitOne(1000) && boardPeer != null
                        && transportSelected;

                    var request = new AcquisitionRequest();
                    request.Channels.Add(new ChannelRequest { ChannelId = "CH1" });
                    request.SampleRateHz = 1000000;
                    device.Configure(request);
                    configured = device.State == DeviceState.Armed;
                    device.Start();
                    started = device.State == DeviceState.Streaming;

                    fake.PushData(DatagramWithDseq(0));
                    dataPath = fake.LastDataTransport;
                    delivered = frameReady.WaitOne(3000);
                    lock (frameGate)
                    {
                        exact = receivedFrames.Count == 1
                            && receivedFrames[0].Channels.Count == 1
                            && receivedFrames[0].Channels[0].ChannelId == "CH1"
                            && receivedFrames[0].Channels[0].Analog.Length == 16
                            && receivedFrames[0].FirstSampleIndex == 0;
                    }
                    detail = "opened=" + opened + " stream=" + device.SelectedStreamTransport
                        + " configured=" + configured + " started=" + started
                        + " selectorAckPath=" + selectorAckPath + " dataPath=" + dataPath
                        + " frames=" + receivedFrames.Count + " rxErrors=" + dual.ReceiveErrors;
                    // The listener acceptance above proves the board-side
                    // peer is present before any post-switch control reply.
                    if (selectorAckPath != EnfProtocol.StreamTransportUdp) exact = false;
                    if (dataPath != EnfProtocol.StreamTransportTcp) exact = false;
                }
            }
            catch (Exception ex)
            {
                detail = ex.GetType().Name + ": " + ex.Message;
            }
            finally
            {
                if (device != null) try { device.Dispose(); } catch (Exception) { }
                if (dual != null) try { dual.Dispose(); } catch (Exception) { }
                if (boardPeer != null) try { boardPeer.Close(); } catch (Exception) { }
                if (boardUdp != null) try { boardUdp.Close(); } catch (Exception) { }
                if (listener != null) try { listener.Stop(); } catch (Exception) { }
                if (acceptThread != null && acceptThread.IsAlive)
                    acceptThread.Join(500);
            }

            SelfTestHost.Check(opened && activeStreamTcp && accepted && configured && started
                && delivered && exact,
                "R817 end-to-end host path: SET_STREAM_TRANSPORT ACK arrives over UDP, subsequent control/data records arrive over TCP and produce the same ENF frames",
                detail);
        }

        private static bool ByteArraysEqual(byte[] a, byte[] b)
        {
            if (a == null || b == null || a.Length != b.Length) return false;
            for (int i = 0; i < a.Length; i++) if (a[i] != b[i]) return false;
            return true;
        }

        private static void CheckUdpDispatchIsolation()
        {
            const int packetCount = 128;
            int callerThread = Thread.CurrentThread.ManagedThreadId;
            int callbackThread = 0;
            var received = new List<int>();
            var receivedGate = new object();
            bool payloadIntact = true;
            int orderedPort = ReserveUdpLoopbackPort();
            using (var firstCallback = new ManualResetEvent(false))
            using (var completed = new ManualResetEvent(false))
            using (var source = new UdpDatagramSource(orderedPort,
                "127.0.0.1", 256))
            {
                source.DatagramReceived += delegate(byte[] packet, int length)
                {
                    Interlocked.CompareExchange(ref callbackThread,
                        Thread.CurrentThread.ManagedThreadId, 0);
                    int sequence = ReadUdpSequence(packet, length);
                    bool first = sequence == 0;
                    lock (receivedGate)
                    {
                        received.Add(sequence);
                        if (length != 8 || packet[4] != 0x45 || packet[5] != 0x4E
                            || packet[6] != 0x46 || packet[7] != 0x53)
                            payloadIntact = false;
                        if (received.Count == packetCount) completed.Set();
                    }
                    if (first)
                    {
                        firstCallback.Set();
                        // Hold the consumer while the socket reader must keep
                        // receiving and queueing the remaining packets.
                        Thread.Sleep(150);
                    }
                };

                source.Start();
                using (var sender = new UdpClient(AddressFamily.InterNetwork))
                {
                    IPEndPoint target = new IPEndPoint(IPAddress.Loopback,
                        orderedPort);
                    // The test-only source listens on a port selected before
                    // construction; the helper below records that port.
                    for (int i = 0; i < packetCount; i++)
                    {
                        byte[] packet = UdpSequencePayload(i);
                        sender.Send(packet, packet.Length, target);
                        if (i == 0) firstCallback.WaitOne(2000);
                    }
                }

                bool allDispatched = completed.WaitOne(5000);
                source.Stop();

                int[] order;
                lock (receivedGate) order = received.ToArray();
                bool ordered = allDispatched && order.Length == packetCount;
                for (int i = 0; ordered && i < order.Length; i++)
                    ordered = order[i] == i;

                SelfTestHost.Check(ordered
                    && callbackThread != 0 && callbackThread != callerThread
                    && payloadIntact
                    && source.ReceivedDatagrams == packetCount
                    && source.ReceivedBytes == packetCount * 8
                    && source.QueuedDatagrams == packetCount
                    && source.DispatchedDatagrams == packetCount
                    && source.QueueDroppedDatagrams == 0
                    && source.DispatchQueueHighWatermark > 1,
                    "R1 UDP ingress: socket reader stays independent, FIFO payloads remain ordered and unchanged",
                    "received=" + source.ReceivedDatagrams
                        + " dispatched=" + source.DispatchedDatagrams
                        + " qhigh=" + source.DispatchQueueHighWatermark
                        + " qdrop=" + source.QueueDroppedDatagrams
                        + " payload=" + payloadIntact
                        + " ordered=" + ordered);
            }

            // Deliberately block the consumer and use an eight-slot queue.
            // Overflow is expected here, but it must be counted and the worker
            // must still drain the retained prefix after the callback resumes.
            const int overflowPackets = 128;
            int overflowPort = ReserveUdpLoopbackPort();
            var overflowSeen = new List<int>();
            var overflowSeenGate = new object();
            using (var firstCallback = new ManualResetEvent(false))
            using (var releaseCallback = new ManualResetEvent(false))
            using (var source = new UdpDatagramSource(overflowPort, "127.0.0.1", 8))
            {
                source.DatagramReceived += delegate(byte[] packet, int length)
                {
                    int sequence = ReadUdpSequence(packet, length);
                    lock (overflowSeenGate) overflowSeen.Add(sequence);
                    if (sequence == 0)
                    {
                        firstCallback.Set();
                        releaseCallback.WaitOne(5000);
                    }
                };

                source.Start();
                source.BeginAcquisitionDiagnostics();
                using (var sender = new UdpClient(AddressFamily.InterNetwork))
                {
                    var target = new IPEndPoint(IPAddress.Loopback, overflowPort);
                    byte[] first = UdpSequencePayload(0);
                    sender.Send(first, first.Length, target);
                    bool consumerBlocked = firstCallback.WaitOne(2000);
                    for (int i = 1; i < overflowPackets; i++)
                    {
                        byte[] packet = UdpSequencePayload(i);
                        sender.Send(packet, packet.Length, target);
                    }
                    Thread.Sleep(100);
                    int highWater = source.DispatchQueueHighWatermark;
                    long dropped = source.QueueDroppedDatagrams;
                    releaseCallback.Set();
                    source.Stop();
                    string runDiagnostics = source.EndAcquisitionDiagnostics("SELFTEST");

                    int[] retained;
                    lock (overflowSeenGate) retained = overflowSeen.ToArray();
                    bool retainedOrder = retained.Length == 8;
                    for (int i = 0; retainedOrder && i < retained.Length; i++)
                        retainedOrder = retained[i] == i;
                    SelfTestHost.Check(consumerBlocked && highWater == 8 && dropped > 0
                        && source.DispatchQueueDepth == 0
                        && source.DispatchedDatagrams == 8
                        && source.ReceivedDatagrams == overflowPackets
                        && retainedOrder
                        && runDiagnostics != null
                        && runDiagnostics.Contains("rx=128dg/")
                        && runDiagnostics.Contains("qdrop=120dg/")
                        && runDiagnostics.Contains("qhigh=8dg/"),
                        "R1 UDP ingress: queue saturation is bounded, counted, and the per-run ingress snapshot agrees",
                        "received=" + source.ReceivedDatagrams
                            + " dispatched=" + source.DispatchedDatagrams
                            + " retained=" + retained.Length
                            + " ordered=" + retainedOrder
                            + " qhigh=" + highWater + " qdrop=" + dropped
                            + " depth=" + source.DispatchQueueDepth);
                }
            }

            // Subscription ownership is captured at ingress, not when a
            // queued datagram eventually reaches the dispatcher.
            int snapshotPort = ReserveUdpLoopbackPort();
            bool snapshotPacketsQueued = false;
            var oldSeen = new List<int>();
            var newSeen = new List<int>();
            var oldSeenGate = new object();
            var newSeenGate = new object();
            using (var firstCallback = new ManualResetEvent(false))
            using (var releaseCallback = new ManualResetEvent(false))
            using (var completed = new ManualResetEvent(false))
            using (var source = new UdpDatagramSource(snapshotPort, "127.0.0.1", 16))
            {
                Action<byte[], int> oldHandler = delegate(byte[] packet, int length)
                {
                    int sequence = ReadUdpSequence(packet, length);
                    lock (oldSeenGate) oldSeen.Add(sequence);
                    if (sequence == 0)
                    {
                        firstCallback.Set();
                        releaseCallback.WaitOne(5000);
                    }
                };
                Action<byte[], int> newHandler = delegate(byte[] packet, int length)
                {
                    int sequence = ReadUdpSequence(packet, length);
                    lock (newSeenGate) newSeen.Add(sequence);
                    if (sequence == 3) completed.Set();
                };
                source.DatagramReceived += oldHandler;
                source.Start();

                using (var sender = new UdpClient(AddressFamily.InterNetwork))
                {
                    var target = new IPEndPoint(IPAddress.Loopback, snapshotPort);
                    for (int i = 0; i < 3; i++)
                    {
                        byte[] packet = UdpSequencePayload(i);
                        sender.Send(packet, packet.Length, target);
                        if (i == 0) firstCallback.WaitOne(2000);
                    }

                    var waitClock = System.Diagnostics.Stopwatch.StartNew();
                    while (source.QueuedDatagrams < 3 && waitClock.ElapsedMilliseconds < 2000)
                        Thread.Sleep(1);
                    snapshotPacketsQueued = source.QueuedDatagrams >= 3;

                    // Packets 0..2 have entered the FIFO under oldHandler.
                    source.DatagramReceived -= oldHandler;
                    source.DatagramReceived += newHandler;
                    byte[] fourth = UdpSequencePayload(3);
                    sender.Send(fourth, fourth.Length, target);
                    var fourthWait = System.Diagnostics.Stopwatch.StartNew();
                    while (source.QueuedDatagrams < 4 && fourthWait.ElapsedMilliseconds < 2000)
                        Thread.Sleep(1);
                    snapshotPacketsQueued = snapshotPacketsQueued && source.QueuedDatagrams >= 4;
                }

                // Let the old callback return only after packet 3 has captured
                // the new subscriber list at ingress.
                releaseCallback.Set();
                bool drained = completed.WaitOne(5000);
                source.Stop();
                int[] oldOrder, newOrder;
                lock (oldSeenGate) oldOrder = oldSeen.ToArray();
                lock (newSeenGate) newOrder = newSeen.ToArray();
                bool ownershipPreserved = drained
                    && oldOrder.Length == 3 && oldOrder[0] == 0
                    && oldOrder[1] == 1 && oldOrder[2] == 2
                    && newOrder.Length == 1 && newOrder[0] == 3;
                SelfTestHost.Check(snapshotPacketsQueued && ownershipPreserved
                    && source.QueuedDatagrams == 4
                    && source.DispatchedDatagrams == 4
                    && source.QueueDroppedDatagrams == 0,
                    "R1 UDP ingress: queued packets retain the subscriber snapshot from their arrival epoch",
                    "snapshotQueued=" + snapshotPacketsQueued
                        + " old=" + string.Join(",", oldOrder)
                        + " new=" + string.Join(",", newOrder)
                        + " queued=" + source.QueuedDatagrams
                        + " dispatched=" + source.DispatchedDatagrams);
            }
        }

        public static void Run()
        {
            SelfTestHost.Section("Transport/ENF device (R248)");
            CheckUdpDispatchIsolation();
            CheckStreamTransportSelection();
            CheckDualStreamIngress();
            CheckTcpEnfDeviceDataPath();
            var statusBoard = new FakeEnfBoard();
            using (var statusDevice = new EnfDevice(statusBoard, statusBoard.Source, null))
            {
                statusDevice.Open();
                EnfStatusSnapshot status = statusDevice.GetStatus(true);
                SelfTestHost.Check(status != null && status.DiagnosticsValid
                    && status.ClockValid && status.DataTxRefusalSeen
                    && status.DataTxRefusedTotal == 8UL
                    && status.DataTxRefusedWindow == 3UL
                    && status.PendingGridSamples == 1000u
                    && !status.SendBufferSupported
                    && statusBoard.GetStatusRequests == 1
                    && statusBoard.GetStatusResetRequests == 1
                    && statusBoard.GetStatusLastPayloadLength == 1,
                    "GET_STATUS: public device query requests the timed snapshot and reset bucket on the board's command plane");
            }
            var oldStatusBoard = new FakeEnfBoard { RejectGetStatusResetAsOldFlash = true };
            oldStatusBoard.GetStatusBody = EnfTestBytes.Concat(
                EnfProtocol.TlvU32(EnfProtocol.TagStatProduced, 7u),
                EnfProtocol.TlvU32(EnfProtocol.TagStatSent, 6u),
                EnfProtocol.TlvU32(EnfProtocol.TagStatDropped, 1u),
                EnfProtocol.Tlv(EnfProtocol.TagStatMbpsX10, new byte[] { 2 }));
            using (var oldStatusDevice = new EnfDevice(oldStatusBoard, oldStatusBoard.Source, null))
            {
                oldStatusDevice.Open();
                EnfStatusSnapshot oldStatus = oldStatusDevice.GetStatus(true);
                SelfTestHost.Check(oldStatus != null && !oldStatus.DiagnosticsValid
                    && oldStatus.Produced == 7u && oldStatus.Sent == 6u
                    && oldStatusBoard.GetStatusRequests == 2
                    && oldStatusBoard.GetStatusResetRequests == 0
                    && oldStatusBoard.GetStatusLastPayloadLength == 0,
                    "GET_STATUS: reset request falls back to an empty read on old firmware, preserving legacy counters without claiming reset");
            }
            if (string.Equals(Environment.GetEnvironmentVariable(ScopeDataTrace.EnvironmentVariable), "1", StringComparison.Ordinal))
            {
                var traceBoard = new FakeEnfBoard();
                using (var traceDevice = new EnfDevice(traceBoard, traceBoard.Source, null))
                using (var traceSession = new PlanarLiveSession(traceDevice, SampleCodeFormat.Int16, new[] { 0 }, 65536, null))
                {
                    if (traceSession.Trace != null)
                        ((IScopeDataTraceSource)traceDevice).SampleScopeDataTrace(traceSession.Trace);
                    string report = traceSession.Trace == null ? "" : traceSession.Trace.Snapshot("periodic");
                    SelfTestHost.Check(report.Contains("DeviceParser=") && !report.Contains("DeviceParser=0,")
                        && report.Contains("DeviceFrameLifetime=") && !report.Contains("DeviceFrameLifetime=0,")
                        && report.Contains("UdpLifetime=0,"),
                        "scope trace samples fake ENF parser and lifetime counters without inventing UDP-source counters");
                    object gate = typeof(EnfDevice).GetField("_gate", System.Reflection.BindingFlags.NonPublic
                        | System.Reflection.BindingFlags.Instance).GetValue(traceDevice);
                    using (var held = new ManualResetEventSlim(false))
                    using (var release = new ManualResetEventSlim(false))
                    {
                        var locker = new Thread(delegate()
                        {
                            lock (gate) { held.Set(); release.Wait(5000); }
                        });
                        locker.IsBackground = true;
                        locker.Start();
                        bool acquired = held.Wait(3000);
                        bool returnedWhileHeld = false;
                        try
                        {
                            var sampleDone = new ManualResetEventSlim(false);
                            var sampler = new Thread(delegate()
                            {
                                try { ((IScopeDataTraceSource)traceDevice).SampleScopeDataTrace(traceSession.Trace); }
                                finally { sampleDone.Set(); }
                            });
                            sampler.IsBackground = true;
                            sampler.Start();
                            returnedWhileHeld = acquired && sampleDone.Wait(2000);
                            release.Set();
                            bool joined = sampler.Join(6000);
                            returnedWhileHeld &= joined;
                            if (joined) sampleDone.Dispose();
                        }
                        finally { release.Set(); locker.Join(6000); }
                        SelfTestHost.Check(returnedWhileHeld && traceSession.Trace != null
                            && !traceSession.Trace.Snapshot("periodic").Contains("DeviceGateBusy=0,"),
                            "scope trace skips a busy ENF parser gate without blocking the sampler");
                    }
                }
            }
            var pacingBoard = new FakeEnfBoard();
            using (var clockOwner = new EnfDevice(pacingBoard, pacingBoard.Source, null))
            {
                object shared = clockOwner.ClockIdentityForChannel("CH1");
                bool common = object.ReferenceEquals(shared, clockOwner.ClockIdentityForChannel("CH2"));
                clockOwner.IndependentAdcTimers = true;
                bool distinct = !object.ReferenceEquals(clockOwner.ClockIdentityForChannel("CH1"),
                    clockOwner.ClockIdentityForChannel("CH2"));
                clockOwner.IndependentAdcTimers = false;
                SelfTestHost.Check(common && distinct
                    && object.ReferenceEquals(shared, clockOwner.ClockIdentityForChannel("CH2")),
                    "ENF ADC clock identity: shared TIM6 by default, distinct TIM6/TIM8 in Expert mode");
            }
            LogicTriggerTransportTests.Run();
            CheckLaProfileDescriptors();
            CheckB3LinkBudgetAndStartFault();
            CheckR760DialRateGuard();
            CheckB1StartupBuffering();
            CheckEarlyStartRecording();
            CheckPlanarFrameParity();
            CheckRawAdcArchiveHandoff();
            CheckArchiveStopMarker();

            var gridParser = new EnfStreamParser();
            gridParser.ConfigureLegacyGrid(1, 3);
            byte[] unevenGrid = EnfTestBytes.Concat(EnfProtocol.StreamHeader(1, 0, 0),
                EnfProtocol.Chunk(0, new byte[] { 1, 0, 2, 0 }),
                EnfProtocol.Chunk(1, new byte[] { 3, 0 }));
            bool unevenRejected = !gridParser.Feed(unevenGrid) && gridParser.TotalSamples(1) == 0
                && gridParser.MalformedDatagrams == 1;
            byte[] fullGrid = EnfTestBytes.Concat(EnfProtocol.StreamHeader(1, 0, 0),
                EnfProtocol.Chunk(0, new byte[] { 1, 0, 2, 0 }),
                EnfProtocol.Chunk(1, new byte[] { 3, 0, 4, 0 }));
            SelfTestHost.Check(unevenRejected && gridParser.Feed(fullGrid)
                && gridParser.TotalSamples(1) == 4 && gridParser.DseqGaps == 0,
                "ENF legacy: unequal channel chunks reject whole before same-sequence valid grid");

            // ---- the builders reproduce the golden response datagram -------
            // StreamHeader(sid 0, flags 0, dseq 0) + CTL_RESPONSE chunk must
            // equal the twin's RESPDG golden byte-for-byte. (The fw string
            // inside is the GOLDEN's — the documented capture — not the
            // current board's; the fake board below answers -p1f.)
            byte[] respDg = EnfTestBytes.Concat(EnfProtocol.StreamHeader(0, 0, 0),
                EnfProtocol.CtlResponseChunk((byte)(EnfProtocol.CmdPing | 0x80), 0x07,
                    EnfProtocol.StOk,
                    EnfTestBytes.Concat(EnfTestBytes.U32(123456), Encoding.ASCII.GetBytes("enf-hw 0.1.0-p1e"))));
            SelfTestHost.Check(Hex(respDg) ==
                "454E46530100000000000000FD170081070040E20100656E662D687720302E312E302D703165",
                "builders: header+chunk reproduce the golden response datagram",
                Hex(respDg));

            // ---- the SET_NET payload builder -----------------------------------
            // enf_ctl.c law: 6 bytes = the IPv4 address in dot order + the
            // port LITTLE-endian (payload[4] | payload[5]<<8).
            SelfTestHost.Check(Hex(EnfProtocol.SetNetPayload("192.168.137.1", 50000))
                == "C0A8890150C3",
                "builders: SET_NET payload 192.168.137.1:50000 -> C0 A8 89 01 50 C3 (dot-order IP + port LE)",
                Hex(EnfProtocol.SetNetPayload("192.168.137.1", 50000)));

            // ---- the happy-path scenario --------------------------------------
            var fake = new FakeEnfBoard();
            using (EnfDevice device = new EnfDevice(fake, fake.Source, null))
            {
                device.Open();
                SelfTestHost.Check(device.State == DeviceState.Idle, "open -> Idle");
                SelfTestHost.Check(device.Capabilities != null
                    && device.Capabilities.Firmware == "enf-hw 0.1.0-p1f"
                    && device.Capabilities.Model.Contains("STM32H743")
                    && device.Capabilities.Channels.Count == 3
                    && device.Capabilities.Channels[0].Id == "CH1"
                    && device.Capabilities.Channels[1].Id == "CH2"
                    && device.Capabilities.Channels[2].Id == "CH3"
                    && device.Capabilities.Channels[1].Profile.Unit == "V"
                    && device.Capabilities.Channels[0].Name.Contains("ADC3")
                    && device.Capabilities.Channels[2].Name.Contains("ADC1")
                    && device.Capabilities.MaxSampleRateHz == 6000000.0
                    && device.Capabilities.LinkBudgetBytesPerSecond == 10000000L
                    && device.Capabilities.DacChannelCount == 2
                    && device.Capabilities.DacPinNames.Count == 2
                    && device.Capabilities.DacPinNames[0] == "PA4"
                    && device.Capabilities.DacPinNames[1] == "PA5"
                    && device.Capabilities.LaChannelCount == 7
                    && device.Capabilities.LaPinNames.Count == 7
                    && device.Capabilities.LaPinNames[0] == "PH8"
                    && device.Capabilities.LaPinNames[2] == "PH11"
                    && device.Capabilities.LaSupportedGroups == 0x01,
                    "capabilities from GET_INFO (fw p1f, model, CH1=PF7/ADC3, CH2=PA6/ADC2, CH3=PA3/ADC1, 6.0 MHz silicon cap, 10 MB/s link budget)");
                SelfTestHost.Check(device.Capabilities.Channels[0].MinRateHz == 3663.0
                    && device.Capabilities.Channels[2].MaxRateHz == 6000000.0,
                    "the honest rate window in the caps (3663 Hz ARR floor .. 6.0 MS/s 8-bit 1.5c ceiling)");
                SelfTestHost.Check(fake.CommandCount(EnfProtocol.CmdStop) >= 1,
                    "open sent the blind STOP first (the leftover-session law)");
                List<byte> openSequence = fake.CommandSequence();
                SelfTestHost.Check(openSequence.Count >= 4
                    && openSequence[0] == EnfProtocol.CmdStop
                    && openSequence[1] == EnfProtocol.CmdSetNet
                    && openSequence[2] == EnfProtocol.CmdPing
                    && openSequence[3] == EnfProtocol.CmdGetInfo,
                    "open = blind STOP -> SET_NET (aim the stream at us) -> PING -> GET_INFO");
                byte[] netPayload;
                byte netSeq;
                SelfTestHost.Check(fake.LastPayloadOf(EnfProtocol.CmdSetNet,
                        out netPayload, out netSeq)
                    && Hex(netPayload) == "C0A8890150C3",
                    "SET_NET carries the bench default destination 192.168.137.1:50000",
                    netPayload == null ? "no SET_NET seen" : Hex(netPayload));

                var request = new AcquisitionRequest();
                request.Channels.Add(new ChannelRequest { ChannelId = "CH1" });
                request.SampleRateHz = 1000000;
                device.Configure(request);
                SelfTestHost.Check(device.State == DeviceState.Armed, "configure -> Armed");
                byte[] setPayload;
                byte seq;
                SelfTestHost.Check(fake.LastPayloadOf(EnfProtocol.CmdSetAcqConfig, out setPayload, out seq)
                    && Hex(setPayload) == "100101110110120440420F0013010014010023025500",
                    "configure sent the golden SET_ACQ_CONFIG payload", 
                    setPayload == null ? "no SET seen" : Hex(setPayload));

                var frames = new List<DeviceFrame>();
                device.DataAvailable += delegate(object s, DeviceDataEventArgs e)
                {
                    lock (frames) frames.Add(e.Frame);
                };

                device.Start();
                SelfTestHost.Check(device.State == DeviceState.Streaming, "start -> Streaming");

                // The session's datagram series: data 0, data 1, [2 LOST],
                // data 3 (the one gap), then STATS on 4. STATS rides the
                // session dseq too (the twin's captured STATS golden is
                // sid 3 / dseq 7) — an out-of-sequence stats push would
                // count a SECOND gap and the gap check would lie.
                fake.PushData(DatagramWithDseq(0));
                fake.PushData(DatagramWithDseq(1));
                fake.PushData(DatagramWithDseq(3));
                fake.PushStats(4);
                // Both artifacts land on the drainer thread, one datagram at
                // a time: wait for the 3 frames AND the surfaced STATS before
                // asserting anything (frames-first would race the stats push;
                // FIFO order means the gap was counted before the stats).
                WaitFor(delegate
                {
                    int frameCount;
                    lock (frames) frameCount = frames.Count;
                    return frameCount >= 3 && device.LastStats != null;
                }, 5000);

                SelfTestHost.Check(frames.Count == 3, "three frames arrived",
                    frames.Count.ToString(CultureInfo.InvariantCulture));
                if (frames.Count == 3)
                {
                    // GPT-F01 (the external audit's F-01, its exact catch):
                    // the lost datagram (dseq 2) is a HOLE on the axis now —
                    // the third frame lands at 48, MEASURED from the board's
                    // own timestamp (expected 1000032 µs, arrived 1000048).
                    // The old shape sewed the stream shut: 0/16/32 — the
                    // post-gap samples time-compressed into the lost
                    // datagram's slot and the downstream (which detects
                    // JUMPS, not losses) never saw a thing.
                    SelfTestHost.Check(frames[0].FirstSampleIndex == 0
                        && frames[1].FirstSampleIndex == 16
                        && frames[2].FirstSampleIndex == 48
                        && frames[0].SampleRateHz == 1000000.0,
                        "GPT-F01: frames land on the HONEST axis (0/16/48 — the lost datagram is a measured hole, never sewn to 32)");
                    SelfTestHost.Check(frames[0].Channels[0].ChannelId == "CH1"
                        && frames[0].Channels[0].Unit == "V"
                        && frames[0].Channels[0].Analog.Length == 16
                        && frames[0].Channels[0].Analog[0] == 0.0
                        && Math.Abs(frames[0].Channels[0].Analog[1]
                            - EnfVolts.ToVolts(-28672, 3.3)) < 1e-12,
                        "analog values in VOLTS (rail 0.0, second sample exact)");
                }
                SelfTestHost.Check(device.DseqGaps == 1,
                    "the dseq gap (0,1,3) is counted — never silent",
                    device.DseqGaps.ToString(CultureInfo.InvariantCulture));
                SelfTestHost.Check(device.WireGapSamples == 16,
                    "GPT-F01: the wire hole is COUNTED (16 samples, measured from the board's timestamp)",
                    device.WireGapSamples.ToString(CultureInfo.InvariantCulture));
                SelfTestHost.Check(device.LastStats != null
                    && device.LastStats.Produced == 440000u
                    && device.LastStats.Dropped == 1000u,
                    "STATS surfaced (produced 440000, dropped 1000)");
                SelfTestHost.Check(device.DatagramsReceived >= 10,
                    "every arriving datagram is counted (the open-wire diagnostic)",
                    device.DatagramsReceived.ToString(CultureInfo.InvariantCulture));

                device.Stop();
                SelfTestHost.Check(device.State == DeviceState.Idle, "stop -> Idle");
                SelfTestHost.Check(device.LastFinals.Valid
                    && device.LastFinals.Produced == 440000u
                    && device.LastFinals.Sent == 439000u
                    && device.LastFinals.Dropped == 1000u,
                    "finals reconciled from the STOP response");
                int stopsSeen = fake.CommandCount(EnfProtocol.CmdStop);
                device.Stop();
                SelfTestHost.Check(fake.CommandCount(EnfProtocol.CmdStop) == stopsSeen,
                    "stop when idle is a no-op (no duplicate command)");

                device.Close();
                SelfTestHost.Check(device.State == DeviceState.Disconnected, "close -> Disconnected");
                SelfTestHost.Check(fake.CommandCount(EnfProtocol.CmdStop) == stopsSeen + 1,
                    "close ALWAYS blind-stops (the closing law), even from Idle");
            }

            // ---- R282q (his 110/130 kHz bench): the ladder echo --------------
            // The firmware resolves the request onto the 240 MHz timer ladder
            // and echoes the ACTUAL (enf_config.c: "the echo is the RESOLVED
            // truth"). The old host law demanded echo == request, so every
            // off-ladder rate read as a stale answer and NEVER RAN (his bench:
            // 110 kHz and 130 kHz refused with the echo-mismatch text; the
            // ladder-exact 100/120/150/200/250 kHz all ran). The acceptance
            // now verifies the echo against the ladder's OWN twin, and every
            // rate the app computes reads the ECHO, never the request.
            var fakeLadder = new FakeEnfBoard { ResolveEchoRate = true };
            using (EnfDevice device = new EnfDevice(fakeLadder, fakeLadder.Source, null))
            {
                device.Open();
                var req110 = new AcquisitionRequest();
                req110.Channels.Add(new ChannelRequest { ChannelId = "CH1" });
                req110.SampleRateHz = 110000;
                device.Configure(req110);
                SelfTestHost.Check(device.State == DeviceState.Armed
                    && device.EffectiveSampleRateHz == 109991.0
                    && device.RequestedRateHz == 110000u,
                    "R282q: 110 kHz resolves on the ladder (the board echoes 109991) and RUNS — the app's grid is the ECHO, never the request",
                    "eff=" + device.EffectiveSampleRateHz.ToString(CultureInfo.InvariantCulture)
                        + " req=" + device.RequestedRateHz.ToString(CultureInfo.InvariantCulture));
                SelfTestHost.Check(device.EchoedAcqSummary != null
                    && device.EchoedAcqSummary.Contains("109.991 kS/s")
                    && device.EchoedAcqSummary.Contains("(req 110 kS/s, -9 Hz)"),
                    "R282q: the applied-settings summary names requested -> actual with the honest delta",
                    device.EchoedAcqSummary ?? "(null)");
                // an echo that is NEITHER the request NOR the ladder's rung is
                // still refused WITH BOTH NUMBERS — the stale-answer trap
                // keeps its teeth under the new acceptance.
                fakeLadder.RateEchoOverride = 123456;
                bool ladderRefused = false;
                string ladderRefusal = "";
                try
                {
                    device.Configure(req110);
                }
                catch (Exception ex) { ladderRefused = true; ladderRefusal = ex.Message; }
                // R290: THIS ASSERTION WAS PINNING THE OLD WORDING, NOT THE LAW.
                //
                // It demanded the literal "the 240 MHz ladder names 109991 Hz".
                // R289 removed the STM32 timer as the substrate: the ladder's cap
                // is now the DEVICE's announced ceiling, and on this fixture the
                // honest rung for a 110 kHz request is 110000, not the 109991 that
                // 240 MHz used to produce. The message therefore says:
                //
                //   "the rate echoed 123456 Hz (asked 110000 Hz, ladder would name
                //    123456... ); this device's ladder (cap 6000000 Hz) names
                //    110000 Hz for this request"
                //
                // The LAW under test is unchanged and is what is asserted now: the
                // echo is refused, and BOTH numbers appear in the refusal so the
                // operator can see the disagreement rather than a verdict. Pinning
                // the old sentence made a correct fix look like a regression --
                // the same mistake R286q recorded, made again in a different file.
                SelfTestHost.Check(ladderRefused
                    && ladderRefusal.Contains("the rate echoed 123456 Hz")
                    && ladderRefusal.Contains("ladder would name")
                    && ladderRefusal.Contains("this device's ladder")
                    && ladderRefusal.Contains("names 110000 Hz for this request"),
                    "R282q: a lying echo (neither request nor rung) is refused with BOTH numbers — the parity law stays armed",
                    ladderRefusal);
                device.Close();
            }

            // ---- R62: the straggler laws (S1-17 + S1-16's host half) ------

            // (a) THE DOOR: a response for an ALREADY-COMPLETED command
            // (nothing in flight — a late resend twin arriving idle). The
            // old shape parked it in _pending until the next Start (and
            // after 256 commands the seq wrap could serve it to a new
            // command with the wrong payload); the door drops it, counts
            // it, and the mailbox stays empty.
            var fakeStraggler = new FakeEnfBoard();
            using (EnfDevice deviceStraggler = new EnfDevice(fakeStraggler, fakeStraggler.Source, null))
            {
                deviceStraggler.Open();
                byte[] stragglerPayload;
                byte stragglerSeq;
                fakeStraggler.LastPayloadOf(EnfProtocol.CmdPing,
                    out stragglerPayload, out stragglerSeq);
                byte[] staleDgram = EnfTestBytes.Concat(
                    EnfProtocol.StreamHeader(0, 0, 900),
                    EnfProtocol.CtlResponseChunk(
                        (byte)(EnfProtocol.CmdPing | 0x80), stragglerSeq,
                        EnfProtocol.StOk, null));
                fakeStraggler.PushData(staleDgram);
                SelfTestHost.Check(deviceStraggler.StaleResponsesDropped == 1,
                    "R62 the straggler door: a response for a completed command (nothing in flight) "
                    + "is dropped and counted — the old shape parked it in the mailbox until the next Start");
                deviceStraggler.Close();
                SelfTestHost.Check(deviceStraggler.State == DeviceState.Disconnected,
                    "R62 the straggler door: close still completes after the straggler (the mailbox is clean)");
            }

            // (b) THE RE-EMITTING BOARD: every command answered TWICE (the
            // cache law, S1-16). The freshest answer matches, the twin
            // dies at the match or the exit sweep (counted), and the NEXT
            // command's answer is never stolen by a stale twin — open
            // runs its whole command sequence under the doubling.
            var fakeRe = new FakeEnfBoard();
            fakeRe.DoubleRespond = true;
            using (EnfDevice deviceRe = new EnfDevice(fakeRe, fakeRe.Source, null))
            {
                deviceRe.Open();
                SelfTestHost.Check(deviceRe.State == DeviceState.Idle
                    && deviceRe.StaleResponsesDropped >= 4,
                    "R62 the re-emitting board: open survives the doubled answers (STOP/SET_NET/PING/GET_INFO) "
                    + "and every twin is counted (" + deviceRe.StaleResponsesDropped + " dropped)");
                deviceRe.Close();
                SelfTestHost.Check(deviceRe.State == DeviceState.Disconnected
                    && deviceRe.StaleResponsesDropped >= 5,
                    "R62 the re-emitting board: close's doubled STOP matches its own answer (a stale twin "
                    + "never steals it) and the twin dies counted");
            }

            // ---- R681: the encoder caps negotiation and its LIFETIME --------
            // The static law can only see that `_encoderCaps = null;` sits
            // in Close(). This asserts the BEHAVIOUR, because the bug this
            // round found was a lifetime bug: the cache outlived the
            // connection, so the next board -- which after an unplug may be
            // a DIFFERENT board -- inherited the previous one's abilities.
            var fakeCaps = new FakeEnfBoard();
            using (EnfDevice deviceCaps = new EnfDevice(fakeCaps, fakeCaps.Source, null))
            {
                deviceCaps.Open();
                SelfTestHost.Check(deviceCaps.NegotiatedEncoderCaps == null
                    && fakeCaps.EncoderCapsQueries == 0,
                    "R681: Open does not negotiate 0x27 on its own — the caps are "
                        + "fetched when the encoder is used, not on every connect");

                EnfEncoderCaps first = deviceCaps.GetEncoderCaps();
                EnfEncoderCaps again = deviceCaps.GetEncoderCaps();
                SelfTestHost.Check(first != null && first.Negotiated
                    && first.MaxPoints == 4096
                    && first.SupportsContinuation
                    && ReferenceEquals(first, again)
                    && ReferenceEquals(first, deviceCaps.NegotiatedEncoderCaps)
                    && fakeCaps.EncoderCapsQueries == 1,
                    "R681: 0x27 is asked ONCE per connection and memoised — "
                        + "NegotiatedEncoderCaps reads it back without emitting a command");

                deviceCaps.Close();
                SelfTestHost.Check(deviceCaps.NegotiatedEncoderCaps == null,
                    "R681: closing the link FORGETS the negotiated caps — after an "
                        + "unplug the next board is asked again, never inherited");
            }

            // A board that predates R681 refuses 0x27, and that is a legal
            // answer: the host must fall back to exactly what it used to
            // assume and must not invent a capability it was never told of.
            var fakeOldCaps = new FakeEnfBoard { EncoderCapsSupported = false };
            using (EnfDevice deviceOld = new EnfDevice(fakeOldCaps, fakeOldCaps.Source, null))
            {
                deviceOld.Open();
                EnfEncoderCaps legacy = deviceOld.GetEncoderCaps();
                SelfTestHost.Check(legacy != null && !legacy.Negotiated
                    && legacy.MaxChunkWords == EnfProtocol.EncoderLegacyMaxChunkWords
                    && !legacy.SupportsContinuation
                    && !legacy.SupportsHeldStart
                    && !legacy.SupportsFiniteRepeat
                    && fakeOldCaps.EncoderCapsQueries == 1,
                    "R681: a pre-R681 board answering ST_BAD_CMD is LEGAL — the host "
                        + "falls back to the old constants with no invented features");
                deviceOld.Close();
            }

            // ---- the unreachable board: Open throws, never hangs -------------
            var silent = new FakeEnfBoard { Silent = true };
            using (EnfDevice device = new EnfDevice(silent, silent.Source,
                new EnfDeviceOptions { CommandTimeoutMs = 60 }))
            {
                bool threw = false;
                string thrownMessage = "";
                try { device.Open(); }
                catch (Exception ex) { threw = true; thrownMessage = ex.Message; }
                SelfTestHost.Check(threw, "a silent board makes Open throw (no hang)");
                SelfTestHost.Check(threw
                    && thrownMessage.Contains("0 ENFS packet(s) received since open")
                    && thrownMessage.Contains("receive-pump errors: 0"),
                    "the timeout carries its wire diagnostics (nothing arrived, the pump healthy)",
                    thrownMessage);
                SelfTestHost.Check(device.State == DeviceState.Disconnected,
                    "a failed Open leaves the device Disconnected");
            }

            // ---- the corrupted echo: Configure refuses ------------------------
            var liar = new FakeEnfBoard { CorruptEcho = true };
            using (EnfDevice device = new EnfDevice(liar, liar.Source, null))
            {
                device.Open();
                var request = new AcquisitionRequest();
                request.Channels.Add(new ChannelRequest { ChannelId = "CH1" });
                request.SampleRateHz = 200000;
                bool refused = false;
                try { device.Configure(request); }
                catch (InvalidOperationException) { refused = true; }
                SelfTestHost.Check(refused,
                    "a corrupted SET echo is refused (checksum+values law)");
                SelfTestHost.Check(device.State == DeviceState.Idle,
                    "a refused configure leaves the device Idle");
            }

            // ---- R251: the 3-channel session — one datagram, one
            //      MULTI-channel frame, lockstep on the grid --------------
            var fake3ch = new FakeEnfBoard();
            using (EnfDevice device = new EnfDevice(fake3ch, fake3ch.Source, null))
            {
                device.Open();
                var request = new AcquisitionRequest { SampleRateHz = 200000 };
                request.Channels.Add(new ChannelRequest { ChannelId = "CH1" });
                request.Channels.Add(new ChannelRequest { ChannelId = "CH2" });
                request.Channels.Add(new ChannelRequest { ChannelId = "CH3" });
                device.Configure(request);
                SelfTestHost.Check(device.State == DeviceState.Armed,
                    "3ch: configure CH1+CH2+CH3 arms (the R250 mask law)");
                byte[] setPayload3;
                byte seq3;
                SelfTestHost.Check(fake3ch.LastPayloadOf(EnfProtocol.CmdSetAcqConfig,
                        out setPayload3, out seq3)
                    && Hex(setPayload3) == "1001071101101204400D030013010014010023025500",
                    "3ch: the SET payload carries mask 0x07 (TLV 10 01 07 — bits 0/1/2 = CH1/CH2/CH3)",
                    setPayload3 == null ? "no SET seen" : Hex(setPayload3));

                var frames = new List<DeviceFrame>();
                device.DataAvailable += delegate(object s, DeviceDataEventArgs e)
                {
                    lock (frames) frames.Add(e.Frame);
                };
                device.Start();
                fake3ch.PushData(MultiChannelDatagram(0,
                    I16Data(0, -28672, 28672, -1, 1, -32768, 32767, 100),
                    I16Data(1234, -1234, 5678, -5678, 9, -9, 16384, -16384),
                    I16Data(-32768, 32767, 0, 0, 111, -111, 22222, -22222)));
                WaitFor(delegate
                {
                    int frameCount;
                    lock (frames) frameCount = frames.Count;
                    return frameCount >= 1;
                }, 5000);
                SelfTestHost.Check(frames.Count == 1,
                    "3ch: ONE frame per datagram (not one per channel)",
                    frames.Count.ToString(CultureInfo.InvariantCulture));
                if (frames.Count == 1)
                {
                    DeviceFrame frame = frames[0];
                    SelfTestHost.Check(frame.Channels.Count == 3
                        && frame.Channels[0].ChannelId == "CH1"
                        && frame.Channels[1].ChannelId == "CH2"
                        && frame.Channels[2].ChannelId == "CH3"
                        && frame.Channels[0].Unit == "V"
                        && frame.Channels[2].Unit == "V",
                        "3ch: the frame carries CH1+CH2+CH3 (caps order, volts)");
                    SelfTestHost.Check(frame.Channels[0].Analog.Length == 8
                        && frame.Channels[1].Analog.Length == 8
                        && frame.Channels[2].Analog.Length == 8,
                        "3ch: lockstep lengths (every channel 8 samples — one grid)");
                    SelfTestHost.Check(frame.FirstSampleIndex == 0
                        && frame.SampleRateHz == 200000.0
                        && device.SamplesEmitted == 8,
                        "3ch: index 0, the requested rate, 8 grid samples emitted");
                    SelfTestHost.Check(
                        Math.Abs(frames[0].Channels[0].Analog[1]
                            - EnfVolts.ToVolts(-28672, 3.3)) < 1e-12
                        && Math.Abs(frames[0].Channels[1].Analog[0]
                            - EnfVolts.ToVolts(1234, 3.3)) < 1e-12
                        && Math.Abs(frames[0].Channels[2].Analog[1]
                            - EnfVolts.ToVolts(32767, 3.3)) < 1e-12,
                        "3ch: each channel carries ITS OWN samples (CH1/CH2/CH3 exact)");
                }
                fake3ch.PushData(MultiChannelDatagram(1,
                    I16Data(5, 5, 5, 5, 5, 5, 5, 5),
                    I16Data(6, 6, 6, 6, 6, 6, 6, 6),
                    I16Data(7, 7, 7, 7, 7, 7, 7, 7)));
                WaitFor(delegate
                {
                    int frameCount;
                    lock (frames) frameCount = frames.Count;
                    return frameCount >= 2;
                }, 5000);
                SelfTestHost.Check(frames.Count == 2 && frames[1].FirstSampleIndex == 8,
                    "3ch: the second datagram continues the grid (index 8)",
                    frames.Count == 2
                        ? frames[1].FirstSampleIndex.ToString(CultureInfo.InvariantCulture)
                        : "frames: " + frames.Count.ToString(CultureInfo.InvariantCulture));
                SelfTestHost.Check(device.DseqGaps == 0,
                    "3ch: the dseq discipline holds on the shared series");
                device.Stop();
            }

            // ---- R64 (S2-05): Configure enforces the conversion ceiling.
            //      An unreported revision is conservatively 18 MHz, so
            //      at 810.5+8.5 cycles the ceiling is 18e6/819=21,978 Hz.
            //      Rev Y is 36 MHz / 819 = 43,956 Hz, but a fake board must
            //      not assume that faster revision before it is reported.
            var fakeCeiling = new FakeEnfBoard();
            using (EnfDevice deviceCeiling = new EnfDevice(fakeCeiling, fakeCeiling.Source, null))
            {
                deviceCeiling.Open();
                string ceilingWhy = null;
                try
                {
                    var requestCeiling = new AcquisitionRequest { SampleRateHz = 1000000, SampleTimeCyclesX10 = 8105 };
                    requestCeiling.Channels.Add(new ChannelRequest { ChannelId = "CH1" });
                    deviceCeiling.Configure(requestCeiling);
                }
                catch (ArgumentException ex)
                {
                    ceilingWhy = ex.Message;
                }
                SelfTestHost.Check(ceilingWhy != null && ceilingWhy.Contains("21978"),
                    "R64 unknown-revision sample-time ceiling: 1 MS/s at 810.5 cycles is refused by CONFIGURE "
                    + "(18 MHz / 819 = 21,978 Hz; no optimistic Rev Y assumption)",
                    ceilingWhy ?? "no refusal");
                var requestCeilOk = new AcquisitionRequest { SampleRateHz = 20000, SampleTimeCyclesX10 = 8105 };
                requestCeilOk.Channels.Add(new ChannelRequest { ChannelId = "CH1" });
                deviceCeiling.Configure(requestCeilOk);
                SelfTestHost.Check(deviceCeiling.State == DeviceState.Armed,
                    "R64 unknown-revision sample-time ceiling: 20 kS/s at 810.5 cycles still arms "
                    + "(below the conservative 21,978 Hz rung ceiling)");
                deviceCeiling.Close();
            }


            // ---- R251: the subset session — CH2+CH3 requested; an
            //      unrequested CH1 chunk on the wire is dropped flat -------
            var fakeSub = new FakeEnfBoard();
            using (EnfDevice device = new EnfDevice(fakeSub, fakeSub.Source, null))
            {
                device.Open();
                var request = new AcquisitionRequest { SampleRateHz = 200000 };
                request.Channels.Add(new ChannelRequest { ChannelId = "CH2" });
                request.Channels.Add(new ChannelRequest { ChannelId = "CH3" });
                device.Configure(request);
                byte[] setPayloadSub;
                byte seqSub;
                SelfTestHost.Check(fakeSub.LastPayloadOf(EnfProtocol.CmdSetAcqConfig,
                        out setPayloadSub, out seqSub)
                    && Hex(setPayloadSub) == "1001061101101204400D030013010014010023025500",
                    "subset: the SET payload carries mask 0x06 (TLV 10 01 06 — CH2+CH3, CH1 not packed)",
                    setPayloadSub == null ? "no SET seen" : Hex(setPayloadSub));

                var frames = new List<DeviceFrame>();
                device.DataAvailable += delegate(object s, DeviceDataEventArgs e)
                {
                    lock (frames) frames.Add(e.Frame);
                };
                device.Start();
                // the wire carries all THREE chunks (a foreign session's
                // habit) — only the requested two may surface
                fakeSub.PushData(MultiChannelDatagram(0,
                    I16Data(-28672, -28672, -28672, -28672),
                    I16Data(1234, 1234, 1234, 1234),
                    I16Data(-32768, 32768 - 1, 111, 22222)));
                WaitFor(delegate
                {
                    int frameCount;
                    lock (frames) frameCount = frames.Count;
                    return frameCount >= 1;
                }, 5000);
                SelfTestHost.Check(frames.Count == 1 && frames[0].Channels.Count == 2
                    && frames[0].Channels[0].ChannelId == "CH2"
                    && frames[0].Channels[1].ChannelId == "CH3",
                    "subset: the frame carries exactly the REQUESTED channels");
                SelfTestHost.Check(frames.Count == 1
                    && Math.Abs(frames[0].Channels[0].Analog[0]
                        - EnfVolts.ToVolts(1234, 3.3)) < 1e-12
                    && Math.Abs(frames[0].Channels[1].Analog[2]
                        - EnfVolts.ToVolts(111, 3.3)) < 1e-12,
                    "subset: the values are CH2's and CH3's (the CH1 chunk dropped flat)");
                device.Stop();
            }

            // ---- R251: the honest rate window — the caps refuse before
            //      the wire is ever touched (3663 Hz..2.0 MS/s) ------------
            var fakeWindow = new FakeEnfBoard();
            using (EnfDevice device = new EnfDevice(fakeWindow, fakeWindow.Source, null))
            {
                device.Open();
                bool refused = false;
                string why = "";
                try
                {
                    var request = new AcquisitionRequest { SampleRateHz = 3000 };
                    request.Channels.Add(new ChannelRequest { ChannelId = "CH1" });
                    device.Configure(request);
                }
                catch (ArgumentException ex) { refused = true; why = ex.Message; }
                SelfTestHost.Check(refused && why.Contains("3663"),
                    "below the ARR floor: refused locally with the honest bound (3663 Hz)",
                    why);
                refused = false;
                why = "";
                try
                {
                    var request = new AcquisitionRequest { SampleRateHz = 6500000, ResolutionBits = 8, SampleTimeCyclesX10 = 15 };
                    request.Channels.Add(new ChannelRequest { ChannelId = "CH1" });
                    device.Configure(request);
                }
                catch (ArgumentException ex) { refused = true; why = ex.Message; }
                SelfTestHost.Check(refused && why.Contains("6000000"),
                    "above the physical silicon ceiling: refused locally (6.0 MS/s @ 8-bit 1.5c)",
                    why);
                SelfTestHost.Check(device.State == DeviceState.Idle
                    && fakeWindow.CommandCount(EnfProtocol.CmdSetAcqConfig) == 0,
                    "the refusals never touched the wire (no SET_ACQ_CONFIG sent)");
            }

            // ---- Real wire-budget gate (10 MB/s on 100 Mbps Ethernet) ----
            SelfTestHost.Check(
                EnfStreamLimits.TotalStreamRateFits(500000.0, 3)
                && EnfStreamLimits.TotalStreamRateFits(1000000.0, 2)
                && EnfStreamLimits.TotalStreamRateFits(2000000.0, 1)
                && EnfStreamLimits.TotalStreamRateFits(100000.0, 4)
                && EnfStreamLimits.TotalStreamRateFits(1000000.0, 3)
                && !EnfStreamLimits.TotalStreamRateFits(2000000.0, 3)
                && !EnfStreamLimits.TotalStreamRateFits(1000000.0, 0)
                && !EnfStreamLimits.TotalStreamRateFits(0.0, 2)
                && EnfStreamLimits.MaxLinkBudgetBytesPerSecond == 10000000L,
                "wire budget gate: 3 x 500k, 2 x 1M, 1 x 2M, 3 x 1M all FIT 10 MB/s; 3 x 2M (12 MB/s) and degenerate asks are REFUSED");

            // ---- R280: the hardware-FFT parity plane. SET_FFT_CONFIG is
            //      the one command LEGAL WHILE STREAMING, and the 0xFC
            //      results events surface through FftResultsReceived.
            var fakeFft = new FakeEnfBoard();
            using (EnfDevice device = new EnfDevice(fakeFft, fakeFft.Source, null))
            {
                device.Open();
                var request = new AcquisitionRequest { SampleRateHz = 10000 };
                request.Channels.Add(new ChannelRequest { ChannelId = "CH1" });
                device.Configure(request);
                device.Start();
                SelfTestHost.Check(device.State == DeviceState.Streaming,
                    "R280: the session is streaming before the FFT config rides");
                device.SetFftConfig(new EnfFftConfig
                {
                    Enable = true,
                    Window = 3,
                    Size = 4096,
                    RemoveDc = true,
                    Channel = 0
                });
                byte[] fftSent;
                byte fftSeqSent;
                SelfTestHost.Check(fakeFft.LastPayloadOf(EnfProtocol.CmdSetFftConfig,
                    out fftSent, out fftSeqSent)
                    && fftSent.Length == 16
                    && fftSent[0] == EnfProtocol.TagFftEnable && fftSent[2] == 1
                    && fftSent[3] == EnfProtocol.TagFftWindow && fftSent[5] == 3
                    && fftSent[6] == EnfProtocol.TagFftSize
                    && fftSent[8] == 0x00 && fftSent[9] == 0x10
                    && fftSent[10] == EnfProtocol.TagFftRemoveDc && fftSent[12] == 1
                    && fftSent[13] == EnfProtocol.TagFftChannel && fftSent[15] == 0,
                    "R280: SET_FFT_CONFIG rode the wire MID-SESSION (enable/Blackman/4096/dc/ch0, 16 B)");
                SelfTestHost.Check(device.State == DeviceState.Streaming,
                    "R280: the session KEPT streaming (the live-change law)");
                SelfTestHost.Check(device.FftConfigEchoedRemoveDc,
                    "R280: the echo's remove-dc surfaced (the panel's DC fallback tell)");

                var received = new List<EnfFftResults>();
                device.FftResultsReceived += delegate(object s, EnfFftResultsEventArgs e)
                {
                    lock (received) received.Add(e.Results);
                };
                // the board streams ONE 0xFC results event (the C twin's
                // 47-byte golden payload)
                fakeFft.PushData(EnfTestBytes.Concat(
                    EnfProtocol.StreamHeader(1, 0, 1),
                    EnfProtocol.Chunk(EnfProtocol.ChEvent, Unhex(
                        "050700000087D612000000A03F6666663F9A997742" +
                        "3D0AD73E66667042295C1B419A9988426666BEC2" +
                        "6500030C0000"))));
                WaitFor(delegate
                {
                    int n;
                    lock (received) n = received.Count;
                    return n >= 1;
                }, 5000);
                bool okEvt;
                lock (received)
                {
                    okEvt = received.Count == 1 && received[0].Seq == 7u
                        && Math.Abs(received[0].F0Hz - 1234.567) < 0.0005
                        && Math.Abs(received[0].AmplitudeV - 1.25) < 1e-6
                        && Math.Abs(received[0].RmsV - 0.9) < 1e-6
                        && Math.Abs(received[0].NoiseFloorDb - -95.2) < 1e-4
                        && received[0].PeakBin == 101 && received[0].SizeLog2 == 12;
                }
                SelfTestHost.Check(okEvt,
                    "R280: the 0xFC event surfaced through FftResultsReceived (seq 7, f0 1234.567 Hz, A1 1.25 V)");

                // R281: the wire tap — the console's own view of the link.
                // One datagram in, one named line out (ENFS + dseq + the
                // chunk ids); the tap is silent while unsubscribed.
                string wireSeen = null;
                device.WireLine += delegate(string line) { wireSeen = line; };
                fakeFft.PushData(EnfTestBytes.Concat(
                    EnfProtocol.StreamHeader(1, 0, 2),
                    EnfProtocol.Chunk(EnfProtocol.ChEvent,
                        new byte[] { 0x01, 0x10, 0x01, 0x04, 0x40, 0x42, 0x0F, 0x00 })));
                WaitFor(delegate { return wireSeen != null; }, 5000);
                SelfTestHost.Check(wireSeen != null && wireSeen.Contains("ENFS")
                    && wireSeen.Contains("dseq=2") && wireSeen.Contains("FC"),
                    "R281: the wire tap names each datagram (ENFS dseq + chunk ids) — the console's own view");

                // the refusal laws, client-side and honest
                bool badSize = false;
                try { device.SetFftConfig(new EnfFftConfig { Enable = true, Size = 1000 }); }
                catch (ArgumentException) { badSize = true; }
                SelfTestHost.Check(badSize,
                    "R280: a non-power-of-two size is refused BEFORE the wire");
                device.Stop();

                // ---- R282: the transfer mode rides Configure ------------------
                // (his transfer order: the wire's aggregate family, selectable
                // from the PC — the echo must verify BOTH the mode and K)
                var xferReq = new AcquisitionRequest();
                xferReq.Channels.Add(new ChannelRequest { ChannelId = "CH1" });
                xferReq.SampleRateHz = 10000;
                device.Configure(xferReq, EnfProtocol.TmMinmax, (ushort)4);
                SelfTestHost.Check(device.State == DeviceState.Armed
                    && device.TransferMode == EnfProtocol.TmMinmax
                    && device.DecimK == 4
                    && Math.Abs(device.EffectiveSampleRateHz - 5000.0) < 1e-9
                    && (device.EchoedAcqSummary == null ? false
                        : device.EchoedAcqSummary.Contains("XFER MINMAX")
                        && device.EchoedAcqSummary.Contains("\u00f74")),
                    "R282: Configure(req, MINMAX, 4) — the echo verifies mode+K and the app receives the honest 5 kS/s grid",
                    device.EchoedAcqSummary);
                // R282h (his compiler's CS0168 x2): the xferPayload/xferSeq
                // pair was a dead leftover of the R282b rename — the
                // xferSetPayload/xferSetSeq pair below is the one the row
                // uses. Removed, not silenced.
                // R282b: the K TLV rides TAG-ASCENDING (0x15 lands between
                // the transfer tag and the SMP tag — NOT at the tail; my
                // first row guessed the tail and his bench caught it).
                // Parse the payload — the position can never lie again.
                byte[] xferSetPayload;
                byte xferSetSeq;
                if (!fakeFft.LastPayloadOf(EnfProtocol.CmdSetAcqConfig,
                        out xferSetPayload, out xferSetSeq))
                {
                    xferSetPayload = new byte[0];
                }
                {
                    List<KeyValuePair<byte, byte[]>> setTlvs;
                    bool okSetTlvs = EnfProtocol.TryParseTlvs(xferSetPayload, 0,
                        xferSetPayload.Length, out setTlvs);
                    bool hasK = false, hasSmpAfterK = false;
                    int kIdx = -1, smpIdx = -1;
                    for (int ti = 0; okSetTlvs && ti < setTlvs.Count; ti++)
                    {
                        if (setTlvs[ti].Key == EnfProtocol.TagDecimK)
                        {
                            kIdx = ti;
                            hasK = setTlvs[ti].Value.Length == 2
                                && setTlvs[ti].Value[0] == 4 && setTlvs[ti].Value[1] == 0;
                        }
                        if (setTlvs[ti].Key == EnfProtocol.TagSampleTime) smpIdx = ti;
                    }
                    if (hasK && kIdx >= 0 && smpIdx > kIdx) hasSmpAfterK = true;
                    SelfTestHost.Check(okSetTlvs && hasK && hasSmpAfterK,
                        "R282: the SET payload carries the K TLV (0x15, u16 LE K=4) with the aggregates — tag-ascending, before the SMP tag");
                }

                bool refusedK1 = false;
                try { device.Configure(xferReq, EnfProtocol.TmMinmax, 1); }
                catch (ArgumentException) { refusedK1 = true; }
                bool refusedRawK = false;
                try { device.Configure(xferReq, EnfProtocol.TmRaw, 4); }
                catch (ArgumentException) { refusedRawK = true; }
                SelfTestHost.Check(refusedK1 && refusedRawK,
                    "R282: the mode laws refuse K=1 aggregates and RAW-with-K BEFORE the wire");

                device.Stop();
            }

            // ---- R282m: the AWG upload — SetDacWaveform/SetDacStop against
            //      the fake board (a faithful mini enf_dac.c: config arms,
            //      chunks append at the board's own cursor, the completing
            //      chunk applies, every frame's echo is verified).
            var fakeAwg = new FakeEnfBoard();
            using (EnfDevice device = new EnfDevice(fakeAwg, fakeAwg.Source, null))
            {
                device.Open();
                var codes = new ushort[100];
                for (int i = 0; i < codes.Length; i++) codes[i] = (ushort)(2048 + i);
                EnfDacEcho finalEcho = device.SetDacWaveform(1, codes, 239, 999, 10.0);
                SelfTestHost.Check(finalEcho.Points == 100 && finalEcho.Psc == 239
                    && finalEcho.Arr == 999 && finalEcho.Received == 100
                    && finalEcho.Running && fakeAwg.DacIsRunning(1),
                    "R282m: a 100-point upload (one chunk) lands RUNNING — the final echo carries the board's own integers");
                SelfTestHost.Check(fakeAwg.DacCode(1, 0) == 2048
                    && fakeAwg.DacCode(1, 99) == 2147
                    && fakeAwg.DacCode(1, 50) == 2098,
                    "R282m: the table is stored VERBATIM (first 2048, [50] 2098, last 2147 — the ramp, word for word)");
                SelfTestHost.Check(fakeAwg.CommandCount(EnfProtocol.CmdSetDac) == 1
                    && fakeAwg.CommandCount(EnfProtocol.CmdSetDacData) == 1,
                    "R282m: the 100-point upload rode exactly 2 frames (config + one chunk)");

                var bigCodes = new ushort[1024];
                for (int i = 0; i < bigCodes.Length; i++) bigCodes[i] = (ushort)(i * 4);
                EnfDacEcho bigEcho = device.SetDacWaveform(0, bigCodes, 0, 3252, 997.0);
                SelfTestHost.Check(bigEcho.Received == 1024 && bigEcho.Running
                    && fakeAwg.DacCode(0, 1023) == 4092,
                    "R282m: a 1024-point upload splits 510+510+4 (the CodesPerChunk law) and completes RUNNING");
                SelfTestHost.Check(fakeAwg.CommandCount(EnfProtocol.CmdSetDacData) == 4,
                    "R282m: the 1024-point upload rode 3 data frames (510+510+4)");

                // the channel-independence law: ch0's upload left ch1 running
                SelfTestHost.Check(fakeAwg.DacIsRunning(1) && fakeAwg.DacIsRunning(0),
                    "R282m: both dock channels run SIDE BY SIDE (A and B, independent timers)");

                device.SetDacStop(1);
                SelfTestHost.Check(!fakeAwg.DacIsRunning(1) && fakeAwg.DacIsRunning(0),
                    "R282m: stopping ch1 parks only ch1 (ch0 keeps playing)");

                // the lost-storage law: a board that ACKs OK but does not
                // store is a FIRMWARE BUG — refused with the numbers (the
                // honest wall; a true response-loss resend rides the same
                // seq and the board's (cmd,seq) cache, never double-storing)
                var fakeLose = new FakeEnfBoard { DacLoseFirstData = true };
                using (EnfDevice device2 = new EnfDevice(fakeLose, fakeLose.Source, null))
                {
                    device2.Open();
                    var retryCodes = new ushort[600];
                    for (int i = 0; i < retryCodes.Length; i++) retryCodes[i] = (ushort)i;
                    bool lostRefused = false; string whyLost = null;
                    try { device2.SetDacWaveform(0, retryCodes, 119, 124, 1250.0); }
                    catch (InvalidOperationException ex)
                    { lostRefused = true; whyLost = ex.Message; }
                    SelfTestHost.Check(lostRefused && whyLost.Contains("progress")
                        && !fakeLose.DacIsRunning(0),
                        "R282m: an ACKed-but-not-stored chunk is refused with the numbers (510 sent, 0 stored)",
                        whyLost);
                }

                // the progress lie: a board that double-stores is refused WITH
                // THE NUMBERS, never silently accepted
                var fakeDouble = new FakeEnfBoard { DacDoubleStore = true };
                using (EnfDevice device3 = new EnfDevice(fakeDouble, fakeDouble.Source, null))
                {
                    device3.Open();
                    var lieCodes = new ushort[100];
                    bool progressRefused = false; string whyProgress = null;
                    try { device3.SetDacWaveform(0, lieCodes, 239, 999, 10.0); }
                    catch (InvalidOperationException ex)
                    { progressRefused = true; whyProgress = ex.Message; }
                    SelfTestHost.Check(progressRefused && whyProgress.Contains("progress")
                        && !fakeDouble.DacIsRunning(0),
                        "R282m: a progress lie (double-store) is refused with the numbers",
                        whyProgress);
                }

                // the old-flash law: 0x17 answered ST_BAD_CMD — the honest
                // "flash predates R282m" wall, never a silent no-op
                var fakeOld = new FakeEnfBoard { DacBadCmd = true };
                using (EnfDevice device4 = new EnfDevice(fakeOld, fakeOld.Source, null))
                {
                    device4.Open();
                    bool oldRefused = false; string whyOld = null;
                    try { device4.SetDacWaveform(0, codes, 239, 999, 10.0); }
                    catch (InvalidOperationException ex) { oldRefused = true; whyOld = ex.Message; }
                    SelfTestHost.Check(oldRefused,
                        "R282m: an OLD flash (ST_BAD_CMD) is refused loudly — the panel says 'flash predates R282m'",
                        whyOld);
                }
            }

            // ---- R118: the shared phase origin — SetDacSync against the
            //      fake board (the mask is the device's OWN truth) ----
            {
                var fakeSync = new FakeEnfBoard();
                using (EnfDevice device = new EnfDevice(fakeSync, fakeSync.Source, null))
                {
                    device.Open();
                    // the block's OWN table (R120: the first draft borrowed
                    // the R282m block's `codes` from outside its scope —
                    // CS0103 on his bench; a sibling block owns its names)
                    var syncCodes = new ushort[100];
                    for (int i = 0; i < syncCodes.Length; i++) syncCodes[i] = (ushort)(2048 + i);
                    // syncing silence: an honest no-op (mask 0), never an error
                    SelfTestHost.Check(device.SetDacSync() == 0
                        && fakeSync.DacSyncCalls == 1,
                        "R118: sync with nothing playing -> mask 0 (an honest no-op)");
                    device.SetDacWaveform(0, syncCodes, 239, 999, 10.0);
                    device.SetDacWaveform(1, syncCodes, 239, 999, 10.0);
                    // both running: both restart from sample 0 at one instant
                    SelfTestHost.Check(device.SetDacSync() == 3
                        && fakeSync.DacLastSyncMask == 3
                        && fakeSync.DacIsRunning(0) && fakeSync.DacIsRunning(1),
                        "R118: sync with both channels playing -> mask 3 (both restarted, both still running)");
                    device.SetDacStop(1);
                    // only the RUNNING restart — and the stopped one NEVER starts
                    SelfTestHost.Check(device.SetDacSync() == 1
                        && fakeSync.DacIsRunning(0) && !fakeSync.DacIsRunning(1),
                        "R118: sync touches only the running (mask 1; silence stays silent)");
                }
                // the port refusal: ST_PARAM, named — never a fake success
                var fakeRefuse = new FakeEnfBoard { DacSyncRefuse = true };
                using (EnfDevice device2 = new EnfDevice(fakeRefuse, fakeRefuse.Source, null))
                {
                    device2.Open();
                    bool refused = false; string whyRefused = null;
                    try { device2.SetDacSync(); }
                    catch (InvalidOperationException ex) { refused = true; whyRefused = ex.Message; }
                    SelfTestHost.Check(refused,
                        "R118: a port-refused sync is refused loudly (never a pretended phase lock)",
                        whyRefused);
                }
            }

            // ---- R148: descriptor v2 + SET_PWM + the solver's goldens ---
            // The board introduces itself (caps 0x19F since R151, the model name,
            // the 8-output table); the host plans integers (the
            // mirror's own numbers), the fake board (a mini enf_pwm.c)
            // obeys and echoes — every field verified.
            {
                PwmClockSolver.PwmClockPlan plan =
                    PwmClockSolver.Solve(240000000, 1000, false);
                SelfTestHost.Check(!plan.Refused && plan.Exact && plan.Psc == 3
                    && plan.Arr == 59999 && plan.Fout == 1000.0,
                    "R148 solver: 1 kHz on a 16-bit timer solves EXACT (PSC 3, ARR 59999 — the mirror's golden)",
                    "Psc=" + plan.Psc + " Arr=" + plan.Arr + " " + (plan.Refusal ?? ""));
                PwmClockSolver.PwmClockPlan plan32 =
                    PwmClockSolver.Solve(240000000, 1000, true);
                SelfTestHost.Check(plan32.Psc == 0 && plan32.Arr == 239999 && plan32.Exact,
                    "R148 solver: 1 kHz on TIM5 (32-bit) keeps PSC 0 / ARR 239999");
                PwmClockSolver.PwmClockPlan plan440 =
                    PwmClockSolver.Solve(240000000, 440, false);
                SelfTestHost.Check(!plan440.Refused && plan440.Divider == 545455,
                    "R148 solver: 440 Hz picks d=545455 (the nearest factorable divider)",
                    "d=" + plan440.Divider);
                SelfTestHost.Check(PwmClockSolver.Solve(240000000, 121000000, false).Refused,
                    "R148 solver: above fclk/2 refuses honestly");
                SelfTestHost.Check(PwmClockSolver.CcrForDuty(0.30, 59999, false) == 18000
                    && PwmClockSolver.CcrForDuty(0.30, 59999, true) == 42000,
                    "R148 solver: duty 30% -> CCR 18000 (main) / 42000 (N pin)");
                SelfTestHost.Check(PwmClockSolver.DtgForNanos(100, 240000000) == 24
                    && Math.Abs(PwmClockSolver.NanosForDtg(255, 240000000) - 4200.0) < 1e-9,
                    "R148 solver: 100 ns -> DTG 24; DTG 255 = the 4200 ns ceiling");

                var fakePwm = new FakeEnfBoard();
                using (EnfDevice device = new EnfDevice(fakePwm, fakePwm.Source, null))
                {
                    device.Open();
                    DeviceCapabilities caps = device.Capabilities;
                    SelfTestHost.Check(caps.HwCaps == 0x19F
                        && caps.PwmOutputs[0].PatternCapable && !caps.PwmOutputs[3].PatternCapable
                        && caps.Model.Contains("EWB-NANO-FULL V6")
                        && caps.PwmOutputs.Count == 8
                        && caps.PwmOutputs[1].PinName == "PB14" && caps.PwmOutputs[1].IsNegative
                        && caps.PwmOutputs[7].PinName == "PH10" && caps.PwmOutputs[7].Wide32
                        && caps.PwmOutputs[5].Complementary && caps.PwmOutputs[6].Complementary
                        && caps.PwmOutputs[5].Timer == caps.PwmOutputs[6].Timer
                        && caps.PwmOutputs[5].Channel == caps.PwmOutputs[6].Channel,
                        "R148+R151: the descriptor lands in the caps (0x19F, model name, 8 outputs, TIM12 alone pattern-less)");

                    EnfPwmEcho echo = device.SetPwm(new EnfPwmRequest
                    {
                        Output = 0,
                        Psc = plan.Psc,
                        Arr = plan.Arr,
                        Ccr = PwmClockSolver.CcrForDuty(0.30, plan.Arr, false),
                        Dtg = 24,
                        Invert = 0
                    });
                    SelfTestHost.Check(echo.Running && echo.Psc == 3 && echo.Arr == 59999
                        && echo.Ccr == 18000 && echo.Dtg == 24 && !echo.Invert
                        && device.PwmEchoed(0) == echo,
                        "R148: SET_PWM runs and the echo's integers are the cached truth");
                    EnfPwmEcho stopped = device.SetPwmStop(0);
                    SelfTestHost.Check(!stopped.Running && stopped.Ccr == 18000
                        && !device.PwmEchoed(0).Running,
                        "R148: SET_PWM stop parks the output (its integers stay on record)");
                    bool refused = false;
                    try { device.SetPwmStop(8); }
                    catch (ArgumentOutOfRangeException) { refused = true; }
                    SelfTestHost.Check(refused,
                        "R148: an output the board never described refuses locally (output 8)");
                    // ---- R151: SET_PWM_PATTERN end-to-end ----
                    // a 300-point sine (2 chunks at 255 words), verified
                    // counts + CONTENT (the FNV sum); the fake's table
                    // must hold our exact words; a stop parks it.
                    var plan5 = PwmClockSolver.Solve(240000000.0, 1000.0, true);
                    double[] patDuties = PwmPatterns.Generate(
                        PwmPatternKind.Sine, 300, 0.0, 1.0, 1);
                    uint[] patTable = PwmPatterns.CcrTable(patDuties, plan5.Arr, false);
                    EnfPwmPatternEcho patEcho = device.SetPwmPattern(
                        new EnfPwmPatternRequest
                        {
                            Output = 7, Psc = plan5.Psc, Arr = plan5.Arr,
                            Points = 300, Dtg = 0, Invert = 0
                        }, patTable);
                    SelfTestHost.Check(patEcho.Running && patEcho.Points == 300
                        && patEcho.Received == 300
                        && patEcho.Sum == EnfPwmPatternRequest.TableSum(patTable)
                        && fakePwm.PatternIsRunning(7)
                        && fakePwm.PatternWord(7, 150) == patTable[150]
                        && fakePwm.PatternWord(7, 0) == patTable[0],
                        "R151: a 300-point pattern uploads in chunks; the echo proves counts + content");
                    EnfPwmPatternEcho patStopped = device.SetPwmPatternStop(7);
                    SelfTestHost.Check(!patStopped.Running && !fakePwm.PatternIsRunning(7),
                        "R151: the pattern stop parks the pin");
                    // ---- R152: the full 4096-point table (17 chunks) ----
                    double[] bigDuties = PwmPatterns.Generate(
                        PwmPatternKind.Sine, 4096, 0.0, 1.0, 3);
                    uint[] bigTable = PwmPatterns.CcrTable(bigDuties, plan5.Arr, false);
                    EnfPwmPatternEcho bigEcho = device.SetPwmPattern(
                        new EnfPwmPatternRequest
                        {
                            Output = 7, Psc = plan5.Psc, Arr = plan5.Arr,
                            Points = 4096, Dtg = 0, Invert = 0
                        }, bigTable);
                    SelfTestHost.Check(bigEcho.Running && bigEcho.Points == 4096
                        && bigEcho.Received == 4096
                        && bigEcho.Sum == EnfPwmPatternRequest.TableSum(bigTable)
                        && fakePwm.PatternWord(7, 4095) == bigTable[4095]
                        && fakePwm.PatternWord(7, 2048) == bigTable[2048],
                        "R152: a max-size 4096-point table rides the chunk law whole (17 frames, content-verified)");
                    // ---- R153: the command plane is a strict FIFO and a
                    // table upload is ONE atomic unit on the wire (his
                    // serial-interference report: «یک نرم‌افزار بسته شد»).
                    // A second thread commands the SAME board while a
                    // 600-point upload (3 frames) is in flight: no foreign
                    // SET_PWM may land between the plan and its chunks.
                    {
                        var plan6 = PwmClockSolver.Solve(240000000.0, 1000.0, true);
                        double[] seqDuties = PwmPatterns.Generate(
                            PwmPatternKind.Triangle, 600, 0.0, 1.0, 1);
                        uint[] seqTable = PwmPatterns.CcrTable(seqDuties, plan6.Arr, false);
                        int framesBefore = fakePwm.CommandSequence().Count;
                        var interleaver = new System.Threading.Thread(delegate()
                        {
                            DateTime deadline = DateTime.UtcNow.AddMilliseconds(120);
                            while (DateTime.UtcNow < deadline)
                            {
                                try
                                {
                                    device.SetPwm(new EnfPwmRequest
                                    {
                                        Output = 0, Psc = plan6.Psc, Arr = plan6.Arr,
                                        Ccr = plan6.Arr / 2, Dtg = -1, Invert = -1
                                    });
                                }
                                catch (Exception) { }
                            }
                        });
                        using (device.BeginCommandBatch())
                        {
                            interleaver.Start();
                            System.Threading.Thread.Sleep(5);   // let the foreign caller queue up
                            device.SetPwmPattern(new EnfPwmPatternRequest
                            {
                                Output = 7, Psc = plan6.Psc, Arr = plan6.Arr,
                                Points = 600, Dtg = 0, Invert = 0
                            }, seqTable);
                        }
                        interleaver.Join();
                        SelfTestHost.Check(device.CommandQueueDepth == 0,
                            "R153: every command ticket is returned (the queue never leaks) — depth "
                            + device.CommandQueueDepth);
                        List<byte> wire = fakePwm.CommandSequence();
                        int planAt = -1;
                        for (int i = framesBefore; i < wire.Count; i++)
                        {
                            if (wire[i] == EnfProtocol.CmdSetPwmPattern) { planAt = i; break; }
                        }
                        bool contiguous = planAt >= 0 && planAt + 2 < wire.Count
                            && wire[planAt + 1] == EnfProtocol.CmdSetPwmPatternData
                            && wire[planAt + 2] == EnfProtocol.CmdSetPwmPatternData;
                        bool noIntruder = contiguous;
                        if (contiguous)
                        {
                            for (int i = planAt; i <= planAt + 2; i++)
                            {
                                if (wire[i] == EnfProtocol.CmdSetPwm) noIntruder = false;
                            }
                        }
                        SelfTestHost.Check(noIntruder,
                            "R153: a 600-point upload is atomic — the plan and both chunks are contiguous, no foreign SET_PWM between them");
                    }
                    // wire goldens (mirror_r151 t_wire): the config frame
                    // for output 7 / 1 kHz / 64 pts and one 4-word chunk
                    byte[] patPayload = new EnfPwmPatternRequest
                    {
                        Output = 7, Psc = 0, Arr = 239999, Points = 64, Dtg = -1, Invert = -1
                    }.BuildPayload();
                    SelfTestHost.Check(Hex(patPayload)
                        == "3801073901013A0200003B047FA903003F024000",
                        "R151: the SET_PWM_PATTERN payload golden");
                    byte[] chunkPayload = EnfPwmPatternRequest.BuildChunkPayload(
                        7, new uint[] { 0, 60000, 120000, 240000 }, 0, 4);
                    SelfTestHost.Check(Hex(chunkPayload)
                        == "070004000000000060EA0000C0D4010080A90300",
                        "R151: the SET_PWM_PATTERN_DATA chunk golden");
                    SelfTestHost.Check(EnfPwmPatternRequest.TableSum(
                        new uint[] { 18000, 30000, 42000, 60000 }) == 0x24E06B96u,
                        "R151: the FNV-1a content sum is the firmware's literal (0x24E06B96)");
                    // the literal-byte echo card: bytes written from the
                    // FIRMWARE's tag law (enf.h), NOT from our constants —
                    // a drift between the two trees dies HERE (the R148
                    // shifted-echo bug survived because fake and parser
                    // shared the wrong constants).
                    {
                        byte[] echoTags = new byte[]
                        {
                            0x47, 1, 0,                    // output 0
                            0x48, 2, 3, 0,                 // PSC 3
                            0x49, 4, 0x5F, 0xEA, 0, 0,     // ARR 59999
                            0x4A, 4, 0x50, 0x46, 0, 0,     // CCR 18000
                            0x4B, 1, 24,                   // DTG 24
                            0x4C, 1, 0,                    // invert 0
                            0x4D, 1, 1                     // running
                        };
                        ushort ck = EnfProtocol.Crc16(echoTags, 0, echoTags.Length);
                        byte[] body = EnfTestBytes.Concat(
                            new[] { (byte)(ck & 0xFF), (byte)((ck >> 8) & 0xFF) }, echoTags);
                        EnfPwmEcho parsedEcho; string parseErr;
                        bool ok = EnfPwmEcho.TryVerifyEcho(body, out parsedEcho, out parseErr)
                            && parsedEcho.Psc == 3 && parsedEcho.Arr == 59999
                            && parsedEcho.Ccr == 18000 && parsedEcho.Dtg == 24
                            && !parsedEcho.Invert && parsedEcho.Running;
                        SelfTestHost.Check(ok,
                            "R151: the PWM echo parses the FIRMWARE's literal tag bytes (the R148 shift regression guard)",
                            parseErr);
                    }

                }
                // MAXPERF admission is tested against the actual device queue,
                // not just a UI check. The fake ACKs do not measure pins.
                var fakePwmHold = new FakeEnfBoard();
                using (EnfDevice device = new EnfDevice(fakePwmHold, fakePwmHold.Source,
                    new EnfDeviceOptions { CommandTimeoutMs = 100 }))
                {
                    device.Open();
                    var req = new EnfPwmRequest { Output = 0, Psc = 3, Arr = 239, Ccr = 120, Dtg = -1, Invert = -1 };
                    var pat = new EnfPwmPatternRequest { Output = 7, Psc = 3, Arr = 239, Points = 4, Dtg = 0, Invert = 0 };
                    uint[] table = { 0, 60, 120, 240 };
                    long oldEpoch = device.CapturePwmSafetyEpoch();
                    bool on = device.SetLogicMaxPerf(true);
                    int pwmBefore = fakePwmHold.CommandCount(EnfProtocol.CmdSetPwm);
                    int patternBefore = fakePwmHold.CommandCount(EnfProtocol.CmdSetPwmPattern);
                    int syncBefore = fakePwmHold.CommandCount(EnfProtocol.CmdPwmSyncStart);
                    bool refusedPwm = false, refusedPat = false, refusedEx = false, refusedSync = false;
                    try { device.SetPwm(req); } catch (InvalidOperationException) { refusedPwm = true; }
                    try { device.SetPwmPattern(pat, table); } catch (InvalidOperationException) { refusedPat = true; }
                    try { device.SetPwmPatternEx(pat, table); } catch (InvalidOperationException) { refusedEx = true; }
                    try { byte mask; device.TrySyncStartPwmPatterns(1, out mask); } catch (InvalidOperationException) { refusedSync = true; }
                    SelfTestHost.Check(on && refusedPwm && refusedPat && refusedEx && refusedSync
                        && fakePwmHold.CommandCount(EnfProtocol.CmdSetPwm) == pwmBefore
                        && fakePwmHold.CommandCount(EnfProtocol.CmdSetPwmPattern) == patternBefore
                        && fakePwmHold.CommandCount(EnfProtocol.CmdPwmSyncStart) == syncBefore,
                        "MAXPERF host gate refuses PWM, both pattern uploads and sync before their wire commands");
                    bool stopped = device.SetPwmStop(0) != null && device.SetPwmPatternStop(7) != null;
                    SelfTestHost.Check(stopped, "MAXPERF host gate keeps best-effort PWM and pattern stops available");
                    bool off = device.SetLogicMaxPerf(false);
                    bool retired = false;
                    try { using (device.BeginPwmOperation(oldEpoch)) { } }
                    catch (InvalidOperationException) { retired = true; }
                    SelfTestHost.Check(off && retired && device.SetPwm(req) != null,
                        "MAXPERF OFF permits an explicit new output but not a producer from before ON");

                    // Reserve the wire, queue a PWM request, then reserve an ON
                    // transition before either command can reach the fake.
                    bool queuedRefused = false, queuedSent = false, transitionOk = false;
                    Exception transitionFailure = null, queuedFailure = null;
                    var queued = new Thread(delegate()
                    {
                        try { device.SetPwm(req); queuedSent = true; }
                        catch (InvalidOperationException) { queuedRefused = true; }
                        catch (Exception ex) { queuedFailure = ex; }
                    });
                    var transition = new Thread(delegate()
                    {
                        try { transitionOk = device.SetLogicMaxPerf(true); }
                        catch (Exception ex) { transitionFailure = ex; }
                    });
                    queued.IsBackground = transition.IsBackground = true;
                    bool queuedAtDoor, transitionReserved;
                    int beforeQueued = fakePwmHold.CommandCount(EnfProtocol.CmdSetPwm);
                    using (device.BeginCommandBatch())
                    {
                        queued.Start();
                        queuedAtDoor = SpinWait.SpinUntil(() => device.CommandQueueDepth >= 2, 2000);
                        transition.Start();
                        transitionReserved = SpinWait.SpinUntil(() => device.IsLogicMaxPerfStateUnknown, 2000);
                    }
                    bool queuedJoined = queued.Join(5000);
                    bool transitionJoined = transition.Join(5000);
                    SelfTestHost.Check(queuedAtDoor && transitionReserved && queuedJoined && transitionJoined && queuedRefused && !queuedSent
                        && queuedFailure == null && transitionFailure == null && transitionOk
                        && fakePwmHold.CommandCount(EnfProtocol.CmdSetPwm) == beforeQueued,
                        "queued PWM checks MAXPERF after wire admission and is not sent during a reserved transition");
                    device.SetLogicMaxPerf(false);
                    fakePwmHold.Silent = true;
                    try { device.SetLogicMaxPerf(true); } catch (Exception) { }
                    fakePwmHold.Silent = false;
                    bool uncertainRefused = false;
                    try { device.SetPwm(req); } catch (InvalidOperationException) { uncertainRefused = true; }
                    SelfTestHost.Check(device.IsLogicMaxPerfStateUnknown && uncertainRefused,
                        "unacknowledged MAXPERF ON leaves PWM starts blocked until explicit OFF acknowledgement");
                    device.SetLogicMaxPerf(false);
                }
                // This fixture implements the older pattern protocol and
                // ignores repeat/hold TLVs. Do not upload data if the requested
                // execution semantics were not echoed by that firmware.
                var fakeOldPattern = new FakeEnfBoard();
                using (EnfDevice device = new EnfDevice(fakeOldPattern, fakeOldPattern.Source, null))
                {
                    device.Open();
                    var oldReq = new EnfPwmPatternRequest
                    { Output = 7, Psc = 3, Arr = 239, Points = 4, RepeatCount = 1 };
                    uint[] oldTable = new uint[] { 0, 60, 120, 240 };
                    bool finiteRefused = false, heldRefused = false;
                    try { device.SetPwmPatternEx(oldReq, oldTable); }
                    catch (InvalidOperationException) { finiteRefused = true; }
                    oldReq.RepeatCount = 0;
                    oldReq.HoldStart = true;
                    try { device.SetPwmPatternEx(oldReq, oldTable); }
                    catch (InvalidOperationException) { heldRefused = true; }
                    SelfTestHost.Check(finiteRefused && heldRefused
                        && fakeOldPattern.CommandCount(EnfProtocol.CmdSetPwmPatternData) == 0,
                        "encoder safety: old firmware cannot silently downgrade finite or held output before data upload");
                    oldReq.HoldStart = false;
                    EnfPwmPatternEcho continuous = device.SetPwmPatternEx(oldReq, oldTable);
                    SelfTestHost.Check(continuous.Running,
                        "encoder safety: explicitly requested legacy continuous mode remains available");
                    device.SetPwmPatternStop(7);
                }
                // an old flash: BAD_CMD on 0x19 — the loud refusal, and a
                // v1-only descriptor that leaves the rack table empty
                var fakeOld = new FakeEnfBoard { PwmBadCmd = true, PwmOldFlash = true };
                using (EnfDevice device = new EnfDevice(fakeOld, fakeOld.Source, null))
                {
                    device.Open();
                    bool rackLocked = device.Capabilities.PwmOutputs.Count == 0;
                    bool refused = false; string why = null;
                    try
                    {
                        device.SetPwm(new EnfPwmRequest
                        { Output = 0, Psc = 3, Arr = 59999, Ccr = 18000 });
                    }
                    catch (InvalidOperationException ex) { refused = true; why = ex.Message; }
                    SelfTestHost.Check(rackLocked && refused,
                        "R148: a pre-R148 flash locks the rack (empty table) and refuses SET_PWM loudly",
                        why);
                }
                // a lying echo: refused WITH the numbers, never accepted
                var fakeLiar = new FakeEnfBoard { PwmEchoLies = true };
                using (EnfDevice device = new EnfDevice(fakeLiar, fakeLiar.Source, null))
                {
                    device.Open();
                    bool refused = false; string why = null;
                    try
                    {
                        device.SetPwm(new EnfPwmRequest
                        { Output = 0, Psc = 3, Arr = 59999, Ccr = 18000 });
                    }
                    catch (InvalidOperationException ex) { refused = true; why = ex.Message; }
                    SelfTestHost.Check(refused && why != null && why.Contains("CCR=18007"),
                        "R148: a lying echo refuses with the numbers (CCR=18007 named)",
                        why);
                }
                // a corrupted pattern sum: the upload must refuse
                var fakeSumLiar = new FakeEnfBoard { PatternSumLies = true };
                using (EnfDevice device = new EnfDevice(fakeSumLiar, fakeSumLiar.Source, null))
                {
                    device.Open();
                    bool refused = false; string why = null;
                    try
                    {
                        device.SetPwmPattern(new EnfPwmPatternRequest
                        { Output = 7, Psc = 0, Arr = 239999, Points = 2 },
                            new uint[] { 1000, 2000 });
                    }
                    catch (InvalidOperationException ex) { refused = true; why = ex.Message; }
                    SelfTestHost.Check(refused && why != null && why.Contains("not the table we sent"),
                        "R151: a lying content sum refuses the upload (table identity is verified)",
                        why);
                }
                // a pre-R151 flash: BAD_CMD on 0x1A refuses loudly
                var fakeNoPat = new FakeEnfBoard { PatternBadCmd = true };
                using (EnfDevice device = new EnfDevice(fakeNoPat, fakeNoPat.Source, null))
                {
                    device.Open();
                    bool refused = false; string why = null;
                    try
                    {
                        device.SetPwmPattern(new EnfPwmPatternRequest
                        { Output = 7, Psc = 0, Arr = 239999, Points = 2 },
                            new uint[] { 1000, 2000 });
                    }
                    catch (InvalidOperationException ex) { refused = true; why = ex.Message; }
                    SelfTestHost.Check(refused,
                        "R151: a pre-R151 flash refuses the pattern plan loudly (no silent no-op)",
                        why);
                }
            }

            // ---- GPT-F02/F-03: the transactional parser + the EOS truth --
            {
                var fakeTx = new FakeEnfBoard();
                using (EnfDevice deviceTx = new EnfDevice(fakeTx, fakeTx.Source, null))
                {
                    deviceTx.Open();
                    var requestTx = new AcquisitionRequest();
                    requestTx.Channels.Add(new ChannelRequest { ChannelId = "CH1" });
                    requestTx.SampleRateHz = 1000000;
                    deviceTx.Configure(requestTx);
                    var framesTx = new List<DeviceFrame>();
                    EnfEndOfSession eosSeen = null;
                    deviceTx.DataAvailable += delegate(object s, DeviceDataEventArgs e)
                    {
                        lock (framesTx) framesTx.Add(e.Frame);
                    };
                    deviceTx.EndOfSessionReceived += delegate(EnfEndOfSession eos)
                    {
                        eosSeen = eos;
                    };
                    deviceTx.Start();
                    SelfTestHost.Check(deviceTx.State == DeviceState.Streaming,
                        "GPT-F02/F-03: start -> Streaming");

                    fakeTx.PushData(DatagramWithDseq(0));
                    // the F-02 law: a datagram with a broken tail is
                    // rejected WHOLE — its valid chunks commit NOTHING
                    // (the old shape half-committed and the ignored false
                    // let the half-datagram EMIT while counted garbage).
                    byte[] whole = DatagramWithDseq(1);
                    byte[] chopped = new byte[whole.Length - 2];
                    Array.Copy(whole, 0, chopped, 0, chopped.Length);
                    fakeTx.PushData(chopped);
                    fakeTx.PushData(DatagramWithDseq(2));
                    // the F-03 law: the FIRMWARE's EOS shape (len 8, SID
                    // from the header) surfaces with the board's own
                    // produced/sent truth (the old shape never read the
                    // chunk at all — the real EOS was counted garbage).
                    fakeTx.PushEos(3, 32, 32);
                    WaitFor(delegate
                    {
                        int frameCount;
                        lock (framesTx) frameCount = framesTx.Count;
                        return frameCount >= 2 && eosSeen != null;
                    }, 5000);

                    SelfTestHost.Check(framesTx.Count == 2
                        && framesTx[0].FirstSampleIndex == 0
                        && framesTx[1].FirstSampleIndex == 32,
                        "GPT-F02/F-01: the broken-tail datagram emitted NOTHING and its samples are a MEASURED hole (two frames, 0/32 — the reject left the axis honest; the F-01 ledger jumped it, the old sewn shape said 16)",
                        framesTx.Count.ToString(CultureInfo.InvariantCulture));
                    SelfTestHost.Check(eosSeen != null && eosSeen.Sid == 1
                        && eosSeen.Produced == 32u && eosSeen.Sent == 32u,
                        "GPT-F03: the FIRMWARE's EOS (len 8, SID from the header) surfaces — produced/sent 32/32",
                        eosSeen == null ? "no EOS" : (eosSeen.Sid + "/" + eosSeen.Produced + "/" + eosSeen.Sent));
                    SelfTestHost.Check(deviceTx.MalformedDatagrams == 1 && deviceTx.DseqGaps == 1,
                        "GPT-F02/F-03: malformed counted once, the dseq loss counted once at the next ACCEPT (never at the reject)",
                        "malformed=" + deviceTx.MalformedDatagrams + " gaps=" + deviceTx.DseqGaps);
                }
            }

            // ---- GPT-F01: the continuity ledger's three discriminators ----
            // (1) a dseq hole whose missing datagram was STATS — the
            // timestamp ARBITRATES: the sample axis is contiguous, no
            // fabricated hole (the audit's exact acceptance clause).
            {
                var fakeStats = new FakeEnfBoard();
                using (EnfDevice deviceStats = new EnfDevice(fakeStats, fakeStats.Source, null))
                {
                    deviceStats.Open();
                    var requestStats = new AcquisitionRequest();
                    requestStats.Channels.Add(new ChannelRequest { ChannelId = "CH1" });
                    requestStats.SampleRateHz = 1000000;
                    deviceStats.Configure(requestStats);
                    var framesStats = new List<DeviceFrame>();
                    deviceStats.DataAvailable += delegate(object s, DeviceDataEventArgs e)
                    {
                        lock (framesStats) framesStats.Add(e.Frame);
                    };
                    deviceStats.Start();
                    fakeStats.PushData(DatagramWithDseq(0, 2000000UL));
                    fakeStats.PushData(DatagramWithDseq(1, 2000016UL));
                    // [dseq 2 was a STATS datagram — lost in transit]
                    fakeStats.PushData(DatagramWithDseq(3, 2000032UL));
                    WaitFor(delegate
                    {
                        int n;
                        lock (framesStats) n = framesStats.Count;
                        return n >= 3;
                    }, 5000);
                    SelfTestHost.Check(framesStats.Count == 3
                        && framesStats[0].FirstSampleIndex == 0
                        && framesStats[1].FirstSampleIndex == 16
                        && framesStats[2].FirstSampleIndex == 32,
                        "GPT-F01: a STATS-only loss keeps the sample axis CONTIGUOUS (0/16/32 — the timestamp proves the samples never skipped)");
                    SelfTestHost.Check(deviceStats.WireGapSamples == 0 && deviceStats.DseqGaps == 1,
                        "GPT-F01: the datagram loss is still counted (dseq 1) while the SAMPLE axis stays honest (gap 0 — never a fabricated hole)",
                        "gap=" + deviceStats.WireGapSamples + " dseqGaps=" + deviceStats.DseqGaps);
                }
            }

            // (2) a dseq-CONTIGUOUS stream whose BOARD lost samples before
            // packing (its own overrun) — invisible to dseq, caught by the
            // timestamp (the case the dseq counter can never see).
            {
                var fakeBoard = new FakeEnfBoard();
                using (EnfDevice deviceBoard = new EnfDevice(fakeBoard, fakeBoard.Source, null))
                {
                    deviceBoard.Open();
                    var requestBoard = new AcquisitionRequest();
                    requestBoard.Channels.Add(new ChannelRequest { ChannelId = "CH1" });
                    requestBoard.SampleRateHz = 1000000;
                    deviceBoard.Configure(requestBoard);
                    var framesBoard = new List<DeviceFrame>();
                    deviceBoard.DataAvailable += delegate(object s, DeviceDataEventArgs e)
                    {
                        lock (framesBoard) framesBoard.Add(e.Frame);
                    };
                    deviceBoard.Start();
                    fakeBoard.PushData(DatagramWithDseq(0, 3000000UL));
                    fakeBoard.PushData(DatagramWithDseq(1, 3000032UL));   // dseq contiguous, the board skipped 16 samples
                    WaitFor(delegate
                    {
                        int n;
                        lock (framesBoard) n = framesBoard.Count;
                        return n >= 2;
                    }, 5000);
                    SelfTestHost.Check(framesBoard.Count == 2
                        && framesBoard[0].FirstSampleIndex == 0
                        && framesBoard[1].FirstSampleIndex == 32
                        && deviceBoard.WireGapSamples == 16,
                        "GPT-F01: a BOARD-side loss (dseq contiguous, timestamp jumped) is a measured hole (0/32, gap 16) — the case dseq can never see",
                        "gap=" + deviceBoard.WireGapSamples);
                }
            }

            // (3) no usable timestamp (the pre-v1 fixture shape: zero
            // bytes) — the DSEQ PRESUMPTION: the hole's datagrams are
            // presumed data; a hole is never sewn shut.
            {
                var fakeFall = new FakeEnfBoard();
                using (EnfDevice deviceFall = new EnfDevice(fakeFall, fakeFall.Source, null))
                {
                    deviceFall.Open();
                    var requestFall = new AcquisitionRequest();
                    requestFall.Channels.Add(new ChannelRequest { ChannelId = "CH1" });
                    requestFall.SampleRateHz = 1000000;
                    deviceFall.Configure(requestFall);
                    var framesFall = new List<DeviceFrame>();
                    deviceFall.DataAvailable += delegate(object s, DeviceDataEventArgs e)
                    {
                        lock (framesFall) framesFall.Add(e.Frame);
                    };
                    deviceFall.Start();
                    short[] payload = new short[16];
                    for (int i = 0; i < payload.Length; i++) payload[i] = (short)(i * 100);
                    fakeFall.PushData(MultiChannelDatagram(0, I16Data(payload)));   // zero tstamp = unusable
                    fakeFall.PushData(MultiChannelDatagram(1, I16Data(payload)));
                    fakeFall.PushData(MultiChannelDatagram(3, I16Data(payload)));   // the dseq hole
                    WaitFor(delegate
                    {
                        int n;
                        lock (framesFall) n = framesFall.Count;
                        return n >= 3;
                    }, 5000);
                    SelfTestHost.Check(framesFall.Count == 3
                        && framesFall[0].FirstSampleIndex == 0
                        && framesFall[1].FirstSampleIndex == 16
                        && framesFall[2].FirstSampleIndex == 48
                        && deviceFall.WireGapSamples == 16,
                        "GPT-F01: without an arbitrating timestamp the DSEQ PRESUMPTION speaks (0/16/48, gap 16 estimated — never a sewn 32)",
                        framesFall.Count.ToString(CultureInfo.InvariantCulture)
                            + " gap=" + deviceFall.WireGapSamples);
                }
            }

            // ---- R184: GET_INFO TagVrefMeasUv (0x48) + ApplyCalibration live ADC conversion ----
            // R762: the ADC pin range and the DUT engineering range are
            // different domains. A 10x probe legitimately yields > Vref.
            {
                double rawV, pinV, dutV, engineering;
                EnfDevice.ConvertSampleCodeToEngineering(0.0, 3.284, 1.01, -0.005,
                    10.0, 1.0, 0.0,
                    out rawV, out pinV, out dutV, out engineering);
                double expectedRaw = (32768.0 / 65535.0) * 3.284;
                SelfTestHost.Check(Math.Abs(rawV - expectedRaw) < 1e-12
                    && Math.Abs(pinV - (rawV * 1.01 - 0.005)) < 1e-12
                    && Math.Abs(dutV - pinV * 10.0) < 1e-12
                    && Math.Abs(engineering - dutV) < 1e-12
                    && rawV >= 0.0 && rawV <= 3.284
                    && engineering > 3.284,
                    "R762: ProbeTrim maps ADC pin volts to DUT volts; DUT voltage above Vref is valid, not an ADC overrange");
            }

            {
                var fakeCal = new FakeEnfBoard();
                using (var devCal = new EnfDevice(fakeCal, fakeCal.Source, new EnfDeviceOptions()))
                {
                    devCal.Open();
                    SelfTestHost.Check(devCal.Capabilities.HasMeasuredVref
                        && Math.Abs(devCal.Capabilities.MeasuredVrefVolts - 3.284) < 1e-6
                        && Math.Abs(devCal.RefreshSiliconVref() - 3.284) < 1e-6,
                        "R184: GET_INFO TagVrefMeasUv (0x48) + RefreshSiliconVref report 3.284000 V VDDA");

                    CalTable cal = CalTable.CreateFromSiliconVref(3.284, devCal.Capabilities.Model, devCal.Capabilities.Firmware);
                    cal.UpsertAdc(new AdcChannelCal { ChannelId = "CH1", GainTrim = 1.01, OffsetVolts = -0.005, ProbeTrim = 10.0 });
                    devCal.ApplyCalibration(cal);
                    SelfTestHost.Check(devCal.Calibration != null && Math.Abs(devCal.EffectiveVrefVolts - 3.284) < 1e-6,
                        "R184: ApplyCalibration updates EffectiveVrefVolts");

                    var reqCal = new AcquisitionRequest { SampleRateHz = 1000000 };
                    reqCal.Channels.Add(new ChannelRequest { ChannelId = "CH1" });
                    devCal.Configure(reqCal);
                    var calFrames = new List<DeviceFrame>();
                    devCal.DataAvailable += delegate(object s, DeviceDataEventArgs e) { lock (calFrames) calFrames.Add(e.Frame); };
                    devCal.Start();
                    short[] halfScale = new short[16]; // signed 0 -> raw u16 32768 -> 32768/65535 * 3.284
                    fakeCal.PushData(MultiChannelDatagram(0, I16Data(halfScale)));
                    WaitFor(delegate { lock (calFrames) return calFrames.Count >= 1; }, 5000);
                    double expectedV = (((0 + 32768) / 65535.0) * 3.284 * 1.01 - 0.005) * 10.0;
                    SelfTestHost.Check(calFrames.Count == 1
                        && Math.Abs(calFrames[0].Channels[0].Analog[0] - expectedV) < 1e-9,
                        "R184: live ADC stream applies calibrated Vref + GainTrim + OffsetVolts + ProbeTrim");
                    devCal.ApplyCalibration(null);
                    SelfTestHost.Check(devCal.Calibration == null && Math.Abs(devCal.EffectiveVrefVolts - 3.3) < 1e-9,
                        "R184: ApplyCalibration(null) restores nominal 3.300 V");

                    // R186: autonomous EvLogicStream (0xFC / 0x06) stream-push decode + queue drain
                    byte[] rleBlk = new byte[17 + 8]; // 2 RLE pairs covering 64 samples @ 2 MHz
                    rleBlk[2] = 0x01; // RLE flag
                    rleBlk[7] = 64;   // sample_count = 64
                    rleBlk[11] = 0x80; rleBlk[12] = 0x84; rleBlk[13] = 0x1E; rleBlk[14] = 0x00; // 2,000,000 Hz
                    rleBlk[15] = 2;   // pair_count = 2
                    rleBlk[17] = 0; rleBlk[18] = 0; rleBlk[19] = 0x01; rleBlk[20] = 0x00;       // [0..31] = 0x0001
                    rleBlk[21] = 32; rleBlk[22] = 0; rleBlk[23] = 0x02; rleBlk[24] = 0x00;      // [32..63] = 0x0002
                    byte[] evBody = new byte[7 + rleBlk.Length];
                    evBody[0] = EnfProtocol.EvLogicStream;
                    evBody[1] = 0x07; evBody[2] = 0x00; // push_seq = 7
                    Buffer.BlockCopy(rleBlk, 0, evBody, 7, rleBlk.Length);
                    byte[] pushDg = EnfTestBytes.Concat(
                        EnfProtocol.StreamHeader(0, 0, 99),
                        EnfProtocol.Chunk(EnfProtocol.ChEvent, evBody));
                    var pushParser = new EnfStreamParser();
                    SelfTestHost.Check(pushParser.Feed(pushDg)
                        && pushParser.LogicStreamEvents.Count == 1
                        && pushParser.LogicStreamEvents[0].PushSeq == 7
                        && pushParser.LogicStreamEvents[0].DroppedSamples == 0,
                        "R186: EnfStreamParser decodes EvLogicStream (0x06) atomically");
                    fakeCal.PushData(pushDg);
                    uint pushDropped = 99u, pushRate = 0u;
                    ushort[] pushWords = devCal.WaitDequeueLogicStreamPush(200, out pushDropped, out pushRate);
                    SelfTestHost.Check(pushWords.Length == 64 && pushDropped == 0u && pushRate == 2000000u
                        && pushWords[0] == 1 && pushWords[31] == 1 && pushWords[32] == 2 && pushWords[63] == 2,
                        "R186: EnfDevice queues and expands autonomous UDP EvLogicStream frames with zero loss");

                    // R186a: 300-pair (>240 UART MaxPairs, <=340 UDP MaxStreamPairs) EvLogicStream frame + First gap check
                    const int widePairs = 300;
                    byte[] wideBlk = new byte[17 + widePairs * 4];
                    wideBlk[0] = 0x08; wideBlk[1] = 0x00;
                    wideBlk[2] = 0x01; // RLE flag
                    wideBlk[3] = 80;   // Header.First = 80 (previous ended at 64 -> 16-sample network gap!)
                    wideBlk[7] = (byte)(widePairs & 0xFF); wideBlk[8] = (byte)((widePairs >> 8) & 0xFF); // 300 samples
                    wideBlk[11] = 0x80; wideBlk[12] = 0x84; wideBlk[13] = 0x1E; wideBlk[14] = 0x00;
                    wideBlk[15] = (byte)(widePairs & 0xFF); wideBlk[16] = (byte)((widePairs >> 8) & 0xFF);
                    for (int p = 0; p < widePairs; p++)
                    {
                        int at = 17 + p * 4;
                        wideBlk[at] = (byte)(p & 0xFF);
                        wideBlk[at + 1] = (byte)((p >> 8) & 0xFF);
                        ushort w = (ushort)((p & 1) == 0 ? 0x0005 : 0x000A);
                        wideBlk[at + 2] = (byte)(w & 0xFF);
                        wideBlk[at + 3] = (byte)((w >> 8) & 0xFF);
                    }
                    byte[] wideEv = new byte[7 + wideBlk.Length];
                    wideEv[0] = EnfProtocol.EvLogicStream;
                    wideEv[1] = 0x08; wideEv[2] = 0x00;
                    Buffer.BlockCopy(wideBlk, 0, wideEv, 7, wideBlk.Length);
                    fakeCal.PushData(EnfTestBytes.Concat(
                        EnfProtocol.StreamHeader(0, 0, 100),
                        EnfProtocol.Chunk(EnfProtocol.ChEvent, wideEv)));
                    uint wideDropped = 0u, wideRate = 0u;
                    ushort[] wideWords = devCal.WaitDequeueLogicStreamPush(200, out wideDropped, out wideRate);
                    SelfTestHost.Check(wideWords.Length == widePairs && wideDropped == 16u && wideRate == 2000000u
                        && wideWords[0] == 0x0005 && wideWords[1] == 0x000A && wideWords[299] == 0x000A,
                        "R186a: WaitDequeueLogicStreamPush accepts 300-pair UDP EvLogicStream frames (MaxStreamPairs=340) and accounts Header.First gaps");

                    // Logic events use SID 0, for which the general datagram
                    // parser does not reject duplicates or late packets.
                    fakeCal.PushData(EnfTestBytes.Concat(EnfProtocol.StreamHeader(0, 0, 100),
                        EnfProtocol.Chunk(EnfProtocol.ChEvent, wideEv))); // duplicate seq 8
                    ushort[] duplicate = devCal.WaitDequeueLogicStreamPush(0, out pushDropped, out pushRate);
                    SelfTestHost.Check(duplicate.Length == 0 && pushDropped == 0,
                        "logic push: a duplicate event cannot replay samples");
                    fakeCal.PushData(pushDg); // old seq 7 after seq 8
                    ushort[] late = devCal.WaitDequeueLogicStreamPush(0, out pushDropped, out pushRate);
                    SelfTestHost.Check(late.Length == 0 && pushDropped == 0,
                        "logic push: a late event cannot replay earlier samples");
                    byte[] overlapEv = (byte[])wideEv.Clone();
                    overlapEv[1] = 9; // next seq, but First=80 overlaps the accepted end at 380
                    fakeCal.PushData(EnfTestBytes.Concat(EnfProtocol.StreamHeader(0, 0, 101),
                        EnfProtocol.Chunk(EnfProtocol.ChEvent, overlapEv)));
                    bool overlapRefused = false;
                    try { devCal.WaitDequeueLogicStreamPush(0, out pushDropped, out pushRate); }
                    catch (InvalidOperationException ex) { overlapRefused = ex.Message.Contains("overlap"); }
                    SelfTestHost.Check(overlapRefused, "logic push: a forward event with overlapping samples is refused");
                    byte[] missingEv = (byte[])wideEv.Clone();
                    missingEv[1] = 10; // seq 9 was rejected, so 10 is not contiguous
                    missingEv[7 + 3] = 124; missingEv[7 + 4] = 1; // First=380
                    fakeCal.PushData(EnfTestBytes.Concat(EnfProtocol.StreamHeader(0, 0, 102),
                        EnfProtocol.Chunk(EnfProtocol.ChEvent, missingEv)));
                    bool missingRefused = false;
                    try { devCal.WaitDequeueLogicStreamPush(0, out pushDropped, out pushRate); }
                    catch (InvalidOperationException ex) { missingRefused = ex.Message.Contains("sequence"); }
                    SelfTestHost.Check(missingRefused, "logic push: a missing event is not silently stitched");

                    // ---- R705i (LA audit M-6) ---------------------------
                    // M-6 is right that the LA data plane rides sid 0 and is
                    // therefore outside the dseq ledger, and right that the
                    // substitute law -- R613's half-range rule arbitrated by
                    // Header.First -- "lives one layer up and is not
                    // exercised by the parser's self-tests".
                    //
                    // It is exercised, but not all of it. Duplicate (delta 0),
                    // late (delta 0xFFFF), overlap and a short hole all have
                    // cases above. The branch with NO case is the one R613
                    // exists for: a forward delta ABOVE 0x8000 whose block is
                    // demonstrably ahead. Pre-R613 that whole range was
                    // assumed "late" and swallowed WITHOUT advancing the
                    // watermark, so the host went permanently deaf and then
                    // spliced a 65536-event hole with no seam. Nothing here
                    // would have caught a revert to that.
                    //
                    // State at this point: last accepted push_seq 8, expected
                    // sample 380 (the 300-sample block that began at 80).
                    // Neither of the two refusals above advanced either, since
                    // both throw before the watermark is written.
                    byte[] farAheadEv = (byte[])wideEv.Clone();
                    farAheadEv[1] = 0x48; farAheadEv[2] = 0x9C;   // seq 40008 = 8 + 40000
                    farAheadEv[7 + 3] = 0xE8; farAheadEv[7 + 4] = 0x03; // First = 1000, past 380
                    fakeCal.PushData(EnfTestBytes.Concat(EnfProtocol.StreamHeader(0, 0, 103),
                        EnfProtocol.Chunk(EnfProtocol.ChEvent, farAheadEv)));
                    bool farAheadRefused = false;
                    string farAheadMessage = "no exception";
                    try { devCal.WaitDequeueLogicStreamPush(0, out pushDropped, out pushRate); }
                    catch (InvalidOperationException ex)
                    {
                        farAheadMessage = ex.Message;
                        farAheadRefused = ex.Message.Contains("jumped forward by 40000");
                    }
                    SelfTestHost.Check(farAheadRefused,
                        "R705i M-6: a forward jump of 40000 events whose block is "
                        + "AHEAD is declared, not swallowed -- this is the branch "
                        + "R613 added and the one nothing else covers",
                        farAheadMessage);

                    // The mirror image must still be swallowed, or R613 would
                    // have traded deafness for false alarms: same enormous
                    // delta, but a block that repeats ground already covered.
                    byte[] farBehindEv = (byte[])wideEv.Clone();
                    farBehindEv[1] = 0x48; farBehindEv[2] = 0x9C;  // the same seq 40008
                    farBehindEv[7 + 3] = 0x64; farBehindEv[7 + 4] = 0x00; // First = 100, behind 380
                    fakeCal.PushData(EnfTestBytes.Concat(EnfProtocol.StreamHeader(0, 0, 104),
                        EnfProtocol.Chunk(EnfProtocol.ChEvent, farBehindEv)));
                    bool farBehindSwallowed = false;
                    try
                    {
                        farBehindSwallowed = devCal.WaitDequeueLogicStreamPush(
                            0, out pushDropped, out pushRate).Length == 0;
                    }
                    catch (InvalidOperationException) { farBehindSwallowed = false; }
                    SelfTestHost.Check(farBehindSwallowed,
                        "R705i M-6: the SAME delta with a block behind the "
                        + "watermark is a corroborated late arrival and is "
                        + "swallowed -- Header.First, not the delta, decides");

                    // And the watermark must be exactly where it was, or the
                    // next good event would be misjudged. Proof: a contiguous
                    // seq 9 at First=380 is still accepted after both of the
                    // above, which can only be true if neither moved it.
                    byte[] resumeEv = (byte[])wideEv.Clone();
                    resumeEv[1] = 9; resumeEv[2] = 0;
                    resumeEv[7 + 3] = 124; resumeEv[7 + 4] = 1;   // First = 380
                    fakeCal.PushData(EnfTestBytes.Concat(EnfProtocol.StreamHeader(0, 0, 105),
                        EnfProtocol.Chunk(EnfProtocol.ChEvent, resumeEv)));
                    ushort[] resumed = new ushort[0];
                    bool resumeThrew = false;
                    try { resumed = devCal.WaitDequeueLogicStreamPush(200, out pushDropped, out pushRate); }
                    catch (InvalidOperationException) { resumeThrew = true; }
                    SelfTestHost.Check(!resumeThrew && resumed.Length == widePairs,
                        "R705i M-6: neither refusal moved the sequence or sample "
                        + "watermark, so the stream resumes at seq 9 -- a swallow "
                        + "that advanced it would make the host deaf, which is "
                        + "the failure R613 was written to end",
                        "resumed=" + resumed.Length.ToString(CultureInfo.InvariantCulture));

                    for (int queued = 0; queued < 16385; queued++) fakeCal.PushData(pushDg);
                    // These entries are duplicate seq 7, so the continuity
                    // ledger discards them; the queue itself must retain the
                    // whole prefix and report its overflow only afterwards.
                    bool prefixDrained = true;
                    for (int queued = 0; queued < 16384; queued++)
                    {
                        try { prefixDrained &= devCal.WaitDequeueLogicStreamPush(0, out pushDropped, out pushRate).Length == 0; }
                        catch (InvalidOperationException) { prefixDrained = false; break; }
                    }
                    bool queueRefused = false;
                    try { devCal.WaitDequeueLogicStreamPush(0, out pushDropped, out pushRate); }
                    catch (InvalidOperationException ex) { queueRefused = ex.Message.Contains("overflow"); }
                    SelfTestHost.Check(prefixDrained && queueRefused && devCal.LogicPushQueueRejectedEvents == 1,
                        "logic push: host preserves the queued prefix and reports unknown overflow after it");
                    bool terminalOverflow = false;
                    try { devCal.WaitDequeueLogicStreamPush(0, out pushDropped, out pushRate); }
                    catch (InvalidOperationException ex)
                    { terminalOverflow = ex.Message.Contains("STOP and re-arm"); }
                    SelfTestHost.Check(terminalOverflow && devCal.LogicPushResumedGaps == 0,
                        "A1: push overflow is terminal; a nonzero successor cannot silently rebase the verified prefix");
                    // Arm resets the test queue and sequence before the next test.
                    fakeCal.LogicStreamArmStatus = EnfProtocol.StOk;
                    string resetRefusal;
                    bool resetPush;
                    devCal.TryArmLogicStream(out resetRefusal, out resetPush);
                    devCal.StopLogic();
                    byte[] wrapA = (byte[])evBody.Clone();
                    wrapA[1] = 0xFF; wrapA[2] = 0xFF;
                    byte[] wrapB = (byte[])evBody.Clone();
                    wrapB[1] = wrapB[2] = 0; wrapB[7 + 3] = 64; // next sample after first 64
                    fakeCal.PushData(EnfTestBytes.Concat(EnfProtocol.StreamHeader(0, 0, 103),
                        EnfProtocol.Chunk(EnfProtocol.ChEvent, wrapA)));
                    ushort[] wrapWordsA = devCal.WaitDequeueLogicStreamPush(0, out pushDropped, out pushRate);
                    fakeCal.PushData(EnfTestBytes.Concat(EnfProtocol.StreamHeader(0, 0, 104),
                        EnfProtocol.Chunk(EnfProtocol.ChEvent, wrapB)));
                    ushort[] wrapWordsB = devCal.WaitDequeueLogicStreamPush(0, out pushDropped, out pushRate);
                    SelfTestHost.Check(wrapWordsA.Length == 64 && wrapWordsB.Length == 64 && pushDropped == 0,
                        "logic push: u16 sequence wrap 65535 to 0 remains contiguous");

                    // Normal 20/24/30/40 must work with DAC running, without entering
                    // Max-Perf; only the experimental 48M request quiesces it.
                    ushort[] dacWave = new ushort[16];
                    for (int k = 0; k < dacWave.Length; k++) dacWave[k] = 2048;
                    devCal.SetDacWaveform(0, dacWave, 0, 239, 1000.0);
                    EnfDevice.EnfLogicEcho echo20M = devCal.SetLogic(20000000, 65504, 0, 0, 0, LogicLaws.GroupH);
                    EnfDevice.EnfLogicEcho echo24M = devCal.SetLogic(24000000, 65504, 0, 0, 0, LogicLaws.GroupH);
                    EnfDevice.EnfLogicEcho echo30M = devCal.SetLogic(30000000, 65504, 0, 0, 0, LogicLaws.GroupH);
                    bool retired34Refused = false;
                    try { devCal.SetLogic(34285714, 65504, 0, 0, 0, LogicLaws.GroupH); }
                    catch (ArgumentException) { retired34Refused = true; }
                    EnfDevice.EnfLogicEcho echo40M = devCal.SetLogic(40000000, 65504, 0, 0, 0, LogicLaws.GroupH);
                    bool normalKeptDac = !devCal.IsLogicMaxPerfActive && fakeCal.DacIsRunning(0);
                    bool refused48Normal = false;
                    try { devCal.SetLogic(48000000, 65504, 0, 0, 0, LogicLaws.GroupH); }
                    catch (ArgumentException) { refused48Normal = true; }
                    bool mpEnabled = devCal.SetLogicMaxPerf(true);
                    bool hostStopped = (devCal.State == DeviceState.Idle);
                    bool dacQuiesced = !fakeCal.DacIsRunning(0);
                    EnfDevice.EnfLogicEcho echo48M = devCal.SetLogic(48000000, 65504, 0, 0, 0, LogicLaws.GroupH);
                    bool retired60Refused = false;
                    try { devCal.SetLogic(60000000, 65504, 0, 0, 0, LogicLaws.GroupH); }
                    catch (ArgumentException) { retired60Refused = true; }
                    bool above60Refused = false;
                    try { devCal.SetLogic(60000001, 65504, 0, 0, 0, LogicLaws.GroupH); }
                    catch (ArgumentException) { above60Refused = true; }
                    bool mpDisabled = devCal.SetLogicMaxPerf(false);
                    bool dacRestored = fakeCal.DacIsRunning(0);
                    SelfTestHost.Check(normalKeptDac && refused48Normal && mpEnabled
                        && hostStopped && dacQuiesced
                        && echo20M.RateHz == 20000000 && echo20M.Depth == 65504 && echo20M.Groups == LogicLaws.GroupH
                        && echo24M.RateHz == 24000000 && echo24M.Depth == 65504 && echo24M.Groups == LogicLaws.GroupH
                        && echo30M.RateHz == 30000000 && echo30M.Depth == 65504 && echo30M.Groups == LogicLaws.GroupH
                        && retired34Refused
                        && echo40M.RateHz == 40000000 && echo40M.Depth == 65504 && echo40M.Groups == LogicLaws.GroupH
                        && echo48M.RateHz == 48000000 && echo48M.Depth == 65504 && echo48M.Groups == LogicLaws.GroupH
                        && retired60Refused
                        && above60Refused && mpDisabled && !devCal.IsLogicMaxPerfActive && dacRestored,
                        "LA: 20/24/30/40 normal with DAC untouched; only 48 Max-Perf quiesces, /7 and /4 retired, DAC restored on exit");
                }
            }
        }

        // ------------------------------------------------------------------
        // helpers
        // ------------------------------------------------------------------

        private static void WaitFor(Func<bool> condition, int timeoutMs)
        {
            long deadline = DateTime.UtcNow.Ticks + timeoutMs * TimeSpan.TicksPerMillisecond;
            while (DateTime.UtcNow.Ticks < deadline)
            {
                if (condition()) return;
                Thread.Sleep(5);
            }
        }

        /// <summary>A multi-channel data datagram (sid 1, tstamp flag, the
        /// given DSEQ) with one i16 chunk per channel argument — chunk byte
        /// i carries channelData[i]. Built with the golden-verified
        /// builders, exactly what the board packs per datagram (R251).</summary>
        private static byte[] MultiChannelDatagram(uint dseq, params byte[][] channelData)
        {
            byte[][] parts = new byte[2 + channelData.Length][];
            parts[0] = EnfProtocol.StreamHeader(1, 1, dseq);
            parts[1] = new byte[8];               // the u64 timestamp (zeros)
            for (int i = 0; i < channelData.Length; i++)
            {
                parts[2 + i] = EnfProtocol.Chunk((byte)i, channelData[i]);
            }
            return EnfTestBytes.Concat(parts);
        }

        /// <summary>Little-endian i16 payload bytes for a data chunk.</summary>
        private static byte[] I16Data(params short[] values)
        {
            byte[] data = new byte[values.Length * 2];
            for (int i = 0; i < values.Length; i++)
            {
                data[i * 2] = (byte)(values[i] & 0xFF);
                data[i * 2 + 1] = (byte)(((ushort)values[i] >> 8) & 0xFF);
            }
            return data;
        }

        /// <summary>The golden ramp datagram (sid 1 — the fake's session),
        /// with a caller-chosen DSEQ.</summary>
        private static byte[] DatagramWithDseq(uint dseq)
        {
            // GPT-F01: the firmware's own law (enf_stream.c) — tstamp =
            // t0_us + n*1e6/rate; 16 samples per datagram at 1 MHz ->
            // t0 + dseq*16 µs (t0 = 1 s). The board writes the FIRST
            // sample's µs on every data datagram (HW_PROTOCOLS §2.1) and
            // the continuity ledger MEASURES the wire holes with it.
            return DatagramWithDseq(dseq, 1000000UL + (ulong)dseq * 16UL);
        }

        /// <summary>GPT-F01: the data datagram with an explicit first-sample
        /// timestamp (µs) — the discriminator fixture: a STATS-lost hole and
        /// a data-lost hole look IDENTICAL on dseq; only the timestamp
        /// arbitrates.</summary>
        private static byte[] DatagramWithDseq(uint dseq, ulong tstampUs)
        {
            byte[] dgram = Unhex(
                "454E4653010301000000000040E2010000000000" +
                "0020000080009000A000B000C000D000E000F000000010002000300040005000600070");
            dgram[5] = 0x01;            // the golden carries sid 3; the fake runs sid 1
            dgram[8] = (byte)(dseq & 0xFF);
            dgram[9] = (byte)((dseq >> 8) & 0xFF);
            dgram[10] = (byte)((dseq >> 16) & 0xFF);
            dgram[11] = (byte)((dseq >> 24) & 0xFF);
            for (int i = 0; i < 8; i++)
            {
                dgram[12 + i] = (byte)((tstampUs >> (8 * i)) & 0xFF);
            }
            return dgram;
        }

        private static string Hex(byte[] data)
        {
            var sb = new StringBuilder(data.Length * 2);
            for (int i = 0; i < data.Length; i++)
            {
                sb.Append(data[i].ToString("X2", CultureInfo.InvariantCulture));
            }
            return sb.ToString();
        }

        private static byte[] Unhex(string hex)
        {
            byte[] data = new byte[hex.Length / 2];
            for (int i = 0; i < data.Length; i++)
            {
                data[i] = byte.Parse(hex.Substring(i * 2, 2),
                    NumberStyles.HexNumber, CultureInfo.InvariantCulture);
            }
            return data;
        }
    }

    // ====================================================================
    // Byte helpers shared by the test class AND the fake board — both sides
    // build the same datagrams, and the golden comparison only means
    // something when they share one builder. (Internal, not private: the
    // two classes are siblings in this file, and a private helper of one
    // is invisible to the other — the R248-2 build lesson.)
    // ====================================================================
    internal static class EnfTestBytes
    {
        internal static byte[] Concat(params byte[][] parts)
        {
            int total = 0;
            for (int i = 0; i < parts.Length; i++) total += parts[i].Length;
            byte[] result = new byte[total];
            int p = 0;
            for (int i = 0; i < parts.Length; i++)
            {
                Buffer.BlockCopy(parts[i], 0, result, p, parts[i].Length);
                p += parts[i].Length;
            }
            return result;
        }

        internal static byte[] U32(uint v)
        {
            return new[]
            {
                (byte)(v & 0xFF), (byte)((v >> 8) & 0xFF),
                (byte)((v >> 16) & 0xFF), (byte)((v >> 24) & 0xFF)
            };
        }

        internal static byte[] U64(ulong v)
        {
            return Concat(U32((uint)v), U32((uint)(v >> 32)));
        }
    }

    // ====================================================================
    // The fake board: an ITransport (the command plane) that decodes
    // ENF-CTL frames and answers on its direct fake stream source — commands
    // in on "serial", responses out on the selected stream path. The fake
    // models transport selection while callbacks arrive as ENFS packets.
    // Responses are pushed from threadpool threads to exercise wait/notify.
    // ====================================================================
    internal sealed class FakeEnfBoard : ITransport
    {
        private readonly object _gate = new object();
        private readonly List<byte[]> _frames = new List<byte[]>();
        private byte[] _rxBuffer = new byte[0];
        private uint _dseq;
        public bool Silent;
        public bool AcqStreaming;
        public byte[] GetStatusBody;
        public bool RejectGetStatusResetAsOldFlash;
        public int GetStatusRequests, GetStatusResetRequests;
        public byte GetStatusLastPayloadLength;
        public byte StreamTransport = EnfProtocol.StreamTransportUdp;
        public bool StreamTransportSupported = true;
        public byte LastResponseTransport = EnfProtocol.StreamTransportUdp;
        public byte LastDataTransport = EnfProtocol.StreamTransportUdp;
        public Action<byte[], byte> DatagramSender;
        public bool DoubleRespond;   // R62 (S1-16's cache law): re-emit every response twice — the straggler laws must survive it
        public bool CorruptEcho;
        public byte AcqStopStatus = EnfProtocol.StOk; // injected physical STOP refusal
        public bool StopHardwareDiagnostics; // return the new HWD1 STOP suffix
        public int AcqStopDrainReplies; // frozen tail: retry with fresh command sequence
        public bool ReplaySupported = true;
        public bool DropReplay;
        public Action BeforeReplayGet; // deterministic in-flight command/reordering tests
        private bool _replayEnabled;
        private readonly Dictionary<uint, byte[]> _replayPackets = new Dictionary<uint, byte[]>();
        public Action AfterStopAck; // optional archive-tail ordering witness
        public byte AcqStartStatus = EnfProtocol.StOk;
        public byte[] AcqStartFaultBody = new byte[0];
        public bool OmitSampleTimeEcho; // old STM32 firmware skips the optional SMP tag
        // Configurable descriptors test parsing/handshake only; this fake does
        // not claim to implement a future board's acquisition engine.
        public string BoardId = "ENF-H743";
        public string BoardModel = "EWB-NANO-FULL V6";
        public uint SiliconRevision; // 0 = old GET_INFO without a revision tag
        public uint LinkBudgetBps = 10000000u;
        public byte LogicCount = 7;
        public byte LogicGroups = 0x01;
        // Mirrors the device's sticky TLV semantics, not its acquisition engine.
        public ushort LogicLaneMask = 0xFFFF;
        public string LogicPinNames = "PH8\0PH9\0PH11\0PH12\0PH13\0PH14\0PH15";
        // Scripted logic replies used by LogicTriggerTransportTests. They
        // exercise the real command/response parser, not physical hardware.
        public byte LogicStreamArmStatus = EnfProtocol.StBadCmd;
        public byte LogicStopStatus = EnfProtocol.StOk; // scripted STOP ACK fault injection
        public bool LogicArmDropAck; // execute ARM but withhold every ACK (including retries)
        public bool LogicStreamArmDropAck;
        public bool DecodeSupported;
        public bool DecodeStatsSupported;
        public bool DecodeArmed;
        public ulong DecodeIndex;
        public uint DecodeRawGapSamples;
        public uint DecodePendingFrameDrops;
        public readonly Queue<HwDecodeFrame> DecodeFrameQueue = new Queue<HwDecodeFrame>();
        // R681: the 0x27 encoder-caps answer. EncoderCapsSupported = false
        // makes this board a pre-R681 flash, which must stay a LEGAL answer.
        public bool EncoderCapsSupported = true;
        public int EncoderCapsMaxPoints = 4096;
        public int EncoderCapsFeatures =
            EnfProtocol.EncoderFeatureContinuation
            | EnfProtocol.EncoderFeatureHeldStart
            | EnfProtocol.EncoderFeatureFiniteRepeat;
        public int EncoderCapsQueries;
        public bool LogicStreamPushMode;
        // Fake a current flash choosing one-bit packed for a busy block.
        // The same fixture exercises poll and autonomous push expansion.
        public bool LogicStreamPackedMode;
        public ushort LogicStreamPushFirstSeq;
        private ushort _logicPollFakeSeq;
        private uint _logicPollFakeFirst;
        public ushort LogicPollSkipBeforeNextBlock; // inject a sequence hole
        public ushort LogicPollFirstSequence; // wrap boundary in synthetic poll
        public bool LogicPollReplyTooShort; // OK without mandatory loss prefix
        public readonly Queue<KeyValuePair<uint, ushort[]>> LogicStreamSlices =
            new Queue<KeyValuePair<uint, ushort[]>>();
        public ushort[] LogicFiniteWords = new ushort[0];
        // Synthetic finite-record fault injection; not part of the board API.
        // The probe sets these via reflection, invisible to the compiler.
        public int LogicFiniteChunkLimit = 0;
        public int LogicFiniteFaultFrom = -1;
        public int LogicFiniteFirstDelta = 0;
        public uint LogicFiniteFaultRate = 0u;
        public int LogicFinitePairCap = 0;
        public byte LogicFiniteStatus = 0;
        public int LogicFiniteStatusFrom = -1;
        public int LogicFiniteStatusRemaining = -1; // -1 persists, positive counts replies
        public bool LogicFiniteEmptyAsParam = false;
        public bool ResolveEchoRate;      // R282q: the R243 ladder — echo the RESOLVED rate (enf_config.c's own law)
        public uint RateEchoOverride;     // R282q: a lying/stale rate in the echo (the refusal row)
        // R282m: the AWG plane's test hooks - a faithful mini enf_dac.c
        public bool DacBadCmd;        // an OLD flash: 0x17/0x18 -> ST_BAD_CMD
        public bool DacSyncRefuse;    // R118: the port refuses the sync (-1 -> ST_PARAM)
        public int DacSyncCalls;      // R118: sync frames the board accepted
        public int DacLastSyncMask;   // R118: the mask the last sync echoed
        private int _dacSyncMask;     // R118: rides every echo (enf_dac.c's law)
        public bool DacLoseFirstData; // eat the first chunk's storage (echo honest)
        public bool DacDoubleStore;   // store each chunk twice (progress lie)
        private sealed class FakeDacChannel
        {
            public bool Configured;
            public bool Running;
            public int Points;
            public int Psc;
            public int Arr;
            public int Received;
            public ushort[] Table = new ushort[4096];
        }
        private readonly FakeDacChannel[] _dac =
            new FakeDacChannel[] { new FakeDacChannel(), new FakeDacChannel() };
        // R148: the PWM plane's test hooks — a faithful mini enf_pwm.c
        public bool PwmBadCmd;        // an OLD flash: 0x19 -> ST_BAD_CMD
        public bool PwmOldFlash;      // a v1-only GET_INFO (no 0x40..0x42)
        public bool PwmEchoLies;      // the echo reports a wrong CCR
        public bool PatternBadCmd;    // R151: a pre-R151 flash: 0x1A -> ST_BAD_CMD
        public bool PatternSumLies;   // R151: the echo's content sum is off by one
        public Action BeforeStartAck; // B1: optional hook run right before START ACK
        private sealed class FakePwmOutput
        {
            public bool Running;
            public int Psc;
            public uint Arr;
            public uint Ccr;
            public byte Dtg;
            public byte Invert;
        }
        private static readonly byte[] FakePwmTable = new byte[]
        {
            1, 1, 0x08, 0x18,   1, 2, 0x1E, 0x1A,   1, 3, 0x11, 0x1A,
            12, 2, 0x1F, 0x00,  16, 1, 0x18, 0x18,  17, 1, 0x19, 0x19,
            17, 1, 0x17, 0x1B,  5, 1, 0x7A, 0x14
        };
        private static readonly byte[] FakePwmPinNames =
            Encoding.ASCII.GetBytes("PF7\0PA6\0PA3");
        // R151: the fake's pattern core state (mini enf_pwm.c)
        private sealed class FakePattern
        {
            public bool Configured;
            public bool Running;
            public int Psc;
            public uint Arr;
            public int Points;
            public int Received;
            public uint Sum;
            public uint[] Table = new uint[4096];   // R152: the board's table ceiling
        }
        private readonly FakePattern[] _pat =
            new FakePattern[] { new FakePattern(), new FakePattern(),
                new FakePattern(), new FakePattern(), new FakePattern(),
                new FakePattern(), new FakePattern(), new FakePattern() };
        private readonly FakePwmOutput[] _pwm =
            new FakePwmOutput[] { new FakePwmOutput(), new FakePwmOutput(),
                new FakePwmOutput(), new FakePwmOutput(), new FakePwmOutput(),
                new FakePwmOutput(), new FakePwmOutput(), new FakePwmOutput() };
        private int _dacDataFramesSeen;
        public readonly DirectDatagramSource Source = new DirectDatagramSource();

        public string Description { get { return "fake ENF board"; } }
        public bool IsOpen { get; private set; }
        public int BytesAvailable { get { return 0; } }
        public bool Dtr { get; set; }
        public bool Rts { get; set; }

        public void Open() { IsOpen = true; }
        public void Close() { IsOpen = false; }
        public int Read(byte[] buffer, int offset, int count) { return 0; }
        public void PurgeBuffers() { }

        public void Write(byte[] buffer, int offset, int count)
        {
            if (count <= 0) return;
            byte[] chunk = new byte[count];
            Buffer.BlockCopy(buffer, offset, chunk, 0, count);
            lock (_gate)
            {
                byte[] merged = new byte[_rxBuffer.Length + chunk.Length];
                Buffer.BlockCopy(_rxBuffer, 0, merged, 0, _rxBuffer.Length);
                Buffer.BlockCopy(chunk, 0, merged, _rxBuffer.Length, chunk.Length);
                _rxBuffer = merged;
                DrainFrames();
            }
        }

        private void DrainFrames()
        {
            while (_rxBuffer.Length >= 10)
            {
                int len = _rxBuffer[6] | (_rxBuffer[7] << 8);
                if (_rxBuffer.Length < 10 + len) return;
                byte[] frame = new byte[10 + len];
                Buffer.BlockCopy(_rxBuffer, 0, frame, 0, frame.Length);
                byte[] rest = new byte[_rxBuffer.Length - frame.Length];
                Buffer.BlockCopy(_rxBuffer, frame.Length, rest, 0, rest.Length);
                _rxBuffer = rest;
                _frames.Add(frame);
                HandleFrame(frame);
            }
        }

        private void HandleFrame(byte[] frame)
        {
            byte cmd;
            byte seq;
            byte[] payload;
            if (!EnfProtocol.TryDecodeFrame(frame, out cmd, out seq, out payload))
            {
                return;             // not a frame we recognise — ignored
            }
            if (Silent) return;    // a dead board answers nothing at all
            switch (cmd)
            {
                case EnfProtocol.CmdEncoderCaps:
                    EncoderCapsQueries++;
                    if (!EncoderCapsSupported)
                    {
                        Respond(cmd, seq, EnfProtocol.StBadCmd, new byte[0]);
                        break;
                    }
                    Respond(cmd, seq, EnfProtocol.StOk,
                        EnfEncoderCaps.BuildReply(EnfProtocol.EncoderWireVersion,
                            EncoderCapsMaxPoints,
                            EnfProtocol.EncoderLegacyMaxChunkWords,
                            EncoderCapsFeatures));
                    break;
                case EnfProtocol.CmdPing:
                    Respond(cmd, seq, EnfProtocol.StOk,
                        EnfTestBytes.Concat(EnfTestBytes.U32(123456), Encoding.ASCII.GetBytes("enf-hw 0.1.0-p1f")));
                    break;
                case EnfProtocol.CmdGetStatus:
                    GetStatusRequests++;
                    GetStatusLastPayloadLength = (byte)payload.Length;
                    if (payload.Length > 1)
                        Respond(cmd, seq, EnfProtocol.StBadLen, new byte[0]);
                    else if (payload.Length == 1 && payload[0] != EnfProtocol.GetStatusResetInterval)
                        Respond(cmd, seq, EnfProtocol.StParam, new byte[0]);
                    else if (payload.Length == 1 && RejectGetStatusResetAsOldFlash)
                        Respond(cmd, seq, EnfProtocol.StBadLen, new byte[0]);
                    else
                    {
                        if (payload.Length == 1) GetStatusResetRequests++;
                        Respond(cmd, seq, EnfProtocol.StOk,
                            GetStatusBody ?? BuildGetStatusBody());
                    }
                    break;
                case EnfProtocol.CmdGetInfo:
                    if (PwmOldFlash)
                    {
                        // R148: a pre-v2 flash — the v1 descriptor only,
                        // so the rack-lock path is exercisable.
                        Respond(cmd, seq, EnfProtocol.StOk, EnfTestBytes.Concat(
                            EnfProtocol.Tlv(EnfProtocol.TagBoardId,
                                Encoding.ASCII.GetBytes("ENF-H743")),
                            EnfProtocol.Tlv(EnfProtocol.TagFwVersion,
                                Encoding.ASCII.GetBytes("enf-hw 0.1.0-p1f")),
                            EnfProtocol.Tlv(EnfProtocol.TagAdcCount, new byte[] { 3 }),
                            EnfProtocol.Tlv(EnfProtocol.TagHwCaps, new byte[] { 0x0F }),
                            EnfProtocol.Tlv(EnfProtocol.TagSdramBytes, EnfTestBytes.U32(32 * 1024 * 1024))));
                        break;
                    }
                    Respond(cmd, seq, EnfProtocol.StOk, EnfTestBytes.Concat(
                        EnfProtocol.Tlv(EnfProtocol.TagBoardId,
                            Encoding.ASCII.GetBytes(BoardId)),
                        EnfProtocol.Tlv(EnfProtocol.TagFwVersion,
                            Encoding.ASCII.GetBytes("enf-hw 0.1.0-p1f")),
                        EnfProtocol.Tlv(EnfProtocol.TagAdcCount, new byte[] { 3 }),
                        EnfProtocol.Tlv(EnfProtocol.TagHwCaps, EnfTestBytes.U32(0x19F)),
                        EnfProtocol.Tlv(EnfProtocol.TagSdramBytes, EnfTestBytes.U32(32 * 1024 * 1024)),
                        EnfProtocol.Tlv(EnfProtocol.TagModelName,
                            Encoding.ASCII.GetBytes(BoardModel)),
                        EnfProtocol.Tlv(EnfProtocol.TagAdcPinNames,
                            FakePwmPinNames),
                        EnfProtocol.Tlv(EnfProtocol.TagPwmOutputs, FakePwmTable),
                        EnfProtocol.Tlv(EnfProtocol.TagDacCount, new byte[] { 2 }),
                        EnfProtocol.Tlv(EnfProtocol.TagDacPinNames,
                            Encoding.ASCII.GetBytes("PA4\0PA5")),
                        EnfProtocol.Tlv(EnfProtocol.TagLaCount, new byte[] { LogicCount }),
                        EnfProtocol.Tlv(EnfProtocol.TagLaPinNames,
                            Encoding.ASCII.GetBytes(LogicPinNames)),
                        EnfProtocol.Tlv(EnfProtocol.TagLaGroups, new byte[] { LogicGroups }),
                        EnfProtocol.TlvU32(EnfProtocol.TagVrefMeasUv, 3284000u),
                        EnfProtocol.TlvU32(EnfProtocol.TagLinkBudgetBps, LinkBudgetBps),
                        SiliconRevision == 0 ? new byte[0]
                            : EnfProtocol.TlvU32(EnfProtocol.TagAdcRevision, SiliconRevision)));
                    break;
                case EnfProtocol.CmdSetPwm:
                    HandleSetPwm(cmd, seq, payload);
                    break;
                case EnfProtocol.CmdSetPwmPattern:
                    HandleSetPwmPattern(cmd, seq, payload);
                    break;
                case EnfProtocol.CmdSetPwmPatternData:
                    HandleSetPwmPatternData(cmd, seq, payload);
                    break;
                case EnfProtocol.CmdSetAcqConfig:
                {
                    _replayEnabled = false;
                    byte[] echo = payload;
                    if ((ResolveEchoRate || RateEchoOverride != 0) && echo.Length > 4)
                    {
                        // R282q: the firmware's law — the request resolves on
                        // the 240 MHz ladder and the echo carries the ACTUAL
                        // (110 kHz -> 109 991). The TLV is u32, the rewrite is
                        // in place (same length); RateEchoOverride writes a lie.
                        echo = (byte[])payload.Clone();
                        int o = 0;
                        while (o + 2 <= echo.Length)
                        {
                            byte tag = echo[o];
                            int len = echo[o + 1];
                            if (o + 2 + len > echo.Length) break;
                            if (tag == EnfProtocol.TagRate && len == 4)
                            {
                                uint req = (uint)(echo[o + 2] | (echo[o + 3] << 8)
                                    | (echo[o + 4] << 16) | (echo[o + 5] << 24));
                                uint act = RateEchoOverride != 0
                                    ? RateEchoOverride
                                    : EnfStreamLimits.ResolveRateHz(req, EnfStreamLimits.AcqMode0CapHz);
                                echo[o + 2] = (byte)(act & 0xFF);
                                echo[o + 3] = (byte)((act >> 8) & 0xFF);
                                echo[o + 4] = (byte)((act >> 16) & 0xFF);
                                echo[o + 5] = (byte)((act >> 24) & 0xFF);
                                break;
                            }
                            o += 2 + len;
                        }
                    }
                    if (OmitSampleTimeEcho)
                    {
                        var oldFlashEcho = new List<byte>();
                        for (int i = 0; i + 2 <= echo.Length; )
                        {
                            int end = i + 2 + echo[i + 1];
                            if (end > echo.Length) break;
                            if (echo[i] != EnfProtocol.TagSampleTime)
                                for (int j = i; j < end; j++) oldFlashEcho.Add(echo[j]);
                            i = end;
                        }
                        echo = oldFlashEcho.ToArray();
                    }
                    if (CorruptEcho && echo.Length > 4)
                    {
                        echo = (byte[])echo.Clone();
                        echo[2] ^= 0x01;        // a value byte inside the TLV span
                    }
                    ushort ck = EnfProtocol.Crc16(echo, 0, echo.Length);
                    Respond(cmd, seq, EnfProtocol.StOk,
                        EnfTestBytes.Concat(new[] { (byte)(ck & 0xFF), (byte)((ck >> 8) & 0xFF) }, echo));
                    break;
                }
                case EnfProtocol.CmdReplaySetup:
                    _replayEnabled = ReplaySupported && payload.Length == 1 && payload[0] == 1;
                    Respond(cmd, seq, _replayEnabled ? EnfProtocol.StOk : EnfProtocol.StBadCmd,
                        _replayEnabled ? new byte[] { 1 } : new byte[0]);
                    break;
                case EnfProtocol.CmdReplayGet:
                {
                    if (BeforeReplayGet != null) BeforeReplayGet();
                    byte[] cached;
                    uint dseq = payload.Length == 5 ? EnfProtocol.ReadU32(payload, 1) : 0u;
                    if (!_replayEnabled || payload.Length != 5 || payload[0] != 1
                        || !_replayPackets.TryGetValue(dseq, out cached))
                        Respond(cmd, seq, EnfProtocol.StOrder, new byte[0]);
                    else
                    {
                        if (!DropReplay) EmitDatagram(cached, StreamTransport);
                        Respond(cmd, seq, EnfProtocol.StOk, payload);
                    }
                    break;
                }
                case EnfProtocol.CmdStart:
                    _replayPackets.Clear();
                    if (BeforeStartAck != null) BeforeStartAck();
                    Respond(cmd, seq, AcqStartStatus,
                        AcqStartStatus == EnfProtocol.StOk ? new byte[] { 1 } : AcqStartFaultBody);
                    if (AcqStartStatus == EnfProtocol.StOk)
                    {
                        AcqStreaming = true;
                        lock (_gate) _dseq = 0;
                    }
                    break;
                case EnfProtocol.CmdSetFftConfig:
                {
                    // R280: the echo law — [ck u16][the request's TLVs],
                    // the same parity as SET_ACQ_CONFIG.
                    ushort ck = EnfProtocol.Crc16(payload, 0, payload.Length);
                    Respond(cmd, seq, EnfProtocol.StOk,
                        EnfTestBytes.Concat(new[] { (byte)(ck & 0xFF), (byte)((ck >> 8) & 0xFF) }, payload));
                    break;
                }
                case EnfProtocol.CmdSetStreamTransport:
                {
                    if (!StreamTransportSupported)
                    {
                        Respond(cmd, seq, EnfProtocol.StBadCmd, new byte[0]);
                    }
                    else if (payload.Length != 1)
                    {
                        Respond(cmd, seq, EnfProtocol.StBadLen, new byte[0]);
                    }
                    else if (payload[0] > EnfProtocol.StreamTransportTcp)
                    {
                        Respond(cmd, seq, EnfProtocol.StParam, new byte[0]);
                    }
                    else if (AcqStreaming)
                    {
                        Respond(cmd, seq, EnfProtocol.StOrder, new byte[0]);
                    }
                    else
                    {
                        Respond(cmd, seq, EnfProtocol.StOk,
                            EnfProtocol.TlvU8(EnfProtocol.TagStreamTransport, payload[0]));
                    }
                    break;
                }
                case EnfProtocol.CmdSetNet:
                {
                    // enf_ctl.c law: the payload length MUST be 6 (else
                    // ST_BAD_LEN), the port non-zero (else ST_PARAM); the
                    // answer echoes the new destination as TLV 0x06.
                    if (payload.Length != 6)
                    {
                        Respond(cmd, seq, EnfProtocol.StBadLen, new byte[0]);
                    }
                    else if (payload[4] == 0 && payload[5] == 0)
                    {
                        Respond(cmd, seq, EnfProtocol.StParam, new byte[0]);
                    }
                    else
                    {
                        Respond(cmd, seq, EnfProtocol.StOk,
                            EnfProtocol.Tlv(EnfProtocol.TagNetDest, payload));
                    }
                    break;
                }
                case EnfProtocol.CmdStop:
                    if (AcqStopDrainReplies > 0)
                    {
                        AcqStopDrainReplies--;
                        Respond(cmd, seq, EnfProtocol.StBusy, new byte[] { (byte)'D', (byte)'R', (byte)'N' });
                        break;
                    }
                    Respond(cmd, seq, AcqStopStatus,
                        AcqStopStatus == EnfProtocol.StOk
                            ? BuildStopResponseBody()
                            : new byte[0]);
                    if (AcqStopStatus == EnfProtocol.StOk) AcqStreaming = false;
                    if (AfterStopAck != null) AfterStopAck();
                    break;
                case EnfProtocol.CmdSetDac:
                {
                    if (DacBadCmd)
                    {
                        Respond(cmd, seq, EnfProtocol.StBadCmd, new byte[0]);
                        break;
                    }
                    // the TLV plane: CONFIG (points+psc+arr) or STOP (enable 0)
                    int channel = -1; int points = -1; int psc = -1;
                    int arr = -1; int enable = -1; int sync = -1;
                    List<KeyValuePair<byte, byte[]>> tlvs;
                    if (!EnfProtocol.TryParseTlvs(payload, 0, payload.Length, out tlvs))
                    {
                        Respond(cmd, seq, EnfProtocol.StBadLen, new byte[0]);
                        break;
                    }
                    for (int i = 0; i < tlvs.Count; i++)
                    {
                        if (tlvs[i].Key == EnfProtocol.TagDacChannel && tlvs[i].Value.Length == 1)
                        { channel = tlvs[i].Value[0]; }
                        else if (tlvs[i].Key == EnfProtocol.TagDacPoints && tlvs[i].Value.Length == 2)
                        { points = tlvs[i].Value[0] | (tlvs[i].Value[1] << 8); }
                        else if (tlvs[i].Key == EnfProtocol.TagDacPsc && tlvs[i].Value.Length == 2)
                        { psc = tlvs[i].Value[0] | (tlvs[i].Value[1] << 8); }
                        else if (tlvs[i].Key == EnfProtocol.TagDacArr && tlvs[i].Value.Length == 2)
                        { arr = tlvs[i].Value[0] | (tlvs[i].Value[1] << 8); }
                        else if (tlvs[i].Key == EnfProtocol.TagDacEnable && tlvs[i].Value.Length == 1)
                        { enable = tlvs[i].Value[0]; }
                        else if (tlvs[i].Key == EnfProtocol.TagDacSync && tlvs[i].Value.Length == 1)
                        { sync = tlvs[i].Value[0]; }
                    }
                    // R118: the SYNC frame (the faithful mini enf_dac.c):
                    // channel-less; one frame one intent; the mask names
                    // the RUNNING channels (the ones the port restarts);
                    // the echo's per-channel integers are channel 0's.
                    if (sync >= 0)
                    {
                        if (sync == 0 || points >= 0 || enable == 0 || DacSyncRefuse)
                        {
                            Respond(cmd, seq, EnfProtocol.StParam, new byte[0]);
                            break;
                        }
                        int mask = (_dac[0].Running ? 1 : 0) | (_dac[1].Running ? 2 : 0);
                        _dacSyncMask = mask;
                        DacLastSyncMask = mask;
                        DacSyncCalls++;
                        Respond(cmd, seq, EnfProtocol.StOk, BuildDacEcho(_dac[0]));
                        break;
                    }
                    if (channel < 0 || channel > 1)
                    {
                        Respond(cmd, seq, EnfProtocol.StParam, new byte[0]);
                        break;
                    }
                    FakeDacChannel ch = _dac[channel];
                    if (enable == 0 && points < 0)
                    {
                        ch.Running = false;     // the stop law (idempotent)
                        Respond(cmd, seq, EnfProtocol.StOk, BuildDacEcho(ch));
                        break;
                    }
                    if (points < 16 || points > 4096 || psc < 0 || arr < 0)
                    {
                        Respond(cmd, seq, EnfProtocol.StParam, new byte[0]);
                        break;
                    }
                    ch.Configured = true;       // the config law: arm, cursor 0
                    ch.Points = points;
                    ch.Psc = psc;
                    ch.Arr = arr;
                    ch.Received = 0;
                    ch.Running = false;
                    Respond(cmd, seq, EnfProtocol.StOk, BuildDacEcho(ch));
                    break;
                }
                case EnfProtocol.CmdSetDacData:
                {
                    // the BINARY plane: [ch u8][pad][count u16][codes]
                    if (DacBadCmd)
                    {
                        Respond(cmd, seq, EnfProtocol.StBadCmd, new byte[0]);
                        break;
                    }
                    if (payload.Length < 4 || payload[1] != 0)
                    {
                        Respond(cmd, seq, EnfProtocol.StBadLen, new byte[0]);
                        break;
                    }
                    int channel = payload[0];
                    int count = payload[2] | (payload[3] << 8);
                    if (channel < 0 || channel > 1
                        || 4 + count * 2 != payload.Length || count < 1)
                    {
                        Respond(cmd, seq, EnfProtocol.StParam, new byte[0]);
                        break;
                    }
                    FakeDacChannel ch = _dac[channel];
                    if (!ch.Configured)
                    {
                        Respond(cmd, seq, EnfProtocol.StOrder, new byte[0]);
                        break;
                    }
                    if (ch.Received + count > ch.Points)
                    {
                        Respond(cmd, seq, EnfProtocol.StParam, new byte[0]);
                        break;
                    }
                    _dacDataFramesSeen++;
                    int store = count;
                    if (DacLoseFirstData && _dacDataFramesSeen == 1) store = 0;
                    if (DacDoubleStore) store = count * 2;   // the LIE: no clamp —
                    // a lying device reports its true (wrong) cursor; the
                    // host's strict progress law must catch the disagreement
                    for (int i = 0; i < store; i++)
                    {
                        // the bench-caught bound (2850/4): the double-store
                        // lie replays the SAME chunk (i-count on the second
                        // pass) — the payload read stays inside the frame
                        // while the reported cursor runs past it
                        int src = i < count ? i : i - count;
                        int idx = ch.Received + i;
                        if (idx >= 0 && idx < ch.Table.Length)
                        {
                            ch.Table[idx] =
                                (ushort)(payload[4 + 2 * src] | (payload[5 + 2 * src] << 8));
                        }
                    }
                    ch.Received += store;
                    if (ch.Received == ch.Points)
                    {
                        ch.Running = true;      // the completing chunk applies
                    }
                    Respond(cmd, seq, EnfProtocol.StOk, BuildDacEcho(ch));
                    break;
                }
                case EnfProtocol.CmdDecodeCaps:
                    Respond(cmd, seq, DecodeSupported ? EnfProtocol.StOk : EnfProtocol.StBadCmd,
                        DecodeSupported ? new byte[] { 0xFE, 0x07, 4, EnfProtocol.DecodeWireVersion } : new byte[0]);
                    break;
                case EnfProtocol.CmdDecodeConfig:
                    DecodeArmed = DecodeSupported && payload.Length > 0;
                    Respond(cmd, seq, DecodeSupported ? EnfProtocol.StOk : EnfProtocol.StBadCmd, new byte[0]);
                    break;
                case EnfProtocol.CmdDecodeStats:
                {
                    if (!DecodeStatsSupported || !DecodeArmed)
                    {
                        Respond(cmd, seq, DecodeStatsSupported ? EnfProtocol.StOrder : EnfProtocol.StBadCmd, new byte[0]);
                        break;
                    }
                    var data = new byte[16];
                    for (int i = 0; i < 8; i++) data[i] = (byte)(DecodeIndex >> (8 * i));
                    byte[] gaps = EnfTestBytes.U32(DecodeRawGapSamples);
                    byte[] pending = EnfTestBytes.U32(DecodePendingFrameDrops);
                    Buffer.BlockCopy(gaps, 0, data, 8, 4);
                    Buffer.BlockCopy(pending, 0, data, 12, 4);
                    Respond(cmd, seq, EnfProtocol.StOk, data);
                    break;
                }
                case EnfProtocol.CmdDecodeRead:
                {
                    if (!DecodeSupported || !DecodeArmed)
                    {
                        Respond(cmd, seq, EnfProtocol.StOrder, new byte[0]);
                        break;
                    }
                    var frames = new List<HwDecodeFrame>();
                    int cap = payload.Length >= 2 ? payload[0] | (payload[1] << 8) : 48;
                    while (frames.Count < cap && DecodeFrameQueue.Count > 0)
                        frames.Add(DecodeFrameQueue.Dequeue());
                    Respond(cmd, seq, EnfProtocol.StOk, HwFrameCodec.EncodeReply(frames, DecodePendingFrameDrops));
                    DecodePendingFrameDrops = 0;
                    break;
                }
                case EnfProtocol.CmdLogicStreamArm:
                {
                    _logicPollFakeSeq = LogicPollFirstSequence;
                    _logicPollFakeFirst = 0;
                    bool push = payload.Length > 0 && payload[0] != 0
                        && LogicStreamPushMode && LogicStreamArmStatus == EnfProtocol.StOk;
                    Respond(cmd, seq, LogicStreamArmStatus,
                        push ? EnfProtocol.TlvU8(EnfProtocol.TagLogicPush, 1) : new byte[0]);
                    if (push)
                    {
                        uint first = 0;
                        ushort pushSeq = LogicStreamPushFirstSeq;
                        while (LogicStreamSlices.Count > 0)
                        {
                            KeyValuePair<uint, ushort[]> slice = LogicStreamSlices.Dequeue();
                            first += slice.Key;
                            byte[] ev = EnfTestBytes.Concat(
                                new byte[] { EnfProtocol.EvLogicStream, (byte)pushSeq, (byte)(pushSeq >> 8) },
                                EnfTestBytes.U32(slice.Key), LogicStreamPackedMode
                                    ? FakePackedLogicBlock(slice.Value, first)
                                    : FakeLogicBlock(slice.Value, first, false));
                            EmitDatagram(EnfTestBytes.Concat(EnfProtocol.StreamHeader(0, 0, _dseq++),
                                EnfProtocol.Chunk(EnfProtocol.ChEvent, ev)), StreamTransport);
                            first += (uint)(slice.Value == null ? 0 : slice.Value.Length);
                            pushSeq++;
                        }
                    }
                    break;
                }
                case EnfProtocol.CmdLogicStreamRead:
                {
                    if (LogicPollReplyTooShort)
                    { Respond(cmd, seq, EnfProtocol.StOk, new byte[] { 0 }); break; }
                    if (DecodeArmed)
                    { Respond(cmd, seq, EnfProtocol.StOrder, new byte[0]); break; }
                    KeyValuePair<uint, ushort[]> slice = LogicStreamSlices.Count > 0
                        ? LogicStreamSlices.Dequeue()
                        : new KeyValuePair<uint, ushort[]>(0, new ushort[0]);
                    byte[] pollBlock = LogicStreamPackedMode
                        ? FakePackedLogicBlock(slice.Value, _logicPollFakeFirst)
                        : FakeLogicBlock(slice.Value, _logicPollFakeFirst, false);
                    if (pollBlock.Length > 0)
                    {
                        _logicPollFakeSeq += LogicPollSkipBeforeNextBlock;
                        LogicPollSkipBeforeNextBlock = 0;
                        pollBlock[0] = (byte)_logicPollFakeSeq;
                        pollBlock[1] = (byte)(_logicPollFakeSeq >> 8);
                        _logicPollFakeSeq++;
                    }
                    _logicPollFakeFirst += slice.Key + (uint)(slice.Value == null ? 0 : slice.Value.Length);
                    Respond(cmd, seq, EnfProtocol.StOk, EnfTestBytes.Concat(
                        EnfTestBytes.U32(slice.Key), pollBlock));
                    break;
                }
                case EnfProtocol.CmdLogicArm:
                    Respond(cmd, seq, EnfProtocol.StOk, new byte[0]);
                    break;
                case EnfProtocol.CmdLogicStop:
                    Respond(cmd, seq, LogicStopStatus, new byte[0]);
                    break;
                case EnfProtocol.CmdLogicBlock:
                {
                    uint from = payload.Length >= 4
                        ? (uint)(payload[0] | (payload[1] << 8) | (payload[2] << 16) | (payload[3] << 24))
                        : 0;
                    int pairsRequested = payload.Length >= 6 ? payload[4] | (payload[5] << 8) : 0;
                    if (LogicFinitePairCap > 0 && pairsRequested > LogicFinitePairCap)
                    {
                        Respond(cmd, seq, EnfProtocol.StOverrun, null); break;
                    }
                    if (LogicFiniteStatus != 0 && LogicFiniteStatusFrom >= 0
                        && from == (uint)LogicFiniteStatusFrom && LogicFiniteStatusRemaining != 0)
                    {
                        if (LogicFiniteStatusRemaining > 0) LogicFiniteStatusRemaining--;
                        Respond(cmd, seq, LogicFiniteStatus, null); break;
                    }
                    int start = (int)Math.Min((long)from, LogicFiniteWords.Length);
                    int count = LogicFiniteWords.Length - start;
                    if (count == 0 && LogicFiniteEmptyAsParam)
                    {
                        Respond(cmd, seq, EnfProtocol.StParam, null); break;
                    }
                    if (LogicFiniteChunkLimit > 0) count = Math.Min(count, LogicFiniteChunkLimit);
                    var remaining = new ushort[count];
                    Array.Copy(LogicFiniteWords, start, remaining, 0, count);
                    bool fault = LogicFiniteFaultFrom >= 0 && from == (uint)LogicFiniteFaultFrom;
                    uint first = fault ? unchecked((uint)((long)from + LogicFiniteFirstDelta)) : from;
                    byte[] block = FakeLogicBlock(remaining, first, true);
                    if (fault && LogicFiniteFaultRate != 0)
                        Buffer.BlockCopy(EnfTestBytes.U32(LogicFiniteFaultRate), 0, block, 11, 4);
                    Respond(cmd, seq, EnfProtocol.StOk, block);
                    break;
                }
                case EnfProtocol.CmdLogicMaxPerf:
                {
                    if (payload == null || payload.Length < 1 || payload[0] > 1)
                    {
                        Respond(cmd, seq, EnfProtocol.StParam, new byte[0]);
                        break;
                    }
                    bool mpOn = payload[0] != 0;
                    _fakeLogicMaxPerf = mpOn;
                    if (mpOn)
                    {
                        _dac[0].Running = false;
                        _dac[1].Running = false;
                    }
                    byte[] mpTags = EnfProtocol.TlvU8(0x58, (byte)(mpOn ? 1 : 0));
                    ushort mpCk = EnfProtocol.Crc16(mpTags, 0, mpTags.Length);
                    Respond(cmd, seq, EnfProtocol.StOk,
                        EnfTestBytes.Concat(new[] { (byte)(mpCk & 0xFF), (byte)((mpCk >> 8) & 0xFF) }, mpTags));
                    break;
                }
                case EnfProtocol.CmdSetLogic:
                {
                    List<KeyValuePair<byte, byte[]>> lTlvs;
                    if (!EnfProtocol.TryParseTlvs(payload, 0, payload.Length, out lTlvs))
                    {
                        Respond(cmd, seq, EnfProtocol.StParam, new byte[0]);
                        break;
                    }
                    uint lRate = 1000000u, lDepth = 4096u;
                    byte lGroups = LogicLaws.GroupBoth;
                    foreach (KeyValuePair<byte, byte[]> kv in lTlvs)
                    {
                        byte[] v = kv.Value;
                        if (kv.Key == 0x50 && v.Length == 4)
                            lRate = (uint)(v[0] | (v[1] << 8) | (v[2] << 16) | (v[3] << 24));
                        else if (kv.Key == 0x51 && v.Length == 4)
                            lDepth = (uint)(v[0] | (v[1] << 8) | (v[2] << 16) | (v[3] << 24));
                        else if (kv.Key == 0x56 && v.Length == 1)
                            lGroups = v[0];
                        else if (kv.Key == 0x58 && v.Length == 1)
                            _fakeLogicMaxPerf = v[0] != 0;
                        else if (kv.Key == EnfProtocol.TagLogicLaneMask && v.Length == 2)
                            LogicLaneMask = (ushort)(v[0] | (v[1] << 8));
                    }
                    uint maxR = _fakeLogicMaxPerf ? (uint)LogicLaws.MaxPerfRateHz : (uint)LogicLaws.MaxRateHz;
                    if (lRate < (uint)LogicLaws.MinRateHz || lRate > maxR)
                    {
                        Respond(cmd, seq, EnfProtocol.StParam, new byte[0]);
                        break;
                    }
                    byte[] lEchoTags = EnfTestBytes.Concat(
                        EnfProtocol.TlvU32(0x50, lRate),
                        EnfProtocol.TlvU32(0x51, lDepth),
                        EnfProtocol.TlvU8(0x56, lGroups),
                        // QueryLogicDepthMax probes the board, not a host
                        // constant. Return the real Port H fake ring budget.
                        EnfProtocol.TlvU32(0x57, (uint)LogicLaws.PortHByteSamples),
                        EnfProtocol.TlvU8(0x58, (byte)(_fakeLogicMaxPerf ? 1 : 0)));
                    ushort lCk = EnfProtocol.Crc16(lEchoTags, 0, lEchoTags.Length);
                    Respond(cmd, seq, EnfProtocol.StOk,
                        EnfTestBytes.Concat(new[] { (byte)(lCk & 0xFF), (byte)((lCk >> 8) & 0xFF) }, lEchoTags));
                    break;
                }
            }
        }

        private bool _fakeLogicMaxPerf;

        // Tiny test fixtures use one valid RLE pair per sample. Poll-mode
        // empty replies carry only the dropped-count prefix; finite reads
        // instead need a valid zero-pair block to mark the end of a record.
        private static byte[] FakePackedLogicBlock(ushort[] words, uint first)
        {
            if (words == null || words.Length == 0) return new byte[0];
            byte[] bytes = new byte[LogicBlock.PackedHeaderBytes + (words.Length + 7) / 8];
            bytes[2] = LogicBlock.FlagPacked;
            Buffer.BlockCopy(EnfTestBytes.U32(first), 0, bytes, 3, 4);
            Buffer.BlockCopy(EnfTestBytes.U32((uint)words.Length), 0, bytes, 7, 4);
            Buffer.BlockCopy(EnfTestBytes.U32(1000000), 0, bytes, 11, 4);
            bytes[17] = 0x01; // D0 only, one bit/sample
            bytes[19] = 0x01;
            for (int i = 0; i < words.Length; i++)
                if ((words[i] & 1u) != 0) bytes[20 + i / 8] |= (byte)(1 << (i % 8));
            return bytes;
        }

        private static byte[] FakeLogicBlock(ushort[] words, uint first, bool emptyHeader)
        {
            if (words == null) words = new ushort[0];
            if (words.Length == 0 && !emptyHeader) return new byte[0];
            if (words.Length > LogicBlock.MaxPairs) throw new ArgumentException("Test block too large.");
            byte[] bytes = new byte[LogicBlock.HeaderBytes + words.Length * 4];
            bytes[2] = LogicBlock.FlagRunLength;
            Buffer.BlockCopy(EnfTestBytes.U32(first), 0, bytes, 3, 4);
            Buffer.BlockCopy(EnfTestBytes.U32((uint)words.Length), 0, bytes, 7, 4);
            Buffer.BlockCopy(EnfTestBytes.U32(1000000), 0, bytes, 11, 4);
            bytes[15] = (byte)(words.Length & 0xFF);
            bytes[16] = (byte)((words.Length >> 8) & 0xFF);
            for (int i = 0; i < words.Length; i++)
            {
                int at = LogicBlock.HeaderBytes + i * 4;
                bytes[at] = (byte)(i & 0xFF);
                bytes[at + 1] = (byte)((i >> 8) & 0xFF);
                bytes[at + 2] = (byte)(words[i] & 0xFF);
                bytes[at + 3] = (byte)((words[i] >> 8) & 0xFF);
            }
            return bytes;
        }

        /// <summary>The board's own DAC state as TLVs, ck-prefixed (the
        /// device law - the same shape enf_dac.c's ENF_DacEcho builds).</summary>
        private byte[] BuildDacEcho(FakeDacChannel ch)
        {
            byte[] tlvs = EnfTestBytes.Concat(
                EnfProtocol.TlvU16(EnfProtocol.TagDacEchoPoints, (ushort)ch.Points),
                EnfProtocol.TlvU16(EnfProtocol.TagDacEchoPsc, (ushort)ch.Psc),
                EnfProtocol.TlvU16(EnfProtocol.TagDacEchoArr, (ushort)ch.Arr),
                EnfProtocol.TlvU16(EnfProtocol.TagDacEchoReceived, (ushort)ch.Received),
                EnfProtocol.TlvU8(EnfProtocol.TagDacEchoRunning, ch.Running ? (byte)1 : (byte)0),
                EnfProtocol.TlvU8(EnfProtocol.TagDacEchoSynced, (byte)_dacSyncMask));
            ushort ck = EnfProtocol.Crc16(tlvs, 0, tlvs.Length);
            return EnfTestBytes.Concat(
                new[] { (byte)(ck & 0xFF), (byte)((ck >> 8) & 0xFF) }, tlvs);
        }

        /// <summary>Test-side: the stored table + the running flag.</summary>
        public bool DacIsRunning(int channel) { return _dac[channel].Running; }
        public ushort DacCode(int channel, int index)
        { return _dac[channel].Table[index]; }

        // R148: a faithful mini enf_pwm.c — the descriptor's table, the
        // atomic RUN, the keep-flags law, the [ck]+7-tag echo, the
        // honest ST_PARAM refusals (the C twin lives in test_host.c).
        private void HandleSetPwm(byte cmd, byte seq, byte[] payload)
        {
            if (PwmBadCmd)
            {
                Respond(cmd, seq, EnfProtocol.StBadCmd, new byte[0]);
                return;
            }
            List<KeyValuePair<byte, byte[]>> tlvs;
            if (!EnfProtocol.TryParseTlvs(payload, 0, payload.Length, out tlvs))
            {
                Respond(cmd, seq, EnfProtocol.StParam, new byte[0]);
                return;
            }
            int output = -1; int enable = -1; int dtg = -1; int invert = -1;
            bool havePsc = false, haveArr = false, haveCcr = false;
            int psc = 0; uint arr = 0; uint ccr = 0;
            foreach (KeyValuePair<byte, byte[]> kv in tlvs)
            {
                byte[] v = kv.Value;
                switch (kv.Key)
                {
                    case EnfProtocol.TagPwmOutput:
                        if (v.Length == 1) output = v[0]; break;
                    case EnfProtocol.TagPwmEnable:
                        if (v.Length == 1) enable = v[0]; break;
                    case EnfProtocol.TagPwmPsc:
                        if (v.Length == 2) { psc = v[0] | (v[1] << 8); havePsc = true; } break;
                    case EnfProtocol.TagPwmArr:
                        if (v.Length == 4)
                        {
                            arr = (uint)(v[0] | (v[1] << 8) | (v[2] << 16) | (v[3] << 24));
                            haveArr = true;
                        }
                        break;
                    case EnfProtocol.TagPwmCcr:
                        if (v.Length == 4)
                        {
                            ccr = (uint)(v[0] | (v[1] << 8) | (v[2] << 16) | (v[3] << 24));
                            haveCcr = true;
                        }
                        break;
                    case EnfProtocol.TagPwmDtg:
                        if (v.Length == 1) dtg = v[0]; break;
                    case EnfProtocol.TagPwmInvert:
                        if (v.Length == 1) invert = v[0]; break;
                }
            }
            if (output < 0 || output >= _pwm.Length)
            {
                Respond(cmd, seq, EnfProtocol.StParam, new byte[0]);
                return;
            }
            FakePwmOutput o = _pwm[output];
            if (enable != 1)
            {
                o.Running = false;
            }
            else
            {
                bool wide = (FakePwmTable[4 * output + 3] & 0x04) != 0;
                if (!havePsc || !haveArr || !haveCcr || arr < 1
                    || (!wide && arr > 0xFFFF) || (ulong)ccr > (ulong)arr + 1UL)
                {
                    Respond(cmd, seq, EnfProtocol.StParam, new byte[0]);
                    return;
                }
                o.Psc = psc; o.Arr = arr; o.Ccr = ccr;
                if (dtg >= 0) o.Dtg = (byte)dtg;
                if (invert >= 0) o.Invert = (byte)invert;
                o.Running = true;
            }
            byte[] echoTags = EnfTestBytes.Concat(
                EnfProtocol.TlvU8(EnfProtocol.TagPwmEchoOutput, (byte)output),
                EnfProtocol.TlvU8(EnfProtocol.TagPwmEchoRunning, (byte)(o.Running ? 1 : 0)),
                EnfProtocol.TlvU16(EnfProtocol.TagPwmEchoPsc, (ushort)o.Psc),
                EnfProtocol.TlvU32(EnfProtocol.TagPwmEchoArr, o.Arr),
                EnfProtocol.TlvU32(EnfProtocol.TagPwmEchoCcr, PwmEchoLies ? o.Ccr + 7 : o.Ccr),
                EnfProtocol.TlvU8(EnfProtocol.TagPwmEchoDtg, o.Dtg),
                EnfProtocol.TlvU8(EnfProtocol.TagPwmEchoInvert, o.Invert));
            ushort ck = EnfProtocol.Crc16(echoTags, 0, echoTags.Length);
            Respond(cmd, seq, EnfProtocol.StOk,
                EnfTestBytes.Concat(new[] { (byte)(ck & 0xFF), (byte)((ck >> 8) & 0xFF) }, echoTags));
        }


        // R151: a faithful mini of the pattern core (plan, chunks,
        // FNV sum, refusals, the timer yield).
        private void SendPatternEcho(byte cmd, byte seq, int output)
        {
            FakePattern q = _pat[output];
            byte[] echoTags = EnfTestBytes.Concat(
                EnfProtocol.TlvU8(EnfProtocol.TagPwmEchoOutput, (byte)output),
                EnfProtocol.TlvU16(EnfProtocol.TagPwmEchoPsc, (ushort)q.Psc),
                EnfProtocol.TlvU32(EnfProtocol.TagPwmEchoArr, q.Arr),
                EnfProtocol.TlvU16(EnfProtocol.TagPatEchoPoints, (ushort)q.Points),
                EnfProtocol.TlvU16(EnfProtocol.TagPatEchoReceived, (ushort)q.Received),
                EnfProtocol.TlvU32(EnfProtocol.TagPatEchoSum, PatternSumLies ? q.Sum + 1u : q.Sum),
                EnfProtocol.TlvU8(EnfProtocol.TagPatEchoRunning, (byte)(q.Running ? 1 : 0)));
            ushort ck = EnfProtocol.Crc16(echoTags, 0, echoTags.Length);
            Respond(cmd, seq, EnfProtocol.StOk,
                EnfTestBytes.Concat(new[] { (byte)(ck & 0xFF), (byte)((ck >> 8) & 0xFF) }, echoTags));
        }

        private void HandleSetPwmPattern(byte cmd, byte seq, byte[] payload)
        {
            if (PatternBadCmd)
            {
                Respond(cmd, seq, EnfProtocol.StBadCmd, new byte[0]);
                return;
            }
            List<KeyValuePair<byte, byte[]>> tlvs;
            if (!EnfProtocol.TryParseTlvs(payload, 0, payload.Length, out tlvs))
            {
                Respond(cmd, seq, EnfProtocol.StParam, new byte[0]);
                return;
            }
            int output = -1; int enable = -1; int points = -1;
            bool havePsc = false, haveArr = false;
            int psc = 0; uint arr = 0;
            foreach (KeyValuePair<byte, byte[]> kv in tlvs)
            {
                byte[] v = kv.Value;
                switch (kv.Key)
                {
                    case EnfProtocol.TagPwmOutput:
                        if (v.Length == 1) output = v[0]; break;
                    case EnfProtocol.TagPwmEnable:
                        if (v.Length == 1) enable = v[0]; break;
                    case EnfProtocol.TagPwmPsc:
                        if (v.Length == 2) { psc = v[0] | (v[1] << 8); havePsc = true; } break;
                    case EnfProtocol.TagPwmArr:
                        if (v.Length == 4)
                        {
                            arr = (uint)(v[0] | (v[1] << 8) | (v[2] << 16) | (v[3] << 24));
                            haveArr = true;
                        }
                        break;
                    case EnfProtocol.TagPatPoints:
                        if (v.Length == 2) points = v[0] | (v[1] << 8); break;
                }
            }
            if (output < 0 || output >= _pat.Length)
            {
                Respond(cmd, seq, EnfProtocol.StParam, new byte[0]);
                return;
            }
            FakePattern q = _pat[output];
            if (enable == 0)
            {
                q.Running = false;
                SendPatternEcho(cmd, seq, output);
                return;
            }
            bool wide = (FakePwmTable[4 * output + 3] & 0x04) != 0;
            bool canPat = (FakePwmTable[4 * output + 3] & 0x10) != 0;
            if (!canPat || !havePsc || !haveArr || points < 1 || points > 4096
                || arr < 1 || (!wide && arr > 0xFFFF))
            {
                Respond(cmd, seq, EnfProtocol.StParam, new byte[0]);
                return;
            }
            q.Configured = true;
            q.Psc = psc; q.Arr = arr; q.Points = points;
            q.Received = 0; q.Sum = 2166136261u;
            SendPatternEcho(cmd, seq, output);
        }

        private void HandleSetPwmPatternData(byte cmd, byte seq, byte[] payload)
        {
            if (payload.Length < 4)
            {
                Respond(cmd, seq, EnfProtocol.StBadLen, new byte[0]);
                return;
            }
            // R682c: byte 1 is the R681 continuation flag, and this board
            // had been left behind. R681 taught the host, the firmware,
            // the mirror and the laws that the byte now carries
            // LEGACY/MORE/FINAL -- and left THIS board, the one the
            // Transport self-test actually talks to, enforcing the
            // pre-R681 rule that the pad must be zero. It therefore
            // advertised ENF_ENC_FEAT_CONTINUATION in its 0x27 reply and
            // then answered the very flag it had invited with "bad
            // length". A simulated board that contradicts its own
            // capability reply is worse than no board: the test it fails
            // is a real one, and the test it passes proves nothing.
            //
            // The rules below are enf_pwm.c's, in its order and with its
            // status codes (ENF_PwmPatternDataCommand).
            bool advertisesContinuation = EncoderCapsSupported
                && (EncoderCapsFeatures & EnfProtocol.EncoderFeatureContinuation) != 0;
            byte continuation = payload[1];
            if (!advertisesContinuation)
            {
                // A pre-R681 flash range-checks the pad, which is exactly
                // why the host is forbidden from writing it uninvited.
                // The refusal code is this board's own history, not an
                // invention: that firmware is not here to be asked.
                if (continuation != EnfProtocol.PatChunkLegacy)
                {
                    Respond(cmd, seq, EnfProtocol.StBadLen, new byte[0]);
                    return;
                }
            }
            else if (continuation != EnfProtocol.PatChunkLegacy
                && continuation != EnfProtocol.PatChunkMore
                && continuation != EnfProtocol.PatChunkFinal)
            {
                // "an unknown flag is a host we do not understand, not a
                // pad to ignore" — enf_pwm.c
                Respond(cmd, seq, EnfProtocol.StParam, new byte[0]);
                return;
            }
            int output = payload[0];
            int count = payload[2] | (payload[3] << 8);
            if (output >= _pat.Length || count < 1 || 4 + count * 4 != payload.Length)
            {
                Respond(cmd, seq, count < 1 || 4 + count * 4 != payload.Length
                    ? EnfProtocol.StBadLen : EnfProtocol.StParam, new byte[0]);
                return;
            }
            FakePattern q = _pat[output];
            if (!q.Configured)
            {
                Respond(cmd, seq, EnfProtocol.StOrder, new byte[0]);
                return;
            }
            if (q.Received + count > q.Points)
            {
                Respond(cmd, seq, EnfProtocol.StParam, new byte[0]);
                return;
            }
            for (int i = 0; i < count; i++)
            {
                uint v = (uint)(payload[4 + i * 4] | (payload[5 + i * 4] << 8)
                    | (payload[6 + i * 4] << 16) | (payload[7 + i * 4] << 24));
                if (v > q.Arr + 1u)
                {
                    Respond(cmd, seq, EnfProtocol.StParam, new byte[0]);
                    return;
                }
                q.Table[q.Received + i] = v;
            }
            uint h = q.Sum;
            for (int b = 4; b < payload.Length; b++)
            {
                h = (h ^ payload[b]) * 16777619u;
            }
            q.Sum = h;
            q.Received += count;

            // R682c (enf_pwm.c's two disagreement checks): FINAL that does
            // not fill the plan is a TRUNCATED upload; MORE that already
            // filled it means the host thinks there is more to come. Both
            // leave the table incomplete rather than applied half-written.
            // Tolerating the flag would have been the easy fix and would
            // have proved nothing -- the point of FINAL is that the board
            // can now CONTRADICT the host.
            if (continuation == EnfProtocol.PatChunkFinal && q.Received != q.Points)
            {
                Respond(cmd, seq, EnfProtocol.StParam, new byte[0]);
                return;
            }
            if (continuation == EnfProtocol.PatChunkMore && q.Received == q.Points)
            {
                Respond(cmd, seq, EnfProtocol.StParam, new byte[0]);
                return;
            }
            if (q.Received == q.Points)
            {
                q.Running = true;
                for (int j = 0; j < _pat.Length; j++)
                {
                    if (j != output
                        && FakePwmTable[4 * j] == FakePwmTable[4 * output]) _pat[j].Running = false;
                }
            }
            SendPatternEcho(cmd, seq, output);
        }

        /// <summary>Test-side: the pattern's running flag + stored words.</summary>
        public bool PatternIsRunning(int output) { return _pat[output].Running; }
        public uint PatternWord(int output, int index) { return _pat[output].Table[index]; }

        private byte[] BuildStopResponseBody()
        {
            byte[] legacy = EnfTestBytes.Concat(
                EnfTestBytes.U32(440000u), EnfTestBytes.U32(439000u),
                EnfTestBytes.U32(1000u));
            if (!StopHardwareDiagnostics) return legacy;
            return EnfTestBytes.Concat(legacy,
                new byte[] { (byte)'W', (byte)'6', (byte)'4', 1 },
                EnfTestBytes.U64(440000UL), EnfTestBytes.U64(439000UL),
                EnfTestBytes.U64(1000UL), EnfTestBytes.U64(0UL),
                EnfTestBytes.U32(1234u),
                new byte[] { (byte)'H', (byte)'W', (byte)'D', 1 },
                EnfTestBytes.U32(3u), EnfTestBytes.U32(5u), EnfTestBytes.U32(7u),
                EnfTestBytes.U32(0x10u), EnfTestBytes.U32(0x20u), EnfTestBytes.U32(0x30u),
                EnfTestBytes.U32(11u), EnfTestBytes.U32(13u),
                EnfTestBytes.U32(17u), EnfTestBytes.U32(19u),
                EnfTestBytes.U32(5678u));
        }

        private byte[] BuildGetStatusBody()
        {
            byte[] diag = new byte[EnfProtocol.StatusDiagnosticsV1Bytes];
            bool hasTcpBuffer = StreamTransport == EnfProtocol.StreamTransportTcp;
            byte flags = EnfProtocol.StatusDiagClockValid
                | EnfProtocol.StatusDiagSessionValid
                | EnfProtocol.StatusDiagRefusalSeen
                | EnfProtocol.StatusDiagAdcStageValid;
            if (hasTcpBuffer)
                flags |= EnfProtocol.StatusDiagSendBufferSupported
                    | EnfProtocol.StatusDiagSendBufferCurrentValid
                    | EnfProtocol.StatusDiagSendBufferRunHighWaterValid
                    | EnfProtocol.StatusDiagSendBufferWindowHighWaterValid;
            diag[0] = EnfProtocol.StatusDiagnosticsVersion;
            diag[1] = flags;
            diag[2] = StreamTransport;
            Buffer.BlockCopy(EnfTestBytes.U64(5000000UL), 0, diag, 4, 8);
            Buffer.BlockCopy(EnfTestBytes.U64(1000000UL), 0, diag, 12, 8);
            Buffer.BlockCopy(EnfTestBytes.U64(8UL), 0, diag, 20, 8);
            Buffer.BlockCopy(EnfTestBytes.U64(3UL), 0, diag, 28, 8);
            Buffer.BlockCopy(EnfTestBytes.U64(4990000UL), 0, diag, 36, 8);
            Buffer.BlockCopy(EnfTestBytes.U32(1000u), 0, diag, 44, 4);
            Buffer.BlockCopy(EnfTestBytes.U32(2048u), 0, diag, 48, 4);
            Buffer.BlockCopy(EnfTestBytes.U32(1024u), 0, diag, 52, 4);
            Buffer.BlockCopy(EnfTestBytes.U32(hasTcpBuffer ? 8192u : 0u), 0, diag, 56, 4);
            Buffer.BlockCopy(EnfTestBytes.U32(hasTcpBuffer ? 512u : 0u), 0, diag, 60, 4);
            Buffer.BlockCopy(EnfTestBytes.U32(hasTcpBuffer ? 7680u : 0u), 0, diag, 64, 4);
            Buffer.BlockCopy(EnfTestBytes.U32(hasTcpBuffer ? 4096u : 0u), 0, diag, 68, 4);
            return EnfTestBytes.Concat(
                EnfProtocol.TlvU32(EnfProtocol.TagStatProduced, 150000u),
                EnfProtocol.TlvU32(EnfProtocol.TagStatSent, 149900u),
                EnfProtocol.TlvU32(EnfProtocol.TagStatDropped, 100u),
                EnfProtocol.Tlv(EnfProtocol.TagStatMbpsX10, new byte[] { 75 }),
                EnfProtocol.Tlv(EnfProtocol.TagStatusDiagnostics, diag));
        }

        private void EmitDatagram(byte[] dgram, byte transport)
        {
            Action<byte[], byte> sender = DatagramSender;
            if (sender != null) sender(dgram, transport);
            else Source.Raise(dgram);
        }

        private void Respond(byte cmd, byte seq, byte status, byte[] body)
        {
            if ((cmd == EnfProtocol.CmdLogicArm && LogicArmDropAck)
                || (cmd == EnfProtocol.CmdLogicStreamArm && LogicStreamArmDropAck))
                return;
            byte respCmd = (byte)(cmd | 0x80);   // the response mirrors cmd | 0x80
            byte responseTransport = StreamTransport;
            LastResponseTransport = responseTransport;
            EmitDatagram(EnfTestBytes.Concat(EnfProtocol.StreamHeader(0, 0, _dseq++),
                EnfProtocol.CtlResponseChunk(respCmd, seq, status, body)), responseTransport);
            if (cmd == EnfProtocol.CmdSetStreamTransport && status == EnfProtocol.StOk
                && body != null && body.Length >= 3 && body[0] == EnfProtocol.TagStreamTransport)
                StreamTransport = body[2];
            // R62 (S1-16's cache law): a board whose response cache re-emits
            // the stored answer for a repeated (CMD,SEQ). A distinct dseq
            // rides the twin (the sequence ledger would eat a true
            // datagram duplicate whole — GPT-F01).
            if (DoubleRespond)
            {
                EmitDatagram(EnfTestBytes.Concat(EnfProtocol.StreamHeader(0, 0, _dseq++),
                    EnfProtocol.CtlResponseChunk(respCmd, seq, status, body)), StreamTransport);
            }
        }

        /// <summary>Retain a fixture packet even when the first UDP send
        /// is deliberately lost; a replay still carries the original bytes.</summary>
        public void RetainForReplay(byte[] dgram)
        {
            if (!_replayEnabled || dgram == null || dgram.Length < 12 || dgram[5] != 1) return;
            lock (_gate) _replayPackets[EnfProtocol.ReadU32(dgram, 8)] = (byte[])dgram.Clone();
        }

        /// <summary>Test-side: push a data datagram "from the board" on the
        /// fake's currently-selected stream path.</summary>
        public void PushData(byte[] dgram)
        {
            RetainForReplay(dgram);
            LastDataTransport = StreamTransport;
            EmitDatagram(dgram, LastDataTransport);
        }

        /// <summary>Test-side: push a STATS datagram "from the board" with
        /// an explicit dseq — STATS rides the SESSION's dseq series (the
        /// twin's captured STATS golden is sid 3 / dseq 7), so the test must
        /// place it in the sequence deliberately.</summary>
        public void PushStats(uint dseq)
        {
            byte[] dgram = EnfTestBytes.Concat(EnfProtocol.StreamHeader(1, 0, dseq),
                EnfProtocol.Chunk(EnfProtocol.ChStats,
                    EnfTestBytes.Concat(EnfTestBytes.U32(440000), EnfTestBytes.U32(439000), EnfTestBytes.U32(1000), EnfTestBytes.U32(5))));
            RetainForReplay(dgram);
            LastDataTransport = StreamTransport;
            EmitDatagram(dgram, LastDataTransport);
        }

        /// <summary>Test-side: push the FIRMWARE's END_OF_SESSION (GPT-F03:
        /// enf_stream.c writes chunk len 8 — [u32 produced][u32 sent] — the
        /// SID rides the datagram header, never the body).</summary>
        public void PushEos(uint dseq, uint produced, uint sent)
        {
            byte[] dgram = EnfTestBytes.Concat(EnfProtocol.StreamHeader(1, 0, dseq),
                EnfProtocol.Chunk(EnfProtocol.ChEndOfSession,
                    EnfTestBytes.Concat(EnfTestBytes.U32(produced), EnfTestBytes.U32(sent))));
            RetainForReplay(dgram);
            LastDataTransport = StreamTransport;
            EmitDatagram(dgram, LastDataTransport);
        }

        public int CommandCount(byte cmd)
        {
            lock (_gate)
            {
                int n = 0;
                foreach (byte[] frame in _frames)
                {
                    if (frame.Length >= 5 && frame[4] == cmd) n++;
                }
                return n;
            }
        }

        /// <summary>The command bytes in the order they arrived on the
        /// wire — for order-sensitive laws (STOP before SET_NET before
        /// PING).</summary>
        public List<byte> CommandSequence()
        {
            lock (_gate)
            {
                var cmds = new List<byte>();
                foreach (byte[] frame in _frames)
                {
                    if (frame.Length >= 5) cmds.Add(frame[4]);
                }
                return cmds;
            }
        }

        public bool LastPayloadOf(byte cmd, out byte[] payload, out byte seq)
        {
            payload = null;
            seq = 0;
            lock (_gate)
            {
                for (int i = _frames.Count - 1; i >= 0; i--)
                {
                    if (_frames[i].Length >= 5 && _frames[i][4] == cmd)
                    {
                        int len = _frames[i][6] | (_frames[i][7] << 8);
                        payload = new byte[len];
                        Buffer.BlockCopy(_frames[i], 8, payload, 0, len);
                        seq = _frames[i][5];
                        return true;
                    }
                }
            }
            return false;
        }

        public void Dispose() { }
    }

    /// <summary>The test-side stream plane: pushes arrive SYNCHRONOUSLY
    /// on the caller's thread (R58: the old threadpool hop made the Open
    /// handshake nondeterministic under the console harness's load — the
    /// pool's thread injection ran later than the 150 ms command windows
    /// and every response missed its deadline; a test mock must be
    /// deterministic). The off-thread safety the hop once exercised is
    /// the production pump's own shape — a DEDICATED receive thread
    /// (R55) — and the device's cross-thread lock discipline is pinned
    /// by the battery's own races.</summary>
    internal sealed class DirectDatagramSource : IEnfDatagramSource
    {

        public event Action<byte[], int> DatagramReceived;
        public int ReceiveErrors { get { return 0; } }   // the direct source never errors
        public long ForeignDatagrams { get { return 0; } }   // R86: the direct source pins nothing, drops nothing
        public void Start() { }
        public void Stop() { }
        public void Dispose() { }

        public void Raise(byte[] dgram)
        {
            // R58 (the console-debt round): SYNCHRONOUS delivery. The old
            // shape queued a ThreadPool work item — under the console
            // harness's load the pool's thread injection ran later than
            // the device's 150 ms command windows and EVERY Open response
            // missed its deadline (4 received, 0 matched, on his bench).
            // The real pump owns a DEDICATED thread (R55); a test mock
            // must be deterministic. The handler runs inline on the
            // caller's thread — OnDatagram takes _gate/_respGate, never
            // the command lock, so the inline call is lock-order safe.
            Action<byte[], int> handler = DatagramReceived;
            if (handler != null)
            {
                try { handler(dgram, dgram.Length); }
                catch (Exception) { }   // a bad consumer never kills the pump
            }
        }
    }
}
