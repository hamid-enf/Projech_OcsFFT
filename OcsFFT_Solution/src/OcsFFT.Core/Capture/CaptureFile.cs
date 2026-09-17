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
    /// <summary>A loaded capture: samples + provenance.</summary>
    public sealed class CaptureData
    {
        public double SampleRateHz;
        public double[] Samples;
        public DateTime CreatedUtc;
        public string SourceType;
        public Dictionary<string, object> SourceParams;
        public int SchemaVersion;

        /// <summary>
        /// Stage 3.8: optional annotations (points + regions). Written to the
        /// header only when non-empty; absent on load for pre-3.8 files.
        /// </summary>
        public CaptureAnnotations Annotations;
    }

    public static class CaptureFile
    {
        private const string Magic = "ENFCAP1";
        public const int SchemaVersion = 1;
        public const long MaxSamples = 50 * 1000 * 1000; // 400 MB payload ceiling

        // ------------------------------------------------------------------
        // Save
        // ------------------------------------------------------------------
        public static void Save(string path, CaptureData data)
        {
            if (string.IsNullOrEmpty(path)) throw new ArgumentNullException("path");
            if (data == null) throw new ArgumentNullException("data");
            if (data.Samples == null) throw new ArgumentNullException("data.Samples");
            if (data.SampleRateHz <= 0) throw new ArgumentOutOfRangeException("data.SampleRateHz");
            if (data.Samples.Length > MaxSamples) throw new ArgumentOutOfRangeException("data.Samples");

            byte[] payload = ToLittleEndianBytes(data.Samples);
            string checksum = Fnv1a64Hex(payload);

            var header = new Dictionary<string, object>
            {
                { "schema_version", SchemaVersion },
                { "sample_rate", data.SampleRateHz },
                { "sample_count", (long)data.Samples.Length },
                { "created_utc", data.CreatedUtc.ToUniversalTime().ToString("o") },
                { "source_type", data.SourceType ?? "" },
                { "source_params", data.SourceParams ?? new Dictionary<string, object>() },
                { "checksum_fn", "fnv1a64" },
                { "payload_checksum", checksum }
            };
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
            byte[] headerBytes = new UTF8Encoding(false).GetBytes(Json.Write(header));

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
        public static CaptureData Load(string path)
        {
            if (string.IsNullOrEmpty(path)) throw new ArgumentNullException("path");
            byte[] all = File.ReadAllBytes(path);

            // Layout: [7-byte magic][4-byte header length][JSON][payload].
            // The magic "ENFCAP1" is SEVEN bytes -- every offset below is
            // derived from Magic.Length so it can never drift from the
            // actual magic size again (round-17 bug: Load hardcoded 8/12
            // and read the length one byte late, corrupting every load).
            int lengthOffset = Magic.Length;
            int headerOffset = Magic.Length + 4;

            if (all.Length < headerOffset) throw Corrupt("file too small for header");
            if (!StartsWithMagic(all)) throw Corrupt("bad magic");

            int headerLength = BitConverter.ToInt32(all, lengthOffset);
            if (headerLength <= 0 || headerLength > 1024 * 1024)
                throw Corrupt("implausible header length: " + headerLength);

            long payloadLength = (long)all.Length - headerOffset - headerLength;
            if (payloadLength < 0 || payloadLength % 8 != 0)
                throw Corrupt("payload length is not a multiple of 8");

            long sampleCount = payloadLength / 8;
            if (sampleCount > MaxSamples) throw Corrupt("sample count exceeds ceiling");

            string headerJson = new UTF8Encoding(false).GetString(all, headerOffset, headerLength);
            object parsed = Json.Read(headerJson);
            var header = parsed as IDictionary<string, object>;
            if (header == null) throw Corrupt("header is not a JSON object");

            int version = Dicts.AsInt(header, "schema_version", 0);
            if (version != SchemaVersion)
                throw new InvalidDataException("Unsupported .enfcap schema version: " + version +
                                               " (this build reads v" + SchemaVersion + "; a future migration will handle this).");

            long storedCount = Dicts.AsLong(header, "sample_count", -1);
            if (storedCount != sampleCount)
                throw Corrupt("sample_count mismatch: header says " + storedCount + ", file holds " + sampleCount);

            double sampleRate = Dicts.AsDouble(header, "sample_rate", 0);
            if (sampleRate <= 0) throw Corrupt("missing or invalid sample_rate");

            string checksumFn = Dicts.AsString(header, "checksum_fn", "");
            if (checksumFn != "fnv1a64") throw Corrupt("unknown checksum function: " + checksumFn);

            string storedChecksum = Dicts.AsString(header, "payload_checksum", "");
            byte[] payload = Extract(all, headerOffset + headerLength, (int)payloadLength);
            if (Fnv1a64Hex(payload) != storedChecksum.ToUpperInvariant())
                throw Corrupt("payload checksum mismatch — file is damaged");

            string created = Dicts.AsString(header, "created_utc", "");
            DateTime createdUtc;
            if (!DateTime.TryParse(created, CultureInfo.InvariantCulture,
                                   DateTimeStyles.RoundtripKind, out createdUtc))
            {
                createdUtc = default(DateTime); // honest: unknown, never invented
            }

            return new CaptureData
            {
                SampleRateHz = sampleRate,
                Samples = FromLittleEndianBytes(payload, (int)sampleCount),
                CreatedUtc = createdUtc,
                SourceType = Dicts.AsString(header, "source_type", ""),
                SourceParams = Dicts.Get(header, "source_params") as Dictionary<string, object>
                               ?? new Dictionary<string, object>(),
                Annotations = CaptureAnnotations.FromDict(Dicts.Get(header, "annotations")),
                SchemaVersion = version
            };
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
            if (!BitConverter.IsLittleEndian) ReverseDoubles(bytes);
            return bytes;
        }

        private static double[] FromLittleEndianBytes(byte[] bytes, int sampleCount)
        {
            if (!BitConverter.IsLittleEndian) ReverseDoubles(bytes);
            double[] samples = new double[sampleCount];
            Buffer.BlockCopy(bytes, 0, samples, 0, bytes.Length);
            return samples;
        }

        private static void ReverseDoubles(byte[] bytes)
        {
            for (int i = 0; i < bytes.Length; i += 8)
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
