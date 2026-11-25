// =====================================================================
// ENF OcsFFT — Core / Capture / MatExport.cs
// ---------------------------------------------------------------------------
// R126 (Epoch 3.5): the MATLAB MAT-file writer (Level 5, uncompressed).
// The layout is the scipy.io.savemat byte-for-byte twin (verified against
// scipy in the sandbox BEFORE this file was written — the payload for
// {"samples": [1,2,3], "sample_rate": 1000} is byte-identical):
//
//   128-byte header: text padded with spaces to 116, 8 zero bytes
//                    (subsystem), 0x00 0x01, 'I', 'M' (little-endian).
//   Then one miMATRIX element (type 14) per variable, in order:
//     array flags  miUINT32 (6), 8 bytes: class 6 = double
//     dimensions   miINT32  (5), 8 bytes: 1 x N
//     name         miINT8   (1), ASCII, padded to an 8-byte boundary
//     data         miDOUBLE (9), N little-endian doubles, padded
//   Every element's data is padded to an 8-byte boundary (the spec).
//
// Honest scope (v1): doubles only (samples/rates/origins). MATLAB lands
// via this file; strings and structs are a deliberate non-goal.
//
// R102 (S17a3-07, his V2 line-by-line report — «نام متغیر و حافظه»):
//   * THE NAME LAW: a variable name must be a VALID MATLAB IDENTIFIER —
//     starts with a letter, continues letters/digits/underscore, length
//     1..63. The old arm checked ASCII only: "ch 1"/"0x"/"a-b" wrote
//     silently and MATLAB's load() RENAMED them (the user's script
//     breaks); a name past 63 (namelengthmax) is SILENTLY TRUNCATED —
//     two long names sharing the 63-char prefix COLLIDE and one variable
//     overwrites the other on load: data loss dressed as an export. The
//     writer names the rule and refuses.
//   * THE MEMORY LAW (the R98 streaming idiom): the old write held THREE
//     payload-proportional copies per export (the matrix body buffer +
//     body.ToArray(), the full LittleEndian image of every double[], and
//     the final stream.ToArray()) plus the MemoryStream's doubling churn.
//     Now: the exact file size is COMPUTED before the first byte (the
//     layout is deterministic), the stream is born full-size, elements
//     stream IN PLACE through ONE shared 64 KiB scratch (8192 doubles —
//     under the LOH threshold), and Save() writes straight to the
//     FileStream — zero payload-proportional buffers alive. Bytes()
//     keeps exactly ONE copy: the byte[] contract's own.
// =====================================================================

using System;
using System.Collections.Generic;
using System.IO;
using System.Text;

namespace Enf.OcsFFT.Core.Capture
{
    /// <summary>Writes MATLAB Level-5 MAT files (uncompressed, doubles).</summary>
    public static class MatExport
    {
        private const int MiInt8 = 1;
        private const int MiInt32 = 5;
        private const int MiUint32 = 6;
        private const int MiDouble = 9;
        private const int MiMatrix = 14;

        /// <summary>R102: the shared LE scratch — 8192 doubles = 64 KiB,
        /// under the LOH threshold; one allocation per export, reused by
        /// every variable's data element.</summary>
        private const int ScratchDoubles = 8192;

        /// <summary>The deterministic header (no date — same input,
        /// byte-identical file).</summary>
        private const string HeaderText = "MATLAB 5.0 MAT-file, ENF Instrument Studio";

        /// <summary>Build the complete .mat bytes for the variables, in
        /// dictionary order (each becomes a 1xN double matrix).</summary>
        public static byte[] Bytes(IDictionary<string, double[]> variables)
        {
            Validate(variables);   // R102: every refusal lands BEFORE the first byte
            long size = ExactSize(variables);
            if (size > int.MaxValue)
            {
                // the honest bound: a byte[] contract cannot exceed the
                // array ceiling — name it instead of dying in ToArray
                throw new ArgumentException("The variable set exceeds the 2 GiB byte[] ceiling — export fewer or smaller channels.");
            }
            using (var stream = new MemoryStream((int)size))   // R102: born FULL-SIZE — zero growth events
            {
                WriteTo(stream, variables);
                return stream.ToArray();   // the byte[] contract's single inherent copy
            }
        }

        /// <summary>Write the .mat file (R102: STREAMED to the FileStream —
        /// zero payload-proportional buffers alive; still a plain
        /// sequential write, not atomic — the file is regenerable).</summary>
        public static void Save(string path, IDictionary<string, double[]> variables)
        {
            if (string.IsNullOrEmpty(path)) throw new ArgumentNullException("path");
            Validate(variables);
            using (var stream = new FileStream(path, FileMode.Create, FileAccess.Write,
                FileShare.None, 64 * 1024, FileOptions.SequentialScan))
            {
                WriteTo(stream, variables);
            }
        }

        /// <summary>One capture as {"samples", "sample_rate"} — the
        /// round-trip pair for a .enfcap.</summary>
        public static void SaveCapture(string path, CaptureData capture)
        {
            if (capture == null) throw new ArgumentNullException("capture");
            var variables = new Dictionary<string, double[]>
            {
                { "samples", capture.Samples },
                { "sample_rate", new[] { capture.SampleRateHz } }
            };
            Save(path, variables);
        }

        // ------------------------------------------------------------------
        // validation + sizing (R102)
        // ------------------------------------------------------------------
        private static void Validate(IDictionary<string, double[]> variables)
        {
            if (variables == null || variables.Count == 0)
            {
                throw new ArgumentException("The variable set is empty.");
            }
            foreach (KeyValuePair<string, double[]> entry in variables)
            {
                ValidateName(entry.Key);
                if (entry.Value == null)
                {
                    throw new ArgumentException("Variable '" + entry.Key + "' has no values.");
                }
            }
        }

        /// <summary>R102 (S17a3-07) THE NAME LAW: a variable name is a
        /// valid MATLAB identifier — starts with an ASCII letter, continues
        /// ASCII letters/digits/underscore, length 1..63 (namelengthmax).
        /// Everything else is named and refused: MATLAB's load() renames
        /// invalid identifiers and SILENTLY TRUNCATES past 63 — two long
        /// names sharing the prefix collide, one variable overwrites the
        /// other: data loss dressed as an export.</summary>
        private static void ValidateName(string name)
        {
            if (string.IsNullOrEmpty(name))
            {
                throw new ArgumentException("A variable name is empty.");
            }
            bool valid = name.Length <= 63 && name[0] < 128 && char.IsLetter(name[0]);
            if (valid)
            {
                for (int i = 1; i < name.Length; i++)
                {
                    char c = name[i];
                    if (c >= 128 || !(char.IsLetterOrDigit(c) || c == '_'))
                    {
                        valid = false;
                        break;
                    }
                }
            }
            if (!valid)
            {
                throw new ArgumentException("Variable names must be MATLAB identifiers — start with a letter, continue with letters/digits/underscore, at most 63 characters (past 63, load() silently truncates and long names collide): '" + name + "'.");
            }
        }

        /// <summary>R102: the EXACT file size, known before the first byte
        /// (the layout is deterministic) — the stream is born full-size.</summary>
        private static long ExactSize(IDictionary<string, double[]> variables)
        {
            long total = 128L;
            foreach (KeyValuePair<string, double[]> entry in variables)
            {
                int namePad = ((entry.Key.Length + 7) / 8) * 8;
                long dataBytes = 8L * entry.Value.Length;
                long body = (8L + 8L) + (8L + 8L) + (8L + namePad) + (8L + dataBytes);
                total += 8L + body;
            }
            return total;
        }

        // ------------------------------------------------------------------
        // layout (streamed — R102: the elements write IN PLACE, the matrix
        // length precomputed; the bytes are the layout the scipy golden
        // pinned, unchanged by this round)
        // ------------------------------------------------------------------
        private static void WriteTo(Stream stream, IDictionary<string, double[]> variables)
        {
            byte[] scratch = new byte[ScratchDoubles * 8];   // one shared scratch per export
            WriteHeader(stream);
            foreach (KeyValuePair<string, double[]> entry in variables)
            {
                WriteMatrix(stream, entry.Key, entry.Value, scratch);
            }
        }

        private static void WriteHeader(Stream stream)
        {
            byte[] text = Encoding.ASCII.GetBytes(HeaderText);
            int take = Math.Min(text.Length, 116);
            stream.Write(text, 0, take);
            for (int i = take; i < 116; i++)
            {
                stream.WriteByte(0x20);   // space padding
            }
            for (int i = 0; i < 8; i++)
            {
                stream.WriteByte(0);      // subsystem data offset (unused)
            }
            stream.WriteByte(0x00);       // version 0x0100, little-endian
            stream.WriteByte(0x01);
            stream.WriteByte((byte)'I');  // endian indicator "IM"
            stream.WriteByte((byte)'M');
        }

        private static void WriteMatrix(Stream stream, string name, double[] values, byte[] scratch)
        {
            // (validated upfront by Validate — R102)
            int namePad = ((name.Length + 7) / 8) * 8;
            long dataBytes = 8L * values.Length;
            long bodyLength = (8L + 8L) + (8L + 8L) + (8L + namePad) + (8L + dataBytes);

            // the miMATRIX element: its tag carries the body length, the
            // body streams sub-element by sub-element — no intermediate
            // matrix buffer, no body copy (the R102 memory law)
            stream.Write(LittleEndianBytes(new[] { (uint)MiMatrix, (uint)bodyLength }), 0, 8);

            WriteElement(stream, MiUint32, LittleEndianBytes(new[]
            {
                (uint)6,   // class: mxDOUBLE
                (uint)0    // flags
            }));
            WriteElement(stream, MiInt32, LittleEndianBytes(new[]
            {
                1,                       // rows
                checked(values.Length)   // columns (a 1xN row vector)
            }));
            // R115 (his bench — the scipy golden): the name element
            // carries the TRUE name length. scipy.io.savemat writes the
            // real length (7 for "samples", 11 for "sample_rate") and
            // pads the element; the R102 rewrite wrote the PADDED array
            // as data (length 8/16) and the bytes diverged from the
            // oracle under a comment claiming "unchanged by this round".
            // The pad stays WriteElement's own; the element total (8 +
            // namePad) and the precomputed body length never move.
            WriteElement(stream, MiInt8, Encoding.ASCII.GetBytes(name));
            WriteDoublesElement(stream, values, scratch);
        }

        private static void WriteElement(Stream stream, int type, byte[] data)
        {
            stream.Write(LittleEndianBytes(new[] { (uint)type, (uint)data.Length }), 0, 8);
            stream.Write(data, 0, data.Length);
            int padding = (8 - (data.Length % 8)) % 8;
            for (int i = 0; i < padding; i++)
            {
                stream.WriteByte(0);
            }
        }

        /// <summary>R102: the data element streams the doubles through the
        /// shared scratch — never a full LittleEndian image of the payload
        /// (8N is a multiple of 8: the spec's pad rule holds by
        /// construction).</summary>
        private static void WriteDoublesElement(Stream stream, double[] values, byte[] scratch)
        {
            stream.Write(LittleEndianBytes(new[] { (uint)MiDouble, (uint)(8L * values.Length) }), 0, 8);
            int chunk = scratch.Length / 8;
            for (int offset = 0; offset < values.Length; offset += chunk)
            {
                int take = Math.Min(chunk, values.Length - offset);
                Buffer.BlockCopy(values, offset * 8, scratch, 0, take * 8);
                if (!BitConverter.IsLittleEndian) ReverseUnits(scratch, 8, take * 8);
                stream.Write(scratch, 0, take * 8);
            }
        }

        private static byte[] LittleEndianBytes(uint[] values)
        {
            byte[] bytes = new byte[values.Length * 4];
            Buffer.BlockCopy(values, 0, bytes, 0, bytes.Length);
            if (!BitConverter.IsLittleEndian) ReverseUnits(bytes, 4, bytes.Length);
            return bytes;
        }

        private static byte[] LittleEndianBytes(int[] values)
        {
            byte[] bytes = new byte[values.Length * 4];
            Buffer.BlockCopy(values, 0, bytes, 0, bytes.Length);
            if (!BitConverter.IsLittleEndian) ReverseUnits(bytes, 4, bytes.Length);
            return bytes;
        }

        private static void ReverseUnits(byte[] bytes, int unit, int length)
        {
            for (int i = 0; i + unit <= length; i += unit)
            {
                Array.Reverse(bytes, i, unit);
            }
        }
    }
}
