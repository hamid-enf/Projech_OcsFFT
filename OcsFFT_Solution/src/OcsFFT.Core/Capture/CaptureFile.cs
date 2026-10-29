// =====================================================================
// ENF OcsFFT — Core / Capture / CaptureFile.cs
// ---------------------------------------------------------------------------
// The .enfcap capture file format (schema v1). Binary layout, verified on
// every load:
//
//   offset  size  content
//   0       7     ASCII magic "ENFCAP1" (the trailing digit = schema)
//   7       4     Int32 little-endian: header JSON byte length
//   11      H     UTF-8 JSON header (no BOM):
//                    schema_version   int    (1)
//                    sample_rate      double (Hz)
//                    sample_count     long
//                    created_utc      string (ISO 8601 round-trip "o")
//                    source_type      string (e.g. "synthetic/sine")
//                    source_params    object (free-form, recorded verbatim)
//                    provenance       object (OPTIONAL, GPT-F05: what the
//                                     samples ARE — wire family, acquire
//                                     mode, composite representation;
//                                     absent on pre-F05 files = assumed raw)
//                    checksum_fn      string ("fnv1a64")
//                    payload_checksum string (16 hex digits, FNV-1a 64)
//   11+H    8*N   payload: N doubles, little-endian
//
// Guarantees (data-integrity rules):
//   * checksum covers the payload — single flipped byte is detected;
//   * exact length validation — truncation and trailing junk are rejected;
//   * atomic save (write .tmp, then Replace/Move) — a crash mid-save can
//     never destroy a previous good file;
//   * checksum stored as HEX STRING: ulong exceeds IEEE-754 double
//     precision, a JSON number would silently round-trip wrong.
// =====================================================================

using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;

namespace Enf.OcsFFT.Core.Capture
{
    /// <summary>R27/V2 S6-01: one entry of a recording's hole ledger —
    /// a REAL hole the stream reported while the recording ran. The
    /// payload stays contiguous (the format's law); the ledger says
    /// WHERE the seam is: samples[Index…] are the samples AFTER the
    /// hole, so a phase-aware reader reconstructs the true timeline as
    /// (j + Σ missing of every gap with Index ≤ j) / sample_rate.</summary>
    public sealed class CaptureGap
    {
        /// <summary>Where the hole starts in the FILE's own sample grid
        /// (0-based; the first post-hole sample lands at exactly this
        /// file index).</summary>
        public readonly long Index;
        /// <summary>How many file-grid samples the hole spans (≥ 1).</summary>
        public readonly long Missing;

        public CaptureGap(long index, long missing)
        {
            Index = index;
            Missing = missing;
        }
    }

    /// <summary>A loaded capture: samples + provenance.</summary>
    public sealed class CaptureData
    {
        public double SampleRateHz;
        public double[] Samples;
        public DateTime CreatedUtc;
        public string SourceType;
        public Dictionary<string, object> SourceParams;
        public int SchemaVersion;

        /// <summary>True when the header marks an interrupted prefix or
        /// bytes trail the declared sample count. Interruption does not by
        /// itself identify the cause or the number of later missing samples.
        /// Normal Load verifies the stored payload; Recovered may instead
        /// identify unverified placeholder samples. An absent flag is not
        /// proof that acquisition was physically complete.</summary>
        public bool Interrupted;

        /// <summary>R82 (S17a-02, his V2 audit — the missing half of the
        /// killed-recording law): true ONLY when Load(recover: true) took
        /// the sample count from the FILE because the header was still the
        /// pre-checkpoint placeholder (count 0, the true empty hash). The
        /// samples are the file's own bytes, UNVERIFIED — the placeholder
        /// checksum covers zero bytes and verifies nothing; the flag says
        /// so, never silently faked. False on every finalized capture and
        /// every checkpointed recovery (those are checksum-verified truth,
        /// flagged Interrupted only).</summary>
        public bool Recovered;

        /// <summary>
        /// GPT-F05: what the samples actually ARE (the wire family, the
        /// acquire mode, the composite representation). Null on captures
        /// saved before the provenance contract — those load as assumed
        /// raw (the file IS a waveform; stated, never silently faked).
        /// Carried in the header's optional "provenance" key: old readers
        /// ignore it, old files load with null.
        /// </summary>
        public Enf.OcsFFT.Core.Signals.AcquisitionProvenance Provenance;

        /// <summary>R27/V2 S6-01: the recording's reported hole ledger.
        /// Empty means no positions were retained, not proof of continuity:
        /// old files may lack metadata, and a truncated ledger may be empty.
        /// GapsTotalMissing counts the holes the producer reported, including
        /// those past the writer's cap; losses it did not report remain unknown.
        /// </summary>
        public CaptureGap[] Gaps = new CaptureGap[0];
        public long GapsTotalMissing;
        public bool GapsTruncated;

        /// <summary>
        /// Stage 3.8: optional annotations (points + regions). Written to the
        /// header only when non-empty; absent on load for pre-3.8 files.
        /// </summary>
        public CaptureAnnotations Annotations;
    }

    public static partial class CaptureFile
    {
        public const string Magic = "ENFCAP1";   // public: DeepRecorder writes the same magic
        public const int SchemaVersion = 1;
        public const long MaxSamples = 50 * 1000 * 1000; // 400 MB payload ceiling

        /// <summary>R82 (S17a-02): the FNV-1a 64 of ZERO bytes (the offset
        /// basis) — the exact placeholder checksum DeepRecorder writes
        /// before its first checkpoint. The recovery door engages ONLY on
        /// this precise shape: sample_count 0 AND this checksum (a doctored
        /// header never rides the door).</summary>
        public const string EmptyPayloadChecksumHex = "CBF29CE484222325";

        // ------------------------------------------------------------------
        // Save
        // ------------------------------------------------------------------
        public static void Save(string path, CaptureData data)
        {
            if (string.IsNullOrEmpty(path)) throw new ArgumentNullException("path");
            if (data == null) throw new ArgumentNullException("data");
            if (data.Samples == null) throw new ArgumentNullException("data.Samples");
            NumericGuard.PositiveFinite(data.SampleRateHz, "data.SampleRateHz");
            if (data.Samples.Length > MaxSamples) throw new ArgumentOutOfRangeException("data.Samples");
            // A new checksum can verify a COPY, but it cannot verify the
            // recovered placeholder's original payload. The v1 writer has
            // no persistent representation of that unverified origin.
            if (data.Recovered)
                throw new InvalidOperationException("Cannot save recovered, checksum-unverified samples as an ordinary v1 capture. Keep the original file.");
            Dictionary<string, object> sourceParams = SourceParamsForSave(data);

            byte[] payload = ToLittleEndianBytes(data.Samples);
            string checksum = Fnv1a64Hex(payload);

            var header = new Dictionary<string, object>
            {
                { "schema_version", SchemaVersion },
                { "sample_rate", data.SampleRateHz },
                { "sample_count", (long)data.Samples.Length },
                { "created_utc", data.CreatedUtc.ToUniversalTime().ToString("o") },
                { "source_type", data.SourceType ?? "" },
                { "source_params", sourceParams },
                { "checksum_fn", "fnv1a64" },
                { "payload_checksum", checksum }
            };
            // Interrupted checkpoint prefixes remain explicitly interrupted
            // after a save; rehashing the bytes does not make the run complete.
            if (data.Interrupted) header["interrupted"] = "true";
            if (data.Annotations != null && data.Annotations.Count > 0)
            {
                // Data-integrity rule: annotations must lie inside the real
                // capture span — refuse to write marks that point nowhere.
                string annError = data.Annotations.Validate(
                    (double)data.Samples.Length / data.SampleRateHz);
                if (annError != null)
                {
                    throw new ArgumentException("Capture annotations invalid: " + annError);
                }
                // Optional key: pre-3.8 builds ignore it; files without it
                // load with Annotations = null (backward + forward compatible).
                header["annotations"] = data.Annotations.ToDict();
            }
            // GPT-F05: the provenance carry — what the samples ARE (the
            // wire family, the acquire mode, the composite
            // representation). Optional key: pre-F05 builds ignore it;
            // files without it load with Provenance = null (assumed raw).
            if (data.Provenance != null)
            {
                header["provenance"] = data.Provenance.ToDict();
            }
            byte[] headerBytes = new UTF8Encoding(false).GetBytes(Json.Write(header));
            if (headerBytes.Length > 1024 * 1024)
                throw new ArgumentException("Capture header exceeds the one-MiB read limit.", "data");

            using (var stream = new FileStream(path + ".tmp", FileMode.Create, FileAccess.Write))
            {
                stream.Write(Encoding.ASCII.GetBytes(Magic), 0, Magic.Length);
                byte[] lenBytes = BitConverter.GetBytes(headerBytes.Length);
                stream.Write(lenBytes, 0, 4);
                stream.Write(headerBytes, 0, headerBytes.Length);
                stream.Write(payload, 0, payload.Length);
            }
            MoveAtomically(path + ".tmp", path);
        }

        // ------------------------------------------------------------------
        // Load (strict: any inconsistency throws InvalidDataException)
        // ------------------------------------------------------------------
        // ------------------------------------------------------------------
        // R27/V2 S6-01: the hole ledger's parse — ONE law for Load and
        // ReadHeader. The entries are [[index, missing]…] in the FILE's
        // own sample grid; a malformed ledger is CORRUPT (a file that
        // misnames its own holes never loads as truth — the provenance
        // contract's own rule).
        // ------------------------------------------------------------------
        // A default typed ledger is indistinguishable from an unset one:
        // legacy callers supplied only source_params. If typed loss metadata
        // is populated, preserve it or require it to agree with the raw copy.
        // Always validate before opening the destination or its .tmp file.
        internal static Dictionary<string, object> SourceParamsForSave(CaptureData data)
        {
            // JSON object names are case-sensitive even when a caller's
            // dictionary uses an ignore-case comparer. Preserve whatever
            // that comparer recognizes as each reserved key under the exact
            // JSON name, without changing the caller's dictionary.
            var source = data.SourceParams == null ? new Dictionary<string, object>(StringComparer.Ordinal)
                : new Dictionary<string, object>(data.SourceParams, StringComparer.Ordinal);
            if (data.SourceParams != null)
            {
                foreach (string key in new[] { "gaps", "gaps_total_missing", "gaps_truncated" })
                {
                    object value;
                    if (!source.ContainsKey(key) && data.SourceParams.TryGetValue(key, out value))
                        source[key] = value;
                }
            }
            long rawTotal;
            bool rawTruncated;
            CaptureGap[] rawGaps = ParseGaps(source, data.Samples.Length, out rawTotal, out rawTruncated);
            CaptureGap[] typedGaps = data.Gaps ?? new CaptureGap[0];
            bool hasTyped = typedGaps.Length != 0 || data.GapsTotalMissing != 0 || data.GapsTruncated;
            if (!hasTyped) return source;   // raw-only historical callers

            var pairs = new List<object>(typedGaps.Length);
            foreach (CaptureGap gap in typedGaps)
            {
                if (gap == null) throw new ArgumentException("The typed capture gap ledger contains a null entry.", "data");
                pairs.Add(new long[] { gap.Index, gap.Missing });
            }
            var typedSource = new Dictionary<string, object>
            {
                { "gaps", pairs }, { "gaps_total_missing", data.GapsTotalMissing }
            };
            if (data.GapsTruncated) typedSource["gaps_truncated"] = "true";
            long typedTotal;
            bool typedTruncated;
            try { ParseGaps(typedSource, data.Samples.Length, out typedTotal, out typedTruncated); }
            catch (InvalidDataException ex)
            {
                throw new ArgumentException("The typed capture gap ledger is invalid: " + ex.Message, "data", ex);
            }

            bool hasRaw = source.ContainsKey("gaps") || source.ContainsKey("gaps_total_missing")
                          || source.ContainsKey("gaps_truncated");
            if (hasRaw)
            {
                bool same = rawTotal == typedTotal && rawTruncated == typedTruncated && rawGaps.Length == typedGaps.Length;
                for (int i = 0; same && i < rawGaps.Length; i++)
                    same = rawGaps[i].Index == typedGaps[i].Index && rawGaps[i].Missing == typedGaps[i].Missing;
                if (!same) throw new ArgumentException("The typed and source_params capture gap ledgers disagree.", "data");
                return source;
            }

            // source is already an ordinal copy, not the caller's dictionary.
            source["gaps"] = pairs;
            source["gaps_total_missing"] = data.GapsTotalMissing;
            if (data.GapsTruncated) source["gaps_truncated"] = "true";
            return source;
        }

        // The same parser is used by Load, ReadHeader, Save and the Welch
        // in-memory guard. Missing legacy metadata is allowed, but declared
        // loss cannot become a clean ledger and no seam is ever inferred.
        internal static CaptureGap[] ParseGaps(Dictionary<string, object> sourceParams,
            long sampleCount, out long totalMissing, out bool truncated)
        {
            totalMissing = 0;
            truncated = false;
            if (sourceParams == null) return new CaptureGap[0];
            object value;
            bool hasTotal = sourceParams.TryGetValue("gaps_total_missing", out value);
            if (hasTotal)
            {
                // Older callers may have serialized this scalar as an integer
                // string. Ledger entries themselves have always been numbers.
                string text = value as string;
                if (text != null)
                {
                    if (!long.TryParse(text.Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out totalMissing))
                        throw Corrupt("gaps_total_missing must be an integer");
                }
                else totalMissing = AsLongValue(value, "gaps_total_missing");
                if (totalMissing < 0) throw Corrupt("gaps_total_missing must be >= 0");
            }
            if (sourceParams.TryGetValue("gaps_truncated", out value))
                truncated = AsMetadataFlag(value, "gaps_truncated");
            if (truncated && !hasTotal)
                throw Corrupt("a truncated gap ledger requires gaps_total_missing");

            object raw;
            if (!sourceParams.TryGetValue("gaps", out raw) || raw == null)
            {
                if (totalMissing != 0 || truncated)
                    throw Corrupt("gap loss metadata is present without a gap list");
                return new CaptureGap[0];   // clean declaration or pre-contract file
            }
            var entries = raw as System.Collections.IList;
            if (entries == null) throw Corrupt("gaps must be a list of [index, missing] pairs");
            var gaps = new List<CaptureGap>(entries.Count);
            long sum = 0;
            long prevIndex = -1;
            foreach (object entry in entries)
            {
                var pair = entry as System.Collections.IList;
                if (pair == null || pair.Count != 2)
                    throw Corrupt("gap entry must be an [index, missing] pair");
                long index = AsLongValue(pair[0], "gap index");
                long missing = AsLongValue(pair[1], "gap missing");
                if (missing <= 0) throw Corrupt("gap missing must be >= 1, got " + missing);
                if (index < 0 || index > sampleCount)
                    throw Corrupt("gap index outside the file's span: " + index + " (sample_count " + sampleCount + ")");
                // Indices are on the retained FILE grid, not the raw grid.
                // Equal indices are honest neighbors; index+missing need not
                // fit inside sampleCount and must never be used as a bound.
                if (index < prevIndex)
                    throw Corrupt("gap indices must be non-decreasing: " + index + " after " + prevIndex);
                if (missing > long.MaxValue - sum)
                    throw Corrupt("gap missing counts overflow Int64");
                prevIndex = index;
                sum += missing;
                gaps.Add(new CaptureGap(index, missing));
            }
            if (!truncated && totalMissing != sum)
                throw Corrupt("gaps_total_missing (" + totalMissing + ") disagrees with the ledger's own sum (" + sum + ")");
            if (truncated && totalMissing < sum)
                throw Corrupt("gaps_total_missing (" + totalMissing + ") is below the kept entries' own sum (" + sum + ")");
            return gaps.ToArray();
        }

        private static long AsLongValue(object value, string what)
        {
            if (value is long) return (long)value;
            if (value is int) return (int)value;
            // These CLR primitives are also serialized as JSON integers by
            // Json.Write; a file read normalizes them to int or long.
            if (value is short || value is ushort || value is byte || value is sbyte || value is uint)
                return Convert.ToInt64(value, CultureInfo.InvariantCulture);
            if (value is ulong && (ulong)value <= long.MaxValue) return (long)(ulong)value;
            // Json.Read has already rounded floating literals to binary64.
            // Even 1.0000000000000001 can become 1.0, so accepting an
            // apparently integral float could invent a sample boundary.
            throw Corrupt(what + " must be an Int64 JSON integer, not a floating-point value");
        }

        private static bool AsMetadataFlag(object value, string name)
        {
            if (value is bool) return (bool)value;
            string text = value as string;
            if (text != null)
            {
                text = text.Trim();
                if (string.Equals(text, "true", StringComparison.OrdinalIgnoreCase) || text == "1") return true;
                if (string.Equals(text, "false", StringComparison.OrdinalIgnoreCase) || text == "0") return false;
            }
            if (value is int || value is long || value is short || value is ushort || value is byte
                || value is sbyte || value is uint || value is ulong)
            {
                // Only 0 and 1 are valid numeric encodings; floating values
                // may already have rounded into one of those integers.
                decimal number = Convert.ToDecimal(value, CultureInfo.InvariantCulture);
                if (number == 0) return false;
                if (number == 1) return true;
            }
            throw Corrupt(name + " must be true or false");
        }

        private static bool ReadInterruptedFlag(IDictionary<string, object> header)
        {
            object value;
            return header.TryGetValue("interrupted", out value) && AsMetadataFlag(value, "interrupted");
        }

        private static Dictionary<string, object> ReadSourceParams(IDictionary<string, object> header)
        {
            object raw;
            if (!header.TryGetValue("source_params", out raw) || raw == null)
                return new Dictionary<string, object>();
            var source = raw as Dictionary<string, object>;
            if (source == null) throw Corrupt("source_params must be an object");
            return source;
        }

        /// <summary>R33c (the R21 law's READING half): a capture file is
        /// readable at ANY stage of its life. The recorder holds
        /// FileAccess.Write with FileShare.Read, so the READER must allow
        /// that writer to coexist — FileShare.Read | FileShare.Write. The
        /// old File.ReadAllBytes opened with FileShare.Read alone and the
        /// live recorder's write access refused it (IOException, "being
        /// used by another process"): the R21 mid-recording readout test
        /// caught it at the bench — the first real run of the dark-build
        /// era's tests. R33e: INTERNAL — the self-test's kill-shape byte
        /// read rides the same law (the recorder is deliberately never
        /// closed there; a plain File.ReadAllBytes dies on it too).</summary>
        internal static byte[] ReadAllBytesShared(string path)
        {
            using (FileStream stream = new FileStream(path, FileMode.Open,
                FileAccess.Read, FileShare.Read | FileShare.Write))
            {
                long length = stream.Length;
                if (length < 0 || length > int.MaxValue)
                {
                    throw Corrupt("file too large to load whole: " + length);
                }
                byte[] buffer = new byte[length];
                int read = ReadFill(stream, buffer, 0, (int)length);
                if (read != (int)length)
                {
                    throw Corrupt("file changed size while reading: got " + read
                        + " of " + length);
                }
                return buffer;
            }
        }

        public static CaptureData Load(string path)
        {
            return Load(path, false);
        }

        /// <summary>R82 (S17a-02, his V2 audit — the missing half of the
        /// killed-recording law): the recovery door. A crash BEFORE the
        /// recorder's first checkpoint leaves the PLACEHOLDER header —
        /// sample_count 0 with the TRUE hash of an empty payload — and the
        /// plain Load reads that as an honest zero-sample capture while the
        /// payload sits on the disk, invisible. With recover: true the load
        /// engages ONLY on that exact placeholder shape, takes the count
        /// from the FILE (whole samples only — a torn tail floors), refuses
        /// past MaxSamples, and marks the capture Recovered (the samples
        /// are UNVERIFIED — the placeholder hash covers zero bytes).</summary>
        public static CaptureData Load(string path, bool recover)
        {
            return LoadCore(path, recover, MaxSamples);
        }

        /// <summary>Load and verify a capture only when its own parsed
        /// sample count fits the caller's bound. The bound is checked on the
        /// same open stream, before allocating samples; this does not make a
        /// mutable file or its metadata authenticated.</summary>
        public static CaptureData LoadBounded(string path, long maxSamples)
        {
            if (maxSamples < 0 || maxSamples > MaxSamples) throw new ArgumentOutOfRangeException("maxSamples");
            return LoadCore(path, false, maxSamples);
        }

        private static CaptureData LoadCore(string path, bool recover, long maxSamples)
        {
            if (string.IsNullOrEmpty(path)) throw new ArgumentNullException("path");
            // R82 (S17a-03, his V2 audit): HEADER FIRST, then the streamed
            // payload. The old law read the WHOLE file before validating
            // anything (a mis-selected multi-GB file paid its whole length
            // before refusing — the >2GB guard itself only fired after the
            // read was attempted), then paid Extract (a payload copy) plus
            // the doubles on top: ~3x the payload at peak. The new law: the
            // header is read and validated first (bounded — magic + 4 + the
            // header slot, never past the 1 MiB header law), then the
            // payload streams in 64 KiB chunks (the R21 block size — the
            // recorder's own whole-block rhythm) STRAIGHT into the doubles,
            // hashing on the fly: peak = the samples + one chunk. R33c
            // keeps its law: FileShare.Read | FileShare.Write — a live
            // recorder coexists with the reader; a short read is the honest
            // torn-write refusal, never a silent partial capture.
            using (var stream = new FileStream(path, FileMode.Open, FileAccess.Read,
                FileShare.Read | FileShare.Write, 1 << 16))
            {
                // Layout: [7-byte magic][4-byte header length][JSON][payload].
                // The magic "ENFCAP1" is SEVEN bytes -- every offset below is
                // derived from Magic.Length so it can never drift from the
                // actual magic size again (round-17 bug: Load hardcoded 8/12
                // and read the length one byte late, corrupting every load).
                int lengthOffset = Magic.Length;
                int headerOffset = Magic.Length + 4;

                if (stream.Length < headerOffset) throw Corrupt("file too small for header");
                byte[] lead = new byte[headerOffset];
                if (ReadFill(stream, lead, 0, headerOffset) != headerOffset)
                {
                    throw Corrupt("file too small for header");
                }
                bool magicOk = true;
                for (int i = 0; i < Magic.Length; i++)
                {
                    if (lead[i] != (byte)Magic[i]) { magicOk = false; break; }
                }
                if (!magicOk) throw Corrupt("bad magic");

                int headerLength = BitConverter.ToInt32(lead, lengthOffset);
                if (headerLength <= 0 || headerLength > 1024 * 1024)
                    throw Corrupt("implausible header length: " + headerLength);

                long payloadLength = stream.Length - headerOffset - headerLength;
                if (payloadLength < 0)
                    throw Corrupt("file too small for its header");

                byte[] headerBytes = new byte[headerLength];
                if (ReadFill(stream, headerBytes, 0, headerLength) != headerLength)
                {
                    throw Corrupt("file changed size while reading: the header slot truncated");
                }
                string headerJson = new UTF8Encoding(false).GetString(headerBytes, 0, headerLength);
                object parsed = Json.Read(headerJson);
                var header = parsed as IDictionary<string, object>;
                if (header == null) throw Corrupt("header is not a JSON object");

                int version = Dicts.AsInt(header, "schema_version", 0);
                if (version != SchemaVersion)
                    throw new InvalidDataException("Unsupported .enfcap schema version: " + version +
                                                   " (this build reads v" + SchemaVersion + "; a future migration will handle this).");
                bool interruptedFlag = ReadInterruptedFlag(header);

                // R21/V2 S3-01 (the killed-recording law): the HEADER is the
                // truth for the sample count, never the file length. A file
                // LONGER than the header's claim carries the post-checkpoint
                // tail of a killed recording (whole blocks, possibly one torn
                // block) — the claimed span is checksum-verified and the
                // trailing bytes are ignored, never silently read. A file
                // SHORTER than the claim is a torn write — corrupt, exactly
                // as before. Files whose length matches the claim (every
                // finalized capture ever written) behave byte-for-byte as
                // they always did.
                long storedCount = Dicts.AsLong(header, "sample_count", -1);
                if (storedCount < 0 || storedCount > MaxSamples)
                    throw Corrupt("sample count outside the format's range: " + storedCount);
                long claimedBytes = storedCount * 8;
                if (payloadLength < claimedBytes)
                    throw Corrupt("payload shorter than the header's claim — torn write (header says "
                                  + storedCount + " samples, file holds " + (payloadLength / 8) + ")");
                long trailingBytes = payloadLength - claimedBytes;

                double sampleRate = Dicts.AsDouble(header, "sample_rate", 0);
                // R66 (S7-07 — the finite gate): the same law as ReadHeader —
                // NaN and +Inf are parser-reachable (the legacy-literal
                // round-trip) and the old '<= 0' waved both; one law, both
                // doors of the file's rate.
                if (!(sampleRate > 0) || double.IsInfinity(sampleRate))
                    throw Corrupt("missing or invalid sample_rate");

                string checksumFn = Dicts.AsString(header, "checksum_fn", "");
                if (checksumFn != "fnv1a64") throw Corrupt("unknown checksum function: " + checksumFn);
                string storedChecksum = Dicts.AsString(header, "payload_checksum", "");

                bool recovered = false;
                long countToRead = storedCount;
                if (recover && storedCount == 0 && payloadLength >= 8
                    && storedChecksum.ToUpperInvariant() == EmptyPayloadChecksumHex)
                {
                    // R82 (S17a-02): the placeholder shape — engage. The count
                    // comes from the FILE: whole samples only (a torn tail
                    // floors), the format's ceiling refuses the absurd, and
                    // the Recovered flag says the samples are UNVERIFIED.
                    countToRead = payloadLength / 8;
                    if (countToRead > MaxSamples)
                    {
                        throw Corrupt("recovered payload exceeds the format's sample ceiling: "
                            + countToRead + " samples (max " + MaxSamples + ").");
                    }
                    recovered = true;
                }

                if (countToRead > maxSamples)
                    throw new InvalidDataException("Capture sample limit exceeded for bounded full-rate load.");

                // R82 (S17a-03): the streamed payload — 64 KiB chunks
                // straight into the doubles, hashing on the fly. The
                // recovered path skips the hash HONESTLY: the placeholder
                // checksum covers zero bytes and verifies nothing (the
                // Recovered flag says so).
                double[] samples = new double[countToRead];
                long bytesToRead = countToRead * 8;
                ulong hash = 0xcbf29ce484222325UL;
                byte[] chunk = new byte[1 << 16];
                long done = 0;
                while (done < bytesToRead)
                {
                    int take = (int)Math.Min(chunk.Length, bytesToRead - done);
                    if (ReadFill(stream, chunk, 0, take) != take)
                    {
                        throw Corrupt("payload shorter than the header's claim — torn write (header says "
                            + storedCount + " samples, the stream ended early)");
                    }
                    if (!recovered)
                    {
                        for (int i = 0; i < take; i++)
                        {
                            hash ^= chunk[i];
                            hash *= 0x100000001b3UL;
                        }
                    }
                    if (!BitConverter.IsLittleEndian) ReverseDoubles(chunk, take);
                    Buffer.BlockCopy(chunk, 0, samples, (int)done, take);
                    done += take;
                }
                if (!recovered
                    && hash.ToString("X16", CultureInfo.InvariantCulture) != storedChecksum.ToUpperInvariant())
                {
                    throw Corrupt("payload checksum mismatch — file is damaged");
                }

                string created = Dicts.AsString(header, "created_utc", "");
                DateTime createdUtc;
                if (!DateTime.TryParse(created, CultureInfo.InvariantCulture,
                                       DateTimeStyles.RoundtripKind, out createdUtc))
                {
                    createdUtc = default(DateTime); // honest: unknown, never invented
                }

                var loaded = new CaptureData
                {
                    SampleRateHz = sampleRate,
                    Samples = samples,
                    CreatedUtc = createdUtc,
                    SourceType = Dicts.AsString(header, "source_type", ""),
                    SourceParams = ReadSourceParams(header),
                    // GPT-F05: the provenance carry read back (null on
                    // pre-contract files — those analyze as assumed raw). A
                    // MALFORMED entry (a representation that disagrees with
                    // the recorded facts) is rejected by FromDict itself —
                    // a file that misnames its own samples never loads as
                    // truth.
                    Provenance = Enf.OcsFFT.Core.Signals.AcquisitionProvenance.FromDict(
                        Dicts.Get(header, "provenance") as Dictionary<string, object>),
                    Annotations = CaptureAnnotations.FromDict(Dicts.Get(header, "annotations")),
                    SchemaVersion = version,
                    Recovered = recovered,
                    // R21/V2 S3-01: a trailing tail is PROOF of interruption even
                    // when the header field was missed; the field alone covers the
                    // kill-right-after-a-checkpoint case (exact length). R82: a
                    // recovered placeholder is interrupted by definition.
                    Interrupted = trailingBytes > 0 || interruptedFlag || recovered
                };
                // R27/V2 S6-01: the hole ledger, parsed and validated against
                // the file's own count (the same law ReadHeader rides).
                long gapTotal;
                bool gapTrunc;
                loaded.Gaps = ParseGaps(loaded.SourceParams, storedCount, out gapTotal, out gapTrunc);
                loaded.GapsTotalMissing = gapTotal;
                loaded.GapsTruncated = gapTrunc;
                return loaded;
            }
        }

        // ------------------------------------------------------------------
        // Stage 4.7: deep-memory readers — header-only open, visible-range
        // loading and decimated loading for captures too big to hold in RAM.
        // ReadHeader, LoadRange and the strided preview validate structure
        // only; LoadDecimated also verifies the declared payload checksum.
        // ------------------------------------------------------------------

        /// <summary>Header fields without touching the payload.</summary>
        public sealed class CaptureHeaderInfo
        {
            public double SampleRateHz;
            public long SampleCount;
            public string SourceType;
            public long PayloadOffset;

            /// <summary>R21/V2 S3-01: the killed-recording flag (the header
            /// field or a trailing post-checkpoint tail — see Load).</summary>
            public bool Interrupted;

            /// <summary>R27/V2 S6-01: the recording's hole ledger (the
            /// big-file path sees the holes without reading the payload —
            /// the same parse, the same validation, as Load).</summary>
            public CaptureGap[] Gaps = new CaptureGap[0];
            public long GapsTotalMissing;
            public bool GapsTruncated;

            /// <summary>R108 (S17a-04): the checksum fields ride the
            /// header-only open so a reader that walks the payload (the
            /// envelope) can verify it for free — ReadHeader parses them
            /// but verifies NOTHING itself (its own law stands).</summary>
            public string ChecksumFn = "";
            public string PayloadChecksumHex = "";
        }

        /// <summary>
        /// Read and structurally validate the header (magic, lengths,
        /// schema, sample_count vs file size, sample_rate). The payload is
        /// never read — cheap even for multi-gigabyte files.
        /// </summary>
        public static CaptureHeaderInfo ReadHeader(string path)
        {
            if (string.IsNullOrEmpty(path)) throw new ArgumentNullException("path");
            // R33c: the reading half — a live recording stays readable
            using (var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read | FileShare.Write, 1 << 16))
            {
                int leadLength = Magic.Length + 4;
                byte[] lead = new byte[leadLength];
                if (ReadFill(stream, lead, 0, leadLength) != leadLength)
                    throw Corrupt("file too small for header");
                for (int i = 0; i < Magic.Length; i++)
                {
                    if (lead[i] != (byte)Magic[i]) throw Corrupt("bad magic");
                }
                int headerLength = BitConverter.ToInt32(lead, Magic.Length);
                if (headerLength <= 0 || headerLength > 1024 * 1024)
                    throw Corrupt("implausible header length: " + headerLength);

                long payloadOffset = leadLength + (long)headerLength;
                long payloadLength = stream.Length - payloadOffset;
                if (payloadLength < 0)
                    throw Corrupt("file too small for its header");
                byte[] headerBytes = new byte[headerLength];
                if (ReadFill(stream, headerBytes, 0, headerLength) != headerLength)
                    throw Corrupt("file changed size while reading: the header slot truncated");
                string headerJson = new UTF8Encoding(false).GetString(headerBytes);
                object parsed = Json.Read(headerJson);
                var header = parsed as IDictionary<string, object>;
                if (header == null) throw Corrupt("header is not a JSON object");

                int version = Dicts.AsInt(header, "schema_version", 0);
                if (version != SchemaVersion)
                    throw new InvalidDataException("Unsupported .enfcap schema version: " + version + ".");
                bool interruptedFlag = ReadInterruptedFlag(header);

                // R21/V2 S3-01: the header is the truth (see Load) — a
                // trailing post-checkpoint tail is tolerated and flagged,
                // a payload shorter than the claim is a torn write.
                long storedCount = Dicts.AsLong(header, "sample_count", -1);
                if (storedCount < 0 || storedCount > MaxSamples)
                    throw Corrupt("sample count outside the format's range: " + storedCount);
                if (payloadLength < storedCount * 8)
                    throw Corrupt("payload shorter than the header's claim — torn write");

                double sampleRate = Dicts.AsDouble(header, "sample_rate", 0);
                // R66 (S7-07 — the finite gate): the old '<= 0' waved NaN
                // (every comparison with NaN is false) and +Inf through —
                // and BOTH are parser-reachable: the house deserializer
                // round-trips the legacy NaN/Infinity literals as exact
                // doubles (the R47 JN twin — the writer never emits them,
                // the reader still accepts them) and '1e999' overflows to
                // +Inf. The lazy open then built -pre/rate and count/rate
                // into the chart's own coordinates (Inf collapses the axis
                // to zero width; NaN poisons the VisibleRange itself). The
                // gate is finite now — the same law Save's own
                // NumericGuard.PositiveFinite rides (both directions of
                // the file's rate, one verdict).
                if (!(sampleRate > 0) || double.IsInfinity(sampleRate))
                    throw Corrupt("missing or invalid sample_rate");

                // R27/V2 S6-01: the hole ledger rides the header-only open
                // too (the big-file path sees the seams without reading
                // the payload) — the same parse, the same validation.
                long gapTotal;
                bool gapTrunc;
                CaptureGap[] gaps = ParseGaps(
                    ReadSourceParams(header), storedCount, out gapTotal, out gapTrunc);
                return new CaptureHeaderInfo
                {
                    SampleRateHz = sampleRate,
                    SampleCount = storedCount,
                    SourceType = Dicts.AsString(header, "source_type", ""),
                    PayloadOffset = payloadOffset,
                    ChecksumFn = Dicts.AsString(header, "checksum_fn", ""),
                    PayloadChecksumHex = Dicts.AsString(header, "payload_checksum", ""),
                    Interrupted = payloadLength > storedCount * 8 || interruptedFlag,
                    Gaps = gaps,
                    GapsTotalMissing = gapTotal,
                    GapsTruncated = gapTrunc
                };
            }
        }

        /// <summary>
        /// Read a contiguous slice of samples straight from disk (visible-
        /// range loading). start beyond the capture returns an empty array;
        /// count is clamped to what is available.
        /// </summary>
        public static double[] LoadRange(string path, long start, long count)
        {
            if (start < 0) throw new ArgumentOutOfRangeException("start");
            if (count < 0) throw new ArgumentOutOfRangeException("count");
            CaptureHeaderInfo info = ReadHeader(path);
            if (start >= info.SampleCount || count == 0) return new double[0];
            if (count > info.SampleCount - start) count = info.SampleCount - start;

            // R33c: the reading half — a live recording stays readable
            using (var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read | FileShare.Write, 1 << 16))
            {
                stream.Seek(info.PayloadOffset + start * 8, SeekOrigin.Begin);
                return ReadRangeSamples(stream, (int)count);
            }
        }

        // The stream is already positioned at the requested payload. A file
        // shared with a recorder can shrink after ReadHeader; absent bytes
        // must not become zero-valued samples. This is still a partial read,
        // not a verification of the file's checksum or identity.
        internal static double[] ReadRangeSamples(Stream stream, int count)
        {
            if (stream == null) throw new ArgumentNullException("stream");
            if (count < 0 || count > MaxSamples) throw new ArgumentOutOfRangeException("count");
            var payload = new byte[count * 8];
            if (ReadFill(stream, payload, 0, payload.Length) != payload.Length)
                throw Corrupt("payload shorter than the requested range — file changed or ended early");
            return FromLittleEndianBytes(payload, count);
        }

        /// <summary>
        /// R108 (S17a-04): the deep view's INSTANT PLACEHOLDER — the old
        /// strided shape, renamed and documented by its honesty: 1 of
        /// every stride at the bucket START (ALIASING — a spike between
        /// grid samples is invisible) and UNVERIFIED (bounded reads
        /// only; the payload checksum is Load's job or the envelope's).
        /// The R22 law keeps it alive: the UI thread never walks the
        /// payload. stride == 1 returns everything.
        /// </summary>
        public static double[] LoadDecimatedStrided(string path, int maxPoints, out int stride)
        {
            if (maxPoints < 1) throw new ArgumentOutOfRangeException("maxPoints");
            CaptureHeaderInfo info = ReadHeader(path);
            long count = info.SampleCount;
            if (count == 0)
            {
                stride = 1;
                return new double[0];
            }
            long s = (count + maxPoints - 1) / maxPoints;
            if (s < 1) s = 1;
            stride = (int)Math.Min(int.MaxValue, s);

            if (stride == 1) return LoadRange(path, 0, count);

            long drawn = (count + stride - 1) / stride;
            var result = new double[drawn];
            // R33c: the reading half — a live recording stays readable
            using (var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read | FileShare.Write, 1 << 16))
            {
                var eight = new byte[8];
                for (long i = 0; i < drawn; i++)
                {
                    stream.Seek(info.PayloadOffset + i * stride * 8, SeekOrigin.Begin);
                    // R108: the torn read is a Corrupt, never silent zeros
                    // (the old reader ignored ReadFill's return and served
                    // 0.0 for samples that were never on disk)
                    if (ReadFill(stream, eight, 0, 8) != 8)
                    {
                        throw Corrupt("payload shorter than the header's claim — torn write (header says "
                            + count + " samples, the stream ended early)");
                    }
                    result[i] = FromLittleEndianBytes(eight, 1)[0];
                }
            }
            return result;
        }

        /// <summary>
        /// R108 (S17a-04): the deep view's TRUTH READER — the envelope.
        /// One SEQUENTIAL pass over the claimed payload (no per-point
        /// seeks; the payload is never fully in RAM): values[i] is
        /// bucket i's EXTREME sample — the largest |value|, ties keep
        /// the FIRST occurrence (deterministic), a later NaN never
        /// replaces the running extreme, a NaN-first bucket reports
        /// NaN honestly — and indices[i] is its TRUE sample index.
        /// The same pass hashes the bytes it reads, so the payload
        /// checksum verifies FOR FREE: a mismatch is the same Corrupt
        /// as Load's, and the live tail beyond the claim is never read
        /// (the R21 law). One payload pass, bounded by the format's
        /// ceiling — the CALLER owns the thread.
        /// stride == 1 returns everything (indices 0..count-1).
        /// </summary>
        public static double[] LoadDecimated(string path, int maxPoints, out int stride, out long[] indices,
            out CaptureHeaderInfo info)
        {
            if (maxPoints < 1) throw new ArgumentOutOfRangeException("maxPoints");
            info = ReadHeader(path);
            long count = info.SampleCount;
            // Even the empty payload has a defined checksum. Validate it
            // before returning so this checksum-verifying reader agrees
            // with Load for zero-sample captures, too.
            if (info.ChecksumFn != "fnv1a64") throw Corrupt("unknown checksum function: " + info.ChecksumFn);
            if (count == 0)
            {
                if (!string.Equals(info.PayloadChecksumHex, EmptyPayloadChecksumHex, StringComparison.OrdinalIgnoreCase))
                    throw Corrupt("payload checksum mismatch — file is damaged");
                stride = 1;
                indices = new long[0];
                return new double[0];
            }
            long s = (count + maxPoints - 1) / maxPoints;
            if (s < 1) s = 1;
            stride = (int)Math.Min(int.MaxValue, s);
            long drawn = (count + stride - 1) / stride;
            var values = new double[drawn];
            indices = new long[drawn];

            // R108: the envelope verifies the declared bytes against the
            // header checksum. This does not authenticate the header or
            // prove an acquisition was continuous.

            // R33c: the reading half — a live recording stays readable.
            // R113 (the compile round): the hash is declared OUTSIDE the
            // using — the R108 envelope reader verified it AFTER the
            // stream closed, but the declaration stayed inside the using's
            // block (CS0103: the name does not exist in that context; the
            // battery greps shapes, the compiler owns the scope).
            ulong hash = 0xcbf29ce484222325UL;
            using (var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read | FileShare.Write, 1 << 16))
            {
                stream.Seek(info.PayloadOffset, SeekOrigin.Begin);
                long bytesToRead = count * 8;   // the CLAIMED span only (R21: the tail is never read)
                byte[] chunk = new byte[1 << 16];
                double[] doubles = new double[chunk.Length / 8];
                long sampleBase = 0;           // the global index of doubles[0]
                int openBucket = -1;           // the bucket being tracked
                double bucketBest = 0;
                long bucketBestIndex = 0;
                long done = 0;
                while (done < bytesToRead)
                {
                    int take = (int)Math.Min(chunk.Length, bytesToRead - done);
                    if (ReadFill(stream, chunk, 0, take) != take)
                    {
                        throw Corrupt("payload shorter than the header's claim — torn write (header says "
                            + count + " samples, the stream ended early)");
                    }
                    for (int i = 0; i < take; i++)
                    {
                        hash ^= chunk[i];
                        hash *= 0x100000001b3UL;
                    }
                    int samples = take / 8;
                    if (!BitConverter.IsLittleEndian) ReverseDoubles(chunk, take);
                    Buffer.BlockCopy(chunk, 0, doubles, 0, samples * 8);
                    for (int k = 0; k < samples; k++)
                    {
                        long g = sampleBase + k;
                        int bucket = (int)(g / stride);
                        if (bucket != openBucket)
                        {
                            if (openBucket >= 0)
                            {
                                values[openBucket] = bucketBest;
                                indices[openBucket] = bucketBestIndex;
                            }
                            openBucket = bucket;
                            bucketBest = doubles[k];
                            bucketBestIndex = g;
                        }
                        else if (Math.Abs(doubles[k]) > Math.Abs(bucketBest))
                        {
                            bucketBest = doubles[k];
                            bucketBestIndex = g;
                        }
                    }
                    sampleBase += samples;
                    done += take;
                }
                if (openBucket >= 0)
                {
                    values[openBucket] = bucketBest;
                    indices[openBucket] = bucketBestIndex;
                }
            }
            if (hash.ToString("X16", CultureInfo.InvariantCulture) != info.PayloadChecksumHex.ToUpperInvariant())
            {
                throw Corrupt("payload checksum mismatch — file is damaged");
            }
            return values;
        }

        /// <summary>Compatibility overload for callers that do not need the
        /// envelope reader's parsed metadata.</summary>
        public static double[] LoadDecimated(string path, int maxPoints, out int stride, out long[] indices)
        {
            CaptureHeaderInfo ignored;
            return LoadDecimated(path, maxPoints, out stride, out indices, out ignored);
        }

        private static int ReadFill(Stream stream, byte[] buffer, int offset, int count)
        {
            int total = 0;
            while (total < count)
            {
                int read = stream.Read(buffer, offset + total, count - total);
                if (read <= 0) break;
                total += read;
            }
            return total;
        }

        // ------------------------------------------------------------------
        // helpers
        // ------------------------------------------------------------------
        private static void MoveAtomically(string tmpPath, string finalPath)
        {
            if (File.Exists(finalPath))
            {
                File.Replace(tmpPath, finalPath, null);
            }
            else
            {
                File.Move(tmpPath, finalPath);
            }
        }

        private static bool StartsWithMagic(byte[] data)
        {
            byte[] magic = Encoding.ASCII.GetBytes(Magic);
            for (int i = 0; i < magic.Length; i++)
            {
                if (data[i] != magic[i]) return false;
            }
            return true;
        }

        private static byte[] Extract(byte[] source, int offset, int length)
        {
            byte[] result = new byte[length];
            Buffer.BlockCopy(source, offset, result, 0, length);
            return result;
        }

        private static byte[] ToLittleEndianBytes(double[] samples)
        {
            byte[] bytes = new byte[samples.Length * 8];
            Buffer.BlockCopy(samples, 0, bytes, 0, bytes.Length);
            if (!BitConverter.IsLittleEndian) ReverseDoubles(bytes, bytes.Length);
            return bytes;
        }

        private static double[] FromLittleEndianBytes(byte[] bytes, int sampleCount)
        {
            if (!BitConverter.IsLittleEndian) ReverseDoubles(bytes, bytes.Length);
            double[] samples = new double[sampleCount];
            Buffer.BlockCopy(bytes, 0, samples, 0, bytes.Length);
            return samples;
        }

        private static void ReverseDoubles(byte[] bytes, int length)
        {
            for (int i = 0; i + 8 <= length; i += 8)
            {
                for (int j = 0; j < 4; j++)
                {
                    byte t = bytes[i + j];
                    bytes[i + j] = bytes[i + 7 - j];
                    bytes[i + 7 - j] = t;
                }
            }
        }

        /// <summary>FNV-1a 64-bit over the payload bytes.</summary>
        private static string Fnv1a64Hex(byte[] data)
        {
            unchecked
            {
                ulong hash = 14695981039346656037UL;
                for (int i = 0; i < data.Length; i++)
                {
                    hash ^= data[i];
                    hash *= 1099511628211UL;
                }
                return hash.ToString("X16", CultureInfo.InvariantCulture);
            }
        }

        private static InvalidDataException Corrupt(string reason)
        {
            return new InvalidDataException(".enfcap file is corrupt (" + reason + ")");
        }
    }
}
