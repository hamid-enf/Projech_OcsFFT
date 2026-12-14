using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;

namespace Enf.OcsFFT.Core.Lab.Parts
{
    public sealed class IndependentPartQuantityRow
    {
        public string Id { get; internal set; }
        public string Left { get; internal set; }
        public string Right { get; internal set; }
        public bool ConditionsMatch { get; internal set; }
        public string Boundary { get; internal set; }
    }
    public sealed class ExpandedPartComparison
    {
        public ExpandedComponentPart Left { get; }
        public ExpandedComponentPart Right { get; }
        public bool SamePackageReference { get; }
        public bool SameDeclaredPinFunctions { get; }
        public IReadOnlyList<IndependentPartQuantityRow> Rows { get; }
        public string Boundary => "Shared package references and matching pin labels do not establish electrical substitution, mechanical fit, manufacturer equivalence or a common simulation model. Each part retains its own extracted values and test conditions.";
        public ExpandedPartComparison(ExpandedComponentCatalog catalog,string leftId,string rightId)
        {
            if(catalog==null) throw new ArgumentNullException(nameof(catalog));
            Left=catalog.Part(leftId)??throw new ArgumentException("Left exact part is absent.");
            Right=catalog.Part(rightId)??throw new ArgumentException("Right exact part is absent.");
            SamePackageReference=Left.PackageId!=null&&Left.PackageId==Right.PackageId;
            SameDeclaredPinFunctions=Left.PinCount.HasValue&&Right.PinCount.HasValue&&Left.PinCount==Right.PinCount;
            if(SameDeclaredPinFunctions)
                foreach(var pin in Left.Pins)
                {
                    var other=Right.Pins.SingleOrDefault(p=>p.Number==pin.Number);
                    if(other==null||other.Function!=pin.Function||other.ElectricalRole!=pin.ElectricalRole||other.View!=pin.View)
                    { SameDeclaredPinFunctions=false; break; }
                }
            var left=Left.Quantities.ToDictionary(q=>q.Id,StringComparer.Ordinal);
            var right=Right.Quantities.ToDictionary(q=>q.Id,StringComparer.Ordinal);
            var rows=new List<IndependentPartQuantityRow>();
            foreach(string id in left.Keys.Union(right.Keys,StringComparer.Ordinal).OrderBy(x=>x,StringComparer.Ordinal))
            {
                left.TryGetValue(id,out var a); right.TryGetValue(id,out var b);
                var row=new IndependentPartQuantityRow {Id=id,Left=Describe(a),Right=Describe(b)};
                if(a==null||b==null||!a.IsKnown||!b.IsKnown)
                    row.Boundary="Unknown or absent on at least one side; never copy values from the visually similar part.";
                else if(a.Unit!=b.Unit||a.Class!=b.Class||a.Status!=b.Status||a.Conditions!=b.Conditions)
                    row.Boundary="Units, rating class, evidence class or test conditions differ. No direct numerical equivalence or inferred conversion.";
                else
                {
                    row.ConditionsMatch=true;
                    row.Boundary="Declared row conditions match exactly; independent min/typ/max slots remain distinct. Matching rows still do not prove interchangeability or dynamic behavior.";
                }
                rows.Add(row);
            }
            Rows=rows.AsReadOnly();
        }
        private static string Describe(ExtractedQuantity q)
        {
            if(q==null) return "Unknown: no extraction row";
            if(!q.IsKnown) return "Unknown: "+q.UnknownReason;
            return q.Class+"; min="+N(q.Minimum)+"; typ="+N(q.Typical)+"; max="+N(q.Maximum)+" "+q.Unit+"; "+q.Conditions;
        }
        private static string N(double? value) => value.HasValue?value.Value.ToString("G17",CultureInfo.InvariantCulture):"Unknown";
        public string Report()
        {
            var text=new StringBuilder("INDEPENDENT EXACT-PART COMPARISON\n");
            text.Append("Left: ").Append(Left.Manufacturer).Append(" / ").AppendLine(Left.PartNumber);
            text.Append("Right: ").Append(Right.Manufacturer).Append(" / ").AppendLine(Right.PartNumber);
            text.Append("Same independent package reference: ").AppendLine(SamePackageReference.ToString());
            text.Append("Same declared pin numbers/functions/view text: ").AppendLine(SameDeclaredPinFunctions.ToString());
            text.AppendLine(Boundary);
            foreach(var row in Rows)
            {
                text.AppendLine(row.Id); text.Append("  Left: ").AppendLine(row.Left); text.Append("  Right: ").AppendLine(row.Right);
                text.Append("  ").AppendLine(row.Boundary);
            }
            return text.ToString();
        }
    }
}
