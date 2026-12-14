using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using Enf.OcsFFT.Core.Lab.Domain;

namespace Enf.OcsFFT.Core.Lab.Analysis
{
    public sealed class IcCircuitLeadPair
    {
        public string First { get; }
        public string Second { get; }
        public double AxisDistance { get; }
        public double SurfaceGap { get; }
        public IsolatedPackagePoint FirstClosest { get; }
        public IsolatedPackagePoint SecondClosest { get; }
        internal IcCircuitLeadPair(AssemblyAnalogPin a,AssemblyAnalogPin b)
        {
            First=a.Id;
            Second=b.Id;
            var u=Subtract(a.End,a.Anchor);
            var v=Subtract(b.End,b.Anchor);
            var w=Subtract(a.Anchor,b.Anchor);
            double aa=Dot(u,u),bb=Dot(u,v),cc=Dot(v,v),dd=Dot(u,w),ee=Dot(v,w);
            double denominator=aa*cc-bb*bb;
            double sN,sD=denominator,tN,tD=denominator;
            double tolerance=1e-14*aa*cc;
            if(denominator<=tolerance)
            {
                sN=0;
                sD=1;
                tN=ee;
                tD=cc;
            }
            else
            {
                sN=bb*ee-cc*dd;
                tN=aa*ee-bb*dd;
                if(sN<0) {sN=0;tN=ee;tD=cc;}
                else if(sN>sD) {sN=sD;tN=ee+bb;tD=cc;}
            }
            if(tN<0)
            {
                tN=0;
                if(-dd<0) sN=0;
                else if(-dd>aa) sN=sD;
                else {sN=-dd;sD=aa;}
            }
            else if(tN>tD)
            {
                tN=tD;
                if(-dd+bb<0) sN=0;
                else if(-dd+bb>aa) sN=sD;
                else {sN=-dd+bb;sD=aa;}
            }
            double s=sD==0?0:sN/sD,t=tD==0?0:tN/tD;
            s=Math.Clamp(s,0,1);
            t=Math.Clamp(t,0,1);
            FirstClosest=new IsolatedPackagePoint(a.Anchor.X+s*u.X,a.Anchor.Y+s*u.Y,a.Anchor.Z+s*u.Z);
            SecondClosest=new IsolatedPackagePoint(b.Anchor.X+t*v.X,b.Anchor.Y+t*v.Y,b.Anchor.Z+t*v.Z);
            var difference=Subtract(FirstClosest,SecondClosest);
            AxisDistance=Math.Sqrt(Dot(difference,difference));
            SurfaceGap=AxisDistance-a.Radius-b.Radius;
        }
        private static (double X,double Y,double Z) Subtract(IsolatedPackagePoint a,IsolatedPackagePoint b) => (a.X-b.X,a.Y-b.Y,a.Z-b.Z);
        private static double Dot((double X,double Y,double Z) a,(double X,double Y,double Z) b) => a.X*b.X+a.Y*b.Y+a.Z*b.Z;
    }
    public sealed class IcCircuitLeadGeometry
    {
        public IReadOnlyList<IcCircuitLeadPair> Pairs { get; }
        public double MinimumGap => Pairs.Min(p=>p.SurfaceGap);
        public double TotalLeadVolume { get; }
        public double TotalLeadArea { get; }
        public IcCircuitLeadGeometry(AssemblyAnalogEnvelope package)
        {
            if(package==null) throw new ArgumentNullException(nameof(package));
            var pairs=new List<IcCircuitLeadPair>();
            double volume=0,area=0;
            for(int i=0;i<package.Pins.Count;i++)
            {
                var pin=package.Pins[i];
                double dx=pin.End.X-pin.Anchor.X,dy=pin.End.Y-pin.Anchor.Y,dz=pin.End.Z-pin.Anchor.Z;
                double length=Math.Sqrt(dx*dx+dy*dy+dz*dz);
                volume+=Math.PI*pin.Radius*pin.Radius*length;
                area+=2*Math.PI*pin.Radius*length+2*Math.PI*pin.Radius*pin.Radius;
                for(int j=i+1;j<package.Pins.Count;j++) pairs.Add(new IcCircuitLeadPair(pin,package.Pins[j]));
            }
            Pairs=pairs.OrderBy(p=>p.SurfaceGap).ToList().AsReadOnly();
            TotalLeadVolume=volume;
            TotalLeadArea=area;
        }
        public string Describe()
        {
            string N(double value) => value.ToString("G17",CultureInfo.InvariantCulture);
            var text=new StringBuilder("Actual fixed package swept-segment lead geometry\n");
            text.AppendLine("Minimum finite-segment capsule gap "+N(MinimumGap)+" m; cylindrical lead volume sum "+N(TotalLeadVolume)+" m^3; capped-cylinder area sum "+N(TotalLeadArea)+" m^2");
            foreach(var pair in Pairs) text.AppendLine(pair.First+" / "+pair.Second+" | axis distance "+N(pair.AxisDistance)+" m | capsule gap "+N(pair.SurfaceGap)+" m");
            text.AppendLine("The full finite lead axes, not just exposed endpoints, enter closest-point distance. Radius subtraction uses conservative capsules (spherical segment caps), while volume/area sums use flat-ended cylinders. Negative gap is geometric overlap of this approximation, not electrical short proof. Body intersections, bent-lead metallurgy, solder meniscus, board pad clearances, dielectric withstand and swept assembly motion are not solved. Geometry remains independent of electrical coefficients; no resistance or thermal conductivity is inferred from material text.");
            return text.ToString();
        }
        public string Csv()
        {
            string N(double value) => value.ToString("G17",CultureInfo.InvariantCulture);
            var text=new StringBuilder("first,second,axis_distance_m,capsule_gap_m,first_x_m,first_y_m,first_z_m,second_x_m,second_y_m,second_z_m\n");
            foreach(var p in Pairs) text.AppendLine(string.Join(",",p.First,p.Second,N(p.AxisDistance),N(p.SurfaceGap),N(p.FirstClosest.X),N(p.FirstClosest.Y),N(p.FirstClosest.Z),N(p.SecondClosest.X),N(p.SecondClosest.Y),N(p.SecondClosest.Z)));
            return text.ToString();
        }
    }
}
