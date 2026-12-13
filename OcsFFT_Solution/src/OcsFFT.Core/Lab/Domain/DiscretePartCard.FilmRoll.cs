using System.Collections.Generic;

namespace Enf.OcsFFT.Core.Lab.Domain
{
    public sealed partial class DiscretePartCard
    {
        private void PhysicalFilmRoll(PartTemplate template,PartValue value)
        {
            var model=value.Passive?.FilmRoll;
            if(model==null) return;
            model.ValidateDefinition(template.Definition.Value);
            model.ValidatePrimary(value.Primary);
            var geometry=FilmRollGeometry.Create(model,template.Footprint);
            var rows=new List<DiscretePropertyRow>();
            rows.Add(new DiscretePropertyRow("Winding structure",model.Turns+" turns per continuous foil","",
                "A foil / film / B foil / film; N and N-1 active overlapping interfaces, not two fictional full outer electrodes",DiscretePropertyState.Modelled));
            rows.Add(new DiscretePropertyRow("Actual modeled roll diameter",N(2*model.OuterRadius),"m",
                "Retained physical thicknesses and turns determine the radius; the enclosure is not a fitted active area",DiscretePropertyState.Modelled));
            rows.Add(new DiscretePropertyRow("Geometry-owned main C",N(model.CapacitanceFarads()),"F",
                "Integrated spiral interface area under an explicit local thin-film field approximation",DiscretePropertyState.Modelled));
            rows.Add(new DiscretePropertyRow("Geometry-owned series resistance",N(model.ResistanceOhms()),"ohm",
                "Sum of two foil strip resistances / 3 plus explicit total termination resistance; low-frequency uniform charging approximation",DiscretePropertyState.Modelled));
            rows.Add(new DiscretePropertyRow("Foil A / B lengths",N(model.FirstElectrodeLength)+" / "+N(model.SecondElectrodeLength),"m",
                "Separate continuous spiral arclengths, not a body circumference estimate",DiscretePropertyState.Modelled));
            rows.Add(new DiscretePropertyRow("Drawn tab routing",N(geometry.FirstTabLengthMetres)+" / "+N(geometry.SecondTabLengthMetres),"m",
                "Connectivity illustration only; tab/contact cross section is not extracted into resistance",DiscretePropertyState.Declared));
            rows.Add(new DiscretePropertyRow("Use frequency ceiling",N(model["maximumFrequency"].Typ),"Hz",
                "Enforced together with the conservative uniform-current RC budget; not measured bandwidth",DiscretePropertyState.Warning));
            foreach(var p in model.Parameters)
                rows.Add(new DiscretePropertyRow(p.Name,N(p.Typ),p.Unit,"Retained exact setting, not a certified manufacturing tolerance or material calibration",DiscretePropertyState.Declared));
            rows.Add(new DiscretePropertyRow("Cutaway scene","Display sector omitted","",
                "The full modeled foil/film roll remains electrically present. Cutaway surfaces do not reduce C or create broken physical terminals.",DiscretePropertyState.Declared));
            rows.Add(new DiscretePropertyRow("Qualification","Not established","",
                "No calibrated dielectric spectrum, metallization pattern, end-spray/contact model, heating, breakdown, mains safety or pulse rating",DiscretePropertyState.Warning));
            _sections.Add(new DiscretePropertySection("Physical foil/film roll and shared electrical inputs",rows));
        }
    }
}
