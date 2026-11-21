using System;
using System.IO;
using System.Threading;

namespace Enf.OcsFFT.Core.Capture
{
    /// <summary>One chosen external format per offline job. The native source is never deleted.</summary>
    public enum ScopeSessionOutputFormat { Csv, Excel, Mat, CsvPreview, ExcelPreview, CsvGzip }

    public static class ScopeSessionConversion
    {
        public static string Extension(ScopeSessionOutputFormat format)
        {
            switch (format)
            {
                case ScopeSessionOutputFormat.Csv:
                case ScopeSessionOutputFormat.CsvPreview: return ".csv";
                case ScopeSessionOutputFormat.CsvGzip: return ".csv.gz";
                case ScopeSessionOutputFormat.Excel:
                case ScopeSessionOutputFormat.ExcelPreview: return ".xlsx";
                case ScopeSessionOutputFormat.Mat: return ".mat";
                default: throw new ArgumentOutOfRangeException("format");
            }
        }

        /// <summary>Refuse interrupted/corrupt input rather than quietly exporting only its prefix.
        /// Recover first to a NEW .enflog; converting a sealed recovered file retains its warning.
        /// Exporters publish one completed file atomically from a same-directory staging file.
        /// Reporting uses (rows or values processed, total), where -1 means unknown total.</summary>
        public static ScopeSessionInspection Convert(string source, string destination,
            ScopeSessionOutputFormat format, CancellationToken cancellation = default(CancellationToken),
            Action<long, long> progress = null)
        {
            if (string.IsNullOrWhiteSpace(source) || string.IsNullOrWhiteSpace(destination))
                throw new ArgumentException("Choose both a native source and a separate output path");
            string from = Path.GetFullPath(source), to = Path.GetFullPath(destination);
            if (!string.Equals(Path.GetExtension(from), ".enflog", StringComparison.OrdinalIgnoreCase))
                throw new ArgumentException("Conversion source must be an .enflog session");
            if (!to.EndsWith(Extension(format), StringComparison.OrdinalIgnoreCase))
                throw new ArgumentException("Output extension must be " + Extension(format));
            if (string.Equals(from, to, StringComparison.OrdinalIgnoreCase))
                throw new ArgumentException("Output must differ from the native source");
            if (File.Exists(to)) throw new IOException("Output already exists: " + to);
            cancellation.ThrowIfCancellationRequested();
            ScopeSessionInspection inspection = ScopeSessionFormat.Inspect(from);
            if (!inspection.Complete)
                throw new InvalidDataException("Session is interrupted or corrupt (" + inspection.Warning
                    + "); recover the verified prefix to a NEW .enflog before conversion");
            cancellation.ThrowIfCancellationRequested();
            switch (format)
            {
                case ScopeSessionOutputFormat.Csv:
                    ScopeSessionExport.CsvFile(from, to, cancellation,
                        progress == null ? (Action<long>)null : n => progress(n, -1));
                    break;
                case ScopeSessionOutputFormat.CsvGzip:
                    ScopeSessionExport.CsvGzipFile(from, to, cancellation,
                        progress == null ? (Action<long>)null : n => progress(n, -1));
                    break;
                case ScopeSessionOutputFormat.CsvPreview:
                    ScopeSessionExport.CsvPreviewFile(from, to, inspection.TotalBytes, cancellation,
                        progress == null ? (Action<long>)null : n => progress(n, -1));
                    break;
                case ScopeSessionOutputFormat.Excel:
                    ScopeSessionExport.ExcelFiles(from, to, cancellation, progress);
                    break;
                case ScopeSessionOutputFormat.ExcelPreview:
                    ScopeSessionExport.ExcelPreviewFile(from, to, inspection.TotalBytes, cancellation, progress);
                    break;
                case ScopeSessionOutputFormat.Mat:
                    ScopeSessionExport.MatFiles(from, to, cancellation,
                        progress == null ? (Action<long>)null : n => progress(n, -1));
                    break;
                default: throw new ArgumentOutOfRangeException("format");
            }
            return inspection;
        }
    }
}
