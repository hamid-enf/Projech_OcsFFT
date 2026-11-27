using System;
using System.Collections.Generic;
using System.IO;
using Enf.OcsFFT.Core.Capture;

namespace Enf.OcsFFT.Core
{
    internal static class RawAdcJournalTests
    {
        public static void Run()
        {
            SelfTestHost.Section("Exact signed ADC journal (8-16 bit)");
            string dir = Path.Combine(Path.GetTempPath(), "enf-raw-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(dir);
            try
            {
                long bytesI8 = 0, bytesI16 = 0;
                for (int width = 8; width <= 16; width++)
                {
                    int codeBits = width == 8 ? 8 : 16;
                    string path = Path.Combine(dir, "codes-" + width + ".enfraw");
                    int n = RawAdcJournal.MaxBlockSamples + 17;
                    short[] codes = new short[n];
                    int min = codeBits == 8 ? -128 : short.MinValue;
                    int max = codeBits == 8 ? 127 : short.MaxValue;
                    for (int i = 0; i < n; i++) codes[i] = (short)(min + ((long)i * 7919 % (max - min + 1)));
                    codes[0] = (short)min;
                    codes[1] = (short)max;
                    codes[2] = 0;
                    using (var writer = new RawAdcJournal(path, "CH1", width, codeBits, 3000000))
                    {
                        writer.Append(0, false, codes, 0, n - 9);
                        writer.Append(n - 9, false, codes, n - 9, 9);
                        writer.Seal();
                    }
                    var observed = new List<short>();
                    RawAdcInspection inspection = RawAdcJournal.Inspect(path, delegate(RawAdcBlock block)
                    {
                        observed.AddRange(block.Codes);
                    });
                    if (width == 8) bytesI8 = new FileInfo(path).Length;
                    if (width == 16) bytesI16 = new FileInfo(path).Length;
                    bool identical = inspection.Sealed && inspection.ResolutionBits == width
                        && inspection.CodeBits == codeBits && inspection.SampleRateHz == 3000000
                        && inspection.Samples == n && inspection.Blocks == 3
                        && inspection.IndexGaps == 0 && inspection.FirstIndex == 0
                        && !inspection.IndexEstimated
                        && observed.Count == codes.Length;
                    for (int i = 0; i < codes.Length && identical; i++) identical = codes[i] == observed[i];
                    SelfTestHost.Check(identical,
                        "RAW" + width + ": signed codes survive split blocks and journal playback BIT-EXACTLY");
                    // A signed 16-bit integer is also exactly representable as
                    // binary64. Preservation MUST still happen before volts,
                    // trim, engineering-unit conversions and display min/max.
                    SelfTestHost.Check((short)(double)codes[0] == codes[0] &&
                        (short)(double)codes[1] == codes[1],
                        "RAW" + width + ": integer extrema do not need any rounding for binary64 analysis");
                }
                SelfTestHost.Check(bytesI16 - bytesI8 == RawAdcJournal.MaxBlockSamples + 17,
                    "I8 persists one byte per signed code, I16 two, with identical framing overhead");

                string gaps = Path.Combine(dir, "index.enfraw");
                using (var writer = new RawAdcJournal(gaps, "CH2", 16, 16, 3000000))
                {
                    writer.Append(0, false, new short[] { 1, 2 }, 0, 2);
                    writer.Append(7, true, new short[] { 3 }, 0, 1);
                    writer.Seal();
                }
                RawAdcInspection g = RawAdcJournal.Inspect(gaps, null);
                SelfTestHost.Check(g.Sealed && g.IndexGaps == 1 && g.IndexEstimated && g.FirstIndex == 0,
                    "journal retains detected index holes and estimated-axis provenance without inventing samples");
                string lateStart = Path.Combine(dir, "late-start.enfraw");
                using (var writer = new RawAdcJournal(lateStart, "CH1", 8, 8, 1000000))
                {
                    writer.Append(7, false, new short[] { 17 }, 0, 1);
                    writer.Seal();
                }
                RawAdcInspection late = RawAdcJournal.Inspect(lateStart, null);
                SelfTestHost.Check(late.Sealed && late.FirstIndex == 7 && late.IndexGaps == 0,
                    "a lost initial prefix is named by first index, not hidden by zero internal gaps");
                bool refused = false;
                try
                {
                    using (var writer = new RawAdcJournal(Path.Combine(dir, "overlap.enfraw"), "CH1", 8, 8, 3000000))
                    {
                        writer.Append(0, false, new short[] { -128, 127 }, 0, 2);
                        writer.Append(1, false, new short[] { 0 }, 0, 1);
                    }
                }
                catch (InvalidDataException) { refused = true; }
                SelfTestHost.Check(refused, "overlapping samples are rejected, not silently duplicated");

                string badI8 = Path.Combine(dir, "invalid-i8.enfraw");
                bool rejectedI8 = false;
                short[] invalidCodes = new short[RawAdcJournal.MaxBlockSamples + 1];
                invalidCodes[RawAdcJournal.MaxBlockSamples] = 128;
                using (var writer = new RawAdcJournal(badI8, "CH1", 8, 8, 3000000))
                {
                    try
                    {
                        writer.Append(0, false, invalidCodes, 0, invalidCodes.Length);
                    }
                    catch (ArgumentOutOfRangeException) { rejectedI8 = true; }
                    writer.Seal();
                }
                SelfTestHost.Check(rejectedI8 && RawAdcJournal.Inspect(badI8, null).Samples == 0
                    && RawAdcJournal.Inspect(badI8, null).FirstIndex == -1,
                    "out-of-range I8 code rejects the entire call without writing a valid-looking prefix");

                byte[] intact = File.ReadAllBytes(gaps);
                byte[] corrupted = (byte[])intact.Clone();
                corrupted[corrupted.Length - 18] ^= 0x40; // inside the last code's CRC-covered body
                string corruptPath = Path.Combine(dir, "corrupt.enfraw");
                File.WriteAllBytes(corruptPath, corrupted);
                bool crcRejected = false;
                try { RawAdcJournal.Inspect(corruptPath, null); }
                catch (InvalidDataException) { crcRejected = true; }
                SelfTestHost.Check(crcRejected, "a corrupted block is detected, never accepted as an exact archive");
                byte[] badHeader = (byte[])intact.Clone();
                badHeader[10] ^= 0x01; // sample rate byte inside CRC-covered metadata
                string badHeaderPath = Path.Combine(dir, "bad-header.enfraw");
                File.WriteAllBytes(badHeaderPath, badHeader);
                bool headerRejected = false;
                try { RawAdcJournal.Inspect(badHeaderPath, null); }
                catch (InvalidDataException) { headerRejected = true; }
                SelfTestHost.Check(headerRejected, "bit corruption in rate/resolution metadata is detected");

                string tornPath = Path.Combine(dir, "torn.enfraw");
                byte[] torn = new byte[intact.Length - 7];
                Array.Copy(intact, torn, torn.Length);
                File.WriteAllBytes(tornPath, torn);
                bool tornRejected = false;
                try { RawAdcJournal.Inspect(tornPath, null); }
                catch (InvalidDataException) { tornRejected = true; }
                SelfTestHost.Check(tornRejected, "a torn seal is not mistaken for a complete archive");

                string openPath = Path.Combine(dir, "unsealed.enfraw");
                using (var writer = new RawAdcJournal(openPath, "CH1", 8, 8, 3000000))
                    writer.Append(0, false, new short[] { -128 }, 0, 1);
                RawAdcInspection open = RawAdcJournal.Inspect(openPath, null);
                SelfTestHost.Check(!open.Sealed && open.Samples == 1,
                    "an unsealed but intact prefix is explicitly INCOMPLETE");
            }
            finally
            {
                try { Directory.Delete(dir, true); }
                catch (IOException) { }
                catch (UnauthorizedAccessException) { }
            }
        }
    }
}
