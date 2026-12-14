using System;
using System.Collections.Generic;
using Enf.OcsFFT.Core.Lab.Solver;

namespace Enf.OcsFFT.Core.Lab.Domain
{
    public enum DiscreteFamily { Resistor, Capacitor, Inductor, Diode, Led }

    /// <summary>One selectable educational technology, not an ordering code.
    /// Geometry and coefficients are explicitly generic until sourced per part.</summary>
    public sealed class DiscreteLibraryProfile
    {
        public string DefinitionId { get; }
        public DiscreteFamily Family { get; }
        public string Technology { get; }
        public string Description { get; }
        public string Limitations { get; }
        public PartFootprint Footprint { get; }
        public double Nominal { get; }
        public double TolerancePct { get; }
        public double DiodeEmission { get; }
        public double DiodeResistance { get; }
        public string BodyFinish { get; }
        public bool Polarized { get; }
        public bool HasManufacturerOrderingCode { get { return false; } }
        public string Manufacturer { get { return null; } }
        public string PartNumber { get { return null; } }
        private readonly double[] _coefficients;
        public string EvidenceLabel { get { return "Generic educational equivalent · no manufacturer ordering code"; } }
        public bool IsDiode { get { return Family==DiscreteFamily.Diode||Family==DiscreteFamily.Led; } }
        public ElementKind Kind { get { return Family==DiscreteFamily.Capacitor?ElementKind.Capacitor:Family==DiscreteFamily.Inductor?ElementKind.Inductor:ElementKind.Resistor; } }

        internal DiscreteLibraryProfile(string id,DiscreteFamily family,string technology,string description,string limitations,
            PartFootprint footprint,double nominal,double tolerance,double[] coefficients,string finish,bool polarized=false,double emission=0,double resistance=0)
        {
            if(string.IsNullOrWhiteSpace(id)||string.IsNullOrWhiteSpace(technology)||footprint==null)
                throw new ArgumentException("A technology profile needs stable identity, description and package geometry.");
            if(!double.IsFinite(nominal)||nominal<=0||!double.IsFinite(tolerance)||tolerance<0||tolerance>=100)
                throw new ArgumentException("Generic nominal and tolerance must be finite and positive/nonnegative.");
            if(coefficients==null||coefficients.Length!=PassiveModel.Keys.Count)
                throw new ArgumentException("All supported lumped coefficients must be explicitly supplied.");
            if((family==DiscreteFamily.Diode||family==DiscreteFamily.Led)&&(emission<=0||resistance<0))
                throw new ArgumentException("A generic forward-junction profile needs emission and series resistance.");
            if(!Enum.IsDefined(typeof(DiscreteFamily),family))
                throw new ArgumentException("Unknown discrete technology family.");
            if(string.IsNullOrWhiteSpace(description)||string.IsNullOrWhiteSpace(limitations)||string.IsNullOrWhiteSpace(finish))
                throw new ArgumentException("Physical illustration, behavior and limitations must be explicit.");
            if(!double.IsFinite(emission)||!double.IsFinite(resistance))
                throw new ArgumentException("Nonfinite junction coefficients are not supported.");
            foreach(double coefficient in coefficients)
            {
                if(!double.IsFinite(coefficient))
                    throw new ArgumentException("Nonfinite passive coefficient in a technology profile.");
            }
            DefinitionId=id;
            Family=family;
            Technology=technology;
            Description=description;
            Limitations=limitations;
            Footprint=footprint;
            Nominal=nominal;
            TolerancePct=tolerance;
            BodyFinish=finish;
            Polarized=polarized;
            DiodeEmission=emission;
            DiodeResistance=resistance;
            _coefficients=(double[])coefficients.Clone();
        }

        public PassiveModel CreatePassive(bool ideal=false)
        {
            if(IsDiode) throw new ArgumentException("Forward-junction profiles are not R/C/L equivalents.");
            var parameters=new Dictionary<string,ParameterSpec>(StringComparer.Ordinal);
            var provenance=new Provenance(SourceKind.Estimated,
                "Circuit Laboratory generic "+Technology+" equivalent; not a manufacturer model or a tolerance guarantee",
                "Explicit educational series R/L, terminal shunt C/R and dielectric-absorption topology",100);
            for(int i=0;i<PassiveModel.Keys.Count;i++)
            {
                string key=PassiveModel.Keys[i];
                string unit=key=="tcr"?"1/K":key.EndsWith("R",StringComparison.Ordinal)?"ohm":key.EndsWith("L",StringComparison.Ordinal)?"H":"F";
                parameters.Add(key,ParameterSpec.Exact(key,unit,ideal?0:_coefficients[i],provenance));
            }
            var model=new PassiveModel(Kind,ideal?"Explicit ideal":Technology+" · generic estimated equivalent",ideal,parameters,
                temperature:ideal?null:DiscreteStorageDefaults.Temperature(DefinitionId),nonlinearStorage:ideal?null:DiscreteStorageDefaults.Nonlinear(DefinitionId,Kind));
            if(!ideal&&ConstructedInductorModel.Supports(DefinitionId)) return ConstructedInductorModel.Educational(DefinitionId).BindPassive(model,Footprint);
            if(!ideal&&DoubleLayerCapacitorModel.Supports(DefinitionId)) return DoubleLayerCapacitorModel.Educational(DefinitionId).BindPassive(model,Footprint);
            if(!ideal&&OxideCapacitorModel.Supports(DefinitionId)) return OxideCapacitorModel.Educational(DefinitionId).BindPassive(model,Footprint);
            if(!ideal&&LayeredCapacitorModel.Supports(DefinitionId)) return LayeredCapacitorModel.Educational(DefinitionId).BindPassive(model,Footprint);
            if(!ideal&&FilmRollModel.Supports(DefinitionId)) return FilmRollModel.Educational(DefinitionId).BindPassive(model,Footprint);
            if(!ideal&&WoundInductorModel.Supports(DefinitionId)) return WoundInductorModel.Educational(DefinitionId).BindPassive(model,Footprint);
            return !ideal&&MechanicalTuningModel.Supports(DefinitionId)?MechanicalTuningModel.Educational(DefinitionId).BindPassive(model,Footprint):model;
        }

        internal PartTemplate CreateTemplate()
        {
            var provenance=new Provenance(SourceKind.Estimated,"Circuit Laboratory "+Technology+" educational starting value; not a manufacturer ordering code",null,100);
            string symbol=Family==DiscreteFamily.Resistor?"R":Family==DiscreteFamily.Capacitor?"C":Family==DiscreteFamily.Inductor?"L":"D";
            string unit=IsDiode?"A":Family==DiscreteFamily.Resistor?"ohm":Family==DiscreteFamily.Capacitor?"F":"H";
            bool symmetric=DefinitionId=="diode.tvs.bidirectional.educational";
            string first=IsDiode&&!symmetric?"anode":Polarized?"positive":"1";
            string second=IsDiode&&!symmetric?"cathode":Polarized?"negative":"2";
            var magneticPins=new List<PinDefinition>();
            if(MagneticAssemblyModel.IsDefinition(DefinitionId))
            {
                int count=MagneticAssemblyModel.DefinitionWindings(DefinitionId);
                for(int i=0;i<count*2;i++) magneticPins.Add(new PinDefinition("w"+(i/2+1)+(i%2==0?".dot":".end"),PinElectricalType.Passive,i+1));
            }
            var pins=magneticPins.Count>0?magneticPins.ToArray():RgbLedModel.IsDefinition(DefinitionId)?new[] {
                new PinDefinition("red",PinElectricalType.Passive,1),new PinDefinition("common",PinElectricalType.Passive,2),
                new PinDefinition("green",PinElectricalType.Passive,3),new PinDefinition("blue",PinElectricalType.Passive,4)}:
                new[] {new PinDefinition(first,PinElectricalType.Passive,1),new PinDefinition(second,PinElectricalType.Passive,2)};
            var primary=IsDiode?ParameterSpec.Exact("Is",unit,Nominal,provenance):ParameterSpec.Symmetric(symbol,unit,Nominal,TolerancePct,provenance);
            if(TransformerPresets.Supports(DefinitionId)) primary=TransformerPresets.Create(DefinitionId).Primary();
            if(ConstructedInductorModel.Supports(DefinitionId)) primary=ConstructedInductorModel.Educational(DefinitionId).Primary();
            if(DoubleLayerCapacitorModel.Supports(DefinitionId)) primary=DoubleLayerCapacitorModel.Educational(DefinitionId).Primary();
            if(OxideCapacitorModel.Supports(DefinitionId)) primary=OxideCapacitorModel.Educational(DefinitionId).Primary();
            if(LayeredCapacitorModel.Supports(DefinitionId)) primary=LayeredCapacitorModel.Educational(DefinitionId).Primary();
            if(FilmRollModel.Supports(DefinitionId)) primary=FilmRollModel.Educational(DefinitionId).Primary();
            return new PartTemplate(new ComponentDefinitionId(DefinitionId),Technology+" · GENERIC",symbol,unit,primary,false,Kind,symbol,pins,
                IsDiode?PartCategory.Semiconductors:PartCategory.Passives,Footprint,IsDiode,
                IsDiode?ParameterSpec.Exact("n","",DiodeEmission,provenance):null,
                IsDiode?ParameterSpec.Exact("Rs","ohm",DiodeResistance,provenance):null);
        }

        public string Describe()
        {
            return Technology+"\n"+Description+"\n"+EvidenceLabel+"\n"+Limitations
                +"\nPackage is an explicitly generic dimensional illustration, not an IEC/JEDEC qualification, manufacturer mechanical drawing or certified lead-form recommendation."
                +"\nPolarity: "+(MagneticAssemblyModel.IsDefinition(DefinitionId)?"independent w1.dot/w1.end, w2.dot/w2.end and optional w3.dot/w3.end; configured mutual dot signs":RgbLedModel.IsDefinition(DefinitionId)?"red / common / green / blue; polarity fixed by common-anode or common-cathode definition":Polarized||IsDiode?"pin 1 positive/anode, pin 2 negative/cathode":"non-polarized")
                +". A generic label must never be exported as an exact manufacturer ordering code.";
        }
        public override string ToString() { return Technology+" [generic]"; }
    }
}
