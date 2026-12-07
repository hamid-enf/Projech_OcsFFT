// =====================================================================
// ENF OcsFFT — Transport / EnfDevice.Logic.cs (partial)
// ---------------------------------------------------------------------------
// R160 — the Logic Analyzer's REAL source. Four commands and one honest
// state machine:
//
//   SetLogic(rate, depth, trigger, pre)  -> the board echoes its own numbers
//   ArmLogic()                            -> the port starts timer + DMA
//   StopLogic()                           -> stop, keep the record
//   ReadLogicBlock(from, pairs)           -> one run-length block
//   CaptureRecord(...)                    -> probe the budget, arm, pull EVERY block and
//                                            assemble the record
//
// A build with no logic engine answers ST_UNSUPPORTED; this half turns that
// into a named exception, and the window prints it — the analyzer never
// pretends it captured something.
// =====================================================================

using System;
using System.Collections.Generic;
using System.IO;
using Enf.OcsFFT.Core.Devices;
using System.Globalization;
using System.Threading;
using System.Diagnostics;
using Enf.OcsFFT.Core.Signals;

namespace Enf.OcsFFT.Transport
{
    public sealed partial class EnfDevice
    {
        /// <summary>The board's own echo of a SET_LOGIC.</summary>
        public sealed class EnfLogicEcho
        {
            public int RateHz;
            public int Depth;
            public ushort TriggerMask;
            public ushort TriggerValue;
            public ushort PreSamples;
            public int Groups;      // R161 (0x01 Port H, 0x02 Port D, 0x03 both)
            public int DepthMax;    // R163: the PORT's own record budget (0 = not reported)
            public bool MaxPerf;    // R174.12: hardware Max-Performance state (tag 0x58)
            public ushort LaneMask = 0xFFFF; // R189: active RLE lane bitmask (tag 0x5A)
            public uint PullCfg;    // 2 bits/lane GPIO PUPDR bias (tag 0x5F)
            internal bool HasTrigger;
            internal bool HasPreSamples;
            internal bool HasMaxPerf;
            internal bool HasLaneMask;
            internal bool HasPullCfg;
        }

        /// <summary>R163: what one capture actually was — the words plus the
        /// board's own budget, so the window can say "clamped" instead of
        /// pretending it captured more than the port can hold.</summary>
        public sealed class EnfLogicCapture
        {
            public ushort[] Words;
            public int RequestedDepth;
            public int Depth;
            public int DepthMax;
            public int Groups;
            public int ActualRateHz;
            public bool Triggered;
            public bool AutoRolled;
            /// <summary>One finite snapshot was searched because stream arm is unsupported.</summary>
            public bool FiniteFallback;
            /// <summary>Long window assembled on the PC from a stream, not a larger board DMA allocation.</summary>
            public bool HostAssembled;
            public int TriggerSampleIndex = -1;
            /// <summary>Independent custom end event, relative to the returned window; -1 when absent.</summary>
            public int RangeEndSampleIndex = -1;
            /// <summary>R170: what the pull had to work around (empty first
            /// read, a retry), or empty when the first attempt was clean.</summary>
            public string Note = string.Empty;
            public bool Clamped { get { return !HostAssembled && DepthMax > 0 && RequestedDepth > DepthMax; } }
        }

        // Last acknowledged control state plus an explicit uncertainty bit.
        // A timeout can mean the board applied a command whose ACK was lost.
        private bool _logicMaxPerfActive, _logicMaxPerfStateUnknown;
        private bool _logicMaxPerfTransition, _logicConfiguring;
        private long _pwmSafetyEpoch; // incremented even for an unsuccessful ON attempt
        // A failed ADC STOP is separate from MAXPERF's own state. An OFF ACK
        // alone cannot prove the ADC stopped, including an earlier Scope STOP.
        private bool _logicAdcStopUnconfirmed;

        /// <summary>True only for the last acknowledged ON with no later
        /// uncertain/in-flight transition; an ACK is not a hardware measurement.</summary>
        public bool IsLogicMaxPerfActive
        {
            get { lock (_gate) { return _logicMaxPerfActive && !_logicMaxPerfStateUnknown && !_logicMaxPerfTransition; } }
        }

        /// <summary>A request is in flight or its outcome was not confirmed.
        /// Explicitly disable and receive an OK before treating it as off.</summary>
        public bool IsLogicMaxPerfStateUnknown
        {
            get { lock (_gate) { return _logicMaxPerfStateUnknown || _logicMaxPerfTransition; } }
        }

        /// <summary>Send SET_LOGIC and verify the echo is what we asked for
        /// (the app's law everywhere: the board's integers are the truth;
        /// R174.12 accepts the exact TIM4 240 MHz quantized rate echoed by silicon).</summary>
        public EnfLogicEcho SetLogic(int rateHz, int depth, ushort triggerMask,
            ushort triggerValue, ushort preSamples, int groups = LogicLaws.GroupBoth)
        {
            return SetLogic(rateHz, depth, triggerMask, triggerValue, preSamples, groups, 0xFFFF);
        }

        /// <summary>R189: SET_LOGIC with active RLE lane_mask (0x5A) so disabled
        /// noisy/toggling channels produce zero RLE wire overhead.</summary>
        public EnfLogicEcho SetLogic(int rateHz, int depth, ushort triggerMask,
            ushort triggerValue, ushort preSamples, int groups, ushort laneMask)
        {
            return SetLogic(rateHz, depth, triggerMask, triggerValue, preSamples, groups, laneMask, 0u);
        }

        /// <summary>SET_LOGIC with explicit active RLE lane_mask (0x5A) and
        /// per-lane hardware GPIO PUPDR pull configuration (0x5F).</summary>
        public EnfLogicEcho SetLogic(int rateHz, int depth, ushort triggerMask,
            ushort triggerValue, ushort preSamples, int groups, ushort laneMask, uint pullCfg)
        {
            bool requestedMaxPerf;
            bool includePull;
            lock (_gate)
            {
                if (_logicMaxPerfStateUnknown || _logicMaxPerfTransition || _logicConfiguring)
                    throw new InvalidOperationException("SET_LOGIC: MAXPERF is unconfirmed or changing; confirm it first.");
                _logicConfiguring = true;
                requestedMaxPerf = _logicMaxPerfActive;
                includePull = (_caps != null && _caps.SupportsLaPullConfig) || pullCfg != 0u;
            }
            try
            {
                int quantizedHz = LogicLaws.QuantizeTimerRate(rateHz);
                // SET_LOGIC is sticky. Always transmit the requested mask, even
                // the all-lanes sentinel, so a previous subset cannot persist.
                byte[] payload = includePull
                    ? LogicBlock.BuildConfig(rateHz, depth, triggerMask,
                        triggerValue, preSamples, groups, requestedMaxPerf, laneMask,
                        pullCfg, true)
                    : LogicBlock.BuildConfig(rateHz, depth, triggerMask,
                        triggerValue, preSamples, groups, requestedMaxPerf, laneMask);
                EnfCtlResponse response = SendCommand(EnfProtocol.CmdSetLogic, payload,
                    _options.CommandTimeoutMs, 2);
                RequireOk(response, "SET_LOGIC");
                EnfLogicEcho echo = ParseLogicEcho(response.Body);
                if ((echo.RateHz != rateHz && echo.RateHz != quantizedHz)
                    || echo.Depth != depth || echo.Groups != groups
                    || (echo.HasTrigger && (echo.TriggerMask != triggerMask || echo.TriggerValue != triggerValue))
                    || (echo.HasPreSamples && echo.PreSamples != preSamples)
                    || (echo.HasMaxPerf && echo.MaxPerf != requestedMaxPerf)
                    || (echo.HasLaneMask && echo.LaneMask != laneMask)
                    || (echo.HasPullCfg && echo.PullCfg != pullCfg))
                {
                    throw new InvalidOperationException("SET_LOGIC echo disagrees with the request: asked "
                        + rateHz + " Hz / " + depth + " samples / groups 0x"
                        + groups.ToString("X2", CultureInfo.InvariantCulture)
                        + " / trig 0x" + triggerMask.ToString("X4", CultureInfo.InvariantCulture)
                        + ":0x" + triggerValue.ToString("X4", CultureInfo.InvariantCulture)
                        + " / pre " + preSamples
                        + " / lanes 0x" + laneMask.ToString("X4", CultureInfo.InvariantCulture)
                        + ", the board echoed "
                        + echo.RateHz + " Hz / " + echo.Depth + " samples / groups 0x"
                        + echo.Groups.ToString("X2", CultureInfo.InvariantCulture)
                        + " / trig 0x" + echo.TriggerMask.ToString("X4", CultureInfo.InvariantCulture)
                        + ":0x" + echo.TriggerValue.ToString("X4", CultureInfo.InvariantCulture)
                        + " / pre " + echo.PreSamples
                        + " / lanes 0x" + echo.LaneMask.ToString("X4", CultureInfo.InvariantCulture) + ".");
                }
                return echo;
            }
            finally { lock (_gate) { _logicConfiguring = false; } }
        }

        /// <summary>R174.12 / R187: toggle hardware Max-Performance mode on the STM32H7
        /// (quiesces ADC streaming, DAC/AWG, boot 20 kHz TestTones, and PWM
        /// Pattern DMA2 transfers, unlocking TIM4 / 5 (48 MS/s) request ceiling. Synchronizes host _state
        /// via Stop() before enabling, and re-applies any active host DAC/AWG
        /// waveforms via ReapplyActiveDacCalibration() upon disabling.</summary>
        public bool SetLogicMaxPerf(bool enable)
        {
            bool priorUnknown, priorActive, wasStreaming;
            lock (_gate)
            {
                if (_logicMaxPerfTransition || _logicConfiguring || _starting || _configuring || _stopping || _closing)
                    throw new InvalidOperationException("LOGIC_MAXPERF: another acquisition or logic transition is in progress.");
                if (_state == DeviceState.Disconnected)
                    throw new InvalidOperationException("LOGIC_MAXPERF: open the device first.");
                if (enable && _logicAdcStopUnconfirmed)
                {
                    _logicMaxPerfStateUnknown = true;
                    throw new InvalidOperationException("LOGIC_MAXPERF: prior ADC STOP is unconfirmed; reset the board and reconnect.");
                }
                priorUnknown = _logicMaxPerfStateUnknown;
                priorActive = _logicMaxPerfActive;
                wasStreaming = _state == DeviceState.Streaming
                    || (_state == DeviceState.Faulted && _sid != 0);
                if (enable) unchecked { _pwmSafetyEpoch++; }
                _logicMaxPerfTransition = true;
                // Reserve before STOP or sending: a failure/timeout cannot
                // prove what the hardware is doing, even if its ACK was lost.
                _logicMaxPerfStateUnknown = true;
            }
            try
            {
                if (enable && wasStreaming)
                {
                    try { Stop(); }
                    catch
                    {
                        lock (_gate) { _logicAdcStopUnconfirmed = true; }
                        throw; // refusal is not a successful quiesce
                    }
                    // Another STOP can finish between the state snapshot and
                    // this call; a no-op Stop must not erase its refusal.
                    lock (_gate)
                    {
                        if (_logicAdcStopUnconfirmed)
                            throw new InvalidOperationException("LOGIC_MAXPERF: ADC STOP remains unconfirmed.");
                    }
                }
                byte[] payload = new byte[] { (byte)(enable ? 1 : 0) };
                EnfCtlResponse response = SendCommand(EnfProtocol.CmdLogicMaxPerf, payload,
                    _options.CommandTimeoutMs, 2);
                if (response != null && response.Status == EnfProtocol.StBusy)
                {
                    try { StopLogic(); } catch { }
                    response = SendCommand(EnfProtocol.CmdLogicMaxPerf, payload,
                        _options.CommandTimeoutMs, 2);
                }
                if (response != null && response.Status == EnfProtocol.StOk)
                {
                    bool allowDacRestore;
                    lock (_gate)
                    {
                        if (_closing || _state == DeviceState.Disconnected)
                            throw new InvalidOperationException("LOGIC_MAXPERF: device closed during the transition; state is unconfirmed.");
                        _logicMaxPerfActive = enable;
                        _logicMaxPerfStateUnknown = _logicAdcStopUnconfirmed;
                        allowDacRestore = !_logicAdcStopUnconfirmed;
                    }
                    // OFF of MAXPERF does not repair a failed ADC STOP. Do not
                    // automatically restart a competing output in that case.
                    if (!enable && allowDacRestore)
                    {
                        try { ReapplyActiveDacCalibration(); } catch { }
                    }
                    return true;
                }
                if (response != null && response.Status == EnfProtocol.StBadCmd)
                {
                    // An explicitly unsupported command cannot turn a known
                    // OFF state ON; it cannot resolve a previously unknown/ON one.
                    lock (_gate)
                    {
                        if (!priorUnknown && !priorActive && !_logicAdcStopUnconfirmed
                            && !_closing && _state != DeviceState.Disconnected)
                            _logicMaxPerfStateUnknown = false;
                    }
                    return false;
                }
                RequireOk(response, "LOGIC_MAXPERF");
                return true;
            }
            finally { lock (_gate) { _logicMaxPerfTransition = false; } }
        }

        /// <summary>Start the port's logic engine.</summary>
        public void ArmLogic()
        {
            EnfCtlResponse response;
            try { response = SendCommand(EnfProtocol.CmdLogicArm, new byte[0],
                _options.CommandTimeoutMs, 2); }
            catch (Exception)
            {
                // A missing ACK is NOT evidence that ARM was not executed.
                // If STOP cannot be acknowledged, propagate that stronger
                // uncertainty instead of permitting another acquisition.
                StopLogic();
                throw;
            }
            if (response == null)
            { StopLogic(); throw new TimeoutException("LOGIC_ARM had no acknowledgement; STOP confirmed, no capture published."); }
            if (response.Status != EnfProtocol.StOk)
                throw new InvalidOperationException(DescribeArmRefusal(response));
        }

        /// <summary>R171.2 (his bench: "status 0x06 overrun" and nothing to act
        /// on): the firmware carries the PORT's own code in the refusal's body
        /// — [0x01 version][int8 code] — so the sentence names the exact call
        /// that failed instead of a class. A firmware that predates the body
        /// answers with an empty one; the message is then the status alone.</summary>
        private static string DescribeArmRefusal(EnfCtlResponse response)
        {
            string text = "LOGIC_ARM refused: status 0x"
                + response.Status.ToString("X2", CultureInfo.InvariantCulture)
                + " (" + StatusText(response.Status) + ")";
            if (response.Body == null || response.Body.Length < 2 || response.Body[0] != 0x01)
            {
                return text + " — the board did not say which call failed (a flash "
                    + "before R171.2); the numbers were accepted, so this is the engine's "
                    + "own transfer path.";
            }
            int code = (sbyte)response.Body[1];
            string why;
            switch (code)
            {
                case -1: why = "the CONFIG was refused (rate, depth, groups or the pace period)"; break;
                case -2: why = "the pace timer (TIM4) belongs to a PWM output — stop that output first"; break;
                case -3: why = "the Port H DMA stream would not INITIALISE (HAL_DMA_Init)"; break;
                case -4: why = "the Port H DMA stream would not START (HAL_DMA_Start)"; break;
                case -5: why = "the Port D DMA stream would not INITIALISE (HAL_DMA_Init)"; break;
                case -6: why = "the Port D DMA stream would not START (HAL_DMA_Start)"; break;
                case -7: why = "the pace timer would not INITIALISE (HAL_TIM_Base_Init)"; break;
                case -8: why = "the pace timer would not START (HAL_TIM_Base_Start)"; break;
                case -9: why = "every free DMA2 stream is owned by a running pattern output"; break;
                default: why = "an unnamed port refusal (" + code.ToString(CultureInfo.InvariantCulture) + ")"; break;
            }
            return text + " — the port says: " + why + ".";
        }

        private readonly object _logicPushGate = new object();
        private readonly Queue<EnfLogicStreamEvent> _logicPushQueue = new Queue<EnfLogicStreamEvent>();
        private volatile bool _logicPushActive;
        private bool _logicPushHasSample;
        private uint _logicPushExpectedSample;
        private bool _logicPushHasSequence;
        private ushort _logicPushLastSequence;
        // R667 (A-PC-01): true once this run has adopted a push sequence
        // ORIGIN it could not verify. The stream's own u16 sequence starts
        // at zero on arm, so a first event numbered zero proves we are at
        // the beginning; a first event numbered anything else proves we
        // are NOT, and says nothing about how much came before it.
        private bool _logicPushOriginUnverified;
        private ushort _logicPushOriginSequence;
        private bool _logicPushQueueOverflowed;
        private long _logicPushQueueRejectedEvents;
        private const int LogicPushQueueCap = 16384;

        // =================================================================
        // R668 (A-PC-05): AN ITEM CAP IS NOT A MEMORY BOUND.
        //
        // LogicPushQueueCap bounds the number of BOXES. Nothing bounded
        // what is in them. Each queued EnfLogicStreamEvent owns its
        // BlockBytes array, and a logic block is whatever the board
        // chose to send: the small RLE blocks of a quiet bus are a few
        // hundred bytes, and a busy bus at a high rate fills the
        // transport's whole datagram. 16384 events is therefore
        // somewhere between about 5 MB and, at a 64 KiB block, ONE
        // GIGABYTE — and the number the code checked was the same 16384
        // in both cases.
        //
        // This is the identical defect B5 found in the recorder queue
        // one round ago ("an item bound of 1000 spans 10^6 samples"),
        // in a different queue, and the cure is the same one: count the
        // bytes as well, and refuse on whichever bound is reached
        // first. 64 MiB is chosen to be larger than any legitimate
        // backlog (at 2 MS/s with 16 lanes the push stream is about
        // 4 MB/s, so this is a 16-second cushion) and small enough that
        // a wedged consumer cannot take the application down with it.
        // =================================================================
        private const long LogicPushQueueByteBudget = 64L << 20;
        private long _logicPushQueuedBytes;
        private long _logicPushPeakQueuedBytes;
        private long _logicPushByteBudgetRefusals;

        /// <summary>R668 (A-PC-05): bytes of block payload currently
        /// waiting in the host queue. The quantity the old cap could not
        /// see.</summary>
        public long LogicPushQueuedBytes
        {
            get { lock (_logicPushGate) { return _logicPushQueuedBytes; } }
        }

        /// <summary>R668 (A-PC-05): the high-water mark since arm — what
        /// the run actually needed, so the budget can be judged against
        /// evidence instead of opinion.</summary>
        public long LogicPushPeakQueuedBytes
        {
            get { lock (_logicPushGate) { return _logicPushPeakQueuedBytes; } }
        }

        /// <summary>R668 (A-PC-05): events refused because the BYTE
        /// budget was reached while the item cap still had room. A
        /// non-zero value here is the proof that counting items was
        /// never enough.</summary>
        public long LogicPushByteBudgetRefusals
        {
            get { return Interlocked.Read(ref _logicPushByteBudgetRefusals); }
        }

        /// <summary>Compatibility counter for the withdrawn push-queue
        /// resume path. Always zero for a new run: overflow is terminal
        /// because the successor sequence origin is not certifiable.</summary>
        public long LogicPushResumedGaps
        {
            get { return Interlocked.Read(ref _logicPushResumedGaps); }
        }
        private long _logicPushResumedGaps;

        /// <summary>R668 (A-PC-08): events rejected by the CURRENT, not
        /// yet drained, overflow episode. Published so the seam the
        /// consumer inserts can carry the number instead of "unknown".</summary>
        public long LogicPushPendingGapEvents
        {
            get { lock (_logicPushGate) { return _logicPushPendingGapEvents; } }
        }
        private long _logicPushPendingGapEvents;

        private static int BlockByteCost(EnfLogicStreamEvent ev)
        {
            // The queue holds the event object and its payload. The
            // object header and the three fields are tiny next to the
            // array, but a stream of EMPTY loss-only events must not be
            // free either, or a flood of them would still be unbounded.
            return 64 + (ev != null && ev.BlockBytes != null ? ev.BlockBytes.Length : 0);
        }

        /// <summary>Number of push events rejected by the bounded host queue
        /// since the last arm/reset; not a count of samples lost. A saturated
        /// value is a lower bound. An overflow makes the suffix unknowable.</summary>
        public long LogicPushQueueRejectedEvents
        {
            get { return Interlocked.Read(ref _logicPushQueueRejectedEvents); }
        }

        private void DrainParserLogicPushLocked()
        {
            List<EnfLogicStreamEvent> src = _parser.LogicStreamEvents;
            if (src.Count == 0) return;
            lock (_logicPushGate)
            {
                for (int i = 0; i < src.Count; i++)
                {
                    int cost = BlockByteCost(src[i]);
                    bool itemFull = _logicPushQueue.Count >= LogicPushQueueCap;
                    // R668 (A-PC-05): the second bound. An event is
                    // admitted only if BOTH the box count and the byte
                    // budget have room for it.
                    bool byteFull = _logicPushQueuedBytes + cost > LogicPushQueueByteBudget;
                    if (_logicPushQueueOverflowed || itemFull || byteFull)
                    {
                        // Preserve the entire queued prefix. Once any event is
                        // rejected its contents are unknown, so reject every
                        // following event until the queue has been drained and
                        // the consumer has been handed a DECLARED seam; do not
                        // splice a later suffix into the now-discontinuous
                        // queue (R668/A-PC-08 resumes after that seam, which is
                        // a different thing from splicing over it).
                        _logicPushQueueOverflowed = true;
                        EnfFaultCounters.Increment(ref _logicPushQueueRejectedEvents);
                        if (byteFull && !itemFull)
                            EnfFaultCounters.Increment(ref _logicPushByteBudgetRefusals);
                        if (_logicPushPendingGapEvents < long.MaxValue) _logicPushPendingGapEvents++;
                        continue;
                    }
                    _logicPushQueue.Enqueue(src[i]);
                    _logicPushQueuedBytes += cost;
                    if (_logicPushQueuedBytes > _logicPushPeakQueuedBytes)
                        _logicPushPeakQueuedBytes = _logicPushQueuedBytes;
                }
                Monitor.PulseAll(_logicPushGate);
            }
            src.Clear();
        }

        // R620 (audit defect #6) -- THE POLL LEG'S ONLY CONTINUITY SIGNAL.
        //
        // LogicBlockHeader.Seq is parsed in LogicBlock.cs and, until now,
        // read by nobody. On the PUSH leg that was defensible: R613 made
        // Header.First serial arithmetic the witness there, and PushSeq
        // guards the datagram order. But the POLL leg (LOGIC_STREAM_READ,
        // 0x22) had NO continuity check of any kind -- a lost response was
        // invisible unless the board itself happened to report `dropped`.
        //
        // The firmware makes Seq trustworthy for exactly this: ONE counter
        // (dev->logic_block_seq) is post-incremented only when a block is
        // really built and emitted -- enf_ctl.c:1078, with the empty case
        // breaking out at `if (words_read == 0u)` BEFORE the increment. So
        // consecutive non-empty replies carry consecutive seq, and a jump
        // means the board built blocks this host never received. That is
        // precisely the case a command retry produces: the board consumes
        // the samples, the reply is lost, the retry returns a FRESH block.
        // The old code spliced straight over it.
        private int _logicPollLastBlockSeq = -1;   // -1 = no block seen yet
        private long _logicPollBlockGaps;          // blocks the board built, we never got
        private long _logicPollBlockGapEvents;     // how many discontinuities

        /// <summary>R620: blocks the board emitted on the poll leg that never
        /// reached this host, counted from LogicBlockHeader.Seq. Zero on a
        /// healthy link; non-zero means whole blocks vanished and the samples
        /// either side of them are NOT contiguous.</summary>
        public long LogicPollBlockGaps { get { return Interlocked.Read(ref _logicPollBlockGaps); } }

        /// <summary>R620: how many separate poll-leg discontinuities produced
        /// <see cref="LogicPollBlockGaps"/>.</summary>
        public long LogicPollBlockGapEvents { get { return Interlocked.Read(ref _logicPollBlockGapEvents); } }

        private void ResetLogicPushQueue()
        {
            lock (_logicPushGate)
            {
                _logicPushQueue.Clear();
                _logicPushHasSample = false;
                _logicPushOriginUnverified = false;   // R667 (A-PC-01): a fresh arm has a known origin
                _logicPushOriginSequence = 0;
                _logicPushExpectedSample = 0;
                _logicPushHasSequence = false;
                _logicPushLastSequence = 0;
                _logicPushQueueOverflowed = false;
                // R668 (A-PC-05/A-PC-08): the byte ledger and the episode
                // counter belong to the run, and a new arm is a new run.
                _logicPushQueuedBytes = 0;
                _logicPushPeakQueuedBytes = 0;
                _logicPushPendingGapEvents = 0;
                _logicPollLastBlockSeq = -1;                 // R620: per-stream, like the push witness
                Interlocked.Exchange(ref _logicPollBlockGaps, 0);
                Interlocked.Exchange(ref _logicPollBlockGapEvents, 0);
                Interlocked.Exchange(ref _logicPushQueueRejectedEvents, 0);
                Interlocked.Exchange(ref _logicPushByteBudgetRefusals, 0);
                Interlocked.Exchange(ref _logicPushResumedGaps, 0);
            }
        }

        /// <summary>A STOP attempt without an OK reply cannot certify that DMA is off.</summary>
        public sealed class LogicStopUnconfirmedException : InvalidOperationException
        {
            public LogicStopUnconfirmedException(Exception cause)
                : base("LOGIC_STOP unconfirmed: " + cause.Message, cause) { }
        }

        /// <summary>Stop it (the record stays readable). A failed acknowledgement
        /// remains distinguishable even when capture was cancelled.</summary>
        public void StopLogic()
        {
            try
            {
                EnfCtlResponse response = SendCommand(EnfProtocol.CmdLogicStop, new byte[0],
                    _options.CommandTimeoutMs, 2);
                RequireOk(response, "LOGIC_STOP");
            }
            catch (Exception ex)
            {
                throw new LogicStopUnconfirmedException(ex);
            }
            finally
            {
                _logicPushActive = false;
                lock (_logicPushGate) Monitor.PulseAll(_logicPushGate);
            }
        }

        /// <summary>One run-length block.</summary>
        public LogicBlock ReadLogicBlock(uint from, int pairs)
        {
            EnfCtlResponse response = RequestLogicBlock(from, pairs);
            RequireOk(response, "LOGIC_BLOCK");
            return LogicBlock.Parse(response.Body);
        }

        private EnfCtlResponse RequestLogicBlock(uint from, int pairs)
        {
            byte[] payload = LogicBlock.BuildRequest(from, pairs);
            return SendCommand(EnfProtocol.CmdLogicBlock, payload,
                _options.CommandTimeoutMs, 2);
        }

        /// <summary>R185/R186: arm continuous gapless logic streaming (CmdLogicStreamArm = 0x21).
        /// Requests R186 autonomous Double-Buffer -> SDRAM RLE stream push first (payload={1});
        /// falls back transparently to R185 circular poll (payload={}) or pre-R185 burst capture.</summary>
        public bool TryArmLogicStream(out string refusalDetail)
        {
            bool pushActive;
            return TryArmLogicStream(out refusalDetail, out pushActive);
        }

        /// <summary>Exclusive decode reader: request non-push STREAM_ARM
        /// explicitly. Never call the raw-path helper (which asks for push
        /// first), and never adopt an already-running raw owner. The caller
        /// must configure decode at the applied sample rate before this
        /// command, then StopLogic/disarm its slots when the session ends.
        /// No legacy retry silently changes the ownership contract.</summary>
        private EnfCtlResponse SendLogicStreamArm(byte[] payload)
        {
            EnfCtlResponse reply;
            try { reply = SendCommand(EnfProtocol.CmdLogicStreamArm,
                payload, _options.CommandTimeoutMs, 2); }
            catch (Exception)
            {
                // SendCommand throws on lost ACK before callers enter
                // their normal finally/Stop blocks. STOP must be confirmed.
                StopLogic();
                throw;
            }
            if (reply == null)
            { StopLogic(); throw new TimeoutException("LOGIC_STREAM_ARM had no acknowledgement; STOP confirmed."); }
            return reply;
        }

        public bool TryArmLogicDecodeOnly(out string refusalDetail)
        {
            refusalDetail = null;
            if (_logicPushActive)
            {
                refusalDetail = "raw push owns this device; stop it before a decoded-only capture";
                return false;
            }
            EnfCtlResponse response = SendLogicStreamArm(new byte[] { 0 });
            if (response == null || response.Status != EnfProtocol.StOk)
            {
                refusalDetail = response == null ? "non-push STREAM_ARM timed out"
                    : DescribeArmRefusal(response);
                return false;
            }
            _logicPushActive = false;
            ResetLogicPushQueue();
            return true;
        }

        public bool TryArmLogicStream(out string refusalDetail, out bool pushActive)
        {
            refusalDetail = null;
            pushActive = false;
            _logicPushActive = false;
            ResetLogicPushQueue();

            // 1) Request R186 autonomous stream push mode (payload = { 1 })
            EnfCtlResponse response = SendLogicStreamArm(new byte[] { 1 });
            if (response != null && response.Status == EnfProtocol.StBadLen)
            {
                // R185 firmware accepted only len == 0 -> fall back cleanly
                response = SendLogicStreamArm(new byte[0]);
            }
            if (response != null && response.Status == EnfProtocol.StOk)
            {
                pushActive = ParseLogicPushFlag(response.Body);
                _logicPushActive = pushActive;
                return true;
            }
            if (response != null && response.Status == EnfProtocol.StBadCmd)
            {
                return false;
            }
            if (response != null
                && (response.Status == EnfProtocol.StBusy || response.Status == EnfProtocol.StOrder))
            {
                StopLogic(); // no second ARM unless STOP is acknowledged
                ResetLogicPushQueue();
                response = SendLogicStreamArm(new byte[] { 1 });
                if (response != null && response.Status == EnfProtocol.StBadLen)
                {
                    response = SendLogicStreamArm(new byte[0]);
                }
                if (response != null && response.Status == EnfProtocol.StOk)
                {
                    pushActive = ParseLogicPushFlag(response.Body);
                    _logicPushActive = pushActive;
                    return true;
                }
            }
            refusalDetail = response != null
                ? DescribeArmRefusal(response)
                : "LOGIC_STREAM_ARM timed out with no response.";
            return false;
        }

        private static bool ParseLogicPushFlag(byte[] body)
        {
            if (body == null || body.Length < 3) return false;
            List<KeyValuePair<byte, byte[]>> tlvs;
            if (!EnfProtocol.TryParseTlvs(body, 0, body.Length, out tlvs))
            {
                return false;
            }
            byte[] v;
            if (EnfProtocol.TryFindTlv(tlvs, EnfProtocol.TagLogicPush, out v)
                && v != null && v.Length >= 1)
            {
                return v[0] != 0;
            }
            return false;
        }

        /// <summary>R186: dequeue one autonomous UDP EvLogicStream (0x06) RLE/packed frame,
        /// blocking up to <paramref name="waitMs"/> when the queue is temporarily empty.
        /// Compares the reported modulo sample index when consecutive push
        /// events are available; a missing event is refused because its content
        /// is unknown. Reported board loss may itself be an estimate. After a
        /// host queue overflow, retained events drain before the explicit error;
        /// the missing suffix and its sample count remain unknown.</summary>
        public ushort[] WaitDequeueLogicStreamPush(int waitMs, out uint droppedSamples, out uint actualRateHz)
        {
            bool unusedDiscontinuity;
            return WaitDequeueLogicStreamPush(waitMs, false, out droppedSamples, out actualRateHz, out unusedDiscontinuity);
        }

        /// <summary>Dequeue one autonomous UDP EvLogicStream (0x06) RLE/packed frame.
        /// When <paramref name="allowSequenceDiscontinuityResync"/> is true and a UDP
        /// push packet is lost in transit, marks <paramref name="sequenceDiscontinuity"/>
        /// and resynchronizes from the newly arrived packet's sequence/sample index
        /// instead of throwing.</summary>
        public ushort[] WaitDequeueLogicStreamPush(int waitMs,
            bool allowSequenceDiscontinuityResync,
            out uint droppedSamples, out uint actualRateHz, out bool sequenceDiscontinuity)
        {
            droppedSamples = 0;
            actualRateHz = 0;
            sequenceDiscontinuity = false;
            EnfLogicStreamEvent ev = null;
            lock (_logicPushGate)
            {
                if (_logicPushQueue.Count == 0 && waitMs > 0 && _logicPushActive && !_logicPushQueueOverflowed)
                {
                    Monitor.Wait(_logicPushGate, waitMs);
                }
                if (_logicPushQueue.Count > 0)
                {
                    ev = _logicPushQueue.Dequeue();
                    _logicPushQueuedBytes -= BlockByteCost(ev);
                    if (_logicPushQueuedBytes < 0) _logicPushQueuedBytes = 0;
                }
                else if (_logicPushQueueOverflowed)
                {
                    // The previously advertised rebase was not real: while
                    // pushActive, the next sequence must start at zero and
                    // its post-overflow nonzero value threw. The Live caller
                    // treats this exception as terminal anyway. Keep the
                    // verified prefix, reject the unverifiable suffix, and
                    // require an explicit STOP and new ARM to reset ownership.
                    long rejected = Interlocked.Read(ref _logicPushQueueRejectedEvents);
                    long episode = _logicPushPendingGapEvents;
                    long bytePressure = Interlocked.Read(ref _logicPushByteBudgetRefusals);
                    throw new InvalidOperationException("Logic push queue overflowed on the host; retained prefix drained, "
                        + (rejected == long.MaxValue ? ">=" : "") + rejected.ToString(CultureInfo.InvariantCulture)
                        + " event(s) rejected; missing sample count and continuity are unknown."
                        + " This episode rejected " + episode.ToString(CultureInfo.InvariantCulture)
                        + " event(s)"
                        + (bytePressure > 0
                            ? (" (" + bytePressure.ToString(CultureInfo.InvariantCulture)
                                + " of them for the " + (LogicPushQueueByteBudget >> 20).ToString(CultureInfo.InvariantCulture)
                                + " MiB byte budget, not the event cap)")
                            : "")
                        + "; STOP and re-arm are required before a new run. No post-overflow sample is joined to this prefix.");
                }
            }
            if (ev == null)
            {
                return new ushort[0];
            }
            // Logic push uses SID 0, so the general SID ledger does not
            // reject duplicates or reorderings. Its own u16 push sequence
            // starts at zero on arm and advances for every event, including
            // loss-only events. A missing event has an unknown payload and is
            // refused unless the caller explicitly requests gap-resync mode.
            if (!_logicPushHasSequence)
            {
                if (_logicPushActive && ev.PushSeq != 0)
                {
                    if (!allowSequenceDiscontinuityResync)
                        throw new InvalidOperationException("Logic push sequence did not start at zero; earlier events may be missing.");
                    sequenceDiscontinuity = true;
                }
                // R667 (A-PC-01), the UNKNOWN SEQUENCE the row names. When
                // this host armed the stream, a first event numbered zero
                // is proof we are at the origin and the throw above covers
                // the rest. When it did NOT arm it - attaching to a board
                // already pushing, or a host restart over a live stream -
                // there is no origin to check against, and the code simply
                // adopted whatever number arrived as the start of its
                // ledger. Every continuity statement afterwards is then
                // measured from a point whose predecessors are unknown,
                // and nothing anywhere recorded that.
                //
                // It is NOT an error: attaching mid-stream is a legitimate
                // thing to do and refusing it would be worse than the
                // silence. It is a DECLARATION, so the capture can mark
                // its opening seam as a hole of unknown size (which is
                // what LogicGap.Unknown means) instead of as a clean
                // start of record.
                if (!_logicPushActive && ev.PushSeq != 0)
                {
                    _logicPushOriginUnverified = true;
                    _logicPushOriginSequence = ev.PushSeq;
                }
            }
            else
            {
                ushort sequenceDelta = unchecked((ushort)(ev.PushSeq - _logicPushLastSequence));
                if (sequenceDelta == 0)
                    return new ushort[0]; // a genuine duplicate; never replay it
                if (sequenceDelta > 0x8000)
                {
                    // R613: THE FOURTH SILENT SPLICE, and the worst of them.
                    //
                    // A 16-bit forward difference above 0x8000 is AMBIGUOUS. It
                    // is either a late datagram (delta just under 0x10000) or a
                    // forward hole of more than 32768 events.
                    if (LooksGenuinelyLate(ev))
                        return new ushort[0]; // corroborated late arrival; never replay it
                    if (!allowSequenceDiscontinuityResync)
                        throw new InvalidOperationException(
                            "Logic push sequence jumped forward by "
                            + sequenceDelta.ToString(CultureInfo.InvariantCulture)
                            + " events; the missing events' contents are unknown.");
                    sequenceDiscontinuity = true;
                }
                else if (sequenceDelta != 1)
                {
                    if (!allowSequenceDiscontinuityResync)
                        throw new InvalidOperationException("Logic push sequence is discontinuous; the missing event's contents are unknown.");
                    sequenceDiscontinuity = true;
                }
            }

            droppedSamples = ev.DroppedSamples;
            if (ev.BlockBytes == null || ev.BlockBytes.Length < 17)
            {
                if (sequenceDiscontinuity)
                {
                    _logicPushHasSample = false;
                }
                else if (_logicPushHasSample && droppedSamples > 0)
                {
                    _logicPushExpectedSample = unchecked(_logicPushExpectedSample + droppedSamples);
                }
                _logicPushHasSequence = true;
                _logicPushLastSequence = ev.PushSeq;
                return new ushort[0];
            }
            LogicBlock blk = LogicBlock.Parse(ev.BlockBytes, LogicBlock.MaxStreamPairs);
            actualRateHz = blk.Header.RateHz;
            if (_logicPushHasSample)
            {
                uint expectedAfterDrop = unchecked(_logicPushExpectedSample + droppedSamples);
                uint netGap = unchecked(blk.Header.First - expectedAfterDrop);
                if (netGap >= 0x80000000u)
                {
                    if (!allowSequenceDiscontinuityResync || !sequenceDiscontinuity)
                        throw new InvalidOperationException("Logic push samples overlap or move backwards; the block was discarded.");
                    // Sample counter rolled over during a large UDP dropout: treat hole as unknown and resync below.
                    droppedSamples = ev.DroppedSamples;
                }
                else if (netGap > 0)
                {
                    ulong sum = (ulong)droppedSamples + netGap;
                    if (sum > uint.MaxValue)
                    {
                        if (!allowSequenceDiscontinuityResync || !sequenceDiscontinuity)
                            throw new InvalidOperationException("Logic push loss exceeds the UInt32 representable range; the block was discarded and continuity is unverified.");
                        droppedSamples = ev.DroppedSamples;
                    }
                    else
                    {
                        droppedSamples = (uint)sum;
                    }
                }
            }
            _logicPushHasSequence = true;
            _logicPushLastSequence = ev.PushSeq;
            _logicPushHasSample = true;
            _logicPushExpectedSample = unchecked(blk.Header.First + blk.Header.Samples);
            // Packed push blocks carry zero RLE pairs by wire contract.
            // The common expansion door chooses packed or RLE by header.
            if (blk.Header.Samples == 0 || (!blk.Header.IsPacked && blk.Pairs.Count == 0))
            {
                return new ushort[0];
            }
            return blk.ExpandAny();
        }

        /// <summary>R705b (LA acquisition audit m-6): the firmware's STREAM_READ
        /// pair ceiling, ENF_LOGIC_STREAM_READ_MAX_PAIRS in enf.h.
        ///
        /// m-6 counted three numbers governing one path -- a bare 236 twice in
        /// enf_ctl.c, the block's own 240, the ENFS stream packet budget of
        /// 340 -- and this
        /// host clamp of 238 was the fourth. None of them could corrupt a
        /// block, because the firmware clamps whatever it is asked for; the
        /// risk m-6 named is that four numbers for one limit is how an
        /// off-by-two eventually ships. There is now one name on each side,
        /// and the firmware's is checked against its reply budget by
        /// ENF_STATIC_ASSERT, so raising it fails to compile rather than
        /// overrunning a response buffer.</summary>
        public const int StreamReadMaxPairs = 236;

        /// <summary>R185: drain unread samples from the running circular-DMA logic ring without
        /// stopping TIM4 or DMA2 (CmdLogicStreamRead = 0x22). Payload is [maxPairs u16 LE];
        /// reply body is [droppedSamples u32 LE] followed by an optional LogicBlock when > 0 unread
        /// words were available.</summary>
        public ushort[] ReadLogicStreamSlice(int maxPairs, out uint droppedSamples, out uint actualRateHz)
        {
            bool packed;
            return ReadLogicStreamSlice(maxPairs, out droppedSamples, out actualRateHz, out packed);
        }

        /// <summary>The same poll, with the actual per-block encoding. This
        /// is an observation of a parsed reply, not a capability guess.
        /// An empty reply reports packed=false.</summary>
        public ushort[] ReadLogicStreamSlice(int maxPairs, out uint droppedSamples,
            out uint actualRateHz, out bool packed)
        {
            droppedSamples = 0;
            actualRateHz = 0;
            packed = false;
            if (maxPairs < 1) maxPairs = 1;
            // R705b (LA acquisition audit m-6): ask for what the firmware can
            // actually give. This clamped to 238 while the firmware's own
            // ceiling is ENF_LOGIC_STREAM_READ_MAX_PAIRS = 236, so a request
            // for 237 or 238 was silently clamped on the far side -- harmless,
            // and exactly the off-by-two m-6 warned a fourth number invites.
            // Behaviour is unchanged (the firmware clamped those two values
            // already); what changes is that host and board now say 236.
            if (maxPairs > StreamReadMaxPairs) maxPairs = StreamReadMaxPairs;
            byte[] payload = new byte[]
            {
                (byte)(maxPairs & 0xFF),
                (byte)((maxPairs >> 8) & 0xFF)
            };
            EnfCtlResponse response = SendCommand(EnfProtocol.CmdLogicStreamRead, payload,
                _options.CommandTimeoutMs, 2);
            RequireOk(response, "LOGIC_STREAM_READ");
            byte[] body = response.Body;
            if (body == null || body.Length < 4)
                throw new InvalidDataException("LOGIC_STREAM_READ OK reply lacks the 4-byte loss prefix; continuity cannot be certified.");
            droppedSamples = ReadU32(body, 0);
            if (body.Length == 4)
            {
                return new ushort[0];
            }
            int blkLen = body.Length - 4;
            byte[] blkBytes = new byte[blkLen];
            Buffer.BlockCopy(body, 4, blkBytes, 0, blkLen);
            LogicBlock blk = LogicBlock.Parse(blkBytes);
            actualRateHz = blk.Header.RateHz;
            packed = blk.Header.IsPacked;
            // R620 (audit defect #6): the one continuity signal this leg has.
            // Unsigned 16-bit serial arithmetic, so the 65535 -> 0 wrap is an
            // ordinary delta of 1 and never a false alarm. delta == 0 would be
            // the same block twice (the board never does that; treat it as no
            // news rather than invent a negative gap).
            if (_logicPollLastBlockSeq >= 0)
            {
                ushort seqDelta = unchecked((ushort)(blk.Header.Seq - _logicPollLastBlockSeq));
                if (seqDelta != 1)
                {
                    if (seqDelta > 1 && seqDelta < 0x8000)
                    {
                        Interlocked.Add(ref _logicPollBlockGaps, (long)(seqDelta - 1));
                        Interlocked.Increment(ref _logicPollBlockGapEvents);
                    }
                    // No samples-per-block guarantee exists: even a single
                    // skipped block has an UNKNOWN duration. Never return its
                    // successor to a deep/trigger/Live consumer as contiguous
                    // words. Duplicate/late blocks are not new evidence.
                    throw new InvalidDataException(seqDelta == 0
                        ? "Duplicate logic poll block refused; no samples appended."
                        : seqDelta >= 0x8000
                            ? "Late/out-of-order logic poll block refused; no samples appended."
                            : "Logic poll block sequence gap: unknown number of samples lost; this run cannot be joined.");
                }
            }
            _logicPollLastBlockSeq = blk.Header.Seq;
            // A packed block deliberately carries zero RLE pairs. Parse
            // validates its body; ExpandAny chooses the correct codec.
            if (blk.Header.Samples == 0 || (!blk.Header.IsPacked && blk.Pairs.Count == 0))
            {
                return new ushort[0];
            }
            return blk.ExpandAny();
        }

        /// <summary>Arm, let the engine fill the record, stop, and pull every
        /// block. <paramref name="settleMs"/> covers the fill time (the
        /// caller computes depth / rate); the pull is bounded so a lying
        /// device cannot spin here forever.</summary>
        /// <summary>R163: the board's own record ceiling for a group mask.
        /// Asked with the smallest legal depth (16), so the probe is always
        /// accepted; 0 means the board did not report one.</summary>
        public int QueryLogicDepthMax(int groups = LogicLaws.GroupBoth)
        {
            EnfLogicEcho probe = SetLogic(LogicLaws.MinRateHz, LogicLaws.MinDepth,
                (ushort)0, (ushort)0, (ushort)0, groups);
            return probe.DepthMax;
        }

        /// <summary>R160/R163: pull the whole record. The depth is clamped to
        /// the PORT's reported budget (never to a figure guessed on the PC),
        /// and the result carries both numbers so the caller can say so.</summary>
        public EnfLogicCapture CaptureRecord(int rateHz, int depth, ushort triggerMask,
            ushort triggerValue, ushort preSamples, int settleMs,
            int groups = LogicLaws.GroupBoth, Func<bool> abort = null)
        {
            return CaptureRecord(rateHz, depth, triggerMask, triggerValue, preSamples,
                settleMs, groups, 0xFFFF, abort);
        }

        /// <summary>R189: pull the whole record with active RLE laneMask (0x5A).</summary>
        public EnfLogicCapture CaptureRecord(int rateHz, int depth, ushort triggerMask,
            ushort triggerValue, ushort preSamples, int settleMs,
            int groups, ushort laneMask, Func<bool> abort = null)
        {
            return CaptureRecord(rateHz, depth, triggerMask, triggerValue, preSamples,
                settleMs, groups, laneMask, 0u, abort);
        }

        public EnfLogicCapture CaptureRecord(int rateHz, int depth, ushort triggerMask,
            ushort triggerValue, ushort preSamples, int settleMs,
            int groups, ushort laneMask, uint pullCfg, Func<bool> abort = null)
        {
            if (settleMs < 0) settleMs = 0;
            int depthMax = QueryLogicDepthMax(groups);
            int wanted = depth;
            if (depthMax > 0 && depth > depthMax)
            {
                depth = depthMax;
            }
            if (preSamples >= depth)
            {
                preSamples = (ushort)Math.Max(0, depth - 1);
            }
            EnfLogicEcho applied = SetLogic(rateHz, depth, triggerMask, triggerValue, preSamples, groups, laneMask, pullCfg);
            int actualRate = applied.RateHz > 0 ? applied.RateHz : LogicLaws.QuantizeTimerRate(rateHz);
            var result = new EnfLogicCapture
            {
                RequestedDepth = wanted,
                Depth = depth,
                DepthMax = depthMax,
                Groups = groups,
                ActualRateHz = actualRate
            };
            // R170: the settle floor is the LAW's, not the caller's guess —
            // a caller may ask for more, never for less than the fill time
            // plus its margin.
            int floor = Math.Max(LogicLaws.SettleMsFor(depth, rateHz),
                LogicLaws.SettleMsFor(depth, actualRate));
            if (settleMs < floor) settleMs = floor;
            result.Words = PullRecord(depth, settleMs, actualRate, ref result.Note, abort);
            return result;
        }

        /// <summary>Opt-in deep untriggered capture in HOST memory. It is not
        /// a larger board DMA buffer: collect one contiguous stream window
        /// and refuse missing samples, unsupported firmware, or stalled RX.
        /// Legacy short CaptureRecord keeps its single-shot/clamp behaviour.
        /// A complete stream is still no independent proof of physical rate.</summary>
        public EnfLogicCapture CaptureDeepStreamRecord(int rateHz, int depth,
            int groups, ushort laneMask, Func<bool> abort = null)
        {
            return CaptureDeepStreamRecord(rateHz, depth, groups, laneMask, 0u, abort);
        }

        public EnfLogicCapture CaptureDeepStreamRecord(int rateHz, int depth,
            int groups, ushort laneMask, uint pullCfg, Func<bool> abort = null)
        {
            if (depth < LogicLaws.MinDepth || depth > LogicLaws.HostFreezeMaximumSamples)
                throw new ArgumentOutOfRangeException("depth", "Host stream Capture requires 16..50 M samples.");
            int boardDepth = QueryLogicDepthMax(groups);
            if (depth <= boardDepth)
                throw new ArgumentOutOfRangeException("depth", "Use the board single-shot path for requests within its buffer.");
            int ringCap = boardDepth > 0 ? Math.Min(65504, boardDepth) : 65504;
            if (ringCap < 16)
                throw new InvalidOperationException("Logic deep stream: board has no usable Port H ring.");
            // At 48 MS/s the physical 65,504-sample ring lasts ~1.36 ms.
            // Allocating/zeroing 2..100 MB AFTER ARM can consume that entire
            // window before the first read. Reserve host memory while the
            // board is still stopped; allocation failure cannot arm it.
            ushort[] words = new ushort[depth];
            if (abort != null && abort()) return null;
            EnfLogicEcho applied = SetLogic(rateHz, ringCap, 0, 0, 0, groups, laneMask, pullCfg);
            string refusal;
            bool pushActive;
            if (!TryArmLogicStream(out refusal, out pushActive))
            {
                // Even a lost ARM ACK may have started the hardware. Disarm
                // before reporting failure; never fall back to a short shot.
                StopLogic(); // STOP uncertainty is stronger than an unsupported-stream refusal
                throw new InvalidOperationException("Deep Capture requires continuous logic streaming; "
                    + (string.IsNullOrEmpty(refusal) ? "this firmware does not support STREAM_ARM."
                        : refusal));
            }

            int received = 0;
            var clock = Stopwatch.StartNew();
            long lastDataMs = 0;
            int actualRate = applied.RateHz > 0 ? applied.RateHz : LogicLaws.QuantizeTimerRate(rateHz);
            try
            {
                while (received < depth)
                {
                    if (abort != null && abort()) return null;
                    uint dropped, chunkRate;
                    ushort[] chunk = pushActive
                        ? WaitDequeueLogicStreamPush(20, out dropped, out chunkRate)
                        : ReadLogicStreamSlice(236, out dropped, out chunkRate);
                    if (chunkRate > 0 && chunkRate != (uint)actualRate)
                        throw new InvalidOperationException("Deep Capture stream rate changed mid-record; the time axis is ambiguous.");
                    if (dropped != 0)
                    {
                        // The count comes from the stream continuity ledger,
                        // not from an estimated time or an invented waveform.
                        // Distinguish a saturated PC queue from a board/link
                        // overrun without claiming which part caused the loss.
                        long rejected = LogicPushQueueRejectedEvents;
                        throw new InvalidOperationException("Deep Capture refused " + dropped
                            + " reported missing samples; no data is stitched across a gap."
                            + " Received " + received.ToString(CultureInfo.InvariantCulture)
                            + "/" + depth.ToString(CultureInfo.InvariantCulture)
                            + " contiguous samples at " + actualRate.ToString(CultureInfo.InvariantCulture)
                            + " S/s via " + (pushActive ? "push" : "poll") + "."
                            + (pushActive ? " Host queue rejected "
                                + rejected.ToString(CultureInfo.InvariantCulture)
                                + " event(s) (peak " + LogicPushPeakQueuedBytes.ToString(CultureInfo.InvariantCulture)
                                + " bytes)." : "")
                            + " At high rates a toggling 1-byte/sample stream can exceed the"
                            + " 100 Mb/s link even with Max-Perf; try fewer active lanes, a quieter"
                            + " signal or a shorter finite record. No automatic rate/depth downgrade was made.");
                    }
                    if (chunk != null && chunk.Length > 0)
                    {
                        int take = Math.Min(chunk.Length, depth - received);
                        Array.Copy(chunk, 0, words, received, take);
                        received += take;
                        lastDataMs = clock.ElapsedMilliseconds;
                    }
                    else if (clock.ElapsedMilliseconds - lastDataMs >= 5000)
                        throw new TimeoutException("Deep Capture stalled for 5 seconds before completing; "
                            + received + " of " + depth + " samples received. Incomplete record discarded.");
                    if ((chunk == null || chunk.Length == 0) && !pushActive) Thread.Sleep(4);
                }
            }
            finally
            {
                // A failed STOP must not produce a successful deep record or
                // let a second capture silently reuse an active DMA owner.
                StopLogic();
            }
            return new EnfLogicCapture
            {
                RequestedDepth = depth,
                Depth = received,
                DepthMax = boardDepth, // physical board ring; never claim 50 M of board DMA
                HostAssembled = true,
                Groups = groups,
                ActualRateHz = actualRate,
                Words = words,
                Note = "host-assembled continuous stream; physical sample rate and missing edges require independent verification"
            };
        }

        /// <summary>R189: armed stream-backed pattern capture with a circular
        /// pre-trigger buffer. Poll-mode gaps reset trigger history; any
        /// push-mode loss is refused because older firmware can hide a seam
        /// inside its queued RLE payload. A gap in the triggered window is
        /// refused rather than silently stitched. A five-second absence of
        /// samples after the trigger also aborts the incomplete window. Auto
        /// returns the latest contiguous tail on timeout; Normal leaves
        /// the previous capture untouched when no match is found. A legacy
        /// board without stream support is checked using one finite snapshot;
        /// that fallback cannot provide the same continuous waiting guarantee.</summary>
        public EnfLogicCapture CaptureTriggeredRecord(int rateHz, int depth,
            LogicPattern pattern, int preSamples, int groups, ushort laneMask,
            int timeoutMs, bool autoRollover, Func<bool> abort = null)
        {
            return CaptureTriggeredRecord(rateHz, depth, pattern, preSamples, groups, laneMask,
                0u, timeoutMs, autoRollover, abort);
        }

        public EnfLogicCapture CaptureTriggeredRecord(int rateHz, int depth,
            LogicPattern pattern, int preSamples, int groups, ushort laneMask,
            uint pullCfg, int timeoutMs, bool autoRollover, Func<bool> abort = null)
        {
            if (pattern == null || pattern.IsEmpty)
            {
                int plainSettle = LogicLaws.SettleMsFor(depth, rateHz);
                return CaptureRecord(rateHz, depth, 0, 0, 0, plainSettle, groups, laneMask, pullCfg, abort);
            }

            int laneCount = LogicLaws.CaptureLaneExtent(Capabilities, groups);
            if (laneCount == 0)
                throw new ArgumentException("Triggered capture needs a supported complete lane group.", "groups");
            // A missing/disabled lane reads as zero; accepting a Low or edge
            // qualifier on it would fabricate a trigger. Validate BEFORE
            // arming the board, including the streaming collector's inputs.
            uint one, zero, rise, fall, either;
            LogicTrigger.CompileMasks(pattern, laneCount, out one, out zero, out rise, out fall, out either);
            uint disabled = (one | zero | rise | fall | either) & ~(uint)laneMask;
            for (int lane = 0; lane < laneCount; lane++)
                if ((disabled & (1u << lane)) != 0)
                    throw new ArgumentException("Trigger qualifies disabled lane D" + lane + ".", "laneMask");

            int depthMax = QueryLogicDepthMax(groups);
            int wanted = depth;
            if (depth <= 0) depth = 16384;
            int ringCap = depthMax > 0 ? Math.Min(65504, depthMax) : 65504;
            if (ringCap < 1024) ringCap = Math.Max(16, depthMax);
            if (preSamples < 0) preSamples = 0;
            if (preSamples >= depth) preSamples = Math.Max(0, depth - 1);

            // Reserve the trigger's host window (and Auto/pre rings) before
            // the DMA begins, not on the first match at 48 MS/s.
            var collector = new LogicTriggeredCollector(depth, preSamples, pattern, autoRollover,
                rateHz > LogicLaws.MaxRateHz);
            if (abort != null && abort()) return null;
            EnfLogicEcho applied = SetLogic(rateHz, ringCap, 0, 0, 0, groups, laneMask, pullCfg);
            int actualRate = applied.RateHz > 0 ? applied.RateHz : LogicLaws.QuantizeTimerRate(rateHz);
            string armRefusal;
            bool pushActive;
            if (!TryArmLogicStream(out armRefusal, out pushActive))
            {
                // Only the explicit unsupported-command case has a null
                // refusal. A busy, timed-out or otherwise refused arm is not
                // evidence of old firmware and must not silently fall back.
                if (!string.IsNullOrEmpty(armRefusal))
                    throw new InvalidOperationException("Logic streaming could not be armed: " + armRefusal);
                if (depth > ringCap)
                {
                    try { StopLogic(); } catch { }
                    throw new InvalidOperationException("Requested triggered Capture needs " + depth
                        + " samples; this firmware has no streaming and its board ring holds only "
                        + ringCap + ". No shorter Capture was substituted.");
                }
                int fallbackDepth = depth;
                int fallbackSettle = LogicLaws.SettleMsFor(fallbackDepth, actualRate);
                EnfLogicCapture finite = CaptureRecord(rateHz, fallbackDepth, 0, 0, 0,
                    fallbackSettle, groups, laneMask, abort);
                if (finite == null || (abort != null && abort())) return null;

                // One finite snapshot is not continuous triggering, but it
                // must still search the requested pattern and distinguish
                // Normal (no match) from Auto (untriggered free-run).
                var fallback = new LogicTriggeredCollector(fallbackDepth, preSamples, pattern, autoRollover);
                fallback.Append(finite.Words, 0);
                ushort[] fallbackTail = autoRollover && !fallback.Triggered ? fallback.AutoTail() : null;
                finite.RequestedDepth = wanted;
                finite.Groups = groups;
                finite.FiniteFallback = true;
                finite.Triggered = fallback.Triggered;
                finite.AutoRolled = false;
                finite.TriggerSampleIndex = fallback.Triggered ? fallback.TriggerSampleIndex : -1;
                string originalNote = finite.Note;
                finite.Note = "Logic streaming unsupported: one finite snapshot was checked for the requested trigger";
                if (fallback.Triggered)
                {
                    finite.Words = fallback.TriggeredWords();
                    if (!fallback.Complete) finite.Note += "; the post-trigger window is shorter than requested";
                }
                else if (fallbackTail != null && fallbackTail.Length > 0)
                {
                    finite.Words = fallbackTail;
                    finite.AutoRolled = true;
                    finite.Note += "; no match, Auto returns the finite snapshot";
                }
                else
                {
                    finite.Words = new ushort[0];
                    finite.Note += "; no match";
                }
                finite.Depth = finite.Words.Length;
                if (!string.IsNullOrEmpty(originalNote)) finite.Note += "; " + originalNote;
                return finite;
            }

            const int postTriggerStallMs = 5000;
            long lastTriggeredDataMs = 0;
            var elapsed = Stopwatch.StartNew();
            try
            {
                while (true)
                {
                    if (abort != null && abort()) break;
                    uint dropped;
                    uint chunkRate;
                    ushort[] chunk = pushActive
                        ? WaitDequeueLogicStreamPush(20, out dropped, out chunkRate)
                        : ReadLogicStreamSlice(236, out dropped, out chunkRate);
                    // Collector stores earlier samples in one unsegmented
                    // timeline. A mid-capture rate change cannot be described
                    // by its single ActualRateHz: discard rather than lie.
                    if (chunkRate > 0 && chunkRate != (uint)actualRate)
                        throw new InvalidOperationException("Triggered logic stream changed sample rate during capture.");

                    // Older push firmware may join pre- and post-overrun RLE
                    // runs inside one payload. There is no capability bit to
                    // identify a fixed board, so do not trust any push payload
                    // after a reported loss, even before the trigger.
                    if (pushActive && dropped > 0)
                    {
                        string phase = collector.Triggered ? "after the trigger" : "before a trigger";
                        throw new InvalidOperationException("Logic push stream reported "
                            + dropped.ToString(CultureInfo.InvariantCulture) + " dropped sample(s) "
                            + phase + "; the capture was discarded because buffered data may contain an unmarked gap.");
                    }
                    // A poll report can carry no payload. It still invalidates
                    // pre-trigger history and may interrupt a triggered window.
                    collector.Append(chunk, dropped);
                    if (collector.InterruptedAfterTrigger)
                    {
                        throw new InvalidOperationException("Logic stream reported "
                            + dropped.ToString(CultureInfo.InvariantCulture)
                            + " dropped sample(s) after the trigger; the incomplete window was discarded.");
                    }
                    if (collector.Complete) break;
                    if (collector.Triggered)
                    {
                        if (chunk != null && chunk.Length > 0)
                            lastTriggeredDataMs = elapsed.ElapsedMilliseconds;
                        else if (elapsed.ElapsedMilliseconds - lastTriggeredDataMs >= postTriggerStallMs)
                            throw new TimeoutException("Logic stream produced no samples for 5 seconds after the trigger; the incomplete window was discarded.");
                    }
                    else if (elapsed.ElapsedMilliseconds >= Math.Max(60, timeoutMs)) break;
                    if ((chunk == null || chunk.Length == 0) && !pushActive) Thread.Sleep(4);
                }
            }
            finally
            {
                // Never present a triggered result as safely disarmed if the
                // board did not confirm STOP; caller can retry before re-arm.
                StopLogic();
            }

            if (abort != null && abort()) return null;
            string lossNote = collector.ReportedDroppedSamples > 0
                ? "the stream reported " + collector.ReportedDroppedSamples.ToString(CultureInfo.InvariantCulture)
                    + " dropped sample(s) before the result; earlier segments were discarded"
                : string.Empty;
            if (collector.Triggered)
            {
                ushort[] words = collector.TriggeredWords();
                return new EnfLogicCapture
                {
                    RequestedDepth = wanted,
                    Depth = words.Length,
                    DepthMax = depthMax, // board ring; the long trigger window is HOST-assembled
                    HostAssembled = true,
                    Groups = groups,
                    ActualRateHz = actualRate,
                    Words = words,
                    Triggered = true,
                    TriggerSampleIndex = collector.TriggerSampleIndex,
                    Note = lossNote
                };
            }

            ushort[] freeRun = autoRollover ? collector.AutoTail() : null;
            if (freeRun != null && freeRun.Length > 0)
            {
                return new EnfLogicCapture
                {
                    RequestedDepth = wanted,
                    Depth = freeRun.Length,
                    DepthMax = depthMax, // board ring; the long trigger window is HOST-assembled
                    HostAssembled = true,
                    Groups = groups,
                    ActualRateHz = actualRate,
                    Words = freeRun,
                    Triggered = false,
                    AutoRolled = true,
                    TriggerSampleIndex = -1,
                    Note = lossNote
                };
            }

            return new EnfLogicCapture
            {
                RequestedDepth = wanted,
                Depth = 0,
                DepthMax = depthMax,
                Groups = groups,
                ActualRateHz = actualRate,
                Words = new ushort[0],
                Triggered = false,
                AutoRolled = false,
                TriggerSampleIndex = -1,
                Note = lossNote
            };
        }

        /// <summary>R179: configure the board's logic engine ONCE before a
        /// continuous Live loop so each frame only runs ARM -> settle -> STOP
        /// -> LOGIC_BLOCK without re-sending SET_LOGIC(1000,16) + SET_LOGIC
        /// between frames, and reports the exact 240 MHz TIM4 rate.</summary>
        public EnfLogicCapture ConfigureLogicLive(int rateHz, int depth,
            int groups = LogicLaws.GroupBoth, ushort laneMask = 0xFFFF)
        {
            return ConfigureLogicLive(rateHz, depth, groups, laneMask, 0u);
        }

        public EnfLogicCapture ConfigureLogicLive(int rateHz, int depth,
            int groups, ushort laneMask, uint pullCfg)
        {
            int depthMax = QueryLogicDepthMax(groups);
            int wanted = depth;
            if (depthMax > 0 && depth > depthMax)
            {
                depth = depthMax;
            }
            EnfLogicEcho applied = SetLogic(rateHz, depth, 0, 0, 0, groups, laneMask, pullCfg);
            int actualRate = applied.RateHz > 0 ? applied.RateHz : LogicLaws.QuantizeTimerRate(rateHz);
            return new EnfLogicCapture
            {
                RequestedDepth = wanted,
                Depth = depth,
                DepthMax = depthMax,
                Groups = groups,
                ActualRateHz = actualRate
            };
        }

        /// <summary>R667 (A-PC-01): false once this run adopted a push
        /// sequence origin it could not verify - the host attached to a
        /// stream that was already running, so an unknown number of
        /// events precede everything it has seen. True for a stream this
        /// host armed, whose first event is proven to be the first.
        ///
        /// A consumer that treats this as "no loss" is making the same
        /// mistake the seam-without-a-length made: the absence of a
        /// measurement is not a measurement of zero.</summary>
        public bool LogicPushOriginVerified
        {
            get { return !_logicPushOriginUnverified; }
        }

        /// <summary>R667 (A-PC-01): the sequence number the unverified
        /// origin was adopted at, which is a LOWER BOUND on the events
        /// that preceded it in this board-side run. Zero when the origin
        /// is verified.</summary>
        public int LogicPushOriginSequence
        {
            get { return _logicPushOriginUnverified ? (int)_logicPushOriginSequence : 0; }
        }

        /// <summary>R179: pull one unbroken DMA frame using an already-configured
        /// Live session (zero redundant SET_LOGIC traffic per frame).</summary>
        public EnfLogicCapture PullLogicLiveFrame(EnfLogicCapture session,
            int settleMs, Func<bool> abort = null)
        {
            if (session == null) throw new ArgumentNullException("session");
            int floor = LogicLaws.SettleMsFor(session.Depth,
                session.ActualRateHz > 0 ? session.ActualRateHz : LogicLaws.StandardMinRateHz);
            if (settleMs < floor) settleMs = floor;
            string note = null;
            ushort[] words = PullRecord(session.Depth, settleMs, session.ActualRateHz, ref note, abort);
            return new EnfLogicCapture
            {
                RequestedDepth = session.RequestedDepth,
                Depth = session.Depth,
                DepthMax = session.DepthMax,
                Groups = session.Groups,
                ActualRateHz = session.ActualRateHz,
                Words = words,
                Note = note
            };
        }

        /// <summary>R170: arm → fill → stop → pull. The one retry exists
        /// because a stop that lands before the DMA's first sample makes the
        /// port answer LOGIC_BLOCK with ENF_ST_PARAM ("bad parameter") — a
        /// TIMING fact that has nothing to do with the flash's age. The old
        /// code surfaced it raw and the window blamed the firmware.</summary>
        /// <summary>R613: is an event with a backwards-looking 16-bit sequence
        /// delta a genuine LATE arrival, or a forward hole bigger than 32768?
        ///
        /// The block's own absolute sample index settles it. Late repeats
        /// ground already covered (index before what we expect next);
        /// a forward hole presents ground not yet reached. When the event
        /// carries no block, or we have no sample baseline yet, there is no
        /// witness -- and an unwitnessed claim of lateness is exactly how the
        /// old defect stayed silent, so we refuse to assume it.</summary>
        private bool LooksGenuinelyLate(EnfLogicStreamEvent ev)
        {
            if (!_logicPushHasSample) return false;
            if (ev.BlockBytes == null || ev.BlockBytes.Length < 17) return false;
            uint first;
            try { first = LogicBlock.Parse(ev.BlockBytes, LogicBlock.MaxStreamPairs).Header.First; }
            catch (Exception) { return false; }
            // Serial arithmetic: behind-or-equal means already covered.
            return unchecked(first - _logicPushExpectedSample) >= 0x80000000u;
        }

        private ushort[] PullRecord(int depth, int settle, int expectedRateHz, ref string note, Func<bool> abort)
        {
            bool empty = false;
            ushort[] words = PullOnce(depth, settle, expectedRateHz, out empty, abort);
            if (words.Length != 0)
            {
                AppendIncompleteRecordNote(words.Length, depth, ref note);
                return words;
            }
            // one honest second chance, with a longer settle window
            int longer = settle + Math.Max(100, settle / 2);
            if (longer > 60000) longer = 60000;
            if (longer <= settle) longer = settle + 100;
            if (abort != null && abort()) return words;
            words = PullOnce(depth, longer, expectedRateHz, out empty, abort);
            if (words.Length != 0)
            {
                note = "the first pull came back empty (the stop beat the DMA's first sample) — "
                    + "re-armed with a " + longer.ToString(CultureInfo.InvariantCulture)
                    + " ms settle window, which worked";
                AppendIncompleteRecordNote(words.Length, depth, ref note);
            }
            else
            {
                note = "the engine answered no samples twice (settle " + settle.ToString(
                    CultureInfo.InvariantCulture) + " ms, then " + longer.ToString(
                    CultureInfo.InvariantCulture) + " ms) — the record is empty, not missing";
            }
            return words;
        }

        private static void AppendIncompleteRecordNote(int count, int depth, ref string note)
        {
            if (count >= depth) return;
            string detail = "incomplete record: received " + count.ToString(CultureInfo.InvariantCulture)
                + " of " + depth.ToString(CultureInfo.InvariantCulture) + " requested samples";
            note = string.IsNullOrEmpty(note) ? detail : note + "; " + detail;
        }

        /// <summary>R174.1 (his «دکمه استاپ ۳-۴ ثانیه طول می‌کشد»): the settle
        /// wait is the fill time and it used to be ONE Thread.Sleep — a live
        /// Stop could not be seen until the whole wait had elapsed, so the UI
        /// froze for seconds. The wait is chopped into 20 ms slices, each one
        /// checking the caller's abort door; the record then ends where the
        /// user stopped it.</summary>
        private static void SettleSleep(int ms, Func<bool> abort)
        {
            int left = ms;
            while (left > 0)
            {
                if (abort != null && abort()) return;
                int slice = left > 20 ? 20 : left;
                Thread.Sleep(slice);
                left -= slice;
            }
        }

        private ushort[] PullOnce(int depth, int settle, int expectedRateHz, out bool empty, Func<bool> abort)
        {
            empty = false;
            if (abort != null && abort()) return new ushort[0];
            try
            {
                ArmLogic();
            }
            catch (InvalidOperationException armEx)
            {
                // R170b: an ARM that answers BUSY (0x05) or ORDER (0x04) is a
                // state the board can LEAVE — a STOP clears it. (His bench read
                // 0x03, which no retry can fix; this is the neighbouring class,
                // and one round trip is cheap next to a dead capture.)
                if (armEx is LogicStopUnconfirmedException
                    || armEx.Message.IndexOf("0x05", StringComparison.OrdinalIgnoreCase) < 0
                    && armEx.Message.IndexOf("0x04", StringComparison.OrdinalIgnoreCase) < 0)
                {
                    throw;
                }
                StopLogic(); // retry only after confirmed disarm
                ArmLogic();
            }
            // F-43: never silently truncate below the caller's own ceiling.
            // LogicLaws.SettleMsFor already bounds settle to 60 s; clamping
            // to 30 s here cut a legitimate 50-60 s fill in half, guaranteeing
            // an empty first pull at extreme depths. 60 s keeps a bound while
            // agreeing with the producer's ceiling.
            if (settle > 0) SettleSleep(Math.Min(settle, 60000), abort);
            StopLogic();
            if (abort != null && abort()) return new ushort[0];
            var words = new ushort[depth];
            uint filled = 0;
            uint observedRecordRate = 0;
            int guard = 0;
            int pairsCap = LogicBlock.MaxPairs;
            int maxBlocks = depth + 32;
            while (filled < (uint)depth && guard++ < maxBlocks)
            {
                if (abort != null && abort()) break;
                EnfCtlResponse response = RequestLogicBlock(filled, pairsCap);
                // 0x06 is OVERRUN (response buffer), whereas 0x05 is BUSY.
                // The older 160-byte response fits 35 pairs; retry the same
                // offset, and classify the retry's actual status as well.
                if (response != null && response.Status == EnfProtocol.StOverrun && pairsCap > 35)
                {
                    pairsCap = 35;
                    continue;
                }
                // For this valid request the firmware returns PARAM when its
                // logic_read produced no words. Keep any prefix, with the
                // incomplete note added by PullRecord; retry only when empty.
                if (response != null && response.Status == EnfProtocol.StParam)
                {
                    if (filled == 0)
                    {
                        empty = true;
                        Array.Resize(ref words, 0);
                        return words;
                    }
                    break;
                }
                // Busy, bad command, persistent overrun, timeouts and malformed
                // replies are errors, not evidence of an empty capture.
                RequireOk(response, "LOGIC_BLOCK");
                LogicBlock block = LogicBlock.Parse(response.Body);
                // LOGIC_BLOCK(from) is addressed by an absolute record
                // sample offset. Never join a stale/overlapping reply or
                // crop an overlong span and call the result contiguous.
                if (block.Header.First != filled)
                    throw new InvalidOperationException("Logic record index mismatch: requested " + filled
                        + ", received " + block.Header.First + "; the record was discarded.");
                if (block.Header.Samples > (uint)depth - filled)
                    throw new InvalidOperationException("Logic block exceeds the requested record depth; the record was discarded.");
                if (block.Header.Samples > 0)
                {
                    if (expectedRateHz > 0 && block.Header.RateHz != (uint)expectedRateHz)
                        throw new InvalidOperationException("Logic block rate differs from SET_LOGIC echo; the capture was discarded rather than relabelled.");
                    if (observedRecordRate != 0 && block.Header.RateHz != observedRecordRate)
                        throw new InvalidOperationException("Logic record block rate changed within the capture; the record was discarded.");
                    observedRecordRate = block.Header.RateHz;
                }
                if (block.Pairs.Count == 0) break;
                ushort[] span = block.Expand();
                for (int i = 0; i < span.Length && filled < (uint)depth; i++)
                {
                    words[filled++] = span[i];
                }
                // R167: the count lives on the header (LogicBlock has
                // Pairs and Header; Samples is the header's field) — his
                // CS1061, and the reason a local of a project type is now
                // swept for members that do not exist on it.
                if (block.Header.Samples == 0) break;
            }
            if (abort != null && abort()) return new ushort[0];
            if (filled < (uint)depth)
            {
                Array.Resize(ref words, (int)filled);
            }
            return words;
        }

        private static EnfLogicEcho ParseLogicEcho(byte[] body)
        {
            var echo = new EnfLogicEcho();
            // the firmware prefixes every echo with its own CRC-16 (the
            // SET_ACQ_CONFIG convention); verify it before parsing TLVs.
            if (body == null || body.Length < 4)
                throw new InvalidOperationException("SET_LOGIC echo body too short.");
            ushort ck = (ushort)(body[0] | (body[1] << 8));
            ushort want = EnfProtocol.Crc16(body, 2, body.Length - 2);
            if (ck != want)
            {
                throw new InvalidOperationException(
                    "SET_LOGIC echo CRC-16 mismatch (expected 0x" + want.ToString("X4", CultureInfo.InvariantCulture)
                    + ", got 0x" + ck.ToString("X4", CultureInfo.InvariantCulture) + ").");
            }
            int at = 2;
            while (at < body.Length)
            {
                if (at + 2 > body.Length)
                    throw new InvalidOperationException("SET_LOGIC echo contains truncated TLV header.");
                byte tag = body[at];
                int len = body[at + 1];
                if (at + 2 + len > body.Length)
                    throw new InvalidOperationException("SET_LOGIC echo contains truncated TLV payload.");
                switch (tag)
                {
                    case 0x50:
                        if (len == 4) echo.RateHz = (int)ReadU32(body, at + 2);
                        break;
                    case 0x51:
                        if (len == 4) echo.Depth = (int)ReadU32(body, at + 2);
                        break;
                    case 0x52:
                        if (len == 4)
                        {
                            echo.TriggerMask = (ushort)(body[at + 2] | (body[at + 3] << 8));
                            echo.TriggerValue = (ushort)(body[at + 4] | (body[at + 5] << 8));
                            echo.HasTrigger = true;
                        }
                        break;
                    case 0x53:
                        if (len == 2)
                        {
                            echo.PreSamples = (ushort)(body[at + 2] | (body[at + 3] << 8));
                            echo.HasPreSamples = true;
                        }
                        break;
                    case 0x56:
                        if (len == 1) echo.Groups = body[at + 2];
                        break;
                    case 0x57:
                        if (len == 4) echo.DepthMax = (int)ReadU32(body, at + 2);
                        break;
                    case 0x58:
                        if (len == 1)
                        {
                            echo.MaxPerf = body[at + 2] != 0;
                            echo.HasMaxPerf = true;
                        }
                        break;
                    case 0x5A:
                        if (len == 2)
                        {
                            echo.LaneMask = (ushort)(body[at + 2] | (body[at + 3] << 8));
                            echo.HasLaneMask = true;
                        }
                        break;
                    case 0x5F:
                        if (len == 4)
                        {
                            echo.PullCfg = ReadU32(body, at + 2);
                            echo.HasPullCfg = true;
                        }
                        break;
                }
                at += 2 + len;
            }
            return echo;
        }
    }
}
