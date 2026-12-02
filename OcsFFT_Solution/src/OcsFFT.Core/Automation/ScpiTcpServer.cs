// =====================================================================
// ENF OcsFFT — Core / Automation / ScpiTcpServer.cs
// ---------------------------------------------------------------------------
// R282at-B24 (his order «هر کدوم که بدرد میخوره پیاده‌اش کن» — the V4
// report's best idea, judged against the codebase first): SCPI over
// TCP/IP, port 5025. The ENGINE, parser and command table already exist
// (ScpiEngine — the console and the script lab speak it); this class is
// only the missing 10%: the IEEE 488.2 TRANSPORT. A pure pipe:
//
//     TCP client line  ->  execute(line)  ->  response line (queries only)
//
// execute runs on the OWNER thread (the UI — the marshalling lambda is
// supplied by MainWindow, exactly like the console runs on the UI). The
// server never touches an instrument itself, never rewrites a command,
// never invents a response: what ScpiEngine answers is what the wire
// carries. Products this unlocks: MATLAB, Python (PyVISA), LabVIEW —
// and HIS OWN acceptance benches become scripts.
//
// THE LAWS (the wire-console precedent, R281):
//   * bound to LOOPBACK only — an automation socket on 127.0.0.1, never
//     a LAN service the user did not ask for;
//   * one named log line per executed command (the forensics he asked
//     the wire console for — a scripted bench leaves its trail);
//   * queries (non-empty engine response) answer with ONE LF-terminated
//     line; commands answer NOTHING (IEEE 488.2 — a client that reads
//     after a command must time out, that is the standard's own shape);
//   * every client thread is a BACKGROUND thread — the server can never
//     keep the process alive;
//   * Stop() is idempotent and deterministic: listener closed, clients
//     closed, threads joined with a timeout;
//   * R93 (S17a-05, his V2 report): THE FOUR WALLS — the cross-protocol
//     gate (an HTTP-shaped first line closes the connection BEFORE any
//     execution: port 5025 is not in the browsers' blocked list and a
//     page's fetch would run its body lines), the 64 KiB LINE CAP (the
//     bounded read — ReadLine would allocate whatever the sender ships),
//     the 8-CLIENT CAP (a thread-per-connection with no cap is a trivial
//     DoS), and the 256-char LOG BOUND (log forging bounded). The
//     optional SYST:AUTH token is adjudicated out (his own word:
//     optional) — loopback-only + default-off + the four walls are the
//     boundary.
// =====================================================================

using System;
using System.Collections.Generic;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Threading;

namespace Enf.OcsFFT.Core.Automation
{
    /// <summary>The IEEE 488.2 TCP transport for the SCPI engine. One
    /// server per process, owned by whoever called Start (MainWindow);
    /// execute is marshalled to the owner thread by the supplied
    /// lambda and must never throw (a thrown execute is answered on the
    /// wire with the standard's device-specific error and logged).</summary>
    public sealed class ScpiTcpServer : IDisposable
    {
        /// <summary>The standard SCPI raw-socket port (VICP aside, every
        /// vendor speaks plain TCP here).</summary>
        public const int DefaultPort = 5025;

        /// <summary>R93 (S17a-05): the LINE CAP — ReadLine() would
        /// allocate whatever the sender ships (a 2 GB line = 2 GB of
        /// memory). A line longer than this closes the connection: the
        /// command never executes, the memory never grows.</summary>
        public const int MaxLineChars = 64 * 1024;

        /// <summary>R93 (S17a-05): the CLIENT CAP — a thread per
        /// connection with no ceiling is a trivial DoS; the 9th client
        /// is refused (closed immediately, one log line) and the 8 stay
        /// alive.</summary>
        public const int MaxClients = 8;

        /// <summary>R93 (S17a-05): the LOG BOUND — every logged line is
        /// clamped at 256 chars (253 + "..."): log forging bounded, the
        /// log readable.</summary>
        public const int LogTextLimit = 256;

        /// <summary>R282at-B25c (HIS CONSOLE CAUGHT IT — the *IDN? response
        /// arrived as ï»¿ENF,...): Encoding.UTF8 carries a BOM PREAMBLE and
        /// StreamWriter writes it before the first line — three garbage
        /// bytes on the wire that pollute the first response a real client
        /// (PyVISA, MATLAB) ever reads. The wire is bare UTF-8, no
        /// preamble.</summary>
        private static readonly System.Text.Encoding WireEncoding =
            new System.Text.UTF8Encoding(false);

        private readonly Func<string, string> _execute;
        private readonly Action<int, string> _onTransportError;
        private TcpListener _listener;
        private Thread _acceptThread;
        private ManualResetEvent _stopSignal;
        private readonly object _lifecycleGate = new object();
        private readonly object _clientsGate = new object();
        private readonly List<TcpClient> _clients = new List<TcpClient>();
        private volatile bool _running;

        /// <summary>True between a successful Start and Stop.</summary>
        public bool IsRunning { get { return _running; } }

        /// <summary>The bound port (an OS-assigned ephemeral port when
        /// Start was called with 0 — the self-test's law).</summary>
        public int Port { get; private set; }

        /// <param name="execute">Runs one command line on the owner
        /// thread; returns the response text, or null/empty for a
        /// command (no wire answer) or an absent instrument.</param>
        /// <param name="onTransportError">Optional callback invoked when execute throws so the engine's error queue records -110.</param>
        public ScpiTcpServer(Func<string, string> execute, Action<int, string> onTransportError = null)
        {
            if (execute == null) throw new ArgumentNullException("execute");
            _execute = execute;
            _onTransportError = onTransportError;
        }

        /// <summary>Bind loopback and start serving. Port 0 asks the OS
        /// for a free port (tests). Returns false (and logs the reason)
        /// when the port is taken — the caller owns the user-facing
        /// verdict.</summary>
        public bool Start(int port)
        {
            lock (_lifecycleGate)
            {
                if (_running) return true;
                TcpListener listener = null;
                try
                {
                    listener = new TcpListener(IPAddress.Loopback, port);
                    listener.Start();
                    // An outstanding blocking Accept can make listener.Stop()
                    // itself hang on some runtimes. Poll a nonblocking socket
                    // instead; cancellation wakes the wait promptly.
                    listener.Server.Blocking = false;
                    Port = ((IPEndPoint)listener.LocalEndpoint).Port;
                }
                catch (Exception ex)
                {
                    if (listener != null) { try { listener.Stop(); } catch (Exception) { } }
                    Log.Error("SCPI server — port " + port.ToString() + " refused: " + ex.Message);
                    return false;
                }
                var stopSignal = new ManualResetEvent(false);
                _listener = listener;
                _stopSignal = stopSignal;
                _running = true;
                _acceptThread = new Thread(delegate() { AcceptLoop(listener, stopSignal); });
                _acceptThread.IsBackground = true;
                _acceptThread.Name = "scpi-tcp-accept";
                _acceptThread.Start();
                Log.Info("SCPI server — LISTENING on 127.0.0.1:" + Port.ToString()
                    + " (IEEE 488.2 line protocol; queries answer one line)");
                return true;
            }
        }

        /// <summary>Stop serving and disconnect every client. Idempotent;
        /// safe from any thread.</summary>
        public void Stop()
        {
            lock (_lifecycleGate)
            {
                if (!_running) return;
                _running = false;
                if (_stopSignal != null) _stopSignal.Set();
                try { if (_listener != null) _listener.Stop(); }
                catch (Exception) { }
                lock (_clientsGate)
                {
                    for (int i = 0; i < _clients.Count; i++)
                    {
                        try { _clients[i].Close(); }
                        catch (Exception) { }
                    }
                    _clients.Clear();
                }
                bool acceptStopped = _acceptThread == null || !_acceptThread.IsAlive;
                if (!acceptStopped && _acceptThread != Thread.CurrentThread)
                {
                    acceptStopped = _acceptThread.Join(500);
                    if (!acceptStopped) Log.Warn("SCPI server — accept worker did not stop within 500 ms.");
                }
                // A worker that missed the deadline still owns its token;
                // never dispose it underneath a pending WaitOne.
                if (acceptStopped && _stopSignal != null) _stopSignal.Dispose();
                _acceptThread = null;
                _listener = null;
                _stopSignal = null;
                Log.Info("SCPI server — stopped");
            }
        }

        public void Dispose()
        {
            Stop();
        }

        private void AcceptLoop(TcpListener listener, ManualResetEvent stopSignal)
        {
            while (!stopSignal.WaitOne(0))
            {
                TcpClient client = null;
                try
                {
                    client = listener.AcceptTcpClient();
                    // Accepted socket blocking inheritance differs by OS.
                    client.Client.Blocking = true;
                    client.NoDelay = true;
                }
                catch (SocketException ex) when (ex.SocketErrorCode == SocketError.WouldBlock)
                {
                    stopSignal.WaitOne(20);
                    continue;
                }
                catch (Exception)
                {
                    if (client != null) { try { client.Close(); } catch (Exception) { } }
                    break;   // Stop closes the listener; other errors end this worker.
                }
                bool refused = false;
                lock (_clientsGate)
                {
                    // Check the run token under the same lock as Stop's
                    // client retirement: a late accept cannot escape Stop.
                    if (stopSignal.WaitOne(0) || _clients.Count >= MaxClients)
                    {
                        refused = true;
                    }
                    else
                    {
                        _clients.Add(client);
                    }
                }
                if (refused)
                {
                    if (!stopSignal.WaitOne(0))
                        Log.Info("SCPI server — client refused (cap "
                            + MaxClients.ToString() + " reached)");
                    try { client.Close(); }
                    catch (Exception) { }
                    continue;
                }
                Log.Info("SCPI server — client connected ("
                    + _clients.Count.ToString() + " total)");
                Thread t = new Thread(ClientLoop);
                t.IsBackground = true;
                t.Name = "scpi-tcp-client";
                t.Start(client);
            }
        }

        private void ClientLoop(object state)
        {
            TcpClient client = (TcpClient)state;
            try
            {
                using (NetworkStream stream = client.GetStream())
                using (StreamReader reader = new StreamReader(stream, WireEncoding,
                    false, 4096, true))
                using (StreamWriter writer = new StreamWriter(stream, WireEncoding,
                    4096, true))
                {
                    writer.NewLine = "\n";
                    writer.AutoFlush = true;
                    // R93 (S17a-05): the FIRST non-blank line carries the
                    // cross-protocol verdict — after it, the wire is SCPI.
                    bool firstCommandLine = true;
                    while (_running)
                    {
                        bool overLong;
                        string line = ReadLineBounded(reader, MaxLineChars, out overLong);
                        if (overLong)
                        {
                            // the LINE CAP: the command never executes and
                            // the memory never grew past the cap.
                            Log.Info("SCPI server — line over "
                                + MaxLineChars.ToString() + " chars; connection closed");
                            break;
                        }
                        if (line == null) break;   // EOF — the client closed
                        line = line.Trim();
                        if (line.Length == 0) continue;   // a blank line is a no-op
                        if (firstCommandLine)
                        {
                            firstCommandLine = false;
                            if (LooksLikeHttp(line))
                            {
                                // R93 (S17a-05): the CROSS-PROTOCOL GATE —
                                // a browser page (or any local process) can
                                // POST here; the request line would eat a
                                // -113 but the BODY LINES WOULD EXECUTE
                                // (his test: curl -d ACQ:RUN). An
                                // HTTP-shaped first line closes the
                                // connection BEFORE any execution.
                                Log.Info("SCPI server — cross-protocol probe refused"
                                    + " (HTTP-shaped first line; nothing executed)");
                                break;
                            }
                        }
                        string response;
                        try
                        {
                            response = _execute(line);
                        }
                        catch (Exception ex)
                        {
                            // the owner thread died mid-marshall (shutdown) —
                            // queue -110 in the engine if wired and answer on wire
                            Log.Error("SCPI server — execute threw on '"
                                + LimitText(line) + "': " + ex.Message);
                            try { if (_onTransportError != null) _onTransportError(-110, "Execution interrupted"); }
                            catch (Exception) { }
                            response = "-110,\"Execution interrupted\"";
                        }
                        if (!string.IsNullOrEmpty(response))
                        {
                            writer.WriteLine(response);
                        }
                        Log.Info("SCPI: " + LimitText(line)
                            + (string.IsNullOrEmpty(response) ? "" : " -> " + LimitText(response)));
                    }
                }
            }
            catch (Exception)
            {
                // a dropped client is routine, not an event
            }
            finally
            {
                lock (_clientsGate) { _clients.Remove(client); }
                try { client.Close(); }
                catch (Exception) { }
                Log.Info("SCPI server — client disconnected");
            }
        }

        /// <summary>R93 (S17a-05): the BOUNDED line read. ReadLine()
        /// would allocate whatever the sender ships (the report's
        /// unbounded-memory catch); this reads one char at a time (SCPI
        /// lines are short, the cadence is human), stops at '\n' (a
        /// trailing '\r' is stripped — the wire is bare-LF, curl sends
        /// CRLF) and reports an over-long line via the out flag: the
        /// CALLER closes the connection.</summary>
        private static string ReadLineBounded(StreamReader reader, int maxChars, out bool overLong)
        {
            overLong = false;
            System.Text.StringBuilder sb = new System.Text.StringBuilder(128);
            while (true)
            {
                int c = reader.Read();
                if (c < 0) return sb.Length == 0 ? null : sb.ToString();
                if (c == '\n')
                {
                    if (sb.Length > 0 && sb[sb.Length - 1] == '\r') sb.Length -= 1;
                    return sb.ToString();
                }
                sb.Append((char)c);
                if (sb.Length > maxChars)
                {
                    overLong = true;
                    return null;
                }
            }
        }

        /// <summary>R93 (S17a-05): the cross-protocol sniff — a method
        /// token + space (GET/POST/HEAD/PUT/DELETE/OPTIONS/PATCH/TRACE),
        /// or Host:/Origin: (a header-only probe). Real SCPI lines never
        /// trip it: no SCPI command starts with an HTTP method.</summary>
        private static readonly string[] HttpMethodPrefixes =
            { "GET ", "POST ", "HEAD ", "PUT ", "DELETE ", "OPTIONS ", "PATCH ", "TRACE " };

        private static bool LooksLikeHttp(string line)
        {
            string upper = line.ToUpperInvariant();
            for (int i = 0; i < HttpMethodPrefixes.Length; i++)
            {
                if (upper.StartsWith(HttpMethodPrefixes[i], StringComparison.Ordinal)) return true;
            }
            return upper.StartsWith("HOST:", StringComparison.Ordinal)
                || upper.StartsWith("ORIGIN:", StringComparison.Ordinal);
        }

        /// <summary>R93 (S17a-05): the log bound — every logged line is
        /// clamped at 256 chars (253 + "...").</summary>
        private static string LimitText(string s)
        {
            if (string.IsNullOrEmpty(s) || s.Length <= LogTextLimit) return s;
            return s.Substring(0, LogTextLimit - 3) + "...";
        }
    }
}
