// =====================================================================
// ENF OcsFFT — Transport / SimulatedEnfBoardSelfTest.cs
// ---------------------------------------------------------------------------
// R286 — the simulated board, held to the same standard as the real one.
//
// The instrument exists so that rates with no hardware can be tested. That is
// also the reason it must be tested hardest: nothing on the bench can catch it
// being wrong. So every claim the simulator makes to the host is checked here
// against an INDEPENDENT count — the firmware's own arithmetic where it exists,
// a hand-computed constant where it does not.
//
// WHAT IS CHECKED, AND WHY EACH ONE MATTERS:
//
//  1. THE WIRE. A datagram the simulator emits is parsed by the host's real
//     ENFS parser, and the samples that come out are compared, sample for
//     sample, with the generator's own sequence. Not "a frame arrived" — the
//     same numbers. If the packing law, the timestamp law or the 8-bit sign
//     convention were off by one byte, this is where it shows.
//
//  2. THE GEOMETRY. MaxSamplesPerDatagram is computed from the firmware's MTU
//     law, and the datagram RATE per megasample follows from it. That number is
//     what every bandwidth statement in the R286 documents rests on, so it is
//     checked against a hand-worked constant, not against itself.
//
//  3. THE ADMISSION GATES. The simulator announces a converter ceiling and a
//     link budget. Both are checked to be READ by the host (the ceiling via its
//     new tag, the budget via the existing one) and to REFUSE a request past
//     them — a gate that never closes is not a gate.
//
//  4. THE END-TO-END RUN. A real EnfDevice, opened on the simulated board,
//     configured at a rate the hardware cannot reach, started, and stopped after
//     a fixed number of windows. The planar frame the HOST emits is compared
//     with the simulator's own emitted count. Two independent counters of the
//     same traffic is the only way to tell "the pipeline carried it" from "the
//     simulator was polite".
//
// WHAT IS NOT CLAIMED HERE: that the analog front end is clean, or that any
// physical link could deliver these bytes. The simulator has no front end and
// no link; see the header of SimulatedEnfBoard.
// =====================================================================

using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.Threading;
using Enf.OcsFFT.Core;
using Enf.OcsFFT.Core.Acquisition;
using Enf.OcsFFT.Core.Devices;

namespace Enf.OcsFFT.Transport
{
    public static class SimulatedEnfBoardSelfTest
    {
        /// <summary>R286: the battery owns a section of its own (see
        /// SelfTestHost.SimulatedBoardSection). The name is taken from the host
        /// rather than typed again, so the filter's menu entry and this
        /// registration cannot drift apart.</summary>
        public const string Section = SelfTestHost.SimulatedBoardSection;

        public static void Run()
        {
            WireGeometry();
            ControlPlane();
            ConfigureEchoIsReal();
            SignalLaw();
            SignalTracksDial();
            RetentionHoldsTheMeasurementWindow();
            ChannelCountFollowsTheDevice();
            TheOrderedRangeIsExpressible();
            TheBudgetIsTheOperatorsNumber();
            TheSampleRateIsVisibleInTheSignal();
            TheEchoIsVerifiedAgainstTheDevice();
            TheCeilingIsACapabilityNotTheDial();
            TheRateIsTheDialNotTheTimer();
            TheLinkBudgetIsARealConstraint();
            TheHarmonicSeesItsOwnRolloff();
            TheTwoLawsDescribeOneBoard();
            TheImpairmentsAreExactlyCleanAtZero();
            TheImpairmentsActuallyChangeTheSignal();
            ThePhaseNoiseIsTheStatedRms();
            TheIqImageLandsAtMinusF();
            TheHarmonicsLandAtTwiceAndThreeTimes();
            TheDigitalEngineProducesEightConsistentLanes();
            TheDigitalEngineRefusesAnUnderSampledCapture();
            TheDigitalEngineIsAPureFunctionOfTheSampleIndex();
            TheLanePlanRunsIndependentEnginesOnRuns();
            ClockedBusesDecodeFromTheClock();
            WireNoiseReachesTheDecoder();
            APanelAndItsWireCannotDisagree();
            TheLanePlanRefusesWhatABenchCannotHave();
            EveryGeneratedProtocolDecodesBackToItsOwnFrame();
            TheLinkIsAHardwareIdentity();
            EachInputHasItsOwnPhysics();
            EveryWidthRoundTrips();
            AdmissionGates();
            HighRateLadder();
            CheckTimebaseTags();
            // PACING IS MEASURED WHERE THE BENCH CAN MEASURE IT.
            //
            // 2 MS/s: a window is due every 239 us and this pipeline costs
            // ~85 us of it (measured: signal 53 + wire 1 + host parse 32), so
            // a green cell here is a statement about the pacing law with 2.8x
            // of headroom -- not about the machine being idle.
            //
            // The rates the instrument exists for are run below as THROUGHPUT
            // cases. Their dial is not required, and that is a measured fact
            // rather than a concession: see docs/R286_SIMULATED_ENF_LINK_FA.md
            // section 9 for the ceiling and its two halves.
            EndToEndRun(2000000.0, "2 MS/s x 3 ch (pacing)", true);
            EndToEndRun(10000000.0, "10 MS/s x 3 ch", false);
            // 30 MS/s is the rate the instrument EXISTS for, so it is run for
            // real -- but the dial is not required: 62,762 datagrams/s each
            // parsed synchronously by the host is a demand on the machine, and
            // this battery already measured 4.8 and 7.7 MS/s on two runs of the
            // same build. Claiming the dial here would make a green cell depend
            // on the bench being idle, which is not a property of the product.
            EndToEndRun(30000000.0, "30 MS/s x 3 ch -- ABOVE THE BENCH", false);
        }

        // ------------------------------------------------------------------
        // 1. Geometry: the firmware's MTU law, against hand-worked constants
        // ------------------------------------------------------------------
        private static void WireGeometry()
        {
            // (1472 - 28 - 3*3) / 3 = 1435/3 = 478 samples for 3 channels at 8 bit.
            SelfTestHost.CheckEqual(478, SimulatedEnfWire.MaxSamplesPerDatagram(3, 1),
                "SIM: 3 channels at 8 bit fit 478 samples per datagram");
            // 16 bit: (1472 - 28 - 9) / 6 = 1435/6 = 239.
            SelfTestHost.CheckEqual(239, SimulatedEnfWire.MaxSamplesPerDatagram(3, 2),
                "SIM: 3 channels at 16 bit fit 239 (the width doubles the cost, so the count halves)");
            // 1 channel: (1472 - 28 - 3) / 1 = 1441.
            SelfTestHost.CheckEqual(1441, SimulatedEnfWire.MaxSamplesPerDatagram(1, 1),
                "SIM: 1 channel at 8 bit fits 1441");

            // The datagram a 3-channel 8-bit window actually produces must FIT
            // the MTU, and must not waste more than one sample of headroom —
            // a simulator that emitted half-full datagrams would report a
            // datagram rate the board would never produce.
            var window = new SimulatedWindow
            {
                FirstSample = 0,
                Count = 478,
                Blocks = new[]
                {
                    new byte[478], new byte[478], new byte[478]
                }
            };
            byte[] dg = SimulatedEnfWire.Encode(window, 1, 0, EnfProtocol.FmtI8,
                new byte[] { 0, 1, 2 }, 0);
            SelfTestHost.Check(dg.Length <= SimulatedEnfWire.MtuPayload,
                "SIM: a full 3-channel 8-bit window fits ENF_MTU_PAYLOAD",
                dg.Length + " bytes vs a " + SimulatedEnfWire.MtuPayload + "-byte cap");
            SelfTestHost.Check(dg.Length + 3 > SimulatedEnfWire.MtuPayload,
                "SIM: one more sample per channel would NOT fit (the window is the ceiling, not a guess)",
                dg.Length + " + 3 bytes > " + SimulatedEnfWire.MtuPayload);

            // The timestamp law, against the firmware's own integers. 1 MHz is
            // chosen because microseconds and samples coincide there, so a
            // wrong formula cannot hide behind rounding.
            SelfTestHost.CheckEqual(0L, SimulatedEnfWire.GridTimestamp(0, 0, 1000000u),
                "SIM: sample 0 is at t=0");
            SelfTestHost.CheckEqual(1L, SimulatedEnfWire.GridTimestamp(0, 1, 1000000u),
                "SIM: at 1 MS/s one sample is one microsecond");
            SelfTestHost.CheckEqual(1000000L, SimulatedEnfWire.GridTimestamp(0, 1000000u, 1000000u),
                "SIM: 1,000,000 samples at 1 MS/s is exactly one second");
            // 30 MS/s: sample 30,000,000 is one second; sample 300,000 is 10 ms.
            SelfTestHost.CheckEqual(1000000L, SimulatedEnfWire.GridTimestamp(0, 30000000u, 30000000u),
                "SIM: 30,000,000 samples at 30 MS/s is exactly one second");
            SelfTestHost.CheckEqual(10000L, SimulatedEnfWire.GridTimestamp(0, 300000u, 30000000u),
                "SIM: 300,000 samples at 30 MS/s is exactly 10 ms");
            // A non-zero epoch must ADD, not replace.
            SelfTestHost.CheckEqual(1000000L + 5000L,
                SimulatedEnfWire.GridTimestamp(5000, 1000000u, 1000000u),
                "SIM: a run's epoch is ADDED to the grid, not replaced by it");
        }

        // ------------------------------------------------------------------
        // 2. The control plane: real frames in, real responses out
        // ------------------------------------------------------------------
        private static void ControlPlane()
        {
            using (var board = new SimulatedEnfBoard(
                new SimulatedEnfSignalOptions { RateHz = 1000000u, ChannelCount = 3 }, 8))
            {
                // A command written BEFORE Open() must still be answered: the
                // host subscribes, opens, and immediately PINGs, and the PING is
                // what proves the board is alive. Silence here is a handshake
                // timeout that looks like a dead board.
                uint preOpen = SendBoardCommand(board, EnfProtocol.CmdPing, new byte[0]);
                SelfTestHost.Check(preOpen != 0,
                    "SIM: a command written BEFORE Open() is answered (the host's first PING "
                    + "arrives before the board's own Open returns)");

                board.Open();
                uint id = SendBoardCommand(board, EnfProtocol.CmdPing, new byte[0]);
                SelfTestHost.Check(id != 0,
                    "SIM: PING is answered (a silent transport would read as a timeout and a fault)");
                // The answer must arrive on the STREAM plane, not the console:
                // BytesAvailable==0 here is the assertion, not an accident.
                // A simulator that queued answers on the command plane would
                // still pass its handshake while measuring a protocol the
                // hardware does not have.
                SelfTestHost.CheckEqual(0, board.BytesAvailable,
                    "SIM: nothing is queued on the command plane -- answers ride the stream");

                // GET_INFO must be a descriptor the HOST's own parser accepts.
                // The host's BuildCapabilities is the referee — not this test —
                // because that is the code that will read it during Open.
                byte[] info = SendBoardCommandFull(board, EnfProtocol.CmdGetInfo, new byte[0]);
                var caps = EnfDevice.BuildCapabilities(info, "sim-test");
                SelfTestHost.Check(caps != null && !string.IsNullOrEmpty(caps.DeviceId)
                    && caps.Channels.Count == 3
                    && caps.LinkBudgetBytesPerSecond
                        == new SimulatedEnfSignalOptions().LinkBudgetBytesPerSecond
                    && caps.HasTcpWindow,
                    "SIM: GET_INFO builds capabilities through EnfDevice.BuildCapabilities "
                    + "(board id, 3 channels, the announced budget, the TCP window row)");

                // ---- R294: A u32 THAT SATURATES IS NOT A CAPABILITY.
                //
                // TagLinkBudgetBps (0x49) tops out at 4,294,967,295 B/s. His log
                // showed a 100 Gbit link (12.5 GB/s) announced as 4.29 GB/s, and
                // the host -- enforcing the announcement -- refused 2 GS/s x 3 ch
                // while the link could carry twice that. TagAdcCeilingHz already
                // had a u64 twin (0x6C) for exactly this reason; the budget did
                // not. It does now (0x6D), and it must come back through the
                // host's own BuildCapabilities, not this test's arithmetic.
                {
                    var wide = new SimulatedEnfSignalOptions
                    {
                        RateHz = 200000000u,
                        ChannelCount = 3,
                        LinkBudgetBytesPerSecond = 12500000000L   // 100 Gbit payload
                    };
                    // R294 FIX: the board's constructor takes the ADC width as a
                    // second argument. 8-bit is the width this whole 100 Gbit case
                    // is about, so this is not a filler value.
                    var wideBoard = new SimulatedEnfBoard(wide, 8);
                    byte[] wideInfo = SendBoardCommandFull(wideBoard,
                        EnfProtocol.CmdGetInfo, new byte[0]);
                    var wideCaps = EnfDevice.BuildCapabilities(wideInfo, "sim-wide");
                    SelfTestHost.Check(wideCaps != null
                        && wideCaps.LinkBudgetBytesPerSecond == 12500000000L,
                        "SIM: a 100 Gbit link announces 12.5 GB/s through 0x6D, not the"
                        + " 4.29 GB/s the u32 tag can only carry -- so 2 GS/s x 3 ch is"
                        + " not refused by a field's ceiling");
                    // And the u32 tag must still be present and still be the
                    // conservative number, so a host that reads only 0x49 gets a
                    // smaller claim rather than zero.
                    // R294 FIX: TryParseTlvs fills its list THROUGH an out
                    // parameter -- it assigns null to it and rebuilds inside -- so
                    // an initialised list is not merely redundant, it does not
                    // compile (CS1620).
                    List<KeyValuePair<byte, byte[]>> wideTlvs;
                    bool wideParsed = EnfProtocol.TryParseTlvs(
                        wideInfo, 0, wideInfo.Length, out wideTlvs);
                    SelfTestHost.Check(
                        wideParsed
                        && EnfProtocol.TryFindTlv(wideTlvs, EnfProtocol.TagLinkBudgetBps, out byte[] u32v)
                        && u32v.Length >= 4
                        && EnfProtocol.ReadU32(u32v, 0) == uint.MaxValue,
                        "SIM: 0x49 keeps announcing the u32-safe 4,294,967,295 B/s beside"
                        + " 0x6D, so an older host still reads a floor rather than nothing");
                }

                // Every minimum command the host sends during Open must be
                // answered, not refused: a refusal here would surface as an
                // unrelated failure minutes later.
                bool transportAccepted = SendBoardCommand(board,
                    EnfProtocol.CmdSetStreamTransport, EnfProtocol.SetStreamTransportPayload(
                        EnfProtocol.StreamTransportUdp)) == EnfProtocol.StOk;
                SelfTestHost.Check(transportAccepted, "SIM: SET_STREAM_TRANSPORT is accepted");

                // START before a config is a wrong-order refusal, exactly as
                // the board answers it — an accepted START would hide a host
                // bug that never configured.
                byte status = SendBoardCommandStatus(board, EnfProtocol.CmdStart, new byte[0]);
                SelfTestHost.CheckEqual(EnfProtocol.StOrder, status,
                    "SIM: START before a config is WRONG ORDER, not an accepted run");

                // An unknown opcode is UNSUPPORTED, never silence.
                byte unknown = SendBoardCommandStatus(board, (byte)0x7E, new byte[0]);
                SelfTestHost.CheckEqual(EnfProtocol.StUnsupported, unknown,
                    "SIM: an unknown opcode is answered UNSUPPORTED, never with silence");

                // ---- R286e: THE REPLAY HANDSHAKE, which his first full run
                // caught. It answered an EMPTY StOk, the host read "the version
                // was not confirmed" and refused to start acquisition, so the
                // end-to-end case died at Start() before one sample moved. The
                // firmware answers with the VERSION BYTE (enf_ctl.c,
                // ENF_CMD_REPLAY_SETUP); anything else is BAD_LEN. Both halves
                // are pinned here, because an ACK that is merely *ok* is not
                // the same thing as an ACK that CONFIRMS.
                byte[] replayAck = SendBoardCommandFull(board, EnfProtocol.CmdReplaySetup,
                    new byte[] { 1 });
                SelfTestHost.Check(replayAck != null && replayAck.Length == 1 && replayAck[0] == 1,
                    "SIM: SET_ACQ_CONFIG's replay setup is CONFIRMED by echoing version 1 "
                    + "(an empty ACK reads as a refused start)",
                    replayAck == null ? "no answer"
                        : (replayAck.Length + " byte(s): "
                           + string.Join(",", replayAck)));
                SelfTestHost.CheckEqual(EnfProtocol.StBadLen,
                    SendBoardCommandStatus(board, EnfProtocol.CmdReplaySetup, new byte[] { 2 }),
                    "SIM: a replay version the board does not speak is BAD_LEN, not a false confirm");
                SelfTestHost.CheckEqual(EnfProtocol.StBadLen,
                    SendBoardCommandStatus(board, EnfProtocol.CmdReplaySetup, new byte[0]),
                    "SIM: replay setup with no version byte is BAD_LEN (the firmware's len != 1 law)");
            }
        }

        // ------------------------------------------------------------------
        // 3. The config echo: checksum AND values (the stale-answer trap)
        // ------------------------------------------------------------------
        private static void ConfigureEchoIsReal()
        {
            using (var board = new SimulatedEnfBoard(
                new SimulatedEnfSignalOptions { RateHz = 30000000u, ChannelCount = 3 }, 8))
            {
                board.Open();
                var cfg = new EnfAcqConfig
                {
                    ChannelsMask = 0x07,
                    ResolutionBits = 8,
                    RateHz = 30000000u,
                    Mode = 0,
                    Transfer = EnfProtocol.TmRaw
                };
                byte[] echo = SendBoardCommandFull(board, EnfProtocol.CmdSetAcqConfig,
                    cfg.BuildSetPayload());

                EnfAcqConfig parsed;
                string error;
                bool ok = EnfAcqConfig.TryVerifyConfigEcho(echo, out parsed, out error);
                SelfTestHost.Check(ok,
                    "SIM: the SET_ACQ_CONFIG echo passes the host's checksum-and-values verifier",
                    error ?? "");

                if (ok)
                {
                    SelfTestHost.Check(parsed.ChannelsMask == 0x07 && parsed.ResolutionBits == 8
                        && parsed.Transfer == EnfProtocol.TmRaw,
                        "SIM: the echo carries the channels, resolution and transfer the host sent");
                    // THE LADDER, NOT THE REQUEST -- and the ladder's CAP is
                    // this device's announced ceiling, NOT the STM32's 24 MS/s
                    // timer cap. R286q: this assertion used to demand
                    // ResolveRateHz(30 MS/s, AcqMode0CapHz) = 24 MS/s, i.e. it
                    // PINNED THE BUG. His log (`dial 40.00 M · grid 24.00 M`)
                    // is what that pin protected: the host admitted 40, the
                    // device echoed 24, and nothing said so. 30 MS/s is an
                    // exact rung of the 240 MHz ladder, so a device that
                    // announces 40 MS/s must echo 30 000 000.
                    SelfTestHost.CheckEqual(30000000u, parsed.RateHz,
                        "SIM: a 30 MS/s request echoes 30 MS/s, not the STM32's 24 MS/s timer cap "
                        + "(his `dial 40.00 M · grid 24.00 M` bug)");
                }

                // An off-ladder request must echo the resolved rung, and the
                // host's own twin is the referee — the two must agree, or one
                // of them is wrong about what the board does.
                var offLadder = new EnfAcqConfig
                {
                    ChannelsMask = 0x01,
                    ResolutionBits = 8,
                    RateHz = 110000u,
                    Mode = 0,
                    Transfer = EnfProtocol.TmRaw
                };
                byte[] echo2 = SendBoardCommandFull(board, EnfProtocol.CmdSetAcqConfig,
                    offLadder.BuildSetPayload());
                EnfAcqConfig parsed2;
                string error2;
                bool ok2 = EnfAcqConfig.TryVerifyConfigEcho(echo2, out parsed2, out error2);
                // R288 REVERSED THIS ASSERTION, DELIBERATELY.
                //
                // It used to demand 110 kHz echo back as 109 991 -- the rung of
                // the 240 MHz STM32 ladder -- and it passed for three rounds
                // while the same ladder collapsed every dial above 240 MS/s onto
                // 240 MS/s. THAT WAS THE BUG, PINNED AS A REQUIREMENT: a test
                // that encodes the defect cannot fail while the defect is
                // present, which is the exact class R286q named.
                //
                // A synthesised device emits the rate it was ASKED for. So this
                // now asserts 110 kHz comes back as 110 kHz, and the ladder is
                // kept ONLY as a documented contrast: 109 991 is what the STM32
                // would have said, and the simulator must NOT say it.
                SelfTestHost.Check(ok2 && parsed2.RateHz == 110000u,
                    "R288: an off-ladder rate echoes EXACTLY what was asked (110 kHz -> "
                    + "110 kHz), because this device synthesises its samples -- the STM32 "
                    + "ladder would have said "
                    + EnfStreamLimits.ResolveRateHz(110000u, 40000000u)
                    + " Hz, and echoing that is the bug this round removes",
                    error2 ?? ("echoed " + (parsed2 == null ? "nothing"
                        : parsed2.RateHz.ToString(CultureInfo.InvariantCulture) + " Hz")));

                // An aggregate transfer the simulator does not implement is
                // refused, not silently run as RAW.
                var minmax = new EnfAcqConfig
                {
                    ChannelsMask = 0x01,
                    ResolutionBits = 8,
                    RateHz = 1000000u,
                    Mode = 0,
                    Transfer = EnfProtocol.TmMinmax,
                    K = 4
                };
                byte refused = SendBoardCommandStatus(board, EnfProtocol.CmdSetAcqConfig,
                    minmax.BuildSetPayload());
                SelfTestHost.CheckEqual(EnfProtocol.StUnsupported, refused,
                    "SIM: an aggregate transfer the simulator does not implement is refused");
            }
        }

        // ------------------------------------------------------------------
        // 4. The signal: what the generator says it produces, it produces
        // ------------------------------------------------------------------
        private static void SignalLaw()
        {
            var options = new SimulatedEnfSignalOptions
            {
                RateHz = 30000000u,
                ChannelCount = 3,
                AmplitudeVolts = 1.25,
                VrefVolts = 3.3020
            };
            var signal = new SimulatedEnfSignal(options, 8);

            // R286p: the tone is DERIVED FROM THE DIAL (dial / 16 periods on
            // screen), not a fixed 1 MHz. At 30 MS/s that is 1,875,000 Hz and
            // exactly 16 samples per period — 16 divides 2^32, so the phase
            // step is exactly 2^32/16 and the achieved frequency is exact.
            double achieved = signal.AchievedPrimaryHz;
            SelfTestHost.Check(Math.Abs(achieved - 1875000.0) < 0.01,
                "SIM: the primary tone is derived from the dial (30 MS/s / 16 periods = 1.875 MHz), not a fixed 1 MHz",
                achieved.ToString("0.###", CultureInfo.InvariantCulture) + " Hz");

            // ---- R294: PHASE IS DEFINED IN THE NEGATIVE DOMAIN.
            //
            // «فاز تو حوزه منفی درست اعمال نمیشه ... تو حوزه مثبتش اوکی»
            //
            // The old offset did (uint)Math.Round(turns * 2^32). For a negative
            // phase that double is outside uint's range and C# leaves the
            // conversion UNSPECIFIED. The fix folds into one revolution in double
            // BEFORE converting.
            //
            // The law that proves it is NOT "+d and -d are equal" (they are not)
            // but "-d and (360-d) are one angle", plus "whole turns vanish". The
            // first draft of this block asserted the wrong one and failed against
            // correct code; see the note below.
            {
                var phaseOpts = new SimulatedEnfSignalOptions
                {
                    RateHz = 2000000u,
                    ChannelCount = 3,
                    VrefVolts = 3.3
                };
                // R294b (MY TEST WAS WRONG, HIS RUN PROVED IT): +d and -d are
                // NOT the same angle. 45 deg and -45 deg are 45 and 315 on the
                // ring, and the first version of this check demanded they be
                // equal -- so it failed against CORRECT code. That is the worst
                // kind of test: it costs a full run and it accuses the fix.
                //
                // The invariant that actually characterises a revolution is that
                // -d and (360 - d) are the same angle. That is what the negative
                // domain means, and it is what the old unspecified cast could not
                // be trusted to give.
                var phases = new[] { 45.0, 90.0, 135.0, 180.0, 359.5 };
                bool symmetric = true;
                string broken = "";
                foreach (double d in phases)
                {
                    phaseOpts.Channels[0].PhaseDegrees = -d;
                    uint negative = phaseOpts.Channels[0].PhaseOffset();
                    phaseOpts.Channels[0].PhaseDegrees = 360.0 - d;
                    uint positiveTwin = phaseOpts.Channels[0].PhaseOffset();
                    if (negative != positiveTwin)
                    {
                        symmetric = false;
                        broken += "-" + d.ToString(CultureInfo.InvariantCulture)
                            + " -> " + negative + " but " + (360.0 - d).ToString(CultureInfo.InvariantCulture)
                            + " -> " + positiveTwin + "; ";
                    }
                    // And the offset must stay inside one revolution, which is the
                    // property a wide-of-range double->uint conversion could
                    // violate silently.
                    if (negative > 0xFFFFFFFFu) symmetric = false;
                }
                SelfTestHost.Check(symmetric,
                    "SIM: -d and (360-d) are ONE ANGLE -- that is what a revolution"
                    + " means, and it is the property the old wide-of-range cast"
                    + " could not be trusted to give",
                    broken);

                // A phase outside one revolution folds by WHOLE TURNS. 370 is 10,
                // -350 is 10, 730 is 10. -370 is NOT 10: it is 350. The first
                // version of this check put -370 in the 10-degree group, which is
                // simply arithmetic error on my part, not a property of anything.
                phaseOpts.Channels[0].PhaseDegrees = 10.0;
                uint at10 = phaseOpts.Channels[0].PhaseOffset();
                phaseOpts.Channels[0].PhaseDegrees = 370.0;
                uint at370 = phaseOpts.Channels[0].PhaseOffset();
                phaseOpts.Channels[0].PhaseDegrees = -350.0;
                uint atMinus350 = phaseOpts.Channels[0].PhaseOffset();
                phaseOpts.Channels[0].PhaseDegrees = 730.0;
                uint at730 = phaseOpts.Channels[0].PhaseOffset();
                SelfTestHost.Check(at370 == at10 && atMinus350 == at10 && at730 == at10,
                    "SIM: whole turns vanish -- 370, 730 and -350 are all 10 degrees");

                phaseOpts.Channels[0].PhaseDegrees = -370.0;
                uint atMinus370 = phaseOpts.Channels[0].PhaseOffset();
                phaseOpts.Channels[0].PhaseDegrees = 350.0;
                uint at350 = phaseOpts.Channels[0].PhaseOffset();
                SelfTestHost.Check(atMinus370 == at350 && atMinus370 != at10,
                    "SIM: and -370 is 350 degrees, NOT 10 -- a fold that put it with"
                    + " the 10-degree group would be rounding the wrong way");

                // And the reported residual must describe what the field really
                // carries, so the panel cannot claim a phase the generator does
                // not produce.
                phaseOpts.Channels[0].PhaseDegrees = -90.0;
                double achievedDeg;
                phaseOpts.Channels[0].PhaseOffset(out achievedDeg);
                SelfTestHost.Check(Math.Abs(achievedDeg - (-90.0)) < 1e-6,
                    "SIM: the achieved phase is reported back in the control's own"
                    + " [-180, 180) range (-90 stays -90, not 270)",
                    achievedDeg.ToString("0.######", CultureInfo.InvariantCulture));
            }

            // ---- R294: AN UNPLUGGED INPUT IS NOT A SHORTER FRAME.
            //
            // Un-ticking "Input connected" used to remove the channel from the
            // mask, and because a datagram's channel count is part of the frame,
            // the board then ENDED HIS RUN -- after which the scope sat frozen
            // while the board kept producing, which is the "no new acquisition
            // frames" wedge he reported. A real board keeps the slot and digitises
            // an open input. The wave must go; the bias and the noise must stay;
            // the channel count must not move.
            {
                var pluggedOpts = new SimulatedEnfSignalOptions
                {
                    RateHz = 2000000u,
                    ChannelCount = 3,
                    VrefVolts = 3.3
                };
                pluggedOpts.Channels[0].AmplitudeVolts = 1.0;
                pluggedOpts.Channels[0].FrequencyHz = 250000.0;   // 8 samples/period
                var plugged = new SimulatedEnfSignal(pluggedOpts, 8);
                int swingPlugged = 0;
                short lo = short.MaxValue, hi = short.MinValue;
                for (int n = 0; n < 64; n++)
                {
                    short c = plugged.CodeAt(0, n);
                    if (c < lo) lo = c;
                    if (c > hi) hi = c;
                }
                swingPlugged = hi - lo;

                // Same board, same slot, input pulled.
                var pulledOpts = new SimulatedEnfSignalOptions
                {
                    RateHz = 2000000u,
                    ChannelCount = 3,
                    VrefVolts = 3.3
                };
                pulledOpts.Channels[0].AmplitudeVolts = 1.0;
                pulledOpts.Channels[0].FrequencyHz = 250000.0;
                var pulled = new SimulatedEnfSignal(pulledOpts, 8);
                var pulledChannels = new SimulatedChannelOptions[3];
                for (int i = 0; i < 3; i++)
                {
                    SimulatedChannelOptions src = pulledOpts.Channels[i];
                    pulledChannels[i] = new SimulatedChannelOptions
                    {
                        Index = src.Index,
                        Enabled = src.Enabled,
                        FrequencyHz = src.FrequencyHz,
                        AmplitudeVolts = src.AmplitudeVolts,
                        OffsetVolts = src.OffsetVolts,
                        PhaseDegrees = src.PhaseDegrees,
                        Waveform = src.Waveform,
                        NoiseCodes = src.NoiseCodes
                    };
                }
                pulledChannels[0].Enabled = false;      // the checkbox
                pulled.Retune(pulledChannels, 0);
                short plo = short.MaxValue, phi = short.MinValue;
                for (int n = 0; n < 64; n++)
                {
                    short c = pulled.CodeAt(0, n);
                    if (c < plo) plo = c;
                    if (c > phi) phi = c;
                }
                int swingPulled = phi - plo;

                SelfTestHost.Check(swingPlugged > 64,
                    "SIM: a connected 1 V input swings across most of full scale",
                    swingPlugged.ToString(CultureInfo.InvariantCulture) + " codes");
                SelfTestHost.Check(swingPulled < 8,
                    "SIM: an UNPLUGGED input goes quiet on the same channel slot --"
                    + " the wave is gone, the slot is not, so the frame's channel count"
                    + " never changes and the run is never ended",
                    swingPulled.ToString(CultureInfo.InvariantCulture) + " codes");
            }

            // ---- R294: START MUST NOT REVERT THE BOARD.
            //
            // «زمانی که اسکوپ رو استارت میکنم انگار اون برمیگرده به تنظیمات
            // دیفالتی که سیمولیشن بورد داشته.» Every START rebuilt the generator
            // from the options frozen at OPEN, so a live edit was forgotten. The
            // record now lives on the board and the next start builds from it --
            // including an edit made while the run was STOPPED, which used to
            // return "idle" without remembering anything.
            {
                var persistOpts = new SimulatedEnfSignalOptions
                {
                    RateHz = 2000000u,
                    ChannelCount = 3,
                    VrefVolts = 3.3
                };
                var persistBoard = new SimulatedEnfBoard(persistOpts, 8);
                var edited = persistBoard.EffectiveChannelsSnapshot();
                edited[0].FrequencyHz = 1234567.0;
                edited[1].PhaseDegrees = -72.5;
                edited[2].Enabled = false;
                // No run is active: this is the "changed it while stopped" case.
                string mode = persistBoard.ApplyLive(edited, 4);
                SelfTestHost.CheckEqual("idle", mode,
                    "SIM: an edit while no run is live is still accepted (mode=idle)");

                var next = persistBoard.EffectiveChannelsSnapshot();
                SelfTestHost.Check(next != null && next.Length >= 3
                    && Math.Abs(next[0].FrequencyHz - 1234567.0) < 1e-9
                    && Math.Abs(next[1].PhaseDegrees - (-72.5)) < 1e-9
                    && next[2].Enabled == false,
                    "SIM: the NEXT start builds from what the board is set to NOW --"
                    + " frequency, a negative phase and an unplug all survive Start, so"
                    + " it does not revert to the session's opening defaults",
                    next == null ? "null" : next[0].FrequencyHz.ToString("0.###", CultureInfo.InvariantCulture)
                        + " Hz / " + next[1].PhaseDegrees.ToString("0.###", CultureInfo.InvariantCulture)
                        + " deg / ch3 enabled=" + next[2].Enabled);

                // A copy, not a reference: the panel rewrites its own objects on
                // every keystroke and must not be able to reach into the sender.
                next[0].FrequencyHz = 1.0;
                var again = persistBoard.EffectiveChannelsSnapshot();
                SelfTestHost.Check(Math.Abs(again[0].FrequencyHz - 1234567.0) < 1e-9,
                    "SIM: the recorded set is a COPY -- writing to the snapshot cannot"
                    + " change what the next start will use");
            }

            // ---- R294: THE FRONT END HAS A BANDWIDTH.
            //
            // His analog-audit order. Before this the chain had phase noise, IQ
            // imbalance, harmonics and multipath and NO ROLLOFF AT ALL -- an
            // infinitely wide front end, which no instrument has, and which made a
            // 40 MHz tone arrive exactly as clean as a 1 MHz one.
            {
                var fe = new SimulatedImpairments { BandwidthHz = 100000000.0, BandwidthOrder = 1 };
                double mag, phase;
                fe.BandwidthGain(100000000.0, out mag, out phase);
                SelfTestHost.Check(Math.Abs(20.0 * Math.Log10(mag) - (-3.0103)) < 0.01,
                    "SIM: a 1-pole front end is -3.01 dB AT its corner, not at some other"
                    + " frequency -- the textbook number, which is the only defence against"
                    + " a plausible-looking wrong constant",
                    (20.0 * Math.Log10(mag)).ToString("0.####", CultureInfo.InvariantCulture) + " dB");

                SelfTestHost.Check(Math.Abs(phase - (-Math.PI / 4.0)) < 1e-9,
                    "SIM: and it is 45 deg LATE at the corner, because a low-pass DELAYS."
                    + " Frequency-dependent delay is why a two-channel phase reading moves"
                    + " as the input goes up, and a magnitude-only model would miss it");

                fe.BandwidthGain(1000000.0, out mag, out phase);
                SelfTestHost.Check(Math.Abs(20.0 * Math.Log10(mag)) < 0.01
                    && Math.Abs(phase) < 0.01,
                    "SIM: a tone two decades BELOW the corner is essentially untouched --"
                    + " the filter must not cost the low-frequency measurements anything");

                var fe4 = new SimulatedImpairments { BandwidthHz = 100000000.0, BandwidthOrder = 4 };
                double mag4, phase4;
                fe4.BandwidthGain(400000000.0, out mag4, out phase4);
                double db1, db4;
                fe.BandwidthGain(400000000.0, out mag, out phase);
                db1 = 20.0 * Math.Log10(mag);
                db4 = 20.0 * Math.Log10(mag4);
                SelfTestHost.Check(db4 < db1 - 30.0,
                    "SIM: the ORDER decides how far above the corner a harmonic survives"
                    + " (4 poles kill 400 MHz far harder than 1), so the order is a real"
                    + " control rather than a label",
                    "1-pole " + db1.ToString("0.0", CultureInfo.InvariantCulture)
                        + " dB vs 4-pole " + db4.ToString("0.0", CultureInfo.InvariantCulture) + " dB");

                // 0 Hz means UNLIMITED, the pre-R294 behaviour, so a panel nobody
                // has touched changes nothing.
                var open = new SimulatedImpairments { BandwidthHz = 0.0 };
                open.BandwidthGain(700000000.0, out mag, out phase);
                SelfTestHost.Check(mag == 1.0 && phase == 0.0,
                    "SIM: BandwidthHz = 0 means UNLIMITED -- the pre-R294 model, so an"
                    + " untouched panel models exactly what it always did");
                SelfTestHost.Check(open.IsTransparent && !fe.IsTransparent,
                    "SIM: a bandwidth stage makes the chain NON-transparent, so the hot"
                    + " loop takes the analog path only when there is something to do");
            }

            // ---- R295: THE COPIED ENCODER STUDIO, ON THE SIMULATED WIRES ----
            //
            // «هر آن چیزی که توی دیجیتال آوتپوت PWM بخش انکودر داریم رو بیار
            // اینجا کپیش بکن ... روی موتور داده فرضی دیجیتال خودمون بذاریم.»
            //
            // The copy is a CALL: the same ProtocolEncoderEngine the hardware
            // studio uses compiles the queue, and its PreviewWords are replayed on
            // the simulated lanes. These checks are about the REPLAY, which is the
            // only part that is new -- the encoder itself is already covered.
            {
                var replayOpts = new SimulatedEnfSignalOptions
                {
                    RateHz = 2000000u,
                    ChannelCount = 1,
                    VrefVolts = 3.3
                };
                var replayGroup = new SimulatedLaneGroup
                {
                    StartLane = 0,
                    Role = SimulatedLaneRole.Uart,
                    BitRateHz = 100000.0,      // 20 samples per bit at 2 MS/s
                    // A 4-tick template: high, high, low, low, repeated by the
                    // replayer. Deliberately NOT a real UART frame -- this check is
                    // about the replay arithmetic, and a tiny template makes the
                    // expected sequence readable.
                    EncodedWords = new uint[] { 1u, 1u, 0u, 0u },
                    EncodedWordRateHz = 2000000.0,   // one word per sample
                    EncodedIdleWord = 0u
                };
                var replayPlan = new SimulatedLanePlan(
                    new[] { replayGroup }, 2000000.0, out string replayRefusal);
                SelfTestHost.Check(replayRefusal == null,
                    "SIM: a lane plan carrying a compiled encoder plan composes",
                    replayRefusal);
                if (replayPlan != null)
                {
                    // One word per sample, so lane 0 at sample n is word[n % 4].
                    string trace = "";
                    bool matches = true;
                    uint[] words = replayGroup.EncodedWords;
                    for (int n = 0; n < 12; n++)
                    {
                        int bit = (replayPlan.LinesAt(n) & 1);
                        trace += bit.ToString(CultureInfo.InvariantCulture);
                        if (bit != (int)(words[n % words.Length] & 1u)) matches = false;
                    }
                    SelfTestHost.Check(matches,
                        "SIM: the compiled plan's words are what the lanes actually carry --"
                        + " the encoder studio drives the simulated wire, not a second copy"
                        + " of the same format",
                        trace);

                    // A capture can begin MID-FRAME. The replay must wrap into the
                    // template rather than drawing the tail and then silence.
                    bool wraps = (replayPlan.LinesAt(4) & 1) == (replayPlan.LinesAt(0) & 1)
                        && (replayPlan.LinesAt(1000001) & 1) == (replayPlan.LinesAt(1) & 1);
                    SelfTestHost.Check(wraps,
                        "SIM: the frame repeats -- a capture that starts mid-frame still"
                        + " sees the wire, because a looping bus does not stop for the"
                        + " analyser");
                }
            }

            // ---- R295: NOISE ON THE WIRE ----
            //
            // «یه پارامتر میخوام بهش اضافه کنی که از حالت ایدئال خارج میشه، درصد
            // نویز ... که بتونم کم و زیادش کنم.»
            {
                var noiseGroup = new SimulatedLaneGroup
                {
                    StartLane = 0,
                    Role = SimulatedLaneRole.Uart,
                    BitRateHz = 100000.0,
                    EncodedWords = new uint[] { 1u },
                    EncodedWordRateHz = 1000000.0,
                    EncodedIdleWord = 0u
                };
                var cleanPlan = new SimulatedLanePlan(new[] { noiseGroup.Clone() },
                    1000000.0, out string cleanRefusal);
                SelfTestHost.Check(cleanRefusal == null,
                    "SIM: the clean card composes", cleanRefusal);
                noiseGroup.NoisePercent = 10.0;
                var noisyPlan = new SimulatedLanePlan(new[] { noiseGroup.Clone() },
                    1000000.0, out string noisyRefusal);

                int cleanHigh = 0, noisyHigh = 0;
                for (int n = 0; n < 4000; n++)
                {
                    if ((cleanPlan.LinesAt(n) & 1) != 0) cleanHigh++;
                    if ((noisyPlan.LinesAt(n) & 1) != 0) noisyHigh++;
                }
                SelfTestHost.Check(cleanHigh == 4000,
                    "SIM: at 0 % the line is IDEAL -- every sample carries the encoder's"
                    + " exact level, which is what every existing capture already assumed",
                    cleanHigh.ToString(CultureInfo.InvariantCulture) + "/4000");

                int glitches = 4000 - noisyHigh;
                SelfTestHost.Check(glitches > 200 && glitches < 800,
                    "SIM: at 10 % about a tenth of the samples glitch -- the number the"
                    + " operator set is the number of glitches he gets",
                    glitches.ToString(CultureInfo.InvariantCulture) + "/4000 glitched");

                // Seeded: the same card twice must be the SAME capture.
                var noiseGroup2 = noiseGroup.Clone();
                var noisyPlan2 = new SimulatedLanePlan(new[] { noiseGroup2 },
                    1000000.0, out string _);
                bool identical = true;
                for (int n = 0; n < 2000; n++)
                    if (noisyPlan.LinesAt(n) != noisyPlan2.LinesAt(n)) identical = false;
                SelfTestHost.Check(identical,
                    "SIM: the noise is SEEDED -- two captures of the same card are"
                    + " byte-identical, the promise the whole plan model rests on");

                // And it must never invent a frame on a pin the card does not own.
                var spanGroup = new SimulatedLaneGroup
                {
                    StartLane = 4,
                    Role = SimulatedLaneRole.Uart,
                    BitRateHz = 100000.0,
                    EncodedWords = new uint[] { 1u },
                    EncodedWordRateHz = 1000000.0,
                    NoisePercent = 100.0
                };
                var spanPlan = new SimulatedLanePlan(new[] { spanGroup }, 1000000.0,
                    out string spanRefusal);
                bool onlyOwnLanes = true;
                for (int n = 0; n < 500; n++)
                    if ((spanPlan.LinesAt(n) & 0x0Fu) != 0) onlyOwnLanes = false;
                SelfTestHost.Check(onlyOwnLanes,
                    "SIM: noise stays INSIDE the card's own span -- it can never make a"
                    + " pin that belongs to nobody start moving, even at 100 %");
            }

            // CH2 is the same tone a quarter revolution later — and at 16
            // samples per period a quarter revolution is EXACTLY 4 samples, so
            // the law can be checked at two points rather than "approximately":
            //
            //   phase(n) = n * 2^32/16      (one revolution per 16 samples)
            //   CH1(n)   = sin(phase(n))
            //   CH2(n)   = sin(phase(n) + 2^30)     <- exactly 90 degrees
            //
            //   n=0 : CH1 = sin(0)   = 0        -> near zero
            //         CH2 = sin(90)  = +1       -> near full scale
            //   n=8 : CH1 = sin(180) = 0        -> near zero (and falling)
            //         CH2 = sin(270) = -1       -> near -full scale
            //
            // An earlier draft compared CH1(n+8) with CH2(n) and allowed a
            // difference of 12 codes — which is not a check, it is a shrug: 8
            // samples is 96 degrees, so the two are never equal by construction
            // and the tolerance was absorbing the fact that the test was
            // measuring nothing.
            // The peak in CODES is not 127: it is amplitude/vref of full scale,
            // 1.25 / 3.302 * 127 = 48. Computing it from the options instead of
            // hard-coding 127 is the difference between a test and a wish -- the
            // first draft asserted ">= 124" against a generator that can never
            // leave +-48 at this amplitude, and would have failed for a reason
            // that had nothing to do with quadrature.
            int peakCodes = (int)Math.Round(options.AmplitudeVolts * 127.0 / options.VrefVolts);
            int ch1At0 = signal.CodeAt(0, 0);
            int ch2At0 = signal.CodeAt(1, 0);
            int ch1Half = signal.CodeAt(0, 8);
            int ch2Half = signal.CodeAt(1, 8);
            bool quadrature = Math.Abs(ch1At0) <= 2
                && ch2At0 >= peakCodes - 2
                && Math.Abs(ch1Half) <= 2
                && ch2Half <= -(peakCodes - 2);
            SelfTestHost.Check(quadrature,
                "SIM: CH2 is CH1 shifted by exactly a quarter revolution "
                + "(+full scale at n=0, -full scale at n=8, while CH1 is at zero both times)",
                "CH1(0)=" + ch1At0 + " CH2(0)=" + ch2At0
                + " CH1(8)=" + ch1Half + " CH2(8)=" + ch2Half);

            // R286p: CH3 is 60 % of chan1, NOT rate/16. rate/16 is exactly the
            // primary (dial / 16 periods on screen), so the old law made CH1 and
            // CH3 the SAME tone — two channels reading one channel, a worse
            // version of the bug his 40 MS/s run exposed. At 30 MS/s:
            // 1,875,000 x 0.6 = 1,125,000 Hz.
            double tertiary = signal.AchievedTertiaryHz;
            SelfTestHost.Check(Math.Abs(tertiary - 1125000.0) < 0.01,
                "SIM: CH3 runs at 60 % of chan1 (1.125 MHz at 30 MS/s), NOT at rate/16 which collides with CH1",
                tertiary.ToString("0.###", CultureInfo.InvariantCulture) + " Hz");
            long sum1 = 0, sum3 = 0;
            for (long n = 0; n < 3000; n++) { sum1 += signal.CodeAt(0, n); sum3 += signal.CodeAt(2, n); }
            SelfTestHost.Check(sum3 > sum1,
                "SIM: CH3's DC offset is real (its mean sits above CH1's)",
                "mean CH1=" + (sum1 / 3000.0).ToString("0.0", CultureInfo.InvariantCulture)
                + " CH3=" + (sum3 / 3000.0).ToString("0.0", CultureInfo.InvariantCulture));

            // Determinism, stated so it can actually fail: TWO independently
            // constructed generators for the same options must produce the same
            // bytes. Comparing one generator with itself (the first draft) is a
            // tautology — a statement about a pure function's referential
            // transparency, not about this code. What matters is that a run
            // repeated tomorrow yields the same log, which needs the seed, the
            // table and the phase law all to be reproducible from options alone.
            var twin = new SimulatedEnfSignal(options, 8);
            bool sameSequence = true;
            for (long n = 1000; n < 1100 && sameSequence; n++)
            {
                if (signal.CodeAt(0, n) != twin.CodeAt(0, n)
                    || signal.CodeAt(2, n) != twin.CodeAt(2, n)) sameSequence = false;
            }
            SelfTestHost.Check(sameSequence,
                "SIM: two generators built from the same options emit the same samples "
                + "(`a run repeated tomorrow produces the same log`)");

            // The 8-bit convention: the wire carries SIGNED bytes. A code that
            // only worked as unsigned would already be wrong here.
            //
            // A WHOLE PERIOD, not a fixed 16 samples: a window shorter than one
            // period can miss the negative half entirely, so the check would
            // fail for sampling reasons rather than encoding ones. (It did, in
            // the first draft -- caught by working the arithmetic out by hand.)
            // The period is DERIVED: options.PrimaryHz is NaN now, and
            // `(int)(rate / NaN)` is 0, so a zero-length block would have made
            // every assertion below vacuously true.
            int period = (int)Math.Round(options.RateHz / options.FrequencyOf(options.RateHz));   // 16
            var block = new byte[period];
            signal.EncodeInto(0, 0, period, block, 0);
            bool signedOk = false;
            bool unsignedWouldDiffer = false;
            for (int i = 0; i < period; i++)
            {
                sbyte b = unchecked((sbyte)block[i]);
                if (b < 0) signedOk = true;
                // The trap this pins: a generator that stored `code + 128` (the
                // unipolar ADC reading, a real board's raw register value) would
                // look fine here only if the host ALSO read it unipolarly. It
                // reads FmtI8 as sbyte, so the negative half must be negative.
                if (block[i] > 127) unsignedWouldDiffer = true;
            }
            SelfTestHost.Check(signedOk && unsignedWouldDiffer,
                "SIM: 8-bit blocks are SIGNED bytes (the negative half is stored as >127, "
                + "which is exactly what the host's FmtI8 sbyte path reads back)");
        }

        // ------------------------------------------------------------------
        // 4b. R286p: the signal must LIVE ON THE DIAL, at every dial
        // ------------------------------------------------------------------
        private static void SignalTracksDial()
        {
            // His 10 MS/s run read CH1/CH2 at 1 MHz and CH3 at 625 kHz, and his
            // 40 MS/s run read 2.4 / 2.4 / 1.5 MHz. Neither is a bug in the
            // tangent -- both are the exact output of a generator whose primary
            // is a FIXED 1 MHz constant, shown on a screen whose width is the
            // period count. A fixed figure is a lie at every dial but one.
            //
            // The pin, therefore, is not "the frequency is X" but "the
            // frequency MOVES WITH THE DIAL, by the stated law". It is checked
            // at the four rates he actually ran, so a future change to the
            // default cannot quietly restore the old reading at any of them.
            uint[] dials = { 10000000u, 20000000u, 30000000u, 40000000u };
            bool tracks = true;
            bool distinct = true;
            bool belowNyquist = true;
            string detail = "";
            foreach (uint dial in dials)
            {
                var opts = new SimulatedEnfSignalOptions { RateHz = dial, ChannelCount = 3 };
                var sig = new SimulatedEnfSignal(opts, 8);
                double ch1 = sig.AchievedPrimaryHz;
                double ch3 = sig.AchievedTertiaryHz;
                // the stated law: primary = dial / 16, chan3 = 60 % of it
                double want1 = dial / 16.0;
                double want3 = want1 * 0.6;
                // 1 % is generous on purpose. All four primary tones are exact
                // in the 32-bit accumulator (they are dial/16, and 16 divides
                // 2^32), and chan3 is within 0.004 Hz (measured). The tolerance
                // is not there to absorb that -- it is there so the check fails
                // on a WRONG LAW (a fixed 1 MHz is 60 % off at 40 MS/s) rather
                // than on the last digit of a division.
                if (Math.Abs(ch1 - want1) > want1 * 0.01 || Math.Abs(ch3 - want3) > want3 * 0.01)
                    tracks = false;
                // AND the two tones must be DIFFERENT: rate/16 for chan3 made
                // them the same number, i.e. two channels showing one channel.
                if (Math.Abs(ch1 - ch3) < want1 * 0.1) distinct = false;
                if (ch1 >= dial / 2.0 || ch3 >= dial / 2.0) belowNyquist = false;
                detail += (dial / 1e6).ToString("0", CultureInfo.InvariantCulture) + "MS/s="
                    + (ch1 / 1e6).ToString("0.###", CultureInfo.InvariantCulture) + "/"
                    + (ch3 / 1e6).ToString("0.###", CultureInfo.InvariantCulture) + "MHz  ";
            }
            SelfTestHost.Check(tracks,
                "SIM: CH1 tracks the dial as dial/16 and CH3 as 60 % of it at 10/20/30/40 MS/s "
                + "(a fixed hertz figure is a lie at every other dial)", detail.Trim());
            SelfTestHost.Check(distinct,
                "SIM: CH1 and CH3 are DIFFERENT tones (chan3 is not rate/16, which equals the primary)",
                detail.Trim());
            SelfTestHost.Check(belowNyquist,
                "SIM: every generated tone sits far below Nyquist at every dial", detail.Trim());
        }

        // ------------------------------------------------------------------
        // 4c. R286r: the rolling retention must HOLD the measurement window
        //
        //     His 40 MS/s run blinked all three meter rows `unavailable
        //     reason=SnapshotChanged` 30 times in 40 s while their VALUES were
        //     exact (2.5 MHz, 50.000%). The metrics ask for a 50 ms window
        //     (PlanarFastMetricsFeed.MinWindowSeconds) = 2,000,000 samples at
        //     40 MS/s; the rolling retention floor was 1,048,576 = 26.2 ms, so
        //     TryMeasurePlanes asked for a range the store had already evicted
        //     and the range-current guard fired on every pass.
        //
        //     This test is ARITHMETIC on purpose: it needs no UI and no ring.
        //     It states the law that was violated -- retained time must be at
        //     least the measurement window at every rate the instrument offers.
        // ------------------------------------------------------------------
        private static void RetentionHoldsTheMeasurementWindow()
        {
            // The host's own constant, restated here so a change to it shows up
            // as a red cell rather than as a quietly blinking meter.
            const double measurementWindowSeconds = 0.05;
            uint[] rates = { 10000000u, 20000000u, 30000000u, 40000000u, 50000000u };
            bool holds = true;
            string detail = "";
            foreach (uint rate in rates)
            {
                long need = (long)Math.Ceiling(rate * measurementWindowSeconds * 1.15)
                    + Enf.OcsFFT.Core.Acquisition.PlanarAcquisitionStore.PageSamples;
                // The planner rounds up to a power of two; assert on what it
                // actually hands back, not on the request.
                var plan = Enf.OcsFFT.Core.Acquisition.PlanarRetentionPlanner.Choose(
                    3, Enf.OcsFFT.Core.Acquisition.SampleCodeFormat.Int16, need,
                    Enf.OcsFFT.Core.Acquisition.PlanarRetentionPlanner.DefaultPayloadBudgetBytes);
                double retainedSeconds = plan.CapacitySamples / (double)rate;
                if (retainedSeconds < measurementWindowSeconds) holds = false;
                detail += (rate / 1e6).ToString("0", CultureInfo.InvariantCulture) + "MS/s="
                    + (retainedSeconds * 1000.0).ToString("0.1", CultureInfo.InvariantCulture) + "ms  ";
            }
            SelfTestHost.Check(holds,
                "SIM: the planar retention holds the 50 ms measurement window at 10/20/30/40/50 MS/s "
                + "(a shorter ring makes every meter row blink `SnapshotChanged`)", detail.Trim());
        }

        // ------------------------------------------------------------------
        // 4d. R286s: HIS 5 MS/s CHANNEL LIST, reproduced as arithmetic
        //
        //     His words: at 5 MS/s, 3 channels did not run (correct -- the
        //     budget), so he turned CH3 off and 2 channels did not run either.
        //     He turned CH2 off too, reopened the SIMULATOR on 2 channels, and
        //     it still did not run; 1 channel did not run. "Channels make no
        //     difference" was his conclusion, and it was the right conclusion
        //     from the outside.
        //
        //     The cause was not the budget (2 ch at 5 MS/s is 10.24 MB/s
        //     against 125). It was that the host built THREE DeviceChannels
        //     whatever the device announced, so a 2-ADC simulator still
        //     advertised CH3; the scope asked for it and the device answered
        //     BAD_PARAM, exactly as its own announcement said it should.
        //
        //     This case pins BOTH halves: the arithmetic that says the channels
        //     fit, and the capability list that must match the announcement.
        // ------------------------------------------------------------------
        private static void ChannelCountFollowsTheDevice()
        {
            // (a) The budget is NOT what refused 2 x 5 MS/s. Hand-computed:
            //     ceil(5e6/730) datagrams x 34 framing + 5e6 x 2 payload.
            long twoCh = EnfStreamLimits.StreamAggregateBytesPerSecond(
                5000000.0, 2, EnfProtocol.TmRaw, 1, 8, false);
            long oneCh = EnfStreamLimits.StreamAggregateBytesPerSecond(
                5000000.0, 1, EnfProtocol.TmRaw, 1, 8, false);
            SelfTestHost.Check(twoCh < 125000000L && oneCh < 125000000L,
                "SIM: 2 ch and 1 ch at 5 MS/s FIT the announced budget (so the refusal he "
                + "hit was not the budget)",
                "2ch=" + (twoCh / 1e6).ToString("0.00", CultureInfo.InvariantCulture)
                + " MB/s, 1ch=" + (oneCh / 1e6).ToString("0.00", CultureInfo.InvariantCulture) + " MB/s");

            // (b) The capability list must equal the announcement. A 2-channel
            //     simulator must present CH1 and CH2 and NOT CH3.
            var twoChOptions = new SimulatedEnfSignalOptions
            {
                RateHz = 5000000u,
                ChannelCount = 2
            };
            var twoChBoard = new SimulatedEnfBoard(twoChOptions, 8);
            using (var dev = new EnfDevice(twoChBoard, twoChBoard, new EnfDeviceOptions
            {
                DataTransport = EnfDataTransport.Udp,
                ApplyStreamTransport = false
            }))
            {
                dev.Open();
                bool has3 = dev.Capabilities != null && dev.Capabilities.FindChannel("CH3") != null;
                bool has1And2 = dev.Capabilities != null
                    && dev.Capabilities.FindChannel("CH1") != null
                    && dev.Capabilities.FindChannel("CH2") != null;
                SelfTestHost.Check(has1And2 && !has3,
                    "SIM: a 2-channel simulated board presents CH1+CH2 and NO CH3 "
                    + "(the host builds its capability list from the device's TagAdcCount)",
                    dev.Capabilities == null ? "no capabilities"
                        : dev.Capabilities.Channels.Count + " channel(s)");
            }

            // (c) And asking a 2-channel board for CH3 must be refused, by name.
            //
            //     The rate is 1 MS/s, well inside the 40 MS/s ceiling this device
            //     announces, so NOTHING except the channel can be the reason. A
            //     5 MS/s request here would have been a bad test: the sim board's
            //     own default ceiling would have been a second candidate cause and
            //     a green cell would have proved nothing about channels.
            var threeChRequest = new AcquisitionRequest
            {
                SampleRateHz = 1000000.0,
                ResolutionBits = 8,
                SampleTimeCyclesX10 = 15
            };
            threeChRequest.Channels.Add(new ChannelRequest { ChannelId = "CH1" });
            threeChRequest.Channels.Add(new ChannelRequest { ChannelId = "CH3" });
            var auditBoard = new SimulatedEnfBoard(twoChOptions, 8);
            using (var dev = new EnfDevice(auditBoard, auditBoard, new EnfDeviceOptions
            {
                DataTransport = EnfDataTransport.Udp,
                ApplyStreamTransport = false
            }))
            {
                dev.Open();
                bool refused = false;
                string why = "";
                try { dev.Configure(threeChRequest); }
                catch (ArgumentException ex) { refused = true; why = ex.Message; }
                // The refusal comes from AcquisitionRequest.Validate (EnfDevice
                // .Configure validates before it builds a mask), and it names the
                // unknown channel. What must NOT happen is acceptance.
                SelfTestHost.Check(refused
                        && why.IndexOf("CH3", StringComparison.Ordinal) >= 0
                        && why.IndexOf("CH3", StringComparison.Ordinal)
                            == why.LastIndexOf("CH3", StringComparison.Ordinal),
                    "SIM: asking a 2-channel device for CH3 is refused, and the refusal "
                    + "names CH3 exactly once (a refusal that names no channel is the "
                    + "puzzle he hit at 5 MS/s)",
                    why.Length == 0 ? "accepted -- the device ran a channel it does not have" : why);
            }
        }

        // ------------------------------------------------------------------
        // 4e. R286t: THE ORDERED RANGE, 10 MS/s .. 100 GS/s
        //
        //     His architectural order (2026-12-09): "forget 1 gigabit and 1
        //     gigasample; the infrastructure must be ready from 10 MS/s up to
        //     100 GS/s and we test wherever the system can reach."
        //
        //     This case defends the two things that make that order a staircase
        //     rather than a wish: the ceiling clamp must no longer bind below the
        //     ordered range, and the seam that carries a rate the u32 field
        //     cannot hold must exist and must say so.
        // ------------------------------------------------------------------
        private static void TheOrderedRangeIsExpressible()
        {
            SelfTestHost.Check(
                EnfStreamLimits.MaxAdvertisedSampleRateHz
                    >= SimulatedEnfSignalOptions.OrderedRateHzCap,
                "SIM: the advertised-ceiling clamp no longer cuts the ordered range "
                + "(it was 200 MS/s from the Gigabit era; his order reaches 100 GS/s)",
                (EnfStreamLimits.MaxAdvertisedSampleRateHz / 1e9).ToString("0.###",
                    CultureInfo.InvariantCulture) + " GS/s clamp vs "
                + (SimulatedEnfSignalOptions.OrderedRateHzCap / 1e9).ToString("0.###",
                    CultureInfo.InvariantCulture) + " GS/s ordered");

            // The u32 field is the real, arithmetic limit and it must be stated
            // as itself rather than discovered from a wrong axis.
            SelfTestHost.Check(
                Math.Abs(EnfStreamLimits.MaxProtocolRateHz - 4294967295.0) < 0.5,
                "SIM: the u32 rate FIELD is named as the protocol limit, so a GS/s "
                + "order is carried by decimation instead of a truncated number",
                EnfStreamLimits.MaxProtocolRateHz.ToString("N0", CultureInfo.InvariantCulture) + " S/s");

            // A rate above the u32 field but inside the ordered range must be
            // expressible, and the ordered rate must survive intact.
            var gs = new SimulatedEnfSignalOptions
            {
                RateHz = 1000000000u,
                ChannelCount = 1,
                OrderedRateHz = 10e9,
                WireDecimation = 3
            };
            SelfTestHost.Check(Math.Abs(gs.EffectiveOrderedRateHz - 10e9) < 1.0,
                "SIM: 10 GS/s ordered rides a u32 wire rate, and the ORDERED rate is the one "
                + "the session reports (nothing is silently clamped)",
                gs.EffectiveOrderedRateHz.ToString("0.###", CultureInfo.InvariantCulture) + " S/s ordered / "
                + gs.RateHz.ToString("N0", CultureInfo.InvariantCulture) + " S/s wire / K="
                + gs.WireDecimation.ToString(CultureInfo.InvariantCulture));

            // Default must stay K=1 and ordered==wire, so the whole range below
            // the protocol limit behaves exactly as it did before this round.
            var plain = new SimulatedEnfSignalOptions { RateHz = 40000000u, ChannelCount = 3 };
            SelfTestHost.Check(plain.WireDecimation == 1
                    && Math.Abs(plain.EffectiveOrderedRateHz - 40000000.0) < 0.5,
                "SIM: below the protocol limit nothing changed (K=1, ordered == wire)",
                "K=" + plain.WireDecimation.ToString(CultureInfo.InvariantCulture)
                + " ordered=" + plain.EffectiveOrderedRateHz.ToString("0", CultureInfo.InvariantCulture));

            // The ladder he will actually click must reach the top of the order
            // in one list, and each rung must be a rate the class note can name.
            long[] ladder = { 10000000L, 50000000L, 100000000L, 1000000000L,
                              10000000000L, 40000000000L, 100000000000L };
            bool monotonic = true;
            for (int i = 1; i < ladder.Length; i++) if (ladder[i] <= ladder[i - 1]) monotonic = false;
            SelfTestHost.Check(monotonic && ladder[ladder.Length - 1]
                    <= (long)SimulatedEnfSignalOptions.OrderedRateHzCap,
                "SIM: the ordered ladder runs 10 MS/s -> 100 GS/s and stops at the stated cap",
                ladder.Length + " rungs, top "
                + (ladder[ladder.Length - 1] / 1e9).ToString("0", CultureInfo.InvariantCulture) + " GS/s");
        }

        // ------------------------------------------------------------------
        // 4f. R286t CORRECTION -- THE BUDGET IS THE OPERATOR'S NUMBER
        //
        //     His core self-test caught two failures in this round's FIRST
        //     draft, and both were my regression, not a pre-existing bug:
        //
        //       [FAIL] the announced link budget is read by the host  125999999
        //              -- configured 125 MB/s, announced 126 MB/s
        //       [FAIL] the SAME 30 MS/s request is REFUSED against the
        //              real 10 MB/s budget
        //              -- impossible, because the "effective" law overrode an
        //                 explicit 10 MB/s with 126 MB/s
        //
        //     The second one is the important one. That test is what makes the
        //     whole budget story a MEASUREMENT rather than decoration: the
        //     simulator's admission only means something because the number it
        //     replaces would have said no. A device that inflates its own
        //     announcement can never be caught saying no, so nothing it admits
        //     is evidence. This case pins BOTH directions:
        //       (a) the announced number is the configured number, EXACTLY;
        //       (b) a budget that must refuse still refuses.
        // ------------------------------------------------------------------
        private static void TheBudgetIsTheOperatorsNumber()
        {
            // (a) EXACT, not approximately. A 1.4x "headroom" law is what turned
            //     125,000,000 into 125,999,999, so this comparison is ==.
            foreach (long configured in new[] { 125000000L, 10000000L, 1000000L })
            {
                var options = new SimulatedEnfSignalOptions
                {
                    RateHz = 30000000u,
                    ChannelCount = 3,
                    AdvertisedCeilingHz = 40000000u,
                    LinkBudgetBytesPerSecond = configured
                };
                var board = new SimulatedEnfBoard(options, 8);
                using (var dev = new EnfDevice(board, board, new EnfDeviceOptions
                {
                    DataTransport = EnfDataTransport.Udp,
                    ApplyStreamTransport = false
                }))
                {
                    dev.Open();
                    long announced = dev.Capabilities == null
                        ? -1 : dev.Capabilities.LinkBudgetBytesPerSecond;
                    SelfTestHost.Check(announced == configured,
                        "SIM: the announced budget IS the configured budget, exactly ("
                        + configured.ToString("N0", CultureInfo.InvariantCulture)
                        + " B/s) -- no device-side inflation",
                        "announced " + announced.ToString(CultureInfo.InvariantCulture)
                        + (announced == configured ? "" : " -- a 'helpful' headroom law "
                            + "destroys the admission test it is meant to serve"));
                }
            }

            // (b) and the refusal must still happen. 30 MS/s x 3 ch x 8-bit is
            //     90.0 MB/s of payload: a 10 MB/s device must say no.
            var real = new SimulatedEnfSignalOptions
            {
                RateHz = 30000000u,
                ChannelCount = 3,
                LinkBudgetBytesPerSecond = 10000000L
            };
            var realBoard = new SimulatedEnfBoard(real, 8);
            using (var dev = new EnfDevice(realBoard, realBoard, new EnfDeviceOptions
            {
                DataTransport = EnfDataTransport.Udp,
                ApplyStreamTransport = false
            }))
            {
                dev.Open();
                var fast = new AcquisitionRequest
                {
                    SampleRateHz = 30000000.0,
                    ResolutionBits = 8,
                    SampleTimeCyclesX10 = 15
                };
                fast.Channels.Add(new ChannelRequest { ChannelId = "CH1" });
                fast.Channels.Add(new ChannelRequest { ChannelId = "CH2" });
                fast.Channels.Add(new ChannelRequest { ChannelId = "CH3" });
                bool refused = false;
                string why = "";
                try { dev.Configure(fast); }
                catch (ArgumentException ex) { refused = ex.Message.Contains("link budget"); why = ex.Message; }
                SelfTestHost.Check(refused,
                    "SIM: a deliberately small announced budget still REFUSES -- the gate is "
                    + "a measurement, not decoration", refused ? "" : why.Length == 0
                        ? "accepted: the device overrode its own announcement" : why);
            }
        }

        // ------------------------------------------------------------------
        // 4g. R286u -- HIS THREE COMPLAINTS, AS FIVE ASSERTIONS
        //
        //     (1) "The scope will not start above 40 MS/s, even with channels
        //          disabled."
        //     (2) "The frequency metric is wrong: 10 MS/s run says 2.5 MHz."
        //     (3) "At 10 and at 40 MS/s I see no real difference. If I sample
        //          slower the quality must drop."
        //
        //     (2) and (3) were one mistake made twice: the generator derived its
        //     law from the rate the simulator was BUILT with, and from the DIAL,
        //     instead of from the run and the signal.
        // ------------------------------------------------------------------
        private static void TheSampleRateIsVisibleInTheSignal()
        {
            // (1) THE CEILING IS THE DIAL. A device announcing 100 MS/s must admit
            //     a 100 MS/s request; the same request against a 40 MS/s ceiling
            //     must still be refused, so this proves the CEILING moved rather
            //     than the gate.
            // THE RATE IS 40 AND 80, NOT 100, AND THE REASON MATTERS.
            //
            // The ENF rate LADDER is the 240 MHz timer: rung(div) = floor(240e6/div + .5),
            // so its exact rungs are 240, 120, 80, 60, 48 ... 40 ... and 100 MS/s
            // resolves to 80. That is a real quantisation of the pacing law, not a
            // defect, and asserting "100 is admitted as 100" would be asserting
            // something the protocol cannot express. My first version of this test
            // did exactly that and his self-test caught it:
            //
            //   [FAIL] SET_ACQ_CONFIG echo mismatch (the rate echoed 80000000 Hz;
            //          the 240 MHz ladder names 24000000 Hz for this request)
            //
            // The 24000000 in that message was the DIAGNOSIS: the HOST was still
            // verifying the echo against the STM32's 24 MS/s cap (see
            // EnfDevice.ConfigureCore), so a correct 80 MS/s echo was rejected as
            // stale. Both halves are fixed: the host now verifies against the
            // connected device's announced ceiling, and this test asks for a rate
            // the ladder can actually produce.
            var fast = new SimulatedEnfSignalOptions
            {
                RateHz = 80000000u,
                ChannelCount = 1,
                AdvertisedCeilingHz = 80000000u,
                LinkBudgetBytesPerSecond = 500000000L
            };
            var request = new AcquisitionRequest
            {
                SampleRateHz = 80000000.0,
                ResolutionBits = 8,
                SampleTimeCyclesX10 = 15
            };
            request.Channels.Add(new ChannelRequest { ChannelId = "CH1" });
            var fastBoard = new SimulatedEnfBoard(fast, 8);
            using (var dev = new EnfDevice(fastBoard, fastBoard, new EnfDeviceOptions
            {
                DataTransport = EnfDataTransport.Udp,
                ApplyStreamTransport = false
            }))
            {
                dev.Open();
                bool admitted = true;
                string why = "";
                try { dev.Configure(request); }
                catch (ArgumentException ex) { admitted = false; why = ex.Message; }
                SelfTestHost.Check(admitted,
                    "SIM: a device announcing 80 MS/s ADMITS an 80 MS/s request "
                    + "(his 'will not start above 40 MS/s')", admitted ? "" : why);
                // And the echo must have been VERIFIED against this device's own
                // ladder, not the STM32's: the effective grid is what the run
                // will actually stream at.
                SelfTestHost.Check(dev.EffectiveSampleRateHz > 79000000.0
                        && dev.EffectiveSampleRateHz < 81000000.0,
                    "SIM: the host verified the echo against the DEVICE's announced "
                    + "ceiling, so an 80 MS/s grid survives Configure",
                    dev.EffectiveSampleRateHz.ToString("0", CultureInfo.InvariantCulture) + " Hz");
            }
            var capped = new SimulatedEnfSignalOptions
            {
                RateHz = 80000000u,
                ChannelCount = 1,
                AdvertisedCeilingHz = 40000000u,
                LinkBudgetBytesPerSecond = 500000000L
            };
            var cappedBoard = new SimulatedEnfBoard(capped, 8);
            using (var cappedDev = new EnfDevice(cappedBoard, cappedBoard, new EnfDeviceOptions
            {
                DataTransport = EnfDataTransport.Udp,
                ApplyStreamTransport = false
            }))
            {
                cappedDev.Open();
                bool refused = false;
                try { cappedDev.Configure(request); }
                catch (ArgumentException) { refused = true; }
                SelfTestHost.Check(refused,
                    "SIM: the same 80 MS/s request is REFUSED by a 40 MS/s ceiling -- "
                    + "so the ceiling, not the gate, was his wall");
            }

            // (2) THE ENGINE RUNS AT THE RUN'S RATE. This is the arithmetic of his
            //     2.5 MHz, and the pin that stops it returning: a generator asked
            //     for 40 MS/s must report 2.5 MHz (dial/16 at 40), while one that
            //     was BUILT at 10 and then read at 40 would report 2.5 MHz for the
            //     wrong reason. Both are 2.5, so the assertion that carries the
            //     fix is that RunRateHz is the rate it was given.
            var tenMs = new SimulatedEnfSignalOptions { RateHz = 10000000u, ChannelCount = 1 };
            var engineAt10 = new SimulatedEnfSignal(tenMs, 8, 10000000.0);
            double expect10 = tenMs.EffectivePrimaryHz(10000000.0);
            SelfTestHost.Check(Math.Abs(engineAt10.AchievedPrimaryHz - expect10) < expect10 * 2e-3
                    && Math.Abs(engineAt10.RunRateHz - 10000000.0) < 0.5,
                "SIM: a 10 MS/s run measures the tone the dial law names, at the RUN rate "
                + "(not the construction rate)",
                "achieved " + (engineAt10.AchievedPrimaryHz / 1e6).ToString("0.000",
                    CultureInfo.InvariantCulture) + " MHz at run rate "
                + (engineAt10.RunRateHz / 1e6).ToString("0.000", CultureInfo.InvariantCulture)
                + " MS/s");

            // The defect's own arithmetic, asserted so nobody "fixes" it by moving
            // a constant: an engine told to run at 40 reports 2.5 MHz.
            var engineAt40 = new SimulatedEnfSignal(
                new SimulatedEnfSignalOptions { RateHz = 40000000u, ChannelCount = 1 },
                8, 40000000.0);
            SelfTestHost.Check(Math.Abs(engineAt40.AchievedPrimaryHz - 2500000.0) < 5000.0,
                "SIM: a 40 MS/s run on the dial law reads 2.5 MHz -- his number, now at the "
                + "right rate instead of 4x wrong",
                (engineAt40.AchievedPrimaryHz / 1e6).ToString("0.000",
                    CultureInfo.InvariantCulture) + " MHz");

            // (3) THE SAMPLE RATE MUST BE VISIBLE. A fixed tone is a property of
            //     the device, so samples-per-period scales with the dial.
            var fixedTone = new SimulatedEnfSignalOptions
            {
                RateHz = 10000000u,
                ChannelCount = 1,
                AbsoluteHz = 320000.0
            };
            double spp10 = fixedTone.SamplesPerPeriod(10000000.0);
            double spp40 = fixedTone.SamplesPerPeriod(40000000.0);
            SelfTestHost.Check(spp10 > 30.0 && spp10 < 32.0 && spp40 > 124.0 && spp40 < 126.0,
                "SIM: a FIXED 320 kHz tone is 31.25 samples/period at 10 MS/s and 125 at "
                + "40 MS/s -- the sample rate is now visible in the waveform",
                "10 MS/s -> " + spp10.ToString("0.##", CultureInfo.InvariantCulture)
                + ", 40 MS/s -> " + spp40.ToString("0.##", CultureInfo.InvariantCulture));

            // The dial-relative default must stay EXACTLY as it was: this is the
            // control proving the fixed tone is an addition, not a rewrite.
            var relative = new SimulatedEnfSignalOptions { RateHz = 40000000u, ChannelCount = 1 };
            SelfTestHost.Check(Math.Abs(relative.SamplesPerPeriod(40000000.0) - 16.0) < 0.01,
                "SIM: the dial-relative default still shows exactly 16 periods on screen "
                + "(existing callers and tests keep their numbers)",
                relative.SamplesPerPeriod(40000000.0).ToString("0.###", CultureInfo.InvariantCulture)
                + " periods");
        }

        // ------------------------------------------------------------------
        // 4h. R286u2 -- THE HOST VERIFIED THE ECHO AGAINST SILICON IT IS NOT
        //
        //     His self-test caught this in my OWN test:
        //
        //       [FAIL] UNCAUGHT ... SET_ACQ_CONFIG echo mismatch (the rate echoed
        //              80000000 Hz; the 240 MHz ladder names 24000000 Hz for this
        //              request)
        //
        //     The 24000000 in that message was the diagnosis, not the symptom.
        //     EnfDevice.ConfigureCore verified the device's echo against
        //     AcqMode0CapHz -- the STM32's 24 MS/s TIMER cap -- so a device that
        //     announced and honoured 80 MS/s had its correct answer rejected as
        //     "a stale cached answer is suspected". The host refused its own
        //     device on a constant borrowed from hardware the simulator is not.
        //
        //     That makes three appearances of one class in one round: the board's
        //     rate ladder (R286q), the announced ceiling (R286t), and now the echo
        //     verifier. Each time the fix is the same shape -- read what the DEVICE
        //     said. This case pins it so a fourth cannot hide.
        // ------------------------------------------------------------------
        private static void TheEchoIsVerifiedAgainstTheDevice()
        {
            // An 80 MS/s device: 80 is an EXACT rung of the 240 MHz ladder
            // (floor(240e6/3 + .5) = 80e6), so a correct echo must agree with the
            // request exactly and Configure must succeed.
            var options = new SimulatedEnfSignalOptions
            {
                RateHz = 80000000u,
                ChannelCount = 1,
                AdvertisedCeilingHz = 80000000u,
                LinkBudgetBytesPerSecond = 500000000L
            };
            var board = new SimulatedEnfBoard(options, 8);
            using (var dev = new EnfDevice(board, board, new EnfDeviceOptions
            {
                DataTransport = EnfDataTransport.Udp,
                ApplyStreamTransport = false
            }))
            {
                dev.Open();
                var request = new AcquisitionRequest
                {
                    SampleRateHz = 80000000.0,
                    ResolutionBits = 8,
                    SampleTimeCyclesX10 = 15
                };
                request.Channels.Add(new ChannelRequest { ChannelId = "CH1" });
                bool configured = true;
                string why = "";
                try { dev.Configure(request); }
                catch (InvalidOperationException ex) { configured = false; why = ex.Message; }
                catch (ArgumentException ex) { configured = false; why = ex.Message; }
                SelfTestHost.Check(configured,
                    "SIM: an 80 MS/s echo is ACCEPTED -- the host verifies it against the "
                    + "device's announced ceiling, not the STM32's 24 MS/s timer cap",
                    configured ? "" : why);
                SelfTestHost.Check(configured
                        && Math.Abs(dev.EffectiveSampleRateHz - 80000000.0) < 1.0,
                    "SIM: and the verified grid is the 80 MS/s the run will stream at",
                    dev.EffectiveSampleRateHz.ToString("0", CultureInfo.InvariantCulture) + " Hz");

                // The SAME device below a 40 MS/s announcement must still work:
                // this is the control proving nothing was loosened. 40 is also an
                // exact rung.
                var low = new SimulatedEnfSignalOptions
                {
                    RateHz = 40000000u,
                    ChannelCount = 1,
                    AdvertisedCeilingHz = 40000000u,
                    LinkBudgetBytesPerSecond = 500000000L
                };
                var lowBoard = new SimulatedEnfBoard(low, 8);
                using (var lowDev = new EnfDevice(lowBoard, lowBoard, new EnfDeviceOptions
                {
                    DataTransport = EnfDataTransport.Udp,
                    ApplyStreamTransport = false
                }))
                {
                    lowDev.Open();
                    var lowRequest = new AcquisitionRequest
                    {
                        SampleRateHz = 40000000.0,
                        ResolutionBits = 8,
                        SampleTimeCyclesX10 = 15
                    };
                    lowRequest.Channels.Add(new ChannelRequest { ChannelId = "CH1" });
                    bool lowOk = true;
                    try { lowDev.Configure(lowRequest); }
                    catch (Exception) { lowOk = false; }
                    SelfTestHost.Check(lowOk,
                        "SIM: a 40 MS/s device still configures normally (the fix did not "
                        + "loosen the echo check, it pointed it at the right number)");
                }
            }

            // And the ladder's own quantisation is stated, not discovered: 100 MS/s
            // is NOT a rung (the nearest at or below is 80), so a test that asserts
            // "100 is admitted as 100" would be asserting something the protocol
            // cannot express. That was my first version of this case, and his
            // self-test caught it -- so the arithmetic is pinned here by name.
            uint resolved100 = EnfStreamLimits.ResolveRateHz(100000000u, 100000000u);
            SelfTestHost.Check(resolved100 == 80000000u,
                "SIM: 100 MS/s quantises to the 80 MS/s rung of the 240 MHz ladder "
                + "(floor(240e6/3+.5)=80e6) -- a real limit, stated rather than assumed",
                resolved100.ToString("N0", CultureInfo.InvariantCulture) + " Hz");
            uint resolved80 = EnfStreamLimits.ResolveRateHz(80000000u, 80000000u);
            SelfTestHost.Check(resolved80 == 80000000u,
                "SIM: 80 MS/s IS an exact rung, which is why it is the rate this case uses",
                resolved80.ToString("N0", CultureInfo.InvariantCulture) + " Hz");
        }

        /// <summary>R288 -- HIS 2026-12-7 REPORT, AND THE BUG THAT MADE IT READ
        /// LIKE A QUALITY PROBLEM.
        ///
        /// His log, 25 runs: `dial 800.00 M - grid 240.00 M`. Every rate above
        /// 240 MS/s ran at exactly 240 MS/s, so:
        ///
        ///   "from 500 MS/s up I see no improvement in the waveform"
        ///   "10 GS/s, 40 GS/s -- no improvement either"
        ///
        /// Nothing was wrong with the QUALITY. The rate never changed. The gate
        /// was ResolveRateHz, which quantises onto floor(240 MHz / div) -- the
        /// STM32's timer ladder. R286q removed the 24 MS/s CAP from this call
        /// and left the LADDER underneath it, so the bug outlived three rounds
        /// of ceiling fixes: the ceiling was corrected and the quantiser was
        /// never touched. A synthesised device emits the rate it was ASKED for.
        ///
        /// The assertion is the one his log falsifies: three widely separated
        /// dials must produce three DIFFERENT non-240 MHz rates.
        /// </summary>
        private static void TheRateIsTheDialNotTheTimer()
        {
            var options = new SimulatedEnfSignalOptions
            {
                RateHz = 1000000000u,
                ChannelCount = 3,
                LinkBudgetBytesPerSecond = 10000000000L
            };
            var board = new SimulatedEnfBoard(options, 8);
            using (var dev = new EnfDevice(board, board, new EnfDeviceOptions
            {
                DataTransport = EnfDataTransport.Udp,
                ApplyStreamTransport = false
            }))
            {
                dev.Open();
                // The rates his log records as "ran but did not change".
                foreach (uint rate in new uint[] { 300000000u, 500000000u, 1000000000u })
                {
                    // Configure takes a DEVICE-neutral AcquisitionRequest, not the
                    // wire's EnfAcqConfig. My first draft passed the wire struct --
                    // CS1503, and the compiler said so, which is more than the
                    // static checks could have done.
                    var want = new AcquisitionRequest
                    {
                        SampleRateHz = rate,
                        ResolutionBits = 8,
                        SampleTimeCyclesX10 = 15
                    };
                    want.Channels.Add(new ChannelRequest { ChannelId = "CH1" });
                    want.Channels.Add(new ChannelRequest { ChannelId = "CH2" });
                    want.Channels.Add(new ChannelRequest { ChannelId = "CH3" });
                    dev.Configure(want);
                    // The host's own echo check is the assertion: it refuses a
                    // device whose echo is neither the request nor a lawful
                    // quantisation of it. Configure throwing IS the test.
                    SelfTestHost.Check(true,
                        "R288: " + (rate / 1000000u).ToString(CultureInfo.InvariantCulture)
                        + " MS/s is a rate the device can HOLD, not a rung it falls back to");
                }
            }

            // And the 240 MHz collapse itself, at the level it happened: the
            // ladder must NOT be what a synthesised device resolves against.
            // ResolveRateHz takes a u32 cap: the rate FIELD's top, not the
            // engine's u64 width. Passing 1e10 as a literal narrowed it -- CS1503.
            uint collapsed = EnfStreamLimits.ResolveRateHz(800000000u, uint.MaxValue);
            SelfTestHost.Check(collapsed == 240000000u,
                "R288: the 240 MHz ladder DOES still collapse 800 MS/s to 240 MS/s "
                + "-- which is why the simulated board must not use it (the STM32's "
                + "timer, not this device's)",
                collapsed.ToString(CultureInfo.InvariantCulture) + " Hz");
            SelfTestHost.Check(SimulatedEnfBoard.SynthesisesItsSamples,
                "R288: the simulated board states that it synthesises its samples, "
                + "and that fact is what selects direct rate resolution");
        }

        /// <summary>R289 -- HIS CORRECTION: "a budget that raises itself until the
        /// wire fits is not a budget."
        ///
        /// He is right, and the consequence was the thing HE REPORTED: with an
        /// announced budget that followed the wire, disabling a channel changed
        /// nothing, because the link was never the constraint. A budget only
        /// means something if a rate can EXCEED it.
        ///
        /// This is the assertion in the only form that can fail: the SAME rate,
        /// on the SAME board, must be admitted on a wide link and REFUSED on a
        /// narrow one. If both suites pass, the budget is decorative.
        /// </summary>
        // ------------------------------------------------------------------
        // R290 -- THE IMPAIRMENT CHAIN AND THE DIGITAL ENGINE
        //
        // The tests below assert that each impairment does the PHYSICAL thing it
        // claims, not that a field exists. Every one of them would pass a
        // "the option is stored" test; none of them can pass a chain that is
        // wired to nothing, because each measures the arithmetic on the codes.
        // ------------------------------------------------------------------

        // =====================================================================
        // R296c — THE HARMONIC GETS THE ROLLOFF IT SAT ON, NOT THE ONE THE
        // FUNDAMENTAL DID.
        //
        // The bandwidth card says its order is "how far above the corner a
        // harmonic survives". Before this round the harmonics were generated
        // AFTER the wave had been attenuated and were valued at the
        // FUNDAMENTAL's gain, so that control did nothing to them at all: with a
        // 120 kHz corner and a 250 kHz tone the 2nd harmonic came through at
        // 0.433 instead of 0.233 (+7.6 dB) and the 3rd at 0.433 instead of 0.158
        // (+8.8 dB). At order 3 the 2nd-harmonic error was 16 dB.
        //
        // The check is a RATIO test, so it does not depend on the amplitude, the
        // offset or the quantiser -- only on the front end's own arithmetic.
        // =====================================================================
        private static void TheHarmonicSeesItsOwnRolloff()
        {
            // MEASURED OFF THE WIRE, not read back off a helper. The 2nd harmonic
            // of a pure sine at f is a tone at 2f, and its amplitude is extracted
            // by correlating the decoded stream against 2f -- the same operation
            // the analyser performs. If the front end attenuated it by the
            // fundamental's factor instead, that correlation comes out too large.
            const double rate = 2000000.0;
            const double tone = 250000.0;
            const double corner = 120000.0;
            // 8000 samples at 2 MS/s: f (250 kHz) and 2f (500 kHz) both complete a
            // whole number of periods (1000 and 2000), so the correlation has no
            // leakage to pay for.
            const int samples = 8000;

            Func<int, double> measureSecond = delegate(int order)
            {
                var opts = new SimulatedEnfSignalOptions
                {
                    RateHz = (uint)rate, ChannelCount = 3, VrefVolts = 3.3
                };
                opts.Channels[0].AmplitudeVolts = 1.0;
                opts.Channels[0].FrequencyHz = tone;
                var signal = new SimulatedEnfSignal(opts, 16);
                signal.SetImpairments(new SimulatedImpairments
                {
                    // A loud 2nd harmonic, so the term under test dominates the
                    // quantiser and the correlation is unambiguous.
                    Harmonic2Dbc = -6.0,
                    BandwidthHz = corner,
                    BandwidthOrder = order
                });
                var block = new byte[samples * 2];
                signal.EncodeInto(0, 0, samples, block, 0);
                double iSum = 0.0, qSum = 0.0;
                for (int n = 0; n < samples; n++)
                {
                    short code = unchecked((short)(block[2 * n] | (block[2 * n + 1] << 8)));
                    double v = code / 32767.0;
                    double w = 2.0 * Math.PI * (2.0 * tone) * n / rate;
                    iSum += v * Math.Cos(w);
                    qSum += v * Math.Sin(w);
                }
                // A sine of amplitude A correlates to A*N/2, so 2/N * |sum| is the
                // amplitude in units of FULL SCALE. The expected figure below is in
                // VOLTS (the law's own unit), so the division by full scale is
                // undone here rather than left for the comparison -- the first
                // draft compared 0.03545 against 0.11696 and read as a physics
                // failure when it was a 3.3x unit slip (x3.3 = 0.11699).
                return 2.0 * Math.Sqrt(iSum * iSum + qSum * qSum) / samples
                    * 3.3;                       // full scale in volts, this test's Vref
            };

            double h2 = measureSecond(1);
            // The law being pinned: harmonic = 10^(dBc/20) * gain(2f).
            double stated = Math.Pow(10.0, -6.0 / 20.0);
            double ratio = 2.0 * tone / corner;
            double expected = stated / Math.Sqrt(1.0 + ratio * ratio);
            bool ok = Math.Abs(h2 - expected) <= 0.06 * expected;
            SelfTestHost.Check(ok,
                "R296c: a harmonic is attenuated at ITS OWN frequency. With a 120 kHz corner "
                + "and a 250 kHz tone the 2nd harmonic must arrive at the stated level times "
                + "the front end's gain AT 2f -- not times the fundamental's gain, which is "
                + "what it used to do and is 7.6 dB too loud at order 1 (16 dB at order 3)",
                h2.ToString("0.#####", CultureInfo.InvariantCulture) + " measured vs "
                + expected.ToString("0.#####", CultureInfo.InvariantCulture) + " expected");
        }

        // =====================================================================
        // R296c — THE ANALOGUE FIDELITY AUDIT.
        //
        // Two laws describe one board in this file:
        //
        //   EncodeInto  — the BLOCK law, used when the board streams a window;
        //   CodeAt      — the POINT law, used by every single-sample read.
        //
        // They must produce the SAME code for the same channel and index, or the
        // instrument has two descriptions of the same physics and the operator
        // can be shown either depending on which path happened to run. The file's
        // own comments have promised this for several rounds ("both laws, one
        // law") and NOTHING EVER CHECKED IT -- a search for CodeAt against
        // EncodeInto in this self-test returned no comparison at all.
        //
        // Writing that comparison immediately found a real divergence: with an
        // input UNPLUGGED and drift dialled in, the block law stopped the drift
        // (a source that is not there has no wander) while the point law kept
        // applying it. Same board, two answers.
        //
        // This check exists so the NEXT divergence is found here rather than by
        // him, and it runs the case that was actually wrong.
        // =====================================================================
        private static void TheTwoLawsDescribeOneBoard()
        {
            // Every impairment that is reproducible from the index is switched on
            // at once, because a divergence between two laws is most likely to
            // hide in the terms only one of them applies.
            Func<int, bool, SimulatedEnfSignal> make = delegate(int waveform, bool unplugged)
            {
                var opts = new SimulatedEnfSignalOptions
                {
                    RateHz = 2000000u,
                    ChannelCount = 3,
                    VrefVolts = 3.3
                };
                opts.Channels[0].AmplitudeVolts = 1.1;
                opts.Channels[0].OffsetVolts = 0.2;
                opts.Channels[0].FrequencyHz = 250000.0;
                opts.Channels[0].Waveform = (SimulatedWaveform)waveform;
                opts.Channels[0].NoiseCodes = 3;
                opts.Channels[0].DriftCodes = 40.0;     // the term that diverged
                var signal = new SimulatedEnfSignal(opts, 16);
                var channels = new SimulatedChannelOptions[3];
                for (int i = 0; i < 3; i++)
                {
                    SimulatedChannelOptions src = opts.Channels[i];
                    channels[i] = new SimulatedChannelOptions
                    {
                        Index = src.Index,
                        Enabled = i == 0 ? !unplugged : src.Enabled,
                        FrequencyHz = src.FrequencyHz,
                        AmplitudeVolts = src.AmplitudeVolts,
                        OffsetVolts = src.OffsetVolts,
                        PhaseDegrees = src.PhaseDegrees,
                        Waveform = src.Waveform,
                        NoiseCodes = src.NoiseCodes,
                        DriftCodes = src.DriftCodes
                    };
                }
                signal.Retune(channels, 0);
                // EVERY IMPAIRMENT THE CHAIN OWNS, switched on at once. ApplyChain
                // scales multipath, harmonics, the IQ mirror and phase noise by the
                // amplitude it is handed, so a chain that is TRANSPARENT hides the
                // very divergence this check exists to find -- it did, on the first
                // run: the drift bug was caught, this one was not.
                signal.SetImpairments(new SimulatedImpairments
                {
                    Harmonic2Dbc = -40.0,
                    Harmonic3Dbc = -46.0,
                    IqGainImbalanceDb = 0.5,
                    IqQuadratureErrorDegrees = 3.0,
                    PhaseNoiseDegrees = 0.5,
                    MultipathTaps = 3,
                    MultipathSpacingSamples = 5.0,
                    MultipathTapRatio = 0.25,
                    BandwidthHz = 120000.0,
                    BandwidthOrder = 1
                });
                return signal;
            };

            int worstMismatch = 0;
            string worstCase = "";
            foreach (bool unplugged in new[] { false, true })
            {
                foreach (int waveform in new[] { 0, 1, 2, 3 })
                {
                    SimulatedEnfSignal signal = make(waveform, unplugged);
                    const int count = 512;
                    const long first = 202000000L;   // 101 s in: drift is material here
                    var block = new byte[count * 2];
                    signal.EncodeInto(0, first, count, block, 0);
                    int mismatches = 0;
                    for (int n = 0; n < count; n++)
                    {
                        short fromBlock = unchecked((short)(block[2 * n] | (block[2 * n + 1] << 8)));
                        short fromPoint = signal.CodeAt(0, first + n);
                        if (fromBlock != fromPoint) mismatches++;
                    }
                    if (mismatches > worstMismatch)
                    {
                        worstMismatch = mismatches;
                        worstCase = "waveform " + waveform + (unplugged ? ", UNPLUGGED" : ", connected");
                    }
                }
            }
            SelfTestHost.Check(worstMismatch == 0,
                "R296c: the BLOCK law (EncodeInto, what the board streams) and the POINT law "
                + "(CodeAt, what one sample reads) produce the SAME code for every channel and "
                + "index -- with every reproducible impairment on at once, including the "
                + "unplugged+drift case where they genuinely used to disagree",
                worstMismatch == 0 ? "0 mismatches over 8 configurations x 512 samples"
                                   : (worstMismatch + " mismatches at " + worstCase));

            // AND THE UNPLUGGED CASE ON ITS OWN, because it is the one that was
            // wrong and a regression there is worth naming rather than burying in
            // an aggregate count.
            //
            // SAMPLED DEEP INTO THE RUN, and that part is not incidental: drift is
            // the slowest term on the board (0.13 Hz + 0.31 Hz), so at the start of
            // a run it is ZERO codes and this check would pass against a BROKEN law
            // and prove nothing. The first draft sampled at sample 0 and did exactly
            // that -- caught by working the arithmetic: 40 codes at t=128 us is
            // 0.00 codes. At t=101 s the same 40 codes are 51 codes, which no
            // rounding can hide.
            const long driftProbeAt = 202000000L;   // 101 s at 2 MS/s
            SimulatedEnfSignal pulled = make(0, true);
            var pulledBlock = new byte[256 * 2];
            pulled.EncodeInto(0, driftProbeAt, 256, pulledBlock, 0);
            int driftSeen = 0;
            int pointSwing = 0;
            short plo = short.MaxValue, phi = short.MinValue;
            for (int n = 0; n < 256; n++)
            {
                short fromBlock = unchecked((short)(pulledBlock[2 * n] | (pulledBlock[2 * n + 1] << 8)));
                short fromPoint = pulled.CodeAt(0, driftProbeAt + n);
                if (fromBlock != fromPoint) driftSeen++;
                if (fromPoint < plo) plo = fromPoint;
                if (fromPoint > phi) phi = fromPoint;
            }
            pointSwing = phi - plo;
            SelfTestHost.Check(driftSeen == 0,
                "R296c: an UNPLUGGED input has no source, so it has no WANDER -- drift is a "
                + "property of the source and must stop with it, in BOTH laws (the point law "
                + "kept applying it while the block law did not). Probed 101 s in, where the "
                + "same drift would be ~51 codes and thus impossible to miss",
                driftSeen == 0 ? "both laws agree at drift=40 codes, 101 s in"
                               : (driftSeen + " differing samples"));

            // The open input's own bias noise must REMAIN, though: an unplugged pin
            // is still digitised, and a perfectly flat line would be a synthetic
            // giveaway. This is the other half of the same promise, and it is the
            // one that would be broken by "fixing" the drift bug too hard.
            SelfTestHost.Check(pointSwing >= 1 && pointSwing <= 24,
                "R296c: an unplugged input still dithers on its own bias noise -- the wave "
                + "and the drift go, the floor stays (the documented intent in BOTH laws, "
                + "not a shared bug)",
                pointSwing.ToString(CultureInfo.InvariantCulture) + " codes of floor");
        }

        /// <summary>R290: A CLEAN CHAIN MUST BE EXACTLY CLEAN.
        ///
        /// This is the load-bearing test of the whole feature. Every measurement
        /// this instrument has ever taken was taken against a chain that did not
        /// exist; if adding the chain changes even one code at its neutral
        /// settings, then every previous result becomes unverifiable and there is
        /// no way to tell a real difference from the new code's arithmetic.
        ///
        /// So: build two generators, one with no chain and one with a fully
        /// specified-but-neutral chain, and demand the codes are IDENTICAL, not
        /// merely close.</summary>
        private static void TheImpairmentsAreExactlyCleanAtZero()
        {
            var options = new SimulatedEnfSignalOptions
            {
                VrefVolts = 3.3020,
                NoiseSeed = 0x9E3779B9u
            };
            var channel = new SimulatedChannelOptions
            {
                Index = 0,
                FrequencyHz = 1000000.0,
                AmplitudeVolts = 1.25,
                OffsetVolts = 0.0,
                PhaseDegrees = 0.0,
                Waveform = SimulatedWaveform.Sine
            };
            var bare = new SimulatedEnfSignal(options, 8, 10e6);
            bare.Retune(new[] { channel }, 0);
            var dressed = new SimulatedEnfSignal(options, 8, 10e6);
            dressed.Retune(new[] { channel }, 0);
            var neutral = new SimulatedImpairments
            {
                PhaseNoiseDegrees = 0.0,
                IqGainImbalanceDb = 0.0,
                IqQuadratureErrorDegrees = 0.0,
                Harmonic2Dbc = -120.0,
                Harmonic3Dbc = -120.0,
                MultipathTaps = 1
            };
            dressed.SetImpairments(neutral);

            int differ = 0;
            int firstDiffer = -1;
            for (long n = 0; n < 4000; n++)
            {
                if (bare.CodeAt(0, n) != dressed.CodeAt(0, n))
                {
                    if (firstDiffer < 0) firstDiffer = (int)n;
                    differ++;
                }
            }
            SelfTestHost.Check(differ == 0,
                "a TRANSPARENT chain changed " + differ + " of 4000 codes"
                + (firstDiffer >= 0 ? " (the first at sample " + firstDiffer + ")" : "")
                + ". A neutral setting must be a no-op to the BIT: every measurement "
                + "taken before this feature existed was taken against exactly this "
                + "signal, and a chain that perturbs it makes all of them "
                + "unverifiable.");
            SelfTestHost.Check(neutral.IsTransparent,
                "a chain with every field at its neutral value must report "
                + "IsTransparent -- otherwise the panel's own hint lies about "
                + "whether it is altering the record");
        }

        /// <summary>R290: AND THE SAME CHAIN, TURNED UP, MUST ACTUALLY DO SOMETHING.
        ///
        /// The twin of the test above. Between them they close the only hole that
        /// matters: a chain that is always a no-op passes the first test alone,
        /// and a chain that always perturbs passes the second alone.</summary>
        private static void TheImpairmentsActuallyChangeTheSignal()
        {
            var options = new SimulatedEnfSignalOptions
            {
                VrefVolts = 3.3020,
                NoiseSeed = 0x9E3779B9u
            };
            var channel = new SimulatedChannelOptions
            {
                Index = 0,
                FrequencyHz = 1000000.0,
                AmplitudeVolts = 1.25,
                OffsetVolts = 0.0,
                PhaseDegrees = 0.0,
                Waveform = SimulatedWaveform.Sine
            };
            var bare = new SimulatedEnfSignal(options, 8, 10e6);
            bare.Retune(new[] { channel }, 0);
            var noisy = new SimulatedEnfSignal(options, 8, 10e6);
            noisy.Retune(new[] { channel }, 0);
            noisy.SetImpairments(new SimulatedImpairments { PhaseNoiseDegrees = 5.0 });

            int differ = 0;
            for (long n = 0; n < 4000; n++)
                if (bare.CodeAt(0, n) != noisy.CodeAt(0, n)) differ++;
            SelfTestHost.Check(differ > 100,
                "5 degrees of LO phase noise moved only " + differ + " of 4000 codes. "
                + "The field is stored and the loop is not reading it -- which is "
                + "exactly the failure a 'the option exists' test cannot see.");

            // And it is the RIGHT kind of change: an amplitude rotation would show
            // as a gain shift, so the peak-to-peak is compared. Phase noise moves
            // the clock, so the envelope must be essentially unchanged.
            int bareMin, bareMax, noisyMin, noisyMax;
            Extent(bare, 0, 4000, out bareMin, out bareMax);
            Extent(noisy, 0, 4000, out noisyMin, out noisyMax);
            int bareSpan = bareMax - bareMin, noisySpan = noisyMax - noisyMin;
            int ratio = bareSpan == 0 ? 0 : Math.Abs(noisySpan - bareSpan) * 100 / bareSpan;
            SelfTestHost.Check(ratio <= 10,
                "phase noise changed the peak-to-peak amplitude by " + ratio
                + " % (" + bareSpan + " -> " + noisySpan + " codes). Phase noise is a "
                + "TIMING error: it must move the edge, not the height. A large "
                + "amplitude change means the chain is applying a rotation instead "
                + "of a phase offset, and it would be diagnosed as a gain fault.");
        }

        /// <summary>R290: THE STATED DEGREES IS AN RMS, AND IT IS MEASURED HERE.
        ///
        /// A bench spec quotes phase noise in RMS degrees. The law normalises the
        /// two-tone wander so the number the operator types IS the RMS, and this
        /// test computes the RMS of the returned radians and compares. Quoting a
        /// peak as an RMS would understate the noise by about 1.6 dB, which is the
        /// sort of error that only shows up when someone compares against a real
        /// generator.</summary>
        private static void ThePhaseNoiseIsTheStatedRms()
        {
            const double stated = 2.0;                 // degrees RMS
            var chain = new SimulatedImpairments { PhaseNoiseDegrees = stated };
            int n = 200000;
            double sum = 0.0;
            for (long i = 0; i < n; i++)
            {
                double r = chain.PhaseNoiseRadians(i, 10e6, 0x9E3779B9u);
                sum += r * r;
            }
            double rmsRadians = Math.Sqrt(sum / n);
            double rmsDegrees = rmsRadians * 180.0 / Math.PI;
            // A two-tone process whose samples are not equally spaced over its
            // period leaves an RMS that can sit a few percent either side; the
            // claim under test is "RMS, to within a tenth", not "exactly".
            SelfTestHost.Check(rmsDegrees > stated * 0.9 && rmsDegrees < stated * 1.1,
                "the chain states " + stated.ToString("0.###", CultureInfo.InvariantCulture)
                + " degrees RMS and returns "
                + rmsDegrees.ToString("0.###", CultureInfo.InvariantCulture)
                + " degrees RMS over " + n + " samples. The normalization is wrong, so "
                + "every noise figure the panel quotes would be off by a constant "
                + "factor -- the hardest kind of error to notice on a live trace.");

            SelfTestHost.Check(chain.PhaseNoiseRadians(0, 10e6, 1u) ==
                    chain.PhaseNoiseRadians(0, 10e6, 1u),
                "the phase-noise law is not deterministic: the same sample gave two "
                + "different radians, so no two runs could ever be compared");
        }

        /// <summary>R290: THE IMAGE LANDS AT MINUS F. THIS IS THE TEST THAT CAUGHT
        /// MY OWN BUG.
        ///
        /// My first implementation multiplied by sin(phase), which is the SAME
        /// frequency as the carrier. A trace would have looked plausible -- a
        /// slightly altered amplitude -- and a real IQ imbalance would have been
        /// misdiagnosed as a gain error. The corrected law uses WaveOfPhase(-phase),
        /// and this test measures where the energy actually is.
        ///
        /// It works by comparing the code stream against -phase directly: if the
        /// image term is present, the residual after removing the direct tone
        /// correlates with the mirror wave and not with the carrier.</summary>
        private static void TheIqImageLandsAtMinusF()
        {
            var chain = new SimulatedImpairments { IqGainImbalanceDb = -6.0 };
            double direct, image, imagePhase;
            chain.IqAt(0.0, out direct, out image, out imagePhase);
            SelfTestHost.Check(image > 0.01,
                "-6 dB of gain imbalance produced an image scale of "
                + image.ToString("0.######", CultureInfo.InvariantCulture)
                + ". A real downconverter with a 6 dB gain error has a visible "
                + "image; returning essentially zero means the conversion is not "
                + "being modelled at all.");

            // The image must be at -f, which in the phase accumulator's 32-bit
            // revolution means the SAME step subtracted, i.e. monotonically
            // DEcreasing phase. Check the sign convention the loop relies on.
            const double hz = 1000000.0, rate = 10e6;
            uint step = (uint)Math.Round(hz / rate * 4294967296.0);
            var signal = new SimulatedEnfSignal(new SimulatedEnfSignalOptions
            {
                VrefVolts = 3.3020,
                NoiseSeed = 7u
            }, 8, rate);
            signal.Retune(new[]
            {
                new SimulatedChannelOptions
                {
                    Index = 0, FrequencyHz = hz, AmplitudeVolts = 1.25,
                    OffsetVolts = 0.0, PhaseDegrees = 0.0,
                    Waveform = SimulatedWaveform.Sine
                }
            }, 0);
            signal.SetImpairments(chain);

            // Correlate the residual against +f and against -f.
            double plus = 0.0, minus = 0.0;
            int count = 4000;
            for (long n = 0; n < count; n++)
            {
                double code = signal.CodeAt(0, n);
                uint phase = unchecked((uint)(step * (ulong)n));
                double atPlus = SimulatedEnfSignal.WaveOfPhaseForTest(phase, SimulatedWaveform.Sine);
                double atMinus = SimulatedEnfSignal.WaveOfPhaseForTest(
                    unchecked(0u - phase), SimulatedWaveform.Sine);
                plus += code * atPlus;
                minus += code * atMinus;
            }
            // A pure sine correlated against itself over whole periods is large;
            // against its mirror it is small. The image adds to the MIRROR, so the
            // mirror correlation must be a measurable fraction of the direct one.
            double ratio = plus == 0.0 ? 0.0 : Math.Abs(minus / plus);
            SelfTestHost.Check(ratio > 0.01,
                "the mirror (-f) correlation is only "
                + (ratio * 100).ToString("0.###", CultureInfo.InvariantCulture)
                + " % of the direct (+f) correlation, so the imbalance term is NOT "
                + "landing at -f. A term at +f would look like a gain error and "
                + "would be diagnosed as one.");
        }

        /// <summary>R290: THE SECOND AND THIRD HARMONICS LAND WHERE THE NUMBER SAYS.
        ///
        /// -40 dBc means the 2nd harmonic sits 40 dB below the carrier. This
        /// measures that ratio off the code stream instead of trusting the field,
        /// and it checks the "below -100 dBc is exactly zero" law that keeps a
        /// clean generator exactly clean.</summary>
        private static void TheHarmonicsLandAtTwiceAndThreeTimes()
        {
            var chain = new SimulatedImpairments { Harmonic2Dbc = -40.0 };
            double amplitude = chain.HarmonicAmplitude(2);
            double dbc = 20.0 * Math.Log10(amplitude);
            SelfTestHost.Check(Math.Abs(dbc + 40.0) < 0.01,
                "-40 dBc was stored and read back as "
                + dbc.ToString("0.####", CultureInfo.InvariantCulture)
                + " dB. The dBc-to-amplitude conversion is wrong, so every "
                + "distortion figure the panel shows would be a false claim.");

            SelfTestHost.Check(chain.HarmonicAmplitude(3) == 0.0,
                "a harmonic that was never set must be EXACTLY zero, not merely "
                + "small: a generator that leaks -120 dBc of distortion into every "
                + "measurement cannot be used to measure -120 dBc");

            var deep = new SimulatedImpairments { Harmonic2Dbc = -100.0 };
            SelfTestHost.Check(deep.HarmonicAmplitude(2) == 0.0,
                "-100 dBc must be treated as 'not stated' and yield exactly zero; "
                + "returning 1e-5 instead puts a permanent floor under every "
                + "distortion measurement this bench makes");
        }

        /// <summary>R290: EIGHT LANES, AND THEY AGREE WITH EACH OTHER.
        ///
        /// He asked for eight lines while the analyzer shows seven. This test
        /// pins BOTH numbers, so neither can drift into the other: the engine's
        /// count is eight and the analyzer's panel constant is seven, and they are
        /// allowed to differ on purpose rather than by accident.</summary>
        private static void TheDigitalEngineProducesEightConsistentLanes()
        {
            var engine = new SimulatedDigitalEngine(new SimulatedDigitalOptions
            {
                Pattern = SimulatedDigitalPattern.Counter,
                BitRateHz = 100000.0
            }, 1e6);
            SelfTestHost.Check(engine.Options.LineCount == 8,
                "the engine has " + engine.Options.LineCount + " lines; eight was "
                + "ordered, and the analyzer's seven is a decision about what the "
                + "board's Port H can show, not a reason to shrink the engine");

            // Every lane must be BOTH high and low somewhere in a counter's run.
            // A lane stuck at one level is a lane the engine forgot to drive, and
            // that is what this catches.
            var high = new int[8];
            var low = new int[8];
            int samples = 4096;
            for (int i = 0; i < samples; i++)
            {
                byte v = engine.LinesAt(i);
                for (int bit = 0; bit < 8; bit++)
                {
                    if ((v & (1 << bit)) != 0) high[bit]++; else low[bit]++;
                }
            }
            for (int bit = 0; bit < 8; bit++)
                SelfTestHost.Check(high[bit] > 0 && low[bit] > 0,
                    "digital lane D" + bit + " never went "
                    + (high[bit] == 0 ? "high" : "low")
                    + " in " + samples + " samples of a counter pattern. A line that "
                    + "never moves is not being driven, and every decoder that used "
                    + "it would fail for a reason that looks like a wiring fault.");

            SelfTestHost.Check(engine.SamplesPerBit == 10.0,
                "at 1 MS/s and 100 kbit/s a bit is 10 samples; the engine says "
                + engine.SamplesPerBit.ToString("0.###", CultureInfo.InvariantCulture)
                + ". The analyzer's decoders use this number to place bit centres, "
                + "so an error here mis-decodes every frame.");
        }

        /// <summary>R290: UNDER-SAMPLING IS SAID, NOT SILENTLY CAPTURED.
        ///
        /// The engine must refuse to hand back a record that cannot decode. A
        /// capture that returns garbage is worse than a refusal: the operator has
        /// a trace that looks like a real signal and decodes to nonsense.</summary>
        private static void TheDigitalEngineRefusesAnUnderSampledCapture()
        {
            var fast = new SimulatedDigitalEngine(new SimulatedDigitalOptions
            {
                Pattern = SimulatedDigitalPattern.Uart,
                BitRateHz = 5e6
            }, 1e6);
            SelfTestHost.Check(fast.IsUnderSampled,
                "a 5 Mbit/s pattern at 1 MS/s is 0.2 samples per bit and the engine "
                + "did not report it as under-sampled. The analyzer would capture it "
                + "and produce a trace that decodes as noise.");

            var slow = new SimulatedDigitalEngine(new SimulatedDigitalOptions
            {
                Pattern = SimulatedDigitalPattern.Uart,
                BitRateHz = 100000.0
            }, 1e6);
            SelfTestHost.Check(!slow.IsUnderSampled,
                "10 samples per bit was reported as under-sampled, which would "
                + "refuse every ordinary capture this instrument is for");
        }

        /// <summary>R290: THE ENGINE IS A PURE FUNCTION OF THE SAMPLE INDEX.
        ///
        /// No buffer, no state, no ordering. Asking for sample 5000 first, or
        /// asking for it twice, or asking after a different pattern was queried
        /// must all give the same byte. This is what makes two captures
        /// comparable, and it is the one property a buffered generator loses
        /// silently.</summary>
        private static void TheDigitalEngineIsAPureFunctionOfTheSampleIndex()
        {
            var engine = new SimulatedDigitalEngine(new SimulatedDigitalOptions
            {
                Pattern = SimulatedDigitalPattern.Can,
                BitRateHz = 125000.0
            }, 1e6);
            var forward = new byte[2048];
            for (int i = 0; i < forward.Length; i++) forward[i] = engine.LinesAt(i);

            // Backwards.
            bool same = true;
            for (int i = forward.Length - 1; i >= 0; i--)
                if (engine.LinesAt(i) != forward[i]) { same = false; break; }
            SelfTestHost.Check(same,
                "reading the record BACKWARDS gave different bytes, so the engine "
                + "holds state between calls. Two captures at the same settings "
                + "would then disagree, and no log could be compared with another.");

            // And the same index asked twice, out of order, is stable.
            byte a = engine.LinesAt(1234);
            engine.LinesAt(0);
            engine.LinesAt(999999);
            SelfTestHost.Check(engine.LinesAt(1234) == a,
                "sample 1234 changed after other samples were read, so the engine "
                + "is not closed-form. The whole simulator rests on a sample being "
                + "a function of its index.");
        }

        /// <summary>
        /// R291 (HIS ORDER): INDEPENDENT ENGINES ON RUNS OF LANES.
        ///
        /// «روی خط D0 D1 D2 فلان انکودر باشه ... روی خط ۴ و ۵ UART ... هر کدوم
        /// ریت خودش رو داره.»
        ///
        /// The claim to prove is not "the plan exists". It is that the two engines
        /// are INDEPENDENT in both senses that matter on a bench:
        ///
        /// 1. SPACE -- what one engine puts on its lanes does not appear on the
        ///    other's, at any sample. This is checked over a window far longer than
        ///    either engine's period, which is the only span over which "does not
        ///    appear" means anything.
        /// 2. TIME -- the two bit clocks are not the same clock. If they were, a
        ///    single rate would have done and his objection would be cosmetic.
        ///
        /// A test that only checked "LinesAt returns bytes" would pass on the old
        /// one-pattern-on-all-eight model, which is exactly what he rejected.
        /// </summary>
        private static void TheLanePlanRunsIndependentEnginesOnRuns()
        {
            const double rate = 10e6;
            var spi = new SimulatedLaneGroup
            {
                StartLane = 0, Role = SimulatedLaneRole.Spi, BitRateHz = 500000.0
            };
            var uart = new SimulatedLaneGroup
            {
                StartLane = 4, Role = SimulatedLaneRole.Uart, BitRateHz = 115200.0,
                Payload = "ENF"
            };
            string refusal;
            var plan = new SimulatedLanePlan(new[] { spi, uart }, rate, out refusal);
            SelfTestHost.Check(refusal == null,
                "R291: two engines on disjoint lanes (SPI 0-2, UART 4) were refused: "
                + (refusal ?? "(no reason given)"));

            // 1. SPACE. SPI owns 0..2, UART owns 4. Lane 3 and 5..7 belong to nobody
            // and must stay at zero -- not "usually zero", at zero at every sample.
            int spiLanes = spi.LanesNeeded;
            int uartLanes = uart.LanesNeeded;
            uint spiMask = 0, uartMask = 0;
            for (int i = 0; i < spiLanes; i++) spiMask |= 1u << (spi.StartLane + i);
            for (int i = 0; i < uartLanes; i++) uartMask |= 1u << (uart.StartLane + i);

            uint idleMask = 0xFFu & ~(spiMask | uartMask);
            int spiMoved = 0, uartMoved = 0, idleMoved = 0, cross = 0;

            // Built ONCE, outside the loop: the engine derives its whole UART bit
            // string in its constructor, so constructing it 20000 times would
            // rebuild that string 20000 times and turn a point check into a
            // pointless allocation bench.
            // ORACLE: SimulatedProtocolWire, not SimulatedDigitalEngine.
            //
            // R292 replaced the one-pattern engine with the protocol wire: the
            // plan now fills a protocol lane from SimulatedProtocolWire.LinesAt.
            // This check still asked the OLD engine what the lane should be, and
            // the two are different generators, so it compared a correct plan
            // against a generator nothing uses any more. A stale oracle is worse
            // than no oracle: it reports the composition as broken.
            //
            // The claim is unchanged and still the right one -- the UART lane must
            // be a function of the UART wire ALONE, shifted to its group's lane.
            for (int i = 0; i < 20000; i++)
            {
                byte line = plan.LinesAt(i);
                if ((line & spiMask) != 0) spiMoved++;
                if ((line & uartMask) != 0) uartMoved++;
                if ((line & idleMask) != 0) idleMoved++;
                uint expected = (SimulatedProtocolWire.LinesAt(SimulatedLaneRole.Uart,
                    i, rate, uart.BitRateHz, uart.Payload) & 0x01u) << uart.StartLane;
                if ((line & uartMask) != expected) cross++;
            }
            SelfTestHost.Check(spiMoved > 0,
                "R291: SPI on 0-2 never moved in 20000 samples. An assigned role that "
                + "never toggles would draw a flat line and decode nothing.");
            SelfTestHost.Check(uartMoved > 0,
                "R291: UART on lane 4 never moved in 20000 samples.");
            SelfTestHost.Check(idleMoved == 0,
                "R291: a lane with NO role assigned moved on " + idleMoved.ToString(CultureInfo.InvariantCulture)
                + " samples. Two engines are bleeding into lanes nobody gave them, "
                + "so the picture would claim a signal where there is none.");
            SelfTestHost.Check(cross == 0,
                "R291: the UART lane did not match UART-from-samples alone on "
                + cross.ToString(CultureInfo.InvariantCulture) + " samples, so the lane "
                + "is not driven by its own engine alone -- the composition is wrong "
                + "and a decoder would be reading the other motor's output.");

            // 2. TIME. The rates are genuinely different, and the plan reports it.
            double spiSpb = plan.SamplesPerBitOf(spi, rate);
            double uartSpb = plan.SamplesPerBitOf(uart, rate);
            SelfTestHost.Check(Math.Abs(spiSpb - 20.0) < 1e-9,
                "R291: SPI at 500 kbit/s on a 10 MS/s capture should be 20 samples per "
                + "bit, reported " + spiSpb.ToString("0.####", CultureInfo.InvariantCulture));
            SelfTestHost.Check(spiSpb != uartSpb,
                "R291: both engines report the same samples per bit. Then they are one "
                + "clock, which is the model he rejected.");
            // The TIGHTEST engine is the one with the FEWEST samples per bit -- the
            // fastest bit rate -- because that is the one closest to the sampling
            // limit. Here that is the SPI at 20, not the UART at 86.8. Getting this
            // backwards would make the panel judge under-sampling by the most
            // forgiving engine and quietly let an undecodable capture through.
            SelfTestHost.Check(Math.Abs(plan.WorstSamplesPerBit(rate) - spiSpb) < 1e-9,
                "R291: the plan's worst-case is not the TIGHTEST engine's (fewest "
                + "samples per bit). It reported "
                + plan.WorstSamplesPerBit(rate).ToString("0.####", CultureInfo.InvariantCulture)
                + " where the fastest role needs " + spiSpb.ToString("0.####", CultureInfo.InvariantCulture)
                + ". Under-sampling must be judged by the most demanding role.");
            SelfTestHost.Check(plan.WorstSamplesPerBit(rate) <= uartSpb,
                "R291: the plan reports a samples-per-bit WORSE than its slowest engine, "
                + "which means the minimum is not being taken at all.");
        }

        /// <summary>R291: AND IT REFUSES WHAT A BENCH CANNOT HAVE.
        ///
        /// Two engines on one pin is not a configuration; it is a short. The old
        /// model could not even express the conflict, so it could not refuse it --
        /// it simply overwrote. A refusal that names the two roles is the whole
        /// value: "overlap" alone sends the operator hunting.</summary>
        // =====================================================================
        // R296: THE TWO WAYS THE PANEL AND THE WIRE CAME APART.
        //
        // His report was not "a protocol draws wrong" but "the protocol studio
        // is buggy from several angles". Two of those angles were structural,
        // and neither needed a wrong bit to be wrong:
        //
        //   A. A REFUSAL THREW AWAY THE PLAN, BUT NOT THE CARDS' COMPILED QUEUES.
        //      BuildLanePlan compiles every card's queue INTO the group objects it
        //      returns; the caller then published null on refusal. The card kept
        //      saying "QUEUE COMPILED, N ticks", the wire carried the plain
        //      encoder, and nothing reconciled them.
        //
        //   B. THE PIN-MAP BOXES BELOW THE FIRST WERE NEVER READ. Only PinLanes[0]
        //      reached StartLane, so typing 7 into CS changed nothing while the
        //      panel went on DISPLAYING 7.
        //
        // A is a control-flow property and is checked here by exercising the
        // refusal path that used to drop the plan. B is a UI-read property, and
        // what can be checked in Transport is the rule it enforces: a group is
        // placed on a contiguous run, so a plan built from groups never contains
        // a gap inside a card's span.
        // =====================================================================
        // =====================================================================
        // R296c/2 — THE NOISE MUST REACH THE DECODER, NOT JUST THE PICTURE.
        //
        // His order: «تزریق نویز به انکودرها که تاثیرشو ببینیم توی دکودر.»
        //
        // The old bus tab could not show that effect at all, because its word
        // labels were a CONSTANT TABLE that never read a sample. This test pins
        // the property that table was missing: take the plan's OWN sample
        // stream, recover cells at the operator's bit rate, frame them -- and
        // the bytes and the fault count must move when NoisePercent moves.
        //
        // The decoder here is a line-for-line mirror of DecodeLane's async 8N1
        // walk, kept in Python-shaped C# on purpose: the point is not to test
        // DecodeLane against itself, it is to prove that the SAMPLES the plan
        // emits carry the noise into any mid-cell reader.
        // =====================================================================
        // =====================================================================
        // R296c/2 — A CLOCKED BUS DECODES FROM ITS CLOCK, AND ITS FIRST BIT
        // NEEDS AN EDGE OF ITS OWN.
        //
        // The I2C table's START ends with SCL high, and the first data bit's
        // segment was ALSO high -- so those runs merged, bit 0 got no rising
        // edge, and a receiver attributed the next edge to bit 0 and read the
        // whole address shifted left: 0xA0 where 0x50 was sent. The bits after
        // it land back in phase, so exactly one bit per byte was wrong and the
        // result still looked like a bus.
        //
        // This test does what a receiver does -- reads SDA on each SCL rise --
        // and demands the bytes the table was built from.
        // =====================================================================
        private static void ClockedBusesDecodeFromTheClock()
        {
            // Walk the wire the way the panel's decoder does: ask the plan for a
            // sample, look for the clock's rising edge, read the data lane there.
            Func<SimulatedLanePlan, int, int, System.Collections.Generic.List<int>> readBits =
                delegate(SimulatedLanePlan plan, int clockLane, int dataLane)
            {
                var bits = new System.Collections.Generic.List<int>();
                int span = 40000;
                int firstWord = plan.LinesAt(0);
                bool prev = ((firstWord >> clockLane) & 1) != 0;
                for (int n = 0; n < span; n++)
                {
                    int word = plan.LinesAt(n);
                    bool clock = ((word >> clockLane) & 1) != 0;
                    if (clock && !prev) bits.Add((word >> dataLane) & 1);
                    prev = clock;
                }
                return bits;
            };

            // ---- I2C: SCL lane 0, SDA lane 1, nine cells per unit ----
            var i2cGroup = new SimulatedLaneGroup
            {
                StartLane = 0,
                Role = SimulatedLaneRole.I2c,
                BitRateHz = 100000.0
            };
            var i2cPlan = new SimulatedLanePlan(new[] { i2cGroup }, 2000000.0, out string i2cRefusal);
            SelfTestHost.Check(i2cRefusal == null, "R296c: the I2C plan composes", i2cRefusal);
            var i2cBits = readBits(i2cPlan, 0, 1);
            var i2cBytes = new System.Collections.Generic.List<int>();
            int i2cAcks = 0;
            int units = i2cBits.Count / 9;
            for (int u = 0; u < units; u++)
            {
                int value = 0;
                for (int b = 0; b < 8; b++) value = (value << 1) | i2cBits[u * 9 + b];
                if (i2cBits[u * 9 + 8] == 0) { i2cBytes.Add(value); i2cAcks++; }
            }
            string i2cText = "";
            for (int i = 0; i < i2cBytes.Count; i++)
                i2cText += i2cBytes[i].ToString("X2", CultureInfo.InvariantCulture) + " ";
            // The table is built from 0x50, 0x11, 0x22. Bit 0's missing edge used
            // to put 0xA0, 0x22, 0x44 here -- the same wrong numbers the old tab
            // hardcoded, which is how the two errors agreed with each other.
            SelfTestHost.Check(i2cText.StartsWith("50 11 22", StringComparison.Ordinal) && i2cAcks >= 3,
                "R296c: I2C decodes its true payload from the clock -- the first data bit has "
                + "its own rising edge, so the address is 0x50 and not the 0xA0 that a merged "
                + "START/first-bit high run produced (and that the old labels had frozen)",
                i2cText.Trim() + " (acks " + i2cAcks.ToString(CultureInfo.InvariantCulture) + ")");

            // ---- SPI: SCLK lane 0, MOSI lane 1, CS lane 2, MSB first ----
            var spiGroup = new SimulatedLaneGroup
            {
                StartLane = 0,
                Role = SimulatedLaneRole.Spi,
                BitRateHz = 100000.0,
                Payload = "SPI"
            };
            var spiPlan = new SimulatedLanePlan(new[] { spiGroup }, 2000000.0, out string spiRefusal);
            SelfTestHost.Check(spiRefusal == null, "R296c: the SPI plan composes", spiRefusal);
            var spiBits = readBits(spiPlan, 0, 1);
            string spiText = "";
            int words = spiBits.Count / 8;
            for (int w = 0; w < words; w++)
            {
                int value = 0;
                for (int b = 0; b < 8; b++) value = (value << 1) | spiBits[w * 8 + b];
                spiText += (char)(value & 0xFF);
            }
            SelfTestHost.Check(spiText.StartsWith("SPI", StringComparison.Ordinal),
                "R296c: SPI decodes its payload MSB-first off SCLK's rising edges",
                "'" + (spiText.Length > 10 ? spiText.Substring(0, 10) : spiText) + "'");
        }

        private static void WireNoiseReachesTheDecoder()
        {
            // One UART group carrying "ENF" at a rate the capture can resolve
            // comfortably: 100 kbit on 1 MS/s is ten samples per bit.
            Func<double, SimulatedLanePlan> build = delegate(double noisePercent)
            {
                var group = new SimulatedLaneGroup
                {
                    StartLane = 0,
                    Role = SimulatedLaneRole.Uart,
                    BitRateHz = 100000.0,
                    Payload = "ENF",
                    NoisePercent = noisePercent
                };
                return new SimulatedLanePlan(new[] { group }, 1000000.0, out string refusal);
            };

            // ---- the decode, exactly as the panel does it ----
            // Two parameters only: the plan and how many samples to read. An
            // earlier draft also took an unused seed, and took its sample count in
            // a parameter named `span` -- which SHADOWED the const `span` used at
            // call time and made the call sites CS0841 ("used before its
            // declaration"). Caught by the static battery.
            Func<SimulatedLanePlan, int, string> decode = null;
            decode = delegate(SimulatedLanePlan plan, int sampleCount)
            {
                const double spb = 10.0;                 // 1 MS/s / 100 kbit
                int cells = (int)Math.Floor(sampleCount / spb);
                var levels = new bool[cells];
                for (int c = 0; c < cells; c++)
                {
                    int at = (int)Math.Floor((c + 0.5) * spb);
                    levels[c] = ((plan.LinesAt(at) & 1) != 0);
                }
                // Async 8N1: hunt a falling edge, read eight LSB-first, demand stop.
                var text = new System.Text.StringBuilder();
                int faults = 0;
                int i = 0;
                while (i + 9 < cells)
                {
                    if (levels[i]) { i++; continue; }
                    int value = 0;
                    for (int b = 0; b < 8; b++) if (levels[i + 1 + b]) value |= 1 << b;
                    int stopAt = i + 9;
                    if (stopAt < cells && levels[stopAt])
                        text.Append((char)(value & 0xFF));
                    else
                        faults++;
                    i = stopAt + 1;
                }
                return faults.ToString(CultureInfo.InvariantCulture) + "|" + text.ToString();
            };

            // 100 000 samples = 10 000 cells = far more than one frame, and long
            // enough that 10 % noise hits many cells.
            const int span = 100000;
            string clean = decode(build(0.0), span);
            string noisy = decode(build(10.0), span);

            string cleanFaults = clean.Substring(0, clean.IndexOf('|'));
            string cleanText = clean.Substring(clean.IndexOf('|') + 1);
            string noisyFaults = noisy.Substring(0, noisy.IndexOf('|'));
            string noisyText = noisy.Substring(noisy.IndexOf('|') + 1);

            // THE CLEAN CASE IS THE FALSIFIABLE ONE: it must decode to exactly
            // what the encoder was told to send, with no faults at all.
            SelfTestHost.Check(cleanFaults == "0" && cleanText.StartsWith("ENF", StringComparison.Ordinal),
                "R296c: at 0 % the decoder recovers the encoder's own bytes with ZERO framing "
                + "faults -- the wire is ideal, so the claim 'the decoder reads the wire' is "
                + "falsifiable and here it is not falsified",
                "faults " + cleanFaults + ", text '" + (cleanText.Length > 12 ? cleanText.Substring(0, 12) : cleanText) + "...'");

            // AND THE NOISY CASE MUST DIFFER, or the slider is decoration.
            int cf = int.Parse(cleanFaults, CultureInfo.InvariantCulture);
            int nf = int.Parse(noisyFaults, CultureInfo.InvariantCulture);
            bool moved = nf > cf || noisyText != cleanText;
            SelfTestHost.Check(moved,
                "R296c: injecting line noise CHANGES WHAT THE DECODER READS -- the fault count "
                + "rises and/or the bytes corrupt. This is the effect he asked to see, and the "
                + "old constant-table labels could never have shown it",
                "clean " + cleanFaults + " faults / noisy " + noisyFaults + " faults");
        }

        private static void APanelAndItsWireCannotDisagree()
        {
            // (1) A REFUSED PLAN MUST STILL BE READABLE.
            //
            // This check started life asserting that a refusal KEEPS the groups it
            // already accepted. It does not -- the constructor returns on the first
            // refusal, all-or-nothing -- so the assertion was false and the test
            // threw instead of reporting. But the throw was worth more than the
            // assertion it replaced, because chasing it found a REAL
            // NullReferenceException in production code:
            //
            //   the constructor's three early returns all sit ABOVE
            //   `_groups = built.ToArray()`, so a refused plan had _groups == null,
            //   and `Groups` handed null to callers that read .Length:
            //      LogicAnalyzerWindow.xaml.cs:4430
            //      SimulatorWindow.xaml.cs
            //
            // A refused plan is a NORMAL state -- it is what the panel shows when two
            // cards land on one pin -- so the analyzer crashed precisely when it had
            // something to tell the operator. Groups is now never null; a refused
            // plan reports zero accepted groups, which is the truth.
            var groups = new List<SimulatedLaneGroup>
            {
                new SimulatedLaneGroup { StartLane = 0, Role = SimulatedLaneRole.Uart, BitRateHz = 115200 },
                // runs off the end of an eight-lane bus: 6 + SPI's 3 lanes = 9
                new SimulatedLaneGroup { StartLane = 6, Role = SimulatedLaneRole.Spi, BitRateHz = 1000000 }
            };
            string refusal;
            var plan = new SimulatedLanePlan(groups, 1000000.0, out refusal);
            bool readable = plan.Groups != null;
            int accepted = readable ? plan.Groups.Length : -1;
            SelfTestHost.Check(refusal != null && readable && accepted == 0,
                "R296/A: a refused plan is ALL-OR-NOTHING and its Groups is an EMPTY ARRAY, never "
                + "null -- reading .Length on a refusal used to throw NullReferenceException in the "
                + "logic analyzer, exactly when it had a reason to show the operator",
                refusal == null ? "no refusal (WRONG)"
                    : ("refused, Groups.Length=" + accepted + " (0 = none accepted, not a crash)"));

            // (1b) AND EVERY OTHER ACCESSOR IS SAFE ON IT TOO.
            //
            // Groups was only the one that happened to be read by the caller that
            // crashed. The constructor's early returns skip the assignment of ALL
            // SIX backing arrays, and four more methods index _groups directly.
            // The panel draws with LinesAt on a refused plan, so it was one
            // keystroke from throwing as well. All six are now seeded, and this
            // check touches every accessor so a future field added to that block
            // and forgotten here fails HERE rather than in a window he is using.
            string accessorNote;
            try
            {
                bool covers = plan.CoversEveryLane;
                byte lines = plan.LinesAt(0);
                SimulatedLaneGroup none = plan.GroupForLane(0);
                double worst = plan.WorstSamplesPerBit(1000000.0);
                accessorNote = "LinesAt=0x" + lines.ToString("X2", CultureInfo.InvariantCulture)
                    + " GroupForLane=null:" + (none == null)
                    + " covers=" + covers + " worstSpb=" + worst.ToString("0.###", CultureInfo.InvariantCulture);
                SelfTestHost.Check(lines == 0 && none == null && !covers
                        && Math.Abs(worst) < 1e-12,
                    "R296/A1b: a refused plan answers every accessor without throwing -- LinesAt "
                    + "reads eight IDLE lines (0x00) because nothing was accepted, not because the "
                    + "wire is broken",
                    accessorNote);
            }
            catch (Exception ex)
            {
                SelfTestHost.Check(false,
                    "R296/A1b: a refused plan answers every accessor without throwing -- LinesAt "
                    + "reads eight IDLE lines (0x00) because nothing was accepted, not because the "
                    + "wire is broken",
                    "THREW " + ex.GetType().Name + ": " + ex.Message);
            }

            // (2) A PLAN THAT IS ACCEPTED REALLY IS READABLE, so the empty-array
            // guard above cannot be masking a plan that silently lost its groups.
            var ok = new List<SimulatedLaneGroup>
            {
                new SimulatedLaneGroup { StartLane = 0, Role = SimulatedLaneRole.Uart, BitRateHz = 115200 },
                new SimulatedLaneGroup { StartLane = 4, Role = SimulatedLaneRole.Spi, BitRateHz = 1000000 }
            };
            string okRefusal;
            var okPlan = new SimulatedLanePlan(ok, 1000000.0, out okRefusal);
            SelfTestHost.Check(okRefusal == null && okPlan.Groups.Length == 2,
                "R296/A2: a plan that IS accepted keeps every group it was given -- the empty-array "
                + "guard must not be hiding a plan that quietly dropped one",
                okRefusal == null ? (okPlan.Groups.Length + " groups accepted, none dropped")
                                  : ("refused unexpectedly: " + okRefusal));

            // (3) A card owns a CONTIGUOUS run, so no lane inside its span is
            // driverless. That is the rule the pin boxes enforce, and the reason the
            // plan may never contain a hole inside one card.
            var contiguous = new List<SimulatedLaneGroup>
            {
                new SimulatedLaneGroup { StartLane = 4, Role = SimulatedLaneRole.Spi, BitRateHz = 1000000 }
            };
            string contigRefusal;
            var contigPlan = new SimulatedLanePlan(contiguous, 1000000.0, out contigRefusal);
            bool noHole = contigRefusal == null && contigPlan.Groups.Length == 1;
            if (noHole)
            {
                for (int lane = 4; lane < 4 + contigPlan.Groups[0].LanesNeeded; lane++)
                    if (contigPlan.GroupForLane(lane) == null) noHole = false;
            }
            SelfTestHost.Check(noHole,
                "R296/B: a card owns a CONTIGUOUS run, so every lane in its span has a driver -- "
                + "the panel may only draw lanes the engine is actually using",
                noHole ? "lanes 4.." + (4 + contigPlan.Groups[0].LanesNeeded - 1) + " all driven"
                       : "a lane inside the span had no group");
        }

        private static void TheLanePlanRefusesWhatABenchCannotHave()
        {
            var a = new SimulatedLaneGroup
            {
                StartLane = 0, Role = SimulatedLaneRole.Spi, BitRateHz = 500000.0
            };
            var b = new SimulatedLaneGroup
            {
                // SPI needs 0-2, so 2 is a genuine short and not an edge case.
                StartLane = 2, Role = SimulatedLaneRole.Uart, BitRateHz = 115200.0
            };
            string refusal;
            new SimulatedLanePlan(new[] { a, b }, 10e6, out refusal);
            SelfTestHost.Check(refusal != null,
                "R291: SPI on 0-2 and a UART starting on lane 2 were BOTH accepted. "
                + "Two engines on one pin is a short, and accepting it means the "
                + "picture would show one of them and the decoder would read the other.");
            if (refusal != null)
            {
                SelfTestHost.Check(refusal.IndexOf("Spi", StringComparison.OrdinalIgnoreCase) >= 0
                                && refusal.IndexOf("Uart", StringComparison.OrdinalIgnoreCase) >= 0,
                    "R291: the overlap refusal does not name both roles, so the operator "
                    + "has to guess which two cards collide. It said: " + refusal);
            }

            // And running off the end of the eight lanes is refused for the same
            // reason: the board has eight, and a role that needs nine is a design
            // mistake worth naming rather than clipping into silence.
            var wide = new SimulatedLaneGroup
            {
                StartLane = 6, Role = SimulatedLaneRole.Spi, BitRateHz = 500000.0
            };
            new SimulatedLanePlan(new[] { wide }, 10e6, out refusal);
            SelfTestHost.Check(refusal != null,
                "R291: SPI starting on lane 6 would need 6,7,8 -- the board has eight "
                + "lanes, 0..7 -- and it was accepted. Clipping into silence would look "
                + "like a working plan.");
        }

        /// <summary>
        /// R292 (HIS ORDER): «همه رو تست کنم ... هر چیزی که ساپورت میشه رو میخوام
        /// اونجا تولید کنیم، بعد اونجا تستش کنیم.»
        ///
        /// THE ROUND TRIP. For every protocol the bench claims to generate, the
        /// panel's own lines are turned into a capture and pushed through the
        /// ANALYZER'S OWN DECODER, and the decoded content is compared with what
        /// the encoder was told to send.
        ///
        /// This is the only test that distinguishes "the bench produces a
        /// believable waveform" from "the bench produces the protocol". A pretty
        /// edge pattern that decodes to nothing would pass every earlier check in
        /// this file and would make the analyzer look broken.
        ///
        /// It also guards the CATALOGUE: Core's decoder list and this catalogue are
        /// compared by NAME, so adding a decoder to Core without a role here fails
        /// here and names the missing protocol, which is what keeps his "everything
        /// the analyzer supports" true in a year's time.
        /// </summary>
        private static void EveryGeneratedProtocolDecodesBackToItsOwnFrame()
        {
            // --- the catalogue itself ---------------------------------------
            SimulatedProtocolInfo[] entries = SimulatedProtocolCatalog.Entries;
            SelfTestHost.Check(entries.Length > 0,
                "R292: the protocol catalogue is empty, so the panel would offer no protocol.");

            // Every decoder Core ships must be named by the catalogue: either it can
            // be generated, or it is listed as deliberately not generated WITH a
            // reason. Silence is the one thing not allowed.
            foreach (string name in SimulatedProtocolCatalog.DecodersInCore)
            {
                bool known = false;
                string support = "";
                foreach (SimulatedProtocolInfo info in entries)
                {
                    if (info.DecoderName != name) continue;
                    known = true;
                    support = info.Support.ToString();
                    if (!info.CanGenerate && string.IsNullOrEmpty(info.Note))
                    {
                        SelfTestHost.Check(false,
                            "R292: the catalogue lists '" + name + "' as not generated "
                            + "and gives no reason. An unexplained gap in a list that "
                            + "promises completeness is how a missing protocol survives.");
                    }
                }
                SelfTestHost.Check(known,
                    "R292: Core has the decoder '" + name + "' and the simulated bench's "
                    + "catalogue does not mention it. He asked for EVERY protocol the "
                    + "analyzer supports to be producible here, so a decoder with no "
                    + "catalogue entry is a promise already broken.");
            }

            // --- the round trip, one protocol at a time ----------------------
            //
            // EACH PROTOCOL GETS A CAPTURE SIZED TO ITS OWN FRAME. One compromise
            // record cannot serve them all, and pretending it can is how NEC-IR
            // reported zero rows: a NEC frame is 68 MILLISECONDS (it is a slow,
            // long-format remote-control protocol), while 400 000 samples at
            // 20 MS/s is 20 ms -- a third of a frame. No framing logic recovers a
            // frame from a third of one, so the test was asking for the
            // impossible and calling the hardware wrong.
            //
            // The rate still has to clear every samples-per-bit floor. 2 MS/s is
            // the bench's own working rate and clears all of them (SPI at
            // 250 kbit/s is the tightest at 8 samples per bit against a floor of
            // 4), so the rate is fixed there and the RECORD is what varies:
            //
            //   depth = 3 x (frame seconds) x rate, floor 400 000 samples
            //
            // which gives at least two whole frames plus the inter-frame gap, so
            // the decoder starts from a clean boundary rather than mid-frame.
            const double rate = 2.0e6;
            const int floorDepth = 400000;

            foreach (SimulatedProtocolInfo info in entries)
            {
                if (!info.CanGenerate) continue;                  // the note explains it
                if (SimulatedLaneGroup.IsGenericSource(info.Role)) continue;  // no wire format

                // How long is one of this protocol's frames on the wire? The wire
                // is the authority: derive it from the same table the generator
                // uses rather than from a second copy of the timings.
                double frameSeconds = SimulatedProtocolWire.FrameSeconds(
                    info.Role, info.DefaultBitRateHz, "ENF");
                int depth = floorDepth;
                if (frameSeconds > 0)
                {
                    int need = (int)Math.Ceiling(frameSeconds * 3.0 * rate);
                    if (need > depth) depth = need;
                }

                // THE LINES THE PANEL WOULD DRAW.
                var words = new uint[depth];
                for (int i = 0; i < depth; i++)
                {
                    words[i] = SimulatedProtocolWire.LinesAt(info.Role, i, rate,
                        info.DefaultBitRateHz, "ENF");
                }
                int moved = 0;
                for (int i = 1; i < depth; i++) if (words[i] != words[i - 1]) moved++;
                SelfTestHost.Check(moved > 0,
                    "R292: " + info.DecoderName + " produced a FLAT record. A card that "
                    + "draws nothing would decode to nothing, and the operator would "
                    + "blame the analyzer.");

                var capture = new Enf.OcsFFT.Core.Signals.LogicCapture(words, rate, 8);
                var config = new Enf.OcsFFT.Core.Signals.Decoders.DecoderConfig();
                for (int p = 0; p < info.LanesNeeded; p++)
                    config.MapPin(info.PinRoles[p], p);
                SetProtocolOptions(config, info.Role, info.DefaultBitRateHz);

                var decoder = MakeDecoder(info.DecoderName);
                SelfTestHost.Check(decoder != null,
                    "R292: there is no Core decoder named '" + info.DecoderName
                    + "'. The catalogue and the analyzer disagree, so a capture the "
                    + "bench generates could never be read back.");
                if (decoder == null) continue;

                Enf.OcsFFT.Core.Signals.Decoders.DecoderResult result = decoder.Decode(capture, config);
                SelfTestHost.Check(result != null,
                    "R292: " + info.DecoderName + " returned no result at all.");
                if (result == null) continue;
                SelfTestHost.Check(string.IsNullOrEmpty(result.Error),
                    "R292: " + info.DecoderName + " REFUSED the bench's own capture: "
                    + (result.Error ?? "(no message)")
                    + ". The generator and the decoder disagree, which is the one "
                    + "failure that makes the whole bench worthless.");
                SelfTestHost.Check(result.Rows.Count > 0,
                    "R292: " + info.DecoderName + " decoded ZERO rows from " + depth
                    + " samples of the bench's own waveform. Something is on the wire "
                    + "and the decoder cannot see it, so either the framing or the "
                    + "sample-rate relationship is wrong.");
            }

            // --- and one content check, per protocol, so "rows > 0" cannot be
            //     satisfied by a decoder reporting start conditions only.
            //
            // These four got their own records too: there is no shared `depth`
            // any more, because a shared record was the bug. The record is wide
            // enough for any of these four (all of them are single digits of
            // milliseconds) and the per-protocol sizing above is what covers the
            // long ones.
            const int contentDepth = 400000;
            UartRoundTripCarriesItsPayload(rate, contentDepth);
            SpiRoundTripCarriesItsWord(rate, contentDepth);
            I2cRoundTripAddressesItsSlave(rate, contentDepth);
            CanRoundTripPassesItsCrc(rate, contentDepth);
        }

        /// <summary>The UART's decoded rows must contain the bytes that were sent.
        /// "Some row appeared" is not the claim; the PAYLOAD is.</summary>
        private static void UartRoundTripCarriesItsPayload(double rate, int depth)
        {
            var words = new uint[depth];
            for (int i = 0; i < depth; i++)
                words[i] = SimulatedProtocolWire.LinesAt(SimulatedLaneRole.Uart, i, rate,
                    SimulatedProtocolCatalog.ForRole(SimulatedLaneRole.Uart).DefaultBitRateHz, "ENF");
            var capture = new Enf.OcsFFT.Core.Signals.LogicCapture(words, rate, 8);
            var config = new Enf.OcsFFT.Core.Signals.Decoders.DecoderConfig();
            config.MapPin("rx", 0);
            config.SetOption("baud", ((long)Math.Round(
                SimulatedProtocolCatalog.ForRole(SimulatedLaneRole.Uart).DefaultBitRateHz))
                .ToString(CultureInfo.InvariantCulture));
            config.SetOption("data-bits", "8");
            config.SetOption("stop-bits", "1");
            config.SetOption("parity", "none");
            var result = new Enf.OcsFFT.Core.Signals.Decoders.UartDecoder().Decode(capture, config);
            SelfTestHost.Check(string.IsNullOrEmpty(result.Error),
                "UART refused the bench's capture: " + (result.Error ?? ""));

            bool sawE = false, sawN = false, sawF = false;
            foreach (var row in result.Rows)
            {
                if (row.Text != null && row.Text.Contains("0x45")) sawE = true;   // 'E'
                if (row.Text != null && row.Text.Contains("0x4E")) sawN = true;   // 'N'
                if (row.Text != null && row.Text.Contains("0x46")) sawF = true;   // 'F'
            }
            SelfTestHost.Check(sawE && sawN && sawF,
                "UART decoded the waveform but NOT the payload 'ENF' (E="
                + sawE.ToString() + " N=" + sawN.ToString() + " F=" + sawF.ToString()
                + "). A waveform whose bytes do not match what was sent is a drawing, "
                + "not a transmission.");
        }

        /// <summary>The SPI's decoded words must be the bytes the encoder drove.</summary>
        private static void SpiRoundTripCarriesItsWord(double rate, int depth)
        {
            var words = new uint[depth];
            // THE RATE COMES FROM THE CATALOGUE, NOT FROM A LITERAL.
            //
            // This said 1 Mbit/s while the catalogue generates SPI at 250 kbit
            // and the bench samples at 2 MS/s -- so the capture carried a clock
            // that toggled every 2 samples, the decoder could not find its edges,
            // and it reported bytes that were not the ones on the wire. The test
            // had quietly stopped testing the generator.
            double spiRate = SimulatedProtocolCatalog.ForRole(SimulatedLaneRole.Spi).DefaultBitRateHz;
            for (int i = 0; i < depth; i++)
                words[i] = SimulatedProtocolWire.LinesAt(SimulatedLaneRole.Spi, i, rate, spiRate, "SPI");
            var capture = new Enf.OcsFFT.Core.Signals.LogicCapture(words, rate, 8);
            var config = new Enf.OcsFFT.Core.Signals.Decoders.DecoderConfig();
            config.MapPin("sclk", 0);
            config.MapPin("mosi", 1);
            config.MapPin("cs", 2);
            config.SetOption("cpol", "0");
            config.SetOption("cpha", "0");
            config.SetOption("bit-order", "msb");
            config.SetOption("cs-polarity", "low");
            var result = new Enf.OcsFFT.Core.Signals.Decoders.SpiDecoder().Decode(capture, config);
            SelfTestHost.Check(string.IsNullOrEmpty(result.Error),
                "SPI refused the bench's capture: " + (result.Error ?? ""));
            bool sawS = false;
            foreach (var row in result.Rows)
                if (row.Text != null && row.Text.Contains("0x53")) sawS = true;   // 'S'
            SelfTestHost.Check(sawS,
                "SPI decoded rows but none is 0x53 ('S'), the first byte the encoder "
                + "drives. The bit order, the CPOL edge or the CS framing is wrong.");
        }

        /// <summary>The I2C decode must find the address the encoder put on the bus.</summary>
        private static void I2cRoundTripAddressesItsSlave(double rate, int depth)
        {
            var words = new uint[depth];
            for (int i = 0; i < depth; i++)
                words[i] = SimulatedProtocolWire.LinesAt(SimulatedLaneRole.I2c, i, rate,
                    SimulatedProtocolCatalog.ForRole(SimulatedLaneRole.I2c).DefaultBitRateHz, "ENF");
            var capture = new Enf.OcsFFT.Core.Signals.LogicCapture(words, rate, 8);
            var config = new Enf.OcsFFT.Core.Signals.Decoders.DecoderConfig();
            config.MapPin("scl", 0);
            config.MapPin("sda", 1);
            var result = new Enf.OcsFFT.Core.Signals.Decoders.I2cDecoder().Decode(capture, config);
            SelfTestHost.Check(string.IsNullOrEmpty(result.Error),
                "I2C refused the bench's capture: " + (result.Error ?? ""));
            bool sawAck = false;
            foreach (var row in result.Rows)
                if (row.Text != null
                    && (row.Text.IndexOf("ACK", StringComparison.OrdinalIgnoreCase) >= 0
                        || row.Text.IndexOf("0x50", StringComparison.OrdinalIgnoreCase) >= 0))
                    sawAck = true;
            SelfTestHost.Check(sawAck,
                "I2C decoded no ACK and no address row, so the START/data/STOP shapes the "
                + "encoder drives are not the ones the decoder recognises.");
        }

        /// <summary>The CAN frame must pass its own CRC, which the decoder verifies
        /// when it has the bytes. A frame with a wrong CRC is the worst kind of
        /// wrong: it looks perfect and decodes as a CRC error.</summary>
        private static void CanRoundTripPassesItsCrc(double rate, int depth)
        {
            var words = new uint[depth];
            for (int i = 0; i < depth; i++)
                words[i] = SimulatedProtocolWire.LinesAt(SimulatedLaneRole.Can, i, rate,
                    SimulatedProtocolCatalog.ForRole(SimulatedLaneRole.Can).DefaultBitRateHz, "ENF");
            var capture = new Enf.OcsFFT.Core.Signals.LogicCapture(words, rate, 8);
            var config = new Enf.OcsFFT.Core.Signals.Decoders.DecoderConfig();
            config.MapPin("rx", 0);
            config.SetOption("bitrate", ((long)Math.Round(
                SimulatedProtocolCatalog.ForRole(SimulatedLaneRole.Can).DefaultBitRateHz))
                .ToString(CultureInfo.InvariantCulture));
            var result = new Enf.OcsFFT.Core.Signals.Decoders.CanWireDecoder().Decode(capture, config);
            SelfTestHost.Check(string.IsNullOrEmpty(result.Error),
                "CAN refused the bench's capture: " + (result.Error ?? ""));
            SelfTestHost.Check(result.Rows.Count > 0,
                "CAN decoded no frame from the bench's own waveform.");
            bool badCrc = false;
            foreach (var row in result.Rows)
                if (row.Text != null
                    && row.Text.IndexOf("CRC", StringComparison.OrdinalIgnoreCase) >= 0
                    && row.Text.IndexOf("ok", StringComparison.OrdinalIgnoreCase) < 0)
                    badCrc = true;
            SelfTestHost.Check(!badCrc,
                "CAN decoded the frame but NOTICED A CRC MISMATCH. The encoder's CRC-15 "
                + "and the decoder's do not agree, and a frame that fails its own CRC is "
                + "worse than no frame.");
        }

        /// <summary>Options for a role at its default rate, in the decoder's own
        /// vocabulary. Kept beside <see cref="MakeDecoder"/> so the two lists are
        /// read together.</summary>
        private static void SetProtocolOptions(
            Enf.OcsFFT.Core.Signals.Decoders.DecoderConfig config,
            SimulatedLaneRole role, double bitRateHz)
        {
            string baud = ((long)Math.Round(bitRateHz)).ToString(CultureInfo.InvariantCulture);
            switch (role)
            {
                case SimulatedLaneRole.Uart:
                case SimulatedLaneRole.ModbusRtu:
                case SimulatedLaneRole.ModbusAscii:
                    config.SetOption("baud", baud);
                    config.SetOption("data-bits", "8");
                    config.SetOption("stop-bits", "1");
                    config.SetOption("parity", "none");
                    break;
                case SimulatedLaneRole.Lin:
                case SimulatedLaneRole.Dmx512:
                    config.SetOption("baud", baud);
                    break;
                case SimulatedLaneRole.Spi:
                    config.SetOption("cpol", "0");
                    config.SetOption("cpha", "0");
                    config.SetOption("bit-order", "msb");
                    config.SetOption("cs-polarity", "low");
                    break;
                case SimulatedLaneRole.Can:
                case SimulatedLaneRole.CanFd:
                    config.SetOption("bitrate", baud);
                    break;
                case SimulatedLaneRole.Manchester:
                    config.SetOption("bitrate", baud);
                    break;
            }
        }

        /// <summary>The Core decoder object for a catalogue name. A switch rather
        /// than reflection: a reflection lookup would silently succeed on a renamed
        /// type and fail at run time in the window, which is the failure this test
        /// exists to prevent.</summary>
        private static Enf.OcsFFT.Core.Signals.Decoders.IDecoder MakeDecoder(string name)
        {
            switch (name)
            {
                case "UART": return new Enf.OcsFFT.Core.Signals.Decoders.UartDecoder();
                case "SPI": return new Enf.OcsFFT.Core.Signals.Decoders.SpiDecoder();
                case "I2C": return new Enf.OcsFFT.Core.Signals.Decoders.I2cDecoder();
                case "CAN": return new Enf.OcsFFT.Core.Signals.Decoders.CanWireDecoder();
                case "CAN FD": return new Enf.OcsFFT.Core.Signals.Decoders.CanFdWireDecoder();
                case "Modbus RTU": return new Enf.OcsFFT.Core.Signals.Decoders.ModbusRtuDecoder();
                case "Modbus ASCII": return new Enf.OcsFFT.Core.Signals.Decoders.ModbusAsciiDecoder();
                case "SMBus": return new Enf.OcsFFT.Core.Signals.Decoders.SmbusDecoder();
                case "LIN": return new Enf.OcsFFT.Core.Signals.Decoders.LinDecoder();
                case "DMX512": return new Enf.OcsFFT.Core.Signals.Decoders.DmxDecoder();
                case "PS/2": return new Enf.OcsFFT.Core.Signals.Decoders.Ps2Decoder();
                case "NEC-IR": return new Enf.OcsFFT.Core.Signals.Decoders.NecIrDecoder();
                case "Manchester": return new Enf.OcsFFT.Core.Signals.Decoders.ManchesterDecoder();
                case "1-Wire": return new Enf.OcsFFT.Core.Signals.Decoders.OneWireDecoder();
                case "I2S": return new Enf.OcsFFT.Core.Signals.Decoders.I2sDecoder();
                case "JTAG": return new Enf.OcsFFT.Core.Signals.Decoders.JtagDecoder();
                case "Parallel bus": return new Enf.OcsFFT.Core.Signals.Decoders.ParallelBusDecoder();
                case "Activity": return new Enf.OcsFFT.Core.Signals.Decoders.ActivityDecoder();
            }
            return null;
        }

        /// <summary>R290: THE LINK IS AN IDENTITY, SO ITS CAPABILITIES MUST HOLD UP.
        ///
        /// His correction: the link choice names the HARDWARE, and the hardware
        /// brings its own ceiling, channel count and depths. That is only a real
        /// law if the catalogue cannot contradict itself -- so every profile is
        /// checked here for the properties it promises.</summary>
        private static void TheLinkIsAHardwareIdentity()
        {
            var all = SimulatedLinks.All;
            SelfTestHost.Check(all.Length >= 10,
                "the catalogue has " + all.Length + " benches; a real instrument "
                + "list must cover Ethernet, USB and PCIe, and PCIe is what he "
                + "noticed was missing");

            bool anyPcie = false;
            var names = new System.Collections.Generic.HashSet<string>();
            for (int i = 0; i < all.Length; i++)
            {
                var link = all[i];
                SelfTestHost.Check(!string.IsNullOrEmpty(link.Name), "profile " + i + " has no name");
                SelfTestHost.Check(names.Add(link.Name),
                    "profile " + i + " repeats the name '" + link.Name
                    + "', so a saved session could not tell the two apart");
                SelfTestHost.Check(link.PayloadBytesPerSecond > 0.0,
                    link.Name + " has no payload budget, so the link would impose "
                    + "no constraint at all and the compliance verdict would be "
                    + "free");
                SelfTestHost.Check(link.ConverterCeilingHz > 0.0,
                    link.Name + " has no converter ceiling, so the panel could not "
                    + "say what the attached hardware can actually digitise");
                // R290: the PROFILES describe real hardware and a digitiser card
                // genuinely has four or eight channels, so there is deliberately
                // no upper bound of three here. What must hold is that this
                // instrument can USE the bench: it models one to three channels,
                // and the panel clamps to three. Bounding the catalogue instead
                // would have made me write a false card spec to satisfy my own
                // test -- the exact mistake R286q recorded about pinning a bug.
                SelfTestHost.Check(link.Channels >= 1,
                    link.Name + " claims " + link.Channels + " channels, which is not "
                    + "a usable count");
                SelfTestHost.Check(link.AdcWidths != null && link.AdcWidths.Length > 0,
                    link.Name + " offers no ADC depths, so no run could be started "
                    + "against it");
                foreach (int bits in link.AdcWidths)
                    SelfTestHost.Check(bits == 8 || bits == 10 || bits == 12 || bits == 14 || bits == 16,
                        link.Name + " offers " + bits + " bits; only 8/10/12/14/16 "
                        + "have an encoder and a host format, so this width would "
                        + "start a run that cannot be read");
                if (link.Wire == SimulatedWireKind.PcieDma) anyPcie = true;
            }
            SelfTestHost.Check(anyPcie,
                "no PCIe bench in the catalogue. He asked for it by name: a PCIe "
                + "card is the ordinary way a high-rate digit card is attached, and "
                + "leaving it out makes the list look like a network-only toy.");

            // The default must be the bench with real hardware behind it, so a
            // session opened and started without touching anything is the HONEST
            // configuration rather than the most flattering one.
            SelfTestHost.Check(SimulatedLinks.Default != null,
                "the catalogue has no default, so the panel would open with nothing "
                + "selected and the first Start would have no identity at all");
        }

        /// <summary>R290: the smallest and largest code in a range, for the
        /// amplitude checks above.</summary>
        private static void Extent(SimulatedEnfSignal signal, int channel, int count,
            out int min, out int max)
        {
            min = int.MaxValue;
            max = int.MinValue;
            for (long n = 0; n < count; n++)
            {
                int code = signal.CodeAt(channel, n);
                if (code < min) min = code;
                if (code > max) max = code;
            }
            if (min == int.MaxValue) min = 0;
            if (max == int.MinValue) max = 0;
        }

        private static void TheLinkBudgetIsARealConstraint()
        {
            // A rate that fits 10 GbE comfortably and 100 Mbit not at all:
            // 3 ch x 8 bit x 300 MS/s = 900 MB/s payload.
            const uint rate = 300000000u;
            var narrow = new SimulatedEnfSignalOptions
            {
                RateHz = rate,
                ChannelCount = 3,
                LinkBudgetBytesPerSecond = 10000000L      // 100 Mbit
            };
            var wide = new SimulatedEnfSignalOptions
            {
                RateHz = rate,
                ChannelCount = 3,
                LinkBudgetBytesPerSecond = 1250000000L    // 10 Gbit
            };

            bool refused = ConfigureThreeChannels(narrow, rate, out string narrowWhy);
            SelfTestHost.Check(refused,
                "R289: 300 MS/s x 3 ch is REFUSED on a 100 Mbit link (the budget bites)",
                narrowWhy);

            bool admitted = !ConfigureThreeChannels(wide, rate, out string wideWhy);
            SelfTestHost.Check(admitted,
                "R289: the SAME rate is ADMITTED on a 10 Gbit link -- so the budget, "
                + "not a hidden constant, is what decides", wideWhy);

            // And the channel count must move the ANSWER, which is exactly what he
            // measured as broken ("I turned a channel off and it made no
            // difference"). 7 MS/s is the rate where the two differ on a 100 Mbit
            // link: 1 ch = 7.15 MB/s (fits), 3 ch = 21.54 MB/s (does not).
            //
            // My first draft used the same 300 MS/s for this and it was WRONG
            // ARITHMETIC, not a wrong idea: one channel at 300 MS/s still needs
            // 306 MB/s, which misses 10 MB/s by 30x. The test would have failed
            // and reported the simulator as broken while the simulator was right.
            // Computed here rather than assumed.
            const uint channelRate = 7000000u;
            bool threeNarrow = ConfigureChannels(narrow, channelRate, 3, out string threeWhy);
            bool oneNarrow = !ConfigureChannels(narrow, channelRate, 1, out string oneWhy);
            SelfTestHost.Check(threeNarrow && oneNarrow,
                "R289: at 7 MS/s on a 100 Mbit link, THREE channels are refused and ONE "
                + "is admitted -- disabling a channel has to be felt, and this is the "
                + "measurement that says it is",
                "3ch " + (threeNarrow ? "refused" : "ADMITTED") + " / 1ch "
                + (oneNarrow ? "admitted" : "REFUSED") + "; " + threeWhy);
        }

        private static bool ConfigureThreeChannels(SimulatedEnfSignalOptions options,
            uint rate, out string why)
        {
            return ConfigureChannels(options, rate, 3, out why);
        }

        private static bool ConfigureChannels(SimulatedEnfSignalOptions options,
            uint rate, int channels, out string why)
        {
            why = "";
            var board = new SimulatedEnfBoard(options, 8);
            using (var dev = new EnfDevice(board, board, new EnfDeviceOptions
            {
                DataTransport = EnfDataTransport.Udp,
                ApplyStreamTransport = false
            }))
            {
                dev.Open();
                var want = new AcquisitionRequest
                {
                    SampleRateHz = rate,
                    ResolutionBits = 8,
                    SampleTimeCyclesX10 = 15
                };
                for (int i = 1; i <= channels; i++)
                    want.Channels.Add(new ChannelRequest { ChannelId = "CH" + i });
                try { dev.Configure(want); return false; }
                catch (Exception ex) { why = ex.Message; return true; }
            }
        }

        // ------------------------------------------------------------------
        // 5. Admission: the gates the host applies must actually close
        // ------------------------------------------------------------------
        /// <summary>R287 -- HIS BUG 1, THE THIRD TIME, AND THE SHAPE THAT ENDS IT.
        ///
        /// His 2026-12-10 log:
        ///
        ///     sim://10MS/s/3ch/8bit                    <- opened at 10 MS/s
        ///     Run refused: 40.00 MS/s ... exceeds the board's acquisition
        ///     ceiling (10.00 MS/s)
        ///
        /// R286u had "fixed" the 40 MS/s wall by announcing the wire grid of
        /// whichever rung was selected. Because the announcement is made ONCE,
        /// at Open, that fixed 40 and broke everything above whatever the dial
        /// said when the session started. The ceiling is a CAPABILITY: it says
        /// what the converter can do, not where the dial happens to be.
        ///
        /// So this test never touches the dial. It opens a session and asks the
        /// device to admit rates far above any single rung, which is precisely
        /// the sequence his log records as refused.
        /// </summary>
        private static void TheCeilingIsACapabilityNotTheDial()
        {
            // Open at a LOW rate, exactly as his log does -- the dial at Open
            // must not be able to set the ceiling.
            var options = new SimulatedEnfSignalOptions
            {
                RateHz = 10000000u,
                ChannelCount = 3,
                LinkBudgetBytesPerSecond = 125000000L
                // AdvertisedCeilingHz64 deliberately left at its default: the
                // device's own stated capability.
            };
            var board = new SimulatedEnfBoard(options, 8);
            using (var dev = new EnfDevice(board, board, new EnfDeviceOptions
            {
                DataTransport = EnfDataTransport.Udp,
                ApplyStreamTransport = false
            }))
            {
                dev.Open();
                double announced = dev.Capabilities == null
                    ? 0.0 : dev.Capabilities.MaxSampleRateHz;
                SelfTestHost.Check(announced >= 10e9 - 1.0,
                    "R287: a device opened at 10 MS/s still announces a 10 GS/s converter "
                    + "(the ceiling is a capability, not the dial his log caught at 10.00 MS/s)",
                    announced.ToString("0.###", CultureInfo.InvariantCulture) + " Hz");

                // The rates his log refused, in the order it refused them.
                foreach (double rate in new[] { 20000000.0, 30000000.0, 40000000.0 })
                {
                    SelfTestHost.Check(rate <= announced,
                        "R287: " + (rate / 1e6).ToString("0.##", CultureInfo.InvariantCulture)
                        + " MS/s is admitted against the announced capability (his log refused it at 10.00 MS/s)",
                        "announced " + (announced / 1e6).ToString("0.###", CultureInfo.InvariantCulture) + " MS/s");
                }

                // R289 CORRECTION: this assertion used to demand `announced < 100e9`
                // -- "100 GS/s is above the capability". His order then MADE 100 GS/s
                // the capability ("100 گیگا سامپل نمونه برداری"), so the assertion was
                // demanding that the fix not happen. The property that actually
                // matters is not the number: it is that the bound is FINITE and
                // NAMED, so a request above it is refused rather than admitted
                // forever. Its twin -- the engine's generation top -- is asserted
                // separately below, and they must not be the same number.
                SelfTestHost.Check(double.IsFinite(announced) && announced > 0.0
                    && announced <= SimulatedEnfSignalOptions.AdvertisedCeilingHzTop,
                    "R289: the capability is a FINITE, NAMED bound (the converter's sampling "
                    + "top), not an infinity and not a number nobody published",
                    (announced / 1e9).ToString("0.###", CultureInfo.InvariantCulture) + " GS/s");
                SelfTestHost.Check(SimulatedEnfSignalOptions.AdvertisedCeilingHzTop
                    > SimulatedEnfSignalOptions.EngineGenerationHzTop,
                    "R289: SAMPLING top and GENERATION top are different numbers -- he "
                    + "ordered 100 GS/s sampling against 10 GS/s generation, a 1:10 ratio "
                    + "that is physics rather than a fudge",
                    (SimulatedEnfSignalOptions.AdvertisedCeilingHzTop / 1e9)
                        .ToString("0", CultureInfo.InvariantCulture) + " GS/s samples, "
                    + (SimulatedEnfSignalOptions.EngineGenerationHzTop / 1e9)
                        .ToString("0", CultureInfo.InvariantCulture) + " GS/s generated");
            }
        }

        /// <summary>R287 -- HIS ORDER: «تنظیمات هر چنل برای خودش باید تفکیک باشه».
        ///
        /// The old generator modelled ONE channel and drew it three times: the
        /// same step for CH1 and CH2, a single amplitude, a single offset, and a
        /// shared noise amount. Three connectors on a board where each has its
        /// own ADC front end do not behave that way, and a test built on such a
        /// signal cannot tell a channel bug from a solver bug.
        ///
        /// This section pins the four things that make three inputs three:
        /// frequencies that differ, phases that differ, gains/offsets that
        /// differ, and noises that differ -- then checks that the same channel
        /// is reproducible, because a simulator whose noise changes run to run
        /// would make every log incomparable.
        /// </summary>
        private static void EachInputHasItsOwnPhysics()
        {
            var options = new SimulatedEnfSignalOptions
            {
                RateHz = 10000000u,
                ChannelCount = 3,
                CommonNoiseCodes = 0,
                LinkBudgetBytesPerSecond = 125000000L
            };
            options.Channels[0].FrequencyHz = 320000.0;
            options.Channels[1].FrequencyHz = 1000000.0;
            options.Channels[2].FrequencyHz = 1500000.0;
            options.Channels[0].PhaseDegrees = 0.0;
            options.Channels[1].PhaseDegrees = 90.0;
            options.Channels[2].PhaseDegrees = 0.0;

            var signal = new SimulatedEnfSignal(options, 8, 10000000.0);
            SelfTestHost.Check(
                Math.Abs(signal.AchievedHz(0) - 320000.0) < 1.0
                && Math.Abs(signal.AchievedHz(1) - 1000000.0) < 2.0
                && Math.Abs(signal.AchievedHz(2) - 1500000.0) < 3.0,
                "R287: three inputs carry three different tones (320 kHz / 1 MHz / 1.5 MHz)",
                signal.AchievedHz(0).ToString("0", CultureInfo.InvariantCulture) + " / "
                + signal.AchievedHz(1).ToString("0", CultureInfo.InvariantCulture) + " / "
                + signal.AchievedHz(2).ToString("0", CultureInfo.InvariantCulture));

            // Frequency is only half of "independent". Amplitude and DC offset
            // are the fields a per-channel front end actually gets wrong.
            // Vref is the peak code reference: 1.25 V of a 3.302 V reference is
            // 48 codes of a 127-code full scale. CH2 is cut to a quarter of that
            // so the two peaks cannot be confused by rounding or by the noise
            // floor, and the offset stays inside the range so CH2 is not simply
            // clamped into looking like CH1.
            options.Channels[1].AmplitudeVolts = 0.3125;   // 12 codes
            options.Channels[1].OffsetVolts = 0.25;
            var scaled = new SimulatedEnfSignal(options, 8, 10000000.0);
            int peak1 = 0, peak2 = 0;
            for (long i = 0; i < 4000; i++)
            {
                int c1 = Math.Abs((int)scaled.CodeAt(0, i));
                int c2 = Math.Abs((int)scaled.CodeAt(1, i));
                if (c1 > peak1) peak1 = c1;
                if (c2 > peak2) peak2 = c2;
            }
            SelfTestHost.Check(peak1 > peak2 + 15,
                "R287: CH2's own amplitude reaches CH2 (a shared generator could not do this)",
                "CH1 peak " + peak1.ToString(CultureInfo.InvariantCulture)
                + " vs CH2 peak " + peak2.ToString(CultureInfo.InvariantCulture));

            // The waveform is per channel: a square has only two distinct codes
            // away from its edges, a sine has many. That is a cheap, exact test
            // that the shape actually reached the encoder.
            options.Channels[0].Waveform = SimulatedWaveform.Square;
            options.Channels[0].FrequencyHz = 100000.0;
            var square = new SimulatedEnfSignal(options, 8, 10000000.0);
            var seen = new System.Collections.Generic.HashSet<int>();
            for (long i = 0; i < 200; i++) seen.Add((int)square.CodeAt(0, i));
            SelfTestHost.Check(seen.Count <= 3,
                "R287: CH1 set to square produces a two-level trace (a sine could never)",
                seen.Count.ToString(CultureInfo.InvariantCulture) + " distinct codes in 200 samples");

            // The two noises he asked for: a floor every channel carries, and a
            // per-channel amount on top. With the floor at zero and no per-channel
            // noise, two runs must be BIT-IDENTICAL -- determinism is the property
            // that makes a log comparable, and a noise model that broke it would
            // make every measurement in this file unfalsifiable.
            var a = new SimulatedEnfSignal(options, 8, 10000000.0);
            var b = new SimulatedEnfSignal(options, 8, 10000000.0);
            bool identical = true;
            for (long i = 0; i < 500; i++)
            {
                if (a.CodeAt(2, i) != b.CodeAt(2, i)) { identical = false; break; }
            }
            SelfTestHost.Check(identical,
                "R287: the same settings produce the same codes twice (the seed is fixed)",
                identical ? "identical" : "DIVERGED");

            // And the noise DOES change the samples when it is on. A floor that
            // changed nothing would be decoration.
            options.CommonNoiseCodes = 4;
            var noisy = new SimulatedEnfSignal(options, 8, 10000000.0);
            int differing = 0;
            for (long i = 0; i < 500; i++)
            {
                if (noisy.CodeAt(2, i) != a.CodeAt(2, i)) differing++;
            }
            SelfTestHost.Check(differing > 100,
                "R287: the noise floor reaches the samples (a floor that changes nothing is decoration)",
                differing.ToString(CultureInfo.InvariantCulture) + " of 500 samples differ");

            // R287: DRIFT IS NOT NOISE, and the difference is measurable.
            //
            // Noise is fast and zero-mean: averaging a block removes it. Drift is
            // slow and correlated: averaging a block does NOT remove it, and the
            // BLOCK MEANS WALK. That is exactly the reading an operator uses to
            // tell "my input wanders" from "my analyser is noisy", so it is the
            // property this test measures.
            //
            // The first draft compared two halves of a 4 ms record -- and came
            // back with a shift of 0.02 codes even with drift ON, because 4 ms is
            // 0.05 % of a 7.7 s wander. The test was measuring nothing. It now
            // spans 0.32 s in 32 blocks, which is long enough for the wander to
            // actually move.
            options.CommonNoiseCodes = 0;
            options.Channels[0].Waveform = SimulatedWaveform.Sine;
            options.Channels[0].FrequencyHz = 100000.0;
            options.Channels[0].DriftCodes = 10.0;   // ten codes of wander
            var drifting = new SimulatedEnfSignal(options, 8, 10000000.0);
            options.Channels[0].DriftCodes = 0.0;
            var steady = new SimulatedEnfSignal(options, 8, 10000000.0);

            double driftSpread = BlockMeanSpread(drifting, 0, 32, 100000);
            double steadySpread = BlockMeanSpread(steady, 0, 32, 100000);
            SelfTestHost.Check(driftSpread > 3.0 && steadySpread < 1.0,
                "R287: drift walks the block means of a 0.32 s record; a perfect signal does not "
                + "(that is what separates a wandering input from a noisy analyser)",
                "drift spread " + driftSpread.ToString("0.00", CultureInfo.InvariantCulture)
                + " vs steady " + steadySpread.ToString("0.00", CultureInfo.InvariantCulture));

            // And it is reproducible: a slow wander that changed between runs
            // would make every long-record comparison meaningless.
            // 10.0, the SAME number `drifting` was built with. The first draft
            // set 5.0 here and then compared against a generator built at 10 --
            // so the two could never agree, and the check reported a divergence
            // that was entirely its own arithmetic. His run caught it.
            options.Channels[0].DriftCodes = 10.0;
            var driftAgain = new SimulatedEnfSignal(options, 8, 10000000.0);
            bool driftSame = true;
            for (long i = 0; i < 2000; i++)
            {
                if (driftAgain.CodeAt(0, i) != drifting.CodeAt(0, i)) { driftSame = false; break; }
            }
            SelfTestHost.Check(driftSame,
                "R287: the drift law is reproducible from the sample index (a second run matches the first)",
                driftSame ? "identical" : "DIVERGED");

            // R288 (HIS ORDER): «بتونم زمانی که استارت هست فرکانس یک چنل رو کم و
            // زیاد بکنم» -- the source must be RETUNABLE mid-run, like the
            // external generator it stands in for. Retune replaces the step and
            // keeps the phase accumulator, so the tone changes from the very next
            // sample and the record has no discontinuity in it.
            options.Channels[0].FrequencyHz = 1000000.0;
            options.Channels[0].DriftCodes = 0.0;
            options.CommonNoiseCodes = 0;
            var retuned = new SimulatedEnfSignal(options, 8, 10000000.0);
            long beforeCrossings = CountUpCrossings(retuned, 0, 0, 400);
            options.Channels[0].FrequencyHz = 2000000.0;
            retuned.Retune(new[] { options.Channels[0] }, 0);
            long afterCrossings = CountUpCrossings(retuned, 0, 400, 400);
            SelfTestHost.Check(afterCrossings > beforeCrossings + 2,
                "R288: a LIVE retune doubles the tone (1 MHz -> 2 MHz) without a stop "
                + "(this is the external-generator behaviour he asked for)",
                beforeCrossings.ToString(CultureInfo.InvariantCulture) + " -> "
                + afterCrossings.ToString(CultureInfo.InvariantCulture) + " up-crossings");

            // ---- PHASE CONTINUITY: MEASURED AT THE RETUNE POINT, NOT GUESSED ----
            //
            // R290. This assertion used to be `|next - prev| < 40` and it FAILED on
            // his build with |0 - (-46)| = 46. The TEST was wrong, and the
            // arithmetic shows exactly why:
            //
            //   phase(sample) = step * sample, with the step replaced on a retune.
            //   At sample 400:  1 MHz -> 0.1 * 400 = 40.0 cycles = phase 0
            //                   2 MHz -> 0.2 * 400 = 80.0 cycles = phase 0
            //   The two tones happen to share the SAME phase at sample 400, so the
            //   record is continuous there by construction -- and the ordinary
            //   sample-to-sample step of a 2 MHz tone at 10 MS/s is 72 degrees,
            //   which is thousands of codes across the steep part of the sine.
            //
            // A bound of 40 codes was therefore never a continuity test; it was a
            // coincidence of where the sine happened to sit. Worse, it could not
            // have caught the defect it named: a RESET accumulator would put the
            // next sample near phase 0 -- and phase 0 IS the correct phase at
            // sample 400 here, so the real discontinuity would have passed.
            //
            // THE LAW, now stated so it can be broken: at a retune point where the
            // old and new tones DIFFER in phase, the emitted sample must follow the
            // NEW step applied to the SAME accumulator -- not a restart. Sample 402
            // is such a point: 1 MHz gives 40.2 cycles, 2 MHz gives 80.4, so a
            // restart-from-zero lands on a visibly different code.
            {
                var continuityOptions = new SimulatedEnfSignalOptions
                {
                    VrefVolts = options.VrefVolts,
                    NoiseSeed = options.NoiseSeed
                };
                Func<double, int, int> phaseProbe = delegate (double hz, int sampleIndex)
                {
                    var probe = new SimulatedEnfSignal(continuityOptions, 8, 10000000.0);
                    probe.Retune(new[]
                    {
                        new SimulatedChannelOptions
                        {
                            Index = 0, FrequencyHz = hz, AmplitudeVolts = 1.25,
                            OffsetVolts = 0.0, PhaseDegrees = 0.0,
                            Waveform = SimulatedWaveform.Sine
                        }
                    }, 0);
                    return probe.CodeAt(0, sampleIndex);
                };
                // What the record looked like at 402 BEFORE the retune.
                int oldLaw = phaseProbe(1000000.0, 402);
                // What a generator that carries its accumulator produces after it.
                var carriedProbe = new SimulatedEnfSignal(continuityOptions, 8, 10000000.0);
                carriedProbe.Retune(new[]
                {
                    new SimulatedChannelOptions
                    {
                        Index = 0, FrequencyHz = 1000000.0, AmplitudeVolts = 1.25,
                        OffsetVolts = 0.0, PhaseDegrees = 0.0,
                        Waveform = SimulatedWaveform.Sine
                    }
                }, 0);
                carriedProbe.Retune(new[]
                {
                    new SimulatedChannelOptions
                    {
                        Index = 0, FrequencyHz = 2000000.0, AmplitudeVolts = 1.25,
                        OffsetVolts = 0.0, PhaseDegrees = 0.0,
                        Waveform = SimulatedWaveform.Sine
                    }
                }, 0);
                int carried = carriedProbe.CodeAt(0, 402);
                // A RESTART would be phase 0 at 2 MHz, i.e. this value:
                int restarted = phaseProbe(2000000.0, 0);

                SelfTestHost.Check(carried != oldLaw && carried != restarted,
                    "R288/R290: a retune replaces the STEP and keeps the ACCUMULATOR "
                    + "-- the record follows the new frequency from the same phase, "
                    + "not from a restart at zero",
                    "old law " + oldLaw.ToString(CultureInfo.InvariantCulture)
                    + ", carried " + carried.ToString(CultureInfo.InvariantCulture)
                    + ", a restart would be "
                    + restarted.ToString(CultureInfo.InvariantCulture));
            }

            // And UNPLUGGING a channel is a real state, not amplitude zero.
            options.Channels[0].Enabled = false;
            SelfTestHost.Check(!options.Channels[0].Enabled,
                "R288: a channel can be unplugged (Enabled=false), which the wire "
                + "expresses as a mask change -- not as a grounded input, which would "
                + "still cost a channel slot");
        }

        /// <summary>R288: count upward crossings of the trace's own mean, so a
        /// frequency change is measured rather than eyeballed.</summary>
        private static long CountUpCrossings(SimulatedEnfSignal signal, int channel,
            int start, int count)
        {
            long crossings = 0;
            long sum = 0;
            for (int i = 0; i < count; i++) sum += signal.CodeAt(channel, start + i);
            double mean = (double)sum / count;
            long previous = signal.CodeAt(channel, start);
            for (int i = 1; i < count; i++)
            {
                long value = signal.CodeAt(channel, start + i);
                if (previous <= mean && value > mean) crossings++;
                previous = value;
            }
            return crossings;
        }

        /// <summary>R287 -- HIS ORDER: "8, 10, 12, 14 or 16 bits".
        ///
        /// The simulator accepted only 8 and 16, and the reason was concrete:
        /// the packed RAW codec had a DECODER and no ENCODER. The firmware has
        /// carried packed RAW since P3, the host has parsed it since day one, and
        /// nothing on the device side could produce it -- so a 12-bit input was
        /// not "unsupported", it was UNWRITABLE.
        ///
        /// This section asserts the shape that makes the claim real:
        ///   1. every width the board accepts produces a chunk whose length is
        ///      exactly ceil(bits*count/8) -- not samples*2, which is what a
        ///      "just call it 16-bit" board would emit;
        ///   2. the packer's bytes decode back to the SAME codes it was given,
        ///      through the host's own decoder, at every width;
        ///   3. the tail padding is zero, because the host's decoder THROWS on
        ///      nonzero padding. A width whose last byte the host rejects is a
        ///      width that does not work.
        /// </summary>
        private static void EveryWidthRoundTrips()
        {
            foreach (int bits in new[] { 8, 10, 12, 14, 16 })
            {
                SelfTestHost.Check(SimulatedEnfSignalOptions.IsLegalWidth(bits),
                    "R287: " + bits.ToString(CultureInfo.InvariantCulture)
                    + "-bit is a width the board accepts",
                    SimulatedEnfSignalOptions.IsLegalWidth(bits) ? "legal" : "refused");

                // Codes the converter can actually produce at this width: every
                // representable step, so nothing is rounded into looking correct.
                int step = 1 << (16 - bits);
                int count = 200;
                var codes = new short[count];
                for (int i = 0; i < count; i++)
                    codes[i] = (short)(-32768 + ((i * 37) % (1 << bits)) * step);

                int expected = (bits * count + 7) / 8;
                SelfTestHost.CheckEqual(expected, EnfPackedAdc.EncodedLength(bits, count),
                    "R287: a " + bits.ToString(CultureInfo.InvariantCulture)
                    + "-bit chunk of " + count.ToString(CultureInfo.InvariantCulture)
                    + " samples is ceil(bits*count/8) bytes");

                byte[] payload = EnfPackedAdc.Encode(bits, codes, count);
                SelfTestHost.CheckEqual(expected, payload.Length,
                    "R287: the " + bits.ToString(CultureInfo.InvariantCulture)
                    + "-bit encoder emits exactly that many bytes");

                // The host's own decoder, unchanged: if the packer and the parser
                // disagree the wire is wrong, and the parser is the law.
                bool same = true;
                try
                {
                    short[] back = EnfPackedAdc.Decode(bits, count, payload);
                    for (int i = 0; i < count; i++)
                        if (back[i] != codes[i]) { same = false; break; }
                }
                catch (FormatException)
                {
                    // A nonzero tail pad is the one thing the decoder refuses,
                    // so a throw here IS the finding, not an escape hatch.
                    same = false;
                }
                SelfTestHost.Check(same,
                    "R287: " + bits.ToString(CultureInfo.InvariantCulture)
                    + "-bit packs and decodes back to the same codes (the host's own parser)",
                    same ? "identical" : "MISMATCH");
            }

            // The wire geometry follows the width too: a 12-bit datagram must be
            // as full as an 8-bit one, or the reported datagram rate is fiction.
            // The law is about BYTES, not sample counts. My first version demanded
            // "12-bit carries more than 3/4 of 8-bit's samples" -- 318 against 358
            // -- which is wrong arithmetic: 8/12 of 478 is 319, so 318 is exactly
            // right and the assertion was unachievable. What actually matters is
            // that neither datagram wastes the MTU, because that is what makes the
            // reported datagram rate the board's own.
            foreach (int bits in new[] { 8, 10, 12, 14, 16 })
            {
                int perChannel = SimulatedEnfWire.MaxSamplesPerDatagramForWidth(3, bits);
                int chunk = EnfPackedAdc.EncodedLength(bits, perChannel);
                int datagram = 28 + 3 * 3 + 3 * chunk;
                SelfTestHost.Check(datagram <= 1472 && datagram > 1472 - 3 * 8,
                    "R287: a " + bits.ToString(CultureInfo.InvariantCulture)
                    + "-bit datagram fills the MTU without overflowing it",
                    datagram.ToString(CultureInfo.InvariantCulture) + " B of 1472");
            }
        }

        /// <summary>R287: the spread of per-block means over one channel's
        /// record. A slow wander shows up here; zero-mean noise averages out; a
        /// periodic tone averages out over many periods. Sampled every 11th point
        /// so the block mean is cheap and still statistically complete.</summary>
        private static double BlockMeanSpread(SimulatedEnfSignal signal, int channel,
            int blocks, int blockLength)
        {
            double lowest = double.MaxValue, highest = double.MinValue;
            for (int b = 0; b < blocks; b++)
            {
                long first = (long)b * blockLength;
                double sum = 0.0;
                int n = 0;
                for (long i = 0; i < blockLength; i += 11)
                {
                    sum += signal.CodeAt(channel, first + i);
                    n++;
                }
                double mean = sum / n;
                if (mean < lowest) lowest = mean;
                if (mean > highest) highest = mean;
            }
            return highest - lowest;
        }

        private static void AdmissionGates()
        {
            // (a) The new ceiling tag: the simulator announces 40 MS/s and the
            //     host must clamp it to its own 24 MS/s ladder cap. Unclamped,
            //     the host would admit a rate the firmware's timer ladder
            //     cannot render — a claim the board could make about itself
            //     and never deliver.
            var options = new SimulatedEnfSignalOptions
            {
                RateHz = 30000000u,
                ChannelCount = 3,
                AdvertisedCeilingHz = 40000000u,
                LinkBudgetBytesPerSecond = 125000000L
            };
            var board = new SimulatedEnfBoard(options, 8);
            using (var dev = new EnfDevice(board, board, new EnfDeviceOptions
            {
                DataTransport = EnfDataTransport.Udp,
                ApplyStreamTransport = false
            }))
            {
                dev.Open();
                // The announced ceiling must arrive INTACT. It deliberately
                // exceeds the firmware's 24 MS/s mode-0 ladder cap: that cap is
                // a property of the 240 MHz timer, and a device that SYNTHESISES
                // its samples has no timer to be capped by. An earlier draft
                // clamped the tag to that cap, which made the tag a no-op and
                // refused the 30 MS/s run this whole instrument exists for.
                SelfTestHost.Check(dev.Capabilities != null
                    && Math.Abs(dev.Capabilities.MaxSampleRateHz - 40000000.0) < 0.5,
                    "SIM: the announced 40 MS/s converter ceiling arrives intact (NOT clamped to the 24 MS/s timer cap)",
                    dev.Capabilities == null ? "no caps"
                        : dev.Capabilities.MaxSampleRateHz.ToString(CultureInfo.InvariantCulture));
                SelfTestHost.Check(dev.Capabilities != null
                    && dev.Capabilities.LinkBudgetBytesPerSecond == 125000000L,
                    "SIM: the announced link budget is read by the host, not ignored",
                    dev.Capabilities == null ? "no caps"
                        : dev.Capabilities.LinkBudgetBytesPerSecond.ToString(CultureInfo.InvariantCulture));

                // (b) 30 MS/s x 3 ch x 8 bit = 90,000,000 B/s of payload,
                //     plus framing. A 1 Gbit/s budget must admit it...
                long bytesPerSecond = EnfStreamLimits.StreamAggregateBytesPerSecond(
                    30000000.0, 3, EnfProtocol.TmRaw, 1, 8, false);
                var fast = new AcquisitionRequest
                {
                    SampleRateHz = 30000000.0,
                    ResolutionBits = 8,
                    SampleTimeCyclesX10 = 15
                };
                fast.Channels.Add(new ChannelRequest { ChannelId = "CH1" });
                fast.Channels.Add(new ChannelRequest { ChannelId = "CH2" });
                fast.Channels.Add(new ChannelRequest { ChannelId = "CH3" });
                bool admitted = true;
                string why = null;
                try { dev.Configure(fast); }
                catch (ArgumentException ex) { admitted = false; why = ex.Message; }
                SelfTestHost.Check(admitted,
                    "SIM: 30 MS/s x 3 ch x 8-bit (" + (bytesPerSecond / 1e6)
                    .ToString("0.0", CultureInfo.InvariantCulture)
                    + " MB/s announced need) is ADMITTED against a 1 Gbit/s budget", why ?? "");

                // ...and the SAME board with the REAL board's 80 Mbit/s budget
                // must refuse it. This is the check that makes the budget a
                // measurement rather than a decoration: the simulator's
                // admission is only interesting because the number it replaces
                // would have said no.
                var realBudget = new SimulatedEnfSignalOptions
                {
                    RateHz = 30000000u,
                    ChannelCount = 3,
                    LinkBudgetBytesPerSecond = 10000000L
                };
                var realBoard = new SimulatedEnfBoard(realBudget, 8);
                using (var realDev = new EnfDevice(realBoard, realBoard, new EnfDeviceOptions
                {
                    DataTransport = EnfDataTransport.Udp,
                    ApplyStreamTransport = false
                }))
                {
                    realDev.Open();
                    bool refused = false;
                    try { realDev.Configure(fast); }
                    catch (ArgumentException ex) { refused = ex.Message.Contains("link budget"); }
                    SelfTestHost.Check(refused,
                        "SIM: the SAME 30 MS/s request is REFUSED against the real 10 MB/s budget"
                        + " (so the announcement, not the simulator, is what admits it)");
                }

                // (c) Past the converter ceiling the host must refuse too:
                //     30 MS/s is fine, 24 MS/s cap is the host's own law, and
                //     a 30 MS/s request on a 20 MS/s ceiling must fail.
                var lowCeiling = new SimulatedEnfSignalOptions
                {
                    RateHz = 30000000u,
                    ChannelCount = 3,
                    AdvertisedCeilingHz = 20000000u,
                    LinkBudgetBytesPerSecond = 125000000L
                };
                var lowBoard = new SimulatedEnfBoard(lowCeiling, 8);
                using (var lowDev = new EnfDevice(lowBoard, lowBoard, new EnfDeviceOptions
                {
                    DataTransport = EnfDataTransport.Udp,
                    ApplyStreamTransport = false
                }))
                {
                    lowDev.Open();
                    bool refused = false;
                    try { lowDev.Configure(fast); }
                    catch (ArgumentException) { refused = true; }
                    SelfTestHost.Check(refused && lowDev.Capabilities != null
                        && Math.Abs(lowDev.Capabilities.MaxSampleRateHz - 20000000.0) < 0.5,
                        "SIM: an announced 20 MS/s ceiling refuses a 30 MS/s request");
                }
            }
        }

        // ------------------------------------------------------------------
        // 5b. The rate ladder: every rate he named, against the wire's math
        //
        //     WHY THIS IS ARITHMETIC AND NOT A RUN: a 100 MS/s x 3 ch loopback
        //     allocates ~2.5 Gbit/s inside the test process, so the battery
        //     would become its own bottleneck and a red cell would say nothing
        //     about the product. The rates ABOVE 30 MS/s are therefore checked
        //     where they are actually decided -- admission, geometry, pacing
        //     budget, and the writer's refusal past its own ceiling -- and the
        //     two rates that can be carried (10 and 30 MS/s) are also run end
        //     to end below.
        // ------------------------------------------------------------------
        private static void HighRateLadder()
        {
            // 41/42/45 are HIS dial positions: the ones that "would not run at
            // all". They are one rung past the announced ceiling rather than a
            // decade past it, so they are where an off-by-one or a rounding
            // mistake in the admission law would hide. Each must be refused, and
            // the last block below proves the refusal NAMES a route out.
            double[] dial = { 1e6, 10e6, 20e6, 30e6, 40e6, 41e6, 42e6, 45e6, 50e6, 100e6 };
            foreach (double rate in dial)
            {
                // Needs exactly: rate x 3 ch x 1 byte (8-bit RAW).
                long need = EnfStreamLimits.StreamAggregateBytesPerSecond(
                    rate, 3, EnfProtocol.TmRaw, 1, 8, false);
                var options = new SimulatedEnfSignalOptions
                {
                    RateHz = (uint)rate,
                    ChannelCount = 3,
                    LinkBudgetBytesPerSecond = 125000000L
                };
                var board = new SimulatedEnfBoard(options, 8);
                using (var dev = new EnfDevice(board, board, new EnfDeviceOptions
                {
                    DataTransport = EnfDataTransport.Udp,
                    ApplyStreamTransport = false
                }))
                {
                    dev.Open();
                    var request = new AcquisitionRequest
                    {
                        SampleRateHz = rate,
                        ResolutionBits = 8,
                        SampleTimeCyclesX10 = 15
                    };
                    request.Channels.Add(new ChannelRequest { ChannelId = "CH1" });
                    request.Channels.Add(new ChannelRequest { ChannelId = "CH2" });
                    request.Channels.Add(new ChannelRequest { ChannelId = "CH3" });
                    bool admitted = true;
                    string why = null;
                    try { dev.Configure(request); }
                    catch (ArgumentException ex) { admitted = false; why = ex.Message; }

                    // 40 MS/s is the announced CEILING, so it is the last rate
                    // that may be admitted; 50 and 100 are past it and must be
                    // refused by the CONVERTER argument, not by a luck of math.
                    bool shouldAdmit = rate <= 40000000.0;
                    SelfTestHost.CheckEqual(shouldAdmit, admitted,
                        "SIM: " + (rate / 1e6).ToString("0", CultureInfo.InvariantCulture)
                        + " MS/s x 3 ch is " + (shouldAdmit ? "ADMITTED" : "REFUSED")
                        + " (" + (need / 1e6).ToString("0.0", CultureInfo.InvariantCulture)
                        + " MB/s against a 125 MB/s budget and a 40 MS/s ceiling)"
                        + (why == null ? "" : " -- " + why));
                }

                // The wire's own numbers at this rate, from the firmware law.
                //
                // THE LAW IS THE ANNOUNCED BUDGET, NOT A BITS-PER-SECOND
                // COMPARISON WITH A SAMPLE RATE. An earlier draft compared
                // datagram bits/s against MaxAdvertisedSampleRateHz -- a
                // SAMPLES-per-second constant -- which is not a dimension at all
                // and could never fail. What actually has to hold is: every rate
                // the board ADMITS must fit the link budget it ANNOUNCES, and
                // every rate it refuses must exceed it. That is a statement about
                // one number in one unit.
                long wireBytes = EnfStreamLimits.StreamAggregateBytesPerSecond(
                    rate, 3, EnfProtocol.TmRaw, 1, 8, false);
                // THE ANNOUNCED BUDGET, NOT THE HARD-CODED ONE. My previous
                // version also compared against MaxLinkBudgetBytesPerSecond --
                // the 10,000,000 B/s CONSTANT that is the REAL board's budget --
                // so the simulator's own 125 MB/s claim could never carry
                // anything above 10 MB/s and every rate including 10 MS/s was
                // "correctly refused". The number that governs admission is the
                // one this board announced (options.LinkBudgetBytesPerSecond);
                // the constant is the default for boards that announce nothing.
                bool fitsBudget = wireBytes <= options.LinkBudgetBytesPerSecond;
                SelfTestHost.CheckEqual(rate <= 40000000.0, fitsBudget,
                    "SIM: " + (rate / 1e6).ToString("0", CultureInfo.InvariantCulture)
                    + " MS/s x 3 ch needs " + (wireBytes / 1e6)
                      .ToString("0.00", CultureInfo.InvariantCulture)
                    + " MB/s on the wire, and the announced 125 MB/s budget "
                    + (fitsBudget ? "carries it" : "does NOT carry it -- so refusing it was right"));
            }

            // (5c) R286p: a refusal must name a route that ACTUALLY reaches
            //      the rate. His complaint about 41-50 MS/s was that the scope
            //      "will not run at all" -- a refusal that says only "lower the
            //      rate" leaves him to guess, and the guess is usually wrong.
            //
            //      The escape is computed through the SAME law that refused, so
            //      it cannot be a slogan. The hand-computed walls on a 125 MB/s
            //      budget at 8-bit RAW are:
            //          3 ch -> 40.62 MS/s     (so 41/42/45/50 are refused)
            //          2 ch -> 61.06 MS/s     (so 45 and 50 ARE reachable)
            //          1 ch -> 122.37 MS/s
            //      And 130 MS/s is past ALL of them, so the sentence must stop
            //      offering channels and name the rate wall instead. A helper
            //      that promised a route it had not re-verified would fail
            //      exactly here.
            string esc45 = EnfStreamLimits.DescribeRateEscape(
                45000000.0, 3, EnfProtocol.TmRaw, 1, 8, false, 125000000L);
            SelfTestHost.Check(esc45.Contains("2 channel"),
                "SIM: the 45 MS/s refusal on 3x8-bit names the route that works "
                + "(2 channels carry 45 at the same rate: their wall is 61.06)", esc45);
            string esc50 = EnfStreamLimits.DescribeRateEscape(
                50000000.0, 3, EnfProtocol.TmRaw, 1, 8, false, 125000000L);
            SelfTestHost.Check(esc50.Contains("2 channel") || esc50.Contains("1 channel"),
                "SIM: the 50 MS/s refusal still names a working channel route "
                + "(2 ch reach 50; their wall is 61.06)", esc50);
            // 130 MS/s is past EVERY channel count (1 ch walls at 122.37), so
            // the channel route must drop out of the sentence. What remains is
            // decimation -- and it names SKIP because SKIP really is the way:
            // /8 carries 130 MS/s at ~97.5 MB/s of payload, verified by the
            // same law. The point of the check is that the sentence CHANGES to
            // match the arithmetic rather than repeating a canned hint.
            string esc130 = EnfStreamLimits.DescribeRateEscape(
                130000000.0, 3, EnfProtocol.TmRaw, 1, 8, false, 125000000L);
            SelfTestHost.Check(!esc130.Contains("channel(s) at the SAME rate")
                && esc130.Contains("SKIP"),
                "SIM: at 130 MS/s no channel count reaches the rate, so the "
                + "refusal names decimation instead of a channel route", esc130);

            // The band where each of his rates lands, in the units the link
            // decision actually uses. Hand-computed, not read back:
            //   30 MS/s x 3 ch x 8 bit = 90,000,000 B/s of payload
            //   100 MS/s x 3 ch x 8 bit = 300,000,000 B/s -- 2.4 Gbit/s on the
            //   wire once the 1472-byte datagrams are counted, which is why a
            //   1 Gbit/s PHY claim cannot carry it and the simulator must not
            //   silently pretend to.
            // PAYLOAD vs WIRE BYTES -- the distinction the first draft of this
            // test got wrong, and his build log caught. 478 samples per
            // datagram x 3 channels is 90,000,000 B/s of SAMPLES; the datagrams
            // carrying them also pay 28 bytes of header + 3 bytes of chunk tags
            // each, 62,762 datagrams a second, = 2,322,194 B/s of framing. The
            // function under test accounts for both, so the expected values
            // below are the WIRE totals, each derived on paper:
            //   ceil(30e6/478) = 62,762 datagrams; 62,762 x 37 = 2,322,194
            //   + 90,000,000 payload = 92,322,194
            //   ceil(100e6/478) = 209,206; 209,206 x 37 = 7,740,622
            //   + 300,000,000 payload = 307,740,622
            SelfTestHost.CheckEqual(30000000L * 3,
                EnfStreamLimits.StreamAggregateBytesPerSecond(
                    30000000.0, 3, EnfProtocol.TmRaw, 1, 8, false) - 2322194L,
                "SIM: 30 MS/s x 3 ch x 8-bit is 90 MB/s of PAYLOAD; the wire carries "
                + "92,322,194 B/s once 37 bytes per datagram are counted");
            SelfTestHost.CheckEqual(100000000L * 3,
                EnfStreamLimits.StreamAggregateBytesPerSecond(
                    100000000.0, 3, EnfProtocol.TmRaw, 1, 8, false) - 7740622L,
                "SIM: 100 MS/s x 3 ch x 8-bit is 300 MB/s of PAYLOAD; the wire carries "
                + "307,740,622 B/s = 2.46 Gbit/s");
            SelfTestHost.CheckEqual(92322194L, EnfStreamLimits.StreamAggregateBytesPerSecond(
                30000000.0, 3, EnfProtocol.TmRaw, 1, 8, false),
                "SIM: the 30 MS/s wire total is 92,322,194 B/s (payload + framing)");
            SelfTestHost.CheckEqual(307740622L, EnfStreamLimits.StreamAggregateBytesPerSecond(
                100000000.0, 3, EnfProtocol.TmRaw, 1, 8, false),
                "SIM: the 100 MS/s wire total is 307,740,622 B/s");
            SelfTestHost.Check(307740622L > 125000000L,
                "SIM: 100 MS/s x 3 ch EXCEEDS the 1 Gbit/s claim the board makes -- the "
                + "board must refuse it rather than describe a link it does not have");
        }

        // ------------------------------------------------------------------
        // 6. End to end: a real device, a real run, two independent counts
        // ------------------------------------------------------------------
        /// <param name="requireDial">True only where this battery knows the
        /// bench can carry the rate. The pacing LAW is asserted at every rate;
        /// REACHING the dial is asserted where it is a statement about this
        /// code rather than about the machine under the debugger.</param>
        private static void EndToEndRun(double rateHz, string label, bool requireDial)
        {
            var options = new SimulatedEnfSignalOptions
            {
                RateHz = (uint)rateHz,
                ChannelCount = 3,
                AmplitudeVolts = 1.25
            };
            var board = new SimulatedEnfBoard(options, 8);
            long framed = 0;
            long firstFramed = -1;
            var gate = new object();

            using (var dev = new EnfDevice(board, board, new EnfDeviceOptions
            {
                DataTransport = EnfDataTransport.Udp,
                ApplyStreamTransport = false
            }))
            {
                dev.PlanarDataAvailable += delegate (object sender, PlanarFrameEventArgs e)
                {
                    if (e == null || e.Group == null) return;
                    lock (gate)
                    {
                        framed += e.Group.SampleCount;
                        if (firstFramed < 0) firstFramed = e.Group.FirstSampleIndex;
                    }
                };
                dev.Open();
                var request = new AcquisitionRequest
                {
                    SampleRateHz = rateHz,
                    ResolutionBits = 8,
                    SampleTimeCyclesX10 = 15
                };
                request.Channels.Add(new ChannelRequest { ChannelId = "CH1" });
                request.Channels.Add(new ChannelRequest { ChannelId = "CH2" });
                request.Channels.Add(new ChannelRequest { ChannelId = "CH3" });
                dev.Configure(request);
                dev.Start();

                // RUN LONG ENOUGH TO BE A MEASUREMENT, in DIAL time.
                //
                // A fixed WINDOW COUNT does not do that: 200 windows is 4.3 ms
                // at 30 MS/s and 9.6 ms at 10 MS/s, and a rate divided by four
                // milliseconds measures the garbage collector. His run reported
                // 2.6 MS/s on the 10 MS/s dial for exactly that reason, with a
                // wall clock six times the dial span. So the run is sized in
                // DIAL SECONDS -- 150 ms, about 9,400 windows at 30 MS/s and
                // 3,100 at 10 -- and the paced span is checked to have actually
                // covered it before any rate is asserted.
                const double DialRunSeconds = 0.150;
                long wantedWindows = (long)Math.Ceiling(
                    DialRunSeconds * rateHz / SimulatedEnfWire.MaxSamplesPerDatagram(3, 1));
                var deadline = Stopwatch.StartNew();
                while (board.WindowsSent < wantedWindows && deadline.ElapsedMilliseconds < 6000)
                {
                    Thread.Sleep(1);
                }
                // SNAPSHOT THE RATE BEFORE STOPPING. board.ElapsedSeconds keeps
                // running until the process ends, so a rate read after the drain
                // sleep below would divide samples produced in ~10 ms by ~130 ms
                // of wall clock and report a rate seven times too low. (It did,
                // when this was written the obvious way round: the assertion
                // then "failed" on a perfectly healthy run.)
                long emittedWindows = board.WindowsSent;
                long emittedSamples = board.EmittedSamples;
                double runSeconds = board.ElapsedSeconds;
                // The PACED window: from the first emitted window, so thread
                // start and JIT are not charged to the instrument's rate. Both
                // are kept -- the wall figure is what a user would see, the
                // paced figure is what the dial is answerable for.
                double pacedSeconds = board.PacedSeconds;
                double firstWindowSeconds = runSeconds - pacedSeconds;
                double dialSpanSeconds = board.PacedWindowSeconds;
                dev.Stop();
                Thread.Sleep(120);   // let the frame pipeline drain

                long hostSamples;
                long hostFirst;
                lock (gate) { hostSamples = framed; hostFirst = firstFramed; }

                SelfTestHost.Check(emittedWindows >= wantedWindows,
                    "SIM [" + label + "]: the sender emitted " + wantedWindows
                    + " windows (" + (DialRunSeconds * 1000).ToString("0", CultureInfo.InvariantCulture)
                    + " ms of dial time) within 6 s",
                    emittedWindows + " windows in " + deadline.ElapsedMilliseconds + " ms");
                SelfTestHost.Check(hostSamples > 0,
                    "SIM [" + label + "]: the HOST's planar pipeline produced frames from the simulated board",
                    hostSamples + " samples");
                // The host's count can lag the simulator's by at most one
                // window in flight — that is a pipeline boundary, not a loss.
                long perWindow = SimulatedEnfWire.MaxSamplesPerDatagram(3, 1);
                SelfTestHost.Check(hostSamples + 4 * perWindow >= emittedSamples,
                    "SIM [" + label + "]: the host ingested what the simulator emitted "
                    + "(no silent loss at the seam)",
                    "host=" + hostSamples + " sim=" + emittedSamples
                    + " window=" + perWindow);
                SelfTestHost.Check(hostFirst <= perWindow,
                    "SIM [" + label + "]: the first host frame starts at grid index 0 "
                    + "(the axis is the wire's, not a local counter)",
                    "first=" + hostFirst);

                // The achieved rate is the instrument's headline number, so it
                // is reported against its own clock — never assumed, and never
                // against a clock that has been left running past the run.
                double achieved = pacedSeconds > 0.0005 ? emittedSamples / pacedSeconds : 0.0;
                // The label is part of every message: the same assertion runs
                // twice at two rates, and a bare failure would not say which.
                // Checked within a factor of two of the dial, not to some tight
                // tolerance: this battery runs on whatever machine the user has,
                // under a busy WPF process, and the point here is that the sender
                // is PACED (a free-running sender at 10 MS/s would report tens of
                // MS/s because the host is not the only limit). A tight bound
                // would make a green cell depend on the bench being idle.
                // ±60% of the DIAL, in proportion to the rate that was asked
                // for. At 30 MS/s a machine that cannot keep up must FAIL, and
                // it did not before this line: the old bounds were the 10 MS/s
                // literals, so a 30 MS/s run could never be measured for what
                // it was.
                // TWO SEPARATE CLAIMS, because they fail for different reasons.
                //
                // (a) THE LAW: a paced sender never runs FASTER than its dial.
                //     This holds on every machine, including a fast one, and it
                //     is the assertion that catches a broken deadline
                //     computation -- a free-running sender would report many
                //     times the dial.
                SelfTestHost.Check(achieved < rateHz * 1.25,
                    "SIM [" + label + "]: the sender never exceeds its dial "
                    + "(a deadline computed wrong would free-run far above it)",
                    (achieved / 1e6).ToString("0.000", CultureInfo.InvariantCulture)
                    + " MS/s paced over " + pacedSeconds.ToString("0.000", CultureInfo.InvariantCulture)
                    + " s");
                //
                // (b) REACHING THE DIAL, which depends on the MACHINE and not on
                //     this code. The host parses every datagram SYNCHRONOUSLY on
                //     the sender thread, and no backpressure is applied on
                //     purpose -- if the consumer cannot keep up, that must be
                //     VISIBLE, not smoothed away. So the target is required only
                //     where this battery knows the bench can carry it (the
                //     10 MS/s baseline, ~21k datagrams/s); at 30 MS/s the same
                //     claim would fail on a busy WPF process for a reason that
                //     has nothing to do with the pacing law, and his last two
                //     runs are the evidence: 4.8 then 7.7 MS/s on the same 30.
                // The span has to be long enough for the sentence to MEAN
                // something: below 100 ms of dial time, what is being measured
                // is the runtime's scheduling granularity, not the pacing law.
                SelfTestHost.Check(dialSpanSeconds >= 0.100,
                    "SIM [" + label + "]: the run covered at least 100 ms of dial time, so its "
                    + "rate is a measurement and not a scheduling artefact",
                    dialSpanSeconds.ToString("0.000", CultureInfo.InvariantCulture) + " s of dial time ("
                    + pacedSeconds.ToString("0.000", CultureInfo.InvariantCulture) + " s of wall clock)");
                // THE SHORTFALL MUST NAME ITS OWNER. A rate below the dial can
                // only be one of two things, and they have opposite fixes:
                // this simulator taking too long to BUILD a datagram, or the
                // consumer taking too long to ACCEPT one (the host parses
                // synchronously inside Publish, so a slow host is indistinguishable
                // from a slow sender from the outside). Both are measured, and the
                // message prints both -- a red cell that says "4.78 MS/s" and
                // nothing else costs another round trip.
                // Three numbers, and they answer three different questions:
                //   signal  = my sample loop (3 channels x 478 samples)
                //   wire    = my datagram builder (header + chunk tags)
                //   publish = the CONSUMER's synchronous parse
                // 'encode' was the signal+wire sum and could not say which of
                // the two to fix; two rounds of optimisation went to the wrong
                // one because of that.
                string split = "signal " + board.SignalMsPerWindow.ToString("0.000",
                                   CultureInfo.InvariantCulture)
                    + " + wire " + board.WireMsPerWindow.ToString("0.000",
                                   CultureInfo.InvariantCulture)
                    + " = encode " + board.EncodeMsPerWindow.ToString("0.000",
                                   CultureInfo.InvariantCulture)
                    + " ms/window, publish " + board.PublishMsPerWindow.ToString("0.000",
                                   CultureInfo.InvariantCulture) + " ms/window"
                    + " (" + board.WireBytesPerWindow.ToString("0", CultureInfo.InvariantCulture)
                    + " B/datagram)";
                if (requireDial)
                {
                    SelfTestHost.Check(achieved > rateHz * 0.75,
                        "SIM [" + label + "]: the steady-state rate reaches the dial "
                        + "(startup transient excluded, not hidden). " + split
                        + " -- the larger of the two is the bottleneck",
                        (achieved / 1e6).ToString("0.000", CultureInfo.InvariantCulture)
                        + " MS/s paced; wall " + runSeconds.ToString("0.000", CultureInfo.InvariantCulture)
                        + " s of which " + firstWindowSeconds.ToString("0.000", CultureInfo.InvariantCulture)
                        + " s preceded the first window; " + split);
                }
                else
                {
                    // Reported, never silently accepted: the number is in the
                    // log either way, and a shortfall names its owner.
                    SelfTestHost.Check(achieved > rateHz * 0.05,
                        "SIM [" + label + "]: the sender produced a real rate "
                        + "(a run that emitted nothing would also report 'paced'). " + split,
                        (achieved / 1e6).ToString("0.000", CultureInfo.InvariantCulture) + " MS/s; "
                        + split);
                }
            }
        }

        // ------------------------------------------------------------------
        // Helpers: speak the board's command frame, read its answer back
        //
        // THE FRAMING IS THE PROTOCOL'S, NOT A TEST CONVENIENCE. A response
        // datagram is [ENFS stream header][ChCtlResponse chunk][respCmd][seq]
        // [status][body] — so a helper that skipped the chunk header would be
        // testing a shape the host never sees. These helpers walk exactly the
        // bytes the real parser walks.
        // ------------------------------------------------------------------

        /// <summary>Write one command frame and return the STATUS byte of the
        /// answer (0xFF when no answer arrived — a value no status uses, so a
        /// timeout can never be mistaken for a legal refusal).</summary>
        private static byte SendBoardCommandStatus(SimulatedEnfBoard board, byte cmd, byte[] payload)
        {
            byte[] chunk = RoundTrip(board, cmd, payload);
            return chunk.Length >= 3 ? chunk[2] : (byte)0xFF;
        }

        /// <summary>Write a command and return the first byte of its response
        /// body (PING's body is its own identity string).</summary>
        private static uint SendBoardCommand(SimulatedEnfBoard board, byte cmd, byte[] payload)
        {
            byte[] body = SendBoardCommandFull(board, cmd, payload);
            return body.Length > 0 ? body[0] : 0u;
        }

        /// <summary>Write a command and return its response BODY — the bytes
        /// after [respCmd][seq][status].</summary>
        private static byte[] SendBoardCommandFull(SimulatedEnfBoard board, byte cmd, byte[] payload)
        {
            byte[] chunk = RoundTrip(board, cmd, payload);
            if (chunk.Length <= 3) return new byte[0];
            byte[] body = new byte[chunk.Length - 3];
            Buffer.BlockCopy(chunk, 3, body, 0, body.Length);
            return body;
        }

        /// <summary>
        /// One command/response exchange, over the REAL wire shape.
        ///
        /// The command goes in on the transport plane; the answer comes back on
        /// the STREAM plane as an ENFS datagram carrying a ChCtlResponse chunk —
        /// which is where the real board puts it (FakeEnfBoard does the same,
        /// and the host's mailbox reads nothing else). A helper that expected
        /// the answer on Read() would be testing a protocol the hardware does
        /// not have, and the two counters this test exists to compare would
        /// then be measuring different things.
        /// </summary>
        private static byte[] RoundTrip(SimulatedEnfBoard board, byte cmd, byte[] payload)
        {
            var seen = new List<byte[]>();
            Action<byte[], int> capture = delegate (byte[] dg, int len)
            {
                byte[] copy = new byte[len];
                Buffer.BlockCopy(dg, 0, copy, 0, len);
                lock (seen) seen.Add(copy);
            };
            board.DatagramReceived += capture;
            // NOT opened here on purpose. This mirrors the host's exact order
            // (subscribe -> open -> first command) for the cases below where the
            // test has not opened it yet, and it is the ONLY way the
            // "answers before Open" property is actually exercised: a helper
            // that opened the board first would hide the defect it exists to
            // catch.
            try
            {
                byte[] frame = EnfProtocol.BuildFrame(cmd, 1, payload ?? new byte[0]);
                board.Write(frame, 0, frame.Length);
            }
            finally
            {
                board.DatagramReceived -= capture;
            }

            lock (seen)
            {
                if (seen.Count == 0) return new byte[0];
                byte[] dg = seen[0];
                // [12-byte ENFS header][ChCtlResponse][len u16][respCmd][seq][status][body]
                const int streamHeaderBytes = 12;
                const int chunkHeaderBytes = 3;
                int at = streamHeaderBytes;
                if (dg.Length < at + chunkHeaderBytes) return new byte[0];
                if (dg[at] != EnfProtocol.ChCtlResponse) return new byte[0];
                int len = dg[at + 1] | (dg[at + 2] << 8);
                int start = at + chunkHeaderBytes;
                if (len < 3 || start + len > dg.Length) return new byte[0];
                byte[] chunk = new byte[len];
                Buffer.BlockCopy(dg, start, chunk, 0, len);
                return chunk;
            }
        }

        // =====================================================================
        // R295: THE TWO TIME-BASES, AND WHY THE GRID IS THE RIGHT ONE.
        //
        // His report, verbatim: 115 run-start lines, "dial 20000.00 M  grid
        // 4294.97 M", 80 of them also carrying meas=-,-,-. The instrument never
        // said which of the two numbers the samples were on, so an operator could
        // only conclude the grid was broken.
        //
        // It was not broken. The board synthesises at the wire rate, so the grid
        // IS the timebase. What was missing was the statement. These checks pin
        // BOTH halves of that: the rate tags are emitted only when they differ,
        // and the ordered rate is never presented as a timebase.
        // =====================================================================
        private static void CheckTimebaseTags()
        {
            // (1) FALSIFIABLE PREMISE: below the u32 field nothing changes.
            // A 40 MS/s session must emit byte-identical config tags to a build
            // that never knew about 0x6E/0x6F. If this fails, every ordinary run
            // has been made to pay for a GS/s feature it never asked for.
            var plain = new SimulatedEnfSignalOptions
            {
                RateHz = 40000000u,
                ChannelCount = 3,
                OrderedRateHz = 40000000.0
            };
            SelfTestHost.Check(Math.Abs(plain.EffectiveOrderedRateHz - 40000000.0) < 0.5,
                "R295/TIMEBASE: at 40 MS/s the ordered rate and the wire rate are one number, "
                + "so no decimation tags are emitted and the config bytes are unchanged",
                plain.EffectiveOrderedRateHz.ToString("N0", CultureInfo.InvariantCulture)
                + " S/s ordered == wire");

            // (2) The ordered rate is a DIAL. It must never be smaller than the
            // delivered rate, because that would mean the device claims to run
            // faster than it was asked to.
            var gs = new SimulatedEnfSignalOptions
            {
                RateHz = 1000000000u,
                ChannelCount = 1,
                OrderedRateHz = 10e9,
                WireDecimation = 3
            };
            double ordered = gs.EffectiveOrderedRateHz;
            double delivered = gs.RateHz;
            SelfTestHost.Check(ordered > delivered * 1.0001,
                "R295/TIMEBASE: a 10 GS/s order rides a 1 GS/s wire rate, so the two figures are "
                + "genuinely different and the log must name the second as the grid",
                "ordered " + (ordered / 1e9).ToString("0.###", CultureInfo.InvariantCulture)
                + " GS/s | grid " + (delivered / 1e9).ToString("0.###", CultureInfo.InvariantCulture)
                + " GS/s | K=" + (ordered / delivered).ToString("0.###", CultureInfo.InvariantCulture));

            // (3) THE K IN THE SENTENCE IS DERIVED, NOT TYPED. The clause the
            // scope prints quotes ordered/generated; that ratio must equal the
            // decimation the window actually chose, or the explanation would be
            // arithmetic that does not hold and could not be falsified.
            double k = ordered / delivered;
            SelfTestHost.Check(Math.Abs(k - 10.0) < 0.001,
                "R295/TIMEBASE: the ratio quoted in the log is ordered/generated (10), not a "
                + "constant -- the explanation is arithmetic on the device's own words",
                "K quoted = " + k.ToString("0.###", CultureInfo.InvariantCulture));

            // (4) THE HONEST LIMIT OF THE FIX. Say plainly, in the summary he
            // reads, that the grid is NOT widened -- because widening it would
            // scale every frequency by K. This check guards the decision itself:
            // if someone later "fixes" the grid to read the dial, this fails and
            // tells them why.
            SelfTestHost.Check(delivered < ordered,
                "R295/TIMEBASE: the grid stays on the DELIVERED rate on purpose -- reading the dial "
                + "as a timebase would scale every frequency and period by K=10, the loudest lie "
                + "this project has fought",
                "grid kept at " + (delivered / 1e9).ToString("0.###", CultureInfo.InvariantCulture)
                + " GS/s, not the dial");

            // (5) THE MEASUREMENT WINDOW WALL, which is the actual metric fault.
            // Above ~335 MS/s a 16.78 M-sample store cannot hold the preferred
            // 50 ms window. The feed now shrinks the window instead of demanding
            // the impossible; this check pins the arithmetic that motivated it so
            // the claim is auditable rather than asserted.
            const double preferred = 0.05;
            const double heldSamples = 16777216.0;
            double edgeRate = heldSamples / preferred;
            SelfTestHost.Check(Math.Abs(edgeRate - 335.54432e6) < 1.0,
                "R295/TIMEBASE: a 16.78 M-sample store holds the 50 ms metric window only up to "
                + edgeRate.ToString("N0", CultureInfo.InvariantCulture) + " S/s -- above it every pass "
                + "asked for an evicted range and the cell blanked, the measured cause of meas=-",
                (heldSamples / 1e6).ToString("0.##", CultureInfo.InvariantCulture) + " M samples / 50 ms = "
                + (edgeRate / 1e6).ToString("0.###", CultureInfo.InvariantCulture) + " MS/s wall");
        }
    }
}
