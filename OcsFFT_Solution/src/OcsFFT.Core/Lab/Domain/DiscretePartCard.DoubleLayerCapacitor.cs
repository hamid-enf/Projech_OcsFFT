using System.Collections.Generic;

namespace Enf.OcsFFT.Core.Lab.Domain
{
    public sealed partial class DiscretePartCard
    {
        private void PhysicalDoubleLayerCapacitor(PartTemplate template,PartValue value)
        {
            var model=value.Passive?.DoubleLayer;
            if(model==null) return;
            model.ValidateDefinition(template.Definition.Value); model.ValidatePrimary(value.Primary);
            var geometry=DoubleLayerCapacitorGeometry.Create(model,template.Footprint);
            var rows=new List<DiscretePropertyRow>();
            rows.Add(new DiscretePropertyRow("Matched series cells",model.CellCount.ToString(),"1","Aggregate assumes identical cells and no differential initial charge; no exposed midpoint or balancing solve",DiscretePropertyState.Modelled));
            rows.Add(new DiscretePropertyRow("Positive / negative accessible carbon area",N(model.PositiveArea)+" / "+N(model.NegativeArea),"m2","Integrated complete collector spirals, both coated faces and supplied accessible area enhancement",DiscretePropertyState.Modelled));
            rows.Add(new DiscretePropertyRow("Positive / negative interface C",N(model.PositiveInterfaceFarads)+" / "+N(model.NegativeInterfaceFarads),"F","Opposing interfaces in series per cell; matched cells in series in module",DiscretePropertyState.Modelled));
            rows.Add(new DiscretePropertyRow("Aggregate C / ESR",N(model.CapacitanceFarads)+" / "+N(model.ResistanceOhms),"F / ohm","Reference interfacial storage and explicit electrolyte, both collector and contact transport losses",DiscretePropertyState.Modelled));
            rows.Add(new DiscretePropertyRow("Aggregate internal leakage",N(model.LeakageOhms),"ohm","Supplied irreversible conductance/accessible area; ionic conductivity is not DC leakage",DiscretePropertyState.Modelled));
            rows.Add(new DiscretePropertyRow("Uniform transport ceiling",N(model.UniformTransportCeilingHz),"Hz","Conservative uniform pore/collector RC approximation, intersected with declared/material intervals",DiscretePropertyState.Warning));
            rows.Add(new DiscretePropertyRow("Per-cell carbon coating volume",N(geometry.CarbonVolume),"m3","Retained actual coating envelope, not inferred nanoscale pore texture",DiscretePropertyState.Declared));
            foreach(var p in model.Parameters)
                rows.Add(new DiscretePropertyRow(p.Name,N(p.Typ),p.Unit,"Retained exact effective construction/material input, not a certified tolerance or source calibration",DiscretePropertyState.Declared));
            rows.Add(new DiscretePropertyRow("Polarity","Terminal 1 positive / terminal 2 negative","",
                "Reverse mathematical voltage is explicitly flagged, not validated reverse operation or a damage/formation simulation",DiscretePropertyState.Warning));
            rows.Add(new DiscretePropertyRow("Qualification","Not established","",
                "No spatial pore dynamics, dielectric breakdown, electrolyte aging/depletion, temperature dependence, thermal balance, safe-voltage/ripple rating, lifetime or manufacturer calibration",DiscretePropertyState.Warning));
            _sections.Add(new DiscretePropertySection("Physical effective double-layer construction and internal transport",rows));
        }
    }
}
