using System;
using System.Collections.Generic;
using System.Linq;

namespace Enf.OcsFFT.Core.Lab.Domain
{
    public enum CoupledDeviceFamily { Relay, Scr, Triac, Diac, PhototransistorOptocoupler, Fuse }
    public enum IsolatedBodyStyle { RelayBox, TabbedPower, GlassAxial, DipFour, Cartridge }
    public readonly struct IsolatedPackagePoint
    {
        public double X { get; }
        public double Y { get; }
        public double Z { get; }
        public IsolatedPackagePoint(double x,double y,double z)
        {
            if(new[] {x,y,z}.Any(v=>!double.IsFinite(v)||Math.Abs(v)>.5)) throw new ArgumentException("Bounded SI package coordinate required.");
            X=x;
            Y=y;
            Z=z;
        }
        public double Distance(IsolatedPackagePoint other)
        {
            double x=X-other.X,y=Y-other.Y,z=Z-other.Z;
            return Math.Sqrt(x*x+y*y+z*z);
        }
    }
    public sealed class IsolatedPackagePin
    {
        public string Id { get; }
        public int Number { get; }
        public IsolatedPackagePoint BodyAnchor { get; }
        public IsolatedPackagePoint End { get; }
        public IsolatedPackagePin(string id,int number,IsolatedPackagePoint anchor,IsolatedPackagePoint end)
        {
            if(string.IsNullOrWhiteSpace(id)||id.Length>30||number<1||number>16||anchor.Distance(end)<1e-6) throw new ArgumentException("Named numbered physical pin with exposed length required.");
            Id=id;
            Number=number;
            BodyAnchor=anchor;
            End=end;
        }
    }
    public sealed class IsolatedFamilyPackage
    {
        public string Id { get; }
        public CoupledDeviceFamily Family { get; }
        public IsolatedBodyStyle Style { get; }
        public double Length { get; }
        public double Width { get; }
        public double Height { get; }
        public double LeadDiameter { get; }
        public double MotionClearance { get; }
        public IReadOnlyList<IsolatedPackagePin> Pins { get; }
        public double MaximumSpan => Math.Max(Math.Max(Length,Math.Max(Width,Height)),Pins.Max(pin=>2*Math.Max(Math.Abs(pin.End.X),Math.Max(Math.Abs(pin.End.Y),Math.Abs(pin.End.Z)))));
        public Provenance Provenance { get; }
        public IsolatedFamilyPackage(string id,CoupledDeviceFamily family,IsolatedBodyStyle style,double length,double width,double height,double leadDiameter,double motionClearance,
            IEnumerable<IsolatedPackagePin> pins,Provenance provenance)
        {
            if(string.IsNullOrWhiteSpace(id)||id.Length>100||!Enum.IsDefined(typeof(CoupledDeviceFamily),family)||!Enum.IsDefined(typeof(IsolatedBodyStyle),style)
                ||new[] {length,width,height}.Any(v=>!double.IsFinite(v)||v<.001||v>.2)||!double.IsFinite(leadDiameter)||leadDiameter<1e-5||leadDiameter>Math.Min(length,width)*.3
                ||!double.IsFinite(motionClearance)||motionClearance<0||motionClearance>length*.3||string.IsNullOrWhiteSpace(provenance?.Reference))
                throw new ArgumentException("Explicit bounded attributed independent physical package required.");
            var list=InstrumentedInputs.Bounded(pins,PinNames(family).Count,nameof(pins)).ToList();
            var names=PinNames(family);
            if(list.Count!=names.Count||list.Any(p=>p==null)||list.Select(p=>p.Id).Distinct(StringComparer.Ordinal).Count()!=list.Count||list.Select(p=>p.Number).Distinct().Count()!=list.Count)
                throw new ArgumentException("Complete distinct physical pin names/numbers required.");
            for(int i=0;i<list.Count;i++)
            {
                if(list[i].Id!=names[i]||list[i].Number!=i+1) throw new ArgumentException("Physical pin contract must stay in explicitly ordered family names, without a hidden pin remap.");
                var a=list[i].BodyAnchor;
                if(Math.Abs(a.X)>length*.51||Math.Abs(a.Y)>width*.51||Math.Abs(a.Z)>height*.51) throw new ArgumentException("Physical lead anchor lies outside the independent body.");
                for(int j=0;j<i;j++) if(list[i].End.Distance(list[j].End)<leadDiameter*2) throw new ArgumentException("Physical terminal ends overlap.");
            }
            if(family!=CoupledDeviceFamily.Relay&&motionClearance!=0) throw new ArgumentException("Nonmoving package must not retain a fictitious armature clearance.");
            var expected=family==CoupledDeviceFamily.Relay?IsolatedBodyStyle.RelayBox:family==CoupledDeviceFamily.PhototransistorOptocoupler?IsolatedBodyStyle.DipFour:
                family==CoupledDeviceFamily.Diac?IsolatedBodyStyle.GlassAxial:family==CoupledDeviceFamily.Fuse?IsolatedBodyStyle.Cartridge:IsolatedBodyStyle.TabbedPower;
            if(style!=expected) throw new ArgumentException("Physical package style does not satisfy this explicit family pin/body contract.");
            Id=id;
            Family=family;
            Style=style;
            Length=length;
            Width=width;
            Height=height;
            LeadDiameter=leadDiameter;
            MotionClearance=motionClearance;
            Pins=list.AsReadOnly();
            Provenance=provenance;
        }
        public void RequireRelayFit(RelayConstruction model)
        {
            if(Family!=CoupledDeviceFamily.Relay||model==null||model.Value("restGap")>MotionClearance||model.Value("travel")>MotionClearance)
                throw new ArgumentException("Actual relay gap/travel must fit the separately declared physical motion clearance.");
        }
        public static IReadOnlyList<string> PinNames(CoupledDeviceFamily family)
        {
            switch(family)
            {
                case CoupledDeviceFamily.Relay: return Array.AsReadOnly(new[] {"coil+","coil-","COM","NC","NO"});
                case CoupledDeviceFamily.Scr: return Array.AsReadOnly(new[] {"G","A","K"});
                case CoupledDeviceFamily.Triac: return Array.AsReadOnly(new[] {"MT1","MT2","G"});
                case CoupledDeviceFamily.Diac: return Array.AsReadOnly(new[] {"T1","T2"});
                case CoupledDeviceFamily.PhototransistorOptocoupler: return Array.AsReadOnly(new[] {"A","K","E","C"});
                case CoupledDeviceFamily.Fuse: return Array.AsReadOnly(new[] {"1","2"});
                default: throw new ArgumentException("Unknown coupled-device physical family.");
            }
        }
        public static IsolatedFamilyPackage Educational(CoupledDeviceFamily family)
        {
            var names=PinNames(family);
            double length=family==CoupledDeviceFamily.Relay?.024:family==CoupledDeviceFamily.Fuse?.020:family==CoupledDeviceFamily.Diac?.004:family==CoupledDeviceFamily.PhototransistorOptocoupler?.0065:.010;
            double width=family==CoupledDeviceFamily.Relay?.015:family==CoupledDeviceFamily.Fuse?.005:family==CoupledDeviceFamily.Diac?.002:family==CoupledDeviceFamily.PhototransistorOptocoupler?.0045:.0045;
            double height=family==CoupledDeviceFamily.Relay?.016:family==CoupledDeviceFamily.Fuse?.005:family==CoupledDeviceFamily.Diac?.002:family==CoupledDeviceFamily.PhototransistorOptocoupler?.0035:.015;
            var style=family==CoupledDeviceFamily.Relay?IsolatedBodyStyle.RelayBox:family==CoupledDeviceFamily.Fuse?IsolatedBodyStyle.Cartridge:family==CoupledDeviceFamily.Diac?IsolatedBodyStyle.GlassAxial:
                family==CoupledDeviceFamily.PhototransistorOptocoupler?IsolatedBodyStyle.DipFour:IsolatedBodyStyle.TabbedPower;
            var pins=new List<IsolatedPackagePin>();
            for(int i=0;i<names.Count;i++)
            {
                IsolatedPackagePoint a,b;
                if(style==IsolatedBodyStyle.GlassAxial||style==IsolatedBodyStyle.Cartridge)
                {
                    int sign=i==0?-1:1;
                    a=new IsolatedPackagePoint(sign*length*.5,0,0);
                    b=new IsolatedPackagePoint(sign*(length*.5+.004),0,0);
                }
                else if(style==IsolatedBodyStyle.DipFour)
                {
                    double x=(i==0||i==3?-1:1)*length*.3,y=i<2?-1:1;
                    a=new IsolatedPackagePoint(x,y*width*.5,-height*.2);
                    b=new IsolatedPackagePoint(x,y*(width*.5+.0015),-height*.8);
                }
                else
                {
                    double x=((double)i/(names.Count-1)-.5)*length*.75;
                    a=new IsolatedPackagePoint(x,0,-height*.5);
                    b=new IsolatedPackagePoint(x,0,-height*.5-.004);
                }
                pins.Add(new IsolatedPackagePin(names[i],i+1,a,b));
            }
            return new IsolatedFamilyPackage("PKG-EDU-"+family,family,style,length,width,height,.0005,family==CoupledDeviceFamily.Relay?.001:0,pins,
                new Provenance(SourceKind.UserDefined,"Explicit representative "+family+" package and numbered pinout; not manufacturer CAD, isolation/safety rating or an actual ordering code"));
        }
        public string Describe()
        {
            return Id+": "+Style+"; independent SI body "+Length+" x "+Width+" x "+Height+" m. Explicit ordered pinout "+
                string.Join(", ",Pins.Select(p=>p.Number+"="+p.Id))+". Electrical coefficients never derive from the shared body style. "+Provenance;
        }
    }
}
