using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using Enf.OcsFFT.Core.Lab.IntegratedCircuits;

namespace Enf.OcsFFT.Core.Lab.Analysis
{
    public sealed class MuxSettlingRow
    {
        public int ChangeEndpoint { get; }
        public int LastEndpoint { get; }
        public int Selection { get; }
        public double CommandSeconds { get; }
        public double WindowEnd { get; }
        public double? FirstInsideSeconds { get; }
        public double? SuffixInsideSeconds { get; }
        public double MaximumError { get; }
        public double LastError { get; }
        public double? SuffixDelay => SuffixInsideSeconds.HasValue?SuffixInsideSeconds.Value-CommandSeconds:(double?)null;
        internal MuxSettlingRow(PhysicalAssemblyRun run,string component,int start,int end,double tolerance)
        {
            var part=run.Document.Components.Single(p=>p.Id==component);
            ChangeEndpoint=start;
            LastEndpoint=end;
            Selection=MuxHybrid.Selection(run.Samples[start].NextMemory,component);
            CommandSeconds=run.Samples[start].Seconds;
            WindowEnd=run.Samples[end].Seconds;
            double maximum=0,last=0;
            int lastOutside=start;
            double? firstInside=null;
            for(int index=start+1;index<=end;index++)
            {
                var point=run.Samples[index];
                double error=Math.Abs(point.NodeVolts[part.Node("COM")]-point.NodeVolts[part.Node("X"+Selection)]);
                maximum=Math.Max(maximum,error);
                last=error;
                if(error<=tolerance)
                {
                    if(!firstInside.HasValue) firstInside=point.Seconds;
                }
                else lastOutside=index;
            }
            FirstInsideSeconds=firstInside;
            SuffixInsideSeconds=lastOutside<end?run.Samples[lastOutside+1].Seconds:(double?)null;
            MaximumError=maximum;
            LastError=last;
        }
    }
    public sealed class MuxSettlingReview
    {
        public double ToleranceVolts { get; }
        public IReadOnlyList<MuxSettlingRow> Windows { get; }
        public MuxSettlingReview(PhysicalAssemblyRun run,string component,double toleranceVolts)
        {
            if(run==null||run.Samples.Count<2||!double.IsFinite(toleranceVolts)||toleranceVolts<=0) throw new ArgumentException("Actual retained trajectory and explicit positive tracking-error threshold required.");
            if(run.Document.Components.Single(p=>p.Id==component).Analog?.Multiplexer==null) throw new ArgumentException("Independent mux required.");
            ToleranceVolts=toleranceVolts;
            var changes=new List<int>();
            int prior=-2;
            for(int index=0;index<run.Samples.Count;index++)
            {
                int selection=MuxHybrid.Selection(run.Samples[index].NextMemory,component);
                if(selection!=prior) changes.Add(index);
                prior=selection;
            }
            var rows=new List<MuxSettlingRow>();
            for(int window=0;window<changes.Count;window++)
            {
                int start=changes[window],end=window+1<changes.Count?changes[window+1]:run.Samples.Count-1;
                if(end<=start||MuxHybrid.Selection(run.Samples[start].NextMemory,component)<0) continue;
                rows.Add(new MuxSettlingRow(run,component,start,end,toleranceVolts));
            }
            Windows=rows.AsReadOnly();
        }
        public string Describe()
        {
            string N(double v) => v.ToString("G17",CultureInfo.InvariantCulture);
            string Maybe(double? value) => value.HasValue?N(value.Value):"NotObserved";
            var text=new StringBuilder("Actual COM-to-selected-actual-X tracking windows\n");
            text.AppendLine("Explicit absolute tracking tolerance "+N(ToleranceVolts)+" V");
            foreach(var row in Windows) text.AppendLine("Command X"+row.Selection+" at "+N(row.CommandSeconds)+" s; retained end "+N(row.WindowEnd)+" s; first inside "+Maybe(row.FirstInsideSeconds)+" s; observed all-inside suffix "+Maybe(row.SuffixInsideSeconds)+" s; suffix delay "+Maybe(row.SuffixDelay)+" s; max/last error "+N(row.MaximumError)+" / "+N(row.LastError)+" V");
            text.AppendLine("Errors compare actual loaded COM to actual simultaneously loaded X, not nominal EMF or a forced selected output. Load-divider error can prevent threshold entry forever. Each command takes effect AFTER its endpoint; only subsequent endpoints are considered. The ending command-change endpoint still completes the old-command interval. An observed suffix is right-censored by next change/run end, not proof of permanent settling or a datasheet timing result. No interpolation, waveform forcing or extra solve occurs.");
            return text.ToString();
        }
        public string Csv()
        {
            string N(double v) => v.ToString("G17",CultureInfo.InvariantCulture);
            string Maybe(double? value) => value.HasValue?N(value.Value):"";
            var text=new StringBuilder("change_endpoint,last_endpoint,selection,command_s,end_s,first_inside_s,suffix_inside_s,suffix_delay_s,max_error_V,last_error_V\n");
            foreach(var row in Windows) text.AppendLine(string.Join(",",row.ChangeEndpoint,row.LastEndpoint,row.Selection,N(row.CommandSeconds),N(row.WindowEnd),Maybe(row.FirstInsideSeconds),Maybe(row.SuffixInsideSeconds),Maybe(row.SuffixDelay),N(row.MaximumError),N(row.LastError)));
            return text.ToString();
        }
    }
}
