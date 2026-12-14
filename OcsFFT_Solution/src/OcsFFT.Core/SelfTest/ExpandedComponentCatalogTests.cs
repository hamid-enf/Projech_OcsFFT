using System;
using System.Linq;
using System.Text.Json;
using Enf.OcsFFT.Core.Lab.Parts;

namespace Enf.OcsFFT.Core
{
    internal static class ExpandedComponentCatalogTests
    {
        public static void Run()
        {
            var catalog=ExpandedComponentCatalogStorage.LoadBuiltIn();
            foreach(var family in Enum.GetValues<ExpandedFamily>())
                SelfTestHost.Check(catalog.Types.Any(t=>t.Family==family),"expanded requested family searchable: "+family);
            var part=catalog.Part("onsemi.2n3904bu");
            SelfTestHost.Check(part!=null&&part.Manufacturer=="onsemi"&&part.PartNumber=="2N3904BU","exact sourced ordering code, not a guessed bare family alias");
            var hfe=part.Quantities.Single(q=>q.Id=="hfe");
            SelfTestHost.Check(hfe.Minimum==100&&hfe.Maximum==300&&!hfe.Typical.HasValue,"datasheet min/max do not invent a typical transistor gain");
            SelfTestHost.Check(hfe.Evidence.Page==2&&hfe.Conditions.Contains("IC = 10 mA"),"gain extraction retains table page and bias conditions");
            SelfTestHost.Check(part.OrderingEvidence.Page==6,"exact ordering-code table retains independent page evidence");
            var unknown=part.Quantities.Single(q=>q.Id=="intrinsic-is");
            SelfTestHost.Check(!unknown.IsKnown&&!unknown.Typical.HasValue,"intrinsic transistor current not inferred from table gain");
            var inspection=new ExpandedComponentInspection(catalog,part.Id);
            SelfTestHost.Check(!inspection.CanPlace&&inspection.Findings.Any(f=>f.Severity==ComponentCheckSeverity.Blocker),"inspection rows cannot masquerade as executable components");
            SelfTestHost.Check(inspection.Dimensions.All(d=>d.Minimum=="Unknown"),"unverified drawing callout associations remain Unknown");
            var exact=catalog.Search("2N3904BU",ExpandedFamily.Bjt,1,true);
            SelfTestHost.Check(exact.Count==1&&exact[0].Part.Id==part.Id,"case-insensitive exact-part search and combined family/priority filter");
            SelfTestHost.Check(catalog.Search("IGBT",ExpandedFamily.Igbt).Count>0,"IGBT remains independent of MOSFET family");
            SelfTestHost.Check(catalog.Search("digital ic",ExpandedFamily.Potentiometers).Any(r=>r.Definition.Id.EndsWith("digital-ic")),"digital potentiometer remains an independent IC type");
            string json=catalog.ToJson(); var copy=ExpandedComponentCatalog.FromJson(json);
            SelfTestHost.Check(copy.Parts.Single().Quantities.Single(q=>q.Id=="hfe").Typical==null,"round trip retains missing typical slot without fallback");
            SelfTestHost.Check(new ExpandedCatalogRevisionReview(catalog,copy).Changes.Count==0,"unchanged catalog round trip has no semantic revision delta");
            Reject(()=>ExpandedComponentCatalog.FromJson(json.Replace("\"schemaVersion\": 1","\"schemaVersion\": 999")),"unknown catalog schema refused");
            Reject(()=>ExpandedComponentCatalog.FromJson(json.Replace("\"schemaVersion\": 1","\"schemaVersion\": 1, \"schemaVersion\": 1")),"duplicate catalog keys refused");
            Reject(()=>ExpandedComponentCatalog.FromJson(json.Replace("\"availability\": \"NotImplemented\"","\"availability\": \"Executable\"")),"JSON cannot register an executable transistor model");
            Reject(()=>catalog.Merge(copy),"merge never silently overwrites an extraction record");
            var comparison=new ComponentQuantityComparison(hfe,150,hfe.Unit,hfe.Conditions);
            SelfTestHost.Check(comparison.Outcome==QuantityComparisonOutcome.WithinReportedBounds,"quantity comparison requires exact retained test conditions");
            SelfTestHost.Check(new ComponentQuantityComparison(hfe,150,hfe.Unit,"different bias").Outcome==QuantityComparisonOutcome.ConditionsDiffer,"different conditions cannot claim matching gain bounds");
            SelfTestHost.Check(new ComponentQuantityComparison(unknown,0,"A","unknown").Outcome==QuantityComparisonOutcome.Unknown,"unknown coefficient cannot pass as zero");
            var inventory=new ExpandedEvidenceInventory(catalog);
            SelfTestHost.Check(inventory.Rows.Single().ReferencedPages.Contains("6"),"source inventory includes ordering-code source page");
        }
        private static void Reject(Action action,string message)
        {
            bool rejected=false;
            try { action(); } catch(Exception ex) when(ex is ArgumentException||ex is JsonException||ex is InvalidOperationException) { rejected=true; }
            SelfTestHost.Check(rejected,message);
        }
    }
}
