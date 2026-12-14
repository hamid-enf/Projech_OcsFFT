using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using Enf.OcsFFT.Core.Lab.Domain;

namespace Enf.OcsFFT.Core.Lab.Analysis
{
    public static class MovingCoilAudioChain
    {
        public static PhysicalAssemblyDocument Educational()
        {
            var speaker=MovingCoilRecipes.Create(MovingCoilDesign.Educational());
            return Create(speaker,AssemblyAnalogRecipes.Amplifier());
        }
        public static PhysicalAssemblyDocument Create(PhysicalAssemblyDocument speakerGraph,PhysicalAssemblyDocument amplifierGraph)
        {
            if(speakerGraph==null||amplifierGraph==null) throw new ArgumentNullException();
            var speaker=speakerGraph.Components.SingleOrDefault(p=>p.Analog?.MovingCoil!=null)??throw new ArgumentException("One independent moving coil required.");
            var amplifier=amplifierGraph.Components.SingleOrDefault(p=>p.Analog?.Amplifier!=null)??throw new ArgumentException("One actual finite-rail amplifier required.");
            if(speaker.Node("P")!="terminal"||speaker.Node("N")!="0"||amplifier.Node("OUT")!="output") throw new ArgumentException("Explicit original speaker/amplifier graph node contract required.");
            var source=speakerGraph.Components.SingleOrDefault(p=>p.Id=="source");
            if(source?.Primitive!=AssemblyPrimitive.VoltageDriver) throw new ArgumentException("Original deliberately removed speaker source required.");
            var nodes=speakerGraph.Nodes.ToList();
            var parts=speakerGraph.Components.Where(p=>p.Id!="source").ToList();
            string Map(string node) => node=="0"?"0":node=="output"?"terminal":"audio."+node;
            foreach(var node in amplifierGraph.Nodes.Where(n=>n.Id!="0"&&n.Id!="output")) nodes.Add(new AssemblyNode(Map(node.Id),node.InitialVolts));
            foreach(var part in amplifierGraph.Components)
            {
                var pose=part.Pose;
                parts.Add(new AssemblyComponent("audio."+part.Id,part.Primitive,part.Value,part.SeriesOhms,part.Length,part.Width,part.Height,part.Instrumented,part.Coupled,
                    part.Drive,part.Environment,new AssemblyPose(pose.X-.2,pose.Y,pose.Z,pose.Degrees),part.Terminals.Select(p=>new KeyValuePair<string,string>(p.Key,Map(p.Value))),part.BodyMaterial,part.LeadMaterial,part.BodyEvidence,part.Analog));
            }
            return new PhysicalAssemblyDocument("actual.finite-opamp.loaded-moving-coil",Math.Min(speakerGraph.Step,amplifierGraph.Step),Math.Min(speakerGraph.Duration,amplifierGraph.Duration),nodes,parts);
        }
    }
    public sealed class MovingCoilAudioRow
    {
        public double Seconds { get; }
        public double OutputVolts { get; }
        public double OutputAmps { get; }
        public double SpeakerAmps { get; }
        public double OtherAmps { get; }
        public double Kcl => OutputAmps+SpeakerAmps+OtherAmps;
        public double Position { get; }
        public double Velocity { get; }
        public double Step { get; }
        internal MovingCoilAudioRow(double seconds,double volts,double output,double speaker,double other,double position,double velocity,double step)
        {
            Seconds=seconds;
            OutputVolts=volts;
            OutputAmps=output;
            SpeakerAmps=speaker;
            OtherAmps=other;
            Position=position;
            Velocity=velocity;
            Step=step;
        }
    }
    public sealed class MovingCoilAudioReview
    {
        public IReadOnlyList<MovingCoilAudioRow> Rows { get; }
        public MovingCoilAudioReview(PhysicalAssemblyRun run,string speakerId,string amplifierId)
        {
            if(run==null||run.Samples.Count<2) throw new ArgumentException("Actual shared audio graph trajectory required.");
            var speaker=run.Document.Components.Single(p=>p.Id==speakerId);
            var amplifier=run.Document.Components.Single(p=>p.Id==amplifierId);
            if(speaker.Analog?.MovingCoil==null||amplifier.Analog?.Amplifier==null||speaker.Node("P")!=amplifier.Node("OUT")||speaker.Node("N")!="0") throw new ArgumentException("Actual shared OUT/P node and explicit reference return required; nominal waveform replay is refused.");
            string node=speaker.Node("P");
            var rows=new List<MovingCoilAudioRow>();
            for(int endpoint=1;endpoint<run.Samples.Count;endpoint++)
            {
                var p=run.Samples[endpoint];
                double other=0;
                foreach(var part in run.Document.Components)
                    foreach(var terminal in part.Terminals.Where(t=>t.Value==node))
                    {
                        if(part.Id==speakerId&&terminal.Key=="P"||part.Id==amplifierId&&terminal.Key=="OUT") continue;
                        other+=p.TerminalCurrents[part.Id+":"+terminal.Key];
                    }
                rows.Add(new MovingCoilAudioRow(p.Seconds,p.NodeVolts[node],p.TerminalCurrents[amplifierId+":OUT"],p.TerminalCurrents[speakerId+":P"],other,
                    p.State(run.Layout,speaker,IntegratedCircuits.MovingCoilModel.Position),p.State(run.Layout,speaker,IntegratedCircuits.MovingCoilModel.Velocity),p.Seconds-run.Samples[endpoint-1].Seconds));
            }
            Rows=rows.AsReadOnly();
        }
        public string Describe()
        {
            string N(double v) => v.ToString("G17",CultureInfo.InvariantCulture);
            return "Actual finite-rail amplifier -> loaded moving-coil electrical node\nMaximum shared-node KCL "+N(Rows.Max(p=>Math.Abs(p.Kcl)))+" A\nAmplifier output-port delivered work "+N(Rows.Sum(p=>-p.Step*p.OutputVolts*p.OutputAmps))+" J; speaker input work "+N(Rows.Sum(p=>p.Step*p.OutputVolts*p.SpeakerAmps))+" J; other attached terminals "+N(Rows.Sum(p=>p.Step*p.OutputVolts*p.OtherAmps))+" J\nBoth constructions participate in the same solve. Finite amplifier output impedance/current compliance can strongly attenuate the low-ohm speaker; this is not a qualified audio power amplifier. Cone motion feeds back electrically through actual back EMF. No calibrated SPL, speaker efficiency, audio fidelity or successful playback is implied. Source and rail power require the complete graph ledger, not only OUT current.";
        }
        public string Csv()
        {
            string N(double v) => v.ToString("G17",CultureInfo.InvariantCulture);
            var text=new StringBuilder("seconds,step_s,OUT_P_V,amplifier_into_OUT_A,speaker_into_P_A,other_into_terminals_A,KCL_A,position_m,velocity_mps\n");
            foreach(var p in Rows) text.AppendLine(string.Join(",",N(p.Seconds),N(p.Step),N(p.OutputVolts),N(p.OutputAmps),N(p.SpeakerAmps),N(p.OtherAmps),N(p.Kcl),N(p.Position),N(p.Velocity)));
            return text.ToString();
        }
    }
}
