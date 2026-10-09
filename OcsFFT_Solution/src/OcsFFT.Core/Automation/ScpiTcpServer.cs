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
//     closed, threads joined with a timeout.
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

        /// <summary>R282at-B25c (HIS CONSOLE CAUGHT IT — the *IDN? response
        /// arrived as ï»¿ENF,...): Encoding.UTF8 carries a BOM PREAMBLE and
        /// StreamWriter writes it before the first line — three garbage
        /// bytes on the wire that pollute the first response a real client
        /// (PyVISA, MATLAB) ever reads. The wire is bare UTF-8, no
        /// preamble.</summary>
        private static readonly System.Text.Encoding WireEncoding =
            new System.Text.UTF8Encoding(false);

        private readonly Func<string, string> _execute;
        private TcpListener _listener;
        private Thread _acceptThread;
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
        public ScpiTcpServer(Func<string, string> execute)
        {
            if (execute == null) throw new ArgumentNullException("execute");
            _execute = execute;
        }

        /// <summary>Bind loopback and start serving. Port 0 asks the OS
        /// for a free port (tests). Returns false (and logs the reason)
        /// when the port is taken — the caller owns the user-facing
        /// verdict.</summary>
        public bool Start(int port)
        {
            if (_running) return true;
            try
            {
                _listener = new TcpListener(IPAddress.Loopback, port);
                _listener.Start();
            }
            catch (Exception ex)
            {
                Log.Error("SCPI server — port " + port.ToString() + " refused: " + ex.Message);
                _listener = null;
                return false;
            }
            Port = ((IPEndPoint)_listener.LocalEndpoint).Port;
            _running = true;
            _acceptThread = new Thread(AcceptLoop);
            _acceptThread.IsBackground = true;
            _acceptThread.Name = "scpi-tcp-accept";
            _acceptThread.Start();
            Log.Info("SCPI server — LISTENING on 127.0.0.1:" + Port.ToString()
                + " (IEEE 488.2 line protocol; queries answer one line)");
            return true;
        }

        /// <summary>Stop serving and disconnect every client. Idempotent;
        /// safe from any thread.</summary>
        public void Stop()
        {
            if (!_running) return;
            _running = false;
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
            if (_acceptThread != null && _acceptThread.IsAlive)
            {
                _acceptThread.Join(500);
                _acceptThread = null;
            }
            Log.Info("SCPI server — stopped");
        }

        public void Dispose()
        {
            Stop();
        }

        private void AcceptLoop()
        {
            while (_running)
            {
                TcpClient client;
                try
                {
                    client = _listener.AcceptTcpClient();
                }
                catch (Exception)
                {
                    break;   // Stop() closes the listener — the intended exit
                }
                client.NoDelay = true;
                lock (_clientsGate) { _clients.Add(client); }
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
                    string line;
                    while (_running && (line = reader.ReadLine()) != null)
                    {
                        line = line.Trim();
                        if (line.Length == 0) continue;   // a blank line is a no-op
                        string response;
                        try
                        {
                            response = _execute(line);
                        }
                        catch (Exception ex)
                        {
                            // the owner thread died mid-marshall (shutdown) —
                            // answer the standard's honest device error
                            Log.Error("SCPI server — execute threw on '" + line + "': " + ex.Message);
                            response = "-110,\"Execution interrupted\"";
                        }
                        if (!string.IsNullOrEmpty(response))
                        {
                            writer.WriteLine(response);
                        }
                        Log.Info("SCPI: " + line
                            + (string.IsNullOrEmpty(response) ? "" : " -> " + response));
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
    }
}
