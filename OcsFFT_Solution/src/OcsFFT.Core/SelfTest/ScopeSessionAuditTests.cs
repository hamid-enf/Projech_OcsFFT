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
            SelfTestHost.Section("Scope logger audit: real files / recovery / dual channels / FFT");
            string dir = Path.Combine(Path.GetTempPath(), "enf-log-audit-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(dir);
            try { ProcessedSignalRoundTrip(dir); CompleteRoundTrip(dir); CrashMatrix(dir); LegacyRead(dir); OneFileExport(dir); PreviewExport(dir); PreviewUnknownGridSeam(dir); OfflineConverter(dir); IndexedView(dir); }
            finally { try { Directory.Delete(dir, true); } catch (IOException) { } }
        }
        private static void IndexedView(string dir)
        {
            string path = Path.Combine(dir, "indexed.enflog");
            double[] block = Enumerable.Range(0, 65536).Select(i => i == 40000 ? -300.0 : (double)i).ToArray();
            using (var writer = new ScopeSessionWriter(path))
            {
                writer.TryAdd(ScopeLogKind.Waveform, 0, block, 100, 1000, "V", "Normal", 10000000);
                writer.TryAdd(ScopeLogKind.Waveform, 0, new[] { 3.0, 4.0 }, 65636, 1000, "V", "Normal", 11000000);
                writer.TryAdd(ScopeLogKind.Waveform, 1, new[] { 1.0 }, 10, 400, "A", "Normal", 10000000);
                writer.NoteGap(0, 1, 65638, 1000, "V", 12000000);
                writer.TryAdd(ScopeLogKind.Waveform, 0, new[] { 5.0, 6.0 }, 65639, 1000, "V", "Normal", 12000000);
                writer.TryAdd(ScopeLogKind.Waveform, 0, new[] { 7.0 }, 65641, 2000, "V", "HighRes", 13000000);
            }
            var view = ScopeSessionIndexedView.Open(path);
            SelfTestHost.Check(view.Epochs.Count == 4 && view.Epochs[0].SampleCount == 65538
                && view.Epochs[0].Unit == "V" && view.Epochs[1].Unit == "A"
                && view.Epochs[2].SampleCount == 2 && view.Epochs[3].RateHz == 2000,
                "index: per-channel epochs split on acquisition gap, grid and rate/mode");
            var e = view.Epochs[0];
            var exact = view.ReadRange(e, 65534, 4);
            var wide = view.View(e, 39999, 3, 4);
            var envelope = view.View(e, 0, 65538, 64);
            SelfTestHost.Check(exact.SequenceEqual(new[] { 65534.0, 65535.0, 3.0, 4.0 })
                && !wide.IsEnvelope && wide.Values.SequenceEqual(new[] { 39999.0, -300.0, 40001.0 })
                && envelope.IsEnvelope && envelope.Seconds.Length <= 64
                && envelope.Values.Contains(-300.0),
                "index: exact seek across frame boundary and bounded min/max viewport preserves spikes");
            bool rejected = false;
            try { view.ReadRange(e, 65537, 2); } catch (ArgumentOutOfRangeException) { rejected = true; }
            SelfTestHost.Check(rejected, "index: selection cannot span gap/epoch boundary");
            var clipped = view.View(e, 2000, 60000, 32);
            SelfTestHost.Check(clipped.IsEnvelope && clipped.Seconds.Length <= 32
                && clipped.Seconds.All(t => t >= 2.0 && t < 62.0)
                && clipped.Values.Contains(-300.0),
                "index: bounded viewport clips edges and preserves internal extrema");
            var play = view.PlayRange(e, 65535, 3);
            SelfTestHost.Check(play.Generate(2).SequenceEqual(new[] { 65535.0, 3.0 })
                && play.Generate(2).SequenceEqual(new[] { 4.0 })
                && play.Generate(2).Length == 0 && play.SamplesEmitted == 3,
                "index: finite software source streams the chosen exact range and stops");
            ((IDisposable)play).Dispose();
            string saved = Path.Combine(dir, "cut.enflog");
            view.SaveRange(e, 65535, 3, saved);
            var cut = ScopeSessionIndexedView.Open(saved);
            SelfTestHost.Check(cut.Epochs.Count == 1 && cut.Epochs[0].FirstGridIndex == 65635
                && cut.ReadRange(cut.Epochs[0], 0, 3).SequenceEqual(new[] { 65535.0, 3.0, 4.0 })
                && ScopeSessionFormat.Inspect(saved).Complete,
                "index: cut saves exact original values, grid/unit/rate and sealed CRC frames");
            byte[] original = File.ReadAllBytes(path);
            original[100] ^= 0x40;
            string broken = Path.Combine(dir, "bad-index.enflog"); File.WriteAllBytes(broken, original);
            rejected = false;
            try { ScopeSessionIndexedView.Open(broken); } catch (InvalidDataException) { rejected = true; }
            SelfTestHost.Check(rejected, "index: opening CRC-corrupted file requires recovery, never silently plays tail");
            string huge = Path.Combine(dir, "wide-index.enflog");
            var segment = new double[65536];
            using (var writer = new ScopeSessionWriter(huge))
            {
                segment[0] = -999; writer.TryAdd(ScopeLogKind.Waveform, 0, segment, 0, 1000, "V", "Normal", 1);
                segment[0] = 0; segment[4464] = 123; // sample 70000, within clipped viewport
                writer.TryAdd(ScopeLogKind.Waveform, 0, segment, 65536, 1000, "V", "Normal", 2);
                segment[4464] = 0; segment[20000] = 777; // outside clipped viewport
                writer.TryAdd(ScopeLogKind.Waveform, 0, segment, 131072, 1000, "V", "Normal", 3);
            }
            var wideView = ScopeSessionIndexedView.Open(huge);
            var projection = wideView.View(wideView.Epochs[0], 100, 131073, 64);
            SelfTestHost.Check(projection.IsEnvelope && projection.Seconds.Length <= 64
                && projection.Seconds.All(t => t >= 0.1 && t < 131.173)
                && projection.Values.Contains(123) && !projection.Values.Contains(-999)
                && !projection.Values.Contains(777),
                "index: large viewport uses bounded tile extrema, clips edge frames and never leaks outside spikes");
            // Rare but real: an external/math source can persist a long
            // invalid interval. Wide indexed projection must not give all
            // its empty bins the viewport's first timestamp.
            string invalid = Path.Combine(dir, "invalid-wide.enflog");
            var nan = Enumerable.Repeat(double.NaN, 65536).ToArray();
            using (var writer = new ScopeSessionWriter(invalid))
            {
                writer.TryAdd(ScopeLogKind.Waveform, 0, nan, 0, 1000, "V", "Normal", 1);
                writer.TryAdd(ScopeLogKind.Waveform, 0, nan, 65536, 1000, "V", "Normal", 2);
                var tail = (double[])nan.Clone(); tail[tail.Length - 1] = 42;
                writer.TryAdd(ScopeLogKind.Waveform, 0, tail, 131072, 1000, "V", "Normal", 3);
            }
            var invalidView = ScopeSessionIndexedView.Open(invalid);
            var emptyBins = invalidView.View(invalidView.Epochs[0], 0, 196608, 16);
            var gapTimes = emptyBins.Seconds.Where((t, i) => double.IsNaN(emptyBins.Values[i])).ToArray();
            SelfTestHost.Check(emptyBins.IsEnvelope && emptyBins.Values.Contains(42)
                && gapTimes.Length > 1 && gapTimes.Distinct().Count() > 1
                && emptyBins.Seconds.Zip(emptyBins.Seconds.Skip(1), (a, b) => a <= b).All(x => x),
                "index: all-invalid wide bins keep distinct monotonically increasing source times");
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
            SelfTestHost.Check(exact && records[0].Unit == "V" && records[1].Unit == "A"
                && records[2].RateHz == 1000 && records[3].RateHz == 2000
                && records[4].Name == "Average" && ScopeSessionFormat.Inspect(path).Complete,
                "audit: real front-end V/A and HighRes/PeakDetect/Average values survive native roundtrip bit-exact");
            var bounded = ScopeSessionPreview.Read(path, true, true, 1);
            SelfTestHost.Check(!bounded.TimeAligned && bounded.Samples[0].Length == 1
                && bounded.Samples[1].Length == 1 && bounded.Samples[0][0] == high[0]
                && bounded.Samples[1][0] == peak[0],
                "audit: unequal-rate preview is not falsely synchronized and clips a frame to its per-channel cap");
            string csv = Path.Combine(dir, "processed.csv"), mat = Path.Combine(dir, "processed.mat");
            ScopeSessionExport.CsvFile(path, csv);
            ScopeSessionExport.MatFiles(path, mat);
            var vectors = new Dictionary<string, double[]>();
            for (int i = 0; i < expected.Length; i++) vectors.Add("r" + (i + 1).ToString("D8"), expected[i]);
            byte[] matBytes = File.ReadAllBytes(mat), matReference = MatExport.Bytes(vectors);
            SelfTestHost.Check(File.ReadAllLines(csv).Length == 1 + expected.Sum(x => x.Length)
                && matBytes.Skip(128).Take(matReference.Length - 128).SequenceEqual(matReference.Skip(128))
                && EmbeddedMatMetadata(matBytes, matReference.Length).Count == expected.Length,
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
            var enobMetrics = new double[ScopeSessionSelection.FftMetricCount];
            enobMetrics[6] = 42; enobMetrics[7] = 30; enobMetrics[8] = 4.7;
            bool noiseName = ScopeSessionSelection.RecordedMetricName(8, enobMetrics) == "ENOB (noise)";
            enobMetrics[6] = double.NaN;
            SelfTestHost.Check(noiseName
                && ScopeSessionSelection.RecordedMetricName(8, enobMetrics) == "ENOBst (sine-test)"
                && ScopeSessionSelection.RecordedMetricName(7, enobMetrics) == "SINAD",
                "scope FFT logger names noise-derived and SINAD-derived effective bits distinctly");
            string path = CreateFixture(dir);
            ScopeSessionInspection audit = ScopeSessionFormat.Inspect(path);
            SelfTestHost.Check(audit.Complete && !audit.Recovered && !audit.Legacy
                && audit.Warning == null && audit.ValidBytes == audit.TotalBytes && audit.Records == 12,
                "audit: clean stop has a validated completion marker and 12 independent frames");
            var records = ScopeSessionFormat.Read(path).ToArray();
            SelfTestHost.Check(records.Length == audit.Records && records[0].Kind == ScopeLogKind.ScopeInput
                && records[0].FirstIndex == -1 && records[1].Unit == "V" && records[2].Unit == "A"
                && records[2].FirstIndex == 102 && records[2].RateHz == 1000
                && records.Last().RateHz == 500 && records.Last().Name.Contains("Average"),
                "audit: two channels, quantities, input-vs-acquired, HighRes/decimation to Average/rate epoch");
            SelfTestHost.Check(records.Count(r => r.Kind == ScopeLogKind.FftMetric && r.Channel == 0) == 2
                && records.Count(r => r.Kind == ScopeLogKind.FftMetric && r.Channel == 1) == 2
                && records.Single(r => r.Kind == ScopeLogKind.FftDb).Values.Length == 3
                && records.Any(r => r.Kind == ScopeLogKind.FftMetric && r.Name == "FFT RMS" && r.Unit == "A"),
                "audit: per-channel FFT metric masks, physical units, independent spectrum bins");
            SelfTestHost.Check(records.Single(r => r.Kind == ScopeLogKind.Gap).Missing == 3
                && BitConverter.DoubleToInt64Bits(records[2].Values[1]) == BitConverter.DoubleToInt64Bits(-2.25),
                "audit: real gap ledger and bit-exact stored values");
            var both = ScopeSessionPreview.Read(path, true, true);
            var ch2 = ScopeSessionPreview.Read(path, false, true);
            SelfTestHost.Check(both.TimeAligned && both.FirstIndices[0] == 100 && both.FirstIndices[1] == 102
                && both.Samples[0].SequenceEqual(new[] { 0.125, -0.25 })
                && both.Samples[1].SequenceEqual(new[] { 1.5, -2.25, 2.5 })
                && ch2.Samples[0].Length == 0 && ch2.Samples[1].Length == 3,
                "audit: dual replay aligns recorded grid while each channel stops at its own gap/rate change");
            var csv = Path.Combine(dir, "dual.csv");
            var xlsx = Path.Combine(dir, "dual.xlsx");
            var mat = Path.Combine(dir, "dual.mat");
            ScopeSessionExport.CsvFile(path, csv);
            string compressed = Path.Combine(dir, "dual.csv.gz");
            ScopeSessionExport.CsvGzipFile(path, compressed);
            using (var input = new GZipStream(File.OpenRead(compressed), CompressionMode.Decompress))
            using (var copy = new MemoryStream())
            {
                input.CopyTo(copy);
                SelfTestHost.Check(copy.ToArray().SequenceEqual(File.ReadAllBytes(csv)),
                    "audit: compressed full CSV decompresses byte-for-byte to plain full CSV");
            }
            SelfTestHost.Check(ScopeSessionExport.ExcelFiles(path, xlsx) == 1
                && ScopeSessionExport.MatFiles(path, mat) == 1,
                "audit: native + CSV + Excel + MATLAB generated from one sealed session");
            string[] rows = File.ReadAllLines(csv);
            int expectedRows = 1 + records.Sum(r => r.Kind == ScopeLogKind.Gap ? 1 : r.Values.Length);
            SelfTestHost.Check(rows.Length == expectedRows && rows.Any(x => x.Contains("CH2,FftMetric,\"FFT RMS\",\"A\""))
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
                var strings = new XmlDocument();
                using (var stringsStream = zip.GetEntry("xl/sharedStrings.xml").Open()) strings.Load(stringsStream);
                SelfTestHost.Check(sheetRows.Count == expectedRows
                    && xml.SelectSingleNode("//s:c[@r='I2']/s:v", ns) != null
                    && xml.SelectSingleNode("//s:c[@r='D2' and @t='s']/s:v", ns) != null
                    && strings.InnerText.Contains("FFT RMS") && strings.InnerText.Contains("HighRes")
                    && xml.InnerText.Contains("-2.25"),
                    "audit: actual XLSX XML has every data row and channel/FFT/mode values");
            }
            // Independent MAT v5 writer is the reference for the matrix section;
            // the 128-byte description is intentionally different.
            var vectors = new Dictionary<string, double[]>();
            for (int i = 0; i < records.Length; i++) vectors.Add("r" + (i + 1).ToString("D8"), records[i].Values);
            byte[] expected = MatExport.Bytes(vectors), actual = File.ReadAllBytes(mat);
            var metadata = EmbeddedMatMetadata(actual, expected.Length);
            SelfTestHost.Check(actual.Skip(128).Take(expected.Length - 128).SequenceEqual(expected.Skip(128))
                && metadata.Count == records.Length
                && metadata["m00000003"].Contains("CH2,Waveform")
                && metadata.Values.Any(x => x.Contains("FFT RMS"))
                && !File.Exists(Path.Combine(dir, "dual-manifest.csv")),
                "audit: every MATLAB vector matches independent writer; embedded metadata maps every frame");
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
            SelfTestHost.Check(offset == original.Length && boundaries.Count == 13,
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
            SelfTestHost.Check(consistent && recovered >= 6 && original.SequenceEqual(File.ReadAllBytes(full)),
                "audit: byte-boundary power-cut matrix rejects torn tails and seals only verified prefixes without changing source");
            string changed = Path.Combine(crashDir, "bitflip.enflog");
            byte[] flipped = (byte[])original.Clone();
            int secondStart = boundaries[0];
            flipped[secondStart + 4 + 10] ^= 0x20; // inside signed index/ticks; length stays plausible
            File.WriteAllBytes(changed, flipped);
            var corruption = ScopeSessionFormat.Inspect(changed);
            SelfTestHost.Check(!corruption.Complete && corruption.ValidBytes == secondStart
                && corruption.Warning.Contains("checksum")
                && ScopeSessionFormat.ReadRecoverable(changed).Count() == 1,
                "audit: interior bit flip is checksum-detected; not exported or treated as a clean session");
            string bitSaved = Path.Combine(crashDir, "bitflip-recovered.enflog");
            ScopeSessionFormat.Recover(changed, bitSaved);
            SelfTestHost.Check(ScopeSessionFormat.Inspect(bitSaved).Recovered
                && ScopeSessionFormat.Read(bitSaved).Count() == 1,
                "audit: bit-flipped file recovers only the complete verified frame before corruption");
            string recoveredCsv = Path.Combine(crashDir, "bitflip-recovered.csv");
            string recoveredXlsx = Path.Combine(crashDir, "bitflip-recovered.xlsx");
            string recoveredMat = Path.Combine(crashDir, "bitflip-recovered.mat");
            ScopeSessionExport.CsvFile(bitSaved, recoveredCsv);
            ScopeSessionExport.ExcelFiles(bitSaved, recoveredXlsx);
            ScopeSessionExport.MatFiles(bitSaved, recoveredMat);
            SelfTestHost.Check(File.ReadAllLines(recoveredCsv).Length == 3
                && File.Exists(recoveredXlsx) && File.Exists(recoveredMat),
                "audit: restored prefix is a sealed, exportable native file; incomplete suffix is absent");
            string extra = Path.Combine(crashDir, "after-end.enflog");
            File.WriteAllBytes(extra, original.Concat(new byte[] { 0x2A }).ToArray());
            var invalidEnd = ScopeSessionFormat.Inspect(extra);
            SelfTestHost.Check(!invalidEnd.Complete && invalidEnd.Warning.Contains("follow")
                && invalidEnd.ValidBytes == boundaries[boundaries.Count - 2],
                "audit: bytes after clean completion are not misreported as a complete file");
            string headerOnly = Path.Combine(crashDir, "header-only.enflog");
            File.WriteAllBytes(headerOnly, original.Take(8).ToArray());
            bool emptyRefused = false;
            try { ScopeSessionFormat.Recover(headerOnly, Path.Combine(crashDir, "empty-save.enflog")); }
            catch (InvalidDataException) { emptyRefused = true; }
            SelfTestHost.Check(emptyRefused, "audit: header-only crash cannot invent lost samples");
            string existing = Path.Combine(crashDir, "existing.enflog");
            File.WriteAllText(existing, "DO NOT OVERWRITE");
            bool protectedDestination = false;
            try { ScopeSessionFormat.Recover(changed, existing); }
            catch (IOException) { protectedDestination = true; }
            SelfTestHost.Check(protectedDestination && File.ReadAllText(existing) == "DO NOT OVERWRITE"
                && Directory.GetFiles(crashDir, "*.partial-*").Length == 0,
                "audit: recovery never replaces existing output or leaves failed temporary files");
        }
        private static Dictionary<string, string> EmbeddedMatMetadata(byte[] data, int offset)
        {
            var result = new Dictionary<string, string>();
            while (offset < data.Length)
            {
                if (BitConverter.ToInt32(data, offset) != 14) throw new InvalidDataException("Missing miMATRIX");
                int end = checked(offset + 8 + BitConverter.ToInt32(data, offset + 4));
                int pos = offset + 8 + 16 + 16; // array flags and dimensions
                if (BitConverter.ToInt32(data, pos) != 1) throw new InvalidDataException("Missing variable name");
                int n = BitConverter.ToInt32(data, pos + 4);
                string name = Encoding.ASCII.GetString(data, pos + 8, n);
                pos += 8 + ((n + 7) / 8) * 8;
                if (BitConverter.ToInt32(data, pos) != 2) throw new InvalidDataException("Missing uint8 metadata");
                int length = BitConverter.ToInt32(data, pos + 4);
                string text = Encoding.UTF8.GetString(data, pos + 8, length);
                if (pos + 8 + ((length + 7) / 8) * 8 != end) throw new InvalidDataException("Metadata element length");
                if (name == "meta_schema") SelfTestHost.Check(text.Contains("utc_ticks") && text.Contains("first_index"),
                    "audit: MAT metadata schema embeds exact UTC ticks and index fields");
                else result.Add(name, text);
                offset = end;
            }
            if (offset != data.Length) throw new InvalidDataException("MAT trailing bytes");
            return result;
        }
        private static void PreviewExport(string dir)
        {
            string source = Path.Combine(dir, "preview.enflog");
            using (var writer = new ScopeSessionWriter(source))
            {
                writer.TryAdd(ScopeLogKind.Waveform, 0, new[] { 5.0, 2.0, 7.0 }, 0, 1000, "V", "acquired", 1);
                writer.TryAdd(ScopeLogKind.Waveform, 0, new[] { 4.0, 9.0, 3.0 }, 3, 1000, "V", "acquired", 2);
                writer.TryAdd(ScopeLogKind.Waveform, 1, new[] { double.NaN, double.PositiveInfinity }, 0, 1000, "V", "acquired", 3);
                writer.NoteGap(0, 2, 6, 1000, "V", 4);
                writer.TryAdd(ScopeLogKind.Waveform, 0, new[] { -5.0 }, 8, 1000, "V", "acquired", 5);
            }
            // A synthetic byte estimate forces stride=5 across two native frames.
            // Public conversion uses the real inspected source size instead.
            const long byteEstimate = 8L * 60000 * 4;
            string csv = Path.Combine(dir, "preview.csv"), xlsx = Path.Combine(dir, "preview.xlsx");
            ScopeSessionExport.CsvPreviewFile(source, csv, byteEstimate);
            ScopeSessionExport.ExcelPreviewFile(source, xlsx, byteEstimate);
            string[] lines = File.ReadAllLines(csv);
            SelfTestHost.Check(lines.Length == 7 && lines[0].Contains("bucket_samples,selection,nonfinite_count")
                && lines.Any(x => x.Contains("CH1,Waveform") && x.Contains(",1,1000,2,,5,min,0"))
                && lines.Any(x => x.Contains("CH1,Waveform") && x.Contains(",1,1000,9,,5,max,0"))
                && lines.Any(x => x.Contains("CH2,Waveform") && x.Contains(",0,1000,\"NaN\",,2,nonfinite,2"))
                && lines.Any(x => x.Contains("CH1,Gap") && x.Contains(",2,0,gap,0"))
                && ScopeSessionFormat.Read(source).Where(r => r.Kind == ScopeLogKind.Waveform).Sum(r => r.Values.Length) == 9,
                "audit: view spans frames, preserves true extrema/index/gaps and reports lossy/non-finite counts; native remains exact");
            SelfTestHost.Check(WorkbookRows(xlsx) == lines.Length && WorkbookValue(xlsx, 1, 1) == "2"
                && WorkbookValue(xlsx, 1, 2) == "9" && WorkbookCellRef(xlsx, "I2") == "2",
                "audit: bounded Excel view carries selected values into explicit cell coordinates");
            string viaConversion = Path.Combine(dir, "preview-converted.xlsx");
            ScopeSessionConversion.Convert(source, viaConversion, ScopeSessionOutputFormat.ExcelPreview);
            SelfTestHost.Check(WorkbookRows(viaConversion) > 1 && File.Exists(viaConversion)
                && !Directory.GetFiles(dir, "*.partial-*").Any(),
                "audit: Excel-friendly conversion publishes one complete workbook without staging debris");
            using (var cancelled = new CancellationTokenSource())
            {
                cancelled.Cancel();
                string target = Path.Combine(dir, "preview-cancel.csv");
                bool aborted = false;
                try { ScopeSessionExport.CsvPreviewFile(source, target, byteEstimate, cancelled.Token); }
                catch (OperationCanceledException) { aborted = true; }
                SelfTestHost.Check(aborted && !File.Exists(target) && !Directory.GetFiles(dir, "*.partial-*").Any(),
                    "audit: cancelling a preview cannot publish a partial file");
            }
        }
        private static void PreviewUnknownGridSeam(string dir)
        {
            string source = Path.Combine(dir, "preview-unknown-seam.enflog");
            using (var writer = new ScopeSessionWriter(source))
            {
                writer.TryAdd(ScopeLogKind.Waveform, 0, new[] { 5.0, 2.0 }, 0, 1000, "V", "acquired", 1);
                writer.TryAdd(ScopeLogKind.Waveform, 0, new[] { 20.0, 21.0 }, -1, 1000, "V", "acquired", 2);
                writer.TryAdd(ScopeLogKind.Waveform, 0, new[] { 7.0, 9.0 }, 2, 1000, "V", "acquired", 3);
            }
            const long estimate = 8L * 60000 * 4; // stride 5: every two-value frame must be its own bucket
            string csv = Path.Combine(dir, "preview-unknown-seam.csv");
            string xlsx = Path.Combine(dir, "preview-unknown-seam.xlsx");
            ScopeSessionExport.CsvPreviewFile(source, csv, estimate);
            ScopeSessionExport.ExcelPreviewFile(source, xlsx, estimate);
            var lines = File.ReadAllLines(csv);
            bool order = lines.Length == 7;
            string[] values = { "5", "2", "20", "21", "7", "9" };
            for (int i = 0; order && i < values.Length; i++)
            {
                string[] fields = lines[i + 1].Split(',');
                order &= fields.Length == 13 && fields[8] == values[i] && fields[10] == "2"
                    && WorkbookValue(xlsx, 1, i + 1) == values[i];
            }
            var indexed = ScopeSessionIndexedView.Open(source);
            SelfTestHost.Check(order && WorkbookRows(xlsx) == 7 && indexed.Epochs.Count == 3
                && ScopeSessionPreview.Read(source, true, false).Samples[0].SequenceEqual(new[] { 5.0, 2.0 }),
                "session preview exports never join indexed frames across an unindexed waveform",
                "csv rows=" + lines.Length + " indexed epochs=" + indexed.Epochs.Count);
        }

        private static void OneFileExport(string dir)
        {
            string source = Path.Combine(dir, "multi-sheet.enflog");
            using (var writer = new ScopeSessionWriter(source))
                writer.TryAdd(ScopeLogKind.Waveform, 0, new[] { 0.125, -2.5, 3.0, 0.0,
                    1.0, 2.0, 3.0, 4.0, 5.0, 6.0 }, 100, 2000000, "V", "acquired", 1);
            string output = Path.Combine(dir, "multi-sheet.xlsx");
            int sheets = ScopeSessionExport.ExcelWorkbook(source, output, 4);
            SelfTestHost.Check(sheets == 3 && File.Exists(output) && WorkbookRows(output, 1) == 5
                && WorkbookRows(output, 2) == 5 && WorkbookRows(output, 3) == 3
                && WorkbookValue(output, 1, 4) == "0" && WorkbookValue(output, 2, 1) == "1"
                && WorkbookValue(output, 2, 4) == "4" && WorkbookValue(output, 3, 1) == "5"
                && Directory.GetFiles(dir, "multi-sheet*.xlsx").Length == 1
                && Directory.GetFiles(dir, "*.partial-*").Length == 0,
                "audit: sheet rollover retains all 10 rows in ONE readable XLSX with 3 sheets");
            using (var cancelled = new CancellationTokenSource())
            {
                string cancelSource = Path.Combine(dir, "cancel-source.enflog");
                using (var writer = new ScopeSessionWriter(cancelSource))
                    writer.TryAdd(ScopeLogKind.Waveform, 0, new double[20000], 0, 2000000, "V", "acquired", 1);
                bool aborted = false;
                string target = Path.Combine(dir, "cancelled.xlsx");
                try { ScopeSessionExport.ExcelFiles(cancelSource, target, cancelled.Token,
                    (done, total) => cancelled.Cancel()); }
                catch (OperationCanceledException) { aborted = true; }
                SelfTestHost.Check(aborted && !File.Exists(target)
                    && Directory.GetFiles(dir, "*.partial-*").Length == 0,
                    "audit: cancelling an in-progress workbook removes its staged file and keeps native data");
                using (var previewCancel = new CancellationTokenSource())
                {
                    string previewTarget = Path.Combine(dir, "cancelled-view.xlsx");
                    bool viewAborted = false;
                    try { ScopeSessionExport.ExcelPreviewFile(cancelSource, previewTarget, 0,
                        previewCancel.Token, (done, total) => previewCancel.Cancel()); }
                    catch (OperationCanceledException) { viewAborted = true; }
                    SelfTestHost.Check(viewAborted && !File.Exists(previewTarget)
                        && Directory.GetFiles(dir, "*.partial-*").Length == 0,
                        "audit: cancelling an in-progress Excel view removes its staged ZIP");
                }
                bool csvCancelled = false, matCancelled = false, xlsxCancelled = false;
                string csv = Path.Combine(dir, "cancelled.csv"), mat = Path.Combine(dir, "cancelled.mat");
                try { ScopeSessionExport.CsvFile(source, csv, cancelled.Token); }
                catch (OperationCanceledException) { csvCancelled = true; }
                bool gzipCancelled = false;
                string compressedTarget = Path.Combine(dir, "cancelled.csv.gz");
                try { ScopeSessionExport.CsvGzipFile(source, compressedTarget, cancelled.Token); }
                catch (OperationCanceledException) { gzipCancelled = true; }
                try { ScopeSessionExport.MatFiles(source, mat, cancelled.Token); }
                catch (OperationCanceledException) { matCancelled = true; }
                try { ScopeSessionExport.ExcelFiles(source, Path.Combine(dir, "cancelled-before.xlsx"), cancelled.Token); }
                catch (OperationCanceledException) { xlsxCancelled = true; }
                SelfTestHost.Check(csvCancelled && gzipCancelled && matCancelled && xlsxCancelled && !File.Exists(csv)
                    && !File.Exists(compressedTarget) && !File.Exists(mat)
                    && !File.Exists(Path.Combine(dir, "cancelled-before.xlsx"))
                    && Directory.GetFiles(dir, "*.partial-*").Length == 0,
                    "audit: cancelling CSV/MAT/Excel creates no published partial outputs");
            }
        }
        private static string WorkbookValue(string path, int sheetNumber, int dataRow)
        {
            using (var zip = ZipFile.OpenRead(path))
            using (var stream = zip.GetEntry("xl/worksheets/sheet" + sheetNumber + ".xml").Open())
            {
                var xml = new XmlDocument(); xml.Load(stream);
                var ns = new XmlNamespaceManager(xml.NameTable);
                ns.AddNamespace("s", "http://schemas.openxmlformats.org/spreadsheetml/2006/main");
                var cell = xml.SelectSingleNode("//s:sheetData/s:row[" + (dataRow + 1) + "]/s:c[9]/s:v", ns);
                return cell == null ? null : cell.InnerText;
            }
        }
        private static void OfflineConverter(string dir)
        {
            string folder = Path.Combine(dir, "offline-converter");
            Directory.CreateDirectory(folder);
            string source = CreateFixture(folder);
            byte[] original = File.ReadAllBytes(source);
            string stem = Path.Combine(folder, "converted");
            long calls = 0;
            foreach (ScopeSessionOutputFormat format in new[] { ScopeSessionOutputFormat.Csv,
                ScopeSessionOutputFormat.Excel, ScopeSessionOutputFormat.Mat, ScopeSessionOutputFormat.CsvGzip })
            {
                string target = stem + ScopeSessionConversion.Extension(format);
                ScopeSessionInspection info = ScopeSessionConversion.Convert(source, target, format,
                    default(CancellationToken), (done, total) => calls++);
                SelfTestHost.Check(info.Complete && !info.Recovered && File.Exists(target),
                    "audit: offline " + format + " conversion from a sealed native session publishes one file");
            }
            SelfTestHost.Check(calls > 0 && Directory.GetFiles(folder).Length == 5
                && File.ReadAllBytes(source).SequenceEqual(original),
                "audit: independent offline conversions produce exactly five files without changing native source");
            // Mirror the recorder's Windows share contract with a deterministic open
            // write handle. A reader using FileShare.Read here fails with a sharing
            // violation even though the writer explicitly permits reads.
            using (var heldWriter = new FileStream(source, FileMode.Open, FileAccess.Write, FileShare.Read))
            {
                SelfTestHost.Check(ScopeSessionFormat.Inspect(source).Complete
                    && ScopeSessionFormat.Read(source).Count() == 12,
                    "audit: inspection and frame reads share a sealed log with a native write handle");
                var indexed = ScopeSessionIndexedView.Open(source);
                SelfTestHost.Check(indexed.Epochs.Count > 0
                    && indexed.ReadRange(indexed.Epochs[0], 0, 1).Length == 1,
                    "audit: indexed playback shares a sealed log with a native write handle");
            }
            string active = Path.Combine(folder, "still-recording.enflog");
            using (var live = new ScopeSessionWriter(active))
            {
                live.TryAdd(ScopeLogKind.Waveform, 0, new[] { 3.0 }, 0, 1000, "V", "live", 1);
                ScopeSessionInspection activeInspection = ScopeSessionFormat.Inspect(active);
                SelfTestHost.Check(!activeInspection.Complete && !activeInspection.Legacy,
                    "audit: a readable recording without its completion marker remains unsealed");
                bool unsealedRefused = false;
                try { ScopeSessionConversion.Convert(active, Path.Combine(folder, "premature.csv"), ScopeSessionOutputFormat.Csv); }
                catch (InvalidDataException) { unsealedRefused = true; }
                ScopeSessionConversion.Convert(source, Path.Combine(folder, "while-live.csv"), ScopeSessionOutputFormat.Csv);
                live.TryAdd(ScopeLogKind.Waveform, 0, new[] { 4.0 }, 1, 1000, "V", "live", 2);
                SelfTestHost.Check(unsealedRefused && !File.Exists(Path.Combine(folder, "premature.csv"))
                    && ScopeSessionFormat.Read(source).Count() == 12,
                    "audit: offline conversion works while another native writer records; the active file is refused");
            }
            SelfTestHost.Check(ScopeSessionFormat.Read(active).Where(r => r.Kind == ScopeLogKind.Waveform)
                .SelectMany(r => r.Values).SequenceEqual(new[] { 3.0, 4.0 }),
                "audit: simultaneous conversion does not alter the active writer's sample values");
            bool wrongExtension = false;
            try { ScopeSessionConversion.Convert(source, Path.Combine(folder, "wrong.mat"), ScopeSessionOutputFormat.Excel); }
            catch (ArgumentException) { wrongExtension = true; }
            SelfTestHost.Check(wrongExtension && !File.Exists(Path.Combine(folder, "wrong.mat")),
                "audit: format selector and destination extension must agree");
            bool collision = false;
            try { ScopeSessionConversion.Convert(source, stem + ".csv", ScopeSessionOutputFormat.Csv); }
            catch (IOException) { collision = true; }
            SelfTestHost.Check(collision && File.ReadAllBytes(source).SequenceEqual(original),
                "audit: converter refuses existing output without replacing data");
            string broken = Path.Combine(folder, "broken.enflog");
            File.WriteAllBytes(broken, original.Take(original.Length - 3).ToArray());
            bool refused = false;
            string wrong = Path.Combine(folder, "broken.xlsx");
            try { ScopeSessionConversion.Convert(broken, wrong, ScopeSessionOutputFormat.Excel); }
            catch (InvalidDataException) { refused = true; }
            SelfTestHost.Check(refused && !File.Exists(wrong)
                && Directory.GetFiles(folder, "*.partial-*").Length == 0,
                "audit: converter rejects interrupted source before creating any output");
            string restored = Path.Combine(folder, "restored.enflog");
            ScopeSessionFormat.Recover(broken, restored);
            var recovered = ScopeSessionConversion.Convert(restored, Path.Combine(folder, "restored.csv"),
                ScopeSessionOutputFormat.Csv);
            SelfTestHost.Check(recovered.Recovered && File.ReadAllLines(Path.Combine(folder, "restored.csv")).Length > 1,
                "audit: verified recovered native prefix can be converted independently and stays marked recovered");
        }
        private static string WorkbookCellRef(string path, string address)
        {
            using (var zip = ZipFile.OpenRead(path))
            using (var sheet = zip.GetEntry("xl/worksheets/sheet1.xml").Open())
            {
                var xml = new XmlDocument(); xml.Load(sheet);
                var ns = new XmlNamespaceManager(xml.NameTable);
                ns.AddNamespace("s", "http://schemas.openxmlformats.org/spreadsheetml/2006/main");
                var cell = xml.SelectSingleNode("//s:c[@r='" + address + "']/s:v", ns);
                return cell == null ? null : cell.InnerText;
            }
        }
        private static int WorkbookRows(string path, int sheetNumber = 1)
        {
            int rows = 0;
            using (var zip = ZipFile.OpenRead(path))
            using (var sheet = XmlReader.Create(zip.GetEntry("xl/worksheets/sheet" + sheetNumber + ".xml").Open()))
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
            SelfTestHost.Check(inspection.Legacy && inspection.Complete && inspection.Warning.Contains("no frame checksums")
                && records.Length == 1 && records[0].Values[0] == 0.625,
                "audit: legacy ENFLOG1 remains readable but is honestly labelled unchecksummed");
            bool refused = false;
            string destination = Path.Combine(dir, "legacy-recovered.enflog");
            try { ScopeSessionFormat.Recover(legacy, destination); }
            catch (InvalidDataException) { refused = true; }
            SelfTestHost.Check(refused && !File.Exists(destination),
                "audit: unchecksummed legacy data cannot be laundered into a verified recovered session");
        }
    }
}
