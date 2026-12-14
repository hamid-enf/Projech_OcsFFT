using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using Enf.OcsFFT.Core.Lab.Domain;

namespace Enf.OcsFFT.Core.Lab.Analysis
{
    public sealed class PhysicalMutualFieldReceipt
    {
        public string Component { get; }
        public string Field { get; }
        public double Start { get; }
        public double End { get; }
        public double StoredBefore { get; }
        public double StoredAfter { get; }
        public double MethodDefect { get; }
        public double TerminalWork { get; }
        public double Residual { get; }
        public IReadOnlyList<double> Currents { get; }
        public IReadOnlyList<double> FluxLinkages { get; }
        public IReadOnlyList<double> PartitionedEnergy { get; }
        public PhysicalMutualFieldReceipt(PhysicalAssemblyRun run,string componentId,string fieldId,int index)
        {
            if(run==null||index<1||index>=run.Samples.Count) throw new ArgumentException("Actual accepted noninitial magnetic interval required.");
            var part=run.Document.Components.Single(c=>c.Id==componentId);
            var field=part.Infrastructure?.MutualFields.SingleOrDefault(f=>f.Id==fieldId)??throw new ArgumentException("Original retained mutual-field identity required.");
            var before=run.Samples[index-1];
            var after=run.Samples[index];
            var current=field.Windings.Select(id=>after.State(run.Layout,part,"current-"+id)).ToArray();
            var previous=field.Windings.Select(id=>before.State(run.Layout,part,"current-"+id)).ToArray();
            var delta=current.Zip(previous,(a,b)=>a-b).ToArray();
            double work=0;
            for(int winding=0;winding<field.Windings.Count;winding++)
            {
                var branch=part.Infrastructure.Branches.Single(b=>b.Id==field.Windings[winding]);
                double Node(string id)
                {
                    var node=part.Infrastructure.Nodes.Single(n=>n.Id==id);
                    return node.Pin==null?after.State(run.Layout,part,"voltage-"+id):after.NodeVolts[part.Node(node.Pin)];
                }
                work+=(Node(branch.Positive)-Node(branch.Negative))*current[winding]*(after.Seconds-before.Seconds);
            }
            Component=componentId;
            Field=fieldId;
            Start=before.Seconds;
            End=after.Seconds;
            StoredBefore=field.Energy(previous);
            StoredAfter=field.Energy(current);
            MethodDefect=field.Energy(delta);
            TerminalWork=work;
            Residual=work-(StoredAfter-StoredBefore)-MethodDefect;
            Currents=Array.AsReadOnly(current);
            FluxLinkages=Array.AsReadOnly(field.Flux(current));
            PartitionedEnergy=Array.AsReadOnly(field.PartitionedEnergy(current));
            if(!double.IsFinite(Residual)) throw new InvalidOperationException("Nonfinite independently reconstructed shared magnetic work residual.");
        }
        public string Describe()
        {
            var text=new StringBuilder("Actual accepted common magnetic-field work reconstruction\n");
            text.Append(Component).Append('/').Append(Field).Append(" | ").Append(N(Start)).Append("..").Append(N(End)).AppendLine(" s");
            text.Append("Stored before: ").Append(N(StoredBefore)).Append(" J; stored after: ").Append(N(StoredAfter)).AppendLine(" J");
            text.Append("Field-port work: ").Append(N(TerminalWork)).Append(" J; BE method defect: ").Append(N(MethodDefect)).AppendLine(" J");
            text.Append("Independent closure: ").Append(N(Residual)).AppendLine(" J");
            for(int index=0;index<Currents.Count;index++)
                text.Append("Winding ").Append(index+1).Append(" : ").Append(N(Currents[index])).Append(" A; linked flux ").Append(N(FluxLinkages[index])).Append(" Wb; signed partition ").Append(N(PartitionedEnergy[index])).AppendLine(" J");
            text.AppendLine("The individual half-I-lambda partitions may be negative when mutual exchange transfers work between windings. Only their full sum is the nonnegative common-field energy. Copper loss belongs to the explicit separate resistor branches, not this field-port work.");
            return text.ToString();
        }
        public static string Csv(PhysicalAssemblyRun run,string component,string field)
        {
            if(run==null||run.Samples.Count<2) throw new ArgumentException("Actual accepted shared-field history required.");
            var text=new StringBuilder(run.IsComplete?"# Complete finite shared magnetic field record\n":"# Accepted prefix only — shared magnetic field record\n");
            text.AppendLine("component,field,start_s,end_s,field_port_work_J,stored_before_J,stored_after_J,BE_defect_J,closure_J,winding,current_A,flux_Wb,signed_partition_J");
            for(int index=1;index<run.Samples.Count;index++)
            {
                var row=new PhysicalMutualFieldReceipt(run,component,field,index);
                for(int winding=0;winding<row.Currents.Count;winding++)
                    text.Append(Q(component)).Append(',').Append(Q(field)).Append(',').Append(N(row.Start)).Append(',').Append(N(row.End)).Append(',').Append(N(row.TerminalWork)).Append(',').Append(N(row.StoredBefore)).Append(',').Append(N(row.StoredAfter)).Append(',').Append(N(row.MethodDefect)).Append(',').Append(N(row.Residual)).Append(',').Append(winding+1).Append(',').Append(N(row.Currents[winding])).Append(',').Append(N(row.FluxLinkages[winding])).Append(',').Append(N(row.PartitionedEnergy[winding])).AppendLine();
            }
            return text.ToString();
        }
        private static string N(double value) => value.ToString("G17",CultureInfo.InvariantCulture);
        private static string Q(string value) => "\""+(value??"").Replace("\"","\"\"")+"\"";
    }
}
