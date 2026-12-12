using System;
using System.Collections.Generic;
using System.Globalization;
using System.Numerics;
namespace Enf.OcsFFT.Core.Lab.Solver
{
    public sealed class TouchstoneTwoPortPoint
    {
        public double FrequencyHz { get; internal set; }
        public Complex S11 { get; internal set; }
        public Complex S21 { get; internal set; }
        public Complex S12 { get; internal set; }
        public Complex S22 { get; internal set; }
    }
    public sealed class TouchstoneTwoPortData
    {
        public double Reference1Ohms { get; internal set; }
        public double Reference2Ohms { get; internal set; }
        public IReadOnlyList<TouchstoneTwoPortPoint> Points { get; internal set; }
    }
    public static class TouchstoneTwoPortReader
    {
        private static double Number(string token)
        {
            double value;
            if(!double.TryParse(token,NumberStyles.Float,CultureInfo.InvariantCulture,out value)||!double.IsFinite(value))
                throw new ArgumentException("Touchstone subset requires finite invariant numeric tokens.");
            return value;
        }
        public static TouchstoneTwoPortData Read(string content)
        {
            if(content==null||content.Length>2*1024*1024)
                throw new ArgumentException("Touchstone inspection requires a nonnull file <= 2 MiB.");
            bool version=false,option=false,ports=false,order=false,reference=false,matrix=false,data=false,end=false;
            int expected=-1;
            double r1=0,r2=0,previous=0;
            var rows=new List<TouchstoneTwoPortPoint>();
            foreach(string raw in content.Split('\n'))
            {
                string line=raw;
                int comment=line.IndexOf('!');
                if(comment>=0)
                    line=line.Substring(0,comment);
                line=line.Trim().TrimStart('\uFEFF');
                if(line.Length==0)
                    continue;
                if(end)
                    throw new ArgumentException("Unexpected content after Touchstone [End].");
                if(line.StartsWith("#",StringComparison.Ordinal))
                {
                    if(option||data)
                        throw new ArgumentException("Duplicate or late Touchstone option line.");
                    var tokens=line.Substring(1).Split((char[])null,StringSplitOptions.RemoveEmptyEntries);
                    if(tokens.Length!=5||!tokens[0].Equals("Hz",StringComparison.OrdinalIgnoreCase)||!tokens[1].Equals("S",StringComparison.OrdinalIgnoreCase)||
                        !tokens[2].Equals("RI",StringComparison.OrdinalIgnoreCase)||!tokens[3].Equals("R",StringComparison.OrdinalIgnoreCase)||Number(tokens[4])<=0)
                        throw new ArgumentException("Inspection supports only '# Hz S RI R positiveResistance'.");
                    option=true;
                    continue;
                }
                if(line.StartsWith("[",StringComparison.Ordinal))
                {
                    int close=line.IndexOf(']');
                    if(close<0)
                        throw new ArgumentException("Malformed Touchstone keyword.");
                    string key=line.Substring(1,close-1).ToLowerInvariant();
                    string value=line.Substring(close+1).Trim();
                    switch(key)
                    {
                        case "version":
                            if(version||data||value!="2.0") throw new ArgumentException("Requires one Touchstone [Version] 2.0.");
                            version=true; break;
                        case "number of ports":
                            if(ports||data||value!="2") throw new ArgumentException("Requires exactly two ports.");
                            ports=true; break;
                        case "two-port data order":
                            if(order||data||value!="21_12") throw new ArgumentException("Only explicit 21_12 data order supported.");
                            order=true; break;
                        case "number of frequencies":
                            if(expected!=-1||data||!int.TryParse(value,NumberStyles.Integer,CultureInfo.InvariantCulture,out expected)||expected<2||expected>513)
                                throw new ArgumentException("Requires 2..513 declared frequencies.");
                            break;
                        case "reference":
                            if(reference||data) throw new ArgumentException("Duplicate/late references.");
                            var refs=value.Split((char[])null,StringSplitOptions.RemoveEmptyEntries);
                            if(refs.Length!=2) throw new ArgumentException("Requires two explicit same-line references.");
                            r1=Number(refs[0]); r2=Number(refs[1]);
                            if(r1<=0||r2<=0) throw new ArgumentException("References must be positive.");
                            reference=true; break;
                        case "matrix format":
                            if(matrix||data||!value.Equals("Full",StringComparison.OrdinalIgnoreCase)) throw new ArgumentException("Only Full matrix supported.");
                            matrix=true; break;
                        case "network data":
                            if(data||value.Length!=0||!version||!option||!ports||!order||!reference||!matrix||expected<2)
                                throw new ArgumentException("Incomplete/unsupported Touchstone header.");
                            data=true; break;
                        case "end":
                            if(!data||value.Length!=0||rows.Count!=expected) throw new ArgumentException("Touchstone data count or end marker inconsistent.");
                            end=true; break;
                        default:
                            throw new ArgumentException("Unsupported Touchstone keyword: "+key+". Inspection is deliberately a strict RI two-port subset.");
                    }
                    continue;
                }
                if(!data||rows.Count>=expected)
                    throw new ArgumentException("Unexpected Touchstone network record.");
                var fields=line.Split((char[])null,StringSplitOptions.RemoveEmptyEntries);
                if(fields.Length!=9)
                    throw new ArgumentException("Requires one frequency and four complex RI pairs per line (no wrapped records).");
                double f=Number(fields[0]);
                if(f<=previous)
                    throw new ArgumentException("Touchstone frequencies must be strictly increasing positive Hz.");
                rows.Add(new TouchstoneTwoPortPoint
                {
                    FrequencyHz=f,S11=new Complex(Number(fields[1]),Number(fields[2])),S21=new Complex(Number(fields[3]),Number(fields[4])),
                    S12=new Complex(Number(fields[5]),Number(fields[6])),S22=new Complex(Number(fields[7]),Number(fields[8]))
                });
                previous=f;
            }
            if(!end)
                throw new ArgumentException("Touchstone [End] missing.");
            return new TouchstoneTwoPortData {Reference1Ohms=r1,Reference2Ohms=r2,Points=rows.AsReadOnly()};
        }
    }
}
