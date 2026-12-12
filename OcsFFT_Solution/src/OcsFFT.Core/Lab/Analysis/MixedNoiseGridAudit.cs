using System;
using System.Collections.Generic;
using System.Threading;
namespace Enf.OcsFFT.Core.Lab.Solver
{
    public sealed class MixedNoiseGridInterval
    {
        public double StartHz { get; internal set; }
        public double MiddleHz { get; internal set; }
        public double StopHz { get; internal set; }
        public double FineVariance { get; internal set; }
        public double CoarseVariance { get; internal set; }
        public double SignedQuadratureDifference { get; internal set; }
        public double ChordDeviationDensity { get; internal set; }
        public double? RelativeChordDeviation { get; internal set; }
        public double? LeftLogSlope { get; internal set; }
        public double? RightLogSlope { get; internal set; }
    }
    public sealed class MixedNoiseGridAudit
    {
        public IReadOnlyList<MixedNoiseGridInterval> Intervals { get; internal set; }
        public double SumAbsoluteIntervalDifferences { get; internal set; }
        public double AbsoluteGlobalDifference { get; internal set; }
        public double MaximumChordDeviationDensity { get; internal set; }
        public double? MaximumRelativeChordDeviation { get; internal set; }
        public int UndefinedSlopeCount { get; internal set; }
    }
    public sealed partial class MixedNoiseMapReport
    {
        private static double? Slope(double f0, double p0, double f1, double p1)
        {
            if (p0 <= 0 || p1 <= 0)
                return null;
            return MixedNoiseArithmetic.Finite((Math.Log(p1) - Math.Log(p0)) / (Math.Log(f1) - Math.Log(f0)));
        }
        public MixedNoiseGridAudit AuditGrid(int scenarioIndex, CancellationToken cancellation = default(CancellationToken))
        {
            if (scenarioIndex < 0 || scenarioIndex >= Scenarios.Count)
                throw new ArgumentOutOfRangeException(nameof(scenarioIndex));
            var spectrum = Scenarios[scenarioIndex].Heated;
            var intervals = new List<MixedNoiseGridInterval>();
            double signedSum = 0;
            double absoluteSum = 0;
            double maximumChord = 0;
            double? relativeMaximum = null;
            int undefined = 0;
            for (int i = 2; i < spectrum.Points.Count; i += 2)
            {
                cancellation.ThrowIfCancellationRequested();
                var a = spectrum.Points[i - 2];
                var m = spectrum.Points[i - 1];
                var b = spectrum.Points[i];
                double width = b.FrequencyHz - a.FrequencyHz;
                double t = (m.FrequencyHz - a.FrequencyHz) / width;
                double chord = (1 - t) * a.OutputPowerDensity + t * b.OutputPowerDensity;
                double deviation = MixedNoiseArithmetic.Finite(m.OutputPowerDensity - chord);
                double scale = Math.Max(Math.Abs(chord), m.OutputPowerDensity);
                double? relative = scale == 0 ? (double?)null : Math.Abs(deviation) / scale;
                double fine = (m.FrequencyHz - a.FrequencyHz) / 2 * a.OutputPowerDensity +
                    (m.FrequencyHz - a.FrequencyHz) / 2 * m.OutputPowerDensity +
                    (b.FrequencyHz - m.FrequencyHz) / 2 * m.OutputPowerDensity +
                    (b.FrequencyHz - m.FrequencyHz) / 2 * b.OutputPowerDensity;
                double coarse = width / 2 * a.OutputPowerDensity + width / 2 * b.OutputPowerDensity;
                var interval = new MixedNoiseGridInterval
                {
                    StartHz = a.FrequencyHz,
                    MiddleHz = m.FrequencyHz,
                    StopHz = b.FrequencyHz,
                    FineVariance = MixedNoiseTransferPlan.Nonnegative(fine, "local fine variance"),
                    CoarseVariance = MixedNoiseTransferPlan.Nonnegative(coarse, "local coarse variance"),
                    SignedQuadratureDifference = MixedNoiseArithmetic.Finite(fine - coarse),
                    ChordDeviationDensity = deviation,
                    RelativeChordDeviation = relative,
                    LeftLogSlope = Slope(a.FrequencyHz, a.OutputPowerDensity, m.FrequencyHz, m.OutputPowerDensity),
                    RightLogSlope = Slope(m.FrequencyHz, m.OutputPowerDensity, b.FrequencyHz, b.OutputPowerDensity)
                };
                if (!interval.LeftLogSlope.HasValue)
                    undefined++;
                if (!interval.RightLogSlope.HasValue)
                    undefined++;
                signedSum = MixedNoiseArithmetic.Finite(signedSum + interval.SignedQuadratureDifference);
                absoluteSum = MixedNoiseTransferPlan.Nonnegative(absoluteSum + Math.Abs(interval.SignedQuadratureDifference), "absolute interval differences");
                maximumChord = Math.Max(maximumChord, Math.Abs(deviation));
                if (relative.HasValue)
                    relativeMaximum = !relativeMaximum.HasValue ? relative : Math.Max(relativeMaximum.Value, relative.Value);
                intervals.Add(interval);
            }
            MixedNoiseArithmetic.Closure(Math.Abs(signedSum), spectrum.QuadratureDifference,
                spectrum.Variance + absoluteSum + spectrum.QuadratureDifference);
            return new MixedNoiseGridAudit
            {
                Intervals = intervals.AsReadOnly(),
                SumAbsoluteIntervalDifferences = absoluteSum,
                AbsoluteGlobalDifference = Math.Abs(signedSum),
                MaximumChordDeviationDensity = maximumChord,
                MaximumRelativeChordDeviation = relativeMaximum,
                UndefinedSlopeCount = undefined
            };
        }
        private static void Factor(double coldOutput, double hotOutput, double coldInput, double hotInput)
        {
            if (coldInput == 0 && coldOutput != 0 || hotInput == 0 && hotOutput != 0)
                throw new InvalidOperationException("Zero mixed-noise input density has nonzero retained output.");
            double inputScale = Math.Max(coldInput, hotInput);
            double outputScale = Math.Max(coldOutput, hotOutput);
            if (inputScale == 0 || outputScale == 0)
                return;
            double left = coldOutput / outputScale * (hotInput / inputScale);
            double right = hotOutput / outputScale * (coldInput / inputScale);
            if (Math.Abs(left - right) > 1e-9)
                throw new InvalidOperationException("Crossed mixed-noise spectra do not share the same source-law-independent transfer.");
        }
        private static void ValidateFactorization(MixedNoiseScenario scenario, CancellationToken token)
        {
            for (int source = 0; source < scenario.Emitters.Count; source++)
            {
                var emitter = scenario.Emitters[source];
                if (emitter.AmbientResistanceOhms.HasValue)
                {
                    bool voltage = emitter.InputUnit == "V^2/Hz";
                    double coldR = emitter.AmbientResistanceOhms.Value;
                    double hotR = emitter.HeatedResistanceOhms.Value;
                    if (coldR <= 0 || hotR <= 0)
                        throw new InvalidOperationException("Johnson emitter retained nonpositive R.");
                    double a = voltage ? 4 * DiodeModel.Boltzmann * emitter.AmbientKelvin * coldR :
                        4 * DiodeModel.Boltzmann * emitter.AmbientKelvin / coldR;
                    double b = voltage ? 4 * DiodeModel.Boltzmann * emitter.HeatedKelvin * hotR :
                        4 * DiodeModel.Boltzmann * emitter.HeatedKelvin / hotR;
                    Same(emitter.AmbientInputDensity, a, "Johnson cold constitutive density");
                    Same(emitter.HeatedInputDensity, b, "Johnson hot constitutive density");
                }
                for (int f = 0; f < scenario.Frequencies.Count; f++)
                {
                    token.ThrowIfCancellationRequested();
                    Factor(scenario.Ambient.SourceSpectra[source].OutputDensities[f], scenario.SourceChanged.SourceSpectra[source].OutputDensities[f],
                        emitter.AmbientInputDensity, emitter.HeatedInputDensity);
                    Factor(scenario.TransferChanged.SourceSpectra[source].OutputDensities[f], scenario.Heated.SourceSpectra[source].OutputDensities[f],
                        emitter.AmbientInputDensity, emitter.HeatedInputDensity);
                }
            }
        }
    }
}
