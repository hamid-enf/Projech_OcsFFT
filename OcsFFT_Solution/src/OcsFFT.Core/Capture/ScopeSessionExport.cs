// Offline exports. These run AFTER the session writer closes, never in acquisition/render.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Text;
using System.Threading;
using System.Xml;

namespace Enf.OcsFFT.Core.Capture
{
    /// <summary>Excel is not an unbounded full-rate oscilloscope sample store.
    /// The verified native session remains available when this limit is reached.</summary>
    public sealed class ScopeSessionExcelLimitException : InvalidOperationException
    {
        public ScopeSessionExcelLimitException(long limit)
            : base("Excel export exceeds " + limit.ToString("N0", CultureInfo.InvariantCulture)
                + " rows (more than " + ((limit + 249999) / 250000).ToString(CultureInfo.InvariantCulture)
                + " workbooks). The complete native .enflog is retained; select a smaller stream/interval or use CSV/MAT.") { }
    }

    public static class ScopeSessionExport
    {
        // Four 250k-row books can already take minutes and substantial disk space.
        // Exceeding this threshold skips Excel honestly; never truncate values.
        public const long MaxAutomaticExcelRows = 1000000;
        private static readonly CultureInfo Inv = CultureInfo.InvariantCulture;
        private static string Num(double n) { return n.ToString("R", Inv); }
        private static string Csv(string s) { return "\"" + (s ?? "").Replace("\"", "\"\"") + "\""; }
        private static string Stem(string path) { return System.IO.Path.Combine(System.IO.Path.GetDirectoryName(path), System.IO.Path.GetFileNameWithoutExtension(path)); }
        private static string Date(long ticks) { return new DateTime(ticks, DateTimeKind.Utc).ToString("o", Inv); }
        // Rows are independently addressable. FFT index is bin index; FFT rate is bin width (Hz),
        // waveform rate is samples/s. Gap rows carry missing values, never fabricated zero samples.
        public static void CsvFile(string source, string destination,
            CancellationToken cancellation = default(CancellationToken))
        {
            if (File.Exists(destination)) throw new IOException("CSV output already exists: " + destination);
            string staged = destination + ".partial-" + Guid.NewGuid().ToString("N");
            try
            {
                using (var w = new StreamWriter(new FileStream(staged, FileMode.CreateNew, FileAccess.Write, FileShare.None, 65536), new UTF8Encoding(false)))
                {
                    w.WriteLine("utc_iso,channel,kind,name,unit,first_index,offset,rate_hz,value,missing");
                    foreach (var r in ScopeSessionFormat.Read(source))
                    {
                        cancellation.ThrowIfCancellationRequested();
                        if (r.Kind == ScopeLogKind.Gap) { Row(w, r, -1, double.NaN); continue; }
                        for (int i = 0; i < r.Values.Length; i++)
                        {
                            if ((i & 4095) == 0) cancellation.ThrowIfCancellationRequested();
                            Row(w, r, i, r.Values[i]);
                        }
                    }
                }
                cancellation.ThrowIfCancellationRequested();
                File.Move(staged, destination);
            }
            finally { if (File.Exists(staged)) File.Delete(staged); }
        }
        private static void Row(TextWriter w, ScopeLogRecord r, int i, double value)
        {
            w.Write(Date(r.UtcTicks)); w.Write(",CH"); w.Write(r.Channel + 1);
            w.Write(','); w.Write(r.Kind); w.Write(','); w.Write(Csv(r.Name));
            w.Write(','); w.Write(Csv(r.Unit)); w.Write(','); w.Write(r.FirstIndex);
            w.Write(','); if (i >= 0) w.Write(i); w.Write(','); w.Write(Num(r.RateHz));
            w.Write(','); if (i >= 0 && !double.IsNaN(value) && !double.IsInfinity(value)) w.Write(Num(value));
            else if (i >= 0) w.Write(Csv(Num(value)));
            w.Write(','); if (r.Kind == ScopeLogKind.Gap) w.Write(r.Missing);
            w.WriteLine();
        }

        private const string SheetNs = "http://schemas.openxmlformats.org/spreadsheetml/2006/main";
        private const string RelNs = "http://schemas.openxmlformats.org/officeDocument/2006/relationships";
        private static readonly string[] Columns = { "utc_iso", "channel", "kind", "name", "unit", "first_index", "offset", "rate_hz", "value", "missing" };
        private static XmlWriter Xml(ZipArchive zip, string path)
        {
            var settings = new XmlWriterSettings { Encoding = new UTF8Encoding(false), CloseOutput = true };
            return XmlWriter.Create(zip.CreateEntry(path, CompressionLevel.Fastest).Open(), settings);
        }
        private static void TextCell(XmlWriter x, string value)
        {
            x.WriteStartElement("c", SheetNs); x.WriteAttributeString("t", "inlineStr");
            x.WriteStartElement("is", SheetNs); x.WriteElementString("t", SheetNs, value ?? "");
            x.WriteEndElement(); x.WriteEndElement();
        }
        private static void NumberCell(XmlWriter x, string value)
        {
            x.WriteStartElement("c", SheetNs); x.WriteElementString("v", SheetNs, value);
            x.WriteEndElement();
        }
        private static void ExcelRow(XmlWriter x, ScopeLogRecord r, int i)
        {
            x.WriteStartElement("row", SheetNs);
            TextCell(x, Date(r.UtcTicks)); TextCell(x, "CH" + (r.Channel + 1));
            TextCell(x, r.Kind.ToString()); TextCell(x, r.Name); TextCell(x, r.Unit);
            if (r.FirstIndex >= 0) NumberCell(x, r.FirstIndex.ToString(Inv)); else TextCell(x, "");
            if (i >= 0) NumberCell(x, i.ToString(Inv)); else TextCell(x, "");
            NumberCell(x, Num(r.RateHz));
            if (i >= 0 && !double.IsNaN(r.Values[i]) && !double.IsInfinity(r.Values[i])) NumberCell(x, Num(r.Values[i]));
            else TextCell(x, i >= 0 ? Num(r.Values[i]) : "");
            if (r.Kind == ScopeLogKind.Gap) NumberCell(x, r.Missing.ToString(Inv)); else TextCell(x, "");
            x.WriteEndElement();
        }
        // A workbook holds at most 250k data rows; the automatic batch is at most
        // four books. Preflight BEFORE creating outputs: never leave a first book
        // behind when a huge session is rejected. Input is streamed, not buffered.
        public static int ExcelFiles(string source, string destination,
            CancellationToken cancellation = default(CancellationToken), Action<long, long> progress = null)
        {
            const int RowsPerFile = 250000;
            long totalRows = 0;
            foreach (var r in ScopeSessionFormat.Read(source))
            {
                cancellation.ThrowIfCancellationRequested();
                totalRows += r.Kind == ScopeLogKind.Gap ? 1 : r.Values.Length;
                if (totalRows > MaxAutomaticExcelRows)
                    throw new ScopeSessionExcelLimitException(MaxAutomaticExcelRows);
            }
            int expectedParts = (int)Math.Max(1, (totalRows + RowsPerFile - 1) / RowsPerFile);
            var targets = new string[expectedParts];
            var staged = new string[expectedParts];
            string nonce = Guid.NewGuid().ToString("N");
            for (int i = 0; i < expectedParts; i++)
            {
                targets[i] = i == 0 ? destination : Stem(destination) + "-part" + (i + 1).ToString("D4", Inv) + ".xlsx";
                if (File.Exists(targets[i])) throw new IOException("Excel output already exists: " + targets[i]);
                staged[i] = targets[i] + ".partial-" + nonce;
            }
            int part = 0, rows = RowsPerFile;
            long written = 0;
            ZipArchive zip = null; XmlWriter sheet = null;
            try
            {
                cancellation.ThrowIfCancellationRequested();
                foreach (var r in ScopeSessionFormat.Read(source))
                {
                    int count = r.Kind == ScopeLogKind.Gap ? 1 : r.Values.Length;
                    for (int i = 0; i < count; i++)
                    {
                        if ((written & 4095) == 0) cancellation.ThrowIfCancellationRequested();
                        if (rows >= RowsPerFile)
                        {
                            if (sheet != null) { sheet.WriteEndElement(); sheet.WriteEndElement(); sheet.Dispose(); sheet = null; zip.Dispose(); zip = null; }
                            zip = new ZipArchive(new FileStream(staged[part++], FileMode.CreateNew), ZipArchiveMode.Create);
                            WriteXlsxParts(zip);
                            sheet = Xml(zip, "xl/worksheets/sheet1.xml");
                            sheet.WriteStartDocument(); sheet.WriteStartElement("worksheet", SheetNs);
                            sheet.WriteStartElement("sheetData", SheetNs);
                            sheet.WriteStartElement("row", SheetNs);
                            foreach (string col in Columns) TextCell(sheet, col);
                            sheet.WriteEndElement(); rows = 0;
                        }
                        ExcelRow(sheet, r, r.Kind == ScopeLogKind.Gap ? -1 : i); rows++; written++;
                        if ((written & 16383) == 0 && progress != null) progress(written, totalRows);
                    }
                }
                if (sheet == null) // empty capture still makes one header-only workbook
                {
                    zip = new ZipArchive(new FileStream(staged[part++], FileMode.CreateNew), ZipArchiveMode.Create);
                    WriteXlsxParts(zip); sheet = Xml(zip, "xl/worksheets/sheet1.xml");
                    sheet.WriteStartElement("worksheet", SheetNs); sheet.WriteStartElement("sheetData", SheetNs);
                    sheet.WriteStartElement("row", SheetNs); foreach (string col in Columns) TextCell(sheet, col); sheet.WriteEndElement();
                }
                sheet.WriteEndElement(); sheet.WriteEndElement(); sheet.Dispose(); sheet = null;
                zip.Dispose(); zip = null;
                cancellation.ThrowIfCancellationRequested();
                if (written != totalRows || part != expectedParts) throw new InvalidDataException("Session changed during Excel export");
                // Publish only complete, closed ZIP workbooks. Roll back our own
                // published parts on failure; never delete pre-existing files.
                int published = 0;
                try
                {
                    for (int i = 0; i < part; i++)
                    {
                        cancellation.ThrowIfCancellationRequested();
                        File.Move(staged[i], targets[i]); published++;
                    }
                }
                catch
                {
                    for (int i = 0; i < published; i++) File.Delete(targets[i]);
                    throw;
                }
                if (progress != null) progress(written, totalRows);
                return part;
            }
            finally
            {
                if (sheet != null) sheet.Dispose();
                if (zip != null) zip.Dispose();
                foreach (string path in staged) if (File.Exists(path)) File.Delete(path);
            }
        }
        private static void WriteXlsxParts(ZipArchive zip)
        {
            using (var x = Xml(zip, "[Content_Types].xml"))
            {
                x.WriteStartElement("Types", "http://schemas.openxmlformats.org/package/2006/content-types");
                x.WriteStartElement("Default"); x.WriteAttributeString("Extension", "rels"); x.WriteAttributeString("ContentType", "application/vnd.openxmlformats-package.relationships+xml"); x.WriteEndElement();
                x.WriteStartElement("Default"); x.WriteAttributeString("Extension", "xml"); x.WriteAttributeString("ContentType", "application/xml"); x.WriteEndElement();
                x.WriteStartElement("Override"); x.WriteAttributeString("PartName", "/xl/workbook.xml"); x.WriteAttributeString("ContentType", "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet.main+xml"); x.WriteEndElement();
                x.WriteStartElement("Override"); x.WriteAttributeString("PartName", "/xl/worksheets/sheet1.xml"); x.WriteAttributeString("ContentType", "application/vnd.openxmlformats-officedocument.spreadsheetml.worksheet+xml"); x.WriteEndElement();
                x.WriteEndElement();
            }
            using (var x = Xml(zip, "_rels/.rels"))
            {
                x.WriteStartElement("Relationships", "http://schemas.openxmlformats.org/package/2006/relationships");
                x.WriteStartElement("Relationship"); x.WriteAttributeString("Id", "rId1");
                x.WriteAttributeString("Type", RelNs + "/officeDocument"); x.WriteAttributeString("Target", "xl/workbook.xml"); x.WriteEndElement(); x.WriteEndElement();
            }
            using (var x = Xml(zip, "xl/workbook.xml"))
            {
                x.WriteStartElement("workbook", SheetNs); x.WriteAttributeString("xmlns", "r", "http://www.w3.org/2000/xmlns/", RelNs);
                x.WriteStartElement("sheets", SheetNs); x.WriteStartElement("sheet", SheetNs);
                x.WriteAttributeString("name", "data"); x.WriteAttributeString("sheetId", "1");
                x.WriteAttributeString("r", "id", RelNs, "rId1"); x.WriteEndElement(); x.WriteEndElement(); x.WriteEndElement();
            }
            using (var x = Xml(zip, "xl/_rels/workbook.xml.rels"))
            {
                x.WriteStartElement("Relationships", "http://schemas.openxmlformats.org/package/2006/relationships");
                x.WriteStartElement("Relationship"); x.WriteAttributeString("Id", "rId1");
                x.WriteAttributeString("Type", RelNs + "/worksheet"); x.WriteAttributeString("Target", "worksheets/sheet1.xml"); x.WriteEndElement(); x.WriteEndElement();
            }
        }

        // MAT v5 double vectors in bounded blocks; a CSV index maps variable -> metadata.
        // No single >2 GiB miMATRIX and no array proportional to capture length.
        public static int MatFiles(string source, string destination,
            CancellationToken cancellation = default(CancellationToken))
        {
            int part = 0, ordinal = 0; long size = 0;
            BinaryWriter w = null;
            string manifestPath = Stem(destination) + "-manifest.csv";
            if (File.Exists(manifestPath)) throw new IOException("MAT manifest already exists: " + manifestPath);
            string nonce = ".partial-" + Guid.NewGuid().ToString("N");
            var targets = new List<string>();
            var staged = new List<string>();
            string stagedManifest = manifestPath + nonce;
            try
            {
                using (var manifest = new StreamWriter(new FileStream(stagedManifest, FileMode.CreateNew, FileAccess.Write, FileShare.None), new UTF8Encoding(false)))
                {
                    manifest.WriteLine("file,variable,utc_iso,channel,kind,name,unit,first_index,rate_hz,missing");
                    try
                    {
                        foreach (var r in ScopeSessionFormat.Read(source))
                        {
                            cancellation.ThrowIfCancellationRequested();
                            // A variable name rNNNNNNNN is 9 bytes, padded to 16;
                            // its complete miMATRIX wrapper is 72 bytes.
                            if (w == null || size + (long)r.Values.Length * 8 + 72 > 1024L * 1024 * 1024)
                            {
                                if (w != null) { w.Dispose(); w = null; }
                                part++; ordinal = 0;
                                string target = part == 1 ? destination : Stem(destination) + "-part" + part.ToString("D4", Inv) + ".mat";
                                if (File.Exists(target)) throw new IOException("MAT output already exists: " + target);
                                targets.Add(target); staged.Add(target + nonce);
                                w = new BinaryWriter(new FileStream(staged[staged.Count - 1], FileMode.CreateNew, FileAccess.Write, FileShare.None, 65536));
                                WriteMatHeader(w); size = 128;
                            }
                            string variable = "r" + (++ordinal).ToString("D8", Inv);
                            WriteMatrix(w, variable, r.Values);
                            size += 72L + r.Values.Length * 8L;
                            manifest.WriteLine(Csv(System.IO.Path.GetFileName(targets[targets.Count - 1]))
                                + "," + variable + "," + Date(r.UtcTicks) + ",CH" + (r.Channel + 1) + "," + r.Kind + "," + Csv(r.Name) + "," + Csv(r.Unit)
                                + "," + r.FirstIndex.ToString(Inv) + "," + Num(r.RateHz) + "," + r.Missing.ToString(Inv));
                        }
                        if (w == null)
                        {
                            if (File.Exists(destination)) throw new IOException("MAT output already exists: " + destination);
                            part = 1; targets.Add(destination); staged.Add(destination + nonce);
                            w = new BinaryWriter(new FileStream(staged[0], FileMode.CreateNew)); WriteMatHeader(w);
                        }
                    }
                    finally { if (w != null) { w.Dispose(); w = null; } }
                }
                cancellation.ThrowIfCancellationRequested();
                int published = 0;
                try
                {
                    for (int i = 0; i < staged.Count; i++)
                    {
                        cancellation.ThrowIfCancellationRequested();
                        File.Move(staged[i], targets[i]); published++;
                    }
                    cancellation.ThrowIfCancellationRequested();
                    File.Move(stagedManifest, manifestPath);
                }
                catch
                {
                    for (int i = 0; i < published; i++) File.Delete(targets[i]);
                    throw;
                }
                return part;
            }
            finally
            {
                foreach (string path in staged) if (File.Exists(path)) File.Delete(path);
                if (File.Exists(stagedManifest)) File.Delete(stagedManifest);
            }
        }
        private static void WriteMatHeader(BinaryWriter w)
        {
            byte[] h = new byte[128];
            for (int i = 0; i < 116; i++) h[i] = 32;
            byte[] text = Encoding.ASCII.GetBytes("MATLAB 5.0 MAT-file, ENF OcsFFT session blocks");
            Array.Copy(text, h, text.Length); h[125] = 1; h[126] = (byte)'I'; h[127] = (byte)'M'; w.Write(h);
        }
        private static void Tag(BinaryWriter w, int type, int length) { w.Write(type); w.Write(length); }
        private static void WriteMatrix(BinaryWriter w, string name, double[] values)
        {
            byte[] n = Encoding.ASCII.GetBytes(name);
            int pad = (8 - n.Length % 8) % 8;
            int body = checked(16 + 16 + 8 + n.Length + pad + 8 + values.Length * 8);
            Tag(w, 14, body);
            Tag(w, 6, 8); w.Write(6); w.Write(0); // mxDOUBLE_CLASS
            Tag(w, 5, 8); w.Write(1); w.Write(values.Length);
            Tag(w, 1, n.Length); w.Write(n); for (int i = 0; i < pad; i++) w.Write((byte)0);
            Tag(w, 9, values.Length * 8); foreach (double v in values) w.Write(v);
        }
    }
}
