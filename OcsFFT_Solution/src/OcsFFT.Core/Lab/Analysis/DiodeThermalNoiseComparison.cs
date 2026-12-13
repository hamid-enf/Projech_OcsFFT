using System;
using System.Collections.Generic;
using System.Threading;
using Enf.OcsFFT.Core.Lab.Domain;
namespace Enf.OcsFFT.Core.Lab.Solver
{
    public sealed class ThermalNoiseSourceChange
    {
        public ComponentInstanceId Primitive { get; internal set; }
        public string Mechanism { get; internal set; }
        public double AmbientVariance { get; internal set; }
        public double HeatedVariance { get; internal set; }
        public double VarianceChange { get; internal set; }
        public double? HeatedToAmbientRatio { get; internal set; }
    }
    public sealed class ThermalNoiseFrequencyChange
    {
        public double FrequencyHz { get; internal set; }
        public double AmbientDensity { get; internal set; }
        public double HeatedDensity { get; internal set; }
        public double DensityChange { get; internal set; }
        public double? HeatedToAmbientRatio { get; internal set; }
    }
    public sealed partial class DiodeThermalNoiseReport
    {
        public DiodeThermalEquilibriumReport Thermal { get; internal set; }
        public DiffusionNoiseReport AmbientSpectrum { get; internal set; }
        public DiffusionNoiseReport HeatedSpectrum { get; internal set; }
        public NoiseBandAudit AmbientBands { get; internal set; }
        public NoiseBandAudit HeatedBands { get; internal set; }
        public IReadOnlyList<ThermalNoiseSourceChange> Sources { get; internal set; }
        public IReadOnlyList<ThermalNoiseFrequencyChange> Frequencies { get; internal set; }
        public double VarianceChange { get; internal set; }
        public double RmsChangeVolts { get; internal set; }
        public double? HeatedToAmbientVarianceRatio { get; internal set; }
        public double SourceChangeClosureResidual { get; internal set; }
        public double FrequencyChangeClosureResidual { get; internal set; }
        public double PlannedDenseWork { get; internal set; }
    }
    public static class DiodeThermalNoiseComparison
    {
        private static double Finite(double value)
        {
            if (!double.IsFinite(value))
                throw new ArgumentException("Thermal noise comparison exceeds finite numeric support.");
            return value;
        }
        private static double? Ratio(double numerator, double denominator)
        {
            if (denominator == 0)
                return null;
            double value = numerator / denominator;
            return double.IsFinite(value) ? value : (double?)null;
        }
        private static string Key(NoiseSourceSpectrum source)
        {
            return source.Primitive.Value.Length + ":" + source.Primitive.Value + ":" + source.Mechanism;
        }
        private static DiodeElement AtTemperature(DiodeElement diode, double kelvin)
        {
            var model = diode.Model;
            return new DiodeElement(diode.Owner, diode.Anode, diode.Cathode,
                new DiodeModel(model.SaturationCurrent, model.Emission, model.SeriesResistance, kelvin, model.ReferenceTemperatureKelvin,model.Extension));
        }
        private static bool Close(double a, double b)
        {
            double scale = Math.Max(Math.Abs(a), Math.Abs(b));
            return scale == 0 || Math.Abs(a / scale - b / scale) <= 1e-8;
        }
        private static void VerifyFrozenBias(DiodeThermalEquilibriumReport thermal, DiffusionNoiseReport spectrum)
        {
            if (!thermal.EquilibriumResidualMet || thermal.FinalRows.Count != spectrum.Diodes.Count)
                throw new ArgumentException("Noise handoff requires a residual-accepted complete thermal solution.");
            var rows = new Dictionary<ComponentInstanceId, DiodeThermalIteration>();
            foreach (var row in thermal.FinalRows)
                rows.Add(row.Component, row);
            foreach (var diode in spectrum.Diodes)
            {
                DiodeThermalIteration row;
                if (!rows.TryGetValue(diode.Component, out row) || row.SolvedKelvin != diode.JunctionKelvin ||
                    !Close(row.TerminalVoltage, diode.TerminalVoltage) || !Close(row.TerminalCurrent, diode.CurrentAmperes) ||
                    !Close(row.TerminalConductance, diode.TerminalConductance))
                    throw new ArgumentException("Frozen-temperature noise solve did not reproduce the accepted common thermal electrical bias.");
            }
        }
        private static IReadOnlyList<ThermalNoiseSourceChange> CompareSources(DiffusionNoiseReport ambient,
            DiffusionNoiseReport heated, out double closure)
        {
            var baseline = new Dictionary<string, NoiseSourceSpectrum>(StringComparer.Ordinal);
            foreach (var source in ambient.SourceSpectra)
                baseline.Add(Key(source), source);
            if (baseline.Count != heated.SourceSpectra.Count)
                throw new ArgumentException("Thermal comparison source count changed; attribution refused.");
            var changes = new List<ThermalNoiseSourceChange>();
            double sum = 0;
            double absoluteBudget = 0;
            foreach (var source in heated.SourceSpectra)
            {
                NoiseSourceSpectrum old;
                if (!baseline.TryGetValue(Key(source), out old))
                    throw new ArgumentException("Thermal comparison source identity/mechanism changed.");
                double change = Finite(source.IntegratedVariance - old.IntegratedVariance);
                sum = Finite(sum + change);
                absoluteBudget = Finite(absoluteBudget + source.IntegratedVariance + old.IntegratedVariance);
                changes.Add(new ThermalNoiseSourceChange
                {
                    Primitive = source.Primitive, Mechanism = source.Mechanism,
                    AmbientVariance = old.IntegratedVariance, HeatedVariance = source.IntegratedVariance,
                    VarianceChange = change, HeatedToAmbientRatio = Ratio(source.IntegratedVariance, old.IntegratedVariance)
                });
            }
            closure = Finite(Math.Abs(sum - (heated.Variance - ambient.Variance)));
            if (absoluteBudget == 0 ? closure != 0 : closure / absoluteBudget > 1e-9)
                throw new ArgumentException("Signed source variance changes fail total change closure.");
            return changes.AsReadOnly();
        }
        private static double CheckSignedSpectralIntegral(IReadOnlyList<ThermalNoiseFrequencyChange> frequencies,
            double expectedChange, double ambientVariance, double heatedVariance, CancellationToken cancellation)
        {
            double integrated = 0;
            for (int i = 1; i < frequencies.Count; i++)
            {
                cancellation.ThrowIfCancellationRequested();
                var left = frequencies[i - 1];
                var right = frequencies[i];
                double halfWidth = (right.FrequencyHz - left.FrequencyHz) / 2;
                double area = Finite(halfWidth * left.DensityChange + halfWidth * right.DensityChange);
                integrated = Finite(integrated + area);
            }
            double residual = Finite(Math.Abs(integrated - expectedChange));
            // Normalize against original powers, not their potentially cancelled signed difference.
            double scale = Finite(ambientVariance + heatedVariance);
            if (scale == 0 ? residual != 0 : residual / scale > 1e-9)
                throw new ArgumentException("Signed spectral change integral does not close to compared band variance change.");
            return residual;
        }
        public static DiodeThermalNoiseReport Run(CircuitGraph graph, IList<LabElement> primitives,
            ValueMap values, IList<DiodeElement> diodes, IReadOnlyList<DiodeThermalSpecification> specifications,
            DiodeThermalSettings settings, double ambientCelsius, double start, double stop, int points,
            int auditBands, NetId measured, NetId reference, double receiverPole = 0,
            CancellationToken cancellation = default(CancellationToken))
        {
            if (graph == null || primitives == null || values == null || settings == null || diodes == null || diodes.Count == 0 || diodes.Count > 64)
                throw new ArgumentException("Thermal noise comparison requires a circuit, settings and 1..64 explicit diodes.");
            if (specifications == null || specifications.Count != diodes.Count)
                throw new ArgumentException("Every compared diode needs an explicit thermal specification before any solve.");
            if (!double.IsFinite(ambientCelsius) || ambientCelsius <= -273.15)
                throw new ArgumentException("Thermal/noise ambient must be finite and above absolute zero.");
            if (points < 3 || points > 4097 || points % 2 == 0 || auditBands < 1 || auditBands > 128 ||
                !double.IsFinite(start) || !double.IsFinite(stop) || start <= 0 || stop <= start ||
                !double.IsFinite(receiverPole) || receiverPole < 0)
                throw new ArgumentException("Use a finite positive band, odd 3..4097 points, 1..128 bands and nonnegative receiver pole.");
            if (measured.IsEmpty || reference.IsEmpty || measured == reference ||
                graph.Net(measured) == null || graph.Net(reference) == null)
                throw new ArgumentException("Thermal noise comparison needs distinct declared measured/reference nets before bias solving.");
            foreach (var diode in diodes)
                if (diode == null || diode.Model.Emission.Typ != 1)
                    throw new ArgumentException("Combined thermal/diffusion-noise comparison requires n exactly 1 before any thermal iteration.");
            cancellation.ThrowIfCancellationRequested();
            var physical = PassiveNetwork.Compile(graph, new List<LabElement>(primitives), values, ambientCelsius);
            if (physical.ThermalBindings.Count > 0)
                throw new ArgumentException("Coupled resistor thermal feedback is unsupported in diode-only thermal noise comparison.");
            int branches = 0;
            int resistors = 0;
            foreach (var element in physical.Elements)
            {
                if (element.Kind == ElementKind.VoltageSource || element.Kind == ElementKind.Inductor)
                    branches++;
                if (element.Kind == ElementKind.Resistor || element.Kind == ElementKind.VoltageSource && element.SeriesResistance != null)
                    resistors++;
            }
            double order = Math.Max(1, physical.Graph.Nets.Count + branches);
            double work = (100.0 * settings.MaximumIterations + 200 + 2.0 * points * (1 + resistors + diodes.Count)) * order * order * order;
            if (!double.IsFinite(work) || work > 2e8)
                throw new ArgumentException("Whole thermal-plus-two-spectra work schedule exceeds shared dense/bias budget.");
            long sources = resistors + 2L * diodes.Count;
            if (sources > 4096 || sources * points > 1000000 || sources * points * auditBands > 16000000)
                throw new ArgumentException("Thermal comparison exceeds retained dual-spectrum or band/source audit budgets.");
            var thermal = DiodeThermalEquilibrium.Solve(graph, primitives, values, diodes, specifications,
                ambientCelsius, settings, cancellation);
            if (!thermal.EquilibriumResidualMet)
                throw new ArgumentException("Thermal residual did not meet tolerance; no heated noise spectrum published. Run thermal-only diagnostics to inspect iteration history.");
            var cold = new List<DiodeElement>();
            var hot = new List<DiodeElement>();
            var temperatures = new Dictionary<ComponentInstanceId, double>();
            foreach (var row in thermal.FinalRows)
                temperatures.Add(row.Component, row.SolvedKelvin);
            foreach (var diode in diodes)
            {
                cold.Add(AtTemperature(diode, ambientCelsius + 273.15));
                hot.Add(AtTemperature(diode, temperatures[diode.Owner]));
            }
            cancellation.ThrowIfCancellationRequested();
            var ambient = DiffusionNoiseSpectrum.Integrate(graph, primitives, values, cold, start, stop,
                points, ambientCelsius, measured, reference, receiverPole, cancellation);
            cancellation.ThrowIfCancellationRequested();
            var heated = DiffusionNoiseSpectrum.Integrate(graph, primitives, values, hot, start, stop,
                points, ambientCelsius, measured, reference, receiverPole, cancellation);
            VerifyFrozenBias(thermal, heated);
            var ambientBands = NoiseBandAudit.Logarithmic(ambient, auditBands, cancellation);
            var heatedBands = NoiseBandAudit.Logarithmic(heated, auditBands, cancellation);
            double closure;
            var changes = CompareSources(ambient, heated, out closure);
            var frequencyChanges = new List<ThermalNoiseFrequencyChange>();
            for (int i = 0; i < points; i++)
            {
                cancellation.ThrowIfCancellationRequested();
                var a = ambient.Points[i];
                var b = heated.Points[i];
                if (a.FrequencyHz != b.FrequencyHz)
                    throw new ArgumentException("Thermal comparison requires exactly matching sample frequencies.");
                frequencyChanges.Add(new ThermalNoiseFrequencyChange
                {
                    FrequencyHz = a.FrequencyHz, AmbientDensity = a.OutputPowerDensity, HeatedDensity = b.OutputPowerDensity,
                    DensityChange = Finite(b.OutputPowerDensity - a.OutputPowerDensity),
                    HeatedToAmbientRatio = Ratio(b.OutputPowerDensity, a.OutputPowerDensity)
                });
            }
            cancellation.ThrowIfCancellationRequested();
            double frequencyClosure = CheckSignedSpectralIntegral(frequencyChanges, heated.Variance - ambient.Variance,
                ambient.Variance, heated.Variance, cancellation);
            return new DiodeThermalNoiseReport
            {
                Thermal = thermal, AmbientSpectrum = ambient, HeatedSpectrum = heated,
                AmbientBands = ambientBands, HeatedBands = heatedBands, Sources = changes, Frequencies = frequencyChanges.AsReadOnly(),
                VarianceChange = Finite(heated.Variance - ambient.Variance), RmsChangeVolts = Finite(heated.RmsVolts - ambient.RmsVolts),
                HeatedToAmbientVarianceRatio = Ratio(heated.Variance, ambient.Variance),
                SourceChangeClosureResidual = closure, FrequencyChangeClosureResidual = frequencyClosure, PlannedDenseWork = work
            };
        }
    }
}
