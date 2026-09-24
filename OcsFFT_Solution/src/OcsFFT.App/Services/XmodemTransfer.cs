// =====================================================================
// ENF OcsFFT — App / Services / XmodemTransfer.cs
// --------------------------------------------------------------------------- 
// R179 (C4): the IXmodemWire implementation over the console's
// SerialService — the XMODEM engines (Core/Xmodem.cs) talk through THIS.
// The RX side is the worker's EXCLUSIVE raw tap (SerialService.
// InstallRawTap): Feed enqueues on the serial loop thread (never blocks
// — lock, enqueue, pulse) and Read dequeues with a timeout on the
// transfer's worker thread; the TX side is the service's ordinary Send
// (the transfer turns EchoTx OFF for its duration so the terminal never
// renders binary — the clean Info lines are the terminal's view of a
// transfer). No UI thread involvement anywhere on this path: the UI
// never waits on the transfer (the R75 doctrine) and the transfer never
// touches the UI except through marshalled progress callbacks.
// =====================================================================

using System;
using System.Collections.Generic;
using System.Threading;
using Enf.OcsFFT.Core;

namespace Enf.OcsFFT.App.Services
{
    /// <summary>The byte pipe between the XMODEM engine and the serial
    /// console: a Monitor-signalled byte queue fed by the worker's raw
    /// tap.</summary>
    public sealed class XmodemWire : IXmodemWire
    {
        private readonly object _gate = new object();
        private readonly Queue<byte> _rx = new Queue<byte>();
        private readonly SerialService _service;

        public XmodemWire(SerialService service)
        {
            if (service == null) throw new ArgumentNullException("service");
            _service = service;
        }

        /// <summary>The tap callback (the serial loop thread): enqueue
        /// the fresh bytes and wake one waiting reader. Never blocks.</summary>
        public void Feed(byte[] data, int count)
        {
            if (data == null || count <= 0) return;
            lock (_gate)
            {
                for (int i = 0; i < count; i++)
                {
                    _rx.Enqueue(data[i]);
                }
                Monitor.Pulse(_gate);
            }
        }

        /// <summary>One byte, or -1 when the timeout expired (the queue
        /// stayed empty for the whole budget).</summary>
        public int Read(int timeoutMs)
        {
            lock (_gate)
            {
                while (_rx.Count == 0)
                {
                    if (!Monitor.Wait(_gate, timeoutMs)) return -1;
                }
                return _rx.Dequeue();
            }
        }

        /// <summary>Raw bytes out through the service's TX queue.</summary>
        public bool Write(byte[] payload)
        {
            if (payload == null || payload.Length == 0) return false;
            return _service.Send(payload);
        }
    }
}
