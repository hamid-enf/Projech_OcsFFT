using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Globalization;
using System.Linq;
using Enf.OcsFFT.Core.Lab.Analysis;
using Enf.OcsFFT.Core.Lab.Domain;

namespace Enf.OcsFFT.Core.Lab.Parts
{
    /// <summary>
    /// One selectable existing solver model. Discovery metadata never replaces
    /// the native value or the retained physical construction used for placement.
    /// </summary>
    public sealed class AnalogCatalogEntry
    {
        public string Key { get; }
        public string Name { get; }
        public string Family { get; }
        public string Subgroup { get; }
        public string Description { get; }
        public string Package { get; }
        public string Defaults { get; }
        public string Evidence { get; }
        public string SearchText { get; }
        public string PlacementHint { get; }
        public string ModelHint { get; }
        public string ReferencePrefix { get; }
        public PartTemplate Template { get; }
        public DiscreteSourceDefinition Source { get; }
        public ProjectPhysicalPart PhysicalPart { get; }
        public bool IsPhysical => PhysicalPart != null;
        public bool IsExactSource => Source != null;
        public int PinCount => PinNames.Count;
        public IReadOnlyList<string> PinNames { get; }
        public IReadOnlyList<AnalogCatalogQuantity> Quantities { get; }
        public double Length { get; }
        public double Width { get; }
        public double Height { get; }

        private AnalogCatalogEntry(
            string key,
            string name,
            string family,
            string subgroup,
            string description,
            string package,
            string defaults,
            string evidence,
            string referencePrefix,
            PartTemplate template,
            DiscreteSourceDefinition source,
            ProjectPhysicalPart physical,
            IEnumerable<string> pins,
            IEnumerable<AnalogCatalogQuantity> quantities,
            double length,
            double width,
            double height)
        {
            if (string.IsNullOrWhiteSpace(key))
                throw new ArgumentException("A stable catalog key is required.", nameof(key));
            if ((template == null) == (physical == null))
                throw new ArgumentException("A catalog row must have exactly one real placement route.");
            Key = key;
            Name = name;
            Family = family;
            Subgroup = subgroup;
            Description = description;
            Package = package;
            Defaults = defaults;
            Evidence = evidence;
            ReferencePrefix = referencePrefix;
            Template = template;
            Source = source;
            PhysicalPart = physical;
            PinNames = Array.AsReadOnly(pins.ToArray());
            Quantities = new ReadOnlyCollection<AnalogCatalogQuantity>(quantities.ToList());
            Length = length;
            Width = width;
            Height = height;
            PlacementHint = physical == null
                ? "Place inserts this configured default into free compatible breadboard holes. No configuration dialog is required."
                : "Place checks original fixed leads first, then a separate visible DIP breakout with explicit named pin mapping. If neither fits free compatible holes, the unchanged package remains beside the board for named-terminal wiring.";
            ModelHint = physical == null
                ? "Uses the existing component value and compiled circuit law. Edit parameters after placement if needed."
                : "Uses the existing retained electrical/thermal/state model on the main graph. Main Play advances the shared physical solver; this is not a separate demo.";
            SearchText = string.Join(" ", new[]
            {
                Name,
                Key,
                Family,
                Subgroup,
                Description,
                Package,
                Defaults,
                string.Join(" ", PinNames),
                AnalogCatalogTaxonomy.Aliases(Family, Subgroup)
            });
        }

        public static AnalogCatalogEntry Native(PartTemplate template, DiscreteSourceDefinition source = null)
        {
            if (template == null || template.IsSource)
                throw new ArgumentException("A supported non-source component template is required.");
            if (source != null && source.BaseDefinition != template.Definition.Value)
                throw new ArgumentException("Source and supported base model disagree.");
            PartValue value = source == null ? template.NewValue() : source.CreateValue();
            var footprint = source?.Footprint ?? template.Footprint;
            string name = source == null
                ? template.TechnologyName
                : source.Manufacturer + " / " + source.PartNumber;
            var quantities = value.All().Select(AnalogCatalogQuantity.FromParameter).ToArray();
            string defaults = Format(value.Primary.Typ) + " " + value.Primary.Unit;
            if (template.IsDiode)
                defaults = "Configured junction · " + template.TechnologyName;
            string evidence = source == null
                ? "Generic / educational model — not a manufacturer-qualified part"
                : "Source-bound identity — owner-supplied evidence, not independent manufacturer verification";
            return new AnalogCatalogEntry(
                source == null ? "native:" + template.Definition.Value : "source:" + source.Identity,
                name,
                template.LibraryFamily,
                template.LibrarySubgroup,
                source == null ? template.Label : source.Technology + " · " + source.Conditions,
                footprint.PackageId,
                defaults,
                evidence,
                template.ReferencePrefix,
                template,
                source,
                null,
                template.Pins.Select(pin => pin.Name),
                quantities,
                footprint.BodyLengthM,
                footprint.BodyWidthM,
                footprint.BodyHeightM);
        }

        public static AnalogCatalogEntry Retained(ProjectPhysicalCatalogEntry descriptor, ProjectPhysicalPart part)
        {
            if (descriptor == null || part == null)
                throw new ArgumentNullException("Physical catalog descriptor and construction are required.");
            var construction = part.Construction();
            if (!CircuitLabScope.Includes(construction.Analog))
                throw new ArgumentException(CircuitLabScope.DeferredReason);
            var category = AnalogCatalogTaxonomy.Classify(construction);
            string package = AnalogCatalogTaxonomy.Package(construction);
            var quantities = AnalogCatalogQuantities.For(construction);
            return new AnalogCatalogEntry(
                "physical:" + descriptor.Id,
                AnalogCatalogTaxonomy.DisplayName(descriptor, construction),
                category.Family,
                category.Subgroup,
                descriptor.Description,
                package,
                AnalogCatalogTaxonomy.DefaultSummary(construction),
                "Educational retained model — explicit editable assumptions, not manufacturer ratings",
                category.ReferencePrefix,
                null,
                null,
                part,
                part.Pins,
                quantities,
                construction.Analog?.Package.Length ?? construction.Instrumented?.Package.Length ?? construction.Coupled?.Package.Length ?? construction.Length,
                construction.Analog?.Package.Width ?? construction.Instrumented?.Package.Width ?? construction.Coupled?.Package.Width ?? construction.Width,
                construction.Analog?.Package.Height ?? construction.Instrumented?.Package.Height ?? construction.Coupled?.Package.Height ?? construction.Height);
        }

        public PartValue CreateValue()
        {
            if (Template == null)
                throw new InvalidOperationException("A retained construction does not have a legacy scalar value.");
            return Source == null ? Template.NewValue() : Source.CreateValue();
        }

        public string DimensionsText =>
            Format(Length * 1000) + " × " + Format(Width * 1000) + " × " + Format(Height * 1000) + " mm";

        private static string Format(double value)
        {
            return value.ToString("G6", CultureInfo.InvariantCulture);
        }
    }

    public sealed class AnalogCatalogQuantity
    {
        public string Name { get; }
        public string Unit { get; }
        public double Minimum { get; }
        public double Typical { get; }
        public double Maximum { get; }
        public string Basis { get; }
        public string FrequencyBand { get; }

        private AnalogCatalogQuantity(ParameterSpec parameter)
        {
            Name = parameter.Name;
            Unit = parameter.Unit;
            Minimum = parameter.Min;
            Typical = parameter.Typ;
            Maximum = parameter.Max;
            Basis = parameter.Provenance.Source.ToString();
            var band = parameter.FrequencyValidity;
            FrequencyBand = band == null
                ? "No coefficient frequency band declared"
                : (band.Min?.ToString("G6", CultureInfo.InvariantCulture) ?? "open")
                    + " .. " + (band.Max?.ToString("G6", CultureInfo.InvariantCulture) ?? "open") + " Hz";
        }

        public static AnalogCatalogQuantity FromParameter(ParameterSpec parameter)
        {
            if (parameter == null)
                throw new ArgumentNullException(nameof(parameter));
            return new AnalogCatalogQuantity(parameter);
        }
    }
}
