using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;

namespace Enf.OcsFFT.Core.Lab.Analysis
{
    public sealed class WeightedDacCodeWindow
    {
        public int Word { get; }
        public double Start { get; }
        public double End { get; }
        public double LastOutput { get; }
        public double LastReference { get; }
        public double MaximumIdealizedError { get; }
        public double? FirstInside { get; }
        public double? SuffixInside { get; }
        internal WeightedDacCodeWindow(PhysicalAssemblyRun run,string component,int first,int last,double tolerance)
        {
            var part=run.Document.Components.Single(p=>p.Id==component);
            Word=WeightedDacHybrid.Word(run.Samples[first].NextMemory,component);
            Start=run.Samples[first].Seconds;
            End=run.Samples[last].Seconds;
            double V(int index,string pin) => run.Samples[index].NodeVolts[part.Node(pin)]-run.Samples[index].NodeVolts[part.Node("VSS")];
            LastOutput=V(last,"OUT");
            LastReference=V(last,"VREF");
            double maximum=0;
            int lastOutside=first;
            double? firstInside=null;
            for(int index=first+1;index<=last;index++)
            {
                double target=(Word&15)*V(index,"VREF")/15;
                double error=Math.Abs(V(index,"OUT")-target);
                maximum=Math.Max(maximum,error);
                if(error>tolerance) lastOutside=index;
                else if(!firstInside.HasValue) firstInside=run.Samples[index].Seconds;
            }
            MaximumIdealizedError=maximum;
            FirstInside=firstInside;
            SuffixInside=lastOutside<last?run.Samples[lastOutside+1].Seconds:(double?)null;
        }
    }
    public sealed class WeightedDacCodeWindows
    {
        public IReadOnlyList<WeightedDacCodeWindow> Windows { get; }
        public double Tolerance { get; }
        public WeightedDacCodeWindows(PhysicalAssemblyRun run,string component,double tolerance)
        {
            if(run==null||run.Samples.Count<2||!double.IsFinite(tolerance)||tolerance<=0) throw new ArgumentException("Actual trajectory and positive explicit voltage comparison tolerance required.");
            if(run.Document.Components.Single(p=>p.Id==component).Analog?.WeightedDac==null) throw new ArgumentException("Independent weighted DAC required.");
            for(int index=1;index<run.Samples.Count;index++)
                if(!double.IsFinite(run.Samples[index].Seconds)||run.Samples[index].Seconds<=run.Samples[index-1].Seconds)
                    throw new ArgumentException("Strictly increasing finite actual receipt times required for code exposure.");
            Tolerance=tolerance;
            var starts=new List<int> {0};
            for(int index=1;index<run.Samples.Count;index++)
                if(WeightedDacHybrid.Word(run.Samples[index].NextMemory,component)!=WeightedDacHybrid.Word(run.Samples[index-1].NextMemory,component)) starts.Add(index);
            var windows=new List<WeightedDacCodeWindow>();
            for(int i=0;i<starts.Count;i++)
            {
                int first=starts[i],last=i+1<starts.Count?starts[i+1]:run.Samples.Count-1;
                int word=WeightedDacHybrid.Word(run.Samples[first].NextMemory,component);
                if(last>first&&word>=0&&(word&16)!=0) windows.Add(new WeightedDacCodeWindow(run,component,first,last,tolerance));
            }
            Windows=windows.AsReadOnly();
        }
        public string Describe()
        {
            string N(double v) => v.ToString("G17",CultureInfo.InvariantCulture);
            string Maybe(double? v) => v.HasValue?N(v.Value):"NotObserved";
            var text=new StringBuilder("Actual enabled word windows against IDEALIZED code/15*actual-VREF\n");
            foreach(var w in Windows) text.AppendLine("Code "+(w.Word&15)+" | ["+N(w.Start)+", "+N(w.End)+"] s | final OUT/VREF "+N(w.LastOutput)+" / "+N(w.LastReference)+" V | max idealized error "+N(w.MaximumIdealizedError)+" V | first/suffix inside "+Maybe(w.FirstInside)+" / "+Maybe(w.SuffixInside)+" s");
            text.AppendLine("The comparison normalization is endpoint-inclusive code/15, not code/16. It intentionally ignores load, off leakage, finite gate-divider error and transitional gate conductance, so non-entry is not automatic solver failure. Actual VREF, not nominal source EMF, is used. Window origin commits a command for the NEXT interval; only subsequent receipts count, including the endpoint completing the old command at the next change. Observed inside suffix is right-censored and not guaranteed permanent settling. No missing codes, INL/DNL, monotonicity or manufacturer acquisition time is certified from these windows.");
            return text.ToString();
        }
        public string Coverage()
        {
            string N(double value) => value.ToString("G17",CultureInfo.InvariantCulture);
            var text=new StringBuilder("Observed enabled code-window coverage, not converter qualification\n");
            text.AppendLine("Explicit idealized voltage comparison tolerance "+N(Tolerance)+" V");
            text.AppendLine("Only actual retained enabled word windows are enumerated; disabled leakage remains outside this coverage count.");
            int seen=0;
            double duration=0;
            for(int code=0;code<16;code++)
            {
                var rows=Windows.Where(w=>(w.Word&15)==code).ToArray();
                if(rows.Length==0)
                {
                    text.AppendLine("Code "+code+": NotObserved");
                    continue;
                }
                seen++;
                double exposure=rows.Sum(w=>w.End-w.Start);
                duration+=exposure;
                int entered=rows.Count(w=>w.FirstInside.HasValue);
                int suffix=rows.Count(w=>w.SuffixInside.HasValue);
                double worst=rows.Max(w=>w.MaximumIdealizedError);
                text.AppendLine("Code "+code+": windows "+rows.Length+", exposure "+N(exposure)+" s, entered "+entered+", observed inside suffix "+suffix+", maximum idealized error "+N(worst)+" V");
            }
            text.AppendLine("Observed distinct enabled codes "+seen+" of 16; total enabled-window exposure "+N(duration)+" s");
            text.AppendLine("No unobserved code is inferred from neighboring codes. Repeated windows retain their own finite gate history and may differ. Exposure excludes unpowered or disabled words but does not exclude the finite charging portion of enabled intervals. A covered code is not a settled code, and an observed suffix is not guaranteed persistence beyond the retained run. Threshold is an explicitly chosen comparison tolerance, not a converter accuracy specification.");
            return text.ToString();
        }
        public string Csv()
        {
            string N(double v) => v.ToString("G17",CultureInfo.InvariantCulture);
            string Maybe(double? v) => v.HasValue?N(v.Value):"";
            var text=new StringBuilder("used_word,code,start_s,end_s,last_OUT_V,last_VREF_V,max_idealized_error_V,first_inside_s,observed_suffix_s\n");
            foreach(var w in Windows) text.AppendLine(string.Join(",",w.Word,w.Word&15,N(w.Start),N(w.End),N(w.LastOutput),N(w.LastReference),N(w.MaximumIdealizedError),Maybe(w.FirstInside),Maybe(w.SuffixInside)));
            return text.ToString();
        }
    }
}
