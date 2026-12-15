using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;

namespace Enf.OcsFFT.Core.Lab.Parts
{
    /// <summary>
    /// Discovery-only consistency review. A clean result never bypasses seating,
    /// graph validation, source acknowledgement or the numerical solver.
    /// </summary>
    public sealed class SupportedLibraryReview
    {
        public SupportedLibraryRecord Record { get; }
        public IReadOnlyList<LibraryReviewFinding> Findings { get; }
        public int Warnings => Findings.Count(row => row.Level == "Warning");
        public int Errors => Findings.Count(row => row.Level == "Error");

        public SupportedLibraryReview(SupportedLibraryRecord record)
        {
            Record = record ?? throw new ArgumentNullException(nameof(record));
            var findings = new List<LibraryReviewFinding>();
            Identity(record, findings);
            Terminals(record, findings);
            Geometry(record, findings);
            Quantities(record, findings);
            Source(record, findings);
            findings.Add(new LibraryReviewFinding("Info", "placement.transaction",
                "Actual placement remains transactional", "Discovery does not reserve board seats or install values. Placement may still be refused by graph and seating checks."));
            Findings = findings.AsReadOnly();
        }

        private static void Identity(SupportedLibraryRecord record, List<LibraryReviewFinding> findings)
        {
            if (string.IsNullOrWhiteSpace(record.Definition))
                findings.Add(new LibraryReviewFinding("Error", "identity.definition", "Missing supported definition", "No alternate definition is inferred."));
            if (string.IsNullOrWhiteSpace(record.Name))
                findings.Add(new LibraryReviewFinding("Warning", "identity.name", "Missing display name", "The stable definition remains the model identity."));
            findings.Add(new LibraryReviewFinding("Info", "identity.evidence", record.Evidence, record.ModelBoundary));
            if (!record.IsExactIdentity)
                findings.Add(new LibraryReviewFinding("Warning", "identity.generic", "No exact ordering number is claimed",
                    "A technology name is not a manufacturer part number. Use the exact-source review workflow for an imported assertion."));
        }

        private static void Terminals(SupportedLibraryRecord record, List<LibraryReviewFinding> findings)
        {
            if (record.PinCount == 0)
                findings.Add(new LibraryReviewFinding("Error", "pins.empty", "No declared terminals", "A browser cannot invent a terminal inventory."));
            foreach (var group in record.Pins.GroupBy(pin => pin.Name, StringComparer.Ordinal))
            {
                if (string.IsNullOrWhiteSpace(group.Key))
                    findings.Add(new LibraryReviewFinding("Error", "pins.unnamed", "A terminal has no name", "Terminal names must be explicit."));
                if (group.Count() > 1)
                    findings.Add(new LibraryReviewFinding("Error", "pins.duplicate", "Duplicate named terminal: " + group.Key, "Display order cannot disambiguate an electrical terminal identity."));
            }
            findings.Add(new LibraryReviewFinding("Info", "pins.map", "Named template terminals, not an inferred manufacturer map",
                "Terminal display order and package appearance do not authenticate a physical pin-number assignment."));
            if (record.PinCount > 2)
                findings.Add(new LibraryReviewFinding("Info", "pins.multi", "Multi-terminal model",
                    "All declared terminals must be retained by the configuration and placement path; reducing it to two leads changes the model."));
        }

        private static void Geometry(SupportedLibraryRecord record, List<LibraryReviewFinding> findings)
        {
            foreach (var dimension in record.Dimensions)
            {
                if (!double.IsFinite(dimension.Metres) || dimension.Metres <= 0)
                    findings.Add(new LibraryReviewFinding("Error", dimension.Key, "Invalid declared dimension: " + dimension.Name,
                        "Dimensions must remain finite, positive and explicitly expressed in metres internally."));
            }
            if (record.Footprint.IsSmdCarrier)
                findings.Add(new LibraryReviewFinding("Warning", "geometry.carrier", "Educational SMD carrier",
                    "The visible/seated carrier is not the bare commercial SMD footprint. Its placement pitch must not be exported as a manufacturer land pattern."));
            if (record.Footprint.LeadDiameterM >= Math.Min(record.Footprint.BodyWidthM, record.Footprint.BodyHeightM))
                findings.Add(new LibraryReviewFinding("Warning", "geometry.lead", "Lead/body proportions need review",
                    "This discovery warning does not alter geometry or decide whether a seat is available."));
            findings.Add(new LibraryReviewFinding("Info", "geometry.nominal", "Nominal geometry only",
                "Declared body size and pitch do not include a toleranced envelope, collision clearance certificate or manufacturer forming instructions."));
        }

        private static void Quantities(SupportedLibraryRecord record, List<LibraryReviewFinding> findings)
        {
            if (record.Quantities.Count == 0)
                findings.Add(new LibraryReviewFinding("Warning", "quantities.empty", "No scalar quantities exposed",
                    "Specialized stateful model data may still exist; absence in this table does not mean a zero-valued model."));
            foreach (var row in record.Quantities)
            {
                if (!double.IsFinite(row.Minimum) || !double.IsFinite(row.Nominal) || !double.IsFinite(row.Maximum))
                    findings.Add(new LibraryReviewFinding("Warning", "quantity." + row.Key + ".finite", "Non-finite declared bound: " + row.Name,
                        "The browser preserves the declaration and does not fabricate a finite replacement."));
                if (row.Minimum > row.Nominal || row.Nominal > row.Maximum)
                    findings.Add(new LibraryReviewFinding("Error", "quantity." + row.Key + ".order", "Bounds are out of order: " + row.Name,
                        "Minimum, nominal and maximum must be reviewed at the model source."));
                if (string.IsNullOrWhiteSpace(row.Reference))
                    findings.Add(new LibraryReviewFinding("Warning", "quantity." + row.Key + ".reference", "Missing reference: " + row.Name,
                        "No source citation is inferred from a neighboring parameter."));
            }
            findings.Add(new LibraryReviewFinding("Info", "quantities.bounds", "Bounds are not an operating result",
                "The table is not a sweep, uncertainty propagation, tolerance distribution or model-validity proof."));
        }

        private static void Source(SupportedLibraryRecord record, List<LibraryReviewFinding> findings)
        {
            var source = record.Source;
            if (source == null) return;
            findings.Add(new LibraryReviewFinding("Warning", "source.authorship", "Owner assertion, not manufacturer authentication",
                "Even matching local document digests do not establish authorship, license or correctness of extracted coefficients."));
            if (source.BaseDefinition != record.Definition)
                findings.Add(new LibraryReviewFinding("Error", "source.base", "Source/base identity mismatch", "Do not substitute a nearby supported definition."));
            if (string.IsNullOrWhiteSpace(source.Conditions))
                findings.Add(new LibraryReviewFinding("Error", "source.conditions", "Missing source conditions", "Conditions must not be borrowed from another part."));
            if (string.IsNullOrWhiteSpace(source.Limitations))
                findings.Add(new LibraryReviewFinding("Error", "source.limitations", "Missing limitations", "Missing limits are not unlimited validity."));
            findings.Add(new LibraryReviewFinding("Info", "source.documents", "Two independently attributed document roles",
                "Electrical locator: " + source.ElectricalLocator + "; mechanical locator: " + source.MechanicalLocator));
            findings.Add(new LibraryReviewFinding("Info", "source.network", "No document downloaded by discovery",
                "Use the existing source shelf to inspect local source bytes and explicitly acknowledge the retained definition."));
        }

        public string Describe()
        {
            var text = new StringBuilder();
            text.AppendLine("DISCOVERY CONSISTENCY REVIEW — NOT PLACEMENT AUTHORIZATION");
            text.AppendLine(Record.Name);
            foreach (var finding in Findings)
            {
                text.AppendLine();
                text.Append('[').Append(finding.Level).Append("] ").Append(finding.Key).Append(" · ").AppendLine(finding.Message);
                text.AppendLine(finding.Boundary);
            }
            return text.ToString();
        }
    }

    public sealed class LibraryReviewFinding
    {
        public string Level { get; }
        public string Key { get; }
        public string Message { get; }
        public string Boundary { get; }

        internal LibraryReviewFinding(string level, string key, string message, string boundary)
        {
            Level = level;
            Key = key;
            Message = message;
            Boundary = boundary;
        }
    }
}
