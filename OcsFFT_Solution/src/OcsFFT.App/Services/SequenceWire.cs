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
            // Stamp BEFORE the send: only RX chunks at or after this moment
            // count as the response. The TX echo lands at the same moment
            // but is filtered by direction.
            _sentAt = DateTime.UtcNow;
            if (!_service.Send(Encoding.ASCII.GetBytes(payloadText)))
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
            while (true)
            {
                var text = new StringBuilder();
                var snapshot = _service.Buffer.Snapshot();
                for (int i = 0; i < snapshot.Count; i++)
                {
                    TerminalChunk chunk = snapshot[i];
                    if (chunk.Direction != Direction.Rx || chunk.Data == null
                        || chunk.TimestampUtc < _sentAt)
                    {
                        continue;
                    }
                    text.Append(Encoding.ASCII.GetString(chunk.Data));
                }
                if (text.ToString().Contains(contains))
                {
                    return text.ToString();
                }
                if (DateTime.UtcNow >= deadline) return null;
                Thread.Sleep(25);
            }
        }
    }
}
