using System;
using System.Text.Json.Nodes;
using System.Xml.Linq;
using Enf.OcsFFT.Core.Lab.Domain;
using Enf.OcsFFT.Core.Lab.Parts;

namespace Enf.OcsFFT.Core
{
    // Authored source fixtures for the owner's combined run; not executed here.
    internal static class PartNumberReferenceTests
    {
        public static void Run()
        {
            var catalog=PartNumberCatalog.Default;
            var microchip=catalog.FindExact("Microchip Technology","MCP6021T-E/OT");
            var ti=catalog.FindExact("Texas Instruments","LM339PWR");
            SelfTestHost.Check(microchip!=null&&ti!=null&&catalog.Entries.Count==2,"reference catalog retains two explicit complete ordering-code claims");
            if(microchip==null||ti==null) return;
            SelfTestHost.Check(catalog.FindExact("Microchip Technology","MCP6021")==null,"family name cannot substitute for complete ordering suffix");
            SelfTestHost.Check(catalog.FindExact("Microchip Technology","mcp6021t-e/ot")==null,"exact identity lookup does not normalize or rewrite ordering codes");
            SelfTestHost.Check(catalog.Search("SOT23").Count==1&&catalog.Search("LM339").Count==1,"case-insensitive discovery remains distinct from exact identity lookup");
            SelfTestHost.Check(microchip.Pads.Count==5&&microchip.ConnectionAt("1").Signal=="OUT"&&microchip.ConnectionAt("2").Signal=="P$V-","source MCP6021 pad map retains output and negative supply");
            SelfTestHost.Check(ti.Pads.Count==14&&ti.ConnectionAt("3").Signal=="P$V+"&&ti.ConnectionAt("12").Signal=="P$V-","source LM339 pad map retains actual supply pins");
            SelfTestHost.Check(!microchip.CanPlaceInSolver&&!microchip.ManufacturerElectricalDataVerified&&!microchip.BodyHeightMm.HasValue,"precise CAD drawing does not grant simulation or a fabricated physical height");
            bool registered=false;
            foreach(var template in PartLibrary.All)
                registered|=string.Equals(template.Definition.Value,microchip.PartNumber,StringComparison.Ordinal);
            SelfTestHost.Check(!registered,"reference identity does not silently register a generic solver part");
            SelfTestHost.Check(microchip.Source.Sha256=="5abb860dde8c2ba38951bf24ac06285062da79a27a23a43a7fbee139205d64b6","source receipt pins the actually retrieved CAD bytes");
            Roundtrip(microchip);
            Refusals(microchip);
            Drawing(microchip);
            Measurements(ti);
            Comparison(microchip,ti);
        }
        private static void Roundtrip(PartNumberReference part)
        {
            string manifest=PartReferenceExport.Manifest(part);
            var copy=PartNumberCatalog.Parse(manifest).FindExact(part.Manufacturer,part.PartNumber);
            SelfTestHost.Check(copy!=null&&copy.Source.Sha256==part.Source.Sha256&&copy.ConnectionAt("5").Signal==part.ConnectionAt("5").Signal,"reference manifest roundtrip retains source receipt and complete pad function map");
            SelfTestHost.Check(!copy.ManufacturerIdentityVerified&&!copy.ManufacturerMechanicalEnvelopeVerified,"roundtrip cannot upgrade secondary CAD to manufacturer verification");
            var files=PartReferenceExport.Create(part,"1","2");
            SelfTestHost.Check(files.ContainsKey("ATTRIBUTION.txt")&&files["ATTRIBUTION.txt"].Contains("CC BY-SA 4.0"),"derived drawings retain upstream attribution/license");
            SelfTestHost.Check(files["README.txt"].Contains("not a placeable simulation component"),"reference export cannot be mistaken for an installed electrical model");
            var inventory=PartLibraryEvidenceInventory.Create(PartNumberCatalog.Default);
            SelfTestHost.Check(inventory["part-library-evidence.csv"].Contains("reference_only")&&inventory["part-library-evidence.csv"].Contains("supported_solver"),"inventory separates generic supported stamps from exact-name references");
        }
        private static void Reject(JsonNode manifest,string reason)
        {
            bool refused=false;
            try { PartNumberCatalog.Parse(manifest.ToJsonString()); }
            catch(ArgumentException) { refused=true; }
            SelfTestHost.Check(refused,reason);
        }
        private static void Refusals(PartNumberReference part)
        {
            var unknown=JsonNode.Parse(PartReferenceExport.Manifest(part));
            unknown["entries"][0]["manufacturerVerified"]=true;
            Reject(unknown,"unknown claimed-verification property cannot silently enter exact reference format");
            var rotated=JsonNode.Parse(PartReferenceExport.Manifest(part));
            rotated["entries"][0]["pads"][0]["rotationDegrees"]=90;
            Reject(rotated,"rotated CAD land cannot be previewed as an unrotated rectangle");
            var unmapped=JsonNode.Parse(PartReferenceExport.Manifest(part));
            unmapped["entries"][0]["connections"][0]["pad"]="999";
            Reject(unmapped,"unknown physical pad in symbol mapping is refused");
            var negative=JsonNode.Parse(PartReferenceExport.Manifest(part));
            negative["entries"][0]["pads"][0]["widthMm"]=-1;
            Reject(negative,"negative PCB land width is not silently made positive");
            var duplicate=JsonNode.Parse(PartReferenceExport.Manifest(part));
            duplicate["entries"][0]["pads"][1]["number"]="1";
            Reject(duplicate,"duplicate source pad identity is refused");
            var source=JsonNode.Parse(PartReferenceExport.Manifest(part));
            source["sources"][0]["sha256"]="not-a-hash";
            Reject(source,"malformed source-byte identity digest is refused");
            string manifest=PartReferenceExport.Manifest(part);
            bool duplicateKeyRefused=false;
            try { PartNumberCatalog.Parse(manifest.Replace("\"schemaVersion\": 1","\"schemaVersion\": 1, \"schemaVersion\": 1")); }
            catch(ArgumentException) { duplicateKeyRefused=true; }
            SelfTestHost.Check(duplicateKeyRefused,"duplicate JSON properties do not silently override a source manifest field");
        }
        private static void Drawing(PartNumberReference part)
        {
            var package=new PartReferenceGraphic(part,false);
            var schematic=new PartReferenceGraphic(part,true);
            SelfTestHost.Check(package.MaximumX>package.MinimumX&&schematic.MaximumY>schematic.MinimumY,"source geometry defines finite nonzero package/symbol view extents");
            XNamespace ns="http://www.w3.org/2000/svg";
            var drawing=XDocument.Parse(package.Svg("1","2"));
            SelfTestHost.Check(drawing.Root.Name==ns+"svg"&&drawing.Root.Element(ns+"rect")!=null,"export SVG uses the proper namespace for actual graphic elements");
            SelfTestHost.Check(drawing.Root.Element(ns+"desc").Value.Contains("not a physical body envelope"),"package preview explicitly distinguishes PCB land pattern from body geometry");
            var symbols=XDocument.Parse(schematic.Svg("1"));
            SelfTestHost.Check(symbols.Root.Element(ns+"desc").Value.Contains("pin endpoints"),"schematic preview states its endpoint-only style boundary");
        }
        private static void Measurements(PartNumberReference part)
        {
            var pair=new PartPadMeasurement(part,"1","14");
            SelfTestHost.Check(Math.Abs(pair.DeltaYmm-.05)<1e-12&&pair.DeltaXmm==5.6,"source LM339 row offset is retained rather than snapped to ideal symmetry");
            SelfTestHost.Check(!pair.SameYCoordinate&&!pair.SamePad,"source offset is not hidden by a drawing grid tolerance");
            SelfTestHost.Check(PartCadRowReport.Create(part).Contains("right-minus-left Y=0.05"),"row inspection exposes preserved secondary CAD offset");
            var same=new PartPadMeasurement(part,"1","1");
            SelfTestHost.Check(same.SamePad&&same.CenterDistanceMm==0&&!same.LandRectanglesOverlap,"same-pad geometric zero is not called a distinct-pad overlap or electrical short");
            bool refused=false;
            try { new PartPadMeasurement(part,"1","missing"); }
            catch(ArgumentException) { refused=true; }
            SelfTestHost.Check(refused,"pad measurement cannot infer an absent package terminal");
        }
        private static void Comparison(PartNumberReference a,PartNumberReference b)
        {
            var same=new PartReferenceComparison(a,a);
            SelfTestHost.Check(same.SameExactIdentity&&same.ChangedPadGeometry==0&&same.ChangedPadFunctions==0,"reference self-comparison is exact without electrical equivalence claim");
            var different=new PartReferenceComparison(a,b);
            SelfTestHost.Check(!different.SameExactIdentity&&different.SameSourceBytes&&different.AddedPads==9,"same library-source digest does not merge distinct ordering identities");
            SelfTestHost.Check(different.ToText().Contains("do not prove the parts interchangeable"),"reference comparison refuses substitution conclusions");
        }
    }
}
