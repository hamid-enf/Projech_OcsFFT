using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Globalization;
using System.Text;
using Enf.OcsFFT.Core.Lab.Domain;

namespace Enf.OcsFFT.Core.Lab.Parts
{
    public sealed class DiscreteSourceAuditItem
    {
        public ComponentInstanceId Owner { get; }
        public string Reference { get; }
        public string Identity { get; }
        public string DefinitionSha256 { get; }
        public bool NumericValuesMatch { get; }
        public bool HasPlacement { get; }
        public int SeatedPinCount { get; }
        public string Description { get; }
        internal DiscreteSourceAuditItem(ComponentInstance component,PartValue value,LabProject project)
        {
            Owner=component.Id;
            Reference=component.Reference;
            var source=value.SourceDefinition;
            source.RequireBase(component.Definition);
            Identity=source.Identity;
            DefinitionSha256=source.Sha256;
            NumericValuesMatch=source.HasOriginalElectricalValues(value);
            HasPlacement=project.Placements!=null&&project.Placements.TryGet(component.Id,out _);
            int seated=0;
            foreach(var pin in component.Pins)
                if(project.BreadboardSeats.TryGet(PinId.Of(component.Id,pin.Name),out _)) seated++;
            SeatedPinCount=seated;
            Description=source.Describe(value)+Environment.NewLine+DiscreteSourceComparison.Inspect(value).Describe();
        }
    }
    public sealed class DiscreteSourceAudit
    {
        public IReadOnlyList<DiscreteSourceAuditItem> Items { get; }
        public IReadOnlyList<string> Conflicts { get; }
        public int GenericDiscreteCount { get; }
        public int ModifiedCount { get; }
        public int UnplacedCount { get; }
        public int PartiallySeatedCount { get; }
        private DiscreteSourceAudit(LabProject project)
        {
            project.ValidateDiscreteSources();
            var items=new List<DiscreteSourceAuditItem>();
            var conflicts=new List<string>();
            var revisions=new Dictionary<string,string>(StringComparer.Ordinal);
            int generic=0,modified=0,unplaced=0,partiallySeated=0;
            foreach(var component in project.Graph.Components)
            {
                var template=PartLibrary.Find(component.Definition);
                if(template==null||template.IsSource) continue;
                if(!project.Values.TryGet(component.Id,out var value)||value.SourceDefinition==null)
                {
                    generic++;
                    continue;
                }
                var item=new DiscreteSourceAuditItem(component,value,project);
                items.Add(item);
                if(!item.NumericValuesMatch) modified++;
                if(!item.HasPlacement) unplaced++;
                if(item.SeatedPinCount==1) partiallySeated++;
                if(revisions.TryGetValue(item.Identity,out var previous)&&previous!=item.DefinitionSha256)
                    conflicts.Add(item.Reference+": same manufacturer/ordering identity has more than one source definition revision: "+item.Identity);
                else revisions[item.Identity]=item.DefinitionSha256;
            }
            Items=new ReadOnlyCollection<DiscreteSourceAuditItem>(items);
            Conflicts=conflicts.AsReadOnly();
            GenericDiscreteCount=generic;
            ModifiedCount=modified;
            UnplacedCount=unplaced;
            PartiallySeatedCount=partiallySeated;
        }
        public static DiscreteSourceAudit Inspect(LabProject project)
        {
            return new DiscreteSourceAudit(project??throw new ArgumentNullException(nameof(project)));
        }
        public string Describe(bool includeFullReceipts=true)
        {
            var text=new StringBuilder();
            text.AppendLine("PLACED DISCRETE SOURCE AUDIT");
            text.AppendLine("This report inspects source assertions and numeric identity, not simulation accuracy or manufacturer qualification.");
            Count(text,"Source-bound components",Items.Count);
            Count(text,"Other supported discrete components without source binding",GenericDiscreteCount);
            Count(text,"Source-bound components with modified electrical values",ModifiedCount);
            Count(text,"Source-bound components without placement",UnplacedCount);
            Count(text,"Source-bound components with exactly one seated pin",PartiallySeatedCount);
            Count(text,"Conflicting exact-number revisions",Conflicts.Count);
            foreach(string conflict in Conflicts) text.Append("CONFLICT: ").AppendLine(conflict);
            foreach(var item in Items)
            {
                text.AppendLine();
                text.Append(item.Reference).Append(" [").Append(item.Owner).Append("] ").AppendLine(item.Identity);
                text.Append("Definition SHA-256: ").AppendLine(item.DefinitionSha256);
                text.AppendLine(item.NumericValuesMatch?"Declared numeric coefficients unchanged":"MODIFIED numeric model — do not attribute edited electrical behavior to source");
                text.Append("Placement: ").Append(item.HasPlacement?"stored":"absent").Append("; seated pins: ").AppendLine(item.SeatedPinCount.ToString(CultureInfo.InvariantCulture));
                if(includeFullReceipts) text.AppendLine(item.Description);
            }
            text.AppendLine();
            text.AppendLine("No component rating, temperature curve, breakdown law, charge/recovery model or geometry tolerance is invented by this audit. Current and voltage remain outputs of accepted circuit results, not properties inferred from ordering names or body colors.");
            return text.ToString();
        }
        private static void Count(StringBuilder text,string label,int value)
        {
            text.Append(label).Append(": ").AppendLine(value.ToString(CultureInfo.InvariantCulture));
        }
        public string Csv()
        {
            var text=new StringBuilder("reference,owner,identity,definition_sha256,numeric_values_match,has_placement,seated_pin_count\r\n");
            foreach(var item in Items)
            {
                Field(text,item.Reference);
                text.Append(',');
                Field(text,item.Owner.ToString());
                text.Append(',');
                Field(text,item.Identity);
                text.Append(',');
                Field(text,item.DefinitionSha256);
                text.Append(',').Append(item.NumericValuesMatch?"true":"false");
                text.Append(',').Append(item.HasPlacement?"true":"false");
                text.Append(',').Append(item.SeatedPinCount.ToString(CultureInfo.InvariantCulture)).Append("\r\n");
            }
            return text.ToString();
        }
        private static void Field(StringBuilder text,string value)
        {
            // Quote every field and neutralize spreadsheet formula prefixes.
            value=value??"";
            if(value.Length>0&&(value[0]=='='||value[0]=='+'||value[0]=='-'||value[0]=='@'||value[0]=='\t'||value[0]=='\r')) value="'"+value;
            text.Append('"').Append(value.Replace("\"","\"\"")).Append('"');
        }
    }
}
