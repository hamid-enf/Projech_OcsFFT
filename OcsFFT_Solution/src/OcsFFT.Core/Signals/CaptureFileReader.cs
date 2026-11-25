// =====================================================================
//   ENF OCS-FFT -- reading a lossless capture file back.
//
//   R742 wrote a 64-byte header BEFORE the first sample and patched the
//   count on close. That only pays off if something can read it, so this
//   is the other half: the format's single reader, in Core, where the
//   self-test can check it against bytes this same assembly wrote.
// =====================================================================
using System;
using System.Globalization;
using System.IO;
using System.Text;

namespace Enf.OcsFFT.Core.Signals
{
    /// <summary>R742: the header of a raw capture file, as written by
    /// <see cref="LosslessCaptureStore"/>. Everything a reader needs to
    /// interpret the payload without a sidecar JSON or a guess.</summary>
    public sealed class CaptureFileHeader
    {
        public const int SizeBytes = 64;
        public const string Magic = "ENFCAP01";
        public const int CurrentVersion = 1;

        /// <summary>Sample rate the file was recorded at, in Hz.</summary>
        public double SampleRateHz;
        /// <summary>1 for this format: one file per channel.</summary>
        public int Channels;
        /// <summary>UTC start time, in .NET ticks.</summary>
        public long StartUtcTicks;
        /// <summary>Bytes per sample (8 for IEEE-754 double).</summary>
        public int SampleBytes;
        /// <summary>The RAM budget of the store that produced the file.</summary>
        public long BudgetBytes;
        /// <summary>Sample count, or -1 when the writer never closed the file
        /// (a crash). A reader then trusts the file length instead.</summary>
        public long SampleCount;
        public int Version;

        public DateTime StartUtc { get { return new DateTime(StartUtcTicks, DateTimeKind.Utc); } }
        public bool CountIsKnown { get { return SampleCount >= 0; } }

        public string Describe()
        {
            var ci = CultureInfo.InvariantCulture;
            string s = "ENF capture, "
                + (SampleRateHz / 1e6).ToString("0.###", ci) + " MS/s, "
                + SampleRateHz.ToString("N0", ci) + " Hz";
            if (SampleRateHz < 1e6)
            {
                s = "ENF capture, " + (SampleRateHz / 1e3).ToString("0.###", ci) + " kS/s, "
                    + SampleRateHz.ToString("N0", ci) + " Hz";
            }
            if (CountIsKnown)
            {
                double secs = SampleRateHz > 0 ? SampleCount / SampleRateHz : 0.0;
                s += ", " + SampleCount.ToString("N0", ci) + " samples ("
                    + secs.ToString("0.###", ci) + " s)";
            }
            else
            {
                s += ", length unknown (the writer did not close cleanly)";
            }
            s += ", started " + StartUtc.ToString("yyyy-MM-dd HH:mm:ss", ci) + " UTC";
            return s;
        }
    }

    /// <summary>R742: writes the 64-byte header. The reader and the writer
    /// sit in the same file on purpose -- a format with two independent
    /// definitions drifts, and the drift shows up as a file that opens to
    /// silence. <see cref="LosslessCaptureStore"/> calls this, and so does
    /// the panel's manual save.</summary>
    public static class CaptureFileHeaderWriter
    {
        /// <summary>Build the header bytes for a file about to be written.
        /// <paramref name="sampleCount"/> is -1 while a file is still being
        /// appended to; the writer patches offset 48 on close.</summary>
        public static byte[] Build(double sampleRateHz, long budgetBytes,
            long startUtcTicks, long sampleCount)
        {
            var h = new byte[CaptureFileHeader.SizeBytes];
            byte[] magic = Encoding.ASCII.GetBytes(CaptureFileHeader.Magic);
            Array.Copy(magic, h, 8);
            PutI32(h, 8, CaptureFileHeader.CurrentVersion);
            PutI64(h, 12, BitConverter.DoubleToInt64Bits(sampleRateHz));
            PutI32(h, 20, 1);
            PutI64(h, 24, startUtcTicks);
            PutI32(h, 32, 8);
            PutI32(h, 36, 0);
            PutI64(h, 40, budgetBytes);
            PutI64(h, 48, sampleCount);
            PutI64(h, 56, 0L);
            return h;
        }

        /// <summary>The 8 bytes that patch the count field at offset 48.</summary>
        public static byte[] CountPatch(long sampleCount)
        {
            var n = new byte[8];
            PutI64(n, 0, sampleCount);
            return n;
        }

        public static void PutI32(byte[] b, int at, int v)
        {
            b[at] = (byte)v; b[at + 1] = (byte)(v >> 8);
            b[at + 2] = (byte)(v >> 16); b[at + 3] = (byte)(v >> 24);
        }

        public static void PutI64(byte[] b, int at, long v)
        {
            for (int i = 0; i < 8; i++) b[at + i] = (byte)(v >> (8 * i));
        }
    }

    /// <summary>R742: reads a capture file written by LosslessCaptureStore.
    ///
    /// Deliberately tolerant: a file whose magic does not match is treated as
    /// BARE samples (offset zero, no header), because the earlier build wrote
    /// exactly that and a user who recorded with it should not be told their
    /// data is unreadable. Everything else -- a truncated tail, a NaN count,
    /// a zero rate -- degrades to a stated fact rather than an exception,
    /// except a genuinely empty path, which is a caller error.</summary>
    public static class CaptureFileReader
    {
        /// <summary>Read the header, or return null when the file carries no
        /// header (bare samples from an older build).</summary>
        public static CaptureFileHeader TryReadHeader(string path)
        {
            if (string.IsNullOrEmpty(path)) return null;
            // R746i: THE NAME IS A PROMISE AND THIS CLASS STATES IT TOO --
            // "everything else degrades to a stated fact rather than an
            // exception, except a genuinely empty path, which is a caller
            // error." A file that does not exist yet is not a caller error:
            // the store opens its stream lazily on the writer thread, so a
            // reader that arrives between EnqueueDisk and the writer's first
            // flush sees a path with nothing at it. That is "no header yet",
            // which is a fact, and it is the same answer a 32-byte bare file
            // gets. Letting FileNotFoundException escape made a Try method
            // throw on the one case its own summary said it would not, and it
            // turned a self-test into a suite abort.
            try
            {
                return ReadHeaderCore(path);
            }
            catch (FileNotFoundException) { return null; }
            catch (DirectoryNotFoundException) { return null; }
        }

        private static CaptureFileHeader ReadHeaderCore(string path)
        {
            using (var fs = new FileStream(path, FileMode.Open, FileAccess.Read,
                FileShare.ReadWrite, 1 << 16, FileOptions.SequentialScan))
            {
                if (fs.Length < CaptureFileHeader.SizeBytes) return null;
                var h = new byte[CaptureFileHeader.SizeBytes];
                int got = fs.Read(h, 0, h.Length);
                if (got < h.Length) return null;
                string magic = Encoding.ASCII.GetString(h, 0, 8);
                if (magic != CaptureFileHeader.Magic) return null;

                var head = new CaptureFileHeader();
                head.Version = GetI32(h, 8);
                head.SampleRateHz = GetF64(h, 12);
                head.Channels = GetI32(h, 20);
                head.StartUtcTicks = GetI64(h, 24);
                head.SampleBytes = GetI32(h, 32);
                head.BudgetBytes = GetI64(h, 40);
                head.SampleCount = GetI64(h, 48);
                return head;
            }
        }

        /// <summary>The payload offset for <paramref name="header"/>: 64 with a
        /// header, 0 for bare samples.</summary>
        public static long DataOffset(CaptureFileHeader header)
        {
            return header == null ? 0L : CaptureFileHeader.SizeBytes;
        }

        /// <summary>How many complete samples the file actually holds,
        /// counted from its length rather than trusted from the header. The
        /// smaller of the two is what a reader may safely consume -- a file
        /// truncated by a full disk has a header that still claims the old
        /// count.</summary>
        public static long CountSamplesOnDisk(string path, CaptureFileHeader header)
        {
            if (string.IsNullOrEmpty(path)) return 0;
            long len = new FileInfo(path).Length - DataOffset(header);
            if (len <= 0) return 0;
            long byLength = len / 8;
            if (header != null && header.CountIsKnown && header.SampleCount < byLength)
                return header.SampleCount;
            return byLength;
        }

        /// <summary>Read every sample, streaming in blocks so a multi-gigabyte
        /// file never needs a matching array. Returns how many were handed to
        /// <paramref name="sink"/>; the sample rate the caller should apply
        /// travels through <paramref name="sampleRateHz"/> (0 when the file
        /// carries no header).</summary>
        public static long Read(string path, Action<double[], int> sink, out double sampleRateHz)
        {
            if (sink == null) throw new ArgumentNullException("sink");
            if (string.IsNullOrEmpty(path)) throw new ArgumentNullException("path");
            sampleRateHz = 0.0;

            CaptureFileHeader header = TryReadHeader(path);
            if (header != null && !(header.SampleRateHz > 0.0))
            {
                throw new InvalidDataException(
                    "The capture header declares no usable sample rate, so the "
                    + "payload cannot be placed on a time axis.");
            }
            if (header != null) sampleRateHz = header.SampleRateHz;

            long toRead = CountSamplesOnDisk(path, header);
            if (toRead <= 0) return 0;

            long done = 0;
            const int chunk = 65536;   // 512 KiB of doubles: LOH-sized, but reused
            var buf = new byte[chunk * 8];
            var samples = new double[chunk];
            using (var fs = new FileStream(path, FileMode.Open, FileAccess.Read,
                FileShare.ReadWrite, 1 << 16, FileOptions.SequentialScan))
            {
                fs.Seek(DataOffset(header), SeekOrigin.Begin);
                while (done < toRead)
                {
                    int want = (int)Math.Min(chunk, toRead - done);
                    int gotBytes = fs.Read(buf, 0, want * 8);
                    int got = gotBytes / 8;
                    if (got <= 0) break;   // a short file is a short file: stop, do not spin
                    for (int i = 0; i < got; i++)
                    {
                        long bits = 0;
                        for (int b = 7; b >= 0; b--) bits = (bits << 8) | buf[i * 8 + b];
                        samples[i] = BitConverter.Int64BitsToDouble(bits);
                    }
                    sink(samples, got);
                    done += got;
                }
            }
            return done;
        }

        private static int GetI32(byte[] b, int at)
        {
            return b[at] | (b[at + 1] << 8) | (b[at + 2] << 16) | (b[at + 3] << 24);
        }

        private static long GetI64(byte[] b, int at)
        {
            long v = 0;
            for (int i = 7; i >= 0; i--) v = (v << 8) | b[at + i];
            return v;
        }

        private static double GetF64(byte[] b, int at)
        {
            return BitConverter.Int64BitsToDouble(GetI64(b, at));
        }
    }
}
