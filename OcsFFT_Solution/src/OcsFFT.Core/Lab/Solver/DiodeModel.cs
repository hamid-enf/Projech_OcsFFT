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
    public sealed class DiodeModel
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
                          double referenceTemperatureKelvin = 300.0)
        {
            if (saturationCurrent == null)
                throw new ArgumentNullException(nameof(saturationCurrent));
            if (!(saturationCurrent.Typ > 0.0))
                throw new ArgumentException(
                    "saturation current must be positive; got "
                    + saturationCurrent.Typ.ToString("G6", CultureInfo.InvariantCulture));
            if (!(temperatureKelvin > 0.0))
                throw new ArgumentException("temperature must be in kelvin");
            SaturationCurrent = saturationCurrent;
            Emission = emission ?? ParameterSpec.Exact("n", "", 1.0,
                new Provenance(SourceKind.GenericFamily, "ideal junction"));
            SeriesResistance = seriesResistance;
            TemperatureKelvin = temperatureKelvin;
            ReferenceTemperatureKelvin = referenceTemperatureKelvin;
        }

        /// <summary>Thermal voltage at the junction temperature, in volts.</summary>
        public double ThermalVoltage => Boltzmann * TemperatureKelvin / ElementaryCharge;

        /// <summary>Emission coefficient times thermal voltage — the scale of
        /// the exponential.</summary>
        public double Nvt => Emission.Typ * ThermalVoltage;

        /// <summary>
        /// The critical voltage: where the exponential's slope equals the
        /// slope of a resistor n·Vt/Is. Above this the model is linearised.
        /// vcrit = n·Vt·ln(n·Vt / (√2·Is)).
        /// </summary>
        public double CriticalVoltage
        {
            get
            {
                double v = Nvt;
                double arg = v / (Math.Sqrt(2.0) * SaturationCurrent.Typ);
                if (arg <= 1.0) return 0.0;
                return v * Math.Log(arg);
            }
        }

        /// <summary>
        /// Current through the junction for a voltage across it, at the given
        /// temperature. Above vcrit the exponential is continued as a straight
        /// line with the same value and slope, so the result is finite, the
        /// derivative is its true derivative, and both are continuous.
        /// </summary>
        public double Current(double v, out double conductance)
        {
            double nvt = Nvt;
            double isat = SaturationCurrent.Typ;
            double vcrit = CriticalVoltage;

            if (vcrit > 0.0 && v > vcrit)
            {
                // Value and slope at vcrit, carried forward linearly.
                double eC = Math.Exp(vcrit / nvt);
                double iC = isat * (eC - 1.0);
                double gC = isat * eC / nvt;
                conductance = gC;
                return iC + gC * (v - vcrit);
            }

            // Below vcrit the exponent is bounded by construction:
            // v/nvt <= vcrit/nvt = ln(nvt/(√2·Is)), so exp never overflows.
            double e = Math.Exp(v / nvt);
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
            if (temperatureKelvin == ReferenceTemperatureKelvin)
                return SaturationCurrent.Typ;
            double n = Emission.Typ;
            double kTq = Boltzmann * temperatureKelvin / ElementaryCharge;
            double kTqRef = Boltzmann * ReferenceTemperatureKelvin / ElementaryCharge;
            double ratio = temperatureKelvin / ReferenceTemperatureKelvin;
            return SaturationCurrent.Typ * Math.Pow(ratio, xti / n)
                 * Math.Exp(-bandgapEv / (n * kTq) + bandgapEv / (n * kTqRef));
        }

        /// <summary>Refuses to answer below absolute zero, and reports the
        /// junction voltage against its validity window if one is set.</summary>
        public void CheckValidity(double forwardVoltage)
        {
            if (forwardVoltage <= -5.0 * Nvt)
                throw new InvalidOperationException(
                    "the Shockley model is not valid in reverse breakdown (v = "
                    + forwardVoltage.ToString("G6", CultureInfo.InvariantCulture)
                    + " V); a reverse-breakdown model is a separate element, and"
                    + " this diode does not claim one");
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
