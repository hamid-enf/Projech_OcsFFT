using System;
using System.Globalization;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Enf.OcsFFT.Core.Lab.Domain;
using Enf.OcsFFT.Core.Lab.Editing;
using static Enf.OcsFFT.Core.CarrierBoundaryFixture;
using static Enf.OcsFFT.Core.PublicationFixture;

namespace Enf.OcsFFT.Core
{
    internal static class DocumentChangeExportTests
    {
        public static void Run()
        {
            EmptyHeader();
            SixColumns();
            SectionIdentity();
            ExactLengths();
            ExactDigests();
            DifferentDigests();
            ExportDoesNotExposeValues();
            InvariantNumbers();
            StableNewlines();
            DeterministicCopy();
            MultilineMetadata();
            ReverseInventory();
            ImmutableAfterInputMutation();
            ReadOnlyChangedKeys();
            DescriptionScope();
        }
        private static void EmptyHeader()
        {
            var source=Project(Primitive());
            string csv=ProjectDocumentChangeInventory.Inspect(source,source).SectionCsv();
            Check(csv.Split('\n').Length==2,"empty inventory exports only header and final LF");
            Check(csv.StartsWith("section,kind,before_characters,after_characters,before_sha256,after_sha256\n",StringComparison.Ordinal),"stable section CSV schema");
        }
        private static void SixColumns()
        {
            var source=Project(Primitive());
            string csv=ProjectDocumentChangeInventory.Inspect(source,Moved(source)).SectionCsv();
            var lines=csv.Split('\n').Where(l=>l.Length!=0).ToArray();
            Check(lines.Length==2,"single changed section one data row");
            Check(lines.All(l=>l.Split(',').Length==6),"fixed six columns for canonical internal section names");
        }
        private static void SectionIdentity()
        {
            var source=Project(Primitive());
            string csv=ProjectDocumentChangeInventory.Inspect(source,Moved(source)).SectionCsv();
            Check(csv.Contains("\"placements\",Placement,"),"section and ownership category exported together");
            Check(!csv.Contains(Owner.Value),"section CSV does not unnecessarily duplicate owner identity records");
        }
        private static void ExactLengths()
        {
            var before=Project(Primitive());
            var after=Moved(before);
            var row=ProjectDocumentChangeInventory.Inspect(before,after).Sections.Single();
            using(var oldJson=JsonDocument.Parse(ProjectPublicationPlan.Encode(before)))
            using(var newJson=JsonDocument.Parse(ProjectPublicationPlan.Encode(after)))
            {
                Check(row.BeforeCharacters==oldJson.RootElement.GetProperty("placements").GetRawText().Length,"before length counts exact canonical section characters");
                Check(row.AfterCharacters==newJson.RootElement.GetProperty("placements").GetRawText().Length,"after length counts exact canonical section characters");
            }
        }
        private static string Digest(string text)
        {
            return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(text)));
        }
        private static void ExactDigests()
        {
            var before=Project(Primitive());
            var after=Moved(before);
            var row=ProjectDocumentChangeInventory.Inspect(before,after).Sections.Single();
            using(var oldJson=JsonDocument.Parse(ProjectPublicationPlan.Encode(before)))
            using(var newJson=JsonDocument.Parse(ProjectPublicationPlan.Encode(after)))
            {
                Check(row.BeforeDigest==Digest(oldJson.RootElement.GetProperty("placements").GetRawText()),"before digest independently recomputed from canonical section");
                Check(row.AfterDigest==Digest(newJson.RootElement.GetProperty("placements").GetRawText()),"after digest independently recomputed from canonical section");
            }
        }
        private static void DifferentDigests()
        {
            var before=Project(Primitive());
            var row=ProjectDocumentChangeInventory.Inspect(before,Moved(before)).Sections.Single();
            Check(row.BeforeDigest.Length==64&&row.AfterDigest.Length==64,"section digests are fixed SHA256 hex length");
            Check(row.BeforeDigest!=row.AfterDigest,"actual canonical section mutation has different digest");
        }
        private static void ExportDoesNotExposeValues()
        {
            var before=Project(Primitive());
            var after=ProjectPhysicalEdits.Copy(before);
            after.Title="PRIVATE_SENTINEL_not_a_summary_column";
            string csv=ProjectDocumentChangeInventory.Inspect(before,after).SectionCsv();
            Check(!csv.Contains(after.Title),"section export excludes raw imported metadata contents");
            Check(csv.Contains("\"title\",Metadata,"),"redacted values still retain changed section attribution");
        }
        private static void InvariantNumbers()
        {
            var before=Project(Primitive());
            var inventory=ProjectDocumentChangeInventory.Inspect(before,Moved(before));
            string expected=inventory.SectionCsv();
            var prior=CultureInfo.CurrentCulture;
            try
            {
                CultureInfo.CurrentCulture=CultureInfo.GetCultureInfo("sv-SE");
                Check(inventory.SectionCsv()==expected,"section CSV independent of decimal-comma UI culture");
            }
            finally { CultureInfo.CurrentCulture=prior; }
        }
        private static void StableNewlines()
        {
            var before=Project(Primitive());
            string csv=ProjectDocumentChangeInventory.Inspect(before,Moved(before)).SectionCsv();
            Check(!csv.Contains('\r')&&csv.EndsWith("\n",StringComparison.Ordinal),"section CSV uses deterministic LF with final terminator");
            Check(!csv.StartsWith("\ufeff",StringComparison.Ordinal),"section CSV text contains no hidden BOM");
        }
        private static void DeterministicCopy()
        {
            var before=Project(Primitive());
            var after=Moved(before);
            string one=ProjectDocumentChangeInventory.Inspect(before,after).SectionCsv();
            string two=ProjectDocumentChangeInventory.Inspect(ProjectPhysicalEdits.Copy(before),ProjectPhysicalEdits.Copy(after)).SectionCsv();
            Check(one==two,"strict copies export same canonical section diff");
        }
        private static void MultilineMetadata()
        {
            var before=Project(Primitive());
            var after=ProjectPhysicalEdits.Copy(before);
            after.Title="line one, quoted \"title\"\nline two";
            string csv=ProjectDocumentChangeInventory.Inspect(before,after).SectionCsv();
            Check(csv.Split('\n').Length==3,"multiline metadata values cannot inject CSV rows because values are not exported");
            Check(!csv.Contains("line two"),"multiline raw title excluded from digest-only export");
        }
        private static void ReverseInventory()
        {
            var plan=new Workspace().Plan();
            var forward=plan.InspectChanges().Sections.Single();
            var reverse=plan.Reverse("undo").InspectChanges().Sections.Single();
            Check(forward.BeforeDigest==reverse.AfterDigest&&forward.AfterDigest==reverse.BeforeDigest,"reverse diff exchanges exact section digests");
            Check(forward.BeforeCharacters==reverse.AfterCharacters,"reverse diff exchanges section lengths");
        }
        private static void ImmutableAfterInputMutation()
        {
            var before=Project(Primitive());
            var after=Moved(before);
            var inventory=ProjectDocumentChangeInventory.Inspect(before,after);
            string expected=inventory.SectionCsv();
            after.Title="later edit";
            before.Title="another later edit";
            Check(inventory.SectionCsv()==expected,"returned inventory has no retained mutable project aliases");
        }
        private static void ReadOnlyChangedKeys()
        {
            var before=Project(Primitive());
            var inventory=ProjectDocumentChangeInventory.Inspect(before,Moved(before));
            var names=(System.Collections.Generic.IList<string>)inventory.ChangedPlacements;
            SelfTestHost.CheckThrows<NotSupportedException>(()=>names.Clear(),"changed-placement attribution read only");
        }
        private static void DescriptionScope()
        {
            var before=Project(Primitive());
            string text=ProjectDocumentChangeInventory.Inspect(before,Moved(before)).Describe();
            Check(text.Contains("not proof"),"record inventory cannot certify electrical equivalence");
            Check(text.Contains("Runtime acceptance remains separate"),"record inventory cannot approve accepted solver state");
            Check(text.Contains(Owner.Value),"human report still attributes actual moved owner");
        }
    }
}
