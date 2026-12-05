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
    public static partial class ScopeSessionExport
    {
        private static readonly CultureInfo Inv = CultureInfo.InvariantCulture;
        private static string Num(double n) { return n.ToString("R", Inv); }
        private static string Csv(string s) { return "\"" + (s ?? "").Replace("\"", "\"\"") + "\""; }
        private static string Date(long ticks) { return new DateTime(ticks, DateTimeKind.Utc).ToString("o", Inv); }
        // Rows are independently addressable. FFT index is bin index; FFT rate is bin width (Hz),
        // waveform rate is samples/s. Gap rows carry missing values, never fabricated zero samples.
        public static void CsvFile(string source, string destination,
            CancellationToken cancellation = default(CancellationToken), Action<long> progress = null)
        {
            CsvOutput(source, destination, false, cancellation, progress);
        }
        /// <summary>Exactly the same full CSV records in a standard gzip stream. Python's
        /// gzip.open(..., 'rt') and pandas.read_csv(..., compression='gzip') read it directly.
        /// Plain .csv remains available for tools that cannot decompress gzip.</summary>
        public static void CsvGzipFile(string source, string destination,
            CancellationToken cancellation = default(CancellationToken), Action<long> progress = null)
        {
            CsvOutput(source, destination, true, cancellation, progress);
        }
        private static void CsvOutput(string source, string destination, bool gzip,
            CancellationToken cancellation, Action<long> progress)
        {
            if (File.Exists(destination)) throw new IOException("CSV output already exists: " + destination);
            string staged = destination + ".partial-" + Guid.NewGuid().ToString("N");
            try
            {
                long written = 0;
                Stream output = new FileStream(staged, FileMode.CreateNew, FileAccess.Write, FileShare.None, 262144);
                try { if (gzip) output = new GZipStream(output, CompressionLevel.Fastest); }
                catch { output.Dispose(); throw; }
                using (var w = new StreamWriter(output, new UTF8Encoding(false), 262144))
                {
                    w.WriteLine("utc_iso,channel,kind,name,unit,first_index,offset,rate_hz,value,missing");
                    foreach (var r in ScopeSessionFormat.Read(source))
                    {
                        cancellation.ThrowIfCancellationRequested();
                        string beforeOffset = CsvPrefix(r);
                        string afterOffset = "," + Num(r.RateHz) + ",";
                        if (r.Kind == ScopeLogKind.Gap) { Row(w, beforeOffset, afterOffset, r, -1, double.NaN); written++; continue; }
                        for (int i = 0; i < r.Values.Length; i++)
                        {
                            if ((i & 4095) == 0) cancellation.ThrowIfCancellationRequested();
                            Row(w, beforeOffset, afterOffset, r, i, r.Values[i]);
                            if ((++written & 65535) == 0 && progress != null) progress(written);
                        }
                    }
                }
                if (progress != null) progress(written);
                cancellation.ThrowIfCancellationRequested();
                File.Move(staged, destination);
            }
            finally { if (File.Exists(staged)) File.Delete(staged); }
        }
        private static string CsvPrefix(ScopeLogRecord r)
        {
            // Metadata does not change between the samples in one native frame.
            return Date(r.UtcTicks) + ",CH" + (r.Channel + 1).ToString(Inv) + "," + r.Kind.ToString()
                + "," + Csv(r.Name) + "," + Csv(r.Unit) + "," + r.FirstIndex.ToString(Inv) + ",";
        }
        private static void Row(TextWriter w, string beforeOffset, string afterOffset,
            ScopeLogRecord r, int i, double value)
        {
            w.Write(beforeOffset);
            if (i >= 0) w.Write(i.ToString(Inv));
            w.Write(afterOffset);
            if (i >= 0 && !double.IsNaN(value) && !double.IsInfinity(value)) w.Write(Num(value));
            else if (i >= 0) w.Write(Csv(Num(value)));
            w.Write(','); if (r.Kind == ScopeLogKind.Gap) w.Write(r.Missing.ToString(Inv));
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
        private static void TextCell(XmlWriter x, string value, int col, int row)
        {
            x.WriteStartElement("c", SheetNs); x.WriteAttributeString("r", CellRef(col, row));
            x.WriteAttributeString("t", "inlineStr");
            x.WriteStartElement("is", SheetNs); x.WriteElementString("t", SheetNs, value ?? "");
            x.WriteEndElement(); x.WriteEndElement();
        }
        // Repeated frame metadata takes a large fraction of a full XLSX. Cache the
        // strings once per native frame, then use shared-string indices per cell.
        // Bound the dictionary: long sessions with unique frame timestamps must
        // still convert in bounded memory; overflow strings use inline cells.
        private sealed class SharedStrings
        {
            private const int MaxEntries = 65536;
            private readonly Dictionary<string, int> _index = new Dictionary<string, int>(StringComparer.Ordinal);
            private readonly List<string> _values = new List<string>();
            public int Count { get { return _values.Count; } }
            public int Index(string value)
            {
                value = value ?? "";
                int id;
                if (_index.TryGetValue(value, out id)) return id;
                if (_values.Count == MaxEntries) return -1;
                id = _values.Count; _values.Add(value); _index.Add(value, id); return id;
            }
            public void Write(ZipArchive zip)
            {
                using (var x = Xml(zip, "xl/sharedStrings.xml"))
                {
                    x.WriteStartElement("sst", SheetNs);
                    x.WriteAttributeString("uniqueCount", Count.ToString(Inv));
                    foreach (string value in _values)
                    {
                        x.WriteStartElement("si", SheetNs);
                        x.WriteStartElement("t", SheetNs);
                        if (value.Length > 0 && (char.IsWhiteSpace(value[0]) || char.IsWhiteSpace(value[value.Length - 1])))
                            x.WriteAttributeString("xml", "space", "http://www.w3.org/XML/1998/namespace", "preserve");
                        x.WriteString(value); x.WriteEndElement(); x.WriteEndElement();
                    }
                    x.WriteEndElement();
                }
            }
        }
        private static void SharedCell(XmlWriter x, string value, int id, int col, int row)
        {
            if (id < 0) { TextCell(x, value, col, row); return; }
            x.WriteStartElement("c", SheetNs); x.WriteAttributeString("r", CellRef(col, row));
            x.WriteAttributeString("t", "s");
            x.WriteElementString("v", SheetNs, id.ToString(Inv));
            x.WriteEndElement();
        }
        private static void NumberCell(XmlWriter x, string value, int col, int row)
        {
            x.WriteStartElement("c", SheetNs); x.WriteAttributeString("r", CellRef(col, row));
            x.WriteElementString("v", SheetNs, value);
            x.WriteEndElement();
        }
        private static string CellRef(int col, int row)
        {
            // Current schemas have fewer than 26 columns; every cell has an
            // explicit coordinate so Excel can find values without inferring it.
            return ((char)('A' + col - 1)).ToString() + row.ToString(Inv);
        }
        private static void ExcelRow(XmlWriter x, ScopeLogRecord r, int i, int row,
            string[] metadata, int[] ids, string firstIndex, string rate)
        {
            x.WriteStartElement("row", SheetNs); x.WriteAttributeString("r", row.ToString(Inv));
            for (int col = 0; col < metadata.Length; col++)
                SharedCell(x, metadata[col], ids[col], col + 1, row);
            if (r.FirstIndex >= 0) NumberCell(x, firstIndex, 6, row); else TextCell(x, "", 6, row);
            if (i >= 0) NumberCell(x, i.ToString(Inv), 7, row); else TextCell(x, "", 7, row);
            NumberCell(x, rate, 8, row);
            if (i >= 0 && !double.IsNaN(r.Values[i]) && !double.IsInfinity(r.Values[i])) NumberCell(x, Num(r.Values[i]), 9, row);
            else TextCell(x, i >= 0 ? Num(r.Values[i]) : "", 9, row);
            if (r.Kind == ScopeLogKind.Gap) NumberCell(x, r.Missing.ToString(Inv), 10, row); else TextCell(x, "", 10, row);
            x.WriteEndElement();
        }
        // Excel's 1,048,576-row limit is PER WORKSHEET (including the header),
        // not per workbook. Stream any number of sheets into ONE staged XLSX.
        public static int ExcelFiles(string source, string destination,
            CancellationToken cancellation = default(CancellationToken), Action<long, long> progress = null)
        {
            return ExcelWorkbook(source, destination, 1048575, cancellation, progress);
        }
        // Exercise sheet rollover on small fixtures without making Core self-test
        // emit millions of cells. Production always uses Excel's real sheet ceiling.
        internal static int ExcelWorkbook(string source, string destination, int rowsPerSheet,
            CancellationToken cancellation = default(CancellationToken), Action<long, long> progress = null)
        {
            if (rowsPerSheet < 1 || rowsPerSheet > 1048575) throw new ArgumentOutOfRangeException("rowsPerSheet");
            if (File.Exists(destination)) throw new IOException("Excel output already exists: " + destination);
            string staged = destination + ".partial-" + Guid.NewGuid().ToString("N");
            ZipArchive zip = null; XmlWriter sheet = null;
            var shared = new SharedStrings();
            int sheets = 0, rows = rowsPerSheet;
            long written = 0;
            try
            {
                cancellation.ThrowIfCancellationRequested();
                zip = new ZipArchive(new FileStream(staged, FileMode.CreateNew, FileAccess.ReadWrite, FileShare.None, 65536), ZipArchiveMode.Create);
                foreach (var r in ScopeSessionFormat.Read(source))
                {
                    cancellation.ThrowIfCancellationRequested();
                    int count = r.Kind == ScopeLogKind.Gap ? 1 : r.Values.Length;
                    string[] metadata = { Date(r.UtcTicks), "CH" + (r.Channel + 1).ToString(Inv),
                        r.Kind.ToString(), r.Name ?? "", r.Unit ?? "" };
                    int[] ids = new int[metadata.Length];
                    for (int col = 0; col < ids.Length; col++) ids[col] = shared.Index(metadata[col]);
                    string firstIndex = r.FirstIndex.ToString(Inv), rate = Num(r.RateHz);
                    for (int i = 0; i < count; i++)
                    {
                        if ((written & 4095) == 0) cancellation.ThrowIfCancellationRequested();
                        if (rows >= rowsPerSheet)
                        {
                            if (sheet != null) { sheet.WriteEndElement(); sheet.WriteEndElement(); sheet.Dispose(); sheet = null; }
                            sheets = checked(sheets + 1);
                            sheet = Xml(zip, "xl/worksheets/sheet" + sheets.ToString(Inv) + ".xml");
                            sheet.WriteStartDocument(); sheet.WriteStartElement("worksheet", SheetNs);
                            sheet.WriteStartElement("sheetData", SheetNs);
                            sheet.WriteStartElement("row", SheetNs); sheet.WriteAttributeString("r", "1");
                            for (int col = 0; col < Columns.Length; col++) TextCell(sheet, Columns[col], col + 1, 1);
                            sheet.WriteEndElement(); rows = 0;
                        }
                        ExcelRow(sheet, r, r.Kind == ScopeLogKind.Gap ? -1 : i, rows + 2,
                            metadata, ids, firstIndex, rate); rows++; written++;
                        if ((written & 16383) == 0 && progress != null) progress(written, -1);
                    }
                }
                if (sheet == null) // an empty session still has one header-only sheet
                {
                    sheets = 1;
                    sheet = Xml(zip, "xl/worksheets/sheet1.xml");
                    sheet.WriteStartDocument(); sheet.WriteStartElement("worksheet", SheetNs);
                    sheet.WriteStartElement("sheetData", SheetNs);
                    sheet.WriteStartElement("row", SheetNs); sheet.WriteAttributeString("r", "1");
                    for (int col = 0; col < Columns.Length; col++) TextCell(sheet, Columns[col], col + 1, 1);
                    sheet.WriteEndElement();
                }
                sheet.WriteEndElement(); sheet.WriteEndElement(); sheet.Dispose(); sheet = null;
                cancellation.ThrowIfCancellationRequested();
                if (shared.Count > 0) shared.Write(zip);
                WriteXlsxParts(zip, sheets, shared.Count > 0);
                zip.Dispose(); zip = null;
                cancellation.ThrowIfCancellationRequested();
                File.Move(staged, destination); // publish only a complete ZIP
                if (progress != null) progress(written, written);
                return sheets;
            }
            finally
            {
                if (sheet != null) sheet.Dispose();
                if (zip != null) zip.Dispose();
                if (File.Exists(staged)) File.Delete(staged);
            }
        }
        private static void WriteXlsxParts(ZipArchive zip, int sheets, bool sharedStrings = false)
        {
            using (var x = Xml(zip, "[Content_Types].xml"))
            {
                x.WriteStartElement("Types", "http://schemas.openxmlformats.org/package/2006/content-types");
                x.WriteStartElement("Default"); x.WriteAttributeString("Extension", "rels"); x.WriteAttributeString("ContentType", "application/vnd.openxmlformats-package.relationships+xml"); x.WriteEndElement();
                x.WriteStartElement("Default"); x.WriteAttributeString("Extension", "xml"); x.WriteAttributeString("ContentType", "application/xml"); x.WriteEndElement();
                x.WriteStartElement("Override"); x.WriteAttributeString("PartName", "/xl/workbook.xml"); x.WriteAttributeString("ContentType", "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet.main+xml"); x.WriteEndElement();
                for (int i = 1; i <= sheets; i++)
                {
                    x.WriteStartElement("Override"); x.WriteAttributeString("PartName", "/xl/worksheets/sheet" + i.ToString(Inv) + ".xml");
                    x.WriteAttributeString("ContentType", "application/vnd.openxmlformats-officedocument.spreadsheetml.worksheet+xml"); x.WriteEndElement();
                }
                if (sharedStrings)
                {
                    x.WriteStartElement("Override"); x.WriteAttributeString("PartName", "/xl/sharedStrings.xml");
                    x.WriteAttributeString("ContentType", "application/vnd.openxmlformats-officedocument.spreadsheetml.sharedStrings+xml"); x.WriteEndElement();
                }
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
                x.WriteStartElement("sheets", SheetNs);
                for (int i = 1; i <= sheets; i++)
                {
                    x.WriteStartElement("sheet", SheetNs);
                    x.WriteAttributeString("name", "data" + i.ToString("D4", Inv));
                    x.WriteAttributeString("sheetId", i.ToString(Inv));
                    x.WriteAttributeString("r", "id", RelNs, "rId" + i.ToString(Inv)); x.WriteEndElement();
                }
                x.WriteEndElement(); x.WriteEndElement();
            }
            using (var x = Xml(zip, "xl/_rels/workbook.xml.rels"))
            {
                x.WriteStartElement("Relationships", "http://schemas.openxmlformats.org/package/2006/relationships");
                for (int i = 1; i <= sheets; i++)
                {
                    x.WriteStartElement("Relationship"); x.WriteAttributeString("Id", "rId" + i.ToString(Inv));
                    x.WriteAttributeString("Type", RelNs + "/worksheet");
                    x.WriteAttributeString("Target", "worksheets/sheet" + i.ToString(Inv) + ".xml"); x.WriteEndElement();
                }
                if (sharedStrings)
                {
                    x.WriteStartElement("Relationship"); x.WriteAttributeString("Id", "rId" + (sheets + 1).ToString(Inv));
                    x.WriteAttributeString("Type", RelNs + "/sharedStrings");
                    x.WriteAttributeString("Target", "sharedStrings.xml"); x.WriteEndElement();
                }
                x.WriteEndElement();
            }
        }

        // One MAT v5 file: each bounded native frame is a separate double vector
        // r00000001, etc. Each corresponding m00000001 is a UTF-8 uint8 CSV
        // metadata record; meta_schema defines its columns. Keeping individual
        // miMATRIX elements small avoids MAT v5's 2 GiB-per-variable limit,
        // without imposing an artificial limit on the total file.
        public static int MatFiles(string source, string destination,
            CancellationToken cancellation = default(CancellationToken), Action<long> progress = null)
        {
            if (File.Exists(destination)) throw new IOException("MAT output already exists: " + destination);
            string staged = destination + ".partial-" + Guid.NewGuid().ToString("N");
            try
            {
                long count = 0, writtenValues = 0;
                using (var w = new BinaryWriter(new FileStream(staged, FileMode.CreateNew, FileAccess.Write, FileShare.None, 65536)))
                {
                    WriteMatHeader(w);
                    foreach (var r in ScopeSessionFormat.Read(source))
                    {
                        cancellation.ThrowIfCancellationRequested();
                        WriteMatrix(w, "r" + (++count).ToString("D8", Inv), r.Values);
                        writtenValues += r.Values.Length;
                        if ((count & 15) == 0 && progress != null) progress(writtenValues);
                    }
                    if (progress != null) progress(writtenValues);
                    WriteByteMatrix(w, "meta_schema", Encoding.UTF8.GetBytes(
                        "utc_ticks,utc_iso,channel,kind,name,unit,first_index,rate_hz,missing"));
                    long ordinal = 0;
                    foreach (var r in ScopeSessionFormat.Read(source))
                    {
                        cancellation.ThrowIfCancellationRequested();
                        string metadata = r.UtcTicks.ToString(Inv) + "," + Date(r.UtcTicks)
                            + ",CH" + (r.Channel + 1) + "," + r.Kind.ToString() + "," + Csv(r.Name) + "," + Csv(r.Unit)
                            + "," + r.FirstIndex.ToString(Inv) + "," + Num(r.RateHz) + "," + r.Missing.ToString(Inv);
                        WriteByteMatrix(w, "m" + (++ordinal).ToString("D8", Inv), Encoding.UTF8.GetBytes(metadata));
                        if ((ordinal & 15) == 0 && progress != null) progress(-ordinal);
                    }
                    if (progress != null && ordinal > 0) progress(-ordinal);
                    if (ordinal != count) throw new InvalidDataException("Session changed during MAT export");
                }
                cancellation.ThrowIfCancellationRequested();
                File.Move(staged, destination);
                return 1;
            }
            finally { if (File.Exists(staged)) File.Delete(staged); }
        }
        private static void WriteByteMatrix(BinaryWriter w, string name, byte[] values)
        {
            byte[] n = Encoding.ASCII.GetBytes(name);
            int namePad = (8 - n.Length % 8) % 8;
            int valuePad = (8 - values.Length % 8) % 8;
            int body = checked(16 + 16 + 8 + n.Length + namePad + 8 + values.Length + valuePad);
            Tag(w, 14, body); // miMATRIX
            Tag(w, 6, 8); w.Write(9); w.Write(0); // mxUINT8_CLASS
            Tag(w, 5, 8); w.Write(1); w.Write(values.Length);
            Tag(w, 1, n.Length); w.Write(n); for (int i = 0; i < namePad; i++) w.Write((byte)0);
            Tag(w, 2, values.Length); w.Write(values); for (int i = 0; i < valuePad; i++) w.Write((byte)0); // miUINT8
        }
        private static void WriteMatHeader(BinaryWriter w)
        {
            byte[] h = new byte[128];
            for (int i = 0; i < 116; i++) h[i] = 32;
            byte[] text = Encoding.ASCII.GetBytes("MATLAB 5.0 MAT-file, ENF Instrument Studio session blocks");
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
