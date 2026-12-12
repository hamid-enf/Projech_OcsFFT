using System;
using Enf.OcsFFT.Core.Lab.Domain;
namespace Enf.OcsFFT.Core.Lab.Solver
{
    public sealed class DiodeChargeSpecification
    {
        public ComponentInstanceId Owner { get; }
        public double ZeroBiasFarads { get; }
        public double JunctionPotentialVolts { get; }
        public double GradingCoefficient { get; }
        public double ForwardContinuationFraction { get; }
        public double TransitSeconds { get; }
        public double MinimumJunctionVolts { get; }
        public double MaximumJunctionVolts { get; }
        public double MaximumFrequencyHz { get; }
        public string Basis { get; }
        public DiodeChargeSpecification(ComponentInstanceId owner, double zeroBiasFarads, double junctionPotential,
            double grading, double forwardFraction, double transitSeconds, double minimumVoltage, double maximumVoltage,
            double maximumFrequency, string basis)
        {
            if (owner.IsEmpty || !double.IsFinite(zeroBiasFarads) || zeroBiasFarads < 0 || zeroBiasFarads > 1 ||
                !double.IsFinite(junctionPotential) || junctionPotential <= 0 || junctionPotential > 1e6 ||
                !double.IsFinite(grading) || grading < 0 || grading > .99 ||
                !double.IsFinite(forwardFraction) || forwardFraction < 0 || forwardFraction > .95 ||
                !double.IsFinite(transitSeconds) || transitSeconds < 0 || transitSeconds > 1e3 ||
                zeroBiasFarads == 0 && transitSeconds == 0)
                throw new ArgumentException("Diode charge requires explicit nonzero Cj0 or transit time, positive Vj, M in [0,.99], FC in [0,.95] and bounded finite SI coefficients.");
            if (!double.IsFinite(minimumVoltage) || !double.IsFinite(maximumVoltage) || minimumVoltage >= maximumVoltage ||
                Math.Abs(minimumVoltage) > 1e6 || Math.Abs(maximumVoltage) > 1e6 ||
                !double.IsFinite(maximumFrequency) || maximumFrequency <= 0 ||
                string.IsNullOrWhiteSpace(basis) || basis.Length > 1024)
                throw new ArgumentException("Diode charge needs ordered explicit junction-voltage bounds, positive frequency ceiling and attributed model basis.");
            Owner = owner;
            ZeroBiasFarads = zeroBiasFarads;
            JunctionPotentialVolts = junctionPotential;
            GradingCoefficient = grading;
            ForwardContinuationFraction = forwardFraction;
            TransitSeconds = transitSeconds;
            MinimumJunctionVolts = minimumVoltage;
            MaximumJunctionVolts = maximumVoltage;
            MaximumFrequencyHz = maximumFrequency;
            Basis = basis.Trim();
        }
        public double ForwardContinuationVolts => ForwardContinuationFraction * JunctionPotentialVolts;
        private static double Finite(double value)
        {
            if (!double.IsFinite(value))
                throw new ArgumentException("Diode constitutive charge arithmetic exceeds finite support.");
            return value;
        }
        internal static double Expm1(double x)
        {
            if (Math.Abs(x) >= 1e-4)
                return Finite(Math.Exp(x) - 1);
            double sum = x;
            double term = x;
            for (int i = 2; i <= 12; i++)
            {
                term *= x / i;
                sum += term;
            }
            return Finite(sum);
        }
        private static double Log1p(double x)
        {
            if (x <= -1)
                throw new ArgumentException("Depletion logarithm lies outside physical branch; forward continuation required.");
            if (Math.Abs(x) >= 1e-4)
                return Math.Log(1 + x);
            double sum = 0;
            double power = x;
            for (int i = 1; i <= 12; i++)
            {
                sum += (i % 2 == 1 ? 1 : -1) * power / i;
                power *= x;
            }
            return Finite(sum);
        }
        private DiodeChargeValue Depletion(double voltage)
        {
            double clipped = Math.Min(voltage, ForwardContinuationVolts);
            double log = Log1p(-clipped / JunctionPotentialVolts);
            double capacitance = ZeroBiasFarads * Math.Exp(-GradingCoefficient * log);
            double charge = -ZeroBiasFarads * JunctionPotentialVolts * Expm1((1 - GradingCoefficient) * log) / (1 - GradingCoefficient);
            double slope = capacitance * GradingCoefficient / (JunctionPotentialVolts - clipped);
            if (voltage > ForwardContinuationVolts)
            {
                double delta = voltage - ForwardContinuationVolts;
                charge += capacitance * delta + .5 * slope * delta * delta;
                capacitance += slope * delta;
            }
            return new DiodeChargeValue
            {
                JunctionVolts = voltage,
                DepletionCoulombs = Finite(charge),
                DepletionFarads = Finite(capacitance),
                DepletionSlopeFaradsPerVolt = Finite(slope),
                ForwardContinuationUsed = voltage > ForwardContinuationVolts
            };
        }
        public DiodeChargeValue AtJunction(double voltage, double saturationAmperes, double nvt)
        {
            if (!double.IsFinite(voltage) || voltage < MinimumJunctionVolts || voltage > MaximumJunctionVolts ||
                !double.IsFinite(saturationAmperes) || saturationAmperes <= 0 || !double.IsFinite(nvt) || nvt <= 0)
                throw new ArgumentException("Charge evaluation requires junction voltage inside declared bounds, positive Is(T) and nVt.");
            var value = Depletion(voltage);
            if (TransitSeconds > 0)
            {
                double exponent = voltage / nvt;
                double forward = saturationAmperes * Math.Exp(exponent);
                value.DiffusionCoulombs = Finite(TransitSeconds * saturationAmperes * Expm1(exponent));
                value.DiffusionFarads = Finite(TransitSeconds * forward / nvt);
            }
            value.TotalCoulombs = Finite(value.DepletionCoulombs + value.DiffusionCoulombs);
            value.TotalFarads = Finite(value.DepletionFarads + value.DiffusionFarads);
            if (value.TotalFarads < 0)
                throw new ArgumentException("Negative differential charge is not supported by this passive junction model.");
            return value;
        }
    }
    public sealed class DiodeChargeValue
    {
        public double JunctionVolts { get; internal set; }
        public double DepletionCoulombs { get; internal set; }
        public double DiffusionCoulombs { get; internal set; }
        public double TotalCoulombs { get; internal set; }
        public double DepletionFarads { get; internal set; }
        public double DiffusionFarads { get; internal set; }
        public double TotalFarads { get; internal set; }
        public double DepletionSlopeFaradsPerVolt { get; internal set; }
        public bool ForwardContinuationUsed { get; internal set; }
    }
}
