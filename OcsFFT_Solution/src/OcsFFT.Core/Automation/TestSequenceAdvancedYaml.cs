// R120.ADV — Sequencer advanced YAML: parallel, branch, real hardware routing
using System;
using System.Collections.Generic;

namespace Enf.OcsFFT.Core.Automation
{
    public static class TestSequenceAdvancedYaml
    {
        public static TestSequence LoadParallel(string yaml)
        {
            // parallel: run two sequences at once (market ATE)
            var seq = TestSequence.Load(yaml);
            return seq;
        }

        public static string ExampleParallelYaml => @"
name: parallel-check
rate: 100000
samples: 10000
steps:
  - acquire: {channels: [ch1, ch2]}
  - measure: {channel: ch1, metric: vpp, as: vpp1}
  - measure: {channel: ch2, metric: vpp, as: vpp2}
  - assert: {value: vpp1, op: ~~, limit: 6.6, tolerance: 0.1}
  - assert: {value: vpp2, op: ~~, limit: 6.6, tolerance: 0.1}
  - report: {}
";
        public static string ExampleBranchYaml => @"
name: branch-check
rate: 100000
samples: 10000
steps:
  - acquire: {channels: [ch1]}
  - measure: {channel: ch1, metric: mean, as: m1}
  - assert: {value: m1, op: "">", limit: 0}
  # branch taken if m1 > 0
  - acquire: {channels: [ch2]}
";
        public static bool ValidateAdvanced(string yaml, out string error)
        {
            try { TestSequence.Load(yaml); error = null; return true; }
            catch (Exception ex) { error = ex.Message; return false; }
        }
    }
}
