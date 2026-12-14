using System;
using System.Collections.Generic;
using Enf.OcsFFT.Core.Lab.Domain;
using static Enf.OcsFFT.Core.Lab.Domain.InstrumentedInputs;

namespace Enf.OcsFFT.Core.Lab.IntegratedCircuits
{
    public static class PowerTransferDefinition
    {
        public static bool IsTransfer(GeneralIcFunction function)
            => function==GeneralIcFunction.FloatingPowerSwitch||function==GeneralIcFunction.PiecewisePowerRectifier;
        public static bool IsPowerTerminal(GeneralIcFunction function,string pin)
        {
            return function==GeneralIcFunction.FloatingPowerSwitch&&(pin=="P"||pin=="N")
                ||function==GeneralIcFunction.PiecewisePowerRectifier&&(pin=="A"||pin=="K");
        }
        public static IReadOnlyList<InstrumentedRule> Rules(GeneralIcFunction function)
        {
            var rules=new List<InstrumentedRule> {
                Rule("powerTerminalVolts","V",1,500,100,"Absolute power-pin voltage support relative to VSS; independently retained, NOT galvanic isolation or an absolute maximum rating")
            };
            if(function==GeneralIcFunction.FloatingPowerSwitch)
                rules.Add(Rule("powerOnOhms","ohm",.001,1e6,.15,"Finite bilateral P-N on resistance at the explicit reference temperature"));
            else if(function==GeneralIcFunction.PiecewisePowerRectifier)
            {
                rules.Add(Rule("rectifierKneeVolts","V",0,20,.35,"Educational piecewise forward knee; no commercial diode calibration"));
                rules.Add(Rule("rectifierSlopeOhms","ohm",.001,1e6,.2,"Additional forward current slope above knee at reference temperature"));
                rules.Add(Rule("rectifierKneeAlpha","V/K",-.02,.02,-.001,"Independent forward knee temperature coefficient; no inferred semiconductor material calibration"));
            }
            else throw new ArgumentException("Explicit power transfer construction required.");
            return rules.AsReadOnly();
        }
        public static void Pins(GeneralIcFunction function,List<string> inputs,List<string> analog)
        {
            if(function==GeneralIcFunction.FloatingPowerSwitch)
            {
                inputs.Add("EN");
                analog.AddRange(new[] {"P","N"});
            }
            else if(function==GeneralIcFunction.PiecewisePowerRectifier) analog.AddRange(new[] {"A","K"});
            else throw new ArgumentException("Explicit power transfer terminal inventory required.");
        }
        public static double Resistance(GeneralIcModel model,double kelvin)
        {
            double reference=model.Function==GeneralIcFunction.FloatingPowerSwitch?model.V("powerOnOhms"):model.V("rectifierSlopeOhms");
            double factor=1+model.V("switchAlpha")*(kelvin-model.V("referenceKelvin"));
            if(!double.IsFinite(factor)||factor<=0) throw new ArgumentException("Strictly positive independently retained power-path R(T) required.");
            return reference*factor;
        }
        public static double Knee(GeneralIcModel model,double kelvin)
        {
            if(model.Function!=GeneralIcFunction.PiecewisePowerRectifier) throw new ArgumentException("Actual rectifier construction required.");
            return Math.Max(0,model.V("rectifierKneeVolts")+model.V("rectifierKneeAlpha")*(kelvin-model.V("referenceKelvin")));
        }
        public static string Scope(GeneralIcFunction function)
        {
            return function switch {
                GeneralIcFunction.FloatingPowerSwitch=>"Educational gate-controlled finite bilateral power contact. EN is an actual sampled logic pin; P/N may float within independent signed support. No MOSFET/IGBT identity, body diode, gate charge, avalanche, galvanic isolation or current clamp is fabricated.",
                GeneralIcFunction.PiecewisePowerRectifier=>"Educational passive piecewise A-to-K rectifier with finite reverse leakage, independent forward knee/slope and temperature dependence. This is not an original manufacturer PN or calibrated charge/recovery/breakdown model. The carrier's control rails do not enable or disable diode conduction.",
                _=>throw new ArgumentException("Known power transfer scope required.")
            };
        }
    }
}
