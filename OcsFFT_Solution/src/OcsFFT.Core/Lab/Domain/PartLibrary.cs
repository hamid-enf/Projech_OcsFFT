// =====================================================================
// ENF OcsFFT — Core / Lab / Domain / PartLibrary.cs
// ---------------------------------------------------------------------
// A part definition binds three things that must never drift apart:
//   1. its electrical model and provenance,
//   2. its terminals and reference designator,
//   3. its real-world package envelope and lead geometry.
//
// The WPF scene consumes Footprint; CircuitBuilder consumes the electrical
// model. The catalogue never claims a device is supported merely because a
// renderer can draw its body.
// =====================================================================

using System;
using System.Collections.Generic;

namespace Enf.OcsFFT.Core.Lab.Domain
{
    public enum PartCategory
    {
        Sources = 0,
        Passives = 1,
        Semiconductors = 2
    }

    /// <summary>Geometry family used by the 1:1 workbench renderer.</summary>
    public enum FootprintStyle
    {
        Axial = 0,
        RadialDisc = 1,
        RadialCan = 2,
        LedRadial = 3,
        Module = 4,
        AxialBox = 5,
        RadialBox = 6,
        RadialBead = 7,
        RadialDrum = 8,
        Toroid = 9,
        AirSolenoid = 10,
        FerriteRod = 11,
        Bobbin = 12,
        LaminatedChoke = 13,
        CoinCan = 14,
        AirVariable = 15,
        CeramicTrimmer = 16,
        AxialCan = 17,
        PhotodiodeWindow = 18,
        SmdChipCarrier = 19,
        SmdCanCarrier = 20,
        SmdMoldedCarrier = 21,
        SmdShieldedCarrier = 22,
        SupercapModule = 23,
        RadialFilmCylinder = 24,
        RgbLedRadial = 25,
        MagneticAssembly = 26,
        Potentiometer = 27
    }

    /// <summary>
    /// Physical through-hole package dimensions, in metres.
    /// PinPitchM is the centre-to-centre distance of the first two terminals.
    /// These dimensions drive both the rendered body and the lead endpoints.
    /// </summary>
    public sealed class PartFootprint
    {
        public string PackageId { get; private set; }
        public bool IsSmdCarrier
        {
            get { return Style==FootprintStyle.SmdChipCarrier||Style==FootprintStyle.SmdCanCarrier
                ||Style==FootprintStyle.SmdMoldedCarrier||Style==FootprintStyle.SmdShieldedCarrier; }
        }
        public bool AxialLeads { get { return IsAxialStyle(Style); } }
        public static bool IsAxialStyle(FootprintStyle style)
        {
            return style==FootprintStyle.Axial||style==FootprintStyle.AxialBox||style==FootprintStyle.AirSolenoid
                ||style==FootprintStyle.FerriteRod||style==FootprintStyle.AxialCan;
        }
        public FootprintStyle Style { get; private set; }
        public double BodyLengthM { get; private set; }
        public double BodyWidthM { get; private set; }
        public double BodyHeightM { get; private set; }
        public double PinPitchM { get; private set; }
        public double LeadDiameterM { get; private set; }

        public PartFootprint(string packageId, FootprintStyle style,
            double bodyLengthM, double bodyWidthM, double bodyHeightM,
            double pinPitchM, double leadDiameterM)
        {
            if (string.IsNullOrWhiteSpace(packageId))
                throw new ArgumentException("a footprint needs a package id", nameof(packageId));
            RequirePositive(bodyLengthM, nameof(bodyLengthM));
            RequirePositive(bodyWidthM, nameof(bodyWidthM));
            RequirePositive(bodyHeightM, nameof(bodyHeightM));
            RequirePositive(pinPitchM, nameof(pinPitchM));
            RequirePositive(leadDiameterM, nameof(leadDiameterM));

            if(!Enum.IsDefined(typeof(FootprintStyle),style))
                throw new ArgumentException("Unknown physical package style; no generic replacement.",nameof(style));
            if(leadDiameterM>=pinPitchM)
                throw new ArgumentException("Declared leads overlap at the placement pitch.");
            if(IsAxialStyle(style)&&pinPitchM<=bodyLengthM)
                throw new ArgumentException("Axial placement pitch must leave room for the body and lead stubs.");
            PackageId = packageId;
            Style = style;
            BodyLengthM = bodyLengthM;
            BodyWidthM = bodyWidthM;
            BodyHeightM = bodyHeightM;
            PinPitchM = pinPitchM;
            LeadDiameterM = leadDiameterM;
        }

        private static void RequirePositive(double value, string name)
        {
            if (double.IsNaN(value) || double.IsInfinity(value) || !(value > 0.0))
                throw new ArgumentOutOfRangeException(name,
                    "a physical package dimension must be finite and positive");
        }
    }

    /// <summary>One placeable and electrically characterised part.</summary>
    public sealed class PartTemplate
    {
        public ComponentDefinitionId Definition { get; private set; }
        public string Label { get; private set; }
        public string Symbol { get; private set; }
        public string Unit { get; private set; }
        public ParameterSpec Default { get; private set; }
        public string LibraryFamily => PartLibraryGrouping.Family(this);
        public string LibrarySubgroup => PartLibraryGrouping.Subgroup(this);
        public string LibraryName { get { if(PotentiometerModel.Supports(Definition.Value)) return "Potentiometer"; return IsDiode?Label:IsSource?Label:Kind==Solver.ElementKind.Resistor?"Resistor":Kind==Solver.ElementKind.Capacitor?"Capacitor":"Inductor"; } }
        private readonly string _technologyName;
        public string TechnologyName { get { if(_technologyName!=null) return _technologyName; var profile=DiscreteLibraryProfiles.Find(Definition.Value); if(profile!=null) return profile.Technology+" [generic]"; return Definition.Value=="resistor.metal-film"?"Metal film":Definition.Value=="resistor.carbon-film"?"Carbon film":Definition.Value=="capacitor.ceramic.x7r"?"Ceramic disc · non-polarized (generic X7R equivalent)":Definition.Value=="capacitor.electrolytic.generic"?"Aluminium electrolytic (generic)":Definition.Value=="inductor.wirewound"?"Axial enamelled winding / ferrite core (generic small-signal)":Label; } }
        public bool IsSource { get; private set; }
        public bool IsDiode { get; private set; }
        public Solver.ElementKind Kind { get; private set; }
        public string ReferencePrefix { get; private set; }
        public IList<PinDefinition> Pins { get; private set; }
        public PartCategory Category { get; private set; }
        public PartFootprint Footprint { get; private set; }

        /// <summary>For a Shockley diode, Source stores emission coefficient n.</summary>
        public ParameterSpec DiodeEmission { get; private set; }
        /// <summary>For a Shockley diode, this is its series resistance.</summary>
        public ParameterSpec DiodeSeriesResistance { get; private set; }

        public PartTemplate(ComponentDefinitionId definition, string label, string symbol,
                            string unit, ParameterSpec defaultValue, bool isSource,
                            Solver.ElementKind kind, string referencePrefix,
                            IList<PinDefinition> pins,
                            PartCategory category = PartCategory.Passives,
                            PartFootprint footprint = null,
                            bool isDiode = false,
                            ParameterSpec diodeEmission = null,
                            ParameterSpec diodeSeriesResistance = null,string technologyName=null)
        {
            if (definition.IsEmpty) throw new ArgumentException("a part needs a definition", nameof(definition));
            if (string.IsNullOrWhiteSpace(label)) throw new ArgumentException("a part needs a label", nameof(label));
            if (defaultValue == null) throw new ArgumentNullException(nameof(defaultValue));
            if (pins == null || (pins.Count != 2&&!(pins.Count==3&&PotentiometerModel.Supports(definition.Value))&&!(pins.Count==4&&RgbLedModel.IsDefinition(definition.Value))&&!(MagneticAssemblyModel.IsDefinition(definition.Value)&&pins.Count==MagneticAssemblyModel.DefinitionWindings(definition.Value)*2)))
                throw new ArgumentException("Only two-terminal parts, explicit four-pin RGB or complete four/six-pin magnetic assemblies are supported", nameof(pins));
            if (isDiode && diodeEmission == null)
                throw new ArgumentException("a diode needs an emission coefficient", nameof(diodeEmission));

            _technologyName=technologyName;
            Definition = definition;
            Label = label;
            Symbol = symbol ?? "";
            Unit = unit ?? "";
            Default = defaultValue;
            IsSource = isSource;
            IsDiode = isDiode;
            Kind = kind;
            ReferencePrefix = referencePrefix ?? "X";
            Pins = pins;
            Category = category;
            Footprint = footprint ?? new PartFootprint(
                "GENERIC-THROUGH-HOLE", FootprintStyle.Module,
                0.006, 0.006, 0.003, 0.00762, 0.0005);
            DiodeEmission = diodeEmission;
            DiodeSeriesResistance = diodeSeriesResistance;

            if (isDiode && isSource)
                throw new ArgumentException("a diode is not an independent source");
        }

        /// <summary>
        /// Returns a fresh value set for one placed instance.
        /// For a diode: Primary = Is, Source = n, SeriesResistance = Rs.
        /// That reuses the versioned PartValue document format without
        /// confusing a diode with an independent source in CircuitBuilder.
        /// </summary>
        public PartValue NewValue()
        {
            ParameterSpec primary = Copy(Default);
            if(PotentiometerModel.Supports(Definition.Value)) return new PartValue(primary,potentiometer:PotentiometerModel.Educational(Definition.Value));
            if(MagneticAssemblyModel.IsDefinition(Definition.Value)) return new PartValue(primary,magnetic:MagneticAssemblyModel.Educational(Definition.Value));
            if (IsDiode)
                return new PartValue(primary, Copy(DiodeEmission), Copy(DiodeSeriesResistance),junction:DiscreteJunctionDefaults.For(Definition.Value));
            var profile=DiscreteLibraryProfiles.Find(Definition.Value);
            if(IsSource) return new PartValue(null,primary);
            var passive=profile?.CreatePassive();
            if(passive==null&&WoundInductorModel.Supports(Definition.Value)) passive=WoundInductorModel.Educational(Definition.Value).BindPassive(PassiveModel.Estimated(this),Footprint);
            if(passive==null&&OxideCapacitorModel.Supports(Definition.Value)) passive=OxideCapacitorModel.Educational(Definition.Value).BindPassive(PassiveModel.Estimated(this),Footprint);
            if(passive?.DoubleLayer!=null) { passive.DoubleLayer.ValidatePackage(Footprint); primary=passive.DoubleLayer.Primary(); }
            if(passive?.Oxide!=null) { passive.Oxide.ValidatePackage(Footprint); primary=passive.Oxide.Primary(); }
            if(passive?.Layered!=null) { passive.Layered.ValidatePackage(Footprint); primary=passive.Layered.Primary(); }
            if(passive?.FilmRoll!=null) { passive.FilmRoll.ValidatePackage(Footprint); primary=passive.FilmRoll.Primary(); }
            if(passive?.Construction!=null) { passive.Construction.ValidatePackage(Footprint); primary=passive.Construction.Primary(); }
            if(passive?.Winding!=null) { passive.Winding.ValidatePackage(Footprint); primary=passive.Winding.Primary(); }
            if(passive?.Tuning!=null) { passive.Tuning.ValidatePackage(Footprint); primary=passive.Tuning.Primary(); }
            return new PartValue(primary,passive:passive);
        }

        private static ParameterSpec Copy(ParameterSpec source)
        {
            if (source == null) return null;
            var copy = new ParameterSpec(source.Name, source.Unit,
                source.Min, source.Typ, source.Max, source.Provenance);
            if (source.Validity != null) copy.Validity = source.Validity;
            if (source.FrequencyValidity != null) copy.ValidWithinFrequency(source.FrequencyValidity.Min.Value,source.FrequencyValidity.Max.Value);
            return copy;
        }

        public override string ToString() { return Label; }
    }

    /// <summary>
    /// Parts this build can actually place AND stamp.
    ///
    /// Diode entries are deliberately restricted to the implemented Shockley
    /// level-1 model. Reverse breakdown, charge storage, self-heating feedback,
    /// LED optical output and switching recovery are not implied by these
    /// definitions. Values marked Estimated are starting points, not vendor
    /// models; users must replace them with manufacturer data for validation.
    /// </summary>
    public static class PartLibrary
    {
        private static readonly Provenance Estimated =
            new Provenance(SourceKind.Estimated, "typical part from the shelf", null, 5.0);
        private static readonly Provenance Estimated10 =
            new Provenance(SourceKind.Estimated, "typical part from the shelf", null, 10.0);
        private static readonly Provenance Estimated20 =
            new Provenance(SourceKind.Estimated, "typical part from the shelf", null, 20.0);
        private static readonly Provenance Supply =
            new Provenance(SourceKind.Estimated, "bench supply, set by hand", null, 1.0);
        private static readonly Provenance GenericDiode =
            new Provenance(SourceKind.Estimated,
                "generic silicon switching-diode starting model; not a manufacturer SPICE model",
                null, 50.0);
        private static readonly Provenance GenericLed =
            new Provenance(SourceKind.Estimated,
                "generic red LED junction starting model; not a manufacturer SPICE model",
                null, 50.0);

        private static readonly PartFootprint SourceModule =
            new PartFootprint("ENF-SOURCE-MODULE-10", FootprintStyle.Module,
                0.010, 0.008, 0.004, 0.01016, 0.0006);
        private static readonly PartFootprint AxialResistor =
            new PartFootprint("DIN0207-0.25W", FootprintStyle.Axial,
                0.0063, 0.0023, 0.0023, 0.00762, 0.0005);
        private static readonly PartFootprint CeramicDisc =
            new PartFootprint("RADIAL-CERAMIC-DISC-5MM", FootprintStyle.RadialDisc,
                0.0050, 0.0025, 0.0050, 0.00508, 0.0005);
        private static readonly PartFootprint Electrolytic =
            new PartFootprint("RADIAL-ELECTROLYTIC-5X11", FootprintStyle.RadialCan,
                0.0050, 0.0050, 0.0110, 0.00254, 0.0005);
        private static readonly PartFootprint AxialInductor =
            new PartFootprint("AXIAL-INDUCTOR-5MM", FootprintStyle.Axial,
                0.0070, 0.0045, 0.0045, 0.00762, 0.0005);
        private static readonly PartFootprint AxialDiode =
            new PartFootprint("DO-35", FootprintStyle.Axial,
                0.0036, 0.0019, 0.0019, 0.00762, 0.00045);
        private static readonly PartFootprint Led5mm =
            new PartFootprint("LED-5MM-TH", FootprintStyle.LedRadial,
                0.0050, 0.0050, 0.0080, 0.00254, 0.0005);

        public static readonly PartTemplate[] All = PotentiometerLibrary.Extend(DiscreteLibraryProfiles.Extend(new PartTemplate[]
        {
            new PartTemplate(new ComponentDefinitionId("source.dc.ideal"),
                "DC voltage source · 10 V", "V", "V",
                ParameterSpec.Symmetric("V", "V", 10.0, 1.0, Supply),
                true, Solver.ElementKind.VoltageSource, "V", TwoPins("pos", "neg"),
                PartCategory.Sources, SourceModule),

            new PartTemplate(new ComponentDefinitionId("source.current.ideal"),
                "DC current source · 1 mA", "I", "A",
                ParameterSpec.Symmetric("I", "A", 1e-3, 1.0, Supply),
                true, Solver.ElementKind.CurrentSource, "I", TwoPins("pos", "neg"),
                PartCategory.Sources, SourceModule),

            new PartTemplate(new ComponentDefinitionId("resistor.metal-film"),
                "Resistor · 1 kΩ metal film", "R", "ohm",
                ParameterSpec.Symmetric("R", "ohm", 1e3, 5.0, Estimated),
                false, Solver.ElementKind.Resistor, "R", TwoPins("1", "2"),
                PartCategory.Passives, AxialResistor),

            new PartTemplate(new ComponentDefinitionId("resistor.carbon-film"),
                "Resistor · 10 kΩ carbon film", "R", "ohm",
                ParameterSpec.Symmetric("R", "ohm", 10e3, 5.0, Estimated),
                false, Solver.ElementKind.Resistor, "R", TwoPins("1", "2"),
                PartCategory.Passives, AxialResistor),

            new PartTemplate(new ComponentDefinitionId("resistor.jumper.ideal"),
                "0 Ω link · ideal jumper", "R", "ohm",
                ParameterSpec.Exact("R", "ohm", 0.0, Estimated),
                false, Solver.ElementKind.Resistor, "R", TwoPins("1", "2"),
                PartCategory.Passives, AxialResistor),

            new PartTemplate(new ComponentDefinitionId("capacitor.ceramic.x7r"),
                "Capacitor · 100 nF ceramic disc", "C", "F",
                ParameterSpec.Symmetric("C", "F", 100e-9, 10.0, Estimated10),
                false, Solver.ElementKind.Capacitor, "C", TwoPins("1", "2"),
                PartCategory.Passives, CeramicDisc),

            new PartTemplate(new ComponentDefinitionId("capacitor.electrolytic.generic"),
                "Capacitor · configurable oxide aluminium can", "C", "F",
                OxideCapacitorModel.Educational("capacitor.electrolytic.generic").Primary(),
                false, Solver.ElementKind.Capacitor, "C", TwoPins("positive", "negative"),
                PartCategory.Passives, Electrolytic),

            new PartTemplate(new ComponentDefinitionId("inductor.wirewound"),
                "Inductor · configurable axial winding", "L", "H",
                WoundInductorModel.Educational("inductor.wirewound").Primary(),
                false, Solver.ElementKind.Inductor, "L", TwoPins("1", "2"),
                PartCategory.Passives, AxialInductor),

            new PartTemplate(new ComponentDefinitionId("diode.switching.generic"),
                "Silicon switching diode · generic Shockley", "D", "A",
                ParameterSpec.Exact("Is", "A", 2.52e-9, GenericDiode),
                false, Solver.ElementKind.Resistor, "D", TwoPins("anode", "cathode"),
                PartCategory.Semiconductors, AxialDiode, true,
                ParameterSpec.Exact("n", "", 1.752, GenericDiode),
                ParameterSpec.Exact("Rs", "ohm", 0.568, GenericDiode)),

            new PartTemplate(new ComponentDefinitionId("led.red.generic"),
                "Red LED · generic Shockley junction", "D", "A",
                ParameterSpec.Exact("Is", "A", 1e-20, GenericLed),
                false, Solver.ElementKind.Resistor, "D", TwoPins("anode", "cathode"),
                PartCategory.Semiconductors, Led5mm, true,
                ParameterSpec.Exact("n", "", 2.0, GenericLed),
                ParameterSpec.Exact("Rs", "ohm", 10.0, GenericLed))
        }));

        private static IList<PinDefinition> TwoPins(string first, string second)
        {
            return new[]
            {
                new PinDefinition(first, PinElectricalType.Passive, 1),
                new PinDefinition(second, PinElectricalType.Passive, 2)
            };
        }

        public static PartTemplate Find(ComponentDefinitionId definition)
        {
            for (int i = 0; i < All.Length; i++)
                if (All[i].Definition.Equals(definition)) return All[i];
            return null;
        }

        public static PartTemplate Resolve(ComponentInstance component,ValueMap values)
        {
            if(component==null) return null;
            var basis=Find(component.Definition);
            if(basis==null) return null;
            PartValue value;
            if(values==null||!values.TryGet(component.Id,out value)||value.SourceDefinition==null) return basis;
            value.SourceDefinition.RequireBase(component.Definition);
            return value.SourceDefinition.ResolveTemplate(value);
        }

        public static PartValue DefaultValueOrNull(ComponentDefinitionId definition)
        {
            PartTemplate template = Find(definition);
            return template == null ? null : template.NewValue();
        }
    }
}
