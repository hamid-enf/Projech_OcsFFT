using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;

namespace Enf.OcsFFT.Core.Lab.Parts
{
    public sealed class CatalogRevisionChange
    {
        public string Area { get; internal set; }
        public string RecordId { get; internal set; }
        public string Field { get; internal set; }
        public string Before { get; internal set; }
        public string After { get; internal set; }
        public string Consequence { get; internal set; }
    }
    public sealed class ExpandedCatalogRevisionReview
    {
        public IReadOnlyList<CatalogRevisionChange> Changes { get; }
        public string Boundary => "Revision comparison is an inspection of declared records only. No incoming source is authenticated, no project is modified, and changed numbers do not refit or qualify a simulation law.";
        public ExpandedCatalogRevisionReview(ExpandedComponentCatalog before,ExpandedComponentCatalog after)
        {
            if(before==null||after==null) throw new ArgumentNullException("Both independent catalogs are required.");
            var changes=new List<CatalogRevisionChange>();
            CompareRecords(changes,"Type",before.Types,after.Types,t=>t.Id,(a,b)=> {
                Field(changes,"Type",a.Id,"family",a.Family,b.Family,"Family retargeting needs explicit review; never infer compatible topology.");
                Field(changes,"Type",a.Id,"priority",a.Priority,b.Priority,"Implementation priority changed, not model readiness.");
                Field(changes,"Type",a.Id,"required quantities",Join(a.RequiredQuantities),Join(b.RequiredQuantities),"Extraction requirements changed.");
                Field(changes,"Type",a.Id,"required behavior",a.RequiredBehavior,b.RequiredBehavior,"Behavior requirements changed; no law is enabled.");
            });
            CompareRecords(changes,"Document",before.Documents,after.Documents,d=>d.Id,(a,b)=> {
                Field(changes,"Document",a.Id,"manufacturer",a.Manufacturer,b.Manufacturer,"Source ownership changed.");
                Field(changes,"Document",a.Id,"url",a.Url,b.Url,"Review original manufacturer document; URLs alone do not prove unchanged content.");
                Field(changes,"Document",a.Id,"title",a.Title,b.Title,"Source identity changed.");
                Field(changes,"Document",a.Id,"revision",a.Revision,b.Revision,"Retrieval date is not a substitute for document revision.");
                Field(changes,"Document",a.Id,"date",a.DocumentDate,b.DocumentDate,"Publication metadata changed.");
                Field(changes,"Document",a.Id,"retrieved",a.RetrievedDate,b.RetrievedDate,"Retrieval date changed; this is not a new manufacturer specification by itself.");
            });
            CompareRecords(changes,"Package",before.Packages,after.Packages,p=>p.Id,(a,b)=> {
                Field(changes,"Package",a.Id,"name",a.Name,b.Name,"Package name changed; do not infer equivalent geometry.");
                Field(changes,"Package",a.Id,"geometry kind",a.GeometryKind,b.GeometryKind,"Mesh/seat adapter would require separate qualification.");
                Field(changes,"Package",a.Id,"mounting",a.Mounting,b.Mounting,"Mounting assumptions changed.");
                Field(changes,"Package",a.Id,"material",a.Material,b.Material,"Material evidence changed, not a dynamic-law extraction.");
                Field(changes,"Package",a.Id,"CAD",a.ManufacturerCadUrl,b.ManufacturerCadUrl,"Review CAD revision, units and orientation independently.");
                Field(changes,"Package",a.Id,"availability",a.Availability,b.Availability,"Declarative availability cannot enable executable geometry.");
                CompareQuantities(changes,"Package "+a.Id,a.Dimensions,b.Dimensions);
                Field(changes,"Package",a.Id,"boundary",a.Boundary,b.Boundary,"Physical qualification boundary changed.");
            });
            CompareRecords(changes,"Behavior",before.Behaviors,after.Behaviors,m=>m.Id,(a,b)=> {
                Field(changes,"Behavior",a.Id,"law",a.Law,b.Law,"Law description changed; code adapter is independent.");
                Field(changes,"Behavior",a.Id,"availability",a.Availability,b.Availability,"No declarative executable registration is allowed.");
                Field(changes,"Behavior",a.Id,"inputs",Join(a.Inputs),Join(b.Inputs),"Required independent model inputs changed.");
                Field(changes,"Behavior",a.Id,"supported",Join(a.Supported),Join(b.Supported),"Inspect behavior claims; no runtime verification is implied.");
                Field(changes,"Behavior",a.Id,"unsupported",Join(a.Unsupported),Join(b.Unsupported),"Capability boundary changed.");
                Field(changes,"Behavior",a.Id,"boundary",a.Boundary,b.Boundary,"Simulation qualification boundary changed.");
            });
            CompareRecords(changes,"Part",before.Parts,after.Parts,p=>p.Id,(a,b)=> {
                Field(changes,"Part",a.Id,"ordering evidence",Evidence(a.OrderingEvidence),Evidence(b.OrderingEvidence),"Exact ordering-code source changed.");
                Field(changes,"Part",a.Id,"manufacturer",a.Manufacturer,b.Manufacturer,"Manufacturer retargeting invalidates implicit parameter inheritance.");
                Field(changes,"Part",a.Id,"part number",a.PartNumber,b.PartNumber,"Ordering identity changed; no automatic substitution.");
                Field(changes,"Part",a.Id,"family",a.Family,b.Family,"Family identity changed.");
                Field(changes,"Part",a.Id,"type",a.TypeId,b.TypeId,"Type requirements changed.");
                Field(changes,"Part",a.Id,"package reference",a.PackageId,b.PackageId,"Shared outline is not evidence of electrical interchangeability.");
                Field(changes,"Part",a.Id,"behavior reference",a.BehaviorId,b.BehaviorId,"Independent simulation model selection changed.");
                Field(changes,"Part",a.Id,"extraction revision",a.Revision,b.Revision,"Review extraction deltas, not only revision label.");
                Field(changes,"Part",a.Id,"pin count",a.PinCount,b.PinCount,"Terminal topology changed or became Unknown.");
                Field(changes,"Part",a.Id,"unknown pin reason",a.PinCountUnknownReason,b.PinCountUnknownReason,"Pinout evidence boundary changed.");
                CompareRecords(changes,"Pin of "+a.Id,a.Pins,b.Pins,p=>p.Number,(x,y)=> {
                    Field(changes,"Pin of "+a.Id,x.Number,"function",x.Function,y.Function,"Never substitute pins by physical resemblance.");
                    Field(changes,"Pin of "+a.Id,x.Number,"role",x.ElectricalRole,y.ElectricalRole,"Electrical terminal role changed.");
                    Field(changes,"Pin of "+a.Id,x.Number,"view",x.View,y.View,"Physical viewing orientation changed or requires re-review.");
                    Field(changes,"Pin of "+a.Id,x.Number,"evidence",Evidence(x.Evidence),Evidence(y.Evidence),"Pinout source changed.");
                });
                CompareQuantities(changes,"Part "+a.Id,a.Quantities,b.Quantities);
                Field(changes,"Part",a.Id,"boundary",a.Boundary,b.Boundary,"Part qualification boundary changed.");
            });
            Changes=changes.AsReadOnly();
        }
        private static void CompareQuantities(List<CatalogRevisionChange> changes,string area,IEnumerable<ExtractedQuantity> before,IEnumerable<ExtractedQuantity> after)
        {
            CompareRecords(changes,area,before,after,q=>q.Id,(a,b)=> {
                Field(changes,area,a.Id,"name",a.Name,b.Name,"Extraction row meaning changed.");
                Field(changes,area,a.Id,"unit",a.Unit,b.Unit,"No automatic scale/unit conversion or operating comparison.");
                Field(changes,area,a.Id,"category",a.Class,b.Class,"Typical electrical data cannot silently become absolute ratings.");
                Field(changes,area,a.Id,"status",a.Status,b.Status,"Unknown/known or curve/table evidence class changed.");
                Field(changes,area,a.Id,"minimum",a.Minimum,b.Minimum,"Minimum slot changed independently; no replacement with typical.");
                Field(changes,area,a.Id,"typical",a.Typical,b.Typical,"Typical slot changed; not a guaranteed bound.");
                Field(changes,area,a.Id,"maximum",a.Maximum,b.Maximum,"Maximum slot changed independently; review rating vs characteristic.");
                Field(changes,area,a.Id,"conditions",a.Conditions,b.Conditions,"Bias, frequency, pulse or temperature conditions changed; values may no longer be comparable.");
                Field(changes,area,a.Id,"evidence",Evidence(a.Evidence),Evidence(b.Evidence),"Document/page/table/row source changed.");
                Field(changes,area,a.Id,"Unknown reason",a.UnknownReason,b.UnknownReason,"Missing-data interpretation changed.");
            });
        }
        private static void CompareRecords<T>(List<CatalogRevisionChange> changes,string area,IEnumerable<T> before,IEnumerable<T> after,Func<T,string> key,Action<T,T> compare)
        {
            var left=before.ToDictionary(key,StringComparer.Ordinal); var right=after.ToDictionary(key,StringComparer.Ordinal);
            foreach(string id in left.Keys.Union(right.Keys,StringComparer.Ordinal).OrderBy(x=>x,StringComparer.Ordinal))
            {
                bool hasLeft=left.TryGetValue(id,out var oldRecord),hasRight=right.TryGetValue(id,out var newRecord);
                if(hasLeft&&hasRight) compare(oldRecord,newRecord);
                else changes.Add(new CatalogRevisionChange {
                    Area=area,RecordId=id,Field="record",Before=hasLeft?"Present":"Absent",After=hasRight?"Present":"Absent",
                    Consequence=hasRight?"New declared record; not a qualified executable model.":"Removed record; dependent references must still validate in the replacement catalog."
                });
            }
        }
        private static void Field<T>(List<CatalogRevisionChange> changes,string area,string id,string field,T before,T after,string consequence)
        {
            if(EqualityComparer<T>.Default.Equals(before,after)) return;
            changes.Add(new CatalogRevisionChange {Area=area,RecordId=id,Field=field,Before=Value(before),After=Value(after),Consequence=consequence});
        }
        private static string Value<T>(T value)
        {
            if(value is null) return "Unknown";
            if(value is double number) return number.ToString("G17",CultureInfo.InvariantCulture);
            return Convert.ToString(value,CultureInfo.InvariantCulture);
        }
        private static string Evidence(ComponentEvidence evidence)
        {
            return evidence==null?"Unknown":evidence.DocumentId+" | "+evidence.Page+" | "+evidence.TableOrFigure+" | "+evidence.Row;
        }
        private static string Join(IEnumerable<string> values) => string.Join("; ",values);
        public string Report()
        {
            var text=new StringBuilder("COMPONENT CATALOG REVISION REVIEW\n"); text.AppendLine(Boundary);
            text.Append("Declared changes ").AppendLine(Changes.Count.ToString(CultureInfo.InvariantCulture));
            foreach(var change in Changes)
            {
                text.Append(change.Area).Append(" / ").Append(change.RecordId).Append(" / ").AppendLine(change.Field);
                text.Append("  Before: ").AppendLine(change.Before); text.Append("  After: ").AppendLine(change.After);
                text.Append("  ").AppendLine(change.Consequence);
            }
            return text.ToString();
        }
    }
}
