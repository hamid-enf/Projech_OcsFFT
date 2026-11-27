using System;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;
using System.Xml;
using Enf.OcsFFT.Core.Capture;

namespace Enf.OcsFFT.Core
{
    internal static class ScopeSessionLogTests
    {
        public static void Run()
        {
            SelfTestHost.Section("Scope session multi-stream logger");
            string dir = Path.Combine(Path.GetTempPath(), "enf-session-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(dir);
            try
            {
                string log = Path.Combine(dir, "run.enflog");
                long ticks = DateTime.UtcNow.Ticks;
                using (var writer = new ScopeSessionWriter(log))
                {
                    double[] a = { 1.25, -2.5, 0.125 };
                    writer.TryAdd(ScopeLogKind.ScopeInput, 0, a, -1, 2000, "A", "input", ticks);
                    writer.NoteGap(0, 7, 100, 1000, "A", ticks);
                    writer.TryAdd(ScopeLogKind.Waveform, 0, a, 100, 1000, "A", "acquired", ticks);
                    a[0] = 999; // queued samples must NOT alias the producer's reused buffer
                    writer.TryAdd(ScopeLogKind.Measurement, 1, new[] { 0.25 }, -1, 1, "V", "RMS", ticks);
                    writer.TryAdd(ScopeLogKind.FftDb, 1, new[] { -60.0, -20.0 }, 0, 100, "dB", "fft", ticks);
                }
                var records = ScopeSessionFormat.Read(log).ToArray();
                SelfTestHost.Check(records.Length == 5 && records[0].Values[0] == 1.25
                    && records[1].Kind == ScopeLogKind.Gap && records[1].Missing == 7
                    && records[2].FirstIndex == 100 && records[2].RateHz == 1000
                    && records[0].Unit == "A" && records[3].Channel == 1,
                    "session: ordered two-channel roundtrip, index/rate/unit/gap and independent buffer copy");
                string csv = Path.Combine(dir, "run.csv");
                ScopeSessionExport.CsvFile(log, csv);
                string text = File.ReadAllText(csv);
                SelfTestHost.Check(text.Contains("CH2,Measurement") && text.Contains("acquisition_gap")
                    && text.Contains("1.25") && text.Contains("-60"),
                    "session: external text has measurements, FFT, gaps and exact values");
                string xlsx = Path.Combine(dir, "run.xlsx");
                SelfTestHost.Check(ScopeSessionExport.ExcelFiles(log, xlsx) == 1, "session: Excel workbook produced");
                using (var zip = ZipFile.OpenRead(xlsx))
                {
                    var sheet = zip.GetEntry("xl/worksheets/sheet1.xml");
                    SelfTestHost.Check(sheet != null, "session: Excel ZIP has worksheet");
                    using (var xml = XmlReader.Create(sheet.Open())) while (xml.Read()) { }
                }
                string mat = Path.Combine(dir, "run.mat");
                SelfTestHost.Check(ScopeSessionExport.MatFiles(log, mat) == 1
                    && !File.Exists(Path.Combine(dir, "run-manifest.csv"))
                    && Encoding.ASCII.GetString(File.ReadAllBytes(mat), 0, 6) == "MATLAB",
                    "session: one MAT v5 file with no external manifest");
                string bad = Path.Combine(dir, "bad.enflog");
                byte[] bytes = File.ReadAllBytes(log);
                File.WriteAllBytes(bad, bytes.Take(bytes.Length - 3).ToArray());
                bool refused = false;
                try { ScopeSessionFormat.Read(bad).ToArray(); }
                catch (InvalidDataException) { refused = true; }
                SelfTestHost.Check(refused, "session: incomplete tail refused rather than silently truncated");
                string pressure = Path.Combine(dir, "pressure.enflog");
                var block = new double[ScopeSessionFormat.MaxValues];
                var bounded = new ScopeSessionWriter(pressure, block.Length * 8L + 2400);
                bool withinBudget = true;
                for (int i = 0; i < 150; i++)
                {
                    bounded.TryAdd(ScopeLogKind.Waveform, 0, block, (long)i * block.Length,
                        1000, "V", "acquired", ticks);
                    withinBudget &= bounded.QueuedBytes <= block.Length * 8L + 2400;
                }
                bounded.Complete();
                SelfTestHost.Check(withinBudget, "session: bounded writer never grows past its queue budget");
                long marked = ScopeSessionFormat.Read(pressure)
                    .Where(r => r.Kind == ScopeLogKind.Gap && r.Name.StartsWith("writer_backpressure"))
                    .Sum(r => r.Missing);
                SelfTestHost.Check(marked == bounded.RefusedValues,
                    "session: all refused values are counted in the per-stream gap ledger");
                SelfTestHost.Check(ScopeSessionWriter.SaturatingCount(long.MaxValue - 2, 7) == long.MaxValue
                    && ScopeSessionWriter.SaturatingCount(7, 9) == 16,
                    "session: acquisition/backpressure counters saturate rather than wrap a gap negative");
                string maximumGap = Path.Combine(dir, "max-gap.enflog");
                using (var writer = new ScopeSessionWriter(maximumGap))
                {
                    writer.TryAdd(ScopeLogKind.Waveform, 0, new[] { 1.0 }, 0, 1000, "V", "Sample", ticks);
                    writer.NoteGap(0, long.MaxValue, -1, 1000, "V", ticks);
                    writer.TryAdd(ScopeLogKind.Waveform, 0, new[] { 2.0 }, 1, 1000, "V", "Sample", ticks);
                }
                var maxRecords = ScopeSessionFormat.Read(maximumGap).ToArray();
                var maxView = ScopeSessionIndexedView.Open(maximumGap);
                var maxPreview = ScopeSessionPreview.Read(maximumGap, true, false);
                SelfTestHost.Check(maxRecords.Length == 3
                    && maxRecords[1].Kind == ScopeLogKind.Gap
                    && maxRecords[1].Missing == long.MaxValue
                    && maxRecords[1].Name == "acquisition_gap_at_least"
                    && maxView.Epochs.Count == 2 && maxPreview.Samples[0].SequenceEqual(new[] { 1.0 }),
                    "session: at-least gap splits both indexed browser and bounded preview");
                // Recompute a VALID CRC after forging a negative gap. This
                // is not a checksum failure: the reader must reject the
                // impossible semantic payload itself.
                byte[] forged = File.ReadAllBytes(maximumGap);
                int gapStart = 8 + 4 + BitConverter.ToInt32(forged, 8);
                int gapSize = BitConverter.ToInt32(forged, gapStart);
                Array.Copy(BitConverter.GetBytes(-1L), 0, forged, gapStart + 30, 8);
                uint crc = 0xFFFFFFFFu;
                for (int i = gapStart + 4; i < gapStart + gapSize; i++)
                {
                    crc ^= forged[i];
                    for (int bit = 0; bit < 8; bit++)
                        crc = (crc & 1) != 0 ? (crc >> 1) ^ 0xEDB88320u : crc >> 1;
                }
                Array.Copy(BitConverter.GetBytes(~crc), 0, forged, gapStart + 4 + gapSize - 4, 4);
                string malformed = Path.Combine(dir, "negative-gap.enflog");
                File.WriteAllBytes(malformed, forged);
                var negative = ScopeSessionFormat.Inspect(malformed);
                SelfTestHost.Check(!negative.Complete && negative.Warning.Contains("Invalid session record payload"),
                    "session: even CRC-valid negative gap counts cannot masquerade as a verified file");
                string unknown = Path.Combine(dir, "unknown-grid.enflog");
                using (var writer = new ScopeSessionWriter(unknown))
                {
                    writer.TryAdd(ScopeLogKind.Waveform, 0, new[] { 11.0, 12.0 }, -1, 1000, "V", "Sample", ticks);
                    writer.TryAdd(ScopeLogKind.Waveform, 0, new[] { 13.0 }, -1, 1000, "V", "Sample", ticks);
                }
                SelfTestHost.Check(ScopeSessionIndexedView.Open(unknown).Epochs.Count == 2
                    && ScopeSessionPreview.Read(unknown, true, false).Samples[0].SequenceEqual(new[] { 11.0, 12.0 }),
                    "session: preview cannot join two unindexed waveform frames into one time grid");
                string units = Path.Combine(dir, "unit-switch.enflog");
                using (var writer = new ScopeSessionWriter(units))
                {
                    writer.TryAdd(ScopeLogKind.Waveform, 0, new[] { 1.0 }, 0, 1000, "V", "Sample", ticks);
                    writer.TryAdd(ScopeLogKind.Waveform, 0, new[] { 2.0 }, 1, 1000, "A", "Sample", ticks);
                }
                var unitPreview = ScopeSessionPreview.Read(units, true, false);
                SelfTestHost.Check(ScopeSessionIndexedView.Open(units).Epochs.Count == 2
                    && unitPreview.Samples[0].SequenceEqual(new[] { 1.0 }) && unitPreview.Units[0] == "V",
                    "session: preview never relabels a later ampere sample as the earlier volt epoch");
                string boundary = Path.Combine(dir, "grid-limit.enflog");
                using (var writer = new ScopeSessionWriter(boundary))
                {
                    writer.TryAdd(ScopeLogKind.Waveform, 0, new[] { 1.0, 2.0 }, long.MaxValue - 1,
                        1000, "V", "Sample", ticks);
                    writer.TryAdd(ScopeLogKind.Waveform, 0, new[] { 3.0 }, -1,
                        1000, "V", "Sample", ticks);
                }
                SelfTestHost.Check(ScopeSessionPreview.Read(boundary, true, false).Samples[0]
                    .SequenceEqual(new[] { 1.0, 2.0 }),
                    "session: final representable sample ends preview without wrapping to an unknown grid");
                string invalidGrid = Path.Combine(dir, "grid-overflow.enflog");
                using (var writer = new ScopeSessionWriter(invalidGrid))
                    writer.TryAdd(ScopeLogKind.Waveform, 0, new[] { 1.0, 2.0, 3.0 },
                        long.MaxValue - 1, 1000, "V", "Sample", ticks);
                bool gridRefused = false;
                try { ScopeSessionPreview.Read(invalidGrid, true, false); }
                catch (InvalidDataException) { gridRefused = true; }
                SelfTestHost.Check(gridRefused, "session: preview refuses a frame crossing the Int64 grid limit");
            }
            finally { try { Directory.Delete(dir, true); } catch (IOException) { } }
        }
    }
}
