using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;

namespace Enf.OcsFFT.Core.Lab.Parts
{
    public enum ComponentCheckSeverity { Information, Missing, Blocker }
    public sealed class ComponentValidationFinding
    {
        public ComponentCheckSeverity Severity { get; }
        public string Area { get; }
        public string Message { get; }
        public ComponentValidationFinding(ComponentCheckSeverity severity,string area,string message)
        {
            Severity=severity; Area=area; Message=message;
        }
    }
    public sealed class ComponentQuantityInspectionRow
    {
        public string Id { get; internal set; }
        public string Parameter { get; internal set; }
        public string Category { get; internal set; }
        public string Unit { get; internal set; }
        public string Minimum { get; internal set; }
        public string Typical { get; internal set; }
        public string Maximum { get; internal set; }
        public string Status { get; internal set; }
        public string Conditions { get; internal set; }
        public string Reference { get; internal set; }
    }
    public sealed class ExpandedComponentInspection
    {
        public ExpandedComponentPart Part { get; }
        public ComponentPackageRecord Package { get; }
        public ComponentBehaviorRecord Behavior { get; }
        public IReadOnlyList<ComponentValidationFinding> Findings { get; }
        public IReadOnlyList<ComponentQuantityInspectionRow> Quantities { get; }
        public IReadOnlyList<ComponentQuantityInspectionRow> Dimensions { get; }
        public bool CanPlace => false;
        public string PlacementBoundary => "Catalog inspection does not register a solver primitive, project instance, physical seat or electrical connection. Placement is disabled until an explicit reviewed application adapter exists.";
        public ExpandedComponentInspection(ExpandedComponentCatalog catalog,string partId)
        {
            if(catalog==null) throw new ArgumentNullException(nameof(catalog));
            Part=catalog.Part(partId)??throw new ArgumentException("Select an exact extracted catalog part.");
            Package=catalog.Package(Part.PackageId); Behavior=catalog.Behavior(Part.BehaviorId);
            var findings=new List<ComponentValidationFinding>();
            var definition=catalog.Type(Part.TypeId);
            foreach(string required in definition.RequiredQuantities)
            {
                var rows=Part.Quantities.Where(q=>q.Id==required).ToList();
                if(rows.Count==0) findings.Add(new ComponentValidationFinding(ComponentCheckSeverity.Missing,"Electrical/thermal data",required+": no extraction record; Unknown, not zero."));
                else if(!rows[0].IsKnown) findings.Add(new ComponentValidationFinding(ComponentCheckSeverity.Missing,"Electrical/thermal data",required+": "+rows[0].UnknownReason));
            }
            if(Package==null) findings.Add(new ComponentValidationFinding(ComponentCheckSeverity.Blocker,"Physical model","No independent package reference."));
            else
            {
                foreach(string dimension in new[] {"body-length","body-width","body-height"})
                    if(!Package.Dimensions.Any(q=>q.Id==dimension&&q.IsKnown)) findings.Add(new ComponentValidationFinding(ComponentCheckSeverity.Blocker,"Physical model",dimension+": Unknown; no guessed physical mesh."));
                findings.Add(new ComponentValidationFinding(ComponentCheckSeverity.Blocker,"Physical model",Package.Boundary));
                if(Package.Material==null) findings.Add(new ComponentValidationFinding(ComponentCheckSeverity.Missing,"Material","Package material Unknown."));
                if(Package.ManufacturerCadUrl==null) findings.Add(new ComponentValidationFinding(ComponentCheckSeverity.Information,"CAD","No manufacturer CAD reference extracted; no CAD priority claim is made."));
            }
            if(!Part.PinCount.HasValue) findings.Add(new ComponentValidationFinding(ComponentCheckSeverity.Blocker,"Pinout",Part.PinCountUnknownReason));
            findings.Add(new ComponentValidationFinding(ComponentCheckSeverity.Blocker,"Simulation",Behavior?.Boundary??"No registered behavior definition."));
            findings.Add(new ComponentValidationFinding(ComponentCheckSeverity.Blocker,"Placement",PlacementBoundary));
            foreach(var q in Part.Quantities.Concat(Package?.Dimensions??System.Array.Empty<ExtractedQuantity>()))
            {
                if(q.Evidence==null) continue;
                var document=catalog.Document(q.Evidence.DocumentId);
                if(document.Revision==null) AddOnce(findings,"Document",document.Id+": datasheet revision Unknown; extraction revision is separate.");
                if(document.DocumentDate==null) AddOnce(findings,"Document",document.Id+": datasheet date Unknown; retrieval date is not publication date.");
            }
            findings.Add(new ComponentValidationFinding(ComponentCheckSeverity.Information,"Evidence","Source records retain reported table values and references. Schema validation is not independent manufacturer verification, calibration or simulation qualification."));
            Findings=findings.AsReadOnly();
            Quantities=Part.Quantities.Select(q=>Row(catalog,q)).ToList().AsReadOnly();
            Dimensions=(Package?.Dimensions??System.Array.Empty<ExtractedQuantity>()).Select(q=>Row(catalog,q)).ToList().AsReadOnly();
        }
        private static void AddOnce(List<ComponentValidationFinding> findings,string area,string message)
        {
            if(!findings.Any(f=>f.Area==area&&f.Message==message)) findings.Add(new ComponentValidationFinding(ComponentCheckSeverity.Missing,area,message));
        }
        private static ComponentQuantityInspectionRow Row(ExpandedComponentCatalog catalog,ExtractedQuantity q)
        {
            var source=q.Evidence; var document=source==null?null:catalog.Document(source.DocumentId);
            return new ComponentQuantityInspectionRow {
                Id=q.Id,Parameter=q.Name,Category=q.Class.ToString(),Unit=q.Unit,Minimum=Number(q.Minimum),Typical=Number(q.Typical),Maximum=Number(q.Maximum),
                Status=q.Status.ToString(),Conditions=q.IsKnown?q.Conditions:q.Conditions+"; "+q.UnknownReason,
                Reference=source==null?"Unknown":document.Url+" | p. "+source.Page+" | "+source.TableOrFigure+" | "+source.Row
            };
        }
        public string Report()
        {
            var text=new StringBuilder("EXPANDED COMPONENT EXTRACTION / VALIDATION REPORT\n");
            text.Append(Part.Manufacturer).Append(" / ").Append(Part.PartNumber).Append(" / ").AppendLine(Part.Id);
            text.Append("Family ").Append(Part.Family).Append("; type ").AppendLine(Part.TypeId);
            text.Append("Extraction revision ").AppendLine(Part.Revision);
            text.Append("Independent package reference ").Append(Part.PackageId??"Unknown").Append("; independent behavior reference ").AppendLine(Part.BehaviorId??"Unknown");
            text.Append("Ordering source ").Append(Part.OrderingEvidence.DocumentId).Append("; page ").Append(Part.OrderingEvidence.Page).Append("; ").Append(Part.OrderingEvidence.TableOrFigure).Append("; ").AppendLine(Part.OrderingEvidence.Row);
            text.AppendLine(Part.Boundary); text.AppendLine(PlacementBoundary);
            text.AppendLine("PINOUT — function/number references are not a verified physical viewing orientation");
            foreach(var pin in Part.Pins)
                text.Append(pin.Number).Append(": ").Append(pin.Function).Append("; ").Append(pin.ElectricalRole).Append("; ").AppendLine(pin.View);
            text.AppendLine("EXTRACTED ELECTRICAL / THERMAL ROWS — absent min/typ/max slots remain Unknown");
            AppendRows(text,Quantities);
            text.AppendLine("INDEPENDENT PACKAGE DIMENSIONS"); AppendRows(text,Dimensions);
            text.AppendLine("VALIDATION FINDINGS — not runtime or manufacturer qualification");
            foreach(var finding in Findings) text.Append(finding.Severity).Append(" / ").Append(finding.Area).Append(": ").AppendLine(finding.Message);
            return text.ToString();
        }
        private static void AppendRows(StringBuilder text,IEnumerable<ComponentQuantityInspectionRow> rows)
        {
            foreach(var row in rows)
            {
                text.Append(row.Id).Append(" [").Append(row.Category).Append("] min/typ/max ").Append(row.Minimum).Append(" / ").Append(row.Typical).Append(" / ").Append(row.Maximum).Append(' ').AppendLine(row.Unit);
                text.Append("  ").AppendLine(row.Conditions); text.Append("  ").AppendLine(row.Reference);
            }
        }
        public string QuantitiesCsv(bool dimensions=false)
        {
            var text=new StringBuilder("# Inspection-only extraction. Null slots remain Unknown; absolute maximum is not a recommended operating point or a complete SOA.\nid,parameter,category,unit,min,typ,max,status,conditions,reference\n");
            foreach(var row in dimensions?Dimensions:Quantities)
            {
                string[] fields={row.Id,row.Parameter,row.Category,row.Unit,row.Minimum,row.Typical,row.Maximum,row.Status,row.Conditions,row.Reference};
                text.AppendLine(string.Join(",",fields.Select(Csv)));
            }
            return text.ToString();
        }
        private static string Csv(string value)
        {
            string cell=(value??"").Replace("\r"," ").Replace("\n"," ");
            char first=cell.TrimStart().FirstOrDefault();
            if("=+-@\t".IndexOf(first)>=0) cell="'"+cell;
            return "\""+cell.Replace("\"","\"\"")+"\"";
        }
        private static string Number(double? value) => value.HasValue?value.Value.ToString("G17",CultureInfo.InvariantCulture):"Unknown";
    }
    public enum QuantityComparisonOutcome { Unknown, ConditionsDiffer, WithinReportedBounds, OutsideReportedBounds, TypicalOnly }
    public sealed class ComponentQuantityComparison
    {
        public string QuantityId { get; }
        public double MeasuredValue { get; }
        public string Unit { get; }
        public string SuppliedConditions { get; }
        public QuantityComparisonOutcome Outcome { get; }
        public string Boundary { get; }
        public ComponentQuantityComparison(ExtractedQuantity specification,double measuredValue,string unit,string exactConditions)
        {
            if(specification==null||!double.IsFinite(measuredValue)) throw new ArgumentException("Explicit specification and finite observation required.");
            QuantityId=specification.Id; MeasuredValue=measuredValue; Unit=ExpandedRecordRules.Text(unit,40); SuppliedConditions=ExpandedRecordRules.Text(exactConditions,2000);
            if(!specification.IsKnown)
            {
                Outcome=QuantityComparisonOutcome.Unknown; Boundary="No extracted numeric bound; no interpolated/default acceptance."; return;
            }
            if(unit!=specification.Unit||!string.Equals(exactConditions,specification.Conditions,StringComparison.Ordinal))
            {
                Outcome=QuantityComparisonOutcome.ConditionsDiffer; Boundary="Units or explicit test conditions differ. No unit guessing or inferred temperature/frequency/bias equivalence."; return;
            }
            if(!specification.Minimum.HasValue&&!specification.Maximum.HasValue)
            {
                Outcome=QuantityComparisonOutcome.TypicalOnly; Boundary="A typical-only value is not a pass/fail or worst-case bound."; return;
            }
            bool outside=specification.Minimum.HasValue&&measuredValue<specification.Minimum.Value||specification.Maximum.HasValue&&measuredValue>specification.Maximum.Value;
            Outcome=outside?QuantityComparisonOutcome.OutsideReportedBounds:QuantityComparisonOutcome.WithinReportedBounds;
            Boundary=specification.Class==DatasheetQuantityClass.AbsoluteMaximum?
                "Comparison with reported absolute ratings only; being inside these bounds does not establish safe operation, SOA, lifetime or a recommended operating condition.":
                "Comparison with supplied table bounds at exactly declared conditions only. No extrapolation, statistical yield, calibration or device dynamic-model validation.";
        }
    }
}
