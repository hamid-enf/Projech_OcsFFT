using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Text.Json;
using Enf.OcsFFT.Core.Lab.Domain;
using Enf.OcsFFT.Core.Lab.Solver;

namespace Enf.OcsFFT.Core.Lab.Parts
{
    public sealed class DiscreteNetworkBranch
    {
        public string Name { get; }
        public ElementKind Kind { get; }
        public string A { get; }
        public string B { get; }
        public double Value { get; }
        public string Unit => Kind==ElementKind.Resistor?"ohm":Kind==ElementKind.Capacitor?"F":"H";
        public DiscreteNetworkBranch(string name,ElementKind kind,string a,string b,double value)
        {
            DiscretePassiveNetwork.Identifier(name); DiscretePassiveNetwork.Identifier(a); DiscretePassiveNetwork.Identifier(b);
            if(kind!=ElementKind.Resistor&&kind!=ElementKind.Capacitor&&kind!=ElementKind.Inductor)
                throw new ArgumentException("Source network permits literal positive R/C/L branches only.");
            char prefix=kind==ElementKind.Resistor?'R':kind==ElementKind.Capacitor?'C':'L';
            if(char.ToUpperInvariant(name[0])!=prefix||a.Equals(b,StringComparison.OrdinalIgnoreCase)||!double.IsFinite(value)||value<1e-24||value>1e18)
                throw new ArgumentException("Invalid source-network branch identity, endpoints or positive finite SI value.");
            Name=name; Kind=kind; A=a; B=b; Value=value;
        }
    }
    /// <summary>A finite literal two-port-terminal passive topology, not a
    /// SPICE interpreter, reduced equivalent or authenticated vendor model.</summary>
    public sealed class DiscretePassiveNetwork
    {
        public const int MaximumBranches=96;
        public const int MaximumNodes=48;
        public string NativeModel { get; }
        public string SourceSha256 { get; }
        public string PortA { get; }
        public string PortB { get; }
        public double MinimumFrequencyHz { get; }
        public double MaximumFrequencyHz { get; }
        public IReadOnlyList<DiscreteNetworkBranch> Branches { get; }
        public IReadOnlyList<string> Nodes { get; }
        public string Json { get; }
        public DiscretePassiveNetwork(string nativeModel,string sourceSha256,string portA,string portB,double minimum,double maximum,IEnumerable<DiscreteNetworkBranch> branches)
        {
            Identifier(nativeModel); Identifier(portA); Identifier(portB);
            if(sourceSha256==null||sourceSha256.Length!=64||sourceSha256.Any(c=>!Uri.IsHexDigit(c))) throw new ArgumentException("Source network needs original-byte SHA-256.");
            if(portA.Equals(portB,StringComparison.OrdinalIgnoreCase)||!double.IsFinite(minimum)||!double.IsFinite(maximum)||minimum<=0||maximum<=minimum||maximum>1e15)
                throw new ArgumentException("Distinct source ports and explicit finite 0 < minimum < maximum <= 1e15 Hz are required.");
            if(branches==null) throw new ArgumentNullException(nameof(branches));
            var rows=new List<DiscreteNetworkBranch>();
            foreach(var branch in branches)
            {
                if(rows.Count>=MaximumBranches) throw new ArgumentException("Passive source topology exceeds 96 branches.");
                rows.Add(branch);
            }
            if(rows.Count==0) throw new ArgumentException("Passive source topology needs 1 .. 96 branches.");
            var names=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var canonical=new Dictionary<string,string>(StringComparer.OrdinalIgnoreCase) {{portA,portA},{portB,portB}};
            var adjacency=new Dictionary<string,List<string>>(StringComparer.OrdinalIgnoreCase);
            foreach(var row in rows)
            {
                if(row==null||!names.Add(row.Name)) throw new ArgumentException("Null/duplicate source-network branch.");
                foreach(string node in new[]{row.A,row.B})
                {
                    if(!canonical.ContainsKey(node)) canonical.Add(node,node);
                    if(!adjacency.ContainsKey(node)) adjacency.Add(node,new List<string>());
                }
                adjacency[row.A].Add(row.B); adjacency[row.B].Add(row.A);
            }
            if(canonical.Count>MaximumNodes||!adjacency.ContainsKey(portA)||!adjacency.ContainsKey(portB))
                throw new ArgumentException("Passive source node budget exceeded or a declared port has no branch.");
            var visited=new HashSet<string>(StringComparer.OrdinalIgnoreCase); var queue=new Queue<string>();
            queue.Enqueue(portA); visited.Add(portA);
            while(queue.Count>0)
            {
                string node=queue.Dequeue();
                foreach(string next in adjacency[node]) if(visited.Add(next)) queue.Enqueue(next);
            }
            if(visited.Count!=canonical.Count) throw new ArgumentException("Source topology contains disconnected ports or isolated internal subnetworks; nothing is grounded or discarded to repair it.");
            var normalized=new List<DiscreteNetworkBranch>();
            foreach(var row in rows) normalized.Add(new DiscreteNetworkBranch(row.Name,row.Kind,canonical[row.A],canonical[row.B],row.Value));
            NativeModel=nativeModel; SourceSha256=sourceSha256.ToLowerInvariant(); PortA=portA; PortB=portB;
            MinimumFrequencyHz=minimum; MaximumFrequencyHz=maximum;
            Branches=new ReadOnlyCollection<DiscreteNetworkBranch>(normalized);
            Nodes=new ReadOnlyCollection<string>(canonical.Values.OrderBy(n=>n,StringComparer.Ordinal).ToList());
            Json=Serialize();
        }
        public static void Identifier(string text)
        {
            if(string.IsNullOrEmpty(text)||text.Length>100) throw new ArgumentException("Bounded native model/element/node identifier required.");
            foreach(char c in text) if(!char.IsAsciiLetterOrDigit(c)&&c!='_'&&c!='-'&&c!='.')
                throw new ArgumentException("Native identifiers allow ASCII letters/digits, underscore, dash and dot only; no directives, paths or expressions.");
        }
        public void CheckFrequency(double frequency)
        {
            if(!double.IsFinite(frequency)||frequency<0||frequency>MaximumFrequencyHz||frequency>0&&frequency<MinimumFrequencyHz)
                throw new InvalidOperationException("Source passive network is outside its explicit declared frequency interval; no vendor bandwidth is inferred.");
        }
        public IEnumerable<ParameterSpec> Parameters(Provenance provenance)
        {
            foreach(var row in Branches)
            {
                var p=ParameterSpec.Exact(row.Name,row.Unit,row.Value,provenance);
                p.ValidWithinFrequency(MinimumFrequencyHz,MaximumFrequencyHz); yield return p;
            }
        }
        private string Serialize()
        {
            using(var stream=new System.IO.MemoryStream())
            {
                using(var writer=new Utf8JsonWriter(stream))
                {
                    writer.WriteStartObject(); writer.WriteString("nativeModel",NativeModel); writer.WriteString("sourceSha256",SourceSha256);
                    writer.WriteString("portA",PortA); writer.WriteString("portB",PortB);
                    writer.WriteNumber("minimumHz",MinimumFrequencyHz); writer.WriteNumber("maximumHz",MaximumFrequencyHz);
                    writer.WriteStartArray("branches");
                    foreach(var row in Branches)
                    {
                        writer.WriteStartObject(); writer.WriteString("name",row.Name); writer.WriteString("kind",row.Kind.ToString());
                        writer.WriteString("a",row.A); writer.WriteString("b",row.B); writer.WriteNumber("value",row.Value); writer.WriteEndObject();
                    }
                    writer.WriteEndArray(); writer.WriteEndObject();
                }
                return Encoding.UTF8.GetString(stream.ToArray());
            }
        }
        private static void Fields(JsonElement row,params string[] expected)
        {
            if(row.ValueKind!=JsonValueKind.Object) throw new ArgumentException("Network record must be an object.");
            var allowed=new HashSet<string>(expected,StringComparer.Ordinal); var seen=new HashSet<string>(StringComparer.Ordinal);
            foreach(var field in row.EnumerateObject()) if(!allowed.Contains(field.Name)||!seen.Add(field.Name)) throw new ArgumentException("Unknown/duplicate source-network field: "+field.Name);
            if(seen.Count!=allowed.Count) throw new ArgumentException("Missing source-network field; no defaults inferred.");
        }
        public static DiscretePassiveNetwork Read(JsonElement root,string expectedSourceSha256)
        {
            Fields(root,"nativeModel","sourceSha256","portA","portB","minimumHz","maximumHz","branches");
            var rows=new List<DiscreteNetworkBranch>(); var array=root.GetProperty("branches");
            if(array.ValueKind!=JsonValueKind.Array||array.GetArrayLength()>MaximumBranches) throw new ArgumentException("Bounded source-network branch array required.");
            foreach(var row in array.EnumerateArray())
            {
                Fields(row,"name","kind","a","b","value");
                string kindText=row.GetProperty("kind").GetString();
                if(!Enum.TryParse(kindText,false,out ElementKind kind)||kind.ToString()!=kindText) throw new ArgumentException("Explicit source-network R/C/L kind required.");
                rows.Add(new DiscreteNetworkBranch(row.GetProperty("name").GetString(),kind,row.GetProperty("a").GetString(),row.GetProperty("b").GetString(),row.GetProperty("value").GetDouble()));
            }
            var result=new DiscretePassiveNetwork(root.GetProperty("nativeModel").GetString(),root.GetProperty("sourceSha256").GetString(),root.GetProperty("portA").GetString(),
                root.GetProperty("portB").GetString(),root.GetProperty("minimumHz").GetDouble(),root.GetProperty("maximumHz").GetDouble(),rows);
            if(!result.SourceSha256.Equals(expectedSourceSha256,StringComparison.OrdinalIgnoreCase)) throw new ArgumentException("Native-network byte receipt differs from the exact part's electrical source receipt.");
            return result;
        }
        public string Describe()
        {
            var text=new StringBuilder("LITERAL MULTI-BRANCH PASSIVE SOURCE TOPOLOGY — no main-value substitution\n");
            text.Append("Native model ").Append(NativeModel).Append("; original byte SHA-256 ").AppendLine(SourceSha256);
            text.Append("Ports ").Append(PortA).Append(" / ").Append(PortB).Append("; nodes ").Append(Nodes.Count).Append("; branches ").Append(Branches.Count).AppendLine();
            text.Append("Declared interval ").Append(MinimumFrequencyHz.ToString("G17",CultureInfo.InvariantCulture)).Append(" .. ").Append(MaximumFrequencyHz.ToString("G17",CultureInfo.InvariantCulture)).AppendLine(" Hz; an owner assertion, not manufacturer certification");
            foreach(var row in Branches) text.Append(row.Name).Append(" · ").Append(row.Kind).Append(" · ").Append(row.A).Append(" → ").Append(row.B).Append(" · ").Append(row.Value.ToString("G17",CultureInfo.InvariantCulture)).Append(' ').AppendLine(row.Unit);
            text.AppendLine("Positive-frequency use is bounded by the declared interval. Exact DC is evaluated as the mathematical R/C/L limit for operating-point initialization; this does not certify a vendor model's DC leakage, temperature behavior or bias validity.");
            text.AppendLine("Only literal positive R/C/L branches are represented. No source, mutual coupling, expression, semiconductor, behavioral law, temperature dependence or safety rating is silently approximated. Internal numeric nodes are solver-only, not additional physical package pins.");
            return text.ToString();
        }
    }
}
