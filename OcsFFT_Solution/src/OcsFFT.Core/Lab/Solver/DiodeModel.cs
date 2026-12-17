// =====================================================================
// ENF OcsFFT — Core / Lab/Solver/DiodeModel.cs
// ---------------------------------------------------------------------
// R297 Phase 1 step 5: a level-1 diode, with an analytic Jacobian and the
// limiting that makes Newton converge from a cold start.
//
// The Shockley law, and the numbers it needs:
//
//     I = Is·(exp(v / (n·Vt)) − 1)
//     Vt = k·T/q                     thermal voltage, DERIVED, never typed
//
// Vt is computed from k and q and the junction temperature, so a user who sets
// the lab to 0 °C gets 22.5 mV rather than a hard-coded 25.85 mV. Typing 26 mV
// is the single most common way a "physically accurate" simulator quietly stops
// being one.
//
// **The exponential overflow is the whole engineering problem here.** exp()
// overflows around v = 700·Vt, and Newton's first step from a cold start
// routinely *overshoots* into that region: the iteration proposes 0.9 V, the
// exponential returns infinity, and every subsequent step is NaN. Naively
// clamping the RESULT to a big number (the usual "exp limiter" hack) makes the
// iteration converge to a voltage that depends on the clamp rather than on the
// physics — a wrong answer with a clean bill of health.
//
// Two things are done instead, both standard and both honest:
//
//   1. `vcrit` — the voltage at which the conductance of the exponential part
//      equals the conductance of a resistance `n·Vt/Is` in parallel. Above it,
//      the exponential is *linearised* so the model stays finite and its
//      derivative stays consistent with its value. This is limiting the MODEL,
//      documented and reported, not clamping a number.
//   2. Newton damping keeps the trial voltage within a bounded number of
//      thermal voltages of the previous iterate, so the model is never asked a
//      question whose answer does not fit in a double.
//
// Both are recorded on the result so a run says which was used.
//
// Handbook: §12 (numerics), §18.4 (model tiers), §20.4 (errors name the object),
// §28 (no invented parameters).
// =====================================================================

using System;
using System.Globalization;
using Enf.OcsFFT.Core.Lab.Domain;

namespace Enf.OcsFFT.Core.Lab.Solver
{
    /// <summary>
    /// A pn junction. Immutable values, analytic derivative, validity range on
    /// temperature and on forward voltage.
    /// </summary>
    public sealed partial class DiodeModel
    {
        /// <summary>Boltzmann constant, J/K (exact by the 2019 SI).</summary>
        public const double Boltzmann = 1.380649e-23;
        /// <summary>Elementary charge, C (exact by the 2019 SI).</summary>
        public const double ElementaryCharge = 1.602176634e-19;

        /// <summary>Saturation current at the reference temperature.</summary>
        public ParameterSpec SaturationCurrent { get; }
        /// <summary>Emission coefficient n; 1.0 for an ideal junction.</summary>
        public ParameterSpec Emission { get; }
        /// <summary>Series resistance: a real diode has one, and at 4 mA a 10 Ω
        /// diode drops an extra 40 mV that a model without it cannot show.</summary>
        public ParameterSpec SeriesResistance { get; }
        /// <summary>Junction temperature the model is being evaluated at.</summary>
        public double TemperatureKelvin { get; }
        /// <summary>The temperature the saturation current was given at.</summary>
        public double ReferenceTemperatureKelvin { get; }

        public DiodeModel(ParameterSpec saturationCurrent, ParameterSpec emission,
                          ParameterSpec seriesResistance, double temperatureKelvin,
                          double referenceTemperatureKelvin = 300.0,JunctionExtension extension=null)
        {
            if(extension?.Rgb!=null)
                throw new ArgumentException("Four-terminal RGB cannot be evaluated as one diode; compile independent color/common branches first.");
            if (saturationCurrent == null)
                throw new ArgumentNullException(nameof(saturationCurrent));
            if (!(saturationCurrent.Typ > 0.0))
                throw new ArgumentException(
                    "saturation current must be positive; got "
                    + saturationCurrent.Typ.ToString("G6", CultureInfo.InvariantCulture));
            if (!(temperatureKelvin > 0.0) || double.IsInfinity(temperatureKelvin))
                throw new ArgumentException("temperature must be finite and above absolute zero");
            if (!(referenceTemperatureKelvin > 0.0) || double.IsInfinity(referenceTemperatureKelvin))
                throw new ArgumentException("reference temperature must be finite and above absolute zero");

            ParameterSpec actualEmission = emission ?? ParameterSpec.Exact("n", "", 1.0,
                new Provenance(SourceKind.GenericFamily, "ideal junction"));
            if (!(actualEmission.Typ > 0.0))
                throw new ArgumentException("diode emission coefficient n must be positive");
            if (seriesResistance != null && seriesResistance.Typ < 0.0)
                throw new ArgumentException("diode series resistance cannot be negative");

            if(extension?.Depletion!=null&&seriesResistance?.Typ!=0)
                throw new ArgumentException("Depletion terminal law requires explicit zero internal Rs; use an external resistor.");
            if(extension?.Diffusion!=null&&(seriesResistance==null||seriesResistance.Min!=0||seriesResistance.Max!=0))
                throw new ArgumentException("Diffusion charge requires explicit zero internal Rs; use an external series resistor.");
            if(extension?.Pin!=null&&(seriesResistance==null||seriesResistance.Min!=0||seriesResistance.Max!=0))
                throw new ArgumentException("PIN charge control requires explicit zero hidden diode Rs.");
            Extension=extension;
            Extension?.CheckTemperature(temperatureKelvin,referenceTemperatureKelvin);
            SaturationCurrent = saturationCurrent;
            Emission = actualEmission;
            SeriesResistance = seriesResistance;
            TemperatureKelvin = temperatureKelvin;
            ReferenceTemperatureKelvin = referenceTemperatureKelvin;

            // The model is immutable once constructed (every property is
            // get-only and ParameterSpec.Typ is get-only), so the three
            // transcendental quantities every junction evaluation needs are
            // computed once here instead of on every residual call.
            // ForwardJunctionCurrent used to rebuild CriticalVoltage — which
            // itself calls SaturationCurrentAt (Pow + Exp) — plus another
            // SaturationCurrentAt on EVERY Newton residual and EVERY one of
            // the up-to-60 line-search trials, on top of the Rs loop. Same
            // numbers, same order of operations, one evaluation each.
            _thermalVoltage = Boltzmann * TemperatureKelvin / ElementaryCharge;
            _nvt = Emission.Typ * _thermalVoltage;
            _isatAtModelTemperature = SaturationCurrentAt(TemperatureKelvin);
            _criticalVoltage = ComputeCriticalVoltage(_nvt,_isatAtModelTemperature);
            // Value and slope at vcrit are model constants too — the
            // above-critical continuation rebuilt them on every evaluation.
            _criticalExp = _criticalVoltage > 0.0 ? Math.Exp(_criticalVoltage / _nvt) : 0.0;
            _criticalCurrent = _isatAtModelTemperature * (_criticalExp - 1.0);
            _criticalConductance = _isatAtModelTemperature * _criticalExp / _nvt;
        }

        // Construction-time cache of the immutable model's hot quantities.
        // Assigned exactly once, at the end of the constructor, above.
        private readonly double _thermalVoltage;
        private readonly double _nvt;
        private readonly double _isatAtModelTemperature;
        private readonly double _criticalVoltage;
        private readonly double _criticalExp;
        private readonly double _criticalCurrent;
        private readonly double _criticalConductance;

        /// <summary>Thermal voltage at the junction temperature, in volts.</summary>
        public double ThermalVoltage => _thermalVoltage;

        /// <summary>Emission coefficient times thermal voltage — the scale of
        /// the exponential.</summary>
        public double Nvt => _nvt;

        /// <summary>
        /// The critical voltage: where the exponential's slope equals the
        /// slope of a resistor n·Vt/Is. Above this the model is linearised.
        /// vcrit = n·Vt·ln(n·Vt / (√2·Is)).
        /// </summary>
        public double CriticalVoltage => _criticalVoltage;

        private static double ComputeCriticalVoltage(double nvt,double isatAtModelTemperature)
        {
            double arg = nvt / (Math.Sqrt(2.0) * isatAtModelTemperature);
            if (arg <= 1.0) return 0.0;
            return nvt * Math.Log(arg);
        }

        /// <summary>
        /// Current through the junction for a voltage across it, at the given
        /// temperature. Above vcrit the exponential is continued as a straight
        /// line with the same value and slope, so the result is finite, the
        /// derivative is its true derivative, and both are continuous.
        /// </summary>
        /// <summary>
        /// Terminal current for the complete diode model. With Rs present the
        /// internal junction voltage is not the terminal voltage:
        ///
        ///     Vterminal = Vjunction + I * Rs
        ///     I = Is(T) * (exp(Vjunction / nVt) - 1)
        ///
        /// The scalar equation is monotone. A safeguarded Newton iteration
        /// solves it while maintaining a bracket; its derivative is analytic:
        /// dI/dVterminal = gjunction / (1 + Rs * gjunction).
        /// </summary>
        public double Current(double terminalVoltage, out double conductance)
        {
            if(Extension?.Pin!=null) throw new InvalidOperationException("PIN terminal current requires its independent accepted carrier state; scalar Shockley evaluation is not a fallback.");
            if(Extension!=null) return ExtendedCurrent(terminalVoltage,out conductance);
            double rs = SeriesResistance == null ? 0.0 : SeriesResistance.Typ;
            if (rs == 0.0)
                return JunctionCurrent(terminalVoltage, out conductance);

            // The unique zero-terminal-voltage root is exactly I=0 for the
            // bidirectional Shockley junction, including a finite series Rs.
            // Iterating from -Is leaves a tiny tolerance-sized current that
            // spuriously labels equilibrium as biased in downstream audits.
            // This is an exact-origin identity, not near-zero voltage snapping.
            if (terminalVoltage == 0.0)
            {
                JunctionCurrent(0.0, out double zeroJunctionConductance);
                conductance = zeroJunctionConductance / (1.0 + rs * zeroJunctionConductance);
                return 0.0;
            }

            double isat = _isatAtModelTemperature;

            // F(I) = Ij(Vterminal - I*Rs) - I is strictly decreasing.
            // These bounds place one point below and one above its unique root.
            double lower = -Math.Max(isat * 2.0, 1e-18);
            double upper = Math.Max(1e-12,
                (Math.Max(terminalVoltage, 0.0) + 1.0) / rs);

            double current = terminalVoltage > 0.0
                ? (terminalVoltage - 0.65) / rs
                : -isat;
            if (current < lower) current = lower;
            if (current > upper) current = upper;

            double junctionConductance = 0.0;
            bool converged = false;
            for (int iteration = 0; iteration < 64; iteration++)
            {
                double junctionVoltage = terminalVoltage - current * rs;
                double junctionCurrent = JunctionCurrent(junctionVoltage,
                    out junctionConductance);
                double residual = junctionCurrent - current;
                double tolerance = Math.Max(1e-18, Math.Abs(current) * 1e-12);
                if (Math.Abs(residual) <= tolerance)
                {
                    converged = true;
                    break;
                }

                if (residual > 0.0) lower = current;
                else upper = current;

                // Newton's derivative is -(1 + Rs*gj). If the trial leaves
                // the bracket, use bisection rather than losing the root.
                double candidate = current
                    + residual / (1.0 + rs * junctionConductance);
                if (double.IsNaN(candidate) || double.IsInfinity(candidate)
                    || candidate <= lower || candidate >= upper)
                    candidate = lower + (upper - lower) * 0.5;

                double step = candidate - current;
                current = candidate;
                if (Math.Abs(step) <= Math.Max(1e-18, Math.Abs(current) * 1e-12))
                {
                    converged = true;
                    break;
                }
            }

            double finalJunctionVoltage = terminalVoltage - current * rs;
            double finalJunctionCurrent = JunctionCurrent(finalJunctionVoltage,
                out junctionConductance);
            double finalResidual = Math.Abs(finalJunctionCurrent - current);
            if (!converged && finalResidual > Math.Max(1e-16, Math.Abs(current) * 1e-10))
                throw new InvalidOperationException(
                    "the diode series-resistance solve did not converge; terminal voltage="
                    + terminalVoltage.ToString("G6", CultureInfo.InvariantCulture)
                    + " V, Rs=" + rs.ToString("G6", CultureInfo.InvariantCulture)
                    + " ohm, residual=" + finalResidual.ToString("G6", CultureInfo.InvariantCulture)
                    + " A");

            conductance = junctionConductance / (1.0 + rs * junctionConductance);
            return current;
        }

        /// <summary>Shockley junction current with SPICE-style vcrit continuation.</summary>
        private double ForwardJunctionCurrent(double junctionVoltage, out double conductance)
        {
            double nvt = _nvt;
            double isat = _isatAtModelTemperature;
            double vcrit = _criticalVoltage;

            if (vcrit > 0.0 && junctionVoltage > vcrit)
            {
                // Value and slope at vcrit, carried forward linearly. All
                // three numbers are model constants (constructor cache); the
                // arithmetic below is bit-identical to the old per-call form.
                conductance = _criticalConductance;
                return _criticalCurrent + _criticalConductance * (junctionVoltage - vcrit);
            }

            // Below vcrit the exponent is bounded by construction.
            double e = Math.Exp(junctionVoltage / nvt);
            conductance = isat * e / nvt;
            return isat * (e - 1.0);
        }

        /// <summary>
        /// The temperature sensitivity of the saturation current, using the
        /// standard law Is(T) = Is(Tref)·(T/Tref)^(Xti/n)·exp(Eg·(1/Tref − 1/T)/nVt_k).
        ///
        /// Kept as a method rather than folded into <see cref="SaturationCurrent"/>
        /// so that the number actually used is reportable.
        /// </summary>
        public double SaturationCurrentAt(double temperatureKelvin, double xti = 3.0,
                                          double bandgapEv = 1.11)
        {
            if (!(temperatureKelvin > 0.0) || double.IsInfinity(temperatureKelvin))
                throw new ArgumentOutOfRangeException(nameof(temperatureKelvin),
                    "temperature must be finite and above absolute zero");
            if (temperatureKelvin == ReferenceTemperatureKelvin)
                return SaturationCurrent.Typ;
            double n = Emission.Typ;
            double kTq = Boltzmann * temperatureKelvin / ElementaryCharge;
            double kTqRef = Boltzmann * ReferenceTemperatureKelvin / ElementaryCharge;
            double ratio = temperatureKelvin / ReferenceTemperatureKelvin;
            return SaturationCurrent.Typ * Math.Pow(ratio, xti / n)
                 * Math.Exp(-bandgapEv / (n * kTq) + bandgapEv / (n * kTqRef));
        }

        /// <summary>
        /// Applies only an explicitly declared terminal-voltage window. A bare
        /// Shockley model has no avalanche-breakdown voltage parameter: using
        /// an arbitrary multiple of thermal voltage as a reverse limit both
        /// invents a device rating and rejects ordinary reverse leakage during
        /// rectifier cycles. Avalanche behavior is represented only by an
        /// explicit JunctionExtension; a bare model remains Shockley-only and
        /// makes no claim that real-device breakdown is covered.
        /// </summary>
        public void CheckValidity(double forwardVoltage)
        {
            if(Extension==null) return;
            Extension.CheckVoltage(forwardVoltage);
            Extension.Illumination?.CheckConductionPower(forwardVoltage,Current(forwardVoltage,out _));
        }

        public override string ToString()
            => "diode Is=" + SaturationCurrent.Typ.ToString("G4", CultureInfo.InvariantCulture)
             + " A, n=" + Emission.Typ.ToString("G4", CultureInfo.InvariantCulture)
             + ", Vt=" + ThermalVoltage.ToString("G5", CultureInfo.InvariantCulture) + " V"
             + (SeriesResistance != null
                ? ", Rs=" + SeriesResistance.Typ.ToString("G4", CultureInfo.InvariantCulture) + " Ω"
                : "");
    }
}
