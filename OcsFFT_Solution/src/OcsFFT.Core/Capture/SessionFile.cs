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
            var payloadChunks = new List<byte[]>();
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
                    payloadChunks.Add(ToLittleEndianBytes(capture.Channels[ch]));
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

            var payload = new byte[total * 8];
            long offset = 0;
            foreach (byte[] chunk in payloadChunks)
            {
                Buffer.BlockCopy(chunk, 0, payload, (int)offset, chunk.Length);
                offset += chunk.Length;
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
                { "payload_checksum", Fnv1a64Hex(payload) }
            };
            byte[] headerBytes = new UTF8Encoding(false).GetBytes(Json.Write(root));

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
        public static SessionDocument Load(string path)
        {
            if (string.IsNullOrEmpty(path)) throw new ArgumentNullException("path");
            byte[] all = File.ReadAllBytes(path);

            int lengthOffset = Magic.Length;
            int headerOffset = Magic.Length + 4;
            if (all.Length < headerOffset + 8) throw Corrupt("file too small for header + payload");
            if (!StartsWithMagic(all)) throw Corrupt("bad magic");

            int headerLength = BitConverter.ToInt32(all, lengthOffset);
            if (headerLength <= 0 || headerLength > MaxHeaderBytes)
            {
                throw Corrupt("implausible header length: " + headerLength);
            }
            long payloadLength = (long)all.Length - headerOffset - headerLength;
            if (payloadLength < 0 || payloadLength % 8 != 0)
            {
                throw Corrupt("payload length is not a multiple of 8");
            }
            long totalSamples = payloadLength / 8;
            if (totalSamples > MaxSessionSamples)
            {
                throw Corrupt("payload exceeds the session sample ceiling");
            }

            string headerJson = new UTF8Encoding(false).GetString(all, headerOffset, headerLength);
            object parsed = Json.Read(headerJson);
            var root = parsed as Dictionary<string, object>;
            if (root == null) throw Corrupt("header is not a JSON object");

            int version = Dicts.AsInt(root, "schema_version", 0);
            if (version != SchemaVersion)
            {
                throw Corrupt("Unsupported .enfsession schema version: " + version + ".");
            }

            var payload = new byte[payloadLength];
            Buffer.BlockCopy(all, headerOffset + headerLength, payload, 0, (int)payloadLength);
            string stored = Dicts.AsString(root, "payload_checksum", "");
            if (string.IsNullOrEmpty(stored) || Dicts.AsString(root, "checksum_fn", "") != "fnv1a64")
            {
                throw Corrupt("checksum declaration missing");
            }
            if (Fnv1a64Hex(payload) != stored.ToUpperInvariant())
            {
                throw Corrupt("payload checksum mismatch — file is damaged");
            }

            var document = new SessionDocument
            {
                Name = Dicts.AsString(root, "name", ""),
                AppTag = Dicts.AsString(root, "app_tag", ""),
                CreatedUtc = ParseTimestamp(Dicts.AsString(root, "created_utc", ""))
            };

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

                object countsRaw;
                if (!entry.TryGetValue("channel_counts", out countsRaw)) throw Corrupt("channel_counts missing");
                var countsList = countsRaw as System.Collections.IEnumerable;
                if (countsList == null) throw Corrupt("channel_counts is not a list");
                var counts = new List<int>();
                foreach (object countRaw in countsList)
                {
                    int count;
                    if (countRaw is double) count = (int)(double)countRaw;
                    else if (countRaw is int) count = (int)countRaw;
                    else if (countRaw is long) count = (int)(long)countRaw;
                    else throw Corrupt("channel count is not a number");
                    if (count < 1) throw Corrupt("channel count must be >= 1");
                    counts.Add(count);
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
                    Buffer.BlockCopy(payload, (int)(consumed * 8), channel, 0, count * 8);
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

        // ------------------------------------------------------------------
        // helpers (private per class, the standing rule)
        // ------------------------------------------------------------------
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
                // R94 (S17a3-03, his catch, chained with S11-08): the old
                // shape THREW on a non-finite value — one poisoned
                // RunningMeasurements (Vpp/mean/rms ride the document
                // unfiltered) killed the WHOLE session save, every capture
                // with it. THE LAW (the S17a-01 null law): the row is
                // never dropped and the save never dies — a non-finite
                // value is written as null, the only standard-JSON
                // spelling of "not measurable"; the reader maps it back to
                // NaN. The row survives so the reload can NAME the failed
                // measurement instead of hiding it.
                object valueToken = double.IsNaN(result.Value) || double.IsInfinity(result.Value)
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

        private static byte[] ToLittleEndianBytes(double[] samples)
        {
            var bytes = new byte[samples.Length * 8];
            Buffer.BlockCopy(samples, 0, bytes, 0, bytes.Length);   // x86/x64: already LE
            return bytes;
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
