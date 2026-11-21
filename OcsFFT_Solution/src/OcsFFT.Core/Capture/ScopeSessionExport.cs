// Offline exports. These run AFTER the session writer closes, never in acquisition/render.
using System;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Text;
using System.Xml;

namespace Enf.OcsFFT.Core.Capture
{
    public static class ScopeSessionExport
    {
        private static readonly CultureInfo Inv = CultureInfo.InvariantCulture;
        private static string Num(double n) { return n.ToString("R", Inv); }
        private static string Csv(string s) { return "\"" + (s ?? "").Replace("\"", "\"\"") + "\""; }
        private static string Stem(string path) { return System.IO.Path.Combine(System.IO.Path.GetDirectoryName(path), System.IO.Path.GetFileNameWithoutExtension(path)); }
        private static string Date(long ticks) { return new DateTime(ticks, DateTimeKind.Utc).ToString("o", Inv); }
        // Rows are independently addressable. FFT index is bin index; FFT rate is bin width (Hz),
        // waveform rate is samples/s. Gap rows carry missing values, never fabricated zero samples.
        public static void CsvFile(string source, string destination)
        {
            using (var w = new StreamWriter(new FileStream(destination, FileMode.CreateNew, FileAccess.Write, FileShare.None, 65536), new UTF8Encoding(false)))
            {
                w.WriteLine("utc_iso,channel,kind,name,unit,first_index,offset,rate_hz,value,missing");
                foreach (var r in ScopeSessionFormat.Read(source))
                {
                    if (r.Kind == ScopeLogKind.Gap) { Row(w, r, -1, double.NaN); continue; }
                    for (int i = 0; i < r.Values.Length; i++) Row(w, r, i, r.Values[i]);
                }
            }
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
        // A workbook holds at most 250k rows, avoiding Excel's 1,048,576-row sheet ceiling
        // and very large ZIP entries. Additional workbooks are -part0002.xlsx etc.
        public static int ExcelFiles(string source, string destination)
        {
            const int RowsPerFile = 250000;
            int part = 0, rows = RowsPerFile;
            ZipArchive zip = null; XmlWriter sheet = null;
            try
            {
                foreach (var r in ScopeSessionFormat.Read(source))
                {
                    int count = r.Kind == ScopeLogKind.Gap ? 1 : r.Values.Length;
                    for (int i = 0; i < count; i++)
                    {
                        if (rows >= RowsPerFile)
                        {
                            if (sheet != null) { sheet.WriteEndElement(); sheet.WriteEndElement(); sheet.Dispose(); zip.Dispose(); }
                            part++;
                            string path = part == 1 ? destination : Stem(destination) + "-part" + part.ToString("D4", Inv) + ".xlsx";
                            zip = new ZipArchive(new FileStream(path, FileMode.CreateNew), ZipArchiveMode.Create);
                            WriteXlsxParts(zip);
                            sheet = Xml(zip, "xl/worksheets/sheet1.xml");
                            sheet.WriteStartDocument(); sheet.WriteStartElement("worksheet", SheetNs);
                            sheet.WriteStartElement("sheetData", SheetNs);
                            sheet.WriteStartElement("row", SheetNs);
                            foreach (string col in Columns) TextCell(sheet, col);
                            sheet.WriteEndElement(); rows = 0;
                        }
                        ExcelRow(sheet, r, r.Kind == ScopeLogKind.Gap ? -1 : i); rows++;
                    }
                }
                if (sheet == null) // empty capture still makes a valid workbook
                {
                    zip = new ZipArchive(new FileStream(destination, FileMode.CreateNew), ZipArchiveMode.Create);
                    WriteXlsxParts(zip); sheet = Xml(zip, "xl/worksheets/sheet1.xml");
                    sheet.WriteStartElement("worksheet", SheetNs); sheet.WriteStartElement("sheetData", SheetNs);
                    sheet.WriteStartElement("row", SheetNs); foreach (string col in Columns) TextCell(sheet, col); sheet.WriteEndElement();
                    part = 1;
                }
                sheet.WriteEndElement(); sheet.WriteEndElement(); sheet.Dispose(); sheet = null;
                zip.Dispose(); zip = null;
                return part;
            }
            finally { if (sheet != null) sheet.Dispose(); if (zip != null) zip.Dispose(); }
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
        public static int MatFiles(string source, string destination)
        {
            int part = 0, ordinal = 0; long size = 0;
            BinaryWriter w = null;
            using (var manifest = new StreamWriter(new FileStream(Stem(destination) + "-manifest.csv", FileMode.CreateNew, FileAccess.Write, FileShare.None), new UTF8Encoding(false)))
            {
                manifest.WriteLine("file,variable,utc_iso,channel,kind,name,unit,first_index,rate_hz,missing");
                try
                {
                    foreach (var r in ScopeSessionFormat.Read(source))
                    {
                        // A variable name rNNNNNNNN is 9 bytes, padded to 16;
                        // its complete miMATRIX wrapper is 72 bytes.
                        if (w == null || size + (long)r.Values.Length * 8 + 72 > 1024L * 1024 * 1024)
                        {
                            if (w != null) w.Dispose();
                            part++; ordinal = 0;
                            string path = part == 1 ? destination : Stem(destination) + "-part" + part.ToString("D4", Inv) + ".mat";
                            w = new BinaryWriter(new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.None, 65536));
                            WriteMatHeader(w); size = 128;
                        }
                        string variable = "r" + (++ordinal).ToString("D8", Inv);
                        WriteMatrix(w, variable, r.Values);
                        size += 72L + r.Values.Length * 8L;
                        manifest.WriteLine(Csv(part == 1 ? System.IO.Path.GetFileName(destination) : System.IO.Path.GetFileName(Stem(destination) + "-part" + part.ToString("D4", Inv) + ".mat"))
                            + "," + variable + "," + Date(r.UtcTicks) + ",CH" + (r.Channel + 1) + "," + r.Kind + "," + Csv(r.Name) + "," + Csv(r.Unit)
                            + "," + r.FirstIndex.ToString(Inv) + "," + Num(r.RateHz) + "," + r.Missing.ToString(Inv));
                    }
                    if (w == null) { w = new BinaryWriter(new FileStream(destination, FileMode.CreateNew)); WriteMatHeader(w); part = 1; }
                }
                finally { if (w != null) w.Dispose(); }
            }
            return part;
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
