using System;
using Enf.OcsFFT.Core.Lab.Domain;

namespace Enf.OcsFFT.Core.Lab.Editing
{
    /// <summary>Typed document commands. No live solver or WPF dependencies.</summary>
    public static class WorkbenchValueCommands
    {
        private static PartValue Require(LabProject source, ComponentInstanceId owner,
            out PartTemplate template)
        {
            if(source == null) throw new ArgumentNullException(nameof(source));
            var component = source.Graph.Component(owner)
                ?? throw new ArgumentException("Selected native owner no longer exists.");
            if(source.PhysicalParts.TryGet(owner, out _))
                throw new ArgumentException("Use the retained construction editor for this part.");
            template = PartLibrary.Resolve(component, source.Values)
                ?? throw new ArgumentException("Selected definition has no supported native model.");
            if(!source.Values.TryGet(owner, out var value))
                throw new ArgumentException("Selected component has no configured native value.");
            return value;
        }

        private static void RequireEvidence(Provenance evidence)
        {
            if(string.IsNullOrWhiteSpace(evidence?.Reference))
                throw new ArgumentException("Explicit evidence for authored coefficients is required.");
        }

        public static bool GeometryOwnsNominal(PartValue value)
        {
            if(value == null) throw new ArgumentNullException(nameof(value));
            var passive = value.Passive;
            return value.Potentiometer != null || value.Magnetic != null
                || passive?.Tuning != null || passive?.Winding != null
                || passive?.Construction != null || passive?.FilmRoll != null
                || passive?.Layered != null || passive?.Oxide != null
                || passive?.DoubleLayer != null;
        }

        public static WorkbenchValueDraft Nominal(LabProject source, ComponentInstanceId owner,
            double entered, Provenance evidence)
        {
            RequireEvidence(evidence);
            if(!double.IsFinite(entered)) throw new ArgumentException("Finite authored value required.");
            var previous = Require(source, owner, out var template);
            if(GeometryOwnsNominal(previous))
                throw new ArgumentException("Construction owns the nominal coefficient. Use its dedicated geometry/model editor; a typed label cannot replace it.");
            if(previous.SourceDefinition?.Network != null)
                throw new ArgumentException("Literal native source topology cannot be scaled through a nominal label.");
            var current = template.IsDiode ? previous.Primary : previous.Source ?? previous.Primary;
            if(current == null) throw new ArgumentException("No supported nominal coefficient exists.");
            bool signed = !template.IsDiode && (current.Name == "V" || current.Name == "I");
            bool positive = current.Name == "C" || current.Name == "L" || current.Name == "Is";
            if(!signed && entered < 0 || positive && entered <= 0)
                throw new ArgumentException("Authored coefficient is outside its signed/positive domain.");
            var parameter = ParameterSpec.Exact(current.Name, current.Unit, entered, evidence);
            PartValue replacement;
            if(template.IsDiode)
            {
                replacement = new PartValue(parameter, previous.Source, previous.SeriesResistance,
                    sourceDefinition:previous.SourceDefinition, junction:previous.Junction);
            }
            else if(template.IsSource)
            {
                replacement = new PartValue(null, parameter, previous.SeriesResistance);
            }
            else
            {
                replacement = new PartValue(parameter, seriesResistance:previous.SeriesResistance,
                    passive:previous.Passive, sourceDefinition:previous.SourceDefinition);
            }
            return WorkbenchValueDraft.Prepare(source, owner, replacement, "Set native nominal coefficient");
        }

        public static WorkbenchValueDraft DiodeCoefficients(LabProject source,
            ComponentInstanceId owner, double emission, double seriesResistance, Provenance evidence)
        {
            RequireEvidence(evidence);
            var previous = Require(source, owner, out var template);
            if(!template.IsDiode)
                throw new ArgumentException("Emission and series resistance apply only to a supported diode.");
            if(!double.IsFinite(emission) || emission <= 0)
                throw new ArgumentException("Finite positive diode emission coefficient required.");
            if(!double.IsFinite(seriesResistance) || seriesResistance < 0)
                throw new ArgumentException("Finite nonnegative diode series resistance required.");
            if(previous.SourceDefinition?.Network != null)
                throw new ArgumentException("Literal source topology requires explicit network revision, not generic diode coefficients.");
            var n = ParameterSpec.Exact("n", "", emission, evidence);
            var rs = ParameterSpec.Exact("Rs", "ohm", seriesResistance, evidence);
            var replacement = new PartValue(previous.Primary, n, rs,
                sourceDefinition:previous.SourceDefinition, junction:previous.Junction);
            return WorkbenchValueDraft.Prepare(source, owner, replacement, "Set native diode coefficients");
        }

        public static WorkbenchValueDraft Junction(LabProject source,
            ComponentInstanceId owner, JunctionExtension extension)
        {
            if(extension == null) throw new ArgumentNullException(nameof(extension));
            var previous = Require(source, owner, out var template);
            if(!template.IsDiode)
                throw new ArgumentException("A junction extension cannot replace a passive/source topology.");
            var replacement = new PartValue(previous.Primary, previous.Source,
                previous.SeriesResistance, sourceDefinition:previous.SourceDefinition, junction:extension);
            return WorkbenchValueDraft.Prepare(source, owner, replacement, "Configure native junction construction");
        }
    }
}
