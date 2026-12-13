using System.Collections.Generic;

namespace Enf.OcsFFT.Core.Lab.Domain
{
    public sealed partial class DiscretePartCard
    {
        private void PhysicalOxideCapacitor(PartTemplate template,PartValue value)
        {
            var model=value.Passive?.Oxide;
            if(model==null) return;
            model.ValidateDefinition(template.Definition.Value); model.ValidatePrimary(value.Primary);
            var geometry=OxideCapacitorGeometry.Create(model,template.Footprint);
            var rows=new List<DiscretePropertyRow>();
            rows.Add(new DiscretePropertyRow("Effective anode construction",model.IsPellet?"Porous tantalum pellet":"Oxide-coated wound aluminium foil","",
                "Retained SI envelope and explicit effective active surface, not manufacturer etch/pore reconstruction",DiscretePropertyState.Modelled));
            rows.Add(new DiscretePropertyRow("Effective oxide area",N(model.ActiveArea),"m2",
                model.IsPellet?"Pellet envelope volume times supplied internal surface density":"Two active anode faces times integrated foil arclength/width times supplied etch enhancement",DiscretePropertyState.Modelled));
            rows.Add(new DiscretePropertyRow("Geometry-owned C / ESR",N(model.CapacitanceFarads)+" / "+N(model.ResistanceOhms),"F / ohm",
                "Oxide parallel-field storage and effective uniform transport plus collector/contact dissipation",DiscretePropertyState.Modelled));
            rows.Add(new DiscretePropertyRow("Internal oxide leakage",N(model.LeakageOhms),"ohm",
                "rhoOxide*oxideThickness/effectiveArea; compiled behind series ESR/inductance across the main field",DiscretePropertyState.Modelled));
            rows.Add(new DiscretePropertyRow("Transport approximation ceiling",N(model.TransportCeilingHz),"Hz",
                "Conservative uniform transport/collector RC budget; declared/input intervals may be narrower",DiscretePropertyState.Warning));
            rows.Add(new DiscretePropertyRow("Illustrated oxide volume",N(geometry.ApproximateOxideVolume),"m3",
                "Effective surface times thickness, not a count of displayed pore markers",DiscretePropertyState.Declared));
            foreach(var p in model.Parameters)
                rows.Add(new DiscretePropertyRow(p.Name,N(p.Typ),p.Unit,"Retained exact effective construction/material input, not a certified tolerance or source calibration",DiscretePropertyState.Declared));
            rows.Add(new DiscretePropertyRow("Polarity","Terminal 1 positive / terminal 2 negative","",
                "Reverse mathematical voltage is explicitly flagged, not validated reverse operation or a damage/formation simulation",DiscretePropertyState.Warning));
            rows.Add(new DiscretePropertyRow("Qualification","Not established","",
                "No spatial pore dynamics, dielectric breakdown, electrolyte aging/depletion, temperature dependence, thermal balance, safe-voltage/ripple rating, lifetime or manufacturer calibration",DiscretePropertyState.Warning));
            _sections.Add(new DiscretePropertySection("Physical effective oxide construction and internal transport",rows));
        }
    }
}
