// =====================================================================
// ENF OcsFFT — Transport / LoopbackTransport.cs
// ---------------------------------------------------------------------------
// An in-process ITransport used by the test suite and a future demo mode:
// everything written is echoed back (after a tiny configurable delay), with
// optional pattern responses — e.g. write "AT" and receive "OK\r\n".
// =====================================================================

using System;
using System.Collections.Generic;
using System.Threading;
using Enf.OcsFFT.Core;

namespace Enf.OcsFFT.Transport
{
    public sealed class LoopbackTransport : ITransport
    {
        private readonly object _lock = new object();
        private readonly Queue<byte> _rx = new Queue<byte>(4096);
        private readonly List<Rule> _rules = new List<Rule>();
        private bool _open;
        private int _echoDelayMs;

        private sealed class Rule
        {
            public string Trigger;      // matched case-insensitively against the tail
            public string Response;     // queued as bytes when the trigger matches
        }

        public LoopbackTransport(int echoDelayMs = 0)
        {
            _echoDelayMs = echoDelayMs;
        }

        public string Description
        {
            get { return "Loopback (test transport)"; }
        }

        public bool IsOpen
        {
            get { lock (_lock) { return _open; } }
        }

        public int BytesAvailable
        {
            get { lock (_lock) { return _rx.Count; } }
        }

        public bool Dtr { get; set; }
        public bool Rts { get; set; }

        /// <summary>When non-empty, the transport greets the reader with this text on open.</summary>
        public string Greeting { get; set; }

        /// <summary>Add an automatic response rule: when a write ends with the
        /// trigger text, the response is queued into the RX side.</summary>
        public void AddRule(string trigger, string response)
        {
            lock (_lock)
            {
                _rules.Add(new Rule { Trigger = trigger, Response = response });
            }
        }

        public void Open()
        {
            lock (_lock)
            {
                if (_open) throw new InvalidOperationException("Loopback transport is already open.");
                _open = true;
                _rx.Clear();
                if (!string.IsNullOrEmpty(Greeting))
                {
                    EnqueueLocked(System.Text.Encoding.UTF8.GetBytes(Greeting));
                }
            }
        }

        public void Close()
        {
            lock (_lock)
            {
                _open = false;
                _rx.Clear();
            }
        }

        public int Read(byte[] buffer, int offset, int count)
        {
            lock (_lock)
            {
                int take = Math.Min(count, _rx.Count);
                for (int i = 0; i < take; i++)
                {
                    buffer[offset + i] = _rx.Dequeue();
                }
                return take;
            }
        }

        public void Write(byte[] buffer, int offset, int count)
        {
            if (count <= 0) return;
            var data = new byte[count];
            Buffer.BlockCopy(buffer, offset, data, 0, count);

            if (_echoDelayMs > 0) Thread.Sleep(_echoDelayMs);

            string text = System.Text.Encoding.UTF8.GetString(data);

            lock (_lock)
            {
                if (!_open) throw new System.IO.IOException("Loopback transport is not open.");
                EnqueueLocked(data);

                foreach (Rule rule in _rules)
                {
                    if (!string.IsNullOrEmpty(rule.Trigger) &&
                        text.IndexOf(rule.Trigger, StringComparison.OrdinalIgnoreCase) >= 0)
                    {
                        EnqueueLocked(System.Text.Encoding.UTF8.GetBytes(rule.Response));
                    }
                }
            }
        }

        public void PurgeBuffers()
        {
            lock (_lock)
            {
                _rx.Clear();
            }
        }

        public void Dispose()
        {
            Close();
        }

        /// <summary>Queue data directly on the RX side (test scripting).</summary>
        public void InjectRx(byte[] data)
        {
            lock (_lock)
            {
                EnqueueLocked(data);
            }
        }

        private void EnqueueLocked(byte[] data)
        {
            foreach (byte b in data)
            {
                _rx.Enqueue(b);
            }
        }
    }
}
