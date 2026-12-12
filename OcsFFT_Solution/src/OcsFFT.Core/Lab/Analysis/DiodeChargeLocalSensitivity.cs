using System;
using System.Numerics;
namespace Enf.OcsFFT.Core.Lab.Solver
{
    public sealed class DiodeChargeLocalSensitivity
    {
        public double FrequencyHz { get; private set; }
        public Complex TerminalAdmittance { get; private set; }
        public Complex PerFarad { get; private set; }
        public Complex PerJunctionSiemens { get; private set; }
        public Complex PerSeriesOhm { get; private set; }
        public Complex PerCj0Farad { get; private set; }
        public Complex PerTransitSecond { get; private set; }
        public Complex CapacitanceNormalizedSensitivity { get; private set; }
        public Complex ConductanceNormalizedSensitivity { get; private set; }
        public Complex SeriesNormalizedSensitivity { get; private set; }
        public double CapacitanceMagnitudeElasticity { get; private set; }
        public double ConductanceMagnitudeElasticity { get; private set; }
        public double SeriesMagnitudeElasticity { get; private set; }
        public double CapacitancePhaseRadiansPerFraction { get; private set; }
        public double ConductancePhaseRadiansPerFraction { get; private set; }
        public double SeriesPhaseRadiansPerFraction { get; private set; }
        public string Qualification => "Local terminal constitutive sensitivity at FIXED junction DC bias and fixed coefficients. Not whole-circuit sensitivity: Rs/g/model changes generally require a new DC solve. No uncertainty distribution or calibration inferred.";
        private DiodeChargeLocalSensitivity()
        {
        }
        private static Complex F(Complex value)
        {
            return ThermalComplexSystem.Finite(value);
        }
        public static DiodeChargeLocalSensitivity At(DiodeChargeBias bias, DiodeChargeSpecification specification, double frequency)
        {
            if (bias == null || specification == null || bias.Owner != specification.Owner || bias.Charge == null ||
                !double.IsFinite(frequency) || frequency <= 0 || frequency > specification.MaximumFrequencyHz ||
                !double.IsFinite(bias.SeriesOhms) || bias.SeriesOhms < 0 ||
                !double.IsFinite(bias.JunctionConductanceSiemens) || bias.JunctionConductanceSiemens <= 0 ||
                !double.IsFinite(bias.Charge.TotalFarads) || bias.Charge.TotalFarads < 0)
                throw new ArgumentException("Local charge sensitivity requires matched accepted bias, positive g and frequency inside declared ceiling.");
            double omega = ElectrothermalMapCircuit.Finite(2 * Math.PI * frequency, "sensitivity angular frequency");
            var junction = F(new Complex(bias.JunctionConductanceSiemens, omega * bias.Charge.TotalFarads));
            var denominator = F(1 + bias.SeriesOhms * junction);
            var reciprocalSquared = F(1 / (denominator * denominator));
            var y = F(junction / denominator);
            if (y.Magnitude == 0)
                throw new ArgumentException("Terminal sensitivity cannot be normalized at zero admittance.");
            var dc = F(Complex.ImaginaryOne * omega * reciprocalSquared);
            var dg = reciprocalSquared;
            var dr = F(-junction * junction * reciprocalSquared);
            // Cj0 is an independent multiplier even at zero Cj0. Evaluate a
            // unit-Cj0 depletion law instead of dividing by a zero coefficient.
            var unit = new DiodeChargeSpecification(specification.Owner, 1, specification.JunctionPotentialVolts,
                specification.GradingCoefficient, specification.ForwardContinuationFraction, 0,
                specification.MinimumJunctionVolts, specification.MaximumJunctionVolts,
                specification.MaximumFrequencyHz, "Unit depletion shape for fixed-bias analytic derivative");
            double cjShape = unit.AtJunction(bias.JunctionVolts, bias.SaturationAmperes, bias.Nvt).DepletionFarads;
            double diffusionShape = ElectrothermalMapCircuit.Finite(bias.SaturationAmperes * Math.Exp(bias.JunctionVolts / bias.Nvt) / bias.Nvt,
                "transit charge derivative shape");
            var nc = F(dc * bias.Charge.TotalFarads / y);
            var ng = F(dg * bias.JunctionConductanceSiemens / y);
            var nr = F(dr * bias.SeriesOhms / y);
            return new DiodeChargeLocalSensitivity
            {
                FrequencyHz = frequency,
                TerminalAdmittance = y,
                PerFarad = dc,
                PerJunctionSiemens = dg,
                PerSeriesOhm = dr,
                PerCj0Farad = F(dc * cjShape),
                PerTransitSecond = F(dc * diffusionShape),
                CapacitanceNormalizedSensitivity = nc,
                ConductanceNormalizedSensitivity = ng,
                SeriesNormalizedSensitivity = nr,
                CapacitanceMagnitudeElasticity = nc.Real,
                ConductanceMagnitudeElasticity = ng.Real,
                SeriesMagnitudeElasticity = nr.Real,
                CapacitancePhaseRadiansPerFraction = nc.Imaginary,
                ConductancePhaseRadiansPerFraction = ng.Imaginary,
                SeriesPhaseRadiansPerFraction = nr.Imaginary
            };
        }
        public void CheckDifferentialIdentity(DiodeChargeBias bias, double stepFraction)
        {
            if (bias == null || !double.IsFinite(stepFraction) || stepFraction < 1e-7 || stepFraction > 1e-3)
                throw new ArgumentException("Sensitivity audit fraction must be 1e-7..1e-3.");
            double omega = 2 * Math.PI * FrequencyHz;
            Func<double, double, double, Complex> y = (g, c, r) =>
            {
                var junction = new Complex(g, omega * c);
                return F(junction / (1 + r * junction));
            };
            double h = bias.JunctionConductanceSiemens * stepFraction;
            if (h <= 0 || bias.JunctionConductanceSiemens + h == bias.JunctionConductanceSiemens)
                throw new ArgumentException("Conductance perturbation indistinct.");
            var numeric = F((y(bias.JunctionConductanceSiemens + h, bias.Charge.TotalFarads, bias.SeriesOhms) -
                y(bias.JunctionConductanceSiemens - h, bias.Charge.TotalFarads, bias.SeriesOhms)) / (2 * h));
            Check(numeric, PerJunctionSiemens);
            if (bias.Charge.TotalFarads > 0)
            {
                h = bias.Charge.TotalFarads * stepFraction;
                if (h == 0 || bias.Charge.TotalFarads + h == bias.Charge.TotalFarads)
                    throw new ArgumentException("Capacitance perturbation indistinct.");
                numeric = F((y(bias.JunctionConductanceSiemens, bias.Charge.TotalFarads + h, bias.SeriesOhms) -
                    y(bias.JunctionConductanceSiemens, bias.Charge.TotalFarads - h, bias.SeriesOhms)) / (2 * h));
                Check(numeric, PerFarad);
            }
            if (bias.SeriesOhms > 0)
            {
                h = bias.SeriesOhms * stepFraction;
                numeric = F((y(bias.JunctionConductanceSiemens, bias.Charge.TotalFarads, bias.SeriesOhms + h) -
                    y(bias.JunctionConductanceSiemens, bias.Charge.TotalFarads, bias.SeriesOhms - h)) / (2 * h));
                Check(numeric, PerSeriesOhm);
            }
        }
        private static void Check(Complex numeric, Complex analytic)
        {
            double scale = Math.Max(numeric.Magnitude, analytic.Magnitude);
            if (scale == 0 ? numeric != analytic : (numeric - analytic).Magnitude / scale > 1e-4)
                throw new InvalidOperationException("Fixed-bias terminal charge sensitivity failed central-difference agreement.");
        }
    }
}
