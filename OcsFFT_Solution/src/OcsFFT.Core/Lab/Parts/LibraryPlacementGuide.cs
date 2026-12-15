using System;
using System.Collections.Generic;
using System.Text;
using Enf.OcsFFT.Core.Lab.Domain;

namespace Enf.OcsFFT.Core.Lab.Parts
{
    /// <summary>
    /// Explains the retained configuration/placement path without executing it.
    /// Required future checks are never rendered as already-passed checks.
    /// </summary>
    public sealed class LibraryPlacementGuide
    {
        public SupportedLibraryRecord Record { get; }
        public IReadOnlyList<LibraryPlacementStep> Steps { get; }

        public LibraryPlacementGuide(SupportedLibraryRecord record)
        {
            Record = record ?? throw new ArgumentNullException(nameof(record));
            var steps = new List<LibraryPlacementStep>();
            steps.Add(new LibraryPlacementStep(1, "Retain selected identity", "Discovery selection only",
                record.Key, "No nearby part number, first family member or matching package is selected as a substitute."));
            if (record.IsExactIdentity)
            {
                steps.Add(new LibraryPlacementStep(2, "Review exact source assertion", "Explicit owner review required",
                    record.Source.Manufacturer + " / " + record.Source.PartNumber,
                    "The existing source shelf requires acknowledgement. Document-byte checks do not authenticate the manufacturer or prove model validity."));
            }
            else
            {
                steps.Add(new LibraryPlacementStep(2, "Configure supported model", "Configuration remains pending",
                    Configuration(record), "Canceling configuration must leave the graph unchanged. A generic model never acquires a manufacturer identity by changing its nominal value."));
            }
            steps.Add(new LibraryPlacementStep(3, "Check actual board insertion", "Performed only during placement",
                "Use retained footprint and complete named terminal inventory",
                "The browser does not reserve holes or promise a fit. Placement checks original fixed leads first; incompatible retained packages may use a separate visible DIP carrier with explicit device-pin to header mapping. Original package pitch is never changed."));
            steps.Add(new LibraryPlacementStep(4, "Publish graph, value and placement together", "Performed only during placement",
                "Existing placement transaction", "An insertion refusal must not leave a hidden graph-only or value-only component behind."));
            steps.Add(new LibraryPlacementStep(5, "Wire and analyze the actual graph", "Not performed by discovery",
                "Wire free holes and use the implemented analysis controls",
                "Discovery and consistency review are not proof of electrical connectivity, support validity, convergence or a passing self-test."));
            Steps = steps.AsReadOnly();
        }

        private static string Configuration(SupportedLibraryRecord record)
        {
            var template = record.Template;
            if (template.IsSource)
                return "Place the existing source template, then configure its retained supply or generator controls.";
            if (PotentiometerModel.Supports(record.Definition))
                return "Retain all potentiometer terminals and its dedicated construction controls; do not collapse the model to a two-terminal resistor.";
            if (MagneticAssemblyModel.IsDefinition(record.Definition))
                return "Use the retained magnetic construction editor, winding identities and coupling data.";
            if (RgbLedModel.IsDefinition(record.Definition))
                return "Use the RGB construction editor; retain the common terminal and all independent color branches.";
            if (record.Definition == "diode.pin.carrier.educational")
                return "Use the retained PIN carrier editor; declared carrier/contact/bulk parameters remain explicit.";
            if (template.IsDiode)
                return "Use the existing junction-specific editor, with only the physics actually declared by this definition.";
            if (record.Definition == "resistor.jumper.ideal")
                return "Retain the explicit ideal-jumper definition; do not infer nonzero parasitics or manufacturer calibration.";
            return "Use the existing passive configuration flow and its specialized construction editor where applicable.";
        }

        public string Describe()
        {
            var text = new StringBuilder();
            text.AppendLine("PLACEMENT PATH — EXPLANATION, NOT AN EXECUTED PREFLIGHT");
            text.AppendLine(Record.Name);
            text.AppendLine("No graph, value, seating, source document or numerical solver operation has been performed by this guide.");
            foreach (var step in Steps)
            {
                text.AppendLine();
                text.Append(step.Order).Append(". ").AppendLine(step.Action);
                text.Append("State: ").AppendLine(step.State);
                text.AppendLine(step.Detail);
                text.AppendLine(step.Boundary);
            }
            return text.ToString();
        }
    }

    public sealed class LibraryPlacementStep
    {
        public int Order { get; }
        public string Action { get; }
        public string State { get; }
        public string Detail { get; }
        public string Boundary { get; }

        internal LibraryPlacementStep(int order, string action, string state, string detail, string boundary)
        {
            Order = order;
            Action = action;
            State = state;
            Detail = detail;
            Boundary = boundary;
        }
    }
}
