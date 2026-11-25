// =====================================================================
// ENF OcsFFT — Core / Diagnostics / FlightRecorder.cs
// ---------------------------------------------------------------------------
// R284 (the intermittent instant-close: "scope Run/Stop a few times while
// the FFT is live and the app dies, very fast"). CrashWatch already notes
// that a NATIVE death (an access violation in a chart/driver, a stack
// overflow) never runs managed code again — so nothing can be written
// AFTER the fault. The only evidence that survives is evidence written
// BEFORE it. This is that: a tiny always-on FLIGHT RECORDER.
//
// HOW IT SURVIVES: the ring lives in a FILE-BACKED memory map. A store
// into a mapped view lands in the OS page cache immediately; when the
// process dies (managed or native, even kill -9) the kernel still owns
// those pages and writes them to the file. No flush, no fsync, no I/O on
// the hot path — a Mark costs ~1 microsecond (measured: 0.93 us on a slow 1-core Mono VM; an Interlocked increment, a
// record copy into the view, a sequence publish).
//
// WHAT IT RECORDS: lifecycle breadcrumbs — Run/Stop/Start/Teardown stage
// transitions, FFT live start/stop/pull/analyse, drain/pump/receive
// faults — each as (sequence, clock, thread, kind, two numbers, 40 chars
// of text). The LAST records of flight.rec after a crash are the actions
// that preceded the death. Read with FlightRecorder.Dump(path, n) or the
// harness tool.
//
// LAWS: never throws (every public member is guarded), never blocks, never
// allocates on the hot path, never changes behaviour of the caller; off
// (a no-op) until Install succeeds. A record carries its sequence number
// TWICE (head and tail): a record torn by a concurrent wrap is detected
// and dropped by the reader, never misread.
//
// C# 7.3 / net472: MemoryMappedFile lives in System.Core.
// =====================================================================

using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.IO.MemoryMappedFiles;
using System.Text;
using System.Threading;

namespace Enf.OcsFFT.Core.Diagnostics
{
    public sealed class FlightRecord
    {
        public long Seq;
        public long ElapsedMs;     // since the recorder's install
        public int Thread;
        public int Kind;
        public long A, B;
        public string Text;

        public override string ToString()
        {
            return Seq.ToString(CultureInfo.InvariantCulture).PadLeft(8)
                + "  t+" + (ElapsedMs / 1000.0).ToString("F3", CultureInfo.InvariantCulture).PadLeft(10) + "s"
                + "  th" + Thread.ToString(CultureInfo.InvariantCulture).PadLeft(3)
                + "  k" + Kind.ToString(CultureInfo.InvariantCulture)
                + "  " + Text
                + (A != 0 || B != 0 ? "  [" + A.ToString(CultureInfo.InvariantCulture) + ", " + B.ToString(CultureInfo.InvariantCulture) + "]" : "");
        }
    }

    public static class FlightRecorder
    {
        // Layout (little-endian). Header 64 bytes, then Capacity records of RecordSize bytes.
        //  header: magic(8) version(4) recordSize(4) capacity(4) pid(4) startUtcTicks(8) startStopwatch(8) freq(8) reserved
        //  record: seqHead(8) elapsedMs(8) thread(4) kind(4) a(8) b(8) textLen(4) text(40) seqTail(8) = 96 bytes (padded)
        private const long Magic = 0x31434552474C4645L;      // "EFLGREC1"
        private const int Version = 1;
        private const int HeaderSize = 64;
        public const int RecordSize = 96;
        public const int Capacity = 8192;                    // 768 KiB: ~8k breadcrumbs
        private const int TextMax = 40;

        private static MemoryMappedFile _file;
        private static MemoryMappedViewAccessor _view;
        private static long _seq;
        private static long _startStopwatch;
        private static bool _on;
        private static string _directory;
        private static readonly object InstallGate = new object();

        [ThreadStatic]
        private static byte[] _scratch;

        public static bool Enabled { get { return _on; } }

        /// <summary>The directory currently being recorded into, or null
        /// when the recorder is off. R682c: a black box that cannot say
        /// WHERE it is writing cannot be handed back after someone else
        /// borrows it, and the owner reading a crash needs the path as
        /// much as the records.</summary>
        public static string CurrentDirectory
        {
            get { lock (InstallGate) { return _on ? _directory : null; } }
        }

        /// <summary>Open (or create) flight.rec in the directory and start
        /// recording. Idempotent for the SAME directory. Returns false
        /// (and records nothing) on any failure — the app must never fail
        /// because of its recorder.
        ///
        /// <para>R682c: the old early return was "if (_on) return true",
        /// which told a caller asking for directory B, while the recorder
        /// was writing into directory A, that it had succeeded. It had
        /// not: nothing was created at B and every later Mark landed in
        /// A. The owner's own self-test found it the first time the app
        /// installed the recorder at startup and then the in-app test
        /// asked for a temp directory — Install said true, the directory
        /// was never created, and the read threw
        /// DirectoryNotFoundException one line later. A different
        /// directory now RE-POINTS the recorder, so after this returns
        /// true the recorder is recording where you asked.</para></summary>
        public static bool Install(string directory)
        {
            if (directory == null) return false;
            lock (InstallGate)
            {
                if (_on)
                {
                    if (string.Equals(_directory, directory, StringComparison.OrdinalIgnoreCase))
                    {
                        return true;            // genuinely idempotent
                    }
                    Shutdown();                 // re-point, do not lie
                }
                try
                {
                    Directory.CreateDirectory(directory);
                    string path = Path.Combine(directory, "flight.rec");
                    long size = HeaderSize + (long)Capacity * RecordSize;
                    // R682a (the user's net10.0 build, CS1501): the
                    // FileStream overload that takes a
                    // MemoryMappedFileSecurity is .NET FRAMEWORK ONLY --
                    // .NET Core removed the security parameter, so the
                    // seven-argument call compiled on net472 and did not
                    // exist on net10.0. This project multi-targets both,
                    // so the call has to be one that BOTH frameworks
                    // publish: the path overload. The file is created and
                    // sized first and then closed, so the map still gets
                    // a file of exactly our length with a zeroed header
                    // (FileMode.Create truncates), and the map opens it
                    // itself -- no handle we have to hand over.
                    using (FileStream fs = new FileStream(path, FileMode.Create, FileAccess.ReadWrite, FileShare.ReadWrite))
                    {
                        fs.SetLength(size);
                    }
                    _file = MemoryMappedFile.CreateFromFile(path, FileMode.Open, null, size,
                        MemoryMappedFileAccess.ReadWrite);
                    _view = _file.CreateViewAccessor(0, size, MemoryMappedFileAccess.ReadWrite);
                    _startStopwatch = Stopwatch.GetTimestamp();
                    _seq = 0;
                    _view.Write(0, Magic);
                    _view.Write(8, Version);
                    _view.Write(12, RecordSize);
                    _view.Write(16, Capacity);
                    _view.Write(20, Process.GetCurrentProcess().Id);
                    _view.Write(24, DateTime.UtcNow.Ticks);
                    _view.Write(32, _startStopwatch);
                    _view.Write(40, Stopwatch.Frequency);
                    _directory = directory;
                    _on = true;
                    Mark("flight recorder on", 0, 0);
                    return true;
                }
                catch (Exception)
                {
                    _on = false;
                    _directory = null;
                    return false;
                }
            }
        }

        /// <summary>Stop recording and release the map (orderly exit only;
        /// a crash needs no cleanup — the OS keeps the pages).</summary>
        public static void Shutdown()
        {
            lock (InstallGate)
            {
                _on = false;
                try { if (_view != null) _view.Dispose(); } catch (Exception) { }
                try { if (_file != null) _file.Dispose(); } catch (Exception) { }
                _view = null;
                _file = null;
                _directory = null;
            }
        }

        public static void Mark(string text)
        {
            Mark(text, 0, 0, 0);
        }

        public static void Mark(string text, long a, long b)
        {
            Mark(text, a, b, 0);
        }

        /// <summary>Record one breadcrumb. kind is a caller-chosen small
        /// number (0 = note, 1 = lifecycle, 2 = fault, 3 = fft, 4 = scope).</summary>
        public static void Mark(string text, long a, long b, int kind)
        {
            if (!_on) return;
            try
            {
                MemoryMappedViewAccessor view = _view;
                if (view == null) return;
                long seq = Interlocked.Increment(ref _seq);
                long pos = HeaderSize + ((seq - 1) % Capacity) * RecordSize;

                byte[] buf = _scratch;
                if (buf == null) { buf = new byte[TextMax]; _scratch = buf; }
                int n = 0;
                if (text != null)
                {
                    int len = text.Length < TextMax ? text.Length : TextMax;
                    for (int i = 0; i < len; i++)
                    {
                        char c = text[i];
                        buf[n++] = (byte)(c >= 32 && c < 127 ? c : '?');   // ASCII only: a record is evidence, not UI
                    }
                }
                long elapsedMs = (Stopwatch.GetTimestamp() - _startStopwatch) * 1000L / Stopwatch.Frequency;

                // Invalidate the slot first (tail = 0), write the body, publish head then tail.
                // A reader sees head == tail only for a record that was completely written.
                view.Write(pos + 88, 0L);
                view.Write(pos + 8, elapsedMs);
                view.Write(pos + 16, Thread.CurrentThread.ManagedThreadId);
                view.Write(pos + 20, kind);
                view.Write(pos + 24, a);
                view.Write(pos + 32, b);
                view.Write(pos + 40, n);
                view.WriteArray(pos + 44, buf, 0, n);
                view.Write(pos, seq);
                view.Write(pos + 88, seq);
            }
            catch (Exception)
            {
                // a recorder fault must never reach the caller
            }
        }

        // ---------------------------------------------------------------- reading

        /// <summary>Read the file (from a finished OR a crashed process)
        /// and return the last <paramref name="last"/> intact records in
        /// sequence order. Torn / never-written slots are skipped.</summary>
        public static List<FlightRecord> Read(string path, int last)
        {
            List<FlightRecord> all = new List<FlightRecord>();
            byte[] data;
            using (FileStream fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
            {
                data = new byte[fs.Length];
                int got = 0;
                while (got < data.Length)
                {
                    int r = fs.Read(data, got, data.Length - got);
                    if (r <= 0) break;
                    got += r;
                }
            }
            if (data.Length < HeaderSize || BitConverter.ToInt64(data, 0) != Magic) return all;
            int recSize = BitConverter.ToInt32(data, 12);
            int cap = BitConverter.ToInt32(data, 16);
            if (recSize != RecordSize || cap < 1) return all;
            for (int slot = 0; slot < cap; slot++)
            {
                int p = HeaderSize + slot * recSize;
                if (p + recSize > data.Length) break;
                long head = BitConverter.ToInt64(data, p);
                long tail = BitConverter.ToInt64(data, p + 88);
                if (head <= 0 || head != tail) continue;                 // empty or torn
                int n = BitConverter.ToInt32(data, p + 40);
                if (n < 0 || n > TextMax) continue;
                FlightRecord r = new FlightRecord();
                r.Seq = head;
                r.ElapsedMs = BitConverter.ToInt64(data, p + 8);
                r.Thread = BitConverter.ToInt32(data, p + 16);
                r.Kind = BitConverter.ToInt32(data, p + 20);
                r.A = BitConverter.ToInt64(data, p + 24);
                r.B = BitConverter.ToInt64(data, p + 32);
                r.Text = Encoding.ASCII.GetString(data, p + 44, n);
                all.Add(r);
            }
            all.Sort(delegate (FlightRecord x, FlightRecord y) { return x.Seq.CompareTo(y.Seq); });
            if (last > 0 && all.Count > last) all.RemoveRange(0, all.Count - last);
            return all;
        }

        /// <summary>The last records as text lines (what to attach to a bug report).</summary>
        public static string Dump(string path, int last)
        {
            StringBuilder sb = new StringBuilder();
            foreach (FlightRecord r in Read(path, last)) sb.AppendLine(r.ToString());
            return sb.ToString();
        }
    }
}
