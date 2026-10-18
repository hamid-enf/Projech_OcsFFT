// =====================================================================
// ENF OcsFFT — Core / Fft / SpectrumExport.cs
// ---------------------------------------------------------------------------
// Stage 5.5: data export for the FFT instrument family — spectra and
// spectrograms as CSV (machine-readable tables) and JSON (full metadata,
// round-trippable numbers). Everything is CULTURE-INVARIANT (dot decimal
// separator) and formatted with the round-trippable "R" format, so a
// re-import reproduces the exact double values — nothing is rounded away
// silently. These functions return STRINGS only (no IO): the views own
// the file dialogs; the tests own the verification.
//
// CSV conventions:
//   * spectrum: header `bin,frequency_hz,amplitude,db`; one row per
//     one-sided bin (N/2+1 rows) — the analyzer's CG-compensated PEAK
//     convention, the same numbers the UI shows;
//   * spectrogram: a matrix — header `time_s` + one column per bin
//     frequency; one row per frame (frame start time + dB row).
//     The standard "time rows x frequency columns" analyzer export.
//
// JSON conventions: `enf-fft-spectrum` / `enf-fft-stft`, version 1 —
// metadata (source, analysis settings, measurements) + parallel data
// arrays. Spectrogram JSON carries metadata (the matrix belongs in the
// companion CSV; a 184x513 JSON matrix would be ~20 MB of noise).
//
// R52 (the V2 audit's S14-09 streaming half): THE STFT EXPORT NEVER
// MATERIALIZES THE MATRIX. WriteStftCsv hands the writer ONE ROW PER
// FRAME, field by field — the WRITER is the buffer (the old one-shot
// built frames x bins x ~17 bytes of text in memory and reached GB on
// large captures). The bytes are the old law's exactly: G17 numbers,
// EXPLICIT CRLF (never WriteLine — the caller's NewLine setting cannot
// change the file), the P2-9 cell-start times. The writer is never
// disposed here (the caller owns the stream's lifetime). StftToCsv
// stays as the convenience wrapper — a StringWriter handed to the
// stream — bit-identical to the old one-shot.
// =====================================================================

using System;
using System.Globalization;
using System.IO;
using System.Text;
using System.Threading;

namespace Enf.OcsFFT.Core.Fft
{
    public static class SpectrumExport
    {
        // ------------------------------------------------------------------
        // Spectrum CSV
        // ------------------------------------------------------------------
        /// <summary>One row per one-sided bin: bin, frequency (Hz), amplitude, dB.</summary>
        /// <summary>R90 (S15-07, his V2 report): the export snapshot —
        /// a memberwise copy with every ARRAY cloned. The export build
        /// and the file write leave the UI thread; the snapshot is what
        /// the worker reads, so an editor mutation after the click can
        /// never tear the file (the UI thread pays only the memcpy).
        /// The strings and scalars ride the memberwise copy untouched
        /// (strings are immutable).</summary>
        public static SpectrumResult SnapshotForExport(SpectrumResult r)
        {
            if (r == null) throw new ArgumentNullException("r");
            // R98b (the compile shadow): the memberwise copy is minted
            // INSIDE the type (MemberwiseClone is protected — CS1540 from
            // a static outsider); the arrays clone on top of it here.
            SpectrumResult s = r.MemberwiseCloneForExport();
            if (r.Frequencies != null) s.Frequencies = (double[])r.Frequencies.Clone();
            if (r.Amplitudes != null) s.Amplitudes = (double[])r.Amplitudes.Clone();
            if (r.Db != null) s.Db = (double[])r.Db.Clone();
            if (r.Re != null) s.Re = (double[])r.Re.Clone();
            if (r.Im != null) s.Im = (double[])r.Im.Clone();
            if (r.HarmonicAmplitudes != null)
            {
                s.HarmonicAmplitudes = (double[])r.HarmonicAmplitudes.Clone();
            }
            return s;
        }

        public static string ToCsv(SpectrumResult r)
        {
            if (r == null) throw new ArgumentNullException("r");
            if (r.Frequencies == null || r.Amplitudes == null || r.Db == null)
            {
                throw new ArgumentException("Spectrum result carries no data arrays.");
            }

            var sb = new StringBuilder(64 * r.Frequencies.Length);
            sb.Append("bin,frequency_hz,amplitude,db\r\n");
            for (int k = 0; k < r.Frequencies.Length; k++)
            {
                sb.Append(k.ToString(CultureInfo.InvariantCulture)).Append(',');
                sb.Append(R(r.Frequencies[k])).Append(',');
                sb.Append(R(r.Amplitudes[k])).Append(',');
                sb.Append(R(r.Db[k])).Append("\r\n");
            }
            return sb.ToString();
        }

        // ------------------------------------------------------------------
        // Spectrum JSON (metadata + parallel data arrays)
        // ------------------------------------------------------------------
        /// <summary>
        /// Full spectrum export: source info, analysis settings, measurements
        /// and the complete one-sided spectrum. Pass the source kind/name
        /// (e.g. "demo" / "1 kHz + 2% H2 + 5% H3 …") and free-text notes
        /// (both end up as editable JSON fields).
        /// </summary>
        public static string ToJson(SpectrumResult r, string sourceKind, string sourceName, string notes)
        {
            if (r == null) throw new ArgumentNullException("r");
            if (r.Frequencies == null || r.Amplitudes == null || r.Db == null)
            {
                throw new ArgumentException("Spectrum result carries no data arrays.");
            }

            var sb = new StringBuilder(96 * r.Frequencies.Length);
            sb.Append("{\r\n");
            sb.Append("  \"format\": \"enf-fft-spectrum\",\r\n");
            sb.Append("  \"version\": 1,\r\n");
            sb.Append("  \"exportedUtc\": \"").Append(DateTime.UtcNow.ToString("yyyy-MM-dd'T'HH:mm:ss'Z'", CultureInfo.InvariantCulture)).Append("\",\r\n");
            sb.Append("  \"source\": {\"kind\": ").Append(JStr(sourceKind)).Append(", \"name\": ").Append(JStr(sourceName)).Append("},\r\n");
            sb.Append("  \"analysis\": {\"fftSize\": ").Append(r.Length)
              .Append(", \"sampleRateHz\": ").Append(JN(r.SampleRateHz))
              .Append(", \"window\": ").Append(JStr(r.Window.ToString()))
              .Append(", \"binWidthHz\": ").Append(JN(r.BinWidthHz))
              .Append(", \"dbReference\": \"1V\"},\r\n");   // R72 (A11/D10): the export carries its measurement law — the db column is 20log10 of the volts amplitude column, re 1 V (additive: version-1 readers skip the field)
            sb.Append("  \"measurements\": {\"f0Hz\": ").Append(JN(r.FundamentalHz))
              .Append(", \"a1\": ").Append(JN(r.FundamentalAmplitude))
              .Append(", \"thdPercent\": ").Append(JN(r.ThdPercent))
              .Append(", \"noiseFloorDb\": ").Append(JN(r.NoiseFloorDb))
              .Append(", \"dcOffset\": ").Append(JN(r.DcOffset))
              .Append(", \"rms\": ").Append(JN(r.TotalRms))
              .Append("},\r\n");
            sb.Append("  \"harmonics\": [");
            if (r.HarmonicAmplitudes != null)
            {
                for (int h = 0; h < r.HarmonicAmplitudes.Length; h++)
                {
                    if (h > 0) sb.Append(", ");
                    sb.Append("{\"h\": ").Append(h + 2)
                      .Append(", \"freqHz\": ").Append(JN(r.FundamentalHz * (h + 2)))
                      .Append(", \"amplitude\": ").Append(JN(r.HarmonicAmplitudes[h]))
                      .Append('}');
                }
            }
            sb.Append("],\r\n");
            sb.Append("  \"notes\": ").Append(JStr(notes ?? "")).Append(",\r\n");
            sb.Append("  \"bins\": ").Append(r.Frequencies.Length).Append(",\r\n");
            sb.Append("  \"frequencyHz\": [");
            AppendArray(sb, r.Frequencies);
            sb.Append("],\r\n  \"amplitude\": [");
            AppendArray(sb, r.Amplitudes);
            sb.Append("],\r\n  \"db\": [");
            AppendArray(sb, r.Db);
            sb.Append("]\r\n}\r\n");
            return sb.ToString();
        }

        // ------------------------------------------------------------------
        // Spectrogram CSV (matrix: time rows x frequency columns)
        // ------------------------------------------------------------------
        /// <summary>Matrix export: header `time_s` + bin frequencies; one dB
        /// row per frame. P2-9: `time_s` is the frame's CELL start —
        /// (k·hop + (N−hop)/2)/fs, the cell [t, t + hop/fs) centered on its
        /// window (the same law the heatmap draws and the markers read;
        /// N == hop keeps the old window-start values bit-identical).
        /// R52: the convenience wrapper — the matrix streams through a
        /// StringWriter; the law lives in ONE place (WriteStftCsv) and
        /// the bytes are the old one-shot's exactly.</summary>
        public static string StftToCsv(StftResult r)
        {
            var sw = new StringWriter();
            WriteStftCsv(r, sw);
            return sw.ToString();
        }

        /// <summary>R52 (S14-09, the streaming half): THE MATRIX NEVER
        /// MATERIALIZES — one row per frame, field by field, straight
        /// into the caller's writer (the writer IS the buffer; the old
        /// one-shot built the whole frames x bins x ~17-byte text in
        /// memory and reached GB on large captures). The bytes are the
        /// old law's exactly (G17, explicit CRLF — never WriteLine, the
        /// caller's NewLine setting cannot change the file — and the
        /// P2-9 cell-start times). The writer is NEVER disposed here:
        /// the caller owns the stream's lifetime.</summary>
        public static void WriteStftCsv(StftResult r, TextWriter writer)
        {
            if (r == null) throw new ArgumentNullException("r");
            if (writer == null) throw new ArgumentNullException("writer");
            if (r.Db == null || r.FrameCount == 0 || r.Bins == 0)
            {
                throw new ArgumentException("Spectrogram result carries no frames.");
            }

            writer.Write("time_s");
            for (int k = 0; k < r.Bins; k++)
            {
                writer.Write(',');
                writer.Write(R(k * r.BinWidthHz));
            }
            writer.Write("\r\n");
            for (int f = 0; f < r.FrameCount; f++)
            {
                writer.Write(R(r.FrameStartSeconds[f]));
                var row = r.Db[f];
                for (int k = 0; k < r.Bins; k++)
                {
                    writer.Write(',');
                    writer.Write(R(row[k]));
                }
                writer.Write("\r\n");
            }
        }

        /// <summary>R84 (S16-02): the export's endgame — the matrix
        /// streams FROM THE SAMPLES through the SAME frame engine the
        /// display rode (the stage-5.7 streamer: bit-identical rows by
        /// contract), one row per frame straight into the writer. The
        /// bytes are WriteStftCsv's law exactly (G17, explicit CRLF,
        /// the P2-9 cell-start times) — on the same data the two
        /// writers are BYTE-IDENTICAL — and a POOLED display never
        /// degrades the file: every frame of the grid is written, at
        /// FULL resolution, while the in-memory result stays bounded
        /// (the R52 law taken to its end: the matrix never exists,
        /// not even in the writer). The writer is never disposed
        /// here; cancellationToken is checked every chunk (the UI's
        /// cancel arm); progress(done, total) fires once per
        /// chunk.</summary>
        public static void WriteStftCsvStreaming(double[] samples, double sampleRateHz,
            WindowKind window, int fftSize, int hop, WindowParams windowParams, bool removeDcPerFrame,
            TextWriter writer, CancellationToken cancellationToken, Action<long, long> progress)
        {
            if (samples == null) throw new ArgumentNullException("samples");
            if (writer == null) throw new ArgumentNullException("writer");
            NumericGuard.PositiveFinite(sampleRateHz, "sampleRateHz");
            if (fftSize < 8 || !FftEngine.IsPowerOfTwo(fftSize))
            {
                throw new ArgumentException("STFT window length must be a power of two >= 8, got " + fftSize + ".");
            }
            if (hop < 1 || hop > fftSize)
            {
                throw new ArgumentException("STFT hop must be in 1.." + fftSize + " samples, got " + hop + ".");
            }
            if (samples.Length < fftSize)
            {
                throw new ArgumentException("Block shorter than the STFT window: " + samples.Length +
                    " samples < N = " + fftSize + ". Pick a smaller window.");
            }
            cancellationToken.ThrowIfCancellationRequested();

            int n = fftSize;
            int bins = n / 2 + 1;
            double binWidthHz = sampleRateHz / n;
            writer.Write("time_s");
            for (int k = 0; k < bins; k++)
            {
                writer.Write(',');
                writer.Write(R(k * binWidthHz));
            }
            writer.Write("\r\n");

            var streamer = new StftStreamer(n, hop, window, sampleRateHz, windowParams, removeDcPerFrame);
            var rowBuffer = new double[bins];   // the ONE reused row (the F-10 sink law)
            const int ChunkSamples = 65536;
            long length = samples.Length;
            long offset = 0;
            while (offset < length)
            {
                cancellationToken.ThrowIfCancellationRequested();
                int take = (int)Math.Min(ChunkSamples, length - offset);
                streamer.FeedFrames(samples, (int)offset, take, rowBuffer,
                    delegate(double[] row, long frameIndex)
                    {
                        // P2-9: the frame's CELL start — the same law
                        // Analyze labels and the markers read.
                        writer.Write(R((frameIndex * hop + (n - hop) / 2.0) / sampleRateHz));
                        for (int k = 0; k < bins; k++)
                        {
                            writer.Write(',');
                            writer.Write(R(row[k]));
                        }
                        writer.Write("\r\n");
                    });
                offset += take;
                if (progress != null) progress(offset, length);
            }
        }

        // ------------------------------------------------------------------
        // Spectrogram JSON (metadata; the matrix belongs in the CSV)
        // ------------------------------------------------------------------
        /// <summary>Spectrogram metadata export — settings, shape, duration, strongest cell.</summary>
        public static string StftToJson(StftResult r, string sourceKind, string sourceName, string notes)
        {
            if (r == null) throw new ArgumentNullException("r");
            if (r.Db == null || r.FrameCount == 0 || r.Bins == 0)
            {
                throw new ArgumentException("Spectrogram result carries no frames.");
            }

            var sb = new StringBuilder(1024);
            sb.Append("{\r\n");
            sb.Append("  \"format\": \"enf-fft-stft\",\r\n");
            sb.Append("  \"version\": 1,\r\n");
            sb.Append("  \"exportedUtc\": \"").Append(DateTime.UtcNow.ToString("yyyy-MM-dd'T'HH:mm:ss'Z'", CultureInfo.InvariantCulture)).Append("\",\r\n");
            sb.Append("  \"source\": {\"kind\": ").Append(JStr(sourceKind)).Append(", \"name\": ").Append(JStr(sourceName)).Append("},\r\n");
            sb.Append("  \"analysis\": {\"fftSize\": ").Append(r.FftSize)
              .Append(", \"hop\": ").Append(r.Hop)
              .Append(", \"window\": ").Append(JStr(r.Window.ToString()))
              .Append(", \"sampleRateHz\": ").Append(JN(r.SampleRateHz))
              .Append(", \"binWidthHz\": ").Append(JN(r.BinWidthHz))
              .Append(", \"hopSeconds\": ").Append(JN(r.HopSeconds))
              .Append(", \"windowSeconds\": ").Append(JN(r.WindowSeconds))
              .Append("},\r\n");
            sb.Append("  \"shape\": {\"frames\": ").Append(r.FrameCount)
              .Append(", \"bins\": ").Append(r.Bins)
              .Append(", \"durationSeconds\": ").Append(JN(r.FrameCount * r.HopSeconds))
              .Append("},\r\n");
            sb.Append("  \"measurements\": {\"maxDb\": ").Append(JN(r.MaxDb)).Append("},\r\n");
            sb.Append("  \"notes\": ").Append(JStr(notes ?? "")).Append(",\r\n");
            sb.Append("  \"data\": \"matrix export lives in the companion CSV (rows = frame start times, columns = bin frequencies)\"\r\n}\r\n");
            return sb.ToString();
        }

        /// <summary>R84 (S16-02): the BOUNDED result's metadata export
        /// — the same fields the batch JSON carries, plus the pooled
        /// shape (the TRUE frame count AND the display columns — never
        /// silent about pooling). The matrix belongs in the companion
        /// CSV, which streams at FULL frame resolution from the
        /// source.</summary>
        public static string StftToJson(PooledStft r, string sourceKind, string sourceName, string notes)
        {
            if (r == null) throw new ArgumentNullException("r");
            if (r.Z == null || r.FrameCount == 0 || r.Bins == 0 || r.Columns == 0)
            {
                throw new ArgumentException("Spectrogram result carries no frames.");
            }

            var sb = new StringBuilder(1024);
            sb.Append("{\r\n");
            sb.Append("  \"format\": \"enf-fft-stft\",\r\n");
            sb.Append("  \"version\": 1,\r\n");
            sb.Append("  \"exportedUtc\": \"").Append(DateTime.UtcNow.ToString("yyyy-MM-dd'T'HH:mm:ss'Z'", CultureInfo.InvariantCulture)).Append("\",\r\n");
            sb.Append("  \"source\": {\"kind\": ").Append(JStr(sourceKind)).Append(", \"name\": ").Append(JStr(sourceName)).Append("},\r\n");
            sb.Append("  \"analysis\": {\"fftSize\": ").Append(r.FftSize)
              .Append(", \"hop\": ").Append(r.Hop)
              .Append(", \"window\": ").Append(JStr(r.Window.ToString()))
              .Append(", \"sampleRateHz\": ").Append(JN(r.SampleRateHz))
              .Append(", \"binWidthHz\": ").Append(JN(r.BinWidthHz))
              .Append(", \"hopSeconds\": ").Append(JN(r.HopSeconds))
              .Append(", \"windowSeconds\": ").Append(JN(r.WindowSeconds))
              .Append("},\r\n");
            sb.Append("  \"shape\": {\"frames\": ").Append(r.FrameCount)
              .Append(", \"bins\": ").Append(r.Bins)
              .Append(", \"pooledColumns\": ").Append(r.Columns)
              .Append(", \"pooled\": ").Append(r.Pooled ? "true" : "false")
              .Append(", \"durationSeconds\": ").Append(JN(r.FrameCount * r.HopSeconds))
              .Append("},\r\n");
            sb.Append("  \"measurements\": {\"maxDb\": ").Append(JN(r.MaxDb)).Append("},\r\n");
            sb.Append("  \"notes\": ").Append(JStr(notes ?? "")).Append(",\r\n");
            sb.Append("  \"data\": \"matrix export lives in the companion CSV (rows = frame start times, columns = bin frequencies — streamed at FULL frame resolution even when the display was pooled)\"\r\n}\r\n");
            return sb.ToString();
        }

        // ------------------------------------------------------------------
        // Helpers
        // ------------------------------------------------------------------
        /// <summary>Round-trippable invariant number. S14-09 (the V2
        /// audit's export item, R47): "R" is the shortest round-trip only
        /// on net10 — on net472 it is NOT guaranteed (the known Framework
        /// hole), so the twin builds' exports parsed to DIFFERENT doubles.
        /// G17 round-trips on BOTH TFMs (shortest on net10, padded to 17
        /// digits where needed on net472).</summary>
        private static string R(double value)
        {
            return value.ToString("G17", CultureInfo.InvariantCulture);
        }

        /// <summary>S14-09 (R47): a JSON numeric slot — a non-finite
        /// number writes null (the honest absent). Bare NaN/Infinity made
        /// the whole file INVALID JSON (every strict parser rejects it);
        /// null is the valid encoding for "no measurement".</summary>
        private static string JN(double value)
        {
            return double.IsNaN(value) || double.IsInfinity(value)
                ? "null"
                : value.ToString("G17", CultureInfo.InvariantCulture);
        }

        private static void AppendArray(StringBuilder sb, double[] values)
        {
            // S14-09 (R47): the JSON data arrays ride the JN law — a
            // non-finite member writes null (bare NaN/Infinity made the
            // whole file invalid JSON)
            for (int i = 0; i < values.Length; i++)
            {
                if (i > 0) sb.Append(", ");
                sb.Append(JN(values[i]));
            }
        }

        /// <summary>JSON string literal with escaping (quotes, backslash, control chars).</summary>
        private static string JStr(string text)
        {
            if (text == null) text = "";
            var sb = new StringBuilder(text.Length + 2);
            sb.Append('"');
            foreach (char c in text)
            {
                switch (c)
                {
                    case '"': sb.Append("\\\""); break;
                    case '\\': sb.Append("\\\\"); break;
                    case '\n': sb.Append("\\n"); break;
                    case '\r': sb.Append("\\r"); break;
                    case '\t': sb.Append("\\t"); break;
                    default:
                        if (c < ' ')
                        {
                            sb.Append("\\u").Append(((int)c).ToString("x4", CultureInfo.InvariantCulture));
                        }
                        else
                        {
                            sb.Append(c);
                        }
                        break;
                }
            }
            sb.Append('"');
            return sb.ToString();
        }
    }
}
