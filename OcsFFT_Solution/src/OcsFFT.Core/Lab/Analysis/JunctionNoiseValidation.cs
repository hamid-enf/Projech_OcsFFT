using System;
using System.Collections.Generic;
using System.Numerics;
using System.Threading;
namespace Enf.OcsFFT.Core.Lab.Solver
{
    public sealed partial class JunctionNoiseReport
    {
        private static void Same(double actual, double expected, string field)
        {
            if (!double.IsFinite(actual) || !double.IsFinite(expected) || actual != expected)
                throw new InvalidOperationException("Retained junction noise " + field + " changed or is nonfinite.");
        }
        private static void Same(Complex actual, Complex expected, string field)
        {
            Same(actual.Real, expected.Real, field + " real");
            Same(actual.Imaginary, expected.Imaginary, field + " imaginary");
        }
        internal static void SamePower(JunctionNoisePower actual, JunctionNoisePower expected, string field)
        {
            if (actual == null || expected == null)
                throw new InvalidOperationException("Missing junction noise power ledger: " + field);
            Same(actual.A, expected.A, field + " A");
            Same(actual.B, expected.B, field + " B");
            Same(actual.Cross, expected.Cross, field + " cross");
            Same(actual.Difference, expected.Difference, field + " difference");
            if (actual.Coherence != expected.Coherence || actual.CrossPhaseDegrees != expected.CrossPhaseDegrees)
                throw new InvalidOperationException("Junction noise coherence/phase changed: " + field);
        }
        private static void ClosePower(JunctionNoisePower a, JunctionNoisePower b)
        {
            foreach (var pair in new[] { new[] { a.A, b.A }, new[] { a.B, b.B },
                new[] { a.Cross.Real, b.Cross.Real }, new[] { a.Cross.Imaginary, b.Cross.Imaginary }, new[] { a.Difference, b.Difference } })
            {
                double scale = Math.Max(Math.Max(a.A, a.B), Math.Max(b.A, b.B));
                if (scale == 0 ? pair[0] != pair[1] : Math.Abs(pair[0] - pair[1]) / scale > 1e-8)
                    throw new InvalidOperationException("Independent source integrated variance/covariance closure failed.");
            }
        }
        public void Validate(CancellationToken cancellation = default(CancellationToken))
        {
            cancellation.ThrowIfCancellationRequested();
            if (Request == null || Sources == null || Points == null || Biases == null || Contributions == null ||
                Sources.Count == 0 || Sources.Count > 256 || Points.Count != Request.Band.Points ||
                Contributions.Count != Sources.Count || Biases.Count != Request.Specifications.Count ||
                (long)Sources.Count * Points.Count > 16384 || !double.IsFinite(AmbientCelsius) || AmbientCelsius <= -273.15 ||
                !double.IsFinite(BiasResidual) || BiasResidual < 0 || !double.IsFinite(PlannedDenseWork) || PlannedDenseWork <= 0 || PlannedDenseWork > 2e8)
                throw new InvalidOperationException("Incomplete junction noise request/bias/source/quadrature ledger.");
            var identities = new HashSet<string>(StringComparer.Ordinal);
            var shotOwners = new HashSet<string>(StringComparer.Ordinal);
            for (int i = 0; i < Sources.Count; i++)
            {
                var source = Sources[i];
                if (source == null || source.Owner.IsEmpty || !Enum.IsDefined(typeof(JunctionNoiseKind), source.Kind) ||
                    !identities.Add(source.Owner.Value + "|" + source.Kind) ||
                    source.Positive.IsEmpty || source.Negative.IsEmpty ||
                    !double.IsFinite(source.InputDensity) || source.InputDensity < 0 ||
                    !double.IsFinite(source.TemperatureKelvin) || source.TemperatureKelvin <= 0 || string.IsNullOrWhiteSpace(source.Basis) ||
                    source.InputUnit != (source.SeriesVoltage ? "V2/Hz" : "A2/Hz"))
                    throw new InvalidOperationException("Junction noise source identity/units/passivity/provenance invalid.");
                if (source.Kind == JunctionNoiseKind.JunctionShot)
                    shotOwners.Add(source.Owner.Value);
            }
            for (int i = 0; i < Biases.Count; i++)
            {
                var bias = Biases[i];
                var spec = Request.Specifications[i];
                if (bias == null || bias.Owner != spec.Owner || !shotOwners.Remove(bias.Owner.Value))
                    throw new InvalidOperationException("Missing/extra diode shot source or reordered bias specification.");
                foreach (double value in new[] { bias.JunctionVolts, bias.TerminalVolts, bias.SeriesOhms,
                    bias.JunctionConductanceSiemens, bias.TemperatureKelvin, bias.Nvt, bias.SaturationAmperes, bias.CriticalVoltage })
                    Same(value, value, "bias finite");
                if (bias.TemperatureKelvin <= 0 || bias.Nvt <= 0 || bias.SaturationAmperes <= 0 || bias.SeriesOhms < 0 ||
                    bias.JunctionVolts <= -5 * bias.Nvt || bias.JunctionVolts > bias.CriticalVoltage)
                    throw new InvalidOperationException("Junction noise bias leaves declared exponential support.");
                var charge = spec.AtJunction(bias.JunctionVolts, bias.SaturationAmperes, bias.Nvt);
                Same(bias.Charge.TotalFarads, charge.TotalFarads, "bias capacitance");
                Same(bias.Charge.TotalCoulombs, charge.TotalCoulombs, "bias charge");
                var audit = DiodeChargeAudit.Run(spec, bias.JunctionVolts, bias.SaturationAmperes, bias.Nvt, Request.DerivativeStepVolts);
                if (!audit.AgreementMet || !bias.DerivativeAudit.AgreementMet)
                    throw new InvalidOperationException("Junction noise charge derivative audit no longer passes.");
                Same(bias.DerivativeAudit.MaximumRelativeDisagreement, audit.MaximumRelativeDisagreement, "charge derivative agreement");
                Same(bias.DerivativeAudit.StepVolts, audit.StepVolts, "charge derivative step");
                Same(bias.DerivativeAudit.AnalyticFarads, audit.AnalyticFarads, "analytic charge derivative");
                Same(bias.DerivativeAudit.FullStepFarads, audit.FullStepFarads, "full charge derivative");
                Same(bias.DerivativeAudit.HalfStepFarads, audit.HalfStepFarads, "half charge derivative");
                if (bias.DerivativeAudit.Scheme != audit.Scheme || bias.DerivativeAudit.Trials.Count != audit.Trials.Count)
                    throw new InvalidOperationException("Charge derivative trial coverage changed.");
                for (int trial = 0; trial < audit.Trials.Count; trial++)
                {
                    Same(bias.DerivativeAudit.Trials[trial].OffsetVolts, audit.Trials[trial].OffsetVolts, "trial offset");
                    Same(bias.DerivativeAudit.Trials[trial].Coulombs, audit.Trials[trial].Coulombs, "trial charge");
                    Same(bias.DerivativeAudit.Trials[trial].Farads, audit.Trials[trial].Farads, "trial capacitance");
                }
                Same(bias.JunctionVolts, bias.TerminalVolts - bias.SeriesOhms * bias.CurrentAmperes, "junction bias identity");
                Same(bias.JunctionConductanceSiemens, bias.SaturationAmperes * Math.Exp(bias.JunctionVolts / bias.Nvt) / bias.Nvt, "junction g");
                int seriesSources = 0;
                foreach (var source in Sources)
                    if (source.Owner == bias.Owner)
                    {
                        if (source.Kind == JunctionNoiseKind.JunctionShot)
                            Same(source.InputDensity, 2 * DiodeModel.ElementaryCharge *
                                (bias.SaturationAmperes * Math.Exp(bias.JunctionVolts / bias.Nvt) + bias.SaturationAmperes), "shot density");
                        if (source.Kind == JunctionNoiseKind.DiodeSeriesResistance)
                        {
                            seriesSources++;
                            if (bias.SeriesOhms <= 0)
                                throw new InvalidOperationException("Phantom diode series resistor noise source.");
                            Same(source.InputDensity, 4 * DiodeModel.Boltzmann * bias.TemperatureKelvin / bias.SeriesOhms, "diode Rs density");
                        }
                    }
                if (seriesSources != (bias.SeriesOhms > 0 ? 1 : 0))
                    throw new InvalidOperationException("Missing or duplicated internal Rs Johnson source.");
            }
            if (shotOwners.Count != 0)
                throw new InvalidOperationException("Unexpected diode shot sources.");
            var frequencies = Request.Band.Frequencies();
            var ci = JunctionNoiseAlgebra.Empty();
            var mi = JunctionNoiseAlgebra.Empty();
            for (int f = 0; f < Points.Count; f++)
            {
                cancellation.ThrowIfCancellationRequested();
                var point = Points[f];
                Same(point.FrequencyHz, frequencies[f], "frequency");
                if (point.Transfers == null || point.Transfers.Count != Sources.Count)
                    throw new InvalidOperationException("Junction noise source transfer coverage differs.");
                foreach (var row in point.Transfers)
                {
                    Same(row.ChargedA, row.ChargedA, "charged transfer A");
                    Same(row.ChargedB, row.ChargedB, "charged transfer B");
                    Same(row.MemorylessA, row.MemorylessA, "memoryless transfer A");
                    Same(row.MemorylessB, row.MemorylessB, "memoryless transfer B");
                    if (!double.IsFinite(row.MaximumRelativeResidual) || row.MaximumRelativeResidual < 0 || row.MaximumRelativeResidual > 1e-8)
                        throw new InvalidOperationException("Junction noise original MNA residual exceeded.");
                }
                var charged = JunctionNoiseAlgebra.Total(point.Transfers, Sources, point.FrequencyHz, Request, true);
                var memoryless = JunctionNoiseAlgebra.Total(point.Transfers, Sources, point.FrequencyHz, Request, false);
                SamePower(point.Charged, charged, "charged PSD");
                SamePower(point.Memoryless, memoryless, "memoryless PSD");
                if (f > 0)
                {
                    var left = Points[f - 1];
                    ci = JunctionNoiseAlgebra.Trapezoid(ci, left.Charged, charged, point.FrequencyHz - left.FrequencyHz);
                    mi = JunctionNoiseAlgebra.Trapezoid(mi, left.Memoryless, memoryless, point.FrequencyHz - left.FrequencyHz);
                }
                SamePower(point.CumulativeCharged, ci, "charged cumulative");
                SamePower(point.CumulativeMemoryless, mi, "memoryless cumulative");
            }
            SamePower(Charged, ci, "charged integral");
            SamePower(Memoryless, mi, "memoryless integral");
            SamePower(CoarseCharged, JunctionNoiseAlgebra.Integrate(Points, Sources, Request, true, 2), "charged coarse");
            SamePower(CoarseMemoryless, JunctionNoiseAlgebra.Integrate(Points, Sources, Request, false, 2), "memoryless coarse");
            var chargedRows = new List<JunctionNoisePower>();
            var memorylessRows = new List<JunctionNoisePower>();
            for (int i = 0; i < Contributions.Count; i++)
            {
                cancellation.ThrowIfCancellationRequested();
                var row = Contributions[i];
                if (row.SourceIndex != i)
                    throw new InvalidOperationException("Source integral identity changed.");
                SamePower(row.Charged, JunctionNoiseAlgebra.Integrate(Points, Sources, Request, true, 1, i), "source charged integral");
                SamePower(row.Memoryless, JunctionNoiseAlgebra.Integrate(Points, Sources, Request, false, 1, i), "source memoryless integral");
                chargedRows.Add(row.Charged);
                memorylessRows.Add(row.Memoryless);
            }
            ClosePower(JunctionNoiseAlgebra.Sum(chargedRows), Charged);
            ClosePower(JunctionNoiseAlgebra.Sum(memorylessRows), Memoryless);
        }
    }
}
