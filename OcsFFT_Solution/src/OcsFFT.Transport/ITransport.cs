// =====================================================================
// ENF OcsFFT — Transport / ITransport.cs
// ---------------------------------------------------------------------------
// The hardware I/O boundary. Everything above this interface (worker,
// services, UI) is transport-agnostic, which is what will later let the
// SAME oscilloscope and FFT engine run over USB/serial for slow links and
// raw Ethernet/TCP-UDP for the 1 MHz+ capture path — without touching a
// single line above the transport.
// =====================================================================

using System;

namespace Enf.OcsFFT.Transport
{
    /// <summary>
    /// A byte-stream transport (serial port today; Ethernet socket later).
    ///
    /// Threading contract: one transport instance is owned exclusively by
    /// the serial worker thread. Implementations must be cheap to query
    /// (BytesAvailable) and must never block indefinitely on Read/Write.
    /// </summary>
    public interface ITransport : IDisposable
    {
        /// <summary>Human-readable description, e.g. "COM3 — USB Serial Port".</summary>
        string Description { get; }

        /// <summary>True between a successful Open() and Close()/Dispose().</summary>
        bool IsOpen { get; }

        /// <summary>Number of bytes ready to read right now (non-blocking).
        /// Throws when the port errors — a dead link is an error, not
        /// silence (R88/S1-21: the old swallow idled the consumer
        /// forever with "no data").</summary>
        int BytesAvailable { get; }

        /// <summary>
        /// Open the transport. Throws on failure; a transport that failed to
        /// open is safe to Dispose.
        /// </summary>
        void Open();

        /// <summary>Close and release the OS handle. Safe to call twice.</summary>
        void Close();

        /// <summary>
        /// Read up to <paramref name="count"/> bytes into the buffer. Returns
        /// the number of bytes read; returns 0 if nothing arrived within the
        /// read window (never blocks longer than the configured read timeout).
        /// </summary>
        int Read(byte[] buffer, int offset, int count);

        /// <summary>Write bytes to the wire. Throws on timeout or failure.</summary>
        void Write(byte[] buffer, int offset, int count);

        /// <summary>Data terminal ready line (serial only; no-op elsewhere).</summary>
        bool Dtr { get; set; }

        /// <summary>Request to send line (serial only; no-op elsewhere).</summary>
        bool Rts { get; set; }

        /// <summary>Drop everything in the input/output queues.</summary>
        void PurgeBuffers();
    }
}
