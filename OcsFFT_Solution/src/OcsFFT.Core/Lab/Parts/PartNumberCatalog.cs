using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text.Json;

namespace Enf.OcsFFT.Core.Lab.Parts
{
    /// <summary>Bounded reference catalog; loading never opens URLs, imports
    /// electrical models or enables simulation placement.</summary>
    public sealed partial class PartNumberCatalog
    {
        public const int MaximumEntries=128;
        private static readonly Lazy<PartNumberCatalog> Embedded=new Lazy<PartNumberCatalog>(LoadEmbedded);
        public static PartNumberCatalog Default { get { return Embedded.Value; } }
        public string ManifestSha256 { get; }
        public IReadOnlyList<PartNumberReference> Entries { get; }
        public IReadOnlyList<PartEvidenceSource> Sources { get; }
        private PartNumberCatalog(List<PartNumberReference> entries,List<PartEvidenceSource> sources,string json)
        {
            ManifestSha256=Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(json))).ToLowerInvariant();
            Entries=System.Array.AsReadOnly(entries.ToArray());
            Sources=System.Array.AsReadOnly(sources.ToArray());
        }
        private static PartNumberCatalog LoadEmbedded()
        {
            using(var stream=typeof(PartNumberCatalog).Assembly.GetManifestResourceStream("Enf.OcsFFT.ReferenceParts.json"))
            {
                if(stream==null) throw new InvalidOperationException("Embedded reference-parts manifest unavailable; no substitute data is generated.");
                using(var reader=new StreamReader(stream)) return Parse(reader.ReadToEnd());
            }
        }
        public PartNumberReference FindExact(string manufacturer,string partNumber)
        {
            foreach(var entry in Entries)
                if(string.Equals(entry.Manufacturer,manufacturer,StringComparison.Ordinal)
                    &&string.Equals(entry.PartNumber,partNumber,StringComparison.Ordinal)) return entry;
            return null;
        }
        public IReadOnlyList<PartNumberReference> Search(string text)
        {
            string query=(text??"").Trim();
            if(query.Length>200) throw new ArgumentException("Reference catalog search is limited to 200 characters.");
            var matches=new List<PartNumberReference>();
            foreach(var entry in Entries)
                if(query.Length==0||Contains(entry.PartNumber,query)||Contains(entry.Manufacturer,query)
                    ||Contains(entry.Family,query)||Contains(entry.Package,query)) matches.Add(entry);
            return matches.AsReadOnly();
        }
        private static bool Contains(string text,string query)
        {
            return text.IndexOf(query,StringComparison.OrdinalIgnoreCase)>=0;
        }
        public static PartNumberCatalog Parse(string json)
        {
            if(string.IsNullOrEmpty(json)||json.Length>1024*1024) throw new ArgumentException("Reference catalog must be nonempty and at most one million characters.");
            using(var document=JsonDocument.Parse(json,new JsonDocumentOptions {MaxDepth=24}))
            {
                var root=document.RootElement;
                ExactObject(root,"schemaVersion","sources","entries");
                if(root.GetProperty("schemaVersion").GetInt32()!=1) throw new ArgumentException("Unsupported reference schema; no best-guess migration is performed.");
                var sources=new List<PartEvidenceSource>();
                var byId=new Dictionary<string,PartEvidenceSource>(StringComparer.Ordinal);
                foreach(var row in Array(root,"sources",32).EnumerateArray())
                {
                    ExactObject(row,"id","publisher","kind","url","revision","sha256","license","licenseUrl","retrievedUtc");
                    string id=Text(row,"id",100),kind=Text(row,"kind",60),hash=Text(row,"sha256",64);
                    if(!Enum.TryParse<PartEvidenceKind>(kind,false,out var evidenceKind)||!Enum.IsDefined(typeof(PartEvidenceKind),evidenceKind))
                        throw new ArgumentException("Unknown evidence source kind.");
                    if(hash.Length!=64) throw new ArgumentException("Source SHA-256 must contain exactly 64 hexadecimal characters.");
                    foreach(char c in hash) if(!Uri.IsHexDigit(c)) throw new ArgumentException("Source hash is not hexadecimal.");
                    string date=Text(row,"retrievedUtc",10);
                    if(!DateTime.TryParseExact(date,"yyyy-MM-dd",CultureInfo.InvariantCulture,DateTimeStyles.None,out _))
                        throw new ArgumentException("Source retrieval needs an explicit UTC calendar date.");
                    var source=new PartEvidenceSource(id,Text(row,"publisher",160),evidenceKind,Https(row,"url"),Text(row,"revision",100),hash,
                        Text(row,"license",120),Https(row,"licenseUrl"),date);
                    if(!byId.TryAdd(id,source)) throw new ArgumentException("Duplicate evidence source ID.");
                    sources.Add(source);
                }
                var entries=new List<PartNumberReference>();
                var identities=new HashSet<string>(StringComparer.Ordinal);
                foreach(var row in Array(root,"entries",MaximumEntries).EnumerateArray())
                {
                    string manufacturer=Text(row,"manufacturer",160),number=Text(row,"partNumber",120);
                    if(!identities.Add(manufacturer+"|"+number)) throw new ArgumentException("Duplicate exact manufacturer/ordering-code identity.");
                    if(!byId.TryGetValue(Text(row,"sourceId",100),out var source)) throw new ArgumentException("Unknown evidence source reference.");
                    entries.Add(ReadEntry(row,manufacturer,number,source));
                }
                return new PartNumberCatalog(entries,sources,json);
            }
        }
        private static PartNumberReference ReadEntry(JsonElement row,string manufacturer,string number,PartEvidenceSource source)
        {
            ExactObject(row,"manufacturer","partNumber","family","package","sourceId","sourceLocator","identityBasis","notes","pads","connections","packageLines","packageCircles","gates");
            var pads=new List<PartCadPad>();
            foreach(var pad in Array(row,"pads",256).EnumerateArray())
            {
                ExactObject(pad,"number","xMm","yMm","widthMm","heightMm","rotationDegrees");
                if(pad.GetProperty("rotationDegrees").GetInt32()!=0) throw new ArgumentException("Rotated CAD lands are not supported; no unrotated replacement is drawn.");
                pads.Add(new PartCadPad(Text(pad,"number",32),Number(pad,"xMm"),Number(pad,"yMm"),Positive(pad,"widthMm"),Positive(pad,"heightMm")));
            }
            var connections=new List<PartCadConnection>();
            foreach(var c in Array(row,"connections",256).EnumerateArray())
            {
                ExactObject(c,"pad","gate","signal");
                connections.Add(new PartCadConnection(Text(c,"pad",32),Text(c,"gate",40),Text(c,"signal",80)));
            }
            var circles=new List<PartCadCircle>();
            foreach(var c in Array(row,"packageCircles",256).EnumerateArray())
            {
                ExactObject(c,"xMm","yMm","radiusMm","widthMm","layer");
                circles.Add(new PartCadCircle(Number(c,"xMm"),Number(c,"yMm"),Positive(c,"radiusMm"),Nonnegative(c,"widthMm"),Layer(c)));
            }
            var gates=new List<PartCadGate>();
            foreach(var gate in Array(row,"gates",64).EnumerateArray())
            {
                ExactObject(gate,"name","symbol","xMm","yMm","lines","pins");
                var pins=new List<PartCadSymbolPin>();
                foreach(var pin in Array(gate,"pins",256).EnumerateArray())
                {
                    ExactObject(pin,"signal","xMm","yMm","rotationDegrees");
                    int rotation=pin.GetProperty("rotationDegrees").GetInt32();
                    if(rotation!=0&&rotation!=90&&rotation!=180&&rotation!=270) throw new ArgumentException("Only explicit cardinal CAD pin rotations can be previewed.");
                    pins.Add(new PartCadSymbolPin(Text(pin,"signal",80),Number(pin,"xMm"),Number(pin,"yMm"),rotation));
                }
                gates.Add(new PartCadGate(Text(gate,"name",40),Text(gate,"symbol",80),Number(gate,"xMm"),Number(gate,"yMm"),Lines(gate,"lines"),pins));
            }
            ValidateMapping(pads,connections,gates);
            return new PartNumberReference(manufacturer,number,Text(row,"family",100),Text(row,"package",100),source,
                Text(row,"sourceLocator",400),Text(row,"identityBasis",500),Text(row,"notes",3000),pads,connections,Lines(row,"packageLines"),circles,gates);
        }
    }
}
