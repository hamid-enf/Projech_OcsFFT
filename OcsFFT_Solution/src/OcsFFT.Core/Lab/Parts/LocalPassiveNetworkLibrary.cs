using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using Enf.OcsFFT.Core.Lab.Solver;

namespace Enf.OcsFFT.Core.Lab.Parts
{
    public sealed class LocalPassiveNetworkChoice
    {
        public string Name { get; }
        public string PortA { get; }
        public string PortB { get; }
        public int FirstLine { get; }
        public int LastLine { get; }
        internal LocalPassiveNetworkChoice(string name,string a,string b,int first,int last)
        { Name=name; PortA=a; PortB=b; FirstLine=first; LastLine=last; }
        public override string ToString() { return Name+" · ports "+PortA+" / "+PortB+" · lines "+FirstLine+" .. "+LastLine; }
    }
    /// <summary>Read-only literal local-file parser. Never executes native
    /// source, evaluates expressions, follows includes or downloads anything.</summary>
    public sealed class LocalPassiveNetworkLibrary
    {
        public const int MaximumBytes=8*1024*1024;
        public const int MaximumLines=120000;
        private readonly string[] _lines;
        public string SourceSha256 { get; }
        public IReadOnlyList<LocalPassiveNetworkChoice> Choices { get; }
        private LocalPassiveNetworkLibrary(string[] lines,string hash,List<LocalPassiveNetworkChoice> choices)
        { _lines=lines; SourceSha256=hash; Choices=new ReadOnlyCollection<LocalPassiveNetworkChoice>(choices); }
        public static LocalPassiveNetworkLibrary Parse(byte[] bytes)
        {
            if(bytes==null||bytes.Length==0||bytes.Length>MaximumBytes) throw new ArgumentException("Select nonempty original native source bytes up to 8 MiB.");
            string text;
            try { text=new UTF8Encoding(false,true).GetString(bytes).TrimStart('\ufeff'); }
            catch(DecoderFallbackException ex) { throw new ArgumentException("Native source must be UTF-8 text, not PDF/binary/undecoded legacy bytes.",ex); }
            if(text.IndexOf('\0')>=0||text.StartsWith("version https://git-lfs.github.com/spec/v1",StringComparison.Ordinal))
                throw new ArgumentException("Source is binary or an LFS pointer, not native model text.");
            string[] lines=text.Replace("\r\n","\n").Replace('\r','\n').Split('\n');
            if(lines.Length>MaximumLines) throw new ArgumentException("Native library exceeds bounded line inventory.");
            var choices=new List<LocalPassiveNetworkChoice>(); var names=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            string active=null,a=null,b=null; int first=0;
            for(int i=0;i<lines.Length;i++)
            {
                var tokens=Tokens(lines[i]); if(tokens.Length==0) continue;
                if(tokens[0].Equals(".subckt",StringComparison.OrdinalIgnoreCase))
                {
                    if(active!=null) throw new ArgumentException("Nested subcircuits are unsupported; no flattened approximation is invented.");
                    if(tokens.Length!=4) throw new ArgumentException("Library inventory requires explicit two-terminal nonparameterized subcircuit headers.");
                    DiscretePassiveNetwork.Identifier(tokens[1]); DiscretePassiveNetwork.Identifier(tokens[2]); DiscretePassiveNetwork.Identifier(tokens[3]);
                    active=tokens[1]; a=tokens[2]; b=tokens[3]; first=i+1;
                    if(!names.Add(active)||choices.Count>=2048) throw new ArgumentException("Duplicate native subcircuit identity or inventory above 2048 models.");
                    if(a.Equals(b,StringComparison.OrdinalIgnoreCase)) throw new ArgumentException("Native two-terminal model has identical ports.");
                }
                else if(tokens[0].Equals(".ends",StringComparison.OrdinalIgnoreCase))
                {
                    if(active==null||tokens.Length>2||tokens.Length==2&&!tokens[1].Equals(active,StringComparison.OrdinalIgnoreCase))
                        throw new ArgumentException("Unmatched or incorrectly named native subcircuit ending at line "+(i+1));
                    choices.Add(new LocalPassiveNetworkChoice(active,a,b,first,i+1)); active=null;
                }
                else if(active==null)
                    throw new ArgumentException("Line "+(i+1)+": unsupported text/global directive outside a subcircuit. Global parameters, includes, model dependencies and analysis commands are not ignored.");
            }
            if(active!=null||choices.Count==0) throw new ArgumentException("No complete explicit native two-terminal subcircuit inventory.");
            string hash=Convert.ToHexString(SHA256.HashData(bytes)).ToLowerInvariant();
            return new LocalPassiveNetworkLibrary(lines,hash,choices);
        }
        public DiscretePassiveNetwork Extract(string exactModel,double minimumFrequency,double maximumFrequency)
        {
            LocalPassiveNetworkChoice selected=null;
            foreach(var choice in Choices) if(choice.Name==exactModel) { selected=choice; break; }
            if(selected==null) throw new ArgumentException("Choose the exact inventoried native model identity; no prefix/family match.");
            var branches=new List<DiscreteNetworkBranch>();
            for(int line=selected.FirstLine;line<selected.LastLine-1;line++)
            {
                var row=Tokens(_lines[line]); if(row.Length==0) continue;
                if(row.Length!=4||row[0].Length==0) throw new ArgumentException("Line "+(line+1)+": exactly name/node/node/literal-value required; continuations, parameters and directives are refused.");
                ElementKind kind=char.ToUpperInvariant(row[0][0]) switch
                {
                    'R'=>ElementKind.Resistor,
                    'C'=>ElementKind.Capacitor,
                    'L'=>ElementKind.Inductor,
                    _=>throw new ArgumentException("Line "+(line+1)+": unsupported native element. No source, coupling, semiconductor or behavioral substitution.")
                };
                if(branches.Count>=DiscretePassiveNetwork.MaximumBranches) throw new ArgumentException("Selected native model exceeds 96-branch support budget.");
                double value=LiteralSi(row[3],kind);
                branches.Add(new DiscreteNetworkBranch(row[0],kind,row[1],row[2],value));
            }
            return new DiscretePassiveNetwork(selected.Name,SourceSha256,selected.PortA,selected.PortB,minimumFrequency,maximumFrequency,branches);
        }
        internal static string[] Tokens(string raw)
        {
            string text=raw.Trim();
            if(text.Length==0||text.StartsWith("*",StringComparison.Ordinal)) return Array.Empty<string>();
            int comment=text.IndexOf(';'); if(comment>=0) text=text.Substring(0,comment).Trim();
            return text.Split((char[])null,StringSplitOptions.RemoveEmptyEntries);
        }
        public static double LiteralSi(string literal,ElementKind kind)
        {
            if(string.IsNullOrEmpty(literal)||literal.Length>80) throw new ArgumentException("Bounded native numeric literal required.");
            int i=0;
            if(literal[i]=='+'||literal[i]=='-') i++;
            bool digits=false;
            while(i<literal.Length&&char.IsAsciiDigit(literal[i])) { digits=true; i++; }
            if(i<literal.Length&&literal[i]=='.')
            {
                i++;
                while(i<literal.Length&&char.IsAsciiDigit(literal[i])) { digits=true; i++; }
            }
            if(!digits) throw new ArgumentException("Native value must begin with a literal decimal number.");
            if(i<literal.Length&&(literal[i]=='e'||literal[i]=='E'))
            {
                i++; if(i<literal.Length&&(literal[i]=='+'||literal[i]=='-')) i++;
                int exponent=i;
                while(i<literal.Length&&char.IsAsciiDigit(literal[i])) i++;
                if(exponent==i) throw new ArgumentException("Native scientific exponent has no digits.");
            }
            if(!double.TryParse(literal.Substring(0,i),NumberStyles.Float,CultureInfo.InvariantCulture,out double number)||!double.IsFinite(number)||number<=0)
                throw new ArgumentException("Native R/C/L value must be a finite positive literal.");
            string suffix=literal.Substring(i).ToLowerInvariant();
            string unit=kind==ElementKind.Resistor?"ohm":kind==ElementKind.Capacitor?"f":kind==ElementKind.Inductor?"h":throw new ArgumentException("R/C/L literal kind required.");
            double multiplier=1; int consumed=0;
            if(suffix.StartsWith("meg",StringComparison.Ordinal)) { multiplier=1e6; consumed=3; }
            else if(suffix.Length>0)
            {
                multiplier=suffix[0] switch { 't'=>1e12,'g'=>1e9,'k'=>1e3,'m'=>1e-3,'u'=>1e-6,'n'=>1e-9,'p'=>1e-12,'f'=>1e-15,_=>1 };
                if("tgkmunpf".IndexOf(suffix[0])>=0) consumed=1;
            }
            // SPICE's case-insensitive M means milli, never mega. F is the
            // femto multiplier unless it follows a multiplier as a unit label.
            string tail=suffix.Substring(consumed);
            if(tail.Length>0&&tail!=unit) throw new ArgumentException("Unknown/trailing native numeric suffix; arbitrary SPICE ignored text is not accepted.");
            double value=number*multiplier;
            if(!double.IsFinite(value)||value<1e-24||value>1e18) throw new ArgumentException("Native literal exceeds finite supported SI value interval.");
            return value;
        }
    }
}
