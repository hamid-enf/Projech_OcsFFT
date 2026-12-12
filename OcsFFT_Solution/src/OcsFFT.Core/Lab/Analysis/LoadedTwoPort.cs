using System;
using System.Collections.Generic;
using System.Numerics;
using System.Threading;
namespace Enf.OcsFFT.Core.Lab.Solver
{
    public sealed class TwoPortTermination
    {
        public double ResistanceOhms { get; }
        public double SeriesInductanceHenries { get; }
        public double SeriesCapacitanceFarads { get; }
        public TwoPortTermination(double resistance, double inductance = 0, double capacitance = 0)
        {
            if (!double.IsFinite(resistance) || resistance <= 0 || resistance > 1e12 ||
                !double.IsFinite(inductance) || inductance < 0 || inductance > 1e6 ||
                !double.IsFinite(capacitance) || capacitance < 0 || capacitance > 1e6)
                throw new ArgumentException("Termination requires positive R <=1e12 ohm and finite nonnegative series L/C <=1e6 SI; C=0 omits the capacitor.");
            ResistanceOhms = resistance;
            SeriesInductanceHenries = inductance;
            SeriesCapacitanceFarads = capacitance;
        }
        public Complex AtFrequency(double frequency)
        {
            if (!double.IsFinite(frequency) || frequency <= 0)
                throw new ArgumentException("Termination frequency must be positive and finite.");
            double omega = 2 * Math.PI * frequency;
            double inductive = SeriesInductanceHenries == 0 ? 0 : omega * SeriesInductanceHenries;
            double capacitive = SeriesCapacitanceFarads == 0 ? 0 : 1 / (omega * SeriesCapacitanceFarads);
            if (!double.IsFinite(omega) || !double.IsFinite(inductive) || !double.IsFinite(capacitive) ||
                SeriesCapacitanceFarads > 0 && capacitive == 0)
                throw new ArgumentException("Termination reactance exceeds supported finite arithmetic.");
            return new Complex(ResistanceOhms, inductive - capacitive);
        }
    }
    public sealed class LoadedTwoPortPoint
    {
        public double FrequencyHz { get; internal set; }
        public string Failure { get; internal set; }
        public Complex SourceImpedance { get; internal set; }
        public Complex LoadImpedance { get; internal set; }
        public Complex InputCurrent { get; internal set; }
        public Complex OutputCurrentIntoNetwork { get; internal set; }
        public Complex InputVoltage { get; internal set; }
        public Complex LoadVoltage { get; internal set; }
        public Complex? LoadedInputImpedance { get; internal set; }
        public Complex? InputReflection { get; internal set; }
        public Complex SourceReflection { get; internal set; }
        public Complex LoadReflection { get; internal set; }
        public double AvailableSourceWatts { get; internal set; }
        public double SourceResistanceWatts { get; internal set; }
        public double IdealSourceDeliveredWatts { get; internal set; }
        public double InputDeliveredWatts { get; internal set; }
        public double LoadWatts { get; internal set; }
        public double NetworkAbsorbedWatts { get; internal set; }
        public double SourceReactanceVars { get; internal set; }
        public double LoadVars { get; internal set; }
        public double NetworkAbsorbedVars { get; internal set; }
        public double IdealSourceDeliveredVars { get; internal set; }
        public double RelativeReactiveClosureResidual { get; internal set; }
        public double NormalizedInfinityConditionEstimate { get; internal set; }
        public double TransducerGain { get; internal set; }
        public double? TransducerGainDb { get; internal set; }
        public double? OperatingPowerGain { get; internal set; }
        public double NormalizedDeterminantMagnitude { get; internal set; }
        public double MaximumRelativeEquationResidual { get; internal set; }
        public double RelativePowerClosureResidual { get; internal set; }
    }
    public sealed partial class LoadedTwoPortReport
    {
        public AcTwoPortSweepReport Original { get; internal set; }
        public TwoPortTermination Source { get; internal set; }
        public TwoPortTermination Load { get; internal set; }
        public IReadOnlyList<LoadedTwoPortPoint> Points { get; internal set; }
        public int Refused { get; internal set; }
        public double? MaximumTransducerGain { get; internal set; }
        public double? MaximumGainFrequencyHz { get; internal set; }
        public double MaximumEquationResidual { get; internal set; }
        public double MaximumPowerClosureResidual { get; internal set; }
    }
    public static class LoadedTwoPort
    {
        private static Complex Check(Complex value)
        {
            if (!double.IsFinite(value.Real) || !double.IsFinite(value.Imaginary) || !double.IsFinite(value.Magnitude))
                throw new ArgumentException("Loaded two-port complex arithmetic exceeds finite support.");
            return value;
        }
        private static double CheckReal(double value)
        {
            if (!double.IsFinite(value))
                throw new ArgumentException("Loaded two-port power arithmetic exceeds finite support.");
            return value;
        }
        private static double Power(Complex voltage, Complex current)
        {
            return Check(Check(voltage) * Complex.Conjugate(Check(current))).Real;
        }
        private static double SquareMagnitude(Complex value)
        {
            double magnitude = Check(value).Magnitude;
            return CheckReal(magnitude * magnitude);
        }
        private static Complex Reflection(Complex impedance, double reference)
        {
            if (!double.IsFinite(reference) || reference <= 0)
                throw new ArgumentException("Reflection requires a finite positive real reference resistance.");
            var denominator = Check(impedance + reference);
            double scale = Math.Max(impedance.Magnitude, reference);
            if (denominator.Magnitude <= 1e-12 * scale)
                throw new ArgumentException("Input reflection denominator is numerically singular.");
            return Check((impedance - reference) / denominator);
        }
        private static double EquationResidual(Complex a, Complex x, Complex b, Complex y, Complex rhs)
        {
            var ax = Check(a * x);
            var by = Check(b * y);
            var residual = Check(ax + by - rhs);
            double scale = CheckReal(ax.Magnitude + by.Magnitude + rhs.Magnitude);
            return scale > 0 ? residual.Magnitude / scale : 0;
        }
        public static LoadedTwoPortPoint AtFrequency(AcTwoPortReport network,
            TwoPortTermination source, TwoPortTermination load)
        {
            if (network == null || source == null || load == null || network.Port1 == null || network.Port2 == null)
                throw new ArgumentException("Loaded two-port needs a solved Z matrix, port references and source/load models.");
            var zs = source.AtFrequency(network.FrequencyHz);
            var zl = load.AtFrequency(network.FrequencyHz);
            var z11 = Check(network.Z11);
            var z12 = Check(network.Z12);
            var z21 = Check(network.Z21);
            var z22 = Check(network.Z22);
            var a = Check(z11 + zs);
            var b = z12;
            var c = z21;
            var d = Check(z22 + zl);
            double scale = Math.Max(Math.Max(a.Magnitude, b.Magnitude), Math.Max(c.Magnitude, d.Magnitude));
            if (scale == 0 || !double.IsFinite(scale))
                throw new ArgumentException("Loaded two-port system has no finite matrix scale.");
            var an = a / scale;
            var bn = b / scale;
            var cn = c / scale;
            var dn = d / scale;
            var determinant = Check(an * dn - bn * cn);
            if (determinant.Magnitude <= 1e-12)
                throw new ArgumentException("Loaded system is singular or near singular at normalized determinant <=1e-12; no unstable division is published.");
            double matrixNorm = Math.Max(an.Magnitude + bn.Magnitude, cn.Magnitude + dn.Magnitude);
            double inverseNumeratorNorm = Math.Max(dn.Magnitude + bn.Magnitude, cn.Magnitude + an.Magnitude);
            double condition = CheckReal(matrixNorm * inverseNumeratorNorm / determinant.Magnitude);
            // One volt RMS open-circuit Thevenin voltage. Both port currents enter the network.
            var i1 = Check((dn / determinant) / scale);
            var i2 = Check((-cn / determinant) / scale);
            var v1 = Check(z11 * i1 + z12 * i2);
            var v2 = Check(z21 * i1 + z22 * i2);
            var loadVoltage = Check(-zl * i2);
            double residual = Math.Max(EquationResidual(a, i1, b, i2, Complex.One),
                EquationResidual(c, i1, d, i2, Complex.Zero));
            double loadClosureScale = CheckReal(v2.Magnitude + loadVoltage.Magnitude);
            double loadClosure = loadClosureScale > 0 ? (v2 - loadVoltage).Magnitude / loadClosureScale : 0;
            residual = Math.Max(residual, loadClosure);
            if (!double.IsFinite(residual) || residual > 1e-8)
                throw new ArgumentException("Loaded two-port equation residual exceeds 1e-8.");
            double inputPower = Power(v1, i1);
            double loadPower = CheckReal(SquareMagnitude(i2) * load.ResistanceOhms);
            double sourceLoss = CheckReal(SquareMagnitude(i1) * source.ResistanceOhms);
            double idealSourcePower = i1.Real;
            double networkPower = CheckReal(inputPower + Power(v2, i2));
            double closure = CheckReal(idealSourcePower - sourceLoss - networkPower - loadPower);
            double powerScale = CheckReal(Math.Abs(idealSourcePower) + sourceLoss + Math.Abs(networkPower) + loadPower);
            double powerResidual = powerScale > 0 ? Math.Abs(closure) / powerScale : 0;
            if (powerResidual > 1e-8)
                throw new ArgumentException("Loaded two-port real-power closure exceeds 1e-8.");
            double sourceVars = CheckReal(SquareMagnitude(i1) * zs.Imaginary);
            double loadVars = CheckReal(SquareMagnitude(i2) * zl.Imaginary);
            double networkVars = CheckReal(Check(v1 * Complex.Conjugate(i1) + v2 * Complex.Conjugate(i2)).Imaginary);
            double idealVars = -i1.Imaginary;
            double reactiveClosure = CheckReal(idealVars - sourceVars - networkVars - loadVars);
            double reactiveScale = CheckReal(Math.Abs(idealVars) + Math.Abs(sourceVars) + Math.Abs(networkVars) + Math.Abs(loadVars));
            double totalPowerScale = CheckReal(reactiveScale + powerScale);
            double reactiveResidual = totalPowerScale > 0 ? Math.Abs(reactiveClosure) / totalPowerScale : 0;
            if (reactiveResidual > 1e-8)
                throw new ArgumentException("Loaded two-port reactive-power closure exceeds 1e-8.");
            double available = CheckReal(.25 / source.ResistanceOhms);
            double gain = CheckReal(loadPower / available);
            Complex? zin = i1.Magnitude > 0 ? Check(v1 / i1) : (Complex?)null;
            Complex? reflection = null;
            if (zin.HasValue)
            {
                var denominator = Check(zin.Value + network.Port1.ReferenceOhms);
                if (denominator.Magnitude > 1e-12 * Math.Max(zin.Value.Magnitude, network.Port1.ReferenceOhms))
                    reflection = Reflection(zin.Value, network.Port1.ReferenceOhms);
            }
            return new LoadedTwoPortPoint
            {
                FrequencyHz = network.FrequencyHz,
                SourceImpedance = zs,
                LoadImpedance = zl,
                InputCurrent = i1,
                OutputCurrentIntoNetwork = i2,
                InputVoltage = v1,
                LoadVoltage = loadVoltage,
                LoadedInputImpedance = zin,
                InputReflection = reflection,
                SourceReflection = Reflection(zs, network.Port1.ReferenceOhms),
                LoadReflection = Reflection(zl, network.Port2.ReferenceOhms),
                AvailableSourceWatts = available,
                SourceResistanceWatts = sourceLoss,
                IdealSourceDeliveredWatts = idealSourcePower,
                InputDeliveredWatts = inputPower,
                LoadWatts = loadPower,
                NetworkAbsorbedWatts = networkPower,
                SourceReactanceVars = sourceVars,
                LoadVars = loadVars,
                NetworkAbsorbedVars = networkVars,
                IdealSourceDeliveredVars = idealVars,
                RelativeReactiveClosureResidual = reactiveResidual,
                NormalizedInfinityConditionEstimate = condition,
                TransducerGain = gain,
                TransducerGainDb = gain > 0 ? 10 * Math.Log10(gain) : (double?)null,
                OperatingPowerGain = inputPower > 0 ? CheckReal(loadPower / inputPower) : (double?)null,
                NormalizedDeterminantMagnitude = determinant.Magnitude,
                MaximumRelativeEquationResidual = residual,
                RelativePowerClosureResidual = powerResidual
            };
        }
        public static LoadedTwoPortReport Run(AcTwoPortSweepReport sweep, TwoPortTermination source,
            TwoPortTermination load, CancellationToken cancellation = default(CancellationToken))
        {
            if (sweep == null || sweep.Points == null || sweep.Points.Count < 2 || sweep.Points.Count > 513 ||
                source == null || load == null || sweep.Port1 == null || sweep.Port2 == null)
                throw new ArgumentException("Loading requires a bounded existing two-port sweep and explicit terminations.");
            cancellation.ThrowIfCancellationRequested();
            var report = new LoadedTwoPortReport { Original = sweep, Source = source, Load = load };
            var points = new List<LoadedTwoPortPoint>();
            double previous = 0;
            foreach (var point in sweep.Points)
            {
                cancellation.ThrowIfCancellationRequested();
                if (point == null || !double.IsFinite(point.FrequencyHz) || point.FrequencyHz <= previous)
                    throw new ArgumentException("Loaded sweep frequencies must be ordered positive finite values.");
                previous = point.FrequencyHz;
                LoadedTwoPortPoint row;
                try
                {
                    if (!string.IsNullOrEmpty(point.Failure) || point.Network == null)
                        throw new ArgumentException("Original two-port solve unavailable: " + point.Failure);
                    if (point.Network.FrequencyHz != point.FrequencyHz ||
                        point.Network.Port1 == null || point.Network.Port2 == null ||
                        point.Network.Port1.Positive != sweep.Port1.Positive || point.Network.Port1.Negative != sweep.Port1.Negative ||
                        point.Network.Port2.Positive != sweep.Port2.Positive || point.Network.Port2.Negative != sweep.Port2.Negative ||
                        point.Network.Port1.ReferenceOhms != sweep.Port1.ReferenceOhms || point.Network.Port2.ReferenceOhms != sweep.Port2.ReferenceOhms)
                        throw new ArgumentException("Original sweep row does not match its frequency/port observation.");
                    row = AtFrequency(point.Network, source, load);
                    if (!report.MaximumTransducerGain.HasValue || row.TransducerGain > report.MaximumTransducerGain.Value)
                    {
                        report.MaximumTransducerGain = row.TransducerGain;
                        report.MaximumGainFrequencyHz = row.FrequencyHz;
                    }
                    report.MaximumEquationResidual = Math.Max(report.MaximumEquationResidual, row.MaximumRelativeEquationResidual);
                    report.MaximumPowerClosureResidual = Math.Max(report.MaximumPowerClosureResidual, row.RelativePowerClosureResidual);
                }
                catch (ArgumentException ex)
                {
                    row = new LoadedTwoPortPoint { FrequencyHz = point.FrequencyHz, Failure = ex.Message };
                    report.Refused++;
                }
                points.Add(row);
            }
            cancellation.ThrowIfCancellationRequested();
            report.Points = points.AsReadOnly();
            return report;
        }
    }
}
