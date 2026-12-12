using System;
using System.Collections.Generic;
using System.Threading;
using Enf.OcsFFT.Core.Lab.Domain;
namespace Enf.OcsFFT.Core.Lab.Solver
{
    public sealed class NoiseBandSource
    {
        public ComponentInstanceId Primitive { get; internal set; }
        public string Mechanism { get; internal set; }
        public double Variance { get; internal set; }
        public double RmsVolts => Math.Sqrt(Variance);
        public double? FractionOfBand { get; internal set; }
    }
    public sealed class NoiseBandSlice
    {
        public double StartHz { get; internal set; }
        public double StopHz { get; internal set; }
        public double Variance { get; internal set; }
        public double RmsVolts => Math.Sqrt(Variance);
        public double? FractionOfTotal { get; internal set; }
        public IReadOnlyList<NoiseBandSource> Sources { get; internal set; }
        public int IntersectedGridIntervals { get; internal set; }
    }
    public sealed class NoisePowerQuantile
    {
        public double Fraction { get; internal set; }
        public double? FrequencyHz { get; internal set; }
    }
    public sealed class NoiseGridInterval
    {
        public double StartHz { get; internal set; }
        public double StopHz { get; internal set; }
        public double Variance { get; internal set; }
        public double? FractionOfTotal { get; internal set; }
        public double EndpointContrast { get; internal set; }
        public double LogarithmicWidth { get; internal set; }
        public double SuggestedMidpointHz { get; internal set; }
        public bool ReviewRecommended { get; internal set; }
    }
    public sealed partial class NoiseBandAudit
    {
        public IReadOnlyList<NoiseBandSlice> Bands { get; private set; }
        public IReadOnlyList<NoisePowerQuantile> Quantiles { get; private set; }
        public IReadOnlyList<NoiseGridInterval> Intervals { get; private set; }
        public double Variance { get; private set; }
        public double RmsVolts => Math.Sqrt(Variance);
        public double PartitionResidual { get; private set; }
        public double SourceClosureResidual { get; private set; }
        public int OriginalPointCount { get; private set; }
        public int SourceCount { get; private set; }
        public double StartHz { get; private set; }
        public double StopHz { get; private set; }
        public double? PowerCentroidHz { get; private set; }
        public double? ObservedPeakHz { get; private set; }
        public double ObservedPeakDensity { get; private set; }
        public double? PeakEquivalentBandwidthHz { get; private set; }
        private sealed class Snapshot
        {
            internal double[] Frequencies;
            internal double[] Total;
            internal double[][] Densities;
            internal ComponentInstanceId[] Owners;
            internal string[] Mechanisms;
            internal double Variance;
            internal double Closure;
        }
        private static double FiniteNonnegative(double value)
        {
            if (!double.IsFinite(value) || value < 0)
                throw new ArgumentException("Noise band arithmetic exceeds finite nonnegative support.");
            return value;
        }
        private static double Area(double width, double left, double right)
        {
            return FiniteNonnegative(width * (left / 2) + width * (right / 2));
        }
        private static bool Close(double a, double b)
        {
            double scale = Math.Max(Math.Abs(a), Math.Abs(b));
            return scale == 0 || Math.Abs(a / scale - b / scale) <= 1e-9;
        }
        private static Snapshot Capture(IReadOnlyList<ResistorNoisePoint> points,
            IReadOnlyList<NoiseSourceSpectrum> sources, CancellationToken cancellation)
        {
            if (points == null || sources == null || points.Count < 2 || points.Count > 4097 ||
                sources.Count == 0 || sources.Count > 4096 || (long)points.Count * sources.Count > 2000000)
                throw new ArgumentException("Band audit requires 2..4097 points and bounded attributed spectra.");
            var snapshot = new Snapshot
            {
                Frequencies = new double[points.Count],
                Total = new double[points.Count],
                Densities = new double[sources.Count][],
                Owners = new ComponentInstanceId[sources.Count],
                Mechanisms = new string[sources.Count]
            };
            for (int i = 0; i < points.Count; i++)
            {
                cancellation.ThrowIfCancellationRequested();
                var point = points[i];
                if (point == null || !double.IsFinite(point.FrequencyHz) || point.FrequencyHz <= 0 ||
                    i > 0 && point.FrequencyHz <= snapshot.Frequencies[i - 1])
                    throw new ArgumentException("Band audit needs strictly increasing positive finite frequencies.");
                snapshot.Frequencies[i] = point.FrequencyHz;
                snapshot.Total[i] = FiniteNonnegative(point.OutputPowerDensity);
            }
            var identities = new HashSet<string>(StringComparer.Ordinal);
            for (int s = 0; s < sources.Count; s++)
            {
                cancellation.ThrowIfCancellationRequested();
                var source = sources[s];
                if (source == null || source.Primitive.IsEmpty || string.IsNullOrWhiteSpace(source.Mechanism) ||
                    source.OutputDensities == null || source.OutputDensities.Count != points.Count)
                    throw new ArgumentException("Incomplete attributed source in band audit.");
                string key = source.Primitive.Value.Length + ":" + source.Primitive.Value + source.Mechanism;
                if (!identities.Add(key))
                    throw new ArgumentException("Duplicate band source owner/mechanism identity.");
                snapshot.Owners[s] = source.Primitive;
                snapshot.Mechanisms[s] = source.Mechanism;
                var data = new double[points.Count];
                double integral = 0;
                for (int i = 0; i < points.Count; i++)
                {
                    data[i] = FiniteNonnegative(source.OutputDensities[i]);
                    if (i > 0)
                        integral = FiniteNonnegative(integral + Area(snapshot.Frequencies[i] - snapshot.Frequencies[i - 1], data[i - 1], data[i]));
                }
                if (!double.IsFinite(source.IntegratedVariance) || source.IntegratedVariance < 0 ||
                    !Close(integral, source.IntegratedVariance))
                    throw new ArgumentException("Source spectrum and declared integral do not close.");
                snapshot.Densities[s] = data;
            }
            double totalVariance = 0;
            for (int i = 0; i < points.Count; i++)
            {
                cancellation.ThrowIfCancellationRequested();
                double sum = 0;
                for (int s = 0; s < sources.Count; s++)
                    sum = FiniteNonnegative(sum + snapshot.Densities[s][i]);
                if (!Close(sum, snapshot.Total[i]))
                    throw new ArgumentException("Source spectra do not close to total PSD at every grid point.");
                snapshot.Closure = Math.Max(snapshot.Closure, Math.Abs(sum - snapshot.Total[i]));
                if (i > 0)
                    totalVariance = FiniteNonnegative(totalVariance + Area(snapshot.Frequencies[i] - snapshot.Frequencies[i - 1],
                        snapshot.Total[i - 1], snapshot.Total[i]));
                if (!double.IsFinite(points[i].CumulativeVariance) || points[i].CumulativeVariance < 0 ||
                    !Close(totalVariance, points[i].CumulativeVariance))
                    throw new ArgumentException("Total spectrum and cumulative variance do not close.");
            }
            snapshot.Variance = totalVariance;
            return snapshot;
        }
        private static double[] Boundaries(Snapshot data, IReadOnlyList<double> interior)
        {
            if (interior == null || interior.Count > 127)
                throw new ArgumentException("Provide zero to 127 strictly increasing interior band edges.");
            var edges = new double[interior.Count + 2];
            edges[0] = data.Frequencies[0];
            edges[edges.Length - 1] = data.Frequencies[data.Frequencies.Length - 1];
            for (int i = 0; i < interior.Count; i++)
            {
                double edge = interior[i];
                if (!double.IsFinite(edge) || edge <= edges[i] || edge >= edges[edges.Length - 1])
                    throw new ArgumentException("Band edges must be ordered strictly inside the sampled band; no extrapolation.");
                edges[i + 1] = edge;
            }
            return edges;
        }
        private static double Interpolate(double left, double right, double fraction)
        {
            return FiniteNonnegative((1 - fraction) * left + fraction * right);
        }
        private static NoiseBandSlice Slice(Snapshot data, double start, double stop, CancellationToken cancellation)
        {
            var integrals = new double[data.Densities.Length];
            int intersections = 0;
            for (int i = 1; i < data.Frequencies.Length; i++)
            {
                cancellation.ThrowIfCancellationRequested();
                double left = Math.Max(start, data.Frequencies[i - 1]);
                double right = Math.Min(stop, data.Frequencies[i]);
                if (right <= left)
                    continue;
                intersections++;
                double width = data.Frequencies[i] - data.Frequencies[i - 1];
                double a = (left - data.Frequencies[i - 1]) / width;
                double b = (right - data.Frequencies[i - 1]) / width;
                for (int s = 0; s < integrals.Length; s++)
                {
                    var values = data.Densities[s];
                    double ya = Interpolate(values[i - 1], values[i], a);
                    double yb = Interpolate(values[i - 1], values[i], b);
                    integrals[s] = FiniteNonnegative(integrals[s] + Area(right - left, ya, yb));
                }
            }
            double total = 0;
            foreach (double integral in integrals)
                total = FiniteNonnegative(total + integral);
            var rows = new List<NoiseBandSource>();
            for (int s = 0; s < integrals.Length; s++)
                rows.Add(new NoiseBandSource
                {
                    Primitive = data.Owners[s],
                    Mechanism = data.Mechanisms[s],
                    Variance = integrals[s],
                    FractionOfBand = total > 0 ? integrals[s] / total : (double?)null
                });
            return new NoiseBandSlice
            {
                StartHz = start,
                StopHz = stop,
                Variance = total,
                FractionOfTotal = data.Variance > 0 ? total / data.Variance : (double?)null,
                IntersectedGridIntervals = intersections,
                Sources = rows.AsReadOnly()
            };
        }
        private static double? Quantile(Snapshot data, double fraction)
        {
            if (data.Variance == 0)
                return null;
            if (fraction == 0)
                return data.Frequencies[0];
            if (fraction == 1)
                return data.Frequencies[data.Frequencies.Length - 1];
            double target = data.Variance * fraction;
            double accumulated = 0;
            for (int i = 1; i < data.Frequencies.Length; i++)
            {
                double width = data.Frequencies[i] - data.Frequencies[i - 1];
                double area = Area(width, data.Total[i - 1], data.Total[i]);
                if (area > 0 && target <= accumulated + area)
                {
                    double wanted = Math.Max(0, Math.Min(1, (target - accumulated) / area));
                    double scale = Math.Max(data.Total[i - 1], data.Total[i]);
                    double a = data.Total[i - 1] / scale;
                    double b = data.Total[i] / scale;
                    double low = 0;
                    double high = 1;
                    // Monotone inversion avoids cancellation in the quadratic root near flat PSDs.
                    for (int iteration = 0; iteration < 64; iteration++)
                    {
                        double middle = (low + high) / 2;
                        double mass = middle * (a * (1 - middle / 2) + b * middle / 2) / (a / 2 + b / 2);
                        if (mass < wanted)
                            low = middle;
                        else
                            high = middle;
                    }
                    return data.Frequencies[i - 1] + width * ((low + high) / 2);
                }
                accumulated = FiniteNonnegative(accumulated + area);
            }
            throw new ArgumentException("Noise power quantile could not be bracketed within sampled band.");
        }
        public static NoiseBandAudit Create(IReadOnlyList<ResistorNoisePoint> points,
            IReadOnlyList<NoiseSourceSpectrum> sources, IReadOnlyList<double> interiorEdges,
            IReadOnlyList<double> fractions, CancellationToken cancellation = default(CancellationToken))
        {
            cancellation.ThrowIfCancellationRequested();
            var data = Capture(points, sources, cancellation);
            var edges = Boundaries(data, interiorEdges);
            if (fractions == null || fractions.Count > 129)
                throw new ArgumentException("Provide zero to 129 cumulative power fractions.");
            if ((long)(edges.Length - 1) * sources.Count * points.Count > 16000000)
                throw new ArgumentException("Band/source integration exceeds bounded audit work budget.");
            var quantiles = new List<NoisePowerQuantile>();
            double previous = -1;
            foreach (double fraction in fractions)
            {
                cancellation.ThrowIfCancellationRequested();
                if (!double.IsFinite(fraction) || fraction < 0 || fraction > 1 || fraction <= previous)
                    throw new ArgumentException("Quantile fractions must increase strictly within [0,1].");
                quantiles.Add(new NoisePowerQuantile { Fraction = fraction, FrequencyHz = Quantile(data, fraction) });
                previous = fraction;
            }
            var bands = new List<NoiseBandSlice>();
            double partition = 0;
            for (int i = 1; i < edges.Length; i++)
            {
                var band = Slice(data, edges[i - 1], edges[i], cancellation);
                bands.Add(band);
                partition = FiniteNonnegative(partition + band.Variance);
            }
            if (!Close(partition, data.Variance))
                throw new ArgumentException("Band partition does not close to sampled total variance.");
            var intervals = new List<NoiseGridInterval>();
            double centroid = 0;
            double maximum = 0;
            double? peak = null;
            for (int i = 0; i < data.Frequencies.Length; i++)
            {
                cancellation.ThrowIfCancellationRequested();
                if (data.Total[i] > maximum)
                {
                    maximum = data.Total[i];
                    peak = data.Frequencies[i];
                }
                if (i == 0)
                    continue;
                double start = data.Frequencies[i - 1];
                double stop = data.Frequencies[i];
                double area = Area(stop - start, data.Total[i - 1], data.Total[i]);
                double localMax = Math.Max(data.Total[i - 1], data.Total[i]);
                double contrast = localMax > 0 ? Math.Abs(data.Total[i] / localMax - data.Total[i - 1] / localMax) : 0;
                double logWidth = Math.Log(stop) - Math.Log(start);
                double? share = data.Variance > 0 ? area / data.Variance : (double?)null;
                intervals.Add(new NoiseGridInterval
                {
                    StartHz = start,
                    StopHz = stop,
                    Variance = area,
                    FractionOfTotal = share,
                    EndpointContrast = contrast,
                    LogarithmicWidth = logWidth,
                    SuggestedMidpointHz = Math.Exp(Math.Log(start) + logWidth / 2),
                    ReviewRecommended = contrast > .5 || share.HasValue && share.Value > .1 || logWidth > Math.Log(2)
                });
                if (data.Variance > 0 && area > 0)
                {
                    double scale = Math.Max(data.Total[i - 1], data.Total[i]);
                    double a = data.Total[i - 1] / scale;
                    double b = data.Total[i] / scale;
                    double localPosition = (a / 6 + b / 3) / (a / 2 + b / 2);
                    double localCentroid = start + (stop - start) * localPosition;
                    centroid = FiniteNonnegative(centroid + (area / data.Variance) * localCentroid);
                }
            }
            return new NoiseBandAudit
            {
                Bands = bands.AsReadOnly(),
                Quantiles = quantiles.AsReadOnly(),
                Intervals = intervals.AsReadOnly(),
                Variance = data.Variance,
                PartitionResidual = Math.Abs(partition - data.Variance),
                SourceClosureResidual = data.Closure,
                OriginalPointCount = points.Count,
                SourceCount = sources.Count,
                StartHz = data.Frequencies[0],
                StopHz = data.Frequencies[data.Frequencies.Length - 1],
                PowerCentroidHz = data.Variance > 0 ? centroid : (double?)null,
                ObservedPeakHz = peak,
                ObservedPeakDensity = maximum,
                PeakEquivalentBandwidthHz = maximum > 0 ? FiniteNonnegative(data.Variance / maximum) : (double?)null
            };
        }
        public static NoiseBandAudit EqualPower(DiffusionNoiseReport report, int bands,
            CancellationToken cancellation = default(CancellationToken))
        {
            if (report == null || bands < 1 || bands > 128)
                throw new ArgumentException("Equal-power partition requires a report and 1..128 bands.");
            var data = Capture(report.Points, report.SourceSpectra, cancellation);
            if (data.Variance == 0)
                throw new ArgumentException("Equal-power band edges are undefined for zero modeled power.");
            var edges = new List<double>();
            var fractions = new List<double>();
            fractions.Add(0);
            double previous = data.Frequencies[0];
            for (int i = 1; i < bands; i++)
            {
                cancellation.ThrowIfCancellationRequested();
                double fraction = (double)i / bands;
                double? edge = Quantile(data, fraction);
                if (!edge.HasValue || edge.Value <= previous || edge.Value >= data.Frequencies[data.Frequencies.Length - 1])
                    throw new ArgumentException("Equal-power boundaries are not numerically distinct; reduce band count.");
                edges.Add(edge.Value);
                fractions.Add(fraction);
                previous = edge.Value;
            }
            fractions.Add(1);
            return Create(report.Points, report.SourceSpectra, edges, fractions, cancellation);
        }
        public static NoiseBandAudit Logarithmic(DiffusionNoiseReport report, int bands,
            CancellationToken cancellation = default(CancellationToken))
        {
            if (report == null || report.Points == null || report.Points.Count < 2 || bands < 1 || bands > 128)
                throw new ArgumentException("Log band audit requires a spectrum and 1..128 bands.");
            double start = report.Points[0].FrequencyHz;
            double stop = report.Points[report.Points.Count - 1].FrequencyHz;
            var edges = new List<double>();
            for (int i = 1; i < bands; i++)
                edges.Add(Math.Exp(Math.Log(start) + (Math.Log(stop) - Math.Log(start)) * i / bands));
            return Create(report.Points, report.SourceSpectra, edges,
                new double[] { 0, .05, .25, .5, .75, .95, 1 }, cancellation);
        }
    }
}
