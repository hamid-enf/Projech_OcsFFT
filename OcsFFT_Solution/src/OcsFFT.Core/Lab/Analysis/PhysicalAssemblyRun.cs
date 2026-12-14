using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Threading;
using Enf.OcsFFT.Core.Lab.Domain;

namespace Enf.OcsFFT.Core.Lab.Analysis
{
    public sealed class PhysicalAssemblySnapshot
    {
        private readonly double[] _vector;
        public double Seconds { get; }
        public int NewtonIterations { get; }
        public double ResidualNorm { get; }
        public bool HasIntervalReceipt { get; }
        public IReadOnlyDictionary<string,double> TerminalCurrents { get; }
        public IReadOnlyDictionary<string,AssemblyQuantity> Observations { get; }
        public IReadOnlyDictionary<string,double> NodeVolts { get; }
        public AssemblyMemory NextMemory { get; }
        internal PhysicalAssemblySnapshot(AssemblyUnknownLayout layout,double time,double[] vector,AssemblyMemory memory,AssemblyEvaluation evaluation,int iterations)
        {
            Seconds=time;
            _vector=(double[])vector.Clone();
            NextMemory=memory;
            NewtonIterations=iterations;
            HasIntervalReceipt=evaluation!=null;
            ResidualNorm=evaluation?.Norm()??0;
            NodeVolts=new System.Collections.ObjectModel.ReadOnlyDictionary<string,double>(layout.Document.Nodes.ToDictionary(n=>n.Id,n=>layout.Node(vector,n.Id),StringComparer.Ordinal));
            TerminalCurrents=new System.Collections.ObjectModel.ReadOnlyDictionary<string,double>(evaluation==null?new Dictionary<string,double>():evaluation.Currents.ToDictionary(p=>p.Key,p=>p.Value,StringComparer.Ordinal));
            Observations=new System.Collections.ObjectModel.ReadOnlyDictionary<string,AssemblyQuantity>(evaluation==null?new Dictionary<string,AssemblyQuantity>():evaluation.Observations.ToDictionary(p=>p.Key,p=>p.Value,StringComparer.Ordinal));
        }
        public double State(AssemblyUnknownLayout layout,AssemblyComponent part,string key) => layout.State(_vector,part,key);
        public double Observation(string component,string key,double initialFallback=0) => Observations.TryGetValue(component+"."+key,out var quantity)?quantity.Value:initialFallback;
        internal double[] CopyVector() => (double[])_vector.Clone();
    }
    public sealed class PhysicalAssemblyRun
    {
        public PhysicalAssemblyDocument Document { get; }
        public AssemblyUnknownLayout Layout { get; }
        public double MaximumStep { get; }
        public IReadOnlyList<PhysicalAssemblySnapshot> Samples { get; }
        private PhysicalAssemblyRun(PhysicalAssemblyDocument document,AssemblyUnknownLayout layout,double step,List<PhysicalAssemblySnapshot> samples)
        {
            Document=document;
            Layout=layout;
            MaximumStep=step;
            Samples=samples.AsReadOnly();
        }
        public static PhysicalAssemblyRun Solve(PhysicalAssemblyDocument document,CancellationToken cancellation=default,double? maximumStep=null)
        {
            if(document==null) throw new ArgumentNullException(nameof(document));
            double configured=maximumStep??document.Step;
            if(configured>document.Step) throw new ArgumentException("Retained assembly refinement may only reduce maximum interval.");
            CoupledTimeGrid.RequireRun(configured,document.Duration,32000);
            var layout=new AssemblyUnknownLayout(document);
            double[] previous=layout.Initial();
            var initialMemory=new Dictionary<string,double>(StringComparer.Ordinal);
            foreach(var part in document.Components)
                if(part.Instrumented?.Connector!=null) initialMemory[part.Id+".engaged"]=part.Instrumented.Connector.Engaged(false,part.Drive.Before)?1:0;
            var memory=new AssemblyMemory(initialMemory);
            var samples=new List<PhysicalAssemblySnapshot> {new PhysicalAssemblySnapshot(layout,0,previous,memory,null,0)};
            double time=0;
            while(time<document.Duration)
            {
                cancellation.ThrowIfCancellationRequested();
                if(samples.Count>=40000) throw new InvalidOperationException("Coupled assembly accepted-history budget exhausted; no truncated result returned as complete.");
                var prepared=AssemblyHybridClock.Prepare(layout,time,previous,memory);
                double next=AssemblyHybridClock.Next(layout,time,configured,prepared);
                AssemblyNonlinearResult accepted=null;
                AssemblyInterval interval=null;
                Exception lastFailure=null;
                for(int subdivision=0;subdivision<16;subdivision++)
                {
                    cancellation.ThrowIfCancellationRequested();
                    if(next-time<=CoupledTimeGrid.Resolution(time,document.Duration)) break;
                    interval=new AssemblyInterval(time,next,previous,prepared);
                    try
                    {
                        accepted=AssemblyNonlinearSolve.Solve(layout,interval,cancellation);
                        break;
                    }
                    catch(ArgumentException ex) { lastFailure=ex; }
                    catch(InvalidOperationException ex) { lastFailure=ex; }
                    next=time+(next-time)*.5;
                }
                if(accepted==null) throw new InvalidOperationException("Assembly interval refused at "+N(time)+" s. Subdivision is Newton/domain recovery, not LTE control. "+lastFailure?.Message,lastFailure);
                memory=AssemblyHybridClock.Commit(layout,interval,accepted);
                previous=accepted.Vector;
                time=interval.End;
                samples.Add(new PhysicalAssemblySnapshot(layout,time,previous,memory,accepted.Evaluation,accepted.Iterations));
            }
            return new PhysicalAssemblyRun(document,layout,configured,samples);
        }
        public string Csv()
        {
            var nodes=Document.Nodes.Select(n=>n.Id).ToArray();
            var observations=Samples[1].Observations.Keys.ToArray();
            var terminals=Samples[1].TerminalCurrents.Keys.ToArray();
            var text=new StringBuilder("# Actual arbitrary node graph and simultaneous internal states. Initial row has no interval receipts.\n");
            var header=new List<string> {"time_s","has_interval_receipt","scaled_residual","Newton_iterations"};
            header.AddRange(nodes.Select(n=>"node."+n+" [V]"));
            header.AddRange(terminals.Select(n=>"into-device."+n+" [A]"));
            header.AddRange(observations.Select(k=>k+" ["+Samples[1].Observations[k].Unit+"]"));
            text.AppendLine(string.Join(",",header.Select(Quote)));
            foreach(var sample in Samples)
            {
                var row=new List<string> {N(sample.Seconds),sample.HasIntervalReceipt?"true":"false",N(sample.ResidualNorm),sample.NewtonIterations.ToString(CultureInfo.InvariantCulture)};
                row.AddRange(nodes.Select(n=>N(sample.NodeVolts[n])));
                row.AddRange(terminals.Select(k=>sample.HasIntervalReceipt?N(sample.TerminalCurrents[k]):""));
                row.AddRange(observations.Select(k=>sample.HasIntervalReceipt?N(sample.Observations[k].Value):""));
                text.AppendLine(string.Join(",",row));
            }
            return text.ToString();
        }
        public string Describe()
        {
            var text=new StringBuilder("Arbitrary wired physical assembly: "+Document.Id+"\n");
            text.AppendLine("Components="+Document.Components.Count+"; nodes="+Document.Nodes.Count+"; simultaneous nodal/state unknowns="+Layout.Count+"; accepted endpoints="+Samples.Count);
            text.AppendLine("Finite-difference Jacobian, row/column scaling, pivoted dense correction, domain-bounded damped Newton; backward-Euler storage. No gmin, automatic ground, implicit source resistance or topology repair.");
            text.AppendLine("Configured maximum interval="+N(MaximumStep)+" s. Newton/domain recovery subdivision is NOT local-error control. Hybrid thresholds change NEXT interval; known source/PWM edges split time.");
            text.AppendLine("Initial potentials and state reservoirs are explicit, not a solved DC operating point. Initial CSV receipts are blank. Disconnected islands require a reference path; no automatic reference is invented.");
            text.AppendLine("Terminal currents are positive INTO each physical component. All pins, including reference node connections, are retained. Coordinates/visual wires never create connectivity.");
            foreach(var part in Document.Components)
            {
                text.AppendLine(part.Id+" | "+part.FamilyName+" | "+string.Join(", ",part.PinIds.Select(pin=>pin+" -> "+part.Node(pin))));
                double work=0;
                for(int index=1;index<Samples.Count;index++) work+=(Samples[index].Seconds-Samples[index-1].Seconds)*Samples[index].Observation(part.Id,"terminal-power");
                text.AppendLine("  Accepted interval terminal work="+N(work)+" J; not automatically physical heat.");
            }
            text.AppendLine("Package-backed laws keep their prior educational/non-manufacturer limits. These network stamps are new adapters, not evidence of qualified parts or complete main-document integration.");
            return text.ToString();
        }
        public string Compare(PhysicalAssemblyRun finer)
        {
            if(finer==null||!ReferenceEquals(Document,finer.Document)||finer.MaximumStep>=MaximumStep) throw new ArgumentException("Comparison requires same retained graph/models/initial conditions and a strictly smaller interval.");
            var text=new StringBuilder("Retained arbitrary graph smaller-step comparison. Piecewise-linear sampled histories only; NOT convergence certification.\n");
            foreach(var node in Document.Nodes)
            {
                var a=new CoupledSignalSeries(node.Id,"V",Samples.Select(s=>s.Seconds),Samples.Select(s=>s.NodeVolts[node.Id]));
                var b=new CoupledSignalSeries(node.Id,"V",finer.Samples.Select(s=>s.Seconds),finer.Samples.Select(s=>s.NodeVolts[node.Id]));
                double largest=0;
                foreach(double time in a.Times.Concat(b.Times).Distinct()) largest=Math.Max(largest,Math.Abs(a.RepresentedAt(time)-b.RepresentedAt(time)));
                text.AppendLine(node.Id+": max represented difference="+N(largest)+" V; endpoint difference="+N(Math.Abs(a.Endpoint-b.Endpoint))+" V");
            }
            return text.ToString();
        }
        private static string N(double value) => value.ToString("G17",CultureInfo.InvariantCulture);
        private static string Quote(string value) => "\""+value.Replace("\"","\"\"")+"\"";
    }
}
