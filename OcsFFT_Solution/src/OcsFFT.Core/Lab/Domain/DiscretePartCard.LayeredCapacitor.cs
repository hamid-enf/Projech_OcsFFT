using System.Collections.Generic;

namespace Enf.OcsFFT.Core.Lab.Domain
{
    public sealed partial class DiscretePartCard
    {
        private void PhysicalLayeredCapacitor(PartTemplate template,PartValue value)
        {
            var model=value.Passive?.Layered;
            if(model==null) return;
            model.ValidateDefinition(template.Definition.Value);
            model.ValidatePrimary(value.Primary);
            var geometry=LayeredCapacitorGeometry.Create(model,template.Footprint);
            var rows=new List<DiscretePropertyRow>();
            rows.Add(new DiscretePropertyRow("Retained layer inventory",model.Gaps+" dielectric gaps / "+(model.Gaps+1)+" electrodes","",
                "Parallel gaps, not series voltage division; exactly one physical gap for the coated ceramic-disc construction",DiscretePropertyState.Modelled));
            rows.Add(new DiscretePropertyRow("Reference zero-field C",N(model.CapacitanceFarads),"F",
                "epsilon0*epsilonR*active area*gaps/gap thickness; carrier area is not dielectric area",DiscretePropertyState.Modelled));
            rows.Add(new DiscretePropertyRow("Sheet / total ESR",N(model.ElectrodeLossOhms)+" / "+N(model.ResistanceOhms),"ohm",
                "Uniform distributed charging of complete-edge/perimeter collectors plus explicit total contact resistance",DiscretePropertyState.Modelled));
            rows.Add(new DiscretePropertyRow("Stack thickness",N(model.StackThickness),"m",
                "Complete N dielectrics and N+1 real electrodes; package clearance checked without body rescaling",DiscretePropertyState.Modelled));
            rows.Add(new DiscretePropertyRow("Active dielectric volume",N(geometry.DielectricVolume),"m3",
                "Same overlap and gap count as stored electrical capacitance",DiscretePropertyState.Modelled));
            rows.Add(new DiscretePropertyRow("Class-two bias law",model.IsClassTwo?"Field-scaled reversible differential permittivity":"No nonlinear dielectric law","",
                "Knee and accepted limit fields multiply actual gap thickness. Charge/energy integrate the differential law; no hysteresis, breakdown or aging",DiscretePropertyState.Declared));
            rows.Add(new DiscretePropertyRow("Sheet-current RC ceiling",N(model.UniformSheetCeilingHz),"Hz",
                "Conservative approximation ceiling uses maximum permitted ambient capacitance; declared/material bands can be narrower",DiscretePropertyState.Warning));
            foreach(var parameter in model.Parameters)
                rows.Add(new DiscretePropertyRow(parameter.Name,N(parameter.Typ),parameter.Unit,
                    "Retained exact construction/material input; not a manufacturing tolerance or a dielectric-grade certification",DiscretePropertyState.Declared));
            rows.Add(new DiscretePropertyRow("Collector geometry",model.IsDisc?"Independent face perimeter rings":"Alternating opposite-edge collectors","",
                "Drawn connectivity matches the sheet-loss boundary assumption. Contact resistance is supplied explicitly, not extracted from a point solder joint",DiscretePropertyState.Declared));
            rows.Add(new DiscretePropertyRow("Qualification","Not established","",
                "Generic construction only: no calibrated spectrum, ferroelectric history, piezoelectricity, heating, maximum edge field, safe voltage, pulse/mains rating or manufacturer mechanical drawing",DiscretePropertyState.Warning));
            _sections.Add(new DiscretePropertySection("Physical layered dielectric and material ownership",rows));
        }
    }
}
