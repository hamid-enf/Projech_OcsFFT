using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using Enf.OcsFFT.Core.Lab.IntegratedCircuits;

namespace Enf.OcsFFT.Core.Lab.Analysis
{
    public sealed class WeightedDacDecisionRow
    {
        public int Index { get; }
        public double Seconds { get; }
        public int Before { get; }
        public int After { get; }
        public int Expected { get; }
        public int GrayPins { get; }
        public double Supply { get; }
        public bool Matches => After==Expected;
        internal WeightedDacDecisionRow(int index,double seconds,int before,int after,int expected,int gray,double supply)
        {
            Index=index;
            Seconds=seconds;
            Before=before;
            After=after;
            Expected=expected;
            GrayPins=gray;
            Supply=supply;
        }
    }
    public sealed class WeightedDacDecisionReview
    {
        public IReadOnlyList<WeightedDacDecisionRow> Rows { get; }
        public int Mismatches => Rows.Count(p=>!p.Matches);
        public int Changes => Rows.Count(p=>p.Before!=p.After);
        public WeightedDacDecisionReview(PhysicalAssemblyRun run,string component)
        {
            if(run==null||run.Samples.Count<2) throw new ArgumentException("Actual accepted DAC trajectory required.");
            var part=run.Document.Components.Single(p=>p.Id==component);
            var m=part.Analog?.WeightedDac??throw new ArgumentException("Actual independent DAC required.");
            var rows=new List<WeightedDacDecisionRow>();
            for(int index=1;index<run.Samples.Count;index++)
            {
                var point=run.Samples[index];
                var previous=run.Samples[index-1].NextMemory;
                double supply=point.NodeVolts[part.Node("VDD")]-point.NodeVolts[part.Node("VSS")];
                bool powered=previous.Get(WeightedDacHybrid.Key(component,"powered"))!=0?supply>m.V("powerOff"):supply>=m.V("powerOn");
                var bits=new Dictionary<string,bool>();
                int gray=0;
                foreach(string pin in new[] {"EN","D0","D1","D2","D3"})
                {
                    double voltage=point.NodeVolts[part.Node(pin)]-point.NodeVolts[part.Node("VSS")];
                    bool bit;
                    if(supply<=0||voltage<=m.V("logicLow")*supply) bit=false;
                    else if(voltage>=m.V("logicHigh")*supply) bit=true;
                    else {bit=previous.Get(WeightedDacHybrid.Key(component,pin))!=0;gray++;}
                    bits.Add(pin,bit);
                }
                int expected=powered?0:-1;
                if(powered)
                {
                    if(bits["EN"]) expected|=16;
                    for(int bit=0;bit<4;bit++) if(bits["D"+bit]) expected|=1<<bit;
                }
                rows.Add(new WeightedDacDecisionRow(index,point.Seconds,WeightedDacHybrid.Word(previous,component),WeightedDacHybrid.Word(point.NextMemory,component),expected,gray,supply));
            }
            Rows=rows.AsReadOnly();
        }
        public string Describe()
        {
            string N(double v) => v.ToString("G17",CultureInfo.InvariantCulture);
            var text=new StringBuilder("Independently reconstructed actual sampled DAC command decisions\n");
            text.AppendLine("Accepted endpoints "+Rows.Count+"; changes "+Changes+"; independently expected selection mismatches "+Mismatches);
            foreach(var row in Rows.Where(p=>p.Before!=p.After||!p.Matches||p.GrayPins>0)) text.AppendLine("#"+row.Index+" at "+N(row.Seconds)+" s | "+row.Before+" -> "+row.After+" | independently expected "+row.Expected+" | gray pins "+row.GrayPins+" | supply "+N(row.Supply)+" V");
            text.AppendLine("Expected interval-next word is reconstructed directly from actual endpoint voltages, supply hysteresis and previous gray-band bits, without calling Commit. It does not verify between-endpoint timing, setup/hold integrity or microscopic logic energy. Bit 4 requests enable but actual enable gate decays finitely; logical disable does not instantly remove real resistor conductance or gate displacement.");
            return text.ToString();
        }
        public string Csv()
        {
            string N(double v) => v.ToString("G17",CultureInfo.InvariantCulture);
            var text=new StringBuilder("endpoint,seconds,before,after,expected,gray_pins,supply_V,matches\n");
            foreach(var row in Rows) text.AppendLine(string.Join(",",row.Index,N(row.Seconds),row.Before,row.After,row.Expected,row.GrayPins,N(row.Supply),row.Matches?"1":"0"));
            return text.ToString();
        }
    }
}
