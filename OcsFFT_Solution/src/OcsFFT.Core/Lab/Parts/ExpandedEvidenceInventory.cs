using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;

namespace Enf.OcsFFT.Core.Lab.Parts
{
    public sealed class ExpandedEvidenceInventoryRow
    {
        public string DocumentId { get; internal set; }
        public string Manufacturer { get; internal set; }
        public string Url { get; internal set; }
        public string Revision { get; internal set; }
        public string PublicationDate { get; internal set; }
        public string RetrievalDate { get; internal set; }
        public int ElectricalThermalRows { get; internal set; }
        public int MechanicalRows { get; internal set; }
        public int PinReferences { get; internal set; }
        public string ReferencedPages { get; internal set; }
        public string PartNumbers { get; internal set; }
    }
    public sealed class ExpandedEvidenceInventory
    {
        public IReadOnlyList<ExpandedEvidenceInventoryRow> Rows { get; }
        public int UnknownElectricalThermalRows { get; }
        public int UnknownMechanicalRows { get; }
        public ExpandedEvidenceInventory(ExpandedComponentCatalog catalog)
        {
            if(catalog==null) throw new ArgumentNullException(nameof(catalog));
            var rows=new List<ExpandedEvidenceInventoryRow>();
            UnknownElectricalThermalRows=catalog.Parts.Sum(p=>p.Quantities.Count(q=>!q.IsKnown));
            UnknownMechanicalRows=catalog.Packages.Sum(p=>p.Dimensions.Count(q=>!q.IsKnown));
            foreach(var document in catalog.Documents.OrderBy(d=>d.Id,StringComparer.Ordinal))
            {
                var quantities=catalog.Parts.SelectMany(p=>p.Quantities).Where(q=>q.Evidence?.DocumentId==document.Id).ToList();
                var dimensions=catalog.Packages.SelectMany(p=>p.Dimensions).Where(q=>q.Evidence?.DocumentId==document.Id).ToList();
                var pins=catalog.Parts.SelectMany(p=>p.Pins).Where(p=>p.Evidence.DocumentId==document.Id).ToList();
                var ordering=catalog.Parts.Where(p=>p.OrderingEvidence.DocumentId==document.Id).Select(p=>p.OrderingEvidence.Page);
                var pages=quantities.Select(q=>q.Evidence.Page).Concat(dimensions.Select(q=>q.Evidence.Page)).Concat(pins.Select(p=>p.Evidence.Page)).Concat(ordering).Distinct().OrderBy(p=>p);
                var parts=catalog.Parts.Where(p=>p.Quantities.Any(q=>q.Evidence?.DocumentId==document.Id)||p.Pins.Any(pin=>pin.Evidence.DocumentId==document.Id))
                    .Select(p=>p.Manufacturer+" / "+p.PartNumber).OrderBy(p=>p,StringComparer.Ordinal);
                rows.Add(new ExpandedEvidenceInventoryRow {
                    DocumentId=document.Id,Manufacturer=document.Manufacturer,Url=document.Url,Revision=document.Revision??"Unknown",
                    PublicationDate=document.DocumentDate??"Unknown",RetrievalDate=document.RetrievedDate,
                    ElectricalThermalRows=quantities.Count,MechanicalRows=dimensions.Count,PinReferences=pins.Count,
                    ReferencedPages=string.Join(", ",pages),PartNumbers=string.Join("; ",parts)
                });
            }
            Rows=rows.AsReadOnly();
        }
        public string Report()
        {
            var text=new StringBuilder("DATASHEET EXTRACTION SOURCE INVENTORY\n");
            text.AppendLine("References are declared extraction evidence, not cryptographic source authentication or qualification. Unknown revision/date is never replaced with retrieval date.");
            foreach(var row in Rows)
            {
                text.Append(row.DocumentId).Append(" / ").AppendLine(row.Manufacturer);
                text.Append("  URL: ").AppendLine(row.Url);
                text.Append("  Revision: ").Append(row.Revision).Append("; publication date: ").Append(row.PublicationDate).Append("; retrieved: ").AppendLine(row.RetrievalDate);
                text.Append("  Electrical/thermal rows: ").Append(row.ElectricalThermalRows).Append("; mechanical rows: ").Append(row.MechanicalRows).Append("; pin references: ").AppendLine(row.PinReferences.ToString(CultureInfo.InvariantCulture));
                text.Append("  Pages: ").AppendLine(row.ReferencedPages); text.Append("  Exact parts: ").AppendLine(row.PartNumbers);
            }
            text.Append("Explicit Unknown electrical/thermal records: ").AppendLine(UnknownElectricalThermalRows.ToString(CultureInfo.InvariantCulture));
            text.Append("Explicit Unknown mechanical records: ").AppendLine(UnknownMechanicalRows.ToString(CultureInfo.InvariantCulture));
            text.AppendLine("No missing table slot, missing dimension, unreviewed curve or absent model coefficient has been populated from a visually similar part. A complete source inventory is not a complete simulator.");
            return text.ToString();
        }
    }
}
