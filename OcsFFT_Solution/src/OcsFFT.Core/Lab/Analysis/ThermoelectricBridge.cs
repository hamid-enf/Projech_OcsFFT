using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using Enf.OcsFFT.Core.Lab.Domain;

namespace Enf.OcsFFT.Core.Lab.Analysis
{
    public static class ThermoelectricBridge
    {
        public static PhysicalAssemblyDocument GeneratorMotor()
        {
            var generator=ThermoelectricRecipes.Create(ThermoelectricDesign.Educational(ThermoelectricExperiment.Generation));
            var motor=MotorDriveRecipes.Create(MotorDriveDesign.Educational(MotorDriveExperiment.DirectForward));
            return ConnectGenerator(generator,motor,"bus","bus-source");
        }
        public static PhysicalAssemblyDocument ConnectGenerator(PhysicalAssemblyDocument generator,PhysicalAssemblyDocument consumer,string inputNode,string removedSource)
        {
            if(generator==null||consumer==null||string.IsNullOrWhiteSpace(inputNode)||string.IsNullOrWhiteSpace(removedSource)) throw new ArgumentNullException();
            var module=generator.Components.SingleOrDefault(p=>p.Analog?.Thermoelectric!=null)??throw new ArgumentException("One explicit generator module required.");
            if(module.Node("P")!="terminal"||module.Node("N")!="0"||generator.Components.Any(p=>p.Primitive==AssemblyPrimitive.VoltageDriver)) throw new ArgumentException("Original source-free thermoelectric generator contract required.");
            var source=consumer.Components.SingleOrDefault(p=>p.Id==removedSource)??throw new ArgumentException("Exact deliberately removed consumer source required.");
            if(source.Primitive!=AssemblyPrimitive.VoltageDriver||source.Node("P")!=inputNode||source.Node("N")!="0") throw new ArgumentException("Consumer input must be the positive node of the named source with shared return.");
            var nodes=generator.Nodes.ToList();
            var parts=generator.Components.ToList();
            string Map(string node) => node=="0"?"0":node==inputNode?"terminal":"consumer."+node;
            foreach(var node in consumer.Nodes.Where(n=>n.Id!="0"&&n.Id!=inputNode)) nodes.Add(new AssemblyNode(Map(node.Id),0));
            foreach(var part in consumer.Components.Where(p=>p.Id!=removedSource))
            {
                var pose=part.Pose;
                parts.Add(new AssemblyComponent("consumer."+part.Id,part.Primitive,part.Value,part.SeriesOhms,part.Length,part.Width,part.Height,part.Instrumented,part.Coupled,
                    part.Drive,part.Environment,new AssemblyPose(pose.X+.2,pose.Y,pose.Z,pose.Degrees),part.Terminals.Select(p=>new KeyValuePair<string,string>(p.Key,Map(p.Value))),part.BodyMaterial,part.LeadMaterial,part.BodyEvidence,part.Analog));
            }
            return new PhysicalAssemblyDocument("actual.thermal-generator.shared-consumer",Math.Min(generator.Step,consumer.Step),Math.Min(generator.Duration,consumer.Duration),nodes,parts);
        }
    }
    public sealed class ThermoelectricSharedPortRow
    {
        public double Seconds { get; }
        public double Step { get; }
        public double Volts { get; }
        public double GeneratorAmps { get; }
        public double ConsumerAmps { get; }
        public double OtherAmps { get; }
        public double Kcl => GeneratorAmps+ConsumerAmps+OtherAmps;
        internal ThermoelectricSharedPortRow(double seconds,double step,double volts,double generator,double consumer,double other)
        {
            Seconds=seconds;
            Step=step;
            Volts=volts;
            GeneratorAmps=generator;
            ConsumerAmps=consumer;
            OtherAmps=other;
        }
    }
    public sealed class ThermoelectricSharedPortReview
    {
        public IReadOnlyList<ThermoelectricSharedPortRow> Rows { get; }
        public string Generator { get; }
        public string Consumer { get; }
        public double DeliveredToNode => Rows.Sum(p=>-p.Step*p.Volts*p.GeneratorAmps);
        public double ConsumerInput => Rows.Sum(p=>p.Step*p.Volts*p.ConsumerAmps);
        public double OtherInput => Rows.Sum(p=>p.Step*p.Volts*p.OtherAmps);
        public ThermoelectricSharedPortReview(PhysicalAssemblyRun run,string generator,string consumer,string consumerPin)
        {
            if(run==null||run.Samples.Count<2) throw new ArgumentException("Actual shared-node trajectory required.");
            var source=run.Document.Components.Single(p=>p.Id==generator);
            var load=run.Document.Components.Single(p=>p.Id==consumer);
            if(source.Analog?.Thermoelectric==null||source.Node("P")!=load.Node(consumerPin)) throw new ArgumentException("Actual identical generator P/consumer node required; replayed waveforms are refused.");
            if(source.Node("N")!="0") throw new ArgumentException("This explicit shared-port review requires generator N tied to reference node 0.");
            Generator=generator;
            Consumer=consumer;
            string node=source.Node("P");
            var rows=new List<ThermoelectricSharedPortRow>();
            for(int index=1;index<run.Samples.Count;index++)
            {
                var point=run.Samples[index];
                double other=0;
                foreach(var part in run.Document.Components)
                    foreach(var terminal in part.Terminals.Where(p=>p.Value==node))
                    {
                        if(part.Id==generator&&terminal.Key=="P"||part.Id==consumer&&terminal.Key==consumerPin) continue;
                        other+=point.TerminalCurrents[part.Id+":"+terminal.Key];
                    }
                rows.Add(new ThermoelectricSharedPortRow(point.Seconds,point.Seconds-run.Samples[index-1].Seconds,point.NodeVolts[node],point.TerminalCurrents[generator+":P"],point.TerminalCurrents[consumer+":"+consumerPin],other));
            }
            Rows=rows.AsReadOnly();
        }
        public string Describe()
        {
            string N(double value) => value.ToString("G17",CultureInfo.InvariantCulture);
            return "Actual thermal-generator shared electrical node\nGenerator "+Generator+" -> consumer "+Consumer+"\nGenerator delivered to node "+N(DeliveredToNode)+" J; selected consumer terminal input "+N(ConsumerInput)+" J; other attached terminals "+N(OtherInput)+" J\nShared-port work residual "+N(DeliveredToNode-ConsumerInput-OtherInput)+" J; maximum node KCL "+N(Rows.Max(p=>Math.Abs(p.Kcl)))+" A\nThis verifies actual graph identity and retained terminal receipts, not a nominal voltage replay. Consumer storage, source-free bus capacitors and extra loads remain coupled through the same node solve. Single-terminal work is not necessarily total device power when a consumer has other energized terminals. It does not certify motor startup or conversion efficiency, and initial mechanical/thermal/field inventories can exchange energy.";
        }
        public string Csv()
        {
            string N(double value) => value.ToString("G17",CultureInfo.InvariantCulture);
            var text=new StringBuilder("seconds,step_s,node_V,generator_into_device_A,consumer_into_device_A,other_into_devices_A,node_KCL_A\n");
            foreach(var p in Rows) text.AppendLine(string.Join(",",N(p.Seconds),N(p.Step),N(p.Volts),N(p.GeneratorAmps),N(p.ConsumerAmps),N(p.OtherAmps),N(p.Kcl)));
            return text.ToString();
        }
    }
}
