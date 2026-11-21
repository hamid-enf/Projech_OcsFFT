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
            SelfTest.Section("Scope session multi-stream logger");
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
                SelfTest.Check(records.Length == 5 && records[0].Values[0] == 1.25
                    && records[1].Kind == ScopeLogKind.Gap && records[1].Missing == 7
                    && records[2].FirstIndex == 100 && records[2].RateHz == 1000
                    && records[0].Unit == "A" && records[3].Channel == 1,
                    "session: ordered two-channel roundtrip, index/rate/unit/gap and independent buffer copy");
                string csv = Path.Combine(dir, "run.csv");
                ScopeSessionExport.CsvFile(log, csv);
                string text = File.ReadAllText(csv);
                SelfTest.Check(text.Contains("CH2,Measurement") && text.Contains("acquisition_gap")
                    && text.Contains("1.25") && text.Contains("-60"),
                    "session: external text has measurements, FFT, gaps and exact values");
                string xlsx = Path.Combine(dir, "run.xlsx");
                SelfTest.Check(ScopeSessionExport.ExcelFiles(log, xlsx) == 1, "session: Excel workbook produced");
                using (var zip = ZipFile.OpenRead(xlsx))
                {
                    var sheet = zip.GetEntry("xl/worksheets/sheet1.xml");
                    SelfTest.Check(sheet != null, "session: Excel ZIP has worksheet");
                    using (var xml = XmlReader.Create(sheet.Open())) while (xml.Read()) { }
                }
                string mat = Path.Combine(dir, "run.mat");
                SelfTest.Check(ScopeSessionExport.MatFiles(log, mat) == 1
                    && File.ReadAllText(Path.Combine(dir, "run-manifest.csv")).Contains("CH2")
                    && Encoding.ASCII.GetString(File.ReadAllBytes(mat), 0, 6) == "MATLAB",
                    "session: MAT v5 + variable metadata manifest");
                string bad = Path.Combine(dir, "bad.enflog");
                byte[] bytes = File.ReadAllBytes(log);
                File.WriteAllBytes(bad, bytes.Take(bytes.Length - 3).ToArray());
                bool refused = false;
                try { ScopeSessionFormat.Read(bad).ToArray(); }
                catch (InvalidDataException) { refused = true; }
                SelfTest.Check(refused, "session: incomplete tail refused rather than silently truncated");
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
                SelfTest.Check(withinBudget, "session: bounded writer never grows past its queue budget");
                long marked = ScopeSessionFormat.Read(pressure)
                    .Where(r => r.Kind == ScopeLogKind.Gap && r.Name.StartsWith("writer_backpressure"))
                    .Sum(r => r.Missing);
                SelfTest.Check(marked == bounded.RefusedValues,
                    "session: all refused values are counted in the per-stream gap ledger");
            }
            finally { try { Directory.Delete(dir, true); } catch (IOException) { } }
        }
    }
}
