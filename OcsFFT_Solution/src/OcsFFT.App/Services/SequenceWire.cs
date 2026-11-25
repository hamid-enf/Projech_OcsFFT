// =====================================================================
// ENF OcsFFT — App / Services / SequenceWire.cs
// ---------------------------------------------------------------------------
// R175 (C3): the ISequenceWire implementation over the serial console's
// SerialService — the send/expect steps of the YAML test sequences talk
// through THIS. Send pushes the payload out (the service echoes TX into
// the terminal itself, so the wire order and the echo order can never
// diverge); WaitResponse polls the RX chunks that arrive AFTER the send
// mark until one contains the pattern or the timeout expires (null IS
// the timeout). The host is static on purpose — the SerialTapHub
// pattern: the console window and the sequence window live in one
// process and neither owns the other.
// =====================================================================

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using System.Threading;
using Enf.OcsFFT.Core;
using Enf.OcsFFT.Core.Automation;

namespace Enf.OcsFFT.App.Services
{
    /// <summary>The static bridge: MainWindow registers its SerialService;
    /// the Test Sequence window asks for a wire. Never a detour — a tap
    /// and a push, nothing else.</summary>
    public static class SequenceWireHost
    {
        // Named _hosted (not _service): the static-check suite resolves
        // field names FILE-wide - a name shared with SequenceWire's
        // readonly instance field would false-positive both the readonly
        // and the static-access checks.
        private static SerialService _hosted;

        /// <summary>Register the console's service (MainWindow, once).</summary>
        public static void Register(SerialService service)
        {
            _hosted = service;
        }

        /// <summary>A wire over the console, or null when the console is
        /// not connected (the sequence then Errors its send/expect steps
        /// honestly).</summary>
        public static ISequenceWire TryCreate()
        {
            SerialService service = _hosted;
            if (service == null || !service.IsConnected) return null;
            return new SequenceWire(service);
        }
    }

    /// <summary>The wire: one send stamps the time, the wait consumes
    /// only the RX that follows it (an OLD response still sitting in the
    /// terminal must never satisfy a NEW expect).</summary>
    public sealed class SequenceWire : ISequenceWire
    {
        // R111 (S17d3-01): the wire's TRUE TONGUE — Latin-1 (page 28591):
        // every byte 0..255 maps to exactly one char and back, the
        // lossless byte-preserving mapping a serial terminal shows. The
        // old ASCII shape turned a payload 'é' into 0x3F — '?' — ON THE
        // WIRE (the device received a different command than the YAML
        // said) and decoded RX bytes >= 128 as '?' (a UTF-8 or binary
        // response could never match its own expect pattern).
        private static readonly Encoding WireEncoding = Encoding.GetEncoding(28591);

        private readonly SerialService _service;
        private DateTime _sentAt;

        public SequenceWire(SerialService service)
        {
            if (service == null) throw new ArgumentNullException("service");
            _service = service;
        }

        public void Send(string payloadText)
        {
            if (string.IsNullOrEmpty(payloadText))
            {
                throw new ArgumentException("The wire payload is empty.");
            }
            // R111 (S17d3-01): a character above 255 cannot ride a byte
            // wire — the HONEST REFUSAL, never a silent best-fit '?'
            // (the YAML author learns at the step, not at the device).
            foreach (char c in payloadText)
            {
                if (c > 255)
                {
                    throw new ArgumentException("The wire payload carries '" + c
                        + "' (U+" + ((int)c).ToString("X4", CultureInfo.InvariantCulture)
                        + ") — a byte wire cannot carry it (Latin-1 covers 0..255).");
                }
            }
            // Stamp BEFORE the send: only RX chunks at or after this moment
            // count as the response. The TX echo lands at the same moment
            // but is filtered by direction.
            _sentAt = DateTime.UtcNow;
            if (!_service.Send(WireEncoding.GetBytes(payloadText)))
            {
                throw new InvalidOperationException("The port did not accept the payload (closed or TX-saturated).");
            }
        }

        public string WaitResponse(string contains, int timeoutMs)
        {
            if (string.IsNullOrEmpty(contains))
            {
                throw new ArgumentException("The expect pattern is empty.");
            }
            DateTime deadline = DateTime.UtcNow.AddMilliseconds(Math.Max(0, timeoutMs));
            // R111 (S17d3-01): DECODE ONCE — the version-cursored wait.
            // The old shape re-snapshotted the WHOLE buffer and
            // re-decoded every RX chunk since the send on EVERY 25 ms
            // poll (O(history) work and allocations, forever). The
            // cursor fetches only the NEW chunks; each byte is decoded
            // exactly once into the accumulated text, and the pattern
            // match runs over the accumulated whole (a seam spanning
            // two chunks still matches).
            var text = new StringBuilder();
            long cursor = -1;   // the first sweep sees the whole buffer (send-mark filtered)
            while (true)
            {
                long newVersion;
                List<TerminalChunk> fresh = _service.Buffer.SnapshotAfterVersion(cursor, out newVersion);
                for (int i = 0; i < fresh.Count; i++)
                {
                    TerminalChunk chunk = fresh[i];
                    if (chunk.Direction != Direction.Rx || chunk.Data == null) continue;
                    if (cursor < 0 && chunk.TimestampUtc < _sentAt) continue;   // the first sweep honours the send mark
                    text.Append(WireEncoding.GetString(chunk.Data));
                }
                cursor = newVersion;
                if (fresh.Count > 0 && text.ToString().Contains(contains))
                {
                    return text.ToString();
                }
                if (DateTime.UtcNow >= deadline) return null;
                Thread.Sleep(25);
            }
        }
    }
}
