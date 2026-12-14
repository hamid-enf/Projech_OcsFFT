using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using Enf.OcsFFT.Core.Lab.Domain;

namespace Enf.OcsFFT.Core.Lab.Analysis
{
    public sealed class ProjectPhysicalTraceDifference
    {
        public string Identity { get; }
        public string Unit { get; }
        public double MaximumAbsolute { get; }
        public double WorstSeconds { get; }
        public double RmsDifference { get; }
        public double SignedIntegralDifference { get; }
        public double ReferenceRms { get; }
        public int ComparedSegments { get; }
        public PhysicalTraceRepresentation Representation { get; }
        public ProjectPhysicalTraceDifference(string identity,ProjectPhysicalTrace coarse,ProjectPhysicalTrace fine)
        {
            if(coarse==null||fine==null||coarse.Unit!=fine.Unit||coarse.Representation!=fine.Representation) throw new ArgumentException("Matching dimensional represented traces required for comparison.");
            double start=coarse.Samples[0].time,end=coarse.Samples.Last().time;
            if(start!=fine.Samples[0].time||end!=fine.Samples.Last().time) throw new ArgumentException("Refinement comparison requires exactly the same retained history endpoints.");
            Identity=identity;
            Unit=coarse.Unit;
            Representation=coarse.Representation;
            var times=coarse.Samples.Select(p=>p.time).Concat(fine.Samples.Select(p=>p.time)).Distinct().OrderBy(t=>t).ToArray();
            int a=1,b=1;
            double maximum=0,worst=start,square=0,integral=0,referenceSquare=0;
            for(int i=1;i<times.Length;i++)
            {
                double left=times[i-1],right=times[i];
                double middle=left+(right-left)*.5;
                while(a<coarse.Samples.Count-1&&coarse.Samples[a].time<middle) a++;
                while(b<fine.Samples.Count-1&&fine.Samples[b].time<middle) b++;
                double ca=Value(coarse,a,left),cb=Value(coarse,a,right);
                double fa=Value(fine,b,left),fb=Value(fine,b,right);
                double da=ca-fa,db=cb-fb,width=right-left;
                if(Math.Abs(da)>maximum) { maximum=Math.Abs(da); worst=left; }
                if(Math.Abs(db)>maximum) { maximum=Math.Abs(db); worst=right; }
                square+=width*(da*da+da*db+db*db)/3;
                integral+=width*(da+db)*.5;
                referenceSquare+=width*(fa*fa+fa*fb+fb*fb)/3;
            }
            MaximumAbsolute=maximum;
            WorstSeconds=worst;
            RmsDifference=Math.Sqrt(Math.Max(0,square/(end-start)));
            SignedIntegralDifference=integral;
            ReferenceRms=Math.Sqrt(Math.Max(0,referenceSquare/(end-start)));
            ComparedSegments=times.Length-1;
        }
        private static double Value(ProjectPhysicalTrace trace,int interval,double time)
        {
            var right=trace.Samples[interval];
            if(trace.Representation==PhysicalTraceRepresentation.AcceptedIntervalHold) return right.value;
            var left=trace.Samples[interval-1];
            return left.value+(right.value-left.value)*(time-left.time)/(right.time-left.time);
        }
    }
    public sealed class ProjectPhysicalComparison
    {
        public string Fingerprint { get; }
        public double CoarseStep { get; }
        public double FineStep { get; }
        public IReadOnlyList<ProjectPhysicalTraceDifference> Differences { get; }
        public ProjectPhysicalComparison(ProjectPhysicalRun coarse,ProjectPhysicalRun fine)
        {
            if(coarse==null||fine==null||coarse.DocumentFingerprint!=fine.DocumentFingerprint) throw new ArgumentException("Only runs of the exact same immutable main project may be called a refinement comparison.");
            if(!coarse.IsComplete||!fine.IsComplete) throw new ArgumentException("A complete-record refinement comparison cannot use incomplete physical prefixes.");
            if(fine.Run.MaximumStep>=coarse.Run.MaximumStep) throw new ArgumentException("Refinement history must have a strictly smaller configured maximum step.");
            Fingerprint=coarse.DocumentFingerprint;
            CoarseStep=coarse.Run.MaximumStep;
            FineStep=fine.Run.MaximumStep;
            var rows=new List<ProjectPhysicalTraceDifference>();
            var datum=coarse.Compilation.NodeOwners["0"];
            foreach(var net in coarse.Compilation.NodeOwners.Values.OrderBy(n=>n.Value,StringComparer.Ordinal))
                rows.Add(new ProjectPhysicalTraceDifference("main-net."+net.Value,ProjectPhysicalTrace.Voltage(coarse,net,datum),ProjectPhysicalTrace.Voltage(fine,net,datum)));
            foreach(var pin in coarse.Compilation.TerminalOwners.Values.OrderBy(p=>p.ToString(),StringComparer.Ordinal))
                rows.Add(new ProjectPhysicalTraceDifference("main-pin."+pin,ProjectPhysicalTrace.Current(coarse,pin),ProjectPhysicalTrace.Current(fine,pin)));
            foreach(var component in coarse.Compilation.ComponentOwners.Values.OrderBy(c=>c.Value,StringComparer.Ordinal))
            {
                foreach(string key in ProjectPhysicalProbe.AvailableInternalKeys(coarse,component,false))
                {
                    var probe=ProjectPhysicalProbe.State(component.Value+"."+key,component,key);
                    rows.Add(new ProjectPhysicalTraceDifference("state."+component.Value+"."+key,probe.Extract(coarse),probe.Extract(fine)));
                }
            }
            Differences=Array.AsReadOnly(rows.ToArray());
        }
        public string Describe()
        {
            var text=new StringBuilder("Same-main-project represented refinement comparison\n");
            text.Append("Fingerprint: ").AppendLine(Fingerprint);
            text.Append("Configured maximum step: ").Append(N(CoarseStep)).Append(" → ").Append(N(FineStep)).AppendLine(" s");
            text.AppendLine("Differences are integrated over the union of both accepted clocks. Endpoint-linear states/voltages and accepted-interval-hold currents remain distinct representations; nearest-sample matching is not used.");
            foreach(var row in Differences)
                text.Append(row.Identity).Append(" : max difference ").Append(N(row.MaximumAbsolute)).Append(' ').Append(row.Unit).Append(" at ").Append(N(row.WorstSeconds)).Append(" s; RMS difference ").Append(N(row.RmsDifference)).Append(' ').Append(row.Unit).AppendLine();
            text.AppendLine("This is a represented two-run discrepancy, not a proven convergence order, continuous-time error bound, manufacturer validation or certification of unobserved switching peaks.");
            return text.ToString();
        }
        public string Csv()
        {
            var text=new StringBuilder("actual_main_identity,unit,representation,max_absolute_difference,worst_s,rms_difference,signed_integral_difference,fine_reference_rms,union_segments\n");
            foreach(var row in Differences)
                text.Append(Q(row.Identity)).Append(',').Append(Q(row.Unit)).Append(',').Append(row.Representation).Append(',').Append(N(row.MaximumAbsolute)).Append(',').Append(N(row.WorstSeconds)).Append(',')
                    .Append(N(row.RmsDifference)).Append(',').Append(N(row.SignedIntegralDifference)).Append(',').Append(N(row.ReferenceRms)).Append(',').Append(row.ComparedSegments).AppendLine();
            return text.ToString();
        }
        private static string Q(string value) => "\""+value.Replace("\"","\"\"")+"\"";
        private static string N(double value) => value.ToString("G17",CultureInfo.InvariantCulture);
    }
}
