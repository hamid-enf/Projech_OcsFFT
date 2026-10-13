// =====================================================================
// ENF OcsFFT — Core / Capture / DeepRecorder.cs
// ---------------------------------------------------------------------------
// Stage 4.7: deep memory — STREAMING capture to disk. Samples are appended
// chunk by chunk with constant memory; the file is the standard .enfcap
// layout ([7-byte magic][4-byte header length][JSON][LE-double payload]),
// so a finalized recording opens with the normal CaptureFile.Load.
//
// How the header can carry a checksum that is only known at the end:
// the constructor reserves a FIXED 1024-byte header slot containing a
// valid placeholder header padded with trailing spaces; Close() rewrites
// that slot in place with the final sample_count and payload checksum
// (same byte length — the payload is never moved). The app's JSON reader
// (JavaScriptSerializer) ignores trailing whitespace after the object.
//
// Honesty rules:
//   * An interrupted recording (crash before Close) fails Load with a
//     checksum mismatch — a damaged file is never silently accepted.
//   * Cancel() deletes the partial file.
//   * Append after Close throws ObjectDisposedException.
// =====================================================================

using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;

namespace Enf.OcsFFT.Core.Capture
{
    /// <summary>
    /// Incremental .enfcap writer: constant-memory streaming capture to
    /// disk. Finalized files are bit-compatible with CaptureFile.Load.
    /// </summary>
    public sealed class DeepRecorder : IDisposable
    {
        /// <summary>Reserved header slot size (JSON + space padding).</summary>
        public const int ReservedHeaderBytes = 1024;

        private readonly string _path;
        private readonly double _sampleRateHz;
        private readonly DateTime _createdUtc;
        private readonly string _sourceType;
        private FileStream _stream;
        private bool _closed;

        private long _samplesWritten;
        private ulong _hash = 14695981039346656037UL;   // FNV-1a 64 (same as CaptureFile)
        private const ulong FnvPrime = 1099511628211UL;
        private readonly byte[] _sampleBytes = new byte[8];

        // R282at (part A — agent 1 F-08 / agent 3 F-07): one leaf gate
        // over Append/Close/Cancel and the counters. The corruption
        // window it closes: an Append landing after the header's count
        // and checksum were computed but before _closed flips — a file
        // whose header no longer matches its payload, rejected by
        // CaptureFile.Load on reopen.
        private readonly object _gate = new object();

        /// <summary>Samples appended so far.</summary>
        public long SamplesWritten { get { lock (_gate) { return _samplesWritten; } } }

        /// <summary>Payload bytes written so far (8 per sample).</summary>
        public long BytesWritten { get { lock (_gate) { return _samplesWritten * 8; } } }

        /// <summary>Target file path.</summary>
        public string Path { get { return _path; } }

        public DeepRecorder(string path, double sampleRateHz, string sourceType)
        {
            if (string.IsNullOrEmpty(path)) throw new ArgumentNullException("path");
            NumericGuard.PositiveFinite(sampleRateHz, "sampleRateHz");
            _path = path;
            _sampleRateHz = sampleRateHz;
            _sourceType = sourceType ?? "";
            _createdUtc = DateTime.UtcNow;

            _stream = new FileStream(path, FileMode.Create, FileAccess.Write, FileShare.None, 1 << 16);
            try
            {
                WritePlaceholderHeader();
            }
            catch (Exception)
            {
                _stream.Dispose();
                _stream = null;
                throw;
            }
        }

        /// <summary>
        /// Append samples (little-endian doubles) and update the running
        /// checksum. An empty array is a no-op; null is rejected.
        /// </summary>
        public void Append(double[] samples)
        {
            lock (_gate)
            {
            if (_closed || _stream == null) throw new ObjectDisposedException("DeepRecorder");
            if (samples == null) throw new ArgumentNullException("samples");
            if (samples.Length == 0) return;
            if (_samplesWritten + samples.Length > CaptureFile.MaxSamples)
            {
                // Same ceiling as the format itself: a file beyond it could
                // never be reopened. Surface it loudly, mid-recording.
                throw new InvalidOperationException(
                    "Recording reached the .enfcap ceiling of " + CaptureFile.MaxSamples + " samples ("
                    + (CaptureFile.MaxSamples / 1000000) + " M). Stop and start a new file.");
            }

            for (int i = 0; i < samples.Length; i++)
            {
                long bits = BitConverter.DoubleToInt64Bits(samples[i]);
                for (int b = 0; b < 8; b++)
                {
                    byte value = (byte)(bits >> (8 * b));
                    _sampleBytes[b] = value;
                    _hash ^= value;
                    _hash *= FnvPrime;
                }
                _stream.Write(_sampleBytes, 0, 8);
            }
            _samplesWritten += samples.Length;
            }
        }

        /// <summary>
        /// Finalize: rewrite the reserved header slot with the real sample
        /// count and payload checksum, flush to disk, close. The file is
        /// now a valid .enfcap.
        /// </summary>
        public void Close()
        {
            lock (_gate)
            {
            if (_closed) return;
            try
            {
                byte[] header = BuildHeader(_samplesWritten, _hash.ToString("X16", CultureInfo.InvariantCulture));
                _stream.Seek(0, SeekOrigin.Begin);
                _stream.Write(System.Text.Encoding.ASCII.GetBytes(CaptureFile.Magic), 0, CaptureFile.Magic.Length);
                byte[] lengthBytes = BitConverter.GetBytes(header.Length);
                _stream.Write(lengthBytes, 0, 4);
                _stream.Write(header, 0, header.Length);
                _stream.Flush();
            }
            finally
            {
                _closed = true;
                _stream.Dispose();
                _stream = null;
            }
            }
        }

        /// <summary>Delete the partial recording (no file is left behind).</summary>
        public void Cancel()
        {
            // R19/V2 S3-05: the flag and the stream flip UNDER the same
            // gate Append holds — the old unlocked writes could interleave
            // between Append's _closed check and its Write (an
            // ObjectDisposedException on the drain thread, the class's own
            // fault). The delete stays outside the gate (nothing else
            // locks files).
            lock (_gate)
            {
                if (!_closed && _stream != null)
                {
                    _closed = true;
                    _stream.Dispose();
                    _stream = null;
                }
            }
            try { File.Delete(_path); }
            catch (IOException) { }   // best effort — surface nothing on cleanup
        }

        public void Dispose()
        {
            if (!_closed) Close();   // keep the data — finalizing is the safe default
        }

        // ------------------------------------------------------------------
        // header slot
        // ------------------------------------------------------------------
        private void WritePlaceholderHeader()
        {
            // A syntactically valid header with placeholder count/checksum;
            // only ever parsed after Close() replaces it.
            byte[] placeholder = BuildHeader(0, "0000000000000000");
            _stream.Write(System.Text.Encoding.ASCII.GetBytes(CaptureFile.Magic), 0, CaptureFile.Magic.Length);
            byte[] lengthBytes = BitConverter.GetBytes(placeholder.Length);
            _stream.Write(lengthBytes, 0, 4);
            _stream.Write(placeholder, 0, placeholder.Length);
        }

        private byte[] BuildHeader(long sampleCount, string checksum)
        {
            var header = new Dictionary<string, object>
            {
                { "schema_version", CaptureFile.SchemaVersion },
                { "sample_rate", _sampleRateHz },
                { "sample_count", sampleCount },
                { "created_utc", _createdUtc.ToString("o") },
                { "source_type", _sourceType },
                { "source_params", new Dictionary<string, object>() },
                { "checksum_fn", "fnv1a64" },
                { "payload_checksum", checksum }
            };
            byte[] json = new System.Text.UTF8Encoding(false).GetBytes(Json.Write(header));
            if (json.Length > ReservedHeaderBytes)
            {
                throw new InvalidOperationException(
                    "Header does not fit the reserved slot (" + json.Length + " > " + ReservedHeaderBytes + " bytes).");
            }
            var padded = new byte[ReservedHeaderBytes];
            Array.Copy(json, padded, json.Length);
            for (int i = json.Length; i < ReservedHeaderBytes; i++) padded[i] = (byte)' ';
            return padded;
        }
    }
}
