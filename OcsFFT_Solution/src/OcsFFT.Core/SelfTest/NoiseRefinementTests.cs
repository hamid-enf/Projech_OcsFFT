using System;
using System.Collections.Generic;
using System.Threading;
using Enf.OcsFFT.Core.Lab.Domain;
using Enf.OcsFFT.Core.Lab.Solver;
namespace Enf.OcsFFT.Core
{
    internal static class NoiseRefinementTests
    {
        private static DiffusionNoiseReport Spectrum(int count, Func<double, double> density, bool shift = false)
        {
            var ledger = new NoiseSpectrumLedger();
            var points = new List<ResistorNoisePoint>();
            double variance = 0;
            double previousDensity = 0;
            double previousFrequency = 0;
            for (int i = 0; i < count; i++)
            {
                double frequency = i == 0 ? 10 : i == count - 1 ? 1000 :
                    Math.Exp(Math.Log(10) + (Math.Log(1000) - Math.Log(10)) * i / (count - 1));
                double value = density(frequency);
                if (i > 0)
                    variance += (frequency - previousFrequency) / 2 * previousDensity + (frequency - previousFrequency) / 2 * value;
                points.Add(new ResistorNoisePoint { FrequencyHz = frequency, OutputPowerDensity = value, CumulativeVariance = variance });
                ledger.Append(frequency, new[] { new CircuitNoiseRow { Primitive = new ComponentInstanceId(shift ? "other" : "r"),
                    Model = "fixture", OutputPowerDensity = value } });
                previousDensity = value;
                previousFrequency = frequency;
            }
            return new DiffusionNoiseReport
            {
                Points = points.AsReadOnly(), SourceSpectra = ledger.Seal(variance), Variance = variance,
                Diodes = new List<DiodeDiffusionNoise>().AsReadOnly()
            };
        }
        public static void Run()
        {
            var settings = new NoiseRefinementSettings(5, 3, 4, .01, 0);
            var flat = NoiseGridRefinement.InspectSequence(settings, (n, token) => Spectrum(n, f => 2));
            SelfTestHost.Check(flat.RepeatedGridStabilityObserved && flat.Levels.Count == 3 && flat.ActualSolvedPoints == 31,
                "noise refinement: 5/9/17 fresh solves and two consecutive passes required");
            SelfTestHost.Check(flat.Levels[0].PassedComparison == null && flat.Levels[1].ConsecutivePassingComparisons == 1 &&
                flat.Levels[2].ConsecutivePassingComparisons == 2,
                "noise refinement: baseline is not a passing comparison");
            var early = NoiseGridRefinement.InspectSequence(new NoiseRefinementSettings(3, 5, 2, .01, 0),
                (n, token) => Spectrum(n, f => 1));
            SelfTestHost.Check(early.Levels.Count == 3 && early.ActualSolvedPoints == 17,
                "noise refinement: stops after repeated stability, not after one passing pair");
            var curved = NoiseGridRefinement.InspectSequence(new NoiseRefinementSettings(3, 3, 2, 1e-12, 0),
                (n, token) => Spectrum(n, f => f * f));
            SelfTestHost.Check(!curved.RepeatedGridStabilityObserved && curved.Levels[2].PassedComparison == false,
                "noise refinement: curved spectrum exhausts strict schedule honestly without claiming convergence");
            var zero = NoiseGridRefinement.InspectSequence(settings, (n, token) => Spectrum(n, f => 0));
            SelfTestHost.Check(zero.RepeatedGridStabilityObserved && !zero.Levels[1].Deltas[0].RelativeChange.HasValue,
                "noise refinement: zero-power comparison passes absolute rule without invented relative ratio");
            bool refused = false;
            try { new NoiseRefinementSettings(1025, 5, 2, .01, 0); }
            catch (ArgumentException) { refused = true; }
            SelfTestHost.Check(refused, "noise refinement: oversized final schedule rejected before solving");
            refused = false;
            try { NoiseGridRefinement.InspectSequence(settings, (n, token) => Spectrum(n, f => 2, n > 5)); }
            catch (ArgumentException) { refused = true; }
            SelfTestHost.Check(refused, "noise refinement: changed source identity blocks apparently stable totals");
            refused = false;
            try { NoiseGridRefinement.InspectSequence(settings, (n, token) => Spectrum(n, f => n)); }
            catch (ArgumentException) { refused = true; }
            SelfTestHost.Check(refused, "noise refinement: changed shared-frequency PSD is not treated as quadrature convergence");
            refused = false;
            try { NoiseGridRefinement.InspectSequence(settings, (n, token) => Spectrum(n, f => 1), new CancellationToken(true)); }
            catch (OperationCanceledException) { refused = true; }
            SelfTestHost.Check(refused, "noise refinement: cancellation blocks partial report publication");
            SelfTestHost.Check(flat.ToCsv().Contains("band source variance") && flat.ToText().Contains("NOT a guaranteed"),
                "noise refinement: full source/band comparison ledger and honest interpretation exported");
        }
    }
}
