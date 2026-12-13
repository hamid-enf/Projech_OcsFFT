using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace Enf.OcsFFT.Core.Lab.Parts
{
    public sealed class PartDossierFactDifference
    {
        public string FactId { get; }
        public PartDossierFact Before { get; }
        public PartDossierFact After { get; }
        public bool SameContext { get; }
        public bool SameSourceReceipt { get; }
        public bool SameValues { get; }
        public bool IdenticalAssertion { get; }
        public double? MinimumDelta { get; }
        public double? NominalDelta { get; }
        public double? MaximumDelta { get; }
        internal PartDossierFactDifference(string id,PartDossierFact before,PartDossierFact after)
        {
            FactId=id;
            Before=before;
            After=after;
            if(before==null||after==null) return;
            SameContext=before.Domain==after.Domain&&before.Quantity==after.Quantity&&before.Unit==after.Unit&&before.Conditions==after.Conditions;
            SameSourceReceipt=DocumentEqual(before.Document,after.Document)&&before.Locator==after.Locator&&before.Quotation==after.Quotation;
            SameValues=before.Minimum==after.Minimum&&before.Nominal==after.Nominal&&before.Maximum==after.Maximum;
            IdenticalAssertion=SameContext&&SameSourceReceipt&&SameValues;
            if(!SameContext) return;
            MinimumDelta=Delta(before.Minimum,after.Minimum);
            NominalDelta=Delta(before.Nominal,after.Nominal);
            MaximumDelta=Delta(before.Maximum,after.Maximum);
        }
        private static double? Delta(double? before,double? after)
        {
            if(!before.HasValue||!after.HasValue) return null;
            double value=after.Value-before.Value;
            return double.IsFinite(value)?value:null;
        }
        internal static bool DocumentEqual(PartDossierDocument a,PartDossierDocument b)
        {
            return a.Id==b.Id&&a.Publisher==b.Publisher&&a.Title==b.Title&&a.Url==b.Url&&a.Revision==b.Revision&&a.Sha256==b.Sha256;
        }
    }
    /// <summary>Literal conditioned-assertion difference, not a numeric part
    /// replacement/equivalence or automatic revision-upgrade policy.</summary>
    public sealed class PartDossierComparison
    {
        public PartEvidenceDossier Before { get; }
        public PartEvidenceDossier After { get; }
        public IReadOnlyList<PartDossierFactDifference> Facts { get; }
        public IReadOnlyList<string> DocumentChanges { get; }
        public int AddedFacts { get; }
        public int RemovedFacts { get; }
        public int ChangedFacts { get; }
        public int IdenticalFacts { get; }
        public PartDossierComparison(PartEvidenceDossier before,PartEvidenceDossier after)
        {
            Before=before??throw new ArgumentNullException(nameof(before));
            After=after??throw new ArgumentNullException(nameof(after));
            if(before.IdentityKey!=after.IdentityKey) throw new ArgumentException("Conditioned-evidence revision comparison requires the same exact manufacturer and full ordering code; different parts are not substitutes.");
            var oldFacts=new Dictionary<string,PartDossierFact>(StringComparer.Ordinal);
            var newFacts=new Dictionary<string,PartDossierFact>(StringComparer.Ordinal);
            var ids=new SortedSet<string>(StringComparer.Ordinal);
            foreach(var fact in before.Facts) { oldFacts.Add(fact.Id,fact); ids.Add(fact.Id); }
            foreach(var fact in after.Facts) { newFacts.Add(fact.Id,fact); ids.Add(fact.Id); }
            var differences=new List<PartDossierFactDifference>();
            int added=0,removed=0,changed=0,identical=0;
            foreach(string id in ids)
            {
                oldFacts.TryGetValue(id,out var oldFact);
                newFacts.TryGetValue(id,out var newFact);
                var difference=new PartDossierFactDifference(id,oldFact,newFact);
                differences.Add(difference);
                if(oldFact==null) added++;
                else if(newFact==null) removed++;
                else if(difference.IdenticalAssertion) identical++;
                else changed++;
            }
            AddedFacts=added;
            RemovedFacts=removed;
            ChangedFacts=changed;
            IdenticalFacts=identical;
            Facts=differences.AsReadOnly();
            var oldDocs=new Dictionary<string,PartDossierDocument>(StringComparer.Ordinal);
            var newDocs=new Dictionary<string,PartDossierDocument>(StringComparer.Ordinal);
            var docIds=new SortedSet<string>(StringComparer.Ordinal);
            foreach(var document in before.Documents) { oldDocs.Add(document.Id,document); docIds.Add(document.Id); }
            foreach(var document in after.Documents) { newDocs.Add(document.Id,document); docIds.Add(document.Id); }
            var changes=new List<string>();
            foreach(string id in docIds)
            {
                oldDocs.TryGetValue(id,out var oldDoc);
                newDocs.TryGetValue(id,out var newDoc);
                if(oldDoc==null) changes.Add("ADDED document receipt: "+id);
                else if(newDoc==null) changes.Add("REMOVED document receipt: "+id);
                else if(!PartDossierFactDifference.DocumentEqual(oldDoc,newDoc)) changes.Add("CHANGED document receipt: "+id+" (publisher/title/URL/revision/byte digest may differ; no automatic trust transfer)");
            }
            DocumentChanges=changes.AsReadOnly();
        }
        public string ToText()
        {
            var text=new StringBuilder();
            text.AppendLine("CONDITIONED ASSERTION REVISION COMPARISON — NOT EQUIVALENCE OR APPROVAL");
            text.Append("Exact identity: ").AppendLine(Before.IdentityKey);
            text.Append("A manifest SHA-256: ").AppendLine(Before.ManifestSha256);
            text.Append("B manifest SHA-256: ").AppendLine(After.ManifestSha256);
            text.Append("Added: ").Append(AddedFacts).Append("; removed: ").Append(RemovedFacts).Append("; changed: ").Append(ChangedFacts).Append("; identical: ").AppendLine(IdenticalFacts.ToString(CultureInfo.InvariantCulture));
            foreach(string change in DocumentChanges) text.AppendLine(change);
            foreach(var fact in Facts)
            {
                text.AppendLine();
                text.Append("Fact: ").AppendLine(fact.FactId);
                if(fact.Before==null) { text.AppendLine("ADDED assertion; no prior value or source match inferred."); Detail(text,"B",fact.After); continue; }
                if(fact.After==null) { text.AppendLine("REMOVED assertion; this is not a zero, revoked limit, or newly safe operating condition."); Detail(text,"A",fact.Before); continue; }
                if(fact.IdenticalAssertion) { text.AppendLine("Identical literal assertion and source receipt, not independently verified."); continue; }
                Detail(text,"A",fact.Before);
                Detail(text,"B",fact.After);
                text.AppendLine(fact.SameSourceReceipt?"Source citation and literal quotation unchanged.":"Source citation/quotation changed. No prior document-byte match transfers to the new dossier.");
                if(!fact.SameContext)
                {
                    text.AppendLine("NUMERIC DELTAS WITHHELD: domain, quantity, literal unit or literal conditions differ. No conversion, semantic normalization or operating-point extrapolation performed.");
                    continue;
                }
                text.Append("B − A: minimum ").Append(Format(fact.MinimumDelta)).Append("; nominal ").Append(Format(fact.NominalDelta)).Append("; maximum ").AppendLine(Format(fact.MaximumDelta));
                text.AppendLine("Deltas are literal arithmetic under exactly equal context strings only. They do not establish comparable measurement methods, typical/absolute-maximum interchangeability, improvement, safety or model calibration.");
            }
            text.AppendLine("Neither dossier is installed, approved, merged or applied to the solver. Unknown numeric limits and arithmetic overflow have no reported delta; missing values are never replaced with zero. Fact identity is a supplied stable key, not a guarantee of physical equivalence.");
            return text.ToString();
        }
        private static string Format(double? number)
        {
            return number?.ToString("G17",CultureInfo.InvariantCulture)??"unavailable";
        }
        private static void Detail(StringBuilder text,string label,PartDossierFact fact)
        {
            text.Append(label).Append(": ").Append(fact.Domain).Append(" / ").Append(fact.Quantity).Append(" [").Append(fact.Unit).AppendLine("]");
            text.Append("Limits min/nominal/max: ").Append(Format(fact.Minimum)).Append(" / ").Append(Format(fact.Nominal)).Append(" / ").AppendLine(Format(fact.Maximum));
            text.Append("Conditions: ").AppendLine(fact.Conditions);
            text.Append("Citation: ").Append(fact.Document.Id).Append(" / ").AppendLine(fact.Locator);
            text.Append("Quotation: ").AppendLine(fact.Quotation);
        }
    }
}
