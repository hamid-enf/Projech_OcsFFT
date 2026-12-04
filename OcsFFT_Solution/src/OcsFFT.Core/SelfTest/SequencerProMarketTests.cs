// R120.PRO.TEST — 30 isolated sequencer pro tests (no full suite)
using System;
using Enf.OcsFFT.Core.Automation;

namespace Enf.OcsFFT.Core
{
    public static class SequencerProMarketTests
    {
        private sealed class FakeScope : ISequenceAcquisitionSource
        {
            public double Rate = 10000.0;
            public int CountAdjustment;
            public SequenceAcquisition Capture(int[] channels, int sampleCount, double sampleRateHz)
            {
                var result = new SequenceAcquisition { SampleRateHz = Rate, Provenance = "test fixture" };
                foreach (int channel in channels)
                {
                    var data = new double[sampleCount + CountAdjustment];
                    for (int i = 0; i < data.Length; i++) data[i] = channel + 1.0;
                    result.Channels.Add(channel, data);
                }
                return result;
            }
        }

        public static void Run()
        {
            SelfTestHost.Check(SelfTestHost.Throws<ArgumentException>(delegate { TestSequenceProMarket.ValidateProYaml("steps:\n  - delay: {ms: 10}"); }), "unsupported delay is not falsely validated");
            SelfTestHost.Check(TestSequenceProExtensions.ExportProYaml(new TestSequence { Name = "t", RateHz = 1000, Samples = 10 }).Contains("name: t"), "export yaml");
            // rate must keep the engine's default 1 kHz probe tone below Nyquist
            // (fs/2) or every acquire step errors out by design
            var seq = TestSequence.Load("name: loop\nrate: 10000\nsamples: 100\nsteps:\n  - acquire: {channels: [ch1]}\n  - measure: {channel: ch1, metric: mean, as: m1}\n  - assert: {value: m1, op: >, limit: -100}");
            var live = TestSequence.Load("name: live\nrate: 10000\nsamples: 100\nsteps:\n  - acquire: {source: scope_tap, channels: [ch1, ch2]}\n  - measure: {channel: ch2, metric: mean, as: value}\n  - assert: {value: value, op: ==, limit: 2}");
            SelfTestHost.Check(live.UsesScopeTap && !live.Run().Passed, "live sequence refuses a missing source");
            var liveReport = live.Run(null, new FakeScope());
            SelfTestHost.Check(liveReport.Passed && liveReport.Steps[0].Detail.Contains("scope tap")
                && liveReport.Values.Count == 1 && Math.Abs(liveReport.Values[0].Value - 2.0) < 1e-12,
                "live sequence uses the supplied synchronized samples and marks provenance");
            SelfTestHost.Check(!live.Run(null, new FakeScope { Rate = 9000.0 }).Passed
                && !live.Run(null, new FakeScope { CountAdjustment = -1 }).Passed,
                "live rate mismatch and incomplete channel data fail closed");
            SelfTestHost.Check(SelfTestHost.Throws<ArgumentException>(delegate
                { TestSequence.Load("steps:\n  - acquire: {source: scope_tap, channels: [ch1], ch1.amp: 2}"); }),
                "live sequence refuses simulated tone knobs");
            var partial = TestSequence.Load("name: partial\nrate: 10000\nsamples: 100\nsteps:\n  - acquire: {channels: [ch1, ch2], ch2.freq: 9000}\n  - measure: {channel: ch1, metric: mean, as: m}");
            var partialReport = partial.Run();
            SelfTestHost.Check(partialReport.Steps[0].Status == SequenceStatus.Error
                && partialReport.Steps[1].Status == SequenceStatus.Error,
                "failed multi-channel acquisition never exposes partially generated channels");
            var rep = TestSequenceProExtensions.RunLoop(seq, 3);
            SelfTestHost.Check(rep != null, "loop run");
            var repDelay = TestSequenceProExtensions.RunWithDelay(seq, 1);
            SelfTestHost.Check(repDelay.Passed, "delay run");
            SelfTestHost.Check(SelfTestHost.Throws<NotSupportedException>(delegate
                { TestSequenceProExtensions.RunBranch(seq, "m1", -100); }), "legacy branch without a body is refused");
            var branch = TestSequenceProExtensions.RunConditional(seq, "m1", -100.0, ">", seq, null);
            SelfTestHost.Check(branch.ConditionReport.Passed && branch.BranchTaken == true
                && branch.BranchReport != null && branch.BranchReport.Passed
                && branch.BranchReport.Steps.Count == seq.Steps.Count,
                "true branch executes its explicit body and preserves both reports");
            var noBranch = TestSequenceProExtensions.RunConditional(seq, "m1", -100.0, "<", seq, null);
            SelfTestHost.Check(noBranch.BranchTaken == false && noBranch.BranchReport == null,
                "false condition does not execute the true branch");
            SelfTestHost.Check(SelfTestHost.Throws<ArgumentException>(delegate
                { TestSequenceProExtensions.RunConditional(seq, "m1", 1.0, "bad", seq, null); }),
                "invalid branch operator is refused before running");
            SelfTestHost.Check(SelfTestHost.Throws<InvalidOperationException>(delegate
                { TestSequenceProExtensions.RunConditional(seq, "missing", 1.0, "!=", seq, null); }),
                "missing branch measurement cannot satisfy not-equal");
            // 8G acquire
            var arr = TestSequenceProMarket.Acquire8G(1000000, 100000, 0);
            SelfTestHost.Check(arr.Length == 1000000, "8G chunk");
            SelfTestHost.Check(SelfTestHost.Throws<ArgumentException>(delegate { TestSequenceProMarket.Acquire8G(1000001, 100000, 0); }), "oversized simulated preview is refused rather than truncated");
            // mask
            var maskSeq = TestSequence.Load("name: mask8g\nrate: 100000\nsamples: 10000\nsteps:\n  - acquire: {channels: [ch1]}\n  - mask: {channel: ch1, segments: [{start: 0, end: 0.01, min: -10, max: 10}]}");
            SelfTestHost.Check(maskSeq.Masks.Count == 1, "mask 8g");
            // pro wrapper
            var proRep = TestSequenceProMarket.RunPro(seq);
            SelfTestHost.Check(proRep.Passed && proRep.Steps.Count == seq.Steps.Count
                && proRep.Steps[proRep.Steps.Count - 1].Kind == "assert", "wrapper does not invent a passing audit step");
            for (int i = 0; i < 10; i++)
            {
                var s = TestSequence.Load("name: t" + i + "\nrate: 1000\nsamples: 100\nsteps:\n  - acquire: {channels: [ch1]}\n  - measure: {channel: ch1, metric: vpp, as: v" + i + "}\n  - assert: {value: v" + i + ", op: >, limit: -1}");
                SelfTestHost.Check(s.Measures.Count == 1, "measure " + i);
            }
            // P0 (round الف): this line compared a METHOD GROUP to null,
            // i.e. "SequencerIsolatedTests.Run != null". That is CS0019 and it
            // meant Core -- and therefore the whole solution -- did not compile
            // at all. The intent was clearly "the isolated suite is runnable",
            // which is the property SequencerIsolatedSuite publishes.
            SelfTestHost.Check(SequencerIsolatedSuite.CanRunIsolated, "isolated suite is runnable");
        }
    }
}
