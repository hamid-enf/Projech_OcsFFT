using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using Enf.OcsFFT.Core.Lab.Domain;

namespace Enf.OcsFFT.Core.Lab.Analysis
{
    public sealed class PowerStageLeadDistance
    {
        public string FirstComponent { get; }
        public string FirstPin { get; }
        public string FirstNode { get; }
        public string SecondComponent { get; }
        public string SecondPin { get; }
        public string SecondNode { get; }
        public double SurfaceDistance { get; }
        public double? ActualPotentialDifference { get; }
        public bool BelowRequested { get; }
        internal PowerStageLeadDistance(string first,string pin,string node,string second,string otherPin,string otherNode,double distance,double? volts,double requested)
        {
            FirstComponent=first;
            FirstPin=pin;
            FirstNode=node;
            SecondComponent=second;
            SecondPin=otherPin;
            SecondNode=otherNode;
            SurfaceDistance=distance;
            ActualPotentialDifference=volts;
            BelowRequested=distance<requested;
        }
    }
    public sealed class PowerStagePlacementReview
    {
        public IReadOnlyList<PowerStageLeadDistance> Distances { get; }
        public double RequestedDistance { get; }
        public int BelowRequestedCount { get; }
        public int OverlappingBodyBoxes { get; }
        private sealed class Lead
        {
            public AssemblyComponent Part { get; set; }
            public string Pin { get; set; }
            public string Node { get; set; }
            public IsolatedPackagePoint Point { get; set; }
            public double Radius { get; set; }
        }
        public PowerStagePlacementReview(PhysicalAssemblyDocument document,PhysicalAssemblySnapshot sample,double requestedDistance)
        {
            if(document==null||!double.IsFinite(requestedDistance)||requestedDistance<0||requestedDistance>.1)
                throw new ArgumentException("Retained physical graph and explicit nonnegative geometric comparison distance required.");
            var leads=new List<Lead>();
            if(document.Components.Any(p=>!p.Primitive.HasValue&&p.Analog==null))
                throw new ArgumentException("This endpoint-radius audit supports retained analog packages and the explicitly rendered primitive lead radius only; no radius is guessed for other families.");
            foreach(var part in document.Components)
                foreach(string pin in part.PinIds)
                {
                    var local=part.LocalEnd(pin);
                    double radius=part.Analog?.Package.Pins.Single(p=>p.Id==pin).Radius??.00025;
                    leads.Add(new Lead {Part=part,Pin=pin,Node=part.Node(pin),Point=part.Pose.Apply(local.X,local.Y,local.Z),Radius=radius});
                }
            if(leads.Count>512) throw new ArgumentException("Bounded explicit 512-lead geometric review supported.");
            var pairs=new List<PowerStageLeadDistance>();
            for(int first=0;first<leads.Count;first++)
                for(int second=first+1;second<leads.Count;second++)
                {
                    var a=leads[first];
                    var b=leads[second];
                    if(a.Node==b.Node) continue;
                    double dx=a.Point.X-b.Point.X,dy=a.Point.Y-b.Point.Y,dz=a.Point.Z-b.Point.Z;
                    double distance=Math.Sqrt(dx*dx+dy*dy+dz*dz)-a.Radius-b.Radius;
                    double? voltage=sample==null?null:sample.NodeVolts[a.Node]-sample.NodeVolts[b.Node];
                    pairs.Add(new PowerStageLeadDistance(a.Part.Id,a.Pin,a.Node,b.Part.Id,b.Pin,b.Node,distance,voltage,requestedDistance));
                }
            int overlap=0;
            var parts=document.Components.ToArray();
            for(int first=0;first<parts.Length;first++)
                for(int second=first+1;second<parts.Length;second++)
                {
                    var a=parts[first];
                    var b=parts[second];
                    double ar=a.Span*.5,br=b.Span*.5;
                    bool xy=Math.Abs(a.Pose.X-b.Pose.X)<ar+br&&Math.Abs(a.Pose.Y-b.Pose.Y)<ar+br;
                    bool z=Math.Abs(a.Pose.Z-b.Pose.Z)<((a.Analog?.Package.Height??a.Height)+(b.Analog?.Package.Height??b.Height))*.5;
                    if(xy&&z) overlap++;
                }
            Distances=Array.AsReadOnly(pairs.OrderBy(p=>p.SurfaceDistance).ToArray());
            RequestedDistance=requestedDistance;
            BelowRequestedCount=pairs.Count(p=>p.BelowRequested);
            OverlappingBodyBoxes=overlap;
        }
        public string Describe()
        {
            string N(double value) => value.ToString("G17",CultureInfo.InvariantCulture);
            var text=new StringBuilder("Retained lead endpoint geometry / explicit comparison only\n");
            text.AppendLine("Requested surface-distance comparison = "+N(RequestedDistance)+" m; different-net pairs below it = "+BelowRequestedCount);
            text.AppendLine("Conservative span-box overlap candidates = "+OverlappingBodyBoxes+"; boxes are not exact collision meshes.");
            foreach(var p in Distances.Take(30))
                text.AppendLine(p.FirstComponent+":"+p.FirstPin+" ["+p.FirstNode+"] ↔ "+p.SecondComponent+":"+p.SecondPin+" ["+p.SecondNode+"]: endpoint surface separation="+N(p.SurfaceDistance)+" m; actual signed potential difference="+(p.ActualPotentialDifference.HasValue?N(p.ActualPotentialDifference.Value)+" V":"unavailable"));
            text.AppendLine("Only terminal endpoint spheres and conservative package span boxes are compared. This does not include routed wire insulation, whole lead segments, creepage along surfaces, PCB slots, pollution/material group, altitude, impulse class, dielectric breakdown or certified clearance. The requested distance is a user comparison, not a voltage-derived safety rule. Coordinates never create electrical joins.");
            return text.ToString();
        }
        public string Csv()
        {
            string N(double value) => value.ToString("G17",CultureInfo.InvariantCulture);
            var text=new StringBuilder("first_component,first_pin,first_node,second_component,second_pin,second_node,endpoint_surface_m,actual_delta_V,requested_m,below_requested\n");
            foreach(var p in Distances)
                text.AppendLine(string.Join(",",InstrumentationComplexSystem.Quote(p.FirstComponent),p.FirstPin,InstrumentationComplexSystem.Quote(p.FirstNode),InstrumentationComplexSystem.Quote(p.SecondComponent),p.SecondPin,InstrumentationComplexSystem.Quote(p.SecondNode),N(p.SurfaceDistance),p.ActualPotentialDifference.HasValue?N(p.ActualPotentialDifference.Value):"",N(RequestedDistance),p.BelowRequested?"true":"false"));
            return text.ToString();
        }
    }
}
