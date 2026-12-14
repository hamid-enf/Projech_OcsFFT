using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using Enf.OcsFFT.Core.Lab.Domain;

namespace Enf.OcsFFT.Core.Lab.Analysis
{
    public sealed class IcPackageWorldPin
    {
        public string Pin { get; }
        public IsolatedPackagePoint Anchor { get; }
        public IsolatedPackagePoint End { get; }
        public double Radius { get; }
        internal IcPackageWorldPin(AssemblyAnalogPin pin,AssemblyPose pose)
        {
            Pin=pin.Id;
            Anchor=pose.Apply(pin.Anchor.X,pin.Anchor.Y,pin.Anchor.Z);
            End=pose.Apply(pin.End.X,pin.End.Y,pin.End.Z);
            Radius=pin.Radius;
        }
    }
    public sealed class IcPackageFrame
    {
        public IReadOnlyList<IcPackageWorldPin> Pins { get; }
        public IReadOnlyList<IsolatedPackagePoint> BodyCorners { get; }
        public double MinimumX { get; }
        public double MaximumX { get; }
        public double MinimumY { get; }
        public double MaximumY { get; }
        public double MinimumZ { get; }
        public double MaximumZ { get; }
        public IcPackageFrame(AssemblyComponent part)
        {
            var package=part?.Analog?.Package??throw new ArgumentException("Actual retained analog package required.");
            Pins=Array.AsReadOnly(package.Pins.Select(p=>new IcPackageWorldPin(p,part.Pose)).ToArray());
            var corners=new List<IsolatedPackagePoint>();
            foreach(int sx in new[] {-1,1})
                foreach(int sy in new[] {-1,1})
                    foreach(int sz in new[] {-1,1}) corners.Add(part.Pose.Apply(sx*package.Length*.5,sy*package.Width*.5,sz*package.Height*.5));
            BodyCorners=corners.AsReadOnly();
            MinimumX=Math.Min(corners.Min(p=>p.X),Pins.Min(p=>Math.Min(p.Anchor.X,p.End.X)-p.Radius));
            MaximumX=Math.Max(corners.Max(p=>p.X),Pins.Max(p=>Math.Max(p.Anchor.X,p.End.X)+p.Radius));
            MinimumY=Math.Min(corners.Min(p=>p.Y),Pins.Min(p=>Math.Min(p.Anchor.Y,p.End.Y)-p.Radius));
            MaximumY=Math.Max(corners.Max(p=>p.Y),Pins.Max(p=>Math.Max(p.Anchor.Y,p.End.Y)+p.Radius));
            MinimumZ=Math.Min(corners.Min(p=>p.Z),Pins.Min(p=>Math.Min(p.Anchor.Z,p.End.Z)-p.Radius));
            MaximumZ=Math.Max(corners.Max(p=>p.Z),Pins.Max(p=>Math.Max(p.Anchor.Z,p.End.Z)+p.Radius));
        }
        public bool BoundsOverlap(IcPackageFrame other,double margin=0)
        {
            if(other==null||!double.IsFinite(margin)||margin<0) throw new ArgumentException("Actual second package frame and finite nonnegative clearance margin required.");
            return MinimumX<=other.MaximumX+margin&&MaximumX+margin>=other.MinimumX&&MinimumY<=other.MaximumY+margin&&MaximumY+margin>=other.MinimumY&&MinimumZ<=other.MaximumZ+margin&&MaximumZ+margin>=other.MinimumZ;
        }
        public string Describe()
        {
            string N(double value) => value.ToString("G17",CultureInfo.InvariantCulture);
            var text=new StringBuilder("Actual rigid-pose package world coordinates\n");
            text.AppendLine("Conservative axis-aligned bounds X ["+N(MinimumX)+", "+N(MaximumX)+"] Y ["+N(MinimumY)+", "+N(MaximumY)+"] Z ["+N(MinimumZ)+", "+N(MaximumZ)+"] m");
            foreach(var pin in Pins) text.AppendLine(pin.Pin+" | anchor "+N(pin.Anchor.X)+", "+N(pin.Anchor.Y)+", "+N(pin.Anchor.Z)+" | exposed "+N(pin.End.X)+", "+N(pin.End.Y)+", "+N(pin.End.Z)+" m");
            text.AppendLine("The retained yaw and translation are applied once to package-local coordinates. Lead radii are unchanged by rigid pose. Bounds conservatively enclose body corners and lead capsules; overlapping AABBs are a broad-phase possibility, not proof of solid collision. Pose changes do not change graph node identities, resistor values or capacitances. No board coordinate transform or automatically guessed connection is inserted.");
            return text.ToString();
        }
        public string Csv()
        {
            string N(double value) => value.ToString("G17",CultureInfo.InvariantCulture);
            var text=new StringBuilder("pin,anchor_x_m,anchor_y_m,anchor_z_m,end_x_m,end_y_m,end_z_m,radius_m\n");
            foreach(var p in Pins) text.AppendLine(string.Join(",",p.Pin,N(p.Anchor.X),N(p.Anchor.Y),N(p.Anchor.Z),N(p.End.X),N(p.End.Y),N(p.End.Z),N(p.Radius)));
            return text.ToString();
        }
    }
}
