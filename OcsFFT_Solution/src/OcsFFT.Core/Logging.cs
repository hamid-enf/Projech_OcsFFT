// =====================================================================
// ENF OcsFFT — Core / Logging.cs
// ---------------------------------------------------------------------------
// Minimal rotating file logger. Ported from serial_console/core/logging_setup.py.
// One file per day, a week retained, writes are lock-guarded so worker
// threads can log freely.
// =====================================================================

using System;
using System.Globalization;
using System.IO;
using System.Text;
using System.Threading;

namespace Enf.OcsFFT.Core
{
    public enum LogLevel
    {
        Debug,
        Info,
        Warn,
        Error
    }

    /// <summary>Software log verbosity profile. Firmware (board-side) logging
    /// is NOT affected by this setting.</summary>
    public enum LogVerbosity
    {
        /// <summary>Errors and warnings only — the smallest file. Enough to
        /// see where an error first appeared.</summary>
        Basic = 0,
        /// <summary>Normal operation: Info + Warn + Error (lifecycle,
        /// connections, run start/end, one-shot events). The default.</summary>
        Standard = 1,
        /// <summary>Standard plus Debug-level high-rate diagnostics (the
        /// per-second census, DISPLAY_PROV, SCOPE_TRACE periodic dumps and
        /// other high-frequency witnesses). For bench captures only.</summary>
        Deep = 2
    }

    public static class LogVerbosityExtensions
    {
        /// <summary>Canonical config.json token for a profile.</summary>
        public static string ConfigValue(this LogVerbosity value)
        {
            switch (value)
            {
                case LogVerbosity.Basic: return "basic";
                case LogVerbosity.Deep: return "deep";
                default: return "standard";
            }
        }

        /// <summary>Repair-not-reject: unknown values fall back to the default (Standard).</summary>
        public static LogVerbosity Coerce(string value, LogVerbosity fallback)
        {
            string v = (value ?? string.Empty).Trim().ToLowerInvariant();
            switch (v)
            {
                case "basic": return LogVerbosity.Basic;
                case "standard": return LogVerbosity.Standard;
                case "deep": return LogVerbosity.Deep;
                default: return fallback;
            }
        }
    }

    public static class Log
    {
        private static readonly object Gate = new object();
        private static string _dir;
        private static string _currentFile;
        private static bool _consoleEcho;
        private static int _verbosity = (int)LogVerbosity.Standard;

        /// <summary>Current software verbosity profile. Deep enables Debug
        /// lines; Standard (default) keeps Info/Warn/Error; Basic keeps
        /// Warn/Error only. Firmware logs are unaffected.</summary>
        public static LogVerbosity Verbosity { get { return (LogVerbosity)Volatile.Read(ref _verbosity); } }

        /// <summary>Apply a verbosity profile immediately — no restart required.</summary>
        public static void SetVerbosity(LogVerbosity verbosity)
        {
            int v = (int)verbosity;
            if (v < (int)LogVerbosity.Basic || v > (int)LogVerbosity.Deep)
            {
                v = (int)LogVerbosity.Standard;
            }
            Interlocked.Exchange(ref _verbosity, v);
        }

        private static int _powerLabTraceFull;

        /// <summary>PowerLab full-trace switch (Settings > Logging >
        /// PowerLab trace). Read from simulation worker threads;
        /// backed by a volatile int like the verbosity profile.</summary>
        public static bool PowerLabTraceFull
        { get { return Volatile.Read(ref _powerLabTraceFull) != 0; } }

        /// <summary>Apply the PowerLab trace switch immediately —
        /// called at startup from config and on Settings save.</summary>
        public static void SetPowerLabTraceFull(bool on)
        {
            Interlocked.Exchange(ref _powerLabTraceFull, on ? 1 : 0);
        }

        public static void Init(string logDir, bool consoleEcho = false)
        {
            lock (Gate)
            {
                _dir = logDir;
                _consoleEcho = consoleEcho;
                _currentFile = null;
                if (_dir != null)
                {
                    try { Directory.CreateDirectory(_dir); } catch (Exception) { _dir = null; }
                }
            }
        }

        public static void Debug(string message) { Write(LogLevel.Debug, message, null); }
        public static void Info(string message) { Write(LogLevel.Info, message, null); }
        public static void Warn(string message) { Write(LogLevel.Warn, message, null); }
        public static void Error(string message, Exception ex = null) { Write(LogLevel.Error, message, ex); }

        private static void Write(LogLevel level, string message, Exception ex)
        {
            try
            {
                if (!ShouldWrite(level)) return;
                string line = DateTime.Now.ToString("HH:mm:ss.fff", CultureInfo.InvariantCulture) +
                              " [" + LevelName(level) + "] " + message;
                if (ex != null)
                {
                    line += " | " + ex.GetType().Name + ": " + ex.Message.Replace("\r", " ").Replace("\n", " ");
                }

                lock (Gate)
                {
                    if (_consoleEcho)
                    {
                        Console.WriteLine(line);
                    }
                    if (_dir != null && EnsureFile())
                    {
                        File.AppendAllText(_currentFile, line + Environment.NewLine, Encoding.UTF8);
                    }
                }
            }
            catch (Exception)
            {
                // Logging must never take the application down.
            }
        }

        private static bool ShouldWrite(LogLevel level)
        {
            switch (Verbosity)
            {
                case LogVerbosity.Deep:
                    return true;
                case LogVerbosity.Standard:
                    return level != LogLevel.Debug;
                default: // Basic — errors and warnings only
                    return level == LogLevel.Warn || level == LogLevel.Error;
            }
        }

        private static bool EnsureFile()
        {
            string today = DateTime.Now.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
            string file = Path.Combine(_dir, "ocsfft-" + today + ".log");
            if (string.Equals(_currentFile, file, StringComparison.OrdinalIgnoreCase)) return true;

            _currentFile = file;
            PruneOldLogs();
            return true;
        }

        private static void PruneOldLogs(int keepDays = 7)
        {
            try
            {
                string[] files = Directory.GetFiles(_dir, "ocsfft-*.log");
                var cutoff = DateTime.UtcNow.AddDays(-keepDays);
                foreach (string file in files)
                {
                    string stamp = Path.GetFileNameWithoutExtension(file);
                    if (stamp != null && stamp.Length > 7)
                    {
                        stamp = stamp.Substring("ocsfft-".Length);
                        DateTime parsed;
                        if (DateTime.TryParseExact(stamp, "yyyy-MM-dd", CultureInfo.InvariantCulture,
                            DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal, out parsed))
                        {
                            if (parsed < cutoff)
                            {
                                try { File.Delete(file); } catch (Exception) { }
                            }
                        }
                    }
                }
            }
            catch (Exception)
            {
            }
        }

        private static string LevelName(LogLevel level)
        {
            switch (level)
            {
                case LogLevel.Debug: return "DEBUG";
                case LogLevel.Warn: return "WARN ";
                case LogLevel.Error: return "ERROR";
                default: return "INFO ";
            }
        }
    }
}
