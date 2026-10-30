using System;
using System.IO;
using System.Reflection;
using System.Threading;
using Enf.OcsFFT.Core.Capture;
using Enf.OcsFFT.Core.Power;

internal static class PowerLoadCoreCases
{
    private static int passed, failed;
    private static void Check(bool value, string label)
    {
        if (value) passed++; else { failed++; Console.WriteLine("  [FAIL] LOAD-A1 " + label); }
    }
    private static bool Throws<T>(Action action) where T : Exception
    {
        try { action(); return false; }
        catch (T) { return true; }
    }
    private sealed class CancelStream : MemoryStream
    {
        private readonly CancellationTokenSource cancel;
        public bool Closed;
        public int Reads;
        public CancelStream(byte[] data, CancellationTokenSource source) : base(data, false) { cancel = source; }
        public override int Read(byte[] buffer, int offset, int count)
        {
            int got = base.Read(buffer, offset, count);
            Reads++;
            if (Reads == 3) cancel.Cancel();
            return got;
        }
        protected override void Dispose(bool disposing) { Closed = true; base.Dispose(disposing); }
    }
    public static int Run(string scratch, out int failures)
    {
        passed = failed = 0;
        const int n = 32768;
        var samples = new double[n];
        for (int i = 0; i < n; i++) samples[i] = (i % 19 - 9) * 0.25;
        samples[0] = -0.0;
        CaptureData input = PowerGuardChecks.Capture(samples, 20480);
        input.SourceParams["note"] = "synthetic load parity";
        string path = Path.Combine(scratch, "load-clean.enfcap");
        CaptureFile.Save(path, input);
        CaptureData old = CaptureFile.Load(path);
        CaptureData bounded = CaptureFile.LoadBounded(path, CaptureFile.MaxSamples, CancellationToken.None);
        bool same = old.Samples.Length == n && bounded.Samples.Length == n;
        for (int i = 0; i < n && same; i++)
            same = BitConverter.DoubleToInt64Bits(old.Samples[i]) == BitConverter.DoubleToInt64Bits(bounded.Samples[i]);
        Check(same, "bounded loader preserves every sample bit on this corpus");
        Check(old.SampleRateHz == bounded.SampleRateHz && old.SourceType == bounded.SourceType
            && (string)old.SourceParams["note"] == (string)bounded.SourceParams["note"], "metadata matches legacy full loader");
        Check(!bounded.Recovered && bounded.GapsTotalMissing == 0, "valid full load is not recovery or reported loss");
        using (var cancel = new CancellationTokenSource())
        {
            cancel.Cancel();
            Check(Throws<OperationCanceledException>(delegate
            {
                CaptureFile.LoadBounded(Path.Combine(scratch, "does-not-exist.enfcap"), CaptureFile.MaxSamples, cancel.Token);
            }), "pre-cancel wins before opening the file");
        }
        Check(Throws<ArgumentOutOfRangeException>(delegate { CaptureFile.LoadBounded(path, -1, CancellationToken.None); }),
            "negative bound rejected");
        Check(Throws<ArgumentOutOfRangeException>(delegate { CaptureFile.LoadBounded(path, CaptureFile.MaxSamples + 1, CancellationToken.None); }),
            "bound above format maximum rejected");
        Check(Throws<InvalidDataException>(delegate { CaptureFile.LoadBounded(path, n - 1, CancellationToken.None); }),
            "too-small explicit sample bound rejected");
        string corrupt = Path.Combine(scratch, "load-corrupt.enfcap");
        byte[] damaged = File.ReadAllBytes(path); damaged[damaged.Length - 1] ^= 0x10; File.WriteAllBytes(corrupt, damaged);
        Check(Throws<InvalidDataException>(delegate { CaptureFile.LoadBounded(corrupt, CaptureFile.MaxSamples, CancellationToken.None); }),
            "payload corruption is not accepted as a full load");
        string interrupted = Path.Combine(scratch, "load-prefix.enfcap");
        CaptureData prefix = PowerGuardChecks.Capture(new double[] { 1, 2, 3, 4 }, 100);
        prefix.Interrupted = true; CaptureFile.Save(interrupted, prefix);
        CaptureData readPrefix = CaptureFile.LoadBounded(interrupted, CaptureFile.MaxSamples, CancellationToken.None);
        PowerCaptureGuard.ValidateCapture(readPrefix);
        Check(readPrefix.Interrupted && readPrefix.Samples.Length == 4, "valid interrupted prefix stays marked and conditionally eligible");
        string gapped = Path.Combine(scratch, "load-gapped.enfcap");
        CaptureData source = PowerGuardChecks.Capture(new double[] { 1, 2, 3, 4 }, 100);
        source.Gaps = new[] { new CaptureGap(2, 1) }; source.GapsTotalMissing = 1; CaptureFile.Save(gapped, source);
        CaptureData readGap = CaptureFile.LoadBounded(gapped, CaptureFile.MaxSamples, CancellationToken.None);
        Check(Throws<ArgumentException>(delegate { PowerCaptureGuard.ValidateCapture(readGap); }), "a reported gap remains refused for power");

        // Exercise the actual Core's internal stream seam through reflection.
        // Cancellation is raised by a read, not by a timer or an OS guarantee.
        MethodInfo snapshot = typeof(CaptureFile).GetMethod("LoadBoundedSnapshot", BindingFlags.Static | BindingFlags.NonPublic);
        using (var cancel = new CancellationTokenSource())
        {
            CancelStream stream = null;
            Func<Stream> open = delegate { stream = new CancelStream(File.ReadAllBytes(path), cancel); return stream; };
            bool canceled = false;
            try { snapshot.Invoke(null, new object[] { open, CaptureFile.MaxSamples, CaptureFile.ReadHeader(path), cancel.Token }); }
            catch (TargetInvocationException ex) { canceled = ex.InnerException is OperationCanceledException; }
            Check(canceled && cancel.IsCancellationRequested && stream != null && stream.Reads == 3,
                "cooperative cancellation is observed after a synthetic payload read");
            Check(stream != null && stream.Closed, "the stream is disposed after canceled full load");
        }
        failures = failed; return passed;
    }
}
