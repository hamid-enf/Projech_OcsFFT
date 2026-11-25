// =====================================================================
// ENF OcsFFT — Core / Signals / DiskLogger.cs
// ---------------------------------------------------------------------
// R192 (batch 2 of the scan harvest, gap A5): THE DISK LOGGER —
// long-duration value logging to CSV on disk. The scan's finding:
// PicoScope ships "measurement logging to file"; TiePie a 24/7 data
// logger. This engine is the durable half: one row per Log call, a
// UTC ISO-8601 timestamp (ALWAYS "Z" — the R190 zone-declaration
// lesson: a row that declares its zone lands the same instant on
// every machine) plus the caller's values.
//
// DESIGN HONESTY:
//   * every row is FLUSHED before Log returns — a dropped row is
//     worse than a slow disk (long-duration logging is exactly the
//     case where an unflushed tail dies with the process);
//   * auto-rotation: when the current file exceeds maxFileMb it
//     closes and the next opens as <name>.NNN<ext> ("log.csv" ->
//     "log.001.csv") with a fresh header — hours of logging never
//     produce one unopenable giant;
//   * single-threaded by contract (the UI timer that drives it owns
//     it — documented, no locks pretending otherwise);
//   * the file is UTF-8 WITH BOM (the house CSV convention: Excel
//     opens it clean).
//
// Refusals (ArgumentException, the messages exact — the twin of
// mirror_r192.py's logger half):
//   "The log path must not be blank."
//   "The log needs at least one column."
//   "The column name 'X' must not be blank."
//   "The maximum file size must be positive."
//   "The logger is already started - stop it first."
//   "The logger is not started."
//   "The row needs N value(s), got M."
// =====================================================================

using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;

namespace Enf.OcsFFT.Core.Signals
{
    /// <summary>The long-duration CSV logger: start, log rows with UTC
    /// timestamps, auto-rotate at a size cap, stop.</summary>
    public sealed class DiskLogger
    {
        private string[] _columns;
        private string _path;
        private long _maxBytes;
        private int _index;
        private FileStream _stream;
        private StreamWriter _writer;

        /// <summary>True between Start and Stop.</summary>
        public bool IsStarted { get; private set; }
        /// <summary>How many rows have been written (all files).</summary>
        public long RowsWritten { get; private set; }
        /// <summary>How many files have been opened (rotation
        /// included).</summary>
        public int FilesWritten { get; private set; }
        /// <summary>The bytes written to the CURRENT file.</summary>
        public long BytesWritten { get; private set; }
        /// <summary>The current file's full path (the rotation suffix
        /// included).</summary>
        public string CurrentPath { get; private set; }

        /// <summary>Open the log at <paramref name="path"/> with the
        /// given columns and a per-file size cap. Throws
        /// ArgumentException with the contract message on any
        /// refusal.</summary>
        public void Start(string path, IList<string> columns, double maxFileMb)
        {
            if (IsStarted)
            {
                throw new ArgumentException(
                    "The logger is already started - stop it first.");
            }
            if (string.IsNullOrWhiteSpace(path))
            {
                throw new ArgumentException(
                    "The log path must not be blank.");
            }
            if (columns == null || columns.Count == 0)
            {
                throw new ArgumentException(
                    "The log needs at least one column.");
            }
            foreach (string column in columns)
            {
                if (string.IsNullOrWhiteSpace(column))
                {
                    throw new ArgumentException(
                        "The column name 'X' must not be blank.");
                }
            }
            if (!(maxFileMb > 0))
            {
                throw new ArgumentException(
                    "The maximum file size must be positive.");
            }
            _columns = new string[columns.Count];
            for (int i = 0; i < columns.Count; i++)
            {
                _columns[i] = columns[i];
            }
            _path = path;
            _maxBytes = (long)Math.Ceiling(maxFileMb * 1024.0 * 1024.0);
            _index = 0;
            RowsWritten = 0;
            FilesWritten = 0;
            BytesWritten = 0;
            IsStarted = true;
            OpenFile();
        }

        /// <summary>Write one row: the UTC timestamp plus the values,
        /// one per column — flushed before returning. Rotates to the
        /// next file when the cap is exceeded.</summary>
        public void Log(IList<string> values)
        {
            if (!IsStarted)
            {
                throw new ArgumentException("The logger is not started.");
            }
            if (values == null || values.Count != _columns.Length)
            {
                throw new ArgumentException("The row needs "
                    + _columns.Length.ToString(CultureInfo.InvariantCulture)
                    + " value(s), got "
                    + (values == null ? 0 : values.Count).ToString(
                        CultureInfo.InvariantCulture) + ".");
            }
            string stamp = DateTime.UtcNow.ToString(
                "yyyy-MM-dd'T'HH:mm:ss.fffffff'Z'", CultureInfo.InvariantCulture);
            var builder = new StringBuilder();
            builder.Append(stamp);
            for (int i = 0; i < values.Count; i++)
            {
                builder.Append(',');
                builder.Append(values[i]);
            }
            builder.Append('\n');
            _writer.Write(builder.ToString());
            _writer.Flush();       // a dropped row is worse than a slow disk
            RowsWritten++;
            BytesWritten = _stream.Position;
            if (BytesWritten > _maxBytes)
            {
                _writer.Dispose();
                _index++;
                OpenFile();
            }
        }

        /// <summary>Flush and close the current file.</summary>
        public void Stop()
        {
            if (!IsStarted)
            {
                throw new ArgumentException("The logger is not started.");
            }
            _writer.Dispose();
            IsStarted = false;
        }

        private void OpenFile()
        {
            string path = _path;
            if (_index > 0)
            {
                string root = Path.GetFileNameWithoutExtension(_path);
                string ext = Path.GetExtension(_path);
                path = Path.Combine(Path.GetDirectoryName(_path),
                    root + "." + _index.ToString("000",
                        CultureInfo.InvariantCulture) + ext);
            }
            CurrentPath = path;
            _stream = new FileStream(path, FileMode.Create,
                FileAccess.Write, FileShare.Read);
            _writer = new StreamWriter(_stream, new UTF8Encoding(true));
            var header = new StringBuilder();
            header.Append("timestamp_utc");
            for (int i = 0; i < _columns.Length; i++)
            {
                header.Append(',');
                header.Append(_columns[i]);
            }
            header.Append('\n');
            _writer.Write(header.ToString());
            _writer.Flush();
            FilesWritten++;
            BytesWritten = _stream.Position;
        }
    }
}
