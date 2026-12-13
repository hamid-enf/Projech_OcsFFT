namespace Enf.OcsFFT.Core.Lab.Domain
{
    internal static class DiscreteJunctionDefaults
    {
        internal static JunctionExtension For(string definition)
        {
            switch(definition)
            {
                case "led.rgb.common-cathode.educational":
                case "led.rgb.common-anode.educational":
                    var forward=JunctionExtension.Educational(0,0,0,0,-5,5,"Educational RGB branches; voltage interval is numerical model support, not a reverse rating");
                    return new JunctionExtension(forward.BreakdownVoltage,forward.BreakdownCurrent,forward.BreakdownSlope,forward.BreakdownTemperatureCoefficient,
                        forward.Photocurrent,forward.MinimumVoltage,forward.MaximumVoltage,forward.Basis,rgb:RgbLedModel.Educational(definition.Contains("common-anode")));
                case "diode.pin.carrier.educational":
                    var pin=JunctionExtension.Educational(0,0,0,0,-20,5,"Independent lumped PIN intrinsic-region charge control; low-field educational equivalent");
                    return new JunctionExtension(pin.BreakdownVoltage,pin.BreakdownCurrent,pin.BreakdownSlope,pin.BreakdownTemperatureCoefficient,
                        pin.Photocurrent,pin.MinimumVoltage,pin.MaximumVoltage,pin.Basis,pin:PinCarrierModel.Educational());
                case "diode.switching.diffusion.educational":
                case "diode.rectifier.diffusion.educational":
                    var injection=JunctionExtension.Educational(0,0,0,0,-20,1.2,"Quasi-static PN injection storage; terminal current includes dynamic charge extraction");
                    return new JunctionExtension(injection.BreakdownVoltage,injection.BreakdownCurrent,injection.BreakdownSlope,injection.BreakdownTemperatureCoefficient,
                        injection.Photocurrent,injection.MinimumVoltage,injection.MaximumVoltage,injection.Basis,
                        diffusion:JunctionDiffusionModel.Educational(definition.Contains("switching")?20e-9:2e-6,definition.Contains("switching")?4e-12:30e-12,"No calibrated recovery time or PIN layer model"));
                case "diode.zener.educational":
                    return JunctionExtension.Educational(5.1,.005,.09,0,-15,2,"Editable 5.1 V soft-knee Zener conduction; no commercial ordering code or power rating");
                case "diode.tvs.unidirectional.educational":
                    return JunctionExtension.Educational(12,.001,.25,0,-40,2,"Editable unidirectional TVS conduction; not a pulse-energy, failure or surge-rating model");
                case "diode.tvs.bidirectional.educational":
                    return JunctionExtension.Educational(12,.001,.25,0,-40,40,"Editable symmetric TVS conduction; forward PN Is/n are inactive; not an energy rating",true);
                case "diode.varactor.educational":
                case "diode.varactor.carrier.educational":
                    var dark=JunctionExtension.Educational(0,0,0,0,-20,0,"Reverse-biased depletion varactor; educational C(V), no source-qualified PN");
                    var storage=JunctionDepletionModel.Educational(30e-12,.7,.5,-20,1e9,"Explicit varactor example");
                    return new JunctionExtension(dark.BreakdownVoltage,dark.BreakdownCurrent,dark.BreakdownSlope,dark.BreakdownTemperatureCoefficient,
                        dark.Photocurrent,dark.MinimumVoltage,dark.MaximumVoltage,dark.Basis,false,storage);
                case "diode.photodiode.educational":
                    return JunctionExtension.Educational(0,0,0,0,-30,2,"Editable dark photodiode conduction; optical DC drive is explicitly set, not inferred from window color").WithIllumination(PhotodiodeIlluminationModel.Educational());
                default: return null;
            }
        }
    }
}
