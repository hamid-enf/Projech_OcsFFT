using System;
using System.Collections.Generic;
namespace Enf.OcsFFT.Core.Lab.Solver
{
    internal static class DiodeChargeAudit
    {
        private static DiodeChargeDerivativeTrial Trial(DiodeChargeSpecification specification, double voltage,
            double saturation, double nvt, double offset, List<DiodeChargeDerivativeTrial> trials)
        {
            double shifted = voltage + offset;
            if (offset != 0 && shifted == voltage)
                throw new ArgumentException("Charge derivative perturbation is numerically indistinct.");
            var value = specification.AtJunction(shifted, saturation, nvt);
            var trial = new DiodeChargeDerivativeTrial
            {
                OffsetVolts = offset,
                Coulombs = value.TotalCoulombs,
                Farads = value.TotalFarads
            };
            trials.Add(trial);
            return trial;
        }
        private static double Error(double a, double b)
        {
            double scale = Math.Max(Math.Abs(a), Math.Abs(b));
            return scale == 0 ? 0 : Math.Abs(a - b) / scale;
        }
        internal static DiodeChargeDerivativeAudit Run(DiodeChargeSpecification specification, double voltage,
            double saturation, double nvt, double requestedStep)
        {
            var trials = new List<DiodeChargeDerivativeTrial>();
            var baseline = Trial(specification, voltage, saturation, nvt, 0, trials);
            double up = specification.MaximumJunctionVolts - voltage;
            double down = voltage - specification.MinimumJunctionVolts;
            bool central = Math.Min(up, down) >= requestedStep;
            double sign = up >= down ? 1 : -1;
            double step = central ? requestedStep : Math.Min(requestedStep, Math.Max(up, down));
            if (step < 1e-12)
                throw new ArgumentException("No valid voltage interval remains to audit differential diode charge.");
            var fullA = Trial(specification, voltage, saturation, nvt, sign * step, trials);
            var halfA = Trial(specification, voltage, saturation, nvt, sign * step / 2, trials);
            var fullB = central ? Trial(specification, voltage, saturation, nvt, -sign * step, trials) : baseline;
            var halfB = central ? Trial(specification, voltage, saturation, nvt, -sign * step / 2, trials) : baseline;
            double denominator = sign * step * (central ? 2 : 1);
            double full = ElectrothermalMapCircuit.Finite((fullA.Coulombs - fullB.Coulombs) / denominator, "charge derivative full step");
            double half = ElectrothermalMapCircuit.Finite((halfA.Coulombs - halfB.Coulombs) / (denominator / 2), "charge derivative half step");
            double maximum = Math.Max(Error(full, half), Error(half, baseline.Farads));
            // Relative rule only: no absolute-F floor that could hide all of a tiny
            // real capacitance. Zero vs zero remains exactly supported.
            return new DiodeChargeDerivativeAudit
            {
                Scheme = central ? "central h and h/2" : sign > 0 ? "forward h and h/2" : "backward h and h/2",
                StepVolts = step,
                FullStepFarads = full,
                HalfStepFarads = half,
                AnalyticFarads = baseline.Farads,
                MaximumRelativeDisagreement = maximum,
                AgreementMet = maximum <= .01 && full >= 0 && half >= 0,
                Trials = trials.AsReadOnly()
            };
        }
        internal static DiodeChargeBias Bias(DiodeElement diode, DiodeBiasReadback readback,
            DiodeChargeSpecification specification, double step)
        {
            var model = diode.Model;
            if(model.Extension!=null) throw new ArgumentException("Forward-only charge/noise bias cannot represent an extended avalanche or optical junction.");
            double series = model.SeriesResistance?.Typ ?? 0;
            double junction = readback.Voltage - series * readback.Current;
            model.CheckValidity(junction);
            if (model.CriticalVoltage <= 0 || junction > model.CriticalVoltage)
                throw new ArgumentException("Charge AC refuses Shockley vcrit continuation as semiconductor charge physics.");
            if (specification.TransitSeconds > 0 && model.Emission.Typ != 1)
                throw new ArgumentException("Diffusion transit charge requires n exactly 1; n!=1 recombination charge is not silently assigned.");
            double saturation = model.SaturationCurrentAt(model.TemperatureKelvin);
            double forward = saturation * Math.Exp(junction / model.Nvt);
            double gj = ElectrothermalMapCircuit.Finite(forward / model.Nvt, "junction conductance");
            double expected = gj / (1 + series * gj);
            if (!double.IsFinite(expected) || Math.Abs(expected - readback.Conductance) > 1e-8 * Math.Max(expected, Math.Abs(readback.Conductance)))
                throw new ArgumentException("Charge-enabled junction/series expansion does not match accepted terminal DC tangent.");
            var charge = specification.AtJunction(junction, saturation, model.Nvt);
            var audit = Run(specification, junction, saturation, model.Nvt, step);
            if (!audit.AgreementMet)
                throw new ArgumentException("Analytic dQ/dV vs h/h2 charge derivative audit failed: " + diode.Owner);
            return new DiodeChargeBias
            {
                Owner = diode.Owner,
                TemperatureKelvin = model.TemperatureKelvin,
                TerminalVolts = readback.Voltage,
                JunctionVolts = junction,
                CurrentAmperes = readback.Current,
                SaturationAmperes = saturation,
                Nvt = model.Nvt,
                CriticalVoltage = model.CriticalVoltage,
                ConductionBasis = "Is: " + model.SaturationCurrent.Provenance + "; n: " + model.Emission.Provenance +
                    "; Rs: " + (model.SeriesResistance == null ? "explicitly absent" : model.SeriesResistance.Provenance.ToString()),
                SeriesOhms = series,
                JunctionConductanceSiemens = gj,
                TerminalConductanceSiemens = readback.Conductance,
                Charge = charge,
                DerivativeAudit = audit
            };
        }
    }
}
