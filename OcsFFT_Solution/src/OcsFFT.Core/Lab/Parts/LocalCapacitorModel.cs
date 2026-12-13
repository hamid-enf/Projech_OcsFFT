using System;
using System.Collections.Generic;
using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using Enf.OcsFFT.Core.Lab.Domain;
using Enf.OcsFFT.Core.Lab.Solver;

namespace Enf.OcsFFT.Core.Lab.Parts
{
    /// <summary>Constrained local numeric RC/ESL extraction. Not a SPICE
    /// interpreter. Nothing is executed, downloaded or licensed by this parser.</summary>
    public sealed class LocalCapacitorModel
    {
        public const int MaximumBytes=2*1024*1024;
        private readonly string[] _lines;
        public string SourceSha256 { get; }
        public IReadOnlyList<string> Choices { get; }
        private LocalCapacitorModel(string[] lines,string hash,List<string> choices)
        {
            _lines=lines;
            SourceSha256=hash;
            Choices=choices.AsReadOnly();
        }
        public static LocalCapacitorModel Parse(byte[] bytes)
        {
            if(bytes==null||bytes.Length==0||bytes.Length>MaximumBytes)
                throw new ArgumentException("Local model source must be nonempty and at most 2 MiB.");
            string text=new UTF8Encoding(false,true).GetString(bytes).TrimStart('\ufeff');
            var lines=text.Replace("\r\n","\n").Replace('\r','\n').Split('\n');
            if(lines.Length>30000) throw new ArgumentException("Local model source line budget exceeded.");
            var choices=new List<string>();
            var names=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            string active=null;
            foreach(string raw in lines)
            {
                string[] tokens=Tokens(raw);
                if(tokens.Length==0) continue;
                if(tokens[0].Equals(".subckt",StringComparison.OrdinalIgnoreCase))
                {
                    if(active!=null||tokens.Length!=4) throw new ArgumentException("Only non-nested explicit two-terminal subcircuits can be enumerated.");
                    active=Identifier(tokens[1]);
                    if(!names.Add(active)) throw new ArgumentException("Duplicate source subcircuit identity is ambiguous.");
                    choices.Add(active);
                    if(choices.Count>2048) throw new ArgumentException("Too many subcircuits; provide a curated local source.");
                }
                else if(tokens[0].Equals(".ends",StringComparison.OrdinalIgnoreCase))
                {
                    if(active==null||tokens.Length>2||tokens.Length==2&&!tokens[1].Equals(active,StringComparison.OrdinalIgnoreCase))
                        throw new ArgumentException("Unmatched explicit source subcircuit ending.");
                    active=null;
                }
            }
            if(active!=null||choices.Count==0) throw new ArgumentException("No complete two-terminal native subcircuit inventory.");
            string hash=Convert.ToHexString(SHA256.HashData(bytes)).ToLowerInvariant();
            return new LocalCapacitorModel(lines,hash,choices);
        }
        public PartValue Extract(string selected,string publisher,string sourceUrl,string revision,string permissionBasis)
        {
            selected=Identifier(selected);
            Required(publisher,160);
            Required(sourceUrl,1000);
            Required(revision,100);
            Required(permissionBasis,300);
            if(!Uri.TryCreate(sourceUrl,UriKind.Absolute,out var url)||url.Scheme!="https"||url.UserInfo.Length!=0)
                throw new ArgumentException("Explicit credential-free HTTPS source metadata is required, never fetched.");
            string terminalA=null,terminalB=null;
            bool active=false,found=false;
            var elements=new Dictionary<string,string[]>(StringComparer.OrdinalIgnoreCase);
            foreach(string raw in _lines)
            {
                var row=Tokens(raw);
                if(row.Length==0) continue;
                if(row[0].Equals(".subckt",StringComparison.OrdinalIgnoreCase))
                {
                    active=row[1].Equals(selected,StringComparison.Ordinal);
                    if(active) { found=true; terminalA=row[2]; terminalB=row[3]; }
                    continue;
                }
                if(row[0].Equals(".ends",StringComparison.OrdinalIgnoreCase)) { active=false; continue; }
                if(!active) continue;
                if(row.Length!=4||!elements.TryAdd(row[0],row))
                    throw new ArgumentException("Selected source must have four distinct literal two-terminal numeric elements; expressions/continuations/directives are refused.");
            }
            if(!found||elements.Count!=4||terminalA==terminalB)
                throw new ArgumentException("Choose one exact source subcircuit with four explicit Rser/Lser/C1/Rpar elements and distinct ports.");
            string[] rs=Element(elements,"Rser"),ls=Element(elements,"Lser"),cap=Element(elements,"C1"),rp=Element(elements,"Rpar");
            if(rs[1]!=terminalA||ls[1]!=terminalB||rs[2]!=cap[1]||ls[2]!=cap[2]
                ||rp[1]!=cap[1]||rp[2]!=cap[2]||cap[1]==cap[2]
                ||cap[1]==terminalA||cap[1]==terminalB||cap[2]==terminalA||cap[2]==terminalB)
                throw new ArgumentException("Selected topology is not explicit terminal-A Rser → C||Rpar ← Lser terminal-B. No approximate topology translation.");
            double resistance=Number(rs[3]),inductance=Number(ls[3]),capacitance=Number(cap[3]),leakage=Number(rp[3]);
            var receipt=new Provenance(SourceKind.UserDefined,
                "Owner-selected local source: "+publisher+"; "+sourceUrl+"; subcircuit "+selected+"; SHA-256 "+SourceSha256,
                "Literal Rser/Lser/C1/Rpar extraction; permission asserted: "+permissionBasis,null,revision);
            var parameters=new Dictionary<string,ParameterSpec>(StringComparer.Ordinal);
            foreach(string key in PassiveModel.Keys)
            {
                string unit=key=="tcr"?"1/K":key.EndsWith("R",StringComparison.Ordinal)?"ohm":key.EndsWith("L",StringComparison.Ordinal)?"H":"F";
                double value=key=="seriesR"?resistance:key=="seriesL"?inductance:key=="parallelR"?leakage:0;
                parameters.Add(key,ParameterSpec.Exact(key,unit,value,receipt));
            }
            // Series elements commute for this two-terminal linear network.
            // Leakage must remain across C, NOT across the external terminals.
            var model=new PassiveModel(ElementKind.Capacitor,"Local source "+selected,false,parameters,leakageAcrossPrimary:true);
            return new PartValue(ParameterSpec.Exact("C","F",capacitance,receipt),passive:model);
        }
        private static string[] Element(Dictionary<string,string[]> elements,string name)
        {
            if(!elements.TryGetValue(name,out var row))
                throw new ArgumentException("Unsupported element inventory: expected exact Rser/Lser/C1/Rpar network.");
            return row;
        }
        private static string[] Tokens(string line)
        {
            string text=line.Trim();
            if(text.StartsWith("*",StringComparison.Ordinal)||text.Length==0) return Array.Empty<string>();
            if(text.Length>2000) throw new ArgumentException("Unbounded local source line.");
            return text.Split(new[] {' ','\t'},StringSplitOptions.RemoveEmptyEntries);
        }
        private static string Identifier(string value)
        {
            Required(value,120);
            foreach(char c in value)
                if(!(char.IsLetterOrDigit(c)||c=='_'||c=='-'||c=='.'))
                    throw new ArgumentException("Only bounded literal source identities are supported; no expressions or substitutions.");
            return value;
        }
        private static void Required(string text,int maximum)
        {
            if(string.IsNullOrWhiteSpace(text)||text.Length>maximum) throw new ArgumentException("Explicit bounded source metadata is required.");
            foreach(char c in text) if(char.IsControl(c)) throw new ArgumentException("Source metadata contains a control character.");
        }
        private static double Number(string text)
        {
            if(!double.TryParse(text,NumberStyles.Float,CultureInfo.InvariantCulture,out double number)||!double.IsFinite(number)||number<=0||number>1e18)
                throw new ArgumentException("This source subset requires finite positive literal SI decimal/scientific numbers; suffixes, expressions and inferred units are refused.");
            return number;
        }
    }
}
