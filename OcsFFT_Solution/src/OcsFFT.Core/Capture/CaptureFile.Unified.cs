// =====================================================================
// ENF OcsFFT — Core / Capture / CaptureFile.Unified.cs
// ---------------------------------------------------------------------------
// Unified .enfcap: schema v2 for continuous captures; schema v3 when a
// digital group has discontinuities. The payload holds analog blocks, then
// digital word blocks, then (v3 only) one uint32 seam-index block per group.
// Seam counts are mandatory v3 descriptors; checksum covers samples AND
// seam indices. Older v2 readers refuse v3 instead of silently discarding
// a boundary. Seams never invent a missing duration.
//
// Compatibility (the data-integrity rules of v1 carry over):
//   * v1 files load transparently as one-channel captures ("CH1");
//   * R98: events may carry an OPTIONAL "end" key (span events). The
//     field is additive and schema_version stays 2 — pre-R98 v2 builds
//     ignore the key (spans degrade to points), R98 builds read pre-R98
//     files as points (EndSeconds = null);
//   * v1 BUILDS refuse v2 honestly ("unsupported schema version") — the
//     behaviour documented since round 17;
//   * checksum covers the whole payload — a single flipped byte is
//     detected; exact length validation; defensive event parsing skips
//     invalid entries (the CaptureAnnotations pattern);
//   * the loaded model is re-VALIDATED on every load (belt and braces).
// =====================================================================

using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using System.Threading;

namespace Enf.OcsFFT.Core.Capture
{
    public static partial class CaptureFile
    {
        /// <summary>The unified (mixed-signal) schema this build writes.</summary>
        public const int UnifiedSchemaVersion = 2;

        /// <summary>Version required when digital discontinuities are present.</summary>
        public const int SegmentedUnifiedSchemaVersion = 3;

        /// <summary>Honest payload ceiling for unified files (1 GiB; keeps offsets in int range).</summary>
        public const long MaxUnifiedPayloadBytes = 1024L * 1024 * 1024;

        // ------------------------------------------------------------------
        // Save (schema v2)
        // ------------------------------------------------------------------
        /// <summary>Atomically save a unified capture. Continuous data uses
        /// schema v2; a digital seam requires schema v3.</summary>
        public static void SaveUnified(string path, UnifiedCapture capture)
        {
            SaveUnifiedCore(path, capture, false);
        }

        /// <summary>Write a unified capture only to a new path. Unlike
        /// SaveUnified, this never opens path + ".tmp" and never replaces an
        /// existing destination. An I/O error after creation can leave a
        /// partial new file; callers should not treat it as a saved capture.</summary>
        public static void SaveUnifiedNew(string path, UnifiedCapture capture)
        {
            SaveUnifiedCore(path, capture, true);
        }

        private static void SaveUnifiedCore(string path, UnifiedCapture capture, bool createNew)
        {
            if (string.IsNullOrEmpty(path)) throw new ArgumentNullException("path");
            if (capture == null) throw new ArgumentNullException("capture");
            // V2/v3 do not assign v1 analog gaps to a channel or serialize
            // its interruption/recovery flags and acquisition provenance.
            // Refuse before allocation or destination access rather than
            // silently dropping or ambiguously associating those facts.
            if (capture.HasUnserializableV1Integrity)
                throw new ValidationError("Unified v2/v3 cannot persist v1 gap ownership, interruption, recovery or acquisition provenance; keep the original v1 capture.");
            string problem = capture.Validate();
            if (problem != null)
            {
                throw new ValidationError("Unified capture invalid: " + problem);
            }

            bool segmented = false;
            foreach (DigitalGroup group in capture.Digital)
            {
                if (group.SegmentStarts != null && group.SegmentStarts.Length > 0)
                {
                    segmented = true;
                }
            }
            long payloadLength = 0;
            foreach (AnalogChannel channel in capture.Analog)
            {
                payloadLength += 8L * channel.Samples.Length;
            }
            foreach (DigitalGroup group in capture.Digital)
            {
                payloadLength += 4L * group.Words.Length;
                if (segmented && group.SegmentStarts != null)
                {
                    payloadLength += 4L * group.SegmentStarts.Length;
                }
            }
            if (payloadLength > MaxUnifiedPayloadBytes)
            {
                throw new ValidationError("Unified capture payload exceeds the "
                    + MaxUnifiedPayloadBytes + "-byte ceiling.");
            }
            var payload = new byte[payloadLength];
            int offset = 0;
            foreach (AnalogChannel channel in capture.Analog)
            {
                byte[] block = ToLittleEndianBytes(channel.Samples);
                Buffer.BlockCopy(block, 0, payload, offset, block.Length);
                offset += block.Length;
            }
            foreach (DigitalGroup group in capture.Digital)
            {
                byte[] block = WordsToLittleEndianBytes(group.Words);
                Buffer.BlockCopy(block, 0, payload, offset, block.Length);
                offset += block.Length;
            }
            if (segmented)
            {
                foreach (DigitalGroup group in capture.Digital)
                {
                    CaptureSegments.Write(group.SegmentStarts, payload, ref offset);
                }
            }

            var header = new Dictionary<string, object>
            {
                { "schema_version", segmented ? SegmentedUnifiedSchemaVersion : UnifiedSchemaVersion },
                { "created_utc", capture.CreatedUtc.ToUniversalTime().ToString("o") },
                { "source_type", capture.SourceType ?? "" },
                { "source_params", capture.SourceParams ?? new Dictionary<string, object>() }
            };
            if (capture.TriggerDescription != null)
            {
                header["trigger"] = capture.TriggerDescription;
            }
            if (!string.IsNullOrEmpty(capture.Notes))
            {
                header["notes"] = capture.Notes;
            }
            var analogList = new List<object>();
            foreach (AnalogChannel channel in capture.Analog)
            {
                analogList.Add(new Dictionary<string, object>
                {
                    { "name", channel.Name },
                    { "sample_count", (long)channel.Samples.Length },
                    { "sample_rate", channel.SampleRateHz },
                    { "probe_scale", channel.ProbeScale },
                    { "unit", channel.Unit }
                });
            }
            header["analog"] = analogList;
            var digitalList = new List<object>();
            foreach (DigitalGroup group in capture.Digital)
            {
                var descriptor = new Dictionary<string, object>
                {
                    { "name", group.Name },
                    { "lane_count", group.LaneCount },
                    { "sample_count", (long)group.Words.Length },
                    { "sample_rate", group.SampleRateHz }
                };
                if (segmented)
                {
                    descriptor["segment_count"] = group.SegmentStarts == null ? 0 : group.SegmentStarts.Length;
                }
                digitalList.Add(descriptor);
            }
            header["digital"] = digitalList;
            if (capture.Annotations != null && capture.Annotations.Count > 0)
            {
                // Data-integrity rule: marks must lie inside the real capture
                // span — the longest block duration is the honest span.
                string annotationError = capture.Annotations.Validate(capture.DurationSeconds);
                if (annotationError != null)
                {
                    throw new ValidationError("Capture annotations invalid: " + annotationError);
                }
                header["annotations"] = capture.Annotations.ToDict();
            }
            if (capture.Events.Count > 0)
            {
                header["events"] = EventsToObjects(capture.Events);
            }
            header["checksum_fn"] = "fnv1a64";
            header["payload_checksum"] = Fnv1a64Hex(payload);

            byte[] headerBytes = new UTF8Encoding(false).GetBytes(Json.Write(header));
            string outputPath = createNew ? path : path + ".tmp";
            FileMode mode = createNew ? FileMode.CreateNew : FileMode.Create;
            using (var stream = new FileStream(outputPath, mode, FileAccess.Write, FileShare.None))
            {
                stream.Write(Encoding.ASCII.GetBytes(Magic), 0, Magic.Length);
                byte[] lenBytes = BitConverter.GetBytes(headerBytes.Length);
                stream.Write(lenBytes, 0, 4);
                stream.Write(headerBytes, 0, headerBytes.Length);
                stream.Write(payload, 0, payload.Length);
            }
            if (!createNew) MoveAtomically(outputPath, path);
        }

        // ------------------------------------------------------------------
        // Load (v2, with transparent v1)
        // ------------------------------------------------------------------
        /// <summary>
        /// Load schema v2/v3 natively, or transparently wrap a v1 analog
        /// capture. Unknown schemas are refused.
        /// </summary>
        public static UnifiedCapture LoadUnified(string path)
        {
            return LoadUnifiedCore(path, false);
        }

        /// <summary>Load for the MSO file view, also refusing malformed unit
        /// or probe-scale descriptor types on the analog channels it displays.
        /// Missing legacy fields still default to V and 1; header integrity is
        /// not authenticated. Other consumers retain LoadUnified behavior.</summary>
        public static UnifiedCapture LoadUnifiedForMixedCapture(string path)
        {
            return LoadUnifiedCore(path, true);
        }

        private static void ValidateMsoAnalogDescriptor(IDictionary<string, object> entry)
        {
            object value;
            if (entry.TryGetValue("unit", out value) && !(value is string))
                throw Corrupt("MSO analog unit must be a string when present; keep the original capture");
            if (entry.TryGetValue("probe_scale", out value)
                && !(value is int || value is long || value is double || value is decimal))
                throw Corrupt("MSO analog probe_scale must be a number when present; keep the original capture");
        }

        private static UnifiedCapture LoadUnifiedCore(string path, bool strictMsoAnalogDescriptors)
        {
            return LoadUnifiedCore(path, strictMsoAnalogDescriptors, CancellationToken.None);
        }

        /// <summary>R705l (LA storage audit M9, second half): the unified
        /// loader streams too.
        ///
        /// M9 named this file alongside LaSessionFile: "CaptureFile.
        /// LoadUnifiedCore: File.ReadAllBytes at :239 loads up to
        /// MaxUnifiedPayloadBytes = 1 GiB plus the header in one shot, then
        /// per-channel/per-group Extract allocations on top." R705k did the
        /// session loader; this is the other half.
        ///
        /// It also makes an older comment TRUE. R81 wrote, of the load
        /// ceiling, that "a file past it refuses BEFORE the checksum walk,
        /// never in the allocator" -- but File.ReadAllBytes had already
        /// allocated the whole file by then, so an oversized file was fully
        /// materialised and only then refused. Now only the header is read
        /// before that check, so the refusal really does happen outside the
        /// allocator, at exactly the same point in the sequence.
        ///
        /// The payload is walked TWICE, not once, and that is deliberate.
        /// Hashing while extracting would save a pass but would move the
        /// checksum comparison after the descriptor validation, so a file
        /// that is both damaged and mis-declared would start reporting a
        /// different error than it reports today. The order of validation
        /// is law here: every check fires where it always did, with the
        /// message it always had. Two sequential passes over a file the OS
        /// has just cached is a cheap price for that, and for a peak that
        /// drops by the whole payload.</summary>
        private static UnifiedCapture LoadUnifiedCore(string path, bool strictMsoAnalogDescriptors,
            CancellationToken token)
        {
            if (string.IsNullOrEmpty(path)) throw new ArgumentNullException("path");
            token.ThrowIfCancellationRequested();

            int lengthOffset = Magic.Length;
            int headerOffset = Magic.Length + 4;

            // `all` holds magic + length + header ONLY. Every index into it
            // below still means what it meant; what is gone is the payload
            // that used to sit behind them.
            byte[] all;
            long fileLength;
            using (FileStream probe = OpenSharedRead(path))
            {
                fileLength = probe.Length;
                if (fileLength < headerOffset) throw Corrupt("file too small for header");
                var head = new byte[headerOffset];
                if (ReadFill(probe, head, 0, headerOffset, token) != headerOffset)
                {
                    throw Corrupt("file too small for header");
                }
                if (!StartsWithMagic(head)) throw Corrupt("bad magic");

                int declared = BitConverter.ToInt32(head, lengthOffset);
                if (declared <= 0 || declared > 1024 * 1024)
                {
                    throw Corrupt("implausible header length: " + declared);
                }
                if (fileLength - headerOffset - declared < 0)
                {
                    throw Corrupt("file is shorter than its header declares");
                }
                all = new byte[headerOffset + declared];
                Buffer.BlockCopy(head, 0, all, 0, headerOffset);
                if (ReadFill(probe, all, headerOffset, declared, token) != declared)
                {
                    throw Corrupt("file is shorter than its header declares");
                }
            }

            int headerLength = BitConverter.ToInt32(all, lengthOffset);
            long payloadLength = fileLength - headerOffset - headerLength;

            string headerJson = new UTF8Encoding(false).GetString(all, headerOffset, headerLength);
            object parsed = Json.Read(headerJson);
            var header = parsed as IDictionary<string, object>;
            if (header == null) throw Corrupt("header is not a JSON object");

            int version = Dicts.AsInt(header, "schema_version", 0);
            if (version == SchemaVersion)
            {
                return UnifiedCapture.FromAnalog(Load(path));   // v1: transparent
            }
            if (version != UnifiedSchemaVersion && version != SegmentedUnifiedSchemaVersion)
            {
                throw new InvalidDataException("Unsupported .enfcap schema version: " + version
                    + " (this build reads v1, v2 and v3).");
            }
            bool segmented = version == SegmentedUnifiedSchemaVersion;

            string checksumFn = Dicts.AsString(header, "checksum_fn", "");
            if (checksumFn != "fnv1a64") throw Corrupt("unknown checksum function: " + checksumFn);
            // R81 (S17a4-02, his V2 audit): the load-side ceiling — the
            // save side always had it; a file past it refuses BEFORE the
            // checksum walk, never in the allocator.
            if (payloadLength > MaxUnifiedPayloadBytes)
            {
                throw Corrupt("payload exceeds the load ceiling: " + payloadLength
                    + " bytes (max " + MaxUnifiedPayloadBytes + ").");
            }
            string storedChecksum = Dicts.AsString(header, "payload_checksum", "");
            // R81 (S17a4-02): the checksum runs over the FILE BYTES IN
            // PLACE — the whole-payload Extract copy is gone (~4x peak
            // -> ~2x + a transient per-channel block).
            //
            // R705l: "in place" now means "where they lie ON DISK". This is
            // pass 1 of two; it holds one 64 KiB chunk, not the payload, and
            // it fires at the same point in the sequence as before, so a
            // damaged file still reports a damaged file before any
            // descriptor is believed.
            if (Fnv1a64HexStreamed(path, headerOffset + headerLength, payloadLength, token)
                != storedChecksum.ToUpperInvariant())
            {
                throw Corrupt("payload checksum mismatch — file is damaged");
            }

            var capture = new UnifiedCapture();
            capture.SourceType = Dicts.AsString(header, "source_type", "");
            capture.SourceParams = Dicts.Get(header, "source_params") as Dictionary<string, object>
                                   ?? new Dictionary<string, object>();
            capture.TriggerDescription = Dicts.Get(header, "trigger") as string;
            capture.Notes = Dicts.Get(header, "notes") as string;
            string created = Dicts.AsString(header, "created_utc", "");
            DateTime createdUtc;
            if (!DateTime.TryParse(created, CultureInfo.InvariantCulture,
                                   DateTimeStyles.RoundtripKind, out createdUtc))
            {
                createdUtc = default(DateTime);   // honest: unknown, never invented
            }
            capture.CreatedUtc = createdUtc;

            // R81 (S17a4-02, his V2 audit): VALIDATE BEFORE ALLOCATE.
            // Pass 1 walks the descriptors, accumulates the declared
            // length in LONG arithmetic and refuses — the ceiling first,
            // then the mismatch — BEFORE one sample byte is touched. The
            // old law interleaved the walk with the extraction: the
            // per-channel Extract ran `8 * count` as an INT multiply
            // (overflowing past 268M samples: 600M declared -> a ~505 MB
            // allocation and only THEN the bounds death; 300M -> a
            // negative size) and `new double[count]` came BEFORE the
            // length check at the end — a corrupt or malicious header
            // walked straight into OutOfMemoryException.
            long expectedLength = 0;
            var analogEntries = new List<IDictionary<string, object>>();
            IEnumerable analogRaw = Dicts.Get(header, "analog") as IEnumerable;
            if (analogRaw != null)
            {
                foreach (object item in analogRaw)
                {
                    var entry = item as IDictionary<string, object>;
                    if (entry == null) throw Corrupt("analog channel descriptor is not an object");
                    if (strictMsoAnalogDescriptors && analogEntries.Count < Enf.OcsFFT.Core.Signals.MixedCapture.MaxAnalogChannels)
                        ValidateMsoAnalogDescriptor(entry);
                    int count = segmented ? CaptureSegments.RequiredSampleCount(entry, "sample_count")
                        : Dicts.AsInt(entry, "sample_count", -1);
                    if (count < 0) throw Corrupt("analog channel declares a negative sample count");
                    expectedLength += 8L * count;
                    analogEntries.Add(entry);
                }
            }
            var digitalEntries = new List<IDictionary<string, object>>();
            IEnumerable digitalRaw = Dicts.Get(header, "digital") as IEnumerable;
            if (digitalRaw != null)
            {
                foreach (object item in digitalRaw)
                {
                    var entry = item as IDictionary<string, object>;
                    if (entry == null) throw Corrupt("digital group descriptor is not an object");
                    int count = segmented ? CaptureSegments.RequiredSampleCount(entry, "sample_count")
                        : Dicts.AsInt(entry, "sample_count", -1);
                    if (count < 0) throw Corrupt("digital group declares a negative sample count");
                    expectedLength += 4L * count;
                    if (segmented)
                    {
                        expectedLength += 4L * CaptureSegments.RequiredCount(entry, count);
                    }
                    digitalEntries.Add(entry);
                }
            }
            if (expectedLength > MaxUnifiedPayloadBytes)
            {
                throw Corrupt("declared payload exceeds the load ceiling: descriptors declare "
                    + expectedLength + " bytes (max " + MaxUnifiedPayloadBytes + ").");
            }
            if (expectedLength != payloadLength)
            {
                throw Corrupt("payload length mismatch: descriptors declare " + expectedLength
                    + " bytes, file holds " + payloadLength);
            }

            // Pass 2: the extraction — the counts are validated against
            // the ceiling now, so the int block lengths cannot overflow.
            //
            // R705l: the payload is consumed STRICTLY IN ORDER -- analog
            // channels, then digital groups, then the segment tails, with
            // `offset` only ever advancing. That is exactly the shape a
            // single sequential stream serves, so each block is now read
            // from the file at the point it is needed and released when the
            // channel that owns it has been built, instead of every block
            // being a window into one resident copy of the file.
            int payloadBase = headerOffset + headerLength;
            int offset = 0;
            using (FileStream payload = OpenSharedRead(path))
            {
                payload.Seek(payloadBase, SeekOrigin.Begin);
                foreach (IDictionary<string, object> entry in analogEntries)
                {
                    int count = Dicts.AsInt(entry, "sample_count", -1);
                    var channel = new AnalogChannel
                    {
                        Name = Dicts.AsString(entry, "name", ""),
                        SampleRateHz = Dicts.AsDouble(entry, "sample_rate", 0.0),
                        ProbeScale = Dicts.AsDouble(entry, "probe_scale", 1.0),
                        Unit = Dicts.AsString(entry, "unit", "V")
                    };
                    byte[] block = ReadPayloadBlock(payload, 8 * count, token);
                    channel.Samples = FromLittleEndianBytes(block, count);
                    capture.Analog.Add(channel);
                    offset += 8 * count;
                }
                foreach (IDictionary<string, object> entry in digitalEntries)
                {
                    int count = Dicts.AsInt(entry, "sample_count", -1);
                    var group = new DigitalGroup
                    {
                        Name = Dicts.AsString(entry, "name", ""),
                        LaneCount = Dicts.AsInt(entry, "lane_count", 0),
                        SampleRateHz = Dicts.AsDouble(entry, "sample_rate", 0.0)
                    };
                    byte[] block = ReadPayloadBlock(payload, 4 * count, token);
                    group.Words = WordsFromLittleEndianBytes(block, count);
                    capture.Digital.Add(group);
                    offset += 4 * count;
                }
                if (segmented)
                {
                    for (int i = 0; i < digitalEntries.Count; i++)
                    {
                        DigitalGroup group = capture.Digital[i];
                        int count = CaptureSegments.RequiredCount(digitalEntries[i], group.Words.Length);
                        // Read from the checksum-verified payload, in the
                        // same order and at the same place as before -- the
                        // stream is already sitting at payloadBase + offset,
                        // so the seam block is rebased to its own start.
                        byte[] block = ReadPayloadBlock(payload, 4 * count, token);
                        int absolute = 0;
                        group.SegmentStarts = CaptureSegments.Read(block, ref absolute, count, group.Words.Length);
                        offset += 4 * count;
                    }
                }

                // R705l: `offset` used to be the index that located every
                // block inside the resident file. Streaming made the stream
                // position do that job, which would have left this variable
                // written and never read -- dead surface. It is kept as the
                // invariant it can now prove instead: the sequential reads
                // must have consumed EXACTLY the bytes the descriptors
                // declared and the checksum covered. The buffered version
                // got this for free by indexing; a streaming one can drift,
                // so it says so.
                if (offset != payloadLength || payload.Position != payloadBase + payloadLength)
                {
                    throw Corrupt("payload walk ended at " + offset + " of " + payloadLength
                        + " bytes — the descriptors and the stream disagree");
                }
            }

            capture.Annotations = CaptureAnnotations.FromDict(Dicts.Get(header, "annotations"));
            foreach (CaptureEvent entry in EventsFromObjects(Dicts.Get(header, "events")))
            {
                capture.Events.Add(entry);
            }

            string modelProblem = capture.Validate();
            if (modelProblem != null)
            {
                throw Corrupt("loaded model is inconsistent: " + modelProblem);
            }
            return capture;
        }

        // ------------------------------------------------------------------
        // Helpers (v2-private)
        // ------------------------------------------------------------------
        private static byte[] WordsToLittleEndianBytes(uint[] words)
        {
            byte[] bytes = new byte[words.Length * 4];
            Buffer.BlockCopy(words, 0, bytes, 0, bytes.Length);
            if (!BitConverter.IsLittleEndian)
            {
                for (int i = 0; i < bytes.Length; i += 4)
                {
                    byte swap = bytes[i];
                    bytes[i] = bytes[i + 3];
                    bytes[i + 3] = swap;
                    swap = bytes[i + 1];
                    bytes[i + 1] = bytes[i + 2];
                    bytes[i + 2] = swap;
                }
            }
            return bytes;
        }

        /// <summary>R81 (S17a4-02): the checksum over the file bytes IN
        /// PLACE — offset + count, never a payload copy. The verdict is
        /// byte-identical to the single-argument form.</summary>
        private static string Fnv1a64Hex(byte[] data, int offset, int count)
        {
            ulong hash = 0xcbf29ce484222325UL;
            for (int i = 0; i < count; i++)
            {
                hash ^= data[offset + i];
                hash *= 0x100000001b3UL;
            }
            return hash.ToString("X16", CultureInfo.InvariantCulture);
        }

        /// <summary>R705l: FNV-1a over a window of the FILE, read in 64 KiB
        /// chunks. Same basis, same prime, same byte order as the in-memory
        /// overload -- it has to be, or a file this build wrote would fail
        /// to load in it, which is what mirror_r705l proves over every
        /// built file.</summary>
        private static string Fnv1a64HexStreamed(string path, long start, long length,
            CancellationToken token)
        {
            unchecked
            {
                ulong hash = 14695981039346656037UL;
                using (FileStream stream = OpenSharedRead(path))
                {
                    stream.Seek(start, SeekOrigin.Begin);
                    var chunk = new byte[UnifiedChunkBytes];
                    long done = 0;
                    while (done < length)
                    {
                        long remaining = length - done;
                        int want = remaining < chunk.Length ? (int)remaining : chunk.Length;
                        if (ReadFill(stream, chunk, 0, want, token) != want)
                        {
                            throw Corrupt("file ended inside the payload");
                        }
                        for (int i = 0; i < want; i++)
                        {
                            hash ^= chunk[i];
                            hash *= 1099511628211UL;
                        }
                        done += want;
                    }
                }
                return hash.ToString("X16", CultureInfo.InvariantCulture);
            }
        }

        /// <summary>Read exactly one block, or refuse. A short read treated
        /// as end-of-file is how a streaming loader silently truncates a
        /// channel, so it throws the same corruption this file throws for
        /// any other truncation.</summary>
        private static byte[] ReadPayloadBlock(Stream stream, int length, CancellationToken token)
        {
            var block = new byte[length];
            if (ReadFill(stream, block, 0, length, token) != length)
            {
                throw Corrupt("file ended inside the payload");
            }
            return block;
        }

        /// <summary>64 KiB, the chunk CaptureFile.LoadCore and
        /// LaSessionFile already stream in.</summary>
        private const int UnifiedChunkBytes = 64 * 1024;

        private static uint[] WordsFromLittleEndianBytes(byte[] bytes, int count)
        {
            var words = new uint[count];
            Buffer.BlockCopy(bytes, 0, words, 0, count * 4);
            if (!BitConverter.IsLittleEndian)
            {
                for (int i = 0; i < count; i++)
                {
                    words[i] = (words[i] << 24) | ((words[i] & 0x00FF0000u) >> 8)
                             | ((words[i] & 0x0000FF00u) << 8) | (words[i] >> 24);
                }
            }
            return words;
        }

        private static List<object> EventsToObjects(List<CaptureEvent> events)
        {
            var list = new List<object>();
            foreach (CaptureEvent entry in events)
            {
                var record = new Dictionary<string, object>
                {
                    { "t", entry.TimeSeconds },
                    { "kind", entry.Kind },
                    { "source", entry.Source ?? "" },
                    { "label", entry.Label ?? "" },
                    { "lane", entry.Lane },
                    { "channel", entry.Channel }
                };
                if (entry.EndSeconds.HasValue)
                {
                    record["end"] = entry.EndSeconds.Value;   // R98 span events — additive key
                }
                if (!string.IsNullOrEmpty(entry.FrameGroup))
                {
                    record["frame_group"] = entry.FrameGroup; // optional observed transaction identity
                }
                list.Add(record);
            }
            return list;
        }

        /// <summary>Defensive parse: entries without a valid time/kind are SKIPPED
        /// (the CaptureAnnotations pattern — one bad row never kills a file).</summary>
        private static List<CaptureEvent> EventsFromObjects(object raw)
        {
            var result = new List<CaptureEvent>();
            IEnumerable list = raw as IEnumerable;
            if (list == null) return result;
            foreach (object item in list)
            {
                var entry = item as IDictionary<string, object>;
                if (entry == null) continue;
                double time = Dicts.AsDouble(entry, "t", -1.0);
                string kind = Dicts.AsString(entry, "kind", "");
                if (double.IsNaN(time) || time < 0.0 || string.IsNullOrWhiteSpace(kind)) continue;
                double end = Dicts.AsDouble(entry, "end", double.NaN);
                result.Add(new CaptureEvent
                {
                    TimeSeconds = time,
                    EndSeconds = double.IsNaN(end) ? (double?)null : end,
                    Kind = kind,
                    Source = Dicts.AsString(entry, "source", ""),
                    Label = Dicts.AsString(entry, "label", ""),
                    FrameGroup = Dicts.AsString(entry, "frame_group", null),
                    Lane = Dicts.AsInt(entry, "lane", -1),
                    Channel = Dicts.AsInt(entry, "channel", -1)
                });
            }
            return result;
        }
    }
}
