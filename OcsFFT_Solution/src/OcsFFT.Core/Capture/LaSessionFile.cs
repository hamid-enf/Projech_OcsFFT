// =====================================================================
// ENF OcsFFT — Core / Capture / LaSessionFile.cs
// ---------------------------------------------------------------------------
// R180 (L9, the micro-closures): the .enfla container — the LA session,
// the .enfsession house style in its digital edition. The logic analyzer
// had VCD export but no round trip; now "load -> restore everything": the
// WORDS (uint per sample, bit k = lane k), the sample rate, the lane
// count and an OPAQUE config dictionary (string -> JSON scalar — the
// decoder selection and its options; Core carries it, never interprets
// it, the same contract as SessionDocument.Config).
//
// The layout (the .enfsession shape, digital):
//   0        8     ASCII magic "ENFLAS01" (schema_version is in the header)
//   8        4     header length, little-endian int
//   12       ...   JSON header (UTF-8): schema_version, name,
//                  created_utc, app_tag, sample_rate, lane_count,
//                  words_count, config{}, checksum_fn "fnv1a64",
//                  payload_checksum
//   ...      ...   payload: the words, then (v2) the seam indices,
//                  little-endian uint32. V2 also declares segment_count
//                  and words_kind ("unfiltered" or "displayed"). Legacy
//                  readers refuse v2 rather than lose seam metadata.
//
// Integrity: the FNV-1a-64 checksum covers the WHOLE
// payload — one flipped byte is caught; words_count must match the
// payload exactly; strict loads — any inconsistency throws
// InvalidDataException, never a silent partial restore; atomic save
// (".tmp" then move); validation on BOTH ends.
//
// Bound: MaxLaWords = 50,000,000 words (200 MB of samples), enforced
// on save AND load. V2 seam indices can add almost another 200 MB.
// =====================================================================

using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;

namespace Enf.OcsFFT.Core.Capture
{
    /// <summary>One LA session: the words, the rate, the lanes, the
    /// opaque UI config.</summary>
    public sealed class LaSessionDocument
    {
        public string Name = "";
        public DateTime CreatedUtc = DateTime.UtcNow;
        /// <summary>Build tag of the writing app (provenance, never parsed).</summary>
        public string AppTag = "";
        public double SampleRateHz;
        /// <summary>1..LogicCapture.MaxLanes.</summary>
        public int LaneCount;
        /// <summary>The capture words (bit k = lane k). At least one.</summary>
        public uint[] Words;
        /// <summary>Strictly increasing sample indices of discontinuities.
        /// A boundary carries no claim about the length of missing time.</summary>
        public int[] SegmentStarts;
        /// <summary>True only when the stored words are the original,
        /// unfiltered input; old v1 sessions leave this false (unknown).</summary>
        public bool WordsAreUnfiltered;
        /// <summary>Opaque UI settings (string -> JSON scalar) — the
        /// decoder selection and options. Core carries, the App
        /// interprets. Unknown keys survive round-trips.</summary>
        public Dictionary<string, object> Config = new Dictionary<string, object>();
    }

    public static class LaSessionFile
    {
        public const string Magic = "ENFLAS01";   // 8 bytes, schema 1
        public const int SchemaVersion = 1;
        public const int SegmentedSchemaVersion = 2;
        public const long MaxLaWords = 50 * 1000 * 1000;   // 200 MB of words; seams are additional
        private const long MaxHeaderBytes = 8L * 1024 * 1024;

        // ------------------------------------------------------------------
        // Save (validates everything, writes atomically)
        // ------------------------------------------------------------------
        public static void Save(string path, LaSessionDocument document)
        {
            if (string.IsNullOrEmpty(path)) throw new ArgumentNullException("path");
            if (document == null) throw new ArgumentNullException("document");
            if (document.Words == null || document.Words.Length == 0)
            {
                throw new ArgumentException("An LA session needs at least one word.");
            }
            if (document.Words.Length > MaxLaWords)
            {
                throw new ArgumentException("LA session payload exceeds "
                    + MaxLaWords.ToString(CultureInfo.InvariantCulture) + " words.");
            }
            if (double.IsNaN(document.SampleRateHz) || double.IsInfinity(document.SampleRateHz) || document.SampleRateHz <= 0)
            {
                throw new ArgumentException("LA session sample rate must be > 0.");
            }
            if (document.LaneCount < 1 || document.LaneCount > Signals.LogicCapture.MaxLanes)
            {
                throw new ArgumentException("LA session lane count must be 1.."
                    + Signals.LogicCapture.MaxLanes + ".");
            }
            if (document.Config == null)
            {
                throw new ArgumentException("LA session config dictionary is null.");
            }
            string segmentProblem = CaptureSegments.Validate(document.SegmentStarts, document.Words.Length);
            if (segmentProblem != null) throw new ArgumentException(segmentProblem);
            int segmentCount = document.SegmentStarts == null ? 0 : document.SegmentStarts.Length;
            bool modern = document.WordsAreUnfiltered || segmentCount > 0;

            // R97 (S17a4-04, his catch): the words ARE little-endian 4-byte
            // groups on every supported platform — Buffer.BlockCopy, ONE
            // call, byte-identical to the old per-word loop (which minted
            // a short-lived 4-byte array per word: 50M words = 50M
            // objects per save).
            int wordsBytes = document.Words.Length * 4;
            byte[] payload = new byte[wordsBytes + segmentCount * 4];
            Buffer.BlockCopy(document.Words, 0, payload, 0, wordsBytes);
            if (!BitConverter.IsLittleEndian)
            {
                for (int i = 0; i < wordsBytes; i += 4) Array.Reverse(payload, i, 4);
            }
            int segmentOffset = wordsBytes;
            CaptureSegments.Write(document.SegmentStarts, payload, ref segmentOffset);

            var root = new Dictionary<string, object>
            {
                { "schema_version", modern ? SegmentedSchemaVersion : SchemaVersion },
                { "name", document.Name ?? "" },
                { "created_utc", document.CreatedUtc.ToUniversalTime().ToString("o") },
                { "app_tag", document.AppTag ?? "" },
                { "sample_rate", document.SampleRateHz },
                { "lane_count", (long)document.LaneCount },
                { "words_count", (long)document.Words.Length },
                { "config", new Dictionary<string, object>(document.Config) },
                { "checksum_fn", "fnv1a64" },
                { "payload_checksum", Fnv1a64Hex(payload) }
            };
            if (modern)
            {
                root["segment_count"] = segmentCount;
                root["words_kind"] = document.WordsAreUnfiltered ? "unfiltered" : "displayed";
            }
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
        public static LaSessionDocument Load(string path)
        {
            if (string.IsNullOrEmpty(path)) throw new ArgumentNullException("path");
            byte[] all = File.ReadAllBytes(path);

            int lengthOffset = Magic.Length;
            int headerOffset = Magic.Length + 4;
            if (all.Length < headerOffset + 4)
            {
                throw Corrupt("file too small for header + payload");
            }
            if (!StartsWithMagic(all))
            {
                throw Corrupt("bad magic");
            }

            int headerLength = BitConverter.ToInt32(all, lengthOffset);
            if (headerLength <= 0 || headerLength > MaxHeaderBytes)
            {
                throw Corrupt("implausible header length: " + headerLength);
            }
            long payloadLength = (long)all.Length - headerOffset - headerLength;
            if (payloadLength < 0 || payloadLength % 4 != 0)
            {
                throw Corrupt("payload length is not a multiple of 4");
            }
            // At most one boundary between each pair of words. Check a
            // combined upper bound before copying payload or allocating arrays;
            // exact word/seam counts are verified from the header below.
            if (payloadLength / 4 > MaxLaWords * 2 - 1)
            {
                throw Corrupt("payload exceeds the LA session word and boundary ceiling");
            }

            string headerJson = new UTF8Encoding(false).GetString(all, headerOffset, headerLength);
            object parsed = Json.Read(headerJson);
            var root = parsed as Dictionary<string, object>;
            if (root == null) throw Corrupt("header is not a JSON object");

            int version = Dicts.AsInt(root, "schema_version", 0);
            if (version != SchemaVersion && version != SegmentedSchemaVersion)
            {
                throw Corrupt("Unsupported .enfla schema version: " + version + ".");
            }
            bool modern = version == SegmentedSchemaVersion;
            long wordsCount = modern ? CaptureSegments.RequiredSampleCount(root, "words_count")
                : Dicts.AsLong(root, "words_count", -1);
            if (wordsCount <= 0 || wordsCount > MaxLaWords)
            {
                throw Corrupt("words_count is outside the LA session word ceiling");
            }
            int segmentCount = modern ? CaptureSegments.RequiredCount(root, (int)wordsCount) : 0;
            if ((wordsCount + segmentCount) * 4L != payloadLength)
            {
                throw Corrupt("payload does not match words_count and segment_count");
            }
            bool wordsAreUnfiltered = false;
            if (modern)
            {
                object kindRaw;
                if (!root.TryGetValue("words_kind", out kindRaw) || !(kindRaw is string)
                    || ((string)kindRaw != "unfiltered" && (string)kindRaw != "displayed"))
                {
                    throw Corrupt("segmented session requires a valid words_kind");
                }
                wordsAreUnfiltered = (string)kindRaw == "unfiltered";
            }

            // R701b (LA storage audit M9): the payload is READ IN PLACE.
            //
            // This used to copy the payload out of `all` into a second
            // byte[] of the same size, purely so the checksum and the two
            // readers below could start from index 0. At the shipped
            // ceiling -- MaxLaWords is 50 000 000 words, so the payload
            // reaches about 400 MB -- that copy is 400 MB of duplicate
            // bytes and a full extra pass, on top of the whole-file read
            // that already holds them. Peak went 400 + 400 + 200 MB.
            //
            // Every consumer can take an offset instead: the checksum has
            // an (offset, count) overload, Buffer.BlockCopy takes a source
            // offset, and CaptureSegments.Read already threads `ref int
            // offset` through the array it is given. The unified loader
            // next door has worked this way since it was written
            // (CaptureFile.Unified.cs hashes with
            // Fnv1a64Hex(all, headerOffset + headerLength, ...)); the LA
            // session loader simply never inherited the discipline.
            //
            // Validation order is deliberately unchanged -- a corrupt file
            // still fails on the same check with the same message.
            int payloadOffset = headerOffset + headerLength;
            string stored = Dicts.AsString(root, "payload_checksum", "");
            if (string.IsNullOrEmpty(stored)
                || Dicts.AsString(root, "checksum_fn", "") != "fnv1a64")
            {
                throw Corrupt("checksum declaration missing");
            }
            if (Fnv1a64Hex(all, payloadOffset, (int)payloadLength) != stored.ToUpperInvariant())
            {
                throw Corrupt("payload checksum mismatch — file is damaged");
            }

            int lanes = Dicts.AsInt(root, "lane_count", 0);
            if (lanes < 1 || lanes > Signals.LogicCapture.MaxLanes)
            {
                throw Corrupt("lane count must be 1.."
                    + Signals.LogicCapture.MaxLanes + ".");
            }
            double rate = Dicts.AsDouble(root, "sample_rate", 0.0);
            if (double.IsNaN(rate) || double.IsInfinity(rate) || rate <= 0)
            {
                throw Corrupt("sample rate must be finite and > 0.");
            }

            var words = new uint[wordsCount];
            Buffer.BlockCopy(all, payloadOffset, words, 0, (int)wordsCount * 4);
            if (!BitConverter.IsLittleEndian)
            {
                for (int i = 0; i < words.Length; i++)
                {
                    uint w = words[i];
                    words[i] = (w << 24) | ((w & 0x0000FF00u) << 8)
                        | ((w & 0x00FF0000u) >> 8) | (w >> 24);
                }
            }
            int segmentOffset = payloadOffset + (int)wordsCount * 4;
            int[] segmentStarts = modern
                ? CaptureSegments.Read(all, ref segmentOffset, segmentCount, (int)wordsCount)
                : null;

            var config = new Dictionary<string, object>();
            object configRaw;
            if (root.TryGetValue("config", out configRaw) && configRaw != null)
            {
                var configDict = configRaw as Dictionary<string, object>;
                if (configDict != null)
                {
                    foreach (KeyValuePair<string, object> entry in configDict)
                    {
                        config[entry.Key] = entry.Value;
                    }
                }
            }

            // R97 (S17a4-04, his catch): the stored created_utc was WRITTEN
            // by Save but never READ — Load minted DateTime.UtcNow and the
            // session's birth time was REWRITTEN on every load (a
            // load->save cycle DRIFTED the file). THE LAW: the stored
            // "o"-format instant parses back (RoundtripKind) and the
            // document keeps its OWN birth time; a pre-law file without
            // the key (or an unparseable one) falls back to now — compat,
            // honest, never thrown.
            DateTime createdUtc = DateTime.UtcNow;
            object createdRaw;
            if (root.TryGetValue("created_utc", out createdRaw) && createdRaw != null)
            {
                DateTime parsedCreatedUtc;
                if (DateTime.TryParse(Dicts.AsString(root, "created_utc", ""),
                    System.Globalization.CultureInfo.InvariantCulture,
                    System.Globalization.DateTimeStyles.RoundtripKind, out parsedCreatedUtc))
                {
                    createdUtc = parsedCreatedUtc.ToUniversalTime();
                }
            }
            return new LaSessionDocument
            {
                Name = Dicts.AsString(root, "name", ""),
                AppTag = Dicts.AsString(root, "app_tag", ""),
                CreatedUtc = createdUtc,
                SampleRateHz = rate,
                LaneCount = lanes,
                Words = words,
                SegmentStarts = segmentStarts,
                WordsAreUnfiltered = wordsAreUnfiltered,
                Config = config
            };
        }

        // ------------------------------------------------------------------
        // helpers (the SessionFile twins)
        // ------------------------------------------------------------------
        private static bool StartsWithMagic(byte[] data)
        {
            if (data.Length < Magic.Length) return false;
            for (int i = 0; i < Magic.Length; i++)
            {
                if (data[i] != (byte)Magic[i]) return false;
            }
            return true;
        }

        private static string Fnv1a64Hex(byte[] data)
        {
            return Fnv1a64Hex(data, 0, data.Length);
        }

        /// <summary>R701b: FNV-1a over a WINDOW of a buffer.
        ///
        /// Same function, same bytes, same order -- it exists so the loader
        /// can hash the payload where it already lies instead of copying
        /// it out first (LA storage audit M9). The whole-array overload
        /// above now forwards here, so there is one implementation and the
        /// two cannot drift apart.</summary>
        private static string Fnv1a64Hex(byte[] data, int offset, int count)
        {
            unchecked
            {
                ulong hash = 14695981039346656037UL;
                int end = offset + count;
                for (int i = offset; i < end; i++)
                {
                    hash ^= data[i];
                    hash *= 1099511628211UL;
                }
                return hash.ToString("X16", CultureInfo.InvariantCulture);
            }
        }

        private static void MoveAtomically(string from, string to)
        {
            // R80 (S17a3-01/S17a4-04, his V2 audit): the save is ATOMIC or the old file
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
            return new InvalidDataException("The .enfla session is corrupt: " + message);
        }
    }
}
