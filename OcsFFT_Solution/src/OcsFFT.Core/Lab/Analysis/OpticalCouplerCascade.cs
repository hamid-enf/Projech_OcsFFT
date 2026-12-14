using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Text.Json;
using Enf.OcsFFT.Core.Lab.Domain;

namespace Enf.OcsFFT.Core.Lab.Analysis
{
    public sealed class OpticalCouplerCascadeDesign
    {
        public OpticalCouplerDesign First { get; }
        public OpticalCouplerDesign Second { get; }
        public OpticalCouplerCascadeDesign(OpticalCouplerDesign first,OpticalCouplerDesign second)
        {
            First=first??throw new ArgumentNullException(nameof(first));
            Second=second??throw new ArgumentNullException(nameof(second));
            if(first.Duration!=second.Duration||first.Step!=second.Step) throw new ArgumentException("Both independent optical stages must declare identical actual shared time window/cap.");
            if(second.Experiment!=OpticalCouplerExperiment.ForwardStep) throw new ArgumentException("Second stage uses direct electrical LED feed, not a second independent input-source experiment.");
            if(second.V("initialInputVolts")!=first.V("initialCollectorVolts")) throw new ArgumentException("Shared first-C / second-input field node needs exactly matching explicit initial voltage assumptions.");
        }
        public static OpticalCouplerCascadeDesign Educational()
        {
            var first=OpticalCouplerDesign.Educational(OpticalCouplerExperiment.LedPulse);
            var evidence=new Provenance(SourceKind.UserDefined,"Explicit shared intermediate field initialization for actual two-stage optical cascade; second LED supply is first actual collector node, not an independent EMF");
            var second=OpticalCouplerDesign.Educational().With("initialInputVolts",first.V("initialCollectorVolts"),evidence);
            return new OpticalCouplerCascadeDesign(first,second);
        }
    }
    public static class OpticalCouplerCascade
    {
        public static PhysicalAssemblyDocument Create(OpticalCouplerCascadeDesign design)
        {
            if(design==null) throw new ArgumentNullException(nameof(design));
            var first=OpticalCouplerRecipes.Create(design.First);
            var second=OpticalCouplerRecipes.Create(design.Second);
            var nodes=new List<AssemblyNode> {new AssemblyNode("0",0)};
            var parts=new List<AssemblyComponent>();
            string First(string node) => node=="0"?"0":"first."+node;
            string Second(string node) => node=="0"?"first.detector-return":node=="input-supply"?"first.collector":"second."+node;
            foreach(var node in first.Nodes.Where(n=>n.Id!="0")) nodes.Add(new AssemblyNode(First(node.Id),node.InitialVolts));
            foreach(var node in second.Nodes.Where(n=>n.Id!="0"&&n.Id!="input-supply")) nodes.Add(new AssemblyNode(Second(node.Id),node.InitialVolts));
            void Copy(AssemblyComponent part,string prefix,Func<string,string> map,double offset)
            {
                var pose=part.Pose;
                parts.Add(new AssemblyComponent(prefix+part.Id,part.Primitive,part.Value,part.SeriesOhms,part.Length,part.Width,part.Height,part.Instrumented,part.Coupled,
                    part.Drive,part.Environment,new AssemblyPose(pose.X+offset,pose.Y,pose.Z,pose.Degrees),part.Terminals.Select(p=>new KeyValuePair<string,string>(p.Key,map(p.Value))),
                    part.BodyMaterial,part.LeadMaterial,part.BodyEvidence,part.Analog));
            }
            foreach(var part in first.Components) Copy(part,"first.",First,-.09);
            foreach(var part in second.Components.Where(p=>p.Id!="led-source")) Copy(part,"second.",Second,.09);
            return new PhysicalAssemblyDocument("actual.two-stage.optical-cascade",design.First.Step,design.First.Duration,nodes,parts);
        }
    }
    public static class OpticalCouplerCascadeJson
    {
        public const string Law="actual-two-stage-shared-collector-optical-cascade-v1";
        public sealed class Record
        {
            public required int Version { get; set; }
            public required string Law { get; set; }
            public required string First { get; set; }
            public required string Second { get; set; }
        }
        public static string Write(OpticalCouplerCascadeDesign design)
        {
            if(design==null) throw new ArgumentNullException(nameof(design));
            return JsonSerializer.Serialize(new Record {Version=1,Law=Law,First=OpticalCouplerDesignJson.Write(design.First),Second=OpticalCouplerDesignJson.Write(design.Second)},BrushMotorJson.Options);
        }
        public static OpticalCouplerCascadeDesign Read(string text)
        {
            if(string.IsNullOrWhiteSpace(text)||text.Length>2097152) throw new ArgumentException("Bounded complete actual optical cascade assumptions required.");
            try
            {
                using var parsed=JsonDocument.Parse(text,new JsonDocumentOptions {MaxDepth=16});
                BrushMotorJson.Unique(parsed.RootElement);
                BrushMotorJson.Require(parsed.RootElement,"Version","Law","First","Second");
                var record=JsonSerializer.Deserialize<Record>(text,BrushMotorJson.Options)??throw new ArgumentException("Complete independent cascade record required.");
                if(record.Version!=1||record.Law!=Law) throw new ArgumentException("Known independent optical cascade law/version required.");
                return new OpticalCouplerCascadeDesign(OpticalCouplerDesignJson.Read(record.First),OpticalCouplerDesignJson.Read(record.Second));
            }
            catch(JsonException error) {throw new ArgumentException("Malformed strict optical cascade record; no partial adoption.",error);}
        }
    }
    public sealed class OpticalCouplerCascadeReview
    {
        public string First { get; }
        public string Second { get; }
        public string SharedCollector { get; }
        public string SharedIntermediateReturn { get; }
        public double FirstCollectorCharge { get; }
        public double SecondInputCharge { get; }
        public double FirstOutputWork { get; }
        public double SecondLedWork { get; }
        public double SharedNodeMaximumKcl { get; }
        public OpticalCouplerCascadeReview(PhysicalAssemblyRun run,string first,string second,int start=0,int? last=null)
        {
            int end=last??(run?.Samples.Count-1??-1);
            if(run==null||start<0||end<=start||end>=run.Samples.Count) throw new ArgumentException("Actual nonempty optical cascade window required.");
            var a=run.Document.Components.Single(p=>p.Id==first);
            var b=run.Document.Components.Single(p=>p.Id==second);
            if(a.Analog?.OpticalCoupler==null||b.Analog?.OpticalCoupler==null||first==second) throw new ArgumentException("Two distinct actual independent optical devices required.");
            if(a.Node("E")!=b.Node("K")) throw new ArgumentException("Actual first detector return must be second LED return.");
            var feed=run.Document.Components.SingleOrDefault(p=>p.Primitive==AssemblyPrimitive.Resistor&&((p.Node("P")==a.Node("C")&&p.Node("N")==b.Node("A"))||(p.Node("N")==a.Node("C")&&p.Node("P")==b.Node("A"))));
            if(feed==null) throw new ArgumentException("Actual explicit finite collector-to-next-LED resistor required; no ideal data wire is invented.");
            First=first;
            Second=second;
            SharedCollector=a.Node("C");
            SharedIntermediateReturn=a.Node("E");
            double firstCharge=0,secondCharge=0,firstWork=0,secondWork=0,kcl=0;
            for(int index=start+1;index<=end;index++)
            {
                var point=run.Samples[index];
                double dt=point.Seconds-run.Samples[index-1].Seconds;
                var p=new OpticalCouplerInterval(run,first,index);
                var q=new OpticalCouplerInterval(run,second,index);
                firstCharge+=dt*point.TerminalCurrents[first+":C"];
                secondCharge+=dt*point.TerminalCurrents[second+":A"];
                firstWork+=dt*p.OutputVolts*p.OutputCurrent;
                secondWork+=dt*q.InputVolts*q.LedCurrent;
                double sum=0;
                foreach(var part in run.Document.Components)
                    foreach(var pin in part.Terminals.Where(t=>t.Value==SharedCollector)) sum+=point.TerminalCurrents[part.Id+":"+pin.Key];
                kcl=Math.Max(kcl,Math.Abs(sum));
            }
            FirstCollectorCharge=firstCharge;
            SecondInputCharge=secondCharge;
            FirstOutputWork=firstWork;
            SecondLedWork=secondWork;
            SharedNodeMaximumKcl=kcl;
        }
        public string Describe()
        {
            string N(double value) => value.ToString("G17",CultureInfo.InvariantCulture);
            var text=new StringBuilder("Actual electrically loaded two-stage optical cascade\n");
            text.AppendLine(First+" collector node "+SharedCollector+" drives "+Second+" LED through an actual resistor; shared intermediate return "+SharedIntermediateReturn);
            text.AppendLine("First collector terminal charge "+N(FirstCollectorCharge)+" C; second LED anode charge "+N(SecondInputCharge)+" C; shared collector maximum KCL residual "+N(SharedNodeMaximumKcl)+" A");
            text.AppendLine("First actual photoconductor conduction work "+N(FirstOutputWork)+" J; second LED conduction work "+N(SecondLedWork)+" J");
            text.AppendLine("The two works are NOT expected to be equal: actual intermediate supply, pullup, feed resistance, reservoirs and barrier fields exchange energy. First output current and second LED current are solved together; no bit or nominal optical level is copied between devices. The second independent LED-source EMF is absent, while the real first collector field sets its input reservoir initialization. First and second die/optical inventories remain independent. Use whole-network balance for complete energy; neither local current ratio nor a short observation window establishes manufacturer CTR, speed or isolation.");
            return text.ToString();
        }
    }
}
