// =====================================================================
// ENF OcsFFT — Core / Capture / CaptureSegments.cs
// ---------------------------------------------------------------------------
// Digital capture discontinuities are sample indices, not durations.  A
// boundary means that samples on its two sides must not be joined; it does
// not reconstruct the amount of missing time.  Segmented container versions
// store these indices as little-endian uint32s in the checksummed payload.
// =====================================================================

using System;
using System.Collections.Generic;
using System.IO;

namespace Enf.OcsFFT.Core.Capture
{
    internal static class CaptureSegments
    {
        /// <summary>Validate the strict [1, sampleCount) increasing contract.</summary>
        public static string Validate(int[] starts, int sampleCount)
        {
            if (starts == null) return null;
            int previous = 0;
            for (int i = 0; i < starts.Length; i++)
            {
                int index = starts[i];
                if (index <= previous || index >= sampleCount)
                {
                    return "Segment starts must be strictly increasing sample indices in [1, sample count).";
                }
                previous = index;
            }
            return null;
        }

        /// <summary>Strict positive integer length, used by new schemas.
        /// Do not silently round a malformed JSON float or parse a string.</summary>
        public static int RequiredSampleCount(IDictionary<string, object> entry, string key)
        {
            object raw;
            if (entry == null || !entry.TryGetValue(key, out raw)
                || (!(raw is int) && !(raw is long)))
            {
                throw new InvalidDataException("Segmented capture is missing an integer " + key + ".");
            }
            long value = raw is int ? (int)raw : (long)raw;
            if (value <= 0 || value > int.MaxValue)
            {
                throw new InvalidDataException("Segmented capture has an invalid " + key + ".");
            }
            return (int)value;
        }

        /// <summary>A segmented descriptor requires a real integer count,
        /// never a missing field, rounded float, string, or Boolean.</summary>
        public static int RequiredCount(IDictionary<string, object> entry, int sampleCount)
        {
            object raw;
            if (entry == null || !entry.TryGetValue("segment_count", out raw)
                || (!(raw is int) && !(raw is long)))
            {
                throw new InvalidDataException("Segmented capture is missing an integer segment_count.");
            }
            long value = raw is int ? (int)raw : (long)raw;
            if (value < 0 || value >= sampleCount || value > int.MaxValue)
            {
                throw new InvalidDataException("Segment count is outside the digital sample range.");
            }
            return (int)value;
        }

        /// <summary>Write already-validated indices in portable little-endian order.</summary>
        public static void Write(int[] starts, byte[] payload, ref int offset)
        {
            if (starts == null) return;
            foreach (int index in starts)
            {
                payload[offset++] = (byte)index;
                payload[offset++] = (byte)(index >> 8);
                payload[offset++] = (byte)(index >> 16);
                payload[offset++] = (byte)(index >> 24);
            }
        }

        /// <summary>Read and validate indices after the file checksum and
        /// declared byte budget have been verified.</summary>
        public static int[] Read(byte[] payload, ref int offset, int count, int sampleCount)
        {
            var starts = new int[count];
            for (int i = 0; i < count; i++)
            {
                uint value = (uint)payload[offset] | ((uint)payload[offset + 1] << 8)
                    | ((uint)payload[offset + 2] << 16) | ((uint)payload[offset + 3] << 24);
                offset += 4;
                if (value > int.MaxValue)
                {
                    throw new InvalidDataException("Segment start exceeds the sample index range.");
                }
                starts[i] = (int)value;
            }
            string problem = Validate(starts, sampleCount);
            if (problem != null) throw new InvalidDataException(problem);
            return starts;
        }
    }
}
