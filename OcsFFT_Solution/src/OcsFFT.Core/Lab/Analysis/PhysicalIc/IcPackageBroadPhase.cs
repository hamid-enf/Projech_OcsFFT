using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using Enf.OcsFFT.Core.Lab.Domain;

namespace Enf.OcsFFT.Core.Lab.Analysis
{
    public sealed class IcPackageBroadPair
    {
        public string First { get; }
        public string Second { get; }
        public bool BoundsOverlap { get; }
        public double SeparationLowerBound { get; }
        internal IcPackageBroadPair(string first,string second,IcPackageFrame a,IcPackageFrame b,double margin)
        {
            First=first;
            Second=second;
            BoundsOverlap=a.BoundsOverlap(b,margin);
            double dx=Math.Max(0,Math.Max(a.MinimumX-b.MaximumX,b.MinimumX-a.MaximumX));
            double dy=Math.Max(0,Math.Max(a.MinimumY-b.MaximumY,b.MinimumY-a.MaximumY));
            double dz=Math.Max(0,Math.Max(a.MinimumZ-b.MaximumZ,b.MinimumZ-a.MaximumZ));
            SeparationLowerBound=Math.Sqrt(dx*dx+dy*dy+dz*dz);
        }
    }
    public sealed class IcPackageBroadPhase
    {
        public IReadOnlyList<IcPackageBroadPair> Pairs { get; }
        public double Margin { get; }
        public IcPackageBroadPhase(PhysicalAssemblyDocument document,double margin=0)
        {
            if(document==null||!double.IsFinite(margin)||margin<0||margin>.1) throw new ArgumentException("Actual assembly and bounded explicit nonnegative geometric margin required.");
            var parts=document.Components.Where(p=>p.Analog?.Package!=null).ToArray();
            var frames=parts.ToDictionary(p=>p.Id,p=>new IcPackageFrame(p),StringComparer.Ordinal);
            var pairs=new List<IcPackageBroadPair>();
            for(int i=0;i<parts.Length;i++)
                for(int j=i+1;j<parts.Length;j++) pairs.Add(new IcPackageBroadPair(parts[i].Id,parts[j].Id,frames[parts[i].Id],frames[parts[j].Id],margin));
            Pairs=pairs.OrderBy(p=>p.SeparationLowerBound).ToList().AsReadOnly();
            Margin=margin;
        }
        public string Describe()
        {
            string N(double value) => value.ToString("G17",CultureInfo.InvariantCulture);
            var text=new StringBuilder("Actual posed analog-package broad-phase proximity\n");
            text.AppendLine("Uniform one-gap margin "+N(Margin)+" m; pairs "+Pairs.Count+"; potentially overlapping expanded bounds "+Pairs.Count(p=>p.BoundsOverlap));
            foreach(var p in Pairs) text.AppendLine(p.First+" / "+p.Second+" | potential AABB overlap "+p.BoundsOverlap+" | original-box distance lower bound "+N(p.SeparationLowerBound)+" m");
            text.AppendLine("Only components with retained independent analog packages are included; primitive body geometries and wires are excluded and must not be reported clear. Positive AABB separation is a conservative lower bound on physical shape separation. Overlap indicates possible proximity, not solid intersection or an electrical connection. Margin is a single gap expansion, not twice the requested value. No solver topology, material property or geometric placement is changed. This is not manufacturing/creepage/thermal-spacing certification.");
            return text.ToString();
        }
        public string Csv()
        {
            string N(double value) => value.ToString("G17",CultureInfo.InvariantCulture);
            var text=new StringBuilder("first_component,second_component,potential_expanded_AABB_overlap,original_AABB_distance_lower_bound_m\n");
            foreach(var p in Pairs) text.AppendLine(string.Join(",",p.First,p.Second,p.BoundsOverlap?"1":"0",N(p.SeparationLowerBound)));
            return text.ToString();
        }
    }
}
