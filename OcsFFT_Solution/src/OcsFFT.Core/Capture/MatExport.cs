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

        /// <summary>The deterministic header (no date — same input,
        /// byte-identical file).</summary>
        private const string HeaderText = "MATLAB 5.0 MAT-file, ENF OcsFFT";

        /// <summary>Build the complete .mat bytes for the variables, in
        /// dictionary order (each becomes a 1xN double matrix).</summary>
        public static byte[] Bytes(IDictionary<string, double[]> variables)
        {
            if (variables == null || variables.Count == 0)
            {
                throw new ArgumentException("The variable set is empty.");
            }
            using (var stream = new MemoryStream())
            {
                WriteHeader(stream);
                foreach (KeyValuePair<string, double[]> entry in variables)
                {
                    WriteMatrix(stream, entry.Key, entry.Value);
                }
                return stream.ToArray();
            }
        }

        /// <summary>Write the .mat file (atomic house style: no — plain
        /// write; the file is small and regenerable).</summary>
        public static void Save(string path, IDictionary<string, double[]> variables)
        {
            if (string.IsNullOrEmpty(path)) throw new ArgumentNullException("path");
            File.WriteAllBytes(path, Bytes(variables));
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
        // layout
        // ------------------------------------------------------------------
        private static void WriteHeader(MemoryStream stream)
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

        private static void WriteMatrix(MemoryStream stream, string name, double[] values)
        {
            if (string.IsNullOrEmpty(name))
            {
                throw new ArgumentException("A variable name is empty.");
            }
            foreach (char c in name)
            {
                if (c >= 128)
                {
                    throw new ArgumentException("Variable names must be ASCII: '" + name + "'.");
                }
            }
            if (values == null)
            {
                throw new ArgumentException("Variable '" + name + "' has no values.");
            }

            var body = new MemoryStream();
            WriteElement(body, MiUint32, LittleEndianBytes(new[]
            {
                (uint)6,   // class: mxDOUBLE
                (uint)0    // flags
            }));
            WriteElement(body, MiInt32, LittleEndianBytes(new[]
            {
                1,               // rows
                checked(values.Length)   // columns (a 1xN row vector)
            }));
            WriteElement(body, MiInt8, Encoding.ASCII.GetBytes(name));
            WriteElement(body, MiDouble, LittleEndianBytes(values));

            WriteElement(stream, MiMatrix, body.ToArray());
        }

        private static void WriteElement(MemoryStream stream, int type, byte[] data)
        {
            stream.Write(LittleEndianBytes(new[] { (uint)type, (uint)data.Length }), 0, 8);
            stream.Write(data, 0, data.Length);
            int padding = (8 - (data.Length % 8)) % 8;
            for (int i = 0; i < padding; i++)
            {
                stream.WriteByte(0);
            }
        }

        /// <summary>Little-endian doubles (the house CaptureFile pattern).</summary>
        private static byte[] LittleEndianBytes(double[] values)
        {
            byte[] bytes = new byte[values.Length * 8];
            Buffer.BlockCopy(values, 0, bytes, 0, bytes.Length);
            if (!BitConverter.IsLittleEndian) ReverseUnits(bytes, 8);
            return bytes;
        }

        private static byte[] LittleEndianBytes(uint[] values)
        {
            byte[] bytes = new byte[values.Length * 4];
            Buffer.BlockCopy(values, 0, bytes, 0, bytes.Length);
            if (!BitConverter.IsLittleEndian) ReverseUnits(bytes, 4);
            return bytes;
        }

        private static byte[] LittleEndianBytes(int[] values)
        {
            byte[] bytes = new byte[values.Length * 4];
            Buffer.BlockCopy(values, 0, bytes, 0, bytes.Length);
            if (!BitConverter.IsLittleEndian) ReverseUnits(bytes, 4);
            return bytes;
        }

        private static void ReverseUnits(byte[] bytes, int unit)
        {
            for (int i = 0; i < bytes.Length; i += unit)
            {
                Array.Reverse(bytes, i, unit);
            }
        }
    }
}
