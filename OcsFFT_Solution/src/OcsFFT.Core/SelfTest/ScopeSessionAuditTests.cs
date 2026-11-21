using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;
using System.Threading;
using System.Xml;
using Enf.OcsFFT.Core.Capture;
using Enf.OcsFFT.Core.Signals;
using Enf.OcsFFT.Core.Units;

namespace Enf.OcsFFT.Core
{
    internal static class ScopeSessionAuditTests
    {
        public static void Run()
        {
            SelfTest.Section("Scope logger audit: real files / recovery / dual channels / FFT");
            string dir = Path.Combine(Path.GetTempPath(), "enf-log-audit-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(dir);
            try { ProcessedSignalRoundTrip(dir); CompleteRoundTrip(dir); CrashMatrix(dir); LegacyRead(dir); ExcelSafety(dir); }
            finally { try { Directory.Delete(dir, true); } catch (IOException) { } }
        }
        // Unlike the hand-crafted corruption fixture, this exercises the actual
        // front-end, acquisition modes, copied writer buffers, then independent
        // native/CSV/MAT readers against those pre-serialization values.
        private static void ProcessedSignalRoundTrip(string dir)
        {
            var voltage = new ScopeChannel();
            var current = new ScopeChannel();
            voltage.SetSampleRate(2000);
            current.SetSampleRate(2000);
            voltage.ConfigureQuantity(ChannelQuantity.Voltage(2.0, -0.125), 1.0, ChannelCoupling.DC, false, false);
            current.ConfigureQuantity(ChannelQuantity.CurrentShunt(0.1, 10.0), 1.0, ChannelCoupling.DC, false, false);
            double[] v = voltage.Process(new[] { 0.1, 0.3, -0.2, 0.6 });
            double[] a = current.Process(new[] { 0.05, 0.1, -0.05, 0.25 });
            double[] high = ScopeAcquisition.HighRes(v);
            double[] peak = ScopeAcquisition.PeakDetect(a);
            var average = new ScopeAcquisition.StreamAverager(4);
            double[] avg = (double[])average.Process(v).Clone();
            string path = Path.Combine(dir, "processed.enflog");
            using (var log = new ScopeSessionWriter(path))
            {
                log.TryAdd(ScopeLogKind.ScopeInput, 0, v, -1, 2000, voltage.Unit, "conditioned_input", 1);
                log.TryAdd(ScopeLogKind.ScopeInput, 1, a, -1, 2000, current.Unit, "conditioned_input", 1);
                log.TryAdd(ScopeLogKind.Waveform, 0, high, 20, 1000, voltage.Unit, "HighRes", 1);
                log.TryAdd(ScopeLogKind.Waveform, 1, peak, 20, 2000, current.Unit, "PeakDetect", 1);
                log.TryAdd(ScopeLogKind.Waveform, 0, avg, 0, 2000, voltage.Unit, "Average", 2);
                // If the hot acquisition loop reuses a scratch buffer, the queued
                // frame must still contain the values observed at TryAdd time.
                for (int i = 0; i < v.Length; i++) { v[i] = 999.0; a[i] = 999.0; }
            }
            var records = ScopeSessionFormat.Read(path).ToArray();
            double[][] expected = { new[] { 0.1 * 2 - 0.125, 0.3 * 2 - 0.125,
                -0.2 * 2 - 0.125, 0.6 * 2 - 0.125 },
                new[] { 0.05, 0.1, -0.05, 0.25 }, high, peak, avg };
            bool exact = records.Length == expected.Length;
            for (int i = 0; i < records.Length && exact; i++)
                exact &= records[i].Values.Select(BitConverter.DoubleToInt64Bits)
                    .SequenceEqual(expected[i].Select(BitConverter.DoubleToInt64Bits));
            SelfTest.Check(exact && records[0].Unit == "V" && records[1].Unit == "A"
                && records[2].RateHz == 1000 && records[3].RateHz == 2000
                && records[4].Name == "Average" && ScopeSessionFormat.Inspect(path).Complete,
                "audit: real front-end V/A and HighRes/PeakDetect/Average values survive native roundtrip bit-exact");
            var bounded = ScopeSessionPreview.Read(path, true, true, 1);
            SelfTest.Check(!bounded.TimeAligned && bounded.Samples[0].Length == 1
                && bounded.Samples[1].Length == 1 && bounded.Samples[0][0] == high[0]
                && bounded.Samples[1][0] == peak[0],
                "audit: unequal-rate preview is not falsely synchronized and clips a frame to its per-channel cap");
            string csv = Path.Combine(dir, "processed.csv"), mat = Path.Combine(dir, "processed.mat");
            ScopeSessionExport.CsvFile(path, csv);
            ScopeSessionExport.MatFiles(path, mat);
            var vectors = new Dictionary<string, double[]>();
            for (int i = 0; i < expected.Length; i++) vectors.Add("r" + (i + 1).ToString("D8"), expected[i]);
            SelfTest.Check(File.ReadAllLines(csv).Length == 1 + expected.Sum(x => x.Length)
                && File.ReadAllBytes(mat).Skip(128).SequenceEqual(MatExport.Bytes(vectors).Skip(128)),
                "audit: processed waveform outputs preserve all CSV rows and independent MATLAB vectors");
        }
        private static string CreateFixture(string dir)
        {
            string path = Path.Combine(dir, "dual.enflog");
            long utc = DateTime.UtcNow.Ticks;
            using (var log = new ScopeSessionWriter(path))
            {
                log.TryAdd(ScopeLogKind.ScopeInput, 0, new[] { 0.1, -0.3 }, -1, 2000,
                    "V", "post_decimation_front_end_pre_acquire_mode", utc);
                log.TryAdd(ScopeLogKind.Waveform, 0, new[] { 0.125, -0.25 }, 100, 1000,
                    "V", "acquired_HighRes_D2_N4", utc);
                log.TryAdd(ScopeLogKind.Waveform, 1, new[] { 1.5, -2.25 }, 102, 1000,
                    "A", "acquired_HighRes_D2_N4", utc);
                bool[] only = new bool[ScopeSessionSelection.FftMetricCount];
                only[2] = true; only[5] = true;
                double[] metrics = new double[only.Length]; metrics[2] = 125.0; metrics[5] = 0.375;
                ScopeSessionSelection.WriteFft(log, 0, metrics, only, true, new[] { -92.0, -6.0, -35.0 },
                    62.5, "V", "Hann", utc);
                only[2] = false; only[5] = false; only[11] = true; only[12] = true;
                metrics[11] = -0.5; metrics[12] = 1.125;
                ScopeSessionSelection.WriteFft(log, 1, metrics, only, false, null,
                    62.5, "A", "Hann", utc);
                log.NoteGap(0, 3, 105, 1000, "V", utc);
                log.TryAdd(ScopeLogKind.Waveform, 0, new[] { 0.375 }, 105, 1000,
                    "V", "acquired_HighRes_D2_N4", utc);
                log.TryAdd(ScopeLogKind.Waveform, 1, new[] { 2.5 }, 104, 1000,
                    "A", "acquired_HighRes_D2_N4", utc);
                log.TryAdd(ScopeLogKind.Waveform, 1, new[] { 7.5 }, 0, 500,
                    "A", "acquired_Average_D4_N8", utc);
            }
            return path;
        }
        private static void CompleteRoundTrip(string dir)
        {
            string path = CreateFixture(dir);
            ScopeSessionInspection audit = ScopeSessionFormat.Inspect(path);
            SelfTest.Check(audit.Complete && !audit.Recovered && !audit.Legacy
                && audit.Warning == null && audit.ValidBytes == audit.TotalBytes && audit.Records == 12,
                "audit: clean stop has a validated completion marker and 12 independent frames");
            var records = ScopeSessionFormat.Read(path).ToArray();
            SelfTest.Check(records.Length == audit.Records && records[0].Kind == ScopeLogKind.ScopeInput
                && records[0].FirstIndex == -1 && records[1].Unit == "V" && records[2].Unit == "A"
                && records[2].FirstIndex == 102 && records[2].RateHz == 1000
                && records.Last().RateHz == 500 && records.Last().Name.Contains("Average"),
                "audit: two channels, quantities, input-vs-acquired, HighRes/decimation to Average/rate epoch");
            SelfTest.Check(records.Count(r => r.Kind == ScopeLogKind.FftMetric && r.Channel == 0) == 2
                && records.Count(r => r.Kind == ScopeLogKind.FftMetric && r.Channel == 1) == 2
                && records.Single(r => r.Kind == ScopeLogKind.FftDb).Values.Length == 3
                && records.Any(r => r.Kind == ScopeLogKind.FftMetric && r.Name == "FFT RMS" && r.Unit == "A"),
                "audit: per-channel FFT metric masks, physical units, independent spectrum bins");
            SelfTest.Check(records.Single(r => r.Kind == ScopeLogKind.Gap).Missing == 3
                && BitConverter.DoubleToInt64Bits(records[2].Values[1]) == BitConverter.DoubleToInt64Bits(-2.25),
                "audit: real gap ledger and bit-exact stored values");
            var both = ScopeSessionPreview.Read(path, true, true);
            var ch2 = ScopeSessionPreview.Read(path, false, true);
            SelfTest.Check(both.TimeAligned && both.FirstIndices[0] == 100 && both.FirstIndices[1] == 102
                && both.Samples[0].SequenceEqual(new[] { 0.125, -0.25 })
                && both.Samples[1].SequenceEqual(new[] { 1.5, -2.25, 2.5 })
                && ch2.Samples[0].Length == 0 && ch2.Samples[1].Length == 3,
                "audit: dual replay aligns recorded grid while each channel stops at its own gap/rate change");
            var csv = Path.Combine(dir, "dual.csv");
            var xlsx = Path.Combine(dir, "dual.xlsx");
            var mat = Path.Combine(dir, "dual.mat");
            ScopeSessionExport.CsvFile(path, csv);
            SelfTest.Check(ScopeSessionExport.ExcelFiles(path, xlsx) == 1
                && ScopeSessionExport.MatFiles(path, mat) == 1,
                "audit: native + CSV + Excel + MATLAB generated from one sealed session");
            string[] rows = File.ReadAllLines(csv);
            int expectedRows = 1 + records.Sum(r => r.Kind == ScopeLogKind.Gap ? 1 : r.Values.Length);
            SelfTest.Check(rows.Length == expectedRows && rows.Any(x => x.Contains("CH2,FftMetric,\"FFT RMS\",\"A\""))
                && rows.Any(x => x.Contains("CH1,Gap,\"acquisition_gap\""))
                && rows.Any(x => x.Contains("CH2,Waveform,\"acquired_Average_D4_N8\"")),
                "audit: CSV exact per-value row count, waveform modes, metrics, units and gaps");
            using (var zip = ZipFile.OpenRead(xlsx))
            using (var sheet = zip.GetEntry("xl/worksheets/sheet1.xml").Open())
            {
                var xml = new XmlDocument(); xml.Load(sheet);
                var ns = new XmlNamespaceManager(xml.NameTable);
                ns.AddNamespace("s", "http://schemas.openxmlformats.org/spreadsheetml/2006/main");
                var sheetRows = xml.SelectNodes("//s:row", ns);
                SelfTest.Check(sheetRows.Count == expectedRows
                    && xml.InnerText.Contains("FFT RMS") && xml.InnerText.Contains("HighRes")
                    && xml.InnerText.Contains("-2.25"),
                    "audit: actual XLSX XML has every data row and channel/FFT/mode values");
            }
            // Independent MAT v5 writer is the reference for the matrix section;
            // the 128-byte description is intentionally different.
            var vectors = new Dictionary<string, double[]>();
            for (int i = 0; i < records.Length; i++) vectors.Add("r" + (i + 1).ToString("D8"), records[i].Values);
            byte[] expected = MatExport.Bytes(vectors), actual = File.ReadAllBytes(mat);
            SelfTest.Check(expected.Skip(128).SequenceEqual(actual.Skip(128))
                && File.ReadAllLines(Path.Combine(dir, "dual-manifest.csv")).Length == records.Length + 1,
                "audit: every MATLAB vector byte-matches independent MAT writer; manifest maps every frame");
        }
        private static void CrashMatrix(string dir)
        {
            string crashDir = Path.Combine(dir, "crash");
            Directory.CreateDirectory(crashDir);
            string full = CreateFixture(crashDir);
            byte[] original = File.ReadAllBytes(full);
            var boundaries = new List<int>();
            int offset = 8;
            while (offset < original.Length)
            {
                offset += 4 + BitConverter.ToInt32(original, offset);
                boundaries.Add(offset);
            }
            SelfTest.Check(offset == original.Length && boundaries.Count == 13,
                "audit: independent frame-length walk finds 12 payload frames plus completion marker");
            int[] cuts = { 8, 9, boundaries[0] - 1, boundaries[0], boundaries[0] + 1,
                boundaries[1] - 1, boundaries[1], boundaries[1] + 1,
                boundaries[boundaries.Count - 2], original.Length - 3, original.Length - 1 };
            bool consistent = true;
            int recovered = 0;
            foreach (int end in cuts.Distinct())
            {
                string torn = Path.Combine(crashDir, "cut-" + end + ".enflog");
                File.WriteAllBytes(torn, original.Take(end).ToArray());
                var info = ScopeSessionFormat.Inspect(torn);
                int validFrames = boundaries.Take(boundaries.Count - 1).Count(b => b <= end);
                int validBytes = validFrames == 0 ? 8 : boundaries[validFrames - 1];
                var prefix = ScopeSessionFormat.ReadRecoverable(torn).ToArray();
                consistent &= !info.Complete && info.ValidBytes == validBytes && prefix.Length == validFrames
                    && info.Records == validFrames && info.Warning != null;
                bool strictRefused = false;
                try { ScopeSessionFormat.Read(torn).ToArray(); }
                catch (InvalidDataException) { strictRefused = true; }
                consistent &= strictRefused;
                if (validFrames == 0) continue;
                string saved = Path.Combine(crashDir, "saved-" + end + ".enflog");
                var audit = ScopeSessionFormat.Recover(torn, saved);
                var verified = ScopeSessionFormat.Inspect(saved);
                consistent &= verified.Complete && verified.Recovered && verified.Records == validFrames
                    && audit.ValidBytes == validBytes && ScopeSessionFormat.Read(saved).Count() == validFrames;
                recovered++;
            }
            SelfTest.Check(consistent && recovered >= 6 && original.SequenceEqual(File.ReadAllBytes(full)),
                "audit: byte-boundary power-cut matrix rejects torn tails and seals only verified prefixes without changing source");
            string changed = Path.Combine(crashDir, "bitflip.enflog");
            byte[] flipped = (byte[])original.Clone();
            int secondStart = boundaries[0];
            flipped[secondStart + 4 + 10] ^= 0x20; // inside signed index/ticks; length stays plausible
            File.WriteAllBytes(changed, flipped);
            var corruption = ScopeSessionFormat.Inspect(changed);
            SelfTest.Check(!corruption.Complete && corruption.ValidBytes == secondStart
                && corruption.Warning.Contains("checksum")
                && ScopeSessionFormat.ReadRecoverable(changed).Count() == 1,
                "audit: interior bit flip is checksum-detected; not exported or treated as a clean session");
            string bitSaved = Path.Combine(crashDir, "bitflip-recovered.enflog");
            ScopeSessionFormat.Recover(changed, bitSaved);
            SelfTest.Check(ScopeSessionFormat.Inspect(bitSaved).Recovered
                && ScopeSessionFormat.Read(bitSaved).Count() == 1,
                "audit: bit-flipped file recovers only the complete verified frame before corruption");
            string recoveredCsv = Path.Combine(crashDir, "bitflip-recovered.csv");
            string recoveredXlsx = Path.Combine(crashDir, "bitflip-recovered.xlsx");
            string recoveredMat = Path.Combine(crashDir, "bitflip-recovered.mat");
            ScopeSessionExport.CsvFile(bitSaved, recoveredCsv);
            ScopeSessionExport.ExcelFiles(bitSaved, recoveredXlsx);
            ScopeSessionExport.MatFiles(bitSaved, recoveredMat);
            SelfTest.Check(File.ReadAllLines(recoveredCsv).Length == 3
                && File.Exists(recoveredXlsx) && File.Exists(recoveredMat),
                "audit: restored prefix is a sealed, exportable native file; incomplete suffix is absent");
            string extra = Path.Combine(crashDir, "after-end.enflog");
            File.WriteAllBytes(extra, original.Concat(new byte[] { 0x2A }).ToArray());
            var invalidEnd = ScopeSessionFormat.Inspect(extra);
            SelfTest.Check(!invalidEnd.Complete && invalidEnd.Warning.Contains("follow")
                && invalidEnd.ValidBytes == boundaries[boundaries.Count - 2],
                "audit: bytes after clean completion are not misreported as a complete file");
            string headerOnly = Path.Combine(crashDir, "header-only.enflog");
            File.WriteAllBytes(headerOnly, original.Take(8).ToArray());
            bool emptyRefused = false;
            try { ScopeSessionFormat.Recover(headerOnly, Path.Combine(crashDir, "empty-save.enflog")); }
            catch (InvalidDataException) { emptyRefused = true; }
            SelfTest.Check(emptyRefused, "audit: header-only crash cannot invent lost samples");
            string existing = Path.Combine(crashDir, "existing.enflog");
            File.WriteAllText(existing, "DO NOT OVERWRITE");
            bool protectedDestination = false;
            try { ScopeSessionFormat.Recover(changed, existing); }
            catch (IOException) { protectedDestination = true; }
            SelfTest.Check(protectedDestination && File.ReadAllText(existing) == "DO NOT OVERWRITE"
                && Directory.GetFiles(crashDir, "*.partial-*").Length == 0,
                "audit: recovery never replaces existing output or leaves failed temporary files");
        }
        private static void ExcelSafety(string dir)
        {
            // A short high-rate run can produce hundreds of 250k-row workbooks;
            // reject it before creating even the first output. No row is discarded.
            string huge = Path.Combine(dir, "too-many-rows.enflog");
            double[] block = new double[ScopeSessionFormat.MaxValues];
            using (var writer = new ScopeSessionWriter(huge))
                for (int i = 0; i < 16; i++)
                    if (!writer.TryAdd(ScopeLogKind.Waveform, 0, block,
                        (long)i * block.Length, 2000000, "V", "acquired", 1))
                        throw new Exception("Excel safety test fixture unexpectedly hit writer backpressure");
            string blocked = Path.Combine(dir, "blocked.xlsx");
            bool limited = false;
            try { ScopeSessionExport.ExcelFiles(huge, blocked); }
            catch (ScopeSessionExcelLimitException) { limited = true; }
            SelfTest.Check(limited && !File.Exists(blocked)
                && Directory.GetFiles(dir, "blocked*.xlsx*").Length == 0
                && ScopeSessionFormat.Inspect(huge).Complete,
                "audit: >1M Excel rows refused before any workbook; full native source retained");

            string small = Path.Combine(dir, "split-rows.enflog");
            using (var writer = new ScopeSessionWriter(small))
            {
                for (int i = 0; i < 4; i++)
                    writer.TryAdd(ScopeLogKind.Waveform, 0, block,
                        (long)i * block.Length, 2000000, "V", "acquired", 1);
            }
            string output = Path.Combine(dir, "split-rows.xlsx");
            int parts = ScopeSessionExport.ExcelFiles(small, output);
            string second = Path.Combine(dir, "split-rows-part0002.xlsx");
            SelfTest.Check(parts == 2 && File.Exists(output) && File.Exists(second)
                && WorkbookRows(output) == 250001 && WorkbookRows(second) == 12145
                && Directory.GetFiles(dir, "*.partial-*").Length == 0,
                "audit: 262,144 rows split into two readable 250,000/12,144-row workbooks, no staging files");
            using (var cancelled = new CancellationTokenSource())
            {
                bool aborted = false;
                string target = Path.Combine(dir, "cancelled.xlsx");
                try { ScopeSessionExport.ExcelFiles(small, target, cancelled.Token,
                    (done, total) => cancelled.Cancel()); }
                catch (OperationCanceledException) { aborted = true; }
                SelfTest.Check(aborted && !File.Exists(target)
                    && !File.Exists(Path.Combine(dir, "cancelled-part0002.xlsx"))
                    && Directory.GetFiles(dir, "*.partial-*").Length == 0,
                    "audit: cancelling a running Excel export cleans its partial books and preserves native data");
                bool csvCancelled = false, matCancelled = false;
                string csv = Path.Combine(dir, "cancelled.csv"), mat = Path.Combine(dir, "cancelled.mat");
                try { ScopeSessionExport.CsvFile(small, csv, cancelled.Token); }
                catch (OperationCanceledException) { csvCancelled = true; }
                try { ScopeSessionExport.MatFiles(small, mat, cancelled.Token); }
                catch (OperationCanceledException) { matCancelled = true; }
                SelfTest.Check(csvCancelled && matCancelled && !File.Exists(csv) && !File.Exists(mat)
                    && !File.Exists(Path.Combine(dir, "cancelled-manifest.csv"))
                    && Directory.GetFiles(dir, "*.partial-*").Length == 0,
                    "audit: cancelling CSV/MAT creates no published partial outputs");
            }
        }
        private static int WorkbookRows(string path)
        {
            int rows = 0;
            using (var zip = ZipFile.OpenRead(path))
            using (var sheet = XmlReader.Create(zip.GetEntry("xl/worksheets/sheet1.xml").Open()))
                while (sheet.Read()) if (sheet.NodeType == XmlNodeType.Element && sheet.LocalName == "row") rows++;
            return rows; // includes the header row
        }
        private static void LegacyRead(string dir)
        {
            string legacy = Path.Combine(dir, "legacy.enflog");
            byte[] unit = Encoding.UTF8.GetBytes("V"), name = Encoding.UTF8.GetBytes("acquired");
            using (var w = new BinaryWriter(File.Create(legacy)))
            {
                w.Write(Encoding.ASCII.GetBytes("ENFLOG1\n"));
                w.Write(40 + unit.Length + name.Length + 8);
                w.Write((byte)ScopeLogKind.Waveform); w.Write((byte)0);
                w.Write(DateTime.UtcNow.Ticks); w.Write((long)7);
                w.Write(1000.0); w.Write((long)0);
                w.Write((byte)unit.Length); w.Write(unit);
                w.Write((byte)name.Length); w.Write(name);
                w.Write(1); w.Write(0.625);
            }
            var inspection = ScopeSessionFormat.Inspect(legacy);
            var records = ScopeSessionFormat.Read(legacy).ToArray();
            SelfTest.Check(inspection.Legacy && inspection.Complete && inspection.Warning.Contains("no frame checksums")
                && records.Length == 1 && records[0].Values[0] == 0.625,
                "audit: legacy ENFLOG1 remains readable but is honestly labelled unchecksummed");
            bool refused = false;
            string destination = Path.Combine(dir, "legacy-recovered.enflog");
            try { ScopeSessionFormat.Recover(legacy, destination); }
            catch (InvalidDataException) { refused = true; }
            SelfTest.Check(refused && !File.Exists(destination),
                "audit: unchecksummed legacy data cannot be laundered into a verified recovered session");
        }
    }
}
