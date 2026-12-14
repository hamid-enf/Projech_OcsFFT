using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using Enf.OcsFFT.Core.Lab.Domain;

namespace Enf.OcsFFT.Core.Lab.Analysis
{
    public sealed class ProjectPhysicalNodeBalance
    {
        public NetId Net { get; }
        public double MaximumAbsResidual { get; internal set; }
        public double WorstSeconds { get; internal set; }
        public double MaximumCurrentNorm { get; internal set; }
        public double MaximumScaledResidual { get; internal set; }
        internal ProjectPhysicalNodeBalance(NetId net) { Net=net; }
    }
    public sealed class ProjectPhysicalComponentWork
    {
        public ComponentInstanceId Component { get; }
        public double AbsorbedTerminalWork { get; internal set; }
        public double DeliveredTerminalWork { get; internal set; }
        public double MaximumAbsTerminalPower { get; internal set; }
        public double WorstPowerSeconds { get; internal set; }
        public double MaximumKclResidual { get; internal set; }
        public double NetTerminalWork => AbsorbedTerminalWork-DeliveredTerminalWork;
        internal ProjectPhysicalComponentWork(ComponentInstanceId component) { Component=component; }
    }
    public sealed class ProjectPhysicalBalanceInterval
    {
        public double Start { get; }
        public double End { get; }
        public double NetPower { get; }
        public double AbsolutePower { get; }
        public double MaxNodeResidual { get; }
        public double ScaledNodeResidual { get; }
        public double EndpointPowerCancellation { get; }
        public ProjectPhysicalBalanceInterval(double start,double end,double netPower,double absolutePower,double nodeResidual,double scaled,double cancellation)
        {
            Start=start;
            End=end;
            NetPower=netPower;
            AbsolutePower=absolutePower;
            MaxNodeResidual=nodeResidual;
            ScaledNodeResidual=scaled;
            EndpointPowerCancellation=cancellation;
        }
    }
    public sealed class ProjectPhysicalConservation
    {
        public IReadOnlyList<ProjectPhysicalNodeBalance> Nodes { get; }
        public IReadOnlyList<ProjectPhysicalComponentWork> Components { get; }
        public IReadOnlyList<ProjectPhysicalBalanceInterval> Intervals { get; }
        public double MaximumPowerCancellation { get; }
        public double IntegratedNetTerminalWork { get; }
        public string Fingerprint { get; }
        public bool IsComplete { get; }
        private ProjectPhysicalConservation(ProjectPhysicalRun run,double absoluteTolerance,double relativeTolerance)
        {
            if(run==null||run.Samples.Count<2) throw new ArgumentException("Complete actual main-project interval history required.");
            if(!double.IsFinite(absoluteTolerance)||!double.IsFinite(relativeTolerance)||absoluteTolerance<=0||relativeTolerance<=0)
                throw new ArgumentException("Positive finite explicitly stated balance tolerances required.");
            Fingerprint=run.DocumentFingerprint;
            IsComplete=run.IsComplete;
            var nodes=run.Compilation.NodeOwners.Values.ToDictionary(n=>n,n=>new ProjectPhysicalNodeBalance(n));
            var work=run.Compilation.ComponentOwners.Values.ToDictionary(c=>c,c=>new ProjectPhysicalComponentWork(c));
            var terminals=run.Compilation.TerminalOwners;
            var ownerNodes=new Dictionary<PinId,NetId>();
            foreach(var component in run.Run.Document.Components)
                foreach(var pin in component.PinIds)
                    ownerNodes.Add(terminals[component.Id+":"+pin],run.Compilation.NodeOwners[component.Node(pin)]);
            var intervals=new List<ProjectPhysicalBalanceInterval>();
            double integrated=0,maximum=0;
            for(int index=1;index<run.Samples.Count;index++)
            {
                var sample=run.Samples[index];
                double start=run.Samples[index-1].Seconds;
                double duration=sample.Seconds-start;
                if(!sample.HasInterval||!double.IsFinite(duration)||duration<=0) throw new ArgumentException("Accepted balance history must have strictly increasing interval receipts.");
                var netCurrents=nodes.Keys.ToDictionary(n=>n,n=>0.0);
                var netNorms=nodes.Keys.ToDictionary(n=>n,n=>0.0);
                var powers=work.Keys.ToDictionary(c=>c,c=>0.0);
                var componentCurrents=work.Keys.ToDictionary(c=>c,c=>0.0);
                foreach(var pair in ownerNodes)
                {
                    if(!sample.TerminalCurrents.TryGetValue(pair.Key,out double current)||!double.IsFinite(current)) throw new ArgumentException("Balance refuses a missing/nonfinite actual pin-current receipt: "+pair.Key);
                    if(!sample.NodeVolts.TryGetValue(pair.Value,out double volts)||!double.IsFinite(volts)) throw new ArgumentException("Balance refuses a missing/nonfinite actual main-net voltage: "+pair.Value);
                    netCurrents[pair.Value]+=current;
                    netNorms[pair.Value]+=Math.Abs(current);
                    powers[pair.Key.Owner]+=volts*current;
                    componentCurrents[pair.Key.Owner]+=current;
                }
                double maxResidual=0,scaledResidual=0;
                foreach(var pair in nodes)
                {
                    double residual=Math.Abs(netCurrents[pair.Key]);
                    double norm=netNorms[pair.Key];
                    double scaled=residual/(absoluteTolerance+relativeTolerance*norm);
                    if(residual>pair.Value.MaximumAbsResidual)
                    {
                        pair.Value.MaximumAbsResidual=residual;
                        pair.Value.WorstSeconds=sample.Seconds;
                    }
                    pair.Value.MaximumCurrentNorm=Math.Max(pair.Value.MaximumCurrentNorm,norm);
                    pair.Value.MaximumScaledResidual=Math.Max(pair.Value.MaximumScaledResidual,scaled);
                    maxResidual=Math.Max(maxResidual,residual);
                    scaledResidual=Math.Max(scaledResidual,scaled);
                }
                double total=0,absolute=0;
                foreach(var pair in powers)
                {
                    double power=pair.Value;
                    var row=work[pair.Key];
                    if(power>=0) row.AbsorbedTerminalWork+=power*duration;
                    else row.DeliveredTerminalWork-=power*duration;
                    if(Math.Abs(power)>row.MaximumAbsTerminalPower)
                    {
                        row.MaximumAbsTerminalPower=Math.Abs(power);
                        row.WorstPowerSeconds=sample.Seconds;
                    }
                    row.MaximumKclResidual=Math.Max(row.MaximumKclResidual,Math.Abs(componentCurrents[pair.Key]));
                    total+=power;
                    absolute+=Math.Abs(power);
                }
                double byNodes=0;
                foreach(var pair in netCurrents) byNodes+=sample.NodeVolts[pair.Key]*pair.Value;
                double cancellation=Math.Abs(total-byNodes);
                maximum=Math.Max(maximum,cancellation);
                integrated+=total*duration;
                intervals.Add(new ProjectPhysicalBalanceInterval(start,sample.Seconds,total,absolute,maxResidual,scaledResidual,cancellation));
            }
            MaximumPowerCancellation=maximum;
            IntegratedNetTerminalWork=integrated;
            Nodes=Array.AsReadOnly(nodes.Values.OrderBy(n=>n.Net.Value,StringComparer.Ordinal).ToArray());
            Components=Array.AsReadOnly(work.Values.OrderBy(c=>c.Component.Value,StringComparer.Ordinal).ToArray());
            Intervals=Array.AsReadOnly(intervals.ToArray());
        }
        public static ProjectPhysicalConservation Analyze(ProjectPhysicalRun run,double absoluteTolerance=1e-9,double relativeTolerance=1e-7)
        {
            return new ProjectPhysicalConservation(run,absoluteTolerance,relativeTolerance);
        }
        public string Describe()
        {
            var text=new StringBuilder((IsComplete?"COMPLETE RECORD\n":"ACCEPTED PREFIX ONLY\n")+"Actual MAIN-terminal conservation review\n");
            text.Append("Snapshot SHA-256: ").AppendLine(Fingerprint);
            text.AppendLine("Every accepted pin contributes its into-device current to its actual main net. Positive terminal power means net absorbed electrical work rate; it is NOT automatically heat, stored energy or an efficiency certificate.");
            text.AppendLine("Endpoint voltage times accepted-interval current uses backward-endpoint work quadrature. This receipt checks represented terminal bookkeeping, not exact continuous-time energy or an LTE bound.");
            text.Append("Integrated signed network terminal work: ").Append(N(IntegratedNetTerminalWork)).AppendLine(" J");
            text.Append("Maximum |sum(component endpoint power) - sum(node V·KCL)|: ").Append(N(MaximumPowerCancellation)).AppendLine(" W");
            foreach(var node in Nodes)
                text.Append(node.Net).Append(" : max |KCL| ").Append(N(node.MaximumAbsResidual)).Append(" A at ").Append(N(node.WorstSeconds)).Append(" s; max scaled ").Append(N(node.MaximumScaledResidual)).AppendLine();
            foreach(var component in Components)
                text.Append(component.Component).Append(" : absorbed ").Append(N(component.AbsorbedTerminalWork)).Append(" J; delivered ").Append(N(component.DeliveredTerminalWork)).Append(" J; net ").Append(N(component.NetTerminalWork)).Append(" J; max |Σ terminal I| ").Append(N(component.MaximumKclResidual)).AppendLine(" A");
            text.AppendLine("A low residual confirms represented bookkeeping only. Family-specific state storage, thermal/optical/mechanical boundary work and numerical dissipation must still be examined in their own retained constitutive receipts.");
            return text.ToString();
        }
        public string IntervalsCsv()
        {
            var text=new StringBuilder("interval_start_s,interval_end_s,signed_terminal_power_W,absolute_terminal_power_W,max_main_net_KCL_A,max_scaled_KCL,power_reindex_cancellation_W\n");
            foreach(var item in Intervals)
                text.Append(N(item.Start)).Append(',').Append(N(item.End)).Append(',').Append(N(item.NetPower)).Append(',').Append(N(item.AbsolutePower)).Append(',').Append(N(item.MaxNodeResidual)).Append(',').Append(N(item.ScaledNodeResidual)).Append(',').Append(N(item.EndpointPowerCancellation)).AppendLine();
            return text.ToString();
        }
        public string ComponentsCsv()
        {
            var text=new StringBuilder("main_component,absorbed_terminal_work_J,delivered_terminal_work_J,net_terminal_work_J,max_abs_terminal_power_W,power_endpoint_s,max_terminal_KCL_A\n");
            foreach(var item in Components)
                text.Append(Q(item.Component.Value)).Append(',').Append(N(item.AbsorbedTerminalWork)).Append(',').Append(N(item.DeliveredTerminalWork)).Append(',').Append(N(item.NetTerminalWork)).Append(',').Append(N(item.MaximumAbsTerminalPower)).Append(',').Append(N(item.WorstPowerSeconds)).Append(',').Append(N(item.MaximumKclResidual)).AppendLine();
            return text.ToString();
        }
        private static string Q(string value) => "\""+value.Replace("\"","\"\"")+"\"";
        private static string N(double value) => value.ToString("G17",CultureInfo.InvariantCulture);
    }
    public sealed class ProjectPhysicalLimitExcursion
    {
        public double StartBracket { get; }
        public double EndBracket { get; }
        public double Minimum { get; }
        public double Maximum { get; }
        public int EndpointCount { get; }
        internal ProjectPhysicalLimitExcursion(double start,double end,double minimum,double maximum,int count)
        {
            StartBracket=start;
            EndBracket=end;
            Minimum=minimum;
            Maximum=maximum;
            EndpointCount=count;
        }
    }
    public static class ProjectPhysicalLimits
    {
        public static IReadOnlyList<ProjectPhysicalLimitExcursion> Node(ProjectPhysicalRun run,NetId positive,NetId negative,double low,double high)
        {
            if(run==null) throw new ArgumentNullException(nameof(run));
            return Scan(run.Samples.Select((s,i)=>(s.Seconds,run.Differential(i,positive,negative))).ToArray(),low,high);
        }
        public static IReadOnlyList<ProjectPhysicalLimitExcursion> Pin(ProjectPhysicalRun run,PinId pin,double low,double high)
        {
            if(run==null) throw new ArgumentNullException(nameof(run));
            return Scan(run.Samples.Select((s,i)=>(sample:s,index:i)).Where(p=>p.sample.HasInterval).Select(p=>(p.sample.Seconds,run.PinCurrent(p.index,pin))).ToArray(),low,high);
        }
        public static IReadOnlyList<ProjectPhysicalLimitExcursion> Scan(IReadOnlyList<(double seconds,double value)> samples,double low,double high)
        {
            if(samples==null||samples.Count<1||!double.IsFinite(low)||!double.IsFinite(high)||low>high) throw new ArgumentException("Ordered explicit finite user limits and nonempty represented history required.");
            var result=new List<ProjectPhysicalLimitExcursion>();
            int first=-1,count=0;
            double min=0,max=0;
            double prior=-1;
            for(int i=0;i<samples.Count;i++)
            {
                var current=samples[i];
                if(!double.IsFinite(current.seconds)||!double.IsFinite(current.value)||current.seconds<0||current.seconds<=prior) throw new ArgumentException("Limit review requires strictly increasing finite endpoint history.");
                prior=current.seconds;
                bool outside=current.value<low||current.value>high;
                if(outside)
                {
                    if(first<0)
                    {
                        first=i;
                        count=0;
                        min=current.value;
                        max=current.value;
                    }
                    count++;
                    min=Math.Min(min,current.value);
                    max=Math.Max(max,current.value);
                }
                if(first>=0&&(!outside||i==samples.Count-1))
                {
                    double start=first==0?samples[0].seconds:samples[first-1].seconds;
                    result.Add(new ProjectPhysicalLimitExcursion(start,current.seconds,min,max,count));
                    first=-1;
                }
            }
            return result.AsReadOnly();
        }
        public static string Describe(IReadOnlyList<ProjectPhysicalLimitExcursion> excursions,string unit)
        {
            if(excursions==null||string.IsNullOrWhiteSpace(unit)) throw new ArgumentException("Explicit dimensional limit review required.");
            var text=new StringBuilder("User-stated limit review; these limits are NOT manufacturer ratings\n");
            text.AppendLine("Only represented accepted endpoints/receipts are inspected. Brackets surround possible transitions; no asynchronous event localization or between-endpoint peak certification is implied.");
            foreach(var item in excursions)
                text.Append('[').Append(item.StartBracket.ToString("G17",CultureInfo.InvariantCulture)).Append(", ").Append(item.EndBracket.ToString("G17",CultureInfo.InvariantCulture)).Append("] s: ")
                    .Append(item.EndpointCount).Append(" outside endpoints, min ").Append(item.Minimum.ToString("G17",CultureInfo.InvariantCulture)).Append(", max ").Append(item.Maximum.ToString("G17",CultureInfo.InvariantCulture)).Append(' ').AppendLine(unit);
            if(excursions.Count==0) text.AppendLine("No outside-limit represented endpoint was found. This is not proof that no continuous-time excursion occurred.");
            return text.ToString();
        }
    }
}
