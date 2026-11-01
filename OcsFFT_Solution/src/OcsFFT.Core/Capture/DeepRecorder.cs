// =====================================================================
// ENF OcsFFT — Core / Capture / DeepRecorder.cs
// ---------------------------------------------------------------------------
// Stage 4.7: deep memory — STREAMING capture to disk. Samples are appended
// chunk by chunk with constant memory; the file is the standard .enfcap
// layout ([7-byte magic][4-byte header length][JSON][LE-double payload]),
// so a finalized recording opens with the normal CaptureFile.Load.
//
// How the header can carry a checksum that is only known at the end:
// the constructor reserves a FIXED header slot containing a
// valid placeholder header padded with trailing spaces; Close() rewrites
// that slot in place with the final sample_count and payload checksum
// (same byte length — the payload is never moved). The app's JSON reader
// (JavaScriptSerializer) ignores trailing whitespace after the object.
//
// R27/V2 S6-01 (the honest hole ledger): the slot grew 1024 -> 20480
// bytes to carry the run's HOLE LEDGER + the provenance. Every reader
// derives the payload offset from the 4-byte header LENGTH field (never
// a hardcoded constant), so old readers open the new files and new
// readers open the old 1024-slot files — the growth is compatible both
// ways, and the R21 self-tests' offset arithmetic rides the
// ReservedHeaderBytes symbol, not the literal.
//
// R21/V2 S3-01 + S3-02 (the recorder round):
//   * BLOCK BUFFERING: appends land in one 64 KiB block (8192 samples);
//     a full block is hashed and written with ONE FileStream.Write. The
//     old law wrote 8 bytes per sample — at 3 MS/s that was 3M managed-
//     to-native Write calls per second on the drain thread. The FNV
//     order and the file bytes are IDENTICAL (the block is hashed in
//     order); only the syscall count changed.
//   * CHECKPOINTS: every CheckpointIntervalSeconds (2 s) or
//     CheckpointByteInterval (64 MiB) of payload — whichever comes first
//     — the current block is flushed and the header slot is rewritten
//     with the CURRENT count and hash. A crash (kill -9, power loss, the
//     native SciChart death class) therefore loses at most the tail
//     since the last checkpoint, and CaptureFile.Load recovers the file
//     as a valid capture of the checkpointed samples (the "interrupted"
//     header field names it). The old law wrote the real header ONLY in
//     Close: any crash left sample_count=0 and a zero checksum — the
//     whole recording unreadable. Residual risk, stated honestly: a tear
//     INSIDE the header-slot rewrite itself can still cost the
//     file (same exposure class the old Close had every time); the
//     checkpoint narrows the common case, it is not a journal.
//
// R27/V2 S6-01 (the recorder's honest ledger): Append SEWS holes shut
// by design — the payload is a contiguous sample array. The old file
// said nothing, so a 1000-sample hole read back as a fabricated
// continuous waveform (a phase jump in every later FFT/STFT window).
// THE LAW: the drain notes every REAL hole BEFORE the Append that
// follows it (NoteGap, the output grid's own count — the R26 anchor's
// verdict); the header carries the ledger — gaps: [[index, missing]…]
// in the FILE's own sample grid, gaps_total_missing: the exact sum of
// EVERY hole (the count law: sample_count + gaps_total_missing = the
// stream's own produced count), gaps_truncated when the first
// MaxGapEntries could not hold them all. The provenance rides the
// header too (the GPT-F05 contract CaptureFile.Save already writes):
// what the samples ARE — the acquire mode, the decimator, the average
// depth — so a PeakDetect/HighRes/Average recording is never read as a
// raw waveform again.
//
// Honesty rules:
//   * An interrupted recording loads as the samples of its last
//     checkpoint, checksum-verified and flagged Interrupted — never
//     silently, never invented.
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
        /// <summary>Reserved header slot size (JSON + space padding).
        /// R27/V2 S6-01: 20480 — the base header + the provenance + the
        /// worst-case hole ledger (MaxGapEntries pairs at full long
        /// magnitude, the writer's own indentation arithmetic; the
        /// mirror proves the budget). Readers derive the payload offset
        /// from the length field, so the growth is compatible both
        /// ways.</summary>
        public const int ReservedHeaderBytes = 20480;

        /// <summary>R27/V2 S6-01: the hole ledger's entry cap — the
        /// FIRST this many holes ride the header verbatim; beyond it the
        /// totals stay exact (gaps_total_missing counts EVERY hole) and
        /// gaps_truncated names the cut. The worst case (this many pairs
        /// at full long magnitude) still fits the reserved slot.</summary>
        public const int MaxGapEntries = 256;

        /// <summary>R21/V2 S3-02: samples per buffered block (64 KiB —
        /// under the 85 KB LOH threshold, one FileStream.Write per full
        /// block). The file bytes are IDENTICAL to the per-sample law;
        /// only the syscall count changed.</summary>
        public const int BlockSamples = 8192;

        /// <summary>R21/V2 S3-01: checkpoint cadence — the header slot is
        /// refreshed with the current count + hash at most this many
        /// seconds apart, so a crash loses at most this much tail (the
        /// report's own proposal: every 2 s or 64 MiB, whichever first).
        /// </summary>
        public const double CheckpointIntervalSeconds = 2.0;

        /// <summary>R21/V2 S3-01: the byte-side cadence of the same law —
        /// at 3 MS/s the 64 MiB bound fires every ~9.3 s, so the 2 s
        /// clock governs; at very high rates the byte bound keeps the
        /// at-risk tail bounded in BYTES too.</summary>
        public const long CheckpointByteInterval = 64L << 20;

        private readonly string _path;
        private readonly double _sampleRateHz;
        private readonly DateTime _createdUtc;
        private readonly string _sourceType;
        // R27/V2 S6-01: the run's provenance (what the recorded samples
        // ARE — the acquire mode, the decimator, the average depth; the
        // GPT-F05 contract). Null = the legacy shape (no provenance
        // key, a pre-F05-shaped file — the old 3-argument ctor).
        private readonly Enf.OcsFFT.Core.Signals.AcquisitionProvenance _provenance;
        // R27/V2 S6-01: the honest hole ledger — {index, missing} pairs
        // in the FILE's own sample grid, the exact total (including
        // entries the cap dropped), and the truncation flag.
        private readonly List<long[]> _gaps = new List<long[]>();
        private long _gapMissingAll;
        private bool _gapsTruncated;
        // After a loss count can no longer be represented, keep the prefix
        // but never append a post-gap chunk as if it were continuous.
        private bool _gapLedgerOverflowed;
        private FileStream _stream;
        private bool _closed;

        private long _samplesWritten;
        private ulong _hash = 14695981039346656037UL;   // FNV-1a 64 (same as CaptureFile)
        private const ulong FnvPrime = 1099511628211UL;

        // R21/V2 S3-02: the block buffer — appends land here; a full
        // block is hashed whole and written with ONE call.
        private readonly byte[] _block = new byte[BlockSamples * 8];
        private int _blockFill;                           // BYTES staged in _block
        private readonly long[] _oneSample = new long[1]; // the 8-byte staging cell (no per-sample array)

        // R21/V2 S3-01: the checkpoint cadence state.
        private readonly System.Diagnostics.Stopwatch _checkpointClock =
            new System.Diagnostics.Stopwatch();
        private long _bytesSinceCheckpoint;

        // R282at (part A — agent 1 F-08 / agent 3 F-07): one leaf gate
        // over Append/Close/Cancel and the counters. The corruption
        // window it closes: an Append landing after the header's count
        // and checksum were computed but before _closed flips — a file
        // whose header no longer matches its payload, rejected by
        // CaptureFile.Load on reopen.
        private readonly object _gate = new object();

        /// <summary>Samples appended so far.</summary>
        public long SamplesWritten { get { lock (_gate) { return _samplesWritten; } } }

        /// <summary>Payload bytes committed to the recording (8 per
        /// sample; a tail of at most one block may still be staged in
        /// memory until the next flush/checkpoint).</summary>
        public long BytesWritten { get { lock (_gate) { return _samplesWritten * 8; } } }

        /// <summary>Target file path.</summary>
        public string Path { get { return _path; } }

        /// <summary>R30/V2 S7-03: the file's OWN rate — the arm-time law
        /// the roll verdict reads (the recorder is a single-rate law; the
        /// property names exactly what the header carries, set once at
        /// construction and never moved).</summary>
        public double SampleRateHz { get { return _sampleRateHz; } }

        public DeepRecorder(string path, double sampleRateHz, string sourceType)
            : this(path, sampleRateHz, sourceType, null)
        {
        }

        /// <summary>R27/V2 S6-01: the real ctor — the recording carries
        /// its provenance (the arm-time snapshot: what the recorded
        /// stream IS, the same builder the tap header rides; a mid-run
        /// change is S7-03's own finding, not silently folded here).</summary>
        public DeepRecorder(string path, double sampleRateHz, string sourceType,
            Enf.OcsFFT.Core.Signals.AcquisitionProvenance provenance)
        {
            if (string.IsNullOrEmpty(path)) throw new ArgumentNullException("path");
            NumericGuard.PositiveFinite(sampleRateHz, "sampleRateHz");
            _path = path;
            _sampleRateHz = sampleRateHz;
            _sourceType = sourceType ?? "";
            _provenance = provenance;
            _createdUtc = DateTime.UtcNow;

            // R21/V2 S3-01: FileShare.Read — the growing file's flushed
            // prefix stays readable while the recording runs (the
            // recovery readout, and a user copying the file mid-run).
            // Nobody else may WRITE it; that stays exclusive.
            _stream = new FileStream(path, FileMode.Create, FileAccess.Write, FileShare.Read, 1 << 16);
            try
            {
                WritePlaceholderHeader();
                _checkpointClock.Start();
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
        /// Samples land in the 64 KiB block buffer; a full block is
        /// hashed and written with one call (R21/V2 S3-02).
        /// </summary>
        public void Append(double[] samples)
        {
            lock (_gate)
            {
                if (_closed || _stream == null) throw new ObjectDisposedException("DeepRecorder");
                if (_gapLedgerOverflowed) throw new InvalidOperationException("The gap total overflowed; this recording can only be finalized as an interrupted prefix.");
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

                if (BitConverter.IsLittleEndian)
                {
                    // Preserve every original IEEE-754 bit, including NaN
                    // payloads and signed zero, but copy at most one whole
                    // block per call rather than one sample per call. The
                    // input offset and block fill are always byte-aligned.
                    int offset = 0;
                    while (offset < samples.Length)
                    {
                        int take = Math.Min(samples.Length - offset, (_block.Length - _blockFill) / 8);
                        Buffer.BlockCopy(samples, offset * 8, _block, _blockFill, take * 8);
                        _blockFill += take * 8;
                        offset += take;
                        if (_blockFill == _block.Length) FlushBlock();
                    }
                }
                else
                {
                    // Keep the previous host-endian behavior on untested
                    // big-endian runtimes rather than silently changing the
                    // on-disk byte convention there.
                    for (int i = 0; i < samples.Length; i++)
                    {
                        _oneSample[0] = BitConverter.DoubleToInt64Bits(samples[i]);
                        Buffer.BlockCopy(_oneSample, 0, _block, _blockFill, 8);
                        _blockFill += 8;
                        if (_blockFill == _block.Length) FlushBlock();
                    }
                }
                _samplesWritten += samples.Length;
                MaybeCheckpoint();
            }
        }

        /// <summary>
        /// R27/V2 S6-01 — note a REAL hole in the stream, BEFORE the
        /// Append of the chunk that follows it. The payload stays a
        /// contiguous array (the format's law); the hole rides the
        /// HEADER's ledger: gaps[[index, missing]…] with index = the
        /// position where the hole sits in the FILE's own sample grid,
        /// and the exact total. The count law: sample_count +
        /// gaps_total_missing = the stream's own produced count.
        /// missing &lt;= 0 is the hub's own honest no-op; a note before
        /// ANY sample was appended is ignored — that hole predates the
        /// recording, the file never saw those samples. Beyond
        /// MaxGapEntries the ledger keeps the FIRST entries (the
        /// earliest holes stay exact) and the totals carry the whole
        /// truth with gaps_truncated naming the cut. If the total cannot
        /// fit Int64, future appends are refused and Close marks the
        /// existing prefix interrupted; the unrepresentable gap is not
        /// fabricated into that prefix.
        /// </summary>
        public void NoteGap(long missing)
        {
            lock (_gate)
            {
                if (_closed || _stream == null) throw new ObjectDisposedException("DeepRecorder");
                if (_gapLedgerOverflowed) throw new InvalidOperationException("The gap total overflowed; this recording can only be finalized as an interrupted prefix.");
                if (missing <= 0) return;   // the honest no-op (the tap hub's own law)
                if (_samplesWritten == 0) return;   // the hole predates the recording
                if (missing > long.MaxValue - _gapMissingAll)
                {
                    _gapLedgerOverflowed = true;
                    throw new InvalidOperationException("The gap total exceeds Int64; stop recording and keep the interrupted prefix.");
                }
                _gapMissingAll += missing;
                if (_gaps.Count < MaxGapEntries)
                {
                    _gaps.Add(new long[] { _samplesWritten, missing });
                }
                else
                {
                    _gapsTruncated = true;
                }
            }
        }

        /// <summary>
        /// R21/V2 S3-01 — the crash-consistency boundary (also the test
        /// hook): flush the staged block, push the bytes to disk, and
        /// rewrite the header slot with the CURRENT sample count and
        /// checksum. After this call the on-disk file is, all by itself,
        /// a valid .enfcap of everything appended so far (flagged
        /// interrupted — normal Close clears the flag; a gap-total
        /// overflow leaves it interrupted). A crash from here to the next
        /// checkpoint loses at most the tail.
        /// </summary>
        public void FlushCheckpoint()
        {
            lock (_gate)
            {
                if (_closed || _stream == null) return;
                // ORDER IS THE LAW: the block first (so the payload on
                // disk covers the count the header is about to claim),
                // then the header — a checkpoint that wrote the header
                // first would claim bytes not yet on disk (a torn-write
                // rejection on recovery).
                FlushBlock();
                _stream.Flush();
                WriteHeaderSlot(_samplesWritten,
                    _hash.ToString("X16", CultureInfo.InvariantCulture), "true");
                _stream.Flush();
                _stream.Seek(0, SeekOrigin.End);   // the next payload append lands at the tail
                _checkpointClock.Reset();
                _checkpointClock.Start();
                _bytesSinceCheckpoint = 0;
            }
        }

        /// <summary>
        /// Finalize: rewrite the reserved header slot with the real sample
        /// count and payload checksum, flush to disk, close. Normal closure
        /// clears interruption; an overflowed gap total retains only the
        /// prior prefix and keeps it explicitly interrupted.
        /// </summary>
        public void Close()
        {
            lock (_gate)
            {
                if (_closed) return;
                try
                {
                    FlushBlock();
                    WriteHeaderSlot(_samplesWritten,
                        _hash.ToString("X16", CultureInfo.InvariantCulture), _gapLedgerOverflowed ? "true" : "false");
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
        // the block + checkpoint machinery (caller holds _gate)
        // ------------------------------------------------------------------

        /// <summary>Hash the staged block span in order and write it with
        /// ONE call. The FNV sequence is byte-identical to the old
        /// per-sample law (the bytes are the same bytes, in the same
        /// order) — only the syscall count changed.</summary>
        private void FlushBlock()
        {
            if (_blockFill == 0) return;
            for (int i = 0; i < _blockFill; i++)
            {
                _hash ^= _block[i];
                _hash *= FnvPrime;
            }
            _stream.Write(_block, 0, _blockFill);
            _bytesSinceCheckpoint += _blockFill;
            _blockFill = 0;
        }

        /// <summary>The cadence gate: 2 s of wall time or 64 MiB of
        /// payload since the last checkpoint, whichever fires first.</summary>
        private void MaybeCheckpoint()
        {
            if (_checkpointClock.Elapsed.TotalSeconds >= CheckpointIntervalSeconds
                || _bytesSinceCheckpoint >= CheckpointByteInterval)
            {
                FlushCheckpoint();
            }
        }

        // ------------------------------------------------------------------
        // header slot
        // ------------------------------------------------------------------
        private void WritePlaceholderHeader()
        {
            // A syntactically valid header claiming ZERO samples with the
            // TRUE hash of an empty payload (the FNV offset basis — _hash
            // before any byte is flushed). A crash before the first
            // checkpoint then recovers as an honest interrupted recording
            // of zero samples (the R21 reader law), never as "corrupt".
            byte[] placeholder = BuildHeader(0,
                _hash.ToString("X16", CultureInfo.InvariantCulture), "true");
            _stream.Seek(0, SeekOrigin.Begin);
            _stream.Write(System.Text.Encoding.ASCII.GetBytes(CaptureFile.Magic), 0, CaptureFile.Magic.Length);
            byte[] lengthBytes = BitConverter.GetBytes(placeholder.Length);
            _stream.Write(lengthBytes, 0, 4);
            _stream.Write(placeholder, 0, placeholder.Length);
        }

        /// <summary>Rewrite the reserved slot in place (magic + length +
        /// padded JSON — a fixed ReservedHeaderBytes region; the payload
        /// is never moved).</summary>
        private void WriteHeaderSlot(long sampleCount, string checksum, string interrupted)
        {
            byte[] header = BuildHeader(sampleCount, checksum, interrupted);
            _stream.Seek(0, SeekOrigin.Begin);
            _stream.Write(System.Text.Encoding.ASCII.GetBytes(CaptureFile.Magic), 0, CaptureFile.Magic.Length);
            byte[] lengthBytes = BitConverter.GetBytes(header.Length);
            _stream.Write(lengthBytes, 0, 4);
            _stream.Write(header, 0, header.Length);
        }

        /// <summary>R27/V2 S6-01: the honest source_params — the audit's
        /// own keys. acquire_mode names what the samples are (the
        /// provenance's own acquire mode, the simple key every reader
        /// can parse without the F-05 contract); gaps/gaps_total_missing/
        /// gaps_truncated carry the hole ledger (only when a hole was
        /// ever noted — a clean run's header keeps the old shape).</summary>
        private Dictionary<string, object> BuildSourceParams()
        {
            var sp = new Dictionary<string, object>();
            if (_provenance != null)
            {
                sp["acquire_mode"] = (int)_provenance.AcquireMode;
            }
            if (_gaps.Count > 0)
            {
                var entries = new List<object>(_gaps.Count);
                foreach (long[] g in _gaps) entries.Add(g);
                sp["gaps"] = entries;
                sp["gaps_total_missing"] = _gapMissingAll;
                if (_gapsTruncated) sp["gaps_truncated"] = "true";
            }
            return sp;
        }

        private byte[] BuildHeader(long sampleCount, string checksum, string interrupted)
        {
            var header = new Dictionary<string, object>
            {
                { "schema_version", CaptureFile.SchemaVersion },
                { "sample_rate", _sampleRateHz },
                { "sample_count", sampleCount },
                { "created_utc", _createdUtc.ToString("o") },
                { "source_type", _sourceType },
                { "source_params", BuildSourceParams() },
                { "checksum_fn", "fnv1a64" },
                { "payload_checksum", checksum },
                // R21/V2 S3-01: "true" while the recording is running (the
                // checkpoint headers), "false" only from Close — a string,
                // the format's JSON-safe convention; old readers ignore
                // the unknown key, old files read back as "false".
                { "interrupted", interrupted }
            };
            // GPT-F05's own convention (CaptureFile.Save): the provenance
            // key rides only when there is one — a legacy 3-arg recorder
            // writes the pre-F05 shape, and old readers ignore the key.
            if (_provenance != null)
            {
                header["provenance"] = _provenance.ToDict();
            }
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
