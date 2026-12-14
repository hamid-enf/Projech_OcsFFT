using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using Enf.OcsFFT.Core.Lab.Domain;

namespace Enf.OcsFFT.Core.Lab.Analysis
{
    public sealed class PumpLeadSeparation
    {
        public string First { get; }
        public string Second { get; }
        public double AnchorDistance { get; }
        public double EndpointDistance { get; }
        public double EndpointSurfaceGap { get; }
        public bool SharedElectricalNode { get; }
        internal PumpLeadSeparation(AssemblyComponent part,AssemblyAnalogPin first,AssemblyAnalogPin second)
        {
            double D(IsolatedPackagePoint a,IsolatedPackagePoint b) => Math.Sqrt((a.X-b.X)*(a.X-b.X)+(a.Y-b.Y)*(a.Y-b.Y)+(a.Z-b.Z)*(a.Z-b.Z));
            First=first.Id;
            Second=second.Id;
            AnchorDistance=D(first.Anchor,second.Anchor);
            EndpointDistance=D(first.End,second.End);
            EndpointSurfaceGap=EndpointDistance-first.Radius-second.Radius;
            SharedElectricalNode=part.Node(First)==part.Node(Second);
        }
    }
    public sealed class ChargePumpPackageReview
    {
        public string Component { get; }
        public IReadOnlyList<PumpLeadSeparation> Pairs { get; }
        public double MinimumEndpointSurfaceGap { get; }
        public int NonpositiveEndpointGapCount { get; }
        public int RemoteAnchorCount { get; }
        public ChargePumpPackageReview(PhysicalAssemblyDocument graph,string component)
        {
            if(graph==null) throw new ArgumentNullException(nameof(graph));
            var part=graph.Components.Single(p=>p.Id==component);
            var model=part.Analog?.ChargePump??throw new ArgumentException("Actual autonomous pump independent package required.");
            var package=part.Analog.Package;
            package.RequirePins(Enf.OcsFFT.Core.Lab.IntegratedCircuits.ChargePumpModel.Pins);
            var pairs=new List<PumpLeadSeparation>();
            for(int i=0;i<package.Pins.Count;i++)
                for(int j=i+1;j<package.Pins.Count;j++)
                    pairs.Add(new PumpLeadSeparation(part,package.Pins[i],package.Pins[j]));
            Component=component;
            Pairs=pairs.AsReadOnly();
            MinimumEndpointSurfaceGap=pairs.Min(p=>p.EndpointSurfaceGap);
            NonpositiveEndpointGapCount=pairs.Count(p=>p.EndpointSurfaceGap<=0);
            RemoteAnchorCount=package.Pins.Count(pin=>Math.Abs(pin.Anchor.X)>package.Length*.5+pin.Radius||
                Math.Abs(pin.Anchor.Y)>package.Width*.5+pin.Radius||Math.Abs(pin.Anchor.Z)>package.Height*.5+pin.Radius);
        }
        public string Describe()
        {
            string N(double value) => value.ToString("G17",CultureInfo.InvariantCulture);
            var text=new StringBuilder(Component+" actual fixed package independent endpoint geometry review\n");
            text.AppendLine("Minimum declared endpoint surface spacing "+N(MinimumEndpointSurfaceGap)+" m; nonpositive endpoint gaps "+NonpositiveEndpointGapCount+"; remote body anchors "+RemoteAnchorCount);
            foreach(var p in Pairs)
                text.AppendLine(p.First+" / "+p.Second+" | anchor distance "+N(p.AnchorDistance)+" m | endpoint center distance "+N(p.EndpointDistance)+" m | endpoint surface gap "+N(p.EndpointSurfaceGap)+" m | same actual electrical node "+p.SharedElectricalNode);
            text.AppendLine("Distances describe the independently retained educational fixed lead endpoints/radii. They are NOT full lead-segment or mesh collision distances, creepage along insulation, clearance through air, PCB assembly spacing, package tolerances, isolation/voltage rating or manufacturer numbered-pin CAD certification. Two leads on the same node do not become one physical pin. Positive endpoint gaps cannot establish collision-free complete leads, and negative geometric spacing does not silently short actual graph nodes. No electrical coefficient is inferred from this geometry.");
            return text.ToString();
        }
        public string Csv()
        {
            string N(double value) => value.ToString("G17",CultureInfo.InvariantCulture);
            var text=new StringBuilder("component,first_pin,second_pin,anchor_distance_m,endpoint_distance_m,endpoint_surface_gap_m,same_electrical_node\n");
            foreach(var p in Pairs)
                text.AppendLine(string.Join(",",InstrumentationComplexSystem.Quote(Component),p.First,p.Second,N(p.AnchorDistance),N(p.EndpointDistance),N(p.EndpointSurfaceGap),p.SharedElectricalNode?"true":"false"));
            return text.ToString();
        }
    }
}
