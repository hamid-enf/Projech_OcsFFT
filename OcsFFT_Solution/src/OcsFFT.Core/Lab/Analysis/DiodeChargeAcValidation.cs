using System;
using System.Numerics;
using System.Threading;
namespace Enf.OcsFFT.Core.Lab.Solver
{
    public sealed partial class DiodeChargeAcReport
    {
        private static void Equal(double actual, double expected, string field)
        {
            if (!double.IsFinite(actual) || !double.IsFinite(expected) || actual != expected)
                throw new InvalidOperationException("Retained diode charge " + field + " is nonfinite or changed.");
        }
        private static void Equal(Complex actual, Complex expected, string field)
        {
            Equal(actual.Real, expected.Real, field + " real");
            Equal(actual.Imaginary, expected.Imaginary, field + " imaginary");
        }
        public void Validate(CancellationToken cancellation = default(CancellationToken))
        {
            cancellation.ThrowIfCancellationRequested();
            if (Request == null || Biases == null || Points == null || Extrema == null || Biases.Count != Request.Specifications.Count ||
                Points.Count != Request.Band.Points || Measured.IsEmpty || Reference.IsEmpty || Measured == Reference ||
                !double.IsFinite(BiasResidual) || BiasResidual < 0 || !double.IsFinite(AmbientCelsius) || AmbientCelsius <= -273.15 ||
                !double.IsFinite(PlannedDenseWork) || PlannedDenseWork <= 0 || PlannedDenseWork > 2e8)
                throw new InvalidOperationException("Incomplete diode charge AC request/bias/observations/work ledger.");
            if (DriveUnit != "V" && DriveUnit != "A")
                throw new InvalidOperationException("Charge AC source unit missing.");
            for (int i = 0; i < Biases.Count; i++)
            {
                var bias = Biases[i];
                var spec = Request.Specifications[i];
                if (bias.Owner != spec.Owner || bias.TemperatureKelvin <= 0 || bias.Nvt <= 0 || bias.SaturationAmperes <= 0 ||
                    bias.SeriesOhms < 0 || bias.JunctionConductanceSiemens < 0 || bias.TerminalConductanceSiemens < 0)
                    throw new InvalidOperationException("Diode charge bias identity or passive coefficient is invalid.");
                foreach (double value in new[] { bias.TemperatureKelvin, bias.TerminalVolts, bias.JunctionVolts, bias.CurrentAmperes,
                    bias.SaturationAmperes, bias.Nvt, bias.SeriesOhms, bias.JunctionConductanceSiemens, bias.TerminalConductanceSiemens, bias.CriticalVoltage })
                    Equal(value, value, "finite bias coefficient");
                if (bias.JunctionVolts <= -5 * bias.Nvt || bias.JunctionVolts > bias.CriticalVoltage)
                    throw new InvalidOperationException("Charge bias leaves exponential conduction support.");
                Equal(bias.JunctionVolts, bias.TerminalVolts - bias.SeriesOhms * bias.CurrentAmperes, "internal junction bias");
                Equal(bias.JunctionConductanceSiemens, bias.SaturationAmperes * Math.Exp(bias.JunctionVolts / bias.Nvt) / bias.Nvt, "junction derivative");
                var charge = spec.AtJunction(bias.JunctionVolts, bias.SaturationAmperes, bias.Nvt);
                Equal(bias.Charge.DepletionCoulombs, charge.DepletionCoulombs, "depletion charge");
                Equal(bias.Charge.DiffusionCoulombs, charge.DiffusionCoulombs, "diffusion charge");
                Equal(bias.Charge.TotalCoulombs, charge.TotalCoulombs, "total charge");
                Equal(bias.Charge.DepletionFarads, charge.DepletionFarads, "depletion capacitance");
                Equal(bias.Charge.DiffusionFarads, charge.DiffusionFarads, "diffusion capacitance");
                Equal(bias.Charge.TotalFarads, charge.TotalFarads, "total capacitance");
                if (bias.Charge.ForwardContinuationUsed != charge.ForwardContinuationUsed)
                    throw new InvalidOperationException("Charge continuation branch identity changed.");
                var audit = DiodeChargeAudit.Run(spec, bias.JunctionVolts, bias.SaturationAmperes, bias.Nvt, Request.DerivativeStepVolts);
                if (!audit.AgreementMet || !bias.DerivativeAudit.AgreementMet || audit.Scheme != bias.DerivativeAudit.Scheme ||
                    audit.Trials.Count != bias.DerivativeAudit.Trials.Count)
                    throw new InvalidOperationException("Diode charge derivative agreement/coverage changed.");
                Equal(bias.DerivativeAudit.StepVolts, audit.StepVolts, "derivative step");
                Equal(bias.Charge.JunctionVolts, charge.JunctionVolts, "charge coordinate");
                Equal(bias.Charge.DepletionSlopeFaradsPerVolt, charge.DepletionSlopeFaradsPerVolt, "depletion slope");
                Equal(bias.DerivativeAudit.FullStepFarads, audit.FullStepFarads, "full derivative");
                Equal(bias.DerivativeAudit.HalfStepFarads, audit.HalfStepFarads, "half derivative");
                Equal(bias.DerivativeAudit.AnalyticFarads, audit.AnalyticFarads, "analytic derivative");
                Equal(bias.DerivativeAudit.MaximumRelativeDisagreement, audit.MaximumRelativeDisagreement, "derivative disagreement");
                for (int trial = 0; trial < audit.Trials.Count; trial++)
                {
                    Equal(bias.DerivativeAudit.Trials[trial].OffsetVolts, audit.Trials[trial].OffsetVolts, "trial offset");
                    Equal(bias.DerivativeAudit.Trials[trial].Coulombs, audit.Trials[trial].Coulombs, "trial charge");
                    Equal(bias.DerivativeAudit.Trials[trial].Farads, audit.Trials[trial].Farads, "trial capacitance");
                }
                double expectedG = bias.JunctionConductanceSiemens / (1 + bias.SeriesOhms * bias.JunctionConductanceSiemens);
                double scale = Math.Max(Math.Abs(expectedG), Math.Abs(bias.TerminalConductanceSiemens));
                if (scale > 0 && Math.Abs(expectedG - bias.TerminalConductanceSiemens) / scale > 1e-8)
                    throw new InvalidOperationException("Charge junction no longer matches common DC tangent.");
            }
            var frequencies = Request.Band.Frequencies();
            bool allExcursions = true;
            for (int f = 0; f < Points.Count; f++)
            {
                cancellation.ThrowIfCancellationRequested();
                var point = Points[f];
                Equal(point.ConductionOnlyOutput, point.ConductionOnlyOutput, "baseline output");
                Equal(point.ChargeEnabledOutput, point.ChargeEnabledOutput, "charge output");
                Equal(point.FrequencyHz, frequencies[f], "frequency");
                Equal(point.ComplexChangeVolts, (point.ChargeEnabledOutput - point.ConductionOnlyOutput).Magnitude, "complex response delta");
                if (!double.IsFinite(point.MaximumRelativeMnaResidual) || point.MaximumRelativeMnaResidual < 0 || point.MaximumRelativeMnaResidual > 1e-8 ||
                    point.Diodes.Count != Biases.Count)
                    throw new InvalidOperationException("Charge AC MNA residual/branch coverage invalid.");
                double? relative = point.ConductionOnlyOutput.Magnitude > Request.Band.PhaseFloorVolts ?
                    (double?)(100 * point.ComplexChangeVolts / point.ConductionOnlyOutput.Magnitude) : null;
                if (relative != point.RelativeComplexChangePercent)
                    throw new InvalidOperationException("Charge AC relative comparison definedness/value changed.");
                bool phaseDefined = point.ConductionOnlyOutput.Magnitude > Request.Band.PhaseFloorVolts &&
                    point.ChargeEnabledOutput.Magnitude > Request.Band.PhaseFloorVolts;
                if (point.PrincipalPhaseChangeDegrees.HasValue != phaseDefined)
                    throw new InvalidOperationException("Charge AC phase floor semantics changed.");
                if (phaseDefined)
                {
                    double angle = Math.Atan2(point.ChargeEnabledOutput.Imaginary, point.ChargeEnabledOutput.Real) -
                        Math.Atan2(point.ConductionOnlyOutput.Imaginary, point.ConductionOnlyOutput.Real);
                    if (angle > Math.PI) angle -= 2 * Math.PI;
                    if (angle <= -Math.PI) angle += 2 * Math.PI;
                    Equal(point.PrincipalPhaseChangeDegrees.Value, angle * 180 / Math.PI, "principal phase difference");
                }
                bool met = true;
                for (int i = 0; i < Biases.Count; i++)
                {
                    var a = point.Diodes[i];
                    var b = DiodeChargeAc.DiodePoint(Biases[i], Request.Specifications[i], point.FrequencyHz,
                        a.TerminalVoltagePeak, a.JunctionVoltagePeak, Request.MaximumJunctionPeakVolts);
                    if (a.Owner != b.Owner || a.WithinPeakBudget != b.WithinPeakBudget || a.WithinDeclaredBiasWindow != b.WithinDeclaredBiasWindow || a.WithinConductionBiasWindow != b.WithinConductionBiasWindow)
                        throw new InvalidOperationException("Charge AC branch identity/excursion flags changed.");
                    Equal(a.TerminalCurrentPeak, b.TerminalCurrentPeak, "branch current");
                    Equal(a.JunctionConductionCurrentPeak, b.JunctionConductionCurrentPeak, "conduction current");
                    Equal(a.JunctionChargeCurrentPeak, b.JunctionChargeCurrentPeak, "displacement current");
                    Equal(a.ChargePeakCoulombs, b.ChargePeakCoulombs, "incremental charge");
                    Equal(a.TerminalAdmittanceSiemens, b.TerminalAdmittanceSiemens, "terminal admittance");
                    Equal(a.SeriesAverageWatts, b.SeriesAverageWatts, "series power");
                    Equal(a.JunctionAverageWatts, b.JunctionAverageWatts, "junction power");
                    Equal(a.CapacitiveReactiveVars, b.CapacitiveReactiveVars, "capacitive reactive power");
                    Equal(a.AverageSmallSignalWatts, b.AverageSmallSignalWatts, "terminal real power");
                    Equal(a.RelativeCurrentClosure, b.RelativeCurrentClosure, "current closure");
                    Equal(a.RelativePowerClosure, b.RelativePowerClosure, "power closure");
                    met &= a.WithinPeakBudget && a.WithinDeclaredBiasWindow && a.WithinConductionBiasWindow;
                }
                if (met != point.AllExcursionChecksMet)
                    throw new InvalidOperationException("Charge AC frequency excursion summary changed.");
                allExcursions &= met;
            }
            if (allExcursions != AllExcursionChecksMet)
                throw new InvalidOperationException("Charge AC complete excursion summary changed.");
            var extrema = DiodeChargeAc.Extrema(Points, Biases);
            if (extrema.Count != Extrema.Count)
                throw new InvalidOperationException("Charge admittance extrema coverage changed.");
            for (int i = 0; i < extrema.Count; i++)
            {
                if (extrema[i].Owner != Extrema[i].Owner)
                    throw new InvalidOperationException("Charge admittance extremum identity changed.");
                Equal(Extrema[i].MaximumMagnitudeSiemens, extrema[i].MaximumMagnitudeSiemens, "sampled admittance maximum");
                Equal(Extrema[i].FrequencyHz, extrema[i].FrequencyHz, "sampled maximum frequency");
                Equal(Extrema[i].MinimumRealSiemens, extrema[i].MinimumRealSiemens, "sampled real admittance minimum");
                Equal(Extrema[i].MaximumJunctionPeakVolts, extrema[i].MaximumJunctionPeakVolts, "sampled junction peak");
            }
        }
    }
}
