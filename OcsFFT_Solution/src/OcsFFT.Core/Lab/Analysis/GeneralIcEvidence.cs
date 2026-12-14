using System;
using System.Globalization;
using System.Linq;
using System.Text;
using Enf.OcsFFT.Core.Lab.Domain;
using Enf.OcsFFT.Core.Lab.IntegratedCircuits;

namespace Enf.OcsFFT.Core.Lab.Analysis
{
    public static class GeneralIcEvidence
    {
        public static string Describe(AssemblyComponent part)
        {
            var model=part?.Analog?.GeneralIc??throw new ArgumentException("Actual retained general IC evidence required.");
            var package=part.Analog.Package;
            string N(double value) => value.ToString("G17",CultureInfo.InvariantCulture);
            var text=new StringBuilder("Independent actual general IC evidence / "+part.Id+"\n");
            text.AppendLine("Function: "+model.Function+"; model ID: "+model.Id+"; law: "+GeneralIcModel.Law);
            text.AppendLine("Independent package ID: "+package.Id+"; material: "+package.BodyMaterial+"; leads: "+package.LeadMaterial);
            text.AppendLine("Body L/W/H: "+N(package.Length)+" / "+N(package.Width)+" / "+N(package.Height)+" m; original package evidence: "+package.Evidence);
            foreach(var p in model.Inputs.Export())
            {
                var rule=model.EffectiveRules.Single(r=>r.Key==p.Name);
                text.AppendLine(p.Name+" = "+N(p.Typ)+" "+p.Unit+" | "+rule.Meaning);
                text.AppendLine("  original attribution: "+p.Provenance+"; scalar validity = "+(p.Validity==null?"not supplied":(p.Validity.Min.HasValue?N(p.Validity.Min.Value):"unknown")+" .. "+(p.Validity.Max.HasValue?N(p.Validity.Max.Value):"unknown")));
            }
            foreach(var pin in package.Pins)
            {
                string role=PeripheralIcDefinition.IsPeripheral(model.Function)?PeripheralIcDefinition.Role(model,pin.Id):model.DigitalInputs.Contains(pin.Id)?"sampled input":model.OutputPins.Contains(pin.Id)?"finite electrical output":model.AnalogPins.Contains(pin.Id)?"analog/control signal":"supply/reference";
                text.AppendLine(pin.Id+" → actual node "+part.Node(pin.Id)+" | "+role+" | physical lead radius = "+N(pin.Radius)+" m");
            }
            text.AppendLine("Digital output/control state is not a physical energy reservoir. Thermal and pin-capacitor states have separate explicit energy accounting. Unused generic coefficients are retained independently for lossless interchange, not taken as manufacturer specifications or proof of an unmodeled feature.");
            text.AppendLine("This construction has no manufacturer-numbered commercial part binding. Explanatory geometry/initial state is not a package pinout/CAD, lifetime/ESD, noise/PSRR or propagation guarantee. Known unavailable features must remain explicit rather than inherited from a similarly named real part.");
            text.AppendLine(GeneralIcLogicContract.Describe(model));
            return text.ToString();
        }
    }
}
