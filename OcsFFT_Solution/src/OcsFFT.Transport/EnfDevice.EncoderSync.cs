// =====================================================================
// ENF OcsFFT — Transport / EnfDevice.EncoderSync.cs (partial)
// ---------------------------------------------------------------------------
// R189 — Hardware Timer + DMA finite burst (1x / Nx / infinite) and
// <10 ns multi-timer synchronous release (CmdPwmSyncStart = 0x23) for
// multi-wire protocol encoders (I2C, SMBus, SPI, I2S).
// Keeps EnfDevice.cs completely untouched (preserving pinned line numbers).
// =====================================================================

using System;

namespace Enf.OcsFFT.Transport
{
    public sealed partial class EnfDevice
    {
        // R681 (B-4 / B14): one negotiation per connection. Null = not
        // asked yet; never re-asked, because a board does not grow new
        // silicon mid-session and a second round trip before every upload
        // is latency for nothing.
        private EnfEncoderCaps _encoderCaps;

        /// <summary>R681 (B-4 / B14) — ask the board what its encoder
        /// (pattern) wire can do, once per connection.
        ///
        /// <para>A board older than R681 answers ST_BAD_CMD or
        /// ST_UNSUPPORTED. That is not a failure: the host falls back to
        /// <see cref="EnfEncoderCaps.Legacy"/>, which is exactly what it
        /// used to assume, and the result carries
        /// <see cref="EnfEncoderCaps.Negotiated"/> = false so a caller can
        /// tell an assumption from an answer. A board that replies with
        /// the wrong length or a different wire version is REFUSED — a
        /// table layout the two ends read differently does not fail
        /// loudly, it drives the wrong waveform.</para></summary>
        public EnfEncoderCaps GetEncoderCaps()
        {
            if (_encoderCaps != null) return _encoderCaps;
            EnfCtlResponse response = SendCommand(EnfProtocol.CmdEncoderCaps,
                new byte[0], _options.CommandTimeoutMs, 2);
            if (response == null
                || response.Status == EnfProtocol.StBadCmd
                || response.Status == EnfProtocol.StUnsupported)
            {
                _encoderCaps = EnfEncoderCaps.Legacy();
                return _encoderCaps;
            }
            RequireOk(response, "ENCODER_CAPS");
            EnfEncoderCaps caps;
            string error;
            if (!EnfEncoderCaps.TryParse(response.Body, out caps, out error))
            {
                throw new InvalidOperationException("ENCODER_CAPS: " + error);
            }
            _encoderCaps = caps;
            return _encoderCaps;
        }

        /// <summary>R681: the negotiated encoder caps, or null when 0x27
        /// has not been asked yet on this connection. A getter, not a
        /// negotiation — tests and the UI read it without emitting a
        /// command.</summary>
        public EnfEncoderCaps NegotiatedEncoderCaps { get { return _encoderCaps; } }

        /// <summary>R189: upload a hardware timer + DMA pattern supporting
        /// RepeatCount (0 = infinite circular, 1..65535 = hardware DMA_NORMAL
        /// finite burst) and HoldStart (arm timer+DMA halted at CNT=0 awaiting
        /// <see cref="TrySyncStartPwmPatterns"/>). A requested finite repeat
        /// or held start must be echoed exactly; unsupported firmware is
        /// refused rather than silently driving a different waveform.</summary>
        public EnfPwmPatternEcho SetPwmPatternEx(EnfPwmPatternRequest request, uint[] table)
        {
            if (request == null) throw new ArgumentNullException("request");
            if (table == null) throw new ArgumentNullException("table");
            if (table.Length != request.Points)
            {
                throw new ArgumentException(
                    "The table (" + table.Length + " words) must match the "
                    + "plan's Points (" + request.Points + ").", "table");
            }
            for (int i = 0; i < table.Length; i++)
            {
                if (table[i] > request.Arr + 1)
                {
                    throw new ArgumentOutOfRangeException("table",
                        "table[" + i + "] = " + table[i] + " exceeds ARR+1 ("
                        + (request.Arr + 1) + ") — the board would refuse it.");
                }
            }
            GuardPwmOutput(request.Output);
            // R681 (B-4 / B14): ask BEFORE the plan goes out. A table the
            // board cannot hold must be refused while nothing is armed —
            // discovering it from a failed echo means the output has
            // already been reconfigured for a plan that cannot complete.
            EnfEncoderCaps caps = GetEncoderCaps();
            if (request.Points > caps.MaxPoints)
            {
                throw new ArgumentOutOfRangeException("request",
                    "The table has " + request.Points + " points but the board "
                    + (caps.Negotiated ? "reports a maximum of " : "is assumed to hold at most ")
                    + caps.MaxPoints + ".");
            }
            using (BeginPwmOperation())
            {
                EnfCtlResponse response = SendCommand(EnfProtocol.CmdSetPwmPattern,
                    request.BuildPayload(), _options.CommandTimeoutMs, 2);
                if (response != null && response.Status == EnfProtocol.StUnsupported
                    && (request.RepeatCount > 0 || request.HoldStart))
                    throw new InvalidOperationException("The board does not support the requested finite repeat or held start; no automatic continuous/sequential fallback was attempted.");
                RequireOk(response, "SET_PWM_PATTERN");
                EnfPwmPatternEcho echo = VerifyPwmPatternEcho(response, request.Output);
                if (echo.Psc != request.Psc || echo.Arr != request.Arr
                    || echo.Points != request.Points || echo.Received != 0)
                {
                    throw new InvalidOperationException(
                        "SET_PWM_PATTERN plan echo mismatch: requested PSC="
                        + request.Psc + " ARR=" + request.Arr + " points="
                        + request.Points + " but the board reports PSC=" + echo.Psc
                        + " ARR=" + echo.Arr + " points=" + echo.Points
                        + " received=" + echo.Received + ".");
                }
                RequirePatternExecutionEcho(request, echo);
                // R681: the chunk size is the BOARD's number now, clamped
                // to the pre-R681 value a legacy board was built around.
                int chunkWords = caps.MaxChunkWords;
                if (chunkWords > EnfProtocol.EncoderLegacyMaxChunkWords)
                {
                    chunkWords = EnfProtocol.EncoderLegacyMaxChunkWords;
                }
                int sent = 0;
                while (sent < table.Length)
                {
                    int n = Math.Min(chunkWords, table.Length - sent);
                    // R681 continuation: only to a board that said it reads
                    // this byte. To every other board it stays the 0x00 pad
                    // it has always been.
                    byte continuation = EnfProtocol.PatChunkLegacy;
                    if (caps.SupportsContinuation)
                    {
                        continuation = (sent + n >= table.Length)
                            ? EnfProtocol.PatChunkFinal
                            : EnfProtocol.PatChunkMore;
                    }
                    response = SendCommand(EnfProtocol.CmdSetPwmPatternData,
                        EnfPwmPatternRequest.BuildChunkPayload(request.Output, table,
                            sent, n, continuation),
                        _options.CommandTimeoutMs, 2);
                    RequireOk(response, "SET_PWM_PATTERN_DATA");
                    sent += n;
                    echo = VerifyPwmPatternEcho(response, request.Output);
                    RequirePatternExecutionEcho(request, echo);
                    if (echo.Psc != request.Psc || echo.Arr != request.Arr || echo.Points != request.Points)
                        throw new InvalidOperationException("SET_PWM_PATTERN_DATA changed the echoed timer or table plan during upload.");
                    if (echo.Received != sent)
                    {
                        throw new InvalidOperationException(
                            "SET_PWM_PATTERN_DATA progress mismatch: sent " + sent
                            + " words, the board stored " + echo.Received + ".");
                    }
                }
                uint wantSum = EnfPwmPatternRequest.TableSum(table);
                bool validHeld = request.HoldStart && echo.HasHoldStart && echo.HoldStart;
                if ((request.HoldStart ? (echo.Running || !validHeld) : !echo.Running)
                    || echo.Sum != wantSum)
                {
                    throw new InvalidOperationException(
                        "SET_PWM_PATTERN completed but the board reports "
                        + (echo.Running ? "running" : "NOT running") + " with sum 0x"
                        + echo.Sum.ToString("X8") + " (our table sums to 0x"
                        + wantSum.ToString("X8") + ").");
                }
                return echo;
            }
        }

        private static void RequirePatternExecutionEcho(EnfPwmPatternRequest request, EnfPwmPatternEcho echo)
        {
            // Zero/false are deliberately omitted by current firmware. Nonzero
            // request tags must be present and exact BEFORE any table chunk.
            if ((request.RepeatCount > 0 && (!echo.HasRepeatCount || echo.RepeatCount != request.RepeatCount))
                || (request.RepeatCount == 0 && echo.HasRepeatCount && echo.RepeatCount != 0))
                throw new InvalidOperationException("SET_PWM_PATTERN did not echo the requested repeat count; no fallback is allowed.");
            if ((request.HoldStart && (!echo.HasHoldStart || !echo.HoldStart))
                || (!request.HoldStart && echo.HasHoldStart && echo.HoldStart))
                throw new InvalidOperationException("SET_PWM_PATTERN did not echo the requested held-start mode; no fallback is allowed.");
        }

        /// <summary>R189: synchronously start all held PWM pattern timers in
        /// <paramref name="outputMask"/> within one back-to-back register loop
        /// Returns false on pre-R189 firmware. A successful response must
        /// acknowledge exactly the requested mask; physical skew is not measured.</summary>
        public bool TrySyncStartPwmPatterns(byte outputMask, out byte startedMask)
        {
            startedMask = 0;
            if (outputMask == 0) throw new ArgumentOutOfRangeException("outputMask", "A synchronized start needs at least one output.");
            using (BeginPwmOperation())
            {
                EnfCtlResponse response = SendCommand(EnfProtocol.CmdPwmSyncStart,
                    new byte[] { outputMask }, _options.CommandTimeoutMs, 2);
                if (response == null)
                {
                    return false;
                }
                if (response.Status == EnfProtocol.StBadCmd
                    || response.Status == EnfProtocol.StUnsupported)
                {
                    return false;
                }
                RequireOk(response, "PWM_SYNC_START");
                if (response.Body == null || response.Body.Length != 1)
                    throw new InvalidOperationException("PWM_SYNC_START did not report a complete started mask.");
                startedMask = response.Body[0];
                if (startedMask != outputMask)
                    throw new InvalidOperationException("PWM_SYNC_START acknowledged mask 0x"
                        + startedMask.ToString("X2") + ", not requested mask 0x" + outputMask.ToString("X2") + ".");
                return true;
            }
        }
    }
}
