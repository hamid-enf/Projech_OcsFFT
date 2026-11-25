// =====================================================================
// ENF OcsFFT — Transport / SerialPortTransport.cs
// ---------------------------------------------------------------------------
// ITransport over System.IO.Ports.SerialPort (serial / USB CDC / adapters).
//
// Performance notes (important for the high-rate goals of this project):
//   * ReadBufferSize is sized generously (1 MiB default, 4 MiB max) because
//     the Win32 driver only moves data out of its own FIFO when the managed
//     buffer has room;
//   * the read path is poll-then-read (BytesToRead → Read), which avoids the
//     per-timeout TimeoutException the blocking Read API would otherwise
//     raise ~20×/s while idle;
//   * System.IO.Ports on .NET Framework comfortably sustains ~1 MB/s. When
//     we pass that (Ethernet-class oscilloscope streams) the plan is a
//     dedicated Win32 overlapped-I/O transport or the Ethernet transport —
//     both slot in behind ITransport. See docs/ARCHITECTURE.md.
// =====================================================================

using System;
using System.IO;
using System.IO.Ports;
using Enf.OcsFFT.Core;

namespace Enf.OcsFFT.Transport
{
    public sealed class SerialPortTransport : ITransport
    {
        public const int DefaultReadBufferSize = 1 * 1024 * 1024;
        public const int DefaultWriteBufferSize = 256 * 1024;

        private readonly SerialSettings _settings;
        private readonly int _readBufferSize;
        private SerialPort _port;

        public SerialPortTransport(SerialSettings settings,
            int readBufferSize = DefaultReadBufferSize,
            int writeBufferSize = DefaultWriteBufferSize)
        {
            if (settings == null) throw new ArgumentNullException("settings");
            _settings = settings;
            _readBufferSize = Math.Max(4096, readBufferSize);
            WriteBufferSize = Math.Max(4096, writeBufferSize);
        }

        public int WriteBufferSize { get; private set; }

        public string Description
        {
            get
            {
                string port = _settings.Port ?? "";
                return port + (_port != null && _port.IsOpen ? " @ " + _port.BaudRate + " baud" : "");
            }
        }

        public bool IsOpen
        {
            get { return _port != null && _port.IsOpen; }
        }

        public int BytesAvailable
        {
            get
            {
                SerialPort port = _port;
                if (port == null || !port.IsOpen) return 0;
                // R88 (S1-21): a dead port is an ERROR, not silence. The
                // old swallow translated the pulled cable's IOException
                // into "no data", and WireDevice's pump idled FOREVER —
                // an eternal silence no counter ever named. The throw
                // rides to the pump's outer catch (Faulted + the Error
                // event); EnfDevice's command path already catches and
                // reports "serial RX unreadable" instead of the lying
                // "0 byte(s) waiting on serial RX".
                return port.BytesToRead;
            }
        }

        public bool Dtr
        {
            get
            {
                SerialPort port = _port;
                return port != null && port.IsOpen && port.DtrEnable;
            }
            set
            {
                SerialPort port = _port;
                if (port != null && port.IsOpen) port.DtrEnable = value;
            }
        }

        public bool Rts
        {
            get
            {
                SerialPort port = _port;
                return port != null && port.IsOpen && port.RtsEnable;
            }
            set
            {
                SerialPort port = _port;
                if (port != null && port.IsOpen) port.RtsEnable = value;
            }
        }

        public void Open()
        {
            // R31/V2 S1-20: the re-open guard — a second Open closes the
            // OLD port first. The previous shape overwrote _port and
            // leaked it open, so the next Open hit
            // UnauthorizedAccessException on OUR OWN port until an
            // explicit Close or app exit. LoopbackTransport refuses a
            // double-open; a serial port re-binds — close-then-open is
            // the honest serial law (and the pairing half of S1-13: an
            // EnfDevice.Open that fails mid-way can now always re-open).
            if (_port != null) Close();
            if (string.IsNullOrEmpty(_settings.Port))
            {
                throw new InvalidOperationException("No port selected.");
            }

            var port = new SerialPort(
                _settings.Port,
                _settings.BaudRate,
                MapParity(_settings.Parity),
                _settings.DataBits.Numeric(),
                MapStopBits(_settings.StopBits))
            {
                Handshake = MapHandshake(_settings.FlowControl),
                ReadTimeout = Math.Max(10, _settings.ReadTimeoutMs),
                WriteTimeout = Math.Max(10, _settings.WriteTimeoutMs),
                ReadBufferSize = _readBufferSize,
                WriteBufferSize = WriteBufferSize,
                DtrEnable = _settings.Dtr,
                RtsEnable = _settings.Rts,
                // Null bytes must flow — binary protocols use them.
                DiscardNull = false,
                ParityReplace = (byte)0
            };

            port.Open();
            _port = port;
        }

        public void Close()
        {
            SerialPort port = _port;
            _port = null;
            if (port == null) return;
            try
            {
                if (port.IsOpen)
                {
                    // Short timeouts first: closing with a pending blocking
                    // read can hang on some drivers.
                    port.ReadTimeout = 10;
                    port.WriteTimeout = 10;
                    port.Close();
                }
            }
            catch (Exception)
            {
                // Close must never throw — unplug races land here.
            }
            finally
            {
                try { port.Dispose(); } catch (Exception) { }
            }
        }

        public int Read(byte[] buffer, int offset, int count)
        {
            SerialPort port = _port;
            if (port == null || !port.IsOpen) return 0;

            int available = port.BytesToRead;
            if (available <= 0) return 0;
            if (count > available) count = available;
            return port.Read(buffer, offset, count);
        }

        public void Write(byte[] buffer, int offset, int count)
        {
            SerialPort port = _port;
            if (port == null || !port.IsOpen)
            {
                throw new IOException("The port is not open.");
            }
            port.Write(buffer, offset, count);
        }

        public void PurgeBuffers()
        {
            SerialPort port = _port;
            if (port == null || !port.IsOpen) return;
            try
            {
                port.DiscardInBuffer();
                port.DiscardOutBuffer();
            }
            catch (Exception)
            {
            }
        }

        public void Dispose()
        {
            Close();
        }

        // ------------------------------------------------------------------
        private static Parity MapParity(ParityMode mode)
        {
            switch (mode)
            {
                case ParityMode.Even: return Parity.Even;
                case ParityMode.Odd: return Parity.Odd;
                case ParityMode.Mark: return Parity.Mark;
                case ParityMode.Space: return Parity.Space;
                default: return Parity.None;
            }
        }

        private static StopBits MapStopBits(StopBitsMode mode)
        {
            switch (mode)
            {
                case StopBitsMode.OnePointFive: return StopBits.OnePointFive;
                case StopBitsMode.Two: return StopBits.Two;
                default: return StopBits.One;
            }
        }

        private static Handshake MapHandshake(FlowControlMode mode)
        {
            switch (mode)
            {
                case FlowControlMode.RtsCts: return Handshake.RequestToSend;
                case FlowControlMode.XonXoff: return Handshake.XOnXOff;
                default: return Handshake.None;
            }
        }
    }
}
