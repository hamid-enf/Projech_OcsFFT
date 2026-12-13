using System;
using System.Collections.Generic;
using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace Enf.OcsFFT.Core.Lab.Parts
{
    public sealed class PartDossierDocument
    {
        public string Id { get; }
        public string Publisher { get; }
        public string Title { get; }
        public string Url { get; }
        public string Revision { get; }
        public string Sha256 { get; }
        internal PartDossierDocument(string id,string publisher,string title,string url,string revision,string hash)
        {
            Id=id; Publisher=publisher; Title=title; Url=url; Revision=revision; Sha256=hash;
        }
    }
    public sealed class PartDossierFact
    {
        public string Id { get; }
        public string Domain { get; }
        public string Quantity { get; }
        public string Unit { get; }
        public double? Minimum { get; }
        public double? Nominal { get; }
        public double? Maximum { get; }
        public string Conditions { get; }
        public string Locator { get; }
        public string Quotation { get; }
        public PartDossierDocument Document { get; }
        internal PartDossierFact(string id,string domain,string quantity,string unit,double? min,double? nominal,double? max,
            string conditions,string locator,string quotation,PartDossierDocument document)
        {
            Id=id; Domain=domain; Quantity=quantity; Unit=unit;
            Minimum=min; Nominal=nominal; Maximum=max;
            Conditions=conditions; Locator=locator; Quotation=quotation; Document=document;
        }
    }

    /// <summary>Conditioned numeric source assertions for one exact part.
    /// Importing claims, or matching a document digest, never verifies their
    /// transcription/authorship and never binds values to an electrical model.</summary>
    public sealed partial class PartEvidenceDossier
    {
        public const int MaximumCharacters=256*1024;
        public string Manufacturer { get; }
        public string PartNumber { get; }
        public string IdentityKey { get { return Manufacturer+"|"+PartNumber; } }
        public string ManifestSha256 { get; }
        public string Json { get; }
        public IReadOnlyList<PartDossierDocument> Documents { get; }
        public IReadOnlyList<PartDossierFact> Facts { get; }
        public bool ManufacturerVerified { get { return false; } }
        public bool CanApplyToSolver { get { return false; } }
        private PartEvidenceDossier(string manufacturer,string number,string json,List<PartDossierDocument> documents,List<PartDossierFact> facts)
        {
            Manufacturer=manufacturer; PartNumber=number; Json=json;
            ManifestSha256=Digest(Encoding.UTF8.GetBytes(json));
            Documents=Array.AsReadOnly(documents.ToArray());
            Facts=Array.AsReadOnly(facts.ToArray());
        }
        public static PartEvidenceDossier Parse(string json)
        {
            if(string.IsNullOrEmpty(json)||json.Length>MaximumCharacters) throw new ArgumentException("Evidence dossier is empty or exceeds 256 Ki characters.");
            using(var parsed=JsonDocument.Parse(json,new JsonDocumentOptions {MaxDepth=16}))
            {
                var root=parsed.RootElement;
                Object(root,"schemaVersion","manufacturer","partNumber","documents","facts");
                if(root.GetProperty("schemaVersion").GetInt32()!=1) throw new ArgumentException("Unsupported conditioned-evidence dossier schema.");
                string manufacturer=Text(root,"manufacturer",160),number=Text(root,"partNumber",120);
                if(manufacturer.IndexOf('|')>=0||number.IndexOf('|')>=0) throw new ArgumentException("Exact dossier identity cannot contain the reserved separator.");
                var documents=new List<PartDossierDocument>();
                var sources=new Dictionary<string,PartDossierDocument>(StringComparer.Ordinal);
                foreach(var row in Rows(root,"documents",16).EnumerateArray())
                {
                    Object(row,"id","publisher","title","url","revision","sha256");
                    string id=Text(row,"id",80),hash=Text(row,"sha256",64);
                    if(hash.Length!=64) throw new ArgumentException("Document digest requires exactly 64 hexadecimal characters.");
                    foreach(char c in hash) if(!Uri.IsHexDigit(c)) throw new ArgumentException("Document SHA-256 is not hexadecimal.");
                    string url=Text(row,"url",1000);
                    if(!Uri.TryCreate(url,UriKind.Absolute,out var uri)||uri.Scheme!="https"||uri.UserInfo.Length!=0)
                        throw new ArgumentException("Document URL must be explicit credential-free HTTPS metadata; it will not be fetched.");
                    var source=new PartDossierDocument(id,Text(row,"publisher",160),Text(row,"title",200),url,Text(row,"revision",100),hash.ToLowerInvariant());
                    if(!sources.TryAdd(id,source)) throw new ArgumentException("Duplicate dossier document identity.");
                    documents.Add(source);
                }
                var facts=new List<PartDossierFact>();
                var ids=new HashSet<string>(StringComparer.Ordinal);
                foreach(var row in Rows(root,"facts",128).EnumerateArray())
                {
                    Object(row,"id","domain","quantity","unit","minimum","nominal","maximum","conditions","locator","quotation","documentId");
                    string id=Text(row,"id",80),domain=Text(row,"domain",30);
                    if(!ids.Add(id)) throw new ArgumentException("Duplicate evidence fact identity.");
                    if(domain!="electrical"&&domain!="mechanical") throw new ArgumentException("Evidence domain must explicitly be electrical or mechanical.");
                    double? min=Value(row,"minimum"),nominal=Value(row,"nominal"),max=Value(row,"maximum");
                    if(!min.HasValue&&!nominal.HasValue&&!max.HasValue) throw new ArgumentException("At least one explicitly transcribed numeric limit/value is required; unknown is not zero.");
                    if(min.HasValue&&nominal.HasValue&&min.Value>nominal.Value||nominal.HasValue&&max.HasValue&&nominal.Value>max.Value||min.HasValue&&max.HasValue&&min.Value>max.Value)
                        throw new ArgumentException("Evidence min/nominal/max are out of order under the same stated conditions.");
                    if(!sources.TryGetValue(Text(row,"documentId",80),out var source)) throw new ArgumentException("Fact refers to an absent source document.");
                    facts.Add(new PartDossierFact(id,domain,Text(row,"quantity",120),Text(row,"unit",40),min,nominal,max,
                        Text(row,"conditions",600),Text(row,"locator",240),Text(row,"quotation",800),source));
                }
                if(documents.Count==0||facts.Count==0) throw new ArgumentException("Dossier needs explicit source documents and conditioned numeric facts; an empty dossier is not evidence.");
                return new PartEvidenceDossier(manufacturer,number,json,documents,facts);
            }
        }
        public void RequireIdentity(PartNumberReference part)
        {
            if(part==null||Manufacturer!=part.Manufacturer||PartNumber!=part.PartNumber)
                throw new ArgumentException("Dossier manufacturer and complete ordering code must exactly match the selected reference. No family/suffix substitution.");
        }
        public string MatchLocalDocument(string documentId,byte[] bytes)
        {
            if(bytes==null||bytes.Length==0||bytes.Length>32*1024*1024) throw new ArgumentException("Local source document must be nonempty and at most 32 MiB.");
            PartDossierDocument source=null;
            foreach(var document in Documents) if(document.Id==documentId) { source=document; break; }
            if(source==null) throw new ArgumentException("Select an explicit dossier document identity.");
            string actual=Digest(bytes);
            if(actual!=source.Sha256) throw new ArgumentException("Local document bytes do not match the dossier SHA-256. No matching-evidence receipt is created.");
            return "LOCAL DOCUMENT BYTE MATCH ONLY\nPart: "+IdentityKey+"\nDossier manifest SHA-256: "+ManifestSha256
                +"\nDocument: "+source.Id+" · "+source.Title+"\nSHA-256: "+actual
                +"\nThis confirms byte identity only, not publisher authenticity, manufacturer approval, numeric transcription, operating conditions, package identity, simulation calibration or owner acceptance. Local path and document contents are not copied into this receipt.\n";
        }
        private static string Digest(byte[] bytes) { return Convert.ToHexString(SHA256.HashData(bytes)).ToLowerInvariant(); }
    }
}
