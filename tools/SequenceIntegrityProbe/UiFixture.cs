// The handler is extracted unchanged; these controls/source are fakes, not WPF.
using System;
using Enf.OcsFFT.Core.Signals;
namespace Enf.OcsFFT.App.Views
{
    public sealed class FakeSampleSource : ISampleSource
    {
        public int Mode;
        public double SampleRateHz { get { return 10000; } }
        public long SamplesEmitted { get; private set; }
        public double[] Generate(int n)
        {
            if (Mode == 3) { SamplesEmitted += 1; throw new InvalidOperationException("synthetic partial failure"); }
            if (Mode == 4) return null;
            if (Mode == 5) return new double[n + 1];
            int count = Mode == 1 ? 1 : Mode == 2 ? 0 : n;
            var result = new double[count];
            for (int i = 0; i < count; ++i) result[i] = i + 1;
            SamplesEmitted += count;
            return result;
        }
        public void Reset() { SamplesEmitted = 0; }
    }
    public partial class SignalLabWindow
    {
        private ISampleSource _playSource;
        public bool Stopped;
        public string Status;
        public void SetSource(ISampleSource source) { _playSource = source; }
        public bool Generate(int count, out double[] block) { return TryGenerateSingleChunk(count, out block); }
        private void StopPlay() { Stopped = true; _playSource = null; }
        private void UpdateStatus(string status) { Status = status; }
    }
    public static class SequenceUiTest
    {
        private static int passed, failed;
        private static void Check(string name, Func<bool> fn)
        {
            try { if (fn()) { ++passed; Console.WriteLine("[PASS] " + name); return; } }
            catch (Exception e) { Console.WriteLine("  unexpected " + e.GetType().Name); }
            ++failed; Console.WriteLine("[FAIL] " + name);
        }
        private static bool Normal(int mode, int count, int length)
        {
            var window = new SignalLabWindow(); var source = new FakeSampleSource { Mode = mode };
            window.SetSource(source); double[] block; bool ok = window.Generate(count, out block);
            return ok && block != null && block.Length == length && !window.Stopped && window.Status == null;
        }
        private static bool Failure(int mode, string message)
        {
            var window = new SignalLabWindow(); var source = new FakeSampleSource { Mode = mode };
            window.SetSource(source); double[] block; bool ok = window.Generate(3, out block);
            return !ok && block == null && window.Stopped && window.Status != null && window.Status.Contains(message)
                && window.Status.Contains("failed call was not returned") && window.Status.Contains("tail is unknown");
        }
        public static int Main()
        {
            Check("valid block is forwarded", () => Normal(0,3,3));
            Check("short block keeps existing semantics", () => Normal(1,3,1));
            Check("empty block reaches existing exhaustion path", () => Normal(2,3,0));
            Check("partial exception stops without returning output", () => Failure(3,"synthetic partial failure"));
            Check("null block stops without returning output", () => Failure(4,"null or oversized"));
            Check("oversized block stops without returning output", () => Failure(5,"null or oversized"));
            Console.WriteLine("SEQUENCE UI: " + passed + " passed / " + failed + " failed (fake controls; no WPF/DAC)");
            return failed == 0 ? 0 : 1;
        }
    }
}
