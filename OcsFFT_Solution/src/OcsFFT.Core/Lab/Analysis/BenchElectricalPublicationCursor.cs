using System;
using System.Globalization;
using System.Text;
using System.Text.Json;

namespace Enf.OcsFFT.Core.Lab.Analysis
{
    /// <summary>Two explicit original publication cursors, not a resampled time
    /// query. A delta does not imply anything about intervening waveforms.</summary>
    public sealed class BenchElectricalPublicationCursor
    {
        public BenchElectricalTargetHistory History { get; }
        public BenchElectricalTargetSample First { get; }
        public BenchElectricalTargetSample Second { get; }
        public bool SameSegment { get; }
        public bool SameOrientation { get; }
        public bool OrderedDistinctEndpoints { get; }
        public int InterveningPublications { get; }
        public int InterveningMissingTargets { get; }
        public int InterveningUnknownCurrents { get; }
        public int InterveningUnavailableVoltages { get; }
        public double? DeltaSeconds { get; }
        public double? DeltaVoltageVolts { get; }
        public double? DeltaCurrentAmps { get; }
        public double? VoltageEndpointSecantVoltsPerSecond { get; }
        public double? CurrentEndpointSecantAmpsPerSecond { get; }
        public double? FirstTerminalWatts { get; }
        public double? SecondTerminalWatts { get; }
        public string Summary { get; }
        public BenchElectricalPublicationCursor(BenchElectricalTargetHistory history,long firstPublication,long secondPublication)
        {
            History=history??throw new ArgumentNullException(nameof(history));
            int firstIndex=-1,secondIndex=-1;
            for(int i=0;i<history.Samples.Count;i++)
            {
                if(history.Samples[i].Publication==firstPublication) firstIndex=i;
                if(history.Samples[i].Publication==secondPublication) secondIndex=i;
            }
            if(firstIndex<0||secondIndex<0) throw new ArgumentException("Both cursors must name retained original publications for the same selected target. Evicted or interpolated cursors are unavailable.");
            First=history.Samples[firstIndex];
            Second=history.Samples[secondIndex];
            SameSegment=First.Segment==Second.Segment;
            SameOrientation=First.Present&&Second.Present&&First.Item.Orientation==Second.Item.Orientation;
            OrderedDistinctEndpoints=First.PhysicalSeconds<Second.PhysicalSeconds;
            double delta=Second.PhysicalSeconds-First.PhysicalSeconds;
            if(double.IsFinite(delta)&&OrderedDistinctEndpoints) DeltaSeconds=delta;
            if(SameSegment&&SameOrientation)
            {
                DeltaVoltageVolts=Difference(First.Item.VoltageVolts,Second.Item.VoltageVolts);
                DeltaCurrentAmps=Difference(First.Item.CurrentAmps,Second.Item.CurrentAmps);
                if(DeltaSeconds.HasValue)
                {
                    VoltageEndpointSecantVoltsPerSecond=Quotient(DeltaVoltageVolts,DeltaSeconds.Value);
                    CurrentEndpointSecantAmpsPerSecond=Quotient(DeltaCurrentAmps,DeltaSeconds.Value);
                }
            }
            FirstTerminalWatts=Power(First.Item);
            SecondTerminalWatts=Power(Second.Item);
            int between=0,missing=0,unknown=0,volts=0;
            for(int i=Math.Min(firstIndex,secondIndex)+1;i<Math.Max(firstIndex,secondIndex);i++)
            {
                var sample=history.Samples[i];
                between++;
                if(!sample.Present) missing++;
                else
                {
                    if(!sample.Item.CurrentAmps.HasValue) unknown++;
                    if(!sample.Item.VoltageVolts.HasValue) volts++;
                }
            }
            InterveningPublications=between;
            InterveningMissingTargets=missing;
            InterveningUnknownCurrents=unknown;
            InterveningUnavailableVoltages=volts;
            Summary=history.Kind+" "+history.Id+" · publication "+firstPublication+" → "+secondPublication
                +" · "+(SameSegment&&SameOrientation?"same display segment/orientation":"gap, absent target or changed orientation; signed deltas withheld")
                +" · Δt="+N(DeltaSeconds)+" s · ΔV="+N(DeltaVoltageVolts)+" V · ΔI="+N(DeltaCurrentAmps)+" A";
        }
        private static double? Difference(double? before,double? after)
        {
            if(!before.HasValue||!after.HasValue) return null;
            double value=after.Value-before.Value;
            return double.IsFinite(value)?value:(double?)null;
        }
        private static double? Quotient(double? value,double denominator)
        {
            if(!value.HasValue) return null;
            double quotient=value.Value/denominator;
            return double.IsFinite(quotient)?quotient:(double?)null;
        }
        private static double? Power(BenchElectricalVisualItem item)
        {
            if(item?.VoltageVolts==null||!item.CurrentAmps.HasValue) return null;
            double product=item.VoltageVolts.Value*item.CurrentAmps.Value;
            return double.IsFinite(product)?product:(double?)null;
        }
        private static string N(double? value)
        {
            return value?.ToString("G17",CultureInfo.InvariantCulture)??"unavailable";
        }
        public string ToText()
        {
            var text=new StringBuilder();
            text.AppendLine(Summary);
            AppendEndpoint(text,"First explicit original publication",First,FirstTerminalWatts);
            AppendEndpoint(text,"Second explicit original publication",Second,SecondTerminalWatts);
            text.Append("Endpoint voltage secant: ").Append(N(VoltageEndpointSecantVoltsPerSecond)).AppendLine(" V/s");
            text.Append("Endpoint current secant: ").Append(N(CurrentEndpointSecantAmpsPerSecond)).AppendLine(" A/s");
            text.Append("Intervening retained publications: ").Append(InterveningPublications).Append("; absent target ").Append(InterveningMissingTargets)
                .Append("; I undetermined ").Append(InterveningUnknownCurrents).Append("; V unavailable ").AppendLine(InterveningUnavailableVoltages.ToString(CultureInfo.InvariantCulture));
            text.AppendLine("Cursors refer only to two clicked original dots, never an arbitrary chart coordinate. A positive finite accepted-time delta may be displayed across a gap, but signed V/I differences and secants are withheld across different display segments or terminal orientations. Reversed/equal cursor order has no positive Δt or secant.");
            text.AppendLine("The secant is (second endpoint minus first endpoint)/their accepted time separation. It is not an instantaneous derivative, storage-law current, slew-rate peak, bandwidth estimate, fitted exponential/time constant, integrated charge/energy or a validation tolerance. Unobserved solver steps and missing intermediate values are not reconstructed.");
            text.AppendLine("Endpoint terminal watts are signed V*I for that same endpoint and terminal pair. They are not heat for a reactive equivalent or an integrated conservation result. A sign difference between cursors neither counts all crossings nor locates a crossing time. Autoscale changes and symbolic marker phases do not modify these numeric observations.");
            return text.ToString();
        }
        private static void AppendEndpoint(StringBuilder text,string label,BenchElectricalTargetSample sample,double? power)
        {
            text.AppendLine(label);
            text.Append("Publication ").Append(sample.Publication).Append("; segment ").Append(sample.Segment).Append("; accepted t=")
                .Append(N(sample.PhysicalSeconds)).Append(" s; target ").AppendLine(sample.Present?"present":"absent");
            text.Append("V(A-B)=").Append(N(sample.Item?.VoltageVolts)).Append(" V; I(A-to-B)=").Append(N(sample.Item?.CurrentAmps))
                .Append(" A; terminal P=").Append(N(power)).AppendLine(" W");
            if(sample.LastAcceptedBeforeFault) text.AppendLine("LAST ACCEPTED BEFORE FAULT — not a successful failed trial.");
        }
        public string Json()
        {
            return JsonSerializer.Serialize(new
            {
                format="Circuit Laboratory explicit original publication cursors",version=1,
                targetKind=History.Kind.ToString(),targetId=History.Id,
                firstPublication=First.Publication,secondPublication=Second.Publication,
                firstPhysicalSeconds=First.PhysicalSeconds,secondPhysicalSeconds=Second.PhysicalSeconds,
                firstPresent=First.Present,secondPresent=Second.Present,
                firstVoltageVolts=First.Item?.VoltageVolts,secondVoltageVolts=Second.Item?.VoltageVolts,
                firstCurrentAmps=First.Item?.CurrentAmps,secondCurrentAmps=Second.Item?.CurrentAmps,
                SameSegment,SameOrientation,OrderedDistinctEndpoints,DeltaSeconds,DeltaVoltageVolts,DeltaCurrentAmps,
                VoltageEndpointSecantVoltsPerSecond,CurrentEndpointSecantAmpsPerSecond,FirstTerminalWatts,SecondTerminalWatts,
                InterveningPublications,InterveningMissingTargets,InterveningUnknownCurrents,InterveningUnavailableVoltages,
                instantaneousDerivative=false,interpolation=false,integratedEnergy=false,frequencyEstimate=false,Summary
            },new JsonSerializerOptions {WriteIndented=true});
        }
    }
}
