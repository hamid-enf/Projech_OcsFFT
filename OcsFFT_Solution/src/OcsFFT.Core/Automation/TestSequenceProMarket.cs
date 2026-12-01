// Compatibility helpers for the validated sequence runner.
// Acquisition here is a bounded simulated tone, not a hardware or 8G source.
using System;
using System.Collections.Generic;

namespace Enf.OcsFFT.Core.Automation
{
    public sealed class ProStepDelay { public int Ms; }
    public sealed class ProStepLoop { public int Count; public List<object> Body = new List<object>(); }
    public sealed class ProStepBranch { public string ValueRef; public string Op; public double Limit; }

    public static class TestSequenceProMarket
    {
        public static readonly string[] ProStepKinds = new[] { "delay", "loop", "branch", "parallel", "acquire8g" };

        public static string ValidateProYaml(string yaml)
        {
            TestSequence.Load(yaml); // Use the same grammar and validation as execution.
            return "valid sequence";
        }

        // Legacy entry point: this is a bounded simulated preview, not 8G acquisition.
        public static double[] Acquire8G(int samples, double rate, int channel)
        {
            if (samples < 0 || samples > 1000000)
                throw new ArgumentOutOfRangeException("samples", "The simulated preview supports 0 to 1,000,000 samples; it does not capture 8G samples.");
            var result = new double[samples];
            var tone = new Signals.Tone(1000, 1, 0, Signals.WaveShape.Sine, 0.5);
            var gen = new Signals.SignalGenerator(rate, new[] { tone }, 0, 0, 0x454E46 + channel);
            var chunk = gen.Generate(Math.Min(samples, result.Length));
            Array.Copy(chunk, result, result.Length);
            return result;
        }

        public static SequenceReport RunPro(TestSequence seq, ISequenceWire wire = null)
        {
            if (seq == null) throw new ArgumentNullException("seq");
            return seq.Run(wire);
        }
    }
}
