using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using Enf.OcsFFT.Core.Lab.Domain;

namespace Enf.OcsFFT.Core.Lab.Analysis
{
    public sealed class ElectrochemicalCellLeadGeometry
    {
        public string Pin { get; }
        public double SegmentLength { get; }
        public double Radius { get; }
        public double CylinderVolume => Math.PI*Radius*Radius*SegmentLength;
        public double ExposedSideArea => 2*Math.PI*Radius*SegmentLength;
        public double AnchorEnvelopeExcess { get; }
        public double EndpointEnvelopeExcess { get; }
        internal ElectrochemicalCellLeadGeometry(AssemblyAnalogPin pin,AssemblyAnalogEnvelope body)
        {
            Pin=pin.Id;
            Radius=pin.Radius;
            double dx=pin.End.X-pin.Anchor.X,dy=pin.End.Y-pin.Anchor.Y,dz=pin.End.Z-pin.Anchor.Z;
            SegmentLength=Math.Sqrt(dx*dx+dy*dy+dz*dz);
            double Excess(IsolatedPackagePoint p) => Math.Max(Math.Abs(p.X)-body.Length*.5,Math.Max(Math.Abs(p.Y)-body.Width*.5,Math.Abs(p.Z)-body.Height*.5));
            AnchorEnvelopeExcess=Excess(pin.Anchor);
            EndpointEnvelopeExcess=Excess(pin.End);
        }
    }
    public sealed class ElectrochemicalCellGeometryReview
    {
        public string Component { get; }
        public double BodyVolume { get; }
        public double BodyArea { get; }
        public double BodyLength { get; }
        public double BodyWidth { get; }
        public double BodyHeight { get; }
        public IReadOnlyList<ElectrochemicalCellLeadGeometry> Leads { get; }
        public double SegmentDistance { get; }
        public double SweptSurfaceGap { get; }
        public ElectrochemicalCellGeometryReview(PhysicalAssemblyDocument document,string component)
        {
            if(document==null) throw new ArgumentNullException(nameof(document));
            var part=document.Components.Single(p=>p.Id==component);
            if(part.Analog?.ElectrochemicalCell==null) throw new ArgumentException("Independent prismatic two-tab electrochemical-cell geometry required.");
            var p=part.Analog.Package;
            Component=component;
            BodyLength=p.Length;
            BodyWidth=p.Width;
            BodyHeight=p.Height;
            BodyVolume=p.Length*p.Width*p.Height;
            BodyArea=2*(p.Length*p.Width+p.Width*p.Height+p.Length*p.Height);
            Leads=Array.AsReadOnly(p.Pins.Select(pin=>new ElectrochemicalCellLeadGeometry(pin,p)).ToArray());
            var first=p.Pins.Single(pin=>pin.Id=="P");
            var second=p.Pins.Single(pin=>pin.Id=="N");
            SegmentDistance=Distance(first.Anchor,first.End,second.Anchor,second.End);
            SweptSurfaceGap=SegmentDistance-first.Radius-second.Radius;
        }
        private static double Distance(IsolatedPackagePoint a,IsolatedPackagePoint b,IsolatedPackagePoint c,IsolatedPackagePoint d)
        {
            double ux=b.X-a.X,uy=b.Y-a.Y,uz=b.Z-a.Z;
            double vx=d.X-c.X,vy=d.Y-c.Y,vz=d.Z-c.Z;
            double wx=a.X-c.X,wy=a.Y-c.Y,wz=a.Z-c.Z;
            double aa=ux*ux+uy*uy+uz*uz,bb=ux*vx+uy*vy+uz*vz,cc=vx*vx+vy*vy+vz*vz;
            double dd=ux*wx+uy*wy+uz*wz,ee=vx*wx+vy*wy+vz*wz;
            if(aa<=0||cc<=0) throw new ArgumentException("Nonzero exact retained lead segments required.");
            double D(double s,double t)
            {
                double x=wx+s*ux-t*vx,y=wy+s*uy-t*vy,z=wz+s*uz-t*vz;
                return Math.Sqrt(x*x+y*y+z*z);
            }
            double minimum=Math.Min(Math.Min(D(0,Math.Clamp(ee/cc,0,1)),D(1,Math.Clamp((ee+bb)/cc,0,1))),Math.Min(D(Math.Clamp(-dd/aa,0,1),0),D(Math.Clamp((bb-dd)/aa,0,1),1)));
            double determinant=aa*cc-bb*bb;
            if(determinant>aa*cc*1e-14)
            {
                double s=(bb*ee-cc*dd)/determinant,t=(aa*ee-bb*dd)/determinant;
                if(s>=0&&s<=1&&t>=0&&t<=1) minimum=Math.Min(minimum,D(s,t));
            }
            return minimum;
        }
        public string Describe()
        {
            string N(double v) => v.ToString("G17",CultureInfo.InvariantCulture);
            var text=new StringBuilder(Component+" independent fixed physical envelope / swept-lead geometry\n");
            text.AppendLine("Body L/W/H "+N(BodyLength)+" / "+N(BodyWidth)+" / "+N(BodyHeight)+" m; bounding-box volume "+N(BodyVolume)+" m³; area "+N(BodyArea)+" m²");
            foreach(var pin in Leads) text.AppendLine(pin.Pin+": segment "+N(pin.SegmentLength)+" m; radius "+N(pin.Radius)+" m; cylinder volume "+N(pin.CylinderVolume)+" m³; exposed side "+N(pin.ExposedSideArea)+" m²; anchor/endpoint box excess "+N(pin.AnchorEnvelopeExcess)+" / "+N(pin.EndpointEnvelopeExcess)+" m");
            text.AppendLine("Minimum finite centerline-segment separation "+N(SegmentDistance)+" m; capsule surface gap "+N(SweptSurfaceGap)+" m");
            text.AppendLine("Uses interior segment stationary point and all endpoint-to-segment candidates; almost-parallel handling falls back to boundary candidates. Capsule clearance includes hemispherical lead ends and is conservative relative to flat-capped cylinders. This does not resolve body/lead collision, solder, creepage, dielectric insulation, commercial footprint or manufacturing tolerance. Envelope size and explanatory die section never derive electrical resistance, capacitance, electrode area or thermal conductance.");
            return text.ToString();
        }
        public string Csv()
        {
            string N(double v) => v.ToString("G17",CultureInfo.InvariantCulture);
            var text=new StringBuilder("pin,segment_m,radius_m,cylinder_volume_m3,side_area_m2,anchor_box_excess_m,endpoint_box_excess_m\n");
            foreach(var p in Leads) text.AppendLine(string.Join(",",p.Pin,N(p.SegmentLength),N(p.Radius),N(p.CylinderVolume),N(p.ExposedSideArea),N(p.AnchorEnvelopeExcess),N(p.EndpointEnvelopeExcess)));
            return text.ToString();
        }
    }
}
