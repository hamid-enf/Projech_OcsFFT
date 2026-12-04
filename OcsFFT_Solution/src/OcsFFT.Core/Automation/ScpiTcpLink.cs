// =====================================================================
// ENF OcsFFT — Core / Automation / ScpiTcpLink.cs
// ---------------------------------------------------------------------
// The thin part: bytes over TCP. Everything protocol-shaped lives above
// this so that the protocol can be tested without a network, and so that
// the ONE behaviour that cannot be faked -- a real instrument closing
// mid-trace -- has exactly one place to be handled.
//
// Two settings are not defaults, they are decisions:
//   * NoDelay. Nagle would add up to 40 ms per command for a 6-byte
//     write, and a 1001-point sweep is 1001 writes.
//   * A read timeout that the caller sets. The client reports a timeout
//     as a desynchronization, because the instrument's answer is still
//     coming.
// =====================================================================
using System;
using System.Net.Sockets;
using System.Text;

namespace Enf.OcsFFT.Core.Automation
{
    /// <summary>TCP/IP raw-socket link (the SOCKET flavour of a VISA resource).</summary>
    public sealed class ScpiTcpLink : IScpiLink
    {
        /// <summary>The wire is bare ASCII/UTF-8 without a preamble; a BOM on the
        /// first write is three bytes of garbage the instrument sees as a command.</summary>
        private static readonly Encoding WireEncoding = new UTF8Encoding(false);

        private readonly TcpClient _client;
        private readonly NetworkStream _stream;
        private readonly byte[] _buf = new byte[8192];
        private int _bufStart;
        private int _bufEnd;

        public string Host { get; private set; }
        public int Port { get; private set; }

        private ScpiTcpLink(TcpClient client, string host, int port)
        {
            _client = client;
            _client.NoDelay = true;
            _stream = client.GetStream();
            Host = host;
            Port = port;
        }

        /// <summary>
        /// Open a raw-socket session. Throws on failure with the reason, because
        /// a caller that continues after a silent failure talks to nothing.
        /// </summary>
        public static ScpiTcpLink Open(string host, int port, int timeoutMs)
        {
            if (string.IsNullOrEmpty(host)) throw new ArgumentException("host is empty", "host");
            if (port <= 0 || port > 65535) throw new ArgumentOutOfRangeException("port");
            var client = new TcpClient();
            try
            {
                client.NoDelay = true;
                if (timeoutMs > 0)
                {
                    client.ReceiveTimeout = timeoutMs;
                    client.SendTimeout = timeoutMs;
                }
                client.Connect(host, port);
                return new ScpiTcpLink(client, host, port);
            }
            catch (Exception ex)
            {
                try { client.Close(); } catch { }
                throw new InvalidOperationException(
                    "could not open " + host + ":" + port + " -- " + ex.Message, ex);
            }
        }

        public bool IsOpen
        {
            get { return _client != null && _client.Connected; }
        }

        public void Write(string text)
        {
            if (text == null) throw new ArgumentNullException("text");
            byte[] bytes = WireEncoding.GetBytes(text + "\n");
            _stream.Write(bytes, 0, bytes.Length);
            _stream.Flush();
        }

        public string ReadLine()
        {
            var sb = new StringBuilder(64);
            while (true)
            {
                if (_bufStart >= _bufEnd)
                {
                    int n = _stream.Read(_buf, 0, _buf.Length);
                    if (n <= 0) return null;            // the peer closed
                    _bufStart = 0;
                    _bufEnd = n;
                }
                byte b = _buf[_bufStart++];
                if (b == (byte)'\n') return sb.ToString();
                if (b != (byte)'\r') sb.Append((char)b);
            }
        }

        public byte[] ReadBytes(int count)
        {
            if (count < 0) throw new ArgumentOutOfRangeException("count");
            var result = new byte[count];
            int got = 0;

            // Anything already buffered comes first -- a block header and its
            // payload usually arrive in one TCP segment.
            while (got < count && _bufStart < _bufEnd)
                result[got++] = _buf[_bufStart++];

            while (got < count)
            {
                int n = _stream.Read(result, got, count - got);
                if (n <= 0) break;                      // closed early: truncated
                got += n;
            }
            if (got != count)
            {
                var shortData = new byte[got];
                Array.Copy(result, shortData, got);
                return shortData;
            }
            return result;
        }

        public void Dispose()
        {
            try { if (_stream != null) _stream.Dispose(); } catch { }
            try { if (_client != null) _client.Close(); } catch { }
        }
    }
}
