using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using Enf.OcsFFT.Core;
using Enf.OcsFFT.Core.Capture;

// A byte-level cross-language fixture generator, not a hardware test.
internal static class Program
{
    private static void Require(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException(message);
    }

    private static double[] Samples(int first, int count)
    {
        var values = new double[count];
        for (int i = 0; i < count; i++) values[i] = (first + i) / 16.0;
        return values;
    }

    private static void CopyShared(string source, string destination)
    {
        using (var input = new FileStream(source, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
        using (var output = new FileStream(destination, FileMode.CreateNew, FileAccess.Write))
            input.CopyTo(output);
    }

    private static void MakeOrphan(string source, string destination)
    {
        byte[] file = File.ReadAllBytes(source);
        int payloadStart = CaptureFile.Magic.Length + 4;
        int length = BitConverter.ToInt32(file, CaptureFile.Magic.Length);
        var header = (Dictionary<string, object>)Json.Read(Encoding.UTF8.GetString(file, payloadStart, length));
        var parameters = (Dictionary<string, object>)header["source_params"];
        parameters.Remove("gaps"); // leave total > 0; payload and its checksum unchanged
        byte[] json = new UTF8Encoding(false).GetBytes(Json.Write(header));
        using (var output = new FileStream(destination, FileMode.CreateNew, FileAccess.Write))
        {
            byte[] magic = Encoding.ASCII.GetBytes(CaptureFile.Magic);
            byte[] size = BitConverter.GetBytes(json.Length);
            output.Write(magic, 0, magic.Length);
            output.Write(size, 0, size.Length);
            output.Write(json, 0, json.Length);
            output.Write(file, payloadStart + length, file.Length - payloadStart - length);
        }
    }

    private static bool RefusesInvalid(Action action)
    {
        try { action(); return false; }
        catch (InvalidDataException) { return true; }
    }

    private static int Scan(string directory)
    {
        string[] files = Directory.GetFiles(directory, "*.enfcap");
        Array.Sort(files, StringComparer.Ordinal);
        foreach (string path in files)
        {
            string name = Path.GetFileName(path);
            try
            {
                CaptureData loaded = CaptureFile.Load(path);
                CaptureFile.CaptureHeaderInfo header = CaptureFile.ReadHeader(path);
                UnifiedCapture unified = CaptureFile.LoadUnified(path); // schema-1 entry point too
                CaptureData projected = unified.ToAnalog();
                bool same = loaded.Gaps.Length == header.Gaps.Length && loaded.Gaps.Length == projected.Gaps.Length
                    && loaded.GapsTotalMissing == header.GapsTotalMissing && loaded.GapsTotalMissing == projected.GapsTotalMissing
                    && loaded.GapsTruncated == header.GapsTruncated && loaded.GapsTruncated == projected.GapsTruncated
                    && loaded.Interrupted == header.Interrupted && loaded.Interrupted == projected.Interrupted
                    && unified.HasV1AnalogOrigin && unified.V1Interrupted == loaded.Interrupted
                    && unified.V1HasReportedLoss == (loaded.Gaps.Length != 0 || loaded.GapsTotalMissing != 0 || loaded.GapsTruncated);
                var pairs = new string[loaded.Gaps.Length];
                for (int i = 0; i < pairs.Length; i++)
                {
                    CaptureGap gap = loaded.Gaps[i];
                    same = same && gap.Index == header.Gaps[i].Index && gap.Missing == header.Gaps[i].Missing
                        && gap.Index == projected.Gaps[i].Index && gap.Missing == projected.Gaps[i].Missing;
                    pairs[i] = gap.Index.ToString(CultureInfo.InvariantCulture) + ":"
                        + gap.Missing.ToString(CultureInfo.InvariantCulture);
                }
                if (!same) { Console.WriteLine(name + "\terror\theader, load and v1 projection differ"); continue; }
                Console.WriteLine(name + "\tok\t" + loaded.GapsTotalMissing.ToString(CultureInfo.InvariantCulture)
                    + "\t" + (loaded.GapsTruncated ? "1" : "0") + "\t" + (loaded.Interrupted ? "1" : "0")
                    + "\t" + string.Join(";", pairs));
            }
            catch (InvalidDataException) { Console.WriteLine(name + "\tinvalid"); }
            catch (Exception ex) { Console.WriteLine(name + "\terror\t" + ex.GetType().Name); }
        }
        return 0;
    }

    private static int MakeLargeFixtures(string output)
    {
        string dir = Path.GetFullPath(output);
        if (Directory.Exists(dir) || File.Exists(dir))
            throw new IOException("Output path already exists; choose a new directory: " + dir);
        Directory.CreateDirectory(dir);
        var capture = new CaptureData
        {
            SampleRateHz = 1000,
            Samples = new double[4000001],
            CreatedUtc = DateTime.UtcNow,
            SourceType = "probe/lazy-synthetic"
        };
        string normal = Path.Combine(dir, "large-normal.enfcap");
        string interrupted = Path.Combine(dir, "large-interrupted.enfcap");
        string damaged = Path.Combine(dir, "large-damaged.enfcap");
        CaptureFile.Save(normal, capture);
        capture.Interrupted = true;
        CaptureFile.Save(interrupted, capture);
        CopyShared(normal, damaged);
        using (var file = new FileStream(damaged, FileMode.Open, FileAccess.ReadWrite))
        {
            file.Seek(-1, SeekOrigin.End);
            int value = file.ReadByte();
            file.Seek(-1, SeekOrigin.End);
            file.WriteByte((byte)(value ^ 1));
        }
        Require(!CaptureFile.ReadHeader(normal).Interrupted && CaptureFile.ReadHeader(interrupted).Interrupted
            && CaptureFile.ReadHeader(damaged).SampleCount == 4000001
            && RefusesInvalid(delegate { CaptureFile.Load(damaged); }), "large fixture integrity mismatch");
        Console.WriteLine("Large lazy probe: 3 fixtures written and checked in " + dir + " (about 92 MiB).");
        Console.WriteLine("A header-only open does not detect the deliberately damaged payload.");
        return 0;
    }

    private static int Main(string[] args)
    {
        try
        {
            if (args.Length == 2 && args[0] == "--scan") return Scan(args[1]);
            if (args.Length == 2 && args[0] == "--large") return MakeLargeFixtures(args[1]);
            if (args.Length != 1) throw new ArgumentException("Usage: CaptureGapProbe <new-output-directory> | --scan <directory> | --large <new-output-directory>");
            string dir = Path.GetFullPath(args[0]);
            if (Directory.Exists(dir) || File.Exists(dir))
                throw new IOException("Output path already exists; choose a new directory: " + dir);
            Directory.CreateDirectory(dir);

            var typed = new CaptureData
            {
                SampleRateHz = 1024,
                Samples = Samples(0, 16),
                CreatedUtc = new DateTime(2026, 10, 28, 0, 0, 0, DateTimeKind.Utc),
                SourceType = "probe/typed",
                SourceParams = new Dictionary<string, object> { { "fixture", "typed-only" } },
                Gaps = new[] { new CaptureGap(0, 2), new CaptureGap(6, 3), new CaptureGap(16, 1) },
                GapsTotalMissing = 6,
                Interrupted = true
            };
            string typedPath = Path.Combine(dir, "typed.enfcap");
            CaptureFile.Save(typedPath, typed);
            CaptureData typedLoaded = CaptureFile.Load(typedPath);
            Require(typedLoaded.Gaps.Length == 3 && typedLoaded.Gaps[1].Index == 6
                && typedLoaded.GapsTotalMissing == 6 && typedLoaded.Interrupted
                && !typed.SourceParams.ContainsKey("gaps"), "typed ledger did not round-trip");

            var emptyTruncated = new CaptureData
            {
                SampleRateHz = 1024,
                Samples = Samples(0, 16),
                CreatedUtc = DateTime.UtcNow,
                SourceType = "probe/empty-truncated",
                GapsTotalMissing = 5,
                GapsTruncated = true
            };
            string emptyPath = Path.Combine(dir, "empty-truncated.enfcap");
            CaptureFile.Save(emptyPath, emptyTruncated);
            CaptureData emptyLoaded = CaptureFile.Load(emptyPath);
            Require(emptyLoaded.Gaps.Length == 0 && emptyLoaded.GapsTotalMissing == 5
                && emptyLoaded.GapsTruncated, "empty truncated ledger did not round-trip");

            string closedPath = Path.Combine(dir, "recorder-closed.enfcap");
            string checkpointPath = Path.Combine(dir, "recorder-checkpoint.enfcap");
            using (var recorder = new DeepRecorder(closedPath, 1024, "probe/recorder"))
            {
                recorder.Append(Samples(0, 6));
                recorder.NoteGap(3);
                recorder.Append(Samples(6, 10));
                recorder.FlushCheckpoint();
                CaptureData checkpoint = CaptureFile.Load(closedPath);
                Require(checkpoint.Interrupted && checkpoint.Gaps.Length == 1
                    && checkpoint.Gaps[0].Index == 6 && checkpoint.GapsTotalMissing == 3,
                    "checkpoint gap or interruption was lost");
                CopyShared(closedPath, checkpointPath);
                recorder.Close();
            }
            Require(!CaptureFile.Load(closedPath).Interrupted && CaptureFile.Load(checkpointPath).Interrupted,
                "closed/checkpoint interruption mismatch");

            string cappedPath = Path.Combine(dir, "recorder-capped.enfcap");
            using (var capped = new DeepRecorder(cappedPath, 1024, "probe/capped"))
            {
                capped.Append(Samples(0, 4));
                for (int i = 0; i < DeepRecorder.MaxGapEntries + 4; i++) capped.NoteGap(1);
                capped.Close();
            }
            CaptureData cappedLoaded = CaptureFile.Load(cappedPath);
            Require(cappedLoaded.Gaps.Length == 256 && cappedLoaded.GapsTotalMissing == 260
                && cappedLoaded.GapsTruncated, "capped ledger mismatch");

            string overflowPath = Path.Combine(dir, "recorder-overflow.enfcap");
            using (var overflow = new DeepRecorder(overflowPath, 1024, "probe/overflow"))
            {
                overflow.Append(Samples(0, 1));
                overflow.NoteGap(long.MaxValue - 1);
                bool noteRefused = false, appendRefused = false;
                try { overflow.NoteGap(2); } catch (InvalidOperationException) { noteRefused = true; }
                try { overflow.Append(Samples(1, 1)); } catch (InvalidOperationException) { appendRefused = true; }
                Require(noteRefused && appendRefused, "overflow did not stop the post-gap append");
                overflow.Close();
            }
            CaptureData prefix = CaptureFile.Load(overflowPath);
            Require(prefix.Interrupted && prefix.Samples.Length == 1
                && prefix.GapsTotalMissing == long.MaxValue - 1, "overflow prefix mismatch");

            string orphanPath = Path.Combine(dir, "orphan-invalid.enfcap");
            MakeOrphan(typedPath, orphanPath);
            Require(RefusesInvalid(delegate { CaptureFile.Load(orphanPath); })
                && RefusesInvalid(delegate { CaptureFile.ReadHeader(orphanPath); })
                && RefusesInvalid(delegate { CaptureFile.LoadUnified(orphanPath); }),
                "orphan metadata was accepted");
            Console.WriteLine("C# gap probe: 7 fixtures written and checked in " + dir);
            Console.WriteLine("Payload checksums do not authenticate headers or prove lossless capture.");
            return 0;
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine("CaptureGapProbe: " + ex.Message);
            return 1;
        }
    }
}
