using System.Collections.Generic;

namespace Enf.OcsFFT.Core.Lab.Domain
{
    public sealed partial class DiscretePartCard
    {
        private void PhysicalWinding(PartTemplate template,PartValue value)
        {
            var model=value.Passive?.Winding;
            if(model==null) return;
            model.ValidateDefinition(template.Definition.Value);
            model.ValidatePrimary(value.Primary);
            var geometry=WoundInductorGeometry.Create(model,template.Footprint);
            var rows=new List<DiscretePropertyRow>();
            rows.Add(new DiscretePropertyRow("Complete physical turns",model.Turns.ToString(),"turn",
                "Same inventory in the winding centerline and reference inductance; single-layer packing checked",DiscretePropertyState.Modelled));
            rows.Add(new DiscretePropertyRow("Field approximation",model.Law.ToString(),"",
                model.IsToroid?"Ungapped rectangular toroid, uniform effective permeability, no leakage/fringing":
                model.Law==WoundInductorKind.LongAirSolenoid?"Long-solenoid mean field; aspect ratio guard, no exact end correction":
                "Effective rod permeability explicitly includes supplied return/demagnetization approximation",DiscretePropertyState.Warning));
            rows.Add(new DiscretePropertyRow("Geometry-owned low-current L",N(model.InductanceHenries()),"H",
                "Reference value used by the actual passive-network storage branch; not an independent fitted nominal",DiscretePropertyState.Modelled));
            rows.Add(new DiscretePropertyRow("Geometry-owned DCR",N(model.ResistanceOhms()),"ohm",
                "Reference rho*length/bare area at 25 C; explicit alpha adjusts imposed ambient, not self-heating or skin/proximity loss",DiscretePropertyState.Modelled));
            rows.Add(new DiscretePropertyRow("Smooth winding length",N(model.WindingLengthMetres()),"m",
                "Analytic axial helix / integrated rounded-rectangle toroidal centerline",DiscretePropertyState.Modelled));
            rows.Add(new DiscretePropertyRow("Internal terminations drawn",N(geometry.DrawnTerminationLength),"m",
                "Two winding-to-package paths; external breadboard leads and contact resistance excluded",DiscretePropertyState.Modelled));
            rows.Add(new DiscretePropertyRow("Additional internal conductor reserve",N(geometry.InternalReserveLength),"m",
                "Explicit allowance above drawn terminations, already counted in DCR; not an extra hidden electrical branch",DiscretePropertyState.Declared));
            rows.Add(new DiscretePropertyRow("Bare conductor area",N(model.BareConductorArea()),"m2",
                "Electrical area uses bare diameter, while enamel outside diameter controls packing and drawing",DiscretePropertyState.Modelled));
            foreach(var p in model.Parameters)
                rows.Add(new DiscretePropertyRow(p.Name,N(p.Typ),p.Unit,"Retained explicit static geometric/material input; no implied manufacturing tolerance",DiscretePropertyState.Declared));
            rows.Add(new DiscretePropertyRow("Nonlinear magnetic storage",value.Passive.NonlinearStorage==null?"Not attached":"Separate reversible current law","",
                "Geometry sets low-current L only; saturation knee is an explicit empirical coefficient, not derived Bsat or spatial local saturation",DiscretePropertyState.Warning));
            rows.Add(new DiscretePropertyRow("Qualification","Not manufacturer qualified","",
                "No toleranced mechanical drawing, calibrated permeability spectrum, current rating, hysteresis, thermal or electromagnetic extraction",DiscretePropertyState.Warning));
            _sections.Add(new DiscretePropertySection("Physical winding, conductor and core linkage",rows));
        }
    }
}
