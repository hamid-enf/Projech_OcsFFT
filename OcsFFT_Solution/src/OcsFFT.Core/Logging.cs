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

namespace Enf.OcsFFT.Core
{
    public enum LogLevel
    {
        Debug,
        Info,
        Warn,
        Error
    }

    public static class Log
    {
        private static readonly object Gate = new object();
        private static string _dir;
        private static string _currentFile;
        private static bool _consoleEcho;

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
