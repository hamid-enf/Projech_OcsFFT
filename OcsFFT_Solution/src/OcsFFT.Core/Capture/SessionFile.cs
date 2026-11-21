// =====================================================================
// ENF OcsFFT — Core / Capture / SessionFile.cs
// ---------------------------------------------------------------------------
// Epoch 1.6 (R107): the .enfsession container — "load -> restore
// everything" (roadmap 1.6): the captures (embed, never link — a session
// is one portable file), the workbench CONFIG (an opaque string->scalar
// dictionary the App fills; Core carries it, never interprets it), the
// analysis RESULTS (typed measurement rows), and per-capture ANNOTATIONS
// (the CaptureAnnotations model, re-validated on save AND load).
//
// The layout is the .enfcap house style (schema v1):
//   0        8     ASCII magic "ENFSESS1" (the trailing digit = schema)
//   8        4     header length, little-endian int
//   12       ...   JSON header (UTF-8): name, created_utc, app_tag,
//                  captures[] { label, sample_rate, created_utc,
//                    channel_names[], channel_counts[], trigger_index,
//                    annotations{} }, config{}, results[],
//                  checksum_fn "fnv1a64", payload_checksum
//   ...      ...   payload: every channel's doubles, little-endian,
//                  captures in order, channels in order
//
// Integrity (the v1 rules carry over): the checksum covers the WHOLE
// payload — one flipped byte is caught; exact length validation (the
// counts must sum to the payload); strict loads — any inconsistency
// throws InvalidDataException, never a silent partial restore; atomic
// save (".tmp" then move — a crash never leaves half a session); the
// model is re-validated on every load (belt and braces).
//
// Bound: MaxSessionSamples = 50,000,000 doubles (400 MB payload) —
// documented, enforced on BOTH save and load.
// =====================================================================

using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;

namespace Enf.OcsFFT.Core.Capture
{
    /// <summary>One measurement row in a session (typed, small, honest).</summary>
    public sealed class SessionResult
    {
        public string Name;
        public string Channel;
        public double Value;
        public string Unit;
        /// <summary>null = not a pass/fail row (informational only).</summary>
        public bool? Pass;
    }

    /// <summary>One embedded capture: multi-channel analog, trigger offset
    /// (-1 = none), optional annotations.</summary>
    public sealed class SessionCapture
    {
        public string Label = "";
        public double SampleRateHz;
        public DateTime CreatedUtc = DateTime.UtcNow;
        /// <summary>Null -> defaults to CH1..CHn on save.</summary>
        public string[] ChannelNames;
        /// <summary>1..N channels; a channel needs >= 1 sample (channels may
        /// differ in length — e.g. a tail channel that exhausted early).</summary>
        public double[][] Channels;
        /// <summary>Global offset of the trigger sample, or -1.</summary>
        public int TriggerIndex = -1;
        /// <summary>Optional time offset between the first raw sample of a
        /// decimation group and its centre. Zero for legacy/undecimated
        /// captures; never infer it from a later run's settings.</summary>
        public double GroupCenterSeconds;
        public CaptureAnnotations Annotations;
    }

    /// <summary>The whole workbench state.</summary>
    public sealed class SessionDocument
    {
        public string Name = "";
        public DateTime CreatedUtc = DateTime.UtcNow;
        /// <summary>Build tag of the writing app (provenance, never parsed).</summary>
        public string AppTag = "";
        public List<SessionCapture> Captures = new List<SessionCapture>();
        /// <summary>Opaque UI settings (string -> JSON scalar). Core carries,
        /// the App interprets. Unknown keys are preserved through round-trips.</summary>
        public Dictionary<string, object> Config = new Dictionary<string, object>();
        public List<SessionResult> Results = new List<SessionResult>();
    }

    public static class SessionFile
    {
        public const string Magic = "ENFSESS1";   // 8 bytes, schema 1
        public const int SchemaVersion = 1;
        public const long MaxSessionSamples = 50 * 1000 * 1000;   // 400 MB payload ceiling
        private const long MaxHeaderBytes = 8L * 1024 * 1024;
        // R98 (S17a3-04): the ONE slice the container allocates for its
        // payload traffic — 8192 doubles = 64 KB, under the large-object
        // heap threshold. Save and Load both ride it.
        private const int SliceDoubles = 8192;

        // ------------------------------------------------------------------
        // Save (validates everything, writes atomically)
        // ------------------------------------------------------------------
        public static void Save(string path, SessionDocument document)
        {
            if (string.IsNullOrEmpty(path)) throw new ArgumentNullException("path");
            if (document == null) throw new ArgumentNullException("document");
            if (document.Captures == null) throw new ArgumentException("Session captures list is null.");
            if (document.Config == null) throw new ArgumentException("Session config dictionary is null.");
            if (document.Results == null) throw new ArgumentException("Session results list is null.");

            long total = 0;
            var captureHeaders = new List<object>();
            foreach (SessionCapture capture in document.Captures)
            {
                ValidateCapture(capture);
                int channels = capture.Channels.Length;
                string[] names = capture.ChannelNames;
                if (names == null)
                {
                    names = new string[channels];
                    for (int ch = 0; ch < channels; ch++)
                    {
                        names[ch] = "CH" + (ch + 1).ToString(CultureInfo.InvariantCulture);
                    }
                }
                var counts = new List<object>();
                for (int ch = 0; ch < channels; ch++)
                {
                    counts.Add((long)capture.Channels[ch].Length);
                    total += capture.Channels[ch].Length;
                }
                if (total > MaxSessionSamples)
                {
                    throw new ArgumentException("Session payload exceeds "
                        + MaxSessionSamples.ToString(CultureInfo.InvariantCulture) + " samples.");
                }
                var header = new Dictionary<string, object>
                {
                    { "label", capture.Label ?? "" },
                    { "sample_rate", capture.SampleRateHz },
                    { "created_utc", capture.CreatedUtc.ToUniversalTime().ToString("o") },
                    { "channel_names", new List<string>(names) },
                    { "channel_counts", counts },
                    { "trigger_index", (long)capture.TriggerIndex }
                };
                // Optional schema-1 extension: preserve old session bytes
                // exactly for an undecimated capture (or a legacy reader).
                if (capture.GroupCenterSeconds != 0)
                    header["group_center_seconds"] = capture.GroupCenterSeconds;
                if (capture.Annotations != null && capture.Annotations.Count > 0)
                {
                    // Data-integrity rule: annotations must lie inside the
                    // capture span — refuse to write marks that point nowhere.
                    long longest = 0;
                    for (int ch = 0; ch < channels; ch++)
                    {
                        if (capture.Channels[ch].Length > longest) longest = capture.Channels[ch].Length;
                    }
                    string annError = capture.Annotations.Validate(
                        (double)longest / capture.SampleRateHz);
                    if (annError != null)
                    {
                        throw new ArgumentException("Session capture annotations invalid: " + annError);
                    }
                    header["annotations"] = capture.Annotations.ToDict();
                }
                captureHeaders.Add(header);
            }

            // R98 (S17a3-04, his V2 audit): the save's OWN allocations
            // were TWO full copies of the payload beyond the document —
            // every channel was copied into a RETAINED chunks list
            // (ToLittleEndianBytes) and then the chunks were assembled
            // into one giant payload array (400 MB + 400 MB at the
            // 50M-sample ceiling). THE LAW: one 64 KB slice buffer, two
            // passes over the document the caller already owns — pass 1
            // hashes the slices (the checksum must be known before the
            // header is written), pass 2 writes them. The file is
            // byte-identical to the old assembler's (the mirror proves
            // it); the peak beyond the document is one buffer.
            ulong checksum = 14695981039346656037UL;
            byte[] slice = new byte[SliceDoubles * 8];
            foreach (SessionCapture hashCapture in document.Captures)
            {
                foreach (double[] channel in hashCapture.Channels)
                {
                    for (int offset = 0; offset < channel.Length; offset += SliceDoubles)
                    {
                        int count = Math.Min(channel.Length - offset, SliceDoubles);
                        Buffer.BlockCopy(channel, offset * 8, slice, 0, count * 8);
                        checksum = Fnv1a64(checksum, slice, count * 8);
                    }
                }
            }

            var root = new Dictionary<string, object>
            {
                { "schema_version", SchemaVersion },
                { "name", document.Name ?? "" },
                { "created_utc", document.CreatedUtc.ToUniversalTime().ToString("o") },
                { "app_tag", document.AppTag ?? "" },
                { "captures", captureHeaders },
                { "config", new Dictionary<string, object>(document.Config) },
                { "results", ResultsToList(document.Results) },
                { "checksum_fn", "fnv1a64" },
                { "payload_checksum", Fnv1a64Hex(checksum) }
            };
            byte[] headerBytes = new UTF8Encoding(false).GetBytes(Json.Write(root));

            using (var stream = new FileStream(path + ".tmp", FileMode.Create, FileAccess.Write))
            {
                stream.Write(Encoding.ASCII.GetBytes(Magic), 0, Magic.Length);
                byte[] lenBytes = BitConverter.GetBytes(headerBytes.Length);
                stream.Write(lenBytes, 0, 4);
                stream.Write(headerBytes, 0, headerBytes.Length);
                foreach (SessionCapture writeCapture in document.Captures)
                {
                    foreach (double[] channel in writeCapture.Channels)
                    {
                        for (int offset = 0; offset < channel.Length; offset += SliceDoubles)
                        {
                            int count = Math.Min(channel.Length - offset, SliceDoubles);
                            Buffer.BlockCopy(channel, offset * 8, slice, 0, count * 8);
                            stream.Write(slice, 0, count * 8);
                        }
                    }
                }
            }
            MoveAtomically(path + ".tmp", path);
        }

        // ------------------------------------------------------------------
        // Load (strict: any inconsistency throws InvalidDataException)
        // ------------------------------------------------------------------
        public static SessionDocument Load(string path)
        {
            if (string.IsNullOrEmpty(path)) throw new ArgumentNullException("path");
            // R98 (S17a3-04, his V2 audit): the old load pulled the WHOLE
            // file into memory (File.ReadAllBytes), copied the payload out
            // of it for the checksum (a second full copy) and only then
            // carved the channels — 3x the file alive at once (1.2 GB on
            // the ceiling). THE LAW: stream it — the 8-byte magic, the
            // length, the header, then every channel straight through one
            // 64 KB slice into its final array, the checksum riding the
            // same slices. Strict load keeps its exact contract: any
            // inconsistency throws InvalidDataException; the checksum is
            // verified once the last slice has been read — nothing
            // partial ever escapes.
            using (var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read))
                {
                int headerOffset = Magic.Length + 4;
                if (stream.Length < headerOffset + 8) throw Corrupt("file too small for header + payload");
                byte[] magicBytes = new byte[Magic.Length];
                ReadExactly(stream, magicBytes, Magic.Length);
                if (!StartsWithMagic(magicBytes)) throw Corrupt("bad magic");
                byte[] lenBytes = new byte[4];
                ReadExactly(stream, lenBytes, 4);

                int headerLength = BitConverter.ToInt32(lenBytes, 0);
                if (headerLength <= 0 || headerLength > MaxHeaderBytes)
                {
                    throw Corrupt("implausible header length: " + headerLength);
                }
                long payloadLength = stream.Length - headerOffset - headerLength;
                if (payloadLength < 0 || payloadLength % 8 != 0)
                {
                    throw Corrupt("payload length is not a multiple of 8");
                }
                long totalSamples = payloadLength / 8;
                if (totalSamples > MaxSessionSamples)
                {
                    throw Corrupt("payload exceeds the session sample ceiling");
                }

                byte[] headerBytes = new byte[headerLength];
                ReadExactly(stream, headerBytes, headerLength);
                string headerJson = new UTF8Encoding(false).GetString(headerBytes, 0, headerLength);
                object parsed = Json.Read(headerJson);
                var root = parsed as Dictionary<string, object>;
                if (root == null) throw Corrupt("header is not a JSON object");

                int version = Dicts.AsInt(root, "schema_version", 0);
                if (version != SchemaVersion)
                {
                    throw Corrupt("Unsupported .enfsession schema version: " + version + ".");
                }

                string stored = Dicts.AsString(root, "payload_checksum", "");
                if (string.IsNullOrEmpty(stored) || Dicts.AsString(root, "checksum_fn", "") != "fnv1a64")
                {
                    throw Corrupt("checksum declaration missing");
                }

                var document = new SessionDocument
                {
                    Name = Dicts.AsString(root, "name", ""),
                    AppTag = Dicts.AsString(root, "app_tag", ""),
                    CreatedUtc = ParseTimestamp(Dicts.AsString(root, "created_utc", ""))
                };

                ulong checksum = 14695981039346656037UL;
                byte[] slice = new byte[SliceDoubles * 8];

                // ---- captures -------------------------------------------------
                object capturesRaw;
                if (!root.TryGetValue("captures", out capturesRaw) || capturesRaw == null)
                {
                    throw Corrupt("session has no captures key");
                }
                var captureList = capturesRaw as System.Collections.IEnumerable;
                if (captureList == null) throw Corrupt("captures is not a list");
                long consumed = 0;
                foreach (object entryRaw in captureList)
                {
                    var entry = entryRaw as Dictionary<string, object>;
                    if (entry == null) throw Corrupt("capture entry is not an object");
                    var capture = new SessionCapture
                    {
                        Label = Dicts.AsString(entry, "label", ""),
                        SampleRateHz = Dicts.AsDouble(entry, "sample_rate", 0.0),
                        CreatedUtc = ParseTimestamp(Dicts.AsString(entry, "created_utc", "")),
                        TriggerIndex = Dicts.AsInt(entry, "trigger_index", -1)
                    };
                    if (double.IsNaN(capture.SampleRateHz) || double.IsInfinity(capture.SampleRateHz) || capture.SampleRateHz <= 0) throw Corrupt("capture sample rate must be positive and finite");
                    object centreRaw;
                    if (entry.TryGetValue("group_center_seconds", out centreRaw))
                    {
                        if (!(centreRaw is double) && !(centreRaw is int) && !(centreRaw is long))
                            throw Corrupt("group centre must be a number");
                        capture.GroupCenterSeconds = Dicts.AsDouble(entry, "group_center_seconds", 0.0);
                        if (!ValidGroupCenter(capture.GroupCenterSeconds, capture.SampleRateHz))
                            throw Corrupt("group centre must be finite and within half a sample period");
                    }

                    object countsRaw;
                    if (!entry.TryGetValue("channel_counts", out countsRaw)) throw Corrupt("channel_counts missing");
                    var countsList = countsRaw as System.Collections.IEnumerable;
                    if (countsList == null) throw Corrupt("channel_counts is not a list");
                    var counts = new List<int>();
                    foreach (object countRaw in countsList)
                    {
                        // JSON may parse an integer as int, long or double.
                        // A cast to int truncated 2.5 to 2 and wrapped a
                        // long such as 4294967298 to 2, letting a modified
                        // header pass the payload checksum as a different
                        // (but plausible) capture. Validate BEFORE casting.
                        counts.Add(CheckedChannelCount(countRaw));
                    }
                    if (counts.Count < 1) throw Corrupt("capture needs at least one channel");

                    object namesRaw;
                    string[] names = null;
                    if (entry.TryGetValue("channel_names", out namesRaw) && namesRaw != null)
                    {
                        var namesList = namesRaw as System.Collections.IEnumerable;
                        if (namesList != null)
                        {
                            var temp = new List<string>();
                            foreach (object nameRaw in namesList)
                            {
                                temp.Add(nameRaw == null ? "" : nameRaw.ToString());
                            }
                            if (temp.Count == counts.Count) names = temp.ToArray();
                        }
                    }
                    if (names == null)
                    {
                        names = new string[counts.Count];
                        for (int ch = 0; ch < names.Length; ch++)
                        {
                            names[ch] = "CH" + (ch + 1).ToString(CultureInfo.InvariantCulture);
                        }
                    }
                    capture.ChannelNames = names;

                    int longest = 0;
                    capture.Channels = new double[counts.Count][];
                    for (int ch = 0; ch < counts.Count; ch++)
                    {
                        int count = counts[ch];
                        if (consumed + count > totalSamples)
                        {
                            throw Corrupt("channel counts exceed the payload");
                        }
                        var channel = new double[count];
                        int copiedBytes = 0;
                        while (copiedBytes < count * 8)
                        {
                            int want = Math.Min(slice.Length, count * 8 - copiedBytes);
                            int got = ReadUpTo(stream, slice, want);
                            if (got <= 0) throw Corrupt("payload truncated");
                            Buffer.BlockCopy(slice, 0, channel, copiedBytes, got);
                            checksum = Fnv1a64(checksum, slice, got);
                            copiedBytes += got;
                        }
                        capture.Channels[ch] = channel;
                        consumed += count;
                        if (count > longest) longest = count;
                    }
                    if (capture.TriggerIndex < -1 || capture.TriggerIndex >= longest)
                    {
                        throw Corrupt("trigger index outside the capture");
                    }
                    object annotationsRaw;
                    if (entry.TryGetValue("annotations", out annotationsRaw) && annotationsRaw != null)
                    {
                        capture.Annotations = CaptureAnnotations.FromDict(annotationsRaw);
                    }
                    document.Captures.Add(capture);
                }
                if (consumed != totalSamples)
                {
                    throw Corrupt("channel counts do not sum to the payload ("
                        + consumed + " vs " + totalSamples + ")");
                }
                if (Fnv1a64Hex(checksum) != stored.ToUpperInvariant())
                {
                    throw Corrupt("payload checksum mismatch — file is damaged");
                }

                // ---- config ---------------------------------------------------
                object configRaw;
                if (root.TryGetValue("config", out configRaw) && configRaw is Dictionary<string, object>)
                {
                    foreach (var pair in (Dictionary<string, object>)configRaw)
                    {
                        document.Config[pair.Key] = pair.Value;
                    }
                }

                // ---- results --------------------------------------------------
                object resultsRaw;
                if (root.TryGetValue("results", out resultsRaw) && resultsRaw != null)
                {
                    var resultsList = resultsRaw as System.Collections.IEnumerable;
                    if (resultsList != null)
                    {
                        foreach (object rowRaw in resultsList)
                        {
                            var row = rowRaw as Dictionary<string, object>;
                            if (row == null) throw Corrupt("result row is not an object");
                            // R94 (S17a3-03): the null/absent numeric reads NaN
                            // (the S17a-01 law) — "not measurable" survives the
                            // round trip instead of silently becoming 0.0.
                            object rawValue;
                            double resultValue = double.NaN;
                            if (row.TryGetValue("value", out rawValue) && rawValue != null)
                            {
                                resultValue = Dicts.AsDouble(row, "value", double.NaN);
                            }
                            var result = new SessionResult
                            {
                                Name = Dicts.AsString(row, "name", ""),
                                Channel = Dicts.AsString(row, "channel", ""),
                                Value = resultValue,
                                Unit = Dicts.AsString(row, "unit", "")
                            };
                            if (row.ContainsKey("pass") && row["pass"] is bool)
                            {
                                result.Pass = (bool)row["pass"];
                            }
                            document.Results.Add(result);
                        }
                    }
                }
                return document;
            }
        }

        // ------------------------------------------------------------------
        // helpers (private per class, the standing rule)
        // ------------------------------------------------------------------
        private static bool ValidGroupCenter(double centre, double rate)
        {
            // A boxcar's centroid lies in the first half of its output
            // period. Reject foreign/nonfinite metadata, not the samples.
            return !double.IsNaN(centre) && !double.IsInfinity(centre)
                && centre >= 0 && centre <= 0.5 / rate;
        }

        private static int CheckedChannelCount(object raw)
        {
            long count;
            if (raw is int) count = (int)raw;
            else if (raw is long) count = (long)raw;
            else if (raw is double)
            {
                double value = (double)raw;
                if (double.IsNaN(value) || double.IsInfinity(value)
                    || value < 1 || value > int.MaxValue || value != Math.Truncate(value))
                    throw Corrupt("channel count must be a positive whole number within Int32");
                count = (long)value;
            }
            else throw Corrupt("channel count is not a number");
            if (count < 1 || count > int.MaxValue)
                throw Corrupt("channel count must be a positive whole number within Int32");
            return (int)count;
        }

        private static void ValidateCapture(SessionCapture capture)
        {
            if (capture == null) throw new ArgumentException("Session capture is null.");
            if (capture.Channels == null || capture.Channels.Length == 0)
            {
                throw new ArgumentException("A session capture needs at least one channel.");
            }
            foreach (double[] channel in capture.Channels)
            {
                if (channel == null || channel.Length == 0)
                {
                    throw new ArgumentException("Every channel of a session capture needs at least one sample.");
                }
            }
            if (double.IsNaN(capture.SampleRateHz) || double.IsInfinity(capture.SampleRateHz) || capture.SampleRateHz <= 0)
            {
                throw new ArgumentException("Session capture sample rate must be positive and finite.");
            }
            if (!ValidGroupCenter(capture.GroupCenterSeconds, capture.SampleRateHz))
                throw new ArgumentException("Session group centre must be finite and within half a sample period.");
            int longest = 0;
            foreach (double[] channel in capture.Channels)
            {
                if (channel.Length > longest) longest = channel.Length;
            }
            if (capture.TriggerIndex < -1 || capture.TriggerIndex >= longest)
            {
                throw new ArgumentException("Trigger index is outside the capture.");
            }
            if (capture.ChannelNames != null && capture.ChannelNames.Length != capture.Channels.Length)
            {
                throw new ArgumentException("Channel names must match the channel count.");
            }
        }

        private static List<object> ResultsToList(List<SessionResult> results)
        {
            var list = new List<object>();
            foreach (SessionResult result in results)
            {
                if (result == null) throw new ArgumentException("Session result is null.");
                // R94 (S17a3-03, his catch, chained with S11-08) + R99 (the
                // first real bench): the old shape THREW on a non-finite
                // value — one poisoned RunningMeasurements (Vpp/mean/rms
                // ride the document unfiltered) killed the WHOLE session
                // save, every capture with it. THE LAW (the S17a-01 null
                // law): the row is never dropped and the save never dies.
                // NaN — "not measurable" — is written as null, the only
                // standard-JSON spelling; the reader maps it back to NaN.
                // +/-Inf are MEASURABLE infinities (a railed signal), not
                // absences: they ride the repo Json's OWN non-standard
                // literals (Infinity / -Infinity — the writer's own
                // dialect, round-tripped by the reader's sentinel bridge)
                // and come back as themselves. The bench caught the first
                // spelling nulling Inf too — the reload read NaN.
                object valueToken = double.IsNaN(result.Value)
                    ? null
                    : (object)result.Value;
                var row = new Dictionary<string, object>
                {
                    { "name", result.Name ?? "" },
                    { "channel", result.Channel ?? "" },
                    { "value", valueToken },
                    { "unit", result.Unit ?? "" }
                };
                if (result.Pass.HasValue)
                {
                    row["pass"] = result.Pass.Value;
                }
                list.Add(row);
            }
            return list;
        }

        private static DateTime ParseTimestamp(string text)
        {
            DateTime value;
            if (DateTime.TryParse(text, CultureInfo.InvariantCulture,
                DateTimeStyles.RoundtripKind, out value))
            {
                return value;
            }
            throw Corrupt("timestamp is not ISO-8601: " + text);
        }

        private static bool StartsWithMagic(byte[] file)
        {
            if (file.Length < Magic.Length) return false;
            for (int i = 0; i < Magic.Length; i++)
            {
                if (file[i] != (byte)Magic[i]) return false;
            }
            return true;
        }

        // R98 (S17a3-04): the checksum accumulates over the SLICES — the
        // same FNV-1a-64 stream as over the whole payload (the mirror
        // proves the identity at random boundaries), computed without
        // ever holding the payload.
        private static ulong Fnv1a64(ulong hash, byte[] data, int length)
        {
            unchecked
            {
                for (int i = 0; i < length; i++)
                {
                    hash ^= data[i];
                    hash *= 1099511628211UL;
                }
                return hash;
            }
        }

        private static string Fnv1a64Hex(ulong hash)
        {
            return hash.ToString("X16", CultureInfo.InvariantCulture);
        }

        private static void ReadExactly(Stream stream, byte[] buffer, int length)
        {
            int read = 0;
            while (read < length)
            {
                int n = stream.Read(buffer, read, length - read);
                if (n <= 0) throw Corrupt("file truncated before the payload");
                read += n;
            }
        }

        private static int ReadUpTo(Stream stream, byte[] buffer, int length)
        {
            int read = 0;
            while (read < length)
            {
                int n = stream.Read(buffer, read, length - read);
                if (n <= 0) break;
                read += n;
            }
            return read;
        }

        private static void MoveAtomically(string from, string to)
        {
            // R80 (S17a3-01, his V2 audit): the save is ATOMIC or the old file
            // stays. The old Delete+Move had a window between the two
            // where a crash/antivirus/lock lost BOTH files (the old
            // session deleted, the new one stranded as .tmp). The law is
            // CaptureFile's: File.Replace — one swap on the same volume
            // (the .tmp rides the same directory), no delete window.
            if (File.Exists(to))
            {
                File.Replace(from, to, null);
            }
            else
            {
                File.Move(from, to);
            }
        }

        private static Exception Corrupt(string message)
        {
            return new InvalidDataException("Session file is corrupt: " + message);
        }
    }
}
