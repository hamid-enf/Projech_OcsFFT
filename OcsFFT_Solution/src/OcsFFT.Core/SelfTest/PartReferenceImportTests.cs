using System;
using System.Text;
using System.Text.Json.Nodes;
using Enf.OcsFFT.Core.Lab.Parts;

namespace Enf.OcsFFT.Core
{
    // Registered for the owner's combined run. Not executed in the sandbox.
    internal static class PartReferenceImportTests
    {
        private const string Native="<eagle><drawing><library><packages><package name='SMD'><smd name='1' x='0' y='0' dx='1' dy='2' layer='1'/></package></packages><symbols><symbol name='S'><pin name='P' x='0' y='0'/></symbol></symbols><devicesets><deviceset name='FAMILY'><gates><gate name='G' symbol='S' x='0' y='0'/></gates><devices><device name='' package='SMD'><connects><connect gate='G' pin='P' pad='1'/></connects></device></devices></deviceset></devicesets></library></drawing></eagle>";
        public static void Run()
        {
            var document=EagleReferenceDocument.Parse(Encoding.UTF8.GetBytes(Native));
            SelfTestHost.Check(document.Choices.Count==1&&document.Choices[0].Device=="","native empty suffix remains an explicit selectable device, not a guessed ordering code");
            var request=new EagleReferenceImportRequest("FAMILY","","Fixture publisher","FIXTURE-1/SMD","Fixture author","https://example.org/library","fixture-1","Fixture permission","https://example.org/license","2026-12-06","Synthetic fixture, no manufacturer claim");
            var extracted=document.Extract(request);
            SelfTestHost.Check(extracted.Part.Pads.Count==1&&extracted.Part.ConnectionAt("1").Signal=="P","native extraction retains selected source pad and signal");
            SelfTestHost.Check(extracted.Part.Source.Sha256==document.SourceSha256&&!extracted.Part.CanPlaceInSolver,"source-byte receipt is retained without solver placement");
            var plan=new PartCatalogMerge(PartNumberCatalog.Default,extracted.Catalog);
            SelfTestHost.Check(plan.CanAdopt&&plan.AddedEntries==1&&plan.Merged.Entries.Count==3,"new exact source reference can be staged without replacing embedded entries");
            var duplicate=new PartCatalogMerge(plan.Merged,extracted.Catalog);
            SelfTestHost.Check(duplicate.CanAdopt&&duplicate.IdenticalEntriesSkipped==1&&duplicate.AddedEntries==0,"strictly identical references skip without duplicate installation");
            var revised=JsonNode.Parse(PartReferenceExport.Manifest(extracted.Part));
            revised["sources"][0]["revision"]="fixture-2";
            var conflict=new PartCatalogMerge(plan.Merged,PartNumberCatalog.Parse(revised.ToJsonString()));
            SelfTestHost.Check(!conflict.CanAdopt&&conflict.Merged==null&&conflict.Conflicts.Count>0,"source receipt conflict refuses entire adoption");
            RejectNative(Native.Replace("layer='1'","layer='16'"),request,"bottom copper is not silently mirrored");
            RejectNative(Native.Replace("dx='1'","rot='R90' dx='1'"),request,"rotated native lands are not approximated");
            RejectNative(Native.Replace("<pin name='P'","<circle x='0' y='0' radius='1' width='0' layer='94'/><pin name='P'"),request,"unsupported symbol primitives refuse rather than disappear");
            Dossiers(extracted.Part);
        }
        private static void RejectNative(string text,EagleReferenceImportRequest request,string reason)
        {
            bool rejected=false;
            try { EagleReferenceDocument.Parse(Encoding.UTF8.GetBytes(text)).Extract(request); }
            catch(ArgumentException) { rejected=true; }
            SelfTestHost.Check(rejected,reason);
        }
        private static void Dossiers(PartNumberReference part)
        {
            string sourceHash=Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(new byte[] {1,2,3})).ToLowerInvariant();
            var manifest=new JsonObject
            {
                ["schemaVersion"]=1,["manufacturer"]=part.Manufacturer,["partNumber"]=part.PartNumber,
                ["documents"]=new JsonArray(new JsonObject { ["id"]="d1",["publisher"]="Fixture",["title"]="Synthetic limits",["url"]="https://example.org/document",["revision"]="1",["sha256"]=sourceHash }),
                ["facts"]=new JsonArray(new JsonObject { ["id"]="f1",["domain"]="electrical",["quantity"]="Synthetic supply",["unit"]="V",["minimum"]=1,["nominal"]=2,["maximum"]=3,["conditions"]="Synthetic only; not hardware data",["locator"]="Fixture table 1",["quotation"]="Synthetic 1 / 2 / 3",["documentId"]="d1" })
            };
            var dossier=PartEvidenceDossier.Parse(manifest.ToJsonString());
            dossier.RequireIdentity(part);
            SelfTestHost.Check(!dossier.CanApplyToSolver&&!dossier.ManufacturerVerified,"conditioned facts never grant solver binding or manufacturer verification");
            SelfTestHost.Check(dossier.MatchLocalDocument("d1",new byte[] {1,2,3}).Contains("BYTE MATCH ONLY"),"matching source bytes create explicitly limited receipt");
            bool mismatch=false;
            try { dossier.MatchLocalDocument("d1",new byte[] {1,2,4}); }
            catch(ArgumentException) { mismatch=true; }
            SelfTestHost.Check(mismatch,"incorrect source document bytes refuse receipt");
            manifest["facts"][0]["nominal"]=2.5;
            var revised=PartEvidenceDossier.Parse(manifest.ToJsonString());
            var compare=new PartDossierComparison(dossier,revised);
            SelfTestHost.Check(compare.ChangedFacts==1&&compare.Facts[0].NominalDelta==0.5,"condition-identical revision permits literal numeric delta");
            manifest["facts"][0]["unit"]="mV";
            var units=new PartDossierComparison(dossier,PartEvidenceDossier.Parse(manifest.ToJsonString()));
            SelfTestHost.Check(!units.Facts[0].SameContext&&!units.Facts[0].NominalDelta.HasValue,"unit changes withhold deltas rather than imply automatic conversion");
            var export=PartDossierExport.Create(dossier,part);
            SelfTestHost.Check(export.ContainsKey("conditioned-assertions.json")&&export["release-boundaries.txt"].Contains("Applied to solver: false"),"evidence exchange retains literal manifest and explicit release boundaries");
            manifest["facts"][0]["minimum"]=5;
            bool order=false;
            try { PartEvidenceDossier.Parse(manifest.ToJsonString()); }
            catch(ArgumentException) { order=true; }
            SelfTestHost.Check(order,"inverted conditioned limits refuse import");
        }
    }
}
