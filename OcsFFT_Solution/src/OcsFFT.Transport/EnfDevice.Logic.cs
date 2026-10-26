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
using Enf.OcsFFT.Core.Devices;
using System.Globalization;
using System.Threading;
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
            public int TriggerSampleIndex = -1;
            /// <summary>R170: what the pull had to work around (empty first
            /// read, a retry), or empty when the first attempt was clean.</summary>
            public string Note = string.Empty;
            public bool Clamped { get { return DepthMax > 0 && RequestedDepth > DepthMax; } }
        }

        private volatile bool _logicMaxPerfActive;

        /// <summary>R187: true when hardware Max-Performance (20 MS/s ceiling)
        /// is currently enabled on the connected board.</summary>
        public bool IsLogicMaxPerfActive { get { return _logicMaxPerfActive; } }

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
            int quantizedHz = LogicLaws.QuantizeTimerRate(rateHz);
            byte[] payload = null;
            if (laneMask == 0xFFFF)
            {
                payload = LogicBlock.BuildConfig(rateHz, depth, triggerMask,
                    triggerValue, preSamples, groups, _logicMaxPerfActive);
            }
            else
            {
                payload = LogicBlock.BuildConfig(rateHz, depth, triggerMask,
                    triggerValue, preSamples, groups, _logicMaxPerfActive, laneMask);
            }
            EnfCtlResponse response = SendCommand(EnfProtocol.CmdSetLogic, payload,
                _options.CommandTimeoutMs, 2);
            RequireOk(response, "SET_LOGIC");
            EnfLogicEcho echo = ParseLogicEcho(response.Body);
            if ((echo.RateHz != rateHz && echo.RateHz != quantizedHz)
                || echo.Depth != depth || echo.Groups != groups)
            {
                throw new InvalidOperationException("SET_LOGIC echo disagrees with the request: asked "
                    + rateHz + " Hz / " + depth + " samples / groups 0x"
                    + groups.ToString("X2", CultureInfo.InvariantCulture) + ", the board echoed "
                    + echo.RateHz + " Hz / " + echo.Depth + " samples / groups 0x"
                    + echo.Groups.ToString("X2", CultureInfo.InvariantCulture) + ".");
            }
            return echo;
        }

        /// <summary>R174.12 / R187: toggle hardware Max-Performance mode on the STM32H7
        /// (quiesces ADC streaming, DAC/AWG, boot 20 kHz TestTones, and PWM
        /// Pattern DMA2 transfers, unlocking 20 MS/s). Synchronizes host _state
        /// via Stop() before enabling, and re-applies any active host DAC/AWG
        /// waveforms via ReapplyActiveDacCalibration() upon disabling.</summary>
        public bool SetLogicMaxPerf(bool enable)
        {
            if (enable && _state == DeviceState.Streaming)
            {
                try { Stop(); } catch { }
            }
            if (!enable)
            {
                _logicMaxPerfActive = false;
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
                _logicMaxPerfActive = enable;
                if (!enable)
                {
                    try { ReapplyActiveDacCalibration(); } catch { }
                }
                return true;
            }
            _logicMaxPerfActive = false;
            if (response != null && response.Status == EnfProtocol.StBadCmd)
            {
                return false;
            }
            RequireOk(response, "LOGIC_MAXPERF");
            return true;
        }

        /// <summary>Start the port's logic engine.</summary>
        public void ArmLogic()
        {
            EnfCtlResponse response = SendCommand(EnfProtocol.CmdLogicArm, new byte[0],
                _options.CommandTimeoutMs, 2);
            if (response != null && response.Status != EnfProtocol.StOk)
            {
                throw new InvalidOperationException(DescribeArmRefusal(response));
            }
            RequireOk(response, "LOGIC_ARM");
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
        private const int LogicPushQueueCap = 16384;

        private void DrainParserLogicPushLocked()
        {
            List<EnfLogicStreamEvent> src = _parser.LogicStreamEvents;
            if (src.Count == 0) return;
            lock (_logicPushGate)
            {
                for (int i = 0; i < src.Count; i++)
                {
                    if (_logicPushQueue.Count >= LogicPushQueueCap)
                    {
                        _logicPushQueue.Dequeue();
                    }
                    _logicPushQueue.Enqueue(src[i]);
                }
                Monitor.PulseAll(_logicPushGate);
            }
            src.Clear();
        }

        private void ResetLogicPushQueue()
        {
            lock (_logicPushGate)
            {
                _logicPushQueue.Clear();
                _logicPushHasSample = false;
                _logicPushExpectedSample = 0;
            }
        }

        /// <summary>Stop it (the record stays readable).</summary>
        public void StopLogic()
        {
            EnfCtlResponse response = SendCommand(EnfProtocol.CmdLogicStop, new byte[0],
                _options.CommandTimeoutMs, 2);
            _logicPushActive = false;
            lock (_logicPushGate)
            {
                Monitor.PulseAll(_logicPushGate);
            }
            RequireOk(response, "LOGIC_STOP");
        }

        /// <summary>One run-length block.</summary>
        public LogicBlock ReadLogicBlock(uint from, int pairs)
        {
            byte[] payload = LogicBlock.BuildRequest(from, pairs);
            EnfCtlResponse response = SendCommand(EnfProtocol.CmdLogicBlock, payload,
                _options.CommandTimeoutMs, 2);
            RequireOk(response, "LOGIC_BLOCK");
            return LogicBlock.Parse(response.Body);
        }

        /// <summary>R185/R186: arm continuous gapless logic streaming (CmdLogicStreamArm = 0x21).
        /// Requests R186 autonomous Double-Buffer -> SDRAM RLE UDP push first (payload={1});
        /// falls back transparently to R185 circular poll (payload={}) or pre-R185 burst capture.</summary>
        public bool TryArmLogicStream(out string refusalDetail)
        {
            bool pushActive;
            return TryArmLogicStream(out refusalDetail, out pushActive);
        }

        public bool TryArmLogicStream(out string refusalDetail, out bool pushActive)
        {
            refusalDetail = null;
            pushActive = false;
            _logicPushActive = false;
            ResetLogicPushQueue();

            // 1) Request R186 autonomous UDP push mode (payload = { 1 })
            EnfCtlResponse response = SendCommand(EnfProtocol.CmdLogicStreamArm, new byte[] { 1 },
                _options.CommandTimeoutMs, 2);
            if (response != null && response.Status == EnfProtocol.StBadLen)
            {
                // R185 firmware accepted only len == 0 -> fall back cleanly
                response = SendCommand(EnfProtocol.CmdLogicStreamArm, new byte[0],
                    _options.CommandTimeoutMs, 2);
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
                try { StopLogic(); } catch { }
                ResetLogicPushQueue();
                response = SendCommand(EnfProtocol.CmdLogicStreamArm, new byte[] { 1 },
                    _options.CommandTimeoutMs, 2);
                if (response != null && response.Status == EnfProtocol.StBadLen)
                {
                    response = SendCommand(EnfProtocol.CmdLogicStreamArm, new byte[0],
                        _options.CommandTimeoutMs, 2);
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

        /// <summary>R186: dequeue one autonomous UDP EvLogicStream (0x06) RLE frame,
        /// blocking up to <paramref name="waitMs"/> when the queue is temporarily empty.
        /// Tracks exact sample-index continuity so even an external Ethernet switch drop
        /// is accounted in <paramref name="droppedSamples"/>.</summary>
        public ushort[] WaitDequeueLogicStreamPush(int waitMs, out uint droppedSamples, out uint actualRateHz)
        {
            droppedSamples = 0;
            actualRateHz = 0;
            EnfLogicStreamEvent ev = null;
            lock (_logicPushGate)
            {
                if (_logicPushQueue.Count == 0 && waitMs > 0 && _logicPushActive)
                {
                    Monitor.Wait(_logicPushGate, waitMs);
                }
                if (_logicPushQueue.Count > 0)
                {
                    ev = _logicPushQueue.Dequeue();
                }
            }
            if (ev == null)
            {
                return new ushort[0];
            }
            droppedSamples = ev.DroppedSamples;
            if (ev.BlockBytes == null || ev.BlockBytes.Length < 17)
            {
                if (_logicPushHasSample && droppedSamples > 0)
                {
                    _logicPushExpectedSample += droppedSamples;
                }
                return new ushort[0];
            }
            LogicBlock blk = LogicBlock.Parse(ev.BlockBytes, LogicBlock.MaxStreamPairs);
            actualRateHz = blk.Header.RateHz;
            if (_logicPushHasSample)
            {
                uint expectedAfterDrop = _logicPushExpectedSample + droppedSamples;
                uint netGap = blk.Header.First - expectedAfterDrop;
                if (netGap > 0 && netGap < 0x80000000u)
                {
                    droppedSamples += netGap;
                }
            }
            _logicPushHasSample = true;
            _logicPushExpectedSample = blk.Header.First + blk.Header.Samples;
            if (blk.Header.Samples == 0 || blk.Pairs.Count == 0)
            {
                return new ushort[0];
            }
            return blk.Expand();
        }

        /// <summary>R185: drain unread samples from the running circular-DMA logic ring without
        /// stopping TIM4 or DMA2 (CmdLogicStreamRead = 0x22). Payload is [maxPairs u16 LE];
        /// reply body is [droppedSamples u32 LE] followed by an optional LogicBlock when > 0 unread
        /// words were available.</summary>
        public ushort[] ReadLogicStreamSlice(int maxPairs, out uint droppedSamples, out uint actualRateHz)
        {
            droppedSamples = 0;
            actualRateHz = 0;
            if (maxPairs < 1) maxPairs = 1;
            if (maxPairs > 238) maxPairs = 238;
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
            {
                return new ushort[0];
            }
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
            if (blk.Header.Samples == 0 || blk.Pairs.Count == 0)
            {
                return new ushort[0];
            }
            return blk.Expand();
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
            EnfLogicEcho applied = SetLogic(rateHz, depth, triggerMask, triggerValue, preSamples, groups, laneMask);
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
            result.Words = PullRecord(depth, settleMs, ref result.Note, abort);
            return result;
        }

        /// <summary>R189: real armed stream-backed triggered capture with circular
        /// pre-trigger ring buffer. Streams continuously at zero sample loss via
        /// R186/R185 circular/DBM DMA while scanning every sample against <paramref name="pattern"/>
        /// (X / 0 / 1 / ↑ / ↓ / ↕ combinational AND across D0..D6).
        /// In Auto mode (<paramref name="autoRollover"/> = true), if no match fires
        /// within <paramref name="timeoutMs"/>, returns the latest free-running
        /// window with AutoRolled = true; in Normal mode, disarms cleanly with
        /// Triggered = false so the previous capture is preserved.</summary>
        public EnfLogicCapture CaptureTriggeredRecord(int rateHz, int depth,
            LogicPattern pattern, int preSamples, int groups, ushort laneMask,
            int timeoutMs, bool autoRollover, Func<bool> abort = null)
        {
            if (pattern == null || pattern.IsEmpty)
            {
                int plainSettle = LogicLaws.SettleMsFor(depth, rateHz);
                return CaptureRecord(rateHz, depth, 0, 0, 0, plainSettle, groups, laneMask, abort);
            }

            int depthMax = QueryLogicDepthMax(groups);
            int wanted = depth;
            if (depth <= 0) depth = 16384;
            int ringCap = depthMax > 0 ? Math.Min(65504, depthMax) : 65504;
            if (ringCap < 1024) ringCap = Math.Max(16, depthMax);
            if (preSamples < 0) preSamples = 0;
            if (preSamples >= depth) preSamples = Math.Max(0, depth - 1);

            EnfLogicEcho applied = SetLogic(rateHz, ringCap, 0, 0, 0, groups, laneMask);
            int actualRate = applied.RateHz > 0 ? applied.RateHz : LogicLaws.QuantizeTimerRate(rateHz);
            string armRefusal;
            bool pushActive;
            if (!TryArmLogicStream(out armRefusal, out pushActive))
            {
                // Pre-R185 legacy flash fallback: finite capture + software trigger search
                int fallbackSettle = LogicLaws.SettleMsFor(Math.Min(depth, ringCap), actualRate);
                return CaptureRecord(rateHz, Math.Min(depth, ringCap), 0, 0, 0,
                    fallbackSettle, groups, laneMask, abort);
            }

            uint mustOne, mustZero, riseMask, fallMask, eitherMask;
            LogicTrigger.CompileMasks(pattern, LogicCapture.MaxLanes,
                out mustOne, out mustZero, out riseMask, out fallMask, out eitherMask);

            int preCap = Math.Max(1, preSamples);
            var preRing = new ushort[preCap];
            int preWrite = 0;
            int preCount = 0;

            int autoCap = Math.Max(16, depth);
            var autoRing = autoRollover ? new ushort[autoCap] : null;
            int autoWrite = 0;
            int autoCount = 0;

            ushort[] outWords = null;
            int outFilled = 0;
            int triggerInWindow = -1;
            bool triggered = false;
            bool hasPrev = false;
            uint prevWord = 0;
            long deadlineTicks = DateTime.UtcNow.Ticks + (long)Math.Max(60, timeoutMs) * TimeSpan.TicksPerMillisecond;

            try
            {
                while (true)
                {
                    if (abort != null && abort())
                    {
                        break;
                    }
                    uint dropped;
                    uint chunkRate;
                    ushort[] chunk = pushActive
                        ? WaitDequeueLogicStreamPush(20, out dropped, out chunkRate)
                        : ReadLogicStreamSlice(236, out dropped, out chunkRate);
                    if (chunkRate > 0) actualRate = (int)chunkRate;

                    if (chunk == null || chunk.Length == 0)
                    {
                        if (!pushActive) Thread.Sleep(4);
                        if (!triggered && DateTime.UtcNow.Ticks >= deadlineTicks)
                        {
                            break;
                        }
                        continue;
                    }

                    for (int i = 0; i < chunk.Length; i++)
                    {
                        ushort w = chunk[i];
                        if (autoRing != null && !triggered)
                        {
                            autoRing[autoWrite] = w;
                            autoWrite = (autoWrite + 1) % autoCap;
                            if (autoCount < autoCap) autoCount++;
                        }

                        if (!triggered)
                        {
                            if (preSamples == 0 || preCount >= Math.Min(preSamples, 1))
                            {
                                if (LogicTrigger.MatchesCompiled(prevWord, w, hasPrev,
                                    mustOne, mustZero, riseMask, fallMask, eitherMask))
                                {
                                    triggered = true;
                                    int keepPre = Math.Min(preSamples, preCount);
                                    outWords = new ushort[depth];
                                    int readStart = (preWrite - keepPre + preCap) % preCap;
                                    for (int p = 0; p < keepPre; p++)
                                    {
                                        outWords[p] = preRing[(readStart + p) % preCap];
                                    }
                                    triggerInWindow = keepPre;
                                    outWords[keepPre] = w;
                                    outFilled = keepPre + 1;
                                    if (outFilled >= depth)
                                    {
                                        break;
                                    }
                                    prevWord = w;
                                    hasPrev = true;
                                    continue;
                                }
                            }
                            if (preSamples > 0)
                            {
                                preRing[preWrite] = w;
                                preWrite = (preWrite + 1) % preCap;
                                if (preCount < preSamples) preCount++;
                            }
                        }
                        else
                        {
                            outWords[outFilled++] = w;
                            if (outFilled >= depth)
                            {
                                break;
                            }
                        }
                        prevWord = w;
                        hasPrev = true;
                    }

                    if (triggered && outFilled >= depth)
                    {
                        break;
                    }
                    if (!triggered && DateTime.UtcNow.Ticks >= deadlineTicks)
                    {
                        break;
                    }
                }
            }
            finally
            {
                try { StopLogic(); } catch { }
            }

            if (abort != null && abort())
            {
                return null;
            }

            if (triggered && outWords != null)
            {
                if (outFilled < outWords.Length)
                {
                    Array.Resize(ref outWords, outFilled);
                }
                return new EnfLogicCapture
                {
                    RequestedDepth = wanted,
                    Depth = outWords.Length,
                    DepthMax = Math.Max(depthMax, depth),
                    Groups = groups,
                    ActualRateHz = actualRate,
                    Words = outWords,
                    Triggered = true,
                    TriggerSampleIndex = triggerInWindow
                };
            }

            if (autoRollover && autoRing != null && autoCount > 0)
            {
                var freeRun = new ushort[autoCount];
                int start = (autoWrite - autoCount + autoCap) % autoCap;
                for (int k = 0; k < autoCount; k++)
                {
                    freeRun[k] = autoRing[(start + k) % autoCap];
                }
                return new EnfLogicCapture
                {
                    RequestedDepth = wanted,
                    Depth = freeRun.Length,
                    DepthMax = Math.Max(depthMax, depth),
                    Groups = groups,
                    ActualRateHz = actualRate,
                    Words = freeRun,
                    Triggered = false,
                    AutoRolled = true,
                    TriggerSampleIndex = -1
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
                TriggerSampleIndex = -1
            };
        }

        /// <summary>R179: configure the board's logic engine ONCE before a
        /// continuous Live loop so each frame only runs ARM -> settle -> STOP
        /// -> LOGIC_BLOCK without re-sending SET_LOGIC(1000,16) + SET_LOGIC
        /// between frames, and reports the exact 240 MHz TIM4 rate.</summary>
        public EnfLogicCapture ConfigureLogicLive(int rateHz, int depth,
            int groups = LogicLaws.GroupBoth, ushort laneMask = 0xFFFF)
        {
            int depthMax = QueryLogicDepthMax(groups);
            int wanted = depth;
            if (depthMax > 0 && depth > depthMax)
            {
                depth = depthMax;
            }
            EnfLogicEcho applied = SetLogic(rateHz, depth, 0, 0, 0, groups, laneMask);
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
            ushort[] words = PullRecord(session.Depth, settleMs, ref note, abort);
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
        private ushort[] PullRecord(int depth, int settle, ref string note, Func<bool> abort)
        {
            bool empty = false;
            ushort[] words = PullOnce(depth, settle, out empty, abort);
            if (words.Length != 0) return words;
            // one honest second chance, with a longer settle window
            int longer = settle + Math.Max(100, settle / 2);
            if (longer > 60000) longer = 60000;
            if (longer <= settle) longer = settle + 100;
            if (abort != null && abort()) return words;
            words = PullOnce(depth, longer, out empty, abort);
            if (words.Length != 0)
            {
                note = "the first pull came back empty (the stop beat the DMA's first sample) — "
                    + "re-armed with a " + longer.ToString(CultureInfo.InvariantCulture)
                    + " ms settle window, which worked";
            }
            else
            {
                note = "the engine answered no samples twice (settle " + settle.ToString(
                    CultureInfo.InvariantCulture) + " ms, then " + longer.ToString(
                    CultureInfo.InvariantCulture) + " ms) — the record is empty, not missing";
            }
            return words;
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

        private ushort[] PullOnce(int depth, int settle, out bool empty, Func<bool> abort)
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
                if (armEx.Message.IndexOf("0x05", StringComparison.OrdinalIgnoreCase) < 0
                    && armEx.Message.IndexOf("0x04", StringComparison.OrdinalIgnoreCase) < 0)
                {
                    throw;
                }
                try { StopLogic(); } catch (Exception) { }
                ArmLogic();
            }
            if (settle > 0) SettleSleep(Math.Min(settle, 30000), abort);
            StopLogic();
            if (abort != null && abort()) return new ushort[0];
            var words = new ushort[depth];
            uint filled = 0;
            int guard = 0;
            int pairsCap = LogicBlock.MaxPairs;
            int maxBlocks = depth + 32;
            while (filled < (uint)depth && guard++ < maxBlocks)
            {
                if (abort != null && abort()) break;
                LogicBlock block;
                try
                {
                    block = ReadLogicBlock(filled, pairsCap);
                }
                catch (InvalidOperationException ex)
                {
                    // R179: pre-R179 firmware had ENF_RESP_BUF == 160 (<= 35 pairs)
                    // and answered 0x05 (OVERRUN) on dense toggle blocks when asked
                    // for 240 pairs; fall back seamlessly to 35 pairs so unflashed
                    // boards never fail on high-frequency signals.
                    if (pairsCap > 35
                        && ex.Message != null
                        && ex.Message.IndexOf("0x05", StringComparison.OrdinalIgnoreCase) >= 0)
                    {
                        pairsCap = 35;
                        block = ReadLogicBlock(filled, pairsCap);
                    }
                    else if (filled == 0)
                    {
                        // R170: "bad parameter" from the FIRST read means the
                        // record was empty (enf_ctl.c answers ENF_ST_PARAM when
                        // logic_read returns 0 words) — an empty record, and the
                        // caller decides whether to retry.
                        empty = true;
                        Array.Resize(ref words, 0);
                        return words;
                    }
                    else
                    {
                        throw;
                    }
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
            // SET_ACQ_CONFIG convention); the TLVs start after it
            if (body == null || body.Length < 4) return echo;
            int at = 2;
            while (at + 2 <= body.Length)
            {
                byte tag = body[at];
                int len = body[at + 1];
                if (at + 2 + len > body.Length) break;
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
                        }
                        break;
                    case 0x53:
                        if (len == 2) echo.PreSamples = (ushort)(body[at + 2] | (body[at + 3] << 8));
                        break;
                    case 0x56:
                        if (len == 1) echo.Groups = body[at + 2];
                        break;
                    case 0x57:
                        if (len == 4) echo.DepthMax = (int)ReadU32(body, at + 2);
                        break;
                    case 0x58:
                        if (len == 1) echo.MaxPerf = body[at + 2] != 0;
                        break;
                    case 0x5A:
                        if (len == 2) echo.LaneMask = (ushort)(body[at + 2] | (body[at + 3] << 8));
                        break;
                }
                at += 2 + len;
            }
            return echo;
        }
    }
}
