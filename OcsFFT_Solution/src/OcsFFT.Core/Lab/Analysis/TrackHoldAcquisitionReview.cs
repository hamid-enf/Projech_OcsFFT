using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;

namespace Enf.OcsFFT.Core.Lab.Analysis
{
    public sealed class TrackHoldWindow
    {
        public int Command { get; }
        public double Start { get; }
        public double End { get; }
        public int Receipts { get; }
        public double FirstHold { get; }
        public double LastHold { get; }
        public double NetHoldChange => LastHold-FirstHold;
        public double MaximumTrackError { get; }
        public double MaximumOutputError { get; }
        public double? FirstInside { get; }
        public double? ObservedSuffixInside { get; }
        internal TrackHoldWindow(PhysicalAssemblyRun run,string component,int first,int last,double tolerance)
        {
            var part=run.Document.Components.Single(p=>p.Id==component);
            Command=TrackHoldHybrid.Command(run.Samples[first].NextMemory,component);
            Start=run.Samples[first].Seconds;
            End=run.Samples[last].Seconds;
            Receipts=last-first;
            double V(int index,string pin) => run.Samples[index].NodeVolts[part.Node(pin)]-run.Samples[index].NodeVolts[part.Node("VSS")];
            FirstHold=V(first,"H");
            LastHold=V(last,"H");
            int lastOutside=first;
            double maxTrack=0,maxOutput=0;
            double? firstInside=null;
            for(int index=first+1;index<=last;index++)
            {
                double error=Math.Abs(V(index,"H")-V(index,"IN"));
                maxTrack=Math.Max(maxTrack,error);
                maxOutput=Math.Max(maxOutput,Math.Abs(V(index,"OUT")-V(index,"H")));
                if(error>tolerance) lastOutside=index;
                else if(!firstInside.HasValue) firstInside=run.Samples[index].Seconds;
            }
            MaximumTrackError=maxTrack;
            MaximumOutputError=maxOutput;
            FirstInside=firstInside;
            ObservedSuffixInside=lastOutside<last?run.Samples[lastOutside+1].Seconds:(double?)null;
        }
    }
    public sealed class TrackHoldAcquisitionReview
    {
        public IReadOnlyList<TrackHoldWindow> Windows { get; }
        public double Tolerance { get; }
        public TrackHoldAcquisitionReview(PhysicalAssemblyRun run,string component,double tolerance)
        {
            if(run==null||run.Samples.Count<2||!double.IsFinite(tolerance)||tolerance<=0) throw new ArgumentException("Actual trajectory and explicit positive H-IN tolerance required.");
            if(run.Document.Components.Single(p=>p.Id==component).Analog?.TrackHold==null) throw new ArgumentException("Independent track/hold required.");
            Tolerance=tolerance;
            var starts=new List<int> {0};
            for(int index=1;index<run.Samples.Count;index++)
                if(TrackHoldHybrid.Command(run.Samples[index].NextMemory,component)!=TrackHoldHybrid.Command(run.Samples[index-1].NextMemory,component)) starts.Add(index);
            var windows=new List<TrackHoldWindow>();
            for(int window=0;window<starts.Count;window++)
            {
                int first=starts[window],last=window+1<starts.Count?starts[window+1]:run.Samples.Count-1;
                if(last>first) windows.Add(new TrackHoldWindow(run,component,first,last,tolerance));
            }
            Windows=windows.AsReadOnly();
        }
        public string Describe()
        {
            string N(double v) => v.ToString("G17",CultureInfo.InvariantCulture);
            string Maybe(double? v) => v.HasValue?N(v.Value):"NotObserved";
            var text=new StringBuilder("Actual commanded acquisition/hold windows, tolerance "+N(Tolerance)+" V\n");
            foreach(var w in Windows) text.AppendLine("Used command "+w.Command+" | ["+N(w.Start)+", "+N(w.End)+"] s | H change "+N(w.NetHoldChange)+" V | max |H-IN| / |OUT-H| "+N(w.MaximumTrackError)+" / "+N(w.MaximumOutputError)+" V | first inside / observed inside suffix "+Maybe(w.FirstInside)+" / "+Maybe(w.ObservedSuffixInside)+" s");
            text.AppendLine("Each endpoint memory command applies AFTER its endpoint. The ending command-change endpoint still completes the old-command interval. Only subsequent accepted endpoints count toward threshold entry. During hold, changing IN can intentionally create large H-IN error: it is not an acquisition failure. Suffix entry is right-censored by the next command/end, not proof of permanent settling. H change includes physical leakage, dielectric exchange, input coupling, gate feedthrough and any external H current; it is not a manufacturer droop/hold-step number. No interpolation or forced sampled voltage occurs.");
            return text.ToString();
        }
        public string Csv()
        {
            string N(double v) => v.ToString("G17",CultureInfo.InvariantCulture);
            string Maybe(double? v) => v.HasValue?N(v.Value):"";
            var text=new StringBuilder("used_command,start_s,end_s,receipts,first_H_V,last_H_V,net_H_change_V,max_H_IN_V,max_OUT_H_V,first_inside_s,observed_suffix_inside_s\n");
            foreach(var w in Windows) text.AppendLine(string.Join(",",w.Command,N(w.Start),N(w.End),w.Receipts,N(w.FirstHold),N(w.LastHold),N(w.NetHoldChange),N(w.MaximumTrackError),N(w.MaximumOutputError),Maybe(w.FirstInside),Maybe(w.ObservedSuffixInside)));
            return text.ToString();
        }
    }
}
