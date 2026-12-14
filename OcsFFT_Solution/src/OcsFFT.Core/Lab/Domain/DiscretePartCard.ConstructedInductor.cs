using System.Collections.Generic;

namespace Enf.OcsFFT.Core.Lab.Domain
{
    public sealed partial class DiscretePartCard
    {
        private void PhysicalConstructedInductor(PartTemplate template,PartValue value)
        {
            var model=value.Passive?.Construction;
            if(model==null) return;
            model.ValidateDefinition(template.Definition.Value); model.ValidatePrimary(value.Primary);
            var geometry=ConstructedInductorGeometry.Create(model,template.Footprint);
            var rows=new List<DiscretePropertyRow>();
            rows.Add(new DiscretePropertyRow("Construction law",model.Law.ToString(),"","Retained mean magnetic path or nonmagnetic printed long axial stack; not electromagnetic extraction",DiscretePropertyState.Modelled));
            rows.Add(new DiscretePropertyRow("Reference L / DCR25",N(model.InductanceHenries())+" / "+N(model.ResistanceOhms()),"H / ohm","Geometry owns L and actual rectangular metal path resistance",DiscretePropertyState.Modelled));
            rows.Add(new DiscretePropertyRow("Conductor inventory",N(model.TotalConductorLengthMetres()),"m","Integrated winding/printed arcs and vias plus explicit internal termination allowance",DiscretePropertyState.Modelled));
            rows.Add(new DiscretePropertyRow("Drawn termination / internal reserve",N(geometry.DrawnTerminationLength)+" / "+N(geometry.InternalReserveLength),"m","Allowance cannot be shorter than drawn conductor-to-pin paths",DiscretePropertyState.Declared));
            if(!model.IsPrinted)
            {
                rows.Add(new DiscretePropertyRow("Centre / return / yoke / gap reluctance",N(model.CentreReluctance)+" / "+N(model.ReturnReluctance)+" / "+N(model.YokesReluctance)+" / "+N(model.GapReluctance),"A turn/Wb","Common-flux series path, no leakage/fringing/local saturation solve",DiscretePropertyState.Modelled));
                rows.Add(new DiscretePropertyRow("Centre area",N(model.CentreArea),"m2","Retained iron area includes explicit lamination stacking fraction where applicable",DiscretePropertyState.Modelled));
            }
            foreach(var p in model.Parameters)
                rows.Add(new DiscretePropertyRow(p.Name,N(p.Typ),p.Unit,"Retained exact effective construction/material input, not a certified tolerance or source calibration",DiscretePropertyState.Declared));
            rows.Add(new DiscretePropertyRow("Qualification","Not established","","No material B-H extraction, eddy/hysteresis spectrum, FEM, skin/proximity loss, heating, current rating or manufacturer calibration",DiscretePropertyState.Warning));
            _sections.Add(new DiscretePropertySection("Constructed magnetic path and conductor inventory",rows));
        }
    }
}
