using System;
using System.Collections.Generic;
using System.Threading;
using Enf.OcsFFT.Core.Lab.Domain;
namespace Enf.OcsFFT.Core.Lab.Solver
{
    internal sealed class MixedNoiseIntegration
    {
        private readonly NoiseSpectrumLedger _ledger = new NoiseSpectrumLedger();
        private readonly List<ResistorNoisePoint> _points = new List<ResistorNoisePoint>();
        private double[] _integrals;
        private IReadOnlyList<CircuitNoiseRow> _previous;
        private IReadOnlyList<CircuitNoiseRow> _identities;
        private double _coarse;
        private double _coarseFrequency;
        private double _coarseDensity;
        internal void Append(double frequency, IReadOnlyList<CircuitNoiseRow> rows)
        {
            int index = _points.Count;
            if (index == 0)
            {
                _integrals = new double[rows.Count];
                _identities = rows;
            }
            if (rows.Count != _integrals.Length)
                throw new ArgumentException("Mixed-noise source count changed while integrating.");
            double density = 0;
            double total = 0;
            for (int i = 0; i < rows.Count; i++)
            {
                if (rows[i].Primitive != _identities[i].Primitive || rows[i].Model != _identities[i].Model)
                    throw new ArgumentException("Mixed-noise source order changed while integrating.");
                density = MixedNoiseTransferPlan.Nonnegative(density + rows[i].OutputPowerDensity, "PSD sum");
                if (index > 0)
                {
                    double halfWidth = (frequency - _points[index - 1].FrequencyHz) / 2;
                    _integrals[i] = MixedNoiseTransferPlan.Nonnegative(_integrals[i] +
                        halfWidth * _previous[i].OutputPowerDensity + halfWidth * rows[i].OutputPowerDensity, "source integral");
                }
                total = MixedNoiseTransferPlan.Nonnegative(total + _integrals[i], "variance sum");
            }
            if (index % 2 == 0)
            {
                if (index > 0)
                {
                    double halfWidth = (frequency - _coarseFrequency) / 2;
                    _coarse = MixedNoiseTransferPlan.Nonnegative(_coarse + halfWidth * _coarseDensity + halfWidth * density, "nested coarse integral");
                }
                _coarseFrequency = frequency;
                _coarseDensity = density;
            }
            _ledger.Append(frequency, rows);
            _points.Add(new ResistorNoisePoint { FrequencyHz = frequency, OutputPowerDensity = density, CumulativeVariance = total });
            _previous = rows;
        }
        internal DiffusionNoiseReport Seal(double ambient, double pole, NetId measured, NetId reference,
            IReadOnlyList<DiodeDiffusionNoise> sourceLawModels)
        {
            if (_points.Count < 3 || _points.Count % 2 == 0)
                throw new ArgumentException("Mixed-noise integration requires an odd nested grid >=3 points.");
            double variance = _points[_points.Count - 1].CumulativeVariance;
            var contributions = new List<DiffusionNoiseContribution>();
            for (int i = 0; i < _integrals.Length; i++)
                contributions.Add(new DiffusionNoiseContribution
                {
                    Primitive = _identities[i].Primitive,
                    Model = _identities[i].Model,
                    Variance = _integrals[i]
                });
            return new DiffusionNoiseReport
            {
                Points = _points.AsReadOnly(),
                SourceSpectra = _ledger.Seal(variance),
                Contributions = contributions.AsReadOnly(),
                Diodes = sourceLawModels,
                Variance = variance,
                QuadratureDifference = Math.Abs(variance - _coarse),
                AmbientCelsius = ambient,
                ReceiverPoleHz = pole,
                Measured = measured,
                Reference = reference
            };
        }
        internal static IReadOnlyList<DiffusionNoiseReport> Run(MixedNoiseTransferPlan plan, ElectrothermalMapBand band,
            double ambient, double pole, NetId measured, NetId reference, CancellationToken token)
        {
            var integrators = new[] { new MixedNoiseIntegration(), new MixedNoiseIntegration(), new MixedNoiseIntegration(), new MixedNoiseIntegration() };
            foreach (double frequency in band.Frequencies())
            {
                token.ThrowIfCancellationRequested();
                var rows = plan.AtFrequency(frequency, pole, token);
                for (int i = 0; i < integrators.Length; i++)
                    integrators[i].Append(frequency, rows[i]);
            }
            var reports = new List<DiffusionNoiseReport>();
            for (int i = 0; i < integrators.Length; i++)
                reports.Add(integrators[i].Seal(ambient, pole, measured, reference,
                    i == 0 || i == 2 ? plan.AmbientDiodeNoise : plan.HeatedDiodeNoise));
            return reports.AsReadOnly();
        }
    }
    internal static class MixedNoiseArithmetic
    {
        internal static double Finite(double value)
        {
            return ElectrothermalMapCircuit.Finite(value, "noise comparison");
        }
        internal static double? Ratio(double numerator, double denominator)
        {
            if (denominator == 0)
                return null;
            return Finite(numerator / denominator);
        }
        internal static double SourceAllocation(double cc, double ch, double hc, double hh)
        {
            return Finite((ch / 2 - cc / 2) + (hh / 2 - hc / 2));
        }
        internal static double TransferAllocation(double cc, double ch, double hc, double hh)
        {
            return Finite((hc / 2 - cc / 2) + (hh / 2 - ch / 2));
        }
        internal static double Closure(double observed, double expected, double scale)
        {
            double residual = Math.Abs(Finite(observed - expected));
            if (scale == 0 ? residual != 0 : residual / scale > 1e-9)
                throw new ArgumentException("Mixed-noise signed variance/allocation does not close to original nonnegative powers.");
            return residual;
        }
        internal static double SumScale(double cc, double ch, double hc, double hh)
        {
            return MixedNoiseTransferPlan.Nonnegative(cc + ch + hc + hh, "comparison normalization scale");
        }
        internal static double IntegrateBand(IReadOnlyList<ResistorNoisePoint> points, double start, double stop)
        {
            if (points == null || points.Count < 2 || start < points[0].FrequencyHz || stop > points[points.Count - 1].FrequencyHz || stop <= start)
                throw new ArgumentException("Noise comparison sub-band must be contained in retained grid.");
            double result = 0;
            for (int i = 1; i < points.Count; i++)
            {
                var a = points[i - 1];
                var b = points[i];
                double left = Math.Max(start, a.FrequencyHz);
                double right = Math.Min(stop, b.FrequencyHz);
                if (right <= left)
                    continue;
                double t0 = (left - a.FrequencyHz) / (b.FrequencyHz - a.FrequencyHz);
                double t1 = (right - a.FrequencyHz) / (b.FrequencyHz - a.FrequencyHz);
                double p0 = (1 - t0) * a.OutputPowerDensity + t0 * b.OutputPowerDensity;
                double p1 = (1 - t1) * a.OutputPowerDensity + t1 * b.OutputPowerDensity;
                result = MixedNoiseTransferPlan.Nonnegative(result + (right - left) / 2 * p0 + (right - left) / 2 * p1, "clipped sub-band integral");
            }
            return result;
        }
    }
}
