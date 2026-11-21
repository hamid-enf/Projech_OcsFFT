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
using System.Threading;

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

            // Hash the exact on-disk little-endian payload in bounded chunks,
            // then write those same chunks. Do not allocate a 200–400 MB
            // duplicate payload on top of the record just to save it.
            string checksum = ProcessPayload(document, null);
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
                { "payload_checksum", checksum }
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
                if (ProcessPayload(document, stream) != checksum)
                    throw new InvalidOperationException("LA session words or boundaries changed while saving; the old file remains intact.");
            }
            MoveAtomically(path + ".tmp", path);
        }

        /// <summary>Visit words and seam indices in the same portable order
        /// as v1/v2. Hashing and writing share this implementation so a
        /// streaming save is byte-compatible with older .enfla readers.</summary>
        private static string ProcessPayload(LaSessionDocument doc, Stream stream)
        {
            byte[] chunk = new byte[PayloadChunkBytes];
            ulong hash = Fnv1a64Seed;
            for (int at = 0; at < doc.Words.Length; )
            {
                int take = Math.Min(chunk.Length / 4, doc.Words.Length - at);
                int bytes = take * 4;
                Buffer.BlockCopy(doc.Words, at * 4, chunk, 0, bytes);
                if (!BitConverter.IsLittleEndian)
                    for (int i = 0; i < bytes; i += 4) Array.Reverse(chunk, i, 4);
                hash = Fnv1a64Step(hash, chunk, 0, bytes);
                if (stream != null) stream.Write(chunk, 0, bytes);
                at += take;
            }
            int[] seams = doc.SegmentStarts;
            if (seams != null)
            {
                for (int at = 0; at < seams.Length; )
                {
                    int take = Math.Min(chunk.Length / 4, seams.Length - at);
                    for (int i = 0; i < take; i++)
                    {
                        int value = seams[at + i], offset = i * 4;
                        chunk[offset] = (byte)value;
                        chunk[offset + 1] = (byte)(value >> 8);
                        chunk[offset + 2] = (byte)(value >> 16);
                        chunk[offset + 3] = (byte)(value >> 24);
                    }
                    int bytes = take * 4;
                    hash = Fnv1a64Step(hash, chunk, 0, bytes);
                    if (stream != null) stream.Write(chunk, 0, bytes);
                    at += take;
                }
            }
            return hash.ToString("X16", CultureInfo.InvariantCulture);
        }

        // ------------------------------------------------------------------
        // Load (strict: any inconsistency throws InvalidDataException)
        // ------------------------------------------------------------------
        public static LaSessionDocument Load(string path)
        {
            return Load(path, CancellationToken.None);
        }

        /// <summary>R705k (LA storage audit M9): the same load, cancellable,
        /// and without holding the whole file.
        ///
        /// M9: "LaSessionFile.Load: File.ReadAllBytes materialises the whole
        /// file (about 400 MB at the 50 M-word ceiling) ... with three full
        /// passes and no CancellationToken. Contrast CaptureFile.LoadCore,
        /// which DOES stream in 64 KiB chunks with a token and hashes on the
        /// fly -- the same discipline was never applied to the LA session."
        ///
        /// R701b already removed the duplicate payload buffer, taking the
        /// peak from 400 + 400 + 200 MB to 400 + 200. This removes the other
        /// 400: the header is read on its own, then the payload streams in
        /// 64 KiB chunks straight into the uint[] that is being returned
        /// anyway, hashing as it goes. Peak becomes the words themselves
        /// plus one chunk -- about 200 MB, from 1 GB before R701b.
        ///
        /// Nothing about the FORMAT changes, and nothing about the order of
        /// validation changes: a corrupt file still fails on the same check
        /// with the same message, because every check below runs in the
        /// order it always did. The checksum is still computed over exactly
        /// the payload bytes and compared before any of them is trusted --
        /// streaming moves WHEN each byte is hashed, never WHICH.</summary>
        public static LaSessionDocument Load(string path, CancellationToken token)
        {
            if (string.IsNullOrEmpty(path)) throw new ArgumentNullException("path");
            token.ThrowIfCancellationRequested();

            int lengthOffset = Magic.Length;
            int headerOffset = Magic.Length + 4;

            // The header is small and bounded (MaxHeaderBytes), so it is read
            // whole; the payload -- the part that is hundreds of megabytes --
            // is not. `all` below holds ONLY magic + length + header, which
            // is why every existing index into it still means what it meant.
            byte[] all;
            long fileLength;
            using (var probe = new FileStream(path, FileMode.Open, FileAccess.Read,
                                              FileShare.Read, PayloadChunkBytes,
                                              FileOptions.SequentialScan))
            {
                fileLength = probe.Length;
                if (fileLength < headerOffset + 4)
                {
                    throw Corrupt("file too small for header + payload");
                }
                // R706 (his self-test, 2 failures): EXACTLY headerOffset
                // bytes -- the magic plus the 4-byte length and not one
                // byte further. This asked for `headerOffset + 4`, which
                // is the file's MINIMUM SIZE (header prefix + at least one
                // payload word, checked just above), not the size of the
                // prefix. The four extra bytes it swallowed were the first
                // four of the header JSON -- '{', newline and two spaces,
                // because Json.Write indents -- and they were then thrown
                // away, since only `headerOffset` bytes are copied into
                // `all` below, while the cursor that the next ReadExactly
                // continues from had already passed them.
                //
                // So every .enfla written by any build reached Json.Read as
                // `"schema_version": 2, ...` with no opening brace:
                // "':' is invalid after a single JSON value. LineNumber: 0 |
                // BytePositionInLine: 16" -- 16 being the colon after that
                // 16-character key. Open session was dead for every file.
                //
                // THE LESSON, in one line: a stream read is not an index.
                // R705k's proof compared buffers at offsets and never moved
                // a cursor, so it could not see this; section G of the
                // mirror now runs Save -> bytes -> Load with a real one.
                var head = new byte[headerOffset];
                ReadExactly(probe, head, 0, head.Length);
                if (!StartsWithMagic(head))
                {
                    throw Corrupt("bad magic");
                }
                int declared = BitConverter.ToInt32(head, lengthOffset);
                if (declared <= 0 || declared > MaxHeaderBytes)
                {
                    throw Corrupt("implausible header length: " + declared);
                }
                if (fileLength < (long)headerOffset + declared)
                {
                    throw Corrupt("file too small for header + payload");
                }
                all = new byte[headerOffset + declared];
                Buffer.BlockCopy(head, 0, all, 0, headerOffset);
                ReadExactly(probe, all, headerOffset, declared);
            }

            int headerLength = BitConverter.ToInt32(all, lengthOffset);
            if (headerLength <= 0 || headerLength > MaxHeaderBytes)
            {
                throw Corrupt("implausible header length: " + headerLength);
            }
            // R705k: the file's length, not the buffer's -- `all` now stops
            // at the end of the header. The arithmetic is otherwise the one
            // this loader has always done.
            long payloadLength = fileLength - headerOffset - headerLength;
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

            // R705k (M9): ONE streaming pass over the payload does what three
            // used to. Each 64 KiB chunk is hashed and then placed, so the
            // bytes are touched once and never held twice.
            //
            // The words land directly in the array this method returns; only
            // the seam tail is kept as bytes, and it is at most
            // segmentCount * 4 -- small by construction, since there is at
            // most one boundary between each pair of words and the ceiling
            // above already refused anything larger.
            var words = new uint[wordsCount];
            int wordBytes = (int)wordsCount * 4;
            var segmentTail = new byte[segmentCount * 4];
            ulong running = Fnv1a64Seed;
            using (var stream = new FileStream(path, FileMode.Open, FileAccess.Read,
                                               FileShare.Read, PayloadChunkBytes,
                                               FileOptions.SequentialScan))
            {
                stream.Seek(payloadOffset, SeekOrigin.Begin);
                var chunk = new byte[PayloadChunkBytes];
                long done = 0;
                while (done < payloadLength)
                {
                    token.ThrowIfCancellationRequested();
                    long remaining = payloadLength - done;
                    int want = remaining < chunk.Length ? (int)remaining : chunk.Length;
                    ReadExactly(stream, chunk, 0, want);
                    running = Fnv1a64Step(running, chunk, 0, want);

                    // Place this chunk: the words first, the seam tail after.
                    // A chunk can straddle the boundary between them, which is
                    // why both halves are computed from `done` rather than
                    // assumed to be chunk-aligned.
                    int intoWords = 0;
                    if (done < wordBytes)
                    {
                        long canWords = wordBytes - done;
                        intoWords = canWords < want ? (int)canWords : want;
                        Buffer.BlockCopy(chunk, 0, words, (int)done, intoWords);
                    }
                    if (intoWords < want)
                    {
                        int tailAt = (int)(done + intoWords - wordBytes);
                        Buffer.BlockCopy(chunk, intoWords, segmentTail, tailAt,
                                         want - intoWords);
                    }
                    done += want;
                }
            }
            if (running.ToString("X16", CultureInfo.InvariantCulture) != stored.ToUpperInvariant())
            {
                throw Corrupt("payload checksum mismatch — file is damaged");
            }
            if (!BitConverter.IsLittleEndian)
            {
                for (int i = 0; i < words.Length; i++)
                {
                    uint w = words[i];
                    words[i] = (w << 24) | ((w & 0x0000FF00u) << 8)
                        | ((w & 0x00FF0000u) >> 8) | (w >> 24);
                }
            }
            int segmentOffset = 0;
            int[] segmentStarts = modern
                ? CaptureSegments.Read(segmentTail, ref segmentOffset, segmentCount, (int)wordsCount)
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

        /// <summary>R705k (LA storage audit M9): FNV-1a carried ACROSS
        /// chunks, so the payload can be hashed while it streams instead of
        /// after it has all been materialised.
        ///
        /// Same constants, same byte order and the same folding step as the
        /// buffer overloads above -- it has to be, or a file written by this
        /// build would fail to load in it. mirror_r705k proves the two agree
        /// byte for byte over random payloads and every chunk boundary.</summary>
        /// <summary>Fill exactly `count` bytes or fail. A FileStream.Read may
        /// return fewer bytes than asked for; treating a short read as the end
        /// of the file is how a streaming loader silently truncates.</summary>
        private static void ReadExactly(Stream stream, byte[] into, int offset, int count)
        {
            int got = 0;
            while (got < count)
            {
                int n = stream.Read(into, offset + got, count - got);
                if (n <= 0) throw Corrupt("file ended inside the payload");
                got += n;
            }
        }

        private static ulong Fnv1a64Step(ulong hash, byte[] data, int offset, int count)
        {
            unchecked
            {
                int end = offset + count;
                for (int i = offset; i < end; i++)
                {
                    hash ^= data[i];
                    hash *= 1099511628211UL;
                }
                return hash;
            }
        }

        /// <summary>The seed the incremental hash starts from.</summary>
        private const ulong Fnv1a64Seed = 14695981039346656037UL;

        /// <summary>How much of the payload is held at once while streaming.
        /// 64 KiB is CaptureFile.LoadCore's chunk, and the point of matching
        /// it is that one number governs both loaders.</summary>
        private const int PayloadChunkBytes = 64 * 1024;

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
