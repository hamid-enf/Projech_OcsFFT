// =====================================================================
// ENF OcsFFT — Core / Diagnostics / CrashWatch.cs
// ---------------------------------------------------------------------------
// R153 (his report: «دکمه سینگل بعضی اوقات برنامه رو می‌بنده — همیشه
// نیست»): an intermittent crash must leave EVIDENCE. The app already
// logs its fatal handlers, but a crash that never reaches them (a
// first-chance exception swallowed by a framework, a background
// fault that kills the process before the dialog) leaves nothing.
//
// CrashWatch keeps a small, always-on FIRST-CHANCE ring: the last 200
// exceptions that crossed any thread, with their type, message and
// the top frames. It costs one try/catch per exception event (no I/O
// on the hot path beyond a lock and a string build, throttled).
//
// When a fatal handler runs (Dispatcher or domain unhandled), or the
// user presses "Save crash report" in the log folder sense, the ring
// is written to <logs>\crash-<stamp>.txt beside the stack of the
// exception that ended the run — the file to send, not the whole log.
//
// HONEST LIMIT (stated in the file itself): a NATIVE death (an access
// violation inside a chart/DirectX driver, a stack overflow) never
// runs managed code after the fault. For those the app cannot write
// anything; scripts\Enable-CrashDumps.ps1 turns on Windows' own local
// dumps so the next one leaves a .dmp in %LOCALAPPDATA%\CrashDumps.
// =====================================================================

using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;

namespace Enf.OcsFFT.Core.Diagnostics
{
    public static class CrashWatch
    {
        private const int RingSize = 200;
        private static readonly object Gate = new object();
        private static readonly Queue<string> Ring = new Queue<string>(RingSize);
        private static Exception _lastForeign;
        private static string _lastSig;
        private static long _lastWriteTicks;
        private static string _dir;
        private static bool _installed;

        /// <summary>Start recording. logDir = where crash-*.txt lands.</summary>
        public static void Install(string logDir)
        {
            lock (Gate)
            {
                if (_installed) return;
                _installed = true;
                _dir = logDir;
            }
            AppDomain.CurrentDomain.FirstChanceException += OnFirstChance;
        }

        private static void OnFirstChance(object sender, System.Runtime.ExceptionServices.FirstChanceExceptionEventArgs e)
        {
            try
            {
                Exception ex = e.Exception;
                if (ex == null) return;
                string sig = ex.GetType().FullName + "|" + ex.Message;
                string entry = DateTime.Now.ToString("HH:mm:ss.fff", CultureInfo.InvariantCulture)
                    + " " + ex.GetType().Name + ": " + ex.Message
                    + "\n    " + TopFrames(ex);
                lock (Gate)
                {
                    _lastForeign = ex;
                    if (Ring.Count >= RingSize) Ring.Dequeue();
                    Ring.Enqueue(entry);
                    // the log echo: once per distinct signature per 2 s —
                    // a per-tick storm must not turn into an I/O storm.
                    long now = DateTime.UtcNow.Ticks;
                    if (sig != _lastSig || now - _lastWriteTicks > 2 * TimeSpan.TicksPerSecond)
                    {
                        _lastSig = sig;
                        _lastWriteTicks = now;
                        try { Log.Debug("first-chance: " + ex.GetType().Name + ": " + ex.Message + " · " + TopFrames(ex)); }
                        catch (Exception) { }
                    }
                }
            }
            catch (Exception)
            {
                // the watcher must never throw inside the watcher
            }
        }

        private static string TopFrames(Exception ex)
        {
            string trace = ex.StackTrace ?? "";
            string[] lines = trace.Split('\n');
            var sb = new StringBuilder();
            int taken = 0;
            for (int i = 0; i < lines.Length && taken < 4; i++)
            {
                string line = lines[i].Trim();
                if (line.Length == 0) continue;
                if (sb.Length > 0) sb.Append(" <- ");
                sb.Append(line);
                taken++;
            }
            return sb.ToString();
        }

        /// <summary>Write crash-&lt;stamp&gt;.txt: the fatal exception plus
        /// the ring that led to it. Returns the path (null when the
        /// log directory is unknown).</summary>
        public static string WriteReport(Exception fatal, string where)
        {
            string dir;
            string[] ring;
            lock (Gate)
            {
                dir = _dir;
                ring = Ring.ToArray();
            }
            if (string.IsNullOrEmpty(dir)) return null;
            try
            {
                Directory.CreateDirectory(dir);
                string path = Path.Combine(dir, "crash-"
                    + DateTime.Now.ToString("yyyyMMdd-HHmmss", CultureInfo.InvariantCulture) + ".txt");
                var sb = new StringBuilder();
                sb.AppendLine("ENF OcsFFT — crash report");
                sb.AppendLine("when    : " + DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture));
                sb.AppendLine("where   : " + (where ?? "?"));
                sb.AppendLine("version : " + typeof(CrashWatch).Assembly.GetName().Version);
                sb.AppendLine();
                sb.AppendLine("FATAL");
                if (fatal != null)
                {
                    sb.AppendLine(fatal.GetType().FullName + ": " + fatal.Message);
                    sb.AppendLine(fatal.StackTrace ?? "(no stack)");
                    Exception inner = fatal.InnerException;
                    int depth = 0;
                    while (inner != null && depth++ < 5)
                    {
                        sb.AppendLine(" --- inner: " + inner.GetType().FullName + ": " + inner.Message);
                        sb.AppendLine(inner.StackTrace ?? "");
                        inner = inner.InnerException;
                    }
                }
                else
                {
                    sb.AppendLine("(no managed exception — this was written for a native fault path)");
                }
                sb.AppendLine();
                sb.AppendLine("LAST " + ring.Length + " FIRST-CHANCE EXCEPTIONS (oldest first)");
                foreach (string line in ring) sb.AppendLine(line);
                sb.AppendLine();
                sb.AppendLine("NOTE: a NATIVE crash (access violation / stack overflow) writes no managed");
                sb.AppendLine("report. Run scripts\\Enable-CrashDumps.ps1 once (elevated) — Windows then");
                sb.AppendLine("leaves the next one in %LOCALAPPDATA%\\CrashDumps\\.");
                File.WriteAllText(path, sb.ToString(), Encoding.UTF8);
                try { Log.Warn("crash report written: " + path); } catch (Exception) { }
                return path;
            }
            catch (Exception)
            {
                return null;
            }
        }
    }
}
