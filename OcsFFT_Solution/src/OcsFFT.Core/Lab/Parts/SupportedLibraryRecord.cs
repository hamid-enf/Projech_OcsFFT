using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Enf.OcsFFT.Core.Lab.Domain;

namespace Enf.OcsFFT.Core.Lab.Parts
{
    /// <summary>
    /// A discovery record retains model identity separately from source identity.
    /// This is not an authorization object and cannot publish a graph component.
    /// </summary>
    public sealed class SupportedLibraryRecord
    {
        public PartTemplate Template { get; }
        public DiscreteSourceDefinition Source { get; }
        public string Key { get; }
        public string Name { get; }
        public string Family => Template.LibraryFamily;
        public string Subgroup => Template.LibrarySubgroup;
        public string Category { get; }
        public string Evidence { get; }
        public string Definition { get; }
        public string Package { get; }
        public string DefinitionAndPackage => Definition + " / " + Package;
        public string Manufacturer => Source?.Manufacturer ?? "";
        public string PartNumber => Source?.PartNumber ?? "";
        public string Revision => Source?.Revision ?? "";
        public string Digest => Source?.Sha256 ?? "";
        public bool IsExactIdentity => Source != null;
        public string PinSearch { get; }
        public string SearchText { get; }
        public string PlacementRoute { get; }
        public string ModelBoundary { get; }
        public int PinCount => Template.Pins.Count;
        public PartFootprint Footprint => Source?.Footprint ?? Template.Footprint;
        public IReadOnlyList<LibraryPinRow> Pins { get; }
        public IReadOnlyList<LibraryQuantityRow> Quantities { get; }
        public IReadOnlyList<LibraryDimensionRow> Dimensions { get; }
        public IReadOnlyList<LibraryEvidenceRow> Sources { get; }

        public SupportedLibraryRecord(PartTemplate template, DiscreteSourceDefinition source = null)
        {
            Template = template ?? throw new ArgumentNullException(nameof(template));
            if (source != null && source.BaseDefinition != template.Definition.Value)
                throw new ArgumentException("Exact source identity must retain its supported base definition.", nameof(source));
            Source = source;
            Definition = template.Definition.Value;
            Key = source == null ? "template:" + Definition : "source:" + source.Identity;
            Name = source == null ? template.TechnologyName : source.Manufacturer + " / " + source.PartNumber;
            Category = template.Category.ToString();
            Evidence = source == null ? "Generic / educational supported model" : "Exact identity · owner source assertion";
            PlacementRoute = source != null
                ? "Review source and acknowledge declared physics, then place"
                : template.IsSource ? "Place source, then configure source controls" : "Configure supported model, then place";
            ModelBoundary = Boundary(template, source);
            Pins = template.Pins.Select(pin => new LibraryPinRow(pin)).ToList().AsReadOnly();
            PinSearch = string.Join(" ", Pins.Select(pin => pin.Name + " " + pin.Type));
            SearchText = string.Join(" ", Name, template.Label, Category, Definition, PackageName(source, template),
                Manufacturer, PartNumber, Evidence, PinSearch, Family, Subgroup, source?.Technology ?? "");
            Package = PackageName(source, template);
            Dimensions = Geometry(Footprint);
            Sources = EvidenceRows(source);
            Quantities = ParameterRows(template, source);
        }

        private static string PackageName(DiscreteSourceDefinition source, PartTemplate template)
        {
            return (source?.Footprint ?? template.Footprint).PackageId;
        }

        private static string Boundary(PartTemplate template, DiscreteSourceDefinition source)
        {
            if (source != null)
                return "Source-asserted coefficients and geometry; no manufacturer authentication. "
                    + "Source conditions and limitations remain authoritative. A digest match does not validate physics.";
            if (template.IsSource)
                return "Implemented source template; equipment appearance is not a measured instrument calibration.";
            if (PotentiometerModel.Supports(template.Definition.Value))
                return "Explicit potentiometer construction; terminal roles are not a two-terminal resistor substitution.";
            if (MagneticAssemblyModel.IsDefinition(template.Definition.Value))
                return "Explicit winding model; scalar L alone does not describe all winding interactions.";
            if (RgbLedModel.IsDefinition(template.Definition.Value))
                return "Explicit multi-branch RGB construction; common-terminal polarity and each branch remain independent.";
            if (template.IsDiode)
                return "Only declared junction laws are supported. A diode family or package never enables missing reverse, charge or optical physics.";
            return "Declared educational passive equivalent; unmodeled package effects, limits and manufacturer qualification are not inferred.";
        }

        private static IReadOnlyList<LibraryDimensionRow> Geometry(PartFootprint footprint)
        {
            return new List<LibraryDimensionRow>
            {
                new LibraryDimensionRow("body.length", "Body length", footprint.BodyLengthM),
                new LibraryDimensionRow("body.width", "Body width", footprint.BodyWidthM),
                new LibraryDimensionRow("body.height", "Body height", footprint.BodyHeightM),
                new LibraryDimensionRow("placement.pitch", "Placement pin pitch", footprint.PinPitchM),
                new LibraryDimensionRow("lead.diameter", "Lead diameter", footprint.LeadDiameterM)
            }.AsReadOnly();
        }

        private static IReadOnlyList<LibraryQuantityRow> ParameterRows(PartTemplate template, DiscreteSourceDefinition source)
        {
            var rows = new List<LibraryQuantityRow>();
            PartValue value = source == null ? template.NewValue() : source.CreateValue();
            Add(rows, "primary", value.Primary);
            Add(rows, "source", value.Source);
            Add(rows, "seriesResistance", value.SeriesResistance);
            if (value.Passive != null)
            {
                foreach (string key in PassiveModel.Keys)
                    Add(rows, "passive." + key, value.Passive[key]);
            }
            return rows.AsReadOnly();
        }

        private static void Add(List<LibraryQuantityRow> rows, string key, ParameterSpec spec)
        {
            if (spec != null) rows.Add(new LibraryQuantityRow(key, spec));
        }

        private static IReadOnlyList<LibraryEvidenceRow> EvidenceRows(DiscreteSourceDefinition source)
        {
            var rows = new List<LibraryEvidenceRow>();
            if (source == null)
            {
                rows.Add(new LibraryEvidenceRow("Identity", "Generic educational model", "No exact ordering number is claimed."));
                rows.Add(new LibraryEvidenceRow("Qualification", "Not manufacturer-qualified", "A supported solver definition is not a qualification certificate."));
            }
            else
            {
                rows.Add(new LibraryEvidenceRow("Identity", source.Identity, "Exact spelling retained from the owner source assertion."));
                rows.Add(new LibraryEvidenceRow("Revision", source.Revision, "Revision of the imported assertion."));
                rows.Add(new LibraryEvidenceRow("Definition digest", source.Sha256, "Digest of imported JSON; not manufacturer authentication."));
                rows.Add(new LibraryEvidenceRow("Electrical source", source.ElectricalUrl, source.ElectricalLocator));
                rows.Add(new LibraryEvidenceRow("Electrical digest", source.ElectricalSha256, "Expected source bytes; inspect actual bytes in the source shelf."));
                rows.Add(new LibraryEvidenceRow("Mechanical source", source.MechanicalUrl, source.MechanicalLocator));
                rows.Add(new LibraryEvidenceRow("Mechanical digest", source.MechanicalSha256, "Independent mechanical document assertion."));
                rows.Add(new LibraryEvidenceRow("Conditions", source.Conditions, "Do not extrapolate outside stated conditions."));
                rows.Add(new LibraryEvidenceRow("Limitations", source.Limitations, "Omissions remain omissions after import."));
                rows.Add(new LibraryEvidenceRow("Permission", source.Permission, "Owner assertion; not independently verified."));
            }
            return rows.AsReadOnly();
        }
    }

    public sealed class LibraryPinRow
    {
        public string Name { get; }
        public string Type { get; }
        public int DisplayOrder { get; }
        public string IdentityRule => "Named template terminal; display order is not an identity or manufacturer pin map.";

        internal LibraryPinRow(PinDefinition pin)
        {
            Name = pin.Name;
            Type = pin.Type.ToString();
            DisplayOrder = pin.Number;
        }
    }

    public sealed class LibraryQuantityRow
    {
        public string Key { get; }
        public string Name { get; }
        public string Unit { get; }
        public double Minimum { get; }
        public double Nominal { get; }
        public double Maximum { get; }
        public string Origin { get; }
        public string Reference { get; }
        public string Locator { get; }
        public string Revision { get; }
        public string ValueValidity { get; }
        public string FrequencyValidity { get; }
        public string Bounds => Format(Minimum) + " / " + Format(Nominal) + " / " + Format(Maximum);

        internal LibraryQuantityRow(string key, ParameterSpec spec)
        {
            Key = key;
            Name = spec.Name;
            Unit = spec.Unit;
            Minimum = spec.Min;
            Nominal = spec.Typ;
            Maximum = spec.Max;
            ValueValidity = LibraryModelNarrative.Range(spec.Validity);
            FrequencyValidity = LibraryModelNarrative.Range(spec.FrequencyValidity);
            Origin = spec.Provenance.Source.ToString();
            Reference = spec.Provenance.Reference;
            Locator = spec.Provenance.PageOrFigure;
            Revision = spec.Provenance.Revision;
        }

        private static string Format(double number)
        {
            return number.ToString("R", CultureInfo.InvariantCulture);
        }
    }

    public sealed class LibraryDimensionRow
    {
        public string Key { get; }
        public string Name { get; }
        public double Metres { get; }
        public double Millimetres => Metres * 1000;
        public string Declaration => "Declared nominal geometry, not a toleranced manufacturer envelope.";

        internal LibraryDimensionRow(string key, string name, double metres)
        {
            Key = key;
            Name = name;
            Metres = metres;
        }
    }

    public sealed class LibraryEvidenceRow
    {
        public string Subject { get; }
        public string Value { get; }
        public string Boundary { get; }

        internal LibraryEvidenceRow(string subject, string value, string boundary)
        {
            Subject = subject;
            Value = value;
            Boundary = boundary;
        }
    }
}
