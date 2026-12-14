using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using Enf.OcsFFT.Core.Lab.Domain;

namespace Enf.OcsFFT.Core.Lab.Analysis
{
    public sealed class ProjectPhysicalSample
    {
        public double Seconds { get; }
        public bool HasInterval { get; }
        public IReadOnlyDictionary<NetId,double> NodeVolts { get; }
        public IReadOnlyDictionary<PinId,double> TerminalCurrents { get; }
        internal ProjectPhysicalSample(PhysicalAssemblySnapshot snapshot,ProjectPhysicalCompilation compiled)
        {
            Seconds=snapshot.Seconds;
            HasInterval=snapshot.HasIntervalReceipt;
            NodeVolts=new System.Collections.ObjectModel.ReadOnlyDictionary<NetId,double>(snapshot.NodeVolts.ToDictionary(p=>compiled.NodeOwners[p.Key],p=>p.Value));
            TerminalCurrents=new System.Collections.ObjectModel.ReadOnlyDictionary<PinId,double>(snapshot.TerminalCurrents.ToDictionary(p=>compiled.TerminalOwners[p.Key],p=>p.Value));
        }
    }
    public sealed class ProjectPhysicalRun
    {
        public ProjectPhysicalCompilation Compilation { get; }
        public PhysicalAssemblyRun Run { get; }
        public IReadOnlyList<ProjectPhysicalSample> Samples { get; }
        public string DocumentFingerprint { get; }
        public bool IsComplete => Run.IsComplete;
        internal ProjectPhysicalRun(ProjectPhysicalCompilation compilation,PhysicalAssemblyRun run,string fingerprint)
        {
            Compilation=compilation;
            Run=run;
            DocumentFingerprint=fingerprint;
            Samples=Array.AsReadOnly(run.Samples.Select(sample=>new ProjectPhysicalSample(sample,compilation)).ToArray());
        }
        public static string Fingerprint(LabProject project)
        {
            if(project==null) throw new ArgumentNullException(nameof(project));
            return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(project.ToJson())));
        }
        public bool Matches(LabProject project) => string.Equals(DocumentFingerprint,Fingerprint(project),StringComparison.Ordinal);
        public static ProjectPhysicalRun Solve(LabProject project,CancellationToken cancellation=default,double? maximumStep=null)
        {
            var snapshot=Enf.OcsFFT.Core.Lab.Editing.ProjectPhysicalEdits.Copy(project);
            string fingerprint=Fingerprint(snapshot);
            var compilation=ProjectPhysicalCompiler.Compile(snapshot);
            var result=PhysicalAssemblyRun.Solve(compilation.RequireAssembly(),cancellation,maximumStep);
            return new ProjectPhysicalRun(compilation,result,fingerprint);
        }
        public double Node(int sample,NetId id)
        {
            if(sample<0||sample>=Samples.Count) throw new ArgumentOutOfRangeException(nameof(sample));
            return Samples[sample].NodeVolts.TryGetValue(id,out double value)?value:throw new ArgumentException("Net has no compiled physical sample: "+id);
        }
        public double PinCurrent(int sample,PinId pin)
        {
            if(sample<0||sample>=Samples.Count) throw new ArgumentOutOfRangeException(nameof(sample));
            if(!Samples[sample].HasInterval) throw new InvalidOperationException("Initial conditions have no accepted interval current receipt.");
            return Samples[sample].TerminalCurrents.TryGetValue(pin,out double value)?value:throw new ArgumentException("Pin has no compiled physical current: "+pin);
        }
        public double Differential(int sample,NetId positive,NetId negative) => Node(sample,positive)-Node(sample,negative);
        public string ComponentKey(ComponentInstanceId main)
        {
            foreach(var pair in Compilation.ComponentOwners) if(pair.Value==main) return pair.Key;
            throw new ArgumentException("Main component has no physical solver identity: "+main);
        }
        public string Csv()
        {
            var text=new StringBuilder("# Actual main nets and component pins plus explicitly labelled $physical.infrastructure NET interface currents; initial currents blank; derived copper/bench loading retained\n");
            var nodes=Compilation.NodeOwners.OrderBy(p=>p.Value.Value,StringComparer.Ordinal).ToArray();
            var pins=Compilation.TerminalOwners.OrderBy(p=>p.Value.ToString(),StringComparer.Ordinal).ToArray();
            text.Append("time_s,has_interval");
            foreach(var pair in nodes) text.Append(',').Append(Q("node."+pair.Value.Value+"_V"));
            foreach(var pair in pins) text.Append(',').Append(Q("into-device."+pair.Value+"_A"));
            text.AppendLine();
            foreach(var sample in Samples)
            {
                text.Append(N(sample.Seconds)).Append(',').Append(sample.HasInterval?"true":"false");
                foreach(var pair in nodes) text.Append(',').Append(N(sample.NodeVolts[pair.Value]));
                foreach(var pair in pins) text.Append(',').Append(sample.HasInterval?N(sample.TerminalCurrents[pair.Value]):"");
                text.AppendLine();
            }
            return text.ToString();
        }
        public string Describe()
        {
            var text=new StringBuilder(IsComplete?"COMPLETE prescribed physical record\n":"ACCEPTED PREFIX ONLY — not a complete prescribed record\n");
            text.Append(Compilation.Describe());
            foreach(var part in Run.Document.Components.Where(c=>c.Infrastructure!=null)) text.AppendLine(part.Infrastructure.Description);
            text.AppendLine(Run.Describe());
            text.AppendLine(AssemblyAnalogReceipts.Describe(Run));
            text.Append("Document SHA-256: ").AppendLine(DocumentFingerprint);
            text.AppendLine("These receipts refer to this immutable main-project snapshot. Changing any document field invalidates publication; initial data is not an accepted operating point.");
            return text.ToString();
        }
        private static string Q(string value) => "\""+value.Replace("\"","\"\"")+"\"";
        private static string N(double value) => value.ToString("G17",CultureInfo.InvariantCulture);
    }
}
