using System;
using System.Collections.Generic;
using System.Threading;
using Enf.OcsFFT.Core.Lab.Domain;
namespace Enf.OcsFFT.Core.Lab.Solver
{
    public sealed class NoiseRefinementSettings
    {
        public int InitialPoints { get; }
        public int MaximumLevels { get; }
        public int AuditBands { get; }
        public double RelativeTolerance { get; }
        public double AbsoluteVarianceTolerance { get; }
        public IReadOnlyList<int> PointSchedule { get; }
        public int TotalScheduledPoints { get; }
        public NoiseRefinementSettings(int initialPoints, int maximumLevels, int auditBands,
            double relativeTolerance, double absoluteVarianceTolerance)
        {
            if (initialPoints < 3 || initialPoints > 1025 || initialPoints % 2 == 0 || maximumLevels < 3 || maximumLevels > 5)
                throw new ArgumentException("Refinement requires odd 3..1025 initial points and 3..5 maximum levels.");
            if (auditBands < 1 || auditBands > 128 || !double.IsFinite(relativeTolerance) || relativeTolerance <= 0 ||
                relativeTolerance >= 1 || !double.IsFinite(absoluteVarianceTolerance) || absoluteVarianceTolerance < 0)
                throw new ArgumentException("Refinement needs 1..128 bands, relative tolerance in (0,1), and nonnegative absolute V^2 tolerance.");
            var schedule = new List<int>();
            int count = initialPoints;
            int total = 0;
            for (int level = 0; level < maximumLevels; level++)
            {
                if (count > 4097)
                    throw new ArgumentException("Requested nested grid exceeds 4097 points; reduce initial points or levels.");
                schedule.Add(count);
                total += count;
                count = 2 * count - 1;
            }
            if (total > 8191)
                throw new ArgumentException("Refinement schedule exceeds 8191 total planned samples.");
            InitialPoints = initialPoints;
            MaximumLevels = maximumLevels;
            AuditBands = auditBands;
            RelativeTolerance = relativeTolerance;
            AbsoluteVarianceTolerance = absoluteVarianceTolerance;
            PointSchedule = schedule.AsReadOnly();
            TotalScheduledPoints = total;
        }
    }
    public sealed class NoiseRefinementDelta
    {
        public string Quantity { get; internal set; }
        public ComponentInstanceId Primitive { get; internal set; }
        public string Mechanism { get; internal set; }
        public int? BandIndex { get; internal set; }
        public double CoarseVariance { get; internal set; }
        public double FineVariance { get; internal set; }
        public double AbsoluteChange { get; internal set; }
        public double? RelativeChange { get; internal set; }
        public double AllowedChange { get; internal set; }
        public bool Passed { get; internal set; }
    }
    public sealed class NoiseRefinementLevel
    {
        public int Index { get; internal set; }
        public int PointCount { get; internal set; }
        public double Variance { get; internal set; }
        public double RmsVolts => Math.Sqrt(Variance);
        public double EmbeddedQuadratureDifference { get; internal set; }
        public bool? PassedComparison { get; internal set; }
        public int ConsecutivePassingComparisons { get; internal set; }
        public IReadOnlyList<NoiseRefinementDelta> Deltas { get; internal set; }
        public double MaximumSharedGridRelativePsdChange { get; internal set; }
    }
    public sealed partial class NoiseRefinementReport
    {
        public NoiseRefinementSettings Settings { get; internal set; }
        public IReadOnlyList<NoiseRefinementLevel> Levels { get; internal set; }
        public DiffusionNoiseReport FinestSpectrum { get; internal set; }
        public NoiseBandAudit FinestBands { get; internal set; }
        public bool RepeatedGridStabilityObserved { get; internal set; }
        public int ActualSolvedPoints { get; internal set; }
        public double PlannedDenseWork { get; internal set; }
    }
    public static class NoiseGridRefinement
    {
        private static string Identity(NoiseSourceSpectrum source)
        {
            return source.Primitive.Value.Length + ":" + source.Primitive.Value + ":" + source.Mechanism;
        }
        private static Dictionary<string, NoiseSourceSpectrum> Sources(DiffusionNoiseReport report)
        {
            var result = new Dictionary<string, NoiseSourceSpectrum>(StringComparer.Ordinal);
            foreach (var source in report.SourceSpectra)
            {
                string identity = Identity(source);
                if (result.ContainsKey(identity))
                    throw new ArgumentException("Refinement spectrum has duplicate source attribution.");
                result.Add(identity, source);
            }
            return result;
        }
        private static NoiseRefinementDelta Delta(string quantity, double coarse, double fine,
            NoiseRefinementSettings settings, ComponentInstanceId primitive = default(ComponentInstanceId),
            string mechanism = "", int? band = null)
        {
            if (!double.IsFinite(coarse) || !double.IsFinite(fine) || coarse < 0 || fine < 0)
                throw new ArgumentException("Refinement comparisons require finite nonnegative variances.");
            double scale = Math.Max(coarse, fine);
            double absolute = Math.Abs(fine - coarse);
            double allowed = settings.AbsoluteVarianceTolerance + settings.RelativeTolerance * scale;
            if (!double.IsFinite(allowed))
                throw new ArgumentException("Refinement tolerance arithmetic exceeds finite support.");
            return new NoiseRefinementDelta
            {
                Quantity = quantity,
                Primitive = primitive,
                Mechanism = mechanism,
                BandIndex = band,
                CoarseVariance = coarse,
                FineVariance = fine,
                AbsoluteChange = absolute,
                RelativeChange = scale > 0 ? absolute / scale : (double?)null,
                AllowedChange = allowed,
                Passed = absolute <= allowed
            };
        }
        private static double CheckSharedGrid(DiffusionNoiseReport coarse, DiffusionNoiseReport fine,
            CancellationToken cancellation)
        {
            if (fine.Points.Count != 2 * coarse.Points.Count - 1 || coarse.Measured != fine.Measured ||
                coarse.Reference != fine.Reference || coarse.AmbientCelsius != fine.AmbientCelsius ||
                coarse.ReceiverPoleHz != fine.ReceiverPoleHz)
                throw new ArgumentException("Refinement reports do not describe the same nested-grid observation.");
            double maximum = 0;
            for (int i = 0; i < coarse.Points.Count; i++)
            {
                cancellation.ThrowIfCancellationRequested();
                var a = coarse.Points[i];
                var b = fine.Points[2 * i];
                double frequencyScale = Math.Max(a.FrequencyHz, b.FrequencyHz);
                if (Math.Abs(a.FrequencyHz / frequencyScale - b.FrequencyHz / frequencyScale) > 1e-12)
                    throw new ArgumentException("Refinement frequency grids are not nested within numerical precision.");
                double scale = Math.Max(a.OutputPowerDensity, b.OutputPowerDensity);
                double relative = scale > 0 ? Math.Abs(a.OutputPowerDensity / scale - b.OutputPowerDensity / scale) : 0;
                maximum = Math.Max(maximum, relative);
            }
            // Shared nodes should reproduce the same deterministic solve, independently of quadrature.
            if (maximum > 1e-8)
                throw new ArgumentException("Shared-frequency PSD changed between deterministic solves; refinement is not comparable.");
            return maximum;
        }
        private static void CheckSharedSourceSpectra(DiffusionNoiseReport coarse,
            DiffusionNoiseReport fine, CancellationToken cancellation)
        {
            var oldSources = Sources(coarse);
            var newSources = Sources(fine);
            if (oldSources.Count != newSources.Count)
                throw new ArgumentException("Shared-grid source count changed during refinement.");
            foreach (var source in fine.SourceSpectra)
            {
                cancellation.ThrowIfCancellationRequested();
                NoiseSourceSpectrum old;
                if (!oldSources.TryGetValue(Identity(source), out old))
                    throw new ArgumentException("Shared-grid source identity changed during refinement.");
                for (int i = 0; i < coarse.Points.Count; i++)
                {
                    double a = old.OutputDensities[i];
                    double b = source.OutputDensities[2 * i];
                    double scale = Math.Max(a, b);
                    if (scale > 0 && Math.Abs(a / scale - b / scale) > 1e-8)
                        throw new ArgumentException("Shared-frequency source PSD changed; total closure cannot hide source redistribution.");
                }
            }
            if (coarse.Diodes == null || fine.Diodes == null || coarse.Diodes.Count != fine.Diodes.Count)
                throw new ArgumentException("Refinement needs unchanged diode bias readbacks.");
            var biases = new Dictionary<ComponentInstanceId, DiodeDiffusionNoise>();
            foreach (var diode in coarse.Diodes)
            {
                if (biases.ContainsKey(diode.Component))
                    throw new ArgumentException("Duplicate diode bias identity in refinement.");
                biases.Add(diode.Component, diode);
            }
            foreach (var diode in fine.Diodes)
            {
                DiodeDiffusionNoise old;
                if (!biases.TryGetValue(diode.Component, out old) || old.TerminalVoltage != diode.TerminalVoltage ||
                    old.CurrentAmperes != diode.CurrentAmperes || old.JunctionKelvin != diode.JunctionKelvin ||
                    old.TerminalConductance != diode.TerminalConductance)
                    throw new ArgumentException("Diode bias changed between deterministic grid solves; comparison refused.");
            }
        }
        private static IReadOnlyList<NoiseRefinementDelta> Compare(DiffusionNoiseReport coarse,
            DiffusionNoiseReport fine, NoiseBandAudit coarseBands, NoiseBandAudit fineBands,
            NoiseRefinementSettings settings, CancellationToken cancellation)
        {
            var rows = new List<NoiseRefinementDelta>();
            rows.Add(Delta("total variance", coarse.Variance, fine.Variance, settings));
            var oldSources = Sources(coarse);
            var newSources = Sources(fine);
            if (oldSources.Count != newSources.Count)
                throw new ArgumentException("Source count changed between nested-grid solves.");
            foreach (var source in fine.SourceSpectra)
            {
                cancellation.ThrowIfCancellationRequested();
                NoiseSourceSpectrum old;
                if (!oldSources.TryGetValue(Identity(source), out old))
                    throw new ArgumentException("Source identity changed between nested-grid solves.");
                rows.Add(Delta("source variance", old.IntegratedVariance, source.IntegratedVariance,
                    settings, source.Primitive, source.Mechanism));
            }
            if (coarseBands.Bands.Count != fineBands.Bands.Count)
                throw new ArgumentException("Band partition changed between refinement levels.");
            for (int band = 0; band < fineBands.Bands.Count; band++)
            {
                cancellation.ThrowIfCancellationRequested();
                var a = coarseBands.Bands[band];
                var b = fineBands.Bands[band];
                if (a.StartHz != b.StartHz || a.StopHz != b.StopHz)
                    throw new ArgumentException("Refinement band boundaries are not identical.");
                rows.Add(Delta("band variance", a.Variance, b.Variance, settings, band: band));
                var map = new Dictionary<string, NoiseBandSource>(StringComparer.Ordinal);
                foreach (var source in a.Sources)
                {
                    string key = source.Primitive.Value.Length + ":" + source.Primitive.Value + ":" + source.Mechanism;
                    map.Add(key, source);
                }
                foreach (var source in b.Sources)
                {
                    string key = source.Primitive.Value.Length + ":" + source.Primitive.Value + ":" + source.Mechanism;
                    NoiseBandSource old;
                    if (!map.TryGetValue(key, out old))
                        throw new ArgumentException("Band source attribution changed during refinement.");
                    rows.Add(Delta("band source variance", old.Variance, source.Variance, settings,
                        source.Primitive, source.Mechanism, band));
                }
            }
            return rows.AsReadOnly();
        }
        private static NoiseRefinementReport Execute(NoiseRefinementSettings settings,
            Func<int, CancellationToken, DiffusionNoiseReport> solve, double plannedWork, CancellationToken cancellation)
        {
            var levels = new List<NoiseRefinementLevel>();
            DiffusionNoiseReport previous = null;
            NoiseBandAudit previousBands = null;
            int consecutive = 0;
            int solved = 0;
            foreach (int count in settings.PointSchedule)
            {
                cancellation.ThrowIfCancellationRequested();
                var spectrum = solve(count, cancellation);
                if (spectrum == null || spectrum.Points == null || spectrum.Points.Count != count)
                    throw new ArgumentException("Refinement solve returned an incomplete or unexpected point count.");
                var bands = NoiseBandAudit.Logarithmic(spectrum, settings.AuditBands, cancellation);
                if (!double.IsFinite(spectrum.Variance) || spectrum.Variance < 0 || spectrum.Variance != bands.Variance &&
                    Math.Abs(spectrum.Variance - bands.Variance) > 1e-9 * Math.Max(spectrum.Variance, bands.Variance))
                    throw new ArgumentException("Refinement report variance does not close to its spectral ledger.");
                var level = new NoiseRefinementLevel
                {
                    Index = levels.Count,
                    PointCount = count,
                    Variance = spectrum.Variance,
                    EmbeddedQuadratureDifference = spectrum.QuadratureDifference,
                    Deltas = new List<NoiseRefinementDelta>().AsReadOnly()
                };
                if (previous != null)
                {
                    level.MaximumSharedGridRelativePsdChange = CheckSharedGrid(previous, spectrum, cancellation);
                    CheckSharedSourceSpectra(previous, spectrum, cancellation);
                    level.Deltas = Compare(previous, spectrum, previousBands, bands, settings, cancellation);
                    bool passed = true;
                    foreach (var delta in level.Deltas)
                        passed &= delta.Passed;
                    level.PassedComparison = passed;
                    consecutive = passed ? consecutive + 1 : 0;
                }
                level.ConsecutivePassingComparisons = consecutive;
                levels.Add(level);
                solved += count;
                previous = spectrum;
                previousBands = bands;
                if (consecutive >= 2)
                    break;
            }
            cancellation.ThrowIfCancellationRequested();
            return new NoiseRefinementReport
            {
                Settings = settings,
                Levels = levels.AsReadOnly(),
                FinestSpectrum = previous,
                FinestBands = previousBands,
                RepeatedGridStabilityObserved = consecutive >= 2,
                ActualSolvedPoints = solved,
                PlannedDenseWork = plannedWork
            };
        }
        internal static NoiseRefinementReport InspectSequence(NoiseRefinementSettings settings,
            Func<int, CancellationToken, DiffusionNoiseReport> solve, CancellationToken cancellation = default(CancellationToken))
        {
            if (settings == null || solve == null)
                throw new ArgumentException("Refinement sequence requires settings and a solver.");
            return Execute(settings, solve, 0, cancellation);
        }
        public static NoiseRefinementReport Run(CircuitGraph graph, IList<LabElement> primitives,
            ValueMap values, IList<DiodeElement> diodes, double start, double stop, double ambient,
            NetId measured, NetId reference, double receiverPole, NoiseRefinementSettings settings,
            CancellationToken cancellation = default(CancellationToken))
        {
            if (settings == null || graph == null || primitives == null || values == null ||
                diodes == null || diodes.Count < 1 || diodes.Count > 64)
                throw new ArgumentException("Noise refinement requires settings and 1..64 modeled diodes.");
            if (!double.IsFinite(start) || !double.IsFinite(stop) || start <= 0 || stop <= start ||
                !double.IsFinite(receiverPole) || receiverPole < 0)
                throw new ArgumentException("Refinement requires a finite positive band and nonnegative receiver pole.");
            cancellation.ThrowIfCancellationRequested();
            var physical = PassiveNetwork.Compile(graph, new List<LabElement>(primitives), values, ambient);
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
            double work = (100.0 * settings.MaximumLevels + settings.TotalScheduledPoints *
                (1.0 + resistors + diodes.Count)) * order * order * order;
            if (!double.IsFinite(work) || work > 2e8)
                throw new ArgumentException("Whole-schedule refinement exceeds shared dense/bias work budget; reduce schedule or circuit.");
            long sources = resistors + 2L * diodes.Count;
            if (sources * settings.TotalScheduledPoints > 4000000 ||
                sources * settings.PointSchedule[settings.MaximumLevels - 1] * settings.AuditBands > 16000000)
                throw new ArgumentException("Refinement exceeds whole-schedule spectral or band attribution budget.");
            return Execute(settings, (count, token) => DiffusionNoiseSpectrum.Integrate(graph, primitives,
                values, diodes, start, stop, count, ambient, measured, reference, receiverPole, token), work, cancellation);
        }
    }
}
